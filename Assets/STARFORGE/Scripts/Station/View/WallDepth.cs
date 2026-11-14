using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Depth for the station's walls, windows and doorways, without moving anything on the map:
    ///  • a front face — every wall, full window or door whose south side opens onto floor gets a vertical face hanging
    ///    <see cref="FaceHeight"/> of a tile down into that floor tile: steel plates with seams and rivets, a lit top edge,
    ///    a dark blue-shaded foot; glass for windows, a frame for doorways;
    ///  • relief on top — a bevel lit from the upper left (bright on the north and west edges that face open floor, a
    ///    shadow on the south and east ones) and some grime;
    ///  • a glint on window glass.
    /// The wall colour comes from the wall's own sprite, so every wall type keeps its look.
    /// </summary>
    public class WallDepth
    {
        public const float FaceHeight = 0.45f;
        readonly StationMap map;
        readonly StationAtlas atlas;
        readonly Transform root;
        GameObject faceGo, reliefGo, glintGo, spriteFaceGo;
        /// <summary>How far a wall's or a window's front reaches down into the floor below it (tiles): its own sprite's
        /// bottom rows, pixel for pixel, so walls stand taller than the people next to them without any stretching.</summary>
        public const float SpriteFace = 0.5f;
        static Material spriteFaceMat;
        readonly Dictionary<int, Material> sheetMats = new Dictionary<int, Material>();
        static Material faceMat, reliefMat, glintMat;
        static Texture2D facePattern;
        readonly Dictionary<int, Color> tint = new Dictionary<int, Color>();
        public bool Dirty;
        float rebuildIn;

        public WallDepth(StationSim sim, StationAtlas atlas, Transform root)
        {
            map = sim.Map;
            this.atlas = atlas;
            this.root = root;
            if (faceMat == null)
            {
                Shader f = Resources.Load<Shader>("Shaders/WallFace"), r = Resources.Load<Shader>("Shaders/WallRelief"), g = Resources.Load<Shader>("Shaders/WindowGlint");
                if (f == null || r == null || g == null) return;
                faceMat = new Material(f);
                reliefMat = new Material(r);
                glintMat = new Material(g);
                facePattern = MakePattern();
                faceMat.mainTexture = facePattern;
            }
            Build();
        }

        public void Dispose()
        {
            if (faceGo != null) Object.Destroy(faceGo);
            if (reliefGo != null) Object.Destroy(reliefGo);
            if (glintGo != null) Object.Destroy(glintGo);
            if (spriteFaceGo != null) Object.Destroy(spriteFaceGo);
            foreach (Material m in sheetMats.Values) if (m != null) Object.Destroy(m);
            sheetMats.Clear();
            faceGo = reliefGo = glintGo = spriteFaceGo = null;
            if (faceMat != null) Object.Destroy(faceMat);
            if (reliefMat != null) Object.Destroy(reliefMat);
            if (glintMat != null) Object.Destroy(glintMat);
            if (facePattern != null) Object.Destroy(facePattern);
            faceMat = reliefMat = glintMat = null;
            facePattern = null;
            tint.Clear();
        }

        public void Tick(float dt)
        {
            if (!Dirty) return;
            rebuildIn -= dt;
            if (rebuildIn > 0f) return;
            Dirty = false;
            rebuildIn = 1f;
            Build();
        }

        /// <summary>0 open floor, 1 wall, 2 full window, 3 door (airlock, shutter, firelock frame).</summary>
        int Kind(int x, int y)
        {
            if (!map.InBounds(x, y)) return 0;
            int i = map.Index(x, y);
            if (map.File.turfKind[i] == StationFile.TurfWall) return 1;
            if (map.File.turfKind[i] == StationFile.TurfSpace) return 0;
            foreach (int k in map.ObjectsAt(x, y))
            {
                if (map.Removed[k]) continue;
                StationObject o = map.File.objects[k];
                if (o.kind == "window" && o.dense) return 2;
            }
            DoorState d = map.DoorAt(x, y);
            if (d != null && !d.Info.windoor && d.Info.kind != "firelock") return 3;
            return 0;
        }

        bool OpenFloor(int x, int y)
        {
            if (!map.InBounds(x, y)) return false;
            int i = map.Index(x, y);
            return map.File.turfKind[i] == StationFile.TurfFloor && Kind(x, y) == 0;
        }

        Color WallTint(int i)
        {
            Color c;
            if (tint.TryGetValue(i, out c)) return c;
            c = new Color(0.42f, 0.45f, 0.5f);
            int s = map.File.turfSprite[i];
            if (atlas.Valid(s))
            {
                StationSprite r = atlas.Rect(s);
                Texture2D tex = atlas.Sheet(r.sheet);
                try
                {
                    // the lower rows of the wall sprite: the colour of its face
                    Color[] px = tex.GetPixels(r.x, r.y, r.w, Mathf.Min(8, r.h));
                    Color sum = Color.clear; int n = 0;
                    foreach (Color p in px) if (p.a > 0.5f) { sum += p; n++; }
                    if (n > 0) { c = sum / n; c.a = 1f; }
                }
                catch { }
            }
            tint[i] = c;
            return c;
        }

        void Build()
        {
            if (faceMat == null) return;
            if (faceGo != null) Object.Destroy(faceGo);
            if (reliefGo != null) Object.Destroy(reliefGo);
            if (glintGo != null) Object.Destroy(glintGo);
            if (spriteFaceGo != null) Object.Destroy(spriteFaceGo);
            spriteFaceGo = new GameObject("WallSpriteFaces");
            spriteFaceGo.transform.SetParent(root, false);
            // per atlas sheet: the fronts cut from the walls' and windows' own sprites
            Dictionary<int, List<Vector3>> sv = new Dictionary<int, List<Vector3>>();
            Dictionary<int, List<Vector2>> suv = new Dictionary<int, List<Vector2>>();
            Dictionary<int, List<Color>> scol = new Dictionary<int, List<Color>>();
            List<Vector3> fv = new List<Vector3>(), rv = new List<Vector3>(), gv = new List<Vector3>();
            List<Vector2> fuv = new List<Vector2>(), fuv2 = new List<Vector2>(), ruv = new List<Vector2>(), ruv2 = new List<Vector2>(), guv = new List<Vector2>();
            List<Color> fcol = new List<Color>();
            int w = map.Width, h = map.Height;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = Kind(x, y);
                    if (k == 0) continue;
                    int i = map.Index(x, y);
                    bool openS = OpenFloor(x, y - 1), openN = OpenFloor(x, y + 1), openE = OpenFloor(x + 1, y), openW = OpenFloor(x - 1, y);
                    // the front of a wall or a full window, from its own sprite, hanging into the floor tile south of it
                    bool spriteFace = false;
                    if (openS && (k == 1 || k == 2))
                    {
                        int sid = k == 1 ? map.File.turfSprite[i] : WindowSprite(x, y);
                        if (atlas.Valid(sid))
                        {
                            StationSprite r = atlas.Rect(sid);
                            Texture2D tex = atlas.Sheet(r.sheet);
                            if (tex != null)
                            {
                                int rows = Mathf.Min(r.h, Mathf.RoundToInt(SpriteFace * 32f));
                                List<Vector3> v; List<Vector2> uvs; List<Color> cs;
                                if (!sv.TryGetValue(r.sheet, out v)) { v = new List<Vector3>(); sv[r.sheet] = v; uvs = new List<Vector2>(); suv[r.sheet] = uvs; cs = new List<Color>(); scol[r.sheet] = cs; }
                                uvs = suv[r.sheet]; cs = scol[r.sheet];
                                float fh = rows / 32f, w0 = r.w / 32f;
                                v.Add(new Vector3(x, y - fh, 0.01f)); v.Add(new Vector3(x, y, 0.01f)); v.Add(new Vector3(x + w0, y, 0.01f)); v.Add(new Vector3(x + w0, y - fh, 0.01f));
                                float u0 = r.x / (float)tex.width, u1 = (r.x + r.w) / (float)tex.width, v0 = r.y / (float)tex.height, v1 = (r.y + rows) / (float)tex.height;
                                uvs.Add(new Vector2(u0, v0)); uvs.Add(new Vector2(u0, v1)); uvs.Add(new Vector2(u1, v1)); uvs.Add(new Vector2(u1, v0));
                                // a vertical face is lit less than the top: darker at its foot, a lit edge where it meets the top
                                Color top = new Color(0.86f, 0.88f, 0.92f, 1f), foot = new Color(0.52f, 0.55f, 0.64f, 1f);
                                cs.Add(foot); cs.Add(top); cs.Add(top); cs.Add(foot);
                                spriteFace = true;
                            }
                        }
                    }
                    // the face hanging down into the floor tile south of it
                    if (openS && k == 1 && !spriteFace)   // a soft shade under walls only (windows and doors draw none)
                    {
                        Color c = k == 2 ? new Color(0.55f, 0.75f, 0.85f) : WallTint(i);
                        if (k == 3) c = Color.Lerp(WallTint(i), new Color(0.3f, 0.32f, 0.36f), 0.5f);
                        Quad(fv, fuv, x, y - FaceHeight, 1f, FaceHeight, 0.02f);
                        for (int q = 0; q < 4; q++) { fcol.Add(c); fuv2.Add(new Vector2(k, 0f)); }
                    }
                    // relief on the top, only along edges that face open floor (wall runs stay seamless)
                    if (k == 1 && (openS || openN || openE || openW))
                    {
                        int mask = (openN ? 1 : 0) | (openS ? 2 : 0) | (openE ? 4 : 0) | (openW ? 8 : 0);
                        Quad(rv, ruv, x, y, 1f, 1f, 0f);
                        for (int q = 0; q < 4; q++) ruv2.Add(new Vector2(mask, (x * 7 + y * 13) % 17));
                    }
                    if (k == 2) { Quad(gv, guv, x, y, 1f, 1f, 0f); }
                }
            Debug.Log("STARFORGE wall depth: " + fv.Count / 4 + " faces, " + rv.Count / 4 + " relief, " + gv.Count / 4 + " glass");
            faceGo = MakeMesh("WallFaces", fv, fuv, fuv2, fcol, faceMat, StationRenderer.OrderObjects - 1);
            reliefGo = MakeMesh("WallRelief", rv, ruv, ruv2, null, reliefMat, StationRenderer.OrderDecals + 1);
            glintGo = MakeMesh("WindowGlint", gv, guv, null, null, glintMat, StationRenderer.OrderObjects + 2);
            foreach (KeyValuePair<int, List<Vector3>> kv in sv)
            {
                GameObject part = MakeMesh("Sheet" + kv.Key, kv.Value, suv[kv.Key], null, scol[kv.Key], SheetMaterial(kv.Key), StationRenderer.OrderObjects - 1);
                if (part != null) part.transform.SetParent(spriteFaceGo.transform, false);
            }
        }

        /// <summary>The sprite of the full window standing on a tile (-1: none).</summary>
        int WindowSprite(int x, int y)
        {
            foreach (int k in map.ObjectsAt(x, y))
            {
                if (map.Removed[k]) continue;
                StationObject o = map.File.objects[k];
                if (o.kind == "window" && o.dense && o.s >= 0) return o.s;
            }
            return -1;
        }

        Material SheetMaterial(int sheet)
        {
            Material m;
            if (sheetMats.TryGetValue(sheet, out m) && m != null) return m;
            if (spriteFaceMat == null) spriteFaceMat = new Material(Shader.Find("Sprites/Default"));
            m = new Material(spriteFaceMat);
            Texture2D tex = atlas.Sheet(sheet);
            if (tex != null) { tex.filterMode = FilterMode.Point; m.mainTexture = tex; }
            sheetMats[sheet] = m;
            return m;
        }

        static void Quad(List<Vector3> v, List<Vector2> uv, float x, float y, float w, float h, float z)
        {
            v.Add(new Vector3(x, y, z)); v.Add(new Vector3(x, y + h, z)); v.Add(new Vector3(x + w, y + h, z)); v.Add(new Vector3(x + w, y, z));
            uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1));   // v: 0 at the top edge
        }

        GameObject MakeMesh(string name, List<Vector3> v, List<Vector2> uv, List<Vector2> uv2, List<Color> col, Material mat, int order)
        {
            if (v.Count == 0) return null;
            GameObject go = new GameObject(name);
            go.transform.SetParent(root, false);
            int quads = v.Count / 4;
            // one mesh holds at most 65k vertices: split
            for (int start = 0; start < quads; start += 16000)
            {
                int n = Mathf.Min(16000, quads - start);
                Mesh m = new Mesh();
                m.SetVertices(v.GetRange(start * 4, n * 4));
                m.SetUVs(0, uv.GetRange(start * 4, n * 4));
                if (uv2 != null) m.SetUVs(1, uv2.GetRange(start * 4, n * 4));
                if (col != null) m.SetColors(col.GetRange(start * 4, n * 4));
                int[] tri = new int[n * 6];
                for (int q = 0; q < n; q++) { int b = q * 4; tri[q * 6] = b; tri[q * 6 + 1] = b + 1; tri[q * 6 + 2] = b + 2; tri[q * 6 + 3] = b; tri[q * 6 + 4] = b + 2; tri[q * 6 + 5] = b + 3; }
                m.triangles = tri;
                m.RecalculateBounds();
                GameObject part = new GameObject(name + start);
                part.transform.SetParent(go.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = part.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = order;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return go;
        }

        /// <summary>A 32 × 16 grey pattern for faces: plate seams, a rib, rivets, worn streaks.</summary>
        static Texture2D MakePattern()
        {
            const int W = 32, H = 16;
            Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Repeat;
            Color[] px = new Color[W * H];
            System.Random r = new System.Random(7);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = 0.78f + (float)r.NextDouble() * 0.06f;
                    if (x == 0 || x == 16) v = 0.35f;                 // plate seams
                    if (x == 1 || x == 17) v = 0.95f;                 // their lit edge
                    if (y == 9) v *= 0.55f;                           // a horizontal rib
                    if (y == 10) v = Mathf.Min(1f, v * 1.15f);
                    if ((x == 4 || x == 12 || x == 20 || x == 28) && (y == 3 || y == 13)) v = 1f;    // rivets
                    if ((x == 4 || x == 12 || x == 20 || x == 28) && (y == 2 || y == 12)) v = 0.45f;
                    if ((x * 7 + y * 3) % 23 == 0) v *= 0.9f;         // grime
                    px[y * W + x] = new Color(v, v, v, 1f);
                }
            t.SetPixels(px);
            t.Apply(false);
            return t;
        }
    }
}
