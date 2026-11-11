using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Filled containers lying around (ContainerArt): the drink in a glass, the coloured filling in beakers and bottles,
    /// drawn over the item chunks near the camera, refreshed a few times a second; a fresh pour sloshes for a moment.
    /// </summary>
    public class ContainerView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        readonly Dictionary<int, float> lastTotal = new Dictionary<int, float>();
        readonly Dictionary<int, float> slosh = new Dictionary<int, float>();
        float timer;
        int used;

        public ContainerView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Containers").transform;
            root.SetParent(parent, false);
        }

        SpriteRenderer Next()
        {
            if (used < pool.Count) return pool[used++];
            SpriteRenderer r = StationRenderer.NewSprite(root, "Filled", Vector3.zero, StationRenderer.OrderItems + 1);
            pool.Add(r);
            used++;
            return r;
        }

        public void Update(float dt)
        {
            timer -= dt;
            List<int> done = null;
            foreach (KeyValuePair<int, float> kv in slosh) if (kv.Value > 0f) { if (done == null) done = new List<int>(); done.Add(kv.Key); }
            if (done != null) foreach (int id in done) slosh[id] = Mathf.Max(0f, slosh[id] - dt);
            if (timer > 0f && done == null) return;
            timer = 0.2f;
            used = 0;
            Camera cam = Camera.main;
            if (cam != null)
            {
                float hh = cam.orthographicSize + 1f, hw = hh * cam.aspect + 1f;
                Vector2 c = cam.transform.position;
                int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - hw)), x1 = Mathf.Min(sim.Map.Width - 1, Mathf.CeilToInt(c.x + hw));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - hh)), y1 = Mathf.Min(sim.Map.Height - 1, Mathf.CeilToInt(c.y + hh));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        List<ItemEntity> l = sim.ItemsAt(new Int2(x, y));
                        if (l == null) continue;
                        foreach (ItemEntity e in l)
                        {
                            Sprite cell = PowerArt.CellOverlay(e, Time.time);
                            if (cell != null)
                            {
                                // a power cell shows its charge bar (BM cell update_overlays)
                                SpriteRenderer cr = Next();
                                cr.enabled = true; cr.sprite = cell; cr.color = Color.white;
                                cr.transform.position = new Vector3(e.Pos.x, e.Pos.y, 0f);
                                cr.transform.rotation = Quaternion.identity;
                                continue;
                            }
                            Sprite whole, overlay;
                            Color tint;
                            if (!ContainerArt.Look(e, out whole, out overlay, out tint)) continue;
                            float total = e.Chem.Total, was;
                            if (lastTotal.TryGetValue(e.Id, out was) && Mathf.Abs(was - total) > 0.01f) slosh[e.Id] = 0.5f;
                            lastTotal[e.Id] = total;
                            float s;
                            slosh.TryGetValue(e.Id, out s);
                            SpriteRenderer r = Next();
                            r.enabled = true;
                            r.sprite = whole ?? overlay;
                            r.color = whole != null ? Color.white : tint;
                            // a fresh pour sloshes: the liquid tilts back and forth and settles
                            float tilt = s > 0f ? Mathf.Sin(s * 30f) * 7f * (s / 0.5f) : 0f;
                            r.transform.position = new Vector3(e.Pos.x, e.Pos.y, 0f);
                            r.transform.rotation = Quaternion.Euler(0f, 0f, whole != null ? 0f : tilt);
                        }
                    }
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }
    }
}
