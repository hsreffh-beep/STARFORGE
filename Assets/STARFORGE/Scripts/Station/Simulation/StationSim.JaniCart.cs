using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The janitorial cart of BM (game/objects/structures/janicart.dm): a rolling 100 u open bucket with one slot each for a
    /// mop, a broom, a trash bag, a space cleaner spray and a light replacer, and up to 4 wet floor signs. A mop that is not
    /// full takes 5 u from the bucket; a full one (or a dry bucket) goes into its slot. A beaker or bucket pours into it.
    /// With a trash bag in the cart, anything else goes into the bag. A crowbar tips the bucket onto the floor. A hand takes
    /// a tool out (the radial menu: the window).
    /// </summary>
    public partial class StationSim
    {
        public const float JaniCartVolume = 100f;
        public const int JaniCartSigns = 4;
        readonly Dictionary<Machine, ReagentHolder> cartBuckets = new Dictionary<Machine, ReagentHolder>();

        public ReagentHolder CartBucket(Machine m)
        {
            ReagentHolder h;
            if (!cartBuckets.TryGetValue(m, out h)) cartBuckets[m] = h = new ReagentHolder(JaniCartVolume);
            return h;
        }

        /// <summary>The cart slot a thing belongs in ("" for none): mop, broom, bag, spray, replacer, sign.</summary>
        public static string CartSlot(ItemDef d)
        {
            string t = d.type;
            if (IsMop(d)) return "mop";
            if (t.StartsWith("/obj/item/broom")) return "broom";
            if (t.StartsWith("/obj/item/storage/bag/trash")) return "bag";
            if (t.StartsWith("/obj/item/reagent_containers/spray/cleaner")) return "spray";
            if (t.StartsWith("/obj/item/lightreplacer")) return "replacer";
            if (t.StartsWith("/obj/item/clothing/suit/caution")) return "sign";
            return "";
        }

        public static string CartSlotName(string slot)
        {
            switch (slot)
            {
                case "mop": return "Швабра";
                case "broom": return "Метла";
                case "bag": return "Мешок для мусора";
                case "spray": return "Распылитель";
                case "replacer": return "Лампозаменитель";
                default: return "Знак «Мокрый пол»";
            }
        }

        public ItemEntity CartItem(Machine m, string slot) { return m.Contents.Find(e => CartSlot(e.Def) == slot); }
        public int CartSigns(Machine m) { return m.Contents.FindAll(e => CartSlot(e.Def) == "sign").Count; }

        public string UseOnJaniCart(CrewMember c, Machine m, ItemEntity h)
        {
            ReagentHolder bucket = CartBucket(m);
            string slot = CartSlot(h.Def);
            if (slot == "mop")
            {
                ReagentHolder mc = MopChem(h);
                if (mc.Total < MopCap(h.Def))
                {
                    if (bucket.Total < 1f) { if (CartItem(m, "mop") != null) return m.Name + ": нет воды!"; }
                    else
                    {
                        bucket.TransferTo(mc, 5f);
                        Sfx("slosh", m.Center);
                        return "Вы смачиваете " + h.Def.name + " в " + m.Name + ".";
                    }
                }
            }
            if (slot == "sign")
            {
                if (CartSigns(m) >= JaniCartSigns) return m.Name + " не вмещает больше знаков!";
                return PutInCart(c, m, h);
            }
            if (slot != "")
            {
                if (CartItem(m, slot) != null) return "В " + m.Name + " уже есть такое!";
                return PutInCart(c, m, h);
            }
            // an open reagent container pours into the bucket (OPENCONTAINER)
            if (h.Chem != null && h.Chem.Total > 0f && h.Def.type.StartsWith("/obj/item/reagent_containers/glass"))
            {
                if (bucket.Total >= JaniCartVolume) return m.Name + " полон.";
                float moved = h.Chem.TransferTo(bucket, h.Def.transfer > 0 ? h.Def.transfer : 10f);
                Sfx("slosh", m.Center);
                return "Вы переливаете " + moved.ToString("0") + " ед. в " + m.Name + ".";
            }
            ItemEntity bag = CartItem(m, "bag");
            if (bag != null)
            {
                if (!CanStore(bag, h)) return h.Def.name + " не лезет в " + bag.Def.name + ".";
                Unhold(c, h);
                bag.Contents.Add(h);
                h.InItem = bag;
                h.Container = null;
                Sfx("rustle", m.Center);
                return "Вы кладёте " + ItemName(h) + " в " + bag.Def.name + ".";
            }
            if (h.Def.tool == "crowbar")
            {
                if (bucket.Total <= 0f) return "Ведро пустое.";
                bucket.Clear();
                AddMess(m.Cell, "fx_bm_drip1");   // reagents.reaction(loc): the water lands on the floor
                Sfx("slosh", m.Center);
                return "Вы выливаете ведро " + m.Name + " на пол.";
            }
            return null;
        }

        string PutInCart(CrewMember c, Machine m, ItemEntity h)
        {
            StoreIn(m, h);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы кладёте " + ItemName(h) + " в " + m.Name + ".";
        }

        public string TakeFromCart(CrewMember c, Machine m, string slot)
        {
            if ((m.Center - c.Position).magnitude > 1.9f) return "Слишком далеко.";
            ItemEntity e = CartItem(m, slot);
            if (e == null) return null;
            m.Contents.Remove(e);
            e.Container = null;
            e.Pos = c.Position;
            Give(c, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы берёте " + ItemName(e) + " из " + m.Name + ".";
        }
    }
}
