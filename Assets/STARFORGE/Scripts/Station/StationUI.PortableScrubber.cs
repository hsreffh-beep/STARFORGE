using UnityEngine;

namespace Starforge
{
    /// <summary>The portable air scrubber (BM tgui PortableScrubber).</summary>
    public partial class StationUI
    {
        void DrawPortableScrubber(Machine m, Rect b)
        {
            float y = b.y;
            bool port = Sim.MachinesOf("connector").Exists(c => c.X == m.X && c.Y == m.Y);
            GUI.Label(new Rect(b.x, y, b.width, 22), "Бак: " + (m.Gas != null ? m.Gas.Describe() : "-") + UITheme.Colored(port ? "   · на порту трубы" : "", UITheme.Dim), theme.Label);
            y += 30;
            if (GUI.Button(new Rect(b.x, y, 200, 32), m.On ? "Выключить" : "Включить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) Toast(Sim.TogglePortableScrubber(m));
            y += 44;
            GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Включённый скруббер вытягивает из своей клетки плазму, CO₂, закись азота, тритий и пар в бак на 1000 л. На порту трубы бак становится частью сети.", UITheme.Dim), theme.Small);
        }

        void DrawPortablePump(Machine m, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Бак: " + (m.Gas != null ? m.Gas.Describe() : "-"), theme.Label);
            y += 30;
            if (GUI.Button(new Rect(b.x, y, 180, 30), m.On ? "Выключить" : "Включить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) { m.On = !m.On; Sim.Sfx("button", m.Center); }
            if (GUI.Button(new Rect(b.x + 190, y, 220, 30), m.VentSiphon ? "Направление: в бак" : "Направление: из бака", theme.Button)) m.VentSiphon = !m.VentSiphon;
            y += 42;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Целевое давление: <b>" + m.Target.ToString("0") + " кПа</b>", theme.Small);
            m.Target = Mathf.Round(theme.Slider(new Rect(b.x, y + 22, b.width, 18), m.Target, StationSim.OneAtm / 10f, StationSim.OneAtm * 25f));
            y += 50;
            GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("«Из бака» наполняет клетку до цели, «в бак» вытягивает воздух клетки в бак до цели. На порту трубы бак — часть сети.", UITheme.Dim), theme.Small);
        }
    }
}
