using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Suit storage units (BM suit_storage_unit.dm): the unit opens and shows what it holds (suit, helmet, mask,
    /// storage slot) instead of throwing it on the floor; an open unit gives its things into an empty hand one by one
    /// (suit, then helmet, mask, the rest), takes a suit, helmet or mask from the hand into its free slot, and shuts
    /// when clicked open and empty-handed with nothing more to take.
    /// </summary>
    public partial class StationSim
    {
        public static string SsuSlot(ItemDef d)
        {
            if (d == null) return "storage";
            if (d.slot == "suit") return "suit";
            if (d.slot == "head") return "helm";
            if (d.slot == "mask") return "mask";
            return "storage";
        }

        public ItemEntity SsuItem(Machine m, string slot)
        {
            foreach (ItemEntity e in m.Contents) if (SsuSlot(e.Def) == slot) return e;
            return null;
        }

        public string UseSuitStorage(CrewMember c, Machine m)
        {
            if (!m.Opened)
            {
                if (m.Locked) return m.Name + ": заблокировано.";
                m.Opened = true;
                Sfx("closet_open", m.Center);
                if (ContainerChanged != null) ContainerChanged(m);
                return m.Name + " открыт" + (m.Contents.Count > 0 ? ": " + SsuList(m) + "." : ", внутри пусто.");
            }
            ItemEntity h = c.HeldItem;
            if (h != null)
            {
                string slot = SsuSlot(h.Def);
                if (SsuItem(m, slot) != null) return "Это место в блоке уже занято.";
                if (slot == "storage" && h.Def.wclass > 3) return "Слишком большое для отсека хранения.";
                StoreIn(m, h);
                Sfx("button", m.Center);
                if (ContainerChanged != null) ContainerChanged(m);
                return h.Def.name + " — в блок.";
            }
            foreach (string slot in new[] { "suit", "helm", "mask", "storage" })
            {
                ItemEntity e = SsuItem(m, slot);
                if (e == null) continue;
                Give(c, e);
                e.Container = null;
                if (ContainerChanged != null) ContainerChanged(m);
                return "Вы берёте " + e.Def.name + ".";
            }
            m.Opened = false;
            Sfx("closet_close", m.Center);
            if (ContainerChanged != null) ContainerChanged(m);
            return m.Name + " закрыт.";
        }

        string SsuList(Machine m)
        {
            System.Collections.Generic.List<string> l = new System.Collections.Generic.List<string>();
            foreach (ItemEntity e in m.Contents) l.Add(e.Def.name);
            return string.Join(", ", l.ToArray());
        }
    }
}
