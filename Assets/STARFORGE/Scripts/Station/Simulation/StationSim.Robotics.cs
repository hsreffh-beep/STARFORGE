using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Cyborgs built by hand (BM robot_parts.dm, robot_bodyparts.dm, MMI.dm): the endoskeleton takes the six robot limbs in
    /// any order (its sprite gains each limb's overlay), the chest needs a cable and a cell first, the head two flashes,
    /// the MMI a brain; the MMI goes in last, with the frame on the floor, and a cyborg stands up. A wrench takes an
    /// endoskeleton apart again, a crowbar pulls the flashes out of a head.
    /// </summary>
    public partial class StationSim
    {
        public const string RobotSuit = "/obj/item/robot_suit";
        /// <summary>A cyborg the player just built: the UI asks which model it takes.</summary>
        public CrewMember PendingBorgChoice;
        static readonly string[] RobotLimbs =
        {
            "/obj/item/bodypart/l_arm/robot", "/obj/item/bodypart/r_arm/robot", "/obj/item/bodypart/chest/robot",
            "/obj/item/bodypart/l_leg/robot", "/obj/item/bodypart/r_leg/robot", "/obj/item/bodypart/head/robot",
        };
        public const string Flash = "/obj/item/assembly/flash/handheld";

        public static bool IsRobotSuit(ItemDef d) { return d != null && (d.type == RobotSuit || d.type.StartsWith(RobotSuit + "/frame_")); }

        static int LimbIndex(ItemDef d)
        {
            for (int i = 0; i < RobotLimbs.Length; i++) if (Kitchen.IsA(d.type, RobotLimbs[i])) return i;
            return -1;
        }

        public static int FrameMask(ItemEntity suit)
        {
            int mask = 0;
            foreach (ItemEntity p in suit.Contents) { int i = LimbIndex(p.Def); if (i >= 0) mask |= 1 << i; }
            return mask;
        }

        static bool Has(ItemEntity e, string type) { return e.Contents.Exists(x => Kitchen.IsA(x.Def.type, type)); }
        static int CountIn(ItemEntity e, string type) { return e.Contents.FindAll(x => Kitchen.IsA(x.Def.type, type)).Count; }
        public static bool ChestReady(ItemEntity chest) { return Has(chest, "/obj/item/stack/cable_coil") && Has(chest, "/obj/item/stock_parts/cell"); }
        public static bool HeadReady(ItemEntity head) { return CountIn(head, Flash) >= 2; }
        public static bool MmiReady(ItemEntity mmi) { return mmi.Def.type.StartsWith("/obj/item/mmi/posibrain") || Has(mmi, "/obj/item/organ/brain"); }

        /// <summary>Moves an item into another one (transferItemToLoc): out of the hands and off the floor.</summary>
        void PutInto(ItemEntity what, ItemEntity into)
        {
            if (what.Holder != null) Unhold(what.Holder, what);
            RemoveFromCell(what);
            Items.Remove(what);
            what.InItem = into;
            into.Contents.Add(what);
        }

        void DropOut(ItemEntity what, ItemEntity from, Vector2 at, CrewMember c)
        {
            from.Contents.Remove(what);
            what.InItem = null;
            what.Pos = at;
            Items.Add(what);
            AddToCell(what);
            if (c != null) PickUp(c, what);
        }

        void UpdateFrame(ItemEntity suit)
        {
            int mask = FrameMask(suit);
            SetDef(suit, mask == 0 ? RobotSuit : RobotSuit + "/frame_" + mask);
        }

        /// <summary>attackby on the endoskeleton, a robot chest or head, or an MMI. Null when nothing applies.</summary>
        public string RoboUse(CrewMember c, ItemEntity h, ItemEntity target)
        {
            Vector2 at = target.Holder != null ? target.Holder.Position : target.Pos;
            int li = LimbIndex(target.Def);
            if (li == 2)   // robot chest: a length of cable, a cell
            {
                if (Kitchen.IsA(h.Def.type, "/obj/item/stock_parts/cell"))
                {
                    if (Has(target, "/obj/item/stock_parts/cell")) return "Батарея уже вставлена.";
                    PutInto(h, target);
                    Sfx("button", at);
                    return "Батарея вставлена в грудной каркас.";
                }
                if (Kitchen.IsA(h.Def.type, "/obj/item/stack/cable_coil"))
                {
                    if (Has(target, "/obj/item/stack/cable_coil")) return "Проводка уже есть.";
                    ItemEntity piece = new ItemEntity { Id = nextItemId++, Def = h.Def, Amount = 1 };
                    UseStack(c, h, 1);
                    piece.InItem = target;
                    target.Contents.Add(piece);
                    Sfx("wirecut", at);
                    return "Проводка проложена.";
                }
                return null;
            }
            if (li == 5)   // robot head: two flashes as eyes; a crowbar takes them out
            {
                if (Kitchen.IsA(h.Def.type, Flash))
                {
                    if (HeadReady(target)) return "Оба глаза уже на месте.";
                    PutInto(h, target);
                    Sfx("button", at);
                    return "Вспышка вставлена в глазницу" + (HeadReady(target) ? "." : " (нужна ещё одна).");
                }
                if (IsTool(h, "crowbar"))
                {
                    List<ItemEntity> fl = target.Contents.FindAll(x => Kitchen.IsA(x.Def.type, Flash));
                    if (fl.Count == 0) return "Вынимать нечего.";
                    foreach (ItemEntity f in fl) DropOut(f, target, at, null);
                    Sfx("crowbar", at);
                    return "Вспышки вынуты.";
                }
                return null;
            }
            if (Kitchen.IsA(target.Def.type, "/obj/item/mmi") && Kitchen.IsA(h.Def.type, "/obj/item/organ/brain"))
            {
                if (MmiReady(target)) return "В ММИ уже есть мозг.";
                PutInto(h, target);
                Sfx("button", at);
                return "Мозг помещён в ММИ.";
            }
            if (!IsRobotSuit(target.Def)) return null;

            int hi = LimbIndex(h.Def);
            if (hi >= 0)
            {
                if ((FrameMask(target) & (1 << hi)) != 0) return "Эта часть уже стоит.";
                if (hi == 2 && !ChestReady(h)) return Has(h, "/obj/item/stack/cable_coil") ? "Сначала вставьте батарею в грудь." : "Сначала проложите в груди провод.";
                if (hi == 5 && !HeadReady(h)) return "Сначала вставьте в голову две вспышки.";
                PutInto(h, target);
                UpdateFrame(target);
                Sfx("rustle1", at);
                return "";
            }
            if (IsTool(h, "wrench"))
            {
                if (target.Contents.Count == 0) return "Эндоскелет и так пуст.";
                foreach (ItemEntity p in new List<ItemEntity>(target.Contents)) DropOut(p, target, at + new Vector2(Random01 - 0.5f, Random01 - 0.5f) * 0.6f, null);
                UpdateFrame(target);
                Sfx("ratchet", at);
                return "Эндоскелет разобран.";
            }
            if (Kitchen.IsA(h.Def.type, "/obj/item/mmi"))
            {
                if (FrameMask(target) != 63) return "ММИ ставится последним — сначала все шесть частей.";
                if (target.Holder != null || target.InItem != null) return "Поставьте каркас на пол — так точнее.";
                if (!MmiReady(h)) return "Пустой ММИ — сначала вставьте мозг.";
                ItemEntity chest = target.Contents.Find(x => LimbIndex(x.Def) == 2);
                ItemEntity cell = chest != null ? chest.Contents.Find(x => Kitchen.IsA(x.Def.type, "/obj/item/stock_parts/cell")) : null;
                if (cell == null) return "Эндоскелету нужна батарея.";
                Vector2 pos = target.Pos;
                Destroy(h);
                Destroy(target);
                // BM: the new cyborg picks its model; here the builder does (a bot builder: what the station lacks)
                if (Random01 >= 0.4f) { float keepStream = Random01; }   // the old random pick's draws: the rest of the shift plays out as before
                string module = c != null && c.IsPlayer ? "standard" : BorgModelNeeded();
                CrewMember borg = AddCyborg(pos, module);
                if (borg != null && c != null && c.IsPlayer) PendingBorgChoice = borg;
                if (borg != null) borg.Charge = Mathf.Clamp(cell.Charge / CellMax(cell.Def) * 100f, 5f, 100f);
                Sfx("liveagain", pos);
                if (c != null) c.Remember("собрал киборга");
                return "Киборг ожил.";
            }
            return null;
        }

        /// <summary>Everything needed for a cyborg, found within reach of the builder (hands, backpack, the floor around).</summary>
        public static readonly string[] BorgParts =
        {
            RobotSuit, "/obj/item/bodypart/l_arm/robot", "/obj/item/bodypart/r_arm/robot", "/obj/item/bodypart/chest/robot",
            "/obj/item/bodypart/l_leg/robot", "/obj/item/bodypart/r_leg/robot", "/obj/item/bodypart/head/robot",
            "/obj/item/stock_parts/cell", "/obj/item/stack/cable_coil", Flash, Flash, "/obj/item/mmi", "/obj/item/organ/brain",
        };

        /// <summary>A bot roboticist goes through the same steps a player does: wire and power the chest, give the head its
        /// eyes, the brain into the MMI, every limb onto the frame on the floor, the MMI last.</summary>
        public string BuildBorgByHand(CrewMember c, Dictionary<string, List<ItemEntity>> parts)
        {
            ItemEntity suit = parts[RobotSuit][0], chest = parts["/obj/item/bodypart/chest/robot"][0], head = parts["/obj/item/bodypart/head/robot"][0];
            ItemEntity mmi = parts["/obj/item/mmi"][0];
            if (suit.Holder != null) { Unhold(suit.Holder, suit); suit.Pos = c.Position; Items.Remove(suit); Items.Add(suit); AddToCell(suit); }
            string r;
            if (!ChestReady(chest))
            {
                r = RoboUse(c, parts["/obj/item/stack/cable_coil"][0], chest);
                r = RoboUse(c, parts["/obj/item/stock_parts/cell"][0], chest);
            }
            foreach (ItemEntity f in parts[Flash]) if (!HeadReady(head)) RoboUse(c, f, head);
            if (!MmiReady(mmi)) RoboUse(c, parts["/obj/item/organ/brain"][0], mmi);
            for (int i = 0; i < RobotLimbs.Length; i++)
            {
                r = RoboUse(c, parts[RobotLimbs[i]][0], suit);
                if (!string.IsNullOrEmpty(r)) return r;
            }
            return RoboUse(c, mmi, suit);
        }

        /// <summary>Parts for BuildBorgByHand near a spot: type → the items found (two flashes); missing types are absent.</summary>
        public Dictionary<string, List<ItemEntity>> FindBorgParts(CrewMember who, Vector2 center)
        {
            List<ItemEntity> pool = new List<ItemEntity>();
            if (who != null) { foreach (ItemEntity i in who.Hands) if (i != null) pool.Add(i); pool.AddRange(who.Backpack); }
            foreach (ItemEntity i in Items) if (i.Holder == null && i.Container == null && i.InItem == null && (i.Pos - center).magnitude < 2.6f) pool.Add(i);
            Dictionary<string, List<ItemEntity>> found = new Dictionary<string, List<ItemEntity>>();
            List<ItemEntity> used = new List<ItemEntity>();
            foreach (string part in BorgParts)
            {
                ItemEntity hit = pool.Find(i => !used.Contains(i) && (part == RobotSuit ? i.Def.type == RobotSuit : Kitchen.IsA(i.Def.type, part)));
                if (hit == null) continue;
                used.Add(hit);
                if (!found.ContainsKey(part)) found[part] = new List<ItemEntity>();
                found[part].Add(hit);
            }
            return found;
        }

        public static bool BorgPartsComplete(Dictionary<string, List<ItemEntity>> f)
        {
            foreach (string p in BorgParts) if (!f.ContainsKey(p)) return false;
            return f[Flash].Count >= 2;
        }
    }
}
