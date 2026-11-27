using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum LewdPreference { No, Ask, Yes }

    /// <summary>Explicitly authored STARFORGE content. Legacy imported station data still passes through ContentFilter.</summary>
    public static class AdultCatalog
    {
        public const string Vendor = "/obj/machinery/vending/kinkmate";
        public const string Wand = "/obj/item/starforge_adult/wand";
        public const string Rope = "/obj/item/starforge_adult/silk_rope";
        public const string Barrier = "/obj/item/starforge_adult/barrier";

        public static IEnumerable<ItemDef> CreateItems()
        {
            yield return new ItemDef { type = Wand, name = "Интимный вибратор", desc = "Ручной вибратор. Z — использовать на себе.", s = -1, wclass = 2, kind = "adult_device" };
            yield return new ItemDef { type = Rope, name = "Мягкие путы", desc = "Для сцены со связыванием через меню ERP.", s = -1, wclass = 2, kind = "adult_device" };
            yield return new ItemDef { type = Barrier, name = "Презерватив", desc = "Одноразовая барьерная защита. Z — надеть или снять.", s = -1, wclass = 1, kind = "adult_device" };
        }

        static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();

        public static Sprite Icon(string type)
        {
            if (type != Wand && type != Rope && type != Barrier && type != Vendor) return null;
            if (icons.TryGetValue(type, out Sprite cached)) return cached;
            const int size = 32;
            Color32[] pixels = new Color32[size * size];
            Color32 dark = new Color32(36, 24, 49, 255), violet = new Color32(132, 60, 156, 255);
            Color32 rose = new Color32(241, 124, 170, 255), light = new Color32(252, 192, 215, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color32 c = default;
                    switch (type)
                    {
                        case Vendor:
                            if (x >= 4 && x <= 27 && y >= 1 && y <= 30)
                            {
                                c = x <= 5 || x >= 26 || y <= 2 || y >= 29 ? dark : violet;
                                if (x >= 7 && x <= 23 && y >= 22 && y <= 27) c = rose;
                                if (x >= 8 && x <= 19 && y >= 10 && y <= 20) c = dark;
                                if (x >= 9 && x <= 18 && (y == 13 || y == 17)) c = light;
                                if ((x == 22 || x == 23) && y >= 12 && y <= 19) c = rose;
                                if (x >= 9 && x <= 21 && y >= 4 && y <= 7) c = dark;
                            }
                            break;
                        case Wand:
                            if (y >= 5 && y <= 20 && x >= 13 && x <= 18) c = x == 13 || x == 18 ? dark : rose;
                            if ((x - 16) * (x - 16) + (y - 22) * (y - 22) <= 25) c = y >= 23 ? light : violet;
                            if (x == 15 && y >= 10 && y <= 12) c = dark;
                            break;
                        case Rope:
                            int dx = x - 16, dy = y - 16, r = dx * dx + dy * dy;
                            if (r >= 22 && r <= 88) c = r % 9 < 4 ? rose : violet;
                            if (y >= 7 && y <= 13 && (x == y + 7 || x == y + 8)) c = light;
                            break;
                        case Barrier:
                            if (x >= 8 && x <= 23 && y >= 8 && y <= 23)
                            {
                                int ring = (x - 16) * (x - 16) + (y - 16) * (y - 16);
                                c = x == 8 || x == 23 || y == 8 || y == 23 ? dark : ring >= 14 && ring <= 25 ? light : violet;
                            }
                            break;
                    }
                    pixels[x + y * size] = c;
                }
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            Sprite icon = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
            icons[type] = icon;
            return icon;
        }
    }
}
