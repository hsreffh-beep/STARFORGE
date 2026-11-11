using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One telephone of the station net (BM modular_bluemoon/code/modules/phone/phone.dm, /obj/structure/transmitter).</summary>
    public class PhoneLine
    {
        public string Id = "Telephone";            // phone_id: the area's name, numbered when an area has several
        public string Category = StationSim.PhonePublic;
        public string[] Receive = { StationSim.PhonePublic }, Transmit = { StationSim.PhonePublic };
        public int Dnd;                            // PHONE_DND_FORBIDDEN -1, OFF 0, ON 1, FORCED 2
        public Machine Outbound, Inbound;
        public string LastCaller;
        public readonly List<string> Callers = new List<string>();   // the last 5, "id - hh:mm"
        public float Timeout = -1f;                // the caller's 30 s until voicemail
        public float NextRing, NextOutRing;
        public CrewMember Holder;                  // who holds the handset; null: on the hook
        public bool Raised;                        // held to the ear (equipped raises it, attack_self toggles)
        public CrewMember Answerer;                // the bot on its way to pick up
        public string Heard;                       // the last line that came out of this handset (to the holder)
        public bool Mounted;
    }

    /// <summary>
    /// The station telephones: a call to a department, not to a person. Each phone takes its area's name; the nets go
    /// one way (CentComm → Syndicate → Command → Public): a command phone calls everyone, a public one only public phones.
    /// The called phone rings every 3 s and says who calls; nobody in 30 s — voicemail. The handset on a cord reaches
    /// 3 tiles, speech goes to the other handset only while both are held to the ear.
    /// </summary>
    public partial class StationSim
    {
        public const string PhonePublic = "Public", PhoneCommand = "Command", PhoneSyndicate = "Syndicate", PhoneInteq = "InteQ", PhoneCentcom = "CentComm";
        public const float PhoneRange = 3f, PhoneTimeout = 30f, PhoneRingEvery = 3f, PhoneHearing = 10f;
        public int PhoneMuffled;          // lines lost because a handset was lowered (tests)
        float nextBotCall = 300f;

        public static bool IsPhone(string type) { return type != null && type.StartsWith("/obj/structure/transmitter"); }

        void InitPhones()
        {
            Dictionary<string, int> seen = new Dictionary<string, int>();
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (!IsPhone(o.type) || Map.Removed[k]) continue;
                PhoneLine p = new PhoneLine();
                p.Mounted = o.type.Contains("/mounted");
                if (o.type.Contains("/command")) { p.Category = PhoneCommand; p.Receive = new[] { PhoneCommand }; p.Transmit = new[] { PhonePublic, PhoneCommand }; }
                else if (o.type.Contains("/syndicate")) { p.Category = PhoneSyndicate; p.Receive = new[] { PhoneSyndicate }; p.Transmit = new[] { PhonePublic, PhoneCommand, PhoneSyndicate }; }
                else if (o.type.Contains("/inteq")) { p.Category = PhoneInteq; p.Receive = new[] { PhoneInteq }; p.Transmit = new[] { PhoneInteq }; }
                else if (o.type.Contains("/centcom")) { p.Category = PhoneCentcom; p.Receive = new[] { PhoneCentcom }; p.Transmit = new[] { PhonePublic, PhoneCommand, PhoneSyndicate, PhoneInteq, PhoneCentcom }; }
                if (o.type.EndsWith("/no_dnd")) p.Dnd = -1;
                if (o.type.EndsWith("/hidden")) p.Dnd = 2;
                StationArea a = Map.AreaAt(o.x, o.y);
                string id = a != null ? a.name : "Телефон";
                // get_transmitters: the second phone of an area becomes "<area> 1", the third "<area> 2"
                int n;
                if (seen.TryGetValue(id, out n)) { seen[id] = n + 1; p.Id = id + " " + n; }
                else { seen[id] = 1; p.Id = id; }
                StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = "phone", type = o.type, name = o.name, obj = k, dir = o.dir };
                Machine m = new Machine { Cls = "phone", Type = o.type, X = o.x, Y = o.y, Name = (p.Mounted ? "Настенный телефон: " : "Телефон: ") + p.Id, Info = sm, ObjIndex = k, Phone = p, On = true };
                m.Area = Map.File.area[Map.Index(o.x, o.y)];
                RegisterMachine(m);
            }
        }

        public List<Machine> Phones { get { return machinesByClass("phone"); } }

        public Machine PhoneById(string id) { return Phones.Find(m => m.Phone.Id == id); }

        static Machine Calling(Machine m) { return m.Phone.Outbound ?? m.Phone.Inbound; }

        public static bool PhoneBusy(Machine m) { return Calling(m) != null || m.Phone.Holder != null; }

        /// <summary>get_transmitters: every phone this one may call (its transmit nets meet their receive nets, no DND).</summary>
        public List<Machine> PhoneBook(Machine from)
        {
            List<Machine> l = new List<Machine>();
            foreach (Machine t in Phones)
            {
                if (t == from || t.Phone.Dnd >= 1 || (t.ObjIndex >= 0 && Map.Removed[t.ObjIndex])) continue;
                if (System.Array.Exists(from.Phone.Transmit, n => System.Array.IndexOf(t.Phone.Receive, n) >= 0)) l.Add(t);
            }
            l.Sort((a, b) => a.Phone.Category != b.Phone.Category ? (a.Phone.Category == PhoneCommand ? -1 : 1) : string.CompareOrdinal(a.Phone.Id, b.Phone.Id));
            return l;
        }

        void PhoneTell(CrewMember c, string text)
        {
            if (c == null) return;
            if (c == Player) Notice("☎ " + text);
        }

        /// <summary>call_phone: take the handset, dial; a busy line answers with the busy tone.</summary>
        public string CallPhone(CrewMember c, Machine from, string toId)
        {
            PhoneLine p = from.Phone;
            if (p.Holder != null && p.Holder != c) return "Трубку держит " + VisibleName(p.Holder) + ".";
            if (Calling(from) != null) return "Линия уже занята.";
            Machine to = PhoneBook(from).Find(t => t.Phone.Id == toId);
            if (to == null) return "Не удалось найти, куда звонить!";
            TakeHandset(c, from);
            Sfx("rtb_handset", from.Center);
            if (PhoneBusy(to))
            {
                Sfx("callstation_unavailable", c.Position);
                return "Звонок в «" + to.Phone.Id + "» ушёл на автоответчик: линия занята.";
            }
            p.Outbound = to;
            to.Phone.Inbound = from;
            to.Phone.LastCaller = p.Id;
            to.Phone.Callers.Add(p.Id + " — " + TimeText);
            if (to.Phone.Callers.Count > 5) to.Phone.Callers.RemoveAt(0);
            to.Phone.NextRing = 0f;
            p.Timeout = PhoneTimeout;
            p.NextOutRing = 3.2f;   // the dial tone, then the ringing back
            Sfx("phone_dial", c.Position);
            return "Набираем «" + to.Phone.Id + "»…";
        }

        void TakeHandset(CrewMember c, Machine m)
        {
            if (c.Handset != null && c.Handset != m) HangUp(c.Handset);
            m.Phone.Holder = c;
            m.Phone.Raised = true;
            m.Phone.Answerer = null;
            c.Handset = m;
        }

        /// <summary>attack_hand on a ringing phone: pick up; the caller hears it.</summary>
        public string PickUpPhone(CrewMember c, Machine m)
        {
            PhoneLine p = m.Phone;
            if (p.Holder != null) return p.Holder == c ? null : "Трубку уже взял " + VisibleName(p.Holder) + ".";
            Machine t = Calling(m);
            if (t == null) return null;
            TakeHandset(c, m);
            if (t.Phone.Holder != null)
            {
                PhoneTell(t.Phone.Holder, "«" + p.Id + "» берёт трубку.");
                Sfx("remote_pickup", t.Phone.Holder.Position);
            }
            t.Phone.Timeout = -1f;
            Sfx("rtb_handset", m.Center);
            return "Вы берёте трубку: звонят из «" + t.Phone.Id + "».";
        }

        /// <summary>recall_phone: the handset back on the hook ends the call.</summary>
        public void HangUp(Machine m)
        {
            PhoneLine p = m.Phone;
            if (p.Holder != null && p.Holder.Handset == m) p.Holder.Handset = null;
            bool held = p.Holder != null;
            p.Holder = null;
            p.Raised = false;
            if (held) Sfx("rtb_handset", m.Center);
            ResetCall(m, false);
        }

        /// <summary>reset_call: both ends forget the call; the other side hears the hang-up or the caller gets voicemail.</summary>
        void ResetCall(Machine m, bool timeout)
        {
            PhoneLine p = m.Phone;
            Machine t = Calling(m);
            if (t != null)
            {
                if (t.Phone.Holder != null && !timeout) { PhoneTell(t.Phone.Holder, "«" + p.Id + "» кладёт трубку."); Sfx("remote_hangup", t.Phone.Holder.Position); }
                if (p.Holder != null && timeout) { PhoneTell(p.Holder, "Звонок в «" + t.Phone.Id + "» ушёл на автоответчик: никто не взял трубку."); Sfx("callstation_unavailable", p.Holder.Position); }
                t.Phone.Inbound = t.Phone.Inbound == m ? null : t.Phone.Inbound;
                t.Phone.Outbound = t.Phone.Outbound == m ? null : t.Phone.Outbound;
                t.Phone.Timeout = -1f;
                t.Phone.Answerer = null;
            }
            p.Outbound = null;
            p.Inbound = null;
            p.Timeout = -1f;
            p.Answerer = null;
        }

        public string ToggleDnd(Machine m)
        {
            PhoneLine p = m.Phone;
            if (p.Dnd == 1) { p.Dnd = 0; return "«Не беспокоить» выключено: звонки снова принимаются."; }
            if (p.Dnd == 0) { p.Dnd = 1; return "«Не беспокоить» включено: звонки не принимаются."; }
            return "Этот телефон так не настроить.";
        }

        public string RaisePhone(CrewMember c)
        {
            if (c.Handset == null) return null;
            c.Handset.Phone.Raised = !c.Handset.Phone.Raised;
            return c.Handset.Phone.Raised ? "Вы подносите трубку к уху." : "Вы опускаете трубку.";
        }

        /// <summary>handle_speak: a line said into a raised handset comes out of the other one, if that one is at an ear too.</summary>
        void PhoneRelay(CrewMember c, string text, string lang)
        {
            Machine m = c.Handset;
            if (m == null) return;
            Machine t = Calling(m);
            if (t == null || t.Phone.Holder == null || m.Phone.Holder != c) return;
            CrewMember listener = t.Phone.Holder;
            Sfx("talk_phone", listener.Position);
            if (!m.Phone.Raised || !t.Phone.Raised)
            {
                PhoneMuffled++;
                if (listener == Player) Notice("Из трубки доносятся приглушённые звуки.");
                return;
            }
            string heard = listener == Player ? HeardText(Player, lang, text) : text;
            t.Phone.Heard = heard;
            if (listener == Player)
            {
                ChatMessage msg = Message(c, "☎ " + m.Phone.Id, new Color(0.78f, 0.55f, 1f), heard);
                msg.Language = LanguageTag(Player, lang);
                Radio.Post(msg);
            }
            else BotHearsPhone(listener, t, c, text);
        }

        // ------------------------------------------------------------ the net at work

        void TickPhones(float dt)
        {
            foreach (Machine m in Phones)
            {
                PhoneLine p = m.Phone;
                CrewMember h = p.Holder;
                if (h != null)
                {
                    // the cord: further than 3 tiles, or the holder down — the handset goes back
                    bool lost = h.Dead || !Crew.Contains(h) || (h.Position - m.Center).magnitude > PhoneRange + 0.5f || h.Handset != m;
                    if (!lost && !h.IsPlayer && h.Obj.Kind != ObjKind.Phone) lost = true;
                    if (lost) { if (h.Handset == m) h.Handset = null; p.Holder = null; p.Raised = false; ResetCall(m, false); continue; }
                }
                if (p.Inbound != null && p.Holder == null)
                {
                    p.NextRing -= dt;
                    if (p.NextRing <= 0f)
                    {
                        p.NextRing = PhoneRingEvery;
                        Sfx("telephone_ring", m.Center);
                        if (Player != null && (Player.Position - m.Center).magnitude <= PhoneHearing) Notice("☎ " + m.Name + " звонит! Входящий: " + p.LastCaller + ".");
                        if (p.Answerer == null || p.Answerer.Obj.Kind != ObjKind.Phone) p.Answerer = SendToAnswer(m);
                    }
                }
                if (p.Outbound != null)
                {
                    Machine t = p.Outbound;
                    if (t.Phone.Holder == null && p.Timeout > 0f)
                    {
                        p.Timeout -= dt;
                        p.NextOutRing -= dt;
                        if (p.NextOutRing <= 0f && h != null) { p.NextOutRing = 2.1f; Sfx("ring_outgoing", h.Position); }
                        if (p.Timeout <= 0f) ResetCall(m, true);
                    }
                }
            }
            TickBotCalls(dt);
        }

        // ------------------------------------------------------------ bots on the phone

        static readonly string[] PhoneGreetings = { "{0}, слушаю.", "{0} на связи.", "Алло, {0}.", "{0}. Говорите.", "Да-да, {0} слушает." };
        static readonly string[] PhoneAcks = { "Понял вас, передам.", "Принято, сейчас займёмся.", "Хорошо, кого-нибудь пришлём.", "Записал. Ещё что-нибудь?", "Ясно. Сделаем." };
        static readonly string[] PhoneUrgent = { "Высылаем людей, держитесь!", "Понял, уже бежим!", "Срочно передаю — ждите." };
        static readonly string[] PhoneQuestions = { "Сейчас уточню… перезвоню.", "Хороший вопрос. Спрошу у главы.", "Не могу сказать, узнаю и перезвоню." };
        static readonly string[] PhoneByes = { "Всего доброго.", "Ладно, до связи.", "Хорошо. Конец связи." };
        static readonly string[] PhoneRequests = { "Это {0}. Пришлите кого-нибудь, у нас тут проблема.", "{0} беспокоит. Как у вас дела, всё работает?",
                                                  "Это {0}. Нам бы кое-что заказать, подойдите, когда сможете.", "{0} на проводе. Просто проверяю связь.",
                                                  "Это {0}. У вас там всё тихо? Мы слышали шум." };

        static bool CanTakeCall(CrewMember c)
        {
            if (c.IsPlayer || c.IsSilicon || !c.CanAct || c.Cuffed || c.Handset != null || c.Obj.FromOrder) return false;
            switch (c.Obj.Kind)
            {
                case ObjKind.None: case ObjKind.Wander: case ObjKind.Rest: case ObjKind.Socialize: case ObjKind.Listen: case ObjKind.Work: return true;
            }
            return false;
        }

        /// <summary>The ring is heard ~10 tiles around, through walls: the nearest free crew member goes to pick up.</summary>
        CrewMember SendToAnswer(Machine m)
        {
            CrewMember best = null;
            float bd = PhoneHearing;
            foreach (CrewMember c in Crew)
            {
                if (!CanTakeCall(c)) continue;
                float d = (c.Position - m.Center).magnitude;
                if (d < bd) { bd = d; best = c; }
            }
            if (best == null) return null;
            SetObjective(best, new Objective { Kind = ObjKind.Phone, Machine = m, Timer = 40f, Text = "идёт к телефону" }, CrewActivity.Working);
            return best;
        }

        /// <summary>Now and then someone idle by a phone rings another department.</summary>
        void TickBotCalls(float dt)
        {
            nextBotCall -= dt;
            if (nextBotCall > 0f) return;
            nextBotCall = 240f + Random01 * 240f;
            List<Machine> all = Phones;
            if (all.Count < 2) return;
            for (int tries = 0; tries < 6; tries++)
            {
                Machine from = all[rng.Next(all.Count)];
                if (PhoneBusy(from)) continue;
                CrewMember caller = null;
                foreach (CrewMember c in Crew) if (CanTakeCall(c) && (c.Position - from.Center).magnitude <= 6f) { caller = c; break; }
                if (caller == null) continue;
                List<Machine> book = PhoneBook(from).FindAll(t => !PhoneBusy(t));
                if (book.Count == 0) continue;
                Machine to = book[rng.Next(book.Count)];
                SetObjective(caller, new Objective { Kind = ObjKind.Phone, Machine = from, Dest = to, Stage = 10, Timer = 60f, Text = "звонит по телефону" }, CrewActivity.Working);
                return;
            }
        }

        void BotHearsPhone(CrewMember bot, Machine at, CrewMember speaker, string text)
        {
            if (bot.Obj.Kind != ObjKind.Phone) return;
            bot.Obj.Age = 0f;   // the conversation goes on
            Objective o = bot.Obj;
            if (o.Stage == 12 || o.Stage == 3) return;   // already saying goodbye
            Machine m = o.Machine;
            // the caller: the greeting is its cue to say what it wants; the answer to that — goodbye
            if (o.Stage == 10) { o.Stage = 11; Reply(bot, null, Color.white, string.Format(PhoneRequests[rng.Next(PhoneRequests.Length)], m.Phone.Id), 1.5f); return; }
            if (o.Stage == 11) { o.Stage = 12; Reply(bot, null, Color.white, PhoneByes[rng.Next(PhoneByes.Length)], 1.5f + Random01); return; }
            string low = text.ToLowerInvariant();
            string say;
            if (low.Contains("пока") || low.Contains("до свидания") || low.Contains("конец связи")) { say = PhoneByes[rng.Next(PhoneByes.Length)]; o.Stage = 3; }
            else if (low.Contains("срочно") || low.Contains("помог") || low.Contains("помощь") || low.Contains("пожар") || low.Contains("убива")) say = PhoneUrgent[rng.Next(PhoneUrgent.Length)];
            else if (text.TrimEnd().EndsWith("?")) say = PhoneQuestions[rng.Next(PhoneQuestions.Length)];
            else say = PhoneAcks[rng.Next(PhoneAcks.Length)];
            if (!speaker.IsPlayer) o.Stage = 3;   // two bots: one exchange is enough
            Reply(bot, null, Color.white, say, 1.2f + Random01 * 1.5f);
        }

        void TickPhoneBot(CrewMember c, Objective o, float dt)
        {
            o.Timer -= dt;
            Machine m = o.Machine;
            if (m == null || m.Phone == null) { Finish(c); return; }
            PhoneLine p = m.Phone;
            bool holding = c.Handset == m;
            if (!holding)
            {
                // walking to the phone: to answer it (it must still ring) or to make a call
                bool stillWanted = o.Stage >= 10 ? !PhoneBusy(m) && o.Dest != null && !PhoneBusy(o.Dest) : p.Inbound != null && p.Holder == null;
                if (!stillWanted || o.Timer <= 0f) { if (p.Answerer == c) p.Answerer = null; Finish(c); return; }
                if ((m.Center - c.Position).magnitude > 1.5f)
                {
                    if (!c.Travelling && !PathNextTo(c, m)) { if (p.Answerer == c) p.Answerer = null; Finish(c); return; }
                    if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                    return;
                }
                c.Velocity = Vector2.zero;
                c.SetFacing(m.Center - c.Position);
                if (o.Stage >= 10)
                {
                    CallPhone(c, m, o.Dest.Phone.Id);
                    if (c.Handset != m || p.Outbound == null) { if (c.Handset == m) HangUp(m); Finish(c); return; }
                    o.Stage = 10;
                }
                else
                {
                    PickUpPhone(c, m);
                    if (c.Handset != m) { Finish(c); return; }
                    o.Stage = 1;
                    Reply(c, null, Color.white, string.Format(PhoneGreetings[rng.Next(PhoneGreetings.Length)], p.Id), 0.8f);
                }
                o.Age = 0f;
                o.Timer = 90f;
                c.ActivityText = "говорит по телефону";
                return;
            }
            c.Velocity = Vector2.zero;
            o.Age += dt;
            Machine other = Calling(m);
            if (other == null || o.Timer <= 0f) { HangUp(m); Finish(c); return; }
            if (o.Stage == 10)
            {
                // the caller: picked up but nobody says a word for 4 s — it speaks first
                if (other.Phone.Holder == null) { o.Search = 0f; return; }
                o.Search += dt;
                if (o.Search < 4f) return;
                o.Stage = 11;
                o.Age = 0f;
                Say(c, string.Format(PhoneRequests[rng.Next(PhoneRequests.Length)], p.Id));
                return;
            }
            // an answer given (stage 3 / 12) — hang up after a moment; a silent line — say goodbye after 25 s
            if ((o.Stage == 3 || o.Stage == 12) && o.Age > 7f) { HangUp(m); Finish(c); return; }
            if (o.Age > 25f)
            {
                Say(c, PhoneByes[rng.Next(PhoneByes.Length)]);
                HangUp(m);
                Finish(c);
            }
        }
    }
}
