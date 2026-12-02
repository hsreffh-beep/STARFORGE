using UnityEngine;

namespace Starforge
{
    /// <summary>The bot control panel (BM bot ui): on/off, patrol or stationary, and the robotics lock. A locked
    /// panel only opens for a card with robotics access; swiping an ID locks and unlocks it.</summary>
    public partial class StationUI
    {
        Creature openBot;
        float botOpenedAt;

        public void OpenBot(Creature b)
        {
            if (b == null) return;
            if (Sim != null && !Sim.BotAllowed(Sim.Player, b))
            {
                Toast("Панель бота заблокирована: нужен доступ робототехники.");
                return;
            }
            if (openBot != b) botOpenedAt = Time.unscaledTime;
            openBot = b;
            game.Sound.Click();
        }

        public void CloseBot() { openBot = null; }

        void DrawBot(Creature b)
        {
            StationSim sim = Sim;
            if (sim == null || sim.Player == null || b == null || b.Dead) { openBot = null; return; }
            if ((b.Position - sim.Player.Position).magnitude > 2.8f) { openBot = null; return; }
            bool allowed = sim.BotAllowed(sim.Player, b);
            float bw = 430f, bh = 350f;
            Rect r = Movable("botpanel", new Rect((W - bw) * 0.5f, Mathf.Max(80f, (H - bh) * 0.42f), bw, bh));
            Matrix4x4 keep = GUI.matrix;
            PopIn(botOpenedAt, r.center);
            theme.BeginCyber();
            theme.CyberPanel(r, b.Name, allowed ? UITheme.NeonCyan : UITheme.NeonPink,
                             "BOT :: " + b.Kind.ToUpperInvariant());
            Block(r);
            if (CloseKey(new Rect(r.xMax - 42, r.y + 10, 30, 28))) { openBot = null; theme.EndCyber(); GUI.matrix = keep; return; }

            float y = r.y + 54f;
            GUI.Label(new Rect(r.x + 18, y, r.width - 36, 20),
                      UITheme.Colored("Состояние: " + sim.BotModeName(b), UITheme.Dim), theme.Small);
            y += 22f;
            GUI.Label(new Rect(r.x + 18, y, r.width - 36, 20),
                      UITheme.Colored("Целостность: " + Mathf.RoundToInt(b.Health) + "/" + Mathf.RoundToInt(StationSim.BotMaxHealth(b))
                                      + (b.BotOpen ? " · панель открыта" : " · панель закрыта")
                                      + (b.BotLocked ? " · замок ID" : ""), UITheme.Dim),
                      theme.Small);
            y += 22f;
            GUI.Label(new Rect(r.x + 18, y, r.width - 36, 20),
                      UITheme.Colored("Улучшения: " + sim.BotUpgradeText(b), UITheme.Dim), theme.Small);
            y += 26f;

            if (!allowed)
            {
                GUI.Label(new Rect(r.x + 18, y, r.width - 36, 44),
                          UITheme.Colored("Нужен доступ робототехники. Приложите ID, чтобы разблокировать панель.", UITheme.Amber),
                          theme.Label);
            }
            else
            {
                string on = sim.BotIsOn(b) ? "Выключить" : "Включить";
                if (GUI.Button(new Rect(r.x + 18, y, 190, 30), on, theme.Button))
                    Toast(sim.BotToggle(sim.Player, b));
                if (b.Kind != "medbot")
                {
                    GUI.enabled = !b.BotStationary;
                    if (GUI.Button(new Rect(r.x + 216, y, 96, 30), "Патруль", theme.Button))
                        Toast(sim.BotSetMode(sim.Player, b, true, false));
                    GUI.enabled = !(b.BotPatrol && !b.BotStationary);
                    if (GUI.Button(new Rect(r.x + 320, y, 96, 30), "Стоять", theme.Button))
                        Toast(sim.BotSetMode(sim.Player, b, false, true));
                    GUI.enabled = true;
                    y += 40f;
                    GUI.Label(new Rect(r.x + 18, y, r.width - 36, 20),
                              UITheme.Colored(b.BotPatrol && !b.BotStationary ? "Режим: обход отсека." : "Режим: стоит на месте.", UITheme.Dim),
                              theme.Small);
                    y += 26f;
                }
                else y += 40f;
            }

            if (GUI.Button(new Rect(r.x + 18, r.yMax - 48, 220, 30), "Приложить ID", theme.Button))
                Toast(sim.BotCardSwipe(sim.Player, b));
            GUI.Label(new Rect(r.x + 246, r.yMax - 76, r.width - 264, 52),
                      UITheme.Colored("Отвёртка — панель, сварка — ремонт, платы и швабра — улучшения.\nЗамок: "
                                      + (b.BotLocked ? "закрыт" : "открыт"), UITheme.Dim),
                      new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleRight, wordWrap = true });

            theme.EndCyber();
            GUI.matrix = keep;
        }
    }
}
