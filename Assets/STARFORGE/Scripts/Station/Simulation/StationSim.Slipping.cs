using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Slipping after BM (datums/components/slippery.dm, turf/open handle_slip) and foam (effects_foam.dm), with the AI's
    /// foam dispenser (machinery/ai_slipper.dm).
    ///  • Whoever steps onto a slippery tile falls: knocked down for the slip's intensity (deciseconds), the held items drop and the pull is let go. Nobody slips without gravity, lying down, or in
    ///    no-slip shoes (galoshes, magboots switched on); a NO_SLIP_WHEN_WALKING slip (water) spares those who walk.
    ///  • Foam (slippery 100, no walking exception) spreads from where it is made to the open tiles next to it, one ring
    ///    each 0.2 s fast-process tick for "amount" rings (10), never where foam already is, and melts after "lifetime"
    ///    ticks (40 = 8 s); it dissolves above 475 K.
    ///  • The foam dispenser makes such foam on its tile for the AI or anyone with AI upload access: 20 uses, 10 s apart.
    /// </summary>
    public partial class StationSim
    {
        public const float FoamTick = 0.2f;
        class FoamTile { public int Life, Spread; }
        readonly Dictionary<int, FoamTile> foam = new Dictionary<int, FoamTile>();
        readonly Dictionary<CrewMember, Int2> slipLastCell = new Dictionary<CrewMember, Int2>();
        float foamTimer;
        public int FoamCount { get { return foam.Count; } }
        public bool FoamAt(Int2 c) { return Map.InBounds(c.x, c.y) && foam.ContainsKey(Map.Index(c.x, c.y)); }

        static bool NoSlipShoes(CrewMember c)
        {
            ItemEntity s;
            if (!c.Worn.TryGetValue("feet", out s) || s == null) return false;
            string t = s.Def.type;
            return t.StartsWith("/obj/item/clothing/shoes/galoshes") || t.Contains("/noslip") || (t.StartsWith("/obj/item/clothing/shoes/magboots") && s.On);
        }

        /// <summary>handle_slip: true when c went down.</summary>
        public bool Slip(CrewMember c, float knockdownDs, bool noSlipWhenWalking, string what)
        {
            if (c.Dead || c.Lying || !Gravity || c.InMachine != null || c.BuckledTo >= 0) return false;
            if (noSlipWhenWalking && c.Walking) return false;
            if (NoSlipShoes(c)) return false;
            Notice(c.IsPlayer ? "Вы поскальзываетесь" + (what != null ? " на " + what : "") + "!" : c.FirstName + " поскальзывается" + (what != null ? " на " + what : "") + "!", c);
            Sfx("slip", c.Position);
            for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) Drop(c, c.Hands[h]);   // accident()
            c.Knockdown = Mathf.Max(c.Knockdown, knockdownDs / 10f);
            StopPull(c);
            c.Path.Clear();
            c.Travelling = false;
            return true;
        }

        /// <summary>foam/New at a tile: the foam that then spreads by itself.</summary>
        public bool MakeFoam(Int2 cell, int amount = 10, int lifetime = 40)
        {
            if (!Map.InBounds(cell.x, cell.y)) return false;
            int i = Map.Index(cell.x, cell.y);
            if (Atmos.IsBlocked(i) || Atmos.IsSpace(i) || foam.ContainsKey(i)) return false;
            foam[i] = new FoamTile { Life = lifetime, Spread = amount };
            AddMess(cell, "fx_foam");
            Sfx("bubbles", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
            return true;
        }

        void TickFoamAndSlips(float dt)
        {
            if (foam.Count > 0)
            {
                foamTimer += dt;
                while (foamTimer >= FoamTick)
                {
                    foamTimer -= FoamTick;
                    List<int> spreadFrom = new List<int>();
                    foreach (KeyValuePair<int, FoamTile> kv in new List<KeyValuePair<int, FoamTile>>(foam))
                    {
                        FoamTile f = kv.Value;
                        f.Life--;
                        if (f.Life < 1 || Atmos.Temp[kv.Key] > 475f && Random01 < (Atmos.Temp[kv.Key] - 475f) / 100f) { RemoveFoam(kv.Key); continue; }
                        if (--f.Spread >= 0) spreadFrom.Add(kv.Key);
                    }
                    foreach (int i in spreadFrom)
                    {
                        FoamTile src;
                        if (!foam.TryGetValue(i, out src)) continue;
                        Int2 c = Map.FromIndex(i);
                        foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                        {
                            int x = c.x + d.x, y = c.y + d.y;
                            if (!Map.InBounds(x, y)) continue;
                            int j = Map.Index(x, y);
                            if (foam.ContainsKey(j) || Atmos.IsBlocked(j) || Atmos.IsSpace(j) || (Atmos.EdgeBlocked != null && Atmos.EdgeBlocked(i, j))) continue;   // GetAtmosAdjacentTurfs
                            MakeFoam(new Int2(x, y), src.Spread);   // F.amount = amount; a fresh lifetime
                        }
                    }
                }
            }
            // crossing onto a slippery tile
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.InTransit) continue;
                Int2 last;
                bool moved = slipLastCell.TryGetValue(c, out last) && last != c.Cell;
                slipLastCell[c] = c.Cell;
                if (moved && foam.ContainsKey(Map.Index(c.Cell.x, c.Cell.y))) Slip(c, 100f, false, "пене");
            }
        }

        void RemoveFoam(int i)
        {
            foam.Remove(i);
            Int2 c = Map.FromIndex(i);
            int n = Messes.RemoveAll(m => m.Sprite == "fx_foam" && m.Cell == c);
            if (n > 0 && MessesChanged != null) MessesChanged();
        }

        // ------------------------------------------------------------ the foam dispenser (ai_slipper)

        readonly Dictionary<Machine, int> slipperUses = new Dictionary<Machine, int>();
        readonly Dictionary<Machine, float> slipperReady = new Dictionary<Machine, float>();

        public int SlipperUses(Machine m) { int u; return slipperUses.TryGetValue(m, out u) ? u : 20; }

        /// <summary>interact: the AI or ACCESS_AI_UPLOAD (16) fires a burst of foam.</summary>
        public string UseFoamDispenser(CrewMember c, Machine m)
        {
            if (!c.IsSilicon && !AccessAllows(c.Access, m.Info.access.Length > 0 ? m.Info.access : new[] { 16 }, m.Info.oneAccess)) return "Доступ запрещён.";
            if (!Powered(m)) return m.Name + " без питания.";
            int uses = SlipperUses(m);
            if (uses <= 0) return m.Name + ": пена закончилась.";
            float ready;
            if (slipperReady.TryGetValue(m, out ready) && Elapsed < ready) return m.Name + " перезаряжается ещё " + Mathf.CeilToInt(ready - Elapsed) + " с.";
            MakeFoam(m.Cell);
            slipperUses[m] = uses - 1;
            slipperReady[m] = Elapsed + 10f;   // cooldown_time 100
            return "Вы включаете " + m.Name + ". Осталось зарядов пены: " + (uses - 1) + ".";
        }
    }
}
