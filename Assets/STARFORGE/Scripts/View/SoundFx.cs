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
            hover = Tone("hover", new[] { 1400f }, 0.012f, 0.08f, false);
            whoosh = Sweep("whoosh", 300f, 1400f, 0.22f, 0.18f);
            radioBeep = Tone("radio", new[] { 1250f, 1650f }, 0.035f, 0.12f, true);
            music = gameObject.AddComponent<AudioSource>();
            music.clip = Pad();
            music.loop = true;
            music.volume = 0f;
            music.Play();
            ambient = gameObject.AddComponent<AudioSource>();
            ambient.clip = Hum();
            ambient.loop = true;
            ambient.volume = 0f;
            ambient.Play();
        }

        // ------------------------------------------------------------ music, ambience, radio (all synthesised)

        AudioClip hover, whoosh, radioBeep;
        AudioSource music, ambient;
        public float MusicVolume = 0.45f, AmbientVolume = 0.5f, RadioVolume = 0.7f;
        public bool InMenu = true;

        public void Hover() { if (source != null) source.PlayOneShot(hover, Volume); }
        public void Whoosh() { if (source != null) source.PlayOneShot(whoosh, Volume); }
        public void RadioBeep() { if (source != null && !Suppress) source.PlayOneShot(radioBeep, RadioVolume); }

        void Update()
        {
            // The menu has the synth pad; on the station the pad fades to a whisper under the hum of the machinery.
            if (music != null) music.volume = Mathf.MoveTowards(music.volume, MusicVolume * (InMenu ? 0.55f : 0.12f), Time.unscaledDeltaTime * 0.3f);
            if (ambient != null) ambient.volume = Mathf.MoveTowards(ambient.volume, AmbientVolume * (InMenu ? 0.25f : 0.6f), Time.unscaledDeltaTime * 0.3f);
            TickWorld(worldSrc, ref worldId, worldNext, worldWant);
            TickWorld(weatherSrc, ref weatherId, weatherNext, weatherWant);
            TickWorld(buzzSrc, ref buzzId, buzzNext, buzzNext == "buzz_maint" ? 0.4f : 0.22f);
        }

        static AudioClip Sweep(string name, float f0, float f1, float len, float vol)
        {
            int rate = 44100, n = (int)(rate * len);
            float[] data = new float[n];
            float ph = 0f;
            System.Random r = new System.Random(3);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                ph += 2f * Mathf.PI * Mathf.Lerp(f0, f1, t * t) / rate;
                float env = Mathf.Sin(t * Mathf.PI);
                data[i] = (Mathf.Sin(ph) * 0.4f + ((float)r.NextDouble() * 2f - 1f) * 0.6f * (1f - t)) * env * vol;
            }
            AudioClip c = AudioClip.Create(name, n, 1, rate, false);
            c.SetData(data, 0);
            return c;
        }

        /// <summary>A slow minor-key pad, four chords of four seconds, looped.</summary>
        static AudioClip Pad()
        {
            int rate = 22050;
            float chord = 4f;
            float[][] chords = { new[] { 110f, 130.81f, 164.81f, 220f }, new[] { 87.31f, 130.81f, 174.61f, 220f }, new[] { 98f, 146.83f, 196f, 246.94f }, new[] { 82.41f, 123.47f, 164.81f, 207.65f } };
            int per = (int)(rate * chord), n = per * chords.Length;
            float[] data = new float[n];
            for (int c = 0; c < chords.Length; c++)
                for (int i = 0; i < per; i++)
                {
                    float t = i / (float)rate, k = i / (float)per;
                    float env = Mathf.Min(1f, k * 4f) * Mathf.Min(1f, (1f - k) * 4f);
                    float s = 0f;
                    foreach (float f in chords[c])
                        s += Mathf.Sin(2f * Mathf.PI * f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * f * 1.003f * t) * 0.4f;   // slight detune: chorus
                    s += Mathf.Sin(2f * Mathf.PI * chords[c][0] * 0.5f * t) * 0.8f;
                    data[c * per + i] = s * env * 0.045f * (0.85f + 0.15f * Mathf.Sin(t * 1.3f));
                }
            AudioClip clip = AudioClip.Create("pad", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The station's hum: mains at 50 Hz with harmonics over filtered noise (air in the vents).</summary>
        static AudioClip Hum()
        {
            int rate = 22050, n = rate * 6;
            float[] data = new float[n];
            System.Random r = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                lp += (((float)r.NextDouble() * 2f - 1f) - lp) * 0.02f;
                float hum = Mathf.Sin(2f * Mathf.PI * 50f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 100f * t) * 0.25f + Mathf.Sin(2f * Mathf.PI * 150f * t) * 0.1f;
                float edge = Mathf.Min(1f, Mathf.Min(i, n - i) / (rate * 0.05f));
                data[i] = (hum * 0.05f + lp * 0.6f) * edge;
            }
            AudioClip clip = AudioClip.Create("hum", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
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

        /// <summary>A network host running a remote player's action: the interface sounds are theirs, not the host's.</summary>
        public static bool Suppress;

        void Play(AudioClip c)
        {
            if (Suppress) return;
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
            if (id.StartsWith("note:")) { PlayNote(id, pos, listener); return; }
            AudioClip[] g = Group(id);
            if (g.Length == 0) return;
            float d = (pos - listener).magnitude;
            if (d > HearingRange) return;
            float v = Volume * Mathf.Clamp01(1f - d / HearingRange) * (0.9f + Random.value * 0.1f);
            if (id.StartsWith("step_")) v *= 0.3f;   // footsteps under everything else
            AudioSource s = pool[next];
            next = (next + 1) % pool.Length;
            s.panStereo = Mathf.Clamp((pos.x - listener.x) / HearingRange, -0.6f, 0.6f);
            s.pitch = 0.92f + Random.value * 0.16f;   // BM playsound vary: the same sound never twice alike (±8%)
            s.PlayOneShot(g[Random.Range(0, g.Length)], v);
        }

        // ------------------------------------------------------------ the worlds' ambience (Tools/import_world_sounds.py)

        AudioSource worldSrc, weatherSrc;
        string worldId, worldNext, weatherId, weatherNext;
        float worldWant, weatherWant, gullAt;

        /// <summary>The open ground's own sound (the sea, the jungle's drizzle, tundra and desert winds, lava's rumble) and
        /// its weather's (rain, storm, wind, ash), looped and crossfaded as the camera moves between worlds; null for none
        /// (indoors, in space). Gulls cry over the sea now and then.</summary>
        public void SetWorld(string world, string weather, float weatherPower, Vector2 at)
        {
            if (worldSrc == null)
            {
                worldSrc = gameObject.AddComponent<AudioSource>();
                weatherSrc = gameObject.AddComponent<AudioSource>();
                foreach (AudioSource a in new[] { worldSrc, weatherSrc }) { a.loop = true; a.playOnAwake = false; a.volume = 0f; a.spatialBlend = 0f; }
            }
            worldNext = world;
            weatherNext = weather;
            worldWant = world != null ? 0.5f : 0f;
            weatherWant = weather != null ? 0.65f * Mathf.Clamp01(weatherPower) : 0f;
            if (world == "world_shore" && Time.time > gullAt)
            {
                gullAt = Time.time + 9f + Random.value * 16f;
                PlayAt("world_gull", at + Random.insideUnitCircle * 6f, at);
            }
        }

        readonly System.Collections.Generic.Dictionary<string, AudioSource> loops = new System.Collections.Generic.Dictionary<string, AudioSource>();
        readonly System.Collections.Generic.HashSet<string> loopsUsed = new System.Collections.Generic.HashSet<string>();

        /// <summary>BM looping_sound datums (the supermatter's hum, a running generator): a loop at a place in the world,
        /// quieter with distance, panned; call every frame between BeginLoops and EndLoops, a loop not asked for fades out.</summary>
        readonly System.Collections.Generic.Dictionary<string, string> loopClip = new System.Collections.Generic.Dictionary<string, string>();
        public void BeginLoops() { loopsUsed.Clear(); }

        public void Loop(string key, string clip, Vector2 pos, Vector2 listener, float vol, float range)
        {
            loopsUsed.Add(key);
            AudioSource s;
            if (!loops.TryGetValue(key, out s)) { s = gameObject.AddComponent<AudioSource>(); s.loop = true; s.playOnAwake = false; s.volume = 0f; s.spatialBlend = 0f; loops[key] = s; }
            string lc;
            if (!loopClip.TryGetValue(key, out lc) || lc != clip)
            {
                loopClip[key] = clip;
                AudioClip[] g = Group(clip);
                if (g.Length == 0) return;
                s.clip = g[Random.Range(0, g.Length)];
                s.Play();
            }
            float d = (pos - listener).magnitude;
            float want = InMenu || Suppress ? 0f : Volume * vol * Mathf.Clamp01(1f - d / range);
            s.volume = Mathf.MoveTowards(s.volume, want, Time.unscaledDeltaTime * 0.8f);
            s.panStereo = Mathf.Clamp((pos.x - listener.x) / range, -0.6f, 0.6f);
        }

        public void EndLoops()
        {
            foreach (System.Collections.Generic.KeyValuePair<string, AudioSource> kv in loops)
                if (!loopsUsed.Contains(kv.Key)) kv.Value.volume = Mathf.MoveTowards(kv.Value.volume, 0f, Time.unscaledDeltaTime * 0.8f);
        }

        AudioSource buzzSrc;
        string buzzId, buzzNext, ambGroup;
        float ambAt = 20f;

        /// <summary>BM area ambience (code/game/area/areas.dm): indoors, the ship's own buzz loops on CHANNEL_BUZZ
        /// (shipambience; maintenance has its own, louder hum), and every 30-60 s (maintenance 12-20 s) one of the area's
        /// ambientsounds plays (GENERIC, ENGINEERING, MAINTENANCE, MEDICAL, HOLY, HIGHSEC, MINING, SPACE). Null: none.</summary>
        public void SetArea(string group, string buzz)
        {
            if (buzzSrc == null) { buzzSrc = gameObject.AddComponent<AudioSource>(); buzzSrc.loop = true; buzzSrc.playOnAwake = false; buzzSrc.volume = 0f; buzzSrc.spatialBlend = 0f; }
            buzzNext = buzz;
            if (group != ambGroup) { ambGroup = group; if (ambAt < Time.time + 8f) ambAt = Time.time + 8f; }
            if (group == null || InMenu || Suppress || Time.time < ambAt) return;
            bool maint = group == "amb_maint";
            ambAt = Time.time + (maint ? 12f + Random.value * 8f : 30f + Random.value * 30f);
            AudioClip[] g = Group(group);
            if (g.Length > 0 && source != null) source.PlayOneShot(g[Random.Range(0, g.Length)], 0.35f * AmbientVolume);
        }

        void TickWorld(AudioSource src, ref string cur, string next, float want)
        {
            if (src == null) return;
            float target = next == cur && cur != null ? want * AmbientVolume * (InMenu ? 0f : 1f) : 0f;
            src.volume = Mathf.MoveTowards(src.volume, target, Time.unscaledDeltaTime * 0.35f);
            if (next != cur && src.volume <= 0.01f)
            {
                cur = next;
                src.Stop();
                AudioClip[] g = cur != null ? Group(cur) : new AudioClip[0];
                if (g.Length > 0) { src.clip = g[Random.Range(0, g.Length)]; src.Play(); }
                else cur = null;
            }
        }

        readonly AudioSource[] notePool = new AudioSource[16];
        int nextNote;

        /// <summary>BM synthesized instruments: the nearest C sample (36..108), its frequency x 2^(dkey / 12). Instruments
        /// have no falloff within 3 tiles and a gentler one beyond (INSTRUMENT_DISTANCE_NO_FALLOFF, FALLOFF_BUFF).</summary>
        void PlayNote(string id, Vector2 pos, Vector2 listener)
        {
            int key;
            if (!int.TryParse(id.Substring(5), out key)) return;
            int sk = Mathf.Clamp(Mathf.RoundToInt(key / 12f) * 12, 36, 108);
            AudioClip[] g = Group("r3grand_" + sk);
            if (g.Length == 0) return;
            float d = Mathf.Max(0f, (pos - listener).magnitude - 3f) * 0.2f;
            if (d > HearingRange) return;
            if (notePool[0] == null)
                for (int i = 0; i < notePool.Length; i++) { notePool[i] = gameObject.AddComponent<AudioSource>(); notePool[i].playOnAwake = false; notePool[i].spatialBlend = 0f; }
            AudioSource s = notePool[nextNote];
            nextNote = (nextNote + 1) % notePool.Length;
            s.Stop();
            s.clip = g[0];
            s.pitch = Mathf.Pow(2f, (key - sk) / 12f);
            s.volume = Volume * 0.7f * Mathf.Clamp01(1f - d / HearingRange);
            s.panStereo = Mathf.Clamp((pos.x - listener.x) / HearingRange, -0.6f, 0.6f);
            s.Play();
        }
    }
}
