using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Tables the BM way (structures/tables_racks.dm): a table frame from 2 rods (stack recipe), then one sheet on it makes
    /// the table of that material — metal a table, glass a glass table, plasteel a reinforced one, plasma glass, wood
    /// planks a wooden one (on a wooden frame carpet makes a poker table); a wrench takes a frame back to 2 rods.
    /// Tables smooth into their neighbours of the same kind (BM smoothing): the smoothed sprites the station's own tables
    /// were imported with are learned per type and neighbour pattern, and every table around a change is re-picked.
    /// </summary>
    public partial class StationSim
    {
        public const string TableFrame = "/obj/structure/table_frame";
        static readonly int[] TdX = { -1, 0, 1, -1, 1, -1, 0, 1 }, TdY = { 1, 1, 1, 0, 0, -1, -1, -1 };   // import_station.py N8
        Dictionary<string, Dictionary<int, int>> tableLooks;

        static bool Smooths(StationObject o) { return o.kind == "table" && o.type.StartsWith("/obj/structure/table") && !o.type.StartsWith(TableFrame) && !o.type.Contains("optable") && !o.type.Contains("rolling"); }

        bool TableOfTypeAt(int x, int y, string type)
        {
            if (!Map.InBounds(x, y)) return false;
            foreach (int k in Map.ObjectsAt(x, y)) if (!Map.Removed[k] && Map.File.objects[k].type == type) return true;
            return false;
        }

        int TableMask(int x, int y, string type)
        {
            bool[] c = new bool[8];
            for (int k = 0; k < 8; k++) c[k] = TableOfTypeAt(x + TdX[k], y + TdY[k], type);
            // a diagonal only counts when both sides beside it connect (as the importer cut them)
            if (!(c[1] && c[3])) c[0] = false;
            if (!(c[1] && c[4])) c[2] = false;
            if (!(c[6] && c[3])) c[5] = false;
            if (!(c[6] && c[4])) c[7] = false;
            int m = 0;
            for (int k = 0; k < 8; k++) if (c[k]) m |= 1 << k;
            return m;
        }

        void LearnTableLooks()
        {
            tableLooks = new Dictionary<string, Dictionary<int, int>>();
            StationObject[] objs = Map.File.objects;
            for (int k = 0; k < objs.Length; k++)
            {
                StationObject o = objs[k];
                if (Map.Removed[k] || !Smooths(o) || o.s < 0) continue;
                Dictionary<int, int> d;
                if (!tableLooks.TryGetValue(o.type, out d)) { d = new Dictionary<int, int>(); tableLooks[o.type] = d; }
                int m = TableMask(o.x, o.y, o.type);
                if (!d.ContainsKey(m)) d[m] = o.s;
            }
        }

        static int Bits(int v) { int n = 0; while (v != 0) { n += v & 1; v >>= 1; } return n; }

        /// <summary>Re-picks the smoothed look of the tables on a tile and its eight neighbours.</summary>
        public void ResmoothTables(Int2 at)
        {
            if (tableLooks == null) LearnTableLooks();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = at.x + dx, y = at.y + dy;
                    if (!Map.InBounds(x, y)) continue;
                    foreach (int k in Map.ObjectsAt(x, y))
                    {
                        if (Map.Removed[k]) continue;
                        StationObject o = Map.File.objects[k];
                        Dictionary<int, int> d;
                        if (!Smooths(o) || !tableLooks.TryGetValue(o.type, out d) || d.Count == 0) continue;
                        int m = TableMask(x, y, o.type), best = -1, bestDiff = 99;
                        // the four sides matter most: a pattern that differs only at a corner beats one missing a side
                        foreach (KeyValuePair<int, int> kv in d)
                        {
                            int diff = Bits((kv.Key ^ m) & 0x5A) * 4 + Bits((kv.Key ^ m) & 0xA5);
                            if (diff < bestDiff) { bestDiff = diff; best = kv.Value; }
                        }
                        if (best >= 0 && o.s != best) { o.s = best; if (ObjectsChanged != null) ObjectsChanged(new Int2(x, y)); }
                    }
                }
        }

        /// <summary>The table a sheet makes on this frame, or null when that sheet does nothing here.</summary>
        static string TableFromSheet(string frame, ItemDef sheet)
        {
            string t = sheet.type;
            bool woodFrame = frame.Contains("/wood");
            if (t.StartsWith("/obj/item/stack/sheet/mineral/wood")) return "/obj/structure/table/wood";
            if (t.StartsWith("/obj/item/stack/tile/carpet")) return woodFrame ? "/obj/structure/table/wood/poker" : null;
            if (woodFrame) return null;
            if (t.StartsWith("/obj/item/stack/sheet/plasteel")) return "/obj/structure/table/reinforced";
            if (t.StartsWith("/obj/item/stack/sheet/plasmaglass")) return "/obj/structure/table/plasmaglass";
            if (t.StartsWith("/obj/item/stack/sheet/glass")) return "/obj/structure/table/glass";
            if (t.StartsWith("/obj/item/stack/sheet/bronze")) return "/obj/structure/table/bronze";
            if (t.StartsWith("/obj/item/stack/sheet/metal")) return "/obj/structure/table";
            return null;
        }

        /// <summary>BM table_frame attackby: a sheet finishes it, a wrench takes it apart.</summary>
        BuildStep PlanTableFrame(CrewMember c, int k, ItemEntity h)
        {
            StationObject o = Map.File.objects[k];
            Int2 cell = new Int2(o.x, o.y);
            if (Tool(h, "wrench"))
                return Step("Разбираете каркас стола", 3f, () =>
                {
                    if (Map.Removed[k]) return null;
                    Map.RemoveObject(k);
                    if (o.type.Contains("/wood")) DropStack("/obj/item/stack/sheet/mineral/wood", 2, cell); else DropStack(Rods, 2, cell);
                    Sfx("ratchet", c.Position);
                    Changed(cell);
                    return "Каркас разобран.";
                });
            string table = h.Def.type.StartsWith("/obj/item/stack") ? TableFromSheet(o.type, h.Def) : null;
            if (table == null) return null;
            StructureTemplate tpl = TemplateFor(table);
            if (tpl == null) return Step("Нет образца", 0f, () => "Такого стола на станции не сделать.");
            return Step("Кладёте столешницу", 2f, () =>
            {
                if (Map.Removed[k] || h.Amount < 1) return null;
                Map.RemoveObject(k);
                StationObject n = new StationObject { type = tpl.type, kind = tpl.kind, name = tpl.name, s = tpl.s, layer = tpl.layer, dense = tpl.dense, dir = 2, x = cell.x, y = cell.y };
                int idx = Map.AddObject(n);
                if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
                UseStack(c, h, 1);
                Sfx("ratchet", c.Position);
                Changed(cell);
                ResmoothTables(cell);
                return "Стол собран: " + tpl.name + ".";
            });
        }
    }
}
