using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Mounted igniters and mass drivers of BM (game/machinery/igniter.dm, mass_driver.dm, assembly/doorcontrol.dm). An
    /// ignition button sparks every mounted igniter with its id: powered, not disabled (screwdriver) and not within
    /// 5 s of its last spark, it exposes its tile to 1000 K (hotspot_expose: the toxins burn chamber lights). The button
    /// rests 3 s. A mass driver button opens the blast doors of its id, a second later every mass driver with that id
    /// throws what lies loose on it (up to 20 things) towards the map's edge in its direction (drive_range 50: until
    /// something solid stops it; a person flies off and falls), and 6 s later the doors shut again; it rests 1 s after.
    /// </summary>
    public partial class StationSim
    {
        public const float SparkerCooldown = 5f, IgnitionButtonRest = 3f;
        readonly Dictionary<Machine, float> lastSpark = new Dictionary<Machine, float>();
        readonly HashSet<Machine> sparkerDisabled = new HashSet<Machine>();
        readonly Dictionary<Machine, float> buttonRest = new Dictionary<Machine, float>();
        class DriverRun { public string Id; public float DriveAt, CloseAt; public bool Driven; }
        readonly List<DriverRun> driverRuns = new List<DriverRun>();

        bool ButtonResting(Machine b) { float t; return buttonRest.TryGetValue(b, out t) && t > Elapsed; }

        /// <summary>sparker/ignite.</summary>
        public bool Spark(Machine s)
        {
            if (!Powered(s) || sparkerDisabled.Contains(s)) return false;
            float last;
            if (lastSpark.TryGetValue(s, out last) && Elapsed < last + SparkerCooldown) return false;
            lastSpark[s] = Elapsed;
            Effect("sparks", s.Center, s.Center, new Color(1f, 0.9f, 0.4f), 0.4f);
            Sfx("sparks", s.Center);
            Atmos.HotspotExpose(Map.Index(s.X, s.Y), 1000f, 100f);
            return true;
        }

        public string ToggleSparker(Machine s)
        {
            if (!sparkerDisabled.Remove(s)) { sparkerDisabled.Add(s); return "Вы отключаете " + s.Name + "."; }
            return "Вы подключаете " + s.Name + " обратно.";
        }

        /// <summary>assembly/control/igniter: every igniter with the button's id.</summary>
        public string PressIgnitionButton(CrewMember c, Machine b)
        {
            if (c != null && !AccessAllows(c.Access, b.Info.access, b.Info.oneAccess)) return "Доступ запрещён.";
            if (ButtonResting(b)) return null;
            buttonRest[b] = Elapsed + IgnitionButtonRest;
            Sfx("button", b.Center);
            int n = 0;
            foreach (Machine s in machinesByClass("sparker")) if (s.Info.id == b.Info.id && Spark(s)) n++;
            return n > 0 ? "Воспламенители дают искру (" + n + ")." : "Искры нет.";
        }

        /// <summary>assembly/control/massdriver: doors open, drive a second later, doors shut 6 s after.</summary>
        public string PressMassDriverButton(CrewMember c, Machine b)
        {
            if (c != null && !AccessAllows(c.Access, b.Info.access, b.Info.oneAccess)) return "Доступ запрещён.";
            if (ButtonResting(b) || driverRuns.Exists(r => r.Id == b.Info.id)) return null;
            Sfx("button", b.Center);
            foreach (DoorState d in DoorsWithId(b.Info.id)) if (d.Info.kind == "shutter") d.Open = true;
            driverRuns.Add(new DriverRun { Id = b.Info.id, DriveAt = Elapsed + 1f, CloseAt = Elapsed + 7f });
            buttonRest[b] = Elapsed + 8f;
            return "Створки открываются…";
        }

        void TickMassDrivers()
        {
            for (int i = driverRuns.Count - 1; i >= 0; i--)
            {
                DriverRun r = driverRuns[i];
                if (!r.Driven && Elapsed >= r.DriveAt)
                {
                    r.Driven = true;
                    foreach (Machine m in machinesByClass("massdriver")) if (m.Info.id == r.Id) Drive(m);
                }
                if (Elapsed >= r.CloseAt)
                {
                    foreach (DoorState d in DoorsWithId(r.Id)) if (d.Info.kind == "shutter") d.Open = false;
                    driverRuns.RemoveAt(i);
                }
            }
        }

        /// <summary>mass_driver/drive: the loose things on it are thrown to the edge in its direction.</summary>
        public int Drive(Machine m)
        {
            if (m.Broken || !Powered(m)) return 0;
            int dirBits = m.Info != null && m.Info.dir > 0 ? m.Info.dir : 2;
            Int2 dv = DirVec(dirBits);
            Vector2 dir = new Vector2(dv.x, dv.y);
            int thrown = 0;
            List<ItemEntity> here = ItemsAt(m.Cell);
            if (here != null)
                foreach (ItemEntity e in new List<ItemEntity>(here))
                {
                    if (e.Def.anchored) continue;
                    if (++thrown > 20) { Notice(m.Name + " скрежещет: не тянет такой груз."); break; }
                    RemoveFromCell(e);
                    e.Pos = FlightEnd(m.Center, dir, 50f);
                    AddToCell(e);
                    if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
                }
            foreach (CrewMember c in Crew)
            {
                if (c.Cell != m.Cell || c.InMachine != null || thrown >= 20) continue;
                thrown++;
                c.Position = FlightEnd(m.Center, dir, 50f);
                c.Velocity = dir * 6f;
                c.Knockdown = Mathf.Max(c.Knockdown, 3f);
                c.Brute += 5f;
                Notice(c.FirstName + " вылетает из массового метателя!", c);
            }
            Sfx("hiss", m.Center);
            return thrown;
        }

        Vector2 FlightEnd(Vector2 from, Vector2 dir, float range)
        {
            Vector2 p = from;
            for (float t = 1f; t <= range; t += 1f)
            {
                Vector2 q = from + dir * t;
                int x = Mathf.FloorToInt(q.x), y = Mathf.FloorToInt(q.y);
                if (!Map.InBounds(x, y)) break;
                DoorState door = Map.DoorAt(x, y);
                if (door != null ? !door.Open : Atmos.IsBlocked(Map.Index(x, y))) break;   // space is open: things fly on through it
                p = q;
            }
            return p;
        }

        bool IsClosedDoorAt(int x, int y)
        {
            DoorState d = Map.DoorAt(x, y);
            return d != null && !d.Open;
        }
    }
}
