using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Mining odds and ends of BM. The mining satchel (storage/bag/ore, belt or pocket or hand): wherever its wearer
    /// steps, the ore on that tile goes into it (Pickup_ores), up to 50 ore in all (max_combined_stack_amount); a
    /// satchel used on the ore redemption machine empties into it. The stacking machine (mining/machine_stacking.dm)
    /// takes the sheets that land on its input side (input_dir; EAST unless the map says otherwise): with the ore silo
    /// connected (a station-level machine at round start) the material ones go into the silo, 2000 a sheet; the rest are
    /// stacked inside and every 50 (stack_amt) come out as one stack on the output side (output_dir, WEST).
    /// </summary>
    public partial class StationSim
    {
        public const int SatchelCapacity = 50, StackAmt = 50, SheetMaterial = 2000;
        readonly Dictionary<CrewMember, Int2> satchelCell = new Dictionary<CrewMember, Int2>();
        readonly Dictionary<Machine, Dictionary<string, int>> stackerStore = new Dictionary<Machine, Dictionary<string, int>>();
        float stackerTimer;

        public static bool IsOreSatchel(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/storage/bag/ore"); }

        public ItemEntity SatchelOf(CrewMember c)
        {
            foreach (string s in new[] { "belt", "pocket_l", "pocket_r", "suit_storage" })
            {
                ItemEntity e;
                if (c.Worn.TryGetValue(s, out e) && e != null && IsOreSatchel(e.Def)) return e;
            }
            foreach (ItemEntity h in c.Hands) if (h != null && IsOreSatchel(h.Def)) return h;
            return null;
        }

        public static int SatchelLoad(ItemEntity bag) { int n = 0; foreach (ItemEntity o in bag.Contents) n += Mathf.Max(1, o.Amount); return n; }

        /// <summary>Pickup_ores: the ore on the wearer's tile into the satchel.</summary>
        public int SatchelPickup(CrewMember c)
        {
            ItemEntity bag = SatchelOf(c);
            if (bag == null) return 0;
            List<ItemEntity> here = ItemsAt(c.Cell);
            if (here == null) return 0;
            int got = 0;
            foreach (ItemEntity o in new List<ItemEntity>(here))
            {
                if (!o.Def.type.StartsWith("/obj/item/stack/ore")) continue;
                int room = SatchelCapacity - SatchelLoad(bag);
                if (room <= 0) break;
                if (o.Amount > room)
                {
                    ItemEntity part = SpawnItem(o.Def, c.Position, false);
                    RemoveFromCell(part);
                    part.Amount = room; o.Amount -= room;
                    AddOreTo(bag, part);
                    got += room;
                    break;
                }
                RemoveFromCell(o);
                got += Mathf.Max(1, o.Amount);
                AddOreTo(bag, o);
            }
            if (got > 0 && ItemsChanged != null) ItemsChanged(c.Cell);
            return got;
        }

        void AddOreTo(ItemEntity bag, ItemEntity o)
        {
            foreach (ItemEntity have in bag.Contents)
                if (have.Def == o.Def) { have.Amount += Mathf.Max(1, o.Amount); Destroy(o); return; }   // stack storage merges the same ore
            o.InItem = bag;
            o.Holder = null;
            bag.Contents.Add(o);
        }

        void TickSatchels()
        {
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon) continue;
                Int2 last;
                if (satchelCell.TryGetValue(c, out last) && last == c.Cell) continue;
                satchelCell[c] = c.Cell;
                SatchelPickup(c);
            }
        }

        // ------------------------------------------------------------ stacking machine

        Int2 StackerSide(Machine m, bool input)
        {
            int dir = input ? 4 : 8;
            if (m.Info != null && !string.IsNullOrEmpty(m.Info.id) && m.Info.id.Contains(","))
            {
                string[] p = m.Info.id.Split(',');
                int v;
                if (int.TryParse(p[input ? 0 : 1], out v) && v > 0) dir = v;
            }
            Int2 d = DirVec(dir);
            return new Int2(m.X + d.x, m.Y + d.y);
        }

        public int StackerHolds(Machine m, string type) { Dictionary<string, int> s; int n; return stackerStore.TryGetValue(m, out s) && s.TryGetValue(type, out n) ? n : 0; }

        /// <summary>process_sheet for the sheets on the input tile.</summary>
        void TickStackers(float dt)
        {
            stackerTimer -= dt;
            if (stackerTimer > 0f) return;
            stackerTimer = 0.5f;
            foreach (Machine m in machinesByClass("stacker"))
            {
                if (m.Broken || !AreaPowered(m.Area)) continue;
                Int2 inCell = StackerSide(m, true);
                List<ItemEntity> here = ItemsAt(inCell);
                if (here == null) continue;
                foreach (ItemEntity e in new List<ItemEntity>(here))
                {
                    if (!e.Def.type.StartsWith("/obj/item/stack/sheet") || e.Holder != null) continue;
                    int n = Mathf.Max(1, e.Amount);
                    string mat = MaterialOf(e.Def);
                    if (mat.Length > 0 && Silo.ContainsKey(mat))   // the silo takes what it stores
                    {
                        Silo[mat] += n * SheetMaterial;
                        Destroy(e);
                        continue;
                    }
                    Dictionary<string, int> store;
                    if (!stackerStore.TryGetValue(m, out store)) stackerStore[m] = store = new Dictionary<string, int>();
                    int have; store.TryGetValue(e.Def.type, out have);
                    have += n;
                    ItemDef def = e.Def;
                    Destroy(e);
                    while (have >= StackAmt)
                    {
                        Int2 o = StackerSide(m, false);
                        ItemEntity outStack = SpawnItem(def, new Vector2(o.x + 0.5f, o.y + 0.5f), true);
                        if (outStack != null) outStack.Amount = StackAmt;
                        have -= StackAmt;
                    }
                    store[def.type] = have;
                }
                if (ItemsChanged != null) ItemsChanged(inCell);
            }
        }
    }
}
