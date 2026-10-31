using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A gas mixture in a pipe net, a canister or a tank (moles, kelvin, litres).</summary>
    public class GasMix
    {
        public float O2, N2, CO2, Pl, Temp = AtmosGrid.T20C, Volume = 70f;
        public float Moles { get { return O2 + N2 + CO2 + Pl; } }
        public float Pressure { get { return Volume > 0f ? Moles * AtmosGrid.R * Temp / Volume : 0f; } }

        /// <summary>Removes the given number of moles with the mixture's composition.</summary>
        public GasMix Take(float moles)
        {
            GasMix g = new GasMix { Temp = Temp, Volume = 0f };
            float total = Moles;
            if (total <= 0f || moles <= 0f) return g;
            float f = Mathf.Clamp01(moles / total);
            g.O2 = O2 * f; g.N2 = N2 * f; g.CO2 = CO2 * f; g.Pl = Pl * f;
            O2 -= g.O2; N2 -= g.N2; CO2 -= g.CO2; Pl -= g.Pl;
            return g;
        }

        public void Add(GasMix g)
        {
            float a = Moles, b = g.Moles;
            if (a + b > 0f) Temp = (Temp * a + g.Temp * b) / (a + b);
            O2 += g.O2; N2 += g.N2; CO2 += g.CO2; Pl += g.Pl;
        }

        public void Scale(float f) { O2 *= f; N2 *= f; CO2 *= f; Pl *= f; }

        public static GasMix Air(float kpa, float volume)
        {
            float n = kpa * volume / (AtmosGrid.R * AtmosGrid.T20C);
            return new GasMix { O2 = n * 0.21f, N2 = n * 0.79f, Volume = volume };
        }

        public string Describe()
        {
            float m = Moles;
            if (m <= 0.01f) return "пусто (вакуум)";
            return Pressure.ToString("0") + " кПа, " + (Temp - 273.15f).ToString("0") + " °C · O₂ " + Mathf.RoundToInt(O2 / m * 100f) + "% · N₂ " + Mathf.RoundToInt(N2 / m * 100f)
                   + "% · CO₂ " + Mathf.RoundToInt(CO2 / m * 100f) + "% · плазма " + Mathf.RoundToInt(Pl / m * 100f) + "%";
        }
    }

    public class PipeSeg
    {
        public int X, Y, Dirs, Layer;
        public string Kind, Color;
        public bool Visible;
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
                case "connector": case "thermo": case "gas_tank": case "cryo": return true;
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
                m.Target = m.Info.pressure > 0f ? m.Info.pressure : 101.325f;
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
            else if (k.Contains("nitrogen") || k.Contains("nitrous")) g.N2 = n;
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
                    GasMix s = new GasMix { O2 = g.O2, N2 = g.N2, CO2 = g.CO2, Pl = g.Pl, Temp = g.Temp };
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
                        m.PipeA = DeviceNode(m, Reverse(d), layer);
                        m.PipeB = DeviceNode(m, d, layer);
                        m.PipeC = DeviceNode(m, m.Info.flipped ? CounterClockwise(d) : Clockwise(d), layer);
                        break;
                    default:
                        m.PipeA = DeviceNode(m, d, layer);
                        break;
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
                Atmos.O2[i] -= g.O2; Atmos.N2[i] -= g.N2; Atmos.CO2[i] -= g.CO2; Atmos.Plasma[i] -= g.Pl;
            }
            Atmos.Activate(i);
            return g;
        }

        void PutToTile(int i, GasMix g)
        {
            if (g.Moles <= 0f) return;
            if (Atmos.IsSpace(i)) return;   // vented to space
            Atmos.AddGas(i, g.O2, g.N2, g.CO2, g.Pl, g.Temp);
        }

        /// <summary>Moles that bring the pressure of a volume from p to target at temperature t.</summary>
        static float MolesFor(float target, float p, float volume, float t) { return Mathf.Max(0f, (target - p) * volume / (AtmosGrid.R * Mathf.Max(2.7f, t))); }

        void TickPipes(float dt)
        {
            if (pipesDirty) BuildPipeNets();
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
                        if (IsSiphon(m))
                        {
                            // Tank outlet: draws the chamber's gas into the pipe.
                            if (a.Pressure >= MaxPipePressure) break;
                            float mol = Mathf.Min(Atmos.Moles(i) * 0.25f, MolesFor(MaxPipePressure, a.Pressure, a.Volume, Atmos.Temp[i]));
                            if (mol > 0.01f) { a.Add(TakeFromTile(i, mol, false)); m.Active = 0.5f; }
                        }
                        else
                        {
                            float tp = Atmos.Pressure(i);
                            if (tp >= m.Target || a.Moles <= 0.01f || a.Pressure <= tp) break;
                            float need = MolesFor(m.Target, tp, AtmosGrid.TileVolume, AtmosGrid.T20C);
                            float give = Mathf.Min(need * 0.6f, a.Moles * 0.05f, 12f);
                            if (give > 0.01f) { PutToTile(i, a.Take(give)); m.Active = 0.5f; }
                        }
                        break;
                    }
                    case "scrubber":
                        if (a == null || !EnvPowered(m.Area) || a.Pressure >= MaxPipePressure) break;
                        if (Atmos.CO2[i] > 0.02f || Atmos.Plasma[i] > 0.02f) { a.Add(TakeFromTile(i, Mathf.Max(Atmos.CO2[i], Atmos.Plasma[i]) * 0.5f + 0.05f, true)); m.Active = 0.5f; }
                        break;
                    case "pump":
                    {
                        if (a == null || b == null || !AreaPowered(m.Area) || a.Moles <= 0.01f) break;
                        if (b.Pressure >= m.Target) break;
                        float mol = Mathf.Min(MolesFor(m.Target, b.Pressure, b.Volume, a.Temp) * 0.5f, a.Moles * 0.3f, 500f * dt);
                        if (mol > 0.01f) { b.Add(a.Take(mol)); m.Active = 0.5f; }
                        break;
                    }
                    case "valve":
                    {
                        if (a == null || b == null) break;
                        float total = a.Moles + b.Moles, vol = a.Volume + b.Volume;
                        if (vol <= 0f) break;
                        float wantA = total * a.Volume / vol;
                        if (a.Moles > wantA) b.Add(a.Take((a.Moles - wantA) * 0.5f)); else a.Add(b.Take((wantA - a.Moles) * 0.5f));
                        break;
                    }
                    case "filter": case "mixer":
                    {
                        if (a == null || b == null || !AreaPowered(m.Area) || a.Moles <= 0.01f || b.Pressure >= MaxPipePressure) break;
                        GasMix chunk = a.Take(Mathf.Min(a.Moles * 0.2f, 300f * dt));
                        if (m.Cls == "filter" && c != null)
                        {
                            GasMix f = new GasMix { Temp = chunk.Temp, Volume = 0f };
                            string g = m.Info.gas ?? "";
                            if (g.Contains("plasma")) { f.Pl = chunk.Pl; chunk.Pl = 0f; }
                            else if (g.Contains("co2") || g.Contains("carbon")) { f.CO2 = chunk.CO2; chunk.CO2 = 0f; }
                            else if (g == "n2" || g.Contains("nitrogen")) { f.N2 = chunk.N2; chunk.N2 = 0f; }
                            else if (g == "o2" || g.Contains("oxygen")) { f.O2 = chunk.O2; chunk.O2 = 0f; }
                            c.Add(f);
                        }
                        b.Add(chunk);
                        m.Active = 0.5f;
                        break;
                    }
                    case "injector":
                        if (a == null || a.Moles <= 0.01f || Atmos.IsBlocked(i)) break;
                        if (!Atmos.IsSpace(i) && Atmos.Pressure(i) > MaxPipePressure) break;
                        PutToTile(i, a.Take(Mathf.Min(a.Moles * 0.1f, 40f * dt)));
                        m.Active = 0.5f;
                        break;
                    case "connector":
                    {
                        Machine can = MachineAtClass(m.Cell, "canister");
                        if (a == null || can == null || can.Gas == null) break;
                        GasMix g = can.Gas;
                        float total = a.Moles + g.Moles, vol = a.Volume + g.Volume;
                        float wantA = total * a.Volume / vol;
                        if (a.Moles > wantA) g.Add(a.Take((a.Moles - wantA) * 0.3f)); else a.Add(g.Take((wantA - a.Moles) * 0.3f));
                        break;
                    }
                    case "miner":
                    {
                        // Gas miners keep their chamber topped up (BM /obj/machinery/atmospherics/miner).
                        if (Atmos.Pressure(i) > 5000f) break;
                        float mol = 60f * dt;
                        string t = m.Info.type ?? "";
                        if (t.Contains("oxygen")) Atmos.AddGas(i, mol, 0f, 0f, 0f, AtmosGrid.T20C);
                        else if (t.Contains("nitrogen") || t.Contains("n2o")) Atmos.AddGas(i, 0f, mol, 0f, 0f, AtmosGrid.T20C);
                        else if (t.Contains("carbon")) Atmos.AddGas(i, 0f, 0f, mol, 0f, AtmosGrid.T20C);
                        else if (t.Contains("toxins") || t.Contains("plasma")) Atmos.AddGas(i, 0f, 0f, 0f, mol, AtmosGrid.T20C);
                        m.Active = 0.5f;
                        break;
                    }
                    case "canister":
                        // An open canister valve releases into the room.
                        if (m.Target > 0f && m.Info.on && m.Gas != null && m.Gas.Moles > 0.01f && Atmos.Pressure(i) < m.Target)
                            PutToTile(i, m.Gas.Take(Mathf.Min(m.Gas.Moles * 0.05f, 20f)));
                        break;
                }
            }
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
            if (net != null && net.Pressure > 500f)
            {
                // Blowback: the pressure throws you off your feet.
                c.Knockdown = Mathf.Max(c.Knockdown, 2f);
                DamageStamina(c, 30f);
                Vector2 away = (c.Position - at).normalized;
                DragTo(c, c.Position + away * 1.2f);
                Sfx("hiss", at);
                Notice("Струя газа из трубы отбрасывает " + c.FirstName + "!", c);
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
            StationTask t = CreateTask(TaskKind.RepairPipe, "engineering", new Int2(p.X, p.Y), null, "снята труба (" + PipeTitle(p) + ")", 2);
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
        public GasMix WasteNet { get { return PipeNet(BusiestNet("scrubber")); } }

        int BusiestNet(string cls)
        {
            Dictionary<int, int> count = new Dictionary<int, int>();
            foreach (Machine m in machinesByClass(cls)) if (m.PipeA >= 0 && !IsSiphon(m)) { int v; count.TryGetValue(m.PipeA, out v); count[m.PipeA] = v + 1; }
            int best = -1, bn = 0;
            foreach (KeyValuePair<int, int> kv in count) if (kv.Value > bn) { bn = kv.Value; best = kv.Key; }
            return best;
        }
    }
}
