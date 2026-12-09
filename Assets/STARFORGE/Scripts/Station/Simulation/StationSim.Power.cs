using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class Cable
    {
        public int X, Y, D1, D2;
        public string Color;
        public int Net = -1;
    }

    public class PowerNet
    {
        public int Id;
        public int Cables;
        public float Generation, Demand, Supply;   // kW, last tick
        public float Ratio = 1f;                   // share of the demand delivered
        public float Surplus { get { return Mathf.Max(0f, Supply - Demand); } }
    }

    /// <summary>
    /// Electricity after BlueMoon's powernets. Cables (d1-d2, 0 = the knot in the middle) join into nets; a machine is on the
    /// net of the knot under it, an SMES charges from the terminal next to it and feeds the knot under itself. The engine
    /// feeds the radiation collectors' net, solar panels feed theirs. Each APC draws its area's load from its net and keeps
    /// a cell; when the net cannot cover it the cell drains and the APC sheds equipment, then lights, then environment.
    /// Cables can be cut (shocks without insulated gloves) and laid again with a cable coil.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Cable> Cables = new List<Cable>();
        readonly Dictionary<int, List<Cable>> cablesAt = new Dictionary<int, List<Cable>>();
        public readonly List<PowerNet> Nets = new List<PowerNet>();
        public readonly List<Cable> CutCables = new List<Cable>();   // remembered so engineers can restore them
        public bool[] AreaLight, AreaEnv;
        public bool Gravity = true;

        public static bool Magboots(CrewMember c)
        {
            ItemEntity f;
            return c.IsSilicon || c.BodySprite != null || (c.Worn.TryGetValue("feet", out f) && f != null && f.Def.type.Contains("magboots")) || ModOn(c, "magboot");
        }
        public int CableVersion;
        bool netsDirty = true;
        int mainNet = -1;
        float[] areaLoad;

        public static readonly int[] CableDirs = { 1, 2, 4, 8, 5, 6, 9, 10 };
        public static Int2 DirVec(int d)
        {
            switch (d)
            {
                case 1: return new Int2(0, 1);
                case 2: return new Int2(0, -1);
                case 4: return new Int2(1, 0);
                case 8: return new Int2(-1, 0);
                case 5: return new Int2(1, 1);
                case 6: return new Int2(1, -1);
                case 9: return new Int2(-1, 1);
                case 10: return new Int2(-1, -1);
                default: return new Int2(0, 0);
            }
        }

        public static int Reverse(int d)
        {
            switch (d)
            {
                case 1: return 2; case 2: return 1; case 4: return 8; case 8: return 4;
                case 5: return 10; case 10: return 5; case 6: return 9; case 9: return 6;
                default: return 0;
            }
        }

        public static string CableColorName(string c)
        {
            switch (c)
            {
                case "yellow": return "жёлтый";
                case "green": return "зелёный";
                case "blue": return "синий";
                case "pink": return "розовый";
                case "orange": return "оранжевый";
                case "cyan": return "голубой";
                case "white": return "белый";
                default: return "красный";
            }
        }

        public static Color CableTint(string c)
        {
            switch (c)
            {
                case "yellow": return new Color(1f, 0.95f, 0.2f);
                case "green": return new Color(0.2f, 0.75f, 0.25f);
                case "blue": return new Color(0.25f, 0.35f, 0.95f);
                case "pink": return new Color(1f, 0.4f, 0.8f);
                case "orange": return new Color(1f, 0.55f, 0.1f);
                case "cyan": return new Color(0.2f, 0.95f, 1f);
                case "white": return Color.white;
                default: return new Color(0.95f, 0.15f, 0.12f);
            }
        }

        public List<Cable> CablesAt(Int2 c)
        {
            List<Cable> l;
            return cablesAt.TryGetValue(c.x + c.y * Map.Width, out l) ? l : null;
        }

        void InitPower()
        {
            foreach (StationCable sc in Map.File.cables) AddCable(sc.x, sc.y, sc.d1, sc.d2, sc.color, false);
            AreaLight = new bool[Map.File.areas.Length];
            AreaEnv = new bool[Map.File.areas.Length];
            // Area load from what stands in it: lamps, machines, air equipment and doors (kW).
            areaLoad = new float[Map.File.areas.Length];
            foreach (LightSource l in Lights) areaLoad[l.Area] += 0.08f;
            foreach (Machine m in Machines)
            {
                if (m.Cls == "apc" || m.Cls == "smes" || m.Cls == "closet" || m.Cls == "rack" || m.Cls == "solar" || m.Cls == "collector") continue;
                if (m.Type != null && m.Type.StartsWith("/obj/structure")) continue;   // BM structures draw no power (notice boards, display cases, pianos, carts...)
                if (m.Cls == "cryopod") continue;   // BM cryopod: the default idle draw of a few watts
                if (m.Cls == "ext_cabinet" || m.Cls == "sink" || m.Cls == "watertank" || m.Cls == "fueltank" || m.Cls == "disposal_out" || m.Cls == "lever" || m.Cls == "morgue") continue;
                if (m.Cls == "meter" || m.Cls == "status_display" || m.Cls == "conveyor") { areaLoad[m.Area] += 0.03f; continue; }
                areaLoad[m.Area] += m.Cls == "vent" || m.Cls == "scrubber" ? 0.1f : m.Cls == "camera" || m.Cls == "light_switch" || m.Cls == "door_button" ? 0.02f : 0.25f;
            }
            foreach (DoorState d in Map.Doors) areaLoad[Map.File.area[Map.Index(d.Info.x, d.Info.y)]] += 0.03f;
            foreach (Machine apc in machinesByClass("apc"))
            {
                apc.Capacity = apc.Type != null && apc.Type.Contains("highcap") ? 1500f : 600f;
                apc.Charge = apc.Capacity * (0.6f + Random01 * 0.4f);
                apc.Load = 0.2f + areaLoad[apc.Area];
            }
            BuildNets();
        }

        void AddCable(int x, int y, int d1, int d2, string color, bool dirty)
        {
            Cable c = new Cable { X = x, Y = y, D1 = Mathf.Min(d1, d2), D2 = Mathf.Max(d1, d2), Color = color ?? "red" };
            Cables.Add(c);
            int k = x + y * Map.Width;
            List<Cable> l;
            if (!cablesAt.TryGetValue(k, out l)) { l = new List<Cable>(); cablesAt[k] = l; }
            l.Add(c);
            if (dirty) { netsDirty = true; CableVersion++; }
        }

        void RemoveCable(Cable c)
        {
            Cables.Remove(c);
            List<Cable> l;
            if (cablesAt.TryGetValue(c.X + c.Y * Map.Width, out l)) l.Remove(c);
            netsDirty = true;
            CableVersion++;
        }

        /// <summary>Union of cables that touch: shared ends on a tile, and ends that face each other across tiles.</summary>
        void BuildNets()
        {
            netsDirty = false;
            int n = Cables.Count;
            int[] parent = new int[n];
            Dictionary<Cable, int> index = new Dictionary<Cable, int>();
            for (int i = 0; i < n; i++) { parent[i] = i; index[Cables[i]] = i; }
            System.Func<int, int> find = null;
            find = a => { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; };
            for (int i = 0; i < n; i++)
            {
                Cable c = Cables[i];
                foreach (int e in new[] { c.D1, c.D2 })
                {
                    List<Cable> same = CablesAt(new Int2(c.X, c.Y));
                    if (same != null) foreach (Cable o in same) if (o != c && (o.D1 == e || o.D2 == e)) parent[find(i)] = find(index[o]);
                    if (e == 0) continue;
                    Int2 v = DirVec(e);
                    List<Cable> next = CablesAt(new Int2(c.X + v.x, c.Y + v.y));
                    int r = Reverse(e);
                    if (next != null) foreach (Cable o in next) if (o.D1 == r || o.D2 == r) parent[find(i)] = find(index[o]);
                }
            }
            Dictionary<int, int> ids = new Dictionary<int, int>();
            Nets.Clear();
            for (int i = 0; i < n; i++)
            {
                int root = find(i), id;
                if (!ids.TryGetValue(root, out id)) { id = Nets.Count; ids[root] = id; Nets.Add(new PowerNet { Id = id }); }
                Cables[i].Net = id;
                Nets[id].Cables++;
            }
            foreach (Machine m in Machines)
            {
                m.Net = NodeNet(m.Cell);
                m.NetIn = -1;
                if (m.Cls != "smes") continue;
                // The SMES input terminal stands next to it.
                foreach (StationTerminal t in Map.File.terminals)
                    if (Mathf.Abs(t.x - m.X) + Mathf.Abs(t.y - m.Y) == 1) { m.NetIn = NodeNet(new Int2(t.x, t.y)); break; }
            }
            // The station's main net is the one most APCs hang on.
            Dictionary<int, int> count = new Dictionary<int, int>();
            foreach (Machine a in machinesByClass("apc")) if (a.Net >= 0 && OnStation(a.X, a.Y)) { int v; count.TryGetValue(a.Net, out v); count[a.Net] = v + 1; }
            mainNet = -1;
            int best = 0;
            foreach (KeyValuePair<int, int> kv in count) if (kv.Value > best) { best = kv.Value; mainNet = kv.Key; }
        }

        /// <summary>The net of a knot cable (d1 = 0) on the tile: that is what a machine on the tile plugs into.</summary>
        public int NodeNet(Int2 cell)
        {
            List<Cable> l = CablesAt(cell);
            if (l == null) return -1;
            foreach (Cable c in l) if (c.D1 == 0) return c.Net;
            return -1;
        }

        public PowerNet NetOf(int id) { return id >= 0 && id < Nets.Count ? Nets[id] : null; }
        public PowerNet MainNet { get { return NetOf(mainNet); } }

        // ------------------------------------------------------------ tick

        void TickPower(float dt)
        {
            if (netsDirty) BuildNets();
            foreach (PowerNet n in Nets) { n.Generation = 0f; n.Demand = 0f; n.Supply = 0f; }

            // Engine: the radiation collectors around the supermatter (StationSim.Supermatter.cs)
            TickCollectors(dt);
            TickAntimatter(dt);   // the antimatter engine (cargo kit)
            TickTurbine(dt);      // the incinerator turbine
            foreach (Machine s in machinesByClass("solar")) if (s.Net >= 0 && !s.Broken) Nets[s.Net].Generation += SolarsAligned ? 0.9f : 0.35f;
            TickGenerators(dt);   // P.A.C.M.A.N.: 10 kW per output level while it has plasma

            // Demand: APCs (area load + charging their cell) and emitters.
            foreach (Machine a in machinesByClass("apc"))
            {
                if (a.Net < 0 || a.Broken || !a.On) continue;
                Nets[a.Net].Demand += a.Load + AreaExtraLoad(a.Area);   // cells charge only from the surplus (below)
            }
            if (EmittersOn) foreach (Machine e in machinesByClass("emitter")) if (e.Net >= 0) Nets[e.Net].Demand += 10f;

            // SMES output covers what generation does not.
            List<Machine> smes = machinesByClass("smes");
            foreach (PowerNet n in Nets) n.Supply = n.Generation;
            foreach (Machine s in smes) s.OutputNow = 0f;
            // SMES also cover what the APC cells would like to take (they charge only from what is left over).
            Dictionary<int, float> soft = new Dictionary<int, float>();
            foreach (Machine a in machinesByClass("apc"))
                if (a.Net >= 0 && !a.Broken && a.On && a.Charge < a.Capacity) { float v; soft.TryGetValue(a.Net, out v); soft[a.Net] = v + 3f; }
            foreach (PowerNet n in Nets)
            {
                float sv;
                soft.TryGetValue(n.Id, out sv);
                float deficit = n.Demand + sv - n.Generation;
                if (deficit <= 0f) continue;
                List<Machine> outs = smes.FindAll(s => s.Net == n.Id && s.OutputOn && !s.Broken && s.Charge > 0f);
                foreach (Machine s in outs)
                {
                    float give = Mathf.Min(s.OutputLevel, s.Charge / dt, deficit / outs.Count);
                    s.OutputNow = give;
                    s.Charge -= give * dt;
                    n.Supply += give;
                }
            }
            foreach (Machine s in smes) if (s.Net < 0 || !s.OutputOn || s.Charge <= 0f) s.OutputNow = 0f;
            foreach (PowerNet n in Nets) n.Ratio = n.Demand > 0f ? Mathf.Clamp01(n.Supply / n.Demand) : 1f;

            // What is left charges the APC cells first (BM: APCs charge before SMES take their input), then SMES inputs.
            foreach (PowerNet n in Nets)
            {
                float surplus = n.Surplus;
                List<Machine> hungry = machinesByClass("apc").FindAll(a => a.Net == n.Id && !a.Broken && a.On && a.Charge < a.Capacity);
                foreach (Machine a in hungry)
                {
                    float take = Mathf.Min(3f, surplus / hungry.Count, (a.Capacity - a.Charge) / dt);
                    a.Charge += take * dt;
                    n.Supply += 0f;
                    surplus -= take;
                }
                surplus = Mathf.Max(0f, surplus);
                List<Machine> ins = smes.FindAll(s => s.NetIn == n.Id && s.InputOn && !s.Broken && s.Charge < s.Capacity);
                foreach (Machine s in ins)
                {
                    float take = Mathf.Min(s.InputLevel, surplus / ins.Count, (s.Capacity - s.Charge) / dt);
                    s.InputNow = take;
                    s.Charge += take * dt;
                }
                foreach (Machine s in smes) if (s.NetIn == n.Id && !ins.Contains(s)) s.InputNow = 0f;
            }

            // APCs: the net covers the load (and charges the cell); a short net drains the cell and sheds channels.
            foreach (Machine a in machinesByClass("apc"))
            {
                PowerNet n = NetOf(a.Net);
                float ratio = a.Broken || !a.On || n == null ? 0f : n.Ratio;
                a.Supplied = ratio;
                if (a.Broken || !a.On) { for (int ch = 0; ch < 3; ch++) a.ChannelPowered[ch] = false; continue; }
                if (ratio < 0.999f) a.Charge = Mathf.Max(0f, a.Charge - (a.Load + AreaExtraLoad(a.Area)) * (1f - ratio) * dt);
                float cell = a.Capacity > 0f ? a.Charge / a.Capacity : 0f;
                bool alive = ratio >= 0.999f || a.Charge > 0f;
                float[] shed = { 0.3f, 0.15f, 0.05f };
                for (int ch = 0; ch < 3; ch++)
                {
                    bool on = a.Channel[ch] == 1 || (a.Channel[ch] == 2 && (ratio >= 0.999f || cell > shed[ch]));
                    a.ChannelPowered[ch] = on && alive;
                }
            }

            // Gravity generator: needs its area's equipment power.
            Machine gg = machinesByClass("gravity").Count > 0 ? machinesByClass("gravity")[0] : null;
            bool grav = gg == null || (!gg.Broken && gg.On && AreaPowered(gg.Area));
            if (grav != Gravity)
            {
                Gravity = grav;
                Announce(grav ? "Гравитация восстановлена." : "ВНИМАНИЕ: генератор гравитации остановлен. Держитесь за поручни, наденьте магнитные ботинки.");
                if (!grav) foreach (CrewMember c in Crew) c.Drift = c.Velocity * 0.5f;
            }

            Generation = 0f; Demand = 0f;
            foreach (PowerNet n in Nets) { Generation += n.Generation; Demand += n.Demand; }
            RecalcSmes();
            UpdateAreaPower();
        }

        void RecalcSmes()
        {
            SmesCharge = 0f;
            SmesCapacity = 0f;
            foreach (Machine m in machinesByClass("smes")) if (OnStation(m.X, m.Y)) { SmesCharge += m.Charge; SmesCapacity += m.Capacity; }   // the station's own
        }

        public bool GridHasPower { get { PowerNet n = MainNet; return n == null ? SmesCharge > 1f : n.Ratio > 0.5f; } }

        /// <summary>Equipment, lighting and environment per area from its APC channels.</summary>
        public void UpdateAreaPower()
        {
            if (AreaLight == null) return;
            bool grid = GridHasPower;
            bool changed = false;
            int na = AreaPower.Length;
            bool[] eq = new bool[na], li = new bool[na], en = new bool[na];
            bool[] hasApc = new bool[na];
            foreach (Machine a in machinesByClass("apc"))
            {
                hasApc[a.Area] = true;
                if (a.Broken || !a.On) continue;
                eq[a.Area] |= a.ChannelPowered[0];
                li[a.Area] |= a.ChannelPowered[1];
                en[a.Area] |= a.ChannelPowered[2];
            }
            for (int i = 0; i < na; i++)
            {
                int need = Map.File.areas[i].power;
                if (need == 1) eq[i] = li[i] = en[i] = true;           // needs no power
                else if (need == 2) eq[i] = li[i] = en[i] = false;     // space
                else if (!hasApc[i]) eq[i] = li[i] = en[i] = grid;     // a room the map left without an APC shares the grid
                if (AreaPower[i] != eq[i] || AreaLight[i] != li[i] || AreaEnv[i] != en[i]) changed = true;
                AreaPower[i] = eq[i]; AreaLight[i] = li[i]; AreaEnv[i] = en[i];
            }
            if (changed) PowerDirty = true;
        }

        public bool LightPowered(int area) { return AreaLight != null && area >= 0 && area < AreaLight.Length && AreaLight[area]; }

        /// <summary>BM machinery uses power (use_power): with the area's APC off, its breaker down or its equipment channel
        /// off, a console, fabricator, vendor or any other powered machine does nothing. Doors, portable atmospherics,
        /// pipes and the power machines themselves (APCs, SMES, generators) are not run off the area this way.</summary>
        public bool MachineUnpowered(Machine m)
        {
            if (m == null || m.Type == null || !m.Type.StartsWith("/obj/machinery")) return false;
            string t = m.Type;
            if (t.StartsWith("/obj/machinery/door") || t.StartsWith("/obj/machinery/portable_atmospherics") || t.StartsWith("/obj/machinery/atmospherics/pipe")
                || t.StartsWith("/obj/machinery/atmospherics/components/unary/portables_connector") || t.StartsWith("/obj/machinery/power") || t.StartsWith("/obj/machinery/shower")
                || t.StartsWith("/obj/machinery/gravity_generator") || t.StartsWith("/obj/machinery/field") || t.StartsWith("/obj/machinery/the_singularitygen")
                || m.Cls == "closet" || m.Cls == "canister" || m.Cls == "toilet" || m.Cls == "bookcase") return false;
            return !AreaPowered(m.Area);
        }
        public bool EnvPowered(int area) { return AreaEnv != null && area >= 0 && area < AreaEnv.Length && AreaEnv[area]; }

        public Machine ApcOf(int area) { return machinesByClass("apc").Find(a => a.Area == area); }

        // ------------------------------------------------------------ hands on cables

        bool Insulated(CrewMember c)
        {
            ItemEntity g;
            return c.IsSilicon || (c.Worn.TryGetValue("gloves", out g) && g != null && (g.Def.type.Contains("gloves/color/yellow") || g.Def.type.Contains("insulated") || g.Def.type.Contains("chief_engineer")));
        }

        /// <summary>A live cable bites a bare hand: stamina, burns, a jolt.</summary>
        float apcArcTimer;

        /// <summary>WhiteMoon apc_arcing: an APC on a net with a huge surplus (4 MW and up) throws an arc at someone within
        /// 5 tiles now and then (5 %, 10 % past 5.5 MW, 15 % past 7 MW, every 2 s).</summary>
        void TickApcArcs(float dt)
        {
            apcArcTimer -= dt;
            if (apcArcTimer > 0f) return;
            apcArcTimer = 2f;
            foreach (Machine m in MachinesOf("apc"))
            {
                if (m.Broken) continue;
                PowerNet n = NetOf(m.NetIn >= 0 ? m.NetIn : m.Net);
                if (n == null) continue;
                float ex = n.Surplus;
                if (ex < 4000f) continue;
                float chance = ex >= 7000f ? 0.15f : ex >= 5500f ? 0.10f : 0.05f;
                if (Random01 >= chance) continue;
                System.Collections.Generic.List<CrewMember> near = Crew.FindAll(c => !c.Dead && (c.Position - m.Center).sqrMagnitude < 25f && !c.InTransit);
                if (near.Count == 0) continue;
                CrewMember t = near[rng.Next(near.Count)];
                Effect("spark", m.Center, t.Position, new Color(0.6f, 0.8f, 1f), 0.4f);
                Effect("spark", t.Position, t.Position, new Color(0.6f, 0.8f, 1f), 0.4f);
                Sfx("zap", t.Position);
                if (!Insulated(t)) { c_Burn(t, 5f + Random01 * 20f); t.Knockdown = Mathf.Max(t.Knockdown, 1f); }
                Notice("От " + m.Name + " бьёт электрическая дуга!", t);
            }
        }

        void c_Burn(CrewMember c, float amount) { c.Burn += amount; Pain(c, amount); }

        bool Shock(CrewMember c, int net, Vector2 at)
        {
            PowerNet n = NetOf(net);
            if (n == null || n.Supply < 1f || Insulated(c) || c.BioNerves == "grounded") return false;   // bioware nerve grounding: TRAIT_SHOCKIMMUNE
            float power = Mathf.Clamp(n.Supply / 40f, 0.5f, 3f);
            DamageStamina(c, 35f * power);
            c.Burn += 4f * power;
            c.Knockdown = Mathf.Max(c.Knockdown, 1.5f);
            Sfx("zap", at);
            Effect("spark", at, at, new Color(1f, 0.9f, 0.4f), 0.35f);
            Pain(c, 15f);
            Notice(c.FirstName + " бьёт током!", c);
            return true;
        }

        /// <summary>Wirecutters on a cable: it is cut (a piece of coil drops), live cables shock without insulated gloves.</summary>
        public string CutCable(CrewMember c, Cable cable)
        {
            Vector2 at = new Vector2(cable.X + 0.5f, cable.Y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            if (c.FindItem(d => d.tool == "wirecutter") == null) return "Нужны кусачки.";
            int net = cable.Net;
            Shock(c, net, at);
            RemoveCable(cable);
            CutCables.Add(cable);
            Sfx("wirecut", at);
            ItemEntity piece = SpawnItem("/obj/item/stack/cable_coil", at);
            if (piece != null) piece.Amount = cable.D1 == 0 ? 1 : 2;
            Notice(c.FirstName + " перекусывает кабель.", c);
            TickPower(0.01f);
            // A cut that took a piece of the grid down becomes an engineering job.
            if (net >= 0 && NetOf(net) != null)
            {
                StationTask task = CreateTask(TaskKind.RepairCable, "engineering", new Int2(cable.X, cable.Y), null, "перерезан кабель (" + CableColorName(cable.Color) + ")", 2);
                if (task != null) task.Cable = cable;
            }
            return null;
        }

        /// <summary>
        /// A cable coil on a tile next to you lays a cable from that tile toward you; on a tile with a knot the knot
        /// becomes a full cable toward you (BM cable_coil place_turf / cable_join).
        /// </summary>
        public string LayCable(CrewMember c, Int2 cell)
        {
            ItemEntity coil = c.HeldItem;
            if (coil == null || !coil.Def.type.StartsWith("/obj/item/stack/cable_coil")) return "Нужен моток кабеля в руке.";
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (!Map.InBounds(cell.x, cell.y) || Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall) return "Здесь кабель не проложить.";
            if (!UnderfloorExposed(cell)) return "Кабель кладут под плитку: сначала снимите её ломом.";   // BM: T.intact
            Int2 me = c.Cell;
            int dx = me.x - cell.x, dy = me.y - cell.y;
            if (Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1) return "Подойдите ближе.";
            int toMe = 0;
            for (int i = 0; i < CableDirs.Length; i++) { Int2 v = DirVec(CableDirs[i]); if (v.x == dx && v.y == dy) toMe = CableDirs[i]; }
            List<Cable> here = CablesAt(cell);
            string color = coil.Def.type.Contains("yellow") ? "yellow" : coil.Def.type.Contains("green") ? "green" : coil.Def.type.Contains("blue") ? "blue" : "red";
            if (toMe == 0)
            {
                // Standing on the tile: a knot facing where you look.
                int[] f = { 2, 1, 4, 8 };
                toMe = f[Mathf.Clamp(c.Facing, 0, 3)];
                if (here != null && here.Exists(x => x.D1 == 0 && x.D2 == toMe)) return "Здесь уже есть кабель.";
                AddCable(cell.x, cell.y, 0, toMe, color, true);
            }
            else
            {
                Cable knot = here != null ? here.Find(x => x.D1 == 0 && x.D2 != toMe) : null;
                if (here != null && here.Exists(x => (x.D1 == toMe || x.D2 == toMe) && x.D1 != 0)) return "Здесь уже есть такой кабель.";
                if (knot != null)
                {
                    // Join: the knot becomes a cable from its old direction to you.
                    RemoveCable(knot);
                    AddCable(cell.x, cell.y, Mathf.Min(knot.D2, toMe), Mathf.Max(knot.D2, toMe), knot.Color, true);
                }
                else
                {
                    if (here != null && here.Exists(x => x.D1 == 0 && x.D2 == toMe)) return "Здесь уже есть кабель.";
                    AddCable(cell.x, cell.y, 0, toMe, color, true);
                }
            }
            coil.Amount--;
            if (coil.Amount <= 0) Destroy(coil);
            Sfx("wirecut", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
            TickPower(0.01f);
            return null;
        }

        /// <summary>Multitool on a cable or a power machine: what flows through the net.</summary>
        public string ReadNet(int net)
        {
            PowerNet n = NetOf(net);
            if (n == null) return "Кабель ни к чему не подключён.";
            return "Сеть #" + n.Id + " (" + n.Cables + " кабелей): доступно " + n.Supply.ToString("0.0") + " кВт, нагрузка " + n.Demand.ToString("0.0") + " кВт"
                   + (n.Ratio < 0.999f ? ", дефицит " + Mathf.RoundToInt((1f - n.Ratio) * 100f) + "%" : "") + ".";
        }

        public static string CableShape(Cable c)
        {
            return c.D1 == 0 ? "узел → " + DirName(c.D2) : DirName(c.D1) + " — " + DirName(c.D2);
        }

        static string DirName(int d)
        {
            switch (d)
            {
                case 1: return "север"; case 2: return "юг"; case 4: return "восток"; case 8: return "запад";
                case 5: return "северо-восток"; case 6: return "юго-восток"; case 9: return "северо-запад"; case 10: return "юго-запад";
                default: return "центр";
            }
        }

        /// <summary>Engineers put back cut cables (a task per cut that split something off the grid).</summary>
        public void RestoreCable(Cable c)
        {
            if (!CutCables.Remove(c)) return;
            AddCable(c.X, c.Y, c.D1, c.D2, c.Color, true);
            TickPower(0.01f);
        }
    }
}
