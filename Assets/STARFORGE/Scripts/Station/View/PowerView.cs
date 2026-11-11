using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>BlueMoon's power status overlays (Tools/import_power_art.py): APC lights, SMES gauges, cell charge bars.</summary>
    public static class PowerArt
    {
        [Serializable] class State { public string name = ""; public int[] frames = new int[0]; public float delay = 0.1f; }
        [Serializable] class FileData { public int columns = 16; public State[] states = new State[0]; }

        static FileData data;
        static Texture2D atlas;
        static readonly Dictionary<string, State> byName = new Dictionary<string, State>();
        static readonly Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>();

        static bool Load()
        {
            if (data != null) return atlas != null;
            data = new FileData();
            TextAsset t = Resources.Load<TextAsset>("Data/power_art");
            if (t != null) data = JsonUtility.FromJson<FileData>(t.text) ?? new FileData();
            atlas = Resources.Load<Texture2D>("Sprites/power_atlas");
            if (atlas != null) { atlas.filterMode = FilterMode.Point; atlas.wrapMode = TextureWrapMode.Clamp; }
            foreach (State s in data.states) byName[s.name] = s;
            return atlas != null;
        }

        /// <summary>The frame of a state now: two-frame states blink at half a second, longer ones run at 0.15 s a frame.</summary>
        public static Sprite Get(string name, float time)
        {
            State s;
            if (!Load() || !byName.TryGetValue(name, out s) || s.frames.Length == 0) return null;
            float delay = s.frames.Length == 2 ? 0.5f : 0.15f;
            int i = s.frames[Mathf.FloorToInt(time / delay) % s.frames.Length];
            Sprite sp;
            if (sprites.TryGetValue(i, out sp)) return sp;
            int cols = Mathf.Max(1, data.columns);
            sp = Sprite.Create(atlas, new Rect((i % cols) * 32, atlas.height - (i / cols + 1) * 32, 32, 32), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect);
            sprites[i] = sp;
            return sp;
        }

        /// <summary>BM cell update_overlays: full from 98 %, a bar from 6 %, blinking below; nothing when flat.</summary>
        public static Sprite CellOverlay(ItemEntity e, float time)
        {
            if (e == null || !e.Def.type.StartsWith("/obj/item/stock_parts/cell")) return null;
            float max = StationSim.CellMax(e.Def);
            float pct = max > 0f ? e.Charge / max * 100f : 0f;
            if (pct < 1f) return null;
            return Get(pct >= 98f ? "cell-o2" : pct >= 6f ? "cell-o1" : "cell-o1_blink", time);
        }
    }

    /// <summary>
    /// APCs and SMES units near the camera wear their BlueMoon status lights: the APC its lock, charging (blinking red,
    /// running yellow, steady green) and its three channel lights; the SMES its charge gauge (BM chargedisplay
    /// round(5.5 × charge / capacity)), input and output lights. Broken ones are dark.
    /// </summary>
    public class PowerView
    {
        readonly StationSim sim;
        readonly Transform root;
        readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
        int used;

        public PowerView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("PowerLights").transform;
            root.SetParent(parent, false);
        }

        void Put(Sprite s, Vector3 at, int order)
        {
            if (s == null) return;
            if (used >= pool.Count) pool.Add(StationRenderer.NewSprite(root, "PowerLight", Vector3.zero, order));
            SpriteRenderer r = pool[used++];
            r.enabled = true;
            r.sprite = s;
            r.sortingOrder = order;
            r.transform.position = at;
        }

        static int ChannelLight(Machine m, int ch)
        {
            // ours: 0 off, 1 on, 2 auto → BM APC_CHANNEL_OFF 0, AUTO_OFF 1, ON 2, AUTO_ON 3
            int mode = m.Channel[ch];
            return mode == 0 ? 0 : mode == 1 ? 2 : (m.ChannelPowered[ch] ? 3 : 1);
        }

        public void Update()
        {
            used = 0;
            Camera cam = Camera.main;
            if (cam != null)
            {
                float t = Time.time;
                float hh = cam.orthographicSize + 2f, hw = hh * cam.aspect + 2f;
                Vector2 c = cam.transform.position;
                StationObject[] objs = sim.Map.File.objects;
                foreach (Machine m in sim.MachinesOf("apc"))
                {
                    if (m.Broken || Mathf.Abs(m.X - c.x) > hw || Mathf.Abs(m.Y - c.y) > hh || !FogOfWar.Visible(m.Center)) continue;
                    Vector3 at = Spot(m, objs);
                    int order = StationRenderer.OrderHigh + 1;
                    Put(PowerArt.Get("apcox-" + (m.Locked ? 1 : 0), t), at, order);
                    int charging = m.Charge >= m.Capacity * 0.99f ? 2 : (m.Supplied > 0.5f && sim.AreaPowered(m.Area) ? 1 : 0);
                    Put(PowerArt.Get("apco3-" + charging, t), at, order);
                    if (!sim.AreaPowered(m.Area) && m.Charge <= 0f) continue;   // not operating: the channel lights are out
                    for (int ch = 0; ch < 3; ch++) Put(PowerArt.Get("apco" + ch + "-" + ChannelLight(m, ch), t), at, order);
                }
                foreach (Machine m in sim.MachinesOf("smes"))
                {
                    if (m.Broken || Mathf.Abs(m.X - c.x) > hw || Mathf.Abs(m.Y - c.y) > hh || !FogOfWar.Visible(m.Center)) continue;
                    Vector3 at = Spot(m, objs);
                    int order = StationRenderer.OrderObjects + 2;
                    int clevel = m.Capacity > 0f ? Mathf.Clamp(Mathf.RoundToInt(5.5f * m.Charge / m.Capacity), 0, 5) : 0;
                    if (clevel > 0) Put(PowerArt.Get("smes:charge" + clevel, t), at, order);
                    bool inputting = m.InputOn && m.InputNow > 0.01f, outputting = m.OutputOn && m.OutputNow > 0.01f;
                    Put(PowerArt.Get(inputting ? (clevel == 5 ? "smes:input-2" : "smes:input-1") : m.InputOn ? "smes:input-0" : "smes:input-off", t), at, order);
                    Put(PowerArt.Get(outputting ? (clevel == 5 ? "smes:output2" : "smes:output1") : "smes:output0", t), at, order);
                }
            }
            for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
        }

        static Vector3 Spot(Machine m, StationObject[] objs)
        {
            float px = 0f, py = 0f;
            if (m.ObjIndex >= 0 && m.ObjIndex < objs.Length) { px = objs[m.ObjIndex].px / 32f; py = objs[m.ObjIndex].py / 32f; }
            return new Vector3(m.X + 0.5f + px, m.Y + 0.5f + py, 0f);
        }
    }
}
