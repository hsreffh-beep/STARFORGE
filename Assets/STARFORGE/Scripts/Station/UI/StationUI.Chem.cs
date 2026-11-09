using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The chem dispenser after BM: the 26 base reagents of /obj/machinery/chem_dispenser into the beaker in your
    /// hand, in steps of 1–100 units; the beaker's contents with their colour, and what the mix turned into.
    /// </summary>
    public partial class StationUI
    {
        static readonly int[] DispenseSteps = { 1, 5, 10, 15, 20, 30, 50, 100 };
        int dispenseStep = 2;
        string chemNote;

        void DrawChemDispenser(Machine m, Rect b)
        {
            CrewMember me = Sim.Player;
            ItemEntity beaker = me.HeldItem != null && me.HeldItem.Def.volume > 0f ? me.HeldItem : null;
            ReagentHolder h = beaker != null ? StationSim.HolderOf(beaker) : null;
            GUI.Label(new Rect(b.x, b.y, b.width, 20), beaker == null ? UITheme.Colored("Возьмите в руку мензурку или другую ёмкость.", UITheme.Amber) : "<b>" + beaker.Def.name + "</b>  " + UITheme.Colored(Mathf.RoundToInt(h.Total) + " / " + Mathf.RoundToInt(h.Volume) + " ед.", UITheme.Dim), theme.Label);
            float y = b.y + 26;
            GUI.Label(new Rect(b.x, y + 4, 90, 20), "Порция:", theme.Small);
            for (int i = 0; i < DispenseSteps.Length; i++)
                if (GUI.Button(new Rect(b.x + 90 + i * 52, y, 48, 26), DispenseSteps[i].ToString(), dispenseStep == i ? theme.TabActive : theme.Tab)) dispenseStep = i;
            if (h != null && GUI.Button(new Rect(b.xMax - 120, y, 120, 26), "Вылить всё", theme.ButtonDanger)) { h.Clear(); chemNote = "Ёмкость пуста."; }
            y += 34;
            float colW = (b.width - 12) / 4f;
            for (int i = 0; i < Chem.Dispensable.Length; i++)
            {
                ReagentDef d = Chem.Get(Chem.Dispensable[i]);
                if (d == null) continue;
                Rect r = new Rect(b.x + (i % 4) * (colW + 4), y + (i / 4) * 30, colW, 26);
                theme.Fill(new Rect(r.x, r.y, 4, r.height), d.Tint);
                GUI.enabled = h != null && h.Free > 0.01f;
                if (GUI.Button(new Rect(r.x + 5, r.y, r.width - 5, r.height), d.name, theme.Button))
                {
                    h.LastReaction = null;
                    float put = h.Add(d.id, DispenseSteps[dispenseStep], AtmosGrid.T20C);
                    Sim.Sfx("tap", m.Center);
                    chemNote = "+" + put.ToString("0.#") + " " + d.name + (h.LastReaction != null ? " — " + h.LastReaction : "");
                    string fm = Sim.FoodMixtures(beaker);
                    if (fm != null) chemNote += " — " + fm;
                }
                GUI.enabled = true;
            }
            y += ((Chem.Dispensable.Length + 3) / 4) * 30 + 10;
            if (h != null)
            {
                // The beaker: a colour bar of what is inside, then the list.
                Rect bar = new Rect(b.x, y, b.width, 14);
                theme.Fill(bar, new Color(0.05f, 0.07f, 0.1f, 0.9f));
                float x = bar.x, total = Mathf.Max(h.Volume, 0.01f);
                foreach (ReagentAmount a in h.List)
                {
                    ReagentDef d = Chem.Get(a.id);
                    float w = bar.width * a.amount / total;
                    theme.Fill(new Rect(x, bar.y, w, bar.height), d != null ? d.Tint : Color.gray);
                    x += w;
                }
                y += 20;
                GUI.Label(new Rect(b.x, y, b.width, 60), h.List.Count == 0 ? UITheme.Colored("Пусто.", UITheme.Dim) : h.Detail(), LeftSmall());
                y += 40;
            }
            if (chemNote != null) GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored(chemNote, UITheme.Teal), LeftSmall());
            GUI.Label(new Rect(b.x, b.yMax - 22, b.width, 20), UITheme.Colored("Рецепты BM: консоль (F3) → chems <название>, например chems bicaridine. Реакции идут сами при смешивании.", UITheme.Dim), LeftSmall());
        }
    }
}
