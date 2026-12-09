using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The hull shield (SierraBay12 code/modules/shield_generators, hyperkinetic mode): a generator in engineering, switched
    /// on by hand, draws power while its area has it and stores up to 5 MJ; switched on, a field stands on the open space
    /// along the station's hull. A meteor that reaches it is stopped there, at ENERGY_PER_HP (40 kJ for each point of
    /// damage it would have done); when the store cannot pay, the field overloads and is down for 30 s.
    /// </summary>
    public partial class StationSim
    {
        public const string ShieldGenType = "/obj/machinery/power/shield_generator";
        public const float ShieldMaxEnergy = 5000f, ShieldCharge = 120f, EnergyPerHp = 40f;   // kJ, kJ/s, kJ
        public float ShieldEnergy;
        public float ShieldDownUntil;
        public readonly List<KeyValuePair<Vector2, float>> ShieldImpacts = new List<KeyValuePair<Vector2, float>>();
        HashSet<int> hullField;

        public Machine HullShieldGen { get { List<Machine> l = MachinesOf("shieldgen"); return l.Count > 0 ? l[0] : null; } }
        public bool ShieldUp { get { Machine g = HullShieldGen; return g != null && g.On && !g.Broken && Elapsed >= ShieldDownUntil && ShieldEnergy > 0f; } }

        /// <summary>Space tiles touching the station's hull (the shield's segments).</summary>
        HashSet<int> HullField()
        {
            if (hullField != null) return hullField;
            hullField = new HashSet<int>();
            int top = Mathf.Min(SpaceHeight, Map.Height);
            for (int y = 1; y < top - 1; y++)
                for (int x = 1; x < Map.Width - 1; x++)
                {
                    int i = Map.Index(x, y);
                    if (Map.File.turfKind[i] != StationFile.TurfSpace || !OnStation(x, y)) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int j = Map.Index(x + LDx[d], y + LDy[d]);
                        if (Map.File.turfKind[j] != StationFile.TurfSpace) { hullField.Add(i); break; }
                    }
                }
            return hullField;
        }

        /// <summary>The generator stands in the engineering storage at round start, switched off.</summary>
        void PlaceShieldGenerator()
        {
            if (HullShieldGen != null) return;
            int area = System.Array.FindIndex(Map.File.areas, a => a.path == "/area/storage/tech" || a.path == "/area/engine/storage" || a.path == "/area/engineering/storage");
            if (area < 0) area = System.Array.FindIndex(Map.File.areas, a => (a.department ?? "") == "engineering");
            if (area < 0) return;
            for (int i = 0; i < Map.File.area.Length; i++)
            {
                if (Map.File.area[i] != area || Map.File.turfKind[i] != StationFile.TurfFloor) continue;
                Int2 c = Map.FromIndex(i);
                if (Map.IsSolid(c.x, c.y) || Map.DoorAt(c.x, c.y) != null || MachineAt(c) != null || Map.ObjectsAt(c.x, c.y).Exists(k => !Map.Removed[k])) continue;
                Machine m = PlaceTemplateMachineForTest(ShieldGenType, c);
                if (m != null) { m.On = false; Map.RecomputeCell(c.x, c.y); }
                return;
            }
        }

        public string ToggleShield(CrewMember c, Machine m)
        {
            m.On = !m.On;
            Sfx("button", m.Center);
            if (m.On) Announce("Генератор щита корпуса запущен: поле встаёт вдоль обшивки.");
            return m.On ? "Генератор щита включён. Заряд: " + Mathf.RoundToInt(ShieldEnergy / ShieldMaxEnergy * 100f) + "%." : "Генератор щита выключен.";
        }

        void TickShield(float dt)
        {
            Machine g = HullShieldGen;
            if (g == null) return;
            if (!g.Broken && Powered(g)) ShieldEnergy = Mathf.Min(ShieldMaxEnergy, ShieldEnergy + ShieldCharge * dt);
            for (int k = ShieldImpacts.Count - 1; k >= 0; k--) if (Elapsed - ShieldImpacts[k].Value > 1.2f) ShieldImpacts.RemoveAt(k);
        }

        /// <summary>A meteor about to enter a tile: the shield stops it there if it can pay for it.</summary>
        bool ShieldStops(Meteor m, Int2 c)
        {
            if (!ShieldUp || !Map.InBounds(c.x, c.y) || !HullField().Contains(Map.Index(c.x, c.y))) return false;
            float cost = Mathf.Max(1, m.Hits) * Mathf.Max(1, m.HitPwr) * 10f * EnergyPerHp / 10f;
            Vector2 at = new Vector2(c.x + 0.5f, c.y + 0.5f);
            if (ShieldEnergy < cost)
            {
                ShieldEnergy = 0f;
                ShieldDownUntil = Elapsed + 30f;
                Announce("Щит корпуса перегружен и отключился на 30 секунд!");
                Sfx("zap", at);
                return false;
            }
            ShieldEnergy -= cost;
            m.Gone = true;
            ShieldImpacts.Add(new KeyValuePair<Vector2, float>(at, Elapsed));
            Sfx("zap", at);
            Effect("spark", at, at, new Color(0.45f, 0.75f, 1f), 0.5f);
            return true;
        }
    }
}
