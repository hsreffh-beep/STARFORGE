using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class TankDef { public string type; public float volume = 70f; public TankGasDef gas = new TankGasDef(); }
    [Serializable] public class TankGasDef { public float o2, n2, pl, n2o, co2; }   // atmospheres at 20 °C (populate_gas)

    /// <summary>
    /// Gas tanks of BM (items/tanks/tanks.dm, tank_types.dm, devices/transfer_valve.dm):
    ///  • a tank holds air_contents of its volume (70 L, emergency tanks 3–12), filled at start by populate_gas()
    ///    (Tools/import_gear.py → gear.json tanks); a canister fills a tank held against it up to its release pressure;
    ///  • every 2 s (process) the tank's gas reacts once and check_status() runs: over TANK_FRAGMENT_PRESSURE (40 atm) it
    ///    reacts TANK_POST_FRAGMENT_REACTIONS (5) more times and blows: range = (p − 40 atm) / (6 atm),
    ///    explosion(range / 4, range / 2, range, 1.5 × range); over TANK_RUPTURE_PRESSURE (35 atm) its integrity (3) runs
    ///    down and it bursts into the room; over TANK_LEAK_PRESSURE (30 atm) it leaks a quarter at a time;
    ///  • the tank transfer valve takes two tanks and an assembly (signaler, timer, proximity sensor); a pulse from the
    ///    assembly — or Z — opens the valve: tank one's gas pours into tank two (volumes add) and the mix reacts.
    /// </summary>
    public partial class StationSim
    {
        public const float OneAtmosphere = 101.325f;
        public const float TankLeakPressure = 30f * OneAtmosphere, TankRupturePressure = 35f * OneAtmosphere,
                           TankFragmentPressure = 40f * OneAtmosphere, TankFragmentScale = 6f * OneAtmosphere, TankProcess = 2f;
        public const int TankPostFragmentReactions = 5, TankIntegrity = 3;
        readonly List<ItemEntity> gasTanks = new List<ItemEntity>();
        float tankTimer;

        public static bool IsGasTank(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/tank/"); }
        public static bool IsTransferValve(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/transfer_valve"); }

        TankDef TankInfo(string type)
        {
            if (Gear.tanks == null) return null;
            foreach (TankDef t in Gear.tanks) if (t.type == type) return t;
            return null;
        }

        /// <summary>The tank's air_contents, made from populate_gas() the first time it is needed.</summary>
        public GasMix TankAir(ItemEntity tank)
        {
            if (tank.Air != null) return tank.Air;
            TankDef d = TankInfo(tank.Def.type);
            float v = d != null ? d.volume : 70f;
            GasMix g = new GasMix { Volume = v, Temp = AtmosGrid.T20C };
            if (d != null && d.gas != null)
            {
                float k = OneAtmosphere * v / (AtmosGrid.R * AtmosGrid.T20C);
                g.O2 = d.gas.o2 * k; g.N2 = d.gas.n2 * k; g.Pl = d.gas.pl * k; g.N2O = d.gas.n2o * k; g.CO2 = d.gas.co2 * k;
            }
            tank.Air = g;
            tank.Uses = TankIntegrity;
            if (!gasTanks.Contains(tank)) gasTanks.Add(tank);
            return g;
        }

        /// <summary>A canister's valve into a tank held against it: gas flows until the tank reaches the canister's release
        /// pressure (or the canister runs out).</summary>
        public string FillTankFromCanister(CrewMember c, Machine can, ItemEntity tank)
        {
            if (can.Gas == null || can.Gas.Moles <= 0.01f) return "Канистра пуста.";
            GasMix t = TankAir(tank);
            float target = Mathf.Min(can.Target > 0f ? can.Target : OneAtmosphere * 10f, can.Gas.Pressure);
            float want = target * t.Volume / (AtmosGrid.R * Mathf.Max(can.Gas.Temp, 1f)) - t.Moles;
            if (want <= 0.001f) return "Баллон уже под давлением " + Mathf.RoundToInt(t.Pressure) + " кПа.";
            GasMix moved = can.Gas.Take(Mathf.Min(want, can.Gas.Moles));
            MixInto(t, moved);
            Sfx("hiss", can.Center);
            return "Баллон наполнен: " + Mathf.RoundToInt(t.Pressure) + " кПа, " + Mathf.RoundToInt(t.Temp - 273.15f) + " °C.";
        }

        /// <summary>merge(): moles and heat into a mix.</summary>
        static void MixInto(GasMix into, GasMix g)
        {
            float hc = into.HeatCapacity, hg = g.HeatCapacity;
            float temp = hc + hg > 0f ? (into.Temp * hc + g.Temp * hg) / (hc + hg) : into.Temp;
            into.O2 += g.O2; into.N2 += g.N2; into.CO2 += g.CO2; into.Pl += g.Pl; into.N2O += g.N2O; into.H2O += g.H2O; into.Trit += g.Trit;
            into.Temp = temp;
        }

        // ------------------------------------------------------------ the tank transfer valve

        public ItemEntity ValveTank(ItemEntity ttv, int n)
        {
            int k = 0;
            foreach (ItemEntity e in ttv.Contents) if (IsGasTank(e.Def)) { if (k == n) return e; k++; }
            return null;
        }

        public ItemEntity ValveDevice(ItemEntity ttv)
        {
            foreach (ItemEntity e in ttv.Contents) if (!IsGasTank(e.Def)) return e;
            return null;
        }

        /// <summary>attackby: a tank onto the first free side, or an assembly onto the valve.</summary>
        public string AttachToValve(CrewMember c, ItemEntity ttv, ItemEntity part)
        {
            if (IsGasTank(part.Def))
            {
                if (ValveTank(ttv, 1) != null) return "Оба крепления заняты.";
                if (part.Def.wclass > 3) return part.Def.name + " слишком большой для клапана.";
            }
            else if (IsAssembly(part.Def) || IsAssemblyHolder(part.Def))
            {
                if (ValveDevice(ttv) != null) return "К клапану уже что-то прикреплено.";
                if (part.AsmUnsecured) return AsmName(part) + " не закреплён.";
            }
            else return null;
            if (IsGasTank(part.Def)) TankAir(part);
            Unhold(c, part);
            part.InItem = ttv; part.Holder = null;
            ttv.Contents.Add(part);
            Sfx("screwdriver", c.Position);
            return "Вы прикрепляете " + ItemName(part) + " к клапану.";
        }

        /// <summary>toggle_valve(): open — tank one pours into tank two; shut again — they split back by volume.</summary>
        public string ToggleTransferValve(ItemEntity ttv)
        {
            ItemEntity one = ValveTank(ttv, 0), two = ValveTank(ttv, 1);
            if (one == null || two == null) return "Нужны оба баллона.";
            GasMix a = TankAir(one), b = TankAir(two);
            if (!ttv.On)
            {
                ttv.On = true;
                b.Volume += a.Volume;
                MixInto(b, a.TakeRatio(1f));
                return "Клапан открыт: газы смешиваются.";
            }
            ttv.On = false;
            float va = TankInfo(one.Def.type) != null ? TankInfo(one.Def.type).volume : 70f;
            MixInto(a, b.TakeRatio(va / b.Volume));
            b.Volume -= va;
            return "Клапан закрыт.";
        }

        // ------------------------------------------------------------ process and check_status

        /// <summary>BM explosion(devastation, heavy, light, flash) on STARFORGE's blast: reach is the light range, the strength
        /// grows with the devastation and heavy ranges (the same scale the meteors and grenades use).</summary>
        public void BmExplosion(Vector2 at, int dev, int heavy, int light, CrewMember by)
        {
            if (light <= 0 && heavy <= 0 && dev <= 0) { Sfx("bang", at); return; }
            float power = Mathf.Clamp(0.3f + dev * 0.3f + heavy * 0.15f, 0.2f, 4f);
            Explosion(at, Mathf.Max(1, Mathf.Max(light, heavy)), power, true, by);
        }

        void TickTanks(float dt)
        {
            tankTimer -= dt;
            if (tankTimer > 0f) return;
            tankTimer += TankProcess;
            for (int n = gasTanks.Count - 1; n >= 0; n--)
            {
                ItemEntity t = gasTanks[n];
                if (!Items.Contains(t) && (t.InItem == null || !Items.Contains(t.InItem))) { gasTanks.RemoveAt(n); continue; }
                GasMix g = t.Air;
                if (g == null || g.Moles <= 0.001f) continue;
                AtmosGrid.CombustMix(g);
                TankCheckStatus(t, g);
            }
        }

        void TankCheckStatus(ItemEntity t, GasMix g)
        {
            float p = g.Pressure;
            Vector2 at = ItemWorldPos(t);
            Int2 cell = Cell(at);
            int tile = Map.InBounds(cell.x, cell.y) ? Map.Index(cell.x, cell.y) : -1;
            if (p > TankFragmentPressure)
            {
                for (int i = 0; i < TankPostFragmentReactions; i++) AtmosGrid.CombustMix(g);
                p = g.Pressure;
                float range = (p - TankFragmentPressure) / TankFragmentScale;
                ItemEntity holder = t.InItem != null && IsTransferValve(t.InItem.Def) ? t.InItem : null;
                Notice("Баллон взрывается!");
                if (holder != null) { foreach (ItemEntity part in holder.Contents.ToArray()) Items.Remove(part); Destroy(holder); }
                else Destroy(t);
                gasTanks.Remove(t);
                BmExplosion(at, Mathf.RoundToInt(range * 0.25f), Mathf.RoundToInt(range * 0.5f), Mathf.RoundToInt(range), null);
                return;
            }
            if (p > TankRupturePressure)
            {
                if (t.Uses <= 0)
                {
                    if (tile >= 0) Atmos.AddGas(tile, g.O2, g.N2, g.CO2, g.Pl, g.Temp);
                    g.Scale(0f);
                    Sfx("hiss", at);
                    Notice(t.Def.name + " лопается!");
                    if (t.InItem == null) Destroy(t);
                    gasTanks.Remove(t);
                }
                else t.Uses--;
                return;
            }
            if (p > TankLeakPressure)
            {
                if (t.Uses <= 0)
                {
                    GasMix leaked = g.TakeRatio(0.25f);
                    if (tile >= 0) Atmos.AddGas(tile, leaked.O2, leaked.N2, leaked.CO2, leaked.Pl, leaked.Temp);
                    Sfx("hiss", at);
                }
                else t.Uses--;
                return;
            }
            if (t.Uses < TankIntegrity) t.Uses++;
        }

        public string DescribeTank(ItemEntity t)
        {
            GasMix g = TankAir(t);
            return "Давление " + Mathf.RoundToInt(g.Pressure) + " кПа, " + Mathf.RoundToInt(g.Temp - 273.15f) + " °C, " + g.Volume + " л.";
        }
    }
}
