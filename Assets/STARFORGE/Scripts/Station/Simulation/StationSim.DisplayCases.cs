using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Display cases of BM (game/objects/structures/displaycase.dm). A case holds one showpiece (the captain's antique laser,
    /// Lamarr in the RD's lab cage); an ID with its access opens or closes it, and an open (or broken) case gives its
    /// showpiece to a hand, or takes one. It has 200 integrity behind 30 melee armour: a weapon hits for force × 0.7, a
    /// kick (harm intent, bare hands) for 2; under 25 % it shatters, drops a shard and, with its anti-theft system, sounds
    /// the burglar alarm on the security channel. A welder (help intent, lit) mends a dented case; two glass sheets
    /// glaze a broken one. The trophy case has an old physical lock that only the curator's key turns.
    /// </summary>
    public partial class StationSim
    {
        public const float DisplayCaseIntegrity = 200f;
        class CaseState { public float Integrity = DisplayCaseIntegrity; public bool Open, Unlocked; public string Plaque = ""; }
        readonly Dictionary<Machine, CaseState> cases = new Dictionary<Machine, CaseState>();

        static bool IsTrophyCase(Machine m) { return m.Type.StartsWith("/obj/structure/displaycase/trophy"); }
        static bool CaseAlert(Machine m) { return true; }   // every case on Box keeps alert = TRUE

        CaseState Case(Machine m)
        {
            CaseState s;
            if (cases.TryGetValue(m, out s)) return s;
            cases[m] = s = new CaseState();
            string start = m.Type == "/obj/structure/displaycase/captain" ? "/obj/item/gun/energy/laser/captain"
                         : m.Type == "/obj/structure/displaycase/labcage" ? "/obj/item/clothing/mask/facehugger/lamarr"
                         : m.Type == "/obj/structure/displaycase/clown" ? "/obj/item/bikehorn" : null;
            if (start != null && m.Contents.Count == 0)
            {
                ItemEntity e = SpawnItem(start, m.Center);
                if (e != null) StoreIn(m, e);
            }
            return s;
        }

        public ItemEntity Showpiece(Machine m) { Case(m); return m.Contents.Count > 0 ? m.Contents[0] : null; }
        public bool CaseOpen(Machine m) { return Case(m).Open; }
        public float CaseIntegrity(Machine m) { return Case(m).Integrity; }

        /// <summary>attackby: an ID toggles the case, a welder mends it, glass glazes it, the key unlocks a trophy case,
        /// any other item is displayed when open, or (harm intent) hits the glass.</summary>
        public string UseOnDisplayCase(CrewMember c, Machine m, ItemEntity h)
        {
            CaseState s = Case(m);
            bool trophy = IsTrophyCase(m);
            if (trophy && h.Def.type == "/obj/item/key/displaycase" && c.Intent != IntentHarm)
            {
                s.Unlocked = !s.Unlocked;
                return s.Unlocked ? "Вы отпираете витрину." : "Вы запираете витрину.";
            }
            if (!trophy && h.Def.type.StartsWith("/obj/item/card/id") && !m.Broken)
            {
                if (!AccessAllows(c.Access, m.Info.access, m.Info.oneAccess)) return "Доступ запрещён.";
                s.Open = !s.Open;
                Changed(m.Cell);
                return s.Open ? "Вы открываете " + m.Name + "." : "Вы закрываете " + m.Name + ".";
            }
            if (h.Def.tool == "welder" && c.Intent == IntentHelp && !m.Broken)
            {
                if (s.Integrity >= DisplayCaseIntegrity) return m.Name + " и так в порядке!";
                if (!LitWelder(h)) return "Сначала зажгите сварочник.";
                s.Integrity = DisplayCaseIntegrity;
                return "Вы чините " + m.Name + ".";
            }
            if (m.Broken && h.Def.type.StartsWith("/obj/item/stack/sheet/glass"))
            {
                if (h.Amount < 2) return "Нужно два листа стекла, чтобы починить витрину!";
                UseStack(c, h, 2);
                m.Broken = false; s.Integrity = DisplayCaseIntegrity;
                Changed(m.Cell);
                return "Вы вставляете новое стекло.";
            }
            if (c.Intent == IntentHarm) return HitDisplayCase(c, m, Mathf.Max(0f, h.Def.force));
            if (trophy && !s.Unlocked && !m.Broken) return "Витрина заперта на старый механический замок. Ключ, наверное, у куратора.";
            if ((trophy ? s.Unlocked : s.Open) && Showpiece(m) == null)
            {
                StoreIn(m, h);
                if (trophy) s.Plaque = c.Name;
                if (ContainerChanged != null) ContainerChanged(m);
                return "Вы выставляете " + ItemName(h) + " в витрине.";
            }
            return null;
        }

        /// <summary>attack_hand: take the showpiece from an open or broken case, kick it on harm intent, else look.</summary>
        public string HandOnDisplayCase(CrewMember c, Machine m)
        {
            CaseState s = Case(m);
            ItemEntity show = Showpiece(m);
            bool open = IsTrophyCase(m) ? s.Unlocked : s.Open;
            if (show != null && (m.Broken || open))
            {
                m.Contents.Remove(show);
                show.Container = null;
                show.Pos = c.Position;
                Give(c, show);
                AddFingerprint(c, show);
                if (ContainerChanged != null) ContainerChanged(m);
                return "Вы отключаете поле витрины и забираете " + ItemName(show) + ".";
            }
            if ((m.Center - c.Position).magnitude > 1.9f) return null;
            if (c.Intent != IntentHarm)
                return m.Name + (show != null ? ": внутри " + ItemName(show) + "." : ": пусто.") + (s.Plaque.Length > 0 ? " Табличка: «" + s.Plaque + "»." : "") + " Подключена охранная система.";
            Notice(c.FirstName + " пинает витрину.", c);
            return HitDisplayCase(c, m, 2f, true);
        }

        /// <summary>take_damage with the case's armour (melee 30); obj_break under integrity_failure 0.25.</summary>
        public string HitDisplayCase(CrewMember c, Machine m, float force, bool kick = false)
        {
            CaseState s = Case(m);
            if (m.Broken) return "Витрина уже разбита.";
            s.Integrity -= kick ? force : force * 0.7f;
            Sfx("glasshit", m.Center);
            if (IsTrophyCase(m) || s.Integrity > DisplayCaseIntegrity * 0.25f) return "Стекло трещит.";
            m.Broken = true;
            SpawnItem("/obj/item/shard", m.Center);
            Sfx("shatter", m.Center);
            Changed(m.Cell);
            if (CaseAlert(m)) BurglarAlarm(m);
            return "Стекло витрины разлетается вдребезги!";
        }

        void BurglarAlarm(Machine m)
        {
            Color col;
            string ch = RadioSystem.ChannelOf("security", out col);
            Radio.Post(new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = "Охранная сигнализация", Text = "Взлом витрины: " + Map.File.areas[m.Area].name + "!", System = true });
            Sfx("alert", m.Center);
        }
    }
}
