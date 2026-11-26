using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class PartReq { public string type; public int count; }
    [Serializable] public class BoardDef { public string type, build, frame, name; public List<PartReq> parts = new List<PartReq>(); }
    [Serializable] public class MachineBoard { public string type, board; }

    /// <summary>BM circuit boards and the machines they build (Tools/import_construction.py → Data/construction.json).</summary>
    public static class ConstructionDB
    {
        [Serializable] class FileData { public List<BoardDef> boards = new List<BoardDef>(); public List<MachineBoard> machines = new List<MachineBoard>(); }
        static Dictionary<string, BoardDef> boards;
        static Dictionary<string, string> boardOf;

        static void Load()
        {
            if (boards != null) return;
            boards = new Dictionary<string, BoardDef>();
            boardOf = new Dictionary<string, string>();
            TextAsset t = Resources.Load<TextAsset>("Data/construction");
            if (t == null) return;
            FileData d = JsonUtility.FromJson<FileData>(t.text);
            foreach (BoardDef b in d.boards) boards[b.type] = b;
            foreach (MachineBoard m in d.machines) boardOf[m.type] = m.board;
        }

        public static void AddBoard(BoardDef b) { Load(); if (!boards.ContainsKey(b.type)) boards[b.type] = b; if (!boardOf.ContainsKey(b.build)) boardOf[b.build] = b.type; }
        public static BoardDef Board(string type) { Load(); BoardDef b; return type != null && boards.TryGetValue(type, out b) ? b : null; }
        public static BoardDef BoardFor(string machineType) { Load(); string b; return machineType != null && boardOf.TryGetValue(machineType, out b) ? Board(b) : null; }
    }

    /// <summary>Something being built or taken apart on a tile: a girder, a machine frame or a computer frame.</summary>
    public class Frame
    {
        public int X, Y;
        public string Kind;     // girder, machine, computer
        public int State;       // girder: 0 normal 1 displaced 2 reinforced 3 struts; machine: 1 bare 2 wired 3 board; computer: 0..4
        public int Dir = 2;
        public ItemEntity Board;
        public readonly List<ItemEntity> Parts = new List<ItemEntity>();
        public int Obj = -1;    // an invisible dense map object: frames and girders block the way
        public bool Anchored;   // machine frames: wrenched to the floor (BM constructable_frame default_unfasten_wrench)
        public Int2 Cell { get { return new Int2(X, Y); } }
    }

    /// <summary>One step a tool or a stack in hand would do here: a label for the progress bar, its time, the step.</summary>
    public class BuildStep
    {
        public string Label;
        public float Seconds;
        public Func<string> Do;
    }

    /// <summary>
    /// Building and taking apart by hand, as in BlueMoon:
    /// - walls (walls.dm, girders.dm): 2 metal sheets → girder; girder + 2 metal → wall, + plasteel → reinforced girder,
    ///   + plasteel → reinforced wall; a wrench loosens a girder, a screwdriver takes a loose one apart; a lit welder
    ///   slices a wall down to its girder; a reinforced wall comes apart in BM's seven steps (r_wall d_state):
    ///   wirecutters, screwdriver, welder, crowbar, wrench, welder, crowbar — each step undone by the tool before it;
    /// - machines (constructable_frame.dm): 5 metal → frame; 5 cable → wired; the board; the parts it asks for;
    ///   a screwdriver finishes it. A screwdriver opens a machine's panel, a crowbar then takes it apart into a wired
    ///   frame, its board and parts;
    /// - consoles (buildandrepair.dm): 5 metal → frame; wrench anchors; the board; screwdriver; 5 cable; 2 glass;
    ///   screwdriver finishes it. A screwdriver takes a console back to its frame;
    /// - windows: a screwdriver unfastens, a wrench takes it apart into glass; 2 glass on a grille make a window;
    ///   wirecutters take a grille apart into rods; a wrench takes a table apart.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Frame> Frames = new List<Frame>();
        public readonly Dictionary<int, int> RWallStage = new Dictionary<int, int>();   // reinforced wall d_state by tile
        readonly HashSet<int> panelOpen = new HashSet<int>();                          // machines with their panel open (by id)
        readonly HashSet<int> looseWindows = new HashSet<int>();                       // windows unfastened (by object)
        public event Action FramesChanged;

        public const string Metal = "/obj/item/stack/sheet/metal", Plasteel = "/obj/item/stack/sheet/plasteel", Glass = "/obj/item/stack/sheet/glass",
            RGlass = "/obj/item/stack/sheet/rglass", Cable = "/obj/item/stack/cable_coil", Rods = "/obj/item/stack/rods";

        public Frame FrameAt(Int2 cell) { return Frames.Find(f => f.X == cell.x && f.Y == cell.y); }
        public bool PanelOpen(Machine m) { return m != null && panelOpen.Contains(m.Id); }

        static bool Is(ItemEntity h, string stack) { return h != null && (h.Def.type == stack || h.Def.type.StartsWith(stack + "/")); }
        static bool Tool(ItemEntity h, string tool) { return h != null && h.Def.tool == tool; }
        static bool LitWelder(ItemEntity h) { return h != null && h.Def.tool == "welder" && h.On; }

        void Changed(Int2 cell)
        {
            if (FramesChanged != null) FramesChanged();
            if (ObjectsChanged != null) ObjectsChanged(cell);
        }

        void DropStack(string type, int n, Int2 cell)
        {
            if (n <= 0) return;
            ItemEntity e = SpawnItem(type, new Vector2(cell.x + 0.3f + Random01 * 0.4f, cell.y + 0.3f + Random01 * 0.4f));
            if (e != null) e.Amount = n;
        }

        Frame NewFrame(string kind, int state, Int2 cell, int dir)
        {
            Frame f = new Frame { X = cell.x, Y = cell.y, Kind = kind, State = state, Dir = dir };
            StationObject o = new StationObject { type = kind == "girder" ? "/obj/structure/girder" : kind == "airlock" ? "/obj/structure/door_assembly" : kind == "firelock" ? "/obj/structure/firelock_frame" : "/obj/structure/frame/" + kind, kind = kind == "girder" ? "girder" : "frame",
                name = kind == "girder" ? "балка" : kind == "machine" ? "каркас машины" : kind == "airlock" ? "каркас шлюза" : kind == "firelock" ? "каркас пожарной двери" : "каркас консоли", s = -1, layer = 2.9f, dense = true, dir = dir, x = cell.x, y = cell.y };
            f.Obj = Map.AddObject(o);
            if (objIntegrity != null && objIntegrity.Length <= f.Obj) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            Frames.Add(f);
            return f;
        }

        void RemoveFrame(Frame f)
        {
            if (f.Obj >= 0) Map.RemoveObject(f.Obj);
            Frames.Remove(f);
        }

        /// <summary>BM stack recipes that put down a frame or a girder (metal: girder, machine frame, computer frame).</summary>
        public string PlaceFrame(CrewMember c, ItemEntity sheet, string result, int cost)
        {
            string kind = result == "/obj/structure/girder" ? "girder" : result == "/obj/structure/frame/machine" ? "machine" : result == "/obj/structure/frame/computer" ? "computer" : null;
            if (kind == null) return null;
            if (sheet == null || sheet.Amount < cost) return "Не хватает листов: нужно " + cost + ".";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (BuildTarget.HasValue && AdjacentCells(c.Cell, BuildTarget.Value) && FreeForFrame(BuildTarget.Value)) at = BuildTarget.Value;   // the placement ghost's tile
            if (!FreeForFrame(at)) at = c.Cell;
            if (!FreeForFrame(at)) return "Здесь не построить.";
            if (kind == "girder" && Map.File.turfKind[Map.Index(at.x, at.y)] != StationFile.TurfFloor) return "Балку ставят на пол.";
            if (Crew.Exists(o => o != c && o.Cell == at)) return "Мешает человек.";
            UseStack(c, sheet, cost);
            int dir = c.Facing == 1 ? 1 : c.Facing == 2 ? 4 : c.Facing == 3 ? 8 : 2;
            NewFrame(kind, kind == "machine" ? 1 : 0, at, dir);
            Sfx("ratchet", c.Position);
            Changed(at);
            return kind == "girder" ? "Балка поставлена: два листа металла сделают из неё стену." : kind == "machine" ? "Каркас машины: дальше 5 кабеля." : "Каркас консоли: закрепите гаечным ключом.";
        }

        bool FreeForFrame(Int2 at)
        {
            if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null || FrameAt(at) != null) return false;
            return Map.File.turfKind[Map.Index(at.x, at.y)] == StationFile.TurfFloor;
        }

        public bool IsReinforcedWall(Int2 cell) { return Map.InBounds(cell.x, cell.y) && Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall && IsReinforced(Map.Index(cell.x, cell.y)); }

        bool IsReinforced(int i)
        {
            int s = Map.File.turfSmooth.Length > i ? Map.File.turfSmooth[i] : -1;
            return s >= 0 && s < Map.File.smoothSets.Length && (Map.File.smoothSets[s].icon ?? "").Contains("reinforced");
        }

        int ReinforcedSet()
        {
            for (int s = 0; s < Map.File.smoothSets.Length; s++) if ((Map.File.smoothSets[s].icon ?? "").Contains("reinforced")) return s;
            return -1;
        }

        void MakeWall(Int2 cell, bool reinforced)
        {
            int i = Map.Index(cell.x, cell.y);
            SetTurf(cell, StationFile.TurfWall, false);
            int rs = ReinforcedSet();
            if (reinforced && rs >= 0 && Map.File.turfSmooth.Length == Map.File.turfKind.Length)
            {
                Map.File.turfSmooth[i] = rs;
                if (Map.File.smoothSets[rs].sprites.Length > 0) Map.File.turfSprite[i] = Map.File.smoothSets[rs].sprites[0];
                ResmoothAround(cell);
                if (ObjectsChanged != null) ObjectsChanged(cell);
            }
            RWallStage.Remove(i);
        }

        /// <summary>The wall comes down to a girder and its sheets (BM dismantle_wall).</summary>
        void DismantleWall(Int2 cell, bool reinforced)
        {
            int i = Map.Index(cell.x, cell.y);
            RWallStage.Remove(i);
            SetTurf(cell, StationFile.TurfFloor, true);
            NewFrame("girder", reinforced ? 2 : 0, cell, 2);
            DropStack(reinforced ? Plasteel : Metal, reinforced ? 1 : 2, cell);
            Changed(cell);
        }

        /// <summary>What the held thing does on this tile, by hand, as BM attackby / tool_act would: null when nothing.</summary>
        public BuildStep PlanBuild(CrewMember c, Int2 cell, ItemEntity h, int obj, Machine mach, DoorState door)
        {
            if (h == null || !Map.InBounds(cell.x, cell.y)) return null;
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.9f) return null;
            Frame f = FrameAt(cell);
            if (f != null) return f.Kind == "girder" ? PlanGirder(c, f, h) : f.Kind == "machine" ? PlanMachineFrame(c, f, h) : f.Kind == "airlock" ? PlanAirlockFrame(c, f, h) : f.Kind == "firelock" ? PlanFirelockFrame(c, f, h) : PlanComputerFrame(c, f, h);
            int i = Map.Index(cell.x, cell.y);
            // the thing clicked first (a sign or a poster on a wall, an alarm on it): its own BM tool step before the wall's
            int target = obj >= 0 ? obj : mach != null && door == null ? mach.ObjIndex : -1;
            if (target >= 0) { BuildStep td = PlanDeconstruct(c, target, h); if (td != null) return td; }
            if (Map.File.turfKind[i] == StationFile.TurfWall && !IsMineralRock(cell) && !IsCaveEdge(i)) { BuildStep ws = PlanWall(c, cell, h); if (ws != null) return ws; }
            if (mach != null && door == null) { BuildStep ms = PlanMachine(c, mach, h); if (ms != null) return ms; }
            if (obj >= 0 && !Map.Removed[obj]) { BuildStep ps = PlanStructure(c, obj, h); if (ps != null) return ps; }
            foreach (int k in Map.ObjectsAt(cell.x, cell.y))
                if (!Map.Removed[k]) { string kd = Map.File.objects[k].kind; if (kd == "grille" || kd == "window" || kd == "table") { BuildStep s = PlanStructure(c, k, h); if (s != null) return s; } }
            // everything else BM takes apart with a tool (Data/deconstruct.json): the clicked thing, else the top one here
            if (mach != null && door == null && mach.ObjIndex >= 0) { BuildStep md = PlanDeconstruct(c, mach.ObjIndex, h); if (md != null) return md; }
            if (obj >= 0) { BuildStep od = PlanDeconstruct(c, obj, h); if (od != null) return od; }
            int top = -1;
            foreach (int k in Map.ObjectsAt(cell.x, cell.y))
                if (!Map.Removed[k] && DeconOf(Map.File.objects[k].type) != null && (top < 0 || Map.File.objects[k].layer > Map.File.objects[top].layer)) top = k;
            if (top >= 0) return PlanDeconstruct(c, top, h);
            return null;
        }

        BuildStep Step(string label, float seconds, Func<string> done) { return new BuildStep { Label = label, Seconds = seconds, Do = done }; }

        // ------------------------------------------------------------ walls

        BuildStep PlanWall(CrewMember c, Int2 cell, ItemEntity h)
        {
            int i = Map.Index(cell.x, cell.y);
            if (!IsReinforced(i))
            {
                if (!LitWelder(h)) return null;
                return Step("Разрезаете стену сваркой", 10f, () => { if (Map.File.turfKind[i] != StationFile.TurfWall) return null; Sfx("welder", c.Position); DismantleWall(cell, false); return "Стена разрезана: осталась балка и два листа."; });
            }
            int st;
            RWallStage.TryGetValue(i, out st);
            // BM r_wall d_state: each step forward with one tool, back with the tool of the step before
            Func<int, string, float, string, BuildStep> go = (next, label, secs, msg) => Step(label, secs, () =>
            {
                int now; RWallStage.TryGetValue(i, out now);
                if (now != st || Map.File.turfKind[i] != StationFile.TurfWall) return null;
                if (next == 7) { DismantleWall(cell, true); return msg; }
                if (next == 0) RWallStage.Remove(i); else RWallStage[i] = next;
                Changed(cell);
                return msg;
            });
            switch (st)
            {
                case 0: if (Tool(h, "wirecutter")) return go(1, "Перекусываете внешнюю решётку", 0.5f, "Внешняя решётка перекушена."); break;
                case 1:
                    if (Tool(h, "screwdriver")) return go(2, "Откручиваете опорные линии", 4f, "Опорные линии сняты, видна обшивка.");
                    if (Tool(h, "wirecutter")) return go(0, "Восстанавливаете решётку", 0.5f, "Решётка на месте."); break;
                case 2:
                    if (LitWelder(h)) return go(3, "Прорезаете обшивку", 6f, "Обшивка прорезана.");
                    if (Tool(h, "screwdriver")) return go(1, "Закрепляете опорные линии", 4f, "Опорные линии на месте."); break;
                case 3:
                    if (Tool(h, "crowbar")) return go(4, "Отгибаете обшивку", 10f, "Обшивка снята, видны анкерные болты.");
                    if (LitWelder(h)) return go(2, "Привариваете обшивку", 6f, "Обшивка заварена."); break;
                case 4:
                    if (Tool(h, "wrench")) return go(5, "Откручиваете анкерные болты", 4f, "Болты сняты, видны опорные стержни.");
                    if (Tool(h, "crowbar")) return go(3, "Возвращаете обшивку", 2f, "Обшивка на месте."); break;
                case 5:
                    if (LitWelder(h)) return go(6, "Прорезаете опорные стержни", 10f, "Стержни прорезаны, осталась внешняя оболочка.");
                    if (Tool(h, "wrench")) return go(4, "Затягиваете болты", 4f, "Болты затянуты."); break;
                case 6:
                    if (Tool(h, "crowbar")) return go(7, "Снимаете внешнюю оболочку", 10f, "Армированная стена разобрана: армированная балка и лист пластали.");
                    if (LitWelder(h)) return go(5, "Привариваете стержни", 10f, "Стержни приварены."); break;
            }
            return null;
        }

        // ------------------------------------------------------------ girders

        BuildStep PlanGirder(CrewMember c, Frame f, ItemEntity h)
        {
            int st = f.State;
            Func<bool> same = () => Frames.Contains(f) && f.State == st;
            switch (st)
            {
                case 0:
                    if (Is(h, Metal)) return h.Amount < 2 ? Step("Нужно 2 листа металла", 0f, () => "Нужно 2 листа металла.") :
                        Step("Обшиваете балку", 4f, () => { if (!same() || h.Amount < 2) return null; UseStack(c, h, 2); RemoveFrame(f); MakeWall(f.Cell, false); Sfx("ratchet", c.Position); return "Стена готова."; });
                    if (Is(h, Plasteel)) return Step("Армируете балку", 4f, () => { if (!same()) return null; UseStack(c, h, 1); f.State = 2; Changed(f.Cell); return "Балка армирована: ещё лист пластали — и будет армированная стена."; });
                    if (Tool(h, "wrench")) return Step("Откручиваете балку", 4f, () => { if (!same()) return null; f.State = 1; Changed(f.Cell); Sfx("ratchet", c.Position); return "Балка откреплена: отвёрткой её можно разобрать."; });
                    break;
                case 1:
                    if (Tool(h, "wrench")) return Step("Закрепляете балку", 4f, () => { if (!same()) return null; f.State = 0; Changed(f.Cell); Sfx("ratchet", c.Position); return "Балка закреплена."; });
                    if (Tool(h, "screwdriver")) return Step("Разбираете балку", 4f, () => { if (!same()) return null; RemoveFrame(f); DropStack(Metal, 2, f.Cell); Changed(f.Cell); Sfx("screwdriver", c.Position); return "Балка разобрана: два листа металла."; });
                    break;
                case 2:
                    if (Is(h, Plasteel)) return Step("Обшиваете армированную балку", 5f, () => { if (!same()) return null; UseStack(c, h, 1); RemoveFrame(f); MakeWall(f.Cell, true); Sfx("ratchet", c.Position); return "Армированная стена готова."; });
                    if (Tool(h, "screwdriver")) return Step("Откручиваете распорки", 4f, () => { if (!same()) return null; f.State = 3; Changed(f.Cell); return "Распорки откручены: кусачки снимут внутреннюю решётку."; });
                    break;
                case 3:
                    if (Tool(h, "screwdriver")) return Step("Закрепляете распорки", 4f, () => { if (!same()) return null; f.State = 2; Changed(f.Cell); return "Распорки на месте."; });
                    if (Tool(h, "wirecutter")) return Step("Снимаете внутреннюю решётку", 4f, () => { if (!same()) return null; f.State = 0; DropStack(Plasteel, 1, f.Cell); Changed(f.Cell); return "Решётка снята: обычная балка и лист пластали."; });
                    break;
            }
            return null;
        }

        // ------------------------------------------------------------ machine frames

        BuildStep PlanMachineFrame(CrewMember c, Frame f, ItemEntity h)
        {
            int st = f.State;
            Func<bool> same = () => Frames.Contains(f) && f.State == st;
            if ((st == 1 || st == 2) && Tool(h, "wrench"))
                return Step(f.Anchored ? "Откручиваете каркас" : "Прикручиваете каркас", 4f, () => { if (!same()) return null; f.Anchored = !f.Anchored; Changed(f.Cell); return f.Anchored ? "Каркас прикручен к полу." : "Каркас откручен: его можно тащить."; });
            switch (st)
            {
                case 1:
                    if (Is(h, Cable)) return h.Amount < 5 ? Step("Нужно 5 кабеля", 0f, () => "Нужно 5 метров кабеля.") :
                        Step("Прокладываете проводку", 2f, () => { if (!same() || h.Amount < 5) return null; UseStack(c, h, 5); f.State = 2; Changed(f.Cell); return "Каркас подключён: вставьте плату."; });
                    if (LitWelder(h)) return Step("Разрезаете каркас", 3f, () => { if (!same()) return null; RemoveFrame(f); DropStack(Metal, 5, f.Cell); Changed(f.Cell); return "Каркас разрезан: 5 листов металла."; });
                    break;
                case 2:
                    if (Tool(h, "wirecutter")) return Step("Снимаете проводку", 1f, () => { if (!same()) return null; f.State = 1; DropStack(Cable, 5, f.Cell); Changed(f.Cell); return "Проводка снята."; });
                    if (h.Def.type.StartsWith("/obj/item/circuitboard/"))
                    {
                        BoardDef b = ConstructionDB.Board(h.Def.type);
                        if (b == null || b.frame != "machine") return Step("Плата не подходит", 0f, () => "Эта плата не для машинного каркаса.");
                        return Step("Вставляете плату", 0.5f, () => { if (!same() || h.Holder != c) return null; Unhold(c, h); h.InItem = null; h.Pos = f.Cell.ToCenter(); f.Board = h; f.State = 3; Changed(f.Cell); return "Плата вставлена. Нужно: " + MissingParts(f) + "."; });
                    }
                    break;
                case 3:
                    if (Tool(h, "crowbar")) return Step("Вынимаете плату и детали", 1f, () =>
                    {
                        if (!same()) return null;
                        foreach (ItemEntity p in f.Parts) { p.Pos = f.Cell.ToCenter(); AddToCell(p); }
                        f.Parts.Clear();
                        if (f.Board != null) { f.Board.Pos = f.Cell.ToCenter(); AddToCell(f.Board); f.Board = null; }
                        f.State = 2;
                        if (ItemsChanged != null) ItemsChanged(f.Cell);
                        Changed(f.Cell);
                        return "Плата и детали вынуты.";
                    });
                    if (Tool(h, "screwdriver"))
                    {
                        string miss = MissingParts(f);
                        if (miss.Length > 0) return Step("Не хватает деталей", 0f, () => "Не хватает: " + miss + ".");
                        return Step("Собираете машину", 2f, () => { if (!same()) return null; return FinishMachine(c, f); });
                    }
                    PartReq need = NeededPart(f, h);
                    if (need != null) return Step("Устанавливаете деталь", 0.3f, () => { if (!same()) return null; return InsertPart(c, f, h, need); });
                    break;
            }
            return null;
        }

        int PartsCount(Frame f, string type)
        {
            int n = 0;
            foreach (ItemEntity p in f.Parts) if (p.Def.type == type || p.Def.type.StartsWith(type + "/")) n += p.Def.type.StartsWith("/obj/item/stack") ? p.Amount : 1;
            return n;
        }

        PartReq NeededPart(Frame f, ItemEntity h)
        {
            BoardDef b = f.Board != null ? ConstructionDB.Board(f.Board.Def.type) : null;
            if (b == null || h == null) return null;
            foreach (PartReq r in b.parts)
                if ((h.Def.type == r.type || h.Def.type.StartsWith(r.type + "/")) && PartsCount(f, r.type) < r.count) return r;
            return null;
        }

        string MissingParts(Frame f)
        {
            BoardDef b = f.Board != null ? ConstructionDB.Board(f.Board.Def.type) : null;
            if (b == null) return "плата";
            List<string> l = new List<string>();
            foreach (PartReq r in b.parts)
            {
                int have = PartsCount(f, r.type);
                if (have < r.count)
                {
                    ItemDef d = Content.ItemLike(r.type);
                    l.Add((d != null ? d.name : r.type.Substring(r.type.LastIndexOf('/') + 1)) + " ×" + (r.count - have));
                }
            }
            return string.Join(", ", l.ToArray());
        }

        string InsertPart(CrewMember c, Frame f, ItemEntity h, PartReq r)
        {
            int left = r.count - PartsCount(f, r.type);
            if (h.Def.type.StartsWith("/obj/item/stack"))
            {
                int n = Mathf.Min(left, h.Amount);
                ItemEntity piece = SpawnItem(h.Def, f.Cell.ToCenter(), false);
                RemoveFromCell(piece);
                piece.Amount = n;
                f.Parts.Add(piece);
                UseStack(c, h, n);
            }
            else
            {
                Unhold(c, h);
                h.Pos = f.Cell.ToCenter();
                f.Parts.Add(h);
            }
            Sfx("ratchet", c.Position);
            string miss = MissingParts(f);
            return miss.Length == 0 ? "Все детали на месте: отвёрткой завершите сборку." : "Ещё нужно: " + miss + ".";
        }

        static readonly string[] NoRebuild = { "apc", "smes", "generator", "solar", "tracker", "emitter", "field_gen", "turbine", "ame", "door_button", "closet", "suit_storage" };

        /// <summary>How a machine type looks and is set up (its map object and data), kept even after the last one is taken apart.</summary>
        class MachineTemplate { public StationObject Obj; public StationMachine Info; public string Cls, Name, Type; }
        Dictionary<string, List<MachineTemplate>> templates;

        void Remember(Machine m)
        {
            if (m.ObjIndex < 0 || m.ObjIndex >= Map.File.objects.Length) return;
            StationObject o = Map.File.objects[m.ObjIndex];
            List<MachineTemplate> l;
            if (!templates.TryGetValue(m.Type, out l)) { l = new List<MachineTemplate>(); templates[m.Type] = l; }
            if (l.Exists(t => t.Obj.dir == o.dir)) return;
            l.Add(new MachineTemplate
            {
                Obj = new StationObject { type = o.type, kind = o.kind, name = o.name, s = o.s, over = o.over, layer = o.layer, dense = o.dense, dir = o.dir, px = o.px, py = o.py },
                Info = JsonUtility.FromJson<StationMachine>(JsonUtility.ToJson(m.Info)), Cls = m.Cls, Name = m.Name, Type = m.Type,
            });
        }

        MachineTemplate TemplateMachine(string type, int dir)
        {
            if (templates == null) { templates = new Dictionary<string, List<MachineTemplate>>(); foreach (Machine m in Machines) Remember(m); }
            if (type == ShieldGenType)   // SierraBay12 hull shield generator: drawn by ShieldView
                return new MachineTemplate
                {
                    Obj = new StationObject { type = type, kind = "machine", name = "Генератор щита корпуса", s = -1, layer = 3f, dense = true, dir = dir },
                    Info = new StationMachine { cls = "shieldgen", type = type, name = "Генератор щита корпуса", dir = dir }, Cls = "shieldgen", Name = "Генератор щита корпуса", Type = type,
                };
            if (type == MultiChargerType)   // WhiteMoon multi-cell charging rack: the cell charger's look, four slots
            {
                MachineTemplate cc = TemplateMachine("/obj/machinery/cell_charger", dir);
                if (cc != null)
                    return new MachineTemplate
                    {
                        Obj = new StationObject { type = type, kind = cc.Obj.kind, name = "Стойка зарядки батарей", s = cc.Obj.s, over = cc.Obj.over, layer = cc.Obj.layer, dense = cc.Obj.dense, dir = dir, px = cc.Obj.px, py = cc.Obj.py },
                        Info = new StationMachine { cls = "cell_charger_multi", type = type, name = "Стойка зарядки батарей", dir = dir }, Cls = "cell_charger_multi", Name = "Стойка зарядки батарей", Type = type,
                    };
            }
            if (type == AmmoBenchType)   // WhiteMoon ammunitions workbench: drawn by MoldView
                return new MachineTemplate
                {
                    Obj = new StationObject { type = type, kind = "machine", name = "Верстак боеприпасов", s = -1, layer = 3f, dense = true, dir = dir },
                    Info = new StationMachine { cls = "ammo_workbench", type = type, name = "Верстак боеприпасов", dir = dir }, Cls = "ammo_workbench", Name = "Верстак боеприпасов", Type = type,
                };
            if (type == BsMinerType)   // BM modular_sand bluespace miner: no map copy; drawn by BsMinerView
                return new MachineTemplate
                {
                    Obj = new StationObject { type = type, kind = "machine", name = "Блюспейс-майнер", s = -1, layer = 3f, dense = true, dir = dir },
                    Info = new StationMachine { cls = "bsminer", type = type, name = "Блюспейс-майнер", dir = dir }, Cls = "bsminer", Name = "Блюспейс-майнер", Type = type,
                };
            List<MachineTemplate> l;
            if (!templates.TryGetValue(type, out l) || l.Count == 0)
            {
                // a machine the map has none of: the importer's structure template, when it has a working class here
                foreach (StructureTemplate st in Map.File.templates)
                    if (st.type == type && !string.IsNullOrEmpty(st.cls))
                        return new MachineTemplate
                        {
                            Obj = new StationObject { type = st.type, kind = st.kind, name = st.name, s = st.s, layer = st.layer, dense = st.dense, dir = dir },
                            Info = new StationMachine { cls = st.cls, type = st.type, name = st.name, dir = dir }, Cls = st.cls, Name = st.name, Type = st.type,
                        };
                return null;
            }
            return l.Find(t => t.Obj.dir == dir) ?? l[0];
        }

        /// <summary>Tests: a machine stood up from its template the way FinishMachine does.</summary>
        public Machine PlaceTemplateMachineForTest(string type, Int2 at)
        {
            MachineTemplate t = TemplateMachine(type, 2);
            if (t == null || !Map.InBounds(at.x, at.y)) return null;
            StationObject to = t.Obj;
            int idx = Map.AddObject(new StationObject { type = to.type, kind = to.kind, name = to.name, s = to.s, layer = to.layer, dense = to.dense, dir = to.dir, x = at.x, y = at.y });
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine info = JsonUtility.FromJson<StationMachine>(JsonUtility.ToJson(t.Info));
            info.x = at.x; info.y = at.y; info.obj = idx;
            Machine m = new Machine { Cls = t.Cls, Type = t.Type, X = at.x, Y = at.y, Name = t.Name, Info = info, ObjIndex = idx, On = true };
            m.Area = Map.File.area[Map.Index(at.x, at.y)];
            RegisterMachine(m);
            return m;
        }

        public static bool Rebuildable(Machine m) { return m != null && Array.IndexOf(NoRebuild, m.Cls) < 0 && !IsAtmosDevice(m.Cls); }

        string FinishMachine(CrewMember c, Frame f)
        {
            BoardDef b = ConstructionDB.Board(f.Board.Def.type);
            MachineTemplate t = b != null ? TemplateMachine(b.build, f.Dir) : null;
            if (t == null || Array.IndexOf(NoRebuild, t.Cls) >= 0 || IsAtmosDevice(t.Cls)) return "Сборка этой машины на станции пока не поддерживается.";
            StationObject to = t.Obj;
            RemoveFrame(f);
            StationObject n = new StationObject { type = to.type, kind = to.kind, name = to.name, s = to.s, over = to.over, layer = to.layer, dense = to.dense, dir = to.dir, px = to.px, py = to.py, x = f.X, y = f.Y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine info = JsonUtility.FromJson<StationMachine>(JsonUtility.ToJson(t.Info));
            info.x = f.X; info.y = f.Y; info.obj = idx;
            Machine m = new Machine { Cls = t.Cls, Type = t.Type, X = f.X, Y = f.Y, Name = t.Name, Info = info, ObjIndex = idx, On = true };
            m.Area = Map.File.area[Map.Index(f.X, f.Y)];
            RegisterMachine(m);
            if (m.Cls == "hydro_tray" && m.Plant == null) m.Plant = new PlantTray { Soil = m.Type.Contains("/soil") };   // a rebuilt or new tray
            // the board and the parts go into the machine (BM component_parts): kept, so taking it apart gives the same ones back
            List<ItemEntity> kept = new List<ItemEntity>();
            if (f.Board != null) { Destroy(f.Board); kept.Add(f.Board); }
            foreach (ItemEntity p in f.Parts) { Destroy(p); kept.Add(p); }
            if (f.Board != null) builtParts[m] = kept;
            Sfx("screwdriver", c.Position);
            PowerDirty = true;
            Changed(f.Cell);
            return m.Name + " собран" + (m.Name.EndsWith("а") ? "а" : "") + ".";
        }

        // ------------------------------------------------------------ computer frames

        BuildStep PlanComputerFrame(CrewMember c, Frame f, ItemEntity h)
        {
            int st = f.State;
            Func<bool> same = () => Frames.Contains(f) && f.State == st;
            switch (st)
            {
                case 0:
                    if (Tool(h, "wrench")) return Step("Закрепляете каркас", 2f, () => { if (!same()) return null; f.State = 1; Changed(f.Cell); Sfx("ratchet", c.Position); return "Каркас закреплён: вставьте плату консоли."; });
                    if (LitWelder(h)) return Step("Разрезаете каркас", 2f, () => { if (!same()) return null; RemoveFrame(f); DropStack(Metal, 5, f.Cell); Changed(f.Cell); return "Каркас разрезан: 5 листов металла."; });
                    break;
                case 1:
                    if (f.Board == null && Tool(h, "wrench")) return Step("Откручиваете каркас", 2f, () => { if (!same()) return null; f.State = 0; Changed(f.Cell); return "Каркас откреплён."; });
                    if (f.Board == null && h.Def.type.StartsWith("/obj/item/circuitboard/"))
                    {
                        BoardDef b = ConstructionDB.Board(h.Def.type);
                        if (b == null || b.frame != "computer") return Step("Плата не подходит", 0f, () => "Эта плата не для консоли.");
                        return Step("Вставляете плату", 0.5f, () => { if (!same() || f.Board != null) return null; Unhold(c, h); h.Pos = f.Cell.ToCenter(); f.Board = h; Changed(f.Cell); return "Плата вставлена: закрепите отвёрткой."; });
                    }
                    if (f.Board != null && Tool(h, "crowbar")) return Step("Вынимаете плату", 0.5f, () => { if (!same() || f.Board == null) return null; f.Board.Pos = f.Cell.ToCenter(); AddToCell(f.Board); f.Board = null; if (ItemsChanged != null) ItemsChanged(f.Cell); Changed(f.Cell); return "Плата вынута."; });
                    if (f.Board != null && Tool(h, "screwdriver")) return Step("Закрепляете плату", 1f, () => { if (!same()) return null; f.State = 2; Changed(f.Cell); return "Плата закреплена: нужно 5 кабеля."; });
                    break;
                case 2:
                    if (Tool(h, "screwdriver")) return Step("Откручиваете плату", 1f, () => { if (!same()) return null; f.State = 1; Changed(f.Cell); return "Плата откручена."; });
                    if (Is(h, Cable)) return h.Amount < 5 ? Step("Нужно 5 кабеля", 0f, () => "Нужно 5 метров кабеля.") :
                        Step("Прокладываете проводку", 2f, () => { if (!same() || h.Amount < 5) return null; UseStack(c, h, 5); f.State = 3; Changed(f.Cell); return "Проводка готова: нужно 2 листа стекла."; });
                    break;
                case 3:
                    if (Tool(h, "wirecutter")) return Step("Снимаете проводку", 1f, () => { if (!same()) return null; f.State = 2; DropStack(Cable, 5, f.Cell); Changed(f.Cell); return "Проводка снята."; });
                    if (Is(h, Glass) && !Is(h, RGlass)) return h.Amount < 2 ? Step("Нужно 2 листа стекла", 0f, () => "Нужно 2 листа стекла.") :
                        Step("Ставите экран", 2f, () => { if (!same() || h.Amount < 2) return null; UseStack(c, h, 2); f.State = 4; Changed(f.Cell); return "Экран на месте: отвёрткой завершите сборку."; });
                    break;
                case 4:
                    if (Tool(h, "crowbar")) return Step("Снимаете экран", 1f, () => { if (!same()) return null; f.State = 3; DropStack(Glass, 2, f.Cell); Changed(f.Cell); return "Экран снят."; });
                    if (Tool(h, "screwdriver")) return Step("Подключаете монитор", 1f, () => { if (!same()) return null; return FinishMachine(c, f); });
                    break;
            }
            return null;
        }

        // ------------------------------------------------------------ taking machines and consoles apart

        BuildStep PlanMachine(CrewMember c, Machine m, ItemEntity h)
        {
            if (m.ObjIndex < 0 || Map.Removed[m.ObjIndex] || !Rebuildable(m) || m.Broken) return null;   // a broken one is repaired first
            BoardDef b = ConstructionDB.BoardFor(m.Type);
            if (b == null) return null;
            bool console = b.frame == "computer";
            if (console)
            {
                if (!Tool(h, "screwdriver")) return null;
                return Step("Отключаете монитор", 2f, () => { if (m.ObjIndex < 0 || Map.Removed[m.ObjIndex]) return null; return TakeApart(c, m, b); });
            }
            if (Tool(h, "screwdriver"))
                return Step(PanelOpen(m) ? "Закрываете панель" : "Откручиваете панель", 0.5f, () =>
                {
                    if (!panelOpen.Remove(m.Id)) panelOpen.Add(m.Id);
                    Sfx("screwdriver", c.Position);
                    return PanelOpen(m) ? m.Name + ": панель открыта (лом — разобрать)." : m.Name + ": панель закрыта.";
                });
            if (Tool(h, "crowbar") && PanelOpen(m)) return Step("Разбираете машину", 3f, () => { if (m.ObjIndex < 0 || Map.Removed[m.ObjIndex]) return null; return TakeApart(c, m, b); });
            return null;
        }

        /// <summary>BM deconstruct: a machine leaves a wired frame, its board and its parts; a console its frame with the board, cable and glass in.</summary>
        readonly Dictionary<Machine, List<ItemEntity>> builtParts = new Dictionary<Machine, List<ItemEntity>>();

        void RestoreItem(ItemEntity e, Vector2 at)
        {
            e.Holder = null; e.InItem = null; e.Container = null;
            e.Pos = at;
            if (!Items.Contains(e)) Items.Add(e);
            AddToCell(e);
        }

        string TakeApart(CrewMember c, Machine m, BoardDef b)
        {
            Int2 cell = new Int2(m.X, m.Y);
            StationObject o = Map.File.objects[m.ObjIndex];
            TemplateMachine(m.Type, o.dir);   // make sure the templates exist before this one goes
            Remember(m);
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents)) { e.Container = null; e.Pos = m.Center; AddToCell(e); }
            m.Contents.Clear();
            Map.RemoveObject(m.ObjIndex);
            Machines.Remove(m);
            List<Machine> l;
            if (byClass.TryGetValue(m.Cls, out l)) l.Remove(m);
            int key = m.X + m.Y * Map.Width;
            if (machineAt.ContainsKey(key) && machineAt[key] == m) machineAt.Remove(key);
            panelOpen.Remove(m.Id);
            machineByObject = null;
            List<ItemEntity> keptParts;
            builtParts.TryGetValue(m, out keptParts);
            builtParts.Remove(m);
            ItemEntity board;
            if (keptParts != null && keptParts.Count > 0) { board = keptParts[0]; RestoreItem(board, m.Center); }
            else board = SpawnItem(b.type, m.Center);
            if (b.frame == "computer")
            {
                if (board != null) { RemoveFromCell(board); }
                Frame f = NewFrame("computer", m.Broken ? 3 : 4, cell, o.dir);
                f.Board = board;
                if (m.Broken) SpawnItem("/obj/item/shard", m.Center);
                Sfx("screwdriver", c.Position);
                Changed(cell);
                return m.Name + ": монитор отключён — каркас консоли с платой, кабелем и экраном.";
            }
            NewFrame("machine", 2, cell, o.dir);
            if (keptParts != null)   // the very parts it was built with (upgraded ones stay upgraded)
                for (int k = 1; k < keptParts.Count; k++) RestoreItem(keptParts[k], new Vector2(cell.x + 0.25f + Random01 * 0.5f, cell.y + 0.25f + Random01 * 0.5f));
            else
            foreach (PartReq r in b.parts)
            {
                if (r.type.StartsWith("/obj/item/stack")) { DropStack(r.type, r.count, cell); continue; }
                for (int k = 0; k < r.count; k++) SpawnItem(r.type, new Vector2(cell.x + 0.25f + Random01 * 0.5f, cell.y + 0.25f + Random01 * 0.5f));
            }
            Sfx("crowbar", c.Position);
            PowerDirty = true;
            Changed(cell);
            return m.Name + " разобран(а): каркас с проводкой, плата и детали.";
        }

        // ------------------------------------------------------------ windows, grilles, tables

        BuildStep PlanStructure(CrewMember c, int k, ItemEntity h)
        {
            StationObject o = Map.File.objects[k];
            Int2 cell = new Int2(o.x, o.y);
            if (o.kind == "grille")
            {
                if (Tool(h, "wirecutter")) return Step("Перекусываете решётку", 1.5f, () => { if (Map.Removed[k]) return null; Map.RemoveObject(k); DropStack(Rods, 2, cell); Sfx("wirecut", c.Position); Changed(cell); return "Решётка разобрана: два прута."; });
                bool hasWindow = false;
                foreach (int j in Map.ObjectsAt(o.x, o.y)) if (!Map.Removed[j] && Map.File.objects[j].kind == "window") hasWindow = true;
                if (!hasWindow && (Is(h, Glass) || Is(h, RGlass)))
                {
                    bool rg = Is(h, RGlass);
                    return h.Amount < 2 ? Step("Нужно 2 листа", 0f, () => "Нужно 2 листа стекла.") :
                        Step("Вставляете окно", 2f, () => { if (Map.Removed[k] || h.Amount < 2) return null; return PutWindow(c, cell, h, rg); });
                }
                return null;
            }
            if (o.kind == "window")
            {
                bool loose = looseWindows.Contains(k);
                if (Tool(h, "screwdriver")) return Step(loose ? "Закрепляете окно" : "Откручиваете окно", 2f, () => { if (Map.Removed[k]) return null; if (!looseWindows.Remove(k)) looseWindows.Add(k); Sfx("screwdriver", c.Position); return looseWindows.Contains(k) ? "Окно откреплено: гаечный ключ его разберёт." : "Окно закреплено."; });
                if (loose && Tool(h, "wrench")) return Step("Разбираете окно", 2f, () =>
                {
                    if (Map.Removed[k]) return null;
                    Map.RemoveObject(k);
                    looseWindows.Remove(k);
                    bool full = o.type.Contains("fulltile") || Mathf.Abs(o.px) < 1f && Mathf.Abs(o.py) < 1f;
                    DropStack(o.type.Contains("plasma") ? "/obj/item/stack/sheet/plasmaglass" : o.type.Contains("reinforced") ? RGlass : Glass, full ? 2 : 1, cell);
                    Atmos.ActivateAround(Map.Index(cell.x, cell.y));
                    Sfx("ratchet", c.Position);
                    Changed(cell);
                    return "Окно разобрано на стекло.";
                });
                return null;
            }
            if (o.type.StartsWith(TableFrame)) return PlanTableFrame(c, k, h);
            if (o.kind == "table" && Tool(h, "wrench") && c.Intent == IntentHelp)
                return Step("Разбираете стол", 2f, () =>
                {
                    if (Map.Removed[k]) return null;
                    Map.RemoveObject(k);
                    string sheet = o.type.Contains("wood") ? "/obj/item/stack/sheet/mineral/wood" : o.type.Contains("reinforced") ? Plasteel : o.type.Contains("plasmaglass") ? "/obj/item/stack/sheet/plasmaglass" : o.type.Contains("glass") ? Glass : Metal;
                    if (!o.type.Contains("rack")) DropStack(sheet, 1, cell);
                    // BM deconstruct: the top comes off, the frame stays (a wrench on it gives the rods)
                    StructureTemplate ft = o.type.Contains("rack") ? null : TemplateFor(o.type.Contains("wood") ? TableFrame + "/wood" : TableFrame) ?? TemplateFor(TableFrame);
                    if (ft != null)
                    {
                        int fi = Map.AddObject(new StationObject { type = ft.type, kind = ft.kind, name = ft.name, s = ft.s, layer = ft.layer, dense = false, dir = 2, x = cell.x, y = cell.y });
                        if (objIntegrity != null && objIntegrity.Length <= fi) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
                    }
                    else DropStack(Rods, o.type.Contains("rack") ? 1 : 2, cell);
                    ResmoothTables(cell);
                    Sfx("ratchet", c.Position);
                    Changed(cell);
                    return "Стол разобран.";
                });
            return null;
        }

        string PutWindow(CrewMember c, Int2 cell, ItemEntity h, bool reinforced)
        {
            StationObject t = null;
            foreach (StationObject o in Map.File.objects)
                if (o.kind == "window" && o.type.Contains("fulltile") && (o.type.Contains("reinforced") == reinforced) && !o.type.Contains("plasma") && !o.type.Contains("shuttle") && atlasValid(o.s)) { t = o; break; }
            if (t == null) foreach (StationObject o in Map.File.objects) if (o.kind == "window" && o.type.Contains("fulltile") && atlasValid(o.s)) { t = o; break; }
            if (t == null) return "Не нашлось образца окна.";
            StationObject n = new StationObject { type = t.type, kind = "window", name = t.name, s = t.s, over = t.over, layer = t.layer, dense = true, dir = t.dir, x = cell.x, y = cell.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            UseStack(c, h, 2);
            Sfx("ratchet", c.Position);
            Changed(cell);
            return reinforced ? "Армированное окно вставлено." : "Окно вставлено.";
        }

        bool atlasValid(int s) { return s >= 0 && s < Map.File.sprites.Length; }
    }

    public static class Int2Ext
    {
        public static Vector2 ToCenter(this Int2 c) { return new Vector2(c.x + 0.5f, c.y + 0.5f); }
    }
}
