using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Draws the station: tiles and static objects in chunk meshes, floor items, doors, messes, breaches,
    /// a 2D light map (lamps blocked by walls, emergency light, fire), lamp halos, a gas overlay and a parallax starfield.
    /// </summary>
    public class StationRenderer : MonoBehaviour
    {
        public const int Chunk = 16;
        public const int OrderSpace = -100, OrderTurf = 0, OrderObjects = 5, OrderItems = 7, OrderDoors = 8, OrderPawns = 20, OrderHigh = 30,
                         OrderGas = 34, OrderLight = 40, OrderGlow = 41, OrderMarkers = 45;

        StationSim sim;
        StationMap map;
        StationAtlas atlas;
        Material[] materials;
        Material itemMaterial, lightMaterial, additive;
        readonly List<SpriteRenderer> doorViews = new List<SpriteRenderer>();
        readonly Dictionary<int, GameObject> itemChunks = new Dictionary<int, GameObject>();
        readonly HashSet<int> dirtyItemChunks = new HashSet<int>();
        readonly List<SpriteRenderer> messViews = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> breachViews = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> glows = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> markers = new List<SpriteRenderer>();
        bool messesDirty = true;
        Transform root;
        Material spaceMaterial;
        Transform spaceQuad;
        Texture2D lightTex, gasTex;
        Color32[] lightPx, gasPx;
        float[] lr, lg, lb;
        int[] stamp, queue;
        int stampGen;
        bool[] opaque;
        float lightTimer, gasTimer;
        public bool LightingEnabled = true;
        public bool GasOverlay = true;

        public static SpriteRenderer NewSprite(Transform parent, string name, Vector3 pos, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sortingOrder = order;
            return sr;
        }

        static Material defaultSprite;

        /// <summary>The built-in sprite material, taken from a temporary SpriteRenderer (always included in builds).</summary>
        public static Material DefaultSpriteMaterial()
        {
            if (defaultSprite != null) return defaultSprite;
            GameObject tmp = new GameObject("tmp");
            defaultSprite = tmp.AddComponent<SpriteRenderer>().sharedMaterial;
            Destroy(tmp);
            return defaultSprite;
        }

        class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> tri = new List<int>();
        }

        public void Build(StationSim s, StationAtlas stationAtlas)
        {
            Clear();
            sim = s;
            map = s.Map;
            atlas = stationAtlas;
            root = new GameObject("Station").transform;
            root.SetParent(transform, false);

            Material template = DefaultSpriteMaterial();
            materials = new Material[atlas.SheetCount];
            for (int i = 0; i < materials.Length; i++)
            {
                materials[i] = new Material(template);
                materials[i].mainTexture = atlas.Sheet(i);
            }
            itemMaterial = new Material(template);
            itemMaterial.mainTexture = ContentDB.Instance.ItemSheet(0);
            Shader lightShader = Resources.Load<Shader>("Shaders/LightOverlay");
            Shader addShader = Resources.Load<Shader>("Shaders/Additive");
            lightMaterial = lightShader != null ? new Material(lightShader) : null;
            additive = addShader != null ? new Material(addShader) : new Material(template);

            BuildStatic();
            BuildDoors();
            BuildClosets();
            BuildSpace();
            BuildLighting();
            sim.ItemsChanged += OnItemsChanged;
            sim.MessesChanged += OnMessesChanged;
            sim.ObjectsChanged += OnObjectsChanged;
            for (int c = 0; c < ChunksX * ChunksY; c++) dirtyItemChunks.Add(c);
        }

        void Clear()
        {
            if (sim != null) { sim.ItemsChanged -= OnItemsChanged; sim.MessesChanged -= OnMessesChanged; sim.ObjectsChanged -= OnObjectsChanged; }
            effectViews.Clear();
            if (root != null) Destroy(root.gameObject);
            if (spaceQuad != null) Destroy(spaceQuad.gameObject);
            doorViews.Clear(); itemChunks.Clear(); messViews.Clear(); breachViews.Clear(); glows.Clear(); markers.Clear();
            dirtyItemChunks.Clear();
        }

        void OnDestroy() { if (sim != null) { sim.ItemsChanged -= OnItemsChanged; sim.MessesChanged -= OnMessesChanged; sim.ObjectsChanged -= OnObjectsChanged; } }

        void OnItemsChanged(Int2 cell) { if (map.InBounds(cell.x, cell.y)) dirtyItemChunks.Add(cell.x / Chunk + cell.y / Chunk * ChunksX); }
        void OnMessesChanged() { messesDirty = true; }

        int ChunksX { get { return (map.Width + Chunk - 1) / Chunk; } }
        int ChunksY { get { return (map.Height + Chunk - 1) / Chunk; } }

        // ------------------------------------------------------------ static geometry

        List<int>[] chunkObjects;
        List<GameObject>[] chunkViews;

        void BuildStatic()
        {
            StationFile f = map.File;
            chunkObjects = new List<int>[ChunksX * ChunksY];
            chunkViews = new List<GameObject>[ChunksX * ChunksY];
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (o.kind == "closet") continue;   // drawn by BuildClosets so they can open
                int c = (o.x / Chunk) + (o.y / Chunk) * ChunksX;
                if (chunkObjects[c] == null) chunkObjects[c] = new List<int>();
                chunkObjects[c].Add(k);
            }
            for (int c = 0; c < ChunksX * ChunksY; c++) BuildStaticChunk(c);
        }

        /// <summary>Turf and the objects still standing in one chunk (rebuilt when a window breaks).</summary>
        void BuildStaticChunk(int c)
        {
            StationFile f = map.File;
            if (chunkViews[c] != null) foreach (GameObject g in chunkViews[c]) if (g != null) Destroy(g);
            chunkViews[c] = new List<GameObject>();
            int cx = c % ChunksX, cy = c / ChunksX;
            Dictionary<int, Batch> turf = new Dictionary<int, Batch>(), objs = new Dictionary<int, Batch>(), high = new Dictionary<int, Batch>();
            for (int y = cy * Chunk; y < Mathf.Min(f.height, (cy + 1) * Chunk); y++)
                for (int x = cx * Chunk; x < Mathf.Min(f.width, (cx + 1) * Chunk); x++)
                {
                    int s = f.turfSprite[x + y * f.width];
                    if (atlas.Valid(s)) Quad(turf, atlas.Rect(s), atlas.Sheet(atlas.Rect(s).sheet), x, y, 0f, 0f);
                }
            List<int> list = chunkObjects[c];
            if (list != null)
            {
                list.Sort((a, b) => f.objects[a].layer != f.objects[b].layer ? f.objects[a].layer.CompareTo(f.objects[b].layer) : f.objects[b].y.CompareTo(f.objects[a].y));
                foreach (int k in list)
                {
                    StationObject o = f.objects[k];
                    if (!map.Removed[k] && atlas.Valid(o.s)) Quad(o.layer >= 4f ? high : objs, atlas.Rect(o.s), atlas.Sheet(atlas.Rect(o.s).sheet), o.x, o.y, o.px, o.py);
                }
            }
            EmitAll(turf, "Turf", cx, cy, OrderTurf, chunkViews[c]);
            EmitAll(objs, "Objects", cx, cy, OrderObjects, chunkViews[c]);
            EmitAll(high, "High", cx, cy, OrderHigh, chunkViews[c]);
        }

        void EmitAll(Dictionary<int, Batch> batches, string label, int cx, int cy, int order, List<GameObject> into)
        {
            foreach (KeyValuePair<int, Batch> kv in batches)
            {
                Dictionary<int, Batch> one = new Dictionary<int, Batch>();
                one.Add(kv.Key, kv.Value);
                GameObject g = Emit(one, label, cx, cy, order, materials, root);
                if (g != null) into.Add(g);
            }
        }

        void OnObjectsChanged(Int2 cell)
        {
            if (map.InBounds(cell.x, cell.y)) BuildStaticChunk(cell.x / Chunk + cell.y / Chunk * ChunksX);
        }

        // ------------------------------------------------------------ effects

        readonly List<SpriteRenderer> effectViews = new List<SpriteRenderer>();

        /// <summary>Shot tracers (a stretched glowing line), impact sparks and glass shards from the simulation.</summary>
        void RefreshEffects()
        {
            int n = 0;
            Sprite white = SpriteLibrary.Get("white");
            Sprite glow = SpriteLibrary.Get("glow");
            foreach (VisualEffect e in sim.Effects)
            {
                float t = e.Age / Mathf.Max(0.01f, e.Life);
                int parts = e.Kind == "shards" ? 6 : e.Kind == "spark" ? 3 : 1;
                for (int p = 0; p < parts; p++)
                {
                    if (n >= effectViews.Count)
                    {
                        SpriteRenderer sr = NewSprite(root, "Fx", Vector3.zero, OrderMarkers - 1);
                        sr.sharedMaterial = additive;
                        effectViews.Add(sr);
                    }
                    SpriteRenderer v = effectViews[n++];
                    v.enabled = true;
                    Color c = e.Color;
                    c.a = 1f - t;
                    v.color = c;
                    if (e.Kind == "tracer")
                    {
                        Vector2 d = e.To - e.From;
                        v.sprite = white;
                        float len = d.magnitude;
                        float ppu = white.pixelsPerUnit / Mathf.Max(1f, white.rect.width);
                        v.transform.position = new Vector3((e.From.x + e.To.x) * 0.5f, (e.From.y + e.To.y) * 0.5f, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                        v.transform.localScale = new Vector3(len * ppu, 0.07f * ppu * (1f - t * 0.5f), 1f);
                    }
                    else
                    {
                        // Particles fly out from the impact point and fade.
                        float a = (p * 2.399f + e.From.x * 13f) % (Mathf.PI * 2f);
                        float r = (e.Kind == "shards" ? 0.6f : 0.3f) * t;
                        v.sprite = e.Kind == "shards" ? white : glow;
                        v.transform.position = new Vector3(e.From.x + Mathf.Cos(a) * r, e.From.y + Mathf.Sin(a) * r - (e.Kind == "shards" ? t * t * 0.3f : 0f), 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, a * 57f + t * 200f);
                        float s = e.Kind == "shards" ? 0.08f / (white.rect.width / white.pixelsPerUnit) : 0.35f * (1f - t);
                        v.transform.localScale = new Vector3(s, s * (e.Kind == "shards" ? 0.6f : 1f), 1f);
                    }
                }
            }
            for (int i = n; i < effectViews.Count; i++) effectViews[i].enabled = false;
        }

        static void Quad(Dictionary<int, Batch> batches, StationSprite r, Texture2D sheet, float x, float y, float px, float py)
        {
            Batch b;
            if (!batches.TryGetValue(r.sheet, out b)) { b = new Batch(); batches.Add(r.sheet, b); }
            float x0 = x + px / 32f, y0 = y + py / 32f, x1 = x0 + r.w / 32f, y1 = y0 + r.h / 32f;
            float u0 = r.x / (float)sheet.width, v0 = r.y / (float)sheet.height;
            float u1 = (r.x + r.w) / (float)sheet.width, v1 = (r.y + r.h) / (float)sheet.height;
            int i = b.v.Count;
            b.v.Add(new Vector3(x0, y0)); b.v.Add(new Vector3(x0, y1)); b.v.Add(new Vector3(x1, y1)); b.v.Add(new Vector3(x1, y0));
            b.uv.Add(new Vector2(u0, v0)); b.uv.Add(new Vector2(u0, v1)); b.uv.Add(new Vector2(u1, v1)); b.uv.Add(new Vector2(u1, v0));
            b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2);
            b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
        }

        static GameObject Emit(Dictionary<int, Batch> batches, string label, int cx, int cy, int order, Material[] mats, Transform parent)
        {
            GameObject last = null;
            foreach (KeyValuePair<int, Batch> kv in batches)
            {
                Mesh mesh = new Mesh();
                mesh.SetVertices(kv.Value.v);
                mesh.SetUVs(0, kv.Value.uv);
                mesh.SetTriangles(kv.Value.tri, 0);
                mesh.RecalculateBounds();
                GameObject go = new GameObject(label + "_" + cx + "_" + cy);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[Mathf.Min(kv.Key, mats.Length - 1)];
                mr.sortingOrder = order;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                last = go;
            }
            return last;
        }

        void BuildDoors()
        {
            Transform doors = new GameObject("Doors").transform;
            doors.SetParent(root, false);
            foreach (DoorState d in map.Doors)
            {
                SpriteRenderer sr = NewSprite(doors, "Door", new Vector3(d.Info.x, d.Info.y, 0f), OrderDoors);
                sr.sprite = atlas.Get(d.Info.closed);
                doorViews.Add(sr);
            }
        }

        readonly List<KeyValuePair<Machine, SpriteRenderer>> closetViews = new List<KeyValuePair<Machine, SpriteRenderer>>();
        readonly List<SpriteRenderer> mechViews = new List<SpriteRenderer>();

        void BuildClosets()
        {
            closetViews.Clear();
            mechViews.Clear();
            Transform parent = new GameObject("Closets").transform;
            parent.SetParent(root, false);
            foreach (Machine m in sim.Machines)
            {
                if (m.Cls != "closet" || m.ObjIndex < 0 || m.ObjIndex >= map.File.objects.Length) continue;
                StationObject o = map.File.objects[m.ObjIndex];
                SpriteRenderer sr = NewSprite(parent, "Closet", new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f), OrderObjects + 1);
                sr.sprite = atlas.Get(o.s);
                closetViews.Add(new KeyValuePair<Machine, SpriteRenderer>(m, sr));
            }
        }

        void RefreshContainersAndMechs()
        {
            foreach (KeyValuePair<Machine, SpriteRenderer> kv in closetViews)
            {
                Machine m = kv.Key;
                int s = m.Opened && m.Info.spriteOpen >= 0 ? m.Info.spriteOpen : map.File.objects[m.ObjIndex].s;
                Sprite sp = atlas.Get(s);
                if (kv.Value.sprite != sp) kv.Value.sprite = sp;
            }
            // Parked mechs: the item is a whole APLU, not its chassis part.
            int n = 0;
            Sprite[] body = CharacterSprites.Body("mech_ripley_empty");
            foreach (ItemEntity e in sim.Items)
            {
                if (e.Def.kind != "mech" || e.Holder != null || e.Container != null || body == null) continue;
                if (n >= mechViews.Count) mechViews.Add(NewSprite(root, "Mech", Vector3.zero, OrderPawns - 1));
                mechViews[n].sprite = body[0];
                mechViews[n].transform.position = new Vector3(e.Pos.x, e.Pos.y, e.Pos.y * 0.01f);
                mechViews[n].enabled = true;
                n++;
            }
            for (int i = n; i < mechViews.Count; i++) mechViews[i].enabled = false;
        }

        void RebuildItemChunk(int c)
        {
            GameObject old;
            if (itemChunks.TryGetValue(c, out old) && old != null) Destroy(old);
            itemChunks.Remove(c);
            int cx = c % ChunksX, cy = c / ChunksX;
            Dictionary<int, Batch> batch = new Dictionary<int, Batch>();
            ContentDB db = ContentDB.Instance;
            Texture2D sheet = db.ItemSheet(0);
            if (sheet == null) return;
            for (int y = cy * Chunk; y < (cy + 1) * Chunk; y++)
                for (int x = cx * Chunk; x < (cx + 1) * Chunk; x++)
                {
                    List<ItemEntity> l = sim.ItemsAt(new Int2(x, y));
                    if (l == null) continue;
                    foreach (ItemEntity e in l)
                    {
                        if (e.Def.kind == "mech") continue;   // drawn whole by RefreshContainersAndMechs
                        StationSprite r = db.ItemRect(e.Def);
                        if (r == null) continue;
                        Quad(batch, r, sheet, e.Pos.x - r.w / 64f, e.Pos.y - r.h / 64f, 0f, 0f);
                    }
                }
            GameObject go = Emit(batch, "Items", cx, cy, OrderItems, new[] { itemMaterial }, root);
            if (go != null) itemChunks[c] = go;
        }

        // ------------------------------------------------------------ space

        void BuildSpace()
        {
            const int S = 512;
            Texture2D stars = new Texture2D(S, S, TextureFormat.RGBA32, false);
            stars.filterMode = FilterMode.Bilinear;
            stars.wrapMode = TextureWrapMode.Repeat;
            Color32[] px = new Color32[S * S];
            System.Random r = new System.Random(7);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float n = Mathf.PerlinNoise(x * 0.008f, y * 0.008f) * 0.7f + Mathf.PerlinNoise(x * 0.025f + 40f, y * 0.025f) * 0.3f;
                    float m = Mathf.PerlinNoise(x * 0.006f + 100f, y * 0.006f + 50f);
                    float neb = Mathf.Clamp01((n - 0.45f) * 1.6f);
                    px[x + y * S] = new Color32((byte)(6 + neb * 40 * m), (byte)(8 + neb * 18), (byte)(18 + neb * 55), 255);
                }
            for (int k = 0; k < 900; k++)
            {
                int i = r.Next(px.Length);
                byte b = (byte)(110 + r.Next(145));
                Color32 c = r.Next(7) == 0 ? new Color32((byte)(b * 0.7f), (byte)(b * 0.85f), b, 255) : (r.Next(9) == 0 ? new Color32(b, (byte)(b * 0.85f), (byte)(b * 0.6f), 255) : new Color32(b, b, b, 255));
                px[i] = c;
                if (r.Next(12) == 0 && i + 1 < px.Length) px[i + 1] = new Color32((byte)(c.r / 2), (byte)(c.g / 2), (byte)(c.b / 2), 255);
            }
            stars.SetPixels32(px);
            stars.Apply();
            spaceMaterial = new Material(DefaultSpriteMaterial());
            spaceMaterial.mainTexture = stars;
            GameObject q = new GameObject("Space");
            q.transform.SetParent(transform, false);
            Mesh m2 = new Mesh();
            m2.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
            m2.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            m2.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            q.AddComponent<MeshFilter>().sharedMesh = m2;
            MeshRenderer mr = q.AddComponent<MeshRenderer>();
            mr.sharedMaterial = spaceMaterial;
            mr.sortingOrder = OrderSpace;
            spaceQuad = q.transform;
        }

        // ------------------------------------------------------------ lighting

        void BuildLighting()
        {
            int w = map.Width, h = map.Height, n = w * h;
            lr = new float[n]; lg = new float[n]; lb = new float[n];
            stamp = new int[n];
            queue = new int[n];
            opaque = new bool[n];
            HashSet<int> windows = new HashSet<int>();
            foreach (StationObject o in map.File.objects) if (o.kind == "window" || o.kind == "grille") windows.Add(o.x + o.y * w);
            for (int i = 0; i < n; i++) opaque[i] = map.File.turfKind[i] == StationFile.TurfWall && !windows.Contains(i);

            lightTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            lightTex.filterMode = FilterMode.Bilinear;
            lightTex.wrapMode = TextureWrapMode.Clamp;
            lightPx = new Color32[n];
            if (lightMaterial != null)
            {
                lightMaterial.mainTexture = lightTex;
                SpriteRenderer lsr = NewSprite(root, "LightMap", Vector3.zero, OrderLight);
                lsr.sprite = Sprite.Create(lightTex, new Rect(0, 0, w, h), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
                lsr.sharedMaterial = lightMaterial;
            }
            gasTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            gasTex.filterMode = FilterMode.Bilinear;
            gasTex.wrapMode = TextureWrapMode.Clamp;
            gasPx = new Color32[n];
            SpriteRenderer gsr = NewSprite(root, "GasMap", Vector3.zero, OrderGas);
            gsr.sprite = Sprite.Create(gasTex, new Rect(0, 0, w, h), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);

            Transform gl = new GameObject("Glows").transform;
            gl.SetParent(root, false);
            Sprite glow = SpriteLibrary.Get("glow");
            foreach (LightSource l in sim.Lights)
            {
                SpriteRenderer g = NewSprite(gl, "Glow", new Vector3(l.Info.x + 0.5f, l.Info.y + 0.5f, 0f), OrderGlow);
                g.sprite = glow;
                g.sharedMaterial = additive;
                float s = l.Info.fixture ? 1.2f + l.Info.range * 0.12f : 0.7f;
                g.transform.localScale = new Vector3(s, s, 1f);
                Color c = ParseColor(l.Info.color);
                c.a = l.Info.fixture ? 0.28f : 0.18f;
                g.color = c;
                glows.Add(g);
            }
            RecomputeLights();
        }

        static Color ParseColor(string hex)
        {
            Color c;
            if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c)) return c;
            return Color.white;
        }

        void RecomputeLights()
        {
            int w = map.Width, h = map.Height, n = w * h;
            StationFile f = map.File;
            for (int i = 0; i < n; i++)
            {
                bool spaceTile = f.turfKind[i] == StationFile.TurfSpace && !sim.Atmos.IsBlocked(i);
                float amb = spaceTile ? 1f : 0.24f;   // unlit rooms stay readable, lamps still make the mood
                lr[i] = lg[i] = lb[i] = amb;
            }
            for (int k = 0; k < sim.Lights.Count; k++)
            {
                LightSource l = sim.Lights[k];
                bool powered = sim.AreaPowered(l.Area);
                bool on = !l.Broken && powered;
                if (k < glows.Count) glows[k].enabled = on;
                if (on) Spread(l.Info.x, l.Info.y, l.Info.fixture ? l.Info.range * 0.85f : Mathf.Max(1.5f, l.Info.range), ParseColor(l.Info.color), l.Info.fixture ? 1.05f * l.Info.power : 0.55f);
                else if (!powered && l.Info.fixture && (l.Info.x + l.Info.y) % 3 == 0) Spread(l.Info.x, l.Info.y, 3f, new Color(1f, 0.15f, 0.12f), 0.45f);
            }
            for (int i = 0; i < n; i++)
            {
                if (sim.Atmos.Fire[i] > 0f) { lr[i] += 0.9f; lg[i] += 0.45f; lb[i] += 0.1f; }
            }
            for (int i = 0; i < n; i++)
            {
                float r = lr[i], g = lg[i], b = lb[i];
                if (opaque[i])
                {
                    int x = i % w, y = i / w;
                    float best = 0f; int bi = -1;
                    if (x > 0 && !opaque[i - 1] && lr[i - 1] + lg[i - 1] > best) { best = lr[i - 1] + lg[i - 1]; bi = i - 1; }
                    if (x < w - 1 && !opaque[i + 1] && lr[i + 1] + lg[i + 1] > best) { best = lr[i + 1] + lg[i + 1]; bi = i + 1; }
                    if (y > 0 && !opaque[i - w] && lr[i - w] + lg[i - w] > best) { best = lr[i - w] + lg[i - w]; bi = i - w; }
                    if (y < h - 1 && !opaque[i + w] && lr[i + w] + lg[i + w] > best) { best = lr[i + w] + lg[i + w]; bi = i + w; }
                    if (bi >= 0) { r = Mathf.Max(r, lr[bi] * 0.9f); g = Mathf.Max(g, lg[bi] * 0.9f); b = Mathf.Max(b, lb[bi] * 0.9f); }
                }
                lightPx[i] = new Color32((byte)(Mathf.Clamp(r, 0f, 1.6f) * 127f), (byte)(Mathf.Clamp(g, 0f, 1.6f) * 127f), (byte)(Mathf.Clamp(b, 0f, 1.6f) * 127f), 255);
            }
            if (!LightingEnabled) for (int i = 0; i < n; i++) lightPx[i] = new Color32(128, 128, 128, 255);
            lightTex.SetPixels32(lightPx);
            lightTex.Apply(false);
        }

        /// <summary>Flood light from a tile through non-opaque tiles with distance falloff.</summary>
        void Spread(int sx, int sy, float radius, Color color, float power)
        {
            int w = map.Width;
            stampGen++;
            int head = 0, tail = 0;
            int s = sx + sy * w;
            if (!map.InBounds(sx, sy)) return;
            queue[tail++] = s;
            stamp[s] = stampGen;
            float r2 = radius * radius;
            while (head < tail)
            {
                int i = queue[head++];
                int x = i % w, y = i / w;
                float dx = x - sx, dy = y - sy, d2 = dx * dx + dy * dy;
                float f = 1f - Mathf.Sqrt(d2) / radius;
                f = f * f * power;
                lr[i] += color.r * f; lg[i] += color.g * f; lb[i] += color.b * f;
                if (opaque[i] && i != s) continue;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= map.Height) continue;
                    int j = nx + ny * w;
                    if (stamp[j] == stampGen) continue;
                    float ex = nx - sx, ey = ny - sy;
                    if (ex * ex + ey * ey >= r2) continue;
                    stamp[j] = stampGen;
                    queue[tail++] = j;
                }
            }
        }

        void RecomputeGas()
        {
            AtmosGrid a = sim.Atmos;
            int n = map.Width * map.Height;
            for (int i = 0; i < n; i++)
            {
                Color32 c = new Color32(0, 0, 0, 0);
                if (!a.IsBlocked(i) && !a.IsSpace(i) && map.File.turfKind[i] == StationFile.TurfFloor && GasOverlay)
                {
                    float p = a.Pressure(i);
                    if (a.Fire[i] > 0f) c = new Color32(255, 120, 30, 120);
                    else if (a.Plasma[i] > 0.3f) c = new Color32(200, 60, 255, (byte)Mathf.Min(150f, a.Plasma[i] * 8f));
                    else if (p < 70f) c = new Color32(120, 170, 255, (byte)Mathf.Min(110f, (70f - p) * 1.6f));
                }
                gasPx[i] = c;
            }
            gasTex.SetPixels32(gasPx);
            gasTex.Apply(false);
        }

        // ------------------------------------------------------------ per frame

        public void Refresh(Camera cam)
        {
            if (sim == null) return;
            for (int i = 0; i < doorViews.Count; i++)
            {
                DoorState d = map.Doors[i];
                Sprite s;
                int[] anim = d.Info.anim;
                if (d.Anim <= 0.001f || anim == null || anim.Length == 0) s = atlas.Get(d.Anim >= 0.999f ? d.Info.open : d.Info.closed);
                else if (d.Anim >= 0.999f) s = atlas.Get(d.Info.open);
                else s = atlas.Get(anim[Mathf.Clamp((int)(d.Anim * anim.Length), 0, anim.Length - 1)]) ?? atlas.Get(d.Open ? d.Info.open : d.Info.closed);
                doorViews[i].sprite = s;
                doorViews[i].enabled = s != null;
            }
            RefreshContainersAndMechs();
            RefreshEffects();
            if (dirtyItemChunks.Count > 0)
            {
                foreach (int c in dirtyItemChunks) RebuildItemChunk(c);
                dirtyItemChunks.Clear();
            }
            if (messesDirty) { messesDirty = false; RebuildMesses(); }
            if (breachViews.Count != sim.Breaches.Count) RebuildBreaches();

            lightTimer -= Time.deltaTime;
            if (sim.PowerDirty || lightTimer <= 0f)
            {
                sim.PowerDirty = false;
                lightTimer = sim.Atmos.FireCount > 0 ? 0.5f : 3f;
                RecomputeLights();
            }
            gasTimer -= Time.deltaTime;
            if (gasTimer <= 0f) { gasTimer = 0.4f; RecomputeGas(); }
            UpdateMarkers();

            if (cam != null && spaceQuad != null)
            {
                float h = cam.orthographicSize * 2f, w = h * cam.aspect;
                Vector3 c = cam.transform.position;
                spaceQuad.position = new Vector3(c.x, c.y, 5f);
                spaceQuad.localScale = new Vector3(w + 2f, h + 2f, 1f);
                float tiles = 16f;
                spaceMaterial.mainTextureScale = new Vector2((w + 2f) / tiles, (h + 2f) / tiles);
                spaceMaterial.mainTextureOffset = new Vector2(c.x / tiles * 0.85f, c.y / tiles * 0.85f);
            }
        }

        void RebuildMesses()
        {
            foreach (SpriteRenderer s in messViews) if (s != null) Destroy(s.gameObject);
            messViews.Clear();
            foreach (Mess m in sim.Messes)
            {
                SpriteRenderer s = NewSprite(root, "Mess", new Vector3(m.Cell.x + 0.5f, m.Cell.y + 0.5f, 0f), OrderItems - 1);
                s.sprite = SpriteLibrary.Get(m.Sprite);
                messViews.Add(s);
            }
        }

        void RebuildBreaches()
        {
            foreach (SpriteRenderer s in breachViews) if (s != null) Destroy(s.gameObject);
            breachViews.Clear();
            foreach (int i in sim.Breaches)
            {
                SpriteRenderer s = NewSprite(root, "Breach", new Vector3(i % map.Width + 0.5f, i / map.Width + 0.5f, 0f), OrderHigh + 1);
                s.sprite = SpriteLibrary.Get("lattice");
                s.color = new Color(0.7f, 0.75f, 0.8f, 1f);
                SpriteRenderer hole = NewSprite(s.transform, "Hole", Vector3.zero, OrderHigh);
                hole.sprite = SpriteLibrary.Get("space_1");
                breachViews.Add(s);
            }
        }

        void UpdateMarkers()
        {
            int k = 0;
            float blink = Mathf.PingPong(Time.time * 2f, 1f);
            foreach (Machine m in sim.Machines)
            {
                bool broken = m.Broken && m.Cls != "camera" && m.Cls != "vent" && m.Cls != "scrubber";
                bool busy = m.Queue.Count > 0;
                if (!broken && !busy) continue;
                if (k >= markers.Count) markers.Add(NewSprite(root, "Marker", Vector3.zero, OrderMarkers));
                SpriteRenderer s = markers[k++];
                s.enabled = true;
                s.transform.localPosition = new Vector3(m.X + 0.8f, m.Y + 0.85f, 0f);
                s.sprite = SpriteLibrary.Get(broken ? "status_full" : "status_noinput");
                s.color = broken ? new Color(1f, 0.4f, 0.3f, 0.5f + blink * 0.5f) : new Color(0.4f, 1f, 1f, 0.9f);
            }
            for (; k < markers.Count; k++) markers[k].enabled = false;
        }
    }
}
