using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Chargers as BM draws them. Cell charger (cell_charger.dm update_overlays): the cell sits in the slot and the
    /// lamps "ccharger-o0..4" show its charge; while charging the next lamp blinks up from the current level, without
    /// power the lamps run down and go dark. Weapon recharger (recharger.dm): "-empty" with nothing in it,
    /// "-charging" (the running bar) while it fills, "-full" when done, nothing without power.
    /// </summary>
    public class ChargerView
    {
        class View
        {
            public Machine M;
            public SpriteRenderer Item, Lamp;
            public float Drain = -1f;   // seconds since the power went, while the lamps run down
            public bool WasPowered;
        }

        readonly StationSim sim;
        readonly List<View> views = new List<View>();

        public ChargerView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            Transform root = new GameObject("Chargers").transform;
            root.SetParent(parent, false);
            foreach (string cls in new[] { "cell_charger", "recharger" })
                foreach (Machine m in sim.MachinesOf(cls))
                {
                    if (m.ObjIndex < 0) continue;
                    StationObject o = sim.Map.File.objects[m.ObjIndex];
                    // drawn over the charger (and so over its table): BM overlays share the machine's layer
                    Vector3 at = new Vector3(o.x + o.px / 32f + 0.5f, o.y + o.py / 32f + 0.5f, -0.2f);
                    View v = new View { M = m, WasPowered = true };
                    v.Item = StationRenderer.NewSprite(root, "ChargerItem", at, StationRenderer.OrderObjects + 1);
                    v.Lamp = StationRenderer.NewSprite(root, "ChargerLamp", at, StationRenderer.OrderObjects + 2);
                    views.Add(v);
                }
        }

        public void Refresh()
        {
            float t = Time.time, dt = Time.deltaTime;
            foreach (View v in views)
            {
                Machine m = v.M;
                bool removed = m.ObjIndex >= 0 && sim.Map.Removed[m.ObjIndex];
                ItemEntity e = m.Contents.Count > 0 ? m.Contents[0] : null;
                bool power = sim.AreaPowered(m.Area) && !m.Broken && !removed;
                if (v.WasPowered && !power) v.Drain = 0f;
                if (power) v.Drain = -1f;
                v.WasPowered = power;
                if (m.Cls == "cell_charger")
                {
                    v.Item.enabled = e != null && !removed;
                    if (v.Item.enabled) v.Item.sprite = ContentDB.Instance.ItemSprite(e);
                    if (e == null || removed) { v.Lamp.enabled = false; continue; }
                    int level = Mathf.Clamp(Mathf.FloorToInt(e.Charge / 1000f * 4f), 0, 4);
                    if (power)
                    {
                        // charging: the lamp one step above the charge blinks in and out, as if filling up
                        bool charging = e.Charge < 1000f;
                        int shown = charging && Mathf.Repeat(t * 1.6f, 1f) > 0.5f ? Mathf.Min(4, level + 1) : level;
                        v.Lamp.enabled = true;
                        v.Lamp.sprite = SpriteLibrary.Frame("fx_ccharger_o" + shown, t);
                        v.Lamp.color = Color.white;
                    }
                    else if (v.Drain >= 0f)
                    {
                        // the power went: the lamps run down one by one and go out
                        v.Drain += dt;
                        int left = level - Mathf.FloorToInt(v.Drain * 3f);
                        v.Lamp.enabled = left >= 0;
                        if (left >= 0) { v.Lamp.sprite = SpriteLibrary.Get("fx_ccharger_o" + left); v.Lamp.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - v.Drain * 0.4f)); }
                    }
                    else v.Lamp.enabled = false;
                }
                else
                {
                    v.Item.enabled = false;
                    if (removed) { v.Lamp.enabled = false; continue; }
                    string state = null;
                    if (power) state = e == null ? "empty" : e.Charge < 1000f ? "charging" : "full";
                    else if (v.Drain >= 0f && v.Drain < 1.2f) { v.Drain += dt; state = "fail"; }   // a red blink as it dies
                    v.Lamp.enabled = state != null;
                    if (state != null) v.Lamp.sprite = SpriteLibrary.Frame("fx_recharger_" + state, t);
                }
            }
        }
    }
}
