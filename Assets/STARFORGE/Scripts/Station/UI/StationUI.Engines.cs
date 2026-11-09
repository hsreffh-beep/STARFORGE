using UnityEngine;

namespace Starforge
{
    /// <summary>Windows of the antimatter control unit (BM am_control_unit interact) and the turbine computer.</summary>
    public partial class StationUI
    {
        void DrawAme(Machine m, Rect b)
        {
            float y = b.y;
            float avg = 0f;
            int n = 0;
            foreach (Machine s in Sim.MachinesOf("ame_shield")) if (s.AmeControl == m && s.AmeCore) { avg += s.AmeStability; n++; }
            avg = n > 0 ? avg / n : 0f;
            int parts = Sim.MachinesOf("ame_shield").FindAll(s => s.AmeControl == m).Count;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Статус: <b>" + (m.On ? "работает" : "остановлен") + "</b>   секций реактора " + parts + ", ядер <b>" + m.AmeCores + "</b>, средняя стабильность ядер " + Mathf.RoundToInt(avg) + "%", theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Топливо: " + (m.AmeFuel >= 0f ? "<b>" + Mathf.RoundToInt(m.AmeFuel) + "</b> / " + Mathf.RoundToInt(StationSim.AmeJarFuel) + " ед." : UITheme.Colored("нет банки — кликните по блоку банкой антиматерии", UITheme.Amber))
                      + "   выработка " + (m.AmeStored / 1000f).ToString("0") + " кВт" + UITheme.Colored(m.Net < 0 ? "   (нет узла кабеля под блоком)" : "", UITheme.Amber), theme.Label);
            y += 30;
            if (GUI.Button(new Rect(b.x, y, 44, 30), "−", theme.Button)) Toast(Sim.AmeSetInjection(m, -1));
            GUI.Label(new Rect(b.x + 52, y + 6, 120, 20), "Впрыск: <b>" + m.AmeInject + "</b>", theme.Label);
            if (GUI.Button(new Rect(b.x + 170, y, 44, 30), "+", theme.Button)) Toast(Sim.AmeSetInjection(m, 1));
            if (GUI.Button(new Rect(b.x + 230, y, 180, 30), m.On ? "Отключить" : "Запустить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) Toast(Sim.AmeToggle(m));
            GUI.enabled = !m.On && m.AmeFuel >= 0f;
            if (GUI.Button(new Rect(b.x + 418, y, 180, 30), "Извлечь банку", theme.Button)) Toast(Sim.AmeEjectJar(m));
            GUI.enabled = true;
            y += 42;
            bool over = m.AmeInject > 2 * m.AmeCores;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Каждые 8 с впрыскивается топливо: мощность = (впрыск / ядра) × впрыск × 200 кВт. Больше двух единиц на ядро повреждает ядра; ядро на нуле — взрыв всего реактора. Ядро — секция, со всех восьми сторон окружённая реактором (3×3 вокруг блока даёт одно ядро).", over ? UITheme.Red : UITheme.Dim), theme.Small);
        }

        void DrawTurbine(Machine m, Rect b)
        {
            Machine c = Sim.Compressor;
            if (c == null) { GUI.Label(new Rect(b.x, b.y, b.width, 22), "Компрессор не найден.", theme.Label); return; }
            Machine t = c.Link;
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Обороты: <b>" + Mathf.RoundToInt(c.Charge) + "</b> об/мин" + UITheme.Colored("   цель " + Mathf.RoundToInt(c.Target), UITheme.Dim) + "   Выработка: <b>" + (t != null ? t.Draw.ToString("0.0") : "0") + " кВт</b>", theme.Label);
            y += 24;
            theme.CyberBar(new Rect(b.x, y, b.width, 8), c.Charge / (StationSim.CompFriction / 2f), UITheme.NeonCyan);
            y += 18;
            Int2 inlet = Sim.CompressorInlet(c);
            int i = Sim.Map.Index(inlet.x, inlet.y);
            GUI.Label(new Rect(b.x, y, b.width, 22), "Камера сгорания: " + Sim.Atmos.Pressure(i).ToString("0") + " кПа, " + Sim.Atmos.Temp[i].ToString("0") + " K   · в компрессоре " + c.Gas.Moles.ToString("0.0") + " моль", theme.Small);
            y += 30;
            if (GUI.Button(new Rect(b.x, y, 220, 30), c.On ? "Стартер: ВКЛ" : "Стартер: выкл", c.On ? theme.ButtonPrimary : theme.Button)) Toast(Sim.ToggleTurbineStarter(c));
            bool ign = Sim.MachinesOf("igniter").Exists(x => x.On);
            if (GUI.Button(new Rect(b.x + 230, y, 220, 30), ign ? "Поджиг: ВКЛ" : "Поджиг: выкл", ign ? theme.ButtonDanger : theme.Button)) Toast(Sim.ToggleIgniters());
            y += 44;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Подайте в камеру сгорания плазму с кислородом (инжектор мусоросжигателя), подожгите и включите стартер. Турбина даёт √(об/мин ÷ 100000) × 100 кВт; цель оборотов — температура × моли газа в компрессоре ÷ 4. Выхлоп уходит за турбину.", UITheme.Dim), theme.Small);
        }
    }
}
