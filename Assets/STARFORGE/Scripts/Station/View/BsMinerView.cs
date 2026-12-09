using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The bluespace miner (BM mining_machines.dmi): the machine, running when it works, its core glowing in it.</summary>
    public class BsMinerView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly Dictionary<int, SpriteRenderer[]> views = new Dictionary<int, SpriteRenderer[]>();

        public BsMinerView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("BsMiners").transform;
            root.SetParent(parent, false);
        }

        public void Update()
        {
            float t = Time.time;
            foreach (Machine m in sim.MachinesOf("bsminer"))
            {
                SpriteRenderer[] v;
                if (!views.TryGetValue(m.Id, out v))
                {
                    v = new[] { StationRenderer.NewSprite(root, "BsMiner", Vector3.zero, StationRenderer.OrderObjects), StationRenderer.NewSprite(root, "BsCore", Vector3.zero, StationRenderer.OrderObjects + 1) };
                    views[m.Id] = v;
                }
                BsMinerState s;
                sim.BsMiners.TryGetValue(m.Id, out s);
                bool work = s != null && s.Working;
                Vector3 at = new Vector3(m.X + 0.5f, m.Y + 0.5f, -0.01f);
                v[0].sprite = work ? SpriteLibrary.Frame("bsminer_work", t) : SpriteLibrary.Get("bsminer");
                v[0].transform.position = at;
                v[1].enabled = s != null && s.Core != null;
                if (v[1].enabled) { v[1].sprite = SpriteLibrary.Frame(work ? "bsminer_core_work" : "bsminer_core", t); v[1].transform.position = at + new Vector3(0f, 0f, -0.001f); }
            }
        }

        public void Clear()
        {
            if (root != null) Object.Destroy(root.gameObject);
            views.Clear();
        }
    }
}
