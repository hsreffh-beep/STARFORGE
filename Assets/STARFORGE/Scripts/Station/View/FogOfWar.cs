using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// What the player can see, as in BM (view/opacity): rays from the player's tile stop at walls without windows, shut
    /// solid doors and shut shutters; windows, glass airlocks and windoors let the eye through. The wall or door a ray
    /// stops at is seen itself. Everything else sinks into the dark, and people standing there are not shown.
    /// An admin turns it off for himself (admin panel, console "fov").
    /// </summary>
    public class FogOfWar
    {
        public static FogOfWar Current;
        /// <summary>Off: see the whole station (admins).</summary>
        public static bool Enabled = PlayerPrefs.GetInt("sf.fov", 1) == 1;
        public const int Radius = 22;
        /// <summary>Looking through a security camera: sight is cast from the camera, not from the body.</summary>
        public static Vector2? ViewFrom;
        /// <summary>A ghost (admin observer) sees everything, as BM observers do.</summary>
        public static bool SeeAll;

        readonly StationSim sim;
        readonly StationMap map;
        readonly int w, h;
        readonly float[] vis, target;
        readonly bool[] wallOpaque;
        readonly Color32[] px;
        readonly Texture2D tex;
        readonly SpriteRenderer view;
        float timer;
        Int2 lastCell = new Int2(-999, -999);
        Vector2 lastPos = new Vector2(-999f, -999f);

        public FogOfWar(StationSim sim, Transform root, int order)
        {
            this.sim = sim;
            map = sim.Map;
            w = map.Width; h = map.Height;
            vis = new float[w * h];
            target = new float[w * h];
            px = new Color32[w * h];
            wallOpaque = new bool[w * h];
            bool[] window = new bool[w * h];
            foreach (StationObject o in map.File.objects) if (o.kind == "window" || o.kind == "grille") window[o.x + o.y * w] = true;
            for (int i = 0; i < w * h; i++) wallOpaque[i] = map.File.turfKind[i] == StationFile.TurfWall && !window[i];
            tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            view = StationRenderer.NewSprite(root, "FogOfWar", Vector3.zero, order);
            view.sprite = Sprite.Create(tex, new Rect(0, 0, w, h), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
            Shader soft = Resources.Load<Shader>("Shaders/FogSoft");
            if (soft != null) view.sharedMaterial = new Material(soft);   // blurred edges, no tile steps
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(2, 4, 12, 242);   // all dark until seen
            Current = this;
            sim.ObjectsChanged += OnObjectsChanged;
            Refresh(0f, true);
        }

        /// <summary>A wall built or taken down, a window put in or smashed: sight follows at once.</summary>
        void OnObjectsChanged(Int2 cell)
        {
            if (Current != this) { sim.ObjectsChanged -= OnObjectsChanged; return; }
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cell.x + dx, y = cell.y + dy;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    bool window = false;
                    foreach (int k in map.ObjectsAt(x, y))
                    {
                        if (map.Removed[k]) continue;
                        string kind = map.File.objects[k].kind;
                        if (kind == "window" || kind == "grille") { window = true; break; }
                    }
                    wallOpaque[x + y * w] = map.File.turfKind[x + y * w] == StationFile.TurfWall && !window;
                }
            timer = 0f;   // recast on the next frame
        }

        bool Opaque(int x, int y)
        {
            int i = x + y * w;
            if (wallOpaque[i]) return true;
            DoorState d = map.DoorAt(x, y);
            if (d == null || d.Open || d.Info.windoor) return false;
            string t = d.Info.type ?? "";
            if (d.Info.kind == "firelock") return false;
            return !t.Contains("glass");   // a shut solid airlock, a shut shutter or blast door
        }

        /// <summary>Is this point seen by the player now (always when the fog is off)?</summary>
        public bool Sees(Vector2 p)
        {
            if (!Enabled || SeeAll) return true;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            return target[x + y * w] > 0.5f;
        }

        public static bool Visible(Vector2 p) { return Current == null || Current.Sees(p); }

        public void Refresh(float dt, bool force)
        {
            CrewMember me = sim.Player;
            view.enabled = Enabled && me != null && !SeeAll;
            if (!view.enabled) return;
            timer -= dt;
            // rays from where the eyes really are (not the tile centre), recast as soon as the person has moved a little:
            // the edge of sight slides with them instead of jumping a tile at a time
            Vector2 pos = ViewFrom ?? me.Position;
            Int2 cell = new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            bool jump = (pos - lastPos).sqrMagnitude > 9f;   // switched to a camera or back: no slow fade across the map
            if (timer <= 0f || force || cell != lastCell || (pos - lastPos).sqrMagnitude > 0.04f)
            {
                timer = 0.1f;
                lastCell = cell;
                lastPos = pos;
                if (jump) System.Array.Clear(target, 0, target.Length);
                Cast(cell, pos);
                if (jump)
                {
                    // everything around the old point of view goes dark at once, the new view shows at once
                    for (int i = 0; i < vis.Length; i++) { if (target[i] <= 0f) vis[i] = 0f; px[i] = new Color32(2, 4, 12, (byte)(target[i] > 0f ? 0 : 242)); }
                    force = true;
                }
            }
            // fade toward what is seen now: things come out of the dark softly and sink back a little slower
            float kIn = force ? 1f : Mathf.Clamp01(dt * 7f), kOut = force ? 1f : Mathf.Clamp01(dt * 4f);
            int x0 = Mathf.Max(0, lastCell.x - Radius - 2), x1 = Mathf.Min(w - 1, lastCell.x + Radius + 2);
            int y0 = Mathf.Max(0, lastCell.y - Radius - 2), y1 = Mathf.Min(h - 1, lastCell.y + Radius + 2);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = x + y * w;
                    vis[i] += (target[i] - vis[i]) * (target[i] > vis[i] ? kIn : kOut);
                    byte a = (byte)(Mathf.Clamp01(1f - vis[i]) * 242f);
                    px[i] = new Color32(2, 4, 12, a);   // the dark of space, a little blue
                }
            tex.SetPixels32(px);
            tex.Apply(false);
        }

        int[] stampOf;
        int stampGen;

        Vector2 eye;

        void Cast(Int2 c, Vector2 eyePos)
        {
            eye = eyePos;
            int x0 = Mathf.Max(0, c.x - Radius - 2), x1 = Mathf.Min(w - 1, c.x + Radius + 2);
            int y0 = Mathf.Max(0, c.y - Radius - 2), y1 = Mathf.Min(h - 1, c.y + Radius + 2);
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) target[x + y * w] = 0f;
            if (c.x < 0 || c.y < 0 || c.x >= w || c.y >= h) return;
            target[c.x + c.y * w] = 1f;
            // a ray to every tile on the edge of the square: everything it crosses until an opaque tile is seen
            for (int t = -Radius; t <= Radius; t++)
            {
                Ray(c, c.x + t, c.y - Radius);
                Ray(c, c.x + t, c.y + Radius);
                Ray(c, c.x - Radius, c.y + t);
                Ray(c, c.x + Radius, c.y + t);
            }
            // walls next to seen floor show their face (the corners rays slip past)
            for (int y = y0 + 1; y < y1; y++)
                for (int x = x0 + 1; x < x1; x++)
                {
                    int i = x + y * w;
                    if (target[i] > 0f || !Opaque(x, y)) continue;
                    if ((target[i - 1] > 0f && !Opaque(x - 1, y)) || (target[i + 1] > 0f && !Opaque(x + 1, y))
                        || (target[i - w] > 0f && !Opaque(x, y - 1)) || (target[i + w] > 0f && !Opaque(x, y + 1))) target[i] = 1f;
                }
        }

        void Ray(Int2 c, int tx, int ty)
        {
            float dx = tx - c.x, dy = ty - c.y;
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) * 2f);
            if (steps == 0) return;
            float sx = dx / steps, sy = dy / steps;
            float x = eye.x, y = eye.y;
            if (Mathf.FloorToInt(x) != c.x || Mathf.FloorToInt(y) != c.y) { x = c.x + 0.5f; y = c.y + 0.5f; }
            dx = tx + 0.5f - x; dy = ty + 0.5f - y;
            steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) * 2f);
            if (steps == 0) return;
            sx = dx / steps; sy = dy / steps;
            float r2 = Radius * Radius;
            for (int s = 0; s < steps; s++)
            {
                x += sx; y += sy;
                int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
                if (ix < 0 || iy < 0 || ix >= w || iy >= h) return;
                if ((ix - c.x) * (ix - c.x) + (iy - c.y) * (iy - c.y) > r2) return;
                target[ix + iy * w] = 1f;
                if (Opaque(ix, iy) && (ix != c.x || iy != c.y)) return;   // a wall camera looks out of its own tile
            }
        }
    }
}
