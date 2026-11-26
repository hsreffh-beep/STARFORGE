using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// C.U.C.K.S. quick-deploy barricades (WhiteMoon modular_skyrat/modules/barricades, /obj/item/quickdeploy): a compact
    /// kit that, used in hand, unfolds in 3 s (ratchet) into a metal or plasteel barricade on the tile in front, facing the
    /// way you face. Metal holds 220, plasteel 400 (wood 120); a wrench on a standing one folds it back into its kit (5 s).
    /// Printed at the protolathe with advanced weaponry.
    /// </summary>
    public partial class StationSim
    {
        public const string QuickCadeMetal = "/obj/item/quickdeploy/barricade", QuickCadePlasteel = "/obj/item/quickdeploy/barricade/plasteel";
        public const string CadeMetal = "/obj/structure/barricade/deployable/metal", CadePlasteel = "/obj/structure/barricade/deployable/plasteel";
        public readonly List<int> DeployedCades = new List<int>();

        public static bool IsQuickCade(ItemDef d) { return d != null && d.type.StartsWith(QuickCadeMetal); }

        public string QuickCadeCheck(CrewMember c)
        {
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null) return "Здесь не развернуть: впереди занято.";
            if (Crew.Exists(o => o.Cell == at)) return "Мешает человек.";
            return null;
        }

        public string DeployQuickCade(CrewMember c, ItemEntity kit)
        {
            if (kit == null || kit.Holder != c) return "Не вышло.";
            string why = QuickCadeCheck(c);
            if (why != null) return why;
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            bool plasteel = kit.Def.type == QuickCadePlasteel;
            StationObject b = new StationObject { type = plasteel ? CadePlasteel : CadeMetal, kind = "object", x = at.x, y = at.y, s = -1, dense = true, dir = c.Facing, name = plasteel ? "пласталевая баррикада" : "металлическая баррикада" };
            int k = Map.AddObject(b);
            if (objIntegrity != null && objIntegrity.Length <= k) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            DeployedCades.Add(k);
            Unhold(c, kit);
            RemoveFromCell(kit);
            Items.Remove(kit);
            Atmos.ActivateAround(Map.Index(at.x, at.y));
            Sfx("ratchet", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(at);
            Notice(c.FirstName + " разворачивает " + b.name + ".", c);
            return null;
        }

        /// <summary>A wrench on a deployed barricade: folded back into its kit, in the hand if it is free.</summary>
        public string FoldQuickCade(CrewMember c, int k)
        {
            if (Map.Removed[k]) return null;
            StationObject o = Map.File.objects[k];
            Map.RemoveObject(k);
            DeployedCades.Remove(k);
            Atmos.ActivateAround(Map.Index(o.x, o.y));
            if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
            SpawnItem(o.type == CadePlasteel ? QuickCadePlasteel : QuickCadeMetal, new Vector2(o.x + 0.5f, o.y + 0.5f));
            Sfx("ratchet", c.Position);
            return "Вы складываете баррикаду обратно в комплект.";
        }

        public int QuickCadeAt(Int2 cell)
        {
            foreach (int k in DeployedCades) if (!Map.Removed[k] && Map.File.objects[k].x == cell.x && Map.File.objects[k].y == cell.y) return k;
            return -1;
        }
    }
}
