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
            if (Sim.MachineUnpowered(m)) { openMachine = null; Toast(m.Name + ": питание пропало."); return; }   // the APC went off while it was open
            // a little roomier than it was (never narrower than 800: the pages place their keys up to x + 730)
            float mw = Mathf.Min(W - 40f, Mathf.Clamp(W * 0.5f, 800f, 920f)), mh = Mathf.Min(H - 110f, Mathf.Clamp(H * 0.72f, 600f, 700f));
            Rect r = UIKit.Movable("machine", new Rect((W - mw) * 0.5f, Mathf.Max(56f, (H - mh) * 0.42f), mw, mh), 46f, 56f, W, H);   // drag the title bar
            if (m != lastShownMachine) { UIKit.Reset("machine_open"); lastShownMachine = m; }
            float fly = UIKit.Ease("machine_open", true, 7f);
            r.y += (1f - fly) * 22f;
            Color keepColor = GUI.color;
            GUI.color = new Color(keepColor.r, keepColor.g, keepColor.b, keepColor.a * Mathf.Clamp01(fly * 1.4f));
            try { DrawMachineInside(m, r); } finally { GUI.color = keepColor; }
        }

        Machine lastShownMachine;

        void DrawMachineInside(Machine m, Rect r)
        {
            DepartmentInfo dep = CrewCatalog.Department(string.IsNullOrEmpty(m.Dept) ? "science" : m.Dept);
            StationArea mArea = Sim.Map.AreaAt(m.X, m.Y);
            theme.CyberPanel(r, m.Name, Color.Lerp(dep.Color, UITheme.NeonCyan, 0.55f), null);
            Block(r);
            // the department's colour as a thin line under the title, and a close key that reddens under the pointer
            theme.Fill(new Rect(r.x + 18, r.y + 39, 36, 2), dep.Color);
            if (CloseKey(new Rect(r.xMax - 42, r.y + 10, 30, 28))) { openMachine = null; return; }
            GUI.Label(new Rect(r.xMax - 260, r.y + 14, 210, 20), UITheme.Colored("Esc — закрыть", UITheme.Dim), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleRight, wordWrap = false });
            Rect b = new Rect(r.x + 18, r.y + 54, r.width - 36, r.height - 66);
            DrawConsoleStrip(m, ref b);
            if (!Sim.AreaPowered(m.Area) && m.Cls != "apc" && m.Cls != "smes" && m.Cls != "supermatter" && m.Cls != "emitter" && m.Cls != "heater" && m.Cls != "generator" && m.Cls != "phone" && m.Cls != "pscrubber" && m.Cls != "ppump" && m.Cls != "filing" && m.Cls != "bookcase" && m.Cls != "plumbing")
            {
                GUI.Label(new Rect(b.x, b.y, b.width, 40), UITheme.Colored("Нет питания. Проверьте APC этой зоны или двигатель станции.", UITheme.Amber), theme.Label);
                return;
            }
            switch (m.Cls)
            {
                case "protolathe": case "autolathe": case "imprinter": case "mechfab": DrawLathe(m, b); break;
                case "rnd_console": case "rd_server": case "analyzer": DrawResearch(m, b); break;
                case "security_records": DrawSecurity(b); break;
                case "camera_console": DrawCameraConsole(m, b); break;
                case "requests": DrawRequests(b); break;
                case "newscaster": DrawNewscaster(b); break;
                case "status_display": DrawStatusWindow(m, b); break;
                case "crew_monitor": case "med_records": DrawCrewMonitor(b); break;
                case "cargo": DrawCargo(m, b); break;
                case "comms": DrawComms(b); break;
                case "supermatter": case "emitter": DrawEngine(m, b); break;
                case "generator": DrawPacman(m, b); break;
                case "ame": DrawAme(m, b); break;
                case "turbine_computer": case "compressor": case "turbine": DrawTurbine(m, b); break;
                case "smes": DrawSmes(m, b); break;
                case "tcomms": DrawTelecomms(m, b); break;
                case "power_monitor": DrawPowerMonitor(b); break;
                case "apc": DrawApc(m, b); break;
                case "chem_dispenser": DrawChemDispenser(m, b); break;
                case "chem_master": DrawChemMaster(m, b); break;
                case "grinder": DrawGrinder(m, b); break;
                case "phone": DrawPhone(m, b); break;
                case "heater": DrawSpaceHeater(m, b); break;
                case "pscrubber": DrawPortableScrubber(m, b); break;
                case "ppump": DrawPortablePump(m, b); break;
                case "filing": DrawFiling(m, b); break;
                case "bookcase": DrawBookcase(m, b); break;
                case "sat_control": DrawSatControl(m, b); break;
                case "biogen": DrawBiogen(m, b); break;
                case "smartfridge": DrawFridge(m, b); break;
                case "washer": DrawWasher(m, b); break;
                case "turret_control": DrawTurretPanel(m, b); break;
                case "civ_bounty": DrawCivBounty(m, b); break;
                case "mirror": DrawMirror(m, b); break;
                case "noticeboard": DrawNoticeBoard(m, b); break;
                case "janicart": DrawJaniCart(m, b); break;
                case "piano": DrawPiano(m, b); break;
                case "sleeper": DrawSleeper(m, b); break;
                case "cryo": DrawCryoCell(m, b); break;
                case "cryo_console": DrawCryoConsole(m, b); break;
                case "color_mate": DrawColorMate(m, b); break;
                case "plumbing": DrawPlumbing(m, b); break;
                case "pool_controller": DrawPoolController(m, b); break;
                case "holodeck": DrawHolodeck(m, b); break;
                case "dna_console": DrawDnaConsole(m, b); break;
                case "clone_console": DrawCloningConsole(m, b); break;
                case "keycard": DrawKeycard(m, b); break;
                case "chem_heater": DrawChemHeater(m, b); break;
                case "microwave": DrawMicrowave(m, b); break;
                case "air_alarm": DrawAirAlarm(m, b); break;
                case "atmos_console": DrawAtmosConsole(b); break;
                case "pump": case "valve": case "filter": case "mixer": case "vent": case "scrubber": case "injector":
                case "connector": case "canister": case "miner": case "gas_tank": case "thermo": DrawAtmosDevice(m, b); break;
                case "vending": DrawVending(m, b); break;
                case "brig_timer": DrawBrigTimer(m, b); break;
                case "id_console": DrawIdConsole(m, b); break;
                case "solar_control": DrawSolarControl(m, b); break;
                case "robotics": case "mech_console": DrawRoboticsConsole(b); break;
                case "station_alert": DrawAlertConsole(m, b, false); break;
                case "atmos_alert": DrawAlertConsole(m, b, true); break;
                case "operating": DrawOperatingComputer(m, b); break;
                case "apc_control": DrawApcControl(m, b); break;
                case "slot_machine": DrawSlotMachine(m, b); break;
                case "arcade": DrawArcade(m, b); break;
                case "tele_console": case "teleporter": DrawTeleporter(m, b); break;
                case "bank_machine": DrawBankMachine(m, b); break;
                case "prisoner": DrawPrisonerConsole(m, b); break;
                case "bounty": DrawBountyConsole(b); break;
                default:
                    GUI.Label(new Rect(b.x, b.y, b.width, 44), MachineDescription(m), theme.Label);
                    string bm = Sim.TypeDesc(m.Info.type);
                    if (bm.Length > 0) GUI.Label(new Rect(b.x, b.y + 48, b.width, 60), UITheme.Colored("<i>" + bm + "</i>", UITheme.Dim), theme.Small);
                    break;
            }
        }

        static string MachineDescription(Machine m)
        {
            switch (m.Cls)
            {
                case "recharge_station": return "Зарядная станция киборгов. Киборги сами приходят сюда при низком заряде.";
                case "mech_bay": return "Порт зарядки мехов.";
                case "closet": return "Шкаф: ЛКМ — открыть/закрыть, с предметом в руке — положить внутрь, ПКМ — замок.";
                case "hydro_tray": return "Гидропонный лоток: посадите семена, поливайте и подкармливайте. Огоньки: мало воды, мало удобрений, растение слабеет, сорняки или вредители, урожай готов.";
                case "microwave": return "Микроволновка: положите еду (клик с едой в руке) и запустите — сырое станет готовым, остальное подгорит. Грязнеет с каждым блюдом.";
                case "grill": return "Кухонное оборудование. Повара готовят еду для столовой.";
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
            if (m.Cls == "analyzer")
            {
                DrawAnalyzer(m, new Rect(b.x, b.y + 32f, b.width, b.height - 32f));
                return;
            }

            bool canUse = PoweredResearch(m) && (HasAccess(7) || HasAccess(29) || Sim.Player.Department == "science" || Sim.Player.Department == "robotics");
            Rect view = new Rect(b.x, b.y + 32f, b.width, b.height - 32f - (canUse ? 0f : 24f));
            DrawResearchTree(m, view, canUse);
            if (!canUse)
            {
                string hint = m.Cls == "rd_server" ? "Откройте консоль РнД, чтобы изучать узлы."
                    : m.Broken ? "Консоль повреждена." : "Нужен доступ научного отдела.";
                GUI.Label(new Rect(b.x, b.yMax - 20f, b.width, 18f), UITheme.Colored(hint, UITheme.Amber), theme.Small);
            }
        }

        bool PoweredResearch(Machine console) =>
            console.Cls == "rnd_console" && Sim.Powered(console) && !Sim.Map.Away(console.X, console.Y);

        void DrawAnalyzer(Machine analyzer, Rect view)
        {
            ItemEntity sample = analyzer.Contents.Count == 0 ? null : analyzer.Contents[0];
            GUI.Label(new Rect(view.x, view.y, view.width, 30f), sample == null ? "Камера пуста" : "Образец загружен", theme.H2);
            string details = sample == null ? "Возьмите образец в активную руку." : sample.Def.name + " · Награда: " + StationSim.SamplePoints(sample) + " очков. Анализ уничтожит образец.";
            GUI.Label(new Rect(view.x, view.y + 38, view.width, 52), details, WrappingLabel(theme.Small));
            if (sample != null && sample.Def.type.StartsWith("/obj/item/stock_parts"))
                GUI.Label(new Rect(view.x, view.y + 90, view.width, 45), "Рекомендуемая технология: базовые инструменты · чертёж гаечного ключа.", WrappingLabel(theme.Small));
            if (game.NetRole == NetRole.Client)
            {
                GUI.Label(new Rect(view.x, view.y+145, view.width, 44), "Управление анализатором доступно на хосте.", theme.Small);
                return;
            }
            GUI.enabled = Sim.Powered(analyzer);
            if (sample == null)
            {
                if (GUI.Button(new Rect(view.x,view.y+145,190,32), "Загрузить", theme.ButtonPrimary)) Toast(Sim.LoadSample(analyzer,Sim.Player) ?? "Образец загружен.");
            }
            else
            {
                if (GUI.Button(new Rect(view.x,view.y+145,185,32), "Извлечь", theme.Button)) Toast(Sim.EjectSample(analyzer,Sim.Player) ?? "Образец извлечён.");
                if (GUI.Button(new Rect(view.x+195,view.y+145,210,32), "Подтвердить анализ", theme.ButtonPrimary))
                {
                    string problem = Sim.AnalyzeSample(analyzer,Sim.Player,out int points);
                    Toast(problem ?? ("+" + points + " очков исследований."));
                }
            }
            GUI.enabled = true;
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
            GUI.Label(new Rect(d.x + 84, d.y + 52, d.width - 100, 18), "Статус: " + StationSim.StatusName(rec.Status) + "   " + UITheme.Colored("отпечатки " + Sim.FingerprintOf(t) + " · кровь " + t.BloodType, UITheme.Dim), theme.Small);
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

        string announcement = "";

        string centcomText = "";
        string shuttleReason = "";
        Vector2 commsScroll;

        /// <summary>
        /// Communications console after BM: station status at a glance, the alert level with what it means,
        /// announcements, the emergency shuttle and Central Command, with a log of everything sent and received.
        /// </summary>
        void DrawComms(Rect b)
        {
            bool command = HasAccess(19) || (Sim.Player.Job != null && Sim.Player.Job.head);
            float lw = Mathf.Floor(b.width * 0.48f);
            Rect left = new Rect(b.x, b.y, lw, b.height), right = new Rect(b.x + lw + 12f, b.y, b.width - lw - 12f, b.height);

            // --- alert level
            Color[] alertColors = { UITheme.Green, new Color(0.35f, 0.6f, 1f), UITheme.Red };
            string[] alertText =
            {
                "Угроз нет. Обыск и арест — только по ордеру, оружие в кобуре.",
                "Возможна угроза. СБ задерживает без ордера, экипаж — по местам.",
                "Прямая угроза станции. Экипаж следует указаниям СБ и командования.",
            };
            int al = (int)Sim.Alert;
            Rect badge = new Rect(left.x, left.y, left.width, 58);
            theme.Fill(badge, new Color(alertColors[al].r * 0.25f, alertColors[al].g * 0.25f, alertColors[al].b * 0.25f, 0.9f));
            theme.Fill(new Rect(badge.x, badge.y, 4, badge.height), alertColors[al]);
            GUI.Label(new Rect(badge.x + 12, badge.y + 4, badge.width - 16, 22), "Код угрозы: " + UITheme.Colored("<b>" + Sim.AlertName + "</b>", alertColors[al]), theme.Label);
            GUI.Label(new Rect(badge.x + 12, badge.y + 26, badge.width - 16, 32), UITheme.Colored(alertText[al], UITheme.Dim), theme.Small);
            AlertLevel[] levels = { AlertLevel.Green, AlertLevel.Blue, AlertLevel.Red };
            string[] names = { "Зелёный", "Синий", "Красный" };
            GUI.enabled = command;
            float bw = (left.width - 12) / 3f;
            for (int i = 0; i < 3; i++)
                if (GUI.Button(new Rect(left.x + i * (bw + 6), left.y + 64, bw, 28), names[i], i == 2 ? theme.ButtonDanger : i == al ? theme.TabActive : theme.Button))
                {
                    Toast(Sim.SetAlert(levels[i], Sim.Player) ?? "Код изменён.");
                    Sim.Sfx("terminal_alert", Sim.Player.Position);
                }
            GUI.enabled = true;

            // --- station status
            float y = left.y + 104;
            GUI.Label(new Rect(left.x, y, left.width, 20), "<b>Состояние станции</b>", theme.H2);
            y += 24;
            int alive = 0, crit = 0, dead = 0;
            foreach (CrewMember c in Sim.Crew) { if (c.IsSilicon) continue; if (c.Dead) dead++; else if (c.Critical) crit++; else alive++; }
            StatusRow(left.x, ref y, left.width, "Экипаж", alive + " в строю" + (crit > 0 ? UITheme.Colored(" · " + crit + " в критическом", UITheme.Amber) : "") + (dead > 0 ? UITheme.Colored(" · " + dead + " погибли", UITheme.Red) : ""));
            StatusRow(left.x, ref y, left.width, "Энергосеть", Sim.GridHasPower ? UITheme.Colored("в норме", UITheme.Green) + UITheme.Colored("  " + Sim.Generation.ToString("0") + " / " + Sim.Demand.ToString("0") + " кВт", UITheme.Dim) : UITheme.Colored("обесточена", UITheme.Red));
            StatusRow(left.x, ref y, left.width, "SMES", Mathf.RoundToInt(Sim.SmesCapacity > 0f ? Sim.SmesCharge / Sim.SmesCapacity * 100f : 0f) + "%");
            StatusRow(left.x, ref y, left.width, "Атмосфера", (Sim.Breaches.Count == 0 && Sim.Atmos.FireCount == 0) ? UITheme.Colored("утечек нет", UITheme.Green) : UITheme.Colored("пробоин " + Sim.Breaches.Count + ", пожаров " + Sim.Atmos.FireCount, UITheme.Red));
            int open = Sim.Tasks.FindAll(t => !t.Done).Count;
            StatusRow(left.x, ref y, left.width, "Открытых задач", open.ToString());
            StatusRow(left.x, ref y, left.width, "Время смены", Sim.TimeText);

            // --- emergency shuttle
            y += 8;
            GUI.Label(new Rect(left.x, y, left.width, 20), "<b>Эвакуационный шаттл</b>", theme.H2);
            y += 24;
            string st;
            switch (Sim.Shuttle)
            {
                case ShuttleState.Called: st = UITheme.Colored("в пути, прибытие через " + Clock(Sim.ShuttleTimer), UITheme.Amber); break;
                case ShuttleState.Docked: st = UITheme.Colored("у станции, отбытие через " + Clock(Sim.ShuttleTimer), UITheme.Green); break;
                case ShuttleState.Left: st = UITheme.Colored("отбыл", UITheme.Dim); break;
                default: st = "на ЦентКоме"; break;
            }
            StatusRow(left.x, ref y, left.width, "Статус", st);
            GUI.enabled = command;
            if (Sim.Shuttle == ShuttleState.Idle)
            {
                shuttleReason = GUI.TextField(new Rect(left.x, y + 2, left.width - 130, 26), shuttleReason, 120, theme.Field);
                if (GUI.Button(new Rect(left.xMax - 124, y + 2, 124, 26), "Вызвать", theme.ButtonDanger)) { Toast(Sim.CallShuttle(Sim.Player, shuttleReason) ?? "Шаттл вызван."); shuttleReason = ""; }
                if (shuttleReason.Length == 0) GUI.Label(new Rect(left.x + 8, y + 5, 240, 20), UITheme.Colored("причина вызова…", UITheme.Dim), theme.Small);
            }
            else if (Sim.Shuttle == ShuttleState.Called && GUI.Button(new Rect(left.x, y + 2, 160, 26), "Отозвать шаттл", theme.Button)) Toast(Sim.RecallShuttle(Sim.Player) ?? "Шаттл отозван.");
            GUI.enabled = true;
            if (!command) GUI.Label(new Rect(left.x, left.yMax - 20, left.width, 20), UITheme.Colored("Управление доступно главам отделов (вставьте карту).", UITheme.Amber), theme.Small);

            // --- announcements and Central Command
            float ry = right.y;
            GUI.Label(new Rect(right.x, ry, right.width, 20), "<b>Объявление по станции</b>" + (Sim.AnnounceCooldown > 0f ? UITheme.Colored("  перезарядка " + Mathf.CeilToInt(Sim.AnnounceCooldown) + " с", UITheme.Dim) : ""), theme.H2);
            ry += 24;
            announcement = GUI.TextField(new Rect(right.x, ry, right.width - 112, 28), announcement, 200, theme.Field);
            GUI.enabled = command && Sim.AnnounceCooldown <= 0f;
            if (GUI.Button(new Rect(right.xMax - 106, ry, 106, 28), "Объявить", theme.ButtonPrimary))
            {
                string r = Sim.StationAnnouncement(Sim.Player, announcement);
                if (r != null) Toast(r); else { announcement = ""; Sim.Sfx("terminal", Sim.Player.Position); }
            }
            GUI.enabled = true;
            ry += 38;
            GUI.Label(new Rect(right.x, ry, right.width, 20), "<b>Сообщение ЦентКому</b>", theme.H2);
            ry += 24;
            centcomText = GUI.TextField(new Rect(right.x, ry, right.width - 112, 28), centcomText, 200, theme.Field);
            GUI.enabled = command;
            if (GUI.Button(new Rect(right.xMax - 106, ry, 106, 28), "Отправить", theme.Button))
            {
                string r = Sim.MessageCentcom(Sim.Player, centcomText);
                if (r != null) Toast(r); else { centcomText = ""; Sim.Sfx("keyboard", Sim.Player.Position); Toast("Сообщение отправлено, ожидайте ответа."); }
            }
            GUI.enabled = true;
            ry += 38;
            GUI.Label(new Rect(right.x, ry, right.width, 20), "<b>Журнал связи</b>", theme.H2);
            ry += 24;
            Rect logR = new Rect(right.x, ry, right.width, right.yMax - ry);
            theme.BoxLight(logR);
            float lh = 0f;
            lh = Sim.CommsLog.Count * 40f;
            commsScroll = GUI.BeginScrollView(new Rect(logR.x + 4, logR.y + 4, logR.width - 8, logR.height - 8), commsScroll, new Rect(0, 0, logR.width - 28, Mathf.Max(lh, 10f)));
            float ly = 0f;
            if (Sim.CommsLog.Count == 0) GUI.Label(new Rect(4, 4, logR.width - 30, 20), UITheme.Colored("Записей нет.", UITheme.Dim), theme.Small);
            for (int i = Sim.CommsLog.Count - 1; i >= 0; i--)
            {
                CommsEntry e = Sim.CommsLog[i];
                GUI.Label(new Rect(4, ly, logR.width - 30, 18), UITheme.Colored(e.Time + "  " + e.From, e.Incoming ? UITheme.Teal : UITheme.Dim), theme.Small);
                GUI.Label(new Rect(4, ly + 17, logR.width - 30, 20), e.Text, theme.Small);
                ly += 40f;
            }
            GUI.EndScrollView();
        }

        void StatusRow(float x, ref float y, float w, string label, string value)
        {
            GUI.Label(new Rect(x, y, 130, 20), UITheme.Colored(label, UITheme.Dim), theme.Small);
            GUI.Label(new Rect(x + 130, y, w - 130, 20), value, theme.Small);
            y += 21;
        }

        static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        /// <summary>The window's close key: a plain ×, washed red under the pointer. True when clicked.</summary>
        bool CloseKey(Rect r)
        {
            bool over = r.Contains(Event.current.mousePosition);
            if (over) theme.Fill(r, new Color(UITheme.Red.r, UITheme.Red.g, UITheme.Red.b, 0.35f));
            GUI.Label(r, UITheme.Colored("<size=18>×</size>", over ? Color.white : UITheme.Dim), new GUIStyle(theme.Center) { richText = true });
            return GUI.Button(r, new GUIContent("", "Закрыть (Esc)"), GUIStyle.none);
        }

        /// <summary>A small rounded-looking label with a dot: the state of something at a glance.</summary>
        float Chip(float x, float y, string text, Color c)
        {
            float w = theme.Small.CalcSize(new GUIContent(text)).x + 26f;
            Rect r = new Rect(x, y, w, 22);
            theme.Fill(r, new Color(c.r, c.g, c.b, 0.14f));
            theme.Fill(new Rect(r.x + 9, r.y + 8, 6, 6), c);
            GUI.Label(new Rect(r.x + 19, r.y + 1, w - 19, 20), UITheme.Colored(text, Color.Lerp(c, Color.white, 0.45f)), new GUIStyle(theme.Small) { wordWrap = false, alignment = TextAnchor.MiddleLeft });
            return x + w + 6f;
        }

        /// <summary>Top strip of every machine window: its sprite, where it stands, its state as chips, and who is using it.</summary>
        void DrawConsoleStrip(Machine m, ref Rect b)
        {
            Rect strip = new Rect(b.x, b.y, b.width, 30);
            Sprite icon = game.Atlas != null && m.ObjIndex >= 0 && m.ObjIndex < Sim.Map.File.objects.Length ? game.Atlas.Get(Sim.Map.File.objects[m.ObjIndex].s) : null;
            float x = strip.x;
            if (icon != null) { theme.Sprite(new Rect(x, strip.y + 1, 28, 28), icon); x += 34f; }
            StationArea a = m.Area >= 0 && m.Area < Sim.Map.File.areas.Length ? Sim.Map.File.areas[m.Area] : null;
            bool powered = Sim.AreaPowered(m.Area);
            GUI.Label(new Rect(x, strip.y + 5, 260, 20), UITheme.Colored(a != null ? a.name : "—", Enamel.Ivory), new GUIStyle(theme.Label) { wordWrap = false });
            x += Mathf.Min(260f, theme.Label.CalcSize(new GUIContent(a != null ? a.name : "—")).x) + 12f;
            x = Chip(x, strip.y + 4, powered ? "питание есть" : "нет питания", powered ? UITheme.Green : UITheme.Red);
            if (m.Broken) Chip(x, strip.y + 4, "неисправно", UITheme.Amber);
            GUI.Label(new Rect(strip.x, strip.y + 5, strip.width, 20), UITheme.Colored(Sim.Player.Name + " · " + Sim.Player.JobName + " · " + Sim.TimeText, UITheme.Dim), theme.Right);
            theme.Fill(new Rect(strip.x, strip.yMax + 6, strip.width, 1), Color.Lerp(Enamel.Body, Color.white, 0.08f));
            b = new Rect(b.x, b.y + 44, b.width, b.height - 44);
        }

        void DrawEngine(Machine m, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Выработка: <b>" + Sim.Generation.ToString("0") + " кВт</b>   Потребление: " + Sim.Demand.ToString("0") + " кВт", theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, 200, 18), "Заряд SMES", theme.Dimmed);
            theme.Bar(new Rect(b.x + 120, y + 5, b.width - 120, 8), Sim.SmesCapacity > 0f ? Sim.SmesCharge / Sim.SmesCapacity : 0f, UITheme.Amber);
            y += 26;
            GUI.Label(new Rect(b.x, y, 200, 18), "Целостность", theme.Dimmed);
            theme.Bar(new Rect(b.x + 120, y + 5, b.width - 120, 8), Sim.SmIntegrity / 100f, Sim.SmIntegrity < 50f ? UITheme.Red : UITheme.Teal);
            y += 22;
            // the supermatter monitor (BM ui_data): EER, temperature, moles, power ratio, gas composition
            string comp = "";
            for (int g = 0; g < 7; g++) if (Sim.SmComp[g] >= 0.005f) comp += StationSim.SmGasNames[g] + " " + Mathf.RoundToInt(Sim.SmComp[g] * 100f) + "%  ";
            GUI.Label(new Rect(b.x, y, b.width, 20), "Целостность <b>" + Sim.SmIntegrity.ToString("0.0") + "%</b>   EER <b>" + Sim.SmPower.ToString("0") + "</b>   " + Sim.SmTemp.ToString("0") + " K   " + Sim.SmCombined.ToString("0.0") + " моль   эмиттеров " + Sim.SmEmitters, theme.Small);
            y += 20;
            GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Газ: " + (comp.Length > 0 ? comp : "нет") + "  · коллекторы " + Sim.CollectorOutput.ToString("0") + " кВт" + (Sim.SmCountdown >= 0f ? "   · РАССЛОЕНИЕ ЧЕРЕЗ " + Mathf.CeilToInt(Sim.SmCountdown) + " с" : ""), Sim.SmCountdown >= 0f ? UITheme.Red : UITheme.Dim), theme.Small);
            y += 26;
            if (Sim.EngineDestroyed) { GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Кристалл суперматерии уничтожен.", UITheme.Red), theme.Label); return; }
            bool engi = HasAccess(10) || Sim.Player.Department == "engineering";
            GUI.enabled = engi;
            if (GUI.Button(new Rect(b.x, y, 220, 30), Sim.EmittersOn ? "Выключить эмиттеры" : "Включить эмиттеры", Sim.EmittersOn ? theme.Button : theme.ButtonPrimary))
            {
                Sim.SetEmitters(!Sim.EmittersOn, Sim.Player);
                StationTask t = Sim.Tasks.Find(x => !x.Done && x.Kind == TaskKind.StartEngine);
                if (t != null && Sim.EmittersOn) Sim.CompleteTask(Sim.Player, t);
            }
            // WhiteMoon delam SCRAM: arm, then confirm
            if (!Sim.ScramUsed)
            {
                bool armed = Sim.ScramArmedUntil > Sim.Elapsed;
                string lbl = Sim.ScramAvailable ? (armed ? "ПОДТВЕРДИТЬ ПОДАВЛЕНИЕ" : "Подавление расслоения") : "Подавление (буфер просрочен)";
                if (GUI.Button(new Rect(b.x + 500, y, 230, 30), lbl, armed ? theme.ButtonPrimary : theme.Button)) Toast(Sim.ScramPress(Sim.Player));
            }
            if (GUI.Button(new Rect(b.x + 230, y, 260, 30), "Запустить контур (гаечный ключ)", theme.Button))
            {
                if (Sim.Player.HasTool("wrench")) game.StartAction("Настройка контура охлаждения", 5f, () => { Sim.EngineStartup(Sim.Player); Toast("Насосы на максимум, фильтры на N₂, морозильники на минимум, коллекторы с плазмой."); });
                else Toast("Нужен гаечный ключ.");
            }
            GUI.enabled = true;
            if (!engi) GUI.Label(new Rect(b.x, y + 36, b.width, 18), UITheme.Colored("Управление доступно инженерам.", UITheme.Amber), theme.Small);
            y += 46;
            if (m.Cls == "emitter")
            {
                // this emitter on its own (BM emitter ui: toggle_power; the status display "one beam each N seconds")
                bool eOn = Sim.EmitterSwitchedOn(m), eFiring = Sim.EmitterActive(m);
                GUI.Label(new Rect(b.x, y + 6, b.width - 170, 20), "Этот эмиттер: " + (eFiring ? UITheme.Colored("стреляет", UITheme.Teal) : eOn ? UITheme.Colored("включён, нет питания", UITheme.Amber) : UITheme.Colored("выключен", UITheme.Dim))
                    + (eFiring ? UITheme.Colored("  · следующий луч через " + Sim.EmitterNextShot(m).ToString("0.0") + " с", UITheme.Dim) : ""), theme.Label);
                GUI.enabled = engi;
                if (GUI.Button(new Rect(b.xMax - 160, y, 160, 30), eOn ? "Выключить его" : "Включить его", eOn ? theme.Button : theme.ButtonPrimary)) Toast(Sim.ToggleEmitter(Sim.Player, m));
                GUI.enabled = true;
                y += 38;
                GUI.Label(new Rect(b.x, y, b.width, 36), UITheme.Colored("Серия из трёх лучей через 2 с, затем пауза 2–10 с. Луч проходит стекло, обжигает людей и поворачивается рефлекторами (клик по зеркалу, с Shift — против часовой). Выстрелов за смену: " + Sim.EmitterShots + ".", UITheme.Dim), theme.Small);
                y += 40;
            }
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Эмиттеры питают кристалл, он даёт энергию станции. Кристалл постепенно греется: без обслуживания он расслоится и взорвётся. Без двигателя станция живёт на SMES, затем гаснет свет и встают машины.", UITheme.Dim), theme.Small);
        }

        static readonly string[] ChannelNames = { "Оборудование", "Освещение", "Окружение (воздух, двери)" };
        static readonly string[] ChannelModes = { "Выкл", "Вкл", "Авто" };

        bool EngineerAccess { get { return HasAccess(11) || Sim.Player.Department == "engineering" || HasAccess(19); } }

        /// <summary>APC (BM ui): the cell, the net it hangs on, the area load and the three channels.</summary>
        void DrawApc(Machine m, Rect b)
        {
            StationArea a = Sim.Map.File.areas[m.Area];
            PowerNet net = Sim.NetOf(m.Net);
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Зона: <b>" + a.name + "</b>", theme.Label);
            y += 26;
            string ext = net == null ? UITheme.Colored("не подключён к сети — кабель под щитком перерезан или не проложен", UITheme.Red)
                       : m.Supplied >= 0.999f ? UITheme.Colored("сеть даёт полную мощность", UITheme.Green)
                       : m.Supplied > 0f ? UITheme.Colored("сеть даёт " + Mathf.RoundToInt(m.Supplied * 100f) + "% — дефицит", UITheme.Amber)
                       : UITheme.Colored("сеть обесточена", UITheme.Red);
            GUI.Label(new Rect(b.x, y, b.width, 20), "Внешнее питание: " + ext, theme.Small);
            y += 24;
            float cell = m.Capacity > 0f ? m.Charge / m.Capacity : 0f;
            GUI.Label(new Rect(b.x, y, 160, 20), "Батарея APC", theme.Dimmed);
            theme.Bar(new Rect(b.x + 160, y + 6, b.width - 260, 8), cell, cell < 0.15f ? UITheme.Red : cell < 0.3f ? UITheme.Amber : UITheme.Green);
            GUI.Label(new Rect(b.xMax - 96, y, 96, 20), Mathf.RoundToInt(cell * 100f) + "% " + (m.Supplied >= 0.999f && cell < 1f ? "▲" : m.Supplied < 0.999f ? "▼" : ""), theme.Right);
            y += 24;
            GUI.Label(new Rect(b.x, y, b.width, 20), "Нагрузка зоны: <b>" + m.Load.ToString("0.0") + " кВт</b>" + UITheme.Colored(cell < 1f && m.Supplied < 0.999f && m.Load > 0f ? "   батареи хватит на ~" + Mathf.RoundToInt(m.Charge / Mathf.Max(0.1f, m.Load * (1f - m.Supplied)) / 60f) + " мин" : "", UITheme.Dim), theme.Small);
            y += 30;
            bool eng = EngineerAccess || m.Emagged;   // an emagged APC: the interface is unlocked
            for (int ch = 0; ch < 3; ch++)
            {
                GUI.Label(new Rect(b.x, y + 4, 230, 20), ChannelNames[ch], theme.Label);
                GUI.Label(new Rect(b.x + 232, y + 4, 90, 20), m.ChannelPowered[ch] ? UITheme.Colored("● есть", UITheme.Green) : UITheme.Colored("● нет", UITheme.Red), theme.Small);
                GUI.enabled = eng;
                for (int mode = 0; mode < 3; mode++)
                    if (GUI.Button(new Rect(b.x + 330 + mode * 82, y, 78, 26), ChannelModes[mode], m.Channel[ch] == mode ? theme.TabActive : theme.Button)) { m.Channel[ch] = mode; Sim.Sfx("button", m.Center); }
                GUI.enabled = true;
                y += 32;
            }
            y += 6;
            GUI.enabled = eng;
            if (GUI.Button(new Rect(b.x, y, 220, 30), m.On ? "Главный рубильник: ВЫКЛ" : "Главный рубильник: ВКЛ", m.On ? theme.ButtonDanger : theme.ButtonPrimary)) { m.On = !m.On; Sim.Sfx("button", m.Center); Sim.UpdateAreaPower(); }
            GUI.enabled = true;
            if (!eng) GUI.Label(new Rect(b.x + 230, y + 6, b.width - 230, 20), UITheme.Colored("Интерфейс заблокирован: нужен доступ инженеров.", UITheme.Amber), theme.Small);
            y += 40;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Авто: при нехватке сети батарея отключает сначала оборудование (30%), затем свет (15%), затем воздух и двери (5%). Без кабеля под щитком зона живёт только на батарее.", UITheme.Dim), theme.Small);
        }

        /// <summary>SMES: stored energy, input from the terminal net and output to the net under it.</summary>
        void DrawSmes(Machine m, Rect b)
        {
            float y = b.y;
            float f = m.Capacity > 0f ? m.Charge / m.Capacity : 0f;
            GUI.Label(new Rect(b.x, y, 160, 20), "Заряд", theme.Dimmed);
            theme.Bar(new Rect(b.x + 160, y + 6, b.width - 260, 8), f, UITheme.Amber);
            GUI.Label(new Rect(b.xMax - 96, y, 96, 20), Mathf.RoundToInt(f * 100f) + "%", theme.Right);
            y += 30;
            bool eng = EngineerAccess;
            PowerNet nin = Sim.NetOf(m.NetIn), nout = Sim.NetOf(m.Net);
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Вход</b> (терминал): " + (nin == null ? UITheme.Colored("не подключён", UITheme.Red) : "сеть #" + nin.Id + ", излишек " + nin.Surplus.ToString("0") + " кВт") + "   приём " + m.InputNow.ToString("0") + " кВт", theme.Small);
            y += 24;
            GUI.enabled = eng;
            if (GUI.Button(new Rect(b.x, y, 120, 26), m.InputOn ? "Зарядка: ВКЛ" : "Зарядка: ВЫКЛ", m.InputOn ? theme.ButtonPrimary : theme.Button)) m.InputOn = !m.InputOn;
            GUI.Label(new Rect(b.x + 130, y + 4, 140, 20), "Предел " + m.InputLevel.ToString("0") + " кВт", theme.Small);
            m.InputLevel = Mathf.Round(theme.Slider(new Rect(b.x + 270, y + 6, b.width - 280, 16), m.InputLevel, 0f, 200f));
            y += 36;
            GUI.enabled = true;
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Выход</b>: " + (nout == null ? UITheme.Colored("не подключён", UITheme.Red) : "сеть #" + nout.Id + ", нагрузка " + nout.Demand.ToString("0") + " кВт") + "   отдача " + m.OutputNow.ToString("0") + " кВт", theme.Small);
            y += 24;
            GUI.enabled = eng;
            if (GUI.Button(new Rect(b.x, y, 120, 26), m.OutputOn ? "Отдача: ВКЛ" : "Отдача: ВЫКЛ", m.OutputOn ? theme.ButtonPrimary : theme.Button)) m.OutputOn = !m.OutputOn;
            GUI.Label(new Rect(b.x + 130, y + 4, 140, 20), "Предел " + m.OutputLevel.ToString("0") + " кВт", theme.Small);
            m.OutputLevel = Mathf.Round(theme.Slider(new Rect(b.x + 270, y + 6, b.width - 280, 16), m.OutputLevel, 0f, 200f));
            GUI.enabled = true;
            y += 40;
            if (!eng) GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Управление доступно инженерам.", UITheme.Amber), theme.Small);
            if (m.Charge > 0f && m.OutputNow > 0f) GUI.Label(new Rect(b.x, y + 22, b.width, 20), UITheme.Colored("При такой отдаче заряда хватит на ~" + Mathf.RoundToInt(m.Charge / m.OutputNow / 60f) + " мин.", UITheme.Dim), theme.Small);
        }

        /// <summary>Power monitor console: the main net, every SMES and the APCs that are starving.</summary>
        void DrawPowerMonitor(Rect b)
        {
            PowerNet main = Sim.MainNet;
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Основная сеть: " + (main == null ? UITheme.Colored("нет", UITheme.Red) : "доступно <b>" + main.Supply.ToString("0") + " кВт</b>, нагрузка " + main.Demand.ToString("0") + " кВт" + (main.Ratio < 0.999f ? UITheme.Colored("  дефицит " + Mathf.RoundToInt((1f - main.Ratio) * 100f) + "%", UITheme.Red) : UITheme.Colored("  в норме", UITheme.Green))), theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Выработка всех источников " + Sim.Generation.ToString("0") + " кВт · двигатель " + (Sim.EmittersOn ? "работает" : "остановлен") + " · запас SMES " + Mathf.RoundToInt(Sim.SmesCapacity > 0f ? Sim.SmesCharge / Sim.SmesCapacity * 100f : 0f) + "%", UITheme.Dim), theme.Small);
            y += 26;
            List<Machine> apcs = Sim.MachinesOf("apc").FindAll(a => a.Broken || !a.On || a.Supplied < 0.999f || a.Charge < a.Capacity * 0.5f);
            apcs.Sort((p, q) => (p.Charge / Mathf.Max(1f, p.Capacity)).CompareTo(q.Charge / Mathf.Max(1f, q.Capacity)));
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>SMES</b>", theme.H2);
            y += 22;
            foreach (Machine s in Sim.MachinesOf("smes"))
            {
                if (y > b.y + b.height * 0.5f) break;
                StationArea sa = Sim.Map.File.areas[s.Area];
                GUI.Label(new Rect(b.x, y, b.width, 18), sa.name + "  " + Mathf.RoundToInt(s.Charge / Mathf.Max(1f, s.Capacity) * 100f) + "%  " + UITheme.Colored("вход " + s.InputNow.ToString("0") + " · выход " + s.OutputNow.ToString("0") + " кВт" + (s.NetIn < 0 ? " · нет терминала" : ""), UITheme.Dim), theme.Small);
                y += 19;
            }
            y += 6;
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Проблемные APC</b> (" + apcs.Count + ")", theme.H2);
            y += 22;
            foreach (Machine a in apcs)
            {
                if (y > b.yMax - 20) break;
                string st = a.Broken ? UITheme.Colored("неисправен", UITheme.Red) : !a.On ? UITheme.Colored("выключен", UITheme.Amber) : a.Net < 0 ? UITheme.Colored("нет кабеля", UITheme.Red) : a.Supplied < 0.999f ? UITheme.Colored("дефицит", UITheme.Amber) : "заряжается";
                GUI.Label(new Rect(b.x, y, b.width, 18), Sim.Map.File.areas[a.Area].name + "  " + Mathf.RoundToInt(a.Charge / Mathf.Max(1f, a.Capacity) * 100f) + "%  " + st, theme.Small);
                y += 19;
            }
        }

        static string GasLine(GasMix g) { return g == null ? UITheme.Colored("не подключено", UITheme.Red) : g.Describe(); }

        /// <summary>One atmospherics device: what is on each node, on/off and the target pressure (BM tgui of pumps, vents, filters).</summary>
        void DrawAtmosDevice(Machine m, Rect b)
        {
            float y = b.y;
            bool atmos = HasAccess(24) || HasAccess(10) || Sim.Player.Department == "engineering";
            string[] labels;
            switch (m.Cls)
            {
                case "pump": labels = new[] { "Вход", "Выход", null }; break;
                case "valve": labels = new[] { "Сторона 1", "Сторона 2", null }; break;
                case "filter": labels = new[] { "Вход", "Остаток", "Отфильтровано (" + (m.Info.gas ?? "") + ")" }; break;
                case "mixer": labels = new[] { "Вход 1", "Выход", "Вход 2" }; break;
                default: labels = new[] { "Труба", null, null }; break;
            }
            GasMix[] nets = { Sim.PipeNet(m.PipeA), Sim.PipeNet(m.PipeB), Sim.PipeNet(m.PipeC) };
            for (int k = 0; k < 3; k++)
            {
                if (labels[k] == null) continue;
                GUI.Label(new Rect(b.x, y, b.width, 20), "<b>" + labels[k] + ":</b> " + GasLine(nets[k]), theme.Small);
                y += 22;
            }
            if (m.Cls == "canister" && m.Gas != null) { GUI.Label(new Rect(b.x, y, b.width, 20), "<b>В канистре:</b> " + m.Gas.Describe(), theme.Small); y += 22; }
            if (m.Cls == "vent" || m.Cls == "scrubber" || m.Cls == "injector" || m.Cls == "miner" || m.Cls == "canister")
            {
                int i = Sim.Map.Index(m.X, m.Y);
                GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Воздух рядом:</b> " + Sim.Atmos.Pressure(i).ToString("0") + " кПа", theme.Small);
                y += 22;
            }
            y += 8;
            GUI.enabled = atmos;
            string onLabel = m.Cls == "valve" ? (m.On ? "Вентиль: ОТКРЫТ" : "Вентиль: ЗАКРЫТ") : m.Cls == "canister" ? (m.Info.on ? "Выпуск: ОТКРЫТ" : "Выпуск: ЗАКРЫТ") : (m.On ? "Включено" : "Выключено");
            if (GUI.Button(new Rect(b.x, y, 200, 30), onLabel, (m.Cls == "canister" ? m.Info.on : m.On) ? theme.ButtonPrimary : theme.Button))
            {
                if (m.Cls == "canister") m.Info.on = !m.Info.on; else m.On = !m.On;
                Sim.Sfx("button", m.Center);
            }
            if (m.Cls == "thermo")
            {
                GUI.Label(new Rect(b.x + 216, y + 6, b.width - 230, 20), "Цель: <b>" + m.Target.ToString("0.##") + " K</b> (" + (m.Target - 273.15f).ToString("0.#") + " °C)" +
                          UITheme.Colored("   диапазон " + m.TMin.ToString("0.##") + "–" + m.TMax.ToString("0.##") + " K", UITheme.Dim), theme.Small);
                float nt = theme.Slider(new Rect(b.x + 216, y + 26, b.width - 230 - 180, 16), m.Target, m.TMin, m.TMax);
                if (Mathf.Abs(nt - m.Target) > 0.01f) Sim.SetThermoTarget(m, Mathf.Round(nt));
                if (GUI.Button(new Rect(b.xMax - 170, y + 18, 170, 26), StationSim.IsFreezer(m) ? "Минимум (" + m.TMin.ToString("0") + " K)" : "Максимум (" + m.TMax.ToString("0") + " K)", theme.Button))
                    Toast(Sim.SetThermoTarget(m, StationSim.IsFreezer(m) ? m.TMin : m.TMax));
                GUI.Label(new Rect(b.x, y + 48, b.width, 20), UITheme.Colored("Теплоёмкость " + m.HeatCap.ToString("0") + " Дж/К · потребляет сейчас " + (m.On ? m.Draw : 0f).ToString("0.#") + " кВт", UITheme.Dim), theme.Small);
            }
            if (m.Cls == "pump" || m.Cls == "vent" || m.Cls == "canister")
            {
                bool vol = StationSim.IsVolumePump(m);
                GUI.Label(new Rect(b.x + 216, y + 6, 260, 20), vol ? "Перекачка: " + m.Target.ToString("0") + " л/с" : (m.Cls == "vent" ? "Давление в комнате: " : m.Cls == "canister" ? "Выпускать до: " : StationSim.IsPassiveGate(m) ? "Пропускать до: " : "Целевое давление: ") + m.Target.ToString("0") + " кПа", theme.Small);
                m.Target = Mathf.Round(theme.Slider(new Rect(b.x + 216, y + 26, b.width - 230, 16), m.Target, 0f, vol ? StationSim.MaxTransferRate : m.Cls == "pump" ? 4500f : 1000f));
            }
            GUI.enabled = true;
            y += 56;
            if (!atmos) GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Управление доступно атмосферным техникам и инженерам.", UITheme.Amber), theme.Small);
            GUI.Label(new Rect(b.x, y + 22, b.width, 60), UITheme.Colored(AtmosHelp(m.Cls), UITheme.Dim), theme.Small);
        }

        static string AtmosHelp(string cls)
        {
            switch (cls)
            {
                case "thermo": return "Термомашина каждую секунду смешивает с газом в трубе свою теплоёмкость при целевой температуре: чем больше газа, тем медленнее. Пока она меняет температуру, тянет теплоёмкость × ΔT / 10 Вт.";
                case "pump": return "Насос гонит газ со входа на выход, пока давление на выходе не дойдёт до целевого.";
                case "valve": return "Открытый вентиль соединяет две трубы, давление выравнивается.";
                case "filter": return "Фильтр отделяет один газ в боковую трубу, остальное проходит дальше.";
                case "vent": return "Вентиляция берёт воздух из распределительной магистрали и держит давление в комнате. Сифон в баке, наоборот, тянет газ в трубу.";
                case "scrubber": return "Скруббер вытягивает CO₂ и плазму из комнаты в трубу отходов.";
                case "injector": return "Инжектор выпускает газ из трубы в клетку: в бак, в камеру сгорания или в космос.";
                case "connector": return "Порт: поставьте канистру сверху, и газ выровняется с трубой.";
                case "miner": return "Газовый майнер пополняет бак своим газом.";
                default: return "";
            }
        }

        /// <summary>Atmospherics control console: the loops and the main pumps of the air chain.</summary>
        void DrawAtmosConsole(Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Распределительная магистраль:</b> " + GasLine(Sim.DistroNet), theme.Small);
            y += 22;
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Магистраль отходов:</b> " + GasLine(Sim.WasteNet), theme.Small);
            y += 30;
            bool atmos = HasAccess(24) || HasAccess(10) || Sim.Player.Department == "engineering";
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Насосы атмоса</b>", theme.H2);
            y += 24;
            foreach (Machine p in Sim.MachinesOf("pump"))
            {
                if (y > b.yMax - 30) break;
                string n = p.Name;
                if (!(n.Contains("Distro") || n.Contains("Air") || n.Contains("Waste") || n.Contains("Mix"))) continue;
                GUI.Label(new Rect(b.x, y + 4, 230, 20), n, theme.Small);
                GUI.enabled = atmos;
                if (GUI.Button(new Rect(b.x + 236, y, 86, 24), p.On ? "Вкл" : "Выкл", p.On ? theme.ButtonPrimary : theme.Button)) { p.On = !p.On; Sim.Sfx("button", Sim.Player.Position); }
                GUI.Label(new Rect(b.x + 330, y + 4, 90, 20), p.Target.ToString("0") + " кПа", theme.Small);
                p.Target = Mathf.Round(theme.Slider(new Rect(b.x + 420, y + 6, b.width - 430, 14), p.Target, 0f, 4500f));
                GUI.enabled = true;
                y += 28;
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

        Vector2 vendScroll;

        /// <summary>Vending machine with the stock BlueMoon gives it (products + premium), counted down as it sells.</summary>
        void DrawVending(Machine m, Rect b)
        {
            if (m.Type == AdultCatalog.Vendor)
            {
                DrawLustWish(m, b);
                return;
            }
            int price = StationSim.PriceOf(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Ваш баланс: <b>" + Sim.Player.Credits + " кр.</b>" + (price == 0 ? UITheme.Colored("   · отдел: бесплатно по доступу", UITheme.Dim) : ""), theme.Label);
            List<VendProduct> stock = m.Stock.FindAll(v => ContentDB.Instance.Item(v.type) != null);
            if (stock.Count == 0) { GUI.Label(new Rect(b.x, b.y + 30, b.width, 20), UITheme.Colored("Автомат пуст.", UITheme.Dim), theme.Label); return; }
            Rect view = new Rect(b.x, b.y + 28, b.width, b.height - 28);
            vendScroll = GUI.BeginScrollView(view, vendScroll, new Rect(0, 0, view.width - 20, stock.Count * 44));
            float y = 0;
            foreach (VendProduct v in stock)
            {
                ItemDef d = ContentDB.Instance.Item(v.type);
                Rect row = new Rect(0, y, view.width - 22, 40);
                theme.BoxLight(row);
                theme.Sprite(new Rect(row.x + 4, row.y + 4, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(row.x + 44, row.y + 4, row.width - 240, 18), d.name, theme.Small);
                GUI.Label(new Rect(row.x + 44, row.y + 20, row.width - 240, 16), UITheme.Colored("осталось: " + v.amount, v.amount > 0 ? UITheme.Dim : UITheme.Red), Mini(theme.Label));
                GUI.enabled = v.amount > 0 && Sim.Player.Credits >= price;
                if (GUI.Button(new Rect(row.xMax - 140, row.y + 6, 132, 28), price > 0 ? "Купить · " + price : "Взять", theme.Button))
                {
                    string r = Sim.Vend(Sim.Player, m, v);
                    if (r != null) Toast(r); else game.Sound.Click();
                }
                GUI.enabled = true;
                y += 44;
            }
            GUI.EndScrollView();
        }

        static readonly string[] LustWishTabs = { "Все", "Одежда", "Бондаж", "Игрушки", "Защита" };
        int lustWishTab;
        Vector2 lustWishScroll;

        void DrawLustWish(Machine m, Rect b)
        {
            CrewMember customer = Sim.Player;
            GUI.Label(new Rect(b.x, b.y, b.width, 24), "Баланс: <b>" + customer.Credits + " кр.</b>", theme.Right);
            float tabWidth = Mathf.Min(118f, b.width / LustWishTabs.Length);
            for (int i = 0; i < LustWishTabs.Length; i++)
                if (GUI.Button(new Rect(b.x + i * tabWidth, b.y + 28, tabWidth - 4, 30), LustWishTabs[i],
                    i == lustWishTab ? theme.TabActive : theme.Tab))
                {
                    lustWishTab = i;
                    lustWishScroll = Vector2.zero;
                }

            var stock = new List<VendProduct>();
            foreach (VendProduct product in m.Stock)
            {
                ItemDef item = Sim.Content.Item(product.type);
                if (item == null) continue;
                int tab = AdultCatalog.ShopTab(item);
                if (lustWishTab == 0 || lustWishTab == tab) stock.Add(product);
            }
            if (stock.Count == 0)
            {
                GUI.Label(new Rect(b.x + 8, b.y + 70, b.width - 16, 24), "В этой категории пока нет товаров.", theme.Dimmed);
                return;
            }

            Rect view = new Rect(b.x, b.y + 70, b.width, Mathf.Max(1f, b.height - 70));
            const float gap = 10f, height = 124f;
            float contentWidth = view.width - 20f;
            int columns = Mathf.Max(1, Mathf.FloorToInt((contentWidth + gap) / (164f + gap)));
            int rows = (stock.Count + columns - 1) / columns;
            float width = (contentWidth - (columns - 1) * gap) / columns;
            lustWishScroll = GUI.BeginScrollView(view, lustWishScroll, new Rect(0, 0, contentWidth, rows * (height + gap) - gap));

            int price = StationSim.PriceOf(m);
            bool panelEnabled = GUI.enabled;
            GUIStyle titleStyle = new GUIStyle(theme.Center) { wordWrap = true, alignment = TextAnchor.UpperCenter };
            for (int i = 0; i < stock.Count; i++)
            {
                VendProduct product = stock[i];
                ItemDef item = Sim.Content.Item(product.type);
                Rect card = new Rect(i % columns * (width + gap), i / columns * (height + gap), width, height);
                GUI.enabled = panelEnabled && product.amount > 0 && customer.Credits >= price;
                bool buy = GUI.Button(card, new GUIContent("", item.desc), theme.Button);
                GUI.enabled = panelEnabled;

                Rect priceTag = new Rect(card.xMax - 67, card.y + 7, 59, 22);
                theme.Fill(priceTag, new Color(0.04f, 0.12f, 0.16f));
                GUI.Label(priceTag, UITheme.Colored(price > 0 ? price + " кр." : "Бесплатно", UITheme.NeonCyan), theme.Center);
                if (product.amount <= 0)
                    GUI.Label(new Rect(card.x + 8, card.y + 8, 82, 20), UITheme.Colored("Распродано", UITheme.Red), theme.Small);
                theme.Sprite(new Rect(card.center.x - 32, card.y + 25, 64, 64), Sim.Content.ItemSprite(item));
                GUI.Label(new Rect(card.x + 8, card.y + 92, card.width - 16, 30), item.name, titleStyle);

                if (buy)
                {
                    string error = Sim.Vend(customer, m, product);
                    if (error != null) Toast(error);
                    else { game.Sound.Click(); Toast("Куплено: " + item.name); }
                }
            }
            GUI.EndScrollView();
        }

        /// <summary>Brig cell timer (BM door_timer): shows the prisoner and the sentence; security can release or adjust.</summary>
        void DrawBrigTimer(Machine m, Rect b)
        {
            BrigCell cell = Sim.BrigCells.Find(c => c.Timer == m);
            if (cell == null) { GUI.Label(new Rect(b.x, b.y, b.width, 20), UITheme.Colored("Таймер не подключён к камере.", UITheme.Dim), theme.Label); return; }
            bool access = Sim.Player.Access.Has(2) || Sim.Player.Access.Has(3);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "<b>" + cell.Name + "</b> · дверей: " + cell.Doors.Count + " · площадь камеры: " + cell.Floor.Count + " клеток", theme.Label);
            float y = b.y + 34;
            if (cell.Prisoner == null)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored(cell.OpenTimer > 0f ? "Камера открыта ещё " + Mathf.CeilToInt(cell.OpenTimer) + " с." : "Камера свободна.", UITheme.Dim), theme.Label);
                return;
            }
            CrewMember pr = cell.Prisoner;
            int left = Mathf.CeilToInt(pr.BrigTimer);
            GUI.Label(new Rect(b.x, y, b.width, 22), "Заключённый: <b>" + pr.Name + "</b> (" + pr.JobName + ")", theme.Label);
            GUI.Label(new Rect(b.x, y + 26, b.width, 40), "<size=28><b>" + (left / 60) + ":" + (left % 60).ToString("00") + "</b></size>", theme.Label);
            y += 76;
            GUI.enabled = access;
            if (GUI.Button(new Rect(b.x, y, 140, 30), "+1 минута", theme.Button)) pr.BrigTimer += 60f;
            if (GUI.Button(new Rect(b.x + 148, y, 140, 30), "−1 минута", theme.Button)) pr.BrigTimer = Mathf.Max(5f, pr.BrigTimer - 60f);
            if (GUI.Button(new Rect(b.x + 296, y, 200, 30), "Освободить сейчас", theme.ButtonDanger)) Sim.ReleaseFromCell(cell, Sim.Player);
            GUI.enabled = true;
            if (!access) GUI.Label(new Rect(b.x, y + 38, b.width, 20), UITheme.Colored("Нужен доступ брига.", UITheme.Amber), theme.Small);
        }


        /// <summary>
        /// Identification console (BM /obj/machinery/computer/card): the HoP or captain picks someone at the desk,
        /// assigns a job (its access comes with it), adds or removes department access, or terminates the card.
        /// </summary>
        /// <summary>
        /// BM solar_control: the panels on this console's grid, what they make, and the tracking (off / auto). The dial
        /// shows the sun's bearing moving round the station and where the panels point.
        /// </summary>
        void DrawSolarControl(Machine m, Rect b)
        {
            int panels = 0, broken = 0;
            foreach (Machine s in Sim.MachinesOf("solar"))
            {
                if (m.Net >= 0 && s.Net != m.Net) continue;
                if (s.Broken) broken++; else panels++;
            }
            float kw = panels * (Sim.SolarsAligned ? 0.9f : 0.35f);
            GUI.Label(new Rect(b.x, b.y, b.width, 24), "<b>" + m.Name + "</b>", theme.H2);
            GUI.Label(new Rect(b.x, b.y + 30, 360, 20), "Панелей в сети: " + panels + (broken > 0 ? UITheme.Colored("  разбито: " + broken, UITheme.Red) : ""), theme.Label);
            GUI.Label(new Rect(b.x, b.y + 54, 360, 20), "Выработка: " + UITheme.Colored(kw.ToString("0.0") + " кВт", UITheme.Green), theme.Label);
            GUI.Label(new Rect(b.x, b.y + 78, 360, 20), "Слежение: " + (Sim.SolarsAligned ? UITheme.Colored("автоматическое", UITheme.Teal) : UITheme.Colored("выключено — панели смотрят мимо солнца", UITheme.Amber)), theme.Label);
            if (GUI.Button(new Rect(b.x, b.y + 110, 180, 30), "Автослежение", Sim.SolarsAligned ? theme.TabActive : theme.ButtonPrimary))
            {
                Sim.SetSolarTracking(true);
                Toast("Панели поворачиваются за солнцем.");
            }
            if (GUI.Button(new Rect(b.x + 190, b.y + 110, 130, 30), "Выключить", theme.Button)) Sim.SetSolarTracking(false);
            // the dial: the sun goes round once in ten minutes, the panels follow it when tracking
            Vector2 c = new Vector2(b.x + 520, b.y + 120);
            float R = 90f;
            UIKit.GlowAt(c, R + 30f, new Color(0.3f, 0.6f, 1f, 0.12f));
            for (int i = 0; i < 48; i++)
            {
                float a = i / 48f * Mathf.PI * 2f;
                theme.Fill(new Rect(c.x + Mathf.Cos(a) * R - 1f, c.y + Mathf.Sin(a) * R - 1f, 2f, 2f), new Color(0.4f, 0.7f, 1f, i % 12 == 0 ? 0.9f : 0.35f));
            }
            float sun = (Time.unscaledTime / 600f) % 1f * Mathf.PI * 2f;
            float aim = Sim.SolarsAligned ? sun : sun + 1.1f;
            UIKit.GlowAt(c + new Vector2(Mathf.Cos(sun), Mathf.Sin(sun)) * R, 18f, new Color(1f, 0.85f, 0.3f, 0.9f));
            for (int i = 0; i < 12; i++)
            {
                Vector2 p = c + new Vector2(Mathf.Cos(aim), Mathf.Sin(aim)) * (i * 6f);
                theme.Fill(new Rect(p.x - 1.5f, p.y - 1.5f, 3f, 3f), new Color(0.4f, 1f, 0.9f, 0.8f));
            }
            GUI.Label(new Rect(c.x - 60, c.y + R + 12, 120, 18), UITheme.Colored("азимут " + Mathf.RoundToInt(sun * Mathf.Rad2Deg) + "°", UITheme.Dim), theme.Center);
        }

        static List<int> AllAccess(CrewMember c)
        {
            List<int> l = new List<int>();
            for (int a = 1; a < 300; a++) if (c.Access.Has(a)) l.Add(a);
            return l;
        }

    }
}
