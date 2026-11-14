using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Detective work of BM (modules/detectivework: detective_work.dm, scanner.dm, evidence.dm). Whatever someone takes
    /// in hand gets their fingerprint (md5 of their DNA: 32 hex digits), unless they wear gloves (fingerless ones let
    /// prints through) — then the gloves get it; it may also catch fibres of what they wear (add_fibers: a suit 10 %, the
    /// uniform under a suit 12 % or alone 15 %, exposed gloves 20 %, ×1.2 on items), and bloody hands or bloody gloves
    /// leave the blood's DNA and type. A weapon that hits a bleeding body carries their blood. The forensic scanner
    /// (range 8) reads a thing's prints, blood, fibres and reagents, or a person's own print when they have no gloves,
    /// three seconds per kind of trace, into its log; in hand (Z) it prints the log as Forensic Record FR-n and clears it.
    /// An evidence bag keeps a thing from new prints. The security records show each crewmember's print and blood type.
    /// </summary>
    public partial class StationSim
    {
        public class Traces
        {
            public readonly List<string> Prints = new List<string>();
            public readonly List<string> Fibers = new List<string>();
            public readonly Dictionary<string, string> Blood = new Dictionary<string, string>();
        }

        readonly Dictionary<ItemEntity, Traces> traces = new Dictionary<ItemEntity, Traces>();
        readonly Dictionary<CrewMember, CrewMember> handBlood = new Dictionary<CrewMember, CrewMember>();
        readonly Dictionary<ItemEntity, List<string>> scannerLogs = new Dictionary<ItemEntity, List<string>>();
        readonly Dictionary<CrewMember, string> prints = new Dictionary<CrewMember, string>();
        int forensicPrintCount;
        System.Random forensicRng;
        System.Random ForensicRng { get { if (forensicRng == null) forensicRng = new System.Random(5309); return forensicRng; } }

        public static bool IsForensicScanner(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/detective_scanner"); }
        public static bool IsEvidenceBag(ItemDef d) { return d != null && d.type == "/obj/item/evidencebag"; }

        public Traces TracesOf(ItemEntity e)
        {
            Traces t;
            if (!traces.TryGetValue(e, out t)) traces[e] = t = new Traces();
            return t;
        }

        public bool HasTraces(ItemEntity e) { Traces t; return traces.TryGetValue(e, out t) && (t.Prints.Count + t.Fibers.Count + t.Blood.Count) > 0; }

        /// <summary>md5(dna.uni_identity): one person's print, the same all shift.</summary>
        public string FingerprintOf(CrewMember c)
        {
            string p;
            if (prints.TryGetValue(c, out p)) return p;
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(c.Name + "#" + c.Id + "#" + c.BloodType));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                p = sb.ToString();
            }
            prints[c] = p;
            return p;
        }

        /// <summary>The blood DNA of a person (unique_enzymes): a print-like code of its own.</summary>
        public string BloodDnaOf(CrewMember c) { string f = FingerprintOf(c); return f.Substring(16) + f.Substring(0, 16); }

        ItemEntity WornIn(CrewMember c, string slot) { ItemEntity e; return c.Worn.TryGetValue(slot, out e) ? e : null; }

        /// <summary>add_fingerprint: on a thing someone handles (the bag a thing is in takes them instead).</summary>
        public void AddFingerprint(CrewMember c, ItemEntity e)
        {
            if (c == null || e == null || c.IsSilicon) return;
            AddFibers(c, e);
            ItemEntity gloves = WornIn(c, "gloves");
            if (gloves != null && !gloves.Def.type.Contains("fingerless"))
            {
                if (gloves != e) { Traces g = TracesOf(gloves); string fp = FingerprintOf(c); if (!g.Prints.Contains(fp)) g.Prints.Add(fp); }
                return;
            }
            Traces t = TracesOf(e);
            string f = FingerprintOf(c);
            if (!t.Prints.Contains(f)) t.Prints.Add(f);
        }

        /// <summary>add_fibers: what the hands carry (blood) and what the clothes shed.</summary>
        void AddFibers(CrewMember c, ItemEntity e)
        {
            Traces t = TracesOf(e);
            ItemEntity gloves = WornIn(c, "gloves"), suit = WornIn(c, "suit"), uniform = WornIn(c, "uniform");
            CrewMember victim;
            if (handBlood.TryGetValue(c, out victim) && (c.BloodyHands || (gloves != null && gloves.Bloody)) && gloves != e) AddBlood(e, victim);
            float mul = 1.2f;
            System.Random r = ForensicRng;
            if (suit != null)
            {
                Fiber(t, "Материал от " + ItemName(suit) + ".", 10f * mul, r);
                if (uniform != null && suit.Def.type.Contains("jacket")) Fiber(t, "Волокна от " + ItemName(uniform) + ".", 12f * mul, r);
                if (gloves != null && !suit.Def.type.Contains("/space")) Fiber(t, "Материал от пары " + ItemName(gloves) + ".", 20f * mul, r);
            }
            else
            {
                if (uniform != null) Fiber(t, "Волокна от " + ItemName(uniform) + ".", 15f * mul, r);
                if (gloves != null) Fiber(t, "Материал от пары " + ItemName(gloves) + ".", 20f * mul, r);
            }
        }

        static void Fiber(Traces t, string text, float pct, System.Random r)
        {
            if (r.NextDouble() * 100.0 < pct && !t.Fibers.Contains(text)) t.Fibers.Add(text);
        }

        public void AddBlood(ItemEntity e, CrewMember who)
        {
            if (e == null || who == null || who.IsSilicon) return;
            TracesOf(e).Blood[BloodDnaOf(who)] = who.BloodType;
            e.Bloody = true;
        }

        /// <summary>Who beat a bleeding body with bare hands carries its blood on them.</summary>
        void NoteHandBlood(CrewMember attacker, CrewMember victim) { handBlood[attacker] = victim; }

        /// <summary>detective_scanner/scan: what it finds on a thing (or a person) goes into its log.</summary>
        public string ForensicScan(CrewMember c, ItemEntity scanner, ItemEntity target, CrewMember person)
        {
            if (scanner.ReadyAt > Elapsed) return "Сканер ещё анализирует.";
            Vector2 at = person != null ? person.Position : target.Pos;
            if ((at - c.Position).magnitude > 8.5f) return "Слишком далеко.";
            List<string> prints = new List<string>(), fibers = new List<string>(), reagents = new List<string>();
            Dictionary<string, string> blood = new Dictionary<string, string>();
            string name;
            if (person != null)
            {
                name = person.Name;
                if (WornIn(person, "gloves") == null && !person.IsSilicon) prints.Add(FingerprintOf(person));
            }
            else
            {
                name = ItemName(target);
                Traces t;
                if (traces.TryGetValue(target, out t)) { prints.AddRange(t.Prints); fibers.AddRange(t.Fibers); foreach (KeyValuePair<string, string> kv in t.Blood) blood[kv.Key] = kv.Value; }
                if (target.Chem != null) foreach (ReagentAmount a in target.Chem.List) { ReagentDef d = Chem.Get(a.id); reagents.Add("Реагент: " + (d != null ? d.name : a.id) + " — " + a.amount.ToString("0.#") + " ед."); }
            }
            List<string> log;
            if (!scannerLogs.TryGetValue(scanner, out log)) scannerLogs[scanner] = log = new List<string>();
            log.Add("<b>" + ClockText + " — " + name + "</b>");
            int kinds = 0;
            if (prints.Count > 0) { kinds++; log.Add("Отпечатки:"); foreach (string p in prints) log.Add("  " + p); }
            if (blood.Count > 0) { kinds++; log.Add("Кровь:"); foreach (KeyValuePair<string, string> kv in blood) log.Add("  Группа: " + kv.Value + " ДНК: " + kv.Key); }
            if (fibers.Count > 0) { kinds++; log.Add("Волокна:"); foreach (string f in fibers) log.Add("  " + f); }
            if (reagents.Count > 0) { kinds++; log.Add("Реагенты:"); foreach (string r in reagents) log.Add("  " + r); }
            if (kinds == 0) log.Add("<i># Следов не найдено #</i>");
            log.Add("---------------------------------");
            scanner.ReadyAt = Elapsed + 3f * Mathf.Max(1, kinds);
            Sfx("button", c.Position);
            return kinds == 0 ? "Ни отпечатков, ни крови, ни волокон на " + name + "." : "Скан " + name + ": " + string.Join("; ", Summary(prints, blood, fibers, reagents).ToArray()) + ".";
        }

        static List<string> Summary(List<string> p, Dictionary<string, string> b, List<string> f, List<string> r)
        {
            List<string> s = new List<string>();
            if (p.Count > 0) s.Add("отпечатков " + p.Count);
            if (b.Count > 0) s.Add("кровь " + b.Count);
            if (f.Count > 0) s.Add("волокон " + f.Count);
            if (r.Count > 0) s.Add("реагентов " + r.Count);
            return s;
        }


        public List<string> ScannerLog(ItemEntity scanner) { List<string> l; return scannerLogs.TryGetValue(scanner, out l) ? l : new List<string>(); }

        /// <summary>attack_self: the log printed as FR-n, then cleared.</summary>
        public string PrintForensicReport(CrewMember c, ItemEntity scanner)
        {
            List<string> log = ScannerLog(scanner);
            if (log.Count == 0 || scanner.ReadyAt > Elapsed) return "В сканере нет записей или он занят.";
            ItemEntity paper = SpawnItem("/obj/item/paper", c.Position);
            if (paper == null) return null;
            int n = ++forensicPrintCount;
            paper.Text = "<b>Криминалистический отчёт FR-" + n + "</b>\n" + string.Join("\n", log.ToArray()) + "\n<b>Заметки:</b>\n";
            paper.Label = "FR-" + n + " «Криминалистический отчёт»";
            scannerLogs.Remove(scanner);
            Give(c, paper);
            Sfx("print", c.Position);
            return "Сканер печатает отчёт FR-" + n + ", журнал очищен.";
        }

        /// <summary>evidencebag/evidencebagEquip: a thing into the bag (one at a time, nothing big).</summary>
        public string BagEvidence(CrewMember c, ItemEntity bag, ItemEntity e)
        {
            if (bag.Contents.Count > 0) return "В пакете уже что-то есть.";
            if (IsEvidenceBag(e.Def) || e.Def.anchored || e.Def.wclass > 3) return ItemName(e) + " не влезает в пакет.";
            if (e.Holder != null) Unhold(e.Holder, e); else { RemoveFromCell(e); if (ItemsChanged != null) ItemsChanged(Cell(e.Pos)); }
            e.InItem = bag;
            bag.Contents.Add(e);
            bag.Label = "пакет для улик (" + ItemName(e) + ")";
            Sfx("rustle", c.Position);
            return "Вы кладёте " + ItemName(e) + " в пакет для улик.";
        }

        /// <summary>attack_self: the thing comes out into the other hand.</summary>
        public string UnbagEvidence(CrewMember c, ItemEntity bag)
        {
            if (bag.Contents.Count == 0) return "Пакет пуст.";
            ItemEntity e = bag.Contents[0];
            bag.Contents.Clear();
            e.InItem = null;
            bag.Label = null;
            e.Pos = c.Position;
            if (c.Hands[1 - c.ActiveHand] == null) { c.Hands[1 - c.ActiveHand] = e; e.Holder = c; AddFingerprint(c, e); }
            else { AddToCell(e); if (ItemsChanged != null) ItemsChanged(c.Cell); }
            Sfx("rustle", c.Position);
            return "Вы достаёте " + ItemName(e) + " из пакета.";
        }
    }
}
