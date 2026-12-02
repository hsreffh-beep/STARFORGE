using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class StationArea { public string path; public string name; public string department; public string role; public int power; }
    [Serializable] public class StationSprite { public int sheet; public int x; public int y; public int w; public int h; }
    /// <summary>A facing of a furniture type the map does not use (Tools/import_rotations.py): its sprite and armrest.</summary>
    [Serializable] public class StationRotation { public string type; public int dir; public int s; public int over = -1; }
    [Serializable] public class StationPoint { public int x; public int y; }
    [Serializable] public class StationSpawn { public string job; public int x; public int y; }
    [Serializable] public class StationItemSpawn { public string type; public int x; public int y; public float px; public float py; public int dir; }
    [Serializable] public class VendProduct { public string type; public int amount; }
    [Serializable] public class TypeDesc { public string type; public string desc; }
    [Serializable] public class StationCable { public int x; public int y; public int d1; public int d2; public string color; }
    [Serializable] public class StationTerminal { public int x; public int y; public int dir; }
    /// <summary>A BM disposal pipe (import_station.py): its kind, dir, connection mask and, for a mail sorter, its tags.</summary>
    [Serializable] public class StationDisposal { public int x, y, dir, dirs; public string kind; public int[] tags = new int[0]; }
    [Serializable] public class StationPipe { public int x; public int y; public int dirs; public int layer; public string kind; public string color; public bool visible; }
    [Serializable] public class StationRect { public int x; public int y; public int w; public int h; }

    /// <summary>A sector of space (import_station.py): the station's own, or a deep-space BM ruin (BM space ruin z-levels).</summary>
    [Serializable] public class StationSector { public string name, desc, kind; public int x, y, w, h; }
    /// <summary>A BM animal mapped in (simple_animal), brought to life by StationSim.Fauna.</summary>
    [Serializable] public class StationMob { public string type; public int x, y; }

    /// <summary>The mining asteroid carved by import_station.py (BM CaveGenerator): its rock, the indestructible ring, the pad and the dock.</summary>
    [Serializable]
    public class StationAsteroid
    {
        public int x = -1, y = -1, w, h, padX = -1, padY = -1, dockX = -1, dockY = -1, rockSprite = -1;
        public int[] floorSprites = new int[0];
        public int[] rock = new int[0];
        public int[] edge = new int[0];
    }
    /// <summary>A BM shuttle laid onto its station dock by import_station.py (docking port + roundstart template).</summary>
    [Serializable]
    public class StationShuttle
    {
        public string id = "", kind = "", name = "", template = "";
        public bool away;          // waits at CentCom at round start (emergency, cargo)
        public int dir = 1;        // the stationary port's dir
        public int outDir = 8;     // the way it flies off: out of the dock, away from the station
        public int portX, portY;
        public int[] cells = new int[0];   // in template order: the two ends of a run match tile for tile
        public bool home = true;           // the station side (not CentCom or Lavaland)
        public string pair = "";           // the other end of its run (BM: the same shuttle at its away dock)
        public string group = "";          // candidate ruins: the sector they may appear in
        public string desc = "";
        public string transit = "";        // its copy in the bluespace sector, flown through on a run with passengers
    }

    /// <summary>Two ends of a ladder between levels (BM ladder / Splurt teleport ladder).</summary>
    [Serializable] public class StationLadder { public int ax, ay, bx, by; }

    /// <summary>A named spot on an isolated level (CentCom, the Thunderdome teams, the arena, Lavaland...).</summary>
    [Serializable] public class StationNamedPoint { public string name; public int x, y; }
    [Serializable] public class StationTankTurf { public int i; public float o2; public float n2; public float co2; public float pl; public float temp; }

    [Serializable]
    public class StationMachine
    {
        public int x;
        public int y;
        public string cls;
        public string type;
        public string name;
        public int obj;
        public string dept;
        public string id = "";                 // buttons and brig timers control doors with the same id
        public int[] access = new int[0];
        public int[] oneAccess = new int[0];
        public VendProduct[] products = new VendProduct[0];
        public string[] contents = new string[0];   // closets and suit storage: what is inside at round start
        public int spriteOpen = -1;
        public int spriteBody = -1;   // closets: the body without its door, shown while the door swings
        public bool locked;
        public string areaPath = "";            // APCs: the area they power when it is not their own tile's (areastring)
        public int dir = 2;                     // DM dir (atmospherics: where the nodes point)
        public int layer;                       // piping layer 1..3
        public bool on;
        public float pressure;                  // target / external pressure bound, kPa
        public string gas = "";                 // filters: filtered gas; canisters and miners: what they hold
        public bool flipped;
    }
    [Serializable] public class StationLight { public int x; public int y; public float range; public string color; public float power; public bool fixture; public int dir; }

    [Serializable] public class StationStepSet { public string kind; public int[] cells = new int[0]; }

    [Serializable]
    public class StationGhostRole
    {
        public string type, name, @short, flavour, important, role, species, mob;
        public int x, y, uses = 1;
        public string[] slots = new string[0], items = new string[0];
    }

    /// <summary>Planet types and biomes (Celadon / Shiptest planet_generator and /datum/biome): StationSim.Planetoid.</summary>
    [Serializable] public class StationPlanets { public int[] sheets = new int[0]; public StationPlanetType[] types = new StationPlanetType[0]; public StationBiome[] biomes = new StationBiome[0]; public StationEdgeSet[] edges = new StationEdgeSet[0]; public int[] prioFull = new int[0], prioValue = new int[0]; }
    /// <summary>A smoothed ground's edges (tg SMOOTH_BITMASK states with see-through borders): full sprite, junction -> sprite.</summary>
    [Serializable] public class StationEdgeSet { public int full, prio; public int[] masks = new int[0], sprites = new int[0]; }
    [Serializable]
    public class StationPlanetType
    {
        public string id, name, desc, air;
        public int weight;
        public float zoom, mountain;
        public string[] table = new string[0], cave = new string[0], extraMobs = new string[0];   // table: 6 heat x 5 humidity, cave: 4 x 5
        public int[] extraMobW = new int[0];
        public int[] rockMask = new int[0], rockSprite = new int[0];   // the world's rock: tg SMOOTH_BITMASK junction -> sprite
    }
    [Serializable]
    public class StationBiome
    {
        public string id;
        public bool cave;
        public int[] turfs = new int[0], turfW = new int[0], turfKind = new int[0];   // kind: 0 ground, 1 lava, 2 water
        public string[] turfStep = new string[0];   // the footsteps on each ground (BM footstep families)
        public int[] flora = new int[0], floraW = new int[0], floraPx = new int[0], floraPy = new int[0];
        public string[] floraType = new string[0], mobs = new string[0];
        public bool[] floraDense = new bool[0];
        public int[] mobW = new int[0];
        public float floraChance, mobChance;
    }

    [Serializable]
    public class StationObject
    {
        public int x;
        public int y;
        public int s;
        public int over = -1;   // seats: the part drawn over whoever sits in it (BM armrest / behind overlay)
        public float px;
        public float py;
        public float layer;
        public bool dense;
        public string kind;
        public string type;
        public string name;
        public int dir;

        internal StationObject Copy() { return (StationObject)MemberwiseClone(); }
    }

    [Serializable]
    public class StationDoor
    {
        public int x;
        public int y;
        public string name;
        public string type;
        public int closed;
        public int open;
        public int[] access = new int[0];
        public int[] oneAccess = new int[0];
        public bool windoor;
        public int dir;
        public string kind = "airlock";         // airlock | windoor | shutter (blast doors and shutters: buttons only)
        public int[] anim = new int[0];         // opening frames; closing plays them backwards
        public bool startOpen;
        public string id = "";
        public int spanX;                       // multi-tile airlocks also cover (x + spanX, y + spanY)
        public int spanY;
        public int cycleDir;                    // BM cyclelink_helper: the linked airlock lies this way (1 N, 2 S, 4 E, 8 W)
    }

    /// <summary>One smoothing wall icon: the sprite for each of the 256 combinations of its 8 neighbours
    /// (bit k = neighbour k of StationSim.SmoothN8 is a wall).</summary>
    [Serializable]
    public class SmoothSet
    {
        public string icon;
        public int[] sprites = new int[0];
    }

    /// <summary>One copy of a BM hotel room template on the map: where it lies, where you land, its doors (x, y pairs),
    /// its category and the preview picture (Resources/Stations/&lt;station&gt;/hotel_&lt;id&gt;).</summary>
    [Serializable]
    public class HoloProgram
    {
        public string id, name;
        public bool restricted;
        public int x, y, w, h;
    }

    [Serializable]
    public class HotelRoom
    {
        public string id, name, category, preview;
        public int copy, x, y, w, h, landX, landY;
        public int[] doors = new int[0];
    }

    /// <summary>A structure a stack recipe can build that the map has none of (import_station.py templates).</summary>
    [Serializable]
    public class StructureTemplate
    {
        public string type, name, kind, cls;
        public int s = -1, spriteOpen = -1, spriteBody = -1, dir = 2;
        public bool dense;
        public float layer;
    }

    /// <summary>Station converted from a BlueMoon map by Tools/import_station.py.</summary>
    [Serializable]
    public class StationFile
    {
        public int version;
        public string name;
        public string source;
        public int width;
        public int height;
        public int[] turfKind = new int[0];
        public int[] turfSprite = new int[0];
        public int[] turfSmooth = new int[0];               // wall tiles: index into smoothSets, -1 for none
        public SmoothSet[] smoothSets = new SmoothSet[0];
        public StructureTemplate[] templates = new StructureTemplate[0];
        /// <summary>BM Hilbert's hotel rooms (import_station stamp_hotel): every template laid several times in a band of its own.</summary>
        public HotelRoom[] hotel = new HotelRoom[0];
        public HoloProgram[] holodeck = new HoloProgram[0];   // BM holodeck programs laid out by import_station.py
        /// <summary>The Resources folder it was loaded from (Stations/&lt;id&gt;): the hotel previews lie beside it.</summary>
        [NonSerialized] public string StationId;
        public int[] area = new int[0];
        public StationArea[] areas = new StationArea[0];
        public StationSprite[] sprites = new StationSprite[0];
        public StationObject[] objects = new StationObject[0];
        public StationDoor[] doors = new StationDoor[0];
        public StationSpawn[] spawns = new StationSpawn[0];
        public StationPoint[] latejoin = new StationPoint[0];
        public StationItemSpawn[] items = new StationItemSpawn[0];
        public StationMachine[] machines = new StationMachine[0];
        public StationLight[] lights = new StationLight[0];
        public TypeDesc[] descs = new TypeDesc[0];
        public StationRotation[] rotations = new StationRotation[0];
        public StationCable[] cables = new StationCable[0];
        public StationTerminal[] terminals = new StationTerminal[0];
        public int[] plating = new int[0];        // tiles of bare plating: cables under them are visible
        public StationPipe[] pipes = new StationPipe[0];
        public StationDisposal[] disposals = new StationDisposal[0];
        public StationRect thunderhome = new StationRect { x = -1, y = -1 };
        public StationAsteroid asteroid = new StationAsteroid();
        public StationSector[] sectors = new StationSector[0];
        public StationPlanets planets;
        public StationGhostRole[] ghostRoles = new StationGhostRole[0];
        public StationStepSet[] steps = new StationStepSet[0];   // tiles by BM footstep family (wood, carpet, grass, sand, water, lava, catwalk)   // BM ghost-role spawners on the maps (StationSim.GhostRoles)   // the planetoid's types and biomes (Tools/import_planets.py, Celadon's generators)
        public StationTankTurf[] tankTurfs = new StationTankTurf[0];
        public StationShuttle[] shuttles = new StationShuttle[0];
        public int spaceHeight;                                    // rows of open space; the isolated levels lie above
        public StationNamedPoint[] levelPoints = new StationNamedPoint[0];
        public StationLadder[] ladders = new StationLadder[0];
        public int[] pool = new int[0];                            // BM /turf/open/pool tiles (StationSim.Pool)
        public int[] lava = new int[0];                            // lava and chasms (Lavaland): deadly to step on
        public int[] planetary = new int[0];
        public StationMob[] mobs = new StationMob[0];                       // tiles with Lavaland's air (BM LAVALAND_DEFAULT_ATMOS)

        public const int TurfSpace = 0, TurfFloor = 1, TurfWall = 2;

        /// <summary>A copy whose turfs and objects a shift can change without touching the cached station.</summary>
        public StationFile CloneForShift()
        {
            StationFile f = (StationFile)MemberwiseClone();
            f.turfKind = (int[])turfKind.Clone();
            f.turfSprite = (int[])turfSprite.Clone();
            f.plating = (int[])plating.Clone();
            f.objects = Array.ConvertAll(objects, o => o.Copy());
            return f;
        }

        public static StationFile Load(string stationId)
        {
            TextAsset text = Resources.Load<TextAsset>("Stations/" + stationId + "/station");
            if (text == null) throw new Exception("Нет данных станции Resources/Stations/" + stationId + "/station.json. Запустите Tools/import_station.py.");
            StationFile f = JsonUtility.FromJson<StationFile>(text.text);
            f.StationId = stationId;
            int n = f.width * f.height;
            if (f.turfKind.Length != n || f.turfSprite.Length != n || f.area.Length != n)
                throw new Exception("Повреждены данные станции " + stationId);
            return f;
        }
    }

    /// <summary>Sprites of a converted station, cut from its atlas sheets on demand.</summary>
    public class StationAtlas
    {
        readonly StationFile file;
        readonly Texture2D[] sheets;
        readonly Dictionary<int, Sprite> cache = new Dictionary<int, Sprite>();

        public StationAtlas(StationFile file, string stationId)
        {
            this.file = file;
            List<Texture2D> list = new List<Texture2D>();
            for (int i = 0; ; i++)
            {
                Texture2D t = Resources.Load<Texture2D>("Stations/" + stationId + "/atlas_" + i);
                if (t == null) break;
                t.filterMode = FilterMode.Point;
                t.wrapMode = TextureWrapMode.Clamp;
                list.Add(t);
            }
            // runtime art (TileArt: ground blends, scattered details, re-smoothed shuttle hulls): sheets of its own after the
            // station's, made empty here so the renderer's materials exist for them from the start
            firstRuntimeSheet = list.Count;
            for (int i = 0; i < RuntimeSheets; i++)
            {
                Texture2D rt = new Texture2D(RuntimeSize, RuntimeSize, TextureFormat.RGBA32, false);
                rt.name = "runtime_art_" + i;
                rt.filterMode = FilterMode.Point;
                rt.wrapMode = TextureWrapMode.Clamp;
                rt.SetPixels32(new Color32[RuntimeSize * RuntimeSize]);
                rt.Apply(false);
                list.Add(rt);
            }
            sheets = list.ToArray();
            runtimeBase = file.sprites.Length;
            // HD versions rendered in Blender from these sprites (Tools/doors_hd.py): doors, machines, closets, furniture
            TextAsset hdj = Resources.Load<TextAsset>("Stations/" + stationId + "/hd");
            if (hdj != null)
            {
                HdFile hf = JsonUtility.FromJson<HdFile>(hdj.text);
                hdScale = Mathf.Max(1, hf.scale);
                hdSheets = new Texture2D[Mathf.Max(1, hf.sheets)];
                for (int i = 0; i < hdSheets.Length; i++)
                {
                    hdSheets[i] = Resources.Load<Texture2D>("Stations/" + stationId + "/hd_" + i);
                    if (hdSheets[i] == null) continue;
                    hdSheets[i].filterMode = FilterMode.Bilinear;
                    hdSheets[i].wrapMode = TextureWrapMode.Clamp;
                }
                foreach (HdFrame fr in hf.frames)
                    if (fr.sheet < hdSheets.Length && hdSheets[fr.sheet] != null && fr.x + fr.w <= hdSheets[fr.sheet].width && fr.y + fr.h <= hdSheets[fr.sheet].height)
                    { hdRects[fr.id] = new Rect(fr.x, fr.y, fr.w, fr.h); hdSheetOf[fr.id] = fr.sheet; }
            }
        }

#pragma warning disable 0649   // filled by JsonUtility
        [Serializable] class HdFrame { public int id, sheet, x, y, w, h; }
#pragma warning restore 0649
        [Serializable] class HdFile { public int scale = 4; public int sheets = 1; public HdFrame[] frames = new HdFrame[0]; }
        Texture2D[] hdSheets;
        int hdScale = 4;
        readonly Dictionary<int, Rect> hdRects = new Dictionary<int, Rect>();
        readonly Dictionary<int, int> hdSheetOf = new Dictionary<int, int>();
        readonly Dictionary<int, Sprite> hdCache = new Dictionary<int, Sprite>();

        /// <summary>The detailed (Blender-rendered) version of a sprite when there is one, else the sprite itself.</summary>
        public Sprite GetHD(int id)
        {
            Rect r;
            if (hdSheets == null || !hdRects.TryGetValue(id, out r)) return Get(id);
            Sprite s;
            if (hdCache.TryGetValue(id, out s)) return s;
            s = Sprite.Create(hdSheets[hdSheetOf[id]], r, Vector2.zero, 32f * hdScale, 0, SpriteMeshType.FullRect);
            hdCache[id] = s;
            return s;
        }

        public int HdFrames { get { return hdRects.Count; } }
        public int HdScale { get { return hdScale; } }
        public int HdSheetCount { get { return hdSheets != null ? hdSheets.Length : 0; } }
        public Texture2D HdSheet(int i) { return hdSheets[i]; }

        /// <summary>The HD rect of a sprite (sheet = its HD sheet index), when it has one.</summary>
        public bool TryHd(int id, out StationSprite r)
        {
            Rect rr;
            r = null;
            if (hdSheets == null || !hdRects.TryGetValue(id, out rr)) return false;
            r = new StationSprite { sheet = hdSheetOf[id], x = (int)rr.x, y = (int)rr.y, w = (int)rr.width, h = (int)rr.height };
            return true;
        }

        // ------------------------------------------------------------ runtime art

        const int RuntimeSheets = 2, RuntimeSize = 2048, Cell = 32;
        readonly int firstRuntimeSheet, runtimeBase;
        int runtimeUsed;
        bool runtimeDirty;
        readonly List<StationSprite> runtimeSprites = new List<StationSprite>();
        readonly Dictionary<int, Color32[]> pixelCache = new Dictionary<int, Color32[]>();
        public readonly Dictionary<long, int> RuntimeKeys = new Dictionary<long, int>();
        /// <summary>The art made while the game runs (TileArt); kept with the atlas across shifts.</summary>
        public object Art;

        /// <summary>A 32x32 sprite made at run time (bottom row first): its id, or -1 when the runtime sheets are full.</summary>
        public int AddRuntime(Color32[] px)
        {
            int perRow = RuntimeSize / Cell, perSheet = perRow * perRow;
            if (runtimeUsed >= perSheet * RuntimeSheets) return -1;
            int sheet = firstRuntimeSheet + runtimeUsed / perSheet, k = runtimeUsed % perSheet;
            int x = (k % perRow) * Cell, y = (k / perRow) * Cell;
            sheets[sheet].SetPixels32(x, y, Cell, Cell, px);
            runtimeUsed++;
            runtimeDirty = true;
            StationSprite r = new StationSprite { sheet = sheet, x = x, y = y, w = Cell, h = Cell };
            runtimeSprites.Add(r);
            int id = runtimeBase + runtimeSprites.Count - 1;
            pixelCache[id] = px;
            return id;
        }

        /// <summary>Sends the runtime art made since the last call to the GPU.</summary>
        public void ApplyRuntime()
        {
            if (!runtimeDirty) return;
            runtimeDirty = false;
            for (int i = firstRuntimeSheet; i < sheets.Length; i++) sheets[i].Apply(false);
        }

        /// <summary>The one-tile part of a sprite: a tg smoothing ground's 70x70 state (its edges hanging 19 pixels over
        /// the neighbours) gives its middle 32x32, any other sprite its own rect.</summary>
        public StationSprite TileRect(int id)
        {
            StationSprite r = Rect(id);
            if (r.w <= Cell && r.h <= Cell) return r;
            return new StationSprite { sheet = r.sheet, x = r.x + (r.w - Cell) / 2, y = r.y + (r.h - Cell) / 2, w = Mathf.Min(Cell, r.w), h = Mathf.Min(Cell, r.h) };
        }

        /// <summary>The pixels of a sprite's one-tile part (TileRect), 32x32 bottom row first.</summary>
        public Color32[] TilePixels(int id)
        {
            if (!Valid(id)) return null;
            StationSprite r = Rect(id);
            if (r.w == Cell && r.h == Cell) return Pixels(id);
            Color32[] px;
            if (tilePixelCache.TryGetValue(id, out px)) return px;
            StationSprite t = TileRect(id);
            Texture2D tex = sheets[t.sheet];
            if (!tex.isReadable || t.w != Cell || t.h != Cell) return null;
            Color[] c = tex.GetPixels(t.x, t.y, Cell, Cell);
            px = new Color32[c.Length];
            for (int i = 0; i < c.Length; i++) px[i] = c[i];
            tilePixelCache[id] = px;
            return px;
        }
        readonly Dictionary<int, Color32[]> tilePixelCache = new Dictionary<int, Color32[]>();

        /// <summary>A sprite's pixels (bottom row first), read once from its sheet.</summary>
        public Color32[] Pixels(int id)
        {
            Color32[] px;
            if (pixelCache.TryGetValue(id, out px)) return px;
            if (!Valid(id)) return null;
            StationSprite r = Rect(id);
            Texture2D t = sheets[r.sheet];
            if (!t.isReadable) return null;
            Color[] c = t.GetPixels(r.x, r.y, r.w, r.h);
            px = new Color32[c.Length];
            for (int i = 0; i < c.Length; i++) px[i] = c[i];
            pixelCache[id] = px;
            return px;
        }

        public int SheetCount { get { return sheets.Length; } }
        public Texture2D Sheet(int i) { return sheets[i]; }

        public bool Valid(int id)
        {
            if (id >= runtimeBase && runtimeBase > 0) return id - runtimeBase < runtimeSprites.Count;
            return id >= 0 && id < file.sprites.Length && file.sprites[id].sheet < sheets.Length;
        }
        public StationSprite Rect(int id) { return id >= runtimeBase && runtimeBase > 0 ? runtimeSprites[id - runtimeBase] : file.sprites[id]; }

        public Sprite Get(int id)
        {
            if (!Valid(id)) return null;
            Sprite s;
            if (cache.TryGetValue(id, out s)) return s;
            StationSprite r = Rect(id);
            s = Sprite.Create(sheets[r.sheet], new Rect(r.x, r.y, r.w, r.h), Vector2.zero, 32f, 0, SpriteMeshType.FullRect);
            cache[id] = s;
            return s;
        }
    }
}
