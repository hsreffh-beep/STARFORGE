using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>BM mining scanner: carried by the player, it pings every 3.5 s and the ore in the rock within 7 tiles shows for a while.</summary>
    public class MineralView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();
        float nextPing, shownUntil;
        readonly List<int> shown = new List<int>();

        public MineralView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("OreScan").transform;
            root.SetParent(parent, false);
        }

        public void Refresh()
        {
            CrewMember p = sim.Player;
            float now = Time.time;
            if (p != null && sim.HasCave && sim.InCave(p.Position) && now >= nextPing && StationSim.HasMiningScanner(p))
            {
                nextPing = now + 3.5f;   // mining scanner cooldown 35 ds
                shownUntil = now + 3f;
                shown.Clear();
                foreach (KeyValuePair<int, OreVein> kv in sim.Minerals)
                {
                    int x = kv.Key % sim.Map.Width, y = kv.Key / sim.Map.Width;
                    if (Mathf.Abs(x - p.Cell.x) <= 7 && Mathf.Abs(y - p.Cell.y) <= 7) shown.Add(kv.Key);
                }
            }
            int n = 0;
            if (now < shownUntil)
            {
                float a = Mathf.Clamp01((shownUntil - now) / 1.5f);
                foreach (int i in shown)
                {
                    OreVein v;
                    if (!sim.Minerals.TryGetValue(i, out v) || string.IsNullOrEmpty(v.Ore.scan)) continue;
                    if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Ore", Vector3.zero, StationRenderer.OrderHigh));
                    SpriteRenderer s = views[n++];
                    s.enabled = true;
                    s.sprite = SpriteLibrary.Get("ore_" + v.Ore.scan.Substring(5));
                    s.color = new Color(1f, 1f, 1f, a);
                    s.transform.position = new Vector3(i % sim.Map.Width + 0.5f, i / sim.Map.Width + 0.5f, 0f);
                }
            }
            for (int k = n; k < views.Count; k++) views[k].enabled = false;
        }
    }
}
