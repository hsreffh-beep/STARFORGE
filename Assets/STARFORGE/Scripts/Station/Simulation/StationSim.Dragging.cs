using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] class AnchoredFile { public string[] unanchored = new string[0]; }

    /// <summary>
    /// Dragging what is not fastened down (BM: anything with anchored = FALSE can be pulled; a wrench fastens frames).
    /// Tanks, kegs, unbolted chairs and beds, bookcases, carts, statues, door and table frames, machine and computer
    /// frames, loose girders, closets and crates, space heaters, portable scrubbers, pumps and canisters (not while they
    /// stand on a connector). The pulled thing steps into the tile its puller just left (BM Move of the pulled atom),
    /// through open airlocks, never through walls, windows, shut doors, dense things or people. Alt+click turns it
    /// (BM simple_rotation), Ctrl+click on a tile next to you pushes it there (SS14 pulling: move the pulled entity).
    /// </summary>
    public partial class StationSim
    {
        HashSet<string> unanchoredTypes;
        Dictionary<string, int[]> spriteByTypeDir;   // type|dir → sprite, over: for turning things around
        /// <summary>A map object moved to another tile (the renderer moves it between its chunks).</summary>
        public event Action<int, Int2, Int2> ObjectMoved;

        HashSet<string> Unanchored()
        {
            if (unanchoredTypes != null) return unanchoredTypes;
            unanchoredTypes = new HashSet<string>();
            TextAsset t = Resources.Load<TextAsset>("Data/anchored");
            if (t != null)
            {
                AnchoredFile f = JsonUtility.FromJson<AnchoredFile>(t.text);
                if (f != null && f.unanchored != null) foreach (string s in f.unanchored) unanchoredTypes.Add(s);
            }
            return unanchoredTypes;
        }

        /// <summary>A network client moved an object from a host update: the same notice a local drag gives.</summary>
        public void RaiseObjectMoved(int k, Int2 from, Int2 to) { if (ObjectMoved != null) ObjectMoved(k, from, to); }

        public static bool Pulling(CrewMember c) { return c.PullPerson != null || c.PullItem != null || c.PullCloset != null || c.PullObj >= 0; }

        Frame FrameOfObject(int k) { return k < 0 ? null : Frames.Find(x => x.Obj == k); }

        /// <summary>Can this map object be pulled (BM anchored = FALSE, or a frame/girder its own rules leave loose)?</summary>
        public bool ObjectMovable(int k)
        {
            if (k < 0 || k >= Map.File.objects.Length || Map.Removed[k]) return false;
            Frame f = FrameOfObject(k);
            if (f != null) return f.Kind == "girder" ? f.State == 1 : f.Kind == "computer" ? f.State == 0 : !f.Anchored;
            StationObject o = Map.File.objects[k];
            if (o.kind == "closet" || o.kind == "machine" || o.kind == "computer" || o.kind == "decal" || o.kind == "lattice") return false;   // machines go by their Machine
            return Unanchored().Contains(o.type);
        }

        /// <summary>Machines that roll or slide: closets and crates that are not bolted, heaters, portable atmospherics off a connector.</summary>
        public bool MachineMovable(Machine m)
        {
            if (m == null || (m.Occupant != null && m.Cls != "closet")) return false;
            string type = m.Info != null ? m.Info.type : m.Type;
            if (m.Cls == "closet") return Unanchored().Contains(type) || !IsKnownType(type);
            if (m.Cls == "heater" || m.Cls == "pscrubber" || m.Cls == "ppump" || m.Cls == "canister")
                return MachineAtClass(m.Cell, "connector") == null;   // wrenched onto a port: it stays
            return false;
        }

        bool IsKnownType(string type)
        {
            // closets built or bought during the shift are not on the map's list: they are loose, like BM crates
            foreach (StationObject o in Map.File.objects) if (o.type == type) return true;
            return false;
        }

        /// <summary>The tile a pulled thing can step into: open floor, an open airlock, no wall, window edge, shut door,
        /// machine, seat or (for dense things) person in the way.</summary>
        public bool DragFree(Int2 from, Int2 to, bool dense)
        {
            if (!Map.InBounds(to.x, to.y) || Map.IsSolid(to.x, to.y)) return false;
            if (Map.EdgeBlocked(from.x, from.y, to.x, to.y)) return false;
            DoorState d = Map.DoorAt(to.x, to.y);
            if (d != null && !d.Open) return false;
            Machine mm = MachineAt(to);
            if (mm != null && !WallMounted(mm)) return false;
            foreach (int j in Map.ObjectsAt(to.x, to.y))
            {
                if (Map.Removed[j]) continue;
                string kind = Map.File.objects[j].kind;
                if (kind == "seat" || kind == "bed" || Map.File.objects[j].dense) return false;
            }
            if (dense && Crew.Exists(c => c.Cell == to && c.InMachine == null)) return false;
            return true;
        }

        /// <summary>Slides a loose map object one tile; whoever is buckled into it rides along.</summary>
        public bool MoveObj(int k, Int2 to)
        {
            StationObject o = Map.File.objects[k];
            Int2 from = new Int2(o.x, o.y);
            if (Mathf.Abs(to.x - from.x) + Mathf.Abs(to.y - from.y) != 1 || !DragFree(from, to, o.dense)) return false;
            Map.MoveObject(k, to.x, to.y);
            Frame f = FrameOfObject(k);
            if (f != null) { f.X = to.x; f.Y = to.y; if (FramesChanged != null) FramesChanged(); }
            Vector2 delta = new Vector2(to.x - from.x, to.y - from.y);
            foreach (CrewMember c in Crew) if (c.BuckledTo == k) c.Position += delta;
            if (ObjectMoved != null) ObjectMoved(k, from, to);
            if (ObjectsChanged != null) { ObjectsChanged(from); ObjectsChanged(to); }
            if (Random01 < 0.35f) Sfx("swing", new Vector2(to.x + 0.5f, to.y + 0.5f));
            return true;
        }

        /// <summary>Where the pulled thing is now (person, item, machine or object), and whether anything is pulled.</summary>
        public bool PulledCell(CrewMember c, out Int2 cell)
        {
            cell = new Int2(-1, -1);
            if (c.PullPerson != null) cell = c.PullPerson.Cell;
            else if (c.PullItem != null) cell = Cell(c.PullItem.Pos);
            else if (c.PullCloset != null) cell = c.PullCloset.Cell;
            else if (c.PullObj >= 0) cell = new Int2(Map.File.objects[c.PullObj].x, Map.File.objects[c.PullObj].y);
            else return false;
            return true;
        }

        bool StepPulled(CrewMember c, Int2 to)
        {
            if (c.PullCloset != null) return MoveCloset(c.PullCloset, to);
            if (c.PullObj >= 0) return MoveObj(c.PullObj, to);
            if (c.PullItem != null)
            {
                ItemEntity e = c.PullItem;
                Int2 a = Cell(e.Pos);
                if (!ItemStepFree(e.Pos, new Vector2(to.x + 0.5f, to.y + 0.5f))) return false;
                RemoveFromCell(e);
                e.Pos = new Vector2(to.x + 0.5f, to.y + 0.5f);
                AddToCell(e);
                c.PullVel = Vector2.zero;
                if (ItemsChanged != null) { ItemsChanged(a); ItemsChanged(to); }
                return true;
            }
            if (c.PullPerson != null)
            {
                Vector2 v = Vector2.zero;
                bool ok = SlideDrag(c.PullPerson, new Vector2(to.x + 0.5f, to.y + 0.5f), ref v);
                c.PullVel = Vector2.zero;
                return ok;
            }
            return false;
        }

        /// <summary>
        /// Ctrl+click on a tile next to the puller (SS14: move the pulled entity there): the pulled thing goes over, one
        /// tile at a time, if every step is free. Not onto the puller's own tile.
        /// </summary>
        public string PushPulled(CrewMember c, Int2 target)
        {
            Int2 at;
            if (!PulledCell(c, out at)) return null;
            Int2 pc = c.Cell;
            if (target == pc || Mathf.Max(Mathf.Abs(target.x - pc.x), Mathf.Abs(target.y - pc.y)) > 1) return "Можно передвинуть только на соседнюю клетку.";
            for (int n = 0; n < 3 && at != target; n++)
            {
                int dx = Math.Sign(target.x - at.x), dy = Math.Sign(target.y - at.y);
                Int2 step = Mathf.Abs(target.x - at.x) >= Mathf.Abs(target.y - at.y) ? new Int2(at.x + dx, at.y) : new Int2(at.x, at.y + dy);
                if (step == pc || !StepPulled(c, step))
                {
                    // round the other way (the puller or something in the way)
                    step = step.x != at.x ? new Int2(at.x, at.y + (dy != 0 ? dy : 1)) : new Int2(at.x + (dx != 0 ? dx : 1), at.y);
                    if (step == pc || !StepPulled(c, step)) return "Туда не пройдёт.";
                }
                PulledCell(c, out at);
            }
            c.PullLastCell = c.Cell;
            return null;
        }

        static int NextDir(int dir) { return dir == 1 ? 4 : dir == 4 ? 2 : dir == 2 ? 8 : 1; }   // clockwise: N, E, S, W

        int[] SpriteFor(string type, int dir)
        {
            if (spriteByTypeDir == null)
            {
                spriteByTypeDir = new Dictionary<string, int[]>();
                foreach (StationObject o in Map.File.objects)
                {
                    string key = o.type + "|" + o.dir;
                    if (o.s >= 0 && !spriteByTypeDir.ContainsKey(key)) spriteByTypeDir[key] = new[] { o.s, o.over };
                }
            }
            int[] s;
            return spriteByTypeDir.TryGetValue(type + "|" + dir, out s) ? s : null;
        }

        /// <summary>BM simple_rotation (Alt+click): a loose chair, bed, frame turns clockwise to the next side it has art for.</summary>
        public string RotateObj(CrewMember c, int k)
        {
            if (k < 0 || k >= Map.File.objects.Length || Map.Removed[k]) return null;
            StationObject o = Map.File.objects[k];
            if (!Adjacent(c, new Vector2(o.x + 0.5f, o.y + 0.5f))) return "Слишком далеко.";
            if (!ObjectMovable(k)) return "Прикручено — не повернуть.";
            Frame f = FrameOfObject(k);
            if (f != null)
            {
                f.Dir = NextDir(f.Dir);
                o.dir = f.Dir;
                Changed(f.Cell);
                return null;
            }
            int dir = o.dir;
            for (int n = 0; n < 3; n++)
            {
                dir = NextDir(dir);
                int[] sp = SpriteFor(o.type, dir);
                if (sp == null) continue;
                o.dir = dir; o.s = sp[0]; o.over = sp[1];
                foreach (CrewMember b in Crew) if (b.BuckledTo == k) b.Facing = dir == 1 ? 1 : dir == 2 ? 0 : dir == 4 ? 2 : 3;
                if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
                Sfx("ratchet", new Vector2(o.x + 0.5f, o.y + 0.5f));
                return null;
            }
            return "Это не повернуть.";
        }
    }
}
