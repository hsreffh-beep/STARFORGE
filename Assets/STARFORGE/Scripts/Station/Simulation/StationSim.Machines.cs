using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class FabJob
    {
        public DesignDef Design;
        public float Time;
        public float Total;
        public CrewMember For;
    }

    /// <summary>An interactive machine from the map (lathe, console, APC, SMES, vent, ...).</summary>
    public class Machine
    {
        public int Id;
        public string Cls;
        public string Type;
        public int X, Y;
        public string Name;
        public string Dept;
        public int Area;
        public int ObjIndex;
        public bool Broken;
        public bool Painted;   // recoloured with a spraycan (BM: spraying a light changes its colour)
        public bool On = true;
        public float Charge, Capacity;
        public float Heat;
        public readonly List<FabJob> Queue = new List<FabJob>();
        public StationMachine Info;
        public readonly List<ItemEntity> Contents = new List<ItemEntity>();   // closets, suit storage
        public bool Opened;
        public bool Locked;
        public readonly List<VendProduct> Stock = new List<VendProduct>();    // vending machines
        // Power (BM powernets): the net under the machine, and for an SMES the net of its input terminal.
        public int Net = -1, NetIn = -1;
        public float Load;                       // APC: area load in kW
        public float InputLevel = 250f, OutputLevel = 150f, InputNow, OutputNow;   // SMES, kW
        public bool InputOn = true, OutputOn = true;
        public readonly int[] Channel = { 2, 2, 2 }; // APC equipment, lighting, environment: 0 off, 1 on, 2 auto
        public readonly bool[] ChannelPowered = { true, true, true };
        public float Supplied = 1f;             // share of the demand the net delivered last tick
        // Atmospherics: pipe nets on the nodes (input, output, filter side), the gas inside canisters and tanks.
        public int PipeA = -1, PipeB = -1, PipeC = -1;
        public float Target;                    // kPa
        public GasMix Gas;
        public float Active;                    // seconds since it last moved gas (animation)
        public bool Welded;
        public bool Flip;                       // levers: next direction
        public float Timer;                     // disposal bins: flush countdown
        public CrewMember Occupant;             // sleeper, cryo, morgue, closet, disposal: who is inside
        public float Cooking;                   // microwave: seconds left of the run
        public int Dirty;                       // microwave: grime, 100 and it won't run (BM MAX_MICROWAVE_DIRTINESS)
        public bool Mucking;                    // microwave: this run ends in muck
        public PlantTray Plant;                 // hydroponics tray or soil
        public ItemEntity Beaker;               // ChemMaster, grinder, chem heater: the container in the slot
        public PhoneLine Phone;                 // telephones (BM /obj/structure/transmitter)
        public float HeatCap, TMin, TMax, Draw; // thermomachines: J/K, the range (K), what it draws now (kW)
        public int Sheets, PowerOutput = 1;     // P.A.C.M.A.N.: plasma sheets loaded, output level 1..4
        public float SheetLeft, GenTimer;       // the burning sheet, time to the next 2 s cycle
        public Machine Link;                    // the turbine and its compressor
        public string HeaterSet, HeaterMode;    // space heater: auto / heat / cool; standby / heat / cool now
        public int AlarmMode, Danger;           // air alarm: BM mode, danger level 0–2 of its tile
        public bool AlarmCutForBreach;          // switched off by an atmos tech because the area is open to space
        // keycard authentication device (BM keycard_auth): the request it sent, or the one it is lit for
        public string KcEvent = "";
        public Machine KcSource;
        public ItemEntity KcFirstId;
        public CrewMember KcTriggerer;
        public float KcUntil, KcWaitUntil, KcCooldown;
        public bool FilingFilled;               // security / medical / employment cabinets fill on first use
        public bool ScrubSiphon, Widenet, ScrubAll, VentSiphon, VentChecks = true;   // scrubbers and vents as their air alarm set them
        public float AmeFuel = -1f, AmeStored, AmeStability = 100f;   // antimatter: the jar (-1: none), W per cycle, a section's stability
        public int AmeInject = 2, AmeCycleCount, AmeCores;             // units per injection, cycles to the next, cores linked
        public bool AmeCore;                    // a section with the reactor on all eight sides
        public Machine AmeControl;              // the control unit a section is linked to
        public ReagentHolder Chem;              // ChemMaster: the buffer
        public bool Emagged;                    // BM obj_flags EMAGGED (StationSim.Emag)
        public CrewMember IvPatient;            // IV drip: who the needle is in (BM attached)
        public bool IvInject = true;            // IV drip: BM mode, IV_INJECTING / IV_TAKING
        public float IvTimer;                   // IV drip: time to the next 2 s process
        public float StasisCooldown;            // stasis bed: BM 5 s between toggles
        // cloning (StationSim.Cloning)
        public CrewMember CloneOccupant;        // clonepod: the body growing back inside
        public float CloneTick;                 // clonepod: to the next 2 s machine tick
        public float CryoTick;                  // cryo cell: to the next beaker drip (20 s)
        public string CloneMutation;            // clonepod: the bad mutation that manifests on the way out
        public readonly List<CloneRecord> CloneRecords = new List<CloneRecord>();   // cloning console: BM records
        public bool CloneAutoprocess;           // cloning console: BM autoprocess
        public string CloneMessage;             // cloning console: the last message on its screen
        public float CloneMessageAt;
        public bool PortConnected;              // canister / portable pump / scrubber wrenched onto a port (BM connected_port)
        public Vector2 Center { get { return new Vector2(X + 0.5f, Y + 0.5f); } }
        public Int2 Cell { get { return new Int2(X, Y); } }
    }

    public class LightSource
    {
        public StationLight Info;
        public int Area;
        public bool Broken;
        public bool Painted;   // recoloured with a spraycan (BM: spraying a light changes its colour)
        public bool Empty;     // BM LIGHT_EMPTY: the tube or bulb taken out — no light at all
        public bool Removed;   // taken off the wall (StationSim.LightBuild): gone for good
        public bool On { get { return !Broken && !Empty && !Removed; } }
    }

    public class CargoPack
    {
        public string Name;
        public int Cost;
        public string[] Items;
        public string Material;
        public int MaterialAmount;
        // BM supply_pack (StationSim.Supply): catalogue group, description, the crate it comes in and the crate's access
        public string Group = "Материалы", Desc = "", Crate, CrateName;
        public int[] Access = new int[0], AccessAny = new int[0];
        public string[] Structures = new string[0];   // machines and structures in the crate (satellites, tanks): set down beside it
    }

    /// <summary>Machines, power, research, fabrication, robotics, cargo.</summary>
    public partial class StationSim
    {
        public readonly List<Machine> Machines = new List<Machine>();
        readonly Dictionary<string, List<Machine>> byClass = new Dictionary<string, List<Machine>>();
        readonly Dictionary<int, Machine> machineAt = new Dictionary<int, Machine>();
        public readonly List<LightSource> Lights = new List<LightSource>();
        public bool[] AreaHasApc;
        public bool[] AreaPower;
        public bool PowerDirty = true;

        // Power grid
        public float SmesCharge, SmesCapacity, Generation, Demand;
        public bool EmittersOn;
        public float EngineHeat;
        public bool EngineDestroyed;
        public bool SolarsAligned;

        /// <summary>The solar control console's tracking: on, the panels follow the sun (BM SOLAR_TRACK_AUTO).</summary>
        public void SetSolarTracking(bool on)
        {
            SolarsAligned = on;
            if (on) foreach (StationTask t in Tasks) if (!t.Done && t.Kind == TaskKind.AlignSolars) t.Done = true;
            PowerDirty = true;
        }

        // Research
        public float ResearchPoints = 2000f;
        public readonly HashSet<string> Researched = new HashSet<string>();
        public readonly HashSet<string> KnownDesigns = new HashSet<string>();
        public readonly Dictionary<string, int> Silo = new Dictionary<string, int>();
        /// <summary>Walls painted a colour (Celadon wall painter, a spray can with no stencil): tile -> tint.</summary>
        public readonly Dictionary<int, Color> WallPaint = new Dictionary<int, Color>();
        public float ResearchRate;

        // Cargo
        public int CargoBudget = 6000;
        public readonly List<CargoPack> CargoPacks = new List<CargoPack>();
        sealed class CargoOrder
        {
            public CargoPack Pack;
            public float Arrival = 45f;
            public float UnloadRetry;
            public bool Blocked;
        }

        readonly List<CargoOrder> deliveries = new List<CargoOrder>();

        static readonly string[] SiloStart = { "iron", "200000", "glass", "100000", "silver", "30000", "gold", "30000", "plasma", "30000",
                                               "titanium", "30000", "uranium", "15000", "diamond", "6000", "bluespace", "3000", "plastic", "30000" };

        List<Machine> machinesByClass(string cls)
        {
            List<Machine> l;
            return byClass.TryGetValue(cls, out l) ? l : new List<Machine>();
        }

        public List<Machine> MachinesOf(string cls) { return machinesByClass(cls); }

        public Machine MachineAt(Int2 cell)
        {
            Machine m;
            return machineAt.TryGetValue(cell.x + cell.y * Map.Width, out m) ? m : null;
        }

        void InitMachines()
        {
            StationFile f = Map.File;
            AreaHasApc = new bool[f.areas.Length];
            AreaPower = new bool[f.areas.Length];
            int id = 1;
            foreach (StationMachine sm in f.machines)
            {
                Machine m = new Machine();
                m.Id = id++;
                m.Cls = sm.cls;
                m.Type = sm.type;
                m.X = sm.x;
                m.Y = sm.y;
                m.Name = sm.name;
                m.Dept = DeptFromTag(sm.dept);
                m.Area = f.area[sm.x + sm.y * f.width];
                if (!string.IsNullOrEmpty(sm.areaPath))
                {
                    // An APC in a maintenance wall that powers the room next door (DM areastring).
                    int served = System.Array.FindIndex(f.areas, a => a.path == sm.areaPath);
                    if (served >= 0) m.Area = served;
                }
                m.ObjIndex = sm.obj;
                m.Info = sm;
                m.Locked = sm.locked;
                if (sm.products != null) foreach (VendProduct vp in sm.products) m.Stock.Add(new VendProduct { type = vp.type, amount = vp.amount });
                // the ClothesMate / AutoDrobe also stock the WhiteMoon wardrobe (Tools/import_wm_clothing.py), two of each
                if (m.Type != null && (m.Type.Contains("vending/clothing") || m.Type.Contains("vending/autodrobe")) && Content != null)
                    foreach (ItemDef wd in Content.Items)
                        if (wd.kind == "clothing" && wd.desc != null && wd.desc.EndsWith("(WhiteMoon)") && !m.Stock.Exists(x => x.type == wd.type))
                            m.Stock.Add(new VendProduct { type = wd.type, amount = 2 });
                Machines.Add(m);
                List<Machine> l;
                if (!byClass.TryGetValue(m.Cls, out l)) { l = new List<Machine>(); byClass[m.Cls] = l; }
                l.Add(m);
                int key = m.X + m.Y * Map.Width;
                if (!machineAt.ContainsKey(key) || machineAt[key].Cls == "camera" || machineAt[key].Cls == "light_switch") machineAt[key] = m;
                if (m.Cls == "apc") AreaHasApc[m.Area] = true;
                if (m.Cls == "smes") { m.Capacity = 60000f; m.Charge = m.Capacity * 0.35f; }
            }
            AdoptModularConsoles(ref id);
            AdoptMedicalMachines(ref id);
            AdoptCloningMachines(ref id);
            foreach (StationLight l in f.lights)
            {
                LightSource s = new LightSource();
                s.Info = l;
                s.Area = f.area[l.x + l.y * f.width];
                Lights.Add(s);
            }
            for (int i = 0; i < SiloStart.Length; i += 2) Silo[SiloStart[i]] = int.Parse(SiloStart[i + 1]);
            BuildCargoPacks();
            RecalcSmes();
            UpdateAreaPower();
        }

        /// <summary>
        /// BlueMoon's modular computer consoles (machinery/modular_computer/console/preset) stand on the map as plain
        /// objects: give them the program their preset runs — the identification console its ID card program (card_mod),
        /// the engineering one the power monitor, the command one ID cards too, the research director's the R&D console.
        /// </summary>
        void AdoptModularConsoles(ref int id)
        {
            StationFile f = Map.File;
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (Map.Removed[k] || o.type == null || !o.type.StartsWith("/obj/machinery/modular_computer/console/preset/")) continue;
                string preset = o.type.Substring("/obj/machinery/modular_computer/console/preset/".Length);
                string cls = preset == "id" || preset == "command" ? "id_console" : preset == "engineering" ? "power_monitor" : preset == "research" ? "rnd_console" : null;
                if (cls == null) continue;
                StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = cls, type = o.type, name = o.name, obj = k, dir = o.dir };
                Machine m = new Machine { Id = id++, Cls = cls, Type = o.type, X = o.x, Y = o.y, Name = o.name, ObjIndex = k, Info = sm };
                m.Area = f.area[o.x + o.y * f.width];
                m.Dept = cls == "id_console" ? "command" : cls == "power_monitor" ? "engineering" : "science";
                Machines.Add(m);
                List<Machine> l;
                if (!byClass.TryGetValue(m.Cls, out l)) { l = new List<Machine>(); byClass[m.Cls] = l; }
                l.Add(m);
                int key = m.X + m.Y * Map.Width;
                if (!machineAt.ContainsKey(key)) machineAt[key] = m;
            }
        }

        /// <summary>A machine built during the shift (a coffin from planks): into the lists the map's machines live in.</summary>
        void RegisterMachine(Machine m)
        {
            m.Id = Machines.Count + 1;
            Machines.Add(m);
            List<Machine> l;
            if (!byClass.TryGetValue(m.Cls, out l)) { l = new List<Machine>(); byClass[m.Cls] = l; }
            l.Add(m);
            int key = m.X + m.Y * Map.Width;
            if (!machineAt.ContainsKey(key)) machineAt[key] = m;
        }

        static string DeptFromTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return "";
            string t = tag.ToLowerInvariant();
            if (t.Contains("sci")) return "science";
            if (t.Contains("eng")) return "engineering";
            if (t.Contains("med")) return "medical";
            if (t.Contains("sec")) return "security";
            if (t.Contains("cargo") || t.Contains("supply")) return "supply";
            if (t.Contains("serv")) return "service";
            return "";
        }

        public bool AreaPowered(int area) { return area >= 0 && area < AreaPower.Length && AreaPower[area]; }
        public bool Powered(Machine m) { return !m.Broken && AreaPowered(m.Area); }

        public void SetEmitters(bool on, CrewMember who)
        {
            if (EngineDestroyed || EmittersOn == on) return;
            EmittersOn = on;
            EmittersFollowEngine();
            if (on) Announce("Двигатель: эмиттеры включены, суперматерия даёт энергию." + (who != null ? " (" + who.Name + ")" : ""));
            else Announce("Двигатель: эмиттеры отключены.");
        }


        void Delaminate(Machine sm)
        {
            EngineDestroyed = true;
            EmittersOn = false;
            Announce("ВНИМАНИЕ: расслоение кристалла суперматерии! Взрыв в двигательном отсеке.");
            Alert = AlertLevel.Red;
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                    if (dx * dx + dy * dy <= 9 && Random01 < 0.6f) Breach(new Int2(sm.X + dx, sm.Y + dy), "взрыв");
            foreach (CrewMember c in Crew)
            {
                float d = (c.Position - sm.Center).magnitude;
                if (d < 7f) c.Brute += (7f - d) * 18f;
            }
        }

        // ------------------------------------------------------------ machines tick

        void TickMachines(float dt)
        {
            float rate = 0f;
            foreach (Machine s in machinesByClass("rd_server")) if (Powered(s)) rate += 25f;
            foreach (CrewMember c in Crew)
                if (!c.Dead && c.Department == "science" && c.Activity == CrewActivity.Working && Map.AreaAt(c.Cell.x, c.Cell.y) != null
                    && Map.AreaAt(c.Cell.x, c.Cell.y).department == "science") rate += 5f;
            ResearchRate = rate;
            ResearchPoints += rate * dt;

            foreach (string cls in Lathes)
                foreach (Machine m in machinesByClass(cls))
                {
                    if (m.Queue.Count == 0 || !Powered(m)) continue;
                    FabJob job = m.Queue[0];
                    job.Time -= dt;
                    if (job.Time > 0f) continue;
                    m.Queue.RemoveAt(0);
                    ItemDef def = Content.Item(job.Design.path);
                    if (def == null) continue;
                    ItemEntity e = SpawnItem(def, OutputPos(m), true);
                    if (job.For != null && job.For.IsPlayer) Notice(m.Name + ": готово — " + def.name + ".");
                    else if (job.For != null && (job.For.Position - e.Pos).magnitude < 3f) Give(job.For, e);
                }

            TickCargoOrders(dt);

            foreach (Machine st in machinesByClass("recharge_station"))
                foreach (CrewMember c in Crew)
                    if (c.IsSilicon && (c.Position - st.Center).magnitude < 1.2f && Powered(st)) c.Charge = Mathf.Min(100f, c.Charge + dt * 8f);
        }

        public static readonly string[] Lathes = { "protolathe", "autolathe", "imprinter", "mechfab" };

        Vector2 OutputPos(Machine m)
        {
            for (int d = 3; d >= 0; d--)
            {
                Int2 p = new Int2(m.X + Dirs.Vec(d).x, m.Y + Dirs.Vec(d).y);
                if (!Map.IsSolid(p.x, p.y) && Map.DoorAt(p.x, p.y) == null) return new Vector2(p.x + 0.5f, p.y + 0.5f);
            }
            return m.Center;
        }

        // ------------------------------------------------------------ research

        void InitResearch()
        {
            foreach (TechNode n in Content.Nodes) if (n.starting) Unlock(n);
        }

        void Unlock(TechNode n)
        {
            Researched.Add(n.id);
            foreach (string d in n.designs) KnownDesigns.Add(d);
        }

        public bool CanResearch(TechNode n)
        {
            if (Researched.Contains(n.id)) return false;
            foreach (string p in n.prereqs) if (!Researched.Contains(p)) return false;
            return true;
        }

        public bool Research(TechNode n, CrewMember who)
        {
            if (!CanResearch(n) || ResearchPoints < n.cost) return false;
            ResearchPoints -= n.cost;
            Unlock(n);
            CrewMember rd = who ?? Crew.Find(c => c.Department == "science" && !c.Dead);
            Color col = CrewCatalog.Department("science").Color;
            if (rd != null) Transmit(rd, "Наука", col, "Изучена технология «" + n.name + "». Новых чертежей: " + n.designs.Length + ".");
            return true;
        }

        public static int SamplePoints(ItemEntity item) => 250 + item.Def.rating * 400 + item.Def.force * 10 + (item.Def.kind == "robotics" ? 400 : 0);

        string AnalyzerAvailable(Machine analyzer, CrewMember who)
        {
            if (MirrorMode) return "Анализатором управляет хост.";
            if (analyzer == null || analyzer.Cls != "analyzer" || !Machines.Contains(analyzer))
                return "Для анализа нужен деструктивный анализатор.";
            if (analyzer.ObjIndex < 0 || Map.Removed[analyzer.ObjIndex] || Map.Away(analyzer.X, analyzer.Y) || !Powered(analyzer))
                return "Анализатор недоступен.";
            if (who == null || !who.CanAct || Vector2.Distance(who.Position, analyzer.Center) > 2.6f)
                return "Подойдите к анализатору.";
            return null;
        }

        public string LoadSample(Machine analyzer, CrewMember who)
        {
            string problem = AnalyzerAvailable(analyzer, who);
            if (problem != null) return problem;
            ItemEntity item = who.HeldItem;
            if (analyzer.Contents.Count != 0) return "Камера занята.";
            if (item == null || item.Holder != who || !Items.Contains(item)) return "Возьмите образец.";
            Unhold(who, item);
            item.Container = analyzer;
            analyzer.Contents.Add(item);
            return null;
        }

        public string EjectSample(Machine analyzer, CrewMember who)
        {
            string problem = AnalyzerAvailable(analyzer, who);
            if (problem != null) return problem;
            if (analyzer.Contents.Count != 1) return "Камера пуста.";
            return Give(who, analyzer.Contents[0]) ? null : "Образец выгружен на пол.";
        }

        public string AnalyzeSample(Machine analyzer, CrewMember who, out int points)
        {
            points = 0;
            string problem = AnalyzerAvailable(analyzer, who);
            if (problem != null) return problem;
            if (analyzer.Contents.Count != 1) return "Загрузите образец.";
            ItemEntity item = analyzer.Contents[0];
            if (item.Container != analyzer || !Items.Contains(item)) return "Образец недоступен.";
            points = SamplePoints(item);
            Destroy(item);
            ResearchPoints += points;
            return null;
        }

        // ------------------------------------------------------------ fabrication

        public List<DesignDef> DesignsFor(Machine m)
        {
            List<DesignDef> list = new List<DesignDef>();
            foreach (DesignDef d in Content.Designs)
            {
                // a departmental techfab (BM rnd/production/techfab) builds protolathe and imprinter designs alike
                bool techfab = m.Type != null && m.Type.StartsWith("/obj/machinery/rnd/production/techfab");
                if (!(d.BuiltBy(m.Cls) || (techfab && d.BuiltBy("imprinter"))) || !KnownDesigns.Contains(d.id)) continue;
                if ((m.Cls == "protolathe" || m.Cls == "imprinter") && !string.IsNullOrEmpty(m.Dept) && !d.ForDepartment(m.Dept)) continue;
                list.Add(d);
            }
            return list;
        }

        public bool CanAfford(DesignDef d)
        {
            foreach (MaterialAmount a in d.materials)
            {
                int have;
                if (!Silo.TryGetValue(a.id, out have) || have < a.amount) return false;
            }
            return true;
        }

        public string Fabricate(Machine m, DesignDef d, CrewMember who)
        {
            if (m.Broken) return "Машина сломана.";
            if (!AreaPowered(m.Area)) return "Нет питания.";
            if (m.Queue.Count >= 8) return "Очередь заполнена.";
            if (!CanAfford(d)) return "Не хватает материалов в рудном силосе.";
            foreach (MaterialAmount a in d.materials) Silo[a.id] -= a.amount;
            FabJob j = new FabJob();
            j.Design = d;
            j.Total = j.Time = d.time > 0f ? d.time : Mathf.Clamp(d.TotalMaterial / 4000f, 2f, 20f);
            j.For = who;
            m.Queue.Add(j);
            return null;
        }

        /// <summary>Feeds material sheets into the shared ore silo.</summary>
        public bool InsertSheets(ItemEntity e)
        {
            if (e == null || e.Def.kind != "sheet" || string.IsNullOrEmpty(e.Def.material)) return false;
            string mat = e.Def.material == "plasteel" ? "iron" : e.Def.material;
            int have;
            Silo.TryGetValue(mat, out have);
            Silo[mat] = have + e.Amount * 2000;
            Destroy(e);
            return true;
        }

        // ------------------------------------------------------------ robotics

        public class Assembly
        {
            public string Id, Name, Result;
            public string[] Parts;
        }

        public static readonly Assembly[] Assemblies =
        {
            new Assembly { Id = "ripley", Name = "АПЛУ «Рипли»", Result = "ripley", Parts = new[] { "/obj/item/mecha_parts/chassis/ripley", "/obj/item/mecha_parts/part/ripley_torso",
                "/obj/item/mecha_parts/part/ripley_left_arm", "/obj/item/mecha_parts/part/ripley_right_arm", "/obj/item/mecha_parts/part/ripley_left_leg",
                "/obj/item/mecha_parts/part/ripley_right_leg", "/obj/item/circuitboard/mecha/ripley/main", "/obj/item/circuitboard/mecha/ripley/peripherals" } },
        };

        /// <summary>Parts found near the machine and on the builder for an assembly: part prefix → item (or null).</summary>
        public Dictionary<string, ItemEntity> FindParts(Assembly a, Machine at, CrewMember who)
        {
            Dictionary<string, ItemEntity> found = new Dictionary<string, ItemEntity>();
            List<ItemEntity> pool = new List<ItemEntity>();
            if (who != null) { foreach (ItemEntity i in who.Hands) if (i != null) pool.Add(i); pool.AddRange(who.Backpack); }
            Vector2 center = at != null ? at.Center : who.Position;
            foreach (ItemEntity i in Items) if (i.Holder == null && i.Container == null && i.InItem == null && (i.Pos - center).magnitude < 2.6f) pool.Add(i);
            foreach (string part in a.Parts)
            {
                found[part] = null;
                foreach (ItemEntity i in pool)
                    if ((i.Def.type == part || i.Def.type.StartsWith(part + "/")) && !found.ContainsValue(i)) { found[part] = i; break; }
            }
            return found;
        }

        public string Assemble(Assembly a, Machine at, CrewMember who)
        {
            Dictionary<string, ItemEntity> parts = FindParts(a, at, who);
            foreach (KeyValuePair<string, ItemEntity> kv in parts) if (kv.Value == null) return "Не хватает: " + PartName(kv.Key);
            Vector2 pos = at != null ? OutputPos(at) : who.Position;
            foreach (ItemEntity e in parts.Values) Destroy(e);
            if (a.Result == "ripley") SpawnItem(MechDef(), pos, true).Charge = MechMax;
            if (who != null) who.Remember("собрал " + a.Name);
            return null;
        }

        public string PartName(string type)
        {
            ItemDef d = Content.ItemLike(type);
            return d != null ? d.name : type.Substring(type.LastIndexOf('/') + 1);
        }

        ItemDef modsuit, mech;

        ItemDef ModsuitDef()
        {
            if (modsuit != null) return modsuit;
            ItemDef shell = Content.ItemLike("/obj/item/mod/construction/shell");
            modsuit = new ItemDef();
            modsuit.type = "/obj/item/mod/control/starforge";
            modsuit.name = "MODsuit (модульный скафандр)";
            modsuit.desc = "Собран в робототехнике. Защищает от вакуума и холода, когда надет.";
            modsuit.s = shell != null ? shell.s : -1;
            modsuit.kind = "clothing";
            modsuit.slot = "suit";
            modsuit.pressureProof = true;
            modsuit.wclass = 4;
            return modsuit;
        }

        public ItemDef MechDef()
        {
            if (mech != null) return mech;
            ItemDef chassis = Content.ItemLike("/obj/item/mecha_parts/chassis/ripley");
            mech = new ItemDef();
            mech.type = "/obj/vehicle/sealed/mecha/ripley";
            mech.name = "АПЛУ «Рипли»";
            mech.desc = "Рабочий экзокостюм. Нажмите «Сесть», чтобы управлять. Герметичен.";
            mech.s = chassis != null ? chassis.s : -1;   // the renderer draws a parked mech with its own body sprite
            mech.kind = "mech";
            mech.wclass = 6;
            return mech;
        }

        public const float MechMax = 300f;

        /// <summary>CrewMember.Facing (0 south, 1 north, 2 east, 3 west) as a unit vector.</summary>
        public static Vector2 FacingVec(int f)
        {
            switch (f) { case 1: return Vector2.up; case 2: return Vector2.right; case 3: return Vector2.left; default: return Vector2.down; }
        }

        public void EnterMech(CrewMember c, ItemEntity mechItem)
        {
            if (mechItem == null || mechItem.Def.kind != "mech" || c.BodySprite != null) return;
            c.MechIntegrity = mechItem.Charge > 0f && mechItem.Charge <= MechMax ? mechItem.Charge : MechMax;
            Destroy(mechItem);
            c.BodySprite = "mech_ripley";
            ReleaseGrab(c);
        }

        public void ExitMech(CrewMember c) { ExitMech(c, false); }

        public void ExitMech(CrewMember c, bool wrecked)
        {
            if (c.BodySprite != "mech_ripley") return;
            c.BodySprite = null;
            UnloadMech(c);
            if (wrecked) { Notice("АПЛУ «Рипли» разрушен, пилот выброшен!", c); c.Knockdown = 3f; return; }
            SpawnItem(MechDef(), c.Position, true).Charge = c.MechIntegrity;
            c.Position += new Vector2(0f, -0.6f);
        }

        /// <summary>Hydraulic clamp: lifts any loose item (heavy ones too) into the mech's hold.</summary>
        public string ClampItem(CrewMember c, ItemEntity e)
        {
            if (c.BodySprite != "mech_ripley" || e == null || e.Holder != null || e.Container != null) return null;
            if ((e.Pos - c.Position).magnitude > 1.8f) return "Слишком далеко для зажима.";
            if (c.MechCargo.Count >= 15) return "Грузовой отсек полон (15).";
            RemoveFromCell(e);
            if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
            e.Holder = c;
            c.MechCargo.Add(e);
            return null;
        }

        public void UnloadMech(CrewMember c)
        {
            Vector2 front = c.Position + FacingVec(c.Facing) * 0.9f;
            foreach (ItemEntity e in c.MechCargo)
            {
                e.Holder = null;
                e.Pos = front + new Vector2((Random01 - 0.5f) * 0.5f, (Random01 - 0.5f) * 0.5f);
                AddToCell(e);
            }
            if (c.MechCargo.Count > 0 && ItemsChanged != null) ItemsChanged(Cell(front));
            c.MechCargo.Clear();
        }

        public void RepairBorg(CrewMember borg)
        {
            borg.Integrity = 100f;
            borg.Charge = Mathf.Max(borg.Charge, 50f);
            borg.Brute = borg.Burn = 0f;
            borg.Dead = false;
        }

        // ------------------------------------------------------------ cargo

        void BuildCargoPacks()
        {
            CargoPacks.Add(new CargoPack { Name = "Металл (50 листов)", Cost = 800, Material = "iron", MaterialAmount = 100000 });
            CargoPacks.Add(new CargoPack { Name = "Стекло (50 листов)", Cost = 600, Material = "glass", MaterialAmount = 100000 });
            CargoPacks.Add(new CargoPack { Name = "Плазма (10 листов)", Cost = 1200, Material = "plasma", MaterialAmount = 20000 });
            AddSupplyPacks();   // the whole BM catalogue, in crates (StationSim.Supply)
        }

        public string OrderCargo(CargoPack p, CrewMember who)
        {
            if (!CanOrderCargo(who)) return "Нужен доступ снабжения.";
            if (p == null || p.Cost < 0 || !CargoPacks.Contains(p)) return "Такого груза нет в каталоге.";
            if (CargoBudget < p.Cost) return "Недостаточно средств на счёте карго.";
            CargoBudget -= p.Cost;
            deliveries.Add(new CargoOrder { Pack = p });
            CrewMember qm = Crew.Find(c => c.Department == "supply" && !c.Dead && !c.IsPlayer);
            if (qm != null) TransmitDept(qm, "Заказ «" + p.Name + "» принят, шаттл снабжения прибудет через минуту.");
            return null;
        }

        public int PendingDeliveries { get { return deliveries.Count; } }
        public int BlockedCargoDeliveries
        {
            get
            {
                int count = 0;
                foreach (CargoOrder order in deliveries) if (order.Blocked) count++;
                return count;
            }
        }

        void TickCargoOrders(float dt)
        {
            for (int i = 0; i < deliveries.Count;)
            {
                CargoOrder order = deliveries[i];
                order.Arrival -= dt;
                if (order.Arrival > 0f)
                {
                    CargoShuttleComing(order.Arrival);
                    i++;
                    continue;
                }
                order.UnloadRetry -= dt;
                if (order.UnloadRetry <= 0f)
                {
                    CargoShuttleComing(0f);
                    if (TryDeliver(order.Pack))
                    {
                        deliveries.RemoveAt(i);
                        continue;
                    }
                    if (!order.Blocked) Announce("Карго: освободите место для груза «" + order.Pack.Name + "».");
                    order.Blocked = true;
                    order.UnloadRetry = 1f;
                }
                i++;
            }
        }

        bool TryDeliver(CargoPack pack)
        {
            bool needsCrate = (pack.Items != null && pack.Items.Length > 0) || pack.Structures.Length > 0;
            if (needsCrate)
            {
                Int2 cell = FreeBayCell();
                if (cell.x < 0) return false;
                if (SpawnSupplyCrate(pack, cell) == null)
                {
                    CargoBudget += pack.Cost;
                    Announce("Карго: для груза «" + pack.Name + "» нет подходящего ящика. Кредиты возвращены.");
                    return true;
                }
            }
            if (pack.Material != null)
            {
                Silo.TryGetValue(pack.Material, out int have);
                Silo[pack.Material] = have + pack.MaterialAmount;
            }
            Announce("Карго: груз «" + pack.Name + "» доставлен на склад снабжения.");
            if (MailWaiting > 0) DeliverMailCrate();
            return true;
        }

        // ------------------------------------------------------------ command

        public string SetAlert(AlertLevel level, CrewMember who)
        {
            if (who != null && !who.Access.Has(19) && (who.Job == null || !who.Job.head)) return "Нужен доступ глав отделов.";
            Alert = level;
            string text = level == AlertLevel.Green ? "Угроза устранена. Код ЗЕЛЁНЫЙ: обыск и арест только по ордеру."
                        : level == AlertLevel.Blue ? "Код СИНИЙ: на станции возможна угроза. СБ может задерживать без ордера."
                        : "Код КРАСНЫЙ: прямая угроза станции! Всем следовать указаниям СБ и командования.";
            Announce(text + (who != null ? " (" + who.Name + ")" : ""));
            return null;
        }

        public void PaySalaries()
        {
            foreach (CrewMember c in Crew)
                if (!c.Dead && !c.IsSilicon) c.Credits += c.Job != null && c.Job.head ? 120 : 60;
        }
    }
}
