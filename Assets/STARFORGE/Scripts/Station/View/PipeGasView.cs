using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The gas inside the pipes, seen through them: a thin animated stream along every pipe that is drawn.
    /// The stream is coloured by its net's mixture, weighted by mole fraction:
    ///   plasma violet, tritium green, nitrous oxide white, CO₂ grey, water vapour pale, oxygen pale blue, nitrogen nearly clear.
    /// Density and speed come from the pressure:
    ///   - opacity grows with log(P), so a 4500 kPa tank line reads denser than a 100 kPa distro;
    ///   - the pulses run at a speed ∝ √P, the speed of a gas pushed by its own pressure.
    /// A hot mixture glows like a heated body: from about 800 K red, towards 2000 K orange-white.
    /// Empty pipes show nothing.
    /// </summary>
    public class PipeGasView
    {
        const float Half = 0.045f;   // the stream's half width, in tiles (a pipe is about 4 px of 32)
        readonly GameObject go;
        readonly Mesh mesh;
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Color> col = new List<Color>();
        readonly List<Vector2> uv = new List<Vector2>(), uv2 = new List<Vector2>();
        readonly List<int> tri = new List<int>();

        public PipeGasView(Transform root, int order)
        {
            Shader sh = Resources.Load<Shader>("Shaders/PipeGas");
            if (sh == null || !sh.isSupported) return;
            Material mat = new Material(sh);
            mat.hideFlags = HideFlags.HideAndDontSave;
            mesh = new Mesh();
            mesh.MarkDynamic();
            go = new GameObject("PipeGas");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.sortingOrder = order;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        public static int LastQuads;
        public void Begin() { v.Clear(); col.Clear(); uv.Clear(); uv2.Clear(); tri.Clear(); }

        /// <summary>The colour and opacity of a mixture as seen in a pipe; alpha 0 when there is nothing to see.</summary>
        public static Color GasColor(GasMix g, out float speed)
        {
            speed = 0f;
            if (g == null) return Color.clear;
            float m = g.Moles;
            float p = g.Pressure;
            if (m <= 0.01f || p < 1f) return Color.clear;
            // mole-weighted colour of the components
            Color c = (new Color(0.62f, 0.78f, 1f) * g.O2 + new Color(0.85f, 0.88f, 0.92f) * g.N2 + new Color(0.55f, 0.55f, 0.58f) * g.CO2
                       + new Color(0.85f, 0.25f, 1f) * g.Pl + new Color(1f, 1f, 1f) * g.N2O + new Color(0.8f, 0.9f, 1f) * g.H2O
                       + new Color(0.3f, 1f, 0.4f) * g.Trit) / m;
            // how strongly each component shows: clear air is faint, coloured gases are vivid
            float vivid = (g.O2 * 0.35f + g.N2 * 0.2f + g.CO2 * 0.6f + g.Pl * 1f + g.N2O * 0.8f + g.H2O * 0.6f + g.Trit * 1f) / m;
            // a heated body: incandescence from ~800 K (Draper point), orange-white by 2000 K
            float glow = Mathf.Clamp01((g.Temp - 800f) / 1200f);
            if (glow > 0f) c = Color.Lerp(c, Color.Lerp(new Color(1f, 0.25f, 0.05f), new Color(1f, 0.85f, 0.6f), glow), Mathf.Sqrt(glow));
            float density = Mathf.Clamp01(Mathf.Log10(1f + p / 20f) / 2.4f);   // 100 kPa ≈ 0.32, 4500 kPa ≈ 0.98
            c.a = Mathf.Clamp01(density * (0.8f + 0.6f * Mathf.Max(vivid, glow)));
            speed = Mathf.Sqrt(p / 100f) * 0.9f;   // tiles a second: ~0.9 at one atmosphere
            return c;
        }

        /// <summary>One arm of a pipe: from the tile's centre (shifted by the piping layer) to its edge in direction d (BM 1 N, 2 S, 4 E, 8 W).</summary>
        public void Arm(int x, int y, int d, Vector2 shift, Color c, float speed)
        {
            if (c.a <= 0.01f) return;
            Vector2 a = new Vector2(x + 0.5f, y + 0.5f) + shift;
            Vector2 dir = d == 1 ? Vector2.up : d == 2 ? Vector2.down : d == 4 ? Vector2.right : Vector2.left;
            Vector2 b = a + dir * 0.5f;
            Vector2 side = new Vector2(-dir.y, dir.x) * Half;
            int i = v.Count;
            v.Add(a - side); v.Add(a + side); v.Add(b + side); v.Add(b - side);
            for (int k = 0; k < 4; k++) col.Add(c);
            // uv.x: distance along the run in world tiles, so neighbouring tiles join; uv.y: across, 0..1
            float sa = dir.x != 0f ? a.x : a.y, sb = dir.x != 0f ? b.x : b.y;
            uv.Add(new Vector2(sa, 0f)); uv.Add(new Vector2(sa, 1f)); uv.Add(new Vector2(sb, 1f)); uv.Add(new Vector2(sb, 0f));
            Vector2 s2 = new Vector2(speed, (x * 7 + y * 13) % 17 / 17f);
            for (int k = 0; k < 4; k++) uv2.Add(s2);
            tri.Add(i); tri.Add(i + 2); tri.Add(i + 1);
            tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
        }

        public void End()
        {
            if (mesh == null) return;
            mesh.Clear();
            if (v.Count > 65000) { v.RemoveRange(65000, v.Count - 65000); }   // 16-bit indices
            int quads = v.Count / 4;
            LastQuads = quads;
            mesh.SetVertices(v.GetRange(0, quads * 4));
            mesh.SetColors(col.GetRange(0, quads * 4));
            mesh.SetUVs(0, uv.GetRange(0, quads * 4));
            mesh.SetUVs(1, uv2.GetRange(0, quads * 4));
            mesh.SetTriangles(tri.GetRange(0, quads * 6), 0);
            mesh.RecalculateBounds();
        }

        public void Clear()
        {
            if (go != null) Object.Destroy(go);
        }
    }
}
