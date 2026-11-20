using UnityEngine;

namespace Starforge
{
    /// <summary>The boss bar: when a megafauna is after the player, its name and health across the top of the screen,
    /// with the lost part draining after the hit (BM shows megafauna health in their examine and the crusher's hud).</summary>
    public partial class StationUI
    {
        float bossShown = -1f, bossGhost = 1f;
        Creature bossLast;

        void DrawBossBar(StationSim sim)
        {
            Creature b = sim.BossOnPlayer;
            if (b == null && sim.MirrorMode && sim.Player != null)   // a network client: the nearest awake boss
                foreach (Creature cr in sim.Creatures)
                    if (!cr.Dead && cr.Kind == "fauna" && StationSim.IsMegafauna(cr.Type) && (cr.Position - sim.Player.Position).magnitude < 12f) { b = cr; break; }
            if (b != null && (b.Dead || (sim.Player != null && (b.Position - sim.Player.Position).magnitude > 24f))) b = null;
            if (b != null) bossLast = b;
            bossShown = Mathf.MoveTowards(bossShown < 0f ? 0f : bossShown, b != null ? 1f : 0f, Time.deltaTime * 3f);
            if (bossShown <= 0.01f || bossLast == null) return;
            FaunaDef d = StationSim.FaunaOf(bossLast.Type);
            if (d == null) return;
            float hp = Mathf.Clamp01(bossLast.Health / Mathf.Max(1f, d.health));
            bossGhost = bossGhost < hp ? hp : Mathf.MoveTowards(bossGhost, hp, Time.deltaTime * 0.12f);
            float w = Mathf.Min(620f, W * 0.5f), x = (W - w) / 2f, y = 14f - (1f - bossShown) * 40f;
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, bossShown);
            theme.Fill(new Rect(x - 6f, y - 4f, w + 12f, 40f), new Color(0f, 0f, 0f, 0.55f * bossShown));
            GUI.Label(new Rect(x, y, w, 20f), "<b>" + Capital(bossLast.Label) + "</b>", theme.Center);
            Rect bar = new Rect(x, y + 22f, w, 9f);
            theme.Fill(bar, Enamel.RecessLow);
            theme.Fill(new Rect(bar.x, bar.y, bar.width * bossGhost, bar.height), Enamel.Amber);
            float pulse = bossLast.Telegraph > 0f ? 0.5f + 0.5f * Mathf.Sin(Time.time * 30f) : 0f;
            theme.Fill(new Rect(bar.x, bar.y, bar.width * hp, bar.height), Color.Lerp(Enamel.Red, Color.white, pulse * 0.6f));
            theme.Fill(new Rect(bar.x, bar.y, bar.width * hp, 1f), Color.Lerp(Enamel.Red, Color.white, 0.4f));
            for (int k = 1; k < 10; k++) theme.Fill(new Rect(bar.x + bar.width * k / 10f, bar.y, 1f, bar.height), new Color(0f, 0f, 0f, 0.45f));
            GUI.color = old;
        }

    }
}
