using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// When things go wrong, they go wrong properly (BM explosion.dm, fire_stacks / on_fire):
    ///   - An explosion is a wave, not a circle of numbers. It runs out from the centre at about 14 tiles a second, and
    ///     walls and shut doors soak it up: each solid tile on the way costs the blast 3 tiles of reach, so a room next
    ///     door is shaken while the one it went off in is wrecked.
    ///   - The zones are BM's. Devastation (a quarter of the reach) tears the floor open to space, levels walls and smashes
    ///     everything. Heavy (half) cracks walls, strips tiles, throws people hard and maims them. Light (all of it) blows
    ///     out windows and lamps and knocks people flat. Further out, people are blinded by the flash if they see it, and
    ///     deafened, their ears ringing.
    ///   - Loose things fly outward. A fireball, a shockwave ring and debris go out with the wave; smoke hangs after it; the
    ///     floor is scorched. Far away, a deep rumble and a tremor.
    ///   - Burning people: a person standing in fire (or caught by the fireball) catches it. Burning hurts every second,
    ///     the flames spread to whoever they touch, to gas around, and keep going while there is air. Stop, drop and roll
    ///     (lying down) beats them out; no air, a shower or water does too. Burning bots panic and roll.
    /// </summary>
    public partial class StationSim
    {
        class BlastWave
        {
            public Vector2 At;
            public float Power, Dev, Heavy, Light, Flash, Flame, Radius, Age;
            public bool Fire;
            public CrewMember By;
            public List<KeyValuePair<float, int>> Tiles;   // blast distance, tile
            public int Next;
            public HashSet<CrewMember> HitCrew = new HashSet<CrewMember>();
            public HashSet<Creature> HitBeasts = new HashSet<Creature>();
        }

        readonly List<BlastWave> blasts = new List<BlastWave>();

        /// <summary>Tests that look at an explosion's result straight after it: the whole wave at once.</summary>
        public static bool InstantBlasts;
        public int BlastsRunning { get { return blasts.Count; } }

        /// <summary>BM explosion(): radius is the light range; power 0..1 scales the damage.</summary>
        public void Explosion(Vector2 at, int radius, float power, bool fire, CrewMember by)
        {
            PrimeGibtoniteNear(at, radius);   // ex_act on gibtonite ore: a chain reaction
            radius = Mathf.Clamp(radius, 1, 14);
            BlastWave b = new BlastWave { At = at, Power = Mathf.Clamp(power, 0.1f, 1.5f), Fire = fire, By = by, Light = radius };
            b.Heavy = Mathf.Max(0.8f, radius * 0.5f);
            b.Dev = power >= 0.5f ? Mathf.Max(0.6f, radius * 0.25f) : 0f;
            b.Flash = radius * 1.6f + 2f;
            b.Flame = fire ? radius * 0.8f : 0f;
            b.Tiles = BlastDistances(Cell(at), b.Light + 0.5f);
            BurstInflatables(at, b.Heavy + 1f);   // membranes burst in the blast (StationSim.Inflatables)
            blasts.Add(b);
            if (InstantBlasts) { b.Age = 60f; TickBlasts(0f); }
            // the moment it goes: the fireball, the shockwave, the debris, the noise
            float scale = 0.9f + radius * 0.35f;
            Effect("boom", at, new Vector2(scale, 0f), new Color(1f, 0.85f, 0.6f), 0.7f);
            Effect("ring", at, new Vector2(b.Light + 1f, 0f), new Color(1f, 0.85f, 0.6f), 0.55f);
            int pieces = 6 + radius * 2;
            for (int k = 0; k < pieces; k++)
            {
                float ang = Random01 * Mathf.PI * 2f, dist = 1.5f + Random01 * (b.Heavy + 2f);
                Vector2 to = at + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                Effect("debris:" + DirIndex8(to - at), at, to, Color.white, 0.45f + Random01 * 0.4f);
            }
            for (int k = 0; k < 6 + radius; k++) Effect("spark", at + RandInCircle() * radius * 0.6f, at, new Color(1f, 0.55f, 0.2f), 0.5f + Random01 * 0.4f);
            Sfx(radius >= 4 ? "explosion2" : "explosion1", at);
            if (Player != null)
            {
                float d = (Player.Position - at).magnitude;
                if (d > b.Light + 4f && d < 60f) Sfx("explosionfar", Player.Position);   // the rumble from far off
                float shake = Mathf.Clamp01((0.3f + radius * 0.12f) * Mathf.Clamp01(1f - d / (12f + radius * 4f)));
                if (shake > PendingShake) PendingShake = shake;
            }
            MakeSmoke(at, Mathf.Max(1.5f, radius * 0.6f), 6f + radius * 1.5f, new Color(0.18f, 0.16f, 0.15f));
        }

        static int DirIndex8(Vector2 v)
        {
            float a = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            // BM dirs order in the strip: S N E W SE SW NE NW
            if (a >= -22.5f && a < 22.5f) return 2;
            if (a >= 22.5f && a < 67.5f) return 6;
            if (a >= 67.5f && a < 112.5f) return 1;
            if (a >= 112.5f && a < 157.5f) return 7;
            if (a >= -67.5f && a < -22.5f) return 4;
            if (a >= -112.5f && a < -67.5f) return 0;
            if (a >= -157.5f && a < -112.5f) return 5;
            return 3;
        }

        /// <summary>How far the blast has to go to each tile: open tiles cost their length, a wall or a shut door 3 more
        /// (BM explosion_block). Tiles out of reach are left out. Sorted nearest first.</summary>
        List<KeyValuePair<float, int>> BlastDistances(Int2 c0, float reach)
        {
            int W = Map.Width;
            Dictionary<int, float> dist = new Dictionary<int, float>();
            List<KeyValuePair<float, int>> open = new List<KeyValuePair<float, int>>();
            int s0 = Map.Index(c0.x, c0.y);
            dist[s0] = 0f;
            open.Add(new KeyValuePair<float, int>(0f, s0));
            int[] dx = { 1, -1, 0, 0, 1, 1, -1, -1 }, dy = { 0, 0, 1, -1, 1, -1, 1, -1 };
            while (open.Count > 0)
            {
                // the nearest open tile (small sets: a linear pick is fine)
                int bi = 0;
                for (int k = 1; k < open.Count; k++) if (open[k].Key < open[bi].Key) bi = k;
                KeyValuePair<float, int> cur = open[bi];
                open.RemoveAt(bi);
                float cd;
                if (dist.TryGetValue(cur.Value, out cd) && cd < cur.Key) continue;
                int x = cur.Value % W, y = cur.Value / W;
                bool blocking = Map.IsSolid(x, y) && cur.Value != s0;
                if (blocking && cur.Key > 0.5f) continue;   // the blast stops in a wall: it hits it but goes no further through it
                for (int k = 0; k < 8; k++)
                {
                    int nx = x + dx[k], ny = y + dy[k];
                    if (!Map.InBounds(nx, ny)) continue;
                    int j = nx + ny * W;
                    float step = k < 4 ? 1f : 1.414f;
                    if (Map.IsSolid(nx, ny)) step += 3f;
                    float nd = cur.Key + step;
                    if (nd > reach) continue;
                    float old;
                    if (dist.TryGetValue(j, out old) && old <= nd) continue;
                    dist[j] = nd;
                    if (!Map.IsSolid(nx, ny) || nd <= reach) open.Add(new KeyValuePair<float, int>(nd, j));
                }
            }
            List<KeyValuePair<float, int>> l = new List<KeyValuePair<float, int>>(dist.Count);
            foreach (KeyValuePair<int, float> kv in dist) l.Add(new KeyValuePair<float, int>(kv.Value, kv.Key));
            l.Sort((a, b) => a.Key.CompareTo(b.Key));
            return l;
        }

        void TickBlasts(float dt)
        {
            for (int bi = blasts.Count - 1; bi >= 0; bi--)
            {
                BlastWave b = blasts[bi];
                b.Age += dt;
                b.Radius = b.Age * 14f;
                while (b.Next < b.Tiles.Count && b.Tiles[b.Next].Key <= b.Radius)
                {
                    BlastTile(b, b.Tiles[b.Next].Value, b.Tiles[b.Next].Key);
                    b.Next++;
                }
                // people and beasts, as the wave reaches them
                foreach (CrewMember c in Crew)
                {
                    if (b.HitCrew.Contains(c) || c.InMachine != null) continue;
                    float d = (c.Position - b.At).magnitude;
                    if (d > b.Radius) continue;
                    b.HitCrew.Add(c);
                    BlastPerson(b, c, BlastDistanceAt(b, c.Cell, d));
                }
                foreach (Creature cr in Creatures)
                {
                    if (cr.Dead || b.HitBeasts.Contains(cr)) continue;
                    float d = (cr.Position - b.At).magnitude;
                    if (d > b.Radius) continue;
                    b.HitBeasts.Add(cr);
                    float bd = BlastDistanceAt(b, Cell(cr.Position), d);
                    if (bd > b.Light) continue;
                    cr.Health -= (bd <= b.Dev ? 200f : bd <= b.Heavy ? 80f : 25f) * b.Power;
                    cr.Hurt = 6f;
                }
                if (b.Radius > b.Flash + 1f) blasts.RemoveAt(bi);
            }
        }

        /// <summary>The blast distance to a tile from the wave's table, else the straight distance plus a wall's worth.</summary>
        float BlastDistanceAt(BlastWave b, Int2 cell, float straight)
        {
            int i = Map.InBounds(cell.x, cell.y) ? Map.Index(cell.x, cell.y) : -1;
            foreach (KeyValuePair<float, int> kv in b.Tiles) if (kv.Value == i) return kv.Key;
            return straight + 3f;   // behind something the wave did not reach directly
        }

        void BlastTile(BlastWave b, int i, float d)
        {
            Int2 c = Map.FromIndex(i);
            int sev = d <= b.Dev ? 1 : d <= b.Heavy ? 2 : 3;
            float chance = sev == 1 ? 1f : sev == 2 ? 0.6f : 0.15f;
            foreach (int k in Map.ObjectsAt(c.x, c.y).ToArray())
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                bool glass = o.kind == "window" || o.kind == "grille";
                if (Breakable(o) && (glass || Random01 < chance)) Break(k, b.By);   // windows always go
            }
            if (sev <= 2) DamageWall(c, (sev == 1 ? 400f : 150f) * b.Power, b.By, "explosion");
            int ti = i;
            if (Map.File.turfKind[ti] == StationFile.TurfFloor)
            {
                if (sev == 1 && Random01 < 0.7f) Breach(c, "взрыв");
                else if (sev <= 2 && Random01 < 0.35f) StripTile(c);
                if (sev <= 2 && Random01 < 0.5f) AddMess(c, "fx_scorch");
            }
            // lamps blow out in the light zone
            if (sev <= 3)
                foreach (LightSource l in Lights)
                    if (l.Info.x == c.x && l.Info.y == c.y && !l.Broken && Random01 < (sev == 3 ? 0.5f : 1f)) { l.Broken = true; PowerDirty = true; }
            // loose things fly outward
            List<ItemEntity> items = ItemsAt(c);
            if (items != null)
                foreach (ItemEntity e in items.ToArray())
                {
                    if (e.Def.anchored) continue;
                    if (sev == 1 && Random01 < 0.3f) { Destroy(e); continue; }
                    Vector2 dir = e.Pos - b.At;
                    if (dir.sqrMagnitude < 0.01f) dir = RandInCircle();
                    dir.Normalize();
                    float fly = sev == 1 ? 4f : sev == 2 ? 2.5f : 1f;
                    Vector2 to = e.Pos;
                    for (float t = 0.25f; t <= fly; t += 0.25f)
                    {
                        Vector2 q = e.Pos + dir * t;
                        if (Map.IsSolid(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y))) break;
                        to = q;
                    }
                    if ((to - e.Pos).sqrMagnitude > 0.04f) { RemoveFromCell(e); e.Pos = to; AddToCell(e); if (ItemsChanged != null) ItemsChanged(Cell(to)); }
                }
            // fire: the fireball sets the air alight
            if (b.Fire && d <= b.Flame && !Atmos.IsBlocked(i) && Random01 < 0.75f)
            {
                Atmos.AddGas(i, 0f, 0f, 0f, 1.5f, 600f);
                Atmos.Ignite(i, 800f);
            }
            // now and then, a smaller burst along the way
            if (sev <= 2 && Random01 < 0.05f) Effect("boom", new Vector2(c.x + 0.5f, c.y + 0.5f), new Vector2(0.6f, 0f), new Color(1f, 0.8f, 0.5f), 0.45f);
        }

        void BlastPerson(BlastWave b, CrewMember c, float d)
        {
            Vector2 away = (c.Position - b.At).sqrMagnitude > 0.01f ? (c.Position - b.At).normalized : Vector2.up;
            if (d <= b.Light)
            {
                int sev = d <= b.Dev ? 1 : d <= b.Heavy ? 2 : 3;
                float dmg = (sev == 1 ? 110f : sev == 2 ? 45f : 15f) * b.Power;
                float shield = Mathf.Clamp01(1f - ArmorOf(c, "chest", 0) / 200f);   // heavy armour takes a little of it
                c.Brute += dmg * 0.6f * shield;
                c.Burn += dmg * 0.4f * shield;
                c.Knockdown = Mathf.Max(c.Knockdown, sev == 1 ? 8f : sev == 2 ? 5f : 2.5f);
                c.HitDir = away;
                c.HitAnim = 0.35f;
                c.Drift += away * (sev == 1 ? 12f : sev == 2 ? 8f : 4f);
                if (sev == 1 && Random01 < 0.6f) Dismember(c, 2 + RandRange(0, 4), away, b.By);
                else if (sev == 2 && Random01 < 0.15f) Dismember(c, 2 + RandRange(0, 4), away, b.By);
                if (sev <= 2) Splatter(c, away, 4);
                Pain(c, dmg);
                if (b.Fire && d <= b.Flame) Ignite(c, sev == 1 ? 12f : 8f);
                if (c.LastAttacker == null && b.By != null && b.By != c) { c.LastAttacker = b.By; c.LastAttackTime = Elapsed; }
            }
            if (d <= b.Flash)
            {
                // the bang: ears ring, a flash for anyone looking
                Soundbang(c, d <= b.Heavy ? 6f : 2f, d <= b.Light ? 14f : 6f);
                if (!EyesProtected(c) && CanSee(b.At, c.Position, b.Flash + 0.5f)) c.FlashBlind = Mathf.Max(c.FlashBlind, d <= b.Light ? 3f : 1.5f);
            }
        }

        // ------------------------------------------------------------ burning people

        public const float MaxFireStacks = 20f;

        /// <summary>Sets a person alight (BM IgniteMob, adjust_fire_stacks).</summary>
        public void Ignite(CrewMember c, float stacks)
        {
            if (c == null || c.Dead && c.FireStacks > 0f) return;
            c.FireStacks = Mathf.Min(MaxFireStacks, Mathf.Max(c.FireStacks, stacks));
            if (c.OnFire) return;
            c.OnFire = true;
            Sfx("firelight", c.Position);
            if (!c.Dead && !c.IsSilicon) Emote(c, "вспыхивает и кричит от боли!");
            if (c.IsPlayer) Notice("Вы горите! Падайте и катайтесь (лечь) или ищите воду!");
        }

        public void ExtinguishPerson(CrewMember c)
        {
            if (c == null || !c.OnFire) return;
            c.OnFire = false;
            c.FireStacks = 0f;
            Sfx("firesnuff", c.Position);
        }

        static bool Fireproof(CrewMember c)
        {
            ItemEntity s;
            return c.Worn.TryGetValue("suit", out s) && s != null && s.Def.type != null && (s.Def.type.Contains("/fire") || s.Def.type.Contains("atmos") || s.Def.type.Contains("bomb"));
        }

        void TickBurning(float dt)
        {
            foreach (CrewMember c in Crew)
            {
                if (c.InMachine != null || !Map.InBounds(c.Cell.x, c.Cell.y)) continue;
                int i = Map.Index(c.Cell.x, c.Cell.y);
                // standing in fire catches it
                if (!c.OnFire && Atmos.Fire[i] > 0f && !Fireproof(c) && Random01 < dt * 0.8f) Ignite(c, 4f + Atmos.Fire[i] * 0.01f);
                if (!c.OnFire) continue;
                bool air = Atmos.PartialO2(i) > 1f;
                bool wet = Atmos.H2O[i] > 0.25f || ShowerOn(c.Cell);
                if (!air || wet || c.FireStacks <= 0f) { ExtinguishPerson(c); continue; }
                float k = Fireproof(c) ? 0.15f : 1f;
                c.Burn += (0.9f + c.FireStacks * 0.12f) * dt * k;
                c.BodyTemp = Mathf.Min(c.BodyTemp + 8f * dt * k, 420f);
                c.FireStacks -= 0.08f * dt;
                // stop, drop and roll (BM resist while on fire: spin and pat the flames out)
                if (c.Lying && !c.Dead) c.FireStacks -= 1.6f * dt;
                // the flames heat the air and light anything that will burn round them
                if (Random01 < dt * 0.6f) Atmos.Ignite(i, 700f);
                if (Atmos.Temp[i] < 450f) Atmos.Temp[i] = Mathf.Lerp(Atmos.Temp[i], 450f, dt * 0.2f);
                // and spread to whoever they touch
                foreach (CrewMember o in Crew)
                    if (o != c && !o.OnFire && o.InMachine == null && (o.Position - c.Position).sqrMagnitude < 0.8f * 0.8f && Random01 < dt * 0.25f)
                        Ignite(o, c.FireStacks * 0.5f);
                // a burning bot panics: it drops and rolls
                if (!c.IsPlayer && !c.Dead && !c.Lying && Random01 < dt * 0.7f) c.Knockdown = Mathf.Max(c.Knockdown, 1.6f);
                if (!c.Dead && Random01 < dt * 0.15f) Sfx("scream_m", c.Position);
            }
        }

        bool ShowerOn(Int2 cell)
        {
            foreach (Machine m in machinesByClass("shower")) if (m.On && m.X == cell.x && m.Y == cell.y) return true;
            return false;
        }
    }
}
