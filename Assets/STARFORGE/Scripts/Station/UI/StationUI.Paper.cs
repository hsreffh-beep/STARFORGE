using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The paperwork windows: a sheet (read it; with a pen in a hand write on it, with a stamp stamp it), a fax machine
    /// (send the sheet in your hand to another department or to Central Command) and a photocopier (copy the sheet,
    /// print a BM blank form, see the toner and paper).
    /// </summary>
    public partial class StationUI
    {
        ItemEntity openPaper;
        string paperDraft = "";
        Vector2 paperScroll, blankScroll;
        bool paperTyping;
        public int ShowFax = -1, ShowCopier = -1;
        string paperNote;
        int paperField;

        public void OpenPaper(ItemEntity e) { openPaper = e; paperDraft = ""; paperScroll = Vector2.zero; paperNote = null; }

        void DrawPaperwork(StationSim sim)
        {
            if (openPaper != null) DrawPaper(sim);
            if (ShowFax >= 0) DrawFax(sim);
            if (ShowCopier >= 0) DrawCopier(sim);
        }

        bool Reachable(StationSim sim, ItemEntity e)
        {
            CrewMember me = sim.Player;
            if (!sim.Items.Contains(e)) return false;
            return e.Holder == me || (e.Holder == null && e.Container == null && (e.Pos - me.Position).magnitude <= 1.8f);
        }

        void DrawPaper(StationSim sim)
        {
            CrewMember me = sim.Player;
            ItemEntity e = openPaper;
            if (!Reachable(sim, e)) { openPaper = null; paperTyping = false; return; }
            ItemEntity pen = null, stamp = null;
            foreach (ItemEntity h in me.Hands)
                if (h != null && h != e) { if (StationSim.IsPen(h.Def)) pen = h; if (StationSim.IsStamp(h.Def)) stamp = h; }
            Rect r = UIKit.Movable("paper", new Rect((W - 560) * 0.5f, 60, 560, Mathf.Min(H - 120, 640)), 40f, 56f, W, H);
            theme.Panel(r, e.Def.name, new Color(0.9f, 0.85f, 0.7f));
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openPaper = null; paperTyping = false; return; }
            // the sheet itself: parchment with the written lines and the stamps under them
            Rect sheet = new Rect(r.x + 14, r.y + 44, r.width - 28, r.height - (pen != null ? 190 : stamp != null ? 100 : 60));
            theme.Fill(sheet, new Color(0.95f, 0.93f, 0.86f));
            string text = StationSim.PaperText(e);
            GUIStyle ink = new GUIStyle(LeftSmall()) { wordWrap = true, richText = true };
            ink.normal.textColor = new Color(0.1f, 0.1f, 0.1f);
            float th = ink.CalcHeight(new GUIContent(text), sheet.width - 30) + 10;
            int stamps = e.Stamps != null ? e.Stamps.Count : 0;
            paperScroll = GUI.BeginScrollView(sheet, paperScroll, new Rect(0, 0, sheet.width - 20, th + (stamps > 0 ? 80 : 0)));
            GUI.Label(new Rect(6, 4, sheet.width - 30, th), text.Length > 0 ? text : "<color=#888888>Чистый лист.</color>", ink);
            for (int i = 0; i < stamps; i++)
            {
                Sprite s = SpriteLibrary.Get("stamp_" + e.Stamps[i].Replace("stamp-", ""));
                theme.Sprite(new Rect(10 + (i % 6) * 70, th + 6 + (i / 6) * 70, 64, 64), s);
            }
            GUI.EndScrollView();
            float y = sheet.yMax + 8;
            GUI.Label(new Rect(r.x + 14, y, r.width - 28, 18), UITheme.Colored(text.Length + " / " + StationSim.MaxPaperLength + " знаков", UITheme.Dim), LeftSmall());
            y += 20;
            if (pen != null)
            {
                GUI.SetNextControlName("paperText");
                paperDraft = GUI.TextArea(new Rect(r.x + 14, y, r.width - 28, 90), paperDraft, 1000);
                paperTyping = GUI.GetNameOfFocusedControl() == "paperText";
                y += 96;
                if (GUI.Button(new Rect(r.x + 14, y, 180, 28), "Дописать (" + pen.Def.name + ")", theme.Button)) { paperNote = sim.WritePaper(me, e, pen, paperDraft); paperDraft = ""; GUI.FocusControl(null); }
                // BM form fields: the text above goes into one [____] (%sign, %time, %date, %job work there too)
                int fields = StationSim.PaperFieldCount(e);
                if (fields > 0)
                {
                    paperField = Mathf.Clamp(paperField, 0, fields - 1);
                    float fx = r.x + 14 + 186;
                    if (GUI.Button(new Rect(fx, y, 28, 28), "‹", theme.Button)) paperField = (paperField + fields - 1) % fields;
                    if (GUI.Button(new Rect(fx + 32, y, 150, 28), "В поле " + (paperField + 1) + " из " + fields, theme.ButtonPrimary)) { paperNote = sim.FillPaperField(me, e, pen, paperField, paperDraft); paperDraft = ""; GUI.FocusControl(null); }
                    if (GUI.Button(new Rect(fx + 186, y, 28, 28), "›", theme.Button)) paperField = (paperField + 1) % fields;
                    GUI.Label(new Rect(fx + 220, y + 4, r.xMax - fx - 234, 20), UITheme.Colored("%sign · %time · %date · %job", UITheme.Dim), LeftSmall());
                }
            }
            else paperTyping = false;
            if (stamp != null && GUI.Button(new Rect(r.x + (pen != null ? 210 : 14), y, 220, 28), "Поставить печать", theme.Button)) paperNote = sim.StampPaper(me, e, stamp);
            if (pen == null && stamp == null) GUI.Label(new Rect(r.x + 14, y, r.width - 28, 20), UITheme.Colored("Возьмите ручку во вторую руку, чтобы писать, или печать — чтобы поставить оттиск.", UITheme.Dim), LeftSmall());
            if (paperNote != null) GUI.Label(new Rect(r.x + 14, r.yMax - 26, r.width - 28, 20), UITheme.Colored(paperNote, UITheme.Teal), LeftSmall());
        }

        void DrawFax(StationSim sim)
        {
            CrewMember me = sim.Player;
            StationObject o = sim.Map.File.objects[ShowFax];
            if ((new Vector2(o.x + 0.5f, o.y + 0.5f) - me.Position).magnitude > 2.5f) { ShowFax = -1; return; }
            List<KeyValuePair<int, string>> faxes = sim.Faxes();
            Rect r = new Rect((W - 460) * 0.5f, 90, 460, 120 + (faxes.Count + 1) * 32);
            r = Movable("paper0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Факс", new Color(0.4f, 0.7f, 0.9f));
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowFax = -1; return; }
            ItemEntity paper = me.HeldItem != null && StationSim.IsPaper(me.HeldItem.Def) ? me.HeldItem : null;
            GUI.Label(new Rect(r.x + 14, r.y + 44, r.width - 28, 22), paper == null ? UITheme.Colored("Возьмите в руку лист, чтобы отправить его.", UITheme.Amber) : "Отправить: <b>" + paper.Def.name + "</b>", theme.Label);
            float y = r.y + 72;
            GUI.enabled = paper != null;
            foreach (KeyValuePair<int, string> f in faxes)
            {
                if (f.Key == ShowFax) continue;
                if (GUI.Button(new Rect(r.x + 14, y, r.width - 28, 28), f.Value, theme.Button)) { paperNote = sim.SendFax(me, paper, ShowFax, f.Key); Toast(paperNote); }
                y += 32;
            }
            if (GUI.Button(new Rect(r.x + 14, y, r.width - 28, 28), "ЦентКом — отдел кадров NanoTrasen", theme.ButtonDanger)) { paperNote = sim.SendFax(me, paper, ShowFax, -1); Toast(paperNote); }
            GUI.enabled = true;
        }

        void DrawCopier(StationSim sim)
        {
            CrewMember me = sim.Player;
            int k = ShowCopier;
            StationObject o = sim.Map.File.objects[k];
            if ((new Vector2(o.x + 0.5f, o.y + 0.5f) - me.Position).magnitude > 2.5f) { ShowCopier = -1; return; }
            Rect r = UIKit.Movable("paperwork", new Rect((W - 620) * 0.5f, 70, 620, Mathf.Min(H - 140, 600)), 40f, 56f, W, H);
            theme.Panel(r, "Копир", new Color(0.6f, 0.6f, 0.65f));
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowCopier = -1; return; }
            GUI.Label(new Rect(r.x + 14, r.y + 44, r.width - 28, 22), "Тонер: " + sim.CopierToner(k).ToString("0.###") + " / " + StationSim.TonerCharges + "   Бумага: " + sim.CopierSheets(k), theme.Label);
            ItemEntity paper = me.HeldItem != null && StationSim.IsPaper(me.HeldItem.Def) ? me.HeldItem : null;
            GUI.enabled = paper != null;
            if (GUI.Button(new Rect(r.x + 14, r.y + 72, 220, 28), "Копировать лист в руке", theme.Button)) paperNote = sim.CopyPaper(me, paper, k);
            if (GUI.Button(new Rect(r.x + 244, r.y + 72, 220, 28), "Положить чистый лист в лоток", theme.Button)) paperNote = sim.LoadCopier(me, paper, k) ?? "Это не чистый лист.";
            GUI.enabled = true;
            GUI.Label(new Rect(r.x + 14, r.y + 108, r.width - 28, 22), "<b>Бланки NanoTrasen</b>", theme.Label);
            BlankForm[] blanks = Blanks.All;
            Rect view = new Rect(r.x + 14, r.y + 132, r.width - 28, r.height - 172);
            blankScroll = GUI.BeginScrollView(view, blankScroll, new Rect(0, 0, view.width - 20, blanks.Length * 32));
            for (int i = 0; i < blanks.Length; i++)
            {
                BlankForm b = blanks[i];
                GUI.Label(new Rect(4, i * 32 + 6, view.width - 160, 22), "<b>" + b.code + "</b> " + b.name + UITheme.Colored("  " + b.category, UITheme.Dim), LeftSmall());
                if (GUI.Button(new Rect(view.width - 140, i * 32 + 2, 110, 26), "Печать", theme.Button)) paperNote = sim.PrintBlank(me, b, k);
            }
            GUI.EndScrollView();
            if (paperNote != null) GUI.Label(new Rect(r.x + 14, r.yMax - 32, r.width - 28, 22), UITheme.Colored(paperNote, UITheme.Teal), LeftSmall());
        }
    }
}
