using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Liquid standing on one tile (WhiteMoon /obj/effect/abstract/liquid_turf): its reagents, in units.</summary>
    public class LiquidTile
    {
        public readonly Dictionary<string, float> R = new Dictionary<string, float>();
        public float Total;
        public float Height { get { return Total / StationSim.LiquidHeightDivisor; } }
        public Color Color;
    }

    /// <summary>
    /// Liquids on the floor, after WhiteMoon modular_skyrat/modules/liquids (liquid_groups.dm, liquid_effect.dm):
    ///   - a spilled beaker, a burst tank or a flood leaves its reagents on the tile, height = units / 10;
    ///   - liquid runs to open neighbours (not through walls or shut doors) until the heights even out, a quarter of
    ///     the difference a step;
    ///   - the depth has states: a puddle, ankle deep (8), waist (19), shoulders (29), over the head (39);
    ///   - deep water slows walking (ankles a little, the waist a lot, shoulders more), over the head you cannot
    ///     breathe without internals; standing in it, it touches you (wet, burning fuel...);
    ///   - a puddle dries away (LIQUID_GROUP_DECAY), floor drains and scrubbers' grates swallow it;
    ///   - welding fuel and plasma on the floor burn when fire reaches them.
    /// The flood event bursts a water main in a hallway: water pours out for a minute.
    /// </summary>
    public partial class StationSim
    {
        public const float LiquidHeightDivisor = 10f;   // LIQUID_HEIGHT_DIVISOR
        public const float LiquidAnkles = 8f, LiquidWaist = 19f, LiquidShoulders = 29f, LiquidFull = 39f;

        public readonly Dictionary<int, LiquidTile> Liquids = new Dictionary<int, LiquidTile>();
        public event System.Action LiquidsChanged;
        readonly List<KeyValuePair<int, float>> floods = new List<KeyValuePair<int, float>>();   // tile, seconds left
        float liquidTimer, liquidEvapTimer;

        public static int LiquidState(float height)
        {
            return height >= LiquidFull ? 5 : height >= LiquidShoulders ? 4 : height >= LiquidWaist ? 3 : height >= LiquidAnkles ? 2 : height > 0f ? 1 : 0;
        }

        public float LiquidHeightAt(Int2 c)
        {
            if (!Map.InBounds(c.x, c.y)) return 0f;
            LiquidTile t;
            return Liquids.TryGetValue(Map.Index(c.x, c.y), out t) ? t.Height : 0f;
        }

        /// <summary>Pours reagents onto a tile (a splash, a burst tank, a flood).</summary>
        public void AddLiquid(Int2 c, string reagent, float amount)
        {
            if (amount <= 0f || !Map.InBounds(c.x, c.y) || Map.IsSolid(c.x, c.y)) return;
            int i = Map.Index(c.x, c.y);
            if (Map.File.turfKind[i] == StationFile.TurfSpace) return;   // into space: gone
            LiquidTile t;
            if (!Liquids.TryGetValue(i, out t)) { t = new LiquidTile(); Liquids[i] = t; }
            float have;
            t.R.TryGetValue(reagent, out have);
            t.R[reagent] = have + amount;
            t.Total += amount;
            RecolorLiquid(t);
        }

        public void SpillHolder(Int2 c, ReagentHolder h)
        {
            if (h == null) return;
            foreach (ReagentAmount a in h.List.ToArray()) AddLiquid(c, a.id, a.amount);
            if (LiquidsChanged != null) LiquidsChanged();
        }

        static void RecolorLiquid(LiquidTile t)
        {
            Color c = new Color(0f, 0f, 0f, 0f);
            float n = 0f;
            foreach (KeyValuePair<string, float> kv in t.R)
            {
                ReagentDef d = Chem.Get(kv.Key);
                Color rc = kv.Key == Chem.Water ? new Color(0.35f, 0.6f, 0.85f) : d != null ? d.Tint : Color.gray;
                c += rc * kv.Value;
                n += kv.Value;
            }
            t.Color = n > 0f ? c / n : Color.gray;
        }

        bool LiquidOpen(int x, int y)
        {
            if (!Map.InBounds(x, y) || Map.IsSolid(x, y)) return false;
            DoorState d = Map.DoorAt(x, y);
            return d == null || d.Open || d.Gone;
        }

        static readonly int[] LDx = { 1, -1, 0, 0 }, LDy = { 0, 0, 1, -1 };

        void TickLiquids(float dt)
        {
            // the floods pour
            for (int k = floods.Count - 1; k >= 0; k--)
            {
                KeyValuePair<int, float> f = floods[k];
                Int2 c = Map.FromIndex(f.Key);
                AddLiquid(c, Chem.Water, 60f * dt);
                if (f.Value - dt <= 0f) floods.RemoveAt(k); else floods[k] = new KeyValuePair<int, float>(f.Key, f.Value - dt);
            }
            if (Liquids.Count == 0) return;
            liquidTimer -= dt;
            if (liquidTimer > 0f) return;
            liquidTimer = 0.25f;
            // spread: each tile gives a quarter of the height difference to each lower open neighbour
            List<KeyValuePair<int, LiquidTile>> cells = new List<KeyValuePair<int, LiquidTile>>(Liquids);
            List<KeyValuePair<int, float>> moves = new List<KeyValuePair<int, float>>();
            foreach (KeyValuePair<int, LiquidTile> kv in cells)
            {
                LiquidTile t = kv.Value;
                if (t.Total < 1f) continue;
                Int2 c = Map.FromIndex(kv.Key);
                moves.Clear();
                float give = 0f;
                for (int d = 0; d < 4; d++)
                {
                    int nx = c.x + LDx[d], ny = c.y + LDy[d];
                    if (!LiquidOpen(nx, ny)) continue;
                    int j = Map.Index(nx, ny);
                    if (Map.File.turfKind[j] == StationFile.TurfSpace) { moves.Add(new KeyValuePair<int, float>(j, t.Total * 0.2f)); give += t.Total * 0.2f; continue; }   // out into space
                    LiquidTile o;
                    float oh = Liquids.TryGetValue(j, out o) ? o.Total : 0f;
                    float diff = t.Total - oh;
                    if (diff < 2f) continue;   // a film does not run
                    float m = diff * 0.25f * (t.Total < 10f ? 0.5f : 1f);
                    moves.Add(new KeyValuePair<int, float>(j, m));
                    give += m;
                }
                if (give <= 0f) continue;
                if (give > t.Total * 0.8f) { float s = t.Total * 0.8f / give; for (int k = 0; k < moves.Count; k++) moves[k] = new KeyValuePair<int, float>(moves[k].Key, moves[k].Value * s); give = t.Total * 0.8f; }
                float frac = give / t.Total;
                List<KeyValuePair<string, float>> parts = new List<KeyValuePair<string, float>>(t.R);
                foreach (KeyValuePair<int, float> mv in moves)
                {
                    Int2 to = Map.FromIndex(mv.Key);
                    float share = mv.Value / t.Total;
                    if (Map.File.turfKind[mv.Key] == StationFile.TurfSpace) continue;
                    foreach (KeyValuePair<string, float> p in parts) AddLiquid(to, p.Key, p.Value * share);
                }
                foreach (KeyValuePair<string, float> p in parts) t.R[p.Key] = p.Value * (1f - frac);
                t.Total *= 1f - frac;
            }
            // drains and drying: floor drains and open scrubber grates drink, thin puddles evaporate (LIQUID_GROUP_DECAY)
            liquidEvapTimer -= 0.25f;
            bool evap = liquidEvapTimer <= 0f;
            if (evap) liquidEvapTimer = 3f;
            List<int> gone = null;
            foreach (KeyValuePair<int, LiquidTile> kv in Liquids)
            {
                LiquidTile t = kv.Value;
                Int2 c = Map.FromIndex(kv.Key);
                float take = 0f;
                if (IsDrainAt(c)) take += 25f * 0.25f;
                if (evap && t.Total < 6f) take += 1f;
                if (take > 0f && t.Total > 0f)
                {
                    float k2 = Mathf.Max(0f, t.Total - take) / t.Total;
                    List<string> keys = new List<string>(t.R.Keys);
                    foreach (string r in keys) t.R[r] *= k2;
                    t.Total *= k2;
                }
                if (t.Total < 0.2f) { if (gone == null) gone = new List<int>(); gone.Add(kv.Key); }
                else RecolorLiquid(t);
                // fuel and plasma on the floor catch from fire on the tile
                if (Atmos.Fire[kv.Key] > 0f)
                {
                    float burn = 0f, f;
                    if (t.R.TryGetValue(Chem.Fuel, out f)) burn += f;
                    if (t.R.TryGetValue("/datum/reagent/toxin/plasma", out f)) burn += f;
                    if (burn > 1f)
                    {
                        Atmos.AddGas(kv.Key, 0f, 0f, 0f, Mathf.Min(burn, 10f) * 0.4f, 900f);
                        Atmos.Ignite(kv.Key, 1000f);
                        if (t.R.ContainsKey(Chem.Fuel)) t.R[Chem.Fuel] = Mathf.Max(0f, t.R[Chem.Fuel] - 2f);
                        t.Total = 0f; foreach (float v in t.R.Values) t.Total += v;
                    }
                }
            }
            if (gone != null) foreach (int i in gone) Liquids.Remove(i);
            // people in it: slowed, wet, and under water they cannot breathe
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon) continue;
                float h = LiquidHeightAt(c.Cell);
                int st = LiquidState(h);
                c.LiquidSlow = st >= 4 ? 1.6f : st == 3 ? 1f : st == 2 ? 0.3f : 0f;
                if (st >= 5 && !c.Lying && !HasInternals(c)) c.Oxy += 4f * 0.25f;
                if (st >= 1 && c.Lying && !HasInternals(c) && h >= LiquidAnkles) c.Oxy += 2f * 0.25f;   // face down in it
            }
            if (LiquidsChanged != null) LiquidsChanged();
        }

        bool IsDrainAt(Int2 c)
        {
            foreach (int k in Map.ObjectsAt(c.x, c.y))
            {
                if (Map.Removed[k]) continue;
                string t = Map.File.objects[k].type;
                if (t != null && (t.Contains("/drain") || t.StartsWith("/obj/machinery/atmospherics/components/unary/vent_scrubber"))) return true;
            }
            return false;
        }

        bool HasInternals(CrewMember c)
        {
            ItemEntity mask;
            if (!c.Worn.TryGetValue("mask", out mask) || mask == null) return false;
            foreach (ItemEntity e in c.AllItems()) if (e.Def.type.StartsWith("/obj/item/tank") && e.On) return true;
            return false;
        }

        /// <summary>The flood event: a water main bursts in a hallway and pours for a minute (WhiteMoon liquids).</summary>
        public Int2 StartFlood(Int2 at)
        {
            if (!Map.InBounds(at.x, at.y)) return at;
            floods.Add(new KeyValuePair<int, float>(Map.Index(at.x, at.y), 60f));
            StationArea a = Map.AreaAt(at.x, at.y);
            Announce("Прорыв водопровода: " + (a != null ? a.name : "станция") + ". Вода прибывает — инженерам перекрыть, уборщикам откачать!");
            Sfx("hiss", new Vector2(at.x + 0.5f, at.y + 0.5f));
            return at;
        }
    }
}
