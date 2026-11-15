using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Stationary instruments of BM (modules/instruments: stationary.dm, songs/_song.dm, play_synthesized.dm). A piano
    /// keeps a song: lines of chords split by ",", the notes of a chord by "-", a "/n" after a chord divides its length.
    /// A note is a letter A-G, then any accidentals (b, #, s, n) and an octave digit; both stick to that letter for the
    /// rest of the song (default octave 3, natural). Its key is offset[A..G] (9, 11, 0, 2, 4, 5, 7) + 12 × octave +
    /// accidental, 0-127. "BPM: x" on the first line sets the tempo to 600 / x deciseconds a beat (default 5: 120 BPM),
    /// rounded to the 60 fps tick and kept within one tick and 5 s. A chord waits max(1, round(tempo / div / tick)) ticks
    /// after it. At most 1000 lines of 300 characters; up to 10 repeats. Playing stops when the player walks off, falls
    /// or the piano is unwrenched. Each key sounds as "note:KEY" (the FluidR3 grand samples, pitch-shifted from the
    /// nearest C as BM's autosampling does).
    /// </summary>
    public partial class StationSim
    {
        public const int MusicMaxLines = 1000, MusicMaxLineChars = 300, MusicMaxRepeats = 10;
        public const float MusicTickDs = 10f / 60f;   // world.tick_lag at fps 60, deciseconds

        public class Song
        {
            public string Text = "";
            public List<string> Lines = new List<string>();
            public float Tempo = 5f;   // deciseconds a beat
            public int Repeat;
            public bool Playing;
            public readonly List<int[]> Chords = new List<int[]>();
            public readonly List<float> Divs = new List<float>();
            public int Current;
            public float Wait;
            public CrewMember Player;
            public bool Loose;   // unwrenched: a stationary instrument will not play (can_play_unanchored FALSE)
            public int NotesPlayed;
        }

        readonly Dictionary<Machine, Song> songs = new Dictionary<Machine, Song>();
        static readonly int[] NoteOffset = { 9, 11, 0, 2, 4, 5, 7 };

        public Song SongOf(Machine m)
        {
            Song s;
            if (!songs.TryGetValue(m, out s)) songs[m] = s = new Song { Loose = m.Type.EndsWith("/unanchored") };
            return s;
        }

        public static float SanitizeTempo(float t)
        {
            t = Mathf.Abs(t);
            t = Mathf.Round(t / MusicTickDs) * MusicTickDs;
            return Mathf.Clamp(t, MusicTickDs, 50f);
        }

        public static int Bpm(Song s) { return Mathf.RoundToInt(600f / s.Tempo); }

        /// <summary>ParseSong: the BPM line, then the lines kept within the limits. Returns a warning or null.</summary>
        public string SetSong(Machine m, string text)
        {
            Song s = SongOf(m);
            s.Text = text ?? "";
            s.Lines = new List<string>(s.Text.Replace("\r", "").Split('\n'));
            string warn = null;
            if (s.Lines.Count > 0 && s.Lines[0].StartsWith("BPM: "))
            {
                float bpm; if (!float.TryParse(s.Lines[0].Substring(5).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out bpm) || bpm == 0f) bpm = 120f;
                s.Tempo = SanitizeTempo(600f / Mathf.Round(bpm));
                s.Lines.RemoveAt(0);
            }
            else s.Tempo = SanitizeTempo(5f);
            if (s.Lines.Count > MusicMaxLines) { warn = "Слишком много строк!"; s.Lines.RemoveRange(MusicMaxLines, s.Lines.Count - MusicMaxLines); }
            for (int i = s.Lines.Count - 1; i >= 0; i--) if (s.Lines[i].Length > MusicMaxLineChars) { warn = "Строка " + (i + 1) + " слишком длинная!"; s.Lines.RemoveAt(i); }
            return warn;
        }

        public void SetSongRepeat(Machine m, int n) { SongOf(m).Repeat = Mathf.Clamp(n, 0, MusicMaxRepeats); }

        /// <summary>compile_synthesized: every chord's keys, its tempo divisor last.</summary>
        public static void CompileSong(Song s)
        {
            s.Chords.Clear(); s.Divs.Clear();
            int[] oct = { 3, 3, 3, 3, 3, 3, 3 };
            char[] acc = { 'n', 'n', 'n', 'n', 'n', 'n', 'n' };
            foreach (string line in s.Lines)
                foreach (string chord in line.ToLowerInvariant().Split(','))
                {
                    List<int> keys = new List<int>();
                    float div = 1f;
                    string[] nd = chord.Split('/');
                    if (nd.Length >= 2) { float d; if (float.TryParse(nd[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) div = d; else div = 0f; }
                    foreach (string note in nd[0].Split('-'))
                    {
                        if (note.Length == 0) continue;
                        int k = note[0] - 'a';
                        if (k < 0 || k > 6) continue;
                        for (int i = 1; i < note.Length; i++)
                        {
                            char ch = note[i];
                            if (ch >= '1' && ch <= '9') oct[k] = Mathf.Clamp(ch - '0', 1, 9);
                            else acc[k] = ch;
                        }
                        int a = acc[k] == 'b' ? -1 : acc[k] == '#' || acc[k] == 's' ? 1 : 0;
                        keys.Add(Mathf.Clamp(NoteOffset[k] + oct[k] * 12 + a, 0, 127));
                    }
                    s.Chords.Add(keys.ToArray());
                    s.Divs.Add(div);
                }
        }

        /// <summary>tempodiv_to_delay, in seconds.</summary>
        public static float ChordDelay(Song s, float div)
        {
            if (div == 0f) div = 1f;
            return Mathf.Max(1f, Mathf.Round(s.Tempo / div / MusicTickDs)) * MusicTickDs / 10f;
        }

        bool SongShouldStop(Machine m, Song s)
        {
            if (s.Loose) return true;
            CrewMember c = s.Player;
            if (c == null) return false;
            return c.Dead || c.Critical || c.Stun > 0f || (m.Center - c.Position).magnitude > 1.9f;
        }

        public string StartSong(CrewMember c, Machine m)
        {
            Song s = SongOf(m);
            if (s.Playing) return null;
            if (s.Loose) return "Сначала прикрутите " + m.Name + " ключом.";
            CompileSong(s);
            if (s.Chords.Count == 0) return "Песня пустая.";
            s.Playing = true; s.Player = c; s.Current = 0; s.Wait = 0f;
            return "Вы начинаете играть.";
        }

        public void StopSong(Machine m) { Song s = SongOf(m); s.Playing = false; s.Player = null; }

        /// <summary>wrench_act: default_unfasten_wrench.</summary>
        public string WrenchInstrument(Machine m)
        {
            Song s = SongOf(m);
            s.Loose = !s.Loose;
            if (s.Loose) StopSong(m);
            Sfx("ratchet", m.Center);
            return s.Loose ? "Вы откручиваете " + m.Name + " от пола." : "Вы прикручиваете " + m.Name + " к полу.";
        }

        void TickSongs(float dt)
        {
            foreach (KeyValuePair<Machine, Song> kv in songs)
            {
                Song s = kv.Value;
                if (!s.Playing) continue;
                if (s.Chords.Count == 0 || SongShouldStop(kv.Key, s)) { StopSong(kv.Key); continue; }
                s.Wait -= dt;
                while (s.Playing && s.Wait <= 0f)
                {
                    foreach (int k in s.Chords[s.Current]) { Sfx("note:" + k, kv.Key.Center); s.NotesPlayed++; }
                    s.Wait += ChordDelay(s, s.Divs[s.Current]);
                    if (++s.Current >= s.Chords.Count)
                    {
                        if (s.Repeat > 0) { s.Repeat--; s.Current = 0; }
                        else StopSong(kv.Key);
                    }
                }
            }
        }
    }
}
