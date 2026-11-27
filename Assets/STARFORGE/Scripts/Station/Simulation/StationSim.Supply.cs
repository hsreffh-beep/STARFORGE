using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class SupplyPackDef { public string type, name, group, desc, crate, crateName; public int cost; public string[] contains = new string[0]; public int[] access = new int[0], accessAny = new int[0]; public bool goody; }
    [Serializable] public class SupplyFile { public SupplyPackDef[] packs = new SupplyPackDef[0]; }

    /// <summary>
    /// The BM supply catalogue (modules/cargo/packs.dm, packs/*.dm → Tools/import_supply.py → Data/supply.json): every
    /// orderable pack with its group, price and contents. supply_pack/generate: the order arrives as its crate_type named
    /// crate_name with the contents inside; a pack's access becomes the crate's req_access (access_any its
    /// req_one_access), and a secure crate comes locked, so only someone with that access opens it (the closet lock of
    /// StationSim.Containers). Packs whose contents are all machines or mobs here are left out of the catalogue.
    /// </summary>
    public partial class StationSim
    {
        static SupplyFile supplyData;

        public static SupplyFile SupplyData
        {
            get
            {
                if (supplyData == null) { TextAsset t = Resources.Load<TextAsset>("Data/supply"); supplyData = t != null ? JsonUtility.FromJson<SupplyFile>(t.text) : new SupplyFile(); }
                return supplyData;
            }
        }

        /// <summary>The BM packs after the bulk material orders (they go straight to the ore silo).</summary>
        void AddSupplyPacks()
        {
            HashSet<string> placeable = new HashSet<string>();
            foreach (StructureTemplate t in Map.File.templates) placeable.Add(t.type);
            foreach (StationObject o in Map.File.objects) if (o.s >= 0 && (o.type.StartsWith("/obj/machinery") || o.type.StartsWith("/obj/structure"))) placeable.Add(o.type);
            foreach (SupplyPackDef d in SupplyData.packs)
            {
                List<string> items = new List<string>(), structures = new List<string>();
                foreach (string c in d.contains)
                {
                    if (placeable.Contains(c)) structures.Add(c);   // machines first: ItemLike would match a look-alike item
                    else if (!c.StartsWith("/obj/machinery") && !c.StartsWith("/obj/structure") && Content.ItemLike(c) != null) items.Add(c);
                }
                if (items.Count == 0 && structures.Count == 0) continue;
                CargoPacks.Add(new CargoPack { Name = d.name, Cost = d.cost, Items = items.ToArray(), Structures = structures.ToArray(), Group = d.group, Desc = d.desc, Crate = d.crate, CrateName = d.crateName, Access = d.access, AccessAny = d.accessAny });
            }
        }

        static bool IsSecureCrate(string type) { return type != null && (type.StartsWith("/obj/structure/closet/crate/secure") || type.StartsWith("/obj/structure/closet/secure_closet")); }

        /// <summary>supply_pack/generate: the crate in the bay, locked to the pack's access when it is a secure one.</summary>
        public Machine SpawnSupplyCrate(CargoPack p, Int2 cell)
        {
            string type = p.Crate ?? "/obj/structure/closet/crate";
            StructureTemplate t = TemplateFor(type);
            if (t == null) { type = IsSecureCrate(type) ? "/obj/structure/closet/crate/secure" : "/obj/structure/closet/crate"; t = TemplateFor(type); }
            if (t == null) return null;
            string name = string.IsNullOrEmpty(p.CrateName) ? p.Name : p.CrateName;
            StationObject n = new StationObject { type = t.type, kind = "closet", name = name, s = t.s, layer = t.layer, dense = true, dir = 2, x = cell.x, y = cell.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
            bool locks = IsSecureCrate(type) && ((p.Access != null && p.Access.Length > 0) || (p.AccessAny != null && p.AccessAny.Length > 0));
            StationMachine sm = new StationMachine { x = cell.x, y = cell.y, cls = "closet", type = t.type, name = name, obj = idx, spriteOpen = t.spriteOpen, spriteBody = t.spriteBody, dir = 2,
                                                     access = locks ? p.Access : new int[0], oneAccess = locks ? (p.AccessAny ?? new int[0]) : new int[0], locked = locks };
            Machine crate = new Machine { Cls = "closet", Type = t.type, X = cell.x, Y = cell.y, Name = name, Info = sm, ObjIndex = idx, Opened = false, Locked = locks };
            crate.Area = Map.File.area[Map.Index(cell.x, cell.y)];
            RegisterMachine(crate);
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            foreach (string it in p.Items ?? Array.Empty<string>())
            {
                ItemEntity e = SpawnItem(it, at);
                if (e != null) StoreIn(crate, e);
            }
            // what does not fit in a crate here (machines, tanks) is set down on the free tiles around it
            foreach (string st in p.Structures)
            {
                StructureTemplate tp = TemplateFor(st);
                if (tp == null) continue;
                for (int r = 1; r <= 3; r++)
                {
                    bool put = false;
                    for (int dy = -r; dy <= r && !put; dy++)
                        for (int dx = -r; dx <= r && !put; dx++)
                        {
                            Int2 spot = new Int2(cell.x + dx, cell.y + dy);
                            if (Crew.Exists(o => o.Cell == spot)) continue;
                            if (PlaceStructure(tp, spot, 2) == null) put = true;
                        }
                    if (put) break;
                }
            }
            if (ObjectsChanged != null) ObjectsChanged(cell);
            if (ItemsChanged != null) ItemsChanged(cell);
            return crate;
        }

        /// <summary>A free floor cell of the cargo bay for a crate.</summary>
        Int2 FreeBayCell()
        {
            List<Int2> bay = Map.RoleSpots("cargo");
            if (bay == null || bay.Count == 0) bay = Map.Hallway;
            if (bay == null || bay.Count == 0) return new Int2(-1, -1);
            int start = rng.Next(bay.Count);
            for (int i = 0; i < bay.Count; i++)
            {
                Int2 cell = bay[(start + i) % bay.Count];
                if (!Map.InBounds(cell.x, cell.y) || Map.Away(cell.x, cell.y) || Map.IsSolid(cell.x, cell.y)
                    || Map.File.turfKind[Map.Index(cell.x, cell.y)] != StationFile.TurfFloor
                    || MachineAt(cell) != null || Map.DoorAt(cell.x, cell.y) != null
                    || Crew.Exists(member => member.Cell == cell)) continue;
                return cell;
            }
            return new Int2(-1, -1);
        }
    }
}
