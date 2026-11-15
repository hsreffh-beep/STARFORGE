using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Portable turrets and the turret control panel of BM (game/machinery/porta_turret/portable_turret.dm). A turret
    /// scans 7 tiles it can see; the AI turrets (faction silicon) take intruders without access to their area's control
    /// panel (BM: everyone not a silicon — the station AI here keeps them off its crew at work), the wanted and antagonists;
    /// a station turret takes those its records want (SHOOT_CRIMINALS: Wanted) and, shooting the anomalous, live animals.
    /// On stun it leaves the cuffed, the downed and the critical alone; on lethal only the dead. It pops up, turns and
    /// fires every 2.5 s (shot_delay 25): stun bolts on stun, lasers on lethal; with nothing to shoot it pops back down.
    /// The control panel (turretid, AI upload access to unlock) runs every turret in its area: on/off and stun/lethal.
    /// </summary>
    public partial class StationSim
    {
        public const float TurretRange = 7f, TurretShotDelay = 2.5f;
        class TurretState { public bool On = true, Lethal, Raised; public float LastFired = -10f; }
        readonly Dictionary<Machine, TurretState> turrets = new Dictionary<Machine, TurretState>();
        readonly HashSet<Machine> turretPanelUnlocked = new HashSet<Machine>();
        float turretScan;

        TurretState Turret(Machine m) { TurretState s; if (!turrets.TryGetValue(m, out s)) turrets[m] = s = new TurretState(); return s; }
        public bool TurretOn(Machine m) { return Turret(m).On; }
        public bool TurretLethal(Machine m) { return Turret(m).Lethal; }
        public bool TurretRaised(Machine m) { return Turret(m).Raised; }
        static bool IsAiTurret(Machine m) { return m.Type != null && m.Type.StartsWith("/obj/machinery/porta_turret/ai"); }

        /// <summary>scan_for_targets + assess_perp.</summary>
        bool TurretWants(Machine m, TurretState s, CrewMember c)
        {
            if (c.Dead || c.InMachine != null) return false;
            if (c.IsSilicon) return false;   // in the silicon faction for AI turrets; not shot unless told to (shoot_cyborgs)
            if (!s.Lethal && (c.Cuffed || c.Critical || c.Lying)) return false;
            if (m.Type != null && m.Type.Contains("/syndicate")) return true;
            if (RecordOf(c).Status == WantedStatus.Wanted || c.Antag != null) return true;
            // AI turrets shoot everyone not a silicon (assess_perp 10); here the station AI keeps them off its crew at work:
            // only someone with no access to the area's turret control (an intruder) is a target
            if (!IsAiTurret(m) || !c.IsPlayer) return false;
            foreach (Machine panel in machinesByClass("turret_control"))
                if (panel.Area == m.Area && AccessAllows(c.Access, panel.Info.access, panel.Info.oneAccess)) return false;
            return true;
        }

        void TickTurrets(float dt)
        {
            turretScan -= dt;
            if (turretScan > 0f) return;
            turretScan = 0.5f;
            foreach (Machine m in machinesByClass("turret"))
            {
                TurretState s = Turret(m);
                if (!s.On || m.Broken || !Powered(m)) { s.Raised = false; continue; }
                CrewMember target = null;
                float best = float.MaxValue;
                foreach (CrewMember c in Crew)
                {
                    float d = (c.Position - m.Center).sqrMagnitude;
                    if (d > TurretRange * TurretRange || d >= best || !TurretWants(m, s, c) || !CanSee(m.Center, c.Position, TurretRange)) continue;
                    best = d; target = c;
                }
                Vector2 aim = Vector2.zero;
                if (target != null) aim = target.Position;
                else
                    foreach (Creature cr in Creatures)   // SHOOT_ANOMALOUS: live animals not in its faction
                    {
                        if (cr.Dead || (cr.Position - m.Center).magnitude > TurretRange || !CanSee(m.Center, cr.Position, TurretRange)) continue;
                        aim = cr.Position; break;
                    }
                if (target == null && aim == Vector2.zero) { if (s.Raised) { s.Raised = false; Sfx("turret_down", m.Center); } continue; }
                if (!s.Raised) { s.Raised = true; Sfx("turret_up", m.Center); continue; }   // popUp first, fire next scan
                if (Elapsed < s.LastFired + TurretShotDelay) continue;
                s.LastFired = Elapsed;
                Vector2 from = m.Center;
                Vector2 dir = (aim - from).normalized;
                string kind = s.Lethal ? "laser" : "disabler";
                Projectiles.Add(new Projectile { Pos = from + dir * 0.6f, Dir = dir, Owner = null, Kind = kind, Color = s.Lethal ? new Color(1f, 0.25f, 0.2f) : new Color(0.4f, 0.8f, 1f), Speed = 22f, Range = TurretRange + 2f });
                Sfx(s.Lethal ? "laser" : "taser", m.Center);
            }
        }

        // ------------------------------------------------------------ the control panel

        List<Machine> PanelTurrets(Machine panel)
        {
            List<Machine> l = new List<Machine>();
            foreach (Machine t in machinesByClass("turret")) if (t.Area == panel.Area) l.Add(t);
            return l;
        }

        public bool TurretPanelLocked(Machine panel) { return !turretPanelUnlocked.Contains(panel); }

        /// <summary>turretid/attackby with an ID: unlock with AI upload access (or a silicon).</summary>
        public string TurretPanelSwipe(CrewMember c, Machine panel)
        {
            if (!c.IsSilicon && !AccessAllows(c.Access, panel.Info.access.Length > 0 ? panel.Info.access : new[] { 16 }, panel.Info.oneAccess)) return "Доступ запрещён.";
            if (!turretPanelUnlocked.Remove(panel)) { turretPanelUnlocked.Add(panel); return "Вы разблокируете панель управления турелями."; }
            return "Вы блокируете панель управления турелями.";
        }

        public bool TurretPanelEnabled(Machine panel) { List<Machine> l = PanelTurrets(panel); return l.Count == 0 || Turret(l[0]).On; }
        public bool TurretPanelLethal(Machine panel) { List<Machine> l = PanelTurrets(panel); return l.Count > 0 && Turret(l[0]).Lethal; }

        /// <summary>toggle_on / toggle_lethal → updateTurrets.</summary>
        public string TurretPanelSet(CrewMember c, Machine panel, bool on, bool lethal)
        {
            if (TurretPanelLocked(panel) && !(c != null && c.IsSilicon)) return "Панель заблокирована.";
            List<Machine> l = PanelTurrets(panel);
            foreach (Machine t in l) { TurretState s = Turret(t); s.On = on; s.Lethal = lethal; }
            Sfx("button", panel.Center);
            return "Турели (" + l.Count + "): " + (on ? (lethal ? "огонь на поражение" : "оглушение") : "отключены") + ".";
        }
    }
}
