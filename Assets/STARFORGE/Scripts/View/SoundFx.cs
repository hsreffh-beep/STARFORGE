using UnityEngine;

namespace Starforge
{
    /// <summary>Short interface sounds synthesised at start-up (no audio files needed).</summary>
    public class SoundFx : MonoBehaviour
    {
        AudioSource source;
        AudioClip build, demolish, error, click;

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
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
    }
}
