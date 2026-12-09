using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class FaunaDef
    {
        public string type, name, bmName, role, special, sprite, deadSprite, loot;
        public float health, damageLow, damageHigh, speed, vision;
        public int dirs, pixelW, pixelH;
        /// <summary>BM animation frames of the living state per facing (strips sprite_0..3), and their speed.</summary>
        public int frames;
        public float fps;
        public bool space;
        /// <summary>BM ranged mobs (special "ranged"): the projectile's damage and kind, ranged_cooldown_time, and the
        /// distance they keep (minimum_distance / retreat_distance).</summary>
        public float rangedDamage, rangedCooldown, keepDistance;
        public bool rangedBurn;
    }

    /// <summary>A goliath tentacle (BM temp_visual/goliath_tentacle): it bursts from the ground (Goliath_tentacle_spawn,
    /// 0.7 s), wiggles (0.3 s), grabs whoever stands on its tile, holds (1 s) and draws back (0.7 s).</summary>
    public class Tentacle
    {
        public Vector2 Pos;
        public int Stage;          // 0 spawn, 1 wiggle, 2 holding, 3 retract
        public float Timer, Age;
    }

    [Serializable] public class FaunaSpawn { public string where, type; public int count; }
    [Serializable] public class FaunaFile { public FaunaDef[] defs = new FaunaDef[0]; public FaunaSpawn[] spawns = new FaunaSpawn[0]; }

    /// <summary>
    /// BM simple animals (simple_animal / hostile): the animals mapped onto the station and Lavaland (Ian, Runtime, the
    /// goat; goliaths, legions, watchers), carp around the station, mice and roaches in maintenance. Numbers are BM's
    /// (fauna.json, import_fauna.py): maxHealth, melee_damage_lower/upper, move_to_delay, aggro_vision_range.
    /// Hostile ones go for the nearest person they see within their vision (and give up beyond their leash from home);
    /// retaliating ones (the goat, the goose) only after being hit; pets follow people about and run when hurt; critters
    /// scurry away from people. The goliath reaches with tentacles that pin you (goliath OpenFire: a telegraphed grab
    /// 3-7 tiles away, every 10 s); the watcher shoots its freezing beam (basilisk projectile, every 3 s). A crew member
    /// who is attacked hits back with what is in their hands. Dead animals drop BM's loot.
    /// </summary>
    public partial class StationSim
    {
        static FaunaFile faunaData;
        static Dictionary<string, FaunaDef> faunaByType;
        /// <summary>Bots fighting an animal that went for them (sim side only: never synced).</summary>
        readonly Dictionary<CrewMember, Creature> faunaFoes = new Dictionary<CrewMember, Creature>();
        readonly Dictionary<Creature, CrewMember> faunaGrudge = new Dictionary<Creature, CrewMember>();
        /// <summary>Goliath tentacles in the ground right now (drawn by CreatureView).</summary>
        public readonly List<Tentacle> Tentacles = new List<Tentacle>();
        readonly Dictionary<Creature, List<Int2>> faunaPath = new Dictionary<Creature, List<Int2>>();
        readonly Dictionary<Creature, float> faunaRepath = new Dictionary<Creature, float>();

        public static FaunaFile FaunaData
        {
            get
            {
                if (faunaData == null)
                {
                    TextAsset t = Resources.Load<TextAsset>("Data/fauna");
                    faunaData = t != null ? JsonUtility.FromJson<FaunaFile>(t.text) : new FaunaFile();
                    faunaByType = new Dictionary<string, FaunaDef>();
                    foreach (FaunaDef d in faunaData.defs) faunaByType[d.type] = d;
                    foreach (FaunaDef d in ZooDefs()) if (!faunaByType.ContainsKey(d.type)) faunaByType[d.type] = d;   // SierraBay12 petting zoo
                }
                return faunaData;
            }
        }

        /// <summary>SierraBay12 mods/petting_zoo animals (fox.dm, koala.dm, rabbit.dm, beasts.dm), with their art.</summary>
        static FaunaDef[] ZooDefs()
        {
            System.Func<string, string, string, string, float, float, float, float, FaunaDef> z = (type, name, sprite, role, hp, lo, hi, speed) =>
                new FaunaDef { type = type, name = name, bmName = name, role = role, health = hp, damageLow = lo, damageHigh = hi, speed = speed, vision = 7f,
                               sprite = "zoo_" + sprite, deadSprite = "zoo_" + sprite + "_dead", dirs = 4, frames = 0, pixelW = 32, pixelH = 32, special = "", loot = "/obj/item/reagent_containers/food/snacks/meat/slab" };
            return new[]
            {
                z("/mob/living/simple_animal/fox", "лиса", "fox", "critter", 30f, 0f, 0f, 3.5f),
                z("/mob/living/simple_animal/koala", "коала", "koala", "critter", 25f, 0f, 0f, 1.5f),
                z("/mob/living/simple_animal/friendly/rabbit/white", "белый кролик", "rabbit_white", "critter", 15f, 0f, 0f, 4f),
                z("/mob/living/simple_animal/friendly/rabbit/brown", "бурый кролик", "rabbit_brown", "critter", 15f, 0f, 0f, 4f),
                z("/mob/living/simple_animal/penguin", "пингвин", "penguin", "critter", 30f, 0f, 0f, 2f),
                z("/mob/living/simple_animal/hostile/gorilla", "горилла", "gorilla", "retaliate", 150f, 15f, 25f, 3f),
                z("/mob/living/simple_animal/friendly/sloth/wild", "ленивец", "sloth", "critter", 40f, 0f, 0f, 0.8f),
                z("/mob/living/simple_animal/turkey", "индейка", "turkey", "critter", 25f, 0f, 0f, 2.5f),
                z("/mob/living/simple_animal/friendly/frog", "лягушка", "frog", "critter", 8f, 0f, 0f, 3f),
                z("/mob/living/simple_animal/friendly/dogs/shiba_inu", "сиба-ину", "shiba_inu", "pet", 40f, 0f, 0f, 3.5f),
            };
        }

        /// <summary>The petting zoo's animals on the planetoid, by its climate.</summary>
        void SpawnZooAnimals()
        {
            if (Planet == null || planetGround.Count == 0) return;
            string[] pool;
            switch (Planet.air)
            {
                case "earth": pool = new[] { "/mob/living/simple_animal/friendly/rabbit/white", "/mob/living/simple_animal/friendly/rabbit/brown", "/mob/living/simple_animal/turkey", "/mob/living/simple_animal/fox", "/mob/living/simple_animal/friendly/frog" }; break;
                case "jungle": pool = new[] { "/mob/living/simple_animal/hostile/gorilla", "/mob/living/simple_animal/friendly/sloth/wild", "/mob/living/simple_animal/koala", "/mob/living/simple_animal/friendly/frog" }; break;
                case "cold": pool = new[] { "/mob/living/simple_animal/penguin", "/mob/living/simple_animal/penguin", "/mob/living/simple_animal/fox", "/mob/living/simple_animal/friendly/rabbit/white" }; break;
                default: return;
            }
            System.Random r = new System.Random(Seed * 13 + 77);
            for (int k = 0; k < 14; k++)
            {
                Int2 c = Map.FromIndex(planetGround[r.Next(planetGround.Count)]);
                if (Map.IsSolid(c.x, c.y) || IsPlanetWater(c)) continue;
                if (SpawnFauna(pool[r.Next(pool.Length)], new Vector2(c.x + 0.5f, c.y + 0.5f)) != null) PlanetFaunaCount++;
            }
        }

        public static FaunaDef FaunaOf(string type)
        {
            if (type == null) return null;
            FaunaFile f = FaunaData;
            FaunaDef d;
            return faunaByType.TryGetValue(type, out d) ? d : null;
        }

        public Creature SpawnFauna(string type, Vector2 at)
        {
            FaunaDef d = FaunaOf(type);
            if (d == null) return null;
            Creature c = new Creature { Id = nextCreatureId++, Kind = "fauna", Type = type, Label = d.name, Health = d.health, Position = at, Goal = at, Home = at, Facing = 0 };
            Creatures.Add(c);
            return c;
        }

        // ------------------------------------------------------------ round start

        void InitFauna()
        {
            if (FaunaData.defs.Length == 0) return;
            System.Random fr = new System.Random(Seed * 31 + 7);
            StationFile f = Map.File;
            // the animals on the maps (BM: Ian in the HoP's office, Runtime in medbay, the goliaths of Lavaland)
            if (f.mobs != null)
                foreach (StationMob m in f.mobs)
                {
                    if (!Map.InBounds(m.x, m.y) || Map.Away(m.x + m.y * Map.Width) || Map.IsSolid(m.x, m.y)) continue;   // a ruin not here this shift
                    SpawnFauna(m.type, new Vector2(m.x + 0.5f, m.y + 0.5f));
                }
            // and the ones that live about: carp in the space around the station, vermin in maintenance, Lavaland's beasts
            StationSector station = Array.Find(f.sectors ?? new StationSector[0], s => s.kind == "station");
            List<int> maint = new List<int>(), lavaland = new List<int>(), space = new List<int>();
            for (int i = 0; i < f.turfKind.Length; i++)
            {
                int x = i % Map.Width, y = i / Map.Width;
                if (f.turfKind[i] == StationFile.TurfFloor && !Map.IsSolid(x, y) && !Map.Hazard(x, y))
                {
                    StationArea a = Map.AreaAt(x, y);
                    if (a != null && a.name != null && a.name.Contains("Maintenance") && y < SpaceHeight) maint.Add(i);
                }
                else if (f.turfKind[i] == StationFile.TurfSpace && station != null && x >= station.x + 4 && x < station.x + station.w - 4 && y >= 4 && y < SpaceHeight - 4 && (i % 7) == 0)
                    space.Add(i);
            }
            foreach (int i in f.planetary)
            {
                int x = i % Map.Width, y = i / Map.Width;
                StationSector sec = SectorAt(new Vector2(x + 0.5f, y + 0.5f));
                if (sec != null && sec.kind == "lavaland" && !Map.IsSolid(x, y) && !Map.Hazard(x, y)) lavaland.Add(i);
            }
            // carp keep off the hull: open space with nothing built within 6 tiles
            space = space.FindAll(i => FarFromBuilt(i, 6));
            // Lavaland's beasts keep away from the mining station and the outpost (the miners' first steps are safe)
            List<Vector2> safe = new List<Vector2>();
            foreach (ShuttleCraft s in Shuttles) if (s.Lands) safe.Add(s.Center);
            if (f.levelPoints != null) foreach (StationNamedPoint p in f.levelPoints) safe.Add(new Vector2(p.x, p.y));
            lavaland = lavaland.FindAll(i => safe.TrueForAll(p => (p - new Vector2(i % Map.Width, i / Map.Width)).sqrMagnitude > 16f * 16f));
            SpawnCaveFauna(lavaland, fr);
            foreach (FaunaSpawn sp in FaunaData.spawns)
            {
                List<int> where = sp.where == "space" ? space : sp.where == "maint" ? maint : sp.where == "lavaland" ? lavaland : null;
                if (where == null || where.Count == 0) continue;
                for (int k = 0; k < sp.count; k++)
                {
                    int i = where[fr.Next(where.Count)];
                    SpawnFauna(sp.type, new Vector2(i % Map.Width + 0.5f, i / Map.Width + 0.5f));
                }
            }
        }

        /// <summary>BM cave_generator/lavaland mob_spawn_list: on the open ground of the planet, a beast at most every
        /// 12 tiles, picked by BM's weights (goliath 50, watcher 40, legion 30, shambling miner 40, imp 20, goldgrub 10).
        /// The whole planet holds up to 70 of them; ash walker nests and the outposts keep a ring of their own.</summary>
        void SpawnCaveFauna(List<int> ground, System.Random fr)
        {
            string[] types = { "/mob/living/simple_animal/hostile/asteroid/goliath/beast", "/mob/living/simple_animal/hostile/asteroid/basilisk/watcher",
                               "/mob/living/simple_animal/hostile/asteroid/hivelord/legion", "/mob/living/simple_animal/hostile/asteroid/miner",
                               "/mob/living/simple_animal/hostile/asteroid/imp", "/mob/living/simple_animal/hostile/asteroid/goldgrub" };
            int[] weights = { 50, 40, 30, 40, 20, 10 };
            const int megaWeight = 6;   // BM SPAWN_MEGAFAUNA: a boss from megafauna_spawn_list (StationSim.Megafauna)
            bool bubblegum = false;
            int total = megaWeight + TendrilWeightTotal;   // and the necropolis tendrils (StationSim.Tendrils)
            for (int k = 0; k < types.Length; k++) if (FaunaOf(types[k]) != null) total += weights[k];
            if (total == 0 || ground.Count == 0) return;
            List<int> order = new List<int>(ground);
            for (int k = order.Count - 1; k > 0; k--) { int j = fr.Next(k + 1); int t = order[k]; order[k] = order[j]; order[j] = t; }
            List<Vector2> placed = new List<Vector2>();
            foreach (int i in order)
            {
                if (placed.Count >= 70) break;
                Vector2 p = new Vector2(i % Map.Width + 0.5f, i / Map.Width + 0.5f);
                bool near = false;
                foreach (Vector2 q in placed) if ((q - p).sqrMagnitude < 12f * 12f) { near = true; break; }
                if (near) continue;
                int roll = fr.Next(total);
                if (roll < megaWeight)
                {
                    string boss = Megafauna < 3 ? PickMegafauna(fr, bubblegum) : null;
                    if (boss != null && placed.TrueForAll(q => (q - p).sqrMagnitude > 20f * 20f))
                    {
                        SpawnFauna(boss, p);
                        placed.Add(p);
                        Megafauna++;
                        if (boss.EndsWith("/bubblegum")) bubblegum = true;   // there can be only one
                    }
                    continue;
                }
                roll -= megaWeight;
                if (roll < TendrilWeightTotal)
                {
                    if (Tendrils.Count < 8 && SpawnTendril(p, fr) != null) placed.Add(p);
                    continue;
                }
                roll -= TendrilWeightTotal;
                for (int k = 0; k < types.Length; k++)
                {
                    if (FaunaOf(types[k]) == null) continue;
                    roll -= weights[k];
                    if (roll >= 0) continue;
                    SpawnFauna(types[k], p);
                    placed.Add(p);
                    break;
                }
            }
            LavalandBeasts = placed.Count;
        }

        public int LavalandBeasts;
        readonly List<Vector2> faunaWatchers = new List<Vector2>();
        float faunaWatchAt = -1f;

        /// <summary>A beast with no one within 40 tiles does not think (a planet full of them would cost every tick).</summary>
        bool FaunaAsleep(Creature c)
        {
            if (Elapsed - faunaWatchAt > 1f || faunaWatchAt < 0f)
            {
                faunaWatchAt = Elapsed;
                faunaWatchers.Clear();
                foreach (CrewMember m in Crew) if (!m.Dead) faunaWatchers.Add(m.Position);
            }
            foreach (Vector2 w in faunaWatchers) if ((w - c.Position).sqrMagnitude < 40f * 40f) return false;
            return c.PreyCrew == null;
        }

        bool FarFromBuilt(int i, int r)
        {
            int x = i % Map.Width, y = i / Map.Width;
            for (int dy = -r; dy <= r; dy += 2)
                for (int dx = -r; dx <= r; dx += 2)
                    if (Map.InBounds(x + dx, y + dy) && Map.File.turfKind[(x + dx) + (y + dy) * Map.Width] != StationFile.TurfSpace) return false;
            return true;
        }

        // ------------------------------------------------------------ life

        void TickFauna(Creature c, float dt)
        {
            FaunaDef d = FaunaOf(c.Type);
            if (d == null) return;
            c.AttackTimer -= dt;
            c.SpecialTimer -= dt;
            c.WanderTimer -= dt;
            if (c.Hurt > 0f) c.Hurt -= dt;
            if (c.Telegraph > 0f) c.Telegraph -= dt;
            if (IsMegafauna(c.Type) && TickMegafauna(c, d, dt)) return;   // bosses (StationSim.Megafauna)
            if (TickPet(c, d, dt)) return;   // a tamed animal follows its owner (StationSim.Taming)
            CrewMember foe = PickFoe(c, d);
            if (foe != null)
            {
                Vector2 to = foe.Position - c.Position;
                float dist = to.magnitude;
                FaceCreature(c, to);
                if (d.special == "tentacles" && c.SpecialTimer <= 0f && dist >= 2.5f && dist <= 7.5f && CanSee(c.Position, foe.Position, 8f))
                {
                    // BM goliath OpenFire: a tentacle under the target and three on the tiles around it, rising from the
                    // ground for a second before they grab (time to step off)
                    c.SpecialTimer = 10f;
                    c.TentacleAt = foe.Position;
                    Int2 tc = Cell(foe.Position);
                    SpawnTentacle(tc);
                    List<Int2> around = new List<Int2> { new Int2(tc.x + 1, tc.y), new Int2(tc.x - 1, tc.y), new Int2(tc.x, tc.y + 1), new Int2(tc.x, tc.y - 1) };
                    for (int k = 0; k < 3 && around.Count > 0; k++) { int pick = rng.Next(around.Count); SpawnTentacle(around[pick]); around.RemoveAt(pick); }
                    Sfx("punch", foe.Position);
                }
                if (d.special == "beam" && c.SpecialTimer <= 0f && dist <= 7f && CanSee(c.Position, foe.Position, 8f))
                {
                    // BM watcher: the freezing beam (basilisk projectile, 10 burn and a chill)
                    c.SpecialTimer = 3f;
                    Effect("tracer", c.Position, foe.Position, new Color(0.55f, 0.85f, 1f), 0.35f);
                    FaunaHurt(c, d, foe, 10f, true);
                    foe.BodyTemp = Mathf.Max(foe.BodyTemp - 4f, 300f);
                }
                if (d.special == "ranged" && c.SpecialTimer <= 0f && dist <= Mathf.Max(d.vision, 6f) && CanSee(c.Position, foe.Position, Mathf.Max(d.vision, 6f) + 1f))
                {
                    // BM hostile ranged mobs (OpenFire): their own projectile, at their own cooldown
                    c.SpecialTimer = d.rangedCooldown > 0f ? d.rangedCooldown : 3f;
                    Effect("tracer", c.Position, foe.Position, d.rangedBurn ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.9f, 0.55f), 0.25f);
                    Sfx(d.rangedBurn ? "laser" : "gunshot" + (1 + rng.Next(4)), c.Position);
                    if (rng.NextDouble() < 0.8) FaunaHurt(c, d, foe, d.rangedDamage > 0f ? d.rangedDamage : 10f, d.rangedBurn);
                }
                if (d.special == "ranged" && d.keepDistance > 0f && dist <= d.keepDistance + 0.5f && dist > 1.1f)
                {
                    c.Velocity = Vector2.zero;   // a shooter holds its range (BM minimum_distance)
                    return;
                }
                // melee in three beats: a wind-up (it stops and flashes: step back and it whiffs), the strike, a recovery
                if (c.Windup > 0f)
                {
                    c.Velocity = Vector2.zero;
                    FaceCreature(c, foe.Position - c.Position);
                    c.Windup -= dt;
                    if (c.Windup > 0f) return;
                    if (dist <= 1.35f)
                    {
                        float dmg = d.damageLow + (float)rng.NextDouble() * (d.damageHigh - d.damageLow);
                        FaunaHurt(c, d, foe, dmg, false);
                    }
                    else { c.AttackAnim = 0.25f; Sfx("punchmiss", c.Position); }
                    c.Recover = 0.45f + (float)rng.NextDouble() * 0.3f;
                    return;
                }
                if (c.Recover > 0f) { c.Recover -= dt; ChaseCreature(c, foe.Position, d.speed * 0.35f, dt); return; }
                if (dist <= 1.1f)
                {
                    c.Velocity = Vector2.zero;
                    if (c.AttackTimer <= 0f && d.damageHigh > 0f)
                    {
                        c.AttackTimer = 1.2f;
                        c.Windup = Mathf.Clamp(0.25f + d.damageHigh * 0.008f, 0.25f, 0.6f);   // the harder it hits, the longer the swing
                        c.Telegraph = c.Windup;
                    }
                }
                else if (d.special != "beam" || dist > 4f) ChaseCreature(c, foe.Position, d.speed, dt);
                else c.Velocity = Vector2.zero;   // the watcher keeps its distance and shoots
                return;
            }
            // running from people (critters, and a pet that was hurt)
            if (d.role == "critter" || (d.role == "pet" && c.Hurt > 0f))
            {
                CrewMember near = NearestPerson(c, 3f);
                if (near != null)
                {
                    Vector2 away = c.Position + (c.Position - near.Position).normalized * 3f;
                    MoveCreature(c, away, d.speed * 1.2f, dt);
                    FaceCreature(c, c.Velocity);
                    return;
                }
            }
            // a pet trots after someone nearby now and then (BM pets: "follows" its owner about)
            if (d.role == "pet")
            {
                CrewMember near = NearestPerson(c, 7f);
                if (near != null && (near.Position - c.Position).magnitude > 1.8f && (c.Id + (int)Elapsed / 20) % 3 == 0)
                {
                    MoveCreature(c, near.Position, d.speed * 0.8f, dt);
                    FaceCreature(c, c.Velocity);
                    return;
                }
            }
            // wandering about its home
            if (c.WanderTimer <= 0f)
            {
                c.WanderTimer = 3f + (float)rng.NextDouble() * 6f;
                c.Goal = c.Position;
                for (int k = 0; k < 8; k++)
                {
                    Vector2 g = c.Home + new Vector2((float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 12f - 6f);
                    Int2 gc = Cell(g);
                    if (!Map.InBounds(gc.x, gc.y) || Map.IsSolid(gc.x, gc.y) || Map.Hazard(gc.x, gc.y)) continue;
                    if ((Map.File.turfKind[gc.x + gc.y * Map.Width] == StationFile.TurfSpace) != d.space) continue;   // carp stay out in space, the rest off it
                    c.Goal = g;
                    break;
                }
            }
            if ((c.Goal - c.Position).magnitude > 0.2f) { MoveCreature(c, c.Goal, d.speed * 0.5f, dt); FaceCreature(c, c.Velocity); }
            else c.Velocity = Vector2.zero;
        }

        /// <summary>Turns it to face a way (S N E W, BM dirs order) - only on a clear lead of one axis, so sliding along a
        /// wall or a diagonal chase does not flick its picture back and forth every tick.</summary>
        void FaceCreature(Creature c, Vector2 v)
        {
            if (v.sqrMagnitude < 0.01f) return;
            float ax = Mathf.Abs(v.x), ay = Mathf.Abs(v.y);
            int f = ax > ay ? (v.x > 0f ? 2 : 3) : (v.y > 0f ? 1 : 0);
            if (f == c.Facing) return;
            bool sameAxis = (f >= 2) == (c.Facing >= 2);
            if (!sameAxis && Mathf.Max(ax, ay) < Mathf.Min(ax, ay) * 1.4f) return;   // nearly diagonal: keep the old facing
            c.Facing = f;
        }

        /// <summary>Goes after a target: straight when the way is clear, round the walls along a path otherwise
        /// (animals do not open doors).</summary>
        void ChaseCreature(Creature c, Vector2 target, float speed, float dt)
        {
            if (CanSee(c.Position, target, 40f)) { faunaPath.Remove(c); MoveCreature(c, target, speed, dt); FaceCreature(c, c.Velocity); return; }
            List<Int2> path;
            float next;
            faunaRepath.TryGetValue(c, out next);
            if (!faunaPath.TryGetValue(c, out path) || Elapsed >= next)
            {
                faunaRepath[c] = Elapsed + 1.5f;
                path = new List<Int2>();
                if (!Paths.Find(Cell(c.Position), Cell(target), null, path) || path.Count == 0) { faunaPath.Remove(c); c.Velocity = Vector2.zero; return; }
                faunaPath[c] = path;
            }
            while (path.Count > 0 && (new Vector2(path[0].x + 0.5f, path[0].y + 0.5f) - c.Position).magnitude < 0.25f) path.RemoveAt(0);
            if (path.Count == 0) { faunaPath.Remove(c); return; }
            MoveCreature(c, new Vector2(path[0].x + 0.5f, path[0].y + 0.5f), speed, dt);
            FaceCreature(c, c.Velocity);
        }

        void SpawnTentacle(Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y) || Map.IsSolid(cell.x, cell.y) || Map.Hazard(cell.x, cell.y)) return;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (Tentacles.Exists(t => (t.Pos - at).sqrMagnitude < 0.01f)) return;
            Tentacles.Add(new Tentacle { Pos = at, Stage = 0, Timer = 0.7f });
        }

        /// <summary>BM tentacle: spawn 7 ds, wiggle 3 ds, trip (whoever is on the tile: stunned 7.5 s, 15-20 brute), held
        /// 10 ds, retract 7 ds. A tile left before the trip is safe.</summary>
        void TickTentacles(float dt)
        {
            for (int k = Tentacles.Count - 1; k >= 0; k--)
            {
                Tentacle t = Tentacles[k];
                t.Age += dt;
                t.Timer -= dt;
                if (t.Timer > 0f) continue;
                switch (t.Stage)
                {
                    case 0: t.Stage = 1; t.Timer = 0.3f; break;
                    case 1:
                        bool latched = false;
                        foreach (CrewMember p in Crew)
                        {
                            if (p.Dead || p.InTransit || Cell(p.Position) != Cell(t.Pos)) continue;
                            latched = true;
                            p.Stun = Mathf.Max(p.Stun, 7.5f);   // grab_stun: shorter than the goliath's 10 s cooldown
                            p.Brute += 15f + (float)rng.NextDouble() * 5f;
                            if (!p.IsSilicon) { HitBody(null, p, "l_leg", 8f, null, Vector2.zero); Pain(p, 15f); }
                            p.HitAnim = 0.3f;
                            Notice("Щупальце голиафа хватает " + p.FirstName + "!", p);
                            if (!p.IsPlayer)
                            {
                                Creature g = Creatures.Find(x => x.Kind == "fauna" && !x.Dead && (x.TentacleAt - t.Pos).magnitude < 2f);
                                if (g != null) faunaFoes[p] = g;
                            }
                        }
                        Sfx(latched ? "punch" : "tap", t.Pos);
                        t.Stage = latched ? 2 : 3;
                        t.Timer = latched ? 1f : 0.7f;
                        break;
                    case 2: t.Stage = 3; t.Timer = 0.7f; break;
                    default: Tentacles.RemoveAt(k); break;
                }
            }
        }

        CrewMember NearestPerson(Creature c, float range)
        {
            CrewMember best = null;
            float bd = range * range;
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.InTransit) continue;
                float d = (p.Position - c.Position).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        /// <summary>Who it goes for: the one who hurt it; the nearest person it can see (hostiles), within its leash.</summary>
        CrewMember PickFoe(Creature c, FaunaDef d)
        {
            float leash = d.space ? 30f : 14f;
            CrewMember grudge;
            if (faunaGrudge.TryGetValue(c, out grudge))
            {
                if (grudge.Dead || grudge.InTransit || (grudge.Position - c.Position).magnitude > 12f || (c.Position - c.Home).magnitude > leash * 1.5f) faunaGrudge.Remove(c);
                else return grudge;
            }
            if (d.role != "hostile" || (c.Position - c.Home).magnitude > leash) return null;
            CrewMember best = null;
            float bd = float.MaxValue;
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.InTransit || p.IsSilicon && d.space) continue;
                if (c.Type == AshWalkerType && p.Faction == "ashwalker") continue;   // one of the tribe
                if (SparedByTrust(c, p)) continue;   // won over by feeding (StationSim.Taming)
                float dist = (p.Position - c.Position).magnitude;
                if (dist > d.vision || dist >= bd || !CanSee(c.Position, p.Position, d.vision + 0.5f)) continue;
                best = p;
                bd = dist;
            }
            return best;
        }

        /// <summary>A bite, a blow or a beam on a person: brute (or burn) through armour, onto a limb, with pain.</summary>
        void FaunaHurt(Creature c, FaunaDef d, CrewMember t, float dmg, bool burn)
        {
            if (t.Dead) return;
            string[] zones = { "chest", "chest", "l_arm", "r_arm", "l_leg", "r_leg", "head" };
            string zone = zones[rng.Next(zones.Length)];
            Vector2 dir = (t.Position - c.Position).normalized;
            float hit = dmg * (1f - ArmorOf(t, zone, burn ? 2 : 0) / 100f);
            if (t.IsSilicon) { t.Brute += hit; }
            else
            {
                if (burn) t.Burn += hit; else t.Brute += hit;
                HitBody(null, t, zone, hit, null, dir);
                Pain(t, hit);
                if (!burn && hit > 8f && rng.Next(4) == 0) Wound(t, zone, 0.6f);
            }
            t.HitAnim = 0.3f;
            t.HitDir = dir;
            c.AttackAnim = 0.25f;
            Sfx(burn ? "laser" : "punch", t.Position);
            Notice(Cap(d.name) + (burn ? " бьёт лучом " : " кусает ") + t.FirstName + ".", t);
            if (!t.IsPlayer) faunaFoes[t] = c;   // they hit back
        }

        static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        /// <summary>Someone hit an animal: it turns on them (retaliating animals, pets run), and it may die and drop its loot.</summary>
        void FaunaStruck(CrewMember a, Creature c)
        {
            FaunaDef d = FaunaOf(c.Type);
            if (d == null) return;
            c.Hurt = 6f;
            if (a != null && (d.role == "hostile" || d.role == "retaliate")) faunaGrudge[c] = a;
            if (a != null && c.Trust > 0f) { c.Trust = Mathf.Max(0f, c.Trust - (c.Owner == a ? 30f : 10f)); if (c.Owner == a && c.Trust < TrustTamed) c.Owner = null; }
            if (c.Health <= 0f) FaunaDies(c, d);
        }

        void FaunaDies(Creature c, FaunaDef d)
        {
            if (c.Processed) return;
            c.Processed = true;   // loot once
            c.Dead = true;
            c.Velocity = Vector2.zero;
            faunaGrudge.Remove(c);
            if (!string.IsNullOrEmpty(d.loot) && (d.role == "hostile" || d.role == "grazer"))
            {
                ItemDef l = Content.Item(d.loot);
                if (l != null) SpawnItem(l, c.Position + new Vector2(0.2f, -0.2f), true);
            }
        }

        /// <summary>The crew bots an animal went for hit back with whatever they hold (an unarmed one too).</summary>
        void TickFaunaFoes(float dt)
        {
            if (faunaFoes.Count == 0) return;
            List<CrewMember> done = null;
            foreach (KeyValuePair<CrewMember, Creature> kv in faunaFoes)
            {
                CrewMember b = kv.Key;
                Creature f = kv.Value;
                if (b.Dead || b.IsPlayer || f.Dead || (f.Position - b.Position).magnitude > 1.6f || b.Stun > 0f || b.Cuffed) { (done = done ?? new List<CrewMember>()).Add(b); continue; }
                b.FaunaSwing -= dt;
                if (b.FaunaSwing > 0f) continue;
                b.FaunaSwing = 1.1f;
                HitCreature(b, f, b.HeldItem);
            }
            if (done != null) foreach (CrewMember b in done) faunaFoes.Remove(b);
        }
    }
}
