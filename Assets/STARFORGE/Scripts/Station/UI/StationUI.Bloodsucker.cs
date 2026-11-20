using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The bloodsucker window of the player (BM bloodsucker HUD and action buttons): blood, rank, the time to the next
    /// rank, powers with their cost and cooldown, the power choice in the coffin and the objectives.</summary>
    public partial class StationUI
    {
        public bool ShowVamp;
        Vector2 vampScroll;
        string vampNote;
        static readonly Color VampRed = new Color(0.75f, 0.05f, 0.12f);

        void DrawVampButton(StationSim sim)
        {
            BloodsuckerState v = StationSim.Vamp(sim.Player);
            if (v == null) return;
            Rect b = new Rect(390, 14, 150, 30);
            theme.Fill(b, new Color(0.22f, 0.0f, 0.03f, 0.92f));
            theme.Fill(new Rect(b.x, b.yMax - 2, b.width * Mathf.Clamp01(sim.Player.BloodVolume / v.MaxBlood), 2), VampRed);
            Block(b);
            string label = "Кровосос · " + sim.Player.BloodVolume.ToString("0") + (v.Unspent > 0 ? " · +" + v.Unspent : "");
            if (GUI.Button(b, UITheme.Colored(label, new Color(1f, 0.55f, 0.55f)), theme.Center)) ShowVamp = !ShowVamp;
            if (sim.ArmedPower != null)
                GUI.Label(new Rect(b.x, b.yMax + 4, 360, 20), UITheme.Colored(Bloodsuckers.Name(sim.ArmedPower) + ": кликните цель (ПКМ — отмена)", new Color(1f, 0.6f, 0.6f)), LeftSmall());
        }

        void DrawVamp(StationSim sim)
        {
            CrewMember p = sim.Player;
            BloodsuckerState v = StationSim.Vamp(p);
            if (v == null) { ShowVamp = false; return; }
            Rect r = new Rect((W - 920) * 0.5f, 70, 920, Mathf.Min(H - 140, 640));
            r = Movable("bloodsucker0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Кровосос — ранг " + v.Level + (v.Unspent > 0 ? " (+" + v.Unspent + " не потрачено)" : ""), VampRed);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowVamp = false; return; }
            float x = r.x + 14, y = r.y + 46, w = 400;
            // Blood and state
            GUI.Label(new Rect(x, y, w, 20), "<b>Кровь</b>  " + p.BloodVolume.ToString("0") + " / " + v.MaxBlood.ToString("0"), theme.Label);
            y += 22;
            Rect bar = new Rect(x, y, w, 10);
            theme.Fill(bar, new Color(0.15f, 0.02f, 0.04f));
            theme.Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(p.BloodVolume / v.MaxBlood), bar.height), VampRed);
            y += 18;
            BloodRules br = Bloodsuckers.Rules;
            List<string> state = new List<string>();
            if (v.Frenzied) state.Add(UITheme.Colored("БЕШЕНСТВО", UITheme.Red));
            if (p.Torpor) state.Add(UITheme.Colored("торпор", UITheme.Amber));
            if (v.Masquerade) state.Add("маскарад");
            if (StationSim.InCoffin(p)) state.Add("в гробу");
            state.Add("бешенство ниже " + (br.frenzyEnter + v.Level * br.frenzyPerRank).ToString("0"));
            GUI.Label(new Rect(x, y, w, 36), string.Join(" · ", state.ToArray()), LeftSmall());
            y += 36;
            GUI.Label(new Rect(x, y, w, 54), UITheme.Colored("Регенерация " + v.Regen.ToString("0.00") + " + " + v.AdditionalRegen.ToString("0.0") + " · глоток " + v.FeedAmount.ToString("0")
                                                        + " · выпито " + v.TotalDrank.ToString("0") + "\nСледующий ранг через " + Mathf.Max(0f, sim.SolTimer).ToString("0") + " с · логово: "
                                                        + (v.Coffin != null ? v.Coffin.Name : "нет (ложитесь в гроб)"), UITheme.Dim), LeftSmall());
            y += 58;
            GUI.Label(new Rect(x, y, w, 20), "<b>Задания</b>", theme.Label);
            y += 22;
            foreach (AntagObjective o in p.Antag.Objectives)
            {
                bool done = sim.ObjectiveDone(p, o);
                GUI.Label(new Rect(x, y, w, 34), UITheme.Colored(done ? "[+] " : "[ ] ", done ? UITheme.Green : UITheme.Amber) + o.Text, LeftSmall());
                y += 32;
            }
            // Rank choice in the coffin
            if (v.PendingRank && v.Unspent > 0)
            {
                y += 6;
                GUI.Label(new Rect(x, y, w, 20), "<b>Кровь сгущается…</b>  " + UITheme.Colored("новая сила стоит " + (v.MaxBlood * br.rankCost).ToString("0") + " крови", UITheme.Dim), theme.Label);
                y += 24;
                foreach (BloodPowerDef d in sim.RankOptions(p))
                {
                    if (GUI.Button(new Rect(x, y, w, 26), Bloodsuckers.Name(d.id), theme.Button)) vampNote = sim.SpendRank(p, d.id) ?? "Вы стали древнее.";
                    y += 28;
                }
                if (GUI.Button(new Rect(x, y, w, 26), "Не сейчас", theme.Tab)) vampNote = sim.SpendRank(p, "");
                y += 30;
            }
            // Powers
            float px = r.x + 440, pw = r.xMax - px - 14;
            GUI.Label(new Rect(px, r.y + 46, pw, 20), "<b>Силы</b>", theme.Label);
            Rect view = new Rect(px, r.y + 70, pw, r.yMax - r.y - 110);
            vampScroll = GUI.BeginScrollView(view, vampScroll, new Rect(0, 0, view.width - 20, v.Powers.Count * 66));
            float iy = 0f;
            foreach (BloodPower bp in new List<BloodPower>(v.Powers))
            {
                Rect row = new Rect(0, iy, view.width - 22, 62);
                theme.Fill(row, bp.Active ? new Color(VampRed.r, VampRed.g, VampRed.b, 0.18f) : new Color(1f, 1f, 1f, 0.03f));
                float cd = StationSim.PowerCooldownLeft(bp, sim.Elapsed);
                string head = "<b>" + Bloodsuckers.Name(bp.Def.id) + "</b>" + UITheme.Colored("  ур. " + bp.Level + (bp.Def.bloodcost > 0 ? " · " + bp.Def.bloodcost.ToString("0") + " крови" : "")
                              + (bp.Def.drain > 0 ? " · " + bp.Def.drain.ToString("0.##") + "/с" : "") + (cd > 0 ? " · " + cd.ToString("0") + " с" : ""), UITheme.Dim);
                GUI.Label(new Rect(row.x + 8, row.y + 3, row.width - 120, 20), head, theme.Small);
                GUI.Label(new Rect(row.x + 8, row.y + 21, row.width - 120, 40), UITheme.Colored(Bloodsuckers.Hint(bp.Def.id), UITheme.Dim), Mini(theme.Small));
                string btn = bp.Active ? "Выключить" : (sim.ArmedPower == bp.Def.id ? "Отмена" : "Применить");
                if (GUI.Button(new Rect(row.xMax - 104, row.y + 16, 98, 28), btn, bp.Active ? theme.ButtonDanger : theme.Button))
                {
                    string res = sim.UsePower(p, bp.Def.id);
                    vampNote = res;
                    if (res == null && sim.ArmedPower != null) ShowVamp = false;
                }
                iy += 66;
            }
            GUI.EndScrollView();
            if (vampNote != null) GUI.Label(new Rect(px, r.yMax - 34, pw, 22), UITheme.Colored(vampNote, UITheme.Teal), LeftSmall());
        }
    }
}
