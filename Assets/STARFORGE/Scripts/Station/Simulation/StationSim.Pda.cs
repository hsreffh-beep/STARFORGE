using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>What a PDA keeps: the ID card in its slot, notes, the messages it got and sent.</summary>
    public class PdaState
    {
        public ItemEntity Card;
        public string Notes = "";
        public readonly List<string> Messages = new List<string>();
        public int Unread;
        public bool Silent;
    }

    /// <summary>
    /// PDAs (BM /obj/item/modular_computer/pda, NtOS): an ID card slot (the PDA in the ID slot or in a hand gives the
    /// card's access, as BM GetID does), the flashlight, messenger between PDAs, notekeeper, crew manifest and an
    /// atmospheric scan of the tile.
    /// </summary>
    public partial class StationSim
    {
        readonly Dictionary<int, PdaState> pdas = new Dictionary<int, PdaState>();

        public static bool IsPda(ItemDef d)
        {
            return d != null && (d.type.StartsWith("/obj/item/modular_computer/pda") || d.type.StartsWith("/obj/item/pda"));
        }

        public PdaState Pda(ItemEntity e)
        {
            PdaState s;
            if (!pdas.TryGetValue(e.Id, out s)) { s = new PdaState(); pdas[e.Id] = s; }
            if (s.Card != null && s.Card.InItem != e) s.Card = null;   // taken out some other way
            return s;
        }

        /// <summary>The card inside a PDA (null for an empty slot or anything else).</summary>
        public static ItemEntity CardIn(ItemEntity pda)
        {
            if (pda == null || !IsPda(pda.Def)) return null;
            foreach (ItemEntity e in pda.Contents) if (e.Def.kind == "id") return e;
            return null;
        }

        /// <summary>
        /// What an item is called, as BM labels it: an ID card update_label "[registered_name]'s ID Card ([assignment])",
        /// a PDA update_label "PDA-[owner] ([ownjob])"; otherwise the label given at making it, or the type's name.
        /// </summary>
        public static string ItemName(ItemEntity e)
        {
            if (e == null) return "";
            if (e.Def.kind == "id" && !string.IsNullOrEmpty(e.Registered))
                return "ID-карта: " + e.Registered + (string.IsNullOrEmpty(e.Assignment) ? "" : " (" + e.Assignment + ")");
            if (IsPda(e.Def) && !string.IsNullOrEmpty(e.Registered))
                return "КПК-" + e.Registered + (string.IsNullOrEmpty(e.Assignment) ? "" : " (" + e.Assignment + ")");
            return e.Label ?? e.Def.name;
        }

        /// <summary>BM ID attackby on a PDA: the card in hand goes into a PDA in the other hand, the ID slot or the belt.</summary>
        public string InsertHeldId(CrewMember c, ItemEntity card)
        {
            if (card == null || card.Def.kind != "id") return null;
            ItemEntity pda = null;
            foreach (ItemEntity h in c.Hands) if (h != null && h != card && IsPda(h.Def)) pda = h;
            if (pda == null) { ItemEntity w; if (c.Worn.TryGetValue("id", out w) && w != null && IsPda(w.Def)) pda = w; }
            if (pda == null) { ItemEntity w; if (c.Worn.TryGetValue("belt", out w) && w != null && IsPda(w.Def)) pda = w; }
            return pda == null ? null : InsertId(c, pda, card);
        }

        public string InsertId(CrewMember c, ItemEntity pda, ItemEntity card)
        {
            if (card == null || card.Def.kind != "id") return "Возьмите ID-карту в руку.";
            if (CardIn(pda) != null) return "В КПК уже есть карта.";
            if (card.Holder == c) Unhold(c, card);
            else if (card.InItem != null) { card.InItem.Contents.Remove(card); }
            card.InItem = pda;
            card.Holder = null;
            pda.Contents.Add(card);
            Pda(pda).Card = card;
            Sfx("button", c.Position);
            return "Карта вставлена в КПК: " + ItemName(card) + ".";
        }

        public string EjectId(CrewMember c, ItemEntity pda)
        {
            ItemEntity card = CardIn(pda);
            if (card == null) return "Слот карты пуст.";
            Give(c, card);
            Pda(pda).Card = null;
            Sfx("button", c.Position);
            return "Карта извлечена.";
        }

        /// <summary>The PDA someone carries: in a hand, the ID or belt slot, a pocket, the backpack.</summary>
        public static ItemEntity PdaOf(CrewMember c)
        {
            foreach (ItemEntity h in c.Hands) if (h != null && IsPda(h.Def)) return h;
            foreach (ItemEntity w in c.Worn.Values) if (w != null && IsPda(w.Def)) return w;
            foreach (ItemEntity b in c.Backpack) if (b != null && IsPda(b.Def)) return b;
            return null;
        }

        public string PdaOwner(ItemEntity pda)
        {
            ItemEntity card = CardIn(pda);
            if (card != null && !string.IsNullOrEmpty(card.Registered)) return card.Registered + (string.IsNullOrEmpty(card.Assignment) ? "" : ", " + card.Assignment);
            return pda.Holder != null ? pda.Holder.Name : "неизвестно";
        }

        public string ClockText { get { int s = Mathf.FloorToInt(Clock) % 86400; return (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00"); } }

        static readonly string[] PdaReplies =
        {
            "Принято.", "Сейчас занят(а), отвечу позже.", "Понял(а), уже иду.", "Ок.", "А что случилось?", "Спасибо, учту.",
            "Не сейчас, пожалуйста.", "Хорошо, держи в курсе.",
        };

        /// <summary>BM messenger: the text lands in the other PDA; a crew member who reads it may answer.</summary>
        public string SendPdaMessage(CrewMember from, ItemEntity pda, CrewMember to, string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return "Пустое сообщение.";
            if (text.Length > 280) text = text.Substring(0, 280);
            ItemEntity target = to != null ? PdaOf(to) : null;
            if (target == null) return "У получателя нет КПК.";
            string stamp = "[" + ClockText + "] ";
            Pda(pda).Messages.Add(stamp + "→ " + to.Name + ": " + text);
            PdaState ts = Pda(target);
            ts.Messages.Add(stamp + from.Name + ": " + text);
            ts.Unread++;
            if (to.IsPlayer) { Notice("КПК: новое сообщение от " + from.Name + ": " + text); if (!ts.Silent) Sfx("button", to.Position); }
            else if (!to.Dead && to.CanAct && Random01 < 0.7f)
            {
                string reply = PdaReplies[Mathf.FloorToInt(Random01 * PdaReplies.Length) % PdaReplies.Length];
                ts.Messages.Add(stamp + "→ " + from.Name + ": " + reply);
                PdaState fs = Pda(pda);
                fs.Messages.Add(stamp + to.Name + ": " + reply);
                fs.Unread++;
                if (from.IsPlayer) Notice("КПК: " + to.Name + " отвечает: " + reply);
            }
            return "Сообщение отправлено: " + to.Name + ".";
        }

        /// <summary>Crew manifest by department (BM GLOB.data_core manifest).</summary>
        public List<string> CrewManifest()
        {
            List<string> l = new List<string>();
            foreach (CrewMember c in Crew)
            {
                if (c.IsSilicon || c.Job == null) continue;
                l.Add((string.IsNullOrEmpty(c.Job.department) ? "—" : c.Job.department) + "\t" + c.Name + "\t" + c.Job.name + (c.Dead ? " (нет сигнала)" : ""));
            }
            l.Sort();
            return l;
        }
    }
}
