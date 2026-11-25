using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The planet and its caves rolled anew each shift (BM datum/map_generator/cave_generator and the Lavaland river
    /// spawner, the way SSmapping fills /area/lavaland/surface/outdoors/unexplored).
    ///   - Which tiles: open Lavaland ground (outdoors and unexplored) and the xenoarchaeology cave. Never within a few
    ///     tiles of a building, a door, an object or item placed by the map, a shuttle dock, a mob, a ladder or a level
    ///     point; never the sector's own edge.
    ///   - Rock or ground, by a cellular automaton: initial_closed_chance 45 %, then smoothing rounds in which rock with
    ///     fewer than death_limit 3 rock neighbours opens and ground with more than birth_limit 4 closes.
    ///   - On Lavaland, three or four lava rivers wind from one side of the ground to another (spawn_rivers). Each takes
    ///     the rock and ground under it.
    ///   - Connectivity: if rivers or rock cut a landing pad, the outposts or a ladder off from the rest, a basalt path is
    ///     cut through to join them. Miners still dig where they please; walkers are never stranded.
    ///   - The ore is rolled afterwards on the new rock, the planet's air on the new ground (InitMining, InitSectors).
    /// The shared arrays this changes (smoothing, lava, the planet's tiles, the cave rock) are copied for the shift first.
    /// </summary>
    public partial class StationSim
    {
        public int GeneratedCaveTiles, GeneratedLavaTiles, GeneratedJoins;

        /// <summary>Tests that do not look at the planet skip rolling it (the whole of Lavaland takes a while).</summary>
        public static bool SkipTerrain;

        void GenerateTerrain()
        {
            StationFile f = Map.File;
            if (f.asteroid == null || f.sectors == null) return;
            if (SkipTerrain) { FillLevelEdges(); return; }
            // the shift's own copies of what is shared with other shifts
            if (f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth = (int[])f.turfSmooth.Clone();
            f.lava = (int[])f.lava.Clone();
            f.planetary = (int[])f.planetary.Clone();
            f.asteroid = JsonUtility.FromJson<StationAsteroid>(JsonUtility.ToJson(f.asteroid));
            System.Random gr = new System.Random(Seed * 6113 + 29);
            HashSet<int> rock = new HashSet<int>(f.asteroid.rock);
            HashSet<int> lava = new HashSet<int>(f.lava);
            HashSet<int> planet = new HashSet<int>(f.planetary);
            foreach (StationSector s in f.sectors)
            {
                if (s.kind == "lavaland") GenerateRegion(s, gr, true, new[] { "/area/lavaland/surface/outdoors", "/area/lavaland/surface/outdoors/unexplored", "/area/lavaland/surface/outdoors/explored" }, rock, lava, planet);
                else if (s.kind == "xenoarch_cave") GenerateRegion(s, gr, false, null, rock, lava, planet);   // the dig cave; the outpost (kind xenoarch) is left as built
                else if (s.kind == "planetoid") GeneratePlanetoid(s, gr, rock, lava, planet);   // a new world each shift (StationSim.Planetoid)
            }
            FillLevelEdges();
            f.asteroid.rock = new List<int>(rock).ToArray();
            f.lava = new List<int>(lava).ToArray();
            f.planetary = new List<int>(planet).ToArray();
        }

        /// <summary>A mask grown by r tiles in every direction (a square max filter, rows then columns).</summary>
        static bool[] Grow(bool[] m, int w, int h, int r)
        {
            bool[] a = new bool[m.Length], b = new bool[m.Length];
            for (int y = 0; y < h; y++)
            {
                int last = -100000;
                for (int x = 0; x < w; x++) { if (m[x + y * w]) last = x; if (x - last <= r) a[x + y * w] = true; }
                last = 100000;
                for (int x = w - 1; x >= 0; x--) { if (m[x + y * w]) last = x; if (last - x <= r) a[x + y * w] = true; }
            }
            for (int x = 0; x < w; x++)
            {
                int last = -100000;
                for (int y = 0; y < h; y++) { if (a[x + y * w]) last = y; if (y - last <= r) b[x + y * w] = true; }
                last = 100000;
                for (int y = h - 1; y >= 0; y--) { if (a[x + y * w]) last = y; if (last - y <= r) b[x + y * w] = true; }
            }
            return b;
        }

        void GenerateRegion(StationSector s, System.Random gr, bool rivers, string[] areas, HashSet<int> rockSet, HashSet<int> lavaSet, HashSet<int> planetSet)
        {
            StationFile f = Map.File;
            int W = Map.Width;
            int x0 = s.x + 1, y0 = s.y + 1, x1 = s.x + s.w - 1, y1 = Mathf.Min(s.y + s.h - 1, Map.Height - 1);
            if (x1 - x0 < 8 || y1 - y0 < 8) return;
            int voidArea = System.Array.FindIndex(f.areas, a => a.path == "/area/starforge/void");
            // which tiles may change
            bool[] open = new bool[f.turfKind.Length];
            List<int> cand = new List<int>();
            Dictionary<string, int> rockSpr = new Dictionary<string, int>(), floorSpr = new Dictionary<string, int>(), lavaSpr = new Dictionary<string, int>();
            HashSet<int> hard = new HashSet<int>();
            foreach (StationShuttle sh in f.shuttles ?? new StationShuttle[0]) foreach (int c in sh.cells) hard.Add(c);
            foreach (StationItemSpawn it in f.items ?? new StationItemSpawn[0]) if (Map.InBounds(it.x, it.y)) hard.Add(Map.Index(it.x, it.y));
            foreach (StationMob mb in f.mobs ?? new StationMob[0]) if (Map.InBounds(mb.x, mb.y)) hard.Add(Map.Index(mb.x, mb.y));
            List<Int2> keys = new List<Int2>();
            foreach (StationLadder l in f.ladders ?? new StationLadder[0]) { keys.Add(new Int2(l.ax, l.ay)); keys.Add(new Int2(l.bx, l.by)); }
            foreach (StationNamedPoint q in f.levelPoints ?? new StationNamedPoint[0]) keys.Add(new Int2(q.x, q.y));
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * W;
                    string path = f.areas[f.area[i]].path;
                    bool allowed = areas == null ? f.area[i] != voidArea : System.Array.IndexOf(areas, path) >= 0;
                    if (!allowed) continue;
                    // the looks of this ground
                    string key = f.turfSprite[i].ToString();
                    if (lavaSet.Contains(i)) Bump(lavaSpr, key);
                    else if (f.turfKind[i] == StationFile.TurfWall) Bump(rockSpr, key);
                    else if (f.turfKind[i] == StationFile.TurfFloor) Bump(floorSpr, key);
                    open[i] = true;
                }
            int rockSprite = Top(rockSpr, f.asteroid.rockSprite), floorSprite = Top(floorSpr, -1), lavaSprite = Top(lavaSpr, -1);
            if (rockSprite < 0 || floorSprite < 0) return;
            // keep away from what the map built: buildings (3 tiles), placed things (2), ladders and level points (4).
            // Masks over the region, grown by a square max filter (a 9 x 9 look per tile was millions of lookups on Lavaland).
            int rw = x1 - x0, rh = y1 - y0;
            bool[] building = new bool[rw * rh], thing = new bool[rw * rh], keyM = new bool[rw * rh];
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * W, r = (x - x0) + (y - y0) * rw;
                    building[r] = !open[i] && f.area[i] != voidArea;
                    thing[r] = hard.Contains(i) || Map.ObjectsAt(x, y).Count > 0 || Map.DoorAt(x, y) != null;
                }
            foreach (Int2 k in keys) if (k.x >= x0 && k.x < x1 && k.y >= y0 && k.y < y1) keyM[(k.x - x0) + (k.y - y0) * rw] = true;
            building = Grow(building, rw, rh, 3);
            thing = Grow(thing, rw, rh, 2);
            keyM = Grow(keyM, rw, rh, 4);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * W, r = (x - x0) + (y - y0) * rw;
                    if (open[i] && !building[r] && !thing[r] && !keyM[r]) cand.Add(i);
                }
            if (cand.Count < 50) return;
            HashSet<int> region = new HashSet<int>(cand);
            // cellular automaton
            // on arrays over a frame one tile wider than the region: the tiles outside the candidates keep their own state
            int fw = rw + 2, fh = rh + 2;
            bool[] st = new bool[fw * fh], isCand = new bool[fw * fh];
            for (int y = 0; y < fh; y++)
                for (int x = 0; x < fw; x++)
                {
                    int mx = x0 - 1 + x, my = y0 - 1 + y;
                    st[x + y * fw] = !Map.InBounds(mx, my) || f.turfKind[mx + my * W] == StationFile.TurfWall;
                }
            foreach (int i in cand) { int fx = i % W - x0 + 1, fy = i / W - y0 + 1; isCand[fx + fy * fw] = true; st[fx + fy * fw] = gr.NextDouble() < 0.45; }
            bool[] nx2 = new bool[st.Length];
            for (int it = 0; it < 12; it++)
            {
                System.Array.Copy(st, nx2, st.Length);
                for (int y = 1; y < fh - 1; y++)
                    for (int x = 1; x < fw - 1; x++)
                    {
                        int k = x + y * fw;
                        if (!isCand[k]) continue;
                        int n = 0;
                        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx != 0 || dy != 0) && st[k + dx + dy * fw]) n++;
                        bool c = st[k];
                        if (c && n < 3) c = false;          // death_limit
                        else if (!c && n > 4) c = true;     // birth_limit
                        nx2[k] = c;
                    }
                bool[] sw = st; st = nx2; nx2 = sw;
            }
            Dictionary<int, bool> closed = new Dictionary<int, bool>(cand.Count);
            foreach (int i in cand) closed[i] = st[(i % W - x0 + 1) + (i / W - y0 + 1) * fw];
            // lava rivers
            HashSet<int> river = new HashSet<int>();
            if (rivers && lavaSprite >= 0)
            {
                int count = 3 + gr.Next(2);
                for (int r = 0; r < count; r++)
                {
                    int a = cand[gr.Next(cand.Count)], b = cand[gr.Next(cand.Count)];
                    int ax = a % W, ay = a / W, bx = b % W, by = b / W;
                    if (Mathf.Abs(ax - bx) + Mathf.Abs(ay - by) < 25) continue;
                    int cx = ax, cy = ay;
                    for (int step = 0; step < 400 && (cx != bx || cy != by); step++)
                    {
                        if (gr.NextDouble() < 0.65) { if (Mathf.Abs(bx - cx) > Mathf.Abs(by - cy)) cx += System.Math.Sign(bx - cx); else cy += System.Math.Sign(by - cy); }
                        else { int d = gr.Next(4); cx += d == 0 ? 1 : d == 1 ? -1 : 0; cy += d == 2 ? 1 : d == 3 ? -1 : 0; }
                        int width = gr.NextDouble() < 0.35 ? 1 : 0;
                        for (int dy = -width; dy <= width; dy++)
                            for (int dx = -width; dx <= width; dx++)
                            {
                                int j = (cx + dx) + (cy + dy) * W;
                                if (Map.InBounds(cx + dx, cy + dy) && region.Contains(j)) river.Add(j);
                            }
                    }
                }
            }
            // lay it down
            bool smooth = f.turfSmooth.Length == f.turfKind.Length;
            foreach (int i in cand)
            {
                bool wasPlanet = planetSet.Contains(i);
                lavaSet.Remove(i);
                if (river.Contains(i))
                {
                    f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = lavaSprite;
                    lavaSet.Add(i); rockSet.Remove(i);
                    if (wasPlanet || rivers) planetSet.Add(i);
                    GeneratedLavaTiles++;
                }
                else if (closed[i])
                {
                    f.turfKind[i] = StationFile.TurfWall; f.turfSprite[i] = rockSprite;
                    rockSet.Add(i); planetSet.Remove(i);
                }
                else
                {
                    f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = floorSprite;
                    rockSet.Remove(i);
                    if (wasPlanet || rivers) planetSet.Add(i);
                }
                if (smooth) f.turfSmooth[i] = -1;
                GeneratedCaveTiles++;
            }
            // nobody stranded: join the key places (ladders, level points, docks) through the new ground
            List<int> anchors = new List<int>();
            foreach (Int2 k in keys) if (k.x >= x0 && k.x < x1 && k.y >= y0 && k.y < y1) anchors.Add(StandNear(k, lavaSet));
            foreach (StationShuttle sh in f.shuttles ?? new StationShuttle[0])
                if (sh.cells.Length > 0) { Int2 c = Map.FromIndex(sh.cells[0]); if (c.x >= x0 && c.x < x1 && c.y >= y0 && c.y < y1) anchors.Add(StandNear(c, lavaSet)); }
            anchors.RemoveAll(a => a < 0);
            if (anchors.Count > 1)
            {
                HashSet<int> reach = Flood(anchors[0], x0, y0, x1, y1, lavaSet);
                for (int k = 1; k < anchors.Count; k++)
                {
                    if (reach.Contains(anchors[k])) continue;
                    List<int> path = CarvePath(anchors[k], reach, x0, y0, x1, y1, region, rockSet);
                    if (path == null) continue;
                    foreach (int i in path)
                        if ((region.Contains(i) || rockSet.Contains(i)) && (f.turfKind[i] == StationFile.TurfWall || lavaSet.Contains(i)))
                        {
                            f.turfKind[i] = StationFile.TurfFloor; f.turfSprite[i] = floorSprite;
                            rockSet.Remove(i); lavaSet.Remove(i);
                            if (rivers) planetSet.Add(i);
                            if (smooth) f.turfSmooth[i] = -1;
                            Int2 pc = Map.FromIndex(i); Map.RecomputeCell(pc.x, pc.y);
                        }
                    GeneratedJoins++;
                    reach = Flood(anchors[0], x0, y0, x1, y1, lavaSet);
                }
            }
            foreach (int i in cand) { Int2 c = Map.FromIndex(i); Map.RecomputeCell(c.x, c.y); }
        }

        /// <summary>How many of a level's key places (ladders, level points, docks) a walker cannot reach from the first one.</summary>
        public int TerrainCutOff(string sectorKind)
        {
            StationSector s = LevelOfKind(sectorKind);
            if (s == null) return 0;
            int x0 = s.x + 1, y0 = s.y + 1, x1 = s.x + s.w - 1, y1 = Mathf.Min(s.y + s.h - 1, Map.Height - 1);
            HashSet<int> lava = new HashSet<int>(lavaCells);
            List<int> anchors = new List<int>();
            foreach (StationLadder l in Map.File.ladders ?? new StationLadder[0])
                foreach (Int2 k in new[] { new Int2(l.ax, l.ay), new Int2(l.bx, l.by) })
                    if (k.x >= x0 && k.x < x1 && k.y >= y0 && k.y < y1) anchors.Add(StandNear(k, lava));
            foreach (StationNamedPoint q in Map.File.levelPoints ?? new StationNamedPoint[0])
                if (q.x >= x0 && q.x < x1 && q.y >= y0 && q.y < y1) anchors.Add(StandNear(new Int2(q.x, q.y), lava));
            anchors.RemoveAll(a => a < 0);
            if (anchors.Count < 2) return 0;
            HashSet<int> reach = Flood(anchors[0], x0, y0, x1, y1, lava);
            int cut = 0;
            foreach (int a in anchors) if (!reach.Contains(a)) cut++;
            return cut;
        }

        /// <summary>Each level is a world of its own: the void walls inside a level's bounds (drawn as nothing, so the
        /// stars showed through) take the look of that level's own rock or wall, the way BM levels end in indestructible rock.</summary>
        void FillLevelEdges()
        {
            StationFile f = Map.File;
            int voidArea = System.Array.FindIndex(f.areas, a => a.path == "/area/starforge/void");
            if (voidArea < 0) return;
            foreach (StationSector s in f.sectors)
            {
                if (s.kind == "station" || s.kind == "space" || s.kind == "transit") continue;
                Dictionary<string, int> walls = new Dictionary<string, int>();
                for (int y = s.y; y < s.y + s.h && y < Map.Height; y++)
                    for (int x = s.x; x < s.x + s.w && x < Map.Width; x++)
                    {
                        int i = x + y * Map.Width;
                        if (f.turfKind[i] == StationFile.TurfWall && f.turfSprite[i] >= 0 && f.area[i] != voidArea) Bump(walls, f.turfSprite[i].ToString());
                    }
                int look = Top(walls, -1);
                if (look < 0) continue;
                for (int y = s.y; y < s.y + s.h && y < Map.Height; y++)
                    for (int x = s.x; x < s.x + s.w && x < Map.Width; x++)
                    {
                        int i = x + y * Map.Width;
                        if (f.area[i] == voidArea && f.turfKind[i] == StationFile.TurfWall && f.turfSprite[i] < 0) f.turfSprite[i] = look;
                    }
            }
        }

        /// <summary>BM smooth_icon for mineral rock (Tools/rock_smoothing.py): every rock tile, the generated planet, the cave,
        /// the asteroid fields and the levels' rock edges, takes the smoothed rock look by its eight neighbours; Lavaland's
        /// in the darker volcanic tint. Digging re-smooths the neighbours (SetTurf, ResmoothAround).</summary>
        void ApplyRockSmoothing()
        {
            StationFile f = Map.File;
            if (f.turfSmooth.Length != f.turfKind.Length) return;
            int plain = System.Array.FindIndex(f.smoothSets, s => s.icon == "icons/turf/smoothrocks.dmi");
            int volcanic = System.Array.FindIndex(f.smoothSets, s => s.icon == "icons/turf/smoothrocks.dmi#volcanic");
            if (plain < 0) return;
            HashSet<int> todo = new HashSet<int>(caveRock);
            int voidArea = System.Array.FindIndex(f.areas, a => a.path == "/area/starforge/void");
            foreach (StationSector s in f.sectors ?? new StationSector[0])
            {
                if (s.kind != "lavaland" && s.kind != "xenoarch_cave") continue;
                for (int y = s.y; y < s.y + s.h && y < Map.Height; y++)
                    for (int x = s.x; x < s.x + s.w && x < Map.Width; x++)
                    {
                        int i = x + y * Map.Width;
                        if (f.area[i] == voidArea && f.turfKind[i] == StationFile.TurfWall) todo.Add(i);
                    }
            }
            StationSector lav = LevelOfKind("lavaland");
            foreach (int i in todo)
            {
                if (f.turfKind[i] != StationFile.TurfWall || PlanetRock.Contains(i)) continue;   // the planetoid keeps its own rock
                int x = i % Map.Width, y = i / Map.Width;
                bool hot = lav != null && x >= lav.x && x < lav.x + lav.w && y >= lav.y && y < lav.y + lav.h;
                f.turfSmooth[i] = hot && volcanic >= 0 ? volcanic : plain;
            }
            foreach (int i in todo)
            {
                if (f.turfKind[i] != StationFile.TurfWall || f.turfSmooth[i] < 0) continue;
                int x = i % Map.Width, y = i / Map.Width;
                int spr = f.smoothSets[f.turfSmooth[i]].sprites[SmoothMask(x, y)];
                if (spr >= 0) f.turfSprite[i] = spr;
            }
        }

        static void Bump(Dictionary<string, int> d, string k) { int v; d.TryGetValue(k, out v); d[k] = v + 1; }
        static int Top(Dictionary<string, int> d, int fallback)
        {
            int best = -1; string bk = null;
            foreach (KeyValuePair<string, int> kv in d) if (kv.Value > best) { best = kv.Value; bk = kv.Key; }
            return bk != null ? int.Parse(bk) : fallback;
        }

        bool Walkable(int i, HashSet<int> lavaSet)
        {
            StationFile f = Map.File;
            if (f.turfKind[i] != StationFile.TurfFloor || lavaSet.Contains(i)) return false;
            Int2 c = Map.FromIndex(i);
            foreach (int k in Map.ObjectsAt(c.x, c.y)) if (f.objects[k].dense) return false;
            return true;
        }

        int StandNear(Int2 at, HashSet<int> lavaSet)
        {
            for (int r = 0; r <= 3; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int x = at.x + dx, y = at.y + dy;
                        if (Map.InBounds(x, y) && Walkable(x + y * Map.Width, lavaSet)) return x + y * Map.Width;
                    }
            return -1;
        }

        HashSet<int> Flood(int from, int x0, int y0, int x1, int y1, HashSet<int> lavaSet)
        {
            HashSet<int> seen = new HashSet<int> { from };
            Queue<int> q = new Queue<int>();
            q.Enqueue(from);
            int W = Map.Width;
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % W, y = i / W;
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int nx = x + d.x, ny = y + d.y;
                    if (nx < x0 - 1 || ny < y0 - 1 || nx > x1 || ny > y1 || !Map.InBounds(nx, ny)) continue;
                    int j = nx + ny * W;
                    if (seen.Contains(j)) continue;
                    if (!Walkable(j, lavaSet) && Map.DoorAt(nx, ny) == null) continue;
                    seen.Add(j);
                    q.Enqueue(j);
                }
            }
            return seen;
        }

        /// <summary>Breadth-first from a cut-off spot to the reached ground; it may pass through the generated rock and lava.</summary>
        List<int> CarvePath(int from, HashSet<int> reach, int x0, int y0, int x1, int y1, HashSet<int> region, HashSet<int> rock)
        {
            int W = Map.Width;
            Dictionary<int, int> prev = new Dictionary<int, int> { { from, -1 } };
            Queue<int> q = new Queue<int>();
            q.Enqueue(from);
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                if (reach.Contains(i))
                {
                    List<int> path = new List<int>();
                    for (int c = i; c >= 0; c = prev[c]) path.Add(c);
                    return path;
                }
                int x = i % W, y = i / W;
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int nx = x + d.x, ny = y + d.y;
                    if (nx < x0 || ny < y0 || nx >= x1 || ny >= y1) continue;
                    int j = nx + ny * W;
                    if (prev.ContainsKey(j)) continue;
                    // the new ground, any open floor, doors, and the planet's own rock (mineral, not the walls of buildings)
                    bool through = region.Contains(j) || rock.Contains(j) || Map.File.turfKind[j] == StationFile.TurfFloor || Map.DoorAt(nx, ny) != null;
                    if (!through) continue;
                    prev[j] = i;
                    q.Enqueue(j);
                }
            }
            return null;
        }
    }
}
