using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Paper planes (BM code/modules/paperwork/paperplane.dm, with the Skyrat and BlueMoon changes).
    ///   - Alt-click on a sheet of paper in hand folds it into a plane (make_plane); the sheet is kept inside, with its
    ///     text and stamps, and Z on the plane unfolds it back into the hand (attack_self).
    ///   - A plane flies far: throw_range 7, like the lightest things.
    ///   - A plane that hits a person strikes the eye with hit_probability 2 % (the syndicate fold 100 %), unless the
    ///     eyes are covered:
    ///       - blurriness for 12 s;
    ///       - 6–8 damage to the eyes;
    ///       - paralysis for 4 s (BlueMoon: paralyze instead of the knockdown).
    /// </summary>
    public partial class StationSim
    {
        public const string PaperPlaneType = "/obj/item/paperplane";

        public static bool IsPaperPlane(ItemDef d) { return d != null && d.type.StartsWith(PaperPlaneType); }

        /// <summary>The sheet inside a plane (null if there is none).</summary>
        public static ItemEntity PlanePaper(ItemEntity plane)
        {
            if (plane == null) return null;
            foreach (ItemEntity e in plane.Contents) if (IsPaper(e.Def)) return e;
            return null;
        }

        /// <summary>make_plane: a held sheet folded into a plane, which takes the sheet's hand.</summary>
        public string FoldPaperPlane(CrewMember c, ItemEntity paper)
        {
            if (paper == null || !IsPaper(paper.Def)) return null;
            if (paper.Holder != c) return "Сначала возьмите лист в руку.";
            ItemDef pd = Content.Item(PaperPlaneType);
            if (pd == null) return "Самолётик не сложить.";
            int hand = c.Hands[0] == paper ? 0 : c.Hands[1] == paper ? 1 : -1;
            ItemEntity plane = SpawnItem(pd, c.Position, false);
            if (plane == null) return "Самолётик не сложить.";
            RemoveFromCell(plane);
            Unhold(c, paper);
            paper.InItem = plane;
            plane.Contents.Add(paper);
            if (hand >= 0) { c.Hands[hand] = plane; plane.Holder = c; }
            else Give(c, plane);
            Sfx("rustle", c.Position);
            return "Вы складываете из листа бумажный самолётик.";
        }

        /// <summary>attack_self: the plane unfolded, the sheet back in the hand.</summary>
        public string UnfoldPaperPlane(CrewMember c, ItemEntity plane)
        {
            if (plane == null || !IsPaperPlane(plane.Def)) return null;
            ItemEntity paper = PlanePaper(plane);
            int hand = c.Hands[0] == plane ? 0 : c.Hands[1] == plane ? 1 : -1;
            Destroy(plane);
            if (paper == null) return "Самолётик рассыпается.";
            if (!Items.Contains(paper)) Items.Add(paper);
            paper.InItem = null;
            if (hand >= 0 && c.Hands[hand] == null) { c.Hands[hand] = paper; paper.Holder = c; }
            else Give(c, paper);
            Sfx("rustle", c.Position);
            return "Вы разворачиваете самолётик.";
        }

        /// <summary>throw_impact on a person: the eye, unless covered (hit_probability %, paralysis, blur, eye damage).</summary>
        void PaperPlaneHit(ItemEntity plane, CrewMember hit, CrewMember by)
        {
            float chance = plane.Def.type.Contains("/syndicate") ? 100f : 2f;
            if (Random01 * 100f >= chance) return;
            if (EyesCovered(hit)) return;
            hit.Blurry = Mathf.Max(hit.Blurry, 12f);
            hit.Organ[Eyes] = Mathf.Min(100f, hit.Organ[Eyes] + RandRange(6, 9));
            hit.Stun = Mathf.Max(hit.Stun, 4f);   // BlueMoon: Paralyze(4 SECONDS)
            Notice(plane.Def.name + " попадает " + hit.FirstName + " прямо в глаз!", hit);
        }

        /// <summary>is_eyes_covered: glasses, a mask or a helmet over the eyes (anything that guards from flashes, or a full helmet).</summary>
        public bool EyesCovered(CrewMember c)
        {
            if (EyesProtected(c)) return true;
            ItemEntity w;
            if (c.Worn.TryGetValue("eyes", out w) && w != null) return true;
            if (c.Worn.TryGetValue("head", out w) && w != null && w.Def.pressureProof) return true;
            return false;
        }
    }
}
