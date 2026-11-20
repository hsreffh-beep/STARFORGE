using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The RPD's device category (BM RPD.dm atmos_pipe_recipes "Devices" and "Heat Exchange"; item/pipe/directional):
    /// pumps, valves, filters, mixers, vents, scrubbers, connectors and injectors are dispensed and wrenched down in one go.
    ///   - The device faces the way the user looks; a binary device's output is that way, its input behind.
    ///   - It sits on the middle piping layer (PIPING_LAYER_DEFAULT 2).
    ///   - The pipes of that layer next to it turn toward its nodes, as pipes laid by the RPD do, so it joins at once.
    ///   - A placed device starts off, as BM's do.
    ///
    /// Two binary devices work by their own formulas (binary_devices/*.dm):
    ///   - Volumetric pump (volume_pump.dm): transfer_rate litres a cycle (MAX_TRANSFER_RATE 200), whatever the pressures,
    ///     that is the ratio rate / input volume of the input net. It stops when the input is below 0.01 kPa or the
    ///     output above 9000 kPa. It needs power.
    ///   - Passive gate (passive_gate.dm, auxmos release_gas_to): no power. Gas flows only from higher to lower pressure,
    ///     until the output reaches target_pressure. Each cycle at most half the difference:
    ///     moles = min(target − P_out, (P_in − P_out) / 2) × V_out / (R × T_in).
    /// </summary>
    public partial class StationSim
    {
        public const float MaxTransferRate = 200f;   // L/s, MAX_TRANSFER_RATE

        public struct RpdDevice { public string Name, Type, Cls; public bool Flipped; }
        public static readonly RpdDevice[] RpdDevices =
        {
            new RpdDevice { Name = "насос давления", Type = "/obj/machinery/atmospherics/components/binary/pump", Cls = "pump" },
            new RpdDevice { Name = "объёмный насос", Type = "/obj/machinery/atmospherics/components/binary/volume_pump", Cls = "pump" },
            new RpdDevice { Name = "ручной клапан", Type = "/obj/machinery/atmospherics/components/binary/valve", Cls = "valve" },
            new RpdDevice { Name = "цифровой клапан", Type = "/obj/machinery/atmospherics/components/binary/valve/digital", Cls = "valve" },
            new RpdDevice { Name = "газовый фильтр", Type = "/obj/machinery/atmospherics/components/trinary/filter", Cls = "filter" },
            new RpdDevice { Name = "газовый смеситель", Type = "/obj/machinery/atmospherics/components/trinary/mixer/flipped", Cls = "mixer", Flipped = true },
            new RpdDevice { Name = "вентиляция", Type = "/obj/machinery/atmospherics/components/unary/vent_pump/on", Cls = "vent" },
            new RpdDevice { Name = "скруббер", Type = "/obj/machinery/atmospherics/components/unary/vent_scrubber/on", Cls = "scrubber" },
            new RpdDevice { Name = "порт подключения", Type = "/obj/machinery/atmospherics/components/unary/portables_connector/visible", Cls = "connector" },
            new RpdDevice { Name = "инжектор", Type = "/obj/machinery/atmospherics/components/unary/outlet_injector/on", Cls = "injector" },
        };

        public static bool IsVolumePump(Machine m) { return m != null && m.Type != null && m.Type.Contains("/binary/volume_pump"); }
        public static bool IsPassiveGate(Machine m) { return m != null && m.Type != null && m.Type.Contains("/binary/passive_gate"); }

        /// <summary>BM dir of where the crew member looks: 1 N, 2 S, 4 E, 8 W.</summary>
        int LookDir(CrewMember c)
        {
            Vector2 f = c != null ? FacingVec(c.Facing) : Vector2.down;
            return Mathf.Abs(f.x) > 0.5f ? (f.x > 0f ? 4 : 8) : (f.y > 0f ? 1 : 2);
        }

        /// <summary>An RPD device put down and wrenched on a tile. Null when done, else why not.</summary>
        public string PlaceAtmosDevice(CrewMember c, Int2 cell, int kind, int dirOverride = 0)
        {
            if (kind < 0 || kind >= RpdDevices.Length) return "Нет такого устройства.";
            RpdDevice dv = RpdDevices[kind];
            if (!Map.InBounds(cell.x, cell.y) || Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall || Map.DoorAt(cell.x, cell.y) != null) return "Сюда устройство не поставить.";
            if (MachineAt(cell) != null) return "Здесь уже стоит машина.";
            const int layer = 2;
            List<PipeSeg> here = PipesAt(cell);
            if (here != null && here.Exists(p => p.Layer == layer || p.Kind == "layer")) return "На этом слое здесь труба: сначала снимите её.";
            int dir = dirOverride == 1 || dirOverride == 2 || dirOverride == 4 || dirOverride == 8 ? dirOverride : LookDir(c);
            // the look of the device: the same type on the map, facing the same way if there is one
            StationObject look = null;
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (o == null || o.type != dv.Type) continue;
                if (look == null || (o.dir == dir && look.dir != dir)) look = o;
                if (look.dir == dir) break;
            }
            if (look == null) return "Нет образца «" + dv.Name + "».";
            StationObject n = new StationObject { type = dv.Type, kind = look.kind, name = look.name, s = look.s, layer = look.layer, dense = false, dir = dir, x = cell.x, y = cell.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine sm = new StationMachine { x = cell.x, y = cell.y, cls = dv.Cls, type = dv.Type, name = look.name, obj = idx, dir = dir, layer = layer, on = false, flipped = dv.Flipped };
            Machine m = new Machine { Cls = dv.Cls, Type = dv.Type, X = cell.x, Y = cell.y, Name = look.name, Info = sm, ObjIndex = idx, On = dv.Cls == "connector" };
            m.Area = Map.File.area[Map.Index(cell.x, cell.y)];
            m.Target = IsVolumePump(m) ? MaxTransferRate : 101.325f;
            RegisterMachine(m);
            // the pipes of the layer next to its nodes turn toward it
            int turned = 0;
            foreach (int pd in PortDirs(m))
            {
                if (pd == 0) continue;
                Int2 v = DirVec(pd);
                List<PipeSeg> next = PipesAt(new Int2(cell.x + v.x, cell.y + v.y));
                if (next == null) continue;
                foreach (PipeSeg q in next)
                    if ((q.Layer == layer || q.Kind == "layer") && q.Kind != "he" && (q.Dirs & Reverse(pd)) == 0 && q.Kind != "layer") { q.Dirs |= Reverse(pd); turned++; }
            }
            pipesDirty = true;
            PipeVersion++;
            PowerDirty = true;
            Sfx("ratchet", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
            if (ObjectsChanged != null) ObjectsChanged(cell);
            return null;
        }

        /// <summary>The volumetric pump and the passive gate (true when the machine was one of them and has been handled).</summary>
        bool TickBinaryVolume(Machine m, GasMix a, GasMix b)
        {
            if (IsVolumePump(m))
            {
                if (a == null || b == null || a == b || !AreaPowered(m.Area)) return true;
                if (a.Pressure < 0.01f || b.Pressure > 9000f || a.Volume <= 0f) return true;
                float ratio = Mathf.Clamp01(Mathf.Clamp(m.Target, 0f, MaxTransferRate) / a.Volume);
                if (ratio <= 0f) return true;
                GasMix moved = a.TakeRatio(ratio);
                if (moved.Moles > 0.0001f) { b.Add(moved); m.Active = 0.5f; }
                return true;
            }
            if (IsPassiveGate(m))
            {
                if (a == null || b == null || a == b) return true;
                float pIn = a.Pressure, pOut = b.Pressure;
                if (pOut >= m.Target || pIn <= pOut || a.Temp <= 0f) return true;
                float delta = Mathf.Min(m.Target - pOut, (pIn - pOut) / 2f);
                float mol = Mathf.Min(a.Moles, delta * b.Volume / (AtmosGrid.R * a.Temp));
                if (mol > 0.0001f) { b.Add(a.Take(mol)); m.Active = 0.5f; }
                return true;
            }
            return false;
        }
    }
}
