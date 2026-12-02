using UnityEngine;

namespace Starforge
{
    /// <summary>The medical machine panels: the sleeper's medicine buttons (BM inject_chem) and the
    /// cryo cell's controls, beaker slot and patient readout (BM cryo_cell ui).</summary>
    public partial class StationUI
    {
        static string VitalsLine(CrewMember p)
        {
            return (p.Dead ? "мёртв" : Mathf.RoundToInt(100f - p.Damage) + " %")
                   + " · брут " + Mathf.RoundToInt(p.Brute) + " · ожог " + Mathf.RoundToInt(p.Burn)
                   + " · токсин " + Mathf.RoundToInt(p.Tox) + " · кислород " + Mathf.RoundToInt(p.Oxy)
                   + " · пульс " + (p.Bpm > 0 ? p.Bpm + " уд/мин" : "нет") + " · " + Mathf.RoundToInt(p.BodyTemp) + " K";
        }

        void DrawSleeper(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 20),
                      UITheme.Colored("Панель подаёт лекарства прямо в кровь: 10 ед. за нажатие, не больше 20 ед. одного вещества.", UITheme.Dim),
                      theme.Small);
            float y = b.y + 26;
            CrewMember p = m.Occupant;
            if (p == null)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), "Слипер пуст. Нажмите «Лечь внутрь» или перетащите пациента на койку.", theme.Label);
                if (GUI.Button(new Rect(b.x, y + 28, 220, 28), "Лечь внутрь", theme.Button))
                    Toast(Sim.PutPersonIn(Sim.Player, Sim.Player, m) ?? "Вы ложитесь в слипер.");
                return;
            }
            GUI.Label(new Rect(b.x, y, b.width, 22), p.Name + " — " + VitalsLine(p), theme.Label);
            y += 30;
            const float bw = 214f, bh = 28f, gap = 6f;
            for (int i = 0; i < StationSim.SleeperChems.Length; i++)
            {
                string id = StationSim.SleeperChems[i];
                ReagentDef d = Chem.Get(id);
                string nm = d != null ? d.name : id;
                float have = p.Chem != null ? p.Chem.Amount(id) : 0f;
                bool ok = have + StationSim.SleeperDose <= StationSim.SleeperChemCap + 0.01f;
                Color keep = GUI.color;
                if (!ok) GUI.color = new Color(keep.r, keep.g, keep.b, keep.a * 0.45f);
                if (GUI.Button(new Rect(b.x + (i % 3) * (bw + gap), y + (i / 3) * (bh + gap), bw, bh),
                               nm + " · 10 ед." + (ok ? "" : " (макс.)"), theme.Button))
                {
                    string err = Sim.SleeperInject(Sim.Player, m, id);
                    Toast(err ?? "Вколото 10 ед.: " + nm + ".");
                }
                GUI.color = keep;
            }
            y += 2 * (bh + gap) + 8;
            if (GUI.Button(new Rect(b.x, y, 220, 28), "Выпустить пациента", theme.Button)) Sim.EjectOccupant(m, true);
            GUI.Label(new Rect(b.x, y + 36, b.width, 40),
                      UITheme.Colored("Эпинефрин разрешён даже очень тяжёлому пациенту; остальные лекарства действуют через кровь, как обычно.", UITheme.Dim),
                      theme.Small);
        }

        void DrawCryoCell(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Криокапсула " + Sim.CryoStatus(m), theme.Label);
            float y = b.y + 30;
            float x = b.x;
            if (GUI.Button(new Rect(x, y, 200, 28), m.On ? "Выключить" : "Включить", theme.Button)) Toast(Sim.CryoToggle(Sim.Player, m) ?? "");
            x += 208;
            if (m.Occupant == null)
            {
                if (GUI.Button(new Rect(x, y, 200, 28), "Лечь внутрь", theme.Button))
                    Toast(Sim.PutPersonIn(Sim.Player, Sim.Player, m) ?? "Вы ложитесь в криокапсулу.");
            }
            else if (GUI.Button(new Rect(x, y, 200, 28), "Выпустить", theme.Button)) Sim.EjectOccupant(m, true);
            y += 40;
            if (m.Beaker == null)
            {
                bool held = Sim.Player.HeldItem != null;
                if (GUI.Button(new Rect(b.x, y, 240, 28), "Вставить бикер из руки", theme.Button) && held)
                {
                    string ins = Sim.InsertBeaker(Sim.Player, m, Sim.Player.HeldItem);
                    Toast(ins ?? "Это не бикер: нужен стеклянный бикер с лекарством.");
                }
                GUI.Label(new Rect(b.x + 248, y + 4, b.width - 248, 22),
                          UITheme.Colored(held ? "В руке: " + Sim.Player.HeldItem.Def.name : "Бикера нет: возьмите бикер в руку.", UITheme.Dim), theme.Small);
            }
            else
            {
                bool full = m.Beaker.Chem != null && m.Beaker.Chem.Total > 0f;
                GUI.Label(new Rect(b.x, y + 4, 300, 22),
                          "Бикер: " + m.Beaker.Def.name + (full ? " · " + Mathf.RoundToInt(m.Beaker.Chem.Total) + " ед." : " · пуст"), theme.Label);
                if (GUI.Button(new Rect(b.x + 308, y, 160, 28), "Вынуть бикер", theme.Button)) Toast(Sim.EjectBeaker(Sim.Player, m));
            }
            y += 40;
            if (m.Occupant != null)
                GUI.Label(new Rect(b.x, y, b.width, 22), m.Occupant.Name + " — " + VitalsLine(m.Occupant), theme.Label);
            else
                GUI.Label(new Rect(b.x, y, b.width, 40),
                          UITheme.Colored("Пусто. Бикер с криоксадоном лежит рядом с капсулой; включённая капсула остужает пациента и подаёт химию в кровь.", UITheme.Dim),
                          theme.Small);
            GUI.Label(new Rect(b.x, y + 34, b.width, 44),
                      UITheme.Colored("Криоксадон лечит только при температуре ниже 270 K, клонексадон — повреждения клонирования ниже 273 K. Здорового пациента капсула выпускает сама.", UITheme.Dim),
                      theme.Small);
        }
    }
}
