using UnityEditor;
using UnityEngine;
using Starforge;

/// <summary>
/// A one-hour shift with a full crew, logging the engine and the grid every 5 minutes: emitters, crystal power and damage,
/// generation and demand, SMES charge, and whether the distro pump's area has power.
/// Batch: -executeMethod StarforgePowerProbe.RunBatch (lines start "STARFORGE POWER").
/// </summary>
public static class StarforgePowerProbe
{
    public static void RunBatch()
    {
        StationSim.SkipTerrain = true;
        StationFile file = StationFile.Load(StationGame.StationId);
        CrewCatalog cat = CrewCatalog.Instance;
        StationSim sim = new StationSim(file, cat, 12345);
        sim.AddMember(new CharacterProfile { name = "Наблюдатель" }, cat.Job("assistant") ?? cat.Jobs[0], true);
        sim.GenerateCrew(30);
        Machine airPump = sim.MachinesOf("pump").Find(m => m.Name == "Air to Distro");
        for (int k = 0; k <= 7200; k++)
        {
            if (k % 600 == 0)
                Debug.Log("STARFORGE POWER t" + Mathf.RoundToInt(sim.Elapsed) + "s emitters " + sim.EmittersOn + " firing " + sim.RecentSmEmitters() + " shots " + sim.EmitterShots
                          + " | SM power " + sim.SmPower.ToString("0") + " damage " + sim.SmDamage.ToString("0") + (sim.EngineDestroyed ? " DESTROYED" : "")
                          + " | gen " + sim.Generation.ToString("0") + " demand " + sim.Demand.ToString("0") + " collectors " + sim.CollectorOutput.ToString("0")
                          + " | SMES " + sim.SmesCharge.ToString("0") + "/" + sim.SmesCapacity.ToString("0")
                          + " | distro pump " + (airPump == null ? "none" : sim.Powered(airPump) ? "powered" : "UNPOWERED")
                          + " | beam hits on crew " + sim.EmitterCrewHits + ", engineers alive " + sim.Crew.FindAll(c => c.Department == "engineering" && !c.Dead && !c.IsSilicon).Count + "/" + sim.Crew.FindAll(c => c.Department == "engineering" && !c.IsSilicon).Count
                          + ", dead " + sim.Crew.FindAll(c => c.Dead).Count);
            sim.Tick(0.5f);
        }
        EditorApplication.Exit(0);
    }
}
