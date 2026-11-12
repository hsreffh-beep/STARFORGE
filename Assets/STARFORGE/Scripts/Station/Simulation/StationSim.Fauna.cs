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
                }
                return faunaData;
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
            // the goliath's tentacles burst out where it aimed
            if (c.Telegraph > 0f)
            {
                c.Telegraph -= dt;
                if (c.Telegraph <= 0f) TentaclesHit(c, d);
            }
            CrewMember foe = PickFoe(c, d);
            if (foe != null)
            {
                Vector2 to = foe.Position - c.Position;
                float dist = to.magnitude;
                FaceCreature(c, to);
                if (d.special == "tentacles" && c.SpecialTimer <= 0f && dist >= 2.5f && dist <= 7.5f && CanSee(c.Position, foe.Position, 8f))
                {
                    // BM goliath OpenFire: tentacles from the ground under the target (a beat to step away)
                    c.SpecialTimer = 10f;
                    c.Telegraph = 0.7f;
                    c.TentacleAt = foe.Position;
                    Effect("spark", foe.Position, foe.Position, new Color(0.9f, 0.4f, 0.2f), 0.6f);
                }
                if (d.special == "beam" && c.SpecialTimer <= 0f && dist <= 7f && CanSee(c.Position, foe.Position, 8f))
                {
                    // BM watcher: the freezing beam (basilisk projectile, 10 burn and a chill)
                    c.SpecialTimer = 3f;
                    Effect("tracer", c.Position, foe.Position, new Color(0.55f, 0.85f, 1f), 0.35f);
                    FaunaHurt(c, d, foe, 10f, true);
                    foe.BodyTemp = Mathf.Max(foe.BodyTemp - 4f, 300f);
                }
                if (dist <= 1.1f)
                {
                    c.Velocity = Vector2.zero;
                    if (c.AttackTimer <= 0f && d.damageHigh > 0f)
                    {
                        c.AttackTimer = 1.2f;
                        float dmg = d.damageLow + (float)rng.NextDouble() * (d.damageHigh - d.damageLow);
                        FaunaHurt(c, d, foe, dmg, false);
                    }
                }
                else if (d.special != "beam" || dist > 4f) MoveCreature(c, foe.Position, d.speed, dt);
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

        void FaceCreature(Creature c, Vector2 v)
        {
            if (v.sqrMagnitude < 0.0001f) return;
            c.Facing = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? (v.x > 0f ? 2 : 3) : (v.y > 0f ? 1 : 0);   // S N E W (BM dirs order)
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
                float dist = (p.Position - c.Position).magnitude;
                if (dist > d.vision || dist >= bd || !CanSee(c.Position, p.Position, d.vision + 0.5f)) continue;
                best = p;
                bd = dist;
            }
            return best;
        }

        void TentaclesHit(Creature c, FaunaDef d)
        {
            Effect("spark", c.TentacleAt, c.TentacleAt, new Color(0.55f, 0.35f, 0.25f), 0.5f);
            Sfx("punch", c.TentacleAt);
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.InTransit || (p.Position - c.TentacleAt).magnitude > 0.9f) continue;
                FaunaHurt(c, d, p, 10f + (float)rng.NextDouble() * 5f, false);
                p.Stun = Mathf.Max(p.Stun, 1.5f);   // BM: the grab pins you, shorter than the cooldown (a window to get up)
                Notice("Щупальца голиафа обвивают " + p.FirstName + "!", p);
            }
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
