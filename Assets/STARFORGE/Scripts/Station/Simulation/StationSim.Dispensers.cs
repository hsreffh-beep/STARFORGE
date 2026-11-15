using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Dispensers of BM. The tank dispenser (game/objects/structures/tank_dispenser.dm): 10 oxygen and 10 plasma tanks
    /// (the /oxygen one no plasma); a tank is taken by hand (help intent: oxygen, grab or disarm: plasma) and goes back
    /// with a click, up to 10 of each. The reagent dispensers (modules/reagents/reagent_dispenser.dm) besides the water and
    /// fuel tanks — the pepper spray refiller, the liquid cooler, the beer keg and the rest — hold tank_volume of their
    /// reagent_id; a container clicked on one takes its transfer amount (at least 5 u) of it; the liquid cooler hands out
    /// paper cups (25).
    /// </summary>
    public partial class StationSim
    {
        public const int TankDispenserCapacity = 10;
        class TankDispState { public int Oxygen = TankDispenserCapacity, Plasma = TankDispenserCapacity; }
        readonly Dictionary<Machine, TankDispState> tankDisps = new Dictionary<Machine, TankDispState>();
        readonly Dictionary<Machine, ReagentHolder> reagentTanks = new Dictionary<Machine, ReagentHolder>();
        readonly Dictionary<Machine, int> coolerCups = new Dictionary<Machine, int>();

        TankDispState TankDisp(Machine m)
        {
            TankDispState s;
            if (!tankDisps.TryGetValue(m, out s))
            {
                s = new TankDispState();
                if (m.Type != null && m.Type.EndsWith("/oxygen")) s.Plasma = 0;
                if (m.Type != null && m.Type.EndsWith("/plasma")) s.Oxygen = 0;
                tankDisps[m] = s;
            }
            return s;
        }

        public int TankDispOxygen(Machine m) { return TankDisp(m).Oxygen; }
        public int TankDispPlasma(Machine m) { return TankDisp(m).Plasma; }

        /// <summary>ui_act oxygen / plasma: a tank into the hand.</summary>
        public string TankDispTake(CrewMember c, Machine m, bool plasma)
        {
            TankDispState s = TankDisp(m);
            if (plasma ? s.Plasma <= 0 : s.Oxygen <= 0) { plasma = !plasma; if (plasma ? s.Plasma <= 0 : s.Oxygen <= 0) return m.Name + " пуст."; }
            ItemEntity t = SpawnItem(plasma ? "/obj/item/tank/internals/plasma" : "/obj/item/tank/internals/oxygen", c.Position);
            if (t == null) return null;
            if (plasma) s.Plasma--; else s.Oxygen--;
            Give(c, t);
            Sfx("rustle", m.Center);
            return "Вы достаёте " + ItemName(t) + ". Осталось: кислород " + s.Oxygen + ", плазма " + s.Plasma + ".";
        }

        /// <summary>attackby: a tank back in.</summary>
        public string TankDispPut(CrewMember c, Machine m, ItemEntity e)
        {
            TankDispState s = TankDisp(m);
            bool plasma = e.Def.type.StartsWith("/obj/item/tank/internals/plasma"), oxy = e.Def.type.StartsWith("/obj/item/tank/internals/oxygen");
            if (!plasma && !oxy) return ItemName(e) + " не помещается в " + m.Name + ".";
            if (plasma ? s.Plasma >= TankDispenserCapacity : s.Oxygen >= TankDispenserCapacity) return m.Name + " больше не вмещает " + ItemName(e) + ".";
            Unhold(c, e);
            Destroy(e);
            if (plasma) s.Plasma++; else s.Oxygen++;
            return "Вы ставите баллон в " + m.Name + ".";
        }

        // ------------------------------------------------------------ reagent dispensers

        ReagentHolder ReagentTank(Machine m)
        {
            ReagentHolder h;
            if (reagentTanks.TryGetValue(m, out h)) return h;
            string reagent = "/datum/reagent/water";
            float volume = 1000f;
            if (m.Info != null && !string.IsNullOrEmpty(m.Info.id))
            {
                string[] p = m.Info.id.Split(';');
                if (p[0].StartsWith("/datum/reagent")) reagent = p[0];
                float v;
                if (p.Length > 1 && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v > 0f) volume = v;
            }
            h = new ReagentHolder(volume);
            if (reagent != "none") h.Add(reagent, volume, AtmosGrid.T20C);
            reagentTanks[m] = h;
            return h;
        }

        public float ReagentTankLeft(Machine m) { return ReagentTank(m).Total; }

        /// <summary>A container's afterattack on a dispenser: trans_to(container, amount_per_transfer_from_this).</summary>
        public string ReagentTankFill(CrewMember c, Machine m, ItemEntity e)
        {
            ReagentHolder to = HolderOf(e);
            if (to == null) return null;
            ReagentHolder from = ReagentTank(m);
            if (from.Total <= 0.01f) return m.Name + " пуст.";
            if (to.Free <= 0.01f) return ItemName(e) + ": полно.";
            float moved = from.TransferTo(to, Mathf.Max(5f, e.Def.transfer));
            Sfx("hiss", m.Center);
            return "Вы наполняете " + ItemName(e) + " из " + m.Name + ": " + moved.ToString("0.#") + " ед. (" + Mathf.RoundToInt(to.Total) + "/" + Mathf.RoundToInt(to.Volume) + ").";
        }

        /// <summary>water_cooler/on_attack_hand: a paper cup.</summary>
        public string CoolerCup(CrewMember c, Machine m)
        {
            int cups;
            if (!coolerCups.TryGetValue(m, out cups)) cups = 25;
            if (cups <= 0) return "Стаканчики закончились!";
            ItemEntity cup = SpawnItem("/obj/item/reagent_containers/food/drinks/sillycup", c.Position);
            if (cup == null) return null;
            coolerCups[m] = cups - 1;
            Give(c, cup);
            return "Вы берёте бумажный стаканчик. Осталось: " + (cups - 1) + ".";
        }
    }
}
