using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ChemMine { public ItemEntity Plate, Charge; public Int2 Cell; public CrewMember Planter; public float SafeUntil; }

    /// <summary>
    /// The chemical mine (SierraBay12 mods/utility_items chem_mine.dm): a pressure plate that takes a sealed chemical
    /// grenade (beakers and igniter, made ready with a screwdriver: StationSim.ChemGrenades); used in hand with the
    /// grenade in the other hand it takes 4 s to plant on the tile you stand on. Planted, it lies flat and nearly unseen
    /// (a faint blinking light); whoever steps on it, after its planter has had 3 s to step away, sets off the grenade's
    /// mix right there. A screwdriver on a planted mine (with care) disarms it and gives the plate and the grenade back.
    /// </summary>
    public partial class StationSim
    {
        public const string MinePlate = "/obj/item/mine/chem_mine";
        public readonly List<ChemMine> ChemMines = new List<ChemMine>();

        /// <summary>attack_self of the plate with a ready grenade in the other hand: StationGame runs the 4 s, then PlantMine.</summary>
        public string MineCheck(CrewMember c, ItemEntity plate, out ItemEntity charge)
        {
            charge = null;
            foreach (ItemEntity h in c.Hands) if (h != null && h != plate && IsBuildableCasing(h.Def) && h.Mode == CasingReady) charge = h;
            if (charge == null) return "Во второй руке нужна собранная и запломбированная химическая граната.";
            if (ChemMines.Exists(m => m.Cell == c.Cell)) return "Здесь уже стоит мина.";
            return null;
        }

        public string PlantMine(CrewMember c, ItemEntity plate, ItemEntity charge)
        {
            if (plate == null || charge == null || plate.Holder != c || charge.Holder != c) return "Не вышло.";
            Unhold(c, plate);
            Unhold(c, charge);
            RemoveFromCell(plate);
            RemoveFromCell(charge);
            Items.Remove(plate);
            Items.Remove(charge);
            ChemMines.Add(new ChemMine { Plate = plate, Charge = charge, Cell = c.Cell, Planter = c, SafeUntil = Elapsed + 3f });
            Sfx("armbomb", c.Position);
            return "Мина установлена. У вас 3 секунды, чтобы отойти.";
        }

        /// <summary>Three plates lie in chemistry at round start, by the ChemMaster.</summary>
        void SeedMinePlates()
        {
            List<Machine> l = MachinesOf("chem_master");
            if (l.Count == 0) return;
            Vector2 at = FreeSpotNear(l[0].Center);
            for (int i = 0; i < 3; i++) SpawnItem(MinePlate, at + new Vector2(i * 0.1f, 0f));
        }

        public ChemMine MineAt(Int2 cell) { return ChemMines.Find(m => m.Cell == cell); }

        /// <summary>A screwdriver on a planted mine: disarmed, the plate and the grenade come back.</summary>
        public string DisarmMine(CrewMember c, ChemMine m)
        {
            if ((new Vector2(m.Cell.x + 0.5f, m.Cell.y + 0.5f) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            ChemMines.Remove(m);
            Vector2 at = new Vector2(m.Cell.x + 0.5f, m.Cell.y + 0.5f);
            foreach (ItemEntity e in new[] { m.Plate, m.Charge }) { e.Pos = at; Items.Add(e); AddToCell(e); }
            if (ItemsChanged != null) ItemsChanged(m.Cell);
            Sfx("screwdriver", c.Position);
            return "Вы осторожно обезвреживаете мину.";
        }

        void TickChemMines(float dt)
        {
            for (int k = ChemMines.Count - 1; k >= 0; k--)
            {
                ChemMine m = ChemMines[k];
                CrewMember on = Crew.Find(c => !c.Dead && !c.InTransit && c.Cell == m.Cell && (c != m.Planter || Elapsed >= m.SafeUntil));
                if (on == null) continue;
                ChemMines.RemoveAt(k);
                Vector2 at = new Vector2(m.Cell.x + 0.5f, m.Cell.y + 0.5f);
                Notice("Под ногами " + on.FirstName + " щёлкает мина!", on);
                m.Charge.Pos = at;
                Items.Add(m.Charge);
                DetonateCasing(m.Charge);
            }
        }
    }
}
