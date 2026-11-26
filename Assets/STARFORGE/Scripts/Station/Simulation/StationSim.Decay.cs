using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Station decay at round start (WhiteMoon modular_skyrat/modules/decay_subsystem, SSdecay): with a random severity of
    /// 1-4 the station is not left spotless. Floors gather dirt; maintenance gets dried blood, engineering blood and grime,
    /// medbay blood and vomit; walls rust (a brown tint), maintenance more. Chances are a fifth of SSdecay's (its 15 % dirt
    /// per tile would bury our janitors), and every mess is a real one, for the janitor bots to clean.
    /// </summary>
    public partial class StationSim
    {
        public int DecaySeverity;

        void SeedDecay()
        {
            DecaySeverity = 1 + rng.Next(4);
            float sev = DecaySeverity;
            int w = Map.Width, h = Map.Height, messes = 0;
            Color rust = new Color(0.86f, 0.72f, 0.6f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!OnStation(x, y)) continue;
                    int i = x + y * w;
                    StationArea a = Map.AreaAt(x, y);
                    string ap = a != null && a.path != null ? a.path : "";
                    bool maint = ap.Contains("maintenance"), eng = ap.Contains("engine") || ap.Contains("atmos"), med = ap.Contains("medical");
                    if (Map.File.turfKind[i] == StationFile.TurfWall)
                    {
                        if (!WallPaint.ContainsKey(i) && Random01 < (maint ? 0.05f : 0.015f) * sev) WallPaint[i] = rust;
                        continue;
                    }
                    if (Map.File.turfKind[i] != StationFile.TurfFloor || Map.IsSolid(x, y) || ap.Length == 0 || ap.StartsWith("/area/space")) continue;
                    if (messes > 600) continue;
                    Int2 c = new Int2(x, y);
                    float r = Random01;
                    if (r < 0.006f * sev) { AddMess(c, "fx_dirt"); messes++; }
                    else if ((maint || eng || med) && r < 0.006f * sev + 0.002f * sev) { AddMess(c, "fx_blood_" + (1 + rng.Next(3))); messes++; }
                    else if (med && r < 0.006f * sev + 0.004f * sev) { AddMess(c, "fx_bm_vomit" + (1 + rng.Next(4))); messes++; }
                    else if (eng && r < 0.006f * sev + 0.006f * sev) { AddMess(c, "fx_dirt"); messes++; }
                }
        }
    }
}
