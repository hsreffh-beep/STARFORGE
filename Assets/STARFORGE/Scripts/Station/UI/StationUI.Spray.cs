using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The spray can's menu (BM tgui Crayon): cap, colour, stencils by group, and the bluespace can's light mode.</summary>
    public partial class StationUI
    {
        ItemEntity openSpray;
        string sprayGroup = "drawings";
        Vector2 sprayScroll;

        public void OpenSpray(ItemEntity e) { openSpray = e; }

        static readonly Color[] SprayPalette =
        {
            new Color(0.85f, 0.05f, 0.05f), new Color(1f, 0.58f, 0f), new Color(1f, 0.95f, 0f), new Color(0.66f, 0.9f, 0.11f),
            new Color(0f, 0.72f, 0.94f), new Color(0.85f, 0f, 1f), new Color(1f, 1f, 1f), new Color(0.55f, 0.55f, 0.58f),
            new Color(0.1f, 0.1f, 0.12f), new Color(1f, 0.78f, 0.47f), new Color(1f, 0.62f, 0.3f), new Color(0.6f, 0.85f, 1f),
        };

        void DrawSpray(StationSim sim)
        {
            ItemEntity e = openSpray;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openSpray = null; return; }
            SprayState s = sim.Spray(e);
            bool bs = StationSim.IsBluespaceCan(e.Def);
            Rect r = new Rect((W - 560) * 0.5f, 90, 560, Mathf.Min(H - 140, 560));
            r = Movable("spray0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, e.Def.name + "  ·  зарядов: " + s.Charges, UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openSpray = null; colorOpen = null; return; }
            float x = r.x + 14, y = r.y + 48, w = r.width - 28;
            if (GUI.Button(new Rect(x, y, 180, 28), s.Capped ? "Снять колпачок" : "Надеть колпачок", s.Capped ? theme.ButtonPrimary : theme.Button))
            { s.Capped = !s.Capped; game.Sound.Click(); }
            if (bs)
            {
                bool lm = theme.Toggle(new Rect(x + 196, y + 2, w - 196, 24), "Менять цвет света (клик по лампе)", s.LightMode);
                s.LightMode = lm;
            }
            y += 38;
            s.Color = ColorRow("spray", x, ref y, w, "Цвет", SprayPalette, s.Color);
            y += 2;
            // stencil groups, then the stencils of the group drawn in the chosen colour
            List<GraffitiStencil> all = GraffitiDB.All;
            List<string> groups = new List<string>();
            List<string> names = new List<string>();
            foreach (GraffitiStencil st in all) if (!groups.Contains(st.group)) { groups.Add(st.group); names.Add(st.groupName); }
            float gw = w / Mathf.Max(1, groups.Count);
            for (int i = 0; i < groups.Count; i++)
                if (GUI.Button(new Rect(x + i * gw, y, gw - 4, 26), names[i], sprayGroup == groups[i] ? theme.TabActive : theme.Tab)) { sprayGroup = groups[i]; sprayScroll = Vector2.zero; }
            y += 32;
            List<GraffitiStencil> list = all.FindAll(st => st.group == sprayGroup);
            const float cell = 56f;
            int cols = Mathf.Max(1, (int)((w - 20) / cell));
            Rect view = new Rect(x, y, w, r.yMax - y - 40);
            float rows = Mathf.Ceil(list.Count / (float)cols);
            sprayScroll = GUI.BeginScrollView(view, sprayScroll, new Rect(0, 0, w - 20, rows * cell));
            for (int i = 0; i < list.Count; i++)
            {
                Rect c = new Rect((i % cols) * cell, (i / cols) * cell, cell - 6, cell - 6);
                bool sel = s.Stencil == list[i].id;
                theme.Fill(c, sel ? UITheme.NeonCyan : new Color(0.08f, 0.1f, 0.13f));
                theme.Fill(new Rect(c.x + 2, c.y + 2, c.width - 4, c.height - 4), new Color(0.17f, 0.18f, 0.2f));
                Sprite sp = GraffitiDB.Sprite(list[i].id);
                if (sp != null)
                {
                    Color keep = GUI.color;
                    GUI.color = s.Color;
                    theme.Sprite(new Rect(c.x + 4, c.y + 4, c.width - 8, c.height - 8), sp);
                    GUI.color = keep;
                }
                if (GUI.Button(c, new GUIContent("", list[i].name), GUIStyle.none)) { s.Stencil = list[i].id; game.Sound.Click(); }
            }
            GUI.EndScrollView();
            GraffitiStencil cur = GraffitiDB.Get(s.Stencil);
            GUI.Label(new Rect(x, r.yMax - 32, w, 24), UITheme.Colored("Трафарет: " + (cur != null ? cur.name : "—") + ".  Клик по полу или стене — рисунок, по машине, мебели или двери — покраска"
                + (bs ? ", в режиме света по лампе — её цвет." : "."), UITheme.Dim), theme.Small);
        }
    }
}
