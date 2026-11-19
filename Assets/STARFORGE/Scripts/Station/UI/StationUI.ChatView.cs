using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The chat as the player set it up (ChatPrefs): the look, fonts and colours, how speakers show, announcements as
    /// big cards, the speaker's state in the text, the tabs, the "new messages" mark, and the settings window.
    /// </summary>
    public partial class StationUI
    {
        ChatPrefs CP { get { return ChatPrefs.Current; } }

        /// <summary>Demo: a chat look, and the settings window on a section (-1 closed).</summary>
        public void DemoChat(int style, int settingsTab)
        {
            ChatPrefs.NoSave = true;
            CP.style = style; CP.bg = CP.text = CP.accent = ""; CP.glow = -1;
            ChatPrefsChanged();
            chatSettingsOpen = settingsTab >= 0;
            if (settingsTab >= 0) chatSetTab = settingsTab;
        }

        bool chatSettingsOpen;
        int chatSetTab;
        Vector2 chatSetScroll;
        string chatCodeField = "";
        string chatCodeNote = "";
        ChatMessage chatLastSeen;          // the newest message when the player last opened the chat line
        ChatMessage chatClearedAt;         // "clear": messages up to this one are not shown
        readonly Dictionary<ChatMessage, float> chatArrived = new Dictionary<ChatMessage, float>();
        float chatPrefsDirtyAt = -1f;

        // ------------------------------------------------------------ fonts and styles

        readonly Dictionary<string, Font> chatFonts = new Dictionary<string, Font>();
        readonly Dictionary<string, GUIStyle> chatStyles = new Dictionary<string, GUIStyle>();

        Font ChatFont(int index, int size)
        {
            index = Mathf.Clamp(index, 0, ChatPrefs.Fonts.Length - 1);
            string key = index + ":" + size;
            Font f;
            if (chatFonts.TryGetValue(key, out f) && f != null) return f;
            try { f = Font.CreateDynamicFontFromOSFont(new[] { ChatPrefs.Fonts[index], "Segoe UI", "Arial" }, size); } catch (System.Exception) { f = null; }
            if (f == null) f = theme.Small.font;
            chatFonts[key] = f;
            return f;
        }

        /// <summary>A chat text style: the player's font, size, weight and line height.</summary>
        GUIStyle ChatText(int sizeAdd, bool bold, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            ChatPrefs p = CP;
            int size = Mathf.Max(8, (p.fontSize > 0 ? p.fontSize : p.Style.Size) + sizeAdd);
            bool b = bold || p.weight >= 600;
            string key = p.FontIndex + ":" + size + ":" + b + ":" + anchor + ":" + p.lineHeight.ToString("0.00");
            GUIStyle s;
            if (chatStyles.TryGetValue(key, out s)) return s;
            s = new GUIStyle(theme.Small);
            s.font = ChatFont(p.FontIndex, size);
            s.fontSize = size;
            s.fontStyle = b ? FontStyle.Bold : FontStyle.Normal;
            s.wordWrap = true;
            s.richText = true;
            s.alignment = anchor;
            s.clipping = TextClipping.Overflow;
            s.padding = new RectOffset(0, 0, Mathf.RoundToInt(size * (p.lineHeight - 1f) * 0.5f), Mathf.RoundToInt(size * (p.lineHeight - 1f) * 0.5f));
            s.normal.textColor = p.Text;
            chatStyles[key] = s;
            return s;
        }

        void ChatPrefsChanged()
        {
            chatStyles.Clear();
            chatBgCache.Clear();
            chatPrefsDirtyAt = Time.unscaledTime;
        }

        // ------------------------------------------------------------ the frame

        readonly Dictionary<string, GUIStyle> chatBgCache = new Dictionary<string, GUIStyle>();

        /// <summary>The chat's background in the chosen look (the enamel plate for the first look with its own colours).</summary>
        void DrawChatBackground(Rect box)
        {
            ChatPrefs p = CP;
            ChatStyle st = p.Style;
            if (p.style == 0 && string.IsNullOrEmpty(p.bg)) { UIKit.Panel9(box); return; }
            Color bg = p.Bg, bg2 = string.IsNullOrEmpty(p.bg) ? st.Bg2 : Color.Lerp(p.Bg, Color.black, 0.25f), acc = p.Accent;
            int rad = Mathf.Clamp(p.radius, 0, 20);
            string key = ColorUtility.ToHtmlStringRGBA(bg) + ColorUtility.ToHtmlStringRGBA(bg2) + ColorUtility.ToHtmlStringRGBA(acc) + st.Frame + ":" + rad;
            GUIStyle gs;
            if (!chatBgCache.TryGetValue(key, out gs))
            {
                gs = new GUIStyle();
                gs.normal.background = ChatPanelTexture(bg, bg2, acc, st.Frame, rad);
                int b = rad + 3;
                gs.border = new RectOffset(b, b, b, b);
                chatBgCache[key] = gs;
            }
            if (Event.current.type == EventType.Repaint) gs.Draw(box, false, false, false, false);
            if (!p.animBg) return;
            // a slow living background: a scan bar on terminals, a soft band of light on the rest
            GUI.BeginGroup(new Rect(box.x + 2, box.y + 2, box.width - 4, box.height - 4));
            float t = Time.unscaledTime;
            if (st.Frame == 3)
            {
                float y = Mathf.Repeat(t * 28f, box.height + 40f) - 20f;
                theme.Fill(new Rect(0, y, box.width, 14f), new Color(acc.r, acc.g, acc.b, 0.05f));
                for (float sy = 0; sy < box.height; sy += 3f) theme.Fill(new Rect(0, sy, box.width, 1f), new Color(0f, 0f, 0f, 0.18f));
            }
            else
            {
                float x = Mathf.Repeat(t * 22f, box.width + 300f) - 150f;
                for (int k = 0; k < 12; k++)
                {
                    float a = 0.035f * Mathf.Sin(k / 11f * Mathf.PI);
                    theme.Fill(new Rect(x + k * 10f, 0, 10f, box.height), new Color(acc.r, acc.g, acc.b, a));
                }
            }
            GUI.EndGroup();
        }

        static Texture2D ChatPanelTexture(Color bg, Color bg2, Color acc, int frame, int rad)
        {
            int n = rad * 2 + 10;
            int w = n, h = Mathf.Max(n, 24);
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            float alpha = frame == 4 ? 0.78f : frame == 2 ? 1f : 0.96f;
            Color edge = frame == 5 ? acc : frame == 2 ? Color.Lerp(bg, Color.black, 0.35f) : Color.Lerp(bg, acc, 0.35f);
            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // distance inside a rounded rectangle
                    float cx = Mathf.Clamp(x + 0.5f, rad, w - rad), cy = Mathf.Clamp(y + 0.5f, rad, h - rad);
                    float d = rad - Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    if (rad == 0) d = Mathf.Min(Mathf.Min(x + 0.5f, w - x - 0.5f), Mathf.Min(y + 0.5f, h - y - 0.5f));
                    float inside = Mathf.Clamp01(d + 0.5f);
                    float v = 1f - y / (float)(h - 1);   // textures go up: row 0 is the bottom
                    Color c = Color.Lerp(bg, bg2, v);
                    c.a = alpha;
                    if (d < 1.5f) { c = edge; c.a = frame == 5 ? 0.95f : 0.8f; }
                    else if (frame == 4 && y > h - rad - 3 && d < 3f) c = Color.Lerp(c, Color.white, 0.25f);   // glass: a lit top edge
                    c.a *= inside;
                    px[x + y * w] = c;
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------ which messages

        public bool ChatAdmin { get { return game.NetRole != NetRole.Client; } }

        /// <summary>The tabs the player keeps (the admin tab only for whoever runs the game).</summary>
        List<int> VisibleChatTabs()
        {
            List<int> l = new List<int>();
            for (int i = 0; i < ChatPrefs.Tabs.Length; i++)
            {
                if (i == ChatPrefs.Tabs.Length - 1 && !ChatAdmin) continue;
                if (i == 0 || CP.TabOn(i)) l.Add(i);
            }
            return l;
        }

        bool ChatTabShows(ChatMessage m, int tab)
        {
            switch (tab)
            {
                case 1: return !m.Local && !m.System;
                case 2: return m.Local;
                case 3: return m.System && m.Channel == "Объявление";
                case 4: return m.System && m.Channel != "Объявление";
                case 5: return m.Local && m.Verb == "";
                default: return true;
            }
        }

        /// <summary>The messages this player sees in this tab, oldest first, at most the chat's limit.</summary>
        List<ChatMessage> ChatShown(StationSim sim, int tab)
        {
            List<ChatMessage> l = new List<ChatMessage>();
            List<ChatMessage> log = sim.Radio.Log;
            int start = 0;
            if (chatClearedAt != null) { int ci = log.IndexOf(chatClearedAt); if (ci >= 0) start = ci + 1; }
            bool admin = tab == ChatPrefs.Tabs.Length - 1;
            for (int i = start; i < log.Count; i++)
            {
                ChatMessage m = log[i];
                if (!admin)
                {
                    if (m.ForCrew != 0 && sim.Player != null && m.ForCrew != sim.Player.Id) continue;
                    if (m.Local && m.HasOrigin && sim.Player != null)
                    {
                        float dist = Vector2.Distance(sim.Player.Position, m.Origin);
                        if (dist > Mathf.Max(0f, m.HearingRange) || !FogOfWar.Visible(m.Origin)) continue;
                    }
                    if (!m.Local && !m.System && !RadioHeard(sim, m)) continue;
                    if (m.Local && !m.System && m.Verb != "" && sim.Player != null && m.SpeakerId != sim.Player.Id && sim.IsDeaf(sim.Player)) continue;
                }
                if (!ChatTabShows(m, tab)) continue;
                l.Add(m);
            }
            int lim = CP.limit;
            if (l.Count > lim) l.RemoveRange(0, l.Count - lim);
            return l;
        }

        // ------------------------------------------------------------ one message

        static string DeptOfChannel(string channel)
        {
            if (channel == "Общий") return "civilian";
            foreach (DepartmentInfo d in CrewCatalog.Departments) if (d.Channel == channel) return d.Id;
            return null;
        }

        string HighlightWords(string text, out bool hit)
        {
            hit = false;
            string hl = CP.highlight;
            if (string.IsNullOrEmpty(hl) || string.IsNullOrEmpty(text)) return text;
            Color hc;
            if (!ColorUtility.TryParseHtmlString(CP.highlightColor, out hc)) hc = Enamel.Amber;
            foreach (string raw in hl.Split(','))
            {
                string w = raw.Trim();
                if (w.Length < 2) continue;
                int at = text.IndexOf(w, System.StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                hit = true;
                text = text.Substring(0, at) + "<b>" + UITheme.Colored(text.Substring(at, w.Length), hc) + "</b>" + text.Substring(at + w.Length);
            }
            return text;
        }

        /// <summary>Extra letter spacing: hair spaces between letters, outside rich-text tags.</summary>
        string Spaced(string s, float px, int size)
        {
            int n = Mathf.RoundToInt(px / Mathf.Max(1f, size * 0.12f));
            if (n <= 0 || string.IsNullOrEmpty(s)) return s;
            string pad = new string(' ', n);
            StringBuilder b = new StringBuilder(s.Length * (n + 1));
            bool tag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '<') tag = true;
                b.Append(c);
                if (c == '>') { tag = false; continue; }
                if (!tag && c != ' ' && i + 1 < s.Length && s[i + 1] != '<' && s[i + 1] != ' ') b.Append(pad);
            }
            return b.ToString();
        }

        /// <summary>The words in the speaker's state (the setting off: as said).</summary>
        string EffectText(ChatMessage m, string body, out Vector2 shake, out float sway)
        {
            shake = Vector2.zero;
            sway = 0f;
            if (string.IsNullOrEmpty(m.Effect) || !CP.EffectOn(m.Effect) || string.IsNullOrEmpty(body)) return body;
            float t = Time.unscaledTime;
            int seed = (m.Time ?? "").GetHashCode() ^ body.GetHashCode();
            System.Random r = new System.Random(seed);
            switch (m.Effect)
            {
                case "tremor":
                case "cold":
                    {
                        // a stammer on the first letter of a few words, and the line trembles
                        StringBuilder b = new StringBuilder();
                        string[] words = body.Split(' ');
                        for (int i = 0; i < words.Length; i++)
                        {
                            string w = words[i];
                            if (w.Length > 1 && char.IsLetter(w[0]) && (i == 0 || r.NextDouble() < 0.35)) w = w[0] + "-" + char.ToLower(w[0]) + w.Substring(1);
                            if (i > 0) b.Append(' ');
                            b.Append(w);
                        }
                        float k = m.Effect == "cold" ? 0.8f : 1.2f;
                        shake = new Vector2(Mathf.Sin(t * 61f + seed) * k, Mathf.Sin(t * 47f) * 0.4f);
                        string s = b.ToString();
                        return m.Effect == "cold" ? UITheme.Colored(s, new Color(0.7f, 0.86f, 1f)) : s;
                    }
                case "shout":
                    {
                        float age = chatArrived.ContainsKey(m) ? t - chatArrived[m] : 9f;
                        float k = age < 0.8f ? 2.5f * (1f - age / 0.8f) + 0.4f : 0.35f;
                        shake = new Vector2((Mathf.PerlinNoise(t * 30f, seed * 0.001f) - 0.5f) * 2f * k, (Mathf.PerlinNoise(seed * 0.001f, t * 30f) - 0.5f) * 2f * k);
                        return "<b>" + body + "</b>";
                    }
                case "drunk":
                    sway = Mathf.Sin(t * 1.7f + seed * 0.01f) * 2.2f;
                    shake = new Vector2(Mathf.Sin(t * 1.3f) * 3f, 0f);
                    return UITheme.Colored(body, new Color(1f, 0.86f, 0.62f));
                case "suffocate":
                    {
                        // each word paler than the last, and a trailing breath
                        string[] words = body.TrimEnd('.', '…').Split(' ');
                        StringBuilder b = new StringBuilder();
                        for (int i = 0; i < words.Length; i++)
                        {
                            float a = Mathf.Lerp(1f, 0.35f, words.Length <= 1 ? 0f : i / (float)(words.Length - 1));
                            if (i > 0) b.Append(' ');
                            b.Append(UITheme.Colored(words[i], new Color(0.82f, 0.86f, 0.92f, a)));
                        }
                        b.Append(UITheme.Colored("...", new Color(0.82f, 0.86f, 0.92f, 0.3f + 0.2f * Mathf.Sin(t * 3f))));
                        return "<i>" + b + "</i>";
                    }
                case "muffle":
                    {
                        StringBuilder b = new StringBuilder();
                        foreach (char c in body) b.Append(char.IsLetter(c) && r.NextDouble() < 0.3 ? (r.NextDouble() < 0.5 ? 'м' : 'ф') : c);
                        return "<i>" + UITheme.Colored("Ммф, " + b, new Color(0.7f, 0.7f, 0.72f)) + "</i>";
                    }
                case "static":
                    {
                        // letters lost to static, a different few every moment
                        System.Random fr = new System.Random(seed ^ Mathf.FloorToInt(t * 7f));
                        StringBuilder b = new StringBuilder("...");
                        foreach (char c in body) b.Append(char.IsLetter(c) && fr.NextDouble() < 0.18 ? '·' : c);
                        b.Append("...");
                        return UITheme.Colored(b.ToString(), new Color(0.72f, 0.82f, 0.78f));
                    }
                case "halluc":
                    {
                        // the words drift through sickly colours
                        string[] words = body.Split(' ');
                        StringBuilder b = new StringBuilder();
                        for (int i = 0; i < words.Length; i++)
                        {
                            float h = Mathf.Repeat(0.28f + 0.12f * Mathf.Sin(t * 0.9f + i * 1.3f), 1f);
                            if (i > 0) b.Append(' ');
                            b.Append(UITheme.Colored(words[i], Color.HSVToRGB(h, 0.45f, 0.95f)));
                        }
                        shake = new Vector2(Mathf.Sin(t * 0.7f) * 2f, Mathf.Sin(t * 0.5f) * 1f);
                        return b.ToString();
                    }
                case "drugs":
                    {
                        // a rainbow wave through the letters
                        StringBuilder b = new StringBuilder();
                        for (int i = 0; i < body.Length; i++)
                        {
                            char c = body[i];
                            if (c == ' ') { b.Append(' '); continue; }
                            b.Append(UITheme.Colored(c.ToString(), Color.HSVToRGB(Mathf.Repeat(t * 0.35f + i * 0.045f, 1f), 0.55f, 1f)));
                        }
                        return b.ToString();
                    }
                case "dizzy":
                    sway = Mathf.Sin(t * 2.4f) * 1.6f;
                    shake = new Vector2(Mathf.Sin(t * 2.4f) * 2.5f, Mathf.Cos(t * 2.4f) * 1.2f);
                    return body;
            }
            return body;
        }

        /// <summary>One chat line as rich text, in the player's colours.</summary>
        string ChatLineText(StationSim sim, ChatMessage m, float localDistance, out Vector2 shake, out float sway, out bool hit)
        {
            ChatPrefs p = CP;
            string body = m.Local && m.HasOrigin && sim != null && sim.Player != null ? LocalChatText(sim, m, localDistance) : (m.Text ?? "");
            body = EffectText(m, body, out shake, out sway);
            body = HighlightWords(body, out hit);
            Color text = p.Text;
            string dept = m.Local ? m.Department : DeptOfChannel(m.Channel);
            Color line = p.colorMode == 2 ? text : p.DeptColor(dept, m.Color);
            if (m.Local && !m.System) line = p.colorMode == 2 ? text : Color.Lerp(text, m.Color, 0.5f);
            string name = m.Speaker ?? "";
            Color nameCol = line;
            if (p.colorMode == 1 && !string.IsNullOrEmpty(m.JobColor)) { Color jc; if (ColorUtility.TryParseHtmlString(m.JobColor, out jc)) nameCol = jc; }
            string mark = "";
            if (m.Head)
            {
                if (p.heads == 1) mark = UITheme.Colored("★", Enamel.Amber) + " ";
                else if (p.heads == 3) nameCol = p.DeptColor("command", CrewCatalog.Department("command").Color);
            }
            string icon = "";
            if (p.jobIcon && !m.System && !string.IsNullOrEmpty(m.Department))
                icon = UITheme.Colored("◆", p.DeptColor(m.Department, CrewCatalog.Department(m.Department).Color)) + " ";
            string who = icon + mark + "<b>" + UITheme.Colored(name, nameCol) + "</b>";
            if (m.Head && p.heads == 2) who = "<b>" + who + "</b>";
            string s;
            if (m.System) s = UITheme.Colored((string.IsNullOrEmpty(m.Channel) ? "" : "[" + m.Channel + "] ") + body, p.colorMode == 2 ? text : m.Color);
            else if (m.Local && m.Verb == "") s = "<i>" + who + " " + UITheme.Colored(body, line) + "</i>";
            else if (m.Local) s = who + " " + UITheme.Colored((m.Verb ?? "говорит") + ", ", line) + LanguageMark(m) + UITheme.Colored("«", line) + body + UITheme.Colored("»", line);
            else s = UITheme.Colored("[" + m.Channel + "] ", line) + who + (p.radioJobs && !string.IsNullOrEmpty(m.Job) ? UITheme.Colored(" (" + m.Job + ")", Color.Lerp(line, p.Style.Muted, 0.5f)) : "") + UITheme.Colored(": ", line) + LanguageMark(m) + UITheme.Colored(body, line);
            if (p.timestamps) s = UITheme.Colored(m.Time + " ", p.Style.Muted) + s;
            return Spaced(s, p.letter, p.fontSize);
        }

        // ------------------------------------------------------------ announcements as cards

        class ChatCard { public string Tag, Title, Sub, Body; public Color Color; }

        /// <summary>What kind of announcement it is, for its card: a CentCom message, an alarm, the threat level,
        /// supply, the engine, the shuttle, or the station's own.</summary>
        static ChatCard CardOf(ChatMessage m)
        {
            string t = m.Text ?? "";
            ChatCard c = new ChatCard { Tag = "Станция", Title = "Объявление станции", Sub = "Система оповещения " + (m.Speaker ?? ""), Body = t, Color = Enamel.Amber };
            if (t.StartsWith("ВНИМАНИЕ:"))
            {
                string rest = t.Substring(9).Trim();
                int dot = rest.IndexOf('.');
                string head = dot > 0 ? rest.Substring(0, dot) : rest;
                c.Tag = "Тревога"; c.Color = Enamel.Red;
                c.Title = Capital(StationUI.Sentence(head));
                c.Body = dot > 0 ? rest.Substring(dot + 1).Trim() : "";
                c.Sub = "Экстренное оповещение";
            }
            else if (t.Contains("ЦентКом"))
            {
                c.Tag = "ЦентКом"; c.Color = Enamel.Hex(0x8FD18F);
                c.Title = "Центральное Командование объявляет";
                c.Sub = "Служба связи Нанотрейзен";
                foreach (string pre in new[] { "ЦентКом:", "ЦентКом —", "ЦентКом -" }) if (c.Body.StartsWith(pre)) c.Body = Capital(c.Body.Substring(pre.Length).Trim());
            }
            else if (t.StartsWith("Код угрозы"))
            {
                int dot = t.IndexOf('.');
                c.Tag = "Код угрозы";
                c.Title = Capital(StationUI.Sentence(dot > 0 ? t.Substring(0, dot) : t));
                c.Body = dot > 0 ? t.Substring(dot + 1).Trim() : "";
                c.Color = t.Contains("КРАСН") ? Enamel.Red : t.Contains("СИН") ? Enamel.Hex(0x6FA3D8) : t.Contains("ДЕЛЬТ") ? Enamel.Hex(0xFF5577) : Enamel.Hex(0x7CC47F);
                c.Sub = "Служба безопасности";
            }
            else if (t.StartsWith("Карго:"))
            {
                c.Tag = "Снабжение"; c.Title = "Отдел снабжения"; c.Body = t.Substring(6).Trim(); c.Color = Enamel.Hex(0xD69A52); c.Sub = "Склад и шаттл снабжения";
            }
            else if (t.StartsWith("Двигатель:"))
            {
                c.Tag = "Инженерия"; c.Title = "Двигатель станции"; c.Body = t.Substring(10).Trim(); c.Color = Enamel.Hex(0xF2B233); c.Sub = "Инженерный отдел";
            }
            else if (t.Contains("шаттл"))
            {
                int dot = t.IndexOf('.');
                c.Tag = "Эвакуация"; c.Color = Enamel.Hex(0x6FA3D8);
                c.Title = dot > 0 ? t.Substring(0, dot) : t;
                c.Body = dot > 0 ? t.Substring(dot + 1).Trim() : "";
                c.Sub = "Диспетчерская ЦентКома";
            }
            return c;
        }

        static string Capital(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1); }

        /// <summary>A light chat look (paper, medical): text goes dark, accents go deeper.</summary>
        bool ChatLight { get { return CP.Bg.grayscale > 0.55f; } }

        Color Readable(Color c) { return ChatLight ? Color.Lerp(c, Color.black, 0.45f) : c; }

        float CardHeight(ChatCard c, float w)
        {
            float h = 12f + 22f;   // the tag row
            h += ChatText(5, true).CalcHeight(new GUIContent(c.Title), w - 28f) + 4f;
            h += ChatText(-2, false).CalcHeight(new GUIContent(c.Sub), w - 28f) + 8f;
            if (!string.IsNullOrEmpty(c.Body)) h += ChatText(0, false).CalcHeight(new GUIContent(c.Body), w - 28f) + 6f;
            return h + 10f;
        }

        void DrawCard(Rect r, ChatCard c, ChatMessage m)
        {
            ChatPrefs p = CP;
            Color bg = Color.Lerp(p.Bg, c.Color, 0.07f); bg.a = 0.92f;
            theme.Fill(r, bg);
            theme.Fill(new Rect(r.x, r.y, 3f, r.height), c.Color);
            Color edge = c.Color; edge.a = 0.45f;
            theme.Fill(new Rect(r.x, r.y, r.width, 1f), edge); theme.Fill(new Rect(r.x, r.yMax - 1f, r.width, 1f), edge); theme.Fill(new Rect(r.xMax - 1f, r.y, 1f, r.height), edge);
            float x = r.x + 14f, y = r.y + 10f, w = r.width - 28f;
            GUIStyle tagSt = ChatText(-3, true, TextAnchor.MiddleCenter);
            float tw = tagSt.CalcSize(new GUIContent(c.Tag)).x + 14f;
            Rect tag = new Rect(x, y, tw, 18f);
            theme.Fill(tag, edge);
            theme.Fill(new Rect(tag.x + 1, tag.y + 1, tag.width - 2, tag.height - 2), bg);
            GUI.Label(tag, UITheme.Colored(c.Tag, Readable(c.Color)), tagSt);
            if (p.timestamps) GUI.Label(new Rect(tag.xMax + 8f, y, 80f, 18f), UITheme.Colored(m.Time, p.Style.Muted), ChatText(-2, false, TextAnchor.MiddleLeft));
            y += 24f;
            GUIStyle ts = ChatText(5, true);
            float th = ts.CalcHeight(new GUIContent(c.Title), w);
            GUI.Label(new Rect(x, y, w, th), UITheme.Colored(c.Title, ChatLight ? p.Text : Color.Lerp(p.Text, Color.white, 0.3f)), ts);
            y += th + 4f;
            GUIStyle ss = ChatText(-2, false);
            float sh = ss.CalcHeight(new GUIContent(c.Sub), w);
            GUI.Label(new Rect(x, y, w, sh), UITheme.Colored(c.Sub, Readable(c.Color)), ss);
            y += sh + 4f;
            if (!string.IsNullOrEmpty(c.Body))
            {
                theme.Fill(new Rect(x, y, w, 1f), edge);
                y += 6f;
                GUIStyle bs = ChatText(0, false);
                bool hit;
                string body = HighlightWords(c.Body, out hit);
                float bh = bs.CalcHeight(new GUIContent(body), w);
                GUI.Label(new Rect(x, y, w, bh), UITheme.Colored(body, p.Text), bs);
            }
        }

        // ------------------------------------------------------------ the list

        readonly Dictionary<string, float> chatTotals = new Dictionary<string, float>();

        class ChatRow { public ChatMessage M; public string Text; public ChatCard Card; public float H; public bool Divider; public bool Hit; }

        /// <summary>The messages laid out and drawn in a scroll view (also the settings preview).</summary>
        void DrawChatRows(StationSim sim, List<ChatMessage> list, Rect view, ref Vector2 scroll, bool live)
        {
            ChatPrefs p = CP;
            float w = view.width - 22f;
            List<ChatRow> rows = new List<ChatRow>();
            float total = 0f;
            float now = Time.unscaledTime;
            bool divided = !p.markNew || chatLastSeen == null || !live;
            bool seenFound = false;
            foreach (ChatMessage m in list)
            {
                if (!chatArrived.ContainsKey(m)) chatArrived[m] = live ? now : -99f;
                if (!divided && seenFound)
                {
                    ChatRow d = new ChatRow { Divider = true, H = 22f };
                    rows.Add(d); total += d.H; divided = true;
                }
                if (m == chatLastSeen) seenFound = true;
                ChatRow r = new ChatRow { M = m };
                if (p.bigAnnouncements && m.System && m.Channel == "Объявление")
                {
                    r.Card = CardOf(m);
                    r.H = CardHeight(r.Card, w) + p.padding + 4f;
                }
                else
                {
                    float dist = m.Local && m.HasOrigin && sim != null && sim.Player != null ? Vector2.Distance(sim.Player.Position, m.Origin) : 0f;
                    Vector2 shake; float sway;
                    r.Text = ChatLineText(sim, m, dist, out shake, out sway, out r.Hit);
                    r.H = ChatText(0, false).CalcHeight(new GUIContent(r.Text), w - 6f) + p.padding + 1f;
                }
                rows.Add(r);
                total += r.H;
            }
            string sk = live ? "live" : "preview";
            float lastTotal;
            if (!chatTotals.TryGetValue(sk, out lastTotal)) lastTotal = 0f;
            bool atBottom = scroll.y >= lastTotal - view.height - 30f;   // was at the end before new lines came in
            chatTotals[sk] = total;
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, view.width - 18, Mathf.Max(total, view.height)));
            float y = Mathf.Max(0f, view.height - total);
            GUIStyle lineStyle = ChatText(0, false);
            Color glowC = p.Accent;
            foreach (ChatRow r in rows)
            {
                if (y + r.H < scroll.y - 4f || y > scroll.y + view.height + 4f) { y += r.H; continue; }   // off screen
                if (r.Divider)
                {
                    Color dc = Enamel.Hex(0xFF7A3C);
                    theme.Fill(new Rect(2, y + 11f, w, 1f), new Color(dc.r, dc.g, dc.b, 0.8f));
                    GUI.Label(new Rect(4, y + 1f, 160f, 18f), UITheme.Colored("Новые сообщения", dc), ChatText(-3, true, TextAnchor.MiddleLeft));
                    y += r.H;
                    continue;
                }
                float age = now - (chatArrived.ContainsKey(r.M) ? chatArrived[r.M] : -99f);
                float k = p.animMessages ? Mathf.Clamp01(age / (0.3f / Mathf.Max(0.2f, p.animSpeed))) : 1f;
                float ease = 1f - (1f - k) * (1f - k);
                float dx = (1f - ease) * 16f;
                Color keep = GUI.color;
                GUI.color = new Color(keep.r, keep.g, keep.b, keep.a * ease);
                if (r.Card != null) DrawCard(new Rect(2 + dx, y + 2f, w, r.H - p.padding - 4f), r.Card, r.M);
                else
                {
                    Vector2 shake; float sway; bool hit;
                    float dist = r.M.Local && r.M.HasOrigin && sim != null && sim.Player != null ? Vector2.Distance(sim.Player.Position, r.M.Origin) : 0f;
                    string text = ChatLineText(sim, r.M, dist, out shake, out sway, out hit);   // again: the effects move every frame
                    Rect lr = new Rect(4 + dx + shake.x, y + shake.y, w - 6f, r.H);
                    if (hit) { Color hc; if (!ColorUtility.TryParseHtmlString(p.highlightColor, out hc)) hc = Enamel.Amber; theme.Fill(new Rect(1, y, w + 4f, r.H - 1f), new Color(hc.r, hc.g, hc.b, 0.14f)); }
                    if (live && age < 6f && p.markNew) theme.Fill(new Rect(0, y + 1f, 2f, r.H - 2f), new Color(glowC.r, glowC.g, glowC.b, 0.8f * (1f - age / 6f)));
                    Matrix4x4 oldM = GUI.matrix;
                    if (sway != 0f) GUIUtility.RotateAroundPivot(sway, new Vector2(lr.x + 30f, lr.center.y));
                    string plain = colorTag.Replace(text, "");
                    if (p.Glow)
                    {
                        string gl = "<color=#" + ColorUtility.ToHtmlStringRGB(glowC) + "40>" + plain + "</color>";
                        GUI.Label(new Rect(lr.x - 1, lr.y, lr.width, lr.height), gl, lineStyle);
                        GUI.Label(new Rect(lr.x + 1, lr.y, lr.width, lr.height), gl, lineStyle);
                        GUI.Label(new Rect(lr.x, lr.y - 1, lr.width, lr.height), gl, lineStyle);
                        GUI.Label(new Rect(lr.x, lr.y + 1, lr.width, lr.height), gl, lineStyle);
                    }
                    else if (p.Style.Frame != 2 && p.Bg.grayscale < 0.5f)
                        GUI.Label(new Rect(lr.x + 1, lr.y + 1, lr.width, lr.height), "<color=#000000b0>" + plain + "</color>", lineStyle);
                    GUI.Label(lr, text, lineStyle);
                    GUI.matrix = oldM;
                }
                GUI.color = keep;
                y += r.H;
            }
            GUI.EndScrollView();
            if (atBottom) scroll.y = total;
            if (chatArrived.Count > 3000) chatArrived.Clear();
        }

        /// <summary>The chat's messages for the live chat window.</summary>
        void DrawChatMessages(StationSim sim, Rect view)
        {
            int tab = chatTab;
            List<int> tabs = VisibleChatTabs();
            if (!tabs.Contains(tab)) tab = chatTab = 0;
            DrawChatRows(sim, ChatShown(sim, tab), view, ref chatScroll, true);
            if (chatPrefsDirtyAt > 0f && Time.unscaledTime - chatPrefsDirtyAt > 1f) { CP.Save(); chatPrefsDirtyAt = -1f; }
        }

        /// <summary>The tab row (on the chat's top edge) and the gear that opens the settings.</summary>
        void DrawChatTabsArt(Rect box)
        {
            float tx = box.x + 10f;
            GUIStyle st = MiniC();
            foreach (int i in VisibleChatTabs())
            {
                float w = Mathf.Max(56f, st.CalcSize(new GUIContent(ChatPrefs.Tabs[i])).x + 22f);
                Rect tr = new Rect(tx, box.y - 24f, w, 28f);
                UIKit.Draw9(tr, chatTab == i ? UIKit.TabOn : UIKit.Tab, 6f);
                GUI.Label(new Rect(tr.x, tr.y + 1f, tr.width, tr.height - 6f), UITheme.Colored(ChatPrefs.Tabs[i], chatTab == i ? Enamel.Hex(0x1A1408) : UITheme.Dim), st);
                Block(tr);
                if (GUI.Button(tr, "", GUIStyle.none)) chatTab = i;
                tx += w + 4f;
            }
            Rect gear = new Rect(box.xMax - 40f, box.y - 24f, 30f, 28f);
            UIKit.Draw9(gear, chatSettingsOpen ? UIKit.TabOn : UIKit.Tab, 6f);
            Texture2D gt = Tex("ic_gear");
            if (gt != null) { Color gk = GUI.color; GUI.color = chatSettingsOpen ? Enamel.Hex(0x1A1408) : Enamel.Ivory; GUI.DrawTexture(new Rect(gear.x + 7f, gear.y + 4f, 16f, 16f), gt, ScaleMode.ScaleToFit); GUI.color = gk; }
            Block(gear);
            if (gear.Contains(Event.current.mousePosition)) tip = "Настройки чата";
            if (GUI.Button(gear, "", GUIStyle.none)) { chatSettingsOpen = !chatSettingsOpen; if (!chatSettingsOpen) CP.Save(); }
        }

        /// <summary>Opening the chat line: everything up to now counts as read.</summary>
        void ChatMarkSeen(StationSim sim)
        {
            if (sim != null && sim.Radio.Log.Count > 0) chatLastSeen = sim.Radio.Log[sim.Radio.Log.Count - 1];
        }

        // ------------------------------------------------------------ the log

        string SaveChatLog(StationSim sim)
        {
            try
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "chatlogs");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "chat_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
                StringBuilder b = new StringBuilder();
                b.AppendLine("STARFORGE — лог чата, " + (sim != null ? sim.StationName : "") + ", " + System.DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
                foreach (ChatMessage m in ChatShown(sim, ChatAdmin ? ChatPrefs.Tabs.Length - 1 : 0))
                {
                    string line;
                    if (m.System) line = "[" + m.Channel + "] " + m.Text;
                    else if (m.Local && m.Verb == "") line = m.Speaker + " " + m.Text;
                    else if (m.Local) line = m.Speaker + " " + (m.Verb ?? "говорит") + ", «" + m.Text + "»";
                    else line = "[" + m.Channel + "] " + m.Speaker + " (" + m.Job + "): " + m.Text;
                    b.AppendLine(m.Time + " " + line);
                }
                System.IO.File.WriteAllText(path, b.ToString(), new UTF8Encoding(true));
                return path;
            }
            catch (System.Exception e) { return "ошибка: " + e.Message; }
        }

        // ------------------------------------------------------------ the settings window

        static readonly string[] ChatSetTabs = { "Основное", "Оформление", "Цвета отделов", "Эффекты", "Вкладки", "Лог" };
        Vector2 chatPreviewScroll;

        void DrawChatSettings(StationSim sim)
        {
            if (!chatSettingsOpen) return;
            float ww = Mathf.Min(W - 40f, 1000f), wh = Mathf.Min(H - 60f, 660f);
            Rect r = UIKit.Movable("chatset", new Rect((W - ww) * 0.5f, (H - wh) * 0.5f, ww, wh), 40f, 56f, W, H);
            theme.Panel(r, "Настройки чата", Enamel.Amber);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { chatSettingsOpen = false; CP.Save(); return; }
            // the section tabs
            float tx = r.x + 14f;
            for (int i = 0; i < ChatSetTabs.Length; i++)
            {
                float tw = theme.Small.CalcSize(new GUIContent(ChatSetTabs[i])).x + 26f;
                if (GUI.Button(new Rect(tx, r.y + 44f, tw, 26f), ChatSetTabs[i], chatSetTab == i ? theme.TabActive : theme.Tab)) { chatSetTab = i; chatSetScroll = Vector2.zero; }
                tx += tw + 4f;
            }
            float pw = Mathf.Min(360f, ww * 0.38f);
            Rect body = new Rect(r.x + 14f, r.y + 80f, r.width - pw - 42f, r.height - 94f);
            Rect prev = new Rect(body.xMax + 14f, body.y, pw, body.height);
            ChatPrefs p = CP;
            string before = JsonUtility.ToJson(p);
            float contentH = chatSetTab == 1 ? 1020f : chatSetTab == 2 ? 60f + CrewCatalog.Departments.Length * 40f : chatSetTab == 3 ? 70f + StationSim.SpeechEffects.Length * 34f : 640f;
            chatSetScroll = GUI.BeginScrollView(body, chatSetScroll, new Rect(0, 0, body.width - 20f, contentH));
            float cw = body.width - 24f;
            switch (chatSetTab)
            {
                case 0: ChatSetMain(p, cw); break;
                case 1: ChatSetLook(p, cw); break;
                case 2: ChatSetDepts(p, cw); break;
                case 3: ChatSetEffects(p, cw); break;
                case 4: ChatSetTabsList(p, cw); break;
                case 5: ChatSetLog(sim, cw); break;
            }
            GUI.EndScrollView();
            if (JsonUtility.ToJson(p) != before) ChatPrefsChanged();
            // the preview: the same chat with sample lines
            GUI.Label(new Rect(prev.x, prev.y - 2f, prev.width, 18f), UITheme.Colored("Предпросмотр", UITheme.Dim), theme.Small);
            Rect pbox = new Rect(prev.x, prev.y + 18f, prev.width, prev.height - 18f);
            DrawChatBackground(pbox);
            DrawChatRows(sim, ChatPreview(), new Rect(pbox.x + 8f, pbox.y + 8f, pbox.width - 12f, pbox.height - 14f), ref chatPreviewScroll, false);
        }

        static ChatMessage PreviewMsg(string speaker, string job, string verb, string text, Color col, string chan, bool head, string dept)
        {
            return new ChatMessage { Time = "12:04", Speaker = speaker, Job = job, Verb = verb, Text = text, Color = col, Channel = chan, Local = chan == null, Head = head, Department = dept };
        }

        List<ChatMessage> chatPreviewList;
        List<ChatMessage> ChatPreview()
        {
            if (chatPreviewList != null) return chatPreviewList;
            List<ChatMessage> l = new List<ChatMessage>();
            l.Add(PreviewMsg("Инженер", "Инженер", "говорит", "Кто открыл шлюз?", RadioSystem.LocalColor, null, false, "engineering"));
            l.Add(PreviewMsg("Ассистент", "Ассистент", "кричит", "Пожар!", RadioSystem.LocalColor, null, false, "civilian"));
            l[1].Effect = "shout";
            l.Add(PreviewMsg("Врач", "Врач", "", "Раненых в медбей.", RadioSystem.GeneralColor, "Общий", false, "medical"));
            l.Add(PreviewMsg("Старший инженер", "Старший инженер", "", "Всем на мостик.", CrewCatalog.Department("engineering").Color, "Инженерия", true, "engineering"));
            l.Add(PreviewMsg("Врач", "Врач", "", "качает головой.", RadioSystem.LocalColor, null, false, "medical"));
            l.Add(PreviewMsg("Бармен", "Бармен", "говорит", "Ещё по одной", RadioSystem.LocalColor, null, false, "service"));
            l[5].Effect = "drunk";
            l.Add(new ChatMessage { Time = "12:05", Channel = "Объявление", System = true, Speaker = "NTSS Box", Color = RadioSystem.SystemColor,
                Text = "ЦентКом: шахтёрскому отделу — дрон-разведчик MD-7 потерял связь и совершил жёсткую посадку на поверхности. Метка в GPS «MD-7»." });
            l.Add(new ChatMessage { Time = "12:06", Channel = "Система", System = true, Speaker = "", Color = new Color(0.6f, 0.75f, 0.85f), Text = "Вы осматриваете консоль связи." });
            chatPreviewList = l;
            return l;
        }

        // ---- widgets

        float csY;
        void CsHeader(string s, float w) { csY += 6f; GUI.Label(new Rect(0, csY, w, 22f), UITheme.Colored(s, Enamel.Amber), theme.H2 ?? theme.Label); csY += 26f; }
        bool CsToggle(string label, bool v, float w) { bool n = theme.Toggle(new Rect(0, csY, w, 26f), label, v); csY += 30f; return n; }
        float CsSlider(string label, float v, float min, float max, float w, string shown)
        {
            GUI.Label(new Rect(0, csY + 4f, w * 0.42f, 22f), label, theme.Label);
            float n = theme.Slider(new Rect(w * 0.44f, csY + 2f, w * 0.42f, 22f), v, min, max);
            GUI.Label(new Rect(w * 0.88f, csY + 4f, w * 0.12f, 22f), UITheme.Colored(shown, Enamel.Amber), theme.Label);
            csY += 30f;
            return n;
        }
        int CsChoice(string label, int v, string[] options, float w)
        {
            GUI.Label(new Rect(0, csY + 4f, w * 0.3f, 22f), label, theme.Label);
            float bx = w * 0.32f, bw = (w * 0.68f) / options.Length;
            for (int i = 0; i < options.Length; i++)
                if (GUI.Button(new Rect(bx + i * bw, csY, bw - 3f, 26f), options[i], v == i ? theme.TabActive : theme.Tab)) v = i;
            csY += 32f;
            return v;
        }
        int CsCycle(string label, int v, string[] options, float w)
        {
            GUI.Label(new Rect(0, csY + 4f, w * 0.42f, 22f), label, theme.Label);
            if (GUI.Button(new Rect(w * 0.44f, csY, 28f, 26f), "‹", theme.Button)) v = (v + options.Length - 1) % options.Length;
            GUI.Label(new Rect(w * 0.44f + 30f, csY, w * 0.56f - 62f, 26f), options[Mathf.Clamp(v, 0, options.Length - 1)], theme.Center);
            if (GUI.Button(new Rect(w - 28f, csY, 28f, 26f), "›", theme.Button)) v = (v + 1) % options.Length;
            csY += 32f;
            return v;
        }

        static readonly int[] Swatches = { 0x202020, 0xABC6EC, 0xFFDD44, 0xF0A63C, 0xE05440, 0x5DBFA6, 0x7CC47F, 0x6FA3D8, 0xB58CFF, 0xFF71CE, 0xE4DDCB, 0xFFFFFF };

        /// <summary>A colour: its hex, a swatch, a palette row, and a reset to the default.</summary>
        string CsColor(string label, string hex, Color def, float w)
        {
            Color c;
            bool ok = ColorUtility.TryParseHtmlString(hex, out c);
            if (!ok) c = def;
            GUI.Label(new Rect(0, csY + 4f, w * 0.3f, 22f), label, theme.Label);
            Rect sw = new Rect(w * 0.32f, csY + 2f, 24f, 22f);
            theme.Fill(sw, Enamel.Outline);
            theme.Fill(new Rect(sw.x + 1, sw.y + 1, sw.width - 2, sw.height - 2), c);
            string shown = string.IsNullOrEmpty(hex) ? "#" + ColorUtility.ToHtmlStringRGB(def) : hex;
            string typed = GUI.TextField(new Rect(sw.xMax + 6f, csY, 86f, 26f), shown, 9, theme.Field);
            if (typed != shown) { Color tc; if (ColorUtility.TryParseHtmlString(typed, out tc)) hex = typed.ToUpperInvariant(); }
            float px = sw.xMax + 98f;
            for (int i = 0; i < Swatches.Length && px + 18f < w - 60f; i++, px += 20f)
            {
                Rect s = new Rect(px, csY + 4f, 16f, 18f);
                theme.Fill(s, Enamel.Outline);
                theme.Fill(new Rect(s.x + 1, s.y + 1, s.width - 2, s.height - 2), Enamel.Hex(Swatches[i]));
                if (GUI.Button(s, "", GUIStyle.none)) hex = "#" + Swatches[i].ToString("X6");
            }
            if (GUI.Button(new Rect(w - 54f, csY, 54f, 26f), "Сброс", theme.ButtonGhost ?? theme.Button)) hex = "";
            csY += 32f;
            return hex;
        }

        // ---- sections

        void ChatSetMain(ChatPrefs p, float w)
        {
            csY = 0f;
            CsHeader("Текст", w);
            p.style = CsCycle("Тема", p.style, StyleNames(), w);
            p.font = CsCycle("Шрифт", p.font + 1, FontNames(), w) - 1;
            p.fontSize = Mathf.RoundToInt(CsSlider("Размер шрифта", p.fontSize, 9f, 24f, w, p.fontSize + " px"));
            p.lineHeight = Mathf.Round(CsSlider("Высота строки", p.lineHeight, 1f, 2f, w, p.lineHeight.ToString("0.00")) * 20f) / 20f;
            p.limit = Mathf.RoundToInt(CsSlider("Лимит сообщений", p.limit, 20f, RadioSystem.MaxLog, w, p.limit.ToString()) / 10f) * 10;
            CsHeader("Подсветка", w);
            GUI.Label(new Rect(0, csY + 4f, w * 0.3f, 22f), "Слова (через запятую)", theme.Label);
            p.highlight = GUI.TextField(new Rect(w * 0.32f, csY, w * 0.68f, 26f), p.highlight ?? "", 200, theme.Field);
            csY += 32f;
            p.highlightColor = CsColor("Цвет подсветки", p.highlightColor, Enamel.Hex(0xFFDD44), w);
            if (string.IsNullOrEmpty(p.highlightColor)) p.highlightColor = "#FFDD44";
            p.markNew = CsToggle("Отмечать новые сообщения", p.markNew, w);
            p.timestamps = CsToggle("Время у сообщений", p.timestamps, w);
            CsHeader("Говорящие", w);
            p.radioJobs = CsToggle("Должности в рации", p.radioJobs, w);
            p.jobIcon = CsToggle("Значок профессии", p.jobIcon, w);
            p.colorMode = CsChoice("Цвет", p.colorMode, ChatPrefs.ColorModes, w);
            p.heads = CsChoice("Главы", p.heads, ChatPrefs.HeadModes, w);
            p.bigAnnouncements = CsToggle("Объявления крупными карточками", p.bigAnnouncements, w);
        }

        static string[] styleNames, fontNames;
        static string[] StyleNames()
        {
            if (styleNames == null) { styleNames = new string[ChatStyle.All.Length]; for (int i = 0; i < styleNames.Length; i++) styleNames[i] = ChatStyle.All[i].Name; }
            return styleNames;
        }
        static string[] FontNames()
        {
            if (fontNames == null) { fontNames = new string[ChatPrefs.Fonts.Length + 1]; fontNames[0] = "Как в стиле"; for (int i = 0; i < ChatPrefs.Fonts.Length; i++) fontNames[i + 1] = ChatPrefs.Fonts[i]; }
            return fontNames;
        }

        void ChatSetLook(ChatPrefs p, float w)
        {
            csY = 0f;
            CsHeader("Стиль чата", w);
            int cols = 3;
            float bw = (w - (cols - 1) * 6f) / cols;
            for (int i = 0; i < ChatStyle.All.Length; i++)
            {
                ChatStyle st = ChatStyle.All[i];
                Rect b = new Rect((i % cols) * (bw + 6f), csY + (i / cols) * 40f, bw, 34f);
                theme.Fill(b, p.style == i ? Enamel.Amber : Enamel.Outline);
                theme.Fill(new Rect(b.x + 2, b.y + 2, b.width - 4, b.height - 4), st.Bg);
                theme.Fill(new Rect(b.x + 2, b.y + 2, 4f, b.height - 4), st.Accent);
                GUI.Label(new Rect(b.x + 12f, b.y, b.width - 14f, b.height), UITheme.Colored(st.Name, st.Text), MidLeft());
                if (GUI.Button(b, "", GUIStyle.none)) { p.style = i; p.bg = p.text = p.accent = ""; p.glow = -1; }
            }
            csY += ((ChatStyle.All.Length + cols - 1) / cols) * 40f + 8f;
            CsHeader("Движение", w);
            p.animMessages = CsToggle("Анимация сообщений", p.animMessages, w);
            p.animSpeed = Mathf.Round(CsSlider("Скорость анимации", p.animSpeed, 0.25f, 3f, w, p.animSpeed.ToString("0.0") + "×") * 4f) / 4f;
            p.animBg = CsToggle("Анимация фона", p.animBg, w);
            bool glow = CsToggle("Свечение текста", p.Glow, w);
            if (glow != p.Glow) p.glow = glow ? 1 : 0;
            CsHeader("Цвета", w);
            p.bg = CsColor("Цвет фона", p.bg, p.Style.Bg, w);
            p.text = CsColor("Цвет текста", p.text, p.Style.Text, w);
            p.accent = CsColor("Цвет акцента", p.accent, p.Style.Accent, w);
            CsHeader("Текст и рамка", w);
            p.padding = Mathf.RoundToInt(CsSlider("Отступы сообщений", p.padding, 0f, 14f, w, p.padding + " px"));
            p.weight = CsChoice("Насыщенность шрифта", p.weight >= 600 ? 1 : 0, new[] { "400", "700" }, w) == 1 ? 700 : 400;
            p.letter = Mathf.Round(CsSlider("Межбуквенный", p.letter, 0f, 4f, w, p.letter.ToString("0.0") + " px") * 2f) / 2f;
            p.radius = Mathf.RoundToInt(CsSlider("Скругление углов", p.radius, 0f, 16f, w, p.radius + " px"));
            CsHeader("Код оформления", w);
            GUI.Label(new Rect(0, csY, w, 36f), UITheme.Colored("Стиль, шрифт, цвета, анимации, стили текста, каналы, эффекты и должности в рации. Подсветка и вкладки в него не входят.", UITheme.Dim), theme.Small);
            csY += 38f;
            chatCodeField = GUI.TextField(new Rect(0, csY, w, 26f), chatCodeField ?? "", 4000, theme.Field);
            csY += 32f;
            if (GUI.Button(new Rect(0, csY, 150f, 28f), "Скопировать код", theme.Button)) { chatCodeField = p.ExportCode(); GUIUtility.systemCopyBuffer = chatCodeField; chatCodeNote = "Код скопирован."; }
            if (GUI.Button(new Rect(156f, csY, 150f, 28f), "Применить код", theme.Button))
            {
                string code = string.IsNullOrEmpty(chatCodeField) ? GUIUtility.systemCopyBuffer : chatCodeField;
                chatCodeNote = p.ImportCode(code) ? "Оформление применено." : "Это не код оформления чата.";
            }
            if (GUI.Button(new Rect(312f, csY, 150f, 28f), "Сбросить всё", theme.ButtonDanger)) { p.ResetDesign(); chatCodeNote = "Оформление сброшено."; }
            csY += 34f;
            if (chatCodeNote.Length > 0) GUI.Label(new Rect(0, csY, w, 20f), UITheme.Colored(chatCodeNote, Enamel.Teal), theme.Small);
        }

        GUIStyle midLeft;
        GUIStyle MidLeft() { if (midLeft == null) { midLeft = new GUIStyle(theme.Label); midLeft.alignment = TextAnchor.MiddleLeft; midLeft.richText = true; } return midLeft; }

        void ChatSetDepts(ChatPrefs p, float w)
        {
            csY = 0f;
            CsHeader("Цвета отделов в рации и значках", w);
            foreach (DepartmentInfo d in CrewCatalog.Departments)
            {
                string cur = null;
                foreach (string kv in p.deptColors) if (kv.StartsWith(d.Id + "=")) cur = kv.Substring(d.Id.Length + 1);
                string n = CsColor(d.Name, cur ?? "", d.Color, w);
                if ((n ?? "") != (cur ?? "")) p.SetDeptColor(d.Id, n);
            }
        }

        void ChatSetEffects(ChatPrefs p, float w)
        {
            csY = 0f;
            GUI.Label(new Rect(0, csY, w, 40f), UITheme.Colored("Текст в чате отражает состояние персонажей: дрожь, опьянение, помехи рации и т.п. Каждый эффект можно выключить — тогда он показывается обычным текстом.", UITheme.Dim), theme.Small);
            csY += 46f;
            GUIStyle ls = ChatText(0, false);
            for (int i = 0; i < StationSim.SpeechEffects.Length; i++)
            {
                Rect row = new Rect(0, csY, w * 0.45f, 26f);
                bool on = theme.Toggle(row, StationSim.SpeechEffectNames[i], p.effects[i]);
                p.effects[i] = on;
                ChatMessage sample = new ChatMessage { Time = "", Effect = StationSim.SpeechEffects[i], Text = StationSim.SpeechEffectWords[i] };
                Vector2 shake; float sway;
                string t = EffectText(sample, sample.Text, out shake, out sway);
                if (StationSim.SpeechEffects[i] == "static") t = UITheme.Colored("[Общий] ", RadioSystem.GeneralColor) + t;
                Matrix4x4 old = GUI.matrix;
                Rect lr = new Rect(w * 0.5f + shake.x, csY + 3f + shake.y, w * 0.5f, 26f);
                if (sway != 0f) GUIUtility.RotateAroundPivot(sway, new Vector2(lr.x + 30f, lr.center.y));
                GUI.Label(lr, UITheme.Colored(t, p.Text), ls);
                GUI.matrix = old;
                csY += 34f;
            }
        }

        void ChatSetTabsList(ChatPrefs p, float w)
        {
            csY = 0f;
            CsHeader("Вкладки чата", w);
            GUI.Label(new Rect(0, csY, w, 36f), UITheme.Colored("Какие вкладки показывать над чатом. «Все» остаётся всегда; вкладка «Админ» есть только у того, кто ведёт игру.", UITheme.Dim), theme.Small);
            csY += 40f;
            for (int i = 1; i < ChatPrefs.Tabs.Length; i++)
            {
                if (i == ChatPrefs.Tabs.Length - 1 && !ChatAdmin) continue;
                p.tabs[i] = CsToggle(ChatPrefs.Tabs[i], p.tabs[i], w);
            }
        }

        string chatLogNote = "";
        void ChatSetLog(StationSim sim, float w)
        {
            csY = 0f;
            CsHeader("Лог чата", w);
            int n = sim != null ? sim.Radio.Log.Count : 0;
            GUI.Label(new Rect(0, csY, w, 22f), "В памяти сообщений: " + n + " (показывается последних " + CP.limit + ").", theme.Label);
            csY += 30f;
            if (GUI.Button(new Rect(0, csY, 180f, 30f), "Очистить чат", theme.ButtonDanger) && sim != null && n > 0) { chatClearedAt = sim.Radio.Log[n - 1]; chatLogNote = "Чат очищен (лог в памяти остаётся до конца смены)."; }
            if (GUI.Button(new Rect(186f, csY, 180f, 30f), "Сохранить лог", theme.Button) && sim != null) chatLogNote = "Сохранено: " + SaveChatLog(sim);
            if (GUI.Button(new Rect(372f, csY, 180f, 30f), "Открыть папку", theme.Button))
            {
                string dir = System.IO.Path.Combine(Application.persistentDataPath, "chatlogs");
                System.IO.Directory.CreateDirectory(dir);
                Application.OpenURL("file:///" + dir.Replace('\\', '/'));
            }
            csY += 38f;
            if (chatLogNote.Length > 0) GUI.Label(new Rect(0, csY, w, 44f), UITheme.Colored(chatLogNote, Enamel.Teal), theme.Small);
        }
    }
}
