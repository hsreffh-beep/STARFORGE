using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The delamination suppression system (WhiteMoon modular_skyrat/modules/delam_emergency_stop, "Delam SCRAM"): a
    /// one-shot emergency stop for the supermatter, good for the first 30 minutes of a shift. Armed and then confirmed from
    /// the engine console (or fired by itself when the countdown runs out early in the shift), it sounds the alarm, cuts
    /// the emitters, and 4 s later floods the chamber with a deep-cold buffer (here nitrogen at 40 K standing in for the
    /// 7000 mol of freon), drains the crystal's internal energy and stops the countdown. The crystal is left "partially
    /// delaminated": it heats faster and blows bigger next time. After the 30 minutes the buffer has expired: sad beeps.
    /// </summary>
    public partial class StationSim
    {
        public const float ScramWindow = 1800f;
        public bool ScramUsed, ScramScarred;
        public float ScramArmedUntil = -1f;
        float scramFireAt = -1f;

        public bool ScramAvailable { get { return !ScramUsed && Elapsed < ScramWindow; } }

        /// <summary>The button: the first press arms it (10 s), the second fires it.</summary>
        public string ScramPress(CrewMember who)
        {
            if (ScramUsed) return "Система подавления уже израсходована.";
            if (Elapsed >= ScramWindow)
            {
                Sfx("buzzsigh", who != null ? who.Position : Vector2.zero);
                SmRadio("Сбой системы подавления расслоения: внутренний газовый буфер просрочен (более 30 минут смены).", true);
                return "Печальная серия гудков: буфер просрочен.";
            }
            if (Elapsed > ScramArmedUntil) { ScramArmedUntil = Elapsed + 10f; Sfx("terminal_alert", who != null ? who.Position : Vector2.zero); return "Система подавления взведена. Нажмите ещё раз в течение 10 секунд."; }
            ScramFire("нажата кнопка");
            return "Система подавления расслоения запущена!";
        }

        void ScramFire(string reason)
        {
            Machine sm = Supermatter;
            if (sm == null || ScramUsed) return;
            ScramUsed = true;
            ScramArmedUntil = -1f;
            scramFireAt = Elapsed + 4f;
            SmRadio("Запущена система подавления расслоения суперматерии! (" + reason + ")", true);
            Announce("Внимание: сработала система подавления расслоения кристалла суперматерии. Ожидаются перебои с питанием.");
            Sfx("alarm", sm.Center);
            SetEmitters(false, null);   // emergency_stop: every emitter in the engine shuts down
        }

        void TickScram(float dt)
        {
            if (scramFireAt < 0f || Elapsed < scramFireAt) return;
            scramFireAt = -1f;
            Machine sm = Supermatter;
            if (sm == null) return;
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                    if (Map.InBounds(sm.X + dx, sm.Y + dy)) Atmos.AddMoles(Map.Index(sm.X + dx, sm.Y + dy), AtmosGrid.GN2, 280f, 40f);
            SmPower = 0f;
            SmMatterPower = 0f;
            SmCountdown = -1f;
            SmDamage = Mathf.Min(SmDamage, SmEmergencyPoint * 0.85f);
            ScramScarred = true;
            sm.Name = "частично расслоившийся кристалл суперматерии";
            Sfx("explosionfar", sm.Center);
            SmRadio("Подавление завершено. Кристалл стабилизирован, но повреждён: он греется быстрее, чем раньше.", true);
        }
    }
}
