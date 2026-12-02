using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Sleepers and cryo cells on the map. Their BM icons have four facings and, for the cell,
    /// an eight-frame working shimmer (cryogenics.dmi), so the static atlas sprite cannot show the
    /// state: the base pass skips these objects (see IsMed) and this view draws the right frame.
    /// Shoes, items and people still draw over it in the usual order.</summary>
    public class MedView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly HashSet<int> med = new HashSet<int>();
        readonly List<Machine> list = new List<Machine>();
        readonly Dictionary<Machine, SpriteRenderer> views = new Dictionary<Machine, SpriteRenderer>();

        public MedView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("MedMachines").transform;
            root.SetParent(parent, false);
            foreach (Machine m in sim.Machines)
                if (IsMedCls(m.Cls) && m.ObjIndex >= 0 && m.ObjIndex < sim.Map.File.objects.Length)
                    { med.Add(m.ObjIndex); list.Add(m); }
        }

        public bool IsMed(int objIndex) { return med.Contains(objIndex); }

        static bool IsMedCls(string cls) { return cls == "sleeper" || cls == "cryo"; }

        static int DirIndex(int dir)
        {
            switch (dir)
            {
                case 1: return 1;   // north
                case 4: return 2;   // east
                case 8: return 3;   // west
                default: return 0;  // south
            }
        }

        SpriteRenderer View(Machine m)
        {
            SpriteRenderer v;
            if (views.TryGetValue(m, out v)) return v;
            v = StationRenderer.NewSprite(root, "Med", Vector3.zero, StationRenderer.OrderObjects + 1);
            views[m] = v;
            return v;
        }

        public void Refresh()
        {
            float now = Time.time;
            foreach (Machine m in list)
            {
                StationObject o = sim.Map.File.objects[m.ObjIndex];
                bool visible = !sim.Map.Removed[m.ObjIndex] && !sim.Map.Away(o.x, o.y);
                SpriteRenderer v = View(m);
                if (!visible) { v.enabled = false; continue; }

                string state;
                bool anim = false;
                if (m.Cls == "sleeper")
                {
                    // BM: the bed stands open until someone lies down (state_open = TRUE, close_machine on entry)
                    state = m.Occupant == null ? "med_sleeper_open" : "med_sleeper";
                }
                else
                {
                    bool working = !sim.MachineUnpowered(m) && m.On;
                    if (m.Opened) state = "med_cryo_open";                 // BM open_machine: the pod stands open
                    else if (!working) state = "med_cryo_off";              // pod-off + cover-off
                    else { state = "med_cryo_on"; anim = true; }            // pod-on + the animated cover-on overlay
                }

                Sprite[] frames = SpriteLibrary.Frames(state);
                int per = Mathf.Max(1, frames.Length / 4);   // four facings, frames inside each
                int frame = 0;
                if (anim && per > 1)
                {
                    float fps = SpriteLibrary.Fps(state);
                    frame = Mathf.FloorToInt(now * Mathf.Max(0.1f, fps)) % per;
                    if (frame < 0) frame = 0;
                }
                int idx = Mathf.Clamp(DirIndex(m.Info != null ? m.Info.dir : 2) * per + frame, 0, frames.Length - 1);
                Sprite sprite = frames[idx];
                v.sprite = sprite;
                v.enabled = true;
                v.sortingOrder = o.layer >= 4f ? StationRenderer.OrderHigh : StationRenderer.OrderObjects + 1;
                v.transform.position = new Vector3(o.x + 0.5f, o.y + sprite.rect.height / 64f, 0f);
            }
        }
    }
}
