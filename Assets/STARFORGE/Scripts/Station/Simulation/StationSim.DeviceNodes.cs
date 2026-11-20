using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One node of an atmos device as BM components update_icon draws it: joined (pipe_intact in the pipe's colour) or open (pipe_exposed).</summary>
    public struct DeviceNode
    {
        public int Dir;          // BM dir of the node
        public bool Joined;      // a pipe or another device's node on the next tile meets it
        public PipeSeg Pipe;     // the pipe it meets (its colour and layer), null for a device or an open node
        public int Layer;        // piping layer of the stub
    }

    /// <summary>
    /// Atmos device nodes for the view (components_base.dm update_icon): every node of a pump, valve, filter, mixer, connector
    /// or vent gets a pipe stub toward the next tile, "pipe_intact" in the colour of the pipe it joins, "pipe_exposed"
    /// when nothing meets it. Devices that live under the floor (vents, scrubbers, injectors) show them only while
    /// the floor is up (showpipe: level 2 or an open turf).
    /// </summary>
    public partial class StationSim
    {
        public static bool IsPipeDevice(Machine m) { return m != null && IsAtmosDevice(m.Cls) && m.Cls != "gas_tank" && m.Cls != "cryo"; }

        public static bool UnderfloorDevice(Machine m) { return m.Cls == "vent" || m.Cls == "scrubber" || m.Cls == "injector"; }

        /// <summary>Whether its stubs are drawn now.</summary>
        public bool DeviceShowsPipes(Machine m) { return !UnderfloorDevice(m) || UnderfloorExposed(m.Cell); }

        public List<DeviceNode> DeviceNodes(Machine m)
        {
            List<DeviceNode> l = new List<DeviceNode>();
            if (!IsPipeDevice(m)) return l;
            int devLayer = m.Info != null && m.Info.layer >= 1 && m.Info.layer <= 5 ? m.Info.layer : 2;
            foreach (int d in PortDirs(m))
            {
                if (d == 0) continue;
                DeviceNode n = new DeviceNode { Dir = d, Layer = devLayer };
                Int2 v = DirVec(d);
                Int2 next = new Int2(m.X + v.x, m.Y + v.y);
                List<PipeSeg> pipes = PipesAt(next);
                if (pipes != null)
                    foreach (PipeSeg p in pipes)
                        if ((p.Dirs & Reverse(d)) != 0 && (m.Info == null || m.Info.layer <= 0 || p.Layer == m.Info.layer || p.Kind == "layer"))
                        {
                            n.Joined = true; n.Pipe = p; n.Layer = p.Kind == "layer" ? devLayer : p.Layer;
                            break;
                        }
                if (!n.Joined)
                {
                    Machine o;
                    if (machineAt.TryGetValue(Map.Index(next.x, next.y), out o) && IsAtmosDevice(o.Cls))
                        foreach (int od in PortDirs(o)) if (od == Reverse(d)) { n.Joined = true; break; }
                }
                l.Add(n);
            }
            return l;
        }
    }
}
