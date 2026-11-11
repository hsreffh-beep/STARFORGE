using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Windows of the ChemMaster / CondiMaster, the All-In-One Grinder and the chem heater (BM tgui, our layout).</summary>
    public partial class StationUI
    {
        string chemKind = "pill", chemName = "";
        int chemCount = 1;
        Vector2 chemScrollA, chemScrollB;

        static readonly int[] ChemSteps = { 1, 5, 10, -1 };

        void ReagentRows(Machine m, ReagentHolder h, Rect area, ref Vector2 scroll, bool toBuffer)
        {
            float rowH = 30f;
            List<ReagentAmount> list = h != null ? new List<ReagentAmount>(h.List) : new List<ReagentAmount>();
            scroll = GUI.BeginScrollView(area, scroll, new Rect(0, 0, area.width - 18, Mathf.Max(area.height, list.Count * rowH)));
            for (int i = 0; i < list.Count; i++)
            {
                ReagentAmount a = list[i];
                ReagentDef d = Chem.Get(a.id);
                Rect row = new Rect(0, i * rowH, area.width - 20, rowH - 2);
                theme.Fill(row, new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.05f));
                GUI.Label(new Rect(row.x + 6, row.y + 5, row.width - 230, 20), (d != null ? d.name : a.id) + UITheme.Colored("  " + (Mathf.Round(a.amount * 10f) / 10f) + " ед.", UITheme.Dim), theme.Small);
                for (int k = 0; k < ChemSteps.Length; k++)
                {
                    float amt = ChemSteps[k] < 0 ? a.amount : ChemSteps[k];
                    string label = ChemSteps[k] < 0 ? "Всё" : ChemSteps[k].ToString();
                    if (GUI.Button(new Rect(row.xMax - 220 + k * 55, row.y + 2, 51, 24), label, theme.Button))
                    { string r = Sim.ChemTransfer(m, a.id, amt, toBuffer); if (r != null) Toast(r); game.Sound.Click(); }
                }
            }
            GUI.EndScrollView();
            if (list.Count == 0) GUI.Label(new Rect(area.x + 6, area.y + 6, area.width, 20), UITheme.Colored("пусто", UITheme.Dim), theme.Small);
        }

        void DrawChemMaster(Machine m, Rect b)
        {
            bool condi = StationSim.IsCondiMaster(m);
            float half = (b.height - 150f) * 0.5f;
            // the beaker
            ItemEntity bk = m.Beaker;
            GUI.Label(new Rect(b.x, b.y, b.width - 140, 20), "<b>Ёмкость</b>  " + (bk != null ? UITheme.Colored(bk.Def.name + "  " + Mathf.RoundToInt(bk.Chem != null ? bk.Chem.Total : 0f) + "/" + Mathf.RoundToInt(bk.Def.volume) + " ед.", UITheme.Dim) : UITheme.Colored("не вставлена — кликните по машине ёмкостью", UITheme.Amber)), theme.Label);
            if (bk != null && GUI.Button(new Rect(b.xMax - 130, b.y - 2, 130, 24), "Извлечь", theme.Button)) Toast(Sim.EjectBeaker(Sim.Player, m));
            ReagentRows(m, bk != null ? bk.Chem : null, new Rect(b.x, b.y + 24, b.width, half - 28), ref chemScrollA, true);
            // the buffer
            float y = b.y + half;
            GUI.Label(new Rect(b.x, y, b.width - 260, 20), "<b>Буфер</b>  " + UITheme.Colored(Mathf.RoundToInt(m.Chem.Total) + "/" + Mathf.RoundToInt(m.Chem.Volume) + " ед.", UITheme.Dim), theme.Label);
            if (GUI.Button(new Rect(b.xMax - 250, y - 2, 250, 24), m.Opened ? "Режим: уничтожать" : "Режим: в ёмкость", m.Opened ? theme.ButtonDanger : theme.Button)) m.Opened = !m.Opened;
            ReagentRows(m, m.Chem, new Rect(b.x, y + 24, b.width, half - 28), ref chemScrollB, false);
            // making
            y = b.yMax - 116;
            theme.Fill(new Rect(b.x, y - 6, b.width, 1), UITheme.Line);
            string[] kinds = condi ? StationSim.CondiProducts : StationSim.ChemProducts;
            if (System.Array.IndexOf(kinds, chemKind) < 0) chemKind = kinds[0];
            string[] names = condi ? new[] { "Пакетик (≤10)", "Бутылка (≤50)" } : new[] { "Таблетки (≤50)", "Пластыри (≤40)", "Бутылочки (≤30)" };
            for (int i = 0; i < kinds.Length; i++)
                if (GUI.Button(new Rect(b.x + i * 150, y, 144, 26), names[i], chemKind == kinds[i] ? theme.TabActive : theme.Tab)) chemKind = kinds[i];
            y += 34;
            GUI.Label(new Rect(b.x, y + 4, 90, 20), "Количество", theme.Small);
            chemCount = Mathf.RoundToInt(theme.Slider(new Rect(b.x + 96, y + 6, 220, 18), chemCount, 1, 20));
            float each = m.Chem.Total > 0f ? Mathf.Min(StationSim.ProductCap(chemKind), m.Chem.Total / chemCount) : 0f;
            GUI.Label(new Rect(b.x + 326, y + 4, 300, 20), "× " + chemCount + UITheme.Colored("   по " + (Mathf.Floor(each * 10f) / 10f) + " ед.", UITheme.Dim), theme.Small);
            y += 30;
            GUI.Label(new Rect(b.x, y + 4, 90, 20), "Название", theme.Small);
            chemName = GUI.TextField(new Rect(b.x + 96, y, 300, 24), chemName, 30, theme.Field);
            GUI.Label(new Rect(b.x + 404, y + 4, 200, 20), UITheme.Colored(chemName.Length == 0 ? "пусто — по главному веществу" : "", UITheme.Dim), theme.Small);
            GUI.enabled = m.Chem.Total > 0f;
            if (GUI.Button(new Rect(b.xMax - 180, y - 30, 180, 54), "Изготовить", theme.ButtonPrimary))
                Toast(Sim.ChemCreate(Sim.Player, m, chemKind, chemCount, chemName.Trim()));
            GUI.enabled = true;
        }

        void DrawGrinder(Machine m, Rect b)
        {
            ItemEntity bk = m.Beaker;
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "<b>Ёмкость</b>  " + (bk != null ? UITheme.Colored(bk.Def.name + "  " + Mathf.RoundToInt(bk.Chem != null ? bk.Chem.Total : 0f) + "/" + Mathf.RoundToInt(bk.Def.volume) + " ед.  " + (bk.Chem != null ? bk.Chem.Detail() : ""), UITheme.Dim) : UITheme.Colored("не вставлена", UITheme.Amber)), theme.Label);
            GUI.Label(new Rect(b.x, b.y + 26, b.width, 20), "<b>Бункер</b>  " + UITheme.Colored(m.Contents.Count + "/" + StationSim.GrinderLimit + (m.Timer > 0f ? "   · работает…" : ""), m.Timer > 0f ? UITheme.NeonYellow : UITheme.Dim), theme.Label);
            float x = b.x, y = b.y + 52;
            foreach (ItemEntity e in m.Contents)
            {
                theme.BoxLight(new Rect(x, y, 48, 48));
                theme.Sprite(new Rect(x + 4, y + 4, 40, 40), ContentDB.Instance.ItemSprite(e.Def));
                x += 54;
                if (x > b.xMax - 54) { x = b.x; y += 54; }
            }
            y = b.y + 170;
            GUI.enabled = m.Timer <= 0f;
            if (GUI.Button(new Rect(b.x, y, 150, 36), "Размолоть", theme.ButtonPrimary)) Toast(Sim.GrinderRun(Sim.Player, m, false));
            if (GUI.Button(new Rect(b.x + 158, y, 150, 36), "Выжать сок", theme.Button)) Toast(Sim.GrinderRun(Sim.Player, m, true));
            if (GUI.Button(new Rect(b.x + 316, y, 150, 36), "Смешать", theme.Button)) Toast(Sim.GrinderMix(Sim.Player, m));
            GUI.enabled = true;
            if (GUI.Button(new Rect(b.x + 474, y, 150, 36), "Выгрузить", theme.Button)) Toast(Sim.GrinderEject(Sim.Player, m));
            if (bk != null && GUI.Button(new Rect(b.x + 632, y, 110, 36), "Ёмкость", theme.Button)) Toast(Sim.EjectBeaker(Sim.Player, m));
            GUI.Label(new Rect(b.x, y + 46, b.width, 40), UITheme.Colored("Кладите продукты, листы, кристаллы и т. п. рукой (до 10). Помол — 6 с, сок — 5 с; урожай отдаёт свою питательность, листы — по количеству в стопке. «Смешать»: 15 ед. молока → масло, желток → майонез.", UITheme.Dim), theme.Small);
        }

        void DrawChemHeater(Machine m, Rect b)
        {
            ItemEntity bk = m.Beaker;
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "<b>Ёмкость</b>  " + (bk != null ? UITheme.Colored(bk.Def.name + "  " + (bk.Chem != null ? bk.Chem.Detail() : ""), UITheme.Dim) : UITheme.Colored("не вставлена", UITheme.Amber)), theme.Label);
            float t = bk != null && bk.Chem != null ? bk.Chem.Temperature : 0f;
            GUI.Label(new Rect(b.x, b.y + 30, b.width, 24), "Температура: <b>" + Mathf.RoundToInt(t) + " K</b>" + UITheme.Colored("   цель " + Mathf.RoundToInt(m.Target) + " K", UITheme.Dim), theme.Label);
            theme.CyberBar(new Rect(b.x, b.y + 60, b.width, 10), t / 1000f, t > m.Target + 1f ? UITheme.NeonCyan : UITheme.NeonPink);
            GUI.Label(new Rect(b.x, b.y + 84, 120, 20), "Цель", theme.Small);
            m.Target = Mathf.Round(theme.Slider(new Rect(b.x + 60, b.y + 86, b.width - 220, 18), m.Target, 0f, 1000f));
            if (GUI.Button(new Rect(b.xMax - 150, b.y + 80, 150, 30), m.On ? "Выключить" : "Включить", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) m.On = !m.On;
            if (bk != null && GUI.Button(new Rect(b.x, b.y + 124, 150, 30), "Извлечь", theme.Button)) Toast(Sim.EjectBeaker(Sim.Player, m));
            if (bk != null && bk.Chem != null && !string.IsNullOrEmpty(bk.Chem.LastReaction)) GUI.Label(new Rect(b.x + 160, b.y + 128, b.width - 160, 20), UITheme.Colored(bk.Chem.LastReaction, UITheme.NeonCyan), theme.Small);
        }
    }
}
