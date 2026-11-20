using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A telegraphed strike on a tile (BM temp_visual/target, hierophant/blast, dragon_swoop): it is marked on the
    /// ground first and lands when its delay runs out.</summary>
    public class BossHazard
    {
        public Vector2 Pos;
        public string Kind;          // "firerain", "blast", "slam"
        public float Delay, Damage, Radius, Total;
        public bool Burn;
        public Creature Owner;
    }

    /// <summary>What a boss is in the middle of (one per megafauna).</summary>
    class BossState
    {
        public string Mode = "";     // "", "spiral", "dirshots", "swoop", "charge", "walls"
        public float Timer, Step, HealthLock;
        public int Count, Counter, Left;
        public bool Negative, Rain, Second;
        public Vector2 Target, Dir;
        public CrewMember Foe;
    }

    /// <summary>
    /// BM megafauna (simple_animal/hostile/megafauna) as bosses with their own attacks, by BM's numbers:
    ///   - Ash drake (drake.dm): fire walls (four lines of breath 10 tiles out, 28 burn, the tiles catch), fire rain (11 % of
    ///     the tiles within 9 of the target marked for 0.9 s, then a fireball), the swoop (up into the sky, untouchable,
    ///     shadowing its target for 4 s, then a slam: 95 brute and thrown 3 tiles), three swoops in a row when hurt.
    ///   - Colossus (colossus.dm): death bolts (35 brute, 5 tiles a second): the six-bolt shotgun, shots in the four then the
    ///     eight directions, random shots around it, the "Judgement" spiral (80 bolts turning 22.5° a tenth), two spirals
    ///     the opposite way below a third of its health.
    ///   - Bubblegum (bubblegum.dm): the charge (a red mark, half a second, then it throws itself at the spot: 55 brute
    ///     and thrown 3 tiles), three charges when hurt, a spray of gore that leaves blood; faster as it bleeds.
    ///   - Hierophant (hierophant.dm): cross blasts (lines of 6 marked tiles, 0.6 s, 14 damage) in the four or the eight
    ///     directions, chasers that walk the grid after the target leaving blasts, the blink (3x3 blasts where it leaves
    ///     and where it lands, 40 damage) and a burst ring around itself.
    /// Anger grows with lost health (anger_modifier = lost health / 50, up to 20) and makes the big attacks likelier.
    /// The planet rolls BM's megafauna_spawn_list (drake 4, colossus 2, bubblegum 6 - one bubblegum at most) at the
    /// SPAWN_MEGAFAUNA weight of the cave spawn list.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<BossHazard> BossHazards = new List<BossHazard>();
        readonly Dictionary<Creature, BossState> bossStates = new Dictionary<Creature, BossState>();
        /// <summary>The boss after the player right now (the HUD shows its name and health).</summary>
        public Creature BossOnPlayer;
        public int Megafauna;

        public static bool IsMegafauna(string type) { return type != null && type.Contains("/megafauna/"); }

        static string BossKind(string type)
        {
            if (type.Contains("/megafauna/dragon")) return "drake";
            if (type.Contains("/megafauna/colossus")) return "colossus";
            if (type.Contains("/megafauna/bubblegum")) return "bubblegum";
            if (type.Contains("/megafauna/hierophant")) return "hierophant";
            return "";
        }

        /// <summary>BM GLOB.megafauna_spawn_list.</summary>
        static readonly string[] MegaTypes = { "/mob/living/simple_animal/hostile/megafauna/dragon", "/mob/living/simple_animal/hostile/megafauna/colossus", "/mob/living/simple_animal/hostile/megafauna/bubblegum" };
        static readonly int[] MegaWeights = { 4, 2, 6 };

        /// <summary>A boss for a cave spawn that rolled SPAWN_MEGAFAUNA (null: none left to pick).</summary>
        string PickMegafauna(System.Random fr, bool bubblegumTaken)
        {
            int total = 0;
            for (int k = 0; k < MegaTypes.Length; k++) if (FaunaOf(MegaTypes[k]) != null && !(bubblegumTaken && k == 2)) total += MegaWeights[k];
            if (total == 0) return null;
            int roll = fr.Next(total);
            for (int k = 0; k < MegaTypes.Length; k++)
            {
                if (FaunaOf(MegaTypes[k]) == null || (bubblegumTaken && k == 2)) continue;
                roll -= MegaWeights[k];
                if (roll < 0) return MegaTypes[k];
            }
            return null;
        }

        BossState Boss(Creature c)
        {
            BossState s;
            if (!bossStates.TryGetValue(c, out s)) { s = new BossState { HealthLock = -1f }; bossStates[c] = s; }
            return s;
        }

        float Anger(Creature c, FaunaDef d) { return Mathf.Clamp((d.health - c.Health) / 50f, 0f, 20f); }


        /// <summary>A boss's turn. True: it acted (the plain fauna logic is skipped).</summary>
        bool TickMegafauna(Creature c, FaunaDef d, float dt)
        {
            string kind = BossKind(c.Type);
            if (kind == "") return false;
            BossState s = Boss(c);
            // untouchable up in the sky: what hit it is undone
            if (s.HealthLock >= 0f) { if (c.Health < s.HealthLock) c.Health = s.HealthLock; }
            if (c.Health <= 0f) { if (!c.Dead) FaunaDies(c, d); return true; }
            CrewMember foe = s.Mode != "" && s.Foe != null && !s.Foe.Dead ? s.Foe : PickFoe(c, d);
            if (foe != null && foe.IsPlayer) BossOnPlayer = c;
            else if (BossOnPlayer == c && foe == null) BossOnPlayer = null;
            if (s.Mode != "") { TickBossMove(c, d, s, kind, foe, dt); return true; }
            if (c.Lift > 0f) c.Lift = Mathf.Max(0f, c.Lift - dt * 3f);
            if (foe == null) return false;   // wanders like any beast
            s.Foe = foe;
            Vector2 to = foe.Position - c.Position;
            float dist = to.magnitude;
            FaceCreature(c, to);
            float anger = Anger(c, d);
            if (c.SpecialTimer <= 0f && dist <= 12f && CanSee(c.Position, foe.Position, 13f))
                OpenFire(c, d, s, kind, foe, anger);
            if (s.Mode != "") return true;
            // between attacks: into melee (BM melee_damage 40-50)
            float speed = d.speed;
            if (kind == "bubblegum") speed *= Mathf.Lerp(3.3f, 1f, c.Health / Mathf.Max(1f, d.health));   // move_to_delay from 10 down to 3 as it bleeds
            if (dist <= 1.6f)
            {
                c.Velocity = Vector2.zero;
                if (c.AttackTimer <= 0f && d.damageHigh > 0f)
                {
                    c.AttackTimer = 1.2f;
                    c.AttackAnim = 0.25f;
                    FaunaHurt(c, d, foe, d.damageLow + (float)rng.NextDouble() * (d.damageHigh - d.damageLow), false);
                    Shake(foe.Position, 0.15f);
                }
            }
            else if (kind != "colossus" || dist > 3f) ChaseCreature(c, foe.Position, speed, dt);
            else c.Velocity = Vector2.zero;
            return true;
        }

        /// <summary>BM OpenFire of each boss: which attack, by chance and anger.</summary>
        void OpenFire(Creature c, FaunaDef d, BossState s, string kind, CrewMember foe, float anger)
        {
            bool hurt = c.Health < d.health / 2f;
            switch (kind)
            {
                case "drake":
                    c.SpecialTimer = 2.5f;
                    if (Prob(15f + anger)) { if (hurt) StartSwoop(c, s, foe, true, 5f, 1); else FireRain(c, foe.Position); }
                    else if (Prob(10f + anger)) StartSwoop(c, s, foe, false, hurt ? 3f : 4f, hurt ? 3 : 1);
                    else { s.Mode = "walls"; s.Step = 0f; s.Count = 0; s.Timer = 0f; Sfx("fireball", c.Position); Say(c, "ревёт и выдыхает пламя!"); }
                    break;
                case "colossus":
                    if (Prob(20f + anger))
                    {
                        c.SpecialTimer = 12f;
                        Telegraph(c, new Color(1f, 1f, 1f));
                        Say(c, c.Health < d.health / 3f ? "«Вам не увернуться.»" : "«Суд.»");
                        s.Mode = "spiral"; s.Count = 80; s.Timer = 1f; s.Counter = 8; s.Negative = Random01 < 0.5f; s.Second = c.Health < d.health / 3f;
                    }
                    else if (Prob(20f)) { c.SpecialTimer = 2f; for (int k = 0; k < 30; k++) { float a = Random01 * 360f; DeathBolt(c, a); } Sfx("invoke", c.Position); }
                    else if (Prob(70f))
                    {
                        c.SpecialTimer = 1.5f;
                        float at = Mathf.Atan2(foe.Position.y - c.Position.y, foe.Position.x - c.Position.x) * Mathf.Rad2Deg;
                        foreach (float off in new[] { 12.5f, 7.5f, 2.5f, -2.5f, -7.5f, -12.5f }) DeathBolt(c, at + off);
                        Sfx("invoke", c.Position);
                    }
                    else { c.SpecialTimer = 3.5f; s.Mode = "dirshots"; s.Count = 3; s.Timer = 0f; }
                    break;
                case "bubblegum":
                    c.SpecialTimer = 1.5f;
                    if (Prob(25f)) BloodSpray(c, foe);
                    else if (Prob(30f + anger)) StartCharge(c, s, foe, hurt ? 3 : 1);
                    break;
                case "hierophant":
                    c.SpecialTimer = Mathf.Max(0.5f, 4f - anger * 0.075f);
                    float r = Random01;
                    if (r < 0.3f && (foe.Position - c.Position).magnitude > 3f) HieroBlink(c, foe.Position);
                    else if (r < 0.55f) CrossBlasts(c, foe.Position, Random01 < 0.5f ? 0 : 1, 6 + Mathf.RoundToInt(anger * 0.12f));
                    else if (r < 0.75f) { s.Mode = "chaser"; s.Target = c.Position; s.Count = 14 + Mathf.RoundToInt(anger * 0.5f); s.Timer = 0f; }
                    else if (r < 0.9f && (foe.Position - c.Position).magnitude < 5f) HieroBurst(c, 4 + Mathf.RoundToInt(anger * 0.08f));
                    else CrossBlasts(c, foe.Position, 2, 6);
                    break;
            }
        }

        /// <summary>Attacks that take more than a moment run here, a step each tick.</summary>
        void TickBossMove(Creature c, FaunaDef d, BossState s, string kind, CrewMember foe, float dt)
        {
            s.Timer -= dt;
            switch (s.Mode)
            {
                case "walls":
                    // drake fire_wall: the breath runs out a tile every tenth of a second along the four directions
                    c.Velocity = Vector2.zero;
                    s.Step += dt;
                    while (s.Step >= 0.1f && s.Count < 10)
                    {
                        s.Step -= 0.1f;
                        s.Count++;
                        foreach (Vector2 dir in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
                            FireLineTile(c, c.Position, dir, s.Count, 28f);
                    }
                    if (s.Count >= 10) s.Mode = "";
                    break;
                case "spiral":
                    c.Velocity = Vector2.zero;
                    if (s.Timer > 0f) break;   // the telegraph
                    s.Step += dt;
                    while (s.Step >= 0.1f && s.Count > 0)
                    {
                        s.Step -= 0.1f;
                        s.Count--;
                        s.Counter += s.Negative ? -1 : 1;
                        if (s.Counter > 16) s.Counter = 1;
                        if (s.Counter < 1) s.Counter = 16;
                        DeathBolt(c, s.Counter * 22.5f);
                        if (s.Second) DeathBolt(c, (17 - s.Counter) * 22.5f + 11.25f);
                        if (s.Count % 4 == 0) Sfx("invoke", c.Position);
                    }
                    if (s.Count <= 0) s.Mode = "";
                    break;
                case "dirshots":
                    c.Velocity = Vector2.zero;
                    if (s.Timer > 0f) break;
                    s.Timer = 1f;
                    float start = s.Count == 2 ? 45f : 0f;
                    for (int k = 0; k < (s.Count == 2 ? 4 : 4); k++) DeathBolt(c, start + k * 90f);
                    Sfx("invoke", c.Position);
                    if (--s.Count <= 0) s.Mode = "";
                    break;
                case "swoop":
                    TickSwoop(c, d, s, foe, dt);
                    break;
                case "charge":
                    TickCharge(c, d, s, dt);
                    break;
                case "chaser":
                    // hierophant chaser: walks the grid one tile at a time toward its target, a blast on each tile
                    if (s.Timer > 0f) break;
                    s.Timer = 0.18f;
                    if (foe == null || s.Count-- <= 0) { s.Mode = ""; break; }
                    Vector2 delta = foe.Position - s.Target;
                    Vector2 step = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? new Vector2(Mathf.Sign(delta.x), 0f) : new Vector2(0f, Mathf.Sign(delta.y));
                    Vector2 next = s.Target + step;
                    Int2 nc = Cell(next);
                    if (!Map.InBounds(nc.x, nc.y) || Map.IsSolid(nc.x, nc.y)) { s.Mode = ""; break; }
                    s.Target = next;
                    AddHazard(c, new Vector2(nc.x + 0.5f, nc.y + 0.5f), "blast", 0.6f, 14f, 0.5f, false);
                    break;
                default:
                    s.Mode = "";
                    break;
            }
        }

        // ------------------------------------------------------------ the ash drake

        /// <summary>One tile of a fire line, n tiles out; stops at walls (BM: not atmos-adjacent).</summary>
        void FireLineTile(Creature c, Vector2 from, Vector2 dir, int n, float dmg)
        {
            for (int k = 1; k <= n; k++)
            {
                Int2 t = Cell(from + dir * k);
                if (!Map.InBounds(t.x, t.y) || Map.IsSolid(t.x, t.y)) return;
            }
            Int2 cell = Cell(from + dir * n);
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            Atmos.Ignite(Map.Index(cell.x, cell.y), 700f);
            Effect("boom", at, new Vector2(0.55f, 0f), new Color(1f, 0.65f, 0.3f), 0.45f);
            foreach (CrewMember m in Crew)
                if (!m.Dead && Cell(m.Position) == cell)
                {
                    FaunaHurt(c, FaunaOf(c.Type), m, dmg, true);
                    Ignite(m, 3f);
                }
        }

        /// <summary>drake fire_rain: 11 % of the tiles within 9 of the target get a falling fireball.</summary>
        void FireRain(Creature c, Vector2 around)
        {
            Notice("С неба падает огонь!", null);
            Int2 o = Cell(around);
            for (int dy = -9; dy <= 9; dy++)
                for (int dx = -9; dx <= 9; dx++)
                {
                    if (!Prob(11f)) continue;
                    int x = o.x + dx, y = o.y + dy;
                    if (!Map.InBounds(x, y) || Map.IsSolid(x, y)) continue;
                    AddHazard(c, new Vector2(x + 0.5f, y + 0.5f), "firerain", 0.9f + Random01 * 0.3f, 10f, 0.55f, true);
                }
        }

        void StartSwoop(Creature c, BossState s, CrewMember foe, bool rain, float duration, int times)
        {
            s.Mode = "swoop";
            s.Foe = foe;
            s.Rain = rain;
            s.Timer = duration;
            s.Left = times;
            s.Step = 0f;
            s.Count = 0;
            s.HealthLock = c.Health;
            Sfx("wingflap", c.Position);
            Notice(c.Label + " взмывает высоко в небо!", null);
        }

        /// <summary>drake swoop_attack: up (0.3 s), untouchable, after its target at speed, raining fire if asked; then the
        /// red mark (0.5 s) and the slam.</summary>
        void TickSwoop(Creature c, FaunaDef d, BossState s, CrewMember foe, float dt)
        {
            c.Velocity = Vector2.zero;
            if (s.Count == 0)
            {
                c.Lift = Mathf.Min(1f, c.Lift + dt * 3.3f);
                if (foe != null) { Vector2 to = foe.Position - c.Position; c.Position += Vector2.ClampMagnitude(to, dt * 9f); FaceCreature(c, to); }
                if (s.Rain && foe != null && (s.Step += dt) >= 0.7f) { s.Step = 0f; for (int k = 0; k < 3; k++) { Vector2 r = foe.Position + new Vector2(Random01 * 8f - 4f, Random01 * 8f - 4f); Int2 rc = Cell(r); if (Map.InBounds(rc.x, rc.y) && !Map.IsSolid(rc.x, rc.y)) AddHazard(c, new Vector2(rc.x + 0.5f, rc.y + 0.5f), "firerain", 0.9f, 10f, 0.55f, true); } }
                if (s.Timer <= 0f || foe == null)
                {
                    s.Count = 1;
                    s.Timer = 0.5f;
                    s.Target = foe != null ? foe.Position : c.Position;
                    AddHazard(c, s.Target, "slam", 0.5f, 95f, 1.6f, false);
                }
            }
            else
            {
                c.Position = Vector2.MoveTowards(c.Position, s.Target, dt * 14f);
                c.Lift = Mathf.Max(0f, c.Lift - dt * 2.2f);
                if (s.Timer > 0f) return;
                c.Position = s.Target;
                c.Lift = 0f;
                if (--s.Left > 0 && foe != null) { s.Count = 0; s.Timer = 3f; return; }
                s.Mode = "";
                s.HealthLock = -1f;
            }
        }

        // ------------------------------------------------------------ the colossus

        /// <summary>colossus shoot_projectile: a death bolt at an angle (degrees, 0 east), 35 brute, 5 tiles a second.</summary>
        void DeathBolt(Creature c, float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Projectiles.Add(new Projectile { Pos = c.Position + dir * 0.8f, Dir = dir, Owner = null, Beast = c, Kind = "deathbolt", Damage = 35f, Color = new Color(1f, 0.95f, 0.75f), Speed = 5f, Range = 16f });
        }

        void Telegraph(Creature c, Color col)
        {
            c.Telegraph = 1f;
            Effect("ring", c.Position, new Vector2(3f, 0f), col, 0.8f);
        }

        // ------------------------------------------------------------ bubblegum

        void StartCharge(Creature c, BossState s, CrewMember foe, int times)
        {
            s.Mode = "charge";
            s.Foe = foe;
            s.Left = times;
            s.Count = 0;
            s.Timer = 0.5f;
            s.Target = foe.Position;
            s.Dir = (foe.Position - c.Position).normalized;
            AddHazard(c, foe.Position, "mark", 0.5f, 0f, 1.2f, false);
            Effect("ring", c.Position, new Vector2(2f, 0f), new Color(1f, 0.15f, 0.1f), 0.5f);
        }

        /// <summary>bubblegum charge: half a second's warning, then it throws itself at the marked spot, smashing into
        /// whoever is on the way (55 brute, thrown 3 tiles) and leaving a red after-image.</summary>
        void TickCharge(Creature c, FaunaDef d, BossState s, float dt)
        {
            if (s.Timer > 0f) { c.Velocity = Vector2.zero; return; }
            Vector2 before = c.Position;
            float step = dt * 18f;
            Vector2 next = Vector2.MoveTowards(c.Position, s.Target, step);
            Int2 nc = Cell(next);
            bool blocked = !Map.InBounds(nc.x, nc.y) || Map.IsSolid(nc.x, nc.y);
            if (!blocked) c.Position = next;
            c.Velocity = (c.Position - before) / Mathf.Max(dt, 0.001f);
            if ((s.Step += dt) > 0.05f) { s.Step = 0f; Effect("ring", c.Position, new Vector2(0.9f, 0f), new Color(1f, 0.1f, 0.1f), 0.3f); }
            foreach (CrewMember m in Crew)
                if (!m.Dead && (m.Position - c.Position).magnitude < 1f)
                {
                    FaunaHurt(c, d, m, 55f, false);
                    Vector2 away = (m.Position - c.Position).sqrMagnitude > 0.001f ? (m.Position - c.Position).normalized : s.Dir;
                    m.Drift += away * 8f;
                    m.Knockdown = Mathf.Max(m.Knockdown, 2f);
                    Sfx("meteorimpact", m.Position);
                    Shake(m.Position, 0.4f);
                    blocked = true;
                }
            if (blocked || (c.Position - s.Target).magnitude < 0.1f)
            {
                Sfx("meteorimpact", c.Position);
                Shake(c.Position, 0.25f);
                if (--s.Left > 0 && s.Foe != null && !s.Foe.Dead) { s.Timer = 1f; s.Target = s.Foe.Position; s.Dir = (s.Target - c.Position).normalized; AddHazard(c, s.Target, "mark", 1f, 0f, 1.2f, false); }
                else s.Mode = "";
            }
        }

        /// <summary>bubblegum blood_spray: a stream of gore ten tiles toward the target, blood on every tile.</summary>
        void BloodSpray(Creature c, CrewMember foe)
        {
            Vector2 dir = (foe.Position - c.Position).normalized;
            Notice(c.Label + " извергает поток крови!", null);
            for (int k = 1; k <= 10; k++)
            {
                Int2 t = Cell(c.Position + dir * k);
                if (!Map.InBounds(t.x, t.y) || Map.IsSolid(t.x, t.y)) break;
                AddMess(t, "fx_blood_" + (1 + rng.Next(3)));
            }
            Sfx("splat", c.Position);
        }

        // ------------------------------------------------------------ the hierophant

        /// <summary>hierophant cross blasts: walls of marked tiles from the target out - 0 the four directions, 1 the
        /// diagonals, 2 all eight.</summary>
        void CrossBlasts(Creature c, Vector2 at, int which, int range)
        {
            Int2 o = Cell(at);
            List<Int2> dirs = new List<Int2>();
            if (which != 1) { dirs.Add(new Int2(1, 0)); dirs.Add(new Int2(-1, 0)); dirs.Add(new Int2(0, 1)); dirs.Add(new Int2(0, -1)); }
            if (which != 0) { dirs.Add(new Int2(1, 1)); dirs.Add(new Int2(-1, 1)); dirs.Add(new Int2(1, -1)); dirs.Add(new Int2(-1, -1)); }
            AddHazard(c, new Vector2(o.x + 0.5f, o.y + 0.5f), "blast", 0.6f, 14f, 0.5f, false);
            foreach (Int2 d in dirs)
                for (int k = 1; k <= range; k++)
                {
                    int x = o.x + d.x * k, y = o.y + d.y * k;
                    if (!Map.InBounds(x, y) || Map.IsSolid(x, y)) break;
                    AddHazard(c, new Vector2(x + 0.5f, y + 0.5f), "blast", 0.6f + k * 0.04f, 14f, 0.5f, false);
                }
            Sfx("blind", at);
        }

        /// <summary>hierophant blink: 3x3 blasts where it stands and where it lands (40 damage), then it is there.</summary>
        void HieroBlink(Creature c, Vector2 to)
        {
            Int2 a = Cell(c.Position), b = Cell(to);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (Map.InBounds(a.x + dx, a.y + dy) && !Map.IsSolid(a.x + dx, a.y + dy)) AddHazard(c, new Vector2(a.x + dx + 0.5f, a.y + dy + 0.5f), "blast", 0.6f, 40f, 0.5f, false);
                    if (Map.InBounds(b.x + dx, b.y + dy) && !Map.IsSolid(b.x + dx, b.y + dy)) AddHazard(c, new Vector2(b.x + dx + 0.5f, b.y + dy + 0.5f), "blast", 0.6f, 40f, 0.5f, false);
                }
            Effect("ring", c.Position, new Vector2(1.5f, 0f), new Color(0.6f, 0.3f, 1f), 0.5f);
            c.Position = new Vector2(b.x + 0.5f, b.y + 0.5f);
            Effect("ring", c.Position, new Vector2(1.5f, 0f), new Color(0.6f, 0.3f, 1f), 0.5f);
            Sfx("blink", c.Position);
        }

        /// <summary>hierophant burst: rings of blasts spreading from it.</summary>
        void HieroBurst(Creature c, int range)
        {
            Int2 o = Cell(c.Position);
            for (int dy = -range; dy <= range; dy++)
                for (int dx = -range; dx <= range; dx++)
                {
                    int r = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
                    if (r == 0 || r > range || !Map.InBounds(o.x + dx, o.y + dy) || Map.IsSolid(o.x + dx, o.y + dy)) continue;
                    AddHazard(c, new Vector2(o.x + dx + 0.5f, o.y + dy + 0.5f), "blast", 0.6f + r * 0.1f, 14f, 0.5f, false);
                }
        }

        // ------------------------------------------------------------ marked tiles

        void AddHazard(Creature owner, Vector2 at, string kind, float delay, float dmg, float radius, bool burn)
        {
            BossHazards.Add(new BossHazard { Pos = at, Kind = kind, Delay = delay, Total = delay, Damage = dmg, Radius = radius, Burn = burn, Owner = owner });
        }

        void TickBossHazards(float dt)
        {
            for (int k = BossHazards.Count - 1; k >= 0; k--)
            {
                BossHazard h = BossHazards[k];
                h.Delay -= dt;
                if (h.Delay > 0f) continue;
                BossHazards.RemoveAt(k);
                FaunaDef d = h.Owner != null ? FaunaOf(h.Owner.Type) : null;
                switch (h.Kind)
                {
                    case "firerain":
                        Effect("boom", h.Pos, new Vector2(0.8f, 0f), Color.white, 0.6f);
                        Atmos.Ignite(Map.Index(Cell(h.Pos).x, Cell(h.Pos).y), 700f);
                        Sfx("fireball", h.Pos);
                        break;
                    case "blast":
                        Effect("ring", h.Pos, new Vector2(0.6f, 0f), new Color(0.75f, 0.45f, 1f), 0.3f);
                        break;
                    case "slam":
                        Effect("ring", h.Pos, new Vector2(3f, 0f), new Color(1f, 0.85f, 0.7f), 0.6f);
                        Effect("boom", h.Pos, new Vector2(1.6f, 0f), new Color(0.8f, 0.75f, 0.7f), 0.5f);
                        Sfx("meteorimpact", h.Pos);
                        Shake(h.Pos, 0.6f);
                        break;
                }
                if (h.Damage <= 0f || h.Owner == null || d == null) continue;
                foreach (CrewMember m in Crew)
                {
                    if (m.Dead || (m.Position - h.Pos).magnitude > h.Radius) continue;
                    FaunaHurt(h.Owner, d, m, h.Damage, h.Burn);
                    if (h.Kind == "firerain") Ignite(m, 2f);
                    if (h.Kind == "slam")
                    {
                        Vector2 away = (m.Position - h.Pos).sqrMagnitude > 0.01f ? (m.Position - h.Pos).normalized : Random.insideUnitCircle.normalized;
                        m.Drift += away * 10f;   // thrown clear, 3 tiles
                        m.Knockdown = Mathf.Max(m.Knockdown, 3f);
                    }
                }
            }
        }

        /// <summary>A death bolt or another beast's shot reaching a person.</summary>
        void BeastShotHits(Projectile p, CrewMember t)
        {
            FaunaDef d = FaunaOf(p.Beast.Type);
            if (d != null) FaunaHurt(p.Beast, d, t, p.Damage, false);
            else t.Brute += p.Damage;
            Effect("ring", p.Pos, new Vector2(0.5f, 0f), p.Color, 0.25f);
        }

        /// <summary>Makes a boss use one attack on a target now (the admin panel and the tests): walls, rain, swoop,
        /// triple, spiral, shotgun, dirshots, charge, spray, cross, blink, burst, chaser. False: not a boss or no such attack.</summary>
        public bool BossAttack(Creature c, string attack, CrewMember on)
        {
            if (c == null || on == null || c.Dead || BossKind(c.Type) == "") return false;
            BossState s = Boss(c);
            s.Foe = on;
            switch (attack)
            {
                case "walls": s.Mode = "walls"; s.Step = 0f; s.Count = 0; Sfx("fireball", c.Position); return true;
                case "rain": FireRain(c, on.Position); return true;
                case "swoop": StartSwoop(c, s, on, false, 2f, 1); return true;
                case "triple": StartSwoop(c, s, on, true, 2f, 3); return true;
                case "spiral": s.Mode = "spiral"; s.Count = 80; s.Timer = 1f; s.Counter = 8; s.Second = false; Telegraph(c, Color.white); return true;
                case "shotgun":
                    {
                        float at = Mathf.Atan2(on.Position.y - c.Position.y, on.Position.x - c.Position.x) * Mathf.Rad2Deg;
                        foreach (float off in new[] { 12.5f, 7.5f, 2.5f, -2.5f, -7.5f, -12.5f }) DeathBolt(c, at + off);
                        return true;
                    }
                case "dirshots": s.Mode = "dirshots"; s.Count = 3; s.Timer = 0f; return true;
                case "charge": StartCharge(c, s, on, 1); return true;
                case "spray": BloodSpray(c, on); return true;
                case "cross": CrossBlasts(c, on.Position, 2, 6); return true;
                case "blink": HieroBlink(c, on.Position); return true;
                case "burst": HieroBurst(c, 4); return true;
                case "chaser": s.Mode = "chaser"; s.Target = c.Position; s.Count = 14; s.Timer = 0f; return true;
            }
            return false;
        }

        /// <summary>A boss's line in the chat as an emote ("ревёт").</summary>
        void Say(Creature c, string what)
        {
            Notice(c.Label + " " + what, null);
        }
    }
}
