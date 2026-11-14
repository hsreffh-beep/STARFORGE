using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The library of BM (modules/library: lib_items.dm, lib_machines.dm, random_books.dm; items/manuals.dm). Books carry
    /// their text (the manuals' own pages; a wiki manual names its wiki page) and open like paper (Z); a pen writes on an
    /// ordinary book, never on a manual (unique). A mapped bookcase takes in the books lying on its tile; the manual
    /// bookcases come with their manuals, a random bookcase loads 2 + pick(−1, −1, 0, 1, 1) books the first time it is
    /// touched (with no library database here they are manuals, as /obj/item/book/manual/random picks them). A book goes
    /// in with a click; the window lists the shelf to take one. The book binder takes a sheet of paper and after 5–15 s
    /// prints and binds it into a book "Print Job #nnn" with the sheet's text.
    /// </summary>
    public partial class StationSim
    {
        public static bool IsBook(ItemDef d) { return d != null && (d.type == "/obj/item/book" || d.type.StartsWith("/obj/item/book/manual") || d.type.StartsWith("/obj/item/book/random")); }
        public static bool IsManual(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/book/manual"); }

        readonly HashSet<Machine> bookcasesLoaded = new HashSet<Machine>();
        System.Random libraryRng;
        System.Random LibraryRng { get { if (libraryRng == null) libraryRng = new System.Random(8191); return libraryRng; } }

        static readonly Dictionary<string, string[]> ManualShelves = new Dictionary<string, string[]>
        {
            { "/obj/structure/bookcase/manuals/engineering", new[] { "/obj/item/book/manual/wiki/engineering_construction", "/obj/item/book/manual/wiki/engineering_hacking",
                "/obj/item/book/manual/wiki/engineering_guide", "/obj/item/book/manual/wiki/engineering_singulo_tesla", "/obj/item/book/manual/wiki/robotics_cyborgs" } },
            { "/obj/structure/bookcase/manuals/research_and_development", new[] { "/obj/item/book/manual/wiki/research_and_development" } },
            { "/obj/structure/bookcase/manuals/medical", new[] { "/obj/item/book/manual/wiki/medical_cloning" } },
        };

        /// <summary>/obj/item/book/manual/random: any manual but the banned ones.</summary>
        List<ItemDef> RandomManuals()
        {
            List<ItemDef> pool = new List<ItemDef>();
            foreach (ItemDef d in Content.Items)
            {
                if (!d.type.StartsWith("/obj/item/book/manual/") || d.type == "/obj/item/book/manual/random" || d.type == "/obj/item/book/manual/nuclear" || d.type == "/obj/item/book/manual/wiki") continue;
                if (string.IsNullOrEmpty(d.text)) continue;
                pool.Add(d);
            }
            return pool;
        }

        /// <summary>Bookcase Initialize(mapload) and the random load on first touch.</summary>
        public void LoadBookcase(Machine m)
        {
            if (bookcasesLoaded.Contains(m)) return;
            bookcasesLoaded.Add(m);
            List<ItemEntity> here = ItemsAt(m.Cell);
            if (here != null) foreach (ItemEntity e in new List<ItemEntity>(here)) if (IsBook(e.Def)) StoreIn(m, e);
            string[] shelf;
            if (m.Type != null && ManualShelves.TryGetValue(m.Type, out shelf))
                foreach (string t in shelf) { ItemEntity b = SpawnItem(t, m.Center); if (b != null) StoreIn(m, b); }
            if (m.Type != null && m.Type.StartsWith("/obj/structure/bookcase/random"))
            {
                System.Random r = LibraryRng;
                int[] jitter = { -1, -1, 0, 1, 1 };
                int n = 2 + jitter[r.Next(jitter.Length)];
                List<ItemDef> pool = RandomManuals();
                for (int i = 0; i < n && pool.Count > 0; i++) { ItemEntity b = SpawnItem(pool[r.Next(pool.Count)], m.Center, false); RemoveFromCell(b); StoreIn(m, b); }
            }
            if (ContainerChanged != null) ContainerChanged(m);
        }

        public string BookcasePut(CrewMember c, Machine m, ItemEntity e)
        {
            LoadBookcase(m);
            if (e == null || !IsBook(e.Def)) return "На полку ставят только книги.";
            StoreIn(m, e);
            if (ContainerChanged != null) ContainerChanged(m);
            Sfx("rustle", m.Center);
            return "Вы ставите «" + BookTitle(e) + "» на полку.";
        }

        public string BookcaseTake(CrewMember c, Machine m, ItemEntity e)
        {
            if (e == null || !m.Contents.Contains(e)) return null;
            if ((m.Center - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            m.Contents.Remove(e);
            e.Container = null;
            e.Pos = c.Position;
            Give(c, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы снимаете с полки «" + BookTitle(e) + "».";
        }

        public static string BookTitle(ItemEntity e) { return e.Label ?? e.Def.name; }

        // ------------------------------------------------------------ book binder

        class BindJob { public Machine Binder; public string Text; public float At; }
        readonly List<BindJob> bindJobs = new List<BindJob>();

        /// <summary>bookbinder/attackby with paper: the sheet goes in, a book comes out 5–15 s later.</summary>
        public string BindPaper(CrewMember c, Machine m, ItemEntity paper)
        {
            if (paper == null || !IsPaper(paper.Def)) return "Переплётчику нужна бумага.";
            if (!AreaPowered(m.Area)) return m.Name + " без питания.";
            string text = PaperText(paper);
            Unhold(c, paper);
            Destroy(paper);
            bindJobs.Add(new BindJob { Binder = m, Text = text, At = Elapsed + 5f + (float)LibraryRng.NextDouble() * 10f });
            Sfx("print", m.Center);
            return "Вы загружаете бумагу в " + m.Name + ". Он гудит, разогревая печатные барабаны.";
        }

        void TickLibrary()
        {
            for (int i = bindJobs.Count - 1; i >= 0; i--)
            {
                BindJob j = bindJobs[i];
                if (Elapsed < j.At) continue;
                bindJobs.RemoveAt(i);
                ItemEntity b = SpawnItem("/obj/item/book", j.Binder.Center + new Vector2(0f, -0.6f));
                if (b == null) continue;
                b.Text = j.Text;
                b.Label = "Print Job #" + (100 + LibraryRng.Next(900));
                Sfx("ping", j.Binder.Center);
                Notice(j.Binder.Name + " жужжит, печатает и переплетает новую книгу.");
            }
        }

        public int PendingBindJobs { get { return bindJobs.Count; } }
    }
}
