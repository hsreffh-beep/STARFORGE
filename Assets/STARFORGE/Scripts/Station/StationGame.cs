using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum GamePhase { MainMenu, Settings, Creator, Jobs, Loading, Playing }

    /// <summary>A timed player action (repairing, building...). Cancelled when the player walks away.</summary>
    public class PlayerAction
    {
        public string Label;
        public float Duration;
        public float Elapsed;
        public Vector2 Start;
        public Action Done;
    }

    /// <summary>
    /// Entry point of the Station scene: main menu (with the live station behind it) → character → job → shift.
    /// Owns the simulation, its views and player input; the interface lives in StationUI.
    /// </summary>
    public class StationGame : MonoBehaviour
    {
        public const string StationId = "BoxStation";

        public GamePhase Phase = GamePhase.MainMenu;
        public CharacterProfile Profile = new CharacterProfile();
        [NonSerialized] public JobDef SelectedJob;   // Unity would otherwise fill it with an empty job
        public int BotCount = 30;
        public float TimeScale = 1f;
        public bool CombatMode;
        public PlayerAction CurrentAction;
        public StationSim Sim { get; private set; }
        public CrewCatalog Catalog { get; private set; }
        public FollowCamera CameraRig { get; private set; }
        public StationRenderer Renderer { get; private set; }
        public SoundFx Sound { get; private set; }
        public GameSettings Settings { get; private set; }
        public StationUI UI { get; private set; }
        public string LoadError;
        public float FadeTimer;
        public string FadeText;

        StationFile file;
        StationAtlas atlas;
        readonly Dictionary<CrewMember, PawnView> pawns = new Dictionary<CrewMember, PawnView>();
        float deniedCooldown;
        readonly System.Random menuRng = new System.Random();
        float menuPan;

        void Awake()
        {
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
            CameraRig = new FollowCamera(cam);
            CameraRig.PixelScale = Screen.height >= 1300 ? 3 : 2;
        }

        void Start()
        {
            StationDemo.AttachIfRequested(this);
            BuildMenuBackground();
        }

        public CharacterProfile NewRandomProfile()
        {
            CharacterProfile p = CharacterProfile.Random(menuRng, Catalog);
            p.jobId = "assistant";
            return p;
        }

        public void RandomizeProfile()
        {
            string job = Profile.jobId, name = Profile.name;
            Profile = NewRandomProfile();
            Profile.jobId = job;
        }

        public void SaveBotCount()
        {
            PlayerPrefs.SetInt("sf.bots", BotCount);
            PlayerPrefs.Save();
        }

        void EnsureStation()
        {
            if (file != null) return;
            file = StationFile.Load(StationId);
            atlas = new StationAtlas(file, StationId);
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
                CameraRig.FreeFocus = new Vector2(file.width * 0.45f, file.height * 0.55f);
                CameraRig.SnapTo(CameraRig.FreeFocus);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        void SpawnPawns()
        {
            foreach (PawnView v in pawns.Values) if (v != null) Destroy(v.gameObject);
            pawns.Clear();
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
        public void StartShift()
        {
            LoadError = null;
            try
            {
                EnsureStation();
                Sim = new StationSim(file, Catalog, Environment.TickCount);
                JobDef job = SelectedJob ?? Catalog.Job(Profile.jobId) ?? Catalog.Job("assistant");
                Profile.jobId = job != null ? job.id : "assistant";
                Sim.AddMember(Profile.Clone(), job, true);
                Sim.GenerateCrew(BotCount);
                Sim.FadeRequested += t => { FadeTimer = 3.5f; FadeText = t; };
                Renderer.Build(Sim, atlas);
                SpawnPawns();
                CameraRig.Target = Sim.Player;
                CameraRig.SnapTo(Sim.Player.Position);
                Sim.Announce(Sim.Player.Name + ", " + Sim.Player.JobName.ToLower() + ", прибыл(а) на станцию " + Sim.StationName + ".");
                Sim.Announce("Код угрозы: ЗЕЛЁНЫЙ. Экипаж: " + Sim.Crew.Count + ". Рация: ; общий  :e инж.  :s СБ  :m мед.  :n наука  :u карго  :v сервис  :c командование.");
                Phase = GamePhase.Playing;
                CharacterSlots.SaveCurrent(Profile);
            }
            catch (Exception e)
            {
                LoadError = e.Message;
                Debug.LogException(e);
                Phase = GamePhase.Jobs;
            }
        }

        public void QuitToMenu()
        {
            CurrentAction = null;
            Phase = GamePhase.MainMenu;
            BuildMenuBackground();
        }

        void Update()
        {
            if (FadeTimer > 0f) FadeTimer -= Time.unscaledDeltaTime;
            if (Sim == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            if (Phase != GamePhase.Playing)
            {
                Sim.Tick(dt);
                menuPan += dt * 0.6f;
                if (Sim.Player == null) CameraRig.FreeFocus = new Vector2(file.width * 0.45f + Mathf.Sin(menuPan * 0.05f) * 30f, file.height * 0.55f + Mathf.Sin(menuPan * 0.035f) * 18f);
                Renderer.Refresh(CameraRig.Cam);
                foreach (CrewMember c in Sim.Crew) if (!pawns.ContainsKey(c)) AddPawn(c);
                return;
            }
            bool blocked = UI.Typing || UI.ModalOpen;
            if (deniedCooldown > 0f) deniedCooldown -= dt;

            if (!blocked)
            {
                Vector2 input = Vector2.zero;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) input.x -= 1f;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) input.x += 1f;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) input.y += 1f;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) input.y -= 1f;
                Sim.MovePlayer(input, dt, Denied);
                if (!UI.PointerOverUI)
                {
                    float wheel = Input.GetAxis("Mouse ScrollWheel");
                    if (wheel > 0.01f) CameraRig.Zoom(1);
                    if (wheel < -0.01f) CameraRig.Zoom(-1);
                }
                HandleKeys();
                if (!UI.PointerOverUI) HandleMouse();
            }
            else if (Sim.Player != null) Sim.Player.Velocity = Vector2.zero;

            TickAction(dt);
            if (!UI.PauseOpen)
            {
                float t = dt * TimeScale;
                while (t > 0f) { float step = Mathf.Min(t, 0.1f); Sim.Tick(step); t -= step; }
            }
            foreach (CrewMember c in Sim.Crew) if (!pawns.ContainsKey(c)) AddPawn(c);
            Renderer.Refresh(CameraRig.Cam);
        }

        void LateUpdate()
        {
            if (CameraRig == null) return;
            // During a shift the camera always follows the player (also behind settings or loading screens).
            CameraRig.Target = Sim != null ? Sim.Player : null;
            CameraRig.Step(Time.unscaledDeltaTime);
        }

        void Denied(string message)
        {
            if (deniedCooldown > 0f) return;
            deniedCooldown = 1.5f;
            UI.Toast(message);
            Sound.Error();
        }

        // ------------------------------------------------------------ input

        void HandleKeys()
        {
            CrewMember p = Sim.Player;
            if (Input.GetKeyDown(KeyCode.Q) && p.HeldItem != null) { Sim.Drop(p, p.HeldItem); Sound.Click(); }
            if (Input.GetKeyDown(KeyCode.X)) p.ActiveHand = 1 - p.ActiveHand;
            if (Input.GetKeyDown(KeyCode.Z)) UseHeld();
            if (Input.GetKeyDown(KeyCode.C)) { CombatMode = !CombatMode; UI.Toast(CombatMode ? "Боевой режим" : "Мирный режим"); }
            if (Input.GetKeyDown(KeyCode.E)) InteractNearest();
            if (Input.GetKeyDown(KeyCode.R) && p.Cuffed) Sim.PlayerResist();
        }

        void HandleMouse()
        {
            CrewMember p = Sim.Player;
            Vector2 w = MouseWorld();
            Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
            CrewMember who = CrewUnderMouse();
            bool left = Input.GetMouseButtonDown(0), right = Input.GetMouseButtonDown(1);
            if (!left && !right) return;
            if (who != null && who != p)
            {
                if (left && CombatMode) { AttackAt(who); return; }
                UI.OpenWheel(who);
                return;
            }
            if (right)
            {
                ItemEntity it = Sim.NearestFloorItem(w, 0.6f, null);
                Machine m = Sim.MachineAt(cell);
                if (it != null) UI.Toast(it.Def.name + (string.IsNullOrEmpty(it.Def.desc) ? "" : " — " + it.Def.desc));
                else if (m != null) UI.Toast(m.Name + (m.Broken ? " (неисправен)" : "") + (Sim.AreaPowered(m.Area) ? "" : " (нет питания)"));
                return;
            }
            ItemEntity item = Sim.NearestFloorItem(w, 0.6f, null);
            if (item != null && (item.Pos - p.Position).magnitude <= 1.6f)
            {
                if (item.Def.kind == "mech" && p.BodySprite == null) { Sim.EnterMech(p, item); UI.Toast("Вы в мехе. Z — выйти."); return; }
                if (Sim.PickUp(p, item)) Sound.Click(); else UI.Toast("Руки заняты.");
                return;
            }
            Machine mach = Sim.MachineAt(cell);
            if (mach != null && (mach.Center - p.Position).magnitude <= 1.9f) { UseMachine(mach); return; }
            int bi = Sim.Map.Index(cell.x, cell.y);
            if (Sim.Breaches.Contains(bi) && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude < 2f) { WorkOnTaskAt(cell); return; }
            StationTask task = Sim.Tasks.Find(t => !t.Done && t.Cell == cell);
            if (task != null && (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude < 2.2f) { WorkOnTaskAt(cell); return; }
            if (p.HeldItem != null && p.HeldItem.Def.kind == "gun" && CombatMode) UI.Toast("Наведите на цель.");
        }

        void AttackAt(CrewMember who)
        {
            CrewMember p = Sim.Player;
            ItemEntity weapon = p.HeldItem;
            bool ranged = weapon != null && weapon.Def.kind == "gun";
            float dist = (who.Position - p.Position).magnitude;
            if (ranged ? (dist > 8f || !Sim.CanSee(p.Position, who.Position, 8f)) : dist > 1.6f) { UI.Toast("Слишком далеко."); return; }
            Sim.Attack(p, who, weapon);
            Sound.Demolish();
        }

        public Vector2 MouseWorld()
        {
            Vector3 w = CameraRig.Cam.ScreenToWorldPoint(Input.mousePosition);
            return new Vector2(w.x, w.y);
        }

        public CrewMember CrewUnderMouse()
        {
            if (Sim == null) return null;
            Vector2 w = MouseWorld();
            CrewMember best = null;
            float bd = 0.6f;
            foreach (CrewMember c in Sim.Crew)
            {
                float d = (w - (c.Position + new Vector2(0f, 0.15f))).magnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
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
            if (it != null) { if (it.Def.kind == "mech") Sim.EnterMech(p, it); else Sim.PickUp(p, it); return; }
            int bi = Sim.NearestBreach(p.Position, 2f);
            if (bi >= 0) WorkOnTaskAt(Sim.Map.FromIndex(bi));
        }

        public void UseMachine(Machine m)
        {
            if (m.Broken)
            {
                StationTask t = Sim.Tasks.Find(x => !x.Done && x.Machine == m);
                if (t != null) { WorkOnTaskAt(t.Cell); return; }
                UI.Toast(m.Name + " неисправен.");
                return;
            }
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
            if (t.Kind == TaskKind.Medical) { UI.Toast("Используйте аптечку на пострадавшем (колесо взаимодействия)."); return; }
            string tool = ToolFor(t.Kind);
            if (tool != null && !p.HasTool(tool)) { UI.Toast("Нужен инструмент: " + ToolName(tool) + "."); return; }
            if (t.Kind == TaskKind.Extinguish && p.FindItem(d => d.type.Contains("extinguisher")) == null) { UI.Toast("Нужен огнетушитель."); return; }
            float skill = p.Job != null ? p.Job.Skill("engineering") : 10f;
            StartAction(StationSim.TaskName(t.Kind), Mathf.Lerp(7f, 3f, skill / 100f), () => { Sim.CompleteTask(p, t); Sound.Build(); });
        }

        public void StartAction(string label, float seconds, Action done)
        {
            CurrentAction = new PlayerAction { Label = label, Duration = seconds, Start = Sim.Player.Position, Done = done };
        }

        void TickAction(float dt)
        {
            if (CurrentAction == null) return;
            if ((Sim.Player.Position - CurrentAction.Start).magnitude > 0.4f || !Sim.Player.CanAct) { UI.Toast("Действие прервано."); CurrentAction = null; return; }
            CurrentAction.Elapsed += dt;
            if (CurrentAction.Elapsed < CurrentAction.Duration) return;
            PlayerAction a = CurrentAction;
            CurrentAction = null;
            if (a.Done != null) a.Done();
        }

        /// <summary>Z: use the item in the active hand (eat, wear, heal yourself, insert sheets, leave a mech).</summary>
        public void UseHeld()
        {
            CrewMember p = Sim.Player;
            if (p.BodySprite == "mech_ripley") { Sim.ExitMech(p); UI.Toast("Вы вышли из меха."); return; }
            ItemEntity h = p.HeldItem;
            if (h == null) return;
            switch (h.Def.kind)
            {
                case "food":
                    p.Hunger = Mathf.Max(0f, p.Hunger - 40f);
                    p.MoodBonus += 5f;
                    Sim.Destroy(h);
                    UI.Toast("Вы поели.");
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
