using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class ItemDef
    {
        public string type;
        public string name;
        public string desc;
        public int s;
        public string kind;
        public string caliber = "", magType = "";
        public int maxAmmo;
        public bool internalMag;
        public string tool;
        public int force;
        public int wclass;
        public string slot;
        public bool pressureProof;
        public string material;
        public int stack;
        public int rating;
        public bool anchored;      // can't be picked up (Hilbert's hotel and the like)
        public string worn = "";   // Resources/Characters strip drawn on the body when worn
        public int sOn = -1;       // sprite while switched on (stun baton "_active"; Tools/import_chargers.py)
        public int[] anim = new int[0];      // BM animated icon_state: the sprite of each frame (Tools/import_item_anims.py)
        public float[] delays = new float[0];   // deciseconds each frame shows
        public float smokeTime;       // cigarettes: BM smoketime, 2 s ticks it burns (Tools/import_smokables.py)
        public string butt = "";      // cigarettes: BM type_butt
        public string wornAlt = "";   // jumpsuits rolled down
        public int throwforce;
        public bool sharp;            // cuts: wounds bleed
        public int[] armor = new int[3];   // melee, bullet, laser, rad (percent; rad from Tools/import_radarmor.py)
        public float volume, transfer, reagentAmount;   // BM reagent containers: capacity, units per sip or pour, what is inside at start
        public string reagent = "";
        public string bloodType = "";   // blood packs: BM blood_type ("random": picked at spawn; Tools/import_medical.py)
        public ReagentAmount[] reagents = new ReagentAmount[0];   // BM list_reagents
        public ReagentAmount[] grind = new ReagentAmount[0];      // BM grind_results (All-In-One Grinder)
        public ReagentAmount[] juice = new ReagentAmount[0];      // BM juice_results
        public string distill = "";   // BM grown distill_reagent (the plumbing fermenter)
        public float bite;            // food: units per bite (BM bitesize)
        public string trash = "";     // food: what is left after the last bite (plate, wrapper, stick)
        public string text = "";      // pre-written paper (BM default_raw_text, plain lines)
        public string ink = "";       // pens: the colour they write in
        public string stampMark = ""; // rubber stamps: the mark they leave (on_paper_icon_state)
        public float slowdown;
        public int flashProtect;    // BM flash_protect: sunglasses 1, welding masks 2
        public string verb = "";      // BM attack_verb, in Russian
        public int storage;           // slots of a storage item
        public int storageClass;      // largest w_class it takes
        public string[] contents = new string[0];   // PopulateContents

        public bool Is(string prefix) { return type == prefix || type.StartsWith(prefix + "/"); }
    }

    [Serializable] public class MaterialAmount { public string id; public int amount; }

    [Serializable]
    public class DesignDef
    {
        public string id;
        public string name;
        public string desc;
        public string[] build = new string[0];
        public MaterialAmount[] materials = new MaterialAmount[0];
        public string path;
        public string category;
        public string[] departments = new string[0];
        public float time;

        public bool BuiltBy(string machine) { return Array.IndexOf(build, machine) >= 0; }
        public bool ForDepartment(string dept)
        {
            if (departments.Length == 0 || string.IsNullOrEmpty(dept) || dept == "Unidentified") return true;
            string want = dept.ToLowerInvariant();
            if (want == "cargo") want = "supply";   // BM DEPARTMENTAL_FLAG_CARGO
            foreach (string d in departments) if (d == "all" || d == want) return true;
            return false;
        }
        public int TotalMaterial { get { int n = 0; foreach (MaterialAmount m in materials) n += m.amount; return n; } }
    }

    [Serializable]
    public class TechNode
    {
        public string id;
        public string name;
        public string desc;
        public string[] prereqs = new string[0];
        public string[] designs = new string[0];
        public int cost;
        public bool starting;
    }

    [Serializable] public class QuirkDef { public string id; public string name; public string desc; public int value; }

    [Serializable]
    public class AccessoryDef
    {
        public string id;
        public string group;
        public string groupName;
        public string name;
        public bool matrixed;
        public string behind;
        public string front;
    }

    [Serializable] public class BodyDef { public string id; public string name; public string sprite; }

    [Serializable] class ItemFile { public ItemDef[] items = new ItemDef[0]; public StationSprite[] sprites = new StationSprite[0]; }
    [Serializable] class ResearchFile { public TechNode[] nodes = new TechNode[0]; public DesignDef[] designs = new DesignDef[0]; }
    [Serializable] class QuirkFile { public QuirkDef[] quirks = new QuirkDef[0]; }
    [Serializable] class AccessoryFile { public AccessoryDef[] accessories = new AccessoryDef[0]; }
    [Serializable] class BodyFile { public BodyDef[] bodies = new BodyDef[0]; }

    /// <summary>Items, research, quirks and body accessories converted from BlueMoon (Tools/import_content.py).</summary>
    public class ContentDB
    {
        public readonly List<ItemDef> Items = new List<ItemDef>();
        public readonly List<TechNode> Nodes = new List<TechNode>();
        public readonly List<DesignDef> Designs = new List<DesignDef>();
        public readonly List<QuirkDef> Quirks = new List<QuirkDef>();
        public readonly List<AccessoryDef> Accessories = new List<AccessoryDef>();
        public readonly List<BodyDef> Bodies = new List<BodyDef>();
        readonly Dictionary<string, ItemDef> itemByType = new Dictionary<string, ItemDef>();
        readonly Dictionary<string, DesignDef> designById = new Dictionary<string, DesignDef>();
        readonly Dictionary<string, TechNode> nodeById = new Dictionary<string, TechNode>();
        StationSprite[] itemRects = new StationSprite[0];
        Texture2D[] itemSheets = new Texture2D[0];
        readonly Dictionary<int, Sprite> spriteCache = new Dictionary<int, Sprite>();

        static ContentDB instance;
        public static ContentDB Instance { get { if (instance == null) instance = Load(); return instance; } }

        static T Read<T>(string path) where T : class
        {
            TextAsset t = Resources.Load<TextAsset>(path);
            if (t == null) { Debug.LogError("STARFORGE: missing Resources/" + path); return null; }
            return JsonUtility.FromJson<T>(t.text);
        }

        static ContentDB Load()
        {
            ContentDB db = new ContentDB();
            ItemFile items = Read<ItemFile>("Data/items");
            if (items != null)
            {
                foreach (ItemDef i in items.items)
                {
                    if (ContentFilter.IsAdult(i.type, i.name)) continue;   // adult content from the legacy bulk import is not registered here
                    db.Items.Add(i);
                    db.itemByType[i.type] = i;
                }
                db.itemRects = items.sprites;
            }
            List<Texture2D> sheets = new List<Texture2D>();
            for (int i = 0; ; i++)
            {
                Texture2D t = Resources.Load<Texture2D>("Items/atlas_" + i);
                if (t == null) break;
                t.filterMode = FilterMode.Point;
                sheets.Add(t);
            }
            db.itemSheets = sheets.ToArray();
            db.LoadPorted();
            foreach (ItemDef adult in AdultCatalog.CreateItems())
            {
                db.Items.Add(adult);
                db.itemByType.Add(adult.type, adult);
            }
            db.ApplyTexturePack();
            ResearchFile r = Read<ResearchFile>("Data/research");
            if (r != null)
            {
                db.Nodes.AddRange(r.nodes);
                db.Designs.AddRange(r.designs);
                foreach (DesignDef d in r.designs) db.designById[d.id] = d;
                foreach (TechNode n in r.nodes) db.nodeById[n.id] = n;
            }
            QuirkFile q = Read<QuirkFile>("Data/quirks");
            if (q != null) db.Quirks.AddRange(q.quirks);
            AccessoryFile a = Read<AccessoryFile>("Data/accessories");
            if (a != null) db.Accessories.AddRange(a.accessories);
            BodyFile b = Read<BodyFile>("Data/characters");
            if (b != null && b.bodies != null) db.Bodies.AddRange(b.bodies);
            return db;
        }

        [System.Serializable] class PortedItem : ItemDef { public string icon; }
        [System.Serializable] class PortedFile { public PortedItem[] items = new PortedItem[0]; }

        /// <summary>Items ported from the other source trees (WhiteMoon, SierraBay12, Celadon: Resources/Data/ported_items.json):
        /// their icons, SpriteLibrary strips, copied onto an item sheet of their own made here.</summary>
        void LoadPorted()
        {
            PortedFile pf = Read<PortedFile>("Data/ported_items");
            if (pf == null || pf.items.Length == 0) return;
            const int size = 512, cell = 32;
            Texture2D sheet = new Texture2D(size, size, TextureFormat.RGBA32, false);
            sheet.filterMode = FilterMode.Point;
            sheet.wrapMode = TextureWrapMode.Clamp;
            sheet.SetPixels32(new Color32[size * size]);
            int sheetIndex = itemSheets.Length, n = 0;
            List<StationSprite> rects = new List<StationSprite>(itemRects);
            foreach (PortedItem p in pf.items)
            {
                if (itemByType.ContainsKey(p.type) || ContentFilter.IsAdult(p.type, p.name)) continue;
                int w = 0, h = 0;
                Color32[] px = string.IsNullOrEmpty(p.icon) ? null : SpriteLibrary.Pixels(p.icon, out w, out h);
                int keepS = p.s;   // an item with no icon of its own may name a station sheet sprite ("s") to share
                p.s = -1;
                if (px == null && keepS > 0) p.s = keepS;
                if (px != null && w >= cell && h >= cell && n < (size / cell) * (size / cell))
                {
                    int x = (n % (size / cell)) * cell, y = (n / (size / cell)) * cell;
                    Color32[] c = new Color32[cell * cell];
                    for (int yy = 0; yy < cell; yy++) for (int xx = 0; xx < cell; xx++) c[xx + yy * cell] = px[xx + (h - cell + yy) * w];
                    sheet.SetPixels32(x, y, cell, cell, c);
                    rects.Add(new StationSprite { sheet = sheetIndex, x = x, y = y, w = cell, h = cell });
                    p.s = rects.Count - 1;
                    n++;
                }
                Items.Add(p);
                itemByType[p.type] = p;
            }
            sheet.Apply(false);
            List<Texture2D> sh = new List<Texture2D>(itemSheets);
            sh.Add(sheet);
            itemSheets = sh.ToArray();
            itemRects = rects.ToArray();
        }

        void ApplyTexturePack()
        {
            List<Texture2D> sheets = null;
            List<StationSprite> rects = null;
            Texture2D page = null;
            const int size = 512, cell = 32, columns = size / cell, capacity = columns * columns;
            foreach (ItemDef item in Items)
            {
                if (TexturePack.Texture("worn", item.type) != null) item.worn = TexturePack.WornPrefix + item.type;
                Texture2D icon = TexturePack.Texture("icon", item.type);
                if (icon == null) continue;
                if (sheets == null)
                {
                    sheets = new List<Texture2D>(itemSheets);
                    rects = new List<StationSprite>(itemRects);
                }
                int position = (rects.Count - itemRects.Length) % capacity;
                if (position == 0)
                {
                    if (page != null) page.Apply(false);
                    page = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                    sheets.Add(page);
                }
                int x = position % columns * cell, y = position / columns * cell;
                page.SetPixels32(x, y, cell, cell, icon.GetPixels32());
                item.s = rects.Count;
                item.sOn = -1;
                item.anim = Array.Empty<int>();
                rects.Add(new StationSprite { sheet = sheets.Count - 1, x = x, y = y, w = cell, h = cell });
            }
            if (page == null) return;
            page.Apply(false);
            itemSheets = sheets.ToArray();
            itemRects = rects.ToArray();
        }

        public ItemDef Item(string type)
        {
            ItemDef d;
            return type != null && itemByType.TryGetValue(type, out d) ? d : null;
        }

        /// <summary>First item whose type equals or starts with the prefix.</summary>
        public ItemDef ItemLike(string prefix)
        {
            ItemDef d = Item(prefix);
            if (d != null) return d;
            foreach (ItemDef i in Items) if (i.type.StartsWith(prefix + "/")) return i;
            return null;
        }

        public DesignDef Design(string id) { DesignDef d; return id != null && designById.TryGetValue(id, out d) ? d : null; }
        public TechNode Node(string id) { TechNode n; return id != null && nodeById.TryGetValue(id, out n) ? n : null; }

        public Sprite ItemSprite(ItemDef def)
        {
            if (def == null) return null;
            if (def.s < 0) return AdultCatalog.Icon(def.type);
            if (def.s >= itemRects.Length) return null;
            return SpriteAt(Animated(def) ? ItemFrame(def, Time.time) : def.s);
        }

        Sprite SpriteAt(int idx)
        {
            if (idx < 0 || idx >= itemRects.Length) return null;
            Sprite s;
            if (spriteCache.TryGetValue(idx, out s)) return s;
            StationSprite r = itemRects[idx];
            if (r.sheet >= itemSheets.Length) return null;
            s = Sprite.Create(itemSheets[r.sheet], new Rect(r.x, r.y, r.w, r.h), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            spriteCache[idx] = s;
            return s;
        }

        public static bool Animated(ItemDef d) { return d != null && d.anim != null && d.anim.Length > 1; }

        /// <summary>The frame of a BM animated icon shown at this time (each frame its DMI delay, a tenth of a second each).</summary>
        public int ItemFrame(ItemDef d, float time)
        {
            if (!Animated(d)) return d.s;
            float total = 0f;
            for (int i = 0; i < d.anim.Length; i++) total += i < d.delays.Length ? Mathf.Max(0.1f, d.delays[i]) : 1f;
            float t = (time * 10f) % total;
            for (int i = 0; i < d.anim.Length; i++)
            {
                t -= i < d.delays.Length ? Mathf.Max(0.1f, d.delays[i]) : 1f;
                if (t < 0f) return d.anim[i];
            }
            return d.anim[0];
        }

        public StationSprite ItemFrameRect(ItemDef d, float time)
        {
            int i = ItemFrame(d, time);
            return i >= 0 && i < itemRects.Length ? itemRects[i] : null;
        }

        public Texture2D ItemSheet(int i) { return i < itemSheets.Length ? itemSheets[i] : null; }
        public int ItemSheetCount { get { return itemSheets.Length; } }
        public StationSprite ItemRect(ItemDef def) { return def != null && def.s >= 0 && def.s < itemRects.Length ? itemRects[def.s] : null; }

        /// <summary>The item as it looks now: a switched-on baton shows its active sprite.</summary>
        public StationSprite ItemRect(ItemEntity e)
        {
            if (e != null && e.On && e.Def.sOn >= 0 && e.Def.sOn < itemRects.Length) return itemRects[e.Def.sOn];
            return ItemRect(e != null ? e.Def : null);
        }

        public Sprite ItemSprite(ItemEntity e)
        {
            if (e == null) return null;
            if (!e.On || e.Def.sOn < 0 || e.Def.sOn >= itemRects.Length) return ItemSprite(e.Def);
            Sprite s;
            int key = -2 - e.Def.sOn;
            if (spriteCache.TryGetValue(key, out s)) return s;
            StationSprite r = itemRects[e.Def.sOn];
            if (r.sheet >= itemSheets.Length) return ItemSprite(e.Def);
            s = Sprite.Create(itemSheets[r.sheet], new Rect(r.x, r.y, r.w, r.h), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            spriteCache[key] = s;
            return s;
        }

        public AccessoryDef Accessory(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (AccessoryDef a in Accessories) if (a.id == id) return a;
            return null;
        }

        public BodyDef Body(string id)
        {
            foreach (BodyDef b in Bodies) if (b.id == id) return b;
            return null;
        }

        public QuirkDef Quirk(string id)
        {
            foreach (QuirkDef q in Quirks) if (q.id == id) return q;
            return null;
        }
    }
}
