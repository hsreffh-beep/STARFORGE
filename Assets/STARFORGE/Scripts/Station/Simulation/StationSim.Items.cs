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
            new[] { "engineering", "/obj/item/t_scanner", "/obj/item/wrench", "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/weldingtool", "/obj/item/wirecutters", "/obj/item/multitool", "/obj/item/stack/cable_coil" },
            new[] { "security", "/obj/item/melee/baton/loaded", "/obj/item/restraints/handcuffs", "/obj/item/gun/energy/disabler", "/obj/item/flashlight" },
            new[] { "medical", "/obj/item/defibrillator/loaded", "/obj/item/stack/medical/gauze", "/obj/item/stack/medical/bruise_pack", "/obj/item/stack/medical/ointment", "/obj/item/stack/medical/bruise_pack", "/obj/item/bonesetter", "/obj/item/stack/medical/bone_gel" },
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
            if (def.type != null && def.type.StartsWith("/obj/item/radio") && def.type.EndsWith("/off")) e.Muted = true;   // BM radio/off: listening = FALSE
            InitAmmo(e);
            if (def.volume > 0f || (def.reagents != null && def.reagents.Length > 0))
            {
                float sum = 0f;
                if (def.reagents != null) foreach (ReagentAmount ra in def.reagents) sum += ra.amount;
                e.Chem = new ReagentHolder(Mathf.Max(def.volume, sum));
                if (def.reagents != null) foreach (ReagentAmount ra in def.reagents) e.Chem.Add(ra.id, ra.amount, AtmosGrid.T20C);
                e.Chem.LastReaction = null;
                InitBloodPack(e);
            }
            // BM grown/New: produce made without a plant still carries its default seed's reagents
            if (e.Chem == null || e.Chem.Total <= 0f) { SeedDef sd0 = def.type.Contains("/grown") ? Botany.SeedOfProduct(def.type) : null; if (sd0 != null) GrowProduct(e, PlantSeed.Of(sd0)); }
            if (def.type == AmeJar) e.Charge = AmeJarFuel;   // containment_jar.dm fuel = 10000
            if (def.type.StartsWith("/obj/item/stack/cable_coil")) e.Amount = def.type.Contains("five") ? 5 : 30;   // BM MAXCOIL
            Items.Add(e);
            PopulateStorage(e);
            if (IsHypoMk2(def)) InitHypoMk2(e);   // BM hypospray Mk.II: its start vial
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

        /// <summary>Tests dress a crew member directly: the item leaves its floor cell.</summary>
        public void RemoveFromCellForTest(ItemEntity e) { RemoveFromCell(e); }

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
            if (e.InItem != null) { e.InItem.Contents.Remove(e); e.InItem = null; }
            else if (e.Holder != null) Unhold(e.Holder, e);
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
            if (e.InItem != null) { e.InItem.Contents.Remove(e); e.InItem = null; }
            else if (e.Container != null) { e.Container.Contents.Remove(e); e.Container = null; }
            else if (e.Holder == null) { RemoveFromCell(e); if (ItemsChanged != null) ItemsChanged(Cell(e.Pos)); }
            else Unhold(e.Holder, e);
            if (c.Hands[c.ActiveHand] == null) c.Hands[c.ActiveHand] = e;
            else if (c.Hands[1 - c.ActiveHand] == null) c.Hands[1 - c.ActiveHand] = e;
            else if (c.Backpack.Count < 12) c.Backpack.Add(e);
            else { e.Pos = c.Position; AddToCell(e); if (ItemsChanged != null) ItemsChanged(c.Cell); return false; }
            e.Holder = c;
            AddFingerprint(c, e);   // BM add_fingerprint (StationSim.Forensics)
            return true;
        }

        public bool PickUp(CrewMember c, ItemEntity e)
        {
            if (e == null || e.Holder != null || !Adjacent(c, e.Pos) || !c.CanAct) return false;
            if (c.Hands[0] != null && c.Hands[1] != null && c.Backpack.Count >= 12) return false;
            if (e.On && IsMousetrap(e.Def)) { TriggerMousetrap(e, c, null, true); return false; }   // mousetrap attack_hand: it snaps on the fingers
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
                if (e.Def.slot == "back") OnBackOff(c, old);
                old.Holder = null;
                Give(c, old);
            }
            Unhold(c, e);
            c.Worn[e.Def.slot] = e;
            e.Holder = c;
            if (e.Def.slot == "back") OnBackOn(c, e);
            return true;
        }

        public void Unequip(CrewMember c, string slot)
        {
            ItemEntity e;
            if (!c.Worn.TryGetValue(slot, out e)) return;
            c.Worn.Remove(slot);
            if (slot == "back") OnBackOff(c, e);
            e.Holder = null;
            Give(c, e);
        }

        /// <summary>Spawns an item straight into a body slot (no floor event).</summary>
        ItemEntity WearNew(CrewMember c, string type, string slot)
        {
            ItemDef d = Content.Item(type) ?? Content.ItemLike(type);
            if (d == null || c.Worn.ContainsKey(slot)) return null;
            ItemEntity e = SpawnItem(d, c.Position, false);
            RemoveFromCell(e);
            e.Holder = c;
            c.Worn[slot] = e;
            return e;
        }

        ItemEntity PackNew(CrewMember c, string type)
        {
            ItemDef d = Content.Item(type) ?? Content.ItemLike(type);
            if (d == null) return null;
            ItemEntity e = SpawnItem(d, c.Position, false);
            RemoveFromCell(e);
            e.Holder = c;
            c.Backpack.Add(e);
            return e;
        }

        /// <summary>
        /// Round-start equipment, everyone alike (BM /datum/outfit/job): the job outfit goes into the body slots,
        /// backpack_contents and the department tools into the backpack. Security carries the baton on the belt and the
        /// disabler in the vest holster (suit storage), so weapons are drawn from a slot when needed.
        /// </summary>
        void GiveStartingKit(CrewMember c)
        {
            if (c.IsSilicon) return;
            if (c.Job != null)
            {
                foreach (OutfitItem o in c.Job.outfit) WearNew(c, o.type, o.slot);
                foreach (string type in c.Job.backpack) PackNew(c, type);
            }
            if (c.Profile != null && c.Profile.quirks != null && c.Profile.quirks.Contains("tagger")) PackNew(c, "/obj/item/toy/crayon/spraycan");
            if (!c.Worn.ContainsKey("uniform")) WearNew(c, "/obj/item/clothing/under/color/grey", "uniform");
            if (!c.Worn.ContainsKey("id")) WearNew(c, "/obj/item/card/id", "id");
            if (!c.Worn.ContainsKey("back")) WearNew(c, "/obj/item/storage/backpack", "back");
            if (c.Job != null && c.Job.id == "mining")
            {
                // BM shaft miners go down to Lavaland with an explorer mask and an air tank (its air is not for breathing)
                if (!c.Worn.ContainsKey("mask")) WearNew(c, "/obj/item/clothing/mask/gas/explorer", "mask");
                if (WearNew(c, "/obj/item/tank/internals/emergency_oxygen", "suit_storage") == null) PackNew(c, "/obj/item/tank/internals/emergency_oxygen");
            }
            ItemEntity card;
            if (c.Worn.TryGetValue("id", out card) && card != null)
            {
                // The card carries the access (req_access is checked against it), the name and the assignment.
                card.Access = new AccessSet(c.Job != null ? c.Job.access : null);
                card.Registered = c.Name;
                card.Assignment = c.JobName;
            }
            // BM PDA: owner and ownjob set when the job equips it ("PDA-[owner] ([ownjob])")
            ItemEntity ownPda = PdaOf(c);
            if (ownPda != null && string.IsNullOrEmpty(ownPda.Registered)) { ownPda.Registered = c.Name; ownPda.Assignment = c.JobName; }
            foreach (string[] kit in Kits)
            {
                if (kit[0] != c.Department) continue;
                for (int i = 1; i < kit.Length; i++) PackNew(c, kit[i]);
            }
            if (c.Department == "security")
            {
                ItemEntity baton = c.Backpack.Find(e => e.Def.kind == "baton");
                ItemEntity gun = c.Backpack.Find(e => e.Def.kind == "gun");
                ItemEntity cuffs = c.Backpack.Find(e => e.Def.kind == "cuffs");
                ItemEntity pda;
                if (baton != null && c.Worn.TryGetValue("belt", out pda) && pda != null && !c.Worn.ContainsKey("pocket_r"))
                {
                    c.Worn.Remove("belt");
                    c.Worn["pocket_r"] = pda;
                }
                if (baton != null && !c.Worn.ContainsKey("belt")) { c.Backpack.Remove(baton); c.Worn["belt"] = baton; }
                if (gun != null && c.Worn.ContainsKey("suit") && !c.Worn.ContainsKey("suit_storage")) { c.Backpack.Remove(gun); c.Worn["suit_storage"] = gun; }
                if (cuffs != null && !c.Worn.ContainsKey("pocket_l")) { c.Backpack.Remove(cuffs); c.Worn["pocket_l"] = cuffs; }
            }
            while (c.Backpack.Count > 12) { ItemEntity e = c.Backpack[c.Backpack.Count - 1]; c.Backpack.RemoveAt(c.Backpack.Count - 1); Items.Remove(e); }
            if (c.IsPlayer)
            {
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
            if (e != null && e.Chem != null && (IsPill(e) || IsInjector(e))) return Medicate(user, patient, e) == null;
            if (RepairsProsthesis(e) && DamagedProsthesis(patient, user.Zone) >= 0) { string pr = RepairProsthesis(user, patient, e); if (pr != null && user.IsPlayer) Notice(pr); return true; }
            if (e == null || e.Def.kind != "medical" || (user.Position - patient.Position).magnitude > 1.8f) return false;
            float heal = 25f + (user.Job != null ? user.Job.Skill("medicine") * 0.3f : 0f);
            if (patient.BleedTotal > 0f && (e.Def.type.Contains("gauze") || e.Def.type.Contains("bruise_pack") || e.Def.type.Contains("suture"))) StopBleeding(user, patient, e);
            else patient.Heal(heal);
            e.Amount--;
            if (e.Amount <= 0) Destroy(e);
            user.ChangeOpinion(patient, 1f);
            patient.ChangeOpinion(user, 8f);
            return true;
        }
    }
}
