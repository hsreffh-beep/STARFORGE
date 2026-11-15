using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class ExportDef { public string type, unit, material; public float cost, k; public string[] types = new string[0], exclude = new string[0]; public bool subtypes = true, stack; }
    [Serializable] public class ExportFile { public ExportDef[] exports = new ExportDef[0]; }

    /// <summary>
    /// Cargo exports of BM (modules/cargo/exports.dm, exports/*.dm → Tools/import_exports.py → Data/exports.json). When the
    /// supply shuttle leaves for CentCom everything left aboard is sold, innermost things first: each thing goes to the
    /// first export it applies to (its type, not excluded; a material export only for its material); the price is the
    /// export's elastic curve: cost / k × (1 − e^(−k × amount)), amount = the stack's sheets (ore × 0.8); a sale drops
    /// the export's cost by e^(−k × amount), and every second it climbs back by e^(k / 30) up to where it started. Things
    /// nothing buys are lost all the same. The report names what was sold and for how much.
    /// </summary>
    public partial class StationSim
    {
        static ExportFile exportData;
        float[] exportCost;
        float exportTimer;
        public string LastExportReport = "";

        public static ExportFile ExportData
        {
            get
            {
                if (exportData == null) { TextAsset t = Resources.Load<TextAsset>("Data/exports"); exportData = t != null ? JsonUtility.FromJson<ExportFile>(t.text) : new ExportFile(); }
                return exportData;
            }
        }

        float[] ExportCosts
        {
            get
            {
                if (exportCost == null || exportCost.Length != ExportData.exports.Length)
                {
                    exportCost = new float[ExportData.exports.Length];
                    for (int i = 0; i < exportCost.Length; i++) exportCost[i] = ExportData.exports[i].cost;
                }
                return exportCost;
            }
        }

        static bool TypeIn(string t, string[] list, bool subtypes)
        {
            foreach (string x in list) if (t == x || (subtypes && t.StartsWith(x + "/"))) return true;
            return false;
        }

        static string MaterialOf(ItemDef d)
        {
            if (!string.IsNullOrEmpty(d.material)) return d.material == "metal" ? "iron" : d.material;
            if (d.type.StartsWith("/obj/item/stack/ore/")) return d.type.Substring("/obj/item/stack/ore/".Length).Split('/')[0];
            return "";
        }

        /// <summary>get_amount: a stack's count (an ore counts 0.8 a piece), else one.</summary>
        static float ExportAmount(ExportDef x, ItemEntity e)
        {
            if (!x.stack) return 1f;
            float n = Mathf.Max(1, e.Amount);
            if (!string.IsNullOrEmpty(x.material) && e.Def.type.StartsWith("/obj/item/stack/ore")) n = Mathf.Round(n * 0.8f);
            return n;
        }

        /// <summary>The export a thing goes to (-1: nothing buys it).</summary>
        int ExportFor(ItemEntity e)
        {
            ExportDef[] xs = ExportData.exports;
            for (int i = 0; i < xs.Length; i++)
            {
                ExportDef x = xs[i];
                if (!TypeIn(e.Def.type, x.types, x.subtypes) || TypeIn(e.Def.type, x.exclude, true)) continue;
                if (!string.IsNullOrEmpty(x.material) && MaterialOf(e.Def) != x.material) continue;
                if (ExportPrice(i, e) <= 0) continue;
                return i;
            }
            return -1;
        }

        /// <summary>get_cost with elasticity.</summary>
        public int ExportPrice(int i, ItemEntity e)
        {
            ExportDef x = ExportData.exports[i];
            float amount = ExportAmount(x, e), cost = ExportCosts[i];
            if (x.k <= 0f) return Mathf.RoundToInt(cost * amount);
            return Mathf.FloorToInt(cost / x.k * (1f - Mathf.Exp(-x.k * amount)));
        }

        /// <summary>export_item_and_contents for everything aboard: returns the credits.</summary>
        public int SellExports(List<ItemEntity> goods, out int sold)
        {
            sold = 0;
            int total = 0;
            Dictionary<string, int> byName = new Dictionary<string, int>();
            List<ItemEntity> all = new List<ItemEntity>();
            foreach (ItemEntity e in goods) Collect(e, all);
            all.Reverse();   // innermost first
            foreach (ItemEntity e in all)
            {
                int? cube = SellBountyCube(e);   // a civilian bounty cube: its value (+20 % fresh), 15 % to its maker (StationSim.CivBounties)
                if (cube != null)
                {
                    total += cube.Value; sold++;
                    int hc; byName.TryGetValue("куб награды", out hc); byName["куб награды"] = hc + cube.Value;
                    Items.Remove(e);
                    continue;
                }
                int i = ExportFor(e);
                if (i >= 0)
                {
                    int price = ExportPrice(i, e);
                    ExportDef x = ExportData.exports[i];
                    total += price;
                    sold++;
                    if (x.k > 0f) ExportCosts[i] *= Mathf.Exp(-x.k * ExportAmount(x, e));
                    string n = string.IsNullOrEmpty(x.unit) ? e.Def.name : x.unit;
                    int have; byName.TryGetValue(n, out have); byName[n] = have + price;
                }
                Items.Remove(e);
            }
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, int> kv in byName) lines.Add(kv.Key + ": " + kv.Value + " кр.");
            LastExportReport = lines.Count > 0 ? string.Join(", ", lines.ToArray()) : "";
            return total;
        }

        static void Collect(ItemEntity e, List<ItemEntity> into)
        {
            into.Add(e);
            if (e.Contents != null) foreach (ItemEntity c in e.Contents) Collect(c, into);
        }

        /// <summary>datum/export/process: the prices recover a little every second.</summary>
        void TickExports(float dt)
        {
            exportTimer -= dt;
            if (exportTimer > 0f || exportCost == null) return;
            exportTimer += 1f;
            ExportDef[] xs = ExportData.exports;
            for (int i = 0; i < exportCost.Length && i < xs.Length; i++)
                if (xs[i].k > 0f && exportCost[i] < xs[i].cost) exportCost[i] = Mathf.Min(xs[i].cost, exportCost[i] * Mathf.Exp(xs[i].k / 30f));
        }
    }
}
