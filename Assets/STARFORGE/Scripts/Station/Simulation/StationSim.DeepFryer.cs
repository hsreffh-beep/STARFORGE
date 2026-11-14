using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The deep fryer of BM (kitchen_machinery/deep_fryer.dm, datums/components/food/fried.dm). It starts with 25 u of
    /// cooking oil in a 50 u vat. Almost anything goes in (not tools, glassware, syringes, condiments; a pill dissolves
    /// into the oil); every machine tick (2 s) with oil in it the thing soaks oil_use × fry_speed × 3 (oil_use 0.05 −
    /// 0.0095 per laser rating, fry_speed = the laser rating, a tier-one laser here), gets greasier and cooks one step:
    /// it dings at 30, smells acrid at 60. Taken out with an empty hand it is fried by its cook time: up to 15 lightly
    /// fried, to 49 fried, to 59 deep fried, beyond that "the physical manifestation of fried foods" — and edible; fried
    /// junk (no reagents, not food) gets a random bad chem (bad food, toxin, lithium, mercury) of max(4, power / 12.5).
    /// Dunking a grabbed head (aggressive grab) burns it for min(30, the oil) and spills half.
    /// </summary>
    public partial class StationSim
    {
        public const string CookingOil = "/datum/reagent/consumable/cooking_oil";
        const float FryerTick = 2f, FryOilUse = 0.05f - 0.0095f, FrySpeed = 1f;
        static readonly string[] FryBadChems = { "/datum/reagent/toxin/bad_food", "/datum/reagent/toxin", "/datum/reagent/lithium", "/datum/reagent/mercury" };
        static readonly string[] FryBlacklist = { "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/wrench", "/obj/item/wirecutters", "/obj/item/multitool",
            "/obj/item/weldingtool", "/obj/item/reagent_containers/glass", "/obj/item/reagent_containers/syringe", "/obj/item/reagent_containers/food/condiment",
            "/obj/item/storage/part_replacer" };

        class FryerState { public ReagentHolder Oil; public ItemEntity Frying; public float Cook, Grease, Timer; public bool Fried, Burnt; }
        readonly Dictionary<Machine, FryerState> fryers = new Dictionary<Machine, FryerState>();
        System.Random fryRng;

        FryerState Fryer(Machine m)
        {
            FryerState s;
            if (!fryers.TryGetValue(m, out s))
            {
                s = new FryerState { Oil = new ReagentHolder(50f) };
                s.Oil.Add(CookingOil, 25f, AtmosGrid.T20C);
                fryers[m] = s;
            }
            return s;
        }

        public float FryerOil(Machine m) { return Fryer(m).Oil.Amount(CookingOil); }
        public float FryerCook(Machine m) { return Fryer(m).Cook; }
        public ItemEntity FryerItem(Machine m) { return Fryer(m).Frying; }

        static bool FryIsA(string t, string p) { return t == p || t.StartsWith(p + "/"); }

        /// <summary>deepfryer/attackby.</summary>
        public string FryerInsert(CrewMember c, Machine m, ItemEntity e)
        {
            FryerState s = Fryer(m);
            if (FryIsA(e.Def.type, "/obj/item/reagent_containers/pill"))
            {
                if (s.Oil.Total <= 0f) return "Здесь не в чем растворить " + ItemName(e) + "!";
                if (e.Chem != null) e.Chem.TransferTo(s.Oil, e.Chem.Total);
                Unhold(c, e);
                Destroy(e);
                return "Вы растворяете " + ItemName(e) + " во фритюре.";
            }
            if (s.Oil.Amount(CookingOil) <= 0f) return m.Name + ": нет масла для жарки!";
            if (e.Fried > 0) return "Ваших навыков не хватит на легендарную технику двойной прожарки.";
            foreach (string b in FryBlacklist) if (FryIsA(e.Def.type, b)) return null;
            if (e.Chem != null && e.Chem.Total > 0f && e.Def.kind != "food") return null;   // reagent containers that aren't food
            if (s.Frying != null) return "Во фритюре уже что-то жарится.";
            Unhold(c, e);
            e.Container = m;
            e.Pos = m.Center;
            s.Frying = e;
            s.Cook = 0f; s.Fried = s.Burnt = false; s.Timer = FryerTick;
            Sfx("fryer", m.Center);
            return "Вы опускаете " + ItemName(e) + " во фритюр.";
        }

        /// <summary>on_attack_hand: out it comes, fried by its cook time.</summary>
        public string FryerEject(CrewMember c, Machine m)
        {
            FryerState s = Fryer(m);
            if (s.Frying == null) return "Фритюрница пуста. Масла: " + Mathf.RoundToInt(s.Oil.Amount(CookingOil)) + " ед.";
            ItemEntity e = s.Frying;
            s.Frying = null;
            e.Container = null;
            Fry(e, s.Cook);
            s.Cook = 0f; s.Fried = s.Burnt = false;
            e.Pos = m.Center;
            if (!c.IsSilicon && c.Hands[c.ActiveHand] == null) Give(c, e);
            else { AddToCell(e); if (ItemsChanged != null) ItemsChanged(m.Cell); }
            return "Вы достаёте из фритюра " + ItemName(e) + ".";
        }

        /// <summary>atom/fry → the fried component's setup_fried_item.</summary>
        public void Fry(ItemEntity e, float power)
        {
            if (e.Fried > 0) return;
            bool junk = e.Def.kind != "food" && (e.Chem == null || e.Chem.Total <= 0f);
            string baseName = ItemName(e);
            e.Fried = Mathf.Max(1, Mathf.RoundToInt(power));
            int p = Mathf.RoundToInt(power);
            e.Label = p <= 15 ? "слегка обжаренный " + baseName : p <= 49 ? "обжаренный " + baseName : p <= 59 ? "зажаренный во фритюре " + baseName : "физическое воплощение жареной еды";
            if (junk)
            {
                if (fryRng == null) fryRng = new System.Random(3307);
                if (e.Chem == null) e.Chem = new ReagentHolder(50f);
                e.Chem.Add(FryBadChems[fryRng.Next(FryBadChems.Length)], Mathf.Max(4f, power / 12.5f), AtmosGrid.T20C);
            }
        }

        void TickFryers(float dt)
        {
            foreach (Machine m in machinesByClass("deepfryer"))
            {
                FryerState s;
                if (!fryers.TryGetValue(m, out s) || s.Frying == null) continue;
                if (m.Broken || !AreaPowered(m.Area) || s.Oil.Amount(CookingOil) <= 0f) continue;
                s.Timer -= dt;
                if (s.Timer > 0f) continue;
                s.Timer += FryerTick;
                ItemEntity e = s.Frying;
                if (e.Chem == null) e.Chem = new ReagentHolder(Mathf.Max(50f, e.Def.volume));
                float take = Mathf.Min(FryOilUse, s.Oil.Total);
                // reagents.trans_to(frying, oil_use, multiplier = fry_speed * 3): fried foods gain more than the vat loses
                foreach (ReagentAmount a in new List<ReagentAmount>(s.Oil.List))
                {
                    float part = take * a.amount / Mathf.Max(0.001f, s.Oil.Total);
                    e.Chem.Add(a.id, part * FrySpeed * 3f, s.Oil.Temperature);
                }
                s.Oil.RemoveAny(take);
                if (fryRng == null) fryRng = new System.Random(3307);
                if (fryRng.Next(2) == 0) s.Grease += 0.1f;   // prob(50) * 0.1
                s.Cook += FrySpeed;
                if (s.Cook >= 30f && !s.Fried) { s.Fried = true; Sfx("ding", m.Center); Notice(m.Name + " звенит!"); }
                else if (s.Cook >= 60f && !s.Burnt) { s.Burnt = true; Notice(m.Name + " испускает едкий запах!"); }
            }
        }

        /// <summary>Dunking a grabbed person's face into the oil (aggressive grab).</summary>
        public string FryerDunk(CrewMember c, Machine m, CrewMember v)
        {
            FryerState s = Fryer(m);
            if (s.Frying != null || s.Oil.Total <= 0f) return null;
            if (c.GrabLevel < 2) return "Нужен захват покрепче!";
            float burn = Mathf.Min(30f, s.Oil.Total);
            v.Burn += burn;
            Pain(v, burn);
            s.Oil.RemoveAny(s.Oil.Total / 2f);
            v.Knockdown = Mathf.Max(v.Knockdown, 6f);
            Sfx("fryer", m.Center);
            Notice(c.FirstName + " макает лицо " + v.FirstName + " во фритюр!", c);
            return "Вы макаете " + v.FirstName + " лицом в кипящее масло!";
        }
    }
}
