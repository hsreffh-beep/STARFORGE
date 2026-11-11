using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Crew command after Barotrauma's command interface and RimWorld's work tab: orders to one or many people
    /// (follow, hold position, move to a point, back to work, repair, fight fires and breaches, treat the wounded,
    /// detain the wanted, evacuate, dismiss) and per-person work priorities (1 first … 4 last, off) that the AI
    /// honours when it picks jobs from the department board — also outside its own department when allowed.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] CommandNames = { "Следовать за мной", "Ждать здесь", "Идти в точку", "Вернуться к работе", "Чинить поломки", "Пожары и пробоины", "Лечить раненых", "Задержать нарушителя", "Эвакуация", "Отбой" };
        public static readonly string[] CommandHints = {
            "Идут за вами, пока не отпустите.", "Стоят на месте две минуты.", "Кликните по карте: дойдут и будут ждать там.",
            "Бросают приказ и возвращаются к делам отдела.", "Берут ближайшие поломки: машины, APC, свет, кабели, трубы.",
            "Тушат огонь и заделывают пробоины.", "Ищут раненых и лечат или несут в медбей.", "Задерживают ближайшего в розыске.",
            "Идут в зал прибытия к шаттлу.", "Снимают все приказы." };
        static readonly TaskKind[][] CommandTasks = {
            null, null, null, null,
            new[] { TaskKind.Repair, TaskKind.FixPower, TaskKind.ReplaceLight, TaskKind.RepairCable, TaskKind.RepairPipe, TaskKind.RepairBorg, TaskKind.FixAtmos },
            new[] { TaskKind.Extinguish, TaskKind.SealBreach },
            new[] { TaskKind.Medical },
            null, null, null };

        public static readonly string[] WorkNames = { "Ремонт", "Питание", "Свет", "Уборка", "Медицина", "Тушение", "Атмос", "Пробоины", "Двигатель", "Запуск двигателя", "Киборги", "Солнечные панели", "Кабели", "Трубы" };

        /// <summary>RimWorld priority of a task kind for a person: -1 by department (default), 0 off, 1..4.</summary>
        public static int WorkPriority(CrewMember c, TaskKind k)
        {
            return c.WorkPriority != null && (int)k < c.WorkPriority.Length ? c.WorkPriority[(int)k] : -1;
        }

        public static void SetWorkPriority(CrewMember c, TaskKind k, int p)
        {
            if (c.WorkPriority == null) { c.WorkPriority = new int[System.Enum.GetValues(typeof(TaskKind)).Length]; for (int i = 0; i < c.WorkPriority.Length; i++) c.WorkPriority[i] = -1; }
            c.WorkPriority[(int)k] = p;
        }

        /// <summary>Score factor for a task from the person's priority: 1 is done first, 4 last.</summary>
        static float PriorityBonus(CrewMember c, TaskKind k)
        {
            int p = WorkPriority(c, k);
            return p <= 0 ? 0f : (4 - p) * 25f;
        }

        public bool WouldObey(CrewMember from, CrewMember to)
        {
            if (to == null || to.IsPlayer || to.Dead) return false;
            bool authority = from.Job != null && (from.Job.id == "captain" || (from.Job.head && from.Department == to.Department)
                             || (to.IsSilicon && (from.Department == "robotics" || from.Department == "science")));
            return authority || to.OpinionOf(from) >= 25f;
        }

        /// <summary>A command to several people at once. Returns how many took it.</summary>
        public int Command(CrewMember from, List<CrewMember> to, int cmd, Int2 point)
        {
            int n = 0;
            foreach (CrewMember c in to)
            {
                if (c == null || c.IsPlayer || !c.CanAct) continue;
                switch (cmd)
                {
                    case 0: if (GiveOrder(from, c, 0, null)) n++; break;
                    case 1: if (GiveOrder(from, c, 1, null)) n++; break;
                    case 2: if (OrderGoTo(from, c, point)) n++; break;
                    case 3: case 9: if (GiveOrder(from, c, 2, null)) n++; break;
                    case 4: case 5: case 6:
                        {
                            StationTask t = NearestTaskOf(c, CommandTasks[cmd]);
                            if (t != null) { if (GiveOrder(from, c, 3, t)) n++; }
                            else Say(c, cmd == 6 ? "Раненых не вижу." : cmd == 5 ? "Ни огня, ни пробоин не вижу." : "Поломок не вижу, всё работает.");
                            break;
                        }
                    case 7:
                        {
                            CrewMember perp = null;
                            float bd = float.MaxValue;
                            foreach (CrewMember o in Crew)
                            {
                                if (o == c || o.Dead || !IsWanted(o) || o.Cuffed) continue;
                                float d = (o.Position - c.Position).sqrMagnitude;
                                if (d < bd) { bd = d; perp = o; }
                            }
                            if (perp == null) { Say(c, "В розыске никого."); break; }
                            if (!WouldObey(from, c)) { Say(c, Line("order_refuse", c, from)); break; }
                            Objective a = new Objective { Kind = ObjKind.Arrest, Target = perp, FromOrder = true, OrderedBy = from, Text = "задерживает " + perp.FirstName };
                            SecurityIncident inc = Incidents.Find(i => i.Perp == perp && !i.Resolved);
                            if (inc == null) { ReportCrime(perp, CrimeKind.Hooliganism, "розыск по приказу", 2); inc = Incidents.Find(i => i.Perp == perp && !i.Resolved); }
                            a.Incident = inc;
                            if (inc == null) break;
                            SetObjective(c, a, CrewActivity.Order);
                            Say(c, Line("order_ack", c, from));
                            n++;
                            break;
                        }
                    case 8:
                        {
                            List<Int2> spots = Map.RoleSpots("arrivals") ?? Map.Arrivals;
                            if (spots == null || spots.Count == 0) break;
                            if (OrderGoTo(from, c, spots[RandRange(0, spots.Count)])) n++;
                            break;
                        }
                }
            }
            return n;
        }

        StationTask NearestTaskOf(CrewMember c, TaskKind[] kinds)
        {
            StationTask best = null;
            float bd = float.MaxValue;
            foreach (StationTask t in Tasks)
            {
                if (t.Done || System.Array.IndexOf(kinds, t.Kind) < 0) continue;
                if (t.Assignee != null && t.Assignee != c && t.Assignee.Obj.Task == t) continue;
                float d = (new Vector2(t.Cell.x, t.Cell.y) - c.Position).sqrMagnitude;
                if (d < bd) { bd = d; best = t; }
            }
            return best;
        }

        /// <summary>Barotrauma "go to": walk to the point, then hold position there.</summary>
        public bool OrderGoTo(CrewMember from, CrewMember c, Int2 point)
        {
            if (!WouldObey(from, c)) { Say(c, Line("order_refuse", c, from)); c.ChangeOpinion(from, -2f); return false; }
            if (!PathTo(c, point)) { Say(c, "Туда мне не пройти."); return false; }
            Objective o = new Objective { Kind = ObjKind.GoTo, Goal = point, FromOrder = true, OrderedBy = from, Text = "идёт по приказу" };
            SetObjective(c, o, CrewActivity.Order);
            PathTo(c, point);
            Say(c, Line("order_ack", c, from));
            return true;
        }

        void TickGoTo(CrewMember c, Objective o, float dt)
        {
            if (c.BuckledTo >= 0 && !c.BuckledLying && c.CanAct && !c.Cuffed) Unbuckle(c, null);   // seated: stand up first
            if (!c.Travelling)
            {
                if ((new Vector2(o.Goal.x + 0.5f, o.Goal.y + 0.5f) - c.Position).magnitude > 1.5f && !PathTo(c, o.Goal)) { Finish(c); return; }
            }
            if (FollowPath(c, BotSpeed * 1.15f, dt))
            {
                c.Travelling = false;
                Objective w = new Objective { Kind = ObjKind.Wait, Timer = 120f, FromOrder = true, OrderedBy = o.OrderedBy, Text = "ждёт на месте" };
                SetObjective(c, w, CrewActivity.Order);
            }
        }
    }
}
