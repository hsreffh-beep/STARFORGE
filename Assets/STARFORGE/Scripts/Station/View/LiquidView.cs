using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Lava and pool water that move: one mesh of tile quads for each, with an animated shader (Shaders/LiquidLava:
    /// a flowing crust with glowing seams, drawn additively above the light map because lava gives light;
    /// Shaders/LiquidWater: caustic lines and ripples, drawn under the light map so the room's lamps light it).
    /// The station's lava and pools do not change shape, so the meshes are built once.
    /// </summary>
    public class LiquidView
    {
        readonly List<GameObject> made = new List<GameObject>();

        public LiquidView(StationSim sim, Transform root, int lavaOrder, int waterOrder)
        {
            StationMap map = sim.Map;
            List<Int2> lava = new List<Int2>(), water = new List<Int2>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                {
                    Int2 c = new Int2(x, y);
                    if (sim.IsLava(c)) lava.Add(c);
                    else if (sim.IsPool(c) || sim.IsPlanetWater(c)) water.Add(c);   // pools and the planetoid's seas
                }
            // where the water is (one texel a tile): the water shader reads it smoothed to find its shores (surf, shallows)
            if (water.Count > 0)
            {
                shore = new Texture2D(map.Width, map.Height, TextureFormat.R8, false);
                shore.filterMode = FilterMode.Bilinear;
                shore.wrapMode = TextureWrapMode.Clamp;
                byte[] px = new byte[map.Width * map.Height];
                foreach (Int2 c in water) px[c.x + c.y * map.Width] = 255;
                shore.LoadRawTextureData(px);
                shore.Apply(false);
                mapSize = new Vector4(map.Width, map.Height, 0f, 0f);
            }
            if (lava.Count > 0)
            {
                lavaMask = new Texture2D(map.Width, map.Height, TextureFormat.R8, false);
                lavaMask.filterMode = FilterMode.Bilinear;
                lavaMask.wrapMode = TextureWrapMode.Clamp;
                byte[] lp = new byte[map.Width * map.Height];
                foreach (Int2 c in lava) lp[c.x + c.y * map.Width] = 255;
                lavaMask.LoadRawTextureData(lp);
                lavaMask.Apply(false);
                mapSize = new Vector4(map.Width, map.Height, 0f, 0f);
            }
            Build(root, "Lava", lava, "Shaders/LiquidLava", lavaOrder);
            Build(root, "PoolWater", water, "Shaders/LiquidWater", waterOrder);
        }

        Texture2D shore, lavaMask;
        Vector4 mapSize;

        void Build(Transform root, string name, List<Int2> cells, string shader, int order)
        {
            if (cells.Count == 0) return;
            Shader sh = Resources.Load<Shader>(shader);
            if (sh == null || !sh.isSupported) return;
            Material mat = new Material(sh);
            mat.hideFlags = HideFlags.HideAndDontSave;
            if (shore != null && mat.HasProperty("_Shore")) { mat.SetTexture("_Shore", shore); mat.SetVector("_MapSize", mapSize); }
            if (lavaMask != null && mat.HasProperty("_LavaMask")) { mat.SetTexture("_LavaMask", lavaMask); mat.SetVector("_MapSize", mapSize); }
            // meshes of up to 16000 quads (16-bit indices)
            for (int start = 0; start < cells.Count; start += 16000)
            {
                int count = Mathf.Min(16000, cells.Count - start);
                Vector3[] v = new Vector3[count * 4];
                int[] t = new int[count * 6];
                for (int k = 0; k < count; k++)
                {
                    Int2 c = cells[start + k];
                    v[k * 4] = new Vector3(c.x, c.y, 0f); v[k * 4 + 1] = new Vector3(c.x + 1, c.y, 0f);
                    v[k * 4 + 2] = new Vector3(c.x + 1, c.y + 1, 0f); v[k * 4 + 3] = new Vector3(c.x, c.y + 1, 0f);
                    t[k * 6] = k * 4; t[k * 6 + 1] = k * 4 + 2; t[k * 6 + 2] = k * 4 + 1;
                    t[k * 6 + 3] = k * 4; t[k * 6 + 4] = k * 4 + 3; t[k * 6 + 5] = k * 4 + 2;
                }
                Mesh mesh = new Mesh();
                mesh.vertices = v;
                mesh.triangles = t;
                mesh.RecalculateBounds();
                GameObject go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = order;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                made.Add(go);
            }
        }

        public void Clear()
        {
            foreach (GameObject go in made) if (go != null) Object.Destroy(go);
            made.Clear();
            if (shore != null) { Object.Destroy(shore); shore = null; }
            if (lavaMask != null) { Object.Destroy(lavaMask); lavaMask = null; }
        }
    }
}
