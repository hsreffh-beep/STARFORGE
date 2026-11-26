using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The heart's rhythm, after SierraBay12 mods/cardiac_overhaul (heart.dm update_rhythm, handle_infarct):
    ///   - sinus rhythm (60-90), tachycardia (exertion, pain: 95-160), bradycardia (hypoxia: 35-55), heart block
    ///     (a hurt heart in crisis: 20-40), V-fib (a badly hurt heart in crisis, or the end of a heart attack: no
    ///     pulse), PEA (too little blood to pump: electrical activity, no pulse), asystole (a dead heart);
    ///   - without a pulse the body starves of air fast and falls; a defibrillator shocks a living patient in V-fib or
    ///     PEA back to a rhythm (BM defib on the dead still works as before);
    ///   - a heart attack (STEMI, the spontaneous_heart_attack event): discomfort for two minutes, then crushing chest
    ///     pain, breathlessness, falls and heart damage, and after five minutes V-fib; epinephrine or inaprovaline in
    ///     the blood holds it back;
    ///   - the health analyzer reads the pulse and the rhythm.
    /// </summary>
    public partial class StationSim
    {
        public const string RhythmNsr = "синусовый", RhythmTachy = "тахикардия", RhythmBrady = "брадикардия", RhythmBlock = "блокада",
                            RhythmVfib = "фибрилляция желудочков", RhythmPea = "ЭАБП", RhythmAsystole = "асистолия", RhythmStemi = "инфаркт (STEMI)";
        float cardiacTimer;

        public static bool HasPulse(CrewMember c) { return c.Rhythm != RhythmVfib && c.Rhythm != RhythmPea && c.Rhythm != RhythmAsystole; }

        void TickCardiac(float dt)
        {
            cardiacTimer -= dt;
            if (cardiacTimer > 0f) return;
            cardiacTimer = 2f;   // one Life tick
            foreach (CrewMember c in Crew)
            {
                if (c.IsSilicon) continue;
                if (c.Dead) { c.Rhythm = RhythmAsystole; c.Bpm = 0; continue; }
                HandleInfarct(c);
                UpdateRhythm(c);
                if (!HasPulse(c))
                {
                    c.Oxy += 6f;   // no circulation: the brain starves
                    c.Knockdown = Mathf.Max(c.Knockdown, 2.5f);
                }
            }
        }

        bool Stabilized(CrewMember c)
        {
            ReagentHolder b = Blood(c);
            return b != null && (b.Amount("/datum/reagent/medicine/epinephrine") > 0.5f || b.Amount("/datum/reagent/medicine/inaprovaline") > 0.5f);
        }

        void HandleInfarct(CrewMember c)
        {
            if (c.Infarct <= 0f) return;
            if (Stabilized(c))
            {
                c.Infarct = Mathf.Max(0f, c.Infarct - 2f);
                if (c.IsPlayer && Random01 < 0.05f) Notice("Вы чувствуете, что вам становится немного легче.");
                return;
            }
            c.Infarct += 1f;
            if (c.Infarct <= 60f)
            {
                if (Random01 < 0.06f) { Pain(c, 10f); if (c.IsPlayer) Notice("Дышать стало тяжелее, в теле странный дискомфорт."); }
            }
            else if (c.Infarct <= 150f)
            {
                c.Oxy += 0.8f;   // CE_BREATHLOSS
                if (Random01 < 0.10f) { Pain(c, 25f); c.Knockdown = Mathf.Max(c.Knockdown, 2f); if (c.IsPlayer) Notice("Тяжесть давит на грудь, не вздохнуть полной грудью…"); }
                if (Random01 < 0.15f) c.Organ[Heart] = Mathf.Min(99f, c.Organ[Heart] + 0.5f);
            }
            else if (!c.Arrest)
            {
                c.Arrest = true;   // stop(): the heart fibrillates
                c.Knockdown = Mathf.Max(c.Knockdown, 10f);
                if (c.IsPlayer) Notice("Дыхание спирает, перед глазами всё плывёт, вы теряете контроль над телом…");
                Notice(c.FirstName + " хватается за грудь и падает!", c);
            }
        }

        void UpdateRhythm(CrewMember c)
        {
            if (HeartStopped(c)) { c.Rhythm = RhythmAsystole; c.Bpm = 0; return; }
            if (c.Arrest) { c.Rhythm = RhythmVfib; c.Bpm = 0; return; }
            if (c.BloodVolume < BloodDeath + 40f) { c.Rhythm = RhythmPea; c.Bpm = 40 + rng.Next(41); return; }
            float heart = c.Organ[Heart];
            if (c.Critical && heart > 50f) { c.Arrest = true; c.Rhythm = RhythmVfib; c.Bpm = 0; return; }
            if (c.Critical && heart > 30f) { c.Rhythm = RhythmBlock; c.Bpm = 20 + rng.Next(21); return; }
            if (c.Infarct > 60f) { c.Rhythm = RhythmStemi; c.Bpm = 100 + rng.Next(40); return; }
            if (c.Oxy > 50f) { c.Rhythm = RhythmBrady; c.Bpm = 35 + rng.Next(21); return; }
            bool hard = c.StaminaLoss > 40f || c.Velocity.sqrMagnitude > 9f || c.Damage > 40f;
            if (hard) { c.Rhythm = RhythmTachy; c.Bpm = 95 + rng.Next(c.Damage > 70f ? 66 : 26); return; }
            c.Rhythm = RhythmNsr;
            c.Bpm = 60 + rng.Next(31);
        }

        /// <summary>A shock to a living heart in V-fib or PEA (Sierra resuscitate): back to a rhythm.</summary>
        string ShockLivingHeart(CrewMember medic, CrewMember patient)
        {
            if (HasPulse(patient)) return patient.FirstName + ": пульс есть — разряд не нужен.";
            if (HeartStopped(patient)) return "Сердце разрушено — нужна пересадка.";
            Sfx("defib", patient.Position);
            if (patient.Rhythm == RhythmPea) return "Ритм есть, но кровь не качается: нужно переливание, разряд не поможет.";
            patient.Arrest = false;
            if (patient.Infarct > 150f) patient.Infarct = 100f;
            patient.Rhythm = RhythmNsr;
            patient.Bpm = 70;
            Notice(medic.FirstName + " разряжает дефибриллятор — сердце " + patient.FirstName + " снова бьётся!", medic);
            return null;
        }

        /// <summary>Sierra spontaneous_heart_attack: a living crew member's heart begins to fail.</summary>
        public CrewMember StartHeartAttack()
        {
            System.Collections.Generic.List<CrewMember> l = Crew.FindAll(c => !c.Dead && !c.IsSilicon && c.Infarct <= 0f && !HeartStopped(c));
            if (l.Count == 0) return null;
            CrewMember t = l[rng.Next(l.Count)];
            t.Infarct = 1f;
            return t;
        }
    }
}
