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

        // ------------------------------------------------------------ the decal painter (BM /obj/item/airlock_painter/decal)

        public class PaintedDecal { public Int2 Cell; public string Sprite; public int Dir; }
        public readonly List<PaintedDecal> PaintedDecals = new List<PaintedDecal>();
        readonly Dictionary<int, string> decalColor = new Dictionary<int, string>();
        public const string DecalPainter = "/obj/item/airlock_painter/decal";
        public static bool IsDecalPainter(ItemDef d) { return d != null && d.type.StartsWith(DecalPainter); }

        /// <summary>BM decal_list, in its order, with their names in Russian.</summary>
        public static readonly string[][] DecalJobs =
        {
            new[] { "warningline", "Предупредительная линия" }, new[] { "warninglinecorner", "Угол линии" }, new[] { "caution", "Надпись «Осторожно»" },
            new[] { "arrows", "Стрелки" }, new[] { "stand_clear", "Надпись «Не стоять»" }, new[] { "bot", "Рамка для бота" },
            new[] { "box", "Квадрат" }, new[] { "box_corners", "Уголки квадрата" },
        };

        public string DecalColorOf(ItemEntity painter) { string c; return painter != null && decalColor.TryGetValue(painter.Id, out c) ? c : "yellow"; }

        /// <summary>BM color_list: yellow, red, white in turn.</summary>
        public string CycleDecalColor(ItemEntity painter)
        {
            string c = DecalColorOf(painter);
            c = c == "yellow" ? "red" : c == "red" ? "white" : "yellow";
            decalColor[painter.Id] = c;
            return "Цвет разметки: " + (c == "yellow" ? "жёлтый" : c == "red" ? "красный" : "белый") + ".";
        }

        /// <summary>A decal on the floor, turned the way the painter faces (BM stored_dir), one toner charge.</summary>
        public string PaintDecal(CrewMember c, ItemEntity painter, Int2 cell, string decal)
        {
            if (painter == null || !IsDecalPainter(painter.Def)) return "Нужен краскопульт для разметки.";
            if (!Map.InBounds(cell.x, cell.y) || Map.File.turfKind[Map.Index(cell.x, cell.y)] != StationFile.TurfFloor) return "Разметку наносят на пол.";
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            int ink = PainterInk(painter);
            if (ink < 1)
            {
                ItemEntity toner = Items.Find(e => e.Holder == c && e.Def.type.StartsWith("/obj/item/toner"));
                if (toner == null) return "Краскопульт пуст: нужен картридж с тонером.";
                Destroy(toner);
                ink = toner.Def.type == "/obj/item/toner/large" ? 15 : PainterCharges;
            }
            painterInk[painter.Id] = ink - 1;
            string col = DecalColorOf(painter);
            PaintedDecals.RemoveAll(d => d.Cell == cell && d.Sprite.StartsWith("decal_" + decal + (col == "yellow" ? "" : "_" + col)) );
            PaintedDecals.Add(new PaintedDecal { Cell = cell, Sprite = "decal_" + decal + (col == "yellow" ? "" : "_" + col), Dir = Mathf.Clamp(c.Facing, 0, 3) });
            Sfx("spray", c.Position);
            Effect("mist", c.Position, new Vector2(cell.x + 0.5f, cell.y + 0.5f), new Color(0.9f, 0.85f, 0.3f), 0.4f);
            return null;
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
