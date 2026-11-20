using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The identification console window (BM card_mod tgui): the authorisation line, the card slot (put in, ask the person
    /// at the desk, give back), the name and assignment on the card, single accesses by region with "all" and "none",
    /// job templates, termination.
    /// </summary>
    public partial class StationUI
    {
        int idRegion = 1;
        bool idJobsTab;
        Vector2 idScroll;
        string idName = "", idAssign = "";
        ItemEntity idEditing;

        void DrawIdConsole(Machine m, Rect b)
        {
            CrewMember me = Sim.Player;
            List<int> regions = Sim.IdRegions(me);
            bool full = Sim.IdFullRights(me);
            string rights = full ? UITheme.Colored("все регионы", UITheme.Teal) : regions.Count > 0 ? UITheme.Colored("режим отдела: " + RegionRu(regions[0]), UITheme.Amber) : UITheme.Colored("нет прав (нужен доступ «Изменение ID» или должность главы)", UITheme.Red);
            GUI.Label(new Rect(b.x, b.y, b.width, 20), "Авторизация: <b>" + me.Name + "</b> · " + rights, theme.Label);
            float y = b.y + 26;

            // the slot
            ItemEntity card = Sim.IdSlot(m);
            Rect left = new Rect(b.x, y, 240, b.yMax - y);
            theme.BoxLight(left);
            float ly = left.y + 8;
            if (card == null)
            {
                GUI.Label(new Rect(left.x + 8, ly, left.width - 16, 20), "<b>Слот пуст</b>", theme.Small);
                ly += 24;
                ItemEntity held = me.HeldItem;
                GUI.enabled = held != null && held.Def.kind == "id";
                if (GUI.Button(new Rect(left.x + 8, ly, left.width - 16, 28), "Вставить карту из руки", theme.ButtonPrimary)) Toast(Sim.IdInsert(me, m, held));
                GUI.enabled = true;
                ly += 34;
                GUI.Label(new Rect(left.x + 8, ly, left.width - 16, 20), "У стойки:", theme.Small);
                ly += 22;
                foreach (CrewMember c in Sim.Crew)
                {
                    if (c == me || c.IsSilicon || c.Dead || (c.Position - m.Center).magnitude > 4f || c.IdCard == null) continue;
                    if (GUI.Button(new Rect(left.x + 8, ly, left.width - 16, 26), "Попросить карту: " + c.FirstName, theme.Button)) { string r = Sim.IdRequestCard(me, c, m); if (r != null) Toast(r); }
                    ly += 30;
                    if (ly > left.yMax - 30) break;
                }
                GUI.Label(new Rect(b.x + 252, y + 6, b.width - 252, 80), UITheme.Colored("Вставьте карту, которую нужно изменить: свою из руки или попросите карту у того, кто стоит у стойки. После правки карта вернётся владельцу.", UITheme.Dim), LeftSmall());
                return;
            }
            if (idEditing != card) { idEditing = card; idName = card.Registered ?? ""; idAssign = card.Assignment ?? ""; }
            CrewMember owner = Sim.CardOwner(card);
            GUI.Label(new Rect(left.x + 8, ly, left.width - 16, 20), "<b>" + (card.Registered ?? card.Def.name) + "</b>", theme.Small);
            ly += 20;
            GUI.Label(new Rect(left.x + 8, ly, left.width - 16, 20), UITheme.Colored((card.Assignment ?? "без должности") + " · доступов " + (card.Access != null ? card.Access.Count : 0), UITheme.Dim), theme.Small);
            ly += 26;
            GUI.Label(new Rect(left.x + 8, ly, 60, 20), "Имя:", theme.Small);
            idName = GUI.TextField(new Rect(left.x + 8, ly + 18, left.width - 16, 24), idName, 40, theme.Field);
            ly += 46;
            GUI.Label(new Rect(left.x + 8, ly, 100, 20), "Должность:", theme.Small);
            idAssign = GUI.TextField(new Rect(left.x + 8, ly + 18, left.width - 16, 24), idAssign, 40, theme.Field);
            ly += 48;
            GUI.enabled = full;
            if (GUI.Button(new Rect(left.x + 8, ly, left.width - 16, 26), "Записать имя и должность", theme.Button))
            {
                card.Registered = idName.Trim().Length > 0 ? idName.Trim() : card.Registered;
                card.Assignment = idAssign.Trim();
                Toast("Карта перезаписана.");
            }
            ly += 32;
            if (GUI.Button(new Rect(left.x + 8, ly, left.width - 16, 26), "Уволить", theme.ButtonDanger)) { string r = Sim.IdTerminate(me, card); Toast(r ?? "Карта аннулирована."); }
            GUI.enabled = true;
            if (GUI.Button(new Rect(left.x + 8, left.yMax - 36, left.width - 16, 28), owner != null && owner != me ? "Вернуть карту: " + owner.FirstName : "Забрать карту", theme.ButtonPrimary)) { Toast(Sim.IdEject(me, m)); idEditing = null; return; }

            // accesses or jobs
            Rect right = new Rect(b.x + 252, y, b.width - 252, b.yMax - y);
            if (GUI.Button(new Rect(right.x, right.y, 120, 26), "Доступы", !idJobsTab ? theme.TabActive : theme.Tab)) idJobsTab = false;
            if (GUI.Button(new Rect(right.x + 124, right.y, 120, 26), "Должности", idJobsTab ? theme.TabActive : theme.Tab)) idJobsTab = true;
            float ry = right.y + 32;
            if (idJobsTab) { DrawIdJobs(me, card, full, new Rect(right.x, ry, right.width, right.yMax - ry)); return; }
            AccessRegion[] all = StationSim.AccessRegions;
            float rw = Mathf.Min(110f, (right.width - 4 * 6) / 7f);
            for (int i = 0; i < all.Length; i++)
            {
                bool may = regions.Contains(all[i].code);
                if (GUI.Button(new Rect(right.x + i * (rw + 4), ry, rw, 26), all[i].ru, idRegion == all[i].code ? theme.TabActive : (may ? theme.Tab : theme.Button))) idRegion = all[i].code;
            }
            ry += 32;
            AccessRegion reg = System.Array.Find(all, x => x.code == idRegion) ?? (all.Length > 0 ? all[0] : null);
            if (reg == null) return;
            bool canRegion = regions.Contains(reg.code);
            GUI.enabled = canRegion;
            if (GUI.Button(new Rect(right.x, ry, 110, 26), "Все", theme.Button)) Sim.IdSetRegion(me, card, reg, true);
            if (GUI.Button(new Rect(right.x + 114, ry, 110, 26), "Никаких", theme.Button)) Sim.IdSetRegion(me, card, reg, false);
            GUI.enabled = true;
            if (!canRegion) GUI.Label(new Rect(right.x + 232, ry + 5, right.width - 232, 20), UITheme.Colored("Этот регион вам не подчиняется.", UITheme.Amber), theme.Small);
            ry += 32;
            float cw = (right.width - 6) / 2f;
            for (int i = 0; i < reg.ids.Length; i++)
            {
                int a = reg.ids[i];
                bool has = card.Access != null && card.Access.Has(a);
                GUI.enabled = canRegion && Sim.IdCanEdit(me, a);
                if (GUI.Button(new Rect(right.x + (i % 2) * (cw + 6), ry + (i / 2) * 30, cw, 26), (has ? "✓ " : "  ") + StationSim.AccessName(a), has ? theme.ButtonPrimary : theme.Button))
                { Sim.IdSetAccess(me, card, a, !has); game.Sound.Click(); }
                GUI.enabled = true;
            }
        }

        void DrawIdJobs(CrewMember me, ItemEntity card, bool full, Rect r)
        {
            List<JobDef> jobs = game.Catalog.Jobs.FindAll(j => full || (me.Job != null && me.Job.head && j.department == me.Department && !j.head));
            if (!full) GUI.Label(new Rect(r.x, r.y, r.width, 20), UITheme.Colored("Режим отдела: только должности вашего отдела, доступы только вашего региона.", UITheme.Amber), theme.Small);
            float top = full ? r.y : r.y + 24;
            Rect view = new Rect(r.x, top, r.width, r.yMax - top);
            float cw = (view.width - 24) / 3f;
            idScroll = GUI.BeginScrollView(view, idScroll, new Rect(0, 0, view.width - 20, ((jobs.Count + 2) / 3) * 28));
            for (int i = 0; i < jobs.Count; i++)
            {
                JobDef j = jobs[i];
                if (GUI.Button(new Rect((i % 3) * (cw + 2), (i / 3) * 28, cw, 26), j.name, card.Assignment == j.name ? theme.TabActive : theme.Button))
                {
                    string res = Sim.IdApplyJob(me, card, j);
                    if (res != null) Toast(res); else { idAssign = j.name; game.Sound.Click(); }
                }
            }
            GUI.EndScrollView();
        }

        static string RegionRu(int code)
        {
            foreach (AccessRegion r in StationSim.AccessRegions) if (r.code == code) return r.ru;
            return "?";
        }
    }
}
