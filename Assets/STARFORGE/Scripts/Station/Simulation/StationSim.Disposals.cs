using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The disposal pipe network of BM (modules/recycling/disposal: pipe.dm, pipe_sorting.dm, holder.dm, bin.dm,
    /// outlet.dm; sortingmachinery.dm). A flushed bin hands its contents to a holder that starts in the trunk under the
    /// bin and travels one pipe a step (20 a second, 10 with someone inside, at most 1000 steps): a pipe passes it on
    /// through its other openings (dpdir without the way it came in), a junction sends what came in from a side out the
    /// main way and what came along the main way out either side (50/50), a mail sorter turns it aside when its
    /// destination tag is one of the sorter's tags, a wrap sorter when it holds a parcel. A trunk not entered from its
    /// bin delivers into what stands on it: an outlet throws the contents out in front, a bin takes them back. Where
    /// the next pipe is missing everything spills out on that tile. Package wrapper makes a parcel of an item, the
    /// destination tagger (TagMaster: the 30 BM destinations) sets its tag; a delivery chute tags everything 1 (Disposals).
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] TaggerLocations = { "Disposals", "Cargo Bay", "QM Office", "Engineering", "CE Office", "Atmospherics", "Security",
            "HoS Office", "Medbay", "CMO Office", "Chemistry", "Research", "RD Office", "Robotics", "HoP Office", "Library", "Chapel", "Theatre", "Bar",
            "Kitchen", "Hydroponics", "Janitor Closet", "Genetics", "Circuitry", "Toxins", "Dormitories", "Virology", "Xenobiology", "Law Office", "Detective's Office" };

        public class DisposalPipe { public int X, Y, Dir, Dirs; public string Kind; public List<int> Tags = new List<int>(); }

        public class DisposalHolder
        {
            public readonly List<ItemEntity> Items = new List<ItemEntity>();
            public CrewMember Rider;
            public Machine From;
            public DisposalPipe Pipe;
            public int Dir;           // 0: just entered from a bin (DM DOWN)
            public int Tag;           // destinationTag
            public bool ToMail, Done;
            public int Count = 1000;
            public float Step;
            public Int2 At { get { return new Int2(Pipe.X, Pipe.Y); } }
        }

        Dictionary<int, List<DisposalPipe>> disposalPipes;
        public readonly List<DisposalHolder> DisposalHolders = new List<DisposalHolder>();
        System.Random disposalRng;

        Dictionary<int, List<DisposalPipe>> DisposalNet
        {
            get
            {
                if (disposalPipes != null) return disposalPipes;
                disposalPipes = new Dictionary<int, List<DisposalPipe>>();
                if (Map.File.disposals != null)
                    foreach (StationDisposal d in Map.File.disposals)
                    {
                        if (!Map.InBounds(d.x, d.y)) continue;
                        DisposalPipe p = new DisposalPipe { X = d.x, Y = d.y, Dir = d.dir, Dirs = d.dirs, Kind = d.kind };
                        if (d.tags != null) p.Tags.AddRange(d.tags);
                        int k = Map.Index(d.x, d.y);
                        List<DisposalPipe> l;
                        if (!disposalPipes.TryGetValue(k, out l)) disposalPipes[k] = l = new List<DisposalPipe>();
                        l.Add(p);
                    }
                return disposalPipes;
            }
        }

        public List<DisposalPipe> DisposalPipesAt(Int2 c)
        {
            List<DisposalPipe> l;
            return Map.InBounds(c.x, c.y) && DisposalNet.TryGetValue(Map.Index(c.x, c.y), out l) ? l : null;
        }

        DisposalPipe TrunkAt(Int2 c)
        {
            List<DisposalPipe> l = DisposalPipesAt(c);
            if (l != null) foreach (DisposalPipe p in l) if (p.Kind == "trunk") return p;
            return null;
        }

        public static bool IsParcel(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/small_delivery"); }
        public static bool IsPackageWrap(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/stack/packageWrap"); }
        public static bool IsDestTagger(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/dest_tagger"); }

        /// <summary>The bin's flush: true when its trunk took the load (false: no pipes under it).</summary>
        bool FlushIntoPipes(Machine bin)
        {
            DisposalPipe trunk = TrunkAt(bin.Cell);
            if (trunk == null) return false;
            DisposalHolder h = new DisposalHolder { Pipe = trunk, Dir = 0, From = bin };
            foreach (ItemEntity e in bin.Contents.ToArray())
            {
                bin.Contents.Remove(e);
                e.Container = null;
                h.Items.Add(e);
            }
            if (bin.Occupant != null) { h.Rider = bin.Occupant; bin.Occupant = null; }
            // newHolderDestination / the parcels' disposal_handling: the tag of what is aboard (a chute sends to Disposals)
            if (bin.Type != null && bin.Type.StartsWith("/obj/machinery/disposal/deliveryChute")) h.Tag = 1;
            else if (h.Rider == null)
                foreach (ItemEntity e in h.Items) if (IsParcel(e.Def) && e.Mode > 0) h.Tag = e.Mode;
            foreach (ItemEntity e in h.Items) if (IsParcel(e.Def)) h.ToMail = true;
            DisposalHolders.Add(h);
            return true;
        }

        /// <summary>nextdir of the pipe the holder is in (0: nowhere further).</summary>
        int DisposalNextDir(DisposalPipe p, DisposalHolder h)
        {
            int back = h.Dir == 0 ? 0 : Reverse(h.Dir);
            switch (p.Kind)
            {
                case "trunk": return h.Dir == 0 ? p.Dir : 0;
                case "junction":
                    if (back != p.Dir) return p.Dir;
                    {
                        int mask = p.Dirs & ~p.Dir, sec = 0;
                        foreach (int d in new[] { 1, 2, 4, 8 }) if ((d & mask) != 0) { sec = d; break; }
                        if (disposalRng == null) disposalRng = new System.Random(4127);
                        return disposalRng.Next(2) == 0 ? sec : mask & ~sec;
                    }
                case "sort": case "wrap":
                    {
                        int sortdir = p.Dirs & ~(p.Dir | Reverse(p.Dir));
                        if (h.Dir != sortdir && (p.Kind == "sort" ? p.Tags.Contains(h.Tag) : h.ToMail)) return sortdir;
                        return p.Dir;
                    }
                default: return p.Dirs & ~back;
            }
        }

        static int FirstDir(int mask) { foreach (int d in new[] { 1, 2, 4, 8 }) if ((mask & d) != 0) return d; return 0; }

        void TickDisposalHolders(float dt)
        {
            for (int i = DisposalHolders.Count - 1; i >= 0; i--)
            {
                DisposalHolder h = DisposalHolders[i];
                h.Step += dt * (h.Rider != null ? 10f : 20f);
                while (h.Step >= 1f && !h.Done)
                {
                    h.Step -= 1f;
                    StepHolder(h);
                }
                if (h.Done) DisposalHolders.RemoveAt(i);
            }
        }

        void StepHolder(DisposalHolder h)
        {
            DisposalPipe p = h.Pipe;
            if (p.Kind == "trunk" && h.Dir != 0) { DeliverAtTrunk(h); return; }
            int nd = FirstDir(DisposalNextDir(p, h));
            if (nd == 0 || --h.Count <= 0) { ExpelHolder(h, h.At, 0); return; }
            Int2 v = DirVec(nd);
            Int2 next = new Int2(p.X + v.x, p.Y + v.y);
            h.Dir = nd;
            DisposalPipe q = null;
            List<DisposalPipe> l = DisposalPipesAt(next);
            if (l != null) foreach (DisposalPipe o in l) if ((o.Dirs & Reverse(nd)) != 0) { q = o; break; }
            if (q == null) { ExpelHolder(h, next, nd); return; }   // the pipe ends: it all spills out here
            bool turn = h.Pipe != null && h.Dir != 0 && q.Dir != 0 && (q.Dirs & (q.Dirs - 1)) != 0 && FirstDir(DisposalNextDir(q, h)) != nd;
            h.Pipe = q;
            // someone riding: they are where the pipe is (the camera follows them through the station), knocked about at
            // every bend (BM disposal holder: the rider is carried inside it)
            if (h.Rider != null)
            {
                h.Rider.Position = new Vector2(q.X + 0.5f, q.Y + 0.5f);
                h.Rider.Velocity = Vector2.zero;
                if (turn)
                {
                    Sfx(Random01 < 0.5f ? "clang1" : "clang2", h.Rider.Position);
                    if (h.Rider == Player && 0.18f > PendingShake) PendingShake = 0.18f;
                    h.Rider.Brute += 0.4f;
                }
            }
        }

        /// <summary>trunk/transfer: into the outlet or bin standing on the trunk, else out onto the floor.</summary>
        void DeliverAtTrunk(DisposalHolder h)
        {
            Machine m = MachineAt(h.At);
            if (m != null && m.Cls == "disposal_out")
            {
                int od = m.Info != null && m.Info.dir > 0 ? m.Info.dir : 2;
                Int2 v = DirVec(od);
                Int2 front = new Int2(m.X + v.x, m.Y + v.y);
                Sfx("hiss", m.Center);
                ExpelHolder(h, Map.IsSolid(front.x, front.y) ? m.Cell : front, 0);
                return;
            }
            if (m != null && m.Cls == "disposal")
            {
                foreach (ItemEntity e in h.Items) { e.Container = m; e.Pos = m.Center; m.Contents.Add(e); }
                h.Items.Clear();
                if (h.Rider != null) { ExpelRider(h, m.Center); }
                h.Done = true;
                if (ContainerChanged != null) ContainerChanged(m);
                return;
            }
            ExpelHolder(h, h.At, 0);
        }

        void ExpelHolder(DisposalHolder h, Int2 cell, int dir)
        {
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            foreach (ItemEntity e in h.Items)
            {
                e.Container = null;
                e.Pos = at + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.4f);
                AddToCell(e);
            }
            h.Items.Clear();
            if (h.Rider != null) ExpelRider(h, at);
            h.Done = true;
            if (ItemsChanged != null) ItemsChanged(cell);
        }

        void ExpelRider(DisposalHolder h, Vector2 at)
        {
            CrewMember t = h.Rider;
            h.Rider = null;
            if (t.InMachine != null && t.InMachine.Occupant == t) t.InMachine.Occupant = null;
            t.InMachine = null;
            t.Position = at;
            t.Brute += 6f;
            t.Knockdown = Mathf.Max(t.Knockdown, 2f);
            t.Confused = Mathf.Max(t.Confused, 6f);   // the world spins after the ride
            Sfx("hiss", at);
            Pain(t, 8f);
            Notice(t.FirstName + " вылетает из мусорной трубы.", t);
        }

        /// <summary>Someone riding the pipes is kept with the holder (not in the bin they went in by).</summary>
        public DisposalHolder RidingPipes(CrewMember c)
        {
            foreach (DisposalHolder h in DisposalHolders) if (h.Rider == c) return h;
            return null;
        }

        // ------------------------------------------------------------ parcels and the destination tagger

        /// <summary>packageWrap/afterattack on an item: a parcel with the item inside (one sheet).</summary>
        public string WrapItem(CrewMember c, ItemEntity wrap, ItemEntity target)
        {
            if (target == null || target.Def.anchored || IsParcel(target.Def) || target.Def.kind == "mech") return "Это не завернуть.";
            ItemDef pd = Content.ItemLike("/obj/item/small_delivery");
            if (pd == null) return null;
            Vector2 at = target.Pos;
            if (target.Holder != null) { at = target.Holder.Position; Unhold(target.Holder, target); }
            else RemoveFromCell(target);
            ItemEntity parcel = SpawnItem(pd, at, false);
            RemoveFromCell(parcel);
            target.InItem = parcel;
            parcel.Contents.Add(target);
            parcel.Label = "посылка (" + ItemName(target) + ")";
            UseStack(c, wrap, 1);
            Give(c, parcel);
            Sfx("rustle", c.Position);
            return "Вы заворачиваете " + ItemName(target) + ".";
        }

        /// <summary>Opening a parcel: the thing inside goes to the hand, the wrapping is gone.</summary>
        public string Unwrap(CrewMember c, ItemEntity parcel)
        {
            Unhold(c, parcel);
            Sfx("rustle", c.Position);
            ItemEntity inside = parcel.Contents.Count > 0 ? parcel.Contents[0] : null;
            parcel.Contents.Clear();
            Destroy(parcel);
            if (inside == null) return "Пусто.";
            inside.InItem = null;
            inside.Pos = c.Position;
            Give(c, inside);
            return "Вы разворачиваете посылку: " + ItemName(inside) + ".";
        }

        /// <summary>TagMaster: the tagger's current destination (Mode, 1..30).</summary>
        public string CycleDestTag(ItemEntity tagger)
        {
            tagger.Mode = tagger.Mode % TaggerLocations.Length + 1;
            return "Назначение: " + TaggerLocations[tagger.Mode - 1] + ".";
        }

        /// <summary>The tagger on a parcel: its sort_tag.</summary>
        public string TagParcel(ItemEntity tagger, ItemEntity parcel)
        {
            if (tagger.Mode <= 0) return "Сначала выберите назначение (Z).";
            parcel.Mode = tagger.Mode;
            Sfx("button", parcel.Pos);
            return "*" + TaggerLocations[tagger.Mode - 1].ToUpper() + "*";
        }

        /// <summary>The tagger on a mail sorting pipe (an open floor): adds or removes its tag from the sorter's filter.</summary>
        public string TagSorter(ItemEntity tagger, Int2 cell)
        {
            List<DisposalPipe> l = DisposalPipesAt(cell);
            if (l == null || tagger.Mode <= 0) return null;
            foreach (DisposalPipe p in l)
            {
                if (p.Kind != "sort") continue;
                string n = TaggerLocations[tagger.Mode - 1];
                if (p.Tags.Remove(tagger.Mode)) return "Фильтр «" + n + "» снят.";
                p.Tags.Add(tagger.Mode);
                return "Фильтр «" + n + "» добавлен.";
            }
            return null;
        }
    }
}
