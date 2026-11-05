using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The incinerator gas turbine by BM code/modules/power/turbine.dm. The compressor faces into the burn chamber and,
    /// while its starter runs, takes a tenth of the chamber's gas every machine cycle (2 s); its RPM eases 10 % toward the
    /// target and loses rpm² / (5e5 × efficiency) to friction. The turbine behind it makes (rpm / 1e5)^0.5 × 1e5 W, sets
    /// the target to temperature × moles / 4 of the gas inside and pushes (rpm + 100) / 35000 × 1e6 moles out of its back.
    /// Below 1000 RPM the starter (2.8 kW) spins it up. The igniter sets the chamber's fuel alight.
    /// </summary>
    public partial class StationSim
    {
        public const float CompFriction = 5e5f, TurbGenQ = 100000f, TurbGenG = 0.5f, CompCapacity = 1e6f, TurbineCycle = 2f;

        void InitTurbine()
        {
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (Map.Removed[k]) continue;
                string cls = o.type == "/obj/machinery/power/compressor" ? "compressor" : o.type == "/obj/machinery/power/turbine" ? "turbine"
                           : o.type.StartsWith("/obj/machinery/igniter") ? "igniter" : o.type == "/obj/machinery/computer/turbine_computer" ? "turbine_computer"
                           : o.type.StartsWith("/obj/machinery/atmospherics/components/unary/relief_valve") ? "relief" : null;
                if (cls == null) continue;
                Machine existing = MachineAt(new Int2(o.x, o.y));
                if (existing != null && existing.ObjIndex == k) continue;
                string name = cls == "compressor" ? "Компрессор турбины" : cls == "turbine" ? "Газовая турбина" : cls == "igniter" ? "Поджигатель" : cls == "relief" ? "Предохранительный клапан" : "Консоль турбины";
                StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = cls, type = o.type, name = o.name, obj = k, dir = o.dir };
                Machine m = new Machine { Cls = cls, Type = o.type, X = o.x, Y = o.y, Name = name, Info = sm, ObjIndex = k, On = cls == "relief" };
                m.Area = Map.File.area[Map.Index(o.x, o.y)];
                if (cls == "compressor") m.Gas = new GasMix { Volume = 0f };
                RegisterMachine(m);
            }
            // compressor: its inlet is the tile it faces; the turbine stands on the opposite side and blows out of its own face
            foreach (Machine c in machinesByClass("compressor"))
            {
                Int2 v = DirVec(c.Info.dir);
                Machine t = MachineAtClass(new Int2(c.X - v.x, c.Y - v.y), "turbine");
                if (t != null) { c.Link = t; t.Link = c; }
            }
            foreach (Machine t in machinesByClass("turbine")) t.Net = NodeNet(t.Cell);
            pipesDirty = true;   // the relief valve joins the pipe nets
        }

        public Machine Compressor { get { return machinesByClass("compressor").Count > 0 ? machinesByClass("compressor")[0] : null; } }

        public Int2 CompressorInlet(Machine c) { Int2 v = DirVec(c.Info.dir); return new Int2(c.X + v.x, c.Y + v.y); }

        void TickTurbine(float dt)
        {
            foreach (Machine c in machinesByClass("compressor"))
            {
                Machine t = c.Link;
                if (t != null && c.On && t.Net >= 0 && t.Net < Nets.Count) Nets[t.Net].Generation += t.Draw;
                c.GenTimer += dt;
                while (c.GenTimer >= TurbineCycle)
                {
                    c.GenTimer -= TurbineCycle;
                    CompressorProcess(c);
                    if (t != null) TurbineProcess(t);
                }
            }
            foreach (Machine ig in machinesByClass("igniter"))
            {
                if (!ig.On || !Powered(ig)) continue;
                int i = Map.Index(ig.X, ig.Y);
                if (Atmos.Plasma[i] > 0.5f && Atmos.O2[i] > 0.5f) Atmos.Ignite(i, 1000f);   // hotspot_expose(1000, 500)
            }
        }

        /// <summary>compressor/process.</summary>
        public void CompressorProcess(Machine c)
        {
            c.Draw = 0f;
            if (!c.On) return;
            if (c.Link == null || c.Broken) { c.On = false; return; }
            float efficiency = 1f;   // 6 manipulators, rating 1 each: E / 6
            c.Charge = 0.9f * c.Charge + 0.1f * c.Target;
            Int2 inlet = CompressorInlet(c);
            int i = Map.Index(inlet.x, inlet.y);
            if (Map.InBounds(inlet.x, inlet.y) && Atmos.Moles(i) > 0f) c.Gas.Add(TakeFromTile(i, Atmos.Moles(i) * 0.1f, false));
            c.Charge = Mathf.Min(c.Charge, CompFriction * efficiency / 2f);
            c.Charge = Mathf.Max(0f, c.Charge - c.Charge * c.Charge / (CompFriction * efficiency));
            if (Powered(c)) { c.Draw = 2.8f; if (c.Charge < 1000f) c.Target = 1000f; }
            else if (c.Charge < 1000f) c.Target = 0f;
        }

        /// <summary>turbine/process: power from RPM, the new RPM target from the gas, the exhaust out of its face.</summary>
        public void TurbineProcess(Machine t)
        {
            Machine c = t.Link;
            t.Draw = 0f;
            if (c == null || !c.On || t.Broken) return;
            float productivity = 1f;   // 6 capacitors, rating 1 each: P / 6
            float lastgen = Mathf.Pow(c.Charge / TurbGenQ, TurbGenG) * TurbGenQ * productivity;
            t.Draw = lastgen / 1000f;
            float newrpm = Mathf.Max(0f, c.Gas.Temp * c.Gas.Moles / 4f);
            if (newrpm > 1000f) c.Target = newrpm;
            if (c.Gas.Moles > 0f)
            {
                float out_ = Mathf.Min(c.Gas.Moles, (c.Charge + 100f) / 35000f * CompCapacity);
                Int2 v = DirVec(t.Info.dir);
                int o = Map.Index(t.X + v.x, t.Y + v.y);
                GasMix g = c.Gas.Take(out_);
                if (Map.InBounds(t.X + v.x, t.Y + v.y)) PutToTile(o, g);
            }
        }

        public string ToggleTurbineStarter(Machine c)
        {
            if (c.Link == null) return "Турбина не подключена к компрессору.";
            c.On = !c.On;
            return c.On ? "Стартер компрессора включён." : "Стартер компрессора выключен.";
        }

        public string ToggleIgniters()
        {
            bool on = !machinesByClass("igniter").Exists(i => i.On);
            foreach (Machine i in machinesByClass("igniter")) i.On = on;
            return on ? "Поджигатели включены." : "Поджигатели выключены.";
        }
    }
}
