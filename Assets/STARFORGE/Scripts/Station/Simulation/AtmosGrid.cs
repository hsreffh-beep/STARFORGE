using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Tile atmospherics ported from BlueMoon (code/modules/atmospherics): LINDA turf sharing with archived values
    /// (gas_mixture share(): every pair once per cycle, delta / (adjacent + 1), heat carried by the moved moles, then
    /// conduction at OPEN_HEAT_TRANSFER_COEFFICIENT 0.4), vacuum with HEAT_CAPACITY_VACUUM 7000, per-gas specific
    /// heats (auxgm gas_types), the auxmos generic fire reaction (oxidisers above their oxidation temperature, fuels
    /// above their fire temperature, enthalpies, products) and LINDA_fire hotspots (a burning volume that grows with
    /// FIRE_GROWTH_RATE, takes the whole tile past 95 %, and radiates to neighbours past 150 °C). One Process() is one
    /// SSair cycle (0.5 s in BM). Space is an immutable vacuum at TCMB.
    /// </summary>
    public class AtmosGrid
    {
        public const float TileVolume = 2500f;           // CELL_VOLUME
        public const float R = 8.31f;                    // R_IDEAL_GAS_EQUATION
        public const float T20C = 293.15f, T0C = 273.15f, TCMB = 2.7f;
        public const float StandardO2 = 21.78f, StandardN2 = 82.36f;   // OPENTURF_DEFAULT_ATMOS
        const float MinMolesDelta = 0.104f;              // MINIMUM_MOLES_DELTA_TO_MOVE (MOLES_CELLSTANDARD * 0.001)
        const float MinTempToMove = T20C + 100f;         // MINIMUM_TEMPERATURE_TO_MOVE
        const float MinTempDeltaConsider = 0.5f;         // MINIMUM_TEMPERATURE_DELTA_TO_CONSIDER
        const float MinTempDeltaSuspend = 4f;            // MINIMUM_TEMPERATURE_DELTA_TO_SUSPEND
        const float MinHeatCapacity = 0.0003f;           // MINIMUM_HEAT_CAPACITY
        const float OpenHeatTransfer = 0.4f;             // OPEN_HEAT_TRANSFER_COEFFICIENT
        const float VacuumHeatCapacity = 7000f;          // HEAT_CAPACITY_VACUUM
        public const float FireMinTempToExist = T0C + 100f, FireMinTempToSpread = T0C + 150f;
        const float FireSpreadRadiosity = 0.85f, FireGrowthRate = 40000f;
        const float PlasmaMinBurnTemp = T0C + 100f;
        const float SuperSaturation = 96f;

        public const int GO2 = 0, GN2 = 1, GCO2 = 2, GPlasma = 3, GN2O = 4, GH2O = 5, GTrit = 6, GasCount = 7;
        public static readonly string[] GasNames = { "O₂", "N₂", "CO₂", "плазма", "N₂O", "пар", "тритий" };
        static readonly float[] SpecificHeat = { 20f, 20f, 30f, 200f, 40f, 40f, 10f };
        // auxgm fire data: oxidation temperature / rate (0 = not an oxidiser), fire temperature / burn rate / enthalpy (0 = not a fuel)
        static readonly float[] OxidationTemp = { T0C - 100f, 0f, 0f, 0f, FireMinTempToExist + 100f, 0f, 0f };
        static readonly float[] OxidationRate = { 1f, 0f, 0f, 0f, 0.5f, 0f, 0f };
        static readonly float[] FireTemp = { 0f, 0f, 0f, FireMinTempToExist, 0f, 0f, FireMinTempToExist - 50f };
        static readonly float[] BurnRate = { 1f, 1f, 1f, 1.4f, 1f, 1f, 2f };
        static readonly float[] Enthalpy = { 0f, 0f, -393500f, 3000000f, 81600f, -241800f, 300000f };

        public readonly int Width, Height;
        public readonly float[][] Gas = new float[GasCount][];
        public readonly float[] O2, N2, CO2, Plasma, N2O, H2O, Trit, Temp;
        public readonly float[] Fire;            // hotspot volume in litres (> 0 while it burns)
        public readonly float[] FireTemp_;       // hotspot temperature
        public readonly float[] PressureDiff;    // space wind: strongest outflow this cycle (kPa) and its direction
        public readonly byte[] PressureDir;      // 0 +x, 1 -x, 2 +y, 3 -y
        public readonly int[] PressureCycle;     // the cycle that set PressureDiff: BM resets high_pressure_delta every cycle
        public int Cycle { get { return cycle; } }
        readonly float[][] arch = new float[GasCount][];
        readonly float[] archT;
        readonly int[] archCycle, doneCycle;
        readonly float[] lastShare;
        readonly bool[] blocked, space, active;
        readonly List<int> activeList = new List<int>(), next = new List<int>();
        readonly List<int> hotspots = new List<int>();
        int cycle;
        public System.Func<int, int, bool> EdgeBlocked;   // directional windows between two neighbouring tiles
        public int ActiveCount { get { return activeList.Count; } }
        public int FireCount;

        public AtmosGrid(int width, int height)
        {
            Width = width;
            Height = height;
            int n = width * height;
            for (int g = 0; g < GasCount; g++) { Gas[g] = new float[n]; arch[g] = new float[n]; }
            O2 = Gas[GO2]; N2 = Gas[GN2]; CO2 = Gas[GCO2]; Plasma = Gas[GPlasma]; N2O = Gas[GN2O]; H2O = Gas[GH2O]; Trit = Gas[GTrit];
            Temp = new float[n]; archT = new float[n];
            Fire = new float[n]; FireTemp_ = new float[n];
            PressureDiff = new float[n]; PressureDir = new byte[n]; PressureCycle = new int[n];
            archCycle = new int[n]; doneCycle = new int[n]; lastShare = new float[n];
            blocked = new bool[n]; space = new bool[n]; active = new bool[n];
        }

        public void InitTile(int i, bool isSpace, bool isBlocked)
        {
            space[i] = isSpace;
            blocked[i] = isBlocked;
            for (int g = 0; g < GasCount; g++) Gas[g][i] = 0f;
            if (isSpace || isBlocked) { Temp[i] = isSpace ? TCMB : T20C; return; }
            O2[i] = StandardO2;
            N2[i] = StandardN2;
            Temp[i] = T20C;
        }

        public bool IsSpace(int i) { return space[i]; }
        public bool IsBlocked(int i) { return blocked[i]; }
        public bool IsActive(int i) { return active[i]; }

        /// <summary>Tiles flagged active that are not queued: they would never be processed again (must be 0).</summary>
        public int StuckCount()
        {
            HashSet<int> queued = new HashSet<int>(activeList);
            int n = 0;
            for (int i = 0; i < active.Length; i++) if (active[i] && !queued.Contains(i)) n++;
            return n;
        }

        public float Moles(int i)
        {
            float m = 0f;
            for (int g = 0; g < GasCount; g++) m += Gas[g][i];
            return m;
        }

        /// <summary>Joules per kelvin; an empty tile counts as the vacuum (gas_mixture/turf heat_capacity).</summary>
        public float HeatCapacity(int i)
        {
            float c = 0f;
            for (int g = 0; g < GasCount; g++) c += Gas[g][i] * SpecificHeat[g];
            return c > 0f ? c : VacuumHeatCapacity;
        }

        float ArchHeatCapacity(int i)
        {
            float c = 0f;
            for (int g = 0; g < GasCount; g++) c += arch[g][i] * SpecificHeat[g];
            return c > 0f ? c : VacuumHeatCapacity;
        }

        /// <summary>Pressure in kPa: PV = nRT over the 2500 L tile.</summary>
        public float Pressure(int i)
        {
            if (space[i]) return 0f;
            return Moles(i) * R * Temp[i] / TileVolume;
        }

        public float PartialO2(int i)
        {
            float m = Moles(i);
            return m > 0f ? Pressure(i) * O2[i] / m : 0f;
        }

        public float Partial(int i, int g)
        {
            float m = Moles(i);
            return m > 0f ? Pressure(i) * Gas[g][i] / m : 0f;
        }

        public void Activate(int i)
        {
            if (i < 0 || i >= active.Length || active[i] || blocked[i] || space[i]) return;
            active[i] = true;
            activeList.Add(i);
        }

        public void ActivateAround(int i)
        {
            Activate(i);
            int x = i % Width, y = i / Width;
            if (x > 0) Activate(i - 1);
            if (x < Width - 1) Activate(i + 1);
            if (y > 0) Activate(i - Width);
            if (y < Height - 1) Activate(i + Width);
        }

        /// <summary>A wall, window or door changed: the tile may now connect or separate rooms.</summary>
        public void SetBlocked(int i, bool b)
        {
            if (blocked[i] == b) return;
            blocked[i] = b;
            if (!b && !space[i] && Moles(i) <= 0f) Temp[i] = T20C;
            if (b) Fire[i] = 0f;
            ActivateAround(i);
        }

        /// <summary>A network client's mirror: the host says which tiles are space or walled off.</summary>
        public void MirrorFlags(int i, bool isSpace, bool isBlocked) { space[i] = isSpace; blocked[i] = isBlocked; }

        /// <summary>Turns a tile into open space (hull breach).</summary>
        public void Breach(int i)
        {
            space[i] = true;
            blocked[i] = false;
            for (int g = 0; g < GasCount; g++) Gas[g][i] = 0f;
            Temp[i] = TCMB;
            Fire[i] = 0f;
            ActivateAround(i);
        }

        /// <summary>Closes a breach again (patched wall or floor): an empty tile until the air flows back in.</summary>
        public void Seal(int i, bool asWall)
        {
            space[i] = false;
            blocked[i] = asWall;
            for (int g = 0; g < GasCount; g++) Gas[g][i] = 0f;
            Temp[i] = T20C;
            ActivateAround(i);
        }

        public void AddGas(int i, float o2, float n2, float co2, float plasma, float temp)
        {
            AddMoles(i, GO2, o2, temp); AddMoles(i, GN2, n2, temp); AddMoles(i, GCO2, co2, temp); AddMoles(i, GPlasma, plasma, temp);
        }

        /// <summary>BM merge(): heat follows the heat capacities of what was there and what arrives.</summary>
        public void AddMoles(int i, int g, float moles, float temp)
        {
            if (blocked[i] || space[i] || moles == 0f) return;
            if (moles > 0f)
            {
                float hc = 0f;
                for (int k = 0; k < GasCount; k++) hc += Gas[k][i] * SpecificHeat[k];
                float add = moles * SpecificHeat[g];
                if (hc + add > 0f) Temp[i] = (Temp[i] * hc + temp * add) / (hc + add);
            }
            Gas[g][i] = Mathf.Max(0f, Gas[g][i] + moles);
            Activate(i);
        }

        /// <summary>Heat (or cool) a tile's air by an amount of energy in joules.</summary>
        public void AddHeat(int i, float joules)
        {
            if (blocked[i] || space[i]) return;
            Temp[i] = Mathf.Max(TCMB, Temp[i] + joules / HeatCapacity(i));
            Activate(i);
        }

        /// <summary>A spark, a welder, a lit match (BM hotspot_expose): starts a hotspot where there is fuel and oxidiser.</summary>
        public void Ignite(int i, float temperature) { HotspotExpose(i, temperature, 125f); }

        public void HotspotExpose(int i, float temperature, float volume)
        {
            if (i < 0 || i >= blocked.Length || blocked[i] || space[i]) return;
            if (OxidationPower(i, temperature) < 0.5f) return;
            bool fuel = Plasma[i] > 0.5f || Trit[i] > 0.5f;
            if (Fire[i] > 0f)
            {
                if (fuel) { FireTemp_[i] = Mathf.Max(FireTemp_[i], temperature); Fire[i] = Mathf.Max(Fire[i], volume); }
                return;
            }
            if (temperature > PlasmaMinBurnTemp && fuel)
            {
                Fire[i] = volume * 25f;
                FireTemp_[i] = temperature;
                hotspots.Add(i);
                Activate(i);
            }
        }

        float OxidationPower(int i, float temperature)
        {
            float p = 0f;
            for (int g = 0; g < GasCount; g++)
                if (OxidationRate[g] > 0f && temperature > OxidationTemp[g]) p += Gas[g][i] * OxidationRate[g] * (1f - OxidationTemp[g] / temperature);
            return p;
        }

        // ------------------------------------------------------------ the cycle

        void Archive(int i)
        {
            if (archCycle[i] == cycle) return;
            archCycle[i] = cycle;
            for (int g = 0; g < GasCount; g++) arch[g][i] = Gas[g][i];
            archT[i] = Temp[i];
        }

        bool Open(int i, int j)
        {
            if (blocked[j]) return false;
            return EdgeBlocked == null || !EdgeBlocked(i, j);
        }

        /// <summary>One SSair cycle: share air between neighbours, burn, run the hotspots.</summary>
        public void Process()
        {
            cycle++;
            next.Clear();
            FireCount = 0;
            int[] nb = new int[4];
            for (int k = 0; k < activeList.Count; k++)
            {
                int i = activeList[k];
                active[i] = false;
                if (blocked[i] || space[i]) continue;
                Archive(i);
                int x = i % Width, y = i / Width, adj = 0;
                if (x < Width - 1 && Open(i, i + 1)) nb[adj++] = i + 1;
                if (x > 0 && Open(i, i - 1)) nb[adj++] = i - 1;
                if (y < Height - 1 && Open(i, i + Width)) nb[adj++] = i + Width;
                if (y > 0 && Open(i, i - Width)) nb[adj++] = i - Width;
                bool keep = false;
                PressureDiff[i] = 0f;
                for (int n = 0; n < adj; n++)
                {
                    int j = nb[n];
                    if (doneCycle[j] == cycle) continue;   // that pair was shared from the other side
                    float diff;
                    if (space[j]) diff = ShareWithSpace(i, adj);
                    else
                    {
                        Archive(j);
                        diff = Share(i, j, adj);
                        if (lastShare[i] > MinMolesDelta || Mathf.Abs(archT[i] - archT[j]) > MinTempDeltaSuspend) { if (!active[j]) next.Add(j); keep = true; }
                    }
                    if (space[j] && lastShare[i] > 0.01f) keep = true;
                    // Space wind: remember the strongest push out of each tile (consider_pressure_difference).
                    byte dir = (byte)(j == i + 1 ? 0 : j == i - 1 ? 1 : j == i + Width ? 2 : 3);
                    if (diff > PressureDiff[i]) { PressureDiff[i] = diff; PressureDir[i] = dir; PressureCycle[i] = cycle; }
                    else if (!space[j] && -diff > 0f && (PressureCycle[j] != cycle || -diff > PressureDiff[j])) { PressureDiff[j] = -diff; PressureDir[j] = (byte)(dir ^ 1); PressureCycle[j] = cycle; }
                }
                doneCycle[i] = cycle;
                if (React(i)) keep = true;
                if (keep) next.Add(i);
            }
            // Tiles the fires set going after the sweep (HotspotExpose → Activate on a neighbour) are in the list but
            // were not processed: carry them over. Clearing them while their flag stays set froze them for good —
            // a burnt tile kept its 25 000 K and its pressure forever and nothing could wake it again.
            int swept = activeList.Count;
            ProcessHotspots();
            for (int k = swept; k < activeList.Count; k++) { active[activeList[k]] = false; next.Add(activeList[k]); }
            activeList.Clear();
            foreach (int i in next) Activate(i);
            foreach (int i in hotspots) Activate(i);
        }

        /// <summary>The air pushing out of a tile right now (BM pressure_difference / pressure_direction): only what actually
        /// flowed in the last cycle; a tile that went to sleep has no wind, whatever its neighbours hold.</summary>
        public float FreshPressureDiff(int i, out int dir)
        {
            dir = PressureDir[i];
            if (blocked[i] || PressureCycle[i] <= 0 || cycle - PressureCycle[i] > 1 || PressureDiff[i] <= 0f) return 0f;
            int destination = i + (dir == 0 ? 1 : dir == 1 ? -1 : dir == 2 ? Width : -Width);
            return Open(i, destination) ? PressureDiff[i] : 0f;
        }

        /// <summary>BM gas_mixture share(): returns the pressure difference that drives space wind.</summary>
        float Share(int i, int j, int adj)
        {
            float tDelta = archT[i] - archT[j], absT = Mathf.Abs(tDelta);
            float oldHcI = 0f, oldHcJ = 0f;
            if (absT > MinTempDeltaConsider) { oldHcI = HeatCapacity(i); oldHcJ = HeatCapacity(j); }
            float hcIJ = 0f, hcJI = 0f, moved = 0f, absMoved = 0f;
            for (int g = 0; g < GasCount; g++)
            {
                float delta = (arch[g][i] - arch[g][j]) / (adj + 1);
                if (delta == 0f) continue;
                if (absT > MinTempDeltaConsider)
                {
                    float ghc = delta * SpecificHeat[g];
                    if (delta > 0f) hcIJ += ghc; else hcJI -= ghc;
                }
                Gas[g][i] -= delta;
                Gas[g][j] += delta;
                if (Gas[g][i] < 1e-6f) Gas[g][i] = 0f;
                if (Gas[g][j] < 1e-6f) Gas[g][j] = 0f;
                moved += delta;
                absMoved += Mathf.Abs(delta);
            }
            lastShare[i] = absMoved;
            if (absT > MinTempDeltaConsider)
            {
                float newHcI = oldHcI + hcJI - hcIJ, newHcJ = oldHcJ + hcIJ - hcJI;
                if (newHcI > MinHeatCapacity) Temp[i] = (oldHcI * Temp[i] - hcIJ * archT[i] + hcJI * archT[j]) / newHcI;
                if (newHcJ > MinHeatCapacity)
                {
                    Temp[j] = (oldHcJ * Temp[j] - hcJI * archT[j] + hcIJ * archT[i]) / newHcJ;
                    if (Mathf.Abs(oldHcJ) > MinHeatCapacity && Mathf.Abs(newHcJ / oldHcJ - 1f) < 0.1f) TemperatureShare(i, j, OpenHeatTransfer);
                }
                Temp[i] = Mathf.Max(TCMB, Temp[i]);
                Temp[j] = Mathf.Max(TCMB, Temp[j]);
            }
            if (tDelta > MinTempToMove || Mathf.Abs(moved) > MinMolesDelta)
            {
                float our = Moles(i), their = Moles(j);
                return (archT[i] * (our + moved) - archT[j] * (their - moved)) * R / TileVolume;
            }
            return 0f;
        }

        /// <summary>Sharing with space: an immutable vacuum at TCMB with the vacuum heat capacity.</summary>
        float ShareWithSpace(int i, int adj)
        {
            float before = Moles(i), absMoved = 0f, hcOut = 0f;
            float oldHc = HeatCapacity(i);
            for (int g = 0; g < GasCount; g++)
            {
                float delta = arch[g][i] / (adj + 1);
                if (delta <= 0f) continue;
                hcOut += delta * SpecificHeat[g];
                Gas[g][i] -= delta;
                if (Gas[g][i] < 1e-6f) Gas[g][i] = 0f;
                absMoved += delta;
            }
            lastShare[i] = Mathf.Max(lastShare[i], absMoved);
            float tDelta = archT[i] - TCMB;
            if (tDelta > MinTempDeltaConsider)
            {
                float newHc = oldHc - hcOut;
                if (newHc > MinHeatCapacity) Temp[i] = (oldHc * Temp[i] - hcOut * archT[i]) / newHc;
                // conduction into the cold vacuum
                float hcSelf = ArchHeatCapacity(i);
                float heat = OpenHeatTransfer * tDelta * (hcSelf * VacuumHeatCapacity / (hcSelf + VacuumHeatCapacity));
                Temp[i] = Mathf.Max(TCMB, Temp[i] - heat / Mathf.Max(MinHeatCapacity, HeatCapacity(i)));
            }
            return absMoved > MinMolesDelta ? archT[i] * before * R / TileVolume : 0f;
        }

        /// <summary>BM temperature_share(): conduction between two mixtures from their archived state.</summary>
        void TemperatureShare(int i, int j, float coefficient)
        {
            float d = archT[i] - archT[j];
            if (Mathf.Abs(d) <= MinTempDeltaConsider) return;
            float hcI = ArchHeatCapacity(i), hcJ = ArchHeatCapacity(j);
            if (hcI <= MinHeatCapacity || hcJ <= MinHeatCapacity) return;
            float heat = coefficient * d * (hcI * hcJ / (hcI + hcJ));
            // BM temperature_share: from the current temperatures. Starting the sharer from its archived one threw away
            // what the gas exchange had just done to it and made heat from nothing (sealed fires ran up to 40 000 °C)
            Temp[i] = Mathf.Max(Temp[i] - heat / hcI, TCMB);
            Temp[j] = Mathf.Max(Temp[j] + heat / hcJ, TCMB);
        }

        // ------------------------------------------------------------ combustion (auxmos generic fire)

        readonly float[] mix = new float[GasCount];
        static readonly float[] scratchOx = new float[GasCount], scratchFuel = new float[GasCount];

        /// <summary>
        /// Generic fire on a gas mix in place: oxidisers above their oxidation temperature give oxidation power
        /// scaled by (1 - T_ox / T), fuels above their fire temperature burn (moles / burn rate) scaled by (1 - T_fire / T);
        /// the side in excess is cut down to the other, products and enthalpy follow. Returns BM's "fire" result.
        /// </summary>
        static float Combust(float[] g, ref float temperature)
        {
            if (temperature < FireMinTempToExist - 50f) return 0f;
            float oxPower = 0f, totalFuel = 0f;
            float[] ox = scratchOx, fuel = scratchFuel;
            for (int k = 0; k < GasCount; k++) { ox[k] = 0f; fuel[k] = 0f; }
            for (int k = 0; k < GasCount; k++)
            {
                if (g[k] <= 0f) continue;
                if (OxidationRate[k] > 0f && temperature > OxidationTemp[k])
                {
                    ox[k] = g[k] * (1f - OxidationTemp[k] / temperature);
                    oxPower += ox[k] * OxidationRate[k];
                }
                else if (FireTemp[k] > 0f && temperature > FireTemp[k])
                {
                    fuel[k] = g[k] / BurnRate[k] * (1f - FireTemp[k] / temperature);
                    totalFuel += fuel[k];
                }
            }
            if (oxPower <= 0f || totalFuel <= 0f) return 0f;
            float ratio = oxPower / totalFuel;
            for (int k = 0; k < GasCount; k++) { if (ratio > 1f) ox[k] /= ratio; else fuel[k] *= ratio; }
            float hcBefore = 0f;
            for (int k = 0; k < GasCount; k++) hcBefore += g[k] * SpecificHeat[k];
            float energy = hcBefore * temperature;
            bool superSat = g[GPlasma] > 0f && g[GO2] / g[GPlasma] > SuperSaturation;
            for (int k = 0; k < GasCount; k++)
            {
                float amt = ox[k] + fuel[k];
                if (amt <= 0f) continue;
                g[k] = Mathf.Max(0f, g[k] - amt);
                energy += amt * Enthalpy[k];
                if (fuel[k] <= 0f) { if (k == GN2O) g[GN2] += amt; continue; }   // N2O leaves nitrogen
                if (k == GPlasma) { if (superSat) g[GTrit] += amt; else g[GCO2] += amt; }
                else if (k == GTrit) g[GH2O] += amt;
            }
            float hcAfter = 0f;
            for (int k = 0; k < GasCount; k++) hcAfter += g[k] * SpecificHeat[k];
            if (hcAfter > MinHeatCapacity) temperature = Mathf.Max(TCMB, energy / hcAfter);
            return Mathf.Min(totalFuel, oxPower) * 2f;
        }

        /// <summary>air_contents.react() on a gas mix outside the grid (a tank): one round of the same combustion.</summary>
        public static float CombustMix(GasMix m)
        {
            float[] g = { m.O2, m.N2, m.CO2, m.Pl, m.N2O, m.H2O, m.Trit };
            float t = m.Temp;
            float fire = Combust(g, ref t);
            if (fire <= 0f) return 0f;
            m.O2 = g[GO2]; m.N2 = g[GN2]; m.CO2 = g[GCO2]; m.Pl = g[GPlasma]; m.N2O = g[GN2O]; m.H2O = g[GH2O]; m.Trit = g[GTrit];
            m.Temp = t;
            return fire;
        }

        /// <summary>The whole tile reacts (process_cell → air.react): fires need it hot enough already.</summary>
        bool React(int i)
        {
            if (Temp[i] < FireMinTempToExist - 50f) return false;
            for (int g = 0; g < GasCount; g++) mix[g] = Gas[g][i];
            float t = Temp[i];
            float fire = Combust(mix, ref t);
            if (fire <= 0f) return false;
            for (int g = 0; g < GasCount; g++) Gas[g][i] = mix[g];
            Temp[i] = t;
            if (t > FireMinTempToExist) HotspotExpose(i, t, TileVolume);
            return true;
        }

        /// <summary>LINDA_fire hotspot/process + perform_exposure for every burning tile.</summary>
        void ProcessHotspots()
        {
            for (int h = hotspots.Count - 1; h >= 0; h--)
            {
                int i = hotspots[h];
                bool fuel = Plasma[i] > 0.5f || Trit[i] > 0.5f;
                if (blocked[i] || space[i] || Fire[i] <= 1f || FireTemp_[i] < FireMinTempToExist || !fuel || OxidationPower(i, Mathf.Max(Temp[i], FireTemp_[i])) < 0.5f)
                {
                    Fire[i] = 0f;
                    hotspots.RemoveAt(h);
                    continue;
                }
                bool bypassing = Fire[i] > TileVolume * 0.95f;
                float result;
                if (bypassing)
                {
                    if (FireTemp_[i] > Temp[i]) Temp[i] = FireTemp_[i];
                    for (int g = 0; g < GasCount; g++) mix[g] = Gas[g][i];
                    float t = Temp[i];
                    result = Combust(mix, ref t);
                    for (int g = 0; g < GasCount; g++) Gas[g][i] = mix[g];
                    Temp[i] = t;
                    Fire[i] = result * FireGrowthRate;
                    FireTemp_[i] = Temp[i];
                    // radiated heat sets the neighbours alight
                    if (Temp[i] > FireMinTempToSpread)
                    {
                        float rad = Temp[i] * FireSpreadRadiosity;
                        int x = i % Width, y = i / Width;
                        if (x < Width - 1 && Open(i, i + 1) && Fire[i + 1] <= 0f) HotspotExpose(i + 1, rad, TileVolume / 4f);
                        if (x > 0 && Open(i, i - 1) && Fire[i - 1] <= 0f) HotspotExpose(i - 1, rad, TileVolume / 4f);
                        if (y < Height - 1 && Open(i, i + Width) && Fire[i + Width] <= 0f) HotspotExpose(i + Width, rad, TileVolume / 4f);
                        if (y > 0 && Open(i, i - Width) && Fire[i - Width] <= 0f) HotspotExpose(i - Width, rad, TileVolume / 4f);
                    }
                }
                else
                {
                    // A small fire: only the burning volume reacts, then mixes back into the tile.
                    float ratio = Mathf.Clamp01(Fire[i] / TileVolume);
                    float hcTile = 0f;
                    for (int g = 0; g < GasCount; g++) { mix[g] = Gas[g][i] * ratio; Gas[g][i] -= mix[g]; }
                    for (int g = 0; g < GasCount; g++) hcTile += Gas[g][i] * SpecificHeat[g];
                    float t = Mathf.Max(Temp[i], FireTemp_[i]);
                    result = Combust(mix, ref t);
                    FireTemp_[i] = t;
                    Fire[i] = result * FireGrowthRate;
                    float hcMix = 0f;
                    for (int g = 0; g < GasCount; g++) { hcMix += mix[g] * SpecificHeat[g]; Gas[g][i] += mix[g]; }
                    if (hcTile + hcMix > 0f) Temp[i] = (Temp[i] * hcTile + t * hcMix) / (hcTile + hcMix);
                }
                if (Fire[i] > 0f) FireCount++;
                else hotspots.RemoveAt(h);
            }
        }

        /// <summary>Puts out the fire on a tile (extinguisher foam, water): the hotspot goes, the air cools.</summary>
        public void Extinguish(int i, float cooling)
        {
            Fire[i] = 0f;
            int h = hotspots.IndexOf(i);
            if (h >= 0) hotspots.RemoveAt(h);
            if (!blocked[i] && !space[i]) Temp[i] = Mathf.Max(T20C, Temp[i] - cooling);
        }
    }
}
