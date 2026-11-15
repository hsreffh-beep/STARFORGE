using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class LootEntry { public string id; public float weight; public int unique; }
    [Serializable] public class LootFile { public LootEntry[] loot = new LootEntry[0]; }

    /// <summary>
    /// Maintenance trash piles of BM (structures/loot_pile.dm, datums/elements/scavenging.dm → Tools/import_loot.py →
    /// Data/lootpile.json). Searching one takes 12 s by hand (a shovel 0.6 of that); each pile holds 5 finds. A search rolls
    /// the weighted table (pickweight): nothing (does not use the pile up), a mouse, a gang of 4–6 mice, Tom (only once
    /// a round), tentacles, the insulated gloves (5 a round), the trash cannon notes (once), or anything of the
    /// maintenance loot list; the item lands in the free hand, with a word on how rare it was (its weight against the
    /// mean). An empty pile says so.
    /// </summary>
    public partial class StationSim
    {
        public const float ScavengeTime = 12f;
        static LootFile lootData;
        static LootFile LootData
        {
            get
            {
                if (lootData == null) { TextAsset t = Resources.Load<TextAsset>("Data/lootpile"); lootData = t != null ? JsonUtility.FromJson<LootFile>(t.text) : new LootFile(); }
                return lootData;
            }
        }

        readonly Dictionary<Machine, int> lootLeft = new Dictionary<Machine, int>();
        readonly Dictionary<string, int> uniqueLootLeft = new Dictionary<string, int>();
        System.Random lootRng;

        public int LootLeft(Machine m) { int n; return lootLeft.TryGetValue(m, out n) ? n : 5; }

        public static float ScavengeSeconds(ItemEntity tool) { return tool != null && tool.Def.tool == "shovel" ? ScavengeTime * 0.6f : ScavengeTime; }

        /// <summary>spawn_loot: what this search finds.</summary>
        public string ScavengePile(CrewMember c, Machine m)
        {
            if (lootRng == null) lootRng = new System.Random(9133);
            if (LootLeft(m) <= 0) return "Похоже, в " + m.Name + " больше не осталось ничего интересного.";
            List<LootEntry> pool = new List<LootEntry>();
            float total = 0f;
            foreach (LootEntry e in LootData.loot)
            {
                if (e.unique > 0) { int left; if (!uniqueLootLeft.TryGetValue(e.id, out left)) left = e.unique; if (left <= 0) continue; }
                pool.Add(e); total += e.weight;
            }
            if (pool.Count == 0 || total <= 0f) return "Ничего не нашлось.";
            float r = (float)lootRng.NextDouble() * total;
            LootEntry pick = pool[pool.Count - 1];
            foreach (LootEntry e in pool) { r -= e.weight; if (r <= 0f) { pick = e; break; } }
            if (pick.unique > 0) { int left; if (!uniqueLootLeft.TryGetValue(pick.id, out left)) left = pick.unique; uniqueLootLeft[pick.id] = left - 1; }
            Vector2 at = m.Center;
            switch (pick.id)
            {
                case "nothing": return "Вы ничего не нашли. В следующий раз повезёт.";   // free: the pile keeps its finds
                case "mouse":
                    lootLeft[m] = LootLeft(m) - 1;
                    SpawnFauna("/mob/living/simple_animal/mouse", at);
                    return "Вы что-то нашли в " + m.Name + "… нет, это просто очередная мышь.";
                case "mice":
                    lootLeft[m] = LootLeft(m) - 1;
                    for (int i = 0, n = 4 + lootRng.Next(3); i < n; i++) SpawnFauna("/mob/living/simple_animal/mouse", at + new Vector2((float)lootRng.NextDouble() - 0.5f, (float)lootRng.NextDouble() - 0.5f) * 0.6f);
                    return "Из " + m.Name + " вылезает целая банда мышей!";
                case "tom":
                    lootLeft[m] = LootLeft(m) - 1;
                    SpawnFauna("/mob/living/simple_animal/mouse/brown/Tom", at);
                    return "Вы что-то нашли… нет, это мышь Том! Что он здесь делает?";
                case "tentacles":
                    lootLeft[m] = LootLeft(m) - 1;
                    Notice("Из " + m.Name + " высовываются ЩУПАЛЬЦА!", c);
                    return "Вы что-то нашли… ЩУПАЛЬЦА! Кья!";
            }
            ItemEntity item = SpawnItem(pick.id, at);
            if (item == null) return "Ничего не нашлось.";
            lootLeft[m] = LootLeft(m) - 1;
            if (c.Hands[c.ActiveHand] == null) Give(c, item);
            float mean = total / pool.Count, rel = pick.weight / mean * 100f;
            string rarity = rel <= 1f ? "! <b>ПОТРЯСАЮЩЕ!</b>" : rel <= 2f ? "! Ого!" : rel <= 5f ? ". Редкость!" : rel <= 10f ? ". Отлично." : rel <= 25f ? ". Неплохо." : ".";
            return "Вы нашли " + ItemName(item) + rarity;
        }
    }
}
