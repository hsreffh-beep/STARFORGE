using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Ridden vehicles (BM vehicles.dmi by direction) under their riders; a wheelchair's backrest goes over the rider.</summary>
    public class VehicleView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> views = new List<SpriteRenderer>();

        public VehicleView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Vehicles").transform;
            root.SetParent(parent, false);
        }

        SpriteRenderer Next(ref int n)
        {
            if (n >= views.Count) views.Add(StationRenderer.NewSprite(root, "Vehicle", Vector3.zero, StationRenderer.OrderPawns - 1));
            SpriteRenderer v = views[n++];
            v.enabled = true;
            return v;
        }

        public void Refresh()
        {
            int n = 0;
            foreach (Vehicle v in sim.VehicleList)
            {
                Sprite[] f = SpriteLibrary.Frames(v.Def.sprite);
                SpriteRenderer s = Next(ref n);
                s.sprite = f[Mathf.Clamp(v.Dir, 0, f.Length - 1)];
                s.transform.position = new Vector3(v.Pos.x, v.Pos.y, v.Pos.y * 0.01f);
                s.sortingOrder = StationRenderer.OrderPawns - 1;
                if (v.Rider != null && v.Def.sprite == "veh_wheelchair")
                {
                    Sprite[] o = SpriteLibrary.Frames("veh_wheelchair_overlay");
                    SpriteRenderer back = Next(ref n);
                    back.sprite = o[Mathf.Clamp(v.Dir, 0, o.Length - 1)];
                    back.transform.position = s.transform.position;
                    back.sortingOrder = StationRenderer.OrderPawns + 2;
                }
            }
            for (int i = n; i < views.Count; i++) views[i].enabled = false;
        }
    }
}
