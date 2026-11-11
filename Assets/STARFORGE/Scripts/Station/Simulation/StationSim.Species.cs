using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// What a BM species does to the body (/datum/species): brutemod and burnmod scale the damage taken, speedmod slows,
    /// coldmod / heatmod scale temperature damage, stunmod scales stuns; traits — NOBREATH (no air needed),
    /// RESISTLOW/HIGHPRESSURE, RESISTCOLD/HEAT, NOBLOOD (no bleeding), TOXINLOVER (toxins heal, healing hurts),
    /// RADIMMUNE, NOHUNGER; breathid — plasmamen breathe plasma (through their helmet) and catch fire in oxygen.
    /// </summary>
    public partial class StationSim
    {
        public static SpeciesDef SpeciesOf(CrewMember c)
        {
            if (c == null || c.Profile == null) return null;
            return CrewCatalog.Instance.Species.Find(s => s.id == c.Profile.species);
        }

        public static bool HasTrait(CrewMember c, string trait)
        {
            if (BloodsuckerTrait(c, trait)) return true;
            SpeciesDef s = SpeciesOf(c);
            return s != null && s.traits != null && System.Array.IndexOf(s.traits, trait) >= 0;
        }

        /// <summary>Runs first in TickBody: damage taken since the last tick is scaled by the species modifiers.</summary>
        void TickSpecies(CrewMember c, float dt)
        {
            SpeciesDef s = c.IsSilicon ? null : SpeciesOf(c);
            if (s != null)
            {
                float db = c.Brute - c.PrevBrute, df = c.Burn - c.PrevBurn, ds = c.Knockdown - c.PrevKnockdown;
                if (db > 0f) c.Brute = c.PrevBrute + db * s.brutemod;
                if (df > 0f) c.Burn = c.PrevBurn + df * s.burnmod;
                if (ds > 0f && s.stunmod != 1f) c.Knockdown = c.PrevKnockdown + ds * s.stunmod;
                if (HasTrait(c, "NOHUNGER")) c.Hunger = 0f;
            }
            BloodsuckerDamage(c);
            c.PrevBrute = c.Brute;
            c.PrevBurn = c.Burn;
            c.PrevTox = c.Tox;
            c.PrevKnockdown = c.Knockdown;
        }

        /// <summary>Plasmaman life support: the envirosuit helmet feeds them plasma; bare skin in oxygen burns.</summary>
        static bool PlasmamanSuited(CrewMember c)
        {
            ItemEntity h, u;
            c.Worn.TryGetValue("head", out h);
            c.Worn.TryGetValue("uniform", out u);
            return h != null && h.Def.type.Contains("plasmaman") && u != null && u.Def.type.Contains("plasmaman");
        }

        /// <summary>
        /// The breath and the surroundings for one species (BM handle_environment / breathe): returns true when the
        /// species rules replaced the default human breathing.
        /// </summary>
        bool SpeciesEnvironment(CrewMember c, int i, float dt)
        {
            SpeciesDef s = SpeciesOf(c);
            if (s == null || c.IsSilicon) return false;
            float p = Atmos.Pressure(i), t = Atmos.Temp[i];
            bool noBreath = HasTrait(c, "NOBREATH");
            if (s.breath == "plasma" || s.breath == "tox")   // BM GAS_PLASMA breath id
            {
                bool suited = PlasmamanSuited(c);
                if (!suited)
                {
                    float plasma = Atmos.Partial(i, AtmosGrid.GPlasma);
                    if (plasma < 16f) c.Oxy += (16f - plasma) / 16f * 3f * dt;
                    if (Atmos.PartialO2(i) > 10f && !c.Dead)
                    {
                        // BM plasmaman: exposed to oxygen they ignite
                        c.Burn += 3f * dt;
                        if (c.FireMsg <= 0f) { c.FireMsg = 6f; Notice(c.FirstName + " вспыхивает: плазма на коже горит в кислороде!", c); Sfx("ignite", c.Position); }
                    }
                }
                else if (c.Oxy > 0f && !c.Critical) c.Oxy = Mathf.Max(0f, c.Oxy - 1.5f * dt);
                if (c.FireMsg > 0f) c.FireMsg -= dt;
            }
            else if (noBreath)
            {
                if (c.Oxy > 0f) c.Oxy = Mathf.Max(0f, c.Oxy - 1.5f * dt);
            }
            else return false;
            // Pressure and temperature with the species' resistances.
            if (!c.PressureProof)
            {
                if (p < 20f && !HasTrait(c, "RESISTLOWPRESSURE")) c.Brute += 2.5f * dt;
                if (t > 360f && !HasTrait(c, "RESISTHEAT")) c.Burn += (t - 360f) / 100f * 2f * dt * s.heatmod;
                if (t < 260f && !HasTrait(c, "RESISTCOLD") && !(c.Dead && t < FrozenThreshold)) c.Burn += (260f - t) / 100f * 1.5f * dt * s.coldmod;   // a frozen corpse stops taking cold damage
            }
            return true;
        }

        /// <summary>Speed: BM speedmod adds to the movement delay.</summary>
        static float SpeciesSlowdown(CrewMember c)
        {
            SpeciesDef s = c.IsSilicon ? null : SpeciesOf(c);
            BloodsuckerState v = Vamp(c);
            float frenzy = v != null && v.Frenzied ? -0.6f : 0f;   // dna_vault_speedup in a frenzy
            return (s != null ? s.speedmod : 0f) + frenzy;
        }

        /// <summary>Unarmed hit damage of the species (punchdamagelow..high).</summary>
        static float PunchDamage(CrewMember c, float roll)
        {
            SpeciesDef s = SpeciesOf(c);
            if (s == null) return 9f + roll * 2f;
            return Mathf.Lerp(Mathf.Max(5f, s.punchLow + 4f), Mathf.Max(7f, s.punchHigh), roll);
        }
    }
}
