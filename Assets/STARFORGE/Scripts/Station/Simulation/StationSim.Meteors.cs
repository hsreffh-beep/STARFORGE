using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A meteor in flight (BM /obj/effect/meteor, gamemodes/meteor/meteors.dm).</summary>
    public class Meteor
    {
        public int Id;
        public string Kind;          // dust, medium, big, flaming, irradiated
        public string Icon;          // meteor.dmi icon_state
        public Vector2 Pos, Dir;
        public Int2 Dest;
        public int Hits, HitPwr, DropAmt;
        public bool Heavy;
        public string Sound, Drop;
        public float StepTimer, Life;
        public bool Gone;
    }

    /// <summary>The meteor wave event (BM events/meteor_wave.dm).</summary>
    public class MeteorWave
    {
        public string Name;          // normal, threatening, catastrophic
        public int Dir;              // 0 north, 1 south, 2 east, 3 west: the side they come from
        public float StartIn;        // seconds to the first volley
        public float Left;           // seconds of volleys left
        public float VolleyTimer;
    }

    public partial class StationSim
    {
        // BM meteors.dm: walk_towards(src, dest, delay = 1) — one tile every decisecond
        public const float MeteorStep = 0.1f;
        public const float MeteorLifetime = 180f;   // DEFAULT_METEOR_LIFETIME 1800 ds
        const int MeteorEdge = 12;                   // TRANSITIONEDGE 7 + MAP_EDGE_PAD 5

        public readonly List<Meteor> Meteors = new List<Meteor>();
        public MeteorWave Wave;
        int meteorIds;

        // GLOB.meteors_normal / meteors_threatening / meteors_catastrophic (tunguska left out: it is a station-killer)
        static readonly string[] WaveKinds = { "dust", "medium", "big", "flaming", "irradiated" };
        static readonly int[] WeightsNormal = { 3, 8, 3, 1, 3 };
        static readonly int[] WeightsThreatening = { 0, 4, 8, 3, 3 };
        static readonly int[] WeightsCatastrophic = { 0, 5, 75, 10, 10 };

        static readonly string[] SideNames = { " с северной стороны", " с южной стороны", " с восточной стороны", " с западной стороны" };

        /// <summary>
        /// Starts a meteor wave (BM meteor_wave setup: start_when 150 director ticks of 2 s = 5 minutes, then 60 ticks of
        /// volleys; every 3rd tick spawn_meteors(5) from one side). The announcement names the side and the time.
        /// </summary>
        public void StartMeteorWave(string name, int dir, float startIn)
        {
            if (dir < 0 || dir > 3) dir = RandRange(0, 4);
            Wave = new MeteorWave { Name = name, Dir = dir, StartIn = startIn, Left = 120f, VolleyTimer = 0f };
            Announce("ВНИМАНИЕ: МЕТЕОРЫ. Метеоры были обнаружены на пути столкновения со станцией -" + SideNames[dir] + ". Время до столкновения: " + Mathf.RoundToInt(startIn) + " секунд.");
            if ((name == "threatening" || name == "catastrophic") && Alert == AlertLevel.Green) Alert = AlertLevel.Blue;   // BM raises to orange; we have no orange
        }

        void TickMeteors(float dt)
        {
            if (Wave != null)
            {
                if (Wave.StartIn > 0f) Wave.StartIn -= dt;
                else
                {
                    Wave.Left -= dt;
                    Wave.VolleyTimer -= dt;
                    if (Wave.VolleyTimer <= 0f)
                    {
                        Wave.VolleyTimer = 6f;   // ISMULTIPLE(activeFor, 3) at SSevents wait 2 s
                        int[] w = Wave.Name == "catastrophic" ? WeightsCatastrophic : Wave.Name == "threatening" ? WeightsThreatening : WeightsNormal;
                        for (int k = 0; k < 5; k++) SpawnMeteor(WaveKinds[PickWeight(w)], Wave.Dir);
                    }
                    if (Wave.Left <= 0f) { Wave = null; Announce("Метеоритный поток миновал станцию."); }
                }
            }
            for (int i = Meteors.Count - 1; i >= 0; i--)
            {
                Meteor m = Meteors[i];
                m.Life += dt;
                m.StepTimer += dt;
                while (!m.Gone && m.StepTimer >= MeteorStep)
                {
                    m.StepTimer -= MeteorStep;
                    StepMeteor(m);
                }
                if (m.Life > MeteorLifetime) m.Gone = true;
                if (m.Gone) Meteors.RemoveAt(i);
            }
        }

        int PickWeight(int[] w)
        {
            int total = 0;
            foreach (int x in w) total += x;
            int r = RandRange(0, total);
            for (int k = 0; k < w.Length; k++) { if (r < w[k]) return k; r -= w[k]; }
            return 0;
        }

        /// <summary>BM spawn_meteor: a space tile on the chosen side and a goal on the opposite one, 10 tries.</summary>
        public Meteor SpawnMeteor(string kind, int side)
        {
            int W = Map.Width, H = Map.Height, e = MeteorEdge;
            if (W <= e * 2 + 2 || H <= e * 2 + 2) return null;
            for (int tries = 0; tries < 10; tries++)
            {
                Int2 s, g;
                switch (side)
                {
                    case 0: s = new Int2(RandRange(e, W - e), H - 1 - e); g = new Int2(RandRange(e, W - e), e); break;
                    case 1: s = new Int2(RandRange(e, W - e), e); g = new Int2(RandRange(e, W - e), H - 1 - e); break;
                    case 2: s = new Int2(W - 1 - e, RandRange(e, H - e)); g = new Int2(e, RandRange(e, H - e)); break;
                    default: s = new Int2(e, RandRange(e, H - e)); g = new Int2(W - 1 - e, RandRange(e, H - e)); break;
                }
                if (Map.File.turfKind[Map.Index(s.x, s.y)] != StationFile.TurfSpace) continue;
                return LaunchMeteor(kind, new Vector2(s.x + 0.5f, s.y + 0.5f), g);
            }
            return null;
        }

        /// <summary>A meteor of a BM type, flying from a point toward a goal tile.</summary>
        public Meteor LaunchMeteor(string kind, Vector2 from, Int2 goal)
        {
            Meteor m = new Meteor { Id = ++meteorIds, Kind = kind, Pos = from, Dest = goal };
            Vector2 d = new Vector2(goal.x + 0.5f, goal.y + 0.5f) - from;
            m.Dir = d.sqrMagnitude > 0.01f ? d.normalized : Vector2.down;
            // the type's vars (meteors.dm)
            m.Hits = 4; m.HitPwr = 2; m.DropAmt = 2; m.Heavy = false; m.Sound = "meteorimpact"; m.Drop = "/obj/item/stack/ore/iron"; m.Icon = "small";
            switch (kind)
            {
                case "dust": m.Hits = 1; m.HitPwr = 3; m.Sound = "clangsmall";   /* BM gunshot_smg.ogg: not among our sounds */ m.Drop = "/obj/item/stack/ore/glass"; m.Icon = "dust"; break;
                case "medium": m.DropAmt = 3; break;
                case "big": m.Hits = 6; m.Heavy = true; m.DropAmt = 4; m.Icon = "large"; break;
                case "flaming": m.Hits = 5; m.Heavy = true; m.Sound = "bamf"; m.Drop = "/obj/item/stack/ore/plasma"; m.Icon = "flaming"; break;
                case "irradiated": m.Heavy = true; m.Drop = "/obj/item/stack/ore/uranium"; m.Icon = "glowing"; break;
            }
            Meteors.Add(m);
            return m;
        }

        bool MeteorBlocks(Int2 c)
        {
            if (!Map.InBounds(c.x, c.y)) return false;
            if (Map.File.turfKind[Map.Index(c.x, c.y)] == StationFile.TurfWall) return true;
            foreach (int k in Map.ObjectsAt(c.x, c.y))
            {
                if (Map.Removed[k]) continue;
                string kind = Map.File.objects[k].kind;
                if (kind == "window" || kind == "grille") return true;   // dust has PASSGRILLE, but its window still stops it
            }
            DoorState d = Map.DoorAt(c.x, c.y);
            if (d != null && !d.Open) return true;
            Machine mm = MachineAt(c);
            return mm != null && !WallMounted(mm);
        }

        /// <summary>One step of walk_towards: Move into the next tile (ram_turf), or Bump what is dense there.</summary>
        void StepMeteor(Meteor m)
        {
            Int2 here = Cell(m.Pos);
            if (here == m.Dest || !Map.InBounds(here.x, here.y)) { m.Gone = true; return; }
            Vector2 next = m.Pos + m.Dir;
            Int2 c = Cell(next);
            if (!Map.InBounds(c.x, c.y)) { m.Gone = true; return; }
            if (MeteorBlocks(c))
            {
                // Bump: ram it, a hit off the meteor; it tries again next step (the wall may be gone by then)
                RamTurf(m, c);
                Sfx(m.Sound, next);
                MeteorHit(m);
                return;
            }
            m.Pos = next;
            RamTurf(m, c);
            int i = Map.Index(c.x, c.y);
            if (Map.File.turfKind[i] != StationFile.TurfSpace && Random01 < 0.1f) MeteorHit(m);   // prob(10): wears off ramming turfs
        }

        /// <summary>BM get_hit: hits--, at zero the debris and the type's meteor_effect.</summary>
        void MeteorHit(Meteor m)
        {
            if (m.Gone) return;
            m.Hits--;
            if (m.Hits > 0) return;
            m.Gone = true;
            Vector2 at = m.Pos;
            for (int n = 0; n < m.DropAmt; n++) SpawnItem(m.Drop, at + RandInCircle() * 0.3f);
            if (m.Heavy)
            {
                Sfx(m.Sound, at);
                // shake_camera(M, dist > 20 ? 2 : 4, ...) for everyone on the level
                if (Player != null) PendingShake = Mathf.Max(PendingShake, (Player.Position - at).magnitude > 20f ? 0.25f : 0.5f);
            }
            // explosion(loc, devastation, heavy, light, flash): our Explosion takes the outer radius and a power
            switch (m.Kind)
            {
                case "medium": Explosion(at, 3, 0.45f, false, null); break;                    // (0, 1, 2, 3)
                case "big": Explosion(at, 4, 0.9f, false, null); break;                        // (1, 2, 3, 4)
                case "flaming": Explosion(at, 4, 0.9f, true, null); break;                     // (1, 2, 3, 4, flame 5)
                case "irradiated":
                    Explosion(at, 4, 0.25f, false, null);                                      // (0, 0, 4, 3)
                    Effect("spark", at, at, new Color(0.5f, 1f, 0.3f), 1.2f);   // greenglow decal: no sprite of ours yet
                    foreach (CrewMember o in Crew) { float d = (o.Position - at).magnitude; if (d < 6f && !o.Dead) o.Tox += 25f * (1f - d / 6f); }   // radiation_pulse 500
                    break;
            }
            if (ItemsChanged != null) ItemsChanged(Cell(at));
        }

        /// <summary>BM ram_turf: everything living on the tile takes ex_act(hitpwr), then the turf itself does.</summary>
        void RamTurf(Meteor m, Int2 c)
        {
            Vector2 at = new Vector2(c.x + 0.5f, c.y + 0.5f);
            foreach (CrewMember o in Crew)
            {
                if (o.Dead || o.InMachine != null || o.Cell != c) continue;
                Notice(m.Kind == "dust" ? "Космическая пыль врезается в " + o.FirstName + "!" : "Метеор врезается в " + o.FirstName + "!", o);
                ExAct(o, m.HitPwr, m.Dir);
            }
            int i = Map.Index(c.x, c.y);
            int turf = Map.File.turfKind[i];
            if (turf == StationFile.TurfSpace) return;
            if (turf == StationFile.TurfWall)
            {
                // walls: heavy — half of them come down; light — a quarter of their strength
                if (m.HitPwr <= 2 && Random01 < 0.5f) BreakWall(c, null, true);
                else DamageWall(c, WallMax(i) * (m.HitPwr <= 2 ? 0.5f : 0.25f), null, "explosion", at);
                return;
            }
            foreach (int k in Map.ObjectsAt(c.x, c.y).ToArray())
                if (!Map.Removed[k] && Breakable(Map.File.objects[k]) && (m.HitPwr <= 2 || Random01 < 0.5f)) Break(k, null);
            Machine mm = MachineAt(c);
            if (mm != null && !WallMounted(mm) && (m.HitPwr <= 2 || Random01 < 0.5f)) mm.Broken = true;
            // floors: EXPLODE_HEAVY tears a quarter of them open to space and strips the tiles off the rest half the time
            if (turf == StationFile.TurfFloor)
            {
                if (m.HitPwr <= 2 && Random01 < 0.25f) Breach(c, "метеор");
                else if (Random01 < 0.5f) SetPlating(i, true);
            }
        }

        /// <summary>BM human ex_act: EXPLODE_HEAVY 60 brute + 60 burn (bomb armour halves it), knockdown ~5 s, a moment out;
        /// EXPLODE_LIGHT 30 brute, knockdown ~4 s; stamina takes the brute.</summary>
        public void ExAct(CrewMember c, int severity, Vector2 from)
        {
            if (c.IsSilicon) { c.Integrity -= severity <= 2 ? 40f : 20f; return; }
            float armor = 0f;   // BM BOMB armour: not imported yet (items carry melee, bullet, laser)
            float brute, burn = 0f;
            if (severity <= 1) brute = 500f;
            else if (severity == 2)
            {
                brute = 60f; burn = 60f;
                if (armor > 0f) { brute = 30f * (2f - Mathf.Round(armor * 0.01f / 0.05f) * 0.05f); burn = brute; }
                c.Knockdown = Mathf.Max(c.Knockdown, (200f - armor * 1.6f) / 40f);
                c.Stun = Mathf.Max(c.Stun, 2f);
            }
            else
            {
                brute = 30f;
                if (armor > 0f) brute = 15f * (2f - Mathf.Round(armor * 0.01f / 0.05f) * 0.05f);
                c.Knockdown = Mathf.Max(c.Knockdown, (160f - armor * 1.6f) / 40f);
            }
            c.Brute += brute;
            c.Burn += burn;
            c.StaminaLoss = Mathf.Min(200f, c.StaminaLoss + brute);
            c.HitDir = from.sqrMagnitude > 0.01f ? from.normalized : Vector2.up;
            c.HitAnim = 0.3f;
            Pain(c, brute + burn);
        }
    }
}
