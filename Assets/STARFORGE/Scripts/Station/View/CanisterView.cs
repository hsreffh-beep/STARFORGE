using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Canister overlays as BM canister.dm update_overlays draws them (Tools/import_canister.py): "can-connector" while
    /// wrenched onto a port, and the pressure lights — can-o3 from 40 atm, can-o2 from 10, can-o1 from 5, can-o0 from 10 kPa.
    /// </summary>
    public class CanisterView
    {
        class View { public Machine M; public SpriteRenderer Port, Light; }

        readonly StationSim sim;
        readonly List<View> views = new List<View>();
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        static Sprite S(string name)
        {
            Sprite s;
            if (sprites.TryGetValue(name, out s)) return s;
            Texture2D t = Resources.Load<Texture2D>("FX/canister/" + name);
            if (t != null) t.filterMode = FilterMode.Point;
            s = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.zero, 32f, 0, SpriteMeshType.FullRect) : null;
            sprites[name] = s;
            return s;
        }

        public CanisterView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            Transform root = new GameObject("Canisters").transform;
            root.SetParent(parent, false);
            foreach (Machine m in sim.MachinesOf("canister"))
            {
                if (m.ObjIndex < 0) continue;
                View v = new View { M = m };
                v.Port = StationRenderer.NewSprite(root, "CanPort", Vector3.zero, StationRenderer.OrderObjects + 1);
                v.Light = StationRenderer.NewSprite(root, "CanLight", Vector3.zero, StationRenderer.OrderObjects + 1);
                v.Port.sprite = S("can-connector");
                views.Add(v);
            }
        }

        /// <summary>canister.dm pressure_band, as the overlay state.</summary>
        public static string PressureLight(float kpa)
        {
            const float atm = 101.325f;
            return kpa >= 40f * atm ? "can-o3" : kpa >= 10f * atm ? "can-o2" : kpa >= 5f * atm ? "can-o1" : kpa >= 10f ? "can-o0" : null;
        }

        public void Refresh()
        {
            foreach (View v in views)
            {
                Machine m = v.M;
                bool gone = m.ObjIndex < 0 || sim.Map.Removed[m.ObjIndex] || m.Broken;
                StationObject o = gone ? null : sim.Map.File.objects[m.ObjIndex];
                Vector3 at = o != null ? new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f) : Vector3.zero;
                v.Port.enabled = !gone && m.PortConnected;
                v.Port.transform.position = at;
                string light = gone || m.Gas == null ? null : PressureLight(m.Gas.Pressure);
                v.Light.enabled = light != null;
                if (light != null) { v.Light.sprite = S(light); v.Light.transform.position = at; }
            }
        }
    }
}
