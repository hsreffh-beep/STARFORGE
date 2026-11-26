using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The bluespace miner's own state (BM /obj/machinery/mineral/bluespace_miner).</summary>
    public class BsMinerState
    {
        public ItemEntity Core;      // the bluespace anomaly core in it (bs_core)
        public bool Linked;          // linked to the ore silo with a multitool (remote_materials)
        public float CoreHp = 1f;    // the core wears out in BLUESPACEMINER_CORE_WORK_TIME_MINUTES
        public float Timer, Whisper;
        public bool Working;
    }

    /// <summary>
    /// The hermits' way up, after BM (modular_sand machine_bluespaceminer.dm, chemistry/recipes/others.dm):
    ///   - they wake in cryopods in their shelter on the planetoid (a cryo bay, an ore silo and a crate of kit laid by the
    ///     home: an All-In-One Grinder board, the bluespace miner's board and its stock parts, a beaker, a signaler, an
    ///     analyzer, a multitool, a welder and a pickaxe);
    ///   - the planet's rock always holds diamond and bluespace veins (enough for the 14 and 14 the miner takes);
    ///   - four bluespace crystals ground in the All-In-One Grinder give 80 u of bluespace dust; heated to 600 K (a lit
    ///     welder held to the beaker, BM expose_temperature) it becomes a bluespace anomaly (BM /datum/chemical_reaction/
    ///     anomaly/bluespace); a signaler on the anomaly's frequency and code neutralizes it and leaves its core;
    ///   - the bluespace miner is built in a machine frame from its board (BM: 5 each of matter bins, micro lasers,
    ///     manipulators, scanning modules and 5 bluespace crystals; here also 14 diamonds: a planet without a protolathe),
    ///     linked to the ore silo with a multitool (the silo first, then the miner), the core put in: every 2 s it pulls a
    ///     material from other worlds into the silo (BM ore_rates × 1000 × the parts' rating), the core wearing out in
    ///     30 minutes, faster outside -10..+10 °C or 50 kPa of 101.
    /// The hermit sees the step they are on (HermitGoal), one after another.
    /// </summary>
    public partial class StationSim
    {
        public const string MultiChargerType = "/obj/machinery/cell_charger_multi", MultiChargerBoard = "/obj/item/circuitboard/machine/cell_charger_multi";
        public const string BsMinerType = "/obj/machinery/mineral/bluespace_miner", BsMinerBoard = "/obj/item/circuitboard/machine/bluespace_miner";
        public const string BsCoreType = "/obj/item/assembly/signaler/anomaly/bluespace";
        public const string GrinderBoard = "/obj/item/circuitboard/machine/reagentgrinder";
        public const int HermitDiamonds = 14, HermitBluespace = 14;
        public const float BsCoreMinutes = 30f;

        public readonly Dictionary<int, BsMinerState> BsMiners = new Dictionary<int, BsMinerState>();
        public readonly HashSet<int> Hermits = new HashSet<int>();
        readonly HashSet<int> siloBuffer = new HashSet<int>();   // crew whose multitool holds the silo (BM multitool buffer)
        readonly Dictionary<int, int> hermitStage = new Dictionary<int, int>();
        public bool PlanetAnomalyMade;
        float hermitCheck;

        /// <summary>BM modular_sand chemistry/recipes/others.dm: bluespace dust turned into anomalies.</summary>
        static bool anomalyReactions;
        static void EnsureAnomalyReactions()
        {
            if (anomalyReactions) return;
            anomalyReactions = true;
            Chem.AddReaction(new ReactionDef { id = "bluespace_anomaly", msg = "Порошок вспыхивает синим и поднимается из ёмкости!", temp = 600f, effect = "anomaly:bluespace",
                required = new[] { new ReagentAmount { id = "/datum/reagent/bluespace", amount = 80f } } });
            Chem.AddReaction(new ReactionDef { id = "flux_anomaly", msg = "Смесь твердеет и выплывает из ёмкости.", temp = 400f, effect = "anomaly:flux",
                required = new[] { new ReagentAmount { id = "/datum/reagent/bluespace", amount = 60f }, new ReagentAmount { id = "/datum/reagent/teslium/energized_jelly", amount = 5f } } });
            Chem.AddReaction(new ReactionDef { id = "gravity_anomaly", msg = "Смесь твердеет и выплывает из ёмкости.", temp = 400f, effect = "anomaly:grav",
                required = new[] { new ReagentAmount { id = "/datum/reagent/bluespace", amount = 60f }, new ReagentAmount { id = "/datum/reagent/liquid_dark_matter", amount = 5f } } });
            Chem.AddReaction(new ReactionDef { id = "pyro_anomaly", msg = "Смесь твердеет и выплывает из ёмкости.", temp = 400f, effect = "anomaly:pyro",
                required = new[] { new ReagentAmount { id = "/datum/reagent/bluespace", amount = 60f }, new ReagentAmount { id = "/datum/reagent/napalm", amount = 5f } } });
            // BM boards the station's data lacks: the All-In-One Grinder and the bluespace miner
            ConstructionDB.AddBoard(new BoardDef { type = GrinderBoard, build = "/obj/machinery/reagentgrinder", frame = "machine", name = "Machine Design (All-In-One Grinder)",
                parts = new List<PartReq> { new PartReq { type = "/obj/item/stock_parts/manipulator", count = 1 } } });
            // WhiteMoon ammunitions workbench: 2 servos, 2 matter bins, 2 micro-lasers
            ConstructionDB.AddBoard(new BoardDef { type = AmmoBenchBoard, build = AmmoBenchType, frame = "machine", name = "Ammunition Workbench (Machine Board)",
                parts = new List<PartReq> { new PartReq { type = "/obj/item/stock_parts/manipulator", count = 2 }, new PartReq { type = "/obj/item/stock_parts/matter_bin", count = 2 },
                    new PartReq { type = "/obj/item/stock_parts/micro_laser", count = 2 } } });
            // WhiteMoon multi-cell charger: req_components = capacitor x 6
            ConstructionDB.AddBoard(new BoardDef { type = MultiChargerBoard, build = MultiChargerType, frame = "machine", name = "Multi-Cell Charger (Machine Board)",
                parts = new List<PartReq> { new PartReq { type = "/obj/item/stock_parts/capacitor", count = 6 } } });
            ConstructionDB.AddBoard(new BoardDef { type = BsMinerBoard, build = BsMinerType, frame = "machine", name = "Bluespace Miner (Machine Board)",
                parts = new List<PartReq> {
                    new PartReq { type = "/obj/item/stock_parts/matter_bin", count = 5 }, new PartReq { type = "/obj/item/stock_parts/micro_laser", count = 5 },
                    new PartReq { type = "/obj/item/stock_parts/manipulator", count = 5 }, new PartReq { type = "/obj/item/stock_parts/scanning_module", count = 5 },
                    new PartReq { type = "/obj/item/stack/ore/bluespace_crystal", count = 5 }, new PartReq { type = "/obj/item/stack/ore/diamond", count = HermitDiamonds } } });
        }

        /// <summary>The anomaly a reaction raises (ChemEffect "anomaly:kind"): on the nearest open floor to the beaker.</summary>
        void ReactionAnomaly(string kind, Vector2 at)
        {
            Int2 cell = Cell(at);
            if (Map.IsSolid(cell.x, cell.y)) cell = Cell(FreeSpotNear(at));
            Sfx("phasein", at);
            Effect("mist", at, at, new Color(0.45f, 0.7f, 1f), 1.2f);
            SpawnAnomaly(kind, cell);
            if (PlanetSector != null && InPlanet(at)) PlanetAnomalyMade = true;
        }

        Vector2 FreeSpotNear(Vector2 at)
        {
            Int2 c = Cell(at);
            for (int r = 1; r < 4; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        if (!Map.IsSolid(c.x + dx, c.y + dy)) return new Vector2(c.x + dx + 0.5f, c.y + dy + 0.5f);
            return at;
        }

        bool InPlanet(Vector2 p)
        {
            StationSector s = PlanetSector;
            return s != null && p.x >= s.x && p.y >= s.y && p.x < s.x + s.w && p.y < s.y + s.h;
        }

        // ------------------------------------------------------------ heat with a flame (BM expose_temperature)

        /// <summary>A lit welder in one hand and a beaker in the other: the beaker is held over the flame (BM
        /// reagents.expose_temperature(hotness): 2 % of the gap to the flame's heat a step, at least 1 K; twelve steps).</summary>
        public string HeatInHand(CrewMember c, ItemEntity e)
        {
            ItemEntity beaker = null, flame = null;
            foreach (ItemEntity h in c.Hands)
            {
                if (h == null) continue;
                if (h.Chem != null && IsBeakerLike(h.Def)) beaker = h;
                else if ((h.Def.tool == "welder" && h.On) || IsFlame(h)) flame = h;
            }
            if (beaker == null || flame == null || (e != beaker && e != flame)) return null;
            if (beaker.Chem.Total <= 0.01f) return "Ёмкость пуста.";
            float hot = flame.Def.tool == "welder" ? 2500f : 1500f;
            for (int i = 0; i < 12; i++)
            {
                float d = (hot - beaker.Chem.Temperature) * 0.02f;
                beaker.Chem.Temperature = Mathf.Min(beaker.Chem.Temperature + Mathf.Max(d, 1f), hot);
            }
            beaker.Chem.Temperature = Mathf.Round(beaker.Chem.Temperature);
            Sfx(flame.Def.tool == "welder" ? "welder" : "firelight", c.Position);
            Effect("mist", c.Position + new Vector2(0.2f, 0.2f), c.Position + new Vector2(0.2f, 0.8f), new Color(1f, 0.6f, 0.3f), 0.5f);
            beaker.Chem.HandleReactions();
            string what = beaker.Chem.LastReaction;
            beaker.Chem.LastReaction = null;
            return "Вы греете " + beaker.Def.name + " (" + flame.Def.name + "): " + Mathf.RoundToInt(beaker.Chem.Temperature) + " K." + (string.IsNullOrEmpty(what) ? "" : " " + what);
        }

        // ------------------------------------------------------------ the bluespace miner

        BsMinerState MinerState(Machine m)
        {
            BsMinerState s;
            if (!BsMiners.TryGetValue(m.Id, out s)) { s = new BsMinerState(); BsMiners[m.Id] = s; }
            return s;
        }

        public bool BsMinerWorks(Machine m)
        {
            BsMinerState s;
            return m.Cls == "bsminer" && BsMiners.TryGetValue(m.Id, out s) && s.Core != null && s.Linked && !m.Broken && m.On && BsMinerPowered(m);
        }

        /// <summary>Power: an area with power, or (out on a planet's open ground) the shelter's generators anywhere near.</summary>
        bool BsMinerPowered(Machine m) { return Powered(m) || InPlanet(m.Center); }

        /// <summary>The miner's status (BM examine).</summary>
        public string BsMinerStatus(Machine m)
        {
            BsMinerState s = MinerState(m);
            List<string> l = new List<string>();
            l.Add(BsMinerWorks(m) ? "Работает: материалы идут в силос." : "Не работает.");
            l.Add(s.Core != null ? "Ядро: " + Mathf.RoundToInt(s.CoreHp * 100f) + "%." : "Bluespace-ядро не установлено.");
            if (!s.Linked) l.Add("Силос не подключён: мультитулом — сначала силос, потом майнер.");
            return string.Join(" ", l.ToArray());
        }

        /// <summary>What a click on the miner (or, with a multitool, on the ore silo) does.</summary>
        public string UseOnBsMiner(CrewMember c, Machine m, ItemEntity h)
        {
            if (m.Cls == "ore_silo")
            {
                if (h == null || h.Def.tool != "multitool") return null;
                siloBuffer.Add(c.Id);
                Sfx("multitool", c.Position);
                return "Силос в буфере мультитула: кликните им по майнеру.";
            }
            if (m.Cls != "bsminer") return null;
            BsMinerState s = MinerState(m);
            if (h == null) return m.Name + ". " + BsMinerStatus(m);
            if (h.Def.tool == "multitool")
            {
                if (!siloBuffer.Contains(c.Id)) return "В буфере мультитула нет силоса: сначала кликните по силосу.";
                s.Linked = true;
                Sfx("multitool", c.Position);
                return "Майнер подключён к силосу." + (s.Core == null ? " Осталось вставить bluespace-ядро." : "");
            }
            if (h.Def.type == BsCoreType)
            {
                if (s.Core != null) return "Ядро уже установлено.";
                Unhold(c, h);
                RemoveFromCell(h);
                h.Container = m;
                s.Core = h;
                s.CoreHp = 1f;
                Sfx("deconstruct", m.Center);
                Effect("mist", m.Center, m.Center, new Color(0.4f, 0.7f, 1f), 0.8f);
                return "Bluespace-ядро установлено." + (s.Linked ? " Майнер запускается." : " Подключите силос мультитулом.");
            }
            return null;
        }

        static readonly string[] BsOreMats = { "iron", "glass", "silver", "titanium", "uranium", "plastic", "gold", "diamond", "plasma" };
        static readonly float[] BsOreRates = { 0.05f, 0.05f, 0.025f, 0.025f, 0.025f, 0.025f, 0.01f, 0.01f, 0.01f };

        void TickBsMiners(float dt)
        {
            foreach (Machine m in MachinesOf("bsminer"))
            {
                BsMinerState s = MinerState(m);
                s.Working = BsMinerWorks(m);
                if (!s.Working) continue;
                // the core wears: 30 minutes, twice as fast out of -10..+10 °C or 101 ± 50 kPa (each), BM 5 % of ticks spared
                int i = Map.Index(m.X, m.Y);
                float mult = 1f;
                float t = Atmos.Temp[i];
                if (t < 263f || t > 283f) mult *= 2f;
                float kpa = Atmos.Pressure(i);
                if (Mathf.Abs(kpa - 101.28f) > 50f) mult *= 2f;
                s.CoreHp -= dt / (BsCoreMinutes * 60f) * mult * 0.95f;
                if (s.CoreHp <= 0f)
                {
                    Destroy(s.Core);
                    s.Core = null;
                    Sfx("phasein", m.Center);
                    Effect("smoke", m.Center, m.Center, new Color(0.35f, 0.5f, 0.9f), 1f);
                    Announce(m.Name + ": bluespace-ядро рассыпалось. Майнер остановлен.");
                    continue;
                }
                s.Timer -= dt;
                if (s.Timer > 0f) continue;
                s.Timer = 2f;   // the process tick
                int k = rng.Next(BsOreMats.Length);
                int have;
                Silo.TryGetValue(BsOreMats[k], out have);
                Silo[BsOreMats[k]] = have + Mathf.RoundToInt(BsOreRates[k] * 1000f);
                s.Whisper -= 2f;
                if (s.Whisper <= 0f && Random01 < 0.02f)
                {
                    s.Whisper = 20f;
                    string[] w = { "из машины исходят странные звуки...", "блюспейс шепчет...", "что-то дребезжит внутри...", "слышен чужой гул..." };
                    Notice(m.Name + ": " + w[rng.Next(w.Length)]);
                }
            }
        }

        // ------------------------------------------------------------ the hermits' shelter: cryo bay, silo, kit

        /// <summary>A free floor tile inside the hermit's home near a point (no machine, object or door on it).</summary>
        Int2 HomeTile(Vector2 near, HashSet<int> used)
        {
            Int2 c = Cell(near);
            int planetArea = System.Array.FindIndex(Map.File.areas, a => a.path == "/area/starforge/planetoid");
            for (int r = 0; r < 9; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int x = c.x + dx, y = c.y + dy;
                        if (!Map.InBounds(x, y) || Map.IsSolid(x, y) || Map.DoorAt(x, y) != null) continue;
                        int i = Map.Index(x, y);
                        if (used.Contains(i) || Map.File.turfKind[i] != StationFile.TurfFloor || Map.File.area[i] == planetArea) continue;
                        if (Map.ObjectsAt(x, y).Exists(k => !Map.Removed[k] && Map.File.objects[k].kind != "decal")) continue;
                        if (MachineAt(new Int2(x, y)) != null) continue;
                        used.Add(i);
                        return new Int2(x, y);
                    }
            return new Int2(-1, -1);
        }

        public readonly List<Machine> HermitPods = new List<Machine>();

        void SetupHermitShelter()
        {
            EnsureAnomalyReactions();
            if (PlanetSector == null || Map.File.levelPoints == null) return;
            StationNamedPoint home = System.Array.Find(Map.File.levelPoints, q => q.name == "ghostrole_hermit");
            if (home == null) return;
            Vector2 at = new Vector2(home.x + 0.5f, home.y + 0.5f);
            HashSet<int> used = new HashSet<int>();
            HermitPods.Clear();
            for (int k = 0; k < 2; k++)
            {
                Int2 t = HomeTile(at, used);
                if (t.x < 0) break;
                Machine pod = PlaceTemplateMachineForTest("/obj/machinery/cryopod", t);
                if (pod != null) { pod.Name = "Криокапсула убежища"; HermitPods.Add(pod); Map.RecomputeCell(t.x, t.y); }
            }
            Int2 st = HomeTile(at, used);
            if (st.x >= 0) { Machine silo = PlaceTemplateMachineForTest("/obj/machinery/ore_silo", st); if (silo != null) Map.RecomputeCell(st.x, st.y); }
            SetupHermitSmithy(at, used);   // a forge, an anvil and a water basin (StationSim.Forging)
            Int2 kit = HomeTile(at, used);
            if (kit.x < 0) return;
            Vector2 kp = new Vector2(kit.x + 0.5f, kit.y + 0.5f);
            string[] items =
            {
                GrinderBoard, BsMinerBoard, "/obj/item/stock_parts/manipulator",
                "/obj/item/reagent_containers/glass/beaker/large", "/obj/item/assembly/signaler", "/obj/item/analyzer", "/obj/item/multitool",
                "/obj/item/weldingtool", "/obj/item/pickaxe", "/obj/item/fishing_rod", "/obj/item/bait/worm", "/obj/item/bait/worm", "/obj/item/forging/hammer", "/obj/item/anomaly_detector", "/obj/item/stack/anomaly_bolt", "/obj/item/t_scanner/adv_mining_scanner/lesser",
            };
            foreach (string t in items) SpawnItem(t, kp);
            foreach (string p in new[] { "/obj/item/stock_parts/matter_bin", "/obj/item/stock_parts/micro_laser", "/obj/item/stock_parts/manipulator", "/obj/item/stock_parts/scanning_module" })
                for (int n = 0; n < 5; n++) SpawnItem(p, kp);
            ItemEntity metal = SpawnItem("/obj/item/stack/sheet/metal", kp);
            if (metal != null) metal.Amount = 20;
            ItemEntity cable = SpawnItem("/obj/item/stack/cable_coil", kp);
            if (cable != null) cable.Amount = 30;
        }

        /// <summary>Diamond and bluespace veins in the planet's rock, on faces a pick can reach (14 of each at least).</summary>
        void SeedPlanetRareOres()
        {
            if (PlanetSector == null) return;
            OreDef dia = Mining.Ore("/obj/item/stack/ore/diamond"), bs = Mining.Ore("/obj/item/stack/ore/bluespace_crystal");
            if (dia == null || bs == null) return;
            List<int> faces = new List<int>();
            foreach (int i in PlanetRock)
            {
                if (!caveRock.Contains(i) || Minerals.ContainsKey(i)) continue;
                int x = i % Map.Width, y = i / Map.Width;
                if (!SolidAt(x + 1, y) || !SolidAt(x - 1, y) || !SolidAt(x, y + 1) || !SolidAt(x, y - 1)) faces.Add(i);
            }
            System.Random r = new System.Random(Seed * 97 + 13);
            foreach (OreDef o in new[] { dia, bs })
            {
                int got = 0;
                for (int tries = 0; tries < 400 && got < 24 && faces.Count > 0; tries++)
                {
                    int i = faces[r.Next(faces.Count)];
                    if (Minerals.ContainsKey(i)) continue;
                    int n = 2 + r.Next(3);
                    Minerals[i] = new OreVein { Ore = o, Amount = n };
                    got += n;
                }
            }
        }

        // ------------------------------------------------------------ the hermit's steps

        static readonly string[] HermitSteps =
        {
            "Выберитесь из криокапсулы и осмотритесь в убежище.",
            "Соберите All-In-One Grinder: каркас машины, плата и манипулятор из ящика.",
            "Добудьте в скалах " + HermitDiamonds + " алмазов и " + HermitBluespace + " блюспейс-кристаллов (кирка, сканер).",
            "Размолите 4 блюспейс-кристалла в гриндере: 80 ед. блюспейс-порошка в мензурке.",
            "Нагрейте мензурку сваркой до 600 K (сварка в одной руке, мензурка в другой): появится аномалия.",
            "Нейтрализуйте аномалию сигналлером (частоту и код покажет анализатор) и заберите ядро.",
            "Соберите блюспейс-майнер: каркас, плата, по 5 деталей, 5 блюспейс-кристаллов и 14 алмазов.",
            "Подключите майнер к силосу мультитулом (силос, затем майнер) и вставьте ядро.",
            "Майнер работает: материалы других миров идут в силос.",
        };

        /// <summary>The step a hermit is on (null for anyone else), with its number.</summary>
        public string HermitGoal(CrewMember c, out int step)
        {
            step = 0;
            if (c == null || !Hermits.Contains(c.Id)) return null;
            hermitStage.TryGetValue(c.Id, out step);
            return HermitSteps[Mathf.Clamp(step, 0, HermitSteps.Length - 1)];
        }
        public int HermitStepCount { get { return HermitSteps.Length; } }

        int CountInPlanet(string type)
        {
            int n = 0;
            foreach (ItemEntity e in Items)
            {
                if (e.Def.type != type && !e.Def.type.StartsWith(type + "/")) continue;
                Vector2 p = ItemWorldPos(e);
                if (InPlanet(p)) n += Mathf.Max(1, e.Amount);
            }
            return n;
        }

        bool PlanetHasMachine(string cls) { foreach (Machine m in MachinesOf(cls)) if (InPlanet(m.Center)) return true; return false; }

        void TickHermitGoals(float dt)
        {
            if (Hermits.Count == 0) return;
            hermitCheck -= dt;
            if (hermitCheck > 0f) return;
            hermitCheck = 2f;
            foreach (CrewMember c in Crew)
            {
                if (!Hermits.Contains(c.Id) || c.Dead) continue;
                int st;
                hermitStage.TryGetValue(c.Id, out st);
                int was = st;
                for (int guard = 0; guard < HermitSteps.Length; guard++)
                {
                    bool done = false;
                    switch (st)
                    {
                        case 0: done = c.BuckledTo < 0 && (HermitPods.Count == 0 || !HermitPods.Exists(p => p.Occupant == c)); break;
                        case 1: done = PlanetHasMachine("grinder"); break;
                        case 2: done = CountInPlanet("/obj/item/stack/ore/diamond") >= HermitDiamonds && CountInPlanet("/obj/item/stack/ore/bluespace_crystal") >= HermitBluespace; break;
                        case 3:
                            foreach (ItemEntity e in Items) if (e.Chem != null && e.Chem.Amount("/datum/reagent/bluespace") >= 80f && InPlanet(ItemWorldPos(e))) { done = true; break; }
                            done |= PlanetAnomalyMade;
                            break;
                        case 4: done = PlanetAnomalyMade; break;
                        case 5: done = CountInPlanet(BsCoreType) > 0 || PlanetHasMachine("bsminer"); break;
                        case 6: done = PlanetHasMachine("bsminer"); break;
                        case 7: foreach (Machine m in MachinesOf("bsminer")) if (InPlanet(m.Center) && BsMinerWorks(m)) done = true; break;
                    }
                    if (!done) break;
                    st++;
                    if (st >= HermitSteps.Length - 1) { st = HermitSteps.Length - 1; break; }
                }
                if (st == was) continue;
                hermitStage[c.Id] = st;
                if (c.IsPlayer) Notice("Цель выполнена. Дальше: " + HermitSteps[st]);
            }
        }

        /// <summary>A hermit taken from the ghost role wakes in the shelter's cryopod.</summary>
        void WakeHermitInPod(CrewMember c)
        {
            Hermits.Add(c.Id);
            hermitStage[c.Id] = 0;
            Machine pod = HermitPods.Find(p => p.Occupant == null);
            if (pod != null) c.Position = pod.Center + new Vector2(0f, -0.9f);
            if (pod != null && Map.IsSolid(Cell(c.Position).x, Cell(c.Position).y)) c.Position = FreeSpotNear(pod.Center);
        }
    }
}
