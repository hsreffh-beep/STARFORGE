using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// ERP (WhiteMoon interaction menu + BlueMoon arousal): invitations with consent, scenes, rope ties drawn on the body,
    /// restraint clothing, toys used on yourself or a partner, a climax at the profile's threshold. Every action re-checks
    /// both profiles; /lewd stop is the safeword (ends scenes, unties, takes restraints off), /lewd off leaves ERP.
    /// </summary>
    public partial class StationSim
    {
        // the numbers are sent in "/lewd request" commands: append new actions, never renumber
        public enum LewdAction { Kiss, Caress, Intimacy, Restraint, NegotiatedScene, Hug, Spank, Tickle, Toy, Dress }

        public static readonly LewdAction[] LewdSocial = { LewdAction.Kiss, LewdAction.Hug, LewdAction.Caress };
        public static readonly LewdAction[] LewdIntimate = { LewdAction.Intimacy, LewdAction.Toy, LewdAction.NegotiatedScene };
        public static readonly LewdAction[] LewdBdsm = { LewdAction.Restraint, LewdAction.Dress, LewdAction.Spank, LewdAction.Tickle };

        sealed class LewdRequest
        {
            public CrewMember From, To;
            public LewdAction Action;
            public int Arg;          // Restraint: the tie bits
            public string Interaction;   // a WhiteMoon interaction (lewd_interactions.json) the scene starts with
            public int Number;
            public float Expires;
        }

        /// <summary>An invitation waiting for this person's answer (the ERP panel lists them).</summary>
        public struct LewdInvite { public int Number; public string From; public string Action; public float SecondsLeft; }

        readonly List<LewdRequest> lewdRequests = new List<LewdRequest>();
        readonly List<LewdRequest> lewdScenes = new List<LewdRequest>();
        readonly Dictionary<CrewMember, float> lastLewdRequest = new Dictionary<CrewMember, float>();
        int nextLewdRequest;

        internal void AddLustWish()
        {
            StationFile file = Map.File;
            // One machine in each station's commons. Leave other layouts to their maps.
            bool box = file.name == "NTSS Box Station - Erida";
            if (!box && file.name != "NSS MetaStation") return;
            Int2 cell = box ? new Int2(140, 135) : new Int2(151, 160);
            if (Map.IsSolid(cell.x, cell.y) || Map.DoorAt(cell.x, cell.y) != null || MachineAt(cell) != null) return;
            int area = file.area[Map.Index(cell.x, cell.y)];
            var obj = new StationObject
            {
                x = cell.x, y = cell.y, type = AdultCatalog.Vendor, name = "LustWish",
                kind = "machine", dense = true, s = -1, layer = 2.9f, dir = 2
            };
            int idx = Map.AddObject(obj);
            var info = new StationMachine
            {
                x = cell.x, y = cell.y, cls = "vending", type = obj.type, name = obj.name, obj = idx
            };
            var machine = new Machine
            {
                X = cell.x, Y = cell.y, Cls = info.cls, Type = info.type, Name = info.name, Info = info,
                ObjIndex = idx, Area = area
            };
            foreach (ItemDef item in AdultCatalog.CreateItems())
                machine.Stock.Add(new VendProduct { type = item.type, amount = item.type == AdultCatalog.Barrier ? 12 : 5 });
            foreach (string type in new[] { "/obj/item/clothing/head/maid", "/obj/item/clothing/under/costume/maid",
                                           "/obj/item/clothing/under/dress/corset", "/obj/item/clothing/under/latex",
                                           "/obj/item/clothing/shoes/highheels" })
                if (Content.Item(type) != null) machine.Stock.Add(new VendProduct { type = type, amount = 4 });
            RegisterMachine(machine);
        }

        // ------------------------------------------------------------ state

        public static bool LewdEnabled(CrewMember c)
        {
            return c != null && c.IsPlayer && !c.IsSilicon && c.Profile != null && c.Profile.age >= 18
                && !c.LewdOptOut && !c.Profile.textOnlyLewd && PermitsLewd(c.Profile.erpPreference);
        }

        static float LewdArousalLimit(CrewMember c)
        {
            float tolerance = c.Profile.lewdTolerance;
            return 100f * (tolerance > 0f ? Mathf.Clamp(tolerance, 0.5f, 2f) : 1f);
        }

        public static int LewdArousalPercent(CrewMember c)
        {
            return Mathf.RoundToInt(Mathf.Clamp01(c.LewdArousal / LewdArousalLimit(c)) * 100f);
        }

        static void AddLewdArousal(CrewMember c, float amount)
        {
            c.LewdArousal = Mathf.Min(LewdArousalLimit(c), c.LewdArousal + amount);
        }

        static bool PermitsLewd(LewdPreference p) { return p == LewdPreference.Ask || p == LewdPreference.Yes; }

        static bool ReadyForLewd(CrewMember c)
        {
            return LewdEnabled(c) && c.CanAct && !c.Cuffed && c.EscortedBy == null && c.InMachine == null
                && c.BuckledTo < 0 && c.CarriedBy == null && (c.GrabbedBy == null || c.GrabbedBy.GrabLevel < 2);
        }

        /// <summary>Tied arms, mittens, shackles or a straitjacket: the hands can't hold or use anything.</summary>
        public static bool LewdHandsBound(CrewMember c)
        {
            if (c == null) return false;
            if ((c.LewdTies & AdultCatalog.TieArms) != 0) return true;
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn)
                if (kv.Value != null && AdultCatalog.BindsHands(kv.Value.Def.type)) return true;
            return false;
        }

        public static bool LewdGagged(CrewMember c)
        {
            return c != null && c.Worn.TryGetValue("mask", out ItemEntity m) && m != null && m.Def.type == AdultCatalog.BallGag && !m.On;
        }

        /// <summary>Speech through a ball gag: letters become muffled sounds, punctuation and length stay.</summary>
        public string GagSpeech(CrewMember c, string text)
        {
            if (!LewdGagged(c) || string.IsNullOrEmpty(text)) return text;
            const string sounds = "мммфммхмнф";
            StringBuilder b = new StringBuilder(text.Length);
            bool start = true;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsLetter(ch))
                {
                    char m = sounds[(ch * 7 + i * 3) % sounds.Length];
                    b.Append(start && char.IsUpper(ch) ? char.ToUpperInvariant(m) : m);
                    start = false;
                }
                else { b.Append(ch); start = ch == ' ' || ch == '.' || ch == '!' || ch == '?'; }
            }
            return b.ToString();
        }

        static void SetTies(CrewMember c, int ties)
        {
            c.LewdTies = ties & AdultCatalog.TieAll;
            c.LewdBound = (c.LewdTies & AdultCatalog.TieLegs) != 0;   // tied legs: CanMove is false
        }

        public static string TieText(int ties)
        {
            if (ties == 0) return "";
            List<string> parts = new List<string>();
            for (int i = 0; i < AdultCatalog.TieBits.Length; i++)
                if ((ties & AdultCatalog.TieBits[i]) != 0) parts.Add(AdultCatalog.TieNames[i].ToLowerInvariant());
            return string.Join(", ", parts.ToArray());
        }

        // ------------------------------------------------------------ actions and their checks

        public static string LewdActionLabel(LewdAction action)
        {
            switch (action)
            {
                case LewdAction.Kiss: return "Поцелуй";
                case LewdAction.Caress: return "Ласка";
                case LewdAction.Intimacy: return "Интимная сцена";
                case LewdAction.Restraint: return "Связать";
                case LewdAction.NegotiatedScene: return "Оговорённая сцена Non-con";
                case LewdAction.Hug: return "Объятие";
                case LewdAction.Spank: return "Отшлёпать";
                case LewdAction.Tickle: return "Пощекотать пером";
                case LewdAction.Toy: return "Игрушка в руке";
                case LewdAction.Dress: return "Надеть предмет в руке";
                default: return "";
            }
        }

        static bool Simple(LewdAction a) { return a == LewdAction.Kiss || a == LewdAction.Caress || a == LewdAction.Hug; }
        static bool IsScene(LewdAction a) { return a == LewdAction.Intimacy || a == LewdAction.NegotiatedScene; }

        /// <summary>Null if <paramref name="from"/> may invite <paramref name="to"/> to this now, otherwise why not.
        /// The ERP panel greys its buttons with the same answer.</summary>
        public string LewdCheck(CrewMember from, CrewMember to, LewdAction action, int arg)
        {
            if (string.IsNullOrEmpty(LewdActionLabel(action))) return "Неизвестное действие.";
            string reach = LewdReach(from, to);
            if (reach != null) return reach;
            bool needHands = action != LewdAction.Kiss && action != LewdAction.Hug && action != LewdAction.NegotiatedScene;
            if (needHands && LewdHandsBound(from)) return "Ваши руки связаны.";
            string held = from.HeldItem != null ? from.HeldItem.Def.type : null;
            switch (action)
            {
                case LewdAction.Intimacy:
                case LewdAction.Toy:
                    if ((from.Profile.requireLewdBarrier || to.Profile.requireLewdBarrier) && !from.LewdBarrier && !to.LewdBarrier)
                        return "Кто-то из вас требует защиту: наденьте презерватив.";
                    if (action == LewdAction.Toy && !AdultCatalog.IsToy(held)) return "Возьмите игрушку в активную руку.";
                    break;
                case LewdAction.NegotiatedScene:
                    if (!PermitsLewd(from.Profile.nonConPreference) || !PermitsLewd(to.Profile.nonConPreference)) return "Non-con не разрешён в профиле.";
                    break;
                case LewdAction.Restraint:
                    if (!PermitsLewd(from.Profile.restraintPreference) || !PermitsLewd(to.Profile.restraintPreference)) return "Связывание не разрешено в профиле.";
                    if (held != AdultCatalog.Rope) return "Возьмите мягкие путы в активную руку.";
                    if ((arg & AdultCatalog.TieAll) == 0) return "Выберите, что связать.";
                    if ((to.LewdTies | (arg & AdultCatalog.TieAll)) == to.LewdTies) return "Это уже связано.";
                    break;
                case LewdAction.Dress:
                    if (!PermitsLewd(from.Profile.restraintPreference) || !PermitsLewd(to.Profile.restraintPreference)) return "Связывание не разрешено в профиле.";
                    if (held == null || !AdultCatalog.IsRestraint(held)) return "Возьмите в руку кляп, повязку, ошейник или другой фиксатор.";
                    if (to.Worn.TryGetValue(from.HeldItem.Def.slot, out ItemEntity there) && there != null) return "Это место у партнёра уже занято.";
                    break;
                case LewdAction.Spank:
                    if (!PermitsLewd(from.Profile.restraintPreference) || !PermitsLewd(to.Profile.restraintPreference)) return "BDSM не разрешён в профиле.";
                    break;
                case LewdAction.Tickle:
                    if (held != AdultCatalog.Feather) return "Возьмите перо в активную руку.";
                    break;
            }
            return null;
        }

        void LewdNotice(CrewMember c, string text)
        {
            if (c == null || !c.IsPlayer) return;
            Radio.Post(new ChatMessage
            {
                Time = TimeText, Channel = "ERP", Color = RadioSystem.SystemColor, Speaker = "", Text = text,
                System = true, ForCrew = c.Id
            });
        }

        public string RequestLewd(CrewMember from, CrewMember to, LewdAction action) { return RequestLewd(from, to, action, 0); }

        public string RequestLewd(CrewMember from, CrewMember to, LewdAction action, int arg)
        {
            string why = LewdCheck(from, to, action, arg);
            if (why != null) return why;
            if (!IsScene(action) && LewdSceneBetween(from, to) != null)
            {
                // inside a scene the partner has already said yes: toys, spanks and kisses go at once
                var inScene = new LewdRequest { From = from, To = to, Action = action, Arg = arg, Number = ++nextLewdRequest, Expires = Elapsed + 30f };
                lewdRequests.Add(inScene);
                LewdNotice(to, AnswerLewd(to, inScene.Number, true));
                return null;
            }
            if (lastLewdRequest.TryGetValue(from, out float previous) && Elapsed - previous < 3f)
                return "Перед следующим приглашением подождите три секунды.";
            if (lewdRequests.Exists(r => r.Expires > Elapsed && (r.From == from || r.To == to)))
                return "Приглашение уже ожидает ответа.";
            if (IsScene(action) && lewdScenes.Exists(r => r.From == from || r.To == from || r.From == to || r.To == to))
                return "Сначала завершите текущую сцену.";
            var request = new LewdRequest { From = from, To = to, Action = action, Arg = arg, Number = ++nextLewdRequest, Expires = Elapsed + 30f };
            lastLewdRequest[from] = Elapsed;
            lewdRequests.Add(request);
            if (Simple(action) && from.Profile.erpPreference == LewdPreference.Yes && to.Profile.erpPreference == LewdPreference.Yes)
            {
                LewdNotice(to, AnswerLewd(to, request.Number, true));
                return null;
            }
            string what = LewdActionLabel(action) + (action == LewdAction.Restraint ? " (" + TieText(arg) + ")"
                : action == LewdAction.Dress ? ": " + from.HeldItem.Def.name : "");
            LewdNotice(to, VisibleName(from) + " предлагает: " + what + ". Ответьте в ERP-панели или /lewd accept " + request.Number + " · /lewd decline " + request.Number + ".");
            return "Приглашение отправлено на 30 секунд.";
        }

        public string AnswerLewd(CrewMember to, int number, bool accept)
        {
            int index = lewdRequests.FindIndex(r => r.To == to && r.Number == number);
            if (index < 0) return "Приглашение истекло или недоступно.";
            LewdRequest request = lewdRequests[index];
            lewdRequests.RemoveAt(index);
            CrewMember from = request.From;
            if (request.Expires <= Elapsed) return "Приглашение истекло.";
            if (!accept)
            {
                LewdNotice(from, "Приглашение отклонено.");
                return "Приглашение отклонено.";
            }
            LewdAction action = request.Action;
            string blocked = request.Interaction != null ? LewdInteractionCheck(from, to, LewdInteraction(request.Interaction))
                : LewdCheck(from, to, action, request.Arg);
            if (blocked != null) { LewdNotice(from, "Действие больше недоступно: " + blocked); return "Действие больше недоступно: " + blocked; }
            string fromName = VisibleName(from), toName = VisibleName(to);
            LewdActionFx(from, to, action);   // the pink line, the sound, the lean (StationSim.LewdInteractions)
            switch (action)
            {
                case LewdAction.Intimacy:
                case LewdAction.NegotiatedScene:
                    if (lewdScenes.Exists(r => r.From == from || r.To == from || r.From == to || r.To == to)) return "Сначала завершите текущую сцену.";
                    request.Expires = Elapsed + 45f;
                    lewdScenes.Add(request);
                    LewdNotice(from, "Сцена с " + toName + " началась. /lewd stop — завершить.");
                    if (request.Interaction != null) PerformLewd(from, to, LewdInteraction(request.Interaction));
                    return "Сцена с " + fromName + " началась. /lewd stop — завершить.";
                case LewdAction.Restraint:
                    SetTies(to, to.LewdTies | request.Arg);
                    LewdNotice(from, "Вы связали " + toName + ": " + TieText(request.Arg) + ".");
                    return fromName + " связывает вас: " + TieText(request.Arg) + ". /lewd untie — освободиться.";
                case LewdAction.Dress:
                {
                    ItemEntity item = from.HeldItem;
                    string slot = item.Def.slot;
                    Unhold(from, item);
                    to.Worn[slot] = item;
                    item.Holder = to;
                    LewdNotice(from, "Вы надели " + item.Def.name + " на " + toName + ".");
                    return fromName + " надевает на вас " + item.Def.name + ". Снять — в инвентаре или /lewd stop.";
                }
                case LewdAction.Toy:
                    AddLewdArousal(to, 15f);
                    AddLewdArousal(from, 4f);
                    LewdNotice(from, "Вы используете " + from.HeldItem.Def.name + " на " + toName + ".");
                    return fromName + " использует на вас " + from.HeldItem.Def.name + ". Возбуждение: " + LewdArousalPercent(to) + "%.";
                case LewdAction.Spank:
                    AddLewdArousal(to, from.HeldItem != null && from.HeldItem.Def.type == AdultCatalog.Paddle ? 10f : 6f);
                    LewdNotice(from, "Вы шлёпаете " + toName + ".");
                    return fromName + " шлёпает вас.";
                case LewdAction.Tickle:
                    AddLewdArousal(to, 5f);
                    LewdNotice(from, "Вы щекочете " + toName + " пером.");
                    return fromName + " щекочет вас пером.";
                default:
                {
                    float increase = action == LewdAction.Kiss ? 8f : action == LewdAction.Hug ? 5f : 15f;
                    AddLewdArousal(from, increase);
                    AddLewdArousal(to, increase);
                    LewdNotice(from, LewdActionLabel(action) + " с " + toName + " — подтверждено.");
                    return LewdActionLabel(action) + " с " + fromName + " — подтверждено.";
                }
            }
        }

        // ------------------------------------------------------------ on yourself

        /// <summary>The ERP panel's "on yourself" buttons: toy, protection, wearing a restraint, tying the body or groin.</summary>
        public string LewdSelf(CrewMember c, string what, int arg)
        {
            if (!LewdEnabled(c)) return "ERP выключено.";
            switch (what)
            {
                case "toy":
                    if (c.HeldItem == null || c.HeldItem.Def.kind != "adult_device") return "Возьмите игрушку в активную руку.";
                    return UseLewdItem(c, c.HeldItem);
                case "wear":
                    if (c.HeldItem == null || !AdultCatalog.IsRestraint(c.HeldItem.Def.type)) return "Возьмите в руку фиксатор.";
                    if (!ReadyForLewd(c)) return "Вы сейчас не можете действовать.";
                    string name = c.HeldItem.Def.name;
                    Equip(c, c.HeldItem);
                    return "Вы надеваете " + name + ".";
                case "tie":
                    if (!ReadyForLewd(c)) return "Вы сейчас не можете действовать.";
                    if (!PermitsLewd(c.Profile.restraintPreference)) return "Связывание не разрешено в профиле.";
                    if (c.HeldItem == null || c.HeldItem.Def.type != AdultCatalog.Rope) return "Возьмите мягкие путы в активную руку.";
                    if (LewdHandsBound(c)) return "Ваши руки связаны.";
                    arg &= AdultCatalog.TieBody | AdultCatalog.TieGroin;   // the rest can't be tied on yourself
                    if (arg == 0) return "Самому можно обвязать только корпус и пах.";
                    SetTies(c, c.LewdTies | arg);
                    return "Вы обвязываете себя: " + TieText(arg) + ". /lewd untie — развязать.";
                case "protect":
                    if (c.LewdBarrier) { c.LewdBarrier = false; return "Барьерная защита снята."; }
                    ItemEntity barrier = c.FindItem(d => d.type == AdultCatalog.Barrier);
                    if (barrier == null) return "Нет презерватива (LustWish, вкладка «Защита»).";
                    c.LewdBarrier = true;
                    Destroy(barrier);
                    return "Барьерная защита надета.";
            }
            return "Действие сейчас недоступно.";
        }

        /// <summary>Unties <paramref name="target"/>: yourself always, someone else within reach.</summary>
        public string LewdUntie(CrewMember c, CrewMember target)
        {
            if (target == null) target = c;
            if (target.LewdTies == 0) return target == c ? "Вы не связаны." : "Партнёр не связан.";
            if (target != c && ((target.Position - c.Position).magnitude > 1.7f || LewdHandsBound(c))) return "Не дотянуться.";
            SetTies(target, 0);
            if (target != c) LewdNotice(target, VisibleName(c) + " развязывает вас.");
            return target == c ? "Вы освободились от верёвок." : "Вы развязали " + VisibleName(target) + ".";
        }

        /// <summary>The safeword's other half: every restraint taken off into the hands (or at the feet).</summary>
        void RemoveLewdGear(CrewMember c)
        {
            List<string> slots = new List<string>();
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn)
                if (kv.Value != null && AdultCatalog.IsRestraint(kv.Value.Def.type)) slots.Add(kv.Key);
            foreach (string s in slots) Unequip(c, s);
        }

        // ------------------------------------------------------------ scenes and the tick

        void EndLewdScene(int index)
        {
            LewdRequest scene = lewdScenes[index];
            lewdScenes.RemoveAt(index);
            LewdNotice(scene.From, "Сцена завершена.");
            LewdNotice(scene.To, "Сцена завершена.");
        }

        public void StopLewd(CrewMember c)
        {
            lewdRequests.RemoveAll(r => r.From == c || r.To == c);
            for (int i = lewdScenes.Count - 1; i >= 0; i--)
                if (lewdScenes[i].From == c || lewdScenes[i].To == c) EndLewdScene(i);
            SetTies(c, 0);
        }

        /// <summary>The panel's view of this person: invitations waiting for them.</summary>
        public List<LewdInvite> LewdInvitesFor(CrewMember c)
        {
            List<LewdInvite> l = new List<LewdInvite>();
            foreach (LewdRequest r in lewdRequests)
                if (r.To == c && r.Expires > Elapsed)
                    l.Add(new LewdInvite
                    {
                        Number = r.Number, From = VisibleName(r.From), SecondsLeft = r.Expires - Elapsed,
                        Action = LewdActionLabel(r.Action) + (r.Action == LewdAction.Restraint ? " (" + TieText(r.Arg) + ")" : "")
                    });
            return l;
        }

        /// <summary>"Интимная сцена с Алиса · 31 с" or null.</summary>
        public string LewdSceneText(CrewMember c)
        {
            LewdRequest s = lewdScenes.Find(r => r.From == c || r.To == c);
            if (s == null) return null;
            return LewdActionLabel(s.Action) + " с " + VisibleName(s.From == c ? s.To : s.From) + " · " + Mathf.CeilToInt(s.Expires - Elapsed) + " с";
        }

        /// <summary>ERP-enabled people near enough for the panel's partner list.</summary>
        public List<CrewMember> LewdPartnersNear(CrewMember c, float range)
        {
            List<CrewMember> l = new List<CrewMember>();
            foreach (CrewMember t in Crew)
                if (t != c && !t.Dead && LewdEnabled(t) && (t.Position - c.Position).magnitude <= range) l.Add(t);
            return l;
        }

        void LewdClimax(CrewMember c)
        {
            c.LewdArousal = 0f;
            c.LewdAfterglowUntil = Elapsed + 30f;
            LewdNotice(c, "Вы достигаете пика. Возбуждение спадает.");
            LewdRequest s = lewdScenes.Find(r => r.From == c || r.To == c);
            LewdEmote(c.Position, "<b>" + VisibleName(c) + "</b> достигает пика!", c, s != null ? (s.From == c ? s.To : s.From) : c);
            Sfx("lewd_final_" + LewdVoice(c), c.Position);   // WhiteMoon final_f / final_m
        }

        void TickLewd(float dt)
        {
            if (lewdRequests.Count > 0)
                lewdRequests.RemoveAll(r => r.Expires <= Elapsed || !LewdEnabled(r.From) || !LewdEnabled(r.To));
            foreach (CrewMember c in Crew)
            {
                if (c.LewdTies != 0 && (!LewdEnabled(c) || c.Dead)) SetTies(c, 0);   // leaving ERP or dying frees you
                if (c.LewdArousal <= 0f || c.Profile == null) continue;
                if (c.LewdArousal >= LewdArousalLimit(c) - 0.01f && c.LewdAfterglowUntil <= Elapsed && LewdEnabled(c)) { LewdClimax(c); continue; }
                c.LewdArousal = Mathf.Max(0f, c.LewdArousal - 0.2f * dt);
            }
            for (int i = lewdScenes.Count - 1; i >= 0; i--)
            {
                LewdRequest scene = lewdScenes[i];
                string still = scene.Interaction != null ? LewdReach(scene.From, scene.To) : LewdCheck(scene.From, scene.To, scene.Action, scene.Arg);
                if (scene.Expires <= Elapsed || still != null)
                {
                    EndLewdScene(i);
                    continue;
                }
                AddLewdArousal(scene.From, 2f * dt);
                AddLewdArousal(scene.To, 2f * dt);
            }
        }

        /// <summary>A click on yourself with an ERP item in the active hand (the ERP panel's "use" too): toys on yourself, protection on.</summary>
        public string UseLewdItem(CrewMember user, ItemEntity item)
        {
            if (!ReadyForLewd(user) || user.HeldItem != item) return "Действие сейчас недоступно.";
            if (LewdHandsBound(user)) return "Ваши руки связаны.";
            string type = item.Def.type;
            if (AdultCatalog.IsToy(type) || type == AdultCatalog.Feather)
            {
                if (user.LewdDeviceReadyAt > Elapsed) return "Подождите несколько секунд.";
                float amount = type == AdultCatalog.Feather ? 4f : type == AdultCatalog.Dildo || type == AdultCatalog.Fleshlight ? 20f : item.On ? 18f : 8f;
                user.LewdDeviceReadyAt = Elapsed + (type == AdultCatalog.Feather ? 2f : 4f);
                AddLewdArousal(user, amount);
                LewdToySelfFx(user, item);
                return (type == AdultCatalog.Feather ? "Вы щекочете себя пером." : "Вы используете " + item.Def.name + ".")
                    + " Возбуждение: " + LewdArousalPercent(user) + "%.";
            }
            switch (type)
            {
                case AdultCatalog.Rope:
                    return "Откройте ERP-панель (кнопка ERP у чата): связать себя или партнёра.";
                case AdultCatalog.Paddle:
                    return "Откройте ERP-панель рядом с партнёром: «Отшлёпать».";
                case AdultCatalog.Barrier:
                    if (user.LewdBarrier) return "Защита уже надета. /lewd unprotect — снять.";
                    user.LewdBarrier = true;
                    Destroy(item);
                    return "Барьерная защита надета. /lewd unprotect — снять.";
                default:
                    return "Действие сейчас недоступно.";
            }
        }

        bool TryLewdCommand(CrewMember c, string text)
        {
            if (text != "/lewd" && !text.StartsWith("/lewd ", System.StringComparison.Ordinal)) return false;
            string[] args = text.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            string response = "/lewd status | stop | off | on | accept N | decline N | untie | unprotect | do <id> <действие> · всё это есть в ERP-панели";
            if (args.Length == 2)
                switch (args[1])
                {
                    case "status":
                        response = LewdEnabled(c) ? "Возбуждение: " + LewdArousalPercent(c) + "%. Защита: " + (c.LewdBarrier ? "надета" : "снята")
                            + (c.LewdTies != 0 ? ". Связано: " + TieText(c.LewdTies) : "") + "."
                            : c.Profile.textOnlyLewd ? "Включён только текстовый отыгрыш." : "ERP выключено.";
                        break;
                    case "stop": StopLewd(c); RemoveLewdGear(c); response = "Стоп: приглашения отменены, сцена остановлена, путы и фиксаторы сняты."; break;
                    case "off": c.LewdOptOut = true; StopLewd(c); RemoveLewdGear(c); c.LewdArousal = 0f; response = "ERP выключено до конца смены или команды /lewd on."; break;
                    case "on": c.LewdOptOut = false; response = LewdEnabled(c) ? "ERP включено." : c.Profile.textOnlyLewd
                        ? "В профиле выбран только текстовый отыгрыш." : "В профиле персонажа ERP выключено."; break;
                    case "unprotect": c.LewdBarrier = false; response = "Барьерная защита снята."; break;
                    case "untie": response = LewdUntie(c, c); break;
                }
            if (args.Length == 3 && (args[1] == "accept" || args[1] == "decline") && int.TryParse(args[2], out int number))
                response = AnswerLewd(c, number, args[1] == "accept");
            if (args.Length == 3 && args[1] == "untie" && int.TryParse(args[2], out int untieId))
                response = LewdUntie(c, Crew.Find(t => t.Id == untieId));
            if (args.Length >= 3 && args[1] == "self")
                response = LewdSelf(c, args[2], args.Length >= 4 && int.TryParse(args[3], out int selfArg) ? selfArg : 0);
            if (args.Length >= 4 && args[1] == "request" && int.TryParse(args[2], out int target) && int.TryParse(args[3], out int kind))
            {
                int arg = args.Length >= 5 && int.TryParse(args[4], out int a) ? a : (kind == (int)LewdAction.Restraint ? AdultCatalog.TieBody : 0);
                response = RequestLewd(c, Crew.Find(t => t.Id == target), (LewdAction)kind, arg);
            }
            if (args.Length == 4 && args[1] == "do" && args[2] == "self")
                response = LewdDoSelf(c, args[3]);
            else if (args.Length == 4 && args[1] == "do" && int.TryParse(args[2], out int doTarget))
                response = LewdDo(c, Crew.Find(t => t.Id == doTarget), args[3]);
            if (response != null) LewdNotice(c, response);
            return true;
        }
    }
}
