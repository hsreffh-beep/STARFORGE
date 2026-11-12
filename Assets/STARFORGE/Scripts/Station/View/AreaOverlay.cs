using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// StrongDMM's View → Show Area / Area Borders in the game: every area tinted with its own colour over the map, its
    /// edge drawn as a line, space left clear. One texture for the whole map (4 pixels a tile, so a border is a thin line
    /// inside the tile), rebuilt when a tile changes area (the area brush).
    /// </summary>
    public class AreaOverlay
    {
        const int Px = 4;
        readonly StationSim sim;
        readonly SpriteRenderer view;
        Texture2D tex;
        int builtVersion = -1;
        bool builtBorders;

        public AreaOverlay(StationSim sim, Transform root)
        {
            this.sim = sim;
            view = StationRenderer.NewSprite(root, "AreaOverlay", new Vector3(0f, 0f, -0.5f), StationRenderer.OrderMarkers + 2);
            view.enabled = false;
        }

        public void Update()
        {
            bool on = StationUI.ShowAreas;
            view.enabled = on;
            if (!on) return;
            if (tex != null && builtVersion == sim.AreaVersion && builtBorders == StationUI.AreaBorders) return;
            builtVersion = sim.AreaVersion;
            builtBorders = StationUI.AreaBorders;
            Build();
        }

        void Build()
        {
            StationFile f = sim.Map.File;
            int w = f.width, h = f.height;
            if (tex == null)
            {
                tex = new Texture2D(w * Px, h * Px, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                view.sprite = Sprite.Create(tex, new Rect(0, 0, w * Px, h * Px), Vector2.zero, Px, 0, SpriteMeshType.FullRect);
            }
            Color32[] px = new Color32[w * Px * h * Px];
            Color32[] fill = new Color32[f.areas.Length], edge = new Color32[f.areas.Length];
            for (int a = 0; a < f.areas.Length; a++)
            {
                fill[a] = StationUI.AreaColor(a, f.areas[a].power == 2 ? 0f : 0.12f);
                edge[a] = StationUI.AreaColor(a, f.areas[a].power == 2 ? 0f : 0.9f);
            }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int a = f.area[x + y * w];
                    bool l = x > 0 && f.area[x - 1 + y * w] != a, r = x < w - 1 && f.area[x + 1 + y * w] != a;
                    bool d = y > 0 && f.area[x + (y - 1) * w] != a, u = y < h - 1 && f.area[x + (y + 1) * w] != a;
                    for (int py = 0; py < Px; py++)
                        for (int qx = 0; qx < Px; qx++)
                        {
                            bool border = StationUI.AreaBorders && ((l && qx == 0) || (r && qx == Px - 1) || (d && py == 0) || (u && py == Px - 1));
                            px[(y * Px + py) * w * Px + x * Px + qx] = border ? edge[a] : fill[a];
                        }
                }
            tex.SetPixels32(px);
            tex.Apply(false);
        }
    }
}
