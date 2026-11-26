using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class MoldPart { public string Kind; public Int2 Cell; public float Hp, MaxHp, Timer; public bool Full = true; }

    /// <summary>
    /// The mold (WhiteMoon modular_skyrat/modules/mold): a biohazard grows from a core in a quiet corner of the station.
    ///   - its resin creeps over the floor tile by tile (a spread every 2 s, around the core);
    ///   - as it grows it raises bulbs (burst when someone comes close: a fire mold spits burning plasma, a toxic one a
    ///     cloud of poison, an electric one an EMP; they refill) and hatcheries (they let out vermin, three at a time);
    ///   - the core has 600 integrity and grows tougher; while it lives the mold regrows, kill it and the mold withers;
    ///   - resin and structures are cut down by hand weapons, burnt by a welder or by fire.
    /// </summary>
    public partial class StationSim
    {
        public readonly HashSet<int> MoldResin = new HashSet<int>();
        public readonly List<MoldPart> MoldParts = new List<MoldPart>();
        public string MoldType;   // fire, toxic, emp
        public Color MoldColor = Color.white;
        float moldSpread, moldWither = -1f;

        public MoldPart MoldCore { get { return MoldParts.Find(p => p.Kind == "core"); } }
        public MoldPart MoldPartAt(Int2 c) { return MoldParts.Find(p => p.Cell.x == c.x && p.Cell.y == c.y); }

        public void StartMold(Int2 at)
        {
            if (MoldCore != null || !Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y)) return;
            string[] types = { "fire", "toxic", "emp" };
            MoldType = types[rng.Next(types.Length)];
            MoldColor = MoldType == "fire" ? new Color(1f, 0.55f, 0.3f) : MoldType == "toxic" ? new Color(0.55f, 0.95f, 0.4f) : new Color(0.45f, 0.7f, 1f);
            MoldParts.Add(new MoldPart { Kind = "core", Cell = at, Hp = 600f, MaxHp = 600f });
            MoldResin.Add(Map.Index(at.x, at.y));
            moldWither = -1f;
            Map.SetSolidExtra(Map.Index(at.x, at.y), true);
            StationArea a = Map.AreaAt(at.x, at.y);
            Announce("Биологическая угроза: в районе " + (a != null ? a.name : "станции") + " обнаружена агрессивная плесень. Уничтожьте ядро, пока она не разрослась.");
        }

        void TickMold(float dt)
        {
            if (MoldParts.Count == 0 && MoldResin.Count == 0) return;
            MoldPart core = MoldCore;
            if (core == null)
            {
                // withering: the resin dies back a few tiles at a time
                if (moldWither < 0f) moldWither = 0f;
                moldWither -= dt;
                if (moldWither > 0f) return;
                moldWither = 0.3f;
                int n = 0;
                foreach (int i in new List<int>(MoldResin)) { MoldResin.Remove(i); if (++n >= 6) break; }
                if (MoldResin.Count == 0) foreach (MoldPart p in MoldParts.ToArray()) KillMoldPart(p, false);
                return;
            }
            // spread
            moldSpread -= dt;
            if (moldSpread <= 0f && MoldResin.Count < 240)
            {
                moldSpread = 2f;
                List<int> edge = new List<int>(MoldResin);
                for (int tries = 0; tries < 6; tries++)
                {
                    int i = edge[rng.Next(edge.Count)];
                    Int2 c = Map.FromIndex(i);
                    int d = rng.Next(4);
                    int nx = c.x + LDx[d], ny = c.y + LDy[d];
                    if (!Map.InBounds(nx, ny) || Map.IsSolid(nx, ny) || Map.DoorAt(nx, ny) != null) continue;
                    int j = Map.Index(nx, ny);
                    if (MoldResin.Contains(j) || Map.File.turfKind[j] != StationFile.TurfFloor) continue;
                    if ((new Vector2(nx, ny) - new Vector2(core.Cell.x, core.Cell.y)).sqrMagnitude > 14f * 14f) continue;
                    MoldResin.Add(j);
                    // structures as it grows (spawn_expansion: bulbs and hatcheries around the core)
                    if ((MoldResin.Count == 20 || MoldResin.Count == 70 || MoldResin.Count == 150) && MoldPartAt(new Int2(nx, ny)) == null)
                    {
                        bool hatch = MoldResin.Count != 20 && MoldParts.FindAll(p => p.Kind == "hatchery").Count < 2;
                        MoldParts.Add(new MoldPart { Kind = hatch ? "hatchery" : "bulb", Cell = new Int2(nx, ny), Hp = hatch ? 75f : 60f, MaxHp = hatch ? 75f : 60f, Timer = 20f });
                        Map.SetSolidExtra(j, true);
                    }
                    else if (MoldResin.Count % 25 == 0) MoldParts.Add(new MoldPart { Kind = "bulb", Cell = new Int2(nx, ny), Hp = 60f, MaxHp = 60f });
                    core.MaxHp += 2f; core.Hp += 2f;
                    break;
                }
            }
            // structures
            foreach (MoldPart p in MoldParts.ToArray())
            {
                Vector2 at = new Vector2(p.Cell.x + 0.5f, p.Cell.y + 0.5f);
                if (Atmos.Fire[Map.Index(p.Cell.x, p.Cell.y)] > 0f) DamageMold(p, 15f * dt, null);
                if (p.Kind == "bulb")
                {
                    if (!p.Full) { p.Timer -= dt; if (p.Timer <= 0f) p.Full = true; continue; }
                    CrewMember near = Crew.Find(c => !c.Dead && !c.IsSilicon && (c.Position - at).sqrMagnitude < 2.3f);
                    if (near == null) continue;
                    p.Full = false;
                    p.Timer = 30f;
                    BurstMoldBulb(at);
                }
                else if (p.Kind == "hatchery")
                {
                    p.Timer -= dt;
                    if (p.Timer > 0f) continue;
                    p.Timer = 40f;
                    if (moldSpawned.FindAll(cr => cr != null && !cr.Dead).Count >= 3) continue;
                    Creature cr2 = SpawnFauna("/mob/living/simple_animal/hostile/poison/giant_spider/hunter", at + new Vector2(0f, -0.6f));
                    if (cr2 != null) { moldSpawned.Add(cr2); Effect("smoke", at, at, MoldColor, 0.7f); }
                }
            }
        }

        readonly List<Creature> moldSpawned = new List<Creature>();

        void BurstMoldBulb(Vector2 at)
        {
            Sfx("splat", at);
            Effect("smoke", at, at, MoldColor, 1f);
            Int2 c = Cell(at);
            switch (MoldType)
            {
                case "fire":
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!Map.InBounds(c.x + dx, c.y + dy)) continue;
                            int i = Map.Index(c.x + dx, c.y + dy);
                            Atmos.AddGas(i, 2f, 0f, 0f, 3f, 700f);
                            Atmos.Ignite(i, 900f);
                        }
                    break;
                case "toxic":
                    MakeSmoke(at, 2.5f, 10f, new Color(0.5f, 0.9f, 0.35f, 0.7f));
                    foreach (CrewMember m in Crew) if (!m.Dead && (m.Position - at).sqrMagnitude < 6.5f && !HasInternals(m)) m.Tox += 12f;
                    break;
                default:
                    Emp(at, 3f);
                    break;
            }
        }

        public void DamageMold(MoldPart p, float amount, CrewMember by)
        {
            p.Hp -= amount;
            if (p.Hp <= 0f) KillMoldPart(p, true);
        }

        void KillMoldPart(MoldPart p, bool loud)
        {
            if (!MoldParts.Remove(p)) return;
            Map.SetSolidExtra(Map.Index(p.Cell.x, p.Cell.y), false);
            Vector2 at = new Vector2(p.Cell.x + 0.5f, p.Cell.y + 0.5f);
            if (loud) { Sfx("splat", at); Effect("smoke", at, at, MoldColor * 0.7f, 0.8f); }
            if (p.Kind == "core") Announce("Ядро плесени уничтожено: она отмирает.");
        }

        /// <summary>A hand weapon or a lit welder on the mold: its structure on the tile, else its resin.</summary>
        public string AttackMold(CrewMember c, Int2 cell, ItemEntity h)
        {
            int i = Map.InBounds(cell.x, cell.y) ? Map.Index(cell.x, cell.y) : -1;
            MoldPart p = MoldPartAt(cell);
            if (p == null && (i < 0 || !MoldResin.Contains(i))) return null;
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.7f) return null;
            bool weld = h != null && h.Def.tool == "welder" && h.On;
            float dmg = weld ? 25f : h != null ? Mathf.Max(5f, h.Def.force) : 3f;
            Sfx(weld ? "welder" : "splat", c.Position);
            if (p != null) { DamageMold(p, dmg, c); return p.Hp <= 0f ? "Вы уничтожаете нарост." : "Вы рубите нарост плесени."; }
            if (weld || dmg >= 8f) { MoldResin.Remove(i); return "Вы счищаете смолу плесени."; }
            return "Смола слишком вязкая: нужен инструмент или сварка.";
        }
    }
}
