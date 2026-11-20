using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The blueprint tool (StationSim.Blueprints): K opens a palette of what to plan (wall, floor, window, grille, take
    /// down); with one picked, the left button held paints it over the tiles the cursor passes, the right button rubs a
    /// blueprint out. The engineers pick the jobs up from their board; a player holding the material builds one by
    /// clicking it with the tool closed. Esc or K closes the tool.
    /// </summary>
    public partial class StationUI
    {
        public string BlueprintTool;   // the kind being painted (null: the tool is closed)
        Int2 lastPainted = new Int2(-9999, -9999);
        string lastPaintNote;

        public void ToggleBlueprints()
        {
            BlueprintTool = BlueprintTool == null ? "wall" : null;
            Toast(BlueprintTool == null ? "Чертежи закрыты." : "Чертежи: ЛКМ - разметить, ПКМ - стереть, K или Esc - закрыть.");
        }

        /// <summary>The map click while the tool is open. True: used.</summary>
        public bool BlueprintClick(bool leftHeld, bool rightDown, Int2 cell)
        {
            if (BlueprintTool == null || Sim == null) return false;
            if (rightDown) { if (Sim.RemoveBlueprint(cell)) game.Sound.Click(); return true; }
            if (!leftHeld) { lastPainted = new Int2(-9999, -9999); return false; }
            if (cell == lastPainted) return true;
            lastPainted = cell;
            string why = Sim.PlaceBlueprint(Sim.Player, BlueprintTool, cell);
            if (why != null && why != lastPaintNote) Toast(why);
            lastPaintNote = why;
            return true;
        }

        void DrawBlueprintPanel(StationSim sim)
        {
            if (BlueprintTool == null) return;
            float h = 92f + StationSim.BlueprintKinds.Length * 30f;
            Rect r = new Rect(W - 300f, 140f, 280f, h);
            r = Movable("blueprints", r);
            theme.Panel(r, "Чертежи", Enamel.Teal);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { BlueprintTool = null; return; }
            float y = r.y + 46f;
            foreach (BlueprintKind k in StationSim.BlueprintKinds)
            {
                string cost = k.Material != null ? k.MaterialName + " ×" + k.Amount : "листы остаются";
                if (GUI.Button(new Rect(r.x + 12, y, r.width - 24, 26), k.Name + "   " + UITheme.Colored(cost, UITheme.Dim), BlueprintTool == k.Id ? theme.TabActive : theme.Tab)) BlueprintTool = k.Id;
                y += 30f;
            }
            int n = sim.Blueprints.Count;
            GUI.Label(new Rect(r.x + 12, y + 4, r.width - 24, 40), UITheme.Colored(n == 0 ? "Разметьте тайлы: инженеры принесут материал и построят." : "Размечено: " + n + ". Строят инженеры с доски задач.", UITheme.Dim), theme.Small);
        }
    }
}
