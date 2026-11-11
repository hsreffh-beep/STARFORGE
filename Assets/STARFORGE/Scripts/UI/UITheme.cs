using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// STARFORGE interface style: deep navy glass panels with rounded corners, a teal accent,
    /// amber warnings and department colours. Uses Windows system fonts (Segoe UI / Bahnschrift) when available.
    /// </summary>
    public partial class UITheme
    {
        public static readonly Color Card = new Color(0.07f, 0.10f, 0.15f, 0.96f);
        public static readonly Color Line = new Color(0.16f, 0.25f, 0.33f, 1f);
        public static readonly Color Teal = new Color(0.22f, 0.86f, 0.86f);
        public static readonly Color Accent = new Color(0.12f, 0.62f, 0.66f);
        public static readonly Color Amber = new Color(1f, 0.72f, 0.26f);
        public static readonly Color Red = new Color(1f, 0.38f, 0.34f);
        public static readonly Color Green = new Color(0.42f, 0.92f, 0.55f);
        public static readonly Color Text = new Color(0.86f, 0.92f, 0.97f);
        public static readonly Color Dim = new Color(0.52f, 0.62f, 0.72f);
        public static readonly Color Gold = new Color(1f, 0.82f, 0.38f);

        public GUIStyle Title, H1, H2, Label, Small, Dimmed, Right, Center, Button, ButtonPrimary, ButtonDanger, ButtonGhost,
                        Tab, TabActive, Toast, Tooltip, Field, Area;
        public Texture2D White;
        public Font Font, FontBold, FontHead;
        Texture2D panelTex, cardTex, buttonTex, buttonHover, buttonActive, primaryTex, primaryHover, dangerTex, tooltipTex, fieldTex, glowTex, ghostHover;
        GUIStyle panelStyle, cardStyle, glowStyle;

        static Texture2D Rounded(int size, int radius, Color fillTop, Color fillBottom, Color border, int borderWidth)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Mathf.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
                    float a = radius == 0 ? 1f : Mathf.Clamp01(radius - d + 0.5f);
                    Color fill = Color.Lerp(fillBottom, fillTop, y / (float)(size - 1));
                    bool edge = borderWidth > 0 && (d > radius - borderWidth - 0.5f && radius > 0 || x < borderWidth || y < borderWidth || x >= size - borderWidth || y >= size - borderWidth);
                    Color c = edge ? border : fill;
                    c.a *= a;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        static Texture2D Glow()
        {
            Texture2D t = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - 15.5f) - 8f), dy = Mathf.Max(0f, Mathf.Abs(y - 15.5f) - 8f);
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / 8f);
                    t.SetPixel(x, y, new Color(0f, 0f, 0f, a * a * 0.6f));
                }
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        static Font SystemFont(string[] names, int size)
        {
            try { return Font.CreateDynamicFontFromOSFont(names, size); }
            catch (System.Exception) { return null; }
        }

        public UITheme()
        {
            Font = SystemFont(new[] { "Segoe UI", "Arial" }, 13) ?? GUI.skin.font;
            FontBold = SystemFont(new[] { "Segoe UI Semibold", "Segoe UI", "Arial" }, 13) ?? Font;
            FontHead = SystemFont(new[] { "Bahnschrift", "Segoe UI Semibold", "Arial" }, 16) ?? FontBold;
            White = Solid(Color.white);
            panelTex = Rounded(24, 8, new Color(0.065f, 0.09f, 0.14f, 0.95f), new Color(0.03f, 0.045f, 0.075f, 0.95f), new Color(0.18f, 0.32f, 0.40f, 0.9f), 1);
            cardTex = Rounded(16, 6, new Color(0.085f, 0.12f, 0.18f, 0.96f), new Color(0.06f, 0.09f, 0.14f, 0.96f), new Color(0.13f, 0.21f, 0.28f, 1f), 1);
            buttonTex = Rounded(16, 5, new Color(0.11f, 0.16f, 0.24f, 1f), new Color(0.08f, 0.12f, 0.18f, 1f), new Color(0.17f, 0.26f, 0.35f, 1f), 1);
            buttonHover = Rounded(16, 5, new Color(0.14f, 0.22f, 0.32f, 1f), new Color(0.10f, 0.16f, 0.24f, 1f), Teal * 0.85f, 1);
            buttonActive = Rounded(16, 5, new Color(0.09f, 0.36f, 0.40f, 1f), new Color(0.06f, 0.28f, 0.32f, 1f), Teal, 1);
            primaryTex = Rounded(16, 5, new Color(0.16f, 0.66f, 0.68f, 1f), new Color(0.10f, 0.50f, 0.54f, 1f), new Color(0.40f, 0.95f, 0.95f, 1f), 1);
            primaryHover = Rounded(16, 5, new Color(0.22f, 0.78f, 0.80f, 1f), new Color(0.14f, 0.60f, 0.64f, 1f), Color.white, 1);
            dangerTex = Rounded(16, 5, new Color(0.55f, 0.16f, 0.16f, 1f), new Color(0.42f, 0.11f, 0.11f, 1f), Red, 1);
            tooltipTex = Rounded(16, 5, new Color(0.03f, 0.05f, 0.08f, 0.97f), new Color(0.02f, 0.03f, 0.05f, 0.97f), new Color(0.30f, 0.50f, 0.58f, 1f), 1);
            fieldTex = Rounded(16, 4, new Color(0.02f, 0.03f, 0.05f, 1f), new Color(0.02f, 0.03f, 0.05f, 1f), new Color(0.20f, 0.32f, 0.42f, 1f), 1);
            ghostHover = Rounded(16, 5, new Color(1f, 1f, 1f, 0.07f), new Color(1f, 1f, 1f, 0.04f), new Color(1f, 1f, 1f, 0f), 0);
            glowTex = Glow();

            Label = Make(Font, 13, Text); Label.wordWrap = true;
            Small = Make(Font, 12, Text); Small.wordWrap = true;
            Dimmed = Make(Font, 12, Dim); Dimmed.wordWrap = true;
            Title = Make(FontHead, 20, Teal);
            H1 = Make(FontHead, 16, Text);
            H2 = Make(FontBold, 13, Text);
            Right = Make(Font, 13, Text); Right.alignment = TextAnchor.MiddleRight;
            Center = Make(Font, 13, Text); Center.alignment = TextAnchor.MiddleCenter;

            Button = MakeButton(buttonTex, buttonHover, buttonActive, Text);
            ButtonPrimary = MakeButton(primaryTex, primaryHover, buttonActive, Color.white);
            ButtonPrimary.font = FontBold;
            ButtonDanger = MakeButton(dangerTex, dangerTex, dangerTex, Color.white);
            ButtonGhost = MakeButton(null, ghostHover, ghostHover, Text);
            ButtonGhost.alignment = TextAnchor.MiddleLeft;
            Tab = MakeButton(null, ghostHover, buttonActive, Dim);
            Tab.alignment = TextAnchor.MiddleLeft;
            Tab.padding = new RectOffset(10, 8, 3, 3);
            TabActive = MakeButton(buttonActive, buttonActive, buttonActive, Color.white);
            TabActive.alignment = TextAnchor.MiddleLeft;
            TabActive.padding = new RectOffset(10, 8, 3, 3);

            Toast = Make(FontBold, 14, Text);
            Toast.alignment = TextAnchor.MiddleCenter;
            Toast.normal.background = tooltipTex;
            Toast.border = new RectOffset(6, 6, 6, 6);
            Tooltip = Make(Font, 12, Text);
            Tooltip.normal.background = tooltipTex;
            Tooltip.border = new RectOffset(6, 6, 6, 6);
            Tooltip.padding = new RectOffset(9, 9, 6, 6);
            Tooltip.wordWrap = true;

            Field = new GUIStyle(GUI.skin.textField);
            Field.font = Font;
            Field.fontSize = 13;
            Field.normal.background = Field.focused.background = Field.hover.background = Field.active.background = fieldTex;
            Field.normal.textColor = Field.focused.textColor = Field.hover.textColor = Text;
            Field.border = new RectOffset(5, 5, 5, 5);
            Field.padding = new RectOffset(8, 8, 5, 5);
            Area = new GUIStyle(Field);
            Area.wordWrap = true;
            Area.alignment = TextAnchor.UpperLeft;
        }

        static Texture2D Solid(Color c)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        /// <summary>Text size and window opacity from the Interface settings (rebuild the theme after changing FontScale).</summary>
        public static float FontScale = 1f, PanelAlpha = 1f;

        static GUIStyle Make(Font font, int size, Color color)
        {
            GUIStyle s = new GUIStyle();
            s.font = font;
            s.fontSize = Mathf.RoundToInt(size * FontScale);
            s.normal.textColor = color;
            s.alignment = TextAnchor.UpperLeft;
            s.clipping = TextClipping.Clip;
            s.richText = true;
            return s;
        }

        GUIStyle MakeButton(Texture2D n, Texture2D h, Texture2D a, Color text)
        {
            GUIStyle s = new GUIStyle();
            s.font = Font;
            s.fontSize = Mathf.RoundToInt(13 * FontScale);
            s.alignment = TextAnchor.MiddleCenter;
            s.normal.background = n;
            s.hover.background = h;
            s.active.background = a;
            s.normal.textColor = text;
            s.hover.textColor = Color.white;
            s.active.textColor = Color.white;
            s.border = new RectOffset(6, 6, 6, 6);
            s.padding = new RectOffset(8, 8, 3, 3);
            s.richText = true;
            s.clipping = TextClipping.Clip;
            return s;
        }

        static void Draw(Rect r, ref GUIStyle style, Texture2D tex, int border)
        {
            if (style == null)
            {
                style = new GUIStyle();
                style.normal.background = tex;
                style.border = new RectOffset(border, border, border, border);
            }
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            if (PanelAlpha < 1f) GUI.color = new Color(old.r, old.g, old.b, old.a * PanelAlpha);
            style.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        /// <summary>Main glass panel with a soft shadow.</summary>
        public void Box(Rect r)
        {
            Draw(new Rect(r.x - 7, r.y - 5, r.width + 14, r.height + 14), ref glowStyle, glowTex, 15);
            Draw(r, ref panelStyle, panelTex, 10);
        }

        /// <summary>Panel with a title bar and an accent stripe.</summary>
        public void Panel(Rect r, string title, Color accent)
        {
            Box(r);
            if (string.IsNullOrEmpty(title)) return;
            Fill(new Rect(r.x + 1, r.y + 8, 3, 22), accent);
            GUI.Label(new Rect(r.x + 14, r.y + 7, r.width - 28, 24), title, H1);
            Fill(new Rect(r.x + 12, r.y + 36, r.width - 24, 1), Line);
        }

        GUIStyle cyberCardStyle;

        public void BoxLight(Rect r)
        {
            if (InCyber) { Draw(r, ref cyberCardStyle, cyberTab, 7); return; }
            Draw(r, ref cardStyle, cardTex, 7);
        }

        public void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public void Bar(Rect r, float value, Color fill)
        {
            Fill(r, new Color(0.02f, 0.035f, 0.05f, 1f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
        }

        /// <summary>Label with a switch on the right.</summary>
        public bool Toggle(Rect r, string label, bool value)
        {
            GUI.Label(new Rect(r.x, r.y + 3, r.width - 50, r.height), label, Label);
            Rect sw = new Rect(r.xMax - 40, r.y + 4, 36, 18);
            Fill(sw, value ? Accent : new Color(0.15f, 0.2f, 0.27f));
            Fill(new Rect(value ? sw.xMax - 16 : sw.x + 2, sw.y + 2, 14, 14), value ? Color.white : Dim);
            if (GUI.Button(r, "", GUIStyle.none)) return !value;
            return value;
        }

        public float Slider(Rect r, float value, float min, float max)
        {
            float t = Mathf.InverseLerp(min, max, value);
            Rect track = new Rect(r.x, r.y + r.height * 0.5f - 3, r.width, 6);
            Fill(track, new Color(0.12f, 0.17f, 0.24f));
            Fill(new Rect(track.x, track.y, track.width * t, track.height), Accent);
            Fill(new Rect(track.x + track.width * t - 5, r.y + r.height * 0.5f - 8, 10, 16), Teal);
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { GUIUtility.hotControl = id; }
            if (GUIUtility.hotControl == id && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.MouseUp))
            {
                value = Mathf.Lerp(min, max, Mathf.Clamp01((e.mousePosition.x - r.x) / r.width));
                if (e.type == EventType.MouseUp) GUIUtility.hotControl = 0;
                e.Use();
            }
            return value;
        }

        public static string Hex(Color c) { return "#" + ColorUtility.ToHtmlStringRGB(c); }
        public static string Colored(string text, Color c) { return "<color=" + Hex(c) + ">" + text + "</color>"; }

        public void Sprite(Rect r, Sprite s)
        {
            if (s == null || Event.current.type != EventType.Repaint) return;
            Texture t = s.texture;
            Rect uv = new Rect(s.rect.x / t.width, s.rect.y / t.height, s.rect.width / t.width, s.rect.height / t.height);
            float aspect = s.rect.width / s.rect.height;
            Rect fit = r;
            if (aspect > 1f) { fit.height = r.width / aspect; fit.y += (r.height - fit.height) * 0.5f; }
            else if (aspect < 1f) { fit.width = r.height * aspect; fit.x += (r.width - fit.width) * 0.5f; }
            GUI.DrawTextureWithTexCoords(fit, t, uv, true);
        }

        public void Texture(Rect r, Texture t)
        {
            if (t != null && Event.current.type == EventType.Repaint) GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
        }
    }
}
