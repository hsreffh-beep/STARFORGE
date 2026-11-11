using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Plants in the trays (BM update_icon_plant: growth stage = age / maturation × growthstages, the harvest or dead
    /// sprite) and the tray lights (update_icon_lights: low water, low nutrients, low health, alert, harvest).
    /// </summary>
    public class PlantView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();
        static readonly string[] Lights = { "tray_lowwater", "tray_lownutri", "tray_lowhealth", "tray_alert", "tray_harvest" };

        public PlantView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Plants").transform;
            root.SetParent(parent, false);
        }

        SpriteRenderer Next(ref int n)
        {
            if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Plant", Vector3.zero, StationRenderer.OrderObjects + 2));
            SpriteRenderer v = views[n++];
            v.enabled = true;
            return v;
        }

        public void Refresh()
        {
            int n = 0;
            foreach (Machine m in sim.MachinesOf("hydro_tray"))
            {
                PlantTray t = m.Plant;
                if (t == null) continue;
                Vector3 at = new Vector3(m.X + 0.5f, m.Y + 0.5f + (t.Soil ? 0f : 0.25f), 0f);   // trays sit at pixel_z 8
                if (t.Seed != null && !string.IsNullOrEmpty(t.Seed.Def.sprite))
                {
                    Sprite[] f = SpriteLibrary.Frames(t.Seed.Def.sprite);
                    int stages = Mathf.Max(1, t.Seed.Def.growthstages);
                    int i = t.Dead ? stages + 1 : t.Harvest ? stages : Mathf.Clamp(Mathf.RoundToInt((float)t.Age / Mathf.Max(1, t.Seed.Maturation) * stages), 1, stages) - 1;
                    SpriteRenderer v = Next(ref n);
                    v.sprite = f[Mathf.Clamp(i, 0, f.Length - 1)];
                    v.transform.position = at;
                    v.sortingOrder = StationRenderer.OrderObjects + 2;
                }
                if (t.Soil) continue;   // soil has no lights
                bool[] on = { t.Water <= 10f, t.Nutri.Total <= 2f, t.Seed != null && t.Health <= t.Seed.Endurance / 2f, t.Weeds >= 5f || t.Pests >= 5f || t.Toxic >= 40f, t.Harvest };
                for (int k = 0; k < Lights.Length; k++)
                {
                    if (!on[k] || (k == 2 && t.Seed == null)) continue;
                    SpriteRenderer v = Next(ref n);
                    v.sprite = SpriteLibrary.Get(Lights[k]);
                    v.transform.position = at;
                    v.sortingOrder = StationRenderer.OrderObjects + 3;
                }
            }
            for (int i = n; i < views.Count; i++) views[i].enabled = false;
        }
    }
}
