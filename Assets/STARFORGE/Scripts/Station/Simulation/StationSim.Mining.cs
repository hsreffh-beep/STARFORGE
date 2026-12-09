using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class OreDef { public string type, name, refined, material, scan; public float points, spread; }
    [Serializable] public class OreSpawn { public string ore; public int weight; }
    [Serializable] public class PickDef { public string type; public float speed; public int range; }
    [Serializable] public class MiningPrize { public string name, item; public int cost; }

    [Serializable]
    class MiningFile
    {
        public OreDef[] ores = new OreDef[0];
        public OreSpawn[] spawn = new OreSpawn[0];
        public int chance = 13;
        public PickDef[] picks = new PickDef[0];
        public MiningPrize[] prizes = new MiningPrize[0];
    }

    /// <summary>BM mining data (Tools/import_mining.py).</summary>
    public static class Mining
    {
        static MiningFile data;
        static MiningFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/mining");
                data = t != null ? JsonUtility.FromJson<MiningFile>(t.text) : new MiningFile();
                return data;
            }
        }
        public static OreDef[] Ores { get { return Data.ores; } }
        public static OreSpawn[] Spawn { get { return Data.spawn; } }
        public static int Chance { get { return Data.chance; } }
        public static MiningPrize[] Prizes { get { return Data.prizes; } }
        public static OreDef Ore(string type) { return Array.Find(Data.ores, o => o.type == type); }
        public static PickDef Pick(string type)
        {
            PickDef best = null;
            foreach (PickDef p in Data.picks) if (Kitchen.IsA(type, p.type) && (best == null || p.type.Length > best.type.Length)) best = p;
            return best;
        }
    }

    /// <summary>Ore in a rock tile: the type and how much falls out (BM mineralType, mineralAmt).</summary>
    public class OreVein { public OreDef Ore; public int Amount; }

    /// <summary>
    /// Mining after BM: the asteroid's rock carries ore by /turf/closed/mineral/random (13 % of rock, weighted by type, 1–5
    /// pieces, veins spreading into the neighbours by the ore's spreadChance); a pick or drill takes 40 ds × toolspeed to
    /// dig a rock out and drops its ore; the ore redemption machine smelts ore into the silo (a sheet's 2000 units per piece)
    /// and banks points × point_upgrade for the miner to claim on an ID card; the equipment vendor sells BM's prize list for
    /// those points; the mining shuttle flies between the dock and the asteroid; a mining scanner shows ore within 7 tiles.
    /// </summary>
    public partial class StationSim
    {
        public readonly Dictionary<int, OreVein> Minerals = new Dictionary<int, OreVein>();
        readonly HashSet<int> caveRock = new HashSet<int>(), caveEdge = new HashSet<int>();
        public float OrmPoints;                    // banked by the ore redemption machine, claimed with an ID
        public const float PointUpgrade = 1f;       // 0.65 + 0.35 × laser rating
        public const float DigDeciseconds = 40f;    // use_tool(src, user, 40) × toolspeed

        public bool HasCave { get { return Map.File.asteroid != null && Map.File.asteroid.x >= 0; } }
        public bool IsCaveEdge(int i) { return caveEdge.Contains(i); }
        public bool IsMineralRock(Int2 cell) { return Map.InBounds(cell.x, cell.y) && caveRock.Contains(Map.Index(cell.x, cell.y)) && Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall; }
        public Vector2 CavePad { get { StationAsteroid a = Map.File.asteroid; return new Vector2(a.padX + 0.5f, a.padY + 0.5f); } }
        public Vector2 MiningDock { get { StationAsteroid a = Map.File.asteroid; return new Vector2(a.dockX + 0.5f, a.dockY + 0.5f); } }
        public bool InCave(Vector2 p) { StationAsteroid a = Map.File.asteroid; return HasCave && p.x >= a.x && p.x < a.x + a.w && p.y >= a.y && p.y < a.y + a.h; }

        void InitMining()
        {
            Minerals.Clear();
            Gibtonite.Clear();
            caveRock.Clear();
            caveEdge.Clear();
            if (!HasCave) return;
            StationAsteroid a = Map.File.asteroid;
            foreach (int i in a.rock) caveRock.Add(i);
            foreach (int i in a.edge) caveEdge.Add(i);
            int total = 0;
            foreach (OreSpawn s in Mining.Spawn) total += s.weight;
            if (total == 0) return;
            // mineral/random/Initialize: prob(mineralChance) → pickweight, rand(1, 5) pieces, then Spread_Vein
            // the levels' rock (Lavaland, the xenoarch cave) rolls on its own dice: the shift's own are left as they were
            System.Random lr = new System.Random(Seed * 31 + 5);
            foreach (int i in a.rock)
            {
                bool level = i / Map.Width >= SpaceHeight;
                if (Minerals.ContainsKey(i) || (level ? (float)lr.NextDouble() : Random01) * 100f >= Mining.Chance) continue;
                int roll = level ? lr.Next(total + GibtoniteWeight) : rng.Next(total + GibtoniteWeight);
                if (roll >= total) { Gibtonite[i] = new GibDeposit { Stage = GibStage.Unstruck, DetTime = level ? lr.Next(8, 11) : rng.Next(8, 11) }; continue; }   // /turf/closed/mineral/gibtonite = 4
                OreDef ore = null;
                foreach (OreSpawn s in Mining.Spawn) { roll -= s.weight; if (roll < 0) { ore = Mining.Ore(s.ore); break; } }
                if (ore == null) continue;
                Minerals[i] = new OreVein { Ore = ore, Amount = level ? lr.Next(1, 6) : rng.Next(1, 6) };   // the levels' own dice
                int x = i % Map.Width, y = i / Map.Width;
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int j = Map.Index(x + d.x, y + d.y);
                    if (caveRock.Contains(j) && !Minerals.ContainsKey(j) && (level ? (float)lr.NextDouble() : Random01) * 100f < ore.spread) Minerals[j] = new OreVein { Ore = ore, Amount = 3 };   // Change_Ore keeps mineralAmt 3
                }
            }
        }

        /// <summary>Seconds to dig a rock with this tool (BM 40 ds × toolspeed; no pick, no dig).</summary>
        public static float DigSeconds(ItemEntity tool)
        {
            if (tool == null || tool.Def.tool != "mining") return -1f;
            PickDef p = Mining.Pick(tool.Def.type);
            return Mathf.Max(0.2f, DigDeciseconds * (p != null ? p.speed : 1f) / 10f);
        }

        /// <summary>BM gets_drilled: the ore falls out and the rock becomes asteroid floor (with the cave's air, like a planet's).</summary>
        public string Dig(CrewMember c, Int2 cell)
        {
            if (!IsMineralRock(cell)) return null;
            bool gibDug;
            string gib = DrillGibtonite(c, cell, out gibDug);
            if (gib != null && !gibDug) return gib;   // the reaction started, or the deposit blew up
            int i = Map.Index(cell.x, cell.y);
            OreVein v;
            Minerals.TryGetValue(i, out v);
            Minerals.Remove(i);
            caveRock.Remove(i);
            SetTurf(cell, StationFile.TurfFloor, false);
            StationAsteroid a = Map.File.asteroid;
            if (a.floorSprites.Length > 0) Map.File.turfSprite[i] = a.floorSprites[Random01 < 0.2f && a.floorSprites.Length > 1 ? 1 + rng.Next(a.floorSprites.Length - 1) : 0];
            Atmos.InitTile(i, false, false);
            if (!OnStation(cell.x, cell.y))
            {
                if (cell.y >= SpaceHeight) { Atmos.O2[i] = 10.4f; Atmos.N2[i] = 19f; Atmos.CO2[i] = 3.8f; Atmos.Temp[i] = 317f; }   // Lavaland: the planet's air
                else { Atmos.O2[i] = 0f; Atmos.N2[i] = 0f; Atmos.Temp[i] = AtmosGrid.TCMB; }                                    // an asteroid in open space: airless
            }
            Map.RecomputeCell(cell.x, cell.y);
            if (ObjectsChanged != null) ObjectsChanged(cell);
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            Sfx("picaxe", at);
            Effect("shards", at, at, new Color(0.45f, 0.38f, 0.32f), 0.6f);
            // BM volcanic rock: /turf/closed/mineral/strange among its minerals (Splurt) - a strange rock for the xenoarchaeologists
            if (v == null && cell.y >= SpaceHeight && Random01 < 0.08f && Content.Item("/obj/item/strangerock") != null)
            {
                SpawnItem(Content.Item("/obj/item/strangerock"), at, true);
                return "Из породы выпадает странный камень.";
            }
            if (gib != null) return gib;
            if (v == null) return "Камень раскрошился.";
            ItemDef od = Content.Item(v.Ore.type);
            if (od == null) return null;
            ItemEntity ore = SpawnItem(od, at, true);
            ore.Amount = v.Amount;
            return "Из породы выпадает руда: " + v.Ore.name + " ×" + v.Amount + ".";
        }

        public static bool IsOre(ItemDef d) { return d.type.StartsWith("/obj/item/stack/ore/") && Mining.Ore(d.type) != null; }

        /// <summary>BM ore_redemption smelt_ore: every ore piece is a sheet's worth in the silo and its points × point_upgrade.</summary>
        public string SmeltOre(CrewMember c, List<ItemEntity> ores)
        {
            int pieces = 0;
            float pts = 0f;
            foreach (ItemEntity e in ores)
            {
                OreDef o = Mining.Ore(e.Def.type);
                if (o == null || string.IsNullOrEmpty(o.material)) continue;
                int n = Mathf.Max(1, e.Amount);
                int have;
                Silo.TryGetValue(o.material, out have);
                Silo[o.material] = have + n * 2000;   // MINERAL_MATERIAL_AMOUNT
                pts += o.points * PointUpgrade * n;
                pieces += n;
                Destroy(e);
            }
            if (pieces == 0) return "Печь принимает только руду.";
            OrmPoints += pts;
            Sfx("juicer", c.Position);
            return "Переплавлено " + pieces + " ед. руды в силос; на счету печи " + Mathf.FloorToInt(OrmPoints) + " очков (+" + Mathf.FloorToInt(pts) + ").";
        }

        /// <summary>All the ore someone carries (hands, backpack, worn bags).</summary>
        public List<ItemEntity> OreOn(CrewMember c)
        {
            List<ItemEntity> l = new List<ItemEntity>();
            foreach (ItemEntity e in c.AllItems()) if (IsOre(e.Def)) l.Add(e);
            return l;
        }

        /// <summary>Swipe an ID at the redemption machine: its banked points go onto the card.</summary>
        public string ClaimPoints(CrewMember c)
        {
            ItemEntity id = c.IdCard;
            if (id == null) return "Нужна ID-карта, чтобы забрать очки.";
            int p = Mathf.FloorToInt(OrmPoints);
            if (p <= 0) return "На счету печи нет очков.";
            id.MiningPoints += p;
            OrmPoints -= p;
            return "На карту зачислено " + p + " очков (всего " + id.MiningPoints + ").";
        }

        public string BuyMiningPrize(CrewMember c, MiningPrize prize, Vector2 at)
        {
            ItemEntity id = c.IdCard;
            if (id == null) return "Нужна ID-карта с очками шахтёра.";
            if (id.MiningPoints < prize.cost) return "Не хватает очков: нужно " + prize.cost + ", на карте " + id.MiningPoints + ".";
            ItemDef d = Content.Item(prize.item);
            if (d == null) return "Этого нет в наличии.";
            id.MiningPoints -= prize.cost;
            ItemEntity e = SpawnItem(d, at + new Vector2(0f, -0.6f), true);
            Give(c, e);
            Sfx("vend", at);
            return "Выдано: " + prize.name + " (осталось " + id.MiningPoints + " очков).";
        }

        /// <summary>The mining shuttle: between the station dock and the asteroid pad (with anyone the pilot carries or pulls).</summary>
        public string FlyMiningShuttle(CrewMember c)
        {
            if (!HasCave) return "Шаттлу некуда лететь.";
            ShuttleCraft home = ShuttleOfKind("mining");
            if (home != null && RouteBusy(home)) return "Шаттл в пути.";
            ShuttleCraft docked = home != null ? RouteHere(home) : null;
            // An occupied dock determines the direction, including the xenoarch dock outside the mining area.
            bool toCave = Aboard(c, docked) ? docked == home : !InCave(c.Position);
            Vector2 to = toCave ? CavePad : MiningDock;
            to = MiningShuttleFlies(home, c, toCave, to);   // the shuttle itself leaves its dock, or comes back to it (StationSim.Shuttles)
            ShuttleMove(c, to);
            Sfx("blastdoor", to);
            return toCave ? "Шаттл садится у шахтёрской станции на Лаваленде." : "Шаттл пристыковывается к станции.";
        }

        void ShuttleMove(CrewMember c, Vector2 to)
        {
            c.Position = to;
            c.Velocity = Vector2.zero;
            c.Travelling = false;
            c.Path.Clear();
            if (c.Carrying != null) c.Carrying.Position = to;
            if (c.Grabbing != null) c.Grabbing.Position = to + new Vector2(0f, -0.6f);
        }

        /// <summary>BM mining scanner: carried, it shows the ore in the rock within 7 tiles.</summary>
        public static bool HasMiningScanner(CrewMember c)
        {
            foreach (ItemEntity e in c.AllItems())
                if (e.Def.type.StartsWith("/obj/item/mining_scanner") || e.Def.type.StartsWith("/obj/item/t_scanner/adv_mining_scanner")) return true;
            return false;
        }

        // ------------------------------------------------------------ bot miners

        /// <summary>A shaft miner's trip: shuttle out, dig ore (tunnelling towards the nearest vein), shuttle back, smelt, claim.</summary>
        void TickMiningTrip(CrewMember c, Objective o, float dt)
        {
            o.Age += dt;
            switch (o.Stage)
            {
                case 0:   // to the dock and off
                    if (InCave(c.Position)) { o.Stage = 1; o.Timer = 150f; return; }
                    if ((MiningDock - c.Position).magnitude > 1.5f)
                    {
                        if (!c.Travelling && !PathTo(c, Cell(MiningDock))) { Finish(c); return; }
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    FlyMiningShuttle(c);
                    if (!InCave(c.Position)) return;
                    o.Stage = 1;
                    o.Timer = 150f;
                    return;
                case 1:   // dig until the bag is full or the time is up
                    o.Timer -= dt;
                    int carried = 0;
                    foreach (ItemEntity e in OreOn(c)) carried += Mathf.Max(1, e.Amount);
                    // ore at the feet and on the tiles around (looked up by tile, not over every item on the station)
                    for (int ody = -1; ody <= 1; ody++)
                        for (int odx = -1; odx <= 1; odx++)
                        {
                            List<ItemEntity> here = ItemsAt(new Int2(c.Cell.x + odx, c.Cell.y + ody));
                            if (here == null) continue;
                            foreach (ItemEntity e in here.ToArray())
                                if (e.Holder == null && e.Container == null && IsOre(e.Def) && (e.Pos - c.Position).magnitude < 1.4f) { Give(c, e); carried += e.Amount; }
                        }
                    if (o.Timer <= 0f || carried >= 20) { o.Stage = 2; c.Travelling = false; return; }
                    if (c.Travelling) { if (FollowPath(c, BotSpeed, dt)) c.Travelling = false; return; }
                    if (o.Search > 0f)
                    {
                        o.Search -= dt;   // digging
                        c.Velocity = Vector2.zero;
                        if (o.Search <= 0f) Dig(c, o.Goal);
                        return;
                    }
                    Int2 stand, rock;
                    if (!NextDig(c, out stand, out rock)) { o.Stage = 2; return; }
                    if (stand != c.Cell && !PathTo(c, stand)) { o.Stage = 2; return; }
                    o.Goal = rock;
                    o.Search = DigDeciseconds / 10f;   // a standard pickaxe
                    c.SetFacing(new Vector2(rock.x - stand.x, rock.y - stand.y));
                    return;
                case 2:   // back to the pad and home
                    if (!InCave(c.Position)) { o.Stage = 3; return; }
                    if ((CavePad - c.Position).magnitude > 1.5f)
                    {
                        if (!c.Travelling && !PathTo(c, Cell(CavePad))) { ShuttleMove(c, CavePad); return; }
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    FlyMiningShuttle(c);
                    if (InCave(c.Position)) return;
                    o.Stage = 3;
                    return;
                case 3:   // to the redemption machine: smelt and claim
                    Vector2 orm = OreRedemptionSpot();
                    if ((orm - c.Position).magnitude > 1.6f)
                    {
                        if (!c.Travelling && !PathTo(c, Cell(orm))) { Finish(c); return; }
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    List<ItemEntity> ores = OreOn(c);
                    if (ores.Count > 0) SmeltOre(c, ores);
                    ClaimPoints(c);
                    Finish(c);
                    return;
            }
        }

        /// <summary>The rock to dig next: a reachable vein, or the frontier rock that tunnels towards the nearest one.</summary>
        bool NextDig(CrewMember c, out Int2 stand, out Int2 rock)
        {
            stand = c.Cell; rock = c.Cell;
            StationAsteroid a = Map.File.asteroid;
            Dictionary<int, int> dist = new Dictionary<int, int>();
            Queue<Int2> q = new Queue<Int2>();
            q.Enqueue(c.Cell);
            dist[Map.Index(c.Cell.x, c.Cell.y)] = 0;
            float best = float.MaxValue;
            Int2[] dirs = { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) };
            EnsureOreDistance();
            while (q.Count > 0)
            {
                Int2 p = q.Dequeue();
                int dp = dist[Map.Index(p.x, p.y)];
                if (dp > NextDigReach) continue;   // the rock to dig is near: no walk across the whole planet's tunnels
                foreach (Int2 d in dirs)
                {
                    Int2 n = new Int2(p.x + d.x, p.y + d.y);
                    if (n.x < a.x || n.y < a.y || n.x >= a.x + a.w || n.y >= a.y + a.h) continue;
                    int ni = Map.Index(n.x, n.y);
                    if (IsMineralRock(n))
                    {
                        if (Gibtonite.ContainsKey(ni)) continue;   // the bot's scanner shows gibtonite: dig round it
                        float score = dp + NearestOre(n) * 3f;
                        if (score < best) { best = score; stand = p; rock = n; }
                        continue;
                    }
                    if (dist.ContainsKey(ni) || !Map.Passable(n.x, n.y, c.Access) || Map.Hazard(n.x, n.y)) continue;   // round the lava
                    dist[ni] = dp + 1;
                    q.Enqueue(n);
                }
            }
            return best < float.MaxValue;
        }

        const int NextDigReach = 40;
        int[] oreDist;
        int oreDistVeins = -1;

        /// <summary>The distance (in tiles, Manhattan, up to 60) from every tile of the asteroid area to the nearest vein:
        /// a two-pass distance transform, redone only when a vein is dug out or found (the bots asked every vein for every
        /// rock before: half a second on Lavaland).</summary>
        void EnsureOreDistance()
        {
            if (oreDist != null && oreDistVeins == Minerals.Count) return;
            oreDistVeins = Minerals.Count;
            StationAsteroid a = Map.File.asteroid;
            int w = Map.Width, n = w * Map.Height;
            if (oreDist == null || oreDist.Length != n) oreDist = new int[n];
            for (int y = a.y; y < a.y + a.h; y++) for (int x = a.x; x < a.x + a.w; x++) oreDist[x + y * w] = 60;
            foreach (int k in Minerals.Keys) if (k >= 0 && k < n) oreDist[k] = 0;
            for (int y = a.y; y < a.y + a.h; y++)
                for (int x = a.x; x < a.x + a.w; x++)
                {
                    int i = x + y * w, v = oreDist[i];
                    if (x > a.x) v = Mathf.Min(v, oreDist[i - 1] + 1);
                    if (y > a.y) v = Mathf.Min(v, oreDist[i - w] + 1);
                    oreDist[i] = v;
                }
            for (int y = a.y + a.h - 1; y >= a.y; y--)
                for (int x = a.x + a.w - 1; x >= a.x; x--)
                {
                    int i = x + y * w, v = oreDist[i];
                    if (x < a.x + a.w - 1) v = Mathf.Min(v, oreDist[i + 1] + 1);
                    if (y < a.y + a.h - 1) v = Mathf.Min(v, oreDist[i + w] + 1);
                    oreDist[i] = v;
                }
        }

        float NearestOre(Int2 from)
        {
            EnsureOreDistance();
            int i = from.x + from.y * Map.Width;
            return i >= 0 && i < oreDist.Length ? oreDist[i] : 60f;
        }

        Vector2 ormSpot = new Vector2(-1f, -1f);

        /// <summary>The floor in front of the ore redemption machine.</summary>
        public Vector2 OreRedemptionSpot()
        {
            if (ormSpot.x >= 0f) return ormSpot;
            foreach (StationObject o in Map.File.objects)
                if (o.type != null && o.type.StartsWith("/obj/machinery/mineral/ore_redemption"))
                {
                    for (int r = 1; r <= 2 && ormSpot.x < 0f; r++)
                        for (int dy = -r; dy <= r && ormSpot.x < 0f; dy++)
                            for (int dx = -r; dx <= r && ormSpot.x < 0f; dx++)
                                if (Map.Passable(o.x + dx, o.y + dy, null) && Map.File.turfKind[Map.Index(o.x + dx, o.y + dy)] == StationFile.TurfFloor) ormSpot = new Vector2(o.x + dx + 0.5f, o.y + dy + 0.5f);
                    break;
                }
            return ormSpot;
        }

        /// <summary>Between shifts at the dock, now and then a miner sets out.</summary>
        void MinerWork(CrewMember c, float dt)
        {
            if (!HasCave || c.IsPlayer || Random01 > dt * 0.03f) return;
            SetObjective(c, new Objective { Kind = ObjKind.Mining, Text = "летит на астероид", Timer = 400f }, CrewActivity.Working);
        }
    }
}
