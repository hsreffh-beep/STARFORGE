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
    ///  • Wet floors (wet_floor.dm): water (intensity 60, walkers safe) or lube (80, galoshes don't help) for a time;
    ///    a new wetting lasts its minimum, more wetting adds to it (at most 5 min). At 0–100 °C it dries by
    ///    (T − 0 °C) / 2 ds each 1.5 s, hotter it is gone at once. Water from a mop (its volume × 10) or a splash wets a
    ///    tile when it is ≥ 5: 10 s, plus 1.5 s a unit up to 60 s; lube: 15 s, plus 2 s a unit up to 12 s.
    ///  • Soap (slippery 80) and banana peels (40) lying on a tile trip whoever steps there.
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
        class WetTile { public float Water, Lube; public string Sprite; }   // deciseconds left; the mark shown
        readonly Dictionary<int, WetTile> wet = new Dictionary<int, WetTile>();
        float wetTimer;
        public const float MaxWetDs = 3000f;   // MAXIMUM_WET_TIME 5 MINUTES

        public bool WetAt(Int2 c) { WetTile w; return Map.InBounds(c.x, c.y) && wet.TryGetValue(Map.Index(c.x, c.y), out w) && (w.Water > 0f || w.Lube > 0f); }
        public float WetLeft(Int2 c) { WetTile w; return Map.InBounds(c.x, c.y) && wet.TryGetValue(Map.Index(c.x, c.y), out w) ? Mathf.Max(w.Water, w.Lube) / 10f : 0f; }

        /// <summary>MakeSlippery / add_wet: a new wetting lasts its minimum, a repeated one adds (clamped min..max).</summary>
        public void MakeWet(Int2 cell, bool lube, float minDs, float addDs)
        {
            if (!Map.InBounds(cell.x, cell.y) || minDs <= 0f) return;
            int i = Map.Index(cell.x, cell.y);
            if (Atmos.IsBlocked(i) || Atmos.IsSpace(i)) return;
            WetTile w;
            bool fresh = !wet.TryGetValue(i, out w);
            if (fresh) wet[i] = w = new WetTile();
            float now = lube ? w.Lube : w.Water;
            float t = now > 0f ? Mathf.Clamp(now + addDs, minDs, MaxWetDs) : Mathf.Min(minDs, MaxWetDs);
            if (lube) w.Lube = t; else w.Water = t;
            string spr = w.Lube > 0f ? "fx_wet_lube" : "fx_wet_floor";
            if (!fresh && w.Sprite == spr) return;   // already shown as it is: no new mess (the vapour re-wets the same tiles every second)
            w.Sprite = spr;
            if (!fresh) Messes.RemoveAll(m => (m.Sprite == "fx_wet_floor" || m.Sprite == "fx_wet_lube") && m.Cell == cell);
            AddMess(cell, spr);
        }

        /// <summary>Water reaction_turf (≥ 5 u) and lube reaction_turf (≥ 1 u) for a volume that lands on a tile.</summary>
        public void WetFromReagents(Int2 cell, float water, float lube)
        {
            if (water >= 5f) MakeWet(cell, false, 100f, Mathf.Min(water * 15f, 600f));
            if (lube >= 1f) MakeWet(cell, true, 150f, Mathf.Min(lube * 20f, 120f));
        }

        void TickWet(float dt)
        {
            if (wet.Count == 0) return;
            wetTimer += dt;
            if (wetTimer < 1f) return;   // SSwet_floors wait 10
            float diff = wetTimer * 10f;
            wetTimer = 0f;
            HashSet<int> dried = null;
            foreach (KeyValuePair<int, WetTile> kv in new List<KeyValuePair<int, WetTile>>(wet))
            {
                float T = Atmos.Temp[kv.Key];
                float dec = T > 373.15f ? float.MaxValue : T < 273.15f ? 0f : (T - 273.15f) / 2f * (diff / 15f);
                kv.Value.Water = Mathf.Max(0f, kv.Value.Water - dec);
                kv.Value.Lube = Mathf.Max(0f, kv.Value.Lube - dec);
                if (kv.Value.Water <= 0f && kv.Value.Lube <= 0f)
                {
                    wet.Remove(kv.Key);
                    if (dried == null) dried = new HashSet<int>();
                    dried.Add(kv.Key);
                }
            }
            // the dry tiles' wet marks go in one pass over the messes
            if (dried != null && Messes.RemoveAll(m => (m.Sprite == "fx_wet_floor" || m.Sprite == "fx_wet_lube") && dried.Contains(m.Cell.x + m.Cell.y * Map.Width)) > 0 && MessesChanged != null) MessesChanged();
        }

        /// <summary>What lies or is spilt on a tile that trips (slippery component on soap, peels; wet floor).</summary>
        bool SlipOnTile(CrewMember c, Int2 cell)
        {
            int i = Map.Index(cell.x, cell.y);
            if (foam.ContainsKey(i)) return Slip(c, 100f, false, "пене");
            WetTile w;
            if (wet.TryGetValue(i, out w))
            {
                if (w.Lube > 0f) return Slip(c, 80f, false, "смазке", true);
                if (w.Water > 0f) return Slip(c, 60f, true, "мокром полу");
            }
            List<ItemEntity> here = ItemsAt(cell);
            if (here != null)
                foreach (ItemEntity e in here)
                {
                    string t = e.Def.type;
                    if (t.StartsWith("/obj/item/soap")) return Slip(c, 80f, false, ItemName(e));
                    if (t.StartsWith("/obj/item/grown/bananapeel")) return Slip(c, 40f, false, ItemName(e));
                }
            return false;
        }
        public bool FoamAt(Int2 c) { return Map.InBounds(c.x, c.y) && foam.ContainsKey(Map.Index(c.x, c.y)); }

        static bool NoSlipShoes(CrewMember c)
        {
            ItemEntity s;
            if (!c.Worn.TryGetValue("feet", out s) || s == null) return false;
            string t = s.Def.type;
            return t.StartsWith("/obj/item/clothing/shoes/galoshes") || t.Contains("/noslip") || (t.StartsWith("/obj/item/clothing/shoes/magboots") && s.On);
        }

        /// <summary>handle_slip: true when c went down.</summary>
        public bool Slip(CrewMember c, float knockdownDs, bool noSlipWhenWalking, string what, bool galoshesDontHelp = false)
        {
            if (c.Dead || c.Lying || !Gravity || c.InMachine != null || c.BuckledTo >= 0) return false;
            if (noSlipWhenWalking && c.Walking) return false;
            if (!galoshesDontHelp && NoSlipShoes(c)) return false;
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

        // ------------------------------------------------------------ water vapour (reactions.dm water_vapor)
        public const float MolesGasVisible = 0.25f, WaterVaporFreeze = 200f;
        float vaporTimer;

        /// <summary>BM gas_reaction/water_vapor, on every tile with at least MOLES_GAS_VISIBLE of vapour at ≤ 40 °C:
        /// at or below WATER_VAPOR_FREEZE (200 K) the floor frosts over (freon_gas_act: TURF_WET_PERMAFROST for 50 ds, here
        /// a wet floor that does not dry below 0 °C); warmer the vapour settles on the floor: water_vapor_gas_act wets it
        /// (100 ds, +50) and washes it (CLEAN_WEAK: blood and cleanables go), and the air loses MOLES_GAS_VISIBLE.</summary>
        void TickVapor(float dt)
        {
            vaporTimer += dt;
            if (vaporTimer < 1f) return;
            vaporTimer = 0f;
            float[] h2o = Atmos.H2O;
            HashSet<int> washed = null;
            for (int i = 0; i < h2o.Length; i++)
            {
                if (h2o[i] < MolesGasVisible) continue;
                float T = Atmos.Temp[i];
                if (T > 273.15f + 40f || Atmos.IsBlocked(i) || Atmos.IsSpace(i)) continue;
                Int2 cell = Map.FromIndex(i);
                if (T <= WaterVaporFreeze) { MakeWet(cell, false, 50f, 0f); continue; }
                MakeWet(cell, false, 100f, 50f);
                if (washed == null) washed = new HashSet<int>();
                washed.Add(i);
                h2o[i] = Mathf.Max(0f, h2o[i] - MolesGasVisible);
            }
            // condensing vapour washes the tiles it wets: their dirt and blood go in one pass over the messes
            if (washed != null && Messes.RemoveAll(m => washed.Contains(m.Cell.x + m.Cell.y * Map.Width) && m.Sprite != "fx_wet_floor" && m.Sprite != "fx_wet_lube") > 0 && MessesChanged != null) MessesChanged();
        }

        void TickFoamAndSlips(float dt)
        {
            TickWet(dt);
            TickVapor(dt);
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
                if (moved && Map.InBounds(c.Cell.x, c.Cell.y)) SlipOnTile(c, c.Cell);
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
