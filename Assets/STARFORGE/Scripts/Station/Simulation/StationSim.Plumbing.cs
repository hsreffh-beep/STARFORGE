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

        public class PlumbState { public PlumbKind Kind; public bool Anchored; public int Dir = 2; public string Reagent; public int Amount = 1; }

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

        // ------------------------------------------------------------ processing

        void TickPlumbing(float dt)
        {
            if (plumbs.Count == 0) return;
            if (ductsDirty) RebuildDuctNets();
            plumbMachineTimer += dt;
            if (plumbMachineTimer >= 2f)
            {
                // SSmachines (2 s): synthesizer/process
                plumbMachineTimer -= 2f;
                foreach (KeyValuePair<Machine, PlumbState> kv in plumbs)
                {
                    PlumbState s = kv.Value;
                    if (!s.Kind.type.EndsWith("/synthesizer") || s.Reagent == null || s.Amount <= 0 || !Powered(kv.Key)) continue;
                    if (kv.Key.Chem.Total >= s.Amount) continue;   // otherwise we get leftovers
                    if (Chem.Get(s.Reagent) == null) continue;
                    kv.Key.Chem.Add(s.Reagent, s.Amount, AtmosGrid.T20C);
                }
            }
            fluidTimer += dt;
            if (fluidTimer < 1f) return;
            fluidTimer -= 1f;
            // SSfluids (1 s): plumbing/process → send_request on every demand pipe while not full
            foreach (KeyValuePair<Machine, Dictionary<int, int>> kv in plumbNets)
            {
                Machine m = kv.Key;
                if (m.Chem == null || m.Chem.Total >= m.Chem.Volume) continue;
                int dem = Demands(m);
                foreach (KeyValuePair<int, int> pipe in kv.Value)
                {
                    if ((dem & pipe.Key) == 0) continue;
                    List<Machine> valid = netSuppliers[pipe.Value].FindAll(x => x != m && x.Chem != null && x.Chem.Total > 0f);   // can_give
                    foreach (Machine give in valid) give.Chem.TransferTo(m.Chem, PlumbTransfer / valid.Count);   // transfer_to → trans_to
                }
            }
        }
    }
}
