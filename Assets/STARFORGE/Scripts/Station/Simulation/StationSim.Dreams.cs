using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [System.Serializable]
    public class DreamFile { public string[] strings = new string[0], adjectives = new string[0], verbs = new string[0], ingVerbs = new string[0], adverbs = new string[0]; }

    /// <summary>
    /// BM sleep and dreams (datums/status_effects/debuffs.dm sleeping, modules/flufftext/Dreaming.dm):
    ///  • the sleeping status (reagents' AdjustSleeping, in deciseconds) keeps one down and unable to act; every second
    ///    (tick_interval 10) a sleeper above 75 % health heals 0.005 brute and burn (more in a bed or under a bedsheet),
    ///    half that toxin, the same stamina; 2.2 % a second they snore;
    ///  • 2 % a second a sleeper not already dreaming dreams: "Вижу", a subject from dreamstrings (with an adjective half the
    ///    time), then either an -ing verb (with an adverb 35 % of the time) or "будет ..." and a verb; 75 % of the time an
    ///    object follows. The fragments come one by one 1–3 s apart while they sleep;
    ///  • 5 % of dreams (or more for the miserable) are nightmares — unless the sleeper lies under bedsheets and their
    ///    sanity beats 40 / sheets: one terrible fragment and a shake.
    /// BM bedsheets' own dream nouns are English and are not used.
    /// </summary>
    public partial class StationSim
    {
        static DreamFile dreamData;
        public static DreamFile Dreams
        {
            get
            {
                if (dreamData == null) { TextAsset t = Resources.Load<TextAsset>("Data/dreams"); dreamData = t != null ? JsonUtility.FromJson<DreamFile>(t.text) : new DreamFile(); }
                return dreamData;
            }
        }

        class DreamRun { public CrewMember Who; public readonly Queue<string> Parts = new Queue<string>(); public float Next; }
        readonly List<DreamRun> dreams = new List<DreamRun>();
        float sleepTimer;
        public string LastDream;   // the last fragment shown (the editor tests)

        string PickWord(string[] l) { return l == null || l.Length == 0 ? "" : l[rng.Next(l.Length)]; }

        string DreamNoun()
        {
            string s = PickWord(Dreams.strings);
            if (Prob(50f)) s = s.Replace("%ADJECTIVE%", PickWord(Dreams.adjectives));
            else s = s.Replace("%ADJECTIVE% ", "");
            return s.Replace("%A% ", "").Replace("%ADJECTIVE%", "").Trim();
        }

        int SheetsOn(CrewMember c)
        {
            int n = 0;
            List<ItemEntity> l = ItemsAt(c.Cell);
            if (l != null) foreach (ItemEntity e in l) if (IsBedsheet(e.Def)) n++;
            return n;
        }

        /// <summary>carbon/dream().</summary>
        public void Dream(CrewMember c)
        {
            if (dreams.Exists(d => d.Who == c)) return;
            float sanity = c.Mood * 1.5f;   // mood 0–100 here, BM sanity around 100
            if ((Prob(sanity - 100f) && sanity < 60f) || Prob(5f))
            {
                int safe = SheetsOn(c);
                if (safe > 0 && sanity > 40f / safe) return;
                string bad = DreamNoun();
                LastDream = "Тебе приснился ужасный кошмар о " + bad + "...";
                if (c.IsPlayer) Notice(LastDream);
                Notice(c.FirstName + " трясётся во сне.", c);
                return;
            }
            DreamRun r = new DreamRun { Who = c, Next = Elapsed };
            r.Parts.Enqueue("Вижу");
            r.Parts.Enqueue(DreamNoun());
            string verb = Prob(50f) ? (Prob(35f) ? PickWord(Dreams.adverbs) + " " : "") + PickWord(Dreams.ingVerbs) : "будет ... " + PickWord(Dreams.verbs);
            r.Parts.Enqueue(verb);
            if (!Prob(25f)) r.Parts.Enqueue(DreamNoun());
            dreams.Add(r);
        }

        readonly Dictionary<CrewMember, Dictionary<string, int>> reagentCycles = new Dictionary<CrewMember, Dictionary<string, int>>();

        /// <summary>current_cycle of a reagent in someone's blood (counts Life ticks while it stays in).</summary>
        int ReagentCycle(CrewMember c, string id)
        {
            Dictionary<string, int> d;
            if (!reagentCycles.TryGetValue(c, out d)) { d = new Dictionary<string, int>(); reagentCycles[c] = d; }
            int n;
            d.TryGetValue(id, out n);
            d[id] = ++n;
            return n;
        }

        /// <summary>The sleeping drugs' on_mob_life by current_cycle: chloral hydrate (Sleeping(40) from cycle 10),
        /// the brobot's fake beer (Sleeping(40), toxin after cycle 50), a morphine overdose (Sleeping(100) from cycle 96).</summary>
        void SleepReagentLife(CrewMember c, string id, float amount, float od)
        {
            switch (id)
            {
                case "/datum/reagent/toxin/chloralhydrate":
                    if (ReagentCycle(c, id) >= 10) c.Sleeping = Mathf.Max(c.Sleeping, 4f);
                    else c.StaminaLoss = Mathf.Min(120f, c.StaminaLoss + 1f);   // drowsyness += 2
                    break;
                case "/datum/reagent/toxin/fakebeer":
                    int fc = ReagentCycle(c, id);
                    c.Sleeping = Mathf.Max(c.Sleeping, 4f);
                    if (fc > 50) c.Tox += (fc - 50) * 0.5f;
                    break;
                case "/datum/reagent/medicine/morphine":
                    if (od > 0f && amount >= od && ReagentCycle(c, id) >= 96) c.Sleeping = Mathf.Max(c.Sleeping, 10f);
                    break;
            }
        }

        /// <summary>Cycles reset once the reagent is gone.</summary>
        void ForgetReagentCycles(CrewMember c)
        {
            Dictionary<string, int> d;
            if (!reagentCycles.TryGetValue(c, out d)) return;
            foreach (string id in new List<string>(d.Keys)) if (c.Chem == null || c.Chem.Amount(id) <= 0f) d.Remove(id);
        }

        void TickSleep(float dt)
        {
            // dream_sequence: a fragment, then the next 1–3 s later, while still asleep
            for (int i = dreams.Count - 1; i >= 0; i--)
            {
                DreamRun r = dreams[i];
                if (r.Who.Sleeping <= 0f || r.Who.Dead || r.Who.Critical) { dreams.RemoveAt(i); continue; }
                if (Elapsed < r.Next) continue;
                LastDream = "... " + r.Parts.Dequeue() + " ...";
                if (r.Who.IsPlayer) Notice(LastDream);
                r.Next = Elapsed + 1f + Random01 * 2f;
                if (r.Parts.Count == 0) dreams.RemoveAt(i);
            }
            sleepTimer += dt;
            if (sleepTimer < 1f) return;
            float step = sleepTimer;
            sleepTimer = 0f;
            foreach (CrewMember c in Crew)
            {
                ForgetReagentCycles(c);
                if (c.Sleeping <= 0f) continue;
                c.Sleeping = Mathf.Max(0f, c.Sleeping - step);
                if (c.Dead || c.IsSilicon) { c.Sleeping = 0f; continue; }
                // sleeping/tick: healing by where they lie
                float heal = 0.005f;
                bool bed = false, soft = false;
                foreach (int k in Map.ObjectsAt(c.Cell.x, c.Cell.y))
                {
                    if (Map.Removed[k]) continue;
                    string kind = Map.File.objects[k].kind;
                    if (kind == "bed") bed = true; else if (kind == "table" || kind == "seat") soft = true;
                }
                if (bed) heal += 0.005f; else if (soft) heal += 0.0025f;
                if (SheetsOn(c) > 0) heal += 0.005f;
                if (c.Health > 75f)
                {
                    c.Brute = Mathf.Max(0f, c.Brute - heal);
                    c.Burn = Mathf.Max(0f, c.Burn - heal);
                    c.Tox = Mathf.Max(0f, c.Tox - heal * 0.5f);
                }
                c.StaminaLoss = Mathf.Max(0f, c.StaminaLoss - heal);
                if (!dreams.Exists(d => d.Who == c) && Prob(2f)) Dream(c);
                if (Prob(2.2f) && !c.Critical) Emote(c, "храпит.");
            }
        }
    }
}
