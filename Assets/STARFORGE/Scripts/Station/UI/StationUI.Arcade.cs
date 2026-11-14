using UnityEngine;

namespace Starforge
{
    /// <summary>The battle arcade window (BM tgui BattleArcade): world map, inn, battle, between fights, game over.</summary>
    public partial class StationUI
    {
        static readonly string[] ArcadeWorldsRu = { "Равнины", "Лес", "Горы", "Пустыня", "Болото", "Океан", "Небо", "Луна", "Пустота" };

        void ArcadeButton(Rect r, string label, Machine m, string action, string arg)
        {
            if (GUI.Button(r, label, theme.Button)) { string e = Sim.ArcadeAct(Sim.Player, m, action, arg); if (e != null) Toast(e); }
        }

        void DrawArcade(Machine m, Rect b)
        {
            ArcadeState s = Sim.Arcade(m);
            ArcadeFile d = StationSim.ArcadeData;
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "ХП <b>" + s.Hp + "/" + StationSim.ArcadeMaxHp + "</b>   МП <b>" + s.Mp + "/" + StationSim.ArcadeMaxMp +
                      "</b>   Золото <b>" + s.Gold + "</b>   Оружие: " + (s.Weapon != null ? s.Weapon.name : "—") + "   Броня: " + (s.Armor != null ? s.Armor.name : "—") + "   Побед: " + s.Wins, theme.Label);
            y += 28;
            if (!string.IsNullOrEmpty(s.Feedback)) { GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored(s.Feedback, UITheme.NeonYellow), theme.Label); y += 28; }
            switch (s.Panel)
            {
                case "map":
                    GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Карта миров</b>", theme.Label); y += 26;
                    for (int i = 0; i < d.worlds.Length; i++)
                    {
                        GUI.enabled = i <= s.Unlocked;
                        ArcadeButton(new Rect(b.x + (i % 3) * 200, y + (i / 3) * 34, 192, 30), (i < ArcadeWorldsRu.Length ? ArcadeWorldsRu[i] : d.worlds[i].id) + " ×" + d.worlds[i].mult, m, "fight", i.ToString());
                    }
                    GUI.enabled = true;
                    ArcadeButton(new Rect(b.x, y + 110, 200, 30), "Таверна", m, "inn", null);
                    break;
                case "shop":
                    int price = Mathf.RoundToInt(StationSim.ArcadeItemPrice * d.worlds[s.Unlocked].mult);
                    GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Таверна</b> — снаряжение по " + price + " золота, отдых " + StationSim.ArcadeItemPrice / 2, theme.Label); y += 28;
                    float x = b.x;
                    foreach (ArcadeGear g in d.gear)
                    {
                        if (g.world != d.worlds[s.Unlocked].id) continue;
                        ArcadeButton(new Rect(x, y, 230, 30), g.name + (g.slot == "weapon" ? " (оружие ×" : " (броня ×") + g.bonus + ")", m, "buy", g.name);
                        x += 236;
                    }
                    y += 38;
                    ArcadeButton(new Rect(b.x, y, 160, 30), "Отдохнуть", m, "sleep", null);
                    ArcadeButton(new Rect(b.x + 166, y, 160, 30), "Уйти", m, "leave", null);
                    break;
                case "battle":
                    GUI.Label(new Rect(b.x, y, b.width, 22), "<b>" + s.Enemy + "</b>   ХП " + Mathf.Max(0, s.EnemyHp) + "/" + s.EnemyMax + "   МП " + s.EnemyMp +
                              "   (" + (s.World < ArcadeWorldsRu.Length ? ArcadeWorldsRu[s.World] : "") + ")", theme.Label);
                    y += 30;
                    GUI.enabled = s.PlayerTurn;
                    ArcadeButton(new Rect(b.x, y, 140, 32), "Атака", m, "attack", null);
                    ArcadeButton(new Rect(b.x + 146, y, 170, 32), "Тяжёлая (10 МП)", m, "heavy", null);
                    ArcadeButton(new Rect(b.x + 322, y, 170, 32), "Контратака (10 МП)", m, "counter", null);
                    ArcadeButton(new Rect(b.x + 498, y, 120, 32), "Защита", m, "defend", null);
                    ArcadeButton(new Rect(b.x + 624, y, 110, 32), "Бежать", m, "flee", null);
                    GUI.enabled = true;
                    if (!s.PlayerTurn) GUI.Label(new Rect(b.x, y + 40, b.width, 22), UITheme.Colored("Ход противника…", UITheme.Dim), theme.Label);
                    break;
                case "between":
                    ArcadeButton(new Rect(b.x, y, 200, 30), "Дальше без отдыха", m, "continue", null);
                    ArcadeButton(new Rect(b.x + 206, y, 200, 30), "Отдохнуть в пути", m, "rest", null);
                    ArcadeButton(new Rect(b.x + 412, y, 200, 30), "Бросить поход", m, "abandon", null);
                    break;
                case "over":
                    GUI.Label(new Rect(b.x, y, b.width, 30), UITheme.Colored("<size=22>ИГРА ОКОНЧЕНА</size>", UITheme.Red), theme.Label);
                    ArcadeButton(new Rect(b.x, y + 40, 200, 30), "Заново", m, "restart", null);
                    break;
            }
        }
    }
}
