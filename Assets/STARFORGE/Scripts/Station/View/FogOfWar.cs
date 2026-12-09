using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Per-player line-of-sight mask. Rays stop at opaque walls and shut solid doors; the blocking tile itself remains
    /// visible. The mask is supersampled and temporally eased, while gameplay visibility stays binary and immediate.
    /// This separation is intentional: a visual feather must never reveal a pawn or a chat bubble through a wall.
    /// </summary>
    public class FogOfWar
    {
        public static FogOfWar Current;
        public static bool Enabled = PlayerPrefs.GetInt("sf.fov", 1) == 1;
        public const int Radius = 22;
        const int Supersample = 2;
        public static Vector2? ViewFrom;
        public static bool SeeAll;

        readonly StationSim sim;
        readonly StationMap map;
        readonly int w, h, tw, th;
        readonly float[] vis, target;
        readonly bool[] wallOpaque;
        readonly Color32[] px;
        readonly Texture2D tex;
        readonly SpriteRenderer view;
        readonly Material fogMaterial;
        float timer;
        Int2 lastCell = new Int2(-999, -999);
        Vector2 lastPos = new Vector2(-999f, -999f);
        bool hasPosition, wasEnabled, forceCast;
        bool[] window;

        public FogOfWar(StationSim sim, Transform root, int order)
        {
            this.sim = sim;
            map = sim.Map;
            w = map.Width;
            h = map.Height;
            tw = w * Supersample;
            th = h * Supersample;
            vis = new float[w * h];
            target = new float[w * h];
            px = new Color32[tw * th];
            wallOpaque = new bool[w * h];
            window = new bool[w * h];

            foreach (StationObject o in map.File.objects)
                if (o.kind == "window" || o.kind == "grille")
                    window[o.x + o.y * w] = true;
            for (int i = 0; i < w * h; i++)
                wallOpaque[i] = map.File.turfKind[i] == StationFile.TurfWall && !window[i];

            tex = new Texture2D(tw, th, TextureFormat.RGBA32, false);
            tex.name = "STARFORGE_FogOfWar_2x";
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 255);
            tex.SetPixels32(px);
            tex.Apply(false);

            view = StationRenderer.NewSprite(root, "FogOfWar", Vector3.zero, order);
            view.sprite = Sprite.Create(tex, new Rect(0, 0, tw, th), Vector2.zero, Supersample, 0, SpriteMeshType.FullRect);
            Shader soft = Resources.Load<Shader>("Shaders/FogSoft");
            if (soft != null && soft.isSupported)
            {
                fogMaterial = new Material(soft);
                fogMaterial.hideFlags = HideFlags.HideAndDontSave;
                fogMaterial.SetFloat("_Spread", 1f);
                fogMaterial.SetColor("_FogColor", Color.black);
                view.sharedMaterial = fogMaterial;
            }

            Current = this;
            sim.ObjectsChanged += OnObjectsChanged;
            sim.ShuttleChanged += OnShuttleChanged;
            forceCast = true;
            Refresh(0f, true);
        }

        /// <summary>A shuttle docked or left: its walls block the view again, or no longer.</summary>
        void OnShuttleChanged(ShuttleCraft s)
        {
            if (Current != this) { sim.ShuttleChanged -= OnShuttleChanged; return; }
            foreach (int i in s.Cells) OnObjectsChanged(map.FromIndex(i));
        }

        void OnObjectsChanged(Int2 cell)
        {
            if (Current != this)
            {
                sim.ObjectsChanged -= OnObjectsChanged;
                return;
            }
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cell.x + dx, y = cell.y + dy;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    bool hasWindow = false;
                    foreach (int k in map.ObjectsAt(x, y))
                    {
                        if (map.Removed[k]) continue;
                        string kind = map.File.objects[k].kind;
                        if (kind == "window" || kind == "grille") { hasWindow = true; break; }
                    }
                    wallOpaque[x + y * w] = map.File.turfKind[x + y * w] == StationFile.TurfWall && !hasWindow;
                }
            forceCast = true;
            timer = 0f;
        }

        bool Opaque(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return true;
            int i = x + y * w;
            if (wallOpaque[i]) return true;
            if (sim.PolarizedDark(i)) return true;   // WhiteMoon polarized window, darkened
            DoorState d = map.DoorAt(x, y);
            if (d == null || d.Open || d.Info.windoor) return false;
            string type = d.Info.type ?? "";
            if (d.Info.kind == "firelock") return false;
            return !type.Contains("glass");
        }

        /// <summary>Binary gameplay visibility. The shader's feathered edge is visual only.</summary>
        public bool Sees(Vector2 p)
        {
            if (!Enabled || SeeAll) return true;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            return target[x + y * w] > 0.5f && !BehindHelmet(p);
        }

        /// <summary>Sierra vision_cone: a helmet narrows the view — what is behind the wearer (90° of it, 180° under a
        /// visor that covers the face too) is not seen, more than a tile away.</summary>
        bool BehindHelmet(Vector2 p)
        {
            CrewMember me = sim.Player;
            if (me == null || me.Dead) return false;
            ItemEntity head;
            if (!me.Worn.TryGetValue("head", out head) || head == null || !head.Def.type.StartsWith("/obj/item/clothing/head/helmet")) return false;
            Vector2 d = p - me.Position;
            if (d.sqrMagnitude < 2.2f) return false;
            Vector2 face = me.Facing == 0 ? Vector2.down : me.Facing == 1 ? Vector2.up : me.Facing == 2 ? Vector2.right : Vector2.left;
            string t = head.Def.type;
            bool visor = t.Contains("space") || t.Contains("swat") || t.Contains("riot") || t.Contains("visor") || t.Contains("hardsuit") || t.Contains("knight");
            float half = visor ? 90f : 45f;   // the blind cone behind: FOV_180 / FOV_90
            return Vector2.Angle(-face, d) < half;
        }

        public static bool Visible(Vector2 p) { return Current == null || Current.Sees(p); }

        public void Refresh(float dt, bool force)
        {
            CrewMember me = sim.Player;
            bool draw = Enabled && me != null && !SeeAll;
            view.enabled = draw;
            if (!draw)
            {
                wasEnabled = false;
                return;
            }

            dt = Mathf.Clamp(dt, 0f, 0.1f);
            timer -= dt;
            Vector2 pos = ViewFrom ?? me.Position;
            Int2 cell = new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            float moved2 = hasPosition ? (pos - lastPos).sqrMagnitude : float.PositiveInfinity;
            bool snap = !hasPosition || !wasEnabled || moved2 > 9f;
            bool recast = force || forceCast || timer <= 0f || cell != lastCell || moved2 > 0.0025f;

            if (recast)
            {
                // Clear the entire target field, not only the new radius. Otherwise a camera/player move can leave
                // old visible islands behind forever outside the next cast's bounding rectangle.
                System.Array.Clear(target, 0, target.Length);
                Cast(cell, pos);
                timer = 0.055f;
                lastCell = cell;
                lastPos = pos;
                hasPosition = true;
                forceCast = false;
                if (snap) System.Array.Copy(target, vis, target.Length);
            }

            float kIn = 1f - Mathf.Exp(-dt * 15f);
            float kOut = 1f - Mathf.Exp(-dt * 28f);
            bool changed = snap || moved2 > 0.0025f;
            int mapIndex = 0;
            for (int y = 0; y < h; y++)
            {
                int row0 = (y * Supersample) * tw;
                int row1 = row0 + tw;
                for (int x = 0; x < w; x++, mapIndex++)
                {
                    float old = vis[mapIndex];
                    float want = target[mapIndex];
                    // Occlusion is immediate (no stale peek through a newly closed wall); only newly revealed
                    // cells and the radial vision edge ease in over time.
                    float value = snap ? want : (want <= 0.0001f ? 0f : old + (want - old) * (want > old ? kIn : kOut));
                    if (Mathf.Abs(value - old) > 0.0015f) changed = true;
                    vis[mapIndex] = value;
                    int x2 = x * Supersample;
                    int p0 = row0 + x2;
                    if (want > 0f && !Opaque(x, y))
                    {
                        // Evaluate the radial feather at each sub-pixel. Hidden cells are never interpolated
                        // from their neighbors, so a wall cannot leak visibility into the room behind it.
                        float center = Mathf.Max(0.0001f, want);
                        for (int sy = 0; sy < Supersample; sy++)
                            for (int sx = 0; sx < Supersample; sx++)
                            {
                                float wx = x + (sx + 0.5f) / Supersample;
                                float wy = y + (sy + 0.5f) / Supersample;
                                float dx = wx - pos.x, dy = wy - pos.y;
                                float d = Mathf.Sqrt(dx * dx + dy * dy);
                                float edge = Mathf.InverseLerp(Radius - 2.8f, Radius - 0.05f, d);
                                float radial = 1f - Mathf.SmoothStep(0f, 1f, edge);
                                float subVis = value * Mathf.Clamp01(radial / center);
                                byte alpha = (byte)Mathf.Clamp(255f - subVis * 255f, 0f, 255f);
                                px[row0 + sy * tw + x2 + sx] = new Color32(0, 0, 0, alpha);
                            }
                    }
                    else
                    {
                        byte a = (byte)Mathf.Clamp(255f - value * 255f, 0f, 255f);
                        Color32 fogPixel = new Color32(0, 0, 0, a);
                        px[p0] = fogPixel;
                        px[p0 + 1] = fogPixel;
                        px[row1 + x2] = fogPixel;
                        px[row1 + x2 + 1] = fogPixel;
                    }
                }
            }

            // Avoid a full texture upload on idle frames after the transition has settled.
            if (changed)
            {
                tex.SetPixels32(px);
                tex.Apply(false);
            }
            wasEnabled = true;
        }

        public void Dispose()
        {
            sim.ObjectsChanged -= OnObjectsChanged;
            sim.ShuttleChanged -= OnShuttleChanged;
            if (Current == this) Current = null;
            if (view != null && view.sprite != null) Object.Destroy(view.sprite);
            if (fogMaterial != null) Object.Destroy(fogMaterial);
            if (tex != null) Object.Destroy(tex);
        }

        void Cast(Int2 c, Vector2 eyePos)
        {
            int x0 = Mathf.Max(0, c.x - Radius - 2), x1 = Mathf.Min(w - 1, c.x + Radius + 2);
            int y0 = Mathf.Max(0, c.y - Radius - 2), y1 = Mathf.Min(h - 1, c.y + Radius + 2);
            if (c.x < 0 || c.y < 0 || c.x >= w || c.y >= h) return;
            target[c.x + c.y * w] = 1f;

            // Rays to every perimeter tile produce a circular field with wall-aware visibility.
            for (int t = -Radius; t <= Radius; t++)
            {
                Ray(c, c.x + t, c.y - Radius, eyePos);
                Ray(c, c.x + t, c.y + Radius, eyePos);
                Ray(c, c.x - Radius, c.y + t, eyePos);
                Ray(c, c.x + Radius, c.y + t, eyePos);
            }

            // Show the wall face bordering visible floor; rays can miss a diagonal corner otherwise.
            for (int y = y0 + 1; y < y1; y++)
                for (int x = x0 + 1; x < x1; x++)
                {
                    int i = x + y * w;
                    if (target[i] > 0f || !Opaque(x, y)) continue;
                    if ((target[i - 1] > 0f && !Opaque(x - 1, y)) || (target[i + 1] > 0f && !Opaque(x + 1, y))
                        || (target[i - w] > 0f && !Opaque(x, y - 1)) || (target[i + w] > 0f && !Opaque(x, y + 1)))
                        target[i] = 1f;
                }

            // Fade only the outer edge of the actually visible field. Do not blur across a wall: that would leak
            // fragments of rooms which the ray caster deliberately occluded. Visible wall faces stay fully readable.
            int fx0 = Mathf.Max(0, c.x - Radius), fx1 = Mathf.Min(w - 1, c.x + Radius);
            int fy0 = Mathf.Max(0, c.y - Radius), fy1 = Mathf.Min(h - 1, c.y + Radius);
            for (int y = fy0; y <= fy1; y++)
                for (int x = fx0; x <= fx1; x++)
                {
                    int i = x + y * w;
                    if (target[i] <= 0f || Opaque(x, y)) continue;
                    float dx = x + 0.5f - eyePos.x, dy = y + 0.5f - eyePos.y;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    if (distance > Radius - 2.8f)
                    {
                        float edge = Mathf.InverseLerp(Radius - 2.8f, Radius - 0.05f, distance);
                        target[i] = 1f - Mathf.SmoothStep(0f, 1f, edge);
                    }
                }
        }

        void Ray(Int2 c, int tx, int ty, Vector2 eyePos)
        {
            float x = eyePos.x, y = eyePos.y;
            if (Mathf.FloorToInt(x) != c.x || Mathf.FloorToInt(y) != c.y)
            {
                x = c.x + 0.5f;
                y = c.y + 0.5f;
            }
            float dx = tx + 0.5f - x;
            float dy = ty + 0.5f - y;
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) * 2f);
            if (steps <= 0) return;
            float sx = dx / steps, sy = dy / steps;
            float r2 = Radius * Radius;
            for (int s = 0; s <= steps; s++)
            {
                x += sx;
                y += sy;
                int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
                if (ix < 0 || iy < 0 || ix >= w || iy >= h) return;
                int ox = ix - c.x, oy = iy - c.y;
                if (ox * ox + oy * oy > r2) return;
                target[ix + iy * w] = 1f;
                if ((ix != c.x || iy != c.y) && Opaque(ix, iy)) return;
            }
        }
    }
}
