using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class OreVeinNode { public Int2 Cell; public string Kind; public int Variant; public bool Depleted; public float RegenAt; }

    /// <summary>
    /// Ore veins on a planet's surface (WhiteMoon modular_skyrat/modules/stone, ore_veins.dm): outcrops of stone, iron,
    /// silver, gold, plasma or diamond that a pick works for 10 s to break off five pieces; then the vein is exhausted
    /// for three minutes and grows back. Scattered over the planetoid's open ground away from the hermit's home.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<OreVeinNode> OreVeins = new List<OreVeinNode>();
        public const float VeinMineSeconds = 10f, VeinRegen = 180f;
        static readonly string[] VeinKinds = { "stone", "iron", "silver", "gold", "plasma", "diamond" };
        static readonly int[] VeinWeights = { 35, 25, 12, 10, 12, 6 };

        public static string VeinOre(string kind) { return kind == "stone" ? "/obj/item/stack/stone" : "/obj/item/stack/ore/" + kind; }
        public static string VeinName(string kind)
        {
            switch (kind)
            {
                case "stone": return "крупные камни";
                case "iron": return "ржавые скалы (железо)";
                case "silver": return "серебристые скалы";
                case "gold": return "скалы с золотыми прожилками";
                case "plasma": return "скалы с плазмой";
                default: return "скалы с алмазами";
            }
        }

        void SpawnOreVeins()
        {
            OreVeins.Clear();
            if (PlanetSector == null || planetGround.Count == 0) return;
            StationNamedPoint home = Map.File.levelPoints != null ? System.Array.Find(Map.File.levelPoints, q => q.name == "ghostrole_hermit") : null;
            System.Random r = new System.Random(Seed * 41 + 7);
            int want = 28;
            for (int tries = 0; tries < 600 && OreVeins.Count < want; tries++)
            {
                int i = planetGround[r.Next(planetGround.Count)];
                Int2 c = Map.FromIndex(i);
                if (home != null && (new Vector2(c.x - home.x, c.y - home.y)).sqrMagnitude < 144f) continue;
                if (Map.IsSolid(c.x, c.y) || Map.ObjectsAt(c.x, c.y).Exists(k => !Map.Removed[k] && Map.File.objects[k].dense) || IsPlanetWater(c)) continue;
                if (OreVeins.Exists(v => (v.Cell.x - c.x) * (v.Cell.x - c.x) + (v.Cell.y - c.y) * (v.Cell.y - c.y) < 16)) continue;
                string kind = VeinKinds[PickWeighted(r, VeinWeights)];
                OreVeins.Add(new OreVeinNode { Cell = c, Kind = kind, Variant = 1 + r.Next(3) });
                Map.SetSolidExtra(i, true);
            }
        }

        public OreVeinNode VeinAt(Int2 c) { return OreVeins.Find(v => v.Cell.x == c.x && v.Cell.y == c.y); }

        /// <summary>What a pick on a vein does (null: it can be mined: StationGame runs the 10 s and calls MineVein).</summary>
        public string VeinCheck(CrewMember c, OreVeinNode v, ItemEntity h)
        {
            if ((new Vector2(v.Cell.x + 0.5f, v.Cell.y + 0.5f) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            if (h == null || h.Def.tool != "mining") return "Чтобы добыть руду, нужна кирка.";
            if (v.Depleted) return "Жила истощена: подождите, пока порода нарастёт.";
            return null;
        }

        public string MineVein(CrewMember c, OreVeinNode v)
        {
            if (v.Depleted) return "Жила истощена.";
            ItemEntity ore = SpawnItem(VeinOre(v.Kind), new Vector2(v.Cell.x + 0.5f, v.Cell.y - 0.3f));
            if (ore != null) ore.Amount = 5;
            v.Depleted = true;
            v.RegenAt = Elapsed + VeinRegen;
            Sfx("picaxe", c.Position);
            return "Вы добываете: " + (ore != null ? ore.Def.name : v.Kind) + " ×5.";
        }

        void TickOreVeins(float dt)
        {
            foreach (OreVeinNode v in OreVeins) if (v.Depleted && Elapsed >= v.RegenAt) v.Depleted = false;
        }
    }
}
