using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Small life in the picture, only around the camera:
    ///  • dust motes drifting in the air, drawn under the light overlay so they only show where a lamp lights them;
    ///  • breath of air from vents that are moving gas, and a faint pull into working scrubbers;
    ///  • sparks spitting from broken machines (BM do_sparks on a broken machine);
    ///  • dust kicked up from the floor by someone running.
    /// Its randomness is its own (System.Random): it never touches the shift's RNG.
    /// </summary>
    public class AmbientFxView
    {
        enum Kind { Dust, Puff, Spark, Step }

        class P
        {
            public SpriteRenderer R;
            public Kind Kind;
            public Vector2 Pos, Vel;
            public float Age, Life, Size0, Size1, Alpha, Gravity, Phase;
            public Color Color;
        }

        const int MaxParticles = 320;
        readonly StationSim sim;
        readonly Transform root;
        readonly Sprite glow;
        readonly Material additive, blend;
        readonly List<P> live = new List<P>();
        readonly List<P> free = new List<P>();
        readonly Dictionary<int, float> stepTimer = new Dictionary<int, float>();
        readonly System.Random rng = new System.Random(4127);
        float machineTimer, blink;
        int dustCount;

        public AmbientFxView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("AmbientFx").transform;
            root.SetParent(parent, false);
            glow = SpriteLibrary.Get("glow");
            Shader a = Resources.Load<Shader>("Shaders/Additive");
            additive = new Material(a != null ? a : Shader.Find("Sprites/Default"));
            blend = new Material(Shader.Find("Sprites/Default"));
        }

        float R01() { return (float)rng.NextDouble(); }
        float Rs() { return (float)rng.NextDouble() * 2f - 1f; }

        P Spawn(Kind k, Vector2 pos, Vector2 vel, float life, float s0, float s1, Color c, float alpha)
        {
            if (glow == null || live.Count >= MaxParticles) return null;
            P p;
            if (free.Count > 0) { p = free[free.Count - 1]; free.RemoveAt(free.Count - 1); }
            else
            {
                p = new P();
                p.R = StationRenderer.NewSprite(root, "Fx", Vector3.zero, 0);
                p.R.sprite = glow;
            }
            p.Kind = k; p.Pos = pos; p.Vel = vel; p.Age = 0f; p.Life = life; p.Size0 = s0; p.Size1 = s1; p.Color = c; p.Alpha = alpha;
            p.Gravity = 0f; p.Phase = R01() * 6.28f;
            // dust and vent air sit under the light overlay (lit only where a lamp is); sparks glow on their own
            p.R.sharedMaterial = k == Kind.Step ? blend : additive;
            p.R.sortingOrder = k == Kind.Spark ? StationRenderer.OrderGlow : k == Kind.Step ? StationRenderer.OrderPawns - 1 : StationRenderer.OrderGas - 1;
            p.R.enabled = true;
            live.Add(p);
            if (k == Kind.Dust) dustCount++;
            return p;
        }

        bool OpenFloor(int x, int y)
        {
            if (!sim.Map.InBounds(x, y) || sim.Map.IsSolid(x, y)) return false;
            return sim.Map.File.turfKind[sim.Map.Index(x, y)] != StationFile.TurfSpace;
        }

        public void Update(float dt)
        {
            Camera cam = Camera.main;
            if (cam == null || glow == null) return;
            float hh = cam.orthographicSize, hw = hh * cam.aspect;
            Vector2 c0 = cam.transform.position;
            Rect view = new Rect(c0.x - hw - 1f, c0.y - hh - 1f, hw * 2f + 2f, hh * 2f + 2f);

            // dust: about one mote per 10 square tiles of floor in view
            int wantDust = Mathf.Min(90, (int)(view.width * view.height / 10f));
            for (int k = 0; k < 3 && dustCount < wantDust; k++)
            {
                Vector2 at = new Vector2(view.xMin + R01() * view.width, view.yMin + R01() * view.height);
                if (!OpenFloor(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y))) continue;
                float s = 0.05f + R01() * 0.05f;
                Spawn(Kind.Dust, at, new Vector2(Rs() * 0.06f, Rs() * 0.04f + 0.02f), 6f + R01() * 7f, s, s, new Color(1f, 0.92f, 0.78f), 0.32f + R01() * 0.26f);
            }

            machineTimer -= dt;
            if (machineTimer <= 0f)
            {
                machineTimer = 0.25f;
                foreach (Machine m in sim.Machines)
                {
                    if (!view.Contains(m.Center)) continue;
                    if (m.Cls == "vent" && m.Active < 1.5f && !m.Welded && m.On && R01() < 0.45f)
                    {
                        Vector2 at = m.Center + new Vector2(Rs() * 0.2f, Rs() * 0.15f);
                        Spawn(Kind.Puff, at, new Vector2(Rs() * 0.15f, 0.25f + R01() * 0.2f), 1.1f + R01() * 0.5f, 0.22f, 0.65f, new Color(0.75f, 0.88f, 1f), 0.10f);
                    }
                    else if (m.Cls == "scrubber" && m.Active < 1.5f && !m.Welded && m.On && R01() < 0.3f)
                    {
                        float a = R01() * 6.28f;
                        Vector2 off = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.7f;
                        Spawn(Kind.Puff, m.Center + off, -off * 1.1f, 0.6f, 0.18f, 0.06f, new Color(0.8f, 1f, 0.85f), 0.08f);
                    }
                    else if (m.Broken && m.Cls != "vent" && m.Cls != "scrubber" && R01() < 0.06f)
                    {
                        int n = 4 + rng.Next(5);
                        for (int i = 0; i < n; i++)
                        {
                            float a = R01() * 6.28f, v = 1.4f + R01() * 2.2f;
                            P s = Spawn(Kind.Spark, m.Center + new Vector2(Rs() * 0.2f, 0.1f), new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f + 0.6f) * v, 0.25f + R01() * 0.3f, 0.09f, 0.03f, new Color(1f, 0.75f + R01() * 0.2f, 0.35f), 1f);
                            if (s != null) s.Gravity = 7f;
                        }
                    }
                }
            }

            // smoke clouds (grenades): grey puffs rolling inside the cloud
            foreach (StationSim.SmokeCloud sc in sim.Smoke)
            {
                if (!view.Contains(sc.At)) continue;
                for (int k = 0; k < 2; k++)
                {
                    float a = R01() * 6.28f, rr = Mathf.Sqrt(R01()) * sc.Radius;
                    Vector2 at = sc.At + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr;
                    float s0 = 0.9f + R01() * 0.8f;
                    Spawn(Kind.Step, at, new Vector2(Rs() * 0.2f, Rs() * 0.2f + 0.05f), 2.2f, s0, s0 * 1.6f, sc.Color, 0.55f * Mathf.Clamp01(sc.Left / 2f));
                }
            }
            // an armed grenade blinks red
            blink -= dt;
            if (blink <= 0f)
            {
                blink = 0.45f;
                foreach (ItemEntity g in sim.Primed)
                {
                    Vector2 at = g.Holder != null ? g.Holder.Position + new Vector2(0.2f, 0f) : g.Container != null ? g.Container.Center : g.Pos;
                    if (!view.Contains(at)) continue;
                    P s = Spawn(Kind.Spark, at + new Vector2(0f, 0.05f), Vector2.zero, 0.25f, 0.22f, 0.14f, new Color(1f, 0.15f, 0.1f), 1f);
                    if (s != null) s.Gravity = 0f;
                }
            }

            // running kicks up floor dust (not in space or without gravity)
            foreach (CrewMember c in sim.Crew)
            {
                if (c.Lying || c.Velocity.sqrMagnitude < 9f || !view.Contains(c.Position) || !sim.Gravity) continue;
                float t;
                stepTimer.TryGetValue(c.Id, out t);
                t -= dt;
                if (t <= 0f)
                {
                    t = 0.16f;
                    if (OpenFloor(c.Cell.x, c.Cell.y))
                        Spawn(Kind.Step, c.Position + new Vector2(Rs() * 0.12f, -0.38f), -c.Velocity * 0.04f + new Vector2(Rs() * 0.1f, 0.08f), 0.45f, 0.14f, 0.36f, new Color(0.62f, 0.6f, 0.56f), 0.22f);
                }
                stepTimer[c.Id] = t;
            }

            for (int i = live.Count - 1; i >= 0; i--)
            {
                P p = live[i];
                p.Age += dt;
                bool outOfView = p.Kind == Kind.Dust && !view.Contains(p.Pos);
                if (p.Age >= p.Life || outOfView)
                {
                    p.R.enabled = false;
                    if (p.Kind == Kind.Dust) dustCount--;
                    live.RemoveAt(i);
                    free.Add(p);
                    continue;
                }
                float k = p.Age / p.Life;
                if (p.Kind == Kind.Dust) p.Vel += new Vector2(Mathf.Sin(Time.time * 0.7f + p.Phase) * 0.02f, Mathf.Cos(Time.time * 0.5f + p.Phase) * 0.015f) * dt;
                p.Vel.y -= p.Gravity * dt;
                if (p.Kind == Kind.Step || p.Kind == Kind.Puff) p.Vel *= 1f - Mathf.Min(1f, dt * 2.5f);
                p.Pos += p.Vel * dt;
                float fade = p.Kind == Kind.Dust ? Mathf.Clamp01(k * 5f) * Mathf.Clamp01((1f - k) * 5f) * (0.75f + 0.25f * Mathf.Sin(Time.time * 2.3f + p.Phase))
                           : p.Kind == Kind.Spark ? 1f - k * k
                           : Mathf.Clamp01(k * 6f) * (1f - k);
                float s = Mathf.Lerp(p.Size0, p.Size1, k);
                Color col = p.Color;
                col.a = p.Alpha * fade;
                p.R.color = col;
                p.R.transform.position = new Vector3(p.Pos.x, p.Pos.y, 0f);
                p.R.transform.localScale = new Vector3(s, s, 1f);
            }
        }

        public void Clear()
        {
            if (additive != null) Object.Destroy(additive);
            if (blend != null) Object.Destroy(blend);
            live.Clear();
            free.Clear();
        }
    }
}
