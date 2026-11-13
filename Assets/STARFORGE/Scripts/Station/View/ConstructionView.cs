using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// What is being built or taken apart: girders, machine frames (BM box_0..2), computer frames (BM "0".."4" by
    /// direction, with the board shown once it is in) and the open stages of reinforced walls (r_wall-1..6).
    /// </summary>
    public class ConstructionView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> frames = new List<SpriteRenderer>(), walls = new List<SpriteRenderer>();

        public ConstructionView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Construction").transform;
            root.SetParent(parent, false);
        }

        string FrameSprite(Frame f)
        {
            if (f.Kind == "airlock") return sim.AssemblySprite(f);   // BM door_assembly: construction + panel_c1..3
            if (f.Kind == "firelock") return "fx_firelock_frame_" + Mathf.Clamp(f.State, 1, 4);   // BM firelock_frame frame1..4
            if (f.Kind == "girder") return f.State == 1 ? "fx_girder_displaced" : f.State >= 2 ? "fx_girder_reinforced" : "fx_girder";
            if (f.Kind == "machine") return "fx_mframe_" + Mathf.Clamp(f.State - 1, 0, 2);
            int icon = f.State == 0 ? 0 : f.State == 1 ? (f.Board != null ? 1 : 0) : f.State;
            string d = f.Dir == 1 ? "N" : f.Dir == 4 ? "E" : f.Dir == 8 ? "W" : "S";
            return "fx_cframe_" + icon + "_" + d;
        }

        public void Refresh()
        {
            int n = 0;
            foreach (Frame f in sim.Frames)
            {
                if (n >= frames.Count) frames.Add(StationRenderer.NewSprite(root, "Frame", Vector3.zero, StationRenderer.OrderObjects + 1));
                SpriteRenderer s = frames[n++];
                s.enabled = true;
                s.sprite = SpriteLibrary.Get(FrameSprite(f));
                s.transform.position = new Vector3(f.X + 0.5f, f.Y + 0.5f, 0f);
            }
            for (int i = n; i < frames.Count; i++) frames[i].enabled = false;
            int w = sim.Map.Width, m = 0;
            foreach (KeyValuePair<int, int> kv in sim.RWallStage)
            {
                if (kv.Value <= 0) continue;
                if (m >= walls.Count) walls.Add(StationRenderer.NewSprite(root, "RWallStage", Vector3.zero, 3));
                SpriteRenderer s = walls[m++];
                s.enabled = true;
                s.sprite = SpriteLibrary.Get("fx_rwall_" + Mathf.Clamp(kv.Value, 1, 6));
                s.transform.position = new Vector3(kv.Key % w + 0.5f, kv.Key / w + 0.5f, 0f);
            }
            for (int i = m; i < walls.Count; i++) walls[i].enabled = false;
        }
    }
}
