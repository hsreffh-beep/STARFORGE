using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Small BM structures that do something:
    ///  • curtains (watercloset.dm /obj/structure/curtain): open from the start (Initialize toggles), a hand pulls them;
    ///    closed they are dense and opaque.
    ///  • filing cabinets (paperwork/filingcabinet.dm): anything smaller than WEIGHT_CLASS_NORMAL goes in and comes out by
    ///    name; at mapload they take in the small things on their tile. The security and medical cabinets are filled with a
    ///    record sheet per crew member the first time someone opens them, the employment cabinet with a loyalty contract per
    ///    crew member (and jams for 10 s after each use).
    ///  • the keycard authentication device (security_levels/keycard_authentication.dm, ACCESS_KEYCARD_AUTH 60): one head
    ///    sends an event, every other device lights up for 2 s, and a second, different ID card swiped on another device in
    ///    that time carries it out — Red Alert, Clear Red Alert, Emergency Maintenance Access.
    /// </summary>
    public partial class StationSim
    {
        public const int AccessKeycardAuth = 60;
        public const string KcRedAlert = "Red Alert", KcClearRed = "Clear Red Alert", KcMaint = "Emergency Maintenance Access";
        public AlertLevel KeycardSecuredLevel = AlertLevel.Green;
        public bool EmergencyMaintAccess;
        readonly HashSet<CrewMember> keycardDuty = new HashSet<CrewMember>();

        public static bool IsCurtain(Machine m) { return m.Cls == "curtain"; }

        void InitSmallObjects()
        {
            foreach (Machine m in machinesByClass("curtain"))
            {
                m.Opened = true;
                if (m.ObjIndex >= 0) Map.SetDense(m.ObjIndex, false);
            }
            foreach (Machine m in machinesByClass("filing"))
            {
                // Initialize(mapload): the small things lying on the cabinet go inside
                List<ItemEntity> here = ItemsAt(m.Cell);
                if (here != null)
                    foreach (ItemEntity e in new List<ItemEntity>(here))
                        if (e.Def.wclass < 3 && !e.Def.anchored) StoreIn(m, e);
            }
        }

        // ------------------------------------------------------------ curtains

        public string ToggleCurtain(CrewMember c, Machine m)
        {
            m.Opened = !m.Opened;
            if (m.ObjIndex >= 0) Map.SetDense(m.ObjIndex, !m.Opened);
            Sfx("curtain", m.Center);
            if (ObjectsChanged != null) ObjectsChanged(m.Cell);
            return m.Opened ? "Вы отдёргиваете штору." : "Вы задёргиваете штору.";
        }

        // ------------------------------------------------------------ filing cabinets

        static bool FilingKind(Machine m, string sub) { return m.Type != null && m.Type.Contains("/filingcabinet/" + sub); }

        /// <summary>The first look inside fills the record and contract cabinets with the current crew.</summary>
        public string OpenFiling(CrewMember c, Machine m)
        {
            bool employment = FilingKind(m, "employment");
            if (employment && Elapsed < m.KcCooldown) return "Картотека заела, подождите пару секунд.";
            if (employment) m.KcCooldown = Elapsed + 10f;
            if (!m.FilingFilled && (employment || FilingKind(m, "security") || FilingKind(m, "medical")))
            {
                m.FilingFilled = true;
                foreach (CrewMember w in Crew)
                {
                    if (w.IsSilicon) continue;
                    string title, text;
                    if (employment) { title = "Подписка о корпоративной лояльности: " + w.Name; text = LoyaltyContract(w); }
                    else if (FilingKind(m, "security")) { title = "бумага — «" + w.Name + "»"; text = SecurityRecordSheet(w); }
                    else { title = "бумага — «" + w.Name + "»"; text = MedicalRecordSheet(w); }
                    ItemEntity p = NewSheet(m.Center, text, null);
                    if (p == null) continue;
                    p.Label = title;
                    StoreIn(m, p);
                }
            }
            FlashFiling(m);
            return m.Contents.Count == 0 ? m.Name + ": пусто." : null;
        }

        void FlashFiling(Machine m) { m.Opened = true; m.Timer = 0.5f; Sfx("closet_open", m.Center); }

        public string FilingPut(CrewMember c, Machine m, ItemEntity e)
        {
            if (e == null || e.Holder != c) return null;
            if (e.Def.wclass >= 3) return "«" + (e.Label ?? e.Def.name) + "» не помещается в " + m.Name + ".";
            StoreIn(m, e);
            FlashFiling(m);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы кладёте «" + (e.Label ?? e.Def.name) + "» в " + m.Name + ".";
        }

        public string FilingTake(CrewMember c, Machine m, ItemEntity e)
        {
            if (e == null || !m.Contents.Contains(e)) return null;
            if ((m.Center - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            m.Contents.Remove(e);
            e.Container = null;
            e.Pos = c.Position;
            AddToCell(e);
            if (!PickUp(c, e)) { e.Pos = m.Center + new Vector2(0f, -0.4f); }
            FlashFiling(m);
            if (ContainerChanged != null) ContainerChanged(m);
            if (ItemsChanged != null) ItemsChanged(m.Cell);
            return null;
        }

        string SecurityRecordSheet(CrewMember w)
        {
            SecurityRecord r = RecordOf(w);
            string crimes = "";
            if (r != null) foreach (CrimeEntry ce in r.Crimes) crimes += "\n  " + ce.Time + " — " + ce.Text + " (" + ce.Area + ")";
            return "ЗАПИСЬ СЛУЖБЫ БЕЗОПАСНОСТИ\nИмя: " + w.Name + "\nДолжность: " + (w.Job != null ? w.Job.name : "-")
                 + "\nПол: " + (w.Profile.female ? "женский" : "мужской") + "\nВозраст: " + w.Profile.age
                 + "\n\nСтатус: " + (r != null ? r.Status.ToString() : "None") + (r != null && r.Warrant ? " (ордер)" : "")
                 + "\nПравонарушения:" + (crimes.Length > 0 ? crimes : " нет")
                 + "\nЗаметки: " + (r != null && r.Note.Length > 0 ? r.Note : "-");
        }

        string MedicalRecordSheet(CrewMember w)
        {
            return "МЕДИЦИНСКАЯ ЗАПИСЬ\nИмя: " + w.Name + "\nДолжность: " + (w.Job != null ? w.Job.name : "-")
                 + "\nПол: " + (w.Profile.female ? "женский" : "мужской") + "\nВозраст: " + w.Profile.age
                 + "\nВид: " + w.Profile.species + "\nГруппа крови: " + w.BloodType
                 + "\n\nОсобенности: " + (w.Profile.quirks.Count > 0 ? string.Join(", ", w.Profile.quirks.ToArray()) : "нет")
                 + "\nЗаметки: -";
        }

        static string LoyaltyContract(CrewMember w)
        {
            return "ПОДПИСКА О КОРПОРАТИВНОЙ ЛОЯЛЬНОСТИ\nСектор Голубых Лун\n\nРаботодатель — Центральное командование корпораций ПАКТа, "
                 + "Работник — " + w.Name + ".\nРаботник обязуется хранить корпоративную тайну, не разглашать сведения о станции и её "
                 + "проектах и не переходить без согласования на работу в структуры вне ПАКТа.\n\nДолжность: " + (w.Job != null ? w.Job.name : "-")
                 + "\n\nПодпись: " + w.Name;
        }

        // ------------------------------------------------------------ keycard authentication

        public bool KcCanRed { get { return Alert < AlertLevel.Red && KeycardSecuredLevel < AlertLevel.Red; } }
        public bool KcCanClearRed { get { return KeycardSecuredLevel == AlertLevel.Red && Alert == AlertLevel.Red; } }

        string KcCheckCard(CrewMember c, Machine m, out ItemEntity id)
        {
            id = c != null ? c.IdCard : null;
            if (c != null && c.IsSilicon) return "Устройство требует ID-карту.";
            if (id == null && !GodMode) return "Нужна ID-карта.";
            if (!GodMode && (id.Access == null || !id.Access.Has(AccessKeycardAuth))) return "Доступ запрещён: нужен доступ к устройству авторизации (главы отделов).";
            if (!Powered(m)) return "Нет питания.";
            return null;
        }

        /// <summary>ui_act red_alert / clear_red_alert / emergency_maint: send the event to every other device.</summary>
        public string KeycardRequest(CrewMember c, Machine m, string ev)
        {
            ItemEntity id;
            string err = KcCheckCard(c, m, out id);
            if (err != null) return err;
            if (Elapsed < m.KcWaitUntil) return "Запрос уже отправлен.";
            if (m.KcSource != null && Elapsed < m.KcUntil) return "Другое устройство ждёт подтверждения — проведите карту.";
            if (ev == KcRedAlert && !KcCanRed) return "Красный код уже объявлен.";
            if (ev == KcClearRed && !KcCanClearRed) return "Нечего снимать: красный код объявлен не через устройства авторизации.";
            m.KcEvent = ev;
            m.KcTriggerer = c;
            m.KcWaitUntil = Elapsed + 2f;   // addtimer(eventSent, 20)
            foreach (Machine k in machinesByClass("keycard"))
            {
                if (k == m || !Powered(k)) continue;
                k.KcSource = m;
                k.KcFirstId = id;
                k.KcUntil = Elapsed + 2f;   // addtimer(eventTriggered, 20)
                k.Opened = true;            // auth_on
            }
            Sfx("auth", m.Center);
            return "Запрос «" + KcEventName(ev) + "» отправлен: в течение 2 секунд вторая карта должна подтвердить его на другом устройстве.";
        }

        /// <summary>ui_act auth_swipe: a second, different card confirms the lit event.</summary>
        public string KeycardSwipe(CrewMember c, Machine k)
        {
            ItemEntity id;
            string err = KcCheckCard(c, k, out id);
            if (err != null) return err;
            if (k.KcSource == null || Elapsed > k.KcUntil) return "Нет запроса для подтверждения.";
            if (id != null && id == k.KcFirstId) return "Нужна другая карта: свою же подтвердить нельзя.";
            Machine src = k.KcSource;
            string ev = src.KcEvent;
            foreach (Machine o in machinesByClass("keycard")) { o.KcSource = null; o.Opened = false; }
            Sfx("auth", k.Center);
            return KeycardTrigger(ev, src.KcTriggerer, c);
        }

        public static string KcEventName(string ev)
        {
            return ev == KcRedAlert ? "Красный код" : ev == KcClearRed ? "Снять красный код" : ev == KcMaint ? "Аварийный доступ в техтоннели" : ev;
        }

        string KeycardTrigger(string ev, CrewMember by, CrewMember confirmer)
        {
            switch (ev)
            {
                case KcRedAlert:
                    SetAlert(AlertLevel.Red, null);
                    KeycardSecuredLevel = AlertLevel.Red;
                    break;
                case KcClearRed:
                    SetAlert(AlertLevel.Blue, null);
                    KeycardSecuredLevel = AlertLevel.Green;
                    break;
                case KcMaint:
                    SetMaintEmergencyAccess(!EmergencyMaintAccess);
                    break;
                default: return null;
            }
            return "Подтверждено: " + KcEventName(ev) + " (" + (by != null ? by.Name : "?") + ", " + (confirmer != null ? confirmer.Name : "?") + ").";
        }

        /// <summary>make_maint_all_access / revoke_maint_all_access: every airlock in a maintenance area lets anyone through.</summary>
        public void SetMaintEmergencyAccess(bool on)
        {
            EmergencyMaintAccess = on;
            foreach (DoorState d in Map.Doors)
            {
                if (d.Info.kind != "airlock") continue;
                StationArea a = Map.AreaAt(d.Info.x, d.Info.y);
                if (a != null && a.path != null && a.path.StartsWith("/area/maintenance")) d.EmergencyAccess = on;
            }
            Announce(on ? "Внимание! Объявлен режим ЧС! Ограничения на доступ в тоннели и внешние шлюзы были сняты."
                        : "Внимание! Режим ЧС на станции был отменён: ограничения на доступ в тоннели технического обслуживания восстановлены.");
        }

        /// <summary>A head of staff, called on the radio, walks to the nearest other device and waits there to confirm.</summary>
        public string KeycardCallHead(CrewMember c, Machine m)
        {
            CrewMember best = null;
            Machine at = null;
            float bd = float.MaxValue;
            foreach (CrewMember h in Crew)
            {
                if (h == c || h.IsPlayer || h.Dead || !h.CanAct || h.Cuffed || h.IsSilicon) continue;
                ItemEntity id = h.IdCard;
                if (id == null || id.Access == null || !id.Access.Has(AccessKeycardAuth)) continue;
                if (h.Obj.Kind == ObjKind.Arrest || h.Obj.Kind == ObjKind.Escort || h.Obj.Kind == ObjKind.Flee) continue;
                foreach (Machine k in machinesByClass("keycard"))
                {
                    if (k == m || !Powered(k)) continue;
                    float d = (k.Center - h.Position).sqrMagnitude;
                    if (d < bd) { bd = d; best = h; at = k; }
                }
            }
            if (best == null) return "Никто из глав не может подойти к другому устройству авторизации.";
            Int2 goal = FreeCellNear(at.Cell);
            keycardDuty.Add(best);
            SetObjective(best, new Objective { Kind = ObjKind.GoTo, Goal = goal, Machine = at, FromOrder = true, OrderedBy = c, Text = "идёт к устройству авторизации" }, CrewActivity.Order);
            Color col;
            string ch = RadioSystem.ChannelOf("command", out col);
            Reply(best, ch, col, "Иду к устройству авторизации в " + AreaName(at) + ", подтвержу.", 1f);
            return best.Name + " идёт к устройству авторизации (" + AreaName(at) + ").";
        }

        Int2 FreeCellNear(Int2 cell)
        {
            if (Map.Passable(cell.x, cell.y, null)) return cell;
            for (int r = 1; r <= 2; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        if (Map.Passable(cell.x + dx, cell.y + dy, null)) return new Int2(cell.x + dx, cell.y + dy);
            return cell;
        }

        string AreaName(Machine m) { StationArea a = Map.AreaAt(m.X, m.Y); return a != null ? a.name : "?"; }

        void TickSmallObjects(float dt)
        {
            foreach (Machine m in machinesByClass("filing"))
                if (m.Opened && m.Timer > 0f) { m.Timer -= dt; if (m.Timer <= 0f) m.Opened = false; }
            foreach (Machine k in machinesByClass("keycard"))
            {
                if (k.KcSource != null && Elapsed > k.KcUntil) { k.KcSource = null; k.KcFirstId = null; k.Opened = false; }
                if (k.KcSource == null) continue;
                // a head called to this device (KeycardCallHead), waiting there, swipes their own card
                foreach (CrewMember h in Crew)
                {
                    if (h.IsPlayer || h.Dead || !h.CanAct || h.IsSilicon || (h.Position - k.Center).magnitude > 1.6f) continue;
                    if (h.Obj.Machine != k && !(h.Obj.Kind == ObjKind.Wait && h.Obj.FromOrder && keycardDuty.Contains(h))) continue;
                    ItemEntity id = h.IdCard;
                    if (id == null || id == k.KcFirstId || id.Access == null || !id.Access.Has(AccessKeycardAuth)) continue;
                    string r = KeycardSwipe(h, k);
                    if (r != null && r.StartsWith("Подтверждено")) { Notice(r); keycardDuty.Remove(h); }
                    break;
                }
            }
        }
    }
}
