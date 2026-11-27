using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Character editor controls: a searchable option picker (species, hairstyles, every body part), colour rows with
    /// the preset swatches, the player's own saved palette and a full HSV / hex editor for any colour.
    /// </summary>
    public partial class StationUI
    {
        // ------------------------------------------------------------ searchable picker

        string pickerTitle, pickerSearch = "", pickerCurrent;
        List<KeyValuePair<string, string>> pickerOptions;
        Action<string> pickerApply;
        Vector2 pickerScroll;
        float pickerOpenedAt;

        public bool PickerOpen { get { return pickerOptions != null; } }

        /// <summary>Demo / screenshots: a creator tab, optionally with a colour editor unfolded or the species picker open.</summary>
        public void DemoCreator(int tab, string openColor, bool speciesPicker, int previewMode = 0)
        {
            creatorTab = tab;
            creatorPreviewMode = previewMode;
            creatorPreviewChosen = true;
            colorOpen = openColor;
            if (speciesPicker) OpenPicker("Вид", SpeciesOptions(), game.Profile.species, id => { });
            else pickerOptions = null;
        }

        float previewTilt;
        string pickerHover;   // the option being tried on the doll while the mouse is over it

        void OpenPicker(string title, List<KeyValuePair<string, string>> options, string current, Action<string> apply)
        {
            pickerHover = null;
            pickerTitle = title;
            pickerOptions = options;
            pickerCurrent = current;
            pickerApply = apply;
            pickerSearch = "";
            pickerOpenedAt = Time.unscaledTime;
            int at = options.FindIndex(o => o.Key == current);
            pickerScroll = new Vector2(0f, Mathf.Max(0, at - 5) * 30f);
            game.Sound.Click();
        }

        /// <summary>The picker window over the editor: a search field (type to filter), the matching options, click to take.</summary>
        void DrawPicker()
        {
            if (pickerOptions == null) return;
            theme.Fill(new Rect(0, 0, W - 320, H), new Color(0f, 0f, 0f, 0.35f));   // the doll on the right stays clear: you see what you try
            Rect r = new Rect(Mathf.Max(240f, W - 320 - 470), Mathf.Max(40f, (H - 560) * 0.5f), 460, Mathf.Min(560, H - 80));
            r = Movable("creator0", r);   // drag it by its title out of the way (StationUI.Movable)
            Matrix4x4 keep = GUI.matrix;
            PopIn(pickerOpenedAt, r.center);
            theme.Panel(r, pickerTitle + UITheme.Colored("   " + pickerOptions.Count + " вариантов", UITheme.Dim), UITheme.Amber);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button) || (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape))
            {
                if (pickerHover != null && !string.IsNullOrEmpty(pickerCurrent) && pickerApply != null) pickerApply(pickerCurrent);   // closed without choosing: back as it was
                pickerOptions = null; pickerHover = null; GUI.matrix = keep; return;
            }
            GUI.Label(new Rect(r.x + 16, r.y + 50, 60, 24), UITheme.Colored("Поиск", UITheme.Dim), theme.Small);
            GUI.SetNextControlName("pickerSearch");
            pickerSearch = GUI.TextField(new Rect(r.x + 72, r.y + 46, r.width - 88, 26), pickerSearch, 40, theme.Field);
            if (Time.unscaledTime - pickerOpenedAt < 0.1f) GUI.FocusControl("pickerSearch");
            string q = pickerSearch.Trim().ToLowerInvariant();
            List<KeyValuePair<string, string>> shown = q.Length == 0 ? pickerOptions : pickerOptions.FindAll(o => o.Value.ToLowerInvariant().Contains(q) || o.Key.ToLowerInvariant().Contains(q));
            Rect view = new Rect(r.x + 12, r.y + 82, r.width - 24, r.height - 94);
            pickerScroll = GUI.BeginScrollView(view, pickerScroll, new Rect(0, 0, view.width - 18, Mathf.Max(view.height, shown.Count * 30f)));
            for (int i = 0; i < shown.Count; i++)
            {
                Rect row = new Rect(0, i * 30f, view.width - 20, 28);
                if (row.yMax < pickerScroll.y || row.y > pickerScroll.y + view.height) continue;
                bool cur = shown[i].Key == pickerCurrent;
                bool over = row.Contains(Event.current.mousePosition);
                if (cur || over) theme.Fill(row, new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, cur ? 0.18f : 0.08f));
                if (cur) theme.Fill(new Rect(row.x, row.y, 3, row.height), UITheme.NeonCyan);
                GUI.Label(new Rect(row.x + 10, row.y + 5, row.width - 20, 20), shown[i].Value, theme.Small);
                // try it on: the doll wears the option under the mouse (replacing pickers only, not "add another")
                if (over && Event.current.type == EventType.Repaint && !string.IsNullOrEmpty(pickerCurrent) && pickerApply != null && pickerHover != shown[i].Key)
                { pickerHover = shown[i].Key; pickerApply(pickerHover); }
                if (GUI.Button(row, "", GUIStyle.none))
                {
                    Action<string> apply = pickerApply;
                    string id = shown[i].Key;
                    pickerOptions = null;
                    pickerHover = null;
                    apply(id);
                    game.Sound.Click();
                    break;
                }
            }
            GUI.EndScrollView();
            if (shown.Count == 0) GUI.Label(new Rect(view.x, view.y + 10, view.width, 22), UITheme.Colored("Ничего не найдено.", UITheme.Dim), theme.Small);
            GUI.matrix = keep;
        }

        /// <summary>One line of the editor: label, ◄ current ►, a search button and "none" when the part is optional.</summary>
        string OptionRow(float x, float y, float w, string label, List<KeyValuePair<string, string>> options, string current, bool optional, Action<string> apply)
        {
            int idx = options.FindIndex(o => o.Key == current);
            GUI.Label(new Rect(x, y + 5, 130, 20), label, theme.Label);
            float bx = x + 130, bw = w - 130;
            if (GUI.Button(new Rect(bx, y, 30, 28), "◄", theme.Button)) idx = idx <= 0 ? (optional && idx == 0 ? -1 : options.Count - 1) : idx - 1;
            Rect name = new Rect(bx + 34, y, bw - 34 - 34 - 70 - (optional ? 52 : 0), 28);
            theme.Fill(name, Color.Lerp(Enamel.Body, Color.black, 0.25f));
            GUI.Label(new Rect(name.x + 8, name.y + 5, name.width - 16, 20), idx >= 0 ? options[idx].Value + UITheme.Colored("  " + (idx + 1) + "/" + options.Count, UITheme.Dim) : UITheme.Colored("нет", UITheme.Dim), theme.Small);
            if (GUI.Button(name, "", GUIStyle.none)) OpenPicker(label, options, current, apply);
            if (GUI.Button(new Rect(name.xMax + 4, y, 30, 28), "►", theme.Button)) idx = idx >= options.Count - 1 ? (optional ? -1 : 0) : idx + 1;
            if (GUI.Button(new Rect(name.xMax + 38, y, 66, 28), "Найти", theme.Button)) OpenPicker(label, options, current, apply);   // the font has no ⌕ glyph
            if (optional && GUI.Button(new Rect(name.xMax + 108, y, 48, 28), "нет", theme.Button)) idx = -1;
            return idx >= 0 && idx < options.Count ? options[idx].Key : (optional ? "" : current);
        }

        // ------------------------------------------------------------ colours

        static List<Color> userPalette;
        string colorOpen;   // the colour row whose HSV editor is unfolded
        string hexEdit, hexEditFor;

        static List<Color> UserPalette()
        {
            if (userPalette != null) return userPalette;
            userPalette = new List<Color>();
            foreach (string h in PlayerPrefs.GetString("sf.palette", "").Split(','))
            {
                Color c;
                if (h.Length > 0 && ColorUtility.TryParseHtmlString("#" + h, out c)) userPalette.Add(c);
            }
            return userPalette;
        }

        static void SavePalette()
        {
            List<string> l = new List<string>();
            foreach (Color c in userPalette) l.Add(ColorUtility.ToHtmlStringRGB(c));
            PlayerPrefs.SetString("sf.palette", string.Join(",", l.ToArray()));
            PlayerPrefs.Save();
        }

        static bool Same(Color a, Color b) { return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f; }

        bool Swatch(Rect c, Color col, bool sel)
        {
            theme.Fill(c, sel ? UITheme.Amber : Color.Lerp(Enamel.Body, Color.black, 0.35f));
            theme.Fill(new Rect(c.x + 2, c.y + 2, c.width - 4, c.height - 4), col);
            return GUI.Button(c, "", GUIStyle.none);
        }

        /// <summary>A colour line: presets, the player's saved palette, a swatch that unfolds the HSV / hex editor.
        /// Moves y down by the height used.</summary>
        Color ColorRow(string id, float x, ref float y, float w, string label, Color[] presets, Color current)
        {
            GUI.Label(new Rect(x, y + 5, 130, 20), label, theme.Label);
            float sx = x + 130;
            const float s = 24f;
            foreach (Color c in presets)
            {
                if (sx + s > x + w - 70) break;
                if (Swatch(new Rect(sx, y + 2, s, s), c, Same(c, current))) current = c;
                sx += s + 4;
            }
            List<Color> mine = UserPalette();
            if (mine.Count > 0) { theme.Fill(new Rect(sx + 2, y + 4, 1, s - 4), UITheme.Dim); sx += 8; }
            for (int i = 0; i < mine.Count && sx + s <= x + w - 70; i++)
            {
                if (Swatch(new Rect(sx, y + 2, s, s), mine[i], Same(mine[i], current))) current = mine[i];
                sx += s + 4;
            }
            bool open = colorOpen == id;
            Rect cur = new Rect(x + w - 62, y, 62, 28);
            theme.Fill(cur, open ? UITheme.Amber : Color.Lerp(Enamel.Body, Color.black, 0.35f));
            theme.Fill(new Rect(cur.x + 2, cur.y + 2, cur.width - 22, cur.height - 4), current);
            GUI.Label(new Rect(cur.xMax - 18, cur.y + 4, 16, 20), open ? "▴" : "▾", theme.Small);
            if (GUI.Button(cur, "", GUIStyle.none)) { colorOpen = open ? null : id; hexEditFor = null; }
            y += 34;
            if (!open) return current;

            // HSV editor: hue, saturation and value bars painted with their own gradients, a hex field, save to the palette
            float h, sat, v;
            Color.RGBToHSV(current, out h, out sat, out v);
            Rect area = new Rect(x + 130, y, w - 130, 112);
            theme.Fill(area, Color.Lerp(Enamel.Body, Color.black, 0.25f));
            float bx = area.x + 10, bw = area.width - 20;
            h = GradientSlider(new Rect(bx, area.y + 8, bw, 16), h, k => Color.HSVToRGB(k, 1f, 1f));
            float hh = h;
            sat = GradientSlider(new Rect(bx, area.y + 32, bw, 16), sat, k => Color.HSVToRGB(hh, k, Mathf.Max(0.35f, v)));
            float ss = sat;
            v = GradientSlider(new Rect(bx, area.y + 56, bw, 16), v, k => Color.HSVToRGB(hh, ss, k));
            Color edited = Color.HSVToRGB(h, sat, v);
            if (!Same(edited, current)) { current = edited; hexEditFor = null; }
            if (hexEditFor != id) { hexEdit = ColorUtility.ToHtmlStringRGB(current); hexEditFor = id; }
            GUI.Label(new Rect(bx, area.y + 82, 20, 22), "#", theme.Label);
            string nh = GUI.TextField(new Rect(bx + 14, area.y + 80, 90, 24), hexEdit, 6, theme.Field);
            if (nh != hexEdit)
            {
                hexEdit = nh;
                Color parsed;
                if (nh.Length == 6 && ColorUtility.TryParseHtmlString("#" + nh, out parsed)) current = parsed;
            }
            if (GUI.Button(new Rect(bx + 112, area.y + 80, 150, 24), "В мою палитру", theme.Button))
            {
                if (!mine.Exists(c => Same(c, current))) { mine.Add(current); if (mine.Count > 12) mine.RemoveAt(0); SavePalette(); }
            }
            if (mine.Count > 0 && GUI.Button(new Rect(bx + 268, area.y + 80, 110, 24), "Очистить", theme.Button)) { mine.Clear(); SavePalette(); }
            y += 120;
            return current;
        }

        /// <summary>A 0..1 slider whose track shows what each position gives (hue rainbow, saturation, brightness).</summary>
        float GradientSlider(Rect r, float value, Func<float, Color> at)
        {
            const int steps = 32;
            for (int i = 0; i < steps; i++) theme.Fill(new Rect(r.x + r.width * i / steps, r.y, r.width / steps + 1, r.height), at((i + 0.5f) / steps));
            float kx = r.x + r.width * Mathf.Clamp01(value);
            theme.Fill(new Rect(kx - 2, r.y - 3, 4, r.height + 6), Color.white);
            theme.Fill(new Rect(kx - 1, r.y - 2, 2, r.height + 4), new Color(0.02f, 0.02f, 0.05f));
            Event e = Event.current;
            int idc = GUIUtility.GetControlID(FocusType.Passive, r);
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition)) { GUIUtility.hotControl = idc; e.Use(); }
            if (GUIUtility.hotControl == idc)
            {
                if (e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.Used) value = Mathf.Clamp01((e.mousePosition.x - r.x) / r.width);
                if (e.type == EventType.MouseDrag) e.Use();
                if (e.type == EventType.MouseUp) { GUIUtility.hotControl = 0; e.Use(); }
            }
            return value;
        }

        // ------------------------------------------------------------ option lists

        List<KeyValuePair<string, string>> SpeciesOptions()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            foreach (SpeciesDef s in game.Catalog.Species) l.Add(new KeyValuePair<string, string>(s.id, s.name));
            return l;
        }

        List<KeyValuePair<string, string>> HairOptions()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            foreach (HairDef h in game.Catalog.Hair) l.Add(new KeyValuePair<string, string>(h.id, h.name));
            return l;
        }

        List<KeyValuePair<string, string>> AccessoryOptions(string group)
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            foreach (AccessoryDef a in ContentDB.Instance.Accessories) if (a.group == group) l.Add(new KeyValuePair<string, string>(a.id, a.name));
            return l;
        }
    }
}
