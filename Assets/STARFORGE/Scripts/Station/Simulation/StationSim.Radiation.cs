using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Radiation waves after BM (__HELPERS/radiation.dm radiation_pulse, datums/radiation_wave.dm, living rad_act):
    ///  • a pulse hits everything on its own tile at full intensity, and four waves spread out; a wave's strength at
    ///    `steps` tiles is intensity / (range_modifier × steps)² (from the second step), and it stops below the
    ///    background 9;
    ///  • every wall a wave crosses weakens it by (1 − (1 − 0.4) / width), width = 1 + 2 × steps (RAD_MEDIUM_INSULATION);
    ///  • rad_act on a living carbon: nothing below RAD_MOB_SKIN_PROTECTION (14); then amount − 9; above 1000 it burns
    ///    (amount − 1000)/1000; the body takes amount × 0.2 / max(1, rads² × 10⁻⁶) rads; both less by its RAD armour
    ///    (averaged over head, chest, arms and legs like getarmor(null, RAD)).
    /// The supermatter does not irradiate the crew yet: the bots do not put radiation suits on before going near it.
    /// </summary>
    public partial class StationSim
    {
        public const float RadBackground = 9f, RadSkinProtection = 1f / 0.2f + 9f, RadBurnThreshold = 1000f, RadWallInsulation = 0.4f, RadOverdoseReduction = 0.000001f;

        /// <summary>getarmor(null, RAD): the RAD armour (index 3) covering each of head, chest, arms and legs, averaged.</summary>
        public static float RadArmor(CrewMember c)
        {
            float head = 0f, body = 0f, limbs = 0f;
            foreach (System.Collections.Generic.KeyValuePair<string, ItemEntity> kv in c.Worn)
            {
                ItemEntity e = kv.Value;
                if (e == null || e.Def.armor == null || e.Def.armor.Length < 4) continue;
                float r = e.Def.armor[3];
                switch (kv.Key)
                {
                    case "head": case "mask": head += r; break;
                    case "suit": case "uniform": body += r; limbs += r; break;
                    case "gloves": case "feet": limbs += r * 0.5f; break;
                }
            }
            head = Mathf.Min(100f, head); body = Mathf.Min(100f, body); limbs = Mathf.Min(100f, limbs);
            return (head + body + limbs * 4f) / 6f;
        }

        /// <summary>living/rad_act.</summary>
        public void RadAct(CrewMember c, float amount)
        {
            if (c == null || c.Dead || c.IsSilicon || c.Cryo || amount < RadSkinProtection || HasTrait(c, "RADIMMUNE")) return;
            amount -= RadBackground;
            float pass = 1f - Mathf.Clamp(RadArmor(c), 0f, 100f) / 100f;
            if (amount > RadBurnThreshold) c.Burn += (amount - RadBurnThreshold) / RadBurnThreshold * pass;
            c.Radiation += amount * RadMobCoefficient / Mathf.Max(1f, c.Radiation * c.Radiation * RadOverdoseReduction) * pass;
        }

        /// <summary>radiation_pulse from a point: the own tile at full intensity, the waves around it.</summary>
        public void RadiationPulseAt(Vector2 at, float intensity, float rangeModifier = 1f)
        {
            if (intensity <= RadBackground) return;
            Int2 o = Cell(at);
            float reach = Mathf.Sqrt(intensity / RadBackground) / Mathf.Max(0.01f, rangeModifier) + 1f;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon || c.Cryo || c.InTransit) continue;
                int dx = c.Cell.x - o.x, dy = c.Cell.y - o.y;
                int steps = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                if (steps > reach) continue;
                if (steps == 0) { RadAct(c, intensity); continue; }
                float strength = steps > 1 ? intensity / Mathf.Pow(Mathf.Max(rangeModifier * steps, 1f), 2f) : intensity;
                // check_obstructions: each wall on the way thins the wave by its share of the wavefront
                for (int s = 1; s < steps; s++)
                {
                    int x = o.x + Mathf.RoundToInt(dx * (float)s / steps), y = o.y + Mathf.RoundToInt(dy * (float)s / steps);
                    if (Map.InBounds(x, y) && Map.File.turfKind[Map.Index(x, y)] == StationFile.TurfWall) strength *= 1f - (1f - RadWallInsulation) / (1f + 2f * s);
                }
                if (strength < RadBackground) continue;
                RadAct(c, Mathf.Floor(strength));
            }
        }
    }
}
