using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class CargoMark { public Int2 Cell; public string Name; public ItemEntity Parent; }

    /// <summary>
    /// The cargo teleporter (WhiteMoon modular_skyrat/modules/cargo_teleporter): used in hand it lays a glowing cargo mark
    /// under your feet (three per teleporter), named after the area and a six-digit number. Used on a tile next to you it
    /// asks which mark (any teleporter's) and sends every loose item lying there to it, leaving a little ash; 8 s cooldown.
    /// Used on one of the marks it takes it up. Printed at the protolathe after bluespace theory.
    /// </summary>
    public partial class StationSim
    {
        public const string CargoTeleporter = "/obj/item/cargo_teleporter";
        public readonly List<CargoMark> CargoMarks = new List<CargoMark>();
        readonly Dictionary<ItemEntity, float> cargoTeleReady = new Dictionary<ItemEntity, float>();

        public string PlaceCargoMark(CrewMember c, ItemEntity tele)
        {
            if (CargoMarks.FindAll(m => m.Parent == tele).Count >= 3) return "Этим телепортером можно поставить только три метки.";
            if (CargoMarks.Exists(m => m.Cell == c.Cell)) return "Здесь уже есть метка.";
            StationArea a = Map.AreaAt(c.Cell.x, c.Cell.y);
            CargoMarks.Add(new CargoMark { Cell = c.Cell, Parent = tele, Name = (a != null ? a.name : "Космос") + " (" + rng.Next(100000, 1000000) + ")" });
            Sfx("click", c.Position);
            return "Вы ставите грузовую метку под ноги.";
        }

        public CargoMark CargoMarkAt(Int2 cell) { return CargoMarks.Find(m => m.Cell == cell); }

        public string RemoveCargoMark(CrewMember c, CargoMark m)
        {
            CargoMarks.Remove(m);
            Sfx("click", new Vector2(m.Cell.x + 0.5f, m.Cell.y + 0.5f));
            return "Вы снимаете метку телепортером.";
        }

        /// <summary>Null when it can go; otherwise why not.</summary>
        public string CargoTeleCheck(CrewMember c, ItemEntity tele, Int2 from)
        {
            float ready;
            if (cargoTeleReady.TryGetValue(tele, out ready) && Elapsed < ready) return "Телепортер ещё перезаряжается.";
            if (Mathf.Abs(from.x - c.Cell.x) > 1 || Mathf.Abs(from.y - c.Cell.y) > 1) return "Слишком далеко.";
            if (CargoMarks.Count == 0) return "Нет ни одной грузовой метки.";
            List<ItemEntity> here = ItemsAt(from);
            if (here == null || !here.Exists(e => !e.Def.anchored)) return "Здесь нечего отправлять.";
            return null;
        }

        public string CargoTeleport(CrewMember c, ItemEntity tele, Int2 from, CargoMark to)
        {
            string why = CargoTeleCheck(c, tele, from);
            if (why != null) return why;
            if (!CargoMarks.Contains(to)) return "Метки больше нет.";
            List<ItemEntity> here = ItemsAt(from);
            int n = 0;
            foreach (ItemEntity e in here.ToArray())
            {
                if (e.Def.anchored) continue;
                RemoveFromCell(e);
                e.Pos = new Vector2(to.Cell.x + 0.5f, to.Cell.y + 0.5f) + Random.insideUnitCircle * 0.2f;
                AddToCell(e);
                n++;
            }
            if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(to.Cell); }
            Vector2 fp = new Vector2(from.x + 0.5f, from.y + 0.5f);
            Sfx("sparks", fp);
            Sfx("sparks", new Vector2(to.Cell.x + 0.5f, to.Cell.y + 0.5f));
            cargoTeleReady[tele] = Elapsed + 8f;
            return "Отправлено на метку «" + to.Name + "»: " + n + " " + Plural(n, "предмет", "предмета", "предметов") + ".";
        }
    }
}
