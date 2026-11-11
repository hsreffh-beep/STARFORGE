using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// How a container looks with something in it (Tools/import_containers.py, BlueMoon icons): a drinking glass takes
    /// the picture of its master reagent's glass_icon_state (or the mix-coloured "glassoverlay"), beakers, bottles,
    /// syringes and packs get their reagentfillings.dmi filling for the fill level, tinted with the mix colour
    /// (BM mix_color_from_reagents: colours averaged by volume).
    /// </summary>
    public static class ContainerArt
    {
        [Serializable] class Cell { public string name = ""; public int i = 0; }
        [Serializable] class Glass { public string id = "", state = "", name = ""; }
        [Serializable] class Fill { public string type = "", @base = "", family = ""; }
        [Serializable] class FileData { public int columns = 24; public Cell[] cells = new Cell[0]; public Glass[] glasses = new Glass[0]; public Fill[] fills = new Fill[0]; }

        static FileData data;
        static Texture2D atlas;
        static readonly Dictionary<string, int> cells = new Dictionary<string, int>();
        static readonly Dictionary<string, Glass> glassById = new Dictionary<string, Glass>();
        static readonly Dictionary<string, Fill> fillByType = new Dictionary<string, Fill>();
        static readonly Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>();
        public const string DrinkingGlass = "/obj/item/reagent_containers/food/drinks/drinkingglass";

        static bool Load()
        {
            if (data != null) return atlas != null;
            data = new FileData();
            TextAsset t = Resources.Load<TextAsset>("Data/containers");
            if (t != null) data = JsonUtility.FromJson<FileData>(t.text) ?? new FileData();
            atlas = Resources.Load<Texture2D>("Sprites/containers_atlas");
            if (atlas != null) { atlas.filterMode = FilterMode.Point; atlas.wrapMode = TextureWrapMode.Clamp; }
            foreach (Cell c in data.cells) cells[c.name] = c.i;
            foreach (Glass g in data.glasses) glassById[g.id] = g;
            foreach (Fill f in data.fills) fillByType[f.type] = f;
            return atlas != null;
        }

        static Sprite CellSprite(string name)
        {
            int i;
            if (!Load() || !cells.TryGetValue(name, out i)) return null;
            Sprite s;
            if (sprites.TryGetValue(i, out s)) return s;
            int cols = Mathf.Max(1, data.columns);
            int x = (i % cols) * 32, row = i / cols;
            int y = atlas.height - (row + 1) * 32;
            s = Sprite.Create(atlas, new Rect(x, y, 32, 32), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            s.name = name;
            sprites[i] = s;
            return s;
        }

        /// <summary>BM mix_color_from_reagents: each reagent's colour weighted by its volume.</summary>
        public static Color MixColor(ReagentHolder h)
        {
            if (h == null || h.Total <= 0f) return Color.clear;
            float r = 0f, g = 0f, b = 0f, a = 0f, total = 0f;
            foreach (ReagentAmount ra in h.List)
            {
                ReagentDef d = Chem.Get(ra.id);
                Color c;
                if (d == null || !ColorUtility.TryParseHtmlString(d.color, out c)) c = new Color(0.55f, 0.55f, 0.6f, 1f);
                r += c.r * ra.amount; g += c.g * ra.amount; b += c.b * ra.amount; a += c.a * ra.amount; total += ra.amount;
            }
            return total > 0f ? new Color(r / total, g / total, b / total, Mathf.Clamp(a / total, 0.55f, 1f)) : Color.clear;
        }

        public static string Master(ReagentHolder h)
        {
            string best = null;
            float most = 0f;
            if (h != null) foreach (ReagentAmount ra in h.List) if (ra.amount > most) { most = ra.amount; best = ra.id; }
            return best;
        }

        /// <summary>The glass's drink name when it holds one (BM glass_name), else null.</summary>
        public static string GlassName(ItemEntity e)
        {
            if (e == null || e.Def.type != DrinkingGlass || e.Chem == null || e.Chem.Total <= 0f || !Load()) return null;
            Glass g;
            return glassById.TryGetValue(Master(e.Chem) ?? "", out g) && !string.IsNullOrEmpty(g.name) ? g.name : null;
        }

        static string FillState(Fill f, float percent)
        {
            string b = f.@base;
            if (f.family == "bottle")
                return percent < 10f ? b + "-10" : percent < 30f ? b + "25" : percent < 50f ? b + "50" : percent < 70f ? b + "75" : b + "100";
            return percent < 10f ? b + "-10" : percent < 25f ? b + "10" : percent < 50f ? b + "25" : percent < 75f ? b + "50" : percent < 80f ? b + "75" : percent < 91f ? b + "80" : b + "100";
        }

        /// <summary>
        /// What to draw over the container's own picture: <paramref name="whole"/> replaces it (a glass of a named
        /// drink), <paramref name="overlay"/> goes on top tinted <paramref name="tint"/> (a filling, a coloured drink).
        /// </summary>
        public static bool Look(ItemEntity e, out Sprite whole, out Sprite overlay, out Color tint)
        {
            whole = null; overlay = null; tint = Color.white;
            if (e == null || e.Chem == null || e.Chem.Total <= 0.01f || !Load()) return false;
            if (e.Def.type == DrinkingGlass)
            {
                Glass g;
                if (glassById.TryGetValue(Master(e.Chem) ?? "", out g)) { whole = CellSprite("drink:" + g.state); if (whole != null) return true; }
                overlay = CellSprite("drink:glassoverlay");
                tint = MixColor(e.Chem);
                return overlay != null;
            }
            Fill f;
            if (!fillByType.TryGetValue(e.Def.type, out f)) return false;
            float percent = Mathf.Round(e.Chem.Total / Mathf.Max(1f, e.Def.volume) * 100f);
            overlay = CellSprite("fill:" + FillState(f, percent));
            if (overlay == null) overlay = CellSprite("fill:" + f.@base + "10");
            tint = MixColor(e.Chem);
            return overlay != null;
        }
    }
}
