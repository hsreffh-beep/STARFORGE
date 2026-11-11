using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Meteors in flight with their BM sprites (icons/obj/meteor.dmi): spinning once a second (SpinAnimation), gliding
    /// between the tiles the simulation steps them through, with a fading tail and a glow — orange for flaming ones,
    /// green for irradiated ones, a pale streak for the rest.
    /// </summary>
    public class MeteorView
    {
        class View
        {
            public SpriteRenderer Body, Glow;
            public SpriteRenderer[] Tail;
            public Vector2 Shown;
            public float Spin;
            public bool Used;
        }

        const int TailLength = 5;
        readonly StationSim sim;
        readonly Transform root;
        readonly Dictionary<int, View> views = new Dictionary<int, View>();
        readonly List<View> pool = new List<View>();
        readonly List<int> stale = new List<int>();
        readonly Material additive;

        public MeteorView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Meteors").transform;
            root.SetParent(parent, false);
            Shader a = Resources.Load<Shader>("Shaders/Additive");
            additive = new Material(a != null ? a : Shader.Find("Sprites/Default"));
        }

        static Color GlowOf(Meteor m)
        {
            if (m.Kind == "flaming") return new Color(1f, 0.55f, 0.2f, 0.9f);
            if (m.Kind == "irradiated") return new Color(0.45f, 1f, 0.35f, 0.8f);
            return new Color(0.75f, 0.8f, 0.9f, 0.35f);
        }

        View Take()
        {
            if (pool.Count > 0) { View p = pool[pool.Count - 1]; pool.RemoveAt(pool.Count - 1); return p; }
            View v = new View();
            v.Body = StationRenderer.NewSprite(root, "Meteor", Vector3.zero, StationRenderer.OrderHigh);
            v.Glow = StationRenderer.NewSprite(root, "MeteorGlow", Vector3.zero, StationRenderer.OrderGlow);
            v.Glow.sprite = SpriteLibrary.Get("glow");
            v.Glow.sharedMaterial = additive;
            v.Tail = new SpriteRenderer[TailLength];
            for (int i = 0; i < TailLength; i++)
            {
                v.Tail[i] = StationRenderer.NewSprite(root, "MeteorTail", Vector3.zero, StationRenderer.OrderGlow);
                v.Tail[i].sprite = v.Glow.sprite;
                v.Tail[i].sharedMaterial = additive;
            }
            return v;
        }

        static void Show(View v, bool on)
        {
            v.Body.enabled = on; v.Glow.enabled = on;
            foreach (SpriteRenderer t in v.Tail) t.enabled = on;
        }

        public void Update(float dt)
        {
            foreach (KeyValuePair<int, View> kv in views) kv.Value.Used = false;
            foreach (Meteor m in sim.Meteors)
            {
                View v;
                if (!views.TryGetValue(m.Id, out v))
                {
                    v = Take();
                    v.Body.sprite = SpriteLibrary.Get("fx_meteor_" + m.Icon);
                    v.Shown = m.Pos;
                    v.Spin = 0f;
                    views[m.Id] = v;
                    Show(v, true);
                }
                v.Used = true;
                // glide toward the tile the simulation is on: it steps 10 tiles a second
                v.Shown = Vector2.MoveTowards(v.Shown, m.Pos, dt * 12f);
                if ((v.Shown - m.Pos).sqrMagnitude > 4f) v.Shown = m.Pos;
                v.Spin = (v.Spin + dt * 360f) % 360f;
                v.Body.transform.position = new Vector3(v.Shown.x, v.Shown.y, 0f);
                v.Body.transform.rotation = Quaternion.Euler(0f, 0f, -v.Spin);
                Color g = GlowOf(m);
                float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 23f + m.Id);
                v.Glow.color = new Color(g.r, g.g, g.b, g.a * flicker);
                v.Glow.transform.position = v.Body.transform.position;
                float gs = m.Kind == "dust" ? 0.35f : m.Kind == "big" || m.Heavy ? 1.1f : 0.75f;
                v.Glow.transform.localScale = new Vector3(gs, gs, 1f);
                for (int i = 0; i < TailLength; i++)
                {
                    float k = (i + 1f) / (TailLength + 1f);
                    Vector2 at = v.Shown - m.Dir * (0.35f + i * 0.32f);
                    SpriteRenderer t = v.Tail[i];
                    t.transform.position = new Vector3(at.x, at.y, 0f);
                    float s = gs * (0.75f - 0.55f * k);
                    t.transform.localScale = new Vector3(s, s, 1f);
                    t.color = new Color(g.r, g.g, g.b, g.a * (1f - k) * 0.7f);
                }
            }
            stale.Clear();
            foreach (KeyValuePair<int, View> kv in views) if (!kv.Value.Used) stale.Add(kv.Key);
            foreach (int id in stale)
            {
                View v = views[id];
                views.Remove(id);
                Show(v, false);
                pool.Add(v);
            }
        }

        public void Clear()
        {
            if (additive != null) Object.Destroy(additive);
            views.Clear();
            pool.Clear();
        }
    }
}
