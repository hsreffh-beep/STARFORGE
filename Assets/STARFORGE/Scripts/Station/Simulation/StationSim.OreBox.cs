using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The ore box (BM code/modules/mining/satchel_ore_boxdm.dm): a heavy wooden box a miner drags along and fills.
    ///   - Ore in hand goes in (attackby: /obj/item/stack/ore).
    ///   - A satchel or any bag empties its ore into it (COMSIG_TRY_STORAGE_TAKE_TYPE ore).
    ///   - An empty hand opens its release hatch: everything inside goes out onto its tile, as stacks (ui "removeall").
    ///   - A crowbar pries it apart in 5 s: four wooden planks, and the ore falls out.
    ///   - It is dense and can be pulled; what it holds stays with it wherever it is dragged.
    /// </summary>
    public partial class StationSim
    {
        readonly Dictionary<int, Dictionary<string, int>> oreBoxes = new Dictionary<int, Dictionary<string, int>>();

        public bool IsOreBox(int k)
        {
            return k >= 0 && k < Map.File.objects.Length && !Map.Removed[k] && Map.File.objects[k].type.StartsWith("/obj/structure/ore_box");
        }

        Dictionary<string, int> OreBox(int k)
        {
            Dictionary<string, int> d;
            if (!oreBoxes.TryGetValue(k, out d)) oreBoxes[k] = d = new Dictionary<string, int>();
            return d;
        }

        public int OreBoxCount(int k)
        {
            Dictionary<string, int> d;
            if (!oreBoxes.TryGetValue(k, out d)) return 0;
            int n = 0;
            foreach (int v in d.Values) n += v;
            return n;
        }

        /// <summary>What is inside, by name ("Iron ore ×12, Sand ×3"), or that it is empty.</summary>
        public string OreBoxContents(int k)
        {
            Dictionary<string, int> d;
            if (!oreBoxes.TryGetValue(k, out d) || d.Count == 0) return "Ящик для руды пуст.";
            List<string> parts = new List<string>();
            foreach (KeyValuePair<string, int> kv in d)
            {
                ItemDef def = Content.Item(kv.Key);
                parts.Add((def != null ? def.name : kv.Key) + " ×" + kv.Value);
            }
            return "В ящике: " + string.Join(", ", parts.ToArray()) + ".";
        }

        /// <summary>attackby: ore, or a bag's ore, into the box.</summary>
        public string OreBoxInsert(CrewMember c, int k, ItemEntity held)
        {
            if (!IsOreBox(k) || held == null) return null;
            Dictionary<string, int> d = OreBox(k);
            if (held.Def.type.StartsWith("/obj/item/stack/ore"))
            {
                int v; d.TryGetValue(held.Def.type, out v);
                d[held.Def.type] = v + held.Amount;
                int amt = held.Amount;
                Destroy(held);
                Sfx("rustle", c.Position);
                return "Вы ссыпаете " + held.Def.name + " (" + amt + ") в ящик.";
            }
            if (held.Contents.Count > 0)
            {
                int moved = 0;
                foreach (ItemEntity o in new List<ItemEntity>(held.Contents))
                {
                    if (!o.Def.type.StartsWith("/obj/item/stack/ore")) continue;
                    int v; d.TryGetValue(o.Def.type, out v);
                    d[o.Def.type] = v + o.Amount;
                    moved += o.Amount;
                    Destroy(o);
                }
                if (moved == 0) return null;
                Sfx("rustle", c.Position);
                return "Вы высыпаете руду из " + held.Def.name + " в ящик (" + moved + ").";
            }
            return null;
        }

        /// <summary>dump_box_contents: every ore out onto the box's tile, in stacks no bigger than a stack holds.</summary>
        public int OreBoxDump(int k)
        {
            Dictionary<string, int> d;
            if (!oreBoxes.TryGetValue(k, out d) || d.Count == 0) return 0;
            StationObject o = Map.File.objects[k];
            Vector2 at = new Vector2(o.x + 0.5f, o.y + 0.5f);
            int total = 0;
            foreach (KeyValuePair<string, int> kv in d)
            {
                ItemDef def = Content.Item(kv.Key);
                if (def == null) continue;
                int left = kv.Value, per = Mathf.Max(1, def.stack > 1 ? def.stack : 50);
                while (left > 0)
                {
                    ItemEntity s = SpawnItem(def, at + new Vector2(RandRange(-0.2f, 0.2f), RandRange(-0.2f, 0.2f)), false);
                    if (s == null) break;
                    s.Amount = Mathf.Min(per, left);
                    left -= s.Amount;
                    total += s.Amount;
                }
            }
            d.Clear();
            if (ItemsChanged != null) ItemsChanged(new Int2(o.x, o.y));
            return total;
        }

        /// <summary>crowbar_act → deconstruct: four planks, the ore out, the box gone.</summary>
        public string PryOreBox(CrewMember c, int k)
        {
            if (!IsOreBox(k)) return null;
            StationObject o = Map.File.objects[k];
            OreBoxDump(k);
            ItemDef wood = Content.Item("/obj/item/stack/sheet/mineral/wood");
            if (wood != null) { ItemEntity w = SpawnItem(wood, new Vector2(o.x + 0.5f, o.y + 0.5f), false); if (w != null) w.Amount = 4; }
            oreBoxes.Remove(k);
            AdminDeleteObject(k);
            Sfx("crowbar", c.Position);
            return "Вы разламываете ящик для руды.";
        }
    }
}
