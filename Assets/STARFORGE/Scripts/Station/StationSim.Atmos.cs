using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Atmosphere on the station: map → gas grid, doors and windows, vents, scrubbers, alarms, breaches.</summary>
    public partial class StationSim
    {
        readonly HashSet<int> windowAt = new HashSet<int>();
        readonly HashSet<int> brokenWalls = new HashSet<int>();
        bool[] doorWasOpen;
        public readonly List<int> Breaches = new List<int>();
        readonly Dictionary<int, float> areaAlarm = new Dictionary<int, float>();   // area → seconds in alarm
        float alarmScan;

        void InitAtmos()
        {
            StationFile f = Map.File;
            HashSet<int> denseWindows = new HashSet<int>();
            foreach (StationObject o in f.objects)
            {
                int i = o.x + o.y * f.width;
                if (o.kind == "window" || o.kind == "grille") { windowAt.Add(i); if (o.dense || o.kind == "grille") denseWindows.Add(i); }
                if (o.kind == "fan" || o.kind == "flaps") denseWindows.Add(i);   // tiny fans hold the air at airlocks
            }
            for (int i = 0; i < f.width * f.height; i++)
            {
                bool space = f.turfKind[i] == StationFile.TurfSpace;
                bool blocked = f.turfKind[i] == StationFile.TurfWall || denseWindows.Contains(i);
                Atmos.InitTile(i, space, blocked);
            }
            doorWasOpen = new bool[Map.Doors.Length];
            for (int d = 0; d < Map.Doors.Length; d++)
            {
                // An airlock stands on an open turf that keeps its air; the door only stops it from flowing.
                DoorState s = Map.Doors[d];
                doorWasOpen[d] = s.Open;
                foreach (int di in DoorTiles(s))
                {
                    Atmos.InitTile(di, false, false);
                    if (!s.Info.windoor && !s.Open) Atmos.SetBlocked(di, true);
                }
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
            for (int d = 0; d < Map.Doors.Length; d++)
            {
                DoorState s = Map.Doors[d];
                if (s.Open == doorWasOpen[d] || s.Info.windoor) continue;
                doorWasOpen[d] = s.Open;
                foreach (int di in DoorTiles(s)) Atmos.SetBlocked(di, !s.Open);
            }
        }

        void TickVents()
        {
            foreach (Machine m in machinesByClass("vent"))
            {
                if (m.Broken || !AreaPowered(m.Area)) continue;
                int i = m.X + m.Y * Map.Width;
                if (Atmos.IsBlocked(i) || Atmos.IsSpace(i)) continue;
                float p = Atmos.Pressure(i);
                if (p < 101f)
                {
                    float add = Mathf.Min(6f, (101.3f - p) * 0.25f);
                    Atmos.AddGas(i, add * 0.21f, add * 0.79f, 0f, 0f, AtmosGrid.T20C);
                }
            }
            foreach (Machine m in machinesByClass("scrubber"))
            {
                if (m.Broken || !AreaPowered(m.Area)) continue;
                int i = m.X + m.Y * Map.Width;
                if (Atmos.CO2[i] > 0.05f || Atmos.Plasma[i] > 0.05f)
                {
                    Atmos.CO2[i] *= 0.6f;
                    Atmos.Plasma[i] *= 0.6f;
                    Atmos.Activate(i);
                }
            }
            alarmScan += 0.2f;
            if (alarmScan >= 2f) { alarmScan = 0f; ScanAlarms(); }
        }

        /// <summary>Air alarms: an area with low pressure, plasma or fire reports to engineering and creates a task.</summary>
        void ScanAlarms()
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
                        else if (Atmos.Pressure(i) < 60f) problem = "падение давления (" + Atmos.Pressure(i).ToString("0") + " кПа)";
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

        public bool AreaInAlarm(int area) { float t; return areaAlarm.TryGetValue(area, out t) && t > 0f; }

        /// <summary>Hull breach: a wall or floor tile opens to space.</summary>
        public void Breach(Int2 cell, string cause)
        {
            if (!Map.InBounds(cell.x, cell.y)) return;
            int i = Map.Index(cell.x, cell.y);
            if (Atmos.IsSpace(i)) return;
            Atmos.Breach(i);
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
