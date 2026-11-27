using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum TaskKind { Repair, FixPower, ReplaceLight, Clean, Medical, Extinguish, FixAtmos, SealBreach, MaintainEngine, StartEngine, RepairBorg, AlignSolars, RepairCable, RepairPipe, Anomaly, Build }

    /// <summary>A job on the department board (like Barotrauma reports): fire, breach, broken device, injured crew...</summary>
    public class StationTask
    {
        public int Id;
        public TaskKind Kind;
        public string Dept;
        public Int2 Cell;
        public Machine Machine;
        public LightSource Light;
        public Cable Cable;
        public CrewMember Target;
        public string Text;
        public int Priority;
        public CrewMember Assignee;
        public bool Done;
        public float Created;
        /// <summary>RimWorld's "cannot reach": who failed to path here, and until when they leave it to others.</summary>
        public readonly Dictionary<CrewMember, float> Unreachable = new Dictionary<CrewMember, float>();

        public bool ReachableFor(CrewMember c, float now)
        {
            float until;
            return !Unreachable.TryGetValue(c, out until) || now >= until;
        }
    }

    public class Mess
    {
        public Int2 Cell;
        public string Sprite;
        public Vector2 Pos;           // exact spot (blood lands anywhere on the tile)
        public float Born;            // blood dries after a few minutes (BM "-old" states)
        public float Rot;
    }

    /// <summary>Bot brains: Barotrauma-style objectives with priorities, department duties, orders, mischief and station events.</summary>
    public partial class StationSim
    {
        public readonly List<StationTask> Tasks = new List<StationTask>();
        public readonly List<Mess> Messes = new List<Mess>();
        public int FoodStock = 25;
        public int Produce = 10;
        int nextTask = 1;
        public float EventRate = 1f;
        public int AiLevel = 1, ShiftMinutes;
        public bool Threats = true;
        float eventTimer = 40f, salaryTimer = 300f, borgCheck, researchTimer = 20f, cargoTimer = 60f;
        bool roundStarted;
        public event System.Action MessesChanged;

        public static string TaskName(TaskKind k)
        {
            switch (k)
            {
                case TaskKind.Repair: return "Починить оборудование";
                case TaskKind.FixPower: return "Восстановить питание (APC)";
                case TaskKind.ReplaceLight: return "Заменить лампу";
                case TaskKind.Clean: return "Убрать грязь";
                case TaskKind.Medical: return "Оказать помощь";
                case TaskKind.Extinguish: return "Потушить пожар";
                case TaskKind.FixAtmos: return "Восстановить атмосферу";
                case TaskKind.SealBreach: return "Заделать пробоину";
                case TaskKind.MaintainEngine: return "Обслужить двигатель";
                case TaskKind.StartEngine: return "Запустить двигатель";
                case TaskKind.RepairBorg: return "Починить киборга";
                case TaskKind.RepairCable: return "Восстановить кабель";
                case TaskKind.RepairPipe: return "Поставить трубу на место";
                case TaskKind.Anomaly: return "Нейтрализовать аномалию";
                case TaskKind.Build: return "Построить по чертежу";
                default: return "Выровнять солнечные панели";
            }
        }

        public StationTask CreateTask(TaskKind kind, string dept, Int2 cell, CrewMember target, string text, int priority)
        {
            foreach (StationTask t in Tasks)
                if (!t.Done && t.Kind == kind && ((t.Target != null && t.Target == target) || (target == null && Mathf.Abs(t.Cell.x - cell.x) + Mathf.Abs(t.Cell.y - cell.y) < 4)))
                    return t;
            StationTask task = new StationTask();
            task.Id = nextTask++;
            task.Kind = kind;
            task.Dept = dept;
            task.Cell = cell;
            task.Target = target;
            task.Text = text;
            task.Priority = priority;
            task.Created = Elapsed;
            task.Machine = MachineAt(cell);
            Tasks.Add(task);
            HeadAssigns(task);
            return task;
        }

        public bool CanDoTask(CrewMember c, StationTask t)
        {
            if (c.IsPlayer || !c.CanAct || c.Cuffed) return false;
            int wp = WorkPriority(c, t.Kind);
            if (wp == 0) return false;
            if (wp > 0 && !c.IsSilicon && t.Kind != TaskKind.Clean) return true;   // a set priority takes work of any department
            if (wp > 0 && t.Kind == TaskKind.Clean) return true;
            string d = c.Department;
            if (c.IsSilicon) return (t.Kind == TaskKind.Clean) || (d == "engineering" && TaskFor(t, "engineering")) || (d == "medical" && t.Kind == TaskKind.Medical);
            if (t.Dept == "atmos") return d == "engineering";
            if (t.Kind == TaskKind.Clean) return c.Job != null && c.Job.id == "janitor";
            if (t.Kind == TaskKind.Extinguish) return d == "engineering" || d == "security";
            return TaskFor(t, d);
        }

        static bool TaskFor(StationTask t, string dept) { return t.Dept == dept || (t.Dept == "atmos" && dept == "engineering"); }

        /// <summary>A department head (bot) hands a new task to someone by radio, Barotrauma style.</summary>
        void HeadAssigns(StationTask task)
        {
            CrewMember worker = BestWorker(task);
            if (worker == null) return;
            CrewMember head = Crew.Find(h => !h.IsPlayer && h.CanAct && h.Job != null && h.Job.head && (h.Department == task.Dept || (task.Dept == "atmos" && h.Department == "engineering")));
            if (head != null && head != worker)
                Reply(head, Channel(task.Dept), CrewCatalog.Department(task.Dept == "atmos" ? "engineering" : task.Dept).Color,
                      worker.FirstName + ", " + TaskName(task.Kind).ToLower() + ": " + task.Text + ".", 1f);
            Assign(worker, task, head);
        }

        string Channel(string dept)
        {
            Color c;
            return RadioSystem.ChannelOf(dept == "atmos" ? "engineering" : dept, out c);
        }

        CrewMember BestWorker(StationTask task)
        {
            CrewMember best = null;
            float bd = float.MaxValue;
            Vector2 p = new Vector2(task.Cell.x + 0.5f, task.Cell.y + 0.5f);
            foreach (CrewMember c in Crew)
            {
                if (!CanDoTask(c, task) || c.Obj.Kind == ObjKind.Task || c.Obj.Kind == ObjKind.Mail || c.Obj.Incident != null || c.Order != null || !task.ReachableFor(c, Elapsed)) continue;
                int wp = WorkPriority(c, task.Kind);
                float d = (c.Position - p).sqrMagnitude * (1.5f - c.Traits.diligence) * (wp > 0 ? 0.35f + wp * 0.2f : 1f);
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        void Assign(CrewMember c, StationTask task, CrewMember by)
        {
            task.Assignee = c;
            Objective o = new Objective();
            o.Kind = ObjKind.Task;
            o.Task = task;
            o.Goal = task.Cell;
            o.Text = TaskName(task.Kind).ToLower();
            o.FromOrder = by != null;
            o.OrderedBy = by;
            SetObjective(c, o, CrewActivity.Duty);
            if (by != null) Reply(c, Channel(task.Dept), CrewCatalog.Department(c.Department).Color, Line("order_ack", c, by), 2.5f);
        }

        void SetObjective(CrewMember c, Objective o, CrewActivity activity)
        {
            if (c.Partner != null) EndTalk(c);
            c.Obj = o;
            c.Activity = activity;
            c.ActivityText = o.Text;
            c.Travelling = false;
            c.Path.Clear();
        }

        // ------------------------------------------------------------ brain

        void Think(CrewMember c, float dt)
        {
            if (FrozenAtGunpoint(c)) return;   // WhiteMoon gunpoint: hands up, not moving
            Objective o = c.Obj;
            if (o.Kind != ObjKind.None)
            {
                TickObjective(c, o, dt);
                return;
            }
            c.ThinkTimer -= dt;
            if (c.ThinkTimer > 0f) { c.Velocity = Vector2.zero; return; }
            c.ThinkTimer = 0.3f + Random01 * 0.6f;
            Choose(c);
        }

        /// <summary>Ends what a bot is doing (tests and admin tools).</summary>
        public void FinishObjective(CrewMember c) { Finish(c); }

        void Finish(CrewMember c)
        {
            if (c.Obj.Task != null && c.Obj.Task.Assignee == c && !c.Obj.Task.Done) c.Obj.Task.Assignee = null;
            if (c.Partner != null) EndTalk(c);
            if (c.BuckledTo >= 0 && !c.BuckledLying && c.CanAct && !c.Cuffed) Unbuckle(c, null);
            c.Obj = new Objective();
            c.Activity = CrewActivity.Idle;
            c.ActivityText = "";
            c.Velocity = Vector2.zero;
            c.Travelling = false;
        }

        /// <summary>Priorities: emergency → order → security duty → department task → needs → mischief → routine.</summary>
        void Choose(CrewMember c)
        {
            if (!c.PressureProof && !SafeAir(c.Cell)) { Flee(c); return; }
            if (!c.IsSilicon && HasSymptoms(c) && c.Department != "medical" && !InMedbay(c.Cell) && Elapsed - c.LastClinic > 300f)
            {
                c.LastClinic = Elapsed;
                if (Go(c, Map.RoleSpots("medbay"), ObjKind.SeekHealing, CrewActivity.Emergency, "идёт в медотсек", 40f)) { MaybeRadio(c, "hurt", 0.3f, true); return; }
            }
            if (c.IsSilicon && c.Charge < 30f && machinesByClass("recharge_station").Count > 0)
            {
                Machine st = NearestMachine(c, "recharge_station");
                Objective r = new Objective { Kind = ObjKind.Recharge, Goal = st.Cell, Timer = 12f, Text = "заряжается" };
                SetObjective(c, r, CrewActivity.Duty);
                return;
            }
            if (c.Order != null) { Objective ord = c.Order; c.Order = null; SetObjective(c, ord, CrewActivity.Order); return; }
            if (EvacuationBoarding(c)) return;   // the emergency shuttle is docked: everyone boards
            if (ChooseAntag(c)) return;
            if (ResumeMail(c)) return;

            StationTask best = null;
            float bs = float.MinValue;
            foreach (StationTask t in Tasks)
            {
                if (t.Done || (t.Assignee != null && t.Assignee != c && t.Assignee.Obj.Task == t) || !t.ReachableFor(c, Elapsed) || !CanDoTask(c, t)) continue;
                float s = t.Priority * 30f - ((c.Position - new Vector2(t.Cell.x, t.Cell.y)).magnitude) * 0.5f + c.Traits.diligence * 20f + PriorityBonus(c, t.Kind);
                if (s > bs) { bs = s; best = t; }
            }
            if (best != null && (best.Priority >= 2 || Random01 < 0.4f + c.Traits.diligence * 0.5f)) { Assign(c, best, null); return; }

            if (DepartmentDuty(c)) return;
            if (TryFetchMail(c)) return;   // free time: letters waiting in the dispenser

            float noise = Random01 * 15f;
            float work = 45f + c.Traits.diligence * 40f + noise;
            float eat = !c.IsSilicon && c.Hunger > 50f ? c.Hunger * 1.3f : 0f;
            float rest = !c.IsSilicon && c.Fatigue > 65f ? c.Fatigue * 1.1f : 0f;
            float wander = 15f + c.Boredom * 0.4f + Random01 * 15f;
            float social = c.IsSilicon ? 0f : c.Traits.sociability * 38f + c.Boredom * 0.6f + Random01 * 18f;
            float mischief = c.MischiefCooldown <= 0f && !c.IsSilicon && !IsSecurity(c) && c.BrigTimer <= 0f ? c.Traits.mischief * c.Boredom * 1.2f : 0f;
            if (AiLevel == 0) { mischief = 0f; social *= 0.5f; }
            else if (AiLevel == 2) { mischief *= 1.6f; social *= 1.25f; }

            float top = Mathf.Max(work, Mathf.Max(eat, Mathf.Max(rest, Mathf.Max(wander, Mathf.Max(social, mischief)))));
            if (top == mischief && StartMischief(c)) return;
            if (top == eat && Go(c, Map.RoleSpots("bar") ?? Map.RoleSpots("park"), ObjKind.Eat, CrewActivity.Eating, "обедает", 22f)) { MaybeRadio(c, "hungry", 0.25f, true); return; }
            if (top == rest && Go(c, Map.RoleSpots("dorms"), ObjKind.Rest, CrewActivity.Resting, "отдыхает", 40f)) { MaybeRadio(c, "tired", 0.25f, true); return; }
            if (top == social && StartConversation(c)) return;
            if (top == wander && Go(c, Map.Hallway, ObjKind.Wander, CrewActivity.Wandering, "гуляет", 4f)) return;
            if (Go(c, WorkSpots(c), ObjKind.Work, CrewActivity.Working, WorkText(c), 30f + Random01 * 40f)) return;
            Go(c, Map.Hallway, ObjKind.Wander, CrewActivity.Wandering, "гуляет", 4f);
        }

        List<Int2> WorkSpots(CrewMember c)
        {
            if (c.Job != null)
            {
                if (c.Job.id == "cook") return Map.RoleSpots("kitchen") ?? Map.DepartmentSpots("service");
                if (c.Job.id == "bartender") return Map.RoleSpots("bar");
                if (c.Job.id == "hydro") return Map.RoleSpots("hydroponics");
                if (c.Job.id == "roboticist") return Map.RoleSpots("robotics");
                if (c.Job.id == "doctor" || c.Job.id == "paramedic" || c.Job.id == "cmo") return Map.RoleSpots("medbay");
            }
            if (IsSecurity(c) && Random01 < 0.5f) return Map.Hallway;
            return Map.DepartmentSpots(c.Department) ?? Map.Hallway;
        }

        string WorkText(CrewMember c)
        {
            switch (c.Job != null ? c.Job.id : "")
            {
                case "engineer": case "chief_engineer": return "проверяет оборудование";
                case "atmos": return "следит за атмосферой";
                case "scientist": case "rd": return "ведёт исследования";
                case "roboticist": return "работает в робототехнике";
                case "doctor": case "cmo": case "paramedic": return "дежурит в медотсеке";
                case "chemist": return "готовит препараты";
                case "officer": case "warden": case "hos": case "peacekeeper": return "патрулирует";
                case "detective": return "изучает улики";
                case "cook": return "готовит еду";
                case "bartender": return "стоит за стойкой";
                case "hydro": return "ухаживает за растениями";
                case "janitor": return "наводит порядок";
                case "cargo_tech": case "qm": return "разбирает грузы";
                case "mining": return "готовится к вылазке";
                case "captain": case "hop": return "руководит станцией";
                default: return c.IsSilicon ? "выполняет протоколы" : "работает";
            }
        }

        bool Go(CrewMember c, List<Int2> spots, ObjKind kind, CrewActivity act, string text, float stay)
        {
            if (spots == null || spots.Count == 0) return false;
            for (int tries = 0; tries < 4; tries++)
            {
                Int2 goal = spots[rng.Next(spots.Count)];
                if (goal == c.Cell) continue;
                if (!Paths.Find(c.Cell, goal, c.Access, c.Path)) continue;
                Objective o = new Objective { Kind = kind, Goal = goal, Timer = stay, Text = text };
                c.Obj = o;
                c.Activity = act;
                c.ActivityText = text;
                c.PathIndex = 0;
                c.Travelling = c.Path.Count > 0;
                return true;
            }
            return false;
        }

        void Flee(CrewMember c)
        {
            List<Int2> safe = new List<Int2>();
            foreach (Int2 p in Map.Hallway)
                if ((new Vector2(p.x, p.y) - c.Position).magnitude < 30f && SafeAir(p)) safe.Add(p);
            if (safe.Count == 0) safe = Map.Arrivals;
            if (Go(c, safe, ObjKind.Flee, CrewActivity.Emergency, "убегает от опасности", 5f))
            {
                if (c.RadioCooldown <= 0f && Random01 < 0.5f) { Transmit(c, "Общий", RadioSystem.GeneralColor, Line("panic", c, null)); c.RadioCooldown = 30f; }
            }
        }

        Machine NearestMachine(CrewMember c, string cls)
        {
            Machine best = null;
            float bd = float.MaxValue;
            foreach (Machine m in machinesByClass(cls))
            {
                float d = (m.Center - c.Position).sqrMagnitude;
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        /// <summary>Runs the current objective: walk, then act for a while, then apply the result.</summary>
        void TickObjective(CrewMember c, Objective o, float dt)
        {
            switch (o.Kind)
            {
                case ObjKind.Listen:
                    c.Velocity = Vector2.zero;
                    if (c.Partner == null || c.Partner.Partner != c) Finish(c);
                    return;
                case ObjKind.Socialize:
                    if (c.Travelling) { if (FollowPath(c, BotSpeed, dt)) { c.Travelling = false; BeginTalk(c); } return; }
                    Converse(c, dt);
                    return;
                case ObjKind.Follow:
                    TickFollow(c, o, dt);
                    return;
                case ObjKind.GoTo:
                    TickGoTo(c, o, dt);
                    return;
                case ObjKind.Antag:
                    TickAntag(c, o, dt);
                    return;
                case ObjKind.Mining:
                    TickMiningTrip(c, o, dt);
                    return;
                case ObjKind.Mail:
                    TickMailRunBot(c, o, dt);
                    return;
                case ObjKind.Phone:
                    TickPhoneBot(c, o, dt);
                    return;
                case ObjKind.Wait:
                    c.Velocity = Vector2.zero;
                    if (o.Timer > 0f) { o.Timer -= dt; if (o.Timer <= 0f) Finish(c); }
                    return;
                case ObjKind.Respond: case ObjKind.Warn: case ObjKind.IssueWarrant: case ObjKind.Arrest: case ObjKind.Escort:
                    TickOfficer(c, o, dt);
                    return;
                case ObjKind.Mischief:
                    TickMischief(c, o, dt);
                    return;
                case ObjKind.Carry:
                    TickCarry(c, o, dt);
                    return;
                case ObjKind.Date:
                    TickDate(c, o, dt);
                    return;
            }

            if (c.Travelling)
            {
                if (!FollowPath(c, BotSpeed, dt)) return;
                c.Travelling = false;
                OnArrived(c, o);
                return;
            }
            if (o.Kind == ObjKind.Task && o.Stage == 0)
            {
                // a watchdog: two minutes on the way to a task without getting anywhere — leave it to someone else
                o.Age += dt;
                if (o.Age > 120f && o.Task != null)
                {
                    if (o.Task.Kind == TaskKind.Build) LastBuildFail = "watchdog: two minutes on the way";
                    o.Task.Assignee = null;
                    o.Task.Unreachable[c] = Elapsed + 90f;
                    Finish(c);
                    return;
                }
                if (!ReachTask(c, o)) { Finish(c); return; }
                return;
            }
            o.Timer -= dt;
            if (o.Kind == ObjKind.Eat) { c.Hunger = Mathf.Max(0f, c.Hunger - dt * (FoodStock > 0 ? 7f : 2f)); }
            if (o.Kind == ObjKind.Rest) c.Fatigue = Mathf.Max(0f, c.Fatigue - dt * 4f);
            if (o.Kind == ObjKind.Work) WorkTick(c, dt);
            if (o.Kind == ObjKind.Recharge) c.Charge = Mathf.Min(100f, c.Charge + dt * 8f);
            if (o.Kind == ObjKind.SeekHealing && c.Damage < 20f) o.Timer = 0f;
            if (o.Timer > 0f) return;
            if (o.Kind == ObjKind.Task) CompleteTask(c, o.Task);
            if (o.Kind == ObjKind.Eat && FoodStock > 0) FoodStock--;
            Finish(c);
        }

        public static bool CanPryFirelocks(CrewMember c) { return c.IsSilicon || c.FindItem(d => d.tool == "crowbar") != null; }

        bool Vacuum(Int2 cell)
        {
            return Map.InBounds(cell.x, cell.y) && Atmos.Pressure(Map.Index(cell.x, cell.y)) < 50f;
        }

        /// <summary>A walkable tile with air, at most a step from the goal (a breach is sealed from the edge of the hole).</summary>
        bool AiredNear(Int2 goal, CrewMember c, out Int2 dry)
        {
            dry = goal;
            float best = float.MaxValue;   // (was 99: a squared distance, so nobody further than ten tiles ever found the dry edge)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    Int2 q = new Int2(goal.x + dx, goal.y + dy);
                    if ((dx == 0 && dy == 0) || !Map.InBounds(q.x, q.y) || !Map.Passable(q.x, q.y, c.Access) || Vacuum(q) || Map.EdgeBlocked(goal.x, goal.y, q.x, q.y)) continue;
                    float d = (new Vector2(q.x + 0.5f, q.y + 0.5f) - c.Position).sqrMagnitude;
                    if (d < best) { best = d; dry = q; }
                }
            return best < float.MaxValue;
        }

        /// <summary>
        /// Suiting up for vacuum work (BM: engineers take a hardsuit from their suit storage): walk to the nearest suit
        /// storage or locker holding a pressure-proof suit and helmet, put them on. 1 — on the way or dressed, 0 — none.
        /// </summary>
        int SuitUp(CrewMember c)
        {
            Machine best = null;
            float bd = 1e9f;
            foreach (Machine m in Machines)
            {
                if ((m.Cls != "suit_storage" && m.Cls != "closet") || m.Locked) continue;
                if (!m.Contents.Exists(e => e.Def.slot == "suit" && e.Def.pressureProof) || !m.Contents.Exists(e => e.Def.slot == "head" && e.Def.pressureProof)) continue;
                float d = (m.Center - c.Position).sqrMagnitude;
                if (d < bd) { bd = d; best = m; }
            }
            if (best == null) return 0;
            Int2 near = NearFreeCell(best.Cell, c);
            // at the locker (or on the nearest free tile to it, which may be a step further): take the suit
            if ((best.Center - c.Position).magnitude <= 1.6f || (c.Cell == near && (best.Center - c.Position).magnitude <= 2.6f))
            {
                foreach (string slot in new[] { "suit", "head" })
                {
                    ItemEntity e = best.Contents.Find(x => x.Def.slot == slot && x.Def.pressureProof);
                    ItemEntity old;
                    if (c.Worn.TryGetValue(slot, out old) && old != null) { c.Worn.Remove(slot); old.Container = best; best.Contents.Add(old); }
                    best.Contents.Remove(e);
                    e.Container = null;
                    e.Holder = null;
                    c.Worn[slot] = e;
                }
                Notice(c.FirstName + " надевает скафандр.", c);
                return 1;
            }
            if (c.Cell == near) return 0;   // stood next to it and still cannot reach: no suit from here
            return PathTo(c, near) ? 1 : 0;
        }

        bool ReachTask(CrewMember c, Objective o)
        {
            StationTask t = o.Task;
            if (t == null || t.Done) return false;
            if (t.Kind == TaskKind.Build)
            {
                // a blueprint: first the material from the nearest stack (StationSim.Blueprints)
                bool give;
                if (FetchForBuild(c, t, out give)) return !give;
            }
            Int2 goal = t.Target != null ? t.Target.Cell : t.Cell;
            if ((new Vector2(goal.x + 0.5f, goal.y + 0.5f) - c.Position).magnitude <= 1.6f)
            {
                o.Stage = 1;
                o.Timer = TaskDuration(c, t);
                c.ActivityText = TaskName(t.Kind).ToLower();
                c.SetFacing(new Vector2(goal.x + 0.5f, goal.y + 0.5f) - c.Position);
                if (Random01 < 0.4f) Say(c, Line("task_start", c, t.Target));
                return true;
            }
            Int2 stand = Map.Passable(goal.x, goal.y, c.Access) && t.Kind != TaskKind.Build ? goal : NearFreeCell(goal, c);   // a wall is built from beside it
            // BM engineers don't walk into vacuum in a jumpsuit: work from a tile that still has air next to it, or suit up first
            if ((t.Kind == TaskKind.SealBreach || t.Kind == TaskKind.FixAtmos) && !c.PressureProof && Vacuum(stand))
            {
                Int2 dry;
                if (AiredNear(goal, c, out dry)) stand = dry;
                else
                {
                    int suited = SuitUp(c);
                    if (suited > 0) return true;    // on the way to the suit storage, or just dressed: next tick goes on
                    t.Assignee = null;              // no suit to be had: leave it to someone who has one
                    t.Unreachable[c] = Elapsed + 45f;
                    return false;
                }
            }
            // a breach behind shut firelocks: whoever has a crowbar (or is a cyborg) pries them on the way
            bool pry = (t.Kind == TaskKind.SealBreach || t.Kind == TaskKind.FixAtmos) && CanPryFirelocks(c);
            c.Access.Firelocks = pry;
            bool routed = PathTo(c, stand);
            if (!routed && (t.Kind == TaskKind.SealBreach || t.Kind == TaskKind.FixAtmos))
            {
                // only behind a door this one has no access to: the hull before the access list (hacked on the way)
                c.Access.Emergency = true;
                routed = PathTo(c, stand);
                c.Access.Emergency = false;
            }
            c.Access.Firelocks = false;
            // the way there crosses vacuum (the breached hall itself): not in a jumpsuit — suit up first, or leave it
            if (routed && !c.PressureProof && (t.Kind == TaskKind.SealBreach || t.Kind == TaskKind.FixAtmos))
            {
                bool airless = false;
                foreach (Int2 step in c.Path) if (Vacuum(step)) { airless = true; break; }
                if (airless)
                {
                    c.Path.Clear();
                    c.Travelling = false;
                    int suited = SuitUp(c);
                    if (suited > 0) return true;
                    t.Assignee = null;
                    t.Unreachable[c] = Elapsed + 45f;
                    return false;
                }
            }
            if (routed && c.Cell == stand && !c.Travelling)
            {
                // already on the tile to work from, yet not within reach (a breach across a corner, a target in a wall):
                // a step further is still arm's length; anything more is out of reach from here
                if ((new Vector2(goal.x + 0.5f, goal.y + 0.5f) - c.Position).magnitude <= 2.3f)
                {
                    o.Stage = 1;
                    o.Timer = TaskDuration(c, t);
                    c.ActivityText = TaskName(t.Kind).ToLower();
                    return true;
                }
                routed = false;
            }
            if (!routed)
            {
                t.Assignee = null;
                t.Unreachable[c] = Elapsed + 60f;
                if (t.Kind == TaskKind.Build) LastBuildFail = "no path to the plan's side " + stand.x + "," + stand.y + " from " + c.Cell.x + "," + c.Cell.y;
                return false;
            }
            return true;
        }

        void OnArrived(CrewMember c, Objective o)
        {
            c.Velocity = Vector2.zero;
            if (o.Kind == ObjKind.Task) return;
            if (o.Kind == ObjKind.Work) MaybeRadio(c, "work_" + c.Department, 0.1f + c.Traits.sociability * 0.2f, false);
            if (o.Kind == ObjKind.Wander && c.Boredom > 60f) MaybeRadio(c, "bored", 0.12f, true);
            if (o.Kind == ObjKind.Eat || o.Kind == ObjKind.Rest)
            {
                // Sit down at a free chair nearby to eat; rest on a free bed.
                for (int dy = -1; dy <= 1 && c.BuckledTo < 0; dy++)
                    for (int dx = -1; dx <= 1 && c.BuckledTo < 0; dx++)
                    {
                        string kind;
                        int k = SeatAt(new Int2(c.Cell.x + dx, c.Cell.y + dy), out kind);
                        if (k < 0 || (o.Kind == ObjKind.Eat ? kind != "seat" : kind != "bed") || Crew.Exists(x => x.BuckledTo == k)) continue;
                        Buckle(c, k, kind == "bed");
                    }
            }
            if (o.Kind == ObjKind.SeekHealing && HasSymptoms(c))
            {
                // At the medbay the patient asks the doctors to look at them (BM: walk in, wait at the front desk).
                Say(c, c.BleedTotal > 0.2f ? "Доктор, у меня кровь не останавливается!" : c.HasFracture ? "Кажется, у меня перелом." : NeedsSurgery(c) ? "Мне нужен хирург." : "Мне нехорошо, можно меня осмотреть?");
                CreateTask(TaskKind.Medical, "medical", c.Cell, c, c.Name + " пришёл(а) в медотсек", 2);
            }
        }

        float TaskDuration(CrewMember c, StationTask t)
        {
            float skill = c.Job != null ? c.Job.Skill(t.Kind == TaskKind.Medical ? "medicine" : "engineering") : 10f;
            float baseTime = t.Kind == TaskKind.Clean ? 4f : t.Kind == TaskKind.Medical ? 6f : t.Kind == TaskKind.SealBreach ? 10f : 8f;
            if (t.Kind == TaskKind.Build) { Blueprint bp = BlueprintAt(t.Cell); BlueprintKind bk = bp != null ? BlueprintKindOf(bp.Kind) : null; if (bk != null) baseTime = bk.Work; }
            return baseTime * Mathf.Lerp(1.6f, 0.6f, skill / 100f);
        }

        /// <summary>Applies the effect of a finished task.</summary>
        public void CompleteTask(CrewMember c, StationTask t)
        {
            if (t == null || t.Done) return;
            t.Done = true;
            switch (t.Kind)
            {
                case TaskKind.Repair: if (t.Machine != null) t.Machine.Broken = false; break;
                case TaskKind.FixPower: if (t.Machine != null) { t.Machine.Broken = false; t.Machine.On = true; } UpdateAreaPower(); break;
                case TaskKind.ReplaceLight: if (t.Light != null) { t.Light.Broken = false; t.Light.Empty = false; } PowerDirty = true; break;
                case TaskKind.Clean: Messes.RemoveAll(m => Mathf.Abs(m.Cell.x - t.Cell.x) <= 1 && Mathf.Abs(m.Cell.y - t.Cell.y) <= 1); if (MessesChanged != null) MessesChanged(); CleanGraffiti(t.Cell); break;
                case TaskKind.Medical:
                    if (t.Target != null)
                    {
                        // Stop the bleeding on the spot; whoever needs surgery, blood or a defibrillator on a table is carried in.
                        CrewMember pt = t.Target;
                        for (int z = 0; z < 6; z++) pt.Bleed[z] = 0f;
                        if ((pt.Dead || pt.Critical || NeedsSurgery(pt) || pt.BloodVolume < BloodOkay) && pt.Lying && !(pt.Dead && pt.Organ[Brain] >= 100f) && CarryToMedbay(c, pt)) break;
                        TreatPatient(c, pt);
                    }
                    break;
                case TaskKind.Extinguish: case TaskKind.FixAtmos:
                    if (t.Kind == TaskKind.FixAtmos && t.Machine != null && t.Machine.Cls == "pump")
                    {
                        // Distribution running dry: switch the air pump on and raise its target, and the pumps that feed its
                        // inlet from the air tank (Air Outlet Pump), as an atmos tech cranks the line at round start in BM
                        t.Machine.On = true;
                        t.Machine.Broken = false;
                        t.Machine.Target = Mathf.Max(t.Machine.Target, 300f);
                        foreach (Machine feed in machinesByClass("pump"))
                            if (feed != t.Machine && feed.PipeB >= 0 && feed.PipeB == t.Machine.PipeA) { feed.On = true; feed.Broken = false; feed.Target = Mathf.Max(feed.Target, 300f); }
                        break;
                    }
                    CutVentsForBreach(Map.File.area[Map.Index(t.Cell.x, t.Cell.y)]);
                    for (int dy = -4; dy <= 4; dy++)
                        for (int dx = -4; dx <= 4; dx++)
                        {
                            int x = t.Cell.x + dx, y = t.Cell.y + dy;
                            if (!Map.InBounds(x, y)) continue;
                            int i = Map.Index(x, y);
                            if (Breaches.Contains(i)) SealBreach(new Int2(x, y));
                            Atmos.Extinguish(i, 150f);
                            Atmos.Plasma[i] *= 0.1f;
                            if (!Atmos.IsBlocked(i) && !Atmos.IsSpace(i))
                            {
                                Atmos.Temp[i] = Mathf.Min(Atmos.Temp[i], AtmosGrid.T20C);
                                if (Atmos.Pressure(i) < 90f) Atmos.AddGas(i, 6f, 20f, 0f, 0f, AtmosGrid.T20C);
                            }
                        }
                    FireResetIfSafe(Map.File.area[Map.Index(t.Cell.x, t.Cell.y)]);   // the area safe again: the fire alarm reset
                    break;
                case TaskKind.SealBreach:
                    // one task stands for every breach within its reach (CreateTask merges those within 4 tiles): all sealed
                    foreach (int bi in new List<int>(Breaches))
                    {
                        Int2 bc = Map.FromIndex(bi);
                        if (Mathf.Abs(bc.x - t.Cell.x) + Mathf.Abs(bc.y - t.Cell.y) < 4) SealBreach(bc);
                    }
                    break;
                case TaskKind.Anomaly: CompleteAnomalyTask(c, t); break;
                case TaskKind.Build:
                    {
                        Blueprint bp = BlueprintForTask(t);
                        if (bp == null) break;
                        string br = BuildBlueprint(c, bp);
                        if (Blueprints.Contains(bp)) { t.Done = false; t.Assignee = null; if (c != null) t.Unreachable[c] = Elapsed + 20f; return; }   // could not (no material, someone in the way): later
                        if (c != null && c.IsPlayer && br != null) Notice(br, c);
                    }
                    break;
                case TaskKind.MaintainEngine: MaintainEngine(c, 60f); break;
                case TaskKind.StartEngine: EngineStartup(c); break;
                case TaskKind.RepairBorg: if (t.Target != null) RepairBorg(t.Target); break;
                case TaskKind.AlignSolars: SolarsAligned = true; break;
                case TaskKind.RepairPipe: foreach (PipeSeg ps in RemovedPipes.FindAll(x => Mathf.Abs(x.X - t.Cell.x) + Mathf.Abs(x.Y - t.Cell.y) < 5)) RestorePipe(ps); break;
                case TaskKind.RepairCable: foreach (Cable cc in CutCables.FindAll(x => Mathf.Abs(x.X - t.Cell.x) + Mathf.Abs(x.Y - t.Cell.y) < 5)) RestoreCable(cc); break;
            }
            if (c != null)
            {
                c.Credits += 25;
                c.Boredom = Mathf.Max(0f, c.Boredom - 20f);
                if (!c.IsPlayer && Random01 < 0.5f) Reply(c, Channel(t.Dept), CrewCatalog.Department(c.Department).Color, Line("task_done", c, t.Target) ?? ("Готово: " + TaskName(t.Kind).ToLower() + "."), 0.5f);
                if (c.IsPlayer) Notice("Задача выполнена: " + TaskName(t.Kind) + ". +25 кредитов.");
            }
        }

        void WorkTick(CrewMember c, float dt)
        {
            if (c.Job == null) return;
            switch (c.Job.id)
            {
                case "cook": if (Random01 < dt * 0.15f && Produce > 0) { FoodStock++; Produce--; } else if (Random01 < dt * 0.05f) FoodStock++; if (Random01 < dt * 0.02f) CookServes(c); break;
                case "hydro": if (Random01 < dt * 0.25f && TendTrays(c) == null && machinesByClass("hydro_tray").Count == 0) Produce++; break;
                case "mining": MinerWork(c, dt); break;
                case "janitor":
                    if (Messes.Count > 0 && Random01 < dt * 0.1f)
                    {
                        Mess m = Messes[rng.Next(Messes.Count)];
                        CreateTask(TaskKind.Clean, "service", m.Cell, null, "грязь", 1);
                    }
                    break;
            }
        }

        /// <summary>Department routines that are not tasks: research, building cyborgs, ordering supplies, patrols.</summary>
        bool DepartmentDuty(CrewMember c)
        {
            if (c.Job == null || c.IsSilicon) return false;
            string id = c.Job.id;
            if ((id == "rd" || id == "scientist") && researchTimer <= 0f)
            {
                researchTimer = 25f;
                TechNode pick = null;
                foreach (TechNode n in Content.Nodes)
                    if (CanResearch(n) && n.cost <= ResearchPoints && (pick == null || n.cost < pick.cost)) pick = n;
                if (pick != null)
                {
                    Machine console = NearestMachine(c, "rnd_console");
                    if (console != null && Powered(console) && !Map.Away(console.X, console.Y) && Research(pick, c)) { c.Remember("изучил " + pick.name); return false; }
                }
            }
            if (id == "roboticist" && BorgCount() < 3 && Random01 < 0.15f && TryBuildBorg(c)) return true;
            if ((id == "qm" || id == "cargo_tech") && SealedMail.Count > 0 && Random01 < 0.35f && TryDeliverMail(c)) return true;   // the mail run
            if ((id == "qm" || id == "cargo_tech") && cargoTimer <= 0f && CanOrderCargo(c))
            {
                cargoTimer = 120f;
                CargoRequest request = cargoRequests.Find(r => r.Pack.Cost <= CargoBudget);
                if (request != null)
                {
                    ResolveCargoRequest(request, c, true);
                    return false;
                }
                int iron;
                Silo.TryGetValue("iron", out iron);
                if (iron < 60000 && CargoBudget >= 800) OrderCargo(CargoPacks[0], c);
                else if (Random01 < 0.3f && CargoBudget > 3000) OrderCargo(CargoPacks[rng.Next(CargoPacks.Count)], c);
            }
            return false;
        }

        int BorgCount() { int n = 0; foreach (CrewMember c in Crew) if (c.IsSilicon && !c.Dead) n++; return n; }

        /// <summary>A roboticist prints cyborg parts at the exofab and assembles a cyborg when all are there.</summary>
        bool TryBuildBorg(CrewMember c)
        {
            Machine fab = NearestMachine(c, "mechfab");
            if (fab == null || !Powered(fab)) return false;
            Dictionary<string, List<ItemEntity>> parts = FindBorgParts(c, fab.Center);
            bool missing = false;
            foreach (string part in BorgParts)
            {
                if (parts.ContainsKey(part) && parts[part].Count >= (part == Flash ? 2 : 1)) continue;
                missing = true;
                DesignDef d = Content.Designs.Find(x => x.path == part && x.BuiltBy("mechfab") && KnownDesigns.Contains(x.id));
                if (d != null && fab.Queue.Count < 8 && !fab.Queue.Exists(j => j.Design == d)) Fabricate(fab, d, c);
                else if (d == null && fab.Queue.Count == 0)
                    SpawnItem(part, OutputPos(fab));   // cells, cable, flashes, the MMI and a donated brain come from robotics storage
            }
            if (!missing && BorgPartsComplete(parts) && BuildBorgByHand(c, parts) == "Киборг ожил.")
            {
                TransmitDept(c, "Новый киборг собран и активирован.");
                return false;
            }
            Objective o = new Objective { Kind = ObjKind.Work, Goal = fab.Cell, Timer = 15f, Text = "собирает детали киборга" };
            if (PathTo(c, NearFreeCell(fab.Cell, c))) { c.Obj = o; c.Activity = CrewActivity.Working; c.ActivityText = o.Text; return true; }
            return false;
        }

        // ------------------------------------------------------------ orders

        public static readonly string[] OrderNames = { "Следовать за мной", "Ждать здесь", "Вернуться к работе", "Взять задачу отдела" };

        /// <summary>Player (or a head) gives an order. Bots obey their head, the captain, or someone they like.</summary>
        public bool GiveOrder(CrewMember from, CrewMember to, int order, StationTask task)
        {
            if (to == null || to.IsPlayer || !to.CanAct) return false;
            bool authority = from.Job != null && (from.Job.id == "captain" || (from.Job.head && from.Department == to.Department)
                             || (to.IsSilicon && (from.Department == "robotics" || from.Department == "science")));
            if (!authority && to.OpinionOf(from) < 25f)
            {
                Say(to, Line("order_refuse", to, from));
                to.ChangeOpinion(from, -2f);
                return false;
            }
            Objective o = new Objective { FromOrder = true, OrderedBy = from };
            switch (order)
            {
                case 0: o.Kind = ObjKind.Follow; o.Target = from; o.Text = "следует за " + from.FirstName; break;
                case 1: o.Kind = ObjKind.Wait; o.Timer = 120f; o.Text = "ждёт по приказу"; break;
                case 2: Finish(to); to.Order = null; Say(to, Line("order_ack", to, from)); return true;
                default:
                    if (task == null) return false;
                    Assign(to, task, from);
                    Say(to, Line("order_ack", to, from));
                    return true;
            }
            SetObjective(to, o, CrewActivity.Order);
            Say(to, Line("order_ack", to, from));
            return true;
        }

        void TickFollow(CrewMember c, Objective o, float dt)
        {
            CrewMember t = o.Target;
            if (t == null || t.Dead) { Finish(c); return; }
            bool helping = c.Activity == CrewActivity.Emergency;
            if (helping && !t.Critical) { Finish(c); return; }   // stabilised or taken by medics
            float d = (t.Position - c.Position).magnitude;
            if (d < 1.6f)
            {
                c.Velocity = Vector2.zero;
                c.SetFacing(t.Position - c.Position);
                if (helping) { o.Age += dt; if (o.Age > 3f) { o.Age = 0f; HelpPerson(c, t); } }   // CPR until the medics arrive
                return;
            }
            o.Timer -= dt;
            if (!c.Travelling || o.Timer <= 0f)
            {
                o.Timer = 0.8f;
                if (!PathTo(c, t.Cell)) { c.Velocity = Vector2.zero; return; }
            }
            FollowPath(c, d > 5f ? BotSpeed * 1.25f : BotSpeed, dt);
        }

        // ------------------------------------------------------------ security officers

        void AssignIncident(CrewMember officer, SecurityIncident inc)
        {
            bool direct = Alert != AlertLevel.Green || RecordOf(inc.Perp).Warrant || inc.Crime.Severity >= 3 || inc.Refused;
            Objective o = new Objective { Kind = direct ? ObjKind.Arrest : ObjKind.Respond, Target = inc.Perp, Incident = inc, Text = direct ? "задерживает " + inc.Perp.FirstName : "проверяет вызов" };
            SetObjective(officer, o, CrewActivity.Duty);
            Reply(officer, "Безопасность", CrewCatalog.Department("security").Color, Line(direct ? "officer_arrest_radio" : "officer_respond_radio", officer, inc.Perp), 1.5f);
        }

        void TickOfficer(CrewMember c, Objective o, float dt)
        {
            SecurityIncident inc = o.Incident;
            CrewMember perp = o.Target;
            if (perp == null || perp.Dead || inc == null || inc.Resolved && o.Kind != ObjKind.Escort) { Finish(c); return; }
            if (o.Stuck > 10f && (o.Kind == ObjKind.Respond || o.Kind == ObjKind.Arrest))
            {
                // No way to the culprit (locked room, vacuum, other side of the station): report and let security retry later.
                TransmitDept(c, "Потерял " + perp.Name + " из виду. Последнее место: " + AreaName(perp) + ".");
                inc.Officer = null;
                inc.LastSeen = perp.Position;
                inc.RetryAt = Elapsed + 25f;
                Finish(c);
                return;
            }
            float dist = (perp.Position - c.Position).magnitude;
            switch (o.Kind)
            {
                case ObjKind.Respond:
                    if (o.Stage == 0 && !perp.IsPlayer && perp.CanAct && dist < 7f && CanSee(c.Position, perp.Position, 7f))
                    {
                        // Officer calls the culprit to stop; most people do, the fearful and jokers may run.
                        o.Stage = 1;
                        Say(c, Line("officer_halt", c, perp));
                        bool runs = perp.Traits.tag == "fearful" || (perp.Traits.tag == "joker" && Random01 < 0.5f);
                        Finish(perp);
                        if (runs) { Say(perp, Line("perp_halt_run", perp, c)); FleeFrom(perp, c); }
                        else
                        {
                            Say(perp, Line("perp_halt", perp, c));
                            perp.Obj = new Objective { Kind = ObjKind.Wait, Timer = 15f, Text = "ждёт офицера" };
                            perp.Activity = CrewActivity.Listening;
                            perp.ActivityText = perp.Obj.Text;
                            perp.SetFacing(c.Position - perp.Position);
                        }
                    }
                    if (dist < 1.8f && CanSee(c.Position, perp.Position, 3f))
                    {
                        o.Kind = ObjKind.Warn;
                        o.Timer = 4f;
                        o.Stage = 0;
                        c.Velocity = Vector2.zero;
                        Say(c, Line("officer_warn", c, perp));
                        c.ActivityText = "делает предупреждение";
                        if (perp.IsPlayer)
                        {
                            PlayerDemand = new Demand { Officer = c, Text = c.Bubble, Deadline = Elapsed + 15f, Incident = inc };
                        }
                        else
                        {
                            Finish(perp);
                            perp.Obj = new Objective { Kind = ObjKind.Wait, Timer = 5f, Text = "слушает офицера" };
                            perp.Activity = CrewActivity.Listening;
                        }
                        return;
                    }
                    if (!SearchFor(c, o, perp, inc, dt)) return;
                    Chase(c, o, perp.CanSeeOrLastSeen(this, c, inc), dt);
                    return;
                case ObjKind.Warn:
                    c.SetFacing(perp.Position - c.Position);
                    if (perp.IsPlayer)
                    {
                        if (o.Stage == 2) { StartWarrant(c, o); }
                        return;
                    }
                    o.Timer -= dt;
                    if (o.Timer > 0f) return;
                    float comply = 0.75f - perp.Traits.temper * 0.45f + perp.OpinionOf(c) / 200f
                                   + (perp.Traits.tag == "fearful" ? 0.2f : 0f) - (perp.Traits.tag == "rude" || perp.Traits.tag == "tough" ? 0.2f : 0f);
                    if (Random01 < comply)
                    {
                        Say(perp, Line("perp_comply", perp, c));
                        RecordOf(perp).Warnings++;
                        inc.Resolved = true;
                        perp.MischiefCooldown = 400f;
                        perp.Boredom = 0f;
                        Reply(c, null, Color.white, Line("officer_ok", c, perp), 1.5f);
                        Finish(perp);
                        Finish(c);
                    }
                    else
                    {
                        Say(perp, Line("perp_refuse", perp, c));
                        inc.Refused = true;
                        Reply(c, null, Color.white, Line("officer_refused", c, perp), 1.2f);
                        Finish(perp);
                        if (perp.Traits.tag == "fearful" || perp.Traits.tag == "joker") FleeFrom(perp, c);
                        StartWarrant(c, o);
                    }
                    return;
                case ObjKind.IssueWarrant:
                    if (c.Travelling) { if (FollowPath(c, BotSpeed, dt)) c.Travelling = false; return; }
                    o.Timer -= dt;
                    if (o.Timer > 0f) return;
                    SetStatus(perp, WantedStatus.Wanted, true, c);
                    o.Kind = ObjKind.Arrest;
                    o.Text = "задерживает " + perp.FirstName;
                    c.ActivityText = o.Text;
                    return;
                case ObjKind.Arrest:
                    if (perp.Cuffed)
                    {
                        StartEscort(c, perp);
                        o.Kind = ObjKind.Escort;
                        o.Text = "конвоирует " + perp.FirstName + " в бриг";
                        c.ActivityText = o.Text;
                        TransmitDept(c, "Задержал " + perp.Name + ", веду в бриг.");
                        // Into a free cell of the brig (its timer console counts the sentence), or the brig floor if there are no cells.
                        BrigCell cell = FreeCell();
                        o.Machine = cell != null ? cell.Timer : null;
                        List<Int2> brig = Map.RoleSpots("brig");
                        bool going = cell != null ? PathTo(c, cell.Spot) : brig != null && PathTo(c, brig[rng.Next(brig.Count)]);
                        if (!going) { Incarcerate(perp, cell); Finish(c); }
                        return;
                    }
                    if (dist < 1.4f)
                    {
                        c.Velocity = Vector2.zero;
                        o.Timer -= dt;
                        if (o.Timer > 0f) return;
                        o.Timer = 1.1f;
                        if (!perp.Lying && !(perp.GrabbedBy == c && c.GrabLevel >= 2))
                        {
                            // Stun prod to stamina crit (about three hits); without one, an aggressive grab.
                            ItemEntity baton = c.FindItem(d => d.kind == "baton");
                            if (perp.StaminaLoss < 10f) Say(c, Line("officer_stun", c, perp));
                            if (baton != null) Attack(c, perp, baton);
                            else Grab(c, perp);
                            o.Stage = 0;
                        }
                        else if (o.Stage != 5)
                        {
                            o.Stage = 5;                 // cuffing takes a few seconds, like in BM
                            o.Timer = 2.5f;
                            c.ActivityText = "надевает наручники";
                        }
                        else
                        {
                            o.Stage = 0;
                            if (Cuff(c, perp)) { ReleaseGrab(c); Say(c, Line("officer_cuff", c, perp)); }
                        }
                        return;
                    }
                    if (o.Mischief != "halted" && !perp.IsPlayer && perp.CanAct && dist < 7f && CanSee(c.Position, perp.Position, 7f))
                    {
                        // "Stop, you are under arrest!" — most people freeze, the fearful and jokers may bolt.
                        o.Mischief = "halted";
                        Say(c, "Стоять, " + perp.FirstName + "! Вы задержаны по ордеру СБ.");
                        bool runs = perp.Traits.tag == "fearful" || (perp.Traits.tag == "joker" && Random01 < 0.5f) || perp.Traits.temper > 0.85f;
                        Finish(perp);
                        if (runs) { Say(perp, Line("perp_halt_run", perp, c)); FleeFrom(perp, c); }
                        else
                        {
                            Say(perp, Line("perp_halt", perp, c));
                            perp.Obj = new Objective { Kind = ObjKind.Wait, Timer = 20f, Text = "ждёт офицера" };
                            perp.Activity = CrewActivity.Listening;
                            perp.ActivityText = perp.Obj.Text;
                        }
                    }
                    if (!SearchFor(c, o, perp, inc, dt)) return;
                    Chase(c, o, perp.CanSeeOrLastSeen(this, c, inc), dt);
                    return;
                case ObjKind.Escort:
                    if (perp.EscortedBy != c) { Finish(c); return; }
                    if (c.Travelling) { if (FollowPath(c, BotSpeed * 0.8f, dt)) c.Travelling = false; return; }
                    BrigCell into = BrigCells.Find(b => b.Timer == o.Machine);
                    Incarcerate(perp, into);
                    TransmitDept(c, perp.Name + (into != null ? " в камере «" + into.Name + "»" : " в бриге") + ". Срок " + Mathf.CeilToInt(perp.BrigTimer) + " с.");
                    Finish(c);
                    Go(c, Map.RoleSpots("security_office") ?? Map.Hallway, ObjKind.Wander, CrewActivity.Working, "возвращается на пост", 3f);
                    return;
            }
        }

        /// <summary>
        /// The culprit is out of sight: at the last known place the officer checks cameras in the culprit's area,
        /// then suit sensors (if they are on), and gives the call back after 40 seconds without a lead.
        /// </summary>
        bool SearchFor(CrewMember c, Objective o, CrewMember perp, SecurityIncident inc, float dt)
        {
            if (CanSee(c.Position, perp.Position, 9f)) { o.Age = 0f; return true; }
            o.Age += dt;
            bool atLastSeen = (inc.LastSeen - c.Position).magnitude < 1.8f || !c.Travelling;
            o.Search -= dt;
            if (atLastSeen && o.Search <= 0f)
            {
                int area = Map.File.area[Map.Index(perp.Cell.x, perp.Cell.y)];
                bool camera = machinesByClass("camera").Exists(m => m.Area == area && Powered(m) && !m.Broken);
                bool sensors = !perp.IsPlayer && perp.Traits.mischief < 0.85f;   // the worst troublemakers switch their sensors off
                if (camera || sensors)
                {
                    inc.LastSeen = perp.Position;
                    if (Random01 < 0.35f) TransmitDept(c, (camera ? "Камеры: " : "Датчики: ") + perp.FirstName + " в " + AreaName(perp) + ". Иду.");
                }
                o.Search = 6f;
            }
            if (o.Age > 40f) { o.Stuck = 99f; return false; }
            return true;
        }

        void StartWarrant(CrewMember c, Objective o)
        {
            if (Alert != AlertLevel.Green) { o.Kind = ObjKind.Arrest; return; }
            Machine console = NearestMachine(c, "security_records");
            o.Kind = ObjKind.IssueWarrant;
            o.Timer = 3f;
            o.Text = "оформляет ордер";
            c.ActivityText = o.Text;
            if (console == null || !PathTo(c, NearFreeCell(console.Cell, c))) { SetStatus(o.Target, WantedStatus.Wanted, true, c); o.Kind = ObjKind.Arrest; }
        }

        void Chase(CrewMember c, Objective o, Vector2 where, float dt)
        {
            Vector2 delta = where - c.Position;
            if (delta.magnitude < 2.6f && CanSee(c.Position, where, 3f))
            {
                // The last steps go straight at the target (paths end next to doorways, not inside them).
                Vector2 next = c.Position + delta.normalized * Mathf.Min(delta.magnitude, BotSpeed * 1.15f * dt);
                if (Map.Passable(Mathf.FloorToInt(next.x), Mathf.FloorToInt(next.y), c.Access) && !Blocked(next, c, null))
                {
                    c.Travelling = false;
                    c.Position = next;
                    c.Velocity = delta.normalized * BotSpeed;
                    c.SetFacing(delta);
                    o.Stuck = 0f;
                    return;
                }
            }
            o.Timer -= dt;
            if (!c.Travelling || o.Timer <= 0f)
            {
                o.Timer = 0.7f;
                Int2 cell = new Int2(Mathf.FloorToInt(where.x), Mathf.FloorToInt(where.y));
                if (!PathTo(c, cell) && !PathTo(c, NearFreeCell(cell, c))) { c.Velocity = Vector2.zero; o.Stuck += 0.7f; return; }
                o.Stuck = 0f;
            }
            FollowPath(c, BotSpeed * 1.15f, dt);
        }

        void FleeFrom(CrewMember perp, CrewMember officer)
        {
            List<Int2> far = new List<Int2>();
            foreach (Int2 p in Map.Hallway) if ((new Vector2(p.x, p.y) - officer.Position).magnitude > 20f) far.Add(p);
            Go(perp, far, ObjKind.Flee, CrewActivity.Emergency, "убегает от СБ", 2f);
        }

        void ReactToAttack(CrewMember target, CrewMember attacker)
        {
            if (IsSecurity(target)) return;   // the incident handles it
            if (target.Traits.temper > 0.6f && (target.Traits.tag == "tough" || target.Traits.tag == "rude") && !attacker.IsSilicon)
            {
                Say(target, Line("fight_back", target, attacker));
                Finish(target);
                Objective o = new Objective { Kind = ObjKind.Mischief, Target = attacker, Mischief = "fight", Text = "дерётся" };
                SetObjective(target, o, CrewActivity.Mischief);
            }
            else
            {
                Say(target, Line("victim", target, attacker));
                FleeFrom(target, attacker);
            }
        }

        // ------------------------------------------------------------ mischief

        bool StartMischief(CrewMember c)
        {
            c.MischiefCooldown = 180f + Random01 * 240f;
            string kind;
            CrewMember enemy = null;
            foreach (CrewMember o in Crew)
                if (o != c && !o.Dead && c.OpinionOf(o) < -20f && (o.Position - c.Position).magnitude < 15f) { enemy = o; break; }
            if (enemy != null && c.Traits.temper > 0.5f) kind = "fight";
            else if (c.Traits.tag == "joker" || c.Traits.tag == "eccentric") kind = Random01 < 0.5f ? "graffiti" : "prank";
            else kind = Random01 < 0.4f ? "steal" : (Random01 < 0.5f ? "breaklight" : "graffiti");

            Objective ob = new Objective { Kind = ObjKind.Mischief, Mischief = kind, Target = enemy, Text = "скучает" };
            if (kind == "prank")
            {
                ob.Target = Nearest(c, 20f, true);
                if (ob.Target == null) return false;
            }
            if (kind == "steal")
            {
                ItemEntity loot = null;
                foreach (ItemEntity e in Items)
                    if (e.Holder == null && e.Container == null && e.InItem == null && !string.IsNullOrEmpty(e.Origin) && e.Origin != c.Department && IsRestrictedOrigin(e.Origin)
                        && (e.Pos - c.Position).magnitude < 30f && Map.Passable(Mathf.FloorToInt(e.Pos.x), Mathf.FloorToInt(e.Pos.y), c.Access)) { loot = e; break; }
                if (loot == null) kind = ob.Mischief = "graffiti";
                else ob.Goal = Cell(loot.Pos);
            }
            if (kind == "breaklight")
            {
                LightSource l = Lights.Find(x => !x.Broken && x.Info.fixture && Map.File.areas[x.Area].department == "hallway" && (new Vector2(x.Info.x, x.Info.y) - c.Position).magnitude < 25f);
                if (l == null) kind = ob.Mischief = "graffiti";
                else ob.Goal = new Int2(l.Info.x, l.Info.y);
            }
            if (kind == "graffiti")
            {
                List<Int2> h = Map.Hallway;
                ob.Goal = h[rng.Next(h.Count)];
            }
            if (kind != "fight" && kind != "prank")
            {
                Int2 stand = Map.Passable(ob.Goal.x, ob.Goal.y, c.Access) ? ob.Goal : NearFreeCell(ob.Goal, c);
                if (!PathTo(c, stand)) return false;
            }
            c.Obj = ob;
            c.Activity = CrewActivity.Mischief;
            c.ActivityText = ob.Text;
            return true;
        }

        void TickMischief(CrewMember c, Objective o, float dt)
        {
            // a prank that cannot reach its mark or a path that never ends: give up after a minute and a half
            o.Age += dt;
            if (o.Age > 90f) { c.Travelling = false; Finish(c); return; }
            if (o.Mischief == "fight" || o.Mischief == "prank")
            {
                CrewMember t = o.Target;
                if (t == null || t.Dead || o.Stuck > 10f || o.Stage > (o.Mischief == "fight" ? 3 : 0)) { Finish(c); return; }
                if ((t.Position - c.Position).magnitude > 1.4f) { Chase(c, o, t.Position, dt); return; }
                o.Timer -= dt;
                if (o.Timer > 0f) return;
                o.Timer = 1.1f;
                o.Stage++;
                if (o.Mischief == "prank")
                {
                    Say(c, Line("prank", c, t));
                    t.Stun = Mathf.Max(t.Stun, 1.2f);
                    ReportCrime(c, CrimeKind.Hooliganism, "толкнул " + t.Name, 1);
                }
                else Attack(c, t, c.HeldItem);
                return;
            }
            if (c.Travelling) { FollowPath(c, BotSpeed, dt); return; }
            if (o.Stage == 0) { o.Stage = 1; o.Timer = 2.5f; return; }
            o.Timer -= dt;
            if (o.Timer > 0f) return;
            switch (o.Mischief)
            {
                case "graffiti":
                    AddMess(c.Cell, "fx_graffiti_" + (1 + rng.Next(4)));
                    ReportCrime(c, CrimeKind.Vandalism, "граффити в " + AreaName(c), 1);
                    break;
                case "breaklight":
                    LightSource l = Lights.Find(x => x.Info.x == o.Goal.x && x.Info.y == o.Goal.y);
                    if (l != null)
                    {
                        l.Broken = true;
                        PowerDirty = true;
                        ReportCrime(c, CrimeKind.Vandalism, "разбил лампу в " + AreaName(c), 1);
                        CreateTask(TaskKind.ReplaceLight, "engineering", o.Goal, null, "лампа в " + AreaName(c), 1).Light = l;
                    }
                    break;
                case "steal":
                    ItemEntity e = NearestFloorItem(c.Position, 1.6f, d => true);
                    if (e != null && !string.IsNullOrEmpty(e.Origin)) PickUp(c, e);
                    break;
            }
            Finish(c);
            c.Boredom = Mathf.Max(0f, c.Boredom - 50f);
            Go(c, Map.Hallway, ObjKind.Wander, CrewActivity.Wandering, "гуляет", 3f);
        }

        public void AddMess(Int2 cell, string sprite)
        {
            Mess m = new Mess();
            m.Cell = cell;
            m.Sprite = sprite;
            m.Pos = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            m.Born = Elapsed;
            Messes.Add(m);
            if (MessesChanged != null) MessesChanged();
        }

        // ------------------------------------------------------------ events director

        float engineCheck = 90f;

        float breachSweep = 30f;

        void TickEvents(float dt)
        {
            // a breach nobody has a task for (its task done elsewhere, given up on): engineering hears of it again
            breachSweep -= dt;
            if (breachSweep <= 0f)
            {
                breachSweep = 30f;
                foreach (int bi in new List<int>(Breaches))
                {
                    Int2 bc = Map.FromIndex(bi);
                    if (OnStation(bc.x, bc.y)) { StationArea ba = Map.AreaAt(bc.x, bc.y); CreateTask(TaskKind.SealBreach, "engineering", bc, null, "пробоина в " + (ba != null ? ba.name : "корпусе"), 3); }
                }
            }
            // The engine stopped (or was never started): engineering gets the job again.
            engineCheck -= dt;
            if (engineCheck <= 0f)
            {
                engineCheck = 90f;
                Machine smc = machinesByClass("supermatter").Count > 0 ? machinesByClass("supermatter")[0] : null;
                if (smc != null && !EmittersOn && !EngineDestroyed) CreateTask(TaskKind.StartEngine, "engineering", smc.Cell, null, "двигатель стоит, станция на SMES", 3);
            }
            if (!roundStarted)
            {
                roundStarted = true;
                Machine sm = machinesByClass("supermatter").Count > 0 ? machinesByClass("supermatter")[0] : null;
                if (sm != null) CreateTask(TaskKind.StartEngine, "engineering", sm.Cell, null, "двигатель не запущен, станция на SMES", 3);
                Machine solar = machinesByClass("solar").Count > 0 ? machinesByClass("solar")[0] : null;
                if (solar != null) CreateTask(TaskKind.AlignSolars, "engineering", solar.Cell, null, "солнечные панели не выровнены", 1);
            }
            researchTimer -= dt;
            cargoTimer -= dt;
            salaryTimer -= dt;
            if (salaryTimer <= 0f) { salaryTimer = 300f; PaySalaries(); Announce("Начислена зарплата экипажу."); }
            borgCheck -= dt;
            if (borgCheck <= 0f)
            {
                borgCheck = 10f;
                foreach (CrewMember b in Crew)
                    if (b.IsSilicon && b.Integrity < 50f) CreateTask(TaskKind.RepairBorg, "robotics", b.Cell, b, b.Name + ": износ " + Mathf.RoundToInt(100f - b.Integrity) + "%", 2);
                foreach (CrewMember c in Crew)
                {
                    // Suit sensors: medical staff see everyone badly hurt, the player included; a body that can still be saved is urgent.
                    if (c.IsSilicon || !(c.Dead || c.Critical || c.Damage > 50f || c.HasFracture || NeedsSurgery(c)) || (c.Dead && (c.Damage >= 180f || c.Organ[Brain] >= 100f || c.OrganMissing[Brain]))) continue;
                    bool known = Tasks.Exists(x => !x.Done && x.Kind == TaskKind.Medical && x.Target == c);
                    if (!known && (c.Dead || c.Critical || c.Damage > 50f)) ReportBody(c);
                    CreateTask(TaskKind.Medical, "medical", c.Cell, c, c.Name + (c.Dead ? " без признаков жизни" : c.Critical ? " в критическом состоянии" : c.Damage > 50f ? " ранен(а)" : ": перелом"), c.Dead || c.Critical ? 3 : 2);
                }
                if (EngineHeat > 55f && !EngineDestroyed)
                {
                    Machine sm = machinesByClass("supermatter")[0];
                    CreateTask(TaskKind.MaintainEngine, "engineering", sm.Cell, null, "температура кристалла " + Mathf.RoundToInt(EngineHeat) + "%", EngineHeat > 80f ? 3 : 2);
                }
                Tasks.RemoveAll(t => t.Done && Elapsed - t.Created > 120f);
            }
            if (ShiftMinutes > 0 && Elapsed > ShiftMinutes * 60f && Shuttle == ShuttleState.Idle)
            {
                Shuttle = ShuttleState.Called;
                ShuttleTimer = ShuttleCallTime * 0.5f;
                Announce("Смена подходит к концу. ЦентКом высылает эвакуационный шаттл: прибытие через " + Mathf.CeilToInt(ShuttleTimer / 60f) + " мин.");
            }
            eventTimer -= dt;
            if (eventTimer > 0f) return;
            eventTimer = (45f + Random01 * 75f) / Mathf.Max(0.1f, EventRate);
            if (!Threats) return;
            RandomEvent();
        }

        /// <summary>Someone who sees a body or a badly hurt person shouts and calls medbay on the radio.</summary>
        void ReportBody(CrewMember victim)
        {
            CrewMember w = null;
            foreach (CrewMember o in Crew)
                if (o != victim && o != victim.LastAttacker && (o.AntagGoal == null || o.AntagGoal.Target != victim)   // not the one who did it
                    && !o.IsPlayer && o.CanAct && !o.Cuffed && CanSee(o.Position, victim.Position, 7f)) { w = o; break; }
            if (w == null) return;
            Say(w, victim.Dead ? "Тут тело! " + victim.FirstName + " не дышит!" : victim.FirstName + ", держись! Медики!");
            Reply(w, "Медицина", CrewCatalog.Department("medical").Color,
                  (victim.Dead ? "Медики, тело в " : "Медики, тяжелораненый в ") + AreaName(victim) + ": " + victim.Name + ".", 1.2f);
            w.Remember(victim.FirstName + (victim.Dead ? " погиб(ла)" : " ранен(а)"));
            if (victim.Dead && victim.LastAttacker != null && Elapsed - victim.LastAttackTime < 60f && Alert == AlertLevel.Green)
                Reply(w, "Безопасность", CrewCatalog.Department("security").Color, "СБ, похоже на убийство: " + victim.Name + ", " + AreaName(victim) + ".", 2f);
            // Medics and bystanders with a medical kit come closer to help (CPR keeps the victim from suffocating).
            if (!victim.Dead && victim.Critical && w.Department != "security" && w.Obj.Incident == null)
            {
                Finish(w);
                Objective help = new Objective { Kind = ObjKind.Follow, Target = victim, Text = "помогает " + victim.FirstName };
                SetObjective(w, help, CrewActivity.Emergency);
            }
        }

        public void RandomEvent()
        {
            float r = Random01;
            // rarely, a craft out of control comes down on the station (StationSim.Crash)
            if (Threats && r > 0.985f && Map.Hallway.Count > 0) { StartCrash(Map.Hallway[rng.Next(Map.Hallway.Count)]); return; }
            if (Threats && Elapsed > 2700f && r > 0.96f && r <= 0.97f) { StartCme(); return; }
            if (Elapsed > 1200f && r > 0.95f && r <= 0.955f) { StartHeartAttack(); return; }   // Sierra spontaneous heart attack
            if (Threats && Elapsed > 1800f && r > 0.955f && r <= 0.96f && Map.Hallway.Count > 0) { StartMold(Map.Hallway[rng.Next(Map.Hallway.Count)]); return; }   // WhiteMoon mold   // WhiteMoon CME: earliest_start 45 min
            if (r > 0.97f && r <= 0.985f && Map.Hallway.Count > 0) { StartFlood(Map.Hallway[rng.Next(Map.Hallway.Count)]); return; }
            if (r < 0.2f)
            {
                List<Machine> apcs = machinesByClass("apc");
                if (apcs.Count == 0) return;
                Machine apc = apcs[rng.Next(apcs.Count)];
                apc.Broken = true;
                UpdateAreaPower();
                StationArea a = Map.File.areas[apc.Area];
                CreateTask(TaskKind.FixPower, "engineering", apc.Cell, null, "нет питания в " + a.name, 2);
                CrewMember witness = Crew.Find(c => !c.IsPlayer && c.CanAct && c.Cell.x >= 0 && Map.File.area[Map.Index(c.Cell.x, c.Cell.y)] == apc.Area);
                if (witness != null) Transmit(witness, "Общий", RadioSystem.GeneralColor, "Погас свет в " + a.name + ". Инженеры, посмотрите APC.");
            }
            else if (r < 0.35f)
            {
                List<LightSource> pool = Lights.FindAll(l => !l.Broken && l.Info.fixture);
                if (pool.Count == 0) return;
                LightSource l2 = pool[rng.Next(pool.Count)];
                l2.Broken = true;
                PowerDirty = true;
                CreateTask(TaskKind.ReplaceLight, "engineering", new Int2(l2.Info.x, l2.Info.y), null, "перегорела лампа в " + Map.File.areas[l2.Area].name, 1).Light = l2;
            }
            else if (r < 0.52f)
            {
                List<Machine> pool = new List<Machine>();
                foreach (string cls in new[] { "protolathe", "autolathe", "vending", "rd_server", "mechfab", "crew_monitor", "cargo", "microwave", "recharge_station" })
                    pool.AddRange(machinesByClass(cls));
                if (pool.Count == 0) return;
                Machine m = pool[rng.Next(pool.Count)];
                m.Broken = true;
                CreateTask(TaskKind.Repair, "engineering", m.Cell, null, m.Name + " неисправен", 2);
            }
            else if (r < 0.7f)
            {
                List<Int2> h = Map.Hallway;
                Int2 cell = h[rng.Next(h.Count)];
                AddMess(cell, Random01 < 0.5f ? "fx_dirt" : "fx_blood_" + (1 + rng.Next(3)));
                CreateTask(TaskKind.Clean, "service", cell, null, "грязь в " + Map.AreaAt(cell.x, cell.y).name, 1);
            }
            else if (r < 0.82f)
            {
                CrewMember victim = Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && Random01 < 0.1f);
                if (victim == null) return;
                victim.Brute += 30f + Random01 * 25f;
                Say(victim, Line("injured", victim, null));
                CreateTask(TaskKind.Medical, "medical", victim.Cell, victim, victim.Name + " получил(а) травму", 2);
            }
            else if (r < 0.93f)
            {
                SmMatterPower += 3000f;   // something got into the crystal (BM Consume: matter power)
            }
            else if (Elapsed > 3600f && Wave == null && r > 0.985f && Crew.Count >= 40)   // BM meteor_wave: min_players 40, earliest_start 60 MINUTES
            {
                StartMeteorWave("normal", -1, 300f);   // BM meteor_wave: earliest_start 60 MINUTES, a rare one
            }
            else
            {
                List<Int2> maint = new List<Int2>();
                foreach (Int2 p in Map.DepartmentSpots("maintenance") ?? Map.Hallway) maint.Add(p);
                if (maint.Count == 0) return;
                Int2 cell = maint[rng.Next(maint.Count)];
                int i = Map.Index(cell.x, cell.y);
                Atmos.AddGas(i, 0f, 0f, 0f, 40f, AtmosGrid.T20C);
                if (Random01 < 0.4f) Atmos.Ignite(i, 600f);
                Notice("Датчики: утечка газа в техтоннелях (" + Map.AreaAt(cell.x, cell.y).name + ").");
            }
        }
    }

    static class CrewMemberExt
    {
        /// <summary>Officers chase the last place the culprit was seen, not his real position.</summary>
        public static Vector2 CanSeeOrLastSeen(this CrewMember perp, StationSim sim, CrewMember officer, SecurityIncident inc)
        {
            return sim.CanSee(officer.Position, perp.Position, 9f) ? perp.Position : inc.LastSeen;
        }
    }
}
