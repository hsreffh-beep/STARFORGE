using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Starforge
{
    public enum AlertLevel { Green, Blue, Red }

    /// <summary>
    /// The living station. Pure simulation (no scene objects): runs on a host or in editor tests.
    /// Split into partial files: crew and movement (here), items, machines and power, atmosphere effects,
    /// security, AI objectives and events, social interactions.
    /// </summary>
    public partial class StationSim
    {
        public readonly StationMap Map;
        public readonly Pathfinder Paths;
        public readonly CrewCatalog Catalog;
        public readonly ContentDB Content;
        public readonly RadioSystem Radio = new RadioSystem();
        public readonly DialogueBank Dialogue;
        public readonly ConversationBank Conversations;
        public readonly AtmosGrid Atmos;
        public readonly List<CrewMember> Crew = new List<CrewMember>();
        public CrewMember Player;

        public string StationName;
        /// <summary>Unique navigation ID used by shuttles (the display name can change).</summary>
        public string Frequency;
        public AlertLevel Alert = AlertLevel.Green;
        /// <summary>Station time in seconds since 00:00.</summary>
        public float Clock = 12 * 3600f;
        public float Elapsed;
        public const float ClockScale = 6f;

        public const float PlayerSpeed = 4.2f;
        public const float BotSpeed = 3.3f;
        const float Radius = 0.3f;

        /// <summary>Per-subsystem cost of the last tick in milliseconds (shown in the MC tab).</summary>
        public readonly Dictionary<string, float> Timings = new Dictionary<string, float>();
        /// <summary>Each measured part's time in the last tick it ran (the performance probe's spikes).</summary>
        public readonly Dictionary<string, float> TimingsLast = new Dictionary<string, float>();
        public bool GodMode;
        public bool NoClip;

        readonly System.Random rng;
        int nextId = 1;
        readonly List<Vector2> occupants = new List<Vector2>();
        readonly Stopwatch watch = new Stopwatch();
        float atmosTimer, slowTimer, antagCheck;

        class PendingReply { public CrewMember Bot; public string Channel; public Color Color; public string Text; public float Delay; public string Language; }
        readonly List<PendingReply> pending = new List<PendingReply>();

        public readonly int Seed;
        internal int InitialObjectCount { get; private set; }

        public StationSim(StationFile file, CrewCatalog catalog, int seed) : this(file, catalog, seed, false) { }

        internal StationSim(StationFile file, CrewCatalog catalog, int seed, bool deferInitialization)
        {
            Seed = seed;
            Map = new StationMap(file.CloneForShift());
            foreach (StationObject lo in Map.File.objects) if (lo.kind == "lattice") Map.RecomputeCell(lo.x, lo.y);
            GenerateTerrain();   // Lavaland and the xenoarch cave rolled anew (StationSim.CaveGen)
            Paths = new Pathfinder(Map);
            Catalog = catalog;
            Content = ContentDB.Instance;
            Dialogue = DialogueBank.Load();
            Conversations = ConversationBank.Load();
            rng = new System.Random(seed);
            StationName = file.name;
            Frequency = "NTSS-" + Mathf.Abs(file.name.GetHashCode() % 100000).ToString("00000");
            Atmos = new AtmosGrid(Map.Width, Map.Height);
            if (!deferInitialization)
                foreach (var step in InitializeSystems()) { }
        }

        internal System.Collections.IEnumerable InitializeSystems()
        {
            InitAtmos();
            yield return null;
            InitItems();
            yield return null;
            InitSprayCans();
            InitMachines();
            yield return null;
            AddLustWish();
            InitContainers();
            yield return null;
            InitPower();
            TickPower(0.01f);
            InitPipes();
            yield return null;
            InitXenobio();
            InitBotany();
            InitPools();   // BM pools: water, controllers, drains (StationSim.Pool)
            InitHolodeck();   // BM holodeck: the programs and the station's room
            InitMining();
            yield return null;
            InitVehicles();
            InitFixtures();
            InitInflatables();   // the fire closets' inflatable kits (StationSim.Inflatables)
            InitMailmat();
            InitChemMachines();
            InitTelecomms();   // BM telecomms: the radio goes through the station's machines
            InitPhones();
            InitThermo();
            InitTurbine();
            InitFireAlarms();
            InitAirAlarms();
            InitFlashers();
            InitSmallObjects();
            InitResearch();
            InitShuttles();
            yield return null;
            InitSectors();
            InitFauna();
            InitMedbots();   // two medibots in Medbay Central (StationSim.Medbot)
            InitBots();      // a securitron, a firebot and a cleanbot in their departments (StationSim.Bots)
            InitPlanetoidLife();
            yield return null;   // the planetoid's flora, animals and air (StationSim.Planetoid)
            SeedPlanetRareOres();  // diamond and bluespace veins for the hermits (StationSim.HermitChain)
            SpawnOreVeins();       // WhiteMoon surface ore veins (StationSim.OreVeins)
            SpawnZone();
            yield return null;           // SierraBay12 STALKER anomalies and artefacts on the planetoid (StationSim.Zone)
            SetupHermitShelter();  // cryo bay, ore silo and kit in the hermit's home
            PlaceShieldGenerator(); // the hull shield generator in engineering (StationSim.Shield)
            PlacePointDefense();    // anti-meteor batteries on the hull (StationSim.PointDefense)
            SeedMinePlates();       // chemical mine plates in chemistry (StationSim.ChemMines)
            SeedSorterListers();   // WhiteMoon conveyor sorter listers in cargo (StationSim.Sorters)
            SeedDecay();           // WhiteMoon SSdecay: dirt, blood and rust at round start (StationSim.Decay)
            InitGhostRoles();      // the sleepers ghosts can wake up in (StationSim.GhostRoles)
            InitAshWalkers();
            AddAshWalkerRoles();   // the nests' eggs a ghost can hatch from (StationSim.GhostRoles)
            InitHearths();   // the tribes at the Lavaland nests (StationSim.AshWalkers)
            HookChemistry();
            InitialObjectCount = Map.File.objects.Length;
        }

        public System.Random Rng { get { return rng; } }
        public float Random01 { get { return (float)rng.NextDouble(); } }
        /// <summary>The simulation's own seeded random (never UnityEngine.Random, so a seed replays the same shift).</summary>
        public int RandRange(int lo, int hiExclusive) { return rng.Next(lo, hiExclusive); }
        public float RandRange(float lo, float hi) { return lo + (hi - lo) * Random01; }
        public Vector2 RandInCircle() { float a = Random01 * Mathf.PI * 2f, r = Mathf.Sqrt(Random01); return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r; }

        public string TimeText
        {
            get
            {
                int t = (int)Clock % 86400;
                return (t / 3600).ToString("00") + ":" + (t / 60 % 60).ToString("00");
            }
        }

        public string AlertName
        {
            get { return Alert == AlertLevel.Green ? "ЗЕЛЁНЫЙ" : (Alert == AlertLevel.Blue ? "СИНИЙ" : "КРАСНЫЙ"); }
        }

        // ------------------------------------------------------------ crew

        public int FreeSlots(JobDef job)
        {
            int used = 0;
            foreach (CrewMember c in Crew) if (c.Job == job) used++;
            return Mathf.Max(0, job.slots - used);
        }

        public CrewMember AddMember(CharacterProfile profile, JobDef job, bool isPlayer)
        {
            CrewMember c = new CrewMember();
            c.Id = nextId++;
            c.Profile = profile;
            c.Job = job;
            c.Traits = Personality.Random(rng);
            c.Access = new AccessSet(job != null ? job.access : null);
            c.BloodType = BloodTypes[rng.Next(BloodTypes.Length)];
            c.IsPlayer = isPlayer;
            c.Hunger = Random01 * 30f;
            c.Fatigue = Random01 * 25f;
            c.Boredom = Random01 * 30f;
            c.RadioCooldown = 10f + Random01 * 40f;
            c.MischiefCooldown = 60f + Random01 * 120f;
            c.Credits = 300 + (job != null && job.head ? 400 : 0);
            Int2 spawn = SpawnCell(job);
            c.Position = new Vector2(spawn.x + 0.5f, spawn.y + 0.5f);
            Crew.Add(c);
            if (isPlayer) Player = c;
            GiveStartingKit(c);
            Records(c);
            return c;
        }

        public CrewMember AddCyborg(Vector2 pos, string module)
        {
            JobDef job = new JobDef();
            job.id = "cyborg";
            job.title = "Cyborg";
            job.name = "Киборг";
            BorgModel model = BorgModelById(module);
            job.department = model.Dept;
            job.slots = 99;
            job.access = new[] { 12, 10, 11, 5, 7, 29, 13 };
            CharacterProfile p = new CharacterProfile();
            p.name = "Киборг-" + rng.Next(100, 999);
            p.species = "human";
            p.jobId = "cyborg";
            CrewMember c = AddMember(p, job, false);
            c.IsSilicon = true;
            c.Worn.Clear();
            c.Backpack.Clear();
            c.Access = new AccessSet(job.access);
            c.BodySprite = model.Body;
            c.BorgModel = model.Id;
            c.Position = pos;
            c.Traits.tag = "professional";
            c.Traits.mischief = 0f;
            Transmit(c, "Наука", CrewCatalog.Department("science").Color, "Юнит " + p.name + " активирован. Модель: " + model.Name.ToLower() + ". Ожидаю указаний.");
            return c;
        }

        Int2 SpawnCell(JobDef job)
        {
            List<Int2> spots = job != null ? Map.SpawnsFor(job.title) : null;
            if (spots != null)
            {
                for (int tries = 0; tries < spots.Count * 2; tries++)
                {
                    Int2 s = spots[rng.Next(spots.Count)];
                    if (!Occupied(s)) return s;
                }
                return spots[rng.Next(spots.Count)];
            }
            List<Int2> arrivals = Map.Arrivals.Count > 0 ? Map.Arrivals : Map.Hallway;
            return arrivals[rng.Next(arrivals.Count)];
        }

        bool Occupied(Int2 cell)
        {
            foreach (CrewMember c in Crew) if (c.Cell == cell) return true;
            return false;
        }

        /// <summary>Fills the station with bots by BlueMoon slots: heads first, then core roles, then the rest.</summary>
        public void GenerateCrew(int count)
        {
            List<JobDef> pool = new List<JobDef>();
            foreach (JobDef j in Catalog.Jobs)
            {
                int free = Mathf.Min(FreeSlots(j), j.spawnSlots);
                if (j.id == "assistant") free = Mathf.Min(free, Mathf.Max(2, count / 8));
                for (int k = 0; k < free; k++) pool.Add(j);
            }
            List<JobDef> order = new List<JobDef>();
            foreach (JobDef j in pool) if (j.head && !order.Contains(j)) order.Add(j);
            string[] core = { "officer", "engineer", "scientist", "doctor", "roboticist", "cargo_tech", "cook", "bartender", "janitor",
                              "hydro", "detective", "warden", "chemist", "atmos", "officer", "engineer", "doctor", "mining", "scientist", "officer" };
            foreach (string id in core)
            {
                JobDef j = pool.Find(x => x.id == id);
                if (j != null && FreeAfter(order, j)) order.Add(j);
            }
            while (order.Count < count && pool.Count > 0)
            {
                JobDef j = pool[rng.Next(pool.Count)];
                pool.Remove(j);
                if (FreeAfter(order, j)) order.Add(j);
            }
            for (int i = 0; i < order.Count && i < count; i++)
            {
                CharacterProfile p = CharacterProfile.Random(rng, Catalog);
                p.jobId = order[i].id;
                AddMember(p, order[i], false);
            }
        }

        bool FreeAfter(List<JobDef> planned, JobDef j)
        {
            int n = 0;
            foreach (JobDef x in planned) if (x == j) n++;
            return n < FreeSlots(j);
        }

        // ------------------------------------------------------------ tick

        public void Tick(float dt)
        {
            Elapsed += dt;
            TickDayNight(dt);
            TickInflatables();
            TickCrashes(dt);
            TickBsMiners(dt);
            TickLiquids(dt);
            TickApcArcs(dt);
            TickCme(dt);
            TickMold(dt);
            TickFishing(dt);
            TickCardiac(dt);
            TickShield(dt);
            TickPointDefense(dt);
            TickOreVeins(dt);
            TickSmithy(dt);
            TickZone(dt);
            TickHallucinations(dt);
            TickWeatherFx(dt);
            TickDrift(dt);
            TickLewd(dt);
            TickScram(dt);
            TickSorters(dt);
            TickGunpoints(dt);
            TickAmmoBenches(dt);
            TickChemMines(dt);
            TickHermitGoals(dt);   // the worlds' day and night (StationSim.DayNight)
            if (!antagsRolled && Elapsed > 60f) RollAntags();
            TickBloodsuckers(dt);
            TickMods(dt);
            TickMail(dt);
            TickChemMachines(dt);
            TickIvDrips(dt);
            TickCloning(dt);
            TickMops(dt);
            TickSmoking(dt);
            TickAssemblies(dt);
            TickPhones(dt);
            TickMailRun(dt);
            antagCheck -= dt;
            if (antagCheck <= 0f) { antagCheck = 1f; Measure("Цели антагов", () => { foreach (CrewMember ac in Crew) TickAntagObjectives(ac); }); }
            Clock += dt * ClockScale;
            Measure("Двери", () =>
            {
                occupants.Clear();
                // only someone standing keeps a door open: in BM lying and dead mobs are not dense, the door shuts over them
                foreach (CrewMember c in Crew) if (!c.Lying && c.InMachine == null && c.CarriedBy == null && !c.InTransit) occupants.Add(c.Position);
                foreach (Creature cr in Creatures) if (!cr.Dead) occupants.Add(cr.Position);   // a living creature in the doorway is dense too: the door does not shut on it
                Map.TickDoors(dt, occupants);
            });

            TickFireAlarmCooldowns(dt);
            atmosTimer += dt;
            if (atmosTimer >= 0.5f)   // BM SSair: one cycle every 0.5 s
            {
                atmosTimer = 0f;
                Measure("Атмос", () =>
                {
                    SyncDoorsToAtmos();
                    if (DetectFireAlarms()) SyncDoorsToAtmos();
                    Atmos.Process();
                    TickVents();
                });
                TickSupermatter(0.5f);
            }

            slowTimer += dt;
            bool slow = slowTimer >= 0.5f;
            if (slow) slowTimer = 0f;
            Measure("Машины", () => { TickMachines(dt); TickEmitters(dt); TickKitchen(dt); TickBotany(dt); TickVehicles(dt); TickPaperwork(); });
            if (slow) Measure("Энергия", () => TickPower(0.5f));
            Measure("ИИ", () => { foreach (CrewMember c in Crew.ToArray()) TickCrew(c, dt, slow); });
            TimingsLast["ИИ: тело"] = (float)swBody.Elapsed.TotalMilliseconds; TimingsLast["ИИ: решения"] = (float)swThink.Elapsed.TotalMilliseconds;
            swBody.Reset(); swThink.Reset();
            Measure("Звери", () => TickCreatures(dt));
            if (slow) Measure("СБ", () => TickSecurity(0.5f));
            TickBrigCells(dt);
            TickEffects(dt);
            TickFixtures(dt);
            TickFirelocks(dt);
            TickSlots(dt);
            TickArcades(dt);
            TickTeleporters(dt);
            TickBanks(dt);
            TickBrooms();
            TickRecorders(dt);
            TickEmbeds(dt);
            TickTanks(dt);
            CheckHusks(dt);
            TickEarsAppendix(dt);
            TickDiseases(dt);
            TickExports(dt);
            TickDisposalHolders(dt);
            TickLibrary();
            TickGoals(dt);
            TickSatchels();
            TickStackers(dt);
            TickFryers(dt);
            TickWashers(dt);
            TickRecyclers(dt);
            TickMassDrivers();
            TickTurrets(dt);
            TickDefibMounts();
            TickShieldGens(dt);
            TickSongs(dt);
            TickCryopods(dt);
            TickPlumbing(dt);   // BM plumbing: synthesizers, ductnets (StationSim.Plumbing)
            TickPools(dt);      // BM pools: swimmers, the controllers, the drains
            TickEmag();         // emagged airlocks spring open (StationSim.Emag)
            TickHolodeck();     // holo items taken out derez
            TickSleep(dt);      // BM sleeping: healing, snoring, dreams (StationSim.Dreams)
            TickFoamAndSlips(dt);
            TickGibtonite(dt);
            TickBlasts(dt);    // explosions run out as a wave (StationSim.Chaos)
            TickBurning(dt);   // people on fire
            if (!CrewAiDisabled) TickDuties(dt);   // the bartender's service, the heads' rounds and reports (StationSim.Duties)
            TickMutationsAndRadiation(dt);   // BM radiation and mutation on_life (StationSim.Mutations)
            foreach (CrewMember sc in Crew) if (sc.Stutter > 0f) sc.Stutter = Mathf.Max(0f, sc.Stutter - dt / 2f);   // BM foam and slipping (StationSim.Slipping)   // BM cryogenic storage (StationSim.CryoStorage)   // BM pianos (StationSim.Music)
            TickAnomalies(dt);
            TickTelecomms(dt);
            TickMeteors(dt);
            TickGrenades(dt);
            TickFlashers(dt);
            TickSmallObjects(dt);
            TickDisposals(dt);
            TickComms(dt);
            TickShuttles(dt);
            TickVacuum(dt);
            TickDoorPower(dt);
            TickProjectiles(dt);
            Measure("События", () => TickEvents(dt));

            for (int i = pending.Count - 1; i >= 0; i--)
            {
                PendingReply r = pending[i];
                r.Delay -= dt;
                if (r.Delay > 0f) continue;
                pending.RemoveAt(i);
                if (r.Channel == null) Say(r.Bot, r.Text, r.Language);
                else Transmit(r.Bot, r.Channel, r.Color, r.Text, r.Language);
            }
        }

        void Measure(string name, System.Action a)
        {
            watch.Reset();
            watch.Start();
            a();
            watch.Stop();
            float ms = (float)watch.Elapsed.TotalMilliseconds;
            float prev;
            Timings[name] = Timings.TryGetValue(name, out prev) ? prev * 0.9f + ms * 0.1f : ms;
            TimingsLast[name] = ms;
        }

        void TickCrew(CrewMember c, float dt, bool slow)
        {
            if (c.InTransit) { c.Velocity = Vector2.zero; c.Travelling = false; return; }   // in a shuttle between docks (StationSim.Shuttles)
            if (c.BubbleTimer > 0f) { c.BubbleTimer -= dt; if (c.BubbleTimer <= 0f) c.Bubble = null; }
            if (c.Stun > 0f) c.Stun -= dt * (c.BioNerves == "spliced" ? 2f : 1f);   // bioware nerve splicing: stun_mod 0.5
            swBody.Start();
            TickBody(c, dt);
            if (slow) Environment(c, 0.5f);
            swBody.Stop();
            if (c.Dead) { c.Velocity = Vector2.zero; return; }
            if (c.IsSilicon) { TickBorgUpgrades(c, dt); if (c.BorgLockdown) { c.Velocity = Vector2.zero; c.Travelling = false; return; } }
            if (c.EscortedBy != null) FollowEscort(c, dt);
            if (c.BrigTimer > 0f && CellOf(c) == null)   // cells count down in TickBrigCells
            {
                c.BrigTimer -= dt;
                if (c.BrigTimer <= 0f) Release(c);
            }
            if (c.IsPlayer) return;
            if (CrewAiDisabled) { c.Velocity = Vector2.zero; c.Travelling = false; return; }
            // Carried on someone's shoulders or strapped to a seat, bed or table: no walking off on their own.
            // seated with somewhere to be (an order, a task, a call, fleeing...): stand up first, as the player does by moving
            // (in a bed too, unless it is a patient getting treated)
            if (c.BuckledTo >= 0 && c.CanAct && !c.Cuffed && (c.Obj.FromOrder || c.Obj.Kind == ObjKind.GoTo || c.Obj.Kind == ObjKind.Follow || c.Obj.Kind == ObjKind.Flee
                || c.Obj.Kind == ObjKind.Antag || c.Obj.Kind == ObjKind.Task || c.Obj.Kind == ObjKind.Respond || c.Obj.Kind == ObjKind.Arrest || c.Obj.Kind == ObjKind.Escort
                || c.Obj.Kind == ObjKind.Phone || c.Obj.Kind == ObjKind.Mail || (!c.BuckledLying && c.Obj.Kind == ObjKind.SeekHealing))) Unbuckle(c, null);
            if (c.CarriedBy != null || c.InMachine != null || (c.BuckledTo >= 0 && (c.BuckledLying || (c.Obj.Kind != ObjKind.Eat && c.Obj.Kind != ObjKind.Rest)))) { c.Velocity = Vector2.zero; c.Travelling = false; return; }
            if (c.IsSilicon)
            {
                c.Charge = Mathf.Max(0f, c.Charge - dt * 0.05f);
                c.Integrity = Mathf.Max(0f, c.Integrity - dt * 0.02f);
            }
            else
            {
                c.Hunger = Mathf.Min(100f, c.Hunger + dt * 0.3f);
                c.Fatigue = Mathf.Min(100f, c.Fatigue + dt * 0.2f);
            }
            c.Boredom = Mathf.Clamp(c.Boredom + dt * (c.Activity == CrewActivity.Socializing ? -4f : 0.35f), 0f, 100f);
            c.MoodBonus = Mathf.MoveTowards(c.MoodBonus, 0f, dt * 0.05f);
            c.RadioCooldown -= dt;
            c.MischiefCooldown -= dt;
            if (!c.CanAct) { c.Velocity = Vector2.zero; return; }
            swThink.Start();
            Think(c, dt);
            swThink.Stop();
        }

        readonly System.Diagnostics.Stopwatch swBody = new System.Diagnostics.Stopwatch(), swThink = new System.Diagnostics.Stopwatch(), swOnce = new System.Diagnostics.Stopwatch();

        /// <summary>The air someone at this tile breathes. Under a shut door (shutters over a counter, a firelock that closed
        /// on them) the tile is walled off in our air grid, but in BM it keeps its own air: breathe the best open neighbour.</summary>
        public int BreathCell(Int2 cell)
        {
            int i = Map.Index(cell.x, cell.y);
            if (!Atmos.IsBlocked(i)) return i;
            int best = i;
            float bp = -1f;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if ((dx == 0 && dy == 0) || !Map.InBounds(cell.x + dx, cell.y + dy)) continue;
                    int j = Map.Index(cell.x + dx, cell.y + dy);
                    if (Atmos.IsBlocked(j)) continue;
                    float pj = Atmos.IsSpace(j) ? 0f : Atmos.Pressure(j);
                    if (pj > bp) { bp = pj; best = j; }
                }
            return best;
        }

        /// <summary>BM internals: a breath or gas mask on the face and an oxygen tank anywhere on you (pocket, belt, back, hands).</summary>
        public static bool BreathesInternals(CrewMember c)
        {
            ItemEntity mask;
            if (!c.Worn.TryGetValue("mask", out mask) || mask == null) return false;
            string mt = mask.Def.type;
            if (!mt.Contains("/mask/gas") && !mt.Contains("/mask/breath")) return false;
            foreach (ItemEntity e in c.AllItems()) if (e.Def.type.StartsWith("/obj/item/tank/internals")) return true;
            return false;
        }

        /// <summary>Pressure, oxygen, heat and fire hurt anyone without protection.</summary>
        void Environment(CrewMember c, float dt)
        {
            if (GodMode && c.IsPlayer) { c.Brute = c.Burn = c.Oxy = c.Tox = 0f; return; }
            if (!Map.InBounds(c.Cell.x, c.Cell.y)) return;
            LavaBurn(c, dt);
            int i = BreathCell(c.Cell);
            float p = Atmos.Pressure(i), o2 = Atmos.PartialO2(i), t = Atmos.Temp[i];
            TickBodyTemperature(c, t, dt);                 // BM bodytemperature: heat and cold hurt through it
            bool species = SpeciesEnvironment(c, i, dt);   // plasmamen, robots and others who breathe differently
            if (!c.PressureProof && !species)
            {
                if (p < 20f) c.Brute += 2.5f * dt;
                bool tank = BreathesInternals(c);   // BM internals: a mask on the face and an air tank on you
                if (!c.IsSilicon && o2 < 16f && !tank) c.Oxy += (16f - o2) / 16f * 3f * dt;
                else if (c.Oxy > 0f && !c.Critical) c.Oxy = Mathf.Max(0f, c.Oxy - 1.5f * dt);   // in crit you no longer breathe properly
                if (Atmos.Plasma[i] > 0.5f && !c.IsSilicon && !tank) c.Tox += Atmos.Plasma[i] * 0.05f * dt;
            }
            if (Atmos.Fire[i] > 0f) c.Burn += (c.PressureProof ? 0.5f : 4f) * dt;
            if (c.IsSilicon && c.Integrity <= 0f) return;
            if (!c.Dead && c.Damage >= 200f) Die(c);
        }

        // ------------------------------------------------------------ movement

        /// <summary>Moves along the current path; returns true when the end is reached.</summary>
        bool FollowPath(CrewMember c, float speed, float dt)
        {
            if (c.IsSilicon && c.BorgVtec) speed *= 1.35f;   // BM vtec: speed -1 of the base delay
            if (c.PathIndex >= c.Path.Count) return true;
            Int2 next = c.Path[c.PathIndex];
            // every door on the tile ahead (a firelock under an airlock is two doors on one tile): all of them open
            bool doors = false, passing = true;
            foreach (DoorState door in Map.DoorsOn(next.x, next.y))
            {
                doors = true;
                if (door.Passing) continue;
                passing = false;
                if (!door.Open && door.Firelock && !door.Bolted && CanPryFirelocks(c))
                {
                    // BM try_to_crowbar: the firelock is pried open and held long enough to step through
                    door.Open = true;
                    door.CloseTimer = 2.5f;
                    door.PriedFor = 4f;
                    Sfx("crowbar", new Vector2(next.x + 0.5f, next.y + 0.5f));
                }
                if (!door.Open && !door.Bolted && !door.Welded && !door.ButtonOnly && !door.Unpowered && !door.Public && !c.Access.Allows(door.Info)
                    && c.Obj != null && c.Obj.Task != null && (c.Obj.Task.Kind == TaskKind.SealBreach || c.Obj.Task.Kind == TaskKind.FixAtmos) && !c.IsPlayer)
                {
                    // a breach behind a door this engineer has no access to: hacked open (BM pulse the ID-scan wire)
                    door.Open = true;
                    door.CloseTimer = 2.5f;
                    Sfx("sparks1", new Vector2(next.x + 0.5f, next.y + 0.5f));
                }
                if (!door.Open && (door.Bolted || door.ButtonOnly || door.Unpowered || !(door.Public || ScannerCut(door) || c.Access.Allows(door.Info))))
                {
                    c.Travelling = false;
                    c.DoorWait = 0f;
                    return false;
                }
                door.Open = true;
                door.CloseTimer = Mathf.Max(door.CloseTimer, 1.2f);
            }
            if (doors && !passing && (new Vector2(next.x + 0.5f, next.y + 0.5f) - c.Position).magnitude < 1.05f)
            {
                // wait in front of the doors while they slide open; a door that keeps shutting (an alarm) is given up on
                c.Velocity = Vector2.zero;
                c.DoorWait += dt;
                if (c.DoorWait > 6f) { c.DoorWait = 0f; c.Travelling = false; }
                return false;
            }
            c.DoorWait = 0f;
            Int2 here = c.Cell;
            if ((next != here && !Map.Passable(next.x, next.y, c.Access) && !(doors && passing)) || Map.EdgeBlocked(here.x, here.y, next.x, next.y))
            {
                c.Travelling = false;
                c.Velocity = Vector2.zero;
                return false;
            }
            Vector2 target = new Vector2(next.x + 0.5f, next.y + 0.5f);
            Vector2 delta = target - c.Position;
            float step = speed * dt * (Gravity || Magboots(c) ? 1f : 0.45f) / (c.IsPlayer ? 1f : 1f + Slowdown(c) * 0.5f);
            if (delta.magnitude <= step)
            {
                c.Position = target;
                c.PathIndex++;
            }
            else c.Position += delta.normalized * step;
            c.Velocity = delta.normalized * speed;
            c.SetFacing(delta);
            return c.PathIndex >= c.Path.Count;
        }

        public bool PathTo(CrewMember c, Int2 goal)
        {
            if (!Paths.Find(c.Cell, goal, c.Access, c.Path)) return false;
            c.PathIndex = 0;
            c.Travelling = c.Path.Count > 0;
            return true;
        }

        void FollowEscort(CrewMember c, float dt)
        {
            CrewMember e = c.EscortedBy;
            if (e == null || e.Dead) { c.EscortedBy = null; return; }
            Vector2 behind = e.Position - (e.Velocity.sqrMagnitude > 0.01f ? e.Velocity.normalized * 0.9f : new Vector2(0f, 0.9f));
            Vector2 d = behind - c.Position;
            if (d.magnitude > 0.05f) DragTo(c, c.Position + d * Mathf.Min(1f, dt * 6f));
            c.Velocity = e.Velocity;
            c.SetFacing(e.Position - c.Position);
        }

        /// <summary>Moves someone being pulled or led, but never into a wall, a closed door or across a window.</summary>
        public bool DragTo(CrewMember c, Vector2 to)
        {
            Int2 a = c.Cell, b = new Int2(Mathf.FloorToInt(to.x), Mathf.FloorToInt(to.y));
            if (b != a)
            {
                if (!Map.InBounds(b.x, b.y) || (Map.IsSolid(b.x, b.y) && !Map.IsTable(b.x, b.y)) || Map.EdgeBlocked(a.x, a.y, b.x, b.y)) return false;
                DoorState dr = Map.DoorAt(b.x, b.y);
                if (dr != null && !dr.Open) return false;
            }
            c.Position = to;
            return true;
        }

        /// <summary>Player movement with wall sliding and doors that open for the right ID card.</summary>
        public void MovePlayer(Vector2 input, float dt, System.Action<string> denied) { MoveCrew(Player, input, dt, denied); }

        /// <summary>Walking by a player's input (the local one, or a network client's on the host).</summary>
        public void MoveCrew(CrewMember p, Vector2 input, float dt, System.Action<string> denied)
        {
            if (p == null) return;
            if (p.BuckledTo >= 0 && input.sqrMagnitude > 0.01f && p.CanAct && !p.Cuffed) { Unbuckle(p, null); Notice(p.FirstName + " встаёт.", p); }
            if (p.Vehicle != null)
            {
                // riding: the vehicle moves at its own delay, a wheelchair even without legs; a keyed one needs its key in hand
                if (!p.CanAct) { p.Velocity = Vector2.zero; return; }
                if (input.sqrMagnitude > 0.01f && !HasVehicleKey(p, p.Vehicle))
                {
                    if (denied != null) denied("Нужен ключ от " + p.Vehicle.Def.name + " в руке.");
                    p.Velocity = Vector2.zero;
                    return;
                }
            }
            else if (!p.CanMove || (p.Cuffed && p.EscortedBy != null)) { p.Velocity = Vector2.zero; return; }
            if (input.sqrMagnitude > 1f) input.Normalize();
            if (p.Confused > 0f && input.sqrMagnitude > 0.01f)
            {
                // BM confusion: the step wanders up to 70° off (more the more confused), without the shift's RNG
                float wob = Mathf.Sin(Elapsed * 3.1f + p.Id * 1.7f) * Mathf.Clamp(p.Confused / 20f, 0.25f, 1f) * 70f * Mathf.Deg2Rad;
                input = new Vector2(input.x * Mathf.Cos(wob) - input.y * Mathf.Sin(wob), input.x * Mathf.Sin(wob) + input.y * Mathf.Cos(wob));
            }
            float speed = p.Vehicle != null ? VehicleSpeed(p, p.Vehicle) : PlayerSpeed * (p.Cuffed ? 0.6f : 1f) * (p.BodySprite == "mech_ripley" ? 0.8f : 1f) * (p.Walking ? 0.55f : 1f)
                          * (p.StaminaLoss > 60f ? 0.7f : 1f) * (p.Grabbing != null ? 0.75f : 1f) / (1f + (Slowdown(p) + PullSlowdown(p)) * 0.5f);
            Vector2 vel = input * speed;
            // weightless: the station's gravity is off (magboots hold you to the deck), or you are out in open space
            if ((!Gravity && !Magboots(p)) || OpenSpaceCell(p.Cell.x, p.Cell.y))
            {
                // Weightless: you push off and keep drifting; changing course is slow.
                p.Drift = Vector2.MoveTowards(p.Drift, input * speed * 0.6f, dt * (input.sqrMagnitude > 0f ? 1.6f : 0.05f));
                vel = p.Drift;
            }
            Vector2 move = vel * dt;
            p.Velocity = vel;
            p.SetFacing(input);
            Vector2 pos = p.Position;
            Vector2 nx = new Vector2(pos.x + move.x, pos.y);
            if (NoClip || !Blocked(nx, p, denied)) pos = nx; else p.Drift.x = -p.Drift.x * 0.3f;
            Vector2 ny = new Vector2(pos.x, pos.y + move.y);
            if (NoClip || !Blocked(ny, p, denied)) pos = ny; else p.Drift.y = -p.Drift.y * 0.3f;
            WrapSpace(p, ref pos);
            pos.x = Mathf.Clamp(pos.x, 0.5f, Map.Width - 0.5f);
            pos.y = Mathf.Clamp(pos.y, 0.5f, Map.Height - 0.5f);
            if (pos != p.Position) CheckTrespass(p, pos);
            p.Position = pos;
            NoteSector(p);
        }

        static float DistToCell(Vector2 p, int x, int y)
        {
            float dx = Mathf.Max(x - p.x, 0f, p.x - (x + 1f)), dy = Mathf.Max(y - p.y, 0f, p.y - (y + 1f));
            return Mathf.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Already touching a solid cell (just stepped down from a table, pushed against a closet) and moving away
        /// from it: not a collision. Without this the edge of the body stayed caught on the table you left.
        /// </summary>
        bool Leaving(Vector2 from, Vector2 to, int x, int y)
        {
            float d0 = DistToCell(from, x, y);
            return d0 < Radius && DistToCell(to, x, y) >= d0 - 0.0001f;
        }

        bool Blocked(Vector2 pos, CrewMember who, System.Action<string> denied)
        {
            if (Map.BoxHitsEdge(pos, Radius)) return true;
            int x0 = Mathf.FloorToInt(pos.x - Radius), x1 = Mathf.FloorToInt(pos.x + Radius);
            int y0 = Mathf.FloorToInt(pos.y - Radius), y1 = Mathf.FloorToInt(pos.y + Radius);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (Map.NoWalk(x, y)) return true;   // bluespace outside a shuttle in transit
            Int2 own = who.Cell;
            int dragged = who.PullObj >= 0 ? who.PullObj : who.PullCloset != null ? who.PullCloset.ObjIndex : -1;
            Int2 draggedCell = dragged >= 0 ? new Int2(Map.File.objects[dragged].x, Map.File.objects[dragged].y) : new Int2(-9, -9);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool ownCell = (x == own.x && y == own.y) || (x == draggedCell.x && y == draggedCell.y);   // what you drag never blocks you
                    if (Map.IsSolid(x, y) && !OpenSpaceCell(x, y) && !BrokenWall(x, y) && !ownCell && !(Map.IsTable(x, y) && Map.IsTable(who.Cell.x, who.Cell.y)) && !Leaving(who.Position, pos, x, y)) return true;
                    DoorState d = Map.DoorAt(x, y);
                    if (d == null || d.Passing || ownCell) continue;
                    if (d.Open) { d.CloseTimer = 1.2f; return true; }   // still sliding open
                    if (d.ButtonOnly) { if (denied != null) denied(d.Firelock ? "Пожарная дверь закрыта: открыть можно ломом или сбросом пожарной тревоги." : d.Info.name + ": закрыто, нужна кнопка управления."); return true; }
                    if (d.Unpowered && !d.Bolted && who.BodySprite != "mech_ripley") return true;   // no power: pry it with a crowbar
                    if (!d.Bolted && (d.Public || ScannerCut(d) || who.Access.Allows(d.Info)))
                    {
                        d.Open = true;
                        d.CloseTimer = 1.2f;
                        return true;
                    }
                    if (who.BodySprite == "mech_ripley" && !d.Bolted && !d.ButtonOnly)
                    {
                        // The hydraulic clamp pries an airlock open after a second and a half of pushing.
                        if (Elapsed - d.ForceLast > 0.3f) d.ForceStart = Elapsed;
                        d.ForceLast = Elapsed;
                        if (Elapsed - d.ForceStart > 1.5f) { d.Open = true; d.CloseTimer = 3f; Notice("«Рипли» гидравликой раздвигает створки: " + d.Info.name + ".", who); }
                        else if (denied != null) denied("Зажим вскрывает шлюз…");
                        return true;
                    }
                    DenyAt(d);   // the lights blink red and it buzzes; no message needed
                    return true;
                }
            return false;
        }

        // ------------------------------------------------------------ speech

        public void Say(CrewMember c, string text) { Say(c, text, null); }

        /// <summary>Out loud in a language (null: the bot's pick or the speaker's selected one). The player hears it scrambled
        /// unless they know the language, and the bubble shows what they hear.</summary>
        public void Say(CrewMember c, string text, string lang)
        {
            if (string.IsNullOrEmpty(text) || c.Dead || c.Torpor || VampMuted(c) || c.Mesmerized > 0f) return;
            if (HasTrait(c, "MUTE")) { if (c.IsPlayer) Notice("Вы не можете произнести ни звука."); return; }   // BM TRAIT_MUTE (the Mute mutation)
            if (lang == null) lang = c.IsPlayer ? SpokenLanguage(c) : BotLanguage(c);
            text = SlurSpeech(c, text);
            text = MutationSpeech(c, text);
            text = GagSpeech(c, text);
            LastSpeech = text;
            LastLanguage = lang;
            string heard = c == Player ? text : HeardText(Player, lang, text);
            c.Bubble = heard;
            c.BubbleTimer = 3.5f + heard.Length * 0.04f;
            PushLine(c, heard, false);
            if (c.Handset != null) PhoneRelay(c, text, lang);
            RelayToRadios(c, text);   // radios and intercoms with the microphone on (StationSim.Radios)
            RecordSpeech(c, text);    // tape recorders recording nearby (StationSim.Recorder)
            // Do not decide who hears speech on the host's player position. In multiplayer every client has a
            // different listener position and LOS, so send the source line and let each client filter it locally.
            ChatMessage m = Message(c, null, RadioSystem.LocalColor, text);
            m.Verb = SpeechVerb(c, text);
            if (m.Effect == null && m.Verb == "кричит") m.Effect = "shout";
            m.Language = lang;
            m.HearingRange = 9f;
            Radio.Post(m);
        }

        public void Transmit(CrewMember c, string channel, Color color, string text) { Transmit(c, channel, color, text, null); }

        public void Transmit(CrewMember c, string channel, Color color, string text, string lang)
        {
            if (string.IsNullOrEmpty(text) || c.Dead) return;
            if (lang == null) lang = SpokenLanguage(c);
            text = GagSpeech(c, text);
            LastSpeech = text;
            LastLanguage = lang;
            string heard = c == Player ? text : HeardText(Player, lang, text);
            bool radioCompressed = false;
            if (HasTelecomms && channel != null)
            {
                // BM telecomms: receiver, hub, bus, processor, server, broadcaster — or the words go nowhere
                TcommsSignal s = TcommsSend(ChannelFrequency(channel), c.Position, VisibleName(c) + " (" + c.JobName + "): " + text);
                StationSector here = Player != null ? (SectorAt(Player.Position) ?? StationSectorOf()) : null;
                if (!s.Done || (here != null && !s.Levels.Contains(here)))
                {
                    if (c == Player && Elapsed - lastRadioStatic > 15f)
                    {
                        lastRadioStatic = Elapsed;
                        Notice("Гарнитура шипит: сигнал не проходит — телекоммуникации станции не отвечают.");
                    }
                    return;
                }
                if (s.Compression > 0f) { heard = Gibberish(heard, s.Compression + 40f); radioCompressed = true; }   // no processor on the way
            }
            ChatMessage m = Message(c, channel, color, heard);
            m.Language = LanguageTag(Player, lang);
            if (radioCompressed) m.Effect = "static";
            Radio.Post(m);
        }

        float lastRadioStatic = -99f;

        public void TransmitDept(CrewMember c, string text)
        {
            Color color;
            string channel = RadioSystem.ChannelOf(c.Department, out color);
            Transmit(c, channel, color, text);
        }

        public void Announce(string text)
        {
            ChatMessage m = new ChatMessage();
            m.Time = TimeText;
            m.Channel = "Объявление";
            m.Color = RadioSystem.SystemColor;
            m.Speaker = StationName;
            m.Text = text;
            m.System = true;
            Radio.Post(m);
            News.Add(TimeText + " — " + text);
            if (News.Count > 40) News.RemoveAt(0);
        }

        public void Notice(string text)
        {
            ChatMessage m = new ChatMessage();
            m.Time = TimeText;
            m.Channel = "Система";
            m.Color = new Color(0.6f, 0.75f, 0.85f);
            m.Speaker = "";
            m.Text = text;
            m.System = true;
            m.ForCrew = Player != null ? Player.Id : 0;   // in a network game, the player whose action it answers
            Radio.Post(m);
        }

        ChatMessage Message(CrewMember c, string channel, Color color, string text)
        {
            ChatMessage m = new ChatMessage();
            m.Time = TimeText;
            m.Channel = channel;
            m.Color = color;
            m.Speaker = VisibleName(c);
            m.Job = c.JobName;
            m.Text = text;
            m.Local = channel == null;
            m.HasOrigin = true;
            m.Origin = c.Position;
            m.HearingRange = 9f;
            m.SpeakerId = c.Id;
            m.Effect = SpeechEffect(c);
            m.Department = c.Department;
            m.Head = c.Job != null && c.Job.head;
            m.JobColor = c.Job != null ? c.Job.color : null;
            return m;
        }

        void Reply(CrewMember bot, string channel, Color color, string text, float delay)
        {
            if (string.IsNullOrEmpty(text)) return;
            PendingReply pr = new PendingReply();
            pr.Bot = bot;
            pr.Channel = channel;
            pr.Color = color;
            pr.Text = text;
            pr.Delay = delay;
            pending.Add(pr);
        }

        /// <summary>Player typed a line: route it and let nearby or named bots answer.</summary>
        public void PlayerSpeaks(string input)
        {
            if (Player == null || string.IsNullOrEmpty(input.Trim())) return;
            string trimmed = input.Trim();
            if (TryLewdCommand(Player, trimmed)) return;
            // BM: "*" or "me" — an emote, "#" — a whisper.
            if (trimmed.StartsWith("*") || trimmed.ToLowerInvariant().StartsWith("me ")) { Emote(Player, trimmed.StartsWith("*") ? trimmed.Substring(1).Trim() : trimmed.Substring(3).Trim()); return; }
            if (trimmed.StartsWith("#")) { Whisper(Player, trimmed.Substring(1).Trim()); return; }
            string text;
            Color color;
            string channel = RadioSystem.ParseChannel(input, out text, out color);
            // BM: the radio prefix first, then ",x" for the language
            string lang = ParseLanguage(Player, ref text) ?? SpokenLanguage(Player);
            if (string.IsNullOrEmpty(text)) return;
            if (channel == null) Say(Player, text, lang);
            else Transmit(Player, channel, color, text, lang);

            string lower = text.ToLowerInvariant();
            CrewMember responder = null;
            foreach (CrewMember c in Crew)
            {
                if (c.IsPlayer || c.Dead) continue;
                string first = c.FirstName.ToLowerInvariant();
                if (first.Length > 2 && lower.Contains(first)) { responder = c; break; }
            }
            bool greet = lower.Contains("привет") || lower.Contains("здравств") || lower.Contains("хай") || lower.Contains("добр");
            bool question = lower.Contains("?") || lower.StartsWith("где") || lower.StartsWith("как") || lower.StartsWith("кто");
            bool help = lower.Contains("помог") || lower.Contains("помощ") || lower.Contains("сб!") || lower.Contains("охран");
            if (responder == null)
            {
                if (!greet && !question && !help && rng.NextDouble() > 0.15) return;
                if (channel == null) responder = Nearest(Player, 7f, false);
                else responder = RandomListener(channel);
            }
            if (responder == null) return;
            if (!Understands(responder, lang))
            {
                Reply(responder, channel, color, PuzzledLine(), 1.2f + Random01 * 2f);
                return;
            }
            string key = help ? "reply_help" : (greet ? "reply_greet" : (question ? "reply_question" : "reply_generic"));
            Reply(responder, channel, color, Line(key, responder, Player), 1.2f + Random01 * 2f);
            // Answered in the language it was asked in, when the bot speaks it too.
            if (pending.Count > 0 && pending[pending.Count - 1].Bot == responder) pending[pending.Count - 1].Language = Speaks(responder, lang) ? lang : Languages.Common;
            responder.ChangeOpinion(Player, greet ? 2f : 0.5f);
        }

        public string Line(string key, CrewMember speaker, CrewMember other)
        {
            string area = AreaName(speaker);
            string text = Conversations.Pick(key, speaker.Traits.tag, speaker.Job != null ? speaker.Job.id : "", rng);
            if (text == null) text = Dialogue.Pick(key, rng, null, null, null, area);
            if (text == null) return null;
            return text.Replace("{player}", Player != null ? Player.FirstName : "")
                       .Replace("{other}", other != null ? other.FirstName : "")
                       .Replace("{name}", speaker.FirstName)
                       .Replace("{job}", speaker.JobName.ToLower())
                       .Replace("{area}", area)
                       .Replace("{station}", StationName);
        }

        public CrewMember Nearest(CrewMember from, float max, bool includePlayer)
        {
            CrewMember best = null;
            float bd = max;
            foreach (CrewMember c in Crew)
            {
                if (c == from || c.Dead || (!includePlayer && c.IsPlayer)) continue;
                float d = (c.Position - from.Position).magnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        CrewMember RandomListener(string channel)
        {
            List<CrewMember> list = new List<CrewMember>();
            foreach (CrewMember c in Crew)
            {
                if (c.IsPlayer || c.Dead) continue;
                Color col;
                if (channel == "Общий" || RadioSystem.ChannelOf(c.Department, out col) == channel) list.Add(c);
            }
            return list.Count > 0 ? list[rng.Next(list.Count)] : null;
        }

        public string AreaName(CrewMember c)
        {
            StationArea a = Map.AreaAt(c.Cell.x, c.Cell.y);
            return a != null ? a.name : "станции";
        }

        public StationArea AreaOf(Int2 cell) { return Map.AreaAt(cell.x, cell.y); }

        /// <summary>True if <paramref name="a"/> can see <paramref name="b"/>: close enough and no walls between.</summary>
        public bool CanSee(Vector2 a, Vector2 b, float range)
        {
            if ((a - b).sqrMagnitude > range * range) return false;
            int x0 = Mathf.FloorToInt(a.x), y0 = Mathf.FloorToInt(a.y), x1 = Mathf.FloorToInt(b.x), y1 = Mathf.FloorToInt(b.y);
            int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
            int guard = 0;
            while ((x0 != x1 || y0 != y1) && guard++ < 64)
            {
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
                if (x0 == x1 && y0 == y1) break;
                if (Map.IsSolid(x0, y0))
                {
                    int i = Map.Index(x0, y0);
                    if (!windowAt.Contains(i)) return false;
                }
                DoorState d = Map.DoorAt(x0, y0);
                if (d != null && !d.Open && d.Info.type.IndexOf("glass", System.StringComparison.Ordinal) < 0) return false;
            }
            return true;
        }
    }
}
