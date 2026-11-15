using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Air alarms by BM code/modules/atmospherics/machinery/airalarm.dm. Every 2 s an alarm reads its tile: pressure,
    /// temperature and each gas's partial pressure against its TLV (min2 / min1 / max1 / max2) give a danger level 0–2;
    /// any alarm above 0 puts the area on atmospheric alert (sent to the atmos consoles, here the engineering channel and
    /// an atmos task). The alarm drives the area's vents and scrubbers in BM's modes: Filtering, Contaminated, Draught,
    /// Refill, Cycle, Siphon, Panic Siphon, Off. Changing the mode needs atmospherics access (engine alarms: engine too).
    /// </summary>
    public partial class StationSim
    {
        public const int AlarmScrubbing = 1, AlarmVenting = 2, AlarmPanic = 3, AlarmReplacement = 4, AlarmOff = 5, AlarmSiphon = 7, AlarmContaminated = 8, AlarmRefill = 9;
        public const float OneAtm = 101.325f;
        public bool[] AreaAtmosAlarm;

        /// <summary>A threshold set (BM /datum/tlv): -1 is "no check".</summary>
        public struct Tlv { public float Min2, Min1, Max1, Max2; public Tlv(float a, float b, float c, float d) { Min2 = a; Min1 = b; Max1 = c; Max2 = d; } }

        public static int TlvDanger(Tlv t, float v)
        {
            if (t.Max2 != -1f && v >= t.Max2) return 2;
            if (t.Min2 != -1f && v <= t.Min2) return 2;
            if (t.Max1 != -1f && v >= t.Max1) return 1;
            if (t.Min1 != -1f && v <= t.Min1) return 1;
            return 0;
        }

        static readonly Tlv TlvPressure = new Tlv(OneAtm * 0.8f, OneAtm * 0.9f, OneAtm * 1.1f, OneAtm * 1.2f);
        static readonly Tlv TlvTemp = new Tlv(273.15f, 283.15f, 313.15f, 339.15f);
        static readonly Tlv TlvColdRoomTemp = new Tlv(200f, 210f, 273.15f, 283.15f);
        static readonly Tlv TlvO2 = new Tlv(16f, 19f, 40f, 50f);
        static readonly Tlv TlvColdRoomO2 = new Tlv(16f, 19f, 135f, 140f);
        static readonly Tlv TlvN2 = new Tlv(-1f, -1f, 1000f, 1000f);
        static readonly Tlv TlvCO2 = new Tlv(-1f, -1f, 5f, 10f);
        static readonly Tlv TlvDangerous = new Tlv(-1f, -1f, 0.2f, 0.5f);   // plasma, N2O, water vapour, tritium

        public static readonly string[] AlarmModeNames = { "", "Фильтрация", "Сквозняк", "Паника", "Цикл", "Выключено", "", "Откачка", "Загрязнение", "Подкачка" };

        public static bool NoChecks(Machine m) { return m.Type != null && m.Type.Contains("/server"); }
        static bool ColdRoom(Machine m) { return m.Type != null && m.Type.Contains("kitchen_cold_room"); }

        void InitAirAlarms()
        {
            AreaAtmosAlarm = new bool[Map.File.areas.Length];
            foreach (Machine m in machinesByClass("air_alarm")) { m.AlarmMode = AlarmScrubbing; m.Danger = 0; }
        }

        /// <summary>The tile an alarm samples: its own, or for one mapped onto the wall it hangs on, the open tile of its
        /// room beside it (BM wall mounts read the room in front of them, never the wall).</summary>
        public int AlarmTile(Machine m)
        {
            int i = Map.Index(m.X, m.Y);
            if (!Atmos.IsBlocked(i)) return i;
            foreach (Int2 d in new[] { new Int2(0, -1), new Int2(0, 1), new Int2(1, 0), new Int2(-1, 0) })
            {
                int x = m.X + d.x, y = m.Y + d.y;
                if (!Map.InBounds(x, y)) continue;
                int j = Map.Index(x, y);
                if (!Atmos.IsBlocked(j) && !Atmos.IsSpace(j) && Map.File.area[j] == m.Area) return j;
            }
            return i;
        }

        /// <summary>The readings of an alarm's tile with their danger levels (pressure, temperature, then gases).</summary>
        public int AlarmDanger(Machine m, out float pressure, out float temp, float[] partial, int[] gasDanger, out int pDanger, out int tDanger)
        {
            int i = AlarmTile(m);
            pressure = Atmos.IsSpace(i) ? 0f : Atmos.Pressure(i);
            temp = Atmos.Temp[i];
            bool none = NoChecks(m);
            pDanger = none ? 0 : TlvDanger(TlvPressure, pressure);
            tDanger = none ? 0 : TlvDanger(ColdRoom(m) ? TlvColdRoomTemp : TlvTemp, temp);
            // partial pressure = moles × R × T / V (BM environment.get_moles(gas) * partial_pressure)
            float pp = AtmosGrid.R * temp / AtmosGrid.TileVolume;
            float[] moles = { Atmos.O2[i], Atmos.N2[i], Atmos.CO2[i], Atmos.Plasma[i], Atmos.N2O[i], Atmos.H2O[i], Atmos.Trit[i] };
            Tlv[] tlv = { ColdRoom(m) ? TlvColdRoomO2 : TlvO2, TlvN2, TlvCO2, TlvDangerous, TlvDangerous, TlvDangerous, TlvDangerous };
            int g = 0;
            for (int k = 0; k < 7; k++)
            {
                partial[k] = moles[k] * pp;
                // BM only checks the gases present in the mixture
                gasDanger[k] = none || moles[k] <= 0f ? 0 : TlvDanger(tlv[k], partial[k]);
                g = Mathf.Max(g, gasDanger[k]);
            }
            return Mathf.Max(pDanger, Mathf.Max(tDanger, g));
        }

        float[] alarmTaskAt;
        readonly float[] alarmPartial = new float[7];
        readonly int[] alarmGasDanger = new int[7];

        /// <summary>process() of every alarm (every 2 s) and apply_danger_level for the areas.</summary>
        void AirAlarmsCycle()
        {
            if (AreaAtmosAlarm == null) return;
            bool[] now = new bool[AreaAtmosAlarm.Length];
            Dictionary<int, Machine> worst = new Dictionary<int, Machine>();
            foreach (Machine m in machinesByClass("air_alarm"))
            {
                if (m.Broken || !EnvPowered(m.Area)) { m.Danger = 0; continue; }
                float p, t; int pd, td;
                m.Danger = AlarmDanger(m, out p, out t, alarmPartial, alarmGasDanger, out pd, out td);
                if (m.Danger > 0 && m.Area >= 0 && m.Area < now.Length) { now[m.Area] = true; if (!worst.ContainsKey(m.Area) || worst[m.Area].Danger < m.Danger) worst[m.Area] = m; }
                // the breach that made an atmos tech cut the vents is sealed: back to filtering
                if (m.AlarmCutForBreach && !AreaHasBreach(m.Area)) { m.AlarmCutForBreach = false; SetAlarmMode(m, AlarmScrubbing); }
                // Cycle: once the room is siphoned below 5 % of an atmosphere, back to filtering (and the refill)
                if (m.AlarmMode == AlarmReplacement && p < OneAtm * 0.05f) SetAlarmMode(m, AlarmScrubbing);
            }
            if (alarmTaskAt == null || alarmTaskAt.Length != now.Length) alarmTaskAt = new float[now.Length];
            for (int a = 0; a < now.Length; a++)
            {
                bool changed = now[a] != AreaAtmosAlarm[a];
                AreaAtmosAlarm[a] = now[a];
                if (!now[a]) continue;
                // the atmos consoles keep showing the alert: while it lasts, the job is put up again every 30 s
                if (!changed && Elapsed < alarmTaskAt[a]) continue;
                alarmTaskAt[a] = Elapsed + 30f;
                Machine m = worst[a];
                if (m == null || !OnStation(m.X, m.Y)) continue;   // a ruin, CentCom or the outpost: not the station's engineers' job
                StationArea ar = Map.File.areas[a];
                int i = AlarmTile(m);
                string what = Atmos.Fire[i] > 0f ? "пожар" : AlarmProblem(m);
                if (changed)
                {
                    Color col;
                    string ch = RadioSystem.ChannelOf("engineering", out col);
                    Radio.Post(new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = "Атмосферная сигнализация", Text = "Атмосферная тревога: " + ar.name + " — " + what + ".", System = true });
                }
                CreateTask(what == "пожар" ? TaskKind.Extinguish : TaskKind.FixAtmos, "atmos", m.Cell, null, what + " в " + ar.name, m.Danger >= 2 ? 3 : 2);
            }
        }

        /// <summary>What the worst reading of an alarm is, in words.</summary>
        public string AlarmProblem(Machine m)
        {
            float p, t; int pd, td;
            AlarmDanger(m, out p, out t, alarmPartial, alarmGasDanger, out pd, out td);
            if (pd > 0) return (p < OneAtm ? "падение давления (" : "избыток давления (") + p.ToString("0") + " кПа)";
            if (td > 0) return (t < 293f ? "холод (" : "жара (") + (t - 273.15f).ToString("0") + " °C)";
            string[] names = { "кислород", "азот", "углекислый газ", "плазма", "закись азота", "водяной пар", "тритий" };
            for (int k = 0; k < 7; k++) if (alarmGasDanger[k] > 0) return names[k] + " " + alarmPartial[k].ToString("0.0") + " кПа";
            return "отклонение";
        }

        public bool CanUseAlarm(CrewMember c, Machine m)
        {
            if (c == null || GodMode) return true;
            if (m.Type != null && (m.Type.Contains("/all_access") || m.Type.Contains("/unlocked"))) return true;
            bool engine = m.Type != null && m.Type.Contains("/engine");
            return c.Access.Has(24) || (engine && c.Access.Has(10));   // ACCESS_ATMOSPHERICS, ACCESS_ENGINE
        }

        /// <summary>apply_mode(): what the area's vents and scrubbers do in this mode.</summary>
        public void SetAlarmMode(Machine alarm, int mode)
        {
            alarm.AlarmMode = mode;
            foreach (Machine m in Machines)
            {
                if (m.Area != alarm.Area) continue;
                if (m.Cls == "scrubber")
                {
                    switch (mode)
                    {
                        case AlarmScrubbing: case AlarmRefill: m.On = true; m.ScrubSiphon = false; m.Widenet = false; m.ScrubAll = false; break;
                        case AlarmContaminated: m.On = true; m.ScrubSiphon = false; m.Widenet = true; m.ScrubAll = true; break;
                        case AlarmVenting: case AlarmSiphon: m.On = true; m.ScrubSiphon = true; m.Widenet = false; break;
                        case AlarmPanic: case AlarmReplacement: m.On = true; m.ScrubSiphon = true; m.Widenet = true; break;
                        case AlarmOff: m.On = false; break;
                    }
                }
                else if (m.Cls == "vent" && !IsSiphon(m))
                {
                    switch (mode)
                    {
                        case AlarmScrubbing: case AlarmContaminated: m.On = true; m.VentSiphon = false; m.VentChecks = true; m.Target = OneAtm; break;
                        case AlarmVenting: m.On = true; m.VentSiphon = true; m.VentChecks = true; m.Target = OneAtm / 1.4f; break;   // the last signal wins
                        case AlarmRefill: m.On = true; m.VentSiphon = false; m.VentChecks = true; m.Target = OneAtm * 3f; break;
                        case AlarmPanic: case AlarmReplacement: case AlarmSiphon: m.On = true; m.VentSiphon = true; m.VentChecks = false; break;
                        case AlarmOff: m.On = false; break;
                    }
                }
            }
        }

        public bool AreaHasBreach(int area)
        {
            foreach (int i in Breaches) if (Map.File.area[i] == area) return true;
            return false;
        }

        /// <summary>What an atmos tech does at a decompressed area's alarm: the vents off, so the distribution loop is not
        /// pumped out into space through the hole (players set the alarm to Off until the breach is sealed).</summary>
        public void CutVentsForBreach(int area)
        {
            if (!AreaHasBreach(area)) return;
            foreach (Machine m in machinesByClass("air_alarm"))
                if (m.Area == area && !NoChecks(m) && m.AlarmMode != AlarmOff) { SetAlarmMode(m, AlarmOff); m.AlarmCutForBreach = true; }
        }

        public string UseAirAlarmMode(CrewMember c, Machine m, int mode)
        {
            if (!CanUseAlarm(c, m)) return "Доступ запрещён: нужна карта атмосферного техника.";
            SetAlarmMode(m, mode);
            Sfx("button", m.Center);
            return "Режим датчика: " + AlarmModeNames[mode] + ".";
        }
    }
}
