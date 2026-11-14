using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class ItemMaterials { public string type; public MaterialAmount[] mats = new MaterialAmount[0]; }
    [Serializable] public class ItemMaterialsFile { public ItemMaterials[] items = new ItemMaterials[0]; }

    /// <summary>
    /// The recycler of BM (game/machinery/recycler.dm; item custom_materials → Tools/import_materials.py →
    /// Data/materials.json). Whatever comes onto it (the conveyor of the disposals line, or dropped there) is eaten
    /// with everything inside: each thing's materials go into its container at amount_produced % (62.5 with tier-one
    /// parts: min(50, 12.5 × manipulator) + 50), a log becomes planks, a thing without materials is just crushed; then the
    /// whole sheets come out on its tile (retrieve_all: 2000 a sheet) and the rest waits for the next. A living body (or a
    /// brain, a head with one, an MMI) on it trips the safety: it stops for 10 s and eats nothing.
    /// </summary>
    public partial class StationSim
    {
        public const float RecyclerYield = 0.625f, RecyclerSafety = 10f;
        static Dictionary<string, MaterialAmount[]> itemMaterials;
        readonly Dictionary<Machine, Dictionary<string, float>> recyclerStore = new Dictionary<Machine, Dictionary<string, float>>();
        readonly Dictionary<Machine, float> recyclerSafe = new Dictionary<Machine, float>();
        float recyclerTimer;

        static readonly Dictionary<string, string> SheetOfMaterial = new Dictionary<string, string>
        {
            { "iron", "/obj/item/stack/sheet/metal" }, { "glass", "/obj/item/stack/sheet/glass" }, { "silver", "/obj/item/stack/sheet/mineral/silver" },
            { "gold", "/obj/item/stack/sheet/mineral/gold" }, { "diamond", "/obj/item/stack/sheet/mineral/diamond" }, { "plasma", "/obj/item/stack/sheet/mineral/plasma" },
            { "uranium", "/obj/item/stack/sheet/mineral/uranium" }, { "bananium", "/obj/item/stack/sheet/mineral/bananium" }, { "titanium", "/obj/item/stack/sheet/mineral/titanium" },
            { "plastic", "/obj/item/stack/sheet/plastic" }, { "bluespace", "/obj/item/stack/sheet/bluespace_crystal" },
        };

        public static MaterialAmount[] MaterialsOf(ItemDef d)
        {
            if (itemMaterials == null)
            {
                itemMaterials = new Dictionary<string, MaterialAmount[]>();
                TextAsset t = Resources.Load<TextAsset>("Data/materials");
                if (t != null) foreach (ItemMaterials m in JsonUtility.FromJson<ItemMaterialsFile>(t.text).items) itemMaterials[m.type] = m.mats;
            }
            MaterialAmount[] a;
            return d != null && itemMaterials.TryGetValue(d.type, out a) ? a : new MaterialAmount[0];
        }

        public bool RecyclerSafetyOn(Machine m) { float t; return recyclerSafe.TryGetValue(m, out t) && t > Elapsed; }
        public float RecyclerHolds(Machine m, string mat) { Dictionary<string, float> s; float v; return recyclerStore.TryGetValue(m, out s) && s.TryGetValue(mat, out v) ? v : 0f; }

        void TickRecyclers(float dt)
        {
            recyclerTimer -= dt;
            if (recyclerTimer > 0f) return;
            recyclerTimer = 0.25f;
            foreach (Machine m in machinesByClass("recycler"))
            {
                if (m.Broken || !AreaPowered(m.Area) || RecyclerSafetyOn(m)) continue;
                List<ItemEntity> here = ItemsAt(m.Cell);
                bool living = Crew.Exists(c => c.Cell == m.Cell && !c.Dead && c.InMachine == null);
                if (here != null && !living)
                    foreach (ItemEntity e in here) if (e.Def.type.StartsWith("/obj/item/organ/brain") || e.Def.type.StartsWith("/obj/item/mmi")) living = true;
                if (living)
                {
                    if (here != null && here.Count > 0 || Crew.Exists(c => c.Cell == m.Cell && !c.Dead))
                    {
                        recyclerSafe[m] = Elapsed + RecyclerSafety;   // emergency_stop
                        Sfx("buzz", m.Center);
                    }
                    continue;
                }
                if (here == null || here.Count == 0) continue;
                int eaten = 0;
                foreach (ItemEntity e in new List<ItemEntity>(here))
                {
                    if (e.Def.anchored || e.Def.type.StartsWith("/obj/item/stack/sheet")) continue;   // what it made rolls on
                    List<ItemEntity> all = new List<ItemEntity>();
                    Collect(e, all);
                    foreach (ItemEntity x in all) RecycleOne(m, x);
                    foreach (ItemEntity x in all) if (Items.Contains(x)) Destroy(x);
                    eaten++;
                }
                if (eaten == 0) continue;
                Sfx("welder", m.Center);
                RetrieveSheets(m);
            }
        }

        void RecycleOne(Machine m, ItemEntity e)
        {
            if (e.Def.type.StartsWith("/obj/item/grown/log"))   // a log becomes planks
            {
                ItemEntity planks = SpawnItem("/obj/item/stack/sheet/mineral/wood", m.Center + new Vector2(0f, 0.01f));
                if (planks != null) planks.Amount = 1;
                return;
            }
            Dictionary<string, float> store;
            if (!recyclerStore.TryGetValue(m, out store)) recyclerStore[m] = store = new Dictionary<string, float>();
            float n = e.Def.type.StartsWith("/obj/item/stack") ? Mathf.Max(1, e.Amount) : 1f;
            foreach (MaterialAmount a in MaterialsOf(e.Def))
            {
                float have; store.TryGetValue(a.id, out have);
                store[a.id] = have + a.amount * n * RecyclerYield;
            }
        }

        /// <summary>material_container/retrieve_all: whole sheets out, the remainder stays.</summary>
        void RetrieveSheets(Machine m)
        {
            Dictionary<string, float> store;
            if (!recyclerStore.TryGetValue(m, out store)) return;
            foreach (string mat in new List<string>(store.Keys))
            {
                int sheets = Mathf.FloorToInt(store[mat] / SheetMaterial + 0.0001f);
                string type;
                if (sheets <= 0 || !SheetOfMaterial.TryGetValue(mat, out type)) continue;
                ItemEntity s = SpawnItem(type, m.Center);
                if (s == null) continue;
                s.Amount = sheets;
                store[mat] -= sheets * SheetMaterial;
            }
            if (ItemsChanged != null) ItemsChanged(m.Cell);
        }
    }
}
