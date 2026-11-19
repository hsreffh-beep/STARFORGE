using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Space and the levels beyond it (BM z-levels, stitched into one map by import_station.py).
    /// Space: the station's sector and a grid of numbered sectors east of it. Each shift rolls what every sector holds —
    /// one of its two candidate BM space ruins, an asteroid field cut with ore veins, or nothing at all (BM picks its
    /// space ruins at random each round too). Drifting off one side of space brings you back in from the opposite side,
    /// as BM's linked space levels do (TRANSITIONEDGE).
    /// The isolated levels lie above space behind indestructible void, out of reach of anyone drifting: CentCom with the
    /// Thunderdome and its arena, the Lavaland outpost (BM lavaland air, lava, mineral rock) and the cave under it, reached
    /// by the outpost's ladder. Admins teleport in; the shuttles fly there (StationSim.Shuttles).
    /// </summary>
    public partial class StationSim
    {
        public const float TransitionEdge = 2f;
        StationSector lastSector;
        /// <summary>What each space sector holds this shift: a ruin's name, "asteroids" or "empty".</summary>
        public readonly Dictionary<StationSector, string> SectorContent = new Dictionary<StationSector, string>();
        public readonly Dictionary<StationSector, ShuttleCraft> SectorRuin = new Dictionary<StationSector, ShuttleCraft>();
        readonly HashSet<int> lavaCells = new HashSet<int>();
        float lavaNoticeAt;

        StationSector stationSector;
        bool stationLooked;

        /// <summary>On the station itself: not in a sector of space, not on CentCom or Lavaland (their own power, air and
        /// phones do not count as the station's).</summary>
        public bool OnStation(int x, int y)
        {
            if (!stationLooked) { stationLooked = true; stationSector = System.Array.Find(Map.File.sectors ?? new StationSector[0], s => s.kind == "station"); }
            if (stationSector == null) return true;
            return x < stationSector.x + stationSector.w && y < SpaceHeight;
        }

        /// <summary>Rows of open space; the isolated levels lie above them.</summary>
        public int SpaceHeight { get { return Map.File.spaceHeight > 0 ? Map.File.spaceHeight : Map.Height; } }

        /// <summary>Open space (no lattice, nothing dense): someone can float through it (BM space walking); paths for bots
        /// still go round it, the pathfinder sees it as solid.</summary>
        public bool OpenSpaceCell(int x, int y)
        {
            if (!Map.InBounds(x, y)) return false;
            int i = Map.Index(x, y);
            if (Map.File.turfKind[i] != StationFile.TurfSpace) return false;
            foreach (int k in Map.ObjectsAt(x, y)) if (!Map.Removed[k] && Map.File.objects[k].dense) return false;
            return true;
        }

        bool OpenSpace(Vector2 p)
        {
            return OpenSpaceCell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
        }

        // ------------------------------------------------------------ the shift's roll

        /// <summary>Areas with no tile on the station (CentCom, Thunderdome, Lavaland, the mining station, the xenoarch outpost,
        /// ruins, shuttles away) run on endless power: no APC, no grid (BM: requires_power = FALSE). Space stays dark.</summary>
        void PowerOffStation()
        {
            StationFile f = Map.File;
            bool[] onStation = new bool[f.areas.Length];
            for (int i = 0; i < f.area.Length; i++)
                if (OnStation(i % f.width, i / f.width)) onStation[f.area[i]] = true;
            for (int a = 0; a < f.areas.Length; a++)
                if (!onStation[a] && f.areas[a].power == 0) f.areas[a].power = 1;
        }

        void InitSectors()
        {
            StationFile f = Map.File;
            PowerOffStation();
            // its own random: the sectors do not shift the rest of the shift's dice
            System.Random sr = new System.Random(Seed * 7919 + 17);
            foreach (StationSector s in f.sectors ?? new StationSector[0])
            {
                if (s.kind != "space") continue;
                List<ShuttleCraft> cands = Shuttles.FindAll(c => c.Kind == "ruin" && c.Info.group == s.name);
                double r = sr.NextDouble();
                ShuttleCraft keep = null;
                string content;
                // a BM ruin of the sector's list, a derelict built for this shift, an asteroid field, or nothing
                if (cands.Count > 0 && r < 0.45) { keep = cands[Mathf.Min(cands.Count - 1, (int)(r / 0.45 * cands.Count))]; content = keep.Name; }
                else content = r < 0.75 ? "derelict" : r < 0.93 ? "asteroids" : "empty";
                foreach (ShuttleCraft c in cands)
                    if (c != keep) { c.Mode = ShuttleMode.Away; TakeAway(c, false); }
                if (content == "derelict")
                {
                    if (BuildDerelict(s, sr)) content = SectorDerelict[s];
                    else content = "asteroids";
                }
                if (content == "asteroids") AsteroidField(s, sr);
                SectorContent[s] = content;
                if (keep != null) SectorRuin[s] = keep;
            }
            ApplyRockSmoothing();   // BM smoothrocks on every rock (StationSim.CaveGen)
            foreach (int i in f.lava) { lavaCells.Add(i); Map.SetHazard(i, true); }
            // bluespace: open space no one can step into (off the shuttle you would be lost in the jump)
            foreach (StationSector s in f.sectors ?? new StationSector[0])
                if (s.kind == "transit")
                    for (int y = s.y; y < s.y + s.h; y++)
                        for (int x = s.x; x < s.x + s.w; x++)
                            if (Map.InBounds(x, y) && f.turfKind[Map.Index(x, y)] == StationFile.TurfSpace) Map.SetNoWalk(Map.Index(x, y), true);
            // Lavaland air (BM /datum/atmosphere/lavaland): 30-40 kPa, 315-320 K, oxygen around 10 kPa: no breathing it
            foreach (int i in f.planetary)
            {
                Atmos.InitTile(i, false, false);
                Atmos.O2[i] = 10.4f;
                Atmos.N2[i] = 19f;
                Atmos.CO2[i] = 3.8f;
                Atmos.Temp[i] = 317f;
            }
            // ThunderHome, the admins' test room, sits in the station's own space: a ring of void round it, so no one drifting
            // or flying by can get in (admins teleport there)
            StationRect th = f.thunderhome;
            if (th != null && th.w > 0)
            {
                bool smooth = f.turfSmooth.Length == f.turfKind.Length;
                for (int y = th.y - 2; y < th.y + th.h + 2; y++)
                    for (int x = th.x - 2; x < th.x + th.w + 2; x++)
                    {
                        if (!Map.InBounds(x, y) || (x >= th.x && x < th.x + th.w && y >= th.y && y < th.y + th.h)) continue;
                        int i = Map.Index(x, y);
                        if (f.turfKind[i] != StationFile.TurfSpace) continue;
                        f.turfKind[i] = StationFile.TurfWall;
                        f.turfSprite[i] = -1;
                        if (smooth) f.turfSmooth[i] = -1;
                        caveEdge.Add(i);
                        Atmos.InitTile(i, false, true);
                        Map.RecomputeCell(x, y);
                    }
            }
            // the void between levels: nothing breaks through it
            int voidArea = System.Array.FindIndex(f.areas, a => a.path == "/area/starforge/void");
            if (voidArea >= 0)
                for (int i = 0; i < f.area.Length; i++) if (f.area[i] == voidArea) caveEdge.Add(i);
        }

        /// <summary>An asteroid field: blobs of rock with BM mineral/random ore veins, dug like the mining asteroid.</summary>
        void AsteroidField(StationSector s, System.Random sr)
        {
            StationFile f = Map.File;
            int rock = f.asteroid != null ? f.asteroid.rockSprite : -1;
            if (rock < 0) return;
            int total = 0;
            foreach (OreSpawn o in Mining.Spawn) total += o.weight;
            int blobs = 8 + sr.Next(8);
            for (int b = 0; b < blobs; b++)
            {
                int cx = s.x + 6 + sr.Next(Mathf.Max(1, s.w - 12)), cy = s.y + 6 + sr.Next(Mathf.Max(1, s.h - 12));
                float rad = 1.5f + (float)sr.NextDouble() * 4.5f;
                for (int y = cy - 7; y <= cy + 7; y++)
                    for (int x = cx - 7; x <= cx + 7; x++)
                    {
                        if (!Map.InBounds(x, y)) continue;
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) + (float)sr.NextDouble() * 1.4f;
                        if (d > rad) continue;
                        int i = Map.Index(x, y);
                        if (f.turfKind[i] != StationFile.TurfSpace || shuttleAt.ContainsKey(i) || Map.ObjectsAt(x, y).Count > 0) continue;
                        f.turfKind[i] = StationFile.TurfWall;
                        f.turfSprite[i] = rock;
                        if (f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth[i] = -1;
                        caveRock.Add(i);
                        Atmos.InitTile(i, false, true);
                        Map.RecomputeCell(x, y);
                        if (total > 0 && sr.NextDouble() * 100.0 < Mining.Chance)
                        {
                            int roll = sr.Next(total);
                            OreDef ore = null;
                            foreach (OreSpawn o in Mining.Spawn) { roll -= o.weight; if (roll < 0) { ore = Mining.Ore(o.ore); break; } }
                            if (ore != null) Minerals[i] = new OreVein { Ore = ore, Amount = 1 + sr.Next(5) };
                        }
                    }
            }
        }

        // ------------------------------------------------------------ where am I

        public StationSector SectorAt(Vector2 p)
        {
            StationSector[] all = Map.File.sectors;
            if (all == null) return null;
            StationSector station = null;
            foreach (StationSector s in all)
            {
                if (s.kind == "station") { station = s; continue; }
                if (s.kind == "ruin")
                {
                    // older maps: a ruin's sector reaches a little way into the space around it
                    if (p.x >= s.x - 12 && p.x < s.x + s.w + 12 && p.y >= s.y - 12 && p.y < s.y + s.h + 12) return s;
                    continue;
                }
                if (p.x >= s.x && p.x < s.x + s.w && p.y >= s.y && p.y < s.y + s.h) return s;
            }
            if (station != null && p.x < station.x + station.w && p.y < station.y + Mathf.Max(station.h, 1)) return station;
            return null;   // open deep space between the sectors
        }

        public string SectorName(Vector2 p)
        {
            StationSector s = SectorAt(p);
            return s != null ? s.name : "Глубокий космос";
        }

        /// <summary>What a sector is this shift (space sectors) or what it always is (the station, the levels).</summary>
        public string SectorDesc(StationSector s)
        {
            if (s == null) return "Глубокий космос: вокруг только звёзды.";
            if (s.kind != "space") return s.desc;
            string content;
            if (!SectorContent.TryGetValue(s, out content)) return "Открытый космос.";
            if (content == "asteroids") return "Астероидное поле: глыбы породы с жилами руды.";
            if (content == "empty") return "Пустой сектор: только звёзды и тишина.";
            if (SectorDerelict.ContainsKey(s)) return content + ": заброшенная станция. Пробоины, холод, обесточенные шлюзы — без лома и фонаря не войти.";
            ShuttleCraft r;
            return SectorRuin.TryGetValue(s, out r) && !string.IsNullOrEmpty(r.Info.desc) ? content + ". " + r.Info.desc : content + ".";
        }

        public StationSector LevelOfKind(string kind)
        {
            return System.Array.Find(Map.File.sectors ?? new StationSector[0], s => s.kind == kind);
        }

        /// <summary>A named spot of an isolated level (centcom, tdome_one, tdome_two, tdome_admin, arena, lavaland, xenoarch).</summary>
        public bool LevelPoint(string name, out Vector2 at)
        {
            at = Vector2.zero;
            foreach (StationNamedPoint q in Map.File.levelPoints ?? new StationNamedPoint[0])
                if (q.name == name) { at = new Vector2(q.x + 0.5f, q.y + 0.5f); return true; }
            return false;
        }

        void NoteSector(CrewMember c)
        {
            if (!c.IsPlayer) return;
            StationSector s = SectorAt(c.Position);
            if (s == lastSector) return;
            lastSector = s;
            Notice(s != null ? s.name + " — " + SectorDesc(s) : SectorDesc(null));
        }

        /// <summary>BM space transitions: off the edge of space you come back in on the other side (space only: the levels
        /// above lie behind the void).</summary>
        void WrapSpace(CrewMember c, ref Vector2 pos)
        {
            int w = Map.Width, h = SpaceHeight;
            if (pos.y >= h) return;
            Vector2 to = pos;
            if (pos.x < TransitionEdge) to.x = w - TransitionEdge - 1f;
            else if (pos.x > w - TransitionEdge) to.x = TransitionEdge + 1f;
            if (pos.y < TransitionEdge) to.y = h - TransitionEdge - 1f;
            else if (pos.y > h - TransitionEdge) to.y = TransitionEdge + 1f;
            if (to == pos) return;
            if (!OpenSpace(to) && to.x != pos.x)
            {
                // the station's hull is right at the west edge: deep space loops on itself, you come out where it begins
                StationSector st = System.Array.Find(Map.File.sectors ?? new StationSector[0], s => s.kind == "station");
                if (st != null && st.w + 3 < w) to.x = st.w + 3f;
            }
            if (!OpenSpace(to)) return;
            pos = to;
            if (c.IsPlayer) Notice("Вас уносит за край сектора — и вы выплываете с другой стороны.");
        }

        // ------------------------------------------------------------ ladders and lava

        public bool IsLadder(Int2 at)
        {
            foreach (StationLadder l in Map.File.ladders ?? new StationLadder[0])
                if ((l.ax == at.x && l.ay == at.y) || (l.bx == at.x && l.by == at.y)) return true;
            return false;
        }

        public struct LadderWay { public string Label; public Vector2 To; public bool Down; }

        /// <summary>Where a ladder can take you from this tile: up, down, or to one of several places (BM ladders with both
        /// an up and a down show a choice).</summary>
        public List<LadderWay> LadderWays(Int2 at)
        {
            List<LadderWay> ways = new List<LadderWay>();
            foreach (StationLadder l in Map.File.ladders ?? new StationLadder[0])
            {
                bool top = l.ax == at.x && l.ay == at.y, bottom = l.bx == at.x && l.by == at.y;
                if (!top && !bottom) continue;
                Vector2 to = top ? new Vector2(l.bx + 0.5f, l.by + 0.5f) : new Vector2(l.ax + 0.5f, l.ay + 0.5f);
                StationArea ar = Map.AreaAt((int)to.x, (int)to.y);
                string where = ar != null && !string.IsNullOrEmpty(ar.name) ? ar.name : SectorName(to);
                ways.Add(new LadderWay { Label = (top ? "Вниз" : "Вверх") + " — " + where, To = to, Down = top });
            }
            return ways;
        }

        /// <summary>Climbs to one of the ladder's ends (LadderWays).</summary>
        public string ClimbLadderTo(CrewMember c, Int2 at, LadderWay way)
        {
            if ((new Vector2(at.x + 0.5f, at.y + 0.5f) - c.Position).magnitude > 1.7f) return "Слишком далеко.";
            StopPull(c);
            c.Position = way.To;
            c.Velocity = Vector2.zero;
            c.Path.Clear();
            c.Travelling = false;
            Sfx("step_floor", way.To);
            NoteSector(c);
            return way.Down ? "Вы спускаетесь по лестнице." : "Вы поднимаетесь по лестнице.";
        }

        /// <summary>BM ladder (Splurt teleport ladder): from one level to the other end. Null: no ladder there.</summary>
        public string ClimbLadder(CrewMember c, Int2 at)
        {
            foreach (StationLadder l in Map.File.ladders ?? new StationLadder[0])
            {
                bool top = l.ax == at.x && l.ay == at.y, bottom = l.bx == at.x && l.by == at.y;
                if (!top && !bottom) continue;
                if ((new Vector2(at.x + 0.5f, at.y + 0.5f) - c.Position).magnitude > 1.7f) return "Слишком далеко.";
                Vector2 to = top ? new Vector2(l.bx + 0.5f, l.by + 0.5f) : new Vector2(l.ax + 0.5f, l.ay + 0.5f);
                StopPull(c);
                c.Position = to;
                c.Velocity = Vector2.zero;
                c.Path.Clear();
                c.Travelling = false;
                Sfx("step_floor", to);
                return top ? "Вы спускаетесь по лестнице на нижний уровень." : "Вы поднимаетесь по лестнице.";
            }
            return null;
        }

        /// <summary>BM lava (and chasms): standing in it burns you down fast. Bots never path into it.</summary>
        void LavaBurn(CrewMember c, float dt)
        {
            if (c.Dead || lavaCells.Count == 0 || !Map.InBounds(c.Cell.x, c.Cell.y) || !lavaCells.Contains(Map.Index(c.Cell.x, c.Cell.y))) return;
            c.Burn += 30f * dt;
            if (c.IsPlayer && Elapsed > lavaNoticeAt) { lavaNoticeAt = Elapsed + 3f; Notice("Лава! Вы горите!", c); }
        }

        public bool IsLava(Int2 cell) { return Map.InBounds(cell.x, cell.y) && lavaCells.Contains(Map.Index(cell.x, cell.y)); }
    }
}
