using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [System.Serializable]
    public class MutationDef
    {
        public string type, name, desc, quality, gain, lose;
        public bool locked;
        public int difficulty = 8, instability, blocks = 4;
        public string[] conflicts = new string[0];
        public string[] traits = new string[0];   // TRAIT_X its on_acquiring adds
    }

    [System.Serializable]
    public class MutationFile { public List<MutationDef> mutations = new List<MutationDef>(); }

    /// <summary>A carbon's DNA (BM datums/dna.dm): 8 mutation blocks with their current gene strings, the strings it
    /// was born with (for highlighting), and the mutations active now.</summary>
    public class DnaState
    {
        public readonly List<string> Index = new List<string>();                      // mutation types, in block order
        public readonly Dictionary<string, string> Genes = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Default = new Dictionary<string, string>();
        public readonly List<string> Active = new List<string>();
    }

    /// <summary>
    /// Genetics after BM (datums/dna.dm, game/machinery/dna_scanner.dm, computer/dna_console.dm, controllers setupGenetics):
    ///  • every mutation has a true gene sequence for the round: blocks × 4 random pairs of AT / TA / GC / CG, and an
    ///    alias "Mutation N" in a shuffled order;
    ///  • every carbon's DNA holds 8 blocks: Monkified first, then 7 drawn from the unlocked positive, negative and minor
    ///    negative mutations (shuffled); each block starts from the true sequence with difficulty + rand(−2, 4) genes
    ///    knocked out to "X" (create_sequence);
    ///  • a mutation is active while its block equals the true sequence (domutcheck / check_block);
    ///  • the DNA console works the occupant of a scanner beside it (a cardinal neighbour): a pulse sets one gene to
    ///    A, T, G, C or X and irradiates the occupant by 1; the joker fills in the true gene (ready 20 min after the
    ///    console starts and 20 min after each use); scrambling makes all-new blocks (+50 radiation, once a minute);
    ///    an active, unscrambled mutation is discovered, and the console then shows its name.
    /// The mutations' effects: StationSim.Mutations. Not yet: chromosomes, injectors and the genetic makeup buffers.
    /// </summary>
    public partial class StationSim
    {
        public const int DnaBlocks = 8, DnaSequencePairs = 4;
        public const float JokerTimeout = 1200f, ScrambleTimeout = 60f;
        public const string RaceMut = "/datum/mutation/human/race";
        static readonly string[] GenePairs = { "AT", "TA", "GC", "CG" };

        static MutationFile mutationData;
        public static List<MutationDef> Mutations
        {
            get
            {
                if (mutationData == null) { TextAsset t = Resources.Load<TextAsset>("Data/mutations"); mutationData = t != null ? JsonUtility.FromJson<MutationFile>(t.text) : new MutationFile(); }
                return mutationData.mutations;
            }
        }
        public static MutationDef Mutation(string type) { return Mutations.Find(m => m.type == type); }

        Dictionary<string, string> fullSequences, aliasOf;
        readonly HashSet<string> discoveredMutations = new HashSet<string>();
        readonly Dictionary<CrewMember, DnaState> dna = new Dictionary<CrewMember, DnaState>();
        readonly Dictionary<Machine, float> jokerReady = new Dictionary<Machine, float>(), scrambleReady = new Dictionary<Machine, float>();
        System.Random geneRng;

        void SetupGenetics()
        {
            if (fullSequences != null) return;
            geneRng = new System.Random(Seed ^ 0x6E6E);
            fullSequences = new Dictionary<string, string>();
            aliasOf = new Dictionary<string, string>();
            List<MutationDef> all = new List<MutationDef>(Mutations);
            Shuffle(all, geneRng);
            for (int i = 0; i < all.Count; i++)
            {
                MutationDef m = all[i];
                aliasOf[m.type] = "Мутация " + (i + 1);
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                for (int k = 0; k < m.blocks * DnaSequencePairs; k++) sb.Append(GenePairs[geneRng.Next(4)]);
                fullSequences[m.type] = sb.ToString();
            }
        }

        static void Shuffle<T>(List<T> l, System.Random r) { for (int i = l.Count - 1; i > 0; i--) { int j = r.Next(i + 1); T t = l[i]; l[i] = l[j]; l[j] = t; } }

        public string TrueSequence(string type) { SetupGenetics(); string s; return fullSequences.TryGetValue(type, out s) ? s : ""; }
        public string MutationAlias(string type) { SetupGenetics(); string s; return aliasOf.TryGetValue(type, out s) ? s : "?"; }
        public bool MutationDiscovered(string type) { return discoveredMutations.Contains(type); }

        /// <summary>create_sequence: the true sequence with difficulty + rand(−2, 4) genes knocked out.</summary>
        string ChippedSequence(MutationDef m)
        {
            char[] s = TrueSequence(m.type).ToCharArray();
            int d = m.difficulty + geneRng.Next(-2, 5);
            for (; d > 0 && s.Length > 0; d--) s[geneRng.Next(s.Length)] = 'X';
            return new string(s);
        }

        public static bool HasDna(CrewMember c) { return c != null && !c.IsSilicon && c.Profile != null; }

        /// <summary>generate_dna_blocks, made the first time someone's DNA is looked at.</summary>
        public DnaState Dna(CrewMember c)
        {
            if (!HasDna(c)) return null;
            DnaState d;
            if (dna.TryGetValue(c, out d)) return d;
            SetupGenetics();
            d = new DnaState();
            GenerateDnaBlocks(d);
            dna[c] = d;
            c.Dna = d;
            return d;
        }

        void GenerateDnaBlocks(DnaState d)
        {
            d.Index.Clear(); d.Genes.Clear(); d.Default.Clear();
            List<MutationDef> pool = Mutations.FindAll(m => !m.locked && (m.quality == "POSITIVE" || m.quality == "NEGATIVE" || m.quality == "MINOR_NEGATIVE"));
            Shuffle(pool, geneRng);
            MutationDef race = Mutation(RaceMut);
            List<MutationDef> chosen = new List<MutationDef>();
            if (race != null) chosen.Add(race);
            for (int i = 0; i < pool.Count && chosen.Count < DnaBlocks; i++) chosen.Add(pool[i]);
            foreach (MutationDef m in chosen)
            {
                d.Index.Add(m.type);
                d.Genes[m.type] = ChippedSequence(m);
                d.Default[m.type] = d.Genes[m.type];
            }
            List<string> order = new List<string>(d.Index);
            Shuffle(order, geneRng);
            d.Index.Clear(); d.Index.AddRange(order);
        }

        /// <summary>domutcheck: a block equal to the true sequence turns its mutation on; one that is not, off.</summary>
        public void DomutCheck(CrewMember c)
        {
            DnaState d = Dna(c);
            if (d == null) return;
            foreach (string t in d.Index)
            {
                bool on = d.Genes[t] == TrueSequence(t);
                bool was = d.Active.Contains(t);
                if (on == was) continue;
                MutationDef m = Mutation(t);
                if (on)
                {
                    d.Active.Add(t);
                    if (m != null && !string.IsNullOrEmpty(m.gain)) Notice(m.gain, c);
                }
                else
                {
                    d.Active.Remove(t);
                    if (m != null && !string.IsNullOrEmpty(m.lose)) Notice(m.lose, c);
                }
            }
        }

        public bool HasMutation(CrewMember c, string type) { DnaState d; return c != null && dna.TryGetValue(c, out d) && d.Active.Contains(type); }

        // ------------------------------------------------------------ the scanner and its console

        public Machine ConsoleScanner(Machine console)
        {
            foreach (Int2 dlt in new[] { new Int2(0, 1), new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0) })
            {
                Machine s = MachineAtClass(new Int2(console.X + dlt.x, console.Y + dlt.y), "dna_scanner");
                if (s != null) return s;
            }
            return null;
        }

        /// <summary>can_modify_occupant: a powered, unbroken scanner beside the console with a living carbon inside.</summary>
        public CrewMember GeneticsOccupant(Machine console)
        {
            Machine s = ConsoleScanner(console);
            if (s == null || s.Broken || !Powered(s) || !Powered(console)) return null;
            CrewMember o = s.Occupant;
            return o != null && !o.Dead && HasDna(o) ? o : null;
        }

        float JokerReadyAt(Machine console) { float t; if (!jokerReady.TryGetValue(console, out t)) jokerReady[console] = t = JokerTimeout; return t; }
        public float JokerIn(Machine console) { return Mathf.Max(0f, JokerReadyAt(console) - Elapsed); }
        public float ScrambleIn(Machine console) { float t; return scrambleReady.TryGetValue(console, out t) ? Mathf.Max(0f, t - Elapsed) : Mathf.Max(0f, ScrambleTimeout - Elapsed); }

        /// <summary>"pulse_gene": one gene of a block set to A, T, G, C, X, or J (the joker: the true gene).</summary>
        public string PulseGene(Machine console, string type, int pos, char gene)
        {
            CrewMember o = GeneticsOccupant(console);
            if (o == null) return "Нет пациента в сканере.";
            DnaState d = Dna(o);
            if (!d.Genes.ContainsKey(type)) return null;
            char[] s = d.Genes[type].ToCharArray();
            if (pos < 0 || pos >= s.Length) return null;
            if (gene == 'J')
            {
                if (JokerIn(console) > 0f) return "Джокер будет готов через " + Mathf.CeilToInt(JokerIn(console)) + " с.";
                gene = TrueSequence(type)[pos];
                jokerReady[console] = Elapsed + JokerTimeout;
            }
            if ("ATGCX".IndexOf(gene) < 0) return null;
            if (gene == 'X') { char[] df = d.Default[type].ToCharArray(); df[pos] = 'X'; d.Default[type] = new string(df); }
            s[pos] = gene;
            d.Genes[type] = new string(s);
            DomutCheck(o);
            o.Radiation += 1f;   // RADIATION_STRENGTH_MULTIPLIER / damage_coeff
            CheckDiscovery(o, type);
            return null;
        }

        /// <summary>"scramble_dna": all-new blocks, every mutation gone; +50 radiation; once a minute.</summary>
        public string ScrambleDna(Machine console)
        {
            CrewMember o = GeneticsOccupant(console);
            if (o == null) return "Нет пациента в сканере.";
            if (ScrambleIn(console) > 0f) return "Перемешивание будет доступно через " + Mathf.CeilToInt(ScrambleIn(console)) + " с.";
            DnaState d = Dna(o);
            GenerateDnaBlocks(d);
            DomutCheck(o);
            scrambleReady[console] = Elapsed + ScrambleTimeout;
            o.Radiation += 50f;
            return "ДНК-цепи перемешаны.";
        }

        /// <summary>check_discovery: an active mutation of the occupant becomes known by its name.</summary>
        public bool CheckDiscovery(CrewMember o, string type)
        {
            if (!HasMutation(o, type) || discoveredMutations.Contains(type)) return false;
            discoveredMutations.Add(type);
            MutationDef m = Mutation(type);
            Notice("Открыта новая мутация: " + (m != null ? m.name : type) + "!", o);
            return true;
        }

        /// <summary>The console's name for a block: the mutation's name once discovered, its alias before.</summary>
        public string BlockName(string type)
        {
            MutationDef m = Mutation(type);
            return MutationDiscovered(type) && m != null ? m.name : MutationAlias(type);
        }
    }
}
