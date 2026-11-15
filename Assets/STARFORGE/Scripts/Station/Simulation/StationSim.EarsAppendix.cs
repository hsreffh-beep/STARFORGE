using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Ears and the appendix of BM (surgery/organs/ears.dm, appendix.dm, datums/diseases/appendicitis.dm):
    ///  • ears count ticks of deafness (one tick = one life cycle, 2 s); every tick a working ear loses one, and with
    ///    more than low_threshold (45) damage it may ring again (prob damage / 20: +4 ticks); failing (100) or missing
    ///    ears keep you deaf; a bang (soundbang_act) adds damage_pwr 0–5 and deafen_pwr 15 to everyone without ear
    ///    protection in range — a deaf person hears no speech and no radio;
    ///  • appendicitis (non-contagious, cured by surgery): stage 1 coughs, stage 2 inflames the appendix (3 %: a stab
    ///    of pain, 5 organ damage, 4–6 s stun, 1 toxin), stage 3 (1 %: vomiting, 15 organ damage); a stage up at 4 %
    ///    a tick (stage_prob); a failing appendix poisons, 4 toxin a tick; taking the appendix out cures it. The
    ///    spontaneous appendicitis event picks someone with an appendix 10–40 minutes into the shift.
    /// </summary>
    public partial class StationSim
    {
        public const int Ears = 6, Appendix = 7;
        public const float EarLowThreshold = 45f, OrganFailing = 100f, DiseaseStageProb = 4f;
        float earTimer, appendicitisAt = -1f;
        System.Random eventRng;
        System.Random EventRng { get { if (eventRng == null) eventRng = new System.Random(7349); return eventRng; } }

        public bool IsDeaf(CrewMember c) { return c != null && !c.IsSilicon && (c.Deaf > 0f || c.OrganMissing[Ears] || c.Organ[Ears] >= OrganFailing || HasTrait(c, "DEAF")); }   // + the Deafness mutation (TRAIT_DEAF)

        public static bool EarsProtected(CrewMember c)
        {
            foreach (string slot in new[] { "ears", "head" })
            {
                ItemEntity e;
                if (!c.Worn.TryGetValue(slot, out e) || e == null) continue;
                string t = e.Def.type;
                if (t.Contains("earmuffs") || t.Contains("/bowman") || t.Contains("helmet/space") || t.Contains("mod")) return true;
            }
            return false;
        }

        /// <summary>soundbang_act(1, stun, damage_pwr, deafen_pwr = 15) on the ears.</summary>
        public void Soundbang(CrewMember c, float damagePwr, float deafenPwr)
        {
            if (c.IsSilicon || c.Dead || EarsProtected(c) || c.OrganMissing[Ears]) return;
            c.Organ[Ears] = Mathf.Min(OrganFailing, c.Organ[Ears] + damagePwr);
            c.Deaf += deafenPwr;
        }

        public void StartAppendicitis(CrewMember c)
        {
            if (c == null || c.IsSilicon || c.OrganMissing[Appendix] || c.Appendicitis > 0) return;
            c.Appendicitis = 1;
        }

        void TickEarsAppendix(float dt)
        {
            // the event draws from its own dice so the rest of the station's chance stays as it was
            if (appendicitisAt < 0f) appendicitisAt = 600f + (float)EventRng.NextDouble() * 1800f;
            if (Elapsed >= appendicitisAt && appendicitisAt > 0f)
            {
                appendicitisAt = 0f;   // once a shift
                List<CrewMember> pool = Crew.FindAll(c => !c.Dead && !c.IsSilicon && !c.IsPlayer && !c.OrganMissing[Appendix]);
                if (pool.Count > 0) StartAppendicitis(pool[EventRng.Next(pool.Count)]);
            }
            earTimer -= dt;
            if (earTimer > 0f) return;
            earTimer += 2f;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon) continue;
                // ears.on_life
                if (!c.OrganMissing[Ears] && c.Organ[Ears] < OrganFailing)
                {
                    c.Deaf = Mathf.Max(0f, c.Deaf - 1f);
                    if (c.Organ[Ears] > EarLowThreshold && EventRng.NextDouble() * 100.0 < c.Organ[Ears] / 20f)
                    {
                        c.Deaf += 4f;
                        if (c.IsPlayer) Notice("Звон в ушах усиливается и глушит всё вокруг.");
                    }
                }
                else c.Deaf = Mathf.Max(c.Deaf, 1f);
                // appendicitis
                if (c.Appendicitis > 0)
                {
                    if (c.OrganMissing[Appendix]) { c.Appendicitis = 0; continue; }
                    if (c.Appendicitis < 3 && EventRng.NextDouble() * 100.0 < DiseaseStageProb) c.Appendicitis++;
                    if (c.Appendicitis == 1 && EventRng.NextDouble() < 0.05) Emote(c, "кашляет.");
                    if (c.Appendicitis == 2 && EventRng.NextDouble() < 0.03)
                    {
                        if (c.IsPlayer) Notice("Вы чувствуете колющую боль в животе!");
                        c.Organ[Appendix] = Mathf.Min(OrganFailing, c.Organ[Appendix] + 5f);
                        c.Stun = Mathf.Max(c.Stun, 4f + (float)EventRng.NextDouble() * 2f);
                        c.Tox += 1f;
                    }
                    if (c.Appendicitis == 3 && EventRng.NextDouble() < 0.01)
                    {
                        Emote(c, "сгибается, и его рвёт.");
                        c.Organ[Appendix] = Mathf.Min(OrganFailing, c.Organ[Appendix] + 15f);
                    }
                }
                if (!c.OrganMissing[Appendix] && c.Organ[Appendix] >= OrganFailing) c.Tox += 4f;   // appendix on_life when failing
            }
        }
    }
}
