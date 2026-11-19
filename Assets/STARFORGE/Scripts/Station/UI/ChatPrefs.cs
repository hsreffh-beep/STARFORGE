using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A look for the chat: background, text, accent, font and how the frame is drawn.</summary>
    public class ChatStyle
    {
        public string Name;
        public Color Bg, Bg2, Text, Accent, Muted;
        public int Font;          // ChatPrefs.Fonts index
        public int Frame;         // 0 enamel plate, 1 flat rounded, 2 paper, 3 terminal (scanlines), 4 glass, 5 neon edge
        public int Size = 13;
        public bool Glow;         // the text glows in the accent colour by default

        public ChatStyle(string name, int bg, int bg2, int text, int accent, int muted, int font, int frame, int size = 13, bool glow = false)
        {
            Name = name; Bg = Enamel.Hex(bg); Bg2 = Enamel.Hex(bg2); Text = Enamel.Hex(text); Accent = Enamel.Hex(accent); Muted = Enamel.Hex(muted);
            Font = font; Frame = frame; Size = size; Glow = glow;
        }

        /// <summary>The chat looks (the first is the interface's own enamel look). Department looks follow their colours.</summary>
        public static readonly ChatStyle[] All =
        {
            new ChatStyle("Ретро", 0x262B31, 0x1E2227, 0xE4DDCB, 0xF0A63C, 0x8E8A80, 0, 0),
            new ChatStyle("Классический", 0x202020, 0x202020, 0xABC6EC, 0xFFDD44, 0x7F8C9C, 2, 1),
            new ChatStyle("Уютный", 0x2B211B, 0x211913, 0xEFDCC2, 0xE39B5A, 0x9C8670, 5, 1, 14),
            new ChatStyle("Стекло", 0x16202C, 0x0E141C, 0xEAF2FA, 0x8EC9FF, 0x8A9BB0, 2, 4),
            new ChatStyle("Неон", 0x07060D, 0x0D0718, 0xF3E9FF, 0xFF3FD2, 0x8F7AB0, 2, 5, 13, true),
            new ChatStyle("Компактный", 0x1C1F23, 0x1C1F23, 0xD5D9DE, 0x6FA3D8, 0x7A828C, 2, 1, 11),
            new ChatStyle("Киберпанк", 0x0B1220, 0x060B14, 0xBFE6FF, 0x29E6F2, 0x6C8AA6, 3, 5, 13, true),
            new ChatStyle("Вейпорвейв", 0x2A1446, 0x15233F, 0xFFE6FA, 0xFF71CE, 0xB39BD9, 8, 4),
            new ChatStyle("Факс НТ", 0xE9E4D3, 0xDCD5BF, 0x26231C, 0x1F4E8C, 0x6E6858, 4, 2),
            new ChatStyle("Консоль СБ", 0x0A0505, 0x120707, 0xFF6A5A, 0xFFB03C, 0x9A4A40, 6, 3, 13, true),
            new ChatStyle("КПК", 0x1F2B12, 0x172010, 0xC8E39A, 0x9BD14B, 0x7C9A5A, 6, 3),
            new ChatStyle("Шифровка Синдиката", 0x0B0303, 0x170405, 0xF2C8C8, 0xE0263A, 0x8C5A5E, 3, 5, 13, true),
            new ChatStyle("Мостик", 0x0E1A33, 0x091224, 0xE3EBFF, 0xE6C25A, 0x8090B8, 1, 0),
            new ChatStyle("Инженерия", 0x2A2416, 0x1E1A10, 0xF2E6C8, 0xF2B233, 0x9C8E6A, 0, 0),
            new ChatStyle("Медицина", 0xE8F0F4, 0xD8E4EA, 0x1E2C36, 0x2F8FC9, 0x6A7C88, 2, 2),
            new ChatStyle("Наука", 0x1E1430, 0x150E22, 0xEBE0FF, 0xB58CFF, 0x8E80A8, 2, 4),
            new ChatStyle("Снабжение", 0x2C2117, 0x221910, 0xEEDDC4, 0xD69A52, 0x9A8670, 9, 0),
            new ChatStyle("Служба безопасности", 0x1E0F12, 0x14090B, 0xF3DADA, 0xE05440, 0x9A7476, 0, 0),
            new ChatStyle("Сервис", 0x132219, 0x0D1811, 0xDDF2E2, 0x5FCB86, 0x7E9A86, 2, 1),
        };
    }

    /// <summary>
    /// The chat's settings (the gear on the chat): look, fonts and colours, how speakers are shown, the tabs, the
    /// status effects in text, highlights and the log. Kept in PlayerPrefs as JSON. The design part can be shared as a
    /// code ("Код оформления"); highlights and tabs stay out of it.
    /// </summary>
    [Serializable]
    public class ChatPrefs
    {
        public static readonly string[] Fonts = { "Bahnschrift", "Georgia", "Segoe UI", "Consolas", "Courier New", "Palatino Linotype", "Lucida Console", "Verdana", "Trebuchet MS", "Tahoma", "Arial" };
        public static readonly string[] ColorModes = { "По отделу", "По профессии", "Без цвета" };
        public static readonly string[] HeadModes = { "Нет", "Звезда", "Жирный", "Цвет командования" };
        /// <summary>The chat tabs; the last one only for whoever runs the game (the host is the admin).</summary>
        public static readonly string[] Tabs = { "Все", "Рация", "Рядом", "Объявления", "Система", "Эмоуты", "Админ" };

        // the design (in the code)
        public int style;
        public int font = -1;            // -1: the style's font
        public int fontSize = 13;
        public float lineHeight = 1.15f;
        public bool animMessages = true;
        public float animSpeed = 1f;
        public bool animBg = true;
        public int glow = -1;            // -1: as the style, 0 off, 1 on
        public string bg = "", text = "", accent = "";   // "" — the style's
        public int padding = 2;
        public int weight = 400;         // 400 regular, 700 bold (IMGUI draws no weights in between)
        public float letter;             // extra letter spacing, px
        public int radius = 8;
        public bool bigAnnouncements = true;
        public bool radioJobs = true;
        public bool jobIcon = true;
        public int colorMode;
        public int heads = 1;
        public string[] deptColors = new string[0];   // "department=#rrggbb"
        public bool[] effects = DefaultEffects();
        // personal (not in the code)
        public int limit = 200;
        public string highlight = "";
        public string highlightColor = "#FFDD44";
        public bool markNew = true;
        public bool timestamps = true;
        public bool[] tabs = DefaultTabs();

        static bool[] DefaultEffects() { bool[] e = new bool[StationSim.SpeechEffects.Length]; for (int i = 0; i < e.Length; i++) e[i] = true; return e; }
        static bool[] DefaultTabs() { bool[] t = new bool[Tabs.Length]; for (int i = 0; i < t.Length; i++) t[i] = i != 4 && i != 5; return t; }

        public ChatStyle Style { get { return ChatStyle.All[Mathf.Clamp(style, 0, ChatStyle.All.Length - 1)]; } }
        public Color Bg { get { return Pick(bg, Style.Bg); } }
        public Color Text { get { return Pick(text, Style.Text); } }
        public Color Accent { get { return Pick(accent, Style.Accent); } }
        public bool Glow { get { return glow < 0 ? Style.Glow : glow == 1; } }
        public int FontIndex { get { return font >= 0 ? font : Style.Font; } }

        public bool EffectOn(string id)
        {
            int i = Array.IndexOf(StationSim.SpeechEffects, id);
            return i >= 0 && effects != null && i < effects.Length && effects[i];
        }

        public bool TabOn(int i) { return tabs != null && i < tabs.Length && tabs[i]; }

        static Color Pick(string hex, Color def)
        {
            Color c;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c)) return c;
            return def;
        }

        /// <summary>A department's chat colour: the player's own if set, else the department's.</summary>
        public Color DeptColor(string dept, Color def)
        {
            if (string.IsNullOrEmpty(dept) || deptColors == null) return def;
            foreach (string kv in deptColors)
            {
                int eq = kv.IndexOf('=');
                if (eq > 0 && kv.Substring(0, eq) == dept) return Pick(kv.Substring(eq + 1), def);
            }
            return def;
        }

        public void SetDeptColor(string dept, string hex)
        {
            List<string> l = new List<string>(deptColors ?? new string[0]);
            l.RemoveAll(kv => kv.StartsWith(dept + "="));
            if (!string.IsNullOrEmpty(hex)) l.Add(dept + "=" + hex);
            deptColors = l.ToArray();
        }

        // ------------------------------------------------------------ saving and the design code

        const string Key = "sf.chatprefs";
        static ChatPrefs current;
        public static ChatPrefs Current { get { return current ?? (current = Load()); } }

        static ChatPrefs Load()
        {
            ChatPrefs p = null;
            try { string j = PlayerPrefs.GetString(Key, ""); if (j.Length > 0) p = JsonUtility.FromJson<ChatPrefs>(j); } catch (Exception) { p = null; }
            if (p == null) p = new ChatPrefs();
            p.Fix();
            return p;
        }

        void Fix()
        {
            if (effects == null || effects.Length != StationSim.SpeechEffects.Length)
            {
                bool[] e = DefaultEffects();
                if (effects != null) for (int i = 0; i < Mathf.Min(e.Length, effects.Length); i++) e[i] = effects[i];
                effects = e;
            }
            if (tabs == null || tabs.Length != Tabs.Length) tabs = DefaultTabs();
            tabs[0] = true;   // "Все" always stays
            style = Mathf.Clamp(style, 0, ChatStyle.All.Length - 1);
            fontSize = Mathf.Clamp(fontSize, 9, 24);
            limit = Mathf.Clamp(limit, 20, RadioSystem.MaxLog);
            if (deptColors == null) deptColors = new string[0];
        }

        /// <summary>Demos and tests change the look without touching the player's saved settings.</summary>
        public static bool NoSave;

        public void Save() { Fix(); if (NoSave) return; PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }

        public void ResetDesign()
        {
            ChatPrefs d = new ChatPrefs();
            ApplyDesign(d);
        }

        [Serializable]
        class Design
        {
            public int style, font, fontSize, glow, padding, weight, radius, colorMode, heads;
            public float lineHeight, animSpeed, letter;
            public bool animMessages, animBg, bigAnnouncements, radioJobs, jobIcon;
            public string bg, text, accent;
            public string[] deptColors;
            public bool[] effects;
        }

        void ApplyDesign(ChatPrefs d)
        {
            style = d.style; font = d.font; fontSize = d.fontSize; lineHeight = d.lineHeight; animMessages = d.animMessages; animSpeed = d.animSpeed;
            animBg = d.animBg; glow = d.glow; bg = d.bg; text = d.text; accent = d.accent; padding = d.padding; weight = d.weight; letter = d.letter;
            radius = d.radius; bigAnnouncements = d.bigAnnouncements; radioJobs = d.radioJobs; jobIcon = d.jobIcon; colorMode = d.colorMode; heads = d.heads;
            deptColors = d.deptColors; effects = d.effects;
            Fix();
        }

        /// <summary>The design as a short code to share: the look, font, colours, animations, text styles, channels,
        /// effects and how jobs show on the radio. Highlights and tabs stay out.</summary>
        public string ExportCode()
        {
            Design d = new Design
            {
                style = style, font = font, fontSize = fontSize, glow = glow, padding = padding, weight = weight, radius = radius, colorMode = colorMode, heads = heads,
                lineHeight = lineHeight, animSpeed = animSpeed, letter = letter, animMessages = animMessages, animBg = animBg, bigAnnouncements = bigAnnouncements,
                radioJobs = radioJobs, jobIcon = jobIcon, bg = bg, text = text, accent = accent, deptColors = deptColors, effects = effects,
            };
            return "SFCHAT1:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(d)));
        }

        /// <summary>Takes a design code; false if it is not one.</summary>
        public bool ImportCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            code = code.Trim();
            if (!code.StartsWith("SFCHAT1:")) return false;
            try
            {
                Design d = JsonUtility.FromJson<Design>(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(code.Substring(8))));
                if (d == null) return false;
                ChatPrefs p = new ChatPrefs
                {
                    style = d.style, font = d.font, fontSize = d.fontSize, glow = d.glow, padding = d.padding, weight = d.weight, radius = d.radius, colorMode = d.colorMode,
                    heads = d.heads, lineHeight = d.lineHeight, animSpeed = d.animSpeed, letter = d.letter, animMessages = d.animMessages, animBg = d.animBg,
                    bigAnnouncements = d.bigAnnouncements, radioJobs = d.radioJobs, jobIcon = d.jobIcon, bg = d.bg ?? "", text = d.text ?? "", accent = d.accent ?? "",
                    deptColors = d.deptColors ?? new string[0], effects = d.effects,
                };
                ApplyDesign(p);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
