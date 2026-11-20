using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// A shuttle console (BM computer/shuttle: its ui_interact lists the shuttle's destinations, "Send to" a dock). The
    /// window shows where the shuttle is and each dock of its run; a click on one launches it there, through bluespace.
    /// Pods have a launch button, the emergency shuttle its departure timer and the early launch.
    /// </summary>
    public partial class StationUI
    {
        public Int2? ShowShuttleConsole;
        public string ShuttleConsoleType;
        string shuttleNote;

        public void OpenShuttleConsole(Int2 cell, string type)
        {
            ShowShuttleConsole = cell;
            ShuttleConsoleType = type;
            shuttleNote = null;
        }

        static string ShuttleStatus(StationSim sim, ShuttleCraft s)
        {
            if (s.Kind == "emergency")
            {
                switch (sim.Shuttle)
                {
                    case ShuttleState.Idle: return "На ЦентКоме. Вызов — с консоли связи.";
                    case ShuttleState.Called: return "Летит к станции: " + Mathf.CeilToInt(sim.ShuttleTimer) + " с.";
                    case ShuttleState.Docked: return "Пристыкован. Отбытие через " + Mathf.CeilToInt(sim.ShuttleTimer) + " с.";
                    default: return "Улетел.";
                }
            }
            List<ShuttleCraft> route = sim.Route(s);
            foreach (ShuttleCraft o in route)
            {
                if (o.Mode == ShuttleMode.Igniting) return "Запуск двигателей: " + Mathf.CeilToInt(o.Timer) + " с.";
                if (o.Mode == ShuttleMode.Leaving) return "Уходит в прыжок.";
                if (o.Mode == ShuttleMode.Arriving) return "Заходит на стыковку: " + StationSim.DockName(o) + ".";
            }
            if (s.Transit != null && s.Transit.Mode == ShuttleMode.Jumping) return "В блюспейсе: до выхода " + Mathf.CeilToInt(s.Transit.Timer) + " с.";
            ShuttleCraft here = sim.RouteHere(s);
            return here != null ? "Пристыкован: " + StationSim.DockName(here) + "." : "Недоступен.";
        }

        void DrawShuttleConsole(StationSim sim)
        {
            CrewMember me = sim.Player;
            Int2 cell = ShowShuttleConsole.Value;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            ShuttleCraft s = sim.ConsoleShuttle(cell, ShuttleConsoleType ?? "");
            if (s == null || (at - me.Position).magnitude > 2.5f || me.InTransit) { ShowShuttleConsole = null; return; }
            List<ShuttleCraft> docks = s.Kind == "emergency" || s.Kind == "pod" ? new List<ShuttleCraft>() : sim.Route(s).FindAll(o => o.Id != "backup_away");
            float h = 150 + docks.Count * 44 + (s.Kind == "emergency" || s.Kind == "pod" ? 44 : 0);
            Rect r = new Rect((W - 560) * 0.5f, 110, 560, h);
            r = Movable("shuttleconsole0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, s.Name, UITheme.Teal);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowShuttleConsole = null; return; }
            GUI.Label(new Rect(r.x + 16, r.y + 46, r.width - 32, 22), "<b>Статус:</b> " + UITheme.Colored(ShuttleStatus(sim, s), UITheme.Teal), theme.Label);
            float y = r.y + 80;
            if (s.Kind == "emergency")
            {
                GUI.enabled = sim.Shuttle == ShuttleState.Docked;
                if (GUI.Button(new Rect(r.x + 16, y, r.width - 32, 34), "Досрочный запуск (допуск командования)", theme.Button)) shuttleNote = sim.EmergencyConsole(me);
                GUI.enabled = true;
                y += 44;
            }
            else if (s.Kind == "pod")
            {
                GUI.enabled = s.Present && s.Mode == ShuttleMode.Docked;
                if (GUI.Button(new Rect(r.x + 16, y, r.width - 32, 34), "Запустить капсулу (красный код)", theme.Button)) shuttleNote = sim.LaunchPod(me, s) ?? "Капсула отстыковывается!";
                GUI.enabled = true;
                y += 44;
            }
            else
            {
                GUI.Label(new Rect(r.x + 16, y, r.width - 32, 20), UITheme.Colored("Пункт назначения:", UITheme.Dim), theme.Small);
                y += 24;
                bool busy = sim.RouteBusy(s);
                ShuttleCraft here = sim.RouteHere(s);
                foreach (ShuttleCraft d in docks)
                {
                    bool isHere = d == here;
                    GUI.Label(new Rect(r.x + 20, y + 8, r.width - 190, 22), (isHere ? "● " : "○ ") + StationSim.DockName(d), theme.Label);
                    GUI.enabled = !busy && here != null && !isHere;
                    if (GUI.Button(new Rect(r.xMax - 156, y + 3, 140, 32), isHere ? "Здесь" : "Лететь", theme.Button))
                    {
                        shuttleNote = sim.FlyTo(me, d);
                    }
                    GUI.enabled = true;
                    y += 44;
                }
            }
            if (shuttleNote != null) GUI.Label(new Rect(r.x + 16, r.yMax - 32, r.width - 32, 22), UITheme.Colored(shuttleNote, UITheme.Amber), LeftSmall());
        }
    }
}
