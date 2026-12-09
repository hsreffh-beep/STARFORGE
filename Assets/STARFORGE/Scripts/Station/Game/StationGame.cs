using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum GamePhase { MainMenu, Settings, Creator, Jobs, Loading, Playing, Boot }

    /// <summary>A timed player action (repairing, building...). Cancelled when the player walks away.</summary>
    public class PlayerAction
    {
        public string Label;
        public float Duration;
        public float Elapsed;
        public Vector2 Start;
        public Action Done;
        public ItemEntity Held;    // BM do_after: the tool in hand at the start; swapping or dropping it stops the work
        public bool HeldSet;
        public bool WhileDown;   // crawling: allowed while lying
        public Int2 Cell;        // the tile it works on (actions on one tile run side by side)
    }

    /// <summary>
    /// Entry point of the Station scene: main menu (with the live station behind it) → character → job → shift.
    /// Owns the simulation, its views and player input; the interface lives in StationUI.
    /// </summary>
    public partial class StationGame : MonoBehaviour
    {
        /// <summary>The station map: BoxStation, or MetaStation (bigger: every department, the bridge, lavaland and ruins);
        /// -sfmap NAME on the command line, else the player's last choice.</summary>
        public static readonly string[] Stations = { "BoxStation", "MetaStation" };
        public static readonly string[] StationNames = { "Box Station (Эрида)", "MetaStation" };
        public static string StationId
        {
            get
            {
                string[] a = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(a, "-sfmap");
                if (i >= 0 && i + 1 < a.Length) return a[i + 1];
                string s = PlayerPrefs.GetString("sf.station", "BoxStation");
                return System.Array.IndexOf(Stations, s) >= 0 ? s : "BoxStation";
            }
        }

        /// <summary>Switches the station map: remembered, and the game reloads onto it.</summary>
        public void SetStation(string id)
        {
            if (id == StationId) return;
            PlayerPrefs.SetString("sf.station", id);
            PlayerPrefs.Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        public GamePhase Phase = GamePhase.MainMenu;
        [NonSerialized] public CrewMember DragPerson;
        [NonSerialized] public string DragWhy;        // why the dragged item cannot go where the cursor is
        [NonSerialized] public ItemEntity DragItem;   // an item being dragged from the floor (BM MouseDrop onto a hand slot or yourself)
        [NonSerialized] public bool DragItemMoved;
        Vector3 dragItemStart;
        [NonSerialized] public bool Dragging;
        [NonSerialized] public string DragHint;
        Vector3 dragStart;
        bool replayLeft;
        float wheelAcc;
        public CharacterProfile Profile = new CharacterProfile();
        [NonSerialized] public JobDef SelectedJob;   // Unity would otherwise fill it with an empty job
        public int BotCount = 30;
        public float TimeScale = 1f;
        public bool CombatMode;
        public PlayerAction CurrentAction;
        /// <summary>Actions on the same tile as the current one, running alongside it (up to two more), and the ones
        /// waiting their turn (up to eight): several things done without clicking after each.</summary>
        public List<PlayerAction> ParallelActions = new List<PlayerAction>();
        public List<PlayerAction> QueuedActions = new List<PlayerAction>();
        public const int MaxParallel = 2, MaxQueued = 8;
        public bool CanQueueAction { get { return CurrentAction == null || QueuedActions.Count < MaxQueued; } }
        public StationSim Sim { get; private set; }
        public CrewCatalog Catalog { get; private set; }
        public FollowCamera CameraRig { get; private set; }
        public StationRenderer Renderer { get; private set; }
        public PostFX Post { get; private set; }
        public SoundFx Sound { get; private set; }
        public GameSettings Settings { get; private set; }
        public StationUI UI { get; private set; }
        public string LoadError;
        public float FadeTimer;
        public string FadeText;

        StationFile file;
        StationAtlas atlas;
        public StationAtlas Atlas { get { return atlas; } }
        readonly Dictionary<CrewMember, PawnView> pawns = new Dictionary<CrewMember, PawnView>();
        float deniedCooldown;
        readonly System.Random menuRng = new System.Random();
        float menuPan;

        void Awake()
        {
            RuntimeLog.Hook();
            Settings = GameSettings.Load();
            Settings.Apply();
            BotCount = Mathf.Clamp(PlayerPrefs.GetInt("sf.bots", 30), 0, 80);
            Catalog = CrewCatalog.Instance;
            SetupCamera();
            Renderer = gameObject.AddComponent<StationRenderer>();
            Sound = gameObject.AddComponent<SoundFx>();
            UI = gameObject.AddComponent<StationUI>();
            UI.Setup(this);
            Profile = CharacterSlots.LoadCurrent() ?? NewRandomProfile();
        }

        /// <summary>Uses one camera for the game and disables any others in the scene (they would hide the follow camera).</summary>
        void SetupCamera()
        {
            Camera cam = Camera.main;
            Camera[] all = FindObjectsOfType<Camera>();
            if (cam == null && all.Length > 0) cam = all[0];
            if (cam == null)
            {
                GameObject c = new GameObject("Main Camera");
                c.tag = "MainCamera";
                cam = c.AddComponent<Camera>();
                c.AddComponent<AudioListener>();
            }
            foreach (Camera other in all) if (other != cam) other.enabled = false;
            cam.enabled = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.025f, 0.05f);
            cam.orthographic = true;
            // Scripts left on the camera by older scenes must not move it; StationGame drives it in LateUpdate.
            foreach (MonoBehaviour mb in cam.GetComponents<MonoBehaviour>()) if (mb != null) mb.enabled = false;
            Post = cam.GetComponent<PostFX>() ?? cam.gameObject.AddComponent<PostFX>();
            Post.enabled = true;
            CameraRig = new FollowCamera(cam);
            CameraRig.PixelScale = Screen.height >= 1300 ? 3f : 2f;   // a step further out: more of the station in view
            Post.PixelStep = Mathf.Max(1, Mathf.RoundToInt(CameraRig.PixelScale));
        }

        void Start()
        {
            StationDemo.AttachIfRequested(this);
            StationNetDemo.AttachIfRequested(this);
            if (StationDemo.Active) { BuildMenuBackground(); return; }   // the screenshot runs drive the menus themselves
            Phase = GamePhase.Boot;
            Sound.InMenu = true;
            StartCoroutine(Boot());
        }

        /// <summary>The boot screen's real loading, a step a frame or two so the bar moves, then the fade to the menu.</summary>
        System.Collections.IEnumerator Boot()
        {
            string[] names = { "Инициализация систем", "Каталог экипажа и профессий", "База предметов BlueMoon", "Химия и реагенты", "Карта станции NTSS Box", "Экипаж на борту", "Готово" };
            for (int step = 0; step < names.Length; step++)
            {
                UI.BootStep = names[step];
                yield return null;
                yield return null;
                try
                {
                    switch (step)
                    {
                        case 1: if (Catalog == null) Catalog = CrewCatalog.Instance; break;
                        case 2: ContentDB db = ContentDB.Instance; break;
                        case 3: Chem.Get(Chem.Water); break;
                        case 4: EnsureStation(); break;
                        case 5: if (NetRole == NetRole.None && Phase == GamePhase.Boot) BuildMenuBackground(); break;   // a join already brought its own station
                    }
                }
                catch (Exception e) { Debug.LogException(e); }
                UI.BootProgress = (step + 1f) / names.Length;
            }
            float until = Time.realtimeSinceStartup + 0.9f;   // let the bar fill and the emblem settle
            while (Time.realtimeSinceStartup < until) yield return null;
            UI.FinishBoot();
        }

        public CharacterProfile NewRandomProfile()
        {
            CharacterProfile p = CharacterProfile.Random(menuRng, Catalog);
            p.jobId = "assistant";
            return p;
        }

        public void RandomizeProfile()
        {
            string job = Profile.jobId;
            Profile = NewRandomProfile();
            Profile.jobId = job;
        }

        public void SaveBotCount()
        {
            PlayerPrefs.SetInt("sf.bots", BotCount);
            PlayerPrefs.Save();
        }

        string loadedStationId;

        void EnsureStation(string station = null)
        {
            station = station ?? StationId;
            if (file != null && loadedStationId == station) return;
            file = StationFile.Load(station);
            atlas = new StationAtlas(file, station);
            loadedStationId = station;
        }

        /// <summary>A small crew wandering the real station behind the main menu.</summary>
        void BuildMenuBackground()
        {
            try
            {
                EnsureStation();
                Sim = new StationSim(file, Catalog, Environment.TickCount);
                Sim.GenerateCrew(14);
                Renderer.Build(Sim, atlas);
                SpawnPawns();
                CameraRig.Target = null;
                CameraRig.FreeFocus = MenuFocus(file);
                CameraRig.SnapTo(CameraRig.FreeFocus);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        void SpawnPawns()
        {
            foreach (PawnView v in pawns.Values) if (v != null) Destroy(v.gameObject);
            pawns.Clear();
            ClearGhosts();
            foreach (CrewMember c in Sim.Crew) AddPawn(c);
        }

        void AddPawn(CrewMember c)
        {
            GameObject go = new GameObject((c.IsPlayer ? "Player_" : "Crew_") + c.Name);
            PawnView v = go.AddComponent<PawnView>();
            v.Setup(c, Sim);
            pawns[c] = v;
        }

        /// <summary>Loads the station, spawns the player in the chosen job and fills the crew.</summary>
        public void StartShift() { StartShift(saveProfile: true); }

        internal void StartShift(bool saveProfile)
        {
            LoadError = null;
            if (NetBeforeShift()) return;   // joining someone else's shift: the host sends the station
            try
            {
                EnsureStation();
                Sim = new StationSim(file, Catalog, Environment.TickCount);
                JobDef job = SelectedJob ?? Catalog.Job(Profile.jobId) ?? Catalog.Job("assistant");
                Profile.jobId = job != null ? job.id : "assistant";
                Sim.AddMember(Profile.Clone(), job, true);
                Sim.GenerateCrew(BotCount);
                Sim.FadeRequested += t => { FadeTimer = 3.5f; FadeText = t; };
                Sim.PlayerCritEmote = Settings.CritEmote;
                Sim.PlayerDeathEmote = Settings.DeathEmote;
                Sim.EventRate = Settings.EventRate;
                Sim.AiLevel = Settings.AiLevel;
                Sim.ShiftMinutes = Settings.ShiftMinutes;
                Sim.Threats = Settings.Threats;
                Sim.PlayerAntagMode = Settings.PlayerAntag;
                // the player rides in on the arrivals shuttle: it drops out of bluespace and docks under the titles
                if (!StartAsObserver) Sim.ArriveByShuttle(Sim.Player, StationUI.ArrivalDockTime);
                Sim.BoardArrivalsAll();   // the shift is starting: everyone else comes in on the same shuttle
                Sound.InMenu = false;
                HookLocalSound();
                Renderer.Build(Sim, atlas);
                SpawnPawns();
                CameraRig.Target = Sim.Player;
                CameraRig.SnapTo(Sim.Player.Position);
                if (!StartAsObserver) Sim.Announce(Sim.Player.Name + ", " + Sim.Player.JobName.ToLower() + ", прибыл(а) на станцию " + Sim.StationName + ".");
                Sim.Announce("Код угрозы: ЗЕЛЁНЫЙ. Экипаж: " + Sim.Crew.Count + ". Рация: ; общий  :e инж.  :s СБ  :m мед.  :n наука  :u карго  :v сервис  :c командование.");
                Phase = GamePhase.Playing;
                if (StartAsObserver) { UI.SkipArrival(); ObserveFromStart(); }
                else UI.PlayArrival();   // the arrivals shuttle drops out of bluespace (StationUI.Intro)
                if (saveProfile) CharacterSlots.SaveCurrent(Profile);
                NetAfterShift();
            }
            catch (Exception e)
            {
                if (NetHostPending)
                {
                    NetHostPending = false;
                    NetShutdown();
                }
                LoadError = e.Message;
                Debug.LogException(e);
                Phase = GamePhase.Jobs;
            }
        }

        /// <summary>The radio beep and positional sounds, heard where the local player stands.</summary>
        void HookLocalSound()
        {
            Sim.Radio.Received += m => { if (m.Channel != null && m.Channel != "ERP" && Sim != null && LocalPlayer != null && m.Speaker != LocalPlayer.Name && (m.ForCrew == 0 || m.ForCrew == LocalPlayer.Id)) Sound.RadioBeep(); };
            Sim.SoundAt += (id, pos) =>
            {
                if (Sim == null || LocalPlayer == null) return;
                if (id.StartsWith("lewd_", StringComparison.Ordinal) && !StationSim.LewdEnabled(LocalPlayer)) return;   // ERP sounds: ERP players only
                Sound.PlayAt(id, pos, LocalPlayer.Position);
            };
        }

        /// <summary>This computer's player (on a network host Sim.Player is briefly another player's while their input runs).</summary>
        public CrewMember LocalPlayer { get { return localPlayerOverride ?? (Sim != null ? Sim.Player : null); } }

        Vector2? evacFocus;

        public void QuitToMenu()
        {
            evacFocus = null;
            NetShutdown();
            CurrentAction = null;
            ParallelActions.Clear();
            QueuedActions.Clear();
            Phase = GamePhase.MainMenu;
            Sound.InMenu = true;
            BuildMenuBackground();
        }

        /// <summary>Behind the main menu: the station itself (the middle of its sector), not the middle of the stitched map
        /// (which lies on another level).</summary>
        static Vector2 MenuFocus(StationFile file)
        {
            StationSector st = System.Array.Find(file.sectors ?? new StationSector[0], s => s.kind == "station");
            if (st != null) return new Vector2(st.x + st.w * 0.5f, st.y + st.h * 0.5f);
            return new Vector2(file.width * 0.45f, file.height * 0.55f);
        }

        float netErrorLogAt;

        void Update()
        {
            if (NetRole != NetRole.Host) { UpdateGame(); return; }
            try { UpdateGame(); }
            catch (Exception error)
            {
                if (Time.realtimeSinceStartup < netErrorLogAt) return;
                netErrorLogAt = Time.realtimeSinceStartup + 3f;
                Debug.LogError("STARFORGE NET frame failed at " + HangWatch.Stage + ", player=" + (Sim?.Player != null)
                    + ", UI=" + (UI != null) + ": " + error);
            }
        }

        void UpdateGame()
        {
            HangWatch.Beat();
            HangWatch.Stage = "Update.NetPoll";
            if (FadeTimer > 0f) FadeTimer -= Time.unscaledDeltaTime;
            NetPoll();
            HangWatch.Stage = "Update.after NetPoll";
            if (Sim == null || (Phase == GamePhase.Loading && NetRole == NetRole.Client)) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (Phase != GamePhase.Playing)
            {
                if (NetRole == NetRole.Client) Sim.MirrorTick(dt); else Sim.Tick(dt);
                menuPan += dt * 0.6f;
                if (Sim.Player == null) CameraRig.FreeFocus = MenuFocus(file) + new Vector2(Mathf.Sin(menuPan * 0.05f) * 30f, Mathf.Sin(menuPan * 0.035f) * 18f);
                Renderer.Refresh(CameraRig.Cam);
                HangWatch.Stage = "Update.AddPawns (not playing)";
                foreach (CrewMember c in Sim.Crew) if (!pawns.ContainsKey(c)) AddPawn(c);
                HangWatch.Stage = "Frame after Update (not playing)";
                return;
            }
            HangWatch.Stage = "Update.PlayerInput";
            // still in bluespace on the arrivals shuttle, or gone with the evacuation: nothing to steer
            // a host with no body of its own (a dedicated host, the network self-test) only runs the station
            bool blocked = Sim.Player == null || UI.Typing || UI.ModalOpen || (Sim.Player.InTransit && !Observer);
            if ((AGhost || Observer) && !blocked)
            {
                // Admin ghost (BM aghost / Barotrauma freecam): fly the camera, the body stays where it is.
                Vector2 g = Vector2.zero;
                if (Keybinds.Held("left") || GIn.GetKey(KeyCode.LeftArrow)) g.x -= 1f;
                if (Keybinds.Held("right") || GIn.GetKey(KeyCode.RightArrow)) g.x += 1f;
                if (Keybinds.Held("up") || GIn.GetKey(KeyCode.UpArrow)) g.y += 1f;
                if (Keybinds.Held("down") || GIn.GetKey(KeyCode.DownArrow)) g.y -= 1f;
                if (ghostWatch != null && g != Vector2.zero) ghostWatch = null;
                ghostPos += g * Time.unscaledDeltaTime * ((Keybinds.CurrentMods() & Keybinds.Shift) != 0 ? 30f : 14f);
                if (ghostWatch != null) ghostPos = ghostWatch.Position;
                if (Observer && !AGhost) SteerObserver(g);
                if (Sim.Player != null) Sim.Player.Velocity = Vector2.zero;
                if (!UI.PointerOverUI) { if (Observer && !AGhost) HandleObserverMouse(); else HandleGhostMouse(); }
                blocked = true;
            }
            if (deniedCooldown > 0f) deniedCooldown -= dt;

            if (!blocked)
            {
                Vector2 input = ReadMoveInput();
                if (Sim.Player.InMachine != null && input != Vector2.zero) { Sim.Resist(Sim.Player); input = Vector2.zero; }
                Sim.MovePlayer(input, dt, Denied);
                HandleModifierKeys();
                HandleKeys();
                if (DragItem != null) HandleItemDrag();
                else if (!UI.PointerOverUI) HandleMouse();
            }
            else if (Sim.Player != null) Sim.Player.Velocity = Vector2.zero;

            HangWatch.Stage = "Update.TickAction";
            TickAction(dt);
            HangWatch.Stage = "Update.NetHostFrame";
            if (NetRole == NetRole.Host) NetHostFrame(dt);
            HangWatch.Stage = "Update.client frame";
            if (NetRole == NetRole.Client) { NetClientFrame(dt, blocked); HangWatch.Stage = "Update.MirrorTick"; Sim.MirrorTick(dt); }
            else if (NetRole == NetRole.Host || !UI.PauseOpen)   // a network game does not pause
            {
                float t = dt * (NetRole == NetRole.Host ? 1f : TimeScale);
                while (t > 0f) { float step = Mathf.Min(t, 0.1f); Sim.Tick(step); t -= step; }
            }
            HangWatch.Stage = "Update.NetHostSnapshots";
            if (NetRole == NetRole.Host) NetHostSnapshots(dt);
            HangWatch.Stage = "Update.Pawns";
            foreach (CrewMember c in Sim.Crew) if (!pawns.ContainsKey(c)) AddPawn(c);
            TickGhosts();
            Renderer.Refresh(CameraRig.Cam);
            HangWatch.Stage = "Update.WorldSound";
            UpdateWorldSound();
            HangWatch.Stage = "Frame after Update (rendering, OnGUI)";
        }

        /// <summary>The ambience of the open ground under the camera (SoundFx.SetWorld): the world's own sound by its type
        /// and the weather's on top; Lavaland's surface rumbles in a light ash wind; indoors and in space, none.</summary>
        void UpdateWorldSound()
        {
            if (Sound == null || Sim == null) return;
            Vector2 cp = CameraRig.Position;
            int ci = Mathf.FloorToInt(cp.x) + Mathf.FloorToInt(cp.y) * Sim.Map.Width;
            string world = null, weather = null;
            float power = 0f;
            if (Sim.Map.InBounds(Mathf.FloorToInt(cp.x), Mathf.FloorToInt(cp.y)) && Sim.IsOutdoor(ci))
            {
                StationSector ps = Sim.PlanetSector;
                bool planetoid = ps != null && cp.x >= ps.x && cp.x < ps.x + ps.w && cp.y >= ps.y && cp.y < ps.y + ps.h;
                string air = planetoid && Sim.Planet != null ? Sim.Planet.air : "lava";
                world = air == "earth" ? "world_shore" : air == "jungle" ? "world_drizzle" : air == "cold" ? "world_tundra" : air == "desert" || air == "thin" ? "world_desert" : "world_lava";
                if (planetoid)
                {
                    string w = Sim.Weather;
                    weather = w == "rain" ? "world_rain" : w == "storm" ? "world_storm" : w == "snow" || w == "blizzard" || w == "dust" || w == "sandstorm" ? "world_wind" : w == "ash" ? "world_ash" : null;
                    power = Sim.WeatherPower;
                }
                else { weather = "world_ash"; power = 0.35f; }
            }
            Sound.SetWorld(world, weather, power, cp);
            // BM area ambience: the buzz and the ambientsounds of the area the camera is in
            string amb = null, buzz = null;
            int ax = Mathf.FloorToInt(cp.x), ay = Mathf.FloorToInt(cp.y);
            if (Sim.Map.InBounds(ax, ay))
            {
                StationArea ar = Sim.Map.AreaAt(ax, ay);
                string ap = ar != null && ar.path != null ? ar.path : "";
                if (world != null) amb = Sim.OnStation(ax, ay) ? null : "amb_mine";
                else if (ap.Length == 0 || ap.StartsWith("/area/space")) amb = "amb_space";
                else
                {
                    amb = ap.Contains("maintenance") ? "amb_maint" : ap.Contains("engine") || ap.Contains("atmos") || ap.Contains("tcom") ? "amb_eng"
                        : ap.Contains("medical") ? "amb_med" : ap.Contains("chapel") ? "amb_holy" : ap.Contains("ai_monitored") || ap.Contains("vault") ? "amb_highsec"
                        : ap.Contains("mine") || ap.Contains("lavaland") || ap.Contains("ruin") ? "amb_mine" : "amb_gen";
                    buzz = amb == "amb_maint" ? "buzz_maint" : Sim.OnStation(ax, ay) ? "buzz_ship" : null;
                }
            }
            Sound.SetArea(amb, buzz);
            // BM machine loops: the supermatter hums (louder with power, the delam loop past 300 damage), PACMANs drone
            Sound.BeginLoops();
            Machine smc = Sim.Supermatter;
            if (smc != null && !smc.Broken)
                Sound.Loop("sm", Sim.SmDamage >= 300f ? "sm_loop_delam" : "sm_loop_calm", smc.Center, cp, Mathf.Clamp(0.5f + Sim.SmPower / 5000f, 0.5f, 1f), 14f);
            foreach (Machine gm in Sim.MachinesOf("generator"))
                if (gm.On && gm.Sheets > 0 && (gm.Center - cp).sqrMagnitude < 144f) Sound.Loop("gen" + gm.Id, "gen_hum", gm.Center, cp, 0.45f, 9f);
            Sound.EndLoops();
        }

        void LateUpdate()
        {
            HangWatch.Stage = "LateUpdate";
            if (CameraRig == null || (Phase == GamePhase.Loading && NetRole == NetRole.Client)) return;
            // During a shift the camera always follows the player (also behind settings or loading screens).
            CameraRig.Target = Sim != null ? Sim.Player : null;
            if (AGhost || Observer) { CameraRig.Target = null; CameraRig.FreeFocus = ghostPos; }
            if (Sim != null && Sim.Player != null && Sim.Player.InTransit && Sim.Player.Riding >= 0 && Sim.Player.Riding < Sim.Shuttles.Count)
            {
                // aboard a shuttle between docks: the camera rides along out of one dock and into the other
                ShuttleCraft s = Sim.Shuttles[Sim.Player.Riding];
                Vector2 rp;
                float rs;
                if (Sim.RideView(Sim.Player, out rp, out rs)) evacFocus = rp;   // on the flying copy, at the player's place aboard
                else if (s.Mode == ShuttleMode.Leaving || s.Mode == ShuttleMode.Arriving) evacFocus = s.Center + ShuttleView.Offset(s, s.Center);
                else if (s.Pair != null && s.Pair.Mode == ShuttleMode.Arriving) evacFocus = s.Pair.Center + ShuttleView.Offset(s.Pair, s.Pair.Center);
                CameraRig.Target = null;
                CameraRig.FreeFocus = evacFocus ?? Sim.Player.Position;
                CameraRig.Snap = evacFocus != null;
            }
            else { evacFocus = null; CameraRig.Snap = false; }
            if (UI != null && UI.CameraView != null) { CameraRig.Target = null; CameraRig.FreeFocus = UI.CameraView.Center; }   // looking through a camera
            // fog of war: seen from the camera while looking through one; a ghost sees it all
            FogOfWar.ViewFrom = UI != null && UI.CameraView != null ? (Vector2?)UI.CameraView.Center : null;
            FogOfWar.SeeAll = AGhost || Observer || (Sim != null && Sim.Player != null && Sim.Player.InTransit && Sim.Player.Riding >= 0);   // in a shuttle between docks: watching from outside
            if (Sim != null && Sim.PendingShake > 0f) { CameraRig.AddShake(Sim.PendingShake * (Settings.ScreenShake ? 1f : 0f)); Sim.PendingShake = 0f; }
            CameraRig.Step(Time.unscaledDeltaTime);
        }

        /// <summary>The walking direction from the movement keys (Ctrl turns on the spot instead).</summary>
        float pixelShiftAt;

        Vector2 ReadMoveInput()
        {
            Vector2 input = Vector2.zero;
            if (Keybinds.Held("left") || GIn.GetKey(KeyCode.LeftArrow)) input.x -= 1f;
            if (Keybinds.Held("right") || GIn.GetKey(KeyCode.RightArrow)) input.x += 1f;
            if (Keybinds.Held("up") || GIn.GetKey(KeyCode.UpArrow)) input.y += 1f;
            if (Keybinds.Held("down") || GIn.GetKey(KeyCode.DownArrow)) input.y -= 1f;
            if (GIn.V == null && demoHold != null)
                input += demoHold == "left" ? Vector2.left : demoHold == "right" ? Vector2.right : demoHold == "up" ? Vector2.up : Vector2.down;
            if ((Keybinds.CurrentMods() & Keybinds.Ctrl) != 0)
            {
                if (input != Vector2.zero && Sim.Player.CanAct) Sim.Player.SetFacing(input);
                input = Vector2.zero;
            }
            // WhiteMoon tilt: hold the key, left/right lean the body 5° a press
            if (Keybinds.Held("tilt"))
            {
                if (input.x != 0f && Sim.Player.CanAct && Time.time >= pixelShiftAt)
                {
                    pixelShiftAt = Time.time + 0.08f;
                    Sim.Player.Tilt = Mathf.Clamp(Sim.Player.Tilt - Mathf.Sign(input.x) * 5f, -45f, 45f);
                }
                return Vector2.zero;
            }
            // WhiteMoon pixel shifting: hold the key and step to nudge the sprite a pixel at a time instead of walking
            if (Keybinds.Held("pixelshift"))
            {
                if (input != Vector2.zero && Sim.Player.CanAct && Time.time >= pixelShiftAt)
                {
                    pixelShiftAt = Time.time + 0.08f;
                    Vector2 ps = Sim.Player.PixelShift + new Vector2(Mathf.Sign(input.x) * (input.x != 0f ? 1f : 0f), Mathf.Sign(input.y) * (input.y != 0f ? 1f : 0f));
                    Sim.Player.PixelShift = new Vector2(Mathf.Clamp(ps.x, -16f, 16f), Mathf.Clamp(ps.y, -16f, 16f));
                }
                return Vector2.zero;
            }
            if (input != Vector2.zero) { Sim.Player.PixelShift = Vector2.zero; Sim.Player.Tilt = 0f; }   // walking off takes the nudge and lean back
            return input;
        }

        void Denied(string message)
        {
            if (deniedCooldown > 0f) return;
            deniedCooldown = 1.5f;
            UI.Toast(message);
            Sound.Error();
        }

        // ------------------------------------------------------------ input

        public bool ThrowMode;
        float attackCooldown;

        public bool AGhost;
        Vector2 ghostPos;
        CrewMember ghostWatch;

        public void ToggleAGhost()
        {
            AGhost = !AGhost;
            ghostWatch = null;
            if (AGhost && Sim != null && Sim.Player != null) ghostPos = Sim.Player.Position;
        }

        /// <summary>Player panel "follow": the ghost camera sticks to that person until you move it.</summary>
        public void WatchInGhost(CrewMember c)
        {
            if (!AGhost) ToggleAGhost();
            ghostWatch = c;
            ghostPos = c.Position;
        }

        void HandleGhostMouse()
        {
            Vector2 w = MouseWorld();
            Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
            bool left = GIn.GetMouseButtonDown(0), right = GIn.GetMouseButtonDown(1);
            if (UI.BuildClick(left, right, w, cell)) return;
            if (left && UI.TryVVPick(Pick(w), cell)) return;
            if (left && UI.TryCommandPick(cell)) return;
            if (!left) return;
            CrewMember who = CrewUnderMouse();
            if (who != null) UI.OpenPlayerPanel(who);
        }

        void HandleKeys()
        {
            CrewMember p = Sim.Player;
            if (attackCooldown > 0f) attackCooldown -= Time.deltaTime;
            if (Sim.PlayerDemand == null && Keybinds.CurrentMods() == 0)
                for (int k = 0; k < 4; k++)
                    if (GIn.GetKeyDown(KeyCode.Alpha1 + k)) SetIntent(k);
            // A key pressed with Shift held is a Shift+key action, not the walk toggle.
            if ((Keybinds.CurrentMods() & Keybinds.Shift) != 0 && GIn.anyKeyDown && !GIn.GetKeyDown(KeyCode.LeftShift) && !GIn.GetKeyDown(KeyCode.RightShift)) MarkShiftUsed();
            for (int z = 0; z < TargetKeys.Length; z++)
                if (Keybinds.Down(TargetKeys[z])) { p.Zone = TargetZones[z]; Sound.Click(); UI.Toast("Цель: " + StationSim.ZoneName(p.Zone) + (z == 2 ? " (пах)" : "") + "."); }
            if (Keybinds.Down("resist")) Resist();
            if (Keybinds.Down("stoppull") || GIn.GetKeyDown(KeyCode.Delete)) { if (StationSim.Pulling(p)) { Sim.StopPull(p); UI.Toast("Вы перестаёте тащить."); } }
            if (Keybinds.Down("jump")) { string j = Sim.Jump(p); if (j != null) UI.Toast(j); }
            p.Blocking = Keybinds.Held("block") && (Keybinds.CurrentMods() & Keybinds.Ctrl) == 0 && StationSim.HandsFree(p) && !UI.Typing;
            if (Keybinds.Down("rest")) ToggleRest();
            if (!StationSim.HandsFree(p))
            {
                // Cuffed, stunned or in crit: only resisting, talking and the radio are left.
                if (Keybinds.Down("drop") || Keybinds.Down("use") || Keybinds.Down("equip") || Keybinds.Down("throw") || Keybinds.Down("give"))
                    UI.Toast(p.Cuffed ? "Руки скованы." : "Вы не в состоянии.");
                return;
            }
            if (Keybinds.Down("drop")) DropOrRelease();
            if (Keybinds.Down("swap")) SwapHands();
            if (Keybinds.Down("use")) UseHeld();
            if (Keybinds.Down("equip"))
            {
                string q = Sim.QuickEquip(p);
                if (q != null) UI.Toast(q); else InteractNearest();
            }
            if (Keybinds.Down("belt")) UI.Toast(Sim.SlotHotkey(p, "belt"));
            if (Keybinds.Down("suitstore")) UI.Toast(Sim.SlotHotkey(p, "suit_storage"));
            if (Keybinds.Down("bag")) UI.Toast(Sim.SlotHotkey(p, "back"));
            if (Keybinds.Down("give"))
            {
                CrewMember t = CrewUnderMouse();
                if (t == null || t == p || (t.Position - p.Position).magnitude > 1.7f) t = Sim.FacingPerson(p, 1.7f);
                string g = Sim.GiveItem(p, t);
                if (g != null) UI.Toast(g); else Sound.Click();
            }
            if (Keybinds.Down("show")) { string s = Sim.ShowItem(p); if (s != null) UI.Toast(s); }
            if (Keybinds.Down("parry")) { string pr = Sim.StartParry(p); if (pr != null) UI.Toast(pr); }
            if (Keybinds.Down("throw")) ToggleThrow();
        }

        static readonly string[] TargetKeys = { "t_head", "t_chest", "t_groin", "t_rarm", "t_larm", "t_rleg", "t_lleg" };
        static readonly string[] TargetZones = { "head", "chest", "chest", "r_arm", "l_arm", "r_leg", "l_leg" };

        public void SwapHands()
        {
            Sim.Player.ActiveHand = 1 - Sim.Player.ActiveHand;
            Sound.Click();
        }

        public void SetIntent(int i)
        {
            Sim.Player.Intent = Mathf.Clamp(i, 0, 3);
            Sound.Click();
        }

        public void DropOrRelease()
        {
            CrewMember p = Sim.Player;
            if (p.BodySprite == "mech_ripley" && p.MechCargo.Count > 0) { Sim.UnloadMech(p); UI.Toast("Груз выгружен."); return; }
            if (p.HeldItem != null) { Sim.Drop(p, p.HeldItem); Sound.Click(); return; }
            if (p.Carrying != null) { Sim.PutDown(p); return; }
            if (p.Grabbing != null) { UI.Toast("Вы отпускаете " + p.Grabbing.FirstName + "."); Sim.ReleaseGrab(p); }
        }

        public void Resist()
        {
            CrewMember p = Sim.Player;
            if (p.GrabbedBy == null && !p.Resting && !p.Cuffed && p.InMachine == null && p.BuckledTo < 0 && p.CarriedBy == null)
            {
                if (p.DentalPill != null) { UI.Toast(Sim.BiteDentalPill(p)); return; }   // BM activate_pill: the dental implant's action
                UI.Toast("Не от чего освобождаться.");
                return;
            }
            Sim.Resist(p);
        }

        public void ToggleThrow()
        {
            if (Sim.Player.HeldItem == null) { UI.Toast("Нечего бросать."); ThrowMode = false; return; }
            ThrowMode = !ThrowMode;
            UI.Toast(ThrowMode ? "Режим броска: ЛКМ — куда бросить." : "Бросок отменён.");
        }

        public void ToggleRest()
        {
            CrewMember p = Sim.Player;
            p.Resting = !p.Resting;
            UI.Toast(p.Resting ? "Вы ложитесь." : "Вы встаёте.");
        }

        /// <summary>A floor item held under the mouse: moved more than a few pixels it is a drag (dropped on a hand slot it
        /// goes into that hand, on yourself into the active hand), otherwise the release is an ordinary click.</summary>
        void HandleItemDrag()
        {
            CrewMember p = Sim.Player;
            Vector2 mw = MouseWorld();
            PickResult under = null;
            if (DragItemMoved || (GIn.mousePosition - dragItemStart).magnitude > 10f) under = Pick(mw);
            ItemEntity box = under != null && under.Item != DragItem ? under.Item : null;
            Machine boxM = under != null ? under.Machine : null;
            if (GIn.GetMouseButton(0))
            {
                if ((GIn.mousePosition - dragItemStart).magnitude > 10f) DragItemMoved = true;   // a few pixels of slack: a click is not a drag
                if (DragItemMoved)
                {
                    string why;
                    int hs = UI.HandSlotAtMouse();
                    if (hs >= 0 || CrewUnderMouse() == p) { DragHint = hs >= 0 && p.Hands[hs] != null ? null : "Взять в руку"; DragWhy = "Эта рука занята"; }
                    else { DragHint = Sim.ItemDropHint(p, DragItem, mw, box, boxM, out why); DragWhy = why; }
                }
                return;
            }
            ItemEntity e = DragItem;
            DragItem = null;
            DragHint = null;
            if (!DragItemMoved) { replayLeft = true; return; }
            DragItemMoved = false;
            if (e.Holder != null || !Sim.Items.Contains(e)) return;
            int hand = UI.HandSlotAtMouse();
            if (hand < 0 && CrewUnderMouse() == p) hand = p.ActiveHand;
            if (hand < 0)
            {
                // free movement: set it down where the cursor is, or into the box / open locker under it
                string dr = Sim.DropDraggedItem(p, e, mw, box, boxM);
                if (dr != null) UI.Toast(dr); else Sound.Click();
                return;
            }
            if (p.Hands[hand] != null) { UI.Toast("Эта рука занята."); return; }
            p.ActiveHand = hand;
            string r = Sim.PickUpActive(p, e);
            if (r != null) UI.Toast(r); else Sound.Click();
        }

        void HandleMouse()
        {
            CrewMember p = Sim.Player;
            Vector2 w = MouseWorld();
            Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
            CrewMember who = CrewUnderMouse();
            // Dragging a person (BM MouseDrop): hold the button on yourself or on someone you hold, release over a chair,
            // a bed, a table, the floor or yourself. Without movement it is an ordinary click.
            if (DragPerson != null)
            {
                if (GIn.GetMouseButton(0))
                {
                    if ((GIn.mousePosition - dragStart).magnitude > 10f) Dragging = true;
                    DragHint = Dragging ? DropHintAt(p, DragPerson, cell, who) : null;
                    return;
                }
                CrewMember dragged = DragPerson;
                bool wasDrag = Dragging;
                DragPerson = null; Dragging = false; DragHint = null;
                if (!wasDrag) { replayLeft = true; return; }
                DropDragged(p, dragged, cell, who);
                return;
            }
            if (UI.Placing && (GIn.GetMouseButtonDown(0) || GIn.GetMouseButtonDown(1) || GIn.GetKeyDown(KeyCode.Escape))) { UI.PlaceClick(GIn.GetMouseButtonDown(0), GIn.GetMouseButtonDown(1) || GIn.GetKeyDown(KeyCode.Escape), cell); return; }   // placing a structure
            if (GIn.GetMouseButtonDown(2))
            {
                int mm = Keybinds.CurrentMods();
                if ((mm & Keybinds.Shift) != 0) { MarkShiftUsed(); PickResult pr = Pick(w); Sim.Point(p, pr.Crew != null ? pr.Crew.Position : w, pr.Crew != null ? pr.Crew.FirstName : pr.Name); }
                else if ((mm & Keybinds.Ctrl) != 0) UI.TagObject(Pick(w), cell);
                else SwapHands();
                return;
            }
            if (GIn.GetMouseButtonDown(1) && (Keybinds.CurrentMods() & Keybinds.Ctrl) != 0 && p.HeldItem != null)
            {
                // BM ctrl + right click: put the held item exactly where the cursor is (on a table or the floor in reach).
                if (!Sim.Adjacent(p, w)) { UI.Toast("Слишком далеко."); return; }
                if (!Sim.Map.IsSolid(cell.x, cell.y) || Sim.Map.IsTable(cell.x, cell.y)) { Sim.PlaceAtPos(p, w); Sound.Click(); }
                return;
            }
            if (UI.BlueprintClick(GIn.GetMouseButton(0), GIn.GetMouseButtonDown(1), cell)) return;   // painting blueprints (StationUI.Blueprints)
            if (UI.BuildClick(GIn.GetMouseButtonDown(0), GIn.GetMouseButtonDown(1), w, cell)) return;
            bool replay = replayLeft;
            replayLeft = false;
            bool left = GIn.GetMouseButtonDown(0) || replay, right = GIn.GetMouseButtonDown(1);
            if (!left && !right) return;
            if (Sim.ArmedPower != null)
            {
                // a bloodsucker's targeted power takes the click (BM InterceptClickOn); right click puts it away
                if (right) { Sim.ArmedPower = null; UI.Toast("Сила отменена."); return; }
                string pr = Sim.FireArmedPower(p, w, who);
                if (pr != null) UI.Toast(pr);
                return;
            }
            // Ctrl+Shift+LMB on a person or yourself: the interaction menu (social actions + ERP)
            if (left && who != null && (Keybinds.CurrentMods() & (Keybinds.Ctrl | Keybinds.Shift)) == (Keybinds.Ctrl | Keybinds.Shift))
            { MarkShiftUsed(); UI.OpenInteraction(who == p ? null : who); return; }
            if (left && !replay && p.HeldItem != null && StationSim.IsCamera(p.HeldItem.Def)) { string ph = Sim.TakePhoto(p, w); if (ph != null) UI.Toast(ph); return; }   // BM camera afterattack: any tile in view
            // a press on a loose item: moved, it is dragged to the cursor (also with Ctrl held); let go without moving, it is a
            // plain click — replayed, so Ctrl + click still pulls it along
            if (left && !replay && who == null && !GIn.GetKey(KeyCode.LeftShift) && !GIn.GetKey(KeyCode.LeftAlt) && p.Intent != StationSim.IntentHarm)
            {
                PickResult dpk = Pick(w);
                if (dpk.Item != null && dpk.Item.Holder == null && Sim.Adjacent(p, dpk.Item.Pos) && !dpk.Item.Def.anchored)
                {
                    DragItem = dpk.Item;
                    DragItemMoved = false;
                    dragItemStart = GIn.mousePosition;
                    return;
                }
            }
            if (left && !replay && who != null && !GIn.GetKey(KeyCode.LeftShift) && !GIn.GetKey(KeyCode.LeftControl) && !GIn.GetKey(KeyCode.LeftAlt)
                && (who == p || p.Grabbing == who || p.PullPerson == who || p.Carrying == who || (who.Lying && (who.Position - p.Position).magnitude < 1.7f && p.Intent == StationSim.IntentHelp)))
            {
                DragPerson = who;
                dragStart = GIn.mousePosition;
                return;
            }
            bool shift = GIn.GetKey(KeyCode.LeftShift) || GIn.GetKey(KeyCode.RightShift);
            if (left && UI.TryVVPick(Pick(w), cell)) return;
            if (HandleModifierClick(left, right, w, cell, who)) return;
            if ((left || (right && CombatMode)) && shift) { ExamineAt(cell, who, w); return; }
            if (ThrowMode && left) { ThrowMode = false; string r = Sim.Throw(p, w); if (r != null) UI.Toast(r); else Sound.Click(); return; }
            // Right click: what is on this tile and what can be done with each thing (disarm intent keeps the shove).
            if (right && !(who != null && who != p && p.Intent == StationSim.IntentDisarm)) { UI.OpenTileMenu(cell, who); return; }
            if (who != null && who != p && left && p.HeldItem != null && StationSim.IsSpraycan(p.HeldItem.Def) && p.Intent != StationSim.IntentHelp)
            { UI.Toast(Sim.SprayAt(p, p.HeldItem, who.Position, who.Cell, -1, null, who)); return; }
            if (who != null && who != p) { ClickPerson(who, left); return; }
            if (left)
            {
                // a secway, a wheelchair, the janicart: get on, or get off the one you ride
                Vehicle veh = Sim.VehicleAt(w, 0.45f);
                if (veh != null)
                {
                    if (p.Vehicle == veh) UI.Toast(Sim.Dismount(p));
                    else if ((veh.Pos - p.Position).magnitude > 1.5f) UI.Toast("Слишком далеко.");
                    else UI.Toast(Sim.Mount(p, veh));
                    return;
                }
            }
            if (left && ClickAnomaly(cell)) return;
            if (ClickCreature(w, left)) return;
            if (left && ClickXenoMachine(cell)) return;
            if (left && ClickKitchenObject(cell)) return;
            if (left && ClickMiningObject(cell)) return;
            if (left && ClickPaperworkObject(cell)) return;
            PickResult pick = Pick(w);
            if (left && ClickAshNest(cell, pick)) return;
            if (left && ClickReflector(cell)) return;
            if (ClickInflatable(cell, left)) return;
            // WhiteMoon quick-deploy barricades: a wrench folds one back
            int qck = left && p.HeldItem != null && p.HeldItem.Def.tool == "wrench" ? Sim.QuickCadeAt(cell) : -1;
            if (qck >= 0) { StartAction("Складываете баррикаду", 5f, () => UI.Toast(Sim.FoldQuickCade(p, qck))); return; }
            // WhiteMoon cargo teleporter: on a mark it takes it up, on a tile next to you it sends what lies there to a mark
            if (left && p.HeldItem != null && p.HeldItem.Def.type == StationSim.CargoTeleporter)
            {
                ItemEntity tele = p.HeldItem;
                CargoMark cmk = Sim.CargoMarkAt(cell);
                if (cmk != null) { UI.Toast(Sim.RemoveCargoMark(p, cmk)); return; }
                string why = Sim.CargoTeleCheck(p, tele, cell);
                if (why != null) { UI.Toast(why); return; }
                List<KeyValuePair<string, Action>> to = new List<KeyValuePair<string, Action>>();
                foreach (CargoMark mk in Sim.CargoMarks) { CargoMark dest = mk; to.Add(new KeyValuePair<string, Action>(mk.Name, () => UI.Toast(Sim.CargoTeleport(p, tele, cell, dest)))); }
                UI.OpenChoices(cell, "На какую метку отправить?", to);
                return;
            }
            // WhiteMoon conveyor sorter marks: the lister sets the list, an empty hand turns it, a wrench takes it up
            ConveyorSorter srt = left ? Sim.SorterAt(cell) : null;
            if (srt != null && (p.HeldItem == null || StationSim.IsSorterLister(p.HeldItem.Def) || p.HeldItem.Def.tool == "wrench"))
            {
                string sm = Sim.UseOnSorter(p, srt);
                if (sm != null) { UI.Toast(sm); return; }
            }
            // SierraBay12 chemical mine: a screwdriver disarms a planted one
            ChemMine cm = left && p.HeldItem != null && p.HeldItem.Def.tool == "screwdriver" ? Sim.MineAt(cell) : null;
            if (cm != null) { StartAction("Обезвреживаете мину", 5f, () => UI.Toast(Sim.DisarmMine(p, cm))); return; }
            // WhiteMoon polarized windows: a capacitor installs, a multitool darkens the room's windows (StationSim.Spray)
            if (left && p.HeldItem != null && (p.HeldItem.Def.tool == "multitool" || p.HeldItem.Def.type.StartsWith("/obj/item/stock_parts/capacitor")))
            {
                string pol = Sim.UsePolarizer(p, cell, p.HeldItem);
                if (pol != null) { UI.Toast(pol); if (FogOfWar.Current != null) FogOfWar.Current.Refresh(0f, true); return; }
            }
            // WhiteMoon smithing: forge, anvil, water basin (StationSim.Forging)
            ForgeStation smith = left ? Sim.SmithyAt(cell) : null;
            if (smith != null)
            {
                if (smith.Kind == "wheel" && p.HeldItem != null && p.HeldItem.Def.type == "/obj/item/stack/clay")
                {
                    List<KeyValuePair<string, Action>> wo = new List<KeyValuePair<string, Action>>();
                    foreach (string[] ws in StationSim.WheelShapes) { string shape = ws[0]; wo.Add(new KeyValuePair<string, Action>(ws[1], () => StartAction("Вытягиваете глину на круге", 4f, () => UI.Toast(Sim.ThrowClay(p, smith, p.HeldItem, shape))))); }
                    UI.OpenChoices(cell, "Что вылепить?", wo);
                    return;
                }
                if (smith.Kind == "anvil" && smith.OnAnvil != null && smith.Making == null && p.HeldItem != null && p.HeldItem.Def.tool == "hammer")
                {
                    List<KeyValuePair<string, Action>> fo = new List<KeyValuePair<string, Action>>();
                    foreach (string[] fh in StationSim.ForgeChoices) { string head = fh[0]; fo.Add(new KeyValuePair<string, Action>(fh[1], () => UI.Toast(Sim.UseSmithy(p, smith, p.HeldItem, head)))); }
                    UI.OpenChoices(cell, "Что ковать?", fo);
                    return;
                }
                UI.Toast(Sim.UseSmithy(p, smith, p.HeldItem, null));
                return;
            }
            // WhiteMoon ore veins: a pick works one for 10 s (StationSim.OreVeins)
            OreVeinNode vein = left ? Sim.VeinAt(cell) : null;
            if (vein != null)
            {
                string vc = Sim.VeinCheck(p, vein, p.HeldItem);
                if (vc != null) { UI.Toast(StationSim.VeinName(vein.Kind) + ". " + vc); return; }
                StartAction("Добываете руду", StationSim.VeinMineSeconds, () => UI.Toast(Sim.MineVein(p, vein)));
                return;
            }
            // WhiteMoon ceramics: sand worked into water becomes clay (StationSim.Forging)
            if (left && p.HeldItem != null && p.HeldItem.Def.type == "/obj/item/stack/ore/glass")
            {
                string cl = Sim.MakeClay(p, p.HeldItem, cell);
                if (cl != null) { UI.Toast(cl); return; }
            }
            // Celadon fishing: a rod casts into water, strikes when it bites (StationSim.Fishing)
            if (left && StationSim.IsRod(p.HeldItem)) { UI.Toast(Sim.UseRod(p, p.HeldItem, cell)); return; }
            // WhiteMoon mold: a weapon or a welder cuts and burns it (StationSim.Mold)
            if (left && (Sim.MoldPartAt(cell) != null || (Sim.Map.InBounds(cell.x, cell.y) && Sim.MoldResin.Contains(Sim.Map.Index(cell.x, cell.y)) && p.HeldItem != null)))
            {
                string mo = Sim.AttackMold(p, cell, p.HeldItem);
                if (mo != null) { UI.Toast(mo); return; }
            }
            // the jukebox: its track list (StationSim.Jukebox)
            int jb = left && p.HeldItem == null ? Sim.JukeboxAt(cell) : -1;
            if (jb >= 0)
            {
                List<KeyValuePair<string, Action>> jo = new List<KeyValuePair<string, Action>>();
                foreach (string[] tr in StationSim.JukeboxTracks) { string track = tr[0]; jo.Add(new KeyValuePair<string, Action>(tr[1], () => UI.Toast(Sim.PlayJukebox(p, jb, track)))); }
                jo.Add(new KeyValuePair<string, Action>("Стоп", () => UI.Toast(Sim.PlayJukebox(p, jb, null))));
                UI.OpenChoices(cell, "Музыкальный автомат", jo);
                return;
            }
            // BM decal painter on a floor: a menu of decals (and the colour), turned the way you face
            if (left && p.HeldItem != null && StationSim.IsDecalPainter(p.HeldItem.Def) && Sim.Map.DoorAt(cell.x, cell.y) == null)
            {
                ItemEntity dp = p.HeldItem;
                List<KeyValuePair<string, Action>> dopts = new List<KeyValuePair<string, Action>>();
                foreach (string[] dj in StationSim.DecalJobs) { string decal = dj[0]; dopts.Add(new KeyValuePair<string, Action>(dj[1], () => UI.Toast(Sim.PaintDecal(p, dp, cell, decal) ?? "Разметка нанесена. Тонер: " + Sim.PainterInk(dp) + "."))); }
                dopts.Add(new KeyValuePair<string, Action>("Сменить цвет", () => UI.Toast(Sim.CycleDecalColor(dp))));
                UI.OpenChoices(cell, "Разметка пола (" + Sim.DecalColorOf(dp) + ")", dopts);
                return;
            }
            // the airlock painter on an airlock: a menu of BM's paint jobs (StationSim.AirlockPainter)
            if (left && p.HeldItem != null && StationSim.IsAirlockPainter(p.HeldItem.Def))
            {
                DoorState pd = Sim.Map.DoorAt(cell.x, cell.y);
                if (pd != null && pd.Info.kind == "airlock")
                {
                    List<string[]> jobs = Sim.PaintJobsFor(pd);
                    if (jobs.Count == 0) { UI.Toast("Для этого шлюза нет окрасов."); return; }
                    ItemEntity painter = p.HeldItem;
                    List<KeyValuePair<string, Action>> opts = new List<KeyValuePair<string, Action>>();
                    foreach (string[] j in jobs)
                    {
                        string job = j[1];
                        opts.Add(new KeyValuePair<string, Action>(j[0], () => { string pr = Sim.PaintAirlock(Sim.Player, painter, pd, job); UI.Toast(pr ?? "Шлюз перекрашен. Тонер: " + Sim.PainterInk(painter) + "/" + StationSim.PainterCharges + "."); }));
                    }
                    UI.OpenChoices(cell, "Окрас шлюза (тонер " + Sim.PainterInk(painter) + "/" + StationSim.PainterCharges + ")", opts);
                    return;
                }
            }
            // a click on a door opens or shuts it (tools keep their own work on it: crowbar, welder, multitool, screwdriver)
            if (left && (p.HeldItem == null || string.IsNullOrEmpty(p.HeldItem.Def.tool) || StationSim.IsEmag(p.HeldItem.Def)) && pick.Door != null && ClickDoor(cell)) return;
            if (who == p && left && p.HeldItem != null) { UseOnSelf(); return; }
            // What the cursor is on (by sprite), not just the tile.
            List<ItemEntity> items = new List<ItemEntity>();
            if (pick.Item != null) items.Add(pick.Item);
            // a wall-mounted button or APC registered on a door's tile must not take the click meant for the door
            Machine mach = pick.Machine;
            if (!p.CanAct) { UI.Toast("Вы не можете действовать."); return; }
            if (p.HeldItem != null && StationSim.IsSpraycan(p.HeldItem.Def) && p.Intent != StationSim.IntentHarm && items.Count == 0)
            {
                int pobj = pick.Object >= 0 ? pick.Object : mach != null ? mach.ObjIndex : -1;
                string sr = Sim.SprayAt(p, p.HeldItem, w, cell, pobj, pick.Door, null);
                if (sr != null) UI.Toast(sr);
                return;
            }
            // tools and stacks on walls, girders, frames, machines, windows: building and taking apart by hand (BM tool_act)
            if (p.HeldItem != null && p.Intent != StationSim.IntentHarm && pick.Item == null)
            {
                Int2 buildCell = cell;
                if (pick.Object >= 0)
                {
                    StationObject target = Sim.Map.File.objects[pick.Object];
                    buildCell = new Int2(target.x, target.y);
                }
                BuildStep bs = Sim.PlanBuild(p, buildCell, p.HeldItem, pick.Object, mach, pick.Door, precise: true);
                if (bs != null)
                {
                    if (bs.Seconds <= 0f) { string br = bs.Do(); if (br != null) UI.Toast(br); }
                    else StartAction(bs.Label, bs.Seconds, () => { string br = bs.Do(); if (br != null) { UI.Toast(br); Sound.Build(); } });
                    return;
                }
            }
            if (p.BodySprite == "mech_ripley")
            {
                if (items.Count > 0) { string r = Sim.ClampItem(p, items[0]); UI.Toast(r ?? "Зажим: " + items[0].Def.name + " в грузовом отсеке (" + p.MechCargo.Count + "/15)."); return; }
            }
            // A pen or a stamp on a sheet: read and write it, stamp it.
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsPaper(items[0].Def) && (StationSim.IsPen(p.HeldItem.Def) || StationSim.IsStamp(p.HeldItem.Def)) && Sim.Adjacent(p, items[0].Pos))
            { UI.OpenPaper(items[0]); return; }
            // Xenoarchaeology: a hammer, a brush, a scanner or the tape on a strange rock (Splurt strangerock attackby)
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsStrangeRock(items[0].Def) && StationSim.IsXenoTool(p.HeldItem.Def) && Sim.Adjacent(p, items[0].Pos))
            {
                ItemEntity xrock = items[0], xtool = p.HeldItem;
                StartAction(StationSim.XenoLabel(xtool), StationSim.XenoSeconds(xtool), () => UI.Toast(Sim.XenoWork(p, xtool, xrock) ?? ""));
                return;
            }
            // A knife or a rolling pin on food (BM snacks attackby: slice on a table, roll the dough out).
            // BM Hilbert's hotel: the door of a room takes you back out to the sphere
            if (Sim.HotelDoorAt(cell) && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude < 2.2f) { UI.Toast(Sim.HotelLeave(p)); Sound.Click(); return; }
            if (items.Count > 0 && p.HeldItem != null && Sim.Adjacent(p, items[0].Pos))
            {
                string kr = Sim.KitchenUse(p, p.HeldItem, items[0]);
                if (kr != null) { UI.Toast(kr); return; }
            }
            if (p.HeldItem != null && StationSim.IsMailBag(p.HeldItem.Def) && Sim.Adjacent(p, new Vector2(cell.x + 0.5f, cell.y + 0.5f)) && p.Intent != StationSim.IntentHarm)
            {
                int got = Sim.GatherMail(p, p.HeldItem, cell);   // click_gather: the whole tile at once
                if (got > 0) { UI.Toast("В мешок: " + got + " (всего " + p.HeldItem.Contents.Count + "/" + p.HeldItem.Def.storage + ")."); return; }
            }
            if (items.Count > 0 && p.Intent == StationSim.IntentHarm)
            {
                if (!Sim.Adjacent(p, items[0].Pos)) { UI.Toast("Слишком далеко."); return; }
                if (attackCooldown > 0f) return;
                attackCooldown = 0.8f;
                Sim.HitItem(p, items[0], p.HeldItem);
                return;
            }
            if (items.Count > 0 && p.HeldItem != null && Sim.Adjacent(p, items[0].Pos))
            {
                string mr = Sim.ModUse(p, p.HeldItem, items[0]);   // MOD shell / control unit, cyborg endoskeleton, robot parts, MMI
                if (mr != null) { if (mr.Length > 0) UI.Toast(mr); Sound.Click(); return; }
            }
            // forensic scanner at range 8 and evidence bags (BM detectivework)
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsForensicScanner(p.HeldItem.Def) && (items[0].Pos - p.Position).magnitude <= 8.5f)
            { UI.Toast(Sim.ForensicScan(p, p.HeldItem, items[0], null)); return; }
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsEvidenceBag(p.HeldItem.Def) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.BagEvidence(p, p.HeldItem, items[0])); return; }
            // package wrapper and destination tagger (BM sortingmachinery.dm): wrap an item, tag a parcel, set a sorter's filter
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsPackageWrap(p.HeldItem.Def) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.WrapItem(p, p.HeldItem, items[0]) ?? ""); return; }
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsDestTagger(p.HeldItem.Def) && StationSim.IsParcel(items[0].Def) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.TagParcel(p.HeldItem, items[0])); return; }
            if (items.Count == 0 && p.HeldItem != null && StationSim.IsDestTagger(p.HeldItem.Def) && Sim.Adjacent(p, new Vector2(cell.x + 0.5f, cell.y + 0.5f)))
            { string ts = Sim.TagSorter(p.HeldItem, cell); if (ts != null) { UI.Toast(ts); return; } }
            // hand labeler on an item (BM afterattack), broom sweeping a tile
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsPriceTagger(p.HeldItem.Def) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.TagPrice(p, p.HeldItem, items[0])); return; }
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsLabeler(p.HeldItem.Def) && p.HeldItem.On && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.LabelItem(p, p.HeldItem, items[0])); return; }
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsBroom(p.HeldItem.Def) && Sim.Adjacent(p, items[0].Pos))
            { int sw = Sim.Sweep(p, cell, p.Intent == StationSim.IntentGrab); UI.Toast(sw > 0 ? "Вы сметаете " + sw + " предм." : "Нечего сметать."); return; }
            // a mop dipped into a bucket on the floor (BM bucket attackby mop)
            if (items.Count > 0 && p.HeldItem != null && StationSim.IsMop(p.HeldItem.Def) && StationSim.IsBucket(items[0].Def) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.WetMop(p, p.HeldItem, items[0])); return; }
            // A container in hand on an open container (a bottle on a glass standing on the bar): pour, don't put it down.
            if (items.Count > 0 && p.HeldItem != null && p.HeldItem.Def.volume > 0f && (items[0].Def.volume > 0f || StationSim.IsSlimeExtract(items[0].Def)) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.Pour(p, p.HeldItem, items[0])); return; }
            // The item under the cursor is taken; others on the tile are in the right-click menu.
            if (items.Count > 0 && Sim.Map.IsTable(cell.x, cell.y) && p.HeldItem != null && p.Intent == StationSim.IntentHelp) { Sim.PlaceAtPos(p, w); Sound.Click(); return; }
            if (items.Count > 0 && Sim.Adjacent(p, items[0].Pos) && p.HeldItem == null) { ClickItem(items[0]); return; }
            if (items.Count > 0 && p.HeldItem == null && !Sim.Adjacent(p, items[0].Pos)) { UI.Toast("Слишком далеко — подойдите ближе."); return; }
            if (items.Count > 0 && p.HeldItem != null && p.HeldItem.Def.volume > 0f && (items[0].Def.volume > 0f || StationSim.IsSlimeExtract(items[0].Def)) && Sim.Adjacent(p, items[0].Pos))
            { UI.Toast(Sim.Pour(p, p.HeldItem, items[0])); return; }
            if (items.Count > 0 && items[0].Def.storage > 0 && p.HeldItem != null && Sim.Adjacent(p, items[0].Pos))
            { string r = Sim.PutInStorage(p, items[0]); UI.Toast(r ?? ("Положено в " + items[0].Def.name + ".")); return; }
            if (mach != null && StationSim.IsRoomAtmosDevice(mach)) mach = null;   // vents and scrubbers are set from the air alarm, not by hand
            if (mach != null && (mach.Center - p.Position).magnitude <= 1.9f) { UseMachine(mach); return; }
            if (pick.Lamp != null)
            {
                ItemEntity held = p.HeldItem;
                string result = held != null && StationSim.IsLightReplacer(held.Def)
                    ? Sim.ReplaceLight(p, pick.Lamp, held) : Sim.LampHand(p, pick.Lamp, held);
                if (result != null) { UI.Toast(result); return; }
            }
            // a mop or soap on a floor tile next to you: clean it (BM mop.dm afterattack, soap do_after cleanspeed)
            if (p.HeldItem != null && (StationSim.IsMop(p.HeldItem.Def) || StationSim.IsSoap(p.HeldItem.Def)) && Mathf.Max(Mathf.Abs(cell.x - p.Cell.x), Mathf.Abs(cell.y - p.Cell.y)) <= 1 && !Sim.Map.IsSolid(cell.x, cell.y))
            {
                ItemEntity tool = p.HeldItem;
                Int2 at = cell;
                float secs = StationSim.CleanSeconds(tool.Def);
                if (secs <= 0f) { if (attackCooldown > 0f) return; attackCooldown = 0.8f; UI.Toast(Sim.CleanTile(p, at, tool)); }
                else StartAction("Оттираете пол мылом", secs, () => UI.Toast(Sim.CleanTile(p, at, tool)));
                return;
            }
            if (ClickBuild(cell)) return;
            if (ClickStructure(cell)) return;
            if (ClickWall(cell)) return;
            if (pick.Door != null && ClickAirlock(cell)) return;
            if (ClickCable(cell)) return;
            if (ClickPipe(cell)) return;
            if (Sim.Map.IsTable(cell.x, cell.y) && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude <= 1.7f)
            {
                // Help intent: put the item where the cursor is, or climb up. Other intents start breaking the table.
                int table = Sim.TouchableObjects(cell).Find(j => Sim.Map.File.objects[j].kind == "table");
                bool hasTable = Sim.TouchableObjects(cell).Exists(j => Sim.Map.File.objects[j].kind == "table");
                if (p.Intent != StationSim.IntentHelp && hasTable)
                {
                    if (attackCooldown > 0f) return;
                    attackCooldown = 0.8f;
                    UI.Toast(Sim.HitObject(p, table, p.HeldItem));
                    return;
                }
                // BM: an empty hand on a table does nothing; you climb by dragging yourself onto it (MouseDrop)
                if (p.HeldItem != null) { Sim.PlaceAtPos(p, w); Sound.Click(); }
                else if (Sim.ItemsAt(cell) == null || Sim.ItemsAt(cell).Count == 0) UI.Toast("Чтобы забраться на стол, перетащите себя на него.");
                return;
            }
            int bi = Sim.Map.Index(cell.x, cell.y);
            if (Sim.Breaches.Contains(bi) && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude < 2f) { WorkOnTaskAt(cell); return; }
            StationTask task = Sim.Tasks.Find(t => !t.Done && t.Cell == cell);
            if (task != null && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude < 2.2f) { WorkOnTaskAt(cell); return; }
        }

        /// <summary>Rods, tiles, a crowbar or wirecutters on a tile: lattice, plating, floor, pry, take apart.</summary>
        bool ClickBuild(Int2 cell)
        {
            CrewMember p = Sim.Player;
            float secs;
            if (p.HeldItem != null && (StationSim.IsRcd(p.HeldItem.Def) || StationSim.IsRpd(p.HeldItem.Def) || StationSim.IsPlumbRcd(p.HeldItem.Def)))
            {
                // BM RCD / RPD: a tile at arm's length, a progress bar as long as rcd_vals' delay
                ItemEntity tool = p.HeldItem;
                string rl = Sim.RapidLabel(p, cell, tool, out secs);
                if (rl == null) return false;
                if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                if (secs <= 0f) { UI.Toast(Sim.RapidDo(p, cell, tool)); Sound.Build(); return true; }
                StartAction(rl, secs, () => { UI.Toast(Sim.RapidDo(p, cell, tool)); Sound.Build(); });
                return true;
            }
            string label = Sim.BuildLabel(p, cell, p.HeldItem, out secs);
            if (label == null) return false;
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
            if (secs <= 0f) { UI.Toast(Sim.Build(p, cell, p.HeldItem)); Sound.Build(); return true; }
            StartAction(label, secs, () => { UI.Toast(Sim.Build(p, cell, p.HeldItem)); Sound.Build(); });
            return true;
        }

        /// <summary>
        /// Harm intent on a wall next to you: blades scratch it, heavy things dent it and shake the camera, picks
        /// and drills dig through; a lit welder cuts it apart slowly and cleanly (BM wall deconstruction).
        /// </summary>
        bool ClickWall(Int2 cell)
        {
            CrewMember p = Sim.Player;
            if (!Sim.Map.InBounds(cell.x, cell.y) || Sim.Map.File.turfKind[Sim.Map.Index(cell.x, cell.y)] != StationFile.TurfWall) return false;
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.6f) return false;
            ItemEntity h = p.HeldItem;
            int wi = Sim.Map.Index(cell.x, cell.y);
            if (Sim.IsCaveEdge(wi)) { UI.Toast("Эта порода слишком прочная: дальше только космос."); return true; }
            if (h != null && StationSim.IsMiningScanner(h.Def) && Sim.GibtoniteAt(cell) != null) { UI.Toast(Sim.DefuseGibtonite(p, cell, h)); return true; }   // gibtonite/attackby: the scanner stops the chain
            if (Sim.IsMineralRock(cell))
            {
                // BM mineral/attackby: a pick or drill digs in 40 ds × toolspeed
                float dig = StationSim.DigSeconds(h);
                if (dig < 0f) { UI.Toast("Породу берёт только кирка или бур."); return true; }
                StartAction("Копаете породу", dig, () => { string dr = Sim.Dig(p, cell); if (dr != null) UI.Toast(dr); });
                return true;
            }
            if (h != null && h.Def.tool == "welder" && p.Intent != StationSim.IntentHarm)
            {
                if (!h.On) { UI.Toast("Сначала зажгите сварку (Z)."); return true; }
                if (Sim.IsReinforcedWall(cell)) { UI.Toast("Армированную стену сразу не разрезать: начните с кусачек."); return true; }
                StartAction("Разрезаете стену сваркой", 8f, () => { Sim.BreakWall(cell, p, false); Sound.Build(); });
                return true;
            }
            if (p.Intent != StationSim.IntentHarm) return false;
            if (attackCooldown > 0f) return true;
            attackCooldown = h != null && h.Def.wclass >= 3 ? 1.1f : 0.8f;
            string r = Sim.HitWall(p, cell, h);
            if (r != null) UI.Toast(r);
            return true;
        }

        /// <summary>Window or grille on the tile: knock with an empty hand, bang it with the harm intent, cut a grille with wirecutters.</summary>
        bool ClickStructure(Int2 cell)
        {
            CrewMember p = Sim.Player;
            List<int> objs = Sim.TouchableObjects(cell);
            int idx = objs.FindIndex(j => StationSim.Breakable(Sim.Map.File.objects[j]) && Sim.Map.File.objects[j].kind != "table");
            if (idx < 0) return false;
            int k = objs[idx];
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.8f) { UI.Toast("Слишком далеко."); return true; }
            StationObject o = Sim.Map.File.objects[k];
            ItemEntity h = p.HeldItem;
            if (o.kind == "grille" && h != null && h.Def.tool == "wirecutter")
            {
                StartAction("Перекусываете решётку", 3f, () => Sim.HitObject(p, k, p.HeldItem));
                return true;
            }
            if (p.Intent == StationSim.IntentHarm)
            {
                if (attackCooldown > 0f) return true;
                attackCooldown = 0.8f;
                UI.Toast(Sim.HitObject(p, k, h));
                return true;
            }
            if (h == null && !StationSim.IsBarricade(o)) { Sim.KnockOn(p, new Vector2(cell.x + 0.5f, cell.y + 0.5f), o.kind == "window", o.kind == "window" ? "окно" : "решётку"); return true; }
            return false;
        }

        /// <summary>A click on a closed door opens it when the ID allows, otherwise it buzzes.</summary>
        bool ClickDoor(Int2 cell)
        {
            CrewMember p = Sim.Player;
            DoorState d = Sim.Map.DoorAt(cell.x, cell.y);
            if (d == null) return false;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (d.Manual && (at - p.Position).magnitude <= 1.8f)
            {
                // a BM mineral door: pushed open and pulled shut by hand, it stays as it is left
                if (d.Open && Sim.Crew.Exists(oc => !oc.Dead && oc.Cell.x == cell.x && oc.Cell.y == cell.y)) { UI.Toast("В проходе кто-то стоит."); return true; }
                d.Open = !d.Open;
                d.CloseTimer = d.Open ? 6f : 0f;   // its creak plays from the door's state change (StationSim.Feedback)
                return true;
            }
            if (d.Open)
            {
                // an open airlock or glass door shuts on a click (the same rules as opening it: power, bolts, access)
                if ((at - p.Position).magnitude > 1.8f || d.ButtonOnly) return false;
                if (Sim.Crew.Exists(oc => !oc.Dead && oc.Cell.x == cell.x && oc.Cell.y == cell.y)) { UI.Toast("В проходе кто-то стоит."); return true; }
                if (d.Bolted || d.Welded) { Sim.Sfx("denied", at); UI.Toast(d.Welded ? "Шлюз заварен." : "Болты опущены."); return true; }
                if (!Sim.DoorPowered(d) || d.Forced) { UI.Toast("Без питания его не закрыть рукой - нужен лом."); return true; }
                if (d.Public || p.Access.Allows(d.Info) || Sim.GodMode) { d.Open = false; d.CloseTimer = 0f; return true; }
                Sim.Sfx("denied", at);
                UI.Toast("Доступ запрещён.");
                return true;
            }
            if ((at - p.Position).magnitude > 1.8f) return false;
            if (d.ButtonOnly) { UI.Toast("Гермозатвор открывается кнопкой на стене."); return true; }
            if (p.HeldItem != null && StationSim.IsEmag(p.HeldItem.Def)) { UI.Toast(Sim.EmagDoor(p, p.HeldItem, d) ?? ""); return true; }   // BM emag_act
            if (d.Bolted) { Sim.Sfx("denied", at); UI.Toast("Болты опущены."); return true; }
            if (!Sim.DoorPowered(d) && !Sim.GodMode) { UI.Toast("Шлюз без питания: открыть можно только ломом."); return true; }
            if (d.Public || p.Access.Allows(d.Info) || Sim.GodMode) { d.Open = true; d.CloseTimer = 3f; return true; }
            Sim.Sfx("denied", at);
            UI.Toast("Доступ запрещён.");
            return true;
        }

        /// <summary>Shift + left click: SS13 examine of the topmost thing on the tile, printed to the chat.</summary>
        /// <summary>Slimes and monkeys: a slime scanner reads them, harm intent or a weapon hits them.</summary>
        bool ClickCreature(Vector2 w, bool left)
        {
            CrewMember p = Sim.Player;
            Creature cr = Sim.CreatureAt(w, 0.5f);
            if (cr == null || !left) return false;
            ItemEntity h = p.HeldItem;
            if (h != null && h.Def.type.StartsWith("/obj/item/slime_scanner")) { UI.Toast(DescribeCreature(cr)); Sound.Click(); return true; }
            if (StationSim.IsBotKind(cr.Kind) && h != null && !cr.Dead)   // BM bot attackby: panel, welder, ID, upgrades
            {
                string bu = Sim.BotUseItem(p, cr, h);
                if (bu != null) { UI.Toast(bu); Sound.Click(); return true; }
            }
            if (h != null && h.Def.kind == "food" && p.Intent != StationSim.IntentHarm && cr.Kind == "fauna")   // SierraBay12 taming: feed by hand
            {
                string fr = Sim.FeedCreature(p, cr, h);
                if (fr != null) { UI.Toast(fr); return true; }
            }
            if (h == null && p.Intent != StationSim.IntentHarm && cr.Owner == p) { UI.Toast(Sim.CommandPet(p, cr)); return true; }
            if (p.Intent == StationSim.IntentHarm || (h != null && h.Def.force >= 5))
            {
                if (attackCooldown > 0f) return true;
                attackCooldown = 0.8f;
                string r = Sim.HitCreature(p, cr, h);
                if (r != null) UI.Toast(r);
                return true;
            }
            if (StationSim.IsBotKind(cr.Kind) && !cr.Dead && (cr.Position - p.Position).magnitude < 1.6f) { UI.OpenBot(cr); return true; }   // BM: a click opens the bot's control panel
            if (cr.Kind == "fauna" && !cr.Dead)
            {
                FaunaDef fd = StationSim.FaunaOf(cr.Type);
                if (fd != null && fd.role == "pet" && (cr.Position - p.Position).magnitude < 1.6f) { UI.Toast("Вы гладите: " + cr.Name + "."); return true; }   // BM: help intent pets an animal
            }
            UI.Toast(DescribeCreature(cr));
            return true;
        }

        static string DescribeCreature(Creature c)
        {
            if (c.Kind == "fauna")
            {
                FaunaDef d = StationSim.FaunaOf(c.Type);
                string nm = c.Name.Length > 0 ? char.ToUpper(c.Name[0]) + c.Name.Substring(1) : c.Name;
                if (c.Dead) return nm + " мёртв.";
                if (d == null) return nm + ".";
                string what = d.role == "hostile" ? "опасен — нападает на всех, кого видит" : d.role == "retaliate" ? "мирный, пока его не трогают"
                            : d.role == "pet" ? "станционный любимец (клик — погладить)" : d.role == "critter" ? "пугливый, убегает от людей" : "пасётся и никого не трогает";
                return nm + ": " + what + ". Здоровье " + Mathf.RoundToInt(c.Health) + "/" + Mathf.RoundToInt(d.health) + ".";
            }
            string hp = Mathf.RoundToInt(c.Health) + "/" + Mathf.RoundToInt(StationSim.BotMaxHealth(c));
            if (c.Kind == "medbot") return c.Dead ? "Сломанный медбот: остывает на полу." : "Медбот: лечит раненых рядом (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "secbot") return c.Dead ? "Сломанный секбот: валяется на полу." : "Секбот: патрулирует и задерживает разыскиваемых (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "firebot") return c.Dead ? "Сломанный пожарный бот: валяется на полу." : "Пожарный бот: тушит очаги и горящих людей (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "cleanbot") return c.Dead ? "Сломанный уборочный бот: валяется на полу." : "Уборочный бот: выискивает грязь (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "honkbot") return c.Dead ? "Сломанный хонкбот: валяется на полу." : "Хонкбот: ходит за людьми и сигналит (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "floorbot") return c.Dead ? "Сломанный флорбот: валяется на полу." : "Флорбот: заделывает оголённый пол плиткой (клик — панель). Целостность " + hp + ".";
            if (c.Kind == "monkey") return c.Dead ? "Мёртвая обезьяна. Переработчик обезьян сделает из неё кубик." : "Обезьяна. Слаймы ею питаются.";
            if (c.Dead) return "Мёртвый " + c.Colour + " слайм. Процессор слаймов достанет из него экстракт.";
            return c.Name + " — питание " + Mathf.RoundToInt(c.Nutrition) + ", рост " + c.AmountGrown + "/10, шанс мутации " + Mathf.RoundToInt(c.MutationChance) + "%, здоровье " + Mathf.RoundToInt(c.Health) + ".";
        }

        /// <summary>The slime processor and the monkey recycler (map objects).</summary>
        bool ClickXenoMachine(Int2 cell)
        {
            CrewMember p = Sim.Player;
            foreach (int k in Sim.TouchableObjects(cell))
            {
                string t = Sim.Map.File.objects[k].type;
                bool proc = t.StartsWith("/obj/machinery/processor/slime"), rec = t.StartsWith("/obj/machinery/monkey_recycler");
                if (!proc && !rec) continue;
                if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
                StartAction(proc ? "Процессор перерабатывает слаймов" : "Переработчик перемалывает обезьян", 3f, () => UI.Toast(Sim.ProcessCreatures(at, proc)));
                return true;
            }
            return false;
        }

        /// <summary>Fax machines and photocopiers (BM paperwork machinery on the map).</summary>
        /// <summary>The ash walkers' nest: harm intent hits it (the held item's force, else a punch).</summary>
        bool ClickAshNest(Int2 cell, PickResult pick)
        {
            CrewMember p = Sim.Player;
            foreach (StationSim.AshNest n in Sim.AshNests)
            {
                if (n.Broken || StationSim.CellOf(n.At).x != cell.x || StationSim.CellOf(n.At).y != cell.y) continue;
                if ((n.At - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                if (p.Intent != StationSim.IntentHarm) { UI.Toast("Гнездо пеплоходцев: живая плоть некрополя. Бейте в режиме вреда, чтобы разрушить."); return true; }
                if (attackCooldown > 0f) return true;
                attackCooldown = 0.8f;
                float dmg = p.HeldItem != null ? Mathf.Max(5f, p.HeldItem.Def.force) : 5f;
                UI.Toast(Sim.HitAshNest(p, n, dmg));
                return true;
            }
            // a blueprint built by hand: the material in hand, the work time, the thing (StationSim.Blueprints)
            {
                Blueprint bp = Sim.BlueprintAt(cell);
                if (bp != null)
                {
                    BlueprintKind bk = StationSim.BlueprintKindOf(bp.Kind);
                    if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Чертёж: " + bk.Name.ToLowerInvariant() + ". Подойдите ближе."); return true; }
                    bool has = bk.Material == null || (p.HeldItem != null && p.HeldItem.Def.type.StartsWith(bk.Material) && p.HeldItem.Amount >= bk.Amount);
                    if (!has) { UI.Toast("Чертёж: " + bk.Name.ToLowerInvariant() + ". Нужно " + bk.MaterialName + " ×" + bk.Amount + " в руке."); return true; }
                    Blueprint target = bp;
                    StartAction("Строите: " + bk.Name.ToLowerInvariant(), bk.Work * 0.6f, () => UI.Toast(Sim.BuildBlueprint(p, target)));
                    return true;
                }
            }
            // light fixtures put up and taken down by hand, and the RLD (StationSim.LightBuild)
            {
                ItemEntity lh = p.HeldItem;
                if (lh != null && StationSim.IsRld(lh.Def)) { UI.Toast(Sim.RldUse(p, lh, cell, pick.Lamp)); return true; }
                if (lh != null && StationSim.IsFixtureFrame(lh.Def) && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude <= 1.8f)
                { string mr = Sim.MountFixtureFrame(p, lh, cell); if (mr != null) { UI.Toast(mr); return true; } }
                LightFrame lf = pick.Object >= 0 ? Sim.LightFrames.Find(f => f.Obj == pick.Object) : null;
                if (lf != null) { string wr = Sim.WorkLightFrame(p, lf, lh); if (wr != null) { UI.Toast(wr); return true; } }
                if (lh != null && lh.Def.tool == "screwdriver")
                {
                    LightSource fx = pick.Lamp;
                    if (fx != null) { string or = Sim.OpenFixture(p, fx, lh); if (or != null) { UI.Toast(or); return true; } }
                }
            }
            // a fireplace (StationSim.Hearth): fuel goes in, a flame lights it, an empty hand reads it
            Hearth hr = Sim.HearthAt(cell);
            if (hr != null)
            {
                if ((hr.Center - p.Position).magnitude > 2.2f) { UI.Toast("Слишком далеко."); return true; }
                ItemEntity hh = p.HeldItem;
                if (hh != null && StationSim.HearthFuelOf(hh) > 0f) { UI.Toast(Sim.FeedHearth(p, hr, hh)); return true; }
                if (hh != null && StationSim.IsFlame(hh)) { UI.Toast(Sim.LightHearth(p, hr, hh)); return true; }
                UI.Toast(Sim.HearthText(hr));
                return true;
            }
            // a necropolis tendril (StationSim.Tendrils) the same way
            Tendril td = Sim.TendrilAt(cell);
            if (td == null) td = Sim.TendrilAt(new Int2(cell.x, cell.y - 1));   // its sprite stands two tiles tall
            if (td != null)
            {
                if ((td.Pos - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                if (p.Intent != StationSim.IntentHarm) { UI.Toast("Тендрил некрополя: из него лезут чудовища. Бейте в режиме вреда, чтобы уничтожить."); return true; }
                if (attackCooldown > 0f) return true;
                attackCooldown = 0.8f;
                float tdmg = p.HeldItem != null ? Mathf.Max(5f, p.HeldItem.Def.force) : 5f;
                UI.Toast(Sim.HitTendril(p, td, tdmg));
                return true;
            }
            return false;
        }

        bool ClickPaperworkObject(Int2 cell)
        {
            CrewMember p = Sim.Player;
            foreach (int k in Sim.TouchableObjects(cell))
            {
                string t = Sim.Map.File.objects[k].type;
                bool fax = t.StartsWith("/obj/machinery/fax"), copier = t.StartsWith("/obj/machinery/photocopier");
                if (!fax && !copier) continue;
                if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                ItemEntity h = p.HeldItem;
                if (copier && h != null && h.Def.type.StartsWith("/obj/item/toner")) { UI.Toast(Sim.RefillToner(p, h, k)); return true; }
                if (fax) UI.ShowFax = k; else UI.ShowCopier = k;
                return true;
            }
            return false;
        }

        /// <summary>The ore redemption machine, the mining vendor and the mining shuttle consoles (BM mining machinery on the map).</summary>
        /// <summary>A click on a shuttle console, a ladder or mining machinery (demos call it too).</summary>
        public bool ClickShuttleConsole(Int2 cell) { return ClickMiningObject(cell); }

        bool ClickMiningObject(Int2 cell)
        {
            CrewMember p = Sim.Player;
            // consoles are "computer" objects, which the touchable list leaves to the machines: take them here as well
            List<int> here = Sim.TouchableObjects(cell);
            foreach (int k in Sim.Map.ObjectsAt(cell.x, cell.y))
                if (!Sim.Map.Removed[k] && !here.Contains(k) && Sim.Map.File.objects[k].type.StartsWith("/obj/machinery/computer/")) here.Add(k);
            foreach (int k in here)
            {
                if (Sim.IsOreBox(k))
                {
                    // BM ore box: ore and bags in, an empty hand empties it, a crowbar pries it apart
                    if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                    ItemEntity oh = p.HeldItem;
                    int box = k;
                    if (oh != null && oh.Def.tool == "crowbar") { StartAction("Разламываете ящик", 5f, () => UI.Toast(Sim.PryOreBox(p, box) ?? "")); return true; }
                    if (oh != null) { string ins = Sim.OreBoxInsert(p, k, oh); if (ins != null) { UI.Toast(ins); return true; } continue; }
                    string what = Sim.OreBoxContents(k);
                    int n = Sim.OreBoxDump(k);
                    UI.Toast(n > 0 ? what + " Вы открываете люк — руда высыпается." : what);
                    return true;
                }
                string t = Sim.Map.File.objects[k].type;
                bool orm = t.StartsWith("/obj/machinery/mineral/ore_redemption"), vendor = t.StartsWith("/obj/machinery/mineral/equipment_vendor");
                bool shuttle = t == "/obj/machinery/computer/shuttle/mining";
                bool pod = t.StartsWith("/obj/machinery/computer/shuttle/pod");
                bool lavaland = t == "/obj/machinery/computer/shuttle/mining/common";
                bool ladder = t.StartsWith("/obj/structure/ladder") && Sim.IsLadder(cell);
                if (t == "/obj/structure/pool/ladder")   // BM pool ladder: in, or out from its tile
                {
                    if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                    UI.Toast(Sim.UsePoolLadder(p, cell, Sim.Map.File.objects[k].dir));
                    return true;
                }
                bool evac = t.StartsWith("/obj/machinery/computer/emergency_shuttle");
                bool labor = t.StartsWith("/obj/machinery/computer/shuttle/labor");
                if (!orm && !vendor && !shuttle && !pod && !lavaland && !ladder && !evac && !labor) continue;
                Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
                if ((at - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                // BM shuttle consoles: a window with the shuttle's status and its docks to send it to
                if (pod || lavaland || evac || labor || shuttle)
                {
                    if (Sim.ConsoleShuttle(cell, t) == null) { UI.Toast("Консоль не связана с шаттлом."); return true; }
                    UI.OpenShuttleConsole(cell, t);
                    return true;
                }
                if (ladder)
                {
                    Int2 lc = cell;
                    List<StationSim.LadderWay> ways = Sim.LadderWays(lc);
                    if (ways.Count > 1)
                    {
                        // up or down (or to which of several places): the player picks
                        List<KeyValuePair<string, System.Action>> opts = new List<KeyValuePair<string, System.Action>>();
                        foreach (StationSim.LadderWay w in ways)
                        {
                            StationSim.LadderWay way = w;
                            opts.Add(new KeyValuePair<string, System.Action>(way.Label, () => StartAction("Вы лезете по лестнице", 1.2f, () => UI.Toast(Sim.ClimbLadderTo(p, lc, way)))));
                        }
                        UI.OpenChoices(lc, "Лестница", opts);
                        return true;
                    }
                    StartAction("Вы лезете по лестнице", 1.2f, () => UI.Toast(Sim.ClimbLadder(p, lc) ?? ""));
                    return true;
                }
                if (orm)
                {
                    List<ItemEntity> ores = Sim.OreOn(p);
                    string r = ores.Count > 0 ? Sim.SmeltOre(p, ores) : null;
                    string claim = Sim.ClaimPoints(p);
                    UI.Toast((r != null ? r + " " : "") + claim);
                    return true;
                }
                if (vendor) { UI.ShowMiningVendor = at; return true; }
                return true;
            }
            return false;
        }

        /// <summary>The food processor (food in hand) and the gibber (a monkey next to it): BM kitchen machinery on the map.</summary>
        /// <summary>A reflector within reach: turn its mirror 45° (Shift: the other way), BM AltClick rotate.</summary>
        bool ClickReflector(Int2 cell)
        {
            Reflector r = Sim.ReflectorAt(cell.x, cell.y);
            if (r == null) return false;
            if ((new Vector2(r.X + 0.5f, r.Y + 0.5f) - Sim.Player.Position).magnitude > 1.6f) { UI.Toast("Слишком далеко."); return true; }
            UI.Toast(Sim.RotateReflector(r, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)));
            return true;
        }

        bool ClickKitchenObject(Int2 cell)
        {
            CrewMember p = Sim.Player;
            foreach (int k in Sim.TouchableObjects(cell))
            {
                string t = Sim.Map.File.objects[k].type;
                bool proc = t.StartsWith("/obj/machinery/processor") && !t.StartsWith("/obj/machinery/processor/slime"), gib = t.StartsWith("/obj/machinery/gibber");
                bool extractor = t.StartsWith("/obj/machinery/seed_extractor");
                if (!proc && !gib && !extractor) continue;
                Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
                if ((at - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
                if (extractor)
                {
                    ItemEntity held = p.HeldItem;
                    if (held == null) { UI.Toast("Экстрактор семян: положите в него плод, и он выдаст пакетики семян."); return true; }
                    UI.Toast(Sim.ExtractSeeds(p, held, at));
                    return true;
                }
                if (proc)
                {
                    ItemEntity held = p.HeldItem;
                    ProcessorRule r = Sim.ProcessorRuleFor(held);
                    if (r == null) { UI.Toast(held == null ? "Процессор: положите в него еду (мясо, картофель, морковь, тесто…)." : "Процессор не берёт " + held.Def.name + "."); return true; }
                    StartAction("Процессор перерабатывает " + held.Def.name, r.time / 10f, () => UI.Toast(Sim.ProcessFood(p, held, at)));
                    return true;
                }
                StartAction("Мясорубка работает", 3.5f, () => UI.Toast(Sim.GibMonkey(at)));   // gibtime 40 - 5 x manipulator rating
                return true;
            }
            return false;
        }

        public void ExamineAt(Int2 cell, CrewMember who, Vector2 w)
        {
            string text;
            PickResult pk = Pick(w);
            if (who != null)
            {
                // WhiteMoon/BM examine: a compact card — who, what species and job, then what they wear and how they are
                string body = Sim.Examine(who);
                int nl = body.IndexOf('\n');
                body = nl >= 0 ? body.Substring(nl + 1) : "";
                SpeciesDef sd = who.Profile != null ? Catalog.Species.Find(x => x.id == who.Profile.species) : null;
                string species = who.IsSilicon ? "Синтетик" : who.Profile != null && !string.IsNullOrEmpty(who.Profile.customSpecies) ? who.Profile.customSpecies : sd != null ? sd.name : "Человек";
                bool hidden = who.Disfigured && who != Sim.Player;
                UI.ExamineCardToChat(who == Sim.Player ? who.Name : Sim.VisibleName(who), species + (hidden || who.IsSilicon ? "" : " · " + who.JobName) + (who.Profile != null && who.Profile.age > 0 && !who.IsSilicon ? " · " + who.Profile.age + " лет" : ""), body);
                return;
            }
            else if (pk.Item != null) text = Sim.DescribeItem(pk.Item);
            else if (pk.Machine != null) text = Sim.DescribeMachine(pk.Machine);
            else if (pk.Door != null) text = Sim.DescribeDoor(pk.Door);
            else if (pk.Object >= 0) text = Sim.DescribeObject(pk.Object);
            else text = Sim.DescribeTurf(cell);
            UI.ExamineToChat(text);
        }

        public void ClickItem(ItemEntity e)
        {
            CrewMember p = Sim.Player;
            if (StationSim.IsHotelSphere(e.Def)) { UI.OpenHotel(e); Sound.Click(); return; }   // BM Infinite Dormitories
            if (StationSim.IsIntercom(e.Def) && p.HeldItem == null) { UI.Toast(Sim.ToggleRadioMic(p, e)); return; }   // the intercom's microphone
            if (e.Def.kind == "mech")
            {
                if (p.BodySprite == null && (e.Pos - p.Position).magnitude <= 1.6f) StartAction("Забираетесь в «Рипли»", 2f, () => { Sim.EnterMech(p, e); UI.Toast("Вы в мехе. Z — выйти, ЛКМ по предмету — зажим, Q — выгрузить."); });
                return;
            }
            if (StationSim.IsPaperBin(e.Def) && p.HeldItem == null && e.Holder == null && (e.Pos - p.Position).magnitude <= 1.6f) { UI.Toast(Sim.TakePaper(p, e)); return; }   // BM paper_bin attack_hand
            if (StationSim.IsPaper(e.Def) && e.Holder == null && (e.Pos - p.Position).magnitude <= 1.6f && GIn.GetKey(KeyCode.LeftAlt)) { UI.OpenPaper(e); return; }
            if (p.HeldItem != null && (e.Holder == p || (e.Pos - p.Position).magnitude <= 1.6f))
            {
                string cu = Sim.CardsUse(p, p.HeldItem, e);   // BM cards: into a deck, into a hand, two cards make a hand
                if (cu != null) { UI.Toast(cu); Sound.Click(); return; }
                string mr = Sim.ModUse(p, p.HeldItem, e);   // MOD shell assembly, the control unit's panel, modules and cell
                if (mr != null) { if (mr.Length > 0) UI.Toast(mr); Sound.Click(); return; }
                string ba = Sim.BotAssemblyUse(p, p.HeldItem, e);   // BM bot frames: bucket + sensor, helmet + signaler...
                if (ba != null) { UI.Toast(ba); Sound.Click(); return; }
            }
            string r = Sim.PickUpActive(p, e);
            if (r != null) UI.Toast(r); else Sound.Click();
        }

        /// <summary>A click on another person does what the current intent says (BlueMoon intents).</summary>
        void ClickPerson(CrewMember t, bool left)
        {
            CrewMember p = Sim.Player;
            float dist = (t.Position - p.Position).magnitude;
            ItemEntity held = p.HeldItem;
            if (!p.CanAct) { UI.Toast("Вы не можете действовать."); return; }
            switch (p.Intent)
            {
                case StationSim.IntentHelp:
                    if (!left) { UI.Toast(Sim.Examine(t)); return; }
                    if (held != null && StationSim.IsForensicScanner(held.Def) && dist <= 8.5f) { UI.Toast(Sim.ForensicScan(p, held, null, t)); return; }   // BM detective_scanner, range 8
                    if (dist > 1.7f) { UI.Toast("Ctrl+Shift+ЛКМ или ПКМ → «Меню взаимодействия»."); return; }
                    if (held != null && LewdItemOnPartner(t, held)) return;
                    if (held != null && held.Def.kind == "cuffs" && !t.Cuffed)
                    { StartAction("Надеваете наручники на " + t.FirstName, 3f, () => { if (!Sim.CuffBy(p, t)) UI.Toast(t.FirstName + " вырывается."); }); return; }
                    if (held != null && (held.Def.type.StartsWith("/obj/item/defibrillator") || held.Def.type.StartsWith("/obj/item/shockpaddles")) && t.Dead)
                    { Sim.Sfx("defib", p.Position); StartAction("Заряжаете дефибриллятор", 4f, () => { string r = Sim.Defibrillate(p, t); Sim.Sfx(r == null ? "defib_ok" : "defib_fail", t.Position); UI.Toast(r ?? t.FirstName + " снова дышит!"); }); return; }
                    if (held != null && StationSim.IsHealthAnalyzer(held.Def) && dist <= 1.7f) { UI.Toast(Sim.HealthScan(p, t, held)); return; }   // BM healthanalyzer attack
                    if (held != null && StationSim.IsImplanter(held.Def) && dist <= 1.7f && Sim.ImplantIn(held).Length > 0)   // BM implanter attack: do_mob 50
                    { StartAction("Имплантируете " + t.FirstName, 5f, () => { if (p.HeldItem == held) UI.Toast(Sim.Implant(p, t, held)); }); return; }
                    if (held != null && StationSim.IsBorgUpgrade(held.Def) && t.IsSilicon && dist <= 1.7f)   // BM borg/upgrade attackby with the cover open
                    { StartAction("Устанавливаете модуль в " + t.FirstName, 3f, () => { if (p.HeldItem == held) UI.Toast(Sim.ApplyBorgUpgrade(p, t, held)); }); return; }
                    if (t.Surgery != null && held != null && dist <= 1.7f)
                    { string step = t.Surgery.Def.Steps[t.Surgery.Step]; StartAction(StationSim.StepName(step).Substring(0, 1).ToUpper() + StationSim.StepName(step).Substring(1) + " (" + Mathf.RoundToInt(Sim.StepChance(p, t, held)) + "%)", StationSim.StepSeconds(t), () => UI.Toast(Sim.SurgeryStep(p, t, p.HeldItem))); return; }
                    if (held != null && t.BioLigaments == "hooked" && StationSim.LimbIndexOf(held.Def) >= 0 && dist <= 1.7f)   // bioware ligament hook: TRAIT_LIMBATTACHMENT
                    { StartAction("Вставляете конечность " + t.FirstName, 3f, () => { if (p.HeldItem == held) UI.Toast(Sim.AttachLimbByHand(p, t, held)); }); return; }
                    if (held != null && held.Def.kind == "medical")
                    { StartAction("Обрабатываете раны " + t.FirstName, 2f, () => Sim.UseMedical(p, t, p.HeldItem)); return; }
                    if (StationSim.RepairsProsthesis(held) && dist <= 1.8f && StationSim.DamagedProsthesis(t, p.Zone) >= 0)
                    { StartAction("Чините протез " + t.FirstName, 3f, () => UI.Toast(Sim.RepairProsthesis(p, t, p.HeldItem))); return; }
                    if (t.Critical || t.Dead) { StartAction("Сердечно-лёгочная реанимация", 3f, () => Sim.HelpPerson(p, t)); return; }
                    if (t.Lying) { Sim.HelpPerson(p, t); return; }
                    UI.Toast("Ctrl+Shift+ЛКМ или ПКМ → «Меню взаимодействия».");
                    return;
                case StationSim.IntentDisarm:
                    if (dist > 1.6f) { UI.Toast("Слишком далеко."); return; }
                    if (attackCooldown > 0f) return;
                    attackCooldown = 0.8f;
                    if (left) Sim.Disarm(p, t); else Sim.Shove(p, t);
                    Sound.Click();
                    return;
                case StationSim.IntentGrab:
                    if (dist > 1.6f) { UI.Toast("Слишком далеко."); return; }
                    if (p.Grabbing == t && p.GrabLevel >= 1)
                    {
                        if (p.GrabLevel >= 3) { UI.Toast("Вы уже душите " + t.FirstName + ". Q — отпустить."); return; }
                        StartAction(p.GrabLevel == 1 ? "Усиливаете захват" : "Хватаете за шею", 1.2f, () => { string g = Sim.Grab(p, t); if (g != null) UI.Toast(g); });
                        return;
                    }
                    string gr = Sim.Grab(p, t);
                    if (gr != null) UI.Toast(gr);
                    return;
                default:
                    if (held != null && held.Def.tool == "welder" && t.BleedTotal > 0f && dist <= 1.6f)
                    { StartAction("Прижигаете рану", 3f, () => UI.Toast(Sim.StopBleeding(p, t, p.HeldItem))); return; }
                    AttackAt(t);
                    return;
            }
        }

        /// <summary>LMB on a partner (help intent, in reach) with an ERP item: a toy, the paddle, the feather or a restraint is
        /// offered to them (at once inside a scene with them); the rope opens the ERP panel on them for the tie choice.</summary>
        bool LewdItemOnPartner(CrewMember t, ItemEntity held)
        {
            CrewMember p = Sim.Player;
            string type = held.Def.type;
            if (!StationSim.LewdEnabled(p) || !AdultCatalog.IsAdult(type) || type == AdultCatalog.Barrier) return false;
            if (type == AdultCatalog.Rope) { UI.OpenErpPanel(t); return true; }
            StationSim.LewdAction a;
            if (AdultCatalog.IsToy(type)) a = StationSim.LewdAction.Toy;
            else if (type == AdultCatalog.Paddle) a = StationSim.LewdAction.Spank;
            else if (type == AdultCatalog.Feather) a = StationSim.LewdAction.Tickle;
            else if (AdultCatalog.IsRestraint(type)) a = StationSim.LewdAction.Dress;
            else return false;
            string r = Sim.RequestLewd(p, t, a);
            if (r != null) UI.Toast(r);
            return true;
        }

        void AttackAt(CrewMember who)
        {
            CrewMember p = Sim.Player;
            ItemEntity weapon = p.HeldItem;
            bool ranged = weapon != null && (weapon.Def.kind == "gun");
            if (ranged) { if (attackCooldown > 0f) return; attackCooldown = 0.35f; UI.Toast(Sim.Fire(p, weapon, who.Position)); return; }
            float dist = (who.Position - p.Position).magnitude;
            if (ranged ? (dist > 8f || !Sim.CanSee(p.Position, who.Position, 8f)) : (dist > 1.6f || !Sim.Adjacent(p, who.Position))) { UI.Toast("Слишком далеко."); return; }
            if (attackCooldown > 0f) return;
            attackCooldown = ranged ? 0.5f : 0.8f;   // BM click cooldown
            Sim.Attack(p, who, weapon);
        }

        public Vector2 MouseWorld()
        {
            if (GIn.V != null) return GIn.V.World;   // a network client's cursor, in its own camera
            Vector3 w = CameraRig.Cam.ScreenToWorldPoint(GIn.mousePosition);
            return new Vector2(w.x, w.y);
        }

        public CrewMember CrewUnderMouse()
        {
            if (Sim == null) return null;
            CrewMember c = Picking.CrewAt(Sim, MouseWorld());
            if (c != null && c != Sim.Player && GIn.V == null && !FogOfWar.Visible(c.Position)) return null;   // hidden by the fog of war
            return c;
        }

        /// <summary>E: interact with the machine, item or task right next to the player.</summary>
        void InteractNearest()
        {
            CrewMember p = Sim.Player;
            Machine best = null;
            float bd = 1.9f;
            foreach (Machine m in Sim.Machines)
            {
                if (m.Cls == "camera" || m.Cls == "vent" || m.Cls == "scrubber" || m.Cls == "solar" || m.Cls == "light_switch" || m.Cls == "fire_alarm") continue;
                float d = (m.Center - p.Position).magnitude;
                if (d < bd) { bd = d; best = m; }
            }
            StationTask task = Sim.Tasks.Find(t => !t.Done && (new Vector2(t.Cell.x + 0.5f, t.Cell.y + 0.5f) - p.Position).magnitude < 2.2f);
            if (task != null && (best == null || task.Machine == best || best.Broken)) { WorkOnTaskAt(task.Cell); return; }
            if (best != null) { UseMachine(best); return; }
            ItemEntity it = Sim.NearestFloorItem(p.Position, 1.4f, null);
            if (it != null) { ClickItem(it); return; }
            int bi = Sim.NearestBreach(p.Position, 2f);
            if (bi >= 0) WorkOnTaskAt(Sim.Map.FromIndex(bi));
        }

        public void TryAttack(CrewMember who) { AttackAt(who); }

        bool ApplyHeldToMachine(CrewMember who, Machine machine)
        {
            ItemEntity held = who.HeldItem;
            if (held == null || held.Holder != who || !who.CanAct ||
                Vector2.Distance(who.Position, machine.Center) > 1.9f || Sim.Map.Away(machine.X, machine.Y)) return false;

            string type = machine.Cls;
            bool vessel = (type == "cryo" || type == "chem_master" || type == "chem_heater") && StationSim.IsBeakerLike(held.Def);
            bool sample = type == "analyzer";
            bool sheets = (type == "ore_silo" || type == "protolathe" || type == "autolathe" || type == "imprinter" || type == "mechfab")
                && held.Def.kind == "sheet";
            bool card = type == "id_console" && held.Def.kind == "id";
            if (!vessel && !sample && !sheets && !card) return false;

            // The host replays this world click and owns the transfer.
            if (NetRole == NetRole.Client) return true;
            if (machine.Broken) { UI.Toast("Устройство неисправно."); return true; }
            if (vessel) UI.Toast(Sim.InsertBeaker(who, machine, held));
            else if (sample) UI.Toast(Sim.LoadSample(machine, who) ?? "Образец загружен.");
            else if (card) UI.Toast(Sim.IdInsert(who, machine, held));
            else UI.Toast(Sim.InsertSheets(held) ? "Материал добавлен в силос." : "Этот материал нельзя загрузить.");
            return true;
        }

        public void UseMachine(Machine m)
        {
            CrewMember p = Sim.Player;
            if (StationSim.IsRoomAtmosDevice(m)) return;   // BM: no attack_hand UI on vents/scrubbers; tools still work through PlanBuild
            if (p.HeldItem != null && StationSim.IsEmag(p.HeldItem.Def))
            {
                string em = Sim.EmagMachine(p, p.HeldItem, m);   // BM emag_act
                if (em != null) { UI.Toast(em); return; }
            }
            if (ApplyHeldToMachine(p, m)) return;
            if (p.HeldItem != null && p.HeldItem.Def.tool == "wrench")
            {
                string wr = Sim.WrenchPortable(p, m.Cell);   // a canister / portable pump / scrubber on or off its port
                if (wr != null) { UI.Toast(wr); return; }
            }
            if (m.Occupant != null && m.Cls != "closet" && m.Cls != "disposal" && m.Cls != "sleeper" && m.Cls != "cryo"
                && StationSim.HoldsPeople(m))
            {
                // Sleeper, cryo cell, morgue tray: open it and the person inside comes out.
                string who = m.Occupant.FirstName;
                Sim.EjectOccupant(m, false);
                UI.Toast(m.Name + ": " + who + " снаружи.");
                Sound.Click();
                return;
            }
            // no power in the area (the APC off, its breaker down): the machine is dead to the touch; tools still work on it
            if (Sim.MachineUnpowered(m) && (p.HeldItem == null || string.IsNullOrEmpty(p.HeldItem.Def.tool)))
            { UI.Toast(m.Name + ": нет питания."); Sim.Sfx("tap", m.Center); return; }
            if (m.Cls == "canister" && p.HeldItem != null && StationSim.IsGasTank(p.HeldItem.Def)) { UI.Toast(Sim.FillTankFromCanister(p, m, p.HeldItem)); return; }   // the canister's holding valve
            if (m.Cls == "toilet" && p.HeldItem != null && p.HeldItem.Def.tool == "crowbar")
            { Sim.Sfx("stonedoor", m.Center); StartAction(m.Flip ? "Ставите крышку бачка" : "Снимаете крышку бачка", 3f, () => UI.Toast(Sim.ToiletCistern(p, m))); return; }
            if (m.Cls == "toilet" && p.PullPerson != null && p.Intent == StationSim.IntentGrab)
            { CrewMember v = p.PullPerson; if (m.Opened && v.Cell == m.Cell && p.GrabLevel >= 2) StartAction("Макаете " + v.FirstName + " в унитаз", 3f, () => UI.Toast(Sim.ToiletSwirlie(p, m, v))); else UI.Toast(Sim.ToiletSwirlie(p, m, v)); return; }
            if (m.Cls == "bookcase")   // BM bookcase: a book goes on the shelf, an empty hand picks one off
            {
                if (p.HeldItem != null) { UI.Toast(Sim.BookcasePut(p, m, p.HeldItem)); return; }
                Sim.LoadBookcase(m);
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "sleeper" || m.Cls == "cryo") { UI.OpenMachine(m); return; }   // BM sleeper panel / cryo cell controls
            if (m.Cls == "cryo_console") { UI.OpenMachine(m); return; }
            if (m.Cls == "dna_console") { UI.OpenMachine(m); return; }   // BM DNA console
            if (m.Cls == "clone_console") { UI.OpenMachine(m); return; }   // BM cloning console
            if (m.Cls == "clonepod") { UI.Toast(Sim.ClonePodStatus(m)); return; }   // BM clonepod: a status readout on the glass
            if (m.Cls == "dna_scanner" && m.Occupant == null) { string ds = Sim.PutPersonIn(p, p, m); UI.Toast(ds ?? "Вы ложитесь в ДНК-сканер. Кликните ещё раз, чтобы выйти."); return; }
            if (m.Cls == "holodeck") { UI.OpenMachine(m); return; }   // BM holodeck control console
            if (m.Cls == "pool_controller")   // BM pool controller: a container feeds it, otherwise its window
            {
                string pf = p.HeldItem != null ? Sim.FeedPool(p, m, p.HeldItem) : null;
                if (pf != null) UI.Toast(pf); else UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "pool_filter") { UI.Toast(Sim.SearchPoolFilter(p, m)); return; }
            if (m.Cls == "pool_drain") { UI.Toast("Слив бассейна. Не суйте пальцы."); return; }
            if (m.Cls == "medipen_refiller") { string mr = Sim.UseMedipenRefiller(p, m, p.HeldItem); if (mr != null) UI.Toast(mr); return; }   // BM medipen refiller
            if (StationSim.IsPlumber(m))   // BM plumbing machines: tools, containers, else the window
            {
                string pl = Sim.UsePlumbing(p, m, p.HeldItem);
                if (string.IsNullOrEmpty(pl)) UI.OpenMachine(m); else UI.Toast(pl);
                return;
            }
            if (m.Cls == "color_mate")   // BM Color Mate
            {
                if (p.HeldItem != null) { string cm = Sim.InsertIntoColorMate(p, m, p.HeldItem); UI.Toast(cm ?? "Сюда кладут одежду, рюкзаки, пояса и кошельки."); if (cm != null && cm.StartsWith("Вы кладёте")) UI.OpenMachine(m); }
                else UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "ai_slipper") { UI.Toast(Sim.UseFoamDispenser(p, m)); return; }   // BM foam dispenser   // BM cryopod oversight console
            if (m.Cls == "shieldgen") { UI.Toast(Sim.ToggleShield(p, m)); return; }   // SierraBay12 hull shield
            if (m.Cls == "bsminer" || (m.Cls == "ore_silo" && p.HeldItem != null && p.HeldItem.Def.tool == "multitool"))   // BM bluespace miner (StationSim.HermitChain)
            {
                string bs = Sim.UseOnBsMiner(p, m, p.HeldItem);
                if (bs != null) { UI.Toast(bs); return; }
            }
            if (m.Cls == "cryopod" && m.Occupant == null)   // BM cryopod: climb in (drag someone onto it to put them in)
            {
                string cp = Sim.PutPersonIn(p, p, m);
                UI.Toast(cp ?? "Вы ложитесь в " + m.Name + ". Кликните ещё раз, чтобы выйти.");
                return;
            }
            if (m.Cls == "piano")   // BM stationary instrument: the song editor
            {
                if (p.HeldItem != null && p.HeldItem.Def.tool == "wrench") { UI.Toast(Sim.WrenchInstrument(m)); return; }
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "janicart")   // BM janitorial cart
            {
                if (p.HeldItem != null) UI.Toast(Sim.UseOnJaniCart(p, m, p.HeldItem) ?? "Это сюда не положить.");
                else UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "displaycase")   // BM display case
            {
                string dc = p.HeldItem != null ? Sim.UseOnDisplayCase(p, m, p.HeldItem) : Sim.HandOnDisplayCase(p, m);
                if (dc != null) UI.Toast(dc);
                return;
            }
            if (m.Cls == "noticeboard") { if (p.HeldItem != null) UI.Toast(Sim.PinNotice(p, m, p.HeldItem) ?? "К доске прикалывают бумаги и фото."); else { Sim.LoadNoticeBoard(m); UI.OpenMachine(m); } return; }   // BM notice board
            if (m.Cls == "desk_bell")   // BM desk bell
            {
                if (p.HeldItem != null && p.HeldItem.Def.tool == "screwdriver") { UI.Toast(Sim.FixBell(m)); return; }
                string rb = Sim.RingBell(p, m, p.Intent == StationSim.IntentHarm);
                if (rb != null) UI.Toast(rb);
                return;
            }
            if (m.Cls == "mirror") { UI.OpenMachine(m); return; }
            if (m.Cls == "ammo_workbench") { UI.Toast(Sim.UseAmmoBench(p, m, p.HeldItem)); return; }   // WhiteMoon ammo workbench   // BM mirror: grooming
            if (m.Cls == "loot_pile")   // BM trash pile: scavenge it (12 s, a shovel 7.2 s)
            {
                ItemEntity tool = p.HeldItem != null && p.HeldItem.Def.tool == "shovel" ? p.HeldItem : null;
                if (p.HeldItem != null && tool == null) { UI.Toast("Рыться в куче можно руками или лопатой."); return; }
                StartAction("Роетесь в " + m.Name, StationSim.ScavengeSeconds(tool), () => UI.Toast(Sim.ScavengePile(p, m)));
                return;
            }
            if (m.Cls == "tank_dispenser")   // BM tank dispenser: a tank back in, or one out (help: oxygen, grab/disarm: plasma)
            {
                if (p.HeldItem != null) { UI.Toast(Sim.TankDispPut(p, m, p.HeldItem)); return; }
                UI.Toast(Sim.TankDispTake(p, m, p.Intent == StationSim.IntentGrab || p.Intent == StationSim.IntentDisarm) ?? "");
                return;
            }
            if (m.Cls == "reagent_tank")   // BM reagent dispensers: pepper refiller, liquid cooler, beer keg...
            {
                if (p.HeldItem != null) { UI.Toast(Sim.ReagentTankFill(p, m, p.HeldItem) ?? "Нужна ёмкость."); return; }
                if (m.Type != null && m.Type.StartsWith("/obj/structure/reagent_dispensers/water_cooler")) { UI.Toast(Sim.CoolerCup(p, m) ?? ""); return; }
                UI.Toast(m.Name + ": " + Mathf.RoundToInt(Sim.ReagentTankLeft(m)) + " ед. внутри.");
                return;
            }
            if (m.Cls == "plate_press")   // BM license plate press: a plate in, 4 s of pressing out
            {
                if (p.HeldItem != null) { UI.Toast(Sim.PressLoad(p, m, p.HeldItem) ?? "В пресс кладут только пустые пластины."); return; }
                if (!Sim.PressLoaded(m)) { UI.Toast("Пресс пуст: вставьте пустую пластину."); return; }
                StartAction("Штампуете номерной знак", StationSim.PlatePressTime, () => { string r = Sim.PressFinish(p, m); if (r != null) UI.Toast(r); });
                return;
            }
            if (m.Cls == "civ_bounty") { if (p.HeldItem != null && p.HeldItem.Def.kind == "id") UI.Toast(Sim.CivInsertId(p, m)); else { if (Sim.CivCardHolder(m) == null && p.IdCard != null) Sim.CivInsertId(p, m); UI.OpenMachine(m); } return; }   // BM civilian bounty terminal
            if (m.Cls == "civ_pad") { UI.Toast("Телепад гражданских заданий: положите на него вещи и отправьте с терминала рядом."); return; }
            if (m.Cls == "shieldwallgen")   // BM shield wall generator: wrench, ID, on/off
            {
                if (p.HeldItem != null) { UI.Toast(Sim.ShieldGenUse(p, m, p.HeldItem) ?? Sim.ShieldGenToggle(p, m)); return; }
                UI.Toast(Sim.ShieldGenToggle(p, m) + " Запас: " + Mathf.RoundToInt(Sim.ShieldGenPower(m)) + " / " + Mathf.RoundToInt(StationSim.ShieldMaxPower) + ".");
                return;
            }
            if (m.Cls == "defib_mount")   // BM defibrillator mount: paddles, a defib in or out, the clamps
            {
                if (p.HeldItem != null) { UI.Toast(Sim.MountUse(p, m, p.HeldItem) ?? "Это не повесить на стойку."); return; }
                UI.Toast(p.Intent == StationSim.IntentGrab || p.Intent == StationSim.IntentDisarm ? Sim.MountTakeDefib(p, m) : Sim.MountTakePaddles(p, m));
                return;
            }
            if (m.Cls == "turret_control") { if (p.HeldItem != null && p.HeldItem.Def.kind == "id") UI.Toast(Sim.TurretPanelSwipe(p, m)); else UI.OpenMachine(m); return; }   // BM turretid
            if (m.Cls == "turret") { UI.Toast(m.Name + ": " + (Sim.TurretOn(m) ? (Sim.TurretLethal(m) ? "огонь на поражение" : "оглушение") : "отключена") + (Sim.TurretRaised(m) ? ", поднята" : ", под кожухом") + "."); return; }
            if (m.Cls == "ignition_button") { UI.Toast(Sim.PressIgnitionButton(p, m) ?? "Кнопка ещё не готова."); return; }   // BM ignition switch
            if (m.Cls == "massdriver_button") { UI.Toast(Sim.PressMassDriverButton(p, m) ?? "Кнопка ещё не готова."); return; }   // BM mass driver switch
            if (m.Cls == "sparker") { UI.Toast(p.HeldItem != null && p.HeldItem.Def.tool == "screwdriver" ? Sim.ToggleSparker(m) : "Настенный воспламенитель: управляется кнопкой поджига."); return; }
            if (m.Cls == "massdriver") { UI.Toast("Массовый метатель: управляется кнопкой."); return; }
            if (m.Cls == "washer") { if (p.HeldItem != null) UI.Toast(Sim.WasherLoad(p, m, p.HeldItem)); else UI.OpenMachine(m); return; }   // BM washing machine
            if (m.Cls == "deepfryer")   // BM deep fryer: something in, a grabbed face dunked, or the fried thing out
            {
                if (p.HeldItem != null) { string fi = Sim.FryerInsert(p, m, p.HeldItem); if (fi != null) UI.Toast(fi); return; }
                if (p.PullPerson != null && p.Intent == StationSim.IntentGrab && Sim.FryerItem(m) == null) { string dk = Sim.FryerDunk(p, m, p.PullPerson); if (dk != null) { UI.Toast(dk); return; } }
                UI.Toast(Sim.FryerEject(p, m));
                return;
            }
            if (m.Cls == "smartfridge") { if (p.HeldItem != null) UI.Toast(Sim.FridgeLoad(p, m, p.HeldItem)); else UI.OpenMachine(m); return; }   // BM smartfridge
            if (m.Cls == "biogen") { if (p.HeldItem != null) UI.Toast(Sim.BiogenInsert(p, m, p.HeldItem)); else UI.OpenMachine(m); return; }   // BM biogenerator
            if (m.Cls == "satellite") { UI.Toast(Sim.ToggleSatellite(p, m) + " Покрытие щита: " + Sim.Coverage(Sim.MachinesOf("satellite")) + " / " + StationSim.ShieldCoverageGoal + ", сбито метеоров: " + Sim.SatelliteKills(m) + "."); return; }   // BM satellite/interact
            if (m.Cls == "bookbinder") { UI.Toast(p.HeldItem != null ? Sim.BindPaper(p, m, p.HeldItem) : "Переплётчик: вставьте лист бумаги — получится книга."); return; }
            if (StationSim.IsFixture(m.Cls))
            {
                bool window;
                string res = Sim.UseFixture(p, m, out window);
                if (window) { UI.OpenMachine(m); return; }
                if (res != null) UI.Toast(res);
                return;
            }
            if (m.Cls == "chem_master" || m.Cls == "chem_heater")
            {
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "grinder")
            {
                if (p.HeldItem != null) { UI.Toast(Sim.GrinderInsert(p, m, p.HeldItem)); return; }
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "ame")
            {
                if (p.HeldItem != null && p.HeldItem.Def.type == StationSim.AmeJar) { UI.Toast(Sim.AmeInsertJar(p, m, p.HeldItem)); return; }
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "ame_shield") { UI.Toast(m.AmeCore ? "Ядро реактора: стабильность " + Mathf.RoundToInt(m.AmeStability) + "%." : m.AmeControl != null ? "Секция щита реактора." : "Секция не подключена к блоку управления."); return; }
            if (m.Cls == "turbine_computer" || m.Cls == "compressor" || m.Cls == "turbine") { UI.OpenMachine(m); return; }
            if (m.Cls == "fire_alarm") { UI.Toast(Sim.UseFireAlarm(p, m)); return; }
            if (m.Cls == "flasher_button") { UI.Toast(Sim.PressFlashButton(p, m)); return; }
            if (m.Cls == "curtain") { UI.Toast(Sim.ToggleCurtain(p, m)); return; }
            if (m.Cls == "iv_drip")
            {
                // BM iv_drip: a container goes on the hook; an empty hand detaches, ejects, then switches the mode
                if (p.HeldItem != null) { string ins = Sim.IvInsert(p, m, p.HeldItem); UI.Toast(ins ?? Sim.IvStatus(m)); return; }
                UI.Toast(Sim.IvHand(p, m) + " " + Sim.IvStatus(m));
                return;
            }
            if (m.Cls == "stasis") { UI.Toast(Sim.ToggleStasis(p, m)); return; }
            if (m.Cls == "filing")
            {
                if (p.HeldItem != null) { string put = Sim.FilingPut(p, m, p.HeldItem); if (put != null) UI.Toast(put); return; }
                string fr = Sim.OpenFiling(p, m);
                if (fr != null) UI.Toast(fr); else UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "keycard") { UI.OpenMachine(m); return; }
            if (m.Cls == "flasher")
            {
                bool portable = StationSim.IsPortableFlasher(m);
                if (portable && p.HeldItem != null && p.HeldItem.Def.type.Contains("/wrench")) { UI.Toast(Sim.WrenchFlasher(m)); return; }
                UI.Toast(portable ? (m.On ? "Переносная вспышка закреплена: срабатывает на бегущих рядом." : "Переносная вспышка не закреплена — закрепите гаечным ключом.") : "Настенная вспышка: включается кнопкой.");
                return;
            }
            if (m.Cls == "pscrubber" || m.Cls == "ppump") { UI.OpenMachine(m); return; }
            if (m.Cls == "collector")
            {
                if (p.HeldItem != null && p.HeldItem.Def.type.StartsWith("/obj/item/tank/internals/plasma")) { UI.Toast(Sim.LoadCollector(p, m, p.HeldItem)); return; }
                if (m.Gas == null) { UI.Toast("Коллектору нужен бак с плазмой."); return; }
                UI.Toast(Sim.ToggleCollector(m) + " Плазмы: " + Mathf.RoundToInt(m.Gas.Pl / StationSim.PlasmaTankMoles * 100f) + "%.");
                return;
            }
            if (m.Cls == "generator" && p.HeldItem != null && p.HeldItem.Def.type == StationSim.PlasmaSheet) { UI.Toast(Sim.PacmanFuel(p, m, p.HeldItem)); return; }
            if (m.Cls == "phone")
            {
                // attack_hand: a ringing phone is picked up; the handset in hand goes back on the hook; otherwise the dial
                if (p.Handset == m) { Sim.HangUp(m); UI.Toast("Вы кладёте трубку."); return; }
                if (m.Phone.Holder != null) { UI.Toast("Трубку держит " + Sim.VisibleName(m.Phone.Holder) + "."); return; }
                string pr = Sim.PickUpPhone(p, m);
                if (pr != null) { UI.Toast(pr); return; }
                UI.OpenMachine(m);
                return;
            }
            if (m.Cls == "mailmat")
            {
                ItemEntity mh = p.HeldItem;
                if (mh != null && StationSim.IsMailBag(mh.Def)) { StartAction(mh.Contents.Count > 0 ? "Загружаете письма в почтомат" : "Выгружаете письма в мешок", 2f, () => UI.Toast(Sim.MailmatBag(p, m, mh))); return; }
                if (mh != null && StationSim.IsMail(mh.Def)) { UI.Toast(Sim.MailmatInsert(p, m, mh)); return; }
                if (mh != null && mh.Def.tool == "wrench") { StartAction("Складываете почтомат", 7f, () => UI.Toast(Sim.MailmatFold(p, m))); return; }
                if (mh == null) { UI.Toast(Sim.MailmatDispense(p, m)); return; }
            }
            if (m.Cls == "closet")
            {
                if (m.Opened && p.HeldItem != null) { Sim.PutInto(p, m, p.HeldItem); Sound.Click(); return; }
                string r = Sim.ToggleCloset(p, m);
                if (r != null) UI.Toast(r); else Sound.Click();
                return;
            }
            if (m.Cls == "microwave" && p.HeldItem != null)
            {
                UI.Toast(Sim.MicrowaveInsert(p, m, p.HeldItem));
                return;
            }
            if (m.Cls == "hydro_tray" && m.Plant != null)
            {
                string r = p.HeldItem != null ? Sim.TrayUse(p, m, p.HeldItem) : null;
                UI.Toast(r ?? Sim.TrayHand(p, m));
                return;
            }
            if (m.Cls == "door_button")
            {
                string r = Sim.PressButton(p, m);
                if (r != null) UI.Toast(r); else Sound.Click();
                return;
            }
            if (m.Cls == "suit_storage") { UI.Toast(Sim.UseSuitStorage(p, m)); return; }   // BM: open, take or put back, shut
            if (m.Broken)
            {
                StationTask t = Sim.Tasks.Find(x => !x.Done && x.Machine == m);
                if (t != null) { WorkOnTaskAt(t.Cell); return; }
                UI.Toast(m.Name + " неисправен.");
                return;
            }
            if (m.Cls != "vending" && m.Cls != "apc") Sim.Sfx("terminal", m.Center);
            UI.OpenMachine(m);
        }

        /// <summary>Tool needed for a task, or null if hands are enough.</summary>
        public static string ToolFor(TaskKind k)
        {
            switch (k)
            {
                case TaskKind.Repair: return "screwdriver";
                case TaskKind.FixPower: return "multitool";
                case TaskKind.SealBreach: return "welder";
                case TaskKind.MaintainEngine: return "wrench";
                case TaskKind.AlignSolars: return "multitool";
                case TaskKind.FixAtmos: return "wrench";
                default: return null;
            }
        }

        public static string ToolName(string tool)
        {
            switch (tool)
            {
                case "screwdriver": return "отвёртка";
                case "multitool": return "мультитул";
                case "welder": return "сварочный аппарат";
                case "wrench": return "гаечный ключ";
                default: return tool;
            }
        }

        public void WorkOnTaskAt(Int2 cell)
        {
            CrewMember p = Sim.Player;
            StationTask t = Sim.Tasks.Find(x => !x.Done && (x.Cell == cell || (x.Machine != null && x.Machine.Cell == cell)));
            int bi = Sim.Map.Index(cell.x, cell.y);
            if (t == null && Sim.Breaches.Contains(bi))
                t = Sim.CreateTask(TaskKind.SealBreach, "engineering", cell, null, "пробоина", 3);
            if (t == null) return;
            if (t.Kind == TaskKind.Medical) { UI.Toast("Используйте аптечку на пострадавшем (меню взаимодействия: Ctrl+Shift+ЛКМ)."); return; }
            string tool = ToolFor(t.Kind);
            // by hand, as in BM: the tool must be in the active hand (a welder lit), not just somewhere on the belt
            if (tool != null && (p.HeldItem == null || p.HeldItem.Def.tool != tool)) { UI.Toast("Возьмите в руку: " + ToolName(tool) + "."); return; }
            if (tool == "welder" && !p.HeldItem.On) { UI.Toast("Сначала зажгите сварку (Z)."); return; }
            if (t.Kind == TaskKind.Extinguish && p.FindItem(d => d.type.Contains("extinguisher")) == null) { UI.Toast("Нужен огнетушитель."); return; }
            float skill = p.Job != null ? p.Job.Skill("engineering") : 10f;
            StartAction(StationSim.TaskName(t.Kind), Mathf.Lerp(7f, 3f, skill / 100f), () => { Sim.CompleteTask(p, t); Sound.Build(); });
        }

        /// <summary>A timed action (BM do_after). While one runs, another on the same tile starts alongside it (two hands,
        /// one spot: unscrew a panel while the cable is cut), anything else waits in the queue and starts when the hands
        /// are free. Moving or being stunned drops them all.</summary>
        /// <summary>Inflatables (StationSim.Inflatables): a folded one in hand inflates on a free tile beside you (a second);
        /// a click on a door opens it, Ctrl+click lets the air out, a sharp edge punctures it.</summary>
        bool ClickInflatable(Int2 cell, bool left)
        {
            if (!left) return false;
            CrewMember p = Sim.Player;
            Inflatable f = Sim.InflatableAt(cell);
            ItemEntity held = p.HeldItem;
            if (f == null)
            {
                if (held == null || !StationSim.IsInflatable(held.Def)) return false;
                if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.6f) return false;
                ItemEntity it = held;
                StartAction("Надуваете " + (it.Def.type == StationSim.InflatableDoor ? "дверь" : "стену"), 1f, () => { string why = Sim.Inflate(Sim.Player, it, cell); if (why != null) UI.Toast(why); });
                return true;
            }
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.6f) return false;
            if ((Keybinds.CurrentMods() & Keybinds.Ctrl) != 0) { StartAction("Спускаете воздух", 2.5f, () => Sim.Deflate(f, false)); return true; }
            if (held != null && held.Def.sharp) { Sim.DamageInflatable(f, 20f); UI.Toast("Вы протыкаете мембрану."); return true; }
            if (f.Door) { Sim.ToggleInflatableDoor(f); return true; }
            return false;
        }

        public PlayerAction StartAction(string label, float seconds, Action done)
        {
            Vector2 mw = MouseWorld();
            PlayerAction a = new PlayerAction { Label = label, Duration = seconds, Start = Sim.Player.Position, Done = done, Cell = new Int2(Mathf.FloorToInt(mw.x), Mathf.FloorToInt(mw.y)), Held = Sim.Player.HeldItem, HeldSet = true };
            if (CurrentAction == null) { CurrentAction = a; return a; }
            // different jobs run side by side (two hands, two things within reach); the same job twice waits its turn
            if (ParallelActions.Count < MaxParallel && label != CurrentAction.Label && !ParallelActions.Exists(x => x.Label == label)) { ParallelActions.Add(a); return a; }
            if (QueuedActions.Count >= MaxQueued) { UI.Toast("Очередь действий полна."); return a; }
            QueuedActions.Add(a);
            UI.Toast("В очереди: " + label + " (" + QueuedActions.Count + ").");
            return a;
        }

        /// <summary>Drops the running, side-by-side and queued actions.</summary>
        public void CancelActions(string why)
        {
            if (CurrentAction == null && ParallelActions.Count == 0 && QueuedActions.Count == 0) return;
            if (why != null) UI.Toast(why);
            CurrentAction = null;
            ParallelActions.Clear();
            QueuedActions.Clear();
        }

        void TickAction(float dt)
        {
            if (CurrentAction == null) return;
            if ((Sim.Player.Position - CurrentAction.Start).magnitude > 0.4f || (!Sim.Player.CanAct && !(CurrentAction.WhileDown && !Sim.Player.Dead))) { CancelActions("Действие прервано."); return; }
            if (CurrentAction.HeldSet && CurrentAction.Held != null && Sim.Player.HeldItem != CurrentAction.Held) { CancelActions("Действие прервано: в руке уже не " + CurrentAction.Held.Def.name + "."); return; }
            for (int i = ParallelActions.Count - 1; i >= 0; i--)
            {
                PlayerAction pa = ParallelActions[i];
                pa.Elapsed += dt;
                if (pa.Elapsed < pa.Duration) continue;
                ParallelActions.RemoveAt(i);
                if (pa.Done != null) pa.Done();
            }
            CurrentAction.Elapsed += dt;
            if (CurrentAction.Elapsed < CurrentAction.Duration) return;
            PlayerAction a = CurrentAction;
            CurrentAction = null;
            if (a.Done != null) a.Done();
            // the next one: a side-by-side action still running leads, else the first in the queue starts from here
            if (CurrentAction != null) return;   // the finished action started a new one itself
            if (ParallelActions.Count > 0) { CurrentAction = ParallelActions[0]; ParallelActions.RemoveAt(0); return; }
            if (QueuedActions.Count > 0)
            {
                CurrentAction = QueuedActions[0];
                QueuedActions.RemoveAt(0);
                CurrentAction.Start = Sim.Player.Position;
                CurrentAction.Elapsed = 0f;
                CurrentAction.Held = Sim.Player.HeldItem;
            }
        }

        /// <summary>Z: use the item in the active hand (eat, wear, heal yourself, insert sheets, leave a mech).</summary>
        /// <summary>The held item used on yourself (BM attack(user, user)): pills, injectors, food, drinks and medicine go into
        /// you; with the harm intent a weapon hits you; anything else does nothing — clothes go on only by the slot or E.</summary>
        public void UseOnSelf()
        {
            CrewMember p = Sim.Player;
            ItemEntity h = p.HeldItem;
            if (h == null) return;
            if (StationSim.LewdHandsBound(p)) { UI.Toast("Руки связаны. /lewd untie или стоп-слово в ERP-панели."); return; }
            if (h.Def.type == AdultCatalog.Rope || h.Def.type == AdultCatalog.Paddle) { UI.OpenErpPanel(null); return; }
            if (h.Def.kind == "adult_device") { UI.Toast(Sim.UseLewdItem(p, h)); return; }   // a toy clicked on yourself
            if (AdultCatalog.IsRestraint(h.Def.type) && StationSim.LewdEnabled(p)) { UI.Toast(Sim.LewdSelf(p, "wear", 0)); return; }
            if (h.Chem != null && (StationSim.IsPill(h) || StationSim.IsInjector(h))) { string md = Sim.Medicate(p, p, h); if (md != null) UI.Toast(md); return; }
            if (h.Def.kind == "food" || h.Fried > 0 || h.Def.kind == "drink" || (h.Def.volume > 0f && h.Def.type.Contains("/glass/"))) { UI.Toast(Sim.Consume(p, h)); return; }
            if (h.Def.kind == "medical") { StartAction("Обрабатываете свои раны", 2f, () => { if (p.HeldItem == null) return; Sim.UseMedical(p, p, p.HeldItem); UI.Toast("Вы обработали раны."); }); return; }
            if (p.Intent == StationSim.IntentHarm && h.Def.force > 0f) { Sim.Attack(p, p, h); return; }
            UI.Toast("Вы не знаете, что сделать с " + h.Def.name + " на себе. (Z — использовать в руке, E — надеть)");
        }

        public void UseHeld()
        {
            CrewMember p = Sim.Player;
            if (p.BodySprite == "mech_ripley") { Sim.ExitMech(p); UI.Toast("Вы вышли из меха."); return; }
            ItemEntity h = p.HeldItem;
            if (h == null)
            {
                if (p.Embedded.Count > 0) { ItemEntity stuck = p.Embedded[0]; StartAction("Выдёргиваете " + StationSim.ItemName(stuck), StationSim.PullOutSeconds(stuck), () => { string r = Sim.PullOutEmbedded(p); if (r != null) UI.Toast(r); }); }
                return;
            }
            if (StationSim.LewdHandsBound(p)) { UI.Toast("Руки связаны. /lewd untie или стоп-слово в ERP-панели."); return; }
            if (h.Def.type == AdultCatalog.Rope || h.Def.type == AdultCatalog.Paddle) { UI.OpenErpPanel(null); return; }
            if (h.Def.type == AdultCatalog.Vibrator || h.Def.type == AdultCatalog.Wand) { UI.Toast(Sim.ToggleLewdToy(p, h)); return; }   // Z: on / off
            if (h.Def.type == AdultCatalog.Barrier) { UI.Toast(Sim.UseLewdItem(p, h)); return; }
            if (h.Def.kind == "adult_device") { UI.Toast(h.Def.name + ": ЛКМ по себе — использовать, ЛКМ по партнёру — предложить."); return; }
            // Ammo: a magazine or rounds with a gun in the other hand load it; Z on a gun drops its magazine.
            ItemEntity other = p.OtherHand;
            { string ir = Sim.ImplantHandsUse(p, h, other); if (ir != null) { UI.Toast(ir); return; } }   // implant case ↔ implanter, syringe → chem implant
            // RCD, RPD, plumbing constructor: Z opens their window; with sheets or a cartridge in the other hand it loads them
            if ((StationSim.IsRcd(h.Def) || StationSim.IsRpd(h.Def) || StationSim.IsPlumbRcd(h.Def)) && !(other != null && !StationSim.IsRpd(h.Def) && (other.Def.type.StartsWith("/obj/item/rcd_ammo") || other.Def.type.StartsWith("/obj/item/stack/sheet/"))))
            { UI.OpenRapid(h); return; }
            if (StationSim.IsRld(h.Def)) { string rl = other != null ? Sim.RldLoad(p, h, other) : null; UI.Toast(rl ?? Sim.RldCycle(p, h)); return; }   // RLD: a mode a press, sheets in the other hand load it
            if (StationSim.IsLabeler(h.Def)) { if (other != null && StationSim.IsLabelerRefill(other.Def)) UI.Toast(Sim.RefillLabeler(p, h, other)); else UI.OpenLabeler(h); return; }
            if (StationSim.IsBroom(h.Def)) { UI.Toast(Sim.WieldBroom(p, h)); return; }
            if (other != null && StationSim.IsCoin(other.Def)) { string cr = Sim.CoinTool(p, other, h); if (cr != null) { UI.Toast(cr); return; } }
            if (other != null && StationSim.IsCoin(h.Def)) { string cr = Sim.CoinTool(p, h, other); if (cr != null) { UI.Toast(cr); return; } }
            if (StationSim.IsCoin(h.Def)) { string cr = Sim.FlipCoin(p, h); if (cr != null) UI.Toast(cr); return; }
            if (other != null && StationSim.IsGibtoniteOre(other.Def)) { string gr = Sim.StrikeGibtonite(p, other, h); if (gr != null) { UI.Toast(gr); return; } }
            if (other != null && StationSim.IsGibtoniteOre(h.Def)) { string gr = Sim.StrikeGibtonite(p, h, other); if (gr != null) { UI.Toast(gr); return; } }
            if (StationSim.IsPaperCutter(h.Def)) { string pc = Sim.UsePaperCutter(p, h, other); if (pc != null) { UI.Toast(pc); return; } }
            if (other != null && StationSim.IsPaperCutter(other.Def) && (StationSim.IsPaper(h.Def) || StationSim.IsCutterBlade(h.Def))) { string pc = Sim.UsePaperCutter(p, other, h); if (pc != null) { UI.Toast(pc); return; } }
            if (StationSim.CarbonAttached(h) && other == null) { UI.Toast(Sim.TearCarbonCopy(p, h)); return; }   // carbon: the copy torn off with the free hand
            if (StationSim.IsForensicScanner(h.Def)) { UI.Toast(Sim.PrintForensicReport(p, h)); return; }
            if (StationSim.IsEvidenceBag(h.Def)) { UI.Toast(other != null && h.Contents.Count == 0 ? Sim.BagEvidence(p, h, other) : Sim.UnbagEvidence(p, h)); return; }
            if (StationSim.IsDestTagger(h.Def)) { UI.Toast(other != null && StationSim.IsParcel(other.Def) ? Sim.TagParcel(h, other) : Sim.CycleDestTag(h)); return; }
            if (StationSim.IsParcel(h.Def)) { UI.Toast(Sim.Unwrap(p, h)); return; }
            if (StationSim.IsPackageWrap(h.Def) && other != null) { UI.Toast(Sim.WrapItem(p, h, other) ?? ""); return; }
            if (StationSim.IsCamera(h.Def) && other != null && other.Def.type.StartsWith("/obj/item/camera_film")) { UI.Toast(Sim.LoadCameraFilm(p, h, other)); return; }
            if (StationSim.IsPriceTagger(h.Def)) { int[] steps = { 1, 5, 10, 25, 50, 100, 250, 500, 1000 }; int cur = Sim.TaggerPrice(h), next = steps[0]; foreach (int s in steps) if (s > cur) { next = s; break; } UI.Toast(Sim.SetTaggerPrice(h, next)); return; }
            if (other != null && StationSim.IsBuildableCasing(h.Def)) { string cr = Sim.CasingUse(p, h, other); if (cr != null) { UI.Toast(cr); return; } }
            if (other != null && StationSim.IsBuildableCasing(other.Def)) { string cr = Sim.CasingUse(p, other, h); if (cr != null) { UI.Toast(cr); return; } }
            if (StationSim.IsTransferValve(h.Def) && other != null) { string ar = Sim.AttachToValve(p, h, other); if (ar != null) { UI.Toast(ar); return; } }
            if (other != null && StationSim.IsTransferValve(other.Def)) { string ar = Sim.AttachToValve(p, other, h); if (ar != null) { UI.Toast(ar); return; } }
            if (StationSim.IsTransferValve(h.Def)) { ItemEntity dev = Sim.ValveDevice(h); UI.Toast(dev != null ? (Sim.ActivateAssembly(p, dev) ?? "") : Sim.ToggleTransferValve(h)); return; }
            if (other != null && (StationSim.IsStickyTape(h.Def) || StationSim.IsStickyTape(other.Def)) && !(StationSim.IsStickyTape(h.Def) && StationSim.IsStickyTape(other.Def)))
            { ItemEntity tape = StationSim.IsStickyTape(h.Def) ? h : other, item = tape == h ? other : h; StartAction("Обматываете лентой", StationSim.TapeSeconds(tape), () => { string r = Sim.WrapWithTape(p, tape, item); if (r != null) UI.Toast(r); }); return; }
            if (StationSim.IsRecorder(h.Def) && other != null && StationSim.IsTape(other.Def)) { UI.Toast(Sim.RecorderInsert(p, h, other)); return; }
            if (StationSim.IsRecorder(h.Def)) { UI.OpenRecorder(h); return; }
            if (StationSim.IsBedsheet(h.Def) && other != null) { string tr = Sim.TearBedsheet(p, h, other); if (tr != null) { UI.Toast(tr); return; } }
            if (other != null && StationSim.IsBedsheet(other.Def)) { string tr = Sim.TearBedsheet(p, other, h); if (tr != null) { UI.Toast(tr); return; } }
            if (StationSim.IsBedsheet(h.Def)) { UI.Toast(Sim.CoverWithBedsheet(p, h)); return; }
            if (StationSim.IsImplanter(h.Def) && Sim.ImplantIn(h).Length > 0) { UI.Toast(Sim.Implant(p, p, h)); return; }   // into yourself, at once
            if (h.Def.kind == "ammo" && other != null)
            {
                string lr = Sim.LoadAmmo(p, other, h);
                if (lr != null) { UI.Toast(lr); return; }
            }
            if (StationSim.IsBallistic(h)) { UI.Toast(Sim.EjectMag(p, h)); return; }
            if (StationSim.IsGrenade(h.Def)) { UI.Toast(Sim.PrimeGrenade(p, h)); return; }   // BM attack_self: arm it, then throw (G)
            if (h.Def.type == "/obj/item/assembly/signaler") { UI.OpenSignaler(h); return; }
            if (StationSim.IsSpraycan(h.Def)) { UI.OpenSpray(h); return; }
            if (StationSim.IsPda(h.Def)) { UI.OpenPda(h); return; }
            if (h.Def.type == StationSim.AmeControlPack) { StartAction("Распаковываете блок управления", 5f, () => { if (p.HeldItem == h) UI.Toast(Sim.DeployAmeControl(p, h)); }); return; }
            if (h.Def.type == StationSim.AmeShieldPack) { if (!p.HasTool("multitool")) { UI.Toast("Нужен мультитул, чтобы активировать упаковку."); return; } StartAction("Активируете секцию реактора", 2f, () => { if (p.HeldItem == h) UI.Toast(Sim.DeployAmeShield(p, h)); }); return; }
            if (h.Def.type == StationSim.MailmatDeployer) { StartAction("Развёртываете почтомат", 7f, () => { if (p.HeldItem == h) UI.Toast(Sim.DeployMailmat(p, h)); }); return; }
            if (StationSim.IsSorterLister(h.Def)) { UI.Toast(Sim.UseLister(p, h)); return; }
            if (StationSim.IsHypoMk2(h.Def)) { UI.Toast(Sim.UseHypoMk2(p, h)); return; }   // BM hypospray Mk.II: load / unload a vial
            if (StationSim.IsQuickCade(h.Def))   // WhiteMoon C.U.C.K.S. quick-deploy barricade
            {
                string qc = Sim.QuickCadeCheck(p);
                if (qc != null) { UI.Toast(qc); return; }
                StartAction("Разворачиваете баррикаду", 3f, () => UI.Toast(Sim.DeployQuickCade(p, h) ?? "Баррикада развёрнута."));
                return;
            }
            if (h.Def.type == StationSim.CargoTeleporter) { UI.Toast(Sim.PlaceCargoMark(p, h)); return; }   // WhiteMoon cargo teleporter   // WhiteMoon conveyor sorter
            if (h.Def.type == StationSim.MinePlate)   // SierraBay12 chemical mine: plant it with a ready grenade in the other hand
            {
                ItemEntity charge;
                string mc = Sim.MineCheck(p, h, out charge);
                if (mc != null) { UI.Toast(mc); return; }
                StartAction("Устанавливаете мину", 4f, () => UI.Toast(Sim.PlantMine(p, h, charge)));
                return;
            }
            if (h.Def.type == "/obj/item/glassblowing/molten_glass")   // WhiteMoon glassblowing: blow it into a shape
            {
                List<KeyValuePair<string, Action>> go = new List<KeyValuePair<string, Action>>();
                foreach (string[] gs in StationSim.GlassShapes) { string shape = gs[0]; go.Add(new KeyValuePair<string, Action>(gs[1], () => StartAction("Выдуваете стекло", 3f, () => UI.Toast(Sim.BlowGlass(p, h, shape))))); }
                UI.OpenChoices(p.Cell, "Выдуть", go);
                return;
            }
            if (h.Def.type == "/obj/item/stack/sheet/mineral/stone")   // WhiteMoon stone: a forge, an anvil, a basin (StationSim.Forging)
            {
                List<KeyValuePair<string, Action>> so = new List<KeyValuePair<string, Action>>();
                so.Add(new KeyValuePair<string, Action>("Горн (10 блоков)", () => UI.Toast(Sim.BuildSmithy(p, h, "forge"))));
                so.Add(new KeyValuePair<string, Action>("Наковальня (5)", () => UI.Toast(Sim.BuildSmithy(p, h, "anvil"))));
                so.Add(new KeyValuePair<string, Action>("Чан с водой (5)", () => UI.Toast(Sim.BuildSmithy(p, h, "basin"))));
                so.Add(new KeyValuePair<string, Action>("Печь для сауны (10)", () => UI.Toast(Sim.BuildSmithy(p, h, "sauna"))));
                so.Add(new KeyValuePair<string, Action>("Гончарный круг (5)", () => UI.Toast(Sim.BuildSmithy(p, h, "wheel"))));
                UI.OpenChoices(p.Cell, "Построить из камня", so);
                return;
            }
            if (StationSim.IsMetalSheet(h.Def) || StationSim.IsWoodPlank(h.Def) || StationSim.HasStackRecipes(h.Def)) { UI.OpenCraft(h); return; }
            if (StationSim.IsPaper(h.Def) || StationSim.IsBook(h.Def)) { UI.OpenPaper(h); return; }
            if (StationSim.IsPaperBin(h.Def)) { UI.Toast(Sim.TakePaper(p, h)); return; }
            bool openStorage;
            string used = Sim.UseInHand(p, h, out openStorage);
            if (openStorage) { UI.OpenStorage(h); return; }
            if (used != null) { UI.Toast(used); return; }
            if (h.Chem != null && (StationSim.IsPill(h) || StationSim.IsInjector(h))) { string md = Sim.Medicate(p, p, h); if (md != null) UI.Toast(md); return; }
            if (h.Def.volume > 0f && h.Def.type.Contains("/glass/")) { UI.Toast(Sim.Consume(p, h)); return; }
            switch (h.Def.kind)
            {
                case "food": case "drink":
                    UI.Toast(Sim.Consume(p, h));
                    return;
                case "medical":
                    Sim.UseMedical(p, p, h);
                    UI.Toast("Вы обработали раны.");
                    return;
                case "clothing":
                    if (Sim.Equip(p, h)) UI.Toast("Надето: " + h.Def.name);
                    return;
            }
            if (!string.IsNullOrEmpty(h.Def.slot) && Sim.Equip(p, h)) { UI.Toast("Надето: " + h.Def.name); return; }
            UI.Toast(h.Def.name + ": " + (string.IsNullOrEmpty(h.Def.desc) ? "ничего не происходит." : h.Def.desc));
        }
    }
}
