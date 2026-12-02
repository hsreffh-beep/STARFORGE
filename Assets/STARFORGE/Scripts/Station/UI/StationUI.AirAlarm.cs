using UnityEngine;

namespace Starforge
{
    /// <summary>The air alarm window (BM tgui AirAlarm): readings coloured by their TLV danger, the modes, the area's devices.</summary>
    public partial class StationUI
    {
        readonly float[] aaPartial = new float[7];
        readonly int[] aaDanger = new int[7];

        static Color DangerColor(int d) { return d >= 2 ? UITheme.Red : d == 1 ? UITheme.Amber : UITheme.NeonCyan; }

        void DrawAirAlarm(Machine m, Rect b)
        {
            float p, t; int pd, td;
            int danger = Sim.AlarmDanger(m, out p, out t, aaPartial, aaDanger, out pd, out td);
            float y = b.y;
            string state = danger >= 2 ? "ОПАСНО" : danger == 1 ? "Внимание" : "Норма";
            GUI.Label(new Rect(b.x, y, b.width, 22), "Состояние: " + UITheme.Colored("<b>" + state + "</b>", DangerColor(danger)) + (Sim.AreaInAlarm(m.Area) ? UITheme.Colored("   · в зоне атмосферная тревога", UITheme.Amber) : "") + (StationSim.NoChecks(m) ? UITheme.Colored("   · без проверок (серверная)", UITheme.Dim) : ""), theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, b.width / 2, 20), "Давление: " + UITheme.Colored(p.ToString("0.0") + " кПа · " + (pd >= 2 ? "опасно" : pd == 1 ? "отклонение" : "норма"), DangerColor(pd)), theme.Small);
            GUI.Label(new Rect(b.x + b.width / 2, y, b.width / 2, 20), "Температура: " + UITheme.Colored((t - 273.15f).ToString("0.0") + " °C", DangerColor(td)), theme.Small);
            y += 22;
            string[] names = { "O₂", "N₂", "CO₂", "Плазма", "N₂O", "Пар", "Тритий" };
            for (int k = 0; k < 7; k++)
            {
                if (aaPartial[k] < 0.01f && aaDanger[k] == 0) continue;
                GUI.Label(new Rect(b.x + (k % 2) * (b.width / 2), y, b.width / 2, 20), names[k] + ": " + UITheme.Colored(aaPartial[k].ToString("0.00") + " кПа", DangerColor(aaDanger[k])), theme.Small);
                if (k % 2 == 1) y += 20;
            }
            y += 30;
            bool can = Sim.CanUseAlarm(Sim.Player, m);
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Режим</b>" + (can ? "" : UITheme.Colored("   заблокировано: нужен доступ атмосферного техника", UITheme.Amber)), theme.Label);
            y += 24;
            int[] modes = { StationSim.AlarmScrubbing, StationSim.AlarmContaminated, StationSim.AlarmVenting, StationSim.AlarmRefill, StationSim.AlarmReplacement, StationSim.AlarmSiphon, StationSim.AlarmPanic, StationSim.AlarmOff };
            GUI.enabled = can;
            for (int k = 0; k < modes.Length; k++)
            {
                Rect r = new Rect(b.x + (k % 4) * (b.width / 4), y + (k / 4) * 32, b.width / 4 - 6, 28);
                bool risky = modes[k] == StationSim.AlarmRefill || modes[k] == StationSim.AlarmReplacement || modes[k] == StationSim.AlarmSiphon || modes[k] == StationSim.AlarmPanic;
                if (GUI.Button(r, StationSim.AlarmModeNames[modes[k]], m.AlarmMode == modes[k] ? theme.TabActive : risky ? theme.ButtonDanger : theme.Tab)) Toast(Sim.UseAirAlarmMode(Sim.Player, m, modes[k]));
            }
            GUI.enabled = true;
            y += 72;
            int vents = 0, scrubs = 0;
            foreach (Machine d in Sim.Machines) if (d.Area == m.Area) { if (d.Cls == "vent") vents++; else if (d.Cls == "scrubber") scrubs++; }
            GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("В зоне вентиляций: " + vents + ", скрубберов: " + scrubs + ". Фильтрация убирает CO₂ и «химию», «Загрязнение» — все опасные газы с соседних клеток, «Сквозняк» откачивает воздух до 1/1,4 атм, «Подкачка» держит 3 атм, «Цикл» откачивает всё и возвращается к фильтрации.", UITheme.Dim), theme.Small);
        }
    }
}
