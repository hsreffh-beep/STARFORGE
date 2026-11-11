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
        public string wornAlt = "";   // jumpsuits rolled down
        public int throwforce;
        public bool sharp;            // cuts: wounds bleed
        public int[] armor = new int[3];   // melee, bullet, laser (percent)
        public float volume, transfer, reagentAmount;   // BM reagent containers: capacity, units per sip or pour, what is inside at start
        public string reagent = "";
        public ReagentAmount[] reagents = new ReagentAmount[0];   // BM list_reagents
        public ReagentAmount[] grind = new ReagentAmount[0];      // BM grind_results (All-In-One Grinder)
        public ReagentAmount[] juice = new ReagentAmount[0];      // BM juice_results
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
            if (departments.Length == 0 || string.IsNullOrEmpty(dept)) return true;
            foreach (string d in departments) if (d == "all" || d == dept) return true;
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
                    if (ContentFilter.IsAdult(i.type, i.name)) continue;   // 18+ is never in the game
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
            if (def == null || def.s < 0 || def.s >= itemRects.Length) return null;
            Sprite s;
            if (spriteCache.TryGetValue(def.s, out s)) return s;
            StationSprite r = itemRects[def.s];
            if (r.sheet >= itemSheets.Length) return null;
            s = Sprite.Create(itemSheets[r.sheet], new Rect(r.x, r.y, r.w, r.h), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            spriteCache[def.s] = s;
            return s;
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
