using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The crafting window for sheets (Z on metal) and the hint that follows a dragged person.</summary>
    public partial class StationUI
    {
        ItemEntity craftItem;

        public void OpenCraft(ItemEntity sheet) { craftItem = sheet; game.Sound.Whoosh(); }
        public void CloseCraft() { craftItem = null; }

        void DrawCraft(StationSim sim)
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            CrewMember me = sim.Player;
            if (craftItem.Holder != me || craftItem.Amount <= 0) { craftItem = null; return; }
            List<CraftRecipe> rs = sim.RecipesFor(craftItem);
            Color acc = new Color(1f, 0.72f, 0.26f);
            Rect r = new Rect((W - 520) * 0.5f, H * 0.22f, 520, 96 + rs.Count * 74);
            Block(r);
            DrawStyle(glowStyle2, new Rect(r.x - 16, r.y - 16, r.width + 32, r.height + 32), new Color(acc.r, acc.g, acc.b, 0.25f));
            DrawStyle(plateStyle, r, new Color(0.02f, 0.035f, 0.06f, 0.94f));
            DrawStyle(frameStyle, r, acc);
            Scanlines(r, 0.035f);
            GUI.Label(new Rect(r.x + 20, r.y + 12, r.width - 80, 26), Spaced("КРАФТ") + UITheme.Colored("   " + craftItem.Def.name + " × " + craftItem.Amount, UITheme.Dim), holoHead);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 10, 28, 28), "✕", theme.ButtonGhost)) { craftItem = null; return; }
            theme.Fill(new Rect(r.x + 20, r.y + 44, r.width - 40, 1), new Color(acc.r, acc.g, acc.b, 0.5f));
            float y = r.y + 56;
            foreach (CraftRecipe rc in rs)
            {
                CraftRecipe rec = rc;
                ItemDef d = sim.Content.ItemLike(rec.Result);
                Rect row = new Rect(r.x + 20, y, r.width - 40, 64);
                DrawStyle(plateStyle, row, new Color(0.05f, 0.08f, 0.12f, 0.9f));
                if (d != null) theme.Sprite(new Rect(row.x + 8, row.y + 8, 48, 48), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(row.x + 66, row.y + 8, 220, 22), "<b>" + rec.Name + "</b>", holoLabel);
                GUI.Label(new Rect(row.x + 66, row.y + 32, 220, 20), UITheme.Colored(rec.Cost + " лист → " + rec.Yield + " шт.", UITheme.Dim), holoSmall);
                int[] amounts = { 1, 5, 10, -1 };
                float bx = row.xMax - 4 * 52 - 4;
                for (int i = 0; i < amounts.Length; i++)
                {
                    int times = amounts[i] < 0 ? craftItem.Amount / rec.Cost : amounts[i];
                    bool can = craftItem.Amount >= rec.Cost * Mathf.Max(1, times) && times > 0;
                    GUI.enabled = can;
                    if (HoloButton("craft" + rec.Name + i, new Rect(bx + i * 52, row.y + 14, 48, 36), amounts[i] < 0 ? "ВСЕ" : "×" + amounts[i], acc))
                    {
                        ItemEntity sheet = craftItem;
                        game.StartAction("Мастерите: " + rec.Name.ToLower(), rec.Time * Mathf.Min(times, 6), () => Toast(sim.Craft(me, sheet, rec, times)));
                    }
                    GUI.enabled = true;
                }
                y += 74;
            }
            GUI.Label(new Rect(r.x + 20, r.yMax - 30, r.width - 40, 20), UITheme.Colored("Прутья по космосу — решётка; плитка по решётке — покрытие, по покрытию — пол.", UITheme.Dim), holoSmall);
        }

        void DrawDragGhost()
        {
            Vector2 m = Event.current.mousePosition;
            string hint = game.DragHint ?? "Сюда нельзя";
            CrewMember t = game.DragPerson;
            Vector2 size = theme.Label.CalcSize(new GUIContent(hint));
            Rect r = new Rect(m.x + 18, m.y + 10, Mathf.Max(size.x, 120) + 70, 44);
            theme.Fill(r, new Color(0.02f, 0.04f, 0.07f, 0.88f));
            theme.Fill(new Rect(r.x, r.y, 3, r.height), game.DragHint != null ? UITheme.Teal : UITheme.Red);
            Sprite[] f = CharacterSprites.ForCrew(t);
            if (f != null && f.Length > 0) theme.Sprite(new Rect(r.x + 8, r.y + 4, 36, 36), f[0]);
            GUI.Label(new Rect(r.x + 52, r.y + 4, r.width - 56, 18), "<b>" + t.FirstName + "</b>", theme.Small);
            GUI.Label(new Rect(r.x + 52, r.y + 22, r.width - 56, 18), UITheme.Colored(hint, game.DragHint != null ? UITheme.Teal : UITheme.Red), theme.Small);
        }
    }
}
