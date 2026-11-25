using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The airlock painter (BM code/game/objects/items/airlock_painter.dm, airlock.dm change_paintjob): a click on an
    /// airlock with it in hand offers BM's paint jobs; the chosen one gives the door that airlock's look (its closed,
    /// open and moving frames, taken from a door of that kind on the map), its access untouched. A glass door takes only
    /// a job that has a glass version. Each job spends one charge of its toner cartridge (5, BM /obj/item/toner); an
    /// empty painter takes a fresh cartridge from the painter's own inventory.
    /// </summary>
    public partial class StationSim
    {
        public const string AirlockPainter = "/obj/item/airlock_painter";
        public const int PainterCharges = 5;

        /// <summary>BM available_paint_jobs, in its order, with their names in Russian.</summary>
        public static readonly string[][] PaintJobs =
        {
            new[] { "Общий", "/obj/machinery/door/airlock/public" },
            new[] { "Инженерный", "/obj/machinery/door/airlock/engineering" },
            new[] { "Атмосферный", "/obj/machinery/door/airlock/atmos" },
            new[] { "Охрана", "/obj/machinery/door/airlock/security" },
            new[] { "Командование", "/obj/machinery/door/airlock/command" },
            new[] { "Медицинский", "/obj/machinery/door/airlock/medical" },
            new[] { "Вирусология", "/obj/machinery/door/airlock/virology" },
            new[] { "Исследования", "/obj/machinery/door/airlock/research" },
            new[] { "Морозильник", "/obj/machinery/door/airlock/freezer" },
            new[] { "Наука", "/obj/machinery/door/airlock/science" },
            new[] { "Шахта", "/obj/machinery/door/airlock/mining" },
            new[] { "Техтоннели", "/obj/machinery/door/airlock/maintenance" },
            new[] { "Внешний", "/obj/machinery/door/airlock/external" },
            new[] { "Внешний техтоннель", "/obj/machinery/door/airlock/maintenance/external" },
            new[] { "Стандартный", "/obj/machinery/door/airlock" },
        };

        readonly Dictionary<int, int> painterInk = new Dictionary<int, int>();

        public static bool IsAirlockPainter(ItemDef d) { return d != null && d.type == AirlockPainter; }

        public int PainterInk(ItemEntity painter)
        {
            int n;
            return painter != null && painterInk.TryGetValue(painter.Id, out n) ? n : PainterCharges;
        }

        static bool IsGlassDoor(StationDoor d) { return d.type != null && d.type.Contains("/glass"); }

        /// <summary>The door on the map whose look a paint job copies (same glass-ness as the door painted), or null.</summary>
        StationDoor PaintTemplate(string job, bool glass)
        {
            string want = glass ? job + "/glass" : job;
            foreach (DoorState d in Map.Doors)
            {
                StationDoor i = d.Info;
                if (d.Gone || i.kind != "airlock" || i.spanX != 0 || i.spanY != 0 || i.type != want) continue;
                if (i.closed < 0) continue;
                return i;
            }
            return null;
        }

        /// <summary>The jobs this door can take (those with a door of that look on the map).</summary>
        public List<string[]> PaintJobsFor(DoorState door)
        {
            List<string[]> r = new List<string[]>();
            if (door == null || door.Info.kind != "airlock") return r;
            bool glass = IsGlassDoor(door.Info);
            foreach (string[] j in PaintJobs) if (PaintTemplate(j[1], glass) != null) r.Add(j);
            return r;
        }

        public string PaintAirlock(CrewMember c, ItemEntity painter, DoorState door, string job)
        {
            if (painter == null || !IsAirlockPainter(painter.Def)) return "Нужен краскопульт для шлюзов.";
            if (door == null || door.Gone || door.Info.kind != "airlock") return "Красить можно только шлюзы.";
            Vector2 at = new Vector2(door.Info.x + 0.5f, door.Info.y + 0.5f);
            if ((at - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            int ink = PainterInk(painter);
            if (ink < 1)
            {
                ItemEntity toner = Items.Find(e => e.Holder == c && e.Def.type.StartsWith("/obj/item/toner"));
                if (toner == null) return "Краскопульт пуст: нужен картридж с тонером.";
                Destroy(toner);
                ink = toner.Def.type == "/obj/item/toner/large" ? 15 : PainterCharges;
                Sfx("click", c.Position);
            }
            bool glass = IsGlassDoor(door.Info);
            StationDoor t = PaintTemplate(job, glass);
            if (t == null) return glass ? "Этот окрас не делают для стеклянных шлюзов." : "Нет образца такого окраса.";
            painterInk[painter.Id] = ink - 1;
            door.Info.closed = t.closed;
            door.Info.open = t.open;
            door.Info.anim = t.anim;
            door.Info.type = t.type;
            Sfx("spray", c.Position);
            Effect("mist", c.Position, at, new Color(0.8f, 0.8f, 0.85f), 0.45f);
            if (ObjectsChanged != null) ObjectsChanged(new Int2(door.Info.x, door.Info.y));
            return null;
        }
    }
}
