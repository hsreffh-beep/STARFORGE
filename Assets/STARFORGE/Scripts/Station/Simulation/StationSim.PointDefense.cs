using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class PdTurret { public Int2 Cell; public bool Active = true; public float Angle, LastShot = -9f; public Meteor Target; public float ShotAt; }

    /// <summary>
    /// Point defense (SierraBay12 code/modules/pointdefense): Kuiper anti-meteor batteries on the hull, one at each
    /// extreme of the station on the open space outside it. Each turns to a meteor within 18 tiles that it can see
    /// through open space (space_los: no dense tile between), takes a quarter second to swing round, fires and destroys
    /// it; one shot a second (charge_cooldown).
    /// </summary>
    public partial class StationSim
    {
        public const float PdRange = 18f, PdCooldown = 1f, PdRotation = 0.25f;
        public readonly List<PdTurret> PdTurrets = new List<PdTurret>();
        public readonly List<KeyValuePair<Vector2, Vector2>> PdShots = new List<KeyValuePair<Vector2, Vector2>>();
        float pdShotClear;

        void PlacePointDefense()
        {
            PdTurrets.Clear();
            int top = Mathf.Min(SpaceHeight, Map.Height);
            int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
            for (int y = 1; y < top - 1; y++)
                for (int x = 1; x < Map.Width - 1; x++)
                {
                    if (Map.File.turfKind[Map.Index(x, y)] == StationFile.TurfSpace || !OnStation(x, y)) continue;
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                }
            if (maxX < 0) return;
            int cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            // the outermost hull tile along each axis through the middle, then the space tile just beyond it
            TryTurret(cx, maxY, 0, 1); TryTurret(cx, minY, 0, -1); TryTurret(maxX, cy, 1, 0); TryTurret(minX, cy, -1, 0);
        }

        void TryTurret(int x, int y, int dx, int dy)
        {
            // walk outward from the station's edge line to the first space tile past the last hull
            for (int k = -20; k < 20; k++)
            {
                int sx = x + (dx == 0 ? k : 0), sy = y + (dy == 0 ? k : 0);
                int ox = sx + dx, oy = sy + dy;
                if (!Map.InBounds(sx, sy) || !Map.InBounds(ox, oy)) continue;
                if (Map.File.turfKind[Map.Index(sx, sy)] == StationFile.TurfSpace) continue;
                if (Map.File.turfKind[Map.Index(ox, oy)] != StationFile.TurfSpace) continue;
                PdTurrets.Add(new PdTurret { Cell = new Int2(ox, oy) });
                return;
            }
        }

        bool SpaceLos(Vector2 a, Vector2 b)
        {
            int n = Mathf.CeilToInt((b - a).magnitude * 2f);
            for (int i = 1; i < n; i++)
            {
                Int2 c = Cell(Vector2.Lerp(a, b, i / (float)n));
                if (Map.InBounds(c.x, c.y) && Map.IsSolid(c.x, c.y)) return false;
            }
            return true;
        }

        void TickPointDefense(float dt)
        {
            pdShotClear -= dt;
            if (pdShotClear <= 0f) PdShots.Clear();
            if (PdTurrets.Count == 0 || Meteors.Count == 0) return;
            foreach (PdTurret t in PdTurrets)
            {
                if (!t.Active) continue;
                Vector2 at = new Vector2(t.Cell.x + 0.5f, t.Cell.y + 0.5f);
                if (t.Target != null)
                {
                    if (t.Target.Gone) { t.Target = null; continue; }
                    Vector2 d = t.Target.Pos - at;
                    t.Angle = Mathf.MoveTowardsAngle(t.Angle, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, 720f * dt);
                    if (Elapsed < t.ShotAt) continue;
                    // finish_shot: the salvo
                    t.Target.Gone = true;
                    PdShots.Add(new KeyValuePair<Vector2, Vector2>(at, t.Target.Pos));
                    pdShotClear = 0.15f;
                    Effect("spark", t.Target.Pos, t.Target.Pos, new Color(1f, 0.8f, 0.4f), 0.5f);
                    Sfx("gunshot1", at);
                    t.LastShot = Elapsed;
                    t.Target = null;
                    continue;
                }
                if (Elapsed - t.LastShot < PdCooldown) continue;
                Meteor best = null;
                float bd = PdRange * PdRange;
                foreach (Meteor m in Meteors)
                {
                    if (m.Gone || PdTurrets.Exists(o => o.Target == m)) continue;
                    float d2 = (m.Pos - at).sqrMagnitude;
                    if (d2 < bd && SpaceLos(at, m.Pos)) { bd = d2; best = m; }
                }
                if (best == null) continue;
                t.Target = best;
                t.ShotAt = Elapsed + PdRotation;
            }
        }
    }
}
