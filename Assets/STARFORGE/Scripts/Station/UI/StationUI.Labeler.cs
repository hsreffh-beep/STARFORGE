using UnityEngine;

namespace Starforge
{
    /// <summary>The hand labeler's text prompt (BM attack_self: "Label text?").</summary>
    public partial class StationUI
    {
        ItemEntity openLabeler;
        string labelerText = "";

        public void OpenLabeler(ItemEntity e)
        {
            if (e.On) { Toast(game.Sim.SetLabeler(game.Sim.Player, e, false, null)); return; }
            openLabeler = e;
            labelerText = e.Text ?? "";
        }

        void DrawLabeler(StationSim sim)
        {
            ItemEntity e = openLabeler;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openLabeler = null; return; }
            Rect r = new Rect((W - 420) * 0.5f, 140, 420, 170);
            r = Movable("labeler0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, e.Def.name, UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openLabeler = null; return; }
            GUI.Label(new Rect(r.x + 16, r.y + 48, r.width - 32, 22), "Текст этикетки (осталось этикеток: " + sim.LabelsLeft(e) + ")", theme.Label);
            labelerText = GUI.TextField(new Rect(r.x + 16, r.y + 74, r.width - 32, 26), labelerText ?? "", StationSim.LabelTextMax, theme.Field);
            if (GUI.Button(new Rect(r.x + 16, r.y + 112, r.width - 32, 34), "Включить", theme.ButtonPrimary)) { Toast(sim.SetLabeler(me, e, true, labelerText)); openLabeler = null; }
        }
    }
}
