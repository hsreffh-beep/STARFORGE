using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Suit storage unit overlays as BM update_overlays draws them (Tools/import_ssu.py): open, the suit, helmet and
    /// storage inside an open unit, and the lights — open, closed or (UV) red, with "ready" on top while powered.
    /// </summary>
    public class SuitStorageView
    {
#pragma warning disable 0649   // filled by JsonUtility
        [Serializable] class Unit { public string type, @base; }
#pragma warning restore 0649
        [Serializable] class FileData { public List<Unit> units = new List<Unit>(); }

        class View
        {
            public Machine M;
            public string Base;
            public SpriteRenderer Open, Suit, Helm, Storage, Lights, Top;
        }

        readonly StationSim sim;
        readonly List<View> views = new List<View>();
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        static Sprite S(string name)
        {
            Sprite s;
            if (sprites.TryGetValue(name, out s)) return s;
            Texture2D t = Resources.Load<Texture2D>("FX/ssu/" + name);
            if (t != null) t.filterMode = FilterMode.Point;
            s = t != null ? Sprite.Create(t, new Rect(0, 0, t.width, t.height), Vector2.zero, 32f, 0, SpriteMeshType.FullRect) : null;
            sprites[name] = s;
            return s;
        }

        public SuitStorageView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            Dictionary<string, string> bases = new Dictionary<string, string>();
            TextAsset ta = Resources.Load<TextAsset>("Data/ssu");
            if (ta != null) foreach (Unit u in JsonUtility.FromJson<FileData>(ta.text).units) bases[u.type] = u.@base;
            Transform root = new GameObject("SuitStorage").transform;
            root.SetParent(parent, false);
            foreach (Machine m in sim.MachinesOf("suit_storage"))
            {
                if (m.ObjIndex < 0) continue;
                StationObject o = sim.Map.File.objects[m.ObjIndex];
                string b;
                if (!bases.TryGetValue(m.Type, out b)) b = "classic";
                Vector3 at = new Vector3(o.x + o.px / 32f, o.y + o.py / 32f, 0f);
                int order = StationRenderer.OrderObjects + 1;
                View v = new View { M = m, Base = b };
                v.Open = StationRenderer.NewSprite(root, "SsuOpen", at, order);
                v.Suit = StationRenderer.NewSprite(root, "SsuSuit", at, order + 1);
                v.Helm = StationRenderer.NewSprite(root, "SsuHelm", at, order + 1);
                v.Storage = StationRenderer.NewSprite(root, "SsuStorage", at, order + 1);
                v.Lights = StationRenderer.NewSprite(root, "SsuLights", at, order + 2);
                v.Top = StationRenderer.NewSprite(root, "SsuTop", at, order + 2);
                v.Open.sprite = S(b + "_open");
                v.Suit.sprite = S(b + "_suit");
                v.Helm.sprite = S(b + "_helm");
                v.Storage.sprite = S(b + "_storage");
                views.Add(v);
            }
        }

        public void Refresh()
        {
            float t = Time.time;
            foreach (View v in views)
            {
                Machine m = v.M;
                bool open = m.Opened;
                bool power = sim.Powered(m) && !m.Broken;
                v.Open.enabled = open;
                v.Suit.enabled = open && sim.SsuItem(m, "suit") != null;
                v.Helm.enabled = open && sim.SsuItem(m, "helm") != null;
                v.Storage.enabled = open && (sim.SsuItem(m, "storage") != null || sim.SsuItem(m, "mask") != null);
                v.Lights.enabled = power;
                if (power) v.Lights.sprite = S(v.Base + (open ? "_lights_open" : "_lights_closed"));
                v.Top.enabled = power;
                if (power)
                {
                    v.Top.sprite = S(v.Base + "_ready");
                    // the ready lamp glows softly
                    float k = 0.85f + 0.15f * Mathf.Sin(t * 2.4f + m.Id);
                    v.Top.color = new Color(k, k, k, 1f);
                }
            }
        }
    }
}
