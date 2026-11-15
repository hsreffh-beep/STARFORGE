using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The mirror of BM (game/objects/structures/mirror.dm): standing at it, a person picks a hair style from the BM list
    /// and, unless female, a facial hair style (a woman is shaved); the body is drawn anew with it. Silicons see no
    /// change. A broken mirror does nothing.
    /// </summary>
    public partial class StationSim
    {
        public List<HairDef> HairStyles { get { return Catalog != null ? Catalog.Hair : new List<HairDef>(); } }
        public static List<AppearanceDef> FacialStyles { get { return AppearanceDB.Facial; } }

        string MirrorCheck(CrewMember c, Machine m)
        {
            if (c.IsSilicon || c.Profile == null) return "В зеркале ничего не меняется.";
            if (m.Broken) return "Зеркало разбито.";
            if ((m.Center - c.Position).magnitude > 1.9f) return "Подойдите к зеркалу.";
            return null;
        }

        public string MirrorHair(CrewMember c, Machine m, string id)
        {
            string err = MirrorCheck(c, m);
            if (err != null) return err;
            HairDef h = HairStyles.Find(x => x.id == id);
            if (h == null && id != "bald") return null;
            c.Profile.hair = id;
            return "Новая причёска: " + (h != null ? h.name : "налысо") + ".";
        }

        public string MirrorFacial(CrewMember c, Machine m, string id)
        {
            string err = MirrorCheck(c, m);
            if (err != null) return err;
            if (c.Profile.female) { c.Profile.facial = ""; return "Гладко выбрито."; }
            AppearanceDef f = FacialStyles.Find(x => x.id == id);
            c.Profile.facial = f != null ? f.id : "";
            return f != null ? "Растительность на лице: " + f.name + "." : "Вы гладко бреетесь.";
        }
    }
}
