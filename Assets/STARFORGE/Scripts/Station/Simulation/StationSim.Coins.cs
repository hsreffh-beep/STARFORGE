using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Coins (BM code/modules/mining/ores_coins.dm /obj/item/coin).
    ///   - Z flips it (attack_self): 15 ds cooldown, and it lands on heads or tails at random.
    ///   - A length of cable ties a string to it, and a coin on a string won't flip. Wirecutters take the string off and
    ///     give the length of cable back.
    ///   - ItemEntity.Mode: bit 1 tails up, bit 2 a string attached.
    /// </summary>
    public partial class StationSim
    {
        public static bool IsCoin(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/coin"); }
        public static bool CoinTails(ItemEntity e) { return (e.Mode & 1) != 0; }
        public static bool CoinOnString(ItemEntity e) { return (e.Mode & 2) != 0; }

        public string FlipCoin(CrewMember c, ItemEntity coin)
        {
            if (coin == null || !IsCoin(coin.Def)) return null;
            if (CoinOnString(coin)) return "С привязанной ниткой монету не подбросить!";
            if (coin.ReadyAt > Elapsed) return null;
            coin.ReadyAt = Elapsed + 1.5f;
            bool tails = Random01 < 0.5f;
            coin.Mode = (coin.Mode & ~1) | (tails ? 1 : 0);
            Sfx("coinflip", c.Position);
            string side = tails ? "решку" : "орла";
            Notice(c.FirstName + " подбрасывает " + coin.Def.name + ". Выпадает на " + side + ".", c);
            return "Вы подбрасываете " + coin.Def.name + ". Выпадает на " + side + ".";
        }

        /// <summary>attackby with a cable coil (tie a string) or wirecutters (cut it off).</summary>
        public string CoinTool(CrewMember c, ItemEntity coin, ItemEntity tool)
        {
            if (coin == null || !IsCoin(coin.Def) || tool == null) return null;
            if (tool.Def.type.StartsWith("/obj/item/stack/cable_coil"))
            {
                if (CoinOnString(coin)) return "К этой монете уже привязана нитка!";
                if (tool.Amount < 1) return "Нужен хотя бы один отрезок кабеля.";
                tool.Amount--;
                if (tool.Amount <= 0) Destroy(tool);
                coin.Mode |= 2;
                return "Вы привязываете к монете нитку.";
            }
            if (tool.Def.tool == "wirecutter")
            {
                if (!CoinOnString(coin)) return null;
                coin.Mode &= ~2;
                ItemDef cd = Content.Item("/obj/item/stack/cable_coil");
                if (cd != null) { ItemEntity w = SpawnItem(cd, c.Position, false); if (w != null) w.Amount = 1; }
                return "Вы отрезаете нитку от монеты.";
            }
            return null;
        }
    }
}
