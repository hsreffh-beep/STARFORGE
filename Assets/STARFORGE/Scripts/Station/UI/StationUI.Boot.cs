using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The boot screen STARFORGE.exe opens on: deep space and the planet, the STARFORGE emblem (a planet in its ring with a
    /// star) fading in, "CREW · BUILD · SURVIVE", and along the bottom the real loading of the game — crew catalogue, the
    /// BlueMoon item database, the station map and its atlas, the crew behind the menu — step by step with its name and
    /// percent. When it is done the screen fades to the main menu.
    /// </summary>
    public partial class StationUI
    {
        public string BootStep = "Запуск";
        public float BootProgress;     // 0..1, what is really loaded
        float bootShown;               // the bar eases toward it
        float bootStarted = -1f;
        static Texture2D emblemTex;

        /// <summary>The emblem: a planet seen from the upper left with a tilted ring round it and a four-point star on its
        /// shoulder, drawn once into a texture (white with alpha, tinted when drawn).</summary>
        static Texture2D Emblem()
        {
            if (emblemTex != null) return emblemTex;
            const int S = 256;
            emblemTex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            emblemTex.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            float c = S * 0.5f, pr = S * 0.26f;
            float ang = -24f * Mathf.Deg2Rad, ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float a = 0f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // the planet: a lit crescent toward the upper left, a thin rim all round
                    if (d < pr)
                    {
                        float lit = Mathf.Clamp01(((-dx + dy) / pr) * 0.6f + 0.45f);
                        float rim = Mathf.Clamp01((d - (pr - 3f)) / 3f);
                        a = Mathf.Max(lit * 0.55f, rim);
                    }
                    // the ring: an ellipse turned -24°, in front of the planet below its centre line, hidden behind it above
                    float rx = dx * ca + dy * sa, ry = -dx * sa + dy * ca;
                    float e = Mathf.Sqrt((rx * rx) / (S * 0.44f * S * 0.44f) + (ry * ry) / (S * 0.13f * S * 0.13f));
                    float band = Mathf.Clamp01(1f - Mathf.Abs(e - 1f) * 26f);
                    bool behind = ry > 0f && d < pr;
                    if (!behind) a = Mathf.Max(a, band);
                    // a four-point star on the upper right shoulder
                    float sx = dx - S * 0.2f, sy = dy - S * 0.24f;
                    float star = Mathf.Clamp01(1f - (Mathf.Abs(sx) * Mathf.Abs(sy)) / 18f - Mathf.Sqrt(sx * sx + sy * sy) / 26f);
                    a = Mathf.Max(a, star);
                    px[y * S + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            emblemTex.SetPixels(px);
            emblemTex.Apply(false);
            return emblemTex;
        }

        /// <summary>The fade from the boot screen into the main menu.</summary>
        public void FinishBoot() { StartTransition(() => { if (game.Phase != GamePhase.Boot) return; game.Phase = GamePhase.MainMenu; menuIntro = 0f; }); }   // a shift started meanwhile (hosting from the command line) stays on

        void DrawBoot()
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            if (bootStarted < 0f) bootStarted = Time.unscaledTime;
            float t = Time.unscaledTime - bootStarted;
            if (Event.current.type == EventType.Repaint) bootShown = Mathf.MoveTowards(bootShown, BootProgress, Time.unscaledDeltaTime * 0.9f);
            theme.Fill(new Rect(0, 0, W, H), new Color(0.004f, 0.008f, 0.02f, 1f));
            DrawSpace(new Rect(0, 0, W, H), new Vector2(t * 0.01f, t * 0.004f), 0.9f, false);
            // the planet low on the right, lit from the emblem's side
            Vector2 sun = new Vector2(W * 0.12f, H * 0.1f);
            Tex(new Rect(sun.x - 300, sun.y - 300, 600, 600), radialTex, new Color(0.45f, 0.65f, 1f, 0.18f));
            float pr = H * 0.62f;
            Vector2 pc = new Vector2(W * 0.86f, H * 1.18f);
            if (planetBig == null) planetBig = NewTex(384, 384);
            if (Event.current.type == EventType.Repaint && Time.frameCount % 3 == 0) RenderPlanet(planetBig, new Vector3(sun.x - pc.x, -(sun.y - pc.y), pr * 0.9f).normalized, 2, Time.unscaledTime * 0.4f);
            float tr = pr / 0.8f;
            Tex(new Rect(pc.x - tr, pc.y - tr, tr * 2f, tr * 2f), planetBig, new Color(1f, 1f, 1f, Ease(t * 0.6f)));

            // the emblem and the name, fading in and drifting a little
            float a = Ease(t * 0.9f);
            float es = Mathf.Min(W, H) * 0.24f;
            Vector2 ec = new Vector2(W * 0.5f, H * 0.4f + (1f - a) * 20f);
            Tex(new Rect(ec.x - es * 1.3f, ec.y - es * 1.3f, es * 2.6f, es * 2.6f), radialTex, new Color(0.25f, 0.55f, 1f, 0.22f * a));
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 1.7f);
            Tex(new Rect(ec.x - es * 0.5f, ec.y - es * 0.5f, es, es), Emblem(), new Color(0.55f, 0.8f, 1f, a * pulse));
            GUIStyle title = new GUIStyle(holoTitle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(Mathf.Clamp(W / 18f, 40f, 84f)) };
            string name = Spaced("STARFORGE");
            float ty = ec.y + es * 0.55f;
            GUI.Label(new Rect(0, ty, W, 90), UITheme.Colored(name, new Color(0.3f, 0.75f, 1f, 0.35f * a)), new GUIStyle(title) { contentOffset = new Vector2(2f, 2f) });
            GUI.Label(new Rect(0, ty, W, 90), UITheme.Colored(name, new Color(0.9f, 0.96f, 1f, a)), title);
            float tag = Ease((t - 0.6f) * 1.2f);
            GUI.Label(new Rect(0, ty + 86, W, 26), UITheme.Colored(Spaced("CREW") + "   ·   " + Spaced("BUILD") + "   ·   " + Spaced("SURVIVE"), new Color(0.55f, 0.75f, 0.95f, tag)), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter, fontSize = 15 });

            // the loading bar along the bottom: what is being loaded, a soft glow at the head of the bar, the percent
            float bx = W * 0.05f, bw = W * 0.9f, by = H - 64f;
            float p = Mathf.Clamp01(bootShown);
            GUI.Label(new Rect(bx, by - 30, bw * 0.7f, 24), UITheme.Colored(BootStep + (Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? " …" : " ..."), new Color(0.75f, 0.85f, 0.95f)), holoLabel);
            GUI.Label(new Rect(bx, by - 30, bw, 24), UITheme.Colored(Mathf.RoundToInt(p * 100f) + "%", new Color(0.55f, 0.85f, 1f)), new GUIStyle(holoLabel) { alignment = TextAnchor.MiddleRight });
            theme.Fill(new Rect(bx, by, bw, 4), new Color(0.08f, 0.14f, 0.24f, 0.9f));
            theme.Fill(new Rect(bx, by, bw * p, 4), new Color(0.3f, 0.6f, 1f));
            Tex(new Rect(bx + bw * p - 30, by - 14, 60, 32), radialTex, new Color(0.45f, 0.75f, 1f, 0.9f));
            theme.Fill(new Rect(bx, by + 4, bw * p, 1), new Color(0.6f, 0.85f, 1f, 0.5f));
        }
    }
}
