using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Prostheses and cybernetic organs chosen in the character setup (BM robotic limbs and cyber organs): a cheap
    /// prosthesis holds 20 damage instead of 50 and then stops working, medicine does not mend it (a lit welder and
    /// cable coil do), an EMP burns and stuns through it, and it never bleeds. Cyber eyes shield from flashes; any cyber
    /// organ goes down for a while under an EMP.
    /// </summary>
    public partial class StationSim
    {
        public const float ProsthesisMax = 20f;

        /// <summary>Zone 2..5 (arms, legs) is a prosthesis.</summary>
        public static bool Prosthetic(CrewMember c, int zone)
        {
            if (c == null || c.IsSilicon || c.Profile == null || zone < 2 || zone > 5) return false;
            string[] l = c.Profile.limbs;
            return l != null && zone - 2 < l.Length && !string.IsNullOrEmpty(l[zone - 2]);
        }

        /// <summary>A prosthesis worn out (BM robotic limb past max_damage): the arm cannot hold, the leg drags.</summary>
        public static bool ProsthesisDown(CrewMember c, int zone) { return Prosthetic(c, zone) && c.Limb[zone] >= ProsthesisMax; }

        /// <summary>The organ is cybernetic (0 eyes, 1 ears, 2 heart, 3 lungs, 4 liver, 5 stomach).</summary>
        public static bool CyberOrgan(CrewMember c, int organ)
        {
            if (c == null || c.Profile == null || c.Profile.organs == null || organ < 0 || organ >= c.Profile.organs.Length) return false;
            return !string.IsNullOrEmpty(c.Profile.organs[organ]);
        }

        public static bool HasProsthesis(CrewMember c) { for (int z = 2; z <= 5; z++) if (Prosthetic(c, z)) return true; return false; }

        /// <summary>A damaged prosthesis on this person (the user's target zone first), or -1.</summary>
        public static int DamagedProsthesis(CrewMember c, string preferZone)
        {
            int pz = System.Array.IndexOf(Zones, preferZone);
            if (pz >= 0 && Prosthetic(c, pz) && c.Limb[pz] >= 1f) return pz;
            for (int z = 2; z <= 5; z++) if (Prosthetic(c, z) && c.Limb[z] >= 1f) return z;
            return -1;
        }

        public static bool RepairsProsthesis(ItemEntity tool)
        {
            return tool != null && (LitWelder(tool) || (tool.Def.type != null && tool.Def.type.Contains("cable_coil") && tool.Amount > 0));
        }

        /// <summary>Welding the dents out (brute) or rewiring (burn) a prosthesis: 15 off that limb and the body total.</summary>
        public string RepairProsthesis(CrewMember user, CrewMember patient, ItemEntity tool)
        {
            if (!RepairsProsthesis(tool)) return "Протез чинят зажжённой сваркой или кабелем.";
            if ((user.Position - patient.Position).magnitude > 1.8f) return null;
            int z = DamagedProsthesis(patient, user.Zone);
            if (z < 0) return "Протезы " + (patient == user ? "у вас" : "у " + patient.FirstName) + " целы.";
            float fix = Mathf.Min(15f, patient.Limb[z]);
            patient.Limb[z] -= fix;
            if (LitWelder(tool))
            {
                float b = Mathf.Min(patient.Brute, fix); patient.Brute -= b;
                Sfx("welder", patient.Position);
            }
            else
            {
                float u = Mathf.Min(patient.Burn, fix); patient.Burn -= u;
                float b = Mathf.Min(patient.Brute, fix - u); patient.Brute -= b;
                tool.Amount--;
                if (tool.Amount <= 0) Destroy(tool);
                Sfx("cablecuff", patient.Position);
            }
            string limb = CharacterProfile.LimbNames[z - 2].ToLower();
            return (LitWelder(tool) ? "Вы завариваете вмятины" : "Вы перекладываете проводку") + ": " + limb + (patient == user ? "" : " " + patient.FirstName) + ", износ " + Mathf.RoundToInt(patient.Limb[z]) + "/" + Mathf.RoundToInt(ProsthesisMax) + ".";
        }

        /// <summary>Medicine heals the flesh, not the plating: the body total never drops below what the prostheses carry,
        /// and the flesh limbs alone follow the total down.</summary>
        void KeepProsthesisDamage(CrewMember c)
        {
            float pros = 0f, flesh = 0f;
            for (int z = 0; z < 6; z++) { if (Prosthetic(c, z)) pros += c.Limb[z]; else flesh += c.Limb[z]; }
            if (pros <= 0f) return;
            float tot = c.Brute + c.Burn;
            if (tot < pros) { c.Brute += pros - tot; tot = pros; }
            float fleshCap = tot - pros;
            if (flesh > fleshCap + 0.01f && flesh > 0f)
            {
                float k = fleshCap / flesh;
                for (int z = 0; z < 6; z++) if (!Prosthetic(c, z)) c.Limb[z] *= k;
            }
        }

        /// <summary>BM emp_act on robotic limbs and cyber organs: each prosthesis takes a burn and the jolt knocks the person
        /// down; cyber eyes black out, a cyber heart stutters.</summary>
        void EmpBody(CrewMember t, float distance, float radius)
        {
            if (t.IsSilicon || t.Dead) return;
            float k = Mathf.Clamp01(1f - distance / Mathf.Max(1f, radius) * 0.5f);
            bool hit = false;
            for (int z = 2; z <= 5; z++)
            {
                if (!Prosthetic(t, z)) continue;
                float dmg = 8f * k;
                t.Limb[z] += dmg;
                t.Burn += dmg;
                hit = true;
            }
            if (CyberOrgan(t, 0)) { t.FlashBlind = Mathf.Max(t.FlashBlind, 6f * k); hit = true; }
            if (CyberOrgan(t, 2)) { t.StaminaLoss = Mathf.Min(100f, t.StaminaLoss + 30f * k); hit = true; }
            if (CyberOrgan(t, 1)) { t.Confused = Mathf.Max(t.Confused, 4f * k); hit = true; }
            if (!hit) return;
            t.Knockdown = Mathf.Max(t.Knockdown, 2.5f * k);
            Effect("flash", t.Position, t.Position, new Color(0.45f, 0.75f, 1f), 0.25f);
            if (t.IsPlayer) Notice("Импульс прошивает вашу кибернетику — искры, боль, ноги подкашиваются!");
        }
    }
}
