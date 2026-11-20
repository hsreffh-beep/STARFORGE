using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM cyborg model (robot_modules.dm): its name, the department its work belongs to, the body sprite.</summary>
    public class BorgModel
    {
        public string Id, Name, Dept, Body, Desc;
    }

    /// <summary>
    /// Cyborg models and upgrades after BM silicon/robot (robot_modules.dm, robot_upgrades.dm) and the robotics console
    /// (computer/robotics.dm):
    ///   - Models: Standard, Engineering, Medical, Security, Peacekeeper, Service, Miner, Janitor, Clown. The model sets the
    ///     body and the department whose tasks the cyborg takes (engineering repairs, medical patients, janitor messes...).
    ///     A cyborg built by hand asks its builder for the model; a bot roboticist picks the one the station lacks most.
    ///   - Upgrades, put in with a click on the cyborg: restart (revives a cyborg that was shut down by damage, once its
    ///     integrity is mended), VTEC (moves faster), self-repair (mends 1 % every 2 s while the charge holds), rename,
    ///     transform/clown (the clown model), lavaproof tracks (miners). Each goes in once and the board is spent.
    ///   - The robotics console lists every cyborg with model, charge, wear and place and can lock one down (it stops
    ///     where it is) or release it; lockdown needs robotics or research director access.
    /// </summary>
    public partial class StationSim
    {
        public static readonly BorgModel[] BorgModels =
        {
            new BorgModel { Id = "standard", Name = "Стандартный", Dept = "robotics", Body = "cyborg_standard", Desc = "Помогает везде понемногу." },
            new BorgModel { Id = "engineering", Name = "Инженерный", Dept = "engineering", Body = "cyborg_engineering", Desc = "Чинит машины, проводку, трубы и пробоины." },
            new BorgModel { Id = "medical", Name = "Медицинский", Dept = "medical", Body = "cyborg_medical", Desc = "Лечит раненых и носит их в медотсек." },
            new BorgModel { Id = "security", Name = "Охранный", Dept = "security", Body = "cyborg_security", Desc = "Патрулирует и помогает СБ." },
            new BorgModel { Id = "peacekeeper", Name = "Миротворец", Dept = "security", Body = "cyborg_peacekeeper", Desc = "Успокаивает ссоры без оружия." },
            new BorgModel { Id = "service", Name = "Сервисный", Dept = "service", Body = "cyborg_service", Desc = "Бар, кухня и гидропоника." },
            new BorgModel { Id = "miner", Name = "Шахтёрский", Dept = "supply", Body = "cyborg_miner", Desc = "Копает руду и возит её на станцию." },
            new BorgModel { Id = "janitor", Name = "Уборщик", Dept = "service", Body = "cyborg_janitor", Desc = "Убирает грязь, кровь и мусор." },
            new BorgModel { Id = "clown", Name = "Клоун", Dept = "service", Body = "cyborg_clown", Desc = "Хонк." },
        };

        public static BorgModel BorgModelById(string id)
        {
            foreach (BorgModel b in BorgModels) if (b.Id == id) return b;
            return BorgModels[0];
        }

        /// <summary>The model a bot roboticist builds: the department the cyborgs serve least, engineering and medical first.</summary>
        public string BorgModelNeeded()
        {
            string[] order = { "engineering", "medical", "janitor", "miner", "service", "security", "standard" };
            string best = order[0];
            int bestCount = int.MaxValue;
            foreach (string id in order)
            {
                int n = Crew.FindAll(c => c.IsSilicon && !c.Dead && c.BorgModel == id).Count;
                if (n < bestCount) { bestCount = n; best = id; }
            }
            return best;
        }

        /// <summary>Puts a model on a cyborg: body, department, the radio line (BM transform_to).</summary>
        public string SetBorgModel(CrewMember borg, string id)
        {
            if (borg == null || !borg.IsSilicon) return "Это не киборг.";
            BorgModel m = BorgModelById(id);
            borg.BorgModel = m.Id;
            borg.BodySprite = m.Body;
            if (borg.Job != null) { borg.Job.department = m.Dept; borg.Job.name = "Киборг (" + m.Name.ToLower() + ")"; }
            if (borg.Obj != null && borg.Obj.Task != null) borg.Obj = new Objective();
            Sfx("liveagain", borg.Position);
            Transmit(borg, "Наука", CrewCatalog.Department("science").Color, "Юнит " + borg.Name + ": модель «" + m.Name + "» установлена.");
            return borg.Name + ": модель «" + m.Name + "».";
        }

        public static bool IsBorgUpgrade(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/borg/upgrade/") && !d.type.Contains("/modkit"); }

        /// <summary>BM borg/upgrade action(): what each board does once it is in.</summary>
        public string ApplyBorgUpgrade(CrewMember user, CrewMember borg, ItemEntity up)
        {
            if (borg == null || !borg.IsSilicon || up == null || !IsBorgUpgrade(up.Def)) return null;
            string t = up.Def.type;
            string key = t.Substring("/obj/item/borg/upgrade/".Length);
            if (key.StartsWith("restart"))
            {
                if (!borg.Dead) return borg.Name + " и так работает.";
                if (borg.Integrity < 20f) return "Сначала почините корпус: износ слишком велик.";
                borg.Dead = false;
                borg.Brute = 0f; borg.Burn = 0f;
                borg.Charge = Mathf.Max(borg.Charge, 10f);
                Sfx("liveagain", borg.Position);
            }
            else if (key.StartsWith("vtec"))
            {
                if (borg.BorgVtec) return "VTEC уже установлен.";
                borg.BorgVtec = true;
            }
            else if (key.StartsWith("selfrepair"))
            {
                if (borg.BorgSelfRepair) return "Самопочинка уже установлена.";
                borg.BorgSelfRepair = true;
            }
            else if (key.StartsWith("rename"))
            {
                string[] names = { "Вектор", "Опора", "Искра", "Каштан", "Пиксель", "Штиль", "Гайка", "Сокол" };
                borg.Profile.name = names[rng.Next(names.Length)] + "-" + rng.Next(10, 99);
            }
            else if (key.StartsWith("transform/clown")) SetBorgModel(borg, "clown");
            else if (key.StartsWith("lavaproof"))
            {
                if (borg.BorgModel != "miner") return "Гусеницы подходят только шахтёрскому киборгу.";
                borg.BorgLavaproof = true;
            }
            else return "Этот модуль " + borg.Name + " пока не принимает.";
            if (user != null) Unhold(user, up);
            Destroy(up);
            Sfx("ratchet", borg.Position);
            return "Модуль установлен в " + borg.Name + ": " + up.Def.name + ".";
        }

        /// <summary>The robotics console's lockdown (BM ui_act "stopbot"/"killbot" without the kill): robotics or RD access.</summary>
        public string LockdownBorg(CrewMember user, CrewMember borg)
        {
            if (borg == null || !borg.IsSilicon) return null;
            if (user != null && !(user.Access.Has(29) || user.Access.Has(30))) return "Нужен доступ робототехники или директора исследований.";
            borg.BorgLockdown = !borg.BorgLockdown;
            if (borg.BorgLockdown) { borg.Obj = new Objective(); borg.Velocity = Vector2.zero; borg.Travelling = false; }
            Transmit(borg, "Наука", CrewCatalog.Department("science").Color, borg.BorgLockdown ? "Юнит " + borg.Name + ": получен сигнал блокировки. Стою." : "Юнит " + borg.Name + ": блокировка снята.");
            return borg.Name + (borg.BorgLockdown ? " заблокирован." : " разблокирован.");
        }

        /// <summary>Per tick: self-repair mends 1 % every 2 s at a little charge (selfrepair.dm, repair_amount and powercost).</summary>
        void TickBorgUpgrades(CrewMember c, float dt)
        {
            if (!c.BorgSelfRepair || c.Dead || c.Integrity >= 100f || c.Charge < 10f) return;
            c.Integrity = Mathf.Min(100f, c.Integrity + dt * 0.5f);
            c.Charge = Mathf.Max(0f, c.Charge - dt * 0.05f);
        }
    }
}
