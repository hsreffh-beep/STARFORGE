using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The hermit thaws out of the shelter's cryopod: frost over the glass in cold blues and violets, ice cracking across
    /// it, a heartbeat line coming back, the pod's readout counting the years asleep and the thaw, then the lid fogs
    /// away in a warm flash and the shelter shows through. Any key or a click skips it.
    /// </summary>
    public partial class StationUI
    {
        float cryoStart = -1f;
        const float CryoLength = 9f;
        struct Shard { public Vector2 A, B; public float At; }
        Shard[] shards;
        Vector2[] flakes;
        int cryoYears;

        public void PlayCryoWake()
        {
            cryoStart = Time.unscaledTime;
            System.Random r = new System.Random();
            cryoYears = 40 + r.Next(180);
            shards = new Shard[46];
            for (int i = 0; i < shards.Length; i++)
            {
                // cracks run out from a few points across the glass
                Vector2 o = new Vector2(0.3f + (float)r.NextDouble() * 0.4f, 0.3f + (float)r.NextDouble() * 0.4f);
                float a = (float)r.NextDouble() * 6.283f, len = 0.08f + (float)r.NextDouble() * 0.35f;
                shards[i] = new Shard { A = o, B = o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * len, At = 4.2f + (float)r.NextDouble() * 1.6f };
            }
            flakes = new Vector2[120];
            for (int i = 0; i < flakes.Length; i++) flakes[i] = new Vector2((float)r.NextDouble(), (float)r.NextDouble());
        }

        void DrawCryoWake(StationSim sim)
        {
            if (cryoStart < 0f || sim == null) return;
            float t = Time.unscaledTime - cryoStart;
            Event e = Event.current;
            if (t > 0.8f && (e.type == EventType.KeyDown || e.type == EventType.MouseDown)) { cryoStart = -1f; e.Use(); return; }
            if (t > CryoLength) { cryoStart = -1f; return; }
            if (e.type != EventType.Repaint) return;
            Color keep = GUI.color;
            float thaw = Mathf.Clamp01((t - 5.6f) / 2.6f);           // the frost melting away
            float frost = 1f - thaw;
            // 1. the frosted glass: a deep cold gradient in bands, violet at the edges
            int bands = 24;
            for (int i = 0; i < bands; i++)
            {
                float k = i / (float)(bands - 1);
                float edge = Mathf.Abs(k - 0.5f) * 2f;
                Color c = Color.Lerp(new Color(0.55f, 0.82f, 0.98f), new Color(0.32f, 0.22f, 0.62f), edge * edge);
                c = Color.Lerp(c, new Color(0.9f, 0.97f, 1f), 0.25f * Mathf.Sin(t * 0.8f + k * 6f) * 0.5f + 0.1f);
                c.a = 0.94f * frost;
                GUI.color = c;
                GUI.DrawTexture(new Rect(0, H * k - 1f, W, H / bands + 2f), Texture2D.whiteTexture);
            }
            // 2. ice crystals drifting and glinting
            for (int i = 0; i < flakes.Length; i++)
            {
                Vector2 f = flakes[i];
                float y = Mathf.Repeat(f.y + t * 0.02f * (1f + i % 3), 1f), x = f.x + Mathf.Sin(t + i) * 0.004f;
                float tw = 0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * 2.3f + i * 1.7f));
                GUI.color = new Color(1f, 1f, 1f, tw * frost * 0.85f);
                float s = 2f + (i % 4);
                GUI.DrawTexture(new Rect(x * W, y * H, s, s), Texture2D.whiteTexture);
            }
            // 3. cracks spreading across the glass as the lid unseals
            foreach (Shard sh in shards)
            {
                float k = Mathf.Clamp01((t - sh.At) / 0.5f);
                if (k <= 0f) continue;
                Vector2 b = Vector2.Lerp(sh.A, sh.B, k);
                int steps = Mathf.Max(2, Mathf.RoundToInt((b - sh.A).magnitude * W / 4f));
                GUI.color = new Color(1f, 1f, 1f, 0.9f * frost);
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(sh.A, b, s / (float)steps);
                    GUI.DrawTexture(new Rect(p.x * W, p.y * H, 3f, 3f), Texture2D.whiteTexture);
                }
            }
            // 4. the pod's readout: years asleep, the thaw, a heartbeat coming back
            float rt = Mathf.Clamp01(t / 1.2f) * frost;
            Color ink = new Color(0.08f, 0.16f, 0.32f, rt);
            float years = Mathf.Lerp(0f, cryoYears, Mathf.Clamp01(t / 2.2f));
            PixelFont.Draw(new Vector2(W * 0.5f - PixelFont.Measure("КРИОСОН", 6f) * 0.5f, H * 0.2f), "КРИОСОН", 6f, ink);
            string y1 = "ПРОДОЛЖИТЕЛЬНОСТЬ: " + Mathf.FloorToInt(years) + " ЛЕТ";
            PixelFont.Draw(new Vector2(W * 0.5f - PixelFont.Measure(y1, 3f) * 0.5f, H * 0.2f + 64f), y1, 3f, ink);
            int pct = Mathf.Clamp(Mathf.FloorToInt((t - 1.2f) / 4f * 100f), 0, 100);
            string y2 = "РАЗМОРОЗКА ТКАНЕЙ " + pct + "%";
            PixelFont.Draw(new Vector2(W * 0.5f - PixelFont.Measure(y2, 3f) * 0.5f, H * 0.2f + 100f), y2, 3f, new Color(0.62f, 0.18f, 0.42f, rt));
            // the bar
            Rect bar = new Rect(W * 0.3f, H * 0.2f + 140f, W * 0.4f, 10f);
            GUI.color = new Color(0.08f, 0.16f, 0.32f, 0.5f * rt);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.55f, 0.65f, rt);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * pct / 100f, bar.height), Texture2D.whiteTexture);
            // heartbeat
            float hb = Mathf.Clamp01((t - 2.5f) / 2f);
            for (int i = 0; i < 160; i++)
            {
                float x = W * 0.3f + i * (W * 0.4f / 160f);
                float ph = Mathf.Repeat(i / 40f - t * 1.2f, 1f);
                float spike = ph < 0.06f ? Mathf.Sin(ph / 0.06f * Mathf.PI) * 26f * hb : ph < 0.1f ? -Mathf.Sin((ph - 0.06f) / 0.04f * Mathf.PI) * 9f * hb : 0f;
                GUI.color = new Color(0.95f, 0.3f, 0.45f, rt);
                GUI.DrawTexture(new Rect(x, H * 0.2f + 190f - spike, 3f, 3f), Texture2D.whiteTexture);
            }
            // 5. the lid opens: a warm flash as the frost goes
            if (t > 5.2f)
            {
                float f = Mathf.Clamp01(1f - Mathf.Abs(t - 5.9f) / 0.7f);
                GUI.color = new Color(1f, 0.92f, 0.78f, f * 0.85f);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            }
            if (t > 6.2f)
            {
                float k = Mathf.Clamp01((t - 6.2f) / 0.6f) * Mathf.Clamp01((CryoLength - t) / 0.8f);
                const string wake = "ВЫ ПРОСЫПАЕТЕСЬ";
                PixelFont.Draw(new Vector2(W * 0.5f - PixelFont.Measure(wake, 5f) * 0.5f, H * 0.42f), wake, 5f, new Color(1f, 0.95f, 0.85f, k));
            }
            GUI.color = keep;
        }
    }
}
