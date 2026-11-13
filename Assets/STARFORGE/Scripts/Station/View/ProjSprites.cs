using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>BM projectile, muzzle flash and impact frames (Tools/import_projectiles.py → Resources/FX/proj).</summary>
    public static class ProjSprites
    {
        static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();
        const float Fps = 10f;   // DM delay 1 = a tenth of a second per frame

        static Sprite[] Frames(string state)
        {
            Sprite[] f;
            if (cache.TryGetValue(state, out f)) return f;
            List<Sprite> l = new List<Sprite>();
            for (int i = 0; i < 32; i++)
            {
                Texture2D t = Resources.Load<Texture2D>("FX/proj/" + state + "_" + i);
                if (t == null) break;
                t.filterMode = FilterMode.Point;
                l.Add(Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f), 32f, 0, SpriteMeshType.FullRect));
            }
            f = l.ToArray();
            cache[state] = f;
            return f;
        }

        /// <summary>A looping animation (a projectile in flight).</summary>
        public static Sprite Frame(string state, float time)
        {
            Sprite[] f = Frames(state);
            return f.Length == 0 ? null : f[(int)(time * Fps) % f.Length];
        }

        /// <summary>Played once over the effect's life (t from 0 to 1).</summary>
        public static Sprite FrameOnce(string state, float t)
        {
            Sprite[] f = Frames(state);
            return f.Length == 0 ? null : f[Mathf.Clamp((int)(t * f.Length), 0, f.Length - 1)];
        }
    }
}
