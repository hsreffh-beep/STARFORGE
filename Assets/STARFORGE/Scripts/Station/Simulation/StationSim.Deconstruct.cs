using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class DeconDrop { public string type; public int amount = 1; }
    [Serializable] public class DeconDef { public string type, tool; public float seconds = 2f; public DeconDrop[] drops = new DeconDrop[0]; public bool unanchor; }
    [Serializable] public class DeconFile { public DeconDef[] objects = new DeconDef[0]; }

    /// <summary>
    /// BM deconstruction of everything else on the map (Data/deconstruct.json from Tools/import_deconstruct.py): each
    /// structure or simple machine with the tool its BM tool proc uses (wrench_act, screwdriver_act, crowbar_act,
    /// welder_act, wirecutter_act), the use_tool delay, and what its deconstruct() leaves (buildstacktype × amount,
    /// material_drop, the electronics and cable of an alarm, a poster rolled up...). A welder must be lit. What was inside
    /// (a crate, a cabinet) falls out.
    /// </summary>
    public partial class StationSim
    {
        static Dictionary<string, DeconDef> decon;

        public static DeconDef DeconOf(string type)
        {
            if (decon == null)
            {
                decon = new Dictionary<string, DeconDef>();
                TextAsset t = Resources.Load<TextAsset>("Data/deconstruct");
                if (t != null) foreach (DeconDef d in JsonUtility.FromJson<DeconFile>(t.text).objects) decon[d.type] = d;
            }
            DeconDef r;
            return type != null && decon.TryGetValue(type, out r) ? r : null;
        }

        public static int DeconstructableTypes { get { DeconOf(""); int n = 0; foreach (DeconDef d in decon.Values) if (!string.IsNullOrEmpty(d.tool)) n++; return n; } }

        static string ToolVerb(string tool)
        {
            switch (tool)
            {
                case "wrench": return "Откручиваете";
                case "screwdriver": return "Вывинчиваете";
                case "crowbar": return "Вскрываете ломом";
                case "welder": return "Разрезаете сваркой";
                case "wirecutter": return "Срезаете кусачками";
                default: return "Разбираете";
            }
        }

        static string ToolSound(string tool)
        {
            switch (tool)
            {
                case "wrench": return "ratchet";
                case "screwdriver": return "screwdriver";
                case "crowbar": return "crowbar";
                case "welder": return "welder";
                case "wirecutter": return "wirecut";
                default: return "ratchet";
            }
        }

        /// <summary>The BM deconstruct step for object k with the held tool, or null.</summary>
        BuildStep PlanDeconstruct(CrewMember c, int k, ItemEntity h)
        {
            if (k < 0 || k >= Map.File.objects.Length || Map.Removed[k] || h == null) return null;
            StationObject o = Map.File.objects[k];
            DeconDef d = DeconOf(o.type);
            if (d == null || string.IsNullOrEmpty(d.tool) || h.Def.tool != d.tool) return null;
            if (d.tool == "welder" && !h.On) return Step("Зажгите сварку", 0f, () => "Сварка не зажжена.");
            string title = ObjectTitle(k);
            Int2 cell = new Int2(o.x, o.y);
            return Step(ToolVerb(d.tool) + " " + title.ToLower(), d.seconds, () =>
            {
                if (Map.Removed[k]) return null;
                Machine m = MachineOfObject(k);
                if (m != null)
                {
                    // a crate, a cabinet, a vendor: what it held falls out first
                    if (m.Contents != null)
                        foreach (ItemEntity e in new List<ItemEntity>(m.Contents)) { e.Container = null; e.Pos = new Vector2(cell.x + 0.5f, cell.y + 0.4f); Items.Add(e); AddToCell(e); }
                    if (m.Contents != null) m.Contents.Clear();
                    AdminDeleteMachine(m);
                }
                else
                {
                    Map.RemoveObject(k);
                    if (ObjectsChanged != null) ObjectsChanged(cell);
                }
                foreach (DeconDrop dr in d.drops)
                {
                    ItemDef def = Content.Item(dr.type) ?? Content.ItemLike(dr.type);
                    if (def == null) continue;
                    ItemEntity e = SpawnItem(def, new Vector2(cell.x + 0.5f + Random01 * 0.3f - 0.15f, cell.y + 0.4f), true);
                    if (e != null && dr.amount > 1) e.Amount = dr.amount;
                }
                Sfx(ToolSound(d.tool), new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                Atmos.ActivateAround(Map.Index(cell.x, cell.y));
                return title + ": разобрано.";
            });
        }
    }
}
