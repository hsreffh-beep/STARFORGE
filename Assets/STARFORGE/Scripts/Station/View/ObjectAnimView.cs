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
            public int Cell = -1;
            public int ObjectIndex = -1;
            public SpriteRenderer Glow;    // screens: the light they spill on the floor in front; workshops: the work glow
            public SpriteRenderer[] Sparks;
            public Vector3 Home;
            public Color GlowColor;
        }

        static Material additive;

        /// <summary>The colour a console's screen casts, by what it is for (BM computer light_color, roughly).</summary>
        static Color ScreenColor(string type)
        {
            string t = (type ?? "").ToLowerInvariant();
            if (t.Contains("med") || t.Contains("crew") || t.Contains("operating")) return new Color(0.4f, 1f, 0.7f);
            if (t.Contains("secur") || t.Contains("prisoner") || t.Contains("brig") || t.Contains("warrant")) return new Color(1f, 0.38f, 0.32f);
            if (t.Contains("engine") || t.Contains("power") || t.Contains("atmos") || t.Contains("alert") || t.Contains("monitor")) return new Color(1f, 0.72f, 0.3f);
            if (t.Contains("rdconsole") || t.Contains("research") || t.Contains("robotics") || t.Contains("xeno")) return new Color(0.8f, 0.5f, 1f);
            if (t.Contains("cargo") || t.Contains("supply") || t.Contains("mining")) return new Color(1f, 0.85f, 0.4f);
            return new Color(0.45f, 0.8f, 1f);
        }

        void AddGlow(Transform root, Overlay ov, StationObject o, int x, int y)
        {
            if (additive == null) { Shader a = Resources.Load<Shader>("Shaders/Additive"); additive = new Material(a != null ? a : Shader.Find("Sprites/Default")); }
            Sprite glow = SpriteLibrary.Get("glow");
            if (glow == null) return;
            Vector2 d = Vector2.zero;
            int dir = o != null ? o.dir : 2;
            if (ov.Bind.kind == "screen") d = dir == 1 ? new Vector2(0f, 0.6f) : dir == 4 ? new Vector2(0.6f, 0f) : dir == 8 ? new Vector2(-0.6f, 0f) : new Vector2(0f, -0.55f);
            float px = o != null ? o.px / 32f : 0f, py = o != null ? o.py / 32f : 0f;
            SpriteRenderer g = StationRenderer.NewSprite(root, "ScreenGlow", new Vector3(x + 0.5f + px + d.x, y + 0.5f + py + d.y, 0f), StationRenderer.OrderGlow);
            g.sprite = glow;
            g.sharedMaterial = additive;
            float s = ov.Bind.kind == "screen" ? 1.1f : 1.3f;
            g.transform.localScale = new Vector3(s, s * 0.8f, 1f);
            ov.Glow = g;
            ov.GlowColor = ov.Bind.kind == "screen" ? ScreenColor(o != null ? o.type : null) : new Color(1f, 0.62f, 0.3f);
            ov.Home = ov.View.transform.position;
            if (ov.Bind.kind == "work")
            {
                ov.Sparks = new SpriteRenderer[3];
                for (int i = 0; i < 3; i++)
                {
                    SpriteRenderer sp = StationRenderer.NewSprite(root, "Spark", g.transform.position, StationRenderer.OrderGlow);
                    sp.sprite = glow;
                    sp.sharedMaterial = additive;
                    sp.enabled = false;
                    ov.Sparks[i] = sp;
                }
            }
        }

        /// <summary>Screen glow breathing, with a rare short flicker; the glow follows the machine's power.</summary>
        static void ScreenLight(Overlay ov, bool live, float t)
        {
            if (ov.Glow == null) return;
            ov.Glow.enabled = live;
            if (!live) return;
            float flick = Mathf.PerlinNoise(t * 3.1f + ov.Phase * 10f, ov.Phase) > 0.83f ? 0.55f : 1f;
            Color c = ov.GlowColor;
            c.a = (0.11f + 0.025f * Mathf.Sin(t * 1.9f + ov.Phase * 5f)) * flick;
            ov.Glow.color = c;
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
                if (b.kind == "screen" || b.kind == "work") AddGlow(root, ov, o, m.X, m.Y);
                if (b.kind == "on")
                {
                    // the "_on" states carry no piping layer shift: the importer measured where they sit on the map sprite
                    ov.View.transform.position += new Vector3(b.ox / 32f, b.oy / 32f, 0f);
                    // a vent or scrubber under a table, a seat or a machine stays under it (BM layers): no animation on top
                    if (o != null && CoveredAbove(sim, o)) ov.Hidden = true;
                }
                ov.Machine = m;
                ov.ObjectIndex = m.ObjIndex;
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
                Overlay ov2 = Add(root, b, o, o.x, o.y);
                ov2.ObjectIndex = k;
                if (b.kind == "screen") AddGlow(root, ov2, o, o.x, o.y);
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
            Overlay ov = new Overlay { View = v, Bind = b, Phase = UnityEngine.Random.value * 3f, Cell = sim.Map.InBounds(x, y) ? sim.Map.Index(x, y) : -1 };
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

        static bool AdvanceDoor(Overlay overlay, bool open, float dt, out float position)
        {
            if (open != overlay.LastOpen)
            {
                overlay.LastOpen = open;
                overlay.Swing = overlay.Swing < 0f ? 0f : DoorTime - overlay.Swing;
            }
            position = open ? 1f : 0f;
            if (overlay.Swing < 0f) return false;
            overlay.Swing += dt;
            if (overlay.Swing >= DoorTime)
            {
                overlay.Swing = -1f;
                return false;
            }
            float progress = overlay.Swing / DoorTime;
            position = open ? progress : 1f - progress;
            return true;
        }

        public void Refresh(float dt)
        {
            float t = Time.time;
            foreach (Overlay ov in overlays)
            {
                Machine m = ov.Machine;
                bool hasObject = ov.ObjectIndex >= 0 && ov.ObjectIndex < sim.Map.File.objects.Length;
                StationObject source = hasObject ? sim.Map.File.objects[ov.ObjectIndex] : null;
                bool absent = source != null ? sim.Map.Removed[ov.ObjectIndex] || sim.Map.Away(source.x, source.y)
                    : ov.Cell >= 0 && sim.Map.Away(ov.Cell);
                if (absent)
                {
                    // Detached, dismantled or gone with its shuttle.
                    if (m != null) ov.LastOpen = m.Opened;
                    ov.Swing = -1f;
                    ov.View.enabled = false;
                    if (ov.Glow != null) ov.Glow.enabled = false;
                    if (ov.Sparks != null) foreach (SpriteRenderer sp in ov.Sparks) sp.enabled = false;
                    continue;
                }
                switch (ov.Bind.kind)
                {
                    case "closet":
                    {
                        if (!AdvanceDoor(ov, m.Opened, dt, out float k)) { ov.View.enabled = false; break; }
                        Sprite[] fr = SpriteLibrary.Frames(ov.Bind.sprite);
                        ov.View.sprite = fr[Mathf.Clamp(Mathf.RoundToInt(k * (fr.Length - 1)), 0, fr.Length - 1)];
                        ov.View.enabled = true;
                        // Over people while the front of the door swings out, behind the body once it shows its back.
                        ov.View.sortingOrder = k < 0.66f ? StationRenderer.OrderPawns + 1 : StationRenderer.OrderObjects + 2;
                        Vector3 p = ov.View.transform.position;
                        StationObject o = sim.Map.File.objects[m.ObjIndex];
                        ov.View.transform.position = new Vector3(o.x + o.px / 32f + ov.Bind.w / 64f, o.y + o.py / 32f + ov.Bind.h / 64f, p.z);
                        break;
                    }
                    case "extcab":
                    {
                        bool full = m.Contents.Count > 0;
                        ov.View.enabled = true;
                        string baseName = ov.Bind.sprite.Replace("anim_extcab_", "");
                        if (AdvanceDoor(ov, m.Opened, dt, out float k))
                        {
                            Sprite[] fr = SpriteLibrary.Frames("anim_extcab_swing_" + baseName);
                            ov.View.sprite = fr[Mathf.Clamp(Mathf.RoundToInt(k * (fr.Length - 1)), 0, fr.Length - 1)];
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
                        ov.View.enabled = p != null;
                        if (p == null) break;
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
                        // a working fabricator hums: a faint shake, a warm pulsing glow and sparks hopping off the work
                        ov.View.transform.position = working ? ov.Home + new Vector3((Mathf.PerlinNoise(t * 30f, ov.Phase) - 0.5f) / 32f, (Mathf.PerlinNoise(ov.Phase, t * 30f) - 0.5f) / 48f, 0f) : ov.Home;
                        if (ov.Glow != null)
                        {
                            ov.Glow.enabled = working;
                            if (working) { Color gc = ov.GlowColor; gc.a = 0.1f + 0.06f * Mathf.Abs(Mathf.Sin(t * 4.3f + ov.Phase)); ov.Glow.color = gc; }
                        }
                        if (ov.Sparks != null)
                            for (int i = 0; i < ov.Sparks.Length; i++)
                            {
                                SpriteRenderer sp = ov.Sparks[i];
                                float life = Mathf.Repeat(t * 1.7f + i * 0.37f + ov.Phase, 1f);
                                sp.enabled = working && life < 0.45f;
                                if (!sp.enabled) continue;
                                float k = life / 0.45f;
                                float side = (Mathf.Repeat(Mathf.Floor(t * 1.7f + i * 0.37f + ov.Phase) * 0.618f + i * 0.31f, 1f) - 0.5f) * 0.7f;
                                Vector3 basePos = ov.Glow != null ? ov.Glow.transform.position : ov.Home;
                                sp.transform.position = basePos + new Vector3(side * k, 0.15f + 0.35f * k - 0.5f * k * k, 0f);
                                float sz = 0.09f * (1f - k) + 0.03f;
                                sp.transform.localScale = new Vector3(sz, sz, 1f);
                                sp.color = new Color(1f, 0.8f, 0.4f, 0.9f * (1f - k));
                            }
                        break;
                    }
                    default:
                    {
                        bool live = !ov.Hidden && (m == null || (!m.Broken && (m.Cls == "generator" || sim.Powered(m)) && m.On));
                        ov.View.enabled = live;
                        if (live) ov.View.sprite = SpriteLibrary.Frame(ov.Bind.sprite, t + ov.Phase);
                        ScreenLight(ov, live, t);
                        break;
                    }
                }
            }
        }
    }
}
