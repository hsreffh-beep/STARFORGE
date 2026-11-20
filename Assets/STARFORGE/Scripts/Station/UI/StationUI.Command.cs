using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The command panel (O): pick one or many people (Ctrl or the checkboxes, "whole department"), give an order
    /// from Barotrauma's set, hand out a board task, or set RimWorld-style work priorities per person.
    /// "Go to" waits for a click on the map.
    /// </summary>
    public partial class StationUI
    {
        readonly List<CrewMember> cmdSelected = new List<CrewMember>();
        Vector2 cmdScroll, cmdTaskScroll;
        int cmdPendingGoTo = -1;
        bool cmdShowWork;

        List<CrewMember> Subordinates(StationSim sim)
        {
            CrewMember me = sim.Player;
            bool captain = me.Job != null && me.Job.id == "captain";
            List<CrewMember> l = sim.Crew.FindAll(c => !c.IsPlayer && !c.Dead &&
                (captain || (me.Job != null && me.Job.head && c.Department == me.Department) || (c.IsSilicon && me.Department == "robotics") || c.OpinionOf(me) >= 25f));
            l.Sort((a, b) => a.Department != b.Department ? string.Compare(a.Department, b.Department, System.StringComparison.Ordinal) : string.Compare(a.Name, b.Name, System.StringComparison.Ordinal));
            return l;
        }

        public void DemoCommand(CrewMember c)
        {
            showOrders = c != null;
            orderTarget = c;
            cmdShowWork = c != null;
        }

        /// <summary>The world click that finishes a "go to" order. Returns true when it was used.</summary>
        public bool TryCommandPick(Int2 cell)
        {
            if (cmdPendingGoTo < 0) return false;
            cmdPendingGoTo = -1;
            int n = Sim.Command(Sim.Player, cmdSelected, 2, cell);
            Toast(n > 0 ? "Приказ «идти в точку» принят: " + n + "." : "Никто не может туда пройти.");
            Sim.Effect("anim:fx_point", new Vector2(cell.x + 0.5f, cell.y + 1.05f), Vector2.zero, Color.white, 1.5f);
            return true;
        }

        void DrawOrders(StationSim sim)
        {
            if (cmdPendingGoTo >= 0)
            {
                GUI.Label(new Rect(0, 120, W, 26), UITheme.Colored("Кликните по карте, куда идти (" + cmdSelected.Count + " чел.). ПКМ — отмена.", UITheme.Gold), new GUIStyle(theme.H2) { alignment = TextAnchor.MiddleCenter });
                if (Event.current.type == EventType.MouseDown && Event.current.button == 1) { cmdPendingGoTo = -1; Event.current.Use(); }
                return;
            }
            CrewMember me = sim.Player;
            if (orderTarget != null) { cmdSelected.Clear(); cmdSelected.Add(orderTarget); orderTarget = null; }
            cmdSelected.RemoveAll(c => c.Dead);
            Rect r = new Rect((W - 980) * 0.5f, 90, 980, Mathf.Min(H - 200, 600));
            r = Movable("command0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Командование  ·  O", UITheme.Gold);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { showOrders = false; return; }
            List<CrewMember> subs = Subordinates(sim);

            // Left: people, with what they do now and how they are.
            Rect list = new Rect(r.x + 10, r.y + 76, 420, r.height - 86);
            if (GUI.Button(new Rect(r.x + 10, r.y + 44, 100, 26), "Все", theme.Button)) { cmdSelected.Clear(); cmdSelected.AddRange(subs); }
            if (GUI.Button(new Rect(r.x + 114, r.y + 44, 100, 26), "Никого", theme.Button)) cmdSelected.Clear();
            if (GUI.Button(new Rect(r.x + 218, r.y + 44, 212, 26), "Мой отдел", theme.Button)) { cmdSelected.Clear(); cmdSelected.AddRange(subs.FindAll(c => c.Department == me.Department)); }
            cmdScroll = GUI.BeginScrollView(list, cmdScroll, new Rect(0, 0, list.width - 20, Mathf.Max(list.height, subs.Count * 40)));
            float y = 0f;
            if (subs.Count == 0) GUI.Label(new Rect(4, 4, list.width - 30, 60), UITheme.Colored("Вас никто не слушает: приказывать могут главы отделов и капитан, а также те, кто вам доверяет (доверие 25+).", UITheme.Dim), LeftSmall());
            foreach (CrewMember c in subs)
            {
                bool sel = cmdSelected.Contains(c);
                Rect row = new Rect(0, y, list.width - 22, 38);
                DepartmentInfo d = CrewCatalog.Department(c.Department);
                theme.Fill(row, sel ? new Color(d.Color.r * 0.25f, d.Color.g * 0.25f, d.Color.b * 0.25f, 0.9f) : new Color(0.04f, 0.06f, 0.09f, 0.7f));
                theme.Fill(new Rect(row.x, row.y, 3, row.height), d.Color);
                Sprite[] f = CharacterSprites.ForCrew(c);
                if (f != null && f.Length > 0) theme.Sprite(new Rect(row.x + 6, row.y + 2, 34, 34), f[0]);
                GUI.Label(new Rect(row.x + 44, row.y + 1, 230, 18), (sel ? "<b>" : "") + c.Name + (sel ? "</b>" : "") + "  " + UITheme.Colored(c.JobName, d.Color), ConStyle());
                string doing = c.Order != null || c.Obj.FromOrder ? UITheme.Colored("приказ: " + c.Obj.Text, UITheme.Gold) : UITheme.Colored(c.ActivityText, UITheme.Dim);
                GUI.Label(new Rect(row.x + 44, row.y + 18, 260, 18), doing, ConStyle());
                theme.Bar(new Rect(row.xMax - 90, row.y + 8, 80, 6), Mathf.Clamp01(c.Health / 100f), c.Critical ? UITheme.Red : UITheme.Green);
                GUI.Label(new Rect(row.xMax - 90, row.y + 16, 80, 18), UITheme.Colored(sim.WouldObey(me, c) ? "слушается" : "не обязан(а)", sim.WouldObey(me, c) ? UITheme.Teal : UITheme.Dim), Mini(theme.Right));
                if (GUI.Button(row, "", GUIStyle.none))
                {
                    if (Event.current.control || Event.current.shift) { if (sel) cmdSelected.Remove(c); else cmdSelected.Add(c); }
                    else { cmdSelected.Clear(); cmdSelected.Add(c); }
                    game.Sound.Click();
                }
                y += 40f;
            }
            GUI.EndScrollView();

            // Right: orders, then the board or the work priorities.
            float x = r.x + 444, w = r.xMax - x - 12;
            y = r.y + 44;
            GUI.Label(new Rect(x, y, w, 20), cmdSelected.Count == 0 ? UITheme.Colored("Выберите людей слева (Ctrl — несколько).", UITheme.Dim) : "Приказ для: <b>" + (cmdSelected.Count == 1 ? cmdSelected[0].Name : cmdSelected.Count + " чел.") + "</b>", theme.Label);
            y += 26;
            GUI.enabled = cmdSelected.Count > 0;
            string hint = null;
            for (int i = 0; i < StationSim.CommandNames.Length; i++)
            {
                Rect b = new Rect(x + (i % 2) * (w / 2f), y + (i / 2) * 32, w / 2f - 4, 28);
                if (b.Contains(Event.current.mousePosition)) hint = StationSim.CommandHints[i];
                if (!GUI.Button(b, StationSim.CommandNames[i], i == 9 ? theme.ButtonDanger : i == 2 ? theme.ButtonPrimary : theme.Button)) continue;
                if (i == 2) { cmdPendingGoTo = 2; showOrders = false; return; }
                int n = sim.Command(me, cmdSelected, i, me.Cell);
                Toast(n > 0 ? "«" + StationSim.CommandNames[i] + "»: приняли " + n + " из " + cmdSelected.Count + "." : "Приказ никто не выполнил.");
            }
            GUI.enabled = true;
            y += ((StationSim.CommandNames.Length + 1) / 2) * 32 + 2;
            GUI.Label(new Rect(x, y, w, 18), UITheme.Colored(hint ?? "", UITheme.Dim), ConStyle());
            y += 22;
            if (GUI.Button(new Rect(x, y, w / 2f - 4, 26), "Задачи отдела", !cmdShowWork ? theme.TabActive : theme.Tab)) cmdShowWork = false;
            if (GUI.Button(new Rect(x + w / 2f, y, w / 2f - 4, 26), "Приоритеты работ", cmdShowWork ? theme.TabActive : theme.Tab)) cmdShowWork = true;
            y += 32;
            Rect rest = new Rect(x, y, w, r.yMax - y - 10);
            if (cmdShowWork) DrawWorkPriorities(rest); else DrawBoard(sim, rest);
        }

        void DrawBoard(StationSim sim, Rect rest)
        {
            List<StationTask> open = sim.Tasks.FindAll(t => !t.Done && (cmdSelected.Count == 0 || cmdSelected.Exists(c => sim.CanDoTask(c, t))));
            open.Sort((a, b) => b.Priority.CompareTo(a.Priority));
            cmdTaskScroll = GUI.BeginScrollView(rest, cmdTaskScroll, new Rect(0, 0, rest.width - 20, Mathf.Max(rest.height, open.Count * 30)));
            float y = 0;
            if (open.Count == 0) GUI.Label(new Rect(4, 4, rest.width - 30, 20), UITheme.Colored("Для выбранных задач нет.", UITheme.Dim), ConStyle());
            foreach (StationTask t in open)
            {
                string who = t.Assignee != null ? UITheme.Colored("  → " + t.Assignee.FirstName, UITheme.Teal) : "";
                if (GUI.Button(new Rect(0, y, rest.width - 22, 28), StationSim.TaskName(t.Kind) + " — " + UITheme.Colored(t.Text, UITheme.Dim) + who, theme.ButtonGhost) && cmdSelected.Count > 0)
                {
                    CrewMember c = cmdSelected.Find(x => sim.CanDoTask(x, t)) ?? cmdSelected[0];
                    Toast(sim.GiveOrder(sim.Player, c, 3, t) ? c.FirstName + ": " + StationSim.TaskName(t.Kind).ToLower() + "." : c.FirstName + " отказывается.");
                }
                y += 30;
            }
            GUI.EndScrollView();
        }

        /// <summary>RimWorld work tab for the selected people: click cycles «по отделу» → 1 → 2 → 3 → 4 → off.</summary>
        void DrawWorkPriorities(Rect rest)
        {
            if (cmdSelected.Count == 0) { GUI.Label(new Rect(rest.x, rest.y, rest.width, 40), UITheme.Colored("Выберите людей, чтобы настроить, за какую работу они берутся первыми.", UITheme.Dim), LeftSmall()); return; }
            CrewMember first = cmdSelected[0];
            int kinds = StationSim.WorkNames.Length;
            float colW = rest.width / 2f;
            for (int k = 0; k < kinds; k++)
            {
                Rect row = new Rect(rest.x + (k % 2) * colW, rest.y + (k / 2) * 30, colW - 6, 26);
                if (row.yMax > rest.yMax) break;
                GUI.Label(new Rect(row.x, row.y, row.width - 90, row.height), StationSim.WorkNames[k], ConStyle());
                int p = StationSim.WorkPriority(first, (TaskKind)k);
                bool can = Sim.CanDoTask(first, new StationTask { Kind = (TaskKind)k, Dept = first.Department });
                string label = p < 0 ? (can ? "отдел" : "—") : p == 0 ? "выкл" : p.ToString();
                Color col = p == 0 ? UITheme.Red : p == 1 ? UITheme.Green : p > 0 ? UITheme.Amber : UITheme.Dim;
                if (GUI.Button(new Rect(row.xMax - 86, row.y, 84, row.height), UITheme.Colored(label, col), theme.Button))
                {
                    int next = p < 0 ? 1 : p == 4 ? 0 : p == 0 ? -1 : p + 1;
                    foreach (CrewMember c in cmdSelected) StationSim.SetWorkPriority(c, (TaskKind)k, next);
                    game.Sound.Click();
                }
            }
            GUI.Label(new Rect(rest.x, rest.yMax - 36, rest.width, 34), UITheme.Colored("1 — браться первым делом, 4 — в последнюю очередь, «выкл» — никогда; цифра даёт и работу чужого отдела.", UITheme.Dim), LeftSmall());
        }
    }
}
