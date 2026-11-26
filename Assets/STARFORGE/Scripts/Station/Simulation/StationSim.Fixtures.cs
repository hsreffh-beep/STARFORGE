using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Station fixtures after BlueMoon: conveyor belts driven by their levers (move items and people), extinguisher
    /// cabinets, disposal bins that flush to the disposal outlets, water and fuel tanks (refill; a lit welder blows
    /// a fuel tank), showers and sinks that wash blood off, space heaters, requests consoles to departments,
    /// newscasters, status displays and pipe meters.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<string> News = new List<string>();

        static int ConveyorForward(int dir)
        {
            switch (dir)
            {
                case 5: return 4;   // NE → E
                case 9: return 1;   // NW → N
                case 6: return 2;   // SE → S
                case 10: return 8;  // SW → W
                default: return dir;
            }
        }

        static int ConveyorBackward(int dir)
        {
            switch (dir)
            {
                case 5: return 2;
                case 9: return 4;
                case 6: return 8;
                case 10: return 1;
                default: return Reverse(dir);
            }
        }

        void InitFixtures()
        {
            foreach (Machine m in machinesByClass("ext_cabinet"))
            {
                ItemDef ext = Content.ItemLike("/obj/item/extinguisher");
                if (ext == null) continue;
                ItemEntity e = SpawnItem(ext, m.Center, false);
                StoreIn(m, e);
            }
            foreach (Machine m in machinesByClass("lever")) { m.On = false; m.Target = 0f; }
            foreach (Machine m in machinesByClass("shower")) m.On = false;
            InitSpaceHeaters();
        }

        /// <summary>Lever: off → forward → off → reverse (one-way levers: off ↔ forward), BM conveyor_switch.</summary>
        public string PullLever(CrewMember c, Machine lever)
        {
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            bool oneway = lever.Info.type != null && lever.Info.type.Contains("oneway");
            int state = (int)lever.Target;
            if (oneway) state = state == 0 ? 1 : 0;
            else { lever.Flip = !lever.Flip; state = state != 0 ? 0 : (lever.Flip ? 1 : -1); }
            lever.Target = state;
            Sfx("button", lever.Center);
            foreach (Machine cv in machinesByClass("conveyor")) if (cv.Info.id == lever.Info.id) cv.Target = state;
            // BM: every switch with the same id takes the same position
            foreach (Machine other in machinesByClass("lever")) if (other != lever && other.Info.id == lever.Info.id) { other.Target = state; other.Flip = lever.Flip; }
            return "Конвейер «" + lever.Info.id + "»: " + (state == 0 ? "остановлен" : state > 0 ? "вперёд" : "назад") + ".";
        }

        void TickFixtures(float dt)
        {
            int w = Map.Width;
            // Conveyors push what lies on them along their direction.
            foreach (Machine cv in machinesByClass("conveyor"))
            {
                int state = (int)cv.Target;
                if (state == 0 || cv.Broken || !AreaPowered(cv.Area)) { cv.Active = 0f; continue; }
                cv.Active = 0.5f;
                // BM update_move_direction: an inverted belt swaps its forwards and backwards (corners included)
                bool fwd = (state > 0) != cv.Info.flipped;
                int d = fwd ? ConveyorForward(cv.Info.dir) : ConveyorBackward(cv.Info.dir);
                Int2 v = DirVec(d);
                Vector2 push = new Vector2(v.x, v.y) * 1.3f * dt;
                List<ItemEntity> here = ItemsAt(cv.Cell);
                if (here != null)
                    foreach (ItemEntity e in here.ToArray())
                    {
                        Vector2 to = e.Pos + push;
                        // stay centred across the belt
                        if (v.x != 0) to.y = Mathf.MoveTowards(to.y, cv.Y + 0.5f, dt); else to.x = Mathf.MoveTowards(to.x, cv.X + 0.5f, dt);
                        Int2 tc = Cell(to);
                        // Plastic flaps let cargo through (BM /obj/structure/plasticflaps).
                        bool flaps = Map.ObjectsAt(tc.x, tc.y).Exists(k => Map.File.objects[k].kind == "flaps");
                        if (tc != cv.Cell && ((Map.IsSolid(tc.x, tc.y) && !Map.IsTable(tc.x, tc.y) && !flaps) || Map.EdgeBlocked(cv.X, cv.Y, tc.x, tc.y))) continue;
                        RemoveFromCell(e);
                        e.Pos = to;
                        AddToCell(e);
                        if (ItemsChanged != null) { ItemsChanged(cv.Cell); if (tc != cv.Cell) ItemsChanged(tc); }
                    }
                foreach (CrewMember c in Crew) if (c.Cell == cv.Cell && c.BodySprite == null) DragTo(c, c.Position + push);
            }
            // Rechargers and cell chargers fill what is put in them (BM recharger: about 25 s from empty).
            // WhiteMoon multi-cell charging rack: up to four cells, each at the standard rate
            foreach (Machine m in machinesByClass("cell_charger_multi"))
            {
                m.Active = 0f;
                if (m.Contents.Count == 0 || !AreaPowered(m.Area) || m.Broken) continue;
                foreach (ItemEntity e in m.Contents) if (e.Charge < 1000f) { e.Charge = Mathf.Min(1000f, e.Charge + 40f * dt); m.Active = 0.5f; }
            }
            foreach (string cls in new[] { "recharger", "cell_charger" })
                foreach (Machine m in machinesByClass(cls))
                {
                    if (m.Contents.Count == 0 || !AreaPowered(m.Area) || m.Broken) { m.Active = 0f; continue; }
                    ItemEntity e = m.Contents[0];
                    if (e.Charge < 1000f) { e.Charge = Mathf.Min(1000f, e.Charge + 40f * dt); m.Active = 0.5f; }
                }
            // Showers wash people under them; space heaters pull the room to 20 °C.
            foreach (Machine m in machinesByClass("shower"))
            {
                if (!m.On) continue;
                int i = m.X + m.Y * w;
                if (Atmos.Fire[i] > 0f) Atmos.Extinguish(i, 150f);
                foreach (CrewMember c in Crew)
                    if ((c.Position - m.Center).magnitude < 0.8f)
                    {
                        foreach (ItemEntity e in c.Worn.Values) if (e != null) e.Bloody = false;
                        c.BloodyHands = false;
                    }
            }
            TickSpaceHeaters(dt);   // BM spaceheater.dm (StationSim.SpaceHeater.cs)
        }

        /// <summary>A click on a fixture. Returns a message, or null when the click opened a window instead.</summary>
        public string UseFixture(CrewMember c, Machine m, out bool window)
        {
            window = false;
            ItemEntity held = c.HeldItem;
            switch (m.Cls)
            {
                case "lever": return PullLever(c, m);
                case "ext_cabinet":
                    // BM extinguisher cabinet: the glass door opens first (Alt+click opens or shuts it).
                    // BM attack_hand: an empty hand takes the extinguisher and the cabinet opens; with nothing inside it opens or shuts.
                    if (!m.Opened && (held != null || m.Contents.Count == 0)) { m.Opened = true; Sfx("closet_open", m.Center); return null; }
                    m.Opened = true;
                    if (held != null && held.Def.type.StartsWith("/obj/item/extinguisher") && m.Contents.Count == 0)
                    {
                        c.Hands[c.ActiveHand] = null;
                        held.Holder = null;
                        StoreIn(m, held);
                        Sfx("closet_close", m.Center);
                        return "Вы убираете огнетушитель в шкафчик.";
                    }
                    if (m.Contents.Count == 0) return "Шкафчик пуст.";
                    if (held != null) return "Рука занята.";
                    {
                        ItemEntity e = m.Contents[0];
                        m.Contents.Remove(e);
                        e.Container = null;
                        c.Hands[c.ActiveHand] = e;
                        e.Holder = c;
                        Sfx("closet_open", m.Center);
                        return "Вы достаёте огнетушитель.";
                    }
                case "disposal":
                    if (held != null)
                    {
                        c.Hands[c.ActiveHand] = null;
                        held.Holder = null;
                        StoreIn(m, held);
                        Sfx("tap", m.Center);
                        m.Timer = 3f;
                        return held.Def.name + " летит в мусоропровод.";
                    }
                    if (m.Contents.Count == 0) return "Мусоропровод пуст.";
                    Flush(m);
                    return "Вы смываете мусоропровод.";
                case "watertank": case "fueltank":
                    if (held != null && held.Def.volume > 0f) return FillWith(held, m.Cls == "watertank" ? "вода" : "сварочное топливо", m.Center);
                    if (held == null) return m.Cls == "watertank" ? "Бак с водой. Заправьте огнетушитель." : "Бак с топливом. Заправьте сварочный аппарат — не зажжённый!";
                    if (m.Cls == "fueltank" && held.Def.tool == "welder" && held.On)
                    {
                        FuelTankBlast(m, c);
                        return null;
                    }
                    if ((m.Cls == "watertank" && held.Def.type.StartsWith("/obj/item/extinguisher")) || (m.Cls == "fueltank" && held.Def.tool == "welder"))
                    {
                        held.Charge = 1000f;
                        Sfx("hiss", m.Center);
                        return held.Def.name + ": заправлено.";
                    }
                    return "Этим тут ничего не заправить.";
                case "shower":
                    m.On = !m.On;
                    Sfx(m.On ? "hiss" : "button", m.Center);
                    return m.On ? "Вода пошла: кровь и грязь смываются." : "Душ выключен.";
                case "sink":
                    if (held != null && IsMonkeyCube(held.Def)) { Unhold(c, held); ExpandCube(held, m.Center + new Vector2(0f, -1f)); return "Кубик разбухает в воде — это обезьяна!"; }
                    if (held != null && held.Def.volume > 0f) return FillWith(held, "вода", m.Center);
                    if (held != null && held.Def.type.StartsWith("/obj/item/extinguisher")) { held.Charge = 1000f; Sfx("hiss", m.Center); return "Огнетушитель заправлен водой."; }
                    c.BloodyHands = false;
                    ItemEntity gl;
                    if (c.Worn.TryGetValue("gloves", out gl) && gl != null) gl.Bloody = false;
                    Sfx("hiss", m.Center);
                    return "Вы моете руки.";
                case "toilet":
                    return UseToilet(c, m);
                case "linen_bin":
                    return UseLinenBin(c, m);
                case "heater":
                    return UseSpaceHeater(c, m, out window);
                case "cell_charger_multi":
                    if (held != null)
                    {
                        if (held.Def.kind != "cell") return "Заряжает только батареи.";
                        if (m.Contents.Count >= 4) return "Все четыре гнезда заняты.";
                        c.Hands[c.ActiveHand] = null;
                        held.Holder = null;
                        StoreIn(m, held);
                        Sfx("button", m.Center);
                        string st = "";
                        foreach (ItemEntity ce in m.Contents) st += (st.Length > 0 ? ", " : "") + Mathf.RoundToInt(ce.Charge / 10f) + "%";
                        return "Батарея в гнезде " + m.Contents.Count + "/4 (" + st + ").";
                    }
                    if (m.Contents.Count == 0) return "Стойка пуста.";
                    {
                        ItemEntity best = m.Contents[0];
                        foreach (ItemEntity ce in m.Contents) if (ce.Charge > best.Charge) best = ce;
                        m.Contents.Remove(best);
                        best.Container = null;
                        c.Hands[c.ActiveHand] = best;
                        best.Holder = c;
                        best.Pos = c.Position;
                        return "Вы вынимаете " + best.Def.name + " (" + Mathf.RoundToInt(best.Charge / 10f) + "%).";
                    }
                case "recharger": case "cell_charger":
                    if (held != null)
                    {
                        bool fits = m.Cls == "recharger" ? (held.Def.kind == "gun" && GunKind(held) != "bullet") || held.Def.kind == "baton" : held.Def.kind == "cell";
                        if (!fits) return m.Cls == "recharger" ? "Заряжает только энергооружие и дубинки." : "Заряжает только батареи.";
                        if (m.Contents.Count > 0) return "Зарядник занят.";
                        c.Hands[c.ActiveHand] = null;
                        held.Holder = null;
                        StoreIn(m, held);
                        Sfx("button", m.Center);
                        return held.Def.name + " заряжается (" + Mathf.RoundToInt(held.Charge / 10f) + "%).";
                    }
                    if (m.Contents.Count == 0) return "Зарядник пуст.";
                    {
                        ItemEntity e = m.Contents[0];
                        m.Contents.Remove(e);
                        e.Container = null;
                        c.Hands[c.ActiveHand] = e;
                        e.Holder = c;
                        Sfx("button", m.Center);
                        return "Вы забираете " + e.Def.name + " (" + Mathf.RoundToInt(e.Charge / 10f) + "%).";
                    }
                case "meter":
                {
                    List<PipeSeg> l = PipesAt(m.Cell);
                    GasMix g = l != null && l.Count > 0 ? PipeNet(l[0].Net) : null;
                    return "Манометр: " + (g != null ? g.Describe() : "не на трубе");
                }
                case "requests": case "newscaster": case "status_display":
                    window = true;
                    return null;
                default:
                    return null;
            }
        }

        /// <summary>Room vents, scrubbers and injectors: BM gives them no hand UI (the air alarm sets them; tools weld, wrench).</summary>
        public static bool IsRoomAtmosDevice(Machine m)
        {
            return m != null && (m.Cls == "vent" || m.Cls == "scrubber" || m.Cls == "injector");
        }

        public static bool IsFixture(string cls)
        {
            switch (cls)
            {
                case "lever": case "ext_cabinet": case "disposal": case "watertank": case "fueltank": case "shower": case "sink": case "toilet": case "linen_bin":
                case "heater": case "meter": case "requests": case "newscaster": case "status_display": case "recharger": case "cell_charger": case "cell_charger_multi": return true;
                default: return false;
            }
        }

        /// <summary>Disposal: what is in the bin comes out at the disposal outlet (BM disposal pipes end there).</summary>
        public void Flush(Machine bin)
        {
            if (FlushIntoPipes(bin)) { Sfx("hiss", bin.Center); return; }   // BM: through the pipe network (StationSim.Disposals)
            Machine outlet = null;
            float best = float.MaxValue;
            foreach (Machine o in machinesByClass("disposal_out"))
            {
                // The garbage line: the outlet next to the "garbage" conveyors, otherwise the nearest one.
                bool garbage = machinesByClass("conveyor").Exists(cv => cv.Info.id == "garbage" && Mathf.Abs(cv.X - o.X) + Mathf.Abs(cv.Y - o.Y) <= 2);
                float d = garbage ? -1f : (o.Center - bin.Center).sqrMagnitude;
                if (d < best) { best = d; outlet = o; }
            }
            Sfx("hiss", bin.Center);
            foreach (ItemEntity e in bin.Contents.ToArray())
            {
                bin.Contents.Remove(e);
                e.Container = null;
                e.Pos = (outlet != null ? outlet.Center : bin.Center) + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.4f);
                AddToCell(e);
                if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
            }
            FlushOccupant(bin, outlet != null ? outlet.Center : bin.Center);
            if (outlet != null) Sfx("hiss", outlet.Center);
        }

        void TickDisposals(float dt)
        {
            foreach (Machine m in machinesByClass("disposal"))
            {
                if (m.Timer <= 0f) continue;
                m.Timer -= dt;
                if (m.Timer <= 0f && (m.Contents.Count > 0 || m.Occupant != null) && AreaPowered(m.Area)) Flush(m);
            }
        }

        /// <summary>A lit welder on a fuel tank: the tank bursts (fire, burns, the tank is gone).</summary>
        void FuelTankBlast(Machine tank, CrewMember c)
        {
            Sfx("glassbreak", tank.Center);
            Effect("shards", tank.Center, tank.Center, new Color(1f, 0.6f, 0.2f), 0.6f);
            Notice("Топливный бак взрывается!", c);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int j = Map.Index(tank.X + dx, tank.Y + dy);
                    if (!Map.InBounds(tank.X + dx, tank.Y + dy) || Atmos.IsBlocked(j)) continue;
                    Atmos.AddGas(j, 0f, 0f, 2f, 6f, 600f);
                    Atmos.Ignite(j, 900f);
                }
            foreach (CrewMember p in Crew)
            {
                float d = (p.Position - tank.Center).magnitude;
                if (d < 3f) { p.Burn += (3f - d) * 15f; p.Knockdown = Mathf.Max(p.Knockdown, 2f); Pain(p, 20f); }
            }
            tank.Broken = true;
            if (tank.ObjIndex >= 0) { Map.RemoveObject(tank.ObjIndex); if (ObjectsChanged != null) ObjectsChanged(tank.Cell); }
            ReportCrime(c, CrimeKind.Assault, "взрыв топливного бака", 3);
        }

        /// <summary>Requests console: a message to a department over its radio channel; someone there answers.</summary>
        public string SendRequest(CrewMember c, string dept, string text)
        {
            if (string.IsNullOrEmpty(text.Trim())) return "Пустой запрос.";
            DepartmentInfo d = CrewCatalog.Department(dept);
            Color col = d.Color;
            Transmit(c, d.Channel, col, "[Запрос] " + text.Trim());
            Sfx("terminal", c.Position);
            CrewMember answer = Crew.Find(x => !x.IsPlayer && !x.Dead && x.Department == dept && x.CanAct);
            if (answer != null) TransmitDept(answer, "Запрос принят, " + c.FirstName + ". Займёмся.");
            return null;
        }
    }
}
