using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Draws wall damage: three crack stages over a damaged wall tile and the marks left by hits (bullet holes with a
    /// bright rim, dents, blade scratches, laser scorches). Textures are generated once, in STARFORGE's own style.
    /// </summary>
    public class WallDamageView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();
        int version = -1;
        static Sprite[] cracks, marks;

        public WallDamageView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("WallDamage").transform;
            root.SetParent(parent, false);
            if (cracks == null) Generate();
        }

        public void Refresh()
        {
            if (sim.WallVersion == version) return;
            version = sim.WallVersion;
            int n = 0;
            foreach (KeyValuePair<int, float> kv in sim.WallHp)
            {
                float k = kv.Value / sim.WallMax(kv.Key);
                if (k < 0.12f) continue;
                Int2 c = sim.Map.FromIndex(kv.Key);
                SpriteRenderer v = View(n++);
                v.sprite = cracks[k > 0.7f ? 2 : k > 0.4f ? 1 : 0];
                v.color = new Color(1f, 1f, 1f, 0.85f);
                v.transform.position = new Vector3(c.x + 0.5f, c.y + 0.5f, 0f);
                v.transform.rotation = Quaternion.Euler(0f, 0f, (kv.Key % 4) * 90f);
                v.sortingOrder = StationRenderer.OrderObjects - 1;
            }
            foreach (WallMark m in sim.WallMarks)
            {
                Int2 c = sim.Map.FromIndex(m.Cell);
                SpriteRenderer v = View(n++);
                v.sprite = marks[Mathf.Clamp(m.Kind, 0, marks.Length - 1)];
                v.color = Color.white;
                v.transform.position = new Vector3(c.x + m.Local.x, c.y + m.Local.y, 0f);
                v.transform.rotation = Quaternion.Euler(0f, 0f, m.Kind == WallMark.Hole ? 0f : m.Rot);
                v.sortingOrder = StationRenderer.OrderObjects - 1;
            }
            for (int i = n; i < views.Count; i++) views[i].enabled = false;
        }

        SpriteRenderer View(int i)
        {
            if (i >= views.Count) views.Add(StationRenderer.NewSprite(root, "WallMark", Vector3.zero, StationRenderer.OrderObjects - 1));
            views[i].enabled = true;
            return views[i];
        }

        // ------------------------------------------------------------ textures

        static Texture2D NewTex(int w, int h)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[w * h];
            t.SetPixels32(px);
            return t;
        }

        static void Dot(Texture2D t, int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= t.width || y >= t.height) return;
            if (c.a >= t.GetPixel(x, y).a) t.SetPixel(x, y, c);
        }

        /// <summary>Cracks: branching random walks, a dark core with a lighter chipped edge, more of them per stage.</summary>
        static Sprite Crack(int stage, int seed)
        {
            const int S = 32;
            Texture2D t = NewTex(S, S);
            System.Random r = new System.Random(seed);
            Color dark = new Color(0.06f, 0.06f, 0.08f, 0.95f), edge = new Color(0.8f, 0.82f, 0.86f, 0.45f);
            int branches = 2 + stage * 3;
            for (int b = 0; b < branches; b++)
            {
                float x = S * 0.5f + (float)(r.NextDouble() - 0.5) * 10f, y = S * 0.5f + (float)(r.NextDouble() - 0.5) * 10f;
                float ang = (float)(r.NextDouble() * Mathf.PI * 2);
                int len = 6 + stage * 5 + r.Next(6);
                for (int s = 0; s < len; s++)
                {
                    ang += (float)(r.NextDouble() - 0.5) * 0.9f;
                    x += Mathf.Cos(ang); y += Mathf.Sin(ang);
                    Dot(t, (int)x, (int)y, dark);
                    Dot(t, (int)x + 1, (int)y + 1, edge);
                    if (stage >= 2 && r.NextDouble() < 0.15) Dot(t, (int)x - 1, (int)y, dark);
                }
            }
            if (stage >= 2)
                for (int i = 0; i < 18; i++) Dot(t, r.Next(S), r.Next(S), new Color(0.1f, 0.1f, 0.12f, 0.5f));   // missing chips
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 32f);
        }

        static Sprite Mark(int kind)
        {
            int S = kind == WallMark.Scratch ? 14 : 10;
            Texture2D t = NewTex(S, S);
            Vector2 c = new Vector2(S * 0.5f - 0.5f, S * 0.5f - 0.5f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = (new Vector2(x, y) - c).magnitude;
                    switch (kind)
                    {
                        case WallMark.Hole:
                            if (d < 1.6f) t.SetPixel(x, y, new Color(0.02f, 0.02f, 0.03f, 1f));
                            else if (d < 2.6f) t.SetPixel(x, y, new Color(0.25f, 0.24f, 0.24f, 0.95f));
                            else if (d < 3.4f) t.SetPixel(x, y, new Color(0.85f, 0.86f, 0.9f, 0.55f));
                            break;
                        case WallMark.Dent:
                            if (d < 4.2f) t.SetPixel(x, y, new Color(0.05f, 0.05f, 0.07f, 0.45f * (1f - d / 4.2f) + 0.15f));
                            if (d >= 3.6f && d < 4.6f && y > c.y) t.SetPixel(x, y, new Color(0.9f, 0.9f, 0.95f, 0.35f));
                            break;
                        case WallMark.Scratch:
                            if (Mathf.Abs(y - c.y) < 0.6f && Mathf.Abs(x - c.x) < 6f) t.SetPixel(x, y, new Color(0.92f, 0.94f, 1f, 0.75f));
                            else if (Mathf.Abs(y - c.y - 1f) < 0.6f && Mathf.Abs(x - c.x) < 5f) t.SetPixel(x, y, new Color(0.05f, 0.05f, 0.07f, 0.5f));
                            break;
                        default:
                            if (d < 4.6f) t.SetPixel(x, y, new Color(0.03f, 0.02f, 0.02f, 0.7f * (1f - d / 4.6f)));
                            if (d < 1.2f) t.SetPixel(x, y, new Color(1f, 0.45f, 0.15f, 0.6f));
                            break;
                    }
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 32f);
        }

        static void Generate()
        {
            cracks = new[] { Crack(0, 11), Crack(1, 23), Crack(2, 37) };
            marks = new[] { Mark(WallMark.Hole), Mark(WallMark.Dent), Mark(WallMark.Scratch), Mark(WallMark.Scorch) };
        }
    }
}
