using System.Collections.Generic;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Starforge;

/// <summary>
/// Where the simulation's time goes: a shift with a full crew run at frame steps (1/30 s) for a minute of game time,
/// then the average and worst tick, and each measured part's share (StationSim.Timings).
/// Batch: -executeMethod StarforgePerfProbe.RunBatch (lines start "STARFORGE PERF").
/// </summary>
public static class StarforgePerfProbe
{
    public static void RunBatch()
    {
        StationSim.SkipTerrain = true;
        StationFile file = StationFile.Load(StationGame.StationId);
        CrewCatalog cat = CrewCatalog.Instance;
        StationSim sim = new StationSim(file, cat, 4242);
        sim.AddMember(new CharacterProfile { name = "Наблюдатель" }, cat.Job("assistant") ?? cat.Jobs[0], true);
        sim.GenerateCrew(40);
        for (int k = 0; k < 300; k++) sim.Tick(1f / 30f);   // settle in
        Stopwatch w = new Stopwatch();
        float total = 0f, worst = 0f;
        int n = 1800, slow = 0, spikes = 0;
        Dictionary<string, float> sum = new Dictionary<string, float>();
        for (int k = 0; k < n; k++)
        {
            w.Reset(); w.Start();
            sim.Tick(1f / 30f);
            w.Stop();
            float ms = (float)w.Elapsed.TotalMilliseconds;
            total += ms;
            if (ms > worst) worst = ms;
            if (ms > 16f) slow++;
            if (ms > 40f && spikes < 8)
            {
                spikes++;
                string parts1 = "";
                foreach (KeyValuePair<string, float> kv in sim.TimingsLast) if (kv.Value > 2f) parts1 += " " + kv.Key + " " + kv.Value.ToString("0.0");
                UnityEngine.Debug.Log("STARFORGE PERF spike " + ms.ToString("0.0") + " ms at t" + sim.Elapsed.ToString("0.0") + ":" + parts1);
            }
            foreach (KeyValuePair<string, float> kv in sim.TimingsLast) { float v; sum.TryGetValue(kv.Key, out v); sum[kv.Key] = v + kv.Value; }
            sim.TimingsLast.Clear();
        }
        UnityEngine.Debug.Log("STARFORGE PERF tick avg " + (total / n).ToString("0.00") + " ms, worst " + worst.ToString("0.0") + " ms, ticks over 16 ms: " + slow + "/" + n
                              + ", crew " + sim.Crew.Count + ", creatures " + sim.Creatures.Count + ", items " + sim.Items.Count);
        List<KeyValuePair<string, float>> parts = new List<KeyValuePair<string, float>>(sum);
        parts.Sort((a, b) => b.Value.CompareTo(a.Value));
        foreach (KeyValuePair<string, float> kv in parts)
            UnityEngine.Debug.Log("STARFORGE PERF part " + kv.Key + " " + (kv.Value / n).ToString("0.000") + " ms");
        EditorApplication.Exit(0);
    }
}
