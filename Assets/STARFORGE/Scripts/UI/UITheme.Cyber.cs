using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The machine-terminal look: near-black glass with cut corners, a neon edge with a soft bloom, corner brackets, a terminal
    /// header ("// NAME  ::  id"), faint scanlines and neon buttons. BeginCyber swaps the button and tab styles so every
    /// existing machine window draws in this style without being rewritten; EndCyber puts the regular ones back.
    /// </summary>
    public partial class UITheme
    {
        // the machines' terminals share the enamel look: amber phosphor on a recessed screen, red for danger
        public static Color NeonCyan { get { return Enamel.Amber; } }
        public static Color NeonPink { get { return Enamel.Red; } }
        public static Color NeonYellow { get { return Enamel.Ivory; } }
        public static Color CyberBg { get { Color c = Enamel.BodyLow; c.a = 0.97f; return c; } }

        Texture2D cyberPanelTex, cyberBtn, cyberBtnHover, cyberBtnActive, cyberPrimary, cyberPrimaryHover, cyberDanger, scanTex, cyberTab;
        GUIStyle cyberPanelStyle, scanStyle, screenStyle;
        GUIStyle savedButton, savedPrimary, savedDanger, savedTab, savedTabActive, savedGhost, savedH1;
        public GUIStyle CyberHead, CyberMono, CyberButton, CyberPrimary, CyberDanger, CyberTab, CyberTabActive, CyberGhost;
        bool cyberReady;
        public bool InCyber { get; private set; }

        /// <summary>A square texture with cut corners, a vertical gradient fill and an edge line.</summary>
        static Texture2D Chamfer(int size, int cut, Color top, Color bottom, Color edge, int edgeWidth)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int dx = Mathf.Min(x, size - 1 - x), dy = Mathf.Min(y, size - 1 - y);
                    // cut two opposite corners (top-left and bottom-right), the cyberpunk silhouette
                    bool tl = x < cut && (size - 1 - y) < cut && x + (size - 1 - y) < cut;
                    bool br = (size - 1 - x) < cut && y < cut && (size - 1 - x) + y < cut;
                    if (tl || br) { t.SetPixel(x, y, Color.clear); continue; }
                    bool tlEdge = x + (size - 1 - y) < cut + edgeWidth && x < cut + edgeWidth && (size - 1 - y) < cut + edgeWidth;
                    bool brEdge = (size - 1 - x) + y < cut + edgeWidth && (size - 1 - x) < cut + edgeWidth && y < cut + edgeWidth;
                    bool onEdge = dx < edgeWidth || dy < edgeWidth || tlEdge || brEdge;
                    Color fill = Color.Lerp(bottom, top, y / (float)(size - 1));
                    t.SetPixel(x, y, onEdge ? edge : fill);
                }
            t.Apply();
            t.filterMode = FilterMode.Point;
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        static Texture2D Scanlines()
        {
            Texture2D t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++) t.SetPixel(x, y, y % 2 == 0 ? new Color(1f, 0.85f, 0.6f, 0.018f) : Color.clear);
            t.Apply();
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Point;
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        void BuildCyber()
        {
            if (cyberReady) return;
            cyberReady = true;
            cyberPanelTex = Enamel.Raised(48, 8, true);
            cyberBtn = Enamel.Plate(20, 3, Enamel.Hex(0x3A4048), Enamel.Hex(0x2C3137), Enamel.Outline, Enamel.Hex(0x5A636D), Enamel.Shade, false, false);
            cyberBtnHover = Enamel.Plate(20, 3, Enamel.Hex(0x434A53), Enamel.Hex(0x333940), Enamel.Amber, Enamel.Hex(0x6E7783), Enamel.Shade, false, false);
            cyberBtnActive = Enamel.SunkLit(20, 3, Enamel.Amber);
            cyberPrimary = Enamel.Tinted(20, 3, Enamel.Amber);
            cyberPrimaryHover = Enamel.Tinted(20, 3, Color.Lerp(Enamel.Amber, Color.white, 0.15f));
            cyberDanger = Enamel.Tinted(20, 3, Enamel.RedDeep);
            cyberTab = Enamel.Plate(24, 3, Color.Lerp(Enamel.Body, Color.white, 0.06f), Color.Lerp(Enamel.Body, Color.white, 0.01f), Enamel.Outline, Color.Lerp(Enamel.Body, Color.white, 0.2f), Enamel.Shade, false, false);
            scanTex = Scanlines();
            Font mono = SystemFont(new[] { "Cascadia Mono", "Consolas", "Lucida Console" }, 12) ?? Font;
            CyberHead = Make(FontHead, 16, Enamel.Ivory);
            CyberMono = Make(mono, 11, Enamel.Muted);
            CyberButton = MakeButton(cyberBtn, cyberBtnHover, cyberBtnActive, Enamel.Ivory);
            CyberPrimary = MakeButton(cyberPrimary, cyberPrimaryHover, cyberBtnActive, Enamel.Hex(0x1A1408));
            CyberPrimary.font = FontBold;
            CyberDanger = MakeButton(cyberDanger, cyberDanger, cyberBtnActive, Color.white);
            CyberGhost = MakeButton(null, cyberBtnHover, cyberBtnActive, Enamel.Ivory);
            CyberGhost.alignment = TextAnchor.MiddleLeft;
            CyberTab = MakeButton(cyberTab, cyberBtnHover, cyberBtnActive, Enamel.Muted);
            CyberTab.alignment = TextAnchor.MiddleLeft;
            CyberTab.padding = new RectOffset(10, 8, 3, 3);
            CyberTabActive = MakeButton(cyberBtnActive, cyberBtnActive, cyberBtnActive, Color.white);
            CyberTabActive.alignment = TextAnchor.MiddleLeft;
            CyberTabActive.padding = new RectOffset(10, 8, 3, 3);
            foreach (GUIStyle s in new[] { CyberButton, CyberPrimary, CyberDanger, CyberTab, CyberTabActive, CyberGhost }) s.border = new RectOffset(5, 5, 5, 5);
        }

        /// <summary>The terminal window: bloom, cut-corner glass, a neon accent bar, corner brackets, header and scanlines.</summary>
        public void CyberPanel(Rect r, string title, Color accent, string code)
        {
            BuildCyber();
            // the machine's front plate: enamel with rivets, the name on an amber-edged legend strip, and below it the
            // recessed screen everything else sits on (faint phosphor lines)
            if (Event.current.type == EventType.Repaint)
            {
                Draw(new Rect(r.x - 5, r.y - 2, r.width + 10, r.height + 10), ref glowStyle, glowTex, 15);
                Draw(r, ref cyberPanelStyle, cyberPanelTex, 14);
                if (screenStyle == null) { screenStyle = new GUIStyle(); screenStyle.normal.background = Enamel.Sunk(24, 3, 0.96f); screenStyle.border = new RectOffset(5, 5, 5, 5); }
                screenStyle.Draw(new Rect(r.x + 10, r.y + 42, r.width - 20, r.height - 52), false, false, false, false);
                GUI.DrawTextureWithTexCoords(new Rect(r.x + 12, r.y + 44, r.width - 24, r.height - 56), scanTex, new Rect(0, 0, (r.width - 24) / 4f, (r.height - 56) / 4f), true);
            }
            Fill(new Rect(r.x + 12, r.y + 13, 4, 16), accent);
            GUI.Label(new Rect(r.x + 22, r.y + 9, r.width - 180, 24), title ?? "", CyberHead);
            if (!string.IsNullOrEmpty(code)) GUI.Label(new Rect(r.xMax - 330, r.y + 14, 300, 18), code, new GUIStyle(CyberMono) { alignment = TextAnchor.UpperRight });
        }

        /// <summary>A neon progress bar with tick marks.</summary>
        public void CyberBar(Rect r, float value, Color fill)
        {
            Fill(r, new Color(0.01f, 0.03f, 0.05f, 1f));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(value), r.height), fill);
            Fill(new Rect(r.x, r.y + r.height - 1, r.width * Mathf.Clamp01(value), 1), Color.white * 0.8f);
            for (float x = r.x + r.width / 10f; x < r.xMax - 1; x += r.width / 10f) Fill(new Rect(x, r.y, 1, r.height), new Color(0f, 0f, 0f, 0.5f));
        }

        public void BeginCyber()
        {
            BuildCyber();
            if (InCyber) return;
            InCyber = true;
            savedButton = Button; savedPrimary = ButtonPrimary; savedDanger = ButtonDanger; savedTab = Tab; savedTabActive = TabActive; savedGhost = ButtonGhost;
            Button = CyberButton; ButtonPrimary = CyberPrimary; ButtonDanger = CyberDanger; Tab = CyberTab; TabActive = CyberTabActive; ButtonGhost = CyberGhost;
        }

        public void EndCyber()
        {
            if (!InCyber) return;
            InCyber = false;
            Button = savedButton; ButtonPrimary = savedPrimary; ButtonDanger = savedDanger; Tab = savedTab; TabActive = savedTabActive; ButtonGhost = savedGhost;
        }
    }
}
