using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class LineAlt { public string tag; public string t; }
    [Serializable] public class ConvLine { public int s; public string t; public LineAlt[] alt = new LineAlt[0]; }
    [Serializable] public class Conversation { public string[] flags = new string[0]; public ConvLine[] lines = new ConvLine[0]; }
    [Serializable] public class LineGroup { public string key; public string[] tags = new string[0]; public string[] jobs = new string[0]; public string[] texts = new string[0]; }
    [Serializable] class ConversationFile { public LineGroup[] lines = new LineGroup[0]; public Conversation[] conversations = new Conversation[0]; }

    /// <summary>
    /// Reply lines and multi-line conversations, filtered by personality tag, job and situation
    /// (the idea of Barotrauma's dialog tags and flags, with STARFORGE's own lines).
    /// </summary>
    public class ConversationBank
    {
        readonly List<LineGroup> lines = new List<LineGroup>();
        readonly List<Conversation> conversations = new List<Conversation>();

        public static ConversationBank Load()
        {
            ConversationBank b = new ConversationBank();
            TextAsset t = Resources.Load<TextAsset>("Data/conversations");
            if (t == null) return b;
            ConversationFile f = JsonUtility.FromJson<ConversationFile>(t.text);
            b.lines.AddRange(f.lines);
            b.conversations.AddRange(f.conversations);
            return b;
        }

        public string Pick(string key, string tag, string job, System.Random rng)
        {
            List<string> exact = new List<string>(), general = new List<string>();
            foreach (LineGroup g in lines)
            {
                if (g.key != key) continue;
                if (g.jobs.Length > 0 && Array.IndexOf(g.jobs, job) < 0) continue;
                if (g.tags.Length == 0) general.AddRange(g.texts);
                else if (Array.IndexOf(g.tags, tag) >= 0) exact.AddRange(g.texts);
            }
            List<string> pool = exact.Count > 0 && rng.NextDouble() < 0.7 ? exact : (general.Count > 0 ? general : exact);
            return pool.Count > 0 ? pool[rng.Next(pool.Count)] : null;
        }

        public Conversation PickConversation(HashSet<string> context, System.Random rng)
        {
            List<Conversation> special = new List<Conversation>(), casual = new List<Conversation>();
            foreach (Conversation c in conversations)
            {
                bool ok = true, isCasual = false;
                foreach (string f in c.flags)
                {
                    if (f == "casual") { isCasual = true; continue; }
                    if (!context.Contains(f)) { ok = false; break; }
                }
                if (!ok) continue;
                if (isCasual) casual.Add(c); else special.Add(c);
            }
            if (special.Count > 0 && rng.NextDouble() < 0.7) return special[rng.Next(special.Count)];
            return casual.Count > 0 ? casual[rng.Next(casual.Count)] : null;
        }

        public static string LineFor(ConvLine l, string tag)
        {
            foreach (LineAlt a in l.alt) if (a.tag == tag) return a.t;
            return l.t;
        }
    }

    /// <summary>Conversations between bots, the player's interaction wheel and relationships.</summary>
    public partial class StationSim
    {
        /// <summary>Raised when the screen should fade to black (private time, non-explicit).</summary>
        public event Action<string> FadeRequested;

        bool StartConversation(CrewMember c)
        {
            CrewMember best = null;
            float bestScore = float.MinValue;
            foreach (CrewMember o in Crew)
            {
                if (o == c || o.IsPlayer || !o.CanAct || o.Partner != null || o.Travelling) continue;
                if (o.Obj.Kind != ObjKind.None && o.Obj.Kind != ObjKind.Work && o.Obj.Kind != ObjKind.Wander && o.Obj.Kind != ObjKind.Eat) continue;
                float dist = (o.Position - c.Position).magnitude;
                if (dist > 25f) continue;
                float score = c.OpinionOf(o) + o.Traits.sociability * 20f - dist;
                if (score > bestScore) { bestScore = score; best = o; }
            }
            if (best == null) return false;
            Int2 goal = NearFreeCell(best.Cell, c);
            if (!Paths.Find(c.Cell, goal, c.Access, c.Path)) return false;
            c.Obj = new Objective { Kind = ObjKind.Socialize, Target = best, Text = "болтает" };
            c.Activity = CrewActivity.Socializing;
            c.ActivityText = "болтает";
            c.PathIndex = 0;
            c.Travelling = c.Path.Count > 0;
            c.Partner = best;
            best.Partner = c;
            best.Obj = new Objective { Kind = ObjKind.Listen, Target = c, Text = "болтает" };
            best.Activity = CrewActivity.Listening;
            best.ActivityText = "болтает";
            best.Travelling = false;
            best.Velocity = Vector2.zero;
            if (!c.Travelling) BeginTalk(c);
            return true;
        }

        void BeginTalk(CrewMember c)
        {
            if (c.Partner == null) { Finish(c); return; }
            c.Velocity = Vector2.zero;
            c.SetFacing(c.Partner.Position - c.Position);
            c.Partner.SetFacing(c.Position - c.Partner.Position);
            HashSet<string> ctx = new HashSet<string>();
            int area = Map.File.area[Map.Index(c.Cell.x, c.Cell.y)];
            if (!AreaPowered(area)) ctx.Add("blackout");
            if (!EmittersOn) ctx.Add("engine_off");
            if (Alert != AlertLevel.Green) ctx.Add("alert");
            if (Breaches.Count > 0) ctx.Add("breach");
            if (c.Partner.Damage > 30f) ctx.Add("injured");
            if (c.Partner.IsSilicon) ctx.Add("borg");
            if (IsWanted(c.Partner)) ctx.Add("wanted");
            int hour = (int)(Clock / 3600f) % 24;
            if (hour >= 22 || hour < 6) ctx.Add("night");
            c.Talk = Conversations.PickConversation(ctx, rng);
            c.TalkStep = 0;
            c.TalkTimer = 0.6f;
        }

        void Converse(CrewMember c, float dt)
        {
            CrewMember o = c.Partner;
            if (o == null || o.Partner != c) { Finish(c); return; }
            c.TalkTimer -= dt;
            if (c.TalkTimer > 0f) return;
            if (c.Talk == null || c.TalkStep >= c.Talk.lines.Length)
            {
                float like = 4f + c.Traits.sociability * 4f - Mathf.Abs(c.Traits.temper - o.Traits.temper) * 6f
                             + (c.Traits.tag == o.Traits.tag ? 3f : 0f) - (c.Traits.tag == "rude" ? 3f : 0f);
                c.ChangeOpinion(o, like);
                o.ChangeOpinion(c, like);
                c.Boredom = Mathf.Max(0f, c.Boredom - 40f);
                o.Boredom = Mathf.Max(0f, o.Boredom - 30f);
                Finish(c);
                return;
            }
            ConvLine l = c.Talk.lines[c.TalkStep];
            CrewMember speaker = l.s == 0 ? c : o, listener = l.s == 0 ? o : c;
            string text = ConversationBank.LineFor(l, speaker.Traits.tag)
                .Replace("{other}", listener.FirstName).Replace("{area}", AreaName(speaker)).Replace("{name}", speaker.FirstName);
            Say(speaker, text);
            c.TalkStep++;
            c.TalkTimer = 2.4f + text.Length * 0.03f + Random01;
        }

        void EndTalk(CrewMember c)
        {
            CrewMember p = c.Partner;
            c.Partner = null;
            c.Talk = null;
            if (p != null && p.Partner == c)
            {
                p.Partner = null;
                if (p.Obj.Kind == ObjKind.Listen || p.Obj.Kind == ObjKind.Socialize) { p.Obj = new Objective(); p.Activity = CrewActivity.Idle; p.ActivityText = ""; }
            }
        }

        Int2 NearFreeCell(Int2 around, CrewMember who)
        {
            for (int r = 1; r <= 2; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        Int2 p = new Int2(around.x + dx, around.y + dy);
                        if (Map.Passable(p.x, p.y, who.Access) && Map.DoorAt(p.x, p.y) == null) return p;
                    }
            return around;
        }

        void MaybeRadio(CrewMember c, string key, float chance, bool general)
        {
            if (c.RadioCooldown > 0f || rng.NextDouble() > chance) return;
            string text = Line(key, c, null);
            if (string.IsNullOrEmpty(text)) return;
            if (general || CrewCatalog.Department(c.Department).RadioKey == ";") Transmit(c, "Общий", RadioSystem.GeneralColor, text);
            else TransmitDept(c, text);
            c.RadioCooldown = 60f + Random01 * 120f;
        }

        // ------------------------------------------------------------ interaction wheel

        public class WheelOption
        {
            public string Id;
            public string Label;
            public bool Locked;
            public string Hint;
            public string Group = "";     // "", "Мед", "Инж", "СБ": tabs of the wheel
        }

        /// <summary>Options for the radial menu on another crew member, with trust-locked ones shown as locked.</summary>
        public List<WheelOption> WheelOptions(CrewMember target)
        {
            CrewMember p = Player;
            List<WheelOption> list = new List<WheelOption>();
            float trust = target.OpinionOf(p), romance = target.RomanceWith(p);
            Action<string, string, bool, string> add = (id, label, locked, hint) => list.Add(new WheelOption { Id = id, Label = label, Locked = locked, Hint = hint });
            add("talk", "Поговорить", false, null);
            add("joke", "Пошутить", false, null);
            add("compliment", "Комплимент", false, null);
            add("hug", "Обнять", trust < 20f, "нужно доверие 20");
            if (!target.IsSilicon)
            {
                add("flirt", "Флирт", trust < 30f, "нужно доверие 30");
                add("date", "Пригласить в бар", trust < 50f || romance < 25f, "доверие 50 и симпатия 25");
                add("private", "Может уединимся?", trust < 70f || romance < 60f, "доверие 70 и симпатия 60");
            }
            // WhiteMoon interaction menu (config/skyrat/interactions): friendly gestures, a tab of their own
            foreach (string[] g in Gestures)
                list.Add(new WheelOption { Id = "gesture:" + g[0], Label = g[1], Group = "Жесты", Locked = g[0] == "headpat" && trust < 15f, Hint = g[0] == "headpat" ? "нужно доверие 15" : null });
            if (p.HeldItem != null && p.HeldItem.Def.kind == "gun")   // WhiteMoon gunpoint
                list.Add(new WheelOption { Id = "gunpoint", Label = GunpointBy(p) != null && GunpointBy(p).Target == target ? "Опустить оружие" : "Взять на прицел", Group = "Жесты" });
            if (p.HeldItem != null) add("give", "Отдать: " + p.HeldItem.Def.name, false, null);
            if (p.HeldItem != null && p.HeldItem.Def.kind == "medical") add("heal", "Лечить", false, null);
            bool following = target.Obj.Kind == ObjKind.Follow && target.Obj.Target == p;
            if (following) add("unfollow", "Свободен(а), спасибо", false, null);
            else add("follow", "Идём со мной", false, null);
            // Ask a specialist for help: medical staff examine and treat, engineers fix things, security takes reports.
            string group = GroupOf(target);
            Action<string, string> spec = (id, label) => list.Add(new WheelOption { Id = id, Label = label, Group = group });
            switch (group)
            {
                case "Мед":
                    spec("med_scan", "Осмотрите меня");
                    spec("med_heal", "Подлечите меня");
                    spec("med_patient", "Здесь нужен врач");
                    break;
                case "Инж":
                    spec("eng_light", "Здесь нет света");
                    spec("eng_air", "Проверьте воздух здесь");
                    break;
                case "СБ":
                    spec("sec_report", "Сообщить о нарушении");
                    spec("sec_escort", "Проводите меня");
                    break;
            }
            bool authority = p.Job != null && (p.Job.id == "captain" || (p.Job.head && p.Department == target.Department));
            if (authority) add("order", "Приказ…", false, null);
            if (target.Job != null && target.Job.id == "hop") add("access", "Попросить доступ", trust < 20f, "нужно доверие 20");
            if (target.IsSilicon && p.HasTool("welder")) add("repair_borg", "Починить киборга", false, null);
            if (target.IsSilicon && !target.Dead) add("borg_model", "Модель киборга…", !(p.Access.Has(29) || p.Access.Has(30)), "нужен доступ робототехники");
            if (IsSecurity(p) && target.Cuffed)
            {
                if (target.EscortedBy == p) add("unescort", "Отпустить", false, null);
                else add("escort", "Вести за собой", false, null);
                StationArea a = Map.AreaAt(p.Cell.x, p.Cell.y);
                if (target.Cuffed && a != null && a.role == "brig") add("brig", "Посадить в камеру", false, null);
                if (target.Cuffed) add("uncuff", "Снять наручники", false, null);
            }
            add("examine", "Осмотреть", false, null);
            return list;
        }

        static string GroupOf(CrewMember t)
        {
            if (t.IsSilicon || t.Job == null) return "";
            switch (t.Department)
            {
                case "medical": return "Мед";
                case "engineering": return "Инж";
                case "security": return "СБ";
                default: return "";
            }
        }

        /// <summary>What a doctor sees with a health analyzer: totals, broken ribs, stamina, oxygen.</summary>
        public string HealthScan(CrewMember t)
        {
            string s = t.Name + ": здоровье " + Mathf.RoundToInt(t.Health) + "%. Ушибы " + Mathf.RoundToInt(t.Brute) + ", ожоги " + Mathf.RoundToInt(t.Burn)
                       + ", удушье " + Mathf.RoundToInt(t.Oxy) + ", токсины " + Mathf.RoundToInt(t.Tox) + ".";
            if (t.Fractured) s += " Перелом рёбер.";
            if (t.Critical) s += " Критическое состояние!";
            if (t.Hunger > 70f) s += " Истощение.";
            if (t.Thirst > 70f) s += " Обезвоживание.";
            if (t.Damage < 5f && !t.Fractured) s += " Здоров(а).";
            return s;
        }

        /// <summary>Executes a wheel option. Returns a short result for the UI.</summary>
        public string Interact(CrewMember target, string id)
        {
            CrewMember p = Player;
            if (p == null || target == null || target.Dead && id != "heal" && id != "examine") return null;
            if ((target.Position - p.Position).magnitude > 2.2f && id != "examine") return "Подойдите ближе.";
            if (!p.CanAct && id != "examine") return "Вы не можете действовать.";
            float trust = target.OpinionOf(p), romance = target.RomanceWith(p);
            float mood = target.Mood / 100f;
            switch (id)
            {
                case "talk":
                    Say(p, "Как дела, " + target.FirstName + "?");
                    Reply(target, null, Color.white, Line("talk", target, p), 1.2f);
                    target.ChangeOpinion(p, 1.5f);
                    target.Boredom = Mathf.Max(0f, target.Boredom - 15f);
                    return null;
                case "joke":
                    Say(p, "Знаешь анекдот про клоуна и суперматерию?");
                    bool laugh = Random01 < 0.35f + mood * 0.3f + (target.Traits.tag == "joker" || target.Traits.tag == "laid_back" ? 0.25f : 0f) - (target.Traits.tag == "rude" ? 0.2f : 0f);
                    Reply(target, null, Color.white, Line(laugh ? "joke_good" : "joke_bad", target, p), 1.3f);
                    target.ChangeOpinion(p, laugh ? 4f : -1.5f);
                    return null;
                case "compliment":
                    Say(p, "Отлично выглядишь сегодня, " + target.FirstName + ".");
                    bool ok = Random01 < 0.55f + trust / 200f;
                    Reply(target, null, Color.white, Line(ok ? "compliment_good" : "compliment_bad", target, p), 1.2f);
                    target.ChangeOpinion(p, ok ? 3f : 0.5f);
                    if (ok) target.ChangeRomance(p, 3f);
                    return null;
                case "gesture:handshake": case "gesture:highfive": case "gesture:fistbump": case "gesture:headpat":
                case "gesture:pat": case "gesture:salute": case "gesture:cheer": case "gesture:beckon":
                    return Gesture(p, target, id.Substring(8));
                case "gunpoint":
                    return ToggleGunpoint(p, target);
                case "hug":
                    if (trust < 20f) return "Недостаточно доверия.";
                    bool hug = Random01 < 0.6f + trust / 150f;
                    Say(target, Line(hug ? "hug_yes" : "hug_no", target, p));
                    target.ChangeOpinion(p, hug ? 3f : -1f);
                    if (hug) target.MoodBonus += 8f;
                    return null;
                case "flirt":
                    if (trust < 30f) return "Недостаточно доверия.";
                    bool flirt = Random01 < 0.35f + trust / 200f + romance / 200f;
                    Say(p, "Знаешь, с тобой эта смена гораздо приятнее.");
                    Reply(target, null, Color.white, Line(flirt ? "flirt_yes" : "flirt_no", target, p), 1.3f);
                    target.ChangeRomance(p, flirt ? 8f : -2f);
                    target.ChangeOpinion(p, flirt ? 1f : -1f);
                    return null;
                case "date":
                case "private":
                    bool priv = id == "private";
                    if (trust < (priv ? 70f : 50f) || romance < (priv ? 60f : 25f)) return "Недостаточно доверия или симпатии.";
                    bool yes = target.Obj.Incident == null && !target.Cuffed && Random01 < 0.45f + romance / 150f;
                    Say(p, priv ? "Может уединимся?" : "Пойдём в бар после смены?");
                    Reply(target, null, Color.white, Line(yes ? (priv ? "private_yes" : "date_yes") : (priv ? "private_no" : "date_no"), target, p), 1.3f);
                    if (!yes) { target.ChangeRomance(p, -3f); return null; }
                    Objective d = new Objective { Kind = ObjKind.Date, Target = p, Mischief = priv ? "private" : "bar", Text = priv ? "уходит с " + p.FirstName : "на свидании" };
                    SetObjective(target, d, CrewActivity.Order);
                    return priv ? "Отведите " + target.FirstName + " в жилой отсек (дормитории)." : "Отведите " + target.FirstName + " в бар.";
                case "give":
                    ItemEntity held = p.HeldItem;
                    if (held == null) return null;
                    Give(target, held);
                    Say(target, Line("give_thanks", target, p));
                    target.ChangeOpinion(p, 4f);
                    return null;
                case "heal":
                    return UseMedical(p, target, p.HeldItem) ? "Вы оказали помощь." : "Не получилось.";
                case "follow":
                    return GiveOrder(p, target, 0, null) ? null : "Отказ.";
                case "unfollow":
                    Say(p, "Спасибо, " + target.FirstName + ", дальше я сам(а).");
                    Finish(target);
                    Say(target, "Хорошо, возвращаюсь к работе.");
                    return null;
                case "med_scan":
                    Say(p, "Можешь меня осмотреть?");
                    Reply(target, null, Color.white, "Сейчас посмотрим... " + HealthScan(p), 2.5f);
                    return null;
                case "med_heal":
                    Say(p, "Подлатаешь меня?");
                    if (p.Damage < 3f && !p.Fractured) { Say(target, "Ты в полном порядке, не выдумывай."); return null; }
                    StationTask healTask = CreateTask(TaskKind.Medical, "medical", p.Cell, p, p.Name + " просит помощи", 3);
                    Objective heal = new Objective { Kind = ObjKind.Task, Task = healTask, Goal = p.Cell, Text = "лечит " + p.FirstName };
                    healTask.Assignee = target;
                    SetObjective(target, heal, CrewActivity.Duty);
                    Say(target, "Стой спокойно, сейчас обработаю.");
                    return null;
                case "med_patient":
                    CrewMember hurt = null;
                    foreach (CrewMember o in Crew) if (o != p && !o.IsSilicon && (o.Damage > 20f || o.Dead) && (o.Position - p.Position).magnitude < 12f) { hurt = o; break; }
                    if (hurt == null) { Say(target, "Не вижу раненых поблизости."); return null; }
                    CreateTask(TaskKind.Medical, "medical", hurt.Cell, hurt, hurt.Name + " ранен(а)", 3);
                    Say(target, "Иду к " + hurt.FirstName + "!");
                    return null;
                case "eng_light":
                    Say(p, "Тут проблемы со светом.");
                    int myArea = Map.File.area[Map.Index(p.Cell.x, p.Cell.y)];
                    Machine apc = machinesByClass("apc").Find(a => a.Area == myArea);
                    if (apc == null || (!apc.Broken && AreaPowered(apc.Area))) { Say(target, "Щиток в порядке, питание есть. Может, лампа перегорела."); return null; }
                    CreateTask(TaskKind.FixPower, "engineering", apc.Cell, null, "нет питания в " + AreaName(p), 3);
                    Say(target, "Понял, займусь щитком.");
                    return null;
                case "eng_air":
                    bool bad = !SafeAir(p.Cell);
                    Say(target, bad ? "Давление и правда не в норме. Вызываю атмосферщиков." : "Воздух в норме: " + Atmos.Pressure(Map.Index(p.Cell.x, p.Cell.y)).ToString("0") + " кПа.");
                    if (bad) CreateTask(TaskKind.FixAtmos, "atmos", p.Cell, null, "проверка воздуха в " + AreaName(p), 3);
                    return null;
                case "sec_report":
                    CrewMember culprit = p.LastAttacker != null && Elapsed - p.LastAttackTime < 120f ? p.LastAttacker : null;
                    if (culprit == null) { Say(target, "На вас не нападали. Если что-то случится, сразу сообщайте."); return null; }
                    SecurityRecord rec = RecordOf(culprit);
                    rec.Crimes.Add(new CrimeEntry { Kind = CrimeKind.Assault, Text = "заявление от " + p.Name, Time = TimeText, Area = AreaName(p), Severity = 2, Witnesses = 1 });
                    if (rec.Status == WantedStatus.None || rec.Status == WantedStatus.Released) rec.Status = WantedStatus.Watch;
                    if (!Incidents.Exists(i => !i.Resolved && i.Perp == culprit))
                        Incidents.Add(new SecurityIncident { Id = nextIncident++, Perp = culprit, Crime = rec.Crimes[rec.Crimes.Count - 1], LastSeen = culprit.Position });
                    Say(target, "Принято. Разберёмся с " + culprit.FirstName + ".");
                    return null;
                case "sec_escort":
                    return GiveOrder(p, target, 0, null) ? null : "Офицер занят.";
                case "access":
                    if (trust < 20f) return "Недостаточно доверия.";
                    if (Random01 < 0.5f + trust / 100f)
                    {
                        List<int> add = new List<int>();
                        foreach (int a in new[] { 12, 10, 11, 5, 7, 31, 25, 28, 26, 29 }) if (!p.Access.Has(a)) add.Add(a);
                        p.Access = new AccessSet(Concat(p.Job != null ? p.Job.access : new int[0], add.ToArray()));
                        Say(target, Line("access_yes", target, p));
                        return "Доступ на ID-карте расширен.";
                    }
                    Say(target, Line("access_no", target, p));
                    return null;
                case "repair_borg":
                    RepairBorg(target);
                    return "Киборг отремонтирован.";
                case "escort": StartEscort(p, target); return "Ведёте " + target.FirstName + ".";
                case "unescort": target.EscortedBy = null; return null;
                case "uncuff": target.Cuffed = false; target.EscortedBy = null; return null;
                case "brig":
                    BrigCell cell = FreeCell();
                    Incarcerate(target, cell);
                    return target.FirstName + (cell != null ? " в камере «" + cell.Name + "»." : " в бриге.");
                case "examine": return Examine(target);
            }
            return null;
        }

        static int[] Concat(int[] a, int[] b)
        {
            int[] r = new int[a.Length + b.Length];
            a.CopyTo(r, 0);
            b.CopyTo(r, a.Length);
            return r;
        }

        public string Examine(CrewMember t)
        {
            return ExamineBody(t, Player);
        }

        public string ExamineOld(CrewMember t)
        {
            string s = t.Name + ", " + t.JobName.ToLower() + ".";
            if (t.Dead) return s + " Не дышит.";
            if (t.Damage > 60f) s += " Тяжело ранен(а).";
            else if (t.Damage > 20f) s += " Есть ранения.";
            if (t.Cuffed) s += " В наручниках.";
            if (t.HeldItem != null) s += " В руке: " + t.HeldItem.Def.name + ".";
            SecurityRecord r = RecordOf(t);
            if (IsSecurity(Player) && r.Status != WantedStatus.None) s += " Статус СБ: " + StatusName(r.Status) + ".";
            return s;
        }

        /// <summary>A bot on a date follows the player; in the dorms the screen fades and they become a couple.</summary>
        void TickDate(CrewMember c, Objective o, float dt)
        {
            CrewMember p = o.Target;
            if (p == null || p.Dead) { Finish(c); return; }
            StationArea a = Map.AreaAt(c.Cell.x, c.Cell.y), pa = Map.AreaAt(p.Cell.x, p.Cell.y);
            string want = o.Mischief == "private" ? "dorms" : "bar";
            if (a != null && pa != null && a.role == want && pa.role == want && (p.Position - c.Position).magnitude < 2.5f)
            {
                o.Stage++;
                c.Velocity = Vector2.zero;
                if (o.Stage < 90) return;
                c.ChangeRomance(p, o.Mischief == "private" ? 20f : 10f);
                c.ChangeOpinion(p, 10f);
                c.MoodBonus += 25f;
                c.Boredom = 0f;
                if (o.Mischief == "private")
                {
                    c.PartnerId = p.Id;
                    if (FadeRequested != null) FadeRequested("Прошло некоторое время…");
                    Notice(c.Name + " и вы теперь пара.");
                }
                else Say(c, "Спасибо за вечер, " + p.FirstName + ".");
                Finish(c);
                return;
            }
            o.Age += dt;
            if (o.Age > 240f) { Say(c, "Ладно, мне пора работать."); Finish(c); return; }
            float dist = (p.Position - c.Position).magnitude;
            if (dist < 1.6f) { c.Velocity = Vector2.zero; return; }
            o.Timer -= dt;
            if (!c.Travelling || o.Timer <= 0f)
            {
                o.Timer = 0.8f;
                if (!PathTo(c, p.Cell)) { c.Velocity = Vector2.zero; return; }
            }
            FollowPath(c, dist > 5f ? BotSpeed * 1.25f : BotSpeed, dt);
        }
    }
}
