using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM bot construction (simple_animal/bot/construction.dm): a bucket and a proximity sensor make a cleanbot
    /// frame, a fire extinguisher and a robotic arm a firebot frame, a security helmet and a signaler a securitron
    /// frame, a first-aid kit and an arm a medibot frame. The frame takes the remaining parts and becomes the bot.
    /// </summary>
    public partial class StationSim
    {
        const string AsmCleanbot = "/obj/item/bot_assembly/cleanbot";
        const string AsmFirebot = "/obj/item/bot_assembly/firebot";
        const string AsmFirebotHelmet = "/obj/item/bot_assembly/firebot/helmet";
        const string AsmMedbot = "/obj/item/bot_assembly/medbot";
        const string AsmMedbotScanner = "/obj/item/bot_assembly/medbot/scanner";
        const string AsmSecbot = "/obj/item/bot_assembly/secbot";
        const string AsmSecbotProx = "/obj/item/bot_assembly/secbot/prox";
        const string AsmSecbotArm = "/obj/item/bot_assembly/secbot/arm";

        public static bool IsBotAssembly(ItemDef d)
        {
            return d != null && d.type != null && d.type.StartsWith("/obj/item/bot_assembly/");
        }

        static bool IsRobotArm(string t)
        {
            return t == "/obj/item/bodypart/l_arm/robot" || (t != null && t.StartsWith("/obj/item/bodypart/r_arm/robot"));
        }

        static bool IsProxSensor(string t) { return t != null && t.StartsWith("/obj/item/assembly/prox_sensor"); }
        static bool IsSignaler(string t) { return t != null && t.StartsWith("/obj/item/assembly/signaler"); }
        static bool IsHealthAnalyzerItem(string t) { return t != null && t.StartsWith("/obj/item/healthanalyzer"); }
        static bool IsFireHelmet(string t) { return t != null && t.StartsWith("/obj/item/clothing/head/hardhat/red"); }
        static bool IsSecHelmet(string t) { return t != null && t.StartsWith("/obj/item/clothing/head/helmet/sec"); }
        static bool IsBucket(string t) { return t != null && t.StartsWith("/obj/item/reagent_containers/glass/bucket"); }
        static bool IsFirstAid(string t) { return t != null && t.StartsWith("/obj/item/storage/firstaid"); }
        static bool IsExtinguisher(string t) { return t != null && t.StartsWith("/obj/item/extinguisher"); }
        static bool IsStunBaton(string t) { return t != null && t.StartsWith("/obj/item/melee/baton"); }

        /// <summary>Item on item for the bot frames. Null when neither item is a frame and no frame recipe fits.</summary>
        public string BotAssemblyUse(CrewMember user, ItemEntity held, ItemEntity target)
        {
            if (user == null || held == null || target == null || held == target) return null;
            ItemEntity frame = IsBotAssembly(held.Def) ? held : IsBotAssembly(target.Def) ? target : null;
            if (frame != null)
            {
                ItemEntity part = frame == held ? target : held;
                return BotAssemblyStep(user, frame, part);
            }
            return BotAssemblyStart(user, held, target);
        }

        string BotAssemblyStart(CrewMember user, ItemEntity a, ItemEntity b)
        {
            string ta = a.Def.type, tb = b.Def.type;
            if (IsBucket(ta) && IsProxSensor(tb)) return BeginAssembly(a, b, AsmCleanbot);
            if (IsBucket(tb) && IsProxSensor(ta)) return BeginAssembly(b, a, AsmCleanbot);
            if (IsExtinguisher(ta) && IsRobotArm(tb)) return BeginAssembly(a, b, AsmFirebot);
            if (IsExtinguisher(tb) && IsRobotArm(ta)) return BeginAssembly(b, a, AsmFirebot);
            if (IsSecHelmet(ta) && IsSignaler(tb)) return BeginAssembly(a, b, AsmSecbot);
            if (IsSecHelmet(tb) && IsSignaler(ta)) return BeginAssembly(b, a, AsmSecbot);
            if (IsFirstAid(ta) && IsRobotArm(tb)) return BeginAssembly(a, b, AsmMedbot);
            if (IsFirstAid(tb) && IsRobotArm(ta)) return BeginAssembly(b, a, AsmMedbot);
            return null;
        }

        string BeginAssembly(ItemEntity frame, ItemEntity part, string type)
        {
            ItemDef d = Content.Item(type);
            if (d == null) return "Сборка недоступна.";
            frame.Def = d;
            frame.Amount = 1;
            frame.Chem = null;
            Destroy(part);
            Sfx("screwdriver", frame.Pos);
            return "Вы присоединяете " + part.Def.name + " к каркасу: " + d.name + ".";
        }

        string BotAssemblyStep(CrewMember user, ItemEntity frame, ItemEntity part)
        {
            string f = frame.Def.type, p = part.Def.type;
            if (f == AsmCleanbot)
                return IsRobotArm(p) ? FinishAssembly(frame, part, "cleanbot") : "К этой сборке нужна роботизированная рука.";
            if (f == AsmFirebot)
            {
                if (!IsFireHelmet(p)) return "К этой сборке нужен пожарный шлем.";
                return ReplaceAssembly(frame, part, AsmFirebotHelmet, "Вы надеваете пожарный шлем на каркас.");
            }
            if (f == AsmFirebotHelmet)
                return IsProxSensor(p) ? FinishAssembly(frame, part, "firebot") : "К этой сборке нужен датчик приближения.";
            if (f == AsmMedbot)
            {
                if (!IsHealthAnalyzerItem(p)) return "К этой сборке нужен медицинский анализатор.";
                return ReplaceAssembly(frame, part, AsmMedbotScanner, "Вы закрепляете анализатор на аптечке.");
            }
            if (f == AsmMedbotScanner)
                return IsProxSensor(p) ? FinishAssembly(frame, part, "medbot") : "К этой сборке нужен датчик приближения.";
            if (f == AsmSecbot)
            {
                if (!IsProxSensor(p)) return "К этой сборке нужен датчик приближения.";
                return ReplaceAssembly(frame, part, AsmSecbotProx, "Вы вставляете датчик приближения в шлем.");
            }
            if (f == AsmSecbotProx)
            {
                if (!IsRobotArm(p)) return "К этой сборке нужна роботизированная рука.";
                return ReplaceAssembly(frame, part, AsmSecbotArm, "Вы прикрепляете руку к шлему.");
            }
            if (f == AsmSecbotArm)
                return IsStunBaton(p) ? FinishAssembly(frame, part, "secbot") : "К этой сборке нужна дубинка-шокер.";
            return "Эта сборка уже собрана.";
        }

        string ReplaceAssembly(ItemEntity frame, ItemEntity part, string type, string message)
        {
            ItemDef d = Content.Item(type);
            if (d == null) return "Сборка недоступна.";
            frame.Def = d;
            frame.Amount = 1;
            Destroy(part);
            Sfx("screwdriver", frame.Pos);
            return message;
        }

        string FinishAssembly(ItemEntity frame, ItemEntity part, string kind)
        {
            Vector2 at = frame.Holder != null ? frame.Holder.Position : frame.Pos;
            Destroy(part);
            Destroy(frame);
            Creature bot = kind == "medbot" ? SpawnMedbot(at) : SpawnBot(kind, at, kind == "secbot" ? "security" : kind == "firebot" ? "engineering" : "service");
            Sfx("button", at);
            return bot != null ? "Сборка завершена: " + bot.Name + "." : "Сборка не удалась.";
        }
    }
}
