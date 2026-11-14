using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A teleporter: console, power station and hub on adjacent tiles (BM machinery/teleporter.dm).</summary>
    public class TeleporterRig
    {
        public Machine Console, Station, Hub;
        public ItemEntity Target;          // the tracking beacon locked on
        public bool Engaged, Calibrated;
        public float Calibrating;          // seconds left of the calibration
        public int Accuracy = 1;           // the hub's matter bin rating (a basic bin: 1)
    }

    /// <summary>
    /// The bluespace teleporter of BM (machinery/teleporter.dm, computer/teleporter.dm). The console locks on a tracking
    /// beacon (/obj/item/beacon, wherever it is, held or lying), the station engages the hub (needs a target), and whoever
    /// walks into the ready hub comes out on the beacon's tile. An uncalibrated hub misfires on people 30 − 10 × accuracy
    /// percent of the time (BM turns them into a fly person and irradiates them: here the radiation burns as toxin damage,
    /// STARFORGE has no fly people); calibrating takes 5 s × (3 − accuracy) and lasts one jump. Changing the target
    /// disengages the station and drops the calibration.
    /// </summary>
    public partial class StationSim
    {
        List<TeleporterRig> teleporters;

        public List<TeleporterRig> Teleporters
        {
            get
            {
                if (teleporters != null) return teleporters;
                teleporters = new List<TeleporterRig>();
                foreach (Machine st in machinesByClass("teleporter"))
                {
                    if (st.Type == null || !st.Type.StartsWith("/obj/machinery/teleport/station")) continue;
                    TeleporterRig r = new TeleporterRig { Station = st };
                    foreach (Machine m in Machines)
                    {
                        if (Mathf.Abs(m.X - st.X) + Mathf.Abs(m.Y - st.Y) != 1) continue;
                        if (m.Type != null && m.Type.StartsWith("/obj/machinery/teleport/hub") && r.Hub == null) r.Hub = m;
                        if (m.Cls == "tele_console" && r.Console == null) r.Console = m;
                    }
                    if (r.Hub != null) teleporters.Add(r);
                }
                return teleporters;
            }
        }

        public TeleporterRig TeleporterOf(Machine m)
        {
            foreach (TeleporterRig r in Teleporters) if (r.Console == m || r.Station == m || r.Hub == m) return r;
            return null;
        }

        /// <summary>GLOB.teleportbeacons: every tracking beacon on the station.</summary>
        public List<ItemEntity> TeleportBeacons()
        {
            List<ItemEntity> list = new List<ItemEntity>();
            foreach (ItemEntity e in Items) if (e.Def != null && e.Def.type != null && e.Def.type.StartsWith("/obj/item/beacon")) list.Add(e);
            return list;
        }

        public string BeaconPlace(ItemEntity e)
        {
            Vector2 p = ItemWorldPos(e);
            StationArea a = Map.AreaAt(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
            return a != null ? a.name : "неизвестно";
        }

        public bool HubReady(TeleporterRig r)
        {
            return r != null && r.Engaged && r.Target != null && Powered(r.Hub) && Powered(r.Station) && r.Console != null;
        }

        /// <summary>"settarget": lock on a beacon; the station disengages, the calibration is lost.</summary>
        public string TeleporterSetTarget(TeleporterRig r, ItemEntity beacon)
        {
            if (r == null || r.Console == null) return "Ошибка: хаб не найден.";
            if (r.Calibrating > 0f) return "Идёт калибровка. Ждите.";
            r.Engaged = false; r.Calibrated = false;
            r.Target = beacon;
            return null;
        }

        /// <summary>"calibrate": 5 s × (3 − accuracy).</summary>
        public string TeleporterCalibrate(TeleporterRig r)
        {
            if (r == null || r.Console == null) return "Ошибка: хаб не найден.";
            if (r.Calibrating > 0f) return "Идёт калибровка. Ждите.";
            if (r.Target == null) return "Ошибка: нет цели для калибровки.";
            if (r.Calibrated || r.Accuracy >= 3) return "Хаб уже откалиброван!";
            r.Calibrating = 5f * (3 - r.Accuracy);
            return "Калибровка хаба по цели…";
        }

        /// <summary>teleport/station toggle(): engage the hub (needs a target and power).</summary>
        public string TeleporterToggle(TeleporterRig r)
        {
            if (r == null || r.Console == null || !Powered(r.Station)) return null;
            if (r.Target == null) { r.Engaged = false; return "Цель не задана."; }
            if (!Powered(r.Hub)) return "Хаб телепорта не отвечает.";
            r.Engaged = !r.Engaged;
            Sfx("button", r.Station.Center);
            return r.Engaged ? "Телепорт включён!" : "Телепорт выключен.";
        }

        /// <summary>hub/teleport(): the jump, and the misfire of an uncalibrated hub.</summary>
        public bool TeleportThroughHub(TeleporterRig r, CrewMember c)
        {
            if (!HubReady(r) || c.Dead) return false;
            if (!Items.Contains(r.Target)) { r.Target = null; r.Engaged = false; Notice("Не удаётся подтвердить координаты. Перезадайте цель."); return false; }
            Vector2 to = ItemWorldPos(r.Target);
            to = new Vector2(Mathf.Floor(to.x) + 0.5f, Mathf.Floor(to.y) + 0.5f);
            Teleport(c, to);
            Sfx("phasein", to);
            if (!r.Calibrated && !c.IsSilicon && rng.Next(100) < 30 - r.Accuracy * 10)
            {
                int rads = rng.Next(120 - r.Accuracy * 40, 181 - r.Accuracy * 60);
                c.Tox += rads / 10f;
                if (c.IsPlayer) Notice("В ушах жужжит… телепорт сработал с ошибкой.");
            }
            r.Calibrated = false;
            return true;
        }

        void TickTeleporters(float dt)
        {
            if (teleporters == null && machinesByClass("teleporter").Count == 0) return;
            foreach (TeleporterRig r in Teleporters)
            {
                if (r.Calibrating > 0f)
                {
                    r.Calibrating -= dt;
                    if (r.Calibrating <= 0f) { r.Calibrating = 0f; r.Calibrated = true; }
                }
                if (!HubReady(r)) continue;
                // Bumped: someone walks into the hub
                Vector2 hc = r.Hub.Center;
                foreach (CrewMember c in Crew)
                {
                    if (c.Dead || c.InTransit) continue;
                    Vector2 d = hc - c.Position;
                    if (d.magnitude < 0.98f && Vector2.Dot(c.Velocity, d) > 0.05f) { TeleportThroughHub(r, c); break; }
                }
            }
        }
    }
}
