using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum ShuttleState { Idle, Called, Docked, Left }

    public class CommsEntry
    {
        public string Time;
        public string From;
        public string Text;
        public bool Incoming;
    }

    /// <summary>
    /// Communications console (BM /obj/machinery/computer/communications): alert level, station announcements,
    /// the emergency shuttle (call, recall, docking and departure) and messages to Central Command with replies.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<CommsEntry> CommsLog = new List<CommsEntry>();
        public ShuttleState Shuttle = ShuttleState.Idle;
        public float ShuttleTimer;
        public float AnnounceCooldown;
        float centcomReplyTimer;
        string centcomPending;

        public const float ShuttleCallTime = 600f, ShuttleDockTime = 180f;

        static readonly string[] CentcomReplies =
        {
            "Запрос получен. Действуйте по стандартным процедурам NanoTrasen.",
            "ЦентКом подтверждает получение. Дополнительные ресурсы не выделяются.",
            "Принято. Ожидайте инструкций, сохраняйте спокойствие экипажа.",
            "Ваше сообщение передано в отдел по работе со станциями. Хорошей смены.",
            "Отказано. Решайте вопрос силами командования станции.",
        };

        static bool IsCommand(CrewMember c) { return c != null && (c.Access.Has(19) || (c.Job != null && c.Job.head)); }

        void CommsNote(string from, string text, bool incoming)
        {
            CommsLog.Add(new CommsEntry { Time = TimeText, From = from, Text = text, Incoming = incoming });
            if (CommsLog.Count > 60) CommsLog.RemoveAt(0);
        }

        public string StationAnnouncement(CrewMember c, string text)
        {
            if (!IsCommand(c)) return "Нужен доступ глав отделов.";
            if (AnnounceCooldown > 0f) return "Передатчик перезаряжается: " + Mathf.CeilToInt(AnnounceCooldown) + " с.";
            text = text.Trim();
            if (text.Length == 0) return "Пустое объявление.";
            Announce(c.Name + " (" + c.JobName + "): " + text);
            CommsNote(c.Name, text, false);
            AnnounceCooldown = 30f;
            return null;
        }

        public string CallShuttle(CrewMember c, string reason)
        {
            if (!IsCommand(c)) return "Нужен доступ глав отделов.";
            if (Shuttle != ShuttleState.Idle) return "Шаттл уже в пути или на станции.";
            reason = string.IsNullOrEmpty(reason) ? "без указания причины" : reason.Trim();
            Shuttle = ShuttleState.Called;
            ShuttleTimer = Alert == AlertLevel.Red ? ShuttleCallTime * 0.5f : ShuttleCallTime;
            Announce("Вызван эвакуационный шаттл. Прибытие через " + Mathf.CeilToInt(ShuttleTimer / 60f) + " мин. Причина: " + reason + ".");
            CommsNote(c.Name, "Вызов шаттла: " + reason, false);
            return null;
        }

        public string RecallShuttle(CrewMember c)
        {
            if (!IsCommand(c)) return "Нужен доступ глав отделов.";
            if (Shuttle != ShuttleState.Called) return "Отзывать нечего.";
            if (ShuttleTimer < 60f) return "Слишком поздно: шаттл уже заходит на стыковку.";
            Shuttle = ShuttleState.Idle;
            Announce("Эвакуационный шаттл отозван.");
            CommsNote(c.Name, "Шаттл отозван", false);
            return null;
        }

        public string MessageCentcom(CrewMember c, string text)
        {
            if (!IsCommand(c)) return "Нужен доступ глав отделов.";
            if (centcomPending != null) return "Ожидается ответ на предыдущее сообщение.";
            text = text.Trim();
            if (text.Length == 0) return "Пустое сообщение.";
            CommsNote(c.Name, "→ ЦентКом: " + text, false);
            centcomPending = text;
            centcomReplyTimer = 25f + Random01 * 35f;
            return null;
        }

        void TickComms(float dt)
        {
            if (AnnounceCooldown > 0f) AnnounceCooldown -= dt;
            if (centcomPending != null)
            {
                centcomReplyTimer -= dt;
                if (centcomReplyTimer <= 0f)
                {
                    string reply = CentcomReplies[rng.Next(CentcomReplies.Length)];
                    CommsNote("Центральное командование", reply, true);
                    Announce("Входящее сообщение ЦентКома для командования — см. консоль связи.");
                    centcomPending = null;
                }
            }
            if (Shuttle == ShuttleState.Called || Shuttle == ShuttleState.Docked)
            {
                ShuttleTimer -= dt;
                if (ShuttleTimer > 0f) return;
                if (Shuttle == ShuttleState.Called)
                {
                    Shuttle = ShuttleState.Docked;
                    ShuttleTimer = ShuttleDockTime;
                    Announce("Эвакуационный шаттл пристыковался к станции. Отбытие через 3 минуты.");
                }
                else
                {
                    Shuttle = ShuttleState.Left;
                    EvacuationDeparts();   // the shuttle and the escape pods undock with everyone aboard (StationSim.Shuttles)
                    Announce("Эвакуационный шаттл отбыл к ЦентКому. Спасательные капсулы стартовали. Смена окончена.");
                }
            }
        }
    }
}
