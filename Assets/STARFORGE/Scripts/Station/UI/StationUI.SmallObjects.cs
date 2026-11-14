using UnityEngine;

namespace Starforge
{
    /// <summary>Filing cabinet (BM ui_interact: the list of papers, newest on top) and the keycard authentication device
    /// (BM tgui KeycardAuth).</summary>
    public partial class StationUI
    {
        Vector2 filingScroll;

        /// <summary>BM bookcase: which book to take off the shelf.</summary>
        void DrawBookcase(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Книг на полках: " + m.Contents.Count + UITheme.Colored("   · поставить — кликните по шкафу с книгой в руке", UITheme.Dim), theme.Label);
            Rect view = new Rect(b.x, b.y + 30, b.width, b.height - 30);
            filingScroll = GUI.BeginScrollView(view, filingScroll, new Rect(0, 0, view.width - 20, m.Contents.Count * 34));
            for (int i = 0; i < m.Contents.Count; i++)
            {
                ItemEntity e = m.Contents[i];
                if (GUI.Button(new Rect(0, i * 34, view.width - 24, 30), StationSim.BookTitle(e), theme.Button))
                {
                    string r = Sim.BookcaseTake(Sim.Player, m, e);
                    if (r != null) Toast(r);
                    break;
                }
            }
            GUI.EndScrollView();
        }

        void DrawFiling(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Внутри: " + m.Contents.Count + UITheme.Colored("   · положить — кликните по шкафу с вещью в руке (меньше обычного размера)", UITheme.Dim), theme.Label);
            Rect view = new Rect(b.x, b.y + 30, b.width, b.height - 30);
            filingScroll = GUI.BeginScrollView(view, filingScroll, new Rect(0, 0, view.width - 20, m.Contents.Count * 34));
            // newest on top, as in BM (contents.len down to 1)
            for (int i = m.Contents.Count - 1, row = 0; i >= 0; i--, row++)
            {
                ItemEntity e = m.Contents[i];
                if (GUI.Button(new Rect(0, row * 34, view.width - 24, 30), e.Label ?? e.Def.name, theme.Button))
                {
                    string r = Sim.FilingTake(Sim.Player, m, e);
                    if (r != null) Toast(r);
                    break;
                }
            }
            GUI.EndScrollView();
        }

        void DrawKeycard(Machine m, Rect b)
        {
            float y = b.y;
            CrewMember p = Sim.Player;
            ItemEntity id = p.IdCard;
            bool can = Sim.GodMode || (id != null && id.Access != null && id.Access.Has(StationSim.AccessKeycardAuth));
            GUI.Label(new Rect(b.x, y, b.width, 22), "Карта: " + (id != null ? (id.Registered ?? id.Def.name) : "нет") + (can ? "" : UITheme.Colored("   · нет доступа к устройству", UITheme.Amber)), theme.Label);
            y += 30;
            if (m.KcSource != null && Sim.Elapsed < m.KcUntil)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("Требуется подтверждение: <b>" + StationSim.KcEventName(m.KcSource.KcEvent) + "</b>", UITheme.Amber), theme.Label);
                y += 28;
                if (GUI.Button(new Rect(b.x, y, 260, 34), "Провести карту", theme.ButtonPrimary)) Toast(Sim.KeycardSwipe(p, m));
                return;
            }
            if (Sim.Elapsed < m.KcWaitUntil)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("Ожидание подтверждения с другого устройства…", UITheme.NeonCyan), theme.Label);
                return;
            }
            GUI.enabled = can && Sim.KcCanRed;
            if (GUI.Button(new Rect(b.x, y, 300, 32), "Красный код", theme.ButtonDanger)) Toast(Sim.KeycardRequest(p, m, StationSim.KcRedAlert));
            GUI.enabled = can && Sim.KcCanClearRed;
            if (GUI.Button(new Rect(b.x + 310, y, 300, 32), "Снять красный код", theme.Button)) Toast(Sim.KeycardRequest(p, m, StationSim.KcClearRed));
            y += 40;
            GUI.enabled = can;
            if (GUI.Button(new Rect(b.x, y, 610, 32), Sim.EmergencyMaintAccess ? "Отменить аварийный доступ в техтоннели" : "Аварийный доступ в техтоннели", theme.Button)) Toast(Sim.KeycardRequest(p, m, StationSim.KcMaint));
            y += 48;
            GUI.enabled = true;
            if (GUI.Button(new Rect(b.x, y, 610, 30), "Вызвать главу к другому устройству (рация командования)", theme.Button)) Toast(Sim.KeycardCallHead(p, m));
            y += 40;
            GUI.Label(new Rect(b.x, y, b.width, 60), UITheme.Colored("Событие отправляется на все остальные устройства станции и горит там 2 секунды: за это время другая карта с доступом глав должна подтвердить его. Позовите главу — он встанет у ближайшего устройства и подтвердит сам.", UITheme.Dim), theme.Small);
        }
    }
}
