using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Space behind the station as BM draws it (icons/effects/parallax.dmi, code/_onclick/hud/parallax.dm): a dark star
    /// layer that barely moves, two star layers added on top that drift faster as the camera moves, a soft gas cloud whose
    /// colour changes from sector to sector, and a distant planet. Each layer is a 480 px tile (15 cells) repeated across
    /// the view.
    /// </summary>
    public class ParallaxView
    {
        class Layer { public Transform Quad; public Material Mat; public float Speed; public float Tile; }

        readonly List<Layer> layers = new List<Layer>();
        readonly StationSim sim;
        Transform planet;
        SpriteRenderer planetSr;
        Color gasColor = new Color(0.35f, 0.45f, 0.9f, 0.18f), gasTarget;

        static readonly Color[] SectorGas =
        {
            new Color(0.35f, 0.45f, 0.95f, 0.16f), new Color(0.7f, 0.35f, 0.85f, 0.16f), new Color(0.3f, 0.75f, 0.7f, 0.15f),
            new Color(0.9f, 0.5f, 0.35f, 0.14f), new Color(0.45f, 0.8f, 0.4f, 0.13f), new Color(0.85f, 0.35f, 0.45f, 0.15f),
        };

        public ParallaxView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            Shader sh = Resources.Load<Shader>("Shaders/Parallax");
            Add(parent, sh, "layer1", 0.12f, StationRenderer.OrderSpace, false, Color.white);
            Add(parent, sh, "space_gas", 0.2f, StationRenderer.OrderSpace + 1, true, gasColor);
            Add(parent, sh, "layer2", 0.3f, StationRenderer.OrderSpace + 2, true, new Color(1f, 1f, 1f, 0.9f));
            Add(parent, sh, "layer3", 0.5f, StationRenderer.OrderSpace + 3, true, new Color(1f, 1f, 1f, 0.8f));
            Texture2D pt = Resources.Load<Texture2D>("FX/parallax/planet");
            if (pt != null)
            {
                GameObject go = new GameObject("Planet");
                go.transform.SetParent(parent, false);
                planetSr = go.AddComponent<SpriteRenderer>();
                planetSr.sprite = Sprite.Create(pt, new Rect(0, 0, pt.width, pt.height), new Vector2(0.5f, 0.5f), 32f);
                planetSr.sortingOrder = StationRenderer.OrderSpace + 4;
                planetSr.color = new Color(1f, 1f, 1f, 0.85f);
                planet = go.transform;
            }
            gasTarget = gasColor;
        }

        void Add(Transform parent, Shader sh, string name, float speed, int order, bool additive, Color tint)
        {
            Texture2D t = Resources.Load<Texture2D>("FX/parallax/" + name);
            if (t == null || sh == null) return;
            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = FilterMode.Point;
            Material m = new Material(sh);
            m.mainTexture = t;
            m.SetColor("_Color", tint);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            GameObject q = new GameObject("Parallax_" + name);
            q.transform.SetParent(parent, false);
            Mesh mesh = new Mesh();
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(-0.5f, 0.5f), new Vector3(0.5f, 0.5f), new Vector3(0.5f, -0.5f) };
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            q.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = q.AddComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.sortingOrder = order;
            layers.Add(new Layer { Quad = q.transform, Mat = m, Speed = speed, Tile = t.width / 32f });
        }

        float hyper, hyperTravel;

        public void Refresh(Camera cam)
        {
            if (cam == null) return;
            float h = cam.orthographicSize * 2f, w = h * cam.aspect;
            Vector3 c = cam.transform.position;
            StationSector s = sim.SectorAt(new Vector2(c.x, c.y));
            // bluespace (the transit sector): the stars smear into lines rushing past, like a jump to lightspeed
            bool inJump = s != null && s.kind == "transit";
            hyper = Mathf.MoveTowards(hyper, inJump ? 1f : 0f, Time.deltaTime * (inJump ? 0.7f : 2.5f));
            float ease = hyper * hyper * (3f - 2f * hyper);
            hyperTravel += Time.deltaTime * ease * 55f;
            float stretch = 1f + 14f * ease;
            for (int li = 0; li < layers.Count; li++)
            {
                Layer l = layers[li];
                l.Quad.position = new Vector3(c.x, c.y, 5f);
                l.Quad.localScale = new Vector3(w + 2f, h + 2f, 1f);
                l.Mat.mainTextureScale = new Vector2((w + 2f) / l.Tile / stretch, (h + 2f) / l.Tile);
                l.Mat.mainTextureOffset = new Vector2((c.x * l.Speed + hyperTravel * (0.4f + li * 0.35f)) / l.Tile, c.y * l.Speed / l.Tile);
            }
            // the gas cloud takes the colour of the sector the camera is in, slowly (in the jump: the blue of the tunnel)
            int idx = s != null ? System.Array.IndexOf(sim.Map.File.sectors, s) : 0;
            gasTarget = inJump ? new Color(0.25f, 0.45f, 1f, gasTarget.a) : SectorGas[Mathf.Abs(idx) % SectorGas.Length];
            gasColor = Color.Lerp(gasColor, gasTarget, Time.deltaTime * (inJump ? 2f : 0.6f));
            if (layers.Count > 1) layers[1].Mat.SetColor("_Color", gasColor);
            if (planet != null) planet.gameObject.SetActive(hyper < 0.25f);   // no planet in the jump: only the tunnel
            if (planet != null)
            {
                // far away: it hardly moves against the stars, and sits off to the north-east of the station
                float px = sim.Map.Width * 0.5f, py = sim.Map.Height * 0.5f;
                planet.position = new Vector3(c.x + w * 0.3f - (c.x - px) * 0.03f, c.y + h * 0.24f - (c.y - py) * 0.03f, 4f);
                planet.localScale = Vector3.one * 2.4f;
            }
        }
    }
}
