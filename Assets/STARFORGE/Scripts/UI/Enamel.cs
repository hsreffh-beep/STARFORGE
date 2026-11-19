using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// STARFORGE's look: NanoTrasen field-issue instrumentation. The interface is the panel of a crew member's suit and
    /// of the station's machines, built like a spacecraft cockpit:
    ///   - Matte enamel plates with cut corners, a one-pixel bevel (lit along the top and left, shaded along the bottom
    ///     and right) and a dark outline, with rivets at the corners of the big ones.
    ///   - Displays, slots and fields are recessed: darker, the bevel turned the other way.
    ///   - Colour means something: amber for values and the main action, teal for normal and on, red for danger. The
    ///     ivory legends are set in Bahnschrift (DIN, the lettering of instrument plates).
    /// Every plate is generated here at startup, pixel-exact and point-filtered.
    /// </summary>
    public static class Enamel
    {
        // the palette
        public static Color Body = Hex(0x262B31), BodyLow = Hex(0x1E2227), Bevel = Hex(0x48505A), Shade = Hex(0x14171B), Outline = Hex(0x0B0D10);
        public static Color Recess = Hex(0x111519), RecessLow = Hex(0x0C0F12);
        public static Color Ivory = Hex(0xE4DDCB), Muted = Hex(0x8E8A80);
        public static Color Amber = Hex(0xF0A63C), AmberDeep = Hex(0xB9761F), Teal = Hex(0x5DBFA6), TealDeep = Hex(0x2F7564), Red = Hex(0xE05440), RedDeep = Hex(0x8E2A1F);

        public static Color Hex(int rgb, float a = 1f)
        {
            return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, a);
        }

        /// <summary>
        /// A plate S × S with all four corners cut by `cut` pixels: an outline, a one-pixel bevel, a soft top-to-bottom fill
        /// with a faint enamel grain, and optionally rivets in the corners. Recessed plates turn the bevel round.
        /// </summary>
        public static Texture2D Plate(int S, int cut, Color top, Color bottom, Color outline, Color light, Color dark, bool recessed, bool rivets, float alpha = 1f)
        {
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            Color32[] px = new Color32[S * S];
            System.Random grain = new System.Random(S * 31 + cut);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int row = S - 1 - y;                                   // 0 at the top
                    int dl = x, dr = S - 1 - x, dt = row, db = S - 1 - row;
                    // distance into the octagon: the cut corners are diagonals
                    int cTL = dl + dt, cTR = dr + dt, cBL = dl + db, cBR = dr + db;
                    int edge = Mathf.Min(Mathf.Min(dl, dr), Mathf.Min(dt, db));
                    int diag = Mathf.Min(Mathf.Min(cTL, cTR), Mathf.Min(cBL, cBR)) - cut;
                    int d = Mathf.Min(edge, diag);
                    if (d < 0) { px[x + y * S] = new Color32(0, 0, 0, 0); continue; }
                    Color c;
                    if (d == 0) c = outline;
                    else if (d == 1)
                    {
                        // the bevel: lit along the top and the left (and their corners), shaded along the bottom and right
                        bool lit = dt == 1 || dl == 1 || cTL - cut == 1 || (cTR - cut == 1 && dt <= db) || (cBL - cut == 1 && dl <= dr);
                        if (db == 1 || dr == 1 || cBR - cut == 1) lit = false;
                        c = lit != recessed ? light : dark;
                    }
                    else
                    {
                        float v = row / (float)(S - 1);
                        c = Color.Lerp(top, bottom, v);
                        float n = ((float)grain.NextDouble() - 0.5f) * 0.018f;   // enamel grain
                        c = new Color(c.r + n, c.g + n, c.b + n, c.a);
                    }
                    if (rivets && d > 1)
                    {
                        // a rivet in each corner: a lit head with its shadow below and to the right
                        int inset = cut + 3;
                        bool colH = dl == inset || dr == inset + 1, rowH = dt == inset || db == inset + 1;
                        bool colS = dl == inset + 1 || dr == inset, rowS = dt == inset + 1 || db == inset;
                        if (colH && rowH) c = Color.Lerp(light, Color.white, 0.2f);
                        else if ((colS && (rowH || rowS)) || (rowS && colH)) c = Color.Lerp(c, dark, 0.8f);
                    }
                    c.a *= alpha;
                    px[x + y * S] = c;
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>A raised enamel plate in the body colour.</summary>
        public static Texture2D Raised(int S, int cut, bool rivets, float alpha = 0.97f)
        {
            return Plate(S, cut, Body, BodyLow, Outline, Bevel, Shade, false, rivets, alpha);
        }

        /// <summary>A recessed display or socket.</summary>
        public static Texture2D Sunk(int S, int cut, float alpha = 1f)
        {
            return Plate(S, cut, Recess, RecessLow, Outline, Hex(0x2C3238), Hex(0x050608), true, false, alpha);
        }

        /// <summary>A raised plate in a colour (an amber key, a teal switch that is on, a red one).</summary>
        public static Texture2D Tinted(int S, int cut, Color face, float lift = 0.18f)
        {
            Color top = Color.Lerp(face, Color.white, lift * 0.5f), bottom = Color.Lerp(face, Color.black, lift);
            return Plate(S, cut, top, bottom, Outline, Color.Lerp(face, Color.white, 0.45f), Color.Lerp(face, Color.black, 0.55f), false, false, 1f);
        }

        /// <summary>A recessed socket lit round its edge (a selected slot, a hovered key).</summary>
        public static Texture2D SunkLit(int S, int cut, Color lamp)
        {
            return Plate(S, cut, Color.Lerp(Recess, lamp, 0.10f), Color.Lerp(RecessLow, lamp, 0.05f), Color.Lerp(Outline, lamp, 0.85f), Color.Lerp(Recess, lamp, 0.5f), Hex(0x050608), true, false, 1f);
        }
    }
}
