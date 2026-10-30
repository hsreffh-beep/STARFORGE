using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Machine windows: lathes and exofab, R&D console, security records, crew monitor, cargo, comms, engine, APC, vending.</summary>
    public partial class StationUI
    {
        int machineTab;
        Vector2 machineScroll;
        string search = "";
        string category = "";
        CrewMember selectedRecord;
        static readonly string[] Mats = { "iron", "glass", "silver", "gold", "plasma", "titanium", "uranium", "diamond", "bluespace", "plastic" };
        static readonly string[] MatNames = { "Железо", "Стекло", "Серебро", "Золото", "Плазма", "Титан", "Уран", "Алмаз", "Блюспейс", "Пластик" };

        static string MatName(string id)
        {
            int i = System.Array.IndexOf(Mats, id);
            return i >= 0 ? MatNames[i] : id;
        }

        bool HasAccess(int access) { return Sim.Player.Access.Has(access) || Sim.GodMode; }

        void DrawMachine(Machine m)
        {
            if ((m.Center - Sim.Player.Position).magnitude > 2.6f) { openMachine = null; return; }
            Rect r = new Rect((W - 780) * 0.5f, 70, 780, Mathf.Min(H - 150, 600));
            DepartmentInfo dep = CrewCatalog.Department(string.IsNullOrEmpty(m.Dept) ? "science" : m.Dept);
            theme.Panel(r, m.Name, dep.Color);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openMachine = null; return; }
            Rect b = new Rect(r.x + 12, r.y + 44, r.width - 24, r.height - 56);
            if (!Sim.AreaPowered(m.Area) && m.Cls != "apc" && m.Cls != "smes" && m.Cls != "supermatter" && m.Cls != "emitter")
            {
                GUI.Label(new Rect(b.x, b.y, b.width, 40), UITheme.Colored("Нет питания. Проверьте APC этой зоны или двигатель станции.", UITheme.Amber), theme.Label);
                return;
            }
            switch (m.Cls)
            {
                case "protolathe": case "autolathe": case "imprinter": case "mechfab": DrawLathe(m, b); break;
                case "rnd_console": case "rd_server": case "analyzer": DrawResearch(m, b); break;
                case "security_records": case "camera_console": DrawSecurity(b); break;
                case "crew_monitor": case "med_records": DrawCrewMonitor(b); break;
                case "cargo": DrawCargo(b); break;
                case "comms": DrawComms(b); break;
                case "supermatter": case "emitter": case "power_monitor": case "smes": case "generator": DrawEngine(m, b); break;
                case "apc": DrawApc(m, b); break;
                case "air_alarm": case "atmos_console": case "canister": DrawAtmos(m, b); break;
                case "vending": DrawVending(m, b); break;
                case "robotics": case "mech_console": DrawRoboticsConsole(b); break;
                default:
                    GUI.Label(new Rect(b.x, b.y, b.width, 60), UITheme.Colored(MachineDescription(m), UITheme.Dim), theme.Label);
                    break;
            }
        }

        static string MachineDescription(Machine m)
        {
            switch (m.Cls)
            {
                case "recharge_station": return "Зарядная станция киборгов. Киборги сами приходят сюда при низком заряде.";
                case "mech_bay": return "Порт зарядки мехов.";
                case "closet": return "Шкаф. Содержимое в этой версии лежит на полу рядом.";
                case "hydro_tray": return "Гидропонный лоток. Ботаники выращивают урожай для кухни.";
                case "microwave": case "grill": return "Кухонное оборудование. Повара готовят еду для столовой.";
                default: return "Машина работает.";
            }
        }

        // ------------------------------------------------------------ lathes

        static readonly Dictionary<string, string> CategoriesRu = new Dictionary<string, string>
        {
            { "initial", "Базовые" }, { "Equipment", "Снаряжение" }, { "Ammo", "Боеприпасы" }, { "Medical Designs", "Медицина" },
            { "Tool Designs", "Инструменты" }, { "Stock Parts", "Детали машин" }, { "hacked", "Взломанные" }, { "Misc. Machinery", "Прочие машины" },
            { "Misc", "Разное" }, { "Computer Boards", "Платы консолей" }, { "Exosuit Equipment", "Оборудование мехов" },
            { "MODsuit Modules", "Модули MODsuit" }, { "Cyborg Upgrade Modules", "Улучшения киборгов" }, { "Weapons", "Оружие" },
            { "Computer Parts", "Компьютерные детали" }, { "AI Modules", "Модули ИИ" }, { "Exosuit Modules", "Модули мехов" },
            { "Medical Machinery", "Медицинские машины" }, { "Cybernetics", "Кибернетика" }, { "Implants", "Импланты" },
            { "Research Machinery", "Научные машины" }, { "Mining Designs", "Шахтёрское" }, { "Bluespace Designs", "Блюспейс" },
            { "Electronics", "Электроника" }, { "Imported", "Импортные" }, { "MODsuit Chassis", "Каркасы MODsuit" },
            { "Engineering Machinery", "Инженерные машины" }, { "IPC Organs", "Органы КПБ" }, { "Subspace Telecomms", "Телекоммуникации" },
            { "Teleportation Machinery", "Телепортация" }, { "Prosthetics", "Протезы" }, { "Cyborg", "Киборг" }, { "Organic Designs", "Органика" },
            { "Power Armor", "Силовая броня" }, { "Exosuit Ammunition", "Боеприпасы мехов" }, { "Power Designs", "Энергетика" },
            { "Firing Pins", "Ударники" }, { "Shuttle Machinery", "Оборудование шаттлов" }, { "Hydroponics Machinery", "Гидропоника" },
            { "Firefighter", "Пожарный мех" },
        };

        static string CategoryName(string c)
        {
            string ru;
            return CategoriesRu.TryGetValue(c, out ru) ? ru : c;   // mech names (Ripley, Gygax...) stay as they are
        }

        void DrawLathe(Machine m, Rect b)
        {
            List<DesignDef> designs = Sim.DesignsFor(m);
            bool fab = m.Cls == "mechfab";
            string[] tabs = fab ? new[] { "Печать", "Сборка" } : new[] { "Печать" };
            for (int i = 0; i < tabs.Length; i++)
                if (GUI.Button(new Rect(b.x + i * 120, b.y, 114, 26), tabs[i], machineTab == i ? theme.TabActive : theme.Tab)) machineTab = i;
            float mx = b.xMax - 300;
            GUI.Label(new Rect(mx, b.y + 2, 300, 20), UITheme.Colored("Рудный силос", UITheme.Dim), theme.Right);
            float ty = b.y + 32;
            string mats = "";
            for (int i = 0; i < Mats.Length; i++)
            {
                int v;
                Sim.Silo.TryGetValue(Mats[i], out v);
                mats += MatNames[i] + " " + (v / 2000) + "   ";
            }
            GUI.Label(new Rect(b.x, ty, b.width, 18), UITheme.Colored(mats + "(листов)", UITheme.Dim), theme.Small);
            ty += 22;
            ItemEntity held = Sim.Player.HeldItem;
            if (held != null && held.Def.kind == "sheet" && GUI.Button(new Rect(b.xMax - 230, b.y, 230, 26), "Загрузить: " + held.Def.name, theme.ButtonPrimary))
                if (Sim.InsertSheets(held)) Toast("Материал добавлен в силос.");

            if (machineTab == 1 && fab) { DrawAssembly(m, new Rect(b.x, ty, b.width, b.yMax - ty)); return; }

            Rect cats = new Rect(b.x, ty, 170, b.yMax - ty - 70);
            List<string> categories = new List<string>();
            foreach (DesignDef d in designs) if (!categories.Contains(d.category)) categories.Add(d.category);
            categories.Sort();
            if (GUI.Button(new Rect(cats.x, cats.y, 166, 24), "Все (" + designs.Count + ")", category == "" ? theme.TabActive : theme.Tab)) category = "";
            float cy = cats.y + 26;
            foreach (string c in categories)
            {
                if (cy > cats.yMax - 24) break;
                if (GUI.Button(new Rect(cats.x, cy, 166, 24), CategoryName(c), category == c ? theme.TabActive : theme.Tab)) category = c;
                cy += 26;
            }
            Rect listR = new Rect(b.x + 180, ty, b.width - 180, b.yMax - ty - 70);
            search = GUI.TextField(new Rect(listR.x, listR.y, listR.width, 26), search, 40, theme.Field);
            List<DesignDef> shown = designs.FindAll(d => (category == "" || d.category == category) && (search.Length == 0 || d.name.ToLower().Contains(search.ToLower())));
            Rect view = new Rect(listR.x, listR.y + 30, listR.width, listR.height - 30);
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, shown.Count * 44));
            float y = 0;
            foreach (DesignDef d in shown)
            {
                ItemDef item = ContentDB.Instance.Item(d.path);
                Rect row = new Rect(0, y, view.width - 22, 40);
                theme.Fill(row, new Color(1f, 1f, 1f, 0.025f));
                theme.Sprite(new Rect(row.x + 4, row.y + 4, 32, 32), ContentDB.Instance.ItemSprite(item));
                GUI.Label(new Rect(row.x + 42, row.y + 2, row.width - 160, 18), d.name, theme.Small);
                string cost = "";
                foreach (MaterialAmount a in d.materials)
                {
                    int have;
                    Sim.Silo.TryGetValue(a.id, out have);
                    cost += UITheme.Colored(MatName(a.id) + " " + (a.amount / 2000f).ToString("0.#"), have >= a.amount ? UITheme.Dim : UITheme.Red) + "  ";
                }
                GUI.Label(new Rect(row.x + 42, row.y + 20, row.width - 160, 18), cost, theme.Small);
                GUI.enabled = Sim.CanAfford(d) && m.Queue.Count < 8;
                if (GUI.Button(new Rect(row.xMax - 108, row.y + 6, 100, 28), "Печать", theme.Button))
                {
                    string err = Sim.Fabricate(m, d, Sim.Player);
                    Toast(err ?? "В очереди: " + d.name);
                }
                GUI.enabled = true;
                y += 44;
            }
            GUI.EndScrollView();
            Rect q = new Rect(b.x, b.yMax - 62, b.width, 58);
            theme.BoxLight(q);
            GUI.Label(new Rect(q.x + 10, q.y + 6, 200, 18), "<b>Очередь</b> " + m.Queue.Count + "/8", theme.Small);
            float qx = q.x + 10;
            for (int i = 0; i < m.Queue.Count; i++)
            {
                FabJob j = m.Queue[i];
                Rect s = new Rect(qx + i * 92, q.y + 26, 86, 26);
                theme.Bar(new Rect(s.x, s.yMax - 4, s.width, 4), i == 0 ? 1f - j.Time / j.Total : 0f, UITheme.Teal);
                GUI.Label(new Rect(s.x, s.y, s.width, 20), UITheme.Colored(j.Design.name, UITheme.Dim), Mini(theme.Small));
            }
            if (designs.Count == 0) GUI.Label(new Rect(listR.x, listR.y + 34, listR.width, 40), UITheme.Colored("Нет изученных чертежей для этой машины. Изучите технологии в консоли РНД.", UITheme.Amber), theme.Small);
        }

        void DrawAssembly(Machine m, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 36), UITheme.Colored("Положите детали рядом с экзофабом (или держите в руках/рюкзаке) и нажмите «Собрать». Детали печатаются на вкладке «Печать».", UITheme.Dim), theme.Small);
            y += 40;
            foreach (StationSim.Assembly a in StationSim.Assemblies)
            {
                Dictionary<string, ItemEntity> parts = Sim.FindParts(a, m, Sim.Player);
                int have = 0;
                foreach (ItemEntity e in parts.Values) if (e != null) have++;
                float h = 30 + Mathf.Ceil(a.Parts.Length / 2f) * 20 + 10;
                Rect box = new Rect(b.x, y, b.width, h);
                theme.BoxLight(box);
                GUI.Label(new Rect(box.x + 10, box.y + 6, 400, 20), "<b>" + a.Name + "</b>  " + UITheme.Colored(have + "/" + a.Parts.Length, have == a.Parts.Length ? UITheme.Green : UITheme.Dim), theme.H2);
                int k = 0;
                foreach (string part in a.Parts)
                {
                    bool ok = parts[part] != null;
                    GUI.Label(new Rect(box.x + 14 + (k % 2) * (box.width / 2f), box.y + 30 + (k / 2) * 20, box.width / 2f - 20, 18),
                              UITheme.Colored((ok ? "✓ " : "· ") + Sim.PartName(part), ok ? UITheme.Green : UITheme.Dim), theme.Small);
                    k++;
                }
                GUI.enabled = have == a.Parts.Length;
                if (GUI.Button(new Rect(box.xMax - 130, box.y + 6, 120, 26), "Собрать", theme.ButtonPrimary))
                {
                    string err = Sim.Assemble(a, m, Sim.Player);
                    Toast(err ?? a.Name + " собран!");
                    game.Sound.Build();
                }
                GUI.enabled = true;
                y += h + 8;
            }
        }

        // ------------------------------------------------------------ research

        void DrawResearch(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Очки исследований: <b>" + Mathf.FloorToInt(Sim.ResearchPoints) + "</b>  " +
                      UITheme.Colored("(+" + Sim.ResearchRate.ToString("0") + "/с от серверов и учёных)", UITheme.Dim) + "   Изучено: " + Sim.Researched.Count + "/" + ContentDB.Instance.Nodes.Count, theme.Label);
            string[] tabs = { "Доступные", "Изученные", "Анализатор" };
            for (int i = 0; i < tabs.Length; i++)
                if (GUI.Button(new Rect(b.x + i * 130, b.y + 26, 124, 26), tabs[i], machineTab == i ? theme.TabActive : theme.Tab)) machineTab = i;
            Rect view = new Rect(b.x, b.y + 58, b.width, b.height - 58);
            if (machineTab == 2)
            {
                ItemEntity h = Sim.Player.HeldItem;
                GUI.Label(new Rect(view.x, view.y, view.width, 40), UITheme.Colored("Деструктивный анализатор разбирает предмет в руке и даёт очки. Детали робототехники и редкие предметы ценнее.", UITheme.Dim), theme.Small);
                if (h != null && GUI.Button(new Rect(view.x, view.y + 46, 320, 30), "Анализировать: " + h.Def.name, theme.ButtonPrimary))
                    Toast("+" + Sim.AnalyzeItem(h, Sim.Player) + " очков исследований.");
                return;
            }
            List<TechNode> nodes = ContentDB.Instance.Nodes.FindAll(n => machineTab == 0 ? Sim.CanResearch(n) : Sim.Researched.Contains(n.id));
            nodes.Sort((a, c) => a.cost.CompareTo(c.cost));
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, nodes.Count * 60));
            float y = 0;
            bool canUse = HasAccess(7) || HasAccess(29) || Sim.Player.Department == "science" || Sim.Player.Department == "robotics";
            foreach (TechNode n in nodes)
            {
                Rect row = new Rect(0, y, view.width - 22, 56);
                theme.BoxLight(row);
                GUI.Label(new Rect(row.x + 10, row.y + 4, row.width - 170, 18), "<b>" + n.name + "</b>  " + UITheme.Colored(n.designs.Length + " чертежей", UITheme.Dim), theme.Small);
                GUI.Label(new Rect(row.x + 10, row.y + 22, row.width - 170, 32), UITheme.Colored(n.desc, UITheme.Dim), theme.Small);
                if (machineTab == 0)
                {
                    GUI.Label(new Rect(row.xMax - 156, row.y + 4, 146, 18), n.cost + " очков", theme.Right);
                    GUI.enabled = canUse && Sim.ResearchPoints >= n.cost;
                    if (GUI.Button(new Rect(row.xMax - 156, row.y + 24, 146, 26), "Изучить", theme.ButtonPrimary))
                        if (Sim.Research(n, Sim.Player)) { Toast("Изучено: " + n.name); game.Sound.Build(); }
                    GUI.enabled = true;
                }
                y += 60;
            }
            GUI.EndScrollView();
            if (!canUse) GUI.Label(new Rect(b.x, b.yMax - 20, b.width, 18), UITheme.Colored("Нужен доступ научного отдела.", UITheme.Amber), theme.Small);
        }

        // ------------------------------------------------------------ security

        void DrawSecurity(Rect b)
        {
            if (!HasAccess(1) && !HasAccess(4)) { GUI.Label(new Rect(b.x, b.y, b.width, 30), UITheme.Colored("Доступ запрещён. Нужен доступ службы безопасности.", UITheme.Red), theme.Label); return; }
            Rect listR = new Rect(b.x, b.y, 300, b.height);
            Rect view = new Rect(listR.x, listR.y, listR.width, listR.height);
            List<CrewMember> crew = new List<CrewMember>(Sim.Crew);
            crew.Sort((a, c) => ((int)Sim.RecordOf(c).Status).CompareTo((int)Sim.RecordOf(a).Status));
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, crew.Count * 28));
            float y = 0;
            foreach (CrewMember c in crew)
            {
                SecurityRecord r = Sim.RecordOf(c);
                Color col = r.Status == WantedStatus.Wanted ? UITheme.Red : (r.Status == WantedStatus.None ? UITheme.Dim : UITheme.Amber);
                if (GUI.Button(new Rect(0, y, view.width - 22, 26), c.Name + "  " + UITheme.Colored(StationSim.StatusName(r.Status), col), selectedRecord == c ? theme.TabActive : theme.Tab)) selectedRecord = c;
                y += 28;
            }
            GUI.EndScrollView();
            Rect d = new Rect(b.x + 312, b.y, b.width - 312, b.height);
            theme.BoxLight(d);
            if (selectedRecord == null)
            {
                int open = Sim.Incidents.FindAll(i => !i.Resolved).Count;
                GUI.Label(new Rect(d.x + 12, d.y + 10, d.width - 24, 60), "Выберите запись слева.\nОткрытых инцидентов: " + open + ". Код: " + Sim.AlertName + (Sim.Alert == AlertLevel.Green ? " — арест только по ордеру." : " — задержание без ордера."), theme.Small);
                return;
            }
            CrewMember t = selectedRecord;
            SecurityRecord rec = Sim.RecordOf(t);
            theme.Sprite(new Rect(d.x + 10, d.y + 10, 64, 64), (t.BodySprite != null ? CharacterSprites.Body(t.BodySprite) : CharacterSprites.Get(t.Profile, t.Job))[0]);
            GUI.Label(new Rect(d.x + 84, d.y + 12, d.width - 100, 20), "<b>" + t.Name + "</b>", theme.H2);
            GUI.Label(new Rect(d.x + 84, d.y + 34, d.width - 100, 18), t.JobName + " · предупреждений: " + rec.Warnings + (rec.Warrant ? UITheme.Colored(" · ОРДЕР", UITheme.Red) : ""), theme.Small);
            GUI.Label(new Rect(d.x + 84, d.y + 52, d.width - 100, 18), "Статус: " + StationSim.StatusName(rec.Status), theme.Small);
            float y2 = d.y + 84;
            WantedStatus[] statuses = { WantedStatus.None, WantedStatus.Watch, WantedStatus.Wanted, WantedStatus.Released };
            foreach (WantedStatus s in statuses)
            {
                if (GUI.Button(new Rect(d.x + 10 + System.Array.IndexOf(statuses, s) * 104, y2, 100, 26), StationSim.StatusName(s), rec.Status == s ? theme.TabActive : theme.Button))
                    Sim.SetStatus(t, s, s == WantedStatus.Wanted ? rec.Warrant : false, Sim.Player);
            }
            y2 += 32;
            if (GUI.Button(new Rect(d.x + 10, y2, 200, 26), rec.Warrant ? "Отозвать ордер" : "Выдать ордер на арест", rec.Warrant ? theme.Button : theme.ButtonDanger))
                Sim.SetStatus(t, rec.Warrant ? WantedStatus.Watch : WantedStatus.Wanted, !rec.Warrant, Sim.Player);
            y2 += 36;
            GUI.Label(new Rect(d.x + 10, y2, d.width - 20, 18), "<b>Нарушения</b>", theme.H2);
            y2 += 22;
            if (rec.Crimes.Count == 0) GUI.Label(new Rect(d.x + 10, y2, d.width - 20, 18), UITheme.Colored("Нет записей.", UITheme.Dim), theme.Small);
            for (int i = rec.Crimes.Count - 1; i >= 0 && y2 < d.yMax - 24; i--)
            {
                CrimeEntry c = rec.Crimes[i];
                GUI.Label(new Rect(d.x + 10, y2, d.width - 20, 18), c.Time + "  " + UITheme.Colored(StationSim.CrimeName(c.Kind), UITheme.Amber) + " — " + c.Text +
                          UITheme.Colored("  (" + c.Area + ", свидетелей: " + c.Witnesses + (c.Camera ? ", камера" : "") + ")", UITheme.Dim), theme.Small);
                y2 += 20;
            }
        }

        void DrawCrewMonitor(Rect b)
        {
            machineScroll = GUI.BeginScrollView(b, machineScroll, new Rect(0, 0, b.width - 20, Sim.Crew.Count * 24));
            float y = 0;
            foreach (CrewMember c in Sim.Crew)
            {
                string vit = c.Dead ? UITheme.Colored("НЕТ ПУЛЬСА", UITheme.Red) : (c.Damage > 50f ? UITheme.Colored("тяжёлое", UITheme.Amber) : (c.Damage > 10f ? "ранен" : UITheme.Colored("норма", UITheme.Green)));
                StationArea a = Sim.Map.AreaAt(c.Cell.x, c.Cell.y);
                GUI.Label(new Rect(4, y, b.width - 30, 22), c.Name + "  " + UITheme.Colored(c.JobName, UITheme.Dim) + "   " + vit +
                          UITheme.Colored("   урон " + Mathf.RoundToInt(c.Damage) + "   " + (a != null ? a.name : ""), UITheme.Dim), theme.Small);
                y += 24;
            }
            GUI.EndScrollView();
        }

        void DrawCargo(Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Бюджет карго: <b>" + Sim.CargoBudget + " кр.</b>   В пути: " + Sim.PendingDeliveries, theme.Label);
            float y = b.y + 30;
            foreach (CargoPack p in Sim.CargoPacks)
            {
                Rect row = new Rect(b.x, y, b.width, 34);
                theme.BoxLight(row);
                GUI.Label(new Rect(row.x + 10, row.y + 8, 400, 18), p.Name, theme.Small);
                GUI.Label(new Rect(row.xMax - 260, row.y + 8, 120, 18), p.Cost + " кр.", theme.Right);
                GUI.enabled = Sim.CargoBudget >= p.Cost;
                if (GUI.Button(new Rect(row.xMax - 128, row.y + 4, 120, 26), "Заказать", theme.Button)) Toast(Sim.OrderCargo(p, Sim.Player) ?? "Заказ принят, доставка ~45 с.");
                GUI.enabled = true;
                y += 38;
            }
        }

        string announcement = "";

        void DrawComms(Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Текущий код угрозы: <b>" + Sim.AlertName + "</b>", theme.Label);
            AlertLevel[] levels = { AlertLevel.Green, AlertLevel.Blue, AlertLevel.Red };
            string[] names = { "Зелёный", "Синий", "Красный" };
            for (int i = 0; i < 3; i++)
                if (GUI.Button(new Rect(b.x + i * 150, b.y + 28, 144, 30), names[i], i == 2 ? theme.ButtonDanger : theme.Button))
                    Toast(Sim.SetAlert(levels[i], Sim.Player) ?? "Код изменён.");
            GUI.Label(new Rect(b.x, b.y + 74, b.width, 20), "Объявление по станции:", theme.Dimmed);
            announcement = GUI.TextField(new Rect(b.x, b.y + 96, b.width - 140, 28), announcement, 200, theme.Field);
            GUI.enabled = HasAccess(19) || (Sim.Player.Job != null && Sim.Player.Job.head);
            if (GUI.Button(new Rect(b.xMax - 130, b.y + 96, 130, 28), "Объявить", theme.ButtonPrimary) && announcement.Trim().Length > 0)
            {
                Sim.Announce(Sim.Player.Name + ": " + announcement.Trim());
                announcement = "";
            }
            GUI.enabled = true;
        }

        void DrawEngine(Machine m, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Выработка: <b>" + Sim.Generation.ToString("0") + " кВт</b>   Потребление: " + Sim.Demand.ToString("0") + " кВт", theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, 200, 18), "Заряд SMES", theme.Dimmed);
            theme.Bar(new Rect(b.x + 120, y + 5, b.width - 120, 8), Sim.SmesCapacity > 0f ? Sim.SmesCharge / Sim.SmesCapacity : 0f, UITheme.Amber);
            y += 26;
            GUI.Label(new Rect(b.x, y, 200, 18), "Нагрев кристалла", theme.Dimmed);
            theme.Bar(new Rect(b.x + 120, y + 5, b.width - 120, 8), Sim.EngineHeat / 100f, Sim.EngineHeat > 70f ? UITheme.Red : UITheme.Teal);
            y += 30;
            if (Sim.EngineDestroyed) { GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Кристалл суперматерии уничтожен.", UITheme.Red), theme.Label); return; }
            bool engi = HasAccess(10) || Sim.Player.Department == "engineering";
            GUI.enabled = engi;
            if (GUI.Button(new Rect(b.x, y, 220, 30), Sim.EmittersOn ? "Выключить эмиттеры" : "Включить эмиттеры", Sim.EmittersOn ? theme.Button : theme.ButtonPrimary))
            {
                Sim.SetEmitters(!Sim.EmittersOn, Sim.Player);
                StationTask t = Sim.Tasks.Find(x => !x.Done && x.Kind == TaskKind.StartEngine);
                if (t != null && Sim.EmittersOn) Sim.CompleteTask(Sim.Player, t);
            }
            if (GUI.Button(new Rect(b.x + 230, y, 220, 30), "Обслужить (гаечный ключ)", theme.Button))
            {
                if (Sim.Player.HasTool("wrench")) game.StartAction("Обслуживание двигателя", 5f, () => { Sim.MaintainEngine(Sim.Player, 50f); Toast("Нагрев снижен."); });
                else Toast("Нужен гаечный ключ.");
            }
            GUI.enabled = true;
            if (!engi) GUI.Label(new Rect(b.x, y + 36, b.width, 18), UITheme.Colored("Управление доступно инженерам.", UITheme.Amber), theme.Small);
            y += 46;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Эмиттеры питают кристалл, он даёт энергию станции. Кристалл постепенно греется: без обслуживания он расслоится и взорвётся. Без двигателя станция живёт на SMES, затем гаснет свет и встают машины.", UITheme.Dim), theme.Small);
        }

        void DrawApc(Machine m, Rect b)
        {
            StationArea a = Sim.Map.File.areas[m.Area];
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Зона: <b>" + a.name + "</b>   Питание: " + (Sim.AreaPowered(m.Area) ? UITheme.Colored("есть", UITheme.Green) : UITheme.Colored("нет", UITheme.Red)), theme.Label);
            GUI.Label(new Rect(b.x, b.y + 24, b.width, 20), "Сеть станции: " + (Sim.GridHasPower ? "в норме" : UITheme.Colored("обесточена", UITheme.Red)), theme.Small);
            if (GUI.Button(new Rect(b.x, b.y + 52, 200, 30), m.On ? "Отключить зону" : "Включить зону", theme.Button))
            {
                if (HasAccess(11) || Sim.Player.Department == "engineering") { m.On = !m.On; Sim.UpdateAreaPower(); }
                else Toast("Нужен доступ инженеров.");
            }
        }

        void DrawAtmos(Machine m, Rect b)
        {
            int i = Sim.Map.Index(Sim.Player.Cell.x, Sim.Player.Cell.y);
            AtmosGrid a = Sim.Atmos;
            float total = a.Moles(i);
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Давление: <b>" + a.Pressure(i).ToString("0.0") + " кПа</b>   Температура: " + (a.Temp[i] - 273.15f).ToString("0") + " °C   Активных клеток: " + a.ActiveCount, theme.Label);
            string[] gas = { "Кислород", "Азот", "CO2", "Плазма" };
            float[] v = { a.O2[i], a.N2[i], a.CO2[i], a.Plasma[i] };
            for (int k = 0; k < 4; k++)
            {
                GUI.Label(new Rect(b.x, b.y + 30 + k * 24, 120, 18), gas[k], theme.Small);
                theme.Bar(new Rect(b.x + 120, b.y + 36 + k * 24, 300, 8), total > 0f ? v[k] / total : 0f, k == 3 ? new Color(0.8f, 0.3f, 1f) : UITheme.Teal);
                GUI.Label(new Rect(b.x + 430, b.y + 30 + k * 24, 120, 18), v[k].ToString("0.0") + " моль", theme.Small);
            }
            GUI.Label(new Rect(b.x, b.y + 136, b.width, 18), "Пробоин на станции: " + Sim.Breaches.Count + "   Пожаров: " + a.FireCount, theme.Small);
        }

        List<ItemDef> vendStock;
        Machine vendFor;

        void DrawVending(Machine m, Rect b)
        {
            if (vendFor != m || vendStock == null)
            {
                vendFor = m;
                vendStock = new List<ItemDef>();
                System.Random r = new System.Random(m.Id);
                List<ItemDef> pool = ContentDB.Instance.Items.FindAll(d => d.kind == "food" || d.type.Contains("drinks") || d.type.Contains("snacks"));
                if (m.Type.Contains("tool") || m.Type.Contains("engivend")) pool = ContentDB.Instance.Items.FindAll(d => !string.IsNullOrEmpty(d.tool));
                for (int k = 0; k < 8 && pool.Count > 0; k++) vendStock.Add(pool[r.Next(pool.Count)]);
            }
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Ваш баланс: <b>" + Sim.Player.Credits + " кр.</b>", theme.Label);
            float y = b.y + 30;
            foreach (ItemDef d in vendStock)
            {
                Rect row = new Rect(b.x, y, b.width, 40);
                theme.BoxLight(row);
                theme.Sprite(new Rect(row.x + 4, row.y + 4, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(row.x + 44, row.y + 10, 400, 20), d.name, theme.Small);
                GUI.enabled = Sim.Player.Credits >= 15;
                if (GUI.Button(new Rect(row.xMax - 128, row.y + 6, 120, 28), "Купить · 15", theme.Button))
                {
                    Sim.Player.Credits -= 15;
                    ItemEntity e = Sim.SpawnItem(d, Sim.Player.Position, true);
                    Sim.Give(Sim.Player, e);
                }
                GUI.enabled = true;
                y += 44;
                if (y > b.yMax - 40) break;
            }
        }

        void DrawRoboticsConsole(Rect b)
        {
            List<CrewMember> borgs = Sim.Crew.FindAll(c => c.IsSilicon);
            if (borgs.Count == 0) { GUI.Label(new Rect(b.x, b.y, b.width, 40), UITheme.Colored("Киборгов на станции нет. Соберите их в робототехнике (экзофаб → «Сборка»).", UITheme.Dim), theme.Label); return; }
            float y = b.y;
            foreach (CrewMember c in borgs)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), "<b>" + c.Name + "</b>  " + c.JobName + "   заряд " + Mathf.RoundToInt(c.Charge) + "%   износ " + Mathf.RoundToInt(100f - c.Integrity) + "%   " + UITheme.Colored(c.ActivityText, UITheme.Dim), theme.Small);
                y += 24;
            }
        }
    }
}
