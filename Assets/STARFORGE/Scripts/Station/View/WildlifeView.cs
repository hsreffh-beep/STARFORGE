using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The small life of a planet's surface, only around the camera and only for the eye (nothing here touches the
    /// simulation or its random numbers):
    ///   - butterflies over grass and sand by day, flapping as they wander;
    ///   - fireflies over the green worlds at night, blinking on and off (they glow: drawn above the light map);
    ///   - fish, dark shapes gliding under the water, now and then a ring where one rises;
    ///   - the shadows of birds sweeping over the ground by day;
    ///   - embers drifting up off the lava worlds and Lavaland.
    /// The creatures are tiny pixel sprites made here, on the same 32-pixels-a-tile grid as the BM art.
    /// </summary>
    public class WildlifeView
    {
        enum Kind { Butterfly, Firefly, Fish, Ring, Bird, Ember }

        class C
        {
            public SpriteRenderer R;
            public Kind Kind;
            public Vector2 Pos, Vel, Home;
            public float Age, Life, Phase, Turn;
            public Color Color;
        }

        readonly StationSim sim;
        readonly Transform root;
        readonly List<C> live = new List<C>();
        readonly List<C> free = new List<C>();
        readonly System.Random rng = new System.Random(911);
        readonly Material additive, blend;
        Sprite wingsOpen, wingsShut, fly, fish, ring, bird, ember;
        float spawnTimer;

        public WildlifeView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Wildlife").transform;
            root.SetParent(parent, false);
            Shader a = Resources.Load<Shader>("Shaders/Additive");
            additive = new Material(a != null ? a : Shader.Find("Sprites/Default"));
            blend = new Material(Shader.Find("Sprites/Default"));
            MakeSprites();
        }

        float R01() { return (float)rng.NextDouble(); }
        float Rs() { return (float)rng.NextDouble() * 2f - 1f; }

        static Sprite Pixels(int w, int h, string[] rows, Dictionary<char, Color32> pal)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h && y < rows.Length; y++)
                for (int x = 0; x < w && x < rows[y].Length; x++)
                {
                    Color32 c;
                    if (pal.TryGetValue(rows[y][x], out c)) px[x + (h - 1 - y) * w] = c;
                }
            t.SetPixels32(px);
            t.Apply(false);
            return Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
        }

        void MakeSprites()
        {
            Dictionary<char, Color32> p = new Dictionary<char, Color32>
            {
                { 'w', new Color32(255, 255, 255, 255) }, { 'b', new Color32(40, 30, 30, 255) }, { 'g', new Color32(170, 170, 170, 255) },
                { 's', new Color32(12, 18, 28, 150) }, { 'd', new Color32(8, 10, 14, 90) }, { 'r', new Color32(225, 240, 255, 170) },
                { 'y', new Color32(255, 250, 170, 255) }, { 'o', new Color32(255, 170, 70, 255) }, { 'h', new Color32(255, 240, 200, 255) },
            };
            // wings are white, tinted per butterfly
            wingsOpen = Pixels(7, 5, new[] { "ww.b.ww", "wwwbwww", ".wwbww.", ".gw.wg.", "..g.g.." }, p);
            wingsShut = Pixels(7, 5, new[] { "...b...", "..wbw..", "..wbw..", "...b...", "......." }, p);
            fly = Pixels(3, 3, new[] { ".y.", "yhy", ".y." }, p);
            fish = Pixels(9, 4, new[] { "..sss....", ".sssssd.s", ".ssssssss", "..sss...." }, p);
            ring = Pixels(9, 7, new[] { "...rrr...", ".rr...rr.", "r.......r", "r.......r", "r.......r", ".rr...rr.", "...rrr..." }, p);
            bird = Pixels(13, 6, new[] { "dd.......dd..", ".ddd...ddd...", "..ddddddd....", "....ddd......", "....dd.......", "............." }, p);
            ember = Pixels(2, 2, new[] { "oh", "oo" }, p);
        }

        C Spawn(Kind k, Vector2 pos, Vector2 vel, float life)
        {
            if (live.Count >= 90) return null;
            C c;
            if (free.Count > 0) { c = free[free.Count - 1]; free.RemoveAt(free.Count - 1); }
            else { c = new C(); c.R = StationRenderer.NewSprite(root, "Critter", Vector3.zero, 0); }
            c.Kind = k; c.Pos = pos; c.Home = pos; c.Vel = vel; c.Age = 0f; c.Life = life; c.Phase = R01() * 6.28f; c.Turn = 0f; c.Color = Color.white;
            bool glows = k == Kind.Firefly || k == Kind.Ember;
            c.R.sharedMaterial = glows ? additive : blend;
            c.R.sortingOrder = glows ? StationRenderer.OrderGlow : k == Kind.Bird ? StationRenderer.OrderHigh - 1 : k == Kind.Butterfly ? StationRenderer.OrderPawns + 1 : StationRenderer.OrderDecals + 1;
            c.R.sprite = k == Kind.Butterfly ? wingsOpen : k == Kind.Firefly ? fly : k == Kind.Fish ? fish : k == Kind.Ring ? ring : k == Kind.Bird ? bird : ember;
            c.R.enabled = true;
            live.Add(c);
            return c;
        }

        int Count(Kind k) { int n = 0; foreach (C c in live) if (c.Kind == k) n++; return n; }

        bool Ground(int x, int y, out bool water)
        {
            water = false;
            if (!sim.Map.InBounds(x, y) || sim.Map.IsSolid(x, y)) return false;
            int i = sim.Map.Index(x, y);
            if (sim.Map.File.turfKind[i] != StationFile.TurfFloor) return false;
            water = sim.IsPlanetWater(new Int2(x, y));
            return true;
        }

        public void Update(float dt)
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            float hh = cam.orthographicSize, hw = hh * cam.aspect;
            Vector2 c0 = cam.transform.position;
            Rect view = new Rect(c0.x - hw - 1f, c0.y - hh - 1f, hw * 2f + 2f, hh * 2f + 2f);
            StationSector ps = sim.PlanetSector;
            bool onPlanet = ps != null && sim.Planet != null && view.Overlaps(new Rect(ps.x, ps.y, ps.w, ps.h));
            string air = onPlanet ? sim.Planet.air : "";
            bool lavaWorld = air == "lava" || NearLava(c0);
            bool green = air == "earth" || air == "jungle";
            float dtm = sim.DayTime;
            bool night = dtm < 0.23f || dtm > 0.79f;
            float area = view.width * view.height;

            spawnTimer -= dt;
            if (spawnTimer <= 0f && (onPlanet || lavaWorld))
            {
                spawnTimer = 0.2f;
                for (int k = 0; k < 4; k++)
                {
                    Vector2 at = new Vector2(view.xMin + R01() * view.width, view.yMin + R01() * view.height);
                    bool water;
                    if (!Ground(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y), out water)) continue;
                    if (water)
                    {
                        if (Count(Kind.Fish) < area / 70f && R01() < 0.5f)
                        {
                            C f = Spawn(Kind.Fish, at, new Vector2(Rs(), Rs() * 0.4f).normalized * (0.5f + R01() * 0.6f), 8f + R01() * 8f);
                            if (f != null) f.R.flipX = f.Vel.x < 0f;
                        }
                        continue;
                    }
                    if (green && !night && Count(Kind.Butterfly) < area / 90f && R01() < 0.35f)
                    {
                        C b = Spawn(Kind.Butterfly, at, Vector2.zero, 14f + R01() * 10f);
                        Color[] wing = { new Color(1f, 0.85f, 0.3f), new Color(0.55f, 0.75f, 1f), new Color(1f, 0.55f, 0.35f), new Color(1f, 1f, 0.95f), new Color(0.85f, 0.55f, 1f) };
                        if (b != null) b.Color = wing[rng.Next(wing.Length)];
                    }
                    if ((green || air == "cold") && night && Count(Kind.Firefly) < area / 40f && air != "cold")
                        Spawn(Kind.Firefly, at, new Vector2(Rs(), Rs()) * 0.2f, 6f + R01() * 6f);
                    if (lavaWorld && Count(Kind.Ember) < area / 25f)
                    {
                        C e = Spawn(Kind.Ember, at, new Vector2(Rs() * 0.25f, 0.4f + R01() * 0.5f), 2.5f + R01() * 2.5f);
                        if (e != null) e.Color = new Color(1f, 0.55f + R01() * 0.3f, 0.2f);
                    }
                }
                if (onPlanet && !night && !lavaWorld && Count(Kind.Bird) < 2 && R01() < 0.03f)
                {
                    // a flight of one to three crosses the view from one side to the other
                    bool fromLeft = R01() < 0.5f;
                    Vector2 dir = new Vector2(fromLeft ? 1f : -1f, Rs() * 0.35f).normalized;
                    Vector2 start = new Vector2(fromLeft ? view.xMin - 2f : view.xMax + 2f, view.yMin + R01() * view.height);
                    int n = 1 + rng.Next(3);
                    for (int i = 0; i < n; i++)
                    {
                        C b = Spawn(Kind.Bird, start + new Vector2(-dir.x * i * 1.4f, (i % 2 == 0 ? 1f : -1f) * i * 0.9f), dir * 4.5f, (view.width + 6f) / 4.5f + 1f);
                        if (b != null) b.R.flipX = !fromLeft;
                    }
                }
            }

            for (int i = live.Count - 1; i >= 0; i--)
            {
                C c = live[i];
                c.Age += dt;
                if (c.Age >= c.Life || (c.Kind != Kind.Bird && !view.Contains(c.Pos)))
                {
                    c.R.enabled = false;
                    live.RemoveAt(i);
                    free.Add(c);
                    continue;
                }
                float k = c.Age / c.Life, t = Time.time;
                float alpha = Mathf.Clamp01(c.Age * 2f) * Mathf.Clamp01((c.Life - c.Age) * 2f);
                float scale = 1f;
                switch (c.Kind)
                {
                    case Kind.Butterfly:
                        // a wandering flight: a slowly turning heading with a bob, the wings beating
                        c.Turn += Rs() * dt * 3f;
                        c.Vel = new Vector2(Mathf.Cos(c.Phase + c.Turn), Mathf.Sin(c.Phase + c.Turn)) * 0.7f;
                        c.Pos += c.Vel * dt + new Vector2(0f, Mathf.Sin(t * 7f + c.Phase) * 0.12f * dt * 7f);
                        c.R.sprite = Mathf.Sin(t * 22f + c.Phase) > 0f ? wingsOpen : wingsShut;
                        c.R.flipX = c.Vel.x < 0f;
                        break;
                    case Kind.Firefly:
                        c.Vel += new Vector2(Rs(), Rs()) * dt * 0.6f;
                        c.Vel = Vector2.ClampMagnitude(c.Vel, 0.35f);
                        c.Pos += c.Vel * dt;
                        alpha *= Mathf.Clamp01(Mathf.Sin(t * 1.7f + c.Phase) * 2.5f - 0.6f);
                        c.Color = new Color(0.85f, 1f, 0.45f);
                        break;
                    case Kind.Fish:
                        // they glide, turn now and then, and keep to the water
                        c.Turn -= dt;
                        Vector2 next = c.Pos + c.Vel * dt * 4f;
                        bool w;
                        if (!Ground(Mathf.FloorToInt(next.x), Mathf.FloorToInt(next.y), out w) || !w || c.Turn < -3f - c.Phase)
                        {
                            c.Vel = new Vector2(-c.Vel.x + Rs() * 0.3f, -c.Vel.y + Rs() * 0.3f).normalized * c.Vel.magnitude;
                            c.Turn = 0f;
                            c.R.flipX = c.Vel.x < 0f;
                        }
                        c.Pos += c.Vel * dt * (0.8f + 0.4f * Mathf.Sin(t * 2f + c.Phase));
                        alpha *= 0.8f;
                        if (R01() < dt * 0.06f) Spawn(Kind.Ring, c.Pos + c.Vel.normalized * 0.2f, Vector2.zero, 1.6f);
                        break;
                    case Kind.Ring:
                        scale = 0.6f + k * 1.6f;
                        alpha = (1f - k) * 0.9f;
                        break;
                    case Kind.Bird:
                        c.Pos += c.Vel * dt;
                        c.Pos.y += Mathf.Sin(t * 1.3f + c.Phase) * dt * 0.3f;
                        alpha = 0.9f;
                        scale = 1.6f + 0.1f * Mathf.Sin(t * 9f + c.Phase);
                        break;
                    case Kind.Ember:
                        c.Vel.x += Mathf.Sin(t * 2f + c.Phase) * dt * 0.4f;
                        c.Pos += c.Vel * dt;
                        alpha *= 1f - k;
                        break;
                }
                Color col = c.Color;
                col.a = alpha;
                c.R.color = col;
                c.R.transform.position = new Vector3(c.Pos.x, c.Pos.y, 0f);
                c.R.transform.localScale = new Vector3(scale, scale, 1f);
            }
        }

        bool NearLava(Vector2 at)
        {
            int x = Mathf.FloorToInt(at.x), y = Mathf.FloorToInt(at.y);
            for (int dy = -6; dy <= 6; dy += 3)
                for (int dx = -9; dx <= 9; dx += 3)
                    if (sim.IsLava(new Int2(x + dx, y + dy))) return true;
            return false;
        }

        public void Clear()
        {
            foreach (C c in live) if (c.R != null) Object.Destroy(c.R.gameObject);
            foreach (C c in free) if (c.R != null) Object.Destroy(c.R.gameObject);
            live.Clear();
            free.Clear();
            if (additive != null) Object.Destroy(additive);
            if (blend != null) Object.Destroy(blend);
        }
    }
}
