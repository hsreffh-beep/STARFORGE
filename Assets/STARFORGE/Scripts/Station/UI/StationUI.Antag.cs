using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The InteQ window of a traitor player: objectives with their state, telecrystals and the uplink by category (BM uplink).</summary>
    public partial class StationUI
    {
        public bool ShowInteQ;
        string uplinkCat;
        Vector2 uplinkScroll;
        string uplinkNote;

        void DrawInteQButton(StationSim sim)
        {
            if (sim.Player.Antag == null || sim.Player.Antag.Vamp != null) return;
            Rect b = new Rect(390, 14, 120, 30);
            Color red = new Color(0.85f, 0.15f, 0.2f);
            theme.Fill(b, new Color(0.25f, 0.02f, 0.04f, 0.9f));
            theme.Fill(new Rect(b.x, b.yMax - 2, b.width, 2), red);
            Block(b);
            if (GUI.Button(b, UITheme.Colored("InteQ · " + sim.Player.Antag.TC + " ТК", new Color(1f, 0.6f, 0.6f)), theme.Center)) ShowInteQ = !ShowInteQ;
        }

        void DrawInteQ(StationSim sim)
        {
            AntagState a = sim.Player.Antag;
            if (a == null || a.Vamp != null) { ShowInteQ = false; return; }
            Rect r = new Rect((W - 900) * 0.5f, 80, 900, Mathf.Min(H - 160, 620));
            r = Movable("antag0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "InteQ — аплинк агента", new Color(0.85f, 0.15f, 0.2f));
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowInteQ = false; return; }
            float y = r.y + 46;
            GUI.Label(new Rect(r.x + 14, y, 400, 20), "<b>Задания</b>", theme.Label);
            y += 22;
            foreach (AntagObjective o in a.Objectives)
            {
                GUI.Label(new Rect(r.x + 14, y, 420, 36), UITheme.Colored(o.Done ? "[+] " : "[ ] ", o.Done ? UITheme.Green : UITheme.Amber) + o.Text, LeftSmall());
                y += 34;
            }
            // Uplink: categories on the left of the right half, items on the right.
            float x = r.x + 450;
            GUI.Label(new Rect(x, r.y + 46, 420, 20), "<b>Телекристаллы: " + a.TC + "</b>", theme.Label);
            List<string> cats = new List<string>();
            foreach (UplinkItem u in Antags.Uplink) if (!cats.Contains(u.category) && StationSim.UplinkForJob(sim.Player, u)) cats.Add(u.category);
            if (uplinkCat == null && cats.Count > 0) uplinkCat = cats[0];
            float cy = r.y + 72;
            for (int i = 0; i < cats.Count; i++)
                if (GUI.Button(new Rect(x + (i % 3) * 145, cy + (i / 3) * 28, 141, 25), cats[i], uplinkCat == cats[i] ? theme.TabActive : theme.Tab)) { uplinkCat = cats[i]; uplinkScroll = Vector2.zero; }
            cy += ((cats.Count + 2) / 3) * 28 + 6;
            List<UplinkItem> items = new List<UplinkItem>();
            foreach (UplinkItem u in Antags.Uplink) if (u.category == uplinkCat && StationSim.UplinkForJob(sim.Player, u)) items.Add(u);
            Rect view = new Rect(x, cy, r.xMax - x - 12, r.yMax - cy - 40);
            uplinkScroll = GUI.BeginScrollView(view, uplinkScroll, new Rect(0, 0, view.width - 20, items.Count * 58));
            float iy = 0;
            foreach (UplinkItem u in items)
            {
                ItemDef d = ContentDB.Instance.Item(u.item);
                if (d != null) theme.Sprite(new Rect(2, iy + 4, 40, 40), ContentDB.Instance.ItemSprite(d));
                int left = StationSim.UplinkLeft(sim.Player, u);
                GUI.Label(new Rect(48, iy + 2, view.width - 170, 20), "<b>" + u.name + "</b>" + (left >= 0 ? UITheme.Colored("  осталось " + left, UITheme.Dim) : ""), theme.Small);
                GUI.Label(new Rect(48, iy + 20, view.width - 170, 34), UITheme.Colored(u.desc, UITheme.Dim), Mini(theme.Small));
                GUI.enabled = a.TC >= u.cost && left != 0;
                if (GUI.Button(new Rect(view.width - 116, iy + 10, 92, 28), u.cost + " ТК", theme.ButtonDanger))
                {
                    string res = sim.BuyUplink(sim.Player, u);
                    uplinkNote = res ?? "Доставлено: " + u.name + ".";
                }
                GUI.enabled = true;
                iy += 58;
            }
            GUI.EndScrollView();
            if (uplinkNote != null) GUI.Label(new Rect(x, r.yMax - 34, view.width, 22), UITheme.Colored(uplinkNote, UITheme.Teal), LeftSmall());
        }
    }
}
