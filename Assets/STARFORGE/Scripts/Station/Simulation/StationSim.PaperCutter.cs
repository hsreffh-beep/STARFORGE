using System.Text.RegularExpressions;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Carbon paper and the paper cutter (BM code/modules/paperwork/carbonpaper.dm, paper_cutter.dm).
    ///
    /// Carbon paper (/obj/item/paper/carbon):
    ///   - Write on it like on any sheet.
    ///   - Z with it held and the other hand empty tears off the carbon copy (removecopy): a new sheet named
    ///     "Копия — …" with the same text, the ink colours gone (the pen's color → nocolor), into the free hand.
    ///   - Only once: copied, the original is a plain sheet.
    ///   - The copy is marked iscopy and cannot be torn again.
    ///   - Folding a plane is refused while the copy is still attached.
    ///   - ItemEntity.Mode: 1 copied, 2 a copy.
    ///
    /// Paper cutter (/obj/item/papercutter): it holds one sheet and its blade (cutterblade).
    ///   - Z with a sheet in the other hand puts the sheet in; with the blade in the other hand, puts the blade back.
    ///   - Z with a screwdriver in the other hand unsecures or secures the blade.
    ///   - Z alone:
    ///       - with the blade loose, takes the blade out (a hatchet-like cutterblade in the hand);
    ///       - with a sheet in it, cuts it neatly into two paper slips;
    ///       - with no blade, it cannot cut.
    ///   - ItemEntity.Mode bits: 1 the blade is out, 2 the blade is unsecured.
    /// </summary>
    public partial class StationSim
    {
        public static bool IsCarbonPaper(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/paper/carbon"); }
        public static bool IsPaperCutter(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/papercutter"); }
        public static bool IsCutterBlade(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/hatchet/cutterblade"); }

        /// <summary>The carbon copy not yet torn off (a fresh carbon sheet, not itself a copy).</summary>
        public static bool CarbonAttached(ItemEntity e) { return e != null && IsCarbonPaper(e.Def) && e.Mode == 0; }

        /// <summary>removecopy: the copy into the free hand.</summary>
        public string TearCarbonCopy(CrewMember c, ItemEntity carbon)
        {
            if (carbon == null || !IsCarbonPaper(carbon.Def)) return null;
            if (carbon.Mode != 0) return "К этому листу больше не прикреплено копий.";
            ItemEntity copy = SpawnItem(carbon.Def, c.Position, false);
            if (copy == null) return null;
            string text = PaperText(carbon);
            copy.Text = Regex.Replace(text ?? "", "</?color[^>]*>", "");   // the copy keeps the words, not the ink colours
            copy.Label = "Копия — " + ItemName(carbon);
            copy.Mode = 2;
            carbon.Mode = 1;
            Give(c, copy);
            Sfx("rustle", c.Position);
            return "Вы отрываете копию.";
        }

        static bool CutterHasBlade(ItemEntity k) { return (k.Mode & 1) == 0; }
        static bool CutterSecured(ItemEntity k) { return (k.Mode & 2) == 0; }

        public static ItemEntity CutterPaper(ItemEntity k)
        {
            foreach (ItemEntity e in k.Contents) if (IsPaper(e.Def)) return e;
            return null;
        }

        /// <summary>The paper cutter used with what is in the other hand (attackby), or alone (attack_hand).</summary>
        public string UsePaperCutter(CrewMember c, ItemEntity cutter, ItemEntity other)
        {
            if (cutter == null || !IsPaperCutter(cutter.Def)) return null;
            if (other != null && IsPaper(other.Def))
            {
                if (CutterPaper(cutter) != null) return "В резаке уже лежит лист.";
                Unhold(c, other);
                other.InItem = cutter;
                cutter.Contents.Add(other);
                Sfx("pageturn", c.Position);
                return "Вы кладёте " + ItemName(other) + " в резак.";
            }
            if (other != null && IsCutterBlade(other.Def))
            {
                if (CutterHasBlade(cutter)) return "Лезвие уже на месте.";
                Destroy(other);
                cutter.Mode &= ~1;
                return "Вы ставите лезвие резака на место.";
            }
            if (other != null && other.Def.tool == "screwdriver")
            {
                if (!CutterHasBlade(cutter)) return "Лезвия нет.";
                cutter.Mode ^= 2;
                Sfx("screwdriver", c.Position);
                return CutterSecured(cutter) ? "Лезвие закреплено." : "Лезвие откручено.";
            }
            if (other != null) return null;
            if (!CutterHasBlade(cutter)) return "Лезвия нет — резать нечем.";
            if (!CutterSecured(cutter))
            {
                ItemDef bd = Content.Item("/obj/item/hatchet/cutterblade");
                ItemEntity blade = bd != null ? SpawnItem(bd, c.Position, false) : null;
                cutter.Mode |= 1;
                cutter.Mode &= ~2;
                if (blade != null) Give(c, blade);
                return "Вы снимаете лезвие резака.";
            }
            ItemEntity sheet = CutterPaper(cutter);
            if (sheet == null) return "В резаке нет бумаги.";
            Destroy(sheet);
            ItemDef slip = Content.Item("/obj/item/paper/paperslip");
            if (slip != null)
                for (int k = 0; k < 2; k++)
                {
                    ItemEntity s = SpawnItem(slip, c.Position + new Vector2(RandRange(-0.15f, 0.15f), RandRange(-0.15f, 0.15f)), false);
                    if (s != null && ItemsChanged != null) ItemsChanged(c.Cell);
                }
            Sfx("slash", c.Position);
            return "Вы аккуратно разрезаете лист.";
        }
    }
}
