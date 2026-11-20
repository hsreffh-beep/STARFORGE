using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM /obj/machinery/chem_dispenser subtype (Tools/import_dispensers.py): what it pours.</summary>
    [Serializable]
    public class DispenserDef
    {
        public string type, name, kind;
        public string[] pour = new string[0], up1 = new string[0], up2 = new string[0], up3 = new string[0], emag = new string[0];
    }

    [Serializable] class DispenserFile { public DispenserDef[] dispensers = new DispenserDef[0]; }

    /// <summary>One line of the recipe book: a reaction and the pours that make it, intermediates first.</summary>
    public class DispenserRecipe
    {
        public ReactionDef Reaction;
        public string Result;
        public float Yield;                                        // units of the result per batch
        public readonly List<ReagentAmount> Steps = new List<ReagentAmount>();
        public float Volume;                                       // what one batch pours
        public float HeatTo;                                       // K the mix (or an intermediate) must reach, 0 none
        public float CoolTo;                                       // K it must stay under, 0 none
        public int Depth;                                          // 0: straight from the dispenser, 1+: intermediates
        public bool Dangerous;                                     // the reaction explodes, burns, smokes...
    }

    /// <summary>
    /// The dispenser's recipe book after BM chem_dispenser (build_game_recipes_cache / get_base_ingredients):
    /// every reaction whose ingredients the dispenser pours, directly or by first making an intermediate from them
    /// (up to three levels), with the order of pours and how much one batch needs.
    /// </summary>
    public static class DispenserBook
    {
        static Dictionary<string, DispenserDef> byType;
        static Dictionary<string, List<ReactionDef>> byResult;
        static readonly Dictionary<string, List<DispenserRecipe>> books = new Dictionary<string, List<DispenserRecipe>>();
        const int MaxDepth = 3;

        static void Load()
        {
            if (byType != null) return;
            byType = new Dictionary<string, DispenserDef>();
            TextAsset t = Resources.Load<TextAsset>("Data/dispensers");
            if (t != null) foreach (DispenserDef d in JsonUtility.FromJson<DispenserFile>(t.text).dispensers) byType[d.type] = d;
            byResult = new Dictionary<string, List<ReactionDef>>();
            Chem.Get(Chem.Water);
            foreach (ReactionDef r in Chem.Reactions)
                foreach (ReagentAmount a in r.results)
                {
                    List<ReactionDef> l;
                    if (!byResult.TryGetValue(a.id, out l)) { l = new List<ReactionDef>(); byResult[a.id] = l; }
                    l.Add(r);
                }
        }

        /// <summary>The def of a dispenser type, or of its nearest parent type.</summary>
        public static DispenserDef Def(string type)
        {
            Load();
            for (string p = type; !string.IsNullOrEmpty(p); p = p.Substring(0, Math.Max(0, p.LastIndexOf('/'))))
            {
                DispenserDef d;
                if (byType.TryGetValue(p, out d)) return d;
            }
            return null;
        }

        /// <summary>What this machine pours now: the base list, the upgrade lists on fully upgraded ones, the emag list when emagged.</summary>
        public static List<string> Pours(Machine m)
        {
            List<string> l = new List<string>();
            DispenserDef d = m != null ? Def(m.Type) : null;
            if (d == null) { l.AddRange(Chem.Dispensable); return l; }
            Add(l, d.pour);
            if (m.Type != null && m.Type.Contains("fullupgrade")) { Add(l, d.up1); Add(l, d.up2); Add(l, d.up3); }
            if (m.Emagged) Add(l, d.emag);
            l.RemoveAll(x => Chem.Get(x) == null);
            return l;
        }

        static void Add(List<string> l, string[] a) { foreach (string s in a) if (!l.Contains(s)) l.Add(s); }

        public static string KindName(Machine m)
        {
            DispenserDef d = m != null ? Def(m.Type) : null;
            if (d == null) return "Химический раздатчик";
            if (d.kind == "soda") return "Раздатчик напитков";
            if (d.kind == "booze") return "Раздатчик спиртного";
            if (d.type.EndsWith("/mutagen")) return "Раздатчик мутагена";
            if (d.type.EndsWith("/mutagensaltpeter")) return "Раздатчик для ботаники";
            if (d.type.EndsWith("/apothecary")) return "Аптечный раздатчик";
            return "Химический раздатчик";
        }

        /// <summary>The recipe book for a set of pours (cached by the set).</summary>
        public static List<DispenserRecipe> For(List<string> pours)
        {
            Load();
            string key = string.Join("|", pours.ToArray());
            List<DispenserRecipe> book;
            if (books.TryGetValue(key, out book)) return book;
            book = new List<DispenserRecipe>();
            HashSet<string> set = new HashSet<string>(pours);
            foreach (ReactionDef r in Chem.Reactions)
            {
                if (r.results.Length == 0 || r.required.Length == 0) continue;
                ReagentDef res = Chem.Get(r.results[0].id);
                if (res == null || set.Contains(res.id)) continue;
                DispenserRecipe rec = new DispenserRecipe { Reaction = r, Result = res.id, Yield = r.results[0].amount };
                HashSet<ReactionDef> path = new HashSet<ReactionDef> { r };
                if (!Expand(r, 1f, set, rec, path, 0)) continue;
                rec.Dangerous = !string.IsNullOrEmpty(r.effect);
                foreach (ReagentAmount s in rec.Steps) rec.Volume += s.amount;
                book.Add(rec);
            }
            // The one with fewest steps per result, then by name.
            Dictionary<string, DispenserRecipe> best = new Dictionary<string, DispenserRecipe>();
            foreach (DispenserRecipe x in book)
            {
                DispenserRecipe o;
                if (!best.TryGetValue(x.Result, out o) || x.Depth < o.Depth || (x.Depth == o.Depth && x.Steps.Count < o.Steps.Count)) best[x.Result] = x;
            }
            book = new List<DispenserRecipe>(best.Values);
            book.Sort((a, b) => string.Compare(Chem.Get(a.Result).name, Chem.Get(b.Result).name, StringComparison.OrdinalIgnoreCase));
            books[key] = book;
            return book;
        }

        /// <summary>Adds the pours for <paramref name="multiples"/> of reaction r: catalysts, intermediates, then the dispenser's own reagents.</summary>
        static bool Expand(ReactionDef r, float multiples, HashSet<string> set, DispenserRecipe rec, HashSet<ReactionDef> path, int depth)
        {
            if (r.temp > 0f)
            {
                if (r.cold) rec.CoolTo = rec.CoolTo <= 0f ? r.temp : Mathf.Min(rec.CoolTo, r.temp);
                else if (r.temp > AtmosGrid.T20C) rec.HeatTo = Mathf.Max(rec.HeatTo, r.temp);
            }
            rec.Depth = Mathf.Max(rec.Depth, depth);
            List<ReagentAmount> own = new List<ReagentAmount>();
            foreach (ReagentAmount c in r.catalysts)
                if (!Need(c.id, c.amount, set, rec, own, path, depth)) return false;
            foreach (ReagentAmount a in r.required)
                if (!Need(a.id, a.amount * multiples, set, rec, own, path, depth)) return false;
            foreach (ReagentAmount a in own) Pour(rec, a.id, a.amount);
            return true;
        }

        static bool Need(string id, float amount, HashSet<string> set, DispenserRecipe rec, List<ReagentAmount> own, HashSet<ReactionDef> path, int depth)
        {
            if (set.Contains(id)) { own.Add(new ReagentAmount { id = id, amount = amount }); return true; }
            if (depth >= MaxDepth) return false;
            List<ReactionDef> makers;
            if (!byResult.TryGetValue(id, out makers)) return false;
            foreach (ReactionDef sub in makers)
            {
                if (path.Contains(sub)) continue;
                float yield = 0f;
                foreach (ReagentAmount x in sub.results) if (x.id == id) yield = x.amount;
                if (yield <= 0f) continue;
                int mark = rec.Steps.Count;
                float heat = rec.HeatTo, cool = rec.CoolTo;
                int d = rec.Depth;
                path.Add(sub);
                bool ok = Expand(sub, amount / yield, set, rec, path, depth + 1);
                path.Remove(sub);
                if (ok) return true;
                rec.Steps.RemoveRange(mark, rec.Steps.Count - mark);
                rec.HeatTo = heat; rec.CoolTo = cool; rec.Depth = d;
            }
            return false;
        }

        static void Pour(DispenserRecipe rec, string id, float amount)
        {
            if (amount <= 0f) return;
            ReagentAmount last = rec.Steps.Count > 0 ? rec.Steps[rec.Steps.Count - 1] : null;
            if (last != null && last.id == id) last.amount += amount;
            else rec.Steps.Add(new ReagentAmount { id = id, amount = amount });
        }

        /// <summary>How many whole batches fit the free volume (at most 20).</summary>
        public static int MaxBatches(DispenserRecipe r, ReagentHolder h)
        {
            if (h == null || r.Volume <= 0f) return 0;
            return Mathf.Clamp(Mathf.FloorToInt(h.Free / r.Volume + 0.001f), 0, 20);
        }

        /// <summary>Pours <paramref name="batches"/> of the recipe into the holder in order; returns the units poured.</summary>
        public static float Dispense(DispenserRecipe r, ReagentHolder h, int batches)
        {
            float poured = 0f;
            foreach (ReagentAmount s in r.Steps) poured += h.Add(s.id, s.amount * batches, AtmosGrid.T20C);
            return poured;
        }
    }
}
