using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class ReagentEffect { public string s; public float v; }
    [Serializable] public class ReagentAmount { public string id; public float amount; }

    /// <summary>A BM reagent (Tools/import_reagents.py): metabolism per life tick, overdose, booze, effects parsed from on_mob_life.</summary>
    [Serializable]
    public class ReagentDef
    {
        public string id, name, desc, color, state, taste;
        public float metab = 0.2f, od, addict, booze, nutri;
        public ReagentEffect[] effects = new ReagentEffect[0], odEffects = new ReagentEffect[0];
        [NonSerialized] public Color Tint;
    }

    /// <summary>A BM chemical_reaction: required reagents (and catalysts) make the results, some only hot or cold.</summary>
    [Serializable]
    public class ReactionDef
    {
        public string id, msg;
        public ReagentAmount[] results = new ReagentAmount[0], required = new ReagentAmount[0], catalysts = new ReagentAmount[0];
        public float temp;
        public bool cold;
        /// <summary>BM on_reaction: explosion, flash, smoke, bang, fire, cold, emp, push, pull, foam ("" none).</summary>
        public string effect;
        public bool stabilizable;
        public float strengthdiv = 10f, modifier;
    }

    [Serializable] class ReagentFile { public ReagentDef[] reagents = new ReagentDef[0]; public ReactionDef[] reactions = new ReactionDef[0]; }

    /// <summary>The chemistry database: reagents by type path and the reactions that use each reagent.</summary>
    public static class Chem
    {
        public const string Water = "/datum/reagent/water", Fuel = "/datum/reagent/fuel", Blood = "/datum/reagent/blood";
        public static readonly string[] Dispensable = {
            "/datum/reagent/hydrogen", "/datum/reagent/lithium", "/datum/reagent/carbon", "/datum/reagent/nitrogen", "/datum/reagent/oxygen",
            "/datum/reagent/fluorine", "/datum/reagent/sodium", "/datum/reagent/aluminium", "/datum/reagent/silicon", "/datum/reagent/phosphorus",
            "/datum/reagent/sulfur", "/datum/reagent/chlorine", "/datum/reagent/potassium", "/datum/reagent/iron", "/datum/reagent/copper",
            "/datum/reagent/mercury", "/datum/reagent/radium", Water, "/datum/reagent/consumable/ethanol", "/datum/reagent/consumable/sugar",
            "/datum/reagent/toxin/acid", Fuel, "/datum/reagent/silver", "/datum/reagent/iodine", "/datum/reagent/bromine", "/datum/reagent/stable_plasma" };

        static Dictionary<string, ReagentDef> byId;
        static Dictionary<string, List<ReactionDef>> byIngredient;
        public static readonly List<ReactionDef> Reactions = new List<ReactionDef>();

        static void Load()
        {
            if (byId != null) return;
            byId = new Dictionary<string, ReagentDef>();
            byIngredient = new Dictionary<string, List<ReactionDef>>();
            TextAsset t = Resources.Load<TextAsset>("Data/reagents");
            if (t == null) return;
            ReagentFile f = JsonUtility.FromJson<ReagentFile>(t.text);
            foreach (ReagentDef r in f.reagents)
            {
                Color c;
                r.Tint = ColorUtility.TryParseHtmlString(r.color, out c) ? c : Color.gray;
                byId[r.id] = r;
            }
            foreach (ReactionDef x in f.reactions)
            {
                Reactions.Add(x);
                foreach (ReagentAmount a in x.required)
                {
                    List<ReactionDef> l;
                    if (!byIngredient.TryGetValue(a.id, out l)) { l = new List<ReactionDef>(); byIngredient[a.id] = l; }
                    l.Add(x);
                }
            }
        }

        public static ReagentDef Get(string id)
        {
            Load();
            ReagentDef r;
            return id != null && byId.TryGetValue(id, out r) ? r : null;
        }

        public static int Count { get { Load(); return byId.Count; } }

        /// <summary>A reaction the data lacks (BM modular code the importer does not read), added at run time.</summary>
        public static void AddReaction(ReactionDef x)
        {
            Load();
            if (Reactions.Exists(r => r.id == x.id)) return;
            Reactions.Add(x);
            foreach (ReagentAmount a in x.required)
            {
                List<ReactionDef> l;
                if (!byIngredient.TryGetValue(a.id, out l)) { l = new List<ReactionDef>(); byIngredient[a.id] = l; }
                l.Add(x);
            }
        }

        public static List<ReactionDef> ReactionsWith(string id)
        {
            Load();
            List<ReactionDef> l;
            return byIngredient.TryGetValue(id, out l) ? l : null;
        }

        public static ReagentDef Find(string q)
        {
            Load();
            if (string.IsNullOrEmpty(q)) return null;
            ReagentDef r = Get(q);
            if (r != null) return r;
            string l = q.ToLowerInvariant();
            foreach (ReagentDef d in byId.Values) if (d.name.ToLowerInvariant() == l || d.id.EndsWith("/" + l)) return d;
            foreach (ReagentDef d in byId.Values) if (d.name.ToLowerInvariant().StartsWith(l)) return d;
            return null;
        }
    }

    /// <summary>
    /// BM /datum/reagents: what a container (or a bloodstream) holds, up to its volume, at a temperature. Adding
    /// reagents runs handle_reactions: every reaction whose ingredients (and catalysts, and temperature) are there
    /// takes as many multiples as the scarcest ingredient allows and turns them into its results.
    /// </summary>
    public class ReagentHolder
    {
        public readonly List<ReagentAmount> List = new List<ReagentAmount>();
        public float Volume, Temperature = AtmosGrid.T20C;
        [NonSerialized] public string LastReaction;
        [NonSerialized] public bool NoReact;   // BM NO_REACT (the plumbing reaction chamber while it fills)
        public string BloodType;   // BM blood reagent data["blood_type"]: the donor's group (null: none recorded)

        public ReagentHolder(float volume) { Volume = volume; }

        public float Total { get { float s = 0f; foreach (ReagentAmount a in List) s += a.amount; return s; } }
        public float Free { get { return Mathf.Max(0f, Volume - Total); } }

        public float Amount(string id)
        {
            foreach (ReagentAmount a in List) if (a.id == id) return a.amount;
            return 0f;
        }

        /// <summary>Adds up to the free volume; returns how much went in. Reactions follow.</summary>
        public float Add(string id, float amount, float temperature)
        {
            if (string.IsNullOrEmpty(id) || amount <= 0f) return 0f;
            float add = Mathf.Min(amount, Free);
            if (add <= 0f) return 0f;
            float before = Total;
            Temperature = before + add > 0f ? (Temperature * before + temperature * add) / (before + add) : temperature;
            ReagentAmount a = List.Find(x => x.id == id);
            if (a == null) List.Add(new ReagentAmount { id = id, amount = add });
            else a.amount += add;
            HandleReactions();
            return add;
        }

        /// <summary>BM remove_any: takes the amount from all reagents in proportion.</summary>
        public float RemoveAny(float amount)
        {
            float total = Total;
            if (total <= 0f || amount <= 0f) return 0f;
            float part = Mathf.Min(1f, amount / total), removed = 0f;
            foreach (ReagentAmount a in List.ToArray()) removed += Remove(a.id, a.amount * part);
            return removed;
        }

        public float Remove(string id, float amount)
        {
            ReagentAmount a = List.Find(x => x.id == id);
            if (a == null || amount <= 0f) return 0f;
            float r = Mathf.Min(a.amount, amount);
            a.amount -= r;
            if (a.amount <= 0.0001f) List.Remove(a);
            return r;
        }

        public void Clear() { List.Clear(); }

        /// <summary>BM trans_to: an amount split by composition goes into another holder (and reacts there).</summary>
        public float TransferTo(ReagentHolder target, float amount)
        {
            float total = Total;
            if (target == null || total <= 0f || amount <= 0f) return 0f;
            amount = Mathf.Min(amount, total, target.Free);
            if (amount <= 0f) return 0f;
            float part = amount / total, moved = 0f;
            // BM: the blood keeps its data; mixed into blood that is already there, the first donor's data stays
            if (BloodType != null && Amount(Starforge.Chem.Blood) > 0f && (target.BloodType == null || target.Amount(Starforge.Chem.Blood) <= 0f)) target.BloodType = BloodType;
            foreach (ReagentAmount a in List.ToArray())
            {
                float take = a.amount * part;
                Remove(a.id, take);
                ReagentAmount have = target.List.Find(x => x.id == a.id);
                if (have != null) have.amount += take; else target.List.Add(new ReagentAmount { id = a.id, amount = take });
                moved += take;
            }
            target.Temperature = (target.Temperature + Temperature) * 0.5f;
            target.HandleReactions();
            return moved;
        }

        /// <summary>Keep the composition, scale to a new total (0 empties).</summary>
        public void SetTotal(float total)
        {
            float t = Total;
            if (total <= 0f || t <= 0f) { if (total <= 0f) List.Clear(); return; }
            float k = Mathf.Min(total, Volume) / t;
            foreach (ReagentAmount a in List) a.amount *= k;
        }

        /// <summary>BM handle_reactions: repeat until nothing more reacts.</summary>
        /// <summary>A reaction with a BM on_reaction effect happened in this holder (the simulation finds where and acts).</summary>
        public static System.Action<ReagentHolder, ReactionDef, float> ReactionEffect;

        public void HandleReactions()
        {
            if (NoReact) return;
            for (int pass = 0; pass < 12; pass++)
            {
                ReactionDef done = null;
                foreach (ReagentAmount a in List.ToArray())
                {
                    List<ReactionDef> rs = Chem.ReactionsWith(a.id);
                    if (rs == null) continue;
                    foreach (ReactionDef r in rs)
                    {
                        bool fx = !string.IsNullOrEmpty(r.effect);
                        if (r.results.Length == 0 && !fx) continue;
                        if (fx && r.stabilizable && Amount("/datum/reagent/stabilizing_agent") > 0f && r.results.Length == 0) continue;
                        if (r.temp > 0f && (r.cold ? Temperature > r.temp : Temperature < r.temp)) continue;
                        float mult = float.MaxValue;
                        foreach (ReagentAmount need in r.required) mult = Mathf.Min(mult, Amount(need.id) / need.amount);
                        foreach (ReagentAmount cat in r.catalysts) if (Amount(cat.id) < cat.amount) mult = 0f;
                        if (mult < 0.01f || mult == float.MaxValue) continue;
                        foreach (ReagentAmount need in r.required) Remove(need.id, need.amount * mult);
                        foreach (ReagentAmount res in r.results)
                        {
                            ReagentAmount have = List.Find(x => x.id == res.id);
                            if (have != null) have.amount += res.amount * mult; else List.Add(new ReagentAmount { id = res.id, amount = res.amount * mult });
                        }
                        done = r;
                        // the powders made with a stabilizing agent wait for heat; otherwise the effect goes off now
                        if (fx && !(r.stabilizable && Amount("/datum/reagent/stabilizing_agent") > 0f) && ReactionEffect != null)
                        {
                            ReactionEffect(this, r, mult);
                            if (r.effect == "explosion" || r.effect == "flash" || r.effect == "smoke" || r.effect == "bang")
                                foreach (ReagentAmount res in r.results) Remove(res.id, res.amount * mult);   // used up in the blast
                            if (r.effect == "explosion") List.Clear();   // BM: holder.clear_reagents()
                        }
                        break;
                    }
                    if (done != null) break;
                }
                if (done == null) return;
                LastReaction = string.IsNullOrEmpty(done.msg) ? "Смесь реагирует." : done.msg;
            }
        }

        /// <summary>Main reagent's name, or "смесь".</summary>
        public string Describe()
        {
            if (List.Count == 0) return "";
            if (List.Count == 1) { ReagentDef d = Chem.Get(List[0].id); return d != null ? d.name : "?"; }
            ReagentAmount top = List[0];
            foreach (ReagentAmount a in List) if (a.amount > top.amount) top = a;
            ReagentDef td = Chem.Get(top.id);
            return "смесь (" + (td != null ? td.name : "?") + "…)";
        }

        public string Detail()
        {
            List<string> parts = new List<string>();
            foreach (ReagentAmount a in List)
            {
                ReagentDef d = Chem.Get(a.id);
                parts.Add((d != null ? d.name : a.id.Substring(a.id.LastIndexOf('/') + 1)) + " " + a.amount.ToString("0.#"));
            }
            return string.Join(", ", parts.ToArray());
        }

        public Color Color()
        {
            float t = Total;
            if (t <= 0f) return new Color(0, 0, 0, 0);
            Color c = new Color(0, 0, 0, 0);
            foreach (ReagentAmount a in List) { ReagentDef d = Chem.Get(a.id); if (d != null) c += d.Tint * (a.amount / t); }
            c.a = 1f;
            return c;
        }
    }
}
