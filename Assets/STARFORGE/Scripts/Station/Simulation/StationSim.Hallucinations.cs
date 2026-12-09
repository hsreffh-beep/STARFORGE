using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Hallucinations, after SierraBay12 mods/hallucination_overhaul: a mind under mindbreaker, other hallucinogens or the
    /// Zone's shocks has a hallucination power that fades by itself; while it is up, every so often (sooner the stronger
    /// it is) the player perceives something that is not there, chosen by how strong it is:
    ///   weak: sounds of tools and footsteps, skittering, an airlock cycling, an intrusive thought;
    ///   middle: gunfire nearby, someone whispering, a coworker staring (paranoia), a fake station warning;
    ///   strong: a fake attack (the hit is felt, the camera jolts, nothing is hurt), a fake decompression or delamination
    ///     alert, a cosmic revelation.
    /// Only the one hallucinating hears or sees any of it (the player's own chat and sounds).
    /// </summary>
    public partial class StationSim
    {
        float hallucinationTimer = 10f;

        static readonly string[] HalThoughts =
        {
            "А вы точно закрыли за собой шлюз?", "Кто-то идёт за вами. Не оборачивайтесь.", "Стены дышат. Медленно, ровно.",
            "Вы забыли что-то очень важное.", "Если моргнуть — они подойдут ближе.", "Этот коридор был короче.",
            "Вас здесь не должно быть.", "Звёзды за иллюминатором складываются в слова.",
        };
        static readonly string[] HalWhispers = { "...они знают...", "...не верь капитану...", "...беги...", "...ты уже был здесь...", "...за стеной кто-то есть...", "...твоё имя не твоё..." };
        static readonly string[] HalStares = { "пристально смотрит на вас.", "что-то прячет за спиной.", "шепчется о вас с кем-то.", "медленно идёт к вам.", "не мигает уже минуту." };
        static readonly string[] HalWarnings =
        {
            "ВНИМАНИЕ: разгерметизация в вашем отсеке! Немедленно покиньте помещение!",
            "ВНИМАНИЕ: расслоение кристалла суперматерии. До взрыва 30 секунд.",
            "Обнаружена биологическая угроза уровня 5. Карантин станции.",
            "Свет на палубе будет отключён через 10 секунд.",
        };

        /// <summary>Adds to a person's hallucination power (reagents, shocks).</summary>
        public static void Hallucinate(CrewMember c, float power) { c.Hallucination = Mathf.Min(300f, c.Hallucination + power); }

        void TickHallucinations(float dt)
        {
            CrewMember p = Player;
            foreach (CrewMember c in Crew) if (c.Hallucination > 0f) c.Hallucination = Mathf.Max(0f, c.Hallucination - dt * 0.5f);
            if (p == null || p.Dead || p.Hallucination < 5f) return;
            hallucinationTimer -= dt;
            if (hallucinationTimer > 0f) return;
            float pw = p.Hallucination;
            hallucinationTimer = Mathf.Lerp(25f, 6f, Mathf.Clamp01(pw / 150f)) * (0.6f + Random01 * 0.8f);
            int tier = pw > 120f ? 3 : pw > 50f ? 2 : 1;
            int pick = rng.Next(tier == 1 ? 4 : tier == 2 ? 8 : 11);
            Vector2 near = p.Position + Random.insideUnitCircle.normalized * (3f + Random01 * 4f);
            List<CrewMember> others = Crew.FindAll(o => o != p && !o.Dead && (o.Position - p.Position).sqrMagnitude < 100f);
            switch (pick)
            {
                case 0: Sfx(Random01 < 0.5f ? "ratchet" : "welder", near); break;                                   // sound/tools
                case 1: Sfx("splat", near); Notice("Что-то быстро прошуршало по полу у вас за спиной."); break;       // skitter
                case 2: Sfx("airlock", near); break;                                                                // airlock
                case 3: Notice("<i>" + HalThoughts[rng.Next(HalThoughts.Length)] + "</i>"); break;               // intrusive thought
                case 4: for (int i = 0; i < 3; i++) Sfx("gunshot" + (1 + rng.Next(3)), near); break;                // gunfire
                case 5:                                                                                             // whisper
                    if (others.Count > 0) Notice("<b>" + others[rng.Next(others.Count)].Name + "</b> шепчет: <i>«" + HalWhispers[rng.Next(HalWhispers.Length)] + "»</i>");
                    else Notice("<i>Кто-то шепчет вам на ухо: «" + HalWhispers[rng.Next(HalWhispers.Length)] + "»</i>");
                    break;
                case 6: if (others.Count > 0) Notice(others[rng.Next(others.Count)].Name + " " + HalStares[rng.Next(HalStares.Length)]); break;   // paranoia
                case 7: Notice("<b>Объявление станции:</b> " + HalWarnings[rng.Next(HalWarnings.Length)]); Sfx("alarm", p.Position); break;     // facility warning
                case 8:                                                                                             // fake attack
                    {
                        string who = others.Count > 0 ? others[rng.Next(others.Count)].Name : "Кто-то";
                        Notice(who + " бьёт вас!");
                        Sfx("punch", p.Position);
                        PendingShake = Mathf.Max(PendingShake, 0.3f);
                        break;
                    }
                case 9: Notice("<b>Объявление станции:</b> " + HalWarnings[rng.Next(2)]); Sfx("alarm", p.Position); PendingShake = Mathf.Max(PendingShake, 0.2f); break;
                default: Notice("<i>На мгновение вы видите всё: станцию, звёзды, себя самого со стороны. Всё связано. Всё смотрит на вас.</i>"); break;   // cosmic revelation
            }
        }
    }
}
