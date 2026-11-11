using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// STARFORGE's own blocky 5×7 title font (drawn for the game; none of BlueMoon's pixel fonts has Cyrillic): Latin and
    /// Cyrillic capitals, digits and the usual marks, each glyph a 5-wide bitmap with a one-pixel drop shadow, drawn
    /// point-sampled at a whole multiple so every pixel stays square. Lowercase prints as capitals.
    /// </summary>
    public static class PixelFont
    {
        const int GW = 5, GH = 7;
        static Texture2D atlas;
        static readonly Dictionary<char, int> index = new Dictionary<char, int>();
        static readonly Dictionary<char, int> widths = new Dictionary<char, int>();

        static readonly string[] Glyphs =
        {
            "A .###. #...# #...# ##### #...# #...# #...#", "B ####. #...# #...# ####. #...# #...# ####.",
            "C .###. #...# #.... #.... #.... #...# .###.", "D ####. #...# #...# #...# #...# #...# ####.",
            "E ##### #.... #.... ####. #.... #.... #####", "F ##### #.... #.... ####. #.... #.... #....",
            "G .###. #...# #.... #.### #...# #...# .####", "H #...# #...# #...# ##### #...# #...# #...#",
            "I .###. ..#.. ..#.. ..#.. ..#.. ..#.. .###.", "J ..### ...#. ...#. ...#. #..#. #..#. .##..",
            "K #...# #..#. #.#.. ##... #.#.. #..#. #...#", "L #.... #.... #.... #.... #.... #.... #####",
            "M #...# ##.## #.#.# #.#.# #...# #...# #...#", "N #...# ##..# #.#.# #..## #...# #...# #...#",
            "O .###. #...# #...# #...# #...# #...# .###.", "P ####. #...# #...# ####. #.... #.... #....",
            "Q .###. #...# #...# #...# #.#.# #..#. .##.#", "R ####. #...# #...# ####. #.#.. #..#. #...#",
            "S .#### #.... #.... .###. ....# ....# ####.", "T ##### ..#.. ..#.. ..#.. ..#.. ..#.. ..#..",
            "U #...# #...# #...# #...# #...# #...# .###.", "V #...# #...# #...# #...# #...# .#.#. ..#..",
            "W #...# #...# #...# #.#.# #.#.# #.#.# .#.#.", "X #...# #...# .#.#. ..#.. .#.#. #...# #...#",
            "Y #...# #...# .#.#. ..#.. ..#.. ..#.. ..#..", "Z ##### ....# ...#. ..#.. .#... #.... #####",
            "0 .###. #...# #..## #.#.# ##..# #...# .###.", "1 ..#.. .##.. ..#.. ..#.. ..#.. ..#.. .###.",
            "2 .###. #...# ....# ...#. ..#.. .#... #####", "3 ####. ....# ....# .###. ....# ....# ####.",
            "4 ...#. ..##. .#.#. #..#. ##### ...#. ...#.", "5 ##### #.... ####. ....# ....# #...# .###.",
            "6 .###. #.... #.... ####. #...# #...# .###.", "7 ##### ....# ...#. ..#.. .#... .#... .#...",
            "8 .###. #...# #...# .###. #...# #...# .###.", "9 .###. #...# #...# .#### ....# ....# .###.",
            "Б ##### #.... #.... ####. #...# #...# ####.", "Г ##### #.... #.... #.... #.... #.... #....",
            "Д ..##. .#.#. .#.#. .#.#. .#.#. ##### #...#", "Ж #.#.# #.#.# .###. ..#.. .###. #.#.# #.#.#",
            "З .###. #...# ....# ..##. ....# #...# .###.", "И #...# #...# #..## #.#.# ##..# #...# #...#",
            "Й .#.#. ..#.. #...# #..## #.#.# ##..# #...#", "Л ..### .#..# .#..# .#..# .#..# .#..# #...#",
            "П ##### #...# #...# #...# #...# #...# #...#", "У #...# #...# #...# .#### ....# ....# .###.",
            "Ф ..#.. .###. #.#.# #.#.# #.#.# .###. ..#..", "Ц #..#. #..#. #..#. #..#. #..#. ##### ....#",
            "Ч #...# #...# #...# .#### ....# ....# ....#", "Ш #.#.# #.#.# #.#.# #.#.# #.#.# #.#.# #####",
            "Щ #.#.# #.#.# #.#.# #.#.# #.#.# ##### ....#", "Ъ ##... .#... .#... .###. .#..# .#..# .###.",
            "Ы #...# #...# #...# ##..# #.#.# #.#.# ##..#", "Ь #.... #.... #.... ####. #...# #...# ####.",
            "Э .###. #...# ....# .#### ....# #...# .###.", "Ю #..#. #.#.# #.#.# ###.# #.#.# #.#.# #..#.",
            "Я .#### #...# #...# .#### ..#.# .#..# #...#", "Ё .#.#. ##### #.... ####. #.... #.... #####",
            ". ..... ..... ..... ..... ..... ..#.. ..#..", ", ..... ..... ..... ..... ..#.. ..#.. .#...",
            ": ..... ..#.. ..#.. ..... ..#.. ..#.. .....", "- ..... ..... ..... .###. ..... ..... .....",
            "! ..#.. ..#.. ..#.. ..#.. ..#.. ..... ..#..", "? .###. #...# ....# ...#. ..#.. ..... ..#..",
            "/ ....# ...#. ...#. ..#.. .#... .#... #....", "« ..... ..#.# .#.#. #.#.. .#.#. ..#.# .....",
            "» ..... #.#.. .#.#. ..#.# .#.#. #.#.. .....", "· ..... ..... ..... ..#.. ..... ..... .....", "— ..... ..... ..... ##### ..... ..... .....", "– ..... ..... ..... .#### ..... ..... .....",
            "( ...#. ..#.. .#... .#... .#... ..#.. ...#.", ") .#... ..#.. ...#. ...#. ...#. ..#.. .#...",
            "' ..#.. ..#.. ..... ..... ..... ..... .....", "\" .#.#. .#.#. ..... ..... ..... ..... .....",
            "# .#.#. ##### .#.#. .#.#. ##### .#.#. .....", "% ##..# ##.#. ...#. ..#.. .#... .#.## #..##",
            "+ ..... ..#.. ..#.. ##### ..#.. ..#.. .....", "° .##.. #..#. .##.. ..... ..... ..... .....",
        };

        // Cyrillic letters drawn the same as Latin ones
        static readonly string Same = "АAВBЕEКKМMНHОOРPСCТTХX";

        static void Build()
        {
            if (atlas != null) return;
            int n = Glyphs.Length;
            int cell = GW + 1;   // one extra column and row for the shadow
            atlas = new Texture2D(n * cell, GH + 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Color32[] px = new Color32[atlas.width * atlas.height];
            for (int g = 0; g < n; g++)
            {
                string[] parts = Glyphs[g].Split(' ');
                char ch = parts[0][0];
                index[ch] = g;
                int used = 0;
                for (int row = 0; row < GH; row++)
                {
                    string bits = parts[1 + row];
                    for (int col = 0; col < GW; col++)
                    {
                        if (bits[col] != '#') continue;
                        used = Mathf.Max(used, col + 1);
                        int x = g * cell + col, y = GH - row;          // texture rows run bottom up; row 0 of the glyph is the top
                        px[x + y * atlas.width] = new Color32(255, 255, 255, 255);
                        int sx = x + 1, sy = y - 1;                    // the shadow, one pixel down and right
                        if (px[sx + sy * atlas.width].a == 0) px[sx + sy * atlas.width] = new Color32(0, 0, 0, 200);
                    }
                }
                widths[ch] = ch == '.' || ch == ',' || ch == ':' || ch == '!' || ch == '\'' || ch == '·' ? 3 : GW;
            }
            atlas.SetPixels32(px);
            atlas.Apply();
            for (int i = 0; i + 1 < Same.Length; i += 2) { index[Same[i]] = index[Same[i + 1]]; widths[Same[i]] = GW; }
        }

        static char Norm(char c) { return char.ToUpperInvariant(c); }

        /// <summary>Width in screen units of a line at a pixel scale.</summary>
        public static float Measure(string s, float scale)
        {
            Build();
            float w = 0f;
            foreach (char c0 in s)
            {
                char c = Norm(c0);
                int gw;
                w += (c == ' ' ? 3 : widths.TryGetValue(c, out gw) ? gw : GW) + 1;
            }
            return w * scale;
        }

        /// <summary>Draws a line; <paramref name="visible"/> characters only (typewriter), tinted.</summary>
        public static void Draw(Vector2 at, string s, float scale, Color color, int visible = int.MaxValue)
        {
            if (Event.current.type != EventType.Repaint) return;
            Build();
            scale = Mathf.Max(1f, Mathf.Round(scale));
            int cell = GW + 1;
            float x = Mathf.Round(at.x), y = Mathf.Round(at.y);
            Color keep = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * keep.a);
            int shown = 0;
            foreach (char c0 in s)
            {
                if (shown++ >= visible) break;
                char c = Norm(c0);
                if (c == ' ') { x += 4 * scale; continue; }
                int g;
                if (!index.TryGetValue(c, out g)) { x += (GW + 1) * scale; continue; }
                Rect uv = new Rect(g * cell / (float)atlas.width, 0f, cell / (float)atlas.width, 1f);
                GUI.DrawTextureWithTexCoords(new Rect(x, y, cell * scale, (GH + 1) * scale), atlas, uv, true);
                int gw;
                x += ((widths.TryGetValue(c, out gw) ? gw : GW) + 1) * scale;
            }
            GUI.color = keep;
        }
    }
}
