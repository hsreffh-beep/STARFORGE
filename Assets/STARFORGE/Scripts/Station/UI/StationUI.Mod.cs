using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The MODsuit interface (BM mod_ui): a button above the back slot while a MOD is worn, and the panel — status,
    /// cell and drain, complexity, the four pieces, activation, modules with their switches.</summary>
    public partial class StationUI
    {
        public bool ShowMod;
        Vector2 modScroll;
        string modNote;

        void DrawModButton(StationSim sim)
        {
            ModSuitState m = StationSim.WornMod(sim.Player);
            if (m == null) { ShowMod = false; return; }
            theme.BeginCyber();
            Rect b = new Rect(W * 0.5f - 60f, H - 128f, 120f, 26f);
            string state = m.Active ? "ONLINE" : m.Activating ? "SEAL " + (Mathf.Abs(m.Sealing) - 1) + "/4" : "OFFLINE";
            if (GUI.Button(b, "MOD · " + state, m.Active ? theme.ButtonPrimary : theme.Button)) ShowMod = !ShowMod;
            Block(b);
            theme.EndCyber();
        }

        void DrawMod(StationSim sim)
        {
            CrewMember p = sim.Player;
            ModSuitState m = StationSim.WornMod(p);
            if (m == null) { ShowMod = false; return; }
            theme.BeginCyber();
            Rect r = UIKit.Movable("mod", new Rect(W - 560f, 90f, 540f, Mathf.Min(H - 200f, 620f)), 40f, 56f, W, H);
            string code = "MOD/" + m.Theme.id.ToUpperInvariant() + " :: NAKAMURA ENG.";
            theme.CyberPanel(r, "MODsuit · " + m.Theme.name, m.Active ? UITheme.NeonCyan : m.Activating ? UITheme.NeonYellow : UITheme.NeonPink, code);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowMod = false; theme.EndCyber(); return; }
            float x = r.x + 16, y = r.y + 46, w = r.width - 32;

            // status
            string st = m.Active ? UITheme.Colored("● ONLINE — части загерметизированы", UITheme.NeonCyan)
                      : m.Activating ? UITheme.Colored("◐ " + (m.Sealing > 0 ? "ЗАПУСК" : "ВЫКЛЮЧЕНИЕ") + "  " + (Mathf.Abs(m.Sealing) - 1) + "/4", UITheme.NeonYellow)
                      : UITheme.Colored("○ OFFLINE", UITheme.NeonPink);
            GUI.Label(new Rect(x, y, w, 20), st + (m.Open ? UITheme.Colored("   · панель открыта", UITheme.Amber) : ""), theme.Label);
            y += 24;
            float max = m.Cell != null ? StationSim.CellMax(m.Cell.Def) : 1f, charge = m.Cell != null ? m.Cell.Charge : 0f;
            float drain = m.Theme.cellDrain;
            foreach (ModModuleState md in m.Modules) drain += md.Active ? md.Def.active : md.Def.idle;
            GUI.Label(new Rect(x, y, 160, 18), UITheme.Colored("ЗАРЯД", UITheme.Dim), theme.CyberMono);
            theme.CyberBar(new Rect(x + 70, y + 3, w - 240, 10), charge / max, charge / max > 0.25f ? UITheme.NeonCyan : UITheme.NeonPink);
            GUI.Label(new Rect(x + w - 165, y, 165, 18), m.Cell == null ? UITheme.Colored("нет батареи", UITheme.NeonPink) : Mathf.RoundToInt(charge) + " / " + Mathf.RoundToInt(max) + UITheme.Colored("  −" + drain.ToString("0.#") + "/с", UITheme.Dim), new GUIStyle(theme.Small) { alignment = TextAnchor.UpperRight });
            y += 20;
            GUI.Label(new Rect(x, y, 160, 18), UITheme.Colored("СЛОЖНОСТЬ", UITheme.Dim), theme.CyberMono);
            theme.CyberBar(new Rect(x + 70, y + 3, w - 240, 10), m.Complexity / (float)Mathf.Max(1, m.Theme.complexityMax), UITheme.NeonYellow);
            GUI.Label(new Rect(x + w - 165, y, 165, 18), m.Complexity + " / " + m.Theme.complexityMax + UITheme.Colored("  броня " + m.Theme.armor[0] + "/" + m.Theme.armor[1] + "/" + m.Theme.armor[2], UITheme.Dim), new GUIStyle(theme.Small) { alignment = TextAnchor.UpperRight });
            y += 28;

            // pieces
            float pw = (w - 12) / 4f;
            for (int i = 0; i < 4; i++)
            {
                Rect pr = new Rect(x + i * (pw + 4), y, pw, 54);
                theme.BoxLight(pr);
                ItemEntity piece = m.Parts[i];
                if (piece != null) theme.Sprite(new Rect(pr.x + 6, pr.y + 6, 40, 40), ContentDB.Instance.ItemSprite(piece.Def));
                GUI.Label(new Rect(pr.x + 48, pr.y + 6, pw - 52, 18), Mods.PieceNames[i], theme.Small);
                GUI.Label(new Rect(pr.x + 48, pr.y + 24, pw - 52, 18), m.Deployed[i] ? UITheme.Colored(m.Active ? "запечатан" : "развёрнут", UITheme.NeonCyan) : UITheme.Colored("убран", UITheme.Dim), theme.Small);
                if (GUI.Button(pr, "", GUIStyle.none)) modNote = m.Deployed[i] ? sim.ModRetract(p, i) : sim.ModDeploy(p, i);
            }
            y += 60;
            if (GUI.Button(new Rect(x, y, 150, 28), "Развернуть всё", theme.Button)) { sim.ModDeployAll(p); modNote = null; }
            if (GUI.Button(new Rect(x + 156, y, 150, 28), "Свернуть всё", theme.Button)) { sim.ModRetractAll(p); modNote = null; }
            if (GUI.Button(new Rect(x + w - 190, y, 190, 28), m.Active ? "Деактивировать" : m.Activating ? "…" : "Активировать", m.Active ? theme.ButtonDanger : theme.ButtonPrimary)) modNote = sim.ModToggleActivate(p);
            y += 36;

            // modules
            GUI.Label(new Rect(x, y, w, 18), UITheme.Colored("МОДУЛИ", UITheme.Dim) + "   " + UITheme.Colored("отвёрткой по костюму — панель: модули и батарея; лом — снять модуль", UITheme.Dim), theme.CyberMono);
            y += 20;
            Rect view = new Rect(x, y, w, r.yMax - y - 40);
            modScroll = GUI.BeginScrollView(view, modScroll, new Rect(0, 0, view.width - 18, Mathf.Max(view.height, m.Modules.Count * 52)));
            float iy = 0f;
            foreach (ModModuleState md in new List<ModModuleState>(m.Modules))
            {
                Rect row = new Rect(0, iy, view.width - 20, 48);
                theme.BoxLight(row);
                if (md.Active) theme.Fill(new Rect(row.x, row.y, 3, row.height), UITheme.NeonCyan);
                ItemDef d = ContentDB.Instance.Item(md.Def.type);
                if (d != null) theme.Sprite(new Rect(row.x + 6, row.y + 6, 36, 36), ContentDB.Instance.ItemSprite(d));
                string kind = md.Def.kind == "passive" ? "пассивный" : md.Def.kind == "usable" ? "использование" : md.Def.kind == "toggle" ? "переключатель" : "активный";
                string cost = md.Def.kind == "usable" || md.Def.kind == "active" ? md.Def.use.ToString("0.#") + " за раз" : (md.Def.kind == "toggle" ? md.Def.active : md.Def.idle).ToString("0.#") + "/с";
                GUI.Label(new Rect(row.x + 48, row.y + 4, row.width - 170, 18), "<b>" + md.Def.name + "</b>", theme.Small);
                GUI.Label(new Rect(row.x + 48, row.y + 24, row.width - 170, 18), UITheme.Colored(kind + " · сложность " + md.Def.complexity + " · " + cost + (Mods.Works(md.Def) ? "" : " · эффект ещё не перенесён"), UITheme.Dim), Mini(theme.Small));
                if (md.Def.kind != "passive" && GUI.Button(new Rect(row.xMax - 116, row.y + 10, 108, 28), md.Def.kind == "usable" ? "Применить" : md.Active ? "Выкл" : "Вкл", md.Active ? theme.ButtonPrimary : theme.Button))
                    modNote = sim.ModToggleModule(p, md);
                iy += 52;
            }
            GUI.EndScrollView();
            if (m.Modules.Count == 0) GUI.Label(new Rect(x, y + 6, w, 40), UITheme.Colored("Модулей нет. Откройте панель отвёрткой и вставьте модуль (печатаются в фабрикаторе экзокостюмов).", UITheme.Dim), theme.Small);
            if (modNote != null) GUI.Label(new Rect(x, r.yMax - 32, w, 22), UITheme.Colored(modNote, UITheme.NeonCyan), theme.Small);
            theme.EndCyber();
        }
    }
}
