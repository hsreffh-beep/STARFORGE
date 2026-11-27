using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public partial class StationSim
    {
        public enum LewdAction { Kiss, Caress, Intimacy, Restraint, NegotiatedScene }

        sealed class LewdRequest
        {
            public CrewMember From, To;
            public LewdAction Action;
            public int Number;
            public float Expires;
        }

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

        bool CanShareLewdAction(CrewMember a, CrewMember b, LewdAction action)
        {
            if (a == b || !ReadyForLewd(a) || !ReadyForLewd(b) || !CanSee(a.Position, b.Position, 1.4f)) return false;
            Int2 at = a.Cell, bt = b.Cell;
            if (Map.EdgeBlocked(at.x, at.y, bt.x, bt.y)) return false;
            DoorState doorA = Map.DoorAt(at.x, at.y), doorB = Map.DoorAt(bt.x, bt.y);
            if ((doorA != null && !doorA.Open) || (doorB != null && !doorB.Open)) return false;
            if (action == LewdAction.Intimacy && (a.Profile.requireLewdBarrier || b.Profile.requireLewdBarrier)
                && !a.LewdBarrier && !b.LewdBarrier) return false;
            if (action == LewdAction.Restraint)
                return PermitsLewd(a.Profile.restraintPreference) && PermitsLewd(b.Profile.restraintPreference);
            if (action == LewdAction.NegotiatedScene)
                return PermitsLewd(a.Profile.nonConPreference) && PermitsLewd(b.Profile.nonConPreference);
            return true;
        }

        public static string LewdActionLabel(LewdAction action)
        {
            switch (action)
            {
                case LewdAction.Kiss: return "Поцелуй";
                case LewdAction.Caress: return "Ласка";
                case LewdAction.Intimacy: return "Интимная сцена";
                case LewdAction.Restraint: return "Мягкие путы";
                case LewdAction.NegotiatedScene: return "Оговорённая сцена Non-con";
                default: return "";
            }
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

        public string RequestLewd(CrewMember from, CrewMember to, LewdAction action)
        {
            if (string.IsNullOrEmpty(LewdActionLabel(action)) || !CanShareLewdAction(from, to, action))
                return "Действие сейчас недоступно.";
            if (action == LewdAction.Restraint && (from.HeldItem == null || from.HeldItem.Def.type != AdultCatalog.Rope))
                return "Возьмите мягкие путы в активную руку.";
            if (lastLewdRequest.TryGetValue(from, out float previous) && Elapsed - previous < 3f)
                return "Перед следующим приглашением подождите три секунды.";
            if (lewdRequests.Exists(r => r.Expires > Elapsed && (r.From == from || r.To == to)))
                return "Приглашение уже ожидает ответа.";
            if (lewdScenes.Exists(r => r.From == from || r.To == from || r.From == to || r.To == to))
                return "Сначала завершите текущую сцену.";
            var request = new LewdRequest { From = from, To = to, Action = action, Number = ++nextLewdRequest, Expires = Elapsed + 30f };
            lastLewdRequest[from] = Elapsed;
            lewdRequests.Add(request);
            if ((action == LewdAction.Kiss || action == LewdAction.Caress)
                && from.Profile.erpPreference == LewdPreference.Yes && to.Profile.erpPreference == LewdPreference.Yes)
            {
                string result = AnswerLewd(to, request.Number, true);
                LewdNotice(to, result);
                return result;
            }
            LewdNotice(to, VisibleName(from) + " предлагает: " + LewdActionLabel(action) + ". /lewd accept " + request.Number + " или /lewd decline " + request.Number + ".");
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
            if (!CanShareLewdAction(from, to, action)
                || (action == LewdAction.Restraint && (from.HeldItem == null || from.HeldItem.Def.type != AdultCatalog.Rope)))
                return "Действие больше недоступно.";
            if (lewdScenes.Exists(r => r.From == from || r.To == from || r.From == to || r.To == to))
                return "Сначала завершите текущую сцену.";
            if (action == LewdAction.Restraint || action == LewdAction.Intimacy || action == LewdAction.NegotiatedScene)
            {
                request.Expires = Elapsed + (action == LewdAction.Restraint ? 20f : 12f);
                lewdScenes.Add(request);
                if (action == LewdAction.Restraint) to.LewdBound = true;
                LewdNotice(from, "Сцена началась. /lewd stop — завершить.");
                return "Сцена началась. /lewd stop — завершить.";
            }
            float increase = action == LewdAction.Kiss ? 8f : 15f;
            AddLewdArousal(from, increase);
            AddLewdArousal(to, increase);
            LewdNotice(from, LewdActionLabel(action) + " — подтверждено.");
            return LewdActionLabel(action) + " — подтверждено.";
        }

        void EndLewdScene(int index)
        {
            LewdRequest scene = lewdScenes[index];
            lewdScenes.RemoveAt(index);
            if (scene.Action == LewdAction.Restraint) scene.To.LewdBound = false;
            LewdNotice(scene.From, "Сцена завершена.");
            LewdNotice(scene.To, "Сцена завершена.");
        }

        public void StopLewd(CrewMember c)
        {
            lewdRequests.RemoveAll(r => r.From == c || r.To == c);
            for (int i = lewdScenes.Count - 1; i >= 0; i--)
                if (lewdScenes[i].From == c || lewdScenes[i].To == c) EndLewdScene(i);
            c.LewdBound = false;
        }

        void TickLewd(float dt)
        {
            if (lewdRequests.Count > 0)
                lewdRequests.RemoveAll(r => r.Expires <= Elapsed || !LewdEnabled(r.From) || !LewdEnabled(r.To));
            foreach (CrewMember c in Crew)
                if (c.LewdArousal > 0f) c.LewdArousal = Mathf.Max(0f, c.LewdArousal - 0.2f * dt);
            for (int i = lewdScenes.Count - 1; i >= 0; i--)
            {
                LewdRequest scene = lewdScenes[i];
                if (scene.Expires <= Elapsed || !CanShareLewdAction(scene.From, scene.To, scene.Action))
                {
                    EndLewdScene(i);
                    continue;
                }
                if (scene.Action == LewdAction.Restraint) continue;
                AddLewdArousal(scene.From, 2f * dt);
                AddLewdArousal(scene.To, 2f * dt);
            }
        }

        public string UseLewdItem(CrewMember user, ItemEntity item)
        {
            if (!ReadyForLewd(user) || user.HeldItem != item) return "Действие сейчас недоступно.";
            switch (item.Def.type)
            {
                case AdultCatalog.Wand:
                    if (user.LewdDeviceReadyAt > Elapsed) return "Устройству нужно несколько секунд.";
                    user.LewdDeviceReadyAt = Elapsed + 4f;
                    AddLewdArousal(user, 15f);
                    return "Вибратор использован. Возбуждение: " + LewdArousalPercent(user) + "%.";
                case AdultCatalog.Rope:
                    return "Откройте меню другого игрока и предложите действие «Мягкие путы».";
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
            string response = "/lewd status | stop | off | on | accept N | decline N | unprotect";
            if (args.Length == 2)
                switch (args[1])
                {
                    case "status": response = LewdEnabled(c) ? "Возбуждение: " + LewdArousalPercent(c) + "%. Защита: " + (c.LewdBarrier ? "надета." : "снята.") : c.Profile.textOnlyLewd ? "Включён только текстовый отыгрыш." : "ERP выключено."; break;
                    case "stop": StopLewd(c); response = "Приглашения отменены. Текущая сцена остановлена."; break;
                    case "off": c.LewdOptOut = true; StopLewd(c); c.LewdArousal = 0f; response = "ERP выключено до конца смены или команды /lewd on."; break;
                    case "on": c.LewdOptOut = false; response = LewdEnabled(c) ? "ERP включено." : c.Profile.textOnlyLewd
                        ? "В профиле выбран только текстовый отыгрыш." : "В профиле персонажа ERP выключено."; break;
                    case "unprotect": c.LewdBarrier = false; response = "Барьерная защита снята."; break;
                }
            if (args.Length == 3 && (args[1] == "accept" || args[1] == "decline") && int.TryParse(args[2], out int number))
                response = AnswerLewd(c, number, args[1] == "accept");
            if (args.Length == 4 && args[1] == "request" && int.TryParse(args[2], out int target) && int.TryParse(args[3], out int kind))
                response = RequestLewd(c, Crew.Find(t => t.Id == target), (LewdAction)kind);
            LewdNotice(c, response);
            return true;
        }
    }
}
