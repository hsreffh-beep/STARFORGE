using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Genetics part 2 after BM: what radiation and active mutations do to a carbon, every 2 s Life tick.
    ///  • Radiation (carbon/life.dm handle_mutations_and_radiation, species.dm): −0.5 rads a tick; above 500 toxin
    ///    ln(rads − 500) × 0.05; above 800 the hair falls out (15 %); above 1250 a random negative mutation (1 %); above
    ///    2000 vomiting (1 %) and collapsing for 3 ds (1 %).
    ///  • Mutations with traits (ADD_TRAIT in on_acquiring) give them to HasTrait: Space Adaptation resists cold and low
    ///    pressure, Insulated is shock immune, Mute cannot speak, Unintelligible garbles speech, Hulk ignores stuns…
    ///  • on_life effects: Cough (5 %: drops what it holds and coughs), Epilepsy (1 %: a 20 s seizure), Tourette's
    ///    (10 %: stunned 20 s, twitching or blurting out), Radioactivity (radiation_pulse 20 on itself and around),
    ///    Nervousness (10 %: stutters).
    /// The tourette outbursts are mild curses here; the speech filters written for English words (Swedish, Chav, Elvis,
    /// Smile, Stoner) do nothing to Russian text and are left out. Medicines: mutadone, potassium iodide, pentetic acid.
    /// </summary>
    public partial class StationSim
    {
        public const float RadLossPerTick = 0.5f, RadMobSafe = 500f, RadToxCoefficient = 0.05f, RadMobHairloss = 800f, RadMobMutate = 1250f, RadMobVomit = 2000f, RadMobKnockdown = 2000f;
        public const float RadMobCoefficient = 0.2f;
        static readonly string[] TouretteWords = { "ЧЁРТ!", "ПРОКЛЯТЬЕ!", "ЧТОБ ТЕБЯ!", "ТЫСЯЧА ЧЕРТЕЙ!", "ГРОМ И МОЛНИЯ!" };
        float mutationTimer;
        System.Random mutRng;

        /// <summary>The traits a carbon's active mutations add (TRAIT_X without the prefix).</summary>
        public static bool MutationTrait(CrewMember c, string trait)
        {
            if (c == null || c.Dna == null) return false;
            string full = "TRAIT_" + trait;
            foreach (string t in c.Dna.Active)
            {
                MutationDef m = Mutation(t);
                if (m != null && m.traits != null && System.Array.IndexOf(m.traits, full) >= 0) return true;
            }
            return false;
        }

        /// <summary>rad_act on a mob: the rads that reach it (RAD_MOB_COEFFICIENT).</summary>
        public void Irradiate(CrewMember c, float intensity)
        {
            if (c == null || c.Dead || c.IsSilicon) return;
            c.Radiation += intensity * RadMobCoefficient;
        }

        void TickMutationsAndRadiation(float dt)
        {
            mutationTimer += dt;
            if (mutationTimer < 2f) return;
            mutationTimer -= 2f;
            if (mutRng == null) mutRng = new System.Random(Seed ^ 0x5A5A);
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon || c.Cryo) continue;
                if (c.Radiation > 0f) RadiationLife(c);
                if (c.Dna == null || c.Dna.Active.Count == 0) continue;
                foreach (string t in new List<string>(c.Dna.Active)) MutationLife(c, t);
            }
        }

        void RadiationLife(CrewMember c)
        {
            c.Radiation -= Mathf.Min(c.Radiation, RadLossPerTick);
            float r = c.Radiation;
            if (r > RadMobSafe) c.Tox += Mathf.Log(r - RadMobSafe) * RadToxCoefficient;
            if (r > RadMobKnockdown && mutRng.NextDouble() < 0.01) { c.Knockdown = Mathf.Max(c.Knockdown, 0.3f); Notice(c.FirstName + " без сил падает.", c); }
            if (r > RadMobVomit && mutRng.NextDouble() < 0.01) Vomit(c);
            if (r > RadMobMutate && mutRng.NextDouble() < 0.01)
            {
                Notice(c.IsPlayer ? "Вы мутируете!" : c.FirstName + " судорожно хватает ртом воздух.", c);
                RandomMutation(c, false);
            }
            if (r > RadMobHairloss && c.Profile != null && c.Profile.hair != "bald" && mutRng.NextDouble() < 0.15)
            {
                c.Profile.hair = "bald";
                c.Profile.facial = "";
                Notice(c.IsPlayer ? "Ваши волосы выпадают клочьями..." : "У " + c.FirstName + " выпадают волосы.", c);
            }
        }

        /// <summary>easy_randmut: a random mutation of that quality (negative and minor negative here) is added on top
        /// of the DNA blocks (MUT_EXTRA).</summary>
        public string RandomMutation(CrewMember c, bool positive)
        {
            DnaState d = Dna(c);
            if (d == null) return null;
            List<MutationDef> pool = Mutations.FindAll(m => !m.locked && (positive ? m.quality == "POSITIVE" : m.quality == "NEGATIVE" || m.quality == "MINOR_NEGATIVE") && !d.Active.Contains(m.type));
            if (pool.Count == 0) return null;
            MutationDef pick = pool[mutRng != null ? mutRng.Next(pool.Count) : 0];
            d.Active.Add(pick.type);
            if (!string.IsNullOrEmpty(pick.gain)) Notice(pick.gain, c);
            return pick.type;
        }

        void MutationLife(CrewMember c, string t)
        {
            bool conscious = !c.Lying && !c.Critical;
            switch (t.Substring(t.LastIndexOf('/') + 1))
            {
                case "cough":
                    if (conscious && mutRng.NextDouble() < 0.05)
                    {
                        for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) Drop(c, c.Hands[h]);
                        Notice(c.FirstName + " кашляет.", c);
                    }
                    break;
                case "epilepsy":
                    if (conscious && mutRng.NextDouble() < 0.01)
                    {
                        Notice(c.IsPlayer ? "У вас начался припадок!" : c.FirstName + " падает в припадке!", c);
                        c.Knockdown = Mathf.Max(c.Knockdown, 20f);   // Unconscious(200)
                    }
                    break;
                case "tourettes":
                    if (conscious && c.Stun <= 0f && mutRng.NextDouble() < 0.1)
                    {
                        c.Stun = Mathf.Max(c.Stun, 20f);   // Stun(200)
                        if (mutRng.Next(3) == 0) Notice(c.FirstName + " дёргается.", c);
                        else Say(c, TouretteWords[mutRng.Next(TouretteWords.Length)]);
                    }
                    break;
                case "radioactive":
                    // radiation_pulse(owner, 20): the owner's tile and, weaker by the square of the distance, around it
                    foreach (CrewMember o in Crew)
                    {
                        if (o.Dead || o.IsSilicon || o.Cryo) continue;
                        float d = (o.Position - c.Position).magnitude;
                        if (d > 6f) continue;
                        Irradiate(o, d < 1f ? 20f : 20f / (d * d));
                    }
                    break;
                case "nervousness":
                    if (mutRng.NextDouble() < 0.1) c.Stutter = Mathf.Max(c.Stutter, 10f);
                    break;
            }
        }

        /// <summary>on_mob_life of the genetic and anti-radiation medicines: mutadone (remove_all_mutations: every
        /// mutation goes, its block back to a broken sequence), potassium iodide (−8 rads), pentetic acid
        /// (−(rads − 500)/50 rads, purges 2 u of every other reagent).</summary>
        void GeneticReagentLife(CrewMember c, string id)
        {
            switch (id)
            {
                case "/datum/reagent/medicine/mutadone":
                    if (c.Dna != null && c.Dna.Active.Count > 0)
                    {
                        foreach (string t in new List<string>(c.Dna.Active))
                        {
                            MutationDef m = Mutation(t);
                            if (c.Dna.Genes.ContainsKey(t) && m != null) c.Dna.Genes[t] = ChippedSequence(m);
                            if (m != null && !string.IsNullOrEmpty(m.lose)) Notice(m.lose, c);
                        }
                        c.Dna.Active.Clear();
                    }
                    break;
                case "/datum/reagent/medicine/potass_iodide":
                    c.Radiation -= Mathf.Min(c.Radiation, 8f);
                    break;
                case "/datum/reagent/medicine/pen_acid":
                    c.Radiation -= Mathf.Max(c.Radiation - RadMobSafe, 0f) / 50f;
                    foreach (ReagentAmount a in c.Chem.List.ToArray()) if (a.id != id) c.Chem.Remove(a.id, 2f);
                    break;
            }
        }

        /// <summary>Speech through the mutations: Mute says nothing, Unintelligible scrambles the words' letters,
        /// a stutter repeats first letters.</summary>
        public string MutationSpeech(CrewMember c, string text)
        {
            if (c == null || c.Dna == null) return text;
            if (MutationTrait(c, "UNINTELLIGIBLE_SPEECH"))
            {
                string[] words = text.Split(' ');
                for (int i = 0; i < words.Length; i++)
                {
                    char[] w = words[i].ToCharArray();
                    for (int k = w.Length - 1; k > 0; k--) { int j = (mutRng ?? rng).Next(k + 1); char x = w[k]; w[k] = w[j]; w[j] = x; }
                    words[i] = new string(w);
                }
                text = string.Join(" ", words);
            }
            if (c.Stutter > 0f)
            {
                string[] words = text.Split(' ');
                for (int i = 0; i < words.Length; i++)
                    if (words[i].Length > 1 && char.IsLetter(words[i][0]) && (mutRng ?? rng).NextDouble() < 0.4) words[i] = words[i][0] + "-" + words[i];
                text = string.Join(" ", words);
            }
            return text;
        }
    }
}
