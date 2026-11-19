using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The interface look (UiLook) in Settings → Interface: the ready looks as swatch cards, and "Свой" — the player's
    /// own: font, plate colour, text, muted text, accent, "on" and danger colours, tone and brightness. Changes show at
    /// once over the whole interface; they are kept when the player lets go of a control.
    /// </summary>
    public partial class StationUI
    {
        int themeLook = -1;
        UiLook lookEdit;
        Vector2 lookScroll;
        float lookAppliedAt;
        bool lookDirty;

        /// <summary>The theme for this frame: built once, and again whenever the look changed (styles cached from the old
        /// theme are dropped so they pick up the new font and colours).</summary>
        void EnsureTheme()
        {
            if (UiLook.Version == 0) UiLook.Current.Apply();
            if (theme != null && themeLook == UiLook.Version) return;
            bool rebuild = theme != null;
            theme = new UITheme();
            themeLook = UiLook.Version;
            if (!rebuild) return;
            mini = null; miniC = miniR = miniL = null; clockStyle = null; chatFieldArt = null; midLeft = null;
            leftSmall = conStyle = null; screenStyle = null; cardText = null; chatLine = null; holoHead = null;
            plateTex = null;
            chatStyles.Clear(); chatBgCache.Clear();
        }

        void DrawLookEditor(Rect area)
        {
            if (lookEdit == null) lookEdit = UiLook.Current.Copy();
            UiLook cur = UiLook.Current;
            Rect view = new Rect(area.x, area.y, area.width, area.height);
            lookScroll = GUI.BeginScrollView(view, lookScroll, new Rect(0, 0, view.width - 20f, 720f));
            float w = view.width - 24f;
            csY = 0f;
            CsHeader("Стиль интерфейса", w);
            // the ready looks and "Свой"
            int cols = 5;
            float bw = (w - (cols - 1) * 6f) / cols;
            int n = UiLook.Presets.Length + 1;
            for (int i = 0; i < n; i++)
            {
                bool custom = i == UiLook.Presets.Length;
                UiLook l = custom ? lookEdit : UiLook.Presets[i];
                string nm = custom ? UiLook.CustomName : l.name;
                Rect b = new Rect((i % cols) * (bw + 6f), csY + (i / cols) * 46f, bw, 40f);
                bool on = cur.name == nm;
                Color body = l.BodyColor, acc, txt;
                if (!ColorUtility.TryParseHtmlString(l.accent, out acc)) acc = Enamel.Amber;
                if (!ColorUtility.TryParseHtmlString(l.text, out txt)) txt = Enamel.Ivory;
                theme.Fill(b, on ? acc : new Color(0f, 0f, 0f, 0.6f));
                theme.Fill(new Rect(b.x + 2, b.y + 2, b.width - 4, b.height - 4), body);
                theme.Fill(new Rect(b.x + 2, b.yMax - 6f, b.width - 4, 4f), acc);
                GUI.Label(new Rect(b.x + 6f, b.y + 2f, b.width - 8f, b.height - 10f), UITheme.Colored(nm, txt), MidLeft());
                if (GUI.Button(b, "", GUIStyle.none))
                {
                    UiLook pick = l.Copy();
                    pick.name = nm;
                    if (!custom) lookEdit = pick.Copy();   // "Свой" starts from the last ready look picked
                    lookEdit.name = UiLook.CustomName;
                    UiLook.Set(pick, true);
                }
            }
            csY += ((n + cols - 1) / cols) * 46f + 6f;
            GUI.Label(new Rect(0, csY, w, 36f), UITheme.Colored("«Свой» — собственный стиль: шрифт, цвета и тон ниже. Любая правка сразу переключает на него и сохраняется.", UITheme.Dim), theme.Small);
            csY += 40f;
            // the player's own look
            CsHeader("Свой стиль", w);
            UiLook e = lookEdit;
            string before = JsonUtility.ToJson(e);
            int fi = System.Array.IndexOf(UiLook.Fonts, e.font);
            e.font = UiLook.Fonts[CsCycle("Шрифт", fi < 0 ? 0 : fi, UiLook.Fonts, w)];
            UiLook def = UiLook.Presets[0];
            e.body = CsColor("Цвет панелей", e.body, Hex(def.body), w); if (string.IsNullOrEmpty(e.body)) e.body = def.body;
            e.text = CsColor("Цвет текста", e.text, Hex(def.text), w); if (string.IsNullOrEmpty(e.text)) e.text = def.text;
            e.muted = CsColor("Приглушённый", e.muted, Hex(def.muted), w); if (string.IsNullOrEmpty(e.muted)) e.muted = def.muted;
            e.accent = CsColor("Акцент", e.accent, Hex(def.accent), w); if (string.IsNullOrEmpty(e.accent)) e.accent = def.accent;
            e.ok = CsColor("Включено / норма", e.ok, Hex(def.ok), w); if (string.IsNullOrEmpty(e.ok)) e.ok = def.ok;
            e.danger = CsColor("Опасность", e.danger, Hex(def.danger), w); if (string.IsNullOrEmpty(e.danger)) e.danger = def.danger;
            e.tone = Mathf.Round(CsSlider("Тон (холоднее ↔ теплее)", e.tone, -1f, 1f, w, e.tone.ToString("+0.0;-0.0;0")) * 10f) / 10f;
            e.brightness = Mathf.Round(CsSlider("Яркость панелей", e.brightness, -1f, 1f, w, e.brightness.ToString("+0.0;-0.0;0")) * 10f) / 10f;
            if (JsonUtility.ToJson(e) != before) { e.name = UiLook.CustomName; lookDirty = true; }
            // apply while editing at most a few times a second; keep it once the control is let go
            if (lookDirty && Time.unscaledTime - lookAppliedAt > 0.15f)
            {
                lookAppliedAt = Time.unscaledTime;
                UiLook.Set(e, GUIUtility.hotControl == 0);
                if (GUIUtility.hotControl == 0) lookDirty = false;
            }
            csY += 6f;
            if (GUI.Button(new Rect(0, csY, 200f, 28f), "Сбросить к ретро", theme.ButtonDanger)) { lookEdit = UiLook.Presets[0].Copy(); lookEdit.name = UiLook.CustomName; UiLook.Set(UiLook.Presets[0], true); }
            GUI.EndScrollView();
        }

        static Color Hex(string h) { Color c; return ColorUtility.TryParseHtmlString(h, out c) ? c : Color.white; }
    }
}
