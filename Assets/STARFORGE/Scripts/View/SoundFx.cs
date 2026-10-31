using UnityEngine;

namespace Starforge
{
    /// <summary>Short interface sounds synthesised at start-up (no audio files needed).</summary>
    public class SoundFx : MonoBehaviour
    {
        AudioSource source;
        readonly AudioSource[] pool = new AudioSource[8];
        int next;
        AudioClip build, demolish, error, click;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            for (int i = 0; i < pool.Length; i++)
            {
                pool[i] = gameObject.AddComponent<AudioSource>();
                pool[i].playOnAwake = false;
                pool[i].spatialBlend = 0f;
            }
            build = Tone("build", new[] { 520f, 780f }, 0.05f, 0.35f, true);
            demolish = Tone("demolish", new[] { 420f, 240f }, 0.06f, 0.35f, true);
            error = Tone("error", new[] { 150f, 150f }, 0.09f, 0.3f, false);
            click = Tone("click", new[] { 900f }, 0.025f, 0.25f, false);
        }

        static AudioClip Tone(string name, float[] notes, float noteLength, float volume, bool square)
        {
            const int rate = 22050;
            int per = Mathf.RoundToInt(rate * noteLength);
            float[] data = new float[per * notes.Length];
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < per; i++)
                {
                    float t = i / (float)rate;
                    float env = Mathf.Clamp01(1f - i / (float)per) * Mathf.Clamp01(i / 60f);
                    float s = Mathf.Sin(2f * Mathf.PI * notes[n] * t);
                    if (square) s = s >= 0f ? 0.6f : -0.6f;
                    else s += 0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * t);
                    data[n * per + i] = s * env * volume;
                }
            AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void Build() { Play(build); }
        public void Demolish() { Play(demolish); }
        public void Error() { Play(error); }
        public void Click() { Play(click); }

        void Play(AudioClip c)
        {
            if (source != null && c != null) source.PlayOneShot(c);
        }

        readonly System.Collections.Generic.Dictionary<string, AudioClip[]> groups = new System.Collections.Generic.Dictionary<string, AudioClip[]>();
        public float Volume = 0.8f;
        public float HearingRange = 11f;

        /// <summary>Clips of a sound group: "punch" is punch1..punch9 in Resources/Sounds, or a single file of that name.</summary>
        AudioClip[] Group(string id)
        {
            AudioClip[] g;
            if (groups.TryGetValue(id, out g)) return g;
            System.Collections.Generic.List<AudioClip> l = new System.Collections.Generic.List<AudioClip>();
            AudioClip one = Resources.Load<AudioClip>("Sounds/" + id);
            if (one != null) l.Add(one);
            for (int i = 1; i <= 9 && one == null; i++)
            {
                AudioClip c = Resources.Load<AudioClip>("Sounds/" + id + i);
                if (c != null) l.Add(c);
            }
            g = l.ToArray();
            groups[id] = g;
            return g;
        }

        /// <summary>A sound in the world: quieter with distance from the listener, panned left or right.</summary>
        public void PlayAt(string id, Vector2 pos, Vector2 listener)
        {
            if (source == null) return;
            AudioClip[] g = Group(id);
            if (g.Length == 0) return;
            float d = (pos - listener).magnitude;
            if (d > HearingRange) return;
            float v = Volume * Mathf.Clamp01(1f - d / HearingRange) * (0.9f + Random.value * 0.1f);
            if (id.StartsWith("step_")) v *= 0.3f;   // footsteps under everything else
            AudioSource s = pool[next];
            next = (next + 1) % pool.Length;
            s.panStereo = Mathf.Clamp((pos.x - listener.x) / HearingRange, -0.6f, 0.6f);
            s.PlayOneShot(g[Random.Range(0, g.Length)], v);
        }
    }
}
