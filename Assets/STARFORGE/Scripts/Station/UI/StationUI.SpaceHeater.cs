using UnityEngine;

namespace Starforge
{
    /// <summary>The space heater window (BM tgui SpaceHeater): power, mode, target temperature, the cell.</summary>
    public partial class StationUI
    {
        void DrawSpaceHeater(Machine m, Rect b)
        {
            float y = b.y;
            int i = Sim.Map.Index(m.X, m.Y);
            float t = Sim.Atmos.Temp[i];
            string state = !m.On ? "выключен" : m.HeaterMode == "heat" ? "греет" : m.HeaterMode == "cool" ? "охлаждает" : "ожидание";
            GUI.Label(new Rect(b.x, y, b.width, 22), "Состояние: <b>" + state + "</b>   в комнате " + (t - 273.15f).ToString("0.0") + " °C" + UITheme.Colored(m.Opened ? "   люк открыт" : "", UITheme.Amber), theme.Label);
            y += 26;
            float cell = m.Capacity > 0f ? m.Charge / m.Capacity : 0f;
            GUI.Label(new Rect(b.x, y, 140, 20), m.Capacity > 0f ? "Батарея " + Mathf.RoundToInt(cell * 100f) + "%" : UITheme.Colored("Батареи нет", UITheme.Amber), theme.Small);
            theme.CyberBar(new Rect(b.x + 140, y + 6, b.width - 140, 8), cell, cell < 0.2f ? UITheme.NeonPink : UITheme.NeonCyan);
            y += 28;
            if (GUI.Button(new Rect(b.x, y, 180, 30), m.On ? "Выключить" : "Включить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) Toast(Sim.HeaterToggle(m));
            string[] modes = { "auto", "heat", "cool" }, names = { "Авто", "Нагрев", "Охлаждение" };
            for (int k = 0; k < 3; k++)
                if (GUI.Button(new Rect(b.x + 196 + k * 120, y, 114, 30), names[k], m.HeaterSet == modes[k] ? theme.TabActive : theme.Tab)) m.HeaterSet = modes[k];
            y += 42;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Цель: <b>" + (m.Target - 273.15f).ToString("0") + " °C</b>" + UITheme.Colored("   от " + (StationSim.HeaterMedian - StationSim.HeaterRange - 273.15f).ToString("0") + " до " + (StationSim.HeaterMedian + StationSim.HeaterRange - 273.15f).ToString("0") + " °C", UITheme.Dim), theme.Small);
            m.Target = Mathf.Round(theme.Slider(new Rect(b.x, y + 22, b.width, 18), m.Target, StationSim.HeaterMedian - StationSim.HeaterRange, StationSim.HeaterMedian + StationSim.HeaterRange));
            y += 52;
            GUI.enabled = m.Opened && m.Capacity > 0f;
            if (GUI.Button(new Rect(b.x, y, 200, 28), "Вынуть батарею", theme.Button)) Toast(Sim.HeaterEjectCell(Sim.Player, m));
            GUI.enabled = true;
            GUI.Label(new Rect(b.x, y + 36, b.width, 60), UITheme.Colored("Работает от своей батареи, не от сети. Каждые полсекунды двигает температуру комнаты к цели, до 30 кДж за раз; «Авто» и греет, и охлаждает. Батарею меняют при открытом отвёрткой люке.", UITheme.Dim), theme.Small);
        }
    }
}
