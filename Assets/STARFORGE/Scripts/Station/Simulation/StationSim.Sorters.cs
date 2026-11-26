using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ConveyorSorter { public Int2 Cell; public int Dir; public List<string> Sort = new List<string>(); public ItemEntity Lister; public float Ready; }

    /// <summary>
    /// The conveyor sorter (WhiteMoon modular_skyrat/modules/conveyor_sorter): a "lister" tool lays glowing marks on the
    /// floor (up to 4, the improved one 8) and keeps a sorting list of up to 5 (10) item types. Whatever on the list comes
    /// onto a mark is shoved one tile the mark's way (once a second): set on a belt, it splits a line of cargo.
    ///  • the lister in hand with something in the other hand: that kind is added to its list; with the other hand empty:
    ///    a mark is laid where you stand, carrying the list;
    ///  • on a mark: the lister gives it its current list, an empty hand turns it a quarter, a wrench takes it up.
    /// </summary>
    public partial class StationSim
    {
        public const string SorterLister = "/obj/item/conveyor_sorter", SorterListerImproved = "/obj/item/conveyor_sorter/improved";
        public readonly List<ConveyorSorter> Sorters = new List<ConveyorSorter>();
        readonly Dictionary<ItemEntity, List<string>> listerLists = new Dictionary<ItemEntity, List<string>>();

        public static bool IsSorterLister(ItemDef d) { return d != null && d.type.StartsWith(SorterLister); }

        List<string> ListerList(ItemEntity l)
        {
            List<string> s;
            if (!listerLists.TryGetValue(l, out s)) { s = new List<string>(); listerLists[l] = s; }
            return s;
        }

        public string UseLister(CrewMember c, ItemEntity l)
        {
            bool imp = l.Def.type == SorterListerImproved;
            ItemEntity other = null;
            foreach (ItemEntity h in c.Hands) if (h != null && h != l) other = h;
            List<string> list = ListerList(l);
            if (other != null)
            {
                if (list.Contains(other.Def.type)) return other.Def.name + " уже в списке сортировки.";
                if (list.Count >= (imp ? 10 : 5)) return "Список сортировки полон (" + list.Count + ").";
                list.Add(other.Def.type);
                Sfx("ping", c.Position);
                return other.Def.name + " добавлен в список сортировки (" + list.Count + ").";
            }
            if (Sorters.FindAll(s => s.Lister == l).Count >= (imp ? 8 : 4)) return "Больше меток этим листером не поставить.";
            if (Sorters.Exists(s => s.Cell == c.Cell)) return "Здесь уже стоит метка.";
            Sorters.Add(new ConveyorSorter { Cell = c.Cell, Dir = c.Facing, Sort = new List<string>(list), Lister = l });
            Sfx("ping", c.Position);
            return "Метка сортировщика поставлена (" + list.Count + " видов в списке). Пустой рукой её можно повернуть.";
        }

        public ConveyorSorter SorterAt(Int2 cell) { return Sorters.Find(s => s.Cell == cell); }

        public string UseOnSorter(CrewMember c, ConveyorSorter s)
        {
            ItemEntity h = c.HeldItem;
            Sfx("ping", new Vector2(s.Cell.x + 0.5f, s.Cell.y + 0.5f));
            if (h != null && IsSorterLister(h.Def)) { s.Sort = new List<string>(ListerList(h)); return "Метка получила список сортировки (" + s.Sort.Count + ")."; }
            if (h != null && h.Def.tool == "wrench") { Sorters.Remove(s); return "Вы снимаете метку сортировщика."; }
            if (h != null) return null;
            s.Dir = (s.Dir + 1) % 4;
            return "Метка теперь отводит " + new[] { "на юг", "на север", "на восток", "на запад" }[Mathf.Clamp(s.Dir, 0, 3)] + ".";
        }

        void TickSorters(float dt)
        {
            foreach (ConveyorSorter s in Sorters)
            {
                if (Elapsed < s.Ready || s.Sort.Count == 0) continue;
                List<ItemEntity> here = ItemsAt(s.Cell);
                if (here == null) continue;
                ItemEntity e = here.Find(x => s.Sort.Contains(x.Def.type));
                if (e == null) continue;
                Vector2 v = FacingVec(s.Dir);
                Int2 to = new Int2(s.Cell.x + Mathf.RoundToInt(v.x), s.Cell.y + Mathf.RoundToInt(v.y));
                if (!Map.InBounds(to.x, to.y) || (Map.IsSolid(to.x, to.y) && !Map.IsTable(to.x, to.y)) || Map.EdgeBlocked(s.Cell.x, s.Cell.y, to.x, to.y)) continue;
                s.Ready = Elapsed + 1f;
                RemoveFromCell(e);
                e.Pos = new Vector2(to.x + 0.5f, to.y + 0.5f);
                AddToCell(e);
                if (ItemsChanged != null) { ItemsChanged(s.Cell); ItemsChanged(to); }
            }
        }

        /// <summary>Two listers in the cargo bay, by the first conveyor lever.</summary>
        void SeedSorterListers()
        {
            List<Machine> l = machinesByClass("lever");
            if (l.Count == 0) l = machinesByClass("conveyor");
            if (l.Count == 0) return;
            Vector2 at = FreeSpotNear(l[0].Center);
            SpawnItem(SorterLister, at);
            SpawnItem(SorterLister, at + new Vector2(0.15f, 0.05f));
        }
    }
}
