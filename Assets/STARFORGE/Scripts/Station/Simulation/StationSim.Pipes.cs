using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A gas mixture in a pipe net, a canister or a tank (moles, kelvin, litres), BM gas_mixture.</summary>
    public class GasMix
    {
        public float O2, N2, CO2, Pl, N2O, H2O, Trit, Temp = AtmosGrid.T20C, Volume = 70f;
        public float Moles { get { return O2 + N2 + CO2 + Pl + N2O + H2O + Trit; } }
        public float Pressure { get { return Volume > 0f ? Moles * AtmosGrid.R * Temp / Volume : 0f; } }
        public float HeatCapacity { get { return O2 * 20f + N2 * 20f + CO2 * 30f + Pl * 200f + N2O * 40f + H2O * 40f + Trit * 10f; } }

        /// <summary>BM remove(): the given number of moles with the mixture's composition.</summary>
        public GasMix Take(float moles)
        {
            GasMix g = new GasMix { Temp = Temp, Volume = 0f };
            float total = Moles;
            if (total <= 0f || moles <= 0f) return g;
            g.Scaled(this, Mathf.Clamp01(moles / total));
            Sub(g);
            return g;
        }

        /// <summary>BM remove_ratio().</summary>
        public GasMix TakeRatio(float ratio)
        {
            GasMix g = new GasMix { Temp = Temp, Volume = 0f };
            if (ratio <= 0f) return g;
            g.Scaled(this, Mathf.Clamp01(ratio));
            Sub(g);
            return g;
        }

        void Scaled(GasMix s, float f) { O2 = s.O2 * f; N2 = s.N2 * f; CO2 = s.CO2 * f; Pl = s.Pl * f; N2O = s.N2O * f; H2O = s.H2O * f; Trit = s.Trit * f; }
        void Sub(GasMix g) { O2 -= g.O2; N2 -= g.N2; CO2 -= g.CO2; Pl -= g.Pl; N2O -= g.N2O; H2O -= g.H2O; Trit -= g.Trit; }

        /// <summary>BM merge(): temperatures mix by heat capacity.</summary>
        public void Add(GasMix g)
        {
            float a = HeatCapacity, b = g.HeatCapacity;
            if (a + b > 0f && Mathf.Abs(Temp - g.Temp) > 0.5f) Temp = (Temp * a + g.Temp * b) / (a + b);
            O2 += g.O2; N2 += g.N2; CO2 += g.CO2; Pl += g.Pl; N2O += g.N2O; H2O += g.H2O; Trit += g.Trit;
        }

        public void Scale(float f) { O2 *= f; N2 *= f; CO2 *= f; Pl *= f; N2O *= f; H2O *= f; Trit *= f; }

        public GasMix Copy() { GasMix g = new GasMix { Temp = Temp, Volume = Volume }; g.Scaled(this, 1f); return g; }

        public static GasMix Air(float kpa, float volume)
        {
            float n = kpa * volume / (AtmosGrid.R * AtmosGrid.T20C);
            return new GasMix { O2 = n * 0.21f, N2 = n * 0.79f, Volume = volume };
        }

        /// <summary>Volume-weighted equalisation of two mixtures (an open valve, a connector: BM merges the pipelines).</summary>
        public static void Equalize(GasMix a, GasMix b)
        {
            float vol = a.Volume + b.Volume;
            if (vol <= 0f) return;
            GasMix all = a.TakeRatio(1f);
            all.Add(b.TakeRatio(1f));
            all.Temp = all.Moles > 0f ? all.Temp : a.Temp;
            a.Add(all.Take(all.Moles * a.Volume / vol));
            a.Temp = all.Temp;
            b.Add(all);
            b.Temp = all.Temp;
        }

        public string Describe()
        {
            float m = Moles;
            if (m <= 0.01f) return "пусто (вакуум)";
            string s = Pressure.ToString("0") + " кПа, " + (Temp - 273.15f).ToString("0") + " °C";
            s += Part(" · O₂ ", O2, m) + Part(" · N₂ ", N2, m) + Part(" · CO₂ ", CO2, m) + Part(" · плазма ", Pl, m) + Part(" · N₂O ", N2O, m) + Part(" · пар ", H2O, m) + Part(" · тритий ", Trit, m);
            return s;
        }

        static string Part(string name, float v, float m) { return v / m >= 0.005f ? name + Mathf.RoundToInt(v / m * 100f) + "%" : ""; }
    }

    public class PipeSeg
    {
        public int X, Y, Dirs, Layer;
        public string Kind, Color;
        public bool Visible;   // surface-mounted; underfloor pipes are shown only while exposed or scanned
        public int Net = -1;
    }

    /// <summary>
    /// Atmospherics after BlueMoon: pipes join into pipe nets by their node directions and piping layer, every net holds a gas
    /// mixture. Vents feed rooms from the distribution loop, scrubbers pull CO₂ and plasma into the waste loop, pumps, valves,
    /// filters and injectors move gas between nets and tiles, siphons draw from the tank chambers, miners fill the chambers,
    /// connector ports exchange gas with canisters. Air reaches the station only through this chain.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<PipeSeg> Pipes = new List<PipeSeg>();
        readonly Dictionary<int, List<PipeSeg>> pipesAt = new Dictionary<int, List<PipeSeg>>();
        public readonly List<GasMix> PipeNets = new List<GasMix>();
        public readonly List<PipeSeg> RemovedPipes = new List<PipeSeg>();
        public int PipeVersion;
        bool pipesDirty = true;
        public const float PipeVolume = 70f, MaxPipePressure = 4500f, CanisterVolume = 1000f;
        static readonly int[] Card = { 1, 2, 4, 8 };

        static bool IsAtmosDevice(string cls)
        {
            switch (cls)
            {
                case "vent": case "scrubber": case "pump": case "valve": case "filter": case "mixer": case "injector":
                case "connector": case "thermo": case "gas_tank": case "cryo": case "relief": return true;
                default: return false;
            }
        }

        public List<PipeSeg> PipesAt(Int2 c)
        {
            List<PipeSeg> l;
            return pipesAt.TryGetValue(c.x + c.y * Map.Width, out l) ? l : null;
        }

        public GasMix PipeNet(int id) { return id >= 0 && id < PipeNets.Count ? PipeNets[id] : null; }

        void InitPipes()
        {
            foreach (StationPipe sp in Map.File.pipes) AddPipe(new PipeSeg { X = sp.x, Y = sp.y, Dirs = sp.dirs, Layer = sp.layer, Kind = sp.kind, Color = sp.color, Visible = sp.visible });
            // Tank chambers start with their gas (BM turf initial_gas_mix).
            foreach (StationTankTurf tt in Map.File.tankTurfs)
            {
                if (tt.i < 0 || tt.i >= Atmos.O2.Length) continue;
                Atmos.O2[tt.i] = tt.o2; Atmos.N2[tt.i] = tt.n2; Atmos.CO2[tt.i] = tt.co2; Atmos.Plasma[tt.i] = tt.pl; Atmos.Temp[tt.i] = tt.temp;
            }
            foreach (Machine m in Machines)
            {
                if (!IsAtmosDevice(m.Cls) && m.Cls != "canister" && m.Cls != "miner") continue;
                m.On = m.Info.on || m.Cls == "connector" || m.Cls == "gas_tank" || m.Cls == "canister" || m.Cls == "miner";
                m.Target = m.Info.pressure > 0f ? m.Info.pressure : IsVolumePump(m) ? MaxTransferRate : 101.325f;
                if (m.Cls == "canister") m.Gas = CanisterGas(m.Info.gas, m.Info.type);
            }
            BuildPipeNets();
            // The distribution loops start pressurised (BM roundstart atmos fills them in the first minutes); gas tanks are full.
            HashSet<int> distro = new HashSet<int>();
            foreach (Machine v in machinesByClass("vent")) if (!IsSiphon(v) && v.PipeA >= 0) distro.Add(v.PipeA);
            foreach (int n in distro) PipeNets[n].Add(GasMix.Air(250f, PipeNets[n].Volume));
            foreach (Machine t in machinesByClass("gas_tank")) if (t.PipeA >= 0) PipeNets[t.PipeA].Add(GasMix.Air(4000f, 2500f));
        }

        GasMix CanisterGas(string kind, string type)
        {
            string k = (kind ?? "") + " " + (type ?? "");
            float n = 4500f * CanisterVolume / (AtmosGrid.R * AtmosGrid.T20C);
            GasMix g = new GasMix { Volume = CanisterVolume };
            if (k.Contains("empty")) return g;
            if (k.Contains("oxygen")) g.O2 = n;
            else if (k.Contains("nitrous")) g.N2O = n;
            else if (k.Contains("tritium")) g.Trit = n;
            else if (k.Contains("water_vapor")) g.H2O = n;
            else if (k.Contains("nitrogen")) g.N2 = n;
            else if (k.Contains("carbon_dioxide")) g.CO2 = n;
            else if (k.Contains("toxins") || k.Contains("plasma")) g.Pl = n;
            else { g.O2 = n * 0.21f; g.N2 = n * 0.79f; }
            return g;
        }

        public static bool IsSiphon(Machine m) { return m.Info.type != null && m.Info.type.Contains("siphon"); }

        void AddPipe(PipeSeg p)
        {
            Pipes.Add(p);
            int k = p.X + p.Y * Map.Width;
            List<PipeSeg> l;
            if (!pipesAt.TryGetValue(k, out l)) { l = new List<PipeSeg>(); pipesAt[k] = l; }
            l.Add(p);
            pipesDirty = true;
            PipeVersion++;
        }

        static bool LayersMeet(PipeSeg a, int layer) { return a.Kind == "layer" || layer == 0 || a.Layer == layer; }

        /// <summary>Union of pipes whose nodes face each other on the same layer; gas is redistributed by pipe count.</summary>
        void BuildPipeNets()
        {
            pipesDirty = false;
            // Old gas per pipe, so a rebuild (a pipe removed or added) keeps what was inside.
            Dictionary<PipeSeg, GasMix> share = new Dictionary<PipeSeg, GasMix>();
            if (PipeNets.Count > 0)
            {
                Dictionary<int, int> count = new Dictionary<int, int>();
                foreach (PipeSeg p in Pipes) if (p.Net >= 0) { int v; count.TryGetValue(p.Net, out v); count[p.Net] = v + 1; }
                foreach (PipeSeg p in Pipes)
                {
                    if (p.Net < 0 || p.Net >= PipeNets.Count) continue;
                    GasMix g = PipeNets[p.Net];
                    GasMix s = g.Copy();
                    s.Scale(1f / Mathf.Max(1, count[p.Net]));
                    share[p] = s;
                }
            }
            int n = Pipes.Count;
            int[] parent = new int[n];
            Dictionary<PipeSeg, int> idx = new Dictionary<PipeSeg, int>();
            for (int i = 0; i < n; i++) { parent[i] = i; idx[Pipes[i]] = i; }
            System.Func<int, int> find = null;
            find = a => { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; };
            for (int i = 0; i < n; i++)
            {
                PipeSeg p = Pipes[i];
                foreach (int d in Card)
                {
                    if ((p.Dirs & d) == 0) continue;
                    Int2 v = DirVec(d);
                    List<PipeSeg> next = PipesAt(new Int2(p.X + v.x, p.Y + v.y));
                    if (next == null) continue;
                    foreach (PipeSeg q in next)
                        if ((q.Dirs & Reverse(d)) != 0 && (p.Kind == "layer" || q.Kind == "layer" || p.Layer == q.Layer)) parent[find(i)] = find(idx[q]);
                }
            }
            PipeNets.Clear();
            Dictionary<int, int> ids = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                int root = find(i), id;
                if (!ids.TryGetValue(root, out id)) { id = PipeNets.Count; ids[root] = id; PipeNets.Add(new GasMix { Volume = 0f }); }
                Pipes[i].Net = id;
                PipeNets[id].Volume += PipeVolume;
                GasMix s;
                if (share.TryGetValue(Pipes[i], out s)) PipeNets[id].Add(s);
            }
            foreach (Machine m in Machines)
            {
                if (!IsAtmosDevice(m.Cls)) continue;
                int d = m.Info.dir == 1 || m.Info.dir == 2 || m.Info.dir == 4 || m.Info.dir == 8 ? m.Info.dir : 2;
                int layer = m.Info.layer > 0 ? m.Info.layer : 2;
                m.PipeA = m.PipeB = m.PipeC = -1;
                switch (m.Cls)
                {
                    case "pump": case "valve":
                        m.PipeA = DeviceNode(m, Reverse(d), layer);
                        m.PipeB = DeviceNode(m, d, layer);
                        break;
                    case "filter": case "mixer":
                    {
                        // BM trinary getNodeConnects: node1 behind, node2 turn(dir, -90), node3 ahead; flipped swaps 1 and 3
                        int[] pd = PortDirs(m);
                        m.PipeA = DeviceNode(m, pd[0], layer);
                        m.PipeB = DeviceNode(m, pd[1], layer);
                        m.PipeC = DeviceNode(m, pd[2], layer);
                        break;
                    }
                    default:
                        m.PipeA = DeviceNode(m, d, layer);
                        break;
                }
            }
            JoinAdjacentDevices();
        }

        /// <summary>The directions of a device's nodes, in PipeA, PipeB, PipeC order (0: no such node).</summary>
        static int[] PortDirs(Machine m)
        {
            int d = m.Info.dir == 1 || m.Info.dir == 2 || m.Info.dir == 4 || m.Info.dir == 8 ? m.Info.dir : 2;
            switch (m.Cls)
            {
                case "pump": case "valve": return new[] { Reverse(d), d, 0 };
                // ours: A = node1 (input / input 1), B = node3 (rest / output), C = node2 (filtered / input 2)
                case "filter": case "mixer": return m.Info.flipped ? new[] { d, Reverse(d), Clockwise(d) } : new[] { Reverse(d), d, Clockwise(d) };
                default: return new[] { d, 0, 0 };
            }
        }

        static int GetPort(Machine m, int k) { return k == 0 ? m.PipeA : k == 1 ? m.PipeB : m.PipeC; }
        static void SetPort(Machine m, int k, int net) { if (k == 0) m.PipeA = net; else if (k == 1) m.PipeB = net; else m.PipeC = net; }

        /// <summary>BM nodes connect device to device too (a canister port right under a pump): two facing nodes with no
        /// pipe between them share one small net of their own.</summary>
        void JoinAdjacentDevices()
        {
            Dictionary<int, List<Machine>> at = new Dictionary<int, List<Machine>>();
            foreach (Machine m in Machines)
            {
                if (!IsAtmosDevice(m.Cls)) continue;
                List<Machine> l;
                int key = m.X + m.Y * Map.Width;
                if (!at.TryGetValue(key, out l)) { l = new List<Machine>(); at[key] = l; }
                l.Add(m);
            }
            foreach (Machine m in Machines)
            {
                if (!IsAtmosDevice(m.Cls)) continue;
                int[] dirs = PortDirs(m);
                for (int k = 0; k < 3; k++)
                {
                    if (dirs[k] == 0 || GetPort(m, k) >= 0) continue;
                    Int2 v = DirVec(dirs[k]);
                    List<Machine> nb;
                    if (!at.TryGetValue(m.X + v.x + (m.Y + v.y) * Map.Width, out nb)) continue;
                    foreach (Machine o in nb)
                    {
                        int[] od = PortDirs(o);
                        for (int j = 0; j < 3; j++)
                        {
                            if (od[j] != Reverse(dirs[k])) continue;
                            int net = GetPort(o, j);
                            if (net < 0) { net = PipeNets.Count; PipeNets.Add(new GasMix { Volume = ComponentVolume }); SetPort(o, j, net); }
                            SetPort(m, k, net);
                        }
                        if (GetPort(m, k) >= 0) break;
                    }
                }
            }
        }

        static int Clockwise(int d) { return d == 1 ? 4 : d == 4 ? 2 : d == 2 ? 8 : 1; }
        static int CounterClockwise(int d) { return d == 1 ? 8 : d == 8 ? 2 : d == 2 ? 4 : 1; }

        int DeviceNode(Machine m, int d, int layer)
        {
            Int2 v = DirVec(d);
            List<PipeSeg> l = PipesAt(new Int2(m.X + v.x, m.Y + v.y));
            if (l == null) return -1;
            foreach (PipeSeg q in l) if ((q.Dirs & Reverse(d)) != 0 && LayersMeet(q, layer)) return q.Net;
            return -1;
        }

        // ------------------------------------------------------------ tick

        // ------------------------------------------------------------ tick (one SSair cycle, BM process_atmos)

        const float ComponentVolume = 200f;   // every atmos component carries its own 200 L mixture (components_base.dm)
        const float ScrubberRate = 200f;      // vent_scrubber volume_rate, L
        const float InjectorRate = 50f;       // outlet_injector volume_rate, L
        const float MinerMoles = 103.98f * 10f * 0.25f;   // MOLES_CELLSTANDARD * 10 per machine process (2 s), per 0.5 s cycle
        const float MinerMaxKpa = 6500f;

        /// <summary>The share of a net that sits in one device's own 200 L (what it can push in one cycle).</summary>
        static float ComponentShare(GasMix net) { return net == null || net.Volume <= 0f ? 0f : Mathf.Min(1f, ComponentVolume / net.Volume); }

        GasMix TakeFromTile(int i, float moles, bool onlyWaste)
        {
            GasMix g = new GasMix { Temp = Atmos.Temp[i], Volume = 0f };
            if (onlyWaste)
            {
                g.CO2 = Mathf.Min(Atmos.CO2[i], moles); Atmos.CO2[i] -= g.CO2;
                g.Pl = Mathf.Min(Atmos.Plasma[i], moles); Atmos.Plasma[i] -= g.Pl;
            }
            else
            {
                float total = Atmos.Moles(i);
                if (total <= 0f) return g;
                float f = Mathf.Clamp01(moles / total);
                g.O2 = Atmos.O2[i] * f; g.N2 = Atmos.N2[i] * f; g.CO2 = Atmos.CO2[i] * f; g.Pl = Atmos.Plasma[i] * f;
                g.N2O = Atmos.N2O[i] * f; g.H2O = Atmos.H2O[i] * f; g.Trit = Atmos.Trit[i] * f;
                Atmos.O2[i] -= g.O2; Atmos.N2[i] -= g.N2; Atmos.CO2[i] -= g.CO2; Atmos.Plasma[i] -= g.Pl;
                Atmos.N2O[i] -= g.N2O; Atmos.H2O[i] -= g.H2O; Atmos.Trit[i] -= g.Trit;
            }
            Atmos.Activate(i);
            return g;
        }

        /// <summary>BM scrub_into: the filtered gases, ratio of the tile, into the scrubber (CO2 and the "chemicals" group).</summary>
        GasMix ScrubTile(int i, float ratio)
        {
            GasMix g = new GasMix { Temp = Atmos.Temp[i], Volume = 0f };
            g.CO2 = Atmos.CO2[i] * ratio; Atmos.CO2[i] -= g.CO2;
            g.Pl = Atmos.Plasma[i] * ratio; Atmos.Plasma[i] -= g.Pl;
            g.N2O = Atmos.N2O[i] * ratio; Atmos.N2O[i] -= g.N2O;
            g.Trit = Atmos.Trit[i] * ratio; Atmos.Trit[i] -= g.Trit;
            Atmos.Activate(i);
            return g;
        }

        void PutToTile(int i, GasMix g)
        {
            if (g.Moles <= 0f) return;
            if (Atmos.IsSpace(i)) return;   // vented to space
            Atmos.AddMoles(i, AtmosGrid.GO2, g.O2, g.Temp); Atmos.AddMoles(i, AtmosGrid.GN2, g.N2, g.Temp); Atmos.AddMoles(i, AtmosGrid.GCO2, g.CO2, g.Temp);
            Atmos.AddMoles(i, AtmosGrid.GPlasma, g.Pl, g.Temp); Atmos.AddMoles(i, AtmosGrid.GN2O, g.N2O, g.Temp); Atmos.AddMoles(i, AtmosGrid.GH2O, g.H2O, g.Temp);
            Atmos.AddMoles(i, AtmosGrid.GTrit, g.Trit, g.Temp);
        }

        /// <summary>Moles that bring the pressure of a volume from p to target at temperature t (PV = nRT).</summary>
        public static float MolesForTest(float target, float p, float volume, float t) { return MolesFor(target, p, volume, t); }
        static float MolesFor(float target, float p, float volume, float t) { return Mathf.Max(0f, (target - p) * volume / (AtmosGrid.R * Mathf.Max(2.7f, t))); }

        /// <summary>BM release_gas_to(): never above the input pressure, needs 10 kPa of difference, half the gap per cycle.</summary>
        static float ReleaseMoles(float inP, float inT, float outP, float outVolume, float target)
        {
            if (outP >= Mathf.Min(target, inP - 10f) || inT <= 0f) return 0f;
            float delta = Mathf.Min(target - outP, (inP - outP) * 0.5f);
            return delta * outVolume / (inT * AtmosGrid.R);
        }

        void TickPipes(float dt)
        {
            if (pipesDirty) BuildPipeNets();
            SumAreaExtra();   // last cycle's thermomachine draw goes to the APCs
            TickHeatExchangers();
            int w = Map.Width;
            foreach (Machine m in Machines)
            {
                if (m.Active > 0f) m.Active -= dt;
                if (!m.On || m.Broken || m.Welded) continue;
                GasMix a = PipeNet(m.PipeA), b = PipeNet(m.PipeB), c = PipeNet(m.PipeC);
                int i = m.X + m.Y * w;
                switch (m.Cls)
                {
                    case "vent":
                    {
                        if (a == null || !EnvPowered(m.Area) || Atmos.IsBlocked(i)) break;
                        if (!IsSiphon(m) && m.VentSiphon)
                        {
                            // siphoning as its air alarm says (Draught, Siphon, Panic, Cycle): EXT_BOUND above the target, or
                            // everything with the checks off; its 200 L of the tile a cycle, up to the pipe limit
                            if (a.Pressure >= MaxPipePressure) break;
                            float tp = Atmos.Pressure(i);
                            float over = m.VentChecks ? tp - m.Target : tp;
                            if (over <= 0f) break;
                            float mol = Mathf.Min(Atmos.Moles(i) * (ComponentVolume / AtmosGrid.TileVolume), over * AtmosGrid.TileVolume / (AtmosGrid.R * Mathf.Max(2.7f, Atmos.Temp[i])));
                            if (mol > 0.01f) { a.Add(TakeFromTile(i, mol, false)); m.Active = 0.5f; }
                        }
                        else if (IsSiphon(m))
                        {
                            // Siphoning vent (tank outlet): pulls the chamber's air into its 200 L, up to the pipe limit.
                            if (a.Pressure >= MaxPipePressure) break;
                            float mol = Mathf.Min(Atmos.Moles(i) * (ScrubberRate / AtmosGrid.TileVolume) * 4f, MolesFor(MaxPipePressure, a.Pressure, ComponentVolume, Atmos.Temp[i]));
                            if (mol > 0.01f) { a.Add(TakeFromTile(i, mol, false)); m.Active = 0.5f; }
                        }
                        else
                        {
                            // vent_pump RELEASING with EXT_BOUND: up to one atmosphere; into a vacuum it does nothing (BM).
                            float tp = Atmos.Pressure(i);
                            if (tp <= 0f || Atmos.IsSpace(i)) break;
                            float delta = m.Target - tp;
                            if (delta <= 0f || a.Moles <= 0.01f) break;
                            float want = delta * AtmosGrid.TileVolume / (a.Temp * AtmosGrid.R);
                            float give = Mathf.Min(want, a.Moles * ComponentShare(a));
                            if (give > 0.01f) { PutToTile(i, a.Take(give)); m.Active = 0.5f; }
                        }
                        break;
                    }
                    case "scrubber":
                    {
                        if (a == null || !EnvPowered(m.Area) || a.Pressure >= 50f * 101.325f) break;
                        float ratio = ScrubberRate / AtmosGrid.TileVolume;
                        // the supermatter chamber's scrubbers siphon the whole mix into the hot loop (engine air alarm)
                        Machine smx = Supermatter;
                        bool siphon = m.ScrubSiphon || (smx != null && m.Area == smx.Area);
                        // widenet: the tiles around it too (BM adjacent_turfs)
                        foreach (Int2 dv in m.Widenet ? WideNet : Here)
                        {
                            int wx = m.X + dv.x, wy = m.Y + dv.y;
                            if (!Map.InBounds(wx, wy)) continue;
                            int wi = Map.Index(wx, wy);
                            if (Atmos.IsBlocked(wi) || Atmos.IsSpace(wi)) continue;
                            GasMix got = siphon ? TakeFromTile(wi, Atmos.Moles(wi) * ratio, false) : ScrubTile(wi, ratio);
                            if (!siphon && m.ScrubAll) { float h2o = Atmos.H2O[wi] * ratio; Atmos.H2O[wi] -= h2o; got.H2O += h2o; }   // Contaminated: every dangerous gas
                            if (got.Moles > 0.001f) { a.Add(got); m.Active = 0.5f; }
                        }
                        break;
                    }
                    case "pump":
                    {
                        if (TickBinaryVolume(m, a, b)) break;   // volumetric pump, passive gate (StationSim.RpdDevices)
                        // Pressure pump: fills its output to the target, as much as its 200 L can carry per cycle.
                        if (a == null || b == null || !AreaPowered(m.Area) || a.Moles <= 0.01f) break;
                        float pOut = b.Pressure;
                        if (m.Target - pOut < 0.01f) break;
                        float mol = Mathf.Min((m.Target - pOut) * ComponentVolume / (a.Temp * AtmosGrid.R), a.Moles * ComponentShare(a));
                        if (mol > 0.001f) { b.Add(a.Take(mol)); m.Active = 0.5f; }
                        break;
                    }
                    case "valve":
                        // An open valve joins the two pipelines into one.
                        if (a != null && b != null && a != b) GasMix.Equalize(a, b);
                        break;
                    case "filter":
                    {
                        // Trinary filter: 200 L of the input per cycle; the chosen gas to the side, the rest straight on.
                        if (a == null || b == null || !AreaPowered(m.Area) || a.Moles <= 0.01f) break;
                        if (b.Pressure >= MaxPipePressure || (c != null && c.Pressure >= MaxPipePressure)) break;
                        GasMix chunk = a.TakeRatio(ComponentShare(a));
                        if (c != null)
                        {
                            GasMix f = new GasMix { Temp = chunk.Temp, Volume = 0f };
                            string g = (m.Info.gas ?? "").ToLowerInvariant();
                            if (g.Contains("plasma")) { f.Pl = chunk.Pl; chunk.Pl = 0f; }
                            else if (g.Contains("co2") || g.Contains("carbon")) { f.CO2 = chunk.CO2; chunk.CO2 = 0f; }
                            else if (g.Contains("n2o") || g.Contains("nitrous")) { f.N2O = chunk.N2O; chunk.N2O = 0f; }
                            else if (g.Contains("trit")) { f.Trit = chunk.Trit; chunk.Trit = 0f; }
                            else if (g.Contains("water") || g.Contains("h2o")) { f.H2O = chunk.H2O; chunk.H2O = 0f; }
                            else if (g == "n2" || g.Contains("nitrogen")) { f.N2 = chunk.N2; chunk.N2 = 0f; }
                            else if (g == "o2" || g.Contains("oxygen")) { f.O2 = chunk.O2; chunk.O2 = 0f; }
                            c.Add(f);
                        }
                        b.Add(chunk);
                        m.Active = 0.5f;
                        break;
                    }
                    case "mixer":
                    {
                        // Gas mixer: two inputs into the output up to the target pressure, half from each.
                        if (b == null || !AreaPowered(m.Area)) break;
                        float need = MolesFor(m.Target > 0f ? m.Target : 101.325f, b.Pressure, ComponentVolume, b.Temp);
                        if (need <= 0.01f) break;
                        if (a != null && a.Moles > 0.01f) b.Add(a.Take(Mathf.Min(need * 0.5f, a.Moles * ComponentShare(a))));
                        if (c != null && c.Moles > 0.01f) b.Add(c.Take(Mathf.Min(need * 0.5f, c.Moles * ComponentShare(c))));
                        m.Active = 0.5f;
                        break;
                    }
                    case "injector":
                        // outlet_injector: 50 L of its 200 L into the tile each cycle (space included: that is venting).
                        if (a == null || a.Moles <= 0.01f || Atmos.IsBlocked(i)) break;
                        PutToTile(i, a.TakeRatio(ComponentShare(a) * InjectorRate / ComponentVolume));
                        m.Active = 0.5f;
                        break;
                    case "pscrubber":
                        PortableScrubberCycle(m);
                        break;
                    case "ppump":
                        PortablePumpCycle(m);
                        break;
                    case "relief":
                    {
                        // BM relief_valve: opens at open_pressure, closes below close_pressure; open, its 200 L share with the tile
                        if (a == null) break;
                        float rp = a.Pressure, openP = 101.325f * 3f, closeP = m.Type.Contains("/atmos") ? 101.325f * 2f : 101.325f;
                        if (m.Opened && rp < closeP) m.Opened = false;
                        else if (!m.Opened && rp >= openP) m.Opened = true;
                        if (!m.Opened || Atmos.IsBlocked(i) || rp - Atmos.Pressure(i) <= 0.1f) break;
                        GasMix chunk = a.TakeRatio(ComponentShare(a));
                        float frac = AtmosGrid.TileVolume / (ComponentVolume + AtmosGrid.TileVolume);   // vent_ratio(environment / total volume)
                        PutToTile(i, chunk.Take(chunk.Moles * frac));
                        a.Add(chunk);
                        m.Active = 0.5f;
                        break;
                    }
                    case "thermo":
                        // BM thermomachine process_atmos: its heat capacity at the target mixes into the pipe gas
                        if (a == null || !AreaPowered(m.Area)) { m.Draw = 0f; break; }
                        ThermoCycle(m, a);
                        break;
                    case "connector":
                    {
                        // A canister on a port is part of the pipeline.
                        Machine can = PortableOn(m.Cell);
                        if (a == null || can == null || can.Gas == null || !can.PortConnected) break;   // BM: only a wrenched-on portable
                        GasMix.Equalize(a, can.Gas);
                        break;
                    }
                    case "miner":
                    {
                        // Gas miner: MOLES_CELLSTANDARD * 10 per process while the chamber is below 6500 kPa.
                        if (Atmos.IsBlocked(i) || Atmos.Pressure(i) > MinerMaxKpa - MinerMoles * 4f * AtmosGrid.T20C * AtmosGrid.R / AtmosGrid.TileVolume) break;
                        string t = m.Info.type ?? "";
                        int gas = t.Contains("n2o") ? AtmosGrid.GN2O : t.Contains("nitrogen") ? AtmosGrid.GN2 : t.Contains("carbon") ? AtmosGrid.GCO2
                                : t.Contains("toxins") || t.Contains("plasma") ? AtmosGrid.GPlasma : t.Contains("water") ? AtmosGrid.GH2O : t.Contains("trit") ? AtmosGrid.GTrit : AtmosGrid.GO2;
                        Atmos.AddMoles(i, gas, MinerMoles, AtmosGrid.T20C);
                        m.Active = 0.5f;
                        break;
                    }
                    case "canister":
                    {
                        // An open canister valve: release_gas_to the room at the release pressure.
                        if (m.Target <= 0f || !m.Info.on || m.Gas == null || m.Gas.Moles <= 0.01f || Atmos.IsBlocked(i)) break;
                        float mol = Atmos.IsSpace(i) ? m.Gas.Moles * 0.1f : ReleaseMoles(m.Gas.Pressure, m.Gas.Temp, Atmos.Pressure(i), AtmosGrid.TileVolume, m.Target);
                        if (mol > 0.01f) PutToTile(i, m.Gas.Take(mol));
                        break;
                    }
                }
            }
        }

        /// <summary>BM pipe/heat_exchanging process_atmos → pipeline temperature_interact: each segment shares its 70 L of the
        /// net's heat with its tile at WINDOW_HEAT_TRANSFER_COEFFICIENT 0.1; space is 2.7 K with HEAT_CAPACITY_VACUUM 7000.</summary>
        void TickHeatExchangers()
        {
            foreach (PipeSeg p in Pipes)
            {
                if (p.Kind != "he") continue;
                GasMix net = PipeNet(p.Net);
                if (net == null || net.Moles <= 0f || net.Volume <= 0f) continue;
                int i = Map.Index(p.X, p.Y);
                bool space = Atmos.IsSpace(i);
                if (!space && Atmos.IsBlocked(i)) continue;
                float envT = space ? 2.7f : Atmos.Temp[i];
                if (Mathf.Abs(envT - net.Temp) <= 0.01f) continue;
                float total = net.HeatCapacity, partial = total * (PipeVolume / net.Volume), target = space ? 7000f : Atmos.HeatCapacity(i);
                if (partial <= 0f || target <= 0f) continue;
                float heat = 0.1f * (net.Temp - envT) * (partial * target / (partial + target));
                net.Temp -= heat / total;
                if (!space) { Atmos.Temp[i] += heat / target; Atmos.Activate(i); }
            }
        }

        static readonly Int2[] Here = { new Int2(0, 0) };
        static readonly Int2[] WideNet = { new Int2(0, 0), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) };

        /// <summary>The canister, portable pump or scrubber standing on a tile.</summary>
        public Machine PortableOn(Int2 cell)
        {
            return MachineAtClass(cell, "canister") ?? MachineAtClass(cell, "pscrubber") ?? MachineAtClass(cell, "ppump");
        }

        /// <summary>
        /// BM portable_atmospherics attackby TOOL_WRENCH: connect() to the port on the tile (anchored, the "can-connector"
        /// overlay, its gas joins the pipe), or disconnect() from it. Null when there is no portable on the tile.
        /// </summary>
        public string WrenchPortable(CrewMember c, Int2 cell)
        {
            Machine p = PortableOn(cell);
            if (p == null) return null;
            if (p.Broken) return p.Name + ": сломано.";
            Sfx("ratchet", p.Center);
            if (p.PortConnected)
            {
                p.PortConnected = false;
                Notice(c.FirstName + " отсоединяет " + p.Name + " от порта.", c);
                return "Вы откручиваете " + p.Name + " от порта.";
            }
            Machine port = MachineAtClass(cell, "connector");
            if (port == null) return "Ничего не происходит: под ним нет порта.";
            p.PortConnected = true;
            Notice(c.FirstName + " подключает " + p.Name + " к порту.", c);
            return "Вы прикручиваете " + p.Name + " к порту.";
        }

        Machine MachineAtClass(Int2 cell, string cls)
        {
            foreach (Machine m in machinesByClass(cls)) if (m.X == cell.x && m.Y == cell.y) return m;
            return null;
        }

        // ------------------------------------------------------------ hands on pipes

        /// <summary>
        /// A wrench on a pipe unfastens it (BM: a pressurised pipe blows the wrench back at you); the segment is gone, its gas
        /// goes into the room, the net splits. Engineers or atmos techs put it back.
        /// </summary>
        public string UnwrenchPipe(CrewMember c, PipeSeg p)
        {
            Vector2 at = new Vector2(p.X + 0.5f, p.Y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            if (c.FindItem(d => d.tool == "wrench") == null) return "Нужен гаечный ключ.";
            GasMix net = PipeNet(p.Net);
            Sfx("ratchet", at);
            float outside = Atmos.Pressure(Map.Index(p.X, p.Y));
            float pressures = net != null ? net.Pressure - outside : 0f;
            if (pressures > 2f * 101.325f)
            {
                // BM unsafe_pressure_release: more than 2 atm over the room and the gas throws you away from the pipe,
                // pressures / 250 tiles; magboots keep you on your feet
                Sfx("hiss", at);
                if (Magboots(c)) Notice("Струя газа бьёт из трубы, но магнитные ботинки держат " + c.FirstName + ".", c);
                else
                {
                    c.Knockdown = Mathf.Max(c.Knockdown, 2f);
                    DamageStamina(c, 30f);
                    Vector2 away = (c.Position - at).sqrMagnitude > 0.001f ? (c.Position - at).normalized : Vector2.down;
                    float range = Mathf.Min(8f, pressures / 250f);
                    for (float d = 0f; d < range; d += 0.25f) if (!DragTo(c, c.Position + away * 0.25f)) break;
                    Notice("Струя газа из трубы отбрасывает " + c.FirstName + "!", c);
                }
            }
            int i = Map.Index(p.X, p.Y);
            if (net != null)
            {
                int count = Pipes.FindAll(x => x.Net == p.Net).Count;
                PutToTile(i, net.Take(net.Moles / Mathf.Max(1, count) * 3f));
            }
            Pipes.Remove(p);
            List<PipeSeg> l;
            if (pipesAt.TryGetValue(i, out l)) l.Remove(p);
            RemovedPipes.Add(p);
            pipesDirty = true;
            PipeVersion++;
            Notice(c.FirstName + " откручивает трубу.", c);
            CreateTask(TaskKind.RepairPipe, "engineering", new Int2(p.X, p.Y), null, "снята труба (" + PipeTitle(p) + ")", 2);
            return null;
        }

        public void RestorePipe(PipeSeg p)
        {
            if (!RemovedPipes.Remove(p)) return;
            p.Net = -1;
            AddPipe(p);
        }

        public static string PipeTitle(PipeSeg p)
        {
            if (p.Kind == "he") return "теплообменная труба";
            if (p.Kind == "layer") return "переходник слоёв";
            if (p.Color == "supply") return "труба подачи воздуха (синяя)";
            if (p.Color == "scrubbers") return "труба отходов (красная)";
            return "газовая труба";
        }

        /// <summary>Gas analyzer readout of a tile, a pipe net or a canister.</summary>
        public string Analyze(Int2 cell)
        {
            string s = "";
            Machine can = MachineAtClass(cell, "canister");
            if (can != null && can.Gas != null) s += "Канистра: " + can.Gas.Describe() + "\n";
            List<PipeSeg> l = PipesAt(cell);
            if (l != null) foreach (PipeSeg p in l) { GasMix g = PipeNet(p.Net); if (g != null) s += PipeTitle(p) + ": " + g.Describe() + "\n"; }
            if (Map.InBounds(cell.x, cell.y))
            {
                int i = Map.Index(cell.x, cell.y);
                GasMix t = new GasMix { O2 = Atmos.O2[i], N2 = Atmos.N2[i], CO2 = Atmos.CO2[i], Pl = Atmos.Plasma[i], Temp = Atmos.Temp[i], Volume = AtmosGrid.TileVolume };
                s += "Воздух в клетке: " + t.Describe();
            }
            return s;
        }

        /// <summary>The loop most vents hang on (distribution) and the one most scrubbers hang on (waste).</summary>
        public GasMix DistroNet { get { return PipeNet(BusiestNet("vent")); } }
        public int DistroNetId { get { return BusiestNet("vent"); } }
        public GasMix WasteNet { get { return PipeNet(BusiestNet("scrubber")); } }

        int BusiestNet(string cls)
        {
            Dictionary<int, int> count = new Dictionary<int, int>();
            foreach (Machine m in machinesByClass(cls)) if (m.PipeA >= 0 && !IsSiphon(m) && OnStation(m.X, m.Y)) { int v; count.TryGetValue(m.PipeA, out v); count[m.PipeA] = v + 1; }
            int best = -1, bn = 0;
            foreach (KeyValuePair<int, int> kv in count) if (kv.Value > bn) { bn = kv.Value; best = kv.Key; }
            return best;
        }
    }
}
