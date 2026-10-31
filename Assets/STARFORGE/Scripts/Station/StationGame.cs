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
    public partial class StationGame : MonoBehaviour
    {
        public const string StationId = "BoxStation";

        public GamePhase Phase = GamePhase.MainMenu;
        [NonSerialized] public CrewMember DragPerson;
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
                Sim.PlayerCritEmote = Settings.CritEmote;
                Sim.PlayerDeathEmote = Settings.DeathEmote;
                Sim.EventRate = Settings.EventRate;
                Sim.AiLevel = Settings.AiLevel;
                Sim.ShiftMinutes = Settings.ShiftMinutes;
                Sim.Threats = Settings.Threats;
                Sound.InMenu = false;
                Sim.Radio.Received += m => { if (m.Channel != null && Sim != null && Sim.Player != null && m.Speaker != Sim.Player.Name) Sound.RadioBeep(); };
                Sim.SoundAt += (id, pos) => { if (Sim != null && Sim.Player != null) Sound.PlayAt(id, pos, Sim.Player.Position); };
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
            Sound.InMenu = true;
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
                if (Keybinds.Held("left") || Input.GetKey(KeyCode.LeftArrow)) input.x -= 1f;
                if (Keybinds.Held("right") || Input.GetKey(KeyCode.RightArrow)) input.x += 1f;
                if (Keybinds.Held("up") || Input.GetKey(KeyCode.UpArrow)) input.y += 1f;
                if (Keybinds.Held("down") || Input.GetKey(KeyCode.DownArrow)) input.y -= 1f;
                Sim.MovePlayer(input, dt, Denied);
                HandleModifierKeys();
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
            if (UI != null && UI.CameraView != null) { CameraRig.Target = null; CameraRig.FreeFocus = UI.CameraView.Center; }   // looking through a camera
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

        public bool ThrowMode;
        float attackCooldown;

        void HandleKeys()
        {
            CrewMember p = Sim.Player;
            if (attackCooldown > 0f) attackCooldown -= Time.deltaTime;
            if (Sim.PlayerDemand == null)
                for (int k = 0; k < 4; k++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + k)) SetIntent(k);
            if (Keybinds.Down("resist")) Resist();
            if (!StationSim.HandsFree(p))
            {
                // Cuffed, stunned or in crit: only resisting, talking and the radio are left.
                if (Keybinds.Down("drop") || Keybinds.Down("use") || Keybinds.Down("interact") || Keybinds.Down("throw"))
                    UI.Toast(p.Cuffed ? "Руки скованы." : "Вы не в состоянии.");
                return;
            }
            if (Keybinds.Down("drop")) DropOrRelease();
            if (Keybinds.Down("swap")) p.ActiveHand = 1 - p.ActiveHand;
            if (Keybinds.Down("use")) UseHeld();
            if (Keybinds.Down("interact")) InteractNearest();
            if (Keybinds.Down("throw")) ToggleThrow();
            if (Keybinds.Down("rest")) ToggleRest();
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
            if (p.GrabbedBy == null && !p.Resting && !p.Cuffed) { UI.Toast("Не от чего освобождаться."); return; }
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
                if (Input.GetMouseButton(0))
                {
                    if ((Input.mousePosition - dragStart).magnitude > 10f) Dragging = true;
                    DragHint = Dragging ? Sim.DropHint(p, DragPerson, cell, who == p) : null;
                    return;
                }
                CrewMember dragged = DragPerson;
                bool wasDrag = Dragging;
                DragPerson = null; Dragging = false; DragHint = null;
                if (!wasDrag) { replayLeft = true; return; }
                if (who == p && dragged != p)
                    StartAction("Взваливаете " + dragged.FirstName + " на плечи", 2f, () => { string cr = Sim.DropPersonOn(p, dragged, cell, true); if (cr != null) UI.Toast(cr); });
                else { string dr = Sim.DropPersonOn(p, dragged, cell, false); if (dr != null) UI.Toast(dr); else Sound.Click(); }
                return;
            }
            bool replay = replayLeft;
            replayLeft = false;
            bool left = Input.GetMouseButtonDown(0) || replay, right = Input.GetMouseButtonDown(1);
            if (!left && !right) return;
            if (left && !replay && who != null && !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.LeftAlt)
                && (who == p || p.Grabbing == who || p.PullPerson == who || p.Carrying == who || (who.Lying && (who.Position - p.Position).magnitude < 1.7f && p.Intent == StationSim.IntentHelp)))
            {
                DragPerson = who;
                dragStart = Input.mousePosition;
                return;
            }
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (left && UI.TryVVPick(Pick(w), cell)) return;
            if (HandleModifierClick(left, right, w, cell, who)) return;
            if (left && shift) { ExamineAt(cell, who, w); return; }
            if (ThrowMode && left) { ThrowMode = false; string r = Sim.Throw(p, w); if (r != null) UI.Toast(r); else Sound.Click(); return; }
            // Right click: what is on this tile and what can be done with each thing (disarm intent keeps the shove).
            if (right && !(who != null && who != p && p.Intent == StationSim.IntentDisarm)) { UI.OpenTileMenu(cell, who); return; }
            if (who != null && who != p) { ClickPerson(who, left); return; }
            if (who == p && left && p.HeldItem != null) { UseHeld(); return; }
            // What the cursor is on (by sprite), not just the tile.
            PickResult pick = Pick(w);
            List<ItemEntity> items = new List<ItemEntity>();
            if (pick.Item != null) items.Add(pick.Item);
            Machine mach = pick.Machine ?? (pick.Object < 0 ? Sim.MachineAt(cell) : null);
            if (!p.CanAct) { UI.Toast("Вы не можете действовать."); return; }
            if (p.BodySprite == "mech_ripley")
            {
                if (items.Count > 0) { string r = Sim.ClampItem(p, items[0]); UI.Toast(r ?? "Зажим: " + items[0].Def.name + " в грузовом отсеке (" + p.MechCargo.Count + "/15)."); return; }
            }
            // The item under the cursor is taken; others on the tile are in the right-click menu.
            if (items.Count > 0 && Sim.Map.IsTable(cell.x, cell.y) && p.HeldItem != null && p.Intent == StationSim.IntentHelp) { Sim.PlaceAtPos(p, w); Sound.Click(); return; }
            if (items.Count > 0 && (items[0].Pos - p.Position).magnitude <= 1.6f && p.HeldItem == null) { ClickItem(items[0]); return; }
            if (items.Count > 0 && items[0].Def.storage > 0 && p.HeldItem != null && (items[0].Pos - p.Position).magnitude <= 1.6f)
            { string r = Sim.PutInStorage(p, items[0]); UI.Toast(r ?? ("Положено в " + items[0].Def.name + ".")); return; }
            if (mach != null && (mach.Center - p.Position).magnitude <= 1.9f) { UseMachine(mach); return; }
            if (ClickBuild(cell)) return;
            if (ClickStructure(cell)) return;
            if (ClickAirlock(cell)) return;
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
                if (p.HeldItem != null) { Sim.PlaceAtPos(p, w); Sound.Click(); }
                else StartAction("Забираетесь на стол", 1.5f, () => { if (!Sim.ClimbOnto(p, cell)) UI.Toast("Не получается забраться."); });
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
            string label = Sim.BuildLabel(p, cell, p.HeldItem, out secs);
            if (label == null) return false;
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return true; }
            StartAction(label, secs, () => { UI.Toast(Sim.Build(p, cell, p.HeldItem)); Sound.Build(); });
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
            if (h == null) { Sim.KnockOn(p, new Vector2(cell.x + 0.5f, cell.y + 0.5f), o.kind == "window", o.kind == "window" ? "окно" : "решётку"); return true; }
            return false;
        }

        /// <summary>A click on a closed door opens it when the ID allows, otherwise it buzzes.</summary>
        bool ClickDoor(Int2 cell)
        {
            CrewMember p = Sim.Player;
            DoorState d = Sim.Map.DoorAt(cell.x, cell.y);
            if (d == null || d.Open) return false;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if ((at - p.Position).magnitude > 1.8f) return false;
            if (d.ButtonOnly) { UI.Toast("Гермозатвор открывается кнопкой на стене."); return true; }
            if (d.Bolted) { Sim.Sfx("denied", at); UI.Toast("Болты опущены."); return true; }
            if (d.Public || p.Access.Allows(d.Info) || Sim.GodMode) { d.Open = true; d.CloseTimer = 3f; return true; }
            Sim.Sfx("denied", at);
            UI.Toast("Доступ запрещён.");
            return true;
        }

        /// <summary>Shift + left click: SS13 examine of the topmost thing on the tile, printed to the chat.</summary>
        public void ExamineAt(Int2 cell, CrewMember who, Vector2 w)
        {
            string text;
            List<ItemEntity> items = ItemsUnder(w);
            Machine m = Sim.MachineAt(cell);
            DoorState d = Sim.Map.DoorAt(cell.x, cell.y);
            List<int> objs = Sim.TouchableObjects(cell);
            if (who != null) text = Sim.Examine(who);
            else if (items.Count > 0) text = Sim.DescribeItem(items[0]);
            else if (m != null) text = Sim.DescribeMachine(m);
            else if (d != null) text = Sim.DescribeDoor(d);
            else if (objs.Count > 0) text = Sim.DescribeObject(objs[0]);
            else text = Sim.DescribeTurf(cell);
            UI.ExamineToChat(text);
        }

        /// <summary>Floor items under the cursor, nearest first.</summary>
        List<ItemEntity> ItemsUnder(Vector2 w)
        {
            List<ItemEntity> l = new List<ItemEntity>();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    List<ItemEntity> c = Sim.ItemsAt(new Int2(Mathf.FloorToInt(w.x) + dx, Mathf.FloorToInt(w.y) + dy));
                    if (c != null) foreach (ItemEntity e in c) if ((e.Pos - w).magnitude < 0.55f) l.Add(e);
                }
            l.Sort((a, b) => (a.Pos - w).sqrMagnitude.CompareTo((b.Pos - w).sqrMagnitude));
            return l;
        }

        public void ClickItem(ItemEntity e)
        {
            CrewMember p = Sim.Player;
            if (e.Def.kind == "mech")
            {
                if (p.BodySprite == null && (e.Pos - p.Position).magnitude <= 1.6f) StartAction("Забираетесь в «Рипли»", 2f, () => { Sim.EnterMech(p, e); UI.Toast("Вы в мехе. Z — выйти, ЛКМ по предмету — зажим, Q — выгрузить."); });
                return;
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
                    if (dist > 1.7f) { UI.OpenWheel(t); return; }
                    if (held != null && held.Def.kind == "cuffs" && !t.Cuffed)
                    { StartAction("Надеваете наручники на " + t.FirstName, 3f, () => { if (!Sim.CuffBy(p, t)) UI.Toast(t.FirstName + " вырывается."); }); return; }
                    if (held != null && (held.Def.type.StartsWith("/obj/item/defibrillator") || held.Def.type.StartsWith("/obj/item/shockpaddles")) && t.Dead)
                    { Sim.Sfx("defib", p.Position); StartAction("Заряжаете дефибриллятор", 4f, () => { string r = Sim.Defibrillate(p, t); Sim.Sfx(r == null ? "defib_ok" : "defib_fail", t.Position); UI.Toast(r ?? t.FirstName + " снова дышит!"); }); return; }
                    if (t.Surgery != null && held != null && dist <= 1.7f)
                    { string step = t.Surgery.Def.Steps[t.Surgery.Step]; StartAction(StationSim.StepName(step).Substring(0, 1).ToUpper() + StationSim.StepName(step).Substring(1), 2.5f, () => UI.Toast(Sim.SurgeryStep(p, t, p.HeldItem))); return; }
                    if (held != null && held.Def.kind == "medical")
                    { StartAction("Обрабатываете раны " + t.FirstName, 2f, () => Sim.UseMedical(p, t, p.HeldItem)); return; }
                    if (t.Critical || t.Dead) { StartAction("Сердечно-лёгочная реанимация", 3f, () => Sim.HelpPerson(p, t)); return; }
                    if (t.Lying) { Sim.HelpPerson(p, t); return; }
                    UI.OpenWheel(t);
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

        void AttackAt(CrewMember who)
        {
            CrewMember p = Sim.Player;
            ItemEntity weapon = p.HeldItem;
            bool ranged = weapon != null && (weapon.Def.kind == "gun");
            if (ranged) { if (attackCooldown > 0f) return; attackCooldown = 0.35f; UI.Toast(Sim.Fire(p, weapon, who.Position)); return; }
            float dist = (who.Position - p.Position).magnitude;
            if (ranged ? (dist > 8f || !Sim.CanSee(p.Position, who.Position, 8f)) : dist > 1.6f) { UI.Toast("Слишком далеко."); return; }
            if (attackCooldown > 0f) return;
            attackCooldown = ranged ? 0.5f : 0.8f;   // BM click cooldown
            Sim.Attack(p, who, weapon);
        }

        public Vector2 MouseWorld()
        {
            Vector3 w = CameraRig.Cam.ScreenToWorldPoint(Input.mousePosition);
            return new Vector2(w.x, w.y);
        }

        public CrewMember CrewUnderMouse()
        {
            if (Sim == null) return null;
            return Picking.CrewAt(Sim, MouseWorld());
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

        public void UseMachine(Machine m)
        {
            CrewMember p = Sim.Player;
            if (StationSim.IsFixture(m.Cls))
            {
                bool window;
                string res = Sim.UseFixture(p, m, out window);
                if (window) { UI.OpenMachine(m); return; }
                if (res != null) UI.Toast(res);
                return;
            }
            if (m.Cls == "closet")
            {
                if (m.Opened && p.HeldItem != null) { Sim.PutInto(p, m, p.HeldItem); Sound.Click(); return; }
                string r = Sim.ToggleCloset(p, m);
                if (r != null) UI.Toast(r); else Sound.Click();
                return;
            }
            if (m.Cls == "door_button")
            {
                string r = Sim.PressButton(p, m);
                if (r != null) UI.Toast(r); else Sound.Click();
                return;
            }
            if (m.Cls == "suit_storage")
            {
                if (m.Contents.Count == 0) { UI.Toast(m.Name + ": пусто."); return; }
                Sim.ToggleCloset(p, m);
                UI.Toast(m.Name + ": содержимое выдано.");
                return;
            }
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
            // Ammo: a magazine or rounds with a gun in the other hand load it; Z on a gun drops its magazine.
            ItemEntity other = p.OtherHand;
            if (h.Def.kind == "ammo" && other != null)
            {
                string lr = Sim.LoadAmmo(p, other, h);
                if (lr != null) { UI.Toast(lr); return; }
            }
            if (StationSim.IsBallistic(h)) { UI.Toast(Sim.EjectMag(p, h)); return; }
            if (StationSim.IsMetalSheet(h.Def)) { UI.OpenCraft(h); return; }
            bool openStorage;
            string used = Sim.UseInHand(p, h, out openStorage);
            if (openStorage) { UI.OpenStorage(h); return; }
            if (used != null) { UI.Toast(used); return; }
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
