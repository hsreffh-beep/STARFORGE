using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// STARFORGE interface style: deep navy glass panels with rounded corners, a teal accent,
    /// amber warnings and department colours. Uses Windows system fonts (Segoe UI / Bahnschrift) when available.
    /// </summary>
    public partial class UITheme
    {
        // NanoTrasen field-issue instrumentation (Enamel): ivory legends on enamel, amber values, teal for on, red for danger
        public static Color Card = Enamel.Hex(0x262B31, 0.97f);
        public static Color Line = Enamel.Hex(0x3A4148);
        public static Color Teal = Enamel.Hex(0x5DBFA6);
        public static Color Accent = Enamel.Hex(0xC98A2E);
        public static Color Amber = Enamel.Hex(0xF0A63C);
        public static Color Red = Enamel.Hex(0xE05440);
        public static Color Green = Enamel.Hex(0x7CC47F);
        public static Color Text = Enamel.Hex(0xE4DDCB);
        public static Color Dim = Enamel.Hex(0x8E8A80);
        public static Color Gold = Enamel.Hex(0xE8C27A);

        public GUIStyle Title, H1, H2, Label, Small, Dimmed, Right, Center, Button, ButtonPrimary, ButtonDanger, ButtonGhost,
                        Tab, TabActive, Toast, Tooltip, Field, Area;
        public Texture2D White;
        public Font Font, FontBold, FontHead, FontBody;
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
            // the interface font (Settings → Interface → look, UiLook); Bahnschrift has its own semibold cuts
            bool bahn = FontName == "Bahnschrift";
            Font = SystemFont(new[] { FontName, "Bahnschrift", "Segoe UI", "Arial" }, 13) ?? GUI.skin.font;
            FontBold = bahn ? SystemFont(new[] { "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold", "Arial" }, 13) ?? Font : Font;
            FontHead = bahn ? SystemFont(new[] { "Bahnschrift SemiBold SemiConden", "Bahnschrift SemiBold", "Bahnschrift", "Segoe UI Semibold" }, 16) ?? FontBold : Font;
            FontBody = SystemFont(new[] { "Segoe UI", "Arial" }, 13) ?? Font;
            White = Solid(Color.white);
            panelTex = Enamel.Raised(40, 6, true);
            cardTex = Enamel.Raised(20, 3, false);
            buttonTex = Enamel.Plate(20, 3, Color.Lerp(Enamel.Body, Color.white, 0.1f), Color.Lerp(Enamel.Body, Color.white, 0.03f), Enamel.Outline, Color.Lerp(Enamel.Body, Color.white, 0.25f), Enamel.Shade, false, false);
            buttonHover = Enamel.Plate(20, 3, Color.Lerp(Enamel.Body, Color.white, 0.15f), Color.Lerp(Enamel.Body, Color.white, 0.07f), Enamel.Outline, Color.Lerp(Enamel.Body, Color.white, 0.33f), Enamel.Shade, false, false);
            buttonActive = Enamel.SunkLit(20, 3, Teal);
            primaryTex = Enamel.Tinted(20, 3, Amber);
            primaryHover = Enamel.Tinted(20, 3, Color.Lerp(Amber, Color.white, 0.15f));
            dangerTex = Enamel.Tinted(20, 3, Enamel.RedDeep);
            tooltipTex = Enamel.Sunk(20, 3, 0.97f);
            fieldTex = Enamel.Sunk(20, 3);
            ghostHover = Rounded(16, 5, new Color(1f, 1f, 1f, 0.07f), new Color(1f, 1f, 1f, 0.04f), new Color(1f, 1f, 1f, 0f), 0);
            glowTex = Glow();

            Label = Make(Font, 13, Text); Label.wordWrap = true;
            Small = Make(Font, 12, Text); Small.wordWrap = true;
            Dimmed = Make(Font, 12, Dim); Dimmed.wordWrap = true;
            Title = Make(FontHead, 20, Text);
            H1 = Make(FontHead, 16, Text);
            H2 = Make(FontBold, 13, Text);
            Right = Make(Font, 13, Text); Right.alignment = TextAnchor.MiddleRight;
            Center = Make(Font, 13, Text); Center.alignment = TextAnchor.MiddleCenter;

            Button = MakeButton(buttonTex, buttonHover, buttonActive, Text);
            ButtonPrimary = MakeButton(primaryTex, primaryHover, buttonActive, Enamel.Hex(0x1A1408));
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

        /// <summary>The interface font's name (UiLook).</summary>
        public static string FontName = "Bahnschrift";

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
            s.border = new RectOffset(5, 5, 5, 5);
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
            Draw(new Rect(r.x - 5, r.y - 2, r.width + 10, r.height + 10), ref glowStyle, glowTex, 15);
            Draw(r, ref panelStyle, panelTex, 12);
        }

        /// <summary>Panel with a title bar and an accent stripe.</summary>
        public void Panel(Rect r, string title, Color accent)
        {
            Box(r);
            if (string.IsNullOrEmpty(title)) return;
            Fill(new Rect(r.x + 10, r.y + 13, 4, 14), accent);
            GUI.Label(new Rect(r.x + 20, r.y + 8, r.width - 34, 24), title, H1);
            Fill(new Rect(r.x + 10, r.y + 36, r.width - 20, 1), Enamel.Outline);
            Fill(new Rect(r.x + 10, r.y + 37, r.width - 20, 1), Enamel.Hex(0x3A4148));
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
            // a recessed gauge: dark well, the fill, and tick marks every tenth
            Fill(r, Enamel.RecessLow);
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), 1f), Color.Lerp(fill, Color.white, 0.35f));
            if (r.width >= 60f) for (int k = 1; k < 10; k++) Fill(new Rect(r.x + r.width * k / 10f, r.yMax - 2f, 1f, 2f), new Color(0f, 0f, 0f, 0.45f));
        }

        /// <summary>Label with a switch on the right.</summary>
        public bool Toggle(Rect r, string label, bool value)
        {
            GUI.Label(new Rect(r.x, r.y + 3, r.width - 50, r.height), label, Label);
            Rect sw = new Rect(r.xMax - 40, r.y + 4, 36, 18);
            Fill(sw, Enamel.RecessLow);
            Fill(new Rect(sw.x + 1, sw.y + 1, sw.width - 2, sw.height - 2), value ? Enamel.TealDeep : Enamel.Recess);
            Fill(new Rect(value ? sw.xMax - 16 : sw.x + 2, sw.y + 2, 14, 14), value ? Teal : Enamel.Hex(0x4A525C));
            if (GUI.Button(r, "", GUIStyle.none)) return !value;
            return value;
        }

        public float Slider(Rect r, float value, float min, float max)
        {
            float t = Mathf.InverseLerp(min, max, value);
            Rect track = new Rect(r.x, r.y + r.height * 0.5f - 3, r.width, 6);
            Fill(track, Enamel.RecessLow);
            Fill(new Rect(track.x, track.y, track.width * t, track.height), Accent);
            Rect knob = new Rect(track.x + track.width * t - 5, r.y + r.height * 0.5f - 8, 10, 16);
            Fill(knob, Enamel.Outline);
            Fill(new Rect(knob.x + 1, knob.y + 1, knob.width - 2, knob.height - 2), Enamel.Hex(0x9AA2AB));
            Fill(new Rect(knob.x + 1, knob.y + 7, knob.width - 2, 2), Amber);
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
