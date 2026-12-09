using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One WhiteMoon / S.P.L.U.R.T. interaction (modular_zzplurt/code/modules/lewd/interaction_menu/interactions/lewd/*.dm,
    /// converted by Tools/wm_interactions.py into Resources/Data/lewd_interactions.json). Parts: "penis" must be bare,
    /// "breasts?" may be covered. Requires: "user:hand", "target:mouth", "user:topless"… Texts keep %TARGET%, %USER%, %FEET%.</summary>
    [System.Serializable]
    public class LewdInteractionDef
    {
        public string id, name, name_ru, description, description_ru, category, usage;
        public string[] userParts, targetParts, requires, messages, messages_ru, userMessages, userMessages_ru, targetMessages, targetMessages_ru, sounds;
        public int userPleasure, targetPleasure, userArousal, targetArousal, userPain, targetPain;

        public string Label { get { return string.IsNullOrEmpty(name_ru) ? name : name_ru; } }
        public string Hint { get { return string.IsNullOrEmpty(description_ru) ? description : description_ru; } }
    }

    [System.Serializable]
    class LewdInteractionFile { public LewdInteractionDef[] interactions; }

    /// <summary>
    /// ERP interactions by body parts (WhiteMoon's interaction menu): what each person has and has bare decides what is
    /// possible; the first act with someone invites them to a scene, inside the scene acts run at once. Each act posts its
    /// pink line to the ERP players who see it, plays its sound to them only, moves the actor toward the partner.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] LewdCategories = { "Ласки", "Руками", "Ртом", "Грудь", "Секс", "Живот", "Подмышки", "Ступни", "Разное" };
        public static readonly string[] LewdParts = { "penis", "testicles", "vagina", "breasts", "belly", "butt", "anus" };
        static readonly Color LewdPink = new Color(1f, 0.52f, 0.78f);

        static LewdInteractionDef[] lewdBank;
        readonly Dictionary<CrewMember, float> lewdActReady = new Dictionary<CrewMember, float>();

        /// <summary>All interactions from Resources/Data/lewd_interactions.json (empty if the file is missing).</summary>
        public static LewdInteractionDef[] LewdInteractions
        {
            get
            {
                if (lewdBank != null) return lewdBank;
                lewdBank = new LewdInteractionDef[0];
                TextAsset t = Resources.Load<TextAsset>("Data/lewd_interactions");
                if (t == null) return lewdBank;
                LewdInteractionFile f = JsonUtility.FromJson<LewdInteractionFile>(t.text);
                if (f != null && f.interactions != null) lewdBank = f.interactions;
                return lewdBank;
            }
        }

        public static LewdInteractionDef LewdInteraction(string id)
        {
            foreach (LewdInteractionDef d in LewdInteractions) if (d.id == id) return d;
            return null;
        }

        static string[] LewdArr(string[] a) { return a ?? new string[0]; }

        public static string LewdPartName(string part)
        {
            switch (part)
            {
                case "penis": return "Член";
                case "testicles": return "Яички";
                case "vagina": return "Вагина";
                case "breasts": return "Грудь";
                case "belly": return "Живот";
                case "butt": return "Попа";
                case "anus": return "Анус";
                default: return part;
            }
        }

        /// <summary>Does this body have the part (the character profile's anatomy)?</summary>
        public static bool LewdHas(CrewMember c, string part)
        {
            if (c == null || c.Profile == null || c.IsSilicon) return false;
            CharacterProfile p = c.Profile;
            switch (part)
            {
                case "penis": return p.genitalStyle == 1 || p.genitalStyle == 3;
                case "testicles": return (p.genitalStyle == 1 || p.genitalStyle == 3) && p.testicles;
                case "vagina": return p.genitalStyle == 2 || p.genitalStyle == 3;
                case "breasts": return p.chestSize > 0;
                case "belly": case "butt": case "anus": return true;
                default: return false;
            }
        }

        /// <summary>Clothes over the body: a jumpsuit or an outer suit (restraint gear aside, the straitjacket covers).</summary>
        static bool LewdClothed(CrewMember c)
        {
            foreach (string slot in new[] { "uniform", "suit" })
                if (c.Worn.TryGetValue(slot, out ItemEntity it) && it != null
                    && (!AdultCatalog.IsRestraint(it.Def.type) || it.Def.type == AdultCatalog.Straitjacket)) return true;
            return false;
        }

        /// <summary>Is the part under clothes now? (Underwear is drawn by the profile and does not count.)</summary>
        public static bool LewdCovered(CrewMember c, string part) { return c != null && LewdClothed(c); }

        static bool LewdMouthFree(CrewMember c) { return !(c.Worn.TryGetValue("mask", out ItemEntity m) && m != null); }

        /// <summary>Null if the two can do something together now: both in ERP, able, close, nothing between them.</summary>
        string LewdReach(CrewMember from, CrewMember to)
        {
            if (from == null || to == null || from == to) return "Выберите партнёра.";
            if (!LewdEnabled(from)) return "ERP выключено в вашем профиле.";
            if (!LewdEnabled(to)) return "Партнёр не участвует в ERP.";
            if (!ReadyForLewd(from)) return "Вы сейчас не можете действовать.";
            if (!ReadyForLewd(to)) return "Партнёр сейчас не может участвовать.";
            if (!CanSee(from.Position, to.Position, 1.4f)) return "Подойдите ближе.";
            Int2 at = from.Cell, bt = to.Cell;
            if (Map.EdgeBlocked(at.x, at.y, bt.x, bt.y)) return "Между вами преграда.";
            DoorState doorA = Map.DoorAt(at.x, at.y), doorB = Map.DoorAt(bt.x, bt.y);
            if ((doorA != null && !doorA.Open) || (doorB != null && !doorB.Open)) return "Между вами дверь.";
            return null;
        }

        static string LewdPartsCheck(CrewMember c, string[] parts, bool you)
        {
            foreach (string raw in LewdArr(parts))
            {
                bool any = raw.EndsWith("?");
                string part = any ? raw.Substring(0, raw.Length - 1) : raw;
                string n = LewdPartName(part).ToLowerInvariant();
                if (!LewdHas(c, part)) return (you ? "У вас нет: " : "У партнёра нет: ") + n + ".";
                if (!any && LewdCovered(c, part)) return (you ? "Сначала разденьтесь: " : "У партнёра под одеждой: ") + n + ".";
            }
            return null;
        }

        static string LewdRequireCheck(CrewMember user, CrewMember target, string[] requires)
        {
            foreach (string r in LewdArr(requires))
            {
                bool you = r.StartsWith("user:");
                CrewMember c = you ? user : target;
                switch (r.Substring(r.IndexOf(':') + 1))
                {
                    case "hand": if (LewdHandsBound(c)) return you ? "Ваши руки связаны." : "Руки партнёра связаны."; break;
                    case "mouth": if (!LewdMouthFree(c)) return you ? "Ваш рот закрыт (маска или кляп)." : "Рот партнёра закрыт (маска или кляп)."; break;
                    case "topless": case "bottomless": if (LewdClothed(c)) return you ? "Сначала разденьтесь." : "Партнёр одет."; break;
                }
            }
            return null;
        }

        static bool LewdIn(string[] a, string v) { return System.Array.IndexOf(LewdArr(a), v) >= 0; }

        /// <summary>Null if <paramref name="user"/> may do this with <paramref name="target"/> now, otherwise why not
        /// (the ERP panel greys its buttons with the answer).</summary>
        public string LewdInteractionCheck(CrewMember user, CrewMember target, LewdInteractionDef d)
        {
            if (d == null) return "Неизвестное действие.";
            if (d.usage == "self") return user == target || target == null ? LewdSelfInteractionCheck(user, d) : "Это действие — на себе.";
            string why = LewdReach(user, target)
                ?? LewdPartsCheck(user, d.userParts, true) ?? LewdPartsCheck(target, d.targetParts, false)
                ?? LewdRequireCheck(user, target, d.requires);
            if (why != null) return why;
            bool penetrative = (LewdIn(d.userParts, "penis") && (LewdIn(d.targetParts, "vagina") || LewdIn(d.targetParts, "anus")))
                || (LewdIn(d.targetParts, "penis") && (LewdIn(d.userParts, "vagina") || LewdIn(d.userParts, "anus")));
            if (penetrative && (user.Profile.requireLewdBarrier || target.Profile.requireLewdBarrier) && !user.LewdBarrier && !target.LewdBarrier)
                return "Кто-то из вас требует защиту: наденьте презерватив.";
            return null;
        }

        /// <summary>Null if <paramref name="c"/> may do this self interaction (WhiteMoon lewd/self: jack off, finger, grope…) now.</summary>
        public string LewdSelfInteractionCheck(CrewMember c, LewdInteractionDef d)
        {
            if (d == null) return "Неизвестное действие.";
            if (d.usage != "self") return "Нужен партнёр.";
            if (!LewdEnabled(c)) return "ERP выключено в вашем профиле.";
            if (!ReadyForLewd(c)) return "Вы сейчас не можете действовать.";
            return LewdPartsCheck(c, d.userParts, true) ?? LewdRequireCheck(c, c, d.requires);
        }

        /// <summary>A self interaction: no consent needed, the pink line to the ERP players who see you.</summary>
        public string LewdDoSelf(CrewMember c, string id)
        {
            LewdInteractionDef d = LewdInteraction(id);
            string why = LewdSelfInteractionCheck(c, d);
            if (why != null) return why;
            if (lewdActReady.TryGetValue(c, out float ready) && ready > Elapsed) return null;
            lewdActReady[c] = Elapsed + 1.2f;
            string msg = LewdPick(rng, d.messages_ru, d.messages);
            if (msg != null) LewdEmote(c.Position, LewdLine(msg, c, c, d), c);
            string um = LewdPick(rng, d.userMessages_ru, d.userMessages);
            if (um != null) LewdPinkTo(c, "<i>" + LewdFill(um, c, c, d) + "</i>");
            string[] snd = LewdArr(d.sounds);
            if (snd.Length > 0) Sfx(snd[rng.Next(snd.Length)], c.Position);
            AddLewdArousal(c, (d.userArousal + d.userPleasure) * 0.8f);
            if (d.userPleasure > 0 && rng.NextDouble() < 0.3) Sfx("lewd_moan_" + LewdVoice(c), c.Position);
            return null;
        }

        LewdRequest LewdSceneBetween(CrewMember a, CrewMember b)
        {
            return lewdScenes.Find(r => (r.From == a && r.To == b) || (r.From == b && r.To == a));
        }

        /// <summary>"/lewd do": the act at once inside a scene with this partner (or with both at ERP = Yes), otherwise an
        /// invitation; accepting it starts the scene with this act. Null: nothing to report.</summary>
        public string LewdDo(CrewMember user, CrewMember target, string id)
        {
            LewdInteractionDef d = LewdInteraction(id);
            if (d != null && d.usage == "self" && (target == null || target == user)) return LewdDoSelf(user, id);
            string why = LewdInteractionCheck(user, target, d);
            if (why != null) return why;
            if (lewdActReady.TryGetValue(user, out float ready) && ready > Elapsed) return null;
            LewdRequest scene = LewdSceneBetween(user, target);
            if (scene != null)
            {
                scene.Expires = Mathf.Max(scene.Expires, Elapsed + 60f);
                PerformLewd(user, target, d);
                return null;
            }
            if (lewdScenes.Exists(r => r.From == user || r.To == user || r.From == target || r.To == target))
                return "Сначала завершите текущую сцену.";
            if (user.Profile.erpPreference == LewdPreference.Yes && target.Profile.erpPreference == LewdPreference.Yes)
            {
                lewdScenes.Add(new LewdRequest { From = user, To = target, Action = LewdAction.Intimacy, Interaction = d.id, Number = ++nextLewdRequest, Expires = Elapsed + 60f });
                LewdNotice(user, "Сцена с " + VisibleName(target) + " началась. /lewd stop — завершить.");
                LewdNotice(target, "Сцена с " + VisibleName(user) + " началась (у обоих ERP = Yes). Стоп-слово — /lewd stop.");
                PerformLewd(user, target, d);
                return null;
            }
            if (lastLewdRequest.TryGetValue(user, out float previous) && Elapsed - previous < 3f)
                return "Перед следующим приглашением подождите три секунды.";
            if (lewdRequests.Exists(r => r.Expires > Elapsed && (r.From == user || r.To == target)))
                return "Приглашение уже ожидает ответа.";
            var request = new LewdRequest { From = user, To = target, Action = LewdAction.Intimacy, Interaction = d.id, Number = ++nextLewdRequest, Expires = Elapsed + 30f };
            lastLewdRequest[user] = Elapsed;
            lewdRequests.Add(request);
            LewdNotice(target, VisibleName(user) + " предлагает сцену: «" + d.Label + "». Ответьте в ERP-панели или /lewd accept "
                + request.Number + " · /lewd decline " + request.Number + ".");
            return "Приглашение отправлено: «" + d.Label + "». Когда партнёр примет, сцена начнётся.";
        }

        static string LewdPick(System.Random rng, string[] ru, string[] en)
        {
            string[] pool = ru != null && ru.Length > 0 ? ru : en;
            return pool != null && pool.Length > 0 ? pool[rng.Next(pool.Length)] : null;
        }

        string LewdFill(string text, CrewMember user, CrewMember target, LewdInteractionDef d)
        {
            CrewMember feetOf = LewdIn(d.requires, "target:feet") ? target : user;
            bool shod = feetOf.Worn.TryGetValue("feet", out ItemEntity shoes) && shoes != null;
            string feet = shod ? shoes.Def.name : (rng.Next(2) == 0 ? "bare feet" : "soles");
            return text.Replace("%TARGET%", VisibleName(target)).Replace("%USER%", VisibleName(user))
                .Replace("%FOOT_ACC%", shod ? "ступню в обуви" : "босую ступню").Replace("%FOOT%", shod ? "ступнёй в обуви" : "босой ступнёй")
                .Replace("%FEET%", feet).Replace("%MILK%", "milk");
        }

        /// <summary>The act's line for the chat: a Russian line names %USER% itself (names in bold, nowhere declined);
        /// an English one starts after the actor's name.</summary>
        string LewdLine(string msg, CrewMember user, CrewMember target, LewdInteractionDef d)
        {
            if (msg.Contains("%USER%"))
                return LewdFill(msg.Replace("%USER%", "<b>%USER%</b>").Replace("%TARGET%", "<b>%TARGET%</b>"), user, target, d);
            return "<b>" + VisibleName(user) + "</b> " + LewdFill(msg, user, target, d);
        }

        /// <summary>A pink line to every ERP player who sees the spot (and to the two in it).</summary>
        void LewdEmote(Vector2 at, string text, params CrewMember[] always)
        {
            foreach (CrewMember c in Crew)
            {
                if (!c.IsPlayer || c.Dead || !LewdEnabled(c)) continue;
                if (System.Array.IndexOf(always, c) < 0 && !CanSee(c.Position, at, 7f)) continue;
                LewdPinkTo(c, text);
            }
        }

        void LewdPinkTo(CrewMember c, string text)
        {
            if (c == null || !c.IsPlayer || string.IsNullOrEmpty(text)) return;
            Radio.Post(new ChatMessage { Time = TimeText, Channel = "ERP", Color = LewdPink, Speaker = "", Text = text, System = true, ForCrew = c.Id });
        }

        static string LewdVoice(CrewMember c)
        {
            int g = c.Profile != null ? c.Profile.genitalStyle : 0;
            return g == 2 ? "f" : g == 1 ? "m" : (c.Id % 2 == 0 ? "f" : "m");
        }

        /// <summary>The actor leans in (the attack lunge, softer), a moan now and then.</summary>
        void LewdMotion(CrewMember user, CrewMember target, float targetPleasure)
        {
            Vector2 dir = target.Position - user.Position;
            user.AttackDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.down;
            user.AttackAnim = 0.22f;
            if (targetPleasure > 0f && rng.NextDouble() < 0.35) Sfx("lewd_moan_" + LewdVoice(target), target.Position);
        }

        void PerformLewd(CrewMember user, CrewMember target, LewdInteractionDef d)
        {
            lewdActReady[user] = Elapsed + 1.2f;
            string msg = LewdPick(rng, d.messages_ru, d.messages);
            if (msg != null) LewdEmote(target.Position, LewdLine(msg, user, target, d), user, target);
            string um = LewdPick(rng, d.userMessages_ru, d.userMessages);
            if (um != null) LewdPinkTo(user, "<i>" + LewdFill(um, user, target, d) + "</i>");
            string tm = LewdPick(rng, d.targetMessages_ru, d.targetMessages);
            if (tm != null) LewdPinkTo(target, "<i>" + LewdFill(tm, user, target, d) + "</i>");
            string[] snd = LewdArr(d.sounds);
            if (snd.Length > 0) Sfx(snd[rng.Next(snd.Length)], target.Position);
            AddLewdArousal(user, (d.userArousal + d.userPleasure) * 0.8f);
            AddLewdArousal(target, (d.targetArousal + d.targetPleasure) * 0.8f);
            LewdMotion(user, target, d.targetPleasure);
        }

        // ------------------------------------------------------------ toys in the hand

        /// <summary>Z on a vibrator or a magic wand: on or off, with its buzz.</summary>
        public string ToggleLewdToy(CrewMember c, ItemEntity item)
        {
            if (item == null || (item.Def.type != AdultCatalog.Vibrator && item.Def.type != AdultCatalog.Wand)) return null;
            item.On = !item.On;
            if (item.On && LewdEnabled(c)) Sfx("lewd_vibrate", c.Position);
            return item.Def.name + (item.On ? ": включено. ЛКМ по себе или по партнёру — использовать." : ": выключено.");
        }

        static readonly string[] ToySelfLines = { "ласкает себя: {0}.", "водит {0} по телу.", "прижимает к себе {0}, прикрыв глаза." };

        /// <summary>A toy used on yourself: its line, its sound, the moan.</summary>
        void LewdToySelfFx(CrewMember c, ItemEntity item)
        {
            string type = item.Def.type;
            string line = type == AdultCatalog.Feather ? "щекочет себя пером." : string.Format(ToySelfLines[rng.Next(ToySelfLines.Length)], item.Def.name.ToLowerInvariant());
            LewdEmote(c.Position, "<b>" + VisibleName(c) + "</b> " + line, c);
            if ((type == AdultCatalog.Vibrator || type == AdultCatalog.Wand) && item.On) Sfx("lewd_vibrate", c.Position);
            else if (type == AdultCatalog.Dildo || type == AdultCatalog.Fleshlight) Sfx("lewd_squelch", c.Position);
            if (rng.NextDouble() < 0.4) Sfx("lewd_moan_" + LewdVoice(c), c.Position);
        }

        /// <summary>The partner's side of an accepted toy, spank, tickle or kiss: the pink line and the sound.</summary>
        void LewdActionFx(CrewMember from, CrewMember to, LewdAction action)
        {
            string f = "<b>" + VisibleName(from) + "</b> ", t = VisibleName(to);
            ItemEntity held = from.HeldItem;
            switch (action)
            {
                case LewdAction.Kiss: LewdEmote(to.Position, f + "целует " + t + ".", from, to); Sfx("lewd_kiss", to.Position); break;
                case LewdAction.Hug: LewdEmote(to.Position, f + "крепко обнимает " + t + ".", from, to); Sfx("lewd_hug", to.Position); break;
                case LewdAction.Caress: LewdEmote(to.Position, f + "нежно гладит " + t + ".", from, to); break;
                case LewdAction.Spank: LewdEmote(to.Position, f + "шлёпает " + t + (held != null && held.Def.type == AdultCatalog.Paddle ? " паддлом." : "."), from, to); Sfx("lewd_slap", to.Position); break;
                case LewdAction.Tickle: LewdEmote(to.Position, f + "щекочет " + t + " пером.", from, to); break;
                case LewdAction.Toy:
                    if (held == null) break;
                    LewdEmote(to.Position, f + "использует на " + t + ": " + held.Def.name.ToLowerInvariant() + ".", from, to);
                    if ((held.Def.type == AdultCatalog.Vibrator || held.Def.type == AdultCatalog.Wand) && held.On) Sfx("lewd_vibrate", to.Position);
                    else if (held.Def.type == AdultCatalog.Dildo || held.Def.type == AdultCatalog.Fleshlight) Sfx("lewd_squelch", to.Position);
                    break;
                case LewdAction.Dress: if (held != null) LewdEmote(to.Position, f + "надевает на " + t + ": " + held.Def.name.ToLowerInvariant() + ".", from, to); break;
                case LewdAction.Restraint: LewdEmote(to.Position, f + "связывает " + t + " мягкими путами.", from, to); break;
                default: return;
            }
            LewdMotion(from, to, action == LewdAction.Toy || action == LewdAction.Kiss ? 1f : 0f);
        }
    }
}
