using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM /obj/structure/reflector on the map: the mirror type and the angle its face points to.</summary>
    public class Reflector
    {
        public int Obj, X, Y;
        public string Kind;      // single, double, box
        public int Angle;        // BYOND degrees: 0 north, 90 east
        public bool Fixed;       // /mapping ones (admin) cannot be turned
    }

    /// <summary>One emitter shot as the view draws it: the tiles the beam crossed and where it stopped.</summary>
    public class BeamTrace
    {
        public readonly List<Vector2> Points = new List<Vector2>();
        public float Born;
        public bool Impact;      // stopped on something (drawn with the impact flash)
    }

    /// <summary>
    /// Emitters and reflectors by BM power/singularity/emitter.dm and structures/reflector.dm. A switched-on emitter fires a
    /// hitscan beam along its direction: three shots 2 s apart, then a pause of 2–10 s (fire_beam). The beam passes glass
    /// and grilles, stops on walls, closed doors and dense objects, burns whoever it hits for 45, and is turned by
    /// reflectors: a single mirror reflects off its face only (auto_reflect: incidence beyond ±90° stops it), a double
    /// one off both sides, a box sends every beam out along its angle. A beam that reaches the supermatter adds
    /// EMITTER_EER_AP_UNIT × its arithmetic index (1 for the closest emitter, 2 for the next...) to the crystal's power.
    /// </summary>
    public partial class StationSim
    {
        public const float EmitterBeamDamage = 45f, EmitterMinDelay = 2f, EmitterMaxDelay = 10f, EmitterBurstDelay = 2f;
        const int EmitterRange = 40, EmitterMaxBounces = 12;

        class EmitterState
        {
            public float Timer = EmitterMaxDelay;
            public int Shots;
            public float LastHit = -99f;
            public int Manual;       // 0: follows the engine switch (anchored ones), 1: on, -1: off
        }

        readonly Dictionary<Machine, EmitterState> emitterStates = new Dictionary<Machine, EmitterState>();
        public readonly List<Reflector> Reflectors = new List<Reflector>();
        readonly Dictionary<int, Reflector> reflectorAt = new Dictionary<int, Reflector>();
        readonly HashSet<int> reflectorObjs = new HashSet<int>();
        public readonly List<BeamTrace> Beams = new List<BeamTrace>();
        bool reflectorsLoaded;
        public int EmitterShots;   // all shots this shift (tests, the engine window)
        public int EmitterCrewHits;   // beams that hit a person this shift
        // emitters roll their own dice: the shift's main random stream (crew, events) stays as it was without them
        readonly System.Random emitterRng = new System.Random(5150);
        float EmitterRandom { get { return (float)emitterRng.NextDouble(); } }

        EmitterState Emitter(Machine e)
        {
            EmitterState s;
            if (!emitterStates.TryGetValue(e, out s)) { s = new EmitterState { Timer = EmitterBurstDelay + EmitterRandom * 2f }; emitterStates[e] = s; }
            return s;
        }

        public void LoadReflectors()
        {
            if (reflectorsLoaded) return;
            reflectorsLoaded = true;
            StationObject[] objs = Map.File.objects;
            for (int k = 0; k < objs.Length; k++)
            {
                string t = objs[k].type;
                if (t == null || !t.StartsWith("/obj/structure/reflector/")) continue;
                string kind = t.Contains("/double") ? "double" : t.Contains("/box") ? "box" : "single";
                Reflector r = new Reflector { Obj = k, X = objs[k].x, Y = objs[k].y, Kind = kind, Angle = DirToAngle(objs[k].dir), Fixed = t.Contains("/mapping") };
                Reflectors.Add(r);
                reflectorAt[Map.Index(r.X, r.Y)] = r;
                reflectorObjs.Add(k);
            }
        }

        /// <summary>The renderer leaves these out of the static map: ReflectorView draws the base and the turned mirror.</summary>
        public bool IsReflectorObj(int k) { LoadReflectors(); return reflectorObjs.Contains(k); }

        public Reflector ReflectorAt(int x, int y)
        {
            LoadReflectors();
            Reflector r;
            return Map.InBounds(x, y) && reflectorAt.TryGetValue(Map.Index(x, y), out r) && !Map.Removed[r.Obj] ? r : null;
        }

        /// <summary>BM dir2angle.</summary>
        public static int DirToAngle(int dir)
        {
            switch (dir)
            {
                case 1: return 0;
                case 2: return 180;
                case 4: return 90;
                case 8: return 270;
                case 5: return 45;
                case 6: return 135;
                case 9: return 315;
                case 10: return 225;
                default: return 0;
            }
        }

        static int Wrap(int a) { a %= 360; return a < 0 ? a + 360 : a; }

        /// <summary>Whether an emitter is firing now: switched on (by hand, or by the engine switch for the anchored ones), whole and powered.</summary>
        public bool EmitterActive(Machine e)
        {
            if (e.Broken || EngineDestroyed || (e.ObjIndex >= 0 && Map.Removed[e.ObjIndex])) return false;
            EmitterState s = Emitter(e);
            bool on = s.Manual > 0 || (s.Manual == 0 && EmittersOn && e.Type != null && e.Type.Contains("anchored"));
            if (!on) return false;
            // BM emitter process(): it fires while its own active_power_usage is available on the net (avail()), not
            // only when the whole net is well fed - otherwise a dip stops the beams, the crystal starves and the
            // station's power spirals down with it
            PowerNet en = NetOf(e.Net);
            return en == null || en.Ratio >= 0.5f || en.Supply >= 10f;
        }

        public bool EmitterSwitchedOn(Machine e)
        {
            EmitterState s = Emitter(e);
            return s.Manual > 0 || (s.Manual == 0 && EmittersOn && e.Type != null && e.Type.Contains("anchored"));
        }

        /// <summary>The emitter's own switch (BM ui_act "toggle_power").</summary>
        public string ToggleEmitter(CrewMember c, Machine e)
        {
            EmitterState s = Emitter(e);
            bool now = EmitterSwitchedOn(e);
            s.Manual = now ? -1 : 1;
            s.Timer = EmitterMaxDelay;   // BM: the first shot after a full fire_delay
            s.Shots = 0;
            Sfx("click", e.Center);
            return now ? "Эмиттер выключен." : "Эмиттер включён. Первый выстрел через " + Mathf.RoundToInt(EmitterMaxDelay) + " с.";
        }

        /// <summary>The engine switch hands the anchored emitters back to it.</summary>
        void EmittersFollowEngine()
        {
            foreach (KeyValuePair<Machine, EmitterState> kv in emitterStates) if (kv.Key.Type != null && kv.Key.Type.Contains("anchored")) kv.Value.Manual = 0;
        }

        public float EmitterNextShot(Machine e) { return Emitter(e).Timer; }

        /// <summary>The engine and its power in one line (the tests' trace): each emitter's switch, net and feed, each
        /// SMES's charge and switches, the crystal.</summary>
        public string PowerReport()
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("SM power ").Append(SmPower.ToString("0")).Append(EngineDestroyed ? " DESTROYED" : "").Append(EmittersOn ? ", engine on" : ", engine off");
            foreach (Machine e in machinesByClass("emitter"))
            {
                EmitterState s = Emitter(e);
                PowerNet n = NetOf(e.Net);
                b.Append(" | em#").Append(e.Id).Append(e.Type != null && e.Type.Contains("anchored") ? " anch" : "").Append(" man ").Append(s.Manual)
                 .Append(e.Broken ? " BROKEN" : "").Append(" net ").Append(e.Net)
                 .Append(n != null ? " sup " + n.Supply.ToString("0") + "/dem " + n.Demand.ToString("0") + " r " + n.Ratio.ToString("0.00") : " no net")
                 .Append(EmitterActive(e) ? " ACTIVE" : " idle").Append(" shots ").Append(s.Shots).Append(" t ").Append(s.Timer.ToString("0.0"));
            }
            foreach (Machine m in MachinesOf("smes"))
            {
                PowerNet n = NetOf(m.Net);
                b.Append(" | smes#").Append(m.Id).Append(" ").Append(m.Charge.ToString("0")).Append("/").Append(m.Capacity.ToString("0"))
                 .Append(m.InputOn ? " in" : " IN-OFF").Append(m.OutputOn ? " out" : " OUT-OFF").Append(m.Broken ? " BROKEN" : "")
                 .Append(" net ").Append(m.Net).Append(n != null ? " sup " + n.Supply.ToString("0") + "/dem " + n.Demand.ToString("0") : "");
            }
            return b.ToString();
        }

        /// <summary>Emitters whose beam reached the crystal lately (BM emitter_beam_active, pruned after max delay + slack).</summary>
        public int RecentSmEmitters()
        {
            int n = 0;
            foreach (KeyValuePair<Machine, EmitterState> kv in emitterStates)
                if (Elapsed - kv.Value.LastHit <= EmitterMaxDelay + 2f && EmitterActive(kv.Key)) n++;
            return n;
        }

        void TickEmitters(float dt)
        {
            LoadReflectors();
            Beams.RemoveAll(b => Elapsed - b.Born > 0.6f);
            foreach (Machine e in machinesByClass("emitter"))
            {
                EmitterState s = Emitter(e);
                if (!EmitterActive(e)) { s.Shots = 0; continue; }
                s.Timer -= dt;
                if (s.Timer > 0f) continue;
                FireEmitter(e);
                if (s.Shots < 3) { s.Timer = EmitterBurstDelay; s.Shots++; }
                else { s.Timer = Mathf.Lerp(EmitterMinDelay, EmitterMaxDelay, EmitterRandom); s.Shots = 0; }
            }
        }

        /// <summary>One hitscan shot: follows the beam tile by tile, through the reflectors, until it stops.</summary>
        public BeamTrace FireEmitter(Machine e)
        {
            LoadReflectors();
            EmitterShots++;
            BeamTrace b = new BeamTrace { Born = Elapsed };
            int angle = DirToAngle(e.Info != null ? e.Info.dir : 2);
            int x = e.X, y = e.Y;
            b.Points.Add(new Vector2(x + 0.5f, y + 0.5f));
            Sfx("emitter", e.Center);
            int bounces = 0;
            Machine sm = Supermatter;
            for (int step = 0; step < EmitterRange; step++)
            {
                int dx = Mathf.RoundToInt(Mathf.Sin(angle * Mathf.Deg2Rad)), dy = Mathf.RoundToInt(Mathf.Cos(angle * Mathf.Deg2Rad));
                x += dx; y += dy;
                Vector2 here = new Vector2(x + 0.5f, y + 0.5f);
                if (!Map.InBounds(x, y)) { b.Points.Add(here); break; }
                Reflector r = ReflectorAt(x, y);
                if (r != null && bounces < EmitterMaxBounces)
                {
                    int incidence = Wrap(r.Angle - (angle + 180));
                    if (r.Kind == "single" && incidence > 90 && incidence < 270) { b.Points.Add(here); b.Impact = true; break; }   // the back of the mirror
                    b.Points.Add(here);   // a corner of the drawn beam
                    angle = r.Kind == "box" ? r.Angle : Wrap(r.Angle + incidence);
                    bounces++;
                    continue;
                }
                if (sm != null && x == sm.X && y == sm.Y && !EngineDestroyed)
                {
                    EmitterState s = Emitter(e);
                    s.LastHit = Elapsed;
                    int index = 1;
                    float myDist = Mathf.Max(Mathf.Abs(e.X - sm.X), Mathf.Abs(e.Y - sm.Y));
                    foreach (KeyValuePair<Machine, EmitterState> kv in emitterStates)
                        if (kv.Key != e && Elapsed - kv.Value.LastHit <= EmitterMaxDelay + 2f && Mathf.Max(Mathf.Abs(kv.Key.X - sm.X), Mathf.Abs(kv.Key.Y - sm.Y)) < myDist) index++;
                    SmPower += SmEmitterUnit * index;
                    b.Points.Add(here); b.Impact = true;
                    break;
                }
                CrewMember hit = Crew.Find(c => !c.Dead && c.Cell.x == x && c.Cell.y == y);
                // a bot that hears the emitter's charge steps off the line (they know the engine room; the player has to watch out)
                if (hit != null && !hit.IsPlayer && hit.CanMove && DodgeBeam(hit, dx, dy)) hit = null;
                if (hit != null)
                {
                    EmitterCrewHits++;
                    hit.Burn += EmitterBeamDamage * (1f - ArmorOf(hit, "chest", 2) / 100f);
                    if (hit.IsPlayer) Notice("В вас попадает луч эмиттера!");
                    b.Points.Add(here); b.Impact = true;
                    break;
                }
                if (BeamBlocked(x, y)) { b.Points.Add(here); b.Impact = true; break; }
                if (step == EmitterRange - 1) b.Points.Add(here);
            }
            Beams.Add(b);
            return b;
        }

        /// <summary>A bot on a beam's line steps to a free tile beside it (across the beam); false if it is boxed in.</summary>
        bool DodgeBeam(CrewMember c, int dx, int dy)
        {
            Int2 at = c.Cell;
            Int2[] sides = { new Int2(at.x + dy, at.y + dx), new Int2(at.x - dy, at.y - dx) };
            foreach (Int2 sd in sides)
            {
                if (!Map.InBounds(sd.x, sd.y) || Map.IsSolid(sd.x, sd.y) || Map.Hazard(sd.x, sd.y) || BeamBlocked(sd.x, sd.y)) continue;
                if (Map.DoorAt(sd.x, sd.y) != null || Map.EdgeBlocked(at.x, at.y, sd.x, sd.y)) continue;
                c.Position = new Vector2(sd.x + 0.5f, sd.y + 0.5f);
                c.Velocity = Vector2.zero;
                c.Path.Clear();
                EmitterDodges++;
                return true;
            }
            return false;
        }

        public int EmitterDodges;

        /// <summary>BM beam pass_flags PASSTABLE | PASSGLASS | PASSGRILLE: walls, closed doors and other dense things stop it.</summary>
        bool BeamBlocked(int x, int y)
        {
            if (Map.File.turfKind[Map.Index(x, y)] == StationFile.TurfWall) return true;
            DoorState d = Map.DoorAt(x, y);
            if (d != null && !d.Open) return true;
            foreach (int k in Map.ObjectsAt(x, y))
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                if (!o.dense) continue;
                if (o.kind == "window" || o.kind == "grille" || o.kind == "table" || o.type.Contains("/table")) continue;
                return true;
            }
            return false;
        }

        /// <summary>BM AltClick rotate on an unlocked reflector: 45° clockwise (the mapping ones are fixed).</summary>
        public string RotateReflector(Reflector r, bool counter)
        {
            if (r.Fixed) return "Этот рефлектор закреплён намертво.";
            r.Angle = Wrap(r.Angle + (counter ? -45 : 45));
            if (r.Kind == "box" && r.Angle % 90 != 0) r.Angle = Wrap(r.Angle + (counter ? -45 : 45));   // a box only points straight
            Sfx("ratchet", new Vector2(r.X + 0.5f, r.Y + 0.5f));
            return "Зеркало повёрнуто: " + r.Angle + "°.";
        }
    }
}
