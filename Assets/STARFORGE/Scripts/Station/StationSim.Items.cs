using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Items on the floor and in hands: pick up, drop, equip, use, starting kits.</summary>
    public partial class StationSim
    {
        public readonly List<ItemEntity> Items = new List<ItemEntity>();
        readonly Dictionary<int, List<ItemEntity>> itemsByCell = new Dictionary<int, List<ItemEntity>>();
        int nextItemId = 1;
        /// <summary>Raised when floor items change in a cell (the renderer rebuilds that chunk).</summary>
        public event System.Action<Int2> ItemsChanged;

        static readonly string[][] Kits =
        {
            new[] { "engineering", "/obj/item/wrench", "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/weldingtool", "/obj/item/wirecutters", "/obj/item/multitool", "/obj/item/stack/cable_coil" },
            new[] { "security", "/obj/item/melee/baton/loaded", "/obj/item/restraints/handcuffs", "/obj/item/gun/energy/disabler", "/obj/item/flashlight" },
            new[] { "medical", "/obj/item/stack/medical/bruise_pack", "/obj/item/stack/medical/ointment", "/obj/item/stack/medical/bruise_pack" },
            new[] { "science", "/obj/item/analyzer", "/obj/item/screwdriver", "/obj/item/multitool" },
            new[] { "robotics", "/obj/item/screwdriver", "/obj/item/weldingtool", "/obj/item/multitool", "/obj/item/crowbar", "/obj/item/wrench" },
            new[] { "supply", "/obj/item/crowbar", "/obj/item/flashlight" },
            new[] { "service", "/obj/item/flashlight" },
            new[] { "command", "/obj/item/flashlight" },
        };

        void InitItems()
        {
            foreach (StationItemSpawn s in Map.File.items)
            {
                ItemDef def = Content.Item(s.type);
                if (def == null) continue;
                ItemEntity e = SpawnItem(def, new Vector2(s.x + 0.5f + s.px / 32f, s.y + 0.5f + s.py / 32f), false);
                StationArea a = Map.AreaAt(s.x, s.y);
                e.Origin = a != null ? a.department : "";
            }
        }

        static int CellKey(Vector2 p, int w) { return Mathf.FloorToInt(p.x) + Mathf.FloorToInt(p.y) * w; }

        public ItemEntity SpawnItem(ItemDef def, Vector2 pos, bool notify)
        {
            ItemEntity e = new ItemEntity();
            e.Id = nextItemId++;
            e.Def = def;
            e.Pos = pos;
            e.Amount = Mathf.Max(1, def.stack);
            Items.Add(e);
            AddToCell(e);
            if (notify && ItemsChanged != null) ItemsChanged(new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y)));
            return e;
        }

        public ItemEntity SpawnItem(string type, Vector2 pos)
        {
            ItemDef d = Content.ItemLike(type);
            return d != null ? SpawnItem(d, pos, true) : null;
        }

        void AddToCell(ItemEntity e)
        {
            int k = CellKey(e.Pos, Map.Width);
            List<ItemEntity> l;
            if (!itemsByCell.TryGetValue(k, out l)) { l = new List<ItemEntity>(); itemsByCell[k] = l; }
            l.Add(e);
        }

        void RemoveFromCell(ItemEntity e)
        {
            List<ItemEntity> l;
            if (itemsByCell.TryGetValue(CellKey(e.Pos, Map.Width), out l)) l.Remove(e);
        }

        public List<ItemEntity> ItemsAt(Int2 cell)
        {
            List<ItemEntity> l;
            return itemsByCell.TryGetValue(cell.x + cell.y * Map.Width, out l) ? l : null;
        }

        public ItemEntity NearestFloorItem(Vector2 pos, float range, System.Predicate<ItemDef> pred)
        {
            ItemEntity best = null;
            float bd = range * range;
            int r = Mathf.CeilToInt(range);
            Int2 c = new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    List<ItemEntity> l = ItemsAt(new Int2(c.x + dx, c.y + dy));
                    if (l == null) continue;
                    foreach (ItemEntity e in l)
                    {
                        if (pred != null && !pred(e.Def)) continue;
                        float d = (e.Pos - pos).sqrMagnitude;
                        if (d < bd) { bd = d; best = e; }
                    }
                }
            return best;
        }

        public void Destroy(ItemEntity e)
        {
            if (e.Holder != null) Unhold(e.Holder, e);
            else if (e.Container != null) { e.Container.Contents.Remove(e); e.Container = null; }
            else { RemoveFromCell(e); if (ItemsChanged != null) ItemsChanged(Cell(e.Pos)); }
            Items.Remove(e);
        }

        static Int2 Cell(Vector2 p) { return new Int2(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)); }

        void Unhold(CrewMember c, ItemEntity e)
        {
            for (int h = 0; h < 2; h++) if (c.Hands[h] == e) c.Hands[h] = null;
            c.Backpack.Remove(e);
            List<string> slots = new List<string>();
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn) if (kv.Value == e) slots.Add(kv.Key);
            foreach (string s in slots) c.Worn.Remove(s);
            e.Holder = null;
        }

        /// <summary>Puts an item into a free hand (or backpack). Returns false if there is no room.</summary>
        public bool Give(CrewMember c, ItemEntity e)
        {
            if (e.Container != null) { e.Container.Contents.Remove(e); e.Container = null; }
            else if (e.Holder == null) { RemoveFromCell(e); if (ItemsChanged != null) ItemsChanged(Cell(e.Pos)); }
            else Unhold(e.Holder, e);
            if (c.Hands[c.ActiveHand] == null) c.Hands[c.ActiveHand] = e;
            else if (c.Hands[1 - c.ActiveHand] == null) c.Hands[1 - c.ActiveHand] = e;
            else if (c.Backpack.Count < 12) c.Backpack.Add(e);
            else { e.Pos = c.Position; AddToCell(e); if (ItemsChanged != null) ItemsChanged(c.Cell); return false; }
            e.Holder = c;
            return true;
        }

        public bool PickUp(CrewMember c, ItemEntity e)
        {
            if (e == null || e.Holder != null || (e.Pos - c.Position).magnitude > 1.6f || !c.CanAct) return false;
            if (c.Hands[0] != null && c.Hands[1] != null && c.Backpack.Count >= 12) return false;
            Give(c, e);
            if (!string.IsNullOrEmpty(e.Origin) && e.Origin != c.Department && IsRestrictedOrigin(e.Origin) && !EntitledTo(c, e.Origin))
                ReportCrime(c, CrimeKind.Theft, "кража: " + e.Def.name, 1);
            e.Origin = "";
            return true;
        }

        /// <summary>The captain may take anything; heads oversee their department and command; security may seize evidence.</summary>
        static bool EntitledTo(CrewMember c, string dept)
        {
            if (c.Job == null) return false;
            if (c.Job.id == "captain") return true;
            if (c.Job.head && (dept == "command" || dept == c.Department)) return true;
            return c.Department == "security" && dept != "command";
        }

        static bool IsRestrictedOrigin(string dept)
        {
            return dept == "security" || dept == "command" || dept == "science" || dept == "medical" || dept == "engineering" || dept == "robotics";
        }

        public void Drop(CrewMember c, ItemEntity e)
        {
            if (e == null || e.Holder != c) return;
            Unhold(c, e);
            e.Pos = c.Position + new Vector2((Random01 - 0.5f) * 0.3f, -0.15f);
            AddToCell(e);
            if (ItemsChanged != null) ItemsChanged(c.Cell);
        }

        /// <summary>Wears clothing from a hand into its slot (suit, head, ...), or takes it off back into the hand.</summary>
        public bool Equip(CrewMember c, ItemEntity e)
        {
            if (e == null || string.IsNullOrEmpty(e.Def.slot)) return false;
            ItemEntity old;
            if (c.Worn.TryGetValue(e.Def.slot, out old) && old != null)
            {
                c.Worn.Remove(e.Def.slot);
                old.Holder = null;
                Give(c, old);
            }
            Unhold(c, e);
            c.Worn[e.Def.slot] = e;
            e.Holder = c;
            return true;
        }

        public void Unequip(CrewMember c, string slot)
        {
            ItemEntity e;
            if (!c.Worn.TryGetValue(slot, out e)) return;
            c.Worn.Remove(slot);
            e.Holder = null;
            Give(c, e);
        }

        void GiveStartingKit(CrewMember c)
        {
            foreach (string[] kit in Kits)
            {
                if (kit[0] != c.Department) continue;
                for (int i = 1; i < kit.Length; i++)
                {
                    ItemDef d = Content.ItemLike(kit[i]);
                    if (d == null) continue;
                    ItemEntity e = SpawnItem(d, c.Position, false);
                    Give(c, e);
                }
            }
            if (c.IsPlayer)
            {
                // ID card and backpack are worn from the start (the job uniform is part of the body sprite).
                foreach (string[] w in new[] { new[] { "id", "/obj/item/card/id" }, new[] { "back", "/obj/item/storage/backpack" } })
                {
                    ItemDef wd = Content.Item(w[1]) ?? Content.ItemLike(w[1]);
                    if (wd == null || c.Worn.ContainsKey(w[0])) continue;
                    ItemEntity we = SpawnItem(wd, c.Position, false);
                    RemoveFromCell(we);
                    we.Holder = c;
                    c.Worn[w[0]] = we;
                }
                // The player starts with empty hands; tools go to the backpack.
                for (int h = 0; h < 2; h++)
                    if (c.Hands[h] != null) { c.Backpack.Add(c.Hands[h]); c.Hands[h] = null; }
                foreach (string type in c.Profile.loadout)
                {
                    ItemDef d = Content.Item(type);
                    if (d == null) continue;
                    ItemEntity e = SpawnItem(d, c.Position, false);
                    Give(c, e);
                    for (int h = 0; h < 2; h++)
                        if (c.Hands[h] == e) { c.Hands[h] = null; c.Backpack.Add(e); }
                }
            }
        }

        public bool HasItemKind(CrewMember c, string kind)
        {
            return c.FindItem(d => d.kind == kind) != null;
        }

        /// <summary>Medical stacks heal brute or burn on a patient (or yourself).</summary>
        public bool UseMedical(CrewMember user, CrewMember patient, ItemEntity e)
        {
            if (e == null || e.Def.kind != "medical" || (user.Position - patient.Position).magnitude > 1.8f) return false;
            float heal = 25f + (user.Job != null ? user.Job.Skill("medicine") * 0.3f : 0f);
            patient.Heal(heal);
            if (patient.Dead && patient.Damage < 180f && user.Department == "medical")
            {
                patient.Dead = false;
                Say(user, "Есть пульс! Возвращайся, " + patient.FirstName + ".");
            }
            e.Amount--;
            if (e.Amount <= 0) Destroy(e);
            user.ChangeOpinion(patient, 1f);
            patient.ChangeOpinion(user, 8f);
            return true;
        }
    }
}
