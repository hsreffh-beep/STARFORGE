using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Makes a flat 32px character sprite look less drawn: softens the hard black outline into a dark shade of the
    /// colour inside (selective outline), upscales 4x with Scale2x twice so edges get finer steps, then lights the
    /// figure as a rounded volume: the distance to the silhouette edge is a height map, its slope a normal, lit by a
    /// warm key light from the upper left with a cool rim on the far side, and a soft fall-off toward the feet.
    /// Works per 32x32 frame of a 4-direction strip.
    /// </summary>
    public static class SpriteDetail
    {
        public const int Scale = 4;
        public static bool Enabled = PlayerPrefs.GetInt("sf.chardetail", 1) == 1;

        public static Color32[] Detail(Color32[] src, int w, int h)
        {
            Color32[] a = SoftOutline(src, w, h);
            int w2 = w * 2, h2 = h * 2;
            Color32[] b = Scale2x(a, w, h);
            Color32[] c = Scale2x(b, w2, h2);
            Light(c, w * Scale, h * Scale, h * Scale);
            return c;
        }

        static float Lum(Color32 c) { return 0.3f * c.r + 0.59f * c.g + 0.11f * c.b; }

        static Color32[] SoftOutline(Color32[] src, int w, int h)
        {
            Color32[] o = (Color32[])src.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = x + y * w;
                    Color32 p = src[i];
                    if (p.a < 128 || Lum(p) > 48f) continue;
                    bool edge = false;
                    float r = 0, g = 0, bl = 0; int n = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h || nx / 32 != x / 32) { edge = true; continue; }
                        Color32 q = src[nx + ny * w];
                        if (q.a < 128) { edge = true; continue; }
                        if (Lum(q) > 48f) { r += q.r; g += q.g; bl += q.b; n++; }
                    }
                    if (!edge || n == 0) continue;
                    // a deep shade of the neighbouring colour instead of flat black
                    o[i] = new Color32((byte)(r / n * 0.38f), (byte)(g / n * 0.38f), (byte)(bl / n * 0.42f), p.a);
                }
            return o;
        }

        static bool Same(Color32 a, Color32 b)
        {
            if (a.a < 128 && b.a < 128) return true;
            return a.a == b.a && Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 24;
        }

        /// <summary>EPX / Scale2x: each pixel becomes 2x2, corners take a neighbour's colour where two edges agree.</summary>
        static Color32[] Scale2x(Color32[] s, int w, int h)
        {
            int w2 = w * 2;
            Color32[] o = new Color32[w2 * h * 2];
            int fw = w / 4;   // frame width: never borrow across frames
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Color32 p = s[x + y * w];
                    int fx = x / fw;
                    Color32 up = y + 1 < h ? s[x + (y + 1) * w] : p;
                    Color32 dn = y > 0 ? s[x + (y - 1) * w] : p;
                    Color32 lf = x > 0 && (x - 1) / fw == fx ? s[x - 1 + y * w] : p;
                    Color32 rt = x + 1 < w && (x + 1) / fw == fx ? s[x + 1 + y * w] : p;
                    Color32 tl = p, tr = p, bl = p, br = p;   // tl = top-left (y+1 side)
                    if (!Same(up, dn) && !Same(lf, rt))
                    {
                        if (Same(up, lf)) tl = up;
                        if (Same(up, rt)) tr = up;
                        if (Same(dn, lf)) bl = dn;
                        if (Same(dn, rt)) br = dn;
                    }
                    int ox = x * 2, oy = y * 2;
                    o[ox + oy * w2] = bl;
                    o[ox + 1 + oy * w2] = br;
                    o[ox + (oy + 1) * w2] = tl;
                    o[ox + 1 + (oy + 1) * w2] = tr;
                }
            return o;
        }

        static void Light(Color32[] px, int w, int h, int frameH)
        {
            int fw = w / 4;
            const int Cap = 7;
            int[] d = new int[px.Length];
            // chamfer distance to the transparent outside, capped: the height of the rounded body
            for (int i = 0; i < px.Length; i++) d[i] = px[i].a < 100 ? 0 : Cap;
            for (int pass = 0; pass < 2; pass++)
            {
                bool fwd = pass == 0;
                for (int yy = 0; yy < h; yy++)
                {
                    int y = fwd ? yy : h - 1 - yy;
                    for (int xx = 0; xx < w; xx++)
                    {
                        int x = fwd ? xx : w - 1 - xx;
                        int i = x + y * w;
                        if (d[i] == 0) continue;
                        int fx = x / fw;
                        int best = d[i];
                        int dx = fwd ? -1 : 1, dy = fwd ? -1 : 1;
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || nx >= w || nx / fw != fx) best = 1;
                        else best = Mathf.Min(best, d[nx + y * w] + 1);
                        if (ny < 0 || ny >= h) best = 1;
                        else best = Mathf.Min(best, d[x + ny * w] + 1);
                        d[i] = best;
                    }
                }
            }
            Vector3 key = new Vector3(-0.55f, 0.6f, 0.58f).normalized;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = x + y * w;
                    if (d[i] == 0) continue;
                    int fx = x / fw;
                    float hl = H(d, w, h, fw, fx, x - 1, y), hr = H(d, w, h, fw, fx, x + 1, y);
                    float hd = H(d, w, h, fw, fx, x, y - 1), hu = H(d, w, h, fw, fx, x, y + 1);
                    Vector3 n = new Vector3(hl - hr, hd - hu, 1.6f).normalized;
                    float lit = Vector3.Dot(n, key);
                    float yk = (float)(y % frameH) / frameH;
                    float f = 0.8f + 0.32f * lit + 0.1f * (yk - 0.4f);
                    Color32 p = px[i];
                    float r = p.r * f, g = p.g * f, b = p.b * f;
                    // cool rim on the edges turned away from the key light (space-station ambient)
                    float rim = Mathf.Clamp01(-Vector3.Dot(new Vector2(n.x, n.y), new Vector2(key.x, key.y)) * 1.6f) * (d[i] <= 2 ? 1f : 0f);
                    r += rim * 10f; g += rim * 16f; b += rim * 26f;
                    px[i] = new Color32((byte)Mathf.Clamp(r, 0, 255), (byte)Mathf.Clamp(g, 0, 255), (byte)Mathf.Clamp(b, 0, 255), p.a);
                }
        }

        static float H(int[] d, int w, int h, int fw, int fx, int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h || x / fw != fx) return 0f;
            return d[x + y * w];
        }
    }
}
