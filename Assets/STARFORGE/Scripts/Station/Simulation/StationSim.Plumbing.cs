using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM plumbing (code/modules/plumbing, datums/components/plumbing, datums/ductnet.dm), part 1:
    ///  • fluid ducts (/obj/machinery/duct): laid by the RPD's plumbing mode or from a stack of ducts; a duct joins
    ///    every duct next to it and every plumbing machine whose pipe faces it, and the joined ducts are one ductnet;
    ///  • plumbing machines hold a buffer of reagents and have supply and demand pipes (given for a machine facing
    ///    south, turned with it, update_dir): the input gate (supply north, refilled by pouring containers in), the
    ///    output gate (demand north, containers fill from it), the chemical tank (400 u, demand west, supply east) and
    ///    the chemical synthesizer (supply north, 0–5 u of one of 26 reagents every machine process, 2 s, if powered and
    ///    its buffer is below the amount);
    ///  • every SSfluids process (1 s) a machine with a demand pipe whose buffer is not full asks each net on its demand
    ///    pipes for MACHINE_REAGENT_TRANSFER (10 u), split equally between the net's suppliers that hold anything
    ///    (process_request, trans_to); two machines whose supply and demand pipes face each other join directly;
    ///  • the plumbing constructor (/obj/item/construction/plumbing, 200 matter) builds the chosen machine for its
    ///    rcd_cost after rcd_delay, unbolted (new blueprint(A, FALSE, FALSE)); a wrench bolts it (only bolted machines
    ///    join nets), a plunger empties it onto the floor, a welder or the constructor takes an unbolted one apart.
    /// Part 2: the chemical filter (whitelists to the left and right outputs, the rest straight on), the splitter
    /// (batches of 1–9 u alternating straight and to the side), the disposer (−10 u a process), the acclimator (heats or
    /// cools 10 % of the gap each process, gives only once within the allowed difference, takes nothing while emptying)
    /// and the reaction chamber (NO_REACT: it asks for the reagents of its recipe, reacts once all are in and empties).
    /// Part 3: the chemical press (pills ≤ 50 u, patches ≤ 40 u, bottles ≤ 30 u, from 5 u; one is made each process
    /// once the buffer holds its volume, and they come out onto the tile one per process while fewer than 50 pills lie
    /// there), the bottler (fills a container from the tile behind it with its amount, 1–100 u, and moves it ahead, a
    /// container too full to the side; turning only while unbolted) and the chemical grinder (whatever lands on it is
    /// juiced, or ground, into its 400 u buffer while powered); the fermenter (produce lying on it becomes
    /// potency × 0.25 u of its distill_reagent, from Tools/import_distill.py).
    /// Machines that plumb in without being plumbing machines: constructable hydroponics trays take reagents on all four
    /// sides into their nutrient holder (modular_splurt plumbing/hydroponics), the medipen refiller on its north side.
    /// One duct layer and one colour: BM's five layers and colour-separated nets are not here yet.
    /// </summary>
    public partial class StationSim
    {
        public const float PlumbTransfer = 10f;              // MACHINE_REAGENT_TRANSFER
        public const int PlumbMaxMatter = 200;               // /obj/item/construction/plumbing max_matter
        public const string DuctType = "/obj/machinery/duct", DuctStack = "/obj/item/stack/ducts";
        public const int DuctN = 1, DuctS = 2, DuctE = 4, DuctW = 8;

        /// <summary>rcd_constructable plumbing machines that work here: type, buffer, demand and supply pipes (facing
        /// south), rcd_cost, rcd_delay (s).</summary>
        public class PlumbKind { public string type, name; public float buffer; public int demand, supply, cost; public float delay; }
        public static readonly PlumbKind[] PlumbKinds =
        {
            new PlumbKind { type = "/obj/machinery/plumbing/input", name = "Входной шлюз", buffer = 50f, supply = DuctN, cost = 5, delay = 0.5f },
            new PlumbKind { type = "/obj/machinery/plumbing/output", name = "Выходной шлюз", buffer = 50f, demand = DuctN, cost = 5, delay = 0.5f },
            new PlumbKind { type = "/obj/machinery/plumbing/tank", name = "Химический бак", buffer = 400f, demand = DuctW, supply = DuctE, cost = 25, delay = 2f },
            new PlumbKind { type = "/obj/machinery/plumbing/synthesizer", name = "Химический синтезатор", buffer = 5f, supply = DuctN, cost = 25, delay = 1.5f },
            new PlumbKind { type = "/obj/machinery/plumbing/filter", name = "Химический фильтр", buffer = 50f, demand = DuctN, supply = DuctS | DuctE | DuctW, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/splitter", name = "Химический разделитель", buffer = 100f, demand = DuctN, supply = DuctS | DuctE, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/disposer", name = "Химический утилизатор", buffer = 50f, demand = DuctN, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/acclimator", name = "Химический акклиматор", buffer = 200f, demand = DuctW, supply = DuctE, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/reaction_chamber", name = "Реакционная камера", buffer = 200f, demand = DuctW, supply = DuctE, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/pill_press", name = "Химический пресс", buffer = 50f, demand = DuctN, cost = 15, delay = 1f },
            new PlumbKind { type = "/obj/machinery/plumbing/bottler", name = "Химический разливщик", buffer = 100f, demand = DuctN, cost = 50, delay = 5f },
            new PlumbKind { type = "/obj/machinery/plumbing/grinder_chemical", name = "Химическая мельница", buffer = 400f, supply = DuctN, cost = 30, delay = 3f },
            new PlumbKind { type = "/obj/machinery/plumbing/fermenter", name = "Химический ферментер", buffer = 400f, supply = DuctN, cost = 30, delay = 3f },
        };

        /// <summary>synthesizer dispensable_reagents (copied from the chem dispenser).</summary>
        public static readonly string[] SynthReagents =
        {
            "/datum/reagent/aluminium", "/datum/reagent/bromine", "/datum/reagent/carbon", "/datum/reagent/chlorine", "/datum/reagent/copper",
            "/datum/reagent/consumable/ethanol", "/datum/reagent/fluorine", "/datum/reagent/hydrogen", "/datum/reagent/iodine", "/datum/reagent/iron",
            "/datum/reagent/lithium", "/datum/reagent/mercury", "/datum/reagent/nitrogen", "/datum/reagent/oxygen", "/datum/reagent/phosphorus",
            "/datum/reagent/potassium", "/datum/reagent/radium", "/datum/reagent/silicon", "/datum/reagent/silver", "/datum/reagent/sodium",
            "/datum/reagent/stable_plasma", "/datum/reagent/consumable/sugar", "/datum/reagent/sulfur", "/datum/reagent/toxin/acid",
            "/datum/reagent/water", "/datum/reagent/fuel",
        };

        public class PlumbState
        {
            public PlumbKind Kind; public bool Anchored; public int Dir = 2;
            public string Reagent; public int Amount = 1;                                  // synthesizer
            public readonly List<string> Left = new List<string>(), Right = new List<string>();   // filter whitelists
            public bool TurnStraight = true; public int Straight = 5, Side = 5;            // splitter
            public float Target = 300f, Allowed = 1f; public bool Enabled = true;         // acclimator
            public bool Emptying;                                                         // acclimator, reaction chamber
            public readonly Dictionary<string, float> Required = new Dictionary<string, float>();   // reaction chamber
            public string Product = "pill", ProductName = "заводская"; public int Volume = 10;      // chemical press
            public readonly List<ReagentHolder> Stored = new List<ReagentHolder>();
            public int Wanted = 10;                                                         // bottler
        }

        readonly Dictionary<Machine, PlumbState> plumbs = new Dictionary<Machine, PlumbState>();
        readonly Dictionary<int, int> ductObj = new Dictionary<int, int>();         // tile → the duct's map object
        readonly Dictionary<int, int> ductNet = new Dictionary<int, int>();         // tile → net id
        readonly Dictionary<Machine, Dictionary<int, int>> plumbNets = new Dictionary<Machine, Dictionary<int, int>>();   // pipe dir → net
        readonly List<List<Machine>> netSuppliers = new List<List<Machine>>();
        readonly Dictionary<string, StructureTemplate> ductLooks = new Dictionary<string, StructureTemplate>();
        bool ductsDirty;
        float fluidTimer, plumbMachineTimer;

        public static bool IsPlumbRcd(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/construction/plumbing"); }
        public static bool IsPlumber(Machine m) { return m != null && m.Cls == "plumbing"; }
        public PlumbState Plumb(Machine m) { PlumbState s; return m != null && plumbs.TryGetValue(m, out s) ? s : null; }
        public bool DuctAt(Int2 c) { return Map.InBounds(c.x, c.y) && ductObj.ContainsKey(Map.Index(c.x, c.y)); }
        public int DuctCount { get { return ductObj.Count; } }

        static int Turn180(int d) { return d == DuctN ? DuctS : d == DuctS ? DuctN : d == DuctE ? DuctW : DuctE; }
        static int TurnCW(int d) { return d == DuctN ? DuctE : d == DuctE ? DuctS : d == DuctS ? DuctW : DuctN; }

        /// <summary>update_dir: the pipes as given for south, turned to the machine's facing (angle = 180 − dir2angle).</summary>
        static int TurnConnects(int mask, int dir)
        {
            int steps = dir == 2 ? 0 : dir == 8 ? 1 : dir == 1 ? 2 : 3;   // south → west → north → east, clockwise quarter turns
            int r = 0;
            foreach (int d in new[] { DuctN, DuctS, DuctE, DuctW })
                if ((mask & d) != 0) { int t = d; for (int k = 0; k < steps; k++) t = TurnCW(t); r |= t; }
            return r;
        }
        public int Demands(Machine m) { PlumbState s = Plumb(m); return s == null ? 0 : TurnConnects(s.Kind.demand, s.Dir); }
        public int Supplies(Machine m) { PlumbState s = Plumb(m); return s == null ? 0 : TurnConnects(s.Kind.supply, s.Dir); }

        // ------------------------------------------------------------ building

        /// <summary>attack_self: load matter from the other hand like an RCD, or pick the next blueprint (radial menu).</summary>
        public string PlumbRcdInHand(CrewMember c, ItemEntity e)
        {
            ItemEntity o = c.OtherHand;
            if (o != null)
            {
                string t = o.Def.type;
                int per = t.StartsWith("/obj/item/rcd_ammo/large") ? 320 : t.StartsWith("/obj/item/rcd_ammo") ? 80
                        : t.StartsWith("/obj/item/stack/sheet/plasteel") ? 12 : t.StartsWith("/obj/item/stack/sheet/metal") || t.StartsWith("/obj/item/stack/sheet/glass") ? 4 : 0;
                if (per > 0)
                {
                    int room = PlumbMaxMatter - Matter(e);
                    if (room <= 0) return "Конструктор полон: " + e.Matter + "/" + PlumbMaxMatter + ".";
                    int units = t.StartsWith("/obj/item/rcd_ammo") ? 1 : Mathf.Min(o.Amount, Mathf.CeilToInt(room / (float)per));
                    e.Matter = Mathf.Min(PlumbMaxMatter, e.Matter + units * per);
                    if (t.StartsWith("/obj/item/rcd_ammo") || units >= o.Amount) Destroy(o); else o.Amount -= units;
                    Sfx("button", c.Position);
                    return "Конструктор заряжен: " + e.Matter + "/" + PlumbMaxMatter + ".";
                }
            }
            e.Mode = (Mathf.Max(0, e.Mode) + 1) % PlumbKinds.Length;
            Sfx("button", c.Position);
            PlumbKind k = PlumbKinds[e.Mode];
            return "Чертёж конструктора: «" + k.name + "» (" + k.cost + " материи). Материя " + Matter(e) + "/" + PlumbMaxMatter + ".";
        }

        public PlumbKind PlumbBlueprint(ItemEntity e) { return PlumbKinds[Mathf.Clamp(e.Mode, 0, PlumbKinds.Length - 1)]; }

        /// <summary>canPlace: an open turf without anything dense on it.</summary>
        public bool PlumbCanPlace(Int2 at)
        {
            if (!Map.InBounds(at.x, at.y) || Map.File.turfKind[Map.Index(at.x, at.y)] != StationFile.TurfFloor) return false;
            if (Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null) return false;
            foreach (int k in Map.ObjectsAt(at.x, at.y)) if (!Map.Removed[k] && Map.File.objects[k].dense) return false;
            return true;
        }

        /// <summary>create_machine: the blueprint on a tile for its rcd_cost, unbolted.</summary>
        public Machine PlumbBuild(CrewMember c, Int2 at, ItemEntity rcd, out string msg)
        {
            PlumbKind k = PlumbBlueprint(rcd);
            if (!PlumbCanPlace(at)) { msg = "Здесь не построить: нужен свободный пол."; return null; }
            if (Matter(rcd) < k.cost) { msg = "Не хватает материи: нужно " + k.cost + ", в конструкторе " + rcd.Matter + "."; return null; }
            StructureTemplate t = TemplateFor(k.type);
            if (t == null) { msg = "Нет чертежа."; return null; }
            rcd.Matter -= k.cost;
            StationObject n = new StationObject { type = k.type, kind = "machine", name = k.name, s = t.s, layer = t.layer, dense = t.dense, dir = 2, x = at.x, y = at.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine sm = new StationMachine { x = at.x, y = at.y, cls = "plumbing", type = k.type, name = k.name, obj = idx, dir = 2 };
            Machine m = new Machine { Cls = "plumbing", Type = k.type, X = at.x, Y = at.y, Name = k.name, Info = sm, ObjIndex = idx };
            m.Area = Map.File.area[Map.Index(at.x, at.y)];
            m.Chem = new ReagentHolder(k.buffer);
            if (k.type.EndsWith("/reaction_chamber")) m.Chem.NoReact = true;   // NO_REACT until the recipe is in
            RegisterMachine(m);
            plumbs[m] = new PlumbState { Kind = k, Anchored = false };
            Map.RecomputeCell(at.x, at.y);
            if (ObjectsChanged != null) ObjectsChanged(at);
            Sfx("button", m.Center);
            msg = "Построено: " + k.name + " (материи " + rcd.Matter + "/" + PlumbMaxMatter + "). Прикрутите гаечным ключом.";
            return m;
        }

        void RemovePlumber(Machine m)
        {
            plumbs.Remove(m);
            plumbNets.Remove(m);
            AdminDeleteMachine(m);
            ductsDirty = true;
            RefreshDuctLooks();
        }

        /// <summary>default_unfasten_wrench: bolted machines join the nets, unbolted ones drop out.</summary>
        public string PlumbWrench(Machine m)
        {
            PlumbState s = Plumb(m);
            if (s == null) return null;
            s.Anchored = !s.Anchored;
            ductsDirty = true;
            RefreshDuctLooks();
            Sfx("ratchet", m.Center);
            return s.Anchored ? m.Name + " прикручен к полу." : m.Name + " откручен.";
        }

        /// <summary>simple_rotation (alt-click): a quarter turn clockwise, the pipes turn with it.</summary>
        public string PlumbRotate(Machine m)
        {
            PlumbState s = Plumb(m);
            if (s == null) return null;
            if (s.Anchored && IsPlumb(s, "bottler")) return "Он прикручен к полу!";   // bottler/can_be_rotated
            s.Dir = s.Dir == 2 ? 8 : s.Dir == 8 ? 1 : s.Dir == 1 ? 4 : 2;
            m.Info.dir = s.Dir;
            if (m.ObjIndex >= 0) Map.File.objects[m.ObjIndex].dir = s.Dir;
            ductsDirty = true;
            RefreshDuctLooks();
            return m.Name + " повёрнут: " + PlumbDirName(s.Dir) + ".";
        }

        static string PlumbDirName(int d) { return d == 1 ? "на север" : d == 2 ? "на юг" : d == 4 ? "на восток" : "на запад"; }
        static string PipeSides(int mask)
        {
            List<string> l = new List<string>();
            if ((mask & DuctN) != 0) l.Add("север"); if ((mask & DuctS) != 0) l.Add("юг"); if ((mask & DuctE) != 0) l.Add("восток"); if ((mask & DuctW) != 0) l.Add("запад");
            return l.Count == 0 ? "—" : string.Join(", ", l.ToArray());
        }
        public string PlumbPipesText(Machine m) { return "подача: " + PipeSides(Supplies(m)) + "; приём: " + PipeSides(Demands(m)); }

        /// <summary>A click on a plumbing machine with what is in hand. "" opens its window.</summary>
        public string UsePlumbing(CrewMember c, Machine m, ItemEntity held)
        {
            PlumbState s = Plumb(m);
            if (s == null) return "";
            if (held == null) return "";
            string t = held.Def.type;
            if (held.Def.tool == "wrench") return PlumbWrench(m);
            if (t.StartsWith("/obj/item/plunger"))
            {
                // plunger_act: reagents.reaction(turf, TOUCH) and clear
                if (m.Chem.Total <= 0f) return m.Name + " и так пуст.";
                WetFromReagents(new Int2(m.X, m.Y), m.Chem.Amount(Chem.Water), m.Chem.Amount("/datum/reagent/lube"));
                AddMess(new Int2(m.X, m.Y), "fx_bm_drip1");
                m.Chem.Clear();
                return "Вы яростно прочищаете " + m.Name + " вантузом — всё выливается на пол.";
            }
            if (held.Def.tool == "welder" || IsPlumbRcd(held.Def))
            {
                if (s.Anchored) return m.Name + " сначала нужно открутить!";
                string name = m.Name;
                RemovePlumber(m);
                Sfx(IsPlumbRcd(held.Def) ? "button" : "welder", new Vector2(m.X + 0.5f, m.Y + 0.5f));
                return IsPlumbRcd(held.Def) ? "Конструктор разбирает " + name + "." : "Вы разрезаете " + name + " на части.";
            }
            ReagentHolder h = HolderOf(held);
            if (h != null && IsBeakerLike(held.Def))
            {
                float per = Mathf.Max(5f, held.Def.transfer);
                if (s.Kind.type.EndsWith("/input"))
                {
                    // REFILLABLE: pour in
                    if (h.Total <= 0.01f) return ItemName(held) + ": пусто.";
                    if (m.Chem.Free <= 0.01f) return m.Name + " полон.";
                    float moved = h.TransferTo(m.Chem, per);
                    return "Вы переливаете " + moved.ToString("0.#") + " ед. во " + m.Name + " (" + Mathf.RoundToInt(m.Chem.Total) + "/" + Mathf.RoundToInt(m.Chem.Volume) + ").";
                }
                if (s.Kind.type.EndsWith("/output"))
                {
                    // DRAINABLE: fill the container
                    if (m.Chem.Total <= 0.01f) return m.Name + " пуст.";
                    if (h.Free <= 0.01f) return ItemName(held) + ": полно.";
                    float moved = m.Chem.TransferTo(h, per);
                    return "Вы набираете " + moved.ToString("0.#") + " ед. из " + m.Name + " в " + ItemName(held) + ".";
                }
            }
            return "";
        }

        public void SetSynth(Machine m, string reagent, int amount)
        {
            PlumbState s = Plumb(m);
            if (s == null) return;
            if (reagent != null && System.Array.IndexOf(SynthReagents, reagent) >= 0) s.Reagent = reagent;
            if (amount >= 0 && amount <= 5) s.Amount = amount;
            m.Chem.Clear();   // ui_act ends in reagents.clear_reagents()
        }

        // ------------------------------------------------------------ ducts

        /// <summary>A duct on a tile (RPD plumbing mode, a stack of ducts): it joins its neighbours at once.</summary>
        public string LayDuct(Int2 at)
        {
            if (!Map.InBounds(at.x, at.y) || Map.File.turfKind[Map.Index(at.x, at.y)] == StationFile.TurfWall) return "Сюда канал не положить.";
            int i = Map.Index(at.x, at.y);
            if (ductObj.ContainsKey(i)) return "Здесь уже есть канал.";
            StructureTemplate t = DuctLook("nduct");
            if (t == null) return "Нет образца канала.";
            StationObject n = new StationObject { type = DuctType, kind = "object", name = "канал для жидкостей", s = t.s, layer = 2.4f, dense = false, dir = 2, x = at.x, y = at.y };
            ductObj[i] = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= ductObj[i]) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            ductsDirty = true;
            RefreshDuctLooks();
            Sfx("button", new Vector2(at.x + 0.5f, at.y + 0.5f));
            return "Канал проложен.";
        }

        public bool RemoveDuct(Int2 at)
        {
            if (!Map.InBounds(at.x, at.y)) return false;
            int i = Map.Index(at.x, at.y), k;
            if (!ductObj.TryGetValue(i, out k)) return false;
            ductObj.Remove(i);
            Map.RemoveObject(k);
            ductsDirty = true;
            RefreshDuctLooks();
            if (ObjectsChanged != null) ObjectsChanged(at);
            return true;
        }

        /// <summary>A stack of ducts on a tile: a duct from it; on a duct: the wrench takes it up into a stack.</summary>
        public string DuctStackOn(CrewMember c, Int2 at, ItemEntity stack)
        {
            if (DuctAt(at)) return null;
            if (stack.Amount < 1) return null;
            string r = LayDuct(at);
            if (r != "Канал проложен.") return r;
            if (--stack.Amount <= 0) Destroy(stack);
            return r;
        }

        public string WrenchDuct(CrewMember c, Int2 at)
        {
            if (!RemoveDuct(at)) return null;
            ItemEntity st = SpawnItem(DuctStack, new Vector2(at.x + 0.5f, at.y + 0.5f));   // drop_on_wrench
            if (st != null) st.Amount = 1;
            Sfx("ratchet", new Vector2(at.x + 0.5f, at.y + 0.5f));
            return "Вы откручиваете канал.";
        }

        StructureTemplate DuctLook(string state)
        {
            StructureTemplate t;
            if (ductLooks.TryGetValue(state, out t)) return t;
            t = TemplateFor(DuctType + "|" + state) ?? TemplateFor(DuctType);
            ductLooks[state] = t;
            return t;
        }

        /// <summary>connects: the ducts and the facing pipes of bolted machines around a duct.</summary>
        int DuctConnects(Int2 at)
        {
            int mask = 0;
            foreach (int d in new[] { DuctN, DuctS, DuctE, DuctW })
            {
                Int2 v = DirVec(d), o = new Int2(at.x + v.x, at.y + v.y);
                if (DuctAt(o)) { mask |= d; continue; }
                Machine m = MachineAt(o);
                PlumbState s = Plumb(m);
                if (s != null && s.Anchored && ((Demands(m) | Supplies(m)) & Turn180(d)) != 0) mask |= d;
            }
            return mask;
        }

        /// <summary>update_icon_state: "nduct" and _n _s _e _w for each connected side.</summary>
        void RefreshDuctLooks()
        {
            foreach (KeyValuePair<int, int> kv in ductObj)
            {
                Int2 at = new Int2(kv.Key % Map.Width, kv.Key / Map.Width);
                int mask = DuctConnects(at);
                string st = "nduct" + ((mask & DuctN) != 0 ? "_n" : "") + ((mask & DuctS) != 0 ? "_s" : "") + ((mask & DuctE) != 0 ? "_e" : "") + ((mask & DuctW) != 0 ? "_w" : "");
                StructureTemplate t = DuctLook(st);
                StationObject o = Map.File.objects[kv.Value];
                if (t != null && o.s != t.s) { o.s = t.s; if (ObjectsChanged != null) ObjectsChanged(at); }
            }
        }

        /// <summary>The ductnets: ducts joined side to side, and the bolted machines whose pipes face them.</summary>
        void RebuildDuctNets()
        {
            ductsDirty = false;
            ductNet.Clear();
            plumbNets.Clear();
            netSuppliers.Clear();
            foreach (int start in ductObj.Keys)
            {
                if (ductNet.ContainsKey(start)) continue;
                int id = netSuppliers.Count;
                netSuppliers.Add(new List<Machine>());
                Queue<int> q = new Queue<int>();
                q.Enqueue(start);
                ductNet[start] = id;
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    int x = i % Map.Width, y = i / Map.Width;
                    foreach (int d in new[] { DuctN, DuctS, DuctE, DuctW })
                    {
                        Int2 v = DirVec(d);
                        if (!Map.InBounds(x + v.x, y + v.y)) continue;
                        int j = Map.Index(x + v.x, y + v.y);
                        if (ductObj.ContainsKey(j) && !ductNet.ContainsKey(j)) { ductNet[j] = id; q.Enqueue(j); }
                    }
                }
            }
            foreach (KeyValuePair<Machine, PlumbState> kv in plumbs)
            {
                Machine m = kv.Key;
                if (!kv.Value.Anchored) continue;
                int sup = Supplies(m), dem = Demands(m);
                foreach (int d in new[] { DuctN, DuctS, DuctE, DuctW })
                {
                    if (((sup | dem) & d) == 0) continue;
                    Int2 v = DirVec(d), o = new Int2(m.X + v.x, m.Y + v.y);
                    if (!Map.InBounds(o.x, o.y)) continue;
                    int net;
                    if (ductNet.TryGetValue(Map.Index(o.x, o.y), out net)) { }
                    else
                    {
                        // direct_connect: a machine right next to it, supply facing demand
                        Machine other = MachineAt(o);
                        PlumbState os = Plumb(other);
                        if (os == null || !os.Anchored || other == m) continue;
                        int back = Turn180(d);
                        bool fits = ((sup & d) != 0 && (Demands(other) & back) != 0) || ((dem & d) != 0 && (Supplies(other) & back) != 0);
                        if (!fits) continue;
                        Dictionary<int, int> on;
                        if (plumbNets.TryGetValue(other, out on) && on.ContainsKey(back)) net = on[back];
                        else { net = netSuppliers.Count; netSuppliers.Add(new List<Machine>()); }
                    }
                    Dictionary<int, int> mine;
                    if (!plumbNets.TryGetValue(m, out mine)) { mine = new Dictionary<int, int>(); plumbNets[m] = mine; }
                    mine[d] = net;
                    if ((sup & d) != 0 && !netSuppliers[net].Contains(m)) netSuppliers[net].Add(m);
                }
            }
        }

        /// <summary>The net on a machine's pipe (-1: none), for the window and the tests.</summary>
        public int PlumbNetOn(Machine m, int dir)
        {
            if (ductsDirty) RebuildDuctNets();
            Dictionary<int, int> l;
            int n;
            return plumbNets.TryGetValue(m, out l) && l.TryGetValue(dir, out n) ? n : -1;
        }

        // ------------------------------------------------------------ part 2: filter, splitter, disposer, acclimator, reaction chamber

        static bool IsPlumb(PlumbState s, string what) { return s != null && s.Kind.type.EndsWith("/" + what); }

        /// <summary>get_original_direction: which pipe it was while the machine faced south.</summary>
        int OriginalDir(Machine m, int dir)
        {
            PlumbState s = Plumb(m);
            foreach (int d in new[] { DuctN, DuctS, DuctE, DuctW }) if (TurnConnects(d, s.Dir) == dir) return d;
            return dir;
        }

        /// <summary>The supplier's pipe on a net, as it was facing south (ducts[A] == net).</summary>
        int SupplierPipe(Machine m, int net)
        {
            Dictionary<int, int> l;
            if (!plumbNets.TryGetValue(m, out l)) return 0;
            int sup = Supplies(m);
            foreach (KeyValuePair<int, int> kv in l) if (kv.Value == net && (sup & kv.Key) != 0) return OriginalDir(m, kv.Key);
            return 0;
        }

        /// <summary>filter/can_give_in_direction: south (straight) what neither list takes, east (left) and west (right)
        /// their own lists.</summary>
        static bool FilterPasses(PlumbState s, int dir, string reagent)
        {
            if (dir == DuctS) return !s.Left.Contains(reagent) && !s.Right.Contains(reagent);
            if (dir == DuctW) return s.Right.Contains(reagent);
            if (dir == DuctE) return s.Left.Contains(reagent);
            return false;
        }

        /// <summary>can_give, by the supplier's kind.</summary>
        bool PlumbCanGive(Machine m, float amount, string reagent, int net)
        {
            if (amount <= 0f || m.Chem == null) return false;
            bool has = reagent != null ? m.Chem.Amount(reagent) > 0f : m.Chem.Total > 0f;
            if (!has) return false;
            PlumbState s = Plumb(m);
            if (IsPlumb(s, "filter"))
            {
                int dir = SupplierPipe(m, net);
                if (dir == 0) return false;
                return reagent == null || FilterPasses(s, dir, reagent);
            }
            if (IsPlumb(s, "splitter"))
            {
                // the batches alternate: straight while turn_straight, then the side
                int dir = SupplierPipe(m, net);
                if (dir == DuctS && s.TurnStraight && s.Straight <= amount) { s.TurnStraight = false; return true; }
                if (dir == DuctE && !s.TurnStraight && s.Side <= amount) { s.TurnStraight = true; return true; }
                return false;
            }
            if (IsPlumb(s, "acclimator") || IsPlumb(s, "reaction_chamber")) return s.Emptying;
            return true;
        }

        /// <summary>trans_id_to: one reagent only.</summary>
        static float TransferId(ReagentHolder from, ReagentHolder to, string id, float amount)
        {
            float take = Mathf.Min(amount, from.Amount(id), to.Free);
            if (take <= 0f) return 0f;
            float t = from.Temperature;
            from.Remove(id, take);
            return to.Add(id, take, t);
        }

        /// <summary>transfer_to, by the supplier's kind.</summary>
        void PlumbGive(Machine m, Machine target, float amount, string reagent, int net)
        {
            PlumbState s = Plumb(m);
            if (IsPlumb(s, "splitter"))
            {
                int dir = SupplierPipe(m, net);
                if (dir == DuctS && amount >= s.Straight) amount = s.Straight;
                if (dir == DuctE && amount >= s.Side) amount = s.Side;
            }
            if (IsPlumb(s, "filter") && reagent == null)
            {
                int dir = SupplierPipe(m, net);
                foreach (ReagentAmount a in m.Chem.List.ToArray())
                {
                    if (!FilterPasses(s, dir, a.id)) continue;
                    float next = a.amount < amount ? amount - a.amount : 0f;
                    TransferId(m.Chem, target.Chem, a.id, amount);
                    amount = next;
                    if (amount <= 0f) break;
                }
                return;
            }
            if (reagent != null) TransferId(m.Chem, target.Chem, reagent, amount);
            else m.Chem.TransferTo(target.Chem, amount);
        }

        /// <summary>process_request: who on the net can give, and an equal share from each.</summary>
        void PlumbRequest(Machine m, int pipe, float amount, string reagent)
        {
            List<Machine> valid = new List<Machine>();
            foreach (Machine x in netSuppliers[pipe]) if (x != m && PlumbCanGive(x, amount, reagent, pipe)) valid.Add(x);
            foreach (Machine give in valid) PlumbGive(give, m, amount / valid.Count, reagent, pipe);
        }

        /// <summary>send_request on one demand pipe; the reaction chamber asks for what its recipe still lacks.</summary>
        void PlumbSendRequest(Machine m, PlumbState s, int pipe)
        {
            if (!IsPlumb(s, "reaction_chamber")) { PlumbRequest(m, pipe, PlumbTransfer, null); return; }
            if (s.Emptying || s.Required.Count == 0) return;
            foreach (KeyValuePair<string, float> rq in s.Required)
            {
                float have = m.Chem.Amount(rq.Key);
                if (have < rq.Value) { PlumbRequest(m, pipe, Mathf.Min(rq.Value - have, PlumbTransfer), rq.Key); return; }
            }
            // every reagent is in: it may react now, then it empties
            m.Chem.NoReact = false;
            m.Chem.HandleReactions();
            s.Emptying = true;
            ChamberCheck(m, s);
        }

        /// <summary>reaction_chamber/on_reagent_change: emptied → back to holding.</summary>
        static void ChamberCheck(Machine m, PlumbState s)
        {
            if (m.Chem.Total <= 0.0001f && s.Emptying) { s.Emptying = false; m.Chem.NoReact = true; }
        }

        public void SetFilter(Machine m, string reagent, bool left, bool add)
        {
            PlumbState s = Plumb(m);
            if (s == null || reagent == null) return;
            List<string> l = left ? s.Left : s.Right;
            if (add) { if (!l.Contains(reagent)) l.Add(reagent); } else l.Remove(reagent);
        }

        public void SetSplitter(Machine m, int straight, int side)
        {
            PlumbState s = Plumb(m);
            if (s == null) return;
            if (straight > 0) s.Straight = Mathf.Clamp(straight, 1, 9);   // max_transfer 9
            if (side > 0) s.Side = Mathf.Clamp(side, 1, 9);
        }

        public void SetAcclimator(Machine m, float target, float diff, bool toggle)
        {
            PlumbState s = Plumb(m);
            if (s == null) return;
            if (target >= 0f) s.Target = Mathf.Clamp(target, 0f, 1000f);
            if (diff >= 0f) s.Allowed = Mathf.Clamp(diff, 0f, 1000f);
            if (toggle) s.Enabled = !s.Enabled;
        }

        public void SetChamberRecipe(Machine m, string reagent, float amount)
        {
            PlumbState s = Plumb(m);
            if (s == null || reagent == null) return;
            if (amount <= 0f) s.Required.Remove(reagent);
            else if (!s.Required.ContainsKey(reagent)) s.Required[reagent] = amount;
        }

        // ------------------------------------------------------------ part 3: chemical press, bottler, grinder

        public static int PressMax(string product) { return product == "patch" ? 40 : product == "bottle" ? 30 : 50; }

        public void SetPress(Machine m, string product, int volume, string name)
        {
            PlumbState s = Plumb(m);
            if (s == null) return;
            if (product == "pill" || product == "patch" || product == "bottle") s.Product = product;
            if (volume > 0) s.Volume = volume;
            s.Volume = Mathf.Clamp(s.Volume, 5, PressMax(s.Product));   // min_volume 5
            if (name != null) s.ProductName = name;
        }

        public void SetBottler(Machine m, int amount)
        {
            PlumbState s = Plumb(m);
            if (s == null) return;
            s.Wanted = Mathf.Clamp(amount, 1, 100);
            m.Chem.Clear();   // interact(): reagents.clear_reagents()
        }

        void PressProcess(Machine m, PlumbState s)
        {
            if (m.Chem.Total >= s.Volume)
            {
                ReagentHolder p = new ReagentHolder(s.Volume);
                m.Chem.TransferTo(p, s.Volume);
                s.Stored.Add(p);
            }
            if (s.Stored.Count == 0) return;
            int pills = 0;
            List<ItemEntity> here = ItemsAt(new Int2(m.X, m.Y));
            if (here != null) foreach (ItemEntity e in here) if (e.Def.type.StartsWith("/obj/item/reagent_containers/pill")) pills++;
            if (pills >= 50) return;   // max_floor_products
            ReagentHolder next = s.Stored[0];
            s.Stored.RemoveAt(0);
            string t = ProductType(s.Product);
            ItemDef d = Content.Item(t) ?? Content.ItemLike(t);
            if (d == null) return;
            ItemEntity it = SpawnItem(d, m.Center + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.3f), true);
            it.Chem = new ReagentHolder(Mathf.Max(next.Total, d.volume));
            next.TransferTo(it.Chem, next.Total);
            it.Label = (s.ProductName ?? "").Trim() + " " + ProductWord[s.Product];
        }

        static Int2 Step(Int2 c, int dir) { Int2 v = DirVec(dir); return new Int2(c.x + v.x, c.y + v.y); }

        void MoveItemTo(ItemEntity e, Int2 cell)
        {
            RemoveFromCell(e);
            e.Pos = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            AddToCell(e);
        }

        /// <summary>bottler/process with its setDir tiles: in behind, out ahead, full ones to the side.</summary>
        void BottlerProcess(Machine m, PlumbState s)
        {
            if (m.Chem.Total < s.Wanted || !s.Anchored) return;
            Int2 at = new Int2(m.X, m.Y);
            int d = s.Dir;
            Int2 good = Step(at, d), input = Step(at, Turn180(d));
            Int2 bad = Step(at, d == 1 ? DuctE : d == 2 ? DuctW : d == 8 ? DuctN : DuctS);
            List<ItemEntity> l = ItemsAt(input);
            if (l == null || l.Count == 0) return;
            ItemEntity e = l[Mathf.Min(l.Count - 1, Mathf.FloorToInt(Random01 * l.Count))];   // pick(inputspot.contents)
            string t = e.Def.type;
            if (t.StartsWith("/obj/item/reagent_containers") && !t.StartsWith("/obj/item/reagent_containers/hypospray/medipen"))
            {
                ReagentHolder h = HolderOf(e);
                if (h != null && h.Total + s.Wanted <= h.Volume)
                {
                    m.Chem.TransferTo(h, s.Wanted);
                    MoveItemTo(e, good);
                    return;
                }
                MoveItemTo(e, bad);   // the glass was full
                return;
            }
            if (IsSlimeExtract(e.Def)) { MoveItemTo(e, good); m.Chem.TransferTo(HolderOf(e), s.Wanted); }
        }

        /// <summary>grinder_chemical/grind: an item on it is juiced if it has juice_results, otherwise ground.</summary>
        void GrinderProcess(Machine m)
        {
            if (!Powered(m) || m.Chem.Free <= 0f) return;
            List<ItemEntity> l = ItemsAt(new Int2(m.X, m.Y));
            if (l == null) return;
            foreach (ItemEntity e in l.ToArray())
            {
                if (m.Chem.Free <= 0f) break;
                bool juice = e.Def.juice != null && e.Def.juice.Length > 0;
                if (!juice && (e.Def.grind == null || e.Def.grind.Length == 0)) continue;
                foreach (ReagentAmount a in GrindYield(e, juice)) m.Chem.Add(a.id, a.amount, AtmosGrid.T20C);
                if (e.Chem != null && e.Chem.Total > 0f) e.Chem.TransferTo(m.Chem, e.Chem.Total);
                Destroy(e);
            }
        }

        /// <summary>fermenter/ferment: grown produce with a distill_reagent becomes potency × 0.25 u of it.</summary>
        void FermenterProcess(Machine m)
        {
            if (!Powered(m) || m.Chem.Free <= 0f) return;
            List<ItemEntity> l = ItemsAt(new Int2(m.X, m.Y));
            if (l == null) return;
            foreach (ItemEntity e in l.ToArray())
            {
                if (m.Chem.Free <= 0f) break;
                if (!e.Def.type.StartsWith("/obj/item/reagent_containers/food/snacks/grown") || string.IsNullOrEmpty(e.Def.distill) || Chem.Get(e.Def.distill) == null) continue;
                SeedDef sd = Botany.SeedOfProduct(e.Def.type);
                PlantSeed seed = e.Seed ?? (sd != null ? PlantSeed.Of(sd) : null);
                float amount = (seed != null ? seed.Potency : 10) * 0.25f;
                m.Chem.Add(e.Def.distill, amount, AtmosGrid.T20C);
                Destroy(e);
            }
        }

        // ------------------------------------------------------------ machines with a plumbing component

        static readonly PlumbKind TrayPlumb = new PlumbKind { type = "/obj/machinery/hydroponics/constructable", name = "Гидропонный лоток", buffer = 20f, demand = DuctN | DuctS | DuctE | DuctW };
        static readonly PlumbKind MedipenPlumb = new PlumbKind { type = "/obj/machinery/medipen_refiller", name = "Заправщик медипенов", buffer = 200f, demand = DuctN };
        int plumbAdoptedAt = -1;

        /// <summary>Trays and medipen refillers (on the map or built later) join the ductnets like plumbing machines.</summary>
        void AdoptPlumbers()
        {
            if (plumbAdoptedAt == Machines.Count) return;
            plumbAdoptedAt = Machines.Count;
            foreach (Machine m in Machines)
            {
                if (plumbs.ContainsKey(m)) continue;
                if (m.Cls == "hydro_tray" && m.Plant != null && m.Type.StartsWith("/obj/machinery/hydroponics/constructable"))
                {
                    m.Chem = m.Plant.Nutri;
                    plumbs[m] = new PlumbState { Kind = TrayPlumb, Anchored = true };
                    ductsDirty = true;
                }
                else if (m.Cls == "medipen_refiller")
                {
                    if (m.Chem == null) m.Chem = new ReagentHolder(MedipenPlumb.buffer);   // 100 + 100 × the matter bin's rating
                    plumbs[m] = new PlumbState { Kind = MedipenPlumb, Anchored = true };
                    ductsDirty = true;
                }
            }
        }

        /// <summary>medipen_refiller allowed: the medipen kinds it refills and the reagent each needs (10 u).</summary>
        static readonly Dictionary<string, string> MedipenRefills = new Dictionary<string, string>
        {
            { "/obj/item/reagent_containers/hypospray/medipen", "/datum/reagent/medicine/epinephrine" },
            { "/obj/item/reagent_containers/hypospray/medipen/ekit", "/datum/reagent/medicine/epinephrine" },
            { "/obj/item/reagent_containers/hypospray/medipen/firelocker", "/datum/reagent/medicine/oxandrolone" },
            { "/obj/item/reagent_containers/hypospray/medipen/stimpack", "/datum/reagent/medicine/ephedrine" },
            { "/obj/item/reagent_containers/hypospray/medipen/blood_loss", "/datum/reagent/medicine/coagulant/weak" },
        };
        readonly Dictionary<Machine, string> medipenPending = new Dictionary<Machine, string>();

        /// <summary>medipen_refiller/attackby: an open container pours in; an empty medipen of a known kind is taken and a
        /// full one of that kind comes out 2 s later for 10 u of its reagent.</summary>
        public string UseMedipenRefiller(CrewMember c, Machine m, ItemEntity held)
        {
            AdoptPlumbers();
            if (m.Chem == null) m.Chem = new ReagentHolder(MedipenPlumb.buffer);
            if (medipenPending.ContainsKey(m)) return "Машина занята.";
            if (held == null) return "Заправщик медипенов: " + Mathf.RoundToInt(m.Chem.Total) + "/" + Mathf.RoundToInt(m.Chem.Volume) + " ед." + (m.Chem.Total > 0f ? " " + m.Chem.Describe() : "");
            string t = held.Def.type;
            if (t.StartsWith("/obj/item/plunger")) { m.Chem.Clear(); return "Вы прочищаете " + m.Name + " вантузом."; }
            if (IsBeakerLike(held.Def))
            {
                ReagentHolder h = HolderOf(held);
                float units = h.TransferTo(m.Chem, Mathf.Max(5f, held.Def.transfer));
                return units > 0f ? "Вы переливаете " + units.ToString("0.#") + " ед. раствора в " + m.Name + "." : m.Name + " полон.";
            }
            if (t.StartsWith("/obj/item/reagent_containers/hypospray/medipen"))
            {
                string need;
                if (!MedipenRefills.TryGetValue(t, out need)) return "Ошибка! Неизвестная схема.";
                if (held.Chem != null && held.Chem.Total > 0.01f) return "Медипен уже заполнен.";
                if (m.Chem.Amount(need) < 10f) return "Не хватает реагентов для заправки.";
                medipenPending[m] = t;
                m.Timer = 2f;   // addtimer(refill, 20)
                Destroy(held);
                Sfx("button", m.Center);
                return "Заправщик принимает медипен…";
            }
            return null;
        }

        void TickMedipenRefillers(float dt)
        {
            if (medipenPending.Count == 0) return;
            foreach (Machine m in new List<Machine>(medipenPending.Keys))
            {
                m.Timer -= dt;
                if (m.Timer > 0f) continue;
                string t = medipenPending[m];
                medipenPending.Remove(m);
                m.Chem.Remove(MedipenRefills[t], 10f);
                SpawnItem(t, m.Center);   // new P.type(loc): a full pen
                Sfx("ding", m.Center);
            }
        }

        // ------------------------------------------------------------ processing

        void TickPlumbing(float dt)
        {
            AdoptPlumbers();
            TickMedipenRefillers(dt);
            if (plumbs.Count == 0) return;
            if (ductsDirty) RebuildDuctNets();
            plumbMachineTimer += dt;
            if (plumbMachineTimer >= 2f)
            {
                // SSmachines (2 s): the machines' own process
                plumbMachineTimer -= 2f;
                foreach (KeyValuePair<Machine, PlumbState> kv in plumbs)
                {
                    PlumbState s = kv.Value;
                    Machine m = kv.Key;
                    if (IsPlumb(s, "synthesizer"))
                    {
                        if (s.Reagent == null || s.Amount <= 0 || !Powered(m)) continue;
                        if (m.Chem.Total >= s.Amount) continue;   // otherwise we get leftovers
                        if (Chem.Get(s.Reagent) == null) continue;
                        m.Chem.Add(s.Reagent, s.Amount, AtmosGrid.T20C);
                    }
                    else if (IsPlumb(s, "pill_press")) { if (Powered(m)) PressProcess(m, s); }
                    else if (IsPlumb(s, "bottler")) { if (Powered(m)) BottlerProcess(m, s); }
                    else if (IsPlumb(s, "disposer"))
                    {
                        if (Powered(m) && m.Chem.Total > 0f) m.Chem.RemoveAny(10f);   // disposal_rate
                    }
                    else if (IsPlumb(s, "acclimator"))
                    {
                        ReagentHolder h = m.Chem;
                        if (!Powered(m) || !s.Enabled || h.Total <= 0f || Mathf.Approximately(h.Temperature, s.Target))
                        {
                            if (h.Total <= 0f) s.Emptying = false;
                            continue;
                        }
                        if (!s.Emptying)
                        {
                            if (h.Temperature >= s.Target && s.Target + s.Allowed >= h.Temperature) s.Emptying = true;
                            if (h.Temperature <= s.Target && s.Target - s.Allowed <= h.Temperature) s.Emptying = true;
                        }
                        // adjust_thermal_energy((target − T) × 0.1 × SPECIFIC_HEAT_DEFAULT × volume): ΔT = (target − T) × 0.1
                        h.Temperature += (s.Target - h.Temperature) * 0.1f;
                        h.HandleReactions();
                    }
                }
            }
            fluidTimer += dt;
            if (fluidTimer < 1f) return;
            fluidTimer -= 1f;
            // SSfluids (1 s): plumbing/process → send_request on every demand pipe while not full
            foreach (KeyValuePair<Machine, Dictionary<int, int>> kv in plumbNets)
            {
                Machine m = kv.Key;
                PlumbState s = Plumb(m);
                if (m.Chem == null || s == null || m.Chem.Total >= m.Chem.Volume) continue;
                if (IsPlumb(s, "acclimator") && s.Emptying) continue;   // acclimator/process: not while emptying
                int dem = Demands(m);
                foreach (KeyValuePair<int, int> pipe in kv.Value)
                    if ((dem & pipe.Key) != 0) PlumbSendRequest(m, s, pipe.Value);
            }
            foreach (KeyValuePair<Machine, PlumbState> kv in plumbs)
            {
                if (IsPlumb(kv.Value, "reaction_chamber")) ChamberCheck(kv.Key, kv.Value);
                if (IsPlumb(kv.Value, "grinder_chemical")) GrinderProcess(kv.Key);   // Crossed → grind, checked every second here
                if (IsPlumb(kv.Value, "fermenter")) FermenterProcess(kv.Key);
            }
        }
    }
}
