using UnityEngine;

namespace Starforge
{
    /// <summary>The remote signaler (BM tgui Signaler): frequency 120.1–159.9 in odd steps, code 1–100, Send.</summary>
    public partial class StationUI
    {
        ItemEntity openSignaler;

        public void OpenSignaler(ItemEntity e) { openSignaler = e; }

        void DrawSignaler(StationSim sim)
        {
            ItemEntity e = openSignaler;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openSignaler = null; return; }
            Rect r = new Rect((W - 420) * 0.5f, 120, 420, 230);
            r = Movable("signaler0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, e.Def.name, UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openSignaler = null; return; }
            float y = r.y + 50;
            GUI.Label(new Rect(r.x + 16, y + 4, 100, 22), "Частота", theme.Label);
            int[] fsteps = { -10, -2, 2, 10 };
            string[] fl = { "−1", "−0.2", "+0.2", "+1" };
            for (int k = 0; k < 4; k++)
                if (GUI.Button(new Rect(r.x + 110 + k * 46 + (k >= 2 ? 90 : 0), y, 42, 26), fl[k], theme.Button)) e.SigFreq = Mathf.Clamp(e.SigFreq + fsteps[k], 1201, 1599) | 1;
            GUI.Label(new Rect(r.x + 206, y + 4, 86, 22), "<b>" + StationSim.FormatFreq(e.SigFreq) + "</b>", theme.Label);
            y += 40;
            GUI.Label(new Rect(r.x + 16, y + 4, 100, 22), "Код", theme.Label);
            int[] csteps = { -10, -1, 1, 10 };
            string[] cl = { "−10", "−1", "+1", "+10" };
            for (int k = 0; k < 4; k++)
                if (GUI.Button(new Rect(r.x + 110 + k * 46 + (k >= 2 ? 90 : 0), y, 42, 26), cl[k], theme.Button)) e.SigCode = Mathf.Clamp(e.SigCode + csteps[k], 1, 100);
            GUI.Label(new Rect(r.x + 206, y + 4, 86, 22), "<b>" + e.SigCode + "</b>", theme.Label);
            y += 46;
            if (GUI.Button(new Rect(r.x + 16, y, r.width - 32, 34), "Отправить сигнал", theme.ButtonPrimary)) { Toast(sim.SendSignal(me, e.SigFreq, e.SigCode)); game.Sound.Click(); }
            GUI.Label(new Rect(r.x + 16, y + 40, r.width - 32, 40), UITheme.Colored("Аномалию гасит сигнал на её частоте и коде — их показывает анализатор, если кликнуть им по аномалии.", UITheme.Dim), theme.Small);
        }
    }
}
