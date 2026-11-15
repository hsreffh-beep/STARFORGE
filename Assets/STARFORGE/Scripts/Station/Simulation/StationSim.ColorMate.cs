using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The Color Mate of BM (game/machinery/colormate.dm): it takes one piece of apparel (clothing, a backpack, a belt,
    /// a wallet) while powered, and paints it the chosen colour (the tint mode: add_atom_colour at FIXED priority) — a
    /// colour darker than 50/255 in HSV value is refused ("too dark"). It can also clear the paint and hand the item back
    /// (Alt-click / "drop"). The paint is the item's own colour from then on: on the floor and worn.
    /// Not ported: the HSV and colour-matrix modes, and the saved presets.
    /// </summary>
    public partial class StationSim
    {
        public const int ColorMateMinLightness = 50;
        readonly System.Collections.Generic.Dictionary<Machine, Color> colorMateColor = new System.Collections.Generic.Dictionary<Machine, Color>();

        public static bool ColorMateAccepts(ItemDef d)
        {
            string t = d.type;
            return t.StartsWith("/obj/item/clothing") || t.StartsWith("/obj/item/storage/backpack") || t.StartsWith("/obj/item/storage/belt") || t.StartsWith("/obj/item/storage/wallet");
        }

        public ItemEntity ColorMateItem(Machine m) { return m.Contents.Count > 0 ? m.Contents[0] : null; }
        public Color ColorMateColor(Machine m) { Color c; return colorMateColor.TryGetValue(m, out c) ? c : Color.white; }
        public void SetColorMateColor(Machine m, Color c) { colorMateColor[m] = new Color(c.r, c.g, c.b, 1f); }

        public string InsertIntoColorMate(CrewMember c, Machine m, ItemEntity h)
        {
            if (ColorMateItem(m) != null) return "Машина уже загружена.";
            if (!ColorMateAccepts(h.Def) || !Powered(m)) return null;
            StoreIn(m, h);
            if (ContainerChanged != null) ContainerChanged(m);
            Notice(c.FirstName + " кладёт " + ItemName(h) + " в " + m.Name + ".", c);
            return "Вы кладёте " + ItemName(h) + " в " + m.Name + ".";
        }

        /// <summary>check_valid_color for a plain colour: its HSV value at least 50 of 255.</summary>
        public static bool ColorMateValid(Color c) { return Mathf.Max(c.r, Mathf.Max(c.g, c.b)) * 255f >= ColorMateMinLightness; }

        public string ColorMatePaint(CrewMember c, Machine m)
        {
            ItemEntity e = ColorMateItem(m);
            if (e == null) return "Внутри ничего нет.";
            if (!Powered(m)) return m.Name + " без питания.";
            Color col = ColorMateColor(m);
            if (!ColorMateValid(col)) return "#" + ColorUtility.ToHtmlStringRGB(col) + " слишком тёмный (минимальная яркость: " + ColorMateMinLightness + ").";
            e.Tint = col;
            e.Tinted = true;
            Sfx("spray3", m.Center);
            return ItemName(e) + " перекрашен в #" + ColorUtility.ToHtmlStringRGB(col) + ".";
        }

        public string ColorMateClear(Machine m)
        {
            ItemEntity e = ColorMateItem(m);
            if (e == null) return "Внутри ничего нет.";
            e.Tinted = false;
            e.Tint = Color.white;
            return "Цвет " + ItemName(e) + " сброшен.";
        }

        public string ColorMateTake(CrewMember c, Machine m)
        {
            ItemEntity e = ColorMateItem(m);
            if (e == null) return null;
            if ((m.Center - c.Position).magnitude > 1.9f) return "Слишком далеко.";
            m.Contents.Remove(e);
            e.Container = null;
            e.Pos = c.Position;
            Give(c, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы достаёте " + ItemName(e) + " из " + m.Name + ".";
        }
    }
}
