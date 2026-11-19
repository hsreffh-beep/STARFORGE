using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Derelicts built at random in the space sectors (in the spirit of BM's space ruins, which come out of a fixed list;
    /// these are new every shift). Never in the station's own sector.
    ///   - A hull of 18–34 × 14–26 tiles in clear space, split into rooms by binary space partition. The walls are the
    ///     station's own walls and smooth as they do; the floor is tiled, with plating in the service corridors.
    ///   - Rooms open into each other through an airlock or a torn gap.
    ///   - Meteor holes (1–3 of radius 1–3) tear through the hull. Debris is left round them: lattice, grilles,
    ///     girders.
    ///   - Every room the holes reach is vacuum; a sealed room still holds its old air (a crowbar into a door can
    ///     vent it).
    ///   - Tables and racks stand about with what the crew left behind: tools, tanks, cells, ore, a medkit, now and
    ///     then a weapon.
    ///   - No lights: bring a flashlight.
    /// </summary>
    public partial class StationSim
    {
        public readonly Dictionary<StationSector, string> SectorDerelict = new Dictionary<StationSector, string>();
        public int DerelictTiles;

        static readonly string[] DerelictNames = { "Аванпост «Кассиопея»", "Станция связи «Эхо-7»", "Исследовательский модуль «Ариадна»", "Грузовой узел «Мерида»",
                                                  "Добывающая платформа «Тантал»", "Медицинский пост «Эскулап»", "Ретранслятор «Сирин»", "Лаборатория «Прометей»",
                                                  "Склад «Северный ветер»", "Верфь «Арго»", "Обсерватория «Зенит»", "Блокпост «Гамма-4»" };

        static readonly string[] DerelictLoot = { "/obj/item/crowbar", "/obj/item/wrench", "/obj/item/screwdriver", "/obj/item/weldingtool", "/obj/item/wirecutters",
                                                  "/obj/item/multitool", "/obj/item/flashlight", "/obj/item/tank/internals/oxygen", "/obj/item/tank/internals/emergency_oxygen",
                                                  "/obj/item/stock_parts/cell/high", "/obj/item/stack/sheet/metal", "/obj/item/stack/sheet/glass", "/obj/item/stack/rods",
                                                  "/obj/item/stack/ore/iron", "/obj/item/stack/ore/plasma", "/obj/item/stack/ore/gold", "/obj/item/storage/firstaid/regular",
                                                  "/obj/item/clothing/suit/space/eva", "/obj/item/clothing/head/helmet/space/eva", "/obj/item/clothing/mask/breath",
                                                  "/obj/item/stack/cable_coil", "/obj/item/paper", "/obj/item/pen", "/obj/item/storage/toolbox/mechanical",
                                                  "/obj/item/storage/toolbox/emergency", "/obj/item/extinguisher" };
        static readonly string[] DerelictRare = { "/obj/item/gun/energy/laser", "/obj/item/gun/ballistic/automatic/pistol", "/obj/item/stack/sheet/mineral/diamond",
                                                  "/obj/item/stack/ore/bluespace_crystal", "/obj/item/gun/energy/e_gun/mini", "/obj/item/clothing/suit/space/hardsuit/engine" };

        class DerelictLook
        {
            public int Wall = -1, WallSmooth = -1, Floor = -1, Plating = -1;
            public StationObject Lattice, Grille, Girder, Table, Rack;
            public StationDoor Door;
        }
        DerelictLook derelictLook;

        DerelictLook LookForDerelicts()
        {
            if (derelictLook != null) return derelictLook;
            DerelictLook d = new DerelictLook();
            StationFile f = Map.File;
            StationSector st = System.Array.Find(f.sectors ?? new StationSector[0], s => s.kind == "station");
            int xMax = st != null ? st.x + st.w : Map.Width, yMax = st != null ? Mathf.Min(SpaceHeight, st.y + st.h) : SpaceHeight;
            Dictionary<string, int> walls = new Dictionary<string, int>(), floors = new Dictionary<string, int>(), plat = new Dictionary<string, int>();
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            for (int y = 0; y < yMax; y++)
                for (int x = 0; x < xMax; x++)
                {
                    int i = x + y * Map.Width;
                    if (f.turfKind[i] == StationFile.TurfWall && smooth && f.turfSmooth[i] >= 0) Bump(walls, f.turfSprite[i] + ":" + f.turfSmooth[i]);
                    else if (f.turfKind[i] == StationFile.TurfFloor && f.turfSprite[i] >= 0)
                    {
                        string p = f.areas[f.area[i]].path;
                        Bump(p.Contains("maintenance") ? plat : floors, f.turfSprite[i].ToString());
                    }
                }
            string wk = null; int wb = -1;
            foreach (KeyValuePair<string, int> kv in walls) if (kv.Value > wb) { wb = kv.Value; wk = kv.Key; }
            if (wk != null) { string[] p = wk.Split(':'); d.Wall = int.Parse(p[0]); d.WallSmooth = int.Parse(p[1]); }
            d.Plating = Top(plat, -1);
            if (d.Plating >= 0) floors.Remove(d.Plating.ToString());
            d.Floor = Top(floors, d.Plating);
            foreach (StationObject o in f.objects)
            {
                if (d.Lattice == null && o.type == "/obj/structure/lattice") d.Lattice = o;
                else if (d.Grille == null && o.type == "/obj/structure/grille") d.Grille = o;
                else if (d.Girder == null && o.type == "/obj/structure/girder") d.Girder = o;
                else if (d.Table == null && o.type == "/obj/structure/table") d.Table = o;
                else if (d.Rack == null && o.type == "/obj/structure/rack") d.Rack = o;
            }
            d.Door = DoorTemplate("/obj/machinery/door/airlock/maintenance");
            derelictLook = d;
            return d;
        }

        void PlaceCopy(StationObject look, int x, int y)
        {
            if (look == null) return;
            Map.AddObject(new StationObject { type = look.type, kind = look.kind, name = look.name, s = look.s, over = look.over, layer = look.layer, dense = look.dense, dir = look.dir, x = x, y = y });
        }

        /// <summary>A derelict in a space sector. False when it found no clear space or no looks to build with.</summary>
        bool BuildDerelict(StationSector s, System.Random sr)
        {
            DerelictLook look = LookForDerelicts();
            if (look.Wall < 0 || look.Floor < 0) return false;
            StationFile f = Map.File;
            int W = Map.Width;
            int w = 18 + sr.Next(17), h = 14 + sr.Next(13);
            if (s.w < w + 12 || s.h < h + 12) return false;
            // a spot of clear space: no shuttle, no object, nothing built
            int ox = -1, oy = -1;
            for (int tries = 0; tries < 40 && ox < 0; tries++)
            {
                int tx = s.x + 6 + sr.Next(s.w - w - 12), ty = s.y + 6 + sr.Next(s.h - h - 12);
                bool clear = true;
                for (int y = ty - 2; y < ty + h + 2 && clear; y++)
                    for (int x = tx - 2; x < tx + w + 2 && clear; x++)
                    {
                        int i = x + y * W;
                        if (!Map.InBounds(x, y) || f.turfKind[i] != StationFile.TurfSpace || shuttleAt.ContainsKey(i) || Map.ObjectsAt(x, y).Count > 0 || caveRock.Contains(i)) clear = false;
                    }
                if (clear) { ox = tx; oy = ty; }
            }
            if (ox < 0) return false;
            // rooms by binary space partition
            List<RectI> rooms = new List<RectI>();
            Split(new RectI(ox, oy, w, h), sr, rooms, 0);
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            // the hull: walls round every room, floor inside
            for (int y = oy; y < oy + h; y++)
                for (int x = ox; x < ox + w; x++)
                {
                    int i = x + y * W;
                    f.turfKind[i] = StationFile.TurfWall; f.turfSprite[i] = look.Wall;
                    if (smooth) f.turfSmooth[i] = look.WallSmooth;
                }
            List<int> floorCells = new List<int>();
            foreach (RectI r in rooms)
            {
                bool corridor = r.w <= 4 || r.h <= 4;
                for (int y = r.y + 1; y < r.y + r.h - 1; y++)
                    for (int x = r.x + 1; x < r.x + r.w - 1; x++)
                    {
                        int i = x + y * W;
                        f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = corridor && look.Plating >= 0 ? look.Plating : look.Floor;
                        if (smooth) f.turfSmooth[i] = -1;
                        floorCells.Add(i);
                    }
            }
            // the rooms joined: on each shared wall an airlock or a torn gap
            for (int a = 0; a < rooms.Count; a++)
                for (int b = a + 1; b < rooms.Count; b++)
                {
                    Int2 door;
                    if (!SharedWall(rooms[a], rooms[b], sr, out door)) continue;
                    int i = door.x + door.y * W;
                    f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = look.Plating >= 0 ? look.Plating : look.Floor;
                    if (smooth) f.turfSmooth[i] = -1;
                    floorCells.Add(i);
                    if (look.Door != null && sr.NextDouble() < 0.6)
                    {
                        StationDoor sd = CopyDoor(look.Door, door.x, door.y);
                        sd.access = new int[0]; sd.oneAccess = new int[0];
                        Map.AddDoor(sd, sr.NextDouble() < 0.3);
                    }
                }
            // an outer airlock: the way in
            {
                RectI r = rooms[sr.Next(rooms.Count)];
                int side = sr.Next(4);
                int dx = side == 0 ? r.x : side == 1 ? r.x + r.w - 1 : r.x + 1 + sr.Next(Mathf.Max(1, r.w - 2));
                int dy = side >= 2 ? (side == 2 ? r.y : r.y + r.h - 1) : r.y + 1 + sr.Next(Mathf.Max(1, r.h - 2));
                if (dx == ox || dx == ox + w - 1 || dy == oy || dy == oy + h - 1)
                {
                    int i = dx + dy * W;
                    f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = look.Plating >= 0 ? look.Plating : look.Floor;
                    if (smooth) f.turfSmooth[i] = -1;
                    floorCells.Add(i);
                    if (look.Door != null) { StationDoor sd = CopyDoor(look.Door, dx, dy); sd.access = new int[0]; sd.oneAccess = new int[0]; Map.AddDoor(sd, false); }
                }
            }
            // meteor holes, and the debris round them
            int holes = 1 + sr.Next(3);
            List<int> holeCells = new List<int>();
            for (int k = 0; k < holes; k++)
            {
                int cx = ox + sr.Next(w), cy = oy + sr.Next(h);
                float rad = 1f + (float)sr.NextDouble() * 2f;
                for (int y = cy - 4; y <= cy + 4; y++)
                    for (int x = cx - 4; x <= cx + 4; x++)
                    {
                        if (!Map.InBounds(x, y)) continue;
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + (float)sr.NextDouble() * 0.8f;
                        int i = x + y * W;
                        bool inside = x >= ox && x < ox + w && y >= oy && y < oy + h;
                        if (d <= rad && inside)
                        {
                            DoorState ds = Map.DoorAt(x, y);
                            if (ds != null) Map.RemoveDoor(ds);
                            f.turfKind[i] = StationFile.TurfSpace; f.turfSprite[i] = -1;
                            if (smooth) f.turfSmooth[i] = -1;
                            holeCells.Add(i);
                            floorCells.Remove(i);
                            double roll = sr.NextDouble();
                            if (roll < 0.35) PlaceCopy(look.Lattice, x, y);
                            else if (roll < 0.45) PlaceCopy(look.Grille, x, y);
                        }
                        else if (d <= rad + 1.5f && f.turfKind[i] == StationFile.TurfSpace && sr.NextDouble() < 0.25) PlaceCopy(look.Lattice, x, y);
                        else if (d <= rad + 1.2f && inside && f.turfKind[i] == StationFile.TurfWall && sr.NextDouble() < 0.3)
                        {
                            // a wall torn down to its girder
                            f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = look.Plating >= 0 ? look.Plating : look.Floor;
                            if (smooth) f.turfSmooth[i] = -1;
                            PlaceCopy(look.Girder, x, y);
                            floorCells.Add(i);
                        }
                    }
            }
            // furniture and what was left behind
            ContentDB db = ContentDB.Instance;
            foreach (RectI r in rooms)
            {
                if (r.w <= 4 || r.h <= 4) continue;
                int pieces = 1 + sr.Next(3);
                for (int k = 0; k < pieces; k++)
                {
                    int x = r.x + 1 + sr.Next(r.w - 2), y = r.y + 1 + sr.Next(r.h - 2);
                    int i = x + y * W;
                    if (f.turfKind[i] != StationFile.TurfFloor || Map.ObjectsAt(x, y).Count > 0 || Map.DoorAt(x, y) != null) continue;
                    // keep the way through: furniture only against a wall
                    bool byWall = f.turfKind[i - 1] == StationFile.TurfWall || f.turfKind[i + 1] == StationFile.TurfWall || f.turfKind[i - W] == StationFile.TurfWall || f.turfKind[i + W] == StationFile.TurfWall;
                    if (!byWall) continue;
                    PlaceCopy(sr.NextDouble() < 0.6 ? look.Table : look.Rack, x, y);
                    string type = sr.NextDouble() < 0.06 ? DerelictRare[sr.Next(DerelictRare.Length)] : DerelictLoot[sr.Next(DerelictLoot.Length)];
                    ItemDef def = db.Item(type);
                    if (def != null)
                    {
                        ItemEntity e = SpawnItem(def, new Vector2(x + 0.5f, y + 0.5f), false);
                        if (e != null && def.stack > 1) e.Amount = 1 + sr.Next(Mathf.Min(def.stack, 20));
                    }
                }
            }
            // air: sealed rooms keep theirs, whatever the holes reach is vacuum
            HashSet<int> vac = new HashSet<int>();
            Queue<int> q = new Queue<int>();
            foreach (int i in holeCells) { vac.Add(i); q.Enqueue(i); }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                Int2 c = Map.FromIndex(i);
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int nx = c.x + d.x, ny = c.y + d.y;
                    if (nx < ox || ny < oy || nx >= ox + w || ny >= oy + h) continue;
                    int j = nx + ny * W;
                    if (vac.Contains(j) || f.turfKind[j] != StationFile.TurfFloor) continue;
                    DoorState ds = Map.DoorAt(nx, ny);
                    if (ds != null && !ds.Open) continue;
                    vac.Add(j);
                    q.Enqueue(j);
                }
            }
            for (int y = oy - 4; y < oy + h + 4; y++)
                for (int x = ox - 4; x < ox + w + 4; x++)
                {
                    if (!Map.InBounds(x, y)) continue;
                    int i = x + y * W;
                    int kind = f.turfKind[i];
                    if (kind == StationFile.TurfSpace) Atmos.InitTile(i, true, false);
                    else if (kind == StationFile.TurfWall) Atmos.InitTile(i, false, true);
                    else
                    {
                        Atmos.InitTile(i, false, false);
                        if (vac.Contains(i)) { Atmos.O2[i] = 0f; Atmos.N2[i] = 0f; Atmos.Temp[i] = AtmosGrid.TCMB; }
                        else Atmos.Temp[i] = 255f + (float)sr.NextDouble() * 20f;   // cold: the heating died with the station
                    }
                    DoorState dd = Map.DoorAt(x, y);
                    if (dd != null && !dd.Open && !dd.Info.windoor) Atmos.SetBlocked(i, true);
                    Map.RecomputeCell(x, y);
                }
            DerelictTiles += w * h;
            // a name not used by another derelict this shift
            string name = DerelictNames[sr.Next(DerelictNames.Length)];
            for (int k = 0; k < DerelictNames.Length && SectorDerelict.ContainsValue(name); k++) name = DerelictNames[(System.Array.IndexOf(DerelictNames, name) + 1) % DerelictNames.Length];
            SectorDerelict[s] = name;
            return true;
        }

        struct RectI { public int x, y, w, h; public RectI(int x, int y, int w, int h) { this.x = x; this.y = y; this.w = w; this.h = h; } }

        /// <summary>Binary space partition: rooms share their walls (one tile), none smaller than 5 × 5 with its walls.</summary>
        static void Split(RectI r, System.Random sr, List<RectI> outRooms, int depth)
        {
            bool canV = r.w >= 10, canH = r.h >= 10;
            if (depth >= 4 || (!canV && !canH) || (depth >= 2 && sr.NextDouble() < 0.25)) { outRooms.Add(r); return; }
            bool vertical = canV && (!canH || (r.w >= r.h ? sr.NextDouble() < 0.75 : sr.NextDouble() < 0.25));
            if (vertical)
            {
                int cut = 5 + sr.Next(r.w - 9);
                Split(new RectI(r.x, r.y, cut, r.h), sr, outRooms, depth + 1);
                Split(new RectI(r.x + cut - 1, r.y, r.w - cut + 1, r.h), sr, outRooms, depth + 1);
            }
            else
            {
                int cut = 5 + sr.Next(r.h - 9);
                Split(new RectI(r.x, r.y, r.w, cut), sr, outRooms, depth + 1);
                Split(new RectI(r.x, r.y + cut - 1, r.w, r.h - cut + 1), sr, outRooms, depth + 1);
            }
        }

        /// <summary>Two rooms that share a stretch of wall: a tile on it between them (not at a corner).</summary>
        static bool SharedWall(RectI a, RectI b, System.Random sr, out Int2 at)
        {
            at = new Int2(-1, -1);
            if (a.x + a.w - 1 == b.x || b.x + b.w - 1 == a.x)
            {
                int wx = a.x + a.w - 1 == b.x ? b.x : a.x;
                int lo = Mathf.Max(a.y, b.y) + 1, hi = Mathf.Min(a.y + a.h, b.y + b.h) - 2;
                if (hi < lo) return false;
                at = new Int2(wx, lo + sr.Next(hi - lo + 1));
                return true;
            }
            if (a.y + a.h - 1 == b.y || b.y + b.h - 1 == a.y)
            {
                int wy = a.y + a.h - 1 == b.y ? b.y : a.y;
                int lo = Mathf.Max(a.x, b.x) + 1, hi = Mathf.Min(a.x + a.w, b.x + b.w) - 2;
                if (hi < lo) return false;
                at = new Int2(lo + sr.Next(hi - lo + 1), wy);
                return true;
            }
            return false;
        }
    }
}
