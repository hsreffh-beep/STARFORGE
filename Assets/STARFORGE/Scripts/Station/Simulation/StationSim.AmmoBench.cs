using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The ammunitions workbench (WhiteMoon modular_skyrat/modules/ammo_workbench): a lathe-like machine with a slot for a
    /// magazine, ammo box or clip, which it fills round by round (1.8 s each) from the metal loaded into it. Metal sheets go
    /// in from the hand (up to 50; a sheet makes 4 rounds at the base efficiency); a magazine goes in the slot; an empty
    /// hand takes the magazine out. The rounds are whatever the magazine takes. Board: 2 servos (manipulators), 2 matter
    /// bins, 2 micro-lasers; researched with advanced weaponry.
    /// </summary>
    public partial class StationSim
    {
        public const string AmmoBenchType = "/obj/machinery/ammo_workbench", AmmoBenchBoard = "/obj/item/circuitboard/machine/ammo_workbench";
        const float AmmoBenchRoundTime = 1.8f, AmmoBenchRoundsPerSheet = 4f, AmmoBenchMaxSheets = 50f;

        public static bool IsAmmoContainer(ItemDef d) { return d != null && d.kind == "ammo" && d.maxAmmo > 1; }

        public string UseAmmoBench(CrewMember c, Machine m, ItemEntity held)
        {
            if (held != null && held.Def.type == "/obj/item/stack/sheet/metal")
            {
                int room = Mathf.FloorToInt(AmmoBenchMaxSheets - m.Charge / AmmoBenchRoundsPerSheet);
                int n = Mathf.Min(room, held.Amount);
                if (n < 1) return "Верстак полон металла.";
                m.Charge += n * AmmoBenchRoundsPerSheet;
                UseStack(c, held, n);
                Sfx("click", m.Center);
                return "Вы загружаете " + n + " " + Plural(n, "лист", "листа", "листов") + " металла (хватит на " + Mathf.FloorToInt(m.Charge) + " патронов).";
            }
            if (held != null && IsAmmoContainer(held.Def))
            {
                if (m.Contents.Count > 0) return "В слоте уже есть " + m.Contents[0].Def.name + ".";
                c.Hands[c.ActiveHand] = null;
                held.Holder = null;
                StoreIn(m, held);
                Sfx("click", m.Center);
                return held.Def.name + " в слоте: " + held.Rounds + "/" + held.Def.maxAmmo + (m.Charge < 1f ? ". Нужен металл." : ". Набивка пошла.");
            }
            if (held == null)
            {
                if (m.Contents.Count == 0) return "Слот пуст. Металла на " + Mathf.FloorToInt(m.Charge) + " патронов.";
                ItemEntity e = m.Contents[0];
                m.Contents.Remove(e);
                e.Container = null;
                c.Hands[c.ActiveHand] = e;
                e.Holder = c;
                Sfx("click", m.Center);
                return "Вы забираете " + e.Def.name + " (" + e.Rounds + "/" + e.Def.maxAmmo + ").";
            }
            return "Сюда идут магазины, коробки патронов и листы металла.";
        }

        readonly Dictionary<Machine, float> ammoBenchT = new Dictionary<Machine, float>();

        void TickAmmoBenches(float dt)
        {
            foreach (Machine m in machinesByClass("ammo_workbench"))
            {
                m.Active = 0f;
                if (m.Contents.Count == 0 || m.Broken || !AreaPowered(m.Area)) continue;
                ItemEntity mag = m.Contents[0];
                if (mag.Rounds >= mag.Def.maxAmmo || m.Charge < 1f) continue;
                m.Active = 1f;
                float t;
                ammoBenchT.TryGetValue(m, out t);
                t += dt;
                ammoBenchT[m] = t >= AmmoBenchRoundTime ? 0f : t;
                if (t < AmmoBenchRoundTime) continue;
                mag.Rounds++;
                m.Charge -= 1f;
                if (mag.Rounds >= mag.Def.maxAmmo) Sfx("ping", m.Center);
            }
        }
    }
}
