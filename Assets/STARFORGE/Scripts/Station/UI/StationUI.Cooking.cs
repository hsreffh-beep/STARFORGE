using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The kitchen windows: the microwave (what is inside, cook, eject, dirt) and the BM recipe book — the food
    /// crafting menu by category, each recipe with what it takes and what is missing around you, made in one click.
    /// </summary>
    public partial class StationUI
    {
        public bool ShowRecipes;
        string recipeCat;
        Vector2 recipeScroll;
        string recipeNote;
        bool recipesReadyOnly, recipesCraft;

        void DrawMicrowave(Machine m, Rect b)
        {
            float y = b.y;
            string state = m.Cooking > 0f ? UITheme.Colored("работает: " + Mathf.CeilToInt(m.Cooking) + " с", UITheme.Amber)
                         : m.Dirty >= StationSim.MicrowaveMaxDirt ? UITheme.Colored("вся в грязи — отмойте мылом, тряпкой или очистителем", UITheme.Red)
                         : UITheme.Colored("готова", UITheme.Green);
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Состояние:</b> " + state + UITheme.Colored("   грязь " + m.Dirty + "%", UITheme.Dim), theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Внутри</b> (" + m.Contents.Count + "/" + StationSim.MicrowaveCapacity + "):", theme.Label);
            y += 22;
            if (m.Contents.Count == 0) { GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Пусто. Кликните по печи с едой в руке, чтобы положить её внутрь.", UITheme.Dim), LeftSmall()); y += 22; }
            foreach (ItemEntity e in m.Contents)
            {
                theme.Sprite(new Rect(b.x, y, 24, 24), ContentDB.Instance.ItemSprite(e.Def));
                string to = StationSim.IsSnack(e.Def) ? (Kitchen.Cooked(e.Def.type) != null ? "→ " + NameOf(Kitchen.Cooked(e.Def.type)) : UITheme.Colored("→ подгорит", UITheme.Red)) : e.Chem != null ? "→ нагреется" : "";
                GUI.Label(new Rect(b.x + 30, y + 2, b.width - 30, 20), e.Def.name + "  " + UITheme.Colored(to, UITheme.Dim), LeftSmall());
                y += 26;
            }
            y += 8;
            GUI.enabled = m.Cooking <= 0f && m.Contents.Count > 0;
            if (GUI.Button(new Rect(b.x, y, 160, 30), "Готовить", theme.Button)) { recipeNote = null; Toast(Sim.MicrowaveStart(Sim.Player, m)); }
            if (GUI.Button(new Rect(b.x + 170, y, 160, 30), "Достать всё", theme.Button)) { Sim.MicrowaveEject(m); Sim.Sfx("button", m.Center); }
            GUI.enabled = true;
        }

        static string NameOf(string type)
        {
            ItemDef d = ContentDB.Instance.Item(type);
            return d != null ? d.name : type.Substring(type.LastIndexOf('/') + 1);
        }

        void DrawRecipesButton(StationSim sim)
        {
            // after the antagonist button: InteQ is 120 wide, the bloodsucker one 150 (both start at 390)
            Rect b = new Rect(sim.Player.Antag == null ? 390 : sim.Player.Antag.Vamp != null ? 550 : 520, 14, 120, 30);
            Color acc = new Color(1f, 0.72f, 0.26f);
            theme.Fill(b, new Color(0.16f, 0.1f, 0.02f, 0.9f));
            theme.Fill(new Rect(b.x, b.yMax - 2, b.width, 2), acc);
            Block(b);
            if (GUI.Button(b, UITheme.Colored("Крафт", new Color(1f, 0.85f, 0.55f)), theme.Center))
            {
                ShowRecipes = !ShowRecipes;
                if (ShowRecipes) { recipesCraft = true; recipeCat = null; recipeScroll = Vector2.zero; }
            }
        }

        void DrawRecipes(StationSim sim)
        {
            CrewMember me = sim.Player;
            Rect r = new Rect((W - 960) * 0.5f, 70, 960, Mathf.Min(H - 140, 660));
            r = UIKit.Movable("cooking0", r, 36f, 268f, W, H);
            Color acc = new Color(1f, 0.72f, 0.26f);
            theme.BeginCyber();
            theme.CyberPanel(r, recipesCraft ? "Крафт" : "Книга рецептов", recipesCraft ? UITheme.NeonCyan : acc, "CRAFT :: " + (recipesCraft ? Crafting.Recipes.Length : Kitchen.Recipes.Length) + " RECIPES");
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 260, r.y + 8, 100, 24), "Кухня", recipesCraft ? theme.Tab : theme.TabActive)) { recipesCraft = false; recipeCat = null; recipeScroll = Vector2.zero; }
            if (GUI.Button(new Rect(r.xMax - 156, r.y + 8, 100, 24), "Крафт", recipesCraft ? theme.TabActive : theme.Tab)) { recipesCraft = true; recipeCat = null; recipeScroll = Vector2.zero; }
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowRecipes = false; theme.EndCyber(); return; }
            FoodRecipe[] book = recipesCraft ? Crafting.Recipes : Kitchen.Recipes;
            List<string> cats = new List<string>();
            foreach (FoodRecipe fr in book) if (!cats.Contains(fr.category)) cats.Add(fr.category);
            cats.Sort();
            if ((recipeCat == null || !cats.Contains(recipeCat)) && cats.Count > 0) recipeCat = cats[0];
            float y = r.y + 44;
            for (int i = 0; i < cats.Count; i++)
                if (GUI.Button(new Rect(r.x + 12 + (i % 6) * 156, y + (i / 6) * 28, 152, 25), cats[i], recipeCat == cats[i] ? theme.TabActive : theme.Tab)) { recipeCat = cats[i]; recipeScroll = Vector2.zero; }
            y += ((cats.Count + 5) / 6) * 28 + 4;
            recipesReadyOnly = GUI.Toggle(new Rect(r.x + 12, y, 400, 22), recipesReadyOnly, recipesCraft ? " только то, что можно собрать из того, что рядом" : " только то, что можно приготовить из того, что рядом", theme.Small);
            y += 26;
            List<ItemEntity> near = sim.Surroundings(me);
            List<FoodRecipe> list = new List<FoodRecipe>();
            List<List<string>> missing = new List<List<string>>();
            foreach (FoodRecipe fr in book)
            {
                if (fr.category != recipeCat) continue;
                List<string> miss = sim.RecipeMissing(fr, near);
                if (recipesReadyOnly && miss.Count > 0) continue;
                list.Add(fr);
                missing.Add(miss);
            }
            Rect view = new Rect(r.x + 12, y, r.width - 24, r.yMax - y - 40);
            recipeScroll = GUI.BeginScrollView(view, recipeScroll, new Rect(0, 0, view.width - 20, list.Count * 62));
            float iy = 0;
            for (int i = 0; i < list.Count; i++)
            {
                FoodRecipe fr = list[i];
                ItemDef d = ContentDB.Instance.ItemLike(fr.result);
                if (d != null) theme.Sprite(new Rect(2, iy + 6, 44, 44), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(54, iy + 2, view.width - 220, 20), "<b>" + fr.name + "</b>", theme.Small);
                List<string> parts = new List<string>();
                foreach (RecipeItem ri in fr.items) parts.Add(NameOf(ri.type) + (ri.amount > 1 ? " ×" + ri.amount : ""));
                foreach (ReagentAmount ra in fr.reagents) { ReagentDef rd = Chem.Get(ra.id); parts.Add((rd != null ? rd.name : ra.id) + " " + ra.amount + " ед."); }
                foreach (string t in fr.tools) parts.Add("инструмент: " + (t.StartsWith("/") ? NameOf(t) : t));
                GUI.Label(new Rect(54, iy + 20, view.width - 220, 20), UITheme.Colored(string.Join(", ", parts.ToArray()), UITheme.Dim), Mini(theme.Small));
                if (missing[i].Count > 0) GUI.Label(new Rect(54, iy + 38, view.width - 220, 20), UITheme.Colored("не хватает: " + string.Join(", ", missing[i].ToArray()), UITheme.Amber), Mini(theme.Small));
                GUI.enabled = missing[i].Count == 0 && game.CanQueueAction;
                if (GUI.Button(new Rect(view.width - 150, iy + 14, 120, 30), fr.craft ? "Собрать" : "Приготовить", theme.Button))
                {
                    FoodRecipe pick = fr;
                    game.StartAction((fr.craft ? "Собираем: " : "Готовим: ") + fr.name, Mathf.Max(0.5f, fr.time / 10f), () => { recipeNote = Sim.CraftFood(Sim.Player, pick); });
                }
                GUI.enabled = true;
                iy += 62;
            }
            GUI.EndScrollView();
            string foot = recipeNote ?? (recipesCraft ? "Детали и инструменты берутся из рук и с клеток вокруг вас; инструменты не тратятся." : "Ингредиенты берутся из рук и с клеток вокруг вас (столы тоже), жидкости — из открытых ёмкостей рядом.");
            GUI.Label(new Rect(r.x + 12, r.yMax - 32, r.width - 24, 22), UITheme.Colored(foot, recipeNote != null ? UITheme.NeonCyan : UITheme.Dim), LeftSmall());
            theme.EndCyber();
        }
    }
}
