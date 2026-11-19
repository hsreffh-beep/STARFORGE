using System;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The interface's look as the player picks it in Settings → Interface: one of the ready looks or their own
    /// ("Свой"): the plates' colour, text, muted text, accent, "on" and danger colours, the font, and a tone (cooler
    /// or warmer plates) with a brightness. Applying it repaints the enamel palette (Enamel), the theme's colours and
    /// fonts (UITheme) and drops every cached plate texture, so the whole interface redraws in it. Kept in PlayerPrefs.
    /// </summary>
    [Serializable]
    public class UiLook
    {
        public string name = "Ретро";
        public string body = "#262B31", text = "#E4DDCB", muted = "#8E8A80", accent = "#F0A63C", ok = "#5DBFA6", danger = "#E05440";
        public string font = "Bahnschrift";
        public float tone;        // -1 cooler (blue) .. 1 warmer (amber), on the plates
        public float brightness;  // -1 .. 1, the plates darker or lighter

        public static readonly string[] Fonts = { "Bahnschrift", "Segoe UI", "Consolas", "Georgia", "Palatino Linotype", "Lucida Console", "Verdana", "Trebuchet MS", "Tahoma", "Courier New", "Arial" };

        static UiLook P(string n, string body, string text, string muted, string accent, string ok, string danger, string font)
        {
            return new UiLook { name = n, body = body, text = text, muted = muted, accent = accent, ok = ok, danger = danger, font = font };
        }

        /// <summary>The ready looks; "Свой" is the player's own and starts as a copy of whatever was on.</summary>
        public static readonly UiLook[] Presets =
        {
            P("Ретро", "#262B31", "#E4DDCB", "#8E8A80", "#F0A63C", "#5DBFA6", "#E05440", "Bahnschrift"),
            P("Классический", "#2B2B2B", "#ABC6EC", "#7F8C9C", "#FFDD44", "#6FA3D8", "#E05440", "Segoe UI"),
            P("Киберпанк", "#0E1626", "#BFE6FF", "#6C8AA6", "#29E6F2", "#7CFFB2", "#FF3F7A", "Consolas"),
            P("Неон", "#140F22", "#F3E9FF", "#8F7AB0", "#FF3FD2", "#3FE7FF", "#FF4466", "Trebuchet MS"),
            P("Мостик", "#14213D", "#E3EBFF", "#8090B8", "#E6C25A", "#6FD0B0", "#E05440", "Georgia"),
            P("Уютный", "#2E241D", "#EFDCC2", "#9C8670", "#E39B5A", "#8FBF7A", "#D9573F", "Palatino Linotype"),
            P("Синдикат", "#1A0B0D", "#F2C8C8", "#8C5A5E", "#E0263A", "#C9A227", "#FF5A3C", "Lucida Console"),
            P("КПК", "#1F2B12", "#C8E39A", "#7C9A5A", "#9BD14B", "#5FCB86", "#E05440", "Lucida Console"),
            P("Стекло", "#1C2836", "#EAF2FA", "#8A9BB0", "#8EC9FF", "#6FE0C0", "#FF6B6B", "Segoe UI"),
        };
        public const string CustomName = "Свой";

        public UiLook Copy() { return (UiLook)MemberwiseClone(); }

        // ------------------------------------------------------------ the current look

        const string Key = "sf.uilook";
        static UiLook current;
        /// <summary>Bumped on every apply: whoever caches textures or styles rebuilds when it changes.</summary>
        public static int Version;

        public static UiLook Current
        {
            get
            {
                if (current != null) return current;
                try { string j = PlayerPrefs.GetString(Key, ""); if (j.Length > 0) current = JsonUtility.FromJson<UiLook>(j); } catch (Exception) { current = null; }
                if (current == null) current = Presets[0].Copy();
                return current;
            }
        }

        /// <summary>Demos and tests switch the look without saving it.</summary>
        public static bool NoSave;

        public static void Set(UiLook look, bool save)
        {
            current = look.Copy();
            current.Apply();
            if (save && !NoSave) { PlayerPrefs.SetString(Key, JsonUtility.ToJson(current)); PlayerPrefs.Save(); }
        }

        static Color C(string hex, Color def) { Color c; return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c) ? c : def; }

        /// <summary>The plate colour after tone and brightness.</summary>
        public Color BodyColor
        {
            get
            {
                Color b = C(body, Enamel.Hex(0x262B31));
                Color tint = tone >= 0f ? new Color(0.36f, 0.26f, 0.16f) : new Color(0.14f, 0.2f, 0.32f);
                b = Color.Lerp(b, tint, Mathf.Abs(tone) * 0.35f);
                b = brightness >= 0f ? Color.Lerp(b, Color.white, brightness * 0.25f) : Color.Lerp(b, Color.black, -brightness * 0.5f);
                b.a = 1f;
                return b;
            }
        }

        static Color Mul(Color c, float k) { return new Color(c.r * k, c.g * k, c.b * k, 1f); }

        /// <summary>Repaints the palette and drops cached plates; the UI rebuilds its theme on the next frame.</summary>
        public void Apply()
        {
            Color b = BodyColor, acc = C(accent, Enamel.Amber), okc = C(ok, Enamel.Teal), dan = C(danger, Enamel.Red);
            Enamel.Body = b;
            Enamel.BodyLow = Mul(b, 0.82f);
            Enamel.Bevel = Color.Lerp(b, Color.white, 0.18f);
            Enamel.Shade = Mul(b, 0.55f);
            Enamel.Outline = Mul(b, 0.3f);
            Enamel.Recess = Mul(b, 0.65f);
            Enamel.RecessLow = Mul(b, 0.48f);
            Enamel.Ivory = C(text, Enamel.Ivory);
            Enamel.Muted = C(muted, Enamel.Muted);
            Enamel.Amber = acc; Enamel.AmberDeep = Mul(acc, 0.75f);
            Enamel.Teal = okc; Enamel.TealDeep = Mul(okc, 0.5f);
            Enamel.Red = dan; Enamel.RedDeep = Mul(dan, 0.6f);
            UITheme.Card = new Color(b.r, b.g, b.b, 0.97f);
            UITheme.Line = Color.Lerp(b, Color.white, 0.1f);
            UITheme.Teal = okc;
            UITheme.Accent = Mul(acc, 0.85f);
            UITheme.Amber = acc;
            UITheme.Red = dan;
            UITheme.Text = Enamel.Ivory;
            UITheme.Dim = Enamel.Muted;
            UITheme.Gold = Color.Lerp(acc, Color.white, 0.3f);
            UITheme.FontName = string.IsNullOrEmpty(font) ? "Bahnschrift" : font;
            UIKit.ClearCache();
            Version++;
        }
    }
}
