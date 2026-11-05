using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// A network client's copy of the host's station. It does not simulate: the host's snapshots set the crew, items,
    /// doors, machines, map and air; the client still runs its own player's actions on it for an immediate answer (the
    /// next snapshot puts right whatever came out differently on the host). Items made locally get ids from
    /// <see cref="LocalItemBase"/> up and disappear on the next snapshot.
    /// </summary>
    public partial class StationSim
    {
        public const int LocalItemBase = 1 << 30;
        public bool MirrorMode;
        readonly Dictionary<int, ItemEntity> mirrorItems = new Dictionary<int, ItemEntity>();
        readonly HashSet<ItemEntity> mirrorFloor = new HashSet<ItemEntity>();

        public void MirrorBegin()
        {
            MirrorMode = true;
            Radio.Mirror = true;
            Radio.Log.Clear();
            Items.Clear();
            itemsByCell.Clear();
            foreach (Machine m in Machines) { m.Contents.Clear(); m.Occupant = null; }
            Crew.Clear();
            Player = null;
            Effects.Clear();
            Creatures.Clear();
            Anomalies.Clear();
            Projectiles.Clear();
            pending.Clear();
            nextItemId = LocalItemBase;
            CrewAiDisabled = true;
        }

        public ItemEntity MirrorItemById(int id) { ItemEntity e; return mirrorItems.TryGetValue(id, out e) ? e : null; }

        public ItemEntity MirrorItem(int id, ItemDef def)
        {
            ItemEntity e = MirrorItemById(id);
            if (e != null) { if (e.Def != def) e.Def = def; return e; }
            e = new ItemEntity { Id = id, Def = def, Amount = 1 };
            Items.Add(e);
            mirrorItems[id] = e;
            return e;
        }

        /// <summary>Puts a mirrored item on the floor at pos, or takes it off the floor (held, stored, inside something).</summary>
        public void MirrorPlace(ItemEntity e, Vector2 pos, bool floor)
        {
            bool was = mirrorFloor.Contains(e);
            if (was && floor && CellKey(e.Pos, Map.Width) == CellKey(pos, Map.Width)) { e.Pos = pos; return; }
            if (was)
            {
                RemoveFromCell(e);
                mirrorFloor.Remove(e);
                if (ItemsChanged != null) ItemsChanged(new Int2(Mathf.FloorToInt(e.Pos.x), Mathf.FloorToInt(e.Pos.y)));
            }
            e.Pos = pos;
            if (floor)
            {
                AddToCell(e);
                mirrorFloor.Add(e);
                if (ItemsChanged != null) ItemsChanged(new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y)));
            }
        }

        public void MirrorRemove(ItemEntity e)
        {
            if (mirrorFloor.Contains(e)) MirrorPlace(e, e.Pos, false);
            else RemoveFromCell(e);
            Items.Remove(e);
            mirrorItems.Remove(e.Id);
        }

        /// <summary>Items the client made itself (its own actions on the mirror): the host's answer replaces them.</summary>
        public void MirrorDropLocalItems()
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                ItemEntity e = Items[i];
                if (e.Id < LocalItemBase && mirrorItems.ContainsKey(e.Id)) continue;
                RemoveFromCell(e);
                Items.RemoveAt(i);
                foreach (CrewMember c in Crew)
                {
                    for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] == e) c.Hands[h] = null;
                    c.Backpack.Remove(e);
                }
                if (ItemsChanged != null) ItemsChanged(new Int2(Mathf.FloorToInt(e.Pos.x), Mathf.FloorToInt(e.Pos.y)));
            }
        }

        public bool MirrorOnFloor(ItemEntity e) { return mirrorFloor.Contains(e); }

        public CrewMember MirrorCrew(int id, CharacterProfile profile, JobDef job)
        {
            CrewMember c = Crew.Find(x => x.Id == id);
            if (c != null) return c;
            c = new CrewMember();
            c.Id = id;
            c.Profile = profile;
            c.Job = job;
            c.Traits = Personality.Random(rng);
            Crew.Add(c);
            if (id >= nextId) nextId = id + 1;
            return c;
        }

        public Machine MirrorMachine(int id) { return id > 0 && id <= Machines.Count && Machines[id - 1].Id == id ? Machines[id - 1] : Machines.Find(m => m.Id == id); }

        /// <summary>A machine the host built during the shift (closet, crate, coffin...), in the same slot.</summary>
        public Machine MirrorAddMachine(StationMachine sm)
        {
            Machine m = new Machine();
            m.Cls = sm.cls;
            m.Type = sm.type;
            m.X = sm.x;
            m.Y = sm.y;
            m.Name = sm.name;
            m.Dept = DeptFromTag(sm.dept);
            m.Area = Map.File.area[sm.x + sm.y * Map.Width];
            m.ObjIndex = sm.obj;
            m.Info = sm;
            RegisterMachine(m);
            return m;
        }

        /// <summary>What moves on a client between snapshots: doors swing, effects fade, speech bubbles time out.</summary>
        public void MirrorTick(float dt)
        {
            foreach (DoorState d in Map.Doors)
            {
                d.Anim = Mathf.MoveTowards(d.Anim, d.Open ? 1f : 0f, dt / (d.ButtonOnly ? 0.9f : 0.45f));
                if (d.DeniedFlash > 0f) d.DeniedFlash -= dt;
            }
            TickEffects(dt);
            foreach (CrewMember c in Crew)
            {
                if (c.BubbleTimer > 0f) { c.BubbleTimer -= dt; if (c.BubbleTimer <= 0f) c.Bubble = null; }
                if (c.AttackAnim > 0f) c.AttackAnim = Mathf.Max(0f, c.AttackAnim - dt);
                if (c.HitAnim > 0f) c.HitAnim = Mathf.Max(0f, c.HitAnim - dt);
                if (c.JumpAnim > 0f) c.JumpAnim = Mathf.Max(0f, c.JumpAnim - dt);
                if (c.CuffAnim > 0f) c.CuffAnim = Mathf.Max(0f, c.CuffAnim - dt);
            }
            Elapsed += dt;
            Clock += dt * ClockScale;
        }

        public void RaiseObjectsChanged(Int2 cell) { if (ObjectsChanged != null) ObjectsChanged(cell); }
        public void RaiseItemsChanged(Int2 cell) { if (ItemsChanged != null) ItemsChanged(cell); }
    }
}
