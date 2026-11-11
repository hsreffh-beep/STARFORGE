using UnityEngine;

namespace Starforge
{
    /// <summary>The P.A.C.M.A.N. window (BM tgui PortableGenerator): fuel, the burning sheet, output level, heat.</summary>
    public partial class StationUI
    {
        void DrawPacman(Machine m, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Топливо: <b>" + m.Sheets + "/" + StationSim.PacmanMaxSheets + "</b> листов плазмы" +
                      UITheme.Colored("   текущий лист: " + Mathf.Round(m.SheetLeft * 1000f) / 10f + "%", UITheme.Dim), theme.Label);
            y += 26;
            theme.CyberBar(new Rect(b.x, y, b.width, 8), m.Sheets / (float)StationSim.PacmanMaxSheets, UITheme.NeonPink);
            y += 20;
            PowerNet net = Sim.NetOf(m.Net);
            GUI.Label(new Rect(b.x, y, b.width, 22), "Мощность: <b>" + m.PowerOutput + "</b> → " + (Sim.PacmanPower(m) / 1000f).ToString("0") + " кВт" +
                      UITheme.Colored(net == null ? "   не подключён к сети (нужен узел кабеля под генератором)" : "   в сети: " + net.Supply.ToString("0") + " кВт", net == null ? UITheme.Amber : UITheme.Dim), theme.Label);
            y += 28;
            if (GUI.Button(new Rect(b.x, y, 44, 30), "−", theme.Button)) Toast(Sim.PacmanPowerLevel(m, -1));
            if (GUI.Button(new Rect(b.x + 50, y, 44, 30), "+", theme.Button)) Toast(Sim.PacmanPowerLevel(m, 1));
            if (GUI.Button(new Rect(b.x + 110, y, 200, 30), m.On ? "Остановить" : "Запустить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) Toast(Sim.PacmanToggle(m));
            GUI.enabled = !m.On && m.Sheets > 0;
            if (GUI.Button(new Rect(b.x + 318, y, 200, 30), "Выгрузить топливо", theme.Button)) Toast(Sim.PacmanEject(m));
            GUI.enabled = true;
            y += 44;
            float heat = m.Heat;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Нагрев: <b>" + Mathf.RoundToInt(heat) + "</b>" + UITheme.Colored("   норма " + (56 + m.PowerOutput * 10) + "–" + (76 + m.PowerOutput * 10) + ", взрыв выше 300", UITheme.Dim), theme.Label);
            y += 26;
            theme.CyberBar(new Rect(b.x, y, b.width, 8), heat / 300f, heat > 200f ? UITheme.NeonPink : UITheme.NeonCyan);
            y += 22;
            float minutes = m.PowerOutput > 0 ? (m.Sheets + m.SheetLeft) * StationSim.PacmanTimePerSheet / m.PowerOutput * StationSim.PacmanCycle / 60f : 0f;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Лист плазмы горит " + StationSim.PacmanTimePerSheet + " циклов по 2 с, делённых на мощность. Топлива хватит примерно на " + Mathf.RoundToInt(minutes) + " мин. Загружайте листы, кликнув по генератору стопкой плазмы.", UITheme.Dim), theme.Small);
        }
    }
}
