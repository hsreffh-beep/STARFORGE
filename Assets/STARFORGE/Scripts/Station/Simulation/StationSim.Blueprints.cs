using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A planned piece of construction on a tile (RimWorld blueprints): what it becomes and how far along it is.</summary>
    public class Blueprint
    {
        public Int2 Cell;
        public string Kind;      // wall, floor, window, grille, remove
        public CrewMember By;    // who drew it
        public float Placed;
    }

    /// <summary>One kind of blueprint: its name, the material it takes, how much and how long the work is.</summary>
    public class BlueprintKind
    {
        public string Id, Name, Material, MaterialName;
        public int Amount;
        public float Work;
    }

    /// <summary>
    /// Blueprints after RimWorld: a player marks tiles to build on (walls, floors, windows, grilles) or to take down; each
    /// becomes a job on the engineering board. An engineer (any bot with engineering work on) fetches the material from the
    /// nearest loose stack on the station (metal for walls and floors, glass for windows, rods for grilles), carries it
    /// over, works there and builds it: the wall goes up, space or plating becomes floor, a grille and a window are set
    /// in. "Remove" takes a wall down to plating and leaves its two sheets. A blueprint nobody can supply waits ("no
    /// material") until some is put out. Players build them too: clicking a blueprint with the material in hand builds
    /// it on the spot after the work time.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Blueprint> Blueprints = new List<Blueprint>();
        /// <summary>Why the last build job was given up (the tests read it).</summary>
        public string LastBuildFail = "";
        public static readonly BlueprintKind[] BlueprintKinds =
        {
            new BlueprintKind { Id = "wall", Name = "Стена", Material = "/obj/item/stack/sheet/metal", MaterialName = "металл", Amount = 2, Work = 8f },
            new BlueprintKind { Id = "floor", Name = "Пол", Material = "/obj/item/stack/sheet/metal", MaterialName = "металл", Amount = 1, Work = 4f },
            new BlueprintKind { Id = "window", Name = "Окно", Material = "/obj/item/stack/sheet/glass", MaterialName = "стекло", Amount = 2, Work = 6f },
            new BlueprintKind { Id = "grille", Name = "Решётка", Material = "/obj/item/stack/rods", MaterialName = "прутья", Amount = 2, Work = 3f },
            new BlueprintKind { Id = "remove", Name = "Снести", Material = null, MaterialName = "", Amount = 0, Work = 8f },
        };
        float blueprintTaskAt;

        public static BlueprintKind BlueprintKindOf(string id)
        {
            foreach (BlueprintKind k in BlueprintKinds) if (k.Id == id) return k;
            return null;
        }

        public Blueprint BlueprintAt(Int2 cell) { return Blueprints.Find(b => b.Cell == cell); }

        /// <summary>Why this can not be planned here (null: it can).</summary>
        public string BlueprintBlocked(string kind, Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return "За краем карты.";
            int i = Map.Index(cell.x, cell.y);
            int turf = Map.File.turfKind[i];
            if (Map.Away(i)) return "Здесь нельзя строить.";
            switch (kind)
            {
                case "wall":
                case "window":
                case "grille":
                    if (turf != StationFile.TurfFloor) return turf == StationFile.TurfWall ? "Здесь уже стена." : "Сначала нужен пол.";
                    if (Map.IsSolid(cell.x, cell.y) || Map.DoorAt(cell.x, cell.y) != null || MachineAt(cell) != null) return "Клетка занята.";
                    return null;
                case "floor":
                    if (turf == StationFile.TurfWall) return "Здесь стена.";
                    if (turf == StationFile.TurfFloor && !IsPlating(i) && !Breaches.Contains(i)) return "Здесь уже пол.";
                    return null;
                case "remove":
                    return turf == StationFile.TurfWall ? null : "Сносить можно стены.";
            }
            return "Неизвестный чертёж.";
        }

        public string PlaceBlueprint(CrewMember by, string kind, Int2 cell)
        {
            if (BlueprintKindOf(kind) == null) return "Неизвестный чертёж.";
            Blueprint old = BlueprintAt(cell);
            if (old != null) { if (old.Kind == kind) return null; Blueprints.Remove(old); }
            string why = BlueprintBlocked(kind, cell);
            if (why != null) return why;
            Blueprints.Add(new Blueprint { Cell = cell, Kind = kind, By = by, Placed = Elapsed });
            blueprintTaskAt = 0f;
            return null;
        }

        public bool RemoveBlueprint(Int2 cell)
        {
            Blueprint b = BlueprintAt(cell);
            if (b == null) return false;
            Blueprints.Remove(b);
            return true;
        }

        /// <summary>Each blueprint has a job on the engineering board (jobs within 4 tiles share one).</summary>
        void TickBlueprints()
        {
            if (Elapsed < blueprintTaskAt) return;
            blueprintTaskAt = Elapsed + 2f;
            Blueprints.RemoveAll(b => BlueprintBlocked(b.Kind, b.Cell) != null && !(b.Kind == "floor" && Map.File.turfKind[Map.Index(b.Cell.x, b.Cell.y)] == StationFile.TurfFloor && IsPlating(Map.Index(b.Cell.x, b.Cell.y))));
            foreach (Blueprint b in Blueprints)
            {
                BlueprintKind k = BlueprintKindOf(b.Kind);
                StationArea a = Map.AreaAt(b.Cell.x, b.Cell.y);
                CreateTask(TaskKind.Build, "engineering", b.Cell, null, k.Name.ToLowerInvariant() + " по чертежу" + (a != null ? " (" + a.name + ")" : ""), 2);
            }
        }

        /// <summary>The blueprint a build job works on now: the one at its tile, else the oldest within its reach.</summary>
        Blueprint BlueprintForTask(StationTask t)
        {
            Blueprint b = BlueprintAt(t.Cell);
            if (b != null) return b;
            foreach (Blueprint o in Blueprints) if (Mathf.Abs(o.Cell.x - t.Cell.x) + Mathf.Abs(o.Cell.y - t.Cell.y) < 4) { t.Cell = o.Cell; return o; }
            return null;
        }

        static bool IsMaterial(ItemEntity e, BlueprintKind k) { return e != null && k.Material != null && e.Def.type.StartsWith(k.Material); }

        ItemEntity HeldMaterial(CrewMember c, BlueprintKind k)
        {
            foreach (ItemEntity h in c.Hands) if (IsMaterial(h, k) && h.Amount >= k.Amount) return h;
            return null;
        }

        /// <summary>Loose stacks of the material on the station with enough in them, nearest first.</summary>
        List<ItemEntity> MaterialStacks(BlueprintKind k, Vector2 from)
        {
            List<ItemEntity> l = new List<ItemEntity>();
            foreach (ItemEntity e in Items)
            {
                if (e.Holder != null || e.InItem != null || e.Container != null || !IsMaterial(e, k) || e.Amount < k.Amount) continue;
                Int2 ec = Cell(e.Pos);
                if (OnStation(ec.x, ec.y)) l.Add(e);
            }
            l.Sort((a, b) => (a.Pos - from).sqrMagnitude.CompareTo((b.Pos - from).sqrMagnitude));
            return l;
        }

        /// <summary>The nearest stack of the material on the station.</summary>
        ItemEntity NearestMaterial(BlueprintKind k, Vector2 from)
        {
            List<ItemEntity> l = MaterialStacks(k, from);
            return l.Count > 0 ? l[0] : null;
        }

        /// <summary>The fetching half of a build job (StationSim.AI ReachTask): true while the bot is getting the material
        /// (walking to it or picking it up), false when it has it and can go to the blueprint.</summary>
        bool FetchForBuild(CrewMember c, StationTask t, out bool give)
        {
            give = false;
            Blueprint b = BlueprintForTask(t);
            if (b == null) { t.Done = true; give = true; return true; }
            BlueprintKind k = BlueprintKindOf(b.Kind);
            if (k.Material == null || HeldMaterial(c, k) != null) return false;
            // the nearest stack this bot can get to (behind a door it has no access to, the next one)
            ItemEntity m = null;
            LastBuildFail = "";
            List<ItemEntity> stacks = MaterialStacks(k, c.Position);
            for (int si = 0; si < stacks.Count && si < 4 && m == null; si++)
            {
                ItemEntity cand = stacks[si];
                // a stack on a table or a rack: walk to a free tile beside it
                Int2 at = Cell(cand.Pos);
                Int2 standAt = Map.Passable(at.x, at.y, c.Access) ? at : NearFreeCell(at, c);
                if ((cand.Pos - c.Position).magnitude <= 1.6f || PathTo(c, standAt)) m = cand;
                else LastBuildFail += " [" + at.x + "," + at.y + " stand " + standAt.x + "," + standAt.y + " pass " + Map.Passable(standAt.x, standAt.y, c.Access) + " area " + (Map.AreaAt(at.x, at.y) != null ? Map.AreaAt(at.x, at.y).name : "-") + "]";
            }
            if (m == null && stacks.Count > 0)
            {
                t.Assignee = null;
                t.Unreachable[c] = Elapsed + 30f;
                give = true;
                LastBuildFail = "no path to any of " + stacks.Count + " stacks from " + c.Cell.x + "," + c.Cell.y + " (passable " + Map.Passable(c.Cell.x, c.Cell.y, c.Access) + ")" + LastBuildFail;
                return true;
            }
            if (m == null)
            {
                c.ActivityText = "ждёт материал: " + k.MaterialName;
                LastBuildFail = "no material";
                t.Assignee = null;
                t.Unreachable[c] = Elapsed + 30f;
                give = true;
                return true;
            }
            if ((m.Pos - c.Position).magnitude <= 1.6f)
            {
                // take what the job needs (the rest stays for the next one)
                ItemEntity mine = m;
                if (m.Amount > k.Amount)
                {
                    m.Amount -= k.Amount;
                    mine = SpawnItem(m.Def, m.Pos, false);
                    mine.Amount = k.Amount;
                }
                if (c.Hands[0] != null && c.Hands[1] != null) Drop(c, c.Hands[c.ActiveHand]);
                Give(c, mine);
                Notice(c.FirstName + " берёт " + mine.Def.name + " для стройки.", c);
                return true;
            }
            c.ActivityText = "несёт " + k.MaterialName + " на стройку";   // already on its way (the PathTo above set the route)
            return true;
        }

        /// <summary>The work done (a bot finishing its job, or a player): material spent, the thing built.</summary>
        public string BuildBlueprint(CrewMember c, Blueprint b)
        {
            BlueprintKind k = BlueprintKindOf(b.Kind);
            string why = BlueprintBlocked(b.Kind, b.Cell);
            if (why != null && !(b.Kind == "floor" && Map.File.turfKind[Map.Index(b.Cell.x, b.Cell.y)] == StationFile.TurfFloor)) { Blueprints.Remove(b); return why; }
            if (Crew.Exists(o => o.Cell == b.Cell && (b.Kind == "wall" || b.Kind == "window" || b.Kind == "grille"))) return "Мешает человек на клетке.";
            ItemEntity mat = k.Material != null ? HeldMaterial(c, k) : null;
            if (k.Material != null && mat == null) return "Нужно " + k.MaterialName + " ×" + k.Amount + " в руке.";
            int i = Map.Index(b.Cell.x, b.Cell.y);
            Vector2 at = new Vector2(b.Cell.x + 0.5f, b.Cell.y + 0.5f);
            switch (b.Kind)
            {
                case "wall":
                    SetTurf(b.Cell, StationFile.TurfWall, false);
                    Sfx("ratchet", at);
                    break;
                case "floor":
                    if (Breaches.Contains(i)) SealBreach(b.Cell);
                    SetTurf(b.Cell, StationFile.TurfFloor, false);
                    Sfx("step_plating", at);
                    break;
                case "grille":
                    PlaceStructure(TemplateFor("/obj/structure/grille"), b.Cell, 2);
                    Sfx("ratchet", at);
                    break;
                case "window":
                    PlaceStructure(TemplateFor("/obj/structure/grille"), b.Cell, 2);
                    PlaceWindowOn(b.Cell);
                    Sfx("ratchet", at);
                    break;
                case "remove":
                    SetTurf(b.Cell, StationFile.TurfFloor, true);
                    ItemEntity sheets = SpawnItem("/obj/item/stack/sheet/metal", at);
                    if (sheets != null) sheets.Amount = 2;
                    Sfx("crowbar", at);
                    break;
            }
            if (mat != null) UseStack(c, mat, k.Amount);
            Blueprints.Remove(b);
            Effect("ring", at, new Vector2(0.8f, 0f), new Color(0.45f, 0.75f, 1f), 0.35f);
            if (ObjectsChanged != null) ObjectsChanged(b.Cell);
            return k.Name + " готово.";
        }

        /// <summary>A window over the grille (PlaceStructure refuses a dense tile, the grille being one).</summary>
        void PlaceWindowOn(Int2 cell)
        {
            StructureTemplate t = TemplateFor("/obj/structure/window/fulltile");
            if (t == null) return;
            StationObject n = new StationObject { type = t.type, kind = t.kind, name = t.name, s = t.s, layer = t.layer, dense = t.dense, dir = t.dir, x = cell.x, y = cell.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            Atmos.ActivateAround(Map.Index(cell.x, cell.y));
        }
    }
}
