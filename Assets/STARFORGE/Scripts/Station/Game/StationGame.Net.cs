using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Starforge
{
    public enum NetRole { None, Host, Client }

    /// <summary>A mouse or wheel event in a client's interface, replayed in the host's copy of that interface.</summary>
    public class GuiEvt
    {
        public EventType Type;
        public Vector2 Pos, Delta;
        public int Button, Clicks;
        public EventModifiers Mods;
        public float Scale, W, H;
        public Dictionary<string, string> Strings;
    }

    /// <summary>Per-player input state of StationGame (drags, throw mode, the running action...), swapped in while the host
    /// runs a remote player's input.</summary>
    public class PlayerCtx
    {
        public CrewMember DragPerson; public ItemEntity DragItem; public bool DragItemMoved, Dragging, ReplayLeft, CombatMode, ThrowMode, ShiftUsed;
        public Vector3 DragItemStart, DragStart; public string DragHint; public float WheelAcc, AttackCooldown, DeniedCooldown;
        public PlayerAction CurrentAction;
        public List<PlayerAction> ParallelActions = new List<PlayerAction>(), QueuedActions = new List<PlayerAction>();
    }

    /// <summary>A player connected to this host: their crew member, their copy of the interface and what was sent to them.</summary>
    public class RemotePlayer
    {
        public NetPeer Peer;
        public string Name;
        public CrewMember Crew;
        public StationUI UI;
        public readonly PlayerCtx Ctx = new PlayerCtx();
        public readonly Queue<VirtualInput> Frames = new Queue<VirtualInput>();
        public VirtualInput Last = new VirtualInput();
        public readonly Queue<GuiEvt> Gui = new Queue<GuiEvt>();
        public int Hot;
        public bool Ready, Loaded, SlowDue, AirDue;
        public int AppliedInput;
        public float LastInputAt;
        // what this client already has
        public readonly Dictionary<int, object[]> CrewLast = new Dictionary<int, object[]>();
        public readonly Dictionary<int, string> InvLast = new Dictionary<int, string>();
        public readonly Dictionary<int, byte[]> ItemLast = new Dictionary<int, byte[]>();
        public byte[] DoorLast;
        public long[] MachLast;
        public object[] SimLast;
        public object[] OpenLast;
        public int OpenId;
        public int[] TurfKind, TurfSprite;
        public long[] ObjLast;
        public int Objects, Machines;
        public string AreasLast;
        public readonly Dictionary<int, object[]> CreatureLast = new Dictionary<int, object[]>();
        public string UiLast;
    }

    /// <summary>
    /// Network play over a LAN or a virtual LAN (Radmin VPN, Hamachi, ZeroTier): one player hosts the shift, the others
    /// join by the host's IP address. The host runs the whole simulation; each client gets a crew member of its own.
    ///  • A client sends its input (keys, mouse in world space, interface clicks, chat) and also plays it on its own copy
    ///    of the station at once, so menus and windows answer immediately.
    ///  • The host runs the same input as that player (StationGame and a StationUI of its own for them) and sends back
    ///    snapshots — crew, items, doors, machines, map changes, the air around them — that put the copy right.
    /// </summary>
    public partial class StationGame
    {
        public const int DefaultPort = 7777;
        public NetRole NetRole;
        public string NetStatus = "";
        public bool NetHostPending, NetJoinPending;
        public string NetJoinAddress = "127.0.0.1";
        public int NetPortNumber = DefaultPort;
        NetListener netListener;
        NetPeer netServer;
        readonly List<RemotePlayer> remotes = new List<RemotePlayer>();
        readonly List<NetPeer> netPending = new List<NetPeer>();
        CrewMember localPlayerOverride;
        public bool ReplayingRemotePlayer { get { return remoteDepth > 0; } }
        float snapTimer, slowSnapTimer, airTimer, sendTimer;
        int clientCrewId;
        bool clientWelcomed;
        VirtualInput clientFrame = new VirtualInput();
        bool clientFrameDirty;
        int nextInput;
        readonly Queue<(int seq, Vector2 pos)> predictedInput = new Queue<(int, Vector2)>();
        Vector2 predictionBias;
        float nextPingAt, rttMs, joinDeadline;

        public IList<RemotePlayer> Remotes { get { return remotes; } }

        static FieldTable crewTable, simTable, machTable, uiTable, creatureTable;

        static void EnsureTables()
        {
            if (crewTable != null) return;
            crewTable = new FieldTable(typeof(CrewMember), BindingFlags.Public | BindingFlags.Instance,
                new HashSet<string> { "Profile", "Job", "Traits", "Obj", "Order", "Path", "Chem", "Antag", "AntagGoal", "Surgery", "Talk", "Vehicle",
                                      "ThinkTimer", "StayTimer", "PathIndex", "TalkStep", "TalkTimer", "RadioCooldown", "MischiefCooldown", "Travelling",
                                      "LewdArousal", "LewdBarrier" }, null);
            simTable = new FieldTable(typeof(StationSim), BindingFlags.Public | BindingFlags.Instance,
                new HashSet<string> { "Player", "GodMode", "NoClip", "MirrorMode", "CrewAiDisabled", "Seed", "LogEvents", "PendingShake", "ArmedPower" }, null);
            machTable = new FieldTable(typeof(Machine), BindingFlags.Public | BindingFlags.Instance, new HashSet<string> { "Id", "Cls", "Type", "X", "Y", "ObjIndex", "Info" }, null);
            creatureTable = new FieldTable(typeof(Creature), BindingFlags.Public | BindingFlags.Instance, new HashSet<string> { "Id", "Kind", "PreyAnimal" }, null);
            uiTable = new FieldTable(typeof(StationUI), BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null,
                f => f.FieldType == typeof(string) && f.DeclaringType == typeof(StationUI) && !f.Name.StartsWith("<") && f.Name != "toast" && f.Name != "tip" && f.Name != "chatInput");
        }

        // ------------------------------------------------------------ starting and stopping

        /// <summary>After the job is picked: host (the shift starts and the port opens) or join (connect to the host).</summary>
        bool NetBeforeShift()
        {
            if (NetJoinPending)
            {
                NetJoinPending = false;
                NetStartClient(NetJoinAddress, NetPortNumber);
                return true;
            }
            if (NetHostPending)
            {
                try
                {
                    netListener = new NetListener(NetPortNumber, Array.IndexOf(Environment.GetCommandLineArgs(), "-sfnetlocal") >= 0);
                }
                catch (Exception e)
                {
                    NetHostPending = false;
                    LoadError = NetStatus = "Не удалось открыть порт " + NetPortNumber + ": " + e.Message;
                    Debug.LogWarning("STARFORGE NET " + NetStatus);
                    return true;
                }
            }
            return false;
        }

        void NetAfterShift()
        {
            if (!NetHostPending) return;
            NetHostPending = false;
            try
            {
                EnsureTables();
                NetRole = NetRole.Host;
                Sim.Radio.Received += NetOnChat;
                Sim.SoundAt += NetOnSound;
                Sim.EffectAdded += NetOnEffect;
                List<string> ips = NetListener.LocalAddresses();
                NetStatus = "Сервер открыт на порту " + NetPortNumber + ". Адрес для друзей: " + (ips.Count > 0 ? string.Join(", ", ips.ToArray()) : "этот компьютер");
                Sim.Notice(NetStatus);
                Debug.Log("STARFORGE NET host on " + NetPortNumber + " " + NetStatus);
            }
            catch (Exception e)
            {
                QuitToMenu();
                LoadError = NetStatus = "Не удалось запустить сетевую смену: " + e.Message;
                Debug.LogWarning("STARFORGE NET " + NetStatus);
            }
        }

        public void NetShutdown()
        {
            if (NetRole == NetRole.Client && netServer != null) { MemoryStream ms; BinaryWriter w = NetIO.Begin(NetMsg.Bye, out ms); netServer.Send(NetIO.End(w, ms)); netServer.Close(); }
            foreach (RemotePlayer rp in remotes) { rp.Peer.Close(); if (rp.UI != null) Destroy(rp.UI.gameObject); }
            remotes.Clear();
            foreach (NetPeer p in netPending) p.Close();
            netPending.Clear();
            if (netListener != null) netListener.Stop();
            netListener = null;
            netServer = null;
            NetRole = NetRole.None;
            joinSteps = null;
            clientWelcomed = false;
            if (UI != null) UI.ToastSink = null;
            clientFrame = new VirtualInput();
            clientFrameDirty = false;
            sendTimer = 0f;
            demoHold = null;
            nextInput = 0;
            predictedInput.Clear();
            predictionBias = Vector2.zero;
            nextPingAt = rttMs = 0f;
            localPlayerOverride = null;
            GIn.V = null;
        }

        void OnApplicationQuit() { NetShutdown(); }

        public void NetStartClient(string address, int port)
        {
            EnsureTables();
            try
            {
                NetStatus = "Подключение к " + address + ":" + port + "…";
                netServer = NetPeer.Connect(address, port, 8000);
                joinDeadline = Time.realtimeSinceStartup + 120f;
                NetRole = NetRole.Client;
                clientWelcomed = false;
                MemoryStream ms;
                BinaryWriter w = NetIO.Begin(NetMsg.Hello, out ms);
                w.Write(NetMsg.Version);
                w.Write(JsonUtility.ToJson(Profile));
                JobDef job = SelectedJob ?? Catalog.Job(Profile.jobId) ?? Catalog.Job("assistant");
                w.Write(job != null ? job.id : "assistant");
                netServer.Send(NetIO.End(w, ms));
                Phase = GamePhase.Loading;
                Debug.Log("STARFORGE NET connected to " + address + ":" + port);
            }
            catch (Exception e)
            {
                NetStatus = "Не удалось подключиться: " + e.Message;
                LoadError = NetStatus;
                NetRole = NetRole.None;
                Phase = GamePhase.MainMenu;
                Debug.LogWarning("STARFORGE NET " + NetStatus);
            }
        }

        /// <summary>Every frame, before anything else: messages in, connections up or down.</summary>
        void NetPoll()
        {
            if (NetRole == NetRole.Host) NetHostReceive();
            else if (NetRole == NetRole.Client) NetClientReceive();
        }

        // ------------------------------------------------------------ host: players

        void NetHostReceive()
        {
            NetPeer np;
            while (netListener != null && (np = netListener.Poll()) != null) netPending.Add(np);
            for (int i = netPending.Count - 1; i >= 0; i--)
            {
                NetPeer p = netPending[i];
                byte[] b;
                if (!p.Alive) { Debug.LogWarning("STARFORGE NET pending peer died before hello: " + (p.Error ?? "?")); netPending.RemoveAt(i); continue; }
                if (!p.TryReceive(out b)) continue;
                netPending.RemoveAt(i);
                try { NetAccept(p, b); }
                catch (Exception e) { Debug.LogException(e); p.Close(); }
            }
            for (int i = remotes.Count - 1; i >= 0; i--)
            {
                RemotePlayer rp = remotes[i];
                byte[] b;
                int guard = 0;
                while (guard++ < 400 && rp.Peer.TryReceive(out b))
                {
                    try { NetHostMessage(rp, b); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                if (!rp.Peer.Alive) NetDrop(rp, rp.Peer.Error ?? "отключился");
            }
        }

        void NetAccept(NetPeer p, byte[] hello)
        {
            BinaryReader r = new BinaryReader(new MemoryStream(hello));
            if (r.ReadByte() != NetMsg.Hello) { Debug.LogWarning("STARFORGE NET refused: not a hello"); p.Close(); return; }
            int ver = r.ReadInt32();
            if (ver != NetMsg.Version || Sim == null || Phase != GamePhase.Playing)
            {
                Debug.LogWarning("STARFORGE NET refused: ver " + ver + "/" + NetMsg.Version + " sim " + (Sim != null) + " phase " + Phase);
                MemoryStream ms0;
                BinaryWriter w0 = NetIO.Begin(NetMsg.Refuse, out ms0);
                w0.Write(ver != NetMsg.Version ? "другая версия игры у хоста" : "смена ещё не началась");
                p.Send(NetIO.End(w0, ms0));
                p.Close();
                return;
            }
            CharacterProfile prof = JsonUtility.FromJson<CharacterProfile>(r.ReadString());
            string jobId = r.ReadString();
            JobDef job = Catalog.Job(jobId) ?? Catalog.Job("assistant");
            CrewMember c = Sim.AddMember(prof, job, false);
            c.IsPlayer = true;
            RemotePlayer rp = new RemotePlayer { Peer = p, Name = prof.name, Crew = c };
            GameObject relay = new GameObject("Remote HUD");
            relay.transform.SetParent(transform, false);
            relay.SetActive(false);
            rp.UI = relay.AddComponent<StationUI>();
            rp.UI.Setup(this);
            RemotePlayer captured = rp;
            rp.UI.ToastSink = t => NetSendToast(captured, t);
            rp.TurfKind = (int[])file.turfKind.Clone();
            rp.TurfSprite = (int[])file.turfSprite.Clone();
            rp.Objects = Sim.InitialObjectCount;
            rp.Machines = file.machines.Length;
            rp.ObjLast = new long[rp.Objects];
            for (int k = file.objects.Length; k < rp.Objects; k++) rp.ObjLast[k] = long.MinValue;
            for (int k = 0; k < file.objects.Length; k++) rp.ObjLast[k] = ObjKey(file.objects[k], false);
            remotes.Add(rp);
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Welcome, out ms);
            w.Write(Sim.Seed);
            w.Write(c.Id);
            w.Write(Sim.StationName ?? "");
            w.Write(loadedStationId ?? StationId);
            p.Send(NetIO.End(w, ms));
            Sim.Announce(c.Name + ", " + c.JobName.ToLower() + ", прибыл(а) на станцию (" + p.Address + ").");
            Debug.Log("STARFORGE NET player joined: " + c.Name + " from " + p.Address);
        }

        void NetDrop(RemotePlayer rp, string why)
        {
            if (!remotes.Remove(rp)) return;
            rp.Peer.Close();
            if (rp.UI != null) Destroy(rp.UI.gameObject);
            if (rp.Crew != null && Sim != null)
            {
                Sim.StopLewd(rp.Crew);
                rp.Crew.IsPlayer = false;   // the crew member stays on as a bot, like a ghosted player's body in BM… but walking
                Sim.Announce(rp.Crew.Name + " покидает смену (" + why + ").");
            }
            Debug.Log("STARFORGE NET player left: " + rp.Name + " " + why);
        }

        void NetHostMessage(RemotePlayer rp, byte[] b)
        {
            BinaryReader r = new BinaryReader(new MemoryStream(b));
            byte kind = r.ReadByte();
            switch (kind)
            {
                case NetMsg.Gear:
                case NetMsg.BuildAt:
                    if (!rp.Ready || rp.Crew == null || !rp.Crew.CanAct) break;
                    BeginRemote(rp);
                    try
                    {
                        if (kind == NetMsg.Gear)
                        {
                            int targetId = r.ReadInt32(), itemId = r.ReadInt32();
                            string slot = r.ReadString();
                            if (r.ReadBoolean())
                            {
                                if (targetId == rp.Crew.Id && rp.Crew.HeldItem?.Id == itemId && !rp.Crew.Worn.ContainsKey(slot))
                                    UI.Toast(Sim.PutInSlot(rp.Crew, slot));
                                break;
                            }
                            CrewMember target = Sim.Crew.Find(c => c.Id == targetId);
                            ItemEntity item = target == null ? null : StationSim.StripItemIn(target, slot);
                            if (item == null || item.Id != itemId || rp.Crew.HeldItem != null) break;
                            if (target == rp.Crew) UI.Toast(Sim.TakeFromSlot(rp.Crew, slot));
                            else UI.BeginStrip(rp.Crew, target, slot, item);
                        }
                        else
                        {
                            int id = r.ReadInt32();
                            string result = r.ReadString();
                            Int2 cell = new Int2(r.ReadInt32(), r.ReadInt32());
                            ItemEntity sheet = rp.Crew.HeldItem;
                            if (sheet == null || sheet.Id != id || !Sim.Map.InBounds(cell.x, cell.y)) break;
                            CraftRecipe recipe = Sim.RecipesFor(sheet).Find(x => x.Structure && x.Result == result);
                            if (recipe != null) UI.BeginPlacement(rp.Crew, sheet, recipe, cell);
                        }
                    }
                    finally { EndRemote(rp); }
                    break;
                case NetMsg.Ready:
                    rp.Loaded = true;
                    rp.LastInputAt = Time.realtimeSinceStartup;
                    break;
                case NetMsg.Ping:
                    {
                        float sent = r.ReadSingle();
                        MemoryStream ms;
                        BinaryWriter w = NetIO.Begin(NetMsg.Pong, out ms);
                        w.Write(sent);
                        rp.Peer.Send(NetIO.End(w, ms));
                        break;
                    }
                case NetMsg.Input:
                    if (rp.Ready)
                    {
                        rp.Frames.Enqueue(ReadInput(r));
                        rp.LastInputAt = Time.realtimeSinceStartup;
                    }
                    break;
                case NetMsg.Gui:
                    {
                        GuiEvt e = new GuiEvt();
                        e.Type = (EventType)r.ReadInt32();
                        e.Pos = NetIO.ReadVec(r);
                        e.Delta = NetIO.ReadVec(r);
                        e.Button = r.ReadInt32();
                        e.Clicks = r.ReadInt32();
                        e.Mods = (EventModifiers)r.ReadInt32();
                        e.Scale = r.ReadSingle(); e.W = r.ReadSingle(); e.H = r.ReadSingle();
                        int n = r.ReadInt32();
                        e.Strings = new Dictionary<string, string>();
                        for (int i = 0; i < n; i++) e.Strings[r.ReadString()] = NetIO.ReadStr(r);
                        if (rp.Gui.Count < 64) rp.Gui.Enqueue(e);
                        break;
                    }
                case NetMsg.Chat:
                    {
                        string text = r.ReadString();
                        BeginRemote(rp);
                        try { Sim.PlayerSpeaks(text); }
                        finally { EndRemote(rp); }
                        break;
                    }
                case NetMsg.Bye: NetDrop(rp, "вышел"); break;
            }
        }

        static VirtualInput ReadInput(BinaryReader r)
        {
            VirtualInput v = new VirtualInput { Sequence = r.ReadInt32() };
            int n = r.ReadInt32(); for (int i = 0; i < n; i++) v.Held.Add(r.ReadInt32());
            n = r.ReadInt32(); for (int i = 0; i < n; i++) v.Down.Add(r.ReadInt32());
            n = r.ReadInt32(); for (int i = 0; i < n; i++) v.Up.Add(r.ReadInt32());
            n = r.ReadInt32(); for (int i = 0; i < n; i++) v.Actions.Add(r.ReadString());
            n = r.ReadInt32(); for (int i = 0; i < n; i++) v.HeldActions.Add(r.ReadString());
            for (int i = 0; i < 3; i++) { v.Mouse[i] = r.ReadBoolean(); v.MouseDown[i] = r.ReadBoolean(); }
            v.World = NetIO.ReadVec(r);
            v.Screen = NetIO.ReadVec(r);
            v.OverUI = r.ReadBoolean();
            v.Mods = r.ReadInt32();
            return v;
        }

        static void WriteInput(BinaryWriter w, VirtualInput v)
        {
            w.Write(v.Sequence);
            w.Write(v.Held.Count); foreach (int k in v.Held) w.Write(k);
            w.Write(v.Down.Count); foreach (int k in v.Down) w.Write(k);
            w.Write(v.Up.Count); foreach (int k in v.Up) w.Write(k);
            w.Write(v.Actions.Count); foreach (string a in v.Actions) w.Write(a);
            w.Write(v.HeldActions.Count); foreach (string a in v.HeldActions) w.Write(a);
            for (int i = 0; i < 3; i++) { w.Write(v.Mouse[i]); w.Write(v.MouseDown[i]); }
            NetIO.WriteVec(w, v.World);
            NetIO.WriteVec(w, v.Screen);
            w.Write(v.OverUI);
            w.Write(v.Mods);
        }

        // ------------------------------------------------------------ host: running a remote player's input

        readonly PlayerCtx hostCtx = new PlayerCtx();
        CrewMember savedPlayer;
        StationUI savedUI;
        int remoteDepth;

        void SaveCtx(PlayerCtx c)
        {
            c.DragPerson = DragPerson; c.DragItem = DragItem; c.DragItemMoved = DragItemMoved; c.Dragging = Dragging; c.ReplayLeft = replayLeft;
            c.CombatMode = CombatMode; c.ThrowMode = ThrowMode; c.ShiftUsed = shiftUsed; c.DragItemStart = dragItemStart; c.DragStart = dragStart;
            c.DragHint = DragHint; c.WheelAcc = wheelAcc; c.AttackCooldown = attackCooldown; c.DeniedCooldown = deniedCooldown; c.CurrentAction = CurrentAction;
            c.ParallelActions = ParallelActions; c.QueuedActions = QueuedActions;
        }

        void LoadCtx(PlayerCtx c)
        {
            DragPerson = c.DragPerson; DragItem = c.DragItem; DragItemMoved = c.DragItemMoved; Dragging = c.Dragging; replayLeft = c.ReplayLeft;
            CombatMode = c.CombatMode; ThrowMode = c.ThrowMode; shiftUsed = c.ShiftUsed; dragItemStart = c.DragItemStart; dragStart = c.DragStart;
            DragHint = c.DragHint; wheelAcc = c.WheelAcc; attackCooldown = c.AttackCooldown; deniedCooldown = c.DeniedCooldown; CurrentAction = c.CurrentAction;
            ParallelActions = c.ParallelActions ?? new List<PlayerAction>(); QueuedActions = c.QueuedActions ?? new List<PlayerAction>();
        }

        /// <summary>From here until <see cref="EndRemote"/> the game acts for that player: their crew member is Sim.Player,
        /// their interface is UI, the input is theirs and the interface sounds are silent here.</summary>
        void BeginRemote(RemotePlayer rp)
        {
            if (remoteDepth++ > 0) return;
            SaveCtx(hostCtx);
            LoadCtx(rp.Ctx);
            localPlayerOverride = Sim.Player;
            savedPlayer = Sim.Player;
            savedUI = UI;
            Sim.Player = rp.Crew;
            UI = rp.UI;
            SoundFx.Suppress = true;
            GIn.V = rp.Last;
        }

        void EndRemote(RemotePlayer rp)
        {
            if (--remoteDepth > 0) return;
            SaveCtx(rp.Ctx);
            LoadCtx(hostCtx);
            Sim.Player = savedPlayer;
            UI = savedUI;
            localPlayerOverride = null;
            SoundFx.Suppress = false;
            GIn.V = null;
        }

        /// <summary>Each host frame: every remote player walks by their keys and their clicks and key presses run.</summary>
        void NetHostFrame(float dt)
        {
            foreach (RemotePlayer rp in remotes.ToArray())
            {
                if (rp.Crew == null || !rp.Ready) continue;
                int frames = Mathf.Clamp(rp.Frames.Count, 1, 32);
                for (int f = 0; f < frames; f++)
                {
                    VirtualInput v = rp.Frames.Count > 0 ? rp.Frames.Dequeue() : null;
                    BeginRemote(rp);
                    try
                    {
                        if (v != null)
                        {
                            GIn.V = v;
                            rp.Last = v;
                            rp.AppliedInput = v.Sequence;
                        }
                        else
                        {
                            if (Time.realtimeSinceStartup - rp.LastInputAt > 1.5f) rp.Last = new VirtualInput();
                            rp.Last.ClearEdges();
                            GIn.V = rp.Last;
                        }
                        if (v != null && !rp.Crew.Dead)
                        {
                            HandleModifierKeys();
                            HandleKeys();
                            if (DragItem != null) HandleItemDrag();
                            else if (!v.OverUI) HandleMouse();
                            // a press that turned out to be a plain click (no drag) is replayed at once, where it was made
                            if (replayLeft && !v.OverUI) { v.ClearEdges(); HandleMouse(); }
                        }
                        if (f == frames - 1)
                        {
                            Vector2 move = rp.Crew.Dead || rp.Crew.InTransit ? Vector2.zero : ReadMoveInput();
                            if (rp.Crew.InMachine != null && move != Vector2.zero) { Sim.Resist(rp.Crew); move = Vector2.zero; }
                            Sim.MoveCrew(rp.Crew, move, dt, msg => UI.Toast(msg));
                            TickAction(dt);
                        }
                    }
                    catch (Exception e) { Debug.LogException(e); }
                    finally { EndRemote(rp); }
                }
            }
        }

        /// <summary>Host interface pass: one queued interface event of each remote player runs in their copy of the HUD.
        /// Called first thing in OnGUI, so control ids line up between a press and its release.</summary>
        public void NetReplayGui()
        {
            if (NetRole != NetRole.Host || Phase != GamePhase.Playing) return;
            foreach (RemotePlayer rp in remotes.ToArray())
            {
                if (!rp.Ready || rp.Gui.Count == 0 || rp.Crew == null) continue;
                GuiEvt e = rp.Gui.Dequeue();
                int hot = GUIUtility.hotControl, kb = GUIUtility.keyboardControl;
                BeginRemote(rp);
                try
                {
                    GIn.V = rp.Last;
                    GUIUtility.hotControl = rp.Hot;
                    if (e.Strings != null) foreach (FieldTable.F f in uiTable.Fields) { string s; if (e.Strings.TryGetValue(f.Info.Name, out s)) f.Info.SetValue(rp.UI, s); }
                    rp.UI.RemoteEvent(e);
                    rp.Hot = GUIUtility.hotControl;
                }
                catch (Exception x) { Debug.LogException(x); }
                finally
                {
                    EndRemote(rp);
                    GUIUtility.hotControl = hot;
                    GUIUtility.keyboardControl = kb;
                }
            }
        }

        // ------------------------------------------------------------ host: what goes out

        void NetSendToast(RemotePlayer rp, string text)
        {
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Toast, out ms);
            w.Write(text);
            rp.Peer.Send(NetIO.End(w, ms));
        }

        void NetOnChat(ChatMessage m)
        {
            byte[] msg = null;
            foreach (RemotePlayer rp in remotes)
            {
                if (m.ForCrew != 0 && (rp.Crew == null || m.ForCrew != rp.Crew.Id)) continue;
                if (msg == null)
                {
                    MemoryStream ms;
                    BinaryWriter w = NetIO.Begin(NetMsg.ChatOut, out ms);
                    NetIO.WriteStr(w, m.Time); NetIO.WriteStr(w, m.Channel); NetIO.WriteColor(w, m.Color); NetIO.WriteStr(w, m.Speaker); NetIO.WriteStr(w, m.Job);
                    NetIO.WriteStr(w, m.Text); w.Write(m.Local); w.Write(m.System); NetIO.WriteStr(w, m.Verb); NetIO.WriteStr(w, m.Language); w.Write(m.ForCrew);
                    w.Write(m.HasOrigin); NetIO.WriteVec(w, m.Origin); w.Write(m.HearingRange); w.Write(m.SpeakerId);
                    NetIO.WriteStr(w, m.Effect); w.Write(m.Head); NetIO.WriteStr(w, m.Department); NetIO.WriteStr(w, m.JobColor);
                    msg = NetIO.End(w, ms);
                }
                rp.Peer.Send(msg);
            }
        }

        void NetOnSound(string id, Vector2 pos)
        {
            foreach (RemotePlayer rp in remotes)
            {
                if (rp.Crew == null || (rp.Crew.Position - pos).sqrMagnitude > 24f * 24f) continue;
                if (id.StartsWith("lewd_", StringComparison.Ordinal) && !StationSim.LewdEnabled(rp.Crew)) continue;   // ERP sounds: ERP players only
                MemoryStream ms;
                BinaryWriter w = NetIO.Begin(NetMsg.Sound, out ms);
                w.Write(id); NetIO.WriteVec(w, pos);
                rp.Peer.Send(NetIO.End(w, ms));
            }
        }

        void NetOnEffect(VisualEffect fx)
        {
            foreach (RemotePlayer rp in remotes)
            {
                if (rp.Crew == null || (rp.Crew.Position - fx.From).sqrMagnitude > 30f * 30f) continue;
                MemoryStream ms;
                BinaryWriter w = NetIO.Begin(NetMsg.Effect, out ms);
                NetIO.WriteStr(w, fx.Kind); NetIO.WriteVec(w, fx.From); NetIO.WriteVec(w, fx.To); NetIO.WriteColor(w, fx.Color); w.Write(fx.Life); NetIO.WriteStr(w, fx.Land);
                rp.Peer.Send(NetIO.End(w, ms));
            }
        }

        void NetHostSnapshots(float dt)
        {
            snapTimer -= dt; slowSnapTimer -= dt; airTimer -= dt;
            bool snap = snapTimer <= 0f, slow = slowSnapTimer <= 0f, air = airTimer <= 0f;
            if (snap) snapTimer = 0.1f;
            if (slow) slowSnapTimer = 0.5f;
            if (air) airTimer = 0.5f;
            if (!snap && !slow && !air) return;
            foreach (RemotePlayer rp in remotes)
            {
                if (!rp.Loaded) continue;
                rp.SlowDue |= slow;
                rp.AirDue |= air;
                if (rp.Ready && (rp.Peer.PendingBytes >= 128 * 1024 || rp.Peer.Pending >= 12)) continue;
                try
                {
                    bool full = !rp.Ready;
                    if (rp.SlowDue || full) NetSendMap(rp);
                    if (snap || rp.SlowDue || full) NetSendSnap(rp, rp.SlowDue || full);
                    if (rp.AirDue || full) NetSendAir(rp);
                    if (full) Debug.Log("STARFORGE NET initial state sent to crew " + rp.Crew.Id);
                    rp.SlowDue = rp.AirDue = false;
                    rp.Ready = true;
                }
                catch (Exception e)
                {
                    // A partial delta makes subsequent packets impossible to apply safely.
                    Debug.LogException(e);
                    rp.Peer.Close();
                }
            }
        }

        // ------------------------------------------------------------ snapshot

        static string SlotOf(CrewMember c, ItemEntity e)
        {
            if (c.Hands[0] == e) return "h0";
            if (c.Hands[1] == e) return "h1";
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn) if (kv.Value == e) return "w:" + kv.Key;
            if (c.Backpack.Contains(e)) return "bp";
            if (c.MechCargo.Contains(e)) return "mc";
            return "";
        }

        static string InvKey(CrewMember c)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(c.Hands[0] != null ? c.Hands[0].Id : 0).Append(',').Append(c.Hands[1] != null ? c.Hands[1].Id : 0).Append('|');
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn) if (kv.Value != null) sb.Append(kv.Key).Append('=').Append(kv.Value.Id).Append(';');
            sb.Append('|');
            foreach (ItemEntity e in c.Backpack) sb.Append(e.Id).Append(',');
            sb.Append('|');
            foreach (ItemEntity e in c.MechCargo) sb.Append(e.Id).Append(',');
            return sb.ToString();
        }

        /// <summary>One item as the client needs it to draw and handle it.</summary>
        byte[] ItemRecord(ItemEntity e, MemoryStream buf)
        {
            buf.SetLength(0);
            BinaryWriter w = new BinaryWriter(buf);
            w.Write(e.Def.type);
            bool floor = e.Holder == null && e.Container == null && e.InItem == null && !InsideSomething(e);
            w.Write(floor);
            if (floor) NetIO.WriteVec(w, e.Pos);
            w.Write(e.Holder != null ? e.Holder.Id : 0);
            w.Write(e.Container != null ? e.Container.Id : 0);
            w.Write(e.InItem != null ? e.InItem.Id : 0);
            w.Write(e.Amount); w.Write(e.On); w.Write(e.Mode); w.Write(e.Rounds); w.Write(e.HasMag); w.Write(e.Charge);
            w.Write(e.Rolled); w.Write(e.Bloody); w.Write(e.Papers); w.Write(e.Uses); w.Write(e.SigFreq); w.Write(e.SigCode); w.Write(e.MiningPoints);
            NetIO.WriteStr(w, e.Label); NetIO.WriteStr(w, e.Text); NetIO.WriteStr(w, e.Registered); NetIO.WriteStr(w, e.Assignment);
            w.Write(e.Stamps != null ? e.Stamps.Count : 0); if (e.Stamps != null) foreach (string s in e.Stamps) w.Write(s);
            int[] acc = e.Access != null ? e.Access.Ids() : null;
            w.Write(acc != null ? acc.Length : -1); if (acc != null) foreach (int a in acc) w.Write(a);
            w.Write(e.Chem != null ? e.Chem.List.Count : -1);
            if (e.Chem != null) { w.Write(e.Chem.Volume); w.Write(e.Chem.Temperature); foreach (ReagentAmount ra in e.Chem.List) { w.Write(ra.id ?? ""); w.Write(ra.amount); } }
            w.Flush();
            return buf.ToArray();
        }

        bool InsideSomething(ItemEntity e)
        {
            // carried in a mech's clamp, or in a crate/closet handled by Container: everything else on the floor is in the cell index
            return Sim.ItemsAt(Cell(e.Pos)) == null || !Sim.ItemsAt(Cell(e.Pos)).Contains(e);
        }

        static Int2 Cell(Vector2 p) { return new Int2(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)); }

        static long ObjKey(StationObject o, bool removed)
        {
            unchecked
            {
                long h = o.s;
                h = h * 31 + o.x; h = h * 31 + o.y; h = h * 31 + (o.dense ? 1 : 0); h = h * 31 + (removed ? 1 : 0);
                h = h * 31 + Mathf.RoundToInt(o.px * 4f); h = h * 31 + Mathf.RoundToInt(o.py * 4f); h = h * 31 + o.dir;
                return h;
            }
        }

        void NetSendSnap(RemotePlayer rp, bool slow)
        {
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Snap, out ms);
            w.Write(Sim.Elapsed);
            w.Write(Sim.Clock);
            w.Write(rp.AppliedInput);
            // crew
            w.Write(Sim.Crew.Count);
            foreach (CrewMember c in Sim.Crew)
            {
                w.Write(c.Id);
                object[] last;
                bool known = rp.CrewLast.TryGetValue(c.Id, out last);
                w.Write(!known);
                if (!known)
                {
                    CharacterProfile profile = c.Profile;
                    if (c != rp.Crew)
                    {
                        // ERP preferences and anatomy are private to the owner and the authoritative host.
                        profile = c.Profile.Clone();
                        profile.erpPreference = profile.restraintPreference = profile.nonConPreference = LewdPreference.No;
                        profile.genitalStyle = profile.chestSize = profile.bellySize = profile.hipsSize = 0;
                        profile.genitalSize = 2;
                        profile.customAnatomyColor = profile.requireLewdBarrier = profile.textOnlyLewd = false;
                        profile.lewdTolerance = 1f;
                        profile.anatomyColor = default;
                    }
                    w.Write(JsonUtility.ToJson(profile));
                    w.Write(c.Job != null ? c.Job.id : "");
                }
                crewTable.WriteDelta(w, c, ref last);
                rp.CrewLast[c.Id] = last;
            }
            // items
            MemoryStream buf = new MemoryStream();
            List<KeyValuePair<int, byte[]>> changed = new List<KeyValuePair<int, byte[]>>();
            HashSet<int> alive = new HashSet<int>();
            foreach (ItemEntity e in Sim.Items)
            {
                alive.Add(e.Id);
                byte[] rec = ItemRecord(e, buf);
                byte[] prev;
                if (rp.ItemLast.TryGetValue(e.Id, out prev) && SameBytes(prev, rec)) continue;
                rp.ItemLast[e.Id] = rec;
                changed.Add(new KeyValuePair<int, byte[]>(e.Id, rec));
            }
            List<int> gone = new List<int>();
            foreach (int id in rp.ItemLast.Keys) if (!alive.Contains(id)) gone.Add(id);
            foreach (int id in gone) rp.ItemLast.Remove(id);
            w.Write(changed.Count);
            foreach (KeyValuePair<int, byte[]> kv in changed) { w.Write(kv.Key); w.Write(kv.Value.Length); w.Write(kv.Value); }
            w.Write(gone.Count);
            foreach (int id in gone) w.Write(id);
            // inventories (after the items, so the client has them)
            List<CrewMember> inv = new List<CrewMember>();
            foreach (CrewMember c in Sim.Crew) { string k = InvKey(c), was; if (!rp.InvLast.TryGetValue(c.Id, out was) || was != k) { rp.InvLast[c.Id] = k; inv.Add(c); } }
            w.Write(inv.Count);
            foreach (CrewMember c in inv)
            {
                w.Write(c.Id);
                w.Write(c.Hands[0] != null ? c.Hands[0].Id : 0); w.Write(c.Hands[1] != null ? c.Hands[1].Id : 0);
                int wn = 0; foreach (ItemEntity e in c.Worn.Values) if (e != null) wn++;
                w.Write(wn);
                foreach (KeyValuePair<string, ItemEntity> kv in c.Worn) if (kv.Value != null) { w.Write(kv.Key); w.Write(kv.Value.Id); }
                w.Write(c.Backpack.Count); foreach (ItemEntity e in c.Backpack) w.Write(e.Id);
                w.Write(c.MechCargo.Count); foreach (ItemEntity e in c.MechCargo) w.Write(e.Id);
            }
            // doors
            DoorState[] doors = Sim.Map.Doors;
            if (rp.DoorLast == null || rp.DoorLast.Length != doors.Length) { rp.DoorLast = new byte[doors.Length]; for (int i = 0; i < doors.Length; i++) rp.DoorLast[i] = 255; }
            List<int> dch = new List<int>();
            for (int i = 0; i < doors.Length; i++)
            {
                DoorState d = doors[i];
                byte f = (byte)((d.Open ? 1 : 0) | (d.Bolted ? 2 : 0) | (d.Welded ? 4 : 0) | (d.Unpowered ? 8 : 0) | (d.Forced ? 16 : 0) | (d.EmergencyAccess ? 32 : 0) | (d.DeniedFlash > 0f ? 64 : 0));
                if (rp.DoorLast[i] != f) { rp.DoorLast[i] = f; dch.Add(i); }
            }
            w.Write(dch.Count);
            foreach (int i in dch) { w.Write(i); w.Write(rp.DoorLast[i]); }
            // machines (twice a second): the visible state; the window a player has open, in full
            w.Write(slow);
            if (slow)
            {
                List<Machine> ms2 = Sim.Machines;
                if (rp.MachLast == null || rp.MachLast.Length < ms2.Count) { long[] n = new long[ms2.Count]; if (rp.MachLast != null) Array.Copy(rp.MachLast, n, rp.MachLast.Length); for (int i = rp.MachLast != null ? rp.MachLast.Length : 0; i < n.Length; i++) n[i] = long.MinValue; rp.MachLast = n; }
                List<int> mch = new List<int>();
                for (int i = 0; i < ms2.Count; i++) { long k = MachKey(ms2[i]); if (rp.MachLast[i] != k) { rp.MachLast[i] = k; mch.Add(i); } }
                w.Write(mch.Count);
                foreach (int i in mch)
                {
                    Machine m = ms2[i];
                    w.Write(m.Id);
                    w.Write(m.On); w.Write(m.Opened); w.Write(m.Broken); w.Write(m.Locked); w.Write(m.Active); w.Write(m.Charge); w.Write(m.Target);
                    w.Write(m.AlarmMode); w.Write(m.Danger); w.Write(m.Occupant != null ? m.Occupant.Id : 0); w.Write(m.Timer);
                }
                Machine open = rp.UI != null ? rp.UI.OpenMachineNow : null;
                int openId = open != null ? open.Id : 0;
                if (openId != rp.OpenId) { rp.OpenId = openId; rp.OpenLast = null; }
                w.Write(openId);
                if (open != null) machTable.WriteDelta(w, open, ref rp.OpenLast);
                simTable.WriteDelta(w, Sim, ref rp.SimLast);
                // areas: power, light, environment, fire and air alarms; broken lights
                string areas = AreaString();
                bool aCh = areas != rp.AreasLast;
                w.Write(aCh);
                if (aCh) { rp.AreasLast = areas; w.Write(areas); }
                // animals and slimes, rideable vehicles, anomalies
                w.Write(Sim.Creatures.Count);
                HashSet<int> liveC = new HashSet<int>();
                foreach (Creature cr in Sim.Creatures)
                {
                    liveC.Add(cr.Id);
                    object[] last;
                    rp.CreatureLast.TryGetValue(cr.Id, out last);
                    w.Write(cr.Id); w.Write(cr.Kind ?? "");
                    creatureTable.WriteDelta(w, cr, ref last);
                    rp.CreatureLast[cr.Id] = last;
                }
                List<int> goneC = new List<int>();
                foreach (int id in rp.CreatureLast.Keys) if (!liveC.Contains(id)) goneC.Add(id);
                foreach (int id in goneC) rp.CreatureLast.Remove(id);
                w.Write(Sim.VehicleList.Count);
                foreach (Vehicle v in Sim.VehicleList) { NetIO.WriteVec(w, v.Pos); w.Write(v.Dir); w.Write(v.Rider != null ? v.Rider.Id : 0); w.Write(v.Charge); }
                w.Write(Sim.Anomalies.Count);
                foreach (Anomaly an in Sim.Anomalies) { w.Write(an.Kind); w.Write(an.Cell.x); w.Write(an.Cell.y); w.Write(an.Freq); w.Write(an.Code); w.Write(an.Announced); NetIO.WriteStr(w, an.AreaName); w.Write(an.DeathTime); }
                // the bosses' marked tiles and the goliaths' tentacles (drawn by CreatureView)
                w.Write(Sim.BossHazards.Count);
                foreach (BossHazard bh in Sim.BossHazards) { NetIO.WriteVec(w, bh.Pos); w.Write(bh.Kind ?? ""); w.Write(bh.Delay); w.Write(bh.Total); w.Write(bh.Radius); }
                w.Write(Sim.Tendrils.Count);
                foreach (Tendril td in Sim.Tendrils) { w.Write(td.Id); NetIO.WriteVec(w, td.Pos); w.Write(td.Dead); w.Write(td.Hurt); w.Write(td.CollapseTimer); }
                w.Write(Sim.Tentacles.Count);
                foreach (Tentacle tn in Sim.Tentacles) { NetIO.WriteVec(w, tn.Pos); w.Write(tn.Stage); w.Write(tn.Timer); }
            }
            rp.Peer.Send(NetIO.End(w, ms));
        }

        string AreaString()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int n = Sim.Map.File.areas.Length;
            for (int a = 0; a < n; a++)
            {
                int f = (Sim.AreaPowered(a) ? 1 : 0) | (Sim.LightPowered(a) ? 2 : 0) | (Sim.EnvPowered(a) ? 4 : 0)
                      | (Sim.AreaFire != null && a < Sim.AreaFire.Length && Sim.AreaFire[a] ? 8 : 0) | (Sim.AreaInAlarm(a) ? 16 : 0);
                sb.Append((char)('A' + f));
            }
            sb.Append('|');
            foreach (LightSource l in Sim.Lights) sb.Append(l.Broken ? '1' : '0');
            return sb.ToString();
        }

        static long MachKey(Machine m)
        {
            unchecked
            {
                long h = (m.On ? 1 : 0) | (m.Opened ? 2 : 0) | (m.Broken ? 4 : 0) | (m.Locked ? 8 : 0) | (m.Active > 0f ? 16 : 0);
                h = h * 31 + Mathf.RoundToInt(m.Charge); h = h * 31 + Mathf.RoundToInt(m.Target); h = h * 31 + m.AlarmMode; h = h * 31 + m.Danger;
                h = h * 31 + (m.Occupant != null ? m.Occupant.Id : 0); h = h * 31 + Mathf.RoundToInt(m.Timer * 2f);
                return h;
            }
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>Changes to the map since the client's copy: turfs, objects (new, moved, removed), new machines.</summary>
        void NetSendMap(RemotePlayer rp)
        {
            StationFile f = Sim.Map.File;
            List<int> turfs = new List<int>();
            for (int i = 0; i < f.turfKind.Length; i++)
                if (f.turfKind[i] != rp.TurfKind[i] || f.turfSprite[i] != rp.TurfSprite[i]) { rp.TurfKind[i] = f.turfKind[i]; rp.TurfSprite[i] = f.turfSprite[i]; turfs.Add(i); }
            List<int> newObjs = new List<int>();
            for (int k = rp.Objects; k < f.objects.Length; k++) newObjs.Add(k);
            if (rp.ObjLast.Length < f.objects.Length) { long[] n = new long[f.objects.Length]; Array.Copy(rp.ObjLast, n, rp.ObjLast.Length); for (int k = rp.ObjLast.Length; k < n.Length; k++) n[k] = long.MinValue; rp.ObjLast = n; }
            List<int> objCh = new List<int>();
            for (int k = 0; k < f.objects.Length; k++)
            {
                if (k >= rp.Objects) { rp.ObjLast[k] = ObjKey(f.objects[k], Sim.Map.Removed[k]); continue; }
                long key = ObjKey(f.objects[k], Sim.Map.Removed[k]);
                if (key != rp.ObjLast[k]) { rp.ObjLast[k] = key; objCh.Add(k); }
            }
            List<Machine> newMach = new List<Machine>();
            for (int i = rp.Machines; i < Sim.Machines.Count; i++) newMach.Add(Sim.Machines[i]);
            if (turfs.Count == 0 && newObjs.Count == 0 && objCh.Count == 0 && newMach.Count == 0 && rp.Ready) return;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Map, out ms);
            w.Write(turfs.Count);
            foreach (int i in turfs) { w.Write(i); w.Write(f.turfKind[i]); w.Write(f.turfSprite[i]); }
            w.Write(newObjs.Count);
            foreach (int k in newObjs) { w.Write(JsonUtility.ToJson(f.objects[k])); w.Write(Sim.Map.Removed[k]); }
            rp.Objects = f.objects.Length;
            w.Write(objCh.Count);
            foreach (int k in objCh)
            {
                StationObject o = f.objects[k];
                w.Write(k); w.Write(o.x); w.Write(o.y); w.Write(o.s); w.Write(o.px); w.Write(o.py); w.Write(o.dense); w.Write(o.dir); w.Write(Sim.Map.Removed[k]);
            }
            w.Write(newMach.Count);
            foreach (Machine m in newMach) { w.Write(m.Id); w.Write(JsonUtility.ToJson(m.Info)); }
            rp.Machines = Sim.Machines.Count;
            rp.Peer.Send(NetIO.End(w, ms));
        }

        /// <summary>The air around the player: gases, temperature, fire and which tiles are space or walled.</summary>
        void NetSendAir(RemotePlayer rp)
        {
            if (rp.Crew == null) return;
            const int RW = 25, RH = 17;
            Int2 c = rp.Crew.Cell;
            int x0 = Mathf.Max(0, c.x - RW), y0 = Mathf.Max(0, c.y - RH), x1 = Mathf.Min(Sim.Map.Width - 1, c.x + RW), y1 = Mathf.Min(Sim.Map.Height - 1, c.y + RH);
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Air, out ms);
            w.Write(x0); w.Write(y0); w.Write(x1); w.Write(y1);
            AtmosGrid a = Sim.Atmos;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = Sim.Map.Index(x, y);
                    byte fl = (byte)((a.IsSpace(i) ? 1 : 0) | (a.IsBlocked(i) ? 2 : 0) | (a.Fire[i] > 0f ? 4 : 0));
                    w.Write(fl);
                    if ((fl & 3) != 0) continue;
                    w.Write(a.O2[i]); w.Write(a.N2[i]); w.Write(a.CO2[i]); w.Write(a.Plasma[i]); w.Write(a.N2O[i]); w.Write(a.H2O[i]); w.Write(a.Trit[i]); w.Write(a.Temp[i]);
                    if ((fl & 4) != 0) { w.Write(a.Fire[i]); w.Write(a.FireTemp_[i]); }
                }
            rp.Peer.Send(NetIO.End(w, ms));
        }

        // ------------------------------------------------------------ client

        internal void RequestGear(CrewMember target, string slot, ItemEntity item, bool equip = false)
        {
            if (netServer == null) return;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Gear, out ms);
            w.Write(target.Id); w.Write(item.Id); w.Write(slot); w.Write(equip);
            netServer.Send(NetIO.End(w, ms));
        }

        internal void RequestPlacement(ItemEntity sheet, CraftRecipe recipe, Int2 cell)
        {
            if (netServer == null) return;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.BuildAt, out ms);
            w.Write(sheet.Id); w.Write(recipe.Result); w.Write(cell.x); w.Write(cell.y);
            netServer.Send(NetIO.End(w, ms));
        }

        public void NetSendChat(string text)
        {
            if (netServer == null) return;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Chat, out ms);
            w.Write(text);
            netServer.Send(NetIO.End(w, ms));
        }

        public void NetSendGui(GuiEvt e, StationUI ui)
        {
            if (netServer == null || !clientWelcomed) return;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Gui, out ms);
            w.Write((int)e.Type); NetIO.WriteVec(w, e.Pos); NetIO.WriteVec(w, e.Delta); w.Write(e.Button); w.Write(e.Clicks); w.Write((int)e.Mods);
            w.Write(e.Scale); w.Write(e.W); w.Write(e.H);
            List<KeyValuePair<string, string>> strs = new List<KeyValuePair<string, string>>();
            foreach (FieldTable.F f in uiTable.Fields) strs.Add(new KeyValuePair<string, string>(f.Info.Name, (string)f.Info.GetValue(ui)));
            w.Write(strs.Count);
            foreach (KeyValuePair<string, string> kv in strs) { w.Write(kv.Key); NetIO.WriteStr(w, kv.Value); }
            netServer.Send(NetIO.End(w, ms));
        }

        /// <summary>The client's own frame: collect this frame's input for the host (it already ran here).</summary>
        void NetClientFrame(float dt, bool blocked)
        {
            if (netServer == null || !clientWelcomed || Sim.Player == null) return;
            VirtualInput v = clientFrame;
            v.Held.Clear(); v.HeldActions.Clear();
            if (!blocked)
            {
                foreach (KeyCode k in AllKeys)
                {
                    if (Input.GetKey(k)) v.Held.Add((int)k);
                    if (Input.GetKeyDown(k)) { v.Down.Add((int)k); clientFrameDirty = true; }
                    if (Input.GetKeyUp(k)) { v.Up.Add((int)k); clientFrameDirty = true; }
                }
                foreach (string a in Keybinds.Actions) { if (Keybinds.Down(a)) { v.Actions.Add(a); clientFrameDirty = true; } if (Keybinds.Held(a)) v.HeldActions.Add(a); }
            }
            if (demoHold != null) v.HeldActions.Add(demoHold);
            bool over = UI.PointerOverUI;
            for (int i = 0; i < 3; i++)
            {
                v.Mouse[i] = Input.GetMouseButton(i);
                if (Input.GetMouseButtonDown(i) || Input.GetMouseButtonUp(i)) clientFrameDirty = true;
                if (Input.GetMouseButtonDown(i)) v.MouseDown[i] = true;
            }
            v.World = MouseWorld();
            v.Screen = Input.mousePosition;
            v.OverUI = over || blocked;
            v.Mods = Keybinds.CurrentMods();
            sendTimer -= dt;
            if (!clientFrameDirty && sendTimer > 0f) return;
            sendTimer = 0.05f;
            clientFrameDirty = false;
            SendInput(v);
            v.ClearEdges();
        }

        string demoHold;

        /// <summary>Self-test: hold a movement direction (null releases it).</summary>
        public void NetDemoHold(string dir) { demoHold = dir; }

        /// <summary>Self-test: a click at a world position, sent to the host as this frame's input.</summary>
        public void NetDemoClick(Vector2 world, int button)
        {
            if (netServer == null) return;
            VirtualInput v = new VirtualInput();
            v.MouseDown[button] = true;
            v.World = world;
            SendInput(v);
            SendInput(new VirtualInput { World = world });
        }

        void SendInput(VirtualInput input)
        {
            if (netServer == null || !netServer.Alive || Phase != GamePhase.Playing || Sim?.Player == null) return;
            input.Sequence = ++nextInput;
            predictedInput.Enqueue((input.Sequence, Sim.Player.Position - predictionBias));
            if (predictedInput.Count > 256) predictedInput.Dequeue();
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Input, out ms);
            WriteInput(w, input);
            netServer.Send(NetIO.End(w, ms));
        }

        static KeyCode[] allKeys;
        static KeyCode[] AllKeys
        {
            get
            {
                if (allKeys == null)
                {
                    List<KeyCode> l = new List<KeyCode>();
                    foreach (KeyCode k in Enum.GetValues(typeof(KeyCode))) if (k != KeyCode.None && (int)k < (int)KeyCode.Mouse0) l.Add(k);
                    allKeys = l.ToArray();
                }
                return allKeys;
            }
        }

        readonly Dictionary<int, object[]> clientCrewVals = new Dictionary<int, object[]>();
        object[] clientSimVals, clientOpenVals;

        void NetClientReceive()
        {
            if (netServer == null) return;
            byte[] b;
            int guard = 0;
            // a frame spends at most ~60 ms on the host's messages (the rest wait for the next frame), so applying a
            // heavy snapshot never freezes the window; a slow message is logged with its kind
            System.Diagnostics.Stopwatch frameWatch = System.Diagnostics.Stopwatch.StartNew();
            if (joinSteps != null)
            {
                try
                {
                    while (joinSteps.MoveNext())
                        if (frameWatch.ElapsedMilliseconds >= 8) return;
                    joinSteps = null;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    NetClientFailed("Ошибка загрузки станции: " + e.Message);
                    return;
                }
            }
            while (joinSteps == null && netServer != null && guard++ < 200 && (guard == 1 || frameWatch.ElapsedMilliseconds < 60) && netServer.TryReceive(out b))
            {
                long msgStart = frameWatch.ElapsedMilliseconds;
                try
                {
                    NetClientMessage(b);
                    long took = frameWatch.ElapsedMilliseconds - msgStart;
                    if (took > 250 && slowMsgLogs++ < 40) Debug.LogWarning("STARFORGE NET slow message " + (b.Length > 0 ? b[0] : -1) + " (" + b.Length + " bytes): " + took + " ms");
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    NetClientFailed("Ошибка синхронизации с хостом: " + e.Message);
                    return;
                }
            }
            if (netServer == null) return;
            if (!netServer.Alive) { NetClientFailed("Связь с хостом потеряна: " + netServer.Error); return; }
            float now = Time.realtimeSinceStartup;
            if (Phase == GamePhase.Loading && now > joinDeadline)
            {
                NetClientFailed("Хост не передал начальное состояние смены вовремя.");
                return;
            }
            if (Phase == GamePhase.Playing && now >= nextPingAt)
            {
                nextPingAt = now + 2f;
                MemoryStream ms;
                BinaryWriter w = NetIO.Begin(NetMsg.Ping, out ms);
                w.Write(now);
                netServer.Send(NetIO.End(w, ms));
            }
        }

        int slowMsgLogs;

        void NetClientFailed(string error)
        {
            NetShutdown();
            QuitToMenu();
            LoadError = NetStatus = error;
        }

        void NetClientMessage(byte[] b)
        {
            BinaryReader r = new BinaryReader(new MemoryStream(b));
            byte kind = r.ReadByte();
            switch (kind)
            {
                case NetMsg.Refuse:
                    {
                        string why = r.ReadString();
                        NetClientFailed("Хост отказал: " + why);
                        return;
                    }
                case NetMsg.Pong:
                    float sample = Mathf.Max(0f, (Time.realtimeSinceStartup - r.ReadSingle()) * 1000f);
                    rttMs = rttMs > 0f ? Mathf.Lerp(rttMs, sample, 0.3f) : sample;
                    NetStatus = "Подключено к хосту · " + Mathf.RoundToInt(rttMs) + " мс";
                    return;
                case NetMsg.Welcome: NetClientWelcome(r); return;
                case NetMsg.Snap: if (clientWelcomed) NetClientSnap(r); return;
                case NetMsg.Map: if (clientWelcomed) NetClientMap(r); return;
                case NetMsg.Air: if (clientWelcomed) NetClientAir(r); return;
                case NetMsg.ChatOut:
                    {
                        ChatMessage m = new ChatMessage();
                        m.Time = NetIO.ReadStr(r); m.Channel = NetIO.ReadStr(r); m.Color = NetIO.ReadColor(r); m.Speaker = NetIO.ReadStr(r); m.Job = NetIO.ReadStr(r);
                        m.Text = NetIO.ReadStr(r); m.Local = r.ReadBoolean(); m.System = r.ReadBoolean(); m.Verb = NetIO.ReadStr(r); m.Language = NetIO.ReadStr(r); m.ForCrew = r.ReadInt32();
                        m.HasOrigin = r.ReadBoolean(); m.Origin = NetIO.ReadVec(r); m.HearingRange = r.ReadSingle(); m.SpeakerId = r.ReadInt32();
                        m.Effect = NetIO.ReadStr(r); m.Head = r.ReadBoolean(); m.Department = NetIO.ReadStr(r); m.JobColor = NetIO.ReadStr(r);
                        if (m.Effect == "") m.Effect = null;
                        if (Sim != null) Sim.Radio.PostNet(m);
                        return;
                    }
                case NetMsg.Sound:
                    {
                        string id = r.ReadString(); Vector2 pos = NetIO.ReadVec(r);
                        if (Sim != null && Sim.Player != null) Sound.PlayAt(id, pos, Sim.Player.Position);
                        return;
                    }
                case NetMsg.Effect:
                    {
                        string k = NetIO.ReadStr(r); Vector2 from = NetIO.ReadVec(r), to = NetIO.ReadVec(r); Color col = NetIO.ReadColor(r); float life = r.ReadSingle(); string land = NetIO.ReadStr(r);
                        if (Sim != null) { Sim.EffectNet(k, from, to, col, life); if (Sim.Effects.Count > 0) Sim.Effects[Sim.Effects.Count - 1].Land = land; }
                        return;
                    }
                case NetMsg.Toast: UI.NetToast(r.ReadString()); return;
            }
        }

        System.Collections.IEnumerator joinSteps;

        void NetClientWelcome(BinaryReader r)
        {
            int seed = r.ReadInt32();
            clientCrewId = r.ReadInt32();
            string stationName = r.ReadString();
            string station = r.ReadString();
            if (Array.IndexOf(Stations, station) < 0) throw new IOException("Неизвестная карта: " + station);
            joinSteps = InitializeClient(station, seed, stationName);
        }

        System.Collections.IEnumerator InitializeClient(string station, int seed, string stationName)
        {
            EnsureStation(station);
            yield return null;
            Sim = new StationSim(file, Catalog, seed, true);
            yield return null;
            foreach (var step in Sim.InitializeSystems()) yield return null;
            Sim.MirrorBegin();
            Sim.StationName = stationName;
            HookLocalSound();
            foreach (var step in Renderer.BuildSteps(Sim, atlas)) yield return null;
            SpawnPawns();
            clientCrewVals.Clear();
            clientItems.Clear(); clientInv.Clear(); clientMach.Clear(); clientDoors = null; clientCreatures.Clear();
            clientSimVals = null;
            clientOpenVals = null;
            clientWelcomed = true;
            UI.ToastSink = t => { };   // the host answers with its own messages
            NetStatus = "Ожидание состояния смены…";
            joinDeadline = Time.realtimeSinceStartup + 120f;
            MemoryStream ms;
            BinaryWriter w = NetIO.Begin(NetMsg.Ready, out ms);
            netServer.Send(NetIO.End(w, ms));
            Debug.Log("STARFORGE NET welcome: crew " + clientCrewId + " seed " + seed + " map " + station);
        }

        void NetClientSnap(BinaryReader r)
        {
            Sim.Elapsed = r.ReadSingle();
            Sim.Clock = r.ReadSingle();
            int ack = r.ReadInt32();
            CrewMember me = Sim.Player;
            Vector2 myPos = me != null ? me.Position : Vector2.zero, myVel = me != null ? me.Velocity : Vector2.zero;
            int myFacing = me != null ? me.Facing : 0;
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadInt32();
                bool isNew = r.ReadBoolean();
                if (isNew)
                {
                    // a crew member the client has not seen yet: build its mirror
                    CharacterProfile prof = JsonUtility.FromJson<CharacterProfile>(r.ReadString());
                    string job = r.ReadString();
                    Sim.MirrorCrew(id, prof, Catalog.Job(job));
                }
                object[] vals;
                if (!clientCrewVals.TryGetValue(id, out vals)) { vals = new object[crewTable.Fields.Count]; clientCrewVals[id] = vals; }
                crewTable.ReadDelta(r, vals);
            }
            // items
            int ni = r.ReadInt32();
            for (int i = 0; i < ni; i++)
            {
                int id = r.ReadInt32();
                int len = r.ReadInt32();
                byte[] rec = r.ReadBytes(len);
                clientItems[id] = rec;
                ApplyItem(id, rec);
            }
            int ng = r.ReadInt32();
            for (int i = 0; i < ng; i++) { int gid = r.ReadInt32(); clientItems.Remove(gid); ItemEntity e = Sim.MirrorItemById(gid); if (e != null) Sim.MirrorRemove(e); }
            Sim.MirrorDropLocalItems();
            // crew values (references to items and crew now resolve)
            foreach (CrewMember c in Sim.Crew)
            {
                object[] vals;
                if (clientCrewVals.TryGetValue(c.Id, out vals)) crewTable.Apply(c, vals, Sim);
            }
            if (Sim.Player == null || Sim.Player.Id != clientCrewId)
            {
                Sim.Player = Sim.Crew.Find(x => x.Id == clientCrewId);
                if (Sim.Player != null)
                {
                    Sim.Player.IsPlayer = true;
                    CameraRig.Target = Sim.Player;
                    CameraRig.SnapTo(Sim.Player.Position);
                }
            }
            else if (me != null)
            {
                Vector2 target = me.Position;
                while (ack != 0 && predictedInput.Count > 1 && predictedInput.Peek().seq < ack) predictedInput.Dequeue();
                if (me.CanMove && ack != 0 && predictedInput.Count > 0 && predictedInput.Peek().seq == ack
                    && Vector2.SqrMagnitude(target - myPos) < 64f)
                {
                    // Restore the local movement that occurred after the last input acknowledged by the host.
                    Vector2 ahead = myPos - predictionBias - predictedInput.Peek().pos;
                    Vector2 candidate = target + Vector2.ClampMagnitude(ahead, 6f);
                    if (!Sim.Map.IsSolid(Mathf.FloorToInt(candidate.x), Mathf.FloorToInt(candidate.y)))
                    {
                        me.Position = Vector2.Lerp(myPos, candidate, 0.35f);
                        me.Velocity = myVel;
                        me.Facing = myFacing;
                    }
                }
                predictionBias += me.Position - myPos;
            }
            // inventories
            int nv = r.ReadInt32();
            for (int i = 0; i < nv; i++)
            {
                int cid = r.ReadInt32();
                int h0 = r.ReadInt32(), h1 = r.ReadInt32();
                int wn = r.ReadInt32();
                List<KeyValuePair<string, int>> worn = new List<KeyValuePair<string, int>>();
                for (int k = 0; k < wn; k++) worn.Add(new KeyValuePair<string, int>(r.ReadString(), r.ReadInt32()));
                int bn = r.ReadInt32(); List<int> bp = new List<int>(); for (int k = 0; k < bn; k++) bp.Add(r.ReadInt32());
                int mn = r.ReadInt32(); List<int> mc = new List<int>(); for (int k = 0; k < mn; k++) mc.Add(r.ReadInt32());
                clientInv[cid] = new InvRec { H0 = h0, H1 = h1, Worn = worn, Bp = bp, Mc = mc };
            }
            foreach (CrewMember c in Sim.Crew)
            {
                InvRec iv;
                if (!clientInv.TryGetValue(c.Id, out iv)) continue;
                c.Hands[0] = Sim.MirrorItemById(iv.H0); c.Hands[1] = Sim.MirrorItemById(iv.H1);
                c.Worn.Clear();
                foreach (KeyValuePair<string, int> kv in iv.Worn) { ItemEntity e = Sim.MirrorItemById(kv.Value); if (e != null) c.Worn[kv.Key] = e; }
                c.Backpack.Clear(); foreach (int id in iv.Bp) { ItemEntity e = Sim.MirrorItemById(id); if (e != null) c.Backpack.Add(e); }
                c.MechCargo.Clear(); foreach (int id in iv.Mc) { ItemEntity e = Sim.MirrorItemById(id); if (e != null) c.MechCargo.Add(e); }
            }
            // doors
            int nd = r.ReadInt32();
            DoorState[] doors = Sim.Map.Doors;
            if (clientDoors == null || clientDoors.Length != doors.Length) { clientDoors = new byte[doors.Length]; for (int i = 0; i < doors.Length; i++) clientDoors[i] = 255; }
            for (int i = 0; i < nd; i++)
            {
                int k = r.ReadInt32(); byte f = r.ReadByte();
                if (k >= 0 && k < doors.Length) clientDoors[k] = f;
            }
            for (int k = 0; k < doors.Length; k++)
            {
                byte f = clientDoors[k];
                if (f == 255) continue;
                DoorState d = doors[k];
                d.Open = (f & 1) != 0; d.Bolted = (f & 2) != 0; d.Welded = (f & 4) != 0; d.Unpowered = (f & 8) != 0; d.Forced = (f & 16) != 0; d.EmergencyAccess = (f & 32) != 0;
                if ((f & 64) != 0 && d.DeniedFlash <= 0f) d.DeniedFlash = 0.4f;
            }
            bool slowPart = r.ReadBoolean();
            if (slowPart || Time.unscaledTime > clientItemsResync)
            {
                // whatever the client did to items on its own is put back to what the host last said
                clientItemsResync = Time.unscaledTime + 0.5f;
                foreach (KeyValuePair<int, byte[]> kv in clientItems) ApplyItem(kv.Key, kv.Value);
            }
            if (!slowPart) { RebuildContainers(); return; }
            int nm = r.ReadInt32();
            for (int i = 0; i < nm; i++)
            {
                Machine m = Sim.MirrorMachine(r.ReadInt32());
                bool on = r.ReadBoolean(), opened = r.ReadBoolean(), broken = r.ReadBoolean(), locked = r.ReadBoolean();
                float active = r.ReadSingle(), charge = r.ReadSingle(), target = r.ReadSingle();
                int mode = r.ReadInt32(), danger = r.ReadInt32(), occ = r.ReadInt32();
                float timer = r.ReadSingle();
                if (m == null) continue;
                clientMach[m.Id] = new MachRec { On = on, Opened = opened, Broken = broken, Locked = locked, Active = active, Charge = charge, Target = target, Mode = mode, Danger = danger, Occ = occ, Timer = timer };
            }
            foreach (KeyValuePair<int, MachRec> kv in clientMach)
            {
                Machine m = Sim.MirrorMachine(kv.Key);
                if (m == null) continue;
                MachRec v = kv.Value;
                m.On = v.On; m.Opened = v.Opened; m.Broken = v.Broken; m.Locked = v.Locked; m.Active = v.Active; m.Charge = v.Charge; m.Target = v.Target;
                m.AlarmMode = v.Mode; m.Danger = v.Danger; int occ = v.Occ; m.Occupant = occ != 0 ? Sim.Crew.Find(x => x.Id == occ) : null; m.Timer = v.Timer;
            }
            int openId = r.ReadInt32();
            if (openId != 0)
            {
                Machine open = Sim.MirrorMachine(openId);
                if (clientOpenVals == null || clientOpenVals.Length != machTable.Fields.Count || lastOpenId != openId) { clientOpenVals = new object[machTable.Fields.Count]; lastOpenId = openId; }
                machTable.ReadDelta(r, clientOpenVals);
                if (open != null) machTable.Apply(open, clientOpenVals, Sim);
            }
            if (clientSimVals == null) clientSimVals = new object[simTable.Fields.Count];
            simTable.ReadDelta(r, clientSimVals);
            simTable.Apply(Sim, clientSimVals, Sim);
            if (r.ReadBoolean()) ApplyAreas(r.ReadString());
            int ncr = r.ReadInt32();
            HashSet<int> liveC = new HashSet<int>();
            for (int i = 0; i < ncr; i++)
            {
                int id = r.ReadInt32(); string kind = r.ReadString();
                liveC.Add(id);
                object[] vals;
                if (!clientCreatures.TryGetValue(id, out vals)) { vals = new object[creatureTable.Fields.Count]; clientCreatures[id] = vals; }
                creatureTable.ReadDelta(r, vals);
                Creature cr = Sim.Creatures.Find(x => x.Id == id);
                if (cr == null) { cr = new Creature { Id = id, Kind = kind }; Sim.Creatures.Add(cr); }
                creatureTable.Apply(cr, vals, Sim);
            }
            Sim.Creatures.RemoveAll(x => !liveC.Contains(x.Id));
            int nveh = r.ReadInt32();
            for (int i = 0; i < nveh; i++)
            {
                Vector2 pos = NetIO.ReadVec(r); int dir = r.ReadInt32(), rider = r.ReadInt32(); float ch = r.ReadSingle();
                if (i >= Sim.VehicleList.Count) continue;
                Vehicle v = Sim.VehicleList[i];
                v.Pos = pos; v.Dir = dir; v.Rider = rider != 0 ? Sim.Crew.Find(x => x.Id == rider) : null; v.Charge = ch;
            }
            int nan = r.ReadInt32();
            Sim.Anomalies.Clear();
            for (int i = 0; i < nan; i++)
            {
                Anomaly an = new Anomaly { Kind = r.ReadString(), Cell = new Int2(r.ReadInt32(), r.ReadInt32()), Freq = r.ReadInt32(), Code = r.ReadInt32(), Announced = r.ReadBoolean(), AreaName = NetIO.ReadStr(r), DeathTime = r.ReadSingle() };
                Sim.Anomalies.Add(an);
            }
            int nbh = r.ReadInt32();
            Sim.BossHazards.Clear();
            for (int i = 0; i < nbh; i++) Sim.BossHazards.Add(new BossHazard { Pos = NetIO.ReadVec(r), Kind = r.ReadString(), Delay = r.ReadSingle(), Total = r.ReadSingle(), Radius = r.ReadSingle() });
            int ntd = r.ReadInt32();
            Sim.Tendrils.Clear();
            for (int i = 0; i < ntd; i++) Sim.Tendrils.Add(new Tendril { Id = r.ReadInt32(), Pos = NetIO.ReadVec(r), Dead = r.ReadBoolean(), Hurt = r.ReadSingle(), CollapseTimer = r.ReadSingle() });
            int ntn = r.ReadInt32();
            Sim.Tentacles.Clear();
            for (int i = 0; i < ntn; i++) Sim.Tentacles.Add(new Tentacle { Pos = NetIO.ReadVec(r), Stage = r.ReadInt32(), Timer = r.ReadSingle() });
            RebuildContainers();
            if (Phase == GamePhase.Loading && Sim.Player != null)
            {
                Phase = GamePhase.Playing;
                Sound.InMenu = false;
                NetStatus = "Подключено к хосту.";
                Debug.Log("STARFORGE NET initial state applied: crew " + Sim.Player.Id);
            }
        }

        readonly Dictionary<int, object[]> clientCreatures = new Dictionary<int, object[]>();

        int lastOpenId;
        class InvRec { public int H0, H1; public List<KeyValuePair<string, int>> Worn; public List<int> Bp, Mc; }
        class MachRec { public bool On, Opened, Broken, Locked; public float Active, Charge, Target, Timer; public int Mode, Danger, Occ; }
        readonly Dictionary<int, byte[]> clientItems = new Dictionary<int, byte[]>();
        readonly Dictionary<int, InvRec> clientInv = new Dictionary<int, InvRec>();
        readonly Dictionary<int, MachRec> clientMach = new Dictionary<int, MachRec>();
        byte[] clientDoors;
        float clientItemsResync;

        void ApplyItem(int id, byte[] rec)
        {
            BinaryReader r = new BinaryReader(new MemoryStream(rec));
            string type = r.ReadString();
            ItemDef def = Sim.Content.Item(type) ?? Sim.Content.ItemLike(type);
            if (def == null) return;
            ItemEntity e = Sim.MirrorItem(id, def);
            bool floor = r.ReadBoolean();
            Vector2 pos = floor ? NetIO.ReadVec(r) : e.Pos;
            int holder = r.ReadInt32(), cont = r.ReadInt32(), inItem = r.ReadInt32();
            e.Holder = holder != 0 ? Sim.Crew.Find(x => x.Id == holder) : null;
            e.Container = cont != 0 ? Sim.MirrorMachine(cont) : null;
            e.InItem = inItem != 0 ? Sim.MirrorItemById(inItem) : null;
            if (e.InItem == null && inItem != 0) pendingInItem[e] = inItem;
            if (e.Holder != null) pos = e.Holder.Position;
            else if (e.Container != null) pos = e.Container.Center;
            Sim.MirrorPlace(e, pos, floor);
            e.Amount = r.ReadInt32(); e.On = r.ReadBoolean(); e.Mode = r.ReadInt32(); e.Rounds = r.ReadInt32(); e.HasMag = r.ReadBoolean(); e.Charge = r.ReadSingle();
            e.Rolled = r.ReadBoolean(); e.Bloody = r.ReadBoolean(); e.Papers = r.ReadInt32(); e.Uses = r.ReadInt32(); e.SigFreq = r.ReadInt32(); e.SigCode = r.ReadInt32(); e.MiningPoints = r.ReadInt32();
            e.Label = NetIO.ReadStr(r); e.Text = NetIO.ReadStr(r); e.Registered = NetIO.ReadStr(r); e.Assignment = NetIO.ReadStr(r);
            int ns = r.ReadInt32();
            if (ns > 0) { e.Stamps = new List<string>(); for (int i = 0; i < ns; i++) e.Stamps.Add(r.ReadString()); } else e.Stamps = null;
            int na = r.ReadInt32();
            if (na >= 0) { int[] acc = new int[na]; for (int i = 0; i < na; i++) acc[i] = r.ReadInt32(); e.Access = new AccessSet(acc); } else e.Access = null;
            int nr = r.ReadInt32();
            if (nr < 0) e.Chem = null;
            else
            {
                float vol = r.ReadSingle(), temp = r.ReadSingle();
                if (e.Chem == null) e.Chem = new ReagentHolder(vol);
                e.Chem.Volume = vol; e.Chem.Temperature = temp;
                e.Chem.List.Clear();
                for (int i = 0; i < nr; i++) e.Chem.List.Add(new ReagentAmount { id = r.ReadString(), amount = r.ReadSingle() });
            }
        }

        readonly Dictionary<ItemEntity, int> pendingInItem = new Dictionary<ItemEntity, int>();

        /// <summary>Closets' and storage items' contents from the items' own records.</summary>
        void RebuildContainers()
        {
            foreach (KeyValuePair<ItemEntity, int> kv in pendingInItem) kv.Key.InItem = Sim.MirrorItemById(kv.Value);
            pendingInItem.Clear();
            foreach (Machine m in Sim.Machines) m.Contents.Clear();
            foreach (ItemEntity e in Sim.Items) e.Contents.Clear();
            foreach (ItemEntity e in Sim.Items)
            {
                if (e.Container != null) e.Container.Contents.Add(e);
                if (e.InItem != null) e.InItem.Contents.Add(e);
            }
        }

        void ApplyAreas(string s)
        {
            int bar = s.IndexOf('|');
            int n = Sim.Map.File.areas.Length;
            for (int a = 0; a < n && a < bar; a++)
            {
                int f = s[a] - 'A';
                if (Sim.AreaPower != null && a < Sim.AreaPower.Length) Sim.AreaPower[a] = (f & 1) != 0;
                if (Sim.AreaLight != null && a < Sim.AreaLight.Length) Sim.AreaLight[a] = (f & 2) != 0;
                if (Sim.AreaEnv != null && a < Sim.AreaEnv.Length) Sim.AreaEnv[a] = (f & 4) != 0;
                if (Sim.AreaFire != null && a < Sim.AreaFire.Length) Sim.AreaFire[a] = (f & 8) != 0;
                if (Sim.AreaAtmosAlarm != null && a < Sim.AreaAtmosAlarm.Length) Sim.AreaAtmosAlarm[a] = (f & 16) != 0;
            }
            for (int i = 0; i < Sim.Lights.Count && bar + 1 + i < s.Length; i++) Sim.Lights[i].Broken = s[bar + 1 + i] == '1';
        }

        void NetClientMap(BinaryReader r)
        {
            StationFile f = Sim.Map.File;
            // every changed tile is announced once at the end (the first map carries thousands of objects: the planetoid's
            // flora, built things), and new objects go in as one batch, not one array copy each
            HashSet<int> touched = new HashSet<int>();
            int nt = r.ReadInt32();
            for (int k = 0; k < nt; k++)
            {
                int i = r.ReadInt32(), kind = r.ReadInt32(), spr = r.ReadInt32();
                f.turfKind[i] = kind; f.turfSprite[i] = spr;
                Sim.Map.RecomputeCell(i % Sim.Map.Width, i / Sim.Map.Width);
                touched.Add(i);
            }
            int no = r.ReadInt32();
            List<StationObject> added = new List<StationObject>(no);
            List<bool> addedGone = new List<bool>(no);
            for (int k = 0; k < no; k++)
            {
                added.Add(JsonUtility.FromJson<StationObject>(r.ReadString()));
                addedGone.Add(r.ReadBoolean());
            }
            int first = f.objects.Length;
            Sim.Map.AddObjects(added);
            f = Sim.Map.File;
            for (int k = 0; k < added.Count; k++)
            {
                if (addedGone[k]) Sim.Map.RemoveObject(first + k);
                touched.Add(Sim.Map.Index(added[k].x, added[k].y));
            }
            int nc = r.ReadInt32();
            for (int k = 0; k < nc; k++)
            {
                int idx = r.ReadInt32();
                int x = r.ReadInt32(), y = r.ReadInt32(), s = r.ReadInt32();
                float px = r.ReadSingle(), py = r.ReadSingle();
                bool dense = r.ReadBoolean(); int dir = r.ReadInt32(); bool removed = r.ReadBoolean();
                if (idx < 0 || idx >= f.objects.Length) continue;
                StationObject o = f.objects[idx];
                Int2 old = new Int2(o.x, o.y);
                if (o.x != x || o.y != y) { Sim.Map.MoveObject(idx, x, y); Sim.RaiseObjectMoved(idx, old, new Int2(x, y)); }
                o.s = s; o.px = px; o.py = py; o.dir = dir;
                Sim.Map.SetDense(idx, dense);
                if (removed && !Sim.Map.Removed[idx]) Sim.Map.RemoveObject(idx);
                Sim.Map.RecomputeCell(x, y);
                touched.Add(Sim.Map.Index(old.x, old.y));
                touched.Add(Sim.Map.Index(x, y));
            }
            foreach (int i in touched) Sim.RaiseObjectsChanged(new Int2(i % Sim.Map.Width, i / Sim.Map.Width));
            int nm = r.ReadInt32();
            for (int k = 0; k < nm; k++)
            {
                int id = r.ReadInt32();
                StationMachine sm = JsonUtility.FromJson<StationMachine>(r.ReadString());
                if (Sim.MirrorMachine(id) == null) Sim.MirrorAddMachine(sm);
            }
        }

        void NetClientAir(BinaryReader r)
        {
            int x0 = r.ReadInt32(), y0 = r.ReadInt32(), x1 = r.ReadInt32(), y1 = r.ReadInt32();
            AtmosGrid a = Sim.Atmos;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = Sim.Map.Index(x, y);
                    byte fl = r.ReadByte();
                    a.MirrorFlags(i, (fl & 1) != 0, (fl & 2) != 0);
                    if ((fl & 3) != 0) { a.Fire[i] = 0f; continue; }
                    a.O2[i] = r.ReadSingle(); a.N2[i] = r.ReadSingle(); a.CO2[i] = r.ReadSingle(); a.Plasma[i] = r.ReadSingle(); a.N2O[i] = r.ReadSingle(); a.H2O[i] = r.ReadSingle(); a.Trit[i] = r.ReadSingle(); a.Temp[i] = r.ReadSingle();
                    if ((fl & 4) != 0) { a.Fire[i] = r.ReadSingle(); a.FireTemp_[i] = r.ReadSingle(); } else a.Fire[i] = 0f;
                }
        }
    }
}
