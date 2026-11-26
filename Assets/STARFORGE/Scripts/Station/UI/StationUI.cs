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
        readonly Dictionary<ChatMessage, float> bubbleBorn = new Dictionary<ChatMessage, float>();
        readonly Dictionary<ChatMessage, KeyValuePair<string, string>> chatDisplayText = new Dictionary<ChatMessage, KeyValuePair<string, string>>();
        readonly List<Rect> blockers = new List<Rect>();
        readonly List<Rect> nextBlockers = new List<Rect>();

        CrewMember wheelTarget;
        Vector2 wheelCenter;
        List<StationSim.WheelOption> wheelOptions;
        CrewMember orderTarget;
        Machine openMachine;
        string tip;

        /// <summary>The HUD is laid out for 1080 lines and scaled to the window, times the player's interface size.</summary>
        float Scale { get { return netScale > 0f ? netScale : CrispScale(game.Settings.UiScale * Mathf.Clamp(Screen.height / 1080f, 0.55f, 2.2f)); } }

        /// <summary>IMGUI text drawn through a scaled GUI.matrix is rasterised at its own size and then stretched: an odd
        /// factor (0.83, 1.07) smears and warps the letters. The factor snaps to quarter steps, and to exactly 1 near it.</summary>
        static float CrispScale(float s)
        {
            if (Mathf.Abs(s - 1f) < 0.15f) return 1f;
            return Mathf.Max(0.5f, Mathf.Round(s * 4f) / 4f);
        }
        float W { get { return netScale > 0f ? netW : Screen.width / Scale; } }
        float H { get { return netScale > 0f ? netH : Screen.height / Scale; } }
        StationSim Sim { get { return game.Sim; } }

        public void Setup(StationGame g) { game = g; }

        public bool ModalOpen
        {
            get { return PauseOpen || chatSettingsOpen || chooserItems != null || tileMenu != null || openMachine != null || wheelTarget != null || (showAdmin && adminTyping) || paperTyping || ConsoleOpen || showOrders || (Sim != null && Sim.PlayerDemand != null); }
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

        Machine poppedMachine;
        float machineOpenedAt;

        /// <summary>Spring-like pop for a window that just opened: scales 0.94 → 1 with a slight overshoot over 0.25 s.</summary>
        void PopIn(float openedAt, Vector2 pivot)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / 0.25f);
            if (t >= 1f) return;
            float s = 1f + (Mathf.Sin(t * Mathf.PI * 1.15f) * 0.025f) - (1f - t) * (1f - t) * 0.06f;
            GUIUtility.ScaleAroundPivot(new Vector2(s, s), pivot * Scale);
        }

        public void Toast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (ToastSink != null) { ToastSink(text); return; }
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
            ChatMarkSeen(Sim);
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
                if (BlueprintTool != null) { BlueprintTool = null; return; }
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
            else if (Keybinds.Down("orders")) { showOrders = !showOrders; orderTarget = null; }
            else if (Keybinds.Down("blueprints")) ToggleBlueprints();
        }

        void OnGUI()
        {
            EnsureTheme();   // built, or rebuilt after the interface look changed (StationUI.Looks)
            NetGuiHook();
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            if (Event.current.type == EventType.Layout) nextBlockers.Clear();
            switch (game.Phase)
            {
                case GamePhase.Boot: DrawBoot(); break;
                case GamePhase.MainMenu: DrawMainMenu(); break;
                case GamePhase.Settings: DrawSettings(); break;
                case GamePhase.Creator: DrawCreator(); break;
                case GamePhase.Jobs: DrawJobs(); break;
                case GamePhase.Loading: DrawLoading(); break;
                case GamePhase.Playing: DrawHud(); DrawNetBadge(); DrawArrival(Sim); DrawCryoWake(Sim); DrawShiftEnd(Sim); break;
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
            DrawInteQButton(sim);
            DrawVampButton(sim);
            DrawModButton(sim);
            if (!MinimalHud) DrawRecipesButton(sim);
            DrawHotbar(sim);
            DrawChat(sim);
            DrawChatSettings(sim);
            if (game.CurrentAction != null) DrawAction();
            if (showManifest) DrawManifest(sim);
            if (showTasks) DrawTasks(sim);
            if (showInventory) DrawInventory(sim);
            if (wheelTarget == null && openMachine == null) DrawHover();
            if (game.Dragging && game.DragPerson != null) DrawDragGhost();
            if (game.DragItem != null && game.DragItemMoved) DrawItemDragGhost();
            if (craftItem != null) DrawCraft(sim);
            DrawBlueprintPanel(sim);
            if (showOrders || cmdPendingGoTo >= 0) DrawOrders(sim);
            if (wheelTarget != null) DrawWheel();
            if (openMachine != null)
            {
                if (openMachine != poppedMachine) { poppedMachine = openMachine; machineOpenedAt = Time.unscaledTime; }
                Matrix4x4 keep = GUI.matrix;
                PopIn(machineOpenedAt, new Vector2(W * 0.5f, H * 0.5f));
                theme.BeginCyber(); DrawMachine(openMachine); theme.EndCyber();
                GUI.matrix = keep;
            }
            else poppedMachine = null;
            if (sim.PlayerDemand != null) DrawDemand(sim);
            DrawAreaLabels(sim);
            if (showAdmin) DrawAdmin();
            if (ShowInteQ) DrawInteQ(sim);
            if (ShowVamp) DrawVamp(sim);
            if (ShowMod) DrawMod(sim);
            if (StripTarget != null) DrawStrip(sim);
            if (ShowRecipes) DrawRecipes(sim);
            if (ShowMiningVendor != null) DrawMiningVendor(sim);
            if (ShowShuttleConsole != null) DrawShuttleConsole(sim);
            if (hotelSphere != null) DrawHotel(sim);
            DrawPaperwork(sim);
            DrawSignaler(sim);
            DrawLabeler(sim);
            DrawRapid(sim);
            DrawBorgChooser(sim);
            DrawRecorder(sim);
            DrawSpray(sim);
            DrawPda(sim);
            if (BuildMode >= 0) DrawBuildmode();
            if (ShowHelp) DrawHelp();
            if (ShowFps) DrawFps();
            if (game.AGhost) GUI.Label(new Rect(0, H - 60, W, 22), UITheme.Colored("АДМИН-ПРИЗРАК · WASD — лететь · клик по человеку — панель игрока · F5 — в тело", UITheme.Amber), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter });
            if (ConsoleOpen) DrawConsole();
            if (toast != null && Time.unscaledTime < toastUntil)
            {
                // slides down and fades in, a progress line runs out, then it lifts away
                GUIContent c = new GUIContent(toast);
                float w = Mathf.Min(theme.Toast.CalcSize(c).x + 34, W - 40);
                float age = Time.unscaledTime - (toastUntil - 3f), left = toastUntil - Time.unscaledTime;
                float in_ = 1f - Mathf.Pow(1f - Mathf.Clamp01(age / 0.22f), 3f), out_ = Mathf.Clamp01(left / 0.3f);
                Rect tr = new Rect((W - w) * 0.5f, 92 - (1f - in_) * 18f - (1f - out_) * 10f, w, 32);
                Color keepC = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, in_ * out_);
                GUI.Label(tr, c, theme.Toast);
                theme.Fill(new Rect(tr.x + 6, tr.yMax - 2, (tr.width - 12) * Mathf.Clamp01(left / 3f), 2), new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.8f));
                GUI.color = keepC;
            }
            if (UIKit.HudEdit) DrawHudEdit();
            if (PauseOpen) DrawPause();
        }

        /// <summary>Layout mode: each panel lit with its name, a bar on top to finish or put everything back.</summary>
        void DrawHudEdit()
        {
            Color keep = GUI.color;
            foreach (UIKit.HudPanelInfo p in UIKit.HudPanels)
            {
                bool drag = UIKit.Dragging(p.Id) || p.Rect.Contains(Event.current.mousePosition);
                theme.Fill(p.Rect, new Color(0.25f, 0.75f, 1f, drag ? 0.16f : 0.08f));
                Color line = new Color(0.4f, 0.85f, 1f, drag ? 0.95f : 0.55f);
                theme.Fill(new Rect(p.Rect.x, p.Rect.y, p.Rect.width, 2f), line);
                theme.Fill(new Rect(p.Rect.x, p.Rect.yMax - 2f, p.Rect.width, 2f), line);
                theme.Fill(new Rect(p.Rect.x, p.Rect.y, 2f, p.Rect.height), line);
                theme.Fill(new Rect(p.Rect.xMax - 2f, p.Rect.y, 2f, p.Rect.height), line);
                GUIContent c = new GUIContent(p.Label);
                Vector2 sz = theme.Small.CalcSize(c);
                Rect tag = new Rect(p.Rect.x + 6f, p.Rect.y + 6f, sz.x + 14f, 20f);
                theme.Fill(tag, new Color(0.02f, 0.08f, 0.14f, 0.92f));
                GUI.Label(new Rect(tag.x + 7f, tag.y + 1f, sz.x + 4f, 18f), c, theme.Small);
            }
            if (Event.current.type == EventType.Repaint) UIKit.HudPanels.Clear();
            Rect bar = new Rect((W - 560f) * 0.5f, 118f, 560f, 46f);
            theme.Fill(bar, new Color(0.02f, 0.06f, 0.1f, 0.94f));
            theme.Fill(new Rect(bar.x, bar.yMax - 2f, bar.width, 2f), new Color(0.4f, 0.85f, 1f, 0.8f));
            GUI.Label(new Rect(bar.x + 14f, bar.y + 4f, 300f, 20f), "<b>Настройка интерфейса</b>", theme.Label);
            GUI.Label(new Rect(bar.x + 14f, bar.y + 23f, 330f, 18f), UITheme.Colored("Перетащите панель. ПКМ по панели — вернуть на место.", UITheme.Dim), theme.Small);
            if (GUI.Button(new Rect(bar.xMax - 214f, bar.y + 8f, 100f, 30f), "Сбросить всё", theme.Button)) UIKit.ResetHud();
            if (GUI.Button(new Rect(bar.xMax - 108f, bar.y + 8f, 96f, 30f), "Готово", theme.ButtonPrimary)) UIKit.HudEdit = false;
            if (Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyCode.Return)) { UIKit.HudEdit = false; Event.current.Use(); }
            GUI.color = keep;
        }

        void DrawTopBar(StationSim sim)
        {
            CrewMember me = sim.Player;
            if (HudArt) DrawStatusArt(sim, me);
            else DrawTopLeftBox(sim, me);
            DrawTopRightCard(sim, me);
        }

        void DrawTopLeftBox(StationSim sim, CrewMember me)
        {
            Rect left = UIKit.HudPanel("status", new Rect(10, 10, 370, 70), W, H, "Станция");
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
        }

        void DrawTopRightCard(StationSim sim, CrewMember me)
        {

            Rect card = UIKit.HudPanel("card", new Rect(W - 300, 10, 290, 70), W, H, "Персонаж");
            theme.Box(card);
            Block(card);
            DepartmentInfo dep = CrewCatalog.Department(me.Department);
            theme.Fill(new Rect(card.x + 1, card.y + 8, 4, card.height - 16), dep.Color);
            GUI.Label(new Rect(card.x + 14, card.y + 6, 270, 20), "<b>" + me.Name + "</b>", theme.H2);
            GUI.Label(new Rect(card.x + 14, card.y + 26, 270, 18), UITheme.Colored(me.JobName, dep.Color) + "   " + me.Credits + " кр.", theme.Small);
            int open = sim.Tasks.FindAll(t => !t.Done && (t.Dept == me.Department || (t.Dept == "atmos" && me.Department == "engineering"))).Count;
            int hStep;
            string hGoal = sim.HermitGoal(me, out hStep);
            if (hGoal != null)
            {
                Rect g = new Rect(W - 300, card.yMax + 6, 290, 74);
                theme.Box(g);
                Block(g);
                theme.Fill(new Rect(g.x + 1, g.y + 8, 4, g.height - 16), new Color(0.45f, 0.75f, 1f));
                GUI.Label(new Rect(g.x + 14, g.y + 6, 270, 18), "<b>Путь отшельника</b>  " + UITheme.Colored((hStep + 1) + "/" + sim.HermitStepCount, UITheme.Dim), theme.Small);
                GUI.Label(new Rect(g.x + 14, g.y + 24, 268, 48), hGoal, theme.Small);
            }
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
                ItemPicture(new Rect(r.x + 6, r.y + 4, r.width - 12, r.height - 12), item);
                if (r.Contains(Event.current.mousePosition)) Tip(item.Def.name + (item.Amount > 1 ? " ×" + item.Amount : "") + "\n" + item.Def.desc);
            }
            else GUI.Label(new Rect(r.x, r.y + r.height * 0.5f - 8, r.width, 16), UITheme.Colored(label, UITheme.Dim), Mini(theme.Center));
        }

        void Tip(string t) { tip = t; }

        void DrawAction()
        {
            // the running action, the ones alongside it, and what waits in the queue
            List<PlayerAction> run = new List<PlayerAction> { game.CurrentAction };
            run.AddRange(game.ParallelActions);
            int queued = game.QueuedActions.Count;
            float h = 10f + run.Count * 26f + (queued > 0 ? 18f : 0f);
            Rect r = new Rect((W - 260) * 0.5f, H - 88 - h, 260, h);
            theme.Box(r);
            float y = r.y + 4f;
            foreach (PlayerAction a in run)
            {
                GUI.Label(new Rect(r.x + 10, y, 240, 16), a.Label, theme.Small);
                theme.Bar(new Rect(r.x + 10, y + 17, 240, 5), a.Elapsed / Mathf.Max(0.01f, a.Duration), a == game.CurrentAction ? UITheme.Teal : UITheme.Amber);
                y += 26f;
            }
            if (queued > 0)
                GUI.Label(new Rect(r.x + 10, y, 240, 16), UITheme.Colored("Дальше: " + game.QueuedActions[0].Label + (queued > 1 ? " и ещё " + (queued - 1) : ""), UITheme.Dim), theme.Small);
        }

        /// <summary>
        /// Runechat (BM): up to three recent lines float above the head, newest at the bottom, older ones rise and fade.
        /// Emotes are italic and grey; speech is white with a dark outline box.
        /// </summary>


        static string LanguageMark(ChatMessage m)
        {
            if (string.IsNullOrEmpty(m.Language) || m.Language == Languages.Common) return "";
            string label = Languages.Name(m.Language);
            return string.IsNullOrEmpty(label) ? "" : UITheme.Colored("[" + label + "] ", UITheme.Dim);
        }

        /// <summary>Local speech as this client's player hears it (StationSim.LocalTextFor), cached per message while what
        /// decides it (understanding the language, the distance band) stays the same.</summary>
        string LocalChatText(StationSim sim, ChatMessage m, float distance)
        {
            bool understood = sim.Player == null || string.IsNullOrEmpty(m.Language) || sim.Understands(sim.Player, m.Language);
            string key = (understood ? "u" : "s") + Mathf.FloorToInt(distance * 2f);
            KeyValuePair<string, string> cached;
            if (chatDisplayText.TryGetValue(m, out cached) && cached.Key == key) return cached.Value;
            string text = sim.LocalTextFor(sim.Player, m, distance);
            if (chatDisplayText.Count > 256) chatDisplayText.Clear();
            chatDisplayText[m] = new KeyValuePair<string, string>(key, text);
            return text;
        }

        /// <summary>A local line as this player met it: decided once, when it reaches the client. Speech is heard if the
        /// speaker was within hearing range and in sight (and the player is not deaf); what was heard, garbled by distance or
        /// an unknown tongue, stays in the chat for good, and walking up to the spot later brings nothing back. Emotes and
        /// noises (knocking, a door) are seen from further and never vanish either.</summary>
        bool HearsLocal(StationSim sim, ChatMessage m)
        {
            if (!m.Local || !m.HasOrigin || m.System) return true;
            if (m.HearDone) return m.Heard;
            if (sim == null || sim.Player == null) return false;   // decided once there is a listener
            m.HearDone = true;
            m.SeenAt = Time.unscaledTime;
            CrewMember me = sim.Player;
            float dist = Vector2.Distance(me.Position, m.Origin);
            if (m.SpeakerId == me.Id) { m.Heard = true; m.HeardText = m.Text; return true; }
            if (m.Verb != "")
            {
                m.Heard = dist <= Mathf.Max(0f, m.HearingRange) && FogOfWar.Visible(m.Origin) && !sim.IsDeaf(me);
                if (m.Heard) m.HeardText = sim.LocalTextFor(me, m, dist);
            }
            else { m.Heard = dist <= 14f; m.HeardText = m.Text; }
            return m.Heard;
        }

        readonly List<Rect> bubbleRects = new List<Rect>();

        void DrawBubbles(StationSim sim)
        {
            Camera cam = game.CameraRig.Cam;
            List<ChatMessage> log = sim.Radio.Log;
            Dictionary<string, int> shownBySpeaker = new Dictionary<string, int>();
            bubbleRects.Clear();
            // only the last lines can still be over anyone's head: the clock of each starts when it reached this client
            int stop = Mathf.Max(0, log.Count - 80);
            for (int i = log.Count - 1; i >= stop; i--)
            {
                ChatMessage m = log[i];
                if (!m.Local || !m.HasOrigin || m.System || sim.Player == null) continue;
                if (!HearsLocal(sim, m)) continue;
                float life = 4f + (m.Text != null ? m.Text.Length : 0) * 0.05f;
                float age = Time.unscaledTime - m.SeenAt;
                if (age > life) continue;
                // the bubble rides over the speaker's head as they move (BM runechat follows its atom)
                Vector2 at = m.Origin;
                CrewMember speaker = m.SpeakerId >= 0 ? sim.Crew.Find(x => x.Id == m.SpeakerId) : null;
                if (speaker != null)
                {
                    if (speaker != sim.Player && !FogOfWar.Visible(speaker.Position)) continue;
                    at = (speaker.CarriedBy != null ? speaker.CarriedBy.Position : speaker.Position);
                }
                string who = m.Speaker ?? "";
                int count;
                shownBySpeaker.TryGetValue(who, out count);
                if (count >= 3) continue;
                shownBySpeaker[who] = count + 1;

                Vector3 sp = cam.WorldToScreenPoint(new Vector3(at.x, at.y + 0.95f, 0f));
                if (sp.x < 0 || sp.x > Screen.width || sp.y < 0 || sp.y > Screen.height) continue;
                string body = m.HeardText ?? m.Text ?? "";
                string text = m.Verb == "" ? "<i>" + UITheme.Colored(who + " " + body, new Color(0.82f, 0.84f, 0.92f)) + "</i>"
                    : UITheme.Colored("<b>" + who + "</b> " + (m.Verb ?? "говорит") + ": " + LanguageMark(m) + "«" + body + "»",
                        speaker != null && speaker.Profile != null && speaker.Profile.runechatCustom ? Color.Lerp(speaker.Profile.runechatColor, Color.white, 0.25f) : Color.white);   // the character's runechat colour
                GUIContent content = new GUIContent(text);
                float w = Mathf.Min(220f, theme.Tooltip.CalcSize(content).x);
                float h = theme.Tooltip.CalcHeight(content, w);
                float rise = Mathf.Clamp01(age / 0.25f);
                float alpha = Mathf.Clamp01((life - age) * 1.5f) * rise;
                // newest lowest; older lines and anyone else's bubble nearby are pushed up so no two overlap
                Rect br = new Rect(sp.x / Scale - w / 2, (Screen.height - sp.y) / Scale - h - 2f, w, h);
                for (int guard = 0; guard < 12; guard++)
                {
                    bool moved = false;
                    foreach (Rect o in bubbleRects)
                        if (br.Overlaps(new Rect(o.x - 2f, o.y - 2f, o.width + 4f, o.height + 4f))) { br.y = o.y - br.height - 3f; moved = true; }
                    if (!moved) break;
                }
                bubbleRects.Add(br);
                Color oldc = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(br.x, br.y + (1f - rise) * 8f, br.width, br.height), content, theme.Tooltip);
                GUI.color = oldc;
            }
        }

        static readonly string[] ChatTabs = { "Все", "Рация", "Рядом", "Станция" };

        GUIStyle chatLine;
        GUIStyle ChatLineStyle()
        {
            if (chatLine == null) { chatLine = new GUIStyle(theme.Small); chatLine.fontSize = Mathf.Max(theme.Small.fontSize, 13); chatLine.wordWrap = true; chatLine.richText = true; }
            return chatLine;
        }

        static readonly System.Text.RegularExpressions.Regex colorTag = new System.Text.RegularExpressions.Regex("</?color[^>]*>");
        static string ChatShadow(string text) { return "<color=#000000c8>" + colorTag.Replace(text, "") + "</color>"; }

        void DrawChat(StationSim sim)
        {
            float w = ChatWidth, h = 250f;
            Rect box = UIKit.HudPanel("chat", new Rect(10, H - h - 10, w, h), W, H, "Чат");
            Rect view, input, send = new Rect();
            bool art = HudArt;
            if (art) view = DrawChatFrameArt(box, out input, out send);
            else
            {
                DrawChatBackground(box);
                Block(box);
                float tx = box.x + 8;
                foreach (int t in VisibleChatTabs())
                {
                    float tw = Mathf.Max(60f, theme.Small.CalcSize(new GUIContent(ChatPrefs.Tabs[t])).x + 18f);
                    if (GUI.Button(new Rect(tx, box.y + 6, tw, 22), ChatPrefs.Tabs[t], chatTab == t ? theme.TabActive : theme.Tab)) chatTab = t;
                    tx += tw + 4f;
                }
                if (GUI.Button(new Rect(box.xMax - 34, box.y + 6, 26, 22), "⚙", chatSettingsOpen ? theme.TabActive : theme.Tab)) { chatSettingsOpen = !chatSettingsOpen; if (!chatSettingsOpen) CP.Save(); }
                view = new Rect(box.x + 6, box.y + 32, w - 12, h - 70);
                input = new Rect(box.x + 8, box.yMax - 32, w - 16, 26);
            }
            DrawChatMessages(sim, view);

            if (art && GUI.Button(send, "", GUIStyle.none))
            {
                // the send arrow: sends what is typed, or opens the line
                if (Typing && chatInput.Trim().Length > 0) { if (game.NetRole == NetRole.Client) game.NetSendChat(chatInput); else sim.PlayerSpeaks(chatInput); chatInput = ""; Typing = false; }
                else if (!Typing) OpenChat("");
            }
            if (Typing)
            {
                GUI.SetNextControlName("chat");
                Event e = Event.current;
                if (Time.frameCount == typingStartedFrame && (e.type == EventType.KeyDown || e.type == EventType.KeyUp)) e.Use();
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    if (chatInput.Trim().Length > 0) { if (game.NetRole == NetRole.Client) game.NetSendChat(chatInput); else sim.PlayerSpeaks(chatInput); }
                    chatInput = "";
                    Typing = false;
                    e.Use();
                }
                else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Typing = false; e.Use(); }
                chatInput = GUI.TextField(input, chatInput, 200, art ? ChatFieldArt() : theme.Field);
                if (focusChat) { GUI.FocusControl("chat"); focusChat = false; }
            }
            else
            {
                if (!art) theme.BoxLight(input);
                GUI.Label(new Rect(input.x + 8, input.y + (input.height - 18f) * 0.5f, input.width - 10, 18), UITheme.Colored("T — сказать, Y — шёпот, M — эмоут, ; — общая рация, :e :s :m :n — отделы", UITheme.Dim), theme.Small);
                if (art && GUI.Button(input, "", GUIStyle.none)) OpenChat("");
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
                    if (!FogOfWar.Visible(w)) { tip = null; return; }   // nothing to tell about what the fog hides
                    ItemEntity it = Sim.NearestFloorItem(w, 0.6f, null);
                    StationGame.PickResult hp = game.Pick(w);
                    Machine m = hp.Machine ?? (hp.Object < 0 && hp.Door == null ? Sim.FloorMachineAt(cell) : null);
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

        // ------------------------------------------------------------ interaction wheel (two rings, picked by direction)

        int wheelCat;
        static Texture2D wheelDisc;
        static readonly string[] WheelCats = { "Общение", "Близость", "Помощь", "Приказы", "Специалист" };
        static readonly Color[] WheelCatColors = { new Color(0.35f, 0.85f, 1f), new Color(1f, 0.45f, 0.7f), new Color(0.4f, 1f, 0.6f), new Color(1f, 0.72f, 0.26f), new Color(0.75f, 0.55f, 1f) };

        static int WheelCatOf(StationSim.WheelOption o)
        {
            if (!string.IsNullOrEmpty(o.Group)) return 4;
            switch (o.Id)
            {
                case "flirt": case "date": case "private": case "hug": return 1;
                case "give": case "heal": case "follow": case "unfollow": case "access": case "repair_borg": return 2;
                case "order": case "escort": case "unescort": case "brig": case "uncuff": return 3;
                default: return 0;
            }
        }

        static Texture2D WheelDisc()
        {
            if (wheelDisc != null) return wheelDisc;
            const int S = 256;
            wheelDisc = new Texture2D(S, S, TextureFormat.RGBA32, false);
            wheelDisc.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = new Vector2(x - S / 2f + 0.5f, y - S / 2f + 0.5f).magnitude / (S / 2f);
                    float a = d < 0.97f ? Mathf.Lerp(0.92f, 0.78f, d) : Mathf.Clamp01((1f - d) / 0.03f) * 0.78f;
                    Color c = new Color(0.02f, 0.035f, 0.055f, a);
                    if (Mathf.Abs(d - 0.56f) < 0.006f || Mathf.Abs(d - 0.955f) < 0.006f) c = new Color(0.35f, 0.8f, 1f, 0.35f);   // the two rings
                    px[x + y * S] = c;
                }
            wheelDisc.SetPixels(px);
            wheelDisc.Apply();
            return wheelDisc;
        }

        void WheelLine(Vector2 from, Vector2 to, Color col, float width)
        {
            Vector2 d = to - from;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, from);
            theme.Fill(new Rect(from.x, from.y - width * 0.5f, d.magnitude, width), col);
            GUI.matrix = m;
        }

        void DrawWheel()
        {
            CrewMember t = wheelTarget;
            if (t == null || wheelOptions == null) return;
            Event e = Event.current;
            theme.Fill(new Rect(0, 0, W, H), new Color(0f, 0.01f, 0.02f, 0.4f));
            const float R = 236f, inner = 132f;
            Vector2 c = new Vector2(Mathf.Clamp(wheelCenter.x, R + 120, W - R - 120), Mathf.Clamp(wheelCenter.y, R + 20, H - R - 60));
            GUI.DrawTexture(new Rect(c.x - R, c.y - R, R * 2, R * 2), WheelDisc());

            // Categories that have something in them.
            List<int> cats = new List<int>();
            for (int k = 0; k < WheelCats.Length; k++) if (wheelOptions.Exists(o => WheelCatOf(o) == k)) cats.Add(k);
            if (!cats.Contains(wheelCat)) wheelCat = cats.Count > 0 ? cats[0] : 0;
            List<StationSim.WheelOption> items = wheelOptions.FindAll(o => WheelCatOf(o) == wheelCat);

            Vector2 mv = e.mousePosition - c;
            float md = mv.magnitude, mang = Mathf.Atan2(mv.y, mv.x);
            int hoverCat = -1, hoverItem = -1;
            // Inner ring: the categories; resting the mouse over one switches to it (Barotrauma-style).
            for (int i = 0; i < cats.Count; i++)
            {
                float ang = -Mathf.PI / 2f + i * Mathf.PI * 2f / cats.Count;
                Vector2 p = c + new Vector2(Mathf.Cos(ang) * 1.05f, Mathf.Sin(ang)) * (inner * 0.74f);
                if (md > 40f && md < inner && Mathf.Abs(Mathf.DeltaAngle(mang * Mathf.Rad2Deg, ang * Mathf.Rad2Deg)) <= 180f / cats.Count) hoverCat = cats[i];
                bool sel = cats[i] == wheelCat;
                Color col = WheelCatColors[cats[i]];
                Rect r = new Rect(p.x - 46, p.y - 13, 92, 26);
                theme.Fill(r, new Color(col.r * 0.25f, col.g * 0.25f, col.b * 0.25f, sel ? 0.95f : 0.6f));
                theme.Fill(new Rect(r.x, r.yMax - 2, r.width, 2), new Color(col.r, col.g, col.b, sel ? 1f : 0.4f));
                GUI.Label(r, UITheme.Colored(WheelCats[cats[i]], sel ? Color.white : col), Mini(theme.Center));
            }
            if (hoverCat >= 0 && hoverCat != wheelCat) { wheelCat = hoverCat; game.Sound.Hover(); return; }

            // Outer ring: what can be done in this category. The item is chosen by direction, not by hitting a button.
            Color cc = WheelCatColors[wheelCat];
            for (int i = 0; i < items.Count; i++)
            {
                float ang = -Mathf.PI / 2f + i * Mathf.PI * 2f / items.Count;
                if (md >= inner && Mathf.Abs(Mathf.DeltaAngle(mang * Mathf.Rad2Deg, ang * Mathf.Rad2Deg)) <= 180f / items.Count) hoverItem = i;
            }
            for (int i = 0; i < items.Count; i++)
            {
                StationSim.WheelOption o = items[i];
                float ang = -Mathf.PI / 2f + i * Mathf.PI * 2f / items.Count;
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                bool hov = i == hoverItem;
                float rr = hov ? R * 0.76f : R * 0.73f;
                Vector2 p = c + dir * rr;
                if (hov) WheelLine(c + dir * inner, c + dir * (rr - 22f), new Color(cc.r, cc.g, cc.b, 0.7f), 2f);
                float w = hov ? 176f : 160f;
                Rect r = new Rect(p.x - w * 0.5f, p.y - 15, w, 30);
                Color bg = o.Locked ? new Color(0.08f, 0.08f, 0.1f, 0.9f) : hov ? new Color(cc.r * 0.45f, cc.g * 0.45f, cc.b * 0.45f, 0.98f) : new Color(0.05f, 0.08f, 0.12f, 0.92f);
                theme.Fill(r, bg);
                theme.Fill(new Rect(r.x, r.y, 3, r.height), o.Locked ? UITheme.Dim : cc);
                string num = i < 9 ? UITheme.Colored((i + 1) + " ", UITheme.Dim) : "";
                GUI.Label(r, num + (o.Locked ? UITheme.Colored("× " + o.Label, UITheme.Dim) : (hov ? "<b>" + o.Label + "</b>" : o.Label)), theme.Center);
            }

            // Centre: who, how they feel about you, and what the highlighted choice needs.
            DepartmentInfo dep = CrewCatalog.Department(t.Department);
            GUI.Label(new Rect(c.x - 80, c.y - 34, 160, 20), "<b>" + t.FirstName + "</b>", theme.Center);
            GUI.Label(new Rect(c.x - 80, c.y - 16, 160, 16), UITheme.Colored(t.JobName, dep.Color), Mini(theme.Center));
            float trust = Mathf.Clamp(t.OpinionOf(Sim.Player), -100f, 100f), rom = Mathf.Clamp(t.RomanceWith(Sim.Player), 0f, 100f);
            theme.Bar(new Rect(c.x - 50, c.y + 6, 100, 5), (trust + 100f) / 200f, trust >= 0f ? UITheme.Teal : UITheme.Red);
            theme.Bar(new Rect(c.x - 50, c.y + 15, 100, 5), rom / 100f, new Color(1f, 0.45f, 0.7f));
            GUI.Label(new Rect(c.x - 80, c.y + 22, 160, 16), UITheme.Colored("доверие " + Mathf.RoundToInt(trust) + " · ♥ " + Mathf.RoundToInt(rom), UITheme.Dim), Mini(theme.Center));
            string hint = hoverItem >= 0 && items[hoverItem].Locked ? "Закрыто: " + items[hoverItem].Hint : hoverItem >= 0 ? items[hoverItem].Label : "Мышь — в сторону действия, клик — выбрать · 1–9 · Tab — категория · ПКМ/Esc — закрыть";
            GUI.Label(new Rect(c.x - 260, c.y + R + 6, 520, 22), UITheme.Colored(hint, hoverItem >= 0 && items[hoverItem].Locked ? UITheme.Amber : UITheme.Text), theme.Center);

            // Input: click picks the highlighted action, digits pick by number, Tab cycles categories.
            int pick = -1;
            if (e.type == EventType.MouseDown && e.button == 0 && hoverItem >= 0) { pick = hoverItem; e.Use(); }
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode >= KeyCode.Alpha1 && e.keyCode <= KeyCode.Alpha9) { pick = e.keyCode - KeyCode.Alpha1; e.Use(); }
                else if (e.keyCode == KeyCode.Tab && cats.Count > 0) { wheelCat = cats[(cats.IndexOf(wheelCat) + 1) % cats.Count]; e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { wheelTarget = null; e.Use(); return; }
            }
            if (pick >= 0 && pick < items.Count && !items[pick].Locked)
            {
                StationSim.WheelOption o = items[pick];
                if (o.Id == "order") { orderTarget = t; showOrders = true; wheelTarget = null; }
                else if (o.Id == "borg_model") { Sim.PendingBorgChoice = t; wheelTarget = null; }
                else
                {
                    string res = Sim.Interact(t, o.Id);
                    if (!string.IsNullOrEmpty(res)) Toast(res);
                    wheelTarget = null;
                }
                game.Sound.Click();
            }
            else if (pick >= 0 && pick < items.Count) { Toast("Закрыто: " + items[pick].Hint); game.Sound.Error(); }
            if (e.type == EventType.MouseDown && e.button == 1) { wheelTarget = null; e.Use(); }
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
            Rect r = new Rect((W - 360) * 0.5f, (H - 312) * 0.5f, 360, 312);
            theme.Panel(r, "Пауза", UITheme.Teal);
            float x = r.x + 16, y = r.y + 52, w = r.width - 32;
            if (GUI.Button(new Rect(x, y, w, 34), "Продолжить", theme.ButtonPrimary)) PauseOpen = false;
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Настройки", theme.Button)) { settingsReturn = GamePhase.Playing; PauseOpen = false; game.Phase = GamePhase.Settings; }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Настроить интерфейс", theme.Button)) { PauseOpen = false; UIKit.HudEdit = true; }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Панель администратора (F6)", theme.Button)) { PauseOpen = false; showAdmin = true; }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Покинуть смену", theme.Button)) { PauseOpen = false; game.QuitToMenu(); }
            y += 42;
            if (GUI.Button(new Rect(x, y, w, 34), "Выйти из игры", theme.ButtonDanger)) Application.Quit();
        }
    }
}
