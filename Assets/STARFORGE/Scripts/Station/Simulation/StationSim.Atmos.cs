using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Atmosphere on the station: map → gas grid, doors and windows, vents, scrubbers, alarms, breaches.</summary>
    public partial class StationSim
    {
        public static bool LogEvents;   // audits log breaches and broken windows with their cause
        readonly HashSet<int> windowAt = new HashSet<int>();
        readonly HashSet<int> brokenWalls = new HashSet<int>();
        readonly HashSet<int> denseWindows = new HashSet<int>();   // panes, grilles, fans: hold air whatever the door over them does

        /// <summary>Does something on the tile hold air besides a door (a window under a shutter, a fan at an airlock)?</summary>
        bool PaneAt(int i)
        {
            Int2 c = Map.FromIndex(i);
            foreach (int k in Map.ObjectsAt(c.x, c.y))
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                if ((o.dense && (o.kind == "window" || o.kind == "inflatable")) || o.kind == "fan" || o.kind == "flaps")
                    return true;
            }
            return false;
        }
        bool DoorTileSealed(int i)
        {
            if (Map.File.turfKind[i] == StationFile.TurfWall && !brokenWalls.Contains(i)) return true;
            foreach (DoorState d in Map.DoorsOn(i % Map.Width, i / Map.Width))
                if (!d.Gone && !d.Open && !d.Info.windoor) return true;
            return PaneAt(i);
        }

        void RefreshDoorSeals(DoorState door)
        {
            foreach (int i in DoorTiles(door))
                if (!Map.Away(i)) Atmos.SetBlocked(i, DoorTileSealed(i));
        }

        bool[] doorWasOpen;
        public readonly List<int> Breaches = new List<int>();
        readonly Dictionary<int, float> areaAlarm = new Dictionary<int, float>();   // area → seconds in alarm
        float alarmScan, distroCheck = 20f;

        void InitTurfAtmos(int i, bool barrier)
        {
            int turf = Map.File.turfKind[i];
            bool space = turf == StationFile.TurfSpace;
            bool wall = turf == StationFile.TurfWall;
            Atmos.InitTile(i, space, wall);
            if (barrier) Atmos.MirrorFlags(i, space, true);
        }

        void InitAtmos()
        {
            StationFile f = Map.File;
            denseWindows.Clear();
            foreach (StationObject o in f.objects)
            {
                int i = o.x + o.y * f.width;
                if (o.kind == "window" || o.kind == "grille") { windowAt.Add(i); if (o.dense || o.kind == "grille") denseWindows.Add(i); }
                if (o.kind == "fan" || o.kind == "flaps") denseWindows.Add(i);   // tiny fans hold the air at airlocks
            }
            for (int i = 0; i < f.width * f.height; i++)
            {
                InitTurfAtmos(i, denseWindows.Contains(i));
            }
            // Directional windows hold air across their edge only (BM CanAtmosPass by direction).
            Atmos.EdgeBlocked = (a, b) => { Int2 ca = Map.FromIndex(a), cb = Map.FromIndex(b); return Map.EdgeBlocked(ca.x, ca.y, cb.x, cb.y); };
            doorWasOpen = new bool[Map.Doors.Length];
            for (int d = 0; d < Map.Doors.Length; d++)
            {
                // An airlock stands on an open turf that keeps its air; the door only stops it from flowing.
                DoorState s = Map.Doors[d];
                doorWasOpen[d] = s.Open;
                RefreshDoorSeals(s);
            }
        }

        IEnumerable<int> DoorTiles(DoorState s)
        {
            yield return s.Info.x + s.Info.y * Map.Width;
            if (s.Info.spanX != 0 || s.Info.spanY != 0) yield return s.Info.x + s.Info.spanX + (s.Info.y + s.Info.spanY) * Map.Width;
        }

        bool BrokenWall(int x, int y) { return Map.InBounds(x, y) && brokenWalls.Contains(Map.Index(x, y)); }

        void SyncDoorsToAtmos()
        {
            if (doorWasOpen.Length < Map.Doors.Length)
            {
                // doors built during the shift: counted as open so a closed new door seals its tile now
                int old = doorWasOpen.Length;
                System.Array.Resize(ref doorWasOpen, Map.Doors.Length);
                for (int d = old; d < doorWasOpen.Length; d++) doorWasOpen[d] = true;
            }
            for (int d = 0; d < Map.Doors.Length; d++)
            {
                DoorState s = Map.Doors[d];
                if (s.Open == doorWasOpen[d] || s.Info.windoor) continue;
                doorWasOpen[d] = s.Open;
                RefreshDoorSeals(s);
            }
        }

        void TickVents()
        {
            // Vents and scrubbers work through the pipe nets now (StationSim.Pipes.cs).
            TickPipes(0.5f);
            distroCheck -= 0.5f;
            if (distroCheck <= 0f)
            {
                distroCheck = 15f;
                GasMix distro = DistroNet;
                if (distro != null && distro.Pressure < 120f)
                {
                    // Atmos techs: the distribution loop is running dry — check the pumps from the air tank.
                    Machine pump = machinesByClass("pump").Find(p => p.Name == "Air to Distro") ?? machinesByClass("pump").Find(p => p.Name.Contains("to Distro")) ?? machinesByClass("pump").Find(p => p.Name.Contains("Distro") || p.Name.Contains("Air Out"));   // the station feed, not a local canister pump
                    StationTask t = CreateTask(TaskKind.FixAtmos, "engineering", pump != null ? pump.Cell : new Int2(0, 0), null,
                                               "давление в распределительной магистрали " + distro.Pressure.ToString("0") + " кПа", 2);
                    if (t != null) t.Machine = pump;
                }
            }
            alarmScan += 0.5f;
            if (alarmScan >= 2f) { alarmScan = 0f; ScanAlarms(); }
        }

        /// <summary>Air alarms (StationSim.AirAlarms.cs, BM airalarm.dm).</summary>
        void ScanAlarms() { AirAlarmsCycle(); }

        void ScanAlarmsOld()
        {
            Dictionary<int, string> problems = new Dictionary<int, string>();
            Dictionary<int, int> where = new Dictionary<int, int>();
            foreach (Machine m in machinesByClass("air_alarm"))
            {
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = m.X + dx, y = m.Y + dy;
                        if (!Map.InBounds(x, y)) continue;
                        int i = Map.Index(x, y);
                        if (Atmos.IsBlocked(i) || Map.File.turfKind[i] != StationFile.TurfFloor) continue;
                        string problem = null;
                        if (Atmos.Fire[i] > 0f) problem = "пожар";
                        // BM airalarm/engine and airalarm/server carry their own TLVs: the supermatter chamber and the cold
                        // server room run at low pressure on purpose
                        else if (Atmos.Pressure(i) < 60f && !(m.Type != null && (m.Type.Contains("/engine") || m.Type.Contains("/server")))) problem = "падение давления (" + Atmos.Pressure(i).ToString("0") + " кПа)";
                        else if (Atmos.Plasma[i] > 1f) problem = "утечка плазмы";
                        if (problem != null && !problems.ContainsKey(m.Area)) { problems[m.Area] = problem; where[m.Area] = i; }
                    }
            }
            foreach (KeyValuePair<int, string> kv in problems)
            {
                float t;
                areaAlarm.TryGetValue(kv.Key, out t);
                if (t <= 0f)
                {
                    StationArea a = Map.File.areas[kv.Key];
                    Announce("Атмосферная тревога: " + a.name + " — " + kv.Value + ".");
                    Int2 cell = Map.FromIndex(where[kv.Key]);
                    CreateTask(kv.Value == "пожар" ? TaskKind.Extinguish : TaskKind.FixAtmos, "atmos", cell, null, kv.Value + " в " + a.name, 3);
                }
                areaAlarm[kv.Key] = 30f;
            }
            List<int> keys = new List<int>(areaAlarm.Keys);
            foreach (int k in keys) if (!problems.ContainsKey(k)) areaAlarm[k] -= 2f;
        }

        public bool AreaInAlarm(int area) { return AreaAtmosAlarm != null && area >= 0 && area < AreaAtmosAlarm.Length && AreaAtmosAlarm[area]; }

        /// <summary>Hull breach: a wall or floor tile opens to space.</summary>
        public void Breach(Int2 cell, string cause)
        {
            if (!Map.InBounds(cell.x, cell.y)) return;
            int i = Map.Index(cell.x, cell.y);
            if (Atmos.IsSpace(i) || IsCaveEdge(i)) return;   // the asteroid's outer rock is indestructible
            Atmos.Breach(i);
            if (LogEvents) Debug.Log("STARFORGE BREACH " + cause + " at " + cell + " t=" + Elapsed.ToString("0"));
            brokenWalls.Add(i);
            if (!Breaches.Contains(i)) Breaches.Add(i);
            StationArea a = Map.AreaAt(cell.x, cell.y);
            CreateTask(TaskKind.SealBreach, "engineering", cell, null, "пробоина в " + (a != null ? a.name : "корпусе") + " (" + cause + ")", 3);
        }

        public bool SealBreach(Int2 cell)
        {
            int i = Map.Index(cell.x, cell.y);
            if (!Breaches.Contains(i)) return false;
            Breaches.Remove(i);
            brokenWalls.Remove(i);
            Atmos.Seal(i, Map.File.turfKind[i] == StationFile.TurfWall);
            return true;
        }

        public int NearestBreach(Vector2 pos, float max)
        {
            int best = -1;
            float bd = max * max;
            foreach (int i in Breaches)
            {
                Vector2 p = new Vector2(i % Map.Width + 0.5f, i / Map.Width + 0.5f);
                float d = (p - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        public bool SafeAir(Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return false;
            int i = Map.Index(cell.x, cell.y);
            return Atmos.Pressure(i) > 70f && Atmos.Fire[i] <= 0f && Atmos.Plasma[i] < 0.5f;
        }
    }
}
