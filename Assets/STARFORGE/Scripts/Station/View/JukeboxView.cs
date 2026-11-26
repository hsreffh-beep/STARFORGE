using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The jukeboxes' music (StationSim.Jukebox): a looping source per playing jukebox, its volume by the
    /// listener's distance (full within 3 tiles, silent past 12), muted when the jukebox loses power.</summary>
    public class JukeboxView
    {
        readonly StationSim sim;
        readonly GameObject root;
        readonly Dictionary<int, AudioSource> sources = new Dictionary<int, AudioSource>();
        readonly Dictionary<int, string> playing = new Dictionary<int, string>();

        public JukeboxView(StationSim sim, Transform parent)
        {
            this.sim = sim;
            root = new GameObject("Jukeboxes");
            root.transform.SetParent(parent, false);
        }

        public void Update()
        {
            Vector2 ear = sim.Player != null ? sim.Player.Position : Vector2.zero;
            foreach (KeyValuePair<int, string> kv in sim.JukeboxPlaying)
            {
                AudioSource s;
                if (!sources.TryGetValue(kv.Key, out s)) { s = root.AddComponent<AudioSource>(); s.loop = true; s.spatialBlend = 0f; sources[kv.Key] = s; }
                string was;
                if (!playing.TryGetValue(kv.Key, out was) || was != kv.Value)
                {
                    AudioClip clip = Resources.Load<AudioClip>("Sounds/Music/" + kv.Value);
                    s.clip = clip;
                    if (clip != null) s.Play();
                    playing[kv.Key] = kv.Value;
                }
                StationObject o = sim.Map.File.objects[kv.Key];
                float d = (new Vector2(o.x + 0.5f, o.y + 0.5f) - ear).magnitude;
                float v = d <= 3f ? 1f : Mathf.Clamp01(1f - (d - 3f) / 9f);
                s.volume = (sim.JukeboxPowered(kv.Key) ? v : 0f) * 0.55f * AudioListener.volume;
            }
            List<int> gone = null;
            foreach (int k in sources.Keys) if (!sim.JukeboxPlaying.ContainsKey(k)) { if (gone == null) gone = new List<int>(); gone.Add(k); }
            if (gone != null) foreach (int k in gone) { sources[k].Stop(); Object.Destroy(sources[k]); sources.Remove(k); playing.Remove(k); }
        }

        public void Clear() { if (root != null) Object.Destroy(root); }
    }
}
