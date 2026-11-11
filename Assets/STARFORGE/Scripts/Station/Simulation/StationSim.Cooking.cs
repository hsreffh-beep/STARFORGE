using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class MicrowaveRule { public string item, cooked; }
    [Serializable] public class SliceRule { public string item, slice; public int count; }
    [Serializable] public class RollRule { public string item, result; }
    [Serializable] public class ProcessorRule { public string input, output; public int time; }
    [Serializable] public class RecipeItem { public string type; public int amount; }
    [Serializable] public class BonusRule { public string item; public ReagentAmount[] reagents = new ReagentAmount[0]; }

    /// <summary>A BM table recipe (/datum/crafting_recipe/food): items and reagents within reach become the dish.</summary>
    [Serializable]
    public class FoodRecipe
    {
        public string id, name, category, result;
        public RecipeItem[] items = new RecipeItem[0];
        public ReagentAmount[] reagents = new ReagentAmount[0];
        public string[] tools = new string[0];
        public ReagentAmount[] catalysts = new ReagentAmount[0];
        public int time;
        [NonSerialized] public int yield = 1;      // result_amount (general crafting)
        [NonSerialized] public bool craft;         // a /datum/crafting_recipe outside the kitchen: no dish, the result goes to the hand
    }

    /// <summary>A BM food mixture (food_mixtures.dm): reagents that turn into an item (flour + water = dough).</summary>
    [Serializable]
    public class FoodMixture
    {
        public string id, name, item;
        public ReagentAmount[] required = new ReagentAmount[0];
        public ReagentAmount[] catalysts = new ReagentAmount[0];
    }

    [Serializable]
    class CookingFile
    {
        public MicrowaveRule[] microwave = new MicrowaveRule[0];
        public SliceRule[] slice = new SliceRule[0];
        public RollRule[] roll = new RollRule[0];
        public ProcessorRule[] processor = new ProcessorRule[0];
        public FoodRecipe[] recipes = new FoodRecipe[0];
        public FoodMixture[] mixtures = new FoodMixture[0];
        public BonusRule[] bonus = new BonusRule[0];
    }

    /// <summary>BM kitchen data (Tools/import_cooking.py).</summary>
    public static class Kitchen
    {
        static CookingFile data;
        static readonly Dictionary<string, string> cooked = new Dictionary<string, string>(), rolled = new Dictionary<string, string>();
        static readonly Dictionary<string, SliceRule> slices = new Dictionary<string, SliceRule>();
        static readonly Dictionary<string, ReagentAmount[]> bonus = new Dictionary<string, ReagentAmount[]>();

        static CookingFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/cooking");
                data = t != null ? JsonUtility.FromJson<CookingFile>(t.text) : new CookingFile();
                foreach (MicrowaveRule m in data.microwave) cooked[m.item] = m.cooked;
                foreach (RollRule r in data.roll) rolled[r.item] = r.result;
                foreach (SliceRule s in data.slice) slices[s.item] = s;
                foreach (BonusRule b in data.bonus) bonus[b.item] = b.reagents;
                return data;
            }
        }

        public static FoodRecipe[] Recipes { get { return Data.recipes; } }
        public static FoodMixture[] Mixtures { get { return Data.mixtures; } }
        public static ProcessorRule[] Processor { get { return Data.processor; } }

        /// <summary>BM istype: the path itself or any subtype of it.</summary>
        public static bool IsA(string type, string basePath) { return type == basePath || type.StartsWith(basePath + "/"); }

        public static string Cooked(string type) { string r; return Data != null && cooked.TryGetValue(type, out r) ? r : null; }
        public static string Rolled(string type) { string r; return Data != null && rolled.TryGetValue(type, out r) ? r : null; }
        public static SliceRule SliceOf(string type) { SliceRule r; return Data != null && slices.TryGetValue(type, out r) ? r : null; }
        public static ReagentAmount[] BonusOf(string type) { ReagentAmount[] r; return Data != null && bonus.TryGetValue(type, out r) ? r : null; }

        /// <summary>BM select_recipe: the processor recipe whose input the item is (the most specific one).</summary>
        public static ProcessorRule ProcessorFor(string type)
        {
            ProcessorRule best = null;
            foreach (ProcessorRule p in Data.processor)
                if (IsA(type, p.input) && (best == null || p.input.Length > best.input.Length)) best = p;
            return best;
        }
    }

    /// <summary>
    /// The kitchen after BM food_and_drinks: the microwave runs ten steps and turns each snack into its cooked_type
    /// (or a burned mess), getting dirtier with every dish and mucking up at dirt × 2 %; a sharp blade slices food lying
    /// on a table, a rolling pin flattens dough; the food processor and the gibber make their outputs; table recipes take
    /// the ingredients within reach and the dish gets their reagents plus its bonus_reagents (snacks/CheckParts); food
    /// mixtures make items out of reagents in a container; food is eaten bite by bite (bitesize) until only the trash is left.
    /// </summary>
    public partial class StationSim
    {
        const string SnacksPath = "/obj/item/reagent_containers/food/snacks";
        public const int MicrowaveCapacity = 10;           // max_n_of_items = 10 * matter bin rating
        public const float MicrowaveEfficiency = 1f;       // 0.6 + 0.4 * micro laser rating
        public const int MicrowaveMaxDirt = 100;           // MAX_MICROWAVE_DIRTINESS

        public static bool IsSnack(ItemDef d) { return Kitchen.IsA(d.type, SnacksPath); }

        // ------------------------------------------------------------ microwave

        static bool CleansMicrowave(ItemEntity e)
        {
            string t = e.Def.type;
            return t.StartsWith("/obj/item/soap") || t.StartsWith("/obj/item/reagent_containers/rag")
                   || (t.StartsWith("/obj/item/reagent_containers/spray") && e.Chem != null && e.Chem.Amount("/datum/reagent/space_cleaner") >= Mathf.Max(1f, e.Def.transfer));
        }

        /// <summary>BM microwave attackby: a cleaner wipes it, anything up to normal size goes in (ten at most).</summary>
        public string MicrowaveInsert(CrewMember c, Machine m, ItemEntity e)
        {
            if (m.Cooking > 0f) return m.Name + " уже работает.";
            if (CleansMicrowave(e))
            {
                if (m.Dirty <= 0) return m.Name + " и так чистая.";
                if (e.Def.type.StartsWith("/obj/item/reagent_containers/spray")) e.Chem.Remove("/datum/reagent/space_cleaner", Mathf.Max(1f, e.Def.transfer));
                m.Dirty = 0;
                Sfx("hiss", m.Center);
                return "Вы отмываете " + m.Name + ".";
            }
            if (m.Dirty >= MicrowaveMaxDirt) return m.Name + " вся в грязи — отмойте её мылом, тряпкой или очистителем.";
            if (e.Def.wclass > 3 || e.Def.storage > 0) return e.Def.name + " не влезает.";
            if (m.Contents.Count >= MicrowaveCapacity) return m.Name + ": больше не помещается.";
            Unhold(c, e);
            e.Container = m;
            m.Contents.Add(e);
            Sfx("button", m.Center);
            return "Вы кладёте " + e.Def.name + " в " + m.Name + ".";
        }

        /// <summary>BM microwave cook(): ten steps of max(12 - 2 × efficiency, 2) deciseconds; a dirty one may muck up.</summary>
        public string MicrowaveStart(CrewMember c, Machine m)
        {
            if (m.Broken) return m.Name + " сломана.";
            if (!Powered(m)) return m.Name + ": нет питания.";
            if (m.Cooking > 0f) return m.Name + " уже работает.";
            if (m.Dirty >= MicrowaveMaxDirt) return m.Name + " слишком грязная.";
            if (m.Contents.Count == 0) return "Внутри пусто.";
            m.Mucking = Random01 * 100f < Mathf.Max(5f / MicrowaveEfficiency - 5f, m.Dirty * 2f);
            m.Cooking = 10f * Mathf.Max(12f - 2f * MicrowaveEfficiency, 2f) * 0.1f;
            Sfx("microwave_start", m.Center);
            return m.Name + " включается.";
        }

        /// <summary>Everything inside comes out in front of it.</summary>
        public void MicrowaveEject(Machine m)
        {
            foreach (ItemEntity e in m.Contents.ToArray())
            {
                m.Contents.Remove(e);
                e.Container = null;
                e.Pos = m.Center + new Vector2(RandRange(-0.25f, 0.25f), RandRange(-0.35f, -0.1f));
                AddToCell(e);
                if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
            }
        }

        void TickKitchen(float dt)
        {
            foreach (Machine m in machinesByClass("microwave"))
            {
                if (m.Cooking <= 0f) continue;
                if (!Powered(m))
                {
                    // BM power_change: pre_fail sparks and breaks it, then eject
                    m.Cooking = 0f;
                    m.Broken = true;
                    Sfx("sparks", m.Center);
                    MicrowaveEject(m);
                    continue;
                }
                m.Cooking -= dt;
                if (m.Cooking <= 0f) FinishMicrowave(m);
            }
        }

        void FinishMicrowave(Machine m)
        {
            m.Cooking = 0f;
            if (m.Mucking)
            {
                m.Mucking = false;
                m.Dirty = MicrowaveMaxDirt;
                Sfx("splat", m.Center);
                Notice(m.Name + " покрывается гадостью!");
                MicrowaveEject(m);
                return;
            }
            foreach (ItemEntity e in m.Contents.ToArray())
            {
                if (IsSnack(e.Def))
                {
                    // snacks/microwave_act: the cooked_type takes the food's reagents plus its bonus; no cooked_type is a burned mess
                    string ct = Kitchen.Cooked(e.Def.type);
                    ItemDef rd = Content.Item(ct ?? "/obj/item/reagent_containers/food/snacks/badrecipe");
                    m.Contents.Remove(e);
                    e.Container = null;
                    Items.Remove(e);
                    if (rd == null) continue;
                    ItemEntity r = SpawnItem(rd, m.Center + new Vector2(RandRange(-0.25f, 0.25f), -0.25f), true);
                    if (ct != null) MakeDish(r, new List<ItemEntity> { e }, null, MicrowaveEfficiency);
                    else m.Dirty++;
                    m.Dirty++;
                }
                else if (e.Chem != null)
                {
                    // reagent_containers/microwave_act: expose_temperature(1000)
                    ReagentHolder h = e.Chem;
                    h.Temperature = Mathf.Min(1000f, h.Temperature + Mathf.Max((1000f - h.Temperature) * 0.02f, 1f));
                    h.HandleReactions();
                    m.Dirty++;
                }
            }
            m.Dirty = Mathf.Min(m.Dirty, MicrowaveMaxDirt);
            MicrowaveEject(m);
            Sfx("ding", m.Center);
        }

        /// <summary>
        /// A fresh dish takes what its ingredients held and its bonus_reagents (BM initialize_cooked_food, snacks/CheckParts):
        /// the starting reagents of the type are replaced.
        /// </summary>
        void MakeDish(ItemEntity dish, List<ItemEntity> parts, List<ReagentAmount> extra, float efficiency)
        {
            float room = 0f;
            foreach (ItemEntity p in parts) if (p.Chem != null) room += p.Chem.Total;
            if (extra != null) foreach (ReagentAmount a in extra) room += a.amount;
            ReagentAmount[] bonusR = Kitchen.BonusOf(dish.Def.type);
            if (bonusR != null) foreach (ReagentAmount a in bonusR) room += a.amount;
            dish.Chem = new ReagentHolder(Mathf.Max(dish.Def.volume, room, 1f));
            foreach (ItemEntity p in parts) if (p.Chem != null) p.Chem.TransferTo(dish.Chem, p.Chem.Total);
            if (extra != null) foreach (ReagentAmount a in extra) dish.Chem.Add(a.id, a.amount, AtmosGrid.T20C);
            if (bonusR != null) foreach (ReagentAmount a in bonusR) dish.Chem.Add(a.id, Mathf.Round(a.amount * efficiency), AtmosGrid.T20C);
            dish.Chem.LastReaction = null;
        }

        // ------------------------------------------------------------ knife and rolling pin

        /// <summary>
        /// A held item used on food on the floor or a table: a sharp blade slices it (only on a table, BM slice()),
        /// a rolling pin rolls dough out. Null if it is neither.
        /// </summary>
        public string KitchenUse(CrewMember c, ItemEntity tool, ItemEntity food)
        {
            if (tool == null || food == null || food.Holder != null || !IsSnack(food.Def)) return null;
            if (tool.Def.sharp)
            {
                SliceRule s = Kitchen.SliceOf(food.Def.type);
                ItemDef sd = s != null ? Content.Item(s.slice) : null;
                if (sd == null) return null;
                if (!Map.IsTable(Cell(food.Pos).x, Cell(food.Pos).y)) return "Резать " + food.Def.name + " можно только на столе.";
                float per = food.Chem != null ? food.Chem.Total / s.count : 0f;
                for (int i = 0; i < s.count; i++)
                {
                    ItemEntity sl = SpawnItem(sd, food.Pos + new Vector2((i % 3 - 1) * 0.18f, (i / 3) * 0.12f - 0.1f), true);
                    if (food.Chem != null)
                    {
                        sl.Chem = new ReagentHolder(Mathf.Max(sd.volume, per, 1f));
                        food.Chem.TransferTo(sl.Chem, per);
                    }
                }
                Destroy(food);
                Sfx("slice", c.Position);
                return "Вы режете " + food.Def.name + " на " + s.count + " " + Plural(s.count, "кусок", "куска", "кусков") + ".";
            }
            if (tool.Def.type.StartsWith("/obj/item/kitchen/rollingpin"))
            {
                string r = Kitchen.Rolled(food.Def.type);
                ItemDef rd = r != null ? Content.Item(r) : null;
                if (rd == null) return null;
                ItemEntity flat = SpawnItem(rd, food.Pos, true);
                MakeDish(flat, new List<ItemEntity> { food }, null, 0f);
                Destroy(food);
                Sfx("rustle", c.Position);
                return "Вы раскатываете " + food.Def.name + ".";
            }
            return null;
        }

        static string Plural(int n, string one, string few, string many)
        {
            int a = n % 100, b = n % 10;
            if (a >= 11 && a <= 14) return many;
            return b == 1 ? one : b >= 2 && b <= 4 ? few : many;
        }

        // ------------------------------------------------------------ food processor and gibber (map objects)

        /// <summary>BM processor: the food in hand becomes the recipe's output (one per matter bin rating).</summary>
        public ProcessorRule ProcessorRuleFor(ItemEntity e) { return e != null ? Kitchen.ProcessorFor(e.Def.type) : null; }

        public string ProcessFood(CrewMember c, ItemEntity e, Vector2 at)
        {
            ProcessorRule p = ProcessorRuleFor(e);
            ItemDef od = p != null ? Content.Item(p.output) : null;
            if (od == null) return "Процессор не знает, что с этим делать.";
            if (e.Holder != null && e.Holder != c) return null;
            Destroy(e);
            SpawnItem(od, at + new Vector2(0f, -0.6f), true);
            Sfx("juicer", at);
            return "Процессор выдаёт: " + od.name + ".";
        }

        /// <summary>BM gibber: a monkey next to it becomes a slab of monkey meat (meat_produced = matter bin rating).</summary>
        public string GibMonkey(Vector2 at)
        {
            Creature mk = Creatures.Find(x => x.Kind == "monkey" && (x.Position - at).magnitude <= 1.8f);
            if (mk == null) return "Мясорубка пуста: подведите или положите рядом обезьяну.";
            Creatures.Remove(mk);
            ItemDef meat = Content.Item("/obj/item/reagent_containers/food/snacks/meat/slab/monkey");
            if (meat == null) return "Мясорубка гудит вхолостую.";
            ItemEntity slab = SpawnItem(meat, at + new Vector2(0f, -0.7f), true);
            // newmeat gets occupant.nutrition / 15 nutriment over the slabs (a fed monkey: about 400 nutrition)
            if (slab.Chem != null) { slab.Chem.Volume = Mathf.Max(slab.Chem.Volume, slab.Chem.Total + 27f); slab.Chem.Add("/datum/reagent/consumable/nutriment", 400f / 15f, AtmosGrid.T20C); }
            AddMess(Cell(at), "fx_blood_1");
            Sfx("splat", at);
            return "Мясорубка выдаёт кусок обезьяньего мяса.";
        }

        // ------------------------------------------------------------ table recipes (personal crafting)

        /// <summary>BM get_surroundings: items in the hands and on the tiles around (range 1).</summary>
        public List<ItemEntity> Surroundings(CrewMember c)
        {
            List<ItemEntity> l = new List<ItemEntity>();
            foreach (ItemEntity h in c.Hands) if (h != null) l.Add(h);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    List<ItemEntity> at = ItemsAt(new Int2(c.Cell.x + dx, c.Cell.y + dy));
                    if (at != null) foreach (ItemEntity e in at) if (e.Holder == null && e.Container == null && e.InItem == null) l.Add(e);
                }
            return l;
        }

        static int CountOf(ItemEntity e) { return e.Def.stack > 0 ? Mathf.Max(1, e.Amount) : 1; }

        static bool Drainable(ItemEntity e) { return e.Chem != null && !IsSnack(e.Def) && !IsPill(e); }

        static bool HasTool(List<ItemEntity> near, string tool)
        {
            foreach (ItemEntity e in near)
                if (tool.StartsWith("/") ? Kitchen.IsA(e.Def.type, tool) : e.Def.tool == tool) return true;
            return false;
        }

        static float ReagentNear(List<ItemEntity> near, string id)
        {
            float s = 0f;
            foreach (ItemEntity e in near) if (Drainable(e)) s += e.Chem.Amount(id);
            return s;
        }

        static bool Fits(FoodRecipe r, string type, RecipeItem req)
        {
            // the result is blacklisted as an ingredient unless the recipe itself asks for it (crafting_recipe/New)
            return Kitchen.IsA(type, req.type) && (type != r.result || Array.Exists(r.items, x => x.type == r.result));
        }

        /// <summary>What a recipe still lacks among the surroundings: empty when it can be made (BM check_contents, check_tools).</summary>
        public List<string> RecipeMissing(FoodRecipe r, List<ItemEntity> near)
        {
            List<string> miss = new List<string>();
            foreach (RecipeItem req in r.items)
            {
                int have = 0;
                foreach (ItemEntity e in near) if (Fits(r, e.Def.type, req)) have += CountOf(e);
                if (have < req.amount) { ItemDef d = Content.Item(req.type); miss.Add((d != null ? d.name : req.type) + " " + have + "/" + req.amount); }
            }
            foreach (ReagentAmount a in r.reagents)
            {
                float have = ReagentNear(near, a.id);
                if (have + 0.01f < a.amount) { ReagentDef d = Chem.Get(a.id); miss.Add((d != null ? d.name : a.id) + " " + Mathf.FloorToInt(have) + "/" + a.amount + " ед."); }
            }
            foreach (ReagentAmount a in r.catalysts)
                if (ReagentNear(near, a.id) + 0.01f < a.amount) { ReagentDef d = Chem.Get(a.id); miss.Add((d != null ? d.name : a.id) + " (катализатор)"); }
            foreach (string t in r.tools)
                if (!HasTool(near, t)) { ItemDef d = t.StartsWith("/") ? Content.Item(t) : null; miss.Add("инструмент: " + (d != null ? d.name : t)); }
            return miss;
        }

        /// <summary>BM construct_item for food: take the ingredients (items, then reagents from open containers) and make the dish.</summary>
        public string CraftFood(CrewMember c, FoodRecipe r)
        {
            List<ItemEntity> near = Surroundings(c);
            if (RecipeMissing(r, near).Count > 0) return "Не хватает ингредиентов для «" + r.name + "».";
            ItemDef rd = Content.ItemLike(r.result);
            if (rd == null) return null;
            List<ItemEntity> parts = new List<ItemEntity>();
            foreach (RecipeItem req in r.items)
            {
                int need = req.amount;
                foreach (ItemEntity e in near.ToArray())
                {
                    if (need <= 0) break;
                    if (parts.Contains(e) || !Fits(r, e.Def.type, req)) continue;
                    if (e.Def.stack > 0 && e.Amount > need) { e.Amount -= need; need = 0; continue; }
                    need -= CountOf(e);
                    parts.Add(e);
                }
            }
            List<ReagentAmount> used = new List<ReagentAmount>();
            foreach (ReagentAmount a in r.reagents)
            {
                float need = a.amount;
                foreach (ItemEntity e in near)
                {
                    if (need <= 0.001f || !Drainable(e)) continue;
                    need -= e.Chem.Remove(a.id, need);
                }
                used.Add(new ReagentAmount { id = a.id, amount = a.amount });
            }
            Vector2 at = c.Position;
            foreach (ItemEntity e in parts) if (e.Holder == null) { at = e.Pos; break; }
            if (r.craft)
            {
                // BM construct_item: the parts are used up, the result (result_amount of a stack) goes to the free hand
                foreach (ItemEntity e in parts) Destroy(e);
                ItemEntity made = SpawnItem(rd, c.Position, false);
                if (rd.stack > 0) made.Amount = Mathf.Max(1, r.yield);
                else for (int k = 1; k < r.yield; k++) SpawnItem(rd, c.Position + new Vector2(0.15f * k, -0.2f), true);
                Give(c, made);
                Sfx("ratchet", c.Position);
                return "Собрано: " + rd.name + (r.yield > 1 ? " ×" + r.yield : "") + ".";
            }
            ItemEntity dish = SpawnItem(rd, at, true);
            MakeDish(dish, parts, used, 1f);
            foreach (ItemEntity e in parts) Destroy(e);
            Sfx("rustle", c.Position);
            return "Готово: " + rd.name + ".";
        }

        // ------------------------------------------------------------ food mixtures

        /// <summary>BM chemical reactions that make food (on_reaction new /obj/...): as many as the reagents allow, at the container.</summary>
        public string FoodMixtures(ItemEntity container)
        {
            ReagentHolder h = container != null ? container.Chem : null;
            if (h == null || h.Total <= 0f) return null;
            string made = null;
            foreach (FoodMixture fm in Kitchen.Mixtures)
            {
                int mult = int.MaxValue;
                foreach (ReagentAmount a in fm.required) mult = Mathf.Min(mult, Mathf.FloorToInt(h.Amount(a.id) / a.amount + 0.0001f));
                if (mult <= 0 || mult == int.MaxValue) continue;
                bool cat = true;
                foreach (ReagentAmount a in fm.catalysts) if (h.Amount(a.id) + 0.01f < a.amount) cat = false;
                if (!cat) continue;
                ItemDef d = Content.Item(fm.item);
                if (d == null) continue;
                foreach (ReagentAmount a in fm.required) h.Remove(a.id, a.amount * mult);
                Vector2 at = container.Holder != null ? container.Holder.Position : container.Pos;
                for (int i = 0; i < mult; i++) SpawnItem(d, at + new Vector2(0.15f * i, -0.2f), true);
                made = (made == null ? "" : made + ", ") + d.name + (mult > 1 ? " ×" + mult : "");
            }
            return made != null ? "Получилось: " + made + "." : null;
        }

        // ------------------------------------------------------------ eating

        /// <summary>BM snacks attack: each bite moves bitesize units into the eater; the last one leaves the trash in hand.</summary>
        string EatBite(CrewMember c, ItemEntity e)
        {
            ReagentHolder h = e.Chem;
            float bite = Mathf.Max(1f, e.Def.bite > 0f ? e.Def.bite : 2f);
            h.TransferTo(Blood(c), bite);
            c.MoodBonus += 1f;
            Sfx("eat", c.Position);
            if (h.Total > 0.01f) return "Вы откусываете " + e.Def.name + ".";
            Vector2 at = c.Position;
            Destroy(e);
            ItemDef trash = !string.IsNullOrEmpty(e.Def.trash) ? Content.Item(e.Def.trash) : null;
            if (trash != null) Give(c, SpawnItem(trash, at, true));
            return "Вы доедаете " + e.Def.name + ".";
        }

        // ------------------------------------------------------------ the cook at work

        /// <summary>Now and then the cook sets a dish from the BM recipe book on a kitchen table (a few at a time).</summary>
        void CookServes(CrewMember c)
        {
            if (Kitchen.Recipes.Length == 0) return;
            List<Int2> tables = new List<Int2>();
            int dishes = 0;
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = c.Cell.x + dx, y = c.Cell.y + dy;
                    if (!Map.IsTable(x, y)) continue;
                    tables.Add(new Int2(x, y));
                    List<ItemEntity> l = ItemsAt(new Int2(x, y));
                    if (l != null) foreach (ItemEntity e in l) if (IsSnack(e.Def)) dishes++;
                }
            if (tables.Count == 0 || dishes >= 4) return;
            FoodRecipe r = Kitchen.Recipes[rng.Next(Kitchen.Recipes.Length)];
            ItemDef d = Content.Item(r.result);
            if (d == null || !IsSnack(d)) return;
            Int2 t = tables[rng.Next(tables.Count)];
            SpawnItem(d, new Vector2(t.x + 0.5f, t.y + 0.55f), true);
            Sfx("ding", new Vector2(t.x + 0.5f, t.y + 0.5f));
        }
    }
}
