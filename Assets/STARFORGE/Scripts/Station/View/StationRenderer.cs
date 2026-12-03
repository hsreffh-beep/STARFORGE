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
        /// <summary>Layers, bottom to top, as BM orders them: turf, decals (never over anything), wall relief, shadows,
        /// wall faces, objects by their BM layer, 3D machines, items, doors, mobs, what is drawn over a sitting mob
        /// (ABOVE_MOB_LAYER: armrests, a chair back), then the high layer, gas, light and glow.</summary>
        public const int OrderDecals = 1, OrderAboveMob = 21;
        public const int OrderSpace = -100, OrderTurf = 0, OrderObjects = 5, OrderItems = 7, OrderDoors = 8, OrderPawns = 20, OrderHigh = 30,
                         OrderGas = 34, OrderLight = 40, OrderGlow = 41, OrderMarkers = 45;

        StationSim sim;
        StationMap map;
        StationAtlas atlas;
        Material[] materials;
        Material[] itemMaterials;
        Material lightMaterial, additive, gasMaterial;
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
        ParallaxView parallax;
        Transform spaceQuad;
        Texture2D lightTex, gasTex;
        Sprite lightSprite, gasSprite;
        Color32[] lightPx, gasPx;
        float[] lr, lg, lb;
        int[] stamp, queue;
        int stampGen;
        bool[] opaque;
        float lightTimer, gasTimer;
        public bool LightingEnabled = true;
        /// <summary>0 off, 1 flat (no shading), 2 soft shadows and AO, 3 bounce light (an extra blur pass that spills colour around corners).</summary>
        public int LightQuality = 2;
        public bool Bloom = true;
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
#if UNITY_2019_1_OR_NEWER
            // a scriptable pipeline: Sprites/Default draws nothing from a MeshRenderer (it reads the sprite renderer's colour)
            Shader sm = Resources.Load<Shader>("Shaders/SpriteMesh");
            if (sm != null && UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline != null) { defaultSprite = new Material(sm) { name = "SpriteMesh" }; return defaultSprite; }
#endif
            GameObject tmp = new GameObject("tmp");
            defaultSprite = tmp.AddComponent<SpriteRenderer>().sharedMaterial;
            Destroy(tmp);
            return defaultSprite;
        }

        public const int HdKey = 1000;   // batches of HD sheets: HdKey + sheet
        public static bool SurfaceDetailOn = PlayerPrefs.GetInt("sf.surface", 1) == 1;
        Material[] floorMaterials, structMaterials, groundMaterials;
        TileArt art;
        /// <summary>Sprites of natural ground (the planetoid's biomes, the asteroid, Lavaland's surface): drawn as one
        /// continuous ground (TileArt blends, details, no tile seams), not as station tiles.</summary>
        readonly HashSet<int> naturalSprites = new HashSet<int>();
        readonly HashSet<int> edgeDecalCells = new HashSet<int>();

        readonly HashSet<int> areaGroundSprites = new HashSet<int>();
        const string SurfaceArea = "/area/lavaland/surface";
        const string CaveArea = "/area/mine/xenoarch_area";
        const string RuinArea = "/area/ruin/lavaland/unpowered";

        bool IsNaturalGroundArea(int tile)
        {
            StationFile f = map.File;
            int area = f.area[tile];
            if (area < 0 || area >= f.areas.Length) return false;
            string path = f.areas[area].path ?? "";
            return path.StartsWith(SurfaceArea) || path.StartsWith(CaveArea) || path.StartsWith(RuinArea);
        }

        void FindNaturalGround()
        {
            naturalSprites.Clear();
            areaGroundSprites.Clear();
            edgeDecalCells.Clear();
            StationFile f = map.File;
            if (f.planets != null && f.planets.biomes != null)
                foreach (StationBiome b in f.planets.biomes) foreach (int t in b.turfs) naturalSprites.Add(t);
            if (f.asteroid != null && f.asteroid.floorSprites != null) foreach (int t in f.asteroid.floorSprites) naturalSprites.Add(t);
            // Lavaland's and the caves' bare ground: the grounds most common out of doors there
            Dictionary<int, int> count = new Dictionary<int, int>();
            for (int i = 0; i < f.turfKind.Length; i++)
            {
                if (f.turfKind[i] != StationFile.TurfFloor || !IsNaturalGroundArea(i)) continue;
                int n; count.TryGetValue(f.turfSprite[i], out n); count[f.turfSprite[i]] = n + 1;
            }
            foreach (KeyValuePair<int, int> kv in count) if (kv.Value >= 40 && atlas.Valid(kv.Key) && art.Category(kv.Key) != TileArt.Rock) areaGroundSprites.Add(kv.Key);
            foreach (StationObject o in f.objects) if (o.kind == "decal" && o.type == "/turf/edge") edgeDecalCells.Add(o.x + o.y * f.width);
        }

        bool NaturalAt(int x, int y)
        {
            if (!map.InBounds(x, y)) return false;
            int i = x + y * map.Width;
            if (map.File.turfKind[i] != StationFile.TurfFloor) return false;
            int sprite = map.File.turfSprite[i];
            return naturalSprites.Contains(sprite) || (areaGroundSprites.Contains(sprite) && IsNaturalGroundArea(i));
        }

        bool LiquidAt(int x, int y) { Int2 c = new Int2(x, y); return sim.IsLava(c) || sim.IsPlanetWater(c); }

        /// <summary>Which ground runs over which at an edge: water and lava lowest, then by kind (TileArt.Category).</summary>
        int GroundRank(int x, int y, int sprite) { return LiquidAt(x, y) ? -1 : art.Category(sprite); }

        // ------------------------------------------------------------ shuttle hulls (TileArt.Hull)

        /// <summary>The hull family of a wall from its smoothing icon (titanium, plastitanium, survival pod), or null.</summary>
        string HullWallFamily(int i)
        {
            StationFile f = map.File;
            if (f.turfKind[i] != StationFile.TurfWall || f.turfSmooth.Length != f.turfKind.Length) return null;
            int set = f.turfSmooth[i];
            if (set < 0 || set >= f.smoothSets.Length) return null;
            string icon = f.smoothSets[set].icon ?? "";
            if (icon.Contains("/shuttle_wall")) return "shuttle";
            if (icon.Contains("/plastitanium_wall")) return "plastitanium";
            if (icon.Contains("/survival_pod_walls")) return "survival";
            return null;
        }

        static string HullWindowFamily(string type)
        {
            if (type == null || !type.StartsWith("/obj/structure/window/")) return null;
            if (type.StartsWith("/obj/structure/window/shuttle/survival_pod")) return "survival";
            if (type.StartsWith("/obj/structure/window/shuttle")) return "shuttle";
            if (type == "/obj/structure/window/plastitanium" || type.StartsWith("/obj/structure/window/plasma/reinforced/plastitanium")) return "plastitanium";
            return null;
        }

        /// <summary>BM canSmoothWith of the hull: its own walls and windows, airlocks and engine heaters.</summary>
        bool HullJoins(int x, int y, string family)
        {
            if (!map.InBounds(x, y)) return false;
            int i = x + y * map.Width;
            if (HullWallFamily(i) == family) return true;
            if (map.DoorAt(x, y) != null) return true;
            List<int> objs = map.ObjectsAt(x, y);
            if (objs != null)
                foreach (int k in objs)
                {
                    if (map.Removed[k]) continue;
                    string t = map.File.objects[k].type;
                    if (HullWindowFamily(t) == family || (t != null && t.StartsWith("/obj/structure/shuttle/engine/heater"))) return true;
                }
            return false;
        }

        int HullPiece(int x, int y, string piece, string family, bool diagonal)
        {
            if (!art.HasHull(piece)) return -1;
            bool n = HullJoins(x, y + 1, family), s = HullJoins(x, y - 1, family), e = HullJoins(x + 1, y, family), w = HullJoins(x - 1, y, family);
            bool ne = HullJoins(x + 1, y + 1, family), se = HullJoins(x + 1, y - 1, family), sw = HullJoins(x - 1, y - 1, family), nw = HullJoins(x - 1, y + 1, family);
            int under = -1;
            if (diagonal && n != s && e != w)
            {
                // the floor on the open side shows under the slant (BM get_smooth_underlay_icon): the far corner, then its sides
                int fx = w ? 1 : -1, fy = n ? -1 : 1;
                int[] tx = { x + fx, x + fx, x }, ty = { y + fy, y, y + fy };
                for (int t = 0; t < 3 && under < 0; t++)
                {
                    if (!map.InBounds(tx[t], ty[t])) continue;
                    int j = tx[t] + ty[t] * map.Width;
                    if (map.File.turfKind[j] == StationFile.TurfFloor && atlas.Valid(map.File.turfSprite[j])) under = map.File.turfSprite[j];
                    else if (map.File.turfKind[j] == StationFile.TurfSpace) break;
                }
            }
            return art.Hull(piece, n, s, e, w, ne, se, sw, nw, diagonal, under);
        }

        int HullWall(int x, int y, int s)
        {
            string fam = HullWallFamily(x + y * map.Width);
            if (fam == null) return s;
            int h = HullPiece(x, y, fam + "_wall", fam, true);
            return h >= 0 ? h : s;
        }

        /// <summary>Wear on station floors, by department: the maintenance tunnels grimy, engineering and cargo worn,
        /// medbay and the bridge kept clean (TileArt.Grime). Deterministic: a hash of the tile.</summary>
        void StationGrime(Dictionary<int, Batch> batches, int x, int y)
        {
            StationFile f = map.File;
            int i = x + y * f.width;
            if (f.area[i] < 0 || f.area[i] >= f.areas.Length) return;
            string dept = f.areas[f.area[i]].department ?? "";
            float chance = dept == "maintenance" ? 0.32f : dept == "engineering" || dept == "supply" ? 0.12f : dept == "medical" || dept == "command" ? 0.025f
                         : dept == "space" || dept == "shuttle" ? 0f : 0.06f;
            if (TileArt.Hash01(x, y, 61) >= chance) return;
            uint h = TileArt.Hash(x, y, 62);
            int kind = (int)(h % TileArt.GrimeKinds);
            if (dept != "maintenance" && dept != "engineering" && kind == TileArt.GrimeRust) kind = TileArt.GrimeScuff;
            int g = art.Grime(kind, (int)((h >> 8) % 6));
            if (g >= 0) Quad(batches, atlas.Rect(g), atlas.Sheet(atlas.Rect(g).sheet), x, y, 0f, 0f);
        }

        static readonly int[] BlendDx = { 0, 0, 1, -1, 1, 1, -1, -1 }, BlendDy = { 1, -1, 0, 0, 1, -1, -1, 1 };

        /// <summary>A natural ground tile: its sprite mirrored by a hash of the tile (mirrored tiles still meet
        /// seamlessly) and shaded by a slow noise at its corners, so a field of one ground has no repeating grid.</summary>
        void GroundQuad(Dictionary<int, Batch> batches, StationSprite r, Texture2D sheet, int x, int y, bool mirror)
        {
            Batch b;
            if (!batches.TryGetValue(r.sheet, out b)) { b = new Batch(); batches.Add(r.sheet, b); }
            uint h = mirror ? TileArt.Hash(x, y, 5) : 0u;
            float u0 = r.x / (float)sheet.width, v0 = r.y / (float)sheet.height;
            float u1 = (r.x + r.w) / (float)sheet.width, v1 = (r.y + r.h) / (float)sheet.height;
            if ((h & 1) != 0) { float t = u0; u0 = u1; u1 = t; }
            if ((h & 2) != 0) { float t = v0; v0 = v1; v1 = t; }
            int i = b.v.Count;
            b.v.Add(new Vector3(x, y)); b.v.Add(new Vector3(x, y + 1)); b.v.Add(new Vector3(x + 1, y + 1)); b.v.Add(new Vector3(x + 1, y));
            b.uv.Add(new Vector2(u0, v0)); b.uv.Add(new Vector2(u0, v1)); b.uv.Add(new Vector2(u1, v1)); b.uv.Add(new Vector2(u1, v0));
            b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2);
            b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
            b.col.Add(GroundTint(x, y)); b.col.Add(GroundTint(x, y + 1)); b.col.Add(GroundTint(x + 1, y + 1)); b.col.Add(GroundTint(x + 1, y));
        }

        static Color GroundTint(int x, int y)
        {
            float n = Mathf.PerlinNoise(x * 0.11f + 31.7f, y * 0.11f + 7.3f) - 0.5f;
            float m = Mathf.PerlinNoise(x * 0.37f + 3.1f, y * 0.37f + 91.4f) - 0.5f;
            float k = 1f + n * 0.16f + m * 0.05f;
            return new Color(k, k * (1f + n * 0.02f), k * (1f - n * 0.03f), 1f);
        }

        /// <summary>The edges of higher grounds running onto this tile, and the small things lying on it.</summary>
        void GroundDressing(Dictionary<int, Batch> batches, int x, int y, int me)
        {
            int i = x + y * map.Width;
            bool liquid = LiquidAt(x, y);
            int myRank = GroundRank(x, y, me);
            if (!liquid && myRank != TileArt.Rock)
            {
                float density = myRank == TileArt.Grass ? 0.22f : myRank == TileArt.Snow ? 0.12f : 0.14f;
                if (TileArt.Hash01(x, y, 7) < density)
                {
                    int d = art.Detail(me, (int)(TileArt.Hash(x, y, 8) % 9));
                    if (d >= 0) Quad(batches, atlas.Rect(d), atlas.Sheet(atlas.Rect(d).sheet), x, y, 0f, 0f, GroundTint(x, y));
                }
            }
            if (edgeDecalCells.Contains(i)) return;   // a BM edge already drawn here (grass over sand...)
            List<int> grounds = null;
            int[] masks = null;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + BlendDx[k], ny = y + BlendDy[k];
                if (!NaturalAt(nx, ny)) continue;
                int s = map.File.turfSprite[nx + ny * map.Width];
                bool nLiquid = LiquidAt(nx, ny);
                if (liquid && nLiquid) continue;   // water beside water, lava beside lava
                if (!nLiquid && !liquid && !art.Differ(me, s)) continue;
                int r = GroundRank(nx, ny, s);
                if (r < myRank || (r == myRank && s < me)) continue;
                if (grounds == null) { grounds = new List<int>(4); masks = new int[8]; }
                int g = grounds.IndexOf(s);
                if (g < 0) { if (grounds.Count >= 8) continue; grounds.Add(s); g = grounds.Count - 1; }
                masks[g] |= 1 << k;
            }
            if (grounds == null) return;
            // the lower ones first, so the highest ground lies on top
            int[] order = new int[grounds.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            System.Array.Sort(order, (a, b) => art.Category(grounds[a]).CompareTo(art.Category(grounds[b])));
            int variant = (int)(TileArt.Hash(x, y, 3) % 4);
            bool water = liquid && !sim.IsLava(new Int2(x, y));
            foreach (int k in order)
            {
                int bl = art.Blend(grounds[k], masks[k], variant, water);
                if (bl < 0) continue;
                Quad(batches, atlas.Rect(bl), atlas.Sheet(atlas.Rect(bl).sheet), x, y, 0f, 0f, GroundTint(x, y));
            }
        }
        static Material[] structHdMaterials = new Material[0];

        static Material[] Variant(Material[] src, Shader sh, float mode)
        {
            if (sh == null || src == null) return src;
            Material[] m = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                m[i] = new Material(sh);
                m[i].mainTexture = src[i].mainTexture;
                m[i].SetFloat("_Mode", mode);
            }
            return m;
        }
        static Material[] hdMaterials = new Material[0];

        /// <summary>An object's quad: its HD render when there is one, else its sprite.</summary>
        void ObjQuad(Dictionary<int, Batch> batches, int s, float x, float y, float px, float py, Color color)
        {
            StationSprite hr;
            if (atlas.TryHd(s, out hr) && hr.sheet < hdMaterials.Length)
            {
                QuadPpu(batches, HdKey + hr.sheet, hr, atlas.HdSheet(hr.sheet), x, y, px, py, color, 32f * atlas.HdScale);
                return;
            }
            StationSprite r = atlas.Rect(s);
            Quad(batches, r, atlas.Sheet(r.sheet), x, y, px, py, color);
        }

        static void QuadPpu(Dictionary<int, Batch> batches, int key, StationSprite r, Texture2D sheet, float x, float y, float px, float py, Color color, float ppu)
        {
            Batch b;
            if (!batches.TryGetValue(key, out b)) { b = new Batch(); batches.Add(key, b); }
            float x0 = x + px / 32f, y0 = y + py / 32f, x1 = x0 + r.w / ppu, y1 = y0 + r.h / ppu;
            float u0 = r.x / (float)sheet.width, v0 = r.y / (float)sheet.height;
            float u1 = (r.x + r.w) / (float)sheet.width, v1 = (r.y + r.h) / (float)sheet.height;
            int i = b.v.Count;
            b.v.Add(new Vector3(x0, y0)); b.v.Add(new Vector3(x0, y1)); b.v.Add(new Vector3(x1, y1)); b.v.Add(new Vector3(x1, y0));
            b.uv.Add(new Vector2(u0, v0)); b.uv.Add(new Vector2(u0, v1)); b.uv.Add(new Vector2(u1, v1)); b.uv.Add(new Vector2(u1, v0));
            b.tri.Add(i); b.tri.Add(i + 1); b.tri.Add(i + 2);
            b.tri.Add(i); b.tri.Add(i + 2); b.tri.Add(i + 3);
            b.col.Add(color); b.col.Add(color); b.col.Add(color); b.col.Add(color);
        }

        class Batch
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> tri = new List<int>();
            public readonly List<Color> col = new List<Color>();
        }

        public void Build(StationSim s, StationAtlas stationAtlas)
        {
            foreach (var step in BuildSteps(s, stationAtlas)) { }
        }

        internal System.Collections.IEnumerable BuildSteps(StationSim s, StationAtlas stationAtlas)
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
            // one material per item atlas sheet: items live on several sheets once the atlas outgrows one
            itemMaterials = new Material[Mathf.Max(1, ContentDB.Instance.ItemSheetCount)];
            for (int i = 0; i < itemMaterials.Length; i++)
            {
                itemMaterials[i] = new Material(template);
                itemMaterials[i].mainTexture = ContentDB.Instance.ItemSheet(i);
            }
            hdMaterials = new Material[atlas.HdSheetCount];
            for (int i = 0; i < hdMaterials.Length; i++)
            {
                hdMaterials[i] = new Material(template);
                hdMaterials[i].mainTexture = atlas.HdSheet(i);
            }
            // surface detail: floors get wear, seams and lamp reflections, structures a metal glint (SurfaceDetail.shader)
            Shader surf = SurfaceDetailOn ? Resources.Load<Shader>("Shaders/SurfaceDetail") : null;
            floorMaterials = Variant(materials, surf, 0f);
            groundMaterials = Variant(materials, surf, 2f);   // natural ground: no tile seams, broad patches, snow and ice glitter
            art = TileArt.For(atlas);
            FindNaturalGround();
            structMaterials = Variant(materials, surf, 1f);
            structHdMaterials = Variant(hdMaterials, surf, 1f);
            Shader lightShader = Resources.Load<Shader>("Shaders/LightOverlay");
            Shader addShader = Resources.Load<Shader>("Shaders/Additive");
            lightMaterial = lightShader != null ? new Material(lightShader) : null;
            additive = addShader != null ? new Material(addShader) : new Material(template);
            // particles of explosions, fire and shots (VfxView)
            if (vfx == null) vfx = new GameObject("Vfx").AddComponent<VfxView>();
            vfx.transform.SetParent(transform, false);
            vfx.Bind(s, this, additive, template);

            med = new MedView(sim, root);   // sleepers and cryo cells: the base pass leaves them to this view
            seatOver.Clear();
            foreach (var step in BuildStatic()) yield return null;
            BuildDoors();
            yield return null;
            BuildClosets();
            yield return null;
            walls = PostFX.Mood ? new WallDepth(sim, atlas, root) : null;
            yield return null;
            fog = new FogOfWar(sim, root, OrderMarkers - 1);
            objectAnims = new ObjectAnimView(sim, root);
            suitStorage = new SuitStorageView(sim, root);
            canisters = new CanisterView(sim, root);
            chargers = new ChargerView(sim, root);
            engineBeams = new EngineBeamView(sim, root);
            deviceNodes = new DeviceNodeView(sim, root);
            construction = new ConstructionView(sim, root);
            creatures = new CreatureView(sim, root);
            plants = new PlantView(sim, root);
            minerals = new MineralView(sim, root);
            vehicles = new VehicleView(sim, root);
            itemMotion = new ItemMotionView(sim, root, itemMaterials, OnItemsChanged);
            ambient = new AmbientFxView(sim, root);
            wildlife = new WildlifeView(sim, root);
            bsMinerView = new BsMinerView(sim, root);
            floorLiquids = new FloorLiquidView(sim, root, OrderDecals + 2);
            moldView = new MoldView(sim, root);
            shieldView = new ShieldView(sim, root);
            jukeboxView = new JukeboxView(sim, root);
            footprints = new FootprintView(sim, root, (x, y) => { if (!NaturalAt(x, y)) return -1; return LiquidAt(x, y) ? TileArt.Liquid : art.Category(map.File.turfSprite[x + y * map.Width]); });   // butterflies, fireflies, fish, birds' shadows, embers on the planets
            meteors = new MeteorView(sim, root);
            containers = new ContainerView(sim, root);
            power = new PowerView(sim, root);
            shuttleView = new ShuttleView(sim, root, atlas, additive);   // shuttles flying in and out
            areaOverlay = new AreaOverlay(sim, root);   // StrongDMM Show Area / Area Borders
            liquids = new LiquidView(sim, root, OrderGlow, OrderDecals + 1);
            pipeGas = new PipeGasView(root, OrderTurf + 2);
            levelMask = new LevelMaskView(sim, root, OrderMarkers + 4);   // z-levels: only the level the camera is on shows   // the gas inside visible pipes, coloured and moving by its net's mixture   // flowing lava (glows, above the light map), pool water (lit)
            parallax = new ParallaxView(sim, root);   // BM parallax layers (rebuilt with the station)
            if (parallax == null) BuildSpace();
            BuildLighting();
            sim.ItemsChanged += OnItemsChanged;
            sim.MessesChanged += OnMessesChanged;
            sim.ObjectsChanged += OnObjectsChanged;
            sim.ShuttleChanged += OnShuttleChanged;
            sim.ObjectMoved += OnObjectMoved;
            sim.GraffitiChanged += OnGraffitiChanged;
            sim.LightsRepainted += OnLightsRepainted;
            knownObjects = map.File.objects.Length;
            wallDamage = new WallDamageView(sim, root);
            for (int c = 0; c < ChunksX * ChunksY; c++) dirtyItemChunks.Add(c);
        }

        static void DestroyMaterials(Material[] list)
        {
            if (list == null) return;
            for (int i = 0; i < list.Length; i++) if (list[i] != null) Destroy(list[i]);
        }

        void Clear()
        {
            if (sim != null) { sim.ItemsChanged -= OnItemsChanged; sim.MessesChanged -= OnMessesChanged; sim.ObjectsChanged -= OnObjectsChanged; sim.ObjectMoved -= OnObjectMoved; sim.ShuttleChanged -= OnShuttleChanged; sim.GraffitiChanged -= OnGraffitiChanged; sim.LightsRepainted -= OnLightsRepainted; }
            // the pooled sprites live under root, which goes below: a list still holding them after a new shift threw in
            // Refresh every frame (RefreshAnimatedItems), so the light map was never recomputed and the screen stayed washed
            // out until the game was restarted
            animItemViews.Clear(); projViews.Clear(); inflatableViews.Clear(); crashViews.Clear(); beltViews.Clear(); closetViews.Clear(); mechViews.Clear();
            riderViews.Clear(); riderShown.Clear();
            graffitiViews.Clear();
            if (graffitiRoot != null) { Destroy(graffitiRoot.gameObject); graffitiRoot = null; }
            monitorObjects = null;   // object indices of the old station
            dynLights.Clear(); dynRects.Clear(); dynKey = ""; dynDirty = true; flashes.Clear();
            machGlows.Clear(); machGlowObj.Clear(); machGlowMach.Clear(); machGlowColor.Clear(); machGlowAt = 0f;
            litCache.Clear(); doorShade = null; doorShadeSig = -1;   // a new map: nothing of the old lights' reach holds
            sr = sg = sb = null;
            lightTimer = 0f; gasTimer = 0f;
            if (fog != null) { fog.Dispose(); fog = null; }
            if (walls != null) { walls.Dispose(); walls = null; }
            itemMotion = null;   // its objects live under root
            if (ambient != null) { ambient.Clear(); ambient = null; }
            if (wildlife != null) { wildlife.Clear(); wildlife = null; }
            if (bsMinerView != null) { bsMinerView.Clear(); bsMinerView = null; }
            if (floorLiquids != null) { floorLiquids.Clear(); floorLiquids = null; }
            if (moldView != null) { moldView.Clear(); moldView = null; }
            if (shieldView != null) { shieldView.Clear(); shieldView = null; }
            if (footprints != null) { footprints.Clear(); footprints = null; }
            if (jukeboxView != null) { jukeboxView.Clear(); jukeboxView = null; }
            if (liquids != null) { liquids.Clear(); liquids = null; }
            if (pipeGas != null) { pipeGas.Clear(); pipeGas = null; }
            if (levelMask != null) { levelMask.Clear(); levelMask = null; }
            if (meteors != null) { meteors.Clear(); meteors = null; }
            containers = null;
            med = null;
            power = null;
            effectViews.Clear();
            if (root != null) Destroy(root.gameObject);
            if (spaceQuad != null) Destroy(spaceQuad.gameObject);
            if (gasMaterial != null) { Destroy(gasMaterial); gasMaterial = null; }
            if (spaceMaterial != null) { Destroy(spaceMaterial); spaceMaterial = null; }
            if (lightSprite != null) { Destroy(lightSprite); lightSprite = null; }
            if (gasSprite != null) { Destroy(gasSprite); gasSprite = null; }
            if (lightTex != null) { Destroy(lightTex); lightTex = null; }
            if (gasTex != null) { Destroy(gasTex); gasTex = null; }
            Shader.SetGlobalTexture("_SF_LightMap", Texture2D.blackTexture);
            if (lightMaterial != null) { Destroy(lightMaterial); lightMaterial = null; }
            if (additive != null) { Destroy(additive); additive = null; }
            DestroyMaterials(materials); materials = null;
            DestroyMaterials(itemMaterials); itemMaterials = null;
            DestroyMaterials(floorMaterials); floorMaterials = null;
            DestroyMaterials(structMaterials); structMaterials = null;
            DestroyMaterials(structHdMaterials); structHdMaterials = new Material[0];
            DestroyMaterials(hdMaterials); hdMaterials = new Material[0];
            draggedViews.Clear();
            doorViews.Clear(); itemChunks.Clear(); messViews.Clear(); breachViews.Clear(); glows.Clear(); markers.Clear(); fxViews.Clear(); doorLights.Clear(); cableViews.Clear(); platingTile = null; cableVersion = -1; pipeViews.Clear(); ventViews.Clear(); pipeVersion = -1; atmosViews.Clear(); fireGlows.Clear(); handLights.Clear();
            dirtyItemChunks.Clear();
        }

        void OnDestroy() { Clear(); }

        void OnItemsChanged(Int2 cell) { if (map.InBounds(cell.x, cell.y)) dirtyItemChunks.Add(cell.x / Chunk + cell.y / Chunk * ChunksX); }
        void OnMessesChanged() { messesDirty = true; }

        int ChunksX { get { return (map.Width + Chunk - 1) / Chunk; } }
        int ChunksY { get { return (map.Height + Chunk - 1) / Chunk; } }

        // ------------------------------------------------------------ static geometry

        List<int>[] chunkObjects;
        List<GameObject>[] chunkViews;

        System.Collections.IEnumerable BuildStatic()
        {
            StationFile f = map.File;
            chunkObjects = new List<int>[ChunksX * ChunksY];
            chunkViews = new List<GameObject>[ChunksX * ChunksY];
            // conveyor belts are drawn under everything else on their tile (RefreshVents), so a rolling belt never covers
            // the flaps, shutters or doors that stand on it
            HashSet<int> belts = new HashSet<int>();
            foreach (Machine m in sim.MachinesOf("conveyor")) if (m.ObjIndex >= 0) belts.Add(m.ObjIndex);
            foreach (Machine m in sim.MachinesOf("lever")) if (m.ObjIndex >= 0) belts.Add(m.ObjIndex);   // levers too: one sprite by position
            foreach (Machine m in sim.Machines) if (m.ObjIndex >= 0 && IsToggleView(m)) belts.Add(m.ObjIndex);   // curtains, cabinets, keycard devices: BuildClosets
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (o.kind == "closet") continue;   // drawn by BuildClosets so they can open
                if (belts.Contains(k)) continue;
                if (StationSim.IsPhone(o.type) && ObjectAnimView.HasPhoneArt(o.type)) continue;   // the phone overlay draws it whole
                int c = (o.x / Chunk) + (o.y / Chunk) * ChunksX;
                if (chunkObjects[c] == null) chunkObjects[c] = new List<int>();
                chunkObjects[c].Add(k);
            }
            for (int c = 0; c < ChunksX * ChunksY; c++) { BuildStaticChunk(c); yield return null; }
        }

        void DrawFloorTransitions(Dictionary<int, Batch> batch, int x, int y, int sprite)
        {
            StationSprite current = atlas.Rect(sprite);
            if (current.w != 32 || current.h != 32 || map.Away(x,y) || map.Lattice.Contains(map.Index(x,y))) return;
            for (int d = 0; d < 4; d++)
            {
                Int2 step = Dirs.Vec(d);
                int nx = x + step.x, ny = y + step.y;
                if (!map.InBounds(nx,ny) || map.Away(nx,ny)) continue;
                int n = map.Index(nx,ny);
                if (map.File.turfKind[n] != StationFile.TurfFloor || map.Lattice.Contains(n) || NaturalAt(nx,ny)) continue;
                int neighbor = map.File.turfSprite[n];
                if (sprite == neighbor || !atlas.Valid(neighbor)) continue;
                StationSprite source = atlas.Rect(neighbor);
                if (source.w != 32 || source.h != 32) continue;
                bool horizontal = step.x != 0;
                bool positive = horizontal ? step.x > 0 : step.y > 0;
                const float width = 4f / 32f;
                float start = positive ? 1f - width : 0f;
                Rect dest = horizontal ? new Rect(x + start, y, width, 1) : new Rect(x, y + start, 1, width);
                float from = positive ? .5f : 31.5f;
                Rect tex = horizontal ? new Rect(from,.5f,0,31) : new Rect(.5f,from,31,0);
                Color edge = new Color(1f, 1f, 1f, .43f);
                Color clear = new Color(1f, 1f, 1f, 0f);
                SurfaceStrip(batch, source, dest, tex, horizontal, positive ? clear : edge, positive ? edge : clear);
            }
        }

        static bool CanJoinFixture(StationObject o)
        {
            if (o.px != 0 || o.py != 0 || string.IsNullOrEmpty(o.type)) return false;
            if (o.kind == "computer") return true;
            return o.type.StartsWith("/obj/structure/rack") || o.type.StartsWith("/obj/structure/counter")
                || (o.kind == "table" && o.type.StartsWith("/obj/structure/table") && !o.type.Contains("optable") && !o.type.Contains("rolling"));
        }

        void DrawFixtureJoins(Dictionary<int, Batch> batch, StationObject o, Color paint)
        {
            if (!CanJoinFixture(o) || map.Away(o.x,o.y)) return;
            StationSprite source = atlas.Rect(o.s);
            if (source.w != 32 || source.h != 32) return;
            for (int axis = 0; axis < 2; axis++)
            {
                bool horizontal = axis == 0;
                if (o.kind == "computer" && horizontal == (o.dir == 4 || o.dir == 8)) continue;
                int nx = o.x + (horizontal ? 1 : 0), ny = o.y + (horizontal ? 0 : 1);
                if (!map.InBounds(nx,ny) || map.Away(nx,ny)) continue;
                foreach (int k in map.ObjectsAt(nx,ny))
                {
                    if (map.Removed[k] || sim.IsDragged(k)) continue;
                    StationObject other = map.File.objects[k];
                    if (other.type != o.type || !CanJoinFixture(other) || other.layer != o.layer
                        || (o.kind == "computer" && other.dir != o.dir) || !atlas.Valid(other.s)) continue;
                    StationSprite right = atlas.Rect(other.s);
                    if (right.w != 32 || right.h != 32) continue;
                    Color otherPaint = sim.ObjectPaint.TryGetValue(k,out Color tinted) ? tinted : Color.white;
                    // Sample the shell rather than the gap at the edge of the source sprite.
                    float y = o.kind == "computer" ? 9f : 12f;
                    Rect bounds = horizontal ? new Rect(o.x + .875f,o.y + y/32f,.25f,8f/32f)
                                             : new Rect(o.x + .375f,o.y + .875f,.25f,.25f);
                    Rect tex = horizontal ? new Rect(24.5f,y+.5f,0,7) : new Rect(12.5f,24.5f,7,0);
                    SurfaceStrip(batch, source, bounds, tex, horizontal, paint, otherPaint);
                    break;
                }
            }
        }

        void SurfaceStrip(Dictionary<int, Batch> batches, StationSprite s, Rect dest, Rect pixels, bool horizontal, Color start, Color end)
        {
            if (!batches.TryGetValue(s.sheet,out Batch batch)) { batch = new Batch(); batches.Add(s.sheet,batch); }
            Texture2D sheet = atlas.Sheet(s.sheet);
            int i = batch.v.Count;
            batch.v.Add(new Vector3(dest.xMin,dest.yMin)); batch.v.Add(new Vector3(dest.xMin,dest.yMax));
            batch.v.Add(new Vector3(dest.xMax,dest.yMax)); batch.v.Add(new Vector3(dest.xMax,dest.yMin));
            float u0 = (s.x + pixels.xMin)/sheet.width, u1 = (s.x + pixels.xMax)/sheet.width;
            float v0 = (s.y + pixels.yMin)/sheet.height, v1 = (s.y + pixels.yMax)/sheet.height;
            batch.uv.Add(new Vector2(u0,v0)); batch.uv.Add(new Vector2(u0,v1));
            batch.uv.Add(new Vector2(u1,v1)); batch.uv.Add(new Vector2(u1,v0));
            batch.col.Add(start); batch.col.Add(horizontal ? start : end);
            batch.col.Add(end); batch.col.Add(horizontal ? end : start);
            batch.tri.Add(i); batch.tri.Add(i+1); batch.tri.Add(i+2);
            batch.tri.Add(i); batch.tri.Add(i+2); batch.tri.Add(i+3);
        }

        /// <summary>Turf and the objects still standing in one chunk (rebuilt when a window breaks).</summary>
        void BuildStaticChunk(int c)
        {
            StationFile f = map.File;
            if (chunkViews[c] != null) foreach (GameObject g in chunkViews[c]) if (g != null) Destroy(g);
            chunkViews[c] = new List<GameObject>();
            int cx = c % ChunksX, cy = c / ChunksX;
            Dictionary<int, Batch> turf = new Dictionary<int, Batch>(), shadows = new Dictionary<int, Batch>(), decals = new Dictionary<int, Batch>();
            // BM layers below OBJ_LAYER (grilles 2.9, pipes, vents) and from it up (windows 3.2, machines, tables) go to
            // separate meshes: one mesh per atlas sheet cannot keep a window over its grille when they sit on different sheets
            SortedDictionary<int, Dictionary<int, Batch>> bands = new SortedDictionary<int, Dictionary<int, Batch>>();
            var transitions = new Dictionary<int, Batch>();
            var joins = new Dictionary<int, Batch>();
            Dictionary<int, Batch> wallTurf = new Dictionary<int, Batch>();
            Dictionary<int, Batch> ground = new Dictionary<int, Batch>(), dressing = new Dictionary<int, Batch>();
            for (int y = cy * Chunk; y < Mathf.Min(f.height, (cy + 1) * Chunk); y++)
                for (int x = cx * Chunk; x < Mathf.Min(f.width, (cx + 1) * Chunk); x++)
                {
                    int s = f.turfSprite[x + y * f.width];
                    if (atlas.Valid(s) && NaturalAt(x, y))
                    {
                        GroundQuad(ground, atlas.TileRect(s), atlas.Sheet(atlas.Rect(s).sheet), x, y, !art.Seamless(s));
                        GroundDressing(dressing, x, y, s);
                        continue;
                    }
                    bool wallTile = f.turfKind[x + y * f.width] == StationFile.TurfWall || f.turfKind[x + y * f.width] == StationFile.TurfSpace;   // walls and space: plain
                    if (wallTile && f.turfKind[x + y * f.width] == StationFile.TurfWall) s = HullWall(x, y, s);
                    if (!wallTile && f.turfKind[x + y * f.width] == StationFile.TurfFloor) StationGrime(decals, x, y);
                    Color wp;
                    if (!wallTile || !sim.WallPaint.TryGetValue(x + y * f.width, out wp)) wp = Color.white;
                    if (atlas.Valid(s)) Quad(wallTile ? wallTurf : turf, atlas.Rect(s), atlas.Sheet(atlas.Rect(s).sheet), x, y, 0f, 0f, wp);
                    if (!wallTile && atlas.Valid(s) && f.turfKind[map.Index(x,y)] == StationFile.TurfFloor)
                        DrawFloorTransitions(transitions,x,y,s);
                    if (map.Lattice.Contains(x + y * f.width) && atlas.Valid(sim.LatticeSprite))
                        Quad(turf, atlas.Rect(sim.LatticeSprite), atlas.Sheet(atlas.Rect(sim.LatticeSprite).sheet), x, y, 0f, 0f);
                }
            List<int> list = chunkObjects[c];
            if (list != null)
            {
                list.Sort((a, b) => f.objects[a].layer != f.objects[b].layer ? f.objects[a].layer.CompareTo(f.objects[b].layer) : f.objects[b].y.CompareTo(f.objects[a].y));
                foreach (int k in list)
                {
                    StationObject o = f.objects[k];
                    if (map.Removed[k] || !atlas.Valid(o.s)) continue;
                    if (sim.IsReflectorObj(k)) continue;   // EngineBeamView draws the base and the turned mirror
                    if (sim.IsDragged(k)) continue;   // drawn on its own while it is being dragged (RefreshDragged)
                    if (CastsShadow(o)) ObjQuad(shadows, o.s, o.x + 2f / 32f, o.y - 3f / 32f, o.px, o.py, ShadowColor);
                    if (med != null && med.IsMed(k)) continue;   // sleeper / cryo cell: MedView draws the state and its animation
                    Color paint;
                    if (!sim.ObjectPaint.TryGetValue(k, out paint)) paint = Color.white;   // spray paint (BM add_atom_colour)
                    if (IsDecal(o)) { ObjQuad(decals, o.s, o.x, o.y, o.px, o.py, paint); continue; }
                    string hw = HullWindowFamily(o.type);
                    if (hw != null)
                    {
                        int hs = HullPiece(o.x, o.y, hw + "_window", hw, false);
                        if (hs >= 0)
                        {
                            int hband = Mathf.RoundToInt(o.layer * 100f);
                            Dictionary<int, Batch> hb;
                            if (!bands.TryGetValue(hband, out hb)) { hb = new Dictionary<int, Batch>(); bands.Add(hband, hb); }
                            Quad(hb, atlas.Rect(hs), atlas.Sheet(atlas.Rect(hs).sheet), o.x, o.y, 0f, 0f, paint);
                            continue;
                        }
                    }
                    // one mesh per BM layer (and atlas sheet): a cell charger (2.9) is always drawn over its table (2.8)
                    // even when they sit on different sheets or one of them has an HD render
                    int band = Mathf.RoundToInt(o.layer * 100f);
                    Dictionary<int, Batch> bb;
                    if (!bands.TryGetValue(band, out bb)) { bb = new Dictionary<int, Batch>(); bands.Add(band, bb); }
                    ObjQuad(bb, o.s, o.x, o.y, o.px, o.py, paint);
                    DrawFixtureJoins(joins,o,paint);
                }
            }
            EmitAll(turf, "Turf", cx, cy, OrderTurf, chunkViews[c], floorMaterials, hdMaterials);
            EmitAll(wallTurf, "Walls", cx, cy, OrderTurf, chunkViews[c]);
            atlas.ApplyRuntime();
            EmitAll(ground, "Ground", cx, cy, OrderTurf, chunkViews[c], groundMaterials);
            int beforeDress = chunkViews[c].Count;
            EmitAll(dressing, "GroundEdges", cx, cy, OrderDecals + 1, chunkViews[c], groundMaterials);
            for (int i = beforeDress; i < chunkViews[c].Count; i++) { Vector3 q = chunkViews[c][i].transform.position; chunkViews[c][i].transform.position = new Vector3(q.x, q.y, q.z - 0.01f); }
            // Put the joins just above the base floor and below cables, exposed pipes and dropped items.
            int firstJoin = chunkViews[c].Count;
            EmitAll(transitions, "FloorTransitions", cx, cy, OrderTurf, chunkViews[c]);
            EmitAll(joins, "FixtureJoins", cx, cy, OrderTurf, chunkViews[c]);
            for (int i = firstJoin; i < chunkViews[c].Count; i++)
                chunkViews[c][i].transform.localPosition = new Vector3(0f, 0f, -0.02f);
            EmitAll(decals, "Decals", cx, cy, OrderDecals, chunkViews[c]);
            EmitAll(shadows, "Shadows", cx, cy, OrderObjects - 1, chunkViews[c]);
            // layer by layer, each a little nearer the camera than the one below (same sorting order: drawn after it)
            int rank = 0;
            foreach (KeyValuePair<int, Dictionary<int, Batch>> band in bands)
            {
                int before = chunkViews[c].Count;
                bool hi = band.Key >= 400;
                EmitAll(band.Value, hi ? "High" : "Objects", cx, cy, hi ? OrderHigh : OrderObjects, chunkViews[c], structMaterials, structHdMaterials);
                rank++;
                for (int i = before; i < chunkViews[c].Count; i++) { Vector3 q = chunkViews[c][i].transform.position; chunkViews[c][i].transform.position = new Vector3(q.x, q.y, q.z - 0.004f * rank); }
            }
        }

        /// <summary>Paint on the floor (BM TURF_DECAL_LAYER and the like): always the lowest thing over the turf.</summary>
        static bool IsDecal(StationObject o) { return o.kind == "decal" || (o.layer < 2.2f && o.kind != "lattice"); }

        // ------------------------------------------------------------ seats: what is drawn over the sitter

        readonly Dictionary<int, SpriteRenderer> seatOver = new Dictionary<int, SpriteRenderer>();
        readonly HashSet<int> seatTaken = new HashSet<int>();

        /// <summary>BM chair.dm: someone buckled into a chair facing north has the whole chair over them (handle_layer);
        /// comfy chairs, sofas and pews put their armrests over them, some chairs a "behind" overlay (ABOVE_MOB_LAYER).</summary>
        void RefreshSeatOverlays()
        {
            seatTaken.Clear();
            foreach (CrewMember c in sim.Crew) if (c.BuckledTo >= 0 && !c.BuckledLying) seatTaken.Add(c.BuckledTo);
            foreach (KeyValuePair<int, SpriteRenderer> kv in seatOver) kv.Value.enabled = false;
            StationObject[] objs = map.File.objects;
            foreach (int k in seatTaken)
            {
                if (k < 0 || k >= objs.Length || map.Removed[k]) continue;
                StationObject o = objs[k];
                if (o.kind != "seat") continue;
                int s = o.dir == 1 ? o.s : o.over;
                if (!atlas.Valid(s)) continue;
                SpriteRenderer sr;
                if (!seatOver.TryGetValue(k, out sr))
                {
                    sr = NewSprite(root, "SeatOver", new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f), OrderAboveMob);
                    seatOver[k] = sr;
                }
                sr.sprite = atlas.GetHD(s);
                sr.transform.position = new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f);
                sr.enabled = true;
            }
        }

        static bool CastsShadow(StationObject o)
        {
            switch (o.kind)
            {
                case "machine": case "computer": case "table": case "seat": case "bed": case "object": case "closet": return o.layer >= 2.5f;
                default: return false;
            }
        }

        void EmitAll(Dictionary<int, Batch> batches, string label, int cx, int cy, int order, List<GameObject> into, Material[] mats = null, Material[] hd = null)
        {
            foreach (KeyValuePair<int, Batch> kv in batches)
            {
                Dictionary<int, Batch> one = new Dictionary<int, Batch>();
                one.Add(kv.Key, kv.Value);
                GameObject g = Emit(one, label, cx, cy, order, mats ?? materials, root, hd);
                if (g != null) into.Add(g);
            }
        }

        int knownObjects;
        WallDamageView wallDamage;

        readonly List<SpriteRenderer> graffitiViews = new List<SpriteRenderer>();
        Transform graffitiRoot;

        /// <summary>Spray-can graffiti: on the floor just above the decals, on walls above the wall (BM ABOVE_WALL_PLANE).</summary>
        void OnGraffitiChanged()
        {
            if (graffitiRoot == null) { graffitiRoot = new GameObject("Graffiti").transform; graffitiRoot.SetParent(transform, false); }
            List<Graffiti> l = sim.GraffitiList;
            while (graffitiViews.Count < l.Count) graffitiViews.Add(NewSprite(graffitiRoot, "Graffiti", Vector3.zero, OrderDecals));
            for (int i = 0; i < graffitiViews.Count; i++)
            {
                SpriteRenderer sr = graffitiViews[i];
                sr.enabled = i < l.Count;
                if (!sr.enabled) continue;
                Graffiti g = l[i];
                sr.sprite = GraffitiDB.Sprite(g.Stencil);
                Color c = g.Color;
                c.a = 0.88f;
                sr.color = c;
                sr.sortingOrder = g.Wall ? 3 : OrderDecals;   // walls: above the wall relief (2), below objects
                sr.transform.position = new Vector3(g.X + 0.5f, g.Y + 0.5f, -0.01f);
                sr.transform.rotation = Quaternion.Euler(0f, 0f, g.Rot);
            }
        }

        void OnLightsRepainted()
        {
            for (int k = 0; k < sim.Lights.Count && k < glows.Count; k++)
            {
                LightSource l = sim.Lights[k];
                Color c = PostFX.Mood ? LampColor(l) : ParseColor(l.Info.color);
                c.a = glows[k].color.a;
                glows[k].color = c;
                if (k < cones.Count && cones[k] != null) { Color cc = c; cc.a = cones[k].color.a; cones[k].color = cc; }
            }
            RecomputeLights();
        }

        /// <summary>A dragged object crossed into another chunk: it is drawn by that chunk from now on.</summary>
        void OnObjectMoved(int k, Int2 from, Int2 to)
        {
            int a = from.x / Chunk + from.y / Chunk * ChunksX, b = to.x / Chunk + to.y / Chunk * ChunksX;
            DirtySurfaceChunks(from);
            DirtySurfaceChunks(to);
            if (a == b || chunkObjects == null) return;
            if (chunkObjects[a] != null) chunkObjects[a].Remove(k);
            if (chunkObjects[b] == null) chunkObjects[b] = new List<int>();
            if (!chunkObjects[b].Contains(k)) chunkObjects[b].Add(k);
        }

        /// <summary>A shuttle came or went: its walls stop or start holding the light, its chunks are drawn again.</summary>
        void OnShuttleChanged(ShuttleCraft s)
        {
            if (shuttleView != null) shuttleView.OnChanged(s);
            if (opaque == null) return;
            StationFile f = map.File;
            foreach (int i in s.Cells)
            {
                Int2 c = map.FromIndex(i);
                bool window = false;
                foreach (int k in map.ObjectsAt(c.x, c.y)) if (!map.Removed[k] && (f.objects[k].kind == "window" || f.objects[k].kind == "grille")) { window = true; break; }
                opaque[i] = f.turfKind[i] == StationFile.TurfWall && !window;
            }
        }

        void OnObjectsChanged(Int2 cell)
        {
            if (walls != null) walls.Dirty = true;   // a wall built or taken down: the faces follow (throttled)
            if (opaque != null && map.InBounds(cell.x, cell.y))
            {
                // a wall built or taken down blocks or lets through the light from now on
                int oi = map.Index(cell.x, cell.y);
                bool win = false;
                foreach (int k in map.ObjectsAt(cell.x, cell.y)) if (!map.Removed[k] && (map.File.objects[k].kind == "window" || map.File.objects[k].kind == "grille")) { win = true; break; }
                bool op = map.File.turfKind[oi] == StationFile.TurfWall && !win;
                if (op != opaque[oi]) { opaque[oi] = op; InvalidateLight(cell.x, cell.y); lightTimer = 0f; }
            }
            platingTile = null;   // building may have laid or pried tiles
            pipeTimer = 0f;
            cableTimer = 0f;
            StationFile f = map.File;
            for (; knownObjects < f.objects.Length; knownObjects++)
            {
                // Objects built during the shift (barricades) join their chunk.
                StationObject o = f.objects[knownObjects];
                if (o.kind == "closet" && AddClosetView(sim.MachineOfObject(knownObjects))) continue;
                int ch = (o.x / Chunk) + (o.y / Chunk) * ChunksX;
                if (chunkObjects[ch] == null) chunkObjects[ch] = new List<int>();
                chunkObjects[ch].Add(knownObjects);
            }
            // the chunk is rebuilt once at the next refresh, however many of its tiles changed (a client's first map
            // touches thousands of tiles: rebuilding a chunk for each one froze the window for minutes)
            DirtySurfaceChunks(cell);
        }

        void DirtySurfaceChunks(Int2 cell)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cell.x + dx, y = cell.y + dy;
                    if (map.InBounds(x,y)) dirtyChunks.Add(x / Chunk + y / Chunk * ChunksX);
                }
        }

        readonly HashSet<int> dirtyChunks = new HashSet<int>();

        void RebuildDirtyChunks()
        {
            if (dirtyChunks.Count == 0) return;
            foreach (int c in dirtyChunks) BuildStaticChunk(c);
            dirtyChunks.Clear();
        }

        // ------------------------------------------------------------ effects

        readonly List<SpriteRenderer> effectViews = new List<SpriteRenderer>();

        // ------------------------------------------------------------ riding the disposal pipes

        readonly Dictionary<CrewMember, SpriteRenderer[]> riderViews = new Dictionary<CrewMember, SpriteRenderer[]>();
        readonly Dictionary<CrewMember, Vector2> riderShown = new Dictionary<CrewMember, Vector2>();

        /// <summary>Someone flushed down the disposals is seen going through the station under the floor: their shape,
        /// dim, sliding along the pipe with a warm glow and a streak behind (BM rides are blind; here the player watches).</summary>
        void RefreshPipeRiders()
        {
            HashSet<CrewMember> now = new HashSet<CrewMember>();
            foreach (StationSim.DisposalHolder h in sim.DisposalHolders)
            {
                CrewMember c = h.Rider;
                if (c == null) continue;
                now.Add(c);
                SpriteRenderer[] v;
                if (!riderViews.TryGetValue(c, out v) || v[0] == null)
                {
                    v = new SpriteRenderer[3];
                    v[0] = NewSprite(root, "PipeRider", Vector3.zero, OrderDecals + 2);
                    v[1] = NewSprite(root, "PipeRiderGlow", Vector3.zero, OrderDecals + 1);
                    v[2] = NewSprite(root, "PipeRiderTrail", Vector3.zero, OrderDecals + 1);
                    v[1].sharedMaterial = additive; v[2].sharedMaterial = additive;
                    riderViews[c] = v;
                }
                Vector2 shown;
                if (!riderShown.TryGetValue(c, out shown) || (shown - c.Position).sqrMagnitude > 9f) shown = c.Position;
                Vector2 prev = shown;
                shown = Vector2.Lerp(shown, c.Position, 1f - Mathf.Exp(-Time.deltaTime * 14f));
                riderShown[c] = shown;
                Vector2 vel = (shown - prev) / Mathf.Max(0.0001f, Time.deltaTime);
                Sprite[] fr = CharacterSprites.ForCrew(c);
                v[0].enabled = true;
                v[0].sprite = fr != null && fr.Length > 0 ? fr[0] : null;
                v[0].transform.position = new Vector3(shown.x, shown.y - 0.15f, 0f);
                v[0].transform.rotation = Quaternion.Euler(0f, 0f, Time.time * 420f);   // tumbling
                v[0].transform.localScale = Vector3.one * 0.6f;
                v[0].color = new Color(0.75f, 0.7f, 0.65f, 0.55f);
                v[1].enabled = true;
                v[1].sprite = SpriteLibrary.Get("glow");
                v[1].transform.position = new Vector3(shown.x, shown.y, 0f);
                v[1].transform.localScale = Vector3.one * 1.6f;
                v[1].color = new Color(1f, 0.7f, 0.35f, 0.35f);
                v[2].enabled = vel.sqrMagnitude > 1f;
                v[2].sprite = SpriteLibrary.Get("white");
                Vector2 back = vel.sqrMagnitude > 0.01f ? -vel.normalized : Vector2.zero;
                v[2].transform.position = new Vector3(shown.x + back.x * 0.6f, shown.y + back.y * 0.6f, 0f);
                v[2].transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(back.y, back.x) * Mathf.Rad2Deg);
                float ppu = v[2].sprite != null ? v[2].sprite.pixelsPerUnit / Mathf.Max(1f, v[2].sprite.rect.width) : 1f;
                v[2].transform.localScale = new Vector3(1.2f * ppu, 0.18f * ppu, 1f);
                v[2].color = new Color(1f, 0.8f, 0.5f, 0.25f);
            }
            foreach (KeyValuePair<CrewMember, SpriteRenderer[]> kv in riderViews)
                if (!now.Contains(kv.Key)) foreach (SpriteRenderer s in kv.Value) if (s != null) s.enabled = false;
        }

        static Sprite ringSprite;

        /// <summary>A thin soft ring, white, 1 unit across (the explosion's shockwave).</summary>
        static Sprite RingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int S = 128;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Color32[] px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S * 0.5f, S * 0.5f)) / (S * 0.5f);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.92f) / 0.08f);
                    px[x + y * S] = new Color32(255, 255, 255, (byte)(a * a * 255f));
                }
            t.SetPixels32(px);
            t.Apply();
            ringSprite = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), S);
            return ringSprite;
        }

        /// <summary>Shot tracers (a stretched glowing line), impact sparks and glass shards from the simulation.</summary>
        void RefreshEffects()
        {
            int n = 0;
            Sprite white = SpriteLibrary.Get("white");
            Sprite glow = SpriteLibrary.Get("glow");
            foreach (VisualEffect e in sim.Effects)
            {
                if (e.Kind == "drop" || e.Kind.StartsWith("anim:") || e.Kind.StartsWith("proj:")) continue;
                float t = e.Age / Mathf.Max(0.01f, e.Life);
                bool slash = e.Kind.StartsWith("slash") || e.Kind.StartsWith("eslash");
                int parts = e.Kind == "shards" ? 6 : e.Kind == "spark" ? 3 : e.Kind == "mist" ? 6 : slash ? 12 : e.Kind == "thrust" ? 5 : e.Kind == "bash" ? 7 : 1;
                for (int p = 0; p < parts; p++)
                {
                    if (n >= effectViews.Count)
                    {
                        SpriteRenderer sr = NewSprite(root, "Fx", Vector3.zero, OrderGlow + 1);   // under the fog of war
                        sr.sharedMaterial = additive;
                        effectViews.Add(sr);
                    }
                    SpriteRenderer v = effectViews[n++];
                    v.enabled = true;
                    Color c = e.Color;
                    c.a = 1f - t;
                    v.color = c;
                    if (slash)
                    {
                        // a blade's arc: the edge sweeps 140° around the swinger toward the target, a trail of thin streaks
                        // behind it that thins and fades (an energy blade: wider, brighter, its own colour)
                        bool en = e.Kind.StartsWith("eslash");
                        bool back = e.Kind.EndsWith("1");
                        Vector2 d = e.To - e.From;
                        float baseA = Mathf.Atan2(d.y, d.x);
                        float sweep = Mathf.Clamp01(t * 2.2f);                       // the edge travels in the first half
                        float frac = p / 11f;                                        // 0 the start of the arc, 1 the edge
                        float along = frac * sweep;
                        float a = baseA + (back ? 1f : -1f) * Mathf.Lerp(-70f, 70f, along) * Mathf.Deg2Rad;
                        float rad = en ? 0.82f : 0.72f;
                        Vector2 at = e.From + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
                        float ppu = white.pixelsPerUnit / Mathf.Max(1f, white.rect.width);
                        v.sprite = en && p % 3 == 0 ? glow : white;
                        v.transform.position = new Vector3(at.x, at.y, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 90f);
                        float tail = Mathf.Clamp01(1f - (sweep - along) * 2.4f);   // the newest part of the trail is the brightest
                        float wdt = (en ? 0.11f : 0.05f) * (0.35f + 0.65f * frac) * (1f - t * 0.6f);
                        if (v.sprite == glow) v.transform.localScale = new Vector3(0.5f * (1f - t), 0.5f * (1f - t), 1f);
                        else v.transform.localScale = new Vector3(0.2f * ppu, wdt * ppu, 1f);
                        Color sc = en ? Color.Lerp(c, Color.white, frac * 0.45f) : c;
                        sc.a = (1f - t) * tail * (en ? 1f : 0.75f);
                        v.color = sc;
                    }
                    else if (e.Kind == "boom")
                    {
                        // BM explosion fireball (96x96 "explosion"): its frames over the effect's life, sized by the blast
                        Sprite[] fr = SpriteLibrary.Frames("fx_boom");
                        v.sprite = fr[Mathf.Clamp(Mathf.FloorToInt(t * fr.Length), 0, fr.Length - 1)];
                        v.transform.position = new Vector3(e.From.x, e.From.y, 0f);
                        v.transform.rotation = Quaternion.identity;
                        float sz = Mathf.Max(0.4f, e.To.x) * (0.85f + 0.3f * t);
                        v.transform.localScale = new Vector3(sz, sz, 1f);
                        c.a = Mathf.Clamp01(1.4f - t * 1.2f);
                        v.color = c;
                    }
                    else if (e.Kind == "ring")
                    {
                        // the shockwave: a bright ring racing out to the blast's reach and thinning
                        v.sprite = RingSprite();
                        v.transform.position = new Vector3(e.From.x, e.From.y, 0f);
                        v.transform.rotation = Quaternion.identity;
                        float r = Mathf.Lerp(0.3f, Mathf.Max(1f, e.To.x), 1f - (1f - t) * (1f - t));
                        v.transform.localScale = new Vector3(r * 2f, r * 2f, 1f);
                        c.a = (1f - t) * 0.55f;
                        v.color = c;
                    }
                    else if (e.Kind.StartsWith("debris:"))
                    {
                        // BM explosion_particle: a burning chunk flung out on an arc, tumbling
                        string dn = e.Kind.Substring(7);
                        v.sprite = SpriteLibrary.Frame("fx_debris_" + dn, e.Age + e.From.x);
                        float k = 1f - (1f - t) * (1f - t);
                        Vector2 at = Vector2.Lerp(e.From, e.To, k) + new Vector2(0f, Mathf.Sin(t * Mathf.PI) * 0.6f);
                        v.transform.position = new Vector3(at.x, at.y, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, t * 540f);
                        v.transform.localScale = Vector3.one * 0.8f;
                        c.a = 1f - t * t;
                        v.color = c;
                    }
                    else if (e.Kind == "puff")
                    {
                        // cigarette smoke (BM cigsmoke): a soft grey wisp drifting up and spreading out
                        Vector2 at = Vector2.Lerp(e.From, e.To, t) + new Vector2(Mathf.Sin(t * 5f + e.From.x) * 0.12f, 0f);
                        v.sprite = glow;
                        v.transform.position = new Vector3(at.x, at.y, 0f);
                        v.transform.rotation = Quaternion.identity;
                        float sz = Mathf.Lerp(0.15f, 0.55f, t);
                        v.transform.localScale = new Vector3(sz, sz, 1f);
                        c.a = (1f - t) * 0.3f;
                        v.color = c;
                    }
                    else if (e.Kind == "thrust")
                    {
                        // a stab: a fast streak along the line to the target, the point flashing at the end
                        Vector2 d = e.To - e.From;
                        float reach = Mathf.Clamp01(t * 3f);
                        float k = Mathf.Lerp(0.15f, 0.95f, (p + 1) / 5f * reach);
                        Vector2 at = e.From + d * k;
                        float ppu = white.pixelsPerUnit / Mathf.Max(1f, white.rect.width);
                        v.sprite = p == 4 ? glow : white;
                        v.transform.position = new Vector3(at.x, at.y, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                        v.transform.localScale = p == 4 ? new Vector3(0.35f * (1f - t), 0.35f * (1f - t), 1f) : new Vector3(0.22f * ppu, 0.035f * ppu, 1f);
                        c.a = (1f - t) * (0.4f + p * 0.15f);
                        v.color = c;
                    }
                    else if (e.Kind == "bash")
                    {
                        // a blunt blow: short rays out of the point of impact and a flash
                        float a = p * Mathf.PI * 2f / 6f + e.From.x * 3f;
                        float r = 0.08f + t * 0.32f;
                        float ppu = white.pixelsPerUnit / Mathf.Max(1f, white.rect.width);
                        v.sprite = p == 6 ? glow : white;
                        Vector2 at = p == 6 ? e.From : e.From + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                        v.transform.position = new Vector3(at.x, at.y, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                        v.transform.localScale = p == 6 ? new Vector3(0.45f * (1f - t), 0.45f * (1f - t), 1f) : new Vector3(0.12f * ppu * (1f - t), 0.03f * ppu, 1f);
                        c.a = (1f - t) * 0.85f;
                        v.color = c;
                    }
                    else if (e.Kind == "mist")
                    {
                        // spray paint: a soft cone of droplets from the nozzle to the target, spreading and thinning out
                        Vector2 d = e.To - e.From;
                        Vector2 side = new Vector2(-d.y, d.x).normalized;
                        float k = Mathf.Clamp01(t * 1.1f + p * 0.04f);
                        float spread = ((p % 3) - 1) * 0.12f * k + Mathf.Sin(p * 1.7f + t * 9f) * 0.03f;
                        Vector2 at = e.From + d * Mathf.Lerp(0.25f, 0.95f, k) + side * spread;
                        v.sprite = glow;
                        v.transform.position = new Vector3(at.x, at.y + 0.15f, 0f);
                        v.transform.rotation = Quaternion.identity;
                        float sz = Mathf.Lerp(0.12f, 0.42f, k);
                        v.transform.localScale = new Vector3(sz, sz, 1f);
                        c.a = (1f - t) * 0.42f;
                        v.color = c;
                    }
                    else if (e.Kind == "muzzle")
                    {
                        // a short flame out of the barrel, gone in a blink
                        Vector2 d = e.To - e.From;
                        v.sprite = glow;
                        v.transform.position = new Vector3(e.From.x + d.x * 0.3f, e.From.y + d.y * 0.3f, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                        v.transform.localScale = new Vector3(0.55f * (1f - t * 0.5f), 0.22f * (1f - t), 1f);
                        v.color = new Color(1f, 0.85f, 0.45f, 1f - t);
                    }
                    else if (e.Kind == "casing")
                    {
                        // the spent casing: an arc out of the ejection port, two bounces, a glint, lying until it fades
                        float fly = Mathf.Clamp01(t / 0.18f);
                        Vector2 at = Vector2.Lerp(e.From, e.To, 1f - (1f - fly) * (1f - fly));
                        float hop = fly < 1f ? Mathf.Sin(fly * Mathf.PI) * 0.35f : Mathf.Abs(Mathf.Sin(Mathf.Clamp01((t - 0.18f) / 0.12f) * Mathf.PI)) * 0.08f * (t < 0.3f ? 1f : 0f);
                        v.sprite = white;
                        float wpx = white.rect.width / white.pixelsPerUnit;
                        v.transform.position = new Vector3(at.x, at.y + hop - 0.25f, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, fly < 1f ? fly * 720f : 35f + e.From.x * 40f % 90f);
                        v.transform.localScale = new Vector3(0.11f / wpx, 0.045f / wpx, 1f);
                        v.color = new Color(1f, 0.78f, 0.35f, t < 0.85f ? 0.85f : (1f - t) / 0.15f * 0.85f);
                    }
                    else if (e.Kind == "tracer")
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
            // Projectiles: BM's own sprites (a bullet, a laser bolt, a disabler shot), turned the way they fly; energy shots keep
            // a soft halo, a bullet is just the bullet.
            int np = 0;
            foreach (Projectile pr in sim.Projectiles)
            {
                string ps = pr.Kind == "bullet" ? "bullet" : pr.Kind == "laser" ? "laser" : pr.Kind == "disabler" ? "omnilaser" : pr.Kind == "kinetic" ? "kinetic_blast" : pr.Kind == "deathbolt" ? "chronobolt" : null;
                Sprite psp = ps != null ? ProjSprites.Frame(ps, Time.time) : null;
                if (psp == null) continue;
                if (np >= projViews.Count) projViews.Add(NewSprite(root, "Proj", Vector3.zero, OrderGlow + 1));
                SpriteRenderer pv = projViews[np++];
                pv.enabled = true;
                pv.sprite = psp;
                pv.color = Color.white;
                pv.transform.position = new Vector3(pr.Pos.x, pr.Pos.y, 0f);
                pv.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(pr.Dir.y, pr.Dir.x) * Mathf.Rad2Deg - 90f);   // DM sprites point north
                pv.transform.localScale = Vector3.one;
            }
            for (int i = np; i < projViews.Count; i++) projViews[i].enabled = false;
            foreach (Projectile pr in sim.Projectiles)
            {
                if (pr.Kind == "bullet") continue;   // a bullet has no glow
                for (int part = 0; part < 2; part++)
                {
                    if (n >= effectViews.Count)
                    {
                        SpriteRenderer sr = NewSprite(root, "Fx", Vector3.zero, OrderGlow + 1);   // under the fog of war
                        sr.sharedMaterial = additive;
                        effectViews.Add(sr);
                    }
                    SpriteRenderer v = effectViews[n++];
                    v.enabled = true;
                    Color c = pr.Color;
                    if (part == 0)
                    {
                        float ppu = white.pixelsPerUnit / Mathf.Max(1f, white.rect.width);
                        v.sprite = white;
                        v.color = Color.Lerp(c, Color.white, 0.35f);
                        v.transform.position = new Vector3(pr.Pos.x - pr.Dir.x * 0.2f, pr.Pos.y - pr.Dir.y * 0.2f, 0f);
                        v.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(pr.Dir.y, pr.Dir.x) * Mathf.Rad2Deg);
                        v.transform.localScale = new Vector3(0.45f * ppu, 0.08f * ppu, 1f);
                    }
                    else
                    {
                        v.sprite = glow;
                        c.a = 0.7f;
                        v.color = c;
                        v.transform.position = new Vector3(pr.Pos.x, pr.Pos.y, 0f);
                        v.transform.rotation = Quaternion.identity;
                        v.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
                    }
                }
            }
            for (int i = n; i < effectViews.Count; i++) effectViews[i].enabled = false;

            // Blood drops flying in an arc, and the animated hit splatter (normal blending, not glowing).
            int m = 0;
            foreach (VisualEffect e in sim.Effects)
            {
                bool drop = e.Kind == "drop";
                if (!drop && !e.Kind.StartsWith("anim:") && !e.Kind.StartsWith("proj:")) continue;
                if (m >= fxViews.Count) fxViews.Add(NewSprite(root, "FxN", Vector3.zero, OrderPawns + 2));
                SpriteRenderer v = fxViews[m++];
                v.enabled = true;
                float t = Mathf.Clamp01(e.Age / Mathf.Max(0.01f, e.Life));
                if (drop)
                {
                    v.sprite = white;
                    v.color = e.Color;
                    Vector2 p2 = Vector2.Lerp(e.From, e.To, t) + new Vector2(0f, Mathf.Sin(t * Mathf.PI) * 0.35f);
                    v.transform.position = new Vector3(p2.x, p2.y, 0f);
                    float s = 0.07f / (white.rect.width / white.pixelsPerUnit);
                    v.transform.localScale = new Vector3(s, s, 1f);
                    v.transform.rotation = Quaternion.identity;
                }
                else if (e.Kind.StartsWith("proj:"))
                {
                    // BM muzzle flashes and impact sparks (Tools/import_projectiles.py), turned along the shot
                    string st = e.Kind.Substring(5);
                    v.sprite = ProjSprites.FrameOnce(st, t);
                    v.color = Color.white;
                    Vector2 d = e.To - e.From;
                    v.transform.position = new Vector3(e.From.x, e.From.y, 0f);
                    v.transform.localScale = Vector3.one;
                    v.transform.rotation = d.sqrMagnitude > 0.0001f ? Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f) : Quaternion.identity;
                }
                else
                {
                    v.sprite = SpriteLibrary.Frame(e.Kind.Substring(5), e.Age);
                    v.color = Color.white;
                    v.transform.position = new Vector3(e.From.x, e.From.y, 0f);
                    v.transform.localScale = Vector3.one;
                    v.transform.rotation = Quaternion.identity;
                }
            }
            for (int i = m; i < fxViews.Count; i++) fxViews[i].enabled = false;
        }

        readonly List<SpriteRenderer> fxViews = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> inflatableViews = new List<SpriteRenderer>();
        readonly Dictionary<int, Transform[]> crashViews = new Dictionary<int, Transform[]>();

        /// <summary>A crashing craft (StationSim.Crash): its hull (the look shuttle's tiles and fittings) high and big, coming
        /// down on its line and shrinking to its size, tumbling a little; its black shadow on the ground closing in.</summary>
        void RefreshCrashes()
        {
            List<int> live = new List<int>();
            foreach (Crash c in sim.Crashes)
            {
                live.Add(c.Id);
                Transform[] v;
                if (!crashViews.TryGetValue(c.Id, out v))
                {
                    v = new[] { new GameObject("Crash").transform, new GameObject("CrashShadow").transform };
                    v[0].SetParent(root, false); v[1].SetParent(root, false);
                    StationFile f = map.File;
                    Vector2 mid = c.Look.Center;
                    foreach (int i in c.Look.Cells)
                    {
                        int t = c.Look.TurfSprite(f, i);
                        if (!atlas.Valid(t)) continue;
                        Int2 cc = map.FromIndex(i);
                        Vector3 lp = new Vector3(cc.x - mid.x, cc.y - mid.y, 0f);
                        SpriteRenderer a = NewSprite(v[0], "T", lp, OrderMarkers - 2); a.sprite = atlas.GetHD(t);
                        SpriteRenderer b = NewSprite(v[1], "S", lp, OrderHigh - 1); b.sprite = a.sprite; b.color = new Color(0f, 0f, 0f, 0.45f);
                    }
                    foreach (int k in c.Look.Objects)
                    {
                        StationObject o = f.objects[k];
                        if (!atlas.Valid(o.s)) continue;
                        SpriteRenderer a = NewSprite(v[0], "O", new Vector3(o.x + o.px / 32f - mid.x, o.y + o.py / 32f - mid.y, -0.001f), OrderMarkers - 1); a.sprite = atlas.GetHD(o.s);
                    }
                    crashViews[c.Id] = v;
                }
                float h = c.Height, k01 = c.Progress;
                Vector2 pos = c.Pos;
                v[0].position = new Vector3(pos.x - 0.5f * h, pos.y - 0.5f * h + 1.5f * (1f - k01), 0f);
                v[0].localScale = new Vector3(h, h, 1f);
                v[0].localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 3f + c.Id) * 8f * (1f - k01) + k01 * 25f);
                v[1].position = new Vector3(c.Target.x - 0.5f, c.Target.y - 0.5f, 0f);
                float sh = 0.4f + 0.6f * k01;
                v[1].localScale = new Vector3(sh, sh, 1f);
                foreach (SpriteRenderer s in v[1].GetComponentsInChildren<SpriteRenderer>()) s.color = new Color(0f, 0f, 0f, 0.15f + 0.4f * k01);
            }
            List<int> gone = new List<int>();
            foreach (KeyValuePair<int, Transform[]> kv in crashViews) if (!live.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (int id in gone) { foreach (Transform t in crashViews[id]) if (t != null) Destroy(t.gameObject); crashViews.Remove(id); }
        }

        /// <summary>Inflated walls and doors (SierraBay12 inflatable.dmi): a door plays its opening and closing frames.</summary>
        void RefreshInflatables()
        {
            int n = 0;
            foreach (Inflatable f in sim.Inflatables)
            {
                if (n >= inflatableViews.Count) inflatableViews.Add(NewSprite(root, "Inflatable", Vector3.zero, OrderObjects + 1));
                SpriteRenderer v = inflatableViews[n++];
                v.enabled = FogOfWar.Visible(new Vector2(f.Cell.x + 0.5f, f.Cell.y + 0.5f));
                float age = sim.Elapsed - f.ChangedAt;
                if (!f.Door) v.sprite = SpriteLibrary.Get("fx_inflatable_wall");
                else if (age < 1f)
                {
                    Sprite[] fr = SpriteLibrary.Frames(f.Open ? "fx_inflatable_door_opening" : "fx_inflatable_door_closing");
                    v.sprite = fr[Mathf.Clamp((int)(age * fr.Length), 0, fr.Length - 1)];
                }
                else v.sprite = SpriteLibrary.Get(f.Open ? "fx_inflatable_door_open" : "fx_inflatable_door_closed");
                // a fresh one swells up into shape
                float swell = Mathf.Clamp01((sim.Elapsed - f.ChangedAt) / 0.35f);
                float k = f.Door ? 1f : 0.6f + 0.4f * (1f - (1f - swell) * (1f - swell));
                v.transform.localScale = new Vector3(k, k, 1f);
                v.transform.position = new Vector3(f.Cell.x + 0.5f - 0.5f * k, f.Cell.y + 0.5f - 0.5f * k, 0f);
                v.color = Color.Lerp(new Color(1f, 0.75f, 0.7f), Color.white, f.Health / 20f);
            }
            for (int i = n; i < inflatableViews.Count; i++) inflatableViews[i].enabled = false;
        }
        readonly List<SpriteRenderer> projViews = new List<SpriteRenderer>();

        static void Quad(Dictionary<int, Batch> batches, StationSprite r, Texture2D sheet, float x, float y, float px, float py)
        {
            Quad(batches, r, sheet, x, y, px, py, Color.white);
        }

        static readonly Color ShadowColor = new Color(0f, 0f, 0.02f, 0.32f);

        /// <summary>A soft drop shadow: the sprite again, black and see-through, a little down and to the right.</summary>
        static void Shadow(Dictionary<int, Batch> batches, StationSprite r, Texture2D sheet, float x, float y, float px, float py)
        {
            Quad(batches, r, sheet, x + 2f / 32f, y - 3f / 32f, px, py, ShadowColor);
        }

        static void Quad(Dictionary<int, Batch> batches, StationSprite r, Texture2D sheet, float x, float y, float px, float py, Color color)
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
            b.col.Add(color); b.col.Add(color); b.col.Add(color); b.col.Add(color);
        }

        static GameObject Emit(Dictionary<int, Batch> batches, string label, int cx, int cy, int order, Material[] mats, Transform parent, Material[] hd = null)
        {
            GameObject last = null;
            foreach (KeyValuePair<int, Batch> kv in batches)
            {
                Mesh mesh = new Mesh();
                mesh.SetVertices(kv.Value.v);
                mesh.SetUVs(0, kv.Value.uv);
                if (kv.Value.col.Count == kv.Value.v.Count) mesh.SetColors(kv.Value.col);
                mesh.SetTriangles(kv.Value.tri, 0);
                mesh.RecalculateBounds();
                GameObject go = new GameObject(label + "_" + cx + "_" + cy);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material[] hm = hd != null && hd.Length == hdMaterials.Length ? hd : hdMaterials;
                mr.sharedMaterial = kv.Key >= HdKey && kv.Key - HdKey < hm.Length ? hm[kv.Key - HdKey] : mats[Mathf.Min(kv.Key, mats.Length - 1)];
                mr.sortingOrder = order;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                last = go;
            }
            return last;
        }

        Transform doorsRoot;

        void BuildDoors()
        {
            Transform doors = new GameObject("Doors").transform;
            doors.SetParent(root, false);
            doorsRoot = doors;
            foreach (DoorState d in map.Doors)
            {
                // BM layers: shutters and blast doors (CLOSED_BLASTDOOR_LAYER) cover the airlock or windoor under them,
                // its status lights included
                SpriteRenderer sr = NewSprite(doors, "Door", new Vector3(d.Info.x, d.Info.y, 0f), d.ButtonOnly ? OrderDoors + 2 : OrderDoors);
                sr.sprite = atlas.GetHD(d.Info.closed);
                doorViews.Add(sr);
            }
        }

        readonly List<SpriteRenderer> beltViews = new List<SpriteRenderer>();
        readonly List<KeyValuePair<Machine, SpriteRenderer>> closetViews = new List<KeyValuePair<Machine, SpriteRenderer>>();
        readonly List<SpriteRenderer> mechViews = new List<SpriteRenderer>();

        /// <summary>Objects with a second look the sim switches: curtains (open/closed), filing cabinets (drawer out),
        /// keycard authentication devices (auth_on).</summary>
        static bool IsToggleView(Machine m) { return (m.Cls == "curtain" || m.Cls == "filing" || m.Cls == "keycard" || m.Cls == "toilet" || m.Cls == "linen_bin") && m.Info.spriteOpen >= 0; }

        WallDepth walls;
        FogOfWar fog;

        void BuildClosets()
        {
            closetViews.Clear();
            closetLamps.Clear();
            closetShadows.Clear();
            mechViews.Clear();
            closetRoot = new GameObject("Closets").transform;
            closetRoot.SetParent(root, false);
            foreach (Machine m in sim.Machines) AddClosetView(m);
        }

        Transform closetRoot;

        bool AddClosetView(Machine m)
        {
            if (m == null || (m.Cls != "closet" && !IsToggleView(m) && m.Type != AdultCatalog.Vendor)
                || m.ObjIndex < 0 || m.ObjIndex >= map.File.objects.Length) return false;
            StationObject o = map.File.objects[m.ObjIndex];
            SpriteRenderer sr = NewSprite(closetRoot, "Closet", new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f), OrderObjects + 1);
            sr.sprite = m.Type == AdultCatalog.Vendor ? AdultCatalog.Icon(m.Type) : atlas.GetHD(o.s);
            if (m.Cls == "closet" || m.Cls == "filing")
            {
                SpriteRenderer shadow = NewSprite(sr.transform, "Shadow", new Vector3(2f / 32f, -3f / 32f, 0f), OrderObjects);
                shadow.sprite = sr.sprite;
                shadow.color = ShadowColor;
                closetShadows[m] = shadow;
            }
            closetViews.Add(new KeyValuePair<Machine, SpriteRenderer>(m, sr));
            if (m.Cls == "closet" && m.Type != null && (m.Type.Contains("secure") || m.Locked))
            {
                bool crate = m.Type.StartsWith("/obj/structure/closet/crate", System.StringComparison.Ordinal);
                Vector3 anchor = crate ? CrateLampAnchor : ClosetLampAnchor;
                Vector2 lens = crate ? new Vector2(6f, 1f) : new Vector2(2f, 3f);
                SpriteRenderer lamp = NewSprite(sr.transform, "LockLamp", anchor, OrderGlow + 1);
                lamp.sprite = SpriteLibrary.Get("white");
                if (lamp.sprite != null)
                {
                    Vector3 size = lamp.sprite.bounds.size;
                    lamp.transform.localScale = new Vector3(lens.x / (32f * size.x), lens.y / (32f * size.y), 1f);
                }
                SpriteRenderer halo = NewSprite(sr.transform, "LockHalo", anchor, OrderGlow);
                halo.sprite = SpriteLibrary.Get("glow");
                if (additive != null) halo.sharedMaterial = additive;
                if (halo.sprite != null) halo.transform.localScale = Vector3.one * (0.21f / halo.sprite.bounds.size.x);
                closetLamps[m] = (lamp, halo);
            }
            return true;
        }

        // The lens covers x=19..20 and y=32..34 (top-down) in the 32×48 closet cell.
        // StationAtlas sprites pivot at the lower-left of their full cell, including transparent margins.
        public static readonly Vector3 ClosetLampAnchor = new Vector3(20f / 32f, 14.5f / 32f, 0f);
        // crates.dmi securecrater/securecrateg occupy x=18..23 and y=24 in a 32×32 cell.
        static readonly Vector3 CrateLampAnchor = new Vector3(21f / 32f, 7.5f / 32f, 0f);
        readonly Dictionary<Machine, (SpriteRenderer lamp, SpriteRenderer halo)> closetLamps =
            new Dictionary<Machine, (SpriteRenderer, SpriteRenderer)>();
        readonly Dictionary<Machine, SpriteRenderer> closetShadows = new Dictionary<Machine, SpriteRenderer>();

        ObjectAnimView objectAnims;
        SuitStorageView suitStorage;
        CanisterView canisters;
        ChargerView chargers;
        EngineBeamView engineBeams;
        DeviceNodeView deviceNodes;
        ConstructionView construction;
        CreatureView creatures;
        PlantView plants;
        MineralView minerals;
        VehicleView vehicles;

        readonly List<SpriteRenderer> draggedViews = new List<SpriteRenderer>();

        /// <summary>Loose objects being dragged: drawn at their real (continuous) position with their shadow, not baked.</summary>
        void RefreshDragged()
        {
            int n = 0;
            foreach (int k in sim.DraggedObjects)
            {
                if (k < 0 || k >= map.File.objects.Length || map.Removed[k]) continue;
                StationObject o = map.File.objects[k];
                Sprite sp = atlas.GetHD(o.s);
                if (sp == null) continue;
                if (n >= draggedViews.Count)
                {
                    SpriteRenderer sr = NewSprite(root, "Dragged", Vector3.zero, OrderObjects + 1);
                    SpriteRenderer sh = NewSprite(sr.transform, "Shadow", new Vector3(2f / 32f, -3f / 32f, 0f), OrderObjects);
                    sh.color = ShadowColor;
                    draggedViews.Add(sr);
                }
                SpriteRenderer v = draggedViews[n++];
                v.enabled = true;
                v.sprite = sp;
                v.sortingOrder = o.layer >= 4f ? OrderHigh : OrderObjects + 1;
                SpriteRenderer shadow = v.transform.GetChild(0).GetComponent<SpriteRenderer>();
                shadow.sprite = sp;
                shadow.enabled = true;
                Color paint;
                v.color = sim.ObjectPaint.TryGetValue(k, out paint) ? paint : Color.white;
                v.transform.position = new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, -0.01f);
            }
            for (int i = n; i < draggedViews.Count; i++) { draggedViews[i].enabled = false; draggedViews[i].transform.GetChild(0).GetComponent<SpriteRenderer>().enabled = false; }
        }

        void RefreshContainersAndMechs()
        {
            if (objectAnims != null) objectAnims.Refresh(Time.deltaTime);
            if (suitStorage != null) suitStorage.Refresh();
            if (canisters != null) canisters.Refresh();
            if (chargers != null) chargers.Refresh();
            if (engineBeams != null) engineBeams.Refresh();
            if (deviceNodes != null) deviceNodes.Refresh();
            if (construction != null) construction.Refresh();
            if (creatures != null) creatures.Refresh();
            if (med != null) med.Refresh();
            if (plants != null) plants.Refresh();
            if (minerals != null) minerals.Refresh();
            if (vehicles != null) vehicles.Refresh();
            foreach (KeyValuePair<Machine, SpriteRenderer> kv in closetViews)
            {
                Machine m = kv.Key;
                StationObject o = map.File.objects[m.ObjIndex];
                // While the door swings (BM animate_door) only the body is drawn, the moving door is the overlay:
                // the open or closed door must not show at the same time.
                bool swinging = objectAnims != null && objectAnims.ClosetSwinging(m);
                int s = swinging && m.Info.spriteBody >= 0 ? m.Info.spriteBody : m.Opened && m.Info.spriteOpen >= 0 ? m.Info.spriteOpen : o.s;
                Sprite sp = m.Type == AdultCatalog.Vendor ? AdultCatalog.Icon(m.Type) : atlas.GetHD(s);
                if (kv.Value.sprite != sp) kv.Value.sprite = sp;
                bool visible = !map.Removed[m.ObjIndex] && !map.Away(o.x, o.y);
                kv.Value.enabled = visible;
                if (closetShadows.TryGetValue(m, out SpriteRenderer shadow))
                {
                    shadow.sprite = sp;
                    shadow.enabled = visible;
                }
                if (closetLamps.TryGetValue(m, out var lights))
                {
                    bool lit = visible && !m.Opened && !swinging && !m.Broken;
                    lights.lamp.enabled = lit;
                    lights.halo.enabled = lit;
                    Color color = m.Locked ? new Color(1f, 0.24f, 0.15f) : new Color(0.26f, 1f, 0.44f);
                    lights.lamp.color = color;
                    color.a = 0.32f;
                    lights.halo.color = color;
                }
                Vector3 want = new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f);   // dragged closets slide to their new tile
                if (m.Type == AdultCatalog.Vendor) want += new Vector3(0.5f, 0.5f, 0f);
                // glide at the puller's pace: faster the further behind, so it never stops and jumps
                float lag = Vector3.Distance(kv.Value.transform.position, want);
                kv.Value.transform.position = lag > 2.5f ? want : Vector3.MoveTowards(kv.Value.transform.position, want, Time.deltaTime * Mathf.Max(4.5f, lag * 9f));
            }
            // Parked mechs: the item is a whole APLU, not its chassis part.
            int n = 0;
            Sprite[] body = CharacterSprites.Body("mech_ripley_empty");
            foreach (ItemEntity e in sim.Items)
            {
                if (e.Def.kind != "mech" || e.Holder != null || e.Container != null || body == null) continue;
                if (n >= mechViews.Count) mechViews.Add(NewSprite(root, "Mech", Vector3.zero, OrderPawns - 1));
                mechViews[n].sprite = body[0];
                mechViews[n].transform.localScale = new Vector3(CharacterSprites.MechScale, CharacterSprites.MechScale, 1f);
                mechViews[n].transform.position = new Vector3(e.Pos.x, e.Pos.y, e.Pos.y * 0.01f);
                mechViews[n].enabled = true;
                n++;
            }
            for (int i = n; i < mechViews.Count; i++) mechViews[i].enabled = false;
        }

        readonly HashSet<ItemEntity> moving = new HashSet<ItemEntity>();
        ItemMotionView itemMotion;
        AmbientFxView ambient;
        WildlifeView wildlife;
        BsMinerView bsMinerView;
        FloorLiquidView floorLiquids;
        MoldView moldView;
        ShieldView shieldView;
        FootprintView footprints;
        JukeboxView jukeboxView;
        LiquidView liquids;
        PipeGasView pipeGas;
        LevelMaskView levelMask;
        readonly Dictionary<int, Color> pipeGasColor = new Dictionary<int, Color>();
        readonly Dictionary<int, float> pipeGasSpeed = new Dictionary<int, float>();
        List<int> monitorObjects;   // computer consoles: their screens give a weak light
        MeteorView meteors;
        ContainerView containers;
        MedView med;
        PowerView power;
        ShuttleView shuttleView;
        AreaOverlay areaOverlay;

        void RebuildItemChunk(int c)
        {
            GameObject old;
            if (itemChunks.TryGetValue(c, out old) && old != null) Destroy(old);
            itemChunks.Remove(c);
            int cx = c % ChunksX, cy = c / ChunksX;
            Dictionary<int, Batch> batch = new Dictionary<int, Batch>();
            ContentDB db = ContentDB.Instance;
            if (db.ItemSheet(0) == null) return;
            for (int y = cy * Chunk; y < (cy + 1) * Chunk; y++)
                for (int x = cx * Chunk; x < (cx + 1) * Chunk; x++)
                {
                    List<ItemEntity> l = sim.ItemsAt(new Int2(x, y));
                    if (l == null) continue;
                    moving.Clear();
                    foreach (ItemEntity e in l) if (e.Def.kind != "mech" && itemMotion != null && itemMotion.Track(e)) moving.Add(e);   // drawn by ItemMotionView meanwhile
                    foreach (ItemEntity e in l)
                    {
                        if (e.Def.kind == "mech" || moving.Contains(e)) continue;
                        StationSprite r = db.ItemRect(e);
                        if (r != null && db.ItemSheet(r.sheet) != null) Quad(batch, r, db.ItemSheet(r.sheet), e.Pos.x - r.w / 64f + 1.5f / 32f, e.Pos.y - r.h / 64f - 2f / 32f, 0f, 0f, new Color(0f, 0f, 0.02f, 0.3f));
                    }
                    foreach (ItemEntity e in l)
                    {
                        if (e.Def.kind == "mech" || moving.Contains(e)) continue;   // mechs: drawn whole by RefreshContainersAndMechs
                        if (!e.On && ContentDB.Animated(e.Def)) continue;            // animated: RefreshAnimatedItems, frame by frame
                        StationSprite r = db.ItemRect(e);
                        if (r == null || db.ItemSheet(r.sheet) == null) continue;
                        if (e.Tinted) Quad(batch, r, db.ItemSheet(r.sheet), e.Pos.x - r.w / 64f, e.Pos.y - r.h / 64f, 0f, 0f, e.Tint);   // painted (Color Mate)
                        else Quad(batch, r, db.ItemSheet(r.sheet), e.Pos.x - r.w / 64f, e.Pos.y - r.h / 64f, 0f, 0f);
                    }
                }
            if (batch.Count == 0) return;
            // a holder per chunk, so every sheet's mesh goes away together on the next rebuild
            GameObject go = new GameObject("ItemChunk_" + cx + "_" + cy);
            go.transform.SetParent(root, false);
            Emit(batch, "Items", cx, cy, OrderItems, itemMaterials, go.transform);
            itemChunks[c] = go;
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

        readonly List<SpriteRenderer> cones = new List<SpriteRenderer>();
        static Sprite beamSprite;

        /// <summary>A soft fan of light, 1 × 1 unit, pivot at its top centre, opening downward: dust-lit air under a lamp.</summary>
        static Sprite BeamSprite()
        {
            if (beamSprite != null) return beamSprite;
            const int S = 128;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S - 0.5f, v = 1f - (y + 0.5f) / S;   // v: 0 at the lamp, 1 at the far end
                    float width = 0.08f + v * 0.42f;
                    float across = Mathf.Clamp01(1f - Mathf.Abs(u) / width);
                    float a = across * across * Mathf.Pow(1f - v, 1.6f) * Mathf.SmoothStep(0f, 1f, v * 6f);
                    px[y * S + x] = new Color(1f, 1f, 1f, a);
                }
            t.SetPixels(px);
            t.Apply(false);
            beamSprite = Sprite.Create(t, new Rect(0, 0, S, S), new Vector2(0.5f, 1f), S);
            return beamSprite;
        }

        void BuildLighting()
        {
            cones.Clear();
            int w = map.Width, h = map.Height, n = w * h;
            lr = new float[n]; lg = new float[n]; lb = new float[n];
            stamp = new int[n];
            queue = new int[n];
            opaque = new bool[n];
            HashSet<int> windows = new HashSet<int>();
            foreach (StationObject o in map.File.objects) if (o.kind == "window" || o.kind == "grille") windows.Add(o.x + o.y * w);
            for (int i = 0; i < n; i++) opaque[i] = map.File.turfKind[i] == StationFile.TurfWall && !windows.Contains(i);

            lightTex = new Texture2D(w * 2, h * 2, TextureFormat.RGBA32, false);   // 2 x 2 texels a tile: a wall's two faces get their own light, the blur stops at a quarter tile
            lightTex.filterMode = FilterMode.Bilinear;
            Shader.SetGlobalTexture("_SF_LightMap", lightTex);   // floors and structures read it for reflections (SurfaceDetail)
            Shader.SetGlobalVector("_SF_MapSize", new Vector4(w, h, 0f, 0f));
            lightTex.wrapMode = TextureWrapMode.Clamp;
            lightPx = new Color32[n * 4];
            if (lightMaterial != null)
            {
                lightMaterial.mainTexture = lightTex;
                SpriteRenderer lsr = NewSprite(root, "LightMap", Vector3.zero, OrderLight);
                lightSprite = Sprite.Create(lightTex, new Rect(0, 0, w * 2, h * 2), Vector2.zero, 2f, 0, SpriteMeshType.FullRect);
                lsr.sprite = lightSprite;
                lsr.sharedMaterial = lightMaterial;
            }
            gasTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            gasTex.filterMode = FilterMode.Bilinear;
            gasTex.wrapMode = TextureWrapMode.Clamp;
            gasPx = new Color32[n];
            SpriteRenderer gsr = NewSprite(root, "GasMap", Vector3.zero, OrderGas);
            gasSprite = Sprite.Create(gasTex, new Rect(0, 0, w, h), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
            gsr.sprite = gasSprite;
            Shader atmosphere = Resources.Load<Shader>("Shaders/Atmosphere");
            if (atmosphere != null && atmosphere.isSupported)
            {
                gasMaterial = new Material(atmosphere);
                gasMaterial.hideFlags = HideFlags.HideAndDontSave;
                gsr.sharedMaterial = gasMaterial;
            }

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
                Color c = PostFX.Mood ? LampColor(l) : ParseColor(l.Info.color);
                c.a = l.Info.fixture ? 0.15f : 0.1f;
                g.color = c;
                glows.Add(g);
                // a beam of light from a wall lamp into the room (BM fixtures sit on the wall they face away from)
                SpriteRenderer cone = null;
                if (l.Info.fixture && PostFX.Mood)
                {
                    int d = l.Info.dir;
                    Vector2 wall = d == 1 ? new Vector2(0f, 0.45f) : d == 2 ? new Vector2(0f, -0.45f) : d == 4 ? new Vector2(0.45f, 0f) : d == 8 ? new Vector2(-0.45f, 0f) : new Vector2(0f, 0.45f);
                    cone = NewSprite(gl, "Beam", new Vector3(l.Info.x + 0.5f + wall.x, l.Info.y + 0.5f + wall.y, 0f), OrderGlow);
                    cone.sprite = BeamSprite();
                    cone.sharedMaterial = additive;
                    float len = Mathf.Clamp(l.Info.range * 0.75f, 2.5f, 6f);
                    cone.transform.localScale = new Vector3(len * 0.9f, len, 1f);
                    cone.transform.rotation = Quaternion.Euler(0f, 0f, d == 2 ? 180f : d == 4 ? -90f : d == 8 ? 90f : 0f);
                    Color cc = LampColor(l);
                    cc.a = 0.075f * Mathf.Clamp(l.Info.power, 0.6f, 1.4f);
                    cone.color = cc;
                }
                cones.Add(cone);
            }
            RecomputeLights();
        }

        /// <summary>The station's lamps give a warm white (their BM tint kept a little); coloured lamps stay coloured.</summary>
        static Color LampColor(LightSource l)
        {
            Color c = ParseColor(l.Info.color);
            if (!PostFX.Mood) return c;
            float sat = Mathf.Max(c.r, Mathf.Max(c.g, c.b)) - Mathf.Min(c.r, Mathf.Min(c.g, c.b));
            // incandescent: a soft yellow-orange, easy on the eyes; painted lamps (spraycan) keep their own colour
            if (l.Painted) return c;
            Color warm = new Color(1f, 0.7f, 0.4f);
            return sat < 0.35f ? Color.Lerp(c, warm, 0.95f) : Color.Lerp(c, warm, 0.3f);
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
            BuildDoorShade();
            {
                int sig = 17;
                foreach (DoorState d in map.Doors) if (!d.Gone && !d.Open && !d.Info.windoor) sig = sig * 31 + d.Info.x + d.Info.y * map.Width;
                doorShadeSig = sig;
            }
            for (int i = 0; i < n; i++)
            {
                bool spaceTile = f.turfKind[i] == StationFile.TurfSpace && !sim.Atmos.IsBlocked(i);
                // light comes from the lamps: a room with no working tube is dark (a faint blue so shapes still read
                // up close); the lowest quality keeps the old flat ambient for weak machines
                float amb = spaceTile ? 1f : LightQuality == 1 ? 0.42f : 0.05f;
                lr[i] = lg[i] = lb[i] = amb;
                if (!spaceTile && LightQuality >= 2) { lr[i] = 0.035f; lg[i] = 0.045f; lb[i] = 0.075f; }
                if (!spaceTile && sim.IsOutdoor(i)) { Color sky = sim.SkyAt(i); lr[i] = Mathf.Max(lr[i], sky.r); lg[i] = Mathf.Max(lg[i], sky.g); lb[i] = Mathf.Max(lb[i], sky.b); }   // open ground: the sky's light (StationSim.DayNight)
            }
            int fireLights = 0;
            // lava is a light source: each lava tile glows, and along its edge the glow reaches the ground around
            // (molten rock near 1100 °C: a deep orange; soft, about half a lamp)
            int lavaSpread = 0;
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    Int2 lc = new Int2(x, y);
                    if (!sim.IsLava(lc)) continue;
                    int li = x + y * w;
                    lr[li] = Mathf.Max(lr[li], 0.62f); lg[li] = Mathf.Max(lg[li], 0.5f); lb[li] = Mathf.Max(lb[li], 0.42f);   // the lava sprite at its own brightness, warm: not doubled by the light map
                    bool edge = !sim.IsLava(new Int2(x + 1, y)) || !sim.IsLava(new Int2(x - 1, y)) || !sim.IsLava(new Int2(x, y + 1)) || !sim.IsLava(new Int2(x, y - 1));
                    if (edge && lavaSpread++ < 2500 && (x + y) % 2 == 0) Spread(x, y, 3.2f, new Color(1f, 0.42f, 0.12f), 0.42f);
                }
            // computer screens: a faint cold glow on the desk in front of them while their area has power
            if (monitorObjects == null)
            {
                monitorObjects = new List<int>();
                for (int k = 0; k < f.objects.Length; k++) if (f.objects[k].kind == "computer") monitorObjects.Add(k);
            }
            foreach (int k in monitorObjects)
            {
                if (map.Removed[k]) continue;
                StationObject o = f.objects[k];
                if (!map.InBounds(o.x, o.y) || !sim.AreaPowered(f.area[o.x + o.y * w])) continue;
                // the screen throws its cold light forward, the way it faces, and stops at walls: in a dark room the
                // consoles are pools of blue on the floor before them
                Vector2 face = o.dir == 1 ? Vector2.up : o.dir == 4 ? Vector2.right : o.dir == 8 ? Vector2.left : Vector2.down;
                SpreadCone(o.x, o.y, face, 3.6f, new Color(0.42f, 0.78f, 1f), 0.34f);
            }
            for (int k = 0; k < sim.Lights.Count; k++)
            {
                LightSource l = sim.Lights[k];
                bool powered = sim.LightPowered(l.Area);
                bool gone = map.Away(l.Info.x, l.Info.y);   // a lamp of a shuttle that is away
                bool on = l.On && powered && !gone;   // no tube, a broken one or no power: no light
                if (k < glows.Count) glows[k].enabled = on && Bloom;
                if (k < cones.Count && cones[k] != null) cones[k].enabled = on && Bloom;
                if (on) Spread(l.Info.x, l.Info.y, (l.Info.fixture ? l.Info.range * 0.85f : Mathf.Max(1.5f, l.Info.range)) * (LightQuality >= 3 ? 1.1f : 1f), LampColor(l), (l.Info.fixture ? 1.05f * l.Info.power : 0.55f) * (LightQuality >= 3 ? 0.85f : 1f) * (PostFX.Mood ? 1.12f : 1f));
                else if (!gone && !powered && l.On && l.Info.fixture && (l.Info.x + l.Info.y) % 3 == 0) Spread(l.Info.x, l.Info.y, 3f, new Color(1f, 0.15f, 0.12f), 0.45f);   // BM emergency lights need their tube
            }
            // Sierra-style: every lit screen and status lamp throws a little light of its own colour around it
            for (int g = 0; g < machGlows.Count; g++)
            {
                Machine gm = machGlowMach[g];
                bool lit = gm != null ? !gm.Broken && (gm.Cls == "apc" || !sim.MachineUnpowered(gm)) : machGlowObj[g] >= 0 && !map.Removed[machGlowObj[g]] && sim.AreaPowered(map.File.area[map.File.objects[machGlowObj[g]].x + map.File.objects[machGlowObj[g]].y * map.Width]);
                if (!lit) continue;
                Vector3 gp = machGlows[g].transform.position;
                Spread(Mathf.FloorToInt(gp.x), Mathf.FloorToInt(gp.y), gm != null && gm.Cls == "apc" ? 1.4f : 2.1f, machGlowColor[g], gm != null && gm.Cls == "apc" ? 0.16f : 0.24f);
            }
            for (int i = 0; i < n; i++)
            {
                if (sim.Atmos.Fire[i] > 0f) { lr[i] += 0.5f; lg[i] += 0.25f; lb[i] += 0.05f; if (fireLights++ < 160) Spread(i % w, i / w, 3.5f, new Color(1f, 0.55f, 0.2f), 0.7f); }
            }
            if (LightQuality >= 3) BounceLight(w, h);
            if (sr == null || sr.Length != n) { sr = new float[n]; sg = new float[n]; sb = new float[n]; }
            System.Array.Copy(lr, sr, n); System.Array.Copy(lg, sg, n); System.Array.Copy(lb, sb, n);
            for (int i = 0; i < n; i++) WriteTile(i);
            if (!LightingEnabled || LightQuality == 0) for (int i = 0; i < n * 4; i++) lightPx[i] = new Color32(128, 128, 128, 255);
            lightTex.SetPixels32(lightPx);
            lightTex.Apply(false);
            dynRects.Clear();   // the whole map was rewritten: the carried lights go on again from scratch
            dynDirty = true;
            UpdateDynamicLights();
        }

        /// <summary>The tile's 2 x 2 texels: a floor is one colour; a wall shows its south face lit by what reaches it and
        /// its north half by the room behind it (no light passes from one side to the other).</summary>
        /// <summary>One look for every player, no slider: the lit world a touch under full (lamps warm, shadows deep).</summary>
        const float Brightness = 0.82f;

        void WriteTile(int i)
        {
            int w = map.Width, x = i % w, y = i / w, W2 = w * 2;
            Color32 c = ToneTile(i);
            if (!Mathf.Approximately(Brightness, 1f)) c = new Color32((byte)Mathf.Min(255f, c.r * Brightness), (byte)Mathf.Min(255f, c.g * Brightness), (byte)Mathf.Min(255f, c.b * Brightness), 255);   // the player's world brightness (settings)
            Color32 north = c;
            if (opaque[i])
            {
                int up = i + w;
                north = y < map.Height - 1 && !opaque[up] ? Scale(ToneTile(up), 0.8f) : c;
            }
            int b = x * 2 + y * 2 * W2;
            lightPx[b] = c; lightPx[b + 1] = c;
            lightPx[b + W2] = north; lightPx[b + W2 + 1] = north;
        }

        static Color32 Scale(Color32 c, float k) { return new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), 255); }

        /// <summary>The light map pixel of one tile from the summed light: a wall takes what reached its face (or a little of
        /// the open floor before it), floors darken in the corners (ambient occlusion), then the tone curve.</summary>
        Color32 ToneTile(int i)
        {
            int w = map.Width, h = map.Height;
            {
                float r = lr[i], g = lg[i], b = lb[i];
                if (opaque[i])
                {
                    // the visible (south) face: the light that reached the wall itself, or a little of the floor before it
                    int y = i / w;
                    if (y > 0 && !opaque[i - w]) { r = Mathf.Max(r, lr[i - w] * 0.85f); g = Mathf.Max(g, lg[i - w] * 0.85f); b = Mathf.Max(b, lb[i - w] * 0.85f); }
                }
                if (!opaque[i] && map.File.turfKind[i] == StationFile.TurfFloor)
                {
                    int x2 = i % w, y2 = i / w, walls = 0;
                    if (x2 > 0 && opaque[i - 1]) walls++;
                    if (x2 < w - 1 && opaque[i + 1]) walls++;
                    if (y2 > 0 && opaque[i - w]) walls++;
                    if (y2 < h - 1 && opaque[i + w]) walls += 2;   // the wall above casts the deepest shade
                    float ao = LightQuality <= 1 ? 1f : 1f - Mathf.Min(LightQuality >= 3 ? 0.4f : 0.3f, walls * (LightQuality >= 3 ? 0.09f : 0.07f));
                    if (PostFX.Mood && LightQuality >= 2)
                    {
                        // deeper corners, and the shade under a wall goes blue rather than grey
                        ao = 1f - Mathf.Min(0.55f, walls * 0.13f);
                        r *= ao * ao; g *= ao * Mathf.Lerp(1f, ao, 0.5f); b *= Mathf.Lerp(1f, ao, 0.45f);
                    }
                    else { r *= ao; g *= ao; b *= ao; }
                }
                return new Color32((byte)(ToneLight(r) * 127f), (byte)(ToneLight(g) * 127f), (byte)(ToneLight(b) * 127f), 255);
            }
        }

        // ------------------------------------------------------------ carried and loose lights (flashlights, lamps, flares)

        struct DynLight { public Vector2 At; public float Radius, Power; public Color Color; }
        struct Flashing { public Vector2 At; public float Radius, Power, Start, Life; public Color Color; }
        readonly List<Flashing> flashes = new List<Flashing>();
        VfxView vfx;

        /// <summary>A short burst of light on the tiles (walls stop it): an explosion, a muzzle flash, a flame.</summary>
        public void Flash(Vector2 at, float radius, Color color, float life, float power)
        {
            if (flashes.Count > 24) flashes.RemoveAt(0);
            flashes.Add(new Flashing { At = at, Radius = Mathf.Min(radius, 16f), Color = color, Start = Time.time, Life = Mathf.Max(0.03f, life), Power = power });
        }
        struct DynRect { public int xMin, yMin, width, height; public int xMax { get { return xMin + width; } } public int yMax { get { return yMin + height; } } }
        readonly List<DynLight> dynLights = new List<DynLight>();
        readonly List<DynRect> dynRects = new List<DynRect>();
        float[] sr, sg, sb;   // the lamps' light before tone (the base the carried lights are added to)
        bool dynDirty;
        string dynKey = "";

        /// <summary>Carried lights light the tiles themselves (walls stop them, like the lamps' light), not only a
        /// haze over the screen: the tiles around them are re-lit each time they move. Soft round falloff, a warm
        /// white at about a lamp's strength in the middle, so the dark around stays dark and nothing burns out.</summary>
        void UpdateDynamicLights()
        {
            if (sr == null || lightTex == null || !LightingEnabled || LightQuality == 0) return;
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            foreach (DynLight d in dynLights) key.Append(Mathf.RoundToInt(d.At.x * 4f)).Append(',').Append(Mathf.RoundToInt(d.At.y * 4f)).Append(',').Append(d.Radius).Append(';');
            string k = key.ToString();
            if (!dynDirty && k == dynKey) return;
            dynDirty = false;
            dynKey = k;
            int w = map.Width, h = map.Height;
            List<DynRect> rects = new List<DynRect>(dynRects);
            dynRects.Clear();
            foreach (DynLight d in dynLights)
            {
                int pad = Mathf.CeilToInt(d.Radius) + 2;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(d.At.x) - pad, 0, w - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(d.At.y) - pad, 0, h - 1);
                int x1 = Mathf.Clamp(Mathf.FloorToInt(d.At.x) + pad, 0, w - 1), y1 = Mathf.Clamp(Mathf.FloorToInt(d.At.y) + pad, 0, h - 1);
                DynRect r = new DynRect { xMin = x0, yMin = y0, width = x1 - x0 + 1, height = y1 - y0 + 1 };
                dynRects.Add(r);
                rects.Add(r);
            }
            // back to the lamps' light where carried light was or will be, then the carried lights on top
            foreach (DynRect r in rects)
                for (int y = r.yMin; y < r.yMax; y++)
                    for (int x = r.xMin; x < r.xMax; x++) { int i = x + y * w; lr[i] = sr[i]; lg[i] = sg[i]; lb[i] = sb[i]; }
            foreach (DynLight d in dynLights) SpreadSoft(d.At, d.Radius, d.Color, d.Power);
            foreach (DynRect r in rects)
            {
                int bw = r.width * 2, bh = r.height * 2;
                Color32[] block = new Color32[bw * bh];
                for (int y = r.yMin; y < r.yMax; y++)
                    for (int x = r.xMin; x < r.xMax; x++)
                    {
                        int i = x + y * w;
                        WriteTile(i);
                        for (int q = 0; q < 4; q++)
                        {
                            int px = (x - r.xMin) * 2 + (q & 1), py = (y - r.yMin) * 2 + (q >> 1);
                            block[px + py * bw] = lightPx[(x * 2 + (q & 1)) + (y * 2 + (q >> 1)) * w * 2];
                        }
                    }
                lightTex.SetPixels32(r.xMin * 2, r.yMin * 2, bw, bh, block);
            }
            if (rects.Count > 0) lightTex.Apply(false);
        }

        /// <summary>Like Spread, from a point anywhere in a tile: a soft round pool (smooth to the edge, no hard rim).</summary>
        void SpreadSoft(Vector2 at, float radius, Color color, float power)
        {
            int w = map.Width, h = map.Height;
            int sx = Mathf.FloorToInt(at.x), sy = Mathf.FloorToInt(at.y);
            if (!map.InBounds(sx, sy)) return;
            int rr = Mathf.CeilToInt(radius);
            for (int y = Mathf.Max(0, sy - rr); y <= Mathf.Min(h - 1, sy + rr); y++)
                for (int x = Mathf.Max(0, sx - rr); x <= Mathf.Min(w - 1, sx + rr); x++)
                {
                    float dx = x + 0.5f - at.x, dy = y + 0.5f - at.y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d >= radius || !Lit(at.x, at.y, x, y)) continue;
                    float t = Mathf.Clamp01(d / radius);
                    float f = (1f - t * t) * (1f - t * t) * power;   // a smooth bell: full in the middle, fading to nothing at the edge
                    int i = x + y * w;
                    lr[i] += color.r * f; lg[i] += color.g * f; lb[i] += color.b * f;
                }
        }

        /// <summary>Soft shoulder for the summed light: up to 0.8 as is (dark rooms stay dark, one lamp is neutral), above it
        /// overlapping lamps, bounce and fire approach 1.25 (× 2.5 at most on screen) instead of burning out.</summary>
        static float ToneLight(float v)
        {
            // a lamp lights its room to about natural brightness; overlapping lamps only ease up to ×1.8, so a white
            // table under a lamp is bright, not a burnt-out flash
            if (v <= 0.6f) return Mathf.Max(0f, v);
            return 0.6f + 0.3f * (1f - Mathf.Exp(-(v - 0.6f) / 0.45f));
        }

        float[] br, bg, bb;

        /// <summary>One pass of light bouncing off floors and walls: each open tile takes a share of its neighbours' light.</summary>
        void BounceLight(int w, int h)
        {
            int n = w * h;
            if (br == null || br.Length != n) { br = new float[n]; bg = new float[n]; bb = new float[n]; }
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = x + y * w;
                    if (opaque[i]) { br[i] = lr[i]; bg[i] = lg[i]; bb[i] = lb[i]; continue; }
                    float sr = 0f, sg = 0f, sb = 0f;
                    int[] nb = { i - 1, i + 1, i - w, i + w };
                    foreach (int j in nb) { if (opaque[j]) continue; sr += lr[j]; sg += lg[j]; sb += lb[j]; }   // a wall lit on its far side gives nothing to this one
                    br[i] = Mathf.Max(lr[i], lr[i] * 0.7f + sr * 0.1f);
                    bg[i] = Mathf.Max(lg[i], lg[i] * 0.7f + sg * 0.1f);
                    bb[i] = Mathf.Max(lb[i], lb[i] * 0.7f + sb * 0.1f);
                }
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++) { int i = x + y * w; lr[i] = br[i]; lg[i] = bg[i]; lb[i] = bb[i]; }
        }

        /// <summary>Light from a tile to every tile it can see within its radius (a ray to the tile's middle that no wall,
        /// closed door or wall corner stops), with distance falloff. Walls are lit only on the face that looks at the light
        /// (the south face the 3/4 view shows, or a side face from the same row): a lamp behind a wall leaves it dark.</summary>
        void Spread(int sx, int sy, float radius, Color color, float power)
        {
            if (!map.InBounds(sx, sy)) return;
            LitEntry e = LitFor(sx, sy, radius, 0, Vector2.zero);
            for (int k = 0; k < e.Idx.Length; k++)
            {
                int i = e.Idx[k];
                float f = e.F[k] * power;
                lr[i] += color.r * f; lg[i] += color.g * f; lb[i] += color.b * f;
            }
        }

        /// <summary>What a light at a tile reaches (by line of sight) and how strongly, worked out once and kept: the
        /// lamps relight every few seconds and on every door, and the rays are the costly part. A wall or a door
        /// changing drops the entries whose reach covers it (InvalidateLight).</summary>
        class LitEntry { public int X0, Y0, X1, Y1; public int[] Idx; public float[] F; }
        readonly Dictionary<long, LitEntry> litCache = new Dictionary<long, LitEntry>();
        bool litMood;

        LitEntry LitFor(int sx, int sy, float radius, int coneDir, Vector2 face)
        {
            if (litMood != PostFX.Mood) { litCache.Clear(); litMood = PostFX.Mood; }
            long key = ((long)sx << 36) | ((long)sy << 16) | ((long)Mathf.RoundToInt(radius * 16f) << 4) | (long)coneDir;
            LitEntry e;
            if (litCache.TryGetValue(key, out e)) return e;
            int w = map.Width, h = map.Height, rr = Mathf.CeilToInt(radius);
            List<int> idx = new List<int>();
            List<float> fs = new List<float>();
            e = new LitEntry { X0 = Mathf.Max(0, sx - rr), Y0 = Mathf.Max(0, sy - rr), X1 = Mathf.Min(w - 1, sx + rr), Y1 = Mathf.Min(h - 1, sy + rr) };
            for (int y = e.Y0; y <= e.Y1; y++)
                for (int x = e.X0; x <= e.X1; x++)
                {
                    float dx = x - sx, dy = y - sy, d2 = dx * dx + dy * dy;
                    if (d2 >= radius * radius) continue;
                    float along = 1f;
                    if (coneDir != 0)
                    {
                        along = d2 > 0f ? (dx * face.x + dy * face.y) / Mathf.Sqrt(d2) : 1f;
                        if (along < -0.1f) continue;
                    }
                    if (!Lit(sx + 0.5f, sy + 0.5f, x, y)) continue;
                    float f = 1f - Mathf.Sqrt(d2) / radius;
                    if (coneDir != 0) f = f * f * Mathf.Clamp01(0.35f + along * 0.65f);
                    else f = PostFX.Mood ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(f * 1.6f)) * (0.75f + 0.25f * f) : f * f;
                    idx.Add(x + y * w);
                    fs.Add(f);
                }
            e.Idx = idx.ToArray();
            e.F = fs.ToArray();
            litCache[key] = e;
            return e;
        }

        /// <summary>A wall or a door at this tile changed: the lights that could reach it are worked out again.</summary>
        void InvalidateLight(int x, int y)
        {
            List<long> drop = null;
            foreach (KeyValuePair<long, LitEntry> kv in litCache)
                if (x >= kv.Value.X0 && x <= kv.Value.X1 && y >= kv.Value.Y0 && y <= kv.Value.Y1) { if (drop == null) drop = new List<long>(); drop.Add(kv.Key); }
            if (drop != null) foreach (long k in drop) litCache.Remove(k);
        }

        /// <summary>Like Spread, but brightest along a facing and gone behind it (a screen, a lamp's beam).</summary>
        void SpreadCone(int sx, int sy, Vector2 face, float radius, Color color, float power)
        {
            if (!map.InBounds(sx, sy)) return;
            int dir = face.y > 0.5f ? 1 : face.y < -0.5f ? 2 : face.x > 0.5f ? 4 : 8;
            LitEntry e = LitFor(sx, sy, radius, dir, face);
            for (int k = 0; k < e.Idx.Length; k++)
            {
                int i = e.Idx[k];
                float f = e.F[k] * power;
                lr[i] += color.r * f; lg[i] += color.g * f; lb[i] += color.b * f;
            }
        }

        /// <summary>Whether light from a point reaches tile (tx, ty): nothing blocks the ray on the way, and a wall only
        /// takes it on a face turned to the light.</summary>
        bool Lit(float ax, float ay, int tx, int ty)
        {
            int w = map.Width;
            int sx = Mathf.FloorToInt(ax), sy = Mathf.FloorToInt(ay);
            if (tx == sx && ty == sy) return true;
            if (BlocksLight(tx + ty * w) && ty < sy) return false;   // a wall south of the light shows it only its top
            // walk the ray tile by tile (Amanatides-Woo), the target tile excluded
            float bx = tx + 0.5f, by = ty + 0.5f;
            float dx = bx - ax, dy = by - ay;
            int x = sx, y = sy;
            int stepX = dx > 0 ? 1 : -1, stepY = dy > 0 ? 1 : -1;
            float tdx = Mathf.Abs(dx) > 1e-6f ? Mathf.Abs(1f / dx) : 1e9f, tdy = Mathf.Abs(dy) > 1e-6f ? Mathf.Abs(1f / dy) : 1e9f;
            float tmx = Mathf.Abs(dx) > 1e-6f ? ((dx > 0 ? (x + 1 - ax) : (ax - x)) * tdx) : 1e9f;
            float tmy = Mathf.Abs(dy) > 1e-6f ? ((dy > 0 ? (y + 1 - ay) : (ay - y)) * tdy) : 1e9f;
            for (int guard = 0; guard < 64; guard++)
            {
                if (Mathf.Abs(tmx - tmy) < 1e-4f)
                {
                    // through a corner: two walls meeting diagonally close it
                    if (BlocksLight((x + stepX) + y * w) && BlocksLight(x + (y + stepY) * w)) return false;
                    x += stepX; y += stepY; tmx += tdx; tmy += tdy;
                }
                else if (tmx < tmy) { x += stepX; tmx += tdx; }
                else { y += stepY; tmy += tdy; }
                if (x == tx && y == ty) return true;
                if (!map.InBounds(x, y) || BlocksLight(x + y * w)) return false;
            }
            return false;
        }

        /// <summary>A wall, or a closed door that is not glass (airlocks, shutters, wooden doors): from the table built
        /// when the lights are recomputed.</summary>
        bool BlocksLight(int i) { return opaque[i] || (doorShade != null && doorShade[i]); }

        bool[] doorShade;
        int doorShadeSig = -1;
        float doorRelightAt;

        /// <summary>The closed solid doors as a table, and a signature of them (a door opening relights the rooms).</summary>
        int BuildDoorShade()
        {
            int n = map.Width * map.Height, sig = 17;
            List<int> wasShut = new List<int>();
            if (doorShade == null || doorShade.Length != n) doorShade = new bool[n];
            else
            {
                foreach (DoorState d in map.Doors) { int di = d.Info.x + d.Info.y * map.Width; if (di >= 0 && di < n && doorShade[di]) wasShut.Add(di); }
                System.Array.Clear(doorShade, 0, n);
            }
            foreach (DoorState d in map.Doors)
            {
                if (d.Gone || d.Open || d.Info.windoor) continue;
                string t = (d.Info.type ?? "") + " " + (d.Info.name ?? "");
                if (t.Contains("glass") || t.Contains("transparent")) continue;
                int i = d.Info.x + d.Info.y * map.Width;
                if (i < 0 || i >= n) continue;
                doorShade[i] = true;
                sig = sig * 31 + i;
            }
            // a door that opened or shut: the lights around it see differently now
            foreach (int di in wasShut) if (!doorShade[di]) InvalidateLight(di % map.Width, di / map.Width);
            foreach (DoorState d in map.Doors)
            {
                int di = d.Info.x + d.Info.y * map.Width;
                if (di >= 0 && di < n && doorShade[di] && !wasShut.Contains(di)) InvalidateLight(d.Info.x, d.Info.y);
            }
            return sig;
        }

        /// <summary>A door that opened or closed changes what the lamps reach: relight, at most twice a second.</summary>
        void CheckDoorShade()
        {
            if (opaque == null || Time.time < doorRelightAt) return;
            int sig = 17;
            foreach (DoorState d in map.Doors) if (!d.Gone && !d.Open && !d.Info.windoor) sig = sig * 31 + d.Info.x + d.Info.y * map.Width;
            if (sig == doorShadeSig) return;
            doorRelightAt = Time.time + 0.5f;
            RecomputeLights();
        }

        static readonly int[] VisibleGases = { AtmosGrid.GPlasma, AtmosGrid.GN2O, AtmosGrid.GH2O, AtmosGrid.GTrit };
        static readonly float[] VisibleAt = { 1f, 4f, 20f, 1f };   // moles before a gas shows (vapour only as real fog)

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
                    if (p < 70f) c = new Color32(120, 170, 255, (byte)Mathf.Min(110f, (70f - p) * 1.6f));
                    // BM gas_overlay: plasma, N2O, water vapour and tritium are seen once there is enough of them
                    // (MOLES_GAS_VISIBLE 0.25 mol, thicker with every MOLES_GAS_VISIBLE_STEP); the thickest gas tints the tile
                    // (the overlay is not darkened by the lighting, so it stays faint: only a real cloud shows, never normal air)
                    float best = 0f; int bg = -1;
                    for (int v = 0; v < VisibleGases.Length; v++) { float mol = a.Gas[VisibleGases[v]][i]; if (mol >= VisibleAt[v] && mol / VisibleAt[v] > best) { best = mol / VisibleAt[v]; bg = VisibleGases[v]; } }
                    if (bg >= 0)
                    {
                        Color32 gc = bg == AtmosGrid.GPlasma ? new Color32(200, 80, 180, 0) : bg == AtmosGrid.GN2O ? new Color32(200, 200, 215, 0) : bg == AtmosGrid.GH2O ? new Color32(160, 190, 230, 0) : new Color32(90, 220, 110, 0);
                        gc.a = (byte)Mathf.Clamp(14f + best * 10f, 14f, 70f);
                        c = gc;
                    }
                }
                gasPx[i] = c;
            }
            gasTex.SetPixels32(gasPx);
            gasTex.Apply(false);
        }

        // ------------------------------------------------------------ per frame

        /// <summary>How lit a spot is (the summed light of the tile, 0 dark, about 1 a lamp-lit room).</summary>
        public float BrightnessAt(Vector2 at)
        {
            if (lr == null || !LightingEnabled) return 1f;
            int x = Mathf.FloorToInt(at.x), y = Mathf.FloorToInt(at.y);
            if (!map.InBounds(x, y)) return 1f;
            int i = x + y * map.Width;
            return (lr[i] + lg[i] + lb[i]) / 3f;
        }

        public static StationRenderer Current;
        public bool MachineGlow = true;
        readonly List<SpriteRenderer> machGlows = new List<SpriteRenderer>();
        readonly List<int> machGlowObj = new List<int>();
        readonly List<Machine> machGlowMach = new List<Machine>();
        readonly List<Color> machGlowColor = new List<Color>();
        float machGlowAt;

        /// <summary>Indicator lights of the machinery in the dark: a console's screen, a vendor's sign, an APC's lamp
        /// (green on, red off). Additive dots that grow brighter as the room goes dark, a slow breathing, gone without
        /// power (an APC turns red instead). The setting turns them off.</summary>
        void RefreshMachineGlows()
        {
            if (machGlows.Count == 0 && machGlowAt == 0f)
            {
                machGlowAt = -1f;
                Sprite glow = SpriteLibrary.Get("glow");
                StationFile f = map.File;
                for (int k = 0; k < f.objects.Length; k++)
                {
                    StationObject o = f.objects[k];
                    if (o.type == null || !o.type.StartsWith("/obj/machinery/computer")) continue;
                    AddMachGlow(glow, k, null, new Color(0.35f, 0.75f, 1f), new Vector3(o.x + 0.5f, o.y + 0.62f, 0f));
                }
                foreach (Machine m in sim.Machines)
                {
                    Color c;
                    if (m.Cls == "apc") c = new Color(0.3f, 1f, 0.45f);
                    else if (m.Cls == "vending") c = new Color(1f, 0.8f, 0.45f);
                    else if (m.Cls == "smes" || m.Cls == "rd_server" || (m.Type != null && (m.Type.Contains("telecomms") || m.Type.Contains("/server")))) c = new Color(0.35f, 1f, 0.5f);
                    else if (m.Cls == "airalarm" || m.Cls == "firealarm" || (m.Type != null && (m.Type.Contains("airalarm") || m.Type.Contains("firealarm")))) c = new Color(0.4f, 1f, 0.6f);
                    else if (m.Type != null && (m.Type.Contains("sleeper") || m.Type.Contains("cryo_cell") || m.Type.Contains("chem_dispenser") || m.Type.Contains("chem_master") || m.Type.Contains("operating_computer") || m.Type.Contains("dna_scanner") || m.Type.Contains("smartfridge") || m.Type.Contains("microwave") || m.Type.Contains("recharger"))) c = new Color(0.45f, 0.85f, 1f);
                    else if (m.Type != null && (m.Type.Contains("protolathe") || m.Type.Contains("autolathe") || m.Type.Contains("mecha_part_fabricator") || m.Type.Contains("circuit_imprinter"))) c = new Color(1f, 0.6f, 0.25f);
                    else continue;
                    AddMachGlow(glow, -1, m, c, new Vector3(m.X + 0.5f, m.Y + (m.Cls == "apc" ? 0.5f : 0.7f), 0f));
                }
            }
            float t = Time.time;
            bool tick = t >= machGlowAt;
            if (tick) machGlowAt = t + 0.5f;
            for (int i = 0; i < machGlows.Count; i++)
            {
                SpriteRenderer g = machGlows[i];
                if (!tick && !g.enabled) continue;
                Vector3 at = g.transform.position;
                bool on;
                Color c = machGlowColor[i];
                if (machGlowObj[i] >= 0)
                {
                    int k = machGlowObj[i];
                    StationObject o = map.File.objects[k];
                    on = !map.Removed[k] && sim.AreaPowered(map.File.area[o.x + o.y * map.Width]);
                }
                else
                {
                    Machine m = machGlowMach[i];
                    if (m.Cls == "apc") { on = !m.Broken; if (!m.On) c = new Color(1f, 0.25f, 0.2f); }
                    else on = !sim.MachineUnpowered(m) && !m.Broken;
                }
                if (!MachineGlow || !on || !FogOfWar.Visible(at)) { g.enabled = false; continue; }
                float dark = Mathf.Clamp01(1f - BrightnessAt(at) * 1.4f);
                float a = (0.1f + 0.5f * dark) * (0.85f + 0.15f * Mathf.Sin(t * 1.7f + at.x * 0.9f + at.y * 0.4f));
                Machine bm = machGlowMach[i];
                if (bm != null && (bm.Cls == "smes" || bm.Cls == "rd_server" || (bm.Type != null && (bm.Type.Contains("telecomms") || bm.Type.Contains("/server")))))
                    a *= ((int)(t * 2.5f + at.x * 1.7f + at.y * 2.3f)) % 3 == 0 ? 0.25f : 1f;   // activity LEDs blink
                g.enabled = a > 0.01f;
                c.a = a;
                g.color = c;
            }
        }

        void AddMachGlow(Sprite glow, int obj, Machine m, Color c, Vector3 at)
        {
            SpriteRenderer g = NewSprite(root, "MachineGlow", at, OrderGlow);
            g.sprite = glow;
            if (additive != null) g.sharedMaterial = additive;
            g.transform.localScale = Vector3.one * 0.55f;
            g.enabled = false;
            machGlows.Add(g); machGlowObj.Add(obj); machGlowMach.Add(m); machGlowColor.Add(c);
        }

        public void Refresh(Camera cam)
        {
            Current = this;
            if (sim == null) return;
            HangWatch.Stage = "Render.RebuildDirtyChunks"; RebuildDirtyChunks();
            if (walls != null) walls.Tick(Time.deltaTime);
            if (fog != null) fog.Refresh(Time.deltaTime, false);
            // doors built during the shift (an airlock assembly finished)
            while (doorsRoot != null && doorViews.Count < map.Doors.Length)
            {
                DoorState nd = map.Doors[doorViews.Count];
                SpriteRenderer nsr = NewSprite(doorsRoot, "Door", new Vector3(nd.Info.x, nd.Info.y, 0f), nd.ButtonOnly ? OrderDoors + 2 : OrderDoors);
                nsr.sprite = atlas.GetHD(nd.Info.closed);
                doorViews.Add(nsr);
            }
            for (int i = 0; i < doorViews.Count; i++)
            {
                DoorState d = map.Doors[i];
                if (d.Gone) { doorViews[i].enabled = false; continue; }   // taken apart
                Sprite s;
                int[] anim = d.Info.anim;
                // BM's own opening frames, in their detailed Blender renders when there are some
                if (d.Anim <= 0.001f || anim == null || anim.Length == 0) s = atlas.GetHD(d.Anim >= 0.999f ? d.Info.open : d.Info.closed);
                else if (d.Anim >= 0.999f) s = atlas.GetHD(d.Info.open);
                else s = atlas.GetHD(anim[Mathf.Clamp((int)(d.Anim * anim.Length), 0, anim.Length - 1)]) ?? atlas.GetHD(d.Open ? d.Info.open : d.Info.closed);
                doorViews[i].sprite = s;
                Color dp;
                doorViews[i].color = sim.DoorPaint.TryGetValue(d, out dp) ? dp : Color.white;
                // a firelock: open, a frame under the airlock and people; shut, over everything on its tile
                int order = d.Firelock ? (d.Open && d.Anim > 0.99f ? OrderItems - 1 : OrderDoors + 2) : doorViews[i].sortingOrder;
                if (d.Firelock) doorViews[i].sortingOrder = order;
                doorViews[i].enabled = s != null && !map.Away(d.Info.x, d.Info.y);   // a shuttle away took its doors along
            }
            if (shuttleView != null) shuttleView.Update(Time.deltaTime);
            if (areaOverlay != null) areaOverlay.Update();
            HangWatch.Stage = "Render.RefreshContainersAndMechs"; RefreshContainersAndMechs();
            HangWatch.Stage = "Render.RefreshDragged"; RefreshDragged();
            HangWatch.Stage = "Render.RefreshSeatOverlays"; RefreshSeatOverlays();
            HangWatch.Stage = "Render.RefreshEffects"; RefreshEffects();
            if (itemMotion != null) itemMotion.Update(Time.deltaTime);
            if (ambient != null) ambient.Update(Time.deltaTime);
            if (wildlife != null) wildlife.Update(Time.deltaTime);
            if (bsMinerView != null) bsMinerView.Update();
            if (floorLiquids != null) floorLiquids.Update();
            if (moldView != null) moldView.Update();
            if (shieldView != null) shieldView.Update();
            if (footprints != null) footprints.Update();
            if (jukeboxView != null) jukeboxView.Update();
            if (meteors != null) meteors.Update(Time.deltaTime);
            if (containers != null) containers.Update(Time.deltaTime);
            if (power != null) power.Update();
            if (dirtyItemChunks.Count > 0)
            {
                foreach (int c in dirtyItemChunks) RebuildItemChunk(c);
                dirtyItemChunks.Clear();
            }
            messTimer -= Time.deltaTime;
            if (messesDirty || messTimer <= 0f) { messesDirty = false; messTimer = 5f; RebuildMesses(); }
            HangWatch.Stage = "Render.RefreshDoorLights"; RefreshDoorLights();
            HangWatch.Stage = "Render.RefreshCables"; RefreshCables();
            HangWatch.Stage = "Render.RefreshPipes"; RefreshPipes();
            if (levelMask != null && Camera.main != null) levelMask.Update(Camera.main.transform.position);
            if (wallDamage != null) wallDamage.Refresh();
            HangWatch.Stage = "Render.RefreshAtmosFx"; RefreshAtmosFx();
            HangWatch.Stage = "Render.RefreshHandLights"; RefreshHandLights();
            HangWatch.Stage = "Render.RefreshInflatables"; RefreshInflatables();
            HangWatch.Stage = "Render.RefreshCrashes"; RefreshCrashes();
            HangWatch.Stage = "Render.RefreshMachineGlows"; RefreshMachineGlows();
            HangWatch.Stage = "Render.RefreshVents"; RefreshVents();
            HangWatch.Stage = "Render.RefreshAnimatedItems"; RefreshAnimatedItems();
            if (breachViews.Count != sim.Breaches.Count || breachStamp != BreachHash()) RebuildBreaches();

            lightTimer -= Time.deltaTime;
            CheckDoorShade();
            if (sim.PowerDirty || lightTimer <= 0f)
            {
                sim.PowerDirty = false;
                lightTimer = sim.Atmos.FireCount > 0 ? 0.5f : 3f;
                RecomputeLights();
            }
            gasTimer -= Time.deltaTime;
            if (gasTimer <= 0f) { gasTimer = 0.4f; RecomputeGas(); }
            UpdateMarkers();

            HangWatch.Stage = "Render.RefreshPipeRiders"; RefreshPipeRiders();
            if (parallax != null) parallax.Refresh(cam);
            else if (cam != null && spaceQuad != null)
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

        /// <summary>Stains on the floor; blood darkens and after three minutes clots into the BM "-old" sprite.</summary>
        void RebuildMesses()
        {
            int n = 0;
            foreach (Mess m in sim.Messes)
            {
                if (n >= messViews.Count) messViews.Add(NewSprite(root, "Mess", Vector3.zero, OrderDecals));   // floor dirt: with the decals
                SpriteRenderer s = messViews[n++];
                s.enabled = true;
                float age = sim.Elapsed - m.Born;
                bool blood = m.Sprite.StartsWith("fx_bm_");
                string name = m.Sprite;
                if (blood && age > 180f && name.StartsWith("fx_bm_floor")) name += "_old";
                s.sprite = SpriteLibrary.Get(name);
                float dry = blood ? Mathf.Clamp01(age / 180f) : 0f;
                s.color = Color.Lerp(Color.white, new Color(0.55f, 0.42f, 0.4f), dry * 0.7f);
                Vector2 at = m.Pos.sqrMagnitude > 0f ? m.Pos : new Vector2(m.Cell.x + 0.5f, m.Cell.y + 0.5f);
                s.transform.position = new Vector3(at.x, at.y, 0f);
                s.transform.rotation = Quaternion.Euler(0f, 0f, m.Rot);
            }
            for (int i = n; i < messViews.Count; i++) messViews[i].enabled = false;
        }

        float messTimer;

        // ------------------------------------------------------------ cables

        readonly List<SpriteRenderer> cableViews = new List<SpriteRenderer>();
        bool[] platingTile;
        int cableVersion = -1;
        Vector2 cableCenter = new Vector2(-999f, -999f);
        bool cableXray;
        float cableTimer;

        /// <summary>Is the T-ray view on: a T-ray scanner in hand, a MOD T-ray module or T-ray goggles show what lies under
        /// the tiles (BM t_scanner, t_ray_scan); meson goggles see the turfs, not the pipes and cables under them.</summary>
        bool XRay()
        {
            CrewMember p = sim.Player;
            if (p == null) return false;
            if (StationSim.ModOn(p, "t_ray")) return true;   // MOD T-ray scanner
            ItemEntity h = p.HeldItem;
            if (h != null && h.Def.type.StartsWith("/obj/item/t_scanner")) return true;
            ItemEntity eyes;
            return p.Worn.TryGetValue("eyes", out eyes) && eyes != null && eyes.Def.type.Contains("/tray");   // glasses/meson/engine/tray
        }

        // ------------------------------------------------------------ gases and fire

        readonly List<SpriteRenderer> atmosViews = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> fireGlows = new List<SpriteRenderer>();

        /// <summary>
        /// Gas you can see (BM atmospherics.dmi: plasma, generic for heavy CO2), wind arrows where air rushes out
        /// (space_wind), fire in three stages by temperature (fire.dmi) with a warm flickering glow.
        /// </summary>
        void RefreshAtmosFx()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            float rx = cam.orthographicSize * cam.aspect + 1f, ry = cam.orthographicSize + 1f;
            AtmosGrid a = sim.Atmos;
            Sprite glow = SpriteLibrary.Get("glow");
            int n = 0, g = 0;
            float tm = Time.time;
            for (int y = Mathf.Max(0, (int)(c.y - ry)); y < Mathf.Min(map.Height, (int)(c.y + ry) + 1); y++)
                for (int x = Mathf.Max(0, (int)(c.x - rx)); x < Mathf.Min(map.Width, (int)(c.x + rx) + 1); x++)
                {
                    int i = x + y * map.Width;
                    if (a.IsBlocked(i)) continue;
                    if (a.Fire[i] > 0f)
                    {
                        float temp = a.Temp[i];
                        string stage = temp > 1200f ? "fx_fire_3" : temp > 600f ? "fx_fire_2" : "fx_fire_1";
                        Put(ref n, SpriteLibrary.Frame(stage, tm + i * 0.37f), x, y, new Color(1f, 1f, 1f, 0.95f), OrderHigh + 2);
                        if (g >= fireGlows.Count) { SpriteRenderer gs = NewSprite(root, "FireGlow", Vector3.zero, OrderGlow); gs.sharedMaterial = additive; fireGlows.Add(gs); }
                        SpriteRenderer fg = fireGlows[g++];
                        fg.enabled = true;
                        fg.sprite = glow;
                        float flick = 0.75f + 0.25f * Mathf.PerlinNoise(tm * 6f, i * 0.13f);
                        fg.color = new Color(1f, 0.5f, 0.15f, 0.2f * flick);   // overlapping on a burning floor: kept faint, the flames light the room (VfxView)
                        fg.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
                        fg.transform.localScale = Vector3.one * (1.8f + flick * 0.5f);
                        continue;
                    }
                    if (a.Plasma[i] > 0.4f)
                        Put(ref n, SpriteLibrary.Frame("fx_gas_plasma", tm + i * 0.21f), x, y, new Color(1f, 1f, 1f, Mathf.Clamp(a.Plasma[i] / 25f, 0.2f, 0.85f)), OrderGas);
                    else if (a.Trit[i] > 0.25f)   // tritium: green (moles_visible MOLES_GAS_VISIBLE)
                        Put(ref n, SpriteLibrary.Frame("fx_gas_generic", tm + i * 0.21f), x, y, new Color(0.35f, 1f, 0.45f, Mathf.Clamp(a.Trit[i] / 5f, 0.15f, 0.8f)), OrderGas);
                    else if (a.N2O[i] > 1f)   // nitrous oxide: a white haze (moles_visible MOLES_GAS_VISIBLE * 2)
                        Put(ref n, SpriteLibrary.Frame("fx_gas_generic", tm + i * 0.21f), x, y, new Color(1f, 1f, 1f, Mathf.Clamp(a.N2O[i] / 20f, 0.15f, 0.75f)), OrderGas);
                    else if (a.H2O[i] > 0.25f)   // water vapour: a grey-blue mist
                        Put(ref n, SpriteLibrary.Frame("fx_gas_generic", tm + i * 0.21f), x, y, new Color(0.75f, 0.85f, 0.95f, Mathf.Clamp(a.H2O[i] / 5f, 0.12f, 0.6f)), OrderGas);
                    else if (a.CO2[i] > 25f)
                        Put(ref n, SpriteLibrary.Frame("fx_gas_generic", tm + i * 0.21f), x, y, new Color(0.7f, 0.7f, 0.75f, Mathf.Clamp(a.CO2[i] / 120f, 0.15f, 0.6f)), OrderGas);
                    Vector2 wind;
                    float diff = sim.WindAt(new Int2(x, y), out wind);
                    // BM high_pressure_movements: the space_wind effect only above 100 kPa, alpha clamp(sqrt(diff) * 2, 10, 255)
                    if (diff > 100f)
                    {
                        string d = wind.x > 0 ? "e" : wind.x < 0 ? "w" : wind.y > 0 ? "n" : "s";
                        Put(ref n, SpriteLibrary.Frame("fx_space_wind_" + d, tm * 1.5f + i * 0.11f), x, y, new Color(1f, 1f, 1f, Mathf.Clamp(Mathf.Sqrt(diff) * 2f, 10f, 255f) / 255f), OrderGas + 1);
                    }
                }
            for (int i = n; i < atmosViews.Count; i++) atmosViews[i].enabled = false;
            for (int i = g; i < fireGlows.Count; i++) fireGlows[i].enabled = false;
        }

        readonly List<SpriteRenderer> handLights = new List<SpriteRenderer>();

        /// <summary>Flashlights, PDA lights and lit welders: a soft pool of light around whoever carries them (or where they lie).</summary>
        void RefreshHandLights()
        {
            Sprite glow = SpriteLibrary.Get("glow");
            int n = 0;
            dynLights.Clear();
            foreach (CrewMember c in sim.Crew)
                foreach (ItemEntity e in HeldAndWorn(c))
                {
                    float r = StationSim.ItemLight(e);
                    if (r > 0f) HandLight(ref n, glow, c.Position + new Vector2(0f, 0.2f), r, e.Def.tool == "welder", StationSim.IsFlare(e.Def));
                }
            foreach (ItemEntity e in sim.Items)
                if (e.Holder == null && e.InItem == null && e.Container == null && e.On) { float r = StationSim.ItemLight(e); if (r > 0f) HandLight(ref n, glow, e.Pos, r * 0.8f, false, StationSim.IsFlare(e.Def)); }
            // fireplaces burning (StationSim.Hearth): their light by fuel left, flickering like a flare
            foreach (Hearth h in sim.Hearths) { float hl = StationSim.HearthLight(h); if (hl > 0f) HandLight(ref n, glow, h.Center + new Vector2(0f, -0.3f), hl, false, true); }
            // flashes (VfxView): explosions, muzzle flashes, flames; they light the tiles while they last, fading fast
            float now = Time.time;
            for (int i = flashes.Count - 1; i >= 0; i--)
            {
                Flashing f = flashes[i];
                float k = 1f - (now - f.Start) / f.Life;
                if (k <= 0f) { flashes.RemoveAt(i); continue; }
                dynLights.Add(new DynLight { At = f.At, Radius = f.Radius * (0.6f + 0.4f * k), Color = f.Color, Power = f.Power * k * k });
            }
            if (flashes.Count > 0) dynDirty = true;
            for (int i = n; i < handLights.Count; i++) handLights[i].enabled = false;
            UpdateDynamicLights();
        }

        static IEnumerable<ItemEntity> HeldAndWorn(CrewMember c)
        {
            foreach (ItemEntity e in c.Hands) if (e != null) yield return e;
            foreach (ItemEntity e in c.Worn.Values) if (e != null) yield return e;
        }

        void HandLight(ref int n, Sprite glow, Vector2 at, float radius, bool welder) { HandLight(ref n, glow, at, radius, welder, false); }

        void HandLight(ref int n, Sprite glow, Vector2 at, float radius, bool welder, bool flare)
        {
            if (n >= handLights.Count) { SpriteRenderer s = NewSprite(root, "HandLight", Vector3.zero, OrderGlow); s.sharedMaterial = additive; handLights.Add(s); }
            SpriteRenderer v = handLights[n++];
            v.enabled = true;
            v.sprite = glow;
            float flick = welder ? 0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 20f, at.x) : 1f;
            if (flare) flick = 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 9f, at.y);   // LIGHT_COLOR_FLARE, flickering
            // the light itself goes into the light map (UpdateDynamicLights); the sprite is only the faint glow in the air
            Color lc = flare ? new Color(1f, 0.42f, 0.25f) : welder ? new Color(0.7f, 0.85f, 1f) : new Color(1f, 0.88f, 0.7f);
            dynLights.Add(new DynLight { At = at, Radius = radius, Color = lc, Power = (flare ? 0.9f : welder ? 0.55f : 0.8f) * flick });   // a torch lights the way, not a white hole in the middle
            v.color = flare ? new Color(0.98f, 0.3f, 0.12f, 0.12f * flick) : welder ? new Color(0.6f, 0.8f, 1f, 0.14f * flick) : new Color(1f, 0.9f, 0.75f, 0.06f);
            v.transform.position = new Vector3(at.x, at.y, 0f);
            v.transform.localScale = Vector3.one * radius * 1.1f;
        }

        void Put(ref int n, Sprite s, int x, int y, Color col, int order)
        {
            if (n >= atmosViews.Count) atmosViews.Add(NewSprite(root, "Atmos", Vector3.zero, OrderGas));
            SpriteRenderer v = atmosViews[n++];
            v.enabled = true;
            v.sprite = s;
            v.color = col;
            v.sortingOrder = order;
            v.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
        }

        // ------------------------------------------------------------ pipes and vents

        readonly List<SpriteRenderer> pipeViews = new List<SpriteRenderer>();
        int pipeVersion = -1;
        Vector2 pipeCenter = new Vector2(-999f, -999f);
        bool pipeXray;
        float pipeTimer;

        public static Color PipeTint(PipeSeg p)
        {
            if (p.Kind == "he") return new Color(0.35f, 0.33f, 0.3f);
            switch (p.Color)
            {
                case "supply": case "blue": return new Color(0.25f, 0.45f, 1f);
                case "scrubbers": case "red": return new Color(0.9f, 0.2f, 0.2f);
                case "cyan": return new Color(0.2f, 0.85f, 0.95f);
                case "orange": return new Color(1f, 0.55f, 0.15f);
                case "green": return new Color(0.25f, 0.8f, 0.3f);
                case "yellow": return new Color(0.95f, 0.85f, 0.2f);
                case "purple": case "violet": return new Color(0.65f, 0.35f, 0.9f);
                case "brown": return new Color(0.55f, 0.35f, 0.2f);
                case "dark": return new Color(0.25f, 0.25f, 0.28f);
                default: return new Color(0.75f, 0.77f, 0.8f);
            }
        }

        static readonly int[] Cardinals = { 1, 2, 4, 8 };   // GLOB.cardinals: the order nodes are numbered in
        static int Reverse(int d) { return d == 1 ? 2 : d == 2 ? 1 : d == 4 ? 8 : 4; }

        /// <summary>BM atmosinit: the node in direction d has a partner — a pipe on the neighbouring tile pointing back on the same
        /// piping layer (layer adaptors join every layer), or an atmospherics device there on that layer.</summary>
        bool NodeConnected(int x, int y, PipeSeg p, int d)
        {
            Int2 v = StationSim.DirVec(d);
            Int2 n = new Int2(x + v.x, y + v.y);
            if (n.x < 0 || n.y < 0 || n.x >= map.Width || n.y >= map.Height) return false;
            List<PipeSeg> l = sim.PipesAt(n);
            if (l != null)
                foreach (PipeSeg q in l)
                    if ((q.Dirs & Reverse(d)) != 0 && (q.Layer == p.Layer || q.Kind == "layer" || p.Kind == "layer")) return true;
            // every atmospherics device on the tile, not only the one the click map keeps (a camera or a light switch can
            // share the tile with a vent); a unary device (vent, scrubber, port, injector...) has its one node in its dir
            List<Machine> devs;
            if (atmosDevices.TryGetValue(n.x + n.y * map.Width, out devs))
                foreach (Machine m in devs)
                    if ((m.Info.layer == 0 || m.Info.layer == p.Layer || p.Kind == "layer") && DeviceNodes(m).Contains(Reverse(d))) return true;
            return false;
        }

        // the atmospherics devices of the map by tile, rebuilt with the pipes
        readonly Dictionary<int, List<Machine>> atmosDevices = new Dictionary<int, List<Machine>>();

        void IndexAtmosDevices()
        {
            atmosDevices.Clear();
            foreach (Machine m in sim.Machines)
            {
                if (m.Info == null || m.Info.type == null || !m.Info.type.StartsWith("/obj/machinery/atmospherics") || m.Broken) continue;
                if (m.ObjIndex >= 0 && map.Removed[m.ObjIndex]) continue;
                List<Machine> l;
                int k = m.X + m.Y * map.Width;
                if (!atmosDevices.TryGetValue(k, out l)) { l = new List<Machine>(); atmosDevices[k] = l; }
                l.Add(m);
            }
        }

        /// <summary>BM initialize_directions of a device: unary — its dir; binary — its dir and the opposite; trinary — all
        /// but the side it turns from (filters and mixers; flipped ones the other side).</summary>
        static List<int> DeviceNodes(Machine m)
        {
            string t = m.Info.type;
            int dir = m.Info.dir == 0 ? 2 : m.Info.dir;
            List<int> nodes = new List<int>();
            if (t.Contains("/components/binary") || t.Contains("/pipe/heat_exchanging/junction") || t.Contains("/valve")) { nodes.Add(dir); nodes.Add(Reverse(dir)); }
            else if (t.Contains("/components/trinary"))
            {
                // trinary SetInitDirections: dir | turn(dir, 180) | (flipped ? turn(dir, 90) : turn(dir, -90))
                int side = dir == 1 ? (m.Info.flipped ? 8 : 4) : dir == 2 ? (m.Info.flipped ? 4 : 8) : dir == 4 ? (m.Info.flipped ? 1 : 2) : (m.Info.flipped ? 2 : 1);
                nodes.Add(dir); nodes.Add(Reverse(dir)); nodes.Add(side);
            }
            else nodes.Add(dir);
            return nodes;
        }

        /// <summary>
        /// components_base.dm update_icon: a device standing where its pipes show (bare plating, or the pipe is above the
        /// floor) draws a "pipe_intact" stub toward each connected node in the colour of the pipe there, and "pipe_exposed"
        /// toward a node left open — so the pipe runs right into the vent, scrubber or pump instead of stopping short.
        /// </summary>
        void DeviceStubs(ref int n, Vector2 c, float rx, float ry, bool xray)
        {
            foreach (KeyValuePair<int, List<Machine>> kv in atmosDevices)
            {
                int x = kv.Key % map.Width, y = kv.Key / map.Width;
                if (Mathf.Abs(x - c.x) > rx || Mathf.Abs(y - c.y) > ry || map.Away(kv.Key)) continue;
                bool bare = UtilityTileExposed(kv.Key);
                foreach (Machine m in kv.Value)
                {
                    int layer = m.Info.layer <= 0 ? 2 : m.Info.layer;
                    foreach (int d in DeviceNodes(m))
                    {
                        Int2 v = StationSim.DirVec(d);
                        PipeSeg to = null;
                        List<PipeSeg> l = sim.PipesAt(new Int2(x + v.x, y + v.y));
                        if (l != null) foreach (PipeSeg q in l) if ((q.Dirs & Reverse(d)) != 0 && (q.Layer == layer || q.Kind == "layer")) { to = q; break; }
                        bool shown = bare || (to != null && to.Visible);
                        if (!shown && !xray) continue;
                        Color col = to != null ? PipeTint(to) : new Color(0.75f, 0.77f, 0.8f);
                        col.a = shown ? 1f : 0.55f;
                        // PIPING_LAYER_SHIFT on the underlay: 5 px across the pipe's run per layer off the middle one
                        float s = (layer - 2) * 5f / 32f;
                        Vector2 shift = d == 1 || d == 2 ? new Vector2(s, 0f) : new Vector2(0f, s);
                        PipeSprite(ref n, "pipe_dev_pipe_" + (to != null ? "intact" : "exposed") + "_" + d, x, y, shift, col, shown ? OrderObjects - 1 : OrderItems + 2);
                    }
                }
            }
        }

        /// <summary>Pipes with BM's own sprites (icons/obj/atmospherics/pipes): a straight or bent pipe is pipe[n1][n2]-[layer]
        /// in its direction with a cap on an open node; a manifold is its centre (shifted by the layer) plus a pipe-[layer] arm
        /// toward each connected node; layer adaptors are manifoldlayer. Grey sprites tinted with the pipe colour; pipes under an
        /// intact floor show only on bare plating or through a T-ray scanner.</summary>
        void RefreshPipes()
        {
            if (platingTile == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            bool xray = XRay();
            pipeTimer -= Time.deltaTime;
            if (pipeVersion == sim.PipeVersion && xray == pipeXray && (c - pipeCenter).magnitude < 6f && pipeTimer > 0f) return;
            pipeTimer = 1f;
            pipeVersion = sim.PipeVersion;
            pipeXray = xray;
            pipeCenter = c;
            float rx = cam.orthographicSize * cam.aspect + 8f, ry = cam.orthographicSize + 8f;
            int n = 0;
            IndexAtmosDevices();
            DeviceStubs(ref n, c, rx, ry, xray);
            if (pipeGas != null) pipeGas.Begin();
            pipeGasColor.Clear(); pipeGasSpeed.Clear();
            for (int y = Mathf.Max(0, (int)(c.y - ry)); y < Mathf.Min(map.Height, (int)(c.y + ry)); y++)
                for (int x = Mathf.Max(0, (int)(c.x - rx)); x < Mathf.Min(map.Width, (int)(c.x + rx)); x++)
                {
                    List<PipeSeg> l = sim.PipesAt(new Int2(x, y));
                    if (l == null || map.Away(x + y * map.Width)) continue;   // a ruin or shuttle that is not here this shift
                    bool bare = UtilityTileExposed(x + y * map.Width);
                    foreach (PipeSeg p in l)
                    {
                        if (!bare && !xray && !p.Visible) continue;
                        Color col = PipeTint(p);
                        col.a = bare || p.Visible ? 1f : 0.55f;
                        int order = bare || p.Visible ? OrderTurf + 1 : OrderItems + 2;
                        int layer = Mathf.Clamp(p.Layer, 1, 3);
                        int count = 0;
                        foreach (int d in Cardinals) if ((p.Dirs & d) != 0) count++;
                        bool he = p.Kind == "he";
                        if (pipeGas != null && (bare || p.Visible) && p.Net >= 0)
                        {
                            Color gc;
                            float gs;
                            if (!pipeGasColor.TryGetValue(p.Net, out gc)) { gc = PipeGasView.GasColor(sim.PipeNet(p.Net), out gs); pipeGasColor[p.Net] = gc; pipeGasSpeed[p.Net] = gs; }
                            gs = pipeGasSpeed[p.Net];
                            Vector2 gshift = p.Kind == "layer" ? Vector2.zero : new Vector2((layer - 2) * 5f / 32f, (layer - 2) * 5f / 32f);
                            foreach (int d in Cardinals) if ((p.Dirs & d) != 0) pipeGas.Arm(x, y, d, gshift, gc, gs);
                        }
                        if (p.Kind == "layer")
                        {
                            PipeSprite(ref n, "pipe_manifold_manifoldlayer_" + ((p.Dirs & 3) != 0 ? 1 : 4), x, y, Vector2.zero, col, order);
                        }
                        else if (count <= 2)
                        {
                            int first = 0, second = 0;
                            foreach (int d in Cardinals) if ((p.Dirs & d) != 0) { if (first == 0) first = d; else second = d; }
                            bool n1 = first != 0 && NodeConnected(x, y, p, first), n2 = second != 0 && NodeConnected(x, y, p, second);
                            int dmDir = p.Dirs == 3 ? 1 : p.Dirs == 12 ? 4 : p.Dirs;   // straight N-S / E-W, or the bend's own dir
                            PipeSprite(ref n, "pipe_" + (he ? "he" : "simple") + "_pipe" + (n1 ? "1" : "0") + (n2 ? "1" : "0") + "-" + layer + "_" + dmDir, x, y, Vector2.zero, col, order);
                        }
                        else
                        {
                            string icon = he ? "hemanifold" : "manifold";
                            Vector2 shift = new Vector2((layer - 2) * 5f / 32f, (layer - 2) * 5f / 32f);   // PIPING_LAYER_DOUBLE_SHIFT
                            PipeSprite(ref n, count == 4 ? "pipe_" + icon + "_manifold4w_center_2" : "pipe_" + icon + "_manifold_center_" + (15 & ~p.Dirs), x, y, shift, col, order);
                            foreach (int d in Cardinals)
                                if ((p.Dirs & d) != 0 && NodeConnected(x, y, p, d))
                                    PipeSprite(ref n, "pipe_" + icon + "_pipe-" + layer + "_" + d, x, y, Vector2.zero, col, order);
                        }
                    }
                }
            for (int i = n; i < pipeViews.Count; i++) pipeViews[i].enabled = false;
            if (pipeGas != null) pipeGas.End();
        }

        void PipeSprite(ref int n, string name, int x, int y, Vector2 shift, Color col, int order)
        {
            if (n >= pipeViews.Count) pipeViews.Add(NewSprite(root, "Pipe", Vector3.zero, OrderTurf + 1));
            SpriteRenderer s = pipeViews[n++];
            s.enabled = true;
            s.sprite = SpriteLibrary.Get(name);
            s.color = col;
            s.sortingOrder = order;
            s.transform.position = new Vector3(x + 0.5f + shift.x, y + 0.5f + shift.y, 0f);
            s.transform.rotation = Quaternion.identity;
            s.transform.localScale = Vector3.one;
        }

        readonly List<SpriteRenderer> ventViews = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> animItemViews = new List<SpriteRenderer>();

        /// <summary>Items lying around whose BM icon is animated (the Hilbert's Hotel sphere, anomaly cores, beacons...): their
        /// frames run here; the item chunks leave them out.</summary>
        void RefreshAnimatedItems()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            float rx = cam.orthographicSize * cam.aspect + 2f, ry = cam.orthographicSize + 2f;
            ContentDB db = ContentDB.Instance;
            int n = 0;
            for (int y = Mathf.Max(0, (int)(c.y - ry)); y < Mathf.Min(map.Height, (int)(c.y + ry)); y++)
                for (int x = Mathf.Max(0, (int)(c.x - rx)); x < Mathf.Min(map.Width, (int)(c.x + rx)); x++)
                {
                    List<ItemEntity> l = sim.ItemsAt(new Int2(x, y));
                    if (l == null) continue;
                    foreach (ItemEntity e in l)
                    {
                        if (e.On || !ContentDB.Animated(e.Def) || e.Def.kind == "mech" || (itemMotion != null && itemMotion.Track(e))) continue;
                        if (n >= animItemViews.Count) animItemViews.Add(NewSprite(root, "AnimItem", Vector3.zero, OrderItems));
                        SpriteRenderer s = animItemViews[n++];
                        s.enabled = true;
                        s.sprite = db.ItemSprite(e.Def);
                        s.transform.position = new Vector3(e.Pos.x, e.Pos.y, 0f);
                    }
                }
            for (int i = n; i < animItemViews.Count; i++) animItemViews[i].enabled = false;
        }

        /// <summary>Working vents puff (vent_out / vent_in for siphons), scrubbers spin (scrub_on); BM animations.</summary>
        void RefreshVents()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            float rx = cam.orthographicSize * cam.aspect + 2f, ry = cam.orthographicSize + 2f;
            int n = 0;
            foreach (string cls in new[] { "vent", "scrubber" })
                foreach (Machine m in sim.MachinesOf(cls))
                {
                    if (Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry) continue;
                    string d = m.Info.dir == 1 ? "n" : m.Info.dir == 4 ? "e" : m.Info.dir == 8 ? "w" : "s";
                    string state = m.Welded ? "vent_welded" : cls == "vent" ? (m.Active > 0f ? (StationSim.IsSiphon(m) ? "vent_in" : "vent_out") : null) : (m.Active > 0f ? "scrub_on" : null);
                    if (state == null) continue;
                    if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                    SpriteRenderer s = ventViews[n++];
                    s.enabled = true;
                    s.sortingOrder = OrderObjects + 1;
                    s.sprite = SpriteLibrary.Frame("fx_" + state + "_" + d, Time.time + m.Id * 0.13f);
                    // BM PIPING_LAYER_SHIFT: a vent on piping layer 1 or 3 is drawn 5 px off (along x when it faces north or
                    // south, along y east or west); the map sprite has it, the fan overlay must sit on the same grate
                    int layer = m.Type.Contains("/layer1") ? 1 : m.Type.Contains("/layer3") ? 3 : 2;
                    float shift = (layer - 2) * 5f / 32f;
                    bool ns = m.Info.dir == 1 || m.Info.dir == 2;
                    s.transform.position = new Vector3(m.X + 0.5f + (ns ? shift : 0f), m.Y + 0.5f + (ns ? 0f : shift), 0f);
                }
            // Running conveyor belts roll (BM conveyor1 / conveyor-1); levers show their position.
            int nb = 0;
            foreach (Machine m in sim.MachinesOf("conveyor"))
            {
                if (Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry || m.ObjIndex < 0 || map.Removed[m.ObjIndex]) continue;
                if (nb >= beltViews.Count) beltViews.Add(NewSprite(root, "Belt", Vector3.zero, OrderObjects - 1));
                SpriteRenderer s = beltViews[nb++];
                s.enabled = true;
                // BM icon_state "conveyor[operating * verted]": conveyor0 still, conveyor1 / conveyor-1 running
                StationObject bo = map.File.objects[m.ObjIndex];
                bool rev = (m.Target < 0f) != m.Info.flipped;
                s.sprite = SpriteLibrary.Frame("fx_conveyor_" + (m.Active > 0f ? (rev ? "rev" : "fwd") : "off") + "_" + m.Info.dir, Time.time);
                s.transform.position = new Vector3(bo.x + bo.px / 32f + 0.5f, bo.y + bo.py / 32f + 0.5f, 0f);
            }
            for (int i = nb; i < beltViews.Count; i++) beltViews[i].enabled = false;
            // anomalies: BM effect sprites, lit and above the floor things
            foreach (Anomaly an in sim.Anomalies)
            {
                if (Mathf.Abs(an.Cell.x - c.x) > rx || Mathf.Abs(an.Cell.y - c.y) > ry) continue;
                if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                SpriteRenderer s = ventViews[n++];
                s.enabled = true;
                s.sortingOrder = OrderPawns + 1;
                s.sprite = SpriteLibrary.Frame("fx_anomaly_" + an.Kind, Time.time);
                s.transform.position = new Vector3(an.Cell.x + 0.5f, an.Cell.y + 0.5f, 0f);
            }
            // air alarms: alarm_green / amber / red by the danger level (or the area's alert)
            foreach (Machine m in sim.MachinesOf("air_alarm"))
            {
                if (Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry || m.ObjIndex < 0 || map.Removed[m.ObjIndex] || m.Broken || !sim.EnvPowered(m.Area)) continue;
                StationObject ao = map.File.objects[m.ObjIndex];
                int ad = ao.dir == 1 || ao.dir == 4 || ao.dir == 8 ? ao.dir : 2;
                int lvl = Mathf.Max(m.Danger, sim.AreaInAlarm(m.Area) ? 1 : 0);
                if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                SpriteRenderer s = ventViews[n++];
                s.enabled = true;
                s.sortingOrder = OrderObjects + 1;
                s.sprite = SpriteLibrary.Frame("fx_firealarm_alarm_" + (lvl >= 2 ? "red" : lvl == 1 ? "amber" : "green") + "_" + ad, Time.time);
                s.transform.position = new Vector3(ao.x + ao.px / 32f + 0.5f, ao.y + ao.py / 32f + 0.5f, 0f);
            }
            // fire alarms: the security level light, and fire_detected blinking while the area is on alert
            string level = sim.Alert == AlertLevel.Red ? "red" : sim.Alert == AlertLevel.Blue ? "blue" : "green";
            foreach (Machine m in sim.MachinesOf("fire_alarm"))
            {
                if (Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry || m.ObjIndex < 0 || map.Removed[m.ObjIndex] || m.Broken || !sim.Powered(m)) continue;
                StationObject fo = map.File.objects[m.ObjIndex];
                int fd = fo.dir == 1 || fo.dir == 4 || fo.dir == 8 ? fo.dir : 2;
                bool alert = sim.AreaFire != null && m.Area >= 0 && m.Area < sim.AreaFire.Length && sim.AreaFire[m.Area];
                for (int layer = 0; layer < 2; layer++)
                {
                    string fs = layer == 0 ? "fx_firealarm_overlay_" + level + "_" + fd : (alert ? "fx_firealarm_fire_detected_" + fd : null);
                    if (fs == null) continue;
                    if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                    SpriteRenderer s = ventViews[n++];
                    s.enabled = true;
                    s.sortingOrder = OrderObjects + 1 + layer;
                    s.sprite = SpriteLibrary.Frame(fs, Time.time);
                    s.transform.position = new Vector3(fo.x + fo.px / 32f + 0.5f, fo.y + fo.py / 32f + 0.5f, 0f);
                }
            }
            // space heaters: BM update_icon_state "sheater-[mode]" while on, the hatch overlay when open
            foreach (Machine m in sim.MachinesOf("heater"))
            {
                if ((!m.On && !m.Opened) || Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry || m.ObjIndex < 0 || map.Removed[m.ObjIndex]) continue;
                StationObject ho = map.File.objects[m.ObjIndex];
                for (int layer = 0; layer < 2; layer++)
                {
                    string hs = layer == 0 ? (m.On ? "fx_sheater_" + (m.HeaterMode ?? "standby") : null) : (m.Opened ? "fx_sheater_open" : null);
                    if (hs == null) continue;
                    if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                    SpriteRenderer s = ventViews[n++];
                    s.enabled = true;
                    s.sprite = SpriteLibrary.Get(hs);
                    s.sortingOrder = OrderObjects + 1 + layer;
                    s.transform.position = new Vector3(ho.x + ho.px / 32f + 0.5f, ho.y + ho.py / 32f + 0.5f, 0f);
                }
            }
            foreach (Machine m in sim.MachinesOf("lever"))
            {
                if (Mathf.Abs(m.X - c.x) > rx || Mathf.Abs(m.Y - c.y) > ry || m.ObjIndex < 0 || map.Removed[m.ObjIndex]) continue;
                if (n >= ventViews.Count) ventViews.Add(NewSprite(root, "Vent", Vector3.zero, OrderObjects + 1));
                SpriteRenderer s = ventViews[n++];
                s.enabled = true;
                s.sortingOrder = OrderObjects + 1;
                // BM conveyor_switch update_icon_state: switch-off / -fwd / -rev; a one-way switch facing north or west
                // shows its forward as "rev" (invert_icon)
                bool invert = m.Type != null && m.Type.Contains("/oneway") && (m.Info.dir == 1 || m.Info.dir == 8);
                string st = m.Target == 0f ? "off" : (m.Target > 0f) != invert ? "fwd" : "rev";
                s.sprite = SpriteLibrary.Get("fx_lever_" + st);
                StationObject lo = map.File.objects[m.ObjIndex];
                s.transform.position = new Vector3(lo.x + lo.px / 32f + 0.5f, lo.y + lo.py / 32f + 0.5f, 0f);
            }
            for (int i = n; i < ventViews.Count; i++) ventViews[i].enabled = false;
        }

        bool UtilityTileExposed(int tile)
        {
            int type = map.File.turfKind[tile];
            return type != StationFile.TurfWall && (type == StationFile.TurfSpace || platingTile[tile] || sim.Breaches.Contains(tile));
        }

        /// <summary>Cables near the camera: always on bare plating, everywhere (dimmed) in the engineering view.</summary>
        void RefreshCables()
        {
            if (platingTile == null)
            {
                platingTile = new bool[map.Width * map.Height];
                foreach (int i in map.File.plating) if (i >= 0 && i < platingTile.Length) platingTile[i] = true;
            }
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector2 c = cam.transform.position;
            bool xray = XRay();
            cableTimer -= Time.deltaTime;
            if (cableVersion == sim.CableVersion && xray == cableXray && (c - cableCenter).magnitude < 6f && cableTimer > 0f) return;
            cableTimer = 1f;
            cableVersion = sim.CableVersion;
            cableXray = xray;
            cableCenter = c;
            float rx = cam.orthographicSize * cam.aspect + 8f, ry = cam.orthographicSize + 8f;
            int n = 0;
            for (int y = Mathf.Max(0, (int)(c.y - ry)); y < Mathf.Min(map.Height, (int)(c.y + ry)); y++)
                for (int x = Mathf.Max(0, (int)(c.x - rx)); x < Mathf.Min(map.Width, (int)(c.x + rx)); x++)
                {
                    List<Cable> l = sim.CablesAt(new Int2(x, y));
                    if (l == null || map.Away(x + y * map.Width)) continue;   // a ruin or shuttle that is not here this shift
                    bool bare = UtilityTileExposed(x + y * map.Width);
                    if (!bare && !xray) continue;
                    foreach (Cable cb in l)
                    {
                        if (n >= cableViews.Count) cableViews.Add(NewSprite(root, "Cable", Vector3.zero, OrderTurf + 1));
                        SpriteRenderer v = cableViews[n++];
                        v.enabled = true;
                        v.sprite = SpriteLibrary.Get("fx_cable_" + cb.D1 + "-" + cb.D2);
                        Color col = StationSim.CableTint(cb.Color);
                        col.a = bare ? 1f : 0.55f;
                        v.color = col;
                        v.sortingOrder = bare ? OrderTurf + 1 : OrderItems + 2;   // under the tiles they show through in the scanner
                        v.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
                    }
                }
            foreach (StationTerminal tm in map.File.terminals)
            {
                if (Mathf.Abs(tm.x - c.x) > rx || Mathf.Abs(tm.y - c.y) > ry || map.Away(tm.x, tm.y)) continue;
                bool bare = UtilityTileExposed(map.Index(tm.x, tm.y));
                if (!bare && !xray) continue;
                if (n >= cableViews.Count) cableViews.Add(NewSprite(root, "Cable", Vector3.zero, OrderTurf + 1));
                SpriteRenderer v = cableViews[n++];
                v.enabled = true;
                v.sprite = SpriteLibrary.Get("fx_power_term");
                v.color = new Color(1f, 1f, 1f, bare ? 1f : .55f);
                v.sortingOrder = bare ? OrderTurf + 2 : OrderItems + 2;
                v.transform.position = new Vector3(tm.x + 0.5f, tm.y + 0.5f, 0f);
            }
            for (int i = n; i < cableViews.Count; i++) cableViews[i].enabled = false;
        }
        readonly List<SpriteRenderer> doorLights = new List<SpriteRenderer>();

        /// <summary>
        /// Airlock status strips: soft blue while powered and working, red when bolted, a red blink when someone is
        /// refused, dark without power. Only doors near the camera get a light.
        /// </summary>
        void RefreshDoorLights()
        {
            Camera cam = Camera.main;
            Vector3 c = cam != null ? cam.transform.position : Vector3.zero;
            float range = cam != null ? cam.orthographicSize * cam.aspect + 2f : 30f;
            int n = 0;
            foreach (DoorState d in map.Doors)
            {
                if (d.ButtonOnly || d.Info.kind == "windoor" || d.Info.spanX != 0 || d.Info.spanY != 0) continue;
                if (Mathf.Abs(d.Info.x - c.x) > range || Mathf.Abs(d.Info.y - c.y) > range || map.Away(d.Info.x, d.Info.y)) continue;
                // BM overlays: blue strips while powered, red when bolted, a red blink on a refused card, the open panel.
                string light = null;
                bool powered = sim.DoorPowered(d);
                if (powered && d.Anim < 0.05f)
                    light = d.Bolted ? "fx_airlock_lights_bolts" : d.DeniedFlash > 0f ? "fx_airlock_lights_denied" : "fx_airlock_lights_poweron";
                for (int layer = 0; layer < 2; layer++)
                {
                    string name = layer == 0 ? light : (d.PanelOpen && d.Anim < 0.05f ? "fx_airlock_panel_open" : null);
                    if (name == null) continue;
                    if (n >= doorLights.Count) doorLights.Add(NewSprite(root, "DoorLight", Vector3.zero, OrderDoors + 1));
                    SpriteRenderer v = doorLights[n++];
                    v.enabled = true;
                    Sprite sp = SpriteLibrary.Frame(name, Time.time);
                    v.sprite = sp;
                    v.color = Color.white;
                    v.transform.position = new Vector3(d.Info.x + 0.5f, d.Info.y + 0.5f, 0f);
                }
            }
            for (int i = n; i < doorLights.Count; i++) doorLights[i].enabled = false;
        }

        int breachStamp;

        int BreachHash() { int h = 17; foreach (int i in sim.Breaches) h = h * 31 + i; return h; }

        void RebuildBreaches()
        {
            breachStamp = BreachHash();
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
                if (!FogOfWar.Visible(m.Center)) continue;   // the fog hides it: no marker through walls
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
