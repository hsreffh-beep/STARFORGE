using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Coronal mass ejection (WhiteMoon modular_skyrat/modules/cme, moderate setting): the star throws off a cloud of
    /// charged plasma. The station is warned; after a minute or so of preparation, bubbles of charge form at random
    /// places aboard every ~11 s for a minute; each glows and crackles for 35 s, then bursts as an EMP (heavy 7-9,
    /// light 9-13 tiles). Electronics in the way fail; people get away from the glowing spots.
    /// </summary>
    public partial class StationSim
    {
        public class CmeBubble { public Vector2 At; public float BurstAt; }
        public readonly List<CmeBubble> CmeBubbles = new List<CmeBubble>();
        float cmeStart = -1f, cmeEnd = -1f, cmeNext;

        public void StartCme()
        {
            if (cmeEnd > Elapsed) return;
            cmeStart = Elapsed + 60f + Random01 * 30f;          // CME_MODERATE_START 120..180 × 0.5
            cmeEnd = cmeStart + (90f + Random01 * 50f) * 0.5f;   // CME_MODERATE_END
            cmeNext = cmeStart;
            Announce("Корональный выброс массы! Звезда выбросила облако заряженной плазмы, оно достигнет станции примерно через минуту. Ожидаются электромагнитные импульсы: держитесь подальше от светящихся сгустков, берегите электронику.");
            Sfx("alarm", Player != null ? Player.Position : Vector2.zero);
        }

        void TickCme(float dt)
        {
            if (cmeStart >= 0f && Elapsed >= cmeNext && Elapsed < cmeEnd && Map.Hallway.Count > 0)
            {
                cmeNext = Elapsed + 10.5f + Random01 * 1f;   // CME_MODERATE_FREQUENCY 21..23 × 0.5
                Int2 c = Map.Hallway[rng.Next(Map.Hallway.Count)];
                CmeBubbles.Add(new CmeBubble { At = new Vector2(c.x + 0.5f, c.y + 0.5f), BurstAt = Elapsed + 35f });
            }
            if (cmeStart >= 0f && Elapsed >= cmeEnd && CmeBubbles.Count == 0) { cmeStart = -1f; Announce("Корональный выброс миновал станцию."); }
            for (int k = CmeBubbles.Count - 1; k >= 0; k--)
            {
                CmeBubble b = CmeBubbles[k];
                if (Random01 < dt * 3f) Effect("spark", b.At + RandInCircle() * 0.6f, b.At, new Color(0.7f, 0.5f, 1f), 0.4f);
                if (Random01 < dt * 1.2f) Effect("mist", b.At, b.At, new Color(0.55f, 0.4f, 1f, 0.6f), 1f);
                if (Elapsed < b.BurstAt) continue;
                CmeBubbles.RemoveAt(k);
                Sfx("zap", b.At);
                Effect("smoke", b.At, b.At, new Color(0.6f, 0.45f, 1f), 1f);
                Emp(b.At, 4f + Random01 * 2f);
            }
        }
    }
}
