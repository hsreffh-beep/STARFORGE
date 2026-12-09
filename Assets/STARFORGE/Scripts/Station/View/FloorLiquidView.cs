using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Liquid on the floor (StationSim.Liquids): one mesh of tile quads in the liquid's colour, more opaque the deeper it
    /// is, moving with the water shader's swells and caustics (Shaders/LiquidPool: vertex colour), rebuilt when the
    /// liquids change (a few times a second at most).
    /// </summary>
    public class FloorLiquidView
    {
        readonly StationSim sim;
        readonly GameObject go;
        readonly Mesh mesh;
        bool dirty = true;
        readonly System.Action onChange;
        float wait;

        public FloorLiquidView(StationSim sim, Transform parent, int order)
        {
            this.sim = sim;
            go = new GameObject("FloorLiquids");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            Shader sh = Resources.Load<Shader>("Shaders/LiquidPool");
            mr.sharedMaterial = new Material(sh != null ? sh : Shader.Find("Sprites/Default"));
            mr.sortingOrder = order;
            onChange = () => dirty = true;
            sim.LiquidsChanged += onChange;
        }

        public void Update()
        {
            wait -= Time.deltaTime;
            if (!dirty || wait > 0f) return;
            dirty = false;
            wait = 0.2f;
            List<Vector3> v = new List<Vector3>();
            List<Color> c = new List<Color>();
            List<int> t = new List<int>();
            foreach (KeyValuePair<int, LiquidTile> kv in sim.Liquids)
            {
                Int2 p = sim.Map.FromIndex(kv.Key);
                float h = kv.Value.Height;
                if (h <= 0.02f) continue;
                Color col = kv.Value.Color;
                col.a = Mathf.Clamp01(0.22f + h / StationSim.LiquidFull * 0.6f);
                int i = v.Count;
                // a shallow puddle sits inside the tile; deeper water fills it to the edges
                float pad = h < 1f ? 0.18f - h * 0.15f : 0f;
                v.Add(new Vector3(p.x + pad, p.y + pad)); v.Add(new Vector3(p.x + 1 - pad, p.y + pad)); v.Add(new Vector3(p.x + 1 - pad, p.y + 1 - pad)); v.Add(new Vector3(p.x + pad, p.y + 1 - pad));
                c.Add(col); c.Add(col); c.Add(col); c.Add(col);
                t.Add(i); t.Add(i + 2); t.Add(i + 1); t.Add(i); t.Add(i + 3); t.Add(i + 2);
            }
            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
        }

        public void Clear() { sim.LiquidsChanged -= onChange; if (go != null) Object.Destroy(go); }
    }
}
