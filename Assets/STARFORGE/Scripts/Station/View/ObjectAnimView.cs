using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class AnimBinding { public string type; public int dir; public string sprite; public string kind; public int w; public int h; public int ox; public int oy; }
    [Serializable] class AnimFile { public AnimBinding[] anims = new AnimBinding[0]; }

    /// <summary>
    /// Animated overlays over the static station art (Tools/import_anims.py): closet doors swinging open and shut the
    /// way BM's animate_door does, the extinguisher cabinet door, fabricators while printing, computer screens and every
    /// object whose BM icon has more than one frame (cameras, vending machines, newscasters, servers...).
    /// Machines without power or broken show their still frame.
    /// </summary>
    public class ObjectAnimView
    {
        class Overlay
        {
            public SpriteRenderer View;
            public Machine Machine;
            public AnimBinding Bind;
            public float Phase;
            public bool LastOpen;
            public float Swing = -1f;     // seconds since the door started moving, -1 when still
            public bool Hidden;            // covered by a higher object on its tile
        }

        const float DoorTime = 0.25f;   // BM door_anim_time 1.5 ds, a little slower so it reads at 60 fps
        readonly StationSim sim;
        readonly List<Overlay> overlays = new List<Overlay>();
        readonly Dictionary<Machine, Overlay> closetDoors = new Dictionary<Machine, Overlay>();

        public static Dictionary<string, List<AnimBinding>> Load()
        {
            Dictionary<string, List<AnimBinding>> d = new Dictionary<string, List<AnimBinding>>();
            TextAsset t = Resources.Load<TextAsset>("Data/anims");
            if (t == null) return d;
            AnimFile f = JsonUtility.FromJson<AnimFile>(t.text);
            foreach (AnimBinding b in f.anims)
            {
                List<AnimBinding> l;
                if (!d.TryGetValue(b.type, out l)) { l = new List<AnimBinding>(); d[b.type] = l; }
                l.Add(b);
            }
            return d;
        }

        static Dictionary<string, List<AnimBinding>> cache;

        /// <summary>The importer made the phone's states: the static map sprite is skipped and the overlay draws it.</summary>
        public static bool HasPhoneArt(string type)
        {
            if (cache == null) cache = Load();
            List<AnimBinding> l;
            return cache.TryGetValue(type, out l) && l.Exists(b => b.kind == "phone");
        }

        static AnimBinding Find(Dictionary<string, List<AnimBinding>> d, string type, int dir, string kind)
        {
            List<AnimBinding> l;
            if (type == null || !d.TryGetValue(type, out l)) return null;
            AnimBinding any = null;
            foreach (AnimBinding b in l)
            {
                if (b.kind != kind) continue;
                if (b.dir == dir) return b;
                if (b.dir == 0 || kind == "closet" || kind == "work") any = b;
            }
            return any;
        }

        public ObjectAnimView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            Transform root = new GameObject("ObjectAnims").transform;
            root.SetParent(parent, false);
            Dictionary<string, List<AnimBinding>> d = Load();
            StationFile f = sim.Map.File;
            HashSet<int> machineObjects = new HashSet<int>();
            foreach (Machine m in sim.Machines)
            {
                if (m.ObjIndex >= 0) machineObjects.Add(m.ObjIndex);
                string kind = m.Cls == "closet" ? "closet" : m.Cls == "ext_cabinet" ? "extcab" : m.Cls == "phone" ? "phone" : null;
                AnimBinding b = kind != null ? Find(d, m.Type, m.Info.dir, kind) : null;
                if (b == null) b = Find(d, m.Type, m.Info.dir, "work") ?? Find(d, m.Type, m.Info.dir, "on") ?? Find(d, m.Type, m.Info.dir, "screen") ?? Find(d, m.Type, m.Info.dir, "idle");
                if (b == null) continue;
                StationObject o = m.ObjIndex >= 0 && m.ObjIndex < f.objects.Length ? f.objects[m.ObjIndex] : null;
                Overlay ov = Add(root, b, o, m.X, m.Y);
                if (b.kind == "on")
                {
                    // the "_on" states carry no piping layer shift: the importer measured where they sit on the map sprite
                    ov.View.transform.position += new Vector3(b.ox / 32f, b.oy / 32f, 0f);
                    // a vent or scrubber under a table, a seat or a machine stays under it (BM layers): no animation on top
                    if (o != null && CoveredAbove(sim, o)) ov.Hidden = true;
                }
                ov.Machine = m;
                ov.LastOpen = m.Opened;
                if (b.kind == "closet") { closetDoors[m] = ov; ov.View.enabled = false; }
            }
            for (int k = 0; k < f.objects.Length; k++)
            {
                if (machineObjects.Contains(k)) continue;
                StationObject o = f.objects[k];
                if (o.kind == "decal" || o.kind == "lattice") continue;
                AnimBinding b = Find(d, o.type, o.dir, "idle") ?? Find(d, o.type, o.dir, "screen");
                if (b == null) continue;
                Add(root, b, o, o.x, o.y);
            }
        }

        /// <summary>Something drawn above the object on its tile that would hide it in BM (a table, a seat, a machine...).</summary>
        static bool CoveredAbove(StationSim sim, StationObject o)
        {
            foreach (int k in sim.Map.ObjectsAt(o.x, o.y))
            {
                StationObject p = sim.Map.File.objects[k];
                if (p == o || sim.Map.Removed[k] || p.layer <= o.layer) continue;
                if (p.kind == "table" || p.kind == "seat" || p.kind == "bed" || p.kind == "machine" || p.kind == "computer" || p.kind == "closet" || p.dense) return true;
            }
            return false;
        }

        Overlay Add(Transform root, AnimBinding b, StationObject o, int x, int y)
        {
            float px = o != null ? o.px / 32f : 0f, py = o != null ? o.py / 32f : 0f;
            int order = o != null && o.layer >= 4f ? StationRenderer.OrderHigh + 1 : StationRenderer.OrderObjects + 2;
            // Frames are centred sprites; BYOND draws icons from the tile's bottom-left corner.
            Vector3 pos = new Vector3(x + px + b.w / 64f, y + py + b.h / 64f, 0f);
            SpriteRenderer v = StationRenderer.NewSprite(root, "Anim", pos, order);
            Overlay ov = new Overlay { View = v, Bind = b, Phase = UnityEngine.Random.value * 3f };
            if (b.kind == "extcab") v.sprite = SpriteLibrary.Get(b.sprite.Replace("anim_extcab_", "anim_extcab_closed_"));
            else v.sprite = SpriteLibrary.Get(b.sprite);
            overlays.Add(ov);
            return ov;
        }

        /// <summary>A closet that is mid-swing shows its open body under the door overlay (the renderer asks).</summary>
        public bool ClosetSwinging(Machine m)
        {
            Overlay ov;
            return closetDoors.TryGetValue(m, out ov) && ov.Swing >= 0f;
        }

        public void Refresh(float dt)
        {
            float t = Time.time;
            foreach (Overlay ov in overlays)
            {
                Machine m = ov.Machine;
                switch (ov.Bind.kind)
                {
                    case "closet":
                    {
                        if (m.Opened != ov.LastOpen) { ov.LastOpen = m.Opened; ov.Swing = 0f; }
                        if (ov.Swing < 0f) { ov.View.enabled = false; break; }
                        ov.Swing += dt;
                        Sprite[] fr = SpriteLibrary.Frames(ov.Bind.sprite);
                        float k = Mathf.Clamp01(ov.Swing / DoorTime);
                        if (!m.Opened) k = 1f - k;
                        ov.View.sprite = fr[Mathf.Clamp(Mathf.RoundToInt(k * (fr.Length - 1)), 0, fr.Length - 1)];
                        ov.View.enabled = true;
                        // Over people while the front of the door swings out, behind the body once it shows its back.
                        ov.View.sortingOrder = k < 0.66f ? StationRenderer.OrderPawns + 1 : StationRenderer.OrderObjects + 2;
                        Vector3 p = ov.View.transform.position;
                        StationObject o = sim.Map.File.objects[m.ObjIndex];
                        ov.View.transform.position = new Vector3(o.x + o.px / 32f + ov.Bind.w / 64f, o.y + o.py / 32f + ov.Bind.h / 64f, p.z);
                        if (ov.Swing >= DoorTime) ov.Swing = -1f;
                        break;
                    }
                    case "extcab":
                    {
                        bool full = m.Contents.Count > 0;
                        string baseName = ov.Bind.sprite.Replace("anim_extcab_", "");
                        if (m.Opened != ov.LastOpen) { ov.LastOpen = m.Opened; ov.Swing = 0f; }
                        if (ov.Swing >= 0f)
                        {
                            ov.Swing += dt;
                            Sprite[] fr = SpriteLibrary.Frames("anim_extcab_swing_" + baseName);
                            float k = Mathf.Clamp01(ov.Swing / DoorTime);
                            if (!m.Opened) k = 1f - k;
                            ov.View.sprite = fr[Mathf.Clamp(Mathf.RoundToInt(k * (fr.Length - 1)), 0, fr.Length - 1)];
                            if (ov.Swing >= DoorTime) ov.Swing = -1f;
                            break;
                        }
                        string state = m.Opened ? (full ? "open" : "empty_open") : (full ? "closed" : "empty_closed");
                        ov.View.sprite = SpriteLibrary.Get("anim_extcab_" + state + "_" + baseName);
                        break;
                    }
                    case "phone":
                    {
                        // BM update_icon: "_ear" while the handset is off the hook, "_ring" while a call comes in
                        PhoneLine p = m.Phone;
                        if (p.Holder != null) ov.View.sprite = SpriteLibrary.Get(ov.Bind.sprite + "_ear");
                        else if (p.Inbound != null) ov.View.sprite = SpriteLibrary.Frame(ov.Bind.sprite + "_ring", t);
                        else ov.View.sprite = SpriteLibrary.Get(ov.Bind.sprite);
                        break;
                    }
                    case "work":
                    {
                        bool working = m != null && m.Queue.Count > 0 && sim.Powered(m);
                        ov.View.enabled = working;
                        if (working) ov.View.sprite = SpriteLibrary.Frame(ov.Bind.sprite, t);
                        break;
                    }
                    default:
                    {
                        bool live = !ov.Hidden && (m == null || ((m.Cls == "generator" || sim.Powered(m)) && m.On));
                        ov.View.enabled = live;
                        if (live) ov.View.sprite = SpriteLibrary.Frame(ov.Bind.sprite, t + ov.Phase);
                        break;
                    }
                }
            }
        }
    }
}
