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
        public static readonly Color NeonCyan = new Color(0.10f, 0.95f, 1f);
        public static readonly Color NeonPink = new Color(1f, 0.18f, 0.62f);
        public static readonly Color NeonYellow = new Color(1f, 0.90f, 0.20f);
        public static readonly Color CyberBg = new Color(0.02f, 0.025f, 0.045f, 0.97f);

        Texture2D cyberPanelTex, cyberBtn, cyberBtnHover, cyberBtnActive, cyberPrimary, cyberPrimaryHover, cyberDanger, scanTex, cyberTab;
        GUIStyle cyberPanelStyle, scanStyle;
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
                for (int x = 0; x < 4; x++) t.SetPixel(x, y, y % 2 == 0 ? new Color(1f, 1f, 1f, 0.025f) : Color.clear);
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
            cyberPanelTex = Chamfer(48, 14, new Color(0.035f, 0.04f, 0.07f, 0.97f), new Color(0.012f, 0.015f, 0.03f, 0.97f), new Color(0.10f, 0.85f, 0.95f, 0.85f), 1);
            cyberBtn = Chamfer(24, 6, new Color(0.04f, 0.10f, 0.13f, 1f), new Color(0.02f, 0.06f, 0.08f, 1f), new Color(0.10f, 0.55f, 0.62f, 1f), 1);
            cyberBtnHover = Chamfer(24, 6, new Color(0.05f, 0.22f, 0.26f, 1f), new Color(0.03f, 0.13f, 0.16f, 1f), NeonCyan, 1);
            cyberBtnActive = Chamfer(24, 6, new Color(0.10f, 0.45f, 0.50f, 1f), new Color(0.05f, 0.30f, 0.34f, 1f), Color.white, 1);
            cyberPrimary = Chamfer(24, 6, new Color(0.0f, 0.60f, 0.66f, 1f), new Color(0.0f, 0.42f, 0.48f, 1f), NeonCyan, 1);
            cyberPrimaryHover = Chamfer(24, 6, new Color(0.10f, 0.80f, 0.86f, 1f), new Color(0.04f, 0.58f, 0.64f, 1f), Color.white, 1);
            cyberDanger = Chamfer(24, 6, new Color(0.40f, 0.04f, 0.20f, 1f), new Color(0.26f, 0.02f, 0.13f, 1f), NeonPink, 1);
            cyberTab = Chamfer(24, 6, new Color(0.02f, 0.03f, 0.05f, 0.6f), new Color(0.02f, 0.03f, 0.05f, 0.6f), new Color(0.10f, 0.35f, 0.42f, 1f), 1);
            scanTex = Scanlines();
            Font mono = SystemFont(new[] { "Cascadia Mono", "Consolas", "Lucida Console" }, 12) ?? Font;
            CyberHead = Make(FontHead, 15, NeonCyan);
            CyberMono = Make(mono, 11, new Color(0.45f, 0.75f, 0.80f));
            CyberButton = MakeButton(cyberBtn, cyberBtnHover, cyberBtnActive, new Color(0.70f, 0.95f, 1f));
            CyberPrimary = MakeButton(cyberPrimary, cyberPrimaryHover, cyberBtnActive, Color.white);
            CyberPrimary.font = FontBold;
            CyberDanger = MakeButton(cyberDanger, cyberDanger, cyberBtnActive, Color.white);
            CyberGhost = MakeButton(null, cyberBtnHover, cyberBtnActive, new Color(0.70f, 0.95f, 1f));
            CyberGhost.alignment = TextAnchor.MiddleLeft;
            CyberTab = MakeButton(cyberTab, cyberBtnHover, cyberBtnActive, new Color(0.45f, 0.75f, 0.80f));
            CyberTab.alignment = TextAnchor.MiddleLeft;
            CyberTab.padding = new RectOffset(10, 8, 3, 3);
            CyberTabActive = MakeButton(cyberBtnActive, cyberBtnActive, cyberBtnActive, Color.white);
            CyberTabActive.alignment = TextAnchor.MiddleLeft;
            CyberTabActive.padding = new RectOffset(10, 8, 3, 3);
            foreach (GUIStyle s in new[] { CyberButton, CyberPrimary, CyberDanger, CyberTab, CyberTabActive, CyberGhost }) s.border = new RectOffset(7, 7, 7, 7);
        }

        /// <summary>The terminal window: bloom, cut-corner glass, a neon accent bar, corner brackets, header and scanlines.</summary>
        public void CyberPanel(Rect r, string title, Color accent, string code)
        {
            BuildCyber();
            if (Event.current.type == EventType.Repaint)
            {
                Draw(new Rect(r.x - 9, r.y - 7, r.width + 18, r.height + 18), ref glowStyle, glowTex, 15);
                Color old = GUI.color;
                GUI.color = new Color(accent.r, accent.g, accent.b, 0.25f);
                Draw(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), ref glowStyle, glowTex, 15);
                GUI.color = old;
                Draw(r, ref cyberPanelStyle, cyberPanelTex, 16);
                if (scanStyle == null) scanStyle = new GUIStyle();
                GUI.DrawTextureWithTexCoords(new Rect(r.x + 2, r.y + 2, r.width - 4, r.height - 4), scanTex, new Rect(0, 0, (r.width - 4) / 4f, (r.height - 4) / 4f), true);
            }
            // header: an accent bar, the name in caps, the terminal code right
            Fill(new Rect(r.x + 18, r.y + 1, Mathf.Min(160f, r.width * 0.3f), 2), accent);
            Fill(new Rect(r.xMax - 70, r.yMax - 3, 52, 2), NeonPink);
            GUI.Label(new Rect(r.x + 16, r.y + 8, r.width - 160, 24), "<b>// " + (title ?? "").ToUpperInvariant() + "</b>", CyberHead);
            if (!string.IsNullOrEmpty(code)) GUI.Label(new Rect(r.xMax - 330, r.y + 12, 280, 18), code, new GUIStyle(CyberMono) { alignment = TextAnchor.UpperRight });
            Fill(new Rect(r.x + 12, r.y + 36, r.width - 24, 1), new Color(accent.r, accent.g, accent.b, 0.45f));
            // corner brackets
            Color br = new Color(accent.r, accent.g, accent.b, 0.9f);
            Fill(new Rect(r.xMax - 22, r.y + 5, 14, 1), br); Fill(new Rect(r.xMax - 9, r.y + 5, 1, 14), br);
            Fill(new Rect(r.x + 8, r.yMax - 6, 14, 1), br); Fill(new Rect(r.x + 8, r.yMax - 19, 1, 14), br);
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
