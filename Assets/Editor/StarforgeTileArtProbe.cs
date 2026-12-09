using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Starforge;

/// <summary>Batch probe of the runtime ground art (TileArt): a beach planet, its grounds, their kinds, the blends made.
/// Unity -batchmode -projectPath D:\STARFORGE_u7 -executeMethod StarforgeTileArtProbe.Run</summary>
public static class StarforgeTileArtProbe
{
    public static void Run()
    {
        StationFile file = StationFile.Load(StationGame.StationId);
        StationAtlas atlas = new StationAtlas(file, StationGame.StationId);
        TileArt art = TileArt.For(atlas);
        StationSim.NextPlanet = "beach";
        StationSim sim = new StationSim(file, CrewCatalog.Instance, 5);
        StationSim.NextPlanet = null;
        file = sim.Map.File;
        HashSet<int> nat = new HashSet<int>();
        foreach (StationBiome b in file.planets.biomes) foreach (int t in b.turfs) nat.Add(t);
        Dictionary<int, int> seen = new Dictionary<int, int>();
        StationSector s = sim.PlanetSector;
        Debug.Log("TILEART planet " + (sim.Planet != null ? sim.Planet.id : "none") + " sector " + (s != null ? s.x + "," + s.y + " " + s.w + "x" + s.h : "none"));
        if (s == null) { EditorApplication.Exit(1); return; }
        int natural = 0, edges = 0, blends = 0, failed = 0;
        for (int y = s.y + 1; y < s.y + s.h - 1; y++)
            for (int x = s.x + 1; x < s.x + s.w - 1; x++)
            {
                int i = sim.Map.Index(x, y);
                int sp = file.turfSprite[i];
                if (file.turfKind[i] != StationFile.TurfFloor || !nat.Contains(sp)) continue;
                natural++;
                int n; seen.TryGetValue(sp, out n); seen[sp] = n + 1;
                int e = file.turfSprite[i + 1];
                if (file.turfKind[i + 1] == StationFile.TurfFloor && nat.Contains(e) && art.Differ(sp, e))
                {
                    edges++;
                    int bl = art.Blend(art.Category(e) > art.Category(sp) ? e : sp, 4, 0, false);
                    if (bl >= 0) blends++; else failed++;
                }
            }
        foreach (KeyValuePair<int, int> kv in seen)
        {
            Color32[] px = atlas.Pixels(kv.Key);
            StationSprite r = atlas.Rect(kv.Key);
            Debug.Log("TILEART ground " + kv.Key + " x" + kv.Value + " rect " + r.sheet + ":" + r.x + "," + r.y + " " + r.w + "x" + r.h + " readable " + atlas.Sheet(r.sheet).isReadable
                      + " px " + (px == null ? "null" : px.Length.ToString()) + " avg " + art.Average(kv.Key) + " cat " + art.Category(kv.Key));
        }
        Debug.Log("TILEART natural " + natural + " edges " + edges + " blends " + blends + " failed " + failed);
        EditorApplication.Exit(0);
    }
}
