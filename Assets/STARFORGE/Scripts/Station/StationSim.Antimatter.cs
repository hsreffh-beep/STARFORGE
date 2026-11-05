using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The antimatter engine by BM code/modules/power/antimatter (control.dm, shielding.dm, containment_jar.dm).
    /// Cargo brings a control unit, reactor sections in packages and fuel jars (10000 units each). A multitool unpacks a
    /// section; sections linked through each other to the control unit form the reactor, and every section with reactor
    /// on all eight sides is a core. Running, the unit puts its stored power into the net every machine cycle (2 s) and
    /// every 4th cycle injects fuel: power = (fuel / cores) × fuel × 200 kW. Injecting more than twice the cores damages
    /// them (1, 5 or 20 stability); a core at 0 stability blows the whole engine.
    /// </summary>
    public partial class StationSim
    {
        public const string AmeControl = "/obj/machinery/power/am_control_unit", AmeShield = "/obj/machinery/am_shielding";
        public const string AmeJar = "/obj/item/am_containment", AmeShieldPack = "/obj/item/am_shielding_container", AmeControlPack = "/obj/item/am_control_unit_packed";
        public const float AmeJarFuel = 10000f, AmePowerPerFuel = 200000f, AmeCycle = 2f;
        public const int AmeCycleDelay = 4;

        public static bool IsAmeShield(Machine m) { return m != null && m.Cls == "ame_shield"; }

        Machine AddEngineMachine(CrewMember c, string type, string cls, string name, string look)
        {
            Int2 at = c.Cell;
            if (Map.IsSolid(at.x, at.y) || MachineAt(at) != null || Map.DoorAt(at.x, at.y) != null) return null;
            foreach (int k in Map.ObjectsAt(at.x, at.y)) if (!Map.Removed[k] && Map.File.objects[k].kind != "decal" && Map.File.objects[k].kind != "lattice") return null;
            StructureTemplate t = TemplateFor(type + "|" + look) ?? TemplateFor(type);
            if (t == null) return null;
            StationObject n = new StationObject { type = type, kind = "machine", name = name, s = t.s, layer = t.layer, dense = true, dir = 2, x = at.x, y = at.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine sm = new StationMachine { x = at.x, y = at.y, cls = cls, type = type, name = name, obj = idx, dir = 2 };
            Machine m = new Machine { Cls = cls, Type = type, X = at.x, Y = at.y, Name = name, Info = sm, ObjIndex = idx, AmeStability = 100f, AmeInject = 2, On = false };
            m.Area = Map.File.area[Map.Index(at.x, at.y)];
            RegisterMachine(m);
            m.Net = NodeNet(at);
            // the user steps off the new machine
            foreach (Int2 d in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
                if (!Map.IsSolid(at.x + d.x, at.y + d.y) && MachineAt(new Int2(at.x + d.x, at.y + d.y)) == null) { c.Position = new Vector2(at.x + d.x + 0.5f, at.y + d.y + 0.5f); break; }
            Map.RecomputeCell(at.x, at.y);
            return m;
        }

        /// <summary>The packed control unit used in hand: it stands where its user stood (on a cable knot to feed the net).</summary>
        public string DeployAmeControl(CrewMember c, ItemEntity pack)
        {
            Machine m = AddEngineMachine(c, AmeControl, "ame", "Блок управления антиматерией", "control");
            if (m == null) return "Тут уже что-то есть!";
            Destroy(pack);
            RelinkAme();
            Sfx("ratchet", m.Center);
            return m.Net >= 0 ? "Блок управления установлен и подключён к сети." : "Блок управления установлен — но под ним нет узла кабеля, энергия никуда не пойдёт.";
        }

        /// <summary>attackby(multitool): a package on the floor becomes a reactor section.</summary>
        public string DeployAmeShield(CrewMember c, ItemEntity pack)
        {
            if (!c.HasTool("multitool")) return "Нужен мультитул, чтобы активировать упаковку.";
            Machine m = AddEngineMachine(c, AmeShield, "ame_shield", "Секция антиматерийного реактора", "shield");
            if (m == null) return "Тут уже что-то есть!";
            Destroy(pack);
            RelinkAme();
            Sfx("ping", m.Center);
            return m.AmeControl != null ? "Секция развёрнута и подключена к реактору." : "Секция развёрнута, но рядом нет ни блока управления, ни подключённой секции.";
        }

        Machine AmeAt(int x, int y)
        {
            Machine m = MachineAt(new Int2(x, y));
            return m != null && (m.Cls == "ame" || m.Cls == "ame_shield") ? m : null;
        }

        /// <summary>controllerscan / core_check / update_icon for every section: links through cardinal neighbours, cores
        /// where all eight neighbours belong to the reactor, the "shield_dirs" / "coreshield_dirs" look.</summary>
        public void RelinkAme()
        {
            foreach (Machine s in machinesByClass("ame_shield")) s.AmeControl = null;
            foreach (Machine u in machinesByClass("ame"))
            {
                Queue<Machine> q = new Queue<Machine>();
                q.Enqueue(u);
                while (q.Count > 0)
                {
                    Machine cur = q.Dequeue();
                    foreach (Int2 d in new[] { new Int2(0, 1), new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0) })
                    {
                        Machine n = AmeAt(cur.X + d.x, cur.Y + d.y);
                        if (n == null || n.Cls != "ame_shield" || n.AmeControl != null) continue;
                        n.AmeControl = u;
                        q.Enqueue(n);
                    }
                }
            }
            foreach (Machine u in machinesByClass("ame")) u.AmeCores = 0;
            foreach (Machine s in machinesByClass("ame_shield"))
            {
                bool core = s.AmeControl != null;
                int dirs = 0;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        Machine n = AmeAt(s.X + dx, s.Y + dy);
                        bool linked = n != null && (n.Cls == "ame" ? n == s.AmeControl : n.AmeControl == s.AmeControl && s.AmeControl != null);
                        if (!linked) core = false;
                        // BYOND dirs: NORTH 1, SOUTH 2, EAST 4, WEST 8 — the look counts cardinal neighbours
                        if (linked && (dx == 0 || dy == 0)) dirs |= dy > 0 ? 1 : dy < 0 ? 2 : dx > 0 ? 4 : 8;
                    }
                s.AmeCore = core;
                if (core) s.AmeControl.AmeCores++;
                SetAmeLook(s, (core ? "coreshield_" : "shield_") + dirs, dirs == 0 ? "shield" : null);
            }
            foreach (Machine u in machinesByClass("ame")) SetAmeLook(u, u.On ? "control_on" : "control", null);
        }

        void SetAmeLook(Machine m, string look, string fallback)
        {
            StructureTemplate t = TemplateFor(m.Type + "|" + look) ?? (fallback != null ? TemplateFor(m.Type + "|" + fallback) : null) ?? TemplateFor(m.Type);
            if (t == null || m.ObjIndex < 0) return;
            StationObject o = Map.File.objects[m.ObjIndex];
            if (o.s == t.s) return;
            o.s = t.s;
            if (ObjectsChanged != null) ObjectsChanged(m.Cell);
        }

        public string AmeInsertJar(CrewMember c, Machine u, ItemEntity jar)
        {
            if (u.AmeFuel >= 0f) return "Банка с топливом уже стоит.";
            u.AmeFuel = jar.Charge;
            Destroy(jar);
            return "Банка с антиматерией установлена (" + Mathf.RoundToInt(u.AmeFuel) + " ед.).";
        }

        public string AmeEjectJar(Machine u)
        {
            if (u.AmeFuel < 0f) return "Банки нет.";
            if (u.On) return "Сначала выключите двигатель.";
            ItemEntity e = SpawnItem(AmeJar, u.Center + new Vector2(0f, -0.6f));
            if (e != null) e.Charge = u.AmeFuel;
            u.AmeFuel = -1f;
            return "Банка извлечена.";
        }

        public string AmeToggle(Machine u)
        {
            if (!u.On && u.AmeFuel < 0f) return "Нет банки с топливом.";
            u.On = !u.On;
            SetAmeLook(u, u.On ? "control_on" : "control", null);
            return u.On ? "Блок управления запускается." : "Блок управления отключается.";
        }

        public string AmeSetInjection(Machine u, int delta)
        {
            u.AmeInject = Mathf.Max(0, u.AmeInject + delta);
            return "Впрыск: " + u.AmeInject + " ед. за цикл (ядер " + u.AmeCores + ", безопасно до " + (2 * u.AmeCores) + ").";
        }

        void TickAntimatter(float dt)
        {
            foreach (Machine u in machinesByClass("ame").ToArray())
            {
                if (u.Broken) continue;
                if (u.On && u.Net >= 0 && u.Net < Nets.Count) Nets[u.Net].Generation += u.AmeStored / 1000f;
                u.GenTimer += dt;
                while (u.GenTimer >= AmeCycle)
                {
                    u.GenTimer -= AmeCycle;
                    AmeProcess(u);
                    if (!Machines.Contains(u)) break;
                }
            }
        }

        /// <summary>process(): no jar while on — it shuts down; every 4th cycle produce_power().</summary>
        public void AmeProcess(Machine u)
        {
            if (!u.On) return;
            if (u.AmeFuel < 0f) { u.On = false; u.AmeStored = 0f; Sfx("buzzsigh", u.Center); SetAmeLook(u, "control", null); return; }
            u.AmeCycleCount++;
            if (u.AmeCycleCount < AmeCycleDelay) return;
            u.AmeCycleCount = 0;
            AmeProducePower(u);
        }

        public void AmeProducePower(Machine u)
        {
            Sfx("bang", u.Center);
            int cores = u.AmeCores;
            if (cores <= 0) return;
            float fuel = Mathf.Min(u.AmeInject, u.AmeFuel);
            u.AmeFuel -= fuel;
            u.AmeStored = fuel / cores * fuel * AmePowerPerFuel;
            if (fuel <= 2 * cores) return;
            int damage = 0;
            if (Random01 < 0.5f) damage = 1;
            if (fuel - cores > 5) damage = 5;
            if (fuel - cores > 10) damage = 20;
            if (damage == 0) return;
            Sfx("bang", u.Center);
            foreach (Machine s in machinesByClass("ame_shield").ToArray())
            {
                if (s.AmeControl != u || !s.AmeCore) continue;
                s.AmeStability -= damage;
                if (s.AmeStability <= 0f) { AmeExplode(u); return; }
            }
        }

        void AmeExplode(Machine u)
        {
            Announce("ВНИМАНИЕ: взрыв антиматерийного реактора!");
            Vector2 at = u.Center;
            foreach (Machine s in machinesByClass("ame_shield").ToArray()) if (s.AmeControl == u) RemoveEngineMachine(s);
            RemoveEngineMachine(u);
            Explosion(at, 10, 4f, true, null);
        }

        void RemoveEngineMachine(Machine m)
        {
            if (m.ObjIndex >= 0) Map.RemoveObject(m.ObjIndex);
            Machines.Remove(m);
            List<Machine> l;
            if (byClass.TryGetValue(m.Cls, out l)) l.Remove(m);
            int key = m.X + m.Y * Map.Width;
            if (machineAt.ContainsKey(key) && machineAt[key] == m) machineAt.Remove(key);
            Map.RecomputeCell(m.X, m.Y);
            if (ObjectsChanged != null) ObjectsChanged(m.Cell);
        }
    }
}
