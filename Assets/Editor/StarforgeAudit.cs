using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Starforge;

/// <summary>
/// The long audit (-executeMethod StarforgeAudit.RunBatch): every item through its actions, pixel-exact picking,
/// gas through the ThunderHome pipes and the plasma loop with a fire, then one virtual hour of the whole station with
/// samples every five minutes (lights, power, distribution pressure, air, crew, runtime errors). Writes AUDIT.md.
/// </summary>
public static class StarforgeAudit
{
    static readonly StringBuilder md = new StringBuilder();
    static int fails;

    static void Line(bool ok, string what)
    {
        md.AppendLine("| " + (ok ? "✅" : "❌") + " | " + what.Replace("|", "/") + " |");
        Debug.Log("STARFORGE AUDIT " + (ok ? "OK   " : "FAIL ") + what);
        if (!ok) fails++;
    }

    static void Note(string text) { md.AppendLine(text); Debug.Log("STARFORGE AUDIT      " + text); }

    public static void RunBatch()
    {
        StationSim.LogEvents = true;
        bool ok = false;
        try { ok = Run(); }
        catch (Exception e) { Debug.LogException(e); }
        EditorApplication.Exit(ok ? 0 : 1);
    }

    static void Tick(StationSim sim, float seconds, float step) { for (float t = 0f; t < seconds; t += step) sim.Tick(step); }

    public static bool Run()
    {
        md.Length = 0;
        fails = 0;
        RuntimeLog.Hook();
        RuntimeLog.Entries.Clear();
        RuntimeLog.Errors = 0;
        StarforgeStationTools.EnsureReadableSprites();
        StationFile file = StationFile.Load(StationGame.StationId);
        CrewCatalog cat = CrewCatalog.Instance;
        StationSim sim = new StationSim(file, cat, 777);
        CharacterProfile me = new CharacterProfile();
        me.name = "Аудит Аудитов";
        CrewMember p = sim.AddMember(me, cat.Job("engineer"), true);
        sim.GenerateCrew(30);
        md.AppendLine("# STARFORGE — аудит систем");
        md.AppendLine();
        md.AppendLine("Автоматический прогон `StarforgeAudit.RunBatch`: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", станция " + file.name + ", экипаж " + sim.Crew.Count + ".");
        md.AppendLine();
        md.AppendLine("| | Проверка |");
        md.AppendLine("|---|---|");

        StationRect th = file.thunderhome;
        Line(th != null && th.w > 0, "ThunderHome есть на карте (" + (th != null ? th.x + "," + th.y + " " + th.w + "×" + th.h : "-") + ")");
        Vector2 home = new Vector2(th.x + th.w * 0.5f, th.y + th.h * 0.5f);

        // ---- every item: pick up, use in hand, alt-click, wear, drop
        int tried = 0, broken = 0, worn = 0, used = 0, alted = 0, stored = 0, pictured = 0, swung = 0;
        CrewMember dummyTarget = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon);
        List<string> errs = new List<string>();
        foreach (ItemDef d in ContentDB.Instance.Items)
        {
            tried++;
            try
            {
                p.Position = home;
                for (int h = 0; h < 2; h++) if (p.Hands[h] != null) { sim.Destroy(p.Hands[h]); }
                ItemEntity e = sim.SpawnItem(d, home, true);
                p.ActiveHand = 0;
                string r = sim.PickUpActive(p, e);
                if (d.anchored) { if (r == null) throw new Exception("anchored item picked up"); sim.Destroy(e); continue; }
                if (p.HeldItem != e) throw new Exception("not picked up: " + r);
                if (ContentDB.Instance.ItemSprite(d) == null) throw new Exception("no picture"); else pictured++;
                if (d.force > 0 && dummyTarget != null)
                {
                    // a blow with it on someone standing next to you: damage, wounds, sounds, all without errors
                    Vector2 keep = dummyTarget.Position;
                    dummyTarget.Position = home + new Vector2(0.8f, 0f);
                    sim.Attack(p, dummyTarget, e);
                    sim.Rejuvenate(dummyTarget);
                    dummyTarget.Position = keep;
                    swung++;
                }
                bool open;
                if (sim.UseInHand(p, e, out open) != null || open) used++;
                if (open && e.Contents.Count > 0) stored++;
                if (sim.AltClickItem(p, e, out open) != null || open) alted++;
                if (!string.IsNullOrEmpty(d.slot) && sim.Equip(p, e)) { worn++; sim.Unequip(p, d.slot); }
                if (e.Holder == p) sim.Drop(p, e);
                foreach (ItemEntity extra in new List<ItemEntity>(sim.ItemsAt(new Int2((int)home.x, (int)home.y)) ?? new List<ItemEntity>())) sim.Destroy(extra);
            }
            catch (Exception ex)
            {
                broken++;
                if (errs.Count < 8) errs.Add(d.type + ": " + ex.Message);
            }
        }
        Line(broken == 0, "все предметы: " + tried + " проверено, с картинкой (" + pictured + "), взяты, использованы в руке (" + used + "), alt-клик (" + alted + "), надеты (" + worn + "), ударили ими (" + swung + "), хранилища с содержимым (" + stored + "), ошибок " + broken);
        foreach (string s in errs) Note("- " + s);

        // ---- every kind of map object: looked at, hit by hand, and every tool tried on it (BM attackby / tool_act)
        {
            string[] tools = { "/obj/item/wrench", "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/weldingtool", "/obj/item/wirecutters", "/obj/item/multitool" };
            Dictionary<string, int> one = new Dictionary<string, int>();
            for (int k = 0; k < file.objects.Length; k++)
                if (!sim.Map.Removed[k] && file.objects[k].type != null && !one.ContainsKey(file.objects[k].type)) one[file.objects[k].type] = k;
            int otried = 0, obroken = 0, titled = 0, steps = 0, objMachines = 0;
            List<string> oerrs = new List<string>();
            foreach (KeyValuePair<string, int> kv in one)
            {
                int k = kv.Value;
                StationObject o = file.objects[k];
                otried++;
                try
                {
                    Int2 cell = new Int2(o.x, o.y);
                    p.Position = new Vector2(o.x + 0.5f, o.y - 0.5f);
                    if (!string.IsNullOrEmpty(sim.ObjectTitle(k))) titled++;
                    Machine m = sim.MachineOfObject(k);
                    if (m != null) objMachines++;
                    foreach (string tt in tools)
                    {
                        for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
                        ItemDef td = sim.Content.Item(tt);
                        if (td == null) continue;
                        ItemEntity tool = sim.SpawnItem(td, p.Position, true);
                        sim.PickUpActive(p, tool);
                        BuildStep bs = sim.PlanBuild(p, cell, tool, k, m, null);
                        if (bs != null) steps++;   // only planned: doing them would take the station apart
                        if (tool.Holder == p) sim.Drop(p, tool);
                        sim.Destroy(tool);
                    }
                    for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
                    if (m == null) sim.HitObject(p, k, null);
                }
                catch (Exception ex)
                {
                    obroken++;
                    if (oerrs.Count < 10) oerrs.Add(kv.Key + ": " + ex.GetType().Name + " " + ex.Message);
                }
            }
            p.Position = home;
            sim.Rejuvenate(p);
            Line(obroken == 0, "все типы объектов карты: " + otried + " проверено (осмотр " + titled + ", машин " + objMachines + "), удар рукой и 6 инструментов на каждом — шагов стройки/разборки " + steps + ", ошибок " + obroken);
            foreach (string s in oerrs) Note("- " + s);
        }

        // ---- pixel-exact picking
        ItemDef wrench = ContentDB.Instance.ItemLike("/obj/item/wrench");
        ItemEntity probe = sim.SpawnItem(wrench, home + new Vector2(2f, 0f), true);
        StationSprite rect = ContentDB.Instance.ItemRect(wrench);
        Texture2D sheet = ContentDB.Instance.ItemSheet(rect.sheet);
        int opaqueX = -1, opaqueY = -1, top = -1;
        for (int y = 0; y < rect.h; y++)
            for (int x = 0; x < rect.w; x++)
                if (sheet.GetPixel(rect.x + x, rect.y + y).a > 0.5f) { if (opaqueX < 0) { opaqueX = x; opaqueY = y; } top = Mathf.Max(top, y); }
        float x0 = probe.Pos.x - rect.w / 64f, y0 = probe.Pos.y - rect.h / 64f;
        Vector2 onPixel = new Vector2(x0 + (opaqueX + 0.5f) / 32f, y0 + (opaqueY + 0.5f) / 32f);
        Vector2 above = new Vector2(x0 + (opaqueX + 0.5f) / 32f, y0 + (top + 2.5f) / 32f);
        bool hitOn = Picking.ItemOpaque(probe, onPixel), hitAbove = top + 2 < rect.h && Picking.ItemOpaque(probe, above);
        Line(opaqueX >= 0 && hitOn && !hitAbove, "курсор попадает только в пиксели модели (гаечный ключ: на пикселе — да, на 2 px выше — нет)");
        CrewMember dummy = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon);
        Vector2 savePos = dummy.Position;
        dummy.Position = home + new Vector2(-3f, 0f);
        bool crewCenter = Picking.CrewAt(sim, dummy.Position + new Vector2(0f, 0.1f)) == dummy;
        bool crewAbove = Picking.CrewAt(sim, dummy.Position + new Vector2(0f, 0.95f)) == dummy;
        bool crewSide = Picking.CrewAt(sim, dummy.Position + new Vector2(0.48f, 0.1f)) == dummy;
        dummy.Position = savePos;
        Line(crewCenter && !crewAbove && !crewSide, "курсор на человеке: по телу — да, над головой и сбоку от силуэта — нет");
        sim.Destroy(probe);

        // ---- gas: canister → connector → pipe → vent into a drained room
        Machine thCan = sim.MachinesOf("canister").Find(m => m.X >= th.x && m.X < th.x + th.w && m.Y >= th.y && m.Y < th.y + th.h && m.Gas != null && m.Gas.O2 > 0f && m.Gas.N2 > 0f);
        Machine thVent = sim.MachinesOf("vent").Find(m => m.X >= th.x && m.X < th.x + th.w && m.Y >= th.y && m.Y < th.y + th.h);
        if (thCan != null && thVent != null)
        {
            for (int y = th.y + 1; y < th.y + th.h - 1; y++)
                for (int x = th.x + 1; x < th.x + th.w - 1; x++)
                {
                    int i = sim.Map.Index(x, y);
                    sim.Atmos.O2[i] = sim.Atmos.N2[i] = sim.Atmos.CO2[i] = sim.Atmos.Plasma[i] = 0f;
                    sim.Atmos.N2[i] = 0.5f;   // BM vent_pump does nothing into a true vacuum (zero environment pressure): leave a trace of air
                    sim.Atmos.Activate(i);
                }
            float canBefore = thCan.Gas.Moles;
            string wrenched = sim.WrenchPortable(dummy, thCan.Cell);   // BM: a canister joins the pipe only wrenched onto the port
            Line(thCan.PortConnected, "гаечный ключ прикручивает канистру к порту: " + wrenched);
            Tick(sim, 60f, 0.2f);
            GasMix pipe = sim.PipeNet(thVent.PipeA);
            float room = 0f;
            for (int y = th.y + 1; y < th.y + th.h - 1; y++)
                for (int x = th.x + 1; x < th.x + th.w - 1; x++) room += sim.Atmos.Moles(sim.Map.Index(x, y));
            // One canister (1000 L at 4500 kPa) cannot fill a 24×16 room: check that the gas went canister → pipe → room.
            Line(thCan.Gas.Moles < canBefore * 0.5f && pipe != null && pipe.Moles > 0f && room > canBefore * 0.4f,
                 "газ из канистры идёт в трубу и через вентиляцию в комнату: канистра " + canBefore.ToString("0") + " → " + thCan.Gas.Moles.ToString("0") + " моль, труба " + pipe.Pressure.ToString("0") + " кПа, в комнате " + room.ToString("0") + " моль");
        }
        else Line(false, "газовый контур ThunderHome найден");
        Machine thPump = sim.MachinesOf("pump").Find(m => m.Name == "ThunderHome test pump");
        Machine thInj = sim.MachinesOf("injector").Find(m => m.X >= th.x && m.X < th.x + th.w && m.Y >= th.y && m.Y < th.y + th.h);
        if (thPump != null && thInj != null)
        {
            // the plasma canister feeding the pump goes onto its port with a wrench first (BM connect())
            foreach (Machine port in sim.MachinesOf("connector"))
                if (port.X >= th.x && port.X < th.x + th.w && port.Y >= th.y && port.Y < th.y + th.h && sim.PortableOn(port.Cell) != null && !sim.PortableOn(port.Cell).PortConnected)
                    sim.WrenchPortable(dummy, port.Cell);
            thPump.On = true; thPump.Target = 600f; thInj.On = true;
            Tick(sim, 30f, 0.2f);
            int ii = sim.Map.Index(thInj.X, thInj.Y);
            float plasma = sim.Atmos.Plasma[ii];
            Line(sim.PipeNet(thPump.PipeB) != null && sim.PipeNet(thPump.PipeB).Pl > 0f && plasma > 0.1f, "насос гонит плазму по трубе, инжектор выпускает её в комнату (" + plasma.ToString("0.0") + " моль на клетке)");
            sim.Atmos.AddGas(ii, 60f, 0f, 0f, 40f, 300f);
            sim.Atmos.Ignite(ii, 900f);
            int fires = 0;
            for (float ft = 0f; ft < 2f; ft += 0.2f) { sim.Tick(0.2f); fires = Mathf.Max(fires, sim.Atmos.FireCount); }
            float temp = sim.Atmos.Temp[ii];
            Line(fires > 0 && temp > 400f, "огонь горит и греет воздух: очагов " + fires + ", " + (temp - 273f).ToString("0") + " °C, CO₂ " + sim.Atmos.CO2[ii].ToString("0.0") + " моль");
            thPump.On = false; thInj.On = false;
            // after the fire: the heat spreads through the room (no tile left frozen hot, as before v0.51)
            Tick(sim, 180f, 0.2f);
            float hotT = 0f, coldT = float.MaxValue;
            for (int y = th.y + 1; y < th.y + th.h - 1; y++)
                for (int x = th.x + 1; x < th.x + th.w - 1; x++)
                {
                    int i = sim.Map.Index(x, y);
                    if (sim.Atmos.IsBlocked(i)) continue;
                    hotT = Mathf.Max(hotT, sim.Atmos.Temp[i]);
                    coldT = Mathf.Min(coldT, sim.Atmos.Temp[i]);
                }
            int stuck = sim.Atmos.StuckCount();
            Line(stuck == 0 && hotT < coldT * 2f + 50f, "после пожара жар расходится по комнате: через 3 мин " + (coldT - 273f).ToString("0") + "…" + (hotT - 273f).ToString("0") + " °C, застывших клеток " + stuck);
            for (int y = th.y + 1; y < th.y + th.h - 1; y++)
                for (int x = th.x + 1; x < th.x + th.w - 1; x++) { int i = sim.Map.Index(x, y); sim.Atmos.Plasma[i] = 0f; sim.Atmos.Fire[i] = 0f; sim.Atmos.Temp[i] = AtmosGrid.T20C; }
        }
        else Line(false, "плазменный контур ThunderHome найден");

        // ---- fixtures (the player may have been singed by the fire test: patch them up first)
        p.Brute = p.Burn = p.Oxy = p.Tox = 0f; p.Knockdown = 0f; p.StamCrit = 0f; p.StaminaLoss = 0f; p.Stun = 0f; p.Dead = false; p.Cuffed = false;
        Machine lever = sim.MachinesOf("lever").Find(l => sim.MachinesOf("conveyor").Exists(cv => cv.Info.id == l.Info.id));
        if (lever != null)
        {
            Machine belt = sim.MachinesOf("conveyor").Find(cv => cv.Info.id == lever.Info.id && !sim.Map.IsSolid(cv.X + (cv.Info.dir == 4 ? 1 : cv.Info.dir == 8 ? -1 : 0), cv.Y + (cv.Info.dir == 1 ? 1 : cv.Info.dir == 2 ? -1 : 0)) && (cv.Info.dir == 1 || cv.Info.dir == 2 || cv.Info.dir == 4 || cv.Info.dir == 8));
            p.Position = lever.Center;
            sim.PullLever(p, lever);
            ItemEntity box = sim.SpawnItem(ContentDB.Instance.ItemLike("/obj/item/crowbar"), belt.Center, true);
            Vector2 start = box.Pos;
            Tick(sim, 1f, 0.1f);
            Line(lever.Target != 0f && (box.Pos - start).magnitude > 0.5f, "рычаг «" + lever.Info.id + "» запускает конвейер, предмет едет (" + (box.Pos - start).magnitude.ToString("0.0") + " клетки за 1 с, питание " + sim.AreaPowered(belt.Area) + ")");
            sim.PullLever(p, lever);
            sim.Destroy(box);
        }
        else Line(false, "рычаг с конвейером найден");
        bool openW;
        Machine cab = sim.MachinesOf("ext_cabinet")[0];
        p.Position = cab.Center;
        for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
        sim.UseFixture(p, cab, out openW);
        Line(p.HeldItem != null && p.HeldItem.Def.type.StartsWith("/obj/item/extinguisher"), "из шкафчика достаётся огнетушитель");
        Machine bin = sim.MachinesOf("disposal").Find(d2 => sim.AreaPowered(d2.Area));
        if (bin != null && p.HeldItem != null)
        {
            p.Position = bin.Center;
            ItemEntity trash = p.HeldItem;
            sim.UseFixture(p, bin, out openW);
            Tick(sim, 4f, 0.2f);
            Machine outlet = sim.MachinesOf("disposal_out").Find(o => (o.Center - trash.Pos).magnitude < 1.2f);
            Line(trash.Container == null && outlet != null, "мусоропровод смывает предмет к выходу утилизации");
        }
        CrewMember dirty = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.Worn.ContainsKey("uniform"));
        Machine shower = sim.MachinesOf("shower")[0];
        sim.Rejuvenate(dirty);   // not bleeding: a wound would stain it again in the same tick
        dirty.BuckledTo = -1; dirty.Resting = false;
        dirty.Worn["uniform"].Bloody = true;
        dirty.Position = shower.Center;
        shower.On = false;   // whatever the shift left it at: this click turns it on
        sim.UseFixture(p, shower, out openW);
        sim.Tick(0.1f);
        Line(!dirty.Worn["uniform"].Bloody, "душ смывает кровь с одежды");
        sim.UseFixture(p, shower, out openW);
        Line(sim.MachinesOf("camera_console").Count > 0 && sim.MachinesOf("security_records").Count > 0, "консоль камер и консоль досье СБ — разные машины (" + sim.MachinesOf("camera_console").Count + " и " + sim.MachinesOf("security_records").Count + ")");

        // ---- what is still only scenery (honest inventory)
        HashSet<int> machineObjs = new HashSet<int>();
        foreach (Machine m in sim.Machines) machineObjs.Add(m.ObjIndex);
        Dictionary<string, int> idle = new Dictionary<string, int>();
        for (int k = 0; k < file.objects.Length; k++)
        {
            StationObject o = file.objects[k];
            if (machineObjs.Contains(k)) continue;
            switch (o.kind) { case "decal": case "window": case "grille": case "table": case "seat": case "bed": case "lattice": case "fan": case "flaps": continue; }
            if (o.type.StartsWith("/obj/machinery/light")) continue;   // lamps are light sources
            string[] parts = o.type.Split('/');
            string key = string.Join("/", parts, 0, Mathf.Min(5, parts.Length));
            int v; idle.TryGetValue(key, out v); idle[key] = v + 1;
        }
        List<KeyValuePair<string, int>> idleList = new List<KeyValuePair<string, int>>(idle);
        idleList.Sort((x, y) => y.Value.CompareTo(x.Value));
        md.AppendLine();
        md.AppendLine("## Объекты карты без поведения (только описание): " + idleList.Count + " групп");
        md.AppendLine();
        for (int i = 0; i < Mathf.Min(30, idleList.Count); i++) md.AppendLine("- " + idleList[i].Key + " — " + idleList[i].Value);
        md.AppendLine();
        md.AppendLine("| | Проверка |");
        md.AppendLine("|---|---|");

        // ---- one virtual hour
        p.Position = home;
        md.AppendLine();
        md.AppendLine("## Час станции (выборка каждые 5 минут)");
        md.AppendLine();
        md.AppendLine("| мин | свет зон | питание | основная сеть | SMES | магистраль | отходы | небезопасно | мёртвых | пожаров | задач (готово/открыто) | ошибок |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
        int areasWithLights = 0;
        HashSet<int> lit = new HashSet<int>();
        // the station's own zones: the deep space ruins (derelicts, unpowered, often airless) are not the station
        StationSector stationSector = System.Array.Find(sim.Map.File.sectors ?? new StationSector[0], s => s.kind == "station");
        int stationW = stationSector != null ? stationSector.w : sim.Map.Width;
        foreach (LightSource l in sim.Lights) if (l.Info.x < stationW) lit.Add(l.Area);
        areasWithLights = lit.Count;
        float worstLight = 1f, worstDistro = 9999f, startDistro = sim.DistroNet != null ? sim.DistroNet.Pressure : 0f;
        int worstUnsafe = 0, lastUnsafe = 0;
        // per area: the minute its air first went bad, and its mean pressure each check (a hall holed late in the hour
        // may still be filling at the end: three vents need their time for 400 tiles, as in BM)
        Dictionary<int, int> firstBad = new Dictionary<int, int>();
        Dictionary<int, float> meanNow = new Dictionary<int, float>(), meanTenAgo = new Dictionary<int, float>();
        Dictionary<int, int> badNow = new Dictionary<int, int>();
        List<Dictionary<int, float>> meanHistory = new List<Dictionary<int, float>>();
        float lastDistro = 0f;
        float realStart = Time.realtimeSinceStartup;
        // One bot bloodsucker for the whole hour, so its feeding, coffin and ranks run in the audit too.
        CrewMember auditVamp = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && c.Job != null && !c.Job.head && !sim.IsSecurity(c) && c.Department != "engineering");
        if (auditVamp != null) sim.MakeBloodsucker(auditVamp);
        Dictionary<CrewMember, Vector2> lastSeen = new Dictionary<CrewMember, Vector2>();
        for (int minute = 0; minute <= 60; minute += 5)
        {
            if (minute > 0) Tick(sim, 300f, 0.5f);
            int on = 0;
            foreach (int a in lit) if (sim.LightPowered(a)) on++;
            int powered = 0;
            for (int a = 0; a < sim.AreaPower.Length; a++) if (sim.AreaPower[a]) powered++;
            int unsafeTiles = 0;
            Dictionary<string, int> unsafeAreas = new Dictionary<string, int>();
            Dictionary<int, float> sum = new Dictionary<int, float>();
            Dictionary<int, int> cnt = new Dictionary<int, int>();
            badNow.Clear();
            for (int i = 0; i < sim.Map.Width * sim.Map.Height; i++)
                if (i % sim.Map.Width < stationW && i / sim.Map.Width < sim.SpaceHeight && file.turfKind[i] == StationFile.TurfFloor && !sim.Atmos.IsBlocked(i) && file.areas[file.area[i]].power == 0 && sim.Atmos.Pressure(i) < 70f)
                {
                    unsafeTiles++;
                    int ar = file.area[i];
                    int bn; badNow.TryGetValue(ar, out bn); badNow[ar] = bn + 1;
                    if (!firstBad.ContainsKey(ar)) firstBad[ar] = minute;
                    string an = file.areas[file.area[i]].name + (sim.Atmos.IsSpace(i) ? "(space)" : "");
                    int un; unsafeAreas.TryGetValue(an, out un); unsafeAreas[an] = un + 1;
                }
            Dictionary<int, float> means = new Dictionary<int, float>();
            foreach (int ar in badNow.Keys)
            {
                float s = 0f; int n = 0;
                for (int i = 0; i < sim.Map.Width * sim.Map.Height; i++)
                    if (file.area[i] == ar && file.turfKind[i] == StationFile.TurfFloor && !sim.Atmos.IsBlocked(i)) { s += sim.Atmos.Pressure(i); n++; }
                means[ar] = n > 0 ? s / n : 0f;
            }
            meanHistory.Add(means);
            if (unsafeTiles > worstUnsafe)
            {
                List<string> ua = new List<string>();
                foreach (KeyValuePair<string, int> kv in unsafeAreas) ua.Add(kv.Key + " " + kv.Value);
                Debug.Log("STARFORGE AUDIT      unsafe areas: " + string.Join(", ", ua.ToArray()) + " | breaches " + string.Join(" ", sim.Breaches.ConvertAll(b => (b % sim.Map.Width) + "," + (b / sim.Map.Width)).ToArray()));
            }
            // the worst air on the station this minute (a gas leak, a fire, a vent gone wild): where and what
            int hot = -1; float hotP = 0f;
            HashSet<int> tanks = new HashSet<int>();
            if (file.tankTurfs != null) foreach (StationTankTurf tt in file.tankTurfs) tanks.Add(tt.i);
            for (int i = 0; i < sim.Map.Width * sim.Map.Height; i++)
                if (i % sim.Map.Width < stationW && i / sim.Map.Width < sim.SpaceHeight && file.turfKind[i] == StationFile.TurfFloor && !tanks.Contains(i) && sim.Atmos.Pressure(i) > hotP) { hotP = sim.Atmos.Pressure(i); hot = i; }
            if (hot >= 0 && hotP > 200f)
            {
                StationArea ha = sim.Map.AreaAt(hot % sim.Map.Width, hot / sim.Map.Width);
                Debug.Log("STARFORGE AUDIT      hot air " + hotP.ToString("0") + " kPa at " + (hot % sim.Map.Width) + "," + (hot / sim.Map.Width) + " " + (ha != null ? ha.name : "?") + " T " + sim.Atmos.Temp[hot].ToString("0")
                          + " O2 " + sim.Atmos.O2[hot].ToString("0") + " N2 " + sim.Atmos.N2[hot].ToString("0") + " CO2 " + sim.Atmos.CO2[hot].ToString("0") + " plasma " + sim.Atmos.Plasma[hot].ToString("0") + " fires " + sim.Atmos.FireCount);
            }
            // anyone on a task who has not moved since the last minute: why (path, the door ahead, the air there)
            foreach (CrewMember dc in sim.Crew)
            {
                if (dc.Dead || dc.Obj == null || dc.Obj.Kind != ObjKind.Task) continue;
                Vector2 lastAt;
                bool still = lastSeen.TryGetValue(dc, out lastAt) && (lastAt - dc.Position).magnitude < 0.5f;
                lastSeen[dc] = dc.Position;
                if (!still) continue;
                string ahead = "-";
                if (dc.Path.Count > dc.PathIndex)
                {
                    Int2 nx = dc.Path[dc.PathIndex];
                    List<string> ds = new List<string>();
                    foreach (DoorState dd in sim.Map.DoorsOn(nx.x, nx.y)) ds.Add(dd.Info.kind + (dd.Open ? " open" : " shut") + (dd.Bolted ? " bolted" : "") + (dd.Unpowered ? " nopower" : ""));
                    ahead = nx.x + "," + nx.y + " [" + string.Join("; ", ds.ToArray()) + "] " + sim.Atmos.Pressure(sim.Map.Index(nx.x, nx.y)).ToString("0") + " kPa";
                }
                Debug.Log("STARFORGE AUDIT      stuck " + dc.Name + " " + dc.Obj.Task.Kind + " at " + dc.Cell.x + "," + dc.Cell.y + " goal " + dc.Obj.Task.Cell.x + "," + dc.Obj.Task.Cell.y + " stage " + dc.Obj.Stage
                          + " travelling " + dc.Travelling + " path " + dc.PathIndex + "/" + dc.Path.Count + " ahead " + ahead + " suit " + dc.PressureProof + " crowbar " + StationSim.CanPryFirelocks(dc) + " age " + dc.Obj.Age.ToString("0"));
            }
            PowerNet mn = sim.MainNet;
            GasMix dn = sim.DistroNet, wn = sim.WasteNet;
            int dead = sim.Crew.FindAll(c => c.Dead).Count;
            int done = sim.Tasks.FindAll(t => t.Done).Count, open = sim.Tasks.FindAll(t => !t.Done).Count;
            float lightShare = areasWithLights > 0 ? on / (float)areasWithLights : 1f;
            worstLight = Mathf.Min(worstLight, lightShare);
            if (dn != null) worstDistro = Mathf.Min(worstDistro, dn.Pressure);
            worstUnsafe = Mathf.Max(worstUnsafe, unsafeTiles);
            lastUnsafe = unsafeTiles;
            if (dn != null) lastDistro = dn.Pressure;
            md.AppendLine("| " + minute + " | " + on + "/" + areasWithLights + " | " + powered + "/" + sim.AreaPower.Length + " | " + (mn != null ? mn.Supply.ToString("0") + "/" + mn.Demand.ToString("0") + " кВт" : "-") + " | "
                          + Mathf.RoundToInt(sim.SmesCapacity > 0f ? sim.SmesCharge / sim.SmesCapacity * 100f : 0f) + "% | " + (dn != null ? dn.Pressure.ToString("0") : "-") + " кПа | " + (wn != null ? wn.Pressure.ToString("0") : "-") + " кПа | "
                          + unsafeTiles + " | " + dead + " | " + sim.Atmos.FireCount + " | " + done + "/" + open + " | " + RuntimeLog.Errors + " |");
            Machine airPump = sim.MachinesOf("pump").Find(m => m.Name == "Air to Distro");
            GasMix tankIn = airPump != null ? sim.PipeNet(airPump.PipeA) : null;
            Debug.Log("STARFORGE AUDIT      minute " + minute + " air pump " + (airPump == null ? "none" : (airPump.On ? "on " : "off ") + airPump.Target.ToString("0") + (airPump.Broken ? " broken" : "") + (sim.Powered(airPump) ? "" : " UNPOWERED") + " in " + (tankIn != null ? tankIn.Pressure.ToString("0") + "kPa/" + tankIn.Moles.ToString("0") + "mol" : "-") + " net " + airPump.PipeB) + " distro net " + (dn != null ? sim.DistroNetId.ToString() : "-") + " breaches " + sim.Breaches.Count);
            Debug.Log("STARFORGE AUDIT      minute " + minute + " light " + on + "/" + areasWithLights + " distro " + (dn != null ? dn.Pressure.ToString("0") : "-") + " unsafe " + unsafeTiles
                      + " engine " + sim.EngineHeat.ToString("0") + "% engineers " + string.Join(", ", sim.Crew.FindAll(c => c.Department == "engineering").ConvertAll(c => c.Name + (c.Dead ? " dead" : c.Antag != null ? " antag" : "") + " " + c.Activity + (c.Obj != null ? " " + c.Obj.Kind + (c.Obj.Task != null ? ":" + c.Obj.Task.Kind : "") : "") + " @" + c.Cell.x + "," + c.Cell.y
                          + (sim.Map.AreaAt(c.Cell.x, c.Cell.y) != null ? " " + sim.Map.AreaAt(c.Cell.x, c.Cell.y).name : "")).ToArray())
                      + " creatures " + sim.Creatures.Count
                      + " bloodsuckers " + string.Join(", ", sim.Crew.FindAll(c => c.Antag != null && c.Antag.Vamp != null).ConvertAll(c => c.Name + " blood " + c.BloodVolume.ToString("0") + "/" + c.Antag.Vamp.MaxBlood.ToString("0")
                          + " rank " + c.Antag.Vamp.Level + "+" + c.Antag.Vamp.Unspent + " drank " + c.Antag.Vamp.TotalDrank.ToString("0") + (c.Antag.Vamp.Coffin != null ? " lair" : "") + (c.Torpor ? " torpor" : "")
                          + (c.Antag.Vamp.Frenzied ? " FRENZY" : "") + (c.Dead ? " dead" : "") + " " + c.Obj.Kind + (c.AntagGoal != null ? ":" + c.AntagGoal.Kind : "")).ToArray()));
        }
        md.AppendLine();
        md.AppendLine("Час симуляции занял " + (Time.realtimeSinceStartup - realStart).ToString("0") + " с реального времени.");
        md.AppendLine();
        md.AppendLine("## Итоги часа");
        md.AppendLine();
        md.AppendLine("| | Проверка |");
        md.AppendLine("|---|---|");
        Line(worstLight > 0.9f, "свет держится весь час: минимум " + Mathf.RoundToInt(worstLight * 100f) + "% освещённых зон");
        // a meteor, a blast or a BM vortex anomaly (it tears the floor from its first second) may hole the hull during the
        // hour: the distro must not run dry, and once the crew seals it the distro must be back to working pressure
        Line(worstDistro > 30f && lastDistro >= 90f, "магистраль подачи воздуха не пустеет и восстанавливается: начало " + startDistro.ToString("0") + " кПа, минимум " + worstDistro.ToString("0") + ", в конце " + lastDistro.ToString("0") + " кПа");
        // an area whose air went bad after minute 35 and whose mean pressure rose over the last ten minutes is refilling
        int refilling = 0;
        string refillNote = "";
        Dictionary<int, float> endMeans = meanHistory.Count > 0 ? meanHistory[meanHistory.Count - 1] : new Dictionary<int, float>();
        Dictionary<int, float> earlier = meanHistory.Count > 2 ? meanHistory[meanHistory.Count - 3] : new Dictionary<int, float>();
        foreach (KeyValuePair<int, int> kv in badNow)
        {
            int fb; float e, b;
            if (!firstBad.TryGetValue(kv.Key, out fb) || fb < 35 || !endMeans.TryGetValue(kv.Key, out e)) continue;
            if (!earlier.TryGetValue(kv.Key, out b)) b = 0f;
            if (e > b + 2f) { refilling += kv.Value; refillNote += file.areas[kv.Key].name + " (" + kv.Value + " клеток, с " + fb + " мин, " + b.ToString("0") + " -> " + e.ToString("0") + " кПа) "; }
        }
        Line(worstUnsafe < 250 && lastUnsafe - refilling < 60, "воздух в жилых зонах: пробоины заделаны — в конце " + lastUnsafe + " клеток ниже 70 кПа (максимум за час " + worstUnsafe + ")" + (refilling > 0 ? "; из них наполняются после поздней пробоины: " + refillNote : ""));
        Line(sim.EmittersOn && sim.SmesCharge > 0f, "двигатель запущен инженерами, SMES не разряжены");
        Line(RuntimeLog.Errors == 0, "Runtime: ошибок и исключений за прогон — " + RuntimeLog.Errors);
        foreach (RuntimeLog.Entry e in RuntimeLog.Entries) if (e.Type != LogType.Warning) Note("- ×" + e.Count + " " + e.Message.Split('\n')[0]);
        md.AppendLine();
        md.AppendLine("Смерти за прогон:");
        foreach (string dline in sim.DeathLog) Note("- " + dline);
        Dictionary<string, int> openKinds = new Dictionary<string, int>();
        foreach (StationTask t in sim.Tasks) if (!t.Done) { string k = t.Kind + " (" + t.Dept + ")"; int v; openKinds.TryGetValue(k, out v); openKinds[k] = v + 1; }
        md.AppendLine();
        md.AppendLine("Открытые задачи в конце:");
        foreach (KeyValuePair<string, int> kv in openKinds) Note("- " + kv.Key + " — " + kv.Value);

        md.AppendLine();
        md.AppendLine("Итог: " + (fails == 0 ? "**все проверки пройдены**" : "**проблем: " + fails + "**") + ".");
        System.IO.File.WriteAllText("AUDIT.md", md.ToString(), new UTF8Encoding(false));
        Debug.Log("STARFORGE AUDIT RESULT: " + (fails == 0 ? "PASS" : "FAIL (" + fails + ")"));
        return fails == 0;
    }
}
