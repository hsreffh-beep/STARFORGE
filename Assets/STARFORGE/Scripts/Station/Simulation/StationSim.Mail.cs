using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class MailPick { public string[] items = new string[0]; }
    [Serializable] public class MailChance { public int chance; public string a, b; }

    /// <summary>A BM /datum/mail_pattern (Tools/import_mail.py).</summary>
    [Serializable]
    public class MailPattern
    {
        public string id, category, name, description, sender, title, text, sign, badFeeling;
        public int weight;
        public bool package, noMindshield, needMindshield;
        public string[] contents = new string[0], speciesOnly = new string[0], speciesNot = new string[0], jobsOnly = new string[0], jobsNot = new string[0];
        public MailPick[] pickOne = new MailPick[0];
        public MailChance[] chance = new MailChance[0];
    }

    [Serializable] public class MailCategoryWeight { public string category; public int weight; }

    [Serializable]
    public class MailRules
    {
        public float fireEvery = 300f, disappearAfter = 1200f;
        public int maxPerFire = 50, maxSealed = 80, crateCapacity = 50;
        public MailCategoryWeight[] categoryWeights = new MailCategoryWeight[0];
    }

    [Serializable] class MailFile { public MailRules rules = new MailRules(); public MailPattern[] patterns = new MailPattern[0]; }

    /// <summary>An envelope or a package addressed to someone (BM /obj/item/mail).</summary>
    public class MailState
    {
        public CrewMember Recipient;
        public string RecipientName, RecipientJob, Sender, Pattern, ArriveTime = "", OpenTime = "N/A";
        public bool Opened;
        public float ExpiresAt;           // an unopened letter disappears after MAIL_DISAPPEAR_TIME
        public float BadFeelingAsked = -1f;
        public CrewMember Carrier;        // the cargo worker taking it to the recipient
        public CrewMember DeliveredBy;    // who put it into the recipient's hands
    }

    /// <summary>
    /// BlueMoon mail (SSmail + mail.dm): every 5 minutes letters are written for the living crew at CentCom
    /// (clamp(living / rand(1, 5), 1, 50), none while 80 sealed letters are aboard); the next supply run brings them in a
    /// mail crate to the cargo bay. A letter opens only to its recipient's fingerprint and holds a letter and gifts from
    /// a pattern picked by category weight and then pattern weight, filtered by species, job and mindshield. Unopened mail
    /// disappears after 20 minutes. Cargo staff carry the letters to their recipients.
    /// </summary>
    public partial class StationSim
    {
        static MailFile mailData;
        static MailFile MailData
        {
            get
            {
                if (mailData != null) return mailData;
                TextAsset t = Resources.Load<TextAsset>("Data/mail");
                mailData = t != null ? JsonUtility.FromJson<MailFile>(t.text) : new MailFile();
                return mailData;
            }
        }

        public static MailPattern[] MailPatterns { get { return MailData.patterns; } }
        public static MailRules MailRules { get { return MailData.rules; } }

        public class WaitingMail { public CrewMember Recipient; public MailPattern Pattern; }

        readonly List<WaitingMail> mailWaiting = new List<WaitingMail>();
        public readonly List<ItemEntity> SealedMail = new List<ItemEntity>();
        public int MailWaiting { get { return mailWaiting.Count; } }

        /// <summary>Tests and the console: a letter for someone with a given pattern, straight into the waiting batch.</summary>
        public void QueueMail(CrewMember r, MailPattern p) { mailWaiting.Add(new WaitingMail { Recipient = r, Pattern = p }); }
        public int TotalMail;
        float mailTimer;
        bool mailRunPending;

        public const string MailCrate = "/obj/structure/closet/crate/mail";

        // ------------------------------------------------------------ SSmail fire

        void TickMail(float dt)
        {
            mailTimer += dt;
            if (mailTimer >= MailRules.fireEvery)
            {
                mailTimer = 0f;
                MailFire();
            }
            // bots open their own mail (BM try_open: the fingerprint matches); a carrier who drifted into routine
            // (work, a walk, food, rest) goes back to the letter in their hands — emergencies and orders are left alone
            foreach (CrewMember c in Crew)
            {
                if (c.IsPlayer || !c.CanAct) continue;
                ObjKind k = c.Obj.Kind;
                if ((k == ObjKind.None || k == ObjKind.Work || k == ObjKind.Wander || k == ObjKind.Eat || k == ObjKind.Rest) && ResumeMail(c)) continue;
                foreach (ItemEntity h in c.Hands)
                    if (h != null && h.Mail != null && !h.Mail.Opened && h.Mail.Recipient == c && Random01 < dt * 0.2f) { OpenMail(c, h); PutAwayMail(c, h); break; }
            }
        }

        /// <summary>SSmail/fire: the obsolete mail goes, then a batch of new letters for random living crew.</summary>
        public int MailFire()
        {
            DeleteObsoleteMail();
            if (SealedMail.Count > MailRules.maxSealed) return 0;
            if (mailWaiting.Count >= MailRules.crateCapacity) return 0;
            List<CrewMember> recipients = Crew.FindAll(c => !c.Dead && !c.IsSilicon && c.Job != null);
            int count = Mathf.Clamp(recipients.Count / (1 + rng.Next(5)), 1, MailRules.maxPerFire);
            int made = 0;
            for (int i = 0; i < count && recipients.Count > 0 && mailWaiting.Count < MailRules.crateCapacity; i++)
            {
                int k = rng.Next(recipients.Count);
                CrewMember r = recipients[k];
                recipients.RemoveAt(k);   // pick_n_take
                MailPattern p = ChooseMailPattern(r);
                if (p == null) continue;
                mailWaiting.Add(new WaitingMail { Recipient = r, Pattern = p });
                made++;
            }
            // the supply shuttle brings the crate on its next run; with nothing ordered, the mail makes the run itself
            if (mailWaiting.Count > 0 && PendingDeliveries == 0 && !mailRunPending) { mailRunPending = true; mailRunTimer = 45f; }
            return made;
        }

        float mailRunTimer;

        void TickMailRun(float dt)
        {
            if (!mailRunPending) return;
            mailRunTimer -= dt;
            if (mailRunTimer > 0f) return;
            mailRunPending = false;
            DeliverMailCrate();
        }

        void DeleteObsoleteMail()
        {
            for (int i = SealedMail.Count - 1; i >= 0; i--)
            {
                ItemEntity e = SealedMail[i];
                if (e.Mail == null || e.Mail.Opened) { SealedMail.RemoveAt(i); continue; }
                if (Elapsed < e.Mail.ExpiresAt) continue;
                SealedMail.RemoveAt(i);
                Vector2 at = e.Holder != null ? e.Holder.Position : e.Container != null ? e.Container.Center : e.Pos;
                Effect("spark", at, at, new Color(0.6f, 0.9f, 1f), 0.3f);   // do_fake_sparks
                Destroy(e);
            }
        }

        public static bool HasMindshield(CrewMember c)
        {
            return c.Job != null && (c.Department == "security" || c.Job.id == "captain" || c.Job.id == "hop");
        }

        /// <summary>regenerate_weight: 0 when a filter (species, job, mindshield) rules the recipient out.</summary>
        public static int MailWeight(MailPattern p, CrewMember r)
        {
            string sp = r.Profile != null ? r.Profile.species : "human";
            string job = r.Job != null ? r.Job.title : "";
            if (p.speciesOnly.Length > 0 && Array.IndexOf(p.speciesOnly, sp) < 0) return 0;
            if (Array.IndexOf(p.speciesNot, sp) >= 0) return 0;
            if (p.jobsOnly.Length > 0 && Array.IndexOf(p.jobsOnly, job) < 0) return 0;
            if (Array.IndexOf(p.jobsNot, job) >= 0) return 0;
            if (p.noMindshield && HasMindshield(r)) return 0;
            if (p.needMindshield && !HasMindshield(r)) return 0;
            return p.weight;
        }

        /// <summary>choose_pattern: a category by its weight, then a pattern by weight within it; if none fits, any pattern
        /// weighted by pattern × category weight.</summary>
        public MailPattern ChooseMailPattern(CrewMember r)
        {
            int total = 0;
            foreach (MailCategoryWeight cw in MailRules.categoryWeights) total += cw.weight;
            string cat = null;
            int roll = rng.Next(Math.Max(1, total));
            foreach (MailCategoryWeight cw in MailRules.categoryWeights) { if (roll < cw.weight) { cat = cw.category; break; } roll -= cw.weight; }
            MailPattern p = PickPattern(r, cat, false);
            return p ?? PickPattern(r, null, true);
        }

        MailPattern PickPattern(CrewMember r, string cat, bool byCategory)
        {
            int total = 0;
            List<KeyValuePair<MailPattern, int>> l = new List<KeyValuePair<MailPattern, int>>();
            foreach (MailPattern p in MailPatterns)
            {
                if (cat != null && p.category != cat) continue;
                int w = MailWeight(p, r);
                if (w <= 0) continue;
                if (byCategory) { MailCategoryWeight cw = Array.Find(MailRules.categoryWeights, x => x.category == p.category); w *= cw != null ? cw.weight : 1; }
                l.Add(new KeyValuePair<MailPattern, int>(p, w));
                total += w;
            }
            if (total <= 0) return null;
            int roll = rng.Next(total);
            foreach (KeyValuePair<MailPattern, int> kv in l) { if (roll < kv.Value) return kv.Key; roll -= kv.Value; }
            return l[l.Count - 1].Key;
        }

        // ------------------------------------------------------------ the letter itself

        /// <summary>text_customisation: %%подпись%%, the gender endings and "%->a | b%-" choices for the recipient.</summary>
        public static string MailText(string text, CrewMember r, string sender)
        {
            if (string.IsNullOrEmpty(text)) return "";
            bool f = r.Profile != null && r.Profile.female;
            string s = text.Replace("%%подпись%%", "\n<b>" + sender + "</b>");
            s = s.Replace("%%СЯ%%", f ? "ась" : "ся").Replace("%%ОН%%", f ? "она" : "он").Replace("%%ЕГО%%", f ? "её" : "его")
                 .Replace("%%НЕГО%%", f ? "неё" : "него").Replace("%%НЁМ%%", f ? "ней" : "нём").Replace("%%ЕМУ%%", f ? "ей" : "ему")
                 .Replace("%%А%%", f ? "а" : "").Replace("%%ЕН%%", f ? "на" : "ен");
            string[] parts = s.Split(new[] { "%-" }, StringSplitOptions.None);
            if (parts.Length > 1)
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder();
                foreach (string part in parts)
                {
                    if (part.StartsWith(">"))
                    {
                        string[] two = part.Substring(1).Split(new[] { " | " }, StringSplitOptions.None);
                        b.Append(two.Length > 1 ? (f ? two[1] : two[0]) : two[0]);
                    }
                    else b.Append(part);
                }
                s = b.ToString();
            }
            return s;
        }

        string MailSender(MailPattern p, CrewMember r)
        {
            string s = p.sender;
            if (s == "@random" || s == "@female" || s == "@male")
            {
                bool fem = s == "@female" || (s == "@random" && Random01 < 0.5f);
                s = CharacterProfile.RandomName(new System.Random(rng.Next()), "human", fem);   // random_unique_name
            }
            return s;
        }

        /// <summary>create_mail_for_recipient + pattern apply(): the envelope (or package) with the letter and the gifts.</summary>
        public ItemEntity MakeMail(WaitingMail w, Vector2 at)
        {
            CrewMember r = w.Recipient;
            MailPattern p = w.Pattern;
            ItemDef d = Content.Item(p.package ? "/obj/item/mail/package" : "/obj/item/mail/envelope");
            if (d == null) return null;
            ItemEntity mail = SpawnItem(d, at, false);
            string sender = MailSender(p, r);
            mail.Mail = new MailState { Recipient = r, RecipientName = r.Name, RecipientJob = r.Job != null ? r.Job.name : "N/A", Pattern = p.id,
                                        ArriveTime = TimeText, ExpiresAt = Elapsed + MailRules.disappearAfter };
            if (!string.IsNullOrEmpty(p.text))
            {
                string body = MailText(p.text, r, sender);
                if (!string.IsNullOrEmpty(p.sign)) body += "\n\n<i>" + MailText(p.sign, r, sender) + "</i>";
                ItemEntity letter = NewSheet(at, "<b>" + MailText(p.title, r, sender) + "</b>\n\n" + body, null);
                if (letter != null) PutInto(letter, mail);
            }
            List<string> goods = new List<string>(p.contents);
            foreach (MailPick pk in p.pickOne) if (pk.items.Length > 0) goods.Add(pk.items[rng.Next(pk.items.Length)]);
            foreach (MailChance ch in p.chance) goods.Add(rng.Next(100) < ch.chance ? ch.a : ch.b);
            foreach (string g in goods)
            {
                ItemDef gd = Content.Item(g) ?? Content.ItemLike(g);
                if (gd == null) continue;
                ItemEntity it = SpawnItem(gd, at, false);
                PutInto(it, mail);
            }
            // 25 % of letters carry a garbled sender (BM: CentCom, N/A, deleted, unknown...)
            if (rng.Next(100) < 25) { string[] odd = { "Центральное Командование", "N/A", "Не указан", "УДАЛЕНО", "НЕИЗВЕСТНО" }; sender = odd[rng.Next(odd.Length)]; }
            mail.Mail.Sender = sender;
            TotalMail++;
            return mail;
        }

        /// <summary>send_storage: the mail crate (BM /obj/structure/closet/crate/mail) lands in the cargo bay with the letters.</summary>
        public Machine DeliverMailCrate()
        {
            if (mailWaiting.Count == 0) return null;
            StructureTemplate t = TemplateFor(MailCrate);
            List<Int2> bay = Map.RoleSpots("cargo") ?? Map.Hallway;
            Int2 cell = new Int2(-1, -1);
            for (int tries = 0; tries < 40 && cell.x < 0; tries++)
            {
                Int2 c = bay[rng.Next(bay.Count)];
                if (!Map.IsSolid(c.x, c.y) && MachineAt(c) == null && Map.DoorAt(c.x, c.y) == null && !Crew.Exists(o => o.Cell == c)) cell = c;
            }
            if (cell.x < 0) return null;
            Machine crate = null;
            if (t != null)
            {
                StationObject n = new StationObject { type = t.type, kind = "closet", name = "mail crate", s = t.s, layer = t.layer, dense = false, dir = 2, x = cell.x, y = cell.y };
                int idx = Map.AddObject(n);
                if (objIntegrity != null && objIntegrity.Length <= idx) Array.Resize(ref objIntegrity, Map.File.objects.Length);
                StationMachine sm = new StationMachine { x = cell.x, y = cell.y, cls = "closet", type = t.type, name = "mail crate", obj = idx, spriteOpen = t.spriteOpen, spriteBody = t.spriteBody, dir = 2 };
                crate = new Machine { Cls = "closet", Type = t.type, X = cell.x, Y = cell.y, Name = "Почтовый ящик", Info = sm, ObjIndex = idx, Opened = false };
                crate.Area = Map.File.area[Map.Index(cell.x, cell.y)];
                RegisterMachine(crate);
                if (ObjectsChanged != null) ObjectsChanged(cell);
            }
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            int n2 = 0;
            foreach (WaitingMail w in mailWaiting)
            {
                if (w.Recipient == null || w.Recipient.Dead) continue;
                ItemEntity m = MakeMail(w, at);
                if (m == null) continue;
                if (crate != null) StoreIn(crate, m);
                else { m.Pos = at + new Vector2((Random01 - 0.5f) * 0.6f, (Random01 - 0.5f) * 0.6f); AddToCell(m); }
                SealedMail.Add(m);
                n2++;
            }
            mailWaiting.Clear();
            if (ItemsChanged != null) ItemsChanged(cell);
            Announce("Карго: прибыл почтовый контейнер — писем и посылок: " + n2 + ".");
            return crate;
        }

        // ------------------------------------------------------------ opening

        /// <summary>try_open + open: the fingerprint scanner lets only the recipient in; a pattern with a bad feeling asks
        /// first (use it again within 10 s to open anyway). The letter goes to the other hand, the gifts stay inside.</summary>
        public string OpenMail(CrewMember c, ItemEntity mail)
        {
            MailState m = mail.Mail;
            if (m == null) return null;
            if (m.Opened) return null;
            if (c.IsSilicon) return "Вы не понимаете, что делать с этим свёртком...";
            if (m.Recipient != c) { Sfx("denied", c.Position); return "ОТКАЗАНО В ДОСТУПЕ: отпечатки не совпадают."; }
            MailPattern p = Array.Find(MailPatterns, x => x.id == m.Pattern);
            if (p != null && !string.IsNullOrEmpty(p.badFeeling) && c.IsPlayer && (m.BadFeelingAsked < 0f || Elapsed - m.BadFeelingAsked > 10f))
            {
                m.BadFeelingAsked = Elapsed;
                return p.badFeeling + " (используйте ещё раз в течение 10 с, чтобы всё же открыть)";
            }
            m.Opened = true;
            m.OpenTime = TimeText;
            SealedMail.Remove(mail);
            ItemDef opened = Content.Item(mail.Def.type + "/opened");
            if (opened != null) mail.Def = opened;
            Sfx("chime", c.Position);
            ItemEntity letter = mail.Contents.Find(x => IsPaper(x.Def));
            int other = 1 - c.ActiveHand;
            if (letter != null && mail.Holder == c && c.Hands.Length > 1 && c.Hands[other] == null)
            {
                mail.Contents.Remove(letter);
                letter.InItem = null;
                c.Hands[other] = letter;
                letter.Holder = c;
            }
            if (!c.IsPlayer && p != null) Say(c, p.category == "spam" ? "Опять спам..." : p.category == "family" ? "Письмо из дома!" : "О, почта!");
            return "ДОСТУП РАЗРЕШЁН. Приятного пользования, " + c.FirstName + "!" + (letter != null && c.Hands[other] == letter ? " Письмо — в другой руке." : "");
        }

        /// <summary>Both hands busy: the active hand's thing goes into the bag, or down at the feet.</summary>
        void FreeAHand(CrewMember c)
        {
            if (c.Hands[0] == null || (c.Hands.Length > 1 && c.Hands[1] == null)) return;
            ItemEntity e = c.HeldItem ?? c.Hands[0];
            Unhold(c, e);
            if (BackCapacity(c) > c.Backpack.Count && e.Def.wclass <= 3) { c.Backpack.Add(e); e.Holder = c; }
            else { e.Pos = c.Position; AddToCell(e); if (ItemsChanged != null) ItemsChanged(c.Cell); }
        }

        /// <summary>A bot that has read its mail puts the letter and the envelope (gifts inside) in the bag, or drops them:
        /// hands stay free for work.</summary>
        void PutAwayMail(CrewMember c, ItemEntity mail)
        {
            foreach (ItemEntity e in new[] { c.Hands[0], c.Hands.Length > 1 ? c.Hands[1] : null })
            {
                if (e == null || (e != mail && !(IsPaper(e.Def) && e.InItem == null))) continue;
                Unhold(c, e);
                if (BackCapacity(c) > c.Backpack.Count && e.Def.wclass <= 3) { c.Backpack.Add(e); e.Holder = c; }
                else { e.Pos = c.Position + new Vector2((Random01 - 0.5f) * 0.4f, -0.2f); AddToCell(e); if (ItemsChanged != null) ItemsChanged(c.Cell); }
            }
        }

        public string MailInfo(ItemEntity e)
        {
            MailState m = e.Mail;
            if (m == null) return "";
            return "ОТПРАВИТЕЛЬ — " + m.Sender + "\nПОЛУЧАТЕЛЬ — " + m.RecipientName + "\nДОЛЖНОСТЬ ПОЛУЧАТЕЛЯ — " + m.RecipientJob
                   + "\nДАТА ПРИБЫТИЯ — " + m.ArriveTime + "\nВСКРЫТО — " + m.OpenTime;
        }

        // ------------------------------------------------------------ cargo staff carry the mail (bots)

        public bool TryDeliverMailForTest(CrewMember c) { return TryDeliverMail(c); }
        public bool TryFetchMailForTest(CrewMember c) { return TryFetchMail(c); }
        public void StartMailmatRunForTest(CrewMember c, Machine crate, Machine mm)
        {
            SetObjective(c, new Objective { Kind = ObjKind.Mail, Stage = 5, Machine = crate, Dest = mm, Timer = 240f, Text = "разбирает почту" }, CrewActivity.Working);
        }

        /// <summary>Stages 5–6: crate → bag → dispenser (cargo). Stage 10: to the dispenser, finger on the scanner, take the mail.</summary>
        void TickMailmatBot(CrewMember c, Objective o, float dt)
        {
            if (o.Timer <= 0f || o.Dest == null || (o.Dest.ObjIndex >= 0 && Map.Removed[o.Dest.ObjIndex])) { Finish(c); return; }
            Machine target = o.Stage == 5 ? o.Machine : o.Dest;
            if (target == null) { Finish(c); return; }
            if ((target.Center - c.Position).magnitude > 1.5f)
            {
                if (!c.Travelling && !PathNextTo(c, target)) { Finish(c); return; }
                if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                return;
            }
            c.Velocity = Vector2.zero;
            switch (o.Stage)
            {
                case 5:
                {
                    ItemEntity bag = BagOf(c);
                    if (bag == null)
                    {
                        bag = SpawnItem(MailBag, c.Position);   // the cargo bay keeps mail bags
                        if (bag == null || !Give(c, bag)) { Finish(c); return; }
                    }
                    if (!target.Opened) ToggleCloset(c, target);
                    GatherMail(c, bag, target.Cell);
                    o.Stage = 6;
                    o.Age = 0f;
                    c.Travelling = false;
                    return;
                }
                case 6:
                {
                    o.Age += dt;
                    if (o.Age < 2f) return;   // BM do_after 2 SECONDS at the dispenser
                    ItemEntity bag = BagOf(c);
                    if (bag != null && bag.Contents.Exists(e => IsMail(e.Def))) MailmatBag(c, target, bag);
                    Say(c, "Почта в почтомате.");
                    Finish(c);
                    return;
                }
                default:   // 10
                {
                    if (MailmatDispense(c, target) != null)
                        foreach (ItemEntity e in Items.ToArray())
                        {
                            if (e.Mail == null || e.Mail.Recipient != c || e.Holder != null || e.Container != null || (e.Pos - c.Position).magnitude >= 1f) continue;
                            FreeAHand(c);
                            Give(c, e);
                        }
                    Finish(c);
                    return;
                }
            }
        }

        /// <summary>Choose(): a bot that still carries someone else's sealed letter (pulled away to rest, an order...) finishes
        /// the delivery before anything else routine.</summary>
        bool ResumeMail(CrewMember c)
        {
            foreach (ItemEntity h in c.Hands)
            {
                if (h == null || h.Mail == null || h.Mail.Opened || h.Mail.Recipient == c || h.Mail.Recipient == null || h.Mail.Recipient.Dead) continue;
                h.Mail.Carrier = c;
                SetObjective(c, new Objective { Kind = ObjKind.Mail, Stage = 1, Timer = 240f, Text = "разносит почту", Mail = h }, CrewActivity.Working);
                return true;
            }
            return false;
        }

        /// <summary>A free cargo worker takes a sealed letter from a mail crate and starts carrying it.</summary>
        bool TryDeliverMail(CrewMember c)
        {
            Machine mm = MailmatNear(c.Position);
            if (mm != null) return TryMailmatRun(c, mm);
            ItemEntity pick = null;
            Machine from = null;
            foreach (ItemEntity e in SealedMail)
            {
                if (e.Mail.Carrier != null || e.Mail.Recipient == null || e.Mail.Recipient.Dead || e.Holder != null) continue;
                if (e.Container != null && e.Container.Cls == "closet") { pick = e; from = e.Container; break; }
            }
            if (pick == null) return false;
            pick.Mail.Carrier = c;
            Objective o = new Objective { Kind = ObjKind.Mail, Goal = from.Cell, Timer = 240f, Text = "разносит почту", Mail = pick };
            c.Obj = o;
            c.Activity = CrewActivity.Working;
            c.ActivityText = o.Text;
            c.Travelling = false;
            return true;
        }

        /// <summary>BM cargo routine: open the mail crate, sweep its letters into the mail bag, load them into the dispenser.</summary>
        bool TryMailmatRun(CrewMember c, Machine mm)
        {
            Machine crate = null;
            foreach (ItemEntity e in SealedMail)
                if (e.Container != null && e.Container.Cls == "closet" && e.Container != mm) { crate = e.Container; break; }
            if (crate == null) return false;
            SetObjective(c, new Objective { Kind = ObjKind.Mail, Stage = 5, Machine = crate, Dest = mm, Timer = 240f, Text = "разбирает почту" }, CrewActivity.Working);
            return true;
        }

        ItemEntity BagOf(CrewMember c)
        {
            foreach (ItemEntity h in c.Hands) if (h != null && IsMailBag(h.Def)) return h;
            foreach (ItemEntity h in c.Backpack) if (IsMailBag(h.Def)) return h;
            return null;
        }

        /// <summary>A crew member with letters in a dispenser goes and gets them (idle time only).</summary>
        bool TryFetchMail(CrewMember c)
        {
            if (c.IsSilicon || Random01 > 0.35f) return false;
            foreach (Machine mm in machinesByClass("mailmat"))
            {
                if (mm.ObjIndex >= 0 && Map.Removed[mm.ObjIndex]) continue;
                if (MailFor(mm, c) == 0) continue;
                SetObjective(c, new Objective { Kind = ObjKind.Mail, Stage = 10, Dest = mm, Timer = 180f, Text = "идёт за почтой" }, CrewActivity.Idle);
                return true;
            }
            return false;
        }

        /// <summary>No way to the recipient (no access, gone): the letter is left where the carrier stands for someone else.</summary>
        void DropMail(CrewMember c, ItemEntity mail)
        {
            if (mail.Holder == c) { Unhold(c, mail); mail.Pos = c.Position; AddToCell(mail); if (ItemsChanged != null) ItemsChanged(c.Cell); }
            mail.Mail.Carrier = null;
        }

        void TickMailRunBot(CrewMember c, Objective o, float dt)
        {
            o.Timer -= dt;
            if (o.Stage >= 5) { TickMailmatBot(c, o, dt); return; }
            ItemEntity mail = o.Mail;
            if (o.Timer <= 0f || mail == null || mail.Mail == null || mail.Mail.Opened || !Items.Contains(mail) && mail.Container == null && mail.Holder == null)
            {
                if (mail != null && mail.Mail != null) DropMail(c, mail);
                Finish(c);
                return;
            }
            CrewMember r = mail.Mail.Recipient;
            switch (o.Stage)
            {
                case 0:   // to the crate, open it, take the letter
                {
                    Machine crate = mail.Container;
                    if (crate == null) { if (mail.Holder == c) { o.Stage = 1; return; } mail.Mail.Carrier = null; Finish(c); return; }
                    if ((crate.Center - c.Position).magnitude > 1.5f)
                    {
                        if (!c.Travelling && !PathNextTo(c, crate)) { mail.Mail.Carrier = null; Finish(c); return; }
                        if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                        return;
                    }
                    if (!crate.Opened) ToggleCloset(c, crate);
                    if (mail.Container != null) { crate.Contents.Remove(mail); mail.Container = null; mail.Pos = crate.Center; AddToCell(mail); }
                    if (mail.Holder == null) { RemoveFromCell(mail); if (!Give(c, mail)) { mail.Pos = crate.Center; AddToCell(mail); mail.Mail.Carrier = null; Finish(c); return; } }
                    o.Stage = 1;
                    c.Travelling = false;
                    return;
                }
                case 1:   // to the recipient, wherever they are now
                {
                    if (r == null || r.Dead || mail.Holder != c) { mail.Mail.Carrier = null; Finish(c); return; }
                    float gap = (r.Position - c.Position).magnitude;
                    if (gap > 1.4f && !(gap < 2.5f && !c.Travelling && c.Path.Count == 0))   // the free tile beside them may be a step away
                    {
                        o.Search -= dt;
                        if (!c.Travelling || o.Search <= 0f)
                        {
                            o.Search = 3f;   // people move: re-plan every few seconds
                            if (!PathTo(c, NearFreeCell(r.Cell, c))) { DropMail(c, mail); Finish(c); return; }   // the tile beside them, theirs is taken
                        }
                        if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                        return;
                    }
                    Unhold(c, mail);
                    Give(r, mail);
                    mail.Mail.DeliveredBy = c;
                    Sfx("rustle1", r.Position);
                    Say(c, r.IsPlayer ? r.FirstName + ", вам почта!" : "Почта для " + r.FirstName + ".");
                    mail.Mail.Carrier = null;
                    Finish(c);
                    return;
                }
            }
        }
    }
}
