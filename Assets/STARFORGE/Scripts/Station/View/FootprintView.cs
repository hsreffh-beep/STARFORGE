using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Footprints on soft ground: whoever walks over snow, sand, dirt or grass leaves a trail of prints turned the way
    /// they went (deep blue-grey hollows in snow, darker sand, flattened grass), fading over a minute. Only the look:
    /// nothing in the simulation reads them. The prints are a tiny pixel sprite made here, on the art's 32 px grid.
    /// </summary>
    public class FootprintView
    {
        class Print { public SpriteRenderer R; public float Born, A; }

        readonly StationSim sim;
        readonly Transform root;
        readonly System.Func<int, int, int> groundKind;   // TileArt category of the natural ground at a tile, -1 none
        readonly List<Print> prints = new List<Print>();
        readonly Dictionary<int, Vector2> lastStep = new Dictionary<int, Vector2>();
        readonly Dictionary<int, bool> leftFoot = new Dictionary<int, bool>();
        Sprite foot;
        const int Max = 500;
        const float Life = 60f;

        public FootprintView(StationSim sim, Transform parent, System.Func<int, int, int> groundKind)
        {
            this.sim = sim;
            this.groundKind = groundKind;
            root = new GameObject("Footprints").transform;
            root.SetParent(parent, false);
            Texture2D t = new Texture2D(4, 6, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            Color32 c = new Color32(255, 255, 255, 255), e = new Color32(0, 0, 0, 0);
            string[] rows = { ".##.", "####", "####", ".##.", "....", ".##." };
            for (int y = 0; y < 6; y++) for (int x = 0; x < 4; x++) t.SetPixel(x, 5 - y, rows[y][x] == '#' ? c : e);
            t.Apply(false);
            foot = Sprite.Create(t, new Rect(0, 0, 4, 6), new Vector2(0.5f, 0.5f), 32f);
        }

        public void Update()
        {
            float now = Time.time;
            foreach (CrewMember c in sim.Crew)
            {
                if (c.Dead || c.IsSilicon || c.InTransit || c.Lying || c.CarriedBy != null) continue;
                Vector2 last;
                if (!lastStep.TryGetValue(c.Id, out last)) { lastStep[c.Id] = c.Position; continue; }
                Vector2 d = c.Position - last;
                if (d.sqrMagnitude < 0.38f * 0.38f) continue;
                lastStep[c.Id] = c.Position;
                if (d.sqrMagnitude > 4f) continue;   // teleported, thrown
                int kind = groundKind(Mathf.FloorToInt(c.Position.x), Mathf.FloorToInt(c.Position.y));
                if (kind < 0 || kind == TileArt.Rock || kind == TileArt.Basalt || kind == TileArt.Ice || kind == TileArt.Liquid) continue;
                bool lf;
                leftFoot.TryGetValue(c.Id, out lf);
                leftFoot[c.Id] = !lf;
                Vector2 side = new Vector2(-d.y, d.x).normalized * (lf ? 0.07f : -0.07f);
                Print p;
                if (prints.Count < Max) { p = new Print { R = StationRenderer.NewSprite(root, "Print", Vector3.zero, StationRenderer.OrderDecals + 1) }; p.R.sprite = foot; prints.Add(p); }
                else { p = prints[0]; prints.RemoveAt(0); prints.Add(p); }
                p.Born = now;
                p.A = kind == TileArt.Snow ? 0.55f : kind == TileArt.Grass ? 0.35f : 0.4f;
                p.R.enabled = true;
                p.R.color = kind == TileArt.Snow ? new Color(0.45f, 0.55f, 0.72f, 0.55f) : kind == TileArt.Grass ? new Color(0.08f, 0.16f, 0.06f, 0.35f) : new Color(0.25f, 0.17f, 0.1f, 0.4f);
                Vector2 at = c.Position + side + new Vector2(0f, -0.35f);
                p.R.transform.position = new Vector3(at.x, at.y, -0.012f);
                p.R.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
            }
            for (int i = 0; i < prints.Count; i++)
            {
                Print p = prints[i];
                if (!p.R.enabled) continue;
                float age = now - p.Born;
                if (age > Life) { p.R.enabled = false; continue; }
                Color col = p.R.color;
                col.a = p.A * (1f - age / Life);
                p.R.color = col;
            }
        }

        public void Clear() { if (root != null) Object.Destroy(root.gameObject); }
    }
}
