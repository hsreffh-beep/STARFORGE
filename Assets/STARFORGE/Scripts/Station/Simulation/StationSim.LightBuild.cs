using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A light fixture being put up or taken down (BM structure/light_construct).</summary>
    public class LightFrame
    {
        public Int2 Cell;   // the floor tile in front of the wall
        public int Dir;     // toward the wall it hangs on
        public int Stage;   // 1 the bare frame, 2 wired
        public int Obj;     // its map object
        public bool Small;  // a bulb fixture (small light) rather than a tube
    }

    /// <summary>
    /// Light fixtures built and taken apart by hand, and the Rapid Light Device (BM machinery/lighting.dm light_construct,
    /// items/RCD.dm rld):
    ///   - a light fixture frame (wallframe) goes on the wall you face: the bare frame (stage 1);
    ///   - a cable coil wires it (stage 2), a screwdriver closes it: an empty fixture, waiting for a tube;
    ///   - backwards: an empty fixture opens with a screwdriver (stage 2), wirecutters take the wire out (stage 1, the
    ///     cable back), a wrench takes the frame off the wall (the frame back);
    ///   - the RLD (matter 500): on a wall it puts up a whole lit fixture (10), on a floor a floor light (15), on a fixture
    ///     it takes it down (10), anywhere else it throws a lit glowstick (5). Glass and metal sheets refill it.
    /// Fixtures show BM's "tube-empty" look while they have no tube.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<LightFrame> LightFrames = new List<LightFrame>();
        public const int RldMax = 500, RldWall = 10, RldFloor = 15, RldRemove = 10, RldGlow = 5;
        public static readonly string[] RldModes = { "Светильник на стену", "Напольная лампа", "Снять светильник", "Светящаяся палочка" };
        readonly Dictionary<LightSource, int> lampObj = new Dictionary<LightSource, int>();
        float lampLookAt;

        public static bool IsFixtureFrame(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/wallframe/light_fixture"); }
        public static bool IsRld(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/construction/rld"); }

        static int DirTo(Int2 from, Int2 to)
        {
            int dx = to.x - from.x, dy = to.y - from.y;
            if (dx == 1 && dy == 0) return 4;
            if (dx == -1 && dy == 0) return 8;
            if (dx == 0 && dy == 1) return 1;
            if (dx == 0 && dy == -1) return 2;
            return 0;
        }

        bool IsWallTile(Int2 c) { return Map.InBounds(c.x, c.y) && Map.File.turfKind[Map.Index(c.x, c.y)] == StationFile.TurfWall; }

        public LightFrame LightFrameAt(Int2 cell)
        {
            foreach (LightFrame f in LightFrames) if (f.Cell == cell || Step(f.Cell, f.Dir) == cell) return f;
            return null;
        }

        /// <summary>The fixture on a floor tile, or hanging on this wall tile.</summary>
        public LightSource FixtureAt(Int2 cell)
        {
            foreach (LightSource l in Lights)
            {
                if (l.Removed) continue;
                Int2 at = new Int2(l.Info.x, l.Info.y);
                if (at == cell || (l.Info.dir != 0 && Step(at, l.Info.dir) == cell)) return l;
            }
            return null;
        }

        /// <summary>A map object from a template: an existing object of that type and facing gives its layer and offset.</summary>
        int PlaceFixtureObject(string type, string spriteType, Int2 cell, int dir, string name)
        {
            int[] sp = SpriteFor(spriteType, dir) ?? SpriteFor(type, dir);
            StationObject tpl = null;
            foreach (StationObject o in Map.File.objects) if (o.type == type && o.dir == dir) { tpl = o; break; }
            StationObject n = new StationObject { x = cell.x, y = cell.y, s = sp != null ? sp[0] : -1, over = -1, px = tpl != null ? tpl.px : 0f, py = tpl != null ? tpl.py : 0f,
                                                  layer = tpl != null ? tpl.layer : 4.1f, dense = false, kind = "object", type = type, name = name, dir = dir };
            int k = Map.AddObject(n);
            if (ObjectsChanged != null) ObjectsChanged(cell);
            return k;
        }

        void SetObjectSprite(int k, string spriteType, int dir)
        {
            if (k < 0 || k >= Map.File.objects.Length || Map.Removed[k]) return;
            int[] sp = SpriteFor(spriteType, dir);
            if (sp == null) return;
            StationObject o = Map.File.objects[k];
            if (o.s == sp[0]) return;
            o.s = sp[0];
            if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
        }

        /// <summary>The wallframe on the wall next to you (the one you clicked).</summary>
        public string MountFixtureFrame(CrewMember c, ItemEntity frame, Int2 wall)
        {
            if (!IsFixtureFrame(frame.Def)) return null;
            int dir = DirTo(c.Cell, wall);
            if (dir == 0 || !IsWallTile(wall)) return "Каркас вешают на стену рядом с вами.";
            if (LightFrameAt(c.Cell) != null || Lights.Exists(l => !l.Removed && l.Info.x == c.Cell.x && l.Info.y == c.Cell.y && l.Info.dir == dir)) return "Здесь уже есть светильник.";
            LightFrame f = new LightFrame { Cell = c.Cell, Dir = dir, Stage = 1, Small = frame.Def.type.Contains("small") };
            f.Obj = PlaceFixtureObject("/obj/structure/light_construct", "/obj/structure/light_construct|1", c.Cell, dir, "каркас светильника");
            LightFrames.Add(f);
            Destroy(frame);
            Sfx("ratchet", new Vector2(c.Cell.x + 0.5f, c.Cell.y + 0.5f));
            return "Вы крепите каркас светильника к стене. Дальше - проводка.";
        }

        /// <summary>A tool or cable on a frame under construction.</summary>
        public string WorkLightFrame(CrewMember c, LightFrame f, ItemEntity h)
        {
            Vector2 at = new Vector2(f.Cell.x + 0.5f, f.Cell.y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Подойдите ближе.";
            if (h == null) return f.Stage == 1 ? "Каркас светильника. Нужен кабель." : "Каркас с проводкой. Закрутите отвёрткой.";
            string tool = h.Def.tool;
            if (f.Stage == 1 && h.Def.type.StartsWith("/obj/item/stack/cable_coil"))
            {
                if (h.Amount < 1) return "Кабель кончился.";
                h.Amount -= 1;
                if (h.Amount <= 0) Destroy(h);
                f.Stage = 2;
                SetObjectSprite(f.Obj, "/obj/structure/light_construct|2", f.Dir);
                Sfx("cablecuff", at);
                return "Вы протягиваете проводку.";
            }
            if (f.Stage == 1 && tool == "wrench")
            {
                Map.RemoveObject(f.Obj);
                if (ObjectsChanged != null) ObjectsChanged(f.Cell);
                LightFrames.Remove(f);
                SpawnItem(f.Small ? "/obj/item/wallframe/light_fixture/small" : "/obj/item/wallframe/light_fixture", c.Position);
                Sfx("ratchet", at);
                return "Вы снимаете каркас со стены.";
            }
            if (f.Stage == 2 && tool == "wirecutter")
            {
                f.Stage = 1;
                SetObjectSprite(f.Obj, "/obj/structure/light_construct|1", f.Dir);
                ItemEntity cable = SpawnItem("/obj/item/stack/cable_coil", c.Position);
                if (cable != null) cable.Amount = 1;
                Sfx("wirecutter", at);
                return "Вы вынимаете проводку.";
            }
            if (f.Stage == 2 && tool == "screwdriver")
            {
                Map.RemoveObject(f.Obj);
                LightFrames.Remove(f);
                LightSource l = AddFixture(f.Cell, f.Dir, f.Small, true);
                Sfx("screwdriver", at);
                return l != null ? "Светильник собран. Вставьте " + (f.Small ? "лампочку." : "лампу-трубку.") : "Не вышло.";
            }
            return null;
        }

        /// <summary>A working fixture on a wall (or an empty one waiting for a tube): its map object and its light.</summary>
        LightSource AddFixture(Int2 cell, int dir, bool small, bool empty)
        {
            string type = small ? "/obj/machinery/light/small" : "/obj/machinery/light";
            StationLight tpl = null;
            foreach (LightSource x in Lights) if (x.Info.fixture == !small) { tpl = x.Info; break; }
            StationLight info = new StationLight { x = cell.x, y = cell.y, dir = dir, fixture = !small, range = tpl != null ? tpl.range : (small ? 4f : 6f),
                                                   power = tpl != null ? tpl.power : 0.9f, color = tpl != null ? tpl.color : "#FAE1AF" };
            LightSource l = new LightSource { Info = info, Area = Map.File.area[Map.Index(cell.x, cell.y)], Empty = empty };
            Lights.Add(l);
            lampObj[l] = PlaceFixtureObject(type, empty ? "/obj/machinery/light|empty" : type, cell, dir, small ? "лампа" : "светильник");
            PowerDirty = true;
            return l;
        }

        /// <summary>An empty fixture opened with a screwdriver: back to the wired frame (BM light deconstruction).</summary>
        public string OpenFixture(CrewMember c, LightSource l, ItemEntity h)
        {
            if (h == null || h.Def.tool != "screwdriver") return null;
            Vector2 at = new Vector2(l.Info.x + 0.5f, l.Info.y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Подойдите ближе.";
            if (!l.Empty) return "Сначала выньте лампу.";
            int k = FixtureObject(l);
            if (k >= 0) Map.RemoveObject(k);
            l.Removed = true;
            Int2 cell = new Int2(l.Info.x, l.Info.y);
            LightFrame f = new LightFrame { Cell = cell, Dir = l.Info.dir == 0 ? 1 : l.Info.dir, Stage = 2, Small = !l.Info.fixture };
            f.Obj = PlaceFixtureObject("/obj/structure/light_construct", "/obj/structure/light_construct|2", cell, f.Dir, "каркас светильника");
            LightFrames.Add(f);
            PowerDirty = true;
            Sfx("screwdriver", at);
            return "Вы открываете светильник: остаётся каркас с проводкой.";
        }

        /// <summary>The map object a lamp is drawn with (the map's own, found by tile and facing, or the one built).</summary>
        int FixtureObject(LightSource l)
        {
            int k;
            if (lampObj.TryGetValue(l, out k)) return k;
            k = -1;
            foreach (int o in Map.ObjectsAt(l.Info.x, l.Info.y))
                if (!Map.Removed[o] && Map.File.objects[o].type != null && Map.File.objects[o].type.StartsWith("/obj/machinery/light") && !Map.File.objects[o].type.StartsWith("/obj/machinery/light_switch")
                    && (l.Info.dir == 0 || Map.File.objects[o].dir == l.Info.dir)) { k = o; break; }
            lampObj[l] = k;
            return k;
        }

        public LightSource FixtureForObject(int index)
        {
            if (index < 0 || Map.Removed[index]) return null;
            StationObject o = Map.File.objects[index];
            if (o.type == null || !o.type.StartsWith("/obj/machinery/light") || o.type.StartsWith("/obj/machinery/light_switch"))
                return null;
            return Lights.Find(l => !l.Removed && l.Info.x == o.x && l.Info.y == o.y && FixtureObject(l) == index);
        }

        List<int> consoleObjs;
        readonly Dictionary<int, int> consoleOnSprite = new Dictionary<int, int>();

        /// <summary>Consoles go dark without power (BM computer NOPOWER: no screen, the keyboard's "_off" look) and light up
        /// again with it.</summary>
        void TickConsoleScreens()
        {
            if (consoleObjs == null)
            {
                consoleObjs = new List<int>();
                for (int k = 0; k < Map.File.objects.Length; k++) if (Map.File.objects[k].type != null && Map.File.objects[k].type.StartsWith("/obj/machinery/computer")) consoleObjs.Add(k);
            }
            foreach (int k in consoleObjs)
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                if (!Map.InBounds(o.x, o.y)) continue;
                bool powered = AreaPowered(Map.File.area[Map.Index(o.x, o.y)]);
                int on;
                bool dark = consoleOnSprite.TryGetValue(k, out on);
                if (!powered && !dark)
                {
                    int[] off = SpriteFor(o.type + "|off", o.dir);
                    if (off == null) continue;
                    consoleOnSprite[k] = o.s;
                    o.s = off[0];
                    if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
                }
                else if (powered && dark)
                {
                    o.s = on;
                    consoleOnSprite.Remove(k);
                    if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
                }
            }
        }

        /// <summary>Fixtures show whether they hold a tube (BM "tube-empty"), checked once a second.</summary>
        void TickLampLooks()
        {
            if (Elapsed < lampLookAt) return;
            lampLookAt = Elapsed + 1f;
            TickConsoleScreens();
            foreach (LightSource l in Lights)
            {
                if (l.Removed || !l.Info.fixture) continue;
                int k = FixtureObject(l);
                if (k < 0) continue;
                string type = Map.File.objects[k].type;
                SetObjectSprite(k, l.Empty ? "/obj/machinery/light|empty" : type, Map.File.objects[k].dir);
            }
        }

        // ------------------------------------------------------------ the Rapid Light Device

        public int RldMatter(ItemEntity e)
        {
            if (e.Matter < 0) e.Matter = e.Def.type.Contains("/mini") ? RldMax / 2 : RldMax;
            return e.Matter;
        }

        public string RldCycle(CrewMember c, ItemEntity e)
        {
            e.Mode = (e.Mode + 1) % RldModes.Length;
            Sfx("button", c.Position);
            return "RLD: " + RldModes[e.Mode] + ". Материи " + RldMatter(e) + "/" + RldMax + ".";
        }

        /// <summary>Glass or metal sheets into the RLD: 10 matter a sheet.</summary>
        public string RldLoad(CrewMember c, ItemEntity rld, ItemEntity sheet)
        {
            if (sheet == null || !(sheet.Def.type.StartsWith("/obj/item/stack/sheet/glass") || sheet.Def.type.StartsWith("/obj/item/stack/sheet/metal") || sheet.Def.type.StartsWith("/obj/item/stack/sheet/iron"))) return null;
            int room = RldMax - RldMatter(rld);
            int use = Mathf.Min(sheet.Amount, Mathf.CeilToInt(room / 10f));
            if (use <= 0) return "RLD полон.";
            rld.Matter = Mathf.Min(RldMax, rld.Matter + use * 10);
            sheet.Amount -= use;
            if (sheet.Amount <= 0) Destroy(sheet);
            Sfx("click", c.Position);
            return "RLD заправлен: " + rld.Matter + "/" + RldMax + ".";
        }

        public string RldUse(CrewMember c, ItemEntity e, Int2 cell) =>
            RldUse(c, e, cell, e != null && e.Mode == 2 ? FixtureAt(cell) : null);

        public string RldUse(CrewMember c, ItemEntity e, Int2 cell, LightSource fixture)
        {
            int matter = RldMatter(e);
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if ((at - c.Position).magnitude > 7.5f || !CanSee(c.Position, at, 8f)) return "Слишком далеко.";
            switch (e.Mode)
            {
                case 0:
                    {
                        if (!IsWallTile(cell)) return "RLD вешает светильники на стены.";
                        // the floor in front of that wall nearest to you
                        Int2 best = new Int2(-1, -1); float bd = 1e9f;
                        foreach (int d in new[] { 1, 2, 4, 8 })
                        {
                            Int2 fl = Step(cell, d);
                            if (!Map.InBounds(fl.x, fl.y) || Map.IsSolid(fl.x, fl.y)) continue;
                            float dd = (new Vector2(fl.x + 0.5f, fl.y + 0.5f) - c.Position).sqrMagnitude;
                            if (dd < bd) { bd = dd; best = fl; }
                        }
                        if (best.x < 0) return "У этой стены нет пола, куда светить.";
                        int dir = DirTo(best, cell);
                        if (Lights.Exists(l => !l.Removed && l.Info.x == best.x && l.Info.y == best.y && l.Info.dir == dir)) return "Здесь уже есть светильник.";
                        if (matter < RldWall) return "RLD: мало материи.";
                        e.Matter -= RldWall;
                        AddFixture(best, dir, false, false);
                        Effect("ring", at, new Vector2(1f, 0f), new Color(1f, 0.95f, 0.7f), 0.4f);
                        Sfx("pshoom", at);
                        return "RLD вешает светильник. Материи " + e.Matter + ".";
                    }
                case 1:
                    {
                        if (Map.IsSolid(cell.x, cell.y) || IsWallTile(cell)) return "Напольную лампу ставят на пол.";
                        if (Lights.Exists(l => !l.Removed && l.Info.x == cell.x && l.Info.y == cell.y)) return "Здесь уже есть свет.";
                        if (matter < RldFloor) return "RLD: мало материи.";
                        e.Matter -= RldFloor;
                        StationLight info = new StationLight { x = cell.x, y = cell.y, dir = 2, fixture = true, range = 4.5f, power = 0.75f, color = "#FAE1AF" };
                        LightSource l2 = new LightSource { Info = info, Area = Map.File.area[Map.Index(cell.x, cell.y)] };
                        Lights.Add(l2);
                        lampObj[l2] = PlaceFixtureObject("/obj/machinery/light/floor", "/obj/machinery/light/floor", cell, 2, "напольная лампа");
                        PowerDirty = true;
                        Sfx("pshoom", at);
                        return "RLD ставит напольную лампу. Материи " + e.Matter + ".";
                    }
                case 2:
                    {
                        LightSource l = fixture;
                        if (l == null) return "Здесь нет светильника.";
                        if (matter < RldRemove) return "RLD: мало материи.";
                        e.Matter -= RldRemove;
                        int k = FixtureObject(l);
                        if (k >= 0) Map.RemoveObject(k);
                        if (ObjectsChanged != null) ObjectsChanged(new Int2(l.Info.x, l.Info.y));
                        l.Removed = true;
                        PowerDirty = true;
                        Sfx("pshoom", at);
                        return "RLD снимает светильник. Материи " + e.Matter + ".";
                    }
                default:
                    {
                        if (matter < RldGlow) return "RLD: мало материи.";
                        e.Matter -= RldGlow;
                        ItemEntity g = SpawnItem("/obj/item/flashlight/glowstick", at);
                        if (g != null) g.On = true;
                        Sfx("click", at);
                        return "RLD выбрасывает светящуюся палочку. Материи " + e.Matter + ".";
                    }
            }
        }
    }
}
