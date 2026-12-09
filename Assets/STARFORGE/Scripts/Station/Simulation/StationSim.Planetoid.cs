using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The planetoid: a world of its own rolled anew every shift by Celadon / Shiptest's planet generator
    /// (code/datums/mapgen/planetary/_PlanetGenerator.dm, data from Tools/import_planets.py):
    ///   - the planet type by weight: an ocean world like Earth, jungle, snow, desert, red rock or lava;
    ///   - for each tile three perlin fields (height, heat, humidity, zoomed to the planet's perlin_zoom): below the
    ///     mountain height the surface biome of the heat band (coldest / cold / warm / temperate / hot / hottest) and the
    ///     humidity band, above it a cave biome, its rock from a cellular automaton (45 % closed, birth 4, death 3);
    ///   - the biome's ground (weighted; lava burns, water is shallow), its flora (each tile by flora_spawn_chance;
    ///     trees dense), its creatures (each tile by mob_spawn_chance, hostile ones 12 tiles apart) plus animals of
    ///     the same climate from BlueMoon (game to hunt);
    ///   - the planet's air: breathable on the green worlds, cold on snow, thin and hot in the desert, Lavaland's on lava.
    /// The hermit's home in the middle (BM spacehermit.dmm, laid by import_station) is kept and a clearing made round it.
    /// </summary>
    public partial class StationSim
    {
        public StationPlanetType Planet;
        public StationSector PlanetSector;
        public int PlanetFloraCount, PlanetFaunaCount;
        readonly List<int> planetGround = new List<int>();
        readonly List<KeyValuePair<Vector2, string>> planetMobs = new List<KeyValuePair<Vector2, string>>();
        readonly List<StationObject> planetFlora = new List<StationObject>();
        readonly Dictionary<int, string> planetStep = new Dictionary<int, string>();
        /// <summary>The planetoid's rock tiles drawn with the world's own smoothed rock (not the asteroid's).</summary>
        public readonly HashSet<int> PlanetRock = new HashSet<int>();
        readonly HashSet<int> planetWater = new HashSet<int>();

        /// <summary>The planet's own BM edge decals between grounds; off where the renderer draws its own ground
        /// transitions (Unity 7: TileArt blends every pair of grounds, these would square off the border tiles).</summary>
        public static bool BmGroundEdges = false;

        public bool IsPlanetWater(Int2 c) { return Map.InBounds(c.x, c.y) && planetWater.Contains(c.x + c.y * Map.Width); }   // the planetoid's ground: its footsteps

        /// <summary>Forces the next shift's planet type (admin panel, tests); null rolls it.</summary>
        public static string NextPlanet;

        static int PickWeighted(System.Random r, int[] w)
        {
            int total = 0;
            for (int i = 0; i < w.Length; i++) total += Mathf.Max(0, w[i]);
            if (total <= 0) return w.Length > 0 ? r.Next(w.Length) : -1;
            int k = r.Next(total);
            for (int i = 0; i < w.Length; i++) { k -= Mathf.Max(0, w[i]); if (k < 0) return i; }
            return w.Length - 1;
        }

        /// <summary>A weighted pick by a value 0..1 (a noise field: neighbouring tiles get the same ground, in patches).</summary>
        static int PickBy(float u, int[] w)
        {
            int total = 0;
            for (int i = 0; i < w.Length; i++) total += Mathf.Max(0, w[i]);
            if (total <= 0 || w.Length == 0) return 0;
            float k = Mathf.Clamp01(u) * total;
            for (int i = 0; i < w.Length; i++) { k -= Mathf.Max(0, w[i]); if (k < 0f) return i; }
            return w.Length - 1;
        }

        static int HeatBand(float heat)
        {
            // Celadon get_biome: 0-0.2 coldest, -0.4 cold, -0.6 warm, -0.65 temperate, -0.8 hot, hottest
            return heat < 0.2f ? 0 : heat < 0.4f ? 1 : heat < 0.6f ? 2 : heat < 0.65f ? 3 : heat < 0.8f ? 4 : 5;
        }

        static int HumidityBand(float h) { return Mathf.Clamp((int)(h * 5f), 0, 4); }

        /// <summary>Unity's perlin sits around 0.5 (most of it 0.2-0.8); stretched to Celadon's rust-g noise range.</summary>
        static float Noise(float x, float y) { return Mathf.Clamp01((Mathf.PerlinNoise(x, y) - 0.5f) * 1.6f + 0.5f); }

        void GeneratePlanetoid(StationSector s, System.Random gr, HashSet<int> rockSet, HashSet<int> lavaSet, HashSet<int> planetSet)
        {
            StationFile f = Map.File;
            StationPlanets P = f.planets;
            if (P == null || P.types == null || P.types.Length == 0) return;
            Dictionary<string, StationBiome> biomes = new Dictionary<string, StationBiome>();
            foreach (StationBiome b in P.biomes) biomes[b.id] = b;
            int[] tw = new int[P.types.Length];
            for (int i = 0; i < tw.Length; i++) tw[i] = P.types[i].weight;
            StationPlanetType pt = null;
            if (!string.IsNullOrEmpty(NextPlanet)) pt = System.Array.Find(P.types, t => t.id == NextPlanet);
            if (pt == null) pt = P.types[PickWeighted(gr, tw)];
            Planet = pt;
            PlanetSector = s;
            s.name = pt.name;
            s.desc = pt.desc;
            int W = Map.Width;
            int planetArea = System.Array.FindIndex(f.areas, a => a.path == "/area/starforge/planetoid");
            if (planetArea < 0) return;
            int x0 = s.x + 1, y0 = s.y + 1, x1 = s.x + s.w - 1, y1 = s.y + s.h - 1;
            int rw = x1 - x0, rh = y1 - y0;
            // the home and what stands round it stay; a clearing of 4 tiles round it
            bool[] keep = new bool[rw * rh];
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * W;
                    if (f.area[i] != planetArea) keep[(x - x0) + (y - y0) * rw] = true;
                }
            bool[] near = Grow(keep, rw, rh, 4);
            bool[] homeZone = Grow(keep, rw, rh, 11);   // open sky round the home: no caves or mountains on the doorstep
            bool[] treeFree = Grow(keep, rw, rh, 5);    // no tree crown over the home's roof
            // the cave automaton (Celadon cnoise: initial_closed_chance 45, 20 rounds, birth 4, death 3)
            bool[] closed = new bool[rw * rh];
            for (int k = 0; k < closed.Length; k++) closed[k] = gr.NextDouble() < 0.45;
            for (int round = 0; round < 8; round++)
            {
                bool[] next = new bool[closed.Length];
                for (int y = 0; y < rh; y++)
                    for (int x = 0; x < rw; x++)
                    {
                        int n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                int ax = x + dx, ay = y + dy;
                                if (ax < 0 || ay < 0 || ax >= rw || ay >= rh || closed[ax + ay * rw]) n++;
                            }
                        bool c = closed[x + y * rw];
                        next[x + y * rw] = c ? n >= 3 : n > 4;
                    }
                closed = next;
            }
            float zoom = Mathf.Max(12f, pt.zoom * 0.55f);   // a smaller world than Celadon's 255: the same variety in it
            float hs = gr.Next(0, 5000), ts = gr.Next(0, 5000), ms = gr.Next(0, 5000), gs = gr.Next(0, 5000);
            bool[] dense = new bool[rw * rh];
            int rockSprite = f.asteroid != null ? f.asteroid.rockSprite : -1;
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            bool lavaWorld = pt.air == "lava";
            List<Vector2> hostile = new List<Vector2>();
            int[] extraW = pt.extraMobW ?? new int[0];
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * W, r = (x - x0) + (y - y0) * rw;
                    if (keep[r]) continue;
                    float dx_ = (x + gr.Next(-1, 2)) / zoom, dy_ = (y + gr.Next(-1, 2)) / zoom;
                    float height = Noise(dx_ + ms, dy_ + ms), heat = Noise(dx_ + ts, dy_ + ts), hum = Noise(dx_ + hs, dy_ + hs);
                    // the world's rim: mountains rise toward the edge (no ground running into the void)
                    int edge = Mathf.Min(Mathf.Min(x - x0, x1 - 1 - x), Mathf.Min(y - y0, y1 - 1 - y));
                    if (edge < 9) height += (9 - edge) * 0.06f + (float)gr.NextDouble() * 0.04f;
                    bool mountain = (height > pt.mountain || edge < 3) && !homeZone[r];
                    if (edge < 3) closed[r] = true;
                    string bid;
                    if (!mountain) bid = pt.table.Length >= 30 ? pt.table[HeatBand(heat) * 5 + HumidityBand(hum)] : null;
                    else bid = pt.cave.Length >= 20 ? pt.cave[Mathf.Clamp((int)(heat * 4f), 0, 3) * 5 + HumidityBand(hum)] : null;
                    StationBiome b;
                    if (string.IsNullOrEmpty(bid) || !biomes.TryGetValue(bid, out b) || b.turfs.Length == 0) continue;
                    lavaSet.Remove(i);
                    planetSet.Remove(i);
                    if (smooth) f.turfSmooth[i] = -1;
                    if (mountain && closed[r] && rockSprite >= 0)
                    {
                        f.turfKind[i] = StationFile.TurfWall; f.turfSprite[i] = rockSprite;
                        rockSet.Add(i);
                        continue;
                    }
                    rockSet.Remove(i);
                    int ti = PickBy(Noise(x / 5.5f + gs, y / 5.5f + gs) * 0.85f + (float)gr.NextDouble() * 0.15f, b.turfW);   // the ground in patches
                    int kind = b.turfKind[ti];
                    if (near[r] && kind != 0)
                    {
                        // the clearing round the home: dry ground
                        int dry = System.Array.IndexOf(b.turfKind, 0);
                        if (dry >= 0) { ti = dry; kind = 0; }
                    }
                    f.turfKind[i] = StationFile.TurfFloor;
                    f.turfSprite[i] = b.turfs[ti];
                    if (b.turfStep != null && ti < b.turfStep.Length) planetStep[i] = b.turfStep[ti];
                    if (kind == 1) { lavaSet.Add(i); planetSet.Add(i); continue; }
                    if (lavaWorld) planetSet.Add(i); else planetGround.Add(i);
                    if (kind == 2) planetWater.Add(i);
                    if (kind == 2) continue;   // nothing grows in the water
                    // flora (Celadon populate_turf: flora_spawn_chance %), thinned a little for a smaller map
                    if (b.flora.Length > 0 && gr.NextDouble() * 100.0 < b.floraChance * (near[r] ? 0.35 : 0.75) && planetFlora.Count < 6000)
                    {
                        int fi = PickWeighted(gr, b.floraW);
                        if (near[r] && b.floraDense[fi]) continue;   // the doorstep: grass, flowers and stones, no trees
                        // trees keep a tile apart (a wood you can walk through)
                        if (b.floraDense[fi])
                        {
                            if (treeFree[r]) continue;
                            bool crowd = false;
                            for (int ny = -1; ny <= 1 && !crowd; ny++)
                                for (int nx = -1; nx <= 1 && !crowd; nx++)
                                {
                                    int ax = (x - x0) + nx, ay = (y - y0) + ny;
                                    if (ax >= 0 && ay >= 0 && ax < rw && ay < rh && dense[ax + ay * rw]) crowd = true;
                                }
                            if (crowd) continue;
                            dense[r] = true;
                        }
                        planetFlora.Add(new StationObject
                        {
                            x = x, y = y, s = b.flora[fi], px = b.floraPx[fi], py = b.floraPy[fi], layer = b.floraDense[fi] ? 4.5f : 3.1f,
                            dense = b.floraDense[fi], kind = "object", type = b.floraType[fi], name = FloraName(b.floraType[fi]), dir = 2
                        });
                        continue;
                    }
                    // creatures (mob_spawn_chance %; hostile ones keep 12 tiles apart)
                    if (near[r]) continue;
                    if (gr.NextDouble() * 100.0 < b.mobChance * 0.25 && planetMobs.Count < 70)
                    {
                        string mob = null;
                        if (extraW.Length > 0 && (b.mobs.Length == 0 || gr.NextDouble() < 0.4)) mob = pt.extraMobs[PickWeighted(gr, extraW)];
                        else if (b.mobs.Length > 0) mob = b.mobs[PickWeighted(gr, b.mobW)];
                        if (mob == null) continue;
                        Vector2 at = new Vector2(x + 0.5f, y + 0.5f);
                        bool fierce = mob.Contains("/hostile/") && !mob.Contains("/retaliate/");
                        if (fierce && hostile.Exists(h => (h - at).sqrMagnitude < 144f)) continue;
                        if (fierce) hostile.Add(at);
                        planetMobs.Add(new KeyValuePair<Vector2, string>(at, mob));
                    }
                }
            // trails out of the home: four paths through any rock, so the hermit is never walled in
            int kx0 = int.MaxValue, ky0 = int.MaxValue, kx1 = int.MinValue, ky1 = int.MinValue;
            for (int y = 0; y < rh; y++) for (int x = 0; x < rw; x++) if (keep[x + y * rw]) { kx0 = Mathf.Min(kx0, x); ky0 = Mathf.Min(ky0, y); kx1 = Mathf.Max(kx1, x); ky1 = Mathf.Max(ky1, y); }
            if (kx0 <= kx1)
            {
                int cxk = (kx0 + kx1) / 2 + x0, cyk = (ky0 + ky1) / 2 + y0;
                int[][] dirs = { new[] { 1, 0, kx1 + x0 + 1, cyk }, new[] { -1, 0, kx0 + x0 - 1, cyk }, new[] { 0, 1, cxk, ky1 + y0 + 1 }, new[] { 0, -1, cxk, ky0 + y0 - 1 } };
                foreach (int[] d in dirs)
                {
                    int px = d[2], py = d[3], ground = -1;
                    for (int step = 0; step < 34; step++, px += d[0], py += d[1])
                        for (int side = -1; side <= 1; side++)
                        {
                            int tx = px + (d[0] == 0 ? side : 0), ty = py + (d[1] == 0 ? side : 0);
                            if (tx <= x0 + 2 || ty <= y0 + 2 || tx >= x1 - 3 || ty >= y1 - 3) continue;
                            int ti = tx + ty * W;
                            if (f.area[ti] != planetArea) continue;
                            if (f.turfKind[ti] == StationFile.TurfFloor && !lavaSet.Contains(ti)) { if (ground < 0) ground = f.turfSprite[ti]; continue; }
                            if (ground < 0) continue;
                            f.turfKind[ti] = StationFile.TurfFloor; f.turfSprite[ti] = ground;
                            rockSet.Remove(ti); lavaSet.Remove(ti); planetSet.Remove(ti);
                            if (lavaWorld) planetSet.Add(ti); else if (!planetGround.Contains(ti)) planetGround.Add(ti);
                        }
                }
            }
            // ground meeting ground: a smoothing ground's border tile shows the neighbour's ground under its own edge
            // (Celadon grass over sand, snow over ice...), the edge drawn as a decal over the neighbour's ground
            if (BmGroundEdges && P.edges != null && P.edges.Length > 0)
            {
                Dictionary<int, StationEdgeSet> edgeOf = new Dictionary<int, StationEdgeSet>();
                foreach (StationEdgeSet es in P.edges) edgeOf[es.full] = es;
                Dictionary<int, int> prio = new Dictionary<int, int>();
                for (int k = 0; k < P.prioFull.Length && k < P.prioValue.Length; k++) prio[P.prioFull[k]] = P.prioValue[k];
                int[] orig = (int[])f.turfSprite.Clone();
                for (int y = s.y + 1; y < s.y + s.h - 1; y++)
                    for (int x = s.x + 1; x < s.x + s.w - 1; x++)
                    {
                        int i = x + y * W;
                        StationEdgeSet es;
                        if (f.area[i] != planetArea || f.turfKind[i] != StationFile.TurfFloor || lavaSet.Contains(i) || !edgeOf.TryGetValue(orig[i], out es)) continue;
                        int me = orig[i];
                        System.Func<int, int, bool> same = (ax, ay) => { int j = ax + ay * W; return f.turfKind[j] != StationFile.TurfFloor || orig[j] == me; };
                        bool n = same(x, y + 1), so = same(x, y - 1), e = same(x + 1, y), w = same(x - 1, y);
                        int m = (n ? 1 : 0) | (so ? 2 : 0) | (e ? 4 : 0) | (w ? 8 : 0);
                        if (n && e && same(x + 1, y + 1)) m |= 16;
                        if (so && e && same(x + 1, y - 1)) m |= 32;
                        if (so && w && same(x - 1, y - 1)) m |= 64;
                        if (n && w && same(x - 1, y + 1)) m |= 128;
                        if (m == 255) continue;
                        int edge = -1;
                        for (int k = 0; k < es.masks.Length; k++) if (es.masks[k] == m) { edge = es.sprites[k]; break; }
                        if (edge < 0) continue;
                        // the ground underneath: the commonest other ground round it
                        Dictionary<int, int> votes = new Dictionary<int, int>();
                        int under = -1, best = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int j = (x + dx) + (y + dy) * W;
                                if ((dx == 0 && dy == 0) || f.turfKind[j] != StationFile.TurfFloor || orig[j] == me) continue;
                                int v; votes.TryGetValue(orig[j], out v); votes[orig[j]] = ++v;
                                if (v > best) { best = v; under = orig[j]; }
                            }
                        if (under < 0) continue;
                        int pu;
                        if (prio.TryGetValue(under, out pu) && pu >= es.prio) continue;   // the lower ground keeps its square; the higher one draws its edge over it
                        f.turfSprite[i] = under;
                        // a tg smoothing state is 70x70 with its edges hanging 19 pixels over the neighbours: centred on the tile
                        float hang = edge < f.sprites.Length ? -(f.sprites[edge].w - 32) * 0.5f : 0f;
                        planetFlora.Add(new StationObject { x = x, y = y, s = edge, px = hang, py = hang, layer = 2.05f, kind = "decal", type = "/turf/edge", name = "", dir = 2 });
                    }
            }
            // the map's walkability follows the new ground: rock is solid, cleared ground open (StationMap's cache)
            for (int y = s.y; y < s.y + s.h; y++)
                for (int x = s.x; x < s.x + s.w; x++)
                    if (Map.InBounds(x, y)) Map.RecomputeCell(x, y);
            // the world's own rock, smoothed by its neighbours (tg SMOOTH_BITMASK | SMOOTH_BORDER: the map's edge joins)
            if (pt.rockMask != null && pt.rockMask.Length > 0)
            {
                Dictionary<int, int> byMask = new Dictionary<int, int>();
                for (int k = 0; k < pt.rockMask.Length && k < pt.rockSprite.Length; k++) byMask[pt.rockMask[k]] = pt.rockSprite[k];
                int lone = byMask.ContainsKey(0) ? byMask[0] : pt.rockSprite[0];
                for (int y = s.y; y < s.y + s.h; y++)
                    for (int x = s.x; x < s.x + s.w; x++)
                    {
                        int i = x + y * W;
                        if (f.area[i] != planetArea || f.turfKind[i] != StationFile.TurfWall || !rockSet.Contains(i)) continue;
                        bool n = SolidAt(x, y + 1), so = SolidAt(x, y - 1), e = SolidAt(x + 1, y), w = SolidAt(x - 1, y);
                        int m = (n ? 1 : 0) | (so ? 2 : 0) | (e ? 4 : 0) | (w ? 8 : 0);
                        if (n && e && SolidAt(x + 1, y + 1)) m |= 16;
                        if (so && e && SolidAt(x + 1, y - 1)) m |= 32;
                        if (so && w && SolidAt(x - 1, y - 1)) m |= 64;
                        if (n && w && SolidAt(x - 1, y + 1)) m |= 128;
                        int spr;
                        f.turfSprite[i] = byMask.TryGetValue(m, out spr) ? spr : lone;
                        PlanetRock.Add(i);
                    }
            }
        }

        bool SolidAt(int x, int y)
        {
            if (!Map.InBounds(x, y)) return true;
            return Map.File.turfKind[x + y * Map.Width] == StationFile.TurfWall;
        }

        static string FloraName(string type)
        {
            if (type.Contains("/tree")) return type.Contains("palm") ? "пальма" : type.Contains("pine") ? "сосна" : type.Contains("cactus") ? "кактус" : type.Contains("dead") ? "сухое дерево" : "дерево";
            if (type.Contains("/rock")) return "камень";
            if (type.Contains("grass")) return "трава";
            if (type.Contains("flowers")) return "цветы";
            if (type.Contains("shroom")) return "грибы";
            if (type.Contains("cacti")) return "кактусы";
            if (type.Contains("spacevine")) return "лианы";
            if (type.Contains("drift")) return "плавник";
            return "куст";
        }

        /// <summary>After the map's machines and atmosphere: the planet's flora, animals and air.</summary>
        void InitPlanetoidLife()
        {
            if (Planet == null) return;
            Map.AddObjects(planetFlora);
            PlanetFloraCount = planetFlora.Count;
            planetFlora.Clear();
            foreach (KeyValuePair<Vector2, string> m in planetMobs)
                if (SpawnFauna(m.Value, m.Key) != null) PlanetFaunaCount++;
            planetMobs.Clear();
            SpawnZooAnimals();   // SierraBay12 petting zoo animals by climate (StationSim.Fauna)
            float o2 = 21.3f, n2 = 80f, co2 = 0f, t = 293f;
            switch (Planet.air)
            {
                case "jungle": t = 303f; break;
                case "cold": t = 248f; break;
                case "desert": o2 = 17f; n2 = 66f; t = 321f; break;
                case "thin": o2 = 12f; n2 = 44f; co2 = 6f; t = 284f; break;
            }
            foreach (int i in planetGround)
            {
                Atmos.InitTile(i, false, false);
                Atmos.O2[i] = o2; Atmos.N2[i] = n2; Atmos.CO2[i] = co2; Atmos.Temp[i] = t;
            }
        }
    }
}
