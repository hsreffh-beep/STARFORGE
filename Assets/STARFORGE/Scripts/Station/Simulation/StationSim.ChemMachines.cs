using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM chemistry machines (code/modules/reagents/chemistry/machinery):
    ///   ChemMaster 3000 (and the kitchen CondiMaster) — a beaker slot and a 100 u buffer (two beakers on its board);
    ///   reagents move beaker ↔ buffer, the buffer becomes up to 20 pills (≤50 u each), patches (≤40 u), bottles (≤30 u),
    ///   or condiment packs (≤10 u) and bottles (≤50 u); the mode sends unwanted reagents back or destroys them.
    ///   All-In-One Grinder — up to 10 items and a beaker; grinding (6 s) adds each item's grind_results and its own
    ///   reagents, juicing (5 s) its juice_results; produce gives its nutriment, stacks multiply by their size, inedible
    ///   plants give their potency; mixing turns 15 u milk into butter and egg yolk into mayonnaise.
    ///   Chem heater — a beaker driven towards the target temperature by 10 % of the gap every 2 s, reactions follow.
    /// </summary>
    public partial class StationSim
    {
        public const float ChemMasterBuffer = 100f;   // two /obj/item/reagent_containers/glass/beaker (50 u) on the board
        public const int GrinderLimit = 10, MilkToButter = 15;

        static readonly KeyValuePair<string, string>[] ChemMachineTypes =
        {
            new KeyValuePair<string, string>("/obj/machinery/chem_master", "chem_master"),
            new KeyValuePair<string, string>("/obj/machinery/reagentgrinder", "grinder"),
            new KeyValuePair<string, string>("/obj/machinery/chem_heater", "chem_heater"),
        };

        public static bool IsCondiMaster(Machine m) { return m.Type != null && m.Type.Contains("condimaster"); }

        void InitChemMachines()
        {
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (Map.Removed[k]) continue;
                foreach (KeyValuePair<string, string> kv in ChemMachineTypes)
                {
                    if (!Kitchen.IsA(o.type, kv.Key)) continue;
                    Machine at = MachineAt(new Int2(o.x, o.y));
                    if (at != null && at.ObjIndex == k) { at.Cls = kv.Value; Prepare(at); break; }
                    string name = kv.Value == "chem_master" ? (o.type.Contains("condimaster") ? "CondiMaster Neo" : "ChemMaster 3000") : kv.Value == "grinder" ? "All-In-One Grinder" : "Chemical Heater";
                    StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = kv.Value, type = o.type, name = name, obj = k, dir = o.dir };
                    Machine m = new Machine { Cls = kv.Value, Type = o.type, X = o.x, Y = o.y, Name = name, Info = sm, ObjIndex = k };
                    m.Area = Map.File.area[Map.Index(o.x, o.y)];
                    Prepare(m);
                    RegisterMachine(m);
                    break;
                }
            }
        }

        void Prepare(Machine m)
        {
            if (m.Cls == "chem_master") m.Chem = new ReagentHolder(ChemMasterBuffer);
            if (m.Cls == "chem_heater") { m.Target = 300f; m.On = false; }
        }

        public static bool IsBeakerLike(ItemDef d)
        {
            return d != null && d.volume > 0f && (d.type.StartsWith("/obj/item/reagent_containers/glass") || d.type.StartsWith("/obj/item/reagent_containers/food/drinks") || d.type.StartsWith("/obj/item/reagent_containers/food/condiment"));
        }

        /// <summary>A beaker into the slot (the one inside comes back to the hand).</summary>
        public string InsertBeaker(CrewMember c, Machine m, ItemEntity e)
        {
            if (!IsBeakerLike(e.Def)) return null;
            Unhold(c, e);
            RemoveFromCell(e);
            if (e.Chem == null) e.Chem = new ReagentHolder(e.Def.volume);
            ItemEntity old = m.Beaker;
            m.Beaker = e;
            e.Container = m;
            if (old != null) { old.Container = null; old.Pos = c.Position; AddToCell(old); PickUp(c, old); }
            Sfx("tap", m.Center);
            return e.Def.name + " вставлен в " + m.Name + (old != null ? ", прежний — в руке." : ".");
        }

        public string EjectBeaker(CrewMember c, Machine m)
        {
            if (m.Beaker == null) return "Внутри нет ёмкости.";
            ItemEntity e = m.Beaker;
            m.Beaker = null;
            e.Container = null;
            e.Pos = OutputPos(m);
            AddToCell(e);
            if (c != null && c.HeldItem == null && (c.Position - m.Center).magnitude < 2.6f) PickUp(c, e);
            if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
            return e.Def.name + " извлечён.";
        }

        /// <summary>One reagent between holders, at most what fits.</summary>
        static float MoveReagent(ReagentHolder from, ReagentHolder to, string id, float amount)
        {
            if (from == null || to == null) return 0f;
            float take = Mathf.Min(amount, from.Amount(id), to.Free);
            if (take <= 0f) return 0f;
            from.Remove(id, take);
            to.Add(id, take, from.Temperature);
            return take;
        }

        // ------------------------------------------------------------ ChemMaster

        /// <summary>BM "transfer": beaker → buffer, or buffer → beaker (or, in destroy mode, buffer → nowhere).</summary>
        public string ChemTransfer(Machine m, string id, float amount, bool toBuffer)
        {
            ReagentDef d = Chem.Get(id);
            string n = d != null ? d.name : id;
            if (toBuffer)
            {
                if (m.Beaker == null || m.Beaker.Chem == null) return "Нет ёмкости.";
                float moved = MoveReagent(m.Beaker.Chem, m.Chem, id, amount);
                return moved > 0f ? n + ": " + Mathf.Round(moved * 10f) / 10f + " ед. в буфер." : "Буфер полон.";
            }
            if (m.Opened)   // destroy mode (BM mode 0)
            {
                float gone = m.Chem.Remove(id, amount);
                return n + ": " + Mathf.Round(gone * 10f) / 10f + " ед. уничтожено.";
            }
            if (m.Beaker == null || m.Beaker.Chem == null) return "Нет ёмкости — включите режим уничтожения или вставьте её.";
            float back = MoveReagent(m.Chem, m.Beaker.Chem, id, amount);
            return back > 0f ? n + ": " + Mathf.Round(back * 10f) / 10f + " ед. обратно в ёмкость." : "Ёмкость полна.";
        }

        public static readonly string[] ChemProducts = { "pill", "patch", "bottle" };
        public static readonly string[] CondiProducts = { "condimentPack", "condimentBottle" };

        public static float ProductCap(string kind)
        {
            switch (kind)
            {
                case "pill": return 50f;
                case "patch": return 40f;
                case "bottle": return 30f;
                case "condimentPack": return 10f;
                case "condimentBottle": return 50f;
            }
            return 0f;
        }

        static string ProductType(string kind)
        {
            switch (kind)
            {
                case "pill": return "/obj/item/reagent_containers/pill";
                case "patch": return "/obj/item/reagent_containers/pill/patch";
                case "bottle": return "/obj/item/reagent_containers/glass/bottle";
                case "condimentPack": return "/obj/item/reagent_containers/food/condiment/pack";
                case "condimentBottle": return "/obj/item/reagent_containers/food/condiment";
            }
            return null;
        }

        static readonly Dictionary<string, string> ProductWord = new Dictionary<string, string>
        {
            { "pill", "таблетка" }, { "patch", "пластырь" }, { "bottle", "бутылочка" }, { "condimentPack", "пакетик" }, { "condimentBottle", "бутылка" },
        };

        /// <summary>BM "create": amount items (1..20), each with vol_each = min(cap, buffer / amount), named after the main
        /// reagent ("(Nu)" on pills and patches), at the machine's output.</summary>
        public string ChemCreate(CrewMember c, Machine m, string kind, int amount, string name)
        {
            if (m.Chem == null || m.Chem.Total <= 0f) return "Буфер пуст.";
            bool condi = IsCondiMaster(m);
            if (condi ? System.Array.IndexOf(CondiProducts, kind) < 0 : System.Array.IndexOf(ChemProducts, kind) < 0) return null;
            amount = Mathf.Clamp(amount, 1, 20);
            float each = Mathf.Min(ProductCap(kind), m.Chem.Total / amount);
            each = Mathf.Floor(each * 10f) / 10f;
            if (each <= 0f) return "Слишком мало вещества.";
            ItemDef d = Content.Item(ProductType(kind)) ?? Content.ItemLike(ProductType(kind));
            if (d == null) return "Нет такого изделия.";
            if (string.IsNullOrEmpty(name)) name = m.Chem.Describe() + (kind == "pill" || kind == "patch" ? " (" + each + "u)" : "");
            Vector2 at = OutputPos(m);
            for (int i = 0; i < amount; i++)
            {
                ItemEntity e = SpawnItem(d, at + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.3f), true);
                e.Chem = new ReagentHolder(Mathf.Max(each, d.volume));
                e.Chem.List.Clear();
                m.Chem.TransferTo(e.Chem, each);
                e.Label = name + " " + ProductWord[kind];
            }
            Sfx("button", m.Center);
            if (c != null) c.Remember("сделал в " + m.Name + ": " + amount + " × " + ProductWord[kind]);
            return amount + " × " + ProductWord[kind] + " по " + each + " ед. — " + name + ".";
        }

        // ------------------------------------------------------------ grinder

        static bool Grindable(ItemDef d) { return d != null && ((d.grind != null && d.grind.Length > 0) || (d.juice != null && d.juice.Length > 0)); }

        /// <summary>attackby: a beaker goes to the slot, anything with grind or juice results into the hopper (10 at most).</summary>
        public string GrinderInsert(CrewMember c, Machine m, ItemEntity e)
        {
            if (IsBeakerLike(e.Def) && !Grindable(e.Def)) return InsertBeaker(c, m, e);
            if (!Grindable(e.Def)) return "Это нельзя ни размолоть, ни выжать.";
            if (m.Contents.Count >= GrinderLimit) return m.Name + " заполнен!";
            Unhold(c, e);
            RemoveFromCell(e);
            m.Contents.Add(e);
            e.Container = m;
            Sfx("tap", m.Center);
            return e.Def.name + " — в бункер (" + m.Contents.Count + "/" + GrinderLimit + ").";
        }

        /// <summary>What an item gives: BM on_grind / on_juice (nutriment for produce, potency for inedible plants, × stack size).</summary>
        List<ReagentAmount> GrindYield(ItemEntity e, bool juice)
        {
            ReagentAmount[] src = juice ? e.Def.juice : e.Def.grind;
            List<ReagentAmount> l = new List<ReagentAmount>();
            if (src == null) return l;
            bool produce = e.Def.type.StartsWith("/obj/item/reagent_containers/food/snacks/grown");
            float nutriment = produce && e.Chem != null ? e.Chem.Amount("/datum/reagent/consumable/nutriment") : 0f;
            bool inedible = e.Def.type.StartsWith("/obj/item/grown");
            foreach (ReagentAmount a in src)
            {
                float amt = a.amount;
                if (produce) amt = nutriment;
                else if (inedible) amt = e.Seed != null ? e.Seed.Potency : 20f;
                else if (e.Def.stack > 0) amt *= Mathf.Max(1, e.Amount);
                if (amt > 0f) l.Add(new ReagentAmount { id = a.id, amount = amt });
            }
            if (produce && e.Chem != null && l.Count > 0) { e.Chem.Remove("/datum/reagent/consumable/nutriment", 9999f); e.Chem.Remove("/datum/reagent/consumable/nutriment/vitamin", 9999f); }
            return l;
        }

        /// <summary>grind() / juice(): every item with results empties into the beaker until it is full (BM 6 s / 5 s per run).</summary>
        public string GrinderRun(CrewMember c, Machine m, bool juice)
        {
            if (m.Beaker == null || m.Beaker.Chem == null) return "Нет ёмкости для результата.";
            if (!Powered(m)) return m.Name + ": нет питания.";
            if (m.Beaker.Chem.Free <= 0f) return "Ёмкость полна.";
            if (m.Timer > 0f) return m.Name + " уже работает.";
            int done = 0;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                if (m.Beaker.Chem.Free <= 0f) break;
                if (juice ? (e.Def.juice == null || e.Def.juice.Length == 0) : (e.Def.grind == null || e.Def.grind.Length == 0)) continue;
                foreach (ReagentAmount a in GrindYield(e, juice)) m.Beaker.Chem.Add(a.id, a.amount, AtmosGrid.T20C);
                if (!juice && e.Chem != null) e.Chem.TransferTo(m.Beaker.Chem, e.Chem.Total);
                m.Contents.Remove(e);
                e.Container = null;
                Destroy(e);
                done++;
            }
            m.Timer = juice ? 5f : 6f;   // operate_for(50 / 60): the machine shakes while it works
            Sfx("blender", m.Center);
            return done > 0 ? (juice ? "Выжато: " : "Размолото: ") + done + ". В ёмкости " + Mathf.RoundToInt(m.Beaker.Chem.Total) + "/" + Mathf.RoundToInt(m.Beaker.Chem.Volume) + " ед." : (juice ? "Нечего выжимать." : "Нечего молоть.");
        }

        /// <summary>mix_complete: 15 u milk → a butter block; egg yolk → mayonnaise.</summary>
        public string GrinderMix(CrewMember c, Machine m)
        {
            if (m.Beaker == null || m.Beaker.Chem == null || m.Beaker.Chem.Total <= 0f) return "Нечего смешивать.";
            ReagentHolder h = m.Beaker.Chem;
            int butter = Mathf.FloorToInt(h.Amount("/datum/reagent/consumable/milk") / MilkToButter);
            h.Remove("/datum/reagent/consumable/milk", butter * MilkToButter);
            for (int i = 0; i < butter; i++) SpawnItem("/obj/item/reagent_containers/food/snacks/butter", OutputPos(m));
            float yolk = h.Amount("/datum/reagent/consumable/eggyolk");
            if (yolk > 0f) { h.Remove("/datum/reagent/consumable/eggyolk", yolk); h.Add("/datum/reagent/consumable/mayonnaise", yolk, h.Temperature); }
            m.Timer = 5f;
            Sfx("blender", m.Center);
            return "Смешано." + (butter > 0 ? " Масло: " + butter + "." : "") + (yolk > 0f ? " Майонез: " + Mathf.RoundToInt(yolk) + " ед." : "");
        }

        public string GrinderEject(CrewMember c, Machine m)
        {
            if (m.Contents.Count == 0) return "Бункер пуст.";
            foreach (ItemEntity e in m.Contents) { e.Container = null; e.Pos = OutputPos(m); AddToCell(e); }
            m.Contents.Clear();
            if (ItemsChanged != null) ItemsChanged(Cell(OutputPos(m)));
            return "Содержимое выгружено.";
        }

        // ------------------------------------------------------------ heater and the tick

        void TickChemMachines(float dt)
        {
            foreach (Machine m in machinesByClass("grinder")) if (m.Timer > 0f) m.Timer -= dt;
            foreach (Machine m in machinesByClass("chem_heater"))
            {
                if (!m.On || m.Beaker == null || m.Beaker.Chem == null || m.Beaker.Chem.Total <= 0f || !Powered(m)) continue;
                ReagentHolder h = m.Beaker.Chem;
                h.Temperature += (m.Target - h.Temperature) * 0.1f * (dt / 2f);   // BM: 10 % of the gap per 2 s process
                h.HandleReactions();
            }
        }
    }
}
