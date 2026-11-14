using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Smart fridges of BM (food_and_drinks/kitchen_machinery/smartfridge.dm). Each kind takes only its own things
    /// (accept_check): the base one produce and seeds, drinks filled containers, food snacks, extract slime extracts and
    /// scanners, organ organs, limbs, syringes, bottles and medsprays (30 at most), chemistry filled syringes, bottles,
    /// beakers, sprays, chem packs, pills and pill bottles of them, disks disks. A bag (plant bag...) empties what fits.
    /// Mapped ones start with their initial_contents (the organ storage also with one random organ). The window lists
    /// the contents by name; take one or five.
    /// </summary>
    public partial class StationSim
    {
        System.Random fridgeRng;

        static string FridgeKind(Machine m)
        {
            string t = m.Type ?? "";
            foreach (string k in new[] { "drying_rack", "drinks", "food", "extract", "organ", "chemistry", "disks" })
                if (t.StartsWith("/obj/machinery/smartfridge/" + k)) return k;
            return "";
        }

        public static int FridgeCapacity(Machine m) { return FridgeKind(m) == "organ" ? 30 : 1500; }

        static bool FridgeIsA(string t, string p) { return t == p || t.StartsWith(p + "/"); }

        /// <summary>accept_check of the fridge's kind.</summary>
        public bool FridgeAccepts(Machine m, ItemEntity e)
        {
            string t = e.Def.type;
            bool filled = e.Chem != null && e.Chem.Total > 0f;
            switch (FridgeKind(m))
            {
                case "drinks":
                    return FridgeIsA(t, "/obj/item/reagent_containers") && filled && (FridgeIsA(t, "/obj/item/reagent_containers/glass") || FridgeIsA(t, "/obj/item/reagent_containers/food/drinks") || FridgeIsA(t, "/obj/item/reagent_containers/food/condiment"));
                case "food": return FridgeIsA(t, "/obj/item/reagent_containers/food/snacks");
                case "extract": return FridgeIsA(t, "/obj/item/slime_extract") || FridgeIsA(t, "/obj/item/slime_scanner") || FridgeIsA(t, "/obj/item/slime_cookie") || FridgeIsA(t, "/obj/item/slimecross");
                case "organ":
                    return FridgeIsA(t, "/obj/item/organ") || FridgeIsA(t, "/obj/item/bodypart") || FridgeIsA(t, "/obj/item/reagent_containers/syringe") || FridgeIsA(t, "/obj/item/reagent_containers/glass/bottle") || FridgeIsA(t, "/obj/item/reagent_containers/medspray");
                case "chemistry":
                    if (FridgeIsA(t, "/obj/item/storage/pill_bottle"))
                    {
                        if (e.Contents.Count == 0) return false;
                        foreach (ItemEntity i in e.Contents) if (!FridgeAccepts(m, i)) return false;
                        return true;
                    }
                    if (!FridgeIsA(t, "/obj/item/reagent_containers")) return false;
                    if (FridgeIsA(t, "/obj/item/reagent_containers/pill")) return true;   // empty pill prank ok
                    if (!filled) return false;
                    return FridgeIsA(t, "/obj/item/reagent_containers/syringe") || FridgeIsA(t, "/obj/item/reagent_containers/glass/bottle") || FridgeIsA(t, "/obj/item/reagent_containers/glass/beaker") || FridgeIsA(t, "/obj/item/reagent_containers/spray") || FridgeIsA(t, "/obj/item/reagent_containers/chem_pack");
                case "disks": return FridgeIsA(t, "/obj/item/disk");
                default:
                    return FridgeIsA(t, "/obj/item/reagent_containers/food/snacks/grown") || FridgeIsA(t, "/obj/item/seeds") || FridgeIsA(t, "/obj/item/grown");
            }
        }

        /// <summary>The mapped fridges' initial_contents (InitContainers).</summary>
        void InitFridges()
        {
            foreach (Machine m in machinesByClass("smartfridge"))
            {
                foreach (string type in m.Info.contents)
                {
                    ItemDef d = Content.Item(type);
                    if (d == null) continue;
                    ItemEntity e = SpawnItem(d, m.Center, false);
                    StoreIn(m, e);
                }
                if (m.Type == "/obj/machinery/smartfridge/organ/preloaded")
                {
                    if (fridgeRng == null) fridgeRng = new System.Random(6427);
                    string[] organs = { "/obj/item/organ/tongue", "/obj/item/organ/brain", "/obj/item/organ/heart", "/obj/item/organ/liver", "/obj/item/organ/ears", "/obj/item/organ/eyes", "/obj/item/organ/tail", "/obj/item/organ/stomach" };
                    ItemDef od = Content.Item(organs[fridgeRng.Next(organs.Length)]);
                    if (od != null) StoreIn(m, SpawnItem(od, m.Center, false));
                }
            }
        }

        /// <summary>smartfridge/attackby: one thing, or a bag's worth.</summary>
        public string FridgeLoad(CrewMember c, Machine m, ItemEntity e)
        {
            if (m.Broken || !AreaPowered(m.Area)) return m.Name + " не работает.";
            if (FridgeIsA(e.Def.type, "/obj/item/storage/bag"))
            {
                int moved = 0;
                foreach (ItemEntity i in new List<ItemEntity>(e.Contents))
                {
                    if (m.Contents.Count >= FridgeCapacity(m)) break;
                    if (!FridgeAccepts(m, i)) continue;
                    e.Contents.Remove(i); i.InItem = null; i.Container = m; i.Pos = m.Center; m.Contents.Add(i); moved++;
                }
                if (ContainerChanged != null) ContainerChanged(m);
                return moved > 0 ? "Вы загружаете в " + m.Name + " всё подходящее из " + ItemName(e) + " (" + moved + ")." : "В " + ItemName(e) + " нет ничего подходящего.";
            }
            if (!FridgeAccepts(m, e)) return m.Name + " это не принимает.";
            if (m.Contents.Count >= FridgeCapacity(m)) return m.Name + " полон.";
            StoreIn(m, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы кладёте " + ItemName(e) + " в " + m.Name + ".";
        }

        /// <summary>The window's Vend: up to n of the things named so.</summary>
        public string FridgeVend(CrewMember c, Machine m, string name, int n)
        {
            if (m.Broken || !AreaPowered(m.Area)) return m.Name + " не работает.";
            if ((m.Center - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            int given = 0;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                if (given >= n) break;
                if (ItemName(e) != name) continue;
                m.Contents.Remove(e);
                e.Container = null;
                e.Pos = m.Center + new Vector2(0f, -0.6f);
                if (given == 0 && c.Hands[c.ActiveHand] == null) Give(c, e);
                else { AddToCell(e); if (ItemsChanged != null) ItemsChanged(Cell(e.Pos)); }
                given++;
            }
            if (ContainerChanged != null) ContainerChanged(m);
            return given > 0 ? m.Name + " выдаёт " + name + " ×" + given + "." : null;
        }

        /// <summary>The contents grouped by name, for the window.</summary>
        public List<KeyValuePair<string, int>> FridgeList(Machine m)
        {
            Dictionary<string, int> count = new Dictionary<string, int>();
            List<string> order = new List<string>();
            foreach (ItemEntity e in m.Contents)
            {
                string n = ItemName(e);
                int have;
                if (!count.TryGetValue(n, out have)) order.Add(n);
                count[n] = have + 1;
            }
            order.Sort();
            List<KeyValuePair<string, int>> l = new List<KeyValuePair<string, int>>();
            foreach (string n in order) l.Add(new KeyValuePair<string, int>(n, count[n]));
            return l;
        }
    }
}
