using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Access levels on an ID card (BlueMoon ACCESS_* numbers).</summary>
    public class AccessSet
    {
        readonly HashSet<int> ids = new HashSet<int>();

        public AccessSet(IEnumerable<int> access) { if (access != null) foreach (int a in access) ids.Add(a); }
        /// <summary>Set while planning a repair route: this one pries firelocks open (a crowbar, or a cyborg — BM try_to_crowbar, attack_robot).</summary>
        public bool Firelocks;
        /// <summary>Set while planning a breach repair: an access-locked door is hacked through (BM: an engineer pulses the
        /// ID-scan wire or uses the RCD); bolts, welds and unpowered doors still stop the way.</summary>
        public bool Emergency;
        public bool Has(int id) { return ids.Contains(id); }
        public int Count { get { return ids.Count; } }
        public int[] Ids() { int[] a = new int[ids.Count]; ids.CopyTo(a); return a; }

        /// <summary>req_access: all listed; req_one_access: at least one listed.</summary>
        public bool Allows(StationDoor d)
        {
            foreach (int a in d.access) if (!ids.Contains(a)) return false;
            if (d.oneAccess.Length == 0) return true;
            foreach (int a in d.oneAccess) if (ids.Contains(a)) return true;
            return false;
        }
    }

    public class DoorState
    {
        public readonly StationDoor Info;
        public bool Open;
        public float CloseTimer;
        /// <summary>A firelock pried open with a crowbar stays open this long (an alarm does not slam it on the one prying).</summary>
        public float PriedFor;
        public bool Bolted;
        /// <summary>Taken apart during the shift (it stays in Doors so indices hold, but is off the map).</summary>
        public bool Gone;

        /// <summary>0 = closed, 1 = open; the sprite plays the opening frames in between.</summary>
        public float Anim;
        public float ForceStart = -1f, ForceLast = -1f;   // a mech prying the door open

        // Maintenance (BM airlock wires): panel, four wires, power, forced open with a crowbar.
        public bool PanelOpen;
        public readonly bool[] WireCut = new bool[4];      // power, bolts, id scanner, timing
        public int[] WireColor;                            // colour index of each wire (shuffled per door)
        public float PowerOffUntil;
        public bool Unpowered;                             // no power: does not open by itself
        public bool Forced;                                // pried open: stays open until power returns
        public bool Emagged;                               // BM obj_flags EMAGGED: bolted open for good
        public float DeniedFlash;

        public DoorState(StationDoor info)
        {
            Info = info;
            Open = info.startOpen;
            Anim = Open ? 1f : 0f;
        }

        public bool Public { get { return Info.access.Length == 0 && Info.oneAccess.Length == 0 || EmergencyAccess; } }
        /// <summary>BM airlock emergency: the keycard «Emergency Maintenance Access» opens the maintenance airlocks to all.</summary>
        public bool EmergencyAccess;
        /// <summary>Blast doors and shutters move only from their buttons.</summary>
        public bool ButtonOnly { get { return Info.kind == "shutter" || Info.kind == "firelock"; } }
        /// <summary>A BM mineral door: pushed open by hand, no power or access.</summary>
        public bool Manual { get { return Info.kind == "mineral"; } }
        /// <summary>BM firedoor: shut by the area's fire alarm or a rush of air, opened by a reset or a crowbar.</summary>
        public bool Firelock { get { return Info.kind == "firelock"; } }
        public bool Welded;
        public float EmergencyUntil;   // pried open: no emergency close until then
        /// <summary>BM cyclelinkedairlock: the other door of an airlock pair; opening one closes the other.</summary>
        public DoorState CycleLink;
        public float OpenedAt;
        public bool WasOpen;
        /// <summary>People can pass once the leaves have mostly moved apart.</summary>
        public bool Passing { get { return Open && Anim > 0.6f; } }
    }

    /// <summary>
    /// Walkability, doors, areas and useful spots of a station. Pure simulation, no rendering.
    /// </summary>
    public class StationMap
    {
        public readonly StationFile File;
        public readonly int Width, Height;
        public DoorState[] Doors;
        readonly bool[] solid;
        readonly bool[] table;
        readonly int[] doorAt;
        /// <summary>Objects on each tile (indices into File.objects), for examine menus and breakable structures.</summary>
        readonly Dictionary<int, List<int>> objectsAt = new Dictionary<int, List<int>>();
        public bool[] Removed;
        /// <summary>Tiles of a shuttle that is away (BM: its turfs left with it): open space, no doors (StationSim.Shuttles).</summary>
        bool[] away;
        public bool Away(int i) { return away[i]; }
        public bool Away(int x, int y) { return InBounds(x, y) && away[Index(x, y)]; }
        public void SetAway(int i, bool a) { away[i] = a; }
        /// <summary>Lava and chasms: you can step in (and burn), bots never path through them.</summary>
        bool[] hazard;
        public bool Hazard(int x, int y) { return hazard != null && InBounds(x, y) && hazard[Index(x, y)]; }
        public void SetHazard(int i, bool h) { if (hazard == null) hazard = new bool[Width * Height]; hazard[i] = h; }
        /// <summary>Bluespace around a shuttle in transit: nobody steps off into it.</summary>
        bool[] noWalk;
        public bool NoWalk(int x, int y) { return noWalk != null && InBounds(x, y) && noWalk[Index(x, y)] && File.turfKind[Index(x, y)] == StationFile.TurfSpace; }
        public void SetNoWalk(int i, bool b) { if (noWalk == null) noWalk = new bool[Width * Height]; noWalk[i] = b; }
        /// <summary>Thin walls on tile edges (directional windows): bits 1 N, 2 S, 4 E, 8 W like DM dirs.</summary>
        readonly byte[] edges;
        readonly List<StationObject> mineralDoors = new List<StationObject>();
        readonly Dictionary<string, List<Int2>> deptSpots = new Dictionary<string, List<Int2>>();
        readonly Dictionary<string, List<Int2>> roleSpots = new Dictionary<string, List<Int2>>();
        readonly List<Int2> hallway = new List<Int2>();
        readonly Dictionary<string, List<Int2>> jobSpawns = new Dictionary<string, List<Int2>>();
        readonly List<Int2> arrivals = new List<Int2>();

        public StationMap(StationFile f)
        {
            File = f;
            Width = f.width;
            Height = f.height;
            int n = Width * Height;
            solid = new bool[n];
            away = new bool[n];
            table = new bool[n];
            doorAt = new int[n];
            for (int i = 0; i < n; i++)
            {
                doorAt[i] = -1;
                solid[i] = f.turfKind[i] != StationFile.TurfFloor;
            }
            HashSet<int> nearInteractive = new HashSet<int>();
            Removed = new bool[f.objects.Length];
            edges = new byte[n];
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (ContentFilter.IsAdult(o.type, o.name)) { Removed[k] = true; continue; }   // 18+ objects of the BM map are left out
                if (o.type != null && o.type.StartsWith("/obj/structure/mineral_door")) { Removed[k] = true; mineralDoors.Add(o); continue; }   // a door you push open by hand (below)
                int i = o.x + o.y * Width;
                List<int> at;
                if (!objectsAt.TryGetValue(i, out at)) { at = new List<int>(); objectsAt[i] = at; }
                at.Add(k);
                if (o.dense && !IsRailing(o)) solid[i] = true;   // a railing guards one edge, the tile stays walkable
                if (IsEdgeWindow(o)) edges[i] |= (byte)o.dir;
                if (o.kind == "table") table[i] = true;
                if (o.kind == "computer" || o.kind == "machine" || o.kind == "table" || o.kind == "seat")
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (InBounds(o.x + dx, o.y + dy)) nearInteractive.Add(o.x + dx + (o.y + dy) * Width);
            }
            // BM mineral doors (wood, paper frame, rustic, glass...): opened by hand, no power, no access; while open the
            // doorway is clear (STARFORGE draws no open leaf for them yet)
            if (mineralDoors.Count > 0)
            {
                List<StationDoor> all = new List<StationDoor>(f.doors);
                foreach (StationObject o in mineralDoors)
                    if (!all.Exists(sd => sd.x == o.x && sd.y == o.y && sd.kind == "mineral"))
                    {
                        // BM's open look and opening frames for this door type (Tools/import_rotations.py)
                        int open = -1;
                        SortedDictionary<int, int> frames = new SortedDictionary<int, int>();
                        if (f.rotations != null)
                            foreach (StationRotation r in f.rotations)
                            {
                                if (r.dir != o.dir || r.type == null || !r.type.StartsWith(o.type + "|")) continue;
                                string tail = r.type.Substring(o.type.Length + 1);
                                if (tail == "open") open = r.s;
                                else if (tail.StartsWith("opening|")) { int fi; if (int.TryParse(tail.Substring(8), out fi)) frames[fi] = r.s; }
                            }
                        all.Add(new StationDoor { x = o.x, y = o.y, name = o.name, type = o.type, closed = o.s, open = open, anim = new List<int>(frames.Values).ToArray(), kind = "mineral", dir = o.dir });
                    }
                f.doors = all.ToArray();   // the cached station takes them once; later shifts find them there
            }
            Doors = new DoorState[f.doors.Length];
            for (int d = 0; d < f.doors.Length; d++)
            {
                Doors[d] = new DoorState(f.doors[d]);
                PutDoor(f.doors[d].x + f.doors[d].y * Width, d);   // a shutter over a window or a counter stays as solid as what it covers
                int sx = f.doors[d].x + f.doors[d].spanX, sy = f.doors[d].y + f.doors[d].spanY;
                // a double airlock (multi_tile) covers its second tile too, shutters there included
                if ((f.doors[d].spanX != 0 || f.doors[d].spanY != 0) && InBounds(sx, sy)) PutDoor(Index(sx, sy), d);
            }
            LinkCycledAirlocks();

            for (int i = 0; i < n; i++)
            {
                if (solid[i] || doorAt[i] >= 0) continue;
                StationArea a = f.areas[f.area[i]];
                Int2 p = new Int2(i % Width, i / Width);
                if (a.department == "hallway") hallway.Add(p);
                if (!string.IsNullOrEmpty(a.role)) Add(roleSpots, a.role, p);
                if (nearInteractive.Contains(i)) Add(deptSpots, a.department, p);
            }
            foreach (StationSpawn s in f.spawns) Add(jobSpawns, s.job, new Int2(s.x, s.y));
            foreach (StationPoint p in f.latejoin) arrivals.Add(new Int2(p.x, p.y));
            if (arrivals.Count == 0 && roleSpots.ContainsKey("arrivals")) arrivals.AddRange(roleSpots["arrivals"]);
        }

        static void Add(Dictionary<string, List<Int2>> d, string key, Int2 p)
        {
            List<Int2> l;
            if (!d.TryGetValue(key, out l)) { l = new List<Int2>(); d.Add(key, l); }
            l.Add(p);
        }

        static readonly List<int> none = new List<int>();

        /// <summary>Objects still standing on a tile (windows, grilles, tables, machines, decals...).</summary>
        public List<int> ObjectsAt(int x, int y)
        {
            List<int> l;
            return InBounds(x, y) && objectsAt.TryGetValue(Index(x, y), out l) ? l : none;
        }

        /// <summary>Adds an object built during the shift (a barricade). Returns its index.</summary>
        public int AddObject(StationObject o)
        {
            StationObject[] objs = new StationObject[File.objects.Length + 1];
            System.Array.Copy(File.objects, objs, File.objects.Length);
            int k = File.objects.Length;
            objs[k] = o;
            File.objects = objs;   // a new array: the cached station keeps its own
            bool[] rem = new bool[objs.Length];
            System.Array.Copy(Removed, rem, Removed.Length);
            Removed = rem;
            List<int> l;
            int i = Index(o.x, o.y);
            if (!objectsAt.TryGetValue(i, out l)) { l = new List<int>(); objectsAt[i] = l; }
            l.Add(k);
            RecomputeCell(o.x, o.y);
            return k;
        }

        /// <summary>Adds many objects at once (a generated planet's flora): one copy of the arrays, not one per object.</summary>
        public void AddObjects(List<StationObject> add)
        {
            if (add == null || add.Count == 0) return;
            int n0 = File.objects.Length;
            StationObject[] objs = new StationObject[n0 + add.Count];
            System.Array.Copy(File.objects, objs, n0);
            for (int k = 0; k < add.Count; k++) objs[n0 + k] = add[k];
            File.objects = objs;
            bool[] rem = new bool[objs.Length];
            System.Array.Copy(Removed, rem, Removed.Length);
            Removed = rem;
            for (int k = 0; k < add.Count; k++)
            {
                StationObject o = add[k];
                List<int> l;
                int i = Index(o.x, o.y);
                if (!objectsAt.TryGetValue(i, out l)) { l = new List<int>(); objectsAt[i] = l; }
                l.Add(n0 + k);
                RecomputeCell(o.x, o.y);
            }
        }

        /// <summary>Removes a broken or dismantled object and recomputes its tile.</summary>
        public void RemoveObject(int k)
        {
            if (k < 0 || k >= Removed.Length || Removed[k]) return;
            Removed[k] = true;
            StationObject o = File.objects[k];
            RecomputeCell(o.x, o.y);
        }

        /// <summary>Moves an object (a dragged closet) to another tile.</summary>
        public void MoveObject(int k, int x, int y)
        {
            StationObject o = File.objects[k];
            List<int> l;
            if (objectsAt.TryGetValue(Index(o.x, o.y), out l)) l.Remove(k);
            int ox = o.x, oy = o.y;
            o.x = x; o.y = y;
            if (!objectsAt.TryGetValue(Index(x, y), out l)) { l = new List<int>(); objectsAt[Index(x, y)] = l; }
            l.Add(k);
            RecomputeCell(ox, oy);
            RecomputeCell(x, y);
        }

        /// <summary>Open lockers can be walked through, closed ones cannot.</summary>
        public void SetDense(int k, bool dense)
        {
            StationObject o = File.objects[k];
            if (o.dense == dense) return;
            o.dense = dense;
            RecomputeCell(o.x, o.y);
        }

        /// <summary>Lattice built during the shift over space (rods): walkable, still open to space.</summary>
        public readonly HashSet<int> Lattice = new HashSet<int>();

        readonly HashSet<int> extraSolid = new HashSet<int>();

        /// <summary>A tile made solid by something that is not a map object (a mold growth...).</summary>
        public void SetSolidExtra(int i, bool on)
        {
            if (on) extraSolid.Add(i); else extraSolid.Remove(i);
            RecomputeCell(i % Width, i / Width);
        }

        public void RecomputeCell(int x, int y)
        {
            int i = Index(x, y);
            bool s = File.turfKind[i] != StationFile.TurfFloor || extraSolid.Contains(i), tb = false;
            if (File.turfKind[i] == StationFile.TurfSpace && (Lattice.Contains(i) || ObjectsAt(x, y).Exists(j => !Removed[j] && File.objects[j].kind == "lattice"))) s = false;   // walkable lattice
            foreach (int j in ObjectsAt(x, y))
            {
                if (Removed[j]) continue;
                if (File.objects[j].dense && !IsRailing(File.objects[j])) s = true;
                if (File.objects[j].kind == "table") tb = true;
            }
            solid[i] = s;
            table[i] = tb;
            byte e = 0;
            foreach (int j in ObjectsAt(x, y)) if (!Removed[j] && IsEdgeWindow(File.objects[j])) e |= (byte)File.objects[j].dir;
            edges[i] = e;
        }

        static bool IsEdgeWindow(StationObject o)
        {
            return (o.kind == "window" && !o.dense && (o.dir == 1 || o.dir == 2 || o.dir == 4 || o.dir == 8)) || IsRailing(o);
        }

        /// <summary>BM railings block only the side they face (CanPass by dir; a diagonal one two sides), never the tile.</summary>
        public static bool IsRailing(StationObject o)
        {
            return o.type != null && (o.type.StartsWith("/obj/structure/railing") || o.type.StartsWith("/obj/structure/fluff/railing")) && !o.type.Contains("corner") && o.dir != 0;
        }

        public byte EdgesAt(int x, int y) { return InBounds(x, y) ? edges[Index(x, y)] : (byte)0; }

        /// <summary>Is the step from one cell to a neighbouring one (also diagonal) crossing a directional window?</summary>
        public bool EdgeBlocked(int x0, int y0, int x1, int y1)
        {
            int dx = x1 - x0, dy = y1 - y0;
            if (dx != 0 && dy != 0)
                return EdgeBlocked(x0, y0, x1, y0) || EdgeBlocked(x1, y0, x1, y1) || EdgeBlocked(x0, y0, x0, y1) || EdgeBlocked(x0, y1, x1, y1);
            byte from = EdgesAt(x0, y0), to = EdgesAt(x1, y1);
            if (dx > 0) return (from & 4) != 0 || (to & 8) != 0;
            if (dx < 0) return (from & 8) != 0 || (to & 4) != 0;
            if (dy > 0) return (from & 1) != 0 || (to & 2) != 0;
            if (dy < 0) return (from & 2) != 0 || (to & 1) != 0;
            return false;
        }

        /// <summary>Does a body box (centre, half size) touch a directional window line?</summary>
        public bool BoxHitsEdge(Vector2 c, float r)
        {
            int x0 = Mathf.FloorToInt(c.x - r) - 1, x1 = Mathf.FloorToInt(c.x + r) + 1;
            int y0 = Mathf.FloorToInt(c.y - r) - 1, y1 = Mathf.FloorToInt(c.y + r) + 1;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    byte e = EdgesAt(x, y);
                    if (e == 0) continue;
                    // The thin wall spans its own column (or row); the body centre must be in it to bump into it.
                    bool spanX = c.x >= x && c.x < x + 1, spanY = c.y >= y && c.y < y + 1;
                    if ((e & 1) != 0 && spanX && c.y - r < y + 1 && c.y + r > y + 1) return true;
                    if ((e & 2) != 0 && spanX && c.y - r < y && c.y + r > y) return true;
                    if ((e & 4) != 0 && spanY && c.x - r < x + 1 && c.x + r > x + 1) return true;
                    if ((e & 8) != 0 && spanY && c.x - r < x && c.x + r > x) return true;
                }
            return false;
        }

        public bool InBounds(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
        public int Index(int x, int y) { return x + y * Width; }
        public Int2 FromIndex(int i) { return new Int2(i % Width, i / Width); }

        public StationArea AreaAt(int x, int y)
        {
            return InBounds(x, y) ? File.areas[File.area[Index(x, y)]] : null;
        }

        readonly Dictionary<int, List<int>> stackedDoors = new Dictionary<int, List<int>>();

        /// <summary>A door built during the shift (an airlock assembly finished): appended, so the old indices hold.</summary>
        public DoorState AddDoor(StationDoor info, bool open)
        {
            int d = Doors.Length;
            System.Array.Resize(ref Doors, d + 1);
            DoorState s = new DoorState(info);
            s.Open = open;
            s.Anim = open ? 1f : 0f;
            Doors[d] = s;
            PutDoor(Index(info.x, info.y), d);
            return s;
        }

        /// <summary>A door taken apart: off its tile (DoorAt, DoorsOn and paths no longer see it).</summary>
        public void RemoveDoor(DoorState s)
        {
            int d = System.Array.IndexOf(Doors, s);
            if (d < 0 || s.Gone) return;
            s.Gone = true;
            s.Open = true;
            foreach (int i in new[] { Index(s.Info.x, s.Info.y), (s.Info.spanX != 0 || s.Info.spanY != 0) && InBounds(s.Info.x + s.Info.spanX, s.Info.y + s.Info.spanY) ? Index(s.Info.x + s.Info.spanX, s.Info.y + s.Info.spanY) : -1 })
            {
                if (i < 0) continue;
                List<int> st;
                if (stackedDoors.TryGetValue(i, out st))
                {
                    st.Remove(d);
                    if (st.Count == 1) { doorAt[i] = st[0]; stackedDoors.Remove(i); }
                    else if (st.Count == 0) { doorAt[i] = -1; stackedDoors.Remove(i); }
                    else doorAt[i] = st[st.Count - 1];
                }
                else if (doorAt[i] == d) doorAt[i] = -1;
            }
        }

        /// <summary>An airlock under shutters or a firelock: every door on the tile is kept (DoorAt picks the one that blocks).</summary>
        void PutDoor(int i, int d)
        {
            if (doorAt[i] >= 0 && doorAt[i] != d)
            {
                List<int> st;
                if (!stackedDoors.TryGetValue(i, out st)) { st = new List<int> { doorAt[i] }; stackedDoors[i] = st; }
                if (!st.Contains(d)) st.Add(d);
            }
            doorAt[i] = d;
        }

        /// <summary>The door that matters on the tile: of several (an airlock with shutters over it), a closed shutter
        /// first, then a closed airlock; when all are open, the airlock.</summary>
        public DoorState DoorAt(int x, int y)
        {
            if (!InBounds(x, y)) return null;
            int i = Index(x, y);
            if (away[i]) return null;
            List<int> st;
            if (stackedDoors.TryGetValue(i, out st))
            {
                DoorState pick = null;
                int rank = -1;
                foreach (int k in st)
                {
                    DoorState s = Doors[k];
                    int r = !s.Open && s.ButtonOnly ? 3 : !s.Open ? 2 : !s.ButtonOnly ? 1 : 0;
                    if (r > rank) { rank = r; pick = s; }
                }
                return pick;
            }
            int d = doorAt[i];
            return d >= 0 ? Doors[d] : null;
        }

        /// <summary>Every door on the tile (usually one).</summary>
        public IEnumerable<DoorState> DoorsOn(int x, int y)
        {
            if (!InBounds(x, y)) yield break;
            int i = Index(x, y);
            if (away[i]) yield break;
            List<int> st;
            if (stackedDoors.TryGetValue(i, out st)) { foreach (int k in st) yield return Doors[k]; yield break; }
            if (doorAt[i] >= 0) yield return Doors[doorAt[i]];
        }

        /// <summary>Static obstacle (wall, space, dense object). Doors are handled separately.</summary>
        public bool IsSolid(int x, int y) { return !InBounds(x, y) || solid[Index(x, y)]; }
        /// <summary>Tables, counters and racks: solid, but someone standing on one can walk along them.</summary>
        public bool IsTable(int x, int y) { return InBounds(x, y) && table[Index(x, y)]; }

        /// <summary>Can an agent with this access stand on or pass the cell (doors open for it)?</summary>
        public bool Passable(int x, int y, AccessSet access)
        {
            if (IsSolid(x, y)) return false;
            DoorState d = DoorAt(x, y);
            if (d == null) return true;
            if (d.Firelock && !d.Bolted && access != null && access.Firelocks) return true;
            if (d.Bolted || d.Welded || d.ButtonOnly || d.Unpowered) return d.Open;
            return d.Open || d.Public || (access != null && (access.Emergency || access.Allows(d.Info)));
        }

        public List<Int2> DepartmentSpots(string dept)
        {
            List<Int2> l;
            if (dept == "robotics" && roleSpots.TryGetValue("robotics", out l) && l.Count > 0) return l;
            return deptSpots.TryGetValue(dept, out l) ? l : null;
        }

        public List<Int2> RoleSpots(string role)
        {
            List<Int2> l;
            return roleSpots.TryGetValue(role, out l) ? l : null;
        }

        public List<Int2> Hallway { get { return hallway; } }
        public List<Int2> Arrivals { get { return arrivals; } }

        public List<Int2> SpawnsFor(string jobTitle)
        {
            List<Int2> l;
            return jobTitle != null && jobSpawns.TryGetValue(jobTitle, out l) ? l : null;
        }

        /// <summary>BM cyclelinkAirlock: from an airlock with a cyclelink_helper, look up to 6 tiles its way for the airlock
        /// whose helper points back; the two become a pair.</summary>
        void LinkCycledAirlocks()
        {
            Dictionary<int, DoorState> at = new Dictionary<int, DoorState>();
            foreach (DoorState d in Doors) if (d.Info.cycleDir != 0 && d.Info.kind == "airlock") at[Index(d.Info.x, d.Info.y)] = d;
            foreach (DoorState d in Doors)
            {
                int dir = d.Info.cycleDir;
                if (dir == 0 || d.CycleLink != null || d.Info.kind != "airlock") continue;
                int dx = dir == 4 ? 1 : dir == 8 ? -1 : 0, dy = dir == 1 ? 1 : dir == 2 ? -1 : 0;
                int back = dir == 1 ? 2 : dir == 2 ? 1 : dir == 4 ? 8 : 4;
                for (int k = 1; k <= 6; k++)
                {
                    int x = d.Info.x + dx * k, y = d.Info.y + dy * k;
                    if (!InBounds(x, y)) break;
                    DoorState o;
                    if (at.TryGetValue(Index(x, y), out o) && o.Info.cycleDir == back && o.CycleLink == null) { d.CycleLink = o; o.CycleLink = d; break; }
                }
            }
        }

        public int CycledPairs { get { int n = 0; foreach (DoorState d in Doors) if (d.CycleLink != null) n++; return n / 2; } }

        float doorClock;

        /// <summary>Opens doors touched by an agent and closes empty ones after a delay.</summary>
        public void TickDoors(float dt, List<Vector2> occupants)
        {
            doorClock += dt;
            foreach (DoorState d in Doors)
            {
                if (d.Open && !d.WasOpen) d.OpenedAt = doorClock;
                d.WasOpen = d.Open;
            }
            foreach (DoorState d in Doors)
            {
                // airlock cycling: the door opened last closes its partner (which still waits for anyone standing in it)
                if (d.Open && d.CycleLink != null && d.CycleLink.Open && d.OpenedAt > d.CycleLink.OpenedAt && !d.CycleLink.Forced)
                    d.CycleLink.CloseTimer = Mathf.Min(d.CycleLink.CloseTimer, 0.2f);
                if (d.PriedFor > 0f) { d.PriedFor -= dt; d.Open = true; }
                d.Anim = Mathf.MoveTowards(d.Anim, d.Open ? 1f : 0f, dt / (d.ButtonOnly || d.Manual ? 0.9f : 0.45f));   // a wooden door swings slowly (BM mineral_door: 10 ds)
                if (d.DeniedFlash > 0f) d.DeniedFlash -= dt;
                if (!d.Open || d.ButtonOnly || d.Forced || d.Unpowered || d.Manual) continue;   // a mineral door stays as it was left: no closer on it
                bool occupied = false;
                foreach (Vector2 p in occupants)
                    if (Mathf.Abs(p.x - (d.Info.x + 0.5f + d.Info.spanX * 0.5f)) < 0.9f + d.Info.spanX * 0.5f
                        && Mathf.Abs(p.y - (d.Info.y + 0.5f + d.Info.spanY * 0.5f)) < 0.9f + d.Info.spanY * 0.5f) { occupied = true; break; }
                if (occupied) { d.CloseTimer = 1.2f; continue; }
                d.CloseTimer -= dt;
                if (d.CloseTimer <= 0f) d.Open = false;
            }
        }
    }

    /// <summary>A* over the station grid with door access. Reuses its buffers between calls.</summary>
    public class Pathfinder
    {
        readonly StationMap map;
        readonly float[] g;
        readonly int[] parent;
        readonly int[] stamp;
        readonly int[] closedStamp;
        int generation;
        readonly List<int> heap = new List<int>();
        readonly float[] f;
        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        public int MaxNodes = 40000;

        public Pathfinder(StationMap map)
        {
            this.map = map;
            int n = map.Width * map.Height;
            g = new float[n];
            f = new float[n];
            parent = new int[n];
            stamp = new int[n];
            closedStamp = new int[n];
        }

        static float H(int x0, int y0, int x1, int y1)
        {
            int dx = Mathf.Abs(x0 - x1), dy = Mathf.Abs(y0 - y1);
            return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy);
        }

        /// <summary>Fills <paramref name="path"/> with cells from start (exclusive) to goal. Returns false if unreachable.</summary>
        public bool Find(Int2 start, Int2 goal, AccessSet access, List<Int2> path)
        {
            path.Clear();
            if (!map.InBounds(goal.x, goal.y) || !map.Passable(goal.x, goal.y, access)) return false;
            generation++;
            heap.Clear();
            int w = map.Width;
            int s = map.Index(start.x, start.y), t = map.Index(goal.x, goal.y);
            g[s] = 0f;
            f[s] = H(start.x, start.y, goal.x, goal.y);
            parent[s] = -1;
            stamp[s] = generation;
            Push(s);
            int expanded = 0;
            while (heap.Count > 0 && expanded++ < MaxNodes)
            {
                int cur = Pop();
                if (closedStamp[cur] == generation) continue;
                closedStamp[cur] = generation;
                if (cur == t)
                {
                    for (int c = t; c != s && c >= 0; c = parent[c]) path.Add(new Int2(c % w, c / w));
                    path.Reverse();
                    return true;
                }
                int cx = cur % w, cy = cur / w;
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k];
                    if (!map.InBounds(nx, ny) || !map.Passable(nx, ny, access) || map.Hazard(nx, ny) || map.EdgeBlocked(cx, cy, nx, ny)) continue;
                    if (k >= 4 && (!map.Passable(cx + DX[k], cy, access) || !map.Passable(cx, cy + DY[k], access)
                                   || map.DoorAt(nx, ny) != null || map.DoorAt(cx, cy) != null)) continue;
                    int ni = nx + ny * w;
                    if (closedStamp[ni] == generation) continue;
                    float ng = g[cur] + (k >= 4 ? 1.4142f : 1f);
                    if (stamp[ni] == generation && ng >= g[ni]) continue;
                    stamp[ni] = generation;
                    g[ni] = ng;
                    f[ni] = ng + H(nx, ny, goal.x, goal.y);
                    parent[ni] = cur;
                    Push(ni);
                }
            }
            return false;
        }

        void Push(int node)
        {
            heap.Add(node);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (f[heap[p]] <= f[heap[i]]) break;
                int tmp = heap[p]; heap[p] = heap[i]; heap[i] = tmp;
                i = p;
            }
        }

        int Pop()
        {
            int top = heap[0];
            int last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            if (heap.Count > 0)
            {
                heap[0] = last;
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < heap.Count && f[heap[l]] < f[heap[m]]) m = l;
                    if (r < heap.Count && f[heap[r]] < f[heap[m]]) m = r;
                    if (m == i) break;
                    int tmp = heap[m]; heap[m] = heap[i]; heap[i] = tmp;
                    i = m;
                }
            }
            return top;
        }
    }
}
