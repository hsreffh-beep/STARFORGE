using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Reagent dispensers after BM /obj/machinery/chem_dispenser: each pours its own list (chemicals, soda, booze,
    /// mutagen; the upgrade lists on fully upgraded ones, the emag list when emagged) into the container in your hand,
    /// in steps of 1–100 units. The recipe book lists what can be made from those pours, intermediates included, and
    /// pours whole batches in the right order.
    /// </summary>
    public partial class StationUI
    {
        static readonly int[] DispenseSteps = { 1, 5, 10, 15, 20, 30, 50, 100 };
        int dispenseStep = 2;
        string chemNote;
        bool dispRecipes;
        string dispSearch = "";
        Vector2 dispScroll;
        DispenserRecipe dispPick;

        void DrawChemDispenser(Machine m, Rect b)
        {
            CrewMember me = Sim.Player;
            ItemEntity beaker = me.HeldItem != null && me.HeldItem.Def.volume > 0f ? me.HeldItem : null;
            ReagentHolder h = beaker != null ? StationSim.HolderOf(beaker) : null;
            List<string> pours = DispenserBook.Pours(m);
            List<DispenserRecipe> book = DispenserBook.For(pours);

            GUI.Label(new Rect(b.x, b.y, b.width - 250, 20), "<b>" + DispenserBook.KindName(m) + "</b>  " + (beaker == null
                ? UITheme.Colored("Возьмите в руку ёмкость.", UITheme.Amber)
                : UITheme.Colored(beaker.Def.name + ": " + Mathf.RoundToInt(h.Total) + " / " + Mathf.RoundToInt(h.Volume) + " ед.", UITheme.Dim)), theme.Label);
            if (GUI.Button(new Rect(b.xMax - 244, b.y - 2, 120, 24), "Реагенты (" + pours.Count + ")", !dispRecipes ? theme.TabActive : theme.Tab)) dispRecipes = false;
            if (GUI.Button(new Rect(b.xMax - 120, b.y - 2, 120, 24), "Рецепты (" + book.Count + ")", dispRecipes ? theme.TabActive : theme.Tab)) dispRecipes = true;
            float y = b.y + 28;

            // The container: a colour bar of what is inside, then the list.
            float bottom = b.yMax - 24;
            if (h != null)
            {
                Rect bar = new Rect(b.x, bottom - 58, b.width - 130, 12);
                theme.Fill(bar, new Color(0.05f, 0.07f, 0.1f, 0.9f));
                float x = bar.x, total = Mathf.Max(h.Volume, 0.01f);
                foreach (ReagentAmount a in h.List)
                {
                    ReagentDef d = Chem.Get(a.id);
                    float w = bar.width * a.amount / total;
                    theme.Fill(new Rect(x, bar.y, w, bar.height), d != null ? d.Tint : Color.gray);
                    x += w;
                }
                if (GUI.Button(new Rect(b.xMax - 120, bar.y - 6, 120, 24), "Вылить всё", theme.ButtonDanger)) { h.Clear(); chemNote = "Ёмкость пуста."; }
                GUI.Label(new Rect(b.x, bar.yMax + 2, b.width, 40), h.List.Count == 0 ? UITheme.Colored("Пусто.", UITheme.Dim) : h.Detail(), LeftSmall());
                bottom = bar.y - 8;
            }
            if (chemNote != null) GUI.Label(new Rect(b.x, b.yMax - 20, b.width, 20), UITheme.Colored(chemNote, UITheme.Teal), LeftSmall());

            if (dispRecipes) DrawDispenserRecipes(m, beaker, h, book, new Rect(b.x, y, b.width, bottom - y));
            else DrawDispenserPours(m, beaker, h, pours, new Rect(b.x, y, b.width, bottom - y));
        }

        void DrawDispenserPours(Machine m, ItemEntity beaker, ReagentHolder h, List<string> pours, Rect b)
        {
            float y = b.y;
            GUI.Label(new Rect(b.x, y + 4, 90, 20), "Порция:", theme.Small);
            for (int i = 0; i < DispenseSteps.Length; i++)
                if (GUI.Button(new Rect(b.x + 90 + i * 52, y, 48, 26), DispenseSteps[i].ToString(), dispenseStep == i ? theme.TabActive : theme.Tab)) dispenseStep = i;
            y += 34;
            int cols = b.width > 700 ? 5 : 4;
            float colW = (b.width - (cols - 1) * 4) / cols;
            Rect view = new Rect(b.x, y, b.width, b.yMax - y);
            int rows = (pours.Count + cols - 1) / cols;
            dispScroll = GUI.BeginScrollView(view, dispScroll, new Rect(0, 0, view.width - 18, Mathf.Max(view.height, rows * 30)));
            for (int i = 0; i < pours.Count; i++)
            {
                ReagentDef d = Chem.Get(pours[i]);
                Rect r = new Rect((i % cols) * (colW + 4) - (i % cols == cols - 1 ? 18 : 0), (i / cols) * 30, colW, 26);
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
            GUI.EndScrollView();
        }

        void DrawDispenserRecipes(Machine m, ItemEntity beaker, ReagentHolder h, List<DispenserRecipe> book, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y + 3, 60, 20), "Поиск:", theme.Small);
            dispSearch = GUI.TextField(new Rect(b.x + 56, b.y, 240, 24), dispSearch, 40, theme.Field);
            string q = dispSearch.Trim().ToLowerInvariant();
            List<DispenserRecipe> shown = q.Length == 0 ? book : book.FindAll(r => Chem.Get(r.Result).name.ToLowerInvariant().Contains(q));
            float y = b.y + 30;
            float listW = Mathf.Min(300f, b.width * 0.42f);
            Rect view = new Rect(b.x, y, listW, b.yMax - y);
            dispScroll = GUI.BeginScrollView(view, dispScroll, new Rect(0, 0, listW - 18, Mathf.Max(view.height, shown.Count * 24)));
            for (int i = 0; i < shown.Count; i++)
            {
                DispenserRecipe r = shown[i];
                ReagentDef d = Chem.Get(r.Result);
                Rect row = new Rect(0, i * 24, listW - 20, 22);
                theme.Fill(new Rect(row.x, row.y, 4, row.height), d.Tint);
                string tag = r.Depth > 0 ? UITheme.Colored(" ·" + new string('·', r.Depth - 1), UITheme.Dim) : "";
                if (GUI.Button(new Rect(row.x + 5, row.y, row.width - 5, row.height), d.name + tag, dispPick == r ? theme.TabActive : theme.Tab)) dispPick = r;
            }
            GUI.EndScrollView();
            if (shown.Count == 0) GUI.Label(new Rect(b.x, y, listW, 40), UITheme.Colored("Ничего не найдено.", UITheme.Dim), LeftSmall());

            Rect info = new Rect(b.x + listW + 10, y, b.width - listW - 10, b.yMax - y);
            theme.BoxLight(info);
            if (dispPick == null || !book.Contains(dispPick))
            {
                GUI.Label(new Rect(info.x + 10, info.y + 10, info.width - 20, 60), UITheme.Colored("Выберите рецепт слева. Точками отмечены рецепты с промежуточными веществами: раздатчик сначала сделает их, потом конечное.", UITheme.Dim), LeftSmall());
                return;
            }
            DispenserRecipe p = dispPick;
            ReagentDef res = Chem.Get(p.Result);
            float iy = info.y + 8;
            GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 22), "<b>" + res.name + "</b>  " + UITheme.Colored("→ " + p.Yield.ToString("0.#") + " ед. за партию, налить " + p.Volume.ToString("0.#") + " ед.", UITheme.Dim), theme.Label);
            iy += 24;
            if (!string.IsNullOrEmpty(res.desc))
            {
                GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 34), UITheme.Colored(res.desc, UITheme.Dim), LeftSmall());
                iy += 34;
            }
            GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 18), "Порядок налива:", theme.Small);
            iy += 20;
            foreach (ReagentAmount s in p.Steps)
            {
                ReagentDef d = Chem.Get(s.id);
                theme.Fill(new Rect(info.x + 12, iy + 3, 10, 10), d != null ? d.Tint : Color.gray);
                GUI.Label(new Rect(info.x + 28, iy, info.width - 40, 18), (d != null ? d.name : s.id) + "  " + UITheme.Colored(s.amount.ToString("0.##") + " ед.", UITheme.Amber), LeftSmall());
                iy += 18;
                if (iy > info.yMax - 90) { GUI.Label(new Rect(info.x + 28, iy, 200, 18), "…", LeftSmall()); iy += 18; break; }
            }
            iy += 4;
            if (p.HeatTo > 0f) { GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 18), UITheme.Colored("Нужен нагрев до " + Mathf.RoundToInt(p.HeatTo) + " K: поставьте ёмкость в химический нагреватель.", UITheme.Amber), LeftSmall()); iy += 18; }
            if (p.CoolTo > 0f) { GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 18), UITheme.Colored("Нужно охладить ниже " + Mathf.RoundToInt(p.CoolTo) + " K.", UITheme.Amber), LeftSmall()); iy += 18; }
            if (p.Dangerous) { GUI.Label(new Rect(info.x + 10, iy, info.width - 20, 18), UITheme.Colored("Осторожно: реакция опасна (" + p.Reaction.effect + ").", UITheme.Red), LeftSmall()); iy += 18; }

            int max = DispenserBook.MaxBatches(p, h);
            float by = info.yMax - 34;
            GUI.Label(new Rect(info.x + 10, by + 4, 70, 20), "Партий:", theme.Small);
            int[] counts = { 1, 2, 5, 10 };
            for (int i = 0; i < counts.Length; i++)
            {
                GUI.enabled = h != null && counts[i] <= max;
                if (GUI.Button(new Rect(info.x + 76 + i * 50, by, 46, 26), "×" + counts[i], theme.Button)) PourRecipe(m, beaker, h, p, counts[i]);
            }
            GUI.enabled = h != null && max > 0;
            if (GUI.Button(new Rect(info.x + 76 + counts.Length * 50, by, 110, 26), "Максимум (" + max + ")", theme.ButtonPrimary)) PourRecipe(m, beaker, h, p, max);
            GUI.enabled = true;
            if (h != null && max == 0) GUI.Label(new Rect(info.x + 10, by - 20, info.width - 20, 18), UITheme.Colored("Не хватает места в ёмкости.", UITheme.Red), LeftSmall());
        }

        void PourRecipe(Machine m, ItemEntity beaker, ReagentHolder h, DispenserRecipe p, int batches)
        {
            if (h == null || batches <= 0) return;
            float before = h.Amount(p.Result);
            h.LastReaction = null;
            float put = DispenserBook.Dispense(p, h, batches);
            Sim.Sfx("tap", m.Center);
            float made = h.Amount(p.Result) - before;
            ReagentDef res = Chem.Get(p.Result);
            chemNote = "Налито " + put.ToString("0.#") + " ед. " + (made > 0.01f ? "Получено: " + res.name + " " + made.ToString("0.#") + " ед." : (p.HeatTo > 0f || p.CoolTo > 0f ? "Реакция ждёт нужной температуры." : "Реакция не пошла."));
            string fm = Sim.FoodMixtures(beaker);
            if (fm != null) chemNote += " — " + fm;
        }
    }
}
