using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Body temperature as BlueMoon keeps it (species.dm handle_environment, carbon/life.dm
    /// natural_bodytemperature_stabilization, __DEFINES/atmospherics.dm and mobs.dm), once per Life tick of 2 s:
    ///  • the body pulls itself back toward 310.15 K (a tenth-ish of the gap, BODYTEMP_AUTORECOVERY_DIVISOR 11, at least 12 K
    ///    a tick when far off);
    ///  • the air then warms or cools it: colder air (gap × protection) / 6, at most −100 K a tick; warmer air / 15, at most
    ///    +30 K; insulation helps keep warmth and hinders sweating, as the four BM cases do;
    ///  • above 330.15 K (Citadel's +20) burn damage log2(T − 310.15) − 5 a tick; below 260.15 K cold damage 0.5, 1.5 or 3
    ///    (below 200 K, 120 K), both through the species' heatmod / coldmod; a dead body below 154 K is frozen and takes no
    ///    more; cold slows you by (260.15 − T) / 35.
    /// Clothing insulation: BM reads every item's cold_protection flags and protection temperatures, which our item data
    /// does not carry yet; until then pressure-proof gear insulates the parts it covers (BM THERMAL_PROTECTION_*: head 0.3,
    /// the suit's chest, groin, arms, legs and feet 0.65, gloves 0.05) — what space suits and helmets do in BM.
    /// </summary>
    public partial class StationSim
    {
        public const float BodyTempNormal = 310.15f;
        const float AutorecoveryDivisor = 11f, AutorecoveryMinimum = 12f, ColdDivisor = 6f, HeatDivisor = 15f, CoolingMax = -100f, HeatingMax = 30f;
        public const float BodyHeatDamageLimit = BodyTempNormal + 20f, BodyColdDamageLimit = BodyTempNormal - 50f;
        const float FrozenBodyTemp = 154f, ColdSlowdownFactor = 35f;   // BODYTEMP_FROZEN_THRESHOLD

        /// <summary>0..1 of the body insulated against this air (see the class remarks).</summary>
        public static float ThermalProtection(CrewMember c)
        {
            float p = 0f;
            ItemEntity e;
            if (c.Worn.TryGetValue("head", out e) && e != null && e.Def.pressureProof) p += 0.3f;
            if (c.Worn.TryGetValue("suit", out e) && e != null && e.Def.pressureProof) p += 0.65f;
            if (c.Worn.TryGetValue("gloves", out e) && e != null && e.Def.pressureProof) p += 0.05f;
            return Mathf.Clamp01(p);
        }

        /// <summary>BM natural_bodytemperature_stabilization (metabolism_efficiency 1).</summary>
        public static float NaturalStabilization(float body)
        {
            float diff = BodyTempNormal - body;
            if (body <= BodyColdDamageLimit) return Mathf.Max(diff / AutorecoveryDivisor, AutorecoveryMinimum);
            if (body <= BodyTempNormal) return Mathf.Max(diff / AutorecoveryDivisor, Mathf.Min(diff, AutorecoveryMinimum / 4f));
            if (body <= BodyHeatDamageLimit) return Mathf.Min(diff / AutorecoveryDivisor, Mathf.Max(diff, -AutorecoveryMinimum / 4f));
            return Mathf.Min(diff / AutorecoveryDivisor, -AutorecoveryMinimum);
        }

        /// <summary>One BM Life tick's change of body temperature in air at <paramref name="air"/> K.</summary>
        public static float BodyTempStep(float body, float air, float protection, bool alive)
        {
            float natural = alive ? NaturalStabilization(body) : 0f;
            float tp = 1f - protection;
            if (air < body)
            {
                air = Mathf.Max(air, 2.7f);
                if (body < BodyTempNormal) return (tp + 1f) * natural + Mathf.Max(tp * (air - body) / ColdDivisor, CoolingMax);
                return natural * (1f / (tp + 1f)) + Mathf.Max((tp * (air - body) + BodyTempNormal - body) / ColdDivisor, CoolingMax);
            }
            if (body < BodyTempNormal) return (tp + 1f) * natural + Mathf.Min(tp * (air - body) / HeatDivisor, HeatingMax);
            return natural * (1f / (tp + 1f)) + Mathf.Min(tp * (air - body) / HeatDivisor, HeatingMax);
        }

        /// <summary>Burn from body heat or cold for one Life tick (before species modifiers).</summary>
        public static float BodyTempDamage(float body, bool dead, out bool cold)
        {
            cold = false;
            if (body > BodyHeatDamageLimit) return Mathf.Max(Mathf.Log(body - BodyTempNormal, 2f) - 5f, 0f);
            if (body < BodyColdDamageLimit)
            {
                cold = true;
                if (dead && body <= FrozenBodyTemp) return 0f;
                return body >= 200f ? 0.5f : body >= 120f ? 1.5f : 3f;
            }
            return 0f;
        }

        /// <summary>Called every tick from Environment: dt is spread over BM's 2-second Life ticks.</summary>
        void TickBodyTemperature(CrewMember c, float air, float dt)
        {
            if (c.IsSilicon || (c.InMachine != null && c.InMachine.Cls == "cryo")) return;
            float k = dt / 2f;
            c.BodyTemp += BodyTempStep(c.BodyTemp, air, ThermalProtection(c), !c.Dead) * k;
            c.BodyTemp = Mathf.Clamp(c.BodyTemp, 2.7f, 2000f);
            bool cold;
            float dmg = BodyTempDamage(c.BodyTemp, c.Dead, out cold);
            if (dmg <= 0f) return;
            if (cold ? HasTrait(c, "RESISTCOLD") : HasTrait(c, "RESISTHEAT")) return;
            SpeciesDef s = SpeciesOf(c);
            float mod = s == null ? 1f : cold ? s.coldmod : s.heatmod;
            c.Burn += dmg * mod * k;
        }

        /// <summary>BM movespeed_modifier/cold: (260.15 − T) / COLD_SLOWDOWN_FACTOR.</summary>
        public static float ColdSlowdown(CrewMember c)
        {
            return !c.IsSilicon && c.BodyTemp < BodyColdDamageLimit ? (BodyColdDamageLimit - c.BodyTemp) / ColdSlowdownFactor : 0f;
        }
    }
}
