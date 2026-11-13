using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Shuttles in flight. While one comes in or flies off (StationSim.Shuttles: its station tiles are open space then),
    /// a copy of it built from the station atlas (turfs, walls, windows, machines, seats, doors) glides along its dock
    /// line: in from deep space slowing to a stop, out again faster and faster until it jumps to bluespace in a flash.
    /// Its engines burn, streaks of light run past it, and it drops a little dust of sparks as the clamps take hold.
    /// </summary>
    public class ShuttleView
    {
        class Ghost
        {
            public ShuttleCraft Craft;
            public Transform Root;
            public Vector2 Min, Max;
            public readonly List<SpriteRenderer> Flames = new List<SpriteRenderer>();
            public readonly List<Vector2> FlameDir = new List<Vector2>();
            public readonly List<SpriteRenderer> Streaks = new List<SpriteRenderer>();
            public readonly List<Vector2> StreakAt = new List<Vector2>();
            public SpriteRenderer Flash, Shadow;
            public float FlashTime = -1f;
            /// <summary>Every piece of the hull with its own colour, faded together (out of bluespace, into it).</summary>
            public readonly List<SpriteRenderer> Hull = new List<SpriteRenderer>();
        }

        /// <summary>The ghost flies over the station's walls and tall things (StationRenderer.OrderHigh) but under the lighting
        /// and the fog of war: behind a wall it is hidden like anything else, in the dark it is dark; whoever rides it sees it
        /// all (FogOfWar.SeeAll while aboard). Its pieces use Lift - 1 .. Lift + 7, riders Lift + 8.</summary>
        public const int Lift = StationRenderer.OrderHigh + 1;

        /// <summary>How far out (tiles) a shuttle is when it is first seen coming in, or last seen leaving.</summary>
        public const float Far = 70f;
        readonly StationSim sim;
        readonly StationAtlas atlas;
        readonly Transform parent;
        readonly Material additive;
        readonly Dictionary<ShuttleCraft, Ghost> ghosts = new Dictionary<ShuttleCraft, Ghost>();
        readonly System.Random rnd = new System.Random(7);

        public ShuttleView(StationSim sim, Transform parent, StationAtlas atlas, Material additive)
        {
            this.sim = sim;
            this.parent = parent;
            this.atlas = atlas;
            this.additive = additive;
            foreach (ShuttleCraft s in sim.Shuttles) if (s.Mode == ShuttleMode.Arriving || s.Mode == ShuttleMode.Leaving) OnChanged(s);
        }

        /// <summary>Where the ghost of a shuttle is drawn, relative to its dock (0 when docked): along its clear flight path
        /// (StationSim.FlightPath), or, landing on a planet, straight down from the sky.</summary>
        public static Vector2 Offset(ShuttleCraft s, Vector2 mid) { return s.GhostOffset; }

        /// <summary>How solid the ghost is: it comes out of bluespace (fades in) and goes back into it (fades out) at the far
        /// end of its path, so it never pops in or out of nothing.</summary>
        static float Opacity(ShuttleCraft s)
        {
            return Mathf.Clamp01((1f - s.Distance) / (s.Lands ? 0.45f : 0.3f));
        }

        /// <summary>A landing shuttle is high up: drawn bigger, shrinking to its true size as it comes down.</summary>
        static float Height(ShuttleCraft s) { return s.GhostScale; }

        public void OnChanged(ShuttleCraft s)
        {
            Ghost g;
            ghosts.TryGetValue(s, out g);
            bool flying = s.Mode == ShuttleMode.Arriving || s.Mode == ShuttleMode.Leaving;
            if (flying && g == null) { g = Build(s); ghosts[s] = g; }
            if (g == null) return;
            if (s.Mode == ShuttleMode.Docked)
            {
                Remove(s);   // the real tiles are back (the clamps' sparks come from the simulation)
            }
            else if (s.Mode == ShuttleMode.Away) Remove(s);
        }

        void Remove(ShuttleCraft s)
        {
            Ghost g;
            if (!ghosts.TryGetValue(s, out g)) return;
            if (g.Root != null) Object.Destroy(g.Root.gameObject);
            if (g.Flash != null) Object.Destroy(g.Flash.gameObject);
            if (g.Shadow != null) Object.Destroy(g.Shadow.gameObject);
            ghosts.Remove(s);
        }

        Ghost Build(ShuttleCraft s)
        {
            StationFile f = sim.Map.File;
            Ghost g = new Ghost { Craft = s };
            g.Root = new GameObject("Shuttle_" + s.Id).transform;
            g.Root.SetParent(parent, false);
            g.Min = new Vector2(float.MaxValue, float.MaxValue);
            g.Max = new Vector2(float.MinValue, float.MinValue);
            foreach (int i in s.Cells)
            {
                Int2 c = sim.Map.FromIndex(i);
                g.Min = Vector2.Min(g.Min, new Vector2(c.x, c.y));
                g.Max = Vector2.Max(g.Max, new Vector2(c.x + 1, c.y + 1));
                int t = s.TurfSprite(f, i);
                if (!atlas.Valid(t)) continue;
                SpriteRenderer sr = StationRenderer.NewSprite(g.Root, "T", new Vector3(c.x, c.y, 0f), Lift);
                sr.sprite = atlas.GetHD(t);
                g.Hull.Add(sr);
            }
            List<int> objs = new List<int>(s.Objects);
            objs.Sort((a, b) => f.objects[a].layer != f.objects[b].layer ? f.objects[a].layer.CompareTo(f.objects[b].layer) : f.objects[b].y.CompareTo(f.objects[a].y));
            int rank = 0;
            foreach (int k in objs)
            {
                StationObject o = f.objects[k];
                if (!atlas.Valid(o.s) || o.kind == "lattice") continue;
                bool decal = o.kind == "decal";
                int order = decal ? Lift + 1 : o.layer >= 4f ? Lift + 4 : Lift + 2;
                SpriteRenderer sr = StationRenderer.NewSprite(g.Root, "O", new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, -0.0001f * rank++), order);
                sr.sprite = atlas.GetHD(o.s);
                g.Hull.Add(sr);
                if (o.type != null && o.type.Contains("/shuttle/engine/propulsion")) AddFlame(g, o);
            }
            foreach (int d in s.Doors)
            {
                DoorState ds = sim.Map.Doors[d];
                SpriteRenderer sr = StationRenderer.NewSprite(g.Root, "D", new Vector3(ds.Info.x, ds.Info.y, 0f), Lift + 3);
                sr.sprite = atlas.GetHD(ds.Info.closed);
                g.Hull.Add(sr);
            }
            // what was left aboard rides along, on its tile (it is off the map until the shuttle docks)
            foreach (ItemEntity e in s.Stowed)
            {
                if (e == null || e.Def == null) continue;
                SpriteRenderer sr = StationRenderer.NewSprite(g.Root, "Item", new Vector3(e.Pos.x, e.Pos.y, -0.01f), Lift + 3);
                sr.sprite = ContentDB.Instance.ItemSprite(e);
                g.Hull.Add(sr);
            }
            // light streaking past: bluespace (BM transit space) around the shuttle while it flies
            Sprite glow = SpriteLibrary.Get("glow");
            for (int k = 0; k < 26; k++)
            {
                SpriteRenderer sr = StationRenderer.NewSprite(parent, "Streak", Vector3.zero, Lift + 6);
                sr.transform.SetParent(g.Root, true);
                sr.sprite = glow;
                if (additive != null) sr.sharedMaterial = additive;
                g.Streaks.Add(sr);
                g.StreakAt.Add(new Vector2((float)rnd.NextDouble(), (float)rnd.NextDouble()));
            }
            g.Flash = StationRenderer.NewSprite(parent, "Jump", Vector3.zero, Lift + 7);
            g.Flash.sprite = glow;
            if (additive != null) g.Flash.sharedMaterial = additive;
            g.Flash.enabled = false;
            // its shadow on the ground under a landing shuttle (it is drawn apart from the hull: it does not rise)
            g.Shadow = StationRenderer.NewSprite(parent, "Shadow", Vector3.zero, Lift - 1);
            g.Shadow.sprite = glow;
            g.Shadow.enabled = s.Lands;
            // out of bluespace: a flash where it appears
            if (s.Mode == ShuttleMode.Arriving) g.FlashTime = Time.time;
            return g;
        }

        void AddFlame(Ghost g, StationObject o)
        {
            Sprite glow = SpriteLibrary.Get("glow");
            Vector2 dir = o.dir == 1 ? Vector2.up : o.dir == 4 ? Vector2.right : o.dir == 8 ? Vector2.left : Vector2.down;
            SpriteRenderer sr = StationRenderer.NewSprite(g.Root, "Flame", new Vector3(o.x + 0.5f + dir.x * 0.6f, o.y + 0.5f + dir.y * 0.6f, 0f), Lift + 5);
            sr.sprite = glow;
            if (additive != null) sr.sharedMaterial = additive;
            g.Flames.Add(sr);
            g.FlameDir.Add(dir);
        }

        public void Update(float dt)
        {
            if (ghosts.Count == 0) return;
            float time = Time.time;
            foreach (Ghost g in ghosts.Values)
            {
                ShuttleCraft s = g.Craft;
                if (g.Root == null) continue;
                Vector2 size = g.Max - g.Min, mid = (g.Min + g.Max) * 0.5f;
                Vector2 off = Offset(s, mid);
                // a slight bob as the thrusters fight to hold the line
                float bob = s.Mode == ShuttleMode.Arriving ? Mathf.Sin(time * 7f) * 0.03f * s.Distance : 0f;
                float hgt = Height(s), alpha = Opacity(s);
                // scaled about its middle (higher up = bigger), then moved along its path
                g.Root.localScale = new Vector3(hgt, hgt, 1f);
                g.Root.localPosition = new Vector3(mid.x * (1f - hgt) + off.x + bob * s.OutVec.y, mid.y * (1f - hgt) + off.y + bob * s.OutVec.x, 0f);
                foreach (SpriteRenderer h in g.Hull) h.color = new Color(1f, 1f, 1f, alpha);
                if (g.Shadow != null && s.Lands)
                {
                    float sd = s.Distance;
                    g.Shadow.transform.position = new Vector3(mid.x, mid.y - 0.3f, 0f);
                    g.Shadow.transform.localScale = new Vector3(size.x * (1.6f - 0.5f * sd), size.y * (1.6f - 0.5f * sd), 1f);
                    g.Shadow.color = new Color(0f, 0f, 0f, 0.55f * (1f - sd) * (1f - sd));
                }
                float speed = Mathf.Clamp01(s.Distance * 2.2f);   // how fast it moves now, for the streaks and the flames
                // engines: full burn leaving, braking burn coming in, flickering
                for (int k = 0; k < g.Flames.Count; k++)
                {
                    SpriteRenderer fl = g.Flames[k];
                    float burn = s.Mode == ShuttleMode.Leaving ? 0.6f + speed : 0.35f + speed * 0.8f;
                    float flick = 0.8f + 0.2f * Mathf.Sin(time * 31f + k * 1.7f) + 0.1f * Mathf.Sin(time * 53f + k);
                    Vector2 dir = g.FlameDir[k];
                    float len = (0.9f + burn * 1.6f) * flick, wid = 0.8f;
                    fl.transform.localScale = new Vector3(Mathf.Abs(dir.x) > 0.5f ? len : wid, Mathf.Abs(dir.y) > 0.5f ? len : wid, 1f);
                    fl.color = new Color(0.45f + 0.4f * burn, 0.7f, 1f, Mathf.Clamp01(0.45f * burn * flick) * Mathf.Max(alpha, 0.3f));
                }
                // streaks running back along the line of flight, around the hull
                Vector2 along = -s.OutVec * (s.Mode == ShuttleMode.Arriving ? -1f : 1f);   // the way the shuttle moves
                Vector2 across = new Vector2(-along.y, along.x);
                float span = Mathf.Abs(Vector2.Dot(size, across)) + 10f, run = Mathf.Abs(Vector2.Dot(size, along)) + 26f;
                for (int k = 0; k < g.Streaks.Count; k++)
                {
                    SpriteRenderer st = g.Streaks[k];
                    Vector2 a = g.StreakAt[k];
                    float u = Mathf.Repeat(a.x - time * (0.6f + 2.4f * speed) * (0.7f + a.y * 0.6f), 1f);
                    Vector2 p = mid + across * ((a.y - 0.5f) * span) + along * ((0.5f - u) * run);
                    st.transform.position = new Vector3(p.x + off.x, p.y + off.y, 0f);
                    float len = 0.6f + 9f * speed * (0.5f + a.y);
                    st.transform.localScale = new Vector3(Mathf.Abs(along.x) > 0.5f ? len : 0.1f, Mathf.Abs(along.y) > 0.5f ? len : 0.1f, 1f);
                    float edge = Mathf.Sin(u * Mathf.PI);
                    st.color = new Color(0.55f, 0.8f, 1f, 0.55f * speed * edge * alpha);
                    st.enabled = speed > 0.03f && !s.Lands;
                }
                // the jump: leaving, a white flash swallows it as it reaches bluespace
                if (s.Mode == ShuttleMode.Leaving && s.Distance > 0.8f && g.FlashTime < 0f) g.FlashTime = time;
                if (g.FlashTime >= 0f)
                {
                    float k = (time - g.FlashTime) / 0.6f;
                    g.Flash.enabled = k < 1f;
                    float r = Mathf.Max(size.x, size.y) * (0.9f + k * 1.6f);
                    g.Flash.transform.position = new Vector3(mid.x + off.x, mid.y + off.y, 0f);
                    bool round = s.Lands;
                    g.Flash.transform.localScale = round ? new Vector3(r * 1.3f, r * 1.3f, 1f)
                        : new Vector3(Mathf.Abs(s.OutVec.x) > 0.5f ? r * 2f : r * 0.7f, Mathf.Abs(s.OutVec.y) > 0.5f ? r * 2f : r * 0.7f, 1f);
                    g.Flash.color = new Color(0.8f, 0.95f, 1f, Mathf.Clamp01(1f - k) * 0.75f);
                }
            }
        }
    }
}
