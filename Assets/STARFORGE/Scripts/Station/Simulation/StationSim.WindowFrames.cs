using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM /obj/structure/window construction states. A plain pane: a screwdriver fastens or unfastens it from the floor,
    /// a wrench takes an unfastened one apart. A reinforced pane sits screwed into its frame: screwdriver (unscrew from
    /// the frame), crowbar (pry it out of the frame), screwdriver (unscrew the frame from the floor), wrench (take apart).
    /// A plasma-reinforced pane (extra_reinforced) first has security screws: a welder on harm intent heats them (they
    /// cool back in 30 s), a screwdriver takes them out, a crowbar pops the panel, wirecutters cut the bars, a wrench
    /// unbolts it from the frame. Every step goes back with the same tool. A welder on help intent mends cracks.
    /// Grilles: a screwdriver fastens or unfastens one, wirecutters cut it into rods.
    /// </summary>
    public partial class StationSim
    {
        // reinforced: 0 screwed to frame, 1 in frame, 2 out of frame; plasma-reinforced also 10 secure, 11 bolts heated,
        // 12 bolts out, 13 popped, 14 bars cut. Plain panes and grilles only use looseWindows / looseGrilles.
        readonly Dictionary<int, int> windowStage = new Dictionary<int, int>();
        readonly Dictionary<int, float> boltsHeatedAt = new Dictionary<int, float>();
        readonly HashSet<int> looseGrilles = new HashSet<int>();

        static bool Reinforced(StationObject o) { return o.type.Contains("reinforced"); }
        static bool ExtraReinforced(StationObject o) { return o.type.Contains("plasma") && o.type.Contains("reinforced"); }

        int WindowStage(int k)
        {
            StationObject o = Map.File.objects[k];
            int st;
            if (!windowStage.TryGetValue(k, out st)) st = ExtraReinforced(o) ? 10 : 0;
            float at;
            if (st == 11 && boltsHeatedAt.TryGetValue(k, out at) && Elapsed - at > 30f) { st = 10; windowStage[k] = 10; boltsHeatedAt.Remove(k); }
            return st;
        }

        public bool WindowLoose(int k) { return looseWindows.Contains(k); }
        public bool GrilleLoose(int k) { return looseGrilles.Contains(k); }

        /// <summary>Examine line for the pane's construction state (empty when it is whole and fastened).</summary>
        public string WindowStateText(int k)
        {
            StationObject o = Map.File.objects[k];
            if (o.kind == "grille") return looseGrilles.Contains(k) ? "Решётка не прикручена к полу." : "";
            if (o.kind != "window") return "";
            if (looseWindows.Contains(k)) return "Рама не прикручена к полу.";
            if (!Reinforced(o)) return "";
            switch (WindowStage(k))
            {
                case 1: return "Стекло откручено от рамы.";
                case 2: return "Стекло вынуто из рамы.";
                case 11: return "Защитные винты раскалены добела.";
                case 12: return "Защитные винты сняты, по краю стекла зазор.";
                case 13: return "Панель выдавлена, видны тонкие прутья.";
                case 14: return "Прутья перерезаны, видны болты рамы.";
                default: return "";
            }
        }

        BuildStep PlanGrille(CrewMember c, int k, ItemEntity h)
        {
            StationObject o = Map.File.objects[k];
            Int2 cell = new Int2(o.x, o.y);
            if (Tool(h, "screwdriver"))
            {
                bool loose = looseGrilles.Contains(k);
                return Step(loose ? "Прикручиваете решётку" : "Откручиваете решётку", 1f, () =>
                {
                    if (Map.Removed[k] || looseGrilles.Contains(k) != loose) return null;
                    if (loose) looseGrilles.Remove(k); else looseGrilles.Add(k);
                    Sfx("screwdriver", c.Position);
                    return loose ? "Решётка прикручена к полу." : "Решётка откручена от пола.";
                });
            }
            if (Tool(h, "wirecutter")) return Step("Перекусываете решётку", 1.5f, () => { if (Map.Removed[k]) return null; Map.RemoveObject(k); looseGrilles.Remove(k); DropStack(Rods, 2, cell); Sfx("wirecut", c.Position); Changed(cell); return "Решётка разобрана: два прута."; });
            return null;
        }

        BuildStep PlanWindow(CrewMember c, int k, ItemEntity h)
        {
            StationObject o = Map.File.objects[k];
            Int2 cell = new Int2(o.x, o.y);
            if (LitWelder(h) && c.Intent == IntentHelp)
            {
                if (Integrity(k) >= MaxIntegrity(o)) return Step("Окно цело", 0f, () => "Окно и так в порядке.");
                return Step("Чините окно", 4f, () => { if (Map.Removed[k]) return null; objIntegrity[k] = MaxIntegrity(o); Sfx("welder", c.Position); Changed(cell); return "Окно починено."; });
            }
            bool loose = looseWindows.Contains(k);
            int st = Reinforced(o) ? WindowStage(k) : 2;   // a plain pane behaves as if it were out of its frame
            Func<int, bool> same = s => !Map.Removed[k] && looseWindows.Contains(k) == loose && (Reinforced(o) ? WindowStage(k) : 2) == s;
            Func<int, string, float, string, string, BuildStep> go = (next, label, secs, sfx, msg) => Step(label, secs, () =>
            {
                if (!same(st)) return null;
                windowStage[k] = next;
                if (next == 11) boltsHeatedAt[k] = Elapsed; else boltsHeatedAt.Remove(k);
                Sfx(sfx, c.Position);
                Changed(cell);
                return msg;
            });
            if (loose)
            {
                if (Tool(h, "screwdriver")) return Step("Прикручиваете раму к полу", 2f, () => { if (!same(st)) return null; looseWindows.Remove(k); Sfx("screwdriver", c.Position); Changed(cell); return "Рама прикручена к полу."; });
                if (Tool(h, "wrench")) return Step("Разбираете окно", 2f, () =>
                {
                    if (!same(st)) return null;
                    Map.RemoveObject(k);
                    looseWindows.Remove(k); windowStage.Remove(k); boltsHeatedAt.Remove(k);
                    bool full = o.type.Contains("fulltile") || Mathf.Abs(o.px) < 1f && Mathf.Abs(o.py) < 1f;
                    DropStack(o.type.Contains("plasma") ? (Reinforced(o) ? "/obj/item/stack/sheet/plasmarglass" : "/obj/item/stack/sheet/plasmaglass") : Reinforced(o) ? RGlass : Glass, full ? 2 : 1, cell);
                    Atmos.ActivateAround(Map.Index(cell.x, cell.y));
                    Sfx("ratchet", c.Position);
                    Changed(cell);
                    return "Окно разобрано на стекло.";
                });
                return null;
            }
            switch (st)
            {
                case 0:
                    if (Tool(h, "screwdriver")) return go(1, "Откручиваете стекло от рамы", 2f, "screwdriver", "Стекло откручено от рамы.");
                    break;
                case 1:
                    if (Tool(h, "screwdriver")) return go(ExtraReinforced(o) ? 10 : 0, "Прикручиваете стекло к раме", 2f, "screwdriver", "Стекло прикручено к раме.");
                    if (Tool(h, "crowbar")) return go(2, "Вынимаете стекло из рамы", 2f, "crowbar", "Стекло вынуто из рамы.");
                    break;
                case 2:
                    if (Tool(h, "crowbar") && Reinforced(o)) return go(1, "Вставляете стекло в раму", 2f, "crowbar", "Стекло в раме.");
                    if (Tool(h, "screwdriver")) return Step("Откручиваете раму от пола", 2f, () => { if (!same(st)) return null; looseWindows.Add(k); Sfx("screwdriver", c.Position); Changed(cell); return "Рама откручена от пола."; });
                    break;
                case 10:
                    if (LitWelder(h) && c.Intent == IntentHarm) return go(11, "Нагреваете защитные винты", 18f, "welder", "Защитные винты раскалены добела.");
                    break;
                case 11:
                    if (Tool(h, "screwdriver")) return go(12, "Выкручиваете раскалённые винты", 8f, "screwdriver", "Винты сняты, по краю стекла зазор.");
                    break;
                case 12:
                    if (Tool(h, "crowbar")) return go(13, "Выдавливаете панель", 5f, "crowbar", "Панель выдавлена: под ней тонкие прутья.");
                    if (Tool(h, "screwdriver")) return go(10, "Закручиваете защитные винты", 8f, "screwdriver", "Защитные винты на месте.");
                    break;
                case 13:
                    if (Tool(h, "wirecutter")) return go(14, "Перерезаете прутья", 3f, "wirecut", "Прутья перерезаны, видны болты рамы.");
                    if (Tool(h, "crowbar")) return go(12, "Вставляете панель", 5f, "crowbar", "Панель на месте.");
                    break;
                case 14:
                    if (Tool(h, "wrench")) return Step("Откручиваете болты рамы", 5f, () => { if (!same(st)) return null; windowStage[k] = 2; looseWindows.Add(k); Sfx("ratchet", c.Position); Changed(cell); return "Болты сняты: стекло свободно."; });
                    break;
            }
            return null;
        }
    }
}
