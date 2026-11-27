using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class AirlockAssemblyDef { public string type, airlock, glassAirlock, material, sprite, name; public int amount = 4; }
    [Serializable] public class AirlockLink { public string type, assembly; }
    [Serializable] public class AirlockFile { public AirlockAssemblyDef[] assemblies = new AirlockAssemblyDef[0]; public AirlockLink[] airlocks = new AirlockLink[0]; }

    /// <summary>
    /// BM airlocks taken apart and built (machinery/doors/airlock.dm, structures/door_assembly.dm).
    ///
    /// Taking apart (should_try_removing_electronics): the maintenance panel open (screwdriver), the airlock welded shut
    /// (a lit welder, 4 s), no power (the power wire cut or pulsed), not bolted, closed — then a crowbar pulls the
    /// electronics out in 4 s: the airlock becomes its assemblytype, anchored and wired, and its airlock electronics
    /// (with the door's access) drop beside it.
    ///
    /// The assembly (state as BM's): unanchored — a wrench anchors it (4 s), a lit welder takes it apart into its
    /// material_amt sheets (4 s); needs wires — a cable (1) wires it (4 s), a wrench unanchors it; needs electronics —
    /// airlock electronics go in (4 s), wirecutters take the wires out; needs a screwdriver — a crowbar takes the
    /// electronics out, a screwdriver finishes it (4 s): an airlock of its airlock_type, closed, with the access the
    /// electronics carry. Built from four metal sheets (BM stack recipe "airlock assembly", 5 s).
    /// </summary>
    public partial class StationSim
    {
        static AirlockFile airlockData;
        /// <summary>What a frame turns into and how it looked, for a dismantled airlock (it comes back the same).</summary>
        readonly Dictionary<Frame, StationDoor> frameDoor = new Dictionary<Frame, StationDoor>();
        readonly Dictionary<Frame, string> frameAssembly = new Dictionary<Frame, string>();
        /// <summary>The access an airlock electronics board carries (BM electronics.accesses / one_access).</summary>
        readonly Dictionary<ItemEntity, StationDoor> electronicsAccess = new Dictionary<ItemEntity, StationDoor>();
        const string AirlockElectronics = "/obj/item/electronics/airlock";

        static AirlockFile AirlockData
        {
            get
            {
                if (airlockData == null)
                {
                    TextAsset t = Resources.Load<TextAsset>("Data/airlocks");
                    airlockData = t != null ? JsonUtility.FromJson<AirlockFile>(t.text) : new AirlockFile();
                }
                return airlockData;
            }
        }

        static AirlockAssemblyDef AssemblyDef(string type)
        {
            foreach (AirlockAssemblyDef a in AirlockData.assemblies) if (a.type == type) return a;
            return null;
        }

        static string AssemblyOf(string airlockType)
        {
            for (string t = airlockType; !string.IsNullOrEmpty(t) && t.StartsWith("/obj/machinery/door/airlock"); t = t.Substring(0, Math.Max(0, t.LastIndexOf('/'))))
                foreach (AirlockLink l in AirlockData.airlocks) if (l.type == t) return l.assembly;
            return "/obj/structure/door_assembly";
        }

        /// <summary>A door of the map to copy the looks of: this airlock type, else its nearest parent type present.</summary>
        StationDoor DoorTemplate(string airlockType)
        {
            for (string t = airlockType; !string.IsNullOrEmpty(t) && t.StartsWith("/obj/machinery/door"); t = t.Substring(0, Math.Max(0, t.LastIndexOf('/'))))
                foreach (DoorState d in Map.Doors) if (d.Info.type == t && d.Info.kind == "airlock" && d.Info.spanX == 0 && d.Info.spanY == 0) return d.Info;
            foreach (DoorState d in Map.Doors) if (d.Info.kind == "airlock" && d.Info.spanX == 0 && d.Info.spanY == 0) return d.Info;
            return null;
        }

        static StationDoor CopyDoor(StationDoor s, int x, int y)
        {
            return new StationDoor { x = x, y = y, name = s.name, type = s.type, closed = s.closed, open = s.open, access = (int[])s.access.Clone(), oneAccess = (int[])s.oneAccess.Clone(),
                                     windoor = s.windoor, dir = s.dir, kind = s.kind, anim = s.anim, startOpen = false, id = "" };
        }

        /// <summary>BM should_try_removing_electronics: what still holds the electronics in (null: a crowbar takes them out).</summary>
        public static string AirlockLocked(DoorState d)
        {
            if (d.Info.kind != "airlock" || d.Info.windoor) return "Это не шлюз.";
            if (!d.PanelOpen) return "Панель обслуживания закрыта (отвёртка).";
            if (d.Open) return "Шлюз открыт: закройте его.";
            if (!d.Welded) return "Шлюз не заварен (зажжённая сварка).";
            if (!d.Unpowered) return "Шлюз под питанием (перережьте провод питания).";
            if (d.Bolted) return "Опущены болты.";
            return null;
        }

        /// <summary>A lit welder welds a closed airlock shut, or cuts the weld (BM welder_act on doors, 4 s).</summary>
        public string WeldDoor(CrewMember c, DoorState d)
        {
            if (d.ButtonOnly && !d.Firelock) return "Гермозатвор не заварить.";
            if (d.Open) return "Створки открыты: закройте шлюз.";
            d.Welded = !d.Welded;
            Sfx("welder", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
            Notice(c.FirstName + (d.Welded ? " заваривает шлюз." : " срезает сварной шов со шлюза."), c);
            return d.Welded ? "Шлюз заварен." : "Шов срезан.";
        }

        /// <summary>BM try_to_crowbar → deconstruct: the electronics out, the airlock an anchored, wired assembly.</summary>
        public string DismantleAirlock(CrewMember c, DoorState d)
        {
            string why = AirlockLocked(d);
            if (why != null) return why;
            Int2 cell = new Int2(d.Info.x, d.Info.y);
            Map.RemoveDoor(d);
            RefreshDoorSeals(d);
            Frame f = NewFrame("airlock", 2, cell, d.Info.dir == 0 ? 2 : d.Info.dir);   // AIRLOCK_ASSEMBLY_NEEDS_ELECTRONICS, anchored
            frameDoor[f] = d.Info;
            frameAssembly[f] = AssemblyOf(d.Info.type);
            ItemEntity ae = SpawnItem(AirlockElectronics, new Vector2(cell.x + 0.5f, cell.y + 0.5f));
            if (ae != null) electronicsAccess[ae] = d.Info;
            Sfx("crowbar", c.Position);
            Atmos.ActivateAround(Map.Index(cell.x, cell.y));
            Changed(cell);
            Notice(c.FirstName + " вынимает электронику из шлюза.", c);
            return "Шлюз разобран до каркаса; электроника шлюза на полу.";
        }

        /// <summary>The stack recipe "airlock assembly": an unanchored assembly of that kind in front of the builder.</summary>
        public string PlaceAirlockAssembly(CrewMember c, ItemEntity sheet, string assemblyType, int cost)
        {
            if (sheet == null || sheet.Amount < cost) return "Не хватает листов: нужно " + cost + ".";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (!FreeForFrame(at)) at = c.Cell;
            if (!FreeForFrame(at)) return "Здесь не построить.";
            if (Crew.Exists(o => o != c && o.Cell == at)) return "Мешает человек.";
            UseStack(c, sheet, cost);
            Frame f = NewFrame("airlock", 0, at, c.Facing == 2 || c.Facing == 3 ? 4 : 1);
            frameAssembly[f] = assemblyType;
            Sfx("ratchet", c.Position);
            Changed(at);
            return "Каркас шлюза: закрепите гаечным ключом, затем кабель, электроника и отвёртка.";
        }

        public string AssemblySprite(Frame f)
        {
            string a;
            AirlockAssemblyDef def = frameAssembly.TryGetValue(f, out a) ? AssemblyDef(a) : null;
            string key = def != null ? def.sprite : "fx_doorasm_station_public";
            return key + "_" + Mathf.Clamp(f.State, 1, 3);
        }

        /// <summary>The BM door_assembly steps for the held thing.</summary>
        BuildStep PlanAirlockFrame(CrewMember c, Frame f, ItemEntity h)
        {
            string at;
            AirlockAssemblyDef def = AssemblyDef(frameAssembly.TryGetValue(f, out at) ? at : "/obj/structure/door_assembly");
            switch (f.State)
            {
                case 0:   // unsecured
                    if (Tool(h, "wrench")) return Step("Закрепляете каркас шлюза", 4f, () => { f.State = 1; f.Anchored = true; Sfx("ratchet", c.Position); Changed(f.Cell); return "Каркас закреплён: нужен кабель."; });
                    if (LitWelder(h)) return Step("Разрезаете каркас шлюза", 4f, () =>
                    {
                        RemoveFrame(f);
                        DropStack(def != null ? def.material : Metal, def != null ? def.amount : 4, f.Cell);
                        frameAssembly.Remove(f); frameDoor.Remove(f);
                        Sfx("welder", c.Position); Changed(f.Cell);
                        return "Каркас разобран на листы.";
                    });
                    return null;
                case 1:   // AIRLOCK_ASSEMBLY_NEEDS_WIRES
                    if (Tool(h, "wrench")) return Step("Откручиваете каркас шлюза", 4f, () => { f.State = 0; f.Anchored = false; Sfx("ratchet", c.Position); Changed(f.Cell); return "Каркас откреплён."; });
                    if (h != null && h.Def.type.StartsWith("/obj/item/stack/cable_coil")) return Step("Протягиваете проводку", 4f, () => { if (h.Amount < 1) return null; UseStack(c, h, 1); f.State = 2; Changed(f.Cell); return "Проводка готова: вставьте электронику шлюза."; });
                    return null;
                case 2:   // AIRLOCK_ASSEMBLY_NEEDS_ELECTRONICS
                    if (Tool(h, "wirecutter")) return Step("Срезаете проводку", 4f, () => { f.State = 1; DropStack("/obj/item/stack/cable_coil", 1, f.Cell); Sfx("wirecut", c.Position); Changed(f.Cell); return "Проводка снята."; });
                    if (h != null && h.Def.type.StartsWith(AirlockElectronics)) return Step("Вставляете электронику", 4f, () =>
                    {
                        if (h.Holder != c) return null;
                        StationDoor acc;
                        if (electronicsAccess.TryGetValue(h, out acc)) { electronicsAccess.Remove(h); f.Board = h; frameDoor[f] = frameDoor.ContainsKey(f) ? frameDoor[f] : acc; boardAccess[f] = acc; }
                        else f.Board = h;
                        c.Hands[System.Array.IndexOf(c.Hands, h)] = null;
                        h.Holder = null;
                        Items.Remove(h);
                        f.State = 3;
                        Changed(f.Cell);
                        return "Электроника на месте: отвёртка закончит шлюз.";
                    });
                    return null;
                case 3:   // AIRLOCK_ASSEMBLY_NEEDS_SCREWDRIVER
                    if (Tool(h, "crowbar")) return Step("Вынимаете электронику", 4f, () =>
                    {
                        f.State = 2;
                        if (f.Board != null)
                        {
                            ItemEntity b = f.Board;
                            f.Board = null;
                            b.Pos = new Vector2(f.X + 0.5f, f.Y + 0.5f);
                            Items.Add(b);
                            AddToCell(b);
                            StationDoor acc;
                            if (boardAccess.TryGetValue(f, out acc)) { electronicsAccess[b] = acc; boardAccess.Remove(f); }
                        }
                        Sfx("crowbar", c.Position); Changed(f.Cell);
                        return "Электроника вынута.";
                    });
                    if (Tool(h, "screwdriver")) return Step("Собираете шлюз", 4f, () => FinishAirlock(c, f, def));
                    return null;
            }
            return null;
        }

        readonly Dictionary<Frame, StationDoor> boardAccess = new Dictionary<Frame, StationDoor>();

        string FinishAirlock(CrewMember c, Frame f, AirlockAssemblyDef def)
        {
            StationDoor look;
            if (!frameDoor.TryGetValue(f, out look)) look = DoorTemplate(def != null ? def.airlock : "/obj/machinery/door/airlock");
            if (look == null) return "Не из чего собрать дверь: на станции нет ни одного шлюза-образца.";
            StationDoor info = CopyDoor(look, f.X, f.Y);
            StationDoor acc;
            // the access the electronics carry; new electronics (from a lathe) set none: a public door
            if (boardAccess.TryGetValue(f, out acc)) { info.access = (int[])acc.access.Clone(); info.oneAccess = (int[])acc.oneAccess.Clone(); }
            else { info.access = new int[0]; info.oneAccess = new int[0]; }
            RemoveFrame(f);
            frameDoor.Remove(f); frameAssembly.Remove(f); boardAccess.Remove(f);
            DoorState d = Map.AddDoor(info, false);
            Map.RecomputeCell(f.X, f.Y);
            int i = Map.Index(f.X, f.Y);
            Atmos.InitTile(i, false, false);
            Atmos.SetBlocked(i, true);
            Sfx("screwdriver", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(f.Cell);
            Notice(c.FirstName + " заканчивает шлюз.", c);
            return "Шлюз собран" + (info.access.Length + info.oneAccess.Length > 0 ? " (с доступом старой электроники)." : " (общий доступ).");
        }
    }
}
