using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM cryptographic sequencer (/obj/item/card/emag, cards_ids.dm): 30 uses (/empty none, /emagfake a dud); each
    /// successful emag_act spends one, a spent card only sparks. What it does here:
    ///  • a closed powered airlock: 0.6 s later it opens, its lights go out, it bolts open and loses main power
    ///    (open_sesame); a windoor opens and stays broken open;
    ///  • a secure closet or crate: the lock breaks open for good;
    ///  • an APC: the interface unlocks (anyone may set its channels);
    ///  • a vending machine: the product lock shorts out (no access check);
    ///  • a pool controller: the safeties go (frigid and scalding water, the drain).
    /// An emagged machine takes no second swipe.
    /// </summary>
    public partial class StationSim
    {
        readonly Dictionary<ItemEntity, int> emagUses = new Dictionary<ItemEntity, int>();
        readonly List<KeyValuePair<DoorState, float>> emagOpening = new List<KeyValuePair<DoorState, float>>();

        public static bool IsEmag(ItemDef d) { return d != null && (d.type.StartsWith("/obj/item/card/emag/") || d.type == "/obj/item/card/emag" || d.type == "/obj/item/card/emagfake"); }

        public int EmagUses(ItemEntity e)
        {
            int u;
            if (!emagUses.TryGetValue(e, out u)) { u = e.Def.type == "/obj/item/card/emag/empty" || e.Def.type == "/obj/item/card/emagfake" ? 0 : 30; emagUses[e] = u; }
            return u;
        }

        /// <summary>afterattack: the card spends a use only when the target took it.</summary>
        string SpendEmag(CrewMember c, ItemEntity e, System.Func<string> act)
        {
            int uses = EmagUses(e);
            if (uses <= 0) { Sfx("sparks", c.Position); return "Карта вспыхивает с небольшой искрой. Она сожжена!"; }
            string r = act();
            if (r == null) return null;
            if (r.StartsWith("!")) return r.Substring(1);   // not taken (already emagged, wrong state)
            emagUses[e] = --uses;
            Sfx("sparks", c.Position);
            return uses <= 0 ? r + " Карта шипит и искрится: зарядов не осталось." : r;
        }

        public string EmagDoor(CrewMember c, ItemEntity e, DoorState d)
        {
            if (!IsEmag(e.Def) || d == null) return null;
            return SpendEmag(c, e, () =>
            {
                if (d.Open || d.Emagged || d.Firelock || d.ButtonOnly) return "!Ничего не происходит.";
                if (!d.Info.windoor && !DoorPowered(d)) return "!Шлюз без питания — секвенсору нечего взламывать.";
                d.Emagged = true;
                emagOpening.Add(new KeyValuePair<DoorState, float>(d, Elapsed + 0.6f));   // addtimer(open_sesame, 6)
                return d.Info.windoor ? "Панель доступа дымится — дверь открывается." : "Шлюз искрит и с лязгом распахивается.";
            });
        }

        public string EmagMachine(CrewMember c, ItemEntity e, Machine m)
        {
            if (!IsEmag(e.Def) || m == null) return null;
            if (m.Cls == "closet" || m.Cls == "crate")
                return SpendEmag(c, e, () =>
                {
                    bool secure = m.Locked || m.Info.access.Length > 0 || m.Info.oneAccess.Length > 0;
                    if (!secure || m.Emagged) return "!Здесь нечего взламывать.";
                    m.Emagged = true; m.Locked = false;
                    if (ContainerChanged != null) ContainerChanged(m);
                    return "Из " + m.Name + " летят искры — замок сломан.";
                });
            if (m.Cls == "apc")
                return SpendEmag(c, e, () =>
                {
                    if (m.Emagged) return "!Интерфейс уже взломан.";
                    if (m.Broken) return "!Ничего не происходит.";
                    m.Emagged = true;
                    return "Интерфейс APC взломан.";
                });
            if (m.Cls == "vending")
                return SpendEmag(c, e, () =>
                {
                    if (m.Emagged) return "!Замок товаров уже сломан.";
                    m.Emagged = true;
                    return "Вы закорачиваете замок товаров " + m.Name + ".";
                });
            if (m.Cls == "holodeck")
                return SpendEmag(c, e, () =>
                {
                    if (m.Emagged) return "!Протоколы уже сломаны.";
                    m.Emagged = true;
                    return "Вы резко повышаете мощность проектора и отключаете протоколы безопасности.";
                });
            if (m.Cls == "pool_controller")
                return SpendEmag(c, e, () =>
                {
                    PoolState p = PoolOfController(m);
                    if (p == null || m.Emagged) return "!Предохранители уже отключены.";
                    m.Emagged = true;
                    p.TemperatureUnlocked = true; p.Drainable = true;
                    return "Вы отключаете предохранители " + m.Name + ".";
                });
            return null;
        }

        void TickEmag()
        {
            for (int i = emagOpening.Count - 1; i >= 0; i--)
            {
                if (Elapsed < emagOpening[i].Value) continue;
                DoorState d = emagOpening[i].Key;
                emagOpening.RemoveAt(i);
                d.Open = true;
                d.Forced = true;
                if (!d.Info.windoor)
                {
                    d.Bolted = true;          // locked = TRUE
                    d.Unpowered = true;       // loseMainPower
                    Sfx("bolts_down", new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f));
                }
            }
        }
    }
}
