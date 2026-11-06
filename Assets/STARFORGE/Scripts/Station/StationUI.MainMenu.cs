using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The main menu over the living station: holographic plates instead of buttons (hover lights the frame and slides
    /// the plate out, a press sinks it with a pulse), each plate opens its own panel that slides in and folds back into
    /// a line when closed. Settings are a full holo-console with six tabs and a live space preview for the graphics.
    /// Starting a shift fades to black and goes through a docking screen.
    /// </summary>
    public partial class StationUI
    {
        // ------------------------------------------------------------ procedural textures

        static Texture2D plateTex, frameTex, glowTex2, gradTex, radialTex, scanTex, starTex1, starTex2, starTex3, nebulaTex, planetTex;
        static GUIStyle plateStyle, frameStyle, glowStyle2;
        const int Cut = 12;

        static bool InPlate(int x, int y, int s, float inset)
        {
            // A rectangle with the top-left and bottom-right corners cut at 45° (sci-fi panel).
            float c = Cut + inset;
            if (x < inset || y < inset || x > s - 1 - inset || y > s - 1 - inset) return false;
            if (x + (s - 1 - y) < c) return false;           // top-left (texture y goes up)
            if ((s - 1 - x) + y < c) return false;           // bottom-right
            return true;
        }

        static Texture2D NewTex(int w, int h)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        static void EnsureHoloTextures()
        {
            if (plateTex != null) return;
            int s = 48;
            plateTex = NewTex(s, s); frameTex = NewTex(s, s); glowTex2 = NewTex(64, 64);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    bool inside = InPlate(x, y, s, 0f);
                    plateTex.SetPixel(x, y, inside ? Color.white : Color.clear);
                    bool line = inside && !InPlate(x, y, s, 1.6f);
                    frameTex.SetPixel(x, y, line ? Color.white : Color.clear);
                }
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float best = 99f;
                    for (int k = 0; k <= 16; k += 2) if (InPlate(x, y, 64, k)) { best = k; break; }
                    float a = InPlate(x, y, 64, 16f) ? 1f : best > 16f ? 0f : Mathf.Pow(best / 16f, 1.6f);
                    glowTex2.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            plateTex.Apply(); frameTex.Apply(); glowTex2.Apply();
            plateStyle = new GUIStyle { border = new RectOffset(Cut + 2, Cut + 2, Cut + 2, Cut + 2) };
            plateStyle.normal.background = plateTex;
            frameStyle = new GUIStyle { border = new RectOffset(Cut + 2, Cut + 2, Cut + 2, Cut + 2) };
            frameStyle.normal.background = frameTex;
            glowStyle2 = new GUIStyle { border = new RectOffset(30, 30, 30, 30) };
            glowStyle2.normal.background = glowTex2;

            gradTex = NewTex(64, 1);
            for (int x = 0; x < 64; x++) { float t = x / 63f; gradTex.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Sin(t * Mathf.PI))); }
            gradTex.Apply();
            radialTex = NewTex(64, 64);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 32f;
                    float a = Mathf.Clamp01(1f - d);
                    radialTex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
                }
            radialTex.Apply();
            scanTex = NewTex(1, 4);
            scanTex.wrapMode = TextureWrapMode.Repeat;
            scanTex.filterMode = FilterMode.Point;
            for (int y = 0; y < 4; y++) scanTex.SetPixel(0, y, new Color(1f, 1f, 1f, y == 0 ? 0.6f : 0f));
            scanTex.Apply();
            System.Random r = new System.Random(2563);
            starTex1 = Stars(r, 256, 260, 0.35f, 1f);
            starTex2 = Stars(r, 256, 90, 0.6f, 1.5f);
            starTex3 = Stars(r, 256, 26, 0.9f, 2.4f);
            nebulaTex = NewTex(192, 128);
            nebulaTex.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 192; x++)
                {
                    float n1 = Fbm(x * 0.018f, y * 0.022f, 4), n2 = Fbm(x * 0.03f + 40f, y * 0.03f + 11f, 3);
                    float a = Mathf.Clamp01((n1 - 0.42f) * 2.2f);
                    Color c = Color.Lerp(new Color(0.35f, 0.12f, 0.55f), new Color(0.05f, 0.55f, 0.7f), n2);
                    c = Color.Lerp(c, new Color(1f, 0.35f, 0.45f), Mathf.Clamp01((n2 - 0.65f) * 3f));
                    nebulaTex.SetPixel(x, y, new Color(c.r, c.g, c.b, a * 0.75f));
                }
            nebulaTex.Apply();
            planetTex = NewTex(180, 180);
        }

        static Texture2D Stars(System.Random r, int size, int count, float bright, float radius)
        {
            Texture2D t = NewTex(size, size);
            t.wrapMode = TextureWrapMode.Repeat;
            Color[] px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = Color.clear;
            for (int i = 0; i < count; i++)
            {
                int cx = r.Next(size), cy = r.Next(size);
                float b = bright * (0.4f + (float)r.NextDouble() * 0.6f);
                Color tint = r.Next(5) == 0 ? new Color(1f, 0.8f, 0.6f) : r.Next(4) == 0 ? new Color(0.7f, 0.85f, 1f) : Color.white;
                int rr = Mathf.CeilToInt(radius);
                for (int dy = -rr; dy <= rr; dy++)
                    for (int dx = -rr; dx <= rr; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                        if (d > 1f) continue;
                        int j = ((cy + dy + size) % size) * size + (cx + dx + size) % size;
                        float a = b * (1f - d) * (1f - d);
                        px[j] = new Color(tint.r, tint.g, tint.b, Mathf.Max(px[j].a, a));
                    }
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        static float Fbm(float x, float y, int oct)
        {
            float s = 0f, a = 0.5f, f = 1f;
            for (int i = 0; i < oct; i++) { s += a * Mathf.PerlinNoise(x * f, y * f); a *= 0.5f; f *= 2f; }
            return s / (1f - Mathf.Pow(0.5f, oct));
        }

        // ------------------------------------------------------------ animation helpers

        readonly Dictionary<string, float> anims = new Dictionary<string, float>();

        float Anim(string key, float target, float speed)
        {
            float v;
            anims.TryGetValue(key, out v);
            if (Event.current.type == EventType.Repaint) { v = Mathf.MoveTowards(v, target, Time.unscaledDeltaTime * speed); anims[key] = v; }
            return v;
        }

        void Kick(string key, float value) { anims[key] = value; }
        static float Ease(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

        void DrawStyle(GUIStyle st, Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = c;
            st.Draw(r, false, false, false, false);
            GUI.color = old;
        }

        void Tex(Rect r, Texture t, Color c)
        {
            if (Event.current.type != EventType.Repaint || t == null) return;
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill);
            GUI.color = old;
        }

        void Scanlines(Rect r, float alpha)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = new Color(0.6f, 0.95f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(r, scanTex, new Rect(0f, Time.unscaledTime * 0.5f, 1f, r.height / 4f));
            GUI.color = old;
        }

        void Brackets(Rect r, Color c, float len)
        {
            theme.Fill(new Rect(r.x, r.y, len, 2), c); theme.Fill(new Rect(r.x, r.y, 2, len), c);
            theme.Fill(new Rect(r.xMax - len, r.y, len, 2), c); theme.Fill(new Rect(r.xMax - 2, r.y, 2, len), c);
            theme.Fill(new Rect(r.x, r.yMax - 2, len, 2), c); theme.Fill(new Rect(r.x, r.yMax - len, 2, len), c);
            theme.Fill(new Rect(r.xMax - len, r.yMax - 2, len, 2), c); theme.Fill(new Rect(r.xMax - 2, r.yMax - len, 2, len), c);
        }

        GUIStyle holoHead, holoLabel, holoSmall, holoCenter, holoTitle;

        void EnsureHoloStyles()
        {
            if (holoHead != null && holoHead.font == theme.FontHead) return;
            holoTitle = new GUIStyle(theme.Title) { font = theme.FontHead, fontSize = 64, alignment = TextAnchor.UpperLeft };
            holoHead = new GUIStyle(theme.H1) { font = theme.FontHead, fontSize = 19, alignment = TextAnchor.MiddleLeft, richText = true };
            holoLabel = new GUIStyle(theme.Label) { fontSize = 13, alignment = TextAnchor.MiddleLeft, richText = true, wordWrap = true };
            holoSmall = new GUIStyle(theme.Small) { fontSize = 11, alignment = TextAnchor.MiddleLeft, richText = true, wordWrap = true };
            holoCenter = new GUIStyle(holoHead) { alignment = TextAnchor.MiddleCenter };
        }

        static string Spaced(string s)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (char c in s) { b.Append(c); if (c != ' ') b.Append(' '); }
            return b.ToString();
        }

        // ------------------------------------------------------------ holo plate (button)

        /// <summary>
        /// A holographic plate: hover lights the frame, slides it out and sweeps a light band across; a click sinks it
        /// with a short white pulse and an expanding ring. Returns true on click.
        /// </summary>
        bool HoloPlate(string id, Rect r, string icon, string label, string sub, Color accent, bool selected, float appear = 1f)
        {
            Vector2 m = Event.current.mousePosition;
            bool over = r.Contains(m) && appear > 0.95f;
            float h = Anim(id + ".h", over || selected ? 1f : 0f, 6f);
            float p = Anim(id + ".p", 0f, 4f);
            if (over && !anims.ContainsKey(id + ".was")) { anims[id + ".was"] = 1f; game.Sound.Hover(); }
            if (!over) anims.Remove(id + ".was");

            float slide = Ease(h) * 14f + (1f - Ease(appear)) * -60f;
            Rect pr = new Rect(r.x + slide, r.y, r.width + Ease(h) * 10f, r.height);
            if (p > 0f) { float k = p * 0.035f; pr = new Rect(pr.x + pr.width * k, pr.y + pr.height * k, pr.width * (1f - 2f * k), pr.height * (1f - 2f * k)); }
            float a = Mathf.Clamp01(appear);

            DrawStyle(glowStyle2, new Rect(pr.x - 16, pr.y - 16, pr.width + 32, pr.height + 32), new Color(accent.r, accent.g, accent.b, 0.45f * h * a));
            DrawStyle(plateStyle, pr, new Color(0.03f + accent.r * 0.12f * h, 0.05f + accent.g * 0.12f * h, 0.085f + accent.b * 0.12f * h, 0.82f * a));
            if (Event.current.type == EventType.Repaint && h > 0.01f)
            {
                // the light band sweeping across
                float t = Mathf.Repeat(Time.unscaledTime * 0.7f, 1.6f) - 0.3f;
                Rect band = new Rect(pr.x + pr.width * t - 30f, pr.y + 3, 60f, pr.height - 6);
                Rect clip = new Rect(pr.x + 4, pr.y + 3, pr.width - 8, pr.height - 6);
                band.xMin = Mathf.Max(band.xMin, clip.xMin); band.xMax = Mathf.Min(band.xMax, clip.xMax);
                if (band.width > 0f) Tex(band, gradTex, new Color(accent.r, accent.g, accent.b, 0.18f * h * a));
            }
            theme.Fill(new Rect(pr.x + 3, pr.y + Cut, 4, pr.height - 2 * Cut), new Color(accent.r, accent.g, accent.b, (0.55f + 0.45f * h) * a));
            DrawStyle(frameStyle, pr, Color.Lerp(new Color(0.25f, 0.4f, 0.5f, 0.55f * a), new Color(accent.r, accent.g, accent.b, a), h));
            Scanlines(new Rect(pr.x + 6, pr.y + 3, pr.width - 12, pr.height - 6), 0.05f * a);

            Rect ib = new Rect(pr.x + 16, pr.y + (pr.height - 36) * 0.5f, 36, 36);
            DrawStyle(frameStyle, ib, new Color(accent.r, accent.g, accent.b, (0.35f + 0.65f * h) * a));
            GUI.Label(ib, UITheme.Colored("<size=18>" + icon + "</size>", Color.Lerp(accent, Color.white, h * 0.6f)), holoCenter);
            GUI.Label(new Rect(ib.xMax + 14, pr.y + 7, pr.xMax - ib.xMax - 40, 26), UITheme.Colored(Spaced(label), Color.Lerp(new Color(0.85f, 0.93f, 1f, a), Color.white, h)), holoHead);
            GUI.Label(new Rect(ib.xMax + 14, pr.y + 31, pr.xMax - ib.xMax - 40, 18), UITheme.Colored(sub, new Color(0.5f + 0.3f * h, 0.62f + 0.3f * h, 0.72f + 0.2f * h, a)), holoSmall);
            if (h > 0.05f)
            {
                int n = 3;
                string chev = "";
                for (int i = 0; i < n; i++) chev += UITheme.Colored("›", new Color(accent.r, accent.g, accent.b, h * Mathf.Clamp01(Mathf.Sin(Time.unscaledTime * 6f - i * 0.9f) * 0.5f + 0.5f)));
                GUI.Label(new Rect(pr.xMax - 46, pr.y, 40, pr.height), "<size=22>" + chev + "</size>", holoHead);
            }
            if (p > 0f)
            {
                theme.Fill(new Rect(pr.x + 6, pr.y + 4, pr.width - 12, pr.height - 8), new Color(1f, 1f, 1f, 0.28f * p));
                float g = (1f - p) * 22f;
                DrawStyle(frameStyle, new Rect(pr.x - g, pr.y - g * 0.5f, pr.width + 2 * g, pr.height + g), new Color(accent.r, accent.g, accent.b, p));
            }
            Block(r);
            if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Kick(id + ".p", 1f);
                game.Sound.Click();
                Event.current.Use();
                return true;
            }
            return false;
        }

        /// <summary>A compact action button inside panels (same language, one line).</summary>
        bool HoloButton(string id, Rect r, string label, Color accent)
        {
            Vector2 m = Event.current.mousePosition;
            bool over = r.Contains(m);
            float h = Anim(id + ".h", over ? 1f : 0f, 8f), p = Anim(id + ".p", 0f, 4f);
            if (over && !anims.ContainsKey(id + ".was")) { anims[id + ".was"] = 1f; game.Sound.Hover(); }
            if (!over) anims.Remove(id + ".was");
            Rect pr = r;
            if (p > 0f) { float k = p * 0.04f; pr = new Rect(r.x + r.width * k, r.y + r.height * k, r.width * (1f - 2f * k), r.height * (1f - 2f * k)); }
            DrawStyle(glowStyle2, new Rect(pr.x - 12, pr.y - 12, pr.width + 24, pr.height + 24), new Color(accent.r, accent.g, accent.b, 0.35f * h));
            DrawStyle(plateStyle, pr, new Color(accent.r * (0.18f + 0.25f * h), accent.g * (0.18f + 0.25f * h), accent.b * (0.18f + 0.25f * h), 0.9f));
            DrawStyle(frameStyle, pr, Color.Lerp(new Color(accent.r, accent.g, accent.b, 0.6f), Color.white, h * 0.5f));
            if (p > 0f) theme.Fill(new Rect(pr.x + 4, pr.y + 3, pr.width - 8, pr.height - 6), new Color(1f, 1f, 1f, 0.3f * p));
            GUI.Label(pr, UITheme.Colored(Spaced(label), Color.Lerp(new Color(0.9f, 0.96f, 1f), Color.white, h)), holoCenter);
            if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0)
            {
                Kick(id + ".p", 1f);
                game.Sound.Click();
                Event.current.Use();
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------ transitions and loading

        float transitionT = -1f;
        bool transitionOut;
        Action transitionAction;

        /// <summary>Fade to black, run the action at full black, fade back in.</summary>
        void StartTransition(Action a)
        {
            if (transitionT >= 0f) return;
            transitionT = 0f;
            transitionOut = false;
            transitionAction = a;
            game.Sound.Whoosh();
        }

        void DrawTransition()
        {
            if (transitionT < 0f) return;
            if (Event.current.type == EventType.Repaint)
            {
                transitionT += Time.unscaledDeltaTime * (transitionOut ? 2.2f : 2.8f);
                if (!transitionOut && transitionT >= 1f)
                {
                    transitionOut = true;
                    transitionT = 0f;
                    if (transitionAction != null) { Action a = transitionAction; transitionAction = null; a(); }
                }
                else if (transitionOut && transitionT >= 1f) { transitionT = -1f; return; }
            }
            float alpha = transitionOut ? 1f - Ease(transitionT) : Ease(transitionT);
            theme.Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0.005f, alpha));
            if (!transitionOut) theme.Fill(new Rect(0, H * 0.5f - 1f, W * Ease(transitionT), 2f), new Color(0.3f, 0.95f, 1f, alpha));
        }

        float loadingStarted;
        static readonly string[] LoadingSteps = { "Стыковка шаттла прибытия", "Синхронизация шлюзов", "Подача давления в отсек", "Загрузка манифеста экипажа", "Активация ID-карты", "Добро пожаловать на борт" };
        static readonly string[] Tips =
        {
            "Скальпель → зажим → расширитель → пила: хирургия идёт по шагам. На операционном столе ничего не соскальзывает.",
            "Ctrl+ЛКМ тащит тело. Медики сами унесут раненого на операционный стол.",
            "Стрельба зависит от навыка: новичок промахивается, офицер СБ — нет.",
            "Отвёртка открывает панель шлюза, кусачки режут провода, лом раздвигает обесточенные створки.",
            "Пьяный экипаж спотыкается и путает слова. Печень не бесконечна.",
            "Сильный удар по лицу делает человека неузнаваемым — тогда только ID-карта скажет, кто перед вами.",
            "APC питаются только по кабелям: перерезанный провод гасит целый отсек.",
        };

        void DrawLoading()
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            if (loadingStarted <= 0f) loadingStarted = Time.unscaledTime;
            float t = Time.unscaledTime - loadingStarted;
            theme.Fill(new Rect(0, 0, W, H), new Color(0.005f, 0.01f, 0.02f, 1f));
            DrawSpace(new Rect(0, 0, W, H), new Vector2(t * 0.02f, 0f), 0.8f, false);
            // The planet below the station, lit from the upper left, and the sun's glare.
            Vector2 sun = new Vector2(W * 0.18f, H * 0.16f);
            Tex(new Rect(sun.x - 260, sun.y - 260, 520, 520), radialTex, new Color(1f, 0.75f, 0.5f, 0.3f));
            Tex(new Rect(sun.x - 50, sun.y - 50, 100, 100), radialTex, new Color(1f, 0.95f, 0.85f, 1f));
            float pr = H * 0.75f;
            Vector2 pc = new Vector2(W * 0.82f, H * 1.12f);
            if (planetBig == null) planetBig = NewTex(384, 384);
            if (Event.current.type == EventType.Repaint && Time.frameCount % 2 == 0) RenderPlanet(planetBig, new Vector3(sun.x - pc.x, -(sun.y - pc.y), pr * 0.9f).normalized, Mathf.Max(2, game.Settings.LightQuality), Time.unscaledTime * 0.6f);
            float tr = pr / 0.8f;
            Tex(new Rect(pc.x - tr, pc.y - tr, tr * 2f, tr * 2f), planetBig, Color.white);
            float prog = Mathf.Clamp01(t / 1.6f);
            int step = Mathf.Min(LoadingSteps.Length - 1, Mathf.FloorToInt(prog * LoadingSteps.Length));
            Rect box = new Rect(W * 0.08f, H * 0.42f, 560, 120);
            Brackets(box, new Color(0.3f, 0.95f, 1f, 0.8f), 16);
            GUI.Label(new Rect(box.x + 20, box.y + 14, box.width - 40, 26), UITheme.Colored(Spaced(LoadingSteps[step].ToUpper()), Color.white) + UITheme.Colored(Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? " _" : "", UITheme.Teal), holoHead);
            Rect bar = new Rect(box.x + 20, box.y + 50, box.width - 40, 6);
            theme.Fill(bar, new Color(0.1f, 0.2f, 0.26f, 1f));
            theme.Fill(new Rect(bar.x, bar.y, bar.width * prog, bar.height), new Color(0.3f, 0.95f, 1f));
            Tex(new Rect(bar.x + bar.width * prog - 20, bar.y - 10, 40, 26), radialTex, new Color(0.4f, 1f, 1f, 0.9f));
            GUI.Label(new Rect(bar.x, bar.y + 12, bar.width, 18), UITheme.Colored(Mathf.RoundToInt(prog * 100f) + "%  ·  NTSS BOX  ·  СЕКТОР ЭРИДА", UITheme.Dim), holoSmall);
            GUI.Label(new Rect(box.x + 20, box.y + 82, box.width - 40, 34), UITheme.Colored("СОВЕТ: ", UITheme.Amber) + Tips[(int)(loadingStarted * 7f) % Tips.Length], holoSmall);
        }

        System.Collections.IEnumerator DockAndStart()
        {
            loadingStarted = Time.unscaledTime;
            float until = Time.realtimeSinceStartup + 1.7f;
            while (Time.realtimeSinceStartup < until) yield return null;
            game.StartShift();
            loadingStarted = 0f;
        }

        /// <summary>Fade out, docking screen, then the station.</summary>
        void LaunchShift()
        {
            StartTransition(() => { game.Phase = GamePhase.Loading; StartCoroutine(DockAndStart()); });
        }

        // ------------------------------------------------------------ space backdrop (loading and the graphics preview)

        /// <summary>Layers of stars and nebula moving at different speeds (parallax), with a soft sun glare.</summary>
        void DrawSpace(Rect r, Vector2 offset, float bright, bool sun)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            float asp = r.width / r.height;
            GUI.color = new Color(1f, 1f, 1f, 0.8f * bright);
            GUI.DrawTextureWithTexCoords(r, nebulaTex, new Rect(offset.x * 0.2f, offset.y * 0.2f, 0.9f * asp / 1.5f, 0.9f));
            GUI.color = new Color(1f, 1f, 1f, bright);
            GUI.DrawTextureWithTexCoords(r, starTex1, new Rect(offset.x * 0.3f, offset.y * 0.3f, r.width / 256f, r.height / 256f));
            GUI.DrawTextureWithTexCoords(r, starTex2, new Rect(offset.x * 0.6f, offset.y * 0.6f, r.width / 300f, r.height / 300f));
            GUI.DrawTextureWithTexCoords(r, starTex3, new Rect(offset.x, offset.y, r.width / 360f, r.height / 360f));
            GUI.color = old;
        }

        Vector2 parallax;

        /// <summary>
        /// Live preview of the graphics settings: parallax starfield, a rotating planet lit by a sun that follows the
        /// mouse. Each lighting level adds a layer: flat, diffuse, specular oceans and atmosphere, then bounce light,
        /// clouds with shadows, city lights on the night side and god rays.
        /// </summary>
        void DrawSpacePreview(Rect r, GameSettings s)
        {
            EnsureHoloTextures();
            theme.Fill(r, new Color(0.004f, 0.006f, 0.014f, 1f));
            Vector2 m = Event.current.mousePosition;
            Vector2 rel = r.Contains(m) ? new Vector2((m.x - r.center.x) / r.width, (m.y - r.center.y) / r.height) : new Vector2(Mathf.Sin(Time.unscaledTime * 0.2f) * 0.3f, -0.15f);
            if (Event.current.type == EventType.Repaint) parallax = Vector2.Lerp(parallax, rel, Time.unscaledDeltaTime * 3f);
            Vector2 drift = new Vector2(Time.unscaledTime * 0.01f, 0f);
            GUI.BeginGroup(r);
            Rect inner = new Rect(-20, -20, r.width + 40, r.height + 40);
            DrawSpace(inner, drift + (s.MenuParallax ? parallax * 0.25f : Vector2.zero), s.LightQuality == 0 ? 0.6f : 1f, true);

            int q = s.LightQuality;
            Vector2 sunPos = new Vector2(r.width * (0.5f + parallax.x * 0.9f), r.height * (0.32f + parallax.y * 0.6f));
            if (q >= 1) Tex(new Rect(sunPos.x - 70, sunPos.y - 70, 140, 140), radialTex, new Color(1f, 0.92f, 0.75f, q >= 2 ? 0.9f : 0.5f));
            if (q >= 2 && s.Bloom) Tex(new Rect(sunPos.x - 220, sunPos.y - 220, 440, 440), radialTex, new Color(1f, 0.75f, 0.5f, 0.25f));

            float pr = Mathf.Min(r.width, r.height) * 0.36f;
            Vector2 pc = new Vector2(r.width * 0.5f - parallax.x * 30f * (s.MenuParallax ? 1f : 0f), r.height * 0.6f - parallax.y * 20f * (s.MenuParallax ? 1f : 0f));
            Vector3 L = new Vector3(sunPos.x - pc.x, -(sunPos.y - pc.y), pr * 1.2f).normalized;
            if (Event.current.type == EventType.Repaint) RenderPlanet(L, q, Time.unscaledTime);
            float tr = pr / 0.8f;
            Tex(new Rect(pc.x - tr, pc.y - tr, tr * 2f, tr * 2f), planetTex, Color.white);
            if (q >= 3 && s.Bloom)
            {
                // god rays: thin bright streaks from the sun
                Matrix4x4 old = GUI.matrix;
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * 30f + Time.unscaledTime * 3f;
                    GUIUtility.RotateAroundPivot(ang, sunPos);
                    Tex(new Rect(sunPos.x - 260, sunPos.y - 3, 520, 6), gradTex, new Color(1f, 0.9f, 0.7f, 0.12f));
                    GUI.matrix = old;
                }
                Tex(new Rect(sunPos.x - 24, sunPos.y - 24, 48, 48), radialTex, Color.white);
                // lens flare ghosts along the line through the centre
                Vector2 c = new Vector2(r.width * 0.5f, r.height * 0.5f);
                for (int i = 1; i <= 3; i++)
                {
                    Vector2 g = Vector2.Lerp(sunPos, c + (c - sunPos), i / 3.5f);
                    float gs = 18f + i * 14f;
                    Tex(new Rect(g.x - gs, g.y - gs, gs * 2, gs * 2), radialTex, new Color(i == 2 ? 0.5f : 1f, 0.7f, i == 2 ? 1f : 0.6f, 0.12f));
                }
            }
            GUI.EndGroup();
            Scanlines(r, 0.04f);
            DrawStyle(frameStyle, r, new Color(0.3f, 0.95f, 1f, 0.7f));
            GUI.Label(new Rect(r.x + 14, r.y + 8, 300, 18), UITheme.Colored("● LIVE  ПРЕДПРОСМОТР · " + GameSettings.LightNames[q].ToUpper(), UITheme.Teal), holoSmall);
            GUI.Label(new Rect(r.x + 14, r.yMax - 24, r.width - 28, 18), UITheme.Colored("Ведите мышью — солнце и параллакс следуют за курсором", UITheme.Dim), holoSmall);
        }

        Color[] planetPx;
        static Texture2D planetBig;

        void RenderPlanet(Vector3 L, int q, float time) { RenderPlanet(planetTex, L, q, time); }

        void RenderPlanet(Texture2D target, Vector3 L, int q, float time)
        {
            int n = target.width;
            if (planetPx == null || planetPx.Length != n * n) planetPx = new Color[n * n];
            float rot = time * 0.05f;
            Vector3 V = new Vector3(0f, 0f, 1f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // The disc fills 80 % of the texture; the rest is the atmosphere halo.
                    float nx = ((x + 0.5f) / n * 2f - 1f) / 0.8f, ny = ((y + 0.5f) / n * 2f - 1f) / 0.8f;
                    float d2 = nx * nx + ny * ny, rr = Mathf.Sqrt(d2);
                    int i = y * n + x;
                    float lit = Mathf.Clamp01(Vector3.Dot(new Vector3(nx, ny, 0.25f).normalized, L) * 0.9f + 0.15f);
                    float haloA = q >= 2 ? Mathf.Pow(Mathf.Clamp01(1f - (rr - 1f) / 0.25f), 2.2f) * 0.75f * lit : 0f;
                    Color halo = new Color(0.45f, 0.72f, 1f, haloA);
                    if (d2 > 1f) { planetPx[i] = halo; continue; }
                    float nz = Mathf.Sqrt(1f - d2);
                    Vector3 N = new Vector3(nx, ny, nz);
                    float lon = Mathf.Atan2(nx, nz) + rot, lat = Mathf.Asin(ny);
                    float u = lon * 1.6f, v = lat * 1.6f;
                    float h = Fbm(u + 10f, v + 3f, q >= 2 ? 5 : 3);
                    bool land = h > 0.52f;
                    Color albedo = land ? Color.Lerp(new Color(0.28f, 0.42f, 0.2f), new Color(0.62f, 0.52f, 0.36f), Mathf.Clamp01((h - 0.52f) * 5f))
                                        : Color.Lerp(new Color(0.02f, 0.1f, 0.3f), new Color(0.05f, 0.25f, 0.45f), Mathf.Clamp01((h - 0.35f) * 5f));
                    if (Mathf.Abs(lat) > 1.2f) albedo = Color.Lerp(albedo, Color.white, Mathf.Clamp01((Mathf.Abs(lat) - 1.2f) * 6f));
                    float ndl = Vector3.Dot(N, L);
                    Color c;
                    if (q == 0) c = albedo * 0.8f;
                    else
                    {
                        float diff = Mathf.Clamp01(ndl);
                        c = albedo * (diff * 1.15f + 0.03f);
                        if (q >= 2)
                        {
                            if (!land) { Vector3 H2 = (L + V).normalized; c += new Color(1f, 0.9f, 0.75f) * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(N, H2)), 40f) * 0.9f; }
                            float fres = Mathf.Pow(1f - nz, 3f);
                            c += new Color(0.3f, 0.55f, 1f) * fres * Mathf.Clamp01(ndl + 0.35f) * 0.8f;
                        }
                        if (q >= 3)
                        {
                            float cl = Mathf.Clamp01((Fbm(u * 1.4f + time * 0.02f + 50f, v * 2.2f, 4) - 0.5f) * 3f);
                            float shadow = Mathf.Clamp01((Fbm(u * 1.4f + time * 0.02f + 50.05f, v * 2.2f + 0.04f, 4) - 0.5f) * 3f);
                            c *= 1f - shadow * 0.35f * Mathf.Clamp01(ndl);
                            c = Color.Lerp(c, new Color(1f, 1f, 1f) * (Mathf.Clamp01(ndl) * 1.1f + 0.05f), cl * 0.85f);
                            if (ndl < 0f && land && Fbm(u * 6f, v * 6f, 2) > 0.62f) c += new Color(1f, 0.7f, 0.35f) * Mathf.Clamp01(-ndl * 3f) * 0.8f * (1f - cl);
                            c += new Color(0.02f, 0.04f, 0.08f);   // bounce from the atmosphere into the night side
                        }
                    }
                    float edge = Mathf.Clamp01((1f - rr) * n * 0.4f);
                    Color px = Color.Lerp(new Color(halo.r, halo.g, halo.b), c, edge);
                    planetPx[i] = new Color(px.r, px.g, px.b, Mathf.Max(edge, haloA));
                }
            target.SetPixels(planetPx);
            target.Apply(false);
        }

        // ------------------------------------------------------------ main menu

        static readonly string[] MenuLabels = { "НОВАЯ СМЕНА", "ПРОДОЛЖИТЬ", "ЗАГРУЗИТЬ", "РЕДАКТОР ПЕРСОНАЖА", "НАСТРОЙКИ", "СЕТЕВАЯ ИГРА", "ВЫХОД" };
        static readonly string[] MenuSubs = { "Брифинг, экипаж, длина смены", "Последняя роль — сразу на станцию", "Сохранённые персонажи", "Внешность, раса, прошлое", "Графика, звук, управление, экипаж", "Сервер или подключение по IP (LAN, Radmin VPN)", "Отключиться от станции" };
        static readonly string[] MenuIcons = { "▶", "»", "▤", "☺", "≡", "⇄", "✕" };
        static readonly Color[] MenuColors =
        {
            new Color(0.25f, 1f, 0.75f), new Color(0.25f, 0.85f, 1f), new Color(0.35f, 0.6f, 1f), new Color(0.75f, 0.45f, 1f),
            new Color(1f, 0.72f, 0.26f), new Color(0.35f, 1f, 0.45f), new Color(1f, 0.32f, 0.3f),
        };
        const int ExitPanel = 6, NetPanel = 5;
        public const string Version = "v0.38";
        int menuFocusIndex = -1;

        /// <summary>Keyboard navigation of the menu: ↑/↓ (or W/S) move the focus, Enter opens, Esc closes the panel.</summary>
        void MenuKeys()
        {
            Event e = Event.current;
            if (e.type != EventType.KeyDown || transitionT >= 0f) return;
            int n = MenuLabels.Length;
            if (e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.S) { menuFocusIndex = (menuFocusIndex + 1 + n) % n; game.Sound.Hover(); e.Use(); }
            else if (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.W) { menuFocusIndex = (menuFocusIndex - 1 + n) % n; game.Sound.Hover(); e.Use(); }
            else if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && menuFocusIndex >= 0) { Kick("menu" + menuFocusIndex + ".p", 1f); game.Sound.Click(); OpenMenuPanel(menuFocusIndex); e.Use(); }
            else if (e.keyCode == KeyCode.Escape && menuPanel >= 0 && !panelClosing) { panelClosing = true; menuNext = -1; game.Sound.Whoosh(); e.Use(); }
        }

        /// <summary>Slow aurora: soft coloured light blobs drifting behind the menu column, like a modern landing page hero.</summary>
        void DrawAurora(float alpha)
        {
            if (Event.current.type != EventType.Repaint) return;
            float t = Time.unscaledTime;
            Color[] cols = { new Color(0.15f, 0.95f, 1f), new Color(0.65f, 0.3f, 1f), new Color(1f, 0.3f, 0.6f), new Color(0.2f, 1f, 0.6f) };
            for (int i = 0; i < cols.Length; i++)
            {
                float px = W * (0.12f + 0.16f * i) + Mathf.Sin(t * (0.11f + i * 0.03f) + i * 1.7f) * W * 0.08f;
                float py = H * (0.35f + 0.12f * (i % 2)) + Mathf.Cos(t * (0.09f + i * 0.04f) + i) * H * 0.12f;
                float sz = H * (0.55f + 0.12f * Mathf.Sin(t * 0.3f + i));
                Tex(new Rect(px - sz, py - sz, sz * 2f, sz * 2f), radialTex, new Color(cols[i].r, cols[i].g, cols[i].b, 0.075f * alpha));
            }
        }

        int menuPanel = -1, menuNext = -1;
        float panelT, menuIntro;
        bool panelClosing;

        /// <summary>Demo / screenshots: open a menu panel or a settings tab directly.</summary>
        public void DemoOpenPanel(int i) { menuPanel = i; menuNext = -1; panelClosing = false; panelT = 0f; }
        public void DemoSettingsTab(int t) { settingsTab = t; settingsTabSlide = 0f; anims["st.tab"] = t; anims["st.init"] = 1f; }
        public void DemoLoading() { loadingStarted = Time.unscaledTime - 0.9f; }

        void OpenMenuPanel(int i)
        {
            if (i == menuPanel && !panelClosing) { panelClosing = true; menuNext = -1; return; }
            if (menuPanel >= 0) { panelClosing = true; menuNext = i; }
            else { menuPanel = i; panelT = 0f; panelClosing = false; }
            game.Sound.Whoosh();
        }

        void DrawMainMenu()
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            game.Sound.InMenu = true;
            if (Event.current.type == EventType.Repaint) menuIntro += Time.unscaledDeltaTime;

            // Soft shade only on the left so the crew stays visible; screen-edge brackets and a vignette.
            theme.Fill(new Rect(0, 0, W, H), new Color(0.0f, 0.01f, 0.03f, 0.25f));
            for (int i = 0; i < 12; i++) theme.Fill(new Rect(0, 0, W * (0.55f - i * 0.03f), H), new Color(0f, 0.01f, 0.03f, 0.05f));
            DrawAurora(Ease(menuIntro));
            MenuKeys();
            Brackets(new Rect(18, 18, W - 36, H - 36), new Color(0.3f, 0.95f, 1f, 0.35f), 28);
            if (game.Settings.MenuParallax && game.CameraRig != null)
            {
                Vector2 m = Event.current.mousePosition;
                Vector2 rel = new Vector2(m.x / Mathf.Max(1f, W) - 0.5f, 0.5f - m.y / Mathf.Max(1f, H));
                if (!anims.ContainsKey("menu.focus")) { anims["menu.focus"] = 1f; menuFocus = game.CameraRig.FreeFocus; }
                game.CameraRig.FreeFocus = menuFocus + rel * 3f;
            }

            // Title with a chromatic split and an occasional glitch.
            float x = 72, y = H * 0.1f;
            float glitch = Mathf.Repeat(Time.unscaledTime, 4.3f) < 0.12f ? (Mathf.PerlinNoise(Time.unscaledTime * 40f, 0f) - 0.5f) * 14f : 0f;
            float ta = Ease(menuIntro * 1.5f);
            GUI.Label(new Rect(x - 3 + glitch, y, 900, 80), UITheme.Colored("STARFORGE", new Color(1f, 0.2f, 0.4f, 0.55f * ta)), holoTitle);
            GUI.Label(new Rect(x + 3 - glitch, y + 1, 900, 80), UITheme.Colored("STARFORGE", new Color(0.2f, 0.95f, 1f, 0.55f * ta)), holoTitle);
            GUI.Label(new Rect(x, y, 900, 80), UITheme.Colored("STARFORGE", new Color(1f, 1f, 1f, ta)), holoTitle);
            string subFull = "// NTSS BOX STATION · СЕКТОР ЭРИДА · ЦИКЛ 2563";
            int chars = Mathf.Clamp(Mathf.FloorToInt((menuIntro - 0.3f) * 40f), 0, subFull.Length);
            GUI.Label(new Rect(x + 4, y + 72, 700, 22), UITheme.Colored(subFull.Substring(0, chars) + (Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f ? "▌" : ""), UITheme.Teal), holoSmall);

            // The column of plates with a spine and a node at the hovered one.
            float bw = Mathf.Min(410f, W * 0.34f), bh = 56f, gap = 10f;
            y = Mathf.Max(y + 120, H * 0.27f);
            theme.Fill(new Rect(x - 16, y - 6, 2, MenuLabels.Length * (bh + gap)), new Color(0.3f, 0.95f, 1f, 0.25f));
            for (int i = 0; i < MenuLabels.Length; i++)
            {
                Rect r = new Rect(x, y + i * (bh + gap), bw, bh);
                float appear = Mathf.Clamp01((menuIntro - 0.25f - i * 0.07f) * 3f);
                if (r.Contains(Event.current.mousePosition) && Event.current.type == EventType.MouseMove) menuFocusIndex = i;
                bool sel = (menuPanel == i && !panelClosing) || menuFocusIndex == i;
                if (r.Contains(Event.current.mousePosition) || sel)
                {
                    theme.Fill(new Rect(x - 20, r.center.y - 5, 10, 10), MenuColors[i]);
                    theme.Fill(new Rect(x - 10, r.center.y - 1, 10, 2), MenuColors[i]);
                }
                if (HoloPlate("menu" + i, r, MenuIcons[i], MenuLabels[i], MenuSubs[i], MenuColors[i], sel, appear))
                {
                    if (i == 3 && menuPanel == 3 && !panelClosing) { editingSlot = CharacterSlots.Current; StartTransition(() => game.Phase = GamePhase.Creator); }
                    else OpenMenuPanel(i);
                }
            }

            DrawMenuPanel(new Rect(x + bw + 70, y - 10, Mathf.Min(620f, W - (x + bw + 70) - 60), MenuLabels.Length * (bh + gap) + 10));

            // Ticker along the bottom.
            Rect tick = new Rect(0, H - 34, W, 34);
            theme.Fill(tick, new Color(0.01f, 0.03f, 0.06f, 0.75f));
            theme.Fill(new Rect(0, tick.y, W, 1), new Color(0.3f, 0.95f, 1f, 0.4f));
            string ticker = "◉ СВЯЗЬ С ЦЕНТКОМОМ: УСТАНОВЛЕНА    ▲ КОД УГРОЗЫ: ЗЕЛЁНЫЙ    ☺ ЭКИПАЖ НА БОРТУ: " + (game.Sim != null ? game.Sim.Crew.Count : 0) + "    ⚡ ДВИГАТЕЛЬ: В НОРМЕ    ✉ ВНИМАНИЕ: ВЕДЁТСЯ НАБОР В МЕДОТСЕК И ИНЖЕНЕРИЮ    ";
            float tw = holoSmall.CalcSize(new GUIContent(ticker)).x;
            float off = Mathf.Repeat(Time.unscaledTime * 60f, tw);
            GUI.BeginGroup(new Rect(0, tick.y, W - 360, tick.height));
            for (float tx = -off; tx < W; tx += tw) GUI.Label(new Rect(tx + 20, 0, tw, tick.height), UITheme.Colored(ticker, new Color(0.55f, 0.85f, 0.95f)), holoSmall);
            GUI.EndGroup();
            GUI.Label(new Rect(W - 350, tick.y, 340, tick.height), UITheme.Colored(Version + "  ·  ↑↓ Enter Esc", UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
            GUI.Label(new Rect(W - 260, 30, 230, 20), UITheme.Colored(DateTime.Now.ToString("HH:mm:ss") + "  ·  СТАНЦИОННОЕ ВРЕМЯ", UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
        }

        Vector2 menuFocus;

        void DrawMenuPanel(Rect area)
        {
            if (menuPanel < 0) return;
            if (Event.current.type == EventType.Repaint)
            {
                panelT = Mathf.MoveTowards(panelT, panelClosing ? 0f : 1f, Time.unscaledDeltaTime * (panelClosing ? 4f : 3.2f));
                if (panelClosing && panelT <= 0f)
                {
                    menuPanel = menuNext;
                    menuNext = -1;
                    panelClosing = false;
                    panelT = 0f;
                    if (menuPanel < 0) return;
                }
            }
            int i = menuPanel;
            Color acc = MenuColors[i];
            float h = PanelHeight(i, area.height);
            Rect full = new Rect(area.x, area.y + (area.height - h) * 0.5f, area.width, h);
            Rect r;
            float a;
            if (panelClosing)
            {
                // fold into a line: the height goes first, then the line shrinks to a point
                float k = panelT;
                float hk = Mathf.Clamp01((k - 0.35f) / 0.65f), wk = Mathf.Clamp01(k / 0.35f);
                float ph = Mathf.Max(2f, full.height * Ease(hk));
                float pw = full.width * (hk > 0f ? 1f : Ease(wk));
                r = new Rect(full.x + (full.width - pw) * 0.5f, full.center.y - ph * 0.5f, pw, ph);
                a = hk > 0f ? hk : 1f;
            }
            else
            {
                float e = Ease(panelT);
                r = new Rect(full.x + (1f - e) * 40f, full.y, full.width, full.height);
                a = e;
            }
            Block(r);
            DrawStyle(glowStyle2, new Rect(r.x - 18, r.y - 18, r.width + 36, r.height + 36), new Color(acc.r, acc.g, acc.b, 0.25f * a));
            DrawStyle(plateStyle, r, new Color(0.02f, 0.035f, 0.06f, 0.9f * Mathf.Max(a, 0.6f)));
            DrawStyle(frameStyle, r, new Color(acc.r, acc.g, acc.b, Mathf.Max(a, 0.8f)));
            if (r.height < 40f || a < 0.3f) return;
            Scanlines(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), 0.04f);
            Brackets(new Rect(r.x - 6, r.y - 6, r.width + 12, r.height + 12), new Color(acc.r, acc.g, acc.b, 0.6f * a), 14);
            Color oldc = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.BeginGroup(r);
            GUI.Label(new Rect(22, 14, r.width - 44, 26), UITheme.Colored("[0" + (i + 1) + "] ", acc) + Spaced(MenuLabels[i]), holoHead);
            theme.Fill(new Rect(22, 44, r.width - 44, 1), new Color(acc.r, acc.g, acc.b, 0.5f));
            theme.Fill(new Rect(22, 43, 60, 3), acc);
            Rect c = new Rect(22, 58, r.width - 44, r.height - 76);
            switch (i)
            {
                case 0: PanelNewShift(c, acc); break;
                case 1: PanelContinue(c, acc); break;
                case 2: PanelLoad(c, acc); break;
                case 3: PanelEditor(c, acc); break;
                case 4: PanelQuickSettings(c, acc); break;
                case NetPanel: PanelNetwork(c, acc); break;
                case ExitPanel: PanelExit(c, acc); break;
            }
            GUI.EndGroup();
            GUI.color = oldc;
        }

        float PanelHeight(int i, float max)
        {
            switch (i)
            {
                case 1: return Mathf.Min(max, 300f);
                case ExitPanel: return Mathf.Min(max, 230f);
                case 4: return Mathf.Min(max, 360f);
                default: return max;
            }
        }

        void CharacterCard(Rect r, CharacterProfile p, Color acc, int dir)
        {
            DrawStyle(plateStyle, r, new Color(0.04f, 0.07f, 0.11f, 0.85f));
            DrawStyle(frameStyle, r, new Color(acc.r, acc.g, acc.b, 0.5f));
            Sprite[] f = CharacterSprites.Get(p, game.Catalog.Job(p.jobId));
            Rect sp = new Rect(r.x + 8, r.y + (r.height - 80) * 0.5f, 80, 80);
            Tex(new Rect(sp.x - 10, sp.y - 6, 100, 100), radialTex, new Color(acc.r, acc.g, acc.b, 0.25f));
            theme.Sprite(sp, f[Mathf.Clamp(dir, 0, 3)]);
            JobDef j = game.Catalog.Job(p.jobId);
            GUI.Label(new Rect(r.x + 100, r.y + 12, r.width - 110, 22), "<b>" + p.name + "</b>", holoHead);
            GUI.Label(new Rect(r.x + 100, r.y + 36, r.width - 110, 18), UITheme.Colored(SpeciesName(p.species) + " · " + p.age + " лет · " + (p.female ? "женщина" : "мужчина"), UITheme.Dim), holoSmall);
            GUI.Label(new Rect(r.x + 100, r.y + 56, r.width - 110, 18), UITheme.Colored("Роль: " + (j != null ? j.name : "ассистент"), acc), holoSmall);
        }

        void PanelNewShift(Rect c, Color acc)
        {
            GameSettings s = game.Settings;
            GUI.Label(new Rect(c.x, c.y, c.width, 40), "Шаттл прибытия ждёт у причала. Выберите, сколько людей будет на станции и как долго продлится смена — затем должность.", holoLabel);
            float y = c.y + 52;
            game.BotCount = Mathf.RoundToInt(HoloSlider("ns.bots", new Rect(c.x, y, c.width, 40), "ЭКИПАЖ (БОТЫ)", game.BotCount, 0f, 80f, game.BotCount.ToString(), acc));
            y += 52;
            GUI.Label(new Rect(c.x, y, c.width, 18), UITheme.Colored("ДЛИТЕЛЬНОСТЬ СМЕНЫ", UITheme.Dim), holoSmall);
            string[] opts = new string[GameSettings.ShiftChoices.Length];
            for (int i = 0; i < opts.Length; i++) opts[i] = GameSettings.ShiftChoices[i] == 0 ? "∞" : GameSettings.ShiftChoices[i] + " мин";
            int cur = Mathf.Max(0, Array.IndexOf(GameSettings.ShiftChoices, s.ShiftMinutes));
            s.ShiftMinutes = GameSettings.ShiftChoices[Segmented("ns.shift", new Rect(c.x, y + 20, c.width, 30), opts, cur, acc)];
            y += 62;
            s.Threats = HoloToggle("ns.threats", new Rect(c.x, y, c.width, 28), "Случайные угрозы и события (метеориты, поломки, пожары)", s.Threats, acc);
            y += 40;
            CharacterCard(new Rect(c.x, y, c.width, 96), game.Profile, acc, 0);
            if (HoloButton("ns.go", new Rect(c.x, c.yMax - 46, c.width, 46), "ВЫБРАТЬ ДОЛЖНОСТЬ  ▸", acc))
            {
                s.Save();
                game.SaveBotCount();
                StartTransition(() => game.Phase = GamePhase.Jobs);
            }
        }

        void PanelContinue(Rect c, Color acc)
        {
            CharacterProfile p = game.Profile;
            CharacterCard(new Rect(c.x, c.y, c.width, 96), p, acc, 0);
            JobDef j = game.Catalog.Job(p.jobId);
            GUI.Label(new Rect(c.x, c.y + 106, c.width, 40), UITheme.Colored("Быстрый старт: та же роль, тот же персонаж, " + game.BotCount + " человек экипажа. Полное сохранение посреди смены пока не поддерживается.", UITheme.Dim), holoSmall);
            if (HoloButton("ct.go", new Rect(c.x, c.yMax - 46, c.width, 46), "НА СТАНЦИЮ: " + (j != null ? j.name.ToUpper() : "АССИСТЕНТ") + "  ▸", acc))
            {
                game.SelectedJob = j ?? game.Catalog.Job("assistant");
                LaunchShift();
            }
        }

        void PanelLoad(Rect c, Color acc)
        {
            List<CharacterProfile> all = CharacterSlots.All();
            if (all.Count == 0) { GUI.Label(c, UITheme.Colored("Сохранённых персонажей нет. Создайте первого в редакторе.", UITheme.Dim), holoLabel); return; }
            int curSlot = CharacterSlots.Current;
            float y = c.y;
            for (int i = 0; i < all.Count && y + 70 < c.yMax; i++)
            {
                CharacterProfile p = all[i];
                Rect row = new Rect(c.x, y, c.width - 120, 64);
                bool over = row.Contains(Event.current.mousePosition);
                float h = Anim("ld" + i, over || i == curSlot ? 1f : 0f, 8f);
                DrawStyle(plateStyle, row, new Color(0.04f + acc.r * 0.1f * h, 0.07f + acc.g * 0.1f * h, 0.11f + acc.b * 0.1f * h, 0.85f));
                DrawStyle(frameStyle, row, Color.Lerp(new Color(0.25f, 0.4f, 0.5f, 0.5f), acc, h));
                Sprite[] f = CharacterSprites.Get(p, game.Catalog.Job(p.jobId));
                theme.Sprite(new Rect(row.x + 8, row.y + 4, 56, 56), f[0]);
                GUI.Label(new Rect(row.x + 72, row.y + 8, row.width - 80, 22), (i == curSlot ? UITheme.Colored("● ", acc) : "") + "<b>" + p.name + "</b>", holoHead);
                JobDef j = game.Catalog.Job(p.jobId);
                GUI.Label(new Rect(row.x + 72, row.y + 34, row.width - 80, 18), UITheme.Colored(SpeciesName(p.species) + " · " + (j != null ? j.name : "—"), UITheme.Dim), holoSmall);
                if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    CharacterSlots.Select(i);
                    CharacterProfile loaded = CharacterSlots.LoadCurrent();
                    if (loaded != null) game.Profile = loaded;
                    game.Sound.Click();
                    Event.current.Use();
                }
                if (HoloButton("ld.del" + i, new Rect(row.xMax + 10, row.y + 14, 110, 36), "УДАЛИТЬ", UITheme.Red) && all.Count > 1)
                {
                    CharacterSlots.Delete(i);
                    CharacterProfile loaded = CharacterSlots.LoadCurrent();
                    if (loaded != null) game.Profile = loaded;
                }
                y += 72;
            }
        }

        void PanelEditor(Rect c, Color acc)
        {
            CharacterProfile p = game.Profile;
            int dir = (int)(Time.unscaledTime / 1.1f) % 4;
            int[] order = { 0, 2, 1, 3 };
            Rect pv = new Rect(c.x, c.y, Mathf.Min(220f, c.width * 0.42f), Mathf.Min(260f, c.height - 70));
            Tex(new Rect(pv.x - 20, pv.y, pv.width + 40, pv.height), radialTex, new Color(acc.r, acc.g, acc.b, 0.3f));
            theme.Fill(new Rect(pv.x + 20, pv.yMax - 26, pv.width - 40, 2), new Color(acc.r, acc.g, acc.b, 0.6f));
            Tex(new Rect(pv.x + 30, pv.yMax - 34, pv.width - 60, 16), radialTex, new Color(acc.r, acc.g, acc.b, 0.5f));
            Sprite[] f = CharacterSprites.Get(p, game.Catalog.Job(p.jobId));
            float bob = Mathf.Sin(Time.unscaledTime * 2f) * 3f;
            theme.Sprite(new Rect(pv.x + 10, pv.y + bob, pv.width - 20, pv.width - 20), f[order[dir]]);
            float ix = pv.xMax + 20, iw = c.xMax - ix;
            GUI.Label(new Rect(ix, c.y, iw, 26), "<b>" + p.name + "</b>", holoHead);
            string[] lines =
            {
                "РАСА: " + SpeciesName(p.species).ToUpper(),
                "ВОЗРАСТ: " + p.age,
                "ПОЛ: " + (p.female ? "ЖЕНСКИЙ" : "МУЖСКОЙ"),
                "ДОЛЖНОСТЬ: " + (game.Catalog.Job(p.jobId) != null ? game.Catalog.Job(p.jobId).name.ToUpper() : "—"),
            };
            for (int i = 0; i < lines.Length; i++) GUI.Label(new Rect(ix, c.y + 36 + i * 24, iw, 20), UITheme.Colored(lines[i], i % 2 == 0 ? new Color(0.75f, 0.9f, 1f) : UITheme.Dim), holoSmall);
            GUI.Label(new Rect(ix, c.y + 140, iw, 60), UITheme.Colored("Голографический манекен обновляется вместе с персонажем: внешность, одежда отдела, особенности.", UITheme.Dim), holoSmall);
            if (HoloButton("ed.go", new Rect(c.x, c.yMax - 46, c.width, 46), "ОТКРЫТЬ РЕДАКТОР  ▸", acc))
            {
                editingSlot = CharacterSlots.Current;
                StartTransition(() => game.Phase = GamePhase.Creator);
            }
        }

        void PanelQuickSettings(Rect c, Color acc)
        {
            GameSettings s = game.Settings;
            s.MasterVolume = HoloSlider("qs.vol", new Rect(c.x, c.y, c.width, 40), "ОБЩАЯ ГРОМКОСТЬ", s.MasterVolume, 0f, 1f, Mathf.RoundToInt(s.MasterVolume * 100f) + "%", acc);
            AudioListener.volume = s.MasterVolume;
            GUI.Label(new Rect(c.x, c.y + 52, c.width, 18), UITheme.Colored("ОСВЕЩЕНИЕ", UITheme.Dim), holoSmall);
            s.LightQuality = Segmented("qs.light", new Rect(c.x, c.y + 72, c.width, 30), GameSettings.LightNames, s.LightQuality, acc);
            ApplyLiveSettings();
            GUI.Label(new Rect(c.x, c.y + 114, c.width, 18), UITheme.Colored("МАСШТАБ ИНТЕРФЕЙСА", UITheme.Dim), holoSmall);
            string[] sc = new string[GameSettings.UiScales.Length];
            int si = 0;
            for (int i = 0; i < sc.Length; i++) { sc[i] = (GameSettings.UiScales[i] * 100f).ToString("0") + "%"; if (Mathf.Approximately(s.UiScale, GameSettings.UiScales[i])) si = i; }
            s.UiScale = GameSettings.UiScales[Segmented("qs.ui", new Rect(c.x, c.y + 134, c.width, 30), sc, si, acc)];
            if (HoloButton("qs.all", new Rect(c.x, c.yMax - 46, c.width, 46), "ВСЕ НАСТРОЙКИ  ▸", acc))
            {
                s.Save();
                settingsReturn = GamePhase.MainMenu;
                StartTransition(() => { game.Phase = GamePhase.Settings; settingsTabSlide = 1f; });
            }
        }

        void PanelExit(Rect c, Color acc)
        {
            GUI.Label(new Rect(c.x, c.y, c.width, 50), "Отключиться от станции? Экипаж продолжит работу без вас.", holoLabel);
            float bw = (c.width - 14) * 0.5f;
            if (HoloButton("ex.stay", new Rect(c.x, c.yMax - 50, bw, 46), "ОСТАТЬСЯ", UITheme.Teal)) OpenMenuPanel(ExitPanel);
            if (HoloButton("ex.quit", new Rect(c.x + bw + 14, c.yMax - 50, bw, 46), "ВЫЙТИ", acc)) StartTransition(() => Application.Quit());
        }

        // ------------------------------------------------------------ controls

        int sliderDrag = -1;

        float HoloSlider(string id, Rect r, string label, float value, float min, float max, string shown, Color acc)
        {
            int cid = GUIUtility.GetControlID(id.GetHashCode(), FocusType.Passive);
            Rect track = new Rect(r.x, r.y + r.height - 12, r.width, 4);
            Rect hit = new Rect(r.x - 6, r.y + 14, r.width + 12, r.height - 10);
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition)) { GUIUtility.hotControl = cid; e.Use(); sliderDrag = cid; }
            if (GUIUtility.hotControl == cid && (e.type == EventType.MouseDrag || e.type == EventType.MouseDown || e.type == EventType.Used))
                value = Mathf.Lerp(min, max, Mathf.Clamp01((e.mousePosition.x - track.x) / track.width));
            if (GUIUtility.hotControl == cid && e.rawType == EventType.MouseUp) { GUIUtility.hotControl = 0; sliderDrag = -1; }
            float h = Anim(id + ".h", hit.Contains(e.mousePosition) || GUIUtility.hotControl == cid ? 1f : 0f, 8f);
            float k = Mathf.InverseLerp(min, max, value);
            GUI.Label(new Rect(r.x, r.y, r.width, 18), UITheme.Colored(label, Color.Lerp(UITheme.Dim, Color.white, h)), holoSmall);
            GUI.Label(new Rect(r.x, r.y, r.width, 18), UITheme.Colored(shown, acc), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
            theme.Fill(track, new Color(0.12f, 0.2f, 0.27f, 1f));
            for (int t = 1; t < 10; t++) theme.Fill(new Rect(track.x + track.width * t / 10f, track.y - 3, 1, 3), new Color(0.3f, 0.5f, 0.6f, 0.5f));
            theme.Fill(new Rect(track.x, track.y, track.width * k, track.height), acc);
            Tex(new Rect(track.x + track.width * k - 16, track.y - 14, 32, 32), radialTex, new Color(acc.r, acc.g, acc.b, 0.4f + 0.5f * h));
            if (e.type == EventType.Repaint)
            {
                Matrix4x4 old = GUI.matrix;
                Vector2 c = new Vector2(track.x + track.width * k, track.center.y);
                GUIUtility.RotateAroundPivot(45f, c);
                float s = 9f + 3f * h;
                theme.Fill(new Rect(c.x - s * 0.5f, c.y - s * 0.5f, s, s), Color.white);
                GUI.matrix = old;
            }
            return value;
        }

        int Segmented(string id, Rect r, string[] options, int index, Color acc)
        {
            float w = r.width / options.Length;
            float sel = Anim(id + ".x", index, 10f);
            if (!anims.ContainsKey(id + ".init")) { anims[id + ".init"] = 1f; anims[id + ".x"] = index; sel = index; }
            DrawStyle(plateStyle, r, new Color(0.03f, 0.06f, 0.09f, 0.85f));
            Rect hl = new Rect(r.x + sel * w + 2, r.y + 2, w - 4, r.height - 4);
            if (index >= 0)
            {
                DrawStyle(glowStyle2, new Rect(hl.x - 10, hl.y - 10, hl.width + 20, hl.height + 20), new Color(acc.r, acc.g, acc.b, 0.35f));
                DrawStyle(plateStyle, hl, new Color(acc.r * 0.45f, acc.g * 0.45f, acc.b * 0.45f, 0.95f));
            }
            DrawStyle(frameStyle, r, new Color(0.3f, 0.5f, 0.6f, 0.5f));
            for (int i = 0; i < options.Length; i++)
            {
                Rect b = new Rect(r.x + i * w, r.y, w, r.height);
                bool over = b.Contains(Event.current.mousePosition);
                GUI.Label(b, UITheme.Colored(options[i], i == index ? Color.white : over ? new Color(0.8f, 0.95f, 1f) : UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter, wordWrap = false });
                if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0) { index = i; game.Sound.Click(); Event.current.Use(); }
            }
            return index;
        }

        bool HoloToggle(string id, Rect r, string label, bool value, Color acc)
        {
            float k = Anim(id + ".k", value ? 1f : 0f, 7f);
            if (!anims.ContainsKey(id + ".init")) { anims[id + ".init"] = 1f; anims[id + ".k"] = value ? 1f : 0f; k = value ? 1f : 0f; }
            Rect sw = new Rect(r.x, r.y + (r.height - 18) * 0.5f, 40, 18);
            bool over = r.Contains(Event.current.mousePosition);
            DrawStyle(plateStyle, sw, Color.Lerp(new Color(0.1f, 0.15f, 0.2f, 1f), new Color(acc.r * 0.6f, acc.g * 0.6f, acc.b * 0.6f, 1f), k));
            DrawStyle(frameStyle, sw, Color.Lerp(new Color(0.3f, 0.45f, 0.55f, 0.7f), acc, Mathf.Max(k, over ? 0.6f : 0f)));
            Rect knob = new Rect(sw.x + 3 + k * 20f, sw.y + 3, 14, 12);
            theme.Fill(knob, Color.Lerp(new Color(0.55f, 0.65f, 0.72f), Color.white, k));
            if (k > 0.05f) Tex(new Rect(knob.center.x - 14, knob.center.y - 14, 28, 28), radialTex, new Color(acc.r, acc.g, acc.b, 0.5f * k));
            GUI.Label(new Rect(sw.xMax + 12, r.y, r.width - 52, r.height), UITheme.Colored(label, over ? Color.white : new Color(0.8f, 0.88f, 0.95f)), holoLabel);
            if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0) { value = !value; game.Sound.Click(); Event.current.Use(); }
            return value;
        }

        // ------------------------------------------------------------ settings console

        static readonly string[] HoloTabs = { "ГРАФИКА", "ЗВУК", "УПРАВЛЕНИЕ", "ИНТЕРФЕЙС", "ЭКИПАЖ", "МИР" };
        static readonly string[] HoloTabIcons = { "◈", "♫", "⌨", "▣", "◉", "✦" };
        float settingsTabSlide;
        int prevSettingsTab, rebinding = -1;
        Vector2 settingsScroll;

        /// <summary>Applies everything that can change while the settings are open (sound, light, interface).</summary>
        void ApplyLiveSettings()
        {
            GameSettings s = game.Settings;
            AudioListener.volume = s.MasterVolume;
            game.Sound.Volume = s.SfxVolume;
            game.Sound.MusicVolume = s.MusicVolume;
            game.Sound.AmbientVolume = s.AmbientVolume;
            game.Sound.RadioVolume = s.RadioVolume;
            UITheme.PanelAlpha = s.WindowOpacity;
            if (!Mathf.Approximately(UITheme.FontScale, s.TextScale)) { UITheme.FontScale = s.TextScale; theme = new UITheme(); holoHead = null; EnsureHoloStyles(); }
            if (game.Renderer != null)
            {
                bool dirty = game.Renderer.LightQuality != s.LightQuality || game.Renderer.Bloom != s.Bloom;
                game.Renderer.LightQuality = s.LightQuality;
                game.Renderer.LightingEnabled = s.LightQuality > 0;
                game.Renderer.Bloom = s.Bloom;
                game.Renderer.GasOverlay = s.GasFx;
                if (game.Post != null) { game.Post.Quality = s.LightQuality; game.Post.Bloom = s.Bloom; }
                if (dirty && game.Sim != null) game.Sim.PowerDirty = true;
            }
            if (game.Sim != null)
            {
                game.Sim.EventRate = s.EventRate;
                game.Sim.AiLevel = s.AiLevel;
                game.Sim.Threats = s.Threats;
                game.Sim.ShiftMinutes = s.ShiftMinutes;
            }
        }

        void DrawSettings()
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            GameSettings s = game.Settings;
            theme.Fill(new Rect(0, 0, W, H), new Color(0.0f, 0.01f, 0.025f, 0.72f));
            if (Event.current.type == EventType.Repaint) settingsTabSlide = Mathf.MoveTowards(settingsTabSlide, 0f, Time.unscaledDeltaTime * 4f);
            float open = Ease(1f - Mathf.Clamp01(Mathf.Abs(settingsTabSlide) - 0f));
            Rect r = new Rect(40, 34, W - 80, H - 68);
            Block(r);
            Color acc = new Color(0.3f, 0.95f, 1f);
            DrawStyle(glowStyle2, new Rect(r.x - 20, r.y - 20, r.width + 40, r.height + 40), new Color(acc.r, acc.g, acc.b, 0.18f));
            DrawStyle(plateStyle, r, new Color(0.015f, 0.03f, 0.05f, 0.92f));
            DrawStyle(frameStyle, r, new Color(acc.r, acc.g, acc.b, 0.75f));
            Scanlines(r, 0.035f);
            Brackets(new Rect(r.x - 8, r.y - 8, r.width + 16, r.height + 16), new Color(acc.r, acc.g, acc.b, 0.5f), 22);
            GUI.Label(new Rect(r.x + 28, r.y + 16, 600, 30), "<size=24>" + Spaced("НАСТРОЙКИ") + "</size>" + UITheme.Colored("   // SYSTEM CONFIG", UITheme.Dim), holoHead);

            // Tabs with a sliding highlight.
            float tw = Mathf.Min(170f, (r.width - 56) / HoloTabs.Length), tx = r.x + 28, ty = r.y + 60;
            float hx = Anim("st.tab", settingsTab, 9f);
            if (!anims.ContainsKey("st.init")) { anims["st.init"] = 1f; anims["st.tab"] = settingsTab; hx = settingsTab; }
            theme.Fill(new Rect(tx, ty + 40, tw * HoloTabs.Length, 1), new Color(acc.r, acc.g, acc.b, 0.35f));
            Rect hl = new Rect(tx + hx * tw, ty, tw, 40);
            Tex(new Rect(hl.x, hl.y, hl.width, hl.height), gradTex, new Color(acc.r, acc.g, acc.b, 0.22f));
            theme.Fill(new Rect(hl.x + 10, ty + 38, tw - 20, 3), acc);
            Tex(new Rect(hl.center.x - 50, ty + 26, 100, 28), radialTex, new Color(acc.r, acc.g, acc.b, 0.5f));
            for (int i = 0; i < HoloTabs.Length; i++)
            {
                Rect b = new Rect(tx + i * tw, ty, tw, 40);
                bool over = b.Contains(Event.current.mousePosition);
                GUI.Label(b, UITheme.Colored(HoloTabIcons[i] + "  " + Spaced(HoloTabs[i]), i == settingsTab ? Color.white : over ? new Color(0.8f, 0.95f, 1f) : UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter, fontSize = 13 });
                if (over && Event.current.type == EventType.MouseDown && Event.current.button == 0 && i != settingsTab)
                {
                    settingsTabSlide = i > settingsTab ? 1f : -1f;
                    prevSettingsTab = settingsTab;
                    settingsTab = i;
                    rebinding = -1;
                    game.Sound.Whoosh();
                    Event.current.Use();
                }
            }
            if (settingsTab >= HoloTabs.Length) settingsTab = 0;

            // Content slides in from the side of the new tab.
            Rect content = new Rect(r.x + 28, ty + 60, r.width - 56, r.height - (ty - r.y) - 140);
            float slide = Ease(1f - Mathf.Abs(settingsTabSlide)) ;
            Rect cc = new Rect(content.x + settingsTabSlide * 80f, content.y, content.width, content.height);
            Color oldc = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(slide + 0.05f) * open);
            GUI.BeginGroup(cc);
            Rect c = new Rect(0, 0, cc.width, cc.height);
            switch (settingsTab)
            {
                case 0: TabGraphics(c, s); break;
                case 1: TabSound(c, s); break;
                case 2: TabControls(c, s); break;
                case 3: TabInterface(c, s); break;
                case 4: TabAI(c, s); break;
                case 5: TabWorld(c, s); break;
            }
            GUI.EndGroup();
            GUI.color = oldc;
            ApplyLiveSettings();

            float by = r.yMax - 66;
            theme.Fill(new Rect(r.x + 28, by - 12, r.width - 56, 1), new Color(acc.r, acc.g, acc.b, 0.3f));
            if (HoloButton("st.reset", new Rect(r.x + 28, by, 200, 44), "ПО УМОЛЧАНИЮ", UITheme.Amber)) ResetTab(settingsTab, s);
            if (HoloButton("st.back", new Rect(r.xMax - 470, by, 210, 44), "НАЗАД", new Color(0.5f, 0.65f, 0.8f)))
            {
                GameSettings fresh = GameSettings.Load();
                game.Settings.MasterVolume = fresh.MasterVolume;   // leave without saving: sound returns as it was
                StartTransition(() => game.Phase = settingsReturn);
            }
            if (HoloButton("st.save", new Rect(r.xMax - 248, by, 220, 44), "ПРИМЕНИТЬ  ✓", acc))
            {
                s.Apply();
                s.Save();
                game.SaveBotCount();
                StartTransition(() => game.Phase = settingsReturn);
            }
        }

        void ResetTab(int tab, GameSettings s)
        {
            GameSettings d = new GameSettings();
            switch (tab)
            {
                case 0: s.LightQuality = d.LightQuality; s.Bloom = d.Bloom; s.GasFx = d.GasFx; s.MenuParallax = d.MenuParallax; s.VSync = d.VSync; s.ShowOverlays = d.ShowOverlays; break;
                case 1: s.MasterVolume = d.MasterVolume; s.MusicVolume = d.MusicVolume; s.SfxVolume = d.SfxVolume; s.AmbientVolume = d.AmbientVolume; s.RadioVolume = d.RadioVolume; break;
                case 2: Keybinds.Reset(); s.WheelSensitivity = 1f; break;
                case 3: s.UiScale = d.UiScale; s.TextScale = 1f; s.WindowOpacity = d.WindowOpacity; break;
                case 4: game.BotCount = 30; s.EventRate = 1f; s.AiLevel = 1; break;
                case 5: s.ShiftMinutes = 0; s.Threats = true; break;
            }
            game.Sound.Click();
        }

        void Caption(Rect r, string text) { GUI.Label(r, UITheme.Colored(text, UITheme.Dim), holoSmall); }

        void TabGraphics(Rect c, GameSettings s)
        {
            Color acc = new Color(0.3f, 0.95f, 1f);
            float lw = Mathf.Min(460f, c.width * 0.44f), x = c.x, y = c.y;
            Caption(new Rect(x, y, lw, 18), "РАЗРЕШЕНИЕ · сейчас " + Screen.width + "×" + Screen.height);
            List<Vector2> sizes = ResolutionChoices();
            if (sizes.Count > 8) sizes = sizes.GetRange(sizes.Count - 8, 8);
            string[] rs = new string[sizes.Count];
            int ri = 0;
            for (int i = 0; i < sizes.Count; i++) { rs[i] = (int)sizes[i].x + "×" + (int)sizes[i].y; if (Screen.width == (int)sizes[i].x && Screen.height == (int)sizes[i].y) ri = i; }
            int half = (rs.Length + 1) / 2;
            string[] r1 = new string[half], r2 = new string[rs.Length - half];
            Array.Copy(rs, r1, half); Array.Copy(rs, half, r2, 0, r2.Length);
            int n1 = Segmented("g.res1", new Rect(x, y + 20, lw, 28), r1, ri < half ? ri : -1, acc);
            int n2 = r2.Length > 0 ? Segmented("g.res2", new Rect(x, y + 52, lw, 28), r2, ri >= half ? ri - half : -1, acc) : -1;
            int pick = n1 >= 0 && n1 != (ri < half ? ri : -1) ? n1 : n2 >= 0 && n2 != (ri >= half ? ri - half : -1) ? half + n2 : -1;
            if (pick >= 0) { s.ResWidth = (int)sizes[pick].x; s.ResHeight = (int)sizes[pick].y; s.Apply(); }
            y += 92;
            Caption(new Rect(x, y, lw, 18), "КАЧЕСТВО");
            string[] qn = QualitySettings.names;
            if (qn.Length > 6) { string[] t = new string[6]; Array.Copy(qn, qn.Length - 6, t, 0, 6); qn = t; }
            int qoff = QualitySettings.names.Length - qn.Length;
            int qi = Mathf.Clamp((s.Quality < 0 ? QualitySettings.GetQualityLevel() : s.Quality) - qoff, 0, qn.Length - 1);
            int nq = Segmented("g.q", new Rect(x, y + 20, lw, 28), qn, qi, acc);
            if (nq != qi) { s.Quality = nq + qoff; s.Apply(); }
            y += 62;
            Caption(new Rect(x, y, lw, 18), "ОСВЕЩЕНИЕ");
            s.LightQuality = Segmented("g.light", new Rect(x, y + 20, lw, 30), GameSettings.LightNames, s.LightQuality, acc);
            string[] lightHint = { "Без освещения: всё равномерно серое.", "Свет ламп без теней и затенения углов.", "Мягкие тени стен, затенение углов (AO), подсветка ламп.", "Отражённый свет: цвет ламп растекается по полу и за углы, длиннее лучи, глубже тени." };
            GUI.Label(new Rect(x, y + 54, lw, 34), UITheme.Colored(lightHint[s.LightQuality], new Color(0.65f, 0.8f, 0.9f)), holoSmall);
            y += 94;
            Caption(new Rect(x, y, lw, 18), "ЭФФЕКТЫ");
            s.Bloom = HoloToggle("g.bloom", new Rect(x, y + 20, lw, 26), "Свечение ламп и бликов (bloom)", s.Bloom, acc);
            s.GasFx = HoloToggle("g.gas", new Rect(x, y + 50, lw, 26), "Газы, огонь, разгерметизация", s.GasFx, acc);
            s.MenuParallax = HoloToggle("g.par", new Rect(x, y + 80, lw, 26), "Параллакс в меню", s.MenuParallax, acc);
            s.ShowOverlays = HoloToggle("g.bob", new Rect(x, y + 110, lw, 26), "Покачивание при ходьбе", s.ShowOverlays, acc);
            bool fs = HoloToggle("g.fs", new Rect(x, y + 140, lw, 26), "Полный экран", s.Fullscreen, acc);
            if (fs != s.Fullscreen) { s.Fullscreen = fs; s.Apply(); }
            s.VSync = HoloToggle("g.vs", new Rect(x, y + 170, lw, 26), "Вертикальная синхронизация", s.VSync, acc);
            s.ScreenShake = HoloToggle("g.shake", new Rect(x, y + 200, lw, 26), "Тряска экрана (взрывы, удары)", s.ScreenShake, acc);
            bool k3 = HoloToggle("g.kits", new Rect(x, y + 230, lw, 26), "3D-машины (модели под спрайтами; со следующей смены)", StationRenderer.Use3D, acc);
            if (k3 != StationRenderer.Use3D) { StationRenderer.Use3D = k3; PlayerPrefs.SetInt("sf.kits3d2", k3 ? 1 : 0); PlayerPrefs.Save(); }
            Rect pv = new Rect(x + lw + 30, c.y, c.width - lw - 30, c.height);
            DrawSpacePreview(pv, s);
        }

        void TabSound(Rect c, GameSettings s)
        {
            Color acc = new Color(1f, 0.72f, 0.26f);
            float w = Mathf.Min(620f, c.width * 0.6f), y = c.y;
            s.MasterVolume = HoloSlider("s.master", new Rect(c.x, y, w, 40), "ОБЩАЯ ГРОМКОСТЬ", s.MasterVolume, 0f, 1f, Pct(s.MasterVolume), acc); y += 56;
            s.MusicVolume = HoloSlider("s.music", new Rect(c.x, y, w, 40), "МУЗЫКА", s.MusicVolume, 0f, 1f, Pct(s.MusicVolume), acc); y += 56;
            s.SfxVolume = HoloSlider("s.sfx", new Rect(c.x, y, w, 40), "ЭФФЕКТЫ (бой, шлюзы, шаги)", s.SfxVolume, 0f, 1f, Pct(s.SfxVolume), acc); y += 56;
            s.AmbientVolume = HoloSlider("s.amb", new Rect(c.x, y, w, 40), "ОКРУЖЕНИЕ (гул станции, вентиляция)", s.AmbientVolume, 0f, 1f, Pct(s.AmbientVolume), acc); y += 56;
            s.RadioVolume = HoloSlider("s.radio", new Rect(c.x, y, w, 40), "РАЦИЯ (сигнал входящего сообщения)", s.RadioVolume, 0f, 1f, Pct(s.RadioVolume), acc); y += 64;
            if (HoloButton("s.test", new Rect(c.x, y, 280, 40), "ПРОВЕРИТЬ РАЦИЮ", acc)) game.Sound.RadioBeep();
            // A live equaliser that reacts to the volumes.
            Rect eq = new Rect(c.x + w + 40, c.y, c.width - w - 40, 300);
            if (eq.width > 120f)
            {
                DrawStyle(frameStyle, eq, new Color(acc.r, acc.g, acc.b, 0.5f));
                int bars = 24;
                float bw = (eq.width - 30) / bars;
                float[] lv = { s.MusicVolume, s.SfxVolume, s.AmbientVolume, s.RadioVolume };
                for (int i = 0; i < bars; i++)
                {
                    float v = lv[i * 4 / bars] * s.MasterVolume * (0.35f + 0.65f * Mathf.PerlinNoise(i * 0.7f, Time.unscaledTime * 2.2f));
                    float hgt = (eq.height - 60) * v;
                    theme.Fill(new Rect(eq.x + 15 + i * bw, eq.yMax - 30 - hgt, bw - 3, hgt), Color.Lerp(acc, new Color(1f, 0.3f, 0.3f), v));
                }
                string[] names = { "МУЗЫКА", "ЭФФЕКТЫ", "ОКРУЖЕНИЕ", "РАЦИЯ" };
                for (int i = 0; i < 4; i++) GUI.Label(new Rect(eq.x + 15 + i * (eq.width - 30) / 4f, eq.yMax - 26, (eq.width - 30) / 4f, 18), UITheme.Colored(names[i], UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter });
            }
        }

        static string Pct(float v) { return Mathf.RoundToInt(v * 100f) + "%"; }

        Vector2 kbScroll;

        static bool IsModifierKey(KeyCode k)
        {
            return k == KeyCode.LeftShift || k == KeyCode.RightShift || k == KeyCode.LeftControl || k == KeyCode.RightControl
                || k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.LeftCommand || k == KeyCode.RightCommand || k == KeyCode.AltGr;
        }

        void TabControls(Rect c, GameSettings s)
        {
            Color acc = new Color(0.75f, 0.45f, 1f);
            Event e = Event.current;
            // Rebinding: the first non-modifier key, with the modifiers held at that moment (Shift+E, Ctrl+G like in BM).
            if (rebinding >= 0 && e.type == EventType.KeyDown && e.keyCode != KeyCode.None && !IsModifierKey(e.keyCode))
            {
                int m = (e.shift ? Keybinds.Shift : 0) | (e.control ? Keybinds.Ctrl : 0) | (e.alt ? Keybinds.Alt : 0);
                if (e.keyCode == KeyCode.Backspace) Keybinds.Set(Keybinds.Actions[rebinding], KeyCode.None, 0);
                else if (e.keyCode != KeyCode.Escape) Keybinds.Set(Keybinds.Actions[rebinding], e.keyCode, m);
                rebinding = -1;
                game.Sound.Click();
                e.Use();
            }
            float listW = c.width * 0.66f;
            Rect view = new Rect(c.x, c.y, listW, c.height - 10);
            const float rowH = 32f;
            int groups = 0;
            foreach (string g in Keybinds.Groups) if (g.Length > 0) groups++;
            float total = Keybinds.Actions.Length * rowH + groups * 30f;
            kbScroll = GUI.BeginScrollView(view, kbScroll, new Rect(0, 0, listW - 20, total));
            float y = 0f;
            for (int i = 0; i < Keybinds.Actions.Length; i++)
            {
                if (Keybinds.Groups[i].Length > 0)
                {
                    GUI.Label(new Rect(4, y + 6, listW - 30, 22), Spaced(Keybinds.Groups[i].ToUpper()), holoSmall);
                    theme.Fill(new Rect(4, y + 27, listW - 30, 1), new Color(acc.r, acc.g, acc.b, 0.5f));
                    y += 30f;
                }
                Rect rr = new Rect(4, y, listW - 30, rowH - 4);
                bool over = rr.Contains(e.mousePosition);
                float h = Anim("kb" + i, over || rebinding == i ? 1f : 0f, 8f);
                theme.Fill(new Rect(rr.x, rr.yMax - 1, rr.width, 1), new Color(acc.r, acc.g, acc.b, 0.12f + 0.4f * h));
                GUI.Label(new Rect(rr.x + 4, rr.y, rr.width - 190, rr.height), UITheme.Colored(Keybinds.Names[i], Color.Lerp(new Color(0.8f, 0.88f, 0.95f), Color.white, h)), holoLabel);
                Rect key = new Rect(rr.xMax - 180, rr.y + 1, 180, rr.height - 2);
                bool waiting = rebinding == i;
                string txt = waiting ? (Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.4f ? "НАЖМИТЕ…" : "") : Keybinds.Label(Keybinds.Actions[i]);
                if (HoloButton("kbk" + i, key, txt, waiting ? UITheme.Amber : acc)) rebinding = waiting ? -1 : i;
                y += rowH;
            }
            GUI.EndScrollView();
            float rx = c.x + listW + 24, rw = c.width - listW - 24;
            s.WheelSensitivity = HoloSlider("c.wheel", new Rect(rx, c.y, rw, 40), "ЧУВСТВИТЕЛЬНОСТЬ КОЛЕСА", s.WheelSensitivity, 0.3f, 3f, s.WheelSensitivity.ToString("0.0") + "×", acc);
            GUI.Label(new Rect(rx, c.y + 56, rw, c.height - 60), UITheme.Colored(
                "Раскладка BlueMoon (бросок G, сопротивление R и лечь B — свои).\n\n" +
                "<b>Мышь</b>\nShift+ЛКМ — осмотреть\nShift+СКМ — указать\nСКМ — сменить руку\nCtrl+ЛКМ — тащить\nCtrl+ПКМ — положить в точку курсора\nAlt+клик — особое действие / список клетки\nПКМ — что можно сделать\nКолесо — часть тела\n\n" +
                "<b>Постоянные</b>\n1–4 — интенты, Ctrl+WASD — повернуться, Shift — шаг/бег, Delete — перестать тащить, ; — общая рация, ~ — консоль.\n\n" +
                "Клик по клавише и новое сочетание; Backspace — снять, Esc — отмена.", UITheme.Dim), holoSmall);
        }

        void TabInterface(Rect c, GameSettings s)
        {
            Color acc = new Color(0.25f, 1f, 0.75f);
            float w = Mathf.Min(560f, c.width * 0.5f), y = c.y;
            Caption(new Rect(c.x, y, w, 18), "МАСШТАБ HUD");
            string[] sc = new string[GameSettings.UiScales.Length];
            int si = 0;
            for (int i = 0; i < sc.Length; i++) { sc[i] = (GameSettings.UiScales[i] * 100f).ToString("0") + "%"; if (Mathf.Approximately(s.UiScale, GameSettings.UiScales[i])) si = i; }
            s.UiScale = GameSettings.UiScales[Segmented("i.ui", new Rect(c.x, y + 20, w, 30), sc, si, acc)];
            y += 66;
            float ts = HoloSlider("i.text", new Rect(c.x, y, w, 40), "РАЗМЕР ТЕКСТА", s.TextScale, 0.85f, 1.3f, Pct(s.TextScale), acc);
            if (GUIUtility.hotControl == 0) s.TextScale = Mathf.Round(ts * 20f) / 20f; else s.TextScale = ts;
            y += 56;
            s.WindowOpacity = HoloSlider("i.op", new Rect(c.x, y, w, 40), "ПРОЗРАЧНОСТЬ ОКОН", s.WindowOpacity, 0.5f, 1f, Pct(s.WindowOpacity), acc);
            y += 64;
            GUI.Label(new Rect(c.x, y, w, 20), UITheme.Colored("ЭМОУТ В КРИТИЧЕСКОМ СОСТОЯНИИ", UITheme.Dim), holoSmall);
            s.CritEmote = GUI.TextField(new Rect(c.x, y + 22, w, 28), s.CritEmote ?? "", 80, theme.Field);
            GUI.Label(new Rect(c.x, y + 58, w, 20), UITheme.Colored("ЭМОУТ СМЕРТИ (пусто — «Его тело застывает…»)", UITheme.Dim), holoSmall);
            s.DeathEmote = GUI.TextField(new Rect(c.x, y + 80, w, 28), s.DeathEmote ?? "", 120, theme.Field);
            // Preview of a window with the chosen opacity and text size.
            Rect pv = new Rect(c.x + w + 40, c.y, Mathf.Min(420f, c.width - w - 40), 220);
            if (pv.width > 160f)
            {
                theme.Panel(pv, "Пример окна", UITheme.Teal);
                GUI.Label(new Rect(pv.x + 16, pv.y + 46, pv.width - 32, 160), "Так будут выглядеть окна консолей, инвентаря и чата.\n" + UITheme.Colored("[Общий] Инженер Ли: APC в баре обесточен.", new Color(0.3f, 0.9f, 0.5f)), theme.Label);
            }
        }

        void TabAI(Rect c, GameSettings s)
        {
            Color acc = new Color(1f, 0.45f, 0.75f);
            float w = Mathf.Min(620f, c.width * 0.6f), y = c.y;
            game.BotCount = Mathf.RoundToInt(HoloSlider("a.bots", new Rect(c.x, y, w, 40), "КОЛИЧЕСТВО NPC", game.BotCount, 0f, 80f, game.BotCount.ToString(), acc));
            GUI.Label(new Rect(c.x, y + 40, w, 18), UITheme.Colored("Боты занимают свободные должности. Больше 50 — заметная нагрузка.", UITheme.Dim), holoSmall);
            y += 70;
            s.EventRate = HoloSlider("a.ev", new Rect(c.x, y, w, 40), "ЧАСТОТА СОБЫТИЙ", s.EventRate, 0.25f, 3f, s.EventRate.ToString("0.0#") + "×", acc);
            GUI.Label(new Rect(c.x, y + 40, w, 18), UITheme.Colored("В среднем одно событие раз в " + Mathf.RoundToInt(82f / s.EventRate) + " с.", UITheme.Dim), holoSmall);
            y += 70;
            Caption(new Rect(c.x, y, w, 18), "СЛОЖНОСТЬ ПОВЕДЕНИЯ");
            s.AiLevel = Segmented("a.lvl", new Rect(c.x, y + 20, w, 30), GameSettings.AiNames, s.AiLevel, acc);
            string[] hint = { "Работа и отдых: меньше разговоров, никаких выходок.", "Работа, отдых, общение, романы, мелкие нарушения — как на обычной смене.", "Экипаж болтлив и непредсказуем: чаще шалости, драки, свидания и вызовы СБ." };
            GUI.Label(new Rect(c.x, y + 54, w, 36), UITheme.Colored(hint[s.AiLevel], new Color(0.85f, 0.75f, 0.9f)), holoSmall);
        }

        void TabWorld(Rect c, GameSettings s)
        {
            Color acc = new Color(0.35f, 0.6f, 1f);
            float w = Mathf.Min(620f, c.width * 0.6f), y = c.y;
            Caption(new Rect(c.x, y, w, 18), "ДЛИТЕЛЬНОСТЬ СМЕНЫ (после неё прилетает эвакуационный шаттл)");
            string[] opts = new string[GameSettings.ShiftChoices.Length];
            for (int i = 0; i < opts.Length; i++) opts[i] = GameSettings.ShiftChoices[i] == 0 ? "БЕЗ КОНЦА" : GameSettings.ShiftChoices[i] + " МИН";
            int cur = Mathf.Max(0, Array.IndexOf(GameSettings.ShiftChoices, s.ShiftMinutes));
            s.ShiftMinutes = GameSettings.ShiftChoices[Segmented("w.shift", new Rect(c.x, y + 20, w, 30), opts, cur, acc)];
            y += 70;
            s.Threats = HoloToggle("w.threats", new Rect(c.x, y, w, 28), "Угрозы: метеориты, пожары, поломки, утечки, агенты InteQ", s.Threats, acc);
            y += 40;
            Caption(new Rect(c.x, y, w, 18), "ВЫ — АГЕНТ InteQ (предатель BM)");
            s.PlayerAntag = Segmented("w.antag", new Rect(c.x, y + 20, w, 30), new[] { "НИКОГДА", "ИНОГДА (20%)", "ВСЕГДА" }, s.PlayerAntag, acc);
            y += 64;
            GUI.Label(new Rect(c.x, y, w, 60), UITheme.Colored("Автосохранение появится вместе с сохранением смены целиком — сейчас между запусками сохраняются персонажи и настройки.", UITheme.Dim), holoSmall);
        }
    }
}
