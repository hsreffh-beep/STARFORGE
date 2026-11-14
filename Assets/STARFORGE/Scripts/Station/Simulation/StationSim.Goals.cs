using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Station goals of BM (modules/station_goals: station_goal.dm, shield.dm; game_mode generate_station_goals). At
    /// round start Nanotrasen sends a priority directive; here it is the Station Shield (not on a planetary map): order
    /// Point-Defence Satellites from cargo (three to a crate, 8000 cr), carry them out and switch them on in open
    /// space (they only activate in space and then hold their place). An active satellite shoots down one meteor a
    /// tick within kill_range 20 when the line to it runs through space only, and counts its kills. The goal is done
    /// when the active satellites together see 5000 tiles of space (coverage_goal; view(kill_range) of each).
    /// </summary>
    public partial class StationSim
    {
        public const int ShieldCoverageGoal = 5000, SatelliteKillRange = 20;
        public string StationGoal = "";             // the goal's name ("" before the report)
        public bool StationGoalDone;
        float goalReportAt = 30f, coverageTimer;
        public int ShieldCoverage;
        readonly Dictionary<Machine, int> satelliteKills = new Dictionary<Machine, int>();
        int satelliteIds;
        readonly Dictionary<Machine, int> satelliteId = new Dictionary<Machine, int>();

        public static string ShieldGoalReport =
            "Сооружение щитов станции.\nСтанция находится в зоне, полной космического мусора. У нас есть прототип системы защиты, " +
            "которую вы должны развернуть, чтобы уменьшить количество несчастных случаев, связанных со столкновениями.\n" +
            "Спутники и системы управления доступны к заказу в карго. Цель — " + ShieldCoverageGoal + " клеток космоса под защитой.";

        public int SatelliteNumber(Machine m)
        {
            int n;
            if (!satelliteId.TryGetValue(m, out n)) satelliteId[m] = n = ++satelliteIds;
            return n;
        }

        bool InSpace(Int2 c) { return Map.InBounds(c.x, c.y) && Map.File.turfKind[Map.Index(c.x, c.y)] == StationFile.TurfSpace; }

        /// <summary>satellite/toggle: on only in space; on, it holds still (anchored); off, it can be moved again.</summary>
        public string ToggleSatellite(CrewMember c, Machine m)
        {
            if (!m.Opened && !InSpace(m.Cell)) return "Спутник включается только в открытом космосе.";
            m.Opened = !m.Opened;   // Opened: active
            Sfx("button", m.Center);
            SatelliteNumber(m);
            return m.Opened ? "Вы включаете " + m.Name + " #" + SatelliteNumber(m) + "." : "Вы выключаете " + m.Name + " #" + SatelliteNumber(m) + ".";
        }

        public int SatelliteKills(Machine m) { int k; return satelliteKills.TryGetValue(m, out k) ? k : 0; }

        /// <summary>sat_control/toggle(id): the satellite network console switches a satellite by its number.</summary>
        public string SatControlToggle(CrewMember c, Machine console, Machine sat)
        {
            if (!AreaPowered(console.Area)) return console.Name + " без питания.";
            return ToggleSatellite(c, sat);
        }

        void TickGoals(float dt)
        {
            if (StationGoal.Length == 0 && Elapsed >= goalReportAt)
            {
                StationGoal = "Щит станции";   // generate_station_goals: the shield (the other BM goals are not here yet)
                Announce("Приоритетная директива Нанотрейзен получена. Детали о проекте «" + StationGoal + "» прилагаются. " + ShieldGoalReport);
            }
            List<Machine> sats = machinesByClass("satellite");
            if (sats.Count == 0) return;
            // meteor_shield/process: one meteor a tick within range, through space only
            foreach (Machine s in sats)
            {
                if (!s.Opened) continue;
                foreach (Meteor mt in Meteors)
                {
                    if (mt.Gone || (mt.Pos - s.Center).magnitude > SatelliteKillRange || !SpaceLine(s.Cell, new Int2(Mathf.FloorToInt(mt.Pos.x), Mathf.FloorToInt(mt.Pos.y)))) continue;
                    Effect("beam", s.Center, mt.Pos, new Color(0.4f, 0.9f, 1f), 0.5f);
                    mt.Gone = true;
                    int k; satelliteKills.TryGetValue(s, out k); satelliteKills[s] = k + 1;
                    break;
                }
            }
            coverageTimer -= dt;
            if (coverageTimer > 0f) return;
            coverageTimer = 5f;
            ShieldCoverage = Coverage(sats);
            if (StationGoal.Length > 0 && !StationGoalDone && ShieldCoverage >= ShieldCoverageGoal)
            {
                StationGoalDone = true;
                Announce("Директива «" + StationGoal + "» выполнена: под защитой спутников " + ShieldCoverage + " клеток космоса.");
            }
        }

        /// <summary>get_coverage: the space tiles in view(kill_range) of the active satellites, each counted once.</summary>
        public int Coverage(List<Machine> sats)
        {
            HashSet<int> seen = new HashSet<int>();
            foreach (Machine s in sats)
            {
                if (!s.Opened) continue;
                for (int dy = -SatelliteKillRange; dy <= SatelliteKillRange; dy++)
                    for (int dx = -SatelliteKillRange; dx <= SatelliteKillRange; dx++)
                    {
                        int x = s.X + dx, y = s.Y + dy;
                        if (!Map.InBounds(x, y)) continue;
                        int i = Map.Index(x, y);
                        if (Map.File.turfKind[i] == StationFile.TurfSpace) seen.Add(i);
                    }
            }
            return seen.Count;
        }

        /// <summary>space_los: every turf on the line is space.</summary>
        bool SpaceLine(Int2 a, Int2 b)
        {
            int n = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
            for (int i = 0; i <= n; i++)
            {
                float t = n == 0 ? 0f : (float)i / n;
                Int2 c = new Int2(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, t)), Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, t)));
                if (Map.InBounds(c.x, c.y) && Map.File.turfKind[Map.Index(c.x, c.y)] != StationFile.TurfSpace) return false;
            }
            return true;
        }
    }
}
