using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Emitters, their beams and the reflectors as BM draws them. A switched-on emitter shows "emitter_+a" (lit, per
    /// direction); a shot is the hitscan tracer "emitter" laid tile by tile along the beam, bent at each mirror, with
    /// the muzzle flash at the emitter and the impact where it stopped, fading out in 0.6 s (they sit above the light
    /// map: a beam lights itself). Reflectors (reflector.dm Initialize) are "reflector_base" with the mirror overlay
    /// turned to rotation_angle.
    /// </summary>
    public class EngineBeamView
    {
        class EmitterView { public Machine M; public SpriteRenderer On; }
        class ReflectorView { public Reflector R; public SpriteRenderer Base, Mirror; }

        readonly StationSim sim;
        readonly Transform root;
        readonly List<EmitterView> emitters = new List<EmitterView>();
        readonly List<ReflectorView> reflectors = new List<ReflectorView>();
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        static Material additive;

        public EngineBeamView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("EngineBeams").transform;
            root.SetParent(parent, false);
            if (additive == null) { Shader a = Resources.Load<Shader>("Shaders/Additive"); additive = new Material(a != null ? a : Shader.Find("Sprites/Default")); }
            foreach (Machine m in sim.MachinesOf("emitter"))
            {
                EmitterView v = new EmitterView { M = m };
                v.On = StationRenderer.NewSprite(root, "EmitterOn", new Vector3(m.X + 0.5f, m.Y + 0.5f, -0.2f), StationRenderer.OrderObjects + 1);
                string d = DirLetter(m.Info != null ? m.Info.dir : 2);
                v.On.sprite = SpriteLibrary.Get("fx_emitter_on_" + d);
                emitters.Add(v);
            }
            sim.LoadReflectors();
            foreach (Reflector r in sim.Reflectors)
            {
                ReflectorView v = new ReflectorView { R = r };
                Vector3 at = new Vector3(r.X + 0.5f, r.Y + 0.5f, -0.2f);
                v.Base = StationRenderer.NewSprite(root, "ReflectorBase", at, StationRenderer.OrderObjects + 1);
                v.Base.sprite = SpriteLibrary.Get("fx_reflector_base");
                v.Mirror = StationRenderer.NewSprite(root, "ReflectorMirror", at, StationRenderer.OrderObjects + 2);
                v.Mirror.sprite = SpriteLibrary.Get("fx_reflector_" + r.Kind);
                reflectors.Add(v);
            }
        }

        static string DirLetter(int dir) { return dir == 1 ? "n" : dir == 4 ? "e" : dir == 8 ? "w" : "s"; }

        SpriteRenderer Pooled(int i)
        {
            while (pool.Count <= i)
            {
                SpriteRenderer sr = StationRenderer.NewSprite(root, "Beam", Vector3.zero, StationRenderer.OrderGlow);
                sr.sharedMaterial = additive;
                pool.Add(sr);
            }
            return pool[i];
        }

        public void Refresh()
        {
            foreach (EmitterView v in emitters)
            {
                Machine m = v.M;
                v.On.enabled = sim.EmitterActive(m) && !(m.ObjIndex >= 0 && sim.Map.Removed[m.ObjIndex]);
            }
            foreach (ReflectorView v in reflectors)
            {
                bool gone = sim.Map.Removed[v.R.Obj];
                v.Base.enabled = v.Mirror.enabled = !gone;
                v.Mirror.transform.localRotation = Quaternion.Euler(0f, 0f, -v.R.Angle);   // BYOND turn() is clockwise
            }
            int used = 0;
            foreach (BeamTrace b in sim.Beams)
            {
                float age = sim.Elapsed - b.Born;
                float alpha = Mathf.Clamp01(1f - age / 0.6f);
                if (alpha <= 0f || b.Points.Count < 2) continue;
                Color c = new Color(1f, 1f, 1f, alpha);
                // muzzle at the emitter, then the tracer one tile at a time along each straight piece
                for (int s = 0; s + 1 < b.Points.Count; s++)
                {
                    Vector2 a = b.Points[s], z = b.Points[s + 1];
                    Vector2 d = z - a;
                    int tiles = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y))));
                    float rot = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f;   // the tracer points north
                    for (int k = 0; k < tiles; k++)
                    {
                        SpriteRenderer sr = Pooled(used++);
                        bool first = s == 0 && k == 0;
                        sr.sprite = SpriteLibrary.Get(first ? "fx_beam_emitter_muzzle" : "fx_beam_emitter");
                        Vector2 p = a + d * ((k + 0.5f) / tiles);
                        sr.transform.position = new Vector3(p.x, p.y, -0.5f);
                        sr.transform.localScale = new Vector3(1f, d.magnitude / tiles, 1f);
                        sr.transform.localRotation = Quaternion.Euler(0f, 0f, rot);
                        sr.color = c;
                        sr.enabled = true;
                    }
                }
                if (b.Impact)
                {
                    Vector2 a = b.Points[b.Points.Count - 2], z = b.Points[b.Points.Count - 1];
                    SpriteRenderer sr = Pooled(used++);
                    sr.sprite = SpriteLibrary.Get("fx_beam_emitter_impact");
                    sr.transform.position = new Vector3(z.x, z.y, -0.5f);
                    sr.transform.localScale = Vector3.one;
                    sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(z.y - a.y, z.x - a.x) * Mathf.Rad2Deg - 90f);
                    sr.color = c;
                    sr.enabled = true;
                }
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }
    }
}
