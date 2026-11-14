using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Husks and Strange Reagent of BM:
    ///  • a dead body burnt past maxHealth − burn &lt; HEALTH_THRESHOLD_DEAD × 2 (more than 300 burn) becomes a husk
    ///    (carbon.dm updatehealth → become_husk("burn")): unrecognisable, and neither a defibrillator nor Strange Reagent
    ///    brings it back; 100 u of synthflesh on a body with less than THRESHOLD_UNHUSK (50) burn restores it;
    ///  • Strange Reagent (medicine_reagents.dm) taken by a dead body (a carbon only by INGEST — a pill): a husk only
    ///    smokes; over max_revive_damage_ratio × maxHealth (200) brute + burn the body convulses and tears apart; under
    ///    the amount needed to revive (1 u, or (brute + burn − 100) / 5) it twitches and stops; otherwise after 7 s
    ///    do_strange_reagent_revival: healing = needed × 5 + the rest × 5 × 0.8, half to brute, the rest to burn,
    ///    and the body lives again. In the living it deals 0–2.5 brute and burn every 2 s.
    /// </summary>
    public partial class StationSim
    {
        public const string StrangeReagent = "/datum/reagent/medicine/strange_reagent", Synthflesh = "/datum/reagent/medicine/synthflesh";
        public const float HuskBurn = 300f, UnhuskBurn = 50f, SrPerUnit = 5f, SrExcessRatio = 0.8f, SrMaxDamage = 200f, SrDelay = 7f;

        class PendingRevival { public CrewMember Who; public float Healing, At; }
        readonly List<PendingRevival> revivals = new List<PendingRevival>();
        float huskTimer;

        /// <summary>become_husk("burn")</summary>
        void CheckHusks(float dt)
        {
            huskTimer -= dt;
            if (huskTimer > 0f) return;
            huskTimer += 2f;
            foreach (CrewMember c in Crew)
                if (c.Dead && !c.Husk && !c.IsSilicon && c.Burn > HuskBurn) { c.Husk = true; c.Disfigured = true; }
            for (int i = revivals.Count - 1; i >= 0; i--)
            {
                PendingRevival r = revivals[i];
                if (Elapsed < r.At) continue;
                revivals.RemoveAt(i);
                StrangeRevival(r.Who, r.Healing);
            }
        }

        /// <summary>Strange Reagent reaction_mob on a dead body; the units it was given.</summary>
        public string StrangeReagentDose(CrewMember body, float units)
        {
            if (!body.Dead || body.IsSilicon) return null;
            if (body.Husk) { MakeSmoke(body.Position, 2f, 6f, new Color(0.3f, 0.3f, 0.3f)); return "Тело " + body.FirstName + " выпускает кучу дыма…"; }
            float bb = body.Brute + body.Burn;
            if (bb > SrMaxDamage)
            {
                body.Brute += 100f;
                Effect("mist", body.Position, body.Position, new Color(0.7f, 0.1f, 0.1f), 0.6f);
                return "Тело " + body.FirstName + " бьётся в конвульсиях и разрывается!";
            }
            float needed = 100f - bb > 0f ? 1f : Mathf.Round(-(100f - bb) / SrPerUnit * 10f) / 10f;
            if (units < needed) return "Тело " + body.FirstName + " немного конвульсирует, а затем снова замирает…";
            float healing = needed * SrPerUnit + (units - needed) * SrPerUnit * SrExcessRatio;
            revivals.Add(new PendingRevival { Who = body, Healing = healing, At = Elapsed + SrDelay });
            body.HitAnim = 0.5f;
            return "Тело " + body.FirstName + " начинает дёргаться!";
        }

        /// <summary>do_strange_reagent_revival: half the healing to brute, the rest to burn, then revive.</summary>
        void StrangeRevival(CrewMember c, float healing)
        {
            if (!c.Dead || c.Husk) return;
            float bh = Mathf.Min(healing * 0.5f, c.Brute);
            c.Brute -= bh; healing -= bh;
            float fh = Mathf.Min(healing, c.Burn);
            c.Burn -= fh;
            c.Oxy = Mathf.Min(c.Oxy, 40f);
            c.Tox = Mathf.Min(c.Tox, 40f);
            if (c.Damage >= 200f) { Notice("Тело " + c.FirstName + " вздрагивает, но остаётся неподвижным."); return; }
            c.Dead = false;
            c.DeathTime = -1f;
            c.Organ[Brain] = Mathf.Min(99f, c.Organ[Brain]);
            c.Knockdown = 6f;
            Notice(c.FirstName + " судорожно вдыхает и оживает!", c);
        }

        /// <summary>Synthflesh on a husk: 100 u in the body and burns under 50 bring the flesh back.</summary>
        void SynthfleshUnhusk(CrewMember c)
        {
            if (!c.Husk || c.Chem == null) return;
            if (c.Chem.Amount(Synthflesh) >= 100f && c.Burn < UnhuskBurn)
            {
                c.Husk = false; c.Disfigured = false;
                Notice("Обугленная плоть " + c.FirstName + " восстанавливается.", c);
            }
        }
    }
}
