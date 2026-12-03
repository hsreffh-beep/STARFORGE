using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM rapid construction (code/game/objects/items/RCD.dm, RPD.dm).
    ///
    /// RCD: matter units (max_matter 160; a metal or glass sheet gives 4, plasteel 12, a compressed matter cartridge 80,
    /// a large one 320). Modes cycle in the hand (attack_self). Floors and walls (RCD_FLOORWALL): space with a lattice →
    /// plating for 1 matter, bare space for 3, instantly; a floor or plating → a wall, 16 matter, 2 s. Deconstruct
    /// (RCD_DECONSTRUCT): a wall → plating, 25 matter, 4 s; a floor → space, 33 matter, 5 s; reinforced walls need a
    /// canRturf RCD. Each costs and takes what the turf's rcd_vals says.
    ///
    /// RPD: lays atmospheric pipes on the chosen piping layer (1-5) in the chosen colour; the pipe joins every pipe of its
    /// layer next to it and those pipes turn toward it (a straight pipe becomes a manifold, a manifold a 4-way), so a run
    /// laid tile by tile is one connected net at once. Erase mode takes a pipe back (its gas escapes to the room).
    /// </summary>
    public partial class StationSim
    {
        public const int RcdMaxMatter = 160;
        /// <summary>Walls put up during the shift (RCD, girders): plain walls, never reinforced.</summary>
        readonly HashSet<int> builtWalls = new HashSet<int>();
        public static readonly string[] RcdModes = { "Пол и стены", "Разбор", "Шлюз", "Окно с решёткой", "Каркас машины", "Каркас консоли", "Стул", "Стол" };
        public static readonly string[] RpdModes = { "Укладка труб", "Удаление труб", "Укладка каналов для жидкостей" };
        // BM RPD paint_colors: grey, blue (supply), red (scrubbers), cyan, green, yellow, orange, purple, brown
        public static readonly string[] RpdColors = { "", "supply", "scrubbers", "cyan", "green", "yellow", "orange", "purple", "brown" };
        public static readonly string[] RpdColorNames = { "серая (общая)", "синяя (подача)", "красная (отходы)", "голубая", "зелёная", "жёлтая", "оранжевая", "фиолетовая", "коричневая" };

        public static bool IsRcd(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/construction/rcd"); }
        public static bool IsRpd(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/pipe_dispenser"); }

        /// <summary>The RCD's matter: a "loaded" RCD comes full, a plain one empty (BM /rcd/loaded matter = max_matter).</summary>
        public int Matter(ItemEntity e)
        {
            if (e.Matter < 0 && IsPlumbRcd(e.Def)) e.Matter = PlumbMaxMatter;   // matter = 200
            if (e.Matter < 0) e.Matter = e.Def.type.Contains("/loaded") || e.Def.type.Contains("/combat") || e.Def.type.Contains("/eldritch") ? RcdMaxMatter : 0;
            return e.Matter;
        }

        /// <summary>attack_self: the RCD loads from the other hand (sheets, matter cartridges) or cycles its mode; the RPD
        /// cycles mode, then layer and colour.</summary>
        public string RapidInHand(CrewMember c, ItemEntity e)
        {
            if (IsRcd(e.Def))
            {
                ItemEntity o = c.OtherHand;
                if (o != null)
                {
                    string t = o.Def.type;
                    int per = t.StartsWith("/obj/item/rcd_ammo/large") ? 320 : t.StartsWith("/obj/item/rcd_ammo") ? 80
                            : t.StartsWith("/obj/item/stack/sheet/plasteel") ? 12 : t.StartsWith("/obj/item/stack/sheet/metal") || t.StartsWith("/obj/item/stack/sheet/glass") ? 4 : 0;
                    if (per > 0)
                    {
                        int room = RcdMaxMatter - Matter(e);
                        if (room <= 0) return "RCD полон: " + e.Matter + "/" + RcdMaxMatter + ".";
                        int units = o.Def.type.StartsWith("/obj/item/rcd_ammo") ? 1 : Mathf.Min(o.Amount, Mathf.CeilToInt(room / (float)per));
                        e.Matter = Mathf.Min(RcdMaxMatter, e.Matter + units * per);
                        if (o.Def.type.StartsWith("/obj/item/rcd_ammo") || units >= o.Amount) Destroy(o); else o.Amount -= units;
                        Sfx("button", c.Position);
                        return "RCD заряжен: " + e.Matter + "/" + RcdMaxMatter + " единиц материи.";
                    }
                }
                e.Mode = (e.Mode + 1) % RcdModes.Length;
                Sfx("button", c.Position);
                return "RCD: " + RcdModes[e.Mode] + ". Материя " + Matter(e) + "/" + RcdMaxMatter + ".";
            }
            if (IsRpd(e.Def))
            {
                // mode, then layer 1..5 and colour: one press steps through all combinations
                int layer = e.SigCode >= 1 && e.SigCode <= 5 ? e.SigCode : 3;
                int color = e.Mode == 3 ? e.Uses : Mathf.Clamp(e.Uses % RpdColors.Length, 0, RpdColors.Length - 1);
                if (e.Mode == 3) { if (++color >= RpdDevices.Length) { e.Mode = 0; layer = 1; color = 0; } }   // devices, one by one, then back to pipes
                else if (e.Mode == 2) { e.Mode = 3; color = 0; }   // the plumbing category, then devices
                else if (e.Mode == 1) e.Mode = 2;
                else if (++layer > 5) { layer = 1; if (++color > RpdColors.Length - 1) { color = 0; e.Mode = 1; } }
                e.SigCode = layer;
                e.Uses = color;
                Sfx("button", c.Position);
                if (e.Mode == 3) return "RPD: устройства — " + RpdDevices[Mathf.Clamp(color, 0, RpdDevices.Length - 1)].Name + " (ставится лицом туда, куда вы смотрите; слой 2).";
                if (e.Mode == 2) return "RPD: каналы для жидкостей (сантехника).";
                return e.Mode == 1 ? "RPD: удаление труб и каналов." : "RPD: укладка, слой " + layer + ", труба " + RpdColorNames[color] + ".";
            }
            return null;
        }

        /// <summary>What an RCD or RPD would do on a tile (progress label and time), as BuildLabel does for tiles and rods.</summary>
        public string RapidLabel(CrewMember c, Int2 cell, ItemEntity h, out float seconds)
        {
            seconds = 0f;
            if (h == null || !Map.InBounds(cell.x, cell.y)) return null;
            int i = Map.Index(cell.x, cell.y);
            int turf = Map.File.turfKind[i];
            if (IsRcd(h.Def))
            {
                int cost;
                string what = RcdStep(h, cell, out seconds, out cost);
                return what;
            }
            if (IsPlumbRcd(h.Def))
            {
                PlumbKind k = PlumbBlueprint(h);
                if (!PlumbCanPlace(cell)) return null;
                seconds = k.delay;   // rcd_delay
                return "Строите: " + k.name;
            }
            if (IsRpd(h.Def))
            {
                if (turf == StationFile.TurfWall) return null;
                if (h.Mode == 3) { seconds = 1f; return MachineAt(cell) != null ? null : "Ставите: " + RpdDevices[Mathf.Clamp(h.Uses, 0, RpdDevices.Length - 1)].Name; }   // atmos_build_speed 1 s for devices
                if (h.Mode == 2) { seconds = 0.5f; return DuctAt(cell) ? null : "Прокладываете канал"; }   // plumbing_build_speed 5 ds
                if (h.Mode == 1) { seconds = 0.6f; return PipesAt(cell) != null && PipesAt(cell).Count > 0 ? "Снимаете трубу" : DuctAt(cell) ? "Снимаете канал" : null; }
                seconds = 0.4f;   // BM RPD: atmos pipes in 4 ds
                return "Укладываете трубу";
            }
            return null;
        }

        string RcdStep(ItemEntity h, Int2 cell, out float seconds, out int cost)
        {
            seconds = 0f;
            cost = 0;
            int i = Map.Index(cell.x, cell.y);
            int turf = Map.File.turfKind[i];
            DoorState door = Map.DoorAt(cell.x, cell.y);
            if (h.Mode == 2)
            {
                // RCD_AIRLOCK on a floor: 50 ds, 16 matter (BM floor rcd_vals)
                if (turf != StationFile.TurfFloor || door != null || Map.IsSolid(cell.x, cell.y) || FrameAt(cell) != null) return null;
                cost = 16; seconds = 5f; return "Ставите шлюз RCD";
            }
            if (h.Mode == 1 && door != null && door.Info.kind == "airlock" && !door.Info.windoor) { cost = 32; seconds = 5f; return "Разбираете шлюз RCD"; }   // airlock rcd_vals
            if (h.Mode >= 3)
            {
                // BM RCD_WINDOWGRILLE / RCD_MACHINE / RCD_COMPUTER / RCD_FURNISHING on a free floor
                if (turf != StationFile.TurfFloor || door != null || Map.IsSolid(cell.x, cell.y) || FrameAt(cell) != null || MachineAt(cell) != null) return null;
                switch (h.Mode)
                {
                    case 3: cost = 16; seconds = 3f; return "Ставите окно RCD";
                    case 4: cost = 20; seconds = 2f; return "Собираете каркас машины RCD";
                    case 5: cost = 20; seconds = 2f; return "Собираете каркас консоли RCD";
                    case 6: cost = 8; seconds = 1f; return "Ставите стул RCD";
                    default: cost = 12; seconds = 1.5f; return "Ставите стол RCD";
                }
            }
            if (h.Mode == 0)
            {
                if (turf == StationFile.TurfSpace) { cost = HasLattice(i) ? 1 : 3; return "Покрытие из RCD"; }
                if (turf == StationFile.TurfFloor) { cost = 16; seconds = 2f; return "Возводите стену RCD"; }
                return null;
            }
            if (turf == StationFile.TurfWall)
            {
                if (IsMineralRock(cell) || IsCaveEdge(i) || (WallMax(i) > 300f && !builtWalls.Contains(i) && !h.Def.type.Contains("/combat"))) return null;   // r-walls: canRturf only
                cost = 25; seconds = 4f; return "Разбираете стену RCD";
            }
            if (turf == StationFile.TurfFloor) { cost = 33; seconds = 5f; return "Разбираете пол RCD"; }
            return null;
        }

        /// <summary>The RCD's building modes past walls and airlocks: null when done, else why not.</summary>
        string RcdFurnish(CrewMember c, Int2 cell, int mode)
        {
            int dir = c.Facing == 1 ? 1 : c.Facing == 2 ? 4 : c.Facing == 3 ? 8 : 2;
            if (mode == 4 || mode == 5) { NewFrame(mode == 4 ? "machine" : "computer", mode == 4 ? 1 : 0, cell, dir); Changed(cell); return null; }
            if (mode == 3)
            {
                StructureTemplate g = TemplateFor("/obj/structure/grille");
                StationObject win = null;
                foreach (StationObject o in Map.File.objects)
                    if (o.kind == "window" && o.type.Contains("fulltile") && o.type.Contains("reinforced") && !o.type.Contains("plasma") && !o.type.Contains("shuttle") && o.s >= 0) { win = o; break; }
                if (g == null || win == null) return "Нет образца окна.";
                Map.AddObject(new StationObject { type = g.type, kind = "grille", name = g.name, s = g.s, layer = g.layer, dense = true, dir = 2, x = cell.x, y = cell.y });
                Map.AddObject(new StationObject { type = win.type, kind = "window", name = win.name, s = win.s, over = win.over, layer = win.layer, dense = true, dir = win.dir, x = cell.x, y = cell.y });
                if (objIntegrity != null && objIntegrity.Length < Map.File.objects.Length) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
                Atmos.SetBlocked(Map.Index(cell.x, cell.y), true);
                Changed(cell);
                return null;
            }
            StructureTemplate t = TemplateFor(mode == 6 ? "/obj/structure/chair" : "/obj/structure/table");
            if (t == null) return "Нет образца.";
            int k = Map.AddObject(new StationObject { type = t.type, kind = t.kind, name = t.name, s = t.s, layer = t.layer, dense = t.dense, dir = mode == 6 ? dir : 2, x = cell.x, y = cell.y });
            if (objIntegrity != null && objIntegrity.Length <= k) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            if (mode == 7) ResmoothTables(cell);
            Changed(cell);
            return null;
        }

        /// <summary>The RCD or RPD acting on a tile once the progress bar is through.</summary>
        public string RapidDo(CrewMember c, Int2 cell, ItemEntity h)
        {
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > (IsRcd(h.Def) ? 7.5f : 1.9f)) return "Слишком далеко.";
            int i = Map.Index(cell.x, cell.y);
            if (IsRcd(h.Def))
            {
                float s;
                int cost;
                if (RcdStep(h, cell, out s, out cost) == null) return "RCD здесь не сработает.";
                if (Matter(h) < cost) return "Не хватает материи: нужно " + cost + ", в RCD " + h.Matter + ".";
                if (Crew.Exists(o => o.Cell == cell && !o.Dead) && h.Mode == 0 && Map.File.turfKind[i] == StationFile.TurfFloor) return "На клетке кто-то стоит.";
                h.Matter -= cost;
                int turf = Map.File.turfKind[i];
                DoorState door = Map.DoorAt(cell.x, cell.y);
                if (h.Mode == 2)
                {
                    StationDoor look = DoorTemplate("/obj/machinery/door/airlock");
                    if (look == null) { h.Matter += cost; return "Нет образца шлюза."; }
                    DoorState built = Map.AddDoor(CopyDoor(look, cell.x, cell.y), false);
                    built.Info.access = new int[0];
                    RefreshDoorSeals(built);
                    Sfx("clang", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                    if (ObjectsChanged != null) ObjectsChanged(cell);
                    return "RCD: шлюз поставлен (материи " + h.Matter + "/" + RcdMaxMatter + ").";
                }
                if (h.Mode >= 3)
                {
                    string made = RcdFurnish(c, cell, h.Mode);
                    if (made != null) { h.Matter += cost; return made; }
                    Sfx("clang", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                    Effect("spark", new Vector2(cell.x + 0.5f, cell.y + 0.5f), new Vector2(cell.x + 0.5f, cell.y + 0.5f), new Color(0.5f, 0.9f, 1f), 0.4f);
                    return "RCD: готово (материи " + h.Matter + "/" + RcdMaxMatter + ").";
                }
                if (h.Mode == 1 && door != null)
                {
                    Map.RemoveDoor(door);
                    RefreshDoorSeals(door);
                    Sfx("clang", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                    if (ObjectsChanged != null) ObjectsChanged(cell);
                    return "RCD: шлюз разобран (материи " + h.Matter + "/" + RcdMaxMatter + ").";
                }
                Sfx("clang", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                Effect("spark", new Vector2(cell.x + 0.5f, cell.y + 0.5f), new Vector2(cell.x + 0.5f, cell.y + 0.5f), new Color(0.5f, 0.9f, 1f), 0.4f);
                if (h.Mode == 0)
                {
                    if (turf == StationFile.TurfSpace) SetTurf(cell, StationFile.TurfFloor, true);   // PlaceOnTop plating
                    else { SetTurf(cell, StationFile.TurfWall, true); builtWalls.Add(i); }          // PlaceOnTop /turf/closed/wall (a plain wall)
                }
                else if (turf == StationFile.TurfWall) SetTurf(cell, StationFile.TurfFloor, true);   // ScrapeAway: to plating
                else SetTurf(cell, StationFile.TurfSpace, false);                                    // the floor goes to space
                return "RCD: готово (материи " + h.Matter + "/" + RcdMaxMatter + ").";
            }
            if (IsPlumbRcd(h.Def))
            {
                string pm;
                PlumbBuild(c, cell, h, out pm);
                return pm;
            }
            if (IsRpd(h.Def))
            {
                if (h.Mode == 3) { string dm = PlaceAtmosDevice(c, cell, Mathf.Clamp(h.Uses, 0, RpdDevices.Length - 1), h.RpdDir); return dm ?? "Установлено: " + RpdDevices[Mathf.Clamp(h.Uses, 0, RpdDevices.Length - 1)].Name + " (выключено)."; }
                if (h.Mode == 2) return LayDuct(cell);
                if (h.Mode == 1)
                {
                    List<PipeSeg> here = PipesAt(cell);
                    if ((here == null || here.Count == 0) && RemoveDuct(cell)) return "Канал снят.";
                    if (here == null || here.Count == 0) return "Здесь нет трубы.";
                    PipeSeg top = here[here.Count - 1];
                    RemovePipe(top, true);
                    return "Труба снята.";
                }
                int layer = h.SigCode >= 1 && h.SigCode <= 5 ? h.SigCode : 3;
                return LayPipe(c, cell, layer, RpdColors[Mathf.Clamp(h.Uses % RpdColors.Length, 0, RpdColors.Length - 1)]);
            }
            return null;
        }

        /// <summary>A new pipe on a tile: it connects toward every pipe of its layer next to it (and the devices whose port
        /// faces it), and they turn toward it; a lone pipe runs along the way its layer goes or the layer's straight line.</summary>
        public string LayPipe(CrewMember c, Int2 cell, int layer, string color)
        {
            if (!Map.InBounds(cell.x, cell.y) || Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall) return "Сюда трубу не положить.";
            List<PipeSeg> at = PipesAt(cell);
            if (at != null && at.Exists(p => p.Layer == layer || p.Kind == "layer")) return "На этом слое здесь уже есть труба.";
            int dirs = 0;
            List<PipeSeg> turn = new List<PipeSeg>();
            foreach (int d in Card)
            {
                Int2 v = DirVec(d);
                Int2 n = new Int2(cell.x + v.x, cell.y + v.y);
                List<PipeSeg> next = PipesAt(n);
                if (next != null)
                    foreach (PipeSeg q in next)
                        if ((q.Layer == layer || q.Kind == "layer") && q.Kind != "he")
                        {
                            dirs |= d;
                            if ((q.Dirs & Reverse(d)) == 0 && q.Kind != "layer") turn.Add(q);
                        }
                // an atmos device on the next tile with a port pointing here (a vent, a pump, a connector)
                Machine m;
                if (machineAt.TryGetValue(Map.Index(n.x, n.y), out m) && IsAtmosDevice(m.Cls))
                    foreach (int pd in PortDirs(m)) if (pd != 0 && pd == Reverse(d) && (m.Info.layer == 0 || m.Info.layer == layer || (m.Info.layer <= 0 && layer == 3))) dirs |= d;
            }
            int count = 0;
            foreach (int d in Card) if ((dirs & d) != 0) count++;
            if (count == 1) dirs |= Reverse(dirs);    // a pipe joining one neighbour runs straight on
            if (count == 0)
            {
                Vector2 f = c != null ? FacingVec(c.Facing) : Vector2.up;
                dirs = Mathf.Abs(f.x) > 0.5f ? 4 | 8 : 1 | 2;
            }
            foreach (PipeSeg q in turn)
            {
                Int2 v = new Int2(cell.x - q.X, cell.y - q.Y);
                foreach (int d in Card) if (DirVec(d).x == v.x && DirVec(d).y == v.y) q.Dirs |= d;
            }
            // Surface-mounted pipes stay visible when the flooring changes.
            bool surfaceMounted = !UnderfloorExposed(cell);
            PipeSeg np = new PipeSeg { X = cell.x, Y = cell.y, Dirs = dirs, Layer = layer, Kind = "pipe", Color = color, Visible = surfaceMounted };
            AddPipe(np);
            Sfx("ratchet", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
            return "Труба уложена (слой " + layer + (turn.Count > 0 ? ", соединена с " + turn.Count + " соседн." : "") + ").";
        }

        /// <summary>A pipe taken off the map (RPD erase, buildmode): its share of the gas goes to the room; the neighbours that
        /// pointed at it close that node.</summary>
        public void RemovePipe(PipeSeg p, bool release)
        {
            int i = Map.Index(p.X, p.Y);
            GasMix net = PipeNet(p.Net);
            if (release && net != null)
            {
                int count = Pipes.FindAll(x => x.Net == p.Net).Count;
                PutToTile(i, net.Take(net.Moles / Mathf.Max(1, count)));
            }
            Pipes.Remove(p);
            List<PipeSeg> l;
            if (pipesAt.TryGetValue(i, out l)) l.Remove(p);
            pipesDirty = true;
            PipeVersion++;
            Sfx("ratchet", new Vector2(p.X + 0.5f, p.Y + 0.5f));
        }
    }
}
