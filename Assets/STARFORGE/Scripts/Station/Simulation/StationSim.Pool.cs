using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// BM pools (code/modules/pool):
    ///  • /turf/open/pool tiles (Tools/import_station.py "pool") hold water drawn as the "bottom" and "top" overlays; the
    ///    bots keep off them (hazard);
    ///  • falling in (Entered): on a ladder tile nothing happens; into water, a mask over the mouth means a 2 s knockdown,
    ///    otherwise 6 s, 5 oxygen damage and a cough; into a drained pool a helmet with more than 20 melee armour means
    ///    4 s, otherwise 75 % 7 brute and 8 s, 25 % 15 brute to the head and 20 s. Wading on costs 1 stamina a tile;
    ///  • getting out (Exit): only from a ladder tile, or after climbing at the edge for 2 s (MouseDrop_T do_mob 20);
    ///    ladders also take a swimmer out and a dry person in (attack_hand);
    ///  • the pool controller (SSfastprocess, 0.2 s) links every orthogonally joined pool tile in range and the nearest
    ///    drain and filter; while powered and not drained it warms (+20 K to 323 K) or cools (−20 K to 274 K) swimmers
    ///    at its temperature (frigid −60 K, scalding +50 K to 500 K need the safeties off), drowns swimmers who rest
    ///    (4 oxygen a tick awake, 9 unconscious), and every 0.5 s gives each swimmer 0.5 u of each pool reagent they have
    ///    less than 5 u of. A container feeds it (up to 100 u, the old contents cleared; reagents under 10 u rejected);
    ///  • the drain empties or refills the pool over 75 fast ticks (15 s; draining pulls swimmers in and hurts legs
    ///    beside it) when the controller's safeties allow it; idle drains pull small items within 2 tiles, tiny ones into
    ///    the filter, whose contents come out on a click.
    /// The diving board, the shark filter (emag), mist and the pool's colour by its reagents are not here yet.
    /// </summary>
    public partial class StationSim
    {
        public const int PoolFrigid = 1, PoolCool = 2, PoolNormal = 3, PoolWarm = 4, PoolScalding = 5;

        public class PoolState
        {
            public Machine Controller, Drain, Filter;
            public readonly List<int> Cells = new List<int>();
            public readonly HashSet<int> CellSet = new HashSet<int>();   // linked_turfs (a later controller may own them)
            public int Temperature = PoolNormal;
            public bool Drained, Drainable, TemperatureUnlocked;
            public bool DrainActive, Filling;
            public int CyclesLeft;
            public readonly ReagentHolder Chem = new ReagentHolder(1000f);
            public readonly List<ItemEntity> FilterItems = new List<ItemEntity>();
        }

        readonly HashSet<int> poolCells = new HashSet<int>();
        readonly Dictionary<int, PoolState> poolOf = new Dictionary<int, PoolState>();
        readonly Dictionary<int, int[]> poolWater = new Dictionary<int, int[]>();   // tile → its bottom and top overlays
        public readonly List<PoolState> Pools = new List<PoolState>();
        readonly Dictionary<CrewMember, Int2> poolLast = new Dictionary<CrewMember, Int2>();
        readonly Dictionary<CrewMember, float> poolClimb = new Dictionary<CrewMember, float>();
        float poolFast, poolOsmosis, poolSlow;

        public bool IsPool(Int2 c) { return Map.InBounds(c.x, c.y) && poolCells.Contains(Map.Index(c.x, c.y)); }
        public PoolState PoolAt(Int2 c) { PoolState p; return Map.InBounds(c.x, c.y) && poolOf.TryGetValue(Map.Index(c.x, c.y), out p) ? p : null; }
        public PoolState PoolOfController(Machine m) { return Pools.Find(p => p.Controller == m); }
        public bool Swimming(CrewMember c) { return IsPool(c.Cell); }
        bool PoolFilled(Int2 c) { PoolState p = PoolAt(c); return p == null || !p.Drained; }
        bool PoolLadderAt(Int2 c) { foreach (int k in Map.ObjectsAt(c.x, c.y)) if (!Map.Removed[k] && Map.File.objects[k].type == "/obj/structure/pool/ladder") return true; return false; }

        void InitPools()
        {
            StationFile f = Map.File;
            if (f.pool == null || f.pool.Length == 0) return;
            foreach (int i in f.pool) { poolCells.Add(i); Map.SetHazard(i, true); }
            StructureTemplate bottom = TemplateFor("/obj/effect/overlay/water|bottom"), top = TemplateFor("/obj/effect/overlay/water/top|top");
            foreach (int i in f.pool)
            {
                Int2 c = Map.FromIndex(i);
                int a = -1, b = -1;
                if (bottom != null) a = Map.AddObject(new StationObject { type = "/obj/effect/overlay/water", kind = "decal", name = "вода", s = bottom.s, layer = 4.1f, x = c.x, y = c.y });
                if (top != null) b = Map.AddObject(new StationObject { type = "/obj/effect/overlay/water/top", kind = "decal", name = "вода", s = top.s, layer = 3.9f, x = c.x, y = c.y });
                poolWater[i] = new[] { a, b };
            }
            if (objIntegrity != null && objIntegrity.Length < Map.File.objects.Length) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            // scan_things: drain and filter within 25 tiles, then a flood fill of the pool tiles in range
            foreach (Machine m in machinesByClass("pool_controller"))
            {
                PoolState p = new PoolState { Controller = m };
                p.Drain = NearestMachine("pool_drain", m, 25);
                p.Filter = NearestMachine("pool_filter", m, 25);
                List<int> seeds = new List<int>();
                for (int dy = -25; dy <= 25; dy++)
                    for (int dx = -25; dx <= 25; dx++)
                    {
                        int x = m.X + dx, y = m.Y + dy;
                        if (Map.InBounds(x, y) && poolCells.Contains(Map.Index(x, y))) seeds.Add(Map.Index(x, y));
                    }
                if (p.Drain != null && IsPool(new Int2(p.Drain.X, p.Drain.Y))) seeds.Add(Map.Index(p.Drain.X, p.Drain.Y));
                HashSet<int> seen = new HashSet<int>();
                Queue<int> q = new Queue<int>();
                foreach (int s in seeds) if (seen.Add(s)) q.Enqueue(s);
                while (q.Count > 0)
                {
                    int i = q.Dequeue();
                    p.Cells.Add(i);
                    p.CellSet.Add(i);
                    poolOf[i] = p;   // T.controller: the last controller to scan it
                    Int2 c = Map.FromIndex(i);
                    foreach (int d in new[] { 1, 2, 4, 8 })
                    {
                        Int2 v = DirVec(d), n = new Int2(c.x + v.x, c.y + v.y);
                        if (!Map.InBounds(n.x, n.y)) continue;
                        int j = Map.Index(n.x, n.y);
                        if (poolCells.Contains(j) && seen.Add(j)) q.Enqueue(j);
                    }
                }
                Pools.Add(p);
            }
        }

        Machine NearestMachine(string cls, Machine from, int range)
        {
            Machine best = null;
            int bd = int.MaxValue;
            foreach (Machine m in machinesByClass(cls))
            {
                int d = Mathf.Max(Mathf.Abs(m.X - from.X), Mathf.Abs(m.Y - from.Y));
                if (d <= range && d < bd) { bd = d; best = m; }
            }
            return best;
        }

        void SetPoolWater(PoolState p, bool filled)
        {
            foreach (int i in p.Cells)
            {
                int[] o;
                if (!poolWater.TryGetValue(i, out o)) continue;
                foreach (int k in o)
                {
                    if (k < 0) continue;
                    Map.Removed[k] = !filled;
                }
                Int2 c = Map.FromIndex(i);
                Map.RecomputeCell(c.x, c.y);
                if (ObjectsChanged != null) ObjectsChanged(c);
            }
        }

        // ------------------------------------------------------------ swimmers

        /// <summary>turf/open/pool/Entered for someone coming in from dry land.</summary>
        void FallInPool(CrewMember c, Int2 at)
        {
            if (c.IsSilicon || PoolLadderAt(at)) return;   // robots do not swim; the ladder is the safe way in
            Vector2 pos = new Vector2(at.x + 0.5f, at.y + 0.5f);
            if (PoolFilled(at))
            {
                ItemEntity mask;
                if (c.Worn.TryGetValue("mask", out mask) && mask != null)
                {
                    Notice(c.FirstName + " падает в воду!", c);
                    Sfx("splash", pos);
                    c.Knockdown = Mathf.Max(c.Knockdown, 2f);
                    return;
                }
                c.Knockdown = Mathf.Max(c.Knockdown, 6f);
                c.Oxy += 5f;
                Emote(c, "кашляет.");
                Notice(c.FirstName + " падает в воду и нахлёбывается!", c);
                Sfx("splash", pos);
                return;
            }
            ItemEntity helm;
            bool helmet = c.Worn.TryGetValue("head", out helm) && helm != null && helm.Def.armor != null && helm.Def.armor.Length > 0 && helm.Def.armor[0] > 20;
            if (helmet) { Notice(c.FirstName + " падает в пустой бассейн, но шлем спасает!", c); c.Knockdown = Mathf.Max(c.Knockdown, 4f); Sfx("woodhit", pos); return; }
            if (Prob(75f))
            {
                Notice(c.FirstName + " падает в пустой бассейн!", c);
                c.Brute += 7f; c.Limb[1] += 7f;
                c.Knockdown = Mathf.Max(c.Knockdown, 8f);
                Sfx("woodhit", pos);
                return;
            }
            Notice(c.FirstName + " падает в пустой бассейн и разбивает голову!", c);
            c.Brute += 15f; c.Limb[0] += 15f;
            c.Knockdown = Mathf.Max(c.Knockdown, 20f);
            Sfx("woodhit", pos);
            Sfx("crack1", pos);
        }

        /// <summary>Entered / Exit for everyone each tick: falling in, wading, and the edge that holds you in.</summary>
        void TickSwimmers(float dt)
        {
            foreach (CrewMember c in Crew)
            {
                if (c.InTransit || c.Cryo) { poolLast.Remove(c); continue; }
                Int2 now = c.Cell, last;
                if (!poolLast.TryGetValue(c, out last)) { poolLast[c] = now; continue; }
                if (now == last) continue;
                bool was = IsPool(last), isNow = IsPool(now);
                if (!was && isNow) { FallInPool(c, now); poolLast[c] = now; continue; }
                if (was && isNow)
                {
                    if (PoolFilled(now) && !c.IsSilicon) { c.StaminaLoss += 1f; Sfx("slosh", c.Position); }
                    poolLast[c] = now;
                    continue;
                }
                if (was && !isNow)
                {
                    // Exit: a human gets out by the ladder, or climbs the edge for 2 s
                    if (c.IsSilicon || c.Dead || PoolLadderAt(last)) { poolClimb.Remove(c); poolLast[c] = now; continue; }
                    float t;
                    poolClimb.TryGetValue(c, out t);
                    t += dt;
                    if (t >= 2f)
                    {
                        poolClimb.Remove(c);
                        Notice(c.FirstName + " выбирается из бассейна.", c);
                        poolLast[c] = now;
                        continue;
                    }
                    poolClimb[c] = t;
                    c.Position = new Vector2(last.x + 0.5f, last.y + 0.5f);   // held back at the edge
                    if (c.IsPlayer && t <= dt + 0.001f) Notice("Вы выбираетесь из бассейна…", c);
                    continue;
                }
                poolLast[c] = now;
            }
        }

        /// <summary>A pool ladder clicked: a swimmer on its tile climbs out, someone dry climbs in.</summary>
        public string UsePoolLadder(CrewMember c, Int2 ladder, int dir)
        {
            if (dir != 1 && dir != 2 && dir != 4 && dir != 8) dir = 4;   // ladder dir = EAST
            Int2 v = DirVec(dir);
            if (IsPool(c.Cell))
            {
                if (c.Cell != ladder) return "Подплывите к лестнице.";
                Int2 o = new Int2(ladder.x - v.x, ladder.y - v.y);
                if (Map.IsSolid(o.x, o.y)) return "Выйти некуда.";
                c.Position = new Vector2(o.x + 0.5f, o.y + 0.5f);
                poolLast[c] = o;
                return "Вы вылезаете из бассейна.";
            }
            Int2 into = new Int2(ladder.x + v.x, ladder.y + v.y);
            if (!IsPool(into)) into = ladder;
            c.Position = new Vector2(into.x + 0.5f, into.y + 0.5f);
            poolLast[c] = into;   // in by the ladder: no fall
            return "Вы спускаетесь в бассейн.";
        }

        // ------------------------------------------------------------ the controller

        public static string PoolTempName(int t) { return t == PoolFrigid ? "ледяная" : t == PoolCool ? "прохладная" : t == PoolNormal ? "обычная" : t == PoolWarm ? "тёплая" : "кипяток"; }

        public string PoolTemp(Machine m, int delta)
        {
            PoolState p = PoolOfController(m);
            if (p == null) return null;
            int to = p.Temperature + delta;
            // CanUpTemp / CanDownTemp: warm and cool are the ends unless the safeties are off
            if (to > (p.TemperatureUnlocked ? PoolScalding : PoolWarm) || to < (p.TemperatureUnlocked ? PoolFrigid : PoolCool)) return "Дальше нельзя: предохранители.";
            p.Temperature = to;
            Sfx("button", m.Center);
            return "Вода: " + PoolTempName(to) + ".";
        }

        /// <summary>controller/attackby(reagent_containers): the old contents go, up to 100 u comes in, under 10 u is rejected.</summary>
        public string FeedPool(CrewMember c, Machine m, ItemEntity held)
        {
            PoolState p = PoolOfController(m);
            if (p == null) return null;
            ReagentHolder h = HolderOf(held);
            if (h == null) return null;
            if (h.Total <= 0f) return m.Name + " недовольно пищит и отвергает пустую ёмкость.";
            p.Chem.Clear();
            h.TransferTo(p.Chem, 100f);   // max_beaker_transfer
            List<string> kept = new List<string>(), rejected = new List<string>();
            foreach (ReagentAmount a in p.Chem.List.ToArray())
            {
                ReagentDef d = Chem.Get(a.id);
                string n = d != null ? d.name : a.id;
                if (a.amount >= 10f) kept.Add(n); else { p.Chem.Remove(a.id, a.amount); rejected.Add(n); }
            }
            Sfx("drink", m.Center);
            return "Машина с хлюпаньем всасывает содержимое." + (kept.Count > 0 ? " В бассейне: " + string.Join(", ", kept.ToArray()) + "." : "") + (rejected.Count > 0 ? " Отвергнуто (меньше 10 ед.): " + string.Join(", ", rejected.ToArray()) + "." : "");
        }

        /// <summary>AltClick: all reagents out.</summary>
        public string ClearPool(Machine m) { PoolState p = PoolOfController(m); if (p == null) return null; p.Chem.Clear(); return "Реагенты удалены."; }

        /// <summary>"Activate Drain": 75 fast ticks of draining, or of refilling a drained pool.</summary>
        public string PoolDrain(Machine m)
        {
            PoolState p = PoolOfController(m);
            if (p == null || p.Drain == null) return "Слив не подключён.";
            if (!p.Drainable) return "Слив заблокирован предохранителями.";
            if (p.DrainActive) return "Слив уже работает.";
            p.DrainActive = true;
            p.Filling = p.Drained;
            p.CyclesLeft = 75;
            p.Temperature = PoolNormal;
            return p.Filling ? "Бассейн наполняется." : "Бассейн сливается!";
        }

        void TickPools(float dt)
        {
            if (Pools.Count == 0) return;
            TickSwimmers(dt);
            poolFast += dt;
            poolOsmosis += dt;
            poolSlow += dt;
            bool osmosis = poolOsmosis >= 0.5f;   // reagent_tick_interval 5
            if (osmosis) poolOsmosis = 0f;
            bool slow = poolSlow >= 2f;
            if (slow) poolSlow = 0f;
            while (poolFast >= 0.2f)
            {
                poolFast -= 0.2f;
                foreach (PoolState p in Pools)
                {
                    if (p.DrainActive) DrainCycle(p);
                    if (p.Drained || !Powered(p.Controller)) continue;
                    foreach (CrewMember c in Crew)
                    {
                        if (c.Dead || c.InTransit || !Map.InBounds(c.Cell.x, c.Cell.y)) continue;
                        PoolState at;
                        if (!poolOf.TryGetValue(Map.Index(c.Cell.x, c.Cell.y), out at) || at != p) continue;
                        switch (p.Temperature)
                        {
                            case PoolScalding: c.BodyTemp = Mathf.Min(c.BodyTemp + 50f, Mathf.Max(c.BodyTemp, 500f)); break;
                            case PoolWarm: if (c.BodyTemp < 323.15f) c.BodyTemp = Mathf.Min(c.BodyTemp + 20f, 323.15f); break;
                            case PoolCool: if (c.BodyTemp > 274.15f) c.BodyTemp = Mathf.Max(c.BodyTemp - 20f, 274.15f); break;
                            case PoolFrigid: c.BodyTemp -= 60f; break;
                        }
                        if (c.IsSilicon || HasTrait(c, "NOBREATH")) continue;
                        if (c.Resting) c.Oxy += c.CanAct ? 4f : 9f;   // drownee.resting && !internal
                    }
                }
            }
            foreach (PoolState p in Pools)
            {
                if (osmosis && !p.Drained && Powered(p.Controller) && p.Chem.Total > 0f)
                    foreach (CrewMember c in Crew)
                    {
                        if (c.Dead || c.IsSilicon || !Map.InBounds(c.Cell.x, c.Cell.y)) continue;
                        if (!p.CellSet.Contains(Map.Index(c.Cell.x, c.Cell.y))) continue;   // process_reagents: every linked turf
                        ReagentHolder b = Blood(c);
                        foreach (ReagentAmount a in p.Chem.List.ToArray())
                            if (b.Amount(a.id) < 5f) b.Add(a.id, 0.5f, b.Temperature);   // osmosis
                    }
                if (slow && !p.DrainActive && p.Drain != null && p.Filter != null) DrainSuction(p);
            }
        }

        void DrainCycle(PoolState p)
        {
            Machine d = p.Drain;
            if (p.CyclesLeft-- > 0)
            {
                if (p.CyclesLeft % 10 == 0) Sfx(p.Filling ? "fillingwatter" : "pooldrain", d.Center);
                if (p.Filling) return;
                // draining: swimmers pulled in every third tick, legs caught beside it
                foreach (CrewMember c in Crew)
                {
                    if (c.Dead || !Map.InBounds(c.Cell.x, c.Cell.y)) continue;
                    PoolState at;
                    if (!poolOf.TryGetValue(Map.Index(c.Cell.x, c.Cell.y), out at) || at != p) continue;
                    int dist = Mathf.Max(Mathf.Abs(c.Cell.x - d.X), Mathf.Abs(c.Cell.y - d.Y));
                    if (dist > 6) continue;
                    if (p.CyclesLeft % 3 == 0 && dist > 0)
                    {
                        Int2 step = new Int2(c.Cell.x + System.Math.Sign(d.X - c.Cell.x), c.Cell.y + System.Math.Sign(d.Y - c.Cell.y));
                        if (!Map.IsSolid(step.x, step.y)) { c.Position = new Vector2(step.x + 0.5f, step.y + 0.5f); poolLast[c] = step; }
                    }
                    if (dist <= 1 && !c.IsSilicon)
                    {
                        if (c.Knockdown > 0f || c.Resting) { c.Brute += 2f; c.Limb[1] += 2f; }
                        else { int leg = Prob(50f) ? 4 : 5; c.Brute += 2.5f; c.Limb[leg] += 2.5f; }
                        if (c.IsPlayer && p.CyclesLeft % 5 == 0) Notice("Ваши ноги затягивает в слив!", c);
                    }
                }
                return;
            }
            p.DrainActive = false;
            p.Drained = !p.Filling;
            SetPoolWater(p, !p.Drained);
            p.Filling = p.Drained;
        }

        /// <summary>The idle drain: small items within 2 tiles step toward it, tiny ones on it go into the filter.</summary>
        void DrainSuction(PoolState p)
        {
            Machine d = p.Drain;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    Int2 c = new Int2(d.X + dx, d.Y + dy);
                    List<ItemEntity> l = ItemsAt(c);
                    if (l == null) continue;
                    foreach (ItemEntity e in l.ToArray())
                    {
                        if (e.Def.wclass > 2) continue;
                        if (dx == 0 && dy == 0)
                        {
                            if (e.Def.wclass <= 1) { RemoveFromCell(e); p.FilterItems.Add(e); e.Pos = p.Filter.Center; }
                            continue;
                        }
                        MoveItemTo(e, new Int2(c.x - System.Math.Sign(dx), c.y - System.Math.Sign(dy)));
                    }
                }
        }

        /// <summary>filter/attack_hand: what it caught comes out.</summary>
        public string SearchPoolFilter(CrewMember c, Machine m)
        {
            PoolState p = Pools.Find(x => x.Filter == m);
            if (p == null || p.FilterItems.Count == 0) return "Вы обыскиваете фильтр. Пусто.";
            int n = p.FilterItems.Count;
            foreach (ItemEntity e in p.FilterItems) { e.Pos = m.Center; AddToCell(e); }
            p.FilterItems.Clear();
            return "Вы обыскиваете фильтр: " + n + " предм. на полу.";
        }
    }
}
