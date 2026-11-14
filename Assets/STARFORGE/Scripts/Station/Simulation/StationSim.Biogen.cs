using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class BiogenDesign { public string id, name, path, category; public float cost; public ReagentAmount[] reagents = new ReagentAmount[0]; }
    [Serializable] public class BiogenFile { public BiogenDesign[] designs = new BiogenDesign[0]; }

    /// <summary>
    /// The biogenerator of BM (hydroponics/biogenerator.dm, research/designs/biogenerator_designs.dm →
    /// Tools/import_biogen.py → Data/biogen.json). Grown produce goes in (up to 40 × the matter bin's rating; a plant bag
    /// empties its produce in); Activate turns it all into biomass: nutriment × 10 × productivity points a plant (1 ×
    /// productivity when it has none), taking 5 ds a plant + 15 / productivity. A design costs its biomass / efficiency
    /// and needs a container in the slot: reagents pour into it (if they fit), things are made at the machine (a stack in
    /// one piece of N). Tier-one parts: efficiency = productivity = 1.
    /// </summary>
    public partial class StationSim
    {
        public const string Nutriment = "/datum/reagent/consumable/nutriment";
        static BiogenFile biogenData;
        public static BiogenFile BiogenData
        {
            get
            {
                if (biogenData == null) { TextAsset t = Resources.Load<TextAsset>("Data/biogen"); biogenData = t != null ? JsonUtility.FromJson<BiogenFile>(t.text) : new BiogenFile(); }
                return biogenData;
            }
        }

        readonly Dictionary<Machine, float> biomass = new Dictionary<Machine, float>();
        readonly Dictionary<Machine, float> biogenBusy = new Dictionary<Machine, float>();

        /// <summary>Admin and test helper: biomass straight into the machine.</summary>
        public void AddBiomass(Machine m, float amount) { biomass[m] = Biomass(m) + amount; }
        public float Biomass(Machine m) { float b; return biomass.TryGetValue(m, out b) ? b : 0f; }
        public bool BiogenProcessing(Machine m) { float t; return biogenBusy.TryGetValue(m, out t) && t > Elapsed; }
        static float BiogenEfficiency(Machine m) { return 1f; }
        static float BiogenProductivity(Machine m) { return 1f; }
        static int BiogenMaxItems(Machine m) { return 40; }

        public static bool IsGrown(ItemDef d) { return d != null && (Kitchen.IsA(d.type, "/obj/item/reagent_containers/food/snacks/grown") || d.type.StartsWith("/obj/item/reagent_containers/food/snacks/grown")); }

        int GrownIn(Machine m) { int n = 0; foreach (ItemEntity e in m.Contents) if (IsGrown(e.Def)) n++; return n; }

        /// <summary>biogenerator/attackby: a container into the slot, produce (or a plant bag of it) into the hopper.</summary>
        public string BiogenInsert(CrewMember c, Machine m, ItemEntity e)
        {
            if (BiogenProcessing(m)) return "Биогенератор сейчас работает.";
            if (IsBeakerLike(e.Def)) return InsertBeaker(c, m, e);
            if (e.Def.type.StartsWith("/obj/item/storage/bag/plants"))
            {
                int moved = 0;
                foreach (ItemEntity g in new List<ItemEntity>(e.Contents))
                {
                    if (!IsGrown(g.Def) || GrownIn(m) >= BiogenMaxItems(m)) continue;
                    e.Contents.Remove(g); g.InItem = null; g.Container = m; g.Pos = m.Center; m.Contents.Add(g); moved++;
                }
                if (moved == 0) return GrownIn(m) >= BiogenMaxItems(m) ? "Биогенератор полон!" : "В сумке нет урожая.";
                return "Вы высыпаете урожай в биогенератор (" + moved + ").";
            }
            if (!IsGrown(e.Def)) return "Биогенератор перерабатывает только выращенное.";
            if (GrownIn(m) >= BiogenMaxItems(m)) return "Биогенератор полон!";
            StoreIn(m, e);
            return "Вы кладёте " + ItemName(e) + " в биогенератор.";
        }

        /// <summary>biogenerator/activate.</summary>
        public string BiogenActivate(CrewMember c, Machine m)
        {
            if (m.Broken || !AreaPowered(m.Area)) return m.Name + " не работает.";
            if (BiogenProcessing(m)) return "Биогенератор уже работает.";
            float p = BiogenProductivity(m), pts = 0f;
            int s = 0;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                if (!IsGrown(e.Def)) continue;
                s += 5;
                float nut = e.Chem != null ? e.Chem.Amount(Nutriment) : 0f;
                pts += nut < 0.1f ? 1f * p : nut * 10f * p;
                m.Contents.Remove(e);
                e.Container = null;
                Destroy(e);
            }
            if (s == 0) return "Нечего перерабатывать.";
            biomass[m] = Biomass(m) + pts;
            biogenBusy[m] = Elapsed + (s + 15f / p) / 10f;
            Sfx("blender", m.Center);
            return "Биогенератор перемалывает урожай: +" + Mathf.RoundToInt(pts) + " биомассы.";
        }

        public float BiogenCost(Machine m, BiogenDesign d) { return Mathf.Ceil(d.cost / BiogenEfficiency(m)); }

        /// <summary>biogenerator/create_product.</summary>
        public string BiogenCreate(CrewMember c, Machine m, BiogenDesign d, int amount)
        {
            if (BiogenProcessing(m)) return "Биогенератор сейчас работает.";
            ItemEntity beaker = m.Beaker;
            if (beaker == null) return "Вставьте ёмкость.";
            if (beaker.Chem == null) beaker.Chem = new ReagentHolder(beaker.Def.volume);
            float perUnit = d.cost / BiogenEfficiency(m), sumR = 0f;
            foreach (ReagentAmount r in d.reagents) sumR += r.amount;
            bool stack = !string.IsNullOrEmpty(d.path) && d.path.StartsWith("/obj/item/stack");
            int made = 0;
            if (stack)
            {
                if (beaker.Chem.Total + sumR * amount > beaker.Chem.Volume) return "В ёмкости не хватит места.";
                if (perUnit * amount > Biomass(m)) return "Не хватает биомассы.";
                biomass[m] = Biomass(m) - perUnit * amount;
                ItemEntity st = SpawnItem(d.path, m.Center + new Vector2(0f, -0.6f));
                if (st != null) { st.Amount = amount; if (ItemsChanged != null) ItemsChanged(Cell(st.Pos)); }
                foreach (ReagentAmount r in d.reagents) beaker.Chem.Add(r.id, r.amount * amount, AtmosGrid.T20C);
                made = amount;
            }
            else
                for (int i = 0; i < amount; i++)
                {
                    if (beaker.Chem.Total + sumR > beaker.Chem.Volume) { if (made == 0) return "В ёмкости не хватит места!"; break; }
                    if (perUnit > Biomass(m)) { if (made == 0) return "Не хватает биомассы."; break; }
                    biomass[m] = Biomass(m) - perUnit;
                    if (!string.IsNullOrEmpty(d.path)) SpawnItem(d.path, m.Center + new Vector2(0f, -0.6f));
                    foreach (ReagentAmount r in d.reagents) beaker.Chem.Add(r.id, r.amount, AtmosGrid.T20C);
                    made++;
                }
            Sfx("ping", m.Center);
            return "Биогенератор: " + d.name + " ×" + made + ". Осталось биомассы: " + Mathf.FloorToInt(Biomass(m)) + ".";
        }
    }
}
