using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The telephone window (BM tgui PhoneMenu): the phone book by net, Do Not Disturb, the last callers.</summary>
    public partial class StationUI
    {
        Vector2 phoneScroll;
        string phoneFilter = "";

        static string PhoneNetName(string cat)
        {
            switch (cat)
            {
                case StationSim.PhoneCommand: return "Командование";
                case StationSim.PhoneSyndicate: return "Синдикат";
                case StationSim.PhoneInteq: return "InteQ";
                case StationSim.PhoneCentcom: return "ЦентКом";
            }
            return "Общая линия";
        }

        void DrawPhone(Machine m, Rect b)
        {
            PhoneLine p = m.Phone;
            CrewMember me = Sim.Player;
            GUI.Label(new Rect(b.x, b.y, b.width - 260, 22), "<b>" + p.Id + "</b>" + UITheme.Colored("   " + PhoneNetName(p.Category), UITheme.Dim), theme.Label);
            float y = b.y + 30;
            Machine other = p.Outbound ?? p.Inbound;
            if (me != null && me.Handset == m)
            {
                string state = other == null ? "Гудки в трубке. Положите её, чтобы позвонить снова."
                    : other.Phone.Holder == null ? "Звоним в «" + other.Phone.Id + "»… осталось " + Mathf.CeilToInt(Mathf.Max(0f, p.Timeout)) + " с до автоответчика."
                    : "На линии: «" + other.Phone.Id + "». Говорите в чат как обычно — " + (p.Raised ? "трубка у уха." : UITheme.Colored("трубка опущена, вас не слышно.", UITheme.Amber));
                GUI.Label(new Rect(b.x, y, b.width, 44), state, theme.Label);
                y += 50;
                if (GUI.Button(new Rect(b.x, y, 200, 32), "Положить трубку", theme.ButtonDanger)) { Sim.HangUp(m); Toast("Вы кладёте трубку."); }
                if (GUI.Button(new Rect(b.x + 208, y, 200, 32), p.Raised ? "Опустить трубку" : "Поднести к уху", theme.Button)) Toast(Sim.RaisePhone(me));
                y += 44;
                if (!string.IsNullOrEmpty(p.Heard)) GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Последнее из трубки: «" + p.Heard + "»", UITheme.NeonCyan), theme.Small);
                GUI.Label(new Rect(b.x, b.yMax - 40, b.width, 40), UITheme.Colored("Шнур — 3 клетки: отойдёте дальше, и трубка вернётся на место.", UITheme.Dim), theme.Small);
                return;
            }
            if (p.Dnd == 0 || p.Dnd == 1)
                if (GUI.Button(new Rect(b.xMax - 250, b.y - 2, 250, 26), p.Dnd == 1 ? "Не беспокоить: вкл." : "Не беспокоить: выкл.", p.Dnd == 1 ? theme.ButtonDanger : theme.Button)) Toast(Sim.ToggleDnd(m));
            GUI.Label(new Rect(b.x, y, b.width, 20), "Последний звонивший: " + UITheme.Colored(p.LastCaller ?? "—", UITheme.Dim) +
                      (p.Callers.Count > 0 ? UITheme.Colored("   (" + string.Join(", ", p.Callers.ToArray()) + ")", UITheme.Dim) : ""), theme.Small);
            y += 26;
            GUI.Label(new Rect(b.x, y + 4, 60, 20), "Поиск", theme.Small);
            phoneFilter = GUI.TextField(new Rect(b.x + 64, y, 280, 24), phoneFilter, 30, theme.Field);
            y += 32;
            List<Machine> book = Sim.PhoneBook(m);
            if (phoneFilter.Length > 0) book = book.FindAll(t => t.Phone.Id.ToLowerInvariant().Contains(phoneFilter.ToLowerInvariant()));
            Rect area = new Rect(b.x, y, b.width, b.yMax - y);
            float rowH = 30f;
            phoneScroll = GUI.BeginScrollView(area, phoneScroll, new Rect(0, 0, area.width - 18, Mathf.Max(area.height, book.Count * rowH + 30)));
            string lastCat = null;
            float ry = 0f;
            foreach (Machine t in book)
            {
                if (t.Phone.Category != lastCat)
                {
                    lastCat = t.Phone.Category;
                    GUI.Label(new Rect(4, ry + 4, 300, 20), UITheme.Colored(PhoneNetName(lastCat).ToUpperInvariant(), UITheme.NeonCyan), theme.Small);
                    ry += 26f;
                }
                Rect row = new Rect(0, ry, area.width - 20, rowH - 2);
                theme.Fill(row, new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.05f));
                bool busy = StationSim.PhoneBusy(t);
                GUI.Label(new Rect(row.x + 8, row.y + 5, row.width - 160, 20), t.Phone.Id + (busy ? UITheme.Colored("   занято", UITheme.Amber) : ""), theme.Small);
                if (GUI.Button(new Rect(row.xMax - 140, row.y + 2, 136, 24), "Позвонить", theme.ButtonPrimary))
                {
                    Toast(Sim.CallPhone(me, m, t.Phone.Id));
                    game.Sound.Click();
                }
                ry += rowH;
            }
            GUI.EndScrollView();
            if (book.Count == 0) GUI.Label(new Rect(area.x + 6, area.y + 6, area.width, 20), UITheme.Colored("Некому позвонить.", UITheme.Dim), theme.Small);
        }
    }
}
