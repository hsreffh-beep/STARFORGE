using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Sticky tape of BM (stacks/tape.dm) and embedding (__DEFINES/combat.dm, the embedded component):
    ///  • a roll of 5; wrapping an item takes 3 s (endless tape 1 s) and one piece, and gives it the tape's embedding:
    ///    sticky / super sticky (harmless: no pain), pointy / super pointy (it hurts); the item's name gets the prefix;
    ///  • a wrapped item thrown into someone sticks with EMBED_CHANCE 45 % (super: 100 %); a pointy one hits for
    ///    EMBEDDED_IMPACT_PAIN_MULTIPLIER 4 × w_class as it goes in;
    ///  • every 2 s a stuck item may fall out (EMBEDDED_ITEM_FALLOUT 5 %, super sticky 0.1 %; a pointy one hurts 5 × w_class
    ///    coming out) and a pointy one may hurt (EMBEDDED_PAIN_CHANCE 15 %, 2 × w_class);
    ///  • Z with an empty hand pulls the first one out in 3 s × w_class (EMBEDDED_UNSAFE_REMOVAL_TIME), a pointy one for
    ///    8 × w_class;
    ///  • a taped grenade sticks to whoever it hits and goes off there.
    /// ItemEntity.Sticky: 0 none, 1 sticky, 2 super sticky, 3 pointy, 4 super pointy.
    /// </summary>
    public partial class StationSim
    {
        public const float EmbedChance = 45f, EmbedFallout = 5f, EmbedPainChance = 15f, EmbedTick = 2f, TapeApplyTime = 3f;
        float embedTimer;

        public static bool IsStickyTape(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/stack/sticky_tape"); }

        static int TapeKind(ItemDef d)
        {
            string t = d.type;
            if (t.StartsWith("/obj/item/stack/sticky_tape/pointy/super")) return 4;
            if (t.StartsWith("/obj/item/stack/sticky_tape/pointy")) return 3;
            if (t.StartsWith("/obj/item/stack/sticky_tape/super") || t.StartsWith("/obj/item/stack/sticky_tape/surgical")) return 2;
            return 1;
        }

        static readonly string[] TapePrefix = { "", "липкий", "суперлипкий", "колючий", "суперколючий" };
        static bool Pointy(ItemEntity e) { return e.Sticky >= 3; }

        public static float TapeSeconds(ItemEntity tape) { return tape.Def.type.EndsWith("/infinite") ? 1f : TapeApplyTime; }

        /// <summary>afterattack: the item gets the tape's embedding (one piece off the roll).</summary>
        public string WrapWithTape(CrewMember c, ItemEntity tape, ItemEntity item)
        {
            if (item == null || item == tape || IsStickyTape(item.Def)) return null;
            int kind = TapeKind(tape.Def);
            if (item.Sticky == kind) return ItemName(item) + " уже обмотан лентой!";
            item.Sticky = kind;
            item.Label = TapePrefix[kind] + " " + ItemName(item);
            if (!tape.Def.type.EndsWith("/infinite"))
            {
                if (tape.Amount <= 1) Destroy(tape); else tape.Amount--;
            }
            return "Вы обматываете " + ItemName(item) + " лентой.";
        }

        /// <summary>Throw hook: a wrapped item that hit someone may stick in them.</summary>
        bool TryEmbed(ItemEntity e, CrewMember hit)
        {
            if (e.Sticky <= 0 || hit == null || hit.Dead) return false;
            float chance = e.Sticky == 2 || e.Sticky == 4 ? 100f : EmbedChance;
            if (Random01 * 100f >= chance) return false;
            RemoveFromCell(e);
            e.EmbeddedIn = hit;
            hit.Embedded.Add(e);
            if (Pointy(e)) hit.Brute += 4f * e.Def.wclass;
            Notice(ItemName(e) + " прилипает к " + hit.FirstName + "!", hit);
            return true;
        }

        /// <summary>Out of the body: into the hand (pulled) or onto the floor (fell out).</summary>
        void Unembed(CrewMember c, ItemEntity e, bool intoHand)
        {
            c.Embedded.Remove(e);
            e.EmbeddedIn = null;
            if (intoHand && c.Hands[c.ActiveHand] == null) { e.Holder = c; c.Hands[c.ActiveHand] = e; return; }
            e.Pos = c.Position;
            AddToCell(e);
            if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
        }

        public static float PullOutSeconds(ItemEntity e) { return 3f * Mathf.Max(1, e.Def.wclass); }

        /// <summary>Unsafe removal by hand.</summary>
        public string PullOutEmbedded(CrewMember c)
        {
            if (c.Embedded.Count == 0) return null;
            ItemEntity e = c.Embedded[0];
            if (Pointy(e)) c.Brute += 8f * e.Def.wclass;
            Unembed(c, e, true);
            return "Вы выдёргиваете из себя " + ItemName(e) + ".";
        }

        void TickEmbeds(float dt)
        {
            embedTimer -= dt;
            if (embedTimer > 0f) return;
            embedTimer += EmbedTick;
            foreach (CrewMember c in Crew)
            {
                if (c.Embedded.Count == 0) continue;
                foreach (ItemEntity e in c.Embedded.ToArray())
                {
                    if (!Items.Contains(e)) { c.Embedded.Remove(e); continue; }
                    e.Pos = c.Position;
                    float fall = e.Sticky == 2 ? 0.1f : EmbedFallout;
                    if (Random01 * 100f < fall)
                    {
                        if (Pointy(e)) c.Brute += 5f * e.Def.wclass;
                        Unembed(c, e, false);
                        Notice(ItemName(e) + " отваливается от " + c.FirstName + ".", c);
                        continue;
                    }
                    if (Pointy(e) && Random01 * 100f < EmbedPainChance && !c.Dead) c.Brute += 2f * e.Def.wclass;
                }
            }
        }
    }
}
