using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class SpriteEntry
    {
        public string name;
        public int frameWidth = 32;
        public int frameHeight = 32;
        public int frames = 1;
        public float fps;
        public string source;
    }

    [Serializable]
    class SpriteManifest { public SpriteEntry[] sprites = new SpriteEntry[0]; }

    /// <summary>
    /// Loads frame strips from Resources/Sprites using Resources/Data/sprites.json.
    /// 32 pixels = 1 world unit (one grid cell). Missing sprites fall back to a magenta square.
    /// </summary>
    public static class SpriteLibrary
    {
        public const float PixelsPerUnit = 32f;

        class Anim
        {
            public Sprite[] frames;
            public float fps;
            public Texture2D texture;
        }

        static readonly Dictionary<string, Anim> cache = new Dictionary<string, Anim>();
        static Dictionary<string, SpriteEntry> manifest;
        static Sprite missing;

        static void EnsureManifest()
        {
            if (manifest != null) return;
            manifest = new Dictionary<string, SpriteEntry>();
            TextAsset text = Resources.Load<TextAsset>("Data/sprites");
            if (text == null) { Debug.LogError("STARFORGE: Resources/Data/sprites.json is missing"); return; }
            SpriteManifest m = JsonUtility.FromJson<SpriteManifest>(text.text);
            if (m == null || m.sprites == null) return;
            foreach (SpriteEntry e in m.sprites) if (e != null && !string.IsNullOrEmpty(e.name)) manifest[e.name] = e;
        }

        static Anim Load(string name)
        {
            Anim a;
            if (name != null && cache.TryGetValue(name, out a)) return a;
            EnsureManifest();
            a = new Anim();
            Texture2D tex = name != null ? Resources.Load<Texture2D>("Sprites/" + name) : null;
            SpriteEntry e;
            if (tex == null || name == null || !manifest.TryGetValue(name, out e))
            {
                if (name != null) Debug.LogWarning("STARFORGE: sprite '" + name + "' not found");
                a.frames = new[] { Missing() };
            }
            else
            {
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                int count = Mathf.Max(1, Mathf.Min(e.frames, tex.width / Mathf.Max(1, e.frameWidth)));
                a.frames = new Sprite[count];
                for (int i = 0; i < count; i++)
                {
                    Rect r = new Rect(i * e.frameWidth, tex.height - e.frameHeight, e.frameWidth, e.frameHeight);
                    a.frames[i] = Sprite.Create(tex, r, new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
                    a.frames[i].name = name + "_" + i;
                }
                a.fps = e.fps;
                a.texture = tex;
            }
            if (name != null) cache[name] = a;
            return a;
        }

        static Sprite Missing()
        {
            if (missing != null) return missing;
            Texture2D t = new Texture2D(2, 2);
            t.filterMode = FilterMode.Point;
            t.SetPixels(new[] { Color.magenta, Color.black, Color.black, Color.magenta });
            t.Apply();
            missing = Sprite.Create(t, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            return missing;
        }

        public static Sprite Get(string name) { return Load(name).frames[0]; }
        public static Sprite[] Frames(string name) { return Load(name).frames; }
        public static float Fps(string name) { return Load(name).fps; }

        /// <summary>Frame for an animation at a given time.</summary>
        public static Sprite Frame(string name, float time)
        {
            Anim a = Load(name);
            if (a.frames.Length == 1 || a.fps <= 0f) return a.frames[0];
            int i = Mathf.FloorToInt(time * a.fps) % a.frames.Length;
            return a.frames[i < 0 ? 0 : i];
        }

        /// <summary>Pixels of the first frame, or null when the texture is not readable.</summary>
        public static Color32[] Pixels(string name, out int width, out int height)
        {
            Anim a = Load(name);
            Sprite s = a.frames[0];
            width = (int)s.rect.width;
            height = (int)s.rect.height;
            if (a.texture == null) return null;
            try
            {
                Color[] c = a.texture.GetPixels((int)s.rect.x, (int)s.rect.y, width, height);
                Color32[] result = new Color32[c.Length];
                for (int i = 0; i < c.Length; i++) result[i] = c[i];
                return result;
            }
            catch (UnityException)
            {
                return null;
            }
        }

        public static Texture2D Texture(string name)
        {
            Anim a = Load(name);
            return a.frames[0].texture;
        }
    }
}
