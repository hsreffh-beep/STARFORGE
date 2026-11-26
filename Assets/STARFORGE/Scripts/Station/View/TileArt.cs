using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Pixel art made while the game runs, onto the atlas's runtime sheets (StationAtlas.AddRuntime), so natural ground
    /// stops looking like a chessboard of squares:
    ///   - what a ground is (Category: water and lava, basalt, dirt, sand, grass, ice, snow), read from its own colours;
    ///   - blends: where a higher ground meets a lower one (grass over dirt, sand over water, snow over rock) the higher
    ///     one runs over the edge of the lower tile in a ragged pixel line, with a dark lip on it and a thin shadow
    ///     (or white surf, over water) beside it; outer corners are rounded, so coasts and meadows have no stair steps;
    ///   - details: pebbles, tufts, cracks, shells and snow lumps scattered over the ground (each biome its own);
    ///   - all of it deterministic (a hash of the tile), so the world looks the same every time it is drawn.
    /// Everything is cut on the 32-pixel grid of the BM art and drawn with its palette: nothing is smoothed or blurred.
    /// </summary>
    public class TileArt
    {
        public const int Liquid = 0, Basalt = 1, Dirt = 2, Rock = 3, Sand = 4, Grass = 5, Ice = 6, Snow = 7;
        const int N = 32;

        readonly StationAtlas atlas;
        readonly Dictionary<int, int> category = new Dictionary<int, int>();
        readonly Dictionary<int, Color> average = new Dictionary<int, Color>();

        public static TileArt For(StationAtlas a)
        {
            TileArt t = a.Art as TileArt;
            if (t == null) { t = new TileArt(a); a.Art = t; }
            return t;
        }

        TileArt(StationAtlas a) { atlas = a; }

        public static uint Hash(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }

        public static float Hash01(int x, int y, int salt) { return (Hash(x, y, salt) & 0xFFFFFF) / 16777216f; }

        // ------------------------------------------------------------ what a ground is

        public Color Average(int sprite)
        {
            Color c;
            if (average.TryGetValue(sprite, out c)) return c;
            Color32[] px = atlas.TilePixels(sprite);
            float r = 0f, g = 0f, b = 0f, n = 0f;
            if (px != null)
                foreach (Color32 p in px)
                {
                    if (p.a < 128) continue;
                    r += p.r; g += p.g; b += p.b; n += 1f;
                }
            c = n > 0f ? new Color(r / n / 255f, g / n / 255f, b / n / 255f, 1f) : Color.gray;
            average[sprite] = c;
            return c;
        }

        /// <summary>The kind of ground a sprite shows, from its colours: which one runs over which at an edge.</summary>
        public int Category(int sprite)
        {
            int k;
            if (category.TryGetValue(sprite, out k)) return k;
            Color c = Average(sprite);
            float h, s, v;
            Color.RGBToHSV(c, out h, out s, out v);
            if (v < 0.27f) k = Basalt;
            else if (s < 0.16f && v > 0.74f) k = Snow;
            else if (h > 0.45f && h < 0.72f && v > 0.5f) k = Ice;
            else if (h > 0.17f && h < 0.45f && s > 0.22f) k = Grass;
            else if (h > 0.07f && h <= 0.17f && s > 0.22f && v > 0.7f) k = Sand;
            else if ((h <= 0.17f || h > 0.9f) && s > 0.25f) k = Dirt;
            else k = Rock;
            category[sprite] = k;
            return k;
        }

        readonly Dictionary<int, bool> seamless = new Dictionary<int, bool>();

        /// <summary>A ground that already tiles on its own (its opposite edges meet): mirrored copies of it would make
        /// a herringbone of its strokes, so it is laid as it is; one that does not tile gets mirrored tiles.</summary>
        public bool Seamless(int sprite)
        {
            bool b;
            if (seamless.TryGetValue(sprite, out b)) return b;
            Color32[] px = atlas.TilePixels(sprite);
            float d = 0f;
            if (px != null && px.Length == N * N)
            {
                for (int i = 0; i < N; i++)
                {
                    d += Diff(px[i * N], px[i * N + N - 1]) + Diff(px[i], px[i + (N - 1) * N]);
                }
                d /= 2f * N;
            }
            b = px != null && d < 0.12f;
            seamless[sprite] = b;
            return b;
        }

        static float Diff(Color32 a, Color32 b) { return (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b)) / 765f; }

        /// <summary>Two grounds are worth an edge between them: of different kinds, or of one kind but plainly unlike.</summary>
        public bool Differ(int a, int b)
        {
            if (a == b) return false;
            if (Category(a) != Category(b)) return true;
            Color x = Average(a), y = Average(b);
            return Mathf.Abs(x.r - y.r) + Mathf.Abs(x.g - y.g) + Mathf.Abs(x.b - y.b) > 0.3f;
        }

        // ------------------------------------------------------------ blends

        // mask bits (the planetoid's own order): N 1, S 2, E 4, W 8, NE 16, SE 32, SW 64, NW 128
        public static int Reduce(int m)
        {
            if ((m & 1) != 0 || (m & 4) != 0) m &= ~16;
            if ((m & 2) != 0 || (m & 4) != 0) m &= ~32;
            if ((m & 2) != 0 || (m & 8) != 0) m &= ~64;
            if ((m & 1) != 0 || (m & 8) != 0) m &= ~128;
            return m;
        }

        /// <summary>A ragged edge line: how deep (in pixels) the upper ground runs in at position i along the edge;
        /// the same depth at both ends of every edge, so neighbouring tiles' edges meet.</summary>
        static float Depth(int i, uint seed, float baseDepth)
        {
            float t = (i + 0.5f) / N;
            float env = Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.8f);
            float p1 = (seed & 0xFF) / 255f * 6.283f, p2 = ((seed >> 8) & 0xFF) / 255f * 6.283f, p3 = ((seed >> 16) & 0xFF) / 255f * 6.283f;
            float j = Mathf.Sin(t * 6.283f * 2f + p1) * 1.6f + Mathf.Sin(t * 6.283f * 5f + p2) * 1.0f + Mathf.Sin(t * 6.283f * 9f + p3) * 0.5f;
            return baseDepth + j * env;
        }

        /// <summary>The upper ground's sprite cut to the edges in mask over a lower tile (cached by ground, mask, variant
        /// and whether the tile under it is water: surf instead of a shadow).</summary>
        public int Blend(int ground, int mask, int variant, bool overWater)
        {
            mask = Reduce(mask) & 0xFF;
            if (mask == 0) return -1;
            long key = (1L << 56) | ((long)ground << 16) | ((long)mask << 8) | ((long)(variant & 7) << 1) | (overWater ? 1L : 0L);
            int id;
            if (atlas.RuntimeKeys.TryGetValue(key, out id)) return id;
            Color32[] src = atlas.TilePixels(ground);
            if (src == null || src.Length != N * N) { atlas.RuntimeKeys[key] = -1; return -1; }
            bool[] cover = new bool[N * N];
            float baseDepth = overWater ? 6.5f : 7f;
            uint sd = Hash(ground, mask, variant + 17);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    bool c = false;
                    if ((mask & 1) != 0 && N - 1 - y < Depth(x, sd * 3u + 1u, baseDepth)) c = true;
                    if ((mask & 2) != 0 && y < Depth(x, sd * 5u + 2u, baseDepth)) c = true;
                    if ((mask & 4) != 0 && N - 1 - x < Depth(y, sd * 7u + 3u, baseDepth)) c = true;
                    if ((mask & 8) != 0 && x < Depth(y, sd * 11u + 4u, baseDepth)) c = true;
                    float r = baseDepth + 0.4f;
                    if ((mask & 16) != 0 && Corner(x, y, N, N, r)) c = true;
                    if ((mask & 32) != 0 && Corner(x, y, N, 0, r)) c = true;
                    if ((mask & 64) != 0 && Corner(x, y, 0, 0, r)) c = true;
                    if ((mask & 128) != 0 && Corner(x, y, 0, N, r)) c = true;
                    cover[x + y * N] = c;
                }
            Color32[] px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int i = x + y * N;
                    if (cover[i])
                    {
                        Color32 p = src[i];
                        p.a = 255;
                        // the lip: the upper ground's own border pixels a shade darker (a raised edge, read at a glance)
                        if (Open(cover, x + 1, y) || Open(cover, x - 1, y) || Open(cover, x, y + 1) || Open(cover, x, y - 1))
                            p = Shade(p, overWater ? 0.9f : 0.78f);
                        else if (Open(cover, x, y - 2) || Open(cover, x + 2, y))
                            p = Shade(p, 0.92f);
                        px[i] = p;
                        continue;
                    }
                    // beside it: a soft shadow on dry ground, a line of surf on water
                    bool next = Covered(cover, x + 1, y) || Covered(cover, x - 1, y) || Covered(cover, x, y + 1) || Covered(cover, x, y - 1);
                    bool near = !next && (Covered(cover, x + 2, y) || Covered(cover, x - 2, y) || Covered(cover, x, y + 2) || Covered(cover, x, y - 2));
                    if (overWater)
                    {
                        if (next) px[i] = new Color32(232, 244, 250, 200);
                        else if (near && Hash01(x, y, (int)sd) < 0.55f) px[i] = new Color32(205, 230, 242, 110);
                    }
                    else if (next) px[i] = new Color32(10, 8, 12, 70);
                    else if (near) px[i] = new Color32(10, 8, 12, 28);
                }
            id = atlas.AddRuntime(px);
            atlas.RuntimeKeys[key] = id;
            return id;
        }

        static bool Corner(int x, int y, int cx, int cy, float r)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
            return dx * dx + dy * dy < r * r;
        }

        static bool Open(bool[] c, int x, int y) { return x >= 0 && y >= 0 && x < N && y < N && !c[x + y * N]; }
        static bool Covered(bool[] c, int x, int y) { return x >= 0 && y >= 0 && x < N && y < N && c[x + y * N]; }

        static Color32 Shade(Color32 p, float k) { return new Color32((byte)(p.r * k), (byte)(p.g * k), (byte)(p.b * k), p.a); }
        static Color32 Mix(Color c, float k, byte a)
        {
            return new Color32((byte)Mathf.Clamp(c.r * k * 255f, 0f, 255f), (byte)Mathf.Clamp(c.g * k * 255f, 0f, 255f), (byte)Mathf.Clamp(c.b * k * 255f, 0f, 255f), a);
        }

        // ------------------------------------------------------------ shuttle hulls

        static readonly string[] HullStates = { "1-i", "2-i", "3-i", "4-i", "1-n", "2-n", "3-s", "4-s", "1-w", "2-e", "3-w", "4-e",
            "1-nw", "2-ne", "3-sw", "4-se", "1-f", "2-f", "3-f", "4-f",
            "d-se", "d-sw", "d-ne", "d-nw", "d-se-0", "d-sw-0", "d-ne-0", "d-nw-0", "d-se-1", "d-sw-1", "d-ne-1", "d-nw-1" };
        readonly Dictionary<string, Color32[][]> hullArt = new Dictionary<string, Color32[][]>();
        readonly Dictionary<string, int> hullCache = new Dictionary<string, int>();

        Color32[][] HullStrip(string name)
        {
            Color32[][] cells;
            if (hullArt.TryGetValue(name, out cells)) return cells;
            Texture2D t = Resources.Load<Texture2D>("Art/Hull/" + name);
            cells = null;
            if (t != null && t.isReadable && t.width >= N * HullStates.Length)
            {
                cells = new Color32[HullStates.Length][];
                for (int k = 0; k < HullStates.Length; k++)
                {
                    Color[] c = t.GetPixels(k * N, 0, N, N);
                    Color32[] p = new Color32[c.Length];
                    bool any = false;
                    for (int i = 0; i < c.Length; i++) { p[i] = c[i]; any |= p[i].a > 0; }
                    cells[k] = any ? p : null;
                }
            }
            hullArt[name] = cells;
            return cells;
        }

        public bool HasHull(string name) { return HullStrip(name) != null; }

        static void Over(Color32[] dst, Color32[] src)
        {
            if (src == null) return;
            for (int i = 0; i < dst.Length; i++)
            {
                Color32 s = src[i];
                if (s.a == 0) continue;
                if (s.a == 255 || dst[i].a == 0) { dst[i] = s; continue; }
                float a = s.a / 255f;
                Color32 d = dst[i];
                dst[i] = new Color32((byte)(s.r * a + d.r * (1f - a)), (byte)(s.g * a + d.g * (1f - a)), (byte)(s.b * a + d.b * (1f - a)), (byte)Mathf.Max(s.a, d.a));
            }
        }

        /// <summary>A hull piece joined to its neighbours (BM cardinal_smooth / diagonal_smooth): n, s, e, w and the
        /// diagonals are the neighbours it joins; a diagonal-smoothing wall at an outer corner is cut on the slant over
        /// the floor sprite under (-1: nothing, space shows through). -1 when the art is missing.</summary>
        public int Hull(string name, bool n, bool s, bool e, bool w, bool ne, bool se, bool sw, bool nw, bool diagonal, int under)
        {
            Color32[][] cells = HullStrip(name);
            if (cells == null) return -1;
            ne &= n && e; se &= s && e; sw &= s && w; nw &= n && w;
            string[] parts = null;
            if (diagonal)
            {
                int card = (n ? 1 : 0) + (s ? 1 : 0) + (e ? 1 : 0) + (w ? 1 : 0);
                if (card == 2)
                {
                    if (n && w) parts = new[] { "d-se", nw ? "d-se-1" : "d-se-0" };
                    else if (n && e) parts = new[] { "d-sw", ne ? "d-sw-1" : "d-sw-0" };
                    else if (s && w) parts = new[] { "d-ne", sw ? "d-ne-1" : "d-ne-0" };
                    else if (s && e) parts = new[] { "d-nw", se ? "d-nw-1" : "d-nw-0" };
                }
            }
            if (parts == null)
            {
                under = -1;
                parts = new[] {
                    n && w ? (nw ? "1-f" : "1-nw") : n ? "1-n" : w ? "1-w" : "1-i",
                    n && e ? (ne ? "2-f" : "2-ne") : n ? "2-n" : e ? "2-e" : "2-i",
                    s && w ? (sw ? "3-f" : "3-sw") : s ? "3-s" : w ? "3-w" : "3-i",
                    s && e ? (se ? "4-f" : "4-se") : s ? "4-s" : e ? "4-e" : "4-i" };
            }
            string key = name + "|" + string.Join(",", parts) + "|" + under;
            int id;
            if (hullCache.TryGetValue(key, out id)) return id;
            Color32[] px = new Color32[N * N];
            if (under >= 0) { Color32[] u = atlas.TilePixels(under); if (u != null && u.Length == px.Length) System.Array.Copy(u, px, px.Length); }
            foreach (string p in parts) Over(px, cells[System.Array.IndexOf(HullStates, p)]);
            id = atlas.AddRuntime(px);
            hullCache[key] = id;
            return id;
        }

        // ------------------------------------------------------------ station grime

        public const int GrimeDirt = 0, GrimeScuff = 1, GrimeOil = 2, GrimeCrack = 3, GrimeRust = 4, GrimeKinds = 5;

        /// <summary>Wear on a station floor (dithered, see-through, so the tile's own art shows through it): a smudge of
        /// dirt, boot scuffs, an oil stain with a sheen, a hairline crack, spots of rust.</summary>
        public int Grime(int kind, int variant)
        {
            long key = (4L << 56) | ((long)kind << 8) | (long)(variant & 0xFF);
            int id;
            if (atlas.RuntimeKeys.TryGetValue(key, out id)) return id;
            Color32[] px = new Color32[N * N];
            System.Random r = new System.Random((int)Hash(kind, variant, 33));
            int ox = 6 + r.Next(N - 12), oy = 6 + r.Next(N - 12);
            switch (kind)
            {
                case GrimeDirt:
                    {
                        float rx = 4f + r.Next(6), ry = 3f + r.Next(5);
                        for (int y = 0; y < N; y++)
                            for (int x = 0; x < N; x++)
                            {
                                float dx = (x - ox) / rx, dy = (y - oy) / ry, d = dx * dx + dy * dy;
                                float n = Hash01(x, y, variant * 7 + 1);
                                if (d < 1f && n > d * 0.9f) px[x + y * N] = new Color32(58, 46, 34, (byte)(30 + 40 * (1f - d)));
                            }
                        break;
                    }
                case GrimeScuff:
                    for (int k = 0; k < 2 + r.Next(3); k++)
                    {
                        int sx = ox + r.Next(-6, 7), sy = oy + r.Next(-6, 7), len = 3 + r.Next(5);
                        for (int i = 0; i < len; i++) Put(px, sx + i, sy + (i * (k % 2 == 0 ? 1 : -1)) / 4, new Color32(20, 20, 24, 60));
                    }
                    break;
                case GrimeOil:
                    {
                        float rad = 2.5f + r.Next(4);
                        for (int y = 0; y < N; y++)
                            for (int x = 0; x < N; x++)
                            {
                                float dx = x - ox, dy = (y - oy) * 1.3f, d = Mathf.Sqrt(dx * dx + dy * dy) + Hash01(x, y, variant) * 1.5f;
                                if (d < rad) px[x + y * N] = new Color32(14, 14, 20, 150);
                                else if (d < rad + 1f) px[x + y * N] = new Color32(14, 14, 20, 60);
                            }
                        Put(px, ox - 1, oy + 1, new Color32(120, 90, 160, 160));   // the sheen
                        Put(px, ox, oy + 1, new Color32(90, 150, 140, 140));
                        break;
                    }
                case GrimeCrack:
                    Crack(px, r, ox, oy, new Color(1f, 1f, 1f, 1f) * 0.75f, new Color(0.08f, 0.08f, 0.1f));
                    for (int i = 0; i < px.Length; i++) if (px[i].a > 0) px[i].a = (byte)(px[i].a * 0.55f);
                    break;
                default:
                    for (int k = 0; k < 4 + r.Next(5); k++)
                    {
                        int sx = ox + r.Next(-5, 6), sy = oy + r.Next(-5, 6);
                        Put(px, sx, sy, new Color32(130, 70, 34, 120));
                        if (r.Next(2) == 0) Put(px, sx + 1, sy, new Color32(160, 92, 44, 90));
                    }
                    break;
            }
            id = atlas.AddRuntime(px);
            atlas.RuntimeKeys[key] = id;
            return id;
        }

        // ------------------------------------------------------------ details

        /// <summary>A small thing lying on a ground (its kind decides what: pebbles, tufts, cracks, shells, lumps of
        /// snow), drawn in the ground's own colours, somewhere inside the tile; variant picks one of several.</summary>
        public int Detail(int ground, int variant)
        {
            long key = (2L << 56) | ((long)ground << 16) | (long)(variant & 0xFF);
            int id;
            if (atlas.RuntimeKeys.TryGetValue(key, out id)) return id;
            int cat = Category(ground);
            Color g = Average(ground);
            Color32[] px = new Color32[N * N];
            System.Random r = new System.Random((int)Hash(ground, variant, 91));
            int ox = 5 + r.Next(N - 12), oy = 5 + r.Next(N - 12);
            switch (cat)
            {
                case Grass:
                    if (variant % 3 == 2) Flowers(px, r, ox, oy);
                    else Tuft(px, r, ox, oy, g);
                    break;
                case Sand:
                    if (variant % 3 == 0) Shell(px, r, ox, oy);
                    else if (variant % 3 == 1) Ripple(px, r, ox, oy, g);
                    else Pebbles(px, r, ox, oy, g, 2);
                    break;
                case Snow:
                    if (variant % 2 == 0) SnowLump(px, r, ox, oy);
                    else Sparkles(px, r, ox, oy);
                    break;
                case Ice:
                    Crack(px, r, ox, oy, new Color(0.92f, 0.97f, 1f), new Color(0.45f, 0.6f, 0.72f));
                    break;
                case Basalt:
                    if (variant % 2 == 0) Crack(px, r, ox, oy, g * 1.6f, g * 0.45f);
                    else Pebbles(px, r, ox, oy, g * 1.5f, 3);
                    break;
                default:
                    if (variant % 3 == 0) Twig(px, r, ox, oy, g);
                    else Pebbles(px, r, ox, oy, g, 1 + variant % 3);
                    break;
            }
            id = atlas.AddRuntime(px);
            atlas.RuntimeKeys[key] = id;
            return id;
        }

        static void Put(Color32[] px, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= N || y >= N) return;
            px[x + y * N] = c;
        }

        static void Pebbles(Color32[] px, System.Random r, int ox, int oy, Color g, int count)
        {
            Color stone = Color.Lerp(g, new Color(0.55f, 0.53f, 0.5f), 0.45f);
            for (int k = 0; k < count; k++)
            {
                int cx = ox + r.Next(-3, 4), cy = oy + r.Next(-3, 4), w = 1 + r.Next(2), h = 1 + r.Next(2);
                for (int x = -w; x <= w; x++) Put(px, cx + x, cy - h - 1, Mix(g, 0.55f, 120));   // shadow under it
                for (int y = -h; y <= h; y++)
                    for (int x = -w; x <= w; x++)
                    {
                        if (x * x * h * h + y * y * w * w > w * w * h * h + 1) continue;
                        float k2 = y > 0 || x < 0 ? 1.18f : 0.78f;   // lit from the upper left
                        Put(px, cx + x, cy + y, Mix(stone, k2, 255));
                    }
                Put(px, cx - w + 1, cy + h, Mix(stone, 1.45f, 255));
            }
        }

        static void Tuft(Color32[] px, System.Random r, int ox, int oy, Color g)
        {
            int blades = 3 + r.Next(3);
            for (int b = 0; b < blades; b++)
            {
                int x = ox + b * 2 - blades, len = 2 + r.Next(4), lean = r.Next(3) - 1;
                Put(px, x, oy - 1, Mix(g, 0.5f, 110));
                for (int y = 0; y < len; y++)
                {
                    float k = 0.8f + 0.55f * y / len;
                    Put(px, x + (y * lean) / 3, oy + y, Mix(g, k, 255));
                }
            }
        }

        static void Flowers(Color32[] px, System.Random r, int ox, int oy)
        {
            Color[] petals = { new Color(0.95f, 0.85f, 0.3f), new Color(0.92f, 0.45f, 0.55f), new Color(0.75f, 0.6f, 0.95f), new Color(0.98f, 0.98f, 0.95f) };
            Color p = petals[r.Next(petals.Length)];
            for (int k = 0; k < 3 + r.Next(3); k++)
            {
                int x = ox + r.Next(-4, 5), y = oy + r.Next(-4, 5);
                Put(px, x, y - 1, new Color32(40, 90, 40, 255));
                Put(px, x, y, Mix(p, 1f, 255));
                Put(px, x + 1, y, Mix(p, 0.8f, 255));
                Put(px, x, y + 1, Mix(p, 1.1f, 255));
            }
        }

        static void Shell(Color32[] px, System.Random r, int ox, int oy)
        {
            Color c = r.Next(2) == 0 ? new Color(0.98f, 0.9f, 0.84f) : new Color(0.95f, 0.75f, 0.7f);
            for (int x = -2; x <= 2; x++)
                for (int y = 0; y <= 2 - Mathf.Abs(x) / 2; y++)
                    Put(px, ox + x, oy + y, Mix(c, (x + y) % 2 == 0 ? 1f : 0.82f, 255));
            for (int x = -2; x <= 2; x++) Put(px, ox + x, oy - 1, new Color32(120, 95, 60, 110));
        }

        static void Ripple(Color32[] px, System.Random r, int ox, int oy, Color g)
        {
            for (int line = 0; line < 2; line++)
            {
                int y0 = oy + line * 4, len = 5 + r.Next(5);
                for (int x = 0; x < len; x++)
                {
                    int y = y0 + (int)Mathf.Round(Mathf.Sin(x * 0.7f + line) * 0.8f);
                    Put(px, ox - len / 2 + x, y, Mix(g, 0.8f, 200));
                    Put(px, ox - len / 2 + x, y + 1, Mix(g, 1.12f, 200));
                }
            }
        }

        static void SnowLump(Color32[] px, System.Random r, int ox, int oy)
        {
            int w = 2 + r.Next(3), h = 1 + r.Next(2);
            for (int y = -h; y <= h; y++)
                for (int x = -w; x <= w; x++)
                {
                    if (x * x * h * h + y * y * w * w > w * w * h * h + 1) continue;
                    Put(px, ox + x, oy + y, y >= 0 ? new Color32(250, 252, 255, 255) : new Color32(196, 214, 232, 255));
                }
            for (int x = -w; x <= w; x++) Put(px, ox + x, oy - h - 1, new Color32(150, 170, 200, 120));
        }

        static void Sparkles(Color32[] px, System.Random r, int ox, int oy)
        {
            for (int k = 0; k < 3; k++)
            {
                int x = ox + r.Next(-5, 6), y = oy + r.Next(-5, 6);
                Put(px, x, y, new Color32(255, 255, 255, 255));
                Put(px, x + 1, y, new Color32(210, 232, 255, 150));
                Put(px, x - 1, y, new Color32(210, 232, 255, 150));
                Put(px, x, y + 1, new Color32(210, 232, 255, 150));
                Put(px, x, y - 1, new Color32(210, 232, 255, 150));
            }
        }

        static void Crack(Color32[] px, System.Random r, int ox, int oy, Color light, Color dark)
        {
            int x = ox - 4, y = oy;
            int len = 7 + r.Next(6);
            for (int k = 0; k < len; k++)
            {
                Put(px, x, y, Mix(dark, 1f, 230));
                Put(px, x, y + 1, Mix(light, 1f, 150));
                x++;
                int s = r.Next(4);
                if (s == 0) y++; else if (s == 1) y--;
                if (k == len / 2 && r.Next(2) == 0)
                {
                    int bx = x, by = y;
                    for (int b = 0; b < 3; b++) { by -= 1; bx += r.Next(2); Put(px, bx, by, Mix(dark, 1f, 200)); }
                }
            }
        }

        static void Twig(Color32[] px, System.Random r, int ox, int oy, Color g)
        {
            Color wood = new Color(0.42f, 0.3f, 0.2f);
            int len = 5 + r.Next(4), dy = r.Next(3) - 1;
            for (int k = 0; k < len; k++)
            {
                int y = oy + (k * dy) / 3;
                Put(px, ox - len / 2 + k, y, Mix(wood, k % 3 == 0 ? 1.2f : 1f, 255));
                Put(px, ox - len / 2 + k, y - 1, Mix(g, 0.55f, 100));
            }
        }
    }
}
