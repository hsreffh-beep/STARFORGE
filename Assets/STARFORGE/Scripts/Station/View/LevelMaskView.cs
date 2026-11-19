using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Z-levels on one stitched map. BM keeps the station's space, Lavaland, the xenoarch cave, CentCom and the rest on
    /// separate z-levels, each a world of its own. Here they lie side by side, so the camera hides every level but the one
    /// it looks at: four black slabs cover everything outside that level's bounds (above the world, under the UI).
    /// The space level is the whole width below the void band; any other level is its own sector.
    /// </summary>
    public class LevelMaskView
    {
        readonly StationSim sim;
        readonly Transform[] slabs = new Transform[4];
        Rect current = new Rect(-1, -1, 0, 0);

        public LevelMaskView(StationSim sim, Transform root, int order)
        {
            this.sim = sim;
            Material mat = new Material(StationRenderer.DefaultSpriteMaterial());
            mat.color = Color.black;
            Texture2D white = Texture2D.whiteTexture;
            mat.mainTexture = white;
            for (int k = 0; k < 4; k++)
            {
                GameObject go = new GameObject("LevelMask" + k);
                go.transform.SetParent(root, false);
                Mesh m = new Mesh();
                m.vertices = new[] { new Vector3(0f, 0f), new Vector3(0f, 1f), new Vector3(1f, 1f), new Vector3(1f, 0f) };
                m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
                m.colors = new[] { Color.black, Color.black, Color.black, Color.black };
                m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.sortingOrder = order;
                slabs[k] = go.transform;
            }
        }

        /// <summary>The bounds of the level a point is on.</summary>
        public static Rect LevelRect(StationSim sim, Vector2 p)
        {
            StationMap map = sim.Map;
            if (p.y < sim.SpaceHeight) return new Rect(0, 0, map.Width, sim.SpaceHeight);
            foreach (StationSector s in map.File.sectors ?? new StationSector[0])
            {
                if (s.kind == "station" || s.kind == "space") continue;
                if (p.x >= s.x && p.x < s.x + s.w && p.y >= s.y && p.y < s.y + s.h) return new Rect(s.x, s.y, s.w, s.h);
            }
            // in the void between levels (an admin ghost): show it all
            return new Rect(-10000, -10000, 20000, 20000);
        }

        public void Update(Vector2 lookAt)
        {
            Rect r = LevelRect(sim, lookAt);
            if (r == current) return;
            current = r;
            const float far = 4000f;
            Place(slabs[0], r.xMin - far, r.yMin - far, far, r.height + far * 2f);       // west
            Place(slabs[1], r.xMax, r.yMin - far, far, r.height + far * 2f);            // east
            Place(slabs[2], r.xMin, r.yMin - far, r.width, far);                         // south
            Place(slabs[3], r.xMin, r.yMax, r.width, far);                               // north
        }

        static void Place(Transform t, float x, float y, float w, float h)
        {
            t.localPosition = new Vector3(x, y, 0f);
            t.localScale = new Vector3(w, h, 1f);
        }

        public void Clear()
        {
            foreach (Transform t in slabs) if (t != null) Object.Destroy(t.gameObject);
        }
    }
}
