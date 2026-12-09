using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM firelocks taken apart and built (machinery/doors/firedoor.dm).
    ///
    /// A firelock: a screwdriver unlocks its floor bolts (boltslocked), it is welded shut (4 s), then a wrench undoes the
    /// bolts (5 s): it becomes a firelock frame with its panel open (CONSTRUCTION_PANEL_OPEN).
    /// The frame (constructionStep): 1 panel open — a crowbar pries the plate (5 s) → 2, a wrench bolts it down (3 s) →
    /// a firelock; 2 wires exposed — wirecutters (6 s, 5 cable out) → 3, a crowbar puts the plate back (8 s) → 1;
    /// 3 gutted — a crowbar takes the electronics out (5 s) → 4, five cable (→ 2); 4 no circuit — a lit welder cuts it
    /// into 3 metal (4 s), firelock electronics go in (→ 3). Built from 3 metal sheets (stack recipe "firelock frame").
    /// </summary>
    public partial class StationSim
    {
        readonly HashSet<DoorState> boltsUnlocked = new HashSet<DoorState>();
        readonly Dictionary<Frame, StationDoor> firelockLook = new Dictionary<Frame, StationDoor>();
        const string FirelockElectronics = "/obj/item/electronics/firelock";

        public bool FirelockBoltsLocked(DoorState d) { return !boltsUnlocked.Contains(d); }

        /// <summary>A screwdriver on a firelock: its floor bolts locked or unlocked (BM boltslocked).</summary>
        public string ToggleFirelockBolts(CrewMember c, DoorState d)
        {
            if (!boltsUnlocked.Remove(d)) boltsUnlocked.Add(d);
            Sfx("screwdriver", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
            return FirelockBoltsLocked(d) ? "Болты пожарной двери заблокированы." : "Болты пожарной двери разблокированы: заварите её и откручивайте ключом.";
        }

        /// <summary>BM firedoor wrench_act: welded, bolts unlocked → the firelock frame, panel open.</summary>
        public string DismantleFirelock(CrewMember c, DoorState d)
        {
            if (!d.Firelock) return "Это не пожарная дверь.";
            if (!d.Welded) return "Пожарную дверь сперва заваривают.";
            if (FirelockBoltsLocked(d)) return "Болты заблокированы (отвёртка).";
            Int2 cell = new Int2(d.Info.x, d.Info.y);
            if (FrameAt(cell) != null) return "Здесь уже каркас.";
            Map.RemoveDoor(d);
            RefreshDoorSeals(d);
            boltsUnlocked.Remove(d);
            Frame f = NewFrame("firelock", 1, cell, 2);
            firelockLook[f] = d.Info;
            Map.File.objects[f.Obj].dense = false;   // a frame under an airlock: the way stays as the airlock leaves it
            Map.RecomputeCell(cell.x, cell.y);
            Sfx("ratchet", c.Position);
            Atmos.ActivateAround(Map.Index(cell.x, cell.y));
            Changed(cell);
            return "Пожарная дверь снята: каркас с открытой панелью.";
        }

        public string PlaceFirelockFrame(CrewMember c, ItemEntity sheet, int cost)
        {
            if (sheet == null || sheet.Amount < cost) return "Не хватает листов: нужно " + cost + ".";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (!FreeForFrame(at)) at = c.Cell;
            if (!FreeForFrame(at)) return "Здесь не построить.";
            UseStack(c, sheet, cost);
            NewFrame("firelock", 4, at, 2);
            Sfx("ratchet", c.Position);
            Changed(at);
            return "Каркас пожарной двери: нужна электроника пожарной двери.";
        }

        BuildStep PlanFirelockFrame(CrewMember c, Frame f, ItemEntity h)
        {
            switch (f.State)
            {
                case 1:
                    if (Tool(h, "crowbar")) return Step("Снимаете пластину", 5f, () => { f.State = 2; Sfx("crowbar", c.Position); Changed(f.Cell); return "Пластина снята: видны провода."; });
                    if (Tool(h, "wrench")) return Step("Прикручиваете пожарную дверь", 3f, () => FinishFirelock(c, f));
                    return null;
                case 2:
                    if (Tool(h, "wirecutter")) return Step("Срезаете проводку", 6f, () => { f.State = 3; DropStack("/obj/item/stack/cable_coil", 5, f.Cell); Sfx("wirecut", c.Position); Changed(f.Cell); return "Проводка срезана (5 кабеля)."; });
                    if (Tool(h, "crowbar")) return Step("Ставите пластину на место", 8f, () => { f.State = 1; Sfx("crowbar", c.Position); Changed(f.Cell); return "Пластина на месте."; });
                    return null;
                case 3:
                    if (Tool(h, "crowbar")) return Step("Вынимаете электронику", 5f, () => { f.State = 4; SpawnItem(FirelockElectronics, new Vector2(f.X + 0.5f, f.Y + 0.5f)); Sfx("crowbar", c.Position); Changed(f.Cell); return "Электроника пожарной двери вынута."; });
                    if (h != null && h.Def.type.StartsWith("/obj/item/stack/cable_coil")) return h.Amount < 5 ? Step("Нужно 5 кабеля", 0f, () => "Нужно 5 кабеля.") :
                        Step("Протягиваете проводку", 4f, () => { if (h.Amount < 5) return null; UseStack(c, h, 5); f.State = 2; Changed(f.Cell); return "Проводка протянута."; });
                    return null;
                case 4:
                    if (LitWelder(h)) return Step("Разрезаете каркас", 4f, () => { RemoveFrame(f); firelockLook.Remove(f); DropStack(Metal, 3, f.Cell); Sfx("welder", c.Position); Changed(f.Cell); return "Каркас разрезан на 3 листа металла."; });
                    if (h != null && h.Def.type.StartsWith(FirelockElectronics)) return Step("Вставляете электронику", 4f, () =>
                    {
                        if (h.Holder != c) return null;
                        c.Hands[System.Array.IndexOf(c.Hands, h)] = null;
                        Destroy(h);
                        f.State = 3;
                        Changed(f.Cell);
                        return "Электроника на месте: протяните 5 кабеля.";
                    });
                    return null;
            }
            return null;
        }

        string FinishFirelock(CrewMember c, Frame f)
        {
            StationDoor look;
            if (!firelockLook.TryGetValue(f, out look))
                foreach (DoorState d in Map.Doors) if (d.Info.kind == "firelock") { look = d.Info; break; }
            if (look == null) return "Нет образца пожарной двери.";
            StationDoor info = CopyDoor(look, f.X, f.Y);
            info.access = new int[0];
            info.oneAccess = new int[0];
            RemoveFrame(f);
            firelockLook.Remove(f);
            Map.AddDoor(info, true);   // a firelock stands open until an alarm drops it
            Map.RecomputeCell(f.X, f.Y);
            Sfx("ratchet", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(f.Cell);
            return "Пожарная дверь установлена.";
        }
    }
}
