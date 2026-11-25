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
            float hs = gr.Next(0, 5000), ts = gr.Next(0, 5000), ms = gr.Next(0, 5000);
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
                    bool mountain = height > pt.mountain && !near[r];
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
                    int ti = PickWeighted(gr, b.turfW);
                    int kind = b.turfKind[ti];
                    if (near[r] && kind != 0)
                    {
                        // the clearing round the home: dry ground
                        int dry = System.Array.IndexOf(b.turfKind, 0);
                        if (dry >= 0) { ti = dry; kind = 0; }
                    }
                    f.turfKind[i] = StationFile.TurfFloor;
                    f.turfSprite[i] = b.turfs[ti];
                    if (kind == 1) { lavaSet.Add(i); planetSet.Add(i); continue; }
                    if (lavaWorld) planetSet.Add(i); else planetGround.Add(i);
                    if (kind == 2 || near[r]) continue;   // nothing grows in the water; the clearing stays clear
                    // flora (Celadon populate_turf: flora_spawn_chance %), thinned a little for a smaller map
                    if (b.flora.Length > 0 && gr.NextDouble() * 100.0 < b.floraChance * 0.6 && planetFlora.Count < 5000)
                    {
                        int fi = PickWeighted(gr, b.floraW);
                        planetFlora.Add(new StationObject
                        {
                            x = x, y = y, s = b.flora[fi], px = b.floraPx[fi], py = b.floraPy[fi], layer = b.floraDense[fi] ? 4.5f : 3.1f,
                            dense = b.floraDense[fi], kind = "object", type = b.floraType[fi], name = FloraName(b.floraType[fi]), dir = 2
                        });
                        continue;
                    }
                    // creatures (mob_spawn_chance %; hostile ones keep 12 tiles apart)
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
