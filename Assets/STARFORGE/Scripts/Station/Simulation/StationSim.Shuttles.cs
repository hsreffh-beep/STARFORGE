using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Igniting: engines warming at the dock before a run. Jumping: a bluespace copy in use, its passengers walking about.</summary>
    public enum ShuttleMode { Docked, Away, Arriving, Leaving, Igniting, Jumping }

    /// <summary>
    /// A BM shuttle on its station dock. import_station.py lays every roundstart template onto its stationary docking port
    /// (BM load_roundstart → action_load → initiate_docking); the emergency and cargo shuttles are laid onto their docks too
    /// and kept away until they fly in. Away, the shuttle's tiles are open space with nothing on them (BM moves the turfs
    /// and everything on them to the transit level); docked, they are back with their own air.
    /// </summary>
    public class ShuttleCraft
    {
        public int Index;
        public StationShuttle Info;
        public string Id { get { return Info.id; } }
        public string Kind { get { return Info.kind; } }
        public string Name { get { return Info.name; } }
        public ShuttleMode Mode = ShuttleMode.Docked;
        /// <summary>Arriving: seconds until it docks. Leaving: seconds since it undocked.</summary>
        public float Timer;
        /// <summary>Length of the approach or the getaway seen from the station.</summary>
        public float Flight = StationSim.ShuttleFlight;
        public bool Present = true;
        public int[] Cells = new int[0];
        public readonly HashSet<int> CellSet = new HashSet<int>();
        public Vector2 Center;
        /// <summary>The way it flies off (out of the dock, away from the station); it comes in the other way.</summary>
        public Vector2 OutVec = Vector2.left;
        /// <summary>How far (tiles) its flight path runs clear of the station and other structures, inside its own sector
        /// (the ghost never crosses a wall, CentCom or the arena next door); 0 for a dock on a planet's surface.</summary>
        public float Reach = 40f;
        /// <summary>A dock on a planet (Lavaland): it comes down from the sky and lifts off, it does not slide in.</summary>
        public bool Lands;
        /// <summary>The middle of its bounding box (the ghost scales about it when it is high up).</summary>
        public Vector2 BoxMid;
        public List<ItemEntity> Stowed { get { return stowed; } }

        /// <summary>Where the flying copy is drawn relative to its dock: along its clear path, or straight up when landing.</summary>
        public Vector2 GhostOffset
        {
            get
            {
                float d = Distance;
                if (Lands) return new Vector2(0f, 9f * d * d);
                return OutVec * (Reach * d * d * d);   // in: fast, then braking to a stop; out: easing off, then away
            }
        }

        /// <summary>A landing shuttle high up is drawn bigger, shrinking to its true size as it comes down.</summary>
        public float GhostScale { get { return Lands ? 1f + 0.45f * Distance : 1f; } }

        /// <summary>A point of its hull (dock coordinates) where it is drawn in flight.</summary>
        public Vector2 GhostPoint(Vector2 p)
        {
            float h = GhostScale;
            return BoxMid * (1f - h) + p * h + GhostOffset;
        }
        /// <summary>Everything that belongs to it: objects and doors on its tiles (drawn by the flying ghost too).</summary>
        public readonly List<int> Objects = new List<int>();
        public readonly List<int> Doors = new List<int>();
        public int Trips;
        /// <summary>The other end of its run (the same shuttle at CentCom or on Lavaland), or null.</summary>
        public ShuttleCraft Pair;
        /// <summary>Its copy in the bluespace sector, flown through on a run with people aboard; and for a copy, where it goes.</summary>
        public ShuttleCraft Transit, RunTo;
        internal bool runEvacuate, viaTransit;
        /// <summary>Who rides along to the other end (place on the tile x, y; tile of the run z), and who is coming in.</summary>
        internal readonly List<KeyValuePair<CrewMember, Vector3>> carried = new List<KeyValuePair<CrewMember, Vector3>>();
        internal readonly List<KeyValuePair<CrewMember, Vector3>> incoming = new List<KeyValuePair<CrewMember, Vector3>>();
        internal int[] savedKind, savedSprite, savedSmooth;
        internal readonly List<int> taken = new List<int>();
        internal readonly Dictionary<int, Machine> takenMachines = new Dictionary<int, Machine>();
        internal readonly List<ItemEntity> stowed = new List<ItemEntity>();
        internal bool warmupSounded;

        /// <summary>The turf sprite of one of its tiles, also while it is away (the station tile is space then).</summary>
        public int TurfSprite(StationFile f, int i)
        {
            if (Present || savedSprite == null) return f.turfSprite[i];
            int j = System.Array.IndexOf(Cells, i);
            return j >= 0 ? savedSprite[j] : -1;
        }

        public int TurfKind(StationFile f, int i)
        {
            if (Present || savedKind == null) return f.turfKind[i];
            int j = System.Array.IndexOf(Cells, i);
            return j >= 0 ? savedKind[j] : StationFile.TurfSpace;
        }

        /// <summary>0 docked, growing to 1 the further out it is (the renderer slides the ghost by it).</summary>
        public float Distance
        {
            get
            {
                switch (Mode)
                {
                    case ShuttleMode.Arriving: return Mathf.Clamp01(Timer / Flight);
                    case ShuttleMode.Leaving: return Mathf.Clamp01(Timer / Flight);
                    case ShuttleMode.Away: return 1f;
                    default: return 0f;
                }
            }
        }
    }

    public partial class StationSim
    {
        public const float ShuttleFlight = 6f;
        /// <summary>BM ignitionTime 55 ds: the engines warm up before it undocks.</summary>
        public const float ShuttleIgnition = 5.5f;
        public readonly List<ShuttleCraft> Shuttles = new List<ShuttleCraft>();
        readonly Dictionary<int, ShuttleCraft> shuttleAt = new Dictionary<int, ShuttleCraft>();
        /// <summary>A shuttle came, went or started moving (the renderer flies its ghost and rebuilds the tiles).</summary>
        public event System.Action<ShuttleCraft> ShuttleChanged;
        /// <summary>The emergency shuttle has left: the shift is over (BM: the round ends when it reaches CentCom).</summary>
        public bool ShiftOver;
        public event System.Action ShiftEnded;
        /// <summary>Each shuttle's mode and timer for the network: a client mirrors the host's flights (MirrorShuttles).</summary>
        public int[] ShuttleModes = new int[0];
        public float[] ShuttleTimes = new float[0];

        void PublishShuttles()
        {
            if (ShuttleModes.Length != Shuttles.Count) { ShuttleModes = new int[Shuttles.Count]; ShuttleTimes = new float[Shuttles.Count]; }
            for (int k = 0; k < Shuttles.Count; k++) { ShuttleModes[k] = (int)Shuttles[k].Mode; ShuttleTimes[k] = Shuttles[k].Timer; }
        }

        /// <summary>Client side: the host's shuttles come and go here too (tiles, ghosts, lights).</summary>
        void MirrorShuttles()
        {
            for (int k = 0; k < Shuttles.Count && k < ShuttleModes.Length && k < ShuttleTimes.Length; k++)
            {
                ShuttleCraft s = Shuttles[k];
                ShuttleMode want = (ShuttleMode)ShuttleModes[k];
                s.Timer = ShuttleTimes[k];
                if (want == s.Mode) continue;
                if (want == ShuttleMode.Docked) { ShuttleDock(s); continue; }
                if (want == ShuttleMode.Igniting) { s.Mode = want; continue; }
                if (want == ShuttleMode.Jumping) { BringBack(s); s.Mode = want; if (ShuttleChanged != null) ShuttleChanged(s); continue; }
                if (s.Present) TakeAway(s, true);
                s.Mode = want;
                if (ShuttleChanged != null) ShuttleChanged(s);
            }
        }

        void InitShuttles()
        {
            StationFile f = Map.File;
            for (int k = 0; k < f.shuttles.Length; k++)
            {
                StationShuttle info = f.shuttles[k];
                if (info.cells == null || info.cells.Length == 0) continue;
                ShuttleCraft s = new ShuttleCraft { Index = Shuttles.Count, Info = info, Cells = info.cells };
                Vector2 sum = Vector2.zero;
                foreach (int i in info.cells)
                {
                    s.CellSet.Add(i);
                    shuttleAt[i] = s;
                    Int2 c = Map.FromIndex(i);
                    sum += new Vector2(c.x + 0.5f, c.y + 0.5f);
                    foreach (int o in Map.ObjectsAt(c.x, c.y)) if (!Map.Removed[o]) s.Objects.Add(o);
                }
                s.Center = sum / info.cells.Length;
                Vector2 bmin = new Vector2(float.MaxValue, float.MaxValue), bmax = new Vector2(float.MinValue, float.MinValue);
                foreach (int i in info.cells)
                {
                    Int2 c = Map.FromIndex(i);
                    bmin = Vector2.Min(bmin, new Vector2(c.x, c.y));
                    bmax = Vector2.Max(bmax, new Vector2(c.x + 1, c.y + 1));
                }
                s.BoxMid = (bmin + bmax) * 0.5f;
                s.OutVec = OutVector(info.outDir);
                for (int d = 0; d < Map.Doors.Length; d++)
                    if (s.CellSet.Contains(Map.Doors[d].Info.x + Map.Doors[d].Info.y * Map.Width)) s.Doors.Add(d);
                Shuttles.Add(s);
                if (info.away) { s.Mode = ShuttleMode.Away; TakeAway(s, false); }
            }
            foreach (ShuttleCraft s in Shuttles)
            {
                if (!string.IsNullOrEmpty(s.Info.pair)) s.Pair = Shuttles.Find(o => o != s && o.Id == s.Info.pair);
                if (!string.IsNullOrEmpty(s.Info.transit)) s.Transit = Shuttles.Find(o => o != s && o.Id == s.Info.transit);
                FlightPath(s);
            }
        }

        /// <summary>The way it comes and goes: of the four directions out of its dock, the one along which its whole hull
        /// stays over open space the longest without leaving its sector (its own dock direction when that is clear for
        /// 16 tiles). With no such way (a pad on a planet's surface) it lands from above.</summary>
        void FlightPath(ShuttleCraft s)
        {
            StationSector sec = SectorAt(s.Center);
            int x0 = 0, y0 = 0, x1 = Map.Width, y1 = Map.Height;
            if (sec != null) { x0 = sec.x; y0 = sec.y; x1 = sec.x + sec.w; y1 = sec.y + sec.h; }
            if (sec != null && (sec.kind == "lavaland" || sec.kind == "xenoarch" || sec.kind == "xenoarch_cave" || sec.kind == "transit")) { s.Lands = sec.kind != "transit"; s.Reach = 0f; return; }
            StationFile f = Map.File;
            Vector2[] dirs = { s.OutVec, Vector2.left, Vector2.right, Vector2.up, Vector2.down };
            float best = -1f;
            Vector2 bestDir = s.OutVec;
            for (int d = 0; d < dirs.Length; d++)
            {
                int dx = Mathf.RoundToInt(dirs[d].x), dy = Mathf.RoundToInt(dirs[d].y);
                int k = 1;
                for (; k <= 60; k++)
                {
                    bool clear = true;
                    foreach (int i in s.Cells)
                    {
                        int x = i % Map.Width + dx * k, y = i / Map.Width + dy * k;
                        if (x < x0 || y < y0 || x >= x1 || y >= y1) { clear = false; break; }
                        int j = x + y * Map.Width;
                        if (s.CellSet.Contains(j)) continue;
                        if (f.turfKind[j] != StationFile.TurfSpace) { clear = false; break; }
                        // solars, girders, beacons out in space are in the way too (lattice and catwalks are not)
                        foreach (int o in Map.ObjectsAt(x, y))
                            if (!Map.Removed[o] && f.objects[o].kind != "lattice" && f.objects[o].kind != "decal" && f.objects[o].dense) { clear = false; break; }
                        if (!clear) break;
                    }
                    if (!clear) break;
                }
                float run = k - 1;
                if (d == 0 && run >= 16f) { best = run; bestDir = dirs[0]; break; }
                if (run > best) { best = run; bestDir = dirs[d]; }
            }
            s.OutVec = bestDir;
            s.Reach = Mathf.Min(best, 48f);
            s.Lands = s.Reach < 8f;
            if (s.Lands) s.Reach = 0f;
        }

        static Vector2 OutVector(int dir)
        {
            switch (dir) { case 1: return Vector2.up; case 2: return Vector2.down; case 4: return Vector2.right; default: return Vector2.left; }
        }

        public ShuttleCraft ShuttleAt(Int2 cell)
        {
            ShuttleCraft s;
            return Map.InBounds(cell.x, cell.y) && shuttleAt.TryGetValue(Map.Index(cell.x, cell.y), out s) ? s : null;
        }

        /// <summary>The station's own shuttle of a kind (not its copy at CentCom or on Lavaland).</summary>
        public ShuttleCraft ShuttleOfKind(string kind) { return Shuttles.Find(s => s.Kind == kind && s.Info.home) ?? Shuttles.Find(s => s.Kind == kind); }

        /// <summary>Standing on one of its tiles while it is docked (or a passenger still in transit).</summary>
        public bool Aboard(CrewMember c, ShuttleCraft s)
        {
            if (s == null) return false;
            return Map.InBounds(c.Cell.x, c.Cell.y) && s.CellSet.Contains(Map.Index(c.Cell.x, c.Cell.y)) && (s.Present || c.InTransit);
        }

        public List<CrewMember> Passengers(ShuttleCraft s)
        {
            List<CrewMember> l = new List<CrewMember>();
            foreach (CrewMember c in Crew) if (Aboard(c, s)) l.Add(c);
            return l;
        }

        // ------------------------------------------------------------ the tiles leave and come back

        void TakeAway(ShuttleCraft s, bool notify)
        {
            if (!s.Present) return;
            StationFile f = Map.File;
            int n = s.Cells.Length;
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            s.savedKind = new int[n];
            s.savedSprite = new int[n];
            s.savedSmooth = new int[n];
            for (int j = 0; j < n; j++)
            {
                int i = s.Cells[j];
                Int2 c = Map.FromIndex(i);
                s.savedKind[j] = f.turfKind[i];
                s.savedSprite[j] = f.turfSprite[i];
                s.savedSmooth[j] = smooth ? f.turfSmooth[i] : -1;
                int ground = GroundUnder(s, i);
                f.turfKind[i] = ground >= 0 ? StationFile.TurfFloor : StationFile.TurfSpace;
                f.turfSprite[i] = ground;
                if (smooth) f.turfSmooth[i] = -1;
                Map.SetAway(i, true);
                Breaches.Remove(i);
                foreach (int o in Map.ObjectsAt(c.x, c.y)) if (!Map.Removed[o]) { Map.Removed[o] = true; s.taken.Add(o); }
                Machine m;
                if (machineAt.TryGetValue(i, out m)) { s.takenMachines[i] = m; machineAt.Remove(i); }
                List<ItemEntity> l = ItemsAt(c);
                if (l != null)
                    foreach (ItemEntity e in l.ToArray())
                    {
                        RemoveFromCell(e);
                        Items.Remove(e);
                        s.stowed.Add(e);
                    }
                if (ground >= 0)
                {
                    // the planet's air (Lavaland) on the bare ground the shuttle stood on
                    Atmos.InitTile(i, false, false);
                    Atmos.O2[i] = 10.4f; Atmos.N2[i] = 19f; Atmos.CO2[i] = 3.8f; Atmos.Temp[i] = 317f;
                }
                else Atmos.InitTile(i, true, false);
                Map.RecomputeCell(c.x, c.y);
            }
            foreach (int i in s.Cells) Atmos.ActivateAround(i);
            s.Present = false;
            if (notify) TouchShuttleTiles(s);
        }

        /// <summary>A dock on a planet (Lavaland): the ground sprite of the surface around it, else -1 (open space).</summary>
        int GroundUnder(ShuttleCraft s, int i)
        {
            Int2 c = Map.FromIndex(i);
            if (c.y < SpaceHeight) return -1;
            StationSector sec = SectorAt(new Vector2(c.x + 0.5f, c.y + 0.5f));
            if (sec == null || (sec.kind != "lavaland" && sec.kind != "xenoarch" && sec.kind != "xenoarch_cave")) return -1;
            // one ground for the whole landing site: the planet's most common natural floor in a ring round the shuttle's
            // footprint. Picking per tile (the nearest floor) left a patchwork of basalt, sand and the outpost's floors.
            int g;
            if (!landingGround.TryGetValue(s, out g)) { g = LandingGround(s); landingGround[s] = g; }
            return g;
        }

        readonly Dictionary<ShuttleCraft, int> landingGround = new Dictionary<ShuttleCraft, int>();

        int LandingGround(ShuttleCraft s)
        {
            StationFile f = Map.File;
            HashSet<int> planet = new HashSet<int>(f.planetary ?? new int[0]);
            Dictionary<int, int> counts = new Dictionary<int, int>();
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            foreach (int i in s.Cells) { Int2 c = Map.FromIndex(i); minX = Mathf.Min(minX, c.x); minY = Mathf.Min(minY, c.y); maxX = Mathf.Max(maxX, c.x); maxY = Mathf.Max(maxY, c.y); }
            for (int y = minY - 10; y <= maxY + 10; y++)
                for (int x = minX - 10; x <= maxX + 10; x++)
                {
                    if (!Map.InBounds(x, y)) continue;
                    int j = Map.Index(x, y);
                    if (s.CellSet.Contains(j) || shuttleAt.ContainsKey(j) || f.turfKind[j] != StationFile.TurfFloor || f.turfSprite[j] < 0 || !planet.Contains(j)) continue;
                    int n;
                    counts.TryGetValue(f.turfSprite[j], out n);
                    counts[f.turfSprite[j]] = n + 1;
                }
            int best = -1, bestN = 0;
            foreach (KeyValuePair<int, int> kv in counts) if (kv.Value > bestN) { bestN = kv.Value; best = kv.Key; }
            if (best >= 0) return best;
            StationAsteroid a = f.asteroid;
            return a != null && a.floorSprites != null && a.floorSprites.Length > 0 ? a.floorSprites[0] : -1;
        }

        void BringBack(ShuttleCraft s)
        {
            if (s.Present) return;
            StationFile f = Map.File;
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            for (int j = 0; j < s.Cells.Length; j++)
            {
                int i = s.Cells[j];
                f.turfKind[i] = s.savedKind[j];
                f.turfSprite[i] = s.savedSprite[j];
                if (smooth) f.turfSmooth[i] = s.savedSmooth[j];
                Map.SetAway(i, false);
            }
            foreach (int o in s.taken) Map.Removed[o] = false;
            s.taken.Clear();
            foreach (KeyValuePair<int, Machine> kv in s.takenMachines) if (!machineAt.ContainsKey(kv.Key)) machineAt[kv.Key] = kv.Value;
            s.takenMachines.Clear();
            foreach (int i in s.Cells)
            {
                Int2 c = Map.FromIndex(i);
                Map.RecomputeCell(c.x, c.y);
                // its own air, as at round start (InitAtmos)
                InitTurfAtmos(i, PaneAt(i));
            }
            foreach (int d in s.Doors)
            {
                DoorState ds = Map.Doors[d];
                RefreshDoorSeals(ds);
                if (doorWasOpen != null && d < doorWasOpen.Length) doorWasOpen[d] = ds.Open;
            }
            foreach (int i in s.Cells) Atmos.ActivateAround(i);
            foreach (ItemEntity e in s.stowed) { Items.Add(e); AddToCell(e); }
            s.stowed.Clear();
            s.Present = true;
            TouchShuttleTiles(s);
        }

        /// <summary>One change event per block of tiles: the renderer rebuilds those chunks once each.</summary>
        void TouchShuttleTiles(ShuttleCraft s)
        {
            HashSet<int> blocks = new HashSet<int>();
            foreach (int i in s.Cells)
            {
                Int2 c = Map.FromIndex(i);
                if (!blocks.Add((c.x >> 3) + (c.y >> 3) * 4096)) continue;
                if (ObjectsChanged != null) ObjectsChanged(c);
                if (ItemsChanged != null) ItemsChanged(c);
            }
        }

        // ------------------------------------------------------------ flights

        /// <summary>Starts the approach: it docks in so many seconds (until then its tiles are space).</summary>
        public void ShuttleArrive(ShuttleCraft s, float seconds)
        {
            if (s == null) return;
            if (s.Present) TakeAway(s, true);   // a docked shuttle first leaves for transit (the arrivals shuttle at shift start)
            if (s.Pair != null && s.Pair.Present)
            {
                // BM: the shuttle leaves its away dock to come here; whoever is aboard there rides along
                ShuttleDepart(s.Pair, false);
                s.incoming.AddRange(s.Pair.carried);
                s.Pair.carried.Clear();
                MoveStowed(s.Pair, s);
            }
            s.Mode = ShuttleMode.Arriving;
            s.Flight = Mathf.Min(ShuttleFlight, Mathf.Max(0.5f, seconds));
            s.Timer = Mathf.Max(0.01f, seconds);
            s.warmupSounded = false;
            if (ShuttleChanged != null) ShuttleChanged(s);
        }

        /// <summary>Docks it at once (an approach that ends, or a skipped arrival).</summary>
        public void ShuttleDock(ShuttleCraft s)
        {
            if (s == null || s.Mode == ShuttleMode.Docked) return;
            BringBack(s);
            s.Mode = ShuttleMode.Docked;
            s.Timer = 0f;
            s.Trips++;
            s.warmupSounded = false;
            foreach (CrewMember c in Crew) if (c.InTransit && !c.Cryo && c.Riding < 0 && s.CellSet.Contains(Map.Index(c.Cell.x, c.Cell.y))) c.InTransit = false;
            // passengers from the other end step off in the same seats
            foreach (KeyValuePair<CrewMember, Vector3> kv in s.incoming)
            {
                CrewMember c = kv.Key;
                if (c.IsPlayer) Notice("Стыковка. Двигатели заглушены.", c);
                int j = Mathf.Clamp((int)kv.Value.z, 0, s.Cells.Length - 1);
                Int2 cell = Map.FromIndex(s.Cells[j]);
                c.Position = new Vector2(cell.x + kv.Value.x, cell.y + kv.Value.y);
                c.Velocity = Vector2.zero;
                c.InTransit = false;
                c.Riding = -1;
            }
            s.incoming.Clear();
            Sfx("clang", s.Center);
            // the docking clamps bite: sparks at the port, a jolt for whoever is close
            Vector2 port = new Vector2(s.Info.portX + 0.5f, s.Info.portY + 0.5f);
            for (int k = 0; k < 8; k++) Effect("spark", port + RandInCircle() * 1.2f, port, new Color(1f, 0.8f, 0.4f), 0.4f + Random01 * 0.3f);
            if (Player != null && (Player.Position - s.Center).magnitude < 24f) PendingShake = Mathf.Max(PendingShake, 0.45f);
            if (ShuttleChanged != null) ShuttleChanged(s);
        }

        /// <summary>Undocks and flies off. Everyone aboard leaves with it (evacuate) or is left floating (cargo runs: off first).</summary>
        public void ShuttleDepart(ShuttleCraft s, bool evacuate)
        {
            if (s == null || !s.Present) return;
            foreach (CrewMember c in Passengers(s))
            {
                if (evacuate) Evacuate(c, s);
                if (!evacuate && s.Pair == null) continue;   // no other end: they stay (callers move them first)
                // riding to the other end: off the station's map until it docks there
                int j = System.Array.IndexOf(s.Cells, Map.Index(c.Cell.x, c.Cell.y));
                StopPull(c);
                c.InTransit = true;
                c.Riding = s.Index;
                c.Velocity = Vector2.zero;
                c.Travelling = false;
                s.carried.Add(new KeyValuePair<CrewMember, Vector3>(c, new Vector3(c.Position.x - c.Cell.x, c.Position.y - c.Cell.y, Mathf.Max(0, j))));
            }
            TakeAway(s, true);
            s.Mode = ShuttleMode.Leaving;
            s.Flight = ShuttleFlight;
            s.Timer = 0f;
            Sfx("hyperspace_progress", s.Center);
            if (ShuttleChanged != null) ShuttleChanged(s);
        }

        void Evacuate(CrewMember c, ShuttleCraft s)
        {
            if (c.Evacuated) return;
            StopPull(c);
            c.Evacuated = true;
            c.EvacuatedOn = s.Name;
            c.InTransit = true;
            c.Riding = s.Index;
            c.Velocity = Vector2.zero;
            c.Travelling = false;
            c.Bubble = null;
        }

        /// <summary>Things left aboard ride along: each to the same tile of the other end.</summary>
        void MoveStowed(ShuttleCraft from, ShuttleCraft to)
        {
            foreach (ItemEntity e in from.stowed)
            {
                int j = System.Array.IndexOf(from.Cells, Map.Index(Mathf.FloorToInt(e.Pos.x), Mathf.FloorToInt(e.Pos.y)));
                Int2 cell = Map.FromIndex(to.Cells[Mathf.Clamp(j, 0, to.Cells.Length - 1)]);
                e.Pos = new Vector2(cell.x + Mathf.Repeat(e.Pos.x, 1f), cell.y + Mathf.Repeat(e.Pos.y, 1f));
                to.stowed.Add(e);
            }
            from.stowed.Clear();
        }

        void TickShuttles(float dt)
        {
            foreach (ShuttleCraft s in Shuttles)
            {
                switch (s.Mode)
                {
                    case ShuttleMode.Arriving:
                        s.Timer -= dt;
                        if (!s.warmupSounded && s.Timer < s.Flight) { s.warmupSounded = true; Sfx("hyperspace_end", s.Center); }   // BM HYPERSPACE_END: out of transit
                        if (s.Timer <= 0f) ShuttleDock(s);
                        break;
                    case ShuttleMode.Igniting:
                        {
                            // the engines spool up at the dock: a beep each second, the nozzles glowing brighter
                            float before = s.Timer;
                            float k01 = Mathf.Clamp01(1f - s.Timer / IgnitionTime);
                            if (Mathf.FloorToInt(before) != Mathf.FloorToInt(before - dt)) Sfx("beep", s.Center);
                            foreach (int ok in s.Objects)
                            {
                                StationObject eo = Map.File.objects[ok];
                                if (eo.type == null || !eo.type.Contains("/shuttle/engine/propulsion") || Random01 > dt * 6f) continue;
                                Vector2 nd = eo.dir == 1 ? Vector2.up : eo.dir == 4 ? Vector2.right : eo.dir == 8 ? Vector2.left : Vector2.down;
                                Vector2 nz = new Vector2(eo.x + 0.5f, eo.y + 0.5f) + nd * 0.6f;
                                Effect("spool", nz, nz + nd, new Color(1f, 0.7f, 0.35f), 0.3f + k01 * 0.5f);
                            }
                        }
                        s.Timer -= dt;
                        if (Player != null && Aboard(Player, s)) PendingShake = Mathf.Max(PendingShake, 0.08f + 0.1f * (1f - s.Timer / IgnitionTime));
                        if (s.Timer <= 0f) { s.Mode = ShuttleMode.Docked; DepartRun(s); }
                        break;
                    case ShuttleMode.Jumping:
                        s.Timer -= dt;
                        if (s.Timer <= 0f) ExitTransit(s);
                        break;
                    case ShuttleMode.Leaving:
                        s.Timer += dt;
                        if (s.Timer >= s.Flight + 1f && s.viaTransit && s.Transit != null && !s.Transit.Present)
                        {
                            s.viaTransit = false;
                            s.Mode = ShuttleMode.Away;
                            if (ShuttleChanged != null) ShuttleChanged(s);
                            EnterTransit(s);
                        }
                        else if (s.Timer >= s.Flight + 1f)
                        {
                            s.Mode = ShuttleMode.Away;
                            if (ShuttleChanged != null) ShuttleChanged(s);
                            // out of bluespace at the other end of the run, with everyone aboard
                            if (s.Pair != null && !s.Pair.Present && s.Pair.Mode == ShuttleMode.Away)
                            {
                                s.Pair.incoming.AddRange(s.carried);
                                s.carried.Clear();
                                MoveStowed(s, s.Pair);
                                ShuttleArrive(s.Pair, ShuttleFlight);
                            }
                        }
                        break;
                }
            }
            PublishShuttles();
            if (MirrorMode) return;
            TickCargoShuttle(dt);
            // the emergency shuttle follows the evacuation timer of the communications console (StationSim.Comms)
            ShuttleCraft em = ShuttleOfKind("emergency");
            if (em != null)
            {
                if (Shuttle == ShuttleState.Called && em.Mode == ShuttleMode.Away && ShuttleTimer <= ShuttleFlight) ShuttleArrive(em, ShuttleTimer);
                if (Shuttle == ShuttleState.Docked && em.Mode != ShuttleMode.Docked) ShuttleDock(em);
                if (Shuttle == ShuttleState.Docked && !em.warmupSounded && ShuttleTimer <= ShuttleIgnition)
                {
                    em.warmupSounded = true;   // BM hyperspace_sound(HYPERSPACE_WARMUP)
                    Sfx("hyperspace_begin", em.Center);
                }
            }
        }

        // ------------------------------------------------------------ runs through bluespace

        /// <summary>Engines warm up this long at the dock before a run (passengers can still walk aboard).</summary>
        public const float IgnitionTime = 4.5f;
        /// <summary>The dash out of the dock into the jump.</summary>
        public const float JumpLeave = 3f;

        /// <summary>How long a run stays in bluespace (BM transit, shortened): the evacuation longest.</summary>
        public static float RunTime(ShuttleCraft s)
        {
            switch (s.Kind) { case "emergency": return 30f; case "pod": return 18f; default: return 14f; }
        }

        /// <summary>Starts a run: the engines warm up, then it leaves for the other end (through bluespace when anyone is aboard).</summary>
        public void LaunchRun(ShuttleCraft s, bool evacuate)
        {
            if (s == null || !s.Present || s.Mode != ShuttleMode.Docked) return;
            s.Mode = ShuttleMode.Igniting;
            s.Timer = IgnitionTime;
            s.runEvacuate = evacuate;
            Sfx("hyperspace_begin", s.Center);   // BM HYPERSPACE_WARMUP
            foreach (CrewMember c in Passengers(s)) if (c.IsPlayer) Notice("Двигатели запускаются: прыжок через " + Mathf.CeilToInt(IgnitionTime) + " с.", c);
            if (ShuttleChanged != null) ShuttleChanged(s);
        }

        /// <summary>Leaves the dock. With people aboard and a bluespace copy it dashes off into the jump.</summary>
        void DepartRun(ShuttleCraft s)
        {
            bool transit = s.Transit != null && !s.Transit.Present && s.Pair != null && Passengers(s).Count > 0;
            ShuttleDepart(s, s.runEvacuate);
            s.runEvacuate = false;
            if (transit) { s.viaTransit = true; s.Flight = JumpLeave; }
        }

        /// <summary>In bluespace: the copy in the transit sector takes the passengers, in the same places; they can walk.</summary>
        void EnterTransit(ShuttleCraft s)
        {
            ShuttleCraft t = s.Transit;
            BringBack(t);
            t.Mode = ShuttleMode.Jumping;
            t.Timer = RunTime(s);
            t.RunTo = s.Pair;
            foreach (KeyValuePair<CrewMember, Vector3> kv in s.carried)
            {
                CrewMember c = kv.Key;
                Int2 cell = Map.FromIndex(t.Cells[Mathf.Clamp((int)kv.Value.z, 0, t.Cells.Length - 1)]);
                c.Position = new Vector2(cell.x + kv.Value.x, cell.y + kv.Value.y);
                c.InTransit = false;
                c.Riding = -1;
                if (c.IsPlayer) Notice("Прыжок! Шаттл в блюспейсе — до выхода " + Mathf.CeilToInt(t.Timer) + " с. Можно ходить.", c);
            }
            s.carried.Clear();
            MoveStowed(s, t);
            Sfx("hyperspace_progress", t.Center);
            if (ShuttleChanged != null) ShuttleChanged(t);
        }

        /// <summary>Out of bluespace: whoever is aboard the copy comes out at the other end of the run, which flies in and docks.</summary>
        void ExitTransit(ShuttleCraft t)
        {
            ShuttleCraft to = t.RunTo;
            t.RunTo = null;
            if (to == null) { t.Mode = ShuttleMode.Docked; return; }
            foreach (CrewMember c in Passengers(t))
            {
                int j = System.Array.IndexOf(t.Cells, Map.Index(c.Cell.x, c.Cell.y));
                StopPull(c);
                c.InTransit = true;
                c.Riding = to.Index;
                c.Velocity = Vector2.zero;
                to.incoming.Add(new KeyValuePair<CrewMember, Vector3>(c, new Vector3(c.Position.x - c.Cell.x, c.Position.y - c.Cell.y, Mathf.Max(0, j))));
            }
            TakeAway(t, true);
            t.Mode = ShuttleMode.Away;
            MoveStowed(t, to);
            if (ShuttleChanged != null) ShuttleChanged(t);
            ShuttleArrive(to, ShuttleFlight);
        }

        /// <summary>Someone riding a shuttle that is flying in or out (not on the map then): where they are drawn — on
        /// the flying copy, at their place aboard — and how big (a landing shuttle high up). False: not visible anywhere.</summary>
        public bool RideView(CrewMember c, out Vector2 pos, out float scale)
        {
            pos = c.Position;
            scale = 1f;
            if (!c.InTransit || c.Riding < 0 || c.Riding >= Shuttles.Count) return false;
            // the shuttle they boarded, or the other end it hands them to (a run without bluespace: off one dock, into the other)
            for (int k = -1; k < Shuttles.Count; k++)
            {
                ShuttleCraft s = k < 0 ? Shuttles[c.Riding] : Shuttles[k];
                if (k >= 0 && k == c.Riding) continue;
                List<KeyValuePair<CrewMember, Vector3>> list = s.Mode == ShuttleMode.Leaving ? s.carried : s.Mode == ShuttleMode.Arriving ? s.incoming : null;
                if (list == null) continue;
                foreach (KeyValuePair<CrewMember, Vector3> kv in list)
                {
                    if (kv.Key != c) continue;
                    Int2 cell = Map.FromIndex(s.Cells[Mathf.Clamp((int)kv.Value.z, 0, s.Cells.Length - 1)]);
                    pos = s.GhostPoint(new Vector2(cell.x + kv.Value.x, cell.y + kv.Value.y));
                    scale = s.GhostScale;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Every dock of a shuttle's run (the same template at each, one copy present at a time).</summary>
        public List<ShuttleCraft> Route(ShuttleCraft s)
        {
            if (s == null) return new List<ShuttleCraft>();
            if (s.Transit == null) return new List<ShuttleCraft> { s };
            return Shuttles.FindAll(o => o.Transit == s.Transit);
        }

        public bool RouteBusy(ShuttleCraft s)
        {
            foreach (ShuttleCraft o in Route(s))
                if (o.Mode == ShuttleMode.Igniting || o.Mode == ShuttleMode.Leaving || o.Mode == ShuttleMode.Arriving) return true;
            return s.Transit != null && s.Transit.Mode == ShuttleMode.Jumping;
        }

        /// <summary>The copy of the shuttle sitting at a dock now (null: in flight).</summary>
        public ShuttleCraft RouteHere(ShuttleCraft s) { return Route(s).Find(o => o.Present && o.Mode == ShuttleMode.Docked); }

        public static string DockName(ShuttleCraft s)
        {
            if (!string.IsNullOrEmpty(s.Info.desc)) return s.Info.desc;
            return s.Info.home ? "Станция" : s.Name;
        }

        /// <summary>Console: send the shuttle from the dock it is at to the chosen one (through bluespace with anyone aboard).</summary>
        public string FlyTo(CrewMember c, ShuttleCraft dest)
        {
            if (dest == null) return "Нет такого дока.";
            if (RouteBusy(dest)) return "Шаттл в пути.";
            ShuttleCraft here = RouteHere(dest);
            if (here == null) return "Шаттл недоступен.";
            if (here == dest) return "Шаттл уже здесь.";
            here.Pair = dest;
            dest.Pair = here;
            LaunchRun(here, false);
            return "Двигатели запускаются: курс — " + DockName(dest) + ".";
        }

        /// <summary>Which shuttle a console flies: the one it stands in, else the nearest of its kind (a dock console).</summary>
        public ShuttleCraft ConsoleShuttle(Int2 cell, string type)
        {
            string kind = type.Contains("/shuttle/pod") ? "pod" : type.Contains("emergency_shuttle") ? "emergency" : type.EndsWith("/mining/common") ? "mining_common"
                        : type.EndsWith("/shuttle/mining") ? "mining" : type.Contains("/shuttle/labor") ? "labour" : null;
            if (kind == null) return null;
            ShuttleCraft aboard = ShuttleAt(cell);
            if (aboard != null && aboard.Kind == kind) return aboard;
            ShuttleCraft best = null;
            float bd = float.MaxValue;
            foreach (ShuttleCraft s in Shuttles)
            {
                if (s.Kind != kind || s.Id.StartsWith("transit_") || s.Id == "backup_away") continue;
                float d = (s.Center - new Vector2(cell.x + 0.5f, cell.y + 0.5f)).sqrMagnitude;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        /// <summary>BM emergency shuttle console: while it is docked, command (heads, the captain's access) authorises an early
        /// launch in 10 s; otherwise it shows when it comes and when it leaves.</summary>
        public string EmergencyConsole(CrewMember c)
        {
            switch (Shuttle)
            {
                case ShuttleState.Idle: return "Эвакуационный шаттл на ЦентКоме. Вызвать его можно с консоли связи.";
                case ShuttleState.Called: return "Эвакуационный шаттл в пути: прибытие через " + Mathf.CeilToInt(ShuttleTimer) + " с.";
                case ShuttleState.Left: return "Шаттл уже улетел.";
            }
            bool command = c != null && (c.Access.Has(19) || (c.Job != null && c.Job.head));
            if (!command) return "Отбытие через " + Mathf.CeilToInt(ShuttleTimer) + " с. Досрочный запуск — только с допуском командования.";
            if (ShuttleTimer <= 10f) return "Отбытие через " + Mathf.CeilToInt(ShuttleTimer) + " с.";
            ShuttleTimer = 10f;
            Announce("Досрочный запуск эвакуационного шаттла авторизован (" + c.Name + "). Отбытие через 10 секунд.");
            return "Досрочный запуск авторизован: отбытие через 10 с.";
        }

        /// <summary>BM lavaland shuttle console (computer/shuttle/mining/common): sends the shuttle at this end off to the other
        /// (station - Lavaland outpost) with everyone aboard, or calls it here when it is at the other end.</summary>
        public string FlyLavalandShuttle(CrewMember c, Int2 console)
        {
            ShuttleCraft near = null;
            float best = float.MaxValue;
            foreach (ShuttleCraft s in Shuttles)
            {
                if (s.Kind != "mining_common") continue;
                float d = (s.Center - new Vector2(console.x + 0.5f, console.y + 0.5f)).sqrMagnitude;
                if (d < best) { best = d; near = s; }
            }
            if (near == null || near.Pair == null) return "Консоль не видит шаттла.";
            string there = near.Info.home ? "Лаваленд" : "станцию";
            if (near.Mode != ShuttleMode.Docked && near.Mode != ShuttleMode.Away || near.Pair.Mode != ShuttleMode.Docked && near.Pair.Mode != ShuttleMode.Away
                || (near.Transit != null && near.Transit.Mode == ShuttleMode.Jumping))
                return "Шаттл в пути.";
            if (near.Present) { string r = FlyTo(c, near.Pair); return r.StartsWith("Двигатели") ? "Двигатели запускаются: курс на " + there + "." : r; }
            if (near.Pair.Present) { ShuttleArrive(near, ShuttleFlight); return "Шаттл вызван: он летит сюда."; }
            return "Шаттл недоступен.";
        }

        float cargoDocked;
        public int CargoExported;
        public string CargoReceipt { get; private set; }

        public int FreightOnDeck(ShuttleCraft ship)
        {
            int count = 0;
            if (ship != null && ship.Present)
                foreach (int i in ship.Cells) count += ItemsAt(Map.FromIndex(i))?.Count ?? 0;
            return count;
        }

        public string CargoFlight(CrewMember who, Machine console, bool recall)
        {
            if (MirrorMode) return "Рейс оформляется на хосте.";
            if (console == null || console.Cls != "cargo" || !Machines.Contains(console) || !CanOrderCargo(who, console))
                return "Нужен терминал и доступ снабжения.";
            if (!who.CanAct || !Powered(console) || Map.Away(console.X, console.Y)
                || Vector2.Distance(who.Position, console.Center) > 2.6f) return "Терминал недоступен.";
            ShuttleCraft ship = ShuttleOfKind("cargo");
            if (ship == null || PendingDeliveries > 0) return "Маршрут недоступен или есть ожидающие поставки.";
            if (recall)
            {
                if (ship.Mode != ShuttleMode.Away || ship.Present) return "Шаттл уже на станции или в пути.";
                CargoShuttleComing(ShuttleFlight);
                return null;
            }
            if (!ship.Present || ship.Mode != ShuttleMode.Docked) return "Дождитесь стыковки.";
            if (Passengers(ship).Count > 0) return "На борту пассажиры.";
            DispatchFreight(ship);
            return null;
        }

        /// <summary>BM supply shuttle: it brings each order from CentCom and docks at the cargo bay (StationSim.Machines).</summary>
        void CargoShuttleComing(float eta)
        {
            ShuttleCraft s = ShuttleOfKind("cargo");
            if (s == null) return;
            cargoDocked = 0f;
            if (eta <= 0f) { if (s.Mode != ShuttleMode.Docked) ShuttleDock(s); return; }
            if (s.Mode == ShuttleMode.Away && eta <= ShuttleFlight) ShuttleArrive(s, eta);
        }

        /// <summary>Docked with nothing more to bring and nobody aboard, it goes back after a while; whatever was left
        /// aboard is sold at CentCom (BM supply shuttle exports), a flat price a thing.</summary>
        void TickCargoShuttle(float dt)
        {
            ShuttleCraft s = ShuttleOfKind("cargo");
            if (s == null || s.Mode != ShuttleMode.Docked || PendingDeliveries > 0) return;
            cargoDocked += dt;
            if (cargoDocked < 90f || Passengers(s).Count > 0) return;
            DispatchFreight(s);
        }

        void DispatchFreight(ShuttleCraft s)
        {
            cargoDocked = 0f;
            ShuttleDepart(s, false);
            int total = s.stowed.Count;
            int bountied = ShipBounties(s.stowed);   // BM bounties take what they want first (StationSim.Bounties)
            if (bountied > 0) Notice("Карго: в зачёт заданий ЦентКома ушло вещей: " + bountied + ".");
            int sold;
            int credits = SellExports(s.stowed, out sold);   // BM exports: each thing at its own elastic price (StationSim.Exports)
            s.stowed.Clear();
            CargoBudget += credits;
            CargoExported += sold;
            CargoReceipt = "Принято: " + total + " · В задания: " + bountied + " · Продано: " + sold + " · Выручка: " + credits + " кр.";
            Announce("Карго: шаттл снабжения ушёл на ЦентКом, продано: " + sold + " (+" + credits + " кр.)" + (LastExportReport.Length > 0 ? " — " + LastExportReport : "") + ".");
        }

        /// <summary>BM: the emergency shuttle leaves, the escape pods launch with it, the shift ends.</summary>
        void EvacuationDeparts()
        {
            ShuttleCraft em = ShuttleOfKind("emergency");

            if (em != null && em.Present) { em.runEvacuate = true; DepartRun(em); }   // its engines warmed in the last 5.5 s at the dock
            foreach (ShuttleCraft p in Shuttles)
                if (p.Kind == "pod" && p.Info.home && p.Present && p.Mode == ShuttleMode.Docked) { p.runEvacuate = true; DepartRun(p); }
            ShiftOver = true;
            if (ShiftEnded != null) ShiftEnded();
        }

        /// <summary>BM pod console: a pod launches on its own only at red alert or later (emergency.dm pod/request).</summary>
        public string LaunchPod(CrewMember c, ShuttleCraft pod)
        {
            if (pod == null || pod.Kind != "pod") return "Это не спасательная капсула.";
            if (!pod.Present) return "Капсула уже запущена.";
            if (Alert != AlertLevel.Red && Shuttle != ShuttleState.Docked && Shuttle != ShuttleState.Left)
                return "Спасательные капсулы стартуют только при красном коде угрозы.";
            LaunchRun(pod, true);
            Announce(pod.Name + " запускает двигатели.");
            return null;
        }

        /// <summary>The emergency shuttle is docked: a bot boards it and waits for the launch (BM: everyone heads for escape).</summary>
        bool EvacuationBoarding(CrewMember c)
        {
            if (Shuttle != ShuttleState.Docked || c.Cuffed || c.BrigTimer > 0f) return false;
            ShuttleCraft em = ShuttleOfKind("emergency");
            if (em == null || !em.Present) return false;
            if (Aboard(c, em))
            {
                c.Velocity = Vector2.zero;
                c.Travelling = false;
                c.Activity = CrewActivity.Idle;
                c.ActivityText = "ждёт отлёта";
                c.ThinkTimer = 1.5f;
                return true;
            }
            Int2 seat = SeatAboard(em);
            SetObjective(c, new Objective { Kind = ObjKind.GoTo, Goal = seat, Text = "идёт на эвакуационный шаттл" }, CrewActivity.Emergency);
            return true;
        }

        /// <summary>The mining shuttle goes with its pilot (StationSim.Mining): off its dock to the asteroid with whoever is
        /// aboard, and back to the dock with the pilot in a seat.</summary>
        Vector2 MiningShuttleFlies(ShuttleCraft home, CrewMember pilot, bool toCave, Vector2 to)
        {
            if (home == null) return to;
            List<ShuttleCraft> route = Route(home);
            // Xenoarchaeology adds another dock for this shuttle. The mining work trip goes to the ore outpost.
            ShuttleCraft away = route.Find(o => o.Id == "mining_away") ?? route.Find(o => !o.Info.home);
            if (away == null) return to;
            ShuttleCraft from = toCave ? home : RouteHere(home), dst = toCave ? away : home;
            if (from == null) return to;
            if (from != dst && from.Present && from.Mode == ShuttleMode.Docked)
            {
                // a quick hop for the bots (the player flies it from the console, through bluespace): everyone aboard comes along
                foreach (CrewMember c in Passengers(from))
                {
                    if (c == pilot) continue;
                    int j = System.Array.IndexOf(from.Cells, Map.Index(c.Cell.x, c.Cell.y));
                    dst.incoming.Add(new KeyValuePair<CrewMember, Vector3>(c, new Vector3(c.Position.x - c.Cell.x, c.Position.y - c.Cell.y, Mathf.Max(0, j))));
                }
                TakeAway(from, true);
                from.Mode = ShuttleMode.Away;
                if (ShuttleChanged != null) ShuttleChanged(from);
                ShuttleDock(dst);
            }
            if (!dst.Present) return to;
            Int2 seat = SeatAboard(dst);
            return new Vector2(seat.x + 0.5f, seat.y + 0.5f);
        }

        /// <summary>A free seat aboard (BM latejoin: the arrivals shuttle's chairs), else a free floor tile.</summary>
        public Int2 SeatAboard(ShuttleCraft s)
        {
            StationFile f = Map.File;
            List<Int2> seats = new List<Int2>(), floor = new List<Int2>();
            foreach (int o in s.Objects)
                if (f.objects[o].kind == "seat") seats.Add(new Int2(f.objects[o].x, f.objects[o].y));
            foreach (int i in s.Cells)
                if (s.TurfKind(f, i) == StationFile.TurfFloor) floor.Add(Map.FromIndex(i));
            foreach (List<Int2> l in new[] { seats, floor })
            {
                int start = l.Count > 0 ? rng.Next(l.Count) : 0;
                for (int k = 0; k < l.Count; k++)
                {
                    Int2 c = l[(start + k) % l.Count];
                    if (!Occupied(c)) return c;
                }
            }
            return floor.Count > 0 ? floor[0] : Map.FromIndex(s.Cells[0]);
        }

        /// <summary>
        /// The shift is only starting: the whole crew rides in on the arrivals shuttle with the player — the seats first,
        /// then the floor of the cabin, a few to a tile when it is full — and when it docks they walk off to their posts.
        /// Cyborgs and the AI are already at their stations.
        /// </summary>
        public void BoardArrivalsAll()
        {
            ShuttleCraft s = ShuttleOfKind("arrival");
            if (s == null) return;
            StationFile f = Map.File;
            List<Int2> places = new List<Int2>();
            foreach (int o in s.Objects) if (f.objects[o].kind == "seat") places.Add(new Int2(f.objects[o].x, f.objects[o].y));
            foreach (int i in s.Cells) { Int2 c = Map.FromIndex(i); if (s.TurfKind(f, i) == StationFile.TurfFloor && !places.Contains(c) && !Map.IsSolid(c.x, c.y)) places.Add(c); }
            if (places.Count == 0) return;
            int k = 0;
            foreach (CrewMember c in Crew)
            {
                if (c.IsPlayer || c.IsSilicon || c.Dead) continue;
                Int2 at = places[k % places.Count];
                if (Player != null && at == Player.Cell) { k++; at = places[k % places.Count]; }
                int round = k / places.Count;   // more people than room: they stand close together
                Vector2 jitter = round == 0 ? Vector2.zero : new Vector2(((round * 37) % 7 - 3) * 0.08f, ((round * 53) % 7 - 3) * 0.06f);
                c.Position = new Vector2(at.x + 0.5f, at.y + 0.5f) + jitter;
                c.Velocity = Vector2.zero;
                c.InTransit = true;
                c.Riding = -1;
                c.Path.Clear();
                c.PathIndex = 0;
                RideAboard(s, c);   // on the approaching hull with everyone else, not waiting invisible at the dock
                k++;
            }
        }

        /// <summary>Shift start with the arrival titles: the player rides in on the arrivals shuttle, which drops out of
        /// bluespace and docks after so many seconds (StationUI.Intro).</summary>
        public void ArriveByShuttle(CrewMember c, float seconds)
        {
            ShuttleCraft s = ShuttleOfKind("arrival");
            if (s == null) return;
            Int2 seat = SeatAboard(s);
            c.Position = new Vector2(seat.x + 0.5f, seat.y + 0.5f);
            c.Velocity = Vector2.zero;
            c.InTransit = seconds > 0f;
            if (seconds > 0f) { ShuttleArrive(s, seconds); RideAboard(s, c); }
        }

        /// <summary>Puts someone standing on an approaching shuttle's tiles among its passengers: drawn on the flying hull
        /// (RideView) and set down in the same spot when it docks, so nobody pops out of thin air at the dock.</summary>
        void RideAboard(ShuttleCraft s, CrewMember c)
        {
            if (s == null || s.Mode != ShuttleMode.Arriving) return;
            int j = System.Array.IndexOf(s.Cells, Map.Index(c.Cell.x, c.Cell.y));
            if (j < 0) return;
            s.incoming.RemoveAll(kv => kv.Key == c);
            s.incoming.Add(new KeyValuePair<CrewMember, Vector3>(c, new Vector3(c.Position.x - c.Cell.x, c.Position.y - c.Cell.y, j)));
            c.Riding = Shuttles.IndexOf(s);
            c.InTransit = true;
        }
    }
}
