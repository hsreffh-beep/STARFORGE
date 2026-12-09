using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The hull shield (StationSim.Shield): the generator (SierraBay12 shielding.dmi generator0/1) and, where a
    /// meteor strikes, the impact flash with the field's segments lighting up around it and fading.</summary>
    public class ShieldView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        Material additive;
        SpriteRenderer gen;
        readonly List<SpriteRenderer> turrets = new List<SpriteRenderer>();

        public ShieldView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Shield").transform;
            root.SetParent(parent, false);
            Shader a = Resources.Load<Shader>("Shaders/Additive");
            if (a != null) additive = new Material(a);
        }

        SpriteRenderer Get(int n)
        {
            while (pool.Count <= n) { SpriteRenderer r = StationRenderer.NewSprite(root, "Shield", Vector3.zero, StationRenderer.OrderGlow); if (additive != null) r.sharedMaterial = additive; pool.Add(r); }
            pool[n].enabled = true;
            pool[n].transform.rotation = Quaternion.identity;
            pool[n].transform.localScale = Vector3.one;
            return pool[n];
        }

        public void Update()
        {
            int n = 0;
            float t = Time.time;
            Machine g = sim.HullShieldGen;
            if (g != null)
            {
                if (gen == null) gen = StationRenderer.NewSprite(root, "ShieldGen", Vector3.zero, StationRenderer.OrderObjects);
                gen.sprite = SpriteLibrary.Get(sim.ShieldUp ? "sierra_generator1" : "sierra_generator0");
                gen.transform.position = new Vector3(g.X + 0.5f, g.Y + 0.5f, -0.01f);
            }
            // point defense batteries, turned toward their target, and their salvos (StationSim.PointDefense)
            while (turrets.Count < sim.PdTurrets.Count) turrets.Add(StationRenderer.NewSprite(root, "PointDefense", Vector3.zero, StationRenderer.OrderObjects));
            for (int i = 0; i < turrets.Count; i++)
            {
                bool on = i < sim.PdTurrets.Count;
                turrets[i].enabled = on;
                if (!on) continue;
                PdTurret pd = sim.PdTurrets[i];
                turrets[i].sprite = SpriteLibrary.Get("sierra_pointdefense");
                turrets[i].transform.position = new Vector3(pd.Cell.x + 0.5f, pd.Cell.y + 0.5f, -0.01f);
                turrets[i].transform.rotation = Quaternion.Euler(0f, 0f, pd.Angle - 90f);
            }
            foreach (KeyValuePair<Vector2, Vector2> shot in sim.PdShots)
            {
                SpriteRenderer r = Get(n++);
                if (additive != null) r.sharedMaterial = additive;
                r.sprite = SpriteLibrary.Get("glow");
                Vector2 d = shot.Value - shot.Key;
                r.color = new Color(1f, 0.85f, 0.5f, 0.9f);
                r.transform.position = new Vector3((shot.Key.x + shot.Value.x) * 0.5f, (shot.Key.y + shot.Value.y) * 0.5f, -0.03f);
                r.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                r.transform.localScale = new Vector3(d.magnitude, 0.08f, 1f);
            }
            foreach (KeyValuePair<Vector2, float> hit in sim.ShieldImpacts)
            {
                float age = sim.Elapsed - hit.Value, k = Mathf.Clamp01(1f - age / 1.2f);
                SpriteRenderer r = Get(n++);
                if (additive != null) r.sharedMaterial = additive;
                r.sortingOrder = StationRenderer.OrderGlow;
                r.sprite = SpriteLibrary.Frame("sierra_shield_impact", age);
                r.color = new Color(0.6f, 0.85f, 1f, k);
                r.transform.position = new Vector3(hit.Key.x, hit.Key.y, -0.02f);
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d > 2.4f) continue;
                        SpriteRenderer s = Get(n++);
                        if (additive != null) s.sharedMaterial = additive;
                        s.sortingOrder = StationRenderer.OrderGlow;
                        s.sprite = SpriteLibrary.Frame("sierra_shield_normal", t + dx * 0.1f + dy * 0.07f);
                        s.color = new Color(0.45f, 0.7f, 1f, k * (1f - d / 2.6f) * 0.6f);
                        s.transform.position = new Vector3(Mathf.Floor(hit.Key.x) + dx + 0.5f, Mathf.Floor(hit.Key.y) + dy + 0.5f, -0.02f);
                    }
            }
            for (int k2 = n; k2 < pool.Count; k2++) pool[k2].enabled = false;
        }

        public void Clear() { if (root != null) Object.Destroy(root.gameObject); }
    }
}
