using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Ash walkers (BM lavaland/ash_walker): a lizard tribe round each necropolis nest on Lavaland, the west one and the
    /// east one. BM fills them with players from the nest's eggs; here they are beasts of the planet:
    ///   - Each nest starts with three walkers, bone spears and bone armour, who keep within 14 tiles of it and go for
    ///     anyone else who comes near (hostile fauna rules: sight, chase, melee 8–14).
    ///   - The nest feeds on the dead: a body (a beast's or a walker's) dragged or fallen within a tile and a half of it is
    ///     taken in (BM ash_walker/consume) and becomes an egg; an egg hatches a new walker after 30 s while the tribe
    ///     is under six. With no food, a lone egg is laid every five minutes while the tribe is under three.
    ///   - A nest can be broken (BM integrity 400): then no more hatch.
    /// </summary>
    public partial class StationSim
    {
        public const string AshWalkerType = "/mob/living/simple_animal/hostile/ashwalker";

        public class AshNest
        {
            public int Obj;
            public Vector2 At;
            public string Side;
            public int Eggs;
            public float EggTimer, LayTimer;
            public float Integrity = 400f;
            public bool Broken;
        }

        public readonly List<AshNest> AshNests = new List<AshNest>();

        public static Int2 CellOf(Vector2 p) { return new Int2(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)); }

        static FaunaDef ashWalkerDef;

        /// <summary>The walker as a fauna kind (its sprite is a dressed lizard drawn by CreatureView, "char:ashwalker").</summary>
        public static FaunaDef AshWalkerDef
        {
            get
            {
                if (ashWalkerDef != null) return ashWalkerDef;
                ashWalkerDef = new FaunaDef
                {
                    type = AshWalkerType, name = "пеплоходец", bmName = "ash walker", role = "hostile", special = "", sprite = "char:ashwalker", deadSprite = "",
                    loot = "/obj/item/spear/bonespear", health = 120f, damageLow = 8f, damageHigh = 14f, speed = 3.4f, vision = 8f, dirs = 4, frames = 1, fps = 1f,
                    pixelW = 32, pixelH = 32,
                };
                List<FaunaDef> l = new List<FaunaDef>(FaunaData.defs);
                if (!l.Exists(d => d.type == AshWalkerType)) { l.Add(ashWalkerDef); FaunaData.defs = l.ToArray(); faunaByType[AshWalkerType] = ashWalkerDef; }
                return ashWalkerDef;
            }
        }

        void InitAshWalkers()
        {
            FaunaDef def = AshWalkerDef;
            StationFile f = Map.File;
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (o.type == null || !o.type.StartsWith("/obj/structure/lavaland/ash_walker") || Map.Removed[k]) continue;
                StationSector sec = SectorAt(new Vector2(o.x + 0.5f, o.y + 0.5f));
                AshNest n = new AshNest { Obj = k, At = new Vector2(o.x + 0.5f, o.y + 0.5f), LayTimer = 300f };
                n.Side = sec != null ? (o.x < sec.x + sec.w / 2 ? "запад" : "восток") : "";
                AshNests.Add(n);
                for (int i = 0; i < 3; i++) HatchAshWalker(n);
            }
        }

        System.Random ashRng;

        void HatchAshWalker(AshNest n)
        {
            if (ashRng == null) ashRng = new System.Random(Seed * 97 + 5);   // their own: the shift's other dice stay as they were
            for (int t = 0; t < 12; t++)
            {
                Vector2 p = n.At + new Vector2((float)(ashRng.NextDouble() * 6 - 3), (float)(ashRng.NextDouble() * 6 - 3));
                Int2 c = Cell(p);
                if (!Map.InBounds(c.x, c.y) || Map.IsSolid(c.x, c.y) || Map.Hazard(c.x, c.y)) continue;
                Creature w = SpawnFauna(AshWalkerType, new Vector2(c.x + 0.5f, c.y + 0.5f));
                if (w != null) { w.Home = n.At; w.Label = "пеплоходец (" + n.Side + ")"; }
                return;
            }
        }

        int AshWalkersOf(AshNest n)
        {
            int k = 0;
            foreach (Creature c in Creatures) if (!c.Dead && c.Type == AshWalkerType && (c.Home - n.At).sqrMagnitude < 1f) k++;
            return k;
        }

        void TickAshWalkers(float dt)
        {
            foreach (AshNest n in AshNests)
            {
                if (n.Broken) continue;
                // the nest takes in the dead lying at it
                foreach (Creature c in Creatures)
                {
                    if (!c.Dead || c.Processed || (c.Position - n.At).sqrMagnitude > 1.5f * 1.5f) continue;
                    c.Processed = true;
                    n.Eggs++;
                    Effect("flash", c.Position, c.Position, new Color(0.9f, 0.4f, 0.2f), 0.4f);
                    Sfx("splat", n.At);
                }
                int alive = AshWalkersOf(n);
                // keep the tribe at home: a walker that strays far turns back
                foreach (Creature c in Creatures)
                    if (!c.Dead && c.Type == AshWalkerType && (c.Home - n.At).sqrMagnitude < 1f && (c.Position - n.At).sqrMagnitude > 14f * 14f && c.PreyCrew == null)
                        c.Goal = n.At;
                if (n.Eggs > 0 && alive < 6)
                {
                    n.EggTimer += dt;
                    if (n.EggTimer >= 30f) { n.EggTimer = 0f; n.Eggs--; HatchAshWalker(n); }
                }
                else if (alive < 3)
                {
                    n.LayTimer -= dt;
                    if (n.LayTimer <= 0f) { n.LayTimer = 300f; n.Eggs++; }
                }
            }
        }

        /// <summary>A blow on a nest (BM integrity 400): broken, it hatches no more.</summary>
        public string HitAshNest(CrewMember a, AshNest n, float dmg)
        {
            if (n.Broken) return "Гнездо уже разрушено.";
            n.Integrity -= dmg;
            Sfx("punch", n.At);
            if (n.Integrity > 0f) return "Вы бьёте по гнезду пеплоходцев (" + Mathf.RoundToInt(n.Integrity) + "/400).";
            n.Broken = true;
            Map.RemoveObject(n.Obj);
            if (ObjectsChanged != null) ObjectsChanged(Cell(n.At));
            Notice("Гнездо пеплоходцев (" + n.Side + ") рассыпается в пепел.");
            return "Гнездо разрушено.";
        }
    }
}
