using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Dragging a loose item with the mouse (BM MouseDrop, made for free movement): an item within reach follows the
    /// cursor and is set down where the button is let go — anywhere on open floor or a table within reach, not snapped to
    /// the tile's centre — or dropped into a storage item lying there (a toolbox, a bag), or into an open locker or crate.
    /// Invalid spots (walls, closed doors, out of reach, through a wall) are refused with a reason, so the item never ends
    /// up inside a wall or on the far side of one. Released over a hand slot or yourself, it is picked up (StationGame).
    /// </summary>
    public partial class StationSim
    {
        /// <summary>What letting go here would do, or null with the reason when it cannot.</summary>
        public string ItemDropHint(CrewMember c, ItemEntity e, Vector2 at, ItemEntity box, Machine m, out string why)
        {
            why = null;
            if (e == null || e.Holder != null || !Items.Contains(e)) { why = "Предмета уже нет."; return null; }
            if (!HandsFree(c)) { why = "Руки заняты другим."; return null; }
            if (!Adjacent(c, e.Pos)) { why = "Предмет слишком далеко."; return null; }
            if (box != null && box != e && box.Holder == null && Adjacent(c, box.Pos))
            {
                if (CanStore(box, e)) return "Положить в " + box.Def.name;
                why = box.Def.storage > 0 ? (box.Contents.Count >= box.Def.storage ? box.Def.name + ": нет места" : e.Def.name + " не влезает") : null;
                if (why != null) return null;
            }
            if (m != null && (m.Cls == "closet" || m.Cls == "crate") && (m.Center - c.Position).magnitude <= 1.9f)
            {
                if (!m.Opened) { why = m.Name + " закрыт(а)"; return null; }
                return "Положить в " + m.Name;
            }
            Int2 cell = Cell(at);
            if (!Map.InBounds(cell.x, cell.y) || !AdjacentCells(c.Cell, cell)) { why = "Слишком далеко"; return null; }
            if (Map.IsSolid(cell.x, cell.y) && !Map.IsTable(cell.x, cell.y)) { why = "Сюда не положить"; return null; }
            Int2 from = Cell(e.Pos);
            if (from != cell && Map.EdgeBlocked(from.x, from.y, cell.x, cell.y)) { why = "Мешает преграда"; return null; }
            return Map.IsTable(cell.x, cell.y) ? "Поставить на стол" : from == cell ? "Передвинуть" : "Переложить сюда";
        }

        /// <summary>Lets go of the dragged item: into the box, the open locker, or at the spot on the floor.</summary>
        public string DropDraggedItem(CrewMember c, ItemEntity e, Vector2 at, ItemEntity box, Machine m)
        {
            string why;
            string hint = ItemDropHint(c, e, at, box, m, out why);
            if (hint == null) return why;
            Int2 old = Cell(e.Pos);
            if (box != null && CanStore(box, e) && Adjacent(c, box.Pos))
            {
                RemoveFromCell(e);
                e.InItem = box;
                box.Contents.Add(e);
                if (ItemsChanged != null) ItemsChanged(old);
                Sfx("tap", box.Pos);
                return null;
            }
            if (m != null && (m.Cls == "closet" || m.Cls == "crate") && m.Opened)
            {
                RemoveFromCell(e);
                StoreIn(m, e);
                if (ItemsChanged != null) ItemsChanged(old);
                Sfx("tap", m.Center);
                return null;
            }
            Int2 cell = Cell(at);
            RemoveFromCell(e);
            // kept inside the tile (a margin so it never pokes into the wall art), free within it
            e.Pos = new Vector2(Mathf.Clamp(at.x, cell.x + 0.15f, cell.x + 0.85f), Mathf.Clamp(at.y, cell.y + 0.15f, cell.y + 0.88f));
            AddToCell(e);
            if (ItemsChanged != null) { ItemsChanged(old); if (cell != old) ItemsChanged(cell); }
            Sfx("tap", e.Pos);
            return null;
        }
    }
}
