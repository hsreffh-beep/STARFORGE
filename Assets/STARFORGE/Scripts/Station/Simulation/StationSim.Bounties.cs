using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class BountyDef { public string type, cat, name, desc; public int reward, count; public string[] wanted = new string[0], exclude = new string[0]; public bool subtypes = true; }
    [Serializable] public class BountyFile { public BountyDef[] bounties = new BountyDef[0]; }

    /// <summary>
    /// Cargo bounties of BM (modules/cargo/bounty.dm, bounties/*.dm → Tools/import_bounties.py → Data/bounties.json).
    /// At round start setup_bounties picks them: per category a fixed number of random subtypes (assistant 2, mining 2,
    /// mech 1, roboticist 2, chef 2, gardencook 1, botany 2, security 1, engineering 1, medical 2, silly 1), two of
    /// slime-or-science (50/50), one of them marked high priority (reward ×2), then the low-priority alien organs,
    /// syndicate documents and adamantine; never the same type twice. When the supply shuttle reaches CentCom every thing
    /// aboard, innermost first, is offered to each bounty: a wanted type (subtypes unless strict, not excluded) while
    /// the bounty still needs more counts its stack amount or one, and a thing any bounty took is gone before the
    /// exports are sold. A finished bounty is claimed at the bounty console for its reward into the cargo budget.
    /// </summary>
    public partial class StationSim
    {
        public class Bounty { public BountyDef Def; public int Reward, Shipped; public bool Claimed, HighPriority; public bool Done { get { return Shipped >= Def.count; } } }

        static BountyFile bountyData;
        List<Bounty> bounties;

        public static BountyFile BountyData
        {
            get
            {
                if (bountyData == null) { TextAsset t = Resources.Load<TextAsset>("Data/bounties"); bountyData = t != null ? JsonUtility.FromJson<BountyFile>(t.text) : new BountyFile(); }
                return bountyData;
            }
        }

        public List<Bounty> Bounties { get { if (bounties == null) SetupBounties(); return bounties; } }

        static readonly string[] BountyCats = { "assistant", "mining", "mech", "roboticist", "chef", "gardencook", "botany", "security", "engineering", "medical", "silly" };
        static readonly int[] BountyCatCounts = { 2, 2, 1, 2, 2, 1, 2, 1, 1, 2, 1 };

        /// <summary>setup_bounties (reagent, virus and 18+ bounties are not carried over).</summary>
        void SetupBounties()
        {
            bounties = new List<Bounty>();
            System.Random r = new System.Random(2093);   // its own stream: when the list is first needed changes nothing else
            for (int c = 0; c < BountyCats.Length; c++)
                for (int i = 0; i < BountyCatCounts[c]; i++) TryAddBounty(PickBounty(BountyCats[c], r));
            for (int i = 0; i < 2; i++) TryAddBounty(PickBounty(r.Next(2) == 0 ? "slime" : "science", r));
            if (bounties.Count > 0)
            {
                Bounty hp = bounties[r.Next(bounties.Count)];
                hp.HighPriority = true;
                hp.Reward = Mathf.RoundToInt(hp.Reward * 2f);   // mark_high_priority
            }
            // Celadon outpost missions (code/modules/missions/outpost: acquire, core samples, research), for what the
            // planetoid gives now: the Zone's artefacts, the catch, forged weapons, dressed stone, rare ore
            foreach (BountyDef m in CeladonMissions) if (r.Next(3) > 0) TryAddBounty(m);
            foreach (string low in new[] { "/datum/bounty/item/alien_organs", "/datum/bounty/item/syndicate_documents", "/datum/bounty/item/adamantine" })
                foreach (BountyDef d in BountyData.bounties) if (d.type == low) TryAddBounty(d);
        }

        static readonly BountyDef[] CeladonMissions =
        {
            new BountyDef { type = "/celadon/mission/artefact", cat = "mining", name = "Миссия: артефакт Зоны", desc = "Исследовательский институт просит доставить любой артефакт из аномальных полей планетоида.", reward = 4500, count = 1, wanted = new[] { "/obj/item/artefact" } },
            new BountyDef { type = "/celadon/mission/fish", cat = "gardencook", name = "Миссия: свежий улов", desc = "Аванпост просит пять свежих рыб с планетоида.", reward = 1200, count = 5, wanted = new[] { "/obj/item/reagent_containers/food/snacks/fish" } },
            new BountyDef { type = "/celadon/mission/forged", cat = "security", name = "Миссия: кованое оружие", desc = "Коллекционер заплатит за любое оружие, выкованное вручную.", reward = 2500, count = 1, wanted = new[] { "/obj/item/forging/reagent_weapon" } },
            new BountyDef { type = "/celadon/mission/stone", cat = "assistant", name = "Миссия: каменные блоки", desc = "Колонии нужен строительный камень: двадцать тёсаных блоков.", reward = 900, count = 20, wanted = new[] { "/obj/item/stack/sheet/mineral/stone" } },
            new BountyDef { type = "/celadon/mission/diamond", cat = "mining", name = "Миссия: алмазная руда", desc = "Образцы ядра класса 2: десять единиц алмазной руды.", reward = 4000, count = 10, wanted = new[] { "/obj/item/stack/ore/diamond" } },
            new BountyDef { type = "/celadon/mission/bluespace", cat = "mining", name = "Миссия: блюспейс-кристаллы", desc = "Редкие образцы ядра: пять блюспейс-кристаллов.", reward = 5000, count = 5, wanted = new[] { "/obj/item/stack/ore/bluespace_crystal" } },
        };

        static BountyDef PickBounty(string cat, System.Random r)
        {
            List<BountyDef> pool = new List<BountyDef>();
            foreach (BountyDef d in BountyData.bounties) if (d.cat == cat) pool.Add(d);
            return pool.Count > 0 ? pool[r.Next(pool.Count)] : null;
        }

        /// <summary>try_add_bounty: item bounties are compatible unless of the same type.</summary>
        bool TryAddBounty(BountyDef d)
        {
            if (d == null || string.IsNullOrEmpty(d.name)) return false;
            foreach (Bounty b in bounties) if (b.Def.type == d.type) return false;
            bounties.Add(new Bounty { Def = d, Reward = d.reward });
            return true;
        }

        /// <summary>/datum/bounty/item/applies_to.</summary>
        static bool BountyApplies(Bounty b, ItemEntity e)
        {
            if (b.Claimed || b.Done || e.Def == null) return false;
            string t = e.Def.type;
            if (!b.Def.subtypes) { if (Array.IndexOf(b.Def.wanted, t) < 0) return false; }
            else if (!TypeIn(t, b.Def.wanted, true) || TypeIn(t, b.Def.exclude, true)) return false;
            return true;
        }

        /// <summary>bounty_ship_item_and_contents: everything bounties took leaves the goods (and their containers).</summary>
        public int ShipBounties(List<ItemEntity> goods)
        {
            List<ItemEntity> all = new List<ItemEntity>();
            foreach (ItemEntity e in goods) Collect(e, all);
            all.Reverse();   // innermost first
            int taken = 0;
            foreach (ItemEntity e in all)
            {
                bool matched = false;
                foreach (Bounty b in Bounties)
                    if (BountyApplies(b, e)) { b.Shipped += e.Def.type.StartsWith("/obj/item/stack") ? Mathf.Max(1, e.Amount) : 1; matched = true; }
                if (!matched) continue;
                taken++;
                if (!goods.Remove(e)) foreach (ItemEntity holder in all) if (holder.Contents != null && holder.Contents.Remove(e)) break;
                Items.Remove(e);
            }
            return taken;
        }

        /// <summary>The bounty console's Claim: the reward goes to the cargo account.</summary>
        public string ClaimBounty(Bounty b)
        {
            if (b == null || b.Claimed) return "Уже получено.";
            if (!b.Done) return "Задание ещё не выполнено: " + b.Shipped + "/" + b.Def.count + ".";
            b.Claimed = true;
            CargoBudget += b.Reward;
            Notice("Карго: задание ЦентКома «" + b.Def.name + "» выполнено, +" + b.Reward + " кр.");
            return "Награда " + b.Reward + " кр. зачислена на счёт карго.";
        }
    }
}
