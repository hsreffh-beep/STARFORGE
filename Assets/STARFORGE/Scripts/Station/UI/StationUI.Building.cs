using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The crafting window for sheets (Z on metal) and the hint that follows a dragged person.</summary>
    public partial class StationUI
    {
        ItemEntity craftItem;

        public void OpenCraft(ItemEntity sheet) { craftItem = sheet; craftOpenedAt = 0f; craftSearch = ""; game.Sound.Whoosh(); }
        public void CloseCraft() { craftItem = null; }

        string craftCat = "", craftSearch = "";
        Vector2 craftScroll;
        float craftOpenedAt;

        /// <summary>The stack crafting window (BM stack recipes): categories as tabs, a search line, every recipe with its
        /// cost; items come out ×1 / ×5 / ×10 / all, structures are built in front of you.</summary>
        void DrawCraft(StationSim sim)
        {
            CrewMember me = sim.Player;
            if (craftItem.Holder != me || craftItem.Amount <= 0) { craftItem = null; return; }
            List<CraftRecipe> all = sim.RecipesFor(craftItem);
            List<string> cats = new List<string> { "" };
            foreach (CraftRecipe rc in all) if (!cats.Contains(rc.Category)) cats.Add(rc.Category);
            if (!cats.Contains(craftCat)) craftCat = "";
            Rect r = new Rect((W - 640) * 0.5f, Mathf.Max(40f, H * 0.12f), 640, Mathf.Min(H - 160f, 640f));
            r = Movable("building0", r);   // drag it by its title out of the way (StationUI.Movable)
            Matrix4x4 keep = GUI.matrix;
            if (craftOpenedAt <= 0f) craftOpenedAt = Time.unscaledTime;
            PopIn(craftOpenedAt, r.center);
            theme.BeginCyber();
            Color acc = UITheme.NeonYellow;
            theme.CyberPanel(r, "Крафт · " + craftItem.Def.name + " × " + craftItem.Amount, acc, all.Count + " РЕЦЕПТОВ");
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { craftItem = null; craftOpenedAt = 0f; theme.EndCyber(); GUI.matrix = keep; return; }
            float y = r.y + 46;
            float cx = r.x + 14;
            foreach (string cat in cats)
            {
                string label = cat == "" ? "Все" : char.ToUpperInvariant(cat[0]) + cat.Substring(1);
                float bw = Mathf.Max(60f, theme.Small.CalcSize(new GUIContent(label)).x + 22f);
                if (cx + bw > r.xMax - 14) { cx = r.x + 14; y += 28; }
                if (GUI.Button(new Rect(cx, y, bw, 24), label, craftCat == cat ? theme.TabActive : theme.Tab)) { craftCat = cat; craftScroll = Vector2.zero; }
                cx += bw + 4;
            }
            y += 30;
            GUI.Label(new Rect(r.x + 14, y + 4, 60, 20), UITheme.Colored("ПОИСК", UITheme.Dim), theme.CyberMono);
            craftSearch = GUI.TextField(new Rect(r.x + 70, y, r.width - 84, 24), craftSearch, 40, theme.Field);
            y += 32;
            string q = craftSearch.Trim().ToLowerInvariant();
            List<CraftRecipe> rs = all.FindAll(x => (craftCat == "" || x.Category == craftCat) && (q.Length == 0 || x.Name.ToLowerInvariant().Contains(q)));
            Rect view = new Rect(r.x + 10, y, r.width - 20, r.yMax - y - 34);
            craftScroll = GUI.BeginScrollView(view, craftScroll, new Rect(0, 0, view.width - 18, Mathf.Max(view.height, rs.Count * 58f)));
            for (int n = 0; n < rs.Count; n++)
            {
                CraftRecipe rec = rs[n];
                Rect row = new Rect(0, n * 58f, view.width - 22, 54);
                if (row.yMax < craftScroll.y || row.y > craftScroll.y + view.height) continue;
                bool afford = craftItem.Amount >= rec.Cost;
                bool buildable = !rec.Structure || sim.CanBuildStructure(rec);
                theme.Fill(row, new Color(acc.r, acc.g, acc.b, afford && buildable ? 0.05f : 0.02f));
                ItemDef d = rec.Structure ? null : sim.Content.Item(rec.Result) ?? sim.Content.ItemLike(rec.Result);
                if (d != null) theme.Sprite(new Rect(row.x + 6, row.y + 7, 40, 40), ContentDB.Instance.ItemSprite(d));
                else if (rec.Structure && buildable)
                {
                    StructureTemplate tpl = sim.TemplateFor(rec.Result);
                    Sprite sp = tpl != null && game.Atlas != null ? game.Atlas.Get(tpl.s) : null;
                    if (sp != null) theme.Sprite(new Rect(row.x + 6, row.y + 7, 40, 40), sp);
                }
                GUI.Label(new Rect(row.x + 54, row.y + 6, row.width - 300, 20), "<b>" + rec.Name + "</b>" + (rec.Structure ? UITheme.Colored("  · постройка", UITheme.Dim) : ""), theme.Small);
                string costLine = rec.Cost + " шт. → " + (rec.Structure ? "ставится перед вами" : rec.Yield + " шт.") + (rec.Time > 0.5f ? "  · " + rec.Time.ToString("0.#") + " с" : "");
                if (!buildable) costLine = "нет образца на станции — не построить";
                GUI.Label(new Rect(row.x + 54, row.y + 28, row.width - 300, 20), UITheme.Colored(costLine, buildable ? UITheme.Dim : UITheme.Amber), theme.Small);
                if (rec.Structure)
                {
                    GUI.enabled = afford && buildable && game.CanQueueAction;
                    if (rec.Result == "/obj/structure/chair/stool") StationNetDemo.Control("build", new Rect(row.xMax - 130, row.y + 12, 124, 30));
                    if (GUI.Button(new Rect(row.xMax - 130, row.y + 12, 124, 30), "Построить", theme.ButtonPrimary))
                    {
                        placeRecipe = rec; placeSheet = craftItem;   // BM-style placement: the ghost follows the cursor, a click sets it
                        craftItem = null;
                        GUI.enabled = true;
                        break;
                    }
                    GUI.enabled = true;
                    continue;
                }
                int[] amounts = { 1, 5, 10, -1 };
                float bx = row.xMax - 4 * 52;
                for (int i = 0; i < amounts.Length; i++)
                {
                    int times = amounts[i] < 0 ? craftItem.Amount / rec.Cost : amounts[i];
                    GUI.enabled = craftItem.Amount >= rec.Cost * Mathf.Max(1, times) && times > 0 && game.CanQueueAction;
                    if (GUI.Button(new Rect(bx + i * 52, row.y + 12, 48, 30), amounts[i] < 0 ? "ВСЕ" : "×" + amounts[i], theme.Button))
                    {
                        ItemEntity sheet = craftItem;
                        int t2 = times;
                        game.StartAction("Мастерите: " + rec.Name.ToLowerInvariant(), rec.Time * Mathf.Min(t2, 6), () => Toast(sim.Craft(me, sheet, rec, t2)));
                    }
                    GUI.enabled = true;
                }
            }
            GUI.EndScrollView();
            if (rs.Count == 0) GUI.Label(new Rect(view.x, view.y + 10, view.width, 22), UITheme.Colored("Ничего не найдено.", UITheme.Dim), theme.Small);
            GUI.Label(new Rect(r.x + 14, r.yMax - 28, r.width - 28, 20), UITheme.Colored("Рецепты BlueMoon. Прутья по космосу — решётка; плитка по решётке — покрытие, по покрытию — пол.", UITheme.Dim), theme.Small);
            theme.EndCyber();
            GUI.matrix = keep;
        }

        /// <summary>The dragged item under the cursor with what letting go does there (teal) or why not (red).</summary>
        void DrawItemDragGhost()
        {
            Vector2 m = Event.current.mousePosition;
            bool ok = game.DragHint != null;
            string hint = ok ? game.DragHint : (game.DragWhy ?? "Сюда нельзя");
            ItemEntity e = game.DragItem;
            GUI.color = new Color(1f, 1f, 1f, 0.85f);
            ItemPicture(new Rect(m.x - 16, m.y - 16, 32, 32), e);
            GUI.color = Color.white;
            Vector2 size = theme.Small.CalcSize(new GUIContent(hint));
            Rect r = new Rect(m.x + 20, m.y + 8, Mathf.Max(size.x, 90) + 16, 22);
            theme.Fill(r, new Color(0.02f, 0.04f, 0.07f, 0.85f));
            theme.Fill(new Rect(r.x, r.y, 3, r.height), ok ? UITheme.Teal : UITheme.Red);
            GUI.Label(new Rect(r.x + 8, r.y + 2, r.width - 10, 18), UITheme.Colored(hint, ok ? UITheme.Teal : UITheme.Red), theme.Small);
        }

        public CraftRecipe placeRecipe;
        public ItemEntity placeSheet;
        public bool Placing { get { return placeRecipe != null; } }

        /// <summary>The structure being placed: its sprite on the tile under the cursor, teal where it can stand, red where not.</summary>
        void DrawPlaceGhost()
        {
            StationSim sim = Sim;
            if (placeRecipe == null || sim == null || game.CameraRig == null) return;
            if (placeSheet == null || placeSheet.Holder != sim.Player || placeSheet.Amount < placeRecipe.Cost) { placeRecipe = null; return; }
            Camera cam = game.CameraRig.Cam;
            Vector2 w = game.MouseWorld();
            Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
            Vector3 a = cam.WorldToScreenPoint(new Vector3(cell.x, cell.y, 0f)), b = cam.WorldToScreenPoint(new Vector3(cell.x + 1, cell.y + 1, 0f));
            Rect gr = new Rect(a.x / Scale, (Screen.height - b.y) / Scale, (b.x - a.x) / Scale, (b.y - a.y) / Scale);
            bool ok = sim.CanPlaceStructureAt(sim.Player, placeRecipe, cell);
            StructureTemplate tpl = sim.TemplateFor(placeRecipe.Result);
            Sprite sp = tpl != null && game.Atlas != null ? game.Atlas.Get(tpl.s) : null;
            GUI.color = ok ? new Color(0.6f, 1f, 0.9f, 0.7f) : new Color(1f, 0.45f, 0.4f, 0.6f);
            if (sp != null) theme.Sprite(gr, sp);
            GUI.color = Color.white;
            Color edge = ok ? UITheme.Teal : UITheme.Red;
            theme.Fill(new Rect(gr.x, gr.y, gr.width, 1), edge); theme.Fill(new Rect(gr.x, gr.yMax - 1, gr.width, 1), edge);
            theme.Fill(new Rect(gr.x, gr.y, 1, gr.height), edge); theme.Fill(new Rect(gr.xMax - 1, gr.y, 1, gr.height), edge);
            GUI.Label(new Rect(gr.xMax + 6, gr.y, 260, 20), UITheme.Colored(placeRecipe.Name, edge), theme.Small);
        }

        /// <summary>A click while placing: left sets the structure on that tile (if it can stand there), right puts it away.</summary>
        internal void BeginPlacement(CrewMember me, ItemEntity sheet, CraftRecipe rec, Int2 at)
        {
            StationSim sim = Sim;
            if (!game.CanQueueAction || sheet.Amount < rec.Cost || !sim.CanPlaceStructureAt(me, rec, at)) return;
            game.StartAction("Собираете: " + rec.Name.ToLowerInvariant(), Mathf.Max(0.8f, rec.Time), () =>
            {
                if (sheet.Holder != me || !sim.CanPlaceStructureAt(me, rec, at)) return;
                sim.BuildTarget = at;
                try { string res = sim.Craft(me, sheet, rec, 1); if (res != null) Toast(res); }
                finally { sim.BuildTarget = null; }
            });
        }

        public bool PlaceClick(bool left, bool right, Int2 cell)
        {
            if (placeRecipe == null) return false;
            if (right || (Event.current != null && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)) { placeRecipe = null; return true; }
            if (!left) return false;
            StationSim sim = Sim;
            CrewMember me = sim.Player;
            if (!sim.CanPlaceStructureAt(me, placeRecipe, cell)) { Toast("Здесь не поставить."); return true; }
            CraftRecipe rec = placeRecipe; ItemEntity sheet = placeSheet; Int2 at = cell;
            if (game.NetRole == NetRole.Client) game.RequestPlacement(sheet, rec, at);
            else if (GIn.V == null) BeginPlacement(me, sheet, rec, at);
            if (sheet.Amount < rec.Cost * 2) placeRecipe = null;   // the last one: done placing
            return true;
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
