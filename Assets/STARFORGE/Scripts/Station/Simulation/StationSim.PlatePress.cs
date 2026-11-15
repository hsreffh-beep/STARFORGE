using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The license plate press of BM (game/machinery/prisonlabor.dm): prison labour. One empty plate goes in from the
    /// stack in hand; an empty hand works the press for 4 s (do_after 40, standing at it) and out comes a filled license
    /// plate, which cargo sells (exports: 50 cr a plate, elastic). It needs power.
    /// </summary>
    public partial class StationSim
    {
        public const float PlatePressTime = 4f;
        readonly HashSet<Machine> pressLoaded = new HashSet<Machine>();

        public bool PressLoaded(Machine m) { return pressLoaded.Contains(m); }

        /// <summary>attackby with empty plates: one into the press.</summary>
        public string PressLoad(CrewMember c, Machine m, ItemEntity e)
        {
            if (!Powered(m)) return m.Name + " должен быть включён.";
            if (pressLoaded.Contains(m)) return "В прессе уже есть пластина!";
            if (!e.Def.type.StartsWith("/obj/item/stack/license_plates/empty")) return null;
            UseStack(c, e, 1);
            pressLoaded.Add(m);
            Sfx("click", m.Center);
            return "Вы вставляете пустую пластину в пресс.";
        }

        /// <summary>work_press: the stamped plate comes out at the press.</summary>
        public string PressFinish(CrewMember c, Machine m)
        {
            if (!pressLoaded.Contains(m) || !Powered(m)) return null;
            if ((m.Center - c.Position).magnitude > 1.9f) return "Вы отошли от пресса.";
            pressLoaded.Remove(m);
            ItemEntity plate = SpawnItem("/obj/item/stack/license_plates/filled", m.Center + new Vector2(0f, -0.6f));
            if (plate != null) plate.Amount = 1;
            Sfx("clang", m.Center);
            return "Вы заканчиваете штамповать номерной знак!";
        }
    }
}
