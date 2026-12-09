using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Particles for the violent things (on top of BM's sprites the renderer already draws):
    ///   - explosions: a white flash that lights the room, a rolling fireball of glowing puffs, burning embers flung out
    ///     and slowing, a dust ring along the ground, a column of dark smoke that rises and spreads for seconds, and a
    ///     scorch mark left on the floor;
    ///   - fire: embers rising off burning tiles, smoke above them, the flames' flickering light on the walls;
    ///   - shots: the muzzle flash lighting the shooter's surroundings, a wisp of gun smoke, a hot streak along the
    ///     tracer, sparks and dust where the shot lands;
    ///   - sparks of any kind: streaks that fly and fade.
    /// Emissive particles (fire, sparks, flash) are drawn above the light map, smoke and dust below it, so a smoke cloud in
    /// a dark room is dark. Engine-agnostic sprites, one pool, a cap on how many live at once.
    /// </summary>
    public class VfxView : MonoBehaviour
    {
        struct P
        {
            public Vector2 Pos, Vel;
            public float Age, Life, Size0, Size1, Rot, Spin, Drag, Rise;
            public Color C0, C1;
            public bool Glow, Streak;
        }

        const int Max = 1400;
        readonly P[] parts = new P[Max];
        int count;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();
        readonly List<KeyValuePair<Vector2, float>> scorch = new List<KeyValuePair<Vector2, float>>();
        readonly List<SpriteRenderer> scorchViews = new List<SpriteRenderer>();
        StationSim sim;
        StationRenderer renderer_;
        Material additive, alpha;
        Sprite puff, soft, streak, mark;
        System.Random rnd = new System.Random(4242);
        float fireEmitAt;

        public static bool Enabled = true;

        public void Bind(StationSim s, StationRenderer r, Material add, Material blend)
        {
            if (sim != null) sim.EffectAdded -= OnEffect;
            sim = s;
            renderer_ = r;
            additive = add;
            alpha = blend;
            count = 0;
            scorch.Clear();
            if (sim != null) sim.EffectAdded += OnEffect;
            if (puff == null) MakeSprites();
        }

        void OnDestroy() { if (sim != null) sim.EffectAdded -= OnEffect; }

        float R() { return (float)rnd.NextDouble(); }
        Vector2 RDir() { float a = R() * Mathf.PI * 2f; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }

        /// <summary>The sprites, made once: a lumpy smoke puff (fractal noise in a soft disc), a soft round glow, a
        /// streak for sparks, and a scorch mark.</summary>
        void MakeSprites()
        {
            puff = Make(64, (x, y) =>
            {
                float dx = x - 0.5f, dy = y - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float n = Mathf.PerlinNoise(x * 4f + 3.1f, y * 4f + 7.7f) * 0.6f + Mathf.PerlinNoise(x * 9f + 1.3f, y * 9f + 2.9f) * 0.4f;
                float a = Mathf.Clamp01(1f - r) * Mathf.Clamp01(n * 1.6f - 0.25f);
                return new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            });
            soft = Make(64, (x, y) =>
            {
                float dx = x - 0.5f, dy = y - 0.5f, r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                float a = (1f - r) * (1f - r);
                return new Color(1f, 1f, 1f, a);
            });
            streak = Make(32, (x, y) =>
            {
                float dy = Mathf.Abs(y - 0.5f) * 2f, along = Mathf.Sin(x * Mathf.PI);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(1f - dy * dy) * along);
            });
            mark = Make(64, (x, y) =>
            {
                float dx = x - 0.5f, dy = y - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                float n = Mathf.PerlinNoise(x * 6f + 11f, y * 6f + 5f);
                float a = Mathf.Clamp01(1.1f - r - n * 0.45f);
                return new Color(0.05f, 0.04f, 0.035f, Mathf.Clamp01(a * 1.4f));
            });
        }

        static Sprite Make(int n, System.Func<float, float, Color> f)
        {
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            Color[] px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) px[x + y * n] = f((x + 0.5f) / n, (y + 0.5f) / n);
            t.SetPixels(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }

        void Add(P p)
        {
            if (count >= Max) return;
            parts[count++] = p;
        }

        // ------------------------------------------------------------ what each effect becomes

        void OnEffect(VisualEffect e)
        {
            if (!Enabled) return;
            switch (e.Kind)
            {
                case "boom": Explosion(e.From, Mathf.Max(0.5f, e.To.x)); break;
                case "muzzle": Muzzle(e.From, e.To - e.From, e.Color); break;
                case "tracer": Tracer(e.From, e.To, e.Color); break;
                case "spark": Sparks(e.From, e.Color, 5, 1f); break;
                case "shards": Sparks(e.From, new Color(0.8f, 0.9f, 1f), 4, 0.6f); break;
                case "spool": Spool(e.From, e.To - e.From, e.Life); break;
                case "crashtrail": CrashTrail(e.From, e.To - e.From); break;
                case "crashsmoke": CrashSmoke(e.From); break;
            }
        }

        /// <summary>size: BM explosion scale (0.9 + light radius * 0.35).</summary>
        public void Explosion(Vector2 at, float size)
        {
            float k = Mathf.Clamp(size, 0.6f, 6f);
            if (renderer_ != null) renderer_.Flash(at, 3f + k * 2.2f, new Color(1f, 0.78f, 0.5f), 0.55f + k * 0.1f, 1.6f);
            // the flash in the air
            Add(new P { Pos = at, Life = 0.16f, Size0 = k * 2.6f, Size1 = k * 4f, C0 = new Color(1f, 0.97f, 0.85f, 0.95f), C1 = new Color(1f, 0.7f, 0.3f, 0f), Glow = true });
            // the fireball: glowing puffs rolling out and slowing
            int nf = 14 + (int)(k * 10f);
            for (int i = 0; i < nf; i++)
            {
                Vector2 d = RDir();
                float sp = (0.8f + R() * 2.4f) * k;
                Add(new P
                {
                    Pos = at + d * R() * 0.3f * k, Vel = d * sp, Rise = 0.5f + R() * 0.6f, Life = 0.75f + R() * 0.7f, Drag = 3.5f,
                    Size0 = 0.5f * k * (0.7f + R() * 0.6f), Size1 = 1.3f * k * (0.7f + R() * 0.6f), Rot = R() * 360f, Spin = (R() - 0.5f) * 180f,
                    C0 = new Color(1f, 0.92f, 0.65f, 1f), C1 = new Color(0.85f, 0.18f, 0.04f, 0f), Glow = true,
                });
            }
            // embers flung out
            int ne = 10 + (int)(k * 9f);
            for (int i = 0; i < ne; i++)
            {
                Vector2 d = RDir();
                Add(new P
                {
                    Pos = at, Vel = d * (3f + R() * 7f) * Mathf.Sqrt(k), Life = 0.5f + R() * 0.9f, Drag = 1.6f,
                    Size0 = 0.45f + R() * 0.3f, Size1 = 0.1f, C0 = new Color(1f, 0.85f, 0.4f, 1f), C1 = new Color(1f, 0.3f, 0.05f, 0f), Glow = true, Streak = true,
                });
            }
            // the dust ring along the floor
            int nd = 16 + (int)(k * 6f);
            for (int i = 0; i < nd; i++)
            {
                Vector2 d = new Vector2(Mathf.Cos(i * Mathf.PI * 2f / nd), Mathf.Sin(i * Mathf.PI * 2f / nd));
                Add(new P
                {
                    Pos = at + d * 0.3f, Vel = d * (2.5f + R()) * k, Life = 0.9f + R() * 0.5f, Drag = 3.2f,
                    Size0 = 0.4f * k, Size1 = 1.1f * k, Rot = R() * 360f, Spin = (R() - 0.5f) * 60f,
                    C0 = new Color(0.55f, 0.5f, 0.44f, 0.5f), C1 = new Color(0.5f, 0.47f, 0.43f, 0f),
                });
            }
            // the smoke column: dark, slow, rising and spreading for seconds
            int ns = 10 + (int)(k * 8f);
            for (int i = 0; i < ns; i++)
            {
                Vector2 d = RDir();
                float g = 0.12f + R() * 0.12f;
                Add(new P
                {
                    Pos = at + d * R() * 0.6f * k, Vel = d * (0.4f + R() * 0.9f) * k, Rise = 0.35f + R() * 0.4f, Life = 2.6f + R() * 2.8f, Drag = 1.2f,
                    Size0 = 0.6f * k, Size1 = (1.8f + R() * 1.2f) * k, Rot = R() * 360f, Spin = (R() - 0.5f) * 40f,
                    C0 = new Color(g, g, g * 1.05f, 0.82f), C1 = new Color(g + 0.15f, g + 0.15f, g + 0.16f, 0f),
                });
            }
            scorch.Add(new KeyValuePair<Vector2, float>(at, Time.time + 0f * k));
            if (scorch.Count > 40) scorch.RemoveAt(0);
            scorchSize[at] = k;
        }

        readonly Dictionary<Vector2, float> scorchSize = new Dictionary<Vector2, float>();

        void Muzzle(Vector2 at, Vector2 dir, Color c)
        {
            Vector2 d = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            if (renderer_ != null) renderer_.Flash(at, 3.2f, new Color(1f, 0.82f, 0.55f), 0.07f, 1.4f);
            // the flame cone
            for (int i = 0; i < 6; i++)
            {
                Vector2 v = (d + new Vector2(-d.y, d.x) * (R() - 0.5f) * 0.7f) * (4f + R() * 6f);
                Add(new P { Pos = at, Vel = v, Life = 0.06f + R() * 0.05f, Drag = 10f, Size0 = 0.35f, Size1 = 0.12f, C0 = new Color(1f, 0.95f, 0.7f, 1f), C1 = new Color(1f, 0.5f, 0.1f, 0f), Glow = true, Streak = true });
            }
            Add(new P { Pos = at + d * 0.1f, Life = 0.06f, Size0 = 0.7f, Size1 = 0.4f, C0 = new Color(1f, 0.9f, 0.6f, 0.9f), C1 = new Color(1f, 0.6f, 0.2f, 0f), Glow = true });
            // gun smoke drifting off
            for (int i = 0; i < 2; i++)
                Add(new P
                {
                    Pos = at + d * 0.15f, Vel = d * (0.6f + R() * 0.5f) + RDir() * 0.15f, Rise = 0.25f, Life = 0.9f + R() * 0.6f, Drag = 1.5f,
                    Size0 = 0.18f, Size1 = 0.6f, Rot = R() * 360f, Spin = (R() - 0.5f) * 90f, C0 = new Color(0.7f, 0.7f, 0.72f, 0.35f), C1 = new Color(0.75f, 0.75f, 0.78f, 0f),
                });
        }

        void Tracer(Vector2 from, Vector2 to, Color c)
        {
            Vector2 d = to - from;
            float len = d.magnitude;
            if (len < 0.01f) return;
            Vector2 u = d / len;
            // a hot streak riding the line, then sparks and dust where it lands
            Add(new P { Pos = from + u * 0.4f, Vel = u * Mathf.Max(18f, len * 9f), Life = Mathf.Min(0.12f, len / Mathf.Max(18f, len * 9f)), Size0 = 0.9f, Size1 = 0.6f, C0 = Color.Lerp(c, Color.white, 0.6f), C1 = c, Glow = true, Streak = true });
            Sparks(to, new Color(1f, 0.75f, 0.35f), 4, 0.9f);
            Add(new P { Pos = to, Vel = -u * 0.6f, Rise = 0.1f, Life = 0.5f + R() * 0.3f, Drag = 2f, Size0 = 0.15f, Size1 = 0.5f, Rot = R() * 360f, C0 = new Color(0.62f, 0.58f, 0.52f, 0.45f), C1 = new Color(0.6f, 0.58f, 0.55f, 0f) });
        }

        /// <summary>A shuttle's engine spooling up at the dock: a hot breath out of the nozzle, growing (Life carries how far
        /// along the ignition is), and its light on the dock.</summary>
        void Spool(Vector2 at, Vector2 dir, float power)
        {
            Vector2 d = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.down;
            float k = Mathf.Clamp01((power - 0.3f) / 0.5f);
            if (renderer_ != null) renderer_.Flash(at, 2.5f + k * 2.5f, new Color(0.6f, 0.75f, 1f), 0.15f, 0.5f + k * 0.8f);
            for (int i = 0; i < 2 + (int)(k * 4f); i++)
                Add(new P
                {
                    Pos = at, Vel = (d + new Vector2(-d.y, d.x) * (R() - 0.5f) * 0.5f) * (2f + k * 6f), Life = 0.2f + R() * 0.2f, Drag = 3f,
                    Size0 = 0.35f + k * 0.4f, Size1 = 0.1f, C0 = Color.Lerp(new Color(1f, 0.65f, 0.3f, 0.9f), new Color(0.65f, 0.8f, 1f, 1f), k), C1 = new Color(0.4f, 0.5f, 1f, 0f), Glow = true, Streak = true,
                });
            if (R() < 0.3f) Add(new P { Pos = at + d * 0.5f, Vel = d * 0.8f + RDir() * 0.2f, Rise = 0.2f, Life = 1f + R(), Drag = 1.5f, Size0 = 0.3f, Size1 = 1f, Rot = R() * 360f, C0 = new Color(0.6f, 0.6f, 0.62f, 0.3f), C1 = new Color(0.6f, 0.6f, 0.62f, 0f) });
        }

        /// <summary>The falling craft's trail: fire streaming off it and black smoke left hanging behind.</summary>
        void CrashTrail(Vector2 at, Vector2 back)
        {
            Vector2 d = back.sqrMagnitude > 0.0001f ? back.normalized : Vector2.up;
            for (int i = 0; i < 3; i++)
                Add(new P { Pos = at + RDir() * 0.4f, Vel = d * (2f + R() * 3f) + RDir() * 0.5f, Life = 0.35f + R() * 0.3f, Drag = 2f, Size0 = 0.8f + R() * 0.5f, Size1 = 1.4f, Rot = R() * 360f, Spin = 90f, C0 = new Color(1f, 0.8f, 0.4f, 0.95f), C1 = new Color(0.9f, 0.25f, 0.05f, 0f), Glow = true });
            Add(new P { Pos = at + RDir() * 0.5f, Vel = d * 0.6f + RDir() * 0.3f, Rise = 0.15f, Life = 4f + R() * 3f, Drag = 0.8f, Size0 = 1f, Size1 = 3.2f + R() * 1.5f, Rot = R() * 360f, Spin = (R() - 0.5f) * 20f, C0 = new Color(0.1f, 0.1f, 0.1f, 0.6f), C1 = new Color(0.25f, 0.25f, 0.26f, 0f) });
            if (renderer_ != null && R() < 0.5f) renderer_.Flash(at, 4f, new Color(1f, 0.6f, 0.3f), 0.15f, 0.7f);
        }

        /// <summary>After the crash: a column of smoke that hangs over the wreck for half a minute, embers in it.</summary>
        void CrashSmoke(Vector2 at)
        {
            for (int i = 0; i < 40; i++)
            {
                float g = 0.08f + R() * 0.1f;
                Add(new P { Pos = at + RDir() * R() * 3f, Vel = RDir() * 0.5f, Rise = 0.18f + R() * 0.2f, Life = 14f + R() * 16f, Drag = 0.5f, Size0 = 1.5f, Size1 = 4.5f + R() * 2.5f, Rot = R() * 360f, Spin = (R() - 0.5f) * 10f, C0 = new Color(g, g, g, 0.75f), C1 = new Color(g + 0.2f, g + 0.2f, g + 0.21f, 0f) });
            }
            for (int i = 0; i < 25; i++)
                Add(new P { Pos = at + RDir() * R() * 2f, Vel = new Vector2((R() - 0.5f) * 0.8f, 0.6f + R()), Life = 2f + R() * 3f, Drag = 0.3f, Size0 = 0.18f, Size1 = 0.05f, C0 = new Color(1f, 0.65f, 0.25f, 1f), C1 = new Color(1f, 0.3f, 0.05f, 0f), Glow = true, Streak = true });
        }

        void Sparks(Vector2 at, Color c, int n, float speed)
        {
            for (int i = 0; i < n; i++)
                Add(new P
                {
                    Pos = at, Vel = RDir() * (2f + R() * 4f) * speed, Life = 0.18f + R() * 0.3f, Drag = 3f,
                    Size0 = 0.22f, Size1 = 0.05f, C0 = Color.Lerp(c, Color.white, 0.5f), C1 = new Color(c.r, c.g * 0.6f, c.b * 0.3f, 0f), Glow = true, Streak = true,
                });
        }

        // ------------------------------------------------------------ fire on the tiles

        void EmitFire()
        {
            if (sim == null || Time.time < fireEmitAt) return;
            fireEmitAt = Time.time + 0.08f;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            float rx = cam.orthographicSize * cam.aspect + 1f, ry = cam.orthographicSize + 1f;
            AtmosGrid a = sim.Atmos;
            int W = sim.Map.Width, H = sim.Map.Height;
            int lights = 0;
            for (int y = Mathf.Max(0, (int)(c.y - ry)); y < Mathf.Min(H, (int)(c.y + ry) + 1); y++)
                for (int x = Mathf.Max(0, (int)(c.x - rx)); x < Mathf.Min(W, (int)(c.x + rx) + 1); x++)
                {
                    int i = x + y * W;
                    if (a.Fire[i] <= 0f || a.IsBlocked(i)) continue;
                    float hot = Mathf.Clamp01((a.Temp[i] - 400f) / 1400f);
                    Vector2 at = new Vector2(x + R(), y + R() * 0.6f);
                    if (R() < 0.55f)
                        Add(new P
                        {
                            Pos = at, Vel = new Vector2((R() - 0.5f) * 0.6f, 0.9f + R() * 1.2f), Life = 0.6f + R() * 0.8f, Drag = 0.6f,
                            Size0 = 0.14f, Size1 = 0.04f, C0 = new Color(1f, 0.8f + hot * 0.15f, 0.35f + hot * 0.4f, 1f), C1 = new Color(1f, 0.3f, 0.05f, 0f), Glow = true, Streak = true,
                        });
                    if (R() < 0.3f)
                        Add(new P
                        {
                            Pos = at + new Vector2(0f, 0.4f), Vel = new Vector2((R() - 0.5f) * 0.3f, 0.5f), Rise = 0.4f, Life = 1.8f + R() * 1.6f, Drag = 0.5f,
                            Size0 = 0.45f, Size1 = 1.6f, Rot = R() * 360f, Spin = (R() - 0.5f) * 50f, C0 = new Color(0.12f, 0.11f, 0.11f, 0.55f), C1 = new Color(0.3f, 0.3f, 0.3f, 0f),
                        });
                    // the flames light the room (a handful nearest the middle of the screen, flickering)
                    if (lights < 3 && renderer_ != null && ((x * 7 + y * 13) % 5 == 0))
                    {
                        lights++;
                        float fl = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 7f, i * 0.1f);
                        renderer_.Flash(new Vector2(x + 0.5f, y + 0.5f), 3.5f + hot * 1.5f, new Color(1f, 0.55f, 0.2f), 0.12f, 0.38f * fl);
                    }
                }
        }

        // ------------------------------------------------------------ each frame

        float weatherAcc, cloudAt;

        /// <summary>Clouds' shadows drifting over the open ground by day: big soft dark patches, slow, with the wind (thicker
        /// and darker in bad weather), so the light on a world is never still.</summary>
        void EmitCloudShadows()
        {
            Camera cam = Camera.main;
            if (cam == null || sim.Map == null || Time.time < cloudAt) return;
            cloudAt = Time.time + 1.4f;
            Vector2 c = cam.transform.position;
            if (!sim.IsOutdoor(Mathf.FloorToInt(c.x) + Mathf.FloorToInt(c.y) * sim.Map.Width) || sim.SunHeight < 0.05f) return;
            bool planetoid = sim.PlanetSector != null && c.x >= sim.PlanetSector.x && c.x < sim.PlanetSector.x + sim.PlanetSector.w && c.y >= sim.PlanetSector.y && c.y < sim.PlanetSector.y + sim.PlanetSector.h;
            if (!planetoid || sim.Planet == null || sim.Planet.air == "lava") return;
            bool overcast = sim.Weather != "clear" && sim.WeatherPower > 0.3f;
            float rx = cam.orthographicSize * cam.aspect + 8f, ry = cam.orthographicSize + 8f;
            Vector2 wind = new Vector2(1.1f, 0.35f);
            Vector2 at = new Vector2(c.x - rx, c.y + (R() * 2f - 1f) * ry);   // in from the upwind edge
            float a = (overcast ? 0.2f : 0.11f) * Mathf.Clamp01(sim.SunHeight * 3f);
            Add(new P { Pos = at, Vel = wind, Life = 2f * rx / wind.x, Size0 = 8f + R() * 7f, Size1 = 9f + R() * 7f, Rot = R() * 360f, Spin = (R() - 0.5f) * 3f,
                        C0 = new Color(0.02f, 0.03f, 0.06f, a), C1 = new Color(0.02f, 0.03f, 0.06f, a * 0.6f) });
        }

        /// <summary>The sky's weather over the open ground on screen: rain streaks with splashes, snow drifting, dust and
        /// sand blowing low, ash falling with embers, fireflies over the jungle at night.</summary>
        void EmitWeather(float dt)
        {
            Camera cam = Camera.main;
            if (cam == null || sim.Map == null) return;
            Vector2 c = cam.transform.position;
            int ci = Mathf.FloorToInt(c.x) + Mathf.FloorToInt(c.y) * sim.Map.Width;
            if (!sim.IsOutdoor(ci)) return;
            bool planetoid = sim.PlanetSector != null && c.x >= sim.PlanetSector.x && c.x < sim.PlanetSector.x + sim.PlanetSector.w && c.y >= sim.PlanetSector.y && c.y < sim.PlanetSector.y + sim.PlanetSector.h;
            string kind = planetoid ? sim.Weather : "ash";
            float power = planetoid ? sim.WeatherPower : 0.35f;
            bool night = sim.SunHeight < -0.1f;
            bool fireflies = planetoid && sim.Planet != null && sim.Planet.air == "jungle" && night;
            if ((kind == "clear" || power < 0.03f) && !fireflies) return;
            float rx = cam.orthographicSize * cam.aspect + 1f, ry = cam.orthographicSize + 1f;
            float rate = kind == "rain" || kind == "storm" ? 260f : kind == "snow" || kind == "blizzard" ? 150f : kind == "ash" ? 70f : 90f;
            weatherAcc += rate * power * dt * Mathf.Clamp(rx * ry / 120f, 0.5f, 3f);
            if (fireflies) weatherAcc += 6f * dt;
            int n = Mathf.Min(40, (int)weatherAcc);
            weatherAcc -= n;
            for (int k = 0; k < n; k++)
            {
                Vector2 at = new Vector2(c.x + (R() * 2f - 1f) * rx, c.y + (R() * 2f - 1f) * ry);
                int i = Mathf.FloorToInt(at.x) + Mathf.FloorToInt(at.y) * sim.Map.Width;
                if (!sim.IsOutdoor(i)) continue;
                if (fireflies && (kind == "clear" || k % 3 == 0))
                {
                    Add(new P { Pos = at, Vel = RDir() * 0.25f, Rise = 0.05f, Life = 2.5f + R() * 2f, Drag = 0.2f, Size0 = 0.18f, Size1 = 0.1f, C0 = new Color(0.75f, 1f, 0.35f, 0.9f), C1 = new Color(0.5f, 1f, 0.3f, 0f), Glow = true });
                    continue;
                }
                switch (kind)
                {
                    case "rain":
                    case "storm":
                    {
                        Vector2 v = new Vector2(kind == "storm" ? -3.5f : -1.2f, -11f - R() * 3f);
                        Add(new P { Pos = at + new Vector2(0f, 1.2f), Vel = v, Life = 0.12f + R() * 0.08f, Size0 = 0.5f, Size1 = 0.45f, C0 = new Color(0.7f, 0.8f, 0.95f, 0.55f), C1 = new Color(0.7f, 0.8f, 0.95f, 0.25f), Streak = true });
                        if (R() < 0.35f) Add(new P { Pos = at, Vel = RDir() * 0.4f, Life = 0.25f, Drag = 6f, Size0 = 0.05f, Size1 = 0.22f, C0 = new Color(0.8f, 0.88f, 1f, 0.4f), C1 = new Color(0.8f, 0.88f, 1f, 0f) });
                        break;
                    }
                    case "snow":
                    case "blizzard":
                    {
                        float wind = kind == "blizzard" ? -3.2f : -0.4f;
                        Add(new P { Pos = at, Vel = new Vector2(wind + (R() - 0.5f) * 0.6f, -0.7f - R() * 0.5f), Life = 2.2f + R() * 1.5f, Size0 = 0.07f + R() * 0.06f, Size1 = 0.05f, Spin = 60f, C0 = new Color(1f, 1f, 1f, 0.85f), C1 = new Color(1f, 1f, 1f, 0f) });
                        break;
                    }
                    case "dust":
                    case "sandstorm":
                    {
                        Color dc = sim.Planet != null && sim.Planet.air == "thin" ? new Color(0.7f, 0.45f, 0.38f, 0.22f) : new Color(0.85f, 0.75f, 0.55f, 0.22f);
                        float sp = kind == "sandstorm" ? 6f : 2.2f;
                        Add(new P { Pos = at, Vel = new Vector2(sp + R() * sp, (R() - 0.5f) * 0.4f), Life = 1.4f + R(), Size0 = 0.5f, Size1 = kind == "sandstorm" ? 1.6f : 1.1f, Rot = R() * 360f, Spin = 40f, C0 = dc, C1 = new Color(dc.r, dc.g, dc.b, 0f) });
                        if (kind == "sandstorm" && R() < 0.4f) Add(new P { Pos = at, Vel = new Vector2(sp * 1.6f, 0f), Life = 0.3f, Size0 = 0.2f, Size1 = 0.15f, C0 = new Color(0.9f, 0.82f, 0.6f, 0.5f), C1 = new Color(0.9f, 0.82f, 0.6f, 0f), Streak = true });
                        break;
                    }
                    case "ash":
                    {
                        bool ember = R() < 0.15f;
                        if (ember) Add(new P { Pos = at, Vel = new Vector2((R() - 0.5f) * 0.6f, 0.8f + R()), Life = 1.2f + R(), Drag = 0.4f, Size0 = 0.12f, Size1 = 0.04f, C0 = new Color(1f, 0.6f, 0.2f, 1f), C1 = new Color(1f, 0.25f, 0.05f, 0f), Glow = true, Streak = true });
                        else Add(new P { Pos = at, Vel = new Vector2(-0.6f + (R() - 0.5f) * 0.5f, -0.6f - R() * 0.4f), Life = 2.5f + R() * 2f, Size0 = 0.06f + R() * 0.05f, Size1 = 0.04f, Spin = 90f, C0 = new Color(0.2f, 0.19f, 0.19f, 0.8f), C1 = new Color(0.25f, 0.24f, 0.24f, 0f) });
                        break;
                    }
                }
            }
        }

        void LateUpdate()
        {
            HangWatch.Stage = "VfxView.LateUpdate";
            if (sim == null) return;
            if (Enabled) { EmitFire(); EmitWeather(Time.deltaTime); EmitCloudShadows(); }
            float dt = Time.deltaTime;
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                P p = parts[i];
                p.Age += dt;
                if (p.Age >= p.Life) continue;
                float drag = Mathf.Exp(-p.Drag * dt);
                p.Vel *= drag;
                p.Vel.y += p.Rise * dt;
                p.Pos += p.Vel * dt;
                p.Rot += p.Spin * dt;
                parts[n++] = p;
            }
            count = n;
            for (int i = 0; i < count; i++)
            {
                if (i >= views.Count) views.Add(StationRenderer.NewSprite(transform, "Vfx", Vector3.zero, 0));
                SpriteRenderer v = views[i];
                P p = parts[i];
                float t = p.Age / p.Life;
                v.enabled = FogOfWar.Visible(p.Pos);
                if (!v.enabled) continue;
                v.sharedMaterial = p.Glow ? additive : alpha;
                v.sortingOrder = p.Glow ? StationRenderer.OrderGlow + 2 : StationRenderer.OrderHigh + 3;
                v.sprite = p.Streak ? streak : p.Glow ? soft : puff;
                v.color = Color.Lerp(p.C0, p.C1, t);
                float s = Mathf.Lerp(p.Size0, p.Size1, 1f - (1f - t) * (1f - t));
                v.transform.position = new Vector3(p.Pos.x, p.Pos.y, 0f);
                if (p.Streak)
                {
                    float sp = p.Vel.magnitude;
                    v.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(p.Vel.y, p.Vel.x) * Mathf.Rad2Deg);
                    v.transform.localScale = new Vector3(Mathf.Clamp(s + sp * 0.05f, 0.08f, 1.6f), s * 0.35f, 1f);
                }
                else
                {
                    v.transform.rotation = Quaternion.Euler(0f, 0f, p.Rot);
                    v.transform.localScale = new Vector3(s, s, 1f);
                }
            }
            for (int i = count; i < views.Count; i++) views[i].enabled = false;
            // scorch marks: dark, fading over a minute
            int m = 0;
            for (int i = 0; i < scorch.Count; i++)
            {
                float age = Time.time - scorch[i].Value;
                if (age > 90f) continue;
                if (m >= scorchViews.Count) scorchViews.Add(StationRenderer.NewSprite(transform, "Scorch", Vector3.zero, StationRenderer.OrderDecals + 1));
                SpriteRenderer v = scorchViews[m++];
                v.enabled = FogOfWar.Visible(scorch[i].Key);
                v.sprite = mark;
                v.sharedMaterial = alpha;
                float k;
                if (!scorchSize.TryGetValue(scorch[i].Key, out k)) k = 1f;
                v.color = new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Min(age * 4f, (90f - age) / 30f)) * 0.8f);
                v.transform.position = new Vector3(scorch[i].Key.x, scorch[i].Key.y, 0f);
                v.transform.localScale = Vector3.one * (1.2f + k * 0.9f);
            }
            for (int i = m; i < scorchViews.Count; i++) scorchViews[i].enabled = false;
        }
    }
}
