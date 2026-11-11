using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The PDA screen (BM NtOS on a modular PDA): a header with the time, battery, flashlight and the ID card slot,
    /// and the programs — messenger, notekeeper, crew manifest, atmospheric scanner.
    /// </summary>
    public partial class StationUI
    {
        ItemEntity openPda;
        int pdaApp;
        Vector2 pdaScroll;
        string pdaDraft = "";
        CrewMember pdaTo;

        static readonly string[] PdaApps = { "Главная", "Сообщения", "Заметки", "Манифест", "Атмосфера", "Навигация" };

        public void OpenPda(ItemEntity e) { openPda = e; pdaScroll = Vector2.zero; }

        void DrawPda(StationSim sim)
        {
            ItemEntity e = openPda;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openPda = null; return; }
            PdaState st = sim.Pda(e);
            Rect r = UIKit.Movable("pda", new Rect((W - 460) * 0.5f, 70, 460, Mathf.Min(H - 120, 600)), 40f, 56f, W, H);
            theme.Panel(r, "NtOS · " + e.Def.name, UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openPda = null; return; }

            // header: time, battery, light, card
            float x = r.x + 14, y = r.y + 46, w = r.width - 28;
            theme.Fill(new Rect(x, y, w, 30), new Color(0.03f, 0.08f, 0.12f, 0.9f));
            GUI.Label(new Rect(x + 8, y + 6, 120, 20), "<b>" + sim.ClockText + "</b>", theme.Label);
            float batt = Mathf.Clamp01(e.Charge / 1000f);
            theme.Bar(new Rect(x + 70, y + 12, 60, 6), batt, batt > 0.25f ? UITheme.Green : UITheme.Red);
            if (GUI.Button(new Rect(x + w - 150, y + 2, 146, 26), e.On ? "Фонарик: вкл" : "Фонарик: выкл", e.On ? theme.ButtonPrimary : theme.Button))
            { e.On = !e.On; sim.Sfx("button", me.Position); }
            y += 38;
            ItemEntity card = StationSim.CardIn(e);
            GUI.Label(new Rect(x, y + 5, w - 160, 20), "Владелец: <b>" + sim.PdaOwner(e) + "</b>", theme.Label);
            if (card != null)
            {
                if (GUI.Button(new Rect(x + w - 150, y, 150, 28), "Извлечь ID", theme.Button)) Toast(sim.EjectId(me, e));
            }
            else
            {
                ItemEntity other = me.Hands[0] == e ? me.Hands[1] : me.Hands[0];
                bool can = other != null && other.Def.kind == "id";
                GUI.enabled = can;
                if (GUI.Button(new Rect(x + w - 150, y, 150, 28), "Вставить ID", theme.ButtonPrimary)) Toast(sim.InsertId(me, e, other));
                GUI.enabled = true;
            }
            y += 34;
            GUI.Label(new Rect(x, y, w, 20), card != null ? UITheme.Colored("ID: " + (card.Registered ?? card.Def.name) + (string.IsNullOrEmpty(card.Assignment) ? "" : " — " + card.Assignment) + ". КПК с картой в слоте ID даёт её доступ.", UITheme.Dim)
                : UITheme.Colored("Слот карты пуст: возьмите ID-карту во вторую руку и нажмите «Вставить ID».", UITheme.Dim), theme.Small);
            y += 26;

            // programs
            float tw = w / PdaApps.Length;
            for (int i = 0; i < PdaApps.Length; i++)
            {
                string label = PdaApps[i] + (i == 1 && st.Unread > 0 ? " (" + st.Unread + ")" : "");
                if (GUI.Button(new Rect(x + i * tw, y, tw - 4, 28), label, pdaApp == i ? theme.TabActive : theme.Tab)) { pdaApp = i; pdaScroll = Vector2.zero; }
            }
            y += 36;
            Rect body = new Rect(x, y, w, r.yMax - y - 12);
            theme.BoxLight(body);
            switch (pdaApp)
            {
                case 0: PdaHome(sim, me, e, st, body); break;
                case 1: PdaMessenger(sim, me, e, st, body); break;
                case 2: PdaNotes(st, body); break;
                case 3: PdaManifest(sim, body); break;
                case 4: PdaAtmos(sim, me, body); break;
                case 5: PdaNav(sim, me, body); break;
            }
        }

        void PdaHome(StationSim sim, CrewMember me, ItemEntity e, PdaState st, Rect b)
        {
            float y = b.y + 10;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 22), "<b>Добро пожаловать в NtOS</b>", theme.H2); y += 30;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 20), "Станция: " + sim.Map.File.name, theme.Label); y += 24;
            StationArea a = sim.Map.AreaAt(me.Cell.x, me.Cell.y);
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 20), "Местоположение: " + (a != null ? a.name : "космос"), theme.Label); y += 24;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 20), "Непрочитанных сообщений: " + st.Unread, theme.Label); y += 24;
            st.Silent = theme.Toggle(new Rect(b.x + 10, y, b.width - 20, 24), "Беззвучный режим", st.Silent); y += 34;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 60), UITheme.Colored("Z с КПК в руке — этот экран. Фонарик светит, даже когда КПК на поясе или в слоте ID.", UITheme.Dim), theme.Small);
        }

        void PdaMessenger(StationSim sim, CrewMember me, ItemEntity e, PdaState st, Rect b)
        {
            st.Unread = 0;
            // recipients: everyone carrying a PDA
            List<CrewMember> people = sim.Crew.FindAll(c => c != me && !c.IsSilicon && StationSim.PdaOf(c) != null);
            Rect list = new Rect(b.x + 6, b.y + 6, 150, b.height - 12);
            theme.Fill(list, new Color(0.02f, 0.05f, 0.08f, 0.7f));
            float ly = list.y + 4;
            foreach (CrewMember c in people)
            {
                if (ly > list.yMax - 24) break;
                if (GUI.Button(new Rect(list.x + 4, ly, list.width - 8, 22), c.FirstName, pdaTo == c ? theme.TabActive : theme.Tab)) pdaTo = c;
                ly += 24;
            }
            Rect log = new Rect(list.xMax + 6, b.y + 6, b.xMax - list.xMax - 12, b.height - 50);
            theme.Fill(log, new Color(0.02f, 0.05f, 0.08f, 0.7f));
            float lh = 20f;
            pdaScroll = GUI.BeginScrollView(log, pdaScroll, new Rect(0, 0, log.width - 20, Mathf.Max(log.height, st.Messages.Count * lh * 2f)));
            float my = 4;
            foreach (string m in st.Messages)
            {
                GUI.Label(new Rect(4, my, log.width - 28, lh * 2f), m, theme.Small);
                my += lh * 2f;
            }
            GUI.EndScrollView();
            pdaDraft = GUI.TextField(new Rect(log.x, log.yMax + 8, log.width - 100, 28), pdaDraft, 280, theme.Field);
            GUI.enabled = pdaTo != null && pdaDraft.Trim().Length > 0;
            if (GUI.Button(new Rect(log.xMax - 94, log.yMax + 8, 94, 28), "Отправить", theme.ButtonPrimary))
            {
                Toast(sim.SendPdaMessage(me, e, pdaTo, pdaDraft));
                pdaDraft = "";
                pdaScroll.y = 99999f;
            }
            GUI.enabled = true;
        }

        void PdaNotes(PdaState st, Rect b)
        {
            GUI.Label(new Rect(b.x + 10, b.y + 8, b.width - 20, 20), "<b>Заметки</b>", theme.H2);
            st.Notes = GUI.TextArea(new Rect(b.x + 10, b.y + 36, b.width - 20, b.height - 46), st.Notes, 2000, theme.Field);
        }

        void PdaManifest(StationSim sim, Rect b)
        {
            List<string> rows = sim.CrewManifest();
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            pdaScroll = GUI.BeginScrollView(view, pdaScroll, new Rect(0, 0, view.width - 20, rows.Count * 22 + 10));
            string dept = null;
            float y = 4;
            foreach (string row in rows)
            {
                string[] p = row.Split('\t');
                if (p[0] != dept) { dept = p[0]; GUI.Label(new Rect(6, y, view.width - 30, 20), "<b>" + dept + "</b>", theme.Label); y += 22; }
                GUI.Label(new Rect(18, y, view.width - 40, 20), p[1] + UITheme.Colored(" — " + p[2], UITheme.Dim), theme.Small);
                y += 20;
            }
            GUI.EndScrollView();
        }

        /// <summary>GPS (BM gps / NtOS): where you are, the sector, and the way to every sector of space.</summary>
        void PdaNav(StationSim sim, CrewMember me, Rect b)
        {
            float y = b.y + 8;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 22), "<b>Навигация</b> — " + sim.SectorName(me.Position), theme.H2); y += 26;
            GUI.Label(new Rect(b.x + 10, y, b.width - 20, 20), "Координаты: " + me.Cell.x + ", " + me.Cell.y + UITheme.Colored("   (за краем космоса — выход с другой стороны)", UITheme.Dim), theme.Small); y += 24;
            Rect view = new Rect(b.x + 4, y, b.width - 8, b.yMax - y - 4);
            StationSector[] all = sim.Map.File.sectors ?? new StationSector[0];
            pdaScroll = GUI.BeginScrollView(view, pdaScroll, new Rect(0, 0, view.width - 20, all.Length * 46 + 6));
            float ry = 2;
            foreach (StationSector s in all)
            {
                Vector2 c = new Vector2(s.x + s.w * 0.5f, s.y + s.h * 0.5f);
                Vector2 d = c - me.Position;
                string dir = d.magnitude < 8f ? "здесь" : (Mathf.Abs(d.y) > Mathf.Abs(d.x) * 0.5f ? (d.y > 0 ? "север" : "юг") : "") + (Mathf.Abs(d.x) > Mathf.Abs(d.y) * 0.5f ? (d.y != 0f && Mathf.Abs(d.y) > Mathf.Abs(d.x) * 0.5f ? "о-" : "") + (d.x > 0 ? "восток" : "запад") : "");
                GUI.Label(new Rect(6, ry, view.width - 30, 20), "<b>" + s.name + "</b>" + UITheme.Colored("  " + Mathf.RoundToInt(d.magnitude) + " м, " + dir + " · (" + Mathf.RoundToInt(c.x) + ", " + Mathf.RoundToInt(c.y) + ")", UITheme.Dim), theme.Label);
                GUI.Label(new Rect(6, ry + 20, view.width - 30, 22), UITheme.Colored(s.desc ?? "", UITheme.Dim), theme.Small);
                ry += 46;
            }
            GUI.EndScrollView();
        }

        void PdaAtmos(StationSim sim, CrewMember me, Rect b)
        {
            GUI.Label(new Rect(b.x + 10, b.y + 8, b.width - 20, 20), "<b>Сканер атмосферы</b> — ваша клетка", theme.H2);
            GUI.Label(new Rect(b.x + 10, b.y + 36, b.width - 20, b.height - 46), sim.Analyze(me.Cell), theme.Label);
        }
    }
}
