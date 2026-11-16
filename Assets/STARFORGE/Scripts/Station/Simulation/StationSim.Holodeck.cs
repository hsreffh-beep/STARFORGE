using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM holodeck (code/modules/holodeck). The program areas of CentCom.dmm (/area/holodeck/rec_center/*, 9 × 10 tiles
    /// each) are laid out in a band of their own by Tools/import_station.py ("holodeck"). The control console loads one
    /// into the station's /area/holodeck/rec_center tile by tile from its lower left corner (area_copy
    /// copy_contents_to): turfs, structures and items; whatever the last program made is derezzed first. Loading takes
    /// HOLODECK_CD 2.5 s between programs. Restricted programs (burn test, wildlife, bunker, emergency medical,
    /// anthophila, refuel) are listed only on an emagged console. Holo items carried out of the holodeck derez unless the
    /// console is emagged. Holo mobs, the program's machines and the atmospheric effects are not copied.
    /// </summary>
    public partial class StationSim
    {
        int holoArea = -1;
        Int2 holoMin = new Int2(-1, -1);
        public HoloProgram HoloLoaded;
        float holoReady;
        readonly List<int> holoObjects = new List<int>();
        readonly List<ItemEntity> holoItems = new List<ItemEntity>();
        readonly Dictionary<int, int[]> holoTurfBackup = new Dictionary<int, int[]>();   // the room's own turfs

        /// <summary>A program tile taken off the map: its turf, its structures and its items.</summary>
        class HoloTile { public int Kind, Sprite, Smooth; public readonly List<StationObject> Objects = new List<StationObject>(); public readonly List<KeyValuePair<ItemDef, Vector2>> Items = new List<KeyValuePair<ItemDef, Vector2>>(); }
        readonly Dictionary<string, HoloTile[,]> holoStash = new Dictionary<string, HoloTile[,]>();

        public bool HasHolodeck { get { return holoArea >= 0 && Map.File.holodeck != null && Map.File.holodeck.Length > 0; } }

        void InitHolodeck()
        {
            StationFile f = Map.File;
            if (f.holodeck == null || f.holodeck.Length == 0) return;
            holoArea = System.Array.FindIndex(f.areas, a => a.path == "/area/holodeck/rec_center");
            if (holoArea < 0) return;
            int minX = int.MaxValue, minY = int.MaxValue;
            for (int i = 0; i < f.area.Length; i++)
                if (f.area[i] == holoArea) { Int2 c = Map.FromIndex(i); minX = Mathf.Min(minX, c.x); minY = Mathf.Min(minY, c.y); }
            if (minX == int.MaxValue) { holoArea = -1; return; }
            holoMin = new Int2(minX, minY);
            // the programs are read into memory and their band becomes void: no teleport, event or wanderer can end up there
            foreach (HoloProgram p in f.holodeck)
            {
                HoloTile[,] t = new HoloTile[p.w, p.h];
                for (int dx = 0; dx < p.w; dx++)
                    for (int dy = 0; dy < p.h; dy++)
                    {
                        Int2 c = new Int2(p.x + dx, p.y + dy);
                        if (!Map.InBounds(c.x, c.y)) continue;
                        int i = Map.Index(c.x, c.y);
                        HoloTile h = new HoloTile { Kind = f.turfKind[i], Sprite = f.turfSprite[i], Smooth = f.turfSmooth.Length == f.turfKind.Length ? f.turfSmooth[i] : -1 };
                        foreach (int k in new List<int>(Map.ObjectsAt(c.x, c.y)))
                        {
                            if (Map.Removed[k]) continue;
                            StationObject o = f.objects[k];
                            if (o.kind != "machine" && o.kind != "computer" && o.kind != "closet") h.Objects.Add(o);
                            Map.RemoveObject(k);
                        }
                        List<ItemEntity> items = ItemsAt(c);
                        if (items != null)
                            foreach (ItemEntity e in items.ToArray()) { h.Items.Add(new KeyValuePair<ItemDef, Vector2>(e.Def, e.Pos - new Vector2(c.x, c.y))); Destroy(e); }
                        t[dx, dy] = h;
                        SetTurf(c, StationFile.TurfWall, false);
                        f.turfSprite[i] = -1;
                        if (f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth[i] = -1;
                    }
                holoStash[p.id] = t;
            }
        }

        /// <summary>The programs the console lists (restricted ones only when emagged).</summary>
        public List<HoloProgram> HoloPrograms(Machine console)
        {
            List<HoloProgram> l = new List<HoloProgram>();
            if (!HasHolodeck) return l;
            foreach (HoloProgram p in Map.File.holodeck)
                if (p.id != "offline" && (!p.restricted || (console != null && console.Emagged))) l.Add(p);
            return l;
        }

        /// <summary>derez: what the running program made disappears.</summary>
        void HoloDerez()
        {
            foreach (int k in holoObjects) Map.RemoveObject(k);
            holoObjects.Clear();
            foreach (ItemEntity e in holoItems) if (Items.Contains(e)) Destroy(e);
            holoItems.Clear();
        }

        /// <summary>load_program: the room's tiles take the program's turfs, structures and items.</summary>
        public string LoadHoloProgram(Machine console, string id)
        {
            if (!HasHolodeck) return "Голодек не найден.";
            if (console != null && !Powered(console)) return "Нет питания.";
            if (Elapsed < holoReady) return "Проектор ещё перезаряжается.";
            HoloProgram p = System.Array.Find(Map.File.holodeck, x => x.id == id);
            if (p == null || (p.restricted && (console == null || !console.Emagged))) return "Такой программы нет.";
            holoReady = Elapsed + 2.5f;   // HOLODECK_CD 25
            HoloDerez();
            StationFile f = Map.File;
            HoloTile[,] st;
            if (!holoStash.TryGetValue(p.id, out st)) return "Программа повреждена.";
            for (int dx = 0; dx < p.w; dx++)
                for (int dy = 0; dy < p.h; dy++)
                {
                    Int2 dst = new Int2(holoMin.x + dx, holoMin.y + dy);
                    HoloTile h = st[dx, dy];
                    if (h == null || !Map.InBounds(dst.x, dst.y)) continue;
                    int di = Map.Index(dst.x, dst.y);
                    if (f.area[di] != holoArea) continue;
                    if (!holoTurfBackup.ContainsKey(di)) holoTurfBackup[di] = new[] { f.turfKind[di], f.turfSprite[di], f.turfSmooth.Length == f.turfKind.Length ? f.turfSmooth[di] : -1 };
                    if (f.turfKind[di] != h.Kind) SetTurf(dst, h.Kind, false);
                    f.turfSprite[di] = h.Sprite;
                    if (f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth[di] = h.Smooth;
                    foreach (StationObject o in h.Objects)
                    {
                        StationObject n = new StationObject { type = o.type, kind = o.kind, name = o.name, s = o.s, over = o.over, layer = o.layer, dense = o.dense, dir = o.dir, px = o.px, py = o.py, x = dst.x, y = dst.y };
                        holoObjects.Add(Map.AddObject(n));
                    }
                    foreach (KeyValuePair<ItemDef, Vector2> it in h.Items) holoItems.Add(SpawnItem(it.Key, new Vector2(dst.x, dst.y) + it.Value, true));
                    Map.RecomputeCell(dst.x, dst.y);
                    if (ObjectsChanged != null) ObjectsChanged(dst);
                }
            if (objIntegrity != null && objIntegrity.Length < f.objects.Length) System.Array.Resize(ref objIntegrity, f.objects.Length);
            HoloLoaded = p;
            if (console != null) Sfx("button", console.Center);
            return "Голодек: программа «" + p.name + "» загружена.";
        }

        /// <summary>process(): holo items carried out of the holodeck derez (not on an emagged console).</summary>
        void TickHolodeck()
        {
            if (holoItems.Count == 0) return;
            Machine console = machinesByClass("holodeck").Count > 0 ? machinesByClass("holodeck")[0] : null;
            if (console != null && console.Emagged) return;
            for (int i = holoItems.Count - 1; i >= 0; i--)
            {
                ItemEntity e = holoItems[i];
                if (!Items.Contains(e)) { holoItems.RemoveAt(i); continue; }
                Vector2 at = e.Holder != null ? e.Holder.Position : e.Pos;
                Int2 c = Cell(at);
                if (Map.InBounds(c.x, c.y) && Map.File.area[Map.Index(c.x, c.y)] == holoArea) continue;
                Destroy(e);
                holoItems.RemoveAt(i);
            }
        }

        public bool IsHoloItem(ItemEntity e) { return holoItems.Contains(e); }
    }
}
