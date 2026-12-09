using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Hypospray Mk.II (BM reagent_containers/hypospray.dm /obj/item/hypospray/mkii, WhiteMoon hyposprays): a hypospray that
    /// takes vials. It comes loaded with its start_vial (bicaridine, antitoxin, dexalin, kelotane, tricordrazine; the deluxe
    /// CMO one a large omnizine/leporazine vial, the combat one epinephrine/omnizine, the Neosynth ones synthflesh), and
    /// injects the vial's transfer amount (5 u small, 10 u large) per use. Used in hand with a vial in the other hand it
    /// loads it (only one at a time; tiny and small vials, the deluxe ones large too); used in hand loaded it gives the vial
    /// back. The loaded vial's reagents stand as the hypospray's own, so every injection (yourself, a patient, the medbots)
    /// goes through Medicate.
    /// </summary>
    public partial class StationSim
    {
        public const string HypoMk2 = "/obj/item/hypospray/mkii";

        public static bool IsHypoMk2(ItemDef d) { return d != null && d.type.StartsWith(HypoMk2); }
        static bool IsVial(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/reagent_containers/glass/bottle/vial"); }

        static string StartVial(string t)
        {
            if (t.EndsWith("/painkiller")) return "/obj/item/reagent_containers/glass/bottle/vial/large/synthflesh/mine_salve";
            if (t.EndsWith("/synthflesh")) return "/obj/item/reagent_containers/glass/bottle/vial/large/synthflesh/neo";
            if (t.EndsWith("/combat")) return "/obj/item/reagent_containers/glass/bottle/vial/large/combat";
            if (t.EndsWith("/CMO")) return "/obj/item/reagent_containers/glass/bottle/vial/large/CMO";
            if (t.EndsWith("/enlarge")) return null;   // spawnwithvial = FALSE
            string[][] m = { new[] { "/brute", "bicaridine" }, new[] { "/toxin", "antitoxin" }, new[] { "/oxygen", "dexalin" }, new[] { "/burn", "kelotane" }, new[] { "/tricord", "tricord" } };
            foreach (string[] k in m) if (t.EndsWith(k[0])) return "/obj/item/reagent_containers/glass/bottle/vial/small/" + k[1];
            return "/obj/item/reagent_containers/glass/bottle/vial/small";
        }

        readonly System.Collections.Generic.Dictionary<ItemEntity, ItemEntity> hypoVials = new System.Collections.Generic.Dictionary<ItemEntity, ItemEntity>();

        ItemEntity HypoVial(ItemEntity mk) { ItemEntity v; return hypoVials.TryGetValue(mk, out v) ? v : null; }

        void LoadHypoVial(ItemEntity mk, ItemEntity vial)
        {
            hypoVials[mk] = vial;
            vial.InItem = mk;
            mk.Chem = vial.Chem;
        }

        /// <summary>SpawnItem: a new Mk.II gets its start vial.</summary>
        void InitHypoMk2(ItemEntity mk)
        {
            string vt = StartVial(mk.Def.type);
            if (vt == null) return;
            ItemDef vd = Content.ItemLike(vt);
            if (vd == null) return;
            ItemEntity v = SpawnItem(vd, mk.Pos, false);
            RemoveFromCell(v);
            Items.Remove(v);
            LoadHypoVial(mk, v);
        }

        /// <summary>Medicate: what one jab of a Mk.II moves (the vial's amount_per_transfer_from_this).</summary>
        float HypoMk2Dose(ItemEntity mk) { ItemEntity v = HypoVial(mk); return v != null ? Mathf.Max(1f, v.Def.transfer) : 5f; }

        public string UseHypoMk2(CrewMember c, ItemEntity mk)
        {
            ItemEntity other = null;
            foreach (ItemEntity h in c.Hands) if (h != null && h != mk) other = h;
            ItemEntity v = HypoVial(mk);
            if (v == null)
            {
                if (other == null || !IsVial(other.Def)) return "Гипоспрей сначала должен быть заряжен: возьмите ампулу во вторую руку.";
                bool large = other.Def.type.Contains("/vial/large");
                if (large && !mk.Def.type.Contains("/CMO")) return "Большая ампула сюда не входит: нужен deluxe-гипоспрей.";
                Unhold(c, other);
                RemoveFromCell(other);
                Items.Remove(other);
                LoadHypoVial(mk, other);
                Sfx("click", c.Position);
                return "Вы вставляете " + other.Def.name + " в гипоспрей (" + Mathf.RoundToInt(other.Chem != null ? other.Chem.Total : 0f) + " u).";
            }
            if (other != null) return "Освободите вторую руку, чтобы вынуть ампулу.";
            hypoVials.Remove(mk);
            mk.Chem = null;
            v.InItem = null;
            v.Pos = c.Position;
            Items.Add(v);
            for (int i = 0; i < c.Hands.Length; i++) if (c.Hands[i] == null) { c.Hands[i] = v; v.Holder = c; break; }
            if (v.Holder == null) AddToCell(v);
            Sfx("click", c.Position);
            return "Вы вынимаете " + v.Def.name + " из гипоспрея.";
        }
    }
}
