using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Fire alarms and firelocks by BM code/game/machinery/firealarm.dm, doors/firedoor.dm and area firealert/firereset.
    /// A fire alarm goes off by hand or by itself when its tile gets hotter than T0C + 200 or colder than the body's cold
    /// limit (260.15 K), at most once per 6.7 s (the length of FireAlarm.ogg). The alarm puts its whole area on alert:
    /// every firelock of the area shuts (and shuts again every 10 s while the alert lasts). Pulling the alarm again resets
    /// the area — the firelocks open, except where the area on their other side is on fire too. An open firelock also
    /// slams shut on its own when air rushes across it (decompression), unless it was pried open in the last 6 s.
    /// A crowbar pries a firelock open or shut; a bare hand only bangs on it.
    /// </summary>
    public partial class StationSim
    {
        public const float FireAlarmHot = 273.15f + 200f, FireAlarmCold = 310.15f - 50f, FireAlarmCooldown = 6.7f;
        public bool[] AreaFire;
        List<DoorState>[] firelocksByArea;
        readonly Dictionary<DoorState, HashSet<int>> firelockAreas = new Dictionary<DoorState, HashSet<int>>();
        float fireTick, fireReclose;

        void InitFireAlarms()
        {
            int na = Map.File.areas.Length;
            AreaFire = new bool[na];
            firelocksByArea = new List<DoorState>[na];
            foreach (DoorState d in Map.Doors)
            {
                if (!d.Firelock) continue;
                // BM CalculateAffectingAreas: the door's own area and cardinal open turfs.
                var areas = new HashSet<int> { Map.File.area[Map.Index(d.Info.x, d.Info.y)] };
                foreach (Int2 offset in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int x = d.Info.x + offset.x, y = d.Info.y + offset.y;
                    if (!Map.InBounds(x, y)) continue;
                    int i = Map.Index(x, y);
                    if (Map.File.turfKind[i] != StationFile.TurfWall) areas.Add(Map.File.area[i]);
                }
                firelockAreas.Add(d, areas);
                foreach (int area in areas)
                {
                    if (firelocksByArea[area] == null) firelocksByArea[area] = new List<DoorState>();
                    firelocksByArea[area].Add(d);
                }
            }
            foreach (Machine m in machinesByClass("fire_alarm")) m.Timer = 0f;
        }

        public int FirelockCount { get { int n = 0; foreach (DoorState d in Map.Doors) if (d.Firelock) n++; return n; } }

        public List<DoorState> FirelocksOf(int area) { return area >= 0 && firelocksByArea != null && area < firelocksByArea.Length && firelocksByArea[area] != null ? firelocksByArea[area] : new List<DoorState>(); }

        /// <summary>firealarm/alarm(): the area goes on alert (needs power, once per cooldown).</summary>
        public bool FireAlarmTrigger(Machine alarm, CrewMember who)
        {
            if (alarm.Broken || !Powered(alarm) || alarm.Timer > 0f) return false;
            alarm.Timer = FireAlarmCooldown;
            Sfx("firealarm", alarm.Center);
            FireAlert(alarm.Area, alarm);
            return true;
        }

        /// <summary>area/firealert: lights and the firelocks of the area shut.</summary>
        public void FireAlert(int area, Machine source)
        {
            if (area < 0 || AreaFire == null || area >= AreaFire.Length) return;
            if (!AreaFire[area])
            {
                AreaFire[area] = true;
                ModifyFirelocks(area, false);
                StationArea a = Map.File.areas[area];
                Color col;
                string ch = RadioSystem.ChannelOf("engineering", out col);
                Radio.Post(new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = "Пожарная сигнализация", Text = "Пожарная тревога: " + a.name + ".", System = true });
                Int2 cell = source != null ? source.Cell : FirelocksOf(area).Count > 0 ? new Int2(FirelocksOf(area)[0].Info.x, FirelocksOf(area)[0].Info.y) : new Int2(0, 0);
                CreateTask(TaskKind.FixAtmos, "atmos", cell, null, "пожарная тревога в " + a.name, 2);
            }
        }

        /// <summary>area/firereset: firelocks open again (not toward an area that is on fire), the alarms quiet.</summary>
        public void FireReset(int area)
        {
            if (area < 0 || AreaFire == null || area >= AreaFire.Length || !AreaFire[area]) return;
            if (!EnvPowered(area)) return;   // "No resetting if there's no power"
            AreaFire[area] = false;
            ModifyFirelocks(area, true);
        }

        /// <summary>A tile is dangerous for the alarm (temperature_expose).</summary>
        bool FireDanger(int i)
        {
            if (Atmos.IsBlocked(i) || Atmos.IsSpace(i)) return false;
            return Atmos.Fire[i] > 0f || (Atmos.Moles(i) > 0.5f && (Atmos.Temp[i] > FireAlarmHot || Atmos.Temp[i] < FireAlarmCold));
        }

        // Detection and automatic reset use the same local sample within the alarm's area.
        bool AlarmSensesDanger(Machine alarm)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = alarm.X + dx, y = alarm.Y + dy;
                    if (!Map.InBounds(x, y)) continue;
                    int i = Map.Index(x, y);
                    if (Map.File.area[i] == alarm.Area && FireDanger(i)) return true;
                }
            return false;
        }

        /// <summary>A bot fixing the atmosphere resets the alarm once the area is safe again.</summary>
        void FireResetIfSafe(int area)
        {
            if (area < 0 || AreaFire == null || area >= AreaFire.Length || !AreaFire[area]) return;
            foreach (Machine m in machinesByClass("fire_alarm"))
                if (m.Area == area && AlarmSensesDanger(m)) return;
            FireReset(area);
        }

        void ModifyFirelocks(int area, bool opening)
        {
            foreach (DoorState d in FirelocksOf(area))
            {
                if (d.Welded) continue;
                if (opening)
                {
                    bool blocked = false;
                    foreach (int other in firelockAreas[d])
                        if (AreaFire[other]) { blocked = true; break; }
                    if (!blocked) d.Open = true;
                }
                else if (d.PriedFor <= 0f) d.Open = false;
            }
        }

        void TickFireAlarmCooldowns(float dt)
        {
            foreach (Machine m in machinesByClass("fire_alarm")) if (m.Timer > 0f) m.Timer -= dt;
        }

        bool DetectFireAlarms()
        {
            if (AreaFire == null) return false;
            bool triggered = false;
            // Sample the exposed turf before this atmos cycle can disperse its hot or cold air.
            foreach (Machine m in machinesByClass("fire_alarm"))
            {
                if (m.Broken || !Powered(m) || m.Timer > 0f || AreaFire[m.Area]) continue;
                if (AlarmSensesDanger(m) && FireAlarmTrigger(m, null)) triggered = true;
            }
            return triggered;
        }

        void TickFirelocks(float dt)
        {
            if (AreaFire == null) return;
            fireTick -= dt;
            if (fireTick > 0f) return;
            fireTick = 0.5f;
            // area/process: the firelocks of an area on alert are shut again every 10 s
            fireReclose -= 0.5f;
            if (fireReclose <= 0f)
            {
                fireReclose = 10f;
                for (int a = 0; a < AreaFire.Length; a++) if (AreaFire[a]) ModifyFirelocks(a, false);
            }
            // consider_firelocks: air rushing across an open firelock shuts it (decompression). BM compares the turfs on
            // either side of the door, not the door's own tile (that one has no air of its own yet at round start).
            foreach (DoorState d in Map.Doors)
            {
                if (!d.Firelock || !d.Open || d.Welded || Elapsed < d.EmergencyUntil) continue;
                float lo = float.MaxValue, hi = 0f;
                foreach (Int2 v in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int x = d.Info.x + v.x, y = d.Info.y + v.y;
                    if (!Map.InBounds(x, y)) continue;
                    int j = Map.Index(x, y);
                    if (Atmos.IsBlocked(j)) continue;
                    float q = Atmos.IsSpace(j) ? 0f : Atmos.Pressure(j);
                    lo = Mathf.Min(lo, q);
                    hi = Mathf.Max(hi, q);
                }
                if (hi - lo > 30f && lo < 50f) { d.Open = false; Sfx("airlock_close", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f)); }
            }
        }

        /// <summary>A pressure difference across a closed firelock (is_holding_pressure).</summary>
        public bool FirelockHoldingPressure(DoorState d)
        {
            float lo = float.MaxValue, hi = 0f;
            foreach (Int2 v in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
            {
                int x = d.Info.x + v.x, y = d.Info.y + v.y;
                if (!Map.InBounds(x, y)) continue;
                int j = Map.Index(x, y);
                if (Atmos.IsBlocked(j)) continue;
                float q = Atmos.IsSpace(j) ? 0f : Atmos.Pressure(j);
                lo = Mathf.Min(lo, q);
                hi = Mathf.Max(hi, q);
            }
            return hi - lo > 20f;
        }

        /// <summary>try_to_crowbar: a closed firelock opens (and stays open 6 s against decompression), an open one shuts.</summary>
        public string PryFirelock(CrewMember c, DoorState d)
        {
            if (d.Welded) return "Пожарная дверь заварена.";
            Vector2 at = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f);
            Sfx("crowbar", at);
            if (!d.Open)
            {
                bool pressure = FirelockHoldingPressure(d);
                d.Open = true;
                d.EmergencyUntil = Elapsed + 6f;
                return pressure ? "В лицо бьёт поток воздуха — за дверью перепад давления! Вы всё же открываете пожарную дверь." : "Вы открываете пожарную дверь ломом.";
            }
            d.Open = false;
            return "Вы закрываете пожарную дверь.";
        }

        public string UseFireAlarm(CrewMember c, Machine m)
        {
            if (m.Broken) return "Пожарная тревога не отвечает.";
            if (!Powered(m)) return "Пожарная тревога обесточена.";
            if (AreaFire[m.Area]) { FireReset(m.Area); Sfx("button", m.Center); return "Вы сбрасываете пожарную тревогу: пожарные двери зоны открываются."; }
            if (!FireAlarmTrigger(m, c)) return "Сигнализация ещё звенит — подождите пару секунд.";
            return "Вы дёргаете пожарную тревогу: пожарные двери зоны закрываются.";
        }
    }
}
