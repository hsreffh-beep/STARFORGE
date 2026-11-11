using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The arrival, like the opening of a film: the arrivals shuttle in bluespace (stars stretched into speed lines,
    /// BM hyperspace sounds), a white flash as it drops out, the station fades in under cinema bars, and a title card in
    /// STARFORGE's pixel font types itself out: where you are, which shuttle brought you, the shift clock and the time
    /// in Sol, who you are. Any key, a click or Esc skips it.
    /// </summary>
    public partial class StationUI
    {
        float arrivalStart = -1f;
        bool arrivalSounded;
        const float ArrivalLength = 11f, TransitEnd = 3.2f;
        /// <summary>When the arrivals shuttle docks, counted from the start of the titles (StationSim.ArriveByShuttle):
        /// it drops out of bluespace with the flash and brakes in to its dock while the title types itself.</summary>
        public const float ArrivalDockTime = TransitEnd + 5.3f;

        struct Streak { public float Y, Speed, Len, Phase, Bright; public Color Tint; }
        Streak[] streaks;

        public void PlayArrival()
        {
            arrivalStart = Time.unscaledTime;
            arrivalSounded = false;
            System.Random r = new System.Random(2563);
            streaks = new Streak[150];
            for (int i = 0; i < streaks.Length; i++)
                streaks[i] = new Streak
                {
                    Y = (float)r.NextDouble(), Speed = 0.6f + (float)r.NextDouble() * 2.4f, Len = 0.05f + (float)r.NextDouble() * 0.35f,
                    Phase = (float)r.NextDouble(), Bright = 0.3f + (float)r.NextDouble() * 0.7f,
                    Tint = r.NextDouble() < 0.25 ? new Color(0.55f, 0.75f, 1f) : r.NextDouble() < 0.1 ? new Color(0.8f, 0.6f, 1f) : Color.white,
                };
        }

        public void SkipArrival()
        {
            arrivalStart = -1f;
            // skipped: the shuttle is simply there, docked, with the player aboard
            ShuttleCraft a = Sim != null ? Sim.ShuttleOfKind("arrival") : null;
            if (a != null && a.Mode == ShuttleMode.Arriving) Sim.ShuttleDock(a);
        }
        public bool ArrivalPlaying { get { return arrivalStart >= 0f; } }

        void DrawArrival(StationSim sim)
        {
            if (arrivalStart < 0f || sim == null || sim.Player == null) return;
            float t = Time.unscaledTime - arrivalStart;
            Event e = Event.current;
            if (t > 0.6f && (e.type == EventType.KeyDown || e.type == EventType.MouseDown)) { SkipArrival(); e.Use(); return; }
            if (t > ArrivalLength) { arrivalStart = -1f; return; }
            Vector2 me = sim.Player.Position;
            if (!arrivalSounded) { arrivalSounded = true; game.Sound.PlayAt("hyperspace_progress", me, me); }
            // the drop out of bluespace is heard from the shuttle itself (StationSim.Shuttles: hyperspace_end as it comes in)
            bool repaint = e.type == EventType.Repaint;
            Color keep = GUI.color;

            // 1. bluespace: black, and stars smeared into lines rushing past, slowing as the shuttle drops out
            if (t < TransitEnd + 0.9f && repaint)
            {
                float black = t < TransitEnd ? 1f : 1f - (t - TransitEnd) / 0.9f;
                GUI.color = new Color(0.01f, 0.015f, 0.04f, black);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
                float slow = Mathf.Clamp01((TransitEnd - t) / 1.4f);                      // 1 in transit, 0 at the drop-out
                float travel = t * 1.8f - (1f - slow) * (1f - slow) * 0.8f;
                for (int i = 0; i < streaks.Length; i++)
                {
                    Streak s = streaks[i];
                    float x = 1f - Mathf.Repeat(s.Phase + travel * s.Speed, 1.4f);
                    float len = s.Len * (0.15f + slow * 0.85f);
                    float a = s.Bright * black * (0.35f + slow * 0.65f);
                    GUI.color = new Color(s.Tint.r, s.Tint.g, s.Tint.b, a);
                    GUI.DrawTexture(new Rect(x * W, s.Y * H, Mathf.Max(2f, len * W), 1.5f + s.Bright), Texture2D.whiteTexture);
                }
                // the shuttle's window frame: two dark bands and a soft blue glow of the bluespace tunnel
                UIKit.GlowAt(new Vector2(W * 0.5f, H * 0.5f), H * 0.7f, new Color(0.25f, 0.45f, 1f, 0.12f * black * slow));
                if (t < TransitEnd) PixelFont.Draw(new Vector2(30f, H - 48f), "БЛЮСПЕЙС-ПЕРЕХОД · ШАТТЛ ПРИБЫТИЯ", 2f, new Color(0.55f, 0.8f, 1f, 0.5f + 0.5f * Mathf.Sin(t * 6f)));
            }
            // 2. the drop-out flash
            if (repaint && t > TransitEnd - 0.15f && t < TransitEnd + 0.8f)
            {
                float f = t < TransitEnd ? (t - (TransitEnd - 0.15f)) / 0.15f : 1f - (t - TransitEnd) / 0.8f;
                GUI.color = new Color(0.85f, 0.93f, 1f, Mathf.Clamp01(f));
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            }
            // 3. cinema bars and the title card
            if (t > TransitEnd && repaint)
            {
                float k = Mathf.Clamp01((t - TransitEnd) / 0.6f) * Mathf.Clamp01((ArrivalLength - t) / 0.8f);
                float bar = H * 0.11f * k;
                GUI.color = new Color(0f, 0f, 0f, 0.92f);
                GUI.DrawTexture(new Rect(0, 0, W, bar), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, H - bar, W, bar), Texture2D.whiteTexture);
                GUI.color = keep;
                float ct = t - TransitEnd - 0.4f;
                int chars = Mathf.Max(0, Mathf.FloorToInt(ct * 34f));
                string[] lines =
                {
                    "ПРИБЫТИЕ",
                    sim.StationName.ToUpperInvariant(),
                    "СЕКТОР ЭРИДА · ШАТТЛ ПРИБЫТИЯ «NT ARRIVAL-7»",
                    "НАЧАЛО СМЕНЫ " + sim.TimeText + " · ВРЕМЯ СОЛ " + SolTime(),
                    (sim.Player.Name + " — " + sim.Player.JobName).ToUpperInvariant(),
                };
                float[] scale = { 6f, 4f, 2f, 2f, 3f };
                Color[] col = { new Color(0.55f, 0.9f, 1f), Color.white, new Color(0.7f, 0.8f, 0.95f), new Color(0.7f, 0.8f, 0.95f), new Color(1f, 0.85f, 0.45f) };
                float y = H * 0.30f;
                int used = 0;
                float fade = Mathf.Clamp01((ArrivalLength - t) / 0.8f);
                for (int i = 0; i < lines.Length; i++)
                {
                    float w = PixelFont.Measure(lines[i], scale[i]);
                    int show = Mathf.Clamp(chars - used, 0, lines[i].Length);
                    used += lines[i].Length + 4;
                    if (show > 0) PixelFont.Draw(new Vector2((W - w) * 0.5f, y), lines[i], scale[i], new Color(col[i].r, col[i].g, col[i].b, fade), show);
                    y += 8f * scale[i] + (i == 0 ? 18f : 12f);
                    if (i == 1) { GUI.color = new Color(0.4f, 0.8f, 1f, 0.6f * fade); GUI.DrawTexture(new Rect(W * 0.5f - 160f, y - 6f, 320f, 2f), Texture2D.whiteTexture); GUI.color = keep; }
                }
                const string skipHint = "ЛЮБАЯ КЛАВИША · ПРОПУСТИТЬ";
                PixelFont.Draw(new Vector2(W - PixelFont.Measure(skipHint, 2f) - 24f, H - bar + 10f), skipHint, 2f, new Color(1f, 1f, 1f, 0.35f * fade));
            }
            GUI.color = keep;
        }

        /// <summary>Sol standard time for the title card: the year 2563 of the setting, today's date and clock.</summary>
        static string SolTime()
        {
            System.DateTime n = System.DateTime.Now;
            return n.ToString("HH:mm") + " · " + n.ToString("dd.MM") + ".2563";
        }
    }
}
