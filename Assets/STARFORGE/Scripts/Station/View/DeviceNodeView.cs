using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Pipe stubs under atmos devices (BM components update_icon underlays): toward every node, "pipe_intact" tinted
    /// like the pipe it joins, or "pipe_exposed" for an open node; shifted by the piping layer (PIPING_LAYER_SHIFT,
    /// 5 px a layer). So a filter, a mixer or a pump visibly joins the pipes laid to it. Rebuilt when pipes or machines
    /// change (RPD, wrench, deconstruction) or a floor goes up or down.
    /// </summary>
    public class DeviceNodeView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        int pipeVersion = -1, machines = -1;
        float recheck;

        public DeviceNodeView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("DeviceNodes").transform;
            root.SetParent(parent, false);
        }

        static string Letter(int dir) { return dir == 1 ? "n" : dir == 4 ? "e" : dir == 8 ? "w" : "s"; }

        public void Refresh()
        {
            recheck -= Time.deltaTime;
            if (sim.PipeVersion == pipeVersion && sim.Machines.Count == machines && recheck > 0f) return;
            pipeVersion = sim.PipeVersion;
            machines = sim.Machines.Count;
            recheck = 1f;   // floors put down or taken up
            int used = 0;
            foreach (Machine m in sim.Machines)
            {
                if (!StationSim.IsPipeDevice(m) || (m.ObjIndex >= 0 && sim.Map.Removed[m.ObjIndex]) || !sim.DeviceShowsPipes(m)) continue;
                foreach (DeviceNode n in sim.DeviceNodes(m))
                {
                    while (pool.Count <= used) pool.Add(StationRenderer.NewSprite(root, "DeviceNode", Vector3.zero, StationRenderer.OrderObjects - 1));
                    SpriteRenderer sr = pool[used++];
                    sr.sprite = SpriteLibrary.Get((n.Joined ? "fx_devpipe_intact_" : "fx_devpipe_exposed_") + Letter(n.Dir));
                    sr.color = n.Pipe != null ? StationRenderer.PipeTint(n.Pipe) : n.Joined ? new Color(0.75f, 0.77f, 0.8f) : Color.white;
                    float shift = (n.Layer - 2) * 5f / 32f;
                    bool vertical = n.Dir == 1 || n.Dir == 2;
                    sr.transform.position = new Vector3(m.X + 0.5f + (vertical ? shift : 0f), m.Y + 0.5f + (vertical ? 0f : shift), 0f);
                    sr.enabled = true;
                }
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }
    }
}
