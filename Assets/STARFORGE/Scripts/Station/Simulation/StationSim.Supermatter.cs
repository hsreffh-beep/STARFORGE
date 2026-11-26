using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The supermatter crystal by BM code/modules/power/supermatter/supermatter.dm (process_atmos) and the radiation
    /// collectors by power/singularity/collector.dm. Each atmos cycle (0.5 s) the crystal takes 15 % of its tile's gas,
    /// moves its gas composition 5 % toward the sample, takes damage from heat, power, moles and space around it (capped
    /// at 1.8 a cycle) and heals in cool gas, gains power from heat by the gas power mix and from emitter hits, releases
    /// plasma, oxygen and heat into the gas, loses power by (power/500)^3 unless CO2 inhibits it, and sends a radiation
    /// pulse that the collectors next to it turn into electricity with the plasma in their tanks.
    /// </summary>
    public partial class StationSim
    {
        // BM defines
        const float SmGasEfficiency = 0.15f, SmGasChangeRate = 0.05f, SmDamageHardcap = 0.002f, SmDamageMult = 0.25f;
        const float SmHeatPenaltyThreshold = 40f, SmMolePenalty = 1200f, SmMoleHeatPenalty = 350f, SmPowerPenalty = 5000f, SmSeverePower = 7000f, SmCriticalPower = 9000f;
        const float SmThermalRelease = 350f, SmThermalReleaseCap = 250f, SmPlasmaRelease = 750f, SmOxygenRelease = 550f, SmReactionPower = 0.55f;
        const float SmInhibitionGas = 0.20f, SmInhibitionMoles = 20f, SmInhibitionBoost = 500f, SmMatterConversion = 10f;
        public const float SmExplosionPoint = 900f, SmWarningPoint = 50f, SmWarningPlus = 180f, SmEmergencyPoint = 700f, SmPenaltyPoint = 550f;
        // 120 a shot: 170 made the crystal run hot enough to delaminate within the hour (power probe, 2026-11-20)
        const float SmEmitterUnit = 120f, SmEmitterRamp = 0.35f, SmCountdownTime = 30f, SmWarningDelay = 60f;
        public const float CollectorEfficiency = 80f, CollectorCoefficient = 125f, CollectorStoredOut = 0.05f, CollectorDrain = 0.001f, CollectorCycle = 2f;
        public const float RadMinimumWave = 300f;
        public static readonly float PlasmaTankMoles = 3f * 101.325f * 70f / (AtmosGrid.R * AtmosGrid.T20C);   // populate_gas: 3 atm in 70 L

        // per gas, in GasMix order O2, N2, CO2, plasma, N2O, H2O, tritium (auxgm gas_types.dm)
        static readonly float[] SmPowerMix = { 1f, -1f, 1f, 1f, 0f, 1f, 1f };
        static readonly float[] SmHeatPen = { 1f, -1.5f, 0.1f, 15f, 0f, 8f, 10f };
        static readonly float[] SmTransmit = { 1.5f, 0f, 0f, 4f, 0f, 0f, 30f };
        static readonly float[] SmResist = { 0f, 0f, 0f, 0f, 6f, 0f, 0f };
        static readonly float[] SmInhibition = { 0f, 0f, 1f, 0f, 0f, 0f, 0f };
        public static readonly string[] SmGasNames = { "O₂", "N₂", "CO₂", "плазма", "N₂O", "пар", "тритий" };

        public float SmPower, SmDamage, SmCombined, SmGasRatio, SmHeatResist = 1f, SmInhibitor = 1f, SmTemp, SmMatterPower, SmHeatMod;
        public readonly float[] SmComp = new float[7];
        float smPlDyn, smLastWarn = -999f, smCycle;
        public float SmCountdown = -1f;
        public int SmEmitters;
        public float CollectorOutput;   // kW, all collectors

        static float[] GasArray(GasMix g) { return new[] { g.O2, g.N2, g.CO2, g.Pl, g.N2O, g.H2O, g.Trit }; }

        public Machine Supermatter { get { List<Machine> l = machinesByClass("supermatter"); return l.Count > 0 ? l[0] : null; } }

        void TickSupermatter(float dt)
        {
            Machine sm = Supermatter;
            if (sm == null || EngineDestroyed) return;
            if (SmCountdown >= 0f) TickSmCountdown(sm, dt);
            smCycle += dt;
            while (smCycle >= 0.5f) { smCycle -= 0.5f; SupermatterCycle(sm); }
        }

        /// <summary>One process_atmos of the crystal.</summary>
        float smAccentAt;

        public void SupermatterCycle(Machine sm)
        {
            // BM accent sounds: smcalm / smdelam, sooner the angrier the crystal (aggression = damage x power)
            if (SmPower > 0f && Elapsed >= smAccentAt && Random01 < 0.2f)
            {
                float aggr = Mathf.Min(SmDamage / 800f * (SmPower / 2500f), 1f) * 100f;
                Sfx(SmDamage >= 300f ? "sm_delam" : "sm_calm", sm.Center);
                smAccentAt = Elapsed + Mathf.Max(3f, (100f - aggr) * 0.5f);
            }
            int i = Map.Index(sm.X, sm.Y);
            // emitter hits add their power as the beams land (StationSim.Emitters, bullet_act)
            SmEmitters = RecentSmEmitters();
            bool space = Atmos.IsSpace(i);
            GasMix removed = space || Atmos.Moles(i) <= 0f ? new GasMix { Volume = 0f, Temp = Atmos.Temp[i] } : TakeFromTile(i, Atmos.Moles(i) * SmGasEfficiency, false);
            float archived = SmDamage;
            float moles = removed.Moles;
            if (moles <= 0f || space)
            {
                SmDamage += Mathf.Max(SmPower / 1000f * SmDamageMult, 0.1f);
                SmCombined = Mathf.Max(0f, SmCombined - 0.5f);
                for (int g = 0; g < 7; g++) SmComp[g] = Mathf.Max(0f, SmComp[g] - 0.05f);
            }
            else
            {
                int spaced = 0;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (Map.InBounds(sm.X + dx, sm.Y + dy) && Atmos.IsSpace(Map.Index(sm.X + dx, sm.Y + dy))) spaced++;
                float molePenalty = Mathf.Max(SmCombined / SmMoleHeatPenalty, 0.25f);
                SmDamage = Mathf.Max(SmDamage + Mathf.Max(Mathf.Clamp(moles / 200f, 0.5f, 1f) * removed.Temp - (273.15f + SmHeatPenaltyThreshold) * SmHeatResist, 0f) * molePenalty / 150f * SmDamageMult, 0f);
                SmDamage = Mathf.Max(SmDamage + Mathf.Max(SmPower - SmPowerPenalty, 0f) / 500f * SmDamageMult, 0f);
                SmDamage = Mathf.Max(SmDamage + Mathf.Max(SmCombined - SmMolePenalty, 0f) / 80f * SmDamageMult, 0f);
                SmDamage = Mathf.Max(SmDamage + spaced * 0.1f * SmDamageMult, 0f);
                if (SmCombined < SmMolePenalty && spaced == 0) SmDamage = Mathf.Max(SmDamage + Mathf.Min(removed.Temp - (273.15f + SmHeatPenaltyThreshold), 0f) / 150f, 0f);
                SmDamage = Mathf.Min(archived + SmDamageHardcap * SmExplosionPoint, SmDamage);
                SmCombined = Mathf.Max(moles, 0f);
                float[] got = GasArray(removed);
                for (int g = 0; g < 7; g++) SmComp[g] += Mathf.Clamp(Mathf.Max(got[g] / SmCombined, 0f) - SmComp[g], -1f, SmGasChangeRate);
            }

            float h2oBonus = 1f - SmComp[5] * 0.25f;
            float ratio = 0f, heatMod = 0f, transmit = 0f, inhib = 0f;
            SmHeatResist = 0f;
            for (int g = 0; g < 7; g++)
            {
                ratio += SmComp[g] * SmPowerMix[g];
                heatMod += SmComp[g] * SmHeatPen[g];
                SmHeatResist += SmComp[g] * SmResist[g];
                transmit += SmComp[g] * SmTransmit[g];
                inhib += SmComp[g] * SmInhibition[g];
            }
            heatMod *= h2oBonus;
            transmit *= h2oBonus;
            SmGasRatio = Mathf.Clamp01(ratio);
            SmHeatMod = Mathf.Max(heatMod + (ScramScarred ? 1.5f : 0f), 0.5f);   // WhiteMoon SCRAM aftermath: heat_modifier += 1.5
            if (SmCombined > SmInhibitionMoles && inhib > SmInhibitionGas) smPlDyn = Mathf.Clamp01(smPlDyn + Mathf.Clamp(inhib - smPlDyn, -0.02f, 0.02f));
            else smPlDyn = Mathf.Clamp01(smPlDyn - 0.05f);
            SmInhibitor = Mathf.Clamp01(1f - smPlDyn * Mathf.Clamp(SmCombined / SmInhibitionBoost, 1f, 1.5f));
            if (SmMatterPower > 0f)
            {
                float rm = Mathf.Max(SmMatterPower / SmMatterConversion, 40f);
                SmPower = Mathf.Max(SmPower + rm, 0f);
                SmMatterPower = Mathf.Max(SmMatterPower - rm, 0f);
            }
            float tempFactor = SmGasRatio > 0.8f ? 50f : 30f;
            float effTemp = Mathf.Min(removed.Temp, 2500f * SmHeatMod);
            SmPower = Mathf.Max(effTemp * tempFactor / 273.15f * SmGasRatio + SmPower, 0f);
            if (Random01 < 0.5f) RadiationPulse(sm, SmPower * Mathf.Max(0f, 1f + transmit / 10f));

            float device = SmPower * SmReactionPower;
            float maxTemp = effTemp + device * SmHeatMod / SmThermalReleaseCap;
            removed.Pl += Mathf.Clamp(device * SmHeatMod / SmPlasmaRelease, 0f, 50f);
            removed.O2 += Mathf.Clamp((device * SmHeatMod + effTemp - 273.15f) / SmOxygenRelease, 0f, 100f);
            if (removed.Temp < maxTemp)
            {
                float hc = removed.HeatCapacity;
                if (hc > 0f) removed.Temp += device * SmHeatMod * SmThermalRelease / hc;
            }
            removed.Temp = Mathf.Min(removed.Temp, maxTemp);
            if (!space && removed.Moles > 0f) PutToTile(i, removed);
            SmTemp = removed.Temp;

            // power loss, held up by the emitters' arithmetic floor
            float floor = SmEmitters > 0 ? SmEmitterUnit * SmEmitters * (SmEmitters + 1) / 2f : 0f;
            SmPower -= Mathf.Min(Mathf.Pow(SmPower / 500f, 3f) * SmInhibitor, SmPower * 0.83f * SmInhibitor);
            if (floor > 0f)
            {
                if (SmPower < floor) SmPower += Mathf.Max(SmEmitterUnit, (floor - SmPower) * SmEmitterRamp);
                SmPower = Mathf.Max(SmPower, floor);
            }
            else SmPower = Mathf.Max(SmPower, 0f);

            if (SmPower > SmPowerPenalty || SmDamage > SmPenaltyPoint)
            {
                SupermatterZaps(sm, removed);
                // supermatter_anomaly_gen: flux 5 %, gravitational 5 % above 7000 (else 1 %), pyroclastic 2 % above 7000 (0.3 % above 5000)
                if (Random01 < 0.05f) SmAnomaly(sm, "flux");
                if ((SmPower > SmSeverePower && Random01 < 0.05f) || Random01 < 0.01f) SmAnomaly(sm, "grav");
                if ((SmPower > SmSeverePower && Random01 < 0.02f) || (Random01 < 0.003f && SmPower > SmPowerPenalty)) SmAnomaly(sm, "pyro");
            }
            EngineHeat = Mathf.Clamp(SmDamage / SmExplosionPoint * 100f, 0f, 100f);
            SupermatterWarnings(sm, archived);
        }

        /// <summary>radiation_pulse: waves in four directions, strength intensity / steps² past the first tile; a wave
        /// starts only from 300 up. Collectors turn what exceeds 80 into stored energy × 125.</summary>
        void RadiationPulse(Machine source, float intensity)
        {
            if (intensity < RadMinimumWave) return;
            foreach (Machine c in machinesByClass("collector"))
            {
                if (c.Broken || !c.On || c.Gas == null) continue;
                int steps = Mathf.Max(Mathf.Abs(c.X - source.X), Mathf.Abs(c.Y - source.Y));
                if (steps > 20) continue;
                float strength = steps > 1 ? intensity / (steps * steps) : intensity;
                if (strength > CollectorEfficiency) c.Charge += (strength - CollectorEfficiency) * CollectorCoefficient;
            }
        }

        /// <summary>rad_collector/process every 2 s: burns 0.001 mol of plasma into tritium and puts out
        /// min(stored, stored × 5 % + 1000) W; an empty tank is ejected.</summary>
        void TickCollectors(float dt)
        {
            CollectorOutput = 0f;
            foreach (Machine c in machinesByClass("collector"))
            {
                c.GenTimer += dt;
                while (c.GenTimer >= CollectorCycle)
                {
                    c.GenTimer -= CollectorCycle;
                    c.Draw = 0f;
                    if (c.Gas == null || c.Broken) continue;
                    if (c.Gas.Pl < 0.0001f)
                    {
                        SpawnItem("/obj/item/tank/internals/plasma", c.Center + new Vector2(0f, -0.6f));
                        c.Gas = null;
                        c.On = false;
                        Sfx("ping", c.Center);
                        continue;
                    }
                    float drained = Mathf.Min(CollectorDrain, c.Gas.Pl);
                    c.Gas.Pl -= drained;
                    c.Gas.Trit += drained;
                    float output = Mathf.Min(c.Charge, c.Charge * CollectorStoredOut + 1000f);
                    c.Charge -= output;
                    c.Draw = output / 1000f;   // kW through this cycle
                }
                if (c.Net >= 0 && c.Net < Nets.Count && c.Draw > 0f) Nets[c.Net].Generation += c.Draw;
                CollectorOutput += c.Draw;
            }
        }

        public string LoadCollector(CrewMember who, Machine c, ItemEntity tank)
        {
            if (c.Gas != null) return "Бак с плазмой уже стоит.";
            c.Gas = new GasMix { Pl = PlasmaTankMoles, Volume = 70f };
            if (tank != null) Destroy(tank);
            return "Бак с плазмой установлен в коллектор.";
        }

        public string ToggleCollector(Machine c)
        {
            c.On = !c.On;
            return c.On ? "Коллектор включён." : "Коллектор выключен.";
        }

        void SupermatterZaps(Machine sm, GasMix removed)
        {
            float range = 4f;
            float pressure = removed.Volume > 0f ? removed.Pressure : removed.Moles * AtmosGrid.R * removed.Temp / AtmosGrid.TileVolume;
            if (pressure > 0f && removed.Temp > 0f) range = Mathf.Clamp(SmPower / pressure * 10f, 2f, 7f);
            int zaps = SmPower >= SmCriticalPower ? 4 : SmPower >= SmSeverePower ? 3 : SmPower >= SmPowerPenalty ? 2 : 0;
            if (SmDamage > SmPenaltyPoint && Random01 < 0.2f) zaps++;
            if (zaps == 0) return;
            Sfx("sparks", sm.Center);
            float str = Mathf.Clamp(SmPower * 2f, 4000f, 20000f);
            for (int z = 0; z < zaps; z++)
            {
                CrewMember hit = null;
                float bd = range;
                foreach (CrewMember c in Crew) { float d = (c.Position - sm.Center).magnitude; if (!c.Dead && d < bd && Random01 < 0.7f) { bd = d; hit = c; } }
                Vector2 to = hit != null ? hit.Position : sm.Center + RandInCircle() * range;
                Effect("beam", sm.Center, to, new Color(1f, 0.85f, 0.3f), 0.3f);
                if (hit != null && SmPower >= SmSeverePower) { hit.Burn += str / 1000f; if (SmPower >= SmCriticalPower) hit.Stun = Mathf.Max(hit.Stun, 2f); }
            }
        }

        void SmAnomaly(Machine sm, string kind)
        {
            int range = RandInt(rng, 5, 10);
            for (int tries = 0; tries < 30; tries++)
            {
                int x = sm.X + RandInt(rng, -range, range), y = sm.Y + RandInt(rng, -range, range);
                if (!Map.InBounds(x, y) || Map.IsSolid(x, y) || Map.DoorAt(x, y) != null || Atmos.IsSpace(Map.Index(x, y))) continue;
                SpawnAnomaly(kind, new Int2(x, y));
                return;
            }
        }

        void SmRadio(string text, bool common)
        {
            Color col;
            string ch = common ? "Общий" : RadioSystem.ChannelOf("engineering", out col);
            if (common) col = RadioSystem.SystemColor;
            else RadioSystem.ChannelOf("engineering", out col);
            ChatMessage m = new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = "Кристалл суперматерии", Text = text, System = true };
            Radio.Post(m);
        }

        public float SmIntegrity { get { return Mathf.Max(0f, Mathf.Round((100f - SmDamage / SmExplosionPoint * 100f) * 100f) / 100f); } }

        void SupermatterWarnings(Machine sm, float archived)
        {
            if (SmDamage <= SmWarningPoint) return;
            if (Elapsed - smLastWarn >= SmWarningDelay)
            {
                bool common = SmDamage > SmWarningPlus;
                if (SmDamage > SmEmergencyPoint) { SmRadio("РАССЛОЕНИЕ КРИСТАЛЛА НЕИЗБЕЖНО. Целостность: " + SmIntegrity + "%", true); smLastWarn = Elapsed; if (Alert < AlertLevel.Red) Alert = AlertLevel.Red; }
                else if (SmDamage >= archived) { SmRadio("Опасность! Целостность гиперструктуры кристалла падает! Целостность: " + SmIntegrity + "%", common); smLastWarn = Elapsed - SmWarningDelay * 5f / 6f; }
                else { SmRadio("Гиперструктура кристалла возвращается к безопасным параметрам. Целостность: " + SmIntegrity + "%", common); smLastWarn = Elapsed; }
                if (SmPower > SmPowerPenalty) { SmRadio("Внимание: опасный уровень мощности гиперструктуры.", common); if (SmInhibitor < 0.5f) SmRadio("ОПАСНО: ИДЁТ ЦЕПНАЯ РЕАКЦИЯ ИНЕРЦИИ ЗАРЯДА.", common); }
                if (SmCombined > SmMolePenalty) SmRadio("Внимание: достигнута критическая масса охладителя.", common);
            }
            if (SmDamage > SmExplosionPoint && SmCountdown < 0f)
            {
                SmCountdown = SmCountdownTime;
                SmRadio("РАССЛОЕНИЕ КРИСТАЛЛА НЕИЗБЕЖНО. Целостность кристалла критически нарушена. Аварийное поле стабилизации причинности активировано.", true);
            }
        }

        void TickSmCountdown(Machine sm, float dt)
        {
            float before = SmCountdown;
            SmCountdown -= dt;
            if (SmDamage < SmExplosionPoint)
            {
                SmRadio("Гиперструктура кристалла возвращается к безопасным параметрам. Предохранитель отключён.", true);
                SmCountdown = -1f;
                return;
            }
            int b = Mathf.CeilToInt(before), a = Mathf.CeilToInt(SmCountdown);
            if (a != b && a >= 0) { if (a <= 5) SmRadio(a + "...", true); else if (a % 5 == 0) SmRadio("До стабилизации причинности осталось " + a + " с.", true); }
            if (SmCountdown <= 0f && ScramAvailable) { SmCountdown = 6f; ScramFire("автоматически: целостность 0%"); return; }   // WhiteMoon: early in the shift the suppression fires itself
            if (SmCountdown <= 0f) { SmCountdown = -1f; SupermatterExplode(sm); }
        }

        /// <summary>explode(): a big blast scaled by the gas power ratio (BM also leaves a singularity above 1200 mol or an
        /// energy ball above 5000 power — here they are only announced).</summary>
        void SupermatterExplode(Machine sm)
        {
            float scale = 35f * Mathf.Max(SmGasRatio, 0.205f) * (ScramScarred ? 1.15f : 1f);   // explosion_power += 5 after a SCRAM
            if (SmCombined > SmMolePenalty) Announce("Кристалл суперматерии схлопнулся в гравитационную сингулярность!");
            else if (SmPower > SmPowerPenalty) Announce("Из расслоившегося кристалла вырвался энергетический шар!");
            Explosion(sm.Center, Mathf.RoundToInt(scale * 0.5f) + 2, 3f, true, null);
            Delaminate(sm);
        }

        // ------------------------------------------------------------ engineers at the engine

        bool InEngine(Machine sm, Machine m) { return Mathf.Abs(m.X - sm.X) <= 12 && Mathf.Abs(m.Y - sm.Y) <= 10; }

        /// <summary>The BM start-up: every pump of the loop at full, the N2 filters set, the freezers on at their minimum,
        /// the chamber scrubbers siphoning, plasma tanks in the collectors and the emitters firing.</summary>
        public void EngineStartup(CrewMember who)
        {
            Machine sm = Supermatter;
            if (sm == null || EngineDestroyed) return;
            foreach (Machine m in Machines)
            {
                if (!InEngine(sm, m)) continue;
                switch (m.Cls)
                {
                    // the loop's pumps; the bypasses and "Atmos to Loop" (the atmospherics feed) stay as mapped, off in engine_sm.dmm
                    case "pump": if (!IsSmSidePump(m)) { m.On = true; m.Target = IsVolumePump(m) ? MaxTransferRate : MaxPipePressure; } break;
                    case "filter": m.On = true; if (string.IsNullOrEmpty(m.Info.gas)) m.Info.gas = "n2"; break;
                    case "thermo": m.On = true; m.Target = m.TMin; break;
                    case "valve": m.On = true; break;
                    case "vent": case "scrubber": m.On = true; break;
                    case "collector": if (m.Gas == null) LoadCollector(who, m, null); m.On = true; break;
                    // the start-up guide: the nitrogen canisters are wrenched onto the loop's ports (BM portable connect())
                    case "canister": if (MachineAtClass(m.Cell, "connector") != null && m.Gas != null && m.Gas.N2 > 0f && m.Gas.N2 >= m.Gas.Moles * 0.9f) m.PortConnected = true; break;   // the nitrogen ones
                    case "ppump": case "pscrubber": if (MachineAtClass(m.Cell, "connector") != null) m.PortConnected = true; break;
                }
            }
            SetEmitters(true, who);
        }

        static bool IsSmSidePump(Machine m)
        {
            string n = m.Name ?? "";
            return n.Contains("Bypass") || n == "Atmos to Loop";
        }

        public void MaintainEngine(CrewMember who, float amount)
        {
            // what an engineer can do at a hot crystal: the loop back at full, freezers at the minimum
            EngineStartup(who);
        }
    }
}
