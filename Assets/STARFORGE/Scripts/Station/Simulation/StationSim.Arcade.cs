using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class ArcadeWorld { public string id; public float mult; }
    [Serializable] public class ArcadeGear { public string name, slot, world; public float bonus; }
    [Serializable] public class ArcadePrize { public string type; public int weight; }
    [Serializable] public class ArcadeFile
    {
        public ArcadeWorld[] worlds = new ArcadeWorld[0];
        public ArcadeGear[] gear = new ArcadeGear[0];
        public string[] adjectives = new string[0], enemies = new string[0], actions = new string[0];
        public ArcadePrize[] prizes = new ArcadePrize[0];
    }

    /// <summary>One battle arcade cabinet's game (BM arcade/battle.dm).</summary>
    public class ArcadeState
    {
        public string Panel = "map";           // map, shop, battle, between, over
        public int World, Unlocked, Defeated;
        public int Gold = StationSim.ArcadeItemPrice, Hp = StationSim.ArcadeMaxHp, Mp = StationSim.ArcadeMaxMp;
        public ArcadeGear Weapon, Armor;
        public string Enemy = "", Feedback = "";
        public int EnemyHp, EnemyMax, EnemyMp, EnemyGold;
        public bool PlayerTurn = true;
        public float EnemyIn;                  // seconds to the enemy's move (BM: 1 s after the player's)
        public int Defending;                  // 1 counterattack, 2 defend
        public CrewMember Player;
        public int Wins;
    }

    /// <summary>
    /// The battle arcade of BM (code/game/machinery/computer/arcade/battle.dm): nine worlds of rising difficulty, two enemies
    /// and a boss each, an inn with gear and rest, four moves (attack, heavy attack for 10 MP, counterattack for 10 MP,
    /// defend), the enemy healing or stealing MP as it weakens; every win drops a prize from arcade_prize_pool.
    /// </summary>
    public partial class StationSim
    {
        public const int ArcadeItemPrice = 30, ArcadeMaxHp = 100, ArcadeMaxMp = 50, ArcadeSpellMp = 10, ArcadeBossAfter = 2;
        static ArcadeFile arcadeData;
        readonly Dictionary<int, ArcadeState> arcades = new Dictionary<int, ArcadeState>();

        public static ArcadeFile ArcadeData
        {
            get
            {
                if (arcadeData == null) { TextAsset t = Resources.Load<TextAsset>("Data/arcade"); arcadeData = t != null ? JsonUtility.FromJson<ArcadeFile>(t.text) : new ArcadeFile(); }
                return arcadeData;
            }
        }

        public ArcadeState Arcade(Machine m)
        {
            ArcadeState s;
            if (!arcades.TryGetValue(m.Id, out s)) { s = new ArcadeState(); arcades[m.Id] = s; }
            return s;
        }

        float WorldMult(int w) { ArcadeWorld[] ws = ArcadeData.worlds; return ws.Length == 0 ? 1f : ws[Mathf.Clamp(w, 0, ws.Length - 1)].mult; }

        string Pick(string[] xs) { return xs.Length == 0 ? "" : xs[rng.Next(xs.Length)]; }

        /// <summary>setup_new_opponent()</summary>
        void ArcadeNewEnemy(ArcadeState s, bool enemyFirst)
        {
            float k = WorldMult(s.World);
            s.EnemyHp = Mathf.RoundToInt(rng.Next(90, 126) * k);
            s.EnemyMp = Mathf.RoundToInt(rng.Next(20, 31) * k);
            s.EnemyGold = rng.Next(ArcadeItemPrice / 2, ArcadeItemPrice + 1);
            bool boss = s.World == s.Unlocked && s.Defeated == ArcadeBossAfter;
            if (boss) { s.EnemyMp = Mathf.RoundToInt(s.EnemyMp * 1.25f); s.EnemyHp = Mathf.RoundToInt(s.EnemyHp * 1.25f); s.EnemyGold = Mathf.RoundToInt(s.EnemyGold * 1.5f); }
            s.Enemy = "The " + (boss ? "Big Boss" : Pick(ArcadeData.adjectives)) + " " + Pick(ArcadeData.enemies);
            s.EnemyMax = s.EnemyHp;
            s.Feedback = "Новый бой: " + s.Enemy;
            s.Panel = "battle";
            s.PlayerTurn = true;
            if (enemyFirst) { s.PlayerTurn = false; s.Defending = 0; s.EnemyIn = 1f; }
        }

        /// <summary>The cabinet's buttons, as BM's ui_act. Returns a message for the player, or null.</summary>
        public string ArcadeAct(CrewMember c, Machine m, string action, string arg)
        {
            if (!Powered(m)) return "Автомат без питания.";
            ArcadeState s = Arcade(m);
            s.Player = c;
            ArcadeFile d = ArcadeData;
            switch (s.Panel)
            {
                case "over":
                    if (action == "restart") { arcades[m.Id] = new ArcadeState(); }
                    return null;
                case "shop":
                    if (action == "sleep")
                    {
                        if (s.Gold < ArcadeItemPrice / 2) return "Недостаточно золота для отдыха!";
                        s.Gold -= ArcadeItemPrice / 2; s.Hp = ArcadeMaxHp; s.Mp = ArcadeMaxMp;
                        return null;
                    }
                    if (action == "buy")
                    {
                        ArcadeGear g = Array.Find(d.gear, x => x.name == arg);
                        if (g == null || g.world != d.worlds[s.Unlocked].id || (g.slot == "weapon" ? s.Weapon : s.Armor) == g) return "Этот предмет недоступен.";
                        int price = Mathf.RoundToInt(ArcadeItemPrice * WorldMult(s.Unlocked));
                        if (s.Gold < price) return "Недостаточно золота!";
                        s.Gold -= price;
                        if (g.slot == "weapon") s.Weapon = g; else s.Armor = g;
                        return null;
                    }
                    if (action == "leave") s.Panel = "map";
                    return null;
                case "map":
                    if (action == "fight")
                    {
                        int w; int.TryParse(arg, out w);
                        if (w > s.Unlocked) return "Этот мир ещё не открыт!";
                        s.World = Mathf.Max(0, w);
                        ArcadeNewEnemy(s, false);
                    }
                    else if (action == "inn") s.Panel = "shop";
                    return null;
                case "between":
                    if (action == "continue") ArcadeNewEnemy(s, false);
                    else if (action == "rest")
                    {
                        if (rng.Next(100) < 60) { s.Hp = ArcadeMaxHp; s.Mp = ArcadeMaxMp; }
                        else if (rng.Next(100) < 40) s.Gold /= 2;            // robbed
                        else { ArcadeNewEnemy(s, true); return "Засада! Враг бьёт первым."; }
                        ArcadeNewEnemy(s, false);
                    }
                    else if (action == "abandon") { if (s.World == s.Unlocked) s.Defeated = 0; s.Panel = "map"; }
                    return null;
                case "battle":
                    if (!s.PlayerTurn) return null;
                    switch (action)
                    {
                        case "attack": ArcadeHit(s, rng.Next(5, 16)); break;
                        case "heavy":
                            if (s.Mp < ArcadeSpellMp) return "Недостаточно МП для тяжёлой атаки!";
                            s.Mp -= ArcadeSpellMp; ArcadeHit(s, rng.Next(15, 26)); break;
                        case "counter":
                            if (s.Mp < ArcadeSpellMp) return "Недостаточно МП для контратаки!";
                            s.Mp -= ArcadeSpellMp; s.Feedback = "Вы готовитесь к контратаке!"; ArcadeEnemyTurn(s, 1); break;
                        case "defend":
                            s.Hp = Mathf.Min(s.Hp + ArcadeSpellMp / 2, ArcadeMaxHp); s.Mp = Mathf.Min(s.Mp + ArcadeSpellMp, ArcadeMaxMp);
                            s.Feedback = "Вы поднимаете щит!"; ArcadeEnemyTurn(s, 2); break;
                        case "flee":
                            s.Panel = "map"; s.Gold = Mathf.Max(0, s.Gold / 2);
                            return null;
                    }
                    if (s.Panel == "between" || s.Panel == "map") ArcadePrize(s, m);
                    return null;
            }
            return null;
        }

        void ArcadeHit(ArcadeState s, int roll)
        {
            int dmg = Mathf.RoundToInt(roll * (s.Weapon != null ? s.Weapon.bonus : 1f));
            s.EnemyHp -= Mathf.Max(0, dmg);
            s.Feedback = s.Enemy + " получил " + dmg + " урона!";
            ArcadeEnemyTurn(s, 0);
        }

        /// <summary>process_enemy_turn(): a win, or the enemy moves in a second.</summary>
        void ArcadeEnemyTurn(ArcadeState s, int defending)
        {
            if (s.EnemyHp <= 0) { ArcadeWin(s); return; }
            s.PlayerTurn = false;
            s.Defending = defending;
            s.EnemyIn = 1f;
        }

        /// <summary>on_battle_win(): gold, the next world after the boss, a prize.</summary>
        void ArcadeWin(ArcadeState s)
        {
            s.PlayerTurn = true;
            s.Panel = "between";
            if (s.World == s.Unlocked)
            {
                if (s.Defeated == ArcadeBossAfter)
                {
                    s.Defeated = 0;
                    if (s.Unlocked < ArcadeData.worlds.Length - 1) { s.Unlocked++; s.Panel = "map"; s.Feedback = "Новый мир открыт: " + ArcadeData.worlds[s.Unlocked].id + "!"; }
                }
                s.Defeated++;
            }
            s.Gold += s.EnemyGold;
            s.Wins++;
            s.Enemy = "";
            if (s.Panel == "between") s.Feedback = "Победа! +" + s.EnemyGold + " золота.";
        }

        /// <summary>perform_enemy_turn(): heal or steal MP as it weakens, else hit; a counterattack may answer.</summary>
        void ArcadeEnemyMove(ArcadeState s, Machine m)
        {
            s.PlayerTurn = true;
            int chanceMagic = Mathf.RoundToInt(Mathf.Max((s.EnemyMax - s.EnemyHp) / 2f, 75f));
            if (s.EnemyHp != s.EnemyMax && rng.Next(100) < chanceMagic)
            {
                if (s.EnemyMp >= 10)
                {
                    int heal = rng.Next(10, 21);
                    s.EnemyHp = Mathf.Min(s.EnemyMax, s.EnemyHp + heal); s.EnemyMp -= 10;
                    s.Feedback = s.Enemy + " исцелился на " + heal + " ХП!";
                    return;
                }
                if (s.Mp >= 5)
                {
                    int steal = rng.Next(5, 11);
                    s.Mp -= steal; s.EnemyMp += steal;
                    s.Feedback = s.Enemy + " украл у вас " + steal + " МП!";
                    return;
                }
            }
            int dmg = s.Defending == 2 ? rng.Next(5, 11) : rng.Next(15, 21);
            if (s.Defending == 1 && rng.Next(100) < 45)
            {
                int c = Mathf.RoundToInt(rng.Next(20, 31) * (s.Weapon != null ? s.Weapon.bonus : 1f));
                s.EnemyHp -= c;
                s.Feedback = "Контратака на " + c + " урона!";
                if (s.EnemyHp <= 0) { ArcadeWin(s); ArcadePrize(s, m); }
                return;
            }
            int taken = Mathf.RoundToInt(dmg * WorldMult(s.World) / (s.Armor != null ? s.Armor.bonus : 1f));
            s.Hp -= Mathf.Max(0, taken);
            if (s.Hp <= 0) { s.Hp = 0; s.Panel = "over"; s.Feedback = "ИГРА ОКОНЧЕНА."; return; }
            s.Feedback = "Вы получили " + taken + " урона!";
        }

        /// <summary>prizevend(): one prize from arcade_prize_pool by its weight, at the cabinet.</summary>
        void ArcadePrize(ArcadeState s, Machine m)
        {
            ArcadePrize[] pool = ArcadeData.prizes;
            if (m == null || pool.Length == 0) return;
            int total = 0;
            foreach (ArcadePrize p in pool) total += p.weight;
            int r = rng.Next(total);
            foreach (ArcadePrize p in pool)
            {
                r -= p.weight;
                if (r >= 0) continue;
                ItemEntity it = SpawnItem(p.type, m.Center + new Vector2(0f, -0.6f));
                if (it != null) { Sfx("vend", m.Center); s.Feedback += " Приз: " + it.Def.name + "!"; }
                return;
            }
        }

        void TickArcades(float dt)
        {
            foreach (KeyValuePair<int, ArcadeState> kv in arcades)
            {
                ArcadeState s = kv.Value;
                if (s.Panel != "battle" || s.PlayerTurn || s.EnemyIn <= 0f) continue;
                s.EnemyIn -= dt;
                if (s.EnemyIn <= 0f) ArcadeEnemyMove(s, MachineById(kv.Key));
            }
        }
    }
}
