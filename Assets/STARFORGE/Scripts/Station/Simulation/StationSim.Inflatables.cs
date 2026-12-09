using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A deployed inflatable wall or door.</summary>
    public class Inflatable
    {
        public Int2 Cell;
        public bool Door, Open;
        public float Health = 20f;   // Bay health_max 20
        public int Obj = -1;         // its invisible dense object (the tile's solidity)
        public float ChangedAt = -10f;
        public float CheckAt;
    }

    /// <summary>
    /// Inflatable walls and doors (SierraBay12 code/game/objects/structures/inflatable.dm), from the fire closets' kits
    /// and the barrier box (3 walls, 2 doors):
    ///   - a folded one in hand, a click on a free tile next to you: it inflates there in a second (Bay do_after 1 s),
    ///     airtight; a door opens and shuts by hand like a mineral door;
    ///   - every 2 s, half the time, a pressure difference across it above 1000 kPa or a temperature above 1500 K takes
    ///     1 of its 20 health (Bay check_environment), with warnings at 30 % and 70 % damage;
    ///   - a sharp edge, a bullet or a blast punctures it: it bursts and leaves a torn, useless membrane;
    ///   - Ctrl+click lets the air out slowly: it folds back into the item.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Inflatable> Inflatables = new List<Inflatable>();
        public const string InflatableWall = "/obj/item/inflatable/wall", InflatableDoor = "/obj/item/inflatable/door";

        public static bool IsInflatable(ItemDef d) { return d != null && (d.type == InflatableWall || d.type == InflatableDoor); }

        public Inflatable InflatableAt(Int2 c) { return Inflatables.Find(f => f.Cell.x == c.x && f.Cell.y == c.y); }

        /// <summary>The fire closets get an emergency kit: two walls and a door.</summary>
        void InitInflatables()
        {
            foreach (Machine m in MachinesOf("closet"))
            {
                if (m.Type == null || !m.Type.Contains("firecloset")) continue;
                foreach (string t in new[] { InflatableWall, InflatableWall, InflatableDoor })
                {
                    ItemEntity e = SpawnItem(t, m.Center);
                    if (e != null) StoreIn(m, e);
                }
            }
        }

        /// <summary>WhiteMoon window_airbags: a full-tile window that breaks onto vacuum blows an airbag once — an inflatable
        /// wall fills the frame and holds the air until someone deals with it.</summary>
        public readonly HashSet<int> AirbagsUsed = new HashSet<int>();
        void WindowAirbag(Int2 at)
        {
            int i = Map.Index(at.x, at.y);
            if (AirbagsUsed.Contains(i) || InflatableAt(at) != null) return;
            bool vacuum = false;
            for (int d = 0; d < 4; d++)
            {
                int nx = at.x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = at.y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                if (!Map.InBounds(nx, ny)) continue;
                int j = Map.Index(nx, ny);
                if (Map.File.turfKind[j] == StationFile.TurfSpace || Atmos.Pressure(j) < 20f) vacuum = true;
            }
            if (!vacuum) return;
            AirbagsUsed.Add(i);
            Inflatable f = new Inflatable { Cell = at, Door = false, ChangedAt = Elapsed, CheckAt = Elapsed + 2f };
            StationObject io = new StationObject { x = at.x, y = at.y, s = -1, kind = "inflatable", type = "/obj/structure/inflatable/wall", name = "оконная подушка", dense = true, layer = 3.3f, dir = 2 };
            f.Obj = Map.AddObject(io);
            if (objIntegrity != null && objIntegrity.Length <= f.Obj) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            Inflatables.Add(f);
            Atmos.SetBlocked(i, true);
            Map.RecomputeCell(at.x, at.y);
            Sfx("hiss", new Vector2(at.x + 0.5f, at.y + 0.5f));
            Notice("Из рамы с хлопком раскрывается подушка и затыкает пробоину!");
            if (ObjectsChanged != null) ObjectsChanged(at);
        }

        public string Inflate(CrewMember c, ItemEntity item, Int2 at)
        {
            if (item == null || !IsInflatable(item.Def)) return "Это не надувной барьер.";
            if (!Map.InBounds(at.x, at.y) || (new Vector2(at.x + 0.5f, at.y + 0.5f) - c.Position).magnitude > 1.6f) return "Слишком далеко: надувают рядом с собой.";
            if (Map.File.turfKind[Map.Index(at.x, at.y)] == StationFile.TurfWall || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || InflatableAt(at) != null) return "Здесь не надуть: место занято.";
            if (Crew.Exists(o => !o.Dead && o.Cell.x == at.x && o.Cell.y == at.y)) return "Мешает человек.";
            bool door = item.Def.type == InflatableDoor;
            Destroy(item);
            Inflatable f = new Inflatable { Cell = at, Door = door, ChangedAt = Elapsed, CheckAt = Elapsed + 2f };
            StationObject io = new StationObject { x = at.x, y = at.y, s = -1, kind = "inflatable", type = door ? "/obj/structure/inflatable/door" : "/obj/structure/inflatable/wall", name = door ? "надувная дверь" : "надувная стена", dense = true, layer = 3f, dir = 2 };
            f.Obj = Map.AddObject(io);
            if (objIntegrity != null && objIntegrity.Length <= f.Obj) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            Inflatables.Add(f);
            Atmos.SetBlocked(Map.Index(at.x, at.y), true);
            Sfx("hiss", new Vector2(at.x + 0.5f, at.y + 0.5f));
            if (ObjectsChanged != null) ObjectsChanged(at);
            return null;
        }

        public void ToggleInflatableDoor(Inflatable f)
        {
            if (f == null || !f.Door) return;
            if (f.Open && Crew.Exists(o => !o.Dead && o.Cell.x == f.Cell.x && o.Cell.y == f.Cell.y)) return;
            f.Open = !f.Open;
            f.ChangedAt = Elapsed;
            Map.File.objects[f.Obj].dense = !f.Open;
            Map.RecomputeCell(f.Cell.x, f.Cell.y);
            int cell = Map.Index(f.Cell.x, f.Cell.y);
            Atmos.SetBlocked(cell, DoorTileSealed(cell));
            Sfx(f.Open ? "door_open" : "door_close", new Vector2(f.Cell.x + 0.5f, f.Cell.y + 0.5f));
            if (ObjectsChanged != null) ObjectsChanged(f.Cell);
        }

        /// <summary>Bay deflate: slowly (back into the item) or violently (torn, from a puncture or a blast).</summary>
        public void Deflate(Inflatable f, bool violent)
        {
            if (f == null || !Inflatables.Contains(f)) return;
            Inflatables.Remove(f);
            Map.RemoveObject(f.Obj);
            Map.RecomputeCell(f.Cell.x, f.Cell.y);
            int cell = Map.Index(f.Cell.x, f.Cell.y);
            Atmos.SetBlocked(cell, DoorTileSealed(cell));
            Vector2 at = new Vector2(f.Cell.x + 0.5f, f.Cell.y + 0.5f);
            Sfx("hiss", at);
            string t = violent ? (f.Door ? "/obj/item/inflatable/door/torn" : "/obj/item/inflatable/torn") : (f.Door ? InflatableDoor : InflatableWall);
            SpawnItem(t, at);
            if (violent) { Effect("shards", at, at, new Color(1f, 0.85f, 0.5f), 0.4f); Notice((f.Door ? "Надувная дверь" : "Надувная стена") + " с хлопком лопается!", null); }
            if (ObjectsChanged != null) ObjectsChanged(f.Cell);
        }

        public void DamageInflatable(Inflatable f, float amount)
        {
            if (f == null) return;
            float before = f.Health;
            f.Health -= amount;
            if (f.Health <= 0f) { Deflate(f, true); return; }
            if (f.Health <= 6f && before > 6f) Notice((f.Door ? "Надувная дверь" : "Надувная стена") + " едва держится!", null);
            else if (f.Health <= 14f && before > 14f) Notice((f.Door ? "Надувная дверь" : "Надувная стена") + " повреждена!", null);
        }

        void TickInflatables()
        {
            for (int k = Inflatables.Count - 1; k >= 0; k--)
            {
                Inflatable f = Inflatables[k];
                if (Elapsed < f.CheckAt) continue;
                f.CheckAt = Elapsed + 2f;
                float lo = float.MaxValue, hi = 0f, hot = 0f;
                for (int d = 0; d < 4; d++)
                {
                    Int2 n = new Int2(f.Cell.x + Dirs.Vec(d).x, f.Cell.y + Dirs.Vec(d).y);
                    if (!Map.InBounds(n.x, n.y)) continue;
                    int i = Map.Index(n.x, n.y);
                    if (Atmos.IsBlocked(i)) continue;
                    float p = Atmos.Pressure(i);
                    lo = Mathf.Min(lo, p); hi = Mathf.Max(hi, p); hot = Mathf.Max(hot, Atmos.Temp[i]);
                }
                if (lo == float.MaxValue) continue;
                if (Random01 < 0.5f && (hi - lo > 1000f || hot > 1500f)) DamageInflatable(f, 1f);
            }
        }

        /// <summary>A blast within reach bursts them (Bay ex_act).</summary>
        void BurstInflatables(Vector2 at, float radius)
        {
            foreach (Inflatable f in Inflatables.ToArray())
                if ((new Vector2(f.Cell.x + 0.5f, f.Cell.y + 0.5f) - at).magnitude <= radius) Deflate(f, true);
        }
    }
}
