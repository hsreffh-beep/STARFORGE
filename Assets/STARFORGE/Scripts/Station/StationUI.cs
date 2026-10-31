using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// STARFORGE interface (IMGUI): menus, character editor, HUD, chat, interaction wheel, machine windows and the
    /// admin panel. Split into partial files: core and HUD (here), menus, machine windows, admin.
    /// </summary>
    public partial class StationUI : MonoBehaviour
    {
        StationGame game;
        UITheme theme;
        string chatInput = "";
        bool focusChat;
        int typingStartedFrame = -1;
        public bool Typing { get; private set; }
        public bool PauseOpen { get; private set; }
        bool showManifest, showTasks, showInventory, showOrders, showAdmin;
        string toast;
        float toastUntil;
        Vector2 manifestScroll, chatScroll, taskScroll;
        int chatTab;
        readonly List<Rect> blockers = new List<Rect>();
        readonly List<Rect> nextBlockers = new List<Rect>();

        CrewMember wheelTarget;
        Vector2 wheelCenter;
        List<StationSim.WheelOption> wheelOptions;
        CrewMember orderTarget;
        Machine openMachine;
        string tip;

        /// <summary>The HUD is laid out for 1080 lines and scaled to the window, times the player's interface size.</summary>
        float Scale { get { return game.Settings.UiScale * Mathf.Clamp(Screen.height / 1080f, 0.55f, 2.2f); } }
        float W { get { return Screen.width / Scale; } }
        float H { get { return Screen.height / Scale; } }
        StationSim Sim { get { return game.Sim; } }

        public void Setup(StationGame g) { game = g; }

        public bool ModalOpen
        {
            get { return PauseOpen || chooserItems != null || tileMenu != null || openMachine != null || wheelTarget != null || (showAdmin && adminTyping) || ConsoleOpen || showOrders || (Sim != null && Sim.PlayerDemand != null); }
        }

        public bool PointerOverUI
        {
            get
            {
                if (ModalOpen) return true;
                Vector2 p = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
                foreach (Rect r in blockers) if (r.Contains(p)) return true;
                return false;
            }
        }

        void Block(Rect r) { nextBlockers.Add(r); }

        public void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            toast = text;
            toastUntil = Time.unscaledTime + 3f;
        }

        public void OpenWheel(CrewMember target)
        {
            wheelTarget = target;
            wheelCenter = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
            wheelOptions = Sim.WheelOptions(target);
            game.Sound.Click();
        }

        public void OpenMachine(Machine m)
        {
            openMachine = m;
            machineTab = 0;
            machineScroll = Vector2.zero;
            search = "";
            game.Sound.Click();
        }

        public void ToggleAdmin() { showAdmin = !showAdmin; adminTyping = false; }

        void OpenChat(string prefix)
        {
            Typing = true;
            focusChat = true;
            chatInput = prefix;
            typingStartedFrame = Time.frameCount;
        }
        public void AdminTab(int i) { adminTab = i; }
        public void CloseMachine() { openMachine = null; }
        public void SetMachineTab(int i) { machineTab = i; }
        public void CloseWheel() { wheelTarget = null; }

        public void OpenWheelAt(CrewMember target, Vector2 screen)
        {
            OpenWheel(target);
            wheelCenter = new Vector2(screen.x / Scale, (Screen.height - screen.y) / Scale);
        }

        void Update()
        {
            if (game.Phase != GamePhase.Playing) { Typing = false; PauseOpen = false; return; }
            if (!Typing && !adminTyping && (Keybinds.Down("console") || (Input.GetKeyDown(KeyCode.BackQuote) && !ConsoleOpen))) { ToggleConsole(); return; }
            if (ConsoleOpen) return;
            if (Typing) return;
            RunBoundKeys();
            // BM client and admin keys: F1 help, F2 screenshot, F5 aghost, F6 player panel, F7 buildmode, F8 invisimin,
            // F9 tags, F11 fullscreen, F12 minimal HUD.
            if (!adminTyping)
            {
                if (Keybinds.Down("help")) ShowHelp = !ShowHelp;
                if (Keybinds.Down("screenshot")) TakeScreenshot();
                if (Keybinds.Down("aghost")) { game.ToggleAGhost(); Toast(game.AGhost ? "Админ-призрак: WASD — лететь, клик по человеку — панель игрока. F5 — вернуться." : "Вы снова в теле."); }
                if (Keybinds.Down("playerpanel")) ToggleAdmin();
                if (Keybinds.Down("buildmode")) { BuildMode = BuildMode < 0 ? 0 : -1; Toast(BuildMode < 0 ? "Buildmode выключен." : "Buildmode: " + BuildModeNames[BuildMode]); }
                if (Keybinds.Down("invisimin")) { Sim.AdminInvisible = !Sim.AdminInvisible; Toast(Sim.AdminInvisible ? "Невидимость админа: экипаж вас не замечает." : "Невидимость выключена."); }
                if (Keybinds.Down("tags")) { showAdmin = true; adminTab = System.Array.IndexOf(AdminTabs, "Метки"); }
                if (Keybinds.Down("fullscreen")) Screen.fullScreen = !Screen.fullScreen;
                if (Keybinds.Down("minhud")) MinimalHud = !MinimalHud;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (ShowHelp) { ShowHelp = false; return; }
                if (BuildMode >= 0) { BuildMode = -1; return; }
                if (wheelTarget != null) wheelTarget = null;
                else if (openMachine != null) openMachine = null;
                else if (showOrders) showOrders = false;
                else if (showAdmin) showAdmin = false;
                else PauseOpen = !PauseOpen;
                return;
            }
            if (PauseOpen || adminTyping) return;
            if (Sim.PlayerDemand != null)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1)) Sim.PlayerRespond(true);
                else if (Input.GetKeyDown(KeyCode.Alpha2)) Sim.PlayerRespond(false);
                return;
            }
            if (Keybinds.Down("say") || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) OpenChat("");
            else if (Keybinds.Down("whisper")) OpenChat("# ");
            else if (Keybinds.Down("emote")) OpenChat("* ");
            else if (Input.GetKeyDown(KeyCode.Semicolon) && Keybinds.CurrentMods() == 0) OpenChat("; ");
            else if (Keybinds.Down("manifest")) showManifest = !showManifest;
            else if (Keybinds.Down("tasks")) showTasks = !showTasks;
            else if (Keybinds.Down("inventory")) showInventory = !showInventory;
            else if (Keybinds.Down("orders") && Sim.Player.Job != null && Sim.Player.Job.head) { showOrders = !showOrders; orderTarget = null; }
        }

        void OnGUI()
        {
            if (theme == null) theme = new UITheme();
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            if (Event.current.type == EventType.Layout) nextBlockers.Clear();
            switch (game.Phase)
            {
                case GamePhase.MainMenu: DrawMainMenu(); break;
                case GamePhase.Settings: DrawSettings(); break;
                case GamePhase.Creator: DrawCreator(); break;
                case GamePhase.Jobs: DrawJobs(); break;
                case GamePhase.Loading: DrawLoading(); break;
                case GamePhase.Playing: DrawHud(); break;
            }
            if (game.FadeTimer > 0f) DrawFade();
            DrawTransition();
            if (Event.current.type == EventType.Repaint) { blockers.Clear(); blockers.AddRange(nextBlockers); }
            GUI.matrix = old;
        }

        void DrawFade()
        {
            float a = Mathf.Clamp01(Mathf.Min(game.FadeTimer, 3.5f - game.FadeTimer) * 1.5f);
            theme.Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, a));
            GUIStyle s = new GUIStyle(theme.H1);
            s.alignment = TextAnchor.MiddleCenter;
            s.normal.textColor = new Color(1f, 1f, 1f, a);
            GUI.Label(new Rect(0, H * 0.45f, W, 40), game.FadeText, s);
        }

        // ------------------------------------------------------------ HUD

        void DrawHud()
        {
            StationSim sim = Sim;
            if (sim == null || sim.Player == null) return;
            if (!MinimalHud) DrawWorldReadouts(sim);
            DrawBubbles(sim);
            if (DebugAi) DrawDebugAi();
            if (!MinimalHud) DrawTopBar(sim);
            DrawHotbar(sim);
            DrawChat(sim);
            if (game.CurrentAction != null) DrawAction();
            if (showManifest) DrawManifest(sim);
            if (showTasks) DrawTasks(sim);
            if (showInventory) DrawInventory(sim);
            if (wheelTarget == null && openMachine == null) DrawHover();
            if (game.Dragging && game.DragPerson != null) DrawDragGhost();
            if (craftItem != null) DrawCraft(sim);
            if (showOrders) DrawOrders(sim);
            if (wheelTarget != null) DrawWheel();
            if (openMachine != null) DrawMachine(openMachine);
            if (sim.PlayerDemand != null) DrawDemand(sim);
            if (showAdmin) DrawAdmin();
            if (BuildMode >= 0) DrawBuildmode();
            if (ShowHelp) DrawHelp();
            if (ShowFps) DrawFps();
            if (game.AGhost) GUI.Label(new Rect(0, H - 60, W, 22), UITheme.Colored("АДМИН-ПРИЗРАК · WASD — лететь · клик по человеку — панель игрока · F5 — в тело", UITheme.Amber), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter });
            if (ConsoleOpen) DrawConsole();
            if (toast != null && Time.unscaledTime < toastUntil)
            {
                GUIContent c = new GUIContent(toast);
                float w = Mathf.Min(theme.Toast.CalcSize(c).x + 34, W - 40);
                GUI.Label(new Rect((W - w) * 0.5f, 92, w, 32), c, theme.Toast);
            }
            if (PauseOpen) DrawPause();
        }

        void DrawTopBar(StationSim sim)
        {
            CrewMember me = sim.Player;
            Rect left = new Rect(10, 10, 370, 70);
            theme.Box(left);
            Block(left);
            Color alert = sim.Alert == AlertLevel.Green ? UITheme.Green : (sim.Alert == AlertLevel.Blue ? new Color(0.45f, 0.65f, 1f) : UITheme.Red);
            theme.Fill(new Rect(left.x + 1, left.y + 8, 4, left.height - 16), alert);
            GUI.Label(new Rect(left.x + 14, left.y + 6, 350, 20), "<b>" + sim.StationName + "</b>", theme.H2);
            GUI.Label(new Rect(left.x + 14, left.y + 26, 350, 18), sim.TimeText + "   Код: " + UITheme.Colored(sim.AlertName, alert) + "   " + UITheme.Colored(sim.Frequency, UITheme.Dim), theme.Small);
            StationArea area = sim.Map.AreaAt(me.Cell.x, me.Cell.y);
            float smes = sim.SmesCapacity > 0f ? sim.SmesCharge / sim.SmesCapacity : 0f;
            string power = "SMES " + Mathf.RoundToInt(smes * 100f) + "% " + (sim.Generation >= sim.Demand ? UITheme.Colored("▲", UITheme.Green) : UITheme.Colored("▼", UITheme.Amber));
            GUI.Label(new Rect(left.x + 14, left.y + 46, 350, 18), UITheme.Colored(area != null ? area.name : "", UITheme.Teal) + "   " + power + "   РНД " + Mathf.FloorToInt(sim.ResearchPoints), theme.Small);

            Rect card = new Rect(W - 300, 10, 290, 70);
            theme.Box(card);
            Block(card);
            DepartmentInfo dep = CrewCatalog.Department(me.Department);
            theme.Fill(new Rect(card.x + 1, card.y + 8, 4, card.height - 16), dep.Color);
            GUI.Label(new Rect(card.x + 14, card.y + 6, 270, 20), "<b>" + me.Name + "</b>", theme.H2);
            GUI.Label(new Rect(card.x + 14, card.y + 26, 270, 18), UITheme.Colored(me.JobName, dep.Color) + "   " + me.Credits + " кр.", theme.Small);
            int open = sim.Tasks.FindAll(t => !t.Done && (t.Dept == me.Department || (t.Dept == "atmos" && me.Department == "engineering"))).Count;
            GUI.Label(new Rect(card.x + 14, card.y + 46, 270, 18), UITheme.Colored("J задачи (" + open + ")  Tab экипаж  I рюкзак" + (me.Job != null && me.Job.head ? "  O приказы" : ""), UITheme.Dim), theme.Small);
        }

        static GUIStyle mini;
        static GUIStyle Mini(GUIStyle s)
        {
            if (mini == null) { mini = new GUIStyle(s); mini.fontSize = 10; }
            return mini;
        }

        void SlotBox(Rect r, ItemEntity item, Color border, string label)
        {
            theme.BoxLight(r);
            theme.Fill(new Rect(r.x + 3, r.yMax - 3, r.width - 6, 2), border);
            if (item != null)
            {
                theme.Sprite(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 12), ContentDB.Instance.ItemSprite(item.Def));
                if (r.Contains(Event.current.mousePosition)) Tip(item.Def.name + (item.Amount > 1 ? " ×" + item.Amount : "") + "\n" + item.Def.desc);
            }
            else GUI.Label(new Rect(r.x, r.y + r.height * 0.5f - 8, r.width, 16), UITheme.Colored(label, UITheme.Dim), Mini(theme.Center));
        }

        void Tip(string t) { tip = t; }

        void DrawAction()
        {
            PlayerAction a = game.CurrentAction;
            Rect r = new Rect((W - 260) * 0.5f, H - 120, 260, 32);
            theme.Box(r);
            GUI.Label(new Rect(r.x + 10, r.y + 4, 240, 16), a.Label, theme.Small);
            theme.Bar(new Rect(r.x + 10, r.y + 21, 240, 5), a.Elapsed / a.Duration, UITheme.Teal);
        }

        /// <summary>
        /// Runechat (BM): up to three recent lines float above the head, newest at the bottom, older ones rise and fade.
        /// Emotes are italic and grey; speech is white with a dark outline box.
        /// </summary>
        void DrawBubbles(StationSim sim)
        {
            Camera cam = game.CameraRig.Cam;
            foreach (CrewMember c in sim.Crew)
            {
                if (c.Lines.Count == 0) continue;
                if (sim.Player != null && (c.Position - sim.Player.Position).magnitude > 11f) continue;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(c.Position.x, c.Position.y + 0.95f, 0f));
                if (sp.x < 0 || sp.x > Screen.width || sp.y < 0 || sp.y > Screen.height) continue;
                float y = (Screen.height - sp.y) / Scale;
                for (int i = c.Lines.Count - 1; i >= 0; i--)
                {
                    ChatLine l = c.Lines[i];
                    string text = l.Emote ? "<i>" + UITheme.Colored(c.FirstName + " " + l.Text, new Color(0.82f, 0.84f, 0.92f)) + "</i>" : l.Text;
                    GUIContent content = new GUIContent(text);
                    float w = Mathf.Min(220f, theme.Tooltip.CalcSize(content).x);
                    float h = theme.Tooltip.CalcHeight(content, w);
                    float rise = Mathf.Clamp01(l.Age / 0.25f);
                    float alpha = Mathf.Clamp01((l.Life - l.Age) * 1.5f) * rise * (i == c.Lines.Count - 1 ? 1f : 0.8f);
                    y -= h + 2f;
                    Color oldc = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, alpha);
                    GUI.Label(new Rect(sp.x / Scale - w / 2, y + (1f - rise) * 8f, w, h), content, theme.Tooltip);
                    GUI.color = oldc;
                }
            }
        }

        static readonly string[] ChatTabs = { "Все", "Рация", "Рядом", "Станция" };

        void DrawChat(StationSim sim)
        {
            float w = ChatWidth, h = 250f;
            Rect box = new Rect(10, H - h - 10, w, h);
            theme.Box(box);
            Block(box);
            for (int t = 0; t < ChatTabs.Length; t++)
                if (GUI.Button(new Rect(box.x + 8 + t * 76, box.y + 6, 72, 22), ChatTabs[t], chatTab == t ? theme.TabActive : theme.Tab)) chatTab = t;
            Rect view = new Rect(box.x + 6, box.y + 32, w - 12, h - 70);
            List<GUIContent> shown = new List<GUIContent>();
            foreach (ChatMessage m in sim.Radio.Log)
            {
                if (chatTab == 1 && (m.Local || m.System)) continue;
                if (chatTab == 2 && !m.Local) continue;
                if (chatTab == 3 && !m.System) continue;
                string line;
                if (m.System) line = UITheme.Colored((string.IsNullOrEmpty(m.Channel) ? "" : "[" + m.Channel + "] ") + m.Text, m.Color);
                else if (m.Local) line = UITheme.Colored("<b>" + m.Speaker + "</b> говорит: «" + m.Text + "»", m.Color);
                else line = UITheme.Colored("[" + m.Channel + "] <b>" + m.Speaker + "</b> (" + m.Job + "): " + m.Text, m.Color);
                shown.Add(new GUIContent(UITheme.Colored(m.Time + " ", UITheme.Dim) + line));
            }
            float total = 0f;
            float[] heights = new float[shown.Count];
            for (int i = 0; i < shown.Count; i++) { heights[i] = theme.Small.CalcHeight(shown[i], view.width - 22) + 2; total += heights[i]; }
            bool atBottom = chatScroll.y >= total - view.height - 30f;
            chatScroll = GUI.BeginScrollView(view, chatScroll, new Rect(0, 0, view.width - 18, Mathf.Max(total, view.height)));
            float y = Mathf.Max(0f, view.height - total);
            for (int i = 0; i < shown.Count; i++)
            {
                GUI.Label(new Rect(2, y, view.width - 22, heights[i]), shown[i], theme.Small);
                y += heights[i];
            }
            GUI.EndScrollView();
            if (atBottom) chatScroll.y = total;

            Rect input = new Rect(box.x + 8, box.yMax - 32, w - 16, 26);
            if (Typing)
            {
                GUI.SetNextControlName("chat");
                Event e = Event.current;
                if (Time.frameCount == typingStartedFrame && (e.type == EventType.KeyDown || e.type == EventType.KeyUp)) e.Use();
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    if (chatInput.Trim().Length > 0) sim.PlayerSpeaks(chatInput);
                    chatInput = "";
                    Typing = false;
                    e.Use();
                }
                else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Typing = false; e.Use(); }
                chatInput = GUI.TextField(input, chatInput, 200, theme.Field);
                if (focusChat) { GUI.FocusControl("chat"); focusChat = false; }
            }
            else
            {
                theme.BoxLight(input);
                GUI.Label(new Rect(input.x + 8, input.y + 4, input.width, 18), UITheme.Colored("T — сказать, Y — шёпот, M — эмоут, ; — общая рация, :e :s :m :n — отделы", UITheme.Dim), theme.Small);
            }
        }

        void DrawHover()
        {
            string t = tip;
            tip = null;
            if (t == null && !PointerOverUI && game.CameraRig != null)
            {
                CrewMember c = game.CrewUnderMouse();
                if (c != null && !c.IsPlayer)
                {
                    float op = c.OpinionOf(Sim.Player);
                    t = "<b>" + c.Name + "</b>\n" + UITheme.Colored(c.JobName, CrewCatalog.Department(c.Department).Color) + (c.Dead ? UITheme.Colored("  мёртв(а)", UITheme.Red) : "") +
                        "\nСейчас: " + (string.IsNullOrEmpty(c.ActivityText) ? "свободен" : c.ActivityText) +
                        "\nХарактер: " + c.Traits.Describe() +
                        "\nОтношение к вам: " + Relation(op) + (c.RomanceWith(Sim.Player) > 20f ? UITheme.Colored("  ♥ " + Mathf.RoundToInt(c.RomanceWith(Sim.Player)), new Color(1f, 0.5f, 0.7f)) : "") +
                        (c.IsSilicon ? "\nЗаряд " + Mathf.RoundToInt(c.Charge) + "%  Износ " + Mathf.RoundToInt(100f - c.Integrity) + "%" : "") +
                        UITheme.Colored("\nЛКМ/ПКМ — колесо взаимодействия", UITheme.Dim);
                }
                else
                {
                    Vector2 w = game.MouseWorld();
                    Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
                    ItemEntity it = Sim.NearestFloorItem(w, 0.6f, null);
                    Machine m = Sim.MachineAt(cell);
                    StationTask task = Sim.Tasks.Find(x => !x.Done && x.Cell == cell);
                    if (it != null) t = "<b>" + it.Def.name + "</b>" + UITheme.Colored("\nЛКМ — поднять", UITheme.Dim);
                    else if (m != null && m.Cls != "camera" && m.Cls != "vent" && m.Cls != "scrubber")
                        t = "<b>" + m.Name + "</b>" + (m.Broken ? UITheme.Colored("\nнеисправен", UITheme.Red) : "") + (Sim.AreaPowered(m.Area) ? "" : UITheme.Colored("\nнет питания", UITheme.Amber)) + UITheme.Colored("\nЛКМ рядом — использовать", UITheme.Dim);
                    else if (task != null) t = "<b>" + StationSim.TaskName(task.Kind) + "</b>\n" + task.Text;
                }
            }
            if (t == null) return;
            Vector2 mp = Event.current.mousePosition;
            float tw = 280, th = theme.Tooltip.CalcHeight(new GUIContent(t), tw);
            GUI.Label(new Rect(Mathf.Min(mp.x + 18, W - tw - 4), Mathf.Min(mp.y + 18, H - th - 4), tw, th), t, theme.Tooltip);
        }

        static string Relation(float op)
        {
            if (op > 50f) return UITheme.Colored("дружеское", UITheme.Green);
            if (op > 15f) return UITheme.Colored("хорошее", UITheme.Green);
            if (op < -40f) return UITheme.Colored("враждебное", UITheme.Red);
            if (op < -10f) return UITheme.Colored("плохое", UITheme.Amber);
            return "нейтральное";
        }

        // ------------------------------------------------------------ wheel

        void DrawWheel()
        {
            CrewMember t = wheelTarget;
            if (t == null || wheelOptions == null) return;
            theme.Fill(new Rect(0, 0, W, H), new Color(0f, 0.01f, 0.02f, 0.35f));
            int n = wheelOptions.Count;
            // An ellipse: the buttons are wide, so they need more room left and right than up and down.
            float rx = Mathf.Max(170f, n * 28f), ry = Mathf.Max(110f, n * 13f), radius = ry;
            Vector2 c = new Vector2(Mathf.Clamp(wheelCenter.x, rx + 90, W - rx - 90), Mathf.Clamp(wheelCenter.y, ry + 30, H - ry - 30));
            Rect center = new Rect(c.x - 72, c.y - 36, 144, 72);
            theme.Box(center);
            GUI.Label(new Rect(center.x, center.y + 8, 144, 20), "<b>" + t.FirstName + "</b>", theme.Center);
            GUI.Label(new Rect(center.x, center.y + 28, 144, 18), UITheme.Colored(t.JobName, CrewCatalog.Department(t.Department).Color), Mini(theme.Center));
            GUI.Label(new Rect(center.x, center.y + 46, 144, 18), "доверие " + Mathf.RoundToInt(t.OpinionOf(Sim.Player)) + "   ♥ " + Mathf.RoundToInt(t.RomanceWith(Sim.Player)), Mini(theme.Center));
            string hint = null;
            for (int i = 0; i < n; i++)
            {
                StationSim.WheelOption o = wheelOptions[i];
                float ang = -Mathf.PI / 2f + i * Mathf.PI * 2f / n;
                Vector2 p = c + new Vector2(Mathf.Cos(ang) * rx, Mathf.Sin(ang) * ry);
                Rect r = new Rect(p.x - 80, p.y - 15, 160, 30);
                string label = o.Locked ? UITheme.Colored("× " + o.Label, UITheme.Dim) : o.Label;
                GUIStyle style = o.Id == "attack" ? theme.ButtonDanger : (o.Id == "private" || o.Id == "date" || o.Id == "flirt" ? theme.ButtonPrimary : theme.Button);
                GUI.enabled = !o.Locked;
                if (GUI.Button(r, label, style))
                {
                    if (o.Id == "order") { orderTarget = t; showOrders = true; wheelTarget = null; }
                    else
                    {
                        string res = Sim.Interact(t, o.Id);
                        if (!string.IsNullOrEmpty(res)) Toast(res);
                        wheelTarget = null;
                        game.Sound.Click();
                    }
                }
                GUI.enabled = true;
                if (o.Locked && r.Contains(Event.current.mousePosition)) hint = o.Hint;
            }
            if (hint != null) GUI.Label(new Rect(c.x - 110, c.y + radius + 22, 220, 24), hint, theme.Tooltip);
            if (Event.current.type == EventType.MouseDown && Event.current.button == 1) { wheelTarget = null; Event.current.Use(); }
        }

        // ------------------------------------------------------------ panels

        void DrawManifest(StationSim sim)
        {
            Rect r = new Rect(W - 450, 90, 440, Mathf.Min(H - 200, 560));
            theme.Panel(r, "Манифест экипажа · " + sim.Crew.Count, UITheme.Teal);
            Block(r);
            Rect view = new Rect(r.x + 8, r.y + 42, r.width - 16, r.height - 50);
            List<CrewMember> sorted = new List<CrewMember>(sim.Crew);
            sorted.Sort((a, b) => string.Compare(a.Department, b.Department, System.StringComparison.Ordinal));
            manifestScroll = GUI.BeginScrollView(view, manifestScroll, new Rect(0, 0, view.width - 20, sorted.Count * 22));
            float y = 0;
            foreach (CrewMember c in sorted)
            {
                DepartmentInfo d = CrewCatalog.Department(c.Department);
                string st = c.IsPlayer ? "вы" : (c.Dead ? UITheme.Colored("мёртв", UITheme.Red) : c.ActivityText);
                SecurityRecord rec = sim.RecordOf(c);
                string flag = rec.Status == WantedStatus.Wanted ? UITheme.Colored(" [РОЗЫСК]", UITheme.Red) : (rec.Status == WantedStatus.Incarcerated ? UITheme.Colored(" [бриг]", UITheme.Amber) : "");
                theme.Fill(new Rect(0, y + 4, 3, 14), d.Color);
                GUI.Label(new Rect(8, y, view.width - 28, 22), UITheme.Colored(c.Name, c.IsPlayer ? UITheme.Teal : UITheme.Text) + "  " + UITheme.Colored(c.JobName, d.Color) + flag + "  " + UITheme.Colored(st, UITheme.Dim), theme.Small);
                y += 22;
            }
            GUI.EndScrollView();
        }

        void DrawTasks(StationSim sim)
        {
            Rect r = new Rect(W - 450, 90, 440, Mathf.Min(H - 200, 520));
            CrewMember me = sim.Player;
            theme.Panel(r, "Задачи отделов", CrewCatalog.Department(me.Department).Color);
            Block(r);
            List<StationTask> list = sim.Tasks.FindAll(t => !t.Done);
            list.Sort((a, b) => b.Priority.CompareTo(a.Priority));
            Rect view = new Rect(r.x + 8, r.y + 42, r.width - 16, r.height - 50);
            taskScroll = GUI.BeginScrollView(view, taskScroll, new Rect(0, 0, view.width - 20, Mathf.Max(40, list.Count * 54)));
            float y = 0;
            if (list.Count == 0) GUI.Label(new Rect(4, 4, 360, 20), UITheme.Colored("Открытых задач нет. Станция в порядке.", UITheme.Dim), theme.Small);
            foreach (StationTask t in list)
            {
                Rect row = new Rect(0, y, view.width - 22, 50);
                theme.BoxLight(row);
                DepartmentInfo d = CrewCatalog.Department(t.Dept == "atmos" ? "engineering" : t.Dept);
                theme.Fill(new Rect(row.x, row.y + 6, 3, 38), t.Priority >= 3 ? UITheme.Red : (t.Priority == 2 ? UITheme.Amber : d.Color));
                GUI.Label(new Rect(row.x + 10, row.y + 5, row.width - 120, 18), "<b>" + StationSim.TaskName(t.Kind) + "</b>  " + UITheme.Colored(d.Name, d.Color), theme.Small);
                string who = t.Assignee != null ? "выполняет: " + t.Assignee.FirstName : "свободна";
                string tool = StationGame.ToolFor(t.Kind);
                GUI.Label(new Rect(row.x + 10, row.y + 24, row.width - 120, 20), UITheme.Colored(t.Text + " · " + who + (tool != null ? " · нужен " + StationGame.ToolName(tool) : ""), UITheme.Dim), theme.Small);
                Vector2 dir = new Vector2(t.Cell.x, t.Cell.y) - me.Position;
                GUI.Label(new Rect(row.xMax - 108, row.y + 6, 100, 18), Mathf.RoundToInt(dir.magnitude) + " м " + Arrow(dir), theme.Right);
                y += 54;
            }
            GUI.EndScrollView();
        }

        static string Arrow(Vector2 d)
        {
            float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            string[] arrows = { "→", "↗", "↑", "↖", "←", "↙", "↓", "↘" };
            return arrows[Mathf.RoundToInt(((a + 360f) % 360f) / 45f) % 8];
        }

        void DrawInventory(StationSim sim)
        {
            CrewMember me = sim.Player;
            Rect r = new Rect((W - 420) * 0.5f, H - 370, 420, 280);
            theme.Panel(r, "Рюкзак · " + me.Backpack.Count + "/12", UITheme.Teal);
            Block(r);
            float x = r.x + 12, y = r.y + 46;
            for (int i = 0; i < me.Backpack.Count; i++)
            {
                ItemEntity it = me.Backpack[i];
                Rect s = new Rect(x + (i % 6) * 66, y + (i / 6) * 66, 60, 60);
                SlotBox(s, it, UITheme.Line, "");
                if (GUI.Button(s, "", GUIStyle.none))
                {
                    me.Backpack.RemoveAt(i);
                    if (me.Hands[me.ActiveHand] != null) me.Backpack.Add(me.Hands[me.ActiveHand]);
                    me.Hands[me.ActiveHand] = it;
                    break;
                }
            }
            if (me.Backpack.Count == 0) GUI.Label(new Rect(x, y, 390, 20), UITheme.Colored("Пусто.", UITheme.Dim), theme.Small);
            GUI.Label(new Rect(x, r.yMax - 64, 396, 20), UITheme.Colored("Клик по предмету — взять в активную руку. ПКМ по руке — убрать в рюкзак.", UITheme.Dim), theme.Small);
            if (me.HeldItem != null && GUI.Button(new Rect(r.x + 12, r.yMax - 38, 220, 26), "Убрать предмет из руки", theme.Button))
            {
                me.Backpack.Add(me.HeldItem);
                me.Hands[me.ActiveHand] = null;
            }
        }

        void DrawOrders(StationSim sim)
        {
            CrewMember me = sim.Player;
            Rect r = new Rect((W - 520) * 0.5f, 110, 520, Mathf.Min(H - 220, 520));
            theme.Panel(r, "Приказы", UITheme.Gold);
            Block(r);
            float x = r.x + 12, y = r.y + 46;
            if (orderTarget == null)
            {
                List<CrewMember> subs = sim.Crew.FindAll(c => !c.IsPlayer && !c.Dead && (me.Job.id == "captain" || c.Department == me.Department || (c.IsSilicon && me.Department == "robotics")));
                GUI.Label(new Rect(x, y, 480, 20), "Выберите подчинённого:", theme.Dimmed);
                y += 22;
                foreach (CrewMember c in subs)
                {
                    if (y > r.yMax - 40) break;
                    if (GUI.Button(new Rect(x, y, 496, 26), c.Name + "  " + UITheme.Colored(c.JobName + " · " + c.ActivityText, UITheme.Dim), theme.ButtonGhost)) orderTarget = c;
                    y += 28;
                }
            }
            else
            {
                GUI.Label(new Rect(x, y, 480, 20), "Приказ для <b>" + orderTarget.Name + "</b>:", theme.Label);
                y += 26;
                for (int i = 0; i < 3; i++)
                {
                    if (GUI.Button(new Rect(x, y, 240, 28), StationSim.OrderNames[i], theme.Button)) { sim.GiveOrder(me, orderTarget, i, null); showOrders = false; }
                    y += 32;
                }
                GUI.Label(new Rect(x, y + 4, 480, 20), "Поручить задачу:", theme.Dimmed);
                y += 26;
                foreach (StationTask t in sim.Tasks)
                {
                    if (t.Done || !sim.CanDoTask(orderTarget, t) || y > r.yMax - 40) continue;
                    if (GUI.Button(new Rect(x, y, 496, 26), StationSim.TaskName(t.Kind) + " — " + UITheme.Colored(t.Text, UITheme.Dim), theme.ButtonGhost)) { sim.GiveOrder(me, orderTarget, 3, t); showOrders = false; }
                    y += 28;
                }
            }
            if (GUI.Button(new Rect(r.xMax - 110, r.y + 8, 96, 24), "Закрыть", theme.Button)) showOrders = false;
        }

        void DrawDemand(StationSim sim)
        {
            Demand d = sim.PlayerDemand;
            Rect r = new Rect((W - 460) * 0.5f, H * 0.3f, 460, 160);
            theme.Panel(r, "Служба безопасности", UITheme.Red);
            GUI.Label(new Rect(r.x + 14, r.y + 44, r.width - 28, 50), "<b>" + d.Officer.Name + "</b>: " + d.Text, theme.Label);
            float left = Mathf.Max(0f, d.Deadline - sim.Elapsed);
            GUI.Label(new Rect(r.x + 14, r.y + 96, r.width - 28, 18), UITheme.Colored("Ответьте в течение " + Mathf.CeilToInt(left) + " с. Можно и сбежать.", UITheme.Dim), theme.Small);
            if (GUI.Button(new Rect(r.x + 14, r.yMax - 40, 210, 28), "1 · Подчиниться", theme.ButtonPrimary)) sim.PlayerRespond(true);
            if (GUI.Button(new Rect(r.xMax - 224, r.yMax - 40, 210, 28), "2 · Отказаться", theme.ButtonDanger)) sim.PlayerRespond(false);
        }

        void DrawPause()
        {
            theme.Fill(new Rect(0, 0, W, H), new Color(0f, 0.01f, 0.02f, 0.72f));
            Rect r = new Rect((W - 360) * 0.5f, (H - 270) * 0.5f, 360, 270);
            theme.Panel(r, "Пауза", UITheme.Teal);
            float x = r.x + 16, y = r.y + 52, w = r.width - 32;
            if (GUI.Button(new Rect(x, y, w, 34), "Продолжить", theme.ButtonPrimary)) PauseOpen = false;
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Настройки", theme.Button)) { settingsReturn = GamePhase.Playing; PauseOpen = false; game.Phase = GamePhase.Settings; }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Панель администратора (F6)", theme.Button)) { PauseOpen = false; showAdmin = true; }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Покинуть смену", theme.Button)) { PauseOpen = false; game.QuitToMenu(); }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Выйти из игры", theme.ButtonDanger)) Application.Quit();
        }
    }
}
