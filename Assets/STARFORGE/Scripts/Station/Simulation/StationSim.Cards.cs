using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A deck, a hand of cards or a single card (BM /obj/item/toy/cards).</summary>
    public class CardState
    {
        public readonly List<string> Cards = new List<string>();
        public int Deck;           // parentdeck: the deck item these cards came from (cards of different decks do not mix)
        public string Style = "nanotrasen";
        public bool Flipped;       // a single card face up / a hand shown
        public float ShuffleReady; // COOLDOWN shuffle_cooldown (5 s)
        public bool Reversed;      // a tarot card drawn upside down (50 %)
    }

    /// <summary>
    /// BM playing cards (code/modules/cards):
    ///  • decks: nanotrasen and syndicate (52: ace, 2–10, jack, queen, king of hearts, spades, clubs, diamonds), tarot
    ///    (78: 1–10, page, champion, queen, king of cups, wands, swords, coins, and the 22 trumps; drawn upside down half
    ///    the time) and UNUM (108);
    ///  • the deck in hand: use it to draw the top card into the other hand; Alt-click shuffles it (5 s apart);
    ///  • a card or a hand of cards used on a deck goes back into it; a deck used on cards takes them back; a card used on
    ///    a card makes a hand, a card used on a hand joins it — only cards of the same deck;
    ///  • a single card: use or Alt-click flips it face up (its name shows) or down; a hand: use draws a card from it into
    ///    the other hand (the last one left becomes a single card), Alt-click shows or hides it.
    /// The radial menu that picks a card from a hand is not here: the first card is drawn.
    /// </summary>
    public partial class StationSim
    {
        public const string CardSingle = "/obj/item/toy/cards/singlecard", CardHand = "/obj/item/toy/cards/cardhand";

        public static bool IsCards(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/toy/cards"); }
        public static bool IsDeck(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/toy/cards/deck"); }

        static readonly Dictionary<string, string> CardRu = new Dictionary<string, string>
        {
            { "Hearts", "червей" }, { "Spades", "пик" }, { "Clubs", "треф" }, { "Diamonds", "бубен" },
            { "Ace", "Туз" }, { "Jack", "Валет" }, { "Queen", "Дама" }, { "King", "Король" },
            { "Cups", "кубков" }, { "Wands", "жезлов" }, { "Swords", "мечей" }, { "Coins", "пентаклей" }, { "Page", "Паж" }, { "Champion", "Рыцарь" },
        };

        /// <summary>The card's Russian name ("Queen of Hearts" → "Дама червей").</summary>
        public static string CardTitle(string card)
        {
            int of = card.IndexOf(" of ");
            if (of < 0) return card;
            string rank = card.Substring(0, of), suit = card.Substring(of + 4), r, s;
            return (CardRu.TryGetValue(rank, out r) ? r : rank) + " " + (CardRu.TryGetValue(suit, out s) ? s : suit);
        }

        /// <summary>The deck's own cards (populate_deck), made on first use.</summary>
        public CardState Cards(ItemEntity e)
        {
            if (e.Cards != null) return e.Cards;
            CardState s = new CardState { Deck = e.Id };
            e.Cards = s;
            if (!IsDeck(e.Def)) return s;
            string t = e.Def.type;
            if (t.StartsWith("/obj/item/toy/cards/deck/tarot"))
            {
                s.Style = "tarot";
                foreach (string suit in new[] { "Cups", "Wands", "Swords", "Coins" })
                {
                    for (int i = 1; i <= 10; i++) s.Cards.Add(i + " of " + suit);
                    foreach (string p in new[] { "Page", "Champion", "Queen", "King" }) s.Cards.Add(p + " of " + suit);
                }
                s.Cards.AddRange(new[] { "The Magician", "The High Priestess", "The Empress", "The Emperor", "The Hierophant", "The Lover", "The Chariot", "Justice", "The Hermit", "The Wheel of Fortune", "Strength", "The Hanged Man", "Death", "Temperance", "The Devil", "The Tower", "The Star", "The Moon", "The Sun", "Judgement", "The World", "The Fool" });
            }
            else if (t.StartsWith("/obj/item/toy/cards/deck/unum"))
            {
                s.Style = "unum";
                foreach (string col in new[] { "Red", "Yellow", "Green", "Blue" })
                {
                    s.Cards.Add(col + " 0");
                    for (int k = 0; k < 2; k++)
                    {
                        s.Cards.Add(col + " skip"); s.Cards.Add(col + " reverse"); s.Cards.Add(col + " draw 2");
                        for (int i = 1; i <= 9; i++) s.Cards.Add(col + " " + i);
                    }
                }
                for (int k = 0; k < 4; k++) { s.Cards.Add("Wildcard"); s.Cards.Add("Draw 4"); }
            }
            else
            {
                if (t.Contains("/syndicate")) s.Style = "syndicate";
                foreach (string suit in new[] { "Hearts", "Spades", "Clubs", "Diamonds" })
                {
                    s.Cards.Add("Ace of " + suit);
                    for (int i = 2; i <= 10; i++) s.Cards.Add(i + " of " + suit);
                    foreach (string p in new[] { "Jack", "Queen", "King" }) s.Cards.Add(p + " of " + suit);
                }
            }
            return s;
        }

        void CardLabel(ItemEntity e)
        {
            CardState s = Cards(e);
            if (IsDeck(e.Def)) { e.Label = null; return; }
            if (e.Def.type.StartsWith(CardHand)) { e.Label = s.Flipped ? "веер карт: " + string.Join(" | ", s.Cards.ConvertAll(CardTitle).ToArray()) : "веер карт (" + s.Cards.Count + ")"; return; }
            e.Label = s.Flipped && s.Cards.Count > 0 ? CardTitle(s.Cards[0]) + (s.Reversed ? " (перевёрнута)" : "") : "карта";
        }

        ItemEntity NewCardItem(string type, CardState from, IEnumerable<string> cards, Vector2 at)
        {
            ItemDef d = Content.Item(type);
            if (d == null) return null;
            ItemEntity e = SpawnItem(d, at, true);
            CardState s = new CardState { Deck = from.Deck, Style = from.Style };
            s.Cards.AddRange(cards);
            e.Cards = s;
            CardLabel(e);
            return e;
        }

        /// <summary>draw(): the top card (pick_card) off a deck or hand into the other hand.</summary>
        string DrawCard(CrewMember c, ItemEntity from)
        {
            CardState s = Cards(from);
            if (s.Cards.Count == 0) return "Карт больше нет!";
            if (c.OtherHand != null && c.OtherHand != from) return "Освободите вторую руку.";
            string card = s.Cards[0];
            s.Cards.RemoveAt(0);
            ItemEntity got = NewCardItem(CardSingle, s, new[] { card }, c.Position);
            if (got == null) { s.Cards.Insert(0, card); return null; }
            if (s.Style == "tarot" && IsDeck(from.Def)) got.Cards.Reversed = Prob(50f);
            Give(c, got);
            Sfx("carddraw", c.Position);
            if (from.Def.type.StartsWith(CardHand))
            {
                if (s.Flipped) { got.Cards.Flipped = true; CardLabel(got); }
                if (s.Cards.Count == 1)
                {
                    // the last card of a hand becomes a single card
                    string last = s.Cards[0];
                    Vector2 at = from.Holder != null ? c.Position : from.Pos;
                    bool held = from.Holder == c;
                    Unhold(c, from);
                    Destroy(from);
                    ItemEntity one = NewCardItem(CardSingle, s, new[] { last }, at);
                    if (one != null && held) Give(c, one);
                }
                else CardLabel(from);
                return "Вы берёте из веера: " + CardTitle(card) + ".";
            }
            return "Вы вытягиваете карту.";
        }

        /// <summary>insert(): cards of the same deck go into a deck or a hand; what they came in is used up.</summary>
        bool InsertCards(CrewMember c, ItemEntity into, ItemEntity what)
        {
            CardState a = Cards(into), b = Cards(what);
            if (a.Deck != b.Deck) return false;   // "You can't mix cards from other decks!"
            if (IsDeck(into.Def)) a.Cards.AddRange(b.Cards);
            else a.Cards.AddRange(b.Cards);
            if (what.Holder != null) Unhold(what.Holder, what);
            Destroy(what);
            CardLabel(into);
            return true;
        }

        /// <summary>Cards used on cards (attackby of the deck, a single card or a hand). Null when it is not about cards.</summary>
        public string CardsUse(CrewMember c, ItemEntity held, ItemEntity target)
        {
            if (held == null || target == null || held == target || !IsCards(held.Def) || !IsCards(target.Def)) return null;
            bool hDeck = IsDeck(held.Def), tDeck = IsDeck(target.Def);
            if (hDeck && tDeck) return null;
            if (Cards(held).Deck != Cards(target).Deck) return "Эти карты не смешать: они из разных колод!";
            if (tDeck) { InsertCards(c, target, held); Sfx("cardshuffle", c.Position); return "Вы кладёте карты в колоду."; }
            if (hDeck) { InsertCards(c, held, target); Sfx("cardshuffle", c.Position); return "Вы собираете карты в колоду."; }
            if (target.Def.type.StartsWith(CardHand)) { InsertCards(c, target, held); return "Вы добавляете карту в веер."; }
            if (held.Def.type.StartsWith(CardHand)) { InsertCards(c, held, target); return "Вы добавляете карту в веер."; }
            // card + card = a hand of cards where the target lay (or in the hand)
            CardState s = Cards(target);
            Vector2 at = target.Holder != null ? c.Position : target.Pos;
            bool inHand = target.Holder == c;
            List<string> both = new List<string>(s.Cards);
            both.AddRange(Cards(held).Cards);
            Unhold(c, held); Destroy(held);
            if (target.Holder != null) Unhold(target.Holder, target);
            Destroy(target);
            ItemEntity hand = NewCardItem(CardHand, s, both, at);
            if (hand != null && inHand) Give(c, hand);
            return "Вы собираете карты в веер.";
        }

        /// <summary>attack_self of cards.</summary>
        public string CardsInHand(CrewMember c, ItemEntity e)
        {
            CardState s = Cards(e);
            if (IsDeck(e.Def)) return DrawCard(c, e);
            if (e.Def.type.StartsWith(CardHand)) return DrawCard(c, e);
            return FlipCard(e);
        }

        string FlipCard(ItemEntity e)
        {
            CardState s = Cards(e);
            s.Flipped = !s.Flipped;
            CardLabel(e);
            return s.Flipped ? "Карта: " + e.Label + "." : "Вы переворачиваете карту рубашкой вверх.";
        }

        /// <summary>AltClick: a deck shuffles (5 s apart), a card or a hand flips.</summary>
        public string CardsAlt(CrewMember c, ItemEntity e)
        {
            CardState s = Cards(e);
            if (IsDeck(e.Def))
            {
                if (Elapsed < s.ShuffleReady) return null;
                s.ShuffleReady = Elapsed + 5f;
                for (int i = s.Cards.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); string x = s.Cards[i]; s.Cards[i] = s.Cards[j]; s.Cards[j] = x; }   // shuffle_inplace
                Sfx("cardshuffle", c.Position);
                Notice(c.FirstName + " тасует колоду.", c);
                return "Вы тасуете колоду (" + s.Cards.Count + " карт).";
            }
            if (e.Def.type.StartsWith(CardHand)) { s.Flipped = !s.Flipped; CardLabel(e); return s.Flipped ? e.Label : "Вы прячете карты."; }
            return FlipCard(e);
        }
    }
}
