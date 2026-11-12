using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The debug console after Barotrauma's DebugConsole (F3 or ~): a log, a command line with history (Up/Down) and
    /// Tab completion of commands, names and items, and the commands an admin or a tester needs — spawnitem, heal,
    /// revive, kill, control, teleport, explosion, fire, gas, fixitems, fixhulls, triggerevent, smite, bindkey...
    /// </summary>
    public partial class StationUI
    {
        class ConsoleCommand
        {
            public string Name, Args, Help;
            public Func<string[], string> Run;
            public int Complete;     // what the first argument completes to: 0 nothing, 1 crew, 2 items, 3 smites, 4 events
        }

        public bool ConsoleOpen;
        readonly List<KeyValuePair<string, Color>> consoleLog = new List<KeyValuePair<string, Color>>();
        readonly List<string> consoleHistory = new List<string>();
        int historyAt = -1;
        string consoleInput = "";
        bool focusConsole;
        Vector2 consoleScroll;
        Dictionary<string, ConsoleCommand> commands;
        readonly Dictionary<KeyCode, string> boundCommands = new Dictionary<KeyCode, string>();
        public bool DebugAi, ShowFps;

        static readonly Color ConInfo = new Color(0.78f, 0.86f, 0.92f), ConOk = new Color(0.45f, 1f, 0.6f), ConErr = new Color(1f, 0.45f, 0.4f), ConCmd = new Color(1f, 0.85f, 0.4f);

        public void ToggleConsole()
        {
            ConsoleOpen = !ConsoleOpen;
            focusConsole = ConsoleOpen;
            if (commands == null) RegisterCommands();
            if (consoleLog.Count == 0) ConLog("Консоль STARFORGE. help — список команд, Tab — дополнить, ↑↓ — история.", ConInfo);
        }

        void ConLog(string s, Color c)
        {
            foreach (string line in s.Split('\n')) consoleLog.Add(new KeyValuePair<string, Color>(line, c));
            while (consoleLog.Count > 400) consoleLog.RemoveAt(0);
            consoleScroll.y = float.MaxValue;
        }

        /// <summary>Runs one console line (also used by bound keys and tests). Returns the reply.</summary>
        public string RunCommand(string line)
        {
            if (commands == null) RegisterCommands();
            line = (line ?? "").Trim();
            if (line.Length == 0) return null;
            ConLog("> " + line, ConCmd);
            string[] parts = Split(line);
            ConsoleCommand cmd;
            if (!commands.TryGetValue(parts[0].ToLowerInvariant(), out cmd)) { ConLog("Нет такой команды: " + parts[0] + ". help — список.", ConErr); return null; }
            string[] args = new string[parts.Length - 1];
            Array.Copy(parts, 1, args, 0, args.Length);
            string res;
            try { res = cmd.Run(args); }
            catch (Exception e) { res = "!Ошибка: " + e.Message; }
            if (!string.IsNullOrEmpty(res)) ConLog(res.StartsWith("!") ? res.Substring(1) : res, res.StartsWith("!") ? ConErr : ConOk);
            return res;
        }

        static string[] Split(string line)
        {
            List<string> l = new List<string>();
            bool quote = false;
            System.Text.StringBuilder cur = new System.Text.StringBuilder();
            foreach (char ch in line)
            {
                if (ch == '"') { quote = !quote; continue; }
                if (ch == ' ' && !quote) { if (cur.Length > 0) { l.Add(cur.ToString()); cur.Length = 0; } continue; }
                cur.Append(ch);
            }
            if (cur.Length > 0) l.Add(cur.ToString());
            return l.ToArray();
        }

        static string Rest(string[] a, int from) { return from < a.Length ? string.Join(" ", a, from, a.Length - from) : ""; }

        void Cmd(string name, string args, string help, int complete, Func<string[], string> run)
        {
            commands[name] = new ConsoleCommand { Name = name, Args = args, Help = help, Run = run, Complete = complete };
        }

        void Alias(string alias, string of) { commands[alias] = commands[of]; }

        CrewMember Target(string[] a, int i) { return i < a.Length ? Sim.FindCrew(a[i]) : Sim.Player; }

        Vector2 Where(string[] a, int i)
        {
            string w = i < a.Length ? a[i].ToLowerInvariant() : "";
            if (w == "cursor" || w == "курсор") return game.MouseWorld();
            CrewMember c = w.Length > 0 && w != "me" ? Sim.FindCrew(w) : null;
            return c != null ? c.Position : game.MouseWorld();
        }

        public static ItemDef FindItemDef(string q)
        {
            if (string.IsNullOrEmpty(q)) return null;
            string l = q.ToLowerInvariant();
            ItemDef starts = null, contains = null;
            foreach (ItemDef d in ContentDB.Instance.Items)
            {
                if (d.type == q || d.name.ToLowerInvariant() == l) return d;
                if (starts == null && (d.type.EndsWith("/" + l) || d.name.ToLowerInvariant().StartsWith(l))) starts = d;
                if (contains == null && (d.name.ToLowerInvariant().Contains(l) || d.type.Contains(l))) contains = d;
            }
            return starts ?? contains;
        }

        void RegisterCommands()
        {
            commands = new Dictionary<string, ConsoleCommand>();
            Cmd("help", "[команда]", "список команд или справка по одной", 0, a =>
            {
                if (a.Length > 0) { ConsoleCommand c; return commands.TryGetValue(a[0].ToLowerInvariant(), out c) ? c.Name + " " + c.Args + " — " + c.Help : "!Нет такой команды."; }
                List<string> names = new List<string>();
                foreach (KeyValuePair<string, ConsoleCommand> kv in commands) if (kv.Key == kv.Value.Name) names.Add(kv.Value.Name + " " + kv.Value.Args + " — " + kv.Value.Help);
                names.Sort();
                ConLog(string.Join("\n", names.ToArray()), ConInfo);
                return null;
            });
            Cmd("clear", "", "очистить консоль", 0, a => { consoleLog.Clear(); return null; });
            Cmd("spawnitem", "<предмет> [cursor|inventory|имя]", "создать предмет (Barotrauma spawnitem)", 2, a =>
            {
                if (a.Length == 0) return "!Какой предмет? items <поиск> — найти.";
                string where = a.Length > 1 ? a[a.Length - 1].ToLowerInvariant() : "cursor";
                bool hasWhere = a.Length > 1 && (where == "cursor" || where == "inventory" || where == "inv" || where == "me" || Sim.FindCrew(where) != null);
                ItemDef d = FindItemDef(hasWhere ? Rest(a, 0).Substring(0, Rest(a, 0).Length - a[a.Length - 1].Length).Trim() : Rest(a, 0));
                if (d == null) return "!Не найден предмет.";
                if (!hasWhere) where = "cursor";
                ItemEntity e = Sim.SpawnItem(d, where == "cursor" ? game.MouseWorld() : Where(a, a.Length - 1), true);
                if (where == "inventory" || where == "inv" || where == "me") Sim.Give(Sim.Player, e);
                else if (where != "cursor") { CrewMember c = Sim.FindCrew(where); if (c != null) Sim.Give(c, e); }
                return "Создано: " + d.name + " (" + d.type + ")";
            });
            Alias("spawn", "spawnitem");
            Cmd("give", "<предмет>", "предмет сразу в руки", 2, a =>
            {
                ItemDef d = FindItemDef(Rest(a, 0));
                if (d == null) return "!Не найден предмет.";
                Sim.Give(Sim.Player, Sim.SpawnItem(d, Sim.Player.Position, true));
                return "В руках: " + d.name;
            });
            Cmd("reagent", "<реагент> [единиц]", "добавить реагент в ёмкость в руке (или в кровь, если руки пусты)", 0, a =>
            {
                if (a.Length == 0) return "!reagent <название> [единиц]";
                float amt = 10f;
                int last = a.Length - 1;
                bool num = float.TryParse(a[last], out amt);
                if (!num) amt = 10f;
                ReagentDef rd = Chem.Find(num ? Rest(a, 0).Substring(0, Rest(a, 0).Length - a[last].Length).Trim() : Rest(a, 0));
                if (rd == null) return "!Нет такого реагента. chems <поиск>";
                ItemEntity h = Sim.Player.HeldItem;
                ReagentHolder target = h != null ? StationSim.HolderOf(h) : StationSim.Blood(Sim.Player);
                if (target == null) return "!В руке не ёмкость.";
                target.LastReaction = null;
                float put = target.Add(rd.id, amt, AtmosGrid.T20C);
                return "+" + put.ToString("0.#") + " ед. " + rd.name + (target.LastReaction != null ? " — " + target.LastReaction : "");
            });
            Cmd("chems", "<поиск>", "найти реагенты BM", 0, a =>
            {
                string q = Rest(a, 0).ToLowerInvariant();
                List<string> l = new List<string>();
                foreach (ReactionDef x in Chem.Reactions)
                    foreach (ReagentAmount r in x.results)
                    {
                        ReagentDef rd = Chem.Get(r.id);
                        if (rd == null || (q.Length > 0 && !rd.name.ToLowerInvariant().Contains(q))) continue;
                        List<string> parts = new List<string>();
                        foreach (ReagentAmount n in x.required) { ReagentDef nd = Chem.Get(n.id); parts.Add(n.amount + " " + (nd != null ? nd.name : n.id)); }
                        l.Add(rd.name + " ← " + string.Join(" + ", parts.ToArray()) + (x.temp > 0f ? (x.cold ? " (холод " : " (нагрев ") + x.temp + " K)" : ""));
                        if (l.Count >= 25) break;
                    }
                return l.Count == 0 ? "!Ничего." : string.Join("\n", l.ToArray());
            });
            Cmd("traitor", "[имя|me]", "сделать агентом InteQ (BM traitor): цели и 20 телекристаллов", 1, a =>
            {
                CrewMember c = Target(a, 0);
                if (c == null) return "!Кто?";
                if (c.Antag != null) return "!" + c.Name + " уже агент.";
                Sim.MakeTraitor(c);
                return c.Name + " — агент InteQ: " + string.Join(" ", c.Antag.Objectives.ConvertAll(o => o.Text).ToArray());
            });
            Cmd("bloodsucker", "[имя|me]", "сделать кровососом (BM bloodsucker): Кормление, Маскарад, Вуаль, ранги в гробу", 1, a =>
            {
                CrewMember c = Target(a, 0);
                if (c == null) return "!Кто?";
                if (c.Antag != null) return "!" + c.Name + " уже антагонист.";
                if (Sim.MakeBloodsucker(c) == null) return "!Синтетик не может быть кровососом.";
                return c.Name + " — кровосос: " + string.Join(" ", c.Antag.Objectives.ConvertAll(o => o.Text).ToArray());
            });
            Cmd("objectives", "", "задания всех агентов", 0, a =>
            {
                List<string> l = new List<string>();
                foreach (CrewMember c in Sim.Crew)
                    if (c.Antag != null)
                        foreach (AntagObjective o in c.Antag.Objectives) l.Add(c.Name + ": " + (o.Done ? "[+] " : "[ ] ") + o.Text);
                return l.Count == 0 ? "!Агентов нет." : string.Join("\n", l.ToArray());
            });
            Cmd("tc", "<число>", "телекристаллы себе", 0, a => { if (Sim.Player.Antag == null) Sim.MakeTraitor(Sim.Player); int n = 20; if (a.Length > 0) int.TryParse(a[0], out n); Sim.Player.Antag.TC += n; return "ТК: " + Sim.Player.Antag.TC; });
            Cmd("items", "<поиск>", "найти предметы по имени или типу", 0, a =>
            {
                string q = Rest(a, 0).ToLowerInvariant();
                List<string> l = new List<string>();
                foreach (ItemDef d in ContentDB.Instance.Items)
                    if (q.Length == 0 || d.name.ToLowerInvariant().Contains(q) || d.type.Contains(q)) { l.Add(d.name + "  " + d.type); if (l.Count >= 25) break; }
                return l.Count == 0 ? "!Ничего." : string.Join("\n", l.ToArray());
            });
            Cmd("crew", "", "список экипажа с состоянием", 0, a =>
            {
                List<string> l = new List<string>();
                foreach (CrewMember c in Sim.Crew) l.Add(c.Name + " — " + c.JobName + (c.Dead ? " [мёртв]" : c.Critical ? " [крит]" : "") + (c.IsPlayer ? " [ВЫ]" : "") + "  урон " + Mathf.RoundToInt(c.Damage) + "  " + Sim.AreaName(c));
                return string.Join("\n", l.ToArray());
            });
            Cmd("heal", "[имя]", "полностью вылечить (BM rejuvenate)", 1, a => { CrewMember c = Target(a, 0); if (c == null) return "!Кто?"; Sim.Rejuvenate(c); return c.Name + " здоров(а)."; });
            Cmd("healme", "", "вылечить себя", 0, a => { Sim.Rejuvenate(Sim.Player); return "Вы здоровы."; });
            Cmd("revive", "[имя]", "оживить и вылечить", 1, a => { CrewMember c = Target(a, 0); if (c == null) return "!Кто?"; Sim.Rejuvenate(c); return c.Name + " снова жив(а)."; });
            Cmd("kill", "[имя]", "убить", 1, a => { CrewMember c = Target(a, 0); if (c == null) return "!Кто?"; Sim.Kill(c); return c.Name + " мёртв(а)."; });
            Cmd("killall", "", "убить всех ботов", 0, a => { int n = 0; foreach (CrewMember c in Sim.Crew) if (!c.IsPlayer && !c.Dead) { Sim.Kill(c); n++; } return "Убито: " + n; });
            Cmd("godmode", "", "режим бога", 0, a => { Sim.GodMode = !Sim.GodMode; return "Режим бога: " + (Sim.GodMode ? "вкл" : "выкл"); });
            Cmd("noclip", "", "сквозь стены", 0, a => { Sim.NoClip = !Sim.NoClip; return "No-clip: " + (Sim.NoClip ? "вкл" : "выкл"); });
            Cmd("fov", "", "туман войны: видно только то, что видит персонаж (вкл/выкл)", 0, a => { FogOfWar.Enabled = !FogOfWar.Enabled; PlayerPrefs.SetInt("sf.fov", FogOfWar.Enabled ? 1 : 0); PlayerPrefs.Save(); return "Туман войны: " + (FogOfWar.Enabled ? "вкл" : "выкл"); });
            Cmd("freecam", "", "админ-призрак, свободная камера (F5)", 0, a => { game.ToggleAGhost(); return "Призрак: " + (game.AGhost ? "вкл" : "выкл"); });
            Alias("aghost", "freecam");
            Cmd("control", "<имя>", "вселиться в персонажа (Barotrauma control)", 1, a => { string r = Sim.Possess(Sim.FindCrew(Rest(a, 0))); return r != null ? "!" + r : "Теперь вы — " + Sim.Player.Name + "."; });
            Cmd("teleport", "[имя|cursor|x y]", "телепорт себя к человеку, курсору или координатам", 1, a =>
            {
                Vector2 to;
                float x, y;
                if (a.Length >= 2 && float.TryParse(a[0], out x) && float.TryParse(a[1], out y)) to = new Vector2(x, y);
                else to = Where(a, 0) + (a.Length > 0 && a[0] != "cursor" ? new Vector2(0.8f, 0f) : Vector2.zero);
                Sim.Teleport(Sim.Player, to);
                return "Телепорт: " + to.x.ToString("0") + ", " + to.y.ToString("0");
            });
            Alias("tp", "teleport");
            Cmd("bring", "<имя>", "притянуть человека к себе (BM Get)", 1, a => { CrewMember c = Sim.FindCrew(Rest(a, 0)); if (c == null) return "!Кто?"; Sim.Teleport(c, Sim.Player.Position + new Vector2(0.8f, 0f)); return c.Name + " рядом."; });
            Cmd("fire", "[cursor|имя]", "поджечь (Barotrauma fire)", 1, a => { Vector2 w = Where(a, 0); int i = Sim.Map.Index(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y)); Sim.Atmos.AddGas(i, 20f, 0f, 0f, 20f, 300f); Sim.Atmos.Ignite(i, 800f); return "Пожар."; });
            Cmd("gas", "<o2|n2|co2|plasma> <моль> [cursor]", "выпустить газ", 0, a =>
            {
                if (a.Length < 2) return "!gas <o2|n2|co2|plasma> <моль>";
                float m; if (!float.TryParse(a[1], out m)) return "!Число молей?";
                Vector2 w = Where(a, 2);
                int i = Sim.Map.Index(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
                string g = a[0].ToLowerInvariant();
                Sim.Atmos.AddGas(i, g == "o2" ? m : 0f, g == "n2" ? m : 0f, g == "co2" ? m : 0f, g == "plasma" ? m : 0f, 293f);
                return "+" + m + " моль " + g;
            });
            Cmd("explosion", "[радиус] [сила 0-1] [cursor|имя]", "взрыв (Barotrauma explosion)", 0, a =>
            {
                int r = 3; float pw = 0.6f;
                if (a.Length > 0) int.TryParse(a[0], out r);
                if (a.Length > 1) float.TryParse(a[1].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out pw);
                Sim.Explosion(Where(a, 2), r, pw, pw > 0.3f, null);
                return "Бум (радиус " + r + ").";
            });
            Cmd("oxygen", "[all]", "вернуть нормальный воздух в отсек (или везде)", 0, a =>
            {
                int area = -1;
                if (a.Length == 0) { StationArea ar = Sim.Map.AreaAt(Sim.Player.Cell.x, Sim.Player.Cell.y); area = ar != null ? Array.IndexOf(Sim.Map.File.areas, ar) : -1; }
                return "Воздух восстановлен: " + Sim.FixAir(area) + " клеток.";
            });
            Alias("fixair", "oxygen");
            Cmd("power", "", "зарядить SMES и починить APC", 0, a => { foreach (Machine m in Sim.MachinesOf("smes")) m.Charge = m.Capacity; foreach (Machine m in Sim.MachinesOf("apc")) { m.Broken = false; m.Charge = m.Capacity; } Sim.UpdateAreaPower(); Sim.PowerDirty = true; return "Питание восстановлено."; });
            Cmd("fixitems", "", "починить все машины и свет (Barotrauma fixitems)", 0, a => { Sim.FixAll(); return "Всё починено."; });
            Alias("fixall", "fixitems");
            Cmd("fixhulls", "", "заделать все пробоины", 0, a => "Заделано пробоин: " + Sim.FixHulls());
            Cmd("triggerevent", "[номер|list]", "запустить событие", 4, a =>
            {
                if (a.Length == 0 || a[0] == "list")
                {
                    List<string> l = new List<string>();
                    for (int i = 0; i < StationSim.EventNames.Length; i++) l.Add(i + " " + StationSim.EventNames[i] + " — " + StationSim.EventTitles[i]);
                    return string.Join("\n", l.ToArray());
                }
                int n = Array.IndexOf(StationSim.EventNames, a[0].ToLowerInvariant());
                if (n < 0 && !int.TryParse(a[0], out n)) return "!Нет такого события.";
                n = Mathf.Clamp(n, 0, StationSim.EventNames.Length - 1);
                Vector2 w = game.MouseWorld();
                Sim.TriggerEvent(n, new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y)));
                return "Событие: " + StationSim.EventTitles[n];
            });
            Cmd("smite", "<имя> <наказание|list>", "наказание BM (молния, gib, бонк...)", 1, a =>
            {
                if (a.Length < 2 || a[1] == "list") return string.Join(", ", StationSim.SmiteIds);
                string r = Sim.Smite(Sim.FindCrew(a[0]), a[1].ToLowerInvariant());
                return r != null ? "!" + r : "Наказание применено.";
            });
            Cmd("giveaffliction", "<имя> <brute|burn|tox|oxy|bleed|fracture|stun|brain> <сила>", "нанести повреждение (Barotrauma)", 1, a =>
            {
                if (a.Length < 3) return "!giveaffliction <имя> <вид> <сила>";
                CrewMember c = Sim.FindCrew(a[0]); if (c == null) return "!Кто?";
                float v; if (!float.TryParse(a[2], out v)) return "!Сила?";
                switch (a[1].ToLowerInvariant())
                {
                    case "brute": c.Brute += v; break;
                    case "burn": c.Burn += v; break;
                    case "tox": c.Tox += v; break;
                    case "oxy": c.Oxy += v; break;
                    case "bleed": Sim.Wound(c, c.Zone ?? "chest", v / 10f); break;
                    case "fracture": Sim.BreakArm(c, 0); break;
                    case "stun": c.Stun = Mathf.Max(c.Stun, v); break;
                    case "brain": c.Organ[StationSim.Brain] = Mathf.Min(99f, c.Organ[StationSim.Brain] + v); break;
                    default: return "!Нет такого вида.";
                }
                return c.Name + ": " + a[1] + " " + v;
            });
            Cmd("cuff", "<имя>", "надеть наручники", 1, a => { CrewMember c = Sim.FindCrew(Rest(a, 0)); if (c == null) return "!Кто?"; c.Cuffed = true; return c.Name + " в наручниках."; });
            Cmd("uncuff", "<имя>", "снять наручники", 1, a => { CrewMember c = Target(a, 0); if (c == null) return "!Кто?"; c.Cuffed = false; c.EscortedBy = null; return c.Name + " свободен(на)."; });
            Cmd("wanted", "<имя>", "объявить в розыск", 1, a => { CrewMember c = Sim.FindCrew(Rest(a, 0)); if (c == null) return "!Кто?"; Sim.SetStatus(c, WantedStatus.Wanted, true, null); return c.Name + " в розыске."; });
            Cmd("say", "<имя> <текст>", "заставить сказать (BM forcesay)", 1, a => { CrewMember c = a.Length > 0 ? Sim.FindCrew(a[0]) : null; if (c == null) return "!Кто?"; Sim.Say(c, Rest(a, 1)); return null; });
            Cmd("narrate", "<текст>", "текст рассказчика всем (BM global narrate)", 0, a => { Sim.Announce(Rest(a, 0)); return null; });
            Cmd("timescale", "<x>", "скорость времени 0.5–6", 0, a => { float t; if (a.Length == 0 || !float.TryParse(a[0].Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out t)) return "!timescale <x>"; game.TimeScale = Mathf.Clamp(t, 0.5f, 6f); return "Скорость: " + game.TimeScale + "×"; });
            Cmd("alert", "<green|blue|red>", "код угрозы", 0, a => { string l = a.Length > 0 ? a[0].ToLowerInvariant() : ""; int i = l == "red" ? 2 : l == "blue" ? 1 : 0; Sim.SetAlert((AlertLevel)i, null); return "Код: " + Sim.AlertName; });
            Cmd("mail", "[me]", "почта: письма всем и доставка ящика (me — письмо себе)", 0, a =>
            {
                if (a.Length > 0 && a[0] == "me") { MailPattern mp = Sim.ChooseMailPattern(Sim.Player); if (mp != null) Sim.QueueMail(Sim.Player, mp); }
                else Sim.MailFire();
                Machine crate = Sim.DeliverMailCrate();
                return crate != null ? "Почтовый ящик доставлен на склад карго." : "Писем нет.";
            });
            Cmd("money", "<сумма>", "кредиты себе", 0, a => { int n = 1000; if (a.Length > 0) int.TryParse(a[0], out n); Sim.Player.Credits += n; return "+" + n + " кр."; });
            Cmd("research", "<очки|all>", "очки РНД или изучить всё", 0, a =>
            {
                if (a.Length > 0 && a[0] == "all") { Sim.ResearchPoints += 10000000f; foreach (TechNode n in ContentDB.Instance.Nodes) Sim.Research(n, null); return "Изучено всё."; }
                float p = 20000f; if (a.Length > 0) float.TryParse(a[0], out p);
                Sim.ResearchPoints += p; return "+" + p + " очков РНД.";
            });
            Cmd("vv", "<имя|me|sim>", "View Variables", 1, a => { object o = a.Length == 0 || a[0] == "me" ? (object)Sim.Player : a[0] == "sim" ? (object)Sim : (object)Sim.FindCrew(Rest(a, 0)); if (o == null) return "!Кто?"; ViewVariables(o); return null; });
            Cmd("thunderhome", "", "в тестовую комнату администратора", 0, a => { TeleportToThunderHome(); return null; });
            Cmd("level", "<centcom|tdome_admin|tdome_one|tdome_two|arena|lavaland|xenoarch>", "на изолированный уровень", 1, a => { TeleportToLevel(a[0], a[0]); return null; });
            Cmd("sectors", "", "что в секторах космоса в эту смену", 0, a =>
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                foreach (StationSector s in Sim.Map.File.sectors) if (s.kind == "space") sb.Append(s.name).Append(": ").Append(Sim.SectorDesc(s)).Append('\n');
                return sb.ToString().TrimEnd();
            });
            Cmd("shuttle", "<call|recall>", "эвакуационный шаттл", 0, a => a.Length > 0 && a[0] == "recall" ? Sim.RecallShuttle(null) : Sim.CallShuttle(null, "админ"));
            Cmd("invis", "", "невидимость админа (F8)", 0, a => { Sim.AdminInvisible = !Sim.AdminInvisible; return "Невидимость: " + (Sim.AdminInvisible ? "вкл" : "выкл"); });
            Cmd("buildmode", "[0-5]", "режим строительства (F7): 0 базовый, 1 спавн, 2 взрыв, 3 наказание, 4 VV, 5 телепорт", 0, a =>
            {
                int m = 0;
                if (a.Length > 0 && int.TryParse(a[0], out m)) { BuildMode = Mathf.Clamp(m, 0, BuildModeNames.Length - 1); }
                else BuildMode = BuildMode < 0 ? 0 : -1;
                return BuildMode < 0 ? "Buildmode выкл." : "Buildmode: " + BuildModeNames[BuildMode];
            });
            Cmd("debugai", "", "подписи целей ботов над головами", 0, a => { DebugAi = !DebugAi; return "debugai: " + (DebugAi ? "вкл" : "выкл"); });
            Cmd("lighting", "[on|off]", "освещение", 0, a => { game.Renderer.LightingEnabled = a.Length > 0 ? a[0] == "on" : !game.Renderer.LightingEnabled; return "Освещение: " + (game.Renderer.LightingEnabled ? "вкл" : "выкл"); });
            Cmd("togglehud", "", "минимальный HUD (F12)", 0, a => { MinimalHud = !MinimalHud; return "HUD: " + (MinimalHud ? "минимальный" : "полный"); });
            Cmd("disablecrewai", "", "боты замирают", 0, a => { Sim.CrewAiDisabled = true; return "Экипаж замер."; });
            Cmd("enablecrewai", "", "боты снова думают", 0, a => { Sim.CrewAiDisabled = false; return "Экипаж снова работает."; });
            Cmd("breakwall", "[cursor]", "обрушить стену под курсором", 0, a => { Vector2 w = game.MouseWorld(); Sim.BreakWall(new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y)), Sim.Player, true); return null; });
            Cmd("fps", "", "счётчик кадров", 0, a => { ShowFps = !ShowFps; return null; });
            Cmd("screenshot", "", "скриншот (F2)", 0, a => TakeScreenshot());
            Cmd("bindkey", "<клавиша> <команда>", "повесить команду на клавишу (Barotrauma bindkey)", 0, a =>
            {
                if (a.Length < 2) return "!bindkey <клавиша> <команда>";
                KeyCode k;
                try { k = (KeyCode)Enum.Parse(typeof(KeyCode), a[0], true); } catch (Exception) { return "!Нет такой клавиши: " + a[0]; }
                boundCommands[k] = Rest(a, 1);
                return a[0].ToUpper() + " → " + Rest(a, 1);
            });
            Cmd("unbindkey", "<клавиша>", "снять команду с клавиши", 0, a => { KeyCode k; try { k = (KeyCode)Enum.Parse(typeof(KeyCode), a.Length > 0 ? a[0] : "", true); } catch (Exception) { return "!Нет такой клавиши."; } boundCommands.Remove(k); return "Снято."; });
        }

        /// <summary>Bound keys (bindkey) fire their command when pressed outside text fields.</summary>
        void RunBoundKeys()
        {
            if (boundCommands.Count == 0 || Typing || ConsoleOpen) return;
            foreach (KeyValuePair<KeyCode, string> kv in new List<KeyValuePair<KeyCode, string>>(boundCommands))
                if (Input.GetKeyDown(kv.Key)) RunCommand(kv.Value);
        }

        List<string> Completions(string input)
        {
            List<string> res = new List<string>();
            string[] p = Split(input);
            bool newWord = input.EndsWith(" ");
            if (p.Length == 0 || (p.Length == 1 && !newWord))
            {
                string q = p.Length == 0 ? "" : p[0].ToLowerInvariant();
                foreach (string k in commands.Keys) if (k.StartsWith(q)) res.Add(k + " ");
                res.Sort();
                return res;
            }
            ConsoleCommand cmd;
            if (!commands.TryGetValue(p[0].ToLowerInvariant(), out cmd)) return res;
            string head = p[0] + " ";
            string word = newWord ? "" : Rest(p, 1).ToLowerInvariant();
            switch (cmd.Complete)
            {
                case 1: foreach (CrewMember c in Sim.Crew) if (c.Name.ToLowerInvariant().StartsWith(word) || c.FirstName.ToLowerInvariant().StartsWith(word)) res.Add(head + "\"" + c.Name + "\" "); break;
                case 2: foreach (ItemDef d in ContentDB.Instance.Items) if (word.Length >= 2 && d.name.ToLowerInvariant().StartsWith(word)) { res.Add(head + d.name); if (res.Count > 12) break; } break;
                case 4: foreach (string e in StationSim.EventNames) if (e.StartsWith(word)) res.Add(head + e); break;
            }
            return res;
        }

        void DrawConsole()
        {
            Rect r = new Rect(10, 10, Mathf.Min(W - 20, 980), Mathf.Min(H * 0.48f, 460));
            theme.Fill(r, new Color(0.01f, 0.02f, 0.035f, 0.93f));
            theme.Fill(new Rect(r.x, r.yMax - 1, r.width, 1), new Color(1f, 0.72f, 0.26f, 0.8f));
            theme.Fill(new Rect(r.x, r.y, 3, r.height), new Color(1f, 0.72f, 0.26f, 0.8f));
            Block(r);
            GUI.Label(new Rect(r.x + 12, r.y + 6, r.width - 24, 18), UITheme.Colored("КОНСОЛЬ  ·  F3 / ~ закрыть  ·  help — команды  ·  Tab — дополнить  ·  ↑↓ — история", UITheme.Dim), theme.Small);
            Rect view = new Rect(r.x + 10, r.y + 28, r.width - 20, r.height - 66);
            float lh = 19f;
            consoleScroll = GUI.BeginScrollView(view, consoleScroll, new Rect(0, 0, view.width - 20, Mathf.Max(view.height, consoleLog.Count * lh)));
            GUIStyle mono = ConStyle();
            for (int i = 0; i < consoleLog.Count; i++)
                GUI.Label(new Rect(2, i * lh, view.width - 24, lh), UITheme.Colored(consoleLog[i].Key, consoleLog[i].Value), mono);
            GUI.EndScrollView();

            Event e = Event.current;
            Rect input = new Rect(r.x + 10, r.yMax - 34, r.width - 20, 26);
            if (e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "console")
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    string line = consoleInput;
                    consoleInput = "";
                    if (line.Trim().Length > 0) { consoleHistory.Add(line); historyAt = -1; RunCommand(line); }
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Tab)
                {
                    List<string> c = Completions(consoleInput);
                    if (c.Count == 1) consoleInput = c[0];
                    else if (c.Count > 1) ConLog(string.Join("   ", c.ToArray()), ConInfo);
                    e.Use();
                    focusConsole = true;
                }
                else if (e.keyCode == KeyCode.UpArrow && consoleHistory.Count > 0)
                {
                    historyAt = historyAt < 0 ? consoleHistory.Count - 1 : Mathf.Max(0, historyAt - 1);
                    consoleInput = consoleHistory[historyAt];
                    e.Use();
                }
                else if (e.keyCode == KeyCode.DownArrow && historyAt >= 0)
                {
                    historyAt++;
                    consoleInput = historyAt < consoleHistory.Count ? consoleHistory[historyAt] : "";
                    if (historyAt >= consoleHistory.Count) historyAt = -1;
                    e.Use();
                }
                else if (e.keyCode == KeyCode.BackQuote || e.keyCode == KeyCode.F3 || e.keyCode == KeyCode.Escape) { ConsoleOpen = false; e.Use(); return; }
            }
            GUI.Label(new Rect(input.x, input.y + 3, 16, 20), UITheme.Colored(">", new Color(1f, 0.72f, 0.26f)), theme.Label);
            GUI.SetNextControlName("console");
            consoleInput = GUI.TextField(new Rect(input.x + 16, input.y, input.width - 16, input.height), consoleInput, 300, theme.Field);
            if (focusConsole) { GUI.FocusControl("console"); focusConsole = false; }
            // A hint of what Tab would give, under the line.
            if (consoleInput.Length > 0 && commands != null)
            {
                List<string> c = Completions(consoleInput);
                ConsoleCommand cmd;
                string[] p = Split(consoleInput);
                string hint = p.Length > 0 && commands.TryGetValue(p[0].ToLowerInvariant(), out cmd) ? cmd.Name + " " + cmd.Args + " — " + cmd.Help : c.Count > 0 ? string.Join("  ", c.GetRange(0, Mathf.Min(6, c.Count)).ToArray()) : "";
                GUI.Label(new Rect(input.x, r.yMax + 2, input.width, 18), UITheme.Colored(hint, UITheme.Dim), theme.Small);
            }
        }
    }
}
