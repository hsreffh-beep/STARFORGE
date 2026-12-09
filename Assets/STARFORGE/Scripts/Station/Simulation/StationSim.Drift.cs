using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Things in zero-g (BM newtonian movement of thrown objects in space): without gravity, or over open space, a thrown
    /// item does not drop where it lands; it drifts on the way it was thrown, bouncing off walls with a third of its speed
    /// lost each time, until someone catches it, it slows to a stop against the walls, or a minute has passed.
    /// </summary>
    public partial class StationSim
    {
        class Drifter { public ItemEntity Item; public Vector2 Vel; public float Age; }
        readonly List<Drifter> drifters = new List<Drifter>();

        bool Weightless(Vector2 p)
        {
            Int2 c = Cell(p);
            return !Gravity || (Map.InBounds(c.x, c.y) && Map.File.turfKind[Map.Index(c.x, c.y)] == StationFile.TurfSpace);
        }

        void StartDrift(ItemEntity e, Vector2 vel)
        {
            if (e == null || vel.sqrMagnitude < 0.1f) return;
            drifters.RemoveAll(d => d.Item == e);
            drifters.Add(new Drifter { Item = e, Vel = vel });
        }

        float casingTimer;

        /// <summary>SierraBay12 trash_casings_scatter: running over spent casings kicks one along with a clink (10 %).</summary>
        void TickCasings(float dt)
        {
            casingTimer -= dt;
            if (casingTimer > 0f) return;
            casingTimer = 0.4f;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.Lying || c.Velocity.sqrMagnitude < 9f) continue;
                List<ItemEntity> here = ItemsAt(c.Cell);
                if (here == null) continue;
                ItemEntity cs = here.Find(e => e.Def.type.StartsWith("/obj/item/ammo_casing") && e.Rounds <= 0);
                if (cs == null || Random01 >= 0.1f) continue;
                Vector2 to = cs.Pos + c.Velocity.normalized * 1f;
                if (Map.IsSolid(Cell(to).x, Cell(to).y)) continue;
                RemoveFromCell(cs);
                cs.Pos = to;
                AddToCell(cs);
                if (ItemsChanged != null) { ItemsChanged(c.Cell); ItemsChanged(Cell(to)); }
                Sfx("casingdrop", to);
            }
        }

        void TickDrift(float dt)
        {
            TickCasings(dt);
            for (int k = drifters.Count - 1; k >= 0; k--)
            {
                Drifter d = drifters[k];
                ItemEntity e = d.Item;
                d.Age += dt;
                if (e == null || e.Holder != null || e.Container != null || !Items.Contains(e) || d.Age > 60f || d.Vel.magnitude < 0.25f || !Weightless(e.Pos)) { drifters.RemoveAt(k); continue; }
                Vector2 next = e.Pos + d.Vel * dt;
                Int2 nc = Cell(next);
                if (!Map.InBounds(nc.x, nc.y)) { drifters.RemoveAt(k); continue; }
                if (Map.IsSolid(nc.x, nc.y))
                {
                    // bounce: reflect off the face it struck
                    Int2 here = Cell(e.Pos);
                    if (nc.x != here.x) d.Vel.x = -d.Vel.x;
                    if (nc.y != here.y) d.Vel.y = -d.Vel.y;
                    d.Vel *= 0.7f;
                    Sfx("tap", e.Pos);
                    continue;
                }
                CrewMember hit = Crew.Find(o => !o.Dead && (o.Position - next).magnitude < 0.4f);
                if (hit != null && ForceOf(e) > 0 && d.Vel.magnitude > 2f) { hit.Brute += Mathf.Min(ForceOf(e), 10f) * 0.5f; d.Vel *= -0.4f; Sfx("genhit", next); continue; }
                Int2 was = Cell(e.Pos);
                if (nc.x != was.x || nc.y != was.y)
                {
                    RemoveFromCell(e);
                    e.Pos = next;
                    AddToCell(e);
                    if (ItemsChanged != null) { ItemsChanged(was); ItemsChanged(nc); }
                }
                else e.Pos = next;
            }
        }
    }
}
