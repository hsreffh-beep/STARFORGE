using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The HUD's own drawing kit, made in code once at start: rounded panels with a neon edge that runs from cyan to
    /// violet (the look of the BlueMoon HUD pack), slots, tabs and soft glows. Everything is anti-aliased by a signed
    /// distance and drawn 9-sliced, so frames stay crisp at any size instead of being shrunk from a large picture.
    /// Also: windows the player can drag by their title bar (positions kept between games) and open/close easing.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Cyan = new Color(0.30f, 0.82f, 1f);
        public static readonly Color Violet = new Color(0.72f, 0.42f, 1f);
        public static readonly Color Deep = new Color(0.025f, 0.05f, 0.10f, 0.975f);
        public static readonly Color Deeper = new Color(0.015f, 0.03f, 0.065f, 0.985f);

        static Texture2D panel, panelHot, slot, slotHot, slotGood, tab, tabOn, glow, field;

        public static Texture2D Panel { get { return panel ?? (panel = Rounded(96, 14, 1.6f, Cyan, Violet, Deep, Deeper, 0.30f)); } }
        public static Texture2D PanelHot { get { return panelHot ?? (panelHot = Rounded(96, 14, 2.2f, new Color(0.55f, 0.95f, 1f), Violet, Deep, Deeper, 0.55f)); } }
        public static Texture2D Slot { get { return slot ?? (slot = Rounded(48, 9, 1.2f, new Color(0.30f, 0.55f, 0.85f, 0.75f), new Color(0.35f, 0.45f, 0.85f, 0.75f), new Color(0.05f, 0.09f, 0.17f, 0.92f), new Color(0.03f, 0.06f, 0.12f, 0.94f), 0f)); } }
        public static Texture2D SlotHot { get { return slotHot ?? (slotHot = Rounded(48, 9, 2f, new Color(0.35f, 1f, 0.95f), new Color(0.35f, 0.85f, 1f), new Color(0.06f, 0.14f, 0.22f, 0.95f), new Color(0.03f, 0.08f, 0.14f, 0.96f), 0.5f)); } }
        public static Texture2D SlotGood { get { return slotGood ?? (slotGood = Rounded(48, 9, 2f, new Color(0.4f, 1f, 0.55f), new Color(0.35f, 0.9f, 0.5f), new Color(0.05f, 0.14f, 0.10f, 0.95f), new Color(0.03f, 0.09f, 0.07f, 0.96f), 0.4f)); } }
        public static Texture2D Tab { get { return tab ?? (tab = Rounded(40, 8, 1.2f, new Color(0.25f, 0.5f, 0.8f, 0.8f), new Color(0.3f, 0.4f, 0.8f, 0.8f), new Color(0.04f, 0.08f, 0.15f, 0.9f), new Color(0.03f, 0.06f, 0.12f, 0.9f), 0f)); } }
        public static Texture2D TabOn { get { return tabOn ?? (tabOn = Rounded(40, 8, 1.8f, Cyan, new Color(0.45f, 0.75f, 1f), new Color(0.06f, 0.20f, 0.36f, 0.96f), new Color(0.04f, 0.12f, 0.24f, 0.96f), 0.35f)); } }
        public static Texture2D Field { get { return field ?? (field = Rounded(40, 9, 1.2f, new Color(0.25f, 0.5f, 0.85f, 0.8f), new Color(0.35f, 0.4f, 0.85f, 0.8f), new Color(0.02f, 0.04f, 0.08f, 0.95f), new Color(0.02f, 0.04f, 0.08f, 0.95f), 0f)); } }

        /// <summary>A soft round glow, white: tint it with GUI.color.</summary>
        public static Texture2D Glow
        {
            get
            {
                if (glow != null) return glow;
                const int S = 64;
                glow = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                Color32[] px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        px[x + y * S] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                    }
                glow.SetPixels32(px);
                glow.Apply();
                return glow;
            }
        }

        /// <summary>
        /// A rounded rectangle S × S: radius r, border width bw blending from c0 (top left) to c1 (bottom right),
        /// a fill from top to bottom, an outer glow of strength glowA in the 4 pixels around it.
        /// </summary>
        static Texture2D Rounded(int S, float r, float bw, Color c0, Color c1, Color fillTop, Color fillBottom, float glowA)
        {
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            Color32[] px = new Color32[S * S];
            float pad = 4f, half = S * 0.5f;
            float hx = half - pad, hy = half - pad;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float px0 = x + 0.5f - half, py0 = y + 0.5f - half;
                    // signed distance to the rounded box (negative inside)
                    float qx = Mathf.Abs(px0) - (hx - r), qy = Mathf.Abs(py0) - (hy - r);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
                    float v = 1f - (y + 0.5f) / S;                       // 0 top, 1 bottom (texture rows run bottom up)
                    float diag = Mathf.Clamp01(((x + 0.5f) / S + v) * 0.5f);
                    Color fill = Color.Lerp(fillTop, fillBottom, v);
                    Color edge = Color.Lerp(c0, c1, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((diag - 0.45f) * 2.2f)));
                    float inside = Mathf.Clamp01(0.5f - d);               // anti-aliased body
                    float rim = Mathf.Clamp01(bw * 0.5f + 0.5f - Mathf.Abs(d + bw * 0.5f));
                    // a faint highlight just inside the top edge
                    float hi = v < 0.5f ? Mathf.Clamp01(1f - Mathf.Abs(d + bw + 1.5f)) * 0.18f * (1f - v * 2f) : 0f;
                    Color c = fill;
                    c.a *= inside;
                    c = Color.Lerp(c, new Color(1f, 1f, 1f, c.a), hi);
                    c = Over(c, new Color(edge.r, edge.g, edge.b, edge.a * rim));
                    if (d > 0f && glowA > 0f)
                    {
                        float g = Mathf.Clamp01(1f - d / pad) * glowA;
                        c = Over(new Color(edge.r, edge.g, edge.b, g * g), c);
                    }
                    px[x + y * S] = c;
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static Color Over(Color under, Color top)
        {
            float a = top.a + under.a * (1f - top.a);
            if (a <= 0.0001f) return new Color(0f, 0f, 0f, 0f);
            Color c = (top * top.a + under * under.a * (1f - top.a)) / a;
            c.a = a;
            return c;
        }

        /// <summary>9-slice draw: border b texels kept at 1:1 (in GUI units), the middle stretched.</summary>
        public static void Draw9(Rect r, Texture2D t, float b)
        {
            if (t == null || Event.current.type != EventType.Repaint) return;
            float tw = t.width, th = t.height;
            b = Mathf.Min(b, r.width * 0.5f, r.height * 0.5f);
            float[] dx = { r.x, r.x + b, r.xMax - b, r.xMax }, dy = { r.y, r.y + b, r.yMax - b, r.yMax };
            float[] u = { 0f, b / tw, 1f - b / tw, 1f }, v = { 1f, 1f - b / th, b / th, 0f };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                {
                    Rect d = new Rect(dx[i], dy[j], dx[i + 1] - dx[i], dy[j + 1] - dy[j]);
                    if (d.width <= 0f || d.height <= 0f) continue;
                    GUI.DrawTextureWithTexCoords(d, t, new Rect(u[i], v[j + 1], u[i + 1] - u[i], v[j] - v[j + 1]), true);
                }
        }

        public static void Panel9(Rect r) { Draw9(r, Panel, 18f); }

        /// <summary>A pixel-art picture drawn pixel-sharp (point filtered), fitted and centred in r.</summary>
        public static void Pixel(Rect r, Texture2D t, Color tint)
        {
            if (t == null || Event.current.type != EventType.Repaint) return;
            if (t.filterMode != FilterMode.Point) t.filterMode = FilterMode.Point;
            float k = Mathf.Max(1f, Mathf.Floor(Mathf.Min(r.width / t.width, r.height / t.height)));
            Rect d = new Rect(Mathf.Round(r.center.x - t.width * k * 0.5f), Mathf.Round(r.center.y - t.height * k * 0.5f), t.width * k, t.height * k);
            Color keep = GUI.color;
            GUI.color = new Color(keep.r * tint.r, keep.g * tint.g, keep.b * tint.b, keep.a * tint.a);
            GUI.DrawTexture(d, t, ScaleMode.StretchToFill, true);
            GUI.color = keep;
        }

        /// <summary>A small picture (the concept pack's pictograms) fitted into r, smooth.</summary>
        public static void Picture(Rect r, Texture2D t)
        {
            if (t == null || Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true);
        }

        public static void GlowAt(Vector2 c, float radius, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color keep = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * keep.a);
            GUI.DrawTexture(new Rect(c.x - radius, c.y - radius, radius * 2f, radius * 2f), Glow, ScaleMode.StretchToFill, true);
            GUI.color = keep;
        }

        // ------------------------------------------------------------ easing

        static readonly Dictionary<string, float> anim = new Dictionary<string, float>();

        /// <summary>0 → 1 while <paramref name="open"/>, back to 0 after; eased (fast out, soft in). Advances on repaint.</summary>
        public static float Ease(string id, bool open, float speed = 7f)
        {
            float a;
            anim.TryGetValue(id, out a);
            if (Event.current.type == EventType.Repaint) a = Mathf.MoveTowards(a, open ? 1f : 0f, Time.unscaledDeltaTime * speed);
            anim[id] = a;
            return open ? 1f - (1f - a) * (1f - a) * (1f - a) : a * a;
        }

        public static void Reset(string id) { anim[id] = 0f; }

        // ------------------------------------------------------------ windows the player moves

        static readonly Dictionary<string, Vector2> offsets = new Dictionary<string, Vector2>();
        static string dragging;
        static Vector2 dragStart, dragFrom;

        static Vector2 Offset(string id)
        {
            Vector2 o;
            if (offsets.TryGetValue(id, out o)) return o;
            o = new Vector2(PlayerPrefs.GetFloat("sf.win." + id + ".x", 0f), PlayerPrefs.GetFloat("sf.win." + id + ".y", 0f));
            offsets[id] = o;
            return o;
        }

        /// <summary>
        /// The window's rect after the player's moves: drag it by its title bar (the top <paramref name="header"/> units,
        /// minus <paramref name="buttons"/> on the right for its own buttons); a right click on the bar puts it back.
        /// It always keeps a corner on the screen.
        /// </summary>
        public static Rect Movable(string id, Rect r, float header, float buttons, float screenW, float screenH)
        {
            Vector2 o = Offset(id);
            Rect m = Clamp(new Rect(r.x + o.x, r.y + o.y, r.width, r.height), screenW, screenH);
            Rect bar = new Rect(m.x, m.y, m.width - buttons, header);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && bar.Contains(e.mousePosition))
            {
                if (e.button == 1) { offsets[id] = Vector2.zero; Save(id); e.Use(); return Clamp(r, screenW, screenH); }
                if (e.button == 0) { dragging = id; dragStart = e.mousePosition; dragFrom = o; e.Use(); }
            }
            else if (dragging == id && e.type == EventType.MouseDrag)
            {
                Vector2 n = dragFrom + (e.mousePosition - dragStart);
                offsets[id] = n;
                m = Clamp(new Rect(r.x + n.x, r.y + n.y, r.width, r.height), screenW, screenH);
                e.Use();
            }
            else if (dragging == id && (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp))
            {
                dragging = null;
                offsets[id] = new Vector2(m.x - r.x, m.y - r.y);
                Save(id);
            }
            return m;
        }

        public static bool Dragging(string id) { return dragging == id; }

        static Rect Clamp(Rect m, float w, float h)
        {
            m.x = Mathf.Clamp(m.x, 40f - m.width, w - 40f);
            m.y = Mathf.Clamp(m.y, 0f, h - 30f);
            return m;
        }

        static void Save(string id)
        {
            Vector2 o = offsets[id];
            try { PlayerPrefs.SetFloat("sf.win." + id + ".x", o.x); PlayerPrefs.SetFloat("sf.win." + id + ".y", o.y); } catch { }
        }

        // ------------------------------------------------------------ the HUD's own layout (Pause → Настроить интерфейс)

        /// <summary>Layout mode: every HUD panel can be dragged anywhere (a right click puts one back); nothing else reacts.</summary>
        public static bool HudEdit;
        public struct HudPanelInfo { public string Id, Label; public Rect Rect; }
        public static readonly List<HudPanelInfo> HudPanels = new List<HudPanelInfo>();

        /// <summary>A HUD panel at its home or where the player put it. In layout mode the whole panel is the handle.</summary>
        public static Rect HudPanel(string id, Rect home, float screenW, float screenH, string label)
        {
            string key = "hud." + id;
            Vector2 o = Offset(key);
            Rect m = Clamp(new Rect(home.x + o.x, home.y + o.y, home.width, home.height), screenW, screenH);
            if (!HudEdit) return m;
            Event e = Event.current;
            if (e.type == EventType.MouseDown && m.Contains(e.mousePosition))
            {
                if (e.button == 1) { offsets[key] = Vector2.zero; Save(key); m = Clamp(home, screenW, screenH); }
                else { dragging = key; dragStart = e.mousePosition; dragFrom = o; }
                e.Use();
            }
            else if (dragging == key && e.type == EventType.MouseDrag)
            {
                Vector2 n = dragFrom + (e.mousePosition - dragStart);
                // snap to a 4-unit grid: panels line up with each other easily
                n = new Vector2(Mathf.Round(n.x / 4f) * 4f, Mathf.Round(n.y / 4f) * 4f);
                offsets[key] = n;
                m = Clamp(new Rect(home.x + n.x, home.y + n.y, home.width, home.height), screenW, screenH);
                e.Use();
            }
            else if (dragging == key && (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp))
            {
                dragging = null;
                offsets[key] = new Vector2(m.x - home.x, m.y - home.y);
                Save(key);
            }
            if (e.type == EventType.Repaint) HudPanels.Add(new HudPanelInfo { Id = key, Label = label, Rect = m });
            return m;
        }

        public static bool HudDragging(string id) { return dragging == "hud." + id; }

        /// <summary>Every HUD panel back home.</summary>
        public static void ResetHud()
        {
            List<string> keys = new List<string>(offsets.Keys);
            foreach (string k in keys) if (k.StartsWith("hud.")) { offsets[k] = Vector2.zero; Save(k); }
        }

        /// <summary>The grip of a movable title bar: six small dots.</summary>
        public static void Grip(Rect bar)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color keep = GUI.color;
            GUI.color = new Color(0.55f, 0.75f, 1f, 0.45f * keep.a);
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 2; j++)
                    GUI.DrawTexture(new Rect(bar.x + i * 4f, bar.y + j * 4f, 2f, 2f), Texture2D.whiteTexture);
            GUI.color = keep;
        }
    }
}
