using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Closets and suit storage (BlueMoon rules: open → the contents lie on its tile, close → everything loose on the tile goes in),
    /// vending stock, door buttons and brig cell timers.
    /// </summary>
    public partial class StationSim
    {
        public event System.Action<Machine> ContainerChanged;
        public readonly List<BrigCell> BrigCells = new List<BrigCell>();

        void InitContainers()
        {
            foreach (Machine m in Machines)
            {
                if (m.Cls != "closet" && m.Cls != "suit_storage") continue;
                // Items mapped on a closet's tile are inside it in DM.
                List<ItemEntity> here = ItemsAt(m.Cell);
                if (here != null) foreach (ItemEntity e in new List<ItemEntity>(here)) StoreIn(m, e);
                foreach (string type in m.Info.contents)
                {
                    ItemDef d = Content.Item(type);
                    if (d == null) continue;
                    ItemEntity e = SpawnItem(d, m.Center, false);
                    e.Origin = Map.File.areas[m.Area].department;
                    StoreIn(m, e);
                }
            }
            InitBrigCells();
            InitFridges();   // BM smartfridge initial_contents (StationSim.SmartFridge)
        }

        void StoreIn(Machine m, ItemEntity e)
        {
            if (e.Holder != null) Unhold(e.Holder, e);
            else RemoveFromCell(e);
            e.Container = m;
            e.Pos = m.Center;
            m.Contents.Add(e);
        }

        public bool CanOpen(CrewMember c, Machine m)
        {
            if (!m.Locked) return true;
            return c.Access.Count > 0 && AccessAllows(c.Access, m.Info.access, m.Info.oneAccess);
        }

        static bool AccessAllows(AccessSet a, int[] all, int[] one)
        {
            foreach (int x in all) if (!a.Has(x)) return false;
            if (one == null || one.Length == 0) return true;
            foreach (int x in one) if (a.Has(x)) return true;
            return false;
        }

        /// <summary>BM closet dump_contents: everything inside falls onto the closet's tile.</summary>
        void DumpCloset(Machine m)
        {
            foreach (ItemEntity e in m.Contents)
            {
                e.Container = null;
                e.Pos = m.Center + new Vector2((Random01 - 0.5f) * 0.5f, (Random01 - 0.5f) * 0.4f);
                AddToCell(e);
            }
            m.Contents.Clear();
            if (ItemsChanged != null) ItemsChanged(m.Cell);
        }

        /// <summary>BM closet take_contents: whatever lies on the closet's tile goes inside as the door shuts.</summary>
        void CollectIntoCloset(Machine m)
        {
            List<ItemEntity> here = ItemsAt(m.Cell);
            if (here != null) foreach (ItemEntity e in new List<ItemEntity>(here)) if (e.Def.kind != "mech" && !e.Def.anchored) StoreIn(m, e);
            if (ItemsChanged != null) ItemsChanged(m.Cell);
        }

        /// <summary>Opens or closes a closet. Returns a message for the player, or null when it worked.</summary>
        public string ToggleCloset(CrewMember c, Machine m)
        {
            if (!m.Opened)
            {
                if (m.Locked) return "Заперто. " + (CanOpen(c, m) ? "Сначала отоприте (ПКМ → замок)." : "Нужен доступ.");
                m.Opened = true;
                if (m.Occupant != null) EjectOccupant(m, true);
                DumpCloset(m);
            }
            else
            {
                m.Opened = false;
                CrewMember lying = m.Occupant == null ? Crew.Find(o => o != c && o.Cell == m.Cell && o.Lying && o.CarriedBy == null && o.InMachine == null) : null;
                if (lying != null) { m.Opened = true; PutPersonIn(c, lying, m); }
                CollectIntoCloset(m);
            }
            Sfx(m.Opened ? "closet_open" : "closet_close", m.Center);
            // Lockers: open ones can be walked into, closed ones block (crates stay solid, BM dense_when_open).
            if (m.ObjIndex >= 0 && (m.Info.type == null || !m.Info.type.StartsWith("/obj/structure/closet/crate"))) Map.SetDense(m.ObjIndex, !m.Opened);
            if (ItemsChanged != null) ItemsChanged(m.Cell);
            if (ContainerChanged != null) ContainerChanged(m);
            return null;
        }

        public string ToggleLock(CrewMember c, Machine m)
        {
            if (m.Opened) return "Сначала закройте шкаф.";
            if (m.Info.access.Length == 0 && m.Info.oneAccess.Length == 0) return "У этого шкафа нет замка.";
            if (m.Emagged) return "Замок сломан.";
            if (!AccessAllows(c.Access, m.Info.access, m.Info.oneAccess)) return "Доступ запрещён.";
            m.Locked = !m.Locked;
            Sfx("button", m.Center);
            if (ContainerChanged != null) ContainerChanged(m);
            return null;
        }

        /// <summary>Puts the item from a hand into an open closet (it lands on the closet's tile, inside the open door).</summary>
        public bool PutInto(CrewMember c, Machine m, ItemEntity e)
        {
            if (e == null || e.Holder != c || !m.Opened) return false;
            Unhold(c, e);
            e.Pos = m.Center + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.3f);
            AddToCell(e);
            if (ItemsChanged != null) ItemsChanged(m.Cell);
            return true;
        }

        // ------------------------------------------------------------ vending

        public static int PriceOf(Machine m)
        {
            string t = m.Type;
            if (t.Contains("wardrobe") || t.Contains("wallmed") || t.Contains("medical") || t.Contains("tool") || t.Contains("engivend")
                || t.Contains("robotics") || t.Contains("security") || t.Contains("assist") || t.Contains("dinnerware") || t.Contains("drugs")
                || t.Contains("brigdoc") || t.Contains("hydro") || t.Contains("cart")) return 0;   // department vendors are free with access
            return 15;
        }

        public string Vend(CrewMember c, Machine m, VendProduct p)
        {
            if (m.Type == AdultCatalog.Vendor)
            {
                if (c.Profile == null || c.Profile.age < 18) return "Товары LustWish доступны взрослым персонажам.";
                if (!c.CanAct || c.Cuffed || (c.Position - m.Center).sqrMagnitude > 1.9f * 1.9f
                    || MachineUnpowered(m) || m.Broken || Map.Removed[m.ObjIndex]) return "Автомат недоступен.";
                if (!m.Stock.Contains(p)) return "Этот товар недоступен.";
            }
            if (p == null || p.amount <= 0) return "Закончилось.";
            ItemDef d = Content.Item(p.type);
            if (d == null) return "Этот товар недоступен.";
            if (!m.Emagged && !AccessAllows(c.Access, m.Info.access, m.Info.oneAccess)) return "Доступ к автомату запрещён.";   // EMAGGED: the product lock is shorted
            int price = PriceOf(m);
            if (c.Credits < price) return "Недостаточно кредитов.";
            c.Credits -= price;
            p.amount--;
            Sfx("vend", m.Center);
            ItemEntity e = SpawnItem(d, m.Center + new Vector2(0f, -0.6f), true);
            if (c.HeldItem == null) Give(c, e);
            return null;
        }

        // ------------------------------------------------------------ buttons and brig cells

        public List<DoorState> DoorsWithId(string id)
        {
            List<DoorState> l = new List<DoorState>();
            if (string.IsNullOrEmpty(id)) return l;
            foreach (DoorState d in Map.Doors) if (d.Info.id == id) l.Add(d);
            return l;
        }

        /// <summary>A door control button: toggles every blast door / shutter with its id.</summary>
        public string PressButton(CrewMember c, Machine m)
        {
            if (!AccessAllows(c.Access, m.Info.access, m.Info.oneAccess)) return "Доступ запрещён.";
            if (!Powered(m)) return "Нет питания.";
            Sfx("button", m.Center);
            List<DoorState> doors = DoorsWithId(m.Info.id);
            if (doors.Count == 0) return "Кнопка ни к чему не подключена.";
            bool open = !doors[0].Open;
            foreach (DoorState d in doors)
            {
                if (d.Info.kind == "shutter") d.Open = open;
                else d.Bolted = !open;   // "Door Bolt Control" buttons bolt airlocks
            }
            return null;
        }

        /// <summary>Brig cells: a timer console, its cell door(s) and the floor behind them.</summary>
        void InitBrigCells()
        {
            foreach (Machine t in machinesByClass("brig_timer"))
            {
                BrigCell cell = new BrigCell { Timer = t, Name = t.Name };
                cell.Doors.AddRange(DoorsWithId(t.Info.id));
                if (cell.Doors.Count == 0) continue;
                // The cell is the small room behind the door: flood from each door, not into the corridor where the timer hangs.
                foreach (DoorState d in cell.Doors)
                    for (int k = 0; k < 4; k++)
                    {
                        Int2 s = new Int2(d.Info.x + Dirs.Vec(k).x, d.Info.y + Dirs.Vec(k).y);
                        List<Int2> room = FloodRoom(s, 30);
                        if (room != null && !room.Exists(p => Mathf.Abs(p.x - t.X) + Mathf.Abs(p.y - t.Y) <= 1)) { cell.Floor.AddRange(room); break; }
                    }
                if (cell.Floor.Count > 0) BrigCells.Add(cell);
            }
        }

        List<Int2> FloodRoom(Int2 start, int max)
        {
            if (Map.IsSolid(start.x, start.y) || Map.DoorAt(start.x, start.y) != null) return null;
            List<Int2> room = new List<Int2>();
            HashSet<int> seen = new HashSet<int>();
            Queue<Int2> q = new Queue<Int2>();
            q.Enqueue(start);
            seen.Add(Map.Index(start.x, start.y));
            while (q.Count > 0)
            {
                Int2 p = q.Dequeue();
                room.Add(p);
                if (room.Count > max) return null;   // that was a corridor, not a cell
                for (int k = 0; k < 4; k++)
                {
                    Int2 n = new Int2(p.x + Dirs.Vec(k).x, p.y + Dirs.Vec(k).y);
                    if (!Map.InBounds(n.x, n.y) || Map.IsSolid(n.x, n.y) || Map.DoorAt(n.x, n.y) != null) continue;
                    if (seen.Add(Map.Index(n.x, n.y))) q.Enqueue(n);
                }
            }
            return room;
        }

        public BrigCell FreeCell()
        {
            foreach (BrigCell c in BrigCells) if (c.Prisoner == null) return c;
            return BrigCells.Count > 0 ? BrigCells[0] : null;
        }

        public BrigCell CellOf(CrewMember c)
        {
            foreach (BrigCell b in BrigCells) if (b.Prisoner == c) return b;
            return null;
        }

        /// <summary>Brig timer: counts down while the prisoner is inside; at zero the cell door opens and the prisoner may leave.</summary>
        void TickBrigCells(float dt)
        {
            foreach (BrigCell b in BrigCells)
            {
                if (b.OpenTimer > 0f)
                {
                    b.OpenTimer -= dt;
                    foreach (DoorState d in b.Doors) { d.Open = true; d.CloseTimer = 1f; }
                }
                if (b.Prisoner == null) continue;
                if (b.Prisoner.Dead) { b.Prisoner = null; continue; }
                b.Prisoner.BrigTimer = Mathf.Max(0f, b.Prisoner.BrigTimer - dt);
                if (b.Prisoner.BrigTimer <= 0f)
                {
                    CrewMember p = b.Prisoner;
                    b.Prisoner = null;
                    b.OpenTimer = 20f;
                    Release(p);
                }
            }
        }

        /// <summary>Opens the cell from its timer console (warden, HoS) — releases early.</summary>
        public void ReleaseFromCell(BrigCell b, CrewMember by)
        {
            if (b.Prisoner != null) { CrewMember p = b.Prisoner; b.Prisoner = null; Release(p); }
            b.OpenTimer = 20f;
            if (by != null) TransmitDept(by, b.Name + ": камера открыта.");
        }
    }

    public class BrigCell
    {
        public Machine Timer;
        public string Name;
        public readonly List<DoorState> Doors = new List<DoorState>();
        public readonly List<Int2> Floor = new List<Int2>();
        public CrewMember Prisoner;
        public float OpenTimer;

        public bool Contains(Int2 p) { return Floor.Exists(f => f == p); }
        public Int2 Spot { get { return Floor[Floor.Count / 2]; } }
    }
}
