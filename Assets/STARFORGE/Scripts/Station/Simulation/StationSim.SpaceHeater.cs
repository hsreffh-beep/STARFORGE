using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The space heater by BM code/game/machinery/spaceheater.dm. It runs on its own power cell (a standard cell, 1000),
    /// not the APC. Every atmos cycle, "auto" heats when the room is more than 1 K under the target and cools when it is
    /// more than 1 K over ("heat" / "cool" only one way); it moves the room by required = |T − target| × heat capacity,
    /// at most heatingPower, setting its tile and the open tiles around to T ± required / heat capacity, and spends
    /// required / efficiency of the cell. Stock parts (micro laser 1, capacitor 1): heatingPower 30000, efficiency 30000,
    /// target 30 °C ± 60 (243.15–363.15 K). A screwdriver opens the hatch; the cell goes in and out with the hatch open.
    /// </summary>
    public partial class StationSim
    {
        public const float HeaterPower = 30000f, HeaterEfficiency = 30000f, HeaterTolerance = 1f, HeaterCell = 1000f;
        public const float HeaterMedian = 273.15f + 30f, HeaterRange = 60f;

        void InitSpaceHeaters()
        {
            foreach (Machine m in machinesByClass("heater"))
            {
                m.On = false;
                m.Target = AtmosGrid.T20C;
                m.Capacity = HeaterCell;
                m.Charge = HeaterCell;
                m.HeaterSet = "auto";
                m.HeaterMode = "standby";
            }
        }

        /// <summary>process_atmos of one heater (every 0.5 s).</summary>
        public void SpaceHeaterCycle(Machine m)
        {
            if (!m.On) return;
            if (m.Broken || m.Capacity <= 0f || m.Charge <= 1f) { m.On = false; m.HeaterMode = "standby"; return; }
            int i = m.X + m.Y * Map.Width;
            if (Atmos.IsBlocked(i) || Atmos.IsSpace(i) || Atmos.Moles(i) <= 0f) { m.HeaterMode = "standby"; return; }
            float t = Atmos.Temp[i];
            string mode = "standby";
            if (m.HeaterSet != "cool" && t < m.Target - HeaterTolerance) mode = "heat";
            else if (m.HeaterSet != "heat" && t > m.Target + HeaterTolerance) mode = "cool";
            m.HeaterMode = mode;
            if (mode == "standby") return;
            float hc = Atmos.HeatCapacity(i);
            float required = Mathf.Min(Mathf.Abs(t - m.Target) * hc, HeaterPower);
            if (required < 1f) return;
            float delta = required / hc * (mode == "cool" ? -1f : 1f);
            float nt = Mathf.Max(2.7f, t + delta);
            Atmos.Temp[i] = nt;
            Atmos.Activate(i);
            foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
            {
                int x = m.X + d.x, y = m.Y + d.y;
                if (!Map.InBounds(x, y)) continue;
                int j = Map.Index(x, y);
                if (Atmos.IsBlocked(j) || Atmos.IsSpace(j) || Atmos.Moles(j) <= 0f) continue;
                Atmos.Temp[j] = nt;   // BM sets every atmos-adjacent turf to env temperature + delta
                Atmos.Activate(j);
            }
            m.Charge = Mathf.Max(0f, m.Charge - required / HeaterEfficiency);
        }

        void TickSpaceHeaters(float dt)
        {
            foreach (Machine m in machinesByClass("heater"))
            {
                m.GenTimer += dt;
                while (m.GenTimer >= 0.5f) { m.GenTimer -= 0.5f; SpaceHeaterCycle(m); }
            }
        }

        public string UseSpaceHeater(CrewMember c, Machine m, out bool window)
        {
            window = false;
            ItemEntity held = c.HeldItem;
            if (held != null && held.Def.tool == "screwdriver")
            {
                m.Opened = !m.Opened;
                Sfx("screwdriver", m.Center);
                if (m.Opened) window = true;
                return m.Opened ? "Вы открываете люк обогревателя." : "Вы закрываете люк обогревателя.";
            }
            if (held != null && held.Def.kind == "cell")
            {
                if (!m.Opened) return "Чтобы вставить батарею, откройте люк отвёрткой!";
                if (m.Capacity > 0f) return "Батарея уже стоит!";
                m.Capacity = HeaterCell;
                m.Charge = Mathf.Min(HeaterCell, held.Charge);
                Destroy(held);
                return "Вы вставляете батарею в обогреватель.";
            }
            window = true;
            return null;
        }

        public string HeaterToggle(Machine m)
        {
            if (!m.On && (m.Capacity <= 0f || m.Charge <= 1f)) return "Батарея пуста или её нет.";
            m.On = !m.On;
            if (!m.On) m.HeaterMode = "standby";
            Sfx("button", m.Center);
            return m.On ? "Обогреватель включён." : "Обогреватель выключен.";
        }

        public string HeaterEjectCell(CrewMember c, Machine m)
        {
            if (!m.Opened) return "Сначала откройте люк отвёрткой.";
            if (m.Capacity <= 0f) return "Батареи нет.";
            ItemEntity cell = SpawnItem("/obj/item/stock_parts/cell", m.Center + new Vector2(0f, -0.6f));
            if (cell != null) { cell.Charge = m.Charge; if (c != null) Give(c, cell); }
            m.Capacity = 0f;
            m.Charge = 0f;
            m.On = false;
            m.HeaterMode = "standby";
            return "Вы вынимаете батарею.";
        }
    }
}
