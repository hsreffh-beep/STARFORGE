using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A craft coming down out of control.</summary>
    public class Crash
    {
        public ShuttleCraft Look;     // the shuttle whose hull it looks like
        public Vector2 From, Target;
        public float T, Duration = 5f, TrailAt;
        public int Id;
        public float Progress { get { return Mathf.Clamp01(T / Duration); } }
        /// <summary>Where it is now: it falls in along a steepening line (slow far off, fast at the end).</summary>
        public Vector2 Pos { get { float k = Progress; return Vector2.Lerp(From, Target, k * k); } }
        /// <summary>How high: drawn bigger the higher it is, its true size at the ground.</summary>
        public float Height { get { return 1f + 1.4f * (1f - Progress); } }
    }

    /// <summary>
    /// A shuttle crash (the falling-dropship scene of the video the user sent; Celadon/CM dropship crashes): an escape
    /// pod's hull comes down out of the sky trailing fire and smoke, its shadow closing in on the spot, an alarm over the
    /// radio; then it hits: a blast with fire (StationSim.Chaos Explosion, light radius 5), a cloud of smoke that hangs
    /// in the air, and the wreck's metal and rods thrown about. An admin event (Trigger Event, "Падение шаттла") and,
    /// rarely, a random one while threats are on.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Crash> Crashes = new List<Crash>();
        int nextCrashId;

        public Crash StartCrash(Int2 at)
        {
            ShuttleCraft look = Shuttles.Find(s => s.Kind == "pod") ?? (Shuttles.Count > 0 ? Shuttles[0] : null);
            if (look == null || !Map.InBounds(at.x, at.y)) return null;
            Vector2 target = new Vector2(at.x + 0.5f, at.y + 0.5f);
            Vector2 dir = new Vector2(Random01 < 0.5f ? -1f : 1f, 0.6f).normalized;
            Crash c = new Crash { Look = look, Target = target, From = target + dir * 34f, Id = nextCrashId++ };
            Crashes.Add(c);
            Announce("ВНИМАНИЕ: неуправляемое судно падает на станцию! Расчётная точка удара — " + AreaName(at) + ". Покиньте район!");
            Sfx("alarm", target);
            return c;
        }

        string AreaName(Int2 at)
        {
            StationArea a = Map.AreaAt(at.x, at.y);
            return a != null && !string.IsNullOrEmpty(a.name) ? a.name : "открытый космос";
        }

        void TickCrashes(float dt)
        {
            for (int k = Crashes.Count - 1; k >= 0; k--)
            {
                Crash c = Crashes[k];
                c.T += dt;
                if (c.T >= c.TrailAt)
                {
                    c.TrailAt = c.T + 0.08f;
                    Effect("crashtrail", c.Pos, c.Pos - (c.Target - c.From).normalized, new Color(1f, 0.6f, 0.25f), 0.5f);
                }
                if (c.T >= c.Duration - 1.5f && c.T - dt < c.Duration - 1.5f) Sfx("alarm", c.Target);
                if (c.T < c.Duration) continue;
                Crashes.RemoveAt(k);
                Explosion(c.Target, 5, 0.8f, true, null);
                Effect("crashsmoke", c.Target, c.Target, Color.gray, 1f);
                for (int d = 0; d < 9; d++)
                {
                    Vector2 p = c.Target + RandInCircle() * 3.5f;
                    if (!Map.InBounds(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)) || Map.IsSolid(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y))) continue;
                    ItemEntity e = SpawnItem(d % 3 == 0 ? "/obj/item/stack/rods" : "/obj/item/stack/sheet/metal", p);
                    if (e != null) e.Amount = 2 + rng.Next(6);
                }
                Shake(c.Target, 1f);
            }
        }
    }
}
