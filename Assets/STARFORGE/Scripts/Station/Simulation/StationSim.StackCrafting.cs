using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class StackRecipeDef
    {
        public string name, result, category;
        public int cost = 1, yield = 1, maxYield = 1;
        public float time;
        public bool onePerTurf, onFloor, item;
    }

    [Serializable] public class StackRecipeSet { public string type; public StackRecipeDef[] recipes = new StackRecipeDef[0]; }
    [Serializable] class StackRecipeFile { public StackRecipeSet[] stacks = new StackRecipeSet[0]; }

    /// <summary>
    /// Every BM stack recipe (Tools/import_stacks.py): what a sheet, a rod, a plank, cardboard, cloth or leather makes when
    /// used in hand. Items go to the hand; structures (chairs, beds, racks, frames, statues...) are put down in front of the
    /// crafter from a map object of that type or an imported template.
    /// </summary>
    public partial class StationSim
    {
        static StackRecipeFile stackRecipes;

        static StackRecipeFile StackRecipes
        {
            get
            {
                if (stackRecipes != null) return stackRecipes;
                TextAsset t = Resources.Load<TextAsset>("Data/stack_recipes");
                stackRecipes = t != null ? JsonUtility.FromJson<StackRecipeFile>(t.text) : new StackRecipeFile();
                return stackRecipes;
            }
        }

        /// <summary>The BM recipe list of a stack: the most specific stack type it is (metal/fifty takes metal's).</summary>
        public static StackRecipeSet StackSetFor(ItemDef d)
        {
            if (d == null) return null;
            StackRecipeSet best = null;
            foreach (StackRecipeSet s in StackRecipes.stacks)
                if (Kitchen.IsA(d.type, s.type) && (best == null || s.type.Length > best.type.Length)) best = s;
            return best;
        }

        public static bool HasStackRecipes(ItemDef d) { return StackSetFor(d) != null; }

        static CraftRecipe FromBm(StackRecipeDef r)
        {
            string n = r.name.Length > 0 ? char.ToUpperInvariant(r.name[0]) + r.name.Substring(1) : r.name;
            return new CraftRecipe { Name = n, Result = r.result, Cost = Mathf.Max(1, r.cost), Yield = Mathf.Max(1, r.yield), Time = Mathf.Max(0.3f, r.time),
                                     Category = r.category ?? "", OnFloor = r.onFloor, OnePerTurf = r.onePerTurf, MaxYield = Mathf.Max(1, r.maxYield),
                                     Structure = !r.result.StartsWith("/obj/item") };
        }

        /// <summary>A map object or an imported template of a structure type (sprite, density, kind, machine class).</summary>
        public StructureTemplate TemplateFor(string type)
        {
            foreach (StationObject o in Map.File.objects)
                if (o.type == type && o.s >= 0)
                {
                    Machine m = MachineAt(new Int2(o.x, o.y));
                    return new StructureTemplate { type = o.type, name = o.name, s = o.s, dense = o.dense, kind = o.kind, layer = o.layer, dir = o.dir,
                                                   cls = m != null && m.Type == o.type ? m.Cls : "",
                                                   spriteOpen = m != null && m.Type == o.type ? m.Info.spriteOpen : -1, spriteBody = m != null && m.Type == o.type ? m.Info.spriteBody : -1 };
                }
            foreach (StructureTemplate t in Map.File.templates) if (t.type == type) return t;
            return null;
        }

        public bool CanBuildStructure(CraftRecipe r) { return r.Structure && TemplateFor(r.Result) != null; }

        /// <summary>Where the next structure goes (the placement ghost's tile); null: in front of the builder.</summary>
        public Int2? BuildTarget;

        /// <summary>Whether a structure can stand on this tile now (the placement ghost's colour).</summary>
        public bool CanPlaceStructureAt(CrewMember c, CraftRecipe r, Int2 at)
        {
            StructureTemplate t = TemplateFor(r.Result);
            if (!Map.InBounds(at.x, at.y) || !AdjacentCells(c.Cell, at)) return false;
            if (t == null)   // frames, girders, assemblies: built from code, not a map copy
                return !Map.IsSolid(at.x, at.y) && Map.DoorAt(at.x, at.y) == null && MachineAt(at) == null && FrameAt(at) == null && Map.File.turfKind[Map.Index(at.x, at.y)] == StationFile.TurfFloor;
            if (Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null) return false;
            if (r.OnFloor && Map.File.turfKind[Map.Index(at.x, at.y)] != StationFile.TurfFloor) return false;
            foreach (int k in Map.ObjectsAt(at.x, at.y)) { if (Map.Removed[k]) continue; StationObject o = Map.File.objects[k]; if (r.OnePerTurf && (o.type == t.type || (o.dense && t.dense))) return false; }
            return !(t.dense && Crew.Exists(o => o.Cell == at && o != c));
        }

        /// <summary>BM stack_recipe for a structure: on the tile in front (or underfoot), one per tile when asked, then the
        /// sheets are spent. Closets become working closets; chairs, beds and tables work through their kind.</summary>
        public string BuildStructure(CrewMember c, ItemEntity sheet, CraftRecipe r)
        {
            StructureTemplate t = TemplateFor(r.Result);
            if (t == null) return "Этого на станции не построить: нет чертежа.";
            if (sheet == null || sheet.Amount < r.Cost) return "Не хватает: нужно " + r.Cost + ".";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (BuildTarget.HasValue && AdjacentCells(c.Cell, BuildTarget.Value)) at = BuildTarget.Value;   // placed where the player pointed
            else if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null) at = c.Cell;
            if (Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null) return "Здесь не построить.";
            if (r.OnFloor && Map.File.turfKind[Map.Index(at.x, at.y)] != StationFile.TurfFloor) return "Это ставится только на пол.";
            foreach (int k in Map.ObjectsAt(at.x, at.y))
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                if (r.OnePerTurf && (o.type == t.type || (o.dense && t.dense))) return "Здесь уже что-то стоит.";
            }
            if (t.dense && Crew.Exists(o => o.Cell == at)) return "Мешает человек.";
            StationObject n = new StationObject { type = t.type, kind = t.kind, name = t.name, s = t.s, layer = t.layer, dense = t.dense && t.kind != "closet", dir = c.Facing == 0 ? 2 : t.dir, x = at.x, y = at.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            if (t.cls == "closet")
            {
                StationMachine sm = new StationMachine { x = at.x, y = at.y, cls = "closet", type = t.type, name = t.name, obj = idx, spriteOpen = t.spriteOpen, spriteBody = t.spriteBody, dir = n.dir };
                Machine m = new Machine { Cls = "closet", Type = t.type, X = at.x, Y = at.y, Name = t.name, Info = sm, ObjIndex = idx, Opened = true };
                m.Area = Map.File.area[Map.Index(at.x, at.y)];
                RegisterMachine(m);
            }
            UseStack(c, sheet, r.Cost);
            if (n.kind == "table") ResmoothTables(at);   // BM smoothing: joins the tables around it
            if (t.dense) Atmos.ActivateAround(Map.Index(at.x, at.y));
            Sfx("ratchet", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(at);
            Notice(c.FirstName + " собирает: " + r.Name.ToLowerInvariant() + ".", c);
            return null;
        }

        /// <summary>Any BM structure or machine on a tile (admin spawn): the object with its sprite, density and kind, and
        /// for a machine its BM machine class, registered as a frame-built machine is. Machines whose class lives in a
        /// network built with the map (power, atmos devices) stand as objects without a machine of their own.</summary>
        public string PlaceStructure(StructureTemplate t, Int2 at, int dir)
        {
            if (t == null) return "Нет такого объекта.";
            if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null) return "Здесь не поставить.";
            string type = t.type.Contains("|") ? t.type.Substring(0, t.type.IndexOf('|')) : t.type;
            StationObject n = new StationObject { type = type, kind = t.kind, name = t.name, s = t.s, layer = t.layer, dense = t.dense && t.kind != "closet", dir = dir, x = at.x, y = at.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            string cls = t.cls ?? "";
            bool machine = cls == "closet" || (cls.Length > 0 && Array.IndexOf(NoRebuild, cls) < 0 && !IsAtmosDevice(cls));
            if (machine)
            {
                StationMachine sm = new StationMachine { x = at.x, y = at.y, cls = cls, type = type, name = t.name, obj = idx, spriteOpen = t.spriteOpen, spriteBody = t.spriteBody, dir = dir };
                Machine m = new Machine { Cls = cls, Type = type, X = at.x, Y = at.y, Name = t.name, Info = sm, ObjIndex = idx, Opened = cls == "closet", On = true };
                m.Area = Map.File.area[Map.Index(at.x, at.y)];
                RegisterMachine(m);
                PowerDirty = true;
            }
            if (t.dense) Atmos.ActivateAround(Map.Index(at.x, at.y));
            if (ObjectsChanged != null) ObjectsChanged(at);
            return null;
        }

        /// <summary>Every BM structure and machine that can be placed: the imported templates (types the map has none of).</summary>
        public StructureTemplate[] PlaceableTemplates { get { return Map.File.templates; } }
    }

    public partial class StationSim
    {
        /// <summary>Our own recipes (the barricade and the coffin have their own build code) plus BM's for this stack.</summary>
        List<CraftRecipe> BmRecipesFor(ItemEntity sheet, List<CraftRecipe> own)
        {
            List<CraftRecipe> l = new List<CraftRecipe>(own);
            StackRecipeSet set = StackSetFor(sheet.Def);
            if (set == null) return l;
            foreach (StackRecipeDef r in set.recipes)
            {
                if (r.result.StartsWith("/obj/structure/barricade/wooden") && own.Exists(o => o.Result == "barricade")) continue;
                if (r.result.StartsWith("/obj/structure/closet/crate/coffin") && own.Exists(o => o.Result == "coffin")) continue;
                if (l.Exists(o => o.Result == r.result)) continue;
                l.Add(FromBm(r));
            }
            return l;
        }
    }
}
