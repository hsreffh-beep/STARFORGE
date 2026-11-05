using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Thermomachines (BM unary_devices/thermomachine.dm) and the P.A.C.M.A.N. portable generators (BM power/port_gen.dm).
    /// A thermomachine mixes its own heat capacity at the target temperature into the pipe gas every atmos cycle; with
    /// stock parts (2 matter bins, 2 micro lasers) that is 5000 J/K, a freezer reaching 73.15 K and a heater 573.15 K. It
    /// draws heat_capacity × ΔT / 10 W while it changes the gas by more than a kelvin. The PACMAN burns plasma sheets:
    /// power_output / time_per_sheet of a sheet per 2 s cycle, 10 kW × output, its heat creeping between 56 + 10·output and
    /// 76 + 10·output; above 300 it blows up (only past output 4, which an emag allows in BM).
    /// </summary>
    public partial class StationSim
    {
        public const float ThermoHeatCapacity = 5000f;          // 5000 * (matter bin ratings 2 - 1)^2
        public const float FreezerMin = 273.15f - (170f + 2f * 15f), HeaterMax = 293.15f + 140f * 2f;
        public const int PacmanMaxSheets = 50, PacmanTimePerSheet = 260, PacmanConsumption = 1;
        public const float PacmanPowerGen = 10000f, PacmanCycle = 2f;
        public const string PlasmaSheet = "/obj/item/stack/sheet/mineral/plasma";
        float[] areaExtra;

        public static bool IsFreezer(Machine m) { return m.Type != null && m.Type.Contains("/freezer"); }

        void InitThermo()
        {
            areaExtra = new float[Map.File.areas.Length];
            foreach (Machine m in machinesByClass("thermo"))
            {
                m.HeatCap = ThermoHeatCapacity;
                if (IsFreezer(m)) { m.TMin = FreezerMin; m.TMax = AtmosGrid.T20C; }
                else { m.TMin = AtmosGrid.T20C; m.TMax = HeaterMax; }
                m.Target = AtmosGrid.T20C;
                // freezer/on/Initialize: a mapped running freezer starts at its minimum
                if (IsFreezer(m) && m.Type.Contains("/on")) m.Target = m.Type.Contains("coldroom") ? 273.15f - 80f : m.TMin;
            }
            foreach (Machine g in machinesByClass("generator")) { g.PowerOutput = 1; g.On = false; }
        }

        /// <summary>process_atmos: one atmos cycle of a running thermomachine on its pipe net.</summary>
        public void ThermoCycle(Machine m, GasMix air)
        {
            m.Draw = 0f;
            if (air == null) return;
            float airHc = air.HeatCapacity, combined = m.HeatCap + airHc, old = air.Temp;
            if (combined > 0f) air.Temp = (m.HeatCap * m.Target + airHc * air.Temp) / combined;
            float delta = Mathf.Abs(old - air.Temp);
            if (delta > 1f) { m.Draw = m.HeatCap * delta / 10f / 1000f; m.Active = 0.5f; }   // kW
        }

        public string SetThermoTarget(Machine m, float k)
        {
            m.Target = Mathf.Clamp(Mathf.Round(k * 100f) / 100f, m.TMin, m.TMax);
            return "Термостат: " + m.Target.ToString("0.##") + " K (" + (m.Target - 273.15f).ToString("0.#") + " °C).";
        }

        /// <summary>APC demand with what running machines draw now (thermomachines).</summary>
        float AreaExtraLoad(int area)
        {
            return areaExtra != null && area >= 0 && area < areaExtra.Length ? areaExtra[area] : 0f;
        }

        void SumAreaExtra()
        {
            if (areaExtra == null) return;
            System.Array.Clear(areaExtra, 0, areaExtra.Length);
            foreach (Machine m in machinesByClass("thermo"))
                if (m.On && !m.Broken && Powered(m) && m.Area >= 0 && m.Area < areaExtra.Length) areaExtra[m.Area] += m.Draw;
            foreach (Machine m in machinesByClass("compressor"))   // the turbine starter: 2800 W while it runs
                if (m.On && !m.Broken && m.Area >= 0 && m.Area < areaExtra.Length) areaExtra[m.Area] += m.Draw;
        }

        // ------------------------------------------------------------ P.A.C.M.A.N.

        /// <summary>HasFuel: enough for one cycle at this output.</summary>
        public static bool PacmanHasFuel(Machine g) { return g.Sheets >= 1f / ((float)PacmanTimePerSheet / g.PowerOutput) - g.SheetLeft; }

        public float PacmanPower(Machine g) { return PacmanPowerGen * g.PowerOutput; }   // W

        public string PacmanToggle(Machine g)
        {
            if (g.On) { g.On = false; return "Генератор остановлен."; }
            if (!PacmanHasFuel(g)) return "Нет топлива: загрузите листы плазмы.";
            g.On = true;
            g.GenTimer = 0f;
            Sfx("sparks", g.Center);
            return "Генератор запущен: " + (PacmanPower(g) / 1000f).ToString("0") + " кВт.";
        }

        public string PacmanFuel(CrewMember c, Machine g, ItemEntity stack)
        {
            if (stack == null || stack.Def.type != PlasmaSheet) return "Сюда идут только листы плазмы.";
            int n = Mathf.Min(PacmanMaxSheets - g.Sheets, stack.Amount);
            if (n < 1) return g.Name + " полон!";
            g.Sheets += n;
            UseStack(c, stack, n);
            return "Вы загружаете " + n + " " + Plural(n, "лист", "листа", "листов") + " плазмы (" + g.Sheets + "/" + PacmanMaxSheets + ").";
        }

        public string PacmanEject(Machine g)
        {
            if (g.On) return "Сначала остановите генератор.";
            if (g.Sheets <= 0) return "Топлива нет.";
            ItemEntity e = SpawnItem(PlasmaSheet, g.Center + new Vector2(0f, -0.6f));
            if (e != null) e.Amount = g.Sheets;
            int n = g.Sheets;
            g.Sheets = 0;
            return "Выгружено " + n + " " + Plural(n, "лист", "листа", "листов") + " плазмы.";
        }

        public string PacmanPowerLevel(Machine g, int delta)
        {
            g.PowerOutput = Mathf.Clamp(g.PowerOutput + delta, 1, 4);
            return "Мощность: " + g.PowerOutput + " (" + (PacmanPower(g) / 1000f).ToString("0") + " кВт).";
        }

        /// <summary>process(): fuel, heat, and the power it puts into its net (kW in our nets).</summary>
        void TickGenerators(float dt)
        {
            foreach (Machine g in machinesByClass("generator"))
            {
                if (g.On && g.Net >= 0 && g.Net < Nets.Count) Nets[g.Net].Generation += PacmanPower(g) / 1000f;
                g.GenTimer += dt;
                while (g.GenTimer >= PacmanCycle)
                {
                    g.GenTimer -= PacmanCycle;
                    PacmanCycleOnce(g);
                    if (!Machines.Contains(g)) break;
                }
            }
        }

        public void PacmanCycleOnce(Machine g)
        {
            if (!g.On) { g.Heat = Mathf.Max(g.Heat - 2f, 0f); return; }   // handleInactive
            if (!PacmanHasFuel(g)) { g.On = false; return; }
            g.Active = PacmanCycle;
            // UseFuel
            float needed = 1f / ((float)PacmanTimePerSheet * PacmanConsumption / g.PowerOutput);
            float temp = Mathf.Min(needed, g.SheetLeft);
            needed -= temp;
            g.SheetLeft -= temp;
            g.Sheets -= Mathf.RoundToInt(needed);
            needed -= Mathf.Round(needed);
            if (g.SheetLeft <= 0f && g.Sheets > 0)
            {
                g.SheetLeft = 1f - needed;
                g.Sheets--;
            }
            float lower = 56f + g.PowerOutput * 10f, upper = 76f + g.PowerOutput * 10f, bias = 0f;
            if (g.PowerOutput > 4) { upper = 400f; bias = g.PowerOutput - PacmanConsumption * (4 - PacmanConsumption); }
            if (g.Heat < lower) g.Heat += 4 - PacmanConsumption;
            else
            {
                g.Heat += RandInt(rng, -7, 7) + bias;
                g.Heat = Mathf.Clamp(g.Heat, lower, upper);
            }
            if (g.Heat > 300f)
            {
                g.On = false;
                g.Broken = true;
                Explosion(g.Center, 5, 2f, true, null);
            }
        }
    }
}
