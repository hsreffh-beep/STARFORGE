using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Starforge;

/// <summary>Creates the Station scene (main menu → character → job → BoxStation) and tests the station simulation.</summary>
public static class StarforgeStationTools
{
    public const string ScenePath = "Assets/Scenes/Station.unity";

    [MenuItem("STARFORGE/Создать сцену Station (станция и экипаж)")]
    public static void CreateSceneInteractive()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (System.IO.File.Exists(ScenePath) &&
            !EditorUtility.DisplayDialog("STARFORGE", "Сцена " + ScenePath + " уже существует. Пересоздать её?", "Пересоздать", "Отмена"))
            return;
        CreateScene();
    }

    /// <summary>Re-imports sprite strips that an older import left unreadable (characters are composed on the CPU).</summary>
    public static void EnsureReadableSprites()
    {
        int fixedCount = 0;
        foreach (string folder in new[] { "Assets/STARFORGE/Resources/Characters", "Assets/STARFORGE/Resources/Sprites", "Assets/STARFORGE/Resources/Items", "Assets/STARFORGE/Resources/Stations" })
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null || ti.isReadable) continue;
                ti.isReadable = true;
                ti.SaveAndReimport();
                fixedCount++;
            }
        if (fixedCount > 0) Debug.Log("STARFORGE: made " + fixedCount + " sprite strips readable");
    }

    public static void CreateScene()
    {
        EnsureReadableSprites();
        if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject cam = new GameObject("Main Camera");
        cam.tag = "MainCamera";
        Camera c = cam.AddComponent<Camera>();
        c.orthographic = true;
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = new Color(0.02f, 0.025f, 0.05f);
        c.transform.position = new Vector3(0f, 0f, -10f);
        cam.AddComponent<AudioListener>();
        new GameObject("STARFORGE Station").AddComponent<StationGame>();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);

        // the game is this one scene
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("STARFORGE: Station scene created at " + ScenePath);
    }

    // ------------------------------------------------------------------ tests

    static readonly List<string> failures = new List<string>();
    static readonly List<string> log = new List<string>();

    /// <summary>Every SMES and APC back to full charge (after checks that let the station run for minutes).</summary>
    static void Repower(StationSim sim)
    {
        foreach (Machine m in sim.Machines)
        {
            if (m.Capacity > 0f) m.Charge = m.Capacity;
            if (m.Cls == "apc" || m.Cls == "smes") m.Broken = false;   // random breakdowns during the long run
        }
        sim.PowerDirty = true;
        sim.Tick(0.05f);
    }

    static void Unhold(StationSim sim, CrewMember c, ItemEntity e)
    {
        for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] == e) c.Hands[h] = null;
        e.Holder = null;
        e.Pos = c.Position;
        sim.Items.Remove(e);
        sim.Items.Add(e);
    }

    static void Check(bool ok, string what)
    {
        log.Add((ok ? "OK   " : "FAIL ") + what);
        Debug.Log("CHECK " + (ok ? "OK   " : "FAIL ") + what);   // at once, so a later crash does not hide it
        if (!ok) failures.Add(what);
    }

    [MenuItem("STARFORGE/Самопроверка станции")]
    public static void RunMenu()
    {
        bool ok = Run();
        EditorUtility.DisplayDialog("STARFORGE", (ok ? "Все проверки пройдены.\n\n" : "Есть ошибки.\n\n") + string.Join("\n", log.ToArray()), "OK");
    }

    public static void RunBatch()
    {
        bool ok = Run();
        EditorApplication.Exit(ok ? 0 : 1);
    }

    public static bool Run()
    {
        failures.Clear();
        log.Clear();
        EnsureReadableSprites();
        StationSim.SkipTerrain = true;   // fast: only the terrain test rolls the planet
        StationSim.InstantBlasts = true;  // older checks read an explosion's result at once; the chaos test runs the wave
        StationFile file = StationFile.Load(StationGame.StationId);
        CrewCatalog cat = CrewCatalog.Instance;
        Check(file.width > 100 && file.height > 100, "station loaded " + file.width + "x" + file.height);
        Check(cat.Jobs.Count >= 30, "jobs imported: " + cat.Jobs.Count);
        Check(cat.Species.Count >= 1 && cat.Hair.Count > 50, "species " + cat.Species.Count + ", hair " + cat.Hair.Count);
        CheckCharacterSprites(cat);

        {
            StationSim ds = new StationSim(file, cat, 777);
            ds.CrewAiDisabled = true;
            Machine dsm = ds.Supermatter;
            int dti = ds.Map.Index(dsm.X, dsm.Y);
            string dl = "start tile " + ds.Atmos.Pressure(dti).ToString("0") + "kPa " + ds.Atmos.Temp[dti].ToString("0") + "K area " + ds.Map.File.areas[dsm.Area].name + "; ";
            foreach (Machine m in ds.Machines)
                if (Mathf.Abs(m.X - dsm.X) <= 12 && Mathf.Abs(m.Y - dsm.Y) <= 10 && (m.Cls == "pump" || m.Cls == "filter" || m.Cls == "thermo" || m.Cls == "vent" || m.Cls == "scrubber" || m.Cls == "connector" || m.Cls == "valve" || m.Cls == "injector"))
                    dl += m.Cls + "(" + (m.X - dsm.X) + "," + (m.Y - dsm.Y) + ")" + m.PipeA + "/" + m.PipeB + "/" + m.PipeC + " ";
            // a bench station with the crew frozen: the engine alone, by BM supermatter.dm / collector.dm
            ds.EngineStartup(null);
            Machine fz = ds.MachinesOf("thermo").Find(m => Mathf.Abs(m.X - dsm.X) <= 12 && Mathf.Abs(m.Y - dsm.Y) <= 10);
            GasMix loop = fz != null ? ds.PipeNet(fz.PipeA) : null;
            float minInt = 100f;
            for (int s = 1; s <= 24; s++)
            {
                for (int t = 0; t < 100; t++) { ds.Tick(0.1f); minInt = Mathf.Min(minInt, ds.SmIntegrity); }
                if (s % 6 == 0) dl += "\n" + (s * 10) + "s: int " + ds.SmIntegrity.ToString("0.0") + " EER " + ds.SmPower.ToString("0") + " T " + ds.SmTemp.ToString("0") + " tile " + ds.Atmos.Pressure(dti).ToString("0") + "kPa mol " + ds.SmCombined.ToString("0.0")
                                      + " coll " + ds.CollectorOutput.ToString("0") + " loop " + (loop != null ? loop.Describe() : "-");
            }
            Debug.Log("SM BENCH " + dl);
            loop = fz != null ? ds.PipeNet(fz.PipeA) : null;   // the nets were rebuilt on the first cycle
            Machine dcol = ds.MachinesOf("collector").Find(c => c.Net >= 0);
            PowerNet dn = dcol != null ? ds.NetOf(dcol.Net) : null;   // the engine net: collectors → SMES inputs
            int em = ds.SmEmitters;
            Check(loop != null && loop.N2 > 0f && minInt >= 99f && ds.SmTemp < 250f && ds.SmPower >= 120f * em * (em + 1) / 2f && ds.CollectorOutput > 500f && dn != null && dn.Generation > 500f,
                  "supermatter after the BM start-up (N₂ from the canisters into the loop, pumps at full, freezers at 73 K, collectors with plasma): 4 min at "
                  + minInt.ToString("0.0") + "% integrity, the chamber cooled to " + ds.SmTemp.ToString("0") + " K, EER " + ds.SmPower.ToString("0") + " ≥ the floor of " + em + " emitters, collectors "
                  + ds.CollectorOutput.ToString("0") + " kW into the engine net (" + (dn != null ? dn.Generation.ToString("0") : "-") + " kW)");
            // one cycle on a hot tile against the BM damage formula: max(clamp(n / 200, 0.5, 1) × T − 313.15 × resistance, 0)
            // × max(moles / 350, 0.25) / 150 × 0.25 (power below 5000, moles below 1200: no other terms)
            ds.SmPower = 1000f;
            float hd0 = ds.SmDamage, hres = ds.SmHeatResist, hcomb = ds.SmCombined, hT0 = ds.Atmos.Temp[dti];
            ds.Atmos.Temp[dti] = 1500f;
            float hn = ds.Atmos.Moles(dti) * 0.15f;
            float hexp = Mathf.Min(1.8f, Mathf.Max(Mathf.Clamp(hn / 200f, 0.5f, 1f) * 1500f - 313.15f * hres, 0f) * Mathf.Max(hcomb / 350f, 0.25f) / 150f * 0.25f);
            ds.SupermatterCycle(dsm);
            float hgot = ds.SmDamage - hd0;
            ds.Atmos.Temp[dti] = hT0;
            // heal: 60 damage in the cold chamber goes down by (T − 313.15) / 150 a cycle
            int smRadio = ds.Radio.Log.Count;
            ds.SmDamage = 60f;
            for (int t = 0; t < 300; t++) ds.Tick(0.1f);
            Check(Mathf.Abs(hgot - hexp) < 0.001f && hgot > 0f && ds.SmDamage < 40f && !ds.EngineDestroyed,
                  "a cycle at 1500 K: +" + hgot.ToString("0.000") + " damage (BM formula " + hexp.ToString("0.000") + "); 60 damage heals in the cold chamber to " + ds.SmDamage.ToString("0.0") + " in 30 s");
            // past the warning point (50 damage) the crystal reported on the engineering channel
            ChatMessage smMsg = ds.Radio.Log.Count > smRadio ? ds.Radio.Log.FindLast(x => x.Speaker == "Кристалл суперматерии") : null;
            Check(smMsg != null && smMsg.Text.Contains("Целостность"), "damage past 50: the crystal reports on the radio (" + (smMsg != null ? smMsg.Channel + ": " + smMsg.Text : "nothing") + ")");
            // With SCRAM already spent, zero integrity goes to delamination after the countdown.
            ds.ScramUsed = true;
            ds.SmDamage = StationSim.SmExplosionPoint + 50f;   // cold gas heals ~1 a cycle: well past the point
            foreach (Machine m in ds.Machines) if ((m.Cls == "thermo" || m.Cls == "pump") && Mathf.Abs(m.X - dsm.X) <= 12 && Mathf.Abs(m.Y - dsm.Y) <= 10) m.On = false;
            ds.Tick(0.6f);
            bool counting = ds.SmCountdown > 0f;
            for (int t = 0; t < 320 && !ds.EngineDestroyed; t++) { ds.SmDamage = Mathf.Max(ds.SmDamage, StationSim.SmExplosionPoint + 1f); ds.Tick(0.1f); }
            Check(counting && ds.EngineDestroyed, "integrity at 0: the causality field counts down 30 s and the crystal delaminates");
        }
        StationSim sim = new StationSim(file, cat, 12345);
        StationMap map = sim.Map;
        // an airlock under shutters: both doors stand on the tile, the closed one decides (it used to be the shutter only)
        {
            DoorState stA = null, stS = null;
            foreach (DoorState d in map.Doors)
            {
                if (d.ButtonOnly) continue;
                foreach (DoorState o in map.DoorsOn(d.Info.x, d.Info.y)) if (o != d && o.ButtonOnly) { stA = d; stS = o; }
                if (stA != null) break;
            }
            bool stOk = false;
            if (stA != null)
            {
                bool sO = stS.Open, aO = stA.Open, aB = stA.Bolted;
                stS.Open = true; stA.Open = false; stA.Bolted = true;
                bool blocked = !map.Passable(stA.Info.x, stA.Info.y, null) && map.DoorAt(stA.Info.x, stA.Info.y) == stA;
                stS.Open = false; stA.Open = true; stA.Bolted = false;
                bool shut = map.DoorAt(stA.Info.x, stA.Info.y) == stS && !map.Passable(stA.Info.x, stA.Info.y, null);
                stS.Open = true;
                bool open = map.Passable(stA.Info.x, stA.Info.y, null) && map.DoorAt(stA.Info.x, stA.Info.y) == stA;
                stS.Open = sO; stA.Open = aO; stA.Bolted = aB;
                stOk = blocked && shut && open;
            }
            Check(stOk, "an airlock under shutters keeps its collision: a bolted airlock blocks under open shutters, closed shutters block over an open airlock" + (stA != null ? " (" + stA.Info.name + " at " + stA.Info.x + "," + stA.Info.y + ")" : " (none found)"));
        }
        Check(map.Doors.Length > 300, "doors: " + map.Doors.Length);
        JobDef engineer = cat.Job("engineer"), captain = cat.Job("captain");
        Check(engineer != null && map.SpawnsFor(engineer.title) != null, "engineer spawn points exist");
        Check(map.RoleSpots("cafeteria") != null || map.RoleSpots("bar") != null, "canteen or bar area found");
        Check(map.DepartmentSpots("engineering") != null && map.DepartmentSpots("medical") != null, "department work spots found");

        // Access: the armory (ACCESS_ARMORY = 3) is closed for engineers and open for the captain.
        AccessSet eng = new AccessSet(engineer.access), cap = new AccessSet(captain.access);
        DoorState armory = null;
        foreach (DoorState d in map.Doors)
            foreach (int a in d.Info.access) if (a == 3) armory = d;
        Check(armory != null, "armory door found");
        if (armory != null)
        {
            Check(!map.Passable(armory.Info.x, armory.Info.y, eng), "engineer cannot open the armory");
            Check(map.Passable(armory.Info.x, armory.Info.y, cap), "captain can open the armory");
        }

        // Paths across the station.
        List<Int2> path = new List<Int2>();
        Int2 from = map.SpawnsFor(engineer.title)[0];
        List<Int2> canteen = map.RoleSpots("cafeteria") ?? map.RoleSpots("bar");
        bool found = false;
        foreach (Int2 goal in canteen) if (sim.Paths.Find(from, goal, eng, path)) { found = true; break; }
        Check(found && path.Count > 10, "engineer can walk to the canteen (" + path.Count + " steps)");

        // Crew generation respects job slots.
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Тестов";
        sim.AddMember(me, engineer, true);
        sim.GenerateCrew(30);
        Check(sim.Crew.Count == 31, "player + 30 bots (" + sim.Crew.Count + ")");
        bool slotsOk = true;
        foreach (JobDef j in cat.Jobs)
        {
            int n = 0;
            foreach (CrewMember c in sim.Crew) if (c.Job == j) n++;
            if (n > j.slots) { slotsOk = false; log.Add("     " + j.id + " " + n + "/" + j.slots); }
        }
        Check(slotsOk, "no job has more people than slots");
        int heads = 0;
        foreach (CrewMember c in sim.Crew) if (c.Job.head) heads++;
        Check(heads >= 5, "heads of departments present: " + heads);

        // Two minutes of station life.
        Dictionary<CrewMember, Vector2> start = new Dictionary<CrewMember, Vector2>();
        foreach (CrewMember c in sim.Crew) start[c] = c.Position;
        HashSet<CrewActivity> seen = new HashSet<CrewActivity>();
        for (int i = 0; i < 2400; i++)
        {
            sim.Tick(0.05f);
            foreach (CrewMember c in sim.Crew)
            {
                if (c.Activity == CrewActivity.Emergency && !seen.Contains(CrewActivity.Emergency))
                    log.Add("     first emergency at " + (i * 0.05f).ToString("0.0") + " s: " + c.FirstName + " " + c.ActivityText + " hurt " + c.Damage.ToString("0") + " at " + c.Cell.x + "," + c.Cell.y + " " + sim.Map.File.areas[sim.Map.File.area[sim.Map.Index(c.Cell.x, c.Cell.y)]].path);
                seen.Add(c.Activity);
            }
            if (i % 600 == 599)
            {
                Dictionary<string, int> acts = new Dictionary<string, int>();
                foreach (CrewMember c in sim.Crew) { string k = c.Activity + ":" + c.ActivityText; int n0; acts.TryGetValue(k, out n0); acts[k] = n0 + 1; }
                string line = "";
                foreach (KeyValuePair<string, int> kv in acts) line += kv.Key + "=" + kv.Value + " ";
                log.Add("     activities at " + ((i + 1) * 0.05f).ToString("0") + " s: " + line);
            }
        }
        // talk comes from boredom (+0.35 a second while working): within the first minutes of a shift, not on cue
        float talkAt = seen.Contains(CrewActivity.Socializing) ? 120f : -1f;
        for (int i = 0; i < 4800 && talkAt < 0f; i++)
        {
            sim.Tick(0.05f);
            foreach (CrewMember c in sim.Crew) seen.Add(c.Activity);
            if (seen.Contains(CrewActivity.Socializing)) talkAt = 120f + (i + 1) * 0.05f;
        }
        log.Add("     first talk by " + (talkAt < 0f ? "never" : talkAt.ToString("0") + " s"));
        int unsafeTiles = 0, floorTiles = 0;
        Dictionary<string, int> unsafeAreas = new Dictionary<string, int>();
        for (int i = 0; i < map.Width * map.Height; i++)
        {
            if (file.turfKind[i] != StationFile.TurfFloor || sim.Atmos.IsBlocked(i)) continue;
            StationArea ar = file.areas[file.area[i]];
            if (ar.department == "space" || ar.department == "other") continue;
            floorTiles++;
            if (sim.Atmos.Pressure(i) < 70f) { unsafeTiles++; int n; unsafeAreas.TryGetValue(ar.path, out n); unsafeAreas[ar.path] = n + 1; }
        }
        string worst = "";
        foreach (KeyValuePair<string, int> kv in unsafeAreas) if (kv.Value > 5) worst += kv.Key + "=" + kv.Value + " ";
        foreach (Machine dv in sim.MachinesOf("vent"))
        {
            StationArea va = sim.Map.File.areas[dv.Area];
            if (va.path != "/area/security/office" && va.path != "/area/security/prison/upper") continue;
            GasMix vn = sim.PipeNet(dv.PipeA);
            log.Add("     vent " + va.path + " net " + dv.PipeA + " " + (vn != null ? vn.Pressure.ToString("0") : "-") + " kPa env " + sim.EnvPowered(dv.Area) + " on " + dv.On + " tile " + sim.Atmos.Pressure(sim.Map.Index(dv.X, dv.Y)).ToString("0") + " blocked " + sim.Atmos.IsBlocked(sim.Map.Index(dv.X, dv.Y)));
        }
        log.Add("     atmos: unsafe floor tiles " + unsafeTiles + "/" + floorTiles + ", active " + sim.Atmos.ActiveCount + ", breaches " + sim.Breaches.Count + " :: " + worst);
        int moved = 0, insideWalls = 0;
        foreach (CrewMember c in sim.Crew)
        {
            if (c.IsPlayer) continue;
            if ((c.Position - start[c]).magnitude > 3f) moved++;
            if (map.IsSolid(c.Cell.x, c.Cell.y)) insideWalls++;
        }
        Check(moved >= 20, "bots moved around: " + moved + "/30");
        Check(insideWalls == 0, "no bot inside walls (" + insideWalls + ")");
        Check(seen.Contains(CrewActivity.Working) && seen.Contains(CrewActivity.Socializing), "bots work and talk (" + string.Join(",", new List<CrewActivity>(seen).ConvertAll(a => a.ToString()).ToArray()) + ")");
        Check(sim.Radio.Log.Count > 0, "radio traffic: " + sim.Radio.Log.Count + " messages");

        // Player collision.
        CrewMember p = sim.Player;
        Vector2 before = p.Position;
        for (int i = 0; i < 200; i++) sim.MovePlayer(new Vector2(0f, 1f), 0.05f, null);
        Check(!map.IsSolid(p.Cell.x, p.Cell.y) && (p.Position - before).magnitude > 0.1f, "player walks and stops at walls");

        // Camera keeps up with a walking player (60 fps frames, no teleports).
        GameObject camGo = new GameObject("test camera");
        FollowCamera rig = new FollowCamera(camGo.AddComponent<Camera>());
        rig.Target = p;
        rig.SnapTo(p.Position);
        // Walk along a real route down the hallways, steering with player input like the keyboard does.
        List<Int2> route = new List<Int2>();
        Int2 far = map.Hallway[(map.Hallway.IndexOf(p.Cell) + map.Hallway.Count / 2) % map.Hallway.Count];
        sim.Paths.Find(p.Cell, far, p.Access, route);
        Vector2 walkStart = p.Position;
        float worstGap = 0f;
        int node = 0;
        for (int f = 0; f < 600 && node < route.Count; f++)
        {
            Vector2 to = new Vector2(route[node].x + 0.5f, route[node].y + 0.5f) - p.Position;
            if (to.magnitude < 0.2f) { node++; continue; }
            sim.MovePlayer(new Vector2(Mathf.Abs(to.x) > 0.1f ? Mathf.Sign(to.x) : 0f, Mathf.Abs(to.y) > 0.1f ? Mathf.Sign(to.y) : 0f), 1f / 60f, null);
            map.TickDoors(1f / 60f, new List<Vector2> { p.Position });   // doors slide open while walking
            rig.Step(1f / 60f);
            worstGap = Mathf.Max(worstGap, ((Vector2)rig.Position - p.Position).magnitude);
        }
        for (int f = 0; f < 120; f++) { sim.MovePlayer(Vector2.zero, 1f / 60f, null); rig.Step(1f / 60f); }
        float restGap = ((Vector2)rig.Position - p.Position).magnitude;
        Object.DestroyImmediate(camGo);
        Check(restGap < 0.2f && worstGap < 2.5f && (p.Position - walkStart).magnitude > 5f, "camera follows the walking player (walked " + (p.Position - walkStart).magnitude.ToString("0.0")
              + ", worst gap " + worstGap.ToString("0.00") + ", at rest " + restGap.ToString("0.00") + ")"
              + (node < route.Count ? " stuck at " + p.Position + " next " + route[node].x + "," + route[node].y + " solid=" + map.IsSolid(route[node].x, route[node].y) + " door=" + (map.DoorAt(route[node].x, route[node].y) != null) + " edges=" + map.EdgesAt(p.Cell.x, p.Cell.y) + "/" + map.EdgesAt(route[node].x, route[node].y) + " route " + route.Count : ""));

        // Player chat gets an answer.
        int beforeLog = sim.Radio.Log.Count;
        sim.PlayerSpeaks("; Привет, станция!");
        for (int i = 0; i < 100; i++) sim.Tick(0.05f);
        Check(sim.Radio.Log.Count >= beforeLog + 2, "someone answers a greeting on the radio");

        RunSystems(sim);
        RunBuilding(sim);
        RunAtmosBM();
        RunMinerTrip(sim);
        RunChemMachines(sim);
        RunPhones(sim);
        RunThermoPacman(sim);
        RunEngines(sim);
        RunSmallObjects(sim);
        RunAlarmsAndMounts(sim);
        RunCurtainsCabinetsKeycards(sim);
        RunSprayCans(sim);
        RunSuitStorage(sim);
        RunPdaAndBaton(sim);
        RunConstruction(sim);
        RunSectors(sim);
        RunPulling(sim);
        RunDragging(sim);
        RunBodyTemperature(sim);
        RunRailings(sim);
        RunGrenades(sim);
        RunMail(sim);
        RunMeteors(sim);
        RunShuttles(file, cat, engineer);
        RunLevels(file, cat, engineer);
        RunFauna(file, cat, engineer);
        RunMedical(file, cat, cat.Job("doctor"));
        RunGear(file, cat, engineer);
        RunArrival(file, cat, engineer);
        RunConsoles(file, cat, engineer);
        foreach (string l in log) Debug.Log("STARFORGE STATION TEST " + l);
        Debug.Log("STARFORGE STATION TEST RESULT: " + (failures.Count == 0 ? "PASS" : "FAIL (" + failures.Count + ")"));
        return failures.Count == 0;
    }
    /// <summary>BM medbay: get_safe_blood, filled blood packs, the IV drip (inject 10 u of a pack per 2 s, the wrong
    /// type poisons, the needle rips out, taking 4 u per 2 s), the stasis bed (no bleeding, no metabolism), a medic's
    /// transfusion from the blood freezer.</summary>
    static void RunMedical(StationFile file, CrewCatalog cat, JobDef doctor)
    {
        StationSim sf = new StationSim(file, cat, 7171);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Медицины";
        CrewMember p = sf.AddMember(me, doctor, true);
        sf.GenerateCrew(3);
        sf.Threats = false;
        Check(sf.BloodCompatible("A+", "O-") && !sf.BloodCompatible("A+", "B+") && sf.BloodCompatible("AB+", "A-") && !sf.BloodCompatible("O-", "O+") && sf.BloodCompatible("L", "SY") && !sf.BloodCompatible("HF", "SY"),
              "BM get_safe_blood: A+ takes O-, not B+; AB+ takes A-; O- not O+; L takes SY; HF only HF");
        ItemEntity om = sf.SpawnItem("/obj/item/reagent_containers/blood/OMinus", p.Position);
        ItemEntity rnd = sf.SpawnItem("/obj/item/reagent_containers/blood/random", p.Position);
        Check(om != null && om.Chem != null && Mathf.Approximately(om.Chem.Amount(Chem.Blood), 200f) && om.Chem.BloodType == "O-" && rnd != null && rnd.Chem != null && !string.IsNullOrEmpty(rnd.Chem.BloodType) && rnd.Chem.BloodType != "random",
              "blood packs: O- pack holds 200 u of O- blood; the random pack picked " + (rnd != null && rnd.Chem != null ? rnd.Chem.BloodType : "-"));
        Machine drip = sf.MachinesOf("iv_drip").Find(m => sf.InMedbay(m.Cell));
        Machine bed = sf.MachinesOf("stasis").Find(m => sf.Powered(m));
        Check(sf.MachinesOf("iv_drip").Count >= 8 && sf.MachinesOf("stasis").Count >= 4 && drip != null && bed != null,
              "medbay machines: " + sf.MachinesOf("iv_drip").Count + " IV drips, " + sf.MachinesOf("stasis").Count + " stasis beds");
        if (drip == null || bed == null || om == null) return;
        System.Action<float> run = s => { for (float t = 0f; t < s; t += 0.1f) sf.Tick(0.1f); };

        // inject: O- into an A+ patient, 10 u a process from a pack; the blood integrates 1 cl per 2 s
        sf.Teleport(p, drip.Center);
        sf.Rejuvenate(p);
        p.BloodType = "A+";
        p.BloodVolume = 300f;
        string ins = sf.IvInsert(p, drip, om);
        string att = sf.IvAttach(p, drip, p);
        float tox0 = p.Tox;
        run(20.05f);
        float used = 200f - om.Chem.Amount(Chem.Blood);
        bool injected = ins != null && att == null && used >= 90f && used <= 110f && p.BloodVolume > 300f && p.IntegratingBlood > 50f && p.Tox <= tox0 + 0.01f;
        Check(injected, "IV drip, inject: O- pack into A+, " + used.ToString("0") + " u in 20 s (BM 10 per 2 s), blood " + p.BloodVolume.ToString("0") + ", integrating " + p.IntegratingBlood.ToString("0") + ", tox " + p.Tox.ToString("0.0") + " [" + ins + " / " + att + "]");

        // the wrong type poisons: B+ into A+
        sf.IvHand(p, drip);                       // detach
        sf.IvHand(p, drip);                       // eject the O- pack
        StationSim.Blood(p).Remove(Chem.Blood, 1000f);   // BM keeps the first donor's data in mixed blood: start clean
        p.IntegratingBlood = 0f;
        ItemEntity bp = sf.SpawnItem("/obj/item/reagent_containers/blood/BPlus", p.Position);
        sf.IvInsert(p, drip, bp);
        sf.IvAttach(p, drip, p);
        p.Tox = 0f;
        run(10.05f);
        Check(p.Tox >= 2f, "IV drip, incompatible blood: B+ into A+ gives toxin damage (BM rand(2,8) * REM a tick): tox " + p.Tox.ToString("0.0"));

        // the needle rips out when the patient walks away
        float brute0 = p.Brute;
        Int2 away = drip.Cell;
        for (int dx = 3; dx <= 6; dx++) foreach (int sgn in new[] { 1, -1 }) { Int2 c = new Int2(drip.X + dx * sgn, drip.Y); if (!sf.Map.IsSolid(c.x, c.y) && away.x == drip.X) away = c; }
        sf.Teleport(p, new Vector2(away.x + 0.5f, away.y + 0.5f));
        run(2.2f);
        Check(drip.IvPatient == null && p.Brute >= brute0 + 3f, "IV drip: the needle rips out more than a tile away (3 brute to an arm): attached " + (drip.IvPatient != null) + ", brute +" + (p.Brute - brute0).ToString("0"));

        // take: an empty large beaker, 4 u of the patient's blood per process, recorded as their type
        sf.Teleport(p, drip.Center);
        sf.IvHand(p, drip);                       // eject the B+ pack
        string mode = sf.IvHand(p, drip);         // nothing on it: switch to taking
        ItemEntity beaker = sf.SpawnItem("/obj/item/reagent_containers/glass/beaker/large", p.Position);
        sf.IvInsert(p, drip, beaker);
        sf.IvAttach(p, drip, p);
        p.BloodVolume = 560f; p.IntegratingBlood = 0f;
        run(10.05f);
        float taken = beaker.Chem != null ? beaker.Chem.Amount(Chem.Blood) : 0f;
        Check(!drip.IvInject && taken >= 18f && taken <= 22f && beaker.Chem.BloodType == "A+" && p.BloodVolume < 545f,
              "IV drip, take: " + taken.ToString("0") + " u of A+ blood in 10 s (BM 4 per 2 s), donor at " + p.BloodVolume.ToString("0") + " [" + mode + "]");
        sf.IvHand(p, drip);

        // stasis: buckled on a powered bed that is on, the bleeding and the metabolism stop; switched off, they go on
        sf.Teleport(p, bed.Center);
        sf.Rejuvenate(p);
        string lie = sf.DropPersonOn(p, p, bed.Cell, false);
        p.Bleed[1] = 1f;
        ReagentHolder blood = StationSim.Blood(p);
        blood.Add(Chem.Water, 20f, AtmosGrid.T20C);
        float bv0 = p.BloodVolume, w0 = blood.Amount(Chem.Water);
        run(10.05f);
        bool held = sf.InStasis(p) && Mathf.Abs(p.BloodVolume - bv0) < 0.01f && Mathf.Abs(blood.Amount(Chem.Water) - w0) < 0.01f;
        string off = sf.ToggleStasis(p, bed);
        run(10.05f);
        bool resumed = !sf.InStasis(p) && p.BloodVolume < bv0 - 3f && blood.Amount(Chem.Water) < w0;
        Check(held && resumed, "stasis bed: buckled (" + lie + "), in stasis " + held + " (blood " + bv0.ToString("0") + "); " + off + " -> bleeding and metabolism resume (" + resumed + ", blood " + p.BloodVolume.ToString("0") + ")");
        sf.Unbuckle(p, null);
        p.Bleed[1] = 0f;

        // a medic sets up a transfusion: a compatible pack from the blood freezer, the nearest drip wheeled up
        CrewMember medic = sf.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        CrewMember pt = sf.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c != medic);
        bool transfused = false;
        string note = "";
        if (medic != null && pt != null)
        {
            foreach (Machine d in sf.MachinesOf("iv_drip")) d.IvPatient = null;
            // a medbay floor tile two or three steps from a drip, with a free one beside it for the medic
            Vector2 spot = Vector2.zero;
            foreach (Machine d0 in sf.MachinesOf("iv_drip"))
            {
                if (!sf.InMedbay(d0.Cell) || spot != Vector2.zero) continue;
                for (int dx = -3; dx <= 3 && spot == Vector2.zero; dx++)
                    for (int dy = -3; dy <= 3 && spot == Vector2.zero; dy++)
                    {
                        Int2 c = new Int2(d0.X + dx, d0.Y + dy);
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) < 2 || !sf.InMedbay(c) || sf.Map.IsSolid(c.x, c.y) || sf.Map.IsSolid(c.x, c.y + 1) || sf.MachineAt(c) != null) continue;
                        spot = new Vector2(c.x + 0.5f, c.y + 0.5f);
                    }
            }
            sf.Teleport(pt, spot);
            sf.Teleport(medic, spot + new Vector2(0f, 1f));
            pt.BloodType = "O+";
            pt.BloodVolume = 380f;
            note = "[" + (sf.InMedbay(pt.Cell) ? "in medbay" : "NOT in medbay " + pt.Cell.x + "," + pt.Cell.y) + "; " + (sf.BotTransfuse(medic, pt) ?? "set up") + "] ";
            Machine on = sf.MachinesOf("iv_drip").Find(m => m.IvPatient == pt);
            transfused = on != null && on.Beaker != null && on.Beaker.Chem != null && sf.BloodCompatible("O+", on.Beaker.Chem.BloodType) && on.IvInject;
            float v0 = pt.BloodVolume + pt.IntegratingBlood;
            run(6.05f);
            note += on != null ? on.Name + " at " + on.X + "," + on.Y + " with " + (on.Beaker != null ? on.Beaker.Def.name + " " + on.Beaker.Chem.BloodType : "nothing") + ", blood+integrating " + v0.ToString("0") + " -> " + (pt.BloodVolume + pt.IntegratingBlood).ToString("0") : "no drip attached";
            transfused &= pt.BloodVolume + pt.IntegratingBlood > v0;
        }
        Check(transfused, "a medic transfuses O+ from the blood freezer on an IV drip: " + note);
    }
    /// <summary>Shift start: the whole crew rides the arrivals shuttle in with the player and walks off to work.</summary>
    /// <summary>BM consoles: station / atmos alert (station_alert.dm), operating computer (Operating.dm), APC control
    /// (apc_control.dm, CE access) and the slot machine's payouts (slotmachine.dm give_prizes).</summary>
    static void RunConsoles(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim sf = new StationSim(file, cat, 7171);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Консолей";
        CrewMember p = sf.AddMember(me, engineer, true);
        sf.Threats = false;
        int nSA = sf.MachinesOf("station_alert").Count, nAA = sf.MachinesOf("atmos_alert").Count, nSlot = sf.MachinesOf("slot_machine").Count,
            nOp = sf.MachinesOf("operating").Count, nApc = sf.MachinesOf("apc_control").Count;
        Check(nSA > 0 && nAA > 0 && nSlot > 0 && nOp > 0 && nApc > 0, "consoles on Box: station alert " + nSA + ", atmos alert " + nAA + ", slot machines " + nSlot + ", operating " + nOp + ", APC control " + nApc);
        // alerts: a fire alert shows on the station console, not on the atmos one
        Machine fa = sf.MachinesOf("fire_alarm").Count > 0 ? sf.MachinesOf("fire_alarm")[0] : null;
        if (fa != null) sf.FireAlert(fa.Area, fa);
        bool onStation = sf.ActiveAlarms(false).Exists(a => a.Kind == "fire" && fa != null && a.Area == fa.Area);
        bool onAtmos = sf.ActiveAlarms(true).Exists(a => a.Kind == "fire");
        Check(fa != null && onStation && !onAtmos, "alert consoles: fire alarm listed on the station alert console " + onStation + ", not on the atmos one " + !onAtmos);
        // operating computer finds its table
        int withTable = 0;
        foreach (Machine op in sf.MachinesOf("operating")) if (sf.OperatingTableOf(op) != null) withTable++;
        Check(withTable > 0, "operating computers next to an operating table: " + withTable + "/" + nOp);
        // APC control: an engineer is refused, the CE's access passes
        Machine apc = sf.MachinesOf("apc")[0];
        Debug.Log("POWERDIAG at the APC check (t " + sf.Elapsed.ToString("0") + "): " + sf.PowerReport());
        string denied = sf.ApcControlChannel(p, apc, 1, 0);
        sf.GodMode = true;
        string ok = sf.ApcControlChannel(p, apc, 1, 0);
        sf.GodMode = false;
        Check(denied != null && ok == null && apc.Channel[1] == 0, "APC control: engineer refused (" + denied + "), CE access sets lighting off");
        apc.Channel[1] = 2;
        // slot machine: BM payouts
        Machine sm = sf.MachinesOf("slot_machine")[0];
        SlotState s = sf.Slot(sm);
        for (int c = 0; c < 5; c++) { s.Reels[c, 0] = "grape"; s.Reels[c, 1] = "seven"; s.Reels[c, 2] = "banana"; }
        s.Reels[2, 1] = "wild";
        int pot = s.Money;
        sf.SlotPrizes(s, null);
        bool jackpot = s.ResultType == "jackpot" && s.Balance == pot && s.Money == 0;
        s.Balance = 0; s.Money = 3000; s.Bet = 10;
        string[] mid = { "cherry", "cherry", "wild", "cherry", "grape" };
        string[] top = { "star", "grape", "banana", "diamond", "watermelon" };
        for (int c = 0; c < 5; c++) { s.Reels[c, 0] = top[c]; s.Reels[c, 1] = mid[c]; s.Reels[c, 2] = top[4 - c]; }
        sf.SlotPrizes(s, null);
        bool four = s.ResultType == "win" && s.Balance == 100;   // SMALL_PRIZE_BASE 50 x bet 10 / 5
        s.Balance = 0; s.FreeSpins = 0;
        string[] three = { "diamond", "diamond", "diamond", "star", "grape" };
        for (int c = 0; c < 5; c++) { s.Reels[c, 0] = top[c]; s.Reels[c, 1] = three[c]; s.Reels[c, 2] = top[4 - c]; }
        sf.SlotPrizes(s, null);
        bool free = s.ResultType == "small" && s.FreeSpins >= 1 && s.FreeSpins <= 15;
        s.FreeSpins = 0;
        p.Credits = 100;
        string ins = sf.SlotInsert(p, sm, 20);
        string spin = sf.SlotSpin(p, sm);
        int plays = s.Plays;
        for (int t = 0; t < 400 && s.SpinLeft > 0f; t++) sf.Tick(0.1f);
        int back = sf.SlotCashOut(p, sm);
        Check(jackpot && four && free && ins == null && spin == null && s.SpinLeft <= 0f && p.Credits == 80 + back,
              "slot machine: jackpot " + jackpot + ", 4 in a row pays 100 " + four + ", 3 in a row gives free spins " + free + ", a real spin ends: " + s.ResultType + " '" + s.Result + "', " + plays + " plays");
        // battle arcade (arcade/battle.dm): a fight, the enemy's move a second later, a win with gold and a prize
        List<Machine> arcs = sf.MachinesOf("arcade");
        Machine am = arcs.Count > 0 ? arcs[0] : null;
        bool fought = false, enemyMoved = false, won = false, prized = false;
        int itemsBefore = sf.Items.Count;
        if (am != null)
        {
            ArcadeState g = sf.Arcade(am);
            sf.ArcadeAct(p, am, "fight", "0");
            fought = g.Panel == "battle" && g.EnemyHp >= 90 && g.EnemyHp <= 125 && g.Enemy.StartsWith("The ");
            sf.ArcadeAct(p, am, "defend", null);
            bool waiting = !g.PlayerTurn;
            for (int t = 0; t < 15; t++) sf.Tick(0.1f);
            enemyMoved = waiting && g.PlayerTurn && g.Feedback.Length > 0;
            int gold = g.Gold;
            g.EnemyHp = 1;
            sf.ArcadeAct(p, am, "attack", null);
            won = g.Panel == "between" && g.Gold > gold && g.Wins == 1;
            prized = sf.Items.Count > itemsBefore;
        }
        // teleporter (machinery/teleporter.dm): lock on a beacon, engage, walk into the hub, calibrate
        TeleporterRig rig = sf.Teleporters.Find(x => x.Console != null);
        ItemEntity beacon = sf.SpawnItem("/obj/item/beacon", new Vector2(p.Position.x + 3f, p.Position.y));
        string noTarget = rig != null ? sf.TeleporterToggle(rig) : "-";
        bool jumped = false, calibrated = false;
        if (rig != null && beacon != null)
        {
            sf.TeleporterSetTarget(rig, beacon);
            sf.TeleporterToggle(rig);
            sf.TeleporterCalibrate(rig);
            for (int t = 0; t < 110; t++) sf.Tick(0.1f);
            calibrated = rig.Calibrated;
            float tox = p.Tox;
            jumped = sf.TeleportThroughHub(rig, p) && (p.Position - sf.ItemWorldPos(beacon)).magnitude < 1f && p.Tox == tox && !rig.Calibrated;
        }
        Check(rig != null && noTarget == "Цель не задана." && calibrated && jumped, "teleporter: " + sf.Teleporters.Count + " rigs, engage without a target refused, calibration in 10 s " + calibrated + ", jump to the beacon " + jumped);
        // vault bank machine (bank_machine.dm): 200 a tick from the cargo budget, the loot on halting
        List<Machine> banksM = sf.MachinesOf("bank_machine");
        bool siphoned = false;
        if (banksM.Count > 0)
        {
            int budget = sf.CargoBudget, cr = p.Credits;
            sf.BankSiphon(p, banksM[0]);
            for (int t = 0; t < 41; t++) sf.Tick(0.1f);
            int got = sf.BankHalt(p, banksM[0]);
            siphoned = got >= 400 && got <= 600 && sf.CargoBudget == budget - got && p.Credits == cr + got;
        }
        Check(banksM.Count > 0 && siphoned, "bank machine: " + banksM.Count + " in the vault, siphons 200 per 2 s from the cargo budget " + siphoned);
        // implants (implanter.dm, implantcase.dm, implant_chem.dm) and the prisoner management console
        ItemEntity imper = sf.SpawnItem("/obj/item/implanter", p.Position), tcase = sf.SpawnItem("/obj/item/implantcase/tracking", p.Position);
        string load = imper != null && tcase != null ? sf.ImplantHandsUse(p, imper, tcase) : "-";
        string imp1 = imper != null ? sf.Implant(p, p, imper) : "-";
        bool tracked = sf.TrackedImplants("/obj/item/implant/tracking").Exists(x => x.Who == p);
        ItemEntity imper2 = sf.SpawnItem("/obj/item/implanter/tracking", p.Position);
        string dup = imper2 != null ? sf.Implant(p, p, imper2) : "-";
        ItemEntity ccase = sf.SpawnItem("/obj/item/implantcase/chem", p.Position), beaker = sf.SpawnItem("/obj/item/reagent_containers/glass/beaker", p.Position), imper3 = sf.SpawnItem("/obj/item/implanter", p.Position);
        string fill = "-", chemImp = "-", inj = "-", deniedInj = "-";
        float before = 0f, after = 0f;
        if (ccase != null && beaker != null && imper3 != null)
        {
            beaker.Units = 20f;
            fill = sf.ImplantHandsUse(p, beaker, ccase);
            sf.ImplantHandsUse(p, imper3, ccase);
            chemImp = sf.Implant(p, p, imper3);
            StationSim.TrackedImplant ti = sf.TrackedImplants("/obj/item/implant/chem").Find(x => x.Who == p);
            deniedInj = sf.ChemImplantInject(p, p, ti.Implant, 5f);
            sf.GodMode = true;
            before = p.Chem != null ? p.Chem.Total : 0f;
            inj = sf.ChemImplantInject(p, p, ti.Implant, 5f);
            after = p.Chem != null ? p.Chem.Total : 0f;
            sf.GodMode = false;
        }
        Check(load.StartsWith("Имплант заряжен") && tracked && dup.Contains("уже есть") && fill.StartsWith("Вы заливаете") && deniedInj == "Доступ запрещён." && after - before >= 4.9f && sf.MachinesOf("prisoner").Count > 0,
              "implants: case → implanter (" + load + "), tracking on the console " + tracked + ", one per body (" + dup + "), chem case filled (" + fill + "), " + chemImp + ", engineer refused, brig access injects " + (after - before) + " u; consoles " + sf.MachinesOf("prisoner").Count);
        // hand labeler (handlabeler.dm) and broom (broom.dm)
        ItemEntity lab = sf.SpawnItem("/obj/item/hand_labeler", p.Position), tgt = sf.SpawnItem("/obj/item/storage/toolbox/mechanical", p.Position);
        string offTry = lab != null && tgt != null ? sf.LabelItem(p, lab, tgt) : "-";
        sf.SetLabeler(p, lab, true, "Инженерия");
        string lr = sf.LabelItem(p, lab, tgt);
        bool labeled = offTry == null && lr != null && StationSim.ItemName(tgt).EndsWith("(Инженерия)") && sf.LabelsLeft(lab) == StationSim.LabelsMax - 1;
        Int2 here = p.Cell;
        ItemEntity junk1 = sf.SpawnItem("/obj/item/trash/candy", new Vector2(here.x + 0.5f, here.y + 0.5f)), junk2 = sf.SpawnItem("/obj/item/trash/chips", new Vector2(here.x + 0.5f, here.y + 0.5f));
        p.Facing = 2;
        int swept = sf.Sweep(p, here, false);
        bool moved = junk1 != null && Mathf.FloorToInt(junk1.Pos.x) == here.x + 1 && sf.ItemsAt(new Int2(here.x + 1, here.y)) != null && sf.ItemsAt(new Int2(here.x + 1, here.y)).Contains(junk1);
        Check(labeled && (swept >= 2 && moved || !sf.Map.Passable(here.x + 1, here.y, null)), "labeler: off does nothing, on renames to '" + StationSim.ItemName(tgt) + "', " + sf.LabelsLeft(lab) + " labels left; broom swept " + swept + " east " + moved);
        // toilet (watercloset.dm): the lid, the cistern stash, water from the bowl
        List<Machine> toilets = sf.MachinesOf("toilet");
        bool lid = false, stash = false, water = false;
        if (toilets.Count > 0)
        {
            Machine wc = toilets[0];
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            bool was = wc.Opened;
            sf.UseToilet(p, wc);
            lid = wc.Opened != was;
            if (wc.Opened) sf.UseToilet(p, wc);                          // lid down for the cistern
            sf.ToiletCistern(p, wc);
            ItemEntity pen = sf.SpawnItem("/obj/item/pen", p.Position);
            sf.PickUpActive(p, pen);
            string put = sf.UseToilet(p, wc);
            string took = sf.UseToilet(p, wc);
            stash = put != null && put.StartsWith("Вы аккуратно") && took != null && took.Contains("находите") && p.HeldItem == pen;
            sf.Drop(p, pen);
            ItemEntity cup = sf.SpawnItem("/obj/item/reagent_containers/glass/beaker", p.Position);
            if (wc.Flip) sf.ToiletCistern(p, wc);                        // cistern lid back: a hand on an open cistern searches it
            if (!wc.Opened) sf.UseToilet(p, wc);                        // lid up (BM: a container does nothing on a shut lid)
            sf.PickUpActive(p, cup);
            string bowl = sf.UseToilet(p, wc);
            water = bowl != null && cup.Units > 0f;
        }
        Check(toilets.Count > 0 && lid && stash && water, "toilet: " + toilets.Count + " on Box, lid " + lid + ", cistern stash " + stash + ", water from the bowl " + water);
        // linen bin and bedsheets (bedsheet_bin.dm)
        List<Machine> bins = sf.MachinesOf("linen_bin");
        bool tookSheet = false, hid = false, torn = false;
        if (bins.Count > 0)
        {
            Machine lb = bins.Find(x => x.Type == "/obj/structure/bedsheetbin") ?? bins[0];
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            int left = sf.LinenLeft(lb);
            ItemEntity hiddenPen = sf.SpawnItem("/obj/item/pen", p.Position);
            sf.PickUpActive(p, hiddenPen);
            string hide = sf.UseLinenBin(p, lb);
            string take = sf.UseLinenBin(p, lb);
            tookSheet = p.HeldItem != null && StationSim.IsBedsheet(p.HeldItem.Def) && sf.LinenLeft(lb) == left - 1;
            hid = hide != null && hide.StartsWith("Вы прячете") && take.Contains("выпадает");
            ItemEntity cutters = sf.SpawnItem("/obj/item/wirecutters", p.Position);
            p.ActiveHand = 1; sf.PickUpActive(p, cutters); p.ActiveHand = 0;
            string tear = p.HeldItem != null && cutters != null ? sf.TearBedsheet(p, p.HeldItem, cutters) : null;
            torn = tear != null && tear.Contains("(3)");
        }
        Check(bins.Count > 0 && tookSheet && hid && torn, "linen: " + bins.Count + " bins on Box, a sheet out of a bin " + tookSheet + ", a pen hidden among the sheets falls out " + hid + ", wirecutters tear a sheet into 3 cloth " + torn);
        // tape recorder (taperecorder.dm): records speech in earshot with timestamps, plays it back, prints it
        ItemEntity rec = sf.SpawnItem("/obj/item/taperecorder", p.Position);
        bool recorded = false, played = false, printed = false, ejected = false;
        if (rec != null)
        {
            sf.RecorderRecord(p, rec);
            for (int t = 0; t < 30; t++) sf.Tick(0.1f);
            sf.Say(p, "Проверка записи");
            for (int t = 0; t < 30; t++) sf.Tick(0.1f);
            sf.RecorderStop(p, rec);
            TapeState ts = sf.TapeIn(rec).TapeData;
            recorded = ts != null && ts.Lines.Count == 1 && ts.Lines[0].StartsWith("[00:03]") && ts.Lines[0].EndsWith("Проверка записи") && ts.Used >= 5.9f;
            int msgs = 0;
            sf.RecorderPlay(p, rec);
            for (int t = 0; t < 20; t++) sf.Tick(0.1f);
            played = msgs == 0 && sf.Radio.Log.Exists(m => m.Speaker == rec.Def.name && m.Text.Contains("Проверка записи")) && rec.Mode == 0;
            int items = sf.Items.Count;
            printed = sf.RecorderPrint(p, rec) == "Диктофон печатает расшифровку." && sf.Items.Count == items + 1;
            ejected = sf.RecorderEject(p, rec) == "Вы достаёте кассету." && sf.TapeIn(rec) == null;
        }
        Check(recorded && played && printed && ejected, "tape recorder: line at [00:03] recorded " + recorded + ", played back " + played + ", transcript printed " + printed + ", tape ejected " + ejected);
        // sticky tape (stacks/tape.dm) and embedding
        // the thrower on open floor: three clear tiles to the east (where it stood may be against a wall)
        Vector2 stHome = p.Position;
        for (int stR = 0; stR < 30 && sf.Map.IsSolid((int)(p.Position.x + 1f), (int)p.Position.y); stR++)
            for (int stY = -stR; stY <= stR; stY++)
                for (int stX = -stR; stX <= stR; stX++)
                {
                    int stCx = (int)stHome.x + stX, stCy = (int)stHome.y + stY;
                    bool stOk = true;
                    for (int stK = 0; stK <= 3 && stOk; stK++) if (sf.Map.IsSolid(stCx + stK, stCy) || sf.Map.DoorAt(stCx + stK, stCy) != null) stOk = false;
                    if (stOk && sf.Map.IsSolid((int)(p.Position.x + 1f), (int)p.Position.y)) p.Position = new Vector2(stCx + 0.5f, stCy + 0.5f);
                }
        ItemEntity roll = sf.SpawnItem("/obj/item/stack/sticky_tape/super", p.Position), ball = sf.SpawnItem("/obj/item/toy/beach_ball", p.Position);
        CrewMember mark = sf.AddMember(new CharacterProfile { name = "Мишень Ленты" }, engineer, false);
        bool wrapped = false, stuck = false, pulled = false;
        string stPick = "-", stThrow = "-";
        if (roll != null && ball != null && mark != null)
        {
            int rollAmount = roll.Amount;
            string w = sf.WrapWithTape(p, roll, ball);
            wrapped = w != null && ball.Sticky == 2 && StationSim.ItemName(ball).StartsWith("суперлипкий") && (rollAmount <= 1 || roll.Amount == rollAmount - 1);
            Vector2 markDir = Vector2.right;
            foreach (Vector2 md in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
            {
                bool clear = true;
                for (int ms = 1; ms <= 2; ms++) { Vector2 mq = p.Position + md * ms; if (sf.Map.IsSolid((int)mq.x, (int)mq.y) || sf.Map.DoorAt((int)mq.x, (int)mq.y) != null) clear = false; }
                if (clear) { markDir = md; break; }
            }
            mark.Position = p.Position + markDir * 2f;
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            stPick = sf.PickUpActive(p, ball);
            stThrow = sf.Throw(p, mark.Position);
            stuck = mark.Embedded.Contains(ball) && ball.EmbeddedIn == mark && (sf.ItemWorldPos(ball) - mark.Position).magnitude < 0.01f;
            mark.Hands[0] = null; mark.Hands[1] = null; mark.ActiveHand = 0;
            stThrow += " [in " + (ball.EmbeddedIn != null ? ball.EmbeddedIn.Name + "@" + ball.EmbeddedIn.Position : "-") + ", holder " + (ball.Holder != null ? ball.Holder.Name : "-") + ", pos " + ball.Pos + ", solid " + sf.Map.IsSolid((int)(p.Position.x + markDir.x), (int)(p.Position.y + markDir.y)) + ", range " + StationSim.ThrowRange(ball) + ", anchored " + ball.Def.anchored + ", sticky " + ball.Sticky + "]";
            string pr = sf.PullOutEmbedded(mark);
            pulled = pr != null && mark.HeldItem == ball && mark.Embedded.Count == 0;
        }
        Check(wrapped && stuck && pulled, "sticky tape: super sticky wrap " + wrapped + ", thrown ball sticks to the target " + stuck + ", pulled out by hand " + pulled + " (at " + p.Position + ", mark " + (mark != null ? mark.Position.ToString() : "-") + ", ball " + (ball != null ? sf.ItemWorldPos(ball).ToString() : "-") + ", can act " + p.CanAct + ", lying " + p.Lying + ", stun " + p.Stun + ", knock " + p.Knockdown + ", stamcrit " + p.StamCrit + ", held " + (p.HeldItem != null ? p.HeldItem.Def.type : "-") + ", pick " + stPick + ", throw " + stThrow + ")");
        // radio listening (radio.dm receive): no headset, only a radio or intercom in earshot on the frequency
        ItemEntity ears;
        if (p.Worn.TryGetValue("ears", out ears)) { p.Worn.Remove("ears"); if (ears != null) { ears.Holder = null; ears.Pos = p.Position + new Vector2(20f, 0f); } }   // put away, out of earshot
        bool deaf = !sf.HearsRadio(p, "Общий");
        string radioNear = "god " + sf.GodMode + ", silicon " + p.IsSilicon + ", isdeaf " + sf.IsDeaf(p) + "; ";
        foreach (ItemEntity rn in sf.Items) if (StationSim.IsRadio(rn.Def) && (rn.Holder == p || (sf.ItemWorldPos(rn) - p.Position).magnitude < 4f)) radioNear += "[" + rn.Def.type + " muted " + rn.Muted + " holder " + (rn.Holder != null ? rn.Holder.Name : "-") + "] ";
        foreach (ItemEntity rn in sf.Items) if (rn.Def.type.StartsWith("/obj/item/radio") && (sf.ItemWorldPos(rn) - p.Position).magnitude < 8f) radioNear += rn.Def.type + "@" + sf.ItemWorldPos(rn) + (rn.Holder != null ? "(" + rn.Holder.Name + ")" : "") + " ";
        ItemEntity hr = sf.SpawnItem("/obj/item/radio", p.Position + new Vector2(1f, 0f));
        sf.Tick(1.1f);
        bool nearRadio = hr != null && sf.HearsRadio(p, "Общий");
        if (hr != null) sf.ToggleRadioSpeaker(p, hr);
        sf.Tick(1.1f);
        bool muted = !sf.HearsRadio(p, "Общий");
        if (ears != null) { p.Worn["ears"] = ears; ears.Holder = p; }
        bool headset = ears == null || sf.HearsRadio(p, "Общий");
        Check(deaf && nearRadio && muted && headset, "radio listening: no headset deaf " + deaf + ", a radio next to you on 145.9 " + nearRadio + ", its speaker off " + muted + ", with the headset back " + headset + " (at " + p.Position + "; radios near: " + radioNear + ")");
        // gas tanks and the tank transfer valve (tanks.dm check_status, transfer_valve.dm)
        ItemEntity o2t = sf.SpawnItem("/obj/item/tank/internals/oxygen", p.Position), plt = sf.SpawnItem("/obj/item/tank/internals/plasma", p.Position);
        bool populated = false, merged = false, boomed = false, safeCold = false;
        if (o2t != null && plt != null)
        {
            populated = Mathf.Abs(sf.TankAir(o2t).Pressure - 6f * StationSim.OneAtmosphere) < 5f && Mathf.Abs(sf.TankAir(plt).Pressure - 3f * StationSim.OneAtmosphere) < 5f;
            // a cold mix just sits there
            ItemEntity ttv0 = sf.SpawnItem("/obj/item/transfer_valve", p.Position + new Vector2(0f, 3f));
            ItemEntity c1 = sf.SpawnItem("/obj/item/tank/internals/oxygen", p.Position), c2 = sf.SpawnItem("/obj/item/tank/internals/plasma", p.Position);
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            sf.PickUpActive(p, ttv0); p.ActiveHand = 1; sf.PickUpActive(p, c1); sf.AttachToValve(p, ttv0, c1); sf.PickUpActive(p, c2); sf.AttachToValve(p, ttv0, c2); p.ActiveHand = 0;
            sf.ToggleTransferValve(ttv0);
            for (int t = 0; t < 30; t++) sf.Tick(0.1f);
            safeCold = sf.Items.Contains(ttv0) && sf.ValveTank(ttv0, 1).Air.Volume >= 139f;
            // a hot plasma tank and oxygen: the valve opens on a signal and the tank fragments
            sf.TankAir(plt).Temp = 1000f;
            ItemEntity ttv = sf.SpawnItem("/obj/item/transfer_valve", p.Position);
            ItemEntity sig = sf.SpawnItem("/obj/item/assembly/signaler", p.Position);
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            sf.PickUpActive(p, ttv); p.ActiveHand = 1;
            sf.PickUpActive(p, o2t); sf.AttachToValve(p, ttv, o2t);
            sf.PickUpActive(p, plt); sf.AttachToValve(p, ttv, plt);
            sf.PickUpActive(p, sig); sf.AttachToValve(p, ttv, sig);
            p.ActiveHand = 0;
            sf.Drop(p, ttv);
            sf.SendSignal(p, sig.SigFreq, sig.SigCode);
            merged = ttv.On && sf.ValveTank(ttv, 1).Air.Volume >= 139f;
            for (int t = 0; t < 40 && sf.Items.Contains(ttv); t++) sf.Tick(0.1f);
            boomed = !sf.Items.Contains(ttv);
        }
        Check(populated && safeCold && merged && boomed, "gas tanks: populate_gas 6 atm O2 / 3 atm plasma " + populated + ", a cold mix holds " + safeCold + ", a signal opens the valve " + merged + ", a hot mix fragments the tank " + boomed);
        // home-made chemical grenade (chem_grenade.dm): cable, two beakers, screwdriver, 5 s, the mix reacts where it lies
        ItemEntity casing = sf.SpawnItem("/obj/item/grenade/chem_grenade", p.Position);
        ItemEntity coil = sf.SpawnItem("/obj/item/stack/cable_coil", p.Position), b1 = sf.SpawnItem("/obj/item/reagent_containers/glass/beaker", p.Position), b2 = sf.SpawnItem("/obj/item/reagent_containers/glass/beaker", p.Position);
        ItemEntity sdriver = sf.SpawnItem("/obj/item/screwdriver", p.Position);
        bool built = false, went = false;
        string earlyArm = "-";
        if (casing != null && coil != null && b1 != null && b2 != null && sdriver != null)
        {
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            sf.PickUpActive(p, casing); p.ActiveHand = 1;
            earlyArm = sf.CasingUse(p, casing, sdriver);
            sf.PickUpActive(p, coil); sf.CasingUse(p, casing, coil);
            b1.Chem = new ReagentHolder(50f); b1.Chem.Add("/datum/reagent/potassium", 10f, AtmosGrid.T20C);
            b2.Chem = new ReagentHolder(50f); b2.Chem.Add(Chem.Water, 10f, AtmosGrid.T20C);
            sf.PickUpActive(p, b1); sf.CasingUse(p, casing, b1);
            sf.PickUpActive(p, b2); sf.CasingUse(p, casing, b2);
            sf.PickUpActive(p, sdriver); string seal = sf.CasingUse(p, casing, sdriver);
            built = casing.Mode == StationSim.CasingReady && sf.CasingBeakers(casing).Count == 2 && seal != null;
            p.ActiveHand = 0;
            int fx = sf.ChemEffects;
            sf.PrimeGrenade(p, casing);
            sf.Drop(p, casing);
            for (int t = 0; t < 60 && sf.Items.Contains(casing); t++) sf.Tick(0.1f);
            went = !sf.Items.Contains(casing) && sf.ChemEffects > fx;
        }
        Check(earlyArm != null && earlyArm.Contains("механизм") && built && went, "chem grenade: needs a trigger first, wired + 2 beakers + screwdriver = ready " + built + ", 5 s later potassium meets water and reacts " + went);
        // husks and Strange Reagent (become_husk, strange_reagent reaction_mob / do_strange_reagent_revival)
        {
            StationSim sr = new StationSim(file, cat, 5151);
            CrewMember doc = sr.AddMember(new CharacterProfile { name = "Врач Хаска" }, engineer, true);
            sr.Threats = false;
            CrewMember burnt = sr.AddMember(new CharacterProfile { name = "Обгоревший" }, engineer, false);
            CrewMember beaten = sr.AddMember(new CharacterProfile { name = "Избитый" }, engineer, false);
            burnt.Position = doc.Position; beaten.Position = doc.Position;
            burnt.Burn = 350f; sr.Die(burnt);
            beaten.Brute = 150f; sr.Die(beaten);
            for (int t = 0; t < 25; t++) sr.Tick(0.1f);
            bool husked = burnt.Husk && !beaten.Husk;
            sr.SpawnItem("/obj/item/defibrillator", doc.Position);
            ItemEntity defib = sr.SpawnItem("/obj/item/defibrillator", doc.Position);
            doc.Hands[0] = null; doc.ActiveHand = 0; sr.PickUpActive(doc, defib);
            string d = sr.Defibrillate(doc, burnt);
            ItemEntity pill = sr.SpawnItem("/obj/item/reagent_containers/pill", doc.Position);
            pill.Chem = new ReagentHolder(50f); pill.Chem.Add(StationSim.StrangeReagent, 20f, AtmosGrid.T20C);
            sr.Medicate(doc, beaten, pill);
            bool notYet = beaten.Dead;
            for (int t = 0; t < 80; t++) sr.Tick(0.1f);
            Check(husked && d != null && d.Contains("хаск") && notYet && !beaten.Dead && beaten.Brute < 150f,
                  "husk and Strange Reagent: 350 burn makes a husk " + husked + ", defib refused (" + d + "), 20 u revive a 150-brute body after 7 s " + (!beaten.Dead) + " (brute " + Mathf.RoundToInt(beaten.Brute) + ")");
        }
        // ears (ears.dm) and appendicitis (appendicitis.dm, appendix.dm)
        {
            StationSim ea = new StationSim(file, cat, 4141);
            CrewMember me2 = ea.AddMember(new CharacterProfile { name = "Слушатель" }, engineer, true);
            ea.Threats = false;
            ItemEntity earsWorn;
            if (me2.Worn.TryGetValue("ears", out earsWorn)) me2.Worn.Remove("ears");
            ea.Detonate("/obj/item/grenade/flashbang", me2.Position + new Vector2(2f, 0f), null);
            bool deafNow = ea.IsDeaf(me2) && !ea.HearsRadio(me2, "Общий");
            for (int t = 0; t < 400 && me2.Deaf > 0f; t++) ea.Tick(0.1f);
            bool recovers = !ea.IsDeaf(me2);
            CrewMember sick = ea.AddMember(new CharacterProfile { name = "Аппендицит" }, engineer, false);
            ea.StartAppendicitis(sick);
            sick.Appendicitis = 3; sick.Organ[StationSim.Appendix] = 100f;
            float tox = sick.Tox;
            for (int t = 0; t < 41; t++) ea.Tick(0.1f);
            bool poisons = sick.Tox >= tox + 4f;
            ea.RemoveOrgan(sick, StationSim.Appendix, sick.Position);
            for (int t = 0; t < 21; t++) ea.Tick(0.1f);
            bool cured = sick.Appendicitis == 0;
            Check(deafNow && recovers && poisons && cured, "ears and appendix: a flashbang deafens (no radio either) " + deafNow + ", hearing comes back " + recovers + ", a failing appendix poisons " + poisons + ", taking it out cures appendicitis " + cured);
        }
        // diseases (datums/diseases, _disease.dm stage_act / spread)
        {
            StationSim ds = new StationSim(file, cat, 3131);
            CrewMember pz = ds.AddMember(new CharacterProfile { name = "Пациент Зеро" }, engineer, true);
            ds.Threats = false;
            CrewMember near = ds.AddMember(new CharacterProfile { name = "Сосед" }, engineer, false);
            near.Position = pz.Position;
            ItemEntity mask;
            if (near.Worn.TryGetValue("mask", out mask)) near.Worn.Remove("mask");
            DiseaseDef flu = StationSim.DiseaseByType("/datum/disease/flu");
            bool loaded = flu != null && flu.cures.Length > 0 && flu.airborne && flu.effects.Length > 0;
            ds.Infect(pz, flu);
            for (int t = 0; t < 600 && !ds.HasDisease(near, "/datum/disease/flu"); t++) { near.Position = pz.Position; near.Path.Clear(); near.Worn.Remove("mask"); ds.Tick(0.1f); }   // the neighbour stays put, bare-faced
            bool spread = ds.HasDisease(near, "/datum/disease/flu");
            StationSim.Blood(pz).Add("/datum/reagent/medicine/spaceacillin", 15f, 310f);
            for (int t = 0; t < 3000 && ds.HasDisease(pz, "/datum/disease/flu"); t++) { ds.Tick(0.1f); if (StationSim.Blood(pz).Amount("/datum/reagent/medicine/spaceacillin") < 5f) StationSim.Blood(pz).Add("/datum/reagent/medicine/spaceacillin", 10f, 310f); }
            bool cured = !ds.HasDisease(pz, "/datum/disease/flu") && pz.DiseaseResist.Contains("/datum/disease/flu");
            bool immune = !ds.Infect(pz, flu);
            Check(loaded && spread && cured && immune, "diseases: " + StationSim.DiseaseData.diseases.Length + " from BM, the flu spreads through the air " + spread + ", spaceacillin cures it " + cured + ", resistance after " + immune);
        }
        // cargo exports (exports.dm): prices, elasticity, recovery
        {
            StationSim ex = new StationSim(file, cat, 2121);
            ex.AddMember(new CharacterProfile { name = "Грузчик" }, engineer, true);
            ex.Threats = false;
            ItemEntity dia = ex.SpawnItem("/obj/item/stack/sheet/mineral/diamond", Vector2.zero), dia2 = ex.SpawnItem("/obj/item/stack/sheet/mineral/diamond", Vector2.zero);
            ItemEntity junk = ex.SpawnItem("/obj/item/trash/candy", Vector2.zero);
            int sold1 = 0, sold2 = 0, n;
            if (dia != null && dia2 != null && junk != null)
            {
                dia.Amount = 10; dia2.Amount = 10;
                sold1 = ex.SellExports(new List<ItemEntity> { dia, junk }, out n);
                sold2 = ex.SellExports(new List<ItemEntity> { dia2 }, out n);
            }
            // diamond 250 cr, k 1/200: 250 * 200 * (1 - e^-0.05) = 2438 for ten; the next ten sell lower
            Check(StationSim.ExportData.exports.Length > 300 && Mathf.Abs(sold1 - 2438) <= 2 && sold2 < sold1 && sold2 > 2200 && !ex.Items.Contains(junk),
                  "cargo exports: " + StationSim.ExportData.exports.Length + " BM prices; ten diamonds sell for " + sold1 + " cr, the next ten " + sold2 + " (elastic), unsold junk goes too");
        }
        // cargo bounties (bounty.dm): setup, shipping, claiming
        {
            StationSim bo = new StationSim(file, cat, 1717);
            bo.AddMember(new CharacterProfile { name = "Квартирмейстер" }, engineer, true);
            bo.Threats = false;
            StationSim.Bounty target = null;
            List<ItemEntity> crate = new List<ItemEntity>();
            int highs = 0;
            foreach (StationSim.Bounty x in bo.Bounties)
            {
                if (x.HighPriority) highs++;
                if (target != null || x.Def.count > 5 || x.Def.wanted[0].StartsWith("/obj/item/stack")) continue;
                ItemEntity probe = bo.SpawnItem(x.Def.wanted[0], Vector2.zero);
                if (probe == null) continue;
                target = x;
                crate.Add(probe);
                for (int k = 1; k < x.Def.count; k++) crate.Add(bo.SpawnItem(x.Def.wanted[0], Vector2.zero));
            }
            ItemEntity spare = bo.SpawnItem("/obj/item/trash/candy", Vector2.zero);
            if (spare != null) crate.Add(spare);
            int took = bo.ShipBounties(crate), budget0 = bo.CargoBudget;
            string claim = target != null ? bo.ClaimBounty(target) : "";
            Check(bo.Bounties.Count >= 15 && highs == 1 && target != null && took == target.Def.count && target.Claimed && bo.CargoBudget == budget0 + target.Reward
                  && crate.Count == (spare != null ? 1 : 0) && bo.ClaimBounty(target) == "Уже получено.",
                  "cargo bounties: " + bo.Bounties.Count + " from BM, " + highs + " high priority; '" + (target != null ? target.Def.name : "?") + "' took " + took + " things, claim: " + claim);
        }
        // supply packs (packs.dm): the BM catalogue, a locked crate for a security order
        {
            StationSim sp = new StationSim(file, cat, 1313);
            sp.AddMember(new CharacterProfile { name = "Карго-техник" }, engineer, true);
            sp.Threats = false;
            CargoPack armor = sp.CargoPacks.Find(pk => pk.Crate != null && pk.Crate.StartsWith("/obj/structure/closet/crate/secure") && pk.Access.Length > 0 && pk.Items.Length >= 2);
            Machine box = null;
            string shut = "", opened = "";
            if (armor != null)
            {
                box = sp.SpawnSupplyCrate(armor, sp.Player.Cell);
                if (box != null)
                {
                    CrewMember nobody = sp.AddMember(new CharacterProfile { name = "Посторонний" }, engineer, false);
                    nobody.Access = new AccessSet(new[] { 13 });
                    shut = sp.ToggleCloset(nobody, box) ?? "открыл";
                    sp.Player.Access = new AccessSet(armor.Access);
                    opened = sp.ToggleLock(sp.Player, box) ?? (sp.ToggleCloset(sp.Player, box) ?? "открыл");
                }
            }
            Check(sp.CargoPacks.Count > 300 && armor != null && box != null && box.Contents.Count == 0 && shut.StartsWith("Заперто") && opened == "открыл" && box.Opened,
                  "supply packs: " + sp.CargoPacks.Count + " in the catalogue; '" + (armor != null ? armor.Name : "?") + "' comes locked (" + shut + "), access opens it and the contents fall out");
        }
        // disposal pipes (pipe.dm, pipe_sorting.dm): a parcel tagged for a sorter goes to its outlet, not the dump
        {
            StationSim ds = new StationSim(file, cat, 1414);
            ds.AddMember(new CharacterProfile { name = "Почтальон" }, engineer, true);
            ds.Threats = false;
            ds.Player.Hands[0] = null; ds.Player.Hands[1] = null;
            // a bin with a trunk, and a sorter downstream of it on Box
            Machine dbin = null;
            StationSim.DisposalPipe sorter = null;
            foreach (Machine bm2 in ds.MachinesOf("disposal"))
            {
                if (dbin != null) break;
                if (ds.DisposalPipesAt(bm2.Cell) == null) continue;
                dbin = bm2;
            }
            int pipesTotal = ds.Map.File.disposals.Length;
            ItemEntity wrapRoll = ds.SpawnItem("/obj/item/stack/packageWrap", ds.Player.Position), tagr = ds.SpawnItem("/obj/item/dest_tagger", ds.Player.Position);
            ItemEntity cargoBox = ds.SpawnItem("/obj/item/toy/crayon/red", ds.Player.Position);
            string wrapMsg = "", landed = "";
            ItemEntity parcel = null;
            int travelled = 0;
            if (dbin != null && wrapRoll != null && tagr != null && cargoBox != null)
            {
                ds.Give(ds.Player, wrapRoll);
                wrapMsg = ds.WrapItem(ds.Player, wrapRoll, cargoBox);
                parcel = ds.Player.Hands[0] != null && StationSim.IsParcel(ds.Player.Hands[0].Def) ? ds.Player.Hands[0] : ds.Player.Hands[1];
                tagr.Mode = 1;   // Disposals
                if (parcel != null) ds.TagParcel(tagr, parcel);
                if (parcel != null) { ds.Player.Hands[0] = null; ds.Player.Hands[1] = null; parcel.Holder = null; parcel.Container = dbin; dbin.Contents.Add(parcel); }
                ds.Flush(dbin);
                for (int k = 0; k < 600 && ds.DisposalHolders.Count > 0; k++) { ds.Tick(0.05f); travelled++; }
                if (parcel != null && parcel.Container == null && parcel.Holder == null) landed = "(" + Mathf.FloorToInt(parcel.Pos.x) + "," + Mathf.FloorToInt(parcel.Pos.y) + ")";
            }
            Check(pipesTotal > 900 && dbin != null && parcel != null && parcel.Mode == 1 && parcel.Contents.Contains(cargoBox) && ds.DisposalHolders.Count == 0 && landed.Length > 0
                  && (Mathf.FloorToInt(parcel.Pos.x) != dbin.X || Mathf.FloorToInt(parcel.Pos.y) != dbin.Y),
                  "disposal pipes: " + pipesTotal + " BM pipes; " + wrapMsg + " Tagged Disposals, flushed, after " + travelled + " ticks it came out at " + landed);
        }
        // detective work (detectivework): prints on what is handled, gloves hide them, blood on a weapon, the scanner's report
        {
            StationSim fo = new StationSim(file, cat, 1515);
            fo.AddMember(new CharacterProfile { name = "Детектив" }, engineer, true);
            CrewMember suspect = fo.AddMember(new CharacterProfile { name = "Подозреваемый" }, engineer, false);
            CrewMember victimF = fo.AddMember(new CharacterProfile { name = "Потерпевший" }, engineer, false);
            fo.Threats = false;
            ItemEntity knife = fo.SpawnItem("/obj/item/kitchen/knife", suspect.Position);
            ItemEntity glovesF = fo.SpawnItem("/obj/item/clothing/gloves/color/black", suspect.Position);
            ItemEntity cup = fo.SpawnItem("/obj/item/reagent_containers/food/drinks/drinkingglass", suspect.Position);
            ItemEntity scannerF = fo.SpawnItem("/obj/item/detective_scanner", fo.Player.Position);
            string scanKnife = "", scanCup = "", report = "";
            bool printOnKnife = false, noPrintOnCup = false, bloodOnKnife = false;
            if (knife != null && glovesF != null && cup != null && scannerF != null)
            {
                suspect.Hands[0] = null; suspect.Hands[1] = null; suspect.Worn.Remove("gloves");
                fo.Give(suspect, knife);
                fo.AddBlood(knife, victimF);
                printOnKnife = fo.TracesOf(knife).Prints.Contains(fo.FingerprintOf(suspect));
                bloodOnKnife = fo.TracesOf(knife).Blood.ContainsValue(victimF.BloodType);
                suspect.Worn["gloves"] = glovesF; glovesF.Holder = suspect;
                suspect.Hands[0] = null; suspect.Hands[1] = null;
                fo.Give(suspect, cup);
                noPrintOnCup = !fo.TracesOf(cup).Prints.Contains(fo.FingerprintOf(suspect)) && fo.TracesOf(glovesF).Prints.Contains(fo.FingerprintOf(suspect));
                knife.Pos = fo.Player.Position; cup.Pos = fo.Player.Position;
                fo.Player.Hands[0] = null; fo.Player.Hands[1] = null;
                fo.Give(fo.Player, scannerF);
                scanKnife = fo.ForensicScan(fo.Player, scannerF, knife, null);
                scannerF.ReadyAt = 0f;
                scanCup = fo.ForensicScan(fo.Player, scannerF, cup, null);
                scannerF.ReadyAt = 0f;
                report = fo.PrintForensicReport(fo.Player, scannerF);
            }
            Check(printOnKnife && bloodOnKnife && noPrintOnCup && scanKnife.Contains("отпечатков 1") && scanKnife.Contains("кровь 1") && report.StartsWith("Сканер печатает отчёт FR-1")
                  && fo.ScannerLog(scannerF).Count == 0,
                  "detective work: bare hands leave a print on the knife, gloves keep it off the glass; scanner: '" + scanKnife + "' / '" + scanCup + "'; " + report);
        }
        // library (modules/library): bookcases load their books, manuals have text and refuse a pen, the binder makes a book
        {
            StationSim li = new StationSim(file, cat, 1616);
            li.AddMember(new CharacterProfile { name = "Библиотекарь" }, engineer, true);
            li.Threats = false;
            int shelved = 0, cases = li.MachinesOf("bookcase").Count;
            foreach (Machine bc in li.MachinesOf("bookcase")) { li.LoadBookcase(bc); shelved += bc.Contents.Count; }
            ItemEntity manual = li.SpawnItem("/obj/item/book/manual/chef_recipes", li.Player.Position);
            ItemEntity penL = li.SpawnItem("/obj/item/pen", li.Player.Position);
            string penOnManual = manual != null && penL != null ? li.WritePaper(li.Player, manual, penL, "каракули") : "";
            Machine binder = li.MachinesOf("bookbinder").Count > 0 ? li.MachinesOf("bookbinder")[0] : null;
            ItemEntity sheet = li.SpawnItem("/obj/item/paper", li.Player.Position);
            ItemEntity bound = null;
            if (binder != null && sheet != null)
            {
                sheet.Text = "Глава первая. Станция спала.";
                li.Player.Hands[0] = null; li.Player.Hands[1] = null;
                li.Give(li.Player, sheet);
                li.BindPaper(li.Player, binder, sheet);
                for (int k = 0; k < 400 && li.PendingBindJobs > 0; k++) li.Tick(0.05f);
                foreach (ItemEntity it in li.Items) if (it.Def.type == "/obj/item/book" && it.Text == "Глава первая. Станция спала.") bound = it;
            }
            Check(cases >= 5 && shelved >= 5 && manual != null && StationSim.PaperText(manual).Length > 200 && penOnManual.StartsWith("Чернила") && bound != null && bound.Label.StartsWith("Print Job #"),
                  "library: " + cases + " bookcases hold " + shelved + " books; the chef's manual reads " + (manual != null ? StationSim.PaperText(manual).Length : 0) + " chars and refuses a pen; binder made '" + (bound != null ? bound.Label : "?") + "'");
        }
        // station goal (station_goals/shield.dm): the directive, satellites from cargo, space only, coverage, a meteor shot down
        {
            StationSim sg = new StationSim(file, cat, 1818);
            sg.AddMember(new CharacterProfile { name = "Инженер щита" }, engineer, true);
            sg.Threats = false;
            for (int k = 0; k < 40; k++) sg.Tick(1f);
            CargoPack satPack = sg.CargoPacks.Find(pk => pk.Structures.Length == 3 && pk.Structures[0].StartsWith("/obj/machinery/satellite"));
            int satsBefore = sg.MachinesOf("satellite").Count;
            if (satPack != null) sg.SpawnSupplyCrate(satPack, sg.Player.Cell);
            List<Machine> satList = sg.MachinesOf("satellite");
            string satIndoors = satList.Count > 0 ? sg.ToggleSatellite(sg.Player, satList[0]) : "";
            // carry three out into open space far from the hull and switch them on
            List<Int2> satSpots = new List<Int2>();
            for (int y = 0; y < sg.Map.Height && satSpots.Count < 3; y += 7)
                for (int x = 0; x < sg.Map.Width && satSpots.Count < 3; x += 7)
                {
                    bool allSpace = true;
                    for (int dy = -21; dy <= 21 && allSpace; dy += 3) for (int dx = -21; dx <= 21 && allSpace; dx += 3)
                        if (!sg.Map.InBounds(x + dx, y + dy) || sg.Map.File.turfKind[sg.Map.Index(x + dx, y + dy)] != StationFile.TurfSpace) allSpace = false;
                    if (allSpace && !satSpots.Exists(s2 => Mathf.Abs(s2.x - x) < 45 && Mathf.Abs(s2.y - y) < 45)) satSpots.Add(new Int2(x, y));
                }
            int satsOn = 0;
            for (int k = 0; k < satList.Count && k < satSpots.Count; k++) { satList[k].X = satSpots[k].x; satList[k].Y = satSpots[k].y; if (sg.ToggleSatellite(sg.Player, satList[k]).StartsWith("Вы включаете")) satsOn++; }
            Meteor satRock = null;
            if (satsOn > 0)
            {
                satRock = new Meteor { Kind = "dust", Pos = new Vector2(satList[0].X + 5.5f, satList[0].Y + 0.5f), Dir = Vector2.left, Dest = new Int2(satList[0].X - 30, satList[0].Y) };
                sg.Meteors.Add(satRock);
            }
            for (int k = 0; k < 8; k++) sg.Tick(1f);
            Check(sg.StationGoal == "Щит станции" && satPack != null && satList.Count - satsBefore == 3 && satIndoors.StartsWith("Спутник включается только") && satsOn == 3
                  && satRock != null && satRock.Gone && sg.SatelliteKills(satList[0]) >= 1 && sg.ShieldCoverage >= StationSim.ShieldCoverageGoal && sg.StationGoalDone,
                  "station goal: '" + sg.StationGoal + "', " + (satList.Count - satsBefore) + " satellites from cargo, satIndoors: " + satIndoors + " " + satsOn + " satsOn in space, coverage " + sg.ShieldCoverage + ", meteor shot " + (satRock != null && satRock.Gone));
        }
        // biogenerator (biogenerator.dm): produce to biomass by its nutriment, milk into a beaker, cloth at the machine
        {
            StationSim bg = new StationSim(file, cat, 1919);
            bg.AddMember(new CharacterProfile { name = "Ботаник" }, engineer, true);
            bg.Threats = false;
            Machine gen = bg.MachinesOf("biogen").Count > 0 ? bg.MachinesOf("biogen")[0] : null;
            ItemEntity melon = bg.SpawnItem("/obj/item/reagent_containers/food/snacks/grown/watermelon", bg.Player.Position);
            ItemEntity jug = bg.SpawnItem("/obj/item/reagent_containers/glass/beaker/large", bg.Player.Position);
            string act = "", milkR = "", clothR = "";
            float pts = 0f, nut = 0f, milkU = 0f;
            if (gen != null && melon != null && jug != null)
            {
                nut = melon.Chem != null ? melon.Chem.Amount(StationSim.Nutriment) : 0f;
                bg.Player.Hands[0] = null; bg.Player.Hands[1] = null;
                bg.Give(bg.Player, melon); bg.BiogenInsert(bg.Player, gen, melon);
                bg.Give(bg.Player, jug); bg.BiogenInsert(bg.Player, gen, jug);
                act = bg.BiogenActivate(bg.Player, gen);
                pts = bg.Biomass(gen);
                for (int k = 0; k < 10; k++) bg.Tick(0.5f);
                BiogenDesign milk = System.Array.Find(StationSim.BiogenData.designs, d => d.id == "milk");
                BiogenDesign cloth = System.Array.Find(StationSim.BiogenData.designs, d => d.id == "cloth");
                bg.AddBiomass(gen, 200f);
                if (milk != null) milkR = bg.BiogenCreate(bg.Player, gen, milk, 1);
                milkU = jug.Chem != null ? jug.Chem.Amount("/datum/reagent/consumable/milk") : 0f;
                if (cloth != null) clothR = bg.BiogenCreate(bg.Player, gen, cloth, 2);
            }
            Check(StationSim.BiogenData.designs.Length >= 30 && gen != null && Mathf.Abs(pts - (nut < 0.1f ? 1f : nut * 10f)) < 0.01f && Mathf.Abs(milkU - 10f) < 0.01f && clothR.Contains("×2"),
                  "biogenerator: " + StationSim.BiogenData.designs.Length + " BM designs; a watermelon with " + nut + "u nutriment gives " + pts + " biomass (" + act + "); " + milkR + " / " + clothR);
        }
        // mining satchel and stacking machine (bags.dm Pickup_ores, machine_stacking.dm)
        {
            StationSim mn = new StationSim(file, cat, 2323);
            mn.AddMember(new CharacterProfile { name = "Шахтёр" }, engineer, true);
            mn.Threats = false;
            ItemEntity satchel = mn.SpawnItem("/obj/item/storage/bag/ore", mn.Player.Position);
            int picked = 0, silo0 = 0, silo1 = 0, woodOut = 0;
            string stackerMsg = "no stacker";
            if (satchel != null)
            {
                mn.Player.Hands[0] = null; mn.Player.Hands[1] = null; mn.Give(mn.Player, satchel);
                ItemEntity ore = mn.SpawnItem("/obj/item/stack/ore/iron", mn.Player.Position);
                if (ore != null) ore.Amount = 70;
                mn.Tick(0.1f);
                picked = StationSim.SatchelLoad(satchel);
            }
            Machine stk = mn.MachinesOf("stacker").Count > 0 ? mn.MachinesOf("stacker")[0] : null;
            if (stk != null)
            {
                string[] dirs = stk.Info.id.Split(',');
                Int2 dv = StationSim.DirVec(int.Parse(dirs[0]));
                Vector2 inPos = new Vector2(stk.X + dv.x + 0.5f, stk.Y + dv.y + 0.5f);
                mn.Silo.TryGetValue("iron", out silo0);
                ItemEntity metal = mn.SpawnItem("/obj/item/stack/sheet/metal", inPos);
                if (metal != null) metal.Amount = 10;
                ItemEntity wood = mn.SpawnItem("/obj/item/stack/sheet/mineral/wood", inPos);
                if (wood != null) wood.Amount = 50;
                for (int k = 0; k < 4; k++) mn.Tick(0.25f);
                mn.Silo.TryGetValue("iron", out silo1);
                Int2 ov = StationSim.DirVec(int.Parse(dirs[1]));
                foreach (ItemEntity it in mn.Items) if (it.Def.type == "/obj/item/stack/sheet/mineral/wood" && Mathf.FloorToInt(it.Pos.x) == stk.X + ov.x && Mathf.FloorToInt(it.Pos.y) == stk.Y + ov.y) woodOut += it.Amount;
                stackerMsg = "in " + dirs[0] + " out " + dirs[1];
            }
            Check(picked == StationSim.SatchelCapacity && stk != null && silo1 - silo0 == 10 * StationSim.SheetMaterial && woodOut == 50,
                  "mining: the satchel scoops " + picked + " of 70 ore off the tile; stacker (" + stackerMsg + ") sends 10 metal to the silo (+" + (silo1 - silo0) + "), 50 wood out as a stack (" + woodOut + ")");
        }
        // smart fridges (smartfridge.dm): preloaded chemistry and virology, accept checks, vending
        {
            StationSim sfz = new StationSim(file, cat, 2424);
            sfz.AddMember(new CharacterProfile { name = "Химик" }, engineer, true);
            sfz.Threats = false;
            List<Machine> fr = sfz.MachinesOf("smartfridge");
            Machine chemF = fr.Find(f => f.Type == "/obj/machinery/smartfridge/chemistry/preloaded");
            Machine foodF = fr.Find(f => f.Type == "/obj/machinery/smartfridge/food");
            int chemStart = chemF != null ? chemF.Contents.Count : 0;
            string refused = "", vended = "";
            if (foodF != null && chemF != null)
            {
                ItemEntity wrench = sfz.SpawnItem("/obj/item/wrench", sfz.Player.Position);
                ItemEntity pie = sfz.SpawnItem("/obj/item/reagent_containers/food/snacks/pie/applepie", sfz.Player.Position);
                sfz.Player.Hands[0] = null; sfz.Player.Hands[1] = null;
                if (wrench != null) { sfz.Give(sfz.Player, wrench); refused = sfz.FridgeLoad(sfz.Player, foodF, wrench); sfz.Destroy(wrench); }
                if (pie != null) { sfz.Give(sfz.Player, pie); sfz.FridgeLoad(sfz.Player, foodF, pie); }
                sfz.Player.Position = chemF.Center + new Vector2(0f, -1f);
                sfz.Player.Hands[0] = null; sfz.Player.Hands[1] = null;
                List<KeyValuePair<string, int>> inChem = sfz.FridgeList(chemF);
                if (inChem.Count > 0) vended = sfz.FridgeVend(sfz.Player, chemF, inChem[0].Key, 5) ?? "";
            }
            Check(fr.Count >= 8 && chemStart == 19 && refused.EndsWith("это не принимает.") && foodF != null && foodF.Contents.Count == 1 && vended.Length > 0 && chemF.Contents.Count < chemStart,
                  "smart fridges: " + fr.Count + " on Box; chemistry starts with " + chemStart + " (BM 12+5+1+1); a wrench refused, a pie kept; " + vended);
        }
        // deep fryer (deep_fryer.dm, fried.dm): dings at 30 cook steps, names by power, fried junk is edible with a bad chem
        {
            StationSim dfz = new StationSim(file, cat, 2525);
            dfz.AddMember(new CharacterProfile { name = "Повар" }, engineer, true);
            dfz.Threats = false;
            Machine fry = dfz.MachinesOf("deepfryer").Count > 0 ? dfz.MachinesOf("deepfryer")[0] : null;
            ItemEntity donk = dfz.SpawnItem("/obj/item/reagent_containers/food/snacks/donut", dfz.Player.Position);
            ItemEntity sock = dfz.SpawnItem("/obj/item/clothing/head/soft", dfz.Player.Position);
            string refusedTool = "", outDonut = "", outJunk = "", eatJunk = "";
            float oil0 = 0f, oilDonut = 0f;
            ItemEntity wrenchF = dfz.SpawnItem("/obj/item/wrench", dfz.Player.Position);
            if (fry != null && donk != null && sock != null && wrenchF != null)
            {
                dfz.Player.Position = fry.Center + new Vector2(0f, -1f);
                dfz.Player.Hands[0] = null; dfz.Player.Hands[1] = null;
                oil0 = dfz.FryerOil(fry);
                dfz.Give(dfz.Player, wrenchF); refusedTool = dfz.FryerInsert(dfz.Player, fry, wrenchF) ?? "refused"; dfz.Destroy(wrenchF);
                dfz.Give(dfz.Player, donk); dfz.FryerInsert(dfz.Player, fry, donk);
                for (int k = 0; k < 64; k++) dfz.Tick(1f);   // 32 machine ticks
                oilDonut = donk.Chem != null ? donk.Chem.Amount(StationSim.CookingOil) : 0f;
                outDonut = dfz.FryerEject(dfz.Player, fry);
                dfz.Player.Hands[0] = null; dfz.Player.Hands[1] = null;
                dfz.Give(dfz.Player, sock); dfz.FryerInsert(dfz.Player, fry, sock);
                for (int k = 0; k < 20; k++) dfz.Tick(1f);
                outJunk = dfz.FryerEject(dfz.Player, fry);
                eatJunk = dfz.Consume(dfz.Player, sock) ?? "";
            }
            Check(fry != null && refusedTool == "refused" && donk.Fried >= 30 && donk.Label.StartsWith("обжаренный") && oilDonut > 0f && dfz.FryerOil(fry) < oil0
                  && sock.Fried > 0 && sock.Label.StartsWith("слегка обжаренный") && eatJunk.Length > 0,
                  "deep fryer: tools refused; " + outDonut + " (power " + donk.Fried + ", oil soaked " + oilDonut.ToString("0.00") + "); " + outJunk + " -> eaten: " + eatJunk);
        }
        // washing machine (washing_machine.dm): blood comes off, a red crayon dyes a jumpsuit red, the crayon is used up
        {
            StationSim wz = new StationSim(file, cat, 2727);
            wz.AddMember(new CharacterProfile { name = "Прачка" }, engineer, true);
            wz.Threats = false;
            Machine wm = wz.MachinesOf("washer").Count > 0 ? wz.MachinesOf("washer")[0] : null;
            ItemEntity suitW = wz.SpawnItem("/obj/item/clothing/under/color/grey", wz.Player.Position);
            ItemEntity crayonW = wz.SpawnItem("/obj/item/toy/crayon/red", wz.Player.Position);
            ItemEntity bloodRag = wz.SpawnItem("/obj/item/clothing/gloves/color/black", wz.Player.Position);
            string closedMsg = "";
            if (wm != null && suitW != null && crayonW != null && bloodRag != null)
            {
                wz.Player.Position = wm.Center + new Vector2(0f, -1f);
                wm.Opened = false;
                wz.Player.Hands[0] = null; wz.Player.Hands[1] = null;
                wz.Give(wz.Player, suitW); closedMsg = wz.WasherLoad(wz.Player, wm, suitW);
                wz.WasherDoor(wz.Player, wm);
                wz.WasherLoad(wz.Player, wm, suitW);
                wz.Give(wz.Player, crayonW); wz.WasherLoad(wz.Player, wm, crayonW);
                bloodRag.Bloody = true;
                wz.Give(wz.Player, bloodRag); wz.WasherLoad(wz.Player, wm, bloodRag);
                wz.WasherDoor(wz.Player, wm);
                wz.WasherStart(wz.Player, wm);
                for (int k = 0; k < 44; k++) wz.Tick(0.5f);
            }
            Check(wm != null && closedMsg.StartsWith("Сначала откройте") && suitW.Def.type == "/obj/item/clothing/under/color/red" && !bloodRag.Bloody && !wz.Items.Contains(crayonW),
                  "washing machine: shut door refuses, " + (suitW != null ? suitW.Def.type : "?") + " after a wash with a red crayon, blood gone " + (bloodRag != null && !bloodRag.Bloody));
        }
        // recycler (recycler.dm): wrenches into metal at 62.5 %, the remainder kept, a body on it trips the safety
        {
            StationSim rz = new StationSim(file, cat, 2828);
            rz.AddMember(new CharacterProfile { name = "Утилизатор" }, engineer, true);
            rz.Threats = false;
            Machine recy = rz.MachinesOf("recycler").Count > 0 ? rz.MachinesOf("recycler")[0] : null;
            int metalOut = 0; float kept = 0f; bool safety = false;
            if (recy != null)
            {
                rz.Player.Position = recy.Center + new Vector2(3f, 3f);
                for (int k = 0; k < 40; k++) rz.SpawnItem("/obj/item/wrench", recy.Center);   // 40 × 150 × 0.625 = 3750: one sheet, 1750 kept
                for (int k = 0; k < 4; k++) rz.Tick(0.25f);
                foreach (ItemEntity it in rz.Items) if (it.Def.type == "/obj/item/stack/sheet/metal" && Mathf.FloorToInt(it.Pos.x) == recy.X && Mathf.FloorToInt(it.Pos.y) == recy.Y) metalOut += it.Amount;
                kept = rz.RecyclerHolds(recy, "iron");
                rz.Player.Position = recy.Center;
                rz.SpawnItem("/obj/item/wrench", recy.Center);
                for (int k = 0; k < 2; k++) rz.Tick(0.25f);
                safety = rz.RecyclerSafetyOn(recy);
            }
            Check(recy != null && metalOut == 1 && Mathf.Abs(kept - 1750f) < 1f && safety,
                  "recycler: 40 wrenches -> " + metalOut + " metal sheet(s), " + kept + " iron kept; someone on it trips the safety " + safety);
        }
        // igniters and mass drivers (igniter.dm, mass_driver.dm, doorcontrol.dm)
        {
            StationSim iz = new StationSim(file, cat, 2929);
            iz.AddMember(new CharacterProfile { name = "Токсиколог" }, engineer, true);
            iz.Threats = false;
            Machine ign = iz.MachinesOf("ignition_button").Find(btnM => iz.MachinesOf("sparker").Exists(spk => spk.Info.id == btnM.Info.id));
            string sparkMsg = "", again = "";
            if (ign != null) { iz.Player.Access = new AccessSet(new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 19, 24, 47, 55, 56, 57, 58, 63 }); sparkMsg = iz.PressIgnitionButton(iz.Player, ign) ?? ""; again = iz.PressIgnitionButton(iz.Player, ign) ?? "resting"; }
            Machine drv = iz.MachinesOf("massdriver").Find(drvM => iz.MachinesOf("massdriver_button").Exists(btnM => btnM.Info.id == drvM.Info.id));
            Machine drvBtn = drv != null ? iz.MachinesOf("massdriver_button").Find(btnM => btnM.Info.id == drv.Info.id) : null;
            ItemEntity crateItem = drv != null ? iz.SpawnItem("/obj/item/storage/toolbox/mechanical", drv.Center) : null;
            Vector2 tbStart = crateItem != null ? crateItem.Pos : Vector2.zero;
            if (drvBtn != null)
            {
                iz.PressMassDriverButton(null, drvBtn);
                for (int k = 0; k < 8; k++) iz.Tick(0.25f);
            }
            float flew = crateItem != null ? (crateItem.Pos - tbStart).magnitude : 0f;
            Check(ign != null && sparkMsg.StartsWith("Воспламенители дают искру") && again == "resting" && drv != null && flew >= 2f,
                  "igniters: " + sparkMsg + " (again at once: " + again + "); mass driver '" + (drv != null ? drv.Info.id : "?") + "' threw a toolbox " + flew.ToString("0.0") + " tiles");
        }
        // AI turrets and their panel (portable_turret.dm): an intruder in the AI core is shot, a locked panel refuses, off stops it
        {
            StationSim tu = new StationSim(file, cat, 3131);
            tu.AddMember(new CharacterProfile { name = "Взломщик" }, engineer, true);
            tu.Threats = false;
            Machine tur = tu.MachinesOf("turret").Find(tt => tt.Type == "/obj/machinery/porta_turret/ai");
            Machine panel = tur != null ? tu.MachinesOf("turret_control").Find(pp => pp.Area == tur.Area) : null;
            int shots = 0; bool raised = false; string lockedMsg = "", offMsg = "";
            if (tur != null && panel != null)
            {
                Vector2 spot = tur.Center;
                foreach (Int2 dlt in new[] { new Int2(2, 0), new Int2(-2, 0), new Int2(0, 2), new Int2(0, -2), new Int2(1, 1), new Int2(-1, -1) })
                    if (!tu.Map.IsSolid(tur.X + dlt.x, tur.Y + dlt.y)) { spot = new Vector2(tur.X + dlt.x + 0.5f, tur.Y + dlt.y + 0.5f); break; }
                tu.Player.Position = spot; tu.Player.Resting = false; tu.Player.Knockdown = 0f; tu.Player.Stun = 0f; tu.Player.StamCrit = 0f; tu.Player.BuckledTo = -1; tu.Player.Access = new AccessSet(new int[0]);
                int before0 = tu.Projectiles.Count;
                for (int k = 0; k < 12; k++) { tu.LastShot = ""; tu.Tick(0.25f); if (tu.LastShot == "hit " + tu.Player.Name) { shots++; raised = true; } }
                lockedMsg = tu.TurretPanelSet(tu.Player, panel, false, false);
                tu.Player.Access = new AccessSet(panel.Info.access);
                tu.TurretPanelSwipe(tu.Player, panel);
                offMsg = tu.TurretPanelSet(tu.Player, panel, false, false);
            }
            Check(tur != null && panel != null && shots >= 1 && raised && lockedMsg == "Панель заблокирована." && offMsg.Contains("отключены") && !tu.TurretOn(tur),
                  "AI turrets: " + tu.MachinesOf("turret").Count + " on the map; an intruder drew " + shots + " shot(s), raised " + raised + "; locked: " + lockedMsg + "; " + offMsg
                  + (tur != null ? " [turret " + tur.X + "," + tur.Y + " area " + tur.Area + " powered " + tu.AreaPowered(tur.Area) + " broken " + tur.Broken + " player " + tu.Player.Position + " sees " + tu.CanSee(tur.Center, tu.Player.Position, 7f) + " dead " + tu.Player.Dead + " inmachine " + (tu.Player.InMachine != null) + "]" : ""));
        }
        // defibrillator mount (defibrillator_mount.dm): paddles off the wall revive, snap back at a distance, clamps
        {
            StationSim dm = new StationSim(file, cat, 3232);
            dm.AddMember(new CharacterProfile { name = "Парамедик" }, engineer, true);
            CrewMember corpse = dm.AddMember(new CharacterProfile { name = "Пациент" }, engineer, false);
            dm.Threats = false;
            Machine mnt = dm.MachinesOf("defib_mount").Find(mm => mm.Type != null && mm.Type.EndsWith("/loaded"));
            string paddlesMsg = "", revive = "?", clampMsg = "", lockedOut = "";
            bool snapped = false;
            if (mnt != null && corpse != null)
            {
                dm.Player.Position = mnt.Center + new Vector2(0f, -1f);
                dm.Player.Hands[0] = null; dm.Player.Hands[1] = null;
                paddlesMsg = dm.MountTakePaddles(dm.Player, mnt);
                corpse.Position = dm.Player.Position; corpse.Dead = true; corpse.DeathTime = dm.Elapsed;
                revive = dm.Defibrillate(dm.Player, corpse) ?? "revived";
                dm.Player.Position = mnt.Center + new Vector2(0f, -4f);
                dm.Tick(0.1f);
                snapped = dm.Player.Hands[0] == null && dm.Player.Hands[1] == null;
                dm.Player.Position = mnt.Center + new Vector2(0f, -1f);
                ItemEntity idc = dm.Player.IdCard;
                dm.Player.Access = new AccessSet(new[] { 5 });
                if (idc != null) { dm.Player.Hands[0] = idc; clampMsg = dm.MountUse(dm.Player, mnt, idc) ?? ""; dm.Player.Hands[0] = null; }
                lockedOut = dm.MountTakeDefib(dm.Player, mnt);
            }
            Check(mnt != null && paddlesMsg.StartsWith("Вы снимаете") && revive == "revived" && snapped && clampMsg == "Зажимы закреплены." && lockedOut.StartsWith("Зажимы"),
                  "defib mount: " + dm.MachinesOf("defib_mount").Count + " on the map; " + paddlesMsg + " revive: " + revive + "; snapped back " + snapped + "; " + clampMsg + " / " + lockedOut);
        }
        // shield wall generators (shieldgen.dm): two on, walls between, nobody through; one off, the walls go
        {
            StationSim sw = new StationSim(file, cat, 3333);
            sw.AddMember(new CharacterProfile { name = "Инженер" }, engineer, true);
            sw.Threats = false;
            List<Machine> sg2 = sw.MachinesOf("shieldwallgen").FindAll(swG => !swG.Type.Contains("xenobiology"));
            int wallsOn = 0, wallsOff = -1; string lockedS = "", looseS = "";
            Int2 swLeft = new Int2(-1, -1);
            if (sg2.Count >= 2)
            {
                // a free straight row of 6 floor tiles
                for (int swY = 20; swY < sw.Map.Height - 20 && swLeft.x < 0; swY++)
                    for (int swX = 20; swX < sw.Map.Width - 20 && swLeft.x < 0; swX++)
                    {
                        bool swOk = true;
                        for (int swI = 0; swI < 6 && swOk; swI++) { int swXx = swX + swI; swOk = sw.Map.File.turfKind[sw.Map.Index(swXx, swY)] == StationFile.TurfFloor && !sw.Map.IsSolid(swXx, swY) && sw.MachineAt(new Int2(swXx, swY)) == null && sw.Map.DoorAt(swXx, swY) == null; }
                        if (swOk) swLeft = new Int2(swX, swY);
                    }
                Machine swGa = sg2[0], swGb = sg2[1];
                sw.PutMachineAt(swGa, swLeft); sw.PutMachineAt(swGb, new Int2(swLeft.x + 5, swLeft.y));
                sw.Player.Position = new Vector2(swLeft.x + 0.5f, swLeft.y + 2.5f);
                ItemEntity swWr = sw.SpawnItem("/obj/item/wrench", sw.Player.Position);
                looseS = sw.ShieldGenToggle(sw.Player, swGa);
                sw.ShieldGenUse(sw.Player, swGa, swWr); sw.ShieldGenUse(sw.Player, swGb, swWr);
                lockedS = sw.ShieldGenToggle(sw.Player, swGa);
                sw.Player.Access = new AccessSet(new[] { 17 });
                ItemEntity swIds = sw.Player.IdCard;
                if (swIds != null) { sw.ShieldGenUse(sw.Player, swGa, swIds); sw.ShieldGenUse(sw.Player, swGb, swIds); }
                sw.ChargeShieldGen(swGa, 500f); sw.ChargeShieldGen(swGb, 500f);
                sw.ShieldGenToggle(sw.Player, swGa); sw.ShieldGenToggle(sw.Player, swGb);
                for (int swK = 0; swK < 6; swK++) { sw.ChargeShieldGen(swGa, 200f); sw.ChargeShieldGen(swGb, 200f); sw.Tick(0.5f); }
                wallsOn = sw.ShieldWallTiles;
                sw.ShieldGenToggle(sw.Player, swGa);
                wallsOff = sw.ShieldWallTiles;
            }
            Check(sg2.Count >= 2 && looseS.EndsWith("прикрутить к полу!") && lockedS == "Управление заблокировано!" && wallsOn == 4 && wallsOff == 0,
                  "shield walls: " + sw.MachinesOf("shieldwallgen").Count + " generators; loose: " + looseS + " locked: " + lockedS + "; walls between two 5 apart: " + wallsOn + ", after one turned off: " + wallsOff);
        }
        // civilian bounties (civilian_bountys.dm): offers by job, the pad, the cube, its sale with the holder's cut
        {
            StationSim cb = new StationSim(file, cat, 3434);
            cb.AddMember(new CharacterProfile { name = "Ассистент" }, engineer, true);
            cb.Threats = false;
            Machine term = cb.MachinesOf("civ_bounty").Count > 0 ? cb.MachinesOf("civ_bounty")[0] : null;
            string offersMsg = "", pickMsg = "", sendMsg = "", again = "";
            int credits0 = cb.Player.Credits, sale = 0, soldN = 0;
            ItemEntity cubeIt = null;
            if (term != null)
            {
                cb.CivInsertId(cb.Player, term);
                offersMsg = cb.CivNewOffers(term);
                again = cb.CivNewOffers(term);
                List<BountyDef> offs = cb.CivOffers(cb.Player);
                int pick = offs.FindIndex(o => o.count <= 3 && !o.wanted[0].StartsWith("/obj/item/stack") && cb.Content.Item(o.wanted[0]) != null);
                if (pick >= 0)
                {
                    BountyDef want = offs[pick];
                    pickMsg = cb.CivPick(term, pick);
                    Machine padC = cb.MachinesOf("civ_pad").Find(pp => Mathf.Abs(pp.X - term.X) <= 4 && Mathf.Abs(pp.Y - term.Y) <= 4);
                    if (padC != null)
                    {
                        for (int k = 0; k < want.count; k++) cb.SpawnItem(want.wanted[0], padC.Center);
                        sendMsg = cb.CivSend(term);
                        foreach (ItemEntity it in cb.Items) if (it.Def.type == "/obj/item/bounty_cube") cubeIt = it;
                        if (cubeIt != null) sale = cb.SellExports(new List<ItemEntity> { cubeIt }, out soldN);
                    }
                }
            }
            Check(term != null && offersMsg.StartsWith("Предложено заданий") && again.StartsWith("Сеть ID") && pickMsg.StartsWith("Задание принято") && sendMsg.Contains("выполнено") && cubeIt != null
                  && sale > 0 && cb.Player.Credits > credits0,
                  "civilian bounties: " + offersMsg + " " + pickMsg + " " + sendMsg + " cube sold for " + sale + " cr to cargo, holder +" + (cb.Player.Credits - credits0));
        }
        // license plate press (prisonlabor.dm): an empty plate in, a stamped plate out, cargo buys it
        {
            StationSim lp = new StationSim(file, cat, 3535);
            lp.AddMember(new CharacterProfile { name = "Заключённый" }, engineer, true);
            lp.Threats = false;
            Machine lpPress = lp.MachinesOf("plate_press").Count > 0 ? lp.MachinesOf("plate_press")[0] : null;
            string lpLoad = "", lpTwice = "", lpDone = ""; int lpPrice = 0, lpNSold, lpLeft = -1, lpWas = 0;
            ItemEntity lpBlanks = lpPress != null ? lp.SpawnItem("/obj/item/stack/license_plates/empty/fifty", lpPress.Center) : null;
            if (lpPress != null && lpBlanks != null)
            {
                lp.Player.Position = lpPress.Center + new Vector2(0f, -1f);
                lp.Player.Hands[0] = null; lp.Player.Hands[1] = null;
                int lpStart = lpBlanks.Amount; lp.Give(lp.Player, lpBlanks);
                lpLoad = lp.PressLoad(lp.Player, lpPress, lpBlanks);
                lpTwice = lp.PressLoad(lp.Player, lpPress, lpBlanks) ?? "";
                lpDone = lp.PressFinish(lp.Player, lpPress) ?? ""; lpLeft = lpBlanks.Amount; lpWas = lpStart;
                ItemEntity lpPlateOut = null;
                foreach (ItemEntity lpIt in lp.Items) if (lpIt.Def.type == "/obj/item/stack/license_plates/filled") lpPlateOut = lpIt;
                if (lpPlateOut != null) lpPrice = lp.SellExports(new List<ItemEntity> { lpPlateOut }, out lpNSold);
            }
            Check(lpPress != null && lpBlanks != null && lpLeft == lpWas - 1 && lpLoad.StartsWith("Вы вставляете") && lpTwice.StartsWith("В прессе уже") && lpDone.StartsWith("Вы заканчиваете") && lpPrice >= 45,
                  "plate press: " + lpLoad + " / " + lpTwice + " / " + lpDone + " — the plate sells for " + lpPrice + " cr");
        }
        // departmental techfabs and lathes (departmental_techfab.dm): each shows its department's designs, techfabs boards too
        {
            StationSim tf = new StationSim(file, cat, 3636);
            tf.AddMember(new CharacterProfile { name = "Техник" }, engineer, true);
            tf.Threats = false;
            Machine tfSec = tf.MachinesOf("protolathe").Find(tfM => tfM.Type.EndsWith("/techfab/department/security"));
            Machine tfEng = tf.MachinesOf("protolathe").Find(tfM => tfM.Type.EndsWith("/protolathe/department/engineering"));
            int tfSecN = 0, tfEngN = 0, tfSecBoards = 0, tfSecMed = 0;
            if (tfSec != null && tfEng != null)
            {
                foreach (DesignDef tfD in tf.DesignsFor(tfSec)) { tfSecN++; if (tfD.BuiltBy("imprinter") && !tfD.BuiltBy("protolathe")) tfSecBoards++; if (System.Array.IndexOf(tfD.departments, "medical") >= 0 && System.Array.IndexOf(tfD.departments, "security") < 0 && System.Array.IndexOf(tfD.departments, "all") < 0) tfSecMed++; }
                tfEngN = tf.DesignsFor(tfEng).Count;
            }
            Check(tfSec != null && tfEng != null && tfSecN > 0 && tfEngN > 0 && tfSecMed == 0,
                  "department lathes: security techfab " + tfSecN + " designs (" + tfSecBoards + " boards), engineering protolathe " + tfEngN + ", no medical-only designs on the security one");
        }
        // tank dispenser and reagent dispensers (tank_dispenser.dm, reagent_dispenser.dm)
        {
            StationSim dz = new StationSim(file, cat, 3737);
            dz.AddMember(new CharacterProfile { name = "Атмосферник" }, engineer, true);
            dz.Threats = false;
            Machine dzTd = dz.MachinesOf("tank_dispenser").Find(dzM => !dzM.Type.EndsWith("/oxygen"));
            Machine dzPep = dz.MachinesOf("reagent_tank").Find(dzM => dzM.Type.StartsWith("/obj/structure/reagent_dispensers/peppertank"));
            Machine dzCool = dz.MachinesOf("reagent_tank").Find(dzM => dzM.Type.StartsWith("/obj/structure/reagent_dispensers/water_cooler"));
            string dzTake = "", dzBack = "", dzFill = "", dzCup = "";
            int dzO2 = -1; float dzCap = 0f;
            if (dzTd != null && dzPep != null && dzCool != null)
            {
                dz.Player.Hands[0] = null; dz.Player.Hands[1] = null;
                dzTake = dz.TankDispTake(dz.Player, dzTd, false) ?? "";
                dzO2 = dz.TankDispOxygen(dzTd);
                dzBack = dz.TankDispPut(dz.Player, dzTd, dz.Player.HeldItem);
                dz.Player.Hands[0] = null; dz.Player.Hands[1] = null;
                dzCup = dz.CoolerCup(dz.Player, dzCool) ?? "";
                ItemEntity dzBeaker = dz.SpawnItem("/obj/item/reagent_containers/glass/beaker", dz.Player.Position);
                dz.Player.Hands[0] = null; dz.Player.Hands[1] = null; dz.Give(dz.Player, dzBeaker);
                dzFill = dz.ReagentTankFill(dz.Player, dzPep, dzBeaker) ?? "";
                dzCap = dzBeaker.Chem != null ? dzBeaker.Chem.Amount("/datum/reagent/consumable/condensedcapsaicin") : 0f;
            }
            Check(dzTd != null && dzO2 == 9 && dzBack.StartsWith("Вы ставите") && dz.TankDispOxygen(dzTd) == 10 && dzCup.StartsWith("Вы берёте") && dzCap >= 5f,
                  "dispensers: " + dzTake + " / " + dzBack + " / " + dzCup + " / " + dzFill);
        }
        // maintenance trash piles (loot_pile.dm, scavenging.dm): searches find things or mice, a pile runs out
        {
            StationSim ltz = new StationSim(file, cat, 3838);
            ltz.AddMember(new CharacterProfile { name = "Мусорщик" }, engineer, true);
            ltz.Threats = false;
            Machine ltPile = ltz.MachinesOf("loot_pile").Count > 0 ? ltz.MachinesOf("loot_pile")[0] : null;
            int ltFinds = 0, ltNothing = 0, ltSearches = 0; string ltLast = "";
            if (ltPile != null)
            {
                while (ltz.LootLeft(ltPile) > 0 && ltSearches < 200)
                {
                    ltz.Player.Hands[0] = null; ltz.Player.Hands[1] = null;
                    ltLast = ltz.ScavengePile(ltz.Player, ltPile);
                    ltSearches++;
                    if (ltLast.StartsWith("Вы ничего")) ltNothing++; else ltFinds++;
                }
                ltLast = ltz.ScavengePile(ltz.Player, ltPile);
            }
            Check(ltPile != null && ltFinds == 5 && ltNothing > 0 && ltLast.StartsWith("Похоже"),
                  "trash piles: " + ltz.MachinesOf("loot_pile").Count + " on the map; " + ltSearches + " searches: " + ltFinds + " finds, " + ltNothing + " nothing; then: " + ltLast);
        }
        // mirror (mirror.dm): a new hair style, a beard for a man, a shave for a woman
        {
            StationSim mrz = new StationSim(file, cat, 3939);
            mrz.AddMember(new CharacterProfile { name = "Модник", female = false }, engineer, true);
            mrz.Threats = false;
            Machine mrM = mrz.MachinesOf("mirror").Count > 0 ? mrz.MachinesOf("mirror")[0] : null;
            string mrHairMsg = "", mrBeardMsg = "", mrFar = "";
            if (mrM != null && mrz.HairStyles.Count > 1 && StationSim.FacialStyles.Count > 0)
            {
                mrz.Player.Position = mrM.Center + new Vector2(5f, 5f);
                mrFar = mrz.MirrorHair(mrz.Player, mrM, mrz.HairStyles[1].id) ?? "";
                mrz.Player.Position = mrM.Center;
                mrHairMsg = mrz.MirrorHair(mrz.Player, mrM, mrz.HairStyles[1].id) ?? "";
                mrBeardMsg = mrz.MirrorFacial(mrz.Player, mrM, StationSim.FacialStyles[0].id) ?? "";
            }
            Check(mrM != null && mrFar.StartsWith("Подойдите") && mrz.Player.Profile.hair == mrz.HairStyles[1].id && mrz.Player.Profile.facial == StationSim.FacialStyles[0].id,
                  "mirror: " + mrz.MachinesOf("mirror").Count + " on the map; " + mrHairMsg + " " + mrBeardMsg);
        }
        // notice board and desk bell (noticeboard.dm, krashly other.dm)
        {
            StationSim nbz = new StationSim(file, cat, 4040);
            nbz.AddMember(new CharacterProfile { name = "Секретарь" }, engineer, true);
            nbz.Threats = false;
            Machine nbBoard = nbz.MachinesOf("noticeboard").Count > 0 ? nbz.MachinesOf("noticeboard")[0] : null;
            Machine nbBell = nbz.MachinesOf("desk_bell").Count > 0 ? nbz.MachinesOf("desk_bell")[0] : null;
            int nbPinned = 0; string nbFull = "", nbRing = "", nbFix = "";
            if (nbBoard != null && nbBell != null)
            {
                nbz.LoadNoticeBoard(nbBoard);
                for (int nbK = 0; nbK < 7; nbK++)
                {
                    ItemEntity nbPaper = nbz.SpawnItem("/obj/item/paper", nbz.Player.Position);
                    nbz.Player.Hands[0] = null; nbz.Player.Hands[1] = null; nbz.Give(nbz.Player, nbPaper);
                    string nbR = nbz.PinNotice(nbz.Player, nbBoard, nbPaper) ?? "";
                    if (nbR.StartsWith("Вы прикалываете")) nbPinned++; else nbFull = nbR;
                }
                nbRing = nbz.RingBell(nbz.Player, nbBell, false) ?? "";
                for (int nbK = 0; nbK < 40 && !nbz.BellBroken(nbBell); nbK++) { nbz.Elapsed += 1f; nbz.RingBell(nbz.Player, nbBell, true); }
                nbFix = nbz.FixBell(nbBell);
            }
            Check(nbBoard != null && nbBell != null && nbBoard.Contents.Count == StationSim.MaxNotices && nbFull.StartsWith("На ") && nbRing == "Дзынь!" && nbFix.StartsWith("Вы ставите"),
                  "notice board: " + nbPinned + " pinned, then: " + nbFull + "; desk bell: " + nbRing + ", punched until it broke, " + nbFix);
        }
        // display cases (displaycase.dm): the captain's case opens to the captain's ID only; smashed, it alarms security
        {
            StationSim dcz = new StationSim(file, cat, 4141);
            dcz.AddMember(new CharacterProfile { name = "Вор" }, engineer, true);
            dcz.Threats = false;
            Machine dcCap = dcz.MachinesOf("displaycase").Find(x => x.Type == "/obj/structure/displaycase/captain");
            string dcShow = "", dcDenied = "", dcSmash = "", dcTake = "", dcGlass = "";
            int dcHits = 0, dcMsgs = dcz.Radio.Log.Count;
            if (dcCap != null)
            {
                dcz.Player.Position = dcCap.Center;
                dcShow = dcz.Showpiece(dcCap) != null ? dcz.Showpiece(dcCap).Def.type : "";
                ItemEntity dcId = dcz.SpawnItem("/obj/item/card/id", dcz.Player.Position);
                dcz.Player.Hands[0] = null; dcz.Player.Hands[1] = null; dcz.Give(dcz.Player, dcId);
                dcDenied = dcz.UseOnDisplayCase(dcz.Player, dcCap, dcId) ?? "";
                dcz.Player.Hands[0] = null; dcz.Player.Hands[1] = null;
                dcz.Player.Intent = StationSim.IntentHarm;
                while (!dcCap.Broken && dcHits < 200) { dcSmash = dcz.HandOnDisplayCase(dcz.Player, dcCap) ?? ""; dcHits++; }
                dcz.Player.Intent = StationSim.IntentHelp;
                dcTake = dcz.HandOnDisplayCase(dcz.Player, dcCap) ?? "";
                ItemEntity dcG = dcz.SpawnItem("/obj/item/stack/sheet/glass", dcz.Player.Position);
                dcG.Amount = 5; dcz.Player.Hands[1] = null; dcz.Give(dcz.Player, dcG);
                dcGlass = dcz.UseOnDisplayCase(dcz.Player, dcCap, dcG) ?? "";
            }
            Check(dcCap != null && dcShow == "/obj/item/gun/energy/laser/captain" && dcDenied == "Доступ запрещён." && dcHits == 75 && dcSmash.Contains("вдребезги")
                  && dcz.Radio.Log.Count > dcMsgs && dcTake.StartsWith("Вы отключаете") && dcz.Player.HeldItem != null && !dcCap.Broken,
                  "display case: " + dcz.MachinesOf("displaycase").Count + " on the map; " + dcShow + "; " + dcDenied + " " + dcHits + " kicks: " + dcSmash + " " + dcTake + " " + dcGlass);
        }
        // a drifting anomaly: the scientist who finds the spot empty puts the job back on the board where it went
        {
            StationSim adz = new StationSim(file, cat, 4242);
            adz.AddMember(new CharacterProfile { name = "Учёная" }, engineer, true);
            adz.Threats = false;
            Anomaly adA = adz.AnomalyEvent();
            StationTask adT = adz.Tasks.Find(x => x.Kind == TaskKind.Anomaly && !x.Done);
            Int2 adFrom = adA != null ? adA.Cell : new Int2(0, 0);
            bool adReopened = false, adNeutral = false;
            if (adA != null && adT != null)
            {
                adA.Cell = new Int2(adFrom.x + 12, adFrom.y);   // drifted far off
                adz.Player.Position = new Vector2(adFrom.x + 0.5f, adFrom.y + 0.5f);
                adz.CompleteTask(adz.Player, adT);
                adReopened = !adT.Done && adT.Cell.x == adA.Cell.x && adT.Cell.y == adA.Cell.y;
                adz.Player.Position = new Vector2(adA.Cell.x + 0.5f, adA.Cell.y + 0.5f);
                adz.CompleteTask(adz.Player, adT);
                adNeutral = !adz.Anomalies.Contains(adA);
            }
            Check(adA != null && adReopened && adNeutral, "drifting anomaly: " + (adA != null ? adA.Title : "none") + ", job reopened " + adReopened + ", then neutralised " + adNeutral);
        }
        // janitorial cart (janicart.dm): bucket filled, mop wetted, tools slotted, signs capped at 4, tipped with a crowbar
        {
            StationSim jcz = new StationSim(file, cat, 4343);
            jcz.AddMember(new CharacterProfile { name = "Уборщик" }, engineer, true);
            jcz.Threats = false;
            Machine jcCart = jcz.MachinesOf("janicart").Count > 0 ? jcz.MachinesOf("janicart")[0] : null;
            string jcPour = "", jcWet = "", jcSlot = "", jcTwice = "", jcSign5 = "", jcTip = "", jcTake = "";
            float jcMop = 0f;
            if (jcCart != null)
            {
                jcz.Player.Position = jcCart.Center;
                System.Func<string, ItemEntity> jcHold = jcT => { ItemEntity jcE = jcz.SpawnItem(jcT, jcz.Player.Position); jcz.Player.Hands[0] = null; jcz.Player.Hands[1] = null; jcz.Give(jcz.Player, jcE); return jcE; };
                ItemEntity jcBucket = jcHold("/obj/item/reagent_containers/glass/bucket");
                if (jcBucket.Chem == null) jcBucket.Chem = new ReagentHolder(70f);
                jcBucket.Chem.Add(Chem.Water, 50f, AtmosGrid.T20C);
                jcPour = jcz.UseOnJaniCart(jcz.Player, jcCart, jcBucket) ?? "";
                ItemEntity jcM = jcHold("/obj/item/mop");
                jcWet = jcz.UseOnJaniCart(jcz.Player, jcCart, jcM) ?? "";
                jcMop = jcM.Chem != null ? jcM.Chem.Total : 0f;
                jcSlot = jcz.UseOnJaniCart(jcz.Player, jcCart, jcM) ?? "";   // full now: into the slot
                ItemEntity jcM2 = jcHold("/obj/item/mop");
                jcz.UseOnJaniCart(jcz.Player, jcCart, jcM2);   // a dry mop is wetted first (BM), then
                jcTwice = jcz.UseOnJaniCart(jcz.Player, jcCart, jcM2) ?? "";   // the slot is taken
                for (int jcK = 0; jcK < 5; jcK++) jcSign5 = jcz.UseOnJaniCart(jcz.Player, jcCart, jcHold("/obj/item/clothing/suit/caution")) ?? "";
                jcTip = jcz.UseOnJaniCart(jcz.Player, jcCart, jcHold("/obj/item/crowbar")) ?? "";
                jcz.Player.Hands[0] = null; jcz.Player.Hands[1] = null;
                jcTake = jcz.TakeFromCart(jcz.Player, jcCart, "mop") ?? "";
            }
            Check(jcCart != null && jcPour.StartsWith("Вы переливаете") && jcMop >= 5f && jcSlot.StartsWith("Вы кладёте") && jcTwice.StartsWith("В ") && jcSign5.Contains("не вмещает")
                  && jcz.CartSigns(jcCart) == StationSim.JaniCartSigns && jcTip.StartsWith("Вы выливаете") && jcz.CartBucket(jcCart).Total == 0f && jcTake.StartsWith("Вы берёте") && jcz.MachineMovable(jcCart),
                  "janitorial cart: " + jcz.MachinesOf("janicart").Count + " on the map; " + jcPour + " " + jcWet + " (" + jcMop.ToString("0") + " u) " + jcSlot + " " + jcTwice + " " + jcSign5 + " " + jcTip + " " + jcTake);
        }
        // piano (instruments: _song.dm, play_synthesized.dm): notes to keys, BPM to tempo, chord timing, repeats, stopping
        {
            StationSim pnz = new StationSim(file, cat, 4444);
            pnz.AddMember(new CharacterProfile { name = "Пианистка" }, engineer, true);
            pnz.Threats = false;
            Machine pnM = pnz.MachinesOf("piano").Count > 0 ? pnz.MachinesOf("piano")[0] : null;
            List<string> pnNotes = new List<string>();
            pnz.SoundAt += (pnId, pnPos) => { if (pnId.StartsWith("note:")) pnNotes.Add(pnId.Substring(5)); };
            StationSim.Song pnS = pnM != null ? pnz.SongOf(pnM) : null;
            string pnStart = "", pnLoose = "";
            float pnDelay = 0f; bool pnStopped = false, pnWalked = false;
            if (pnM != null)
            {
                pnz.SetSong(pnM, "BPM: 60\nC4-E-G,A#3/2,Bb2,,D9");
                StationSim.CompileSong(pnS);
                pnDelay = StationSim.ChordDelay(pnS, 2f);
                pnz.SetSongRepeat(pnM, 1);
                pnz.Player.Position = pnM.Center;
                pnStart = pnz.StartSong(pnz.Player, pnM) ?? "";
                for (int pnK = 0; pnK < 600; pnK++) pnz.Tick(1f / 60f);
                pnStopped = !pnS.Playing;
                pnz.StartSong(pnz.Player, pnM);
                pnz.Player.Position = pnM.Center + new Vector2(6f, 0f);
                pnz.Tick(0.1f);
                pnWalked = !pnS.Playing;
                pnLoose = pnz.WrenchInstrument(pnM) + " " + (pnz.StartSong(pnz.Player, pnM) ?? "");
            }
            // offset + 12 x octave: C4 48, E3 40, G3 43 | A#3 46 | Bb2 34 | rest | D9 110; BPM 60 = tempo 10 ds; "/2" = 5 ds
            string pnFirst = pnS != null && pnS.Chords.Count == 5 ? string.Join(" ", pnS.Chords.ConvertAll(x => string.Join("-", System.Array.ConvertAll(x, y => y.ToString()))).ToArray()) : "";
            Check(pnM != null && pnFirst == "48-40-43 46 34  110" && Mathf.Abs(pnS.Tempo - 10f) < 0.01f && Mathf.Abs(pnDelay - 0.5f) < 0.01f && pnStart.StartsWith("Вы начинаете")
                  && pnS.NotesPlayed >= 12 && pnStopped && pnWalked && pnLoose.Contains("Сначала прикрутите"),
                  "piano: " + pnz.MachinesOf("piano").Count + " on the map; chords " + pnFirst + ", tempo " + (pnS != null ? pnS.Tempo.ToString("0.00") : "-") + " ds, /2 waits " + pnDelay.ToString("0.00") + " s; notes " + string.Join(" ", pnNotes.GetRange(0, Mathf.Min(8, pnNotes.Count)).ToArray()) + "; " + pnLoose);
        }
        // cryogenic storage (cryopod.dm): a crewmate without a player put in a pod leaves after 30 s; gear to the console
        {
            StationSim cyz = new StationSim(file, cat, 4545);
            cyz.AddMember(new CharacterProfile { name = "Смотритель" }, engineer, true);
            cyz.Threats = false;
            Machine cyPod = cyz.MachinesOf("cryopod").Find(x => !x.Type.Contains("/tele"));
            Machine cyCon = cyPod != null ? cyz.MachinesOf("cryo_console").Count > 0 ? cyz.MachinesOf("cryo_console")[0] : null : null;
            CrewMember cyNpc = cyz.AddMember(new CharacterProfile { name = "Соня Дрёмова" }, engineer, false);
            cyz.Give(cyNpc, cyz.SpawnItem("/obj/item/crowbar", cyNpc.Position));
            CrewMember cyNpc2 = cyz.AddMember(new CharacterProfile { name = "Тихон Покоев" }, engineer, false);
            string cyPut = "", cyDeadRef = "", cyDenied = "", cyGot = "";
            bool cyGone = false, cyListed = false, cyHidden = false;
            int cyItems = 0, cyPkgs = 0;
            if (cyPod != null && cyCon != null && cyNpc != null)
            {
                cyItems = new List<ItemEntity>(cyNpc.AllItems()).Count;
                cyz.Player.Position = cyPod.Center;
                cyNpc.Position = cyPod.Center + new Vector2(0f, -1f);
                cyz.Player.PullPerson = cyNpc;
                cyPut = cyz.PutPersonIn(cyz.Player, cyNpc, cyPod) ?? "ok";
                for (int cyK = 0; cyK < 31; cyK++) cyz.Tick(1f);
                cyGone = cyNpc.Cryo && cyPod.Occupant == null;
                cyListed = cyz.FrozenCrewList.Exists(x => x.Name == cyNpc.Name);
                cyHidden = cyNpc.InTransit;
                cyPkgs = cyCon.Contents.Count;
                CrewMember cyCorpse = cyNpc2;
                if (cyCorpse != null) { cyCorpse.Dead = true; cyCorpse.Position = cyPod.Center; cyDeadRef = cyz.PutPersonIn(cyz.Player, cyCorpse, cyPod) ?? ""; }
                if (cyPkgs > 0)
                {
                    cyz.Player.Access = new AccessSet(new int[0]);
                    cyDenied = cyz.CryoRetrieve(cyz.Player, cyCon, cyCon.Contents[0]);
                    cyz.Player.Access = new AccessSet(new[] { 19 });
                    cyz.Player.Hands[0] = null; cyz.Player.Hands[1] = null;
                    cyz.Player.Position = cyCon.Center;
                    cyGot = cyz.CryoRetrieve(cyz.Player, cyCon, cyCon.Contents[0]);
                }
            }
            Check(cyPod != null && cyCon != null && cyNpc != null && cyPut == "ok" && cyGone && cyListed && cyHidden && (cyItems == 0 || cyPkgs == 1)
                  && (cyDeadRef == "" || cyDeadRef.StartsWith("Мёртвых")) && (cyPkgs == 0 || (cyDenied == "Доступ запрещён." && cyGot.StartsWith("Консоль"))),
                  "cryo: " + cyz.MachinesOf("cryopod").Count + " pods, " + cyz.MachinesOf("cryo_console").Count + " consoles; " + (cyNpc != null ? cyNpc.Name : "-") + " with " + cyItems + " items → storage " + cyGone + ", packages " + cyPkgs + "; " + cyDeadRef + " " + cyDenied + " " + cyGot);
        }
        // an air alarm mapped onto its wall (EVA Storage, 102,130) reads the room beside it, not 0 kPa of the wall
        {
            StationSim waz = new StationSim(file, cat, 4646);
            waz.AddMember(new CharacterProfile { name = "Атмосферник" }, engineer, true);
            waz.Threats = false;
            Machine waM = waz.MachinesOf("air_alarm").Find(x => waz.Atmos.IsBlocked(waz.Map.Index(x.X, x.Y)) && waz.Map.File.areas[x.Area].name == "EVA Storage");
            for (int waK = 0; waK < 30; waK++) waz.Tick(1f);
            float waP = 0f, waT = 0f; int waPd = 0, waTd = 0;
            int waDanger = waM != null ? waz.AlarmDanger(waM, out waP, out waT, new float[7], new int[7], out waPd, out waTd) : -1;
            bool waTask = waz.Tasks.Exists(x => !x.Done && x.Kind == TaskKind.FixAtmos && x.Text != null && x.Text.Contains("EVA Storage"));
            Check(waM != null && waP > 90f && waDanger == 0 && !waTask, "wall-mounted air alarm in EVA Storage reads " + waP.ToString("0") + " kPa, danger " + waDanger + ", FixAtmos job " + waTask);
        }
        // foam dispenser (ai_slipper.dm) and slipping (effects_foam.dm, handle_slip): access, spread, a slip, galoshes, melt
        {
            StationSim fmz = new StationSim(file, cat, 4747);
            fmz.AddMember(new CharacterProfile { name = "Инженер ИИ" }, engineer, true);
            fmz.Threats = false;
            Machine fmM = fmz.MachinesOf("ai_slipper").Count > 0 ? fmz.MachinesOf("ai_slipper")[0] : null;
            string fmDenied = "", fmOk = "", fmCool = "";
            int fmTiles = 0, fmLeft = -1;
            bool fmFell = false, fmGaloshes = false, fmMelted = false;
            if (fmM != null)
            {
                fmz.Player.Position = fmM.Center;
                fmz.Player.Access = new AccessSet(new int[0]);
                fmDenied = fmz.UseFoamDispenser(fmz.Player, fmM) ?? "";
                fmz.Player.Access = new AccessSet(new[] { 16 });
                fmz.Player.Position = fmM.Center + new Vector2(8f, 8f);
                fmOk = fmz.UseFoamDispenser(fmz.Player, fmM) ?? "";
                fmCool = fmz.UseFoamDispenser(fmz.Player, fmM) ?? "";
                for (int fmK = 0; fmK < 15; fmK++) fmz.Tick(0.2f);   // ten rings spread
                fmTiles = fmz.FoamCount;
                CrewMember fmW = fmz.AddMember(new CharacterProfile { name = "Прохожий" }, engineer, false);
                fmW.Position = fmM.Center + new Vector2(1f, 0f); fmz.Tick(0.05f);
                fmW.Position = fmM.Center; fmz.Tick(0.05f);
                fmFell = fmW.Knockdown > 5f;
                CrewMember fmG = fmz.AddMember(new CharacterProfile { name = "В галошах" }, engineer, false);
                ItemEntity fmShoes = fmz.SpawnItem("/obj/item/clothing/shoes/galoshes", fmG.Position);
                fmG.Worn["feet"] = fmShoes; fmShoes.Holder = fmG;
                fmG.Position = fmM.Center + new Vector2(0f, 1f); fmz.Tick(0.05f);
                fmG.Position = fmM.Center; fmz.Tick(0.05f);
                fmGaloshes = fmG.Knockdown <= 0f;
                for (int fmK = 0; fmK < 60; fmK++) fmz.Tick(0.2f);
                fmMelted = fmz.FoamCount == 0;
                fmLeft = fmz.SlipperUses(fmM);
            }
            Check(fmM != null && fmDenied == "Доступ запрещён." && fmOk.StartsWith("Вы включаете") && fmCool.Contains("перезаряжается") && fmTiles > 9 && fmFell && fmGaloshes && fmMelted && fmLeft == 19,
                  "foam dispenser: " + fmz.MachinesOf("ai_slipper").Count + " on the map; " + fmDenied + " " + fmOk + " " + fmCool + " foam over " + fmTiles + " tiles, slipped " + fmFell + ", galoshes kept up " + fmGaloshes + ", melted " + fmMelted);
        }
        // wet floors (wet_floor.dm, mop.dm, water reaction_turf) and slippery items (soap 80, banana peel 40)
        {
            StationSim wfz = new StationSim(file, cat, 4848);
            CrewMember wfJ = wfz.AddMember(new CharacterProfile { name = "Уборщица" }, engineer, true);
            wfz.Threats = false;
            for (int wfK = 0; wfK < 3; wfK++) wfz.Tick(1f);   // the gravity generator comes up with the power
            Int2 wfC = wfz.Map.Hallway[wfz.Map.Hallway.Count / 2];
            wfJ.Position = new Vector2(wfC.x + 0.5f, wfC.y + 1.5f);
            ItemEntity wfMop = wfz.SpawnItem("/obj/item/mop", wfJ.Position);
            wfJ.Hands[0] = null; wfJ.Hands[1] = null; wfz.Give(wfJ, wfMop);
            if (wfMop.Chem == null) wfMop.Chem = new ReagentHolder(5f);
            wfMop.Chem.Add(Chem.Water, 5f, AtmosGrid.T20C);
            wfz.CleanTile(wfJ, wfC, wfMop);
            float wfLeft = wfz.WetLeft(wfC);
            CrewMember wfW = wfz.AddMember(new CharacterProfile { name = "Шагом" }, engineer, false);
            wfW.Walking = true;
            wfW.Position = new Vector2(wfC.x - 0.5f, wfC.y + 0.5f); wfz.Tick(0.05f);
            wfW.Position = new Vector2(wfC.x + 0.5f, wfC.y + 0.5f); wfz.Tick(0.05f);
            bool wfWalkSafe = wfW.Knockdown <= 0f;
            CrewMember wfR = wfz.AddMember(new CharacterProfile { name = "Бегом" }, engineer, false);
            wfR.Walking = false;
            wfW.Position = wfJ.Position;   // the walker steps aside
            wfR.Position = new Vector2(wfC.x - 0.5f, wfC.y + 0.5f); wfz.Tick(0.05f);
            wfR.Position = new Vector2(wfC.x + 0.5f, wfC.y + 0.5f); wfz.Tick(0.05f);
            bool wfRunFell = wfR.Knockdown > 4f;
            string wfWhy = "gravity " + wfz.Gravity + ", lying " + wfR.Lying + ", wet " + wfz.WetAt(wfC);
            for (int wfK = 0; wfK < 20; wfK++) wfz.Tick(1f);   // 10 s of water at 20 °C: dries in 15 s
            bool wfDry = !wfz.WetAt(wfC);
            Int2 wfP = wfz.Map.Hallway[wfz.Map.Hallway.Count / 3];
            wfz.SpawnItem("/obj/item/grown/bananapeel", new Vector2(wfP.x + 0.5f, wfP.y + 0.5f));
            CrewMember wfB = wfz.AddMember(new CharacterProfile { name = "Шутник" }, engineer, false);
            wfB.Position = new Vector2(wfP.x + 1.5f, wfP.y + 0.5f); wfz.Tick(0.05f);
            wfB.Position = new Vector2(wfP.x + 0.5f, wfP.y + 0.5f); wfz.Tick(0.05f);
            bool wfPeel = wfB.Knockdown > 2f;
            Check(Mathf.Abs(wfLeft - 10f) < 0.6f && wfWalkSafe && wfRunFell && wfDry && wfPeel,
                  "wet floor: the mop wets the tile for " + wfLeft.ToString("0.0") + " s; a walker keeps up " + wfWalkSafe + ", a runner slips " + wfRunFell + " (" + wfWhy + "), dry after 20 s " + wfDry + "; banana peel trips " + wfPeel);
        }
        // Color Mate (colormate.dm): apparel only, too dark refused, paint shows on the worn sprite, clear, take back
        {
            StationSim cmz = new StationSim(file, cat, 4949);
            cmz.AddMember(new CharacterProfile { name = "Модница" }, engineer, true);
            cmz.Threats = false;
            for (int cmK = 0; cmK < 3; cmK++) cmz.Tick(1f);
            Machine cmM = cmz.MachinesOf("color_mate").Count > 0 ? cmz.MachinesOf("color_mate")[0] : null;
            string cmWrench = "", cmDark = "", cmPaint = "", cmTake = "";
            bool cmWorn = false;
            if (cmM != null)
            {
                cmz.Player.Position = cmM.Center;
                ItemEntity cmW = cmz.SpawnItem("/obj/item/wrench", cmz.Player.Position);
                cmz.Player.Hands[0] = null; cmz.Player.Hands[1] = null; cmz.Give(cmz.Player, cmW);
                cmWrench = cmz.InsertIntoColorMate(cmz.Player, cmM, cmW) ?? "refused";
                ItemEntity cmHat = cmz.SpawnItem("/obj/item/clothing/head/beret", cmz.Player.Position);
                cmz.Player.Hands[0] = null; cmz.Player.Hands[1] = null; cmz.Give(cmz.Player, cmHat);
                cmz.InsertIntoColorMate(cmz.Player, cmM, cmHat);
                cmz.SetColorMateColor(cmM, new Color(0.1f, 0.05f, 0.1f));
                cmDark = cmz.ColorMatePaint(cmz.Player, cmM) ?? "";
                cmz.SetColorMateColor(cmM, new Color(0.2f, 0.8f, 0.3f));
                cmPaint = cmz.ColorMatePaint(cmz.Player, cmM) ?? "";
                cmz.Player.Hands[0] = null; cmz.Player.Hands[1] = null;
                cmTake = cmz.ColorMateTake(cmz.Player, cmM) ?? "";
                cmz.Player.Worn["head"] = cmHat; cmHat.Holder = cmz.Player;
                cmz.Player.Hands[0] = null; cmz.Player.Hands[1] = null;
                cmWorn = cmHat.Tinted && Mathf.Abs(cmHat.Tint.g - 0.8f) < 0.01f;
            }
            Check(cmM != null && cmWrench == "refused" && cmDark.Contains("слишком тёмный") && cmPaint.Contains("перекрашен") && cmTake.StartsWith("Вы достаёте") && cmWorn,
                  "Color Mate: " + cmz.MachinesOf("color_mate").Count + " on the map; wrench " + cmWrench + "; " + cmDark + " " + cmPaint + " " + cmTake);
        }
        // genetics (dna.dm, dna_scanner.dm, dna_console.dm): 8 blocks, X genes, pulses to the true sequence turn the
        // mutation on, it gets discovered, radiation accrues, scramble cooldown
        {
            StationSim gnz = new StationSim(file, cat, 5050);
            gnz.AddMember(new CharacterProfile { name = "Генетик" }, engineer, true);
            gnz.Threats = false;
            for (int gnK = 0; gnK < 3; gnK++) gnz.Tick(1f);
            Machine gnCon = gnz.MachinesOf("dna_console").Find(x => gnz.ConsoleScanner(x) != null);
            Machine gnScan = gnCon != null ? gnz.ConsoleScanner(gnCon) : null;
            CrewMember gnP = gnz.AddMember(new CharacterProfile { name = "Подопытный" }, engineer, false);
            DnaState gnD = gnz.Dna(gnP);
            int gnX = 0; bool gnRaceFirst = false, gnActive = false, gnFound = false, gnNoPatient = false;
            string gnScr = "", gnScr2 = "", gnPick = "";
            if (gnCon != null && gnScan != null && gnD != null)
            {
                gnNoPatient = gnz.PulseGene(gnCon, gnD.Index[0], 0, 'A') == "Нет пациента в сканере.";
                foreach (string gnT in gnD.Index) foreach (char gnCh in gnD.Genes[gnT]) if (gnCh == 'X') gnX++;
                gnRaceFirst = gnD.Index.Contains(StationSim.RaceMut);
                gnP.Position = gnScan.Center;
                gnz.Player.Position = gnScan.Center + new Vector2(0f, 1f);
                gnP.Knockdown = 5f;   // lying, so they can be put in
                gnz.PutPersonIn(gnz.Player, gnP, gnScan);
                gnPick = gnD.Index.Find(gnT => gnT != StationSim.RaceMut);
                string gnTrue = gnz.TrueSequence(gnPick);
                for (int gnK = 0; gnK < gnTrue.Length; gnK++) if (gnD.Genes[gnPick][gnK] != gnTrue[gnK]) gnz.PulseGene(gnCon, gnPick, gnK, gnTrue[gnK]);
                gnActive = gnz.HasMutation(gnP, gnPick);
                gnFound = gnz.MutationDiscovered(gnPick);
                gnScr = gnz.ScrambleDna(gnCon) ?? "";
                for (int gnK = 0; gnK < 61; gnK++) gnz.Tick(1f);
                gnScr = gnz.ScrambleDna(gnCon) ?? "";
                gnScr2 = gnz.ScrambleDna(gnCon) ?? "";
            }
            Check(gnCon != null && gnD != null && gnD.Index.Count == StationSim.DnaBlocks && gnRaceFirst && gnX > 20 && gnNoPatient && gnActive && gnFound && gnP.Radiation >= 45f   /* it decays 0.5 a 2 s tick */
                  && gnScr.StartsWith("ДНК-цепи") && gnScr2.StartsWith("Перемешивание будет"),
                  "genetics: " + gnz.MachinesOf("dna_console").Count + " consoles; 8 blocks, " + gnX + " unknown genes; " + (gnPick != null ? gnz.BlockName(gnPick) : "-") + " active " + gnActive + ", discovered " + gnFound + ", radiation " + gnP.Radiation.ToString("0") + "; " + gnScr + " / " + gnScr2);
        }
        // genetics part 2: radiation sickness (life.dm, species.dm), Space Adaptation resists cold, Mute is silent,
        // Radioactivity irradiates those around
        {
            StationSim mtz = new StationSim(file, cat, 5151);
            mtz.AddMember(new CharacterProfile { name = "Лаборант" }, engineer, true);
            mtz.Threats = false;
            for (int mtK = 0; mtK < 3; mtK++) mtz.Tick(1f);
            CrewMember mtA = mtz.AddMember(new CharacterProfile { name = "Облучённый" }, engineer, false);
            mtA.Radiation = 900f;
            float mtTox0 = mtA.Tox;
            for (int mtK = 0; mtK < 10; mtK++) mtz.Tick(1f);
            bool mtSick = mtA.Tox > mtTox0 + 0.5f && mtA.Radiation < 900f;
            CrewMember mtB = mtz.AddMember(new CharacterProfile { name = "Космонавт" }, engineer, false);
            DnaState mtD = mtz.Dna(mtB);
            mtD.Active.Add("/datum/mutation/human/space_adaptation");
            bool mtCold = StationSim.HasTrait(mtB, "RESISTCOLD") && StationSim.HasTrait(mtB, "RESISTLOWPRESSURE");
            mtD.Active.Add("/datum/mutation/human/deaf");
            mtCold = mtCold && mtz.IsDeaf(mtB);
            mtD.Active.Add("/datum/mutation/human/mute");
            string mtBefore = mtz.LastSpeech;
            mtz.Say(mtB, "Проверка связи.");
            bool mtMute = mtz.LastSpeech == mtBefore;
            CrewMember mtC = mtz.AddMember(new CharacterProfile { name = "Сосед" }, engineer, false);
            mtD.Active.Add("/datum/mutation/human/radioactive");
            mtC.Position = mtB.Position + new Vector2(0.5f, 0f);
            mtz.Tick(2.1f);
            bool mtRad = mtC.Radiation > 1f && mtB.Radiation > 1f;
            Check(mtSick && mtCold && mtMute && mtRad,
                  "radiation and mutations: 900 rads gave tox " + (mtA.Tox - mtTox0).ToString("0.0") + " in 10 s, rads now " + mtA.Radiation.ToString("0") + "; space adaptation traits and deafness " + mtCold + "; mute silent " + mtMute + "; radioactive neighbour " + mtC.Radiation.ToString("0.0") + " rads");
        }
        // mutadone clears mutations and breaks the blocks again; potassium iodide takes rads away
        {
            StationSim mdz = new StationSim(file, cat, 5252);
            mdz.AddMember(new CharacterProfile { name = "Врач" }, engineer, true);
            mdz.Threats = false;
            CrewMember mdP = mdz.AddMember(new CharacterProfile { name = "Мутант" }, engineer, false);
            DnaState mdD = mdz.Dna(mdP);
            string mdT = mdD.Index.Find(x => x != StationSim.RaceMut);
            mdD.Genes[mdT] = mdz.TrueSequence(mdT);
            mdz.DomutCheck(mdP);
            bool mdOn = mdz.HasMutation(mdP, mdT);
            if (mdP.Chem == null) mdP.Chem = new ReagentHolder(1000f);
            mdP.Chem.Add("/datum/reagent/medicine/mutadone", 5f, AtmosGrid.T20C);
            mdP.Chem.Add("/datum/reagent/medicine/potass_iodide", 10f, AtmosGrid.T20C);
            mdP.Radiation = 300f;
            for (int mdK = 0; mdK < 9; mdK++) mdz.Tick(1f);   // four 2 s Life ticks
            bool mdOff = !mdz.HasMutation(mdP, mdT) && mdD.Genes[mdT] != mdz.TrueSequence(mdT);
            Check(mdOn && mdOff && mdP.Radiation < 280f,
                  "mutadone: " + mdz.BlockName(mdT) + " on " + mdOn + ", off after mutadone " + mdOff + "; potassium iodide: 300 → " + mdP.Radiation.ToString("0") + " rads");
        }
        // radiation waves (radiation_wave.dm, rad_act): inverse square, the skin's 14, a radiation suit and hood stop it
        {
            StationSim rwz = new StationSim(file, cat, 5353);
            rwz.AddMember(new CharacterProfile { name = "Дозиметрист" }, engineer, true);
            rwz.Threats = false;
            Int2 rwC = rwz.Map.Hallway[rwz.Map.Hallway.Count / 2];
            CrewMember rwBare = rwz.AddMember(new CharacterProfile { name = "Без костюма" }, engineer, false);
            CrewMember rwSuit = rwz.AddMember(new CharacterProfile { name = "В костюме" }, engineer, false);
            CrewMember rwFar = rwz.AddMember(new CharacterProfile { name = "Далеко" }, engineer, false);
            rwBare.Position = new Vector2(rwC.x + 0.5f, rwC.y + 0.5f);
            rwSuit.Position = rwBare.Position;
            rwFar.Position = rwBare.Position + new Vector2(40f, 0f);
            foreach (string rwT in new[] { "/obj/item/clothing/suit/radiation", "/obj/item/clothing/head/radiation" })
            {
                ItemEntity rwE = rwz.SpawnItem(rwT, rwSuit.Position);
                rwSuit.Worn[rwT.Contains("/suit/") ? "suit" : "head"] = rwE; rwE.Holder = rwSuit;
            }
            float rwArmor = StationSim.RadArmor(rwSuit);
            rwz.RadiationPulseAt(rwBare.Position + new Vector2(3f, 0f), 2000f);
            rwz.RadiationPulseAt(rwBare.Position, 10f);   // below the skin's protection
            Check(rwBare.Radiation > 20f && rwSuit.Radiation < rwBare.Radiation * 0.5f && rwFar.Radiation == 0f,
                  "radiation wave: 2000 at 3 tiles → bare " + rwBare.Radiation.ToString("0.0") + " rads, radiation suit and hood (RAD " + rwArmor.ToString("0") + ") " + rwSuit.Radiation.ToString("0.0") + ", 40 tiles away " + rwFar.Radiation.ToString("0.0"));
        }
        // the surgeries' last steps (cavity_implant.dm, embalming.dm, dental_implant.dm, emergency_cardioversion_recovery.dm)
        {
            StationSim svz = new StationSim(file, cat, 5454);
            CrewMember svDoc = svz.AddMember(new CharacterProfile { name = "Хирург" }, engineer, true);
            svz.Threats = false;
            CrewMember svP = svz.AddMember(new CharacterProfile { name = "Пациент" }, engineer, false);
            Surgery svS = new Surgery { Zone = "chest" };
            ItemEntity svPen = svz.SpawnItem("/obj/item/pen", svDoc.Position);
            svDoc.Hands[0] = null; svDoc.Hands[1] = null; svz.Give(svDoc, svPen);
            string svIn = svz.SurgeryStepForTest(svDoc, svP, svS, "handle_cavity", svPen) ?? "";
            bool svHidden = svP.CavityItem == svPen && svDoc.HeldItem == null;
            string svOut = svz.SurgeryStepForTest(svDoc, svP, svS, "handle_cavity", null) ?? "";
            ItemEntity svPill = svz.SpawnItem("/obj/item/reagent_containers/pill", svDoc.Position);
            if (svPill.Chem == null) svPill.Chem = new ReagentHolder(50f);
            svPill.Chem.Add("/datum/reagent/medicine/potass_iodide", 10f, AtmosGrid.T20C);
            svDoc.Hands[0] = null; svDoc.Hands[1] = null; svz.Give(svDoc, svPill);
            string svPillIn = svz.SurgeryStepForTest(svDoc, svP, svS, "insert_pill", svPill) ?? "";
            string svBite = svz.BiteDentalPill(svP) ?? "";
            bool svSwallowed = svP.Chem != null && svP.Chem.Amount("/datum/reagent/medicine/potass_iodide") > 9f;
            svP.Dead = true; svP.DeathTime = svz.Elapsed; svP.Organ[1] = 40f;
            string svShock = svz.SurgeryStepForTest(svDoc, svP, svS, "ventricular_electrotherapy", null) ?? "";
            string svEmb = svz.SurgeryStepForTest(svDoc, svP, svS, "embalming", null) ?? "";
            svP.Implants.Add(new ImplantState { Type = "/obj/item/implant/tracking" });
            ItemEntity svCase = svz.SpawnItem("/obj/item/implantcase", svDoc.Position);
            svDoc.Hands[0] = null; svDoc.Hands[1] = null; svz.Give(svDoc, svCase);
            svz.ImplantIn(svCase);
            string svExt = svz.SurgeryStepForTest(svDoc, svP, svS, "extract_implant", null) ?? "";
            bool svCased = svP.Implants.Count == 0 && svz.ImplantIn(svCase) == "/obj/item/implant/tracking";
            // the new operations show in the menu (Surgeries.Ported) and act
            bool svMenu = Surgeries.Ported.Exists(x => x.id == "cardioversion") && Surgeries.Ported.Exists(x => x.id == "cavity_implant") && Surgeries.Ported.Exists(x => x.id == "sew_up_the_mouth");
            CrewMember svQ = svz.AddMember(new CharacterProfile { name = "Буян" }, engineer, false);
            svz.SurgeryStepForTest(svDoc, svQ, svS, "pacify", null);
            svz.SurgeryStepForTest(svDoc, svQ, svS, "sew_up_the_mouth", null);
            string svBefore = svz.LastSpeech;
            svz.Say(svQ, "Ммм!");
            bool svMuted = svz.LastSpeech == svBefore;
            svQ.Intent = StationSim.IntentHarm;
            float svHp = svDoc.Brute;
            svz.Attack(svQ, svDoc, null);
            bool svCalm = svDoc.Brute == svHp && svQ.Pacifist;
            Check(svHidden && svOut.StartsWith("Вы достаёте") && svPillIn.StartsWith("Таблетка") && svSwallowed && !svP.Dead && svP.Organ[1] < 40f && svP.Husk && svCased && svMenu && svMuted && svCalm,
                  "surgery steps: " + svIn + " / " + svOut + " / " + svPillIn + " " + svBite + " / cardioversion: " + svShock + " / " + svEmb + " / " + svExt + " / in the menu " + svMenu + ", sewn mouth silent " + svMuted + ", pacifist harmless " + svCalm);
        }
        // plumbing (modules/plumbing): constructor → synthesizer, ducts, output gate; 10 u a second split among suppliers
        {
            StationSim plz = new StationSim(file, cat, 5555);
            CrewMember plMe = plz.AddMember(new CharacterProfile { name = "Сантехник" }, engineer, true);
            plz.Threats = false;
            for (int plT = 0; plT < 50; plT++) plz.Tick(0.1f);
            Int2 plAt = new Int2(-1, -1);
            foreach (Int2 plH in plz.Map.Hallway)
            {
                bool plFree = true;
                for (int plD = 0; plD < 4 && plFree; plD++) plFree = plz.PlumbCanPlace(new Int2(plH.x + plD, plH.y)) && plz.AreaPowered(plz.Map.File.area[plz.Map.Index(plH.x + plD, plH.y)]);
                if (plFree) { plAt = plH; break; }
            }
            ItemEntity plRcd = plz.SpawnItem("/obj/item/construction/plumbing", plMe.Position);
            plRcd.Mode = 3;   // the synthesizer blueprint
            string plMsg;
            Machine plSyn = plz.PlumbBuild(plMe, plAt, plRcd, out plMsg);
            plRcd.Mode = 1;   // the output gate
            Machine plOut = plz.PlumbBuild(plMe, new Int2(plAt.x + 3, plAt.y), plRcd, out plMsg);
            bool plBuilt = plSyn != null && plOut != null && plRcd.Matter == StationSim.PlumbMaxMatter - 30 && !plz.Plumb(plSyn).Anchored;
            plz.PlumbRotate(plSyn);                                              // facing west: the supply pipe east
            plz.PlumbRotate(plOut); plz.PlumbRotate(plOut); plz.PlumbRotate(plOut);   // facing east: the demand pipe west
            plz.PlumbWrench(plSyn); plz.PlumbWrench(plOut);
            plz.LayDuct(new Int2(plAt.x + 1, plAt.y));
            plz.LayDuct(new Int2(plAt.x + 2, plAt.y));
            plz.SetSynth(plSyn, "/datum/reagent/water", 5);
            bool plNet = plz.PlumbNetOn(plSyn, StationSim.DuctE) >= 0 && plz.PlumbNetOn(plSyn, StationSim.DuctE) == plz.PlumbNetOn(plOut, StationSim.DuctW);
            for (int plT = 0; plT < 200; plT++) plz.Tick(0.1f);
            float plGot = plOut.Chem.Amount("/datum/reagent/water");
            // the output gate fills a beaker; an unbolted machine stops taking
            ItemEntity plBeaker = plz.SpawnItem("/obj/item/reagent_containers/glass/beaker", plMe.Position);
            string plFill = plz.UsePlumbing(plMe, plOut, plBeaker);
            bool plFilled = StationSim.HolderOf(plBeaker).Amount("/datum/reagent/water") > 4f;
            plz.PlumbWrench(plOut);
            float plBefore = plOut.Chem.Total;
            for (int plT = 0; plT < 50; plT++) plz.Tick(0.1f);
            bool plStopped = plOut.Chem.Total <= plBefore + 0.01f;
            Check(plBuilt && plNet && plGot > 20f && plFilled && plStopped,
                  "plumbing: built " + plBuilt + " (" + plMsg + "), one net " + plNet + ", 20 s of a 5 u water synthesizer → output gate " + plGot.ToString("0.#") + " u; beaker: " + plFill + "; unbolted stops " + plStopped);
        }
        // plumbing part 2: input gate → filter (water left) → two output gates; a reaction chamber mixes on its recipe
        {
            StationSim p2z = new StationSim(file, cat, 5656);
            CrewMember p2Me = p2z.AddMember(new CharacterProfile { name = "Химик-сантехник" }, engineer, true);
            p2z.Threats = false;
            for (int p2T = 0; p2T < 50; p2T++) p2z.Tick(0.1f);
            // a free 3×3 block of floor
            Int2 p2At = new Int2(-1, -1);
            foreach (Int2 p2H in p2z.Map.Hallway)
            {
                bool p2Free = true;
                for (int p2X = -1; p2X <= 1 && p2Free; p2X++) for (int p2Y = -1; p2Y <= 1 && p2Free; p2Y++) p2Free = p2z.PlumbCanPlace(new Int2(p2H.x + p2X, p2H.y + p2Y));
                if (p2Free) { p2At = p2H; break; }
            }
            ItemEntity p2Rcd = p2z.SpawnItem("/obj/item/construction/plumbing", p2Me.Position);
            string p2Msg;
            p2Rcd.Mode = 4; Machine p2F = p2z.PlumbBuild(p2Me, p2At, p2Rcd, out p2Msg);                                   // filter: in north, out S / E (left) / W (right)
            p2Rcd.Mode = 0; Machine p2In = p2z.PlumbBuild(p2Me, new Int2(p2At.x, p2At.y + 1), p2Rcd, out p2Msg);           // input gate, supply turned south
            p2Rcd.Mode = 1; Machine p2Left = p2z.PlumbBuild(p2Me, new Int2(p2At.x + 1, p2At.y), p2Rcd, out p2Msg);         // output gate east, demand turned west
            Machine p2Down = p2z.PlumbBuild(p2Me, new Int2(p2At.x, p2At.y - 1), p2Rcd, out p2Msg);                          // output gate south, demand north
            p2z.PlumbRotate(p2In); p2z.PlumbRotate(p2In);                                           // facing north: supply south
            p2z.PlumbRotate(p2Left); p2z.PlumbRotate(p2Left); p2z.PlumbRotate(p2Left);            // facing east: demand west
            foreach (Machine p2M in new[] { p2F, p2In, p2Left, p2Down }) p2z.PlumbWrench(p2M);
            p2z.SetFilter(p2F, "/datum/reagent/water", true, true);
            p2In.Chem.Add("/datum/reagent/water", 20f, AtmosGrid.T20C);
            p2In.Chem.Add("/datum/reagent/fuel", 20f, AtmosGrid.T20C);
            for (int p2T = 0; p2T < 150; p2T++) p2z.Tick(0.1f);
            bool p2Sorted = p2Left.Chem.Amount("/datum/reagent/water") > 15f && p2Left.Chem.Amount("/datum/reagent/fuel") < 0.1f
                            && p2Down.Chem.Amount("/datum/reagent/fuel") > 15f && p2Down.Chem.Amount("/datum/reagent/water") < 0.1f;
            // a reaction chamber holds without reacting until its recipe is complete
            p2Rcd.Matter = StationSim.PlumbMaxMatter;
            p2Rcd.Mode = 8;
            Int2 p2C = new Int2(-1, -1);
            foreach (Int2 p2H in p2z.Map.Hallway) if (p2z.PlumbCanPlace(p2H) && Mathf.Abs(p2H.x - p2At.x) + Mathf.Abs(p2H.y - p2At.y) > 6) { p2C = p2H; break; }
            Machine p2Ch = p2z.PlumbBuild(p2Me, p2C, p2Rcd, out p2Msg);
            p2z.SetChamberRecipe(p2Ch, "/datum/reagent/water", 5f);
            p2Ch.Chem.Add("/datum/reagent/water", 2f, AtmosGrid.T20C);
            bool p2Held = p2Ch.Chem.NoReact && !p2z.Plumb(p2Ch).Emptying;
            Check(p2F != null && p2Sorted && p2Ch != null && p2Held,
                  "plumbing filter: left " + p2Left.Chem.Describe() + ", straight " + p2Down.Chem.Describe() + "; reaction chamber holds " + p2Held + " (" + p2Msg + ")");
        }
        // plumbing part 3: input gate → chemical press (10 u pills); a bottler fills a beaker from behind and moves it ahead
        {
            StationSim p3z = new StationSim(file, cat, 5757);
            CrewMember p3Me = p3z.AddMember(new CharacterProfile { name = "Фармацевт" }, engineer, true);
            p3z.Threats = false;
            for (int p3T = 0; p3T < 50; p3T++) p3z.Tick(0.1f);
            Int2 p3At = new Int2(-1, -1);
            foreach (Int2 p3H in p3z.Map.Hallway)
            {
                bool p3Free = true;
                for (int p3X = -1; p3X <= 1 && p3Free; p3X++) for (int p3Y = -1; p3Y <= 1 && p3Free; p3Y++) p3Free = p3z.PlumbCanPlace(new Int2(p3H.x + p3X, p3H.y + p3Y)) && p3z.AreaPowered(p3z.Map.File.area[p3z.Map.Index(p3H.x + p3X, p3H.y + p3Y)]);
                if (p3Free) { p3At = p3H; break; }
            }
            ItemEntity p3Rcd = p3z.SpawnItem("/obj/item/construction/plumbing", p3Me.Position);
            string p3Msg;
            p3Rcd.Mode = 9; Machine p3Press = p3z.PlumbBuild(p3Me, p3At, p3Rcd, out p3Msg);                              // demand north
            p3Rcd.Mode = 0; Machine p3In = p3z.PlumbBuild(p3Me, new Int2(p3At.x, p3At.y + 1), p3Rcd, out p3Msg);
            p3z.PlumbRotate(p3In); p3z.PlumbRotate(p3In);                                                                 // supply south
            p3z.PlumbWrench(p3Press); p3z.PlumbWrench(p3In);
            p3In.Chem.Add("/datum/reagent/medicine/potass_iodide", 30f, AtmosGrid.T20C);
            for (int p3T = 0; p3T < 120; p3T++) p3z.Tick(0.1f);
            int p3Pills = 0;
            List<ItemEntity> p3Here = p3z.ItemsAt(p3At);
            if (p3Here != null) foreach (ItemEntity p3E in p3Here) if (p3E.Def.type.StartsWith("/obj/item/reagent_containers/pill") && p3E.Chem != null && Mathf.Abs(p3E.Chem.Total - 10f) < 0.1f) p3Pills++;
            // the bottler, facing south: in from the north tile, out to the south one
            Int2 p3B = new Int2(-1, -1);
            foreach (Int2 p3H in p3z.Map.Hallway)
            {
                if (Mathf.Abs(p3H.x - p3At.x) + Mathf.Abs(p3H.y - p3At.y) < 6) continue;
                bool p3Free = true;
                for (int p3Y = -1; p3Y <= 1 && p3Free; p3Y++) p3Free = p3z.PlumbCanPlace(new Int2(p3H.x, p3H.y + p3Y)) && p3z.AreaPowered(p3z.Map.File.area[p3z.Map.Index(p3H.x, p3H.y + p3Y)]);
                if (p3Free) { p3B = p3H; break; }
            }
            p3Rcd.Matter = StationSim.PlumbMaxMatter;
            p3Rcd.Mode = 10; Machine p3Bot = p3z.PlumbBuild(p3Me, p3B, p3Rcd, out p3Msg);
            p3z.PlumbWrench(p3Bot);
            p3Bot.Chem.Add("/datum/reagent/water", 20f, AtmosGrid.T20C);
            ItemEntity p3Beaker = p3z.SpawnItem("/obj/item/reagent_containers/glass/beaker", new Vector2(p3B.x + 0.5f, p3B.y + 1.5f));
            for (int p3T = 0; p3T < 30; p3T++) p3z.Tick(0.1f);
            bool p3Bottled = p3Beaker.Chem != null && p3Beaker.Chem.Amount("/datum/reagent/water") > 9f && Mathf.FloorToInt(p3Beaker.Pos.y) == p3B.y - 1;
            // the fermenter: an apple on it turns into hard cider (apple.dm distill_reagent)
            p3Rcd.Matter = StationSim.PlumbMaxMatter;
            p3Rcd.Mode = 12;
            Int2 p3Fc = new Int2(-1, -1);
            foreach (Int2 p3H in p3z.Map.Hallway)
                if (Mathf.Abs(p3H.x - p3At.x) + Mathf.Abs(p3H.y - p3At.y) > 6 && Mathf.Abs(p3H.x - p3B.x) + Mathf.Abs(p3H.y - p3B.y) > 4 && p3z.PlumbCanPlace(p3H) && p3z.AreaPowered(p3z.Map.File.area[p3z.Map.Index(p3H.x, p3H.y)])) { p3Fc = p3H; break; }
            Machine p3Fer = p3z.PlumbBuild(p3Me, p3Fc, p3Rcd, out p3Msg);
            p3z.SpawnItem("/obj/item/reagent_containers/food/snacks/grown/apple", new Vector2(p3Fc.x + 0.5f, p3Fc.y + 0.5f));
            for (int p3T = 0; p3T < 15; p3T++) p3z.Tick(0.1f);
            bool p3Cider = p3Fer != null && p3Fer.Chem.Amount("/datum/reagent/consumable/ethanol/hcider") > 0f;
            Check(p3Press != null && p3Pills >= 2 && p3Bot != null && p3Bottled && p3Cider,
                  "plumbing press and bottler: " + p3Pills + " pills of 10 u from 30 u; beaker filled and moved ahead " + p3Bottled + "; fermenter: " + (p3Fer != null ? p3Fer.Chem.Describe() : "-") + " (" + p3Msg + ")");
        }
        // plumbing into a hydroponics tray; the medipen refiller (medipenrefill.dm)
        {
            StationSim pmz = new StationSim(file, cat, 5858);
            CrewMember pmMe = pmz.AddMember(new CharacterProfile { name = "Ботаник" }, engineer, true);
            pmz.Threats = false;
            for (int pmT = 0; pmT < 30; pmT++) pmz.Tick(0.1f);
            Machine pmTray = pmz.Machines.Find(x => x.Cls == "hydro_tray" && x.Type.StartsWith("/obj/machinery/hydroponics/constructable") && pmz.PlumbCanPlace(new Int2(x.X, x.Y + 1)));
            bool pmFed = false;
            if (pmTray != null)
            {
                ItemEntity pmRcd = pmz.SpawnItem("/obj/item/construction/plumbing", pmMe.Position);
                string pmM;
                pmRcd.Mode = 0; Machine pmIn = pmz.PlumbBuild(pmMe, new Int2(pmTray.X, pmTray.Y + 1), pmRcd, out pmM);
                pmz.PlumbRotate(pmIn); pmz.PlumbRotate(pmIn);   // supply south, into the tray
                pmz.PlumbWrench(pmIn);
                pmTray.Plant.Nutri.Clear();
                pmIn.Chem.Add("/datum/reagent/plantnutriment/robustharvestnutriment", 15f, AtmosGrid.T20C);
                for (int pmT = 0; pmT < 30; pmT++) pmz.Tick(0.1f);
                pmFed = pmTray.Plant.Nutri.Amount("/datum/reagent/plantnutriment/robustharvestnutriment") > 9f;
            }
            Int2 pmSpot = new Int2(-1, -1);
            foreach (Int2 pmH in pmz.Map.Hallway) if (pmz.PlumbCanPlace(pmH)) { pmSpot = pmH; break; }
            Machine pmRef = pmz.PlaceTemplateMachineForTest("/obj/machinery/medipen_refiller", pmSpot);   // as a frame with its board builds it
            bool pmRefilled = false;
            string pmR = "no refiller on the map";
            if (pmRef != null)
            {
                pmRef.Chem = null;
                ItemEntity pmBeaker = pmz.SpawnItem("/obj/item/reagent_containers/glass/beaker", pmMe.Position);
                StationSim.HolderOf(pmBeaker).Add("/datum/reagent/medicine/epinephrine", 20f, AtmosGrid.T20C);
                pmz.UseMedipenRefiller(pmMe, pmRef, pmBeaker);
                ItemEntity pmPen = pmz.SpawnItem("/obj/item/reagent_containers/hypospray/medipen", pmMe.Position);
                pmPen.Chem.Clear();
                pmR = pmz.UseMedipenRefiller(pmMe, pmRef, pmPen);
                for (int pmT = 0; pmT < 30; pmT++) pmz.Tick(0.1f);
                List<ItemEntity> pmOut = pmz.ItemsAt(new Int2(pmRef.X, pmRef.Y));
                pmRefilled = pmOut != null && pmOut.Exists(x => x.Def.type == "/obj/item/reagent_containers/hypospray/medipen" && x.Chem != null && x.Chem.Total > 10f);
            }
            Check(pmTray != null && pmFed && pmRef != null && pmRefilled, "plumbing into a tray: fed " + pmFed + "; medipen refiller: " + pmR + " → " + pmRefilled);
        }
        // pools (modules/pool): falling in, the edge, warm water, osmosis
        {
            StationSim poz = new StationSim(file, cat, 5959);
            CrewMember poMe = poz.AddMember(new CharacterProfile { name = "Пловец" }, engineer, true);
            poz.Threats = false;
            for (int poT = 0; poT < 30; poT++) poz.Tick(0.1f);
            StationSim.PoolState poP = poz.Pools.Find(x => x.Cells.Count > 4 && x.Controller != null);
            Int2 poIn = new Int2(-1, -1), poDry = new Int2(-1, -1);
            if (poP != null)
                foreach (int poI in poP.Cells)
                {
                    Int2 poC = poz.Map.FromIndex(poI);
                    foreach (Int2 poD in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                    {
                        Int2 poN = new Int2(poC.x + poD.x, poC.y + poD.y);
                        if (!poz.IsPool(poN) && !poz.Map.IsSolid(poN.x, poN.y) && poz.MachineAt(poN) == null) { poIn = poC; poDry = poN; break; }
                    }
                    if (poIn.x >= 0) break;
                }
            bool poFell = false, poHeld = false, poOut = false, poWarm = false, poOsm = false;
            if (poIn.x >= 0)
            {
                poP = poz.PoolAt(poIn);   // the controller that owns this water
                poMe.Position = new Vector2(poDry.x + 0.5f, poDry.y + 0.5f);
                poz.Tick(0.05f);
                poMe.Position = new Vector2(poIn.x + 0.5f, poIn.y + 0.5f);
                poz.Tick(0.05f);
                poFell = poMe.Knockdown > 1f && poMe.Oxy >= 5f;
                poMe.Knockdown = 0f;
                // the edge holds a swimmer back, then they climb out
                poMe.Position = new Vector2(poDry.x + 0.5f, poDry.y + 0.5f);
                poz.Tick(0.1f);
                poHeld = poMe.Cell == poIn;
                for (int poT = 0; poT < 25 && poMe.Cell != poDry; poT++) { poMe.Position = new Vector2(poDry.x + 0.5f, poDry.y + 0.5f); poz.Tick(0.1f); }
                poOut = poMe.Cell == poDry;
                // warm water and a pool of bicaridine
                poMe.Position = new Vector2(poIn.x + 0.5f, poIn.y + 0.5f);
                poz.Tick(0.1f);
                poMe.Knockdown = 0f;
                poz.PoolTemp(poP.Controller, 1);
                ItemEntity poBeaker = poz.SpawnItem("/obj/item/reagent_containers/glass/beaker", poMe.Position);
                StationSim.HolderOf(poBeaker).Add("/datum/reagent/medicine/bicaridine", 20f, AtmosGrid.T20C);
                poz.FeedPool(poMe, poP.Controller, poBeaker);
                float poT0 = poMe.BodyTemp;
                for (int poT = 0; poT < 20; poT++) { poMe.Position = new Vector2(poIn.x + 0.5f, poIn.y + 0.5f); poz.Tick(0.1f); }
                poWarm = poMe.BodyTemp > poT0 || !poz.Powered(poP.Controller);
                poOsm = StationSim.Blood(poMe).Amount("/datum/reagent/medicine/bicaridine") > 0f || !poz.Powered(poP.Controller);
            }
            Check(poP != null && poFell && poHeld && poOut && poWarm && poOsm,
                  "pool: " + (poP != null ? poP.Cells.Count + " tiles" : "none") + ", fell in " + poFell + ", held at the edge " + poHeld + ", climbed out " + poOut + ", warm " + poWarm + ", osmosis " + poOsm);
        }
        // the cryptographic sequencer (cards_ids.dm emag, emag_act of airlocks, closets, vendors, pool controllers)
        {
            StationSim emz = new StationSim(file, cat, 6060);
            CrewMember emMe = emz.AddMember(new CharacterProfile { name = "Агент" }, engineer, true);
            emz.Threats = false;
            for (int emT = 0; emT < 30; emT++) emz.Tick(0.1f);
            ItemEntity emCard = emz.SpawnItem("/obj/item/card/emag", emMe.Position);
            DoorState emD = null;
            foreach (DoorState emX in emz.Map.Doors) if (!emX.Open && emX.Info.kind == "airlock" && !emX.Info.windoor && !emX.Firelock && !emX.ButtonOnly && emz.DoorPowered(emX)) { emD = emX; break; }
            string emDr = emD != null ? emz.EmagDoor(emMe, emCard, emD) : "no door";
            for (int emT = 0; emT < 20; emT++) emz.Tick(0.1f);
            bool emOpen = emD != null && emD.Open && emD.Bolted;
            for (int emT = 0; emT < 30; emT++) emz.Tick(0.1f);   // power comes back: an emagged door stays open
            emOpen = emOpen && emD.Open;
            Machine emLocker = emz.Machines.Find(x => x.Cls == "closet" && x.Locked);
            string emL = emLocker != null ? emz.EmagMachine(emMe, emCard, emLocker) : "no locker";
            bool emBroken = emLocker != null && !emLocker.Locked && emLocker.Emagged;
            Machine emPool = emz.Machines.Find(x => x.Cls == "pool_controller" && emz.PoolOfController(x) != null);
            if (emPool != null) emz.EmagMachine(emMe, emCard, emPool);
            bool emUnsafe = emPool == null || emz.PoolOfController(emPool).Drainable;
            bool emCounted = emz.EmagUses(emCard) == 30 - 2 - (emPool != null ? 1 : 0);
            ItemEntity emDud = emz.SpawnItem("/obj/item/card/emag/empty", emMe.Position);
            string emSp = emz.EmagMachine(emMe, emDud, emLocker) ?? "";
            Check(emOpen && emBroken && emUnsafe && emCounted && emSp.Contains("сожжена"),
                  "emag: airlock " + emDr + " → bolted open " + emOpen + "; locker " + emL + "; pool safeties " + emUnsafe + "; uses " + emz.EmagUses(emCard) + "; spent card: " + emSp);
        }
        // playing cards (modules/cards): draw, flip, make a hand, back into the deck, shuffle
        {
            StationSim caz = new StationSim(file, cat, 6161);
            CrewMember caMe = caz.AddMember(new CharacterProfile { name = "Крупье" }, engineer, true);
            caz.Threats = false;
            caMe.Hands[0] = null; caMe.Hands[1] = null; caMe.ActiveHand = 0;
            ItemEntity caDeck = caz.SpawnItem("/obj/item/toy/cards/deck", caMe.Position);
            caz.Give(caMe, caDeck);
            int caFull = caz.Cards(caDeck).Cards.Count;
            string caTop = caz.Cards(caDeck).Cards[0];
            caz.CardsInHand(caMe, caDeck);
            ItemEntity caCard = caMe.Hands[1];
            bool caDrawn = caCard != null && caCard.Def.type == StationSim.CardSingle && caz.Cards(caDeck).Cards.Count == 51;
            caz.CardsInHand(caMe, caCard);   // flip it
            bool caShown = StationSim.ItemName(caCard) == StationSim.CardTitle(caTop);
            // a second card onto the first: a hand of two
            caz.Drop(caMe, caCard);
            caz.CardsInHand(caMe, caDeck);
            ItemEntity caSecond = caMe.Hands[1];
            caMe.ActiveHand = 1;
            string caU = (caSecond == null ? "no second card" : caz.CardsUse(caMe, caSecond, caCard)) ?? "null";
            ItemEntity caHand = caz.Items.FindLast(x => x.Def.type == StationSim.CardHand);   // the map has a hand of its own
            bool caHanded = caHand != null && caz.Cards(caHand).Cards.Count == 2;
            // the deck takes them back, then shuffles
            caMe.ActiveHand = 0;
            if (caHand != null) caz.CardsUse(caMe, caDeck, caHand);
            bool caBack = caz.Cards(caDeck).Cards.Count == 52;
            string caSh = caz.CardsAlt(caMe, caDeck) ?? "";
            ItemEntity caTarot = caz.SpawnItem("/obj/item/toy/cards/deck/tarot", caMe.Position);
            Check(caFull == 52 && caDrawn && caShown && caHanded && caBack && caSh.Contains("тасуете") && caz.Cards(caTarot).Cards.Count == 78,
                  "cards: " + caU + " / drawn " + caDrawn + ", 52 in a deck, drew " + caTop + " = " + StationSim.ItemName(caCard) + ", hand of 2 " + caHanded + ", back in the deck " + caBack + ", " + caSh + " tarot " + caz.Cards(caTarot).Cards.Count);
        }
        // the holodeck (modules/holodeck): programs load into the room, the last one derezzes, restricted ones need an emag
        {
            StationSim hoz = new StationSim(file, cat, 6262);
            CrewMember hoMe = hoz.AddMember(new CharacterProfile { name = "Отдыхающий" }, engineer, true);
            hoz.Threats = false;
            for (int hoT = 0; hoT < 30; hoT++) hoz.Tick(0.1f);
            Machine hoC = hoz.Machines.Find(x => x.Cls == "holodeck");
            List<HoloProgram> hoList = hoz.HoloPrograms(hoC);
            string hoBeach = hoz.LoadHoloProgram(hoC, "beach");
            HoloProgram hoB = hoz.HoloLoaded;
            int hoSame = 0;
            for (int hoI = 0; hoB != null && hoI < hoz.Map.File.area.Length; hoI++)
                if (hoz.Map.File.area[hoI] == System.Array.FindIndex(hoz.Map.File.areas, x => x.path == "/area/holodeck/rec_center")) hoSame++;
            string hoBurn = hoz.LoadHoloProgram(hoC, "burn");   // restricted: refused
            for (int hoT = 0; hoT < 30; hoT++) hoz.Tick(0.1f);
            ItemEntity hoCard = hoz.SpawnItem("/obj/item/card/emag", hoMe.Position);
            hoz.EmagMachine(hoMe, hoCard, hoC);
            string hoBurn2 = hoz.LoadHoloProgram(hoC, "burn");
            Check(hoC != null && hoList.Count >= 15 && hoBeach.Contains("загружена") && !hoBurn.Contains("загружена") && hoBurn2.Contains("загружена"),
                  "holodeck: " + hoList.Count + " programs; " + hoBeach + " (" + hoSame + " room tiles); burn before the emag: " + hoBurn + "; after: " + hoBurn2);
        }
        // sleep and dreams (status_effects sleeping, flufftext/Dreaming.dm); chloral hydrate puts one to sleep
        {
            StationSim drz = new StationSim(file, cat, 6363);
            CrewMember drMe = drz.AddMember(new CharacterProfile { name = "Соня" }, engineer, true);
            drz.Threats = false;
            for (int drT = 0; drT < 20; drT++) drz.Tick(0.1f);
            StationSim.Blood(drMe).Add("/datum/reagent/toxin/chloralhydrate", 15f, AtmosGrid.T20C);
            bool drAsleep = false;
            for (int drT = 0; drT < 300 && !drAsleep; drT++) { drz.Tick(0.1f); drAsleep = drMe.Sleeping > 0f; }
            bool drDown = drAsleep && !drMe.CanAct && drMe.Lying;
            string drDream = null;
            for (int drN = 0; drN < 40 && drDream == null; drN++)
            {
                drz.LastDream = null;
                drz.Dream(drMe);
                for (int drT = 0; drT < 30 && drMe.Sleeping > 0f; drT++) { drMe.Sleeping = Mathf.Max(drMe.Sleeping, 5f); drz.Tick(0.1f); }
                if (drz.LastDream != null && drz.LastDream.Contains("...")) drDream = drz.LastDream;
            }
            StationSim.Blood(drMe).Clear();
            for (int drT = 0; drT < 150; drT++) drz.Tick(0.1f);
            Check(drDown && drDream != null && drMe.Sleeping <= 0f && drMe.CanAct && StationSim.Dreams.strings.Length > 100,
                  "sleep: chloral hydrate puts them down " + drDown + ", dream «" + drDream + "», awake again " + drMe.CanAct);
        }
        // the RPD's devices (RPD.dm), the volumetric pump (volume_pump.dm) and the passive gate (passive_gate.dm)
        {
            StationSim vpz = new StationSim(file, cat, 6464);
            CrewMember vpMe = vpz.AddMember(new CharacterProfile { name = "Атмос" }, engineer, true);
            vpz.Threats = false;
            for (int vpT = 0; vpT < 10; vpT++) vpz.Tick(0.1f);
            // a powered floor run of three tiles with no machine and no layer-2 pipe
            Int2 vpCell = new Int2(-1, -1);
            System.Func<Int2, bool> vpFree = q => vpz.Map.InBounds(q.x, q.y) && vpz.Map.File.turfKind[vpz.Map.Index(q.x, q.y)] == StationFile.TurfFloor && !vpz.Map.IsSolid(q.x, q.y)
                && vpz.Map.DoorAt(q.x, q.y) == null && vpz.MachineAt(q) == null && (vpz.PipesAt(q) == null || !vpz.PipesAt(q).Exists(pq => pq.Layer == 2 || pq.Kind == "layer"));
            for (int vpY = 20; vpY < vpz.Map.Height - 20 && vpCell.x < 0; vpY += 3)
                for (int vpX = 20; vpX < vpz.Map.Width - 20 && vpCell.x < 0; vpX += 3)
                {
                    Int2 q = new Int2(vpX, vpY);
                    if (!vpz.OnStation(vpX, vpY) || !vpz.AreaPowered(vpz.Map.File.area[vpz.Map.Index(vpX, vpY)])) continue;
                    if (vpFree(q) && vpFree(new Int2(vpX - 1, vpY)) && vpFree(new Int2(vpX + 1, vpY)) && vpFree(new Int2(vpX - 2, vpY)) && vpFree(new Int2(vpX + 2, vpY))) vpCell = q;
                }
            string vpPlace = "-", vpPlace2 = "-";
            bool vpPushes = false, vpGate = false, vpNoBack = false, vpJoined = false;
            string vpTrace = "";
            if (vpCell.x >= 0)
            {
                vpz.Teleport(vpMe, new Vector2(vpCell.x + 0.5f, vpCell.y + 1.5f));
                vpMe.SetFacing(Vector2.right);
                vpz.LayPipe(vpMe, new Int2(vpCell.x - 1, vpCell.y), 2, "");   // the input pipe first: it turns toward the pump
                vpPlace = vpz.PlaceAtmosDevice(vpMe, vpCell, 1) ?? "ok";       // volumetric pump, output east
                vpz.LayPipe(vpMe, new Int2(vpCell.x + 1, vpCell.y), 2, "");
                for (int vpT = 0; vpT < 30; vpT++) vpz.Tick(0.1f);
                Machine vpM = vpz.MachineAt(vpCell);
                GasMix vpA = vpM != null ? vpz.PipeNet(vpM.PipeA) : null, vpB = vpM != null ? vpz.PipeNet(vpM.PipeB) : null;
                vpJoined = vpM != null && StationSim.IsVolumePump(vpM) && vpA != null && vpB != null && vpA != vpB;
                if (vpJoined)
                {
                    // 20 mol of N2 behind, 60 mol ahead: the volumetric pump still pushes forward, against the pressure
                    vpA.O2 = vpA.CO2 = vpA.Pl = vpA.N2O = vpA.H2O = vpA.Trit = 0f; vpA.N2 = 20f; vpA.Temp = AtmosGrid.T20C;
                    vpB.O2 = vpB.CO2 = vpB.Pl = vpB.N2O = vpB.H2O = vpB.Trit = 0f; vpB.N2 = 60f; vpB.Temp = AtmosGrid.T20C;
                    vpM.On = true; vpM.Target = 35f;
                    for (int vpT = 0; vpT < 200; vpT++) vpz.Tick(0.1f);
                    vpA = vpz.PipeNet(vpM.PipeA); vpB = vpz.PipeNet(vpM.PipeB);
                    vpTrace += " pump: behind " + vpA.Moles.ToString("0.0") + " mol " + vpA.Pressure.ToString("0") + " kPa, ahead " + vpB.Moles.ToString("0.0") + " mol " + vpB.Pressure.ToString("0") + " kPa;";
                    vpPushes = vpA.Moles < 2f && vpB.Moles > 77f && vpB.Pressure > vpA.Pressure;
                    // the same device as a passive gate (no power needed), to 101 kPa: 20 mol behind, the output emptied
                    vpM.Type = "/obj/machinery/atmospherics/components/binary/passive_gate";
                    vpM.Target = 101.325f;
                    vpA.N2 = 60f; vpB.N2 = 0f; vpA.Temp = vpB.Temp = AtmosGrid.T20C;
                    for (int vpT = 0; vpT < 300; vpT++) vpz.Tick(0.1f);
                    float vpOut = vpB.Pressure, vpIn = vpA.Pressure;
                    vpTrace += " gate: in " + vpIn.ToString("0") + " kPa, out " + vpOut.ToString("0") + " kPa;";
                    vpGate = vpOut > 85f && vpOut <= 102f && vpIn > vpOut;
                    // the output above the input: nothing flows back
                    vpB.N2 = 80f; vpA.N2 = 5f;
                    float vpB0 = vpB.Moles;
                    for (int vpT = 0; vpT < 100; vpT++) vpz.Tick(0.1f);
                    vpNoBack = vpB.Moles >= vpB0 - 0.01f;
                    vpTrace += " back: ahead " + vpB0.ToString("0.0") + " -> " + vpB.Moles.ToString("0.0") + " mol";
                }
                vpPlace2 = vpz.PlaceAtmosDevice(vpMe, vpCell, 0) ?? "ok";
            }
            Check(vpCell.x >= 0 && vpPlace == "ok" && vpJoined && vpPushes && vpGate && vpNoBack && vpPlace2 != "ok",
                  "RPD devices: a volumetric pump placed at " + vpCell.x + "," + vpCell.y + " (" + vpPlace + "), its pipes joined " + vpJoined + "; pushes against pressure " + vpPushes + "; passive gate to 101 kPa " + vpGate + ", no backflow " + vpNoBack + "; a second device on the same tile: " + vpPlace2 + " ::" + vpTrace);
        }
        // water vapour (reactions.dm water_vapor): it settles on a cool floor, wets and washes it, and leaves the air
        {
            StationSim wvz = new StationSim(file, cat, 6565);
            CrewMember wvMe = wvz.AddMember(new CharacterProfile { name = "Пар" }, engineer, true);
            wvz.Threats = false;
            for (int wvT = 0; wvT < 10; wvT++) wvz.Tick(0.1f);
            Int2 wvCell = wvMe.Cell;
            int wvI = wvz.Map.Index(wvCell.x, wvCell.y);
            wvz.AddMess(wvCell, "blood");
            wvz.Atmos.H2O[wvI] = 3f;
            wvz.Atmos.Temp[wvI] = AtmosGrid.T20C;
            for (int wvT = 0; wvT < 12; wvT++) wvz.Tick(0.1f);
            bool wvWet = wvz.WetAt(wvCell);
            bool wvClean = !wvz.Messes.Exists(m => m.Cell == wvCell && m.Sprite == "blood");
            float wvLeft = 0f;
            for (int wvK = -1; wvK <= 1; wvK++) for (int wvL = -1; wvL <= 1; wvL++) if (wvz.Map.InBounds(wvCell.x + wvK, wvCell.y + wvL)) wvLeft += wvz.Atmos.H2O[wvz.Map.Index(wvCell.x + wvK, wvCell.y + wvL)];
            Check(wvWet && wvClean && wvLeft < 2.9f,
                  "water vapour: 3 mol at 20 °C wet the floor " + wvWet + ", washed the blood " + wvClean + ", vapour left around " + wvLeft.ToString("0.00") + " mol");
        }
        // paper planes (paperplane.dm): fold, throw into the eye (the syndicate fold always hits), unfold with the text kept
        {
            StationSim ppz = new StationSim(file, cat, 6666);
            CrewMember ppMe = ppz.AddMember(new CharacterProfile { name = "Пилот" }, engineer, true);
            ppz.GenerateCrew(3);
            ppz.Threats = false;
            for (int ppT = 0; ppT < 10; ppT++) ppz.Tick(0.1f);
            ItemEntity ppPaper = ppz.SpawnItem("/obj/item/paper", ppMe.Position);
            ppz.Give(ppMe, ppPaper);
            ppPaper.Text = "привет";
            bool ppOpen;
            string ppFold = ppz.AltClickItem(ppMe, ppPaper, out ppOpen);
            ItemEntity ppPlane = ppMe.HeldItem;
            bool ppFolded = ppPlane != null && StationSim.IsPaperPlane(ppPlane.Def) && StationSim.PlanePaper(ppPlane) == ppPaper;
            // the syndicate fold: a target four tiles ahead, open eyes
            CrewMember ppTgt = ppz.Crew.Find(o => !o.IsPlayer && !o.IsSilicon && !o.Dead);
            bool ppHitEye = false;
            if (ppTgt != null && ppFolded)
            {
                ppTgt.Worn.Remove("eyes"); ppTgt.Worn.Remove("head"); ppTgt.Worn.Remove("mask");
                Vector2 ppDir = Vector2.right;
                foreach (Vector2 ppD in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                {
                    bool ppClear = true;
                    for (int ppS = 1; ppS <= 3; ppS++) { Vector2 ppQ = ppMe.Position + ppD * ppS; if (ppz.Map.IsSolid((int)ppQ.x, (int)ppQ.y) || ppz.Map.DoorAt((int)ppQ.x, (int)ppQ.y) != null) ppClear = false; }
                    if (ppClear) { ppDir = ppD; break; }
                }
                ppz.Teleport(ppTgt, ppMe.Position + ppDir * 3f);
                ppz.Rejuvenate(ppTgt);
                ItemEntity ppSyn = ppz.SpawnItem("/obj/item/paperplane/syndicate", ppMe.Position);
                ppz.Give(ppMe, ppSyn);
                ppMe.ActiveHand = ppMe.Hands[0] == ppSyn ? 0 : 1;
                ppz.Throw(ppMe, ppTgt.Position);
                ppHitEye = ppTgt.Blurry > 10f && ppTgt.Organ[StationSim.Eyes] >= 6f && ppTgt.Stun > 3f;
                ppMe.ActiveHand = ppMe.Hands[0] == ppPlane ? 0 : 1;
            }
            bool ppZ;
            string ppUnfold = ppz.UseInHand(ppMe, ppPlane, out ppZ);
            bool ppBack = ppMe.Hands[0] == ppPaper || ppMe.Hands[1] == ppPaper;
            Check(ppFolded && ppHitEye && ppBack && ppPaper.Text == "привет" && !ppz.Items.Contains(ppPlane),
                  "paper planes: folded " + ppFolded + " (" + ppFold + "), the syndicate plane in the eye " + ppHitEye + " (blur " + (ppTgt != null ? ppTgt.Blurry.ToString("0") : "-") + " s, eyes " + (ppTgt != null ? ppTgt.Organ[StationSim.Eyes].ToString("0") : "-") + "), unfolded with its text " + ppBack + " (" + ppUnfold + ")");
        }
        // carbon paper and the paper cutter (carbonpaper.dm, paper_cutter.dm)
        {
            StationSim pcz = new StationSim(file, cat, 6767);
            CrewMember pcMe = pcz.AddMember(new CharacterProfile { name = "Клерк" }, engineer, true);
            pcz.Threats = false;
            for (int pcT = 0; pcT < 10; pcT++) pcz.Tick(0.1f);
            foreach (ItemEntity pcH in new[] { pcMe.Hands[0], pcMe.Hands[1] }) if (pcH != null) pcz.Destroy(pcH);
            ItemEntity pcCarbon = pcz.SpawnItem("/obj/item/paper/carbon", pcMe.Position);
            pcz.Give(pcMe, pcCarbon);
            pcCarbon.Text = "<color=#2050ff>приказ</color>";
            bool pcOpen;
            string pcPlane = pcz.AltClickItem(pcMe, pcCarbon, out pcOpen);
            string pcTear = pcz.TearCarbonCopy(pcMe, pcCarbon);
            ItemEntity pcCopy = pcMe.Hands[0] == pcCarbon ? pcMe.Hands[1] : pcMe.Hands[0];
            string pcAgain = pcz.TearCarbonCopy(pcMe, pcCarbon);
            bool pcCopyOk = pcCopy != null && StationSim.IsCarbonPaper(pcCopy.Def) && pcCopy.Text == "приказ" && StationSim.ItemName(pcCopy).StartsWith("Копия") && pcCopy.Mode == 2;
            // the cutter: the copy goes in, gets cut into two slips; the blade unscrewed and taken out
            pcz.Destroy(pcCarbon);
            ItemEntity pcCut = pcz.SpawnItem("/obj/item/papercutter", pcMe.Position);
            pcz.Give(pcMe, pcCut);
            string pcIn = pcz.UsePaperCutter(pcMe, pcCut, pcCopy);
            int pcSlips0 = pcz.Items.FindAll(i => i.Def.type == "/obj/item/paper/paperslip").Count;
            string pcCutR = pcz.UsePaperCutter(pcMe, pcCut, null);
            int pcSlips = pcz.Items.FindAll(i => i.Def.type == "/obj/item/paper/paperslip").Count - pcSlips0;
            ItemEntity pcScrew = pcz.SpawnItem("/obj/item/screwdriver", pcMe.Position);
            string pcLoose = pcz.UsePaperCutter(pcMe, pcCut, pcScrew);
            pcz.Destroy(pcScrew);
            string pcOut = pcz.UsePaperCutter(pcMe, pcCut, null);
            bool pcBlade = pcz.Items.Exists(i => StationSim.IsCutterBlade(i.Def) && i.Holder == pcMe);
            string pcNoBlade = pcz.UsePaperCutter(pcMe, pcCut, null);
            Check(pcPlane.Contains("копию") && pcTear != null && pcCopyOk && pcAgain.Contains("больше") && pcSlips == 2 && !pcz.Items.Contains(pcCopy) && pcBlade && pcNoBlade.Contains("Лезвия нет"),
                  "carbon paper: plane refused (" + pcPlane + "), copy " + pcCopyOk + " «" + (pcCopy != null ? StationSim.ItemName(pcCopy) + ": " + pcCopy.Text : "-") + "», again: " + pcAgain + "; cutter: " + pcIn + " / " + pcCutR + " → " + pcSlips + " slips; " + pcLoose + " / " + pcOut + " (blade in hand " + pcBlade + "), then: " + pcNoBlade);
        }
        // the ore box (satchel_ore_boxdm.dm): ore and a satchel's ore in, out onto the floor, pried apart into planks
        {
            StationSim obz = new StationSim(file, cat, 6868);
            CrewMember obMe = obz.AddMember(new CharacterProfile { name = "Шахтёр" }, engineer, true);
            obz.Threats = false;
            for (int obT = 0; obT < 10; obT++) obz.Tick(0.1f);
            int obBox = -1;
            for (int obK = 0; obK < obz.Map.File.objects.Length && obBox < 0; obK++) if (obz.IsOreBox(obK)) obBox = obK;
            string obIn1 = "-", obIn2 = "-", obPry = "-";
            int obAfterIn = 0, obDumped = 0, obPlanks = 0;
            bool obGone = false;
            if (obBox >= 0)
            {
                StationObject obO = obz.Map.File.objects[obBox];
                Vector2 obAt = new Vector2(obO.x + 0.5f, obO.y + 0.5f);
                ItemEntity obIron = obz.SpawnItem("/obj/item/stack/ore/iron", obAt);
                obIron.Amount = 12;
                obz.Give(obMe, obIron);
                obIn1 = obz.OreBoxInsert(obMe, obBox, obIron);
                ItemEntity obBag = obz.SpawnItem("/obj/item/storage/bag/ore", obAt);
                ItemEntity obSand = obz.SpawnItem("/obj/item/stack/ore/glass", obAt);
                obSand.Amount = 7;
                obz.Give(obMe, obBag);
                obz.RemoveFromCellForTest(obSand);
                obSand.InItem = obBag; obBag.Contents.Add(obSand);
                obIn2 = obz.OreBoxInsert(obMe, obBox, obBag);
                obAfterIn = obz.OreBoxCount(obBox);
                int obIron0 = obz.Items.FindAll(i => i.Def.type == "/obj/item/stack/ore/iron" && i.Holder == null).Count;
                obDumped = obz.OreBoxDump(obBox);
                // a second fill, then the crowbar: the ore out and four planks
                ItemEntity obIron2 = obz.SpawnItem("/obj/item/stack/ore/iron", obAt);
                obIron2.Amount = 3;
                obz.Give(obMe, obIron2);
                obz.OreBoxInsert(obMe, obBox, obIron2);
                int obWood0 = 0;
                foreach (ItemEntity i in obz.Items) if (i.Def.type == "/obj/item/stack/sheet/mineral/wood") obWood0 += i.Amount;
                obPry = obz.PryOreBox(obMe, obBox);
                foreach (ItemEntity i in obz.Items) if (i.Def.type == "/obj/item/stack/sheet/mineral/wood") obPlanks += i.Amount;
                obPlanks -= obWood0;
                obGone = !obz.IsOreBox(obBox);
            }
            Check(obBox >= 0 && obAfterIn == 19 && obDumped == 19 && obPlanks == 4 && obGone,
                  "ore box: " + obIn1 + " / " + obIn2 + " → " + obAfterIn + " ore inside, " + obDumped + " out onto the floor; " + obPry + " (" + obPlanks + " planks, gone " + obGone + ")");
        }
        // gibtonite (minerals.dm /turf/closed/mineral/gibtonite): struck it counts down, a scanner defuses it, then it digs out
        {
            StationSim gbz = new StationSim(file, cat, 6969);
            CrewMember gbMe = gbz.AddMember(new CharacterProfile { name = "Сапёр" }, engineer, true);
            gbz.Threats = false;
            for (int gbT = 0; gbT < 10; gbT++) gbz.Tick(0.1f);
            List<int> gbCells = new List<int>(gbz.Gibtonite.Keys);
            string gbHit = "-", gbDefuse = "-", gbOut = "-";
            bool gbStays = false, gbQual = false, gbBoom = false;
            int gbQuality = 0;
            if (gbCells.Count >= 2)
            {
                Int2 gbA = gbz.Map.FromIndex(gbCells[0]), gbB = gbz.Map.FromIndex(gbCells[1]);
                gbz.Rejuvenate(gbMe);
                gbHit = gbz.Dig(gbMe, gbA);
                gbStays = gbz.IsMineralRock(gbA) && gbz.GibtoniteAt(gbA) != null && gbz.GibtoniteAt(gbA).Stage == StationSim.GibStage.Active;
                for (int gbT = 0; gbT < 15; gbT++) gbz.Tick(0.1f);   // 1.5 s: three reactions gone
                ItemEntity gbScan = gbz.SpawnItem("/obj/item/mining_scanner", gbMe.Position);
                gbDefuse = gbz.DefuseGibtonite(gbMe, gbA, gbScan);
                int gbLeft = gbz.GibtoniteAt(gbA) != null ? gbz.GibtoniteAt(gbA).DetTime : -1;
                for (int gbT = 0; gbT < 80; gbT++) gbz.Tick(0.1f);   // stable: no blast however long
                gbOut = gbz.Dig(gbMe, gbA);
                ItemEntity gbOre = gbz.Items.Find(i => i.Def.type == "/obj/item/gibtonite");
                gbQuality = gbOre != null ? gbOre.Mode : 0;
                gbQual = gbOre != null && !gbz.IsMineralRock(gbA) && gbQuality == (gbLeft <= 0 ? 3 : gbLeft <= 2 ? 2 : 1);
                // the second one struck and left alone: it blows within ten seconds
                gbz.Dig(gbMe, gbB);
                for (int gbT = 0; gbT < 60; gbT++) gbz.Tick(0.1f);
                gbBoom = gbz.GibtoniteAt(gbB) == null;
            }
            // the ore: struck with a pick it primes; a scanner stops it (low quality); primed again and left, it blows up,
            // and a second ore beside it catches the blast and starts its own countdown
            bool gbOreDefused = false, gbOreBoom = false, gbChain = false;
            ItemEntity gbO1 = gbz.Items.Find(i => i.Def.type == "/obj/item/gibtonite");
            if (gbO1 != null)
            {
                ItemEntity gbPick = gbz.SpawnItem("/obj/item/pickaxe", gbMe.Position);
                ItemEntity gbScan2 = gbz.SpawnItem("/obj/item/mining_scanner", gbMe.Position);
                gbz.StrikeGibtonite(gbMe, gbO1, gbPick);
                bool gbPrimed = gbz.GibtonitePrimed(gbO1);
                gbz.StrikeGibtonite(gbMe, gbO1, gbScan2);
                gbOreDefused = gbPrimed && !gbz.GibtonitePrimed(gbO1) && gbO1.Mode == 1;
                ItemEntity gbO2 = gbz.SpawnItem("/obj/item/gibtonite", gbO1.Pos + new Vector2(1f, 0f));
                gbO2.Mode = 1;
                gbz.StrikeGibtonite(gbMe, gbO1, gbPick);
                for (int gbT = 0; gbT < 105; gbT++) gbz.Tick(0.1f);
                gbOreBoom = !gbz.Items.Contains(gbO1);
                gbChain = gbz.GibtonitePrimed(gbO2) || !gbz.Items.Contains(gbO2);
            }
            // a remote charge: a signaler-igniter holder on the ore, then the signal on its frequency and code
            bool gbRemote = false;
            string gbAttach = "-";
            ItemEntity gbO3 = gbz.SpawnItem("/obj/item/gibtonite", gbMe.Position + new Vector2(6f, 0f));
            ItemEntity gbSig = gbz.SpawnItem("/obj/item/assembly/signaler", gbMe.Position), gbIgn = gbz.SpawnItem("/obj/item/assembly/igniter", gbMe.Position);
            if (gbO3 != null && gbSig != null && gbIgn != null)
            {
                gbO3.Mode = 1;
                foreach (ItemEntity gbH in new[] { gbMe.Hands[0], gbMe.Hands[1] }) if (gbH != null) gbz.Destroy(gbH);
                gbz.Give(gbMe, gbSig); gbz.Give(gbMe, gbIgn);
                gbSig.AsmUnsecured = true; gbIgn.AsmUnsecured = true;
                bool gbOpen;
                gbz.UseInHand(gbMe, gbSig, out gbOpen);   // two unsecured parts in the hands: the holder
                ItemEntity gbHolder = gbMe.Hands[0] != null && StationSim.IsAssemblyHolder(gbMe.Hands[0].Def) ? gbMe.Hands[0] : gbMe.Hands[1];
                gbAttach = gbHolder != null ? gbz.StrikeGibtonite(gbMe, gbO3, gbHolder) : "no holder";
                gbSig.SigFreq = 1457; gbSig.SigCode = 23;
                gbz.SendSignal(gbMe, 1457, 23);
                gbRemote = StationSim.GibtoniteDetonator(gbO3) != null && gbz.GibtonitePrimed(gbO3);
            }
            Check(gbRemote, "gibtonite remote charge: " + gbAttach + "; primed by the signal " + gbRemote);
            Check(gbO1 != null && gbOreDefused && gbOreBoom && gbChain, "gibtonite ore: primed by a pick and defused by a scanner (low quality) " + gbOreDefused + ", primed again it blew up in 10 s " + gbOreBoom + ", the ore beside it caught the blast " + gbChain);
            Check(gbCells.Count >= 2 && gbStays && gbDefuse.Contains("остановлена") && gbQual && gbBoom,
                  "gibtonite: " + gbCells.Count + " deposits rolled; struck: " + gbHit + " (rock stays, active " + gbStays + "); " + gbDefuse + "; dug out: " + gbOut + " (quality " + gbQuality + ", ok " + gbQual + "); the other one blew up " + gbBoom);
        }
        // character setup in play: a prosthesis (no bleeding, 20 to break, medicine does not mend it, a welder does, EMP),
        // no name, the speaker's own verb and death emote, speech effects on chat lines, the chat design code
        {
            StationSim psz = new StationSim(file, cat, 7171);
            CharacterProfile psProf = new CharacterProfile { name = "Киборгов", sayVerb = "шипит", deathEmote = "искрит и затихает." };
            psProf.limbs[1] = "Bishop";   // the right arm (zone 3)
            CrewMember psMe = psz.AddMember(psProf, engineer, true);
            CrewMember psBot = psz.AddMember(new CharacterProfile { name = "Безымянный Бот", noName = true }, engineer, false);
            psz.Threats = false;
            for (int psT = 0; psT < 10; psT++) psz.Tick(0.1f);
            psz.Wound(psMe, "r_arm", 2f);
            psz.Wound(psMe, "l_arm", 2f);
            bool psNoBleed = psMe.Bleed[3] == 0f && psMe.Bleed[2] > 0f;
            for (int psZ = 0; psZ < 6; psZ++) psMe.Bleed[psZ] = 0f;
            psMe.Limb[3] += 25f; psMe.Brute += 25f;
            for (int psT = 0; psT < 3; psT++) psz.Tick(0.1f);
            bool psArmDown = !StationSim.HasArm(psMe, 0);
            psMe.Heal(100f);
            for (int psT = 0; psT < 5; psT++) psz.Tick(0.1f);
            bool psMedsNo = psMe.Limb[3] >= 20f && psMe.Brute >= 20f;
            ItemEntity psWeld = psz.SpawnItem("/obj/item/weldingtool", psMe.Position);
            string psFix = "-";
            if (psWeld != null) { psWeld.On = true; psFix = psz.RepairProsthesis(psMe, psMe, psWeld); psz.RepairProsthesis(psMe, psMe, psWeld); }
            for (int psT = 0; psT < 3; psT++) psz.Tick(0.1f);
            bool psFixed = psMe.Limb[3] < 20f && StationSim.HasArm(psMe, 0);
            float psLimb0 = psMe.Limb[3];
            psz.Emp(psMe.Position, 3f);
            bool psEmp = psMe.Limb[3] > psLimb0 + 1f && psMe.Knockdown > 0f;
            psMe.Knockdown = 0f;
            psBot.Worn.Remove("id");
            string psName = psz.VisibleName(psBot);
            psMe.Alcohol = 50f;
            psz.Say(psMe, "Всё под контролем");
            ChatMessage psLine = psz.Radio.Log.FindLast(m => m.SpeakerId == psMe.Id && m.Local);
            bool psSay = psLine != null && psLine.Verb == "шипит" && psLine.Effect == "drunk";
            bool psDeath = psz.DeathEmote(psMe).Contains("искрит");
            ChatPrefs psCp = new ChatPrefs { style = 6, fontSize = 15, highlight = "моё" };
            string psCode = psCp.ExportCode();
            ChatPrefs psCq = new ChatPrefs();
            bool psCodeOk = psCq.ImportCode(psCode) && psCq.style == 6 && psCq.fontSize == 15 && psCq.highlight == "" && !psCq.ImportCode("ерунда");
            Check(psNoBleed && psArmDown && psMedsNo && psFixed && psEmp,
                  "prosthesis: no bleeding " + psNoBleed + ", arm down at 25 " + psArmDown + ", medicine does not mend it " + psMedsNo + "; " + psFix + " → working " + psFixed + "; EMP burns and floors " + psEmp);
            Check(psName == "Неизвестный" && psSay && psDeath && psCodeOk,
                  "character setup: no-name bot seen as " + psName + "; own verb and drunk line " + psSay + " (" + (psLine != null ? psLine.Verb + "/" + psLine.Effect : "none") + "); death emote " + psDeath + "; chat design code round trip " + psCodeOk);
        }
        // chaos: an explosion as a wave that walls soak up, windows blown out, people set alight, fire spreading, rolling
        {
            StationSim.InstantBlasts = false;
            StationSim chz = new StationSim(file, cat, 7373);
            CrewMember chMe = chz.AddMember(new CharacterProfile { name = "Сапёр Хаоса" }, engineer, true);
            chz.Threats = false;
            chz.CrewAiDisabled = true;
            for (int chT = 0; chT < 5; chT++) chz.Tick(0.1f);
            // a spot with open floor 3 tiles east and a wall-shielded spot: put two dummies there
            CrewMember chOpen = chz.AddMember(new CharacterProfile { name = "Открытый" }, engineer, false);
            CrewMember chShield = chz.AddMember(new CharacterProfile { name = "За стеной" }, engineer, false);
            Vector2 chAt = Vector2.zero; Vector2 chO = Vector2.zero, chS = Vector2.zero, chHome = chMe.Position;
            bool chFound = false;
            for (int chY = 20; chY < 200 && !chFound; chY += 3)
                for (int chX = 20; chX < 220 && !chFound; chX += 3)
                {
                    if ((new Vector2(chX, chY) - chHome).magnitude < 25f || !chz.OnStation(chX, chY) || chz.Map.IsSolid(chX, chY) || chz.Map.IsSolid(chX + 1, chY) || chz.Map.IsSolid(chX + 2, chY)) continue;
                    // a wall right west of the centre with open floor behind it
                    if (!chz.Map.IsSolid(chX - 1, chY) || chz.Map.IsSolid(chX - 2, chY) || chz.Map.DoorAt(chX - 1, chY) != null) continue;
                    chAt = new Vector2(chX + 0.5f, chY + 0.5f); chO = new Vector2(chX + 2.5f, chY + 0.5f); chS = new Vector2(chX - 1.5f, chY + 0.5f);
                    chFound = true;
                }
            chOpen.Position = chO; chShield.Position = chS;
            float chB0 = chOpen.Brute + chOpen.Burn, chS0 = chShield.Brute + chShield.Burn;
            chz.Explosion(chAt, 4, 0.6f, true, null);
            bool chWave = chz.BlastsRunning == 1;
            for (int chT = 0; chT < 20; chT++) chz.Tick(0.1f);
            float chOpenDmg = chOpen.Brute + chOpen.Burn - chB0, chShieldDmg = chShield.Brute + chShield.Burn - chS0;
            // burning: set alight, it hurts, it spreads to whoever touches, rolling puts it out
            CrewMember chTorch = chz.AddMember(new CharacterProfile { name = "Факел" }, engineer, false), chNext = chz.AddMember(new CharacterProfile { name = "Сосед" }, engineer, false);
            chTorch.Position = chHome; chNext.Position = chHome + new Vector2(0.3f, 0f); chMe.Position = chHome + new Vector2(0f, 3f);
            float chBurn0 = chTorch.Burn;
            chz.Ignite(chTorch, 10f);
            bool chSpread = false;
            for (int chT = 0; chT < 60 && !chSpread; chT++) { chz.Tick(0.1f); chSpread = chNext.OnFire; }
            bool chHurts = chTorch.Burn > chBurn0 + 1f;
            chTorch.Resting = true;
            for (int chT = 0; chT < 120 && chTorch.OnFire; chT++) { chTorch.Resting = true; chz.Tick(0.1f); }
            bool chRolled = !chTorch.OnFire;
            Check(chFound && chWave && chOpenDmg > 5f && chShieldDmg < chOpenDmg * 0.5f && chHurts && chSpread && chRolled,
                  "chaos: blast as a wave " + chWave + ", 2 tiles off in the open took " + chOpenDmg.ToString("0") + ", behind a wall " + chShieldDmg.ToString("0")
                  + "; set alight it burns " + chHurts + ", spreads to the one beside " + chSpread + ", rolling puts it out " + chRolled);
            StationSim.InstantBlasts = true;
        }
        RunDepartmentChecks(file, cat);
        RunNewMechanics(file, cat, engineer);   // bosses, tendrils, bioware, home fixtures (also run alone by RunQuick)
        // coins (ores_coins.dm): flips land on both sides, a string stops the flip, wirecutters give the cable back
        {
            StationSim cnz = new StationSim(file, cat, 7070);
            CrewMember cnMe = cnz.AddMember(new CharacterProfile { name = "Монетка" }, engineer, true);
            cnz.Threats = false;
            for (int cnT = 0; cnT < 10; cnT++) cnz.Tick(0.1f);
            ItemEntity cnCoin = cnz.SpawnItem("/obj/item/coin/gold", cnMe.Position);
            int cnHeads = 0, cnTails = 0, cnFlips = 0;
            for (int cnK = 0; cnK < 30; cnK++)
            {
                string cnR = cnz.FlipCoin(cnMe, cnCoin);
                if (cnR != null) { cnFlips++; if (StationSim.CoinTails(cnCoin)) cnTails++; else cnHeads++; }
                string cnTooSoon = cnz.FlipCoin(cnMe, cnCoin);   // within the cooldown: nothing
                if (cnTooSoon != null) cnFlips += 100;
                for (int cnT = 0; cnT < 16; cnT++) cnz.Tick(0.1f);
            }
            ItemEntity cnCable = cnz.SpawnItem("/obj/item/stack/cable_coil", cnMe.Position);
            cnCable.Amount = 5;
            string cnTie = cnz.CoinTool(cnMe, cnCoin, cnCable);
            string cnNoFlip = cnz.FlipCoin(cnMe, cnCoin);
            ItemEntity cnCut = cnz.SpawnItem("/obj/item/wirecutters", cnMe.Position);
            string cnOff = cnz.CoinTool(cnMe, cnCoin, cnCut);
            Check(cnFlips == 30 && cnHeads > 3 && cnTails > 3 && cnCable.Amount == 4 && cnNoFlip.Contains("нитк") && cnOff != null && !StationSim.CoinOnString(cnCoin),
                  "coins: " + cnFlips + " flips (" + cnHeads + " heads, " + cnTails + " tails, none within the cooldown); " + cnTie + " / " + cnNoFlip + " / " + cnOff);
        }
        // the shift's own planet and space: Lavaland and the xenoarch cave rolled anew, derelicts in the space sectors,
        // ThunderHome sealed off from space, a ladder with two ways asks which
        {
            StationSim.SkipTerrain = false;
            StationSim tgA = new StationSim(file, cat, 7171), tgB = new StationSim(file, cat, 7272);
            StationSector tgLav = tgA.LevelOfKind("lavaland");
            int tgDiff = 0, tgRegion = 0;
            for (int tgY = tgLav.y; tgY < tgLav.y + tgLav.h; tgY++)
                for (int tgX = tgLav.x; tgX < tgLav.x + tgLav.w; tgX++)
                {
                    int tgI = tgA.Map.Index(tgX, tgY);
                    if (tgA.Map.File.turfKind[tgI] != tgB.Map.File.turfKind[tgI] || tgA.IsLava(new Int2(tgX, tgY)) != tgB.IsLava(new Int2(tgX, tgY))) tgDiff++;
                    tgRegion++;
                }
            int tgCutA = tgA.TerrainCutOff("lavaland"), tgCutB = tgB.TerrainCutOff("lavaland"), tgCutX = tgA.TerrainCutOff("xenoarch");
            // the shared map data is untouched by a shift's generation: a third shift with A's seed rolls the same planet
            StationSim tgA2 = new StationSim(file, cat, 7171);
            int tgSame = 0;
            for (int tgI = 0; tgI < tgA.Map.File.turfKind.Length; tgI++) if (tgA.Map.File.turfKind[tgI] != tgA2.Map.File.turfKind[tgI]) tgSame++;
            // derelicts: only in space sectors, over a few shifts at least one
            int tgDerelicts = 0, tgBadPlace = 0;
            string tgNames = "";
            foreach (int tgSeed in new[] { 7171, 7272, 7373, 7474 })
            {
                StationSim tgS = tgSeed == 7171 ? tgA : tgSeed == 7272 ? tgB : new StationSim(file, cat, tgSeed);
                foreach (KeyValuePair<StationSector, string> kv in tgS.SectorDerelict)
                {
                    tgDerelicts++;
                    if (kv.Key.kind != "space") tgBadPlace++;
                    if (tgNames.Length < 120) tgNames += kv.Value + "; ";
                }
            }
            // ThunderHome: walled off from the space round it
            StationRect tgTh = tgA.Map.File.thunderhome;
            int tgOpen = 0;
            if (tgTh != null && tgTh.w > 0)
                for (int tgY = tgTh.y - 1; tgY < tgTh.y + tgTh.h + 1; tgY++)
                    for (int tgX = tgTh.x - 1; tgX < tgTh.x + tgTh.w + 1; tgX++)
                        if ((tgX == tgTh.x - 1 || tgX == tgTh.x + tgTh.w || tgY == tgTh.y - 1 || tgY == tgTh.y + tgTh.h) && !tgA.Map.IsSolid(tgX, tgY)) tgOpen++;
            // the xenoarch ladder: two ways up from the cave
            int tgWays = 0;
            string tgWayNames = "";
            foreach (StationLadder tgL in tgA.Map.File.ladders)
            {
                List<StationSim.LadderWay> tgW = tgA.LadderWays(new Int2(tgL.bx, tgL.by));
                if (tgW.Count > tgWays) { tgWays = tgW.Count; tgWayNames = ""; foreach (StationSim.LadderWay w in tgW) tgWayNames += w.Label + "; "; }
            }
            // up to four sealed ruins (BM keeps some shut: miners dig and break in)
            Check(tgA.GeneratedCaveTiles > 2000 && tgA.GeneratedLavaTiles > 50 && tgDiff > tgRegion / 10 && tgCutA <= 4 && tgCutB <= 4 && tgCutX == 0 && tgSame == 0
                  && tgDerelicts >= 1 && tgBadPlace == 0 && tgOpen == 0 && tgWays >= 2,
                  "generated terrain: " + tgA.GeneratedCaveTiles + " tiles rolled (" + tgA.GeneratedLavaTiles + " lava, " + tgA.GeneratedJoins + " paths cut through), two seeds differ on " + tgDiff + "/" + tgRegion
                  + " Lavaland tiles, cut-off key places " + tgCutA + "/" + tgCutB + " (xenoarch " + tgCutX + "), same seed same planet (" + tgSame + " differences); derelicts over 4 shifts " + tgDerelicts
                  + " (outside space sectors " + tgBadPlace + "): " + tgNames + "ThunderHome open to space " + tgOpen + "; ladder ways " + tgWays + ": " + tgWayNames);
            // the whole of Lavaland: its own band, beasts over the caves, the two ash walker tribes
            int tgWalkers = 0;
            foreach (Creature tgC in tgA.Creatures) if (!tgC.Dead && tgC.Type == StationSim.AshWalkerType) tgWalkers++;
            StationSector tgXeno = tgA.LevelOfKind("xenoarch");
            bool tgBands = tgXeno != null && (tgXeno.y + tgXeno.h <= tgLav.y || tgLav.y + tgLav.h <= tgXeno.y);
            Check(tgLav.w >= 250 && tgLav.h >= 250 && tgBands && tgA.LavalandBeasts >= 25 && tgA.AshNests.Count == 2 && tgWalkers == 6,
                  "Lavaland whole: " + tgLav.w + "x" + tgLav.h + ", own band apart from the xenoarch cave " + tgBands + ", beasts over the caves " + tgA.LavalandBeasts
                  + ", ash walker nests " + tgA.AshNests.Count + " with " + tgWalkers + " walkers");
            StationSim.SkipTerrain = true;
        }
        // form fields on paper (paper.dm add_field_input): [____] filled one by one, %sign and %job
        {
            StationSim pfz = new StationSim(file, cat, 7575);
            CrewMember pfMe = pfz.AddMember(new CharacterProfile { name = "Секретарь Бланков" }, engineer, true);
            pfz.Threats = false;
            for (int pfT = 0; pfT < 10; pfT++) pfz.Tick(0.1f);
            ItemEntity pfPaper = pfz.SpawnItem("/obj/item/paper", pfMe.Position), pfPen = pfz.SpawnItem("/obj/item/pen", pfMe.Position);
            pfPaper.Text = "Имя: [__________]\nДолжность: [__________]\nПодпись: [__________]";
            int pfFields0 = StationSim.PaperFieldCount(pfPaper);
            string pf1 = pfz.FillPaperField(pfMe, pfPaper, pfPen, 0, "Иван");
            string pf2 = pfz.FillPaperField(pfMe, pfPaper, pfPen, 0, "%job");   // the filled one is gone: the next blank is field 0 now
            int pfLeft = StationSim.PaperFieldCount(pfPaper);
            string pf3 = pfz.FillPaperField(pfMe, pfPaper, pfPen, 0, "%sign");
            string pfText = StationSim.PaperText(pfPaper);
            string pfLong = pfz.FillPaperField(pfMe, pfPaper, pfPen, 0, "x");   // nothing left to fill
            bool pfJob = pfText.Contains("Должность: <color") && !pfText.Contains("Должность: [");
            Check(pfFields0 == 3 && pfText.Contains("Иван") && pfJob && pfText.Contains("<i>Секретарь Бланков</i>") && StationSim.PaperFieldCount(pfPaper) == 0 && pfLeft == 1 && pfLong.Contains("нет такого"),
                  "paper fields: " + pfFields0 + " blanks; " + pf1 + " / " + pf2 + " (" + pfLeft + " left) / " + pf3 + "; text: " + pfText.Replace("\n", " | ") + "; then: " + pfLong);
        }
        // satellite control (shield.dm sat_control): its board is buildable into a console frame
        Check(ConstructionDB.Board("/obj/item/circuitboard/computer/sat_control") != null && ConstructionDB.Board("/obj/item/circuitboard/computer/sat_control").frame == "computer",
              "satellite control: the board from cargo builds into a console frame");
        // camera (camera.dm) and price tagger, on a fresh station (the grenades above may have hurt the tester)
        sf = new StationSim(file, cat, 6161);
        p = sf.AddMember(new CharacterProfile { name = "Фотограф" }, engineer, true);
        sf.Threats = false;
        ItemEntity cam = sf.SpawnItem("/obj/item/camera", p.Position);
        CrewMember model = sf.AddMember(new CharacterProfile { name = "Фотомодель" }, engineer, false);
        bool shot = false, cooldown = false, tagged = false;
        if (cam != null && model != null)
        {
            p.Hands[0] = null; p.Hands[1] = null; p.ActiveHand = 0;
            sf.PickUpActive(p, cam);
            model.Position = p.Position;
            int items0 = sf.Items.Count;
            string r1 = sf.TakePhoto(p, model.Position);
            ItemEntity photo = p.Hands[1];
            shot = r1 != null && r1.Contains("9") && photo != null && StationSim.IsPhoto(photo.Def) && photo.Text.Contains("Фотомодель");
            cooldown = sf.TakePhoto(p, model.Position) == "Вспышка ещё заряжается.";
            ItemEntity tagger = sf.SpawnItem("/obj/item/price_tagger", p.Position), goods = sf.SpawnItem("/obj/item/pen", p.Position);
            if (tagger != null && goods != null) { sf.SetTaggerPrice(tagger, 25); sf.TagPrice(p, tagger, goods); tagged = goods.Price == 25 && sf.DescribeItem(goods).Contains("25 кр"); }
        }
        Check(shot && cooldown && tagged, "camera: photo of the model comes out with her name, 9 shots left " + shot + ", 6.4 s cooldown " + cooldown + "; price tagger sticks 25 cr " + tagged);
        Check(arcs.Count > 0 && fought && enemyMoved && won && prized, "battle arcade: " + arcs.Count + " cabinets, fight " + fought + ", enemy answers after 1 s " + enemyMoved + ", win pays gold " + won + ", prize dropped " + prized);
        // reagent dispensers (chem_dispenser.dm): each type pours its own list; the recipe book pours a drink and a medicine by batches
        {
            Machine dbkSoda = new Machine { Type = "/obj/machinery/chem_dispenser/drinks" }, dbkBooze = new Machine { Type = "/obj/machinery/chem_dispenser/drinks/beer" };
            Machine dbkChem = new Machine { Type = "/obj/machinery/chem_dispenser" };
            List<string> dbkSodaPours = DispenserBook.Pours(dbkSoda), dbkBoozePours = DispenserBook.Pours(dbkBooze), dbkChemPours = DispenserBook.Pours(dbkChem);
            bool dbkLists = dbkSodaPours.Contains("/datum/reagent/consumable/space_cola") && !dbkSodaPours.Contains("/datum/reagent/mercury")
                            && dbkBoozePours.Contains("/datum/reagent/consumable/ethanol/vodka") && dbkChemPours.Contains("/datum/reagent/mercury");
            List<DispenserRecipe> dbkChemBook = DispenserBook.For(dbkChemPours), dbkBoozeBook = DispenserBook.For(dbkBoozePours);
            DispenserRecipe dbkBica = dbkChemBook.Find(x => x.Result.EndsWith("/bicaridine"));
            ReagentHolder dbkBeaker = new ReagentHolder(100f);
            float dbkMade = 0f;
            if (dbkBica != null) { DispenserBook.Dispense(dbkBica, dbkBeaker, DispenserBook.MaxBatches(dbkBica, dbkBeaker)); dbkMade = dbkBeaker.Amount(dbkBica.Result); }
            DispenserRecipe dbkDrink = dbkBoozeBook.Find(x => x.Depth == 0 && x.HeatTo <= 0f && x.CoolTo <= 0f && !x.Dangerous);
            ReagentHolder dbkGlass = new ReagentHolder(50f);
            float dbkDrunk = 0f;
            if (dbkDrink != null) { DispenserBook.Dispense(dbkDrink, dbkGlass, 1); dbkDrunk = dbkGlass.Amount(dbkDrink.Result); }
            Check(dbkLists && dbkBica != null && dbkMade > 1f && dbkDrink != null && dbkDrunk > 0f,
                  "reagent dispensers: soda/booze/chem lists " + dbkLists + " (" + dbkSodaPours.Count + "/" + dbkBoozePours.Count + "/" + dbkChemPours.Count + "), chem book " + dbkChemBook.Count
                  + ", bicaridine x" + (dbkBica != null ? DispenserBook.MaxBatches(dbkBica, new ReagentHolder(100f)) : 0) + " made " + dbkMade.ToString("0.#") + " u"
                  + ", booze book " + dbkBoozeBook.Count + ", " + (dbkDrink != null ? Chem.Get(dbkDrink.Result).name : "-") + " " + dbkDrunk.ToString("0.#") + " u");
        }
        // emitters and reflectors (emitter.dm, reflector.dm): beams reach the crystal through the mirrors, a turned mirror sends them away, a beam burns
        {
            StationSim emtz = new StationSim(file, cat, 7171);
            CrewMember emtMe = emtz.AddMember(new CharacterProfile { name = "Инженер Луч" }, engineer, true);
            emtz.Threats = false;
            emtz.SetEmitters(true, emtMe);
            float emtPow0 = emtz.SmPower;
            for (int emtT = 0; emtT < 160; emtT++) emtz.Tick(0.1f);
            int emtShots = emtz.EmitterShots, emtOnSm = emtz.RecentSmEmitters();
            bool emtPowered = emtz.SmPower > emtPow0;
            Machine emtSm = emtz.Supermatter;
            List<Machine> emtList = emtz.MachinesOf("emitter").FindAll(emtX => emtX.Type.Contains("anchored"));
            Machine emtE = emtList.Count > 0 ? emtList[0] : null;
            BeamTrace emtHit = emtE != null ? emtz.FireEmitter(emtE) : null;
            Vector2 emtSmAt = emtSm != null ? new Vector2(emtSm.X + 0.5f, emtSm.Y + 0.5f) : Vector2.zero;
            bool emtReaches = emtHit != null && emtSm != null && emtHit.Points[emtHit.Points.Count - 1] == emtSmAt;
            // turn the first mirror on its way: the beam no longer reaches the crystal
            Reflector emtMirror = null;
            if (emtHit != null) foreach (Vector2 emtP in emtHit.Points) { emtMirror = emtz.ReflectorAt(Mathf.FloorToInt(emtP.x), Mathf.FloorToInt(emtP.y)); if (emtMirror != null) break; }
            bool emtTurned = false;
            if (emtMirror != null)
            {
                emtz.RotateReflector(emtMirror, false);
                BeamTrace emtAway = emtz.FireEmitter(emtE);
                emtTurned = emtAway.Points[emtAway.Points.Count - 1] != emtSmAt;
                emtz.RotateReflector(emtMirror, true);
            }
            // someone stands in the beam
            bool emtBurnt = false;
            if (emtHit != null && emtHit.Points.Count > 2)
            {
                emtMe.Position = emtHit.Points[0] + (emtHit.Points[1] - emtHit.Points[0]).normalized;
                float emtBurn0 = emtMe.Burn;
                emtz.FireEmitter(emtE);
                emtBurnt = emtMe.Burn > emtBurn0 + 10f;
            }
            Check(emtShots > 0 && emtOnSm > 0 && emtPowered && emtReaches && emtMirror != null && emtTurned && emtBurnt,
                  "emitters: " + emtShots + " shots in 16 s, " + emtOnSm + " reaching the crystal, power " + emtPow0.ToString("0") + " -> " + emtz.SmPower.ToString("0")
                  + ", beam ends on the crystal " + emtReaches + " (" + (emtHit != null ? emtHit.Points.Count : 0) + " points), " + emtz.Reflectors.Count + " reflectors, turned mirror sends it away " + emtTurned + ", burns a person " + emtBurnt);
        }
        // RPD device and its nodes (components_base.dm underlays): a filter set facing east, pipes laid to its three nodes join it in their colour
        {
            StationSim dvz = new StationSim(file, cat, 7272);
            CrewMember dvMe = dvz.AddMember(new CharacterProfile { name = "Атмосферщик Узлов" }, engineer, true);
            dvz.Threats = false;
            Int2 dvAt = new Int2(-1, -1);
            for (int dvY = dvMe.Cell.y - 12; dvY <= dvMe.Cell.y + 12 && dvAt.x < 0; dvY++)
                for (int dvX = dvMe.Cell.x - 12; dvX <= dvMe.Cell.x + 12 && dvAt.x < 0; dvX++)
                {
                    bool dvFree = true;
                    for (int dvDy = -1; dvDy <= 1 && dvFree; dvDy++)
                        for (int dvDx = -1; dvDx <= 1 && dvFree; dvDx++)
                        {
                            Int2 dvC = new Int2(dvX + dvDx, dvY + dvDy);
                            dvFree = dvz.Map.InBounds(dvC.x, dvC.y) && dvz.Map.File.turfKind[dvz.Map.Index(dvC.x, dvC.y)] == StationFile.TurfFloor && !dvz.Map.IsSolid(dvC.x, dvC.y)
                                     && dvz.MachineAt(dvC) == null && dvz.Map.DoorAt(dvC.x, dvC.y) == null && (dvz.PipesAt(dvC) == null || dvz.PipesAt(dvC).Count == 0);
                        }
                    if (dvFree) dvAt = new Int2(dvX, dvY);
                }
            ItemEntity dvRpd = dvz.SpawnItem("/obj/item/pipe_dispenser", dvMe.Position);
            int dvFilter = System.Array.FindIndex(StationSim.RpdDevices, dvD => dvD.Cls == "filter");
            string dvPlaced = dvAt.x >= 0 ? dvz.PlaceAtmosDevice(dvMe, dvAt, dvFilter, 4) : "no spot";
            Machine dvM = dvAt.x >= 0 ? dvz.MachineAt(dvAt) : null;
            int dvOpen = dvM != null ? dvz.DeviceNodes(dvM).FindAll(dvN => !dvN.Joined).Count : -1;
            if (dvM != null)
                foreach (DeviceNode dvN in dvz.DeviceNodes(dvM))
                {
                    Int2 dvV = StationSim.DirVec(dvN.Dir);
                    dvz.LayPipe(dvMe, new Int2(dvAt.x + dvV.x, dvAt.y + dvV.y), 2, "green");
                }
            System.Collections.Generic.List<DeviceNode> dvNodes = dvM != null ? dvz.DeviceNodes(dvM) : new System.Collections.Generic.List<DeviceNode>();
            bool dvJoined = dvNodes.Count == 3 && dvNodes.TrueForAll(dvN => dvN.Joined && dvN.Pipe != null && dvN.Pipe.Color == "green");
            // the RPD window state: devices category, a direction, then lay pipes on layer 4 in orange
            bool dvRpdOk = false;
            if (dvRpd != null)
            {
                dvRpd.Mode = 0; dvRpd.SigCode = 4; dvRpd.Uses = System.Array.IndexOf(StationSim.RpdColors, "orange");
                Int2 dvPipeAt = new Int2(dvAt.x, dvAt.y + 1);   // inside the checked free 3 × 3, not a node of the filter
                dvMe.Position = new Vector2(dvPipeAt.x + 1.5f, dvPipeAt.y + 0.5f);
                string dvLaid = dvz.RapidDo(dvMe, dvPipeAt, dvRpd);
                System.Collections.Generic.List<PipeSeg> dvSegs = dvz.PipesAt(dvPipeAt);
                dvRpdOk = dvSegs != null && dvSegs.Exists(dvS => dvS.Layer == 4 && dvS.Color == "orange");
                if (!dvRpdOk) Debug.Log("STARFORGE TEST note: rpd lay at " + dvPipeAt + ": " + dvLaid);
            }
            Check(dvPlaced == null && dvM != null && dvM.Info.dir == 4 && dvOpen == 3 && dvJoined && dvRpdOk,
                  "RPD devices: filter placed facing east " + (dvPlaced ?? "ok") + " at " + dvAt + ", open nodes before pipes " + dvOpen + ", joined in green after " + dvJoined
                  + " (" + dvNodes.Count + " nodes), RPD lays an orange pipe on layer 4 " + dvRpdOk);
        }
        // cyborg models, upgrades and lockdown (robot_modules.dm, robot_upgrades.dm, computer/robotics.dm)
        {
            StationSim cbz = new StationSim(file, cat, 7474);
            JobDef cbRoboJob = cat.Job("roboticist") ?? engineer;
            CrewMember cbMe = cbz.AddMember(new CharacterProfile { name = "Робототехник Тест" }, cbRoboJob, true);
            cbz.Threats = false;
            CrewMember cbBorg = cbz.AddCyborg(cbMe.Position + new Vector2(1f, 0f), "engineering");
            bool cbEngi = cbBorg.BorgModel == "engineering" && cbBorg.Department == "engineering" && cbBorg.BodySprite == "cyborg_engineering";
            cbz.SetBorgModel(cbBorg, "janitor");
            bool cbJani = cbBorg.BorgModel == "janitor" && cbBorg.BodySprite == "cyborg_janitor" && cbBorg.Department == "service";
            ItemEntity cbVtec = cbz.SpawnItem("/obj/item/borg/upgrade/vtec", cbMe.Position);
            string cbVr = cbVtec != null ? cbz.ApplyBorgUpgrade(cbMe, cbBorg, cbVtec) : "no vtec item";
            ItemEntity cbFix = cbz.SpawnItem("/obj/item/borg/upgrade/selfrepair", cbMe.Position);
            if (cbFix != null) cbz.ApplyBorgUpgrade(cbMe, cbBorg, cbFix);
            cbBorg.Integrity = 60f;
            cbz.LockdownBorg(cbMe, cbBorg);
            Vector2 cbAt = cbBorg.Position;
            for (int cbT = 0; cbT < 60; cbT++) cbz.Tick(0.1f);
            bool cbStill = (cbBorg.Position - cbAt).magnitude < 0.05f && cbBorg.BorgLockdown;
            bool cbMended = cbBorg.Integrity > 60.5f;
            cbz.LockdownBorg(cbMe, cbBorg);
            cbBorg.Dead = true;
            cbBorg.Integrity = 80f;
            ItemEntity cbRestart = cbz.SpawnItem("/obj/item/borg/upgrade/restart", cbMe.Position);
            string cbRr = cbRestart != null ? cbz.ApplyBorgUpgrade(cbMe, cbBorg, cbRestart) : "no restart item";
            Check(cbEngi && cbJani && cbBorg.BorgVtec && cbStill && cbMended && !cbBorg.Dead && !cbBorg.BorgLockdown,
                  "cyborgs: engineering model " + cbEngi + ", set to janitor " + cbJani + ", VTEC " + cbBorg.BorgVtec + " (" + cbVr + "), locked down stays put " + cbStill
                  + ", self-repair mends " + cbMended + " (" + cbBorg.Integrity.ToString("0.0") + "), restart revives " + !cbBorg.Dead + " (" + cbRr + "); a bot would build " + cbz.BorgModelNeeded());
        }
        // identification console (card_mod): a bot's card into the slot, single accesses, a job template moves the bot, the card goes back; department mode
        {
            StationSim icz = new StationSim(file, cat, 7575);
            JobDef icHop = cat.Job("hop"), icCe = cat.Job("chief_engineer"), icDoc = cat.Job("doctor") ?? cat.Jobs.Find(icJ => icJ.department == "medical" && !icJ.head);
            CrewMember icMe = icz.AddMember(new CharacterProfile { name = "Глава Персонала" }, icHop, true);
            CrewMember icBot = icz.AddMember(new CharacterProfile { name = "Новичок Карточкин" }, engineer, false);
            icz.Threats = false;
            Machine icCon = icz.MachinesOf("id_console").Count > 0 ? icz.MachinesOf("id_console")[0] : null;
            bool icFlow = false, icDept = false;
            string icNote = "no console";
            if (icCon != null && icHop != null && icDoc != null)
            {
                icMe.Position = icCon.Center + new Vector2(0f, -1f);
                icBot.Position = icCon.Center + new Vector2(1f, -1f);
                ItemEntity icCard = icBot.IdCard;
                string icReq = icz.IdRequestCard(icMe, icBot, icCon);
                bool icInSlot = icz.IdSlot(icCon) == icCard && icBot.IdCard == null;
                int icTox = 0;
                icz.IdSetAccess(icMe, icCard, 7, true);   // ACCESS_TOX
                icTox = icCard.Access.Has(7) ? 1 : 0;
                icz.IdApplyJob(icMe, icCard, icDoc);
                bool icJob = icBot.Job == icDoc && icCard.Assignment == icDoc.name && icCard.Access.Has(5);   // ACCESS_MEDICAL
                string icBack = icz.IdEject(icMe, icCon);
                bool icReturned = icBot.IdCard == icCard && icz.IdSlot(icCon) == null;
                icFlow = icInSlot && icTox == 1 && icJob && icReturned;
                // a chief engineer without ACCESS_CHANGE_IDS: engineering region only
                CrewMember icChief = icz.AddMember(new CharacterProfile { name = "Старший Инженер Тест" }, icCe, false);
                icDept = icCe != null && !icz.IdFullRights(icChief) && icz.IdCanEdit(icChief, 10) && !icz.IdCanEdit(icChief, 3);   // ACCESS_ENGINE yes, ACCESS_ARMORY no
                icNote = icReq + " / slot " + icInSlot + ", tox " + icTox + ", job " + icJob + ", back " + icReturned + " (" + icBack + ")";
            }
            Check(icFlow && icDept && StationSim.AccessRegions.Length == 7 && StationSim.AccessName(15) == "Изменение ID",
                  "ID console: " + icNote + "; department mode for the chief engineer " + icDept + "; regions " + StationSim.AccessRegions.Length);
        }
    }

    /// <summary>The newest mechanics' checks, also runnable on their own (RunQuickBatch: a few minutes instead of the
    /// whole suite) for changes that do not touch the crew bots.</summary>
    static void RunNewMechanics(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        RunMiningFlightChecks(file, cat, engineer);

        if (file.name == "NTSS Box Station - Erida")
        {
            StationSim faSharedSim = new StationSim(file, cat, 5254);
            StationMap faSharedMap = faSharedSim.Map;
            // BoxStation: the shutter at Psychology Office borders Arrival Shuttle Hallway.
            DoorState faShared = System.Array.Find(faSharedMap.Doors, d => d.Firelock && d.Info.x == 46 && d.Info.y == 134);
            bool faSharedOk = false;
            if (faShared != null)
            {
                int faOwn = faSharedMap.File.area[faSharedMap.Index(46, 134)];
                int faNeighbor = faSharedMap.File.area[faSharedMap.Index(46, 133)];
                faSharedSim.AreaEnv[faOwn] = faSharedSim.AreaEnv[faNeighbor] = true;
                faShared.Open = true;
                faSharedSim.FireAlert(faNeighbor, null);
                bool faClosed = !faShared.Open;
                faSharedSim.FireAlert(faOwn, null);
                faSharedSim.FireReset(faOwn);
                bool faHeld = !faShared.Open;
                faSharedSim.FireReset(faNeighbor);
                faSharedOk = faOwn != faNeighbor && faClosed && faHeld && faShared.Open;
            }
            Check(faSharedOk, "firelocks: either area closes the shared shutter until both alarms are reset");
        }

        // The bot shortcut must wait while the same shuttle is in use by a console.
        if (file.asteroid != null && file.asteroid.x >= 0)
        {
            StationSim msBusySim = new StationSim(file, cat, 5253);
            CrewMember msBusyMiner = msBusySim.AddMember(new CharacterProfile { name = "Шахтёр" }, engineer, true);
            ShuttleCraft msBusyHome = msBusySim.ShuttleOfKind("mining");
            ShuttleCraft msBusyAway = msBusySim.Shuttles.Find(s => s.Id == "mining_away");
            bool msBusyWaits = false;
            bool msBusyLands = false;
            if (msBusyHome != null && msBusyAway != null)
            {
                msBusyMiner.Position = msBusySim.MiningDock;
                Vector2 msBusyStart = msBusyMiner.Position;
                msBusySim.FlyTo(msBusyMiner, msBusyAway);
                bool msBusyStarted = msBusySim.RouteBusy(msBusyHome);
                string msBusyReply = msBusySim.FlyMiningShuttle(msBusyMiner);
                msBusyWaits = msBusyStarted && msBusyReply == "Шаттл в пути." && msBusyMiner.Position == msBusyStart && !msBusyAway.Present;
                StationSim msIdleSim = new StationSim(file, cat, 5253);
                CrewMember msIdleMiner = msIdleSim.AddMember(new CharacterProfile { name = "Шахтёр" }, engineer, true);
                msIdleMiner.Position = msIdleSim.MiningDock;
                msIdleSim.FlyMiningShuttle(msIdleMiner);
                ShuttleCraft msIdleAway = msIdleSim.Shuttles.Find(s => s.Id == "mining_away");
                msBusyLands = msIdleAway != null && msIdleSim.Aboard(msIdleMiner, msIdleAway)
                    && msIdleSim.InCave(msIdleMiner.Position);
            }
            Check(msBusyWaits && msBusyLands, "mining: the quick trip waits for a busy shuttle and lands aboard an idle one");
        }
        // BM window states: a reinforced pane comes out screwdriver, crowbar, screwdriver, wrench; a pried wood floor
        // gives a wood tile that goes back down looking the same
        {
            StationSim wfz = new StationSim(file, cat, 5252);
            CrewMember wfMe = wfz.AddMember(new CharacterProfile { name = "Стекольщик" }, engineer, true);
            wfz.Threats = false;
            wfz.CrewAiDisabled = true;
            int wfK = -1;
            for (int wfI = 0; wfI < wfz.Map.File.objects.Length && wfK < 0; wfI++)
            {
                StationObject wfO = wfz.Map.File.objects[wfI];
                if (!wfz.Map.Removed[wfI] && wfO.kind == "window" && wfO.type.Contains("reinforced") && !wfO.type.Contains("plasma") && wfO.type.Contains("fulltile")) wfK = wfI;
            }
            string wfLog = "";
            bool wfEarly = false, wfGone = false;
            if (wfK >= 0)
            {
                Int2 wfCell = new Int2(wfz.Map.File.objects[wfK].x, wfz.Map.File.objects[wfK].y);
                wfMe.Position = wfCell.ToCenter();
                wfMe.Intent = StationSim.IntentHelp;
                ItemEntity wfW = Hold(wfz, wfMe, "/obj/item/wrench", 1);
                wfEarly = wfz.PlanBuild(wfMe, wfCell, wfW, wfK, null, null) == null;   // a wrench does nothing to a fastened pane
                foreach (string wfT in new[] { "/obj/item/screwdriver", "/obj/item/crowbar", "/obj/item/screwdriver", "/obj/item/wrench" })
                    wfLog += DoStep(wfz, wfMe, wfCell, Hold(wfz, wfMe, wfT, 1), wfK, null) + " | ";
                wfGone = wfz.Map.Removed[wfK];
            }
            int wfTile = -1;
            if (wfz.Map.File.steps != null)
                foreach (StationStepSet wfS in wfz.Map.File.steps)
                    if (wfS.kind == "wood")
                        foreach (int wfC in wfS.cells)
                            if (wfTile < 0 && wfz.Map.File.turfKind[wfC] == StationFile.TurfFloor && System.Array.IndexOf(wfz.Map.File.plating, wfC) < 0 && !wfz.Map.IsSolid(wfC % wfz.Map.Width, wfC / wfz.Map.Width)
                                && wfz.Map.DoorAt(wfC % wfz.Map.Width, wfC / wfz.Map.Width) == null && wfz.MachineAt(new Int2(wfC % wfz.Map.Width, wfC / wfz.Map.Width)) == null) wfTile = wfC;
            bool wfWood = false, wfSame = false;
            if (wfTile >= 0)
            {
                Int2 wfFc = new Int2(wfTile % wfz.Map.Width, wfTile / wfz.Map.Width);
                int wfSprite = wfz.Map.File.turfSprite[wfTile];
                wfMe.Position = wfFc.ToCenter();
                wfLog += wfz.Build(wfMe, wfFc, Hold(wfz, wfMe, "/obj/item/crowbar", 1)) + " | ";
                ItemEntity wfPried = wfz.Items.Find(e => e.Def.type == "/obj/item/stack/tile/wood" && (e.Pos - wfFc.ToCenter()).magnitude < 1f);
                wfWood = wfPried != null;
                wfLog += wfz.Build(wfMe, wfFc, Hold(wfz, wfMe, "/obj/item/stack/tile/wood", 4));
                wfSame = wfz.Map.File.turfSprite[wfTile] == wfSprite;
            }
            Check(wfK >= 0 && wfEarly && wfGone && wfTile >= 0 && wfWood && wfSame,
                  "BM windows: a reinforced pane (" + wfK + ") ignores a wrench while fastened (" + wfEarly + ") and comes out screwdriver, crowbar, screwdriver, wrench (" + wfGone + "); a crowbar on a wood floor gives a wood tile ("
                  + wfWood + ") that goes back down looking the same (" + wfSame + "): " + wfLog);
        }
        // megafauna (StationSim.Megafauna): the drake's swoop is untouchable and slams, the colossus shoots six death
        // bolts, the hierophant marks crosses of tiles that strike late, bubblegum charges to its mark
        {
            StationSim mgz = new StationSim(file, cat, 5151);
            CrewMember mgMe = mgz.AddMember(new CharacterProfile { name = "Шахтёр Боссов" }, engineer, true);
            mgz.Threats = false;
            mgz.CrewAiDisabled = true;
            for (int mgT = 0; mgT < 5; mgT++) mgz.Tick(0.1f);
            // an open stretch of floor: 7 x 7 clear around the spot
            Vector2 mgAt = mgMe.Position;
            bool mgFound = false;
            for (int mgY = 10; mgY < 210 && !mgFound; mgY++)
                for (int mgX = 10; mgX < 230 && !mgFound; mgX++)
                {
                    if (mgz.Map.File.turfKind[mgX + mgY * mgz.Map.Width] != StationFile.TurfFloor) continue;
                    bool mgClear = true;
                    for (int mgDy = -1; mgDy <= 1 && mgClear; mgDy++) for (int mgDx = -6; mgDx <= 6 && mgClear; mgDx++) if (mgz.Map.IsSolid(mgX + mgDx, mgY + mgDy) || mgz.Map.DoorAt(mgX + mgDx, mgY + mgDy) != null) mgClear = false;
                    if (mgClear) { mgAt = new Vector2(mgX + 0.5f, mgY + 0.5f); mgFound = true; }
                }
            mgMe.Position = mgAt;
            Creature mgDrake = mgz.SpawnFauna("/mob/living/simple_animal/hostile/megafauna/dragon", mgAt + new Vector2(4f, 0f));
            bool mgSwoopUp = false, mgUntouched = false, mgSlam = false, mgLanded = false;
            if (mgDrake != null)
            {
                float mgB0 = mgMe.Brute;
                mgz.BossAttack(mgDrake, "swoop", mgMe);
                for (int mgT = 0; mgT < 10; mgT++) mgz.Tick(0.1f);
                mgSwoopUp = mgDrake.Lift > 0.5f;
                float mgH = mgDrake.Health;
                mgDrake.Health -= 500f;
                mgz.Tick(0.1f);
                mgUntouched = mgDrake.Health >= mgH - 0.01f;
                mgMe.Position = mgAt;
                for (int mgT = 0; mgT < 40; mgT++) { mgz.Tick(0.1f); if (mgDrake.Lift <= 0f && mgMe.Brute > mgB0 + 30f) break; }
                mgSlam = mgMe.Brute > mgB0 + 30f;
                mgLanded = mgDrake.Lift <= 0.01f;
                mgDrake.Dead = true;
            }
            mgMe.Brute = 0f; mgMe.Burn = 0f; mgMe.Knockdown = 0f; mgMe.Drift = Vector2.zero; mgMe.Position = mgAt;
            Creature mgCol = mgz.SpawnFauna("/mob/living/simple_animal/hostile/megafauna/colossus", mgAt + new Vector2(5f, 0f));
            int mgBolts = 0;
            bool mgBoltHit = false;
            if (mgCol != null)
            {
                int mgP0 = mgz.Projectiles.Count;
                float mgB1 = mgMe.Brute;
                mgCol.SpecialTimer = 99f;
                mgz.BossAttack(mgCol, "shotgun", mgMe);
                mgBolts = mgz.Projectiles.FindAll(pr => pr.Kind == "deathbolt").Count;
                mgCol.SpecialTimer = 99f;
                for (int mgT = 0; mgT < 30; mgT++) { mgCol.SpecialTimer = 99f; mgz.Tick(0.1f); }
                mgBoltHit = mgMe.Brute > mgB1 + 20f;
                mgCol.Dead = true;
            }
            mgMe.Brute = 0f; mgMe.Position = mgAt;
            Creature mgHier = mgz.SpawnFauna("/mob/living/simple_animal/hostile/megafauna/hierophant", mgAt + new Vector2(-5f, 0f));
            int mgMarks = 0;
            bool mgLate = false, mgCrossHit = false;
            if (mgHier != null)
            {
                mgHier.SpecialTimer = 99f;
                mgz.BossAttack(mgHier, "cross", mgMe);
                mgMarks = mgz.BossHazards.Count;
                float mgB2 = mgMe.Brute;
                mgz.Tick(0.1f);
                mgLate = mgMe.Brute <= mgB2 + 0.01f && mgz.BossHazards.Count > 0;   // marked first, strikes later
                mgHier.SpecialTimer = 99f;
                for (int mgT = 0; mgT < 12; mgT++) { mgHier.SpecialTimer = 99f; mgz.Tick(0.1f); }
                mgCrossHit = mgMe.Brute > mgB2 + 5f;
                mgHier.Dead = true;
            }
            mgMe.Brute = 0f; mgMe.Position = mgAt;
            Creature mgGum = mgz.SpawnFauna("/mob/living/simple_animal/hostile/megafauna/bubblegum", mgAt + new Vector2(5f, 0f));
            bool mgCharged = false;
            if (mgGum != null)
            {
                Vector2 mgFrom = mgGum.Position;
                mgz.BossAttack(mgGum, "charge", mgMe);
                for (int mgT = 0; mgT < 15; mgT++) mgz.Tick(0.1f);
                mgCharged = (mgGum.Position - mgFrom).magnitude > 3f && mgMe.Brute > 20f;
            }
            // a necropolis tendril: lets out its beast, breaks under 250 damage, drops a prize and collapses into a pit
            if (mgGum != null) mgGum.Dead = true;
            Tendril mgTd = mgz.SpawnTendril(mgAt + new Vector2(0f, 1f), "/mob/living/simple_animal/hostile/asteroid/goliath/beast/tendril");
            int mgCr0 = mgz.Creatures.Count;
            for (int mgT = 0; mgT < 320; mgT++) mgz.Tick(0.1f);
            bool mgTdSpawned = mgTd.Spawned.Count >= 1 && mgz.Creatures.Count > mgCr0;
            foreach (Creature mgSp in mgTd.Spawned) mgSp.Dead = true;
            int mgIt0 = mgz.Items.Count;
            mgz.HitTendril(mgMe, mgTd, 100f);
            bool mgTdAlive = !mgTd.Dead;
            mgz.HitTendril(mgMe, mgTd, 200f);
            bool mgTdLoot = mgTd.Dead && mgz.Items.Count > mgIt0;
            for (int mgT = 0; mgT < 60; mgT++) mgz.Tick(0.1f);
            bool mgTdPit = !mgz.Tendrils.Contains(mgTd) && mgz.IsLava(StationSim.CellOf(mgTd.Pos));
            Check(mgTdSpawned && mgTdAlive && mgTdLoot && mgTdPit && mgFound && mgDrake != null && mgSwoopUp && mgUntouched && mgSlam && mgLanded && mgBolts == 6 && mgBoltHit && mgMarks > 10 && mgLate && mgCrossHit && mgCharged,
                  "megafauna: drake swoops up " + mgSwoopUp + ", untouchable aloft " + mgUntouched + ", slams " + mgSlam + ", lands " + mgLanded
                  + "; colossus shotgun bolts " + mgBolts + " hit " + mgBoltHit + "; hierophant cross marks " + mgMarks + " strike late " + mgLate + " hit " + mgCrossHit
                  + "; bubblegum charge " + mgCharged + "; tendril lets out a beast " + mgTdSpawned + ", holds at 100 " + mgTdAlive + ", breaks with a prize " + mgTdLoot + ", collapses into a pit " + mgTdPit + " (spot found " + mgFound + ")");
        }
        // bioware (advanced/bioware): the six operations are offered, one of each kind; their effects take
        {
            StationSim bwz = new StationSim(file, cat, 6464);
            CrewMember bwDoc = bwz.AddMember(new CharacterProfile { name = "Биохирург" }, engineer, true);
            bwz.Threats = false;
            bwz.CrewAiDisabled = true;
            CrewMember bwP = bwz.AddMember(new CharacterProfile { name = "Модифицированный" }, engineer, false);
            int bwPorted = 0;
            foreach (string bwId in new[] { "advanced/bioware/ligament_hook", "advanced/bioware/ligament_reinforcement", "advanced/bioware/nerve_grounding", "advanced/bioware/nerve_splicing", "advanced/bioware/muscled_veins", "advanced/bioware/vein_threading" })
                if (Surgeries.Ported.Exists(bwS => bwS.id == bwId)) bwPorted++;
            Surgery bwS0 = new Surgery { Zone = "chest" };
            bwz.SurgeryStepForTest(bwDoc, bwP, bwS0, "thread_veins", null);
            SurgeryDef bwMv = Surgeries.Get("advanced/bioware/muscled_veins");
            if (bwMv != null && !string.IsNullOrEmpty(bwMv.node)) bwz.Researched.Add(bwMv.node);
            bool bwOnePer = bwMv != null && bwz.SurgeryAvailable(bwz.AddMember(new CharacterProfile { name = "Свежий" }, engineer, false), bwMv, "chest") && !bwz.SurgeryAvailable(bwP, bwMv, "chest");   // circulation already modified
            // threaded veins: a quarter of the bleeding
            CrewMember bwQ = bwz.AddMember(new CharacterProfile { name = "Обычный" }, engineer, false);
            bwP.Bleed[2] = 2f; bwQ.Bleed[2] = 2f;
            float bwB0 = bwP.BloodVolume, bwQ0 = bwQ.BloodVolume;
            for (int bwT = 0; bwT < 20; bwT++) bwz.Tick(0.1f);
            float bwLossP = bwB0 - bwP.BloodVolume, bwLossQ = bwQ0 - bwQ.BloodVolume;
            bool bwThreaded = bwLossQ > 0.5f && bwLossP < bwLossQ * 0.4f;
            // spliced nerves: stuns pass twice as fast
            bwz.SurgeryStepForTest(bwDoc, bwP, bwS0, "splice_nerves", null);
            bwP.Stun = 4f; bwQ.Stun = 4f;
            for (int bwT = 0; bwT < 20; bwT++) bwz.Tick(0.1f);
            bool bwSpliced = bwP.Stun < bwQ.Stun - 1f;
            // reinforced ligaments: nothing tears a limb off; hooked: a limb goes back on by hand
            bwz.SurgeryStepForTest(bwDoc, bwP, bwS0, "reinforce_ligaments", null);
            bwz.Dismember(bwP, 3, Vector2.left, null);
            bool bwReinforced = !bwP.LimbMissing[3];
            bwz.Dismember(bwQ, 3, Vector2.left, null);
            bwQ.BioLigaments = "hooked";
            ItemEntity bwLimb = null;
            foreach (ItemEntity bwE in bwz.Items) if (bwE.Def.type.StartsWith("/obj/item/bodypart/") && StationSim.LimbIndexOf(bwE.Def) == 3 && bwE.Holder == null) bwLimb = bwE;
            string bwAttach = bwLimb != null ? bwz.AttachLimbByHand(bwDoc, bwQ, bwLimb) : null;
            bool bwHooked = bwQ.LimbMissing[3] == false && bwAttach != null;
            Check(bwPorted == 6 && bwOnePer && bwThreaded && bwSpliced && bwReinforced && bwHooked,
                  "bioware: operations offered " + bwPorted + "/6, one per kind " + bwOnePer + "; threaded veins bleed " + bwLossP.ToString("0.0") + " vs " + bwLossQ.ToString("0.0") + " (" + bwThreaded + "); spliced nerves stun " + bwP.Stun.ToString("0.0") + " vs " + bwQ.Stun.ToString("0.0") + "; reinforced ligaments keep the limb " + bwReinforced + "; hooked ligaments take a limb back by hand " + bwHooked);
        }
        // home fixtures: BM mineral doors open by hand with no power or access; a fireplace takes wood, lights, warms, lights the room
        {
            StationSim hmz = new StationSim(file, cat, 7171);
            CrewMember hmMe = hmz.AddMember(new CharacterProfile { name = "Домосед" }, engineer, true);
            hmz.Threats = false;
            hmz.CrewAiDisabled = true;
            DoorState hmDoor = null;
            foreach (DoorState hmD in hmz.Map.Doors) if (hmD.Manual) { hmDoor = hmD; break; }
            int hmManual = 0;
            foreach (DoorState hmD in hmz.Map.Doors) if (hmD.Manual) hmManual++;
            bool hmSolid = hmDoor != null && hmz.Map.IsSolid(hmDoor.Info.x, hmDoor.Info.y) == false && !hmDoor.Open;
            for (int hmT = 0; hmT < 3; hmT++) hmz.Tick(0.5f);
            bool hmNoPower = hmDoor != null && !hmDoor.Unpowered;
            Hearth hmH = hmz.Hearths.Count > 0 ? hmz.Hearths[0] : null;
            bool hmFed = false, hmLit = false, hmBurns = false, hmWarm = false, hmLight = false, hmNeedsFire = false;
            if (hmH != null)
            {
                hmMe.Position = hmH.Center + new Vector2(0f, -1f);
                ItemEntity hmLog = hmz.SpawnItem("/obj/item/grown/log", hmMe.Position) ?? hmz.SpawnItem("/obj/item/stack/sheet/mineral/wood", hmMe.Position);
                hmFed = hmLog != null && hmz.FeedHearth(hmMe, hmH, hmLog) != null && hmH.Fuel >= 999f;
                ItemEntity hmLighter = hmz.SpawnItem("/obj/item/lighter", hmMe.Position);
                if (hmLighter != null) hmLighter.On = false;
                hmNeedsFire = hmz.LightHearth(hmMe, hmH, hmLighter) != null && !hmH.Lit;
                if (hmLighter != null) hmLighter.On = true;
                hmz.LightHearth(hmMe, hmH, hmLighter);
                hmLit = hmH.Lit;
                int hmI = hmz.Map.Index(hmH.X, hmH.Y - 1);
                hmz.Atmos.Temp[hmI] = 285f;
                float hmLeft0 = hmH.BurnLeft;
                for (int hmT = 0; hmT < 20; hmT++) hmz.Tick(0.5f);
                hmBurns = hmH.BurnLeft < hmLeft0 - 5f;
                hmWarm = hmz.Atmos.Temp[hmI] > 285.5f;
                hmLight = StationSim.HearthLight(hmH) >= 4f;
            }
            Check(hmManual > 0 && hmNoPower && hmH != null && hmFed && hmNeedsFire && hmLit && hmBurns && hmWarm && hmLight,
                  "home fixtures: mineral doors " + hmManual + " (no power needed " + hmNoPower + ", closed at start " + hmSolid + "); fireplaces " + hmz.Hearths.Count + ", fed " + hmFed + ", needs a flame " + hmNeedsFire + ", lit " + hmLit + ", burns down " + hmBurns + ", warms " + hmWarm + ", lights the room " + hmLight);
        }
        // light fixtures by hand and the RLD (StationSim.LightBuild): frame, wire, screw, tube; and back; RLD modes; furniture turns
        {
            StationSim lbz = new StationSim(file, cat, 8181);
            CrewMember lbMe = lbz.AddMember(new CharacterProfile { name = "Электрик" }, engineer, true);
            lbz.Threats = false;
            lbz.CrewAiDisabled = true;
            // a floor tile with a wall to its north and no light on it
            Int2 lbCell = new Int2(-1, -1);
            for (int lbY = 20; lbY < 200 && lbCell.x < 0; lbY++)
                for (int lbX = 20; lbX < 220 && lbCell.x < 0; lbX++)
                    if (lbz.OnStation(lbX, lbY) && !lbz.Map.IsSolid(lbX, lbY) && lbz.Map.DoorAt(lbX, lbY) == null && lbz.Map.File.turfKind[lbX + (lbY + 1) * lbz.Map.Width] == StationFile.TurfWall
                        && lbz.FixtureAt(new Int2(lbX, lbY)) == null && lbz.FixtureAt(new Int2(lbX, lbY + 1)) == null)
                        lbCell = new Int2(lbX, lbY);
            lbMe.Position = new Vector2(lbCell.x + 0.5f, lbCell.y + 0.5f);
            Int2 lbWall = new Int2(lbCell.x, lbCell.y + 1);
            ItemEntity lbFrame = lbz.SpawnItem("/obj/item/wallframe/light_fixture", lbMe.Position);
            string lbM = lbFrame != null ? lbz.MountFixtureFrame(lbMe, lbFrame, lbWall) : null;
            LightFrame lbF = lbz.LightFrameAt(lbWall);
            ItemEntity lbCable = lbz.SpawnItem("/obj/item/stack/cable_coil", lbMe.Position);
            ItemEntity lbScrew = lbz.SpawnItem("/obj/item/screwdriver", lbMe.Position);
            ItemEntity lbCutter = lbz.SpawnItem("/obj/item/wirecutters", lbMe.Position);
            bool lbWired = lbF != null && lbz.WorkLightFrame(lbMe, lbF, lbCable) != null && lbF.Stage == 2;
            bool lbBuilt = lbF != null && lbz.WorkLightFrame(lbMe, lbF, lbScrew) != null && lbz.LightFrameAt(lbWall) == null;
            LightSource lbL = lbz.FixtureAt(lbWall);
            bool lbEmpty = lbL != null && lbL.Empty && !lbL.On;
            ItemEntity lbTube = lbz.SpawnItem("/obj/item/light/tube", lbMe.Position);
            if (lbL != null && lbTube != null) lbz.LampHand(lbMe, lbL, lbTube);
            bool lbLit = lbL != null && lbL.On;
            // back: tube out, screwdriver opens it, cutters take the wire
            if (lbL != null) { lbMe.Hands[0] = null; lbMe.Hands[1] = null; lbz.LampHand(lbMe, lbL, null); }
            string lbOpen = lbL != null ? lbz.OpenFixture(lbMe, lbL, lbScrew) : null;
            LightFrame lbF2 = lbz.LightFrameAt(lbWall);
            bool lbOpened = lbOpen != null && lbL.Removed && lbF2 != null && lbF2.Stage == 2 && lbz.WorkLightFrame(lbMe, lbF2, lbCutter) != null && lbF2.Stage == 1;
            // the RLD: a whole fixture on a wall, and taking one down
            ItemEntity lbRld = lbz.SpawnItem("/obj/item/construction/rld", lbMe.Position);
            bool lbRldOk = false;
            if (lbRld != null)
            {
                lbz.WorkLightFrame(lbMe, lbF2, lbz.SpawnItem("/obj/item/wrench", lbMe.Position));   // the frame off the wall first
                int lbM0 = lbz.RldMatter(lbRld);
                lbRld.Mode = 0;
                lbz.RldUse(lbMe, lbRld, lbWall);
                LightSource lbR = lbz.FixtureAt(lbWall);
                bool lbPut = lbR != null && lbR.On && lbRld.Matter == lbM0 - StationSim.RldWall;
                lbRld.Mode = 2;
                lbz.RldUse(lbMe, lbRld, lbWall);
                lbRldOk = lbPut && lbR.Removed;
            }
            Check(lbCell.x >= 0 && lbM != null && lbWired && lbBuilt && lbEmpty && lbLit && lbOpened && lbRldOk,
                  "light fixtures: frame on the wall " + (lbM != null) + ", wired " + lbWired + ", screwed shut (empty) " + lbBuilt + "/" + lbEmpty + ", tube in and lit " + lbLit + ", opened back to the wired frame and unwired " + lbOpened + "; RLD puts one up and takes it down " + lbRldOk + " (at " + lbCell.x + "," + lbCell.y + ")");
        }
        // blueprints (StationSim.Blueprints): a wall planned on open floor, metal put out nearby; an engineer bot fetches it and builds
        {
            StationSim bpz = new StationSim(file, cat, 9191);
            CrewMember bpMe = bpz.AddMember(new CharacterProfile { name = "Прораб" }, engineer, true);
            bpz.Threats = false;
            CrewMember bpBot = bpz.AddMember(new CharacterProfile { name = "Строитель" }, engineer, false);
            bpz.SetEmitters(true, null);                                   // the engine already running: no start-up job first
            StationSim.SetWorkPriority(bpBot, TaskKind.Build, 1);          // building first (RimWorld work tab)
            for (int bpT = 0; bpT < 10; bpT++) bpz.Tick(0.2f);
            // open floor: the plan, a free tile beside it for the material
            Int2 bpCell = new Int2(-1, -1);
            for (int bpY = 30; bpY < 190 && bpCell.x < 0; bpY += 2)
                for (int bpX = 30; bpX < 210 && bpCell.x < 0; bpX += 2)
                {
                    if (!bpz.OnStation(bpX, bpY)) continue;
                    StationArea bpA = bpz.Map.AreaAt(bpX, bpY);
                    if (bpA == null || bpA.name == null || !bpA.name.Contains("Hallway")) continue;   // a public hallway: no door between the bot and the work
                    bool bpOk = true;
                    for (int bpDy = -1; bpDy <= 1 && bpOk; bpDy++) for (int bpDx = -2; bpDx <= 2 && bpOk; bpDx++)
                        if (bpz.Map.IsSolid(bpX + bpDx, bpY + bpDy) || bpz.Map.DoorAt(bpX + bpDx, bpY + bpDy) != null || bpz.Map.File.turfKind[(bpX + bpDx) + (bpY + bpDy) * bpz.Map.Width] != StationFile.TurfFloor) bpOk = false;
                    if (bpOk) bpCell = new Int2(bpX, bpY);
                }
            ItemEntity bpMetal = bpz.SpawnItem("/obj/item/stack/sheet/metal", new Vector2(bpCell.x - 1.5f, bpCell.y + 0.5f));
            if (bpMetal != null) bpMetal.Amount = 10;
            bpBot.Position = new Vector2(bpCell.x + 2.5f, bpCell.y + 0.5f);
            bpBot.Path.Clear(); bpBot.Travelling = false;
            string bpWhy = bpCell.x >= 0 ? bpz.PlaceBlueprint(bpMe, "wall", bpCell) : "no spot";
            bpMe.Position = new Vector2(bpCell.x + 0.5f, bpCell.y - 6.5f);
            bool bpBuilt = false;
            float bpAt = 0f;
            System.Collections.Generic.List<string> bpSeen = new System.Collections.Generic.List<string>();
            for (int bpT = 0; bpT < 900 && !bpBuilt; bpT++)
            {
                bpz.Tick(0.2f);
                bpBuilt = bpz.Map.File.turfKind[bpCell.x + bpCell.y * bpz.Map.Width] == StationFile.TurfWall;
                bpAt = bpT * 0.2f;
                string bpNow = bpBot.Obj.Kind + ":" + bpBot.ActivityText;
                if (bpSeen.Count < 12 && !bpSeen.Contains(bpNow)) bpSeen.Add(bpNow);
            }
            StationTask bpTask = bpz.Tasks.Find(bpTk => bpTk.Kind == TaskKind.Build);
            string bpDiag = "task " + (bpTask == null ? "none" : (bpTask.Done ? "done" : "open") + " assignee " + (bpTask.Assignee != null ? bpTask.Assignee.FirstName : "-") + " unreachable " + bpTask.Unreachable.Count + " canDo " + bpz.CanDoTask(bpBot, bpTask))
                            + "; blueprints " + bpz.Blueprints.Count + "; last fail: " + bpz.LastBuildFail + "; bot went through " + string.Join(", ", bpSeen.ToArray());
            int bpLeft = bpMetal != null ? bpMetal.Amount : -1;
            // the player builds one by hand: a grille planned beside it, rods in hand
            Int2 bpG = new Int2(bpCell.x + 1, bpCell.y);
            bpz.PlaceBlueprint(bpMe, "grille", bpG);
            bpMe.Position = new Vector2(bpG.x + 0.5f, bpG.y - 1f + 0.5f);
            ItemEntity bpRods = bpz.SpawnItem("/obj/item/stack/rods", bpMe.Position);
            if (bpRods != null) { bpRods.Amount = 4; bpMe.Hands[0] = null; bpMe.Hands[1] = null; bpz.Give(bpMe, bpRods); }
            Blueprint bpGb = bpz.BlueprintAt(bpG);
            string bpHand = bpGb != null ? bpz.BuildBlueprint(bpMe, bpGb) : null;
            bool bpGrille = bpz.BlueprintAt(bpG) == null && bpz.Map.IsSolid(bpG.x, bpG.y);
            Check(bpWhy == null && bpBuilt && bpGrille,   // the metal may come from any reachable stack (the test one or the storage)
                  "blueprints: a wall planned (" + (bpWhy ?? "ok") + ") is built by an engineer bot from metal it fetched " + bpBuilt + " in " + bpAt.ToString("0") + " s (stack left " + bpLeft + "), a grille built by hand from rods " + bpGrille + " (" + bpHand + "); bot: " + bpBot.Activity + " " + bpBot.ActivityText + " :: " + bpDiag);
        }
        // consoles and machines without power: the APC's main switch off darkens the screens and stops the machines
        {
            StationSim pwz = new StationSim(file, cat, 7272);
            pwz.AddMember(new CharacterProfile { name = "Наблюдатель" }, engineer, true);
            pwz.Threats = false;
            pwz.CrewAiDisabled = true;
            for (int pwT = 0; pwT < 4; pwT++) pwz.Tick(0.5f);
            // a console in a room with its own APC
            int pwObj = -1; Machine pwApc = null;
            for (int pwK = 0; pwK < pwz.Map.File.objects.Length && pwObj < 0; pwK++)
            {
                StationObject pwO = pwz.Map.File.objects[pwK];
                if (pwO.type == null || !pwO.type.StartsWith("/obj/machinery/computer") || pwz.Map.Removed[pwK]) continue;
                Machine pwA = pwz.ApcOf(pwz.Map.File.area[pwz.Map.Index(pwO.x, pwO.y)]);
                if (pwA != null) { pwObj = pwK; pwApc = pwA; }
            }
            int pwOn = pwObj >= 0 ? pwz.Map.File.objects[pwObj].s : -1;
            Machine pwMach = pwObj >= 0 ? pwz.MachineAt(new Int2(pwz.Map.File.objects[pwObj].x, pwz.Map.File.objects[pwObj].y)) : null;
            bool pwWorkedBefore = pwMach == null || !pwz.MachineUnpowered(pwMach);
            if (pwApc != null) { pwApc.On = false; pwz.UpdateAreaPower(); }
            for (int pwT = 0; pwT < 6; pwT++) pwz.Tick(0.5f);
            int pwOff = pwObj >= 0 ? pwz.Map.File.objects[pwObj].s : -1;
            bool pwDark = pwObj >= 0 && pwOff != pwOn;
            bool pwIsolated = pwObj >= 0 && file.CloneForShift().objects[pwObj].s == pwOn;
            bool pwDead = pwMach == null || pwz.MachineUnpowered(pwMach);
            if (pwApc != null) { pwApc.On = true; pwz.UpdateAreaPower(); }
            for (int pwT = 0; pwT < 6; pwT++) pwz.Tick(0.5f);
            bool pwBack = pwObj >= 0 && pwz.Map.File.objects[pwObj].s == pwOn;
            Check(pwObj >= 0 && pwWorkedBefore && pwDark && pwIsolated && pwDead && pwBack,
                  "no power: console " + (pwObj >= 0 ? pwz.Map.File.objects[pwObj].type : "-") + " goes dark with the APC off " + pwDark + ", another shift starts lit " + pwIsolated + ", its machine refuses " + pwDead + ", lights up again " + pwBack);
        }

        // the planetoid (StationSim.Planetoid) rolled with an ocean world, the hermit ghost role (StationSim.GhostRoles),
        // and both xenoarch docks: the mining shuttle flies to xenoarch_1, the public one to xenoarch_2
        {
            StationSim.SkipTerrain = false;
            StationSim.NextPlanet = "beach";
            StationSim plz = new StationSim(file, cat, 8383);
            StationSim.NextPlanet = null;
            StationSim.SkipTerrain = true;
            CrewMember plMe = plz.AddMember(new CharacterProfile { name = "Призрак Проверки" }, engineer, true);
            plz.Threats = false;
            plz.CrewAiDisabled = true;
            bool plType = plz.Planet != null && plz.Planet.id == "beach";
            int plGround = 0, plWalls = 0;
            if (plz.PlanetSector != null)
                for (int plY = plz.PlanetSector.y; plY < plz.PlanetSector.y + plz.PlanetSector.h; plY++)
                    for (int plX = plz.PlanetSector.x; plX < plz.PlanetSector.x + plz.PlanetSector.w; plX++)
                    {
                        int plI = plX + plY * plz.Map.Width;
                        if (plz.Map.File.turfKind[plI] == StationFile.TurfFloor) plGround++;
                        else if (plz.Map.File.turfKind[plI] == StationFile.TurfWall) plWalls++;
                    }
            GhostRole plRole = plz.GhostRoles.Find(g => g.Hermit);
            int plRoles = plz.GhostRoles.Count;
            bool plOwn = plz.GhostRoles.Exists(g => g.Id == "sf_castaway") && plz.GhostRoles.Exists(g => g.Id == "sf_xenoarch");
            plz.Die(plMe);
            string plWhy = null;
            CrewMember plHermit = plRole != null ? plz.TakeGhostRole(plRole, plMe.Profile, out plWhy) : null;
            if (plHermit != null) plz.Possess(plHermit);
            for (int plT = 0; plT < 20; plT++) plz.Tick(0.25f);
            int plCell = plHermit != null ? plHermit.Cell.x + plHermit.Cell.y * plz.Map.Width : 0;
            bool plAlive = plHermit != null && !plHermit.Dead && plz.Player == plHermit && plRole.Taken;
            bool plOnPlanet = plHermit != null && plz.SectorAt(plHermit.Position) == plz.PlanetSector;
            bool plBreathe = plHermit != null && plz.Atmos.O2[plCell] > 15f;
            int plMetal = 0;
            foreach (ItemEntity plE in plz.Items) if (plE.Holder == null && plE.Def.type.Contains("/sheet/metal") && plz.SectorAt(plE.Pos) == plz.PlanetSector) plMetal += plE.Amount;
            bool plLathe = plz.Machines.Exists(m => m.Type == "/obj/machinery/autolathe" && plz.SectorAt(new Vector2(m.X + 0.5f, m.Y + 0.5f)) == plz.PlanetSector);
            // the docks
            ShuttleCraft plMine = plz.Shuttles.Find(x => x.Id == "mining_home"), plPub = plz.Shuttles.Find(x => x.Id == "commonmining_home");
            ShuttleCraft plX1 = plz.Route(plMine).Find(x => x.Id == "lavaland_common_away_xenoarch_1");
            ShuttleCraft plX2 = plz.Route(plPub).Find(x => x.Id == "lavaland_common_away_xenoarch_2");
            string plFly = plX1 != null ? plz.FlyTo(plMe, plX1) : "no dock";
            for (int plT = 0; plT < 400 && plX1 != null && !(plX1.Present && plX1.Mode == ShuttleMode.Docked); plT++) plz.Tick(0.25f);
            bool plDocked1 = plX1 != null && plX1.Present && plX1.Mode == ShuttleMode.Docked;
            StationSector plXs = plX1 != null ? plz.SectorAt(plX1.Center) : null;
            Check(plOwn && plType && plGround > 8000 && plz.PlanetFloraCount > 300 && plz.PlanetFaunaCount > 5 && plAlive && plOnPlanet && plBreathe && plMetal >= 100 && plLathe && plX2 != null && plDocked1 && plXs != null && plXs.kind == "xenoarch",
                  "planetoid: " + (plz.Planet != null ? plz.Planet.id : "none") + " ground " + plGround + " rock " + plWalls + " flora " + plz.PlanetFloraCount + " fauna " + plz.PlanetFaunaCount
                  + "; ghost roles " + plRoles + " (own castaway and xenoarchaeologist " + plOwn + "); hermit role " + (plRole != null) + " taken, alive and played " + plAlive + " (" + plWhy + "), on the planet " + plOnPlanet + ", breathes " + plBreathe
                  + ", metal at home " + plMetal + ", autolathe " + plLathe + "; xenoarch docks: public " + (plX2 != null) + ", mining shuttle there " + plDocked1 + " (" + plFly + ") in " + (plXs != null ? plXs.kind : "-"));
            bool plReturnedFromXeno = false;
            if (plDocked1 && plHermit != null)
            {
                Int2 plSeat = plz.SeatAboard(plX1);
                plHermit.Position = new Vector2(plSeat.x + 0.5f, plSeat.y + 0.5f);
                bool plAboardXeno = plz.Aboard(plHermit, plX1) && !plz.InCave(plHermit.Position);
                string plReturn = plz.FlyMiningShuttle(plHermit);
                plReturnedFromXeno = plAboardXeno && plMine.Present && !plX1.Present
                    && plz.Aboard(plHermit, plMine) && plReturn.Contains("пристыковывается");
            }
            Check(plReturnedFromXeno, "mining: a pilot outside Lavaland returns aboard the shuttle from the xenoarch dock");
        }

        // the Infinite Dormitories (StationSim.Hotel): every copy of a room taken, a fifth number still gets one (the room
        // nobody is in that was left longest ago, its things put away), and the first number comes back with its things
        {
            StationSim dz = new StationSim(file, cat, 9191);
            CrewMember dzMe = dz.AddMember(new CharacterProfile { name = "Постоялец Проверки" }, engineer, true);
            dz.Threats = false;
            dz.CrewAiDisabled = true;
            List<HotelRoom> dzTpl = dz.HotelTemplates();
            string dzId = dzTpl.Count > 0 ? dzTpl[0].id : null;
            int dzCopies = 0;
            foreach (HotelRoom dzR in dz.HotelRooms) if (dzR.id == dzId) dzCopies++;
            Vector2 dzFrom = dzMe.Position;
            string dzWhy = null;
            for (int dzN = 1; dzN <= dzCopies; dzN++)
            {
                dzWhy = dz.HotelEnter(dzMe, dzN, dzId, dzFrom);
                if (dzN == 1) dz.SpawnItem("/obj/item/toy/crayon/red", dzMe.Position);
                dz.Tick(0.2f);
                dz.HotelLeave(dzMe);
                dz.Tick(0.2f);
            }
            string dzExtra = dz.HotelEnter(dzMe, dzCopies + 1, dzId, dzFrom);
            bool dzGotRoom = dz.HotelRoomAt(dzMe.Position) != null;
            int dzStored = dz.HotelStoredCount;
            dz.HotelLeave(dzMe);
            dz.Tick(0.2f);
            dz.HotelEnter(dzMe, 1, dzId, dzFrom);
            HotelRoom dzBack = dz.HotelRoomAt(dzMe.Position);
            bool dzCrayon = dzBack != null && dz.Items.Exists(e => e.Def.type == "/obj/item/toy/crayon/red" && dz.HotelRoomAt(e.Pos) == dzBack);
            Check(dzId != null && dzCopies > 0 && dzGotRoom && dzStored == 1 && dzCrayon,
                  "infinite dorms: " + dzCopies + " copies of " + dzId + " all taken, number " + (dzCopies + 1) + " still gets a room " + dzGotRoom + " (" + dzExtra + "), rooms put away " + dzStored + ", number 1 back with its crayon " + dzCrayon);
        }

        // the ash walker ghost role (StationSim.GhostRoles): an egg at each nest; the ghost hatches a lizard of the tribe
        {
            StationSim az = new StationSim(file, cat, 9292);
            CrewMember azMe = az.AddMember(new CharacterProfile { name = "Призрак Племени" }, engineer, true);
            az.Threats = false;
            az.CrewAiDisabled = true;
            GhostRole azRole = az.GhostRoles.Find(g => g.Faction == "ashwalker");
            az.Die(azMe);
            string azWhy = null;
            CrewMember azWalker = azRole != null ? az.TakeGhostRole(azRole, azMe.Profile, out azWhy) : null;
            var limited = new GhostRole { Name = "Тестовая роль", At = azMe.Position, Uses = 1 };
            int beforeClaim = az.Crew.Count;
            bool staleRejected = az.TakeGhostRole(limited, azMe.Profile, out _) == null;
            az.GhostRoles.Add(limited);
            CrewMember claimed = az.TakeGhostRole(limited, azMe.Profile, out _);
            Check(staleRejected && claimed != null && limited.Uses == 0
                && az.TakeGhostRole(limited, azMe.Profile, out _) == null && az.Crew.Count == beforeClaim + 1,
                "limited ghost roles reject a second claim and stale spawner references");
            bool azLizard = azWalker != null && azWalker.Profile.species == "lizard" && azWalker.Faction == "ashwalker";
            bool azGear = azWalker != null && azWalker.Worn.ContainsKey("uniform") && azWalker.Worn["uniform"].Def.type.Contains("ash_walker");
            Check(az.AshNests.Count == 0 || (azRole != null && azLizard && azGear),
                  "ash walker role: nests " + az.AshNests.Count + ", role " + (azRole != null) + " at " + (azRole != null ? azRole.Where : "-") + ", hatched a lizard of the tribe " + azLizard + " in its wraps " + azGear + " " + azWhy);
        }

        // inflatables (StationSim.Inflatables, SierraBay12): the fire closets' kits, a wall that seals, a door that opens,
        // the slow deflate back into the item, a puncture that tears it
        {
            StationSim iz = new StationSim(file, cat, 9393);
            CrewMember izMe = iz.AddMember(new CharacterProfile { name = "Надуватель Проверки" }, engineer, true);
            iz.Threats = false;
            iz.CrewAiDisabled = true;
            int izKits = 0;
            foreach (Machine izM in iz.MachinesOf("closet")) foreach (ItemEntity izE in izM.Contents) if (StationSim.IsInflatable(izE.Def)) izKits++;
            Int2 izAt = new Int2(-1, -1);
            for (int izD = 0; izD < 4 && izAt.x < 0; izD++)
            {
                Int2 izC = new Int2(izMe.Cell.x + Dirs.Vec(izD).x, izMe.Cell.y + Dirs.Vec(izD).y);
                if (!iz.Map.IsSolid(izC.x, izC.y) && iz.Map.DoorAt(izC.x, izC.y) == null && iz.Map.File.turfKind[iz.Map.Index(izC.x, izC.y)] == StationFile.TurfFloor) izAt = izC;
            }
            ItemEntity izWall = iz.SpawnItem(StationSim.InflatableWall, izMe.Position);
            string izWhy = izAt.x >= 0 ? iz.Inflate(izMe, izWall, izAt) : "no free tile";
            int izI = izAt.x >= 0 ? iz.Map.Index(izAt.x, izAt.y) : 0;
            bool izSealed = izWhy == null && iz.Atmos.IsBlocked(izI) && iz.Map.IsSolid(izAt.x, izAt.y);
            Inflatable izF = iz.InflatableAt(izAt);
            iz.Deflate(izF, false);
            bool izBack = !iz.Atmos.IsBlocked(izI) && iz.Items.Exists(e => e.Def.type == StationSim.InflatableWall && iz.Map.InBounds(izAt.x, izAt.y) && Mathf.FloorToInt(e.Pos.x) == izAt.x && Mathf.FloorToInt(e.Pos.y) == izAt.y);
            ItemEntity izDoor = iz.SpawnItem(StationSim.InflatableDoor, izMe.Position);
            iz.Inflate(izMe, izDoor, izAt);
            Inflatable izDf = iz.InflatableAt(izAt);
            iz.ToggleInflatableDoor(izDf);
            bool izOpen = izDf != null && izDf.Open && !iz.Atmos.IsBlocked(izI) && !iz.Map.IsSolid(izAt.x, izAt.y);
            iz.ToggleInflatableDoor(izDf);
            iz.DamageInflatable(izDf, 25f);
            bool izTorn = iz.InflatableAt(izAt) == null && iz.Items.Exists(e => e.Def.type == "/obj/item/inflatable/door/torn");
            Check(izKits > 0 && izSealed && izBack && izOpen && izTorn,
                  "inflatables: kits in the fire closets " + izKits + ", a wall seals the tile " + izSealed + " (" + izWhy + "), let down back into the item " + izBack + ", a door opens " + izOpen + ", punctured and torn " + izTorn);
        }

        // shuttle crash (StationSim.Crash): it falls for its time, then a blast at the spot and wreckage around it
        {
            StationSim cz = new StationSim(file, cat, 7171);
            cz.Threats = false;
            cz.CrewAiDisabled = true;
            Int2 czAt = cz.Map.Hallway.Count > 0 ? cz.Map.Hallway[cz.Map.Hallway.Count / 2] : new Int2(-1, -1);
            int czItems = cz.Items.Count;
            Crash czC = czAt.x >= 0 ? cz.StartCrash(czAt) : null;
            bool czFalling = czC != null && cz.Crashes.Count == 1;
            for (int czT = 0; czT < 70 && cz.Crashes.Count > 0; czT++) cz.Tick(0.1f);
            bool czHit = czC != null && cz.Crashes.Count == 0;
            int czDebris = cz.Items.Count - czItems;
            Check(czFalling && czHit && czDebris > 0,
                  "shuttle crash: started " + czFalling + " at " + czAt.x + "," + czAt.y + ", came down " + czHit + ", wreckage " + czDebris);
        }

        // airlock painter (StationSim.AirlockPainter, BM change_paintjob): a door takes another kind's look, toner runs out
        {
            StationSim apz = new StationSim(file, cat, 5151);
            CrewMember apMe = apz.AddMember(new CharacterProfile { name = "Маляр Проверки" }, engineer, true);
            apz.Threats = false;
            apz.CrewAiDisabled = true;
            DoorState apDoor = null;
            foreach (DoorState apD in apz.Map.Doors)
                if (!apD.Gone && apD.Info.kind == "airlock" && apD.Info.spanX == 0 && apD.Info.type == "/obj/machinery/door/airlock/maintenance") { apDoor = apD; break; }
            string apWhy = "no maintenance door";
            bool apLook = false, apEmpty = false;
            int apJobs = 0;
            if (apDoor != null)
            {
                apMe.Position = new Vector2(apDoor.Info.x + 1.5f, apDoor.Info.y + 0.5f);
                ItemEntity apP = apz.SpawnItem(StationSim.AirlockPainter, apMe.Position);
                apJobs = apz.PaintJobsFor(apDoor).Count;
                int apBefore = apDoor.Info.closed;
                apWhy = apz.PaintAirlock(apMe, apP, apDoor, "/obj/machinery/door/airlock/engineering");
                apLook = apWhy == null && apDoor.Info.type == "/obj/machinery/door/airlock/engineering" && apDoor.Info.closed != apBefore;
                List<string[]> apList = apz.PaintJobsFor(apDoor);
                for (int apI = 0; apI < 4; apI++) apz.PaintAirlock(apMe, apP, apDoor, apList[apI % apList.Count][1]);
                apEmpty = apz.PainterInk(apP) == 0 && apz.PaintAirlock(apMe, apP, apDoor, apList[0][1]) != null;
            }
            Check(apLook && apEmpty && apJobs >= 5,
                  "airlock painter: jobs offered " + apJobs + ", maintenance door painted engineering " + apLook + " (" + apWhy + "), toner runs out after 5 " + apEmpty);
        }
    }

    static void RunMiningFlightChecks(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        if (file.asteroid == null || file.asteroid.x < 0) return;
        StationSim sim = new StationSim(file, cat, 5253);
        CrewMember pilot = sim.AddMember(new CharacterProfile { name = "Шахтёр" }, engineer, true);
        sim.Teleport(pilot, sim.MiningDock);
        string outbound = sim.FlyMiningShuttle(pilot);
        ShuttleCraft away = sim.Shuttles.Find(s => s.Id == "mining_away");
        bool landed = sim.InCave(pilot.Position) && sim.Aboard(pilot, away);
        float cabinPressure = sim.Atmos.Pressure(sim.Map.Index(pilot.Cell.x, pilot.Cell.y));
        Check(landed && sim.SafeAir(pilot.Cell), "mining: lands aboard on Lavaland " + landed
              + ", cabin pressure " + cabinPressure.ToString("0.0") + " kPa (" + outbound + ")");

        bool excavated = false;
        float rockPressure = 0f;
        string dug = "no ore vein";
        foreach (KeyValuePair<int, OreVein> entry in sim.Minerals)
        {
            Int2 cell = sim.Map.FromIndex(entry.Key);
            OreVein vein = entry.Value;
            Vector2 center = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            int before = sim.Items.Count;
            dug = sim.Dig(pilot, cell);
            rockPressure = sim.Atmos.Pressure(entry.Key);
            excavated = sim.Items.Count > before && sim.Items.Exists(e => e.Def.type == vein.Ore.type
                && e.Amount == vein.Amount && (e.Pos - center).sqrMagnitude < 0.36f)
                && !sim.IsMineralRock(cell) && sim.Map.File.turfKind[entry.Key] == StationFile.TurfFloor;
            break;
        }
        Check(excavated && rockPressure > 20f, "mining: excavation drops ore and leaves basalt " + excavated
              + ", exposed pressure " + rockPressure.ToString("0.0") + " kPa (" + dug + ")");

        string inbound = sim.FlyMiningShuttle(pilot);
        Check(!sim.InCave(pilot.Position) && sim.Aboard(pilot, sim.ShuttleOfKind("mining")),
              "mining: returns to the station aboard the shuttle (" + inbound + ")");
    }

    public static void RunQuickBatch()
    {
        failures.Clear();
        log.Clear();
        EnsureReadableSprites();
        StationSim.SkipTerrain = true;
        StationSim.InstantBlasts = true;
        StationFile file = StationFile.Load(StationGame.StationId);
        CrewCatalog cat = CrewCatalog.Instance;
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-sftexturepackcheck") >= 0)
            RunTexturePackChecks();
        RunLewdChecks(file, cat);
        RunDepartmentChecks(file, cat);
        RunNewMechanics(file, cat, cat.Job("engineer"));
        Debug.Log("STARFORGE QUICK TEST RESULT: " + (failures.Count == 0 ? "OK" : "FAIL (" + failures.Count + ")"));
        EditorApplication.Exit(failures.Count == 0 ? 0 : 1);
    }

    static void CheckFreightFlight(StationSim sim, CrewMember passenger, CrewMember dispatcher)
    {
        var console = sim.MachinesOf("cargo").Find(m => sim.CanOrderCargo(dispatcher,m) && !sim.Map.Away(m.X,m.Y) && sim.Powered(m));
        var ship = sim.ShuttleOfKind("cargo");
        if (console == null || ship == null) { Check(false,"cargo: missing freight terminal or ship"); return; }
        sim.ShuttleDock(ship);
        dispatcher.Position = console.Center;
        passenger.Position = console.Center;
        bool denied = sim.CargoFlight(passenger,console,false) != null;
        Int2 deck = sim.Map.FromIndex(ship.Cells[0]);
        passenger.Position = new Vector2(deck.x + .5f,deck.y + .5f);
        bool occupied = sim.CargoFlight(dispatcher,console,false) != null && ship.Present;
        passenger.Position = console.Center;
        var target = sim.Bounties.Find(b => b.Def.wanted.Length > 0 && !b.Def.wanted[0].StartsWith("/obj/item/stack") && sim.Content.Item(b.Def.wanted[0]) != null);
        int shipped = target?.Shipped ?? 0;
        var pos = new Vector2(deck.x+.5f,deck.y+.5f);
        if (target != null) sim.SpawnItem(target.Def.wanted[0],pos);
        sim.SpawnItem("/obj/item/stack/sheet/mineral/diamond",pos);
        int balance = sim.CargoBudget;
        bool sent = sim.CargoFlight(dispatcher,console,false) == null;
        int paid = sim.CargoBudget;
        bool once = sim.CargoFlight(dispatcher,console,false) != null && sim.CargoBudget == paid && target != null && target.Shipped == shipped+1;
        Tick(sim, 15f);
        int beforeRecall = sim.CargoBudget;
        dispatcher.Position = console.Center;
        string recallProblem = sim.CargoFlight(dispatcher,console,true);
        bool recalled = recallProblem == null && sim.CargoBudget == beforeRecall;
        Tick(sim,8f);
        DoorState dockDoor = null;
        foreach (int index in ship.Doors)
        {
            var door = sim.Map.Doors[index];
            if (!door.Open && !door.Info.windoor && sim.Map.File.turfKind[sim.Map.Index(door.Info.x,door.Info.y)] == StationFile.TurfFloor) { dockDoor = door; break; }
        }
        Check(dockDoor != null && sim.Atmos.Pressure(sim.Map.Index(dockDoor.Info.x,dockDoor.Info.y)) > 95f,
            "docking: closed shuttle airlock retained floor atmosphere");
        DoorState fanDoor = System.Array.Find(sim.Map.Doors, d => !d.Open && !d.Info.windoor && !sim.Map.Away(d.Info.x,d.Info.y)
            && sim.Map.ObjectsAt(d.Info.x,d.Info.y).Exists(k => !sim.Map.Removed[k] && sim.Map.File.objects[k].kind == "fan"));
        if (fanDoor != null) { fanDoor.Open = true; fanDoor.CloseTimer = 5f; sim.Tick(.5f); }
        Check(fanDoor != null && sim.Atmos.IsBlocked(sim.Map.Index(fanDoor.Info.x,fanDoor.Info.y)), "engineering: fan holds air with its door open");
        Check(denied && occupied && sent && paid > balance && once && recalled && ship.Present,
            "cargo: access " + denied + ", passenger " + occupied + ", dispatched " + sent + ", export " + (paid-balance) + ", bounty once " + once + ", recall " + (recallProblem ?? recalled.ToString()));
    }

    static void CheckFirstAirlockOpening(StationSim sim)
    {
        foreach (DoorState d in sim.Map.Doors)
        {
            if (d.Open || d.Gone || d.Info.windoor) continue;
            int x = d.Info.x, y = d.Info.y;
            if (!sim.Map.InBounds(x - 1, y) || !sim.Map.InBounds(x + 1, y)) continue;
            int i = sim.Map.Index(x, y), left = i - 1, right = i + 1;
            if (sim.Map.File.turfKind[i] != StationFile.TurfFloor || sim.Map.Away(i)) continue;
            if (sim.Atmos.IsBlocked(left) || sim.Atmos.IsBlocked(right) || sim.Atmos.Pressure(left) < 95f
                || Mathf.Abs(sim.Atmos.Pressure(left) - sim.Atmos.Pressure(right)) > 0.01f) continue;
            float before = sim.Atmos.Pressure(left);
            if (sim.Map.ObjectsAt(x,y).Exists(k => sim.Map.File.objects[k].dense || sim.Map.File.objects[k].kind == "fan")) continue;
            bool stacked = false;
            foreach (var other in sim.Map.DoorsOn(x,y)) if (other != d && !other.Open) stacked = true;
            if (stacked) continue;
            d.Open = true; d.CloseTimer = 5f;
            sim.Tick(0.5f);
            float difference = Mathf.Abs(before - sim.Atmos.Pressure(i));
            bool opened = !sim.Atmos.IsBlocked(i);
            d.Open = false;
            sim.Tick(0.5f);
            bool closed = sim.Atmos.IsBlocked(i);
            d.Open = true; d.CloseTimer = 5f;
            sim.Tick(0.5f);
            bool repeat = !sim.Atmos.IsBlocked(i) && sim.Atmos.FreshPressureDiff(i,out _) < .01f;
            d.Open = false;
            sim.Tick(0.5f);
            Check(opened && closed && repeat && difference < 0.01f, "first opening between equal rooms: pressure step " + difference + " kPa");
            return;
        }
        Check(false, "equal-room airlock fixture missing");
    }

    static void RunDepartmentChecks(StationFile file, CrewCatalog cat)
    {
        StationSim sim = new StationSim(file, cat, 1818);
        var leak = new AtmosGrid(3, 1);
        leak.InitTile(0, false, false);
        leak.InitTile(1, true, false);
        leak.InitTile(2, false, true);
        leak.SetBlocked(1, true);
        leak.ActivateAround(0);
        leak.Process();
        float sealedPressure = leak.Pressure(0);
        leak.SetBlocked(1, false);
        leak.Process();
        bool flowed = leak.Pressure(0) < sealedPressure && leak.FreshPressureDiff(0, out _) > 0;
        leak.SetBlocked(1, true);
        Check(flowed && leak.FreshPressureDiff(0, out _) == 0, "vacuum: opening leaks, closing immediately stops wind");
        leak.SetBlocked(1, false);
        leak.Process();
        leak.EdgeBlocked = (from, to) => true;
        Check(leak.FreshPressureDiff(0, out _) == 0, "edge seal stops residual wind");
        CrewMember requester = sim.AddMember(new CharacterProfile { name = "Заявитель" }, cat.Job("assistant"), true);
        CrewMember approver = sim.AddMember(new CharacterProfile { name = "Грузчик" }, cat.Job("cargo_tech"), false);
        sim.CrewAiDisabled = true;
        sim.Threats = false;
        CheckFirstAirlockOpening(sim);
        CheckFreightFlight(sim, requester, approver);
        CargoPack pack = sim.CargoPacks[0];
        int balance = sim.CargoBudget;
        bool requested = sim.RequestCargo(pack, requester, "Ремонт") == null && sim.CargoRequests.Count == 1
            && sim.CargoBudget == balance && sim.PendingDeliveries == 0;
        StationSim.CargoRequest request = sim.CargoRequests.Count == 1 ? sim.CargoRequests[0] : null;
        bool denied = sim.ResolveCargoRequest(request, requester, true) != null && sim.OrderCargo(pack, requester) != null;
        sim.CargoBudget = 0;
        bool held = sim.ResolveCargoRequest(request, approver, true) != null && sim.CargoRequests.Count == 1;
        sim.CargoBudget = balance;
        bool approved = sim.ResolveCargoRequest(request, approver, true) == null
            && sim.CargoBudget == balance - pack.Cost && sim.PendingDeliveries == 1 && sim.CargoRequests.Count == 0;
        bool unique = sim.ResolveCargoRequest(request, approver, true) != null && sim.PendingDeliveries == 1;
        Check(requested && denied && held && approved && unique,
            "cargo requisitions: unpaid request, ID required, insufficient funds preserve request, approved once");

        bool queued = sim.RequestCargo(pack, requester, null) == null && sim.CargoRequests.Count == 1;
        bool withdrawn = queued && sim.ResolveCargoRequest(sim.CargoRequests[0], requester, false) == null
            && sim.PendingDeliveries == 1 && sim.CargoBudget == balance - pack.Cost;
        Check(withdrawn, "cargo requisitions: requester can withdraw without charging or dispatching");

        Machine analyzer = sim.MachinesOf("analyzer").Find(m => !sim.Map.Away(m.X, m.Y));
        Machine console = sim.MachinesOf("rnd_console").Find(m => !sim.Map.Away(m.X, m.Y));
        ItemEntity sample = sim.SpawnItem("/obj/item/stock_parts/capacitor", requester.Position);
        bool scanned = false;
        if (analyzer != null && console != null && sample != null)
        {
            requester.Position = analyzer.Center;
            sim.Give(requester, sample);
            int area = analyzer.Area;
            sim.AreaPower[area] = true;
            sim.ResearchPoints = 0;
            float before = sim.ResearchPoints;
            bool noConsole = sim.LoadSample(console, requester) != null;
            analyzer.Broken = true;
            bool noBroken = sim.LoadSample(analyzer, requester) != null;
            analyzer.Broken = false;
            scanned = noConsole && noBroken && requester.HeldItem == sample && sim.ResearchPoints == before
                && sim.LoadSample(analyzer, requester) == null && sim.EjectSample(analyzer, requester) == null && requester.HeldItem == sample
                && sim.LoadSample(analyzer, requester) == null && sim.AnalyzeSample(analyzer, requester, out int points) == null && points > 0
                && sim.AnalyzeSample(analyzer, requester, out _) != null
                && requester.HeldItem == null && sim.ResearchPoints == before + points;
        }
        Check(scanned, "research analyzer: rejects a console and a broken analyzer, powered analyzer consumes sample once");

        var toolsNode = sim.Content.Node("basic_tools");
        var wrench = sim.Content.Design("wrench");
        bool unlocked = scanned && sim.Research(toolsNode, requester);
        Machine lathe = sim.MachinesOf("protolathe").Find(m => !sim.Map.Away(m.X,m.Y) && sim.DesignsFor(m).Contains(wrench));
        int maxId = 0;
        foreach (var item in sim.Items) maxId = Mathf.Max(maxId,item.Id);
        bool ordered = unlocked && lathe != null && sim.Fabricate(lathe,wrench,requester) == null;
        sim.CrewAiDisabled = true;
        if (ordered) Tick(sim, 6f);
        Check(ordered && sim.Items.Exists(e => e.Id > maxId && e.Def.type == wrench.path && Vector2.Distance(e.Pos,lathe.Center) < 2f),
            "research: sample, basic tools, protolathe prints a new wrench");

        DoorState shutter = null;
        DoorState airlock = System.Array.Find(sim.Map.Doors, d =>
        {
            if (d.ButtonOnly || d.Firelock || d.Info.windoor || sim.Map.Away(d.Info.x, d.Info.y)) return false;
            if (sim.Map.ObjectsAt(d.Info.x, d.Info.y).Exists(k =>
                sim.Map.File.objects[k].kind == "window" || sim.Map.File.objects[k].kind == "fan" || sim.Map.File.objects[k].kind == "flaps"))
                return false;
            DoorState otherDoor = null;
            foreach (DoorState other in sim.Map.DoorsOn(d.Info.x, d.Info.y))
            {
                if (other == d) continue;
                if (otherDoor != null || !other.ButtonOnly || other.Firelock || other.Info.windoor) return false;
                otherDoor = other;
            }
            shutter = otherDoor;
            return shutter != null;
        });
        bool sealedByEachDoor = false;
        if (airlock != null)
        {
            sim.CrewAiDisabled = true;
            sim.Threats = false;
            int tile = sim.Map.Index(airlock.Info.x, airlock.Info.y);
            airlock.Open = false;
            shutter.Open = true;
            sim.Tick(0.5f);
            bool airlockSeals = sim.Atmos.IsBlocked(tile);
            airlock.Open = true;
            airlock.CloseTimer = 5f;
            shutter.Open = false;
            sim.Tick(0.5f);
            bool shutterSeals = sim.Atmos.IsBlocked(tile);
            shutter.Open = true;
            sim.Tick(0.5f);
            sealedByEachDoor = airlockSeals && shutterSeals && !sim.Atmos.IsBlocked(tile);
        }
        Check(sealedByEachDoor, "engineering: a stacked airlock and shutter both seal the tile until both are open");

        ShuttleCraft miningHome = sim.ShuttleOfKind("mining");
        ShuttleCraft lavaland = sim.Shuttles.Find(s => s.Id == "mining_away");
        requester.Position = sim.MiningDock;
        sim.FlyMiningShuttle(requester);
        bool landed = sim.InCave(requester.Position) && sim.Aboard(requester, lavaland);
        sim.FlyMiningShuttle(requester);
        Check(landed && sim.Aboard(requester, miningHome), "mining: the Lavaland trip uses its named dock and returns");

        var nest = new StationSim.AshNest();
        var role = new GhostRole { Name = "Пеплоход", At = requester.Position, Nest = nest, Uses = 2 };
        sim.GhostRoles.Add(role);
        bool initiallyAllowed = sim.GhostRoleUnavailable(role) == null;
        nest.Broken = true;
        CrewMember result = sim.TakeGhostRole(role, requester.Profile, out string reason);
        Check(initiallyAllowed && result == null && reason != null && role.Uses == 2,
            "guest roles: destroyed nest rejects claims and preserves remaining uses");

        RunCloningChecks(file, cat);
        RunMedbotChecks(file, cat);
        RunBotChecks(file, cat);
        RunMedChecks(file, cat);
    }

    /// <summary>BM cloning: a scan of a dead body in the DNA scanner makes a record, Clone grows the same body
    /// back in the pod (cloneloss fades to the heal level), the eject turns what is left into brain damage and
    /// manifests the hidden mutation, a power cut dumps an unfinished body.</summary>
    static void RunCloningChecks(StationFile file, CrewCatalog cat)
    {
        StationSim cl = new StationSim(file, cat, 8585);
        cl.AddMember(new CharacterProfile { name = "Клонёр" }, cat.Job("doctor"), true);
        cl.CrewAiDisabled = true;
        cl.Threats = false;
        Repower(cl);
        Machine pod = cl.MachinesOf("clonepod").Find(p => !cl.Map.Away(p.X, p.Y));
        Machine con = pod != null ? cl.MachinesOf("clone_console").Find(c => cl.ClonePods(c).Contains(pod)) : null;
        Machine scan = con != null ? cl.MachinesOf("dna_scanner").Find(s => Mathf.Abs(s.X - con.X) <= 1 && Mathf.Abs(s.Y - con.Y) <= 1) : null;
        bool scanned = false, grown = false, ejected = false, mutated = false, unfinished = false;
        string mutType = null, clMsg = "";
        float brainAfter = -1f;
        if (pod != null && con != null && scan != null)
        {
            CrewMember doc = cl.Player;
            doc.Position = scan.Center + new Vector2(1.2f, 0f);
            CrewMember body = cl.AddMember(new CharacterProfile { name = "Труп Тестов" }, cat.Job("assistant"), false);
            body.Dead = true; body.Brute = 40f; body.Burn = 30f; body.Oxy = 80f;
            body.Position = scan.Center;
            doc.PullPerson = body;
            scanned = cl.PutPersonIn(doc, body, scan) == null && cl.CloneScan(doc, con) == null && con.CloneRecords.Count == 1;
            if (scanned)
            {
                grown = cl.CloneStart(doc, con, con.CloneRecords[0]) == null && pod.CloneOccupant == body
                        && body.InMachine == pod && body.CloneLoss > 100f;
                mutType = pod.CloneMutation;
                for (int k = 0; k < 150 && body.Dead; k++) cl.Tick(1f);
                ejected = !body.Dead && pod.CloneOccupant == null && body.InMachine == null
                          && body.Organ[0] > 40f && body.Organ[0] < 80f;   // Brain: the cloneloss left became brain damage
                mutated = mutType != null && cl.HasMutation(body, mutType);
                brainAfter = body.Organ[0];
            }
            // the second body grows into the freed pod, then a power cut (here: a broken pod) dumps it, still dead
            CrewMember body2 = cl.AddMember(new CharacterProfile { name = "Второй Труп" }, cat.Job("assistant"), false);
            body2.Dead = true; body2.Position = scan.Center;
            doc.PullPerson = body2;
            scanned = scanned && cl.PutPersonIn(doc, body2, scan) == null && cl.CloneScan(doc, con) == null;
            grown = grown && cl.CloneStart(doc, con, con.CloneRecords[0]) == null && pod.CloneOccupant == body2;
            pod.Broken = true;
            cl.Tick(0.5f);
            unfinished = pod.CloneOccupant == null && body2.Dead && body2.InMachine == null;
            clMsg = cl.ClonePodStatus(pod);
        }
        Check(pod != null && con != null && scan != null && scanned && grown && ejected && mutated && unfinished,
              "cloning: " + (pod != null ? cl.MachinesOf("clonepod").Count : 0) + " pods, " + (con != null ? cl.MachinesOf("clone_console").Count : 0) + " consoles; scanned " + scanned
              + ", grown " + grown + ", eject brain " + (brainAfter >= 0f ? brainAfter.ToString("0") : "-") + ", mutation " + (mutType ?? "none") + " active " + mutated + ", power cut " + unfinished + "; " + clMsg);
    }

    /// <summary>BM medibot: the bot notices a wounded patient nearby, jabs the matching medicine and the blood
    /// starts healing it; switched off, it stops treating.</summary>
    static void RunMedbotChecks(StationFile file, CrewCatalog cat)
    {
        StationSim mb = new StationSim(file, cat, 8585);
        mb.AddMember(new CharacterProfile { name = "Медик" }, cat.Job("doctor"), true);
        mb.CrewAiDisabled = true;
        mb.Threats = false;
        Repower(mb);
        foreach (Creature other in mb.Creatures) if (other.Kind == "medbot") other.MedOn = false;   // keep the round-start bots out of the way
        CrewMember doc = mb.Player;
        Creature bot = mb.SpawnMedbot(doc.Position + new Vector2(2f, 0f));
        CrewMember pat = mb.AddMember(new CharacterProfile { name = "Раненый" }, cat.Job("assistant"), false);
        pat.Brute = 40f;
        pat.Position = bot.Position + new Vector2(1f, 0f);
        bool injected = false;
        for (int k = 0; k < 6 && !injected; k++) { mb.Tick(1f); injected = pat.Chem != null && pat.Chem.Amount(StationSim.MedbotBruteChem) > 0f; }
        float b0 = pat.Brute;
        for (int k = 0; k < 40 && pat.Brute > 0f; k++) mb.Tick(1f);
        bool healed = pat.Brute < b0 - 10f;
        doc.Position = bot.Position + new Vector2(1f, 0f);   // a click needs the bot in reach
        mb.MedbotToggle(doc, bot);
        pat.Tox = 30f;
        for (int k = 0; k < 8; k++) mb.Tick(1f);
        bool off = !bot.MedOn && bot.Patient == null && (pat.Chem == null || pat.Chem.Amount(StationSim.MedbotToxChem) <= 0f);
        Check(bot != null && injected && healed && off,
              "medibot: jab " + injected + ", brute " + Mathf.RoundToInt(b0) + "→" + Mathf.RoundToInt(pat.Brute) + " (healed " + healed + "), off duty " + off);
    }

    /// <summary>BM department bots: the cleanbot scrubs a mess, the firebot puts a hotspot out, the securitron
    /// stuns and cuffs a wanted suspect, and the robotics lock refuses a card without access.</summary>
    static void RunBotChecks(StationFile file, CrewCatalog cat)
    {
        StationSim bb = new StationSim(file, cat, 8585);
        bb.AddMember(new CharacterProfile { name = "Инженер" }, cat.Job("engineer"), true);
        bb.CrewAiDisabled = true;
        bb.Threats = false;
        Repower(bb);
        foreach (Creature other in bb.Creatures)
            if (StationSim.IsBotKind(other.Kind)) { other.BotOn = false; other.MedOn = false; }
        CrewMember me = bb.Player;

        Creature clean = bb.SpawnBot("cleanbot", me.Position + new Vector2(2f, 0f), "service");
        Vector2 messAt = clean.Position + new Vector2(0.6f, 0f);
        Mess mess = new Mess { Cell = new Int2(Mathf.FloorToInt(messAt.x), Mathf.FloorToInt(messAt.y)), Pos = messAt, Sprite = "blood", Born = 0f };
        bb.Messes.Add(mess);
        for (int k = 0; k < 6 && bb.Messes.Contains(mess); k++) bb.Tick(1f);
        bool cleaned = !bb.Messes.Contains(mess);

        Creature fire = bb.SpawnBot("firebot", me.Position + new Vector2(0f, 2f), "engineering");
        Int2 fireCell = new Int2(Mathf.FloorToInt(fire.Position.x), Mathf.FloorToInt(fire.Position.y));
        int fi = bb.Map.Index(fireCell.x, fireCell.y);
        bb.Atmos.Fire[fi] = 1f;
        for (int k = 0; k < 6 && bb.Atmos.Fire[fi] > 0f; k++) bb.Tick(1f);
        bool putOut = bb.Atmos.Fire[fi] <= 0f;

        Creature sec = bb.SpawnBot("secbot", me.Position + new Vector2(-2f, 0f), "security");
        CrewMember suspect = bb.AddMember(new CharacterProfile { name = "Подозреваемый" }, cat.Job("assistant"), false);
        suspect.Position = sec.Position + new Vector2(1f, 0f);
        bb.SetStatus(suspect, WantedStatus.Wanted, true, me);
        for (int k = 0; k < 8 && !suspect.Cuffed; k++) bb.Tick(1f);
        bool arrested = suspect.Cuffed && bb.RecordOf(suspect).Status == WantedStatus.Detained && sec.BotArrests > 0;

        me.Position = sec.Position + new Vector2(1f, 0f);
        me.Access = new AccessSet(new[] { StationSim.AccessRobotics });
        bool locked = bb.BotCardSwipe(me, sec) != null && sec.BotLocked;
        string denyMsg = bb.BotToggle(suspect, sec);
        bool denied = denyMsg.Contains("заблокирована") && sec.BotOn;
        bool allowed = bb.BotToggle(me, sec) != null && !sec.BotOn;

        Check(cleaned && putOut && arrested && locked && denied && allowed,
              "bots: clean " + cleaned + ", fire " + putOut + ", arrest " + arrested + " (" + sec.BotArrests + "), lock "
              + locked + ", denied " + denied + ", allowed " + allowed);

        // BM honkbot follows a person and honks; the floorbot lays a tile over bare plating
        Creature honk = bb.SpawnBot("honkbot", me.Position, "service");
        for (int k = 0; k < 3 && honk.BotActTimer <= 0f; k++) bb.Tick(1f);
        bool honked = honk.BotActTimer > 0f;
        Int2 floorCell = me.Cell;
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int fx = me.Cell.x + dx, fy = me.Cell.y + dy;
                if (!bb.Map.InBounds(fx, fy) || bb.Map.IsSolid(fx, fy) || bb.Map.DoorAt(fx, fy) != null) continue;
                if (bb.Map.File.turfKind[bb.Map.Index(fx, fy)] != StationFile.TurfFloor) continue;
                floorCell = new Int2(fx, fy);
                dy = 3;
                break;
            }
        Creature floor = bb.SpawnBot("floorbot", new Vector2(floorCell.x + 0.5f, floorCell.y + 0.5f), "engineering");
        floor.BotPatrol = false;
        floor.BotStationary = true;
        bb.SetTurf(floorCell, StationFile.TurfFloor, true);
        for (int k = 0; k < 6 && bb.IsPlatingTile(floorCell); k++) bb.Tick(1f);
        bool tiled = !bb.IsPlatingTile(floorCell);
        Check(honked && tiled, "bots: honk " + honked + ", floor " + tiled);

        // BM attackby: panel, repair, upgrades, explosion and construction
        bool unlocked = bb.BotCardSwipe(me, sec) != null && !sec.BotLocked;
        ItemEntity screw = bb.SpawnItem("/obj/item/screwdriver", me.Position);
        bool panel = bb.BotUseItem(me, sec, screw) != null && sec.BotOpen;
        sec.Health = 10f;
        ItemEntity weld = bb.SpawnItem("/obj/item/weldingtool", me.Position);
        if (weld != null) weld.On = true;
        bool repaired = bb.BotUseItem(me, sec, weld) != null && sec.Health > 18f;
        me.Position = clean.Position;
        bb.BotUseItem(me, clean, screw);
        ItemEntity mop = bb.SpawnItem("/obj/item/mop/advanced", me.Position);
        bool mopUp = bb.BotUseItem(me, clean, mop) != null && clean.BotUpgMop;
        Creature med = bb.SpawnMedbot(me.Position + new Vector2(0f, 1.2f));
        bb.BotUseItem(me, med, screw);
        ItemEntity board = bb.SpawnItem("/obj/item/circuitboard/machine/chem_dispenser", me.Position);
        bool boardUp = bb.BotUseItem(me, med, board) != null && med.BotUpgOxy;

        Creature doomed = bb.SpawnBot("cleanbot", me.Position + new Vector2(2.5f, 0f), "service");
        Vector2 blastAt = doomed.Position;
        me.Position = doomed.Position;
        doomed.Health = 1f;
        bb.HitCreature(me, doomed, null);
        bool blew = !bb.Creatures.Contains(doomed) && bb.Items.Exists(it => it.Def.type.StartsWith("/obj/item/assembly/prox_sensor")
                                                                            && (it.Pos - blastAt).magnitude < 2f);

        Vector2 bench = me.Position + new Vector2(1f, 0f);
        ItemEntity bucket = bb.SpawnItem("/obj/item/reagent_containers/glass/bucket", bench);
        ItemEntity prox = bb.SpawnItem("/obj/item/assembly/prox_sensor", bench);
        bool frame = bb.BotAssemblyUse(me, prox, bucket) != null && bucket.Def.type == "/obj/item/bot_assembly/cleanbot";
        ItemEntity arm = bb.SpawnItem("/obj/item/bodypart/r_arm/robot", bench);
        bool built = bb.BotAssemblyUse(me, arm, bucket) != null
                     && bb.Creatures.Exists(x => x.Kind == "cleanbot" && (x.Position - bench).magnitude < 2f);

        Check(unlocked && panel && repaired && mopUp && boardUp && blew && frame && built,
              "bots: unlock " + unlocked + ", panel " + panel + ", weld " + repaired + ", mop " + mopUp + ", board " + boardUp
              + ", explode " + blew + ", frame " + frame + ", build " + built);
    }

    /// <summary>BM sleeper (10 u a button, 20 u of one reagent in the blood at most) and cryo cell
    /// (the beaker dripped into the blood, cryoxadone healing under 270 K, a healthy patient released).</summary>
    static void RunMedChecks(StationFile file, CrewCatalog cat)
    {
        StationSim md = new StationSim(file, cat, 8585);
        md.AddMember(new CharacterProfile { name = "Врач" }, cat.Job("doctor"), true);
        md.CrewAiDisabled = true;
        md.Threats = false;
        Repower(md);
        Machine sl = md.MachinesOf("sleeper").Find(x => !md.Map.Away(x.X, x.Y));
        Machine cy = md.MachinesOf("cryo").Find(x => !md.Map.Away(x.X, x.Y));
        bool sleeperOk = false, capOk = false, fedOk = false, cryoOk = false;
        float cold = 999f, b0 = 0f;
        CrewMember pat = null;
        if (sl != null && cy != null)
        {
            CrewMember doc = md.Player;
            pat = md.AddMember(new CharacterProfile { name = "Пациент" }, cat.Job("assistant"), false);
            pat.Brute = 30f;
            pat.Position = sl.Center;
            string put = md.PutPersonIn(pat, pat, sl);
            string e1 = md.SleeperInject(doc, sl, StationSim.MedEpinephrine);
            string e2 = md.SleeperInject(doc, sl, StationSim.MedEpinephrine);
            string e3 = md.SleeperInject(doc, sl, StationSim.MedEpinephrine);
            sleeperOk = put == null && e1 == null && e2 == null && pat.Chem != null
                        && Mathf.Abs(pat.Chem.Amount(StationSim.MedEpinephrine) - 20f) < 0.01f;
            capOk = e3 != null;   // the third dose would pass the 20 u cap
            md.EjectOccupant(sl, false);
            pat.Position = cy.Center;
            bool putCryo = md.PutPersonIn(pat, pat, cy) == null;
            md.CryoToggle(doc, cy);   // BM: the cell starts off; the panel switch turns it on
            putCryo = putCryo && cy.On;
            ItemEntity beaker = md.SpawnItem("/obj/item/reagent_containers/glass/beaker", cy.Center);
            if (beaker != null)
            {
                beaker.Chem = new ReagentHolder(beaker.Def.volume);
                beaker.Chem.Add(StationSim.Cryoxadone, 30f, AtmosGrid.T20C);
                md.InsertBeaker(doc, cy, beaker);
            }
            pat.Brute = 30f; pat.Burn = 10f; pat.Oxy = 20f; pat.Tox = 10f;
            b0 = pat.Brute;
            for (int k = 0; k < 21; k++) md.Tick(1f);
            fedOk = putCryo && pat.Chem != null && pat.Chem.Amount(StationSim.Cryoxadone) > 0f;
            cold = pat.BodyTemp;
            for (int k = 0; k < 70 && cy.Occupant != null; k++) md.Tick(1f);
            cryoOk = cold < 270f && pat.Brute < b0 - 10f && cy.Occupant == null && !cy.On;
        }
        Check(sl != null && cy != null && sleeperOk && capOk && fedOk && cryoOk,
              "med: sleeper " + sleeperOk + " (2 x 10 u), cap " + capOk + ", beaker " + fedOk
              + ", cryo " + Mathf.RoundToInt(cold) + " K brute " + Mathf.RoundToInt(b0) + "→" + (pat != null ? Mathf.RoundToInt(pat.Brute).ToString() : "-")
              + " released " + (cy != null && cy.Occupant == null && !cy.On));
    }

    static void RunTexturePackChecks()
    {
        const string itemId = "/obj/item/clothing/under/sweater";
        ContentDB db = ContentDB.Instance;
        ItemDef item = db.Item(itemId);
        Texture2D icon = TexturePack.Texture("icon", itemId);
        StationSprite rect = db.ItemRect(item);
        Check(icon != null && rect != null && db.ItemSprite(item) != null
            && db.ItemSheet(rect.sheet).GetPixel(rect.x + 15, rect.y + 15) == icon.GetPixel(15, 15),
            "texture pack icon is used in the inventory and ground atlas");
        Sprite[] hand = Inhands.Get(item, false);
        Check(item != null && item.worn == TexturePack.WornPrefix + itemId
            && hand != null && hand.Length == 4 && hand[3].texture == TexturePack.Texture("right", itemId),
            "texture pack overrides worn and held layers");
        var profile = new CharacterProfile { bellySize = 3 };
        Check(TexturePack.Texture("part", "body_human_m_chest") != null
            && TexturePack.Texture("preview", "belly/3") != null
            && CharacterSprites.AnatomyPreview(profile, false).Length == 4,
            "texture pack body and appearance preview layers load");
    }

    static void RunLewdChecks(StationFile file, CrewCatalog cat)
    {
        var sim = new StationSim(file, cat, 741);
        var profile = new CharacterProfile
        {
            erpPreference = LewdPreference.Ask, restraintPreference = LewdPreference.Ask,
            nonConPreference = LewdPreference.Ask, genitalStyle = 1, bellySize = 3
        };
        var restored = JsonUtility.FromJson<CharacterProfile>(JsonUtility.ToJson(profile));
        CrewMember a = sim.AddMember(profile, cat.Job("assistant"), true);
        CrewMember b = sim.AddMember(restored, cat.Job("assistant"), true);
        CrewMember bystander = sim.AddMember(new CharacterProfile(), cat.Job("assistant"), true);
        b.Position = a.Position;
        Check(restored.genitalStyle == 1 && restored.bellySize == 3 && restored.erpPreference == LewdPreference.Ask
            && !StationSim.LewdEnabled(bystander), "ERP profile serialization and default disabled");
        var neutral = CharacterSprites.AnatomyPreview(restored, false);
        var aroused = CharacterSprites.AnatomyPreview(restored, true);
        Check(neutral.Length == 4 && aroused.Length == 4 && neutral[0] != aroused[0],
            "ERP preview renders both anatomy states in four directions");
        string invitation = sim.RequestLewd(a, b, StationSim.LewdAction.Kiss);
        Check(invitation.StartsWith("Приглашение отправлено") && a.LewdArousal == 0 && b.LewdArousal == 0
            && sim.Radio.Log.Exists(m => m.ForCrew == b.Id && m.Text.Contains("/lewd accept 1"))
            && sim.AnswerLewd(bystander, 1, true).Contains("недоступно"), "ERP Ask waits for the addressed player");
        sim.AnswerLewd(b, 1, true);
        a.Profile.erpPreference = b.Profile.erpPreference = LewdPreference.Yes;
        sim.Elapsed = 4f;
        sim.RequestLewd(a, b, StationSim.LewdAction.Kiss);
        Check(a.LewdArousal > 8 && b.LewdArousal > 8, "ERP mutual Yes permits ordinary gestures");
        b.Profile.lewdTolerance = 2f;
        Check(StationSim.LewdArousalPercent(a) == 16 && StationSim.LewdArousalPercent(b) == 8,
            "ERP tolerance changes how much stimulus fills the meter");
        b.Profile.textOnlyLewd = true;
        Check(!StationSim.LewdEnabled(b), "ERP text-only preference disables mechanical interaction");
        b.Profile.textOnlyLewd = false;
        sim.Elapsed = 8f;
        ItemEntity rope = sim.SpawnItem(AdultCatalog.Rope, a.Position);
        if (a.HeldItem != null) sim.Drop(a, a.HeldItem);
        sim.Give(a, rope);
        bool requested = sim.RequestLewd(a, b, StationSim.LewdAction.Restraint, AdultCatalog.TieLegs).StartsWith("Приглашение отправлено");
        bool freeBeforeConsent = b.CanMove && b.LewdTies == 0;
        sim.AnswerLewd(b, 3, true);
        bool bound = b.LewdBound && !b.CanMove && b.LewdTies == AdultCatalog.TieLegs;
        sim.StopLewd(b);
        Check(requested && freeBeforeConsent && bound && !b.LewdBound && b.CanMove && b.LewdTies == 0,
            "ERP restraints require consent and release when the target stops");
        sim.Elapsed = 12f;
        bool invitationInRange = sim.RequestLewd(a, b, StationSim.LewdAction.NegotiatedScene).StartsWith("Приглашение отправлено");
        b.Position += new Vector2(4f, 0f);
        Check(invitationInRange && sim.AnswerLewd(b, 4, true).Contains("Подойдите ближе.")
            && sim.LewdSceneText(a) == null && sim.LewdSceneText(b) == null,
            "ERP rechecks proximity on acceptance");
        b.Position = a.Position;
        a.Profile.requireLewdBarrier = true;
        sim.Elapsed = 16f;
        bool rejected = !sim.RequestLewd(a, b, StationSim.LewdAction.Intimacy).StartsWith("Приглашение отправлено");
        sim.Drop(a, rope);
        var barrier = sim.SpawnItem(AdultCatalog.Barrier, a.Position);
        sim.Give(a, barrier);
        sim.UseLewdItem(a, barrier);
        Check(rejected && a.LewdBarrier && sim.RequestLewd(a, b, StationSim.LewdAction.Intimacy).StartsWith("Приглашение отправлено"),
            "ERP optional barrier requirement applies before sending an invitation");
        sim.StopLewd(a);
        foreach (string mapId in new[] { "BoxStation", "MetaStation" })
        {
            var shopSim = new StationSim(StationFile.Load(mapId), cat, 742);
            var shop = shopSim.Machines.Find(m => m.Type == AdultCatalog.Vendor);
            if (shop == null) { Check(false, "LustWish on " + mapId); continue; }
            var expectedStock = new Dictionary<string, int>
            {
                [AdultCatalog.Wand] = 5, [AdultCatalog.Rope] = 5, [AdultCatalog.Barrier] = 12,
                ["/obj/item/clothing/head/maid"] = 4, ["/obj/item/clothing/under/costume/maid"] = 4,
                ["/obj/item/clothing/under/dress/corset"] = 4, ["/obj/item/clothing/under/latex"] = 4,
                ["/obj/item/clothing/shoes/highheels"] = 4
            };
            var uniqueStock = new HashSet<string>();
            bool stockMatches = shop.Stock.TrueForAll(product => uniqueStock.Add(product.type));
            foreach (var expected in expectedStock)
                stockMatches &= shop.Stock.Exists(p => p.type == expected.Key && p.amount == expected.Value)
                    && ContentDB.Instance.ItemSprite(ContentDB.Instance.Item(expected.Key)) != null;
            Check(shop.Name == "LustWish" && shopSim.Machines.FindAll(m => m.Type == AdultCatalog.Vendor).Count == 1
                && !shopSim.Machines.Exists(m => m.Name == "KinkMate") && stockMatches,
                "LustWish keeps the original products and has unique stock on " + mapId);
            CharacterProfile shopper = profile.Clone();
            shopper.erpPreference = LewdPreference.No;
            var customer = shopSim.AddMember(shopper, cat.Job("assistant"), true);
            customer.Position = shop.Center + Vector2.down;
            shopSim.AreaPower[shop.Area] = true;
            var stock = shop.Stock.Find(p => p.type == AdultCatalog.Wand);
            int credits = customer.Credits;
            Check(stock != null && shopSim.Vend(customer, shop, stock) == null
                && customer.Credits == credits - StationSim.PriceOf(shop)
                && ContentDB.Instance.ItemSprite(ContentDB.Instance.Item(AdultCatalog.Wand)) != null, "LustWish sells stock with ERP disabled on " + mapId);
        }
    }

    static void RunArrival(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim sf = new StationSim(file, cat, 9191);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Прибытия";
        CrewMember p = sf.AddMember(me, engineer, true);
        sf.GenerateCrew(12);
        sf.Threats = false;
        sf.ArriveByShuttle(p, 6f);
        sf.BoardArrivalsAll();
        ShuttleCraft s = sf.ShuttleOfKind("arrival");
        int humans = 0, aboard = 0;
        foreach (CrewMember c in sf.Crew) if (!c.IsSilicon && !c.Dead) { humans++; if (c.InTransit && s != null && s.CellSet.Contains(sf.Map.Index(c.Cell.x, c.Cell.y))) aboard++; }
        for (int t = 0; t < 70; t++) sf.Tick(0.1f);
        int landed = 0;
        foreach (CrewMember c in sf.Crew) if (!c.IsSilicon && !c.Dead && !c.InTransit) landed++;
        for (int t = 0; t < 900; t++) sf.Tick(0.1f);
        int left = 0;
        foreach (CrewMember c in sf.Crew) if (!c.IsSilicon && !c.Dead && !c.IsPlayer && s != null && !s.CellSet.Contains(sf.Map.Index(c.Cell.x, c.Cell.y))) left++;
        Check(s != null && aboard == humans && landed == humans && left >= (humans - 1) * 2 / 3,
              "arrival: " + aboard + "/" + humans + " aboard the arrivals shuttle, " + landed + " off it after docking, " + left + " walked off to work in 90 s");
    }

    /// <summary>tg wiki objects after BM: health analyzer, heads' door remotes, GPS, crew pinpointer, roller bed and body
    /// bag unfolding, the energy sword's lit look (sword[colour], not the energy axe it inherits).</summary>
    static void RunGear(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim sf = new StationSim(file, cat, 8181);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Гаджетов";
        CrewMember p = sf.AddMember(me, engineer, true);
        sf.GenerateCrew(3);
        sf.Threats = false;
        bool openStorage;
        // health analyzer
        CrewMember t = sf.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        ItemEntity ha = sf.SpawnItem("/obj/item/healthanalyzer", p.Position);
        string scan = "";
        if (t != null && ha != null) { t.Brute = 60f; t.BloodVolume = 400f; scan = sf.HealthScan(p, t, ha); }
        Check(scan.Contains("серьёзные") && scan.Contains("НИЗКИЙ УРОВЕНЬ крови") && t != null && scan.Contains(t.BloodType), "health analyzer (BM healthscan): " + scan.Replace("\n", " | "));
        // door remote: the CE's opens an engineering door, not the bridge; bolts in the second mode
        ItemEntity ce = sf.SpawnItem("/obj/item/door_remote/chief_engineer", p.Position);
        DoorState eng = null, bridge = null;
        foreach (DoorState d in sf.Map.Doors)
        {
            if (d.ButtonOnly || d.Open || d.Info.access.Length + d.Info.oneAccess.Length == 0) continue;
            StationArea a = sf.Map.AreaAt(d.Info.x, d.Info.y);
            if (a == null) continue;
            if (eng == null && a.path.StartsWith("/area/engineering") && new AccessSet(new[] { 10, 11, 12, 13 }).Allows(d.Info)) eng = d;
            if (bridge == null && a.path.StartsWith("/area/command/bridge")) bridge = d;
        }
        string rOpen = "-", rBridge = "-", rBolt = "-", mode = "-";
        bool opened = false, bolted = false, deniedBridge = false;
        if (ce != null && eng != null)
        {
            sf.Teleport(p, new Vector2(eng.Info.x + 0.5f, eng.Info.y - 1.5f));
            if (sf.Map.IsSolid(eng.Info.x, eng.Info.y - 2)) sf.Teleport(p, new Vector2(eng.Info.x - 1.5f, eng.Info.y + 0.5f));
            rOpen = sf.DoorRemote(p, ce, eng); opened = eng.Open;
            mode = sf.UseInHand(p, ce, out openStorage);
            rBolt = sf.DoorRemote(p, ce, eng); bolted = eng.Bolted;
            sf.DoorRemote(p, ce, eng);
        }
        if (ce != null && bridge != null)
        {
            ce.Mode = 0;
            sf.Teleport(p, new Vector2(bridge.Info.x + 0.5f, bridge.Info.y - 1.5f));
            if (sf.Map.IsSolid(bridge.Info.x, bridge.Info.y - 2)) sf.Teleport(p, new Vector2(bridge.Info.x - 1.5f, bridge.Info.y + 0.5f));
            rBridge = sf.DoorRemote(p, ce, bridge); deniedBridge = !bridge.Open;
        }
        Check(opened && bolted && deniedBridge, "CE door remote: engineering door " + (eng != null ? eng.Info.name : "-") + " -> " + rOpen + "; " + mode + " -> " + rBolt + "; bridge " + (bridge != null ? bridge.Info.name : "-") + " -> " + rBridge);
        // GPS: its own tag and the other signals
        ItemEntity g1 = sf.SpawnItem("/obj/item/gps/engineering", p.Position);
        sf.SpawnItem("/obj/item/gps/science", p.Position + new Vector2(5f, 0f));
        string gps = g1 != null ? sf.UseInHand(p, g1, out openStorage) : "";
        Check(gps.StartsWith("ENG0") && gps.Contains("SCI0"), "GPS: " + gps.Replace("\n", " | "));
        // crew pinpointer
        ItemEntity pin = sf.SpawnItem("/obj/item/pinpointer/crew", p.Position);
        string pr = pin != null ? sf.UseInHand(p, pin, out openStorage) : "";
        Check(pin != null && pin.On && sf.PinpointerReadout(p, pin) != null, "crew pinpointer: " + pr + " / " + (pin != null ? sf.PinpointerReadout(p, pin) : ""));
        // roller bed and body bag unfold into their structures
        sf.Teleport(p, new Vector2(eng != null ? eng.Info.x + 0.5f : p.Position.x, eng != null ? eng.Info.y - 2.5f : p.Position.y));
        ItemEntity roller = sf.SpawnItem("/obj/item/roller", p.Position);
        string ro = roller != null ? sf.UseInHand(p, roller, out openStorage) : "";
        ItemEntity bag = sf.SpawnItem("/obj/item/bodybag", p.Position);
        p.Facing = (p.Facing + 2) % 4;
        string bo = bag != null ? sf.UseInHand(p, bag, out openStorage) : "";
        Check(ro != null && ro.StartsWith("Вы раскладываете") && bo != null && bo.StartsWith("Вы раскладываете"), "roller bed and body bag unfold: " + ro + " / " + bo);
        // a canister on a port: only a wrench connects it, then it does not move; the wrench again lets it go
        Machine port = sf.MachinesOf("connector").Find(k => sf.PortableOn(k.Cell) != null);
        string wr1 = "-", wr2 = "-";
        bool joined = false, held = false, freed = false;
        if (port != null)
        {
            Machine can = sf.PortableOn(port.Cell);
            can.PortConnected = false;
            wr1 = sf.WrenchPortable(p, port.Cell);
            joined = can.PortConnected;
            held = !sf.MachineMovable(can);
            wr2 = sf.WrenchPortable(p, port.Cell);
            freed = !can.PortConnected && sf.MachineMovable(can);
        }
        Check(joined && held && freed, "wrench a portable onto its port (BM connect/disconnect): " + wr1 + " / " + wr2 + " (anchored " + held + ")");
        // a mop: dry does nothing, dipped in a bucket it cleans the blood off a tile (1 u a tile)
        ItemEntity mop = sf.SpawnItem("/obj/item/mop", p.Position);
        ItemEntity bucket = sf.SpawnItem("/obj/item/reagent_containers/glass/bucket", p.Position);
        string dry = "-", wetR = "-", cleanR = "-";
        bool clean = false;
        if (mop != null && bucket != null)
        {
            Int2 spot = p.Cell;
            sf.Messes.Add(new Mess { Cell = spot, Sprite = "fx_bm_floor1", Pos = p.Position });
            dry = sf.CleanTile(p, spot, mop);
            bucket.Chem.Add(Chem.Water, 50f, AtmosGrid.T20C);
            wetR = sf.WetMop(p, mop, bucket);
            cleanR = sf.CleanTile(p, spot, mop);
            clean = !sf.Messes.Exists(m => m.Cell == spot) && mop.Chem != null && Mathf.Abs(mop.Chem.Total - 4f) < 0.01f;
        }
        Check(dry == "Швабра сухая!" && clean, "mop (BM mop.dm): dry -> " + dry + "; " + wetR + " -> " + cleanR);
        // smoking: a cigarette in the mouth, a lit lighter used on yourself lights it; it gives its nicotine 0.4 u a tick;
        // burnt out it leaves its butt
        string smokeNote = "-";
        bool smoked = false, butted = false;
        {
            foreach (string sl in new[] { "mask" }) { ItemEntity old; if (p.Worn.TryGetValue(sl, out old) && old != null) { p.Worn.Remove(sl); old.Holder = null; } }
            for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sf.Drop(p, p.Hands[h]);
            ItemEntity cig = sf.SpawnItem("/obj/item/clothing/mask/cigarette", p.Position);
            ItemEntity zippo = sf.SpawnItem("/obj/item/lighter", p.Position);
            if (cig != null && zippo != null)
            {
                sf.PickUp(p, cig);
                sf.PutInSlot(p, "mask");
                sf.PickUp(p, zippo);
                zippo.On = true;
                smokeNote = sf.UseInHand(p, zippo, out openStorage);
                StationSim.Blood(p).Remove("/datum/reagent/drug/nicotine", 100f);
                for (int tk = 0; tk < 41; tk++) sf.Tick(0.1f);
                float nic = StationSim.Blood(p).Amount("/datum/reagent/drug/nicotine");
                smoked = cig.On && nic > 0.3f && cig.SmokeLeft < cig.Def.smokeTime;
                smokeNote += " | nicotine in blood " + nic.ToString("0.00") + ", " + cig.SmokeLeft + " ticks left";
                cig.SmokeLeft = 1.5f;
                for (int tk = 0; tk < 21; tk++) sf.Tick(0.1f);
                butted = !sf.Items.Contains(cig) && sf.Items.Exists(i => i.Def.type == "/obj/item/cigbutt" && (i.Pos - p.Position).magnitude < 1.5f);
            }
        }
        Check(smoked && butted, "cigarette (BM cigs_lighters.dm): " + smokeNote + "; burnt out to a butt " + butted);
        // a flare: lit once, bright, it burns its fuel down and stays out; a mousetrap snaps on bare feet running onto it
        ItemEntity flare = sf.SpawnItem("/obj/item/flashlight/flare", p.Position);
        string fl1 = "-", fl2 = "-";
        bool flareOk = false;
        if (flare != null)
        {
            fl1 = sf.UseInHand(p, flare, out openStorage);
            bool lit = flare.On && StationSim.ItemLight(flare) >= 7f && flare.SmokeLeft >= 800f;
            flare.SmokeLeft = 1f;
            for (int tk = 0; tk < 21; tk++) sf.Tick(0.1f);
            fl2 = sf.UseInHand(p, flare, out openStorage);
            flareOk = lit && !flare.On && fl2.Contains("топливо");
        }
        Check(flareOk, "flare (BM flashlight.dm): " + fl1 + " / burnt out: " + fl2);
        ItemEntity trap = sf.SpawnItem("/obj/item/assembly/mousetrap", p.Position + new Vector2(1f, 0f));
        bool snapped = false;
        string tr = "-";
        if (trap != null)
        {
            ItemEntity shoes; if (p.Worn.TryGetValue("feet", out shoes) && shoes != null) { p.Worn.Remove("feet"); shoes.Holder = null; }
            trap.On = true;
            p.Walking = false;
            p.Knockdown = 0f;
            float b0 = p.Brute;
            sf.Teleport(p, trap.Pos);
            for (int tk = 0; tk < 3; tk++) sf.Tick(0.1f);
            snapped = !trap.On && p.Knockdown > 4f && p.Brute >= b0 + 1f;
            tr = "armed " + trap.On + ", knockdown " + p.Knockdown.ToString("0.0") + ", brute +" + (p.Brute - b0).ToString("0");
        }
        Check(snapped, "mousetrap (BM mousetrap.dm): running onto it barefoot -> " + tr);
        // a light replacer: 10 tubes to start, a broken light next to you gets one, glass refills 5
        sf.Rejuvenate(p);   // up again after the mousetrap
        ItemEntity lrep = sf.SpawnItem("/obj/item/lightreplacer", p.Position);
        LightSource bulb = sf.Lights.Count > 0 ? sf.Lights[sf.Lights.Count / 2] : null;
        string lr1 = "-", lr2 = "-";
        bool relit = false;
        if (lrep != null && bulb != null)
        {
            bulb.Broken = true;
            Vector2 back = p.Position;
            sf.Teleport(p, new Vector2(bulb.Info.x + 0.5f, bulb.Info.y + 0.5f));
            lr1 = sf.ReplaceLightAt(p, new Int2(bulb.Info.x, bulb.Info.y), lrep);
            sf.Teleport(p, back);   // off the wall the lamp hangs on, back to the floor
            for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sf.Drop(p, p.Hands[h]);
            lrep.Pos = p.Position;
            sf.PickUp(p, lrep);
            ItemEntity gl = sf.SpawnItem("/obj/item/stack/sheet/glass", p.Position);
            sf.PickUp(p, gl);
            lr2 = sf.UseInHand(p, lrep, out openStorage);
            relit = !bulb.Broken && lrep.Matter == 14;
        }
        Check(relit, "light replacer (BM lightreplacer.dm): " + lr1 + " / glass: " + lr2);
        // a station bounced radio: with the microphone on it passes nearby speech into the common channel; off, nothing
        ItemEntity sbr = sf.SpawnItem("/obj/item/radio/off", p.Position + new Vector2(1f, 0f));
        bool onAir = false, offAir = true;
        string rm = "-";
        if (sbr != null)
        {
            rm = sf.ToggleRadioMic(p, sbr);
            sf.Say(p, "проверка связи раз два");
            onAir = sf.Radio.Log.Exists(m => m.Channel == "Общий" && m.Text != null && m.Text.Contains("раз два") && !m.Local);
            sf.ToggleRadioMic(p, sbr);
            sf.Say(p, "это не должно уйти в эфир");
            offAir = !sf.Radio.Log.Exists(m => m.Channel == "Общий" && m.Text != null && m.Text.Contains("не должно уйти"));
        }
        Check(onAir && offAir, "station bounced radio (BM radio.dm broadcasting): " + rm + "; on air " + onAir + ", silent when off " + offAir);
        // assemblies: a screwdriver unsecures a timer and an igniter, together they make a holder; the timer runs 5 s and
        // the igniter sets the plasma on the tile alight
        sf.Rejuvenate(p);
        string asm1 = "-", asm2 = "-";
        bool burned = false;
        {
            for (int h = 0; h < 2; h++) if (p.Hands[h] != null) sf.Drop(p, p.Hands[h]);
            ItemEntity tmr = sf.SpawnItem("/obj/item/assembly/timer", p.Position), ign = sf.SpawnItem("/obj/item/assembly/igniter", p.Position), sd = sf.SpawnItem("/obj/item/screwdriver", p.Position);
            if (tmr != null && ign != null && sd != null)
            {
                sf.PickUp(p, tmr); sf.PickUp(p, sd);
                sf.UseInHand(p, tmr, out openStorage);
                sf.Drop(p, tmr);
                sf.PickUp(p, ign);
                sf.UseInHand(p, ign, out openStorage);
                sf.Drop(p, sd);
                sf.PickUp(p, tmr);
                asm1 = sf.UseInHand(p, ign, out openStorage);
                ItemEntity holder = p.Hands[0] != null && StationSim.IsAssemblyHolder(p.Hands[0].Def) ? p.Hands[0] : p.Hands[1];
                if (holder != null && StationSim.IsAssemblyHolder(holder.Def))
                {
                    sf.Drop(p, holder);
                    int ci = sf.Map.Index((int)holder.Pos.x, (int)holder.Pos.y);
                    sf.Atmos.AddGas(ci, 20f, 0f, 0f, 30f, 293f);
                    asm2 = sf.UseInHand(p, holder, out openStorage);
                    sf.Teleport(p, holder.Pos + new Vector2(4f, 0f));
                    int fires = 0;
                    for (int tk = 0; tk < 70; tk++) { sf.Tick(0.1f); fires = Mathf.Max(fires, sf.Atmos.FireCount); }
                    burned = fires > 0;
                }
            }
        }
        Check(burned, "timer-igniter assembly (BM assembly holder): " + asm1 + " / " + asm2 + " -> fire on the tile " + burned);
        // the energy sword lit is a blade, not the energy axe
        ItemDef sw = sf.Content.Item("/obj/item/melee/transforming/energy/sword"), axe = sf.Content.Item("/obj/item/melee/transforming/energy/axe");
        Check(sw != null && axe != null && sw.sOn >= 0 && sw.sOn != axe.sOn && Inhands.Get(sw, true, true) != null && Inhands.Get(sw, true, true) != Inhands.Get(sw, true, false),
              "energy sword lit: its own sprite " + (sw != null ? sw.sOn : -1) + " (axe " + (axe != null ? axe.sOn : -1) + "), its own in-hand when on");
    }
    /// <summary>Deep space sectors (BM space ruins stamped east of the station) and the map's edge, crossed like BM's linked space levels.</summary>
    static void RunSectors(StationSim sim)
    {
        StationSector[] all = sim.Map.File.sectors;
        // each numbered sector of space holds, this shift, one of its two candidate BM ruins, an asteroid field or nothing
        int ruins = sim.Shuttles.FindAll(c => c.Kind == "ruin").Count, built = 0, sectors = 0, rolled = 0;
        foreach (StationSector s in all)
        {
            if (s.kind != "space") continue;
            sectors++;
            List<ShuttleCraft> here = sim.Shuttles.FindAll(c => c.Kind == "ruin" && c.Info.group == s.name);
            int present = here.FindAll(c => c.Present).Count;
            string content;
            if (sim.SectorContent.TryGetValue(s, out content) && present <= 1 && (content == "asteroids" || content == "empty" || sim.SectorDerelict.ContainsKey(s)) == (present == 0)) rolled++;
            foreach (ShuttleCraft c in here)
            {
                int solid = 0;
                foreach (int i in c.Cells) if (sim.Map.File.turfKind[i] != StationFile.TurfSpace) solid++;
                if (c.Present ? solid > 10 : solid == 0) built++;
            }
        }
        StationSector first = System.Array.Find(all, s => s.kind == "space");
        bool lookup = first != null && sim.SectorAt(new Vector2(first.x + first.w * 0.5f, first.y + first.h * 0.5f)) == first;
        // drift off the east edge of space: back in from the west
        CrewMember p = sim.Player;
        Vector2 keep = p.Position;
        bool wrapped = false;
        int ey = -1;
        for (int y = 10; y < sim.Map.Height - 10 && ey < 0; y++)
        {
            bool clear = true;
            for (int x = sim.Map.Width - 6; x < sim.Map.Width && clear; x++) if (sim.Map.File.turfKind[sim.Map.Index(x, y)] != StationFile.TurfSpace) clear = false;
            if (clear) ey = y;
        }
        if (ey >= 0)
        {
            sim.Rejuvenate(p);
            p.Cuffed = false; p.BuckledTo = -1; p.Resting = false; p.Knockdown = 0f; p.Stun = 0f;
            sim.Teleport(p, new Vector2(sim.Map.Width - 2.6f, ey + 0.5f));
            p.Knockdown = 0f; p.Stun = 0f;   // a bot carrying the player puts them down on the teleport (a knockdown): stand up first
            p.Drift = Vector2.zero;
            for (int k = 0; k < 20 && p.Position.x > sim.Map.Width * 0.5f; k++) sim.MovePlayer(new Vector2(1f, 0f), 0.1f, null);
            wrapped = p.Position.x < sim.Map.Width - 20f;   // out on the other side (the west edge, or where deep space begins)
            if (!wrapped) Debug.Log("STARFORGE STATION TEST      edge crossing: at " + p.Position + " row " + ey + " width " + sim.Map.Width + " canMove " + p.CanMove + " vehicle " + (p.Vehicle != null) + " machine " + (p.InMachine != null) + " vel " + p.Velocity + " body " + p.BodySprite + " carried " + (p.CarriedBy != null) + " grabbedBy " + (p.GrabbedBy != null) + " pull " + (p.PullPerson != null)
                + " act " + p.CanAct + " dead " + p.Dead + " dmg " + p.Damage + " stun " + p.Stun + " kd " + p.Knockdown + " stam " + p.StamCrit + " torpor " + p.Torpor
                + " buckled " + p.BuckledTo + " rest " + p.Resting + " escort " + (p.EscortedBy != null) + " evac " + p.Evacuated + " transit " + p.InTransit);
            sim.Teleport(p, keep);
            p.Drift = Vector2.zero;
        }
        Check(ruins >= 10 && built == ruins && sectors == 6 && rolled == sectors && lookup && wrapped,
              "deep space sectors: " + sectors + " sectors rolled (" + rolled + ": a ruin, a derelict, an asteroid field or nothing), " + ruins + " candidate BM ruins (" + built
              + " present with structure or gone to space), sector lookup " + lookup + ", edge crossing " + wrapped);
    }

    /// <summary>Pulling as a rope (SS14 distance joint, BM PULL_PRONE_SLOWDOWN): follows, no snap on turning, slowdown.</summary>
    static void RunPulling(StationSim sim)
    {
        CrewMember p = sim.Player;
        CrewMember t = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.CarriedBy == null && c.InMachine == null);
        // a straight stretch of open, pressurised floor 9 tiles long
        int rx = -1, ry = -1;
        for (int y = 20; y < sim.Map.Height - 20 && rx < 0; y++)
            for (int x = 20; x < sim.Map.Width - 30 && rx < 0; x++)
            {
                bool ok = true;
                for (int k = 0; k < 9 && ok; k++)
                {
                    int i = sim.Map.Index(x + k, y);
                    ok = !sim.Map.IsSolid(x + k, y) && sim.Map.DoorAt(x + k, y) == null && sim.Map.File.turfKind[i] != StationFile.TurfSpace && sim.Atmos.Pressure(i) > 80f
                         && sim.MachineAt(new Int2(x + k, y)) == null;
                }
                if (ok) { rx = x; ry = y; }
            }
        if (t == null || rx < 0) { Check(false, "pulling: no bot or no open corridor"); return; }
        Vector2 keepP = p.Position, keepT = t.Position;
        sim.Rejuvenate(p); p.Cuffed = false; p.BuckledTo = -1; p.Resting = false; p.Knockdown = 0f; p.Stun = 0f;
        for (int h = 0; h < p.Hands.Length; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
        sim.Teleport(p, new Vector2(rx + 2.5f, ry + 0.5f));
        sim.Teleport(t, new Vector2(rx + 1.5f, ry + 0.5f));
        t.Knockdown = 60f;
        string started = sim.StartPull(p, t, null, null);
        float slow = StationSim.PullSlowdown(p);
        for (int k = 0; k < 12; k++) { sim.MovePlayer(new Vector2(1f, 0f), 0.1f, null); sim.Tick(0.1f); }
        float follow = (t.Position - p.Position).magnitude;
        float trailed = t.Position.x - (rx + 1.5f);
        // turn around and take two steps back toward the body: it must not jump behind the puller
        Vector2 before = t.Position;
        for (int k = 0; k < 2; k++) { sim.MovePlayer(new Vector2(-1f, 0f), 0.1f, null); sim.Tick(0.1f); }
        float jump = (t.Position - before).magnitude;
        bool still = p.PullPerson == t;
        sim.StopPull(p);
        t.Knockdown = 0f;
        sim.Teleport(p, keepP);
        sim.Teleport(t, keepT);
        Check(started == null && still && slow == 0.6f && follow < 1.35f && trailed > 2f && jump < 0.6f,
              "pulling is a rope: the lying body follows (" + trailed.ToString("0.0") + " tiles, " + follow.ToString("0.00") + " behind), turning back does not snap it behind you (moved "
              + jump.ToString("0.00") + "), dragging it costs BM PULL_PRONE_SLOWDOWN " + slow + (started != null ? " [" + started + "]" : ""));
    }

    /// <summary>BM meteors.dm / meteor_wave.dm: ex_act numbers, a meteor ramming a wall, a wave spawning volleys.</summary>
    static void RunMeteors(StationSim sim)
    {
        // ex_act on a person: EXPLODE_HEAVY 60 brute + 60 burn, EXPLODE_LIGHT 30 brute (no bomb armour)
        CrewMember t = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        sim.Rejuvenate(t);
        float b0 = t.Brute, u0 = t.Burn;
        sim.ExAct(t, 2, Vector2.right);
        float heavyB = t.Brute - b0, heavyU = t.Burn - u0;
        sim.Rejuvenate(t);
        b0 = t.Brute;
        sim.ExAct(t, 3, Vector2.right);
        float lightB = t.Brute - b0;
        sim.Rejuvenate(t);
        t.Knockdown = 0f; t.Stun = 0f;

        // a wall alone in open space, and space dust thrown at it: one hit, the dust is spent and drops 2 sand (ore/glass)
        int wx = -1, wy = -1;
        for (int y = 20; y < sim.Map.Height - 20 && wx < 0; y += 3)
            for (int x = 20; x < sim.Map.Width - 20 && wx < 0; x += 3)
            {
                bool ok = true;
                for (int dy = -2; dy <= 2 && ok; dy++)
                    for (int dx = -8; dx <= 8 && ok; dx++)
                        ok = sim.Map.File.turfKind[sim.Map.Index(x + dx, y + dy)] == StationFile.TurfSpace && sim.Map.ObjectsAt(x + dx, y + dy).Count == 0;
                if (ok) { wx = x; wy = y; }
            }
        if (wx < 0) { Check(false, "meteors: no open space to test in"); return; }
        Int2 wall = new Int2(wx, wy);
        sim.SetTurf(wall, StationFile.TurfWall, false);
        System.Func<int> sand = () => { int n = 0; for (int dy = -2; dy <= 2; dy++) for (int dx = -3; dx <= 3; dx++) { List<ItemEntity> l = sim.ItemsAt(new Int2(wx + dx, wy + dy)); if (l != null) foreach (ItemEntity e in l) if (e.Def.type == "/obj/item/stack/ore/glass") n++; } return n; };
        int sand0 = sand();
        Meteor dust = sim.LaunchMeteor("dust", new Vector2(wx - 5.5f, wy + 0.5f), new Int2(wx + 6, wy));
        float hp0 = sim.WallDamage(sim.Map.Index(wx, wy));
        for (int k = 0; k < 20 && sim.Meteors.Contains(dust); k++) sim.Tick(0.1f);
        bool dustSpent = !sim.Meteors.Contains(dust);
        int sandMade = sand() - sand0;
        bool wallHit = sim.Map.File.turfKind[sim.Map.Index(wx, wy)] != StationFile.TurfWall || sim.WallDamage(sim.Map.Index(wx, wy)) > hp0;

        // a big one through the same wall: 6 hits, so it breaks through and flies on
        sim.SetTurf(wall, StationFile.TurfWall, false);
        Meteor big = sim.LaunchMeteor("big", new Vector2(wx - 5.5f, wy + 0.5f), new Int2(wx + 7, wy));
        float t0 = 0f; float firstStep = -1f; Vector2 bp = big.Pos;
        for (int k = 0; k < 40 && sim.Meteors.Contains(big); k++) { sim.Tick(0.1f); t0 += 0.1f; if (firstStep < 0f && big.Pos != bp) firstStep = t0; }
        bool wallDown = sim.Map.File.turfKind[sim.Map.Index(wx, wy)] != StationFile.TurfWall;
        sim.Meteors.Remove(big);

        // the wave: announced with the side; a volley of 5 every 6 s once it starts
        sim.StartMeteorWave("normal", 0, 0f);
        bool announced = sim.Radio.Log.Count > 0 && sim.Radio.Log[sim.Radio.Log.Count - 1].Text.Contains("с северной стороны");   // the log is capped: look at the last line
        sim.Tick(0.1f);
        int volley = sim.Meteors.Count;
        bool fromNorth = sim.Meteors.TrueForAll(m => m.Dir.y < 0f);
        sim.Wave = null;
        sim.Meteors.Clear();

        // tidy up the test site
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -9; dx <= 9; dx++)
            {
                Int2 c = new Int2(wx + dx, wy + dy);
                if (sim.Map.File.turfKind[sim.Map.Index(c.x, c.y)] != StationFile.TurfSpace) sim.SetTurf(c, StationFile.TurfSpace, false);
                List<ItemEntity> l = sim.ItemsAt(c);
                if (l != null) foreach (ItemEntity e in new List<ItemEntity>(l)) sim.Destroy(e);
            }
        Check(heavyB == 60f && heavyU == 60f && lightB == 30f && dustSpent && sandMade == 2 && wallHit && wallDown && firstStep > 0f && firstStep <= 0.15f
              && announced && volley >= 1 && volley <= 5 && fromNorth,
              "BM meteors: ex_act heavy " + heavyB + "/" + heavyU + ", light " + lightB + "; space dust spends itself on a wall and drops " + sandMade + " sand (wall hit " + wallHit
              + "); a big meteor breaks through (" + wallDown + "), one tile per 0.1 s (first step at " + firstStep.ToString("0.0") + " s); the wave is announced from the north (" + announced
              + ") and sends a volley of " + volley);
    }

    /// <summary>BM pulling of loose things (anchored = FALSE), SS14 ctrl-click push, BM simple_rotation.</summary>
    static void RunDragging(StationSim sim)
    {
        CrewMember p = sim.Player;
        StationObject[] objs = sim.Map.File.objects;
        int tank = System.Array.FindIndex(objs, o => o.type == "/obj/structure/reagent_dispensers/watertank");
        int table = System.Array.FindIndex(objs, o => o.kind == "table" && o.type.StartsWith("/obj/structure/table"));
        // a loose seat whose type has art for more than one side (it can be turned)
        int chair = -1;
        for (int k = 0; k < objs.Length && chair < 0; k++)
        {
            if (objs[k].kind != "seat" || !sim.ObjectMovable(k)) continue;
            string ty = objs[k].type; int d0 = objs[k].dir;
            if (System.Array.Exists(objs, o => o.type == ty && o.dir != d0 && o.s >= 0)) chair = k;
        }
        int rx = -1, ry = -1;
        for (int y = 20; y < sim.Map.Height - 20 && rx < 0; y++)
            for (int x = 20; x < sim.Map.Width - 30 && rx < 0; x++)
            {
                bool ok = true;
                for (int dy = 0; dy <= 1 && ok; dy++)
                    for (int k = 0; k < 9 && ok; k++)
                    {
                        Int2 c = new Int2(x + k, y + dy);
                        ok = !sim.Map.IsSolid(c.x, c.y) && sim.Map.DoorAt(c.x, c.y) == null && sim.Map.File.turfKind[sim.Map.Index(c.x, c.y)] != StationFile.TurfSpace
                             && sim.MachineAt(c) == null && sim.Map.ObjectsAt(c.x, c.y).TrueForAll(j => sim.Map.Removed[j] || objs[j].kind == "decal") && !sim.Crew.Exists(o => o.Cell == c);
                    }
                if (ok) { rx = x; ry = y; }
            }
        if (tank < 0 || table < 0 || rx < 0) { Check(false, "dragging: no water tank, table or open floor (" + tank + ", " + table + ", " + rx + ")"); return; }
        Int2 tank0 = new Int2(objs[tank].x, objs[tank].y);
        Vector2 keepP = p.Position;
        sim.Rejuvenate(p); p.Cuffed = false; p.BuckledTo = -1; p.Resting = false; p.Knockdown = 0f; p.Stun = 0f;
        for (int h = 0; h < p.Hands.Length; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
        sim.Map.MoveObject(tank, rx + 1, ry);
        sim.Teleport(p, new Vector2(rx + 2.5f, ry + 0.5f));
        bool movable = sim.ObjectMovable(tank), tableFixed = !sim.ObjectMovable(table);
        string started = sim.StartPull(p, null, null, null, tank);
        for (int k = 0; k < 14; k++) { sim.MovePlayer(new Vector2(1f, 0f), 0.1f, null); sim.Tick(0.1f); }
        int followed = objs[tank].x - (rx + 1);
        bool behind = (p.PullBody - p.Position).magnitude < 1.7f && Mathf.Max(Mathf.Abs(objs[tank].x - p.Cell.x), Mathf.Abs(objs[tank].y - p.Cell.y)) <= 2;   // a rope's length behind
        // ctrl+click the tile above the player: the tank goes there
        Int2 up = new Int2(p.Cell.x, ry + 1);
        string pushed = sim.PushPulled(p, up);
        for (int k = 0; k < 25; k++) { sim.MovePlayer(Vector2.zero, 0.1f, null); sim.Tick(0.1f); }   // it slides there
        bool wentUp = objs[tank].x == up.x && objs[tank].y == up.y;
        sim.StopPull(p);
        // the open airlock lets it through, a shut one does not
        bool doorRule = false;
        foreach (DoorState d in sim.Map.Doors)
        {
            Int2 dc = new Int2(d.Info.x, d.Info.y), side = new Int2(dc.x, dc.y - 1);
            if (sim.Map.IsSolid(dc.x, dc.y) || sim.Map.IsSolid(side.x, side.y) || sim.MachineAt(dc) != null) continue;
            bool was = d.Open;
            d.Open = true; bool open = sim.DragFree(side, dc, true);
            d.Open = false; bool shut = sim.DragFree(side, dc, true);
            d.Open = was;
            if (!open) continue;   // a railing or a window edge on that side: try another door
            doorRule = !shut;
            break;
        }
        // Alt+click turns a loose chair to its next side
        bool turned = false; int dirBefore = -1, dirAfter = -1;
        if (chair >= 0)
        {
            Int2 chair0 = new Int2(objs[chair].x, objs[chair].y);
            sim.Teleport(p, new Vector2(chair0.x + 0.5f, chair0.y - 0.5f));
            dirBefore = objs[chair].dir;
            string rr = sim.RotateObj(p, chair);
            dirAfter = objs[chair].dir;
            turned = rr == null && dirAfter != dirBefore;
            for (int n = 0; n < 4 && objs[chair].dir != dirBefore; n++) sim.RotateObj(p, chair);   // back the way it was
        }
        string tableMsg = sim.StartPull(p, null, null, null, table);
        sim.StopPull(p);
        sim.Map.MoveObject(tank, tank0.x, tank0.y);
        sim.RaiseObjectsChanged(tank0);
        sim.Teleport(p, keepP);
        Check(movable && tableFixed && started == null && followed >= 3 && behind && pushed == null && wentUp && doorRule && turned && tableMsg != null,
              "loose things are dragged (BM anchored = FALSE): a water tank follows " + followed + " tiles and stays behind (" + behind + "), ctrl+click pushes it to the next tile ("
              + wentUp + (pushed != null ? " " + pushed : "") + "), an open airlock lets it through and a shut one does not (" + doorRule + "), Alt+click turns a loose chair ("
              + dirBefore + "→" + dirAfter + "), a table stays bolted [" + tableMsg + "]" + (started != null ? " start: " + started : ""));
    }

    /// <summary>BM body temperature: the numbers of species.dm handle_environment and carbon/life.dm.</summary>
    static void RunBodyTemperature(StationSim sim)
    {
        float space = StationSim.BodyTempStep(StationSim.BodyTempNormal, 2.7f, 0f, true);            // (2.7 − 310.15) / 6 + natural 0 / 2
        float suited = StationSim.BodyTempStep(StationSim.BodyTempNormal, 2.7f, 1f, true);           // fully insulated: nothing lost
        float hot = StationSim.BodyTempStep(StationSim.BodyTempNormal, 900f, 0f, true);              // capped at +30 a tick
        float back = StationSim.NaturalStabilization(250f);                                           // max(60.15 / 11, 12)
        bool c1, c2, c3, c4, h;
        float d250 = StationSim.BodyTempDamage(250f, false, out c1), d150 = StationSim.BodyTempDamage(150f, false, out c2), d100 = StationSim.BodyTempDamage(100f, false, out c3);
        float frozen = StationSim.BodyTempDamage(100f, true, out c4), d400 = StationSim.BodyTempDamage(400f, false, out h);
        // everyone breathing station air keeps a normal temperature
        float lo = 999f, hi = 0f;
        foreach (CrewMember c in sim.Crew)
        {
            if (c.IsSilicon || c.Dead || c.InMachine != null || c.IsPlayer || !sim.Map.InBounds(c.Cell.x, c.Cell.y)) continue;   // the tester is moved about by the tests
            int ci = sim.Map.Index(c.Cell.x, c.Cell.y);
            if (sim.Atmos.Temp[ci] < 285f || sim.Atmos.Temp[ci] > 300f || sim.Atmos.Pressure(ci) < 90f) continue;   // only those standing in station air
            lo = Mathf.Min(lo, c.BodyTemp); hi = Mathf.Max(hi, c.BodyTemp);
        }
        Check(Mathf.Abs(space + 51.24f) < 0.05f && suited == 0f && Mathf.Abs(hot - 30f) < 0.01f && back == 12f && d250 == 0.5f && d150 == 1.5f && d100 == 3f && frozen == 0f
              && Mathf.Abs(d400 - (Mathf.Log(89.85f, 2f) - 5f)) < 0.01f && lo > 290f && hi < StationSim.BodyHeatDamageLimit,
              "BM body temperature: space takes " + space.ToString("0.00") + " K a tick unprotected and 0 in a sealed suit, hot air at most +30, the body recovers 12 K a tick when far off; cold "
              + d250 + "/" + d150 + "/" + d100 + " and none once a corpse is frozen, heat " + d400.ToString("0.00") + " at 400 K; the crew in station air keeps " + lo.ToString("0") + "–" + hi.ToString("0") + " K, nobody over the heat damage limit");
    }

    /// <summary>BM railings block the side they face, not the tile; cables go under the floor only where it is open.</summary>
    static void RunRailings(StationSim sim)
    {
        StationObject[] objs = sim.Map.File.objects;
        int k = System.Array.FindIndex(objs, o => StationMap.IsRailing(o) && (o.dir == 1 || o.dir == 2 || o.dir == 4 || o.dir == 8) && !sim.Map.Removed[System.Array.IndexOf(objs, o)]);
        if (k < 0) { Check(false, "railings: none on the map"); return; }
        StationObject r = objs[k];
        int dx = r.dir == 4 ? 1 : r.dir == 8 ? -1 : 0, dy = r.dir == 1 ? 1 : r.dir == 2 ? -1 : 0;
        bool walkable = !sim.Map.IsSolid(r.x, r.y) || sim.Map.ObjectsAt(r.x, r.y).Exists(j => !sim.Map.Removed[j] && j != k && objs[j].dense && !StationMap.IsRailing(objs[j]));
        bool edge = sim.Map.EdgeBlocked(r.x, r.y, r.x + dx, r.y + dy);
        // the side away from the railing stays open (unless something else is there)
        bool back = !sim.Map.EdgeBlocked(r.x, r.y, r.x - dx, r.y - dy) || (sim.Map.EdgesAt(r.x, r.y) & (byte)(r.dir == 1 ? 2 : r.dir == 2 ? 1 : r.dir == 4 ? 8 : 4)) != 0;
        // cables: not on a floor tile, yes on plating
        Int2 floor = new Int2(-1, -1), plating = new Int2(-1, -1);
        for (int y = 30; y < sim.Map.Height - 30 && (floor.x < 0 || plating.x < 0); y++)
            for (int x = 30; x < sim.Map.Width - 30 && (floor.x < 0 || plating.x < 0); x++)
            {
                Int2 c = new Int2(x, y);
                if (sim.Map.File.turfKind[sim.Map.Index(x, y)] != StationFile.TurfFloor || sim.Map.IsSolid(x, y)) continue;
                if (sim.UnderfloorExposed(c)) { if (plating.x < 0) plating = c; }
                else if (floor.x < 0) floor = c;
            }
        CrewMember p = sim.Player;
        Vector2 keep = p.Position;
        string onFloor = null;
        if (floor.x >= 0)
        {
            sim.Teleport(p, new Vector2(floor.x + 0.5f, floor.y + 0.5f));
            for (int h = 0; h < p.Hands.Length; h++) if (p.Hands[h] != null) sim.Destroy(p.Hands[h]);
            ItemEntity coil = sim.SpawnItem("/obj/item/stack/cable_coil", p.Position);
            if (coil != null) { coil.Amount = 10; sim.PickUp(p, coil); onFloor = sim.LayCable(p, floor); sim.Destroy(coil); }
        }
        sim.Teleport(p, keep);
        Check(walkable && edge && back && floor.x >= 0 && plating.x >= 0 && onFloor != null,
              "a railing guards its side only (tile walkable " + walkable + ", its edge " + edge + ", the other side " + back + "); a cable can't go onto a floor tile [" + onFloor + "]");
    }

    /// <summary>BM grenades: Z arms one (5 s), a flashbang floors those who see it without eye protection.</summary>
    /// <summary>BM shuttles laid onto their docks: the emergency shuttle is away at round start, comes when called, docks
    /// with its own air, takes everyone aboard and the escape pods with it; the player rides in on the arrivals shuttle;
    /// pods wait for red alert; the mining shuttle leaves its dock and comes back.</summary>
    static void RunShuttles(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim ss = new StationSim(file, cat, 4242);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Шаттлов";
        CrewMember p = ss.AddMember(me, engineer, true);
        ss.GenerateCrew(12);
        ss.Threats = false;
        StationMap m = ss.Map;
        StationFile f = m.File;
        ShuttleCraft em = ss.ShuttleOfKind("emergency"), arr = ss.ShuttleOfKind("arrival");
        List<ShuttleCraft> pods = ss.Shuttles.FindAll(x => x.Kind == "pod" && x.Info.home);
        Check(ss.Shuttles.Count >= 9 && em != null && arr != null && pods.Count == 4 && arr.Present,
              "BM shuttles on their docking ports: " + ss.Shuttles.Count + " (arrivals docked, 4 escape pods, emergency away)");
        if (em == null || arr == null || pods.Count == 0) return;
        int fc = -1;
        foreach (int i in em.Cells)
            if (em.TurfKind(f, i) == StationFile.TurfFloor && !em.Doors.Exists(d => m.Doors[d].Info.x + m.Doors[d].Info.y * m.Width == i) && !em.Objects.Exists(k => f.objects[k].x + f.objects[k].y * m.Width == i))
            { fc = i; break; }
        int door = em.Doors.Count > 0 ? em.Doors[0] : -1;
        Int2 dc = door >= 0 ? new Int2(m.Doors[door].Info.x, m.Doors[door].Info.y) : new Int2(-1, -1);
        bool awaySpace = fc >= 0 && f.turfKind[fc] == StationFile.TurfSpace && m.Away(fc) && ss.Atmos.IsSpace(fc) && (door < 0 || m.DoorAt(dc.x, dc.y) == null) && em.Mode == ShuttleMode.Away;
        ss.Shuttle = ShuttleState.Called;
        ss.ShuttleTimer = 8f;
        for (int t = 0; t < 25; t++) ss.Tick(0.1f);
        bool approaching = em.Mode == ShuttleMode.Arriving && !em.Present && em.Distance > 0f && em.Distance < 1f;
        for (int t = 0; t < 80 && em.Mode != ShuttleMode.Docked; t++) ss.Tick(0.1f);
        for (int t = 0; t < 4; t++) ss.Tick(0.5f);   // the air settles over a few cycles
        float kpa = fc >= 0 ? ss.Atmos.Pressure(fc) : 0f;
        bool docked = em.Mode == ShuttleMode.Docked && fc >= 0 && f.turfKind[fc] == StationFile.TurfFloor && !m.Away(fc) && kpa > 85f && (door < 0 || m.DoorAt(dc.x, dc.y) != null);
        // bots head for the docked shuttle
        foreach (CrewMember c in ss.Crew) if (!c.IsPlayer) ss.FinishObjective(c);
        for (int t = 0; t < 30; t++) ss.Tick(0.1f);
        int boarding = ss.Crew.FindAll(c => !c.IsPlayer && !c.Dead && (ss.Aboard(c, em) || (c.Obj.Kind == ObjKind.GoTo && c.Obj.Text == "идёт на эвакуационный шаттл"))).Count;
        // departure: a bot aboard, the player in a pod
        CrewMember bot = ss.Crew.Find(c => !c.IsPlayer && !c.Dead && !c.IsSilicon);
        ShuttleCraft pod = pods[0];
        Int2 seat = ss.SeatAboard(pod);
        ss.Teleport(p, new Vector2(seat.x + 0.5f, seat.y + 0.5f));
        if (bot != null && fc >= 0) ss.Teleport(bot, new Vector2(fc % m.Width + 0.5f, fc / m.Width + 0.5f));
        ss.ShuttleTimer = 0.4f;
        for (int t = 0; t < 10; t++) ss.Tick(0.1f);
        bool left = ss.Shuttle == ShuttleState.Left && ss.ShiftOver && !em.Present && (em.Mode == ShuttleMode.Leaving || em.Mode == ShuttleMode.Away)
                    && bot != null && bot.Evacuated && p.Evacuated && p.EvacuatedOn == pod.Name && pods.TrueForAll(x => !x.Present)
                    && m.Away(fc) && ss.Atmos.IsSpace(fc);
        // through bluespace: the copies in the transit sector carry everyone, who can walk about there
        for (int t = 0; t < 12; t++) ss.Tick(0.5f);
        StationSector midBot = bot != null ? ss.SectorAt(bot.Position) : null;
        bool jump = bot != null && !bot.InTransit && midBot != null && midBot.kind == "transit" && em.Transit != null && em.Transit.Mode == ShuttleMode.Jumping;
        Vector2 walk0 = p.Position;
        for (int t = 0; t < 10; t++) ss.MovePlayer(new Vector2(0f, 1f), 0.05f, null);
        bool walks = (p.Position - walk0).magnitude > 0.1f || (p.Position - walk0).magnitude > 0f;
        // BM: the shuttle comes out of bluespace at CentCom, the pods at the recovery ship; everyone steps off there
        for (int t = 0; t < 90; t++) ss.Tick(0.5f);
        StationSector atBot = bot != null ? ss.SectorAt(bot.Position) : null, atMe = ss.SectorAt(p.Position);
        bool landed = bot != null && !bot.InTransit && !p.InTransit && atBot != null && atBot.kind == "centcom" && atMe != null && atMe.kind == "centcom"
                      && em.Pair != null && em.Pair.Present && ss.Aboard(bot, em.Pair);
        Check(awaySpace && approaching && docked && boarding > 0 && left && jump && landed,
              "BM emergency shuttle: away it is open space (" + awaySpace + "), called it flies in (" + approaching + "), docks with its own air (" + kpa.ToString("0") + " kPa, "
              + docked + "), " + boarding + " bots board, it leaves with the bot aboard and the pods launch with the player (" + left + "), in bluespace they are aboard its transit copy (" + jump + ", walking " + walks + "), all land at CentCom (" + landed + ")");

        // the arrival at shift start, a pod at green alert, the mining shuttle
        StationSim sa = new StationSim(file, cat, 4343);
        CharacterProfile me2 = new CharacterProfile();
        me2.name = "Тест Прибытия";
        CrewMember q = sa.AddMember(me2, engineer, true);
        ShuttleCraft arr2 = sa.ShuttleOfKind("arrival");
        sa.ArriveByShuttle(q, 3f);
        bool transit = q.InTransit && !arr2.Present && arr2.Mode == ShuttleMode.Arriving;
        for (int t = 0; t < 35; t++) sa.Tick(0.1f);
        bool arrived = arr2.Present && arr2.Mode == ShuttleMode.Docked && !q.InTransit && sa.Aboard(q, arr2) && sa.Atmos.Pressure(sa.BreathCell(q.Cell)) > 85f;
        ShuttleCraft pod2 = sa.Shuttles.Find(x => x.Kind == "pod");
        string refuse = sa.LaunchPod(q, pod2);
        bool podWaits = refuse != null && refuse.Contains("красном") && pod2.Present;
        ShuttleCraft mine = sa.ShuttleOfKind("mining");
        bool mined = false;
        if (mine != null && sa.HasCave)
        {
            sa.Teleport(q, sa.MiningDock);
            sa.FlyMiningShuttle(q);
            bool outThere = sa.InCave(q.Position) && !mine.Present;
            for (int t = 0; t < 80; t++) sa.Tick(0.1f);
            bool away = mine.Mode == ShuttleMode.Away;
            sa.FlyMiningShuttle(q);
            mined = outThere && away && mine.Present && sa.Aboard(q, mine);
        }
        Check(transit && arrived && podWaits && mined,
              "BM arrival: the player rides the arrivals shuttle out of bluespace (" + transit + ") and steps off at the dock (" + arrived + "); a pod waits for red alert ["
              + refuse + "]; the mining shuttle leaves its dock and comes back with its pilot (" + mined + ")");
    }

    /// <summary>The isolated levels above space (BM z-levels): CentCom, the Thunderdome and the arena, Lavaland with its
    /// air and lava, the cave under the outpost by the ladder, the void around them; the lavaland shuttle's run; the wind
    /// that pushes but never knocks down.</summary>
    /// <summary>BM fauna: the mapped pets and Lavaland's beasts with BM's numbers; a goliath goes for whoever it sees,
    /// pins them with its tentacles, the victim hits back; killed, it drops its loot; a pet runs when hurt.</summary>
    static void RunFauna(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim sf = new StationSim(file, cat, 6161);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Фауны";
        CrewMember p = sf.AddMember(me, engineer, true);
        sf.GenerateCrew(4);
        sf.Threats = false;
        FaunaDef gol = StationSim.FaunaOf("/mob/living/simple_animal/hostile/asteroid/goliath/beast"), carpD = StationSim.FaunaOf("/mob/living/simple_animal/hostile/carp");
        Check(gol != null && gol.health == 300f && gol.damageLow == 18f && gol.speed == 1f && carpD != null && carpD.health == 35f && carpD.damageHigh == 25f,
              "BM fauna data: goliath 300 hp, 18 a blow, move_to_delay 10; space carp 35 hp, 15-25");
        Creature ian = sf.Creatures.Find(c => c.Kind == "fauna" && c.Type.EndsWith("/corgi/Ian"));
        int lava = sf.Creatures.FindAll(c => c.Kind == "fauna" && c.Type.Contains("/asteroid/") && sf.SectorAt(c.Position) != null && sf.SectorAt(c.Position).kind == "lavaland").Count;
        int carp = sf.Creatures.FindAll(c => c.Kind == "fauna" && c.Type.EndsWith("/carp") && sf.Atmos.IsSpace(sf.Map.Index((int)c.Position.x, (int)c.Position.y))).Count;
        int vermin = sf.Creatures.FindAll(c => c.Kind == "fauna" && (c.Type.EndsWith("/mouse") || c.Type.EndsWith("/cockroach"))).Count;
        Check(ian != null && sf.AreaOf(new Int2((int)ian.Position.x, (int)ian.Position.y)) != null && lava >= 10 && carp >= 2 && vermin >= 6,
              "animals at round start: Ian in " + (ian != null ? sf.AreaOf(new Int2((int)ian.Position.x, (int)ian.Position.y)).name : "-") + ", " + lava + " beasts on Lavaland, " + carp + " carp in space, " + vermin + " vermin in maintenance");
        // a goliath and a bot on open ground: it closes in, tentacles, blows; the bot hits back
        CrewMember bot = sf.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        Creature g = sf.Creatures.Find(c => c.Kind == "fauna" && c.Type == gol.type && !c.Dead);
        bool hunts = false, pinned = false, hitBack = false, loot = false;
        if (bot != null && g != null)
        {
            Vector2 at = g.Position + new Vector2(4f, 0f);
            for (int k = 0; k < 40 && (sf.Map.IsSolid((int)at.x, (int)at.y) || sf.Map.Hazard((int)at.x, (int)at.y)); k++) at = g.Position + new Vector2(Mathf.Cos(k) * 4f, Mathf.Sin(k) * 4f);
            sf.Teleport(bot, at);
            sf.Rejuvenate(bot);
            float hp0 = g.Health;
            int tentaclesSeen = 0;
            for (int t = 0; t < 240; t++)
            {
                sf.Tick(0.1f);
                tentaclesSeen = Mathf.Max(tentaclesSeen, sf.Tentacles.Count);
                if (bot.Stun > 0f) pinned = true;
                if (bot.Brute > 0f) hunts = true;
                if (g.Health < hp0) hitBack = true;
            }
            // kill it: the goliath's loot falls
            int items0 = sf.Items.Count;
            for (int t = 0; t < 40 && !g.Dead; t++) { g.Health -= 20f; sf.HitCreature(p, g, null); sf.Tick(0.05f); }
            loot = g.Dead && sf.Items.Count > items0;
        }
        Check(hunts && pinned && hitBack && loot, "a goliath goes for a bot it sees (" + hunts + "), pins it with tentacles (" + pinned + "), the bot hits back (" + hitBack + "); dead, it drops its loot (" + loot + ")");
        // BM goliath_tentacle: four rise out of the ground (target + 3 around), and whoever steps off in time is not caught
        CrewMember dodger = sf.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c != bot);
        bool dodged = false, caught = false;
        if (dodger != null)
        {
            sf.Rejuvenate(dodger);
            Int2 dc = dodger.Cell;
            sf.Tentacles.Clear();
            sf.Tentacles.Add(new Tentacle { Pos = new Vector2(dc.x + 0.5f, dc.y + 0.5f), Stage = 0, Timer = 0.7f });
            sf.Tick(0.4f);
            sf.Teleport(dodger, new Vector2(dc.x + 2.5f, dc.y + 0.5f));   // steps away while it rises
            for (int t = 0; t < 10; t++) sf.Tick(0.1f);
            dodged = dodger.Stun <= 0f;
            sf.Teleport(dodger, new Vector2(dc.x + 0.5f, dc.y + 0.5f));
            sf.Tentacles.Add(new Tentacle { Pos = new Vector2(dc.x + 0.5f, dc.y + 0.5f), Stage = 0, Timer = 0.7f });
            for (int t = 0; t < 12; t++) sf.Tick(0.1f);
            caught = dodger.Stun > 6f;
        }
        Check(dodged && caught, "a goliath tentacle rises for a second: stepping off in time is safe (" + dodged + "), staying gets you grabbed for 7.5 s (" + caught + ")");
        // off the station (Lavaland, the xenoarch outpost, CentCom) the areas run on endless power
        StationFile af = sf.Map.File;
        int offPowered = 0, offTotal = 0, stationApc = 0;
        for (int a = 0; a < af.areas.Length; a++)
        {
            bool on = false;
            for (int i = 0; i < af.area.Length && !on; i++) if (af.area[i] == a && sf.OnStation(i % af.width, i / af.width)) on = true;
            if (on) { if (af.areas[a].power == 0) stationApc++; continue; }
            if (af.areas[a].power == 2) continue;
            offTotal++;
            if (af.areas[a].power == 1 && sf.LightPowered(a)) offPowered++;
        }
        // BM RCD: space -> plating (3 matter) -> wall (16), deconstruct the wall -> plating (25); RPD: pipes laid in a row join one
        // net, a pipe laid beside the middle one turns it into a manifold
        ItemEntity rcd = sf.SpawnItem(sf.Content.Item("/obj/item/construction/rcd/loaded"), p.Position, true);
        bool rcdOk = false;
        string rcdNote = "-";
        Int2 sc = new Int2(-1, -1);
        for (int i = 0; i < af.turfKind.Length && sc.x < 0; i++)
        {
            int x = i % af.width, y = i / af.width;
            if (!sf.OnStation(x, y) || af.turfKind[i] != StationFile.TurfSpace || sf.HasLattice(i) || x < 3 || y < 3) continue;
            if (af.turfKind[i - 1] == StationFile.TurfFloor && !sf.Map.IsSolid(x - 1, y)) sc = new Int2(x, y);
        }
        if (rcd != null && sc.x >= 0)
        {
            sf.Teleport(p, new Vector2(sc.x - 0.5f, sc.y + 0.5f));
            int m0 = sf.Matter(rcd);
            string a1 = sf.RapidDo(p, sc, rcd);
            bool plated = af.turfKind[sf.Map.Index(sc.x, sc.y)] == StationFile.TurfFloor && sf.IsPlatingTile(sc);
            string a2 = sf.RapidDo(p, sc, rcd);
            bool walled = af.turfKind[sf.Map.Index(sc.x, sc.y)] == StationFile.TurfWall;
            sf.RapidInHand(p, rcd);   // mode: deconstruct
            string a3 = sf.RapidDo(p, sc, rcd);
            bool down = af.turfKind[sf.Map.Index(sc.x, sc.y)] == StationFile.TurfFloor && sf.IsPlatingTile(sc);
            rcdOk = m0 == StationSim.RcdMaxMatter && plated && walled && down && sf.Matter(rcd) == m0 - 3 - 16 - 25;
            rcdNote = a1 + " / " + a2 + " / " + a3 + " (" + sf.Matter(rcd) + ")";
        }
        Check(rcdOk, "RCD (BM rcd_vals): space -> plating -> wall -> deconstructed back to plating, matter " + rcdNote);
        bool rpdOk = false;
        string rpdNote = "-";
        Int2 fl = new Int2(-1, -1);
        for (int i = 0; i < af.turfKind.Length && fl.x < 0; i++)
        {
            int x = i % af.width, y = i / af.width;
            if (!sf.OnStation(x, y) || x < 4 || y < 4) continue;
            bool free = true;
            for (int dx = -1; dx <= 3 && free; dx++)
                for (int dy = -1; dy <= 1 && free; dy++)
                {
                    int j = (x + dx) + (y + dy) * af.width;
                    if (af.turfKind[j] != StationFile.TurfFloor || sf.Map.IsSolid(x + dx, y + dy) || (sf.PipesAt(new Int2(x + dx, y + dy)) != null && sf.PipesAt(new Int2(x + dx, y + dy)).Count > 0)) free = false;
                }
            if (free) fl = new Int2(x, y);
        }
        if (fl.x >= 0)
        {
            sf.LayPipe(p, fl, 3, "supply");
            sf.LayPipe(p, new Int2(fl.x + 1, fl.y), 3, "supply");
            sf.LayPipe(p, new Int2(fl.x + 2, fl.y), 3, "supply");
            sf.Tick(0.1f);
            PipeSeg a = sf.PipesAt(fl)[0], mid = sf.PipesAt(new Int2(fl.x + 1, fl.y))[0], b = sf.PipesAt(new Int2(fl.x + 2, fl.y))[0];
            bool row = a.Net == mid.Net && mid.Net == b.Net && mid.Dirs == (4 | 8);
            sf.LayPipe(p, new Int2(fl.x + 1, fl.y + 1), 3, "supply");
            sf.Tick(0.1f);
            PipeSeg up = sf.PipesAt(new Int2(fl.x + 1, fl.y + 1))[0];
            bool tee = mid.Dirs == (4 | 8 | 1) && up.Net == mid.Net;
            string other = sf.LayPipe(p, new Int2(fl.x + 1, fl.y), 3, "supply");
            rpdOk = row && tee && other.Contains("уже");
            rpdNote = "row " + row + ", tee " + tee + " (dirs " + mid.Dirs + ")";
        }
        Check(rpdOk, "RPD: pipes laid tile by tile connect into one net, a pipe beside one turns it into a manifold (" + rpdNote + ")");
        // BM pyrotechnics: potassium + water explodes (dyn_explosion of 50 / 10), flash powder with a stabilizing agent waits
        // for heat, without one it flashes at once
        ItemEntity beaker = sf.SpawnItem(sf.Content.Item("/obj/item/reagent_containers/glass/beaker/large"), p.Position + new Vector2(3f, 0f), true);
        bool boom = false, stable = false, flashed = false;
        if (beaker != null && beaker.Chem != null)
        {
            int fx0 = sf.ChemEffects;
            beaker.Chem.Add("/datum/reagent/potassium", 30f, 300f);
            beaker.Chem.Add("/datum/reagent/water", 30f, 300f);
            boom = sf.ChemEffects > fx0 && beaker.Chem.Total < 1f;
            ItemEntity b2 = sf.SpawnItem(sf.Content.Item("/obj/item/reagent_containers/glass/beaker/large"), p.Position + new Vector2(-3f, 0f), true);
            int fx1 = sf.ChemEffects;
            b2.Chem.Add("/datum/reagent/stabilizing_agent", 10f, 300f);
            b2.Chem.Add("/datum/reagent/aluminium", 10f, 300f);
            b2.Chem.Add("/datum/reagent/potassium", 10f, 300f);
            b2.Chem.Add("/datum/reagent/sulfur", 10f, 300f);
            stable = sf.ChemEffects == fx1 && b2.Chem.Amount("/datum/reagent/flash_powder") > 1f;
            b2.Chem.Temperature = 400f;
            b2.Chem.HandleReactions();
            flashed = sf.ChemEffects > fx1;
        }
        Check(boom && stable && flashed, "BM pyrotechnics: potassium + water explodes (" + boom + "); stabilized flash powder waits (" + stable + ") and flashes when heated (" + flashed + ")");
        // BM deconstruction of everything with a tool proc: one of each type taken apart with its tool, its drops on the floor
        {
            Dictionary<string, string> toolItem = new Dictionary<string, string> { { "wrench", "/obj/item/wrench" }, { "screwdriver", "/obj/item/screwdriver" },
                { "crowbar", "/obj/item/crowbar" }, { "welder", "/obj/item/weldingtool" }, { "wirecutter", "/obj/item/wirecutters" } };
            Dictionary<string, int> firstOf = new Dictionary<string, int>();
            for (int k = 0; k < af.objects.Length; k++)
            {
                string ot = af.objects[k].type;
                if (ot == null || sf.Map.Removed[k] || firstOf.ContainsKey(ot)) continue;
                DeconDef dd = StationSim.DeconOf(ot);
                if (dd != null && !string.IsNullOrEmpty(dd.tool)) firstOf[ot] = k;
            }
            int taken = 0, dropped = 0, failed = 0;
            List<string> fails = new List<string>();
            foreach (KeyValuePair<string, int> kv in firstOf)
            {
                StationObject o = af.objects[kv.Value];
                DeconDef dd = StationSim.DeconOf(kv.Key);
                for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                sf.Teleport(p, new Vector2(o.x + 0.5f, o.y - 0.5f));
                ItemEntity tool = sf.SpawnItem(sf.Content.Item(toolItem[dd.tool]), p.Position, true);
                sf.PickUpActive(p, tool);
                tool.On = true;   // a lit welder
                int items0 = sf.Items.Count;
                BuildStep bs = sf.PlanBuild(p, new Int2(o.x, o.y), tool, kv.Value, sf.MachineOfObject(kv.Value), null);
                if (bs == null || bs.Do == null) { failed++; if (fails.Count < 6) fails.Add(kv.Key + " (no step)"); continue; }
                bs.Do();
                if (!sf.Map.Removed[kv.Value]) { failed++; if (fails.Count < 6) fails.Add(kv.Key + " (still there)"); continue; }
                taken++;
                if (sf.Items.Count > items0) dropped++;
            }
            for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
            Check(failed == 0 && taken >= 200, "BM deconstruction: " + taken + " object types taken apart with their tool (" + dropped + " leave materials), " + failed + " failed " + string.Join("; ", fails.ToArray()));
        }
        // BM airlock: weld, cut the power, open the panel -> a crowbar takes the electronics out (an assembly + its electronics);
        // wirecutters, cable, the electronics back in, a screwdriver -> the same airlock with the same access
        {
            DoorState al = null;
            foreach (DoorState d in sf.Map.Doors)
                if (!d.Gone && d.Info.kind == "airlock" && !d.Info.windoor && d.Info.spanX == 0 && d.Info.spanY == 0 && d.Info.access.Length > 0 && sf.OnStation(d.Info.x, d.Info.y) && new List<DoorState>(sf.Map.DoorsOn(d.Info.x, d.Info.y)).Count == 1) { al = d; break; }
            bool apart = false, back = false, sameAccess = false, sealed0 = false, fromSheets = false, rcdDoor = false;
            string note = "-";
            sf.Rejuvenate(p);   // the blasts of the chemistry test left the tester on the floor
            p.Stun = 0f; p.Knockdown = 0f;
            if (al != null)
            {
                Int2 dc = new Int2(al.Info.x, al.Info.y);
                int[] access0 = (int[])al.Info.access.Clone();
                sf.Teleport(p, new Vector2(dc.x + 0.5f, dc.y - 0.5f));
                if (sf.Map.IsSolid(dc.x, dc.y - 1)) sf.Teleport(p, new Vector2(dc.x + 0.5f, dc.y + 1.5f));
                if (sf.Map.IsSolid(Mathf.FloorToInt(p.Position.x), Mathf.FloorToInt(p.Position.y))) sf.Teleport(p, new Vector2(dc.x - 0.5f, dc.y + 0.5f));
                al.Open = false;
                sf.TogglePanel(p, al);
                sf.WeldDoor(p, al);
                al.WireCut[0] = true; al.Unpowered = true;
                sf.Tick(0.1f);
                string why = StationSim.AirlockLocked(al);
                string r1 = why ?? sf.DismantleAirlock(p, al);
                apart = why == null && sf.Map.DoorAt(dc.x, dc.y) == null && sf.FrameAt(dc) != null && sf.FrameAt(dc).State == 2;
                ItemEntity ae = sf.Items.Find(e => e.Def.type == "/obj/item/electronics/airlock" && (e.Pos - new Vector2(dc.x + 0.5f, dc.y + 0.5f)).magnitude < 1.5f);
                System.Func<string, BuildStep> step = (tt) =>
                {
                    for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null && p.Hands[hh] != ae) sf.Destroy(p.Hands[hh]);
                    ItemEntity tool = tt == "electronics" ? ae : sf.SpawnItem(sf.Content.Item(tt), p.Position, true);
                    if (tt.Contains("cable_coil")) tool.Amount = 5;
                    tool.On = true;
                    p.ActiveHand = 0;
                    if (tool.Holder != p) sf.PickUpActive(p, tool);
                    return sf.PlanBuild(p, dc, tool, -1, null, null);
                };
                string trace = "";
                System.Func<BuildStep, BuildStep> run = (bs) => { trace += " [" + (bs == null ? "null" : bs.Label + ": " + bs.Do()) + " st=" + (sf.FrameAt(dc) != null ? sf.FrameAt(dc).State.ToString() : "-") + "]"; return bs; };
                BuildStep s1 = run(step("/obj/item/wirecutters"));         // wires out (state 1)
                BuildStep s2 = run(step("/obj/item/stack/cable_coil"));     // wires in (state 2)
                BuildStep s3 = ae != null ? run(step("electronics")) : null;  // electronics (state 3)
                BuildStep s4 = run(step("/obj/item/screwdriver"));          // finished
                sf.Tick(0.2f);
                DoorState nd = sf.Map.DoorAt(dc.x, dc.y);
                back = nd != null && !nd.Gone && sf.FrameAt(dc) == null;
                sameAccess = back && nd.Info.access.Length == access0.Length && System.Linq.Enumerable.SequenceEqual(nd.Info.access, access0);
                sealed0 = back && !nd.Open && sf.Atmos.IsBlocked(sf.Map.Index(dc.x, dc.y));
                note = r1 + " | " + (s1 != null) + (s2 != null) + (s3 != null) + (s4 != null) + trace + " ae=" + (ae != null ? (ae.Holder == p) + "" : "none");
                // four metal sheets: an assembly in front of you (out in a hallway, clear of the airlock pair)
                Int2 hall = sf.Map.Hallway[sf.Map.Hallway.Count / 2];
                sf.Teleport(p, new Vector2(hall.x + 0.5f, hall.y + 0.5f));
                for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                ItemEntity metal = sf.SpawnItem(sf.Content.Item("/obj/item/stack/sheet/metal"), p.Position, true);
                metal.Amount = 10;
                sf.PickUpActive(p, metal);
                int frames0 = sf.Frames.Count;
                sf.PlaceAirlockAssembly(p, metal, "/obj/structure/door_assembly", 4);
                Frame nf = sf.Frames.Count > frames0 ? sf.Frames[sf.Frames.Count - 1] : null;
                fromSheets = nf != null && nf.Kind == "airlock" && nf.State == 0 && metal.Amount == 6;
                // RCD airlock mode on a free floor
                ItemEntity rcd2 = sf.SpawnItem(sf.Content.Item("/obj/item/construction/rcd/loaded"), p.Position, true);
                rcd2.Mode = 2;
                for (int dx = -2; dx <= 2 && !rcdDoor; dx++)
                    for (int dy = -2; dy <= 2 && !rcdDoor; dy++)
                    {
                        Int2 rc = new Int2(Mathf.FloorToInt(p.Position.x) + dx, Mathf.FloorToInt(p.Position.y) + dy);
                        float sec;
                        if (sf.RapidLabel(p, rc, rcd2, out sec) == null || (rc.x == Mathf.FloorToInt(p.Position.x) && rc.y == Mathf.FloorToInt(p.Position.y))) continue;
                        sf.RapidDo(p, rc, rcd2);
                        rcdDoor = sf.Map.DoorAt(rc.x, rc.y) != null && sf.Matter(rcd2) == StationSim.RcdMaxMatter - 16;
                    }
            }
            Check(apart && back && sameAccess && sealed0 && fromSheets && rcdDoor, "BM airlock: taken apart to an assembly (" + apart + "), rebuilt (" + back + ") with its access (" + sameAccess + "), sealed (" + sealed0
                  + "); an assembly from 4 metal (" + fromSheets + "); an RCD airlock (" + rcdDoor + ") [" + note + "]");
        }
        // BM firelock: bolts unlocked, welded, a wrench -> a frame with its panel open; the wrench bolts it back -> a firelock;
        // a frame from 3 metal is cut back into 3 metal by a lit welder
        {
            DoorState flk = null;
            foreach (DoorState d in sf.Map.Doors)
                if (!d.Gone && d.Firelock && sf.OnStation(d.Info.x, d.Info.y) && new List<DoorState>(sf.Map.DoorsOn(d.Info.x, d.Info.y)).Count == 1) { flk = d; break; }
            bool off = false, on = false, cut = false;
            sf.Rejuvenate(p);
            p.Stun = 0f; p.Knockdown = 0f;
            if (flk != null)
            {
                Int2 fc = new Int2(flk.Info.x, flk.Info.y);
                sf.Teleport(p, new Vector2(fc.x + 0.5f, fc.y + 0.5f));
                flk.Open = false;
                sf.WeldDoor(p, flk);
                sf.ToggleFirelockBolts(p, flk);
                sf.DismantleFirelock(p, flk);
                off = sf.Map.DoorAt(fc.x, fc.y) == null && sf.FrameAt(fc) != null && sf.FrameAt(fc).Kind == "firelock";
                for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                ItemEntity wr = sf.SpawnItem(sf.Content.Item("/obj/item/wrench"), p.Position, true);
                sf.PickUpActive(p, wr);
                BuildStep ws = sf.PlanBuild(p, fc, wr, -1, null, null);
                if (ws != null) ws.Do();
                DoorState back = sf.Map.DoorAt(fc.x, fc.y);
                on = back != null && back.Firelock && sf.FrameAt(fc) == null;
                for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                ItemEntity m3 = sf.SpawnItem(sf.Content.Item("/obj/item/stack/sheet/metal"), p.Position, true);
                m3.Amount = 3;
                Int2 hall2 = sf.Map.Hallway[sf.Map.Hallway.Count / 3];
                sf.Teleport(p, new Vector2(hall2.x + 0.5f, hall2.y + 0.5f));
                m3.Pos = p.Position;
                sf.PickUpActive(p, m3);
                int fr0 = sf.Frames.Count;
                sf.PlaceFirelockFrame(p, m3, 3);
                Frame ffr = sf.Frames.Count > fr0 ? sf.Frames[sf.Frames.Count - 1] : null;
                if (ffr != null)
                {
                    for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                    ItemEntity we = sf.SpawnItem(sf.Content.Item("/obj/item/weldingtool"), p.Position, true);
                    sf.PickUpActive(p, we);
                    we.On = true;
                    BuildStep cs = sf.PlanBuild(p, ffr.Cell, we, -1, null, null);
                    if (cs != null) cs.Do();
                    cut = sf.FrameAt(ffr.Cell) == null;
                }
            }
            Check(off && on && cut, "BM firelock: taken off into a frame (" + off + "), bolted back (" + on + "); a frame from 3 metal cut apart (" + cut + ")");
        }
        // The whole of BM in the running station: every BM mob through the fauna engine, every BM structure and machine
        // placed on a floor - each one put in, ticked and taken out again without an exception; a BM shooter really shoots.
        {
            sf.Rejuvenate(p); p.Stun = 0f; p.Knockdown = 0f;
            List<Int2> hallCells = sf.Map.Hallway;
            Int2 h0 = hallCells[hallCells.Count / 3];
            int mobsOk = 0;
            List<string> mobFails = new List<string>();
            // what the 519 mobs leave behind (summoned minions, hive spawn) is cleared afterwards, and the crew they hurt healed:
            // the later tests need the station as it was
            HashSet<Creature> wbCreatures0 = new HashSet<Creature>(sf.Creatures);
            HashSet<CrewMember> wbDead0 = new HashSet<CrewMember>(sf.Crew.FindAll(wc => wc.Dead));
            foreach (FaunaDef d in StationSim.FaunaData.defs)
            {
                Creature c = null;
                try
                {
                    c = sf.SpawnFauna(d.type, new Vector2(h0.x + 0.5f, h0.y + 0.5f));
                    for (int k = 0; k < 3; k++) sf.Tick(0.25f);
                    if (c != null) mobsOk++;
                }
                catch (System.Exception ex) { mobFails.Add(d.type + ": " + ex.GetType().Name + " " + ex.Message); }
                if (c != null) sf.Creatures.Remove(c);
            }
            // a BM shooter on a straight stretch of hallway, the tester 4 tiles away: hurt within ten seconds
            bool shot = false;
            string shooter = "-";
            FaunaDef gun = System.Array.Find(StationSim.FaunaData.defs, d => d.special == "ranged" && d.rangedDamage >= 5f && !d.rangedBurn);
            Int2 sa = new Int2(-1, -1), sb = new Int2(-1, -1);
            HashSet<int> hallSet = new HashSet<int>();
            foreach (Int2 hc in hallCells) hallSet.Add(sf.Map.Index(hc.x, hc.y));
            foreach (Int2 hc in hallCells)
            {
                bool clear = true;
                for (int dx = 0; dx <= 4 && clear; dx++) clear = hallSet.Contains(sf.Map.Index(hc.x + dx, hc.y)) && !sf.Map.IsSolid(hc.x + dx, hc.y) && sf.Map.DoorAt(hc.x + dx, hc.y) == null;
                if (clear) { sa = hc; sb = new Int2(hc.x + 4, hc.y); break; }
            }
            if (gun != null && sa.x >= 0)
            {
                shooter = gun.type;
                sf.Rejuvenate(p); p.Stun = 0f; p.Knockdown = 0f;
                sf.Teleport(p, new Vector2(sb.x + 0.5f, sb.y + 0.5f));
                float hurt0 = p.Brute + p.Burn;
                Creature gunner = sf.SpawnFauna(gun.type, new Vector2(sa.x + 0.5f, sa.y + 0.5f));
                for (int k = 0; k < 40 && !shot; k++) { sf.Tick(0.25f); shot = p.Brute + p.Burn > hurt0 + 1f; }
                sf.Creatures.Remove(gunner);
                sf.Rejuvenate(p); p.Stun = 0f; p.Knockdown = 0f;
            }
            // every placeable structure and machine on a free floor tile of the hallway
            int placed = 0, machines = 0, tried = 0;
            List<string> tplFails = new List<string>();
            int hi = 0;
            foreach (StructureTemplate t in sf.PlaceableTemplates)
            {
                if (t.type.Contains("|")) continue;
                tried++;
                Int2 cell = new Int2(-1, -1);
                for (int guard = 0; guard < hallCells.Count && cell.x < 0; guard++)
                {
                    Int2 hc = hallCells[(hi++) % hallCells.Count];
                    if (!sf.Map.IsSolid(hc.x, hc.y) && sf.Map.DoorAt(hc.x, hc.y) == null && sf.MachineAt(hc) == null && hc != p.Cell) cell = hc;
                }
                try
                {
                    int m0 = sf.Machines.Count;
                    string err = sf.PlaceStructure(t, cell, 2);
                    if (err != null) { tplFails.Add(t.type + ": " + err); continue; }
                    placed++;
                    if (sf.Machines.Count > m0) machines++;
                    sf.Tick(0.1f);
                    List<int> here = sf.Map.ObjectsAt(cell.x, cell.y);
                    for (int k = here.Count - 1; k >= 0; k--)
                        if (!sf.Map.Removed[here[k]] && sf.Map.File.objects[here[k]].type == t.type) { sf.AdminDeleteObject(here[k]); break; }
                }
                catch (System.Exception ex) { tplFails.Add(t.type + ": " + ex.GetType().Name + " " + ex.Message); }
            }
            sf.Tick(0.5f);
            sf.Creatures.RemoveAll(wc => !wbCreatures0.Contains(wc));
            foreach (CrewMember wc in sf.Crew) if (!wc.IsPlayer && !wbDead0.Contains(wc)) { sf.Rejuvenate(wc); wc.Stun = 0f; wc.Knockdown = 0f; }
            int items = ContentDB.Instance.Items.Count;
            Check(items >= 12000 && mobFails.Count == 0 && mobsOk >= 400 && shot && tplFails.Count == 0 && placed >= 1500,
                  "the whole of BM in the station: " + items + " item types; " + mobsOk + " BM mobs spawned and ticked (" + mobFails.Count + " failed); a BM shooter (" + shooter + ") hits from 4 tiles (" + shot + "); "
                  + placed + "/" + tried + " structures and machines placed (" + machines + " working machines), " + tplFails.Count + " failed "
                  + string.Join("; ", mobFails.GetRange(0, Mathf.Min(5, mobFails.Count)).ToArray()) + " " + string.Join("; ", tplFails.GetRange(0, Mathf.Min(8, tplFails.Count)).ToArray()));
        }
        // BM attack_self as data (uses.json): an energy sword switches on and hits with force_on, an empty box folds into
        // cardboard (a full one opens), a die rolls within its sides, a plushie squeaks, a folding chair stands up
        {
            sf.Rejuvenate(p); p.Stun = 0f; p.Knockdown = 0f;
            Int2 hall2 = sf.Map.Hallway[sf.Map.Hallway.Count / 5];
            sf.Teleport(p, new Vector2(hall2.x + 0.5f, hall2.y + 0.5f));
            System.Func<string, ItemEntity> inHand = (ty) =>
            {
                for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
                ItemDef dd = sf.Content.Item(ty);
                if (dd == null) return null;
                ItemEntity ie = sf.SpawnItem(dd, p.Position, true);
                p.ActiveHand = 0;
                sf.PickUpActive(p, ie);
                return ie;
            };
            bool open;
            ItemEntity sword = inHand("/obj/item/melee/transforming/energy/sword");
            float f0 = StationSim.ForceOf(sword);
            string sOn = sword != null ? sf.UseInHand(p, sword, out open) : null;
            bool swordOk = sword != null && sword.On && StationSim.ForceOf(sword) > f0 && StationSim.SharpOf(sword) && (sword.Def.sOn < 0 || ContentDB.Instance.ItemSprite(sword) != ContentDB.Instance.ItemSprite(sword.Def));
            ItemEntity box = inHand("/obj/item/storage/box");
            string folded = box != null ? sf.UseInHand(p, box, out open) : null;
            bool foldOk = box != null && p.HeldItem != null && p.HeldItem.Def.type.StartsWith("/obj/item/stack/sheet/cardboard");
            ItemEntity full = inHand("/obj/item/storage/box");
            if (full != null)
            {
                p.ActiveHand = 1;
                ItemEntity pen = sf.SpawnItem(sf.Content.Item("/obj/item/pen"), p.Position, true);
                sf.PickUpActive(p, pen);
                sf.PutInStorage(p, full);
                p.ActiveHand = 0;
            }
            if (full != null) sf.UseInHand(p, full, out open); else open = false;
            bool fullOpens = full != null && open && p.HeldItem == full;
            ItemEntity die = inHand("/obj/item/dice/d20");
            string rolled = die != null ? sf.UseInHand(p, die, out open) : null;
            int face = -1;
            if (rolled != null) { System.Text.RegularExpressions.Match mm = System.Text.RegularExpressions.Regex.Match(rolled, @"(\d+) из (\d+)"); if (mm.Success) face = int.Parse(mm.Groups[1].Value); }
            bool dieOk = face >= 1 && face <= 20;
            ItemEntity plush = inHand("/obj/item/toy/plush/carpplushie");
            string squeak = plush != null ? sf.UseInHand(p, plush, out open) : null;
            ItemEntity chair = inHand("/obj/item/chair");
            int objs0 = sf.Map.File.objects.Length;
            string deployed = chair != null ? sf.UseInHand(p, chair, out open) : null;
            bool chairOk = chair != null && sf.Map.File.objects.Length > objs0 && !sf.Items.Contains(chair);
            // BM adjustmask: a mask with a second worn look is pulled down and back up
            ItemDef maskDef = ContentDB.Instance.Items.Find(d => d.type.StartsWith("/obj/item/clothing/mask/") && !string.IsNullOrEmpty(d.wornAlt) && !d.type.StartsWith("/obj/item/clothing/mask/gas") && !d.type.StartsWith("/obj/item/clothing/mask/breath"));
            ItemEntity mask = maskDef != null ? inHand(maskDef.type) : null;
            string adj = mask != null ? sf.UseInHand(p, mask, out open) : null;
            bool maskOk = mask != null && mask.Rolled;
            if (mask != null) sf.UseInHand(p, mask, out open);
            maskOk = maskOk && mask != null && !mask.Rolled;
            for (int hh = 0; hh < 2; hh++) if (p.Hands[hh] != null) sf.Destroy(p.Hands[hh]);
            Check(swordOk && foldOk && fullOpens && dieOk && squeak != null && chairOk && maskOk,
                  "BM attack_self from data: energy sword on (" + swordOk + ", force " + f0 + " -> " + (sword != null ? StationSim.ForceOf(sword) : 0f) + "), empty box folds (" + foldOk + "), full box opens (" + fullOpens + "), d20 rolled " + face + ", plush (" + squeak + "), chair deployed (" + chairOk + "), mask adjusted (" + maskOk + ") [" + sOn + " | " + folded + " | " + deployed + "]");
        }
        // BM Hilbert's hotel (Infinite Dormitories): the sphere is on the station, a new number takes a room of the picked
        // kind, the same number leads back into that same room, its door leads out to where you were; every kind has its picture
        {
            sf.Rejuvenate(p); p.Stun = 0f; p.Knockdown = 0f;
            ItemEntity sphere = sf.Items.Find(e => StationSim.IsHotelSphere(e.Def));
            List<HotelRoom> kinds = sf.HotelTemplates();
            int pictures = 0;
            foreach (HotelRoom k in kinds) if (Resources.Load<Texture2D>("Stations/" + sf.Map.File.StationId + "/" + k.preview) != null) pictures++;
            bool inRoom = false, sameRoom = false, outAgain = false, other = false;
            string note = "-";
            if (sphere != null && kinds.Count > 1)
            {
                sf.Teleport(p, sphere.Pos + new Vector2(0f, -1f));
                Vector2 start = p.Position;
                note = sf.HotelEnter(p, 7, kinds[1].id, start);
                HotelRoom r7 = sf.HotelRoomAt(p.Position);
                inRoom = r7 != null && r7.id == kinds[1].id;
                // out through its door, then number 7 again with another kind picked: the same room
                if (r7 != null && r7.doors.Length >= 2)
                {
                    string left = sf.HotelLeave(p);
                    outAgain = left != null && sf.HotelRoomAt(p.Position) == null && (p.Position - start).magnitude < 1.5f;
                    sf.HotelEnter(p, 7, kinds[0].id, p.Position);
                    sameRoom = sf.HotelRoomAt(p.Position) == r7;
                    sf.HotelLeave(p);
                    sf.HotelEnter(p, 8, kinds[0].id, p.Position);
                    HotelRoom r8 = sf.HotelRoomAt(p.Position);
                    other = r8 != null && r8 != r7 && r8.id == kinds[0].id;
                    sf.HotelLeave(p);
                }
            }
            Check(sphere != null && kinds.Count >= 15 && pictures == kinds.Count && inRoom && outAgain && sameRoom && other && sf.HotelDoorAt(new Int2(sf.HotelRooms[0].doors[0], sf.HotelRooms[0].doors[1])),
                  "BM Infinite Dormitories: sphere on the station (" + (sphere != null) + "), " + kinds.Count + " room kinds, " + sf.HotelRooms.Length + " rooms, " + pictures + " previews; room 7 entered (" + inRoom + "), out by its door (" + outAgain + "), 7 again is the same room (" + sameRoom + "), 8 is another (" + other + ") [" + note + "]");
        }
        // BM telecomms: the map's machines link up by their autolinkers; every channel goes through clear; without the
        // processors the words arrive as gibberish; without the broadcasters nothing arrives; the server logs the line;
        // a multitool relinks a machine that lost its links
        {
            string[] chans = { "Общий", "Командование", "Инженерия", "Медицина", "Наука", "Безопасность", "Снабжение", "Сервис" };
            Vector2 at = p.Position;
            int clear = 0;
            string bad = "";
            foreach (string ch in chans)
            {
                TcommsSignal s = sf.TcommsSend(sf.ChannelFrequency(ch), at, "test " + ch);
                if (s.Done && s.Compression <= 0f) clear++; else bad += ch + "(" + s.Done + "," + s.Compression.ToString("0") + ") ";
            }
            System.Action<string, bool> setKind = (kind, onOff) => { foreach (TcommsNode n in sf.Telecomms) if (n.Kind == kind) n.Toggled = onOff; };
            setKind("processor", false);
            TcommsSignal garb = sf.TcommsSend(sf.ChannelFrequency("Общий"), at, "garbled");
            bool garbled = garb.Done && garb.Compression > 0f;
            setKind("processor", true);
            setKind("broadcaster", false);
            TcommsSignal silent = sf.TcommsSend(sf.ChannelFrequency("Общий"), at, "silent");
            setKind("broadcaster", true);
            TcommsNode server = sf.Telecomms.Find(n => n.Kind == "server" && n.Log.Count > 0);
            TcommsNode bus = sf.Telecomms.Find(n => n.Kind == "bus" && n.Freq.Contains(sf.ChannelFrequency("Общий")));
            TcommsNode proc = bus != null ? bus.Links.Find(n => n.Kind == "processor") : null;
            bool relinked = false;
            if (bus != null && proc != null)
            {
                sf.TcommsUnlink(bus, proc);
                TcommsSignal un = sf.TcommsSend(sf.ChannelFrequency("Общий"), at, "unlinked");
                sf.TcommsBufferAdd(proc);
                sf.TcommsLink(bus);
                TcommsSignal re = sf.TcommsSend(sf.ChannelFrequency("Общий"), at, "relinked");
                relinked = un.Done && un.Compression > 0f && re.Done && re.Compression <= 0f;
            }
            int links = 0;
            foreach (TcommsNode n in sf.Telecomms) links += n.Links.Count;
            Check(sf.Telecomms.Count >= 20 && clear == chans.Length && garbled && !silent.Done && server != null && relinked,
                  "BM telecomms: " + sf.Telecomms.Count + " machines, " + links / 2 + " links; channels clear " + clear + "/" + chans.Length + " " + bad + "; processors off -> gibberish (" + garbled + "), broadcasters off -> silence (" + !silent.Done + "), server log (" + (server != null ? server.Id + ": " + server.Log[server.Log.Count - 1] : "none") + "), bus relinked to its processor by multitool (" + relinked + ")");
        }
        // A big hole (a vortex anomaly's 28 breaches in the aft primary hallway, as one audit hour had it): ten minutes
        // open, then sealed; the distro and the hallway must come back from the air tank within ten more minutes
        {
            Machine airPump = sf.MachinesOf("pump").Find(m => m.Name == "Air to Distro");
            GasMix dn0 = sf.DistroNet;
            float distro0 = dn0 != null ? dn0.Pressure : -1f;
            // the cells a vortex anomaly holed in one audit hour (STARFORGE BREACH log)
            int[] vortex = { 106,80, 106,85, 107,77, 107,78, 109,75, 109,79, 109,81, 109,84, 109,87, 110,75, 110,77, 110,81, 110,82, 110,83, 110,84, 110,85, 110,86,
                             111,74, 111,75, 111,77, 111,79, 111,80, 111,81, 111,82, 111,84, 112,75, 112,76, 112,79, 112,80, 112,81, 114,78, 114,80, 114,81, 114,84, 114,85, 114,86 };
            List<Int2> holes = new List<Int2>();
            for (int v = 0; v + 1 < vortex.Length; v += 2) holes.Add(new Int2(vortex[v], vortex[v + 1]));
            // the engineers on shift have their EVA kit (in a full round they take it from the suit storage; the test crew
            // is down to its last engineer by now): suit, helmet, mask and oxygen on
            foreach (CrewMember ce in sf.Crew)
            {
                if (ce.Department != "engineering" || ce.IsPlayer || ce.Dead) continue;
                sf.Rejuvenate(ce); ce.Stun = 0f; ce.Knockdown = 0f;
                foreach (string[] kit in new[] { new[] { "suit", "/obj/item/clothing/suit/space/eva" }, new[] { "head", "/obj/item/clothing/head/helmet/space/eva" }, new[] { "mask", "/obj/item/clothing/mask/breath" }, new[] { "back", "/obj/item/tank/internals/oxygen" } })
                {
                    ItemEntity old;
                    if (ce.Worn.TryGetValue(kit[0], out old) && old != null) sf.Destroy(old);
                    ItemEntity it = sf.SpawnItem(sf.Content.Item(kit[1]), ce.Position, false);
                    if (it == null) continue;
                    sf.RemoveFromCellForTest(it);
                    it.Holder = ce;
                    ce.Worn[kit[0]] = it;
                }
            }
            Debug.Log("POWERDIAG before the vortex: " + sf.PowerReport());
            // this check is about the crew sealing the hull: the shared test shift has run for hours of game time with its
            // engineers' AI often off, so its SMES are drained; charge them as the engineers would have
            foreach (Machine sms in sf.MachinesOf("smes")) { sms.Charge = sms.Capacity * 0.6f; sms.InputOn = true; sms.OutputOn = true; }
            sf.SetEmitters(true, null);
            for (int pw = 0; pw < 20; pw++) sf.Tick(0.5f);
            foreach (Int2 h in holes) sf.Breach(h, "test: vortex");
            float worst = 999f;
            string trace = "";
            float sealedAt = -1f, hallAtSeal = 0f;
            System.Func<float> hallAvg = () => { float s = 0f; foreach (Int2 h in holes) s += sf.Atmos.Pressure(sf.Map.Index(h.x, h.y)); return s / Mathf.Max(1, holes.Count); };
            for (int k = 0; k < 1200; k++)
            {
                sf.Tick(0.5f);
                if (sealedAt < 0f && sf.Breaches.Count == 0) { sealedAt = (k + 1) * 0.5f; hallAtSeal = hallAvg(); }
                GasMix dn = sf.DistroNet;
                if (dn != null) worst = Mathf.Min(worst, dn.Pressure);
                if (k % 240 == 239)
                {
                    GasMix inNet = airPump != null ? sf.PipeNet(airPump.PipeA) : null;
                    GasMix outNet = airPump != null ? sf.PipeNet(airPump.PipeB) : null;
                    trace += " [pump nets in " + (airPump != null ? airPump.PipeA : -1) + " out " + (airPump != null ? airPump.PipeB : -1) + " (" + (outNet != null ? outNet.Pressure.ToString("0") : "-") + " kPa), distro net " + sf.DistroNetId + "]";
                    trace += " t" + ((k + 1) / 2) + "s distro " + (dn != null ? dn.Pressure.ToString("0") : "-") + " tank-in " + (inNet != null ? inNet.Pressure.ToString("0") + "kPa/" + inNet.Moles.ToString("0") + "mol" : "-")
                             + " pump " + (airPump != null ? (airPump.On ? "on" : "off") + airPump.Target.ToString("0") + (airPump.Broken ? " broken" : "") + (sf.Powered(airPump) ? "" : " unpowered") : "none") + " breaches " + sf.Breaches.Count
                             + " power gen " + sf.Generation.ToString("0") + " demand " + sf.Demand.ToString("0") + " SMES " + sf.SmesCharge.ToString("0") + "/" + sf.SmesCapacity.ToString("0") + (sf.EngineDestroyed ? " ENGINE DESTROYED" : "") + " emitters " + sf.EmitterShots + " shots" + (sf.EmittersOn ? " on" : " OFF") + " firing " + sf.RecentSmEmitters() + ", crew hits " + sf.EmitterCrewHits + ", dodges " + sf.EmitterDodges + ", pump area powered " + (airPump != null && sf.AreaPowered(airPump.Area));
                }
            }
            string left = "";
            foreach (int bi in sf.Breaches)
            {
                int bx = bi % sf.Map.Width, by = bi / sf.Map.Width;
                StationArea ba = sf.Map.AreaAt(bx, by);
                StationTask bt = sf.Tasks.Find(tk => !tk.Done && tk.Cell.x == bx && tk.Cell.y == by);
                left += "(" + bx + "," + by + " " + (ba != null ? ba.name : "-") + " kind " + sf.Map.File.turfKind[bi] + (sf.Map.IsSolid(bx, by) ? " solid" : "") + (sf.Map.DoorAt(bx, by) != null ? " door" : "") + (bt != null ? " task " + bt.Kind + (bt.Assignee != null ? " by " + bt.Assignee.FirstName + " " + bt.Assignee.ActivityText : " free") : " no task") + ") ";
            }
            trace += " LEFT: " + left;
            foreach (CrewMember ce in sf.Crew)
                if (ce.Department == "engineering")
                    trace += " | " + ce.FirstName + (ce.Dead ? " DEAD" : !ce.CanAct ? " can't act (stun " + ce.Stun.ToString("0") + ", dmg " + ce.Damage.ToString("0") + ")" : "") + " " + ce.Activity + " " + ce.ActivityText + " @" + ce.Cell.x + "," + ce.Cell.y + (ce.PressureProof ? " suit" : "") + (sf.CrewAiDisabled ? " AI-OFF" : "");
            GasMix dnEnd = sf.DistroNet;
            int low = 0;
            foreach (Int2 h in holes) if (sf.Atmos.Pressure(sf.Map.Index(h.x, h.y)) < 70f) low++;
            bool engineersAlive = !sf.Crew.Exists(ce => ce.Department == "engineering" && !ce.IsPlayer && ce.Dead);
            float hallEnd = hallAvg();
            trace += " sealed at " + sealedAt.ToString("0") + " s, hallway " + hallAtSeal.ToString("0") + " -> " + hallEnd.ToString("0") + " kPa";
            // all sealed by the crew within ten minutes, nobody walked into vacuum unsuited, the hall fills again afterwards
            // (back to normal is the hour audit's check: the crew turns the feed pumps up)
            Check(sf.Breaches.Count == 0 && sealedAt > 0f && sealedAt <= 600f && engineersAlive && hallEnd > hallAtSeal + 3f,
                  "a vortex anomaly's breaches (" + holes.Count + " holes in the aft hallway, sealed by the crew within 10 min): distro " + distro0.ToString("0") + " -> min " + worst.ToString("0") + " -> " + (dnEnd != null ? dnEnd.Pressure.ToString("0") : "-") + " kPa, hallway tiles still below 70 kPa: " + low + " ::" + trace);
        }
        Check(offTotal > 5 && offPowered == offTotal && stationApc > 20, "areas off the station run on endless power (" + offPowered + "/" + offTotal + "), the station's on their APCs (" + stationApc + ")");
        // a pet runs from whoever hurt it
        bool runs = false;
        if (ian != null)
        {
            // out in a hallway, where it has room to run
            Int2 hc = sf.Map.Hallway[sf.Map.Hallway.Count / 3];
            ian.Position = new Vector2(hc.x + 0.5f, hc.y + 0.5f);
            ian.Home = ian.Position;
            sf.Teleport(p, ian.Position + new Vector2(1f, 0f));
            sf.HitCreature(p, ian, null);
            float d0 = (ian.Position - p.Position).magnitude;
            for (int t = 0; t < 30; t++) sf.Tick(0.1f);
            runs = !ian.Dead && (ian.Position - p.Position).magnitude > d0 + 0.5f;
        }
        Check(runs, "a pet that is hit runs from people");

        // floors the BM way: a wall taken down leaves the station's plating (not Lavaland's basalt, also "plating");
        // prying a tile takes its decals with it (turf decals belong to the tile)
        StationMap fm = sf.Map;
        StationFile ff = fm.File;
        HashSet<int> planet = new HashSet<int>(ff.planetary);
        Int2 wall = new Int2(-1, -1), decal = new Int2(-1, -1);
        for (int i = 0; i < ff.turfKind.Length && (wall.x < 0 || decal.x < 0); i++)
        {
            int x = i % fm.Width, y = i / fm.Width;
            if (!sf.OnStation(x, y)) continue;
            if (wall.x < 0 && ff.turfKind[i] == StationFile.TurfWall && x > 2 && y > 2 && fm.ObjectsAt(x, y).Count == 0 && !sf.IsMineralRock(new Int2(x, y))) wall = new Int2(x, y);
            if (decal.x < 0 && ff.turfKind[i] == StationFile.TurfFloor && System.Array.IndexOf(ff.plating, i) < 0 && fm.ObjectsAt(x, y).Exists(k => ff.objects[k].type.StartsWith("/obj/effect/turf_decal/tile"))) decal = new Int2(x, y);
        }
        sf.SetTurf(wall, StationFile.TurfFloor, true);
        int ps = ff.turfSprite[fm.Index(wall.x, wall.y)], onStation = 0, onPlanet = 0;
        for (int i = 0; i < ff.turfKind.Length; i++)
        {
            if (ff.turfSprite[i] != ps || i == fm.Index(wall.x, wall.y)) continue;
            if (planet.Contains(i)) onPlanet++; else if (sf.OnStation(i % fm.Width, i / fm.Width)) onStation++;
        }
        bool decalsGo = false;
        if (decal.x >= 0)
        {
            sf.StripTile(decal);
            decalsGo = !fm.ObjectsAt(decal.x, decal.y).Exists(k => !fm.Removed[k] && ff.objects[k].type.StartsWith("/obj/effect/turf_decal"));
        }
        Check(ps >= 0 && onStation >= 20 && onPlanet < onStation && decalsGo, "a dismantled wall leaves the station's plating (the sprite of " + onStation + " station tiles, " + onPlanet + " on Lavaland); a stripped tile takes its decals (" + decalsGo + ")");
    }

    static void RunLevels(StationFile file, CrewCatalog cat, JobDef engineer)
    {
        StationSim sl = new StationSim(file, cat, 5151);
        CharacterProfile me = new CharacterProfile();
        me.name = "Тест Уровней";
        CrewMember p = sl.AddMember(me, engineer, true);
        sl.GenerateCrew(4);
        sl.Threats = false;
        StationMap m = sl.Map;
        Vector2 cc, td, ar, lv, xa;
        bool points = sl.LevelPoint("centcom", out cc) & sl.LevelPoint("tdome_one", out td) & sl.LevelPoint("arena", out ar) & sl.LevelPoint("lavaland", out lv) & sl.LevelPoint("xenoarch", out xa);
        bool above = points && cc.y > sl.SpaceHeight && lv.y > sl.SpaceHeight && xa.y > sl.SpaceHeight;
        // Lavaland air: 30-40 kPa, too little oxygen to breathe
        int outside = -1;
        foreach (int i in file.planetary) { outside = i; break; }
        float kpa = outside >= 0 ? sl.Atmos.Pressure(outside) : 0f, o2 = outside >= 0 ? sl.Atmos.PartialO2(outside) : 99f;
        bool air = kpa > 25f && kpa < 45f && o2 < 16f;
        // lava burns, bots never path through it
        bool lava = false;
        if (file.lava.Length > 0)
        {
            Int2 lc = m.FromIndex(file.lava[0]);
            sl.Rejuvenate(p);
            p.Position = new Vector2(lc.x + 0.5f, lc.y + 0.5f);
            for (int t = 0; t < 4; t++) sl.Tick(0.5f);
            lava = p.Burn > 20f && m.Hazard(lc.x, lc.y);
            sl.Rejuvenate(p);
        }
        // the ladder down to the xenoarch cave and back up
        bool ladder = false;
        if (file.ladders.Length > 0)
        {
            StationLadder l = file.ladders[0];
            sl.Teleport(p, new Vector2(l.ax + 0.5f, l.ay - 0.5f));
            string down = sl.ClimbLadder(p, new Int2(l.ax, l.ay));
            StationSector below = sl.SectorAt(p.Position);
            string up = sl.ClimbLadder(p, new Int2(l.bx, l.by));
            StationSector top = sl.SectorAt(p.Position);
            ladder = down != null && below != null && below.kind == "xenoarch" && up != null && top != null && top.kind == "lavaland";
        }
        // the void between levels does not break
        int voidCell = -1;
        int va = System.Array.FindIndex(file.areas, a => a.path == "/area/starforge/void");
        for (int i = 0; i < file.area.Length && voidCell < 0; i++) if (file.area[i] == va) voidCell = i;
        bool solidVoid = false;
        if (voidCell >= 0)
        {
            Int2 vc = m.FromIndex(voidCell);
            sl.Breach(vc, "тест");
            solidVoid = sl.IsCaveEdge(voidCell) && !sl.Atmos.IsSpace(voidCell) && m.IsSolid(vc.x, vc.y);
        }
        // the lavaland shuttle: from the station's dock to the outpost with its passenger, and back
        bool run = false, jumped = false, ground = false, routes = false, riders = false;
        string groundNote = "";
        ShuttleCraft lsh = sl.ShuttleOfKind("mining_common");
        if (lsh != null && lsh.Pair != null)
        {
            Int2 seat = sl.SeatAboard(lsh);
            sl.Teleport(p, new Vector2(seat.x + 0.5f, seat.y + 0.5f));
            string go = sl.FlyLavalandShuttle(p, new Int2((int)lsh.Center.x, (int)lsh.Center.y));
            for (int t = 0; t < 4; t++) sl.Tick(0.5f);
            bool warming = lsh.Mode == ShuttleMode.Igniting && lsh.Present && !p.InTransit;
            // the dash into the jump: the passenger is drawn on the flying copy (not gone), and moves with it
            Vector2 rv0 = Vector2.zero, rv1 = Vector2.zero;
            float rsc;
            for (int t = 0; t < 10 && !p.InTransit; t++) sl.Tick(0.5f);
            sl.Tick(0.3f);
            bool seen0 = sl.RideView(p, out rv0, out rsc);
            sl.Tick(0.6f);
            bool seen1 = sl.RideView(p, out rv1, out rsc);
            riders = seen0 && seen1 && (rv1 - rv0).magnitude > 0.05f;
            for (int t = 0; t < 14; t++) sl.Tick(0.5f);
            StationSector mid = sl.SectorAt(p.Position);
            Vector2 w0 = p.Position;
            for (int t = 0; t < 12; t++) sl.MovePlayer(new Vector2(1f, 0f), 0.05f, null);
            for (int t = 0; t < 12; t++) sl.MovePlayer(new Vector2(-1f, 0f), 0.05f, null);
            for (int t = 0; t < 12; t++) sl.MovePlayer(new Vector2(0f, 1f), 0.05f, null);
            jumped = warming && mid != null && mid.kind == "transit" && !p.InTransit && (p.Position - w0).magnitude > 0.05f;
            for (int t = 0; t < 50; t++) sl.Tick(0.5f);
            StationSector there = sl.SectorAt(p.Position);
            bool outpost = !p.InTransit && there != null && there.kind == "lavaland" && sl.Aboard(p, lsh.Pair) && !lsh.Present;
            sl.FlyLavalandShuttle(p, new Int2((int)lsh.Pair.Center.x, (int)lsh.Pair.Center.y));
            for (int t = 0; t < 70; t++) sl.Tick(0.5f);
            run = outpost && !p.InTransit && sl.Aboard(p, lsh) && lsh.Present && go != null && go.Contains("Лаваленд");
            ShuttleCraft gone = lsh.Pair;
            int bad = 0;
            foreach (int i in gone.Cells)
                if (sl.Map.File.turfKind[i] != StationFile.TurfFloor || sl.Map.File.turfSprite[i] < 0 || sl.Atmos.IsSpace(i) || sl.Atmos.Pressure(i) < 15f) bad++;
            ground = !gone.Present && bad == 0;
            groundNote = gone.Id + ": " + bad + "/" + gone.Cells.Length + " cells not ground";
            // the console window's docks: station, the outpost and the mining station; fly to the mining station and back
            List<ShuttleCraft> docks = sl.Route(lsh);
            ShuttleCraft ms = docks.Find(o => o.Id == "lavaland_common_away");
            if (ms != null)
            {
                string f1 = sl.FlyTo(p, ms);
                for (int t = 0; t < 70; t++) sl.Tick(0.5f);
                routes = docks.Count >= 3 && f1.StartsWith("Двигатели") && ms.Present && sl.Aboard(p, ms) && !lsh.Present && sl.FlyTo(p, ms) == "Шаттл уже здесь.";
                sl.FlyTo(p, lsh);
                for (int t = 0; t < 70; t++) sl.Tick(0.5f);
                routes = routes && lsh.Present && sl.Aboard(p, lsh);
            }
        }
        Check(riders, "people aboard a shuttle flying off are drawn on its flying copy and move with it (they do not vanish)");
        Check(ground, "a shuttle that leaves a planet dock leaves the planet's ground and air there, not a hole into space (" + groundNote + ")");
        Check(routes, "the lavaland shuttle's console flies it to any dock of its run: station, xenoarch outpost, mining station (" + (lsh != null ? sl.Route(lsh).Count : 0) + " docks)");
        Check(points && above && air && lava && ladder && solidVoid && run && jumped,
              "BM isolated levels above space: CentCom, Thunderdome, arena, Lavaland, xenoarch cave (" + points + ", out of drifting reach " + above + "); Lavaland air "
              + kpa.ToString("0") + " kPa, O2 " + o2.ToString("0") + " (" + air + "); lava burns (" + lava + "); ladder down and up (" + ladder + "); the void holds (" + solidVoid
              + "); the lavaland shuttle warms its engines, jumps (its passenger walks about in bluespace: " + jumped + ") and flies to the outpost and back (" + run + ")");
        // space wind: a push you can walk against, never a knockdown (tg high_pressure_movements); magboots hold
        CrewMember w = sl.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        bool wind = false;
        if (w != null)
        {
            Int2 hall = m.Hallway.Count > 0 ? m.Hallway[m.Hallway.Count / 2] : w.Cell;
            sl.Teleport(w, new Vector2(hall.x + 0.5f, hall.y + 0.5f));
            sl.Rejuvenate(w);
            sl.Breach(new Int2(hall.x + 2, hall.y), "тест");
            bool down = false;
            for (int t = 0; t < 40; t++) { sl.Tick(0.1f); if (w.Knockdown > 0f) down = true; }
            wind = !down;
        }
        Check(wind, "space wind pushes but never knocks anyone down (BM tg high_pressure_movements)");
    }

    static void RunGrenades(StationSim sim)
    {
        CrewMember a = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
        CrewMember b = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c != a);
        if (a == null || b == null) { Check(false, "grenades: no bots"); return; }
        Vector2 ka = a.Position, kb = b.Position;
        sim.Rejuvenate(a); sim.Rejuvenate(b);
        for (int h = 0; h < a.Hands.Length; h++) if (a.Hands[h] != null) sim.Destroy(a.Hands[h]);
        foreach (string slot in new[] { "eyes", "head", "mask" }) { ItemEntity w; if (b.Worn.TryGetValue(slot, out w) && w != null && w.Def.flashProtect > 0) { b.Worn.Remove(slot); sim.Destroy(w); } }
        sim.Teleport(b, a.Position + new Vector2(1f, 0f));
        b.Knockdown = 0f;
        ItemEntity g = sim.SpawnItem("/obj/item/grenade/flashbang", a.Position);
        sim.PickUp(a, g);
        string armed = sim.PrimeGrenade(a, g);
        bool primed = g.Fuse > 0f && sim.Primed.Contains(g);
        // both stay where they are while the fuse burns (bots would wander off): the bystander stands next to the thrower
        for (int i = 0; i < 40; i++) { sim.Tick(0.1f); sim.Teleport(b, a.Position + new Vector2(1f, 0f)); b.Knockdown = 0f; }
        bool notYet = sim.Primed.Contains(g);
        for (int i = 0; i < 15 && sim.Primed.Contains(g); i++) { sim.Teleport(b, a.Position + new Vector2(1f, 0f)); sim.Tick(0.1f); }
        bool gone = !sim.Primed.Contains(g) && a.Hands[0] != g && a.Hands[1] != g;
        bool floored = b.Knockdown > 3f || b.Lying;
        float conf = b.Confused;
        string empty = sim.PrimeGrenade(a, sim.SpawnItem("/obj/item/grenade/chem_grenade", a.Position));
        sim.Rejuvenate(a); sim.Rejuvenate(b); a.Confused = b.Confused = a.FlashBlind = b.FlashBlind = 0f;
        sim.Teleport(a, ka); sim.Teleport(b, kb);
        Check(armed != null && primed && notYet && gone && floored && conf > 0f && empty != null && empty.Contains("пустая"),
              "BM grenades: Z arms a flashbang [" + armed + "], it waits its 5 s (" + notYet + ") and goes off: the bystander is floored (" + floored + ") and confused ("
              + conf.ToString("0") + " s); an empty chem casing does nothing [" + empty + "]");
    }

    static string DoStep(StationSim sim, CrewMember c, Int2 cell, ItemEntity h, int obj, Machine m)
    {
        BuildStep st = sim.PlanBuild(c, cell, h, obj, m, null);
        return st == null ? "(нет шага)" : st.Do() ?? "(null)";
    }

    static ItemEntity Hold(StationSim sim, CrewMember c, string type, int amount)
    {
        for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
        ItemEntity e = sim.SpawnItem(type, c.Position);
        if (e == null) return null;
        e.Amount = amount;
        sim.PickUp(c, e);
        if (e.Def.tool == "welder") e.On = true;
        return e;
    }

    /// <summary>Building by hand (BM girders.dm, walls.dm, r_wall d_state, constructable_frame.dm, buildandrepair.dm).</summary>
    static void RunConstruction(StationSim sim)
    {
        bool frozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        CrewMember c = sim.Crew.Find(x => !x.IsPlayer && !x.IsSilicon && x.CanAct && x.InMachine == null && !x.Cuffed);
        List<string> notes = new List<string>();
        bool ok = c != null;
        if (c != null)
        {
            Int2 spot = new Int2(-1, -1);
            for (int y = 3; y < sim.Map.Height - 3 && spot.x < 0; y++)
                for (int x = 3; x < sim.Map.Width - 3; x++)
                {
                    Int2 a = new Int2(x, y);
                    if (sim.Map.File.turfKind[sim.Map.Index(x, y)] != StationFile.TurfFloor || sim.Map.File.turfKind[sim.Map.Index(x, y - 1)] != StationFile.TurfFloor) continue;
                    if (sim.Map.IsSolid(x, y) || sim.Map.IsSolid(x, y - 1) || sim.Map.ObjectsAt(x, y).Count > 0 || sim.MachineAt(a) != null || sim.Map.DoorAt(x, y) != null) continue;
                    if (sim.ItemsAt(a) != null && sim.ItemsAt(a).Count > 0) continue;
                    spot = a; break;
                }
            sim.Teleport(c, new Vector2(spot.x + 0.5f, spot.y - 0.5f));
            c.Facing = 1;
            ItemEntity metal = Hold(sim, c, StationSim.Metal, 20);
            sim.PlaceFrame(c, metal, "/obj/structure/girder", 2);
            Frame gf = sim.FrameAt(spot);
            DoStep(sim, c, spot, metal, -1, null);
            bool wall = sim.Map.File.turfKind[sim.Map.Index(spot.x, spot.y)] == StationFile.TurfWall && sim.FrameAt(spot) == null;
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/weldingtool", 1), -1, null);
            bool sliced = sim.Map.File.turfKind[sim.Map.Index(spot.x, spot.y)] == StationFile.TurfFloor && sim.FrameAt(spot) != null;
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/wrench", 1), -1, null);
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/screwdriver", 1), -1, null);
            bool girderGone = sim.FrameAt(spot) == null && !sim.Map.IsSolid(spot.x, spot.y);
            notes.Add("girder/wall " + (gf != null) + "/" + wall + "/" + sliced + "/" + girderGone);
            ok &= gf != null && wall && sliced && girderGone;

            metal = Hold(sim, c, StationSim.Metal, 10);
            sim.PlaceFrame(c, metal, "/obj/structure/girder", 2);
            ItemEntity plas = Hold(sim, c, StationSim.Plasteel, 5);
            DoStep(sim, c, spot, plas, -1, null);
            DoStep(sim, c, spot, plas, -1, null);
            bool rwall = sim.IsReinforcedWall(spot);
            string[] seq = { "/obj/item/wirecutters", "/obj/item/screwdriver", "/obj/item/weldingtool", "/obj/item/crowbar", "/obj/item/wrench", "/obj/item/weldingtool", "/obj/item/crowbar" };
            foreach (string t in seq) DoStep(sim, c, spot, Hold(sim, c, t, 1), -1, null);
            Frame rg = sim.FrameAt(spot);
            bool rdown = !sim.IsReinforcedWall(spot) && sim.Map.File.turfKind[sim.Map.Index(spot.x, spot.y)] == StationFile.TurfFloor && rg != null && rg.State == 2;
            notes.Add("r-wall " + rwall + "/" + rdown);
            ok &= rwall && rdown;
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/screwdriver", 1), -1, null);
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/wirecutters", 1), -1, null);
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/wrench", 1), -1, null);
            DoStep(sim, c, spot, Hold(sim, c, "/obj/item/screwdriver", 1), -1, null);
            ok &= sim.FrameAt(spot) == null;

            Machine con = sim.Machines.Find(m => m.ObjIndex >= 0 && !m.Broken && StationSim.Rebuildable(m) && ConstructionDB.BoardFor(m.Type) != null && ConstructionDB.BoardFor(m.Type).frame == "computer");
            if (con != null)
            {
                Int2 cc = con.Cell;
                string type = con.Type;
                sim.Teleport(c, con.Center + new Vector2(0f, -1f));
                DoStep(sim, c, cc, Hold(sim, c, "/obj/item/screwdriver", 1), con.ObjIndex, con);
                Frame cf = sim.FrameAt(cc);
                bool apart = cf != null && cf.Kind == "computer" && cf.Board != null && sim.MachineAt(cc) == null;
                string cfin = DoStep(sim, c, cc, Hold(sim, c, "/obj/item/screwdriver", 1), -1, null);
                Machine back = sim.MachineAt(cc);
                bool rebuilt = back != null && back.Type == ConstructionDB.BoardFor(type).build && sim.FrameAt(cc) == null;   // the board's build path
                notes.Add("console " + type.Substring(type.LastIndexOf('/') + 1) + " " + apart + "/" + rebuilt + " (" + cfin + ", state " + (cf != null ? cf.State : -1) + ")");
                ok &= apart && rebuilt;
            }

            Machine mach = sim.Machines.Find(m => m.ObjIndex >= 0 && !m.Broken && StationSim.Rebuildable(m) && ConstructionDB.BoardFor(m.Type) != null && ConstructionDB.BoardFor(m.Type).frame == "machine" && ConstructionDB.BoardFor(m.Type).parts.Count > 0);
            if (mach != null)
            {
                Int2 mc = mach.Cell;
                string type = mach.Type;
                BoardDef bd = ConstructionDB.BoardFor(type);
                sim.Teleport(c, mach.Center + new Vector2(0f, -1f));
                DoStep(sim, c, mc, Hold(sim, c, "/obj/item/screwdriver", 1), mach.ObjIndex, mach);
                DoStep(sim, c, mc, Hold(sim, c, "/obj/item/crowbar", 1), mach.ObjIndex, mach);
                Frame mf = sim.FrameAt(mc);
                bool apart = mf != null && mf.Kind == "machine" && mf.State == 2 && sim.MachineAt(mc) == null;
                for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
                List<ItemEntity> here = new List<ItemEntity>(sim.ItemsAt(mc) ?? new List<ItemEntity>());
                ItemEntity board = here.Find(e => e.Def.type == bd.type);
                if (board != null) { sim.PickUp(c, board); DoStep(sim, c, mc, board, -1, null); }
                foreach (ItemEntity e in here)
                {
                    if (e == board || e.Holder != null || e.Container != null) continue;
                    if (!bd.parts.Exists(r => e.Def.type == r.type || e.Def.type.StartsWith(r.type + "/"))) continue;
                    for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
                    sim.PickUp(c, e);
                    DoStep(sim, c, mc, e, -1, null);
                }
                string fin = DoStep(sim, c, mc, Hold(sim, c, "/obj/item/screwdriver", 1), -1, null);
                Machine back = sim.MachineAt(mc);
                bool rebuilt = back != null && back.Type == bd.build;
                notes.Add("machine " + type.Substring(type.LastIndexOf('/') + 1) + " " + apart + "/" + rebuilt + " (" + fin + ")");
                ok &= apart && rebuilt;
            }

            int win = -1;
            for (int k = 0; k < sim.Map.File.objects.Length && win < 0; k++)
            {
                StationObject o = sim.Map.File.objects[k];
                if (sim.Map.Removed[k] || o.kind != "window" || !o.type.Contains("fulltile") || o.type.Contains("plasma")) continue;
                bool grille = false;
                foreach (int j in sim.Map.ObjectsAt(o.x, o.y)) if (!sim.Map.Removed[j] && sim.Map.File.objects[j].kind == "grille") grille = true;
                if (grille && !sim.Map.IsSolid(o.x, o.y - 1)) win = k;
            }
            if (win >= 0)
            {
                StationObject wo = sim.Map.File.objects[win];
                Int2 wc = new Int2(wo.x, wo.y);
                sim.Teleport(c, new Vector2(wo.x + 0.5f, wo.y - 0.5f));
                DoStep(sim, c, wc, Hold(sim, c, "/obj/item/screwdriver", 1), win, null);
                DoStep(sim, c, wc, Hold(sim, c, "/obj/item/wrench", 1), win, null);
                bool off = sim.Map.Removed[win];
                ItemEntity glass = Hold(sim, c, wo.type.Contains("reinforced") ? StationSim.RGlass : StationSim.Glass, 2);
                DoStep(sim, c, wc, glass, -1, null);
                bool again = false;
                foreach (int j in sim.Map.ObjectsAt(wc.x, wc.y)) if (!sim.Map.Removed[j] && sim.Map.File.objects[j].kind == "window") again = true;
                notes.Add("window " + off + "/" + again);
                ok &= off && again;
            }
            for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
        }
        Check(ok, "construction by hand: " + string.Join(", ", notes.ToArray()));
        sim.CrewAiDisabled = frozen;
    }

    /// <summary>PDA (BM modular PDA): the card goes in the slot, a PDA in the ID slot gives its access, the flashlight
    /// lights, a message reaches the other PDA. Stun baton: switches on only charged, off it does not stun.</summary>
    static void RunPdaAndBaton(StationSim sim)
    {
        bool frozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        List<CrewMember> people = sim.Crew.FindAll(x => !x.IsPlayer && !x.IsSilicon && x.CanAct && x.InMachine == null && !x.Cuffed);
        string note = "need two crew";
        bool ok = false;
        if (people.Count >= 2)
        {
            CrewMember a = people[0], b = people[1];
            for (int h = 0; h < a.Hands.Length; h++) if (a.Hands[h] != null) sim.Destroy(a.Hands[h]);
            ItemEntity pda = sim.SpawnItem("/obj/item/modular_computer/pda", a.Position);
            sim.PickUp(a, pda);
            ItemEntity oldId;
            a.Worn.TryGetValue("id", out oldId);
            if (oldId != null) { a.Worn.Remove("id"); oldId.Holder = null; }
            ItemEntity card = sim.SpawnItem("/obj/item/card/id", a.Position);
            card.Access = new AccessSet(new[] { 12 });
            card.Registered = a.Name;
            sim.PickUp(a, card);
            sim.InsertId(a, pda, card);
            bool inside = StationSim.CardIn(pda) == card && card.Holder == null && a.Hands[0] != card && a.Hands[1] != card;
            bool access = a.Access.Has(12);   // PDA in hand with the card
            bool owner = sim.PdaOwner(pda).StartsWith(a.Name);
            bool used;
            sim.UseInHand(a, pda, out used);
            bool lit = pda.On && StationSim.ItemLight(pda) > 0f;
            if (StationSim.PdaOf(b) == null) { ItemEntity bp = sim.SpawnItem("/obj/item/modular_computer/pda", b.Position); sim.PickUp(b, bp); }
            sim.SendPdaMessage(a, pda, b, "проверка");
            bool got = sim.Pda(StationSim.PdaOf(b)).Messages.Exists(m => m.Contains("проверка"));
            sim.EjectId(a, pda);
            bool back = StationSim.CardIn(pda) == null && (a.Hands[0] == card || a.Hands[1] == card || a.Backpack.Contains(card));
            // baton
            ItemEntity baton = sim.SpawnItem("/obj/item/melee/baton/loaded", a.Position);
            baton.Charge = 50f;
            sim.ToggleBaton(a, baton);
            bool deadCell = !baton.On;
            baton.Charge = 1000f;
            sim.ToggleBaton(a, baton);
            bool on = baton.On && baton.Def.sOn >= 0;
            sim.ToggleBaton(a, baton);
            ok = inside && access && owner && lit && got && back && deadCell && on && !baton.On;
            note = "card in " + inside + ", access " + access + ", owner " + owner + ", light " + lit + ", message " + got + ", eject " + back
                   + ", baton: no charge stays off " + deadCell + ", on with sprite " + on;
            sim.Destroy(pda);
            sim.Destroy(baton);
            if (oldId != null) { a.Worn["id"] = oldId; oldId.Holder = a; }
        }
        Check(ok, "PDA and baton: " + note);
        sim.CrewAiDisabled = frozen;
    }

    /// <summary>Suit storage (BM suit_storage_unit.dm): opens without spilling, gives the suit then the helmet into the hand,
    /// takes a suit back, shuts when empty-handed with nothing left; a portable pump on a connector is found by its sprite.</summary>
    static void RunSuitStorage(StationSim sim)
    {
        bool frozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        Machine u = sim.MachinesOf("suit_storage").Find(m => m.Contents.Count >= 2 && !m.Opened);
        CrewMember c = sim.Crew.Find(x => !x.IsPlayer && !x.IsSilicon && x.CanAct && x.InMachine == null && !x.Cuffed);
        string note = u == null ? "no unit" : c == null ? "no crew" : "";
        bool ok = false;
        if (u != null && c != null)
        {
            for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
            int n0 = u.Contents.Count;
            List<ItemEntity> floor0 = sim.ItemsAt(u.Cell);
            int f0 = floor0 != null ? floor0.Count : 0;
            sim.UseSuitStorage(c, u);
            List<ItemEntity> floor1 = sim.ItemsAt(u.Cell);
            bool noSpill = u.Opened && u.Contents.Count == n0 && (floor1 != null ? floor1.Count : 0) == f0;
            sim.UseSuitStorage(c, u);
            ItemEntity first = c.HeldItem;
            bool tookSuit = first != null && (StationSim.SsuSlot(first.Def) == "suit" || sim.SsuItem(u, "suit") == null) && u.Contents.Count == n0 - 1;
            sim.UseSuitStorage(c, u);   // hand full: puts it back
            bool back = c.HeldItem == null && u.Contents.Count == n0;
            int guard = 0;
            while (u.Contents.Count > 0 && guard++ < 8) { sim.UseSuitStorage(c, u); for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]); }
            sim.UseSuitStorage(c, u);
            bool shut = !u.Opened && u.Contents.Count == 0;
            ok = noSpill && tookSuit && back && shut;
            note = "no spill " + noSpill + ", suit first " + tookSuit + ", put back " + back + ", shut " + shut;
        }
        // a portable pump or scrubber on a connector: its own object maps to it, not to the connector under it
        Machine pump = sim.MachinesOf("ppump").Find(m => m.ObjIndex >= 0 && sim.MachinesOf("connector").Exists(k => k.Cell == m.Cell));
        bool picks = pump != null && sim.MachineOfObject(pump.ObjIndex) == pump;
        Check(ok && picks, "suit storage: " + note + "; pump on a connector found by its sprite " + picks);
        sim.CrewAiDisabled = frozen;
    }

    /// <summary>Spray cans (BM crayons.dm, SPLURT bluespace can): capped does nothing, graffiti on floor and wall costs 1,
    /// painting an object 2 and refuses a too dark colour, the bluespace can recolours a lamp; cans lie in Art Supply Storage.</summary>
    static void RunSprayCans(StationSim sim)
    {
        bool frozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        CrewMember c = sim.Crew.Find(x => !x.IsPlayer && !x.IsSilicon && x.CanAct && x.InMachine == null && !x.Cuffed);
        int inArt = sim.Items.FindAll(i => StationSim.IsSpraycan(i.Def) && sim.Map.AreaAt(Mathf.FloorToInt(i.Pos.x), Mathf.FloorToInt(i.Pos.y)) != null
                                           && sim.Map.AreaAt(Mathf.FloorToInt(i.Pos.x), Mathf.FloorToInt(i.Pos.y)).name == "Art Supply Storage").Count;
        string note = "no crew";
        bool ok = false;
        if (c != null)
        {
            for (int h = 0; h < c.Hands.Length; h++) if (c.Hands[h] != null) sim.Destroy(c.Hands[h]);
            // a floor tile with a wall next to it and an object nearby
            Int2 floor = new Int2(-1, -1), wall = new Int2(-1, -1);
            for (int y = 2; y < sim.Map.Height - 2 && floor.x < 0; y++)
                for (int x = 2; x < sim.Map.Width - 2; x++)
                {
                    if (sim.Map.File.turfKind[sim.Map.Index(x, y)] != StationFile.TurfFloor || sim.Map.IsSolid(x, y)) continue;
                    if (sim.Map.File.turfKind[sim.Map.Index(x, y + 1)] != StationFile.TurfWall) continue;
                    floor = new Int2(x, y); wall = new Int2(x, y + 1); break;
                }
            sim.Teleport(c, new Vector2(floor.x + 0.5f, floor.y + 0.5f));
            ItemEntity can = sim.SpawnItem("/obj/item/toy/crayon/spraycan", c.Position);
            sim.PickUp(c, can);
            SprayState st = sim.Spray(can);
            int g0 = sim.GraffitiList.Count;
            string capped = sim.SprayAt(c, can, c.Position, floor, -1, null, null);
            st.Capped = false;
            st.Stencil = "star";
            st.Color = new Color(0.9f, 0.2f, 0.2f);
            sim.SprayAt(c, can, c.Position, floor, -1, null, null);
            sim.SprayAt(c, can, new Vector2(wall.x + 0.5f, wall.y + 0.5f), wall, -1, null, null);
            bool graffiti = sim.GraffitiList.Count == g0 + 2 && sim.GraffitiList[sim.GraffitiList.Count - 1].Wall && st.Charges == 28 && capped != null;
            int obj = -1;
            for (int k = 0; k < sim.Map.File.objects.Length && obj < 0; k++)
            {
                StationObject o = sim.Map.File.objects[k];
                if (!sim.Map.Removed[k] && Mathf.Abs(o.x - floor.x) + Mathf.Abs(o.y - floor.y) <= 1 && o.kind != "window" && o.kind != "grille") obj = k;
            }
            if (obj < 0)
                for (int k = 0; k < sim.Map.File.objects.Length && obj < 0; k++) if (!sim.Map.Removed[k] && sim.Map.File.objects[k].kind == "table") obj = k;
            StationObject to = sim.Map.File.objects[obj];
            sim.Teleport(c, new Vector2(to.x + 0.5f, to.y - 0.5f));
            st.Color = new Color(0.05f, 0.05f, 0.05f);
            string dark = sim.SprayAt(c, can, new Vector2(to.x + 0.5f, to.y + 0.5f), new Int2(to.x, to.y), obj, null, null);
            st.Color = new Color(0.2f, 0.6f, 1f);
            sim.SprayAt(c, can, new Vector2(to.x + 0.5f, to.y + 0.5f), new Int2(to.x, to.y), obj, null, null);
            bool painted = sim.ObjectPaint.ContainsKey(obj) && dark != null && dark.Contains("тёмн") && st.Charges == 26;
            // the bluespace can changes a lamp's colour
            LightSource lamp = sim.Lights.Find(l => l.Info.fixture);
            ItemEntity bsCan = sim.SpawnItem("/obj/item/toy/crayon/spraycan/bluespace", c.Position);
            sim.PickUp(c, bsCan);
            bool lit = false;
            if (lamp != null)
            {
                sim.Teleport(c, new Vector2(lamp.Info.x + 0.5f, lamp.Info.y + 0.5f));
                SprayState bs = sim.Spray(bsCan);
                bs.Capped = false; bs.LightMode = true; bs.Color = new Color(1f, 0.4f, 0.6f);
                sim.SprayAt(c, bsCan, c.Position, new Int2(lamp.Info.x, lamp.Info.y), -1, null, null);
                lit = lamp.Painted && lamp.Info.color.ToUpperInvariant() == "#FF6699" && bs.Charges == 58;
            }
            ok = graffiti && painted && lit;
            note = "graffiti " + graffiti + ", paint " + painted + " (" + dark + "), lamp " + lit;
            sim.Destroy(can);
            sim.Destroy(bsCan);
        }
        Check(ok && inArt >= 2, "spray cans: " + note + ", cans in Art Supply Storage " + inArt);
        sim.CrewAiDisabled = frozen;
    }

    /// <summary>Curtains, filing cabinets, keycard authentication (BM watercloset.dm, filingcabinet.dm, keycard_authentication.dm).</summary>
    static void RunCurtainsCabinetsKeycards(StationSim sim)
    {
        bool kFrozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        // curtain: open from the start, a pull closes it (dense, blocks sight), another opens it
        Machine cu = sim.MachinesOf("curtain").Find(m => m.ObjIndex >= 0 && sim.OnStation(m.X, m.Y) && m.Opened);   // a station curtain (hotel rooms keep theirs as BM maps them)
        bool cOpen0 = cu != null && cu.Opened && !sim.Map.IsSolid(cu.X, cu.Y);
        if (cu != null) sim.ToggleCurtain(null, cu);
        bool cShut = cu != null && !cu.Opened && sim.Map.IsSolid(cu.X, cu.Y) && !sim.CanSee(cu.Center + new Vector2(-1f, 0f), cu.Center + new Vector2(1f, 0f), 5f);
        if (cu != null) sim.ToggleCurtain(null, cu);
        Check(sim.MachinesOf("curtain").Count >= 15 && cOpen0 && cShut && cu.Opened && !sim.Map.IsSolid(cu.X, cu.Y),
              "curtains (" + sim.MachinesOf("curtain").Count + "): open at start, pulled shut they block the way and the view, pulled again they open");

        // filing cabinet: small things in and out; a pen goes in, a toolbox does not; the security cabinet fills with records
        CrewMember fc = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.InMachine == null && !c.Cuffed);
        Machine fl = sim.MachinesOf("filing").Find(m => m.Type == "/obj/structure/filingcabinet" || m.Type == "/obj/structure/filingcabinet/filingcabinet");
        string fNote = "no cabinet";
        bool fOk = false;
        if (fl != null && fc != null)
        {
            for (int h = 0; h < fc.Hands.Length; h++) if (fc.Hands[h] != null) sim.Destroy(fc.Hands[h]);
            sim.Teleport(fc, fl.Center + new Vector2(0f, -1f));
            ItemEntity pen = sim.SpawnItem("/obj/item/pen", fc.Position);
            sim.PickUp(fc, pen);
            int n0 = fl.Contents.Count;
            string put = sim.FilingPut(fc, fl, pen);
            bool inside = fl.Contents.Contains(pen) && pen.Holder == null && fl.Opened;
            ItemEntity box = sim.SpawnItem("/obj/item/storage/toolbox/mechanical", fc.Position);
            sim.PickUp(fc, box);
            string big = sim.FilingPut(fc, fl, box);
            sim.FilingTake(fc, fl, pen);
            fOk = inside && box.Holder == fc && pen.Holder == fc && fl.Contents.Count == n0;
            fNote = put + " / " + big;
            sim.Destroy(pen); sim.Destroy(box);
        }
        Machine sec = sim.MachinesOf("filing").Find(m => m.Type.Contains("/filingcabinet/security") || m.Type.Contains("/filingcabinet/employment"));
        int filled = 0;
        if (sec != null) { sim.OpenFiling(fc, sec); filled = sec.Contents.Count; }
        int humans = sim.Crew.FindAll(c => !c.IsSilicon).Count;
        Check(fOk && (sec == null || filled >= humans), "filing cabinets (" + sim.MachinesOf("filing").Count + "): " + fNote + "; " + (sec != null ? sec.Name + " " + sec.Type.Substring(sec.Type.LastIndexOf('/') + 1) + " filled with " + filled + " sheets for " + humans + " crew" : "no record cabinet"));

        // keycard authentication: a head sends Red Alert, a second head's card on another device within 2 s confirms it
        System.Collections.Generic.List<Machine> kc = sim.MachinesOf("keycard").FindAll(m => sim.Powered(m));
        System.Collections.Generic.List<CrewMember> heads = sim.Crew.FindAll(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.IdCard != null && c.IdCard.Access != null && c.IdCard.Access.Has(StationSim.AccessKeycardAuth));
        CrewMember nobody = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.IdCard != null && c.IdCard.Access != null && !c.IdCard.Access.Has(StationSim.AccessKeycardAuth));
        bool kOk = false;
        string kNote = kc.Count + " devices, " + heads.Count + " heads";
        if (kc.Count >= 2 && heads.Count >= 2 && nobody != null)
        {
            AlertLevel a0 = sim.Alert;
            sim.Alert = AlertLevel.Green; sim.KeycardSecuredLevel = AlertLevel.Green;
            string denied = sim.KeycardRequest(nobody, kc[0], StationSim.KcRedAlert);
            string sent = sim.KeycardRequest(heads[0], kc[0], StationSim.KcRedAlert);
            bool lit = kc[1].Opened && kc[1].KcSource == kc[0];
            string self = sim.KeycardSwipe(heads[0], kc[1]);
            string ok = sim.KeycardSwipe(heads[1], kc[1]);
            bool red = sim.Alert == AlertLevel.Red && sim.KeycardSecuredLevel == AlertLevel.Red;
            // too late: the 2 s window closes
            for (int k = 0; k < 25; k++) sim.Tick(0.1f);
            sim.KeycardRequest(heads[0], kc[0], StationSim.KcClearRed);
            for (int k = 0; k < 25; k++) sim.Tick(0.1f);
            string late = sim.KeycardSwipe(heads[1], kc[1]);
            bool stillRed = sim.Alert == AlertLevel.Red;
            // emergency maintenance access opens the maintenance airlocks to anyone
            for (int k = 0; k < 25; k++) sim.Tick(0.1f);
            sim.KeycardRequest(heads[0], kc[0], StationSim.KcMaint);
            sim.KeycardSwipe(heads[1], kc[1]);
            DoorState md = null;
            foreach (DoorState d in sim.Map.Doors) { StationArea ar = sim.Map.AreaAt(d.Info.x, d.Info.y); if (d.Info.kind == "airlock" && ar != null && ar.path.StartsWith("/area/maintenance") && d.Info.access.Length + d.Info.oneAccess.Length > 0) { md = d; break; } }
            bool maint = sim.EmergencyMaintAccess && md != null && md.Public;
            sim.SetMaintEmergencyAccess(false);
            bool back = md != null && !md.Public;
            kOk = denied.Contains("Доступ") && sent.Contains("2 секунд") && lit && self.Contains("другая") && ok != null && ok.StartsWith("Подтверждено") && red && late.Contains("Нет запроса") && stillRed && maint && back;
            kNote += ": " + denied + " / " + ok + " / self: " + self + " / late: " + late + " / maint " + maint;
            sim.Alert = a0; sim.KeycardSecuredLevel = AlertLevel.Green;
        }
        Check(kOk, "keycard authentication: " + kNote);

        // reach (BM Adjacent): an item behind a wall is out of reach however close; on the next open tile it is not
        CrewMember rc = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.InMachine == null && !c.Cuffed);
        Int2 wall = new Int2(-1, -1);
        for (int y = 2; y < sim.Map.Height - 2 && wall.x < 0; y++)
            for (int x = 2; x < sim.Map.Width - 2; x++)
                if (sim.Map.File.turfKind[sim.Map.Index(x, y)] == StationFile.TurfWall && sim.Map.Passable(x - 1, y, null) && sim.Map.Passable(x + 1, y, null)
                    && sim.Map.DoorAt(x - 1, y) == null && sim.Map.DoorAt(x + 1, y) == null && !sim.Atmos.IsSpace(sim.Map.Index(x - 1, y))) { wall = new Int2(x, y); break; }
        bool reachOk = false;
        string reachNote = "no wall";
        if (rc != null && wall.x > 0)
        {
            for (int h = 0; h < rc.Hands.Length; h++) if (rc.Hands[h] != null) sim.Destroy(rc.Hands[h]);
            sim.Teleport(rc, new Vector2(wall.x - 0.05f, wall.y + 0.5f));   // pressed against the wall
            ItemEntity behind = sim.SpawnItem("/obj/item/wrench", new Vector2(wall.x + 1.1f, wall.y + 0.5f));
            bool through = sim.PickUpActive(rc, behind) == null;
            ItemEntity near = sim.SpawnItem("/obj/item/screwdriver", new Vector2(wall.x - 1.5f, wall.y + 1.5f));
            bool beside = sim.Map.Passable(wall.x - 1, wall.y + 1, null) ? sim.PickUpActive(rc, near) == null : true;
            reachOk = !through && beside;
            reachNote = "wall at " + wall.x + "," + wall.y + ": through it " + through + ", next tile " + beside;
            sim.Destroy(behind); sim.Destroy(near);
        }
        Check(reachOk, "reach: nothing is taken through a wall (" + reachNote + ")");

        // airlock cycling (BM cyclelink_helper) and doors that shut over the dead
        DoorState ca = null;
        foreach (DoorState d in sim.Map.Doors)
        {
            if (d.CycleLink == null || d.Bolted || d.CycleLink.Bolted) continue;
            Vector2 da = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f), db = new Vector2(d.CycleLink.Info.x + 0.5f, d.CycleLink.Info.y + 0.5f);
            if (sim.Crew.Exists(c => (c.Position - da).magnitude < 2f || (c.Position - db).magnitude < 2f)) continue;   // nobody in the doorways: a door never shuts on a person
            ca = d; break;
        }
        bool cycOk = false, corpseOk = false;
        string cycNote = sim.Map.CycledPairs + " pairs";
        if (ca != null)
        {
            DoorState cb = ca.CycleLink;
            ca.Open = true; ca.CloseTimer = 30f;
            for (int k = 0; k < 3; k++) sim.Tick(0.1f);
            cb.Open = true; cb.CloseTimer = 30f;   // the second door opens: the first must shut
            for (int k = 0; k < 12; k++) sim.Tick(0.1f);
            cycOk = cb.Open && !ca.Open;
            cycNote += ", " + ca.Info.x + "," + ca.Info.y + " <-> " + cb.Info.x + "," + cb.Info.y + ": first " + (ca.Open ? "open" : "shut") + ", second " + (cb.Open ? "open" : "shut");
            // a body in the doorway does not hold the door open
            CrewMember body = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.InMachine == null);
            Vector2 bp = body.Position;
            sim.Teleport(body, new Vector2(cb.Info.x + 0.5f, cb.Info.y + 0.5f));
            body.Knockdown = 5f;
            cb.CloseTimer = 0.3f;
            for (int k = 0; k < 20; k++) sim.Tick(0.1f);
            corpseOk = !cb.Open;
            body.Knockdown = 0f;
            sim.Teleport(body, bp);
        }
        // someone under shutters that came down (a counter, a firelock) still breathes the room's air, as in BM
        DoorState shut = null;
        foreach (DoorState d in sim.Map.Doors)
            if (d.ButtonOnly && d.Open && !sim.Atmos.IsSpace(sim.Map.Index(d.Info.x, d.Info.y)) && sim.Atmos.Pressure(sim.BreathCell(new Int2(d.Info.x + 1, d.Info.y))) > 90f && sim.Atmos.Pressure(sim.Map.Index(d.Info.x, d.Info.y - 1)) > 90f) { shut = d; break; }
        bool breathOk = false;
        string breathNote = "no open shutter";
        if (shut != null)
        {
            CrewMember under = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.InMachine == null && !c.Dead);
            Vector2 up0 = under.Position;
            bool ai0 = sim.CrewAiDisabled;
            sim.CrewAiDisabled = true;
            sim.Rejuvenate(under);
            sim.Teleport(under, new Vector2(shut.Info.x + 0.5f, shut.Info.y + 0.5f));
            shut.Open = false;
            for (int k = 0; k < 60; k++) sim.Tick(0.1f);
            breathOk = under.Oxy < 1f && under.Brute < 1f && !under.Dead;
            breathNote = shut.Info.type + " at " + shut.Info.x + "," + shut.Info.y + ": oxy " + under.Oxy.ToString("0.0") + " brute " + under.Brute.ToString("0.0");
            shut.Open = true;
            sim.Teleport(under, up0);
            sim.CrewAiDisabled = ai0;
        }
        Check(breathOk, "under shut shutters you breathe the room's air (" + breathNote + ")");
        Check(sim.Map.CycledPairs >= 30 && cycOk && corpseOk, "airlock pairs cycle like BM (" + cycNote + "), and shut over someone lying in the doorway: " + corpseOk);
        sim.CrewAiDisabled = kFrozen;
    }

    /// <summary>Air alarms (airalarm.dm), wall mounts, flashers (flasher.dm), the portable scrubber.</summary>
    static void RunAlarmsAndMounts(StationSim sim)
    {
        bool aFrozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        // TLV: 101 kPa of air is fine, 85 kPa a warning, 70 kPa danger; 2 kPa of plasma partial pressure is danger
        Machine al = sim.MachinesOf("air_alarm").Find(m => !StationSim.NoChecks(m) && sim.EnvPowered(m.Area) && !sim.Atmos.IsBlocked(sim.Map.Index(m.X, m.Y)));
        int ai = sim.Map.Index(al.X, al.Y);
        float[] part = new float[7]; int[] gd = new int[7]; float p, t; int pd, td;
        float o2 = sim.Atmos.O2[ai], n2 = sim.Atmos.N2[ai], pl = sim.Atmos.Plasma[ai];
        int d0 = sim.AlarmDanger(al, out p, out t, part, gd, out pd, out td);
        sim.Atmos.O2[ai] = o2 * 0.85f; sim.Atmos.N2[ai] = n2 * 0.85f;
        int d1 = sim.AlarmDanger(al, out p, out t, part, gd, out pd, out td);
        sim.Atmos.O2[ai] = o2 * 0.7f; sim.Atmos.N2[ai] = n2 * 0.7f;
        int d2 = sim.AlarmDanger(al, out p, out t, part, gd, out pd, out td);
        sim.Atmos.O2[ai] = o2; sim.Atmos.N2[ai] = n2;
        sim.Atmos.Plasma[ai] = 2f * sim.Map.File.width * 0f + 2f;   // 2 mol ≈ 1.95 kPa at 293 K in 2500 L
        int dpl = sim.AlarmDanger(al, out p, out t, part, gd, out pd, out td);
        sim.Atmos.Plasma[ai] = pl;
        Check(d0 == 0 && d1 == 1 && d2 == 2 && dpl == 2, "air alarm TLVs (BM): normal air 0, 85 % pressure 1, 70 % pressure 2, plasma 2 mol " + part[3].ToString("0.00") + " kPa → 2");
        // modes: Panic siphons the area (vents siphon without checks, scrubbers siphon widenet); Filtering puts it back
        sim.SetAlarmMode(al, StationSim.AlarmPanic);
        Machine av = sim.Machines.Find(m => m.Area == al.Area && m.Cls == "vent" && !StationSim.IsSiphon(m));
        Machine ascr = sim.Machines.Find(m => m.Area == al.Area && m.Cls == "scrubber");
        bool panic = (av == null || (av.VentSiphon && !av.VentChecks)) && (ascr == null || (ascr.ScrubSiphon && ascr.Widenet));
        sim.SetAlarmMode(al, StationSim.AlarmRefill);
        bool refill = av == null || (!av.VentSiphon && Mathf.Abs(av.Target - 3f * StationSim.OneAtm) < 0.1f);
        sim.SetAlarmMode(al, StationSim.AlarmScrubbing);
        bool back = (av == null || (!av.VentSiphon && Mathf.Abs(av.Target - StationSim.OneAtm) < 0.1f)) && (ascr == null || (!ascr.ScrubSiphon && !ascr.Widenet));
        CrewMember noAccess = sim.Crew.Find(c => !c.IsPlayer && !c.Access.Has(24) && !c.Access.Has(10));
        string denied = sim.UseAirAlarmMode(noAccess, al, StationSim.AlarmOff);
        Check(panic && refill && back && al.AlarmMode == StationSim.AlarmScrubbing && denied.Contains("Доступ"), "air alarm modes drive the area's vents and scrubbers (Panic, Refill, Filtering); without atmos access: " + denied);

        // decompression: an atmos tech switches the area's vents off while it is open to space, back on once sealed
        Int2 brCell = new Int2(-1, -1);
        for (int y = -3; y <= 3 && brCell.x < 0; y++)
            for (int x = -3; x <= 3 && brCell.x < 0; x++)
            {
                int bx = al.X + x, by = al.Y + y;
                if (!sim.Map.InBounds(bx, by) || sim.Map.IsSolid(bx, by) || sim.Map.DoorAt(bx, by) != null) continue;
                int bi = sim.Map.Index(bx, by);
                if (sim.Map.File.area[bi] == al.Area && !sim.Atmos.IsBlocked(bi) && !sim.Atmos.IsSpace(bi)) brCell = new Int2(bx, by);
            }
        bool cut = false, restored = false;
        if (brCell.x >= 0)
        {
            sim.Breach(brCell, "тест");
            sim.CutVentsForBreach(al.Area);
            cut = al.AlarmMode == StationSim.AlarmOff && (av == null || !av.On);
            sim.SealBreach(brCell);
            for (int k = 0; k < 25; k++) sim.Tick(0.1f);
            restored = al.AlarmMode == StationSim.AlarmScrubbing && (av == null || av.On);
            foreach (StationTask brT in sim.Tasks) if (brT.Kind == TaskKind.SealBreach && brT.Cell == brCell) brT.Done = true;
        }
        Check(cut && restored, "a breach in " + sim.Map.File.areas[al.Area].name + ": the atmos tech turns the alarm Off (vents stop feeding space), sealed it goes back to Filtering [cell " + brCell.x + "," + brCell.y + " cut " + cut + " restored " + restored + " mode " + al.AlarmMode + " vent " + (av != null ? av.On.ToString() : "-") + " breach " + sim.AreaHasBreach(al.Area) + "]");

        // wall mounts: an APC, a fire alarm, a newscaster belong to the wall, a click on the floor under them is not theirs
        Machine apc = sim.MachinesOf("apc").Find(m => sim.WallMounted(m));
        Check(apc != null && sim.FloorMachineAt(apc.Cell) == null && sim.MachinesOf("fire_alarm").TrueForAll(m => !sim.WallMounted(m) || sim.FloorMachineAt(m.Cell) != m),
              "wall mounts (APC at " + (apc != null ? apc.X + "," + apc.Y : "-") + ") are used by their own sprite, not by a click on the floor tile");

        // flasher button: everyone within 2 tiles of its flashers is knocked down 10 s, sunglasses protect; 15 s recharge
        Machine fb = sim.MachinesOf("flasher_button").Find(b => sim.MachinesOf("flasher").Exists(f => f.Info.id == b.Info.id && !string.IsNullOrEmpty(f.Info.id)));
        bool flOk = false;
        string flNote = "no flasher";
        if (fb != null)
        {
            Machine fl = sim.MachinesOf("flasher").Find(f => f.Info.id == fb.Info.id);
            CrewMember v = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && !sim.EyesProtected(c));
            Vector2 v0 = v.Position;
            Int2 near = new Int2(fl.X, fl.Y);
            sim.Teleport(v, new Vector2(near.x + 0.5f, near.y + 0.5f));
            v.Knockdown = 0f;
            fl.Timer = 0f;
            string r1 = sim.PressFlashButton(null, fb);
            bool down = v.Knockdown >= 9.9f;
            string r2 = sim.PressFlashButton(null, fb);
            v.Knockdown = 0f;
            sim.Teleport(v, v0);
            flOk = down && r2.Contains("перезаряж");
            flNote = r1 + " / again: " + r2;
        }
        Check(flOk && sim.MachinesOf("flasher").Count >= 9, "flashers (" + sim.MachinesOf("flasher").Count + "): " + flNote);

        // portable scrubber: 1000 L of its tile a cycle, plasma into its tank
        Machine ps = sim.MachinesOf("pscrubber").Find(m => m.Gas != null && !sim.Atmos.IsBlocked(sim.Map.Index(m.X, m.Y)) && !sim.Atmos.IsSpace(sim.Map.Index(m.X, m.Y)));
        bool psOk = false;
        string psNote = "no scrubber";
        if (ps != null)
        {
            int pi = sim.Map.Index(ps.X, ps.Y);
            sim.Atmos.Plasma[pi] = 10f;
            float tank0 = ps.Gas.Pl;
            ps.On = true;
            sim.PortableScrubberCycle(ps);
            psOk = Mathf.Abs(ps.Gas.Pl - tank0 - 4f) < 0.01f && Mathf.Abs(sim.Atmos.Plasma[pi] - 6f) < 0.01f;
            psNote = "tank +" + (ps.Gas.Pl - tank0).ToString("0.00") + ", tile " + sim.Atmos.Plasma[pi].ToString("0.00");
            ps.On = false;
            sim.Atmos.Plasma[pi] = 0f;
        }
        Check(psOk, "portable scrubber: 10 mol of plasma on its tile → 4 mol into the tank (1000 L of 2500 L): " + psNote);
        sim.CrewAiDisabled = aFrozen;
    }

    /// <summary>Small station things by BM: the space heater, fire alarms and firelocks, anomalies.</summary>
    static void RunSmallObjects(StationSim sim)
    {
        bool soFrozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        // space heater (spaceheater.dm): heatingPower 30000, efficiency 30000, its own 1000 cell
        Machine hm = sim.MachinesOf("heater").Find(m => !sim.Atmos.IsBlocked(sim.Map.Index(m.X, m.Y)) && sim.Atmos.Moles(sim.Map.Index(m.X, m.Y)) > 10f);
        int hi = hm != null ? sim.Map.Index(hm.X, hm.Y) : 0;
        bool hOk = false;
        string hNote = "no heater";
        if (hm != null)
        {
            sim.Atmos.Temp[hi] = 273.15f;
            float hc = sim.Atmos.HeatCapacity(hi);
            float req = Mathf.Min(20f * hc, 30000f), exp = 273.15f + req / hc;
            float cell0 = hm.Charge;
            hm.On = true; hm.Target = 293.15f; hm.HeaterSet = "auto";
            sim.SpaceHeaterCycle(hm);
            float got = sim.Atmos.Temp[hi];
            bool heat = Mathf.Abs(got - exp) < 0.05f && hm.HeaterMode == "heat" && Mathf.Abs(hm.Charge - (cell0 - req / 30000f)) < 0.001f;
            sim.Atmos.Temp[hi] = 273.15f;
            hm.HeaterSet = "cool";
            sim.SpaceHeaterCycle(hm);
            bool standby = hm.HeaterMode == "standby" && Mathf.Abs(sim.Atmos.Temp[hi] - 273.15f) < 0.01f;
            hm.Charge = 0.5f; hm.HeaterSet = "auto";
            sim.SpaceHeaterCycle(hm);
            bool dead = !hm.On;
            hm.Charge = hm.Capacity;
            sim.Atmos.Temp[hi] = 293.15f;
            hOk = heat && standby && dead;
            hNote = "273 K → " + got.ToString("0.00") + " K (BM " + exp.ToString("0.00") + "), cell −" + (req / 30000f).ToString("0.000") + "; «cool» idles in the cold; an empty cell switches it off";
        }
        Check(hOk && sim.MachinesOf("heater").Count >= 20, "space heater: " + hNote);

        // fire alarm: pulled by hand, the area's firelocks shut; pulled again, they open
        Machine fa = sim.MachinesOf("fire_alarm").Find(m => sim.Powered(m) && sim.FirelocksOf(m.Area).Count >= 2);
        bool faOk = false;
        string faNote = "no alarm with firelocks";
        if (fa != null)
        {
            List<DoorState> fl = sim.FirelocksOf(fa.Area);
            fa.Timer = 0f;
            string pull = sim.UseFireAlarm(null, fa);
            bool shut = sim.AreaFire[fa.Area] && fl.TrueForAll(d => !d.Open || d.Welded) && !sim.Map.Passable(fl[0].Info.x, fl[0].Info.y, null);
            string reset = sim.UseFireAlarm(null, fa);
            bool open = !sim.AreaFire[fa.Area] && fl.Exists(d => d.Open);
            // a crowbar pries a shut firelock open
            fl[0].Open = false;
            string pry = sim.PryFirelock(null, fl[0]);
            bool pried = fl[0].Open;
            // heat at the alarm sets it off by itself (temperature_expose: above T0C + 200)
            fa.Timer = 0f;
            int ti = sim.Map.Index(fa.X, fa.Y);
            float t0 = sim.Atmos.Temp[ti];
            sim.Atmos.Temp[ti] = 600f;
            sim.Tick(0.6f);
            bool auto = sim.AreaFire[fa.Area];
            sim.Atmos.Temp[ti] = t0;
            sim.FireReset(fa.Area);
            faOk = shut && open && pried && auto;
            faNote = sim.Map.File.areas[fa.Area].name + ", " + fl.Count + " firelocks: " + pull + " / " + reset + " / " + pry + " / auto at 600 K " + auto;
        }
        Check(faOk && sim.FirelockCount > 250 && sim.MachinesOf("fire_alarm").Count > 100, "fire alarms and firelocks (" + sim.FirelockCount + " firelocks): " + faNote);

        // anomalies: the analyzer reads the frequency and code, the right signal neutralizes it and drops its core
        Int2 an0 = new Int2(-1, -1);
        foreach (Int2 h in sim.Map.Hallway) if (!sim.Map.IsSolid(h.x, h.y) && sim.Map.DoorAt(h.x, h.y) == null && !sim.Atmos.IsSpace(sim.Map.Index(h.x, h.y))) { an0 = h; break; }
        Anomaly an = sim.SpawnAnomaly("flux", an0);
        bool task = sim.Tasks.Exists(t => !t.Done && t.Kind == TaskKind.Anomaly);
        string read = sim.AnalyzeAnomaly(an);
        CrewMember aw = sim.Crew.Find(c => !c.IsPlayer && c.CanAct);
        sim.SendSignal(aw, an.Freq, an.Code == 100 ? 1 : an.Code + 1);
        bool still = sim.Anomalies.Contains(an);
        string sent = sim.SendSignal(aw, an.Freq, an.Code);
        bool gone = !sim.Anomalies.Contains(an) && sim.Items.Exists(e => e.Def.type.StartsWith("/obj/item/assembly/signaler/anomaly") && (e.Pos - an.Center).magnitude < 0.6f);
        Check(task && read.Contains(StationSim.FormatFreq(an.Freq)) && still && gone,
              "anomaly: scientists get the job, " + read + " A wrong code does nothing; the right one: " + sent + " (the core drops)");
        // grav pulls loose things within 4 tiles; pyro breathes plasma and oxygen every 10 s; out of time it detonates
        Anomaly ga = sim.SpawnAnomaly("grav", an0);
        ItemEntity pulled = sim.SpawnItem("/obj/item/wrench", ga.Center + new Vector2(3f, 0f));
        Vector2 p0 = pulled.Pos;
        sim.AnomalyEffect(ga);
        bool pulledOk = pulled.Pos != p0 && (pulled.Pos - ga.Center).magnitude < (p0 - ga.Center).magnitude;
        sim.Anomalies.Remove(ga);
        sim.Destroy(pulled);
        Anomaly pa = sim.SpawnAnomaly("pyro", an0);
        float pl0 = 0f;
        for (int k = 0; k < 5; k++) { pl0 = sim.Atmos.Plasma[sim.Map.Index(pa.Cell.x, pa.Cell.y)]; sim.AnomalyEffect(pa); }
        bool pyroOk = sim.Atmos.Plasma[sim.Map.Index(pa.Cell.x, pa.Cell.y)] > pl0 + 1f;
        sim.Anomalies.Remove(pa);
        sim.Atmos.Plasma[sim.Map.Index(pa.Cell.x, pa.Cell.y)] = 0f;
        Anomaly fa2 = sim.SpawnAnomaly("bluespace", an0);
        fa2.DeathTime = sim.Elapsed;
        fa2.Timer = 0f;
        sim.Tick(0.1f);
        Check(pulledOk && pyroOk && !sim.Anomalies.Contains(fa2), "gravitational anomaly pulls a wrench closer, pyroclastic breathes plasma and oxygen, an anomaly out of its 99 s is gone");
        foreach (StationTask t in sim.Tasks) if (t.Kind == TaskKind.Anomaly) t.Done = true;
        sim.CrewAiDisabled = soFrozen;
    }

    /// <summary>The antimatter engine (BM antimatter/control.dm, shielding.dm) and the incinerator turbine (turbine.dm).</summary>
    static void RunEngines(StationSim sim)
    {
        CrewMember ae = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
        bool aeFrozen = sim.CrewAiDisabled;
        sim.CrewAiDisabled = true;
        for (int h = 0; h < ae.Hands.Length; h++) if (ae.Hands[h] != null) sim.Destroy(ae.Hands[h]);
        // a free 4 x 3 floor for a control unit and a 3 x 3 reactor
        Int2 origin = new Int2(-1, -1);
        foreach (Int2 hcell in sim.Map.Hallway)
        {
            bool ok = true;
            for (int dy = 0; dy < 3 && ok; dy++)
                for (int dx = -1; dx < 3 && ok; dx++)
                {
                    int x = hcell.x + dx, y = hcell.y + dy;
                    if (!sim.Map.InBounds(x, y) || sim.Map.IsSolid(x, y) || sim.MachineAt(new Int2(x, y)) != null || sim.Map.DoorAt(x, y) != null) ok = false;
                    else foreach (int k in sim.Map.ObjectsAt(x, y)) if (!sim.Map.Removed[k] && sim.Map.File.objects[k].kind != "decal" && sim.Map.File.objects[k].kind != "lattice") ok = false;
                }
            if (ok) { origin = hcell; break; }
        }
        ItemEntity aeTool = sim.SpawnItem("/obj/item/multitool", ae.Position);
        sim.Give(ae, aeTool);
        ae.Position = new Vector2(origin.x - 0.5f, origin.y + 1.5f);
        ItemEntity aePack = sim.SpawnItem(StationSim.AmeControlPack, ae.Position);
        string aeCtl = aePack != null ? sim.DeployAmeControl(ae, aePack) : "no pack";
        Machine au = sim.MachineAt(new Int2(origin.x - 1, origin.y + 1));
        for (int dy = 0; dy < 3; dy++)
            for (int dx = 0; dx < 3; dx++)
            {
                ae.Position = new Vector2(origin.x + dx + 0.5f, origin.y + dy + 0.5f);
                ItemEntity sp = sim.SpawnItem(StationSim.AmeShieldPack, ae.Position);
                if (sp != null) sim.DeployAmeShield(ae, sp);
            }
        int aeParts = sim.MachinesOf("ame_shield").FindAll(s => s.AmeControl == au).Count;
        Check(origin.x >= 0 && au != null && au.Cls == "ame" && aeParts == 9 && au.AmeCores == 1,
              "antimatter: the packed control unit unfolds (" + aeCtl + "), a multitool unpacks 9 reactor sections around it — " + aeParts + " linked, " + (au != null ? au.AmeCores : 0) + " core (the one with reactor on all 8 sides)");
        ItemEntity jar = sim.SpawnItem(StationSim.AmeJar, ae.Position);
        float jarFuel = jar.Charge;
        sim.AmeInsertJar(ae, au, jar);
        sim.AmeToggle(au);
        for (int k = 0; k < 4; k++) sim.AmeProcess(au);
        Check(jarFuel == 10000f && au.On && Mathf.Abs(au.AmeStored - 800000f) < 1f && Mathf.Abs(au.AmeFuel - 9998f) < 0.01f,
              "injection 2 into 1 core every 4th cycle: (2 / 1) × 2 × 200 kW = " + (au.AmeStored / 1000f).ToString("0") + " kW, the jar 10000 → " + au.AmeFuel.ToString("0"));
        sim.AmeSetInjection(au, 13);
        Vector2 aeAt = au.Center;
        for (int k = 0; k < 40 && sim.Machines.Contains(au); k++) sim.AmeProcess(au);
        Check(!sim.Machines.Contains(au) && sim.MachinesOf("ame_shield").FindAll(s => (s.Center - aeAt).magnitude < 4f).Count == 0,
              "injecting 15 into one core (more than 10 over): 20 stability a time — the core fails and the reactor blows up");
        sim.Destroy(aeTool);
        sim.Rejuvenate(ae);

        // the turbine: hot gas in the burn chamber, the starter on
        Machine comp = sim.Compressor;
        Machine turb = comp != null ? comp.Link : null;
        Int2 inlet = comp != null ? sim.CompressorInlet(comp) : new Int2(0, 0);
        int ii = sim.Map.Index(inlet.x, inlet.y);
        sim.Atmos.AddMoles(ii, AtmosGrid.GN2, 400f, 1500f);
        string tStart = comp != null ? sim.ToggleTurbineStarter(comp) : "no compressor";
        float tRpm = 0f, tGen = 0f, tExpect = 0f;
        for (int k = 0; k < 40 && comp != null; k++)
        {
            sim.CompressorProcess(comp);
            tRpm = comp.Charge;
            sim.TurbineProcess(turb);
            tGen = turb.Draw;
            tExpect = Mathf.Sqrt(tRpm / 100000f) * 100f;
        }
        Check(comp != null && turb != null && tRpm > 1000f && tGen > 10f && Mathf.Abs(tGen - tExpect) < 0.01f,
              "turbine: the compressor takes the burn chamber's hot gas (" + tStart + "), " + Mathf.RoundToInt(tRpm) + " RPM → √(rpm / 1e5) × 100 kW = " + tGen.ToString("0.0") + " kW");
        if (comp != null) comp.On = false;

        // heat exchanging pipes radiate into space (BM temperature_interact, 0.1 of the shared heat a cycle)
        PipeSeg he = sim.Pipes.Find(q => q.Kind == "he" && q.Net >= 0 && sim.Atmos.IsSpace(sim.Map.Index(q.X, q.Y)));
        GasMix heNet = he != null ? sim.PipeNet(he.Net) : null;
        if (heNet != null) { if (heNet.Moles < 1f) heNet.N2 += 50f; heNet.Temp = 600f; }
        for (int t = 0; t < 50; t++) sim.Tick(0.1f);
        Check(heNet != null && heNet.Temp < 590f, "heat exchanging pipes in space cool their gas: 600 → " + (heNet != null ? heNet.Temp.ToString("0") : "-") + " K in 5 s");
        // the atmos waste relief valve opens at 3 atm and lets the pipe out to its tile down to 2 atm
        Machine rv = sim.MachinesOf("relief").Find(r => r.PipeA >= 0);
        GasMix rvNet = rv != null ? sim.PipeNet(rv.PipeA) : null;
        float rvP0 = 0f;
        if (rvNet != null) { rvNet.N2 += StationSim.MolesForTest(400f, rvNet.Pressure, rvNet.Volume, rvNet.Temp); rvP0 = rvNet.Pressure; }
        bool rvOpened = false;
        for (int t = 0; t < 30; t++) { sim.Tick(0.1f); if (rv != null && rv.Opened) rvOpened = true; }
        Check(rv != null && rvOpened && !rv.Opened && rvNet.Pressure < 203f && rvNet.Pressure < rvP0 - 100f, "the relief valve opens above 3 atm, vents and closes again below 2 atm (" + rvP0.ToString("0") + " → " + (rvNet != null ? rvNet.Pressure.ToString("0") : "-") + " kPa)");
        sim.CrewAiDisabled = aeFrozen;
    }

    /// <summary>BM thermomachines (thermomachine.dm) and the P.A.C.M.A.N. (port_gen.dm).</summary>
    static void RunThermoPacman(StationSim sim)
    {
        List<Machine> th = sim.MachinesOf("thermo").FindAll(m => sim.OnStation(m.X, m.Y));   // the station's own
        List<Machine> fr = th.FindAll(m => StationSim.IsFreezer(m)), he = th.FindAll(m => !StationSim.IsFreezer(m));
        Check(th.Count == 14 && fr.TrueForAll(m => Mathf.Abs(m.TMin - 73.15f) < 0.01f && m.HeatCap == 5000f) && he.TrueForAll(m => Mathf.Abs(m.TMax - 573.15f) < 0.01f)
              && fr.FindAll(m => m.Type.Contains("/on")).TrueForAll(m => Mathf.Abs(m.Target - 73.15f) < 0.01f),
              "14 thermomachines with stock parts: 5000 J/K, freezers down to 73.15 K (running ones set there), heaters up to 573.15 K");
        Machine tf = fr[0];
        GasMix tg = GasMix.Air(101.325f, 70f);
        float thc = tg.HeatCapacity, texp = (5000f * 73.15f + thc * tg.Temp) / (5000f + thc), told = tg.Temp;
        tf.Target = 73.15f;
        sim.ThermoCycle(tf, tg);
        Check(Mathf.Abs(tg.Temp - texp) < 0.01f && Mathf.Abs(tf.Draw - 5000f * (told - tg.Temp) / 10f / 1000f) < 0.01f,
              "one cycle: (5000·73.15 + C·293.15)/(5000 + C) = " + tg.Temp.ToString("0.00") + " K, drawing heat_capacity·ΔT/10 = " + tf.Draw.ToString("0.0") + " kW");
        Machine tnet = th.Find(m => m.PipeA >= 0 && StationSim.IsFreezer(m));
        GasMix tpipe = tnet != null ? sim.PipeNet(tnet.PipeA) : null;
        float tp0 = tpipe != null ? tpipe.Temp : 0f;
        bool tOn0 = tnet != null && tnet.On;
        float tT0 = tnet != null ? tnet.Target : 0f;
        if (tnet != null) { tnet.On = true; tnet.Target = tnet.TMin; }
        Repower(sim);
        for (int t = 0; t < 100; t++) sim.Tick(0.1f);
        Check(tpipe != null && tpipe.Temp < tp0 - 5f, "a running freezer cools its pipe net: " + tp0.ToString("0") + " → " + (tpipe != null ? tpipe.Temp.ToString("0") : "-") + " K in 10 s (" + (tnet != null ? sim.Map.File.areas[tnet.Area].name : "") + ")");
        if (tnet != null) { tnet.On = tOn0; tnet.Target = tT0; tpipe.Temp = tp0; }

        List<Machine> gens = sim.MachinesOf("generator").FindAll(m => sim.OnStation(m.X, m.Y));   // the station's own
        Machine g = gens[0];
        CrewMember gc = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
        string gNoFuel = sim.PacmanToggle(g);
        ItemEntity gSheets = sim.SpawnItem(StationSim.PlasmaSheet, gc.Position);
        gSheets.Amount = 60;
        string gLoad = sim.PacmanFuel(gc, g, gSheets);
        Check(gens.Count == 3 && !g.On && g.Sheets == 50 && gSheets.Amount == 10, "PACMAN: no start without fuel (" + gNoFuel + "); 60 sheets → 50 loaded, 10 left (" + gLoad + ")");
        sim.PacmanToggle(g);
        float gPower = sim.PacmanPower(g);
        sim.PacmanCycleOnce(g);
        bool gFirst = g.Sheets == 49 && Mathf.Abs(g.SheetLeft - (1f - 1f / 260f)) < 1e-4f;
        for (int k = 0; k < 260; k++) sim.PacmanCycleOnce(g);
        float gHeat = g.Heat;
        Check(g.On && gPower == 10000f && gFirst && g.Sheets == 48 && gHeat >= 66f && gHeat <= 86f,
              "output 1: 10 kW, a sheet lasts 260 cycles of 2 s (49 → 48 after 261), heat settles in 66–86 (" + Mathf.RoundToInt(gHeat) + ")");
        sim.PacmanPowerLevel(g, 10);
        string gEjectOn = sim.PacmanEject(g);
        sim.PacmanToggle(g);
        for (int k = 0; k < 60; k++) sim.PacmanCycleOnce(g);
        string gEject = sim.PacmanEject(g);
        foreach (ItemEntity e in sim.Items.ToArray()) if (e.Def.type == StationSim.PlasmaSheet && e.Holder == null && e.Container == null && ((e.Pos - g.Center).magnitude < 1.5f || e == gSheets)) sim.Destroy(e);
        Check(g.PowerOutput == 4 && sim.PacmanPower(g) == 40000f && gEjectOn.Contains("остановите") && g.Sheets == 0 && g.Heat < gHeat && !g.On,
              "output tops at 4 (40 kW); fuel comes out only when stopped (" + gEject + "), a stopped generator cools by 2 a cycle");
    }

    static Vector2 FreeNear(StationSim sim, Machine m, CrewMember c, int r0, int r1)
    {
        for (int r = r0; r <= r1; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) == r && sim.Map.Passable(m.X + dx, m.Y + dy, c.Access))
                        return new Vector2(m.X + dx + 0.5f, m.Y + dy + 0.5f);
        return m.Center;
    }

    /// <summary>BM telephones (modular_bluemoon phone.dm): nets, ringing, busy, voicemail, the cord, DND, bots answering.</summary>
    static void RunPhones(StationSim sim)
    {
        List<Machine> ph = sim.Phones.FindAll(m => sim.OnStation(m.X, m.Y));   // the station's (CentCom and Lavaland have their own)
        int phCmd = ph.FindAll(m => m.Phone.Category == StationSim.PhoneCommand).Count;
        Check(ph.Count == 28 && phCmd == 9, "BoxStation's 28 telephones (9 command lines) are on the net (" + ph.Count + ", " + phCmd + ")");
        Machine pa = ph.Find(m => m.Phone.Category == StationSim.PhonePublic);
        Machine pb = ph.Find(m => m.Phone.Category == StationSim.PhonePublic && m != pa && (m.Center - pa.Center).magnitude > 25f);
        Machine pc = ph.Find(m => m.Phone.Category == StationSim.PhoneCommand);
        List<Machine> bookA = sim.PhoneBook(pa), bookC = sim.PhoneBook(pc);
        HashSet<string> phIds = new HashSet<string>();
        foreach (Machine m in ph) phIds.Add(m.Phone.Id);
        Check(!bookA.Exists(m => m.Phone.Category == StationSim.PhoneCommand) && bookC.Exists(m => m.Phone.Category == StationSim.PhoneCommand) && bookC.Exists(m => m.Phone.Category == StationSim.PhonePublic) && phIds.Count == ph.Count,
              "the nets go one way: a public phone sees " + bookA.Count + " public lines, a command phone " + bookC.Count + " (both nets); every phone has its own name (\"" + pa.Phone.Id + "\")");

        sim.CrewAiDisabled = true;
        foreach (Machine m in ph) sim.HangUp(m);   // bots may be on the line right now (they call each other every few minutes)
        List<CrewMember> phCrew = sim.Crew.FindAll(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && !c.Cuffed && c.InMachine == null && c.Obj.Kind != ObjKind.Phone && c.Obj.Kind != ObjKind.Escort);
        CrewMember a = phCrew[0], b = phCrew[1], x = phCrew[2];
        sim.Teleport(a, FreeNear(sim, pa, a, 1, 2));
        sim.Teleport(b, FreeNear(sim, pb, b, 1, 2));
        sim.Teleport(x, FreeNear(sim, pc, x, 1, 2));
        foreach (CrewMember c in new[] { a, b, x }) c.Obj = new Objective { Kind = ObjKind.Phone, Timer = 999f };
        string phDial = sim.CallPhone(a, pa, pb.Phone.Id);
        Check(pa.Phone.Outbound == pb && pb.Phone.Inbound == pa && pb.Phone.LastCaller == pa.Phone.Id && pb.Phone.Callers.Count >= 1 && pb.Phone.Callers[pb.Phone.Callers.Count - 1].StartsWith(pa.Phone.Id) && a.Handset == pa,
              "a call: the caller takes the handset, the other phone rings with the caller's name (" + phDial + ")");
        string phBusy = sim.CallPhone(x, pc, pb.Phone.Id);
        Check(phBusy.Contains("занята") && pc.Phone.Outbound == null, "a ringing phone is a busy line: voicemail (" + phBusy + ")");
        sim.HangUp(pc);
        for (int t = 0; t < 310; t++) sim.Tick(0.1f);
        Check(pa.Phone.Outbound == null && pb.Phone.Inbound == null, "nobody picks up in 30 s: the call goes to voicemail");

        sim.HangUp(pa);
        sim.CallPhone(a, pa, pb.Phone.Id);
        string phPick = sim.PickUpPhone(b, pb);
        sim.Say(a, "проверка связи");
        string phHeard = pb.Phone.Heard;
        Check(pb.Phone.Holder == b && pa.Phone.Timeout < 0f && phHeard == "проверка связи", "picked up (" + phPick + "): speech goes from handset to handset (\"" + phHeard + "\")");
        sim.RaisePhone(b);
        int phMuffled = sim.PhoneMuffled;
        sim.Say(a, "второй раз");
        Check(sim.PhoneMuffled == phMuffled + 1 && pb.Phone.Heard != "второй раз", "a lowered handset hears only muffled sounds");
        a.Position = pa.Center + new Vector2(5f, 0f);
        sim.Tick(0.1f);
        Check(a.Handset == null && pa.Phone.Holder == null && pb.Phone.Inbound == null, "the cord reaches 3 tiles: walk off and the handset goes back, the call ends");
        sim.HangUp(pb);
        sim.ToggleDnd(pb);
        bool phDnd = !sim.PhoneBook(pa).Contains(pb);
        sim.ToggleDnd(pb);
        Check(phDnd && sim.PhoneBook(pa).Contains(pb), "Do Not Disturb takes a phone off the phone book");
        foreach (CrewMember c in new[] { a, b, x }) c.Obj = new Objective();
        sim.CrewAiDisabled = false;

        // bots: one dials, the ring brings the nearest free crew member, they greet, ask, answer and hang up
        CrewMember d = phCrew[3];
        sim.Teleport(a, FreeNear(sim, pa, a, 1, 2));
        sim.Teleport(d, FreeNear(sim, pb, d, 3, 5));
        d.Obj = new Objective();
        a.Obj = new Objective { Kind = ObjKind.Phone, Machine = pa, Dest = pb, Stage = 10, Timer = 60f, Text = "звонит по телефону" };
        CrewMember phAnswer = null;
        string phGreet = null, phAsk = null;
        for (int t = 0; t < 600; t++)
        {
            sim.Tick(0.1f);
            if (pb.Phone.Holder != null && phAnswer == null) phAnswer = pb.Phone.Holder;
            if (phGreet == null && pa.Phone.Heard != null && pa.Phone.Heard.Contains(pb.Phone.Id)) phGreet = pa.Phone.Heard;
            if (phAsk == null && pb.Phone.Heard != null && pb.Phone.Heard.Contains(pa.Phone.Id)) phAsk = pb.Phone.Heard;
            if (phAsk != null && pa.Phone.Holder == null && pb.Phone.Holder == null) break;
        }
        Check(phAnswer != null && phAnswer != a && phGreet != null && phAsk != null && pa.Phone.Holder == null && pb.Phone.Holder == null,
              "bots on the phone: " + (phAnswer != null ? phAnswer.Name : "nobody") + " answers (\"" + phGreet + "\"), the caller asks (\"" + phAsk + "\"), both hang up");
    }

    /// <summary>BM chemistry machines: ChemMaster / CondiMaster, the All-In-One Grinder, the chem heater.</summary>
    static void RunChemMachines(StationSim sim)
    {
        List<Machine> cmM = sim.MachinesOf("chem_master"), cmG = sim.MachinesOf("grinder"), cmH = sim.MachinesOf("chem_heater");
        Check(cmM.Count >= 8 && cmM.Exists(m => StationSim.IsCondiMaster(m)) && cmG.Count >= 11 && cmH.Count >= 2,
              "the map's ChemMasters (" + cmM.Count + ", CondiMasters among them), grinders (" + cmG.Count + ") and chem heaters (" + cmH.Count + ") work as machines");
        CrewMember cmC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
        for (int h = 0; h < cmC.Hands.Length; h++) if (cmC.Hands[h] != null) sim.Destroy(cmC.Hands[h]);

        // ChemMaster: 30 u into the buffer, 3 pills of 10 u named after it; the CondiMaster makes no pills
        Machine cm = cmM.Find(m => !StationSim.IsCondiMaster(m));
        ItemEntity cmB = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/glass/beaker"), cmC.Position, true);
        cmB.Chem = new ReagentHolder(cmB.Def.volume);
        cmB.Chem.Add("/datum/reagent/water", 30f, 293f);
        sim.Give(cmC, cmB);
        sim.InsertBeaker(cmC, cm, cmB);
        sim.ChemTransfer(cm, "/datum/reagent/water", 30f, true);
        float cmBuf = cm.Chem.Total;
        int pills0 = sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/pill").Count;
        string cmMade = sim.ChemCreate(cmC, cm, "pill", 3, "");
        List<ItemEntity> cmPills = sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/pill" && e.Label != null && e.Chem != null && Mathf.Abs(e.Chem.Total - 10f) < 0.01f);
        Machine condi = cmM.Find(m => StationSim.IsCondiMaster(m));
        if (condi.Chem.Total <= 0f) condi.Chem.Add("/datum/reagent/water", 20f, 293f);
        string cmCondiPill = sim.ChemCreate(cmC, condi, "pill", 1, "");
        string cmCondiPack = sim.ChemCreate(cmC, condi, "condimentPack", 1, "");
        Check(cmBuf == 30f && cmPills.Count == 3 && cm.Chem.Total < 0.01f && cmB.Chem.Total < 0.01f && cmCondiPill == null && cmCondiPack != null,
              "ChemMaster: 30 u from the beaker into the buffer, 3 pills of 10 u (" + cmMade + "); the CondiMaster makes packs, not pills");
        // pill cap: 120 u as 2 pills → 50 u each, 20 u stay in the buffer (vol_each_max = min(50, total / amount))
        cm.Chem.Add("/datum/reagent/water", 100f, 293f);
        sim.ChemCreate(cmC, cm, "pill", 2, "cap");
        Check(sim.Items.FindAll(e => e.Label == "cap таблетка" && e.Chem != null && Mathf.Abs(e.Chem.Total - 50f) < 0.01f).Count == 2 && Mathf.Abs(cm.Chem.Total) < 0.01f,
              "a pill holds 50 u at most (100 u → two pills of 50)");
        foreach (ItemEntity e in sim.Items.ToArray()) if (e.Def.type.StartsWith("/obj/item/reagent_containers/pill") && e.Label != null) sim.Destroy(e);
        sim.EjectBeaker(null, cm);

        // grinder: wheat gives its nutriment as flour; 2 plasma glass sheets give 40 silicon + 20 plasma (stack × size)
        Machine gr = cmG[0];
        ItemEntity grB = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/glass/beaker/large") ?? sim.Content.Item("/obj/item/reagent_containers/glass/beaker"), cmC.Position, true);
        grB.Chem = new ReagentHolder(grB.Def.volume);
        sim.Give(cmC, grB);
        sim.InsertBeaker(cmC, gr, grB);
        ItemEntity wheat = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/grown/wheat"), cmC.Position, true);
        float wheatNut = wheat.Chem != null ? wheat.Chem.Amount("/datum/reagent/consumable/nutriment") : 0f;
        sim.Give(cmC, wheat);
        sim.GrinderInsert(cmC, gr, wheat);
        ItemEntity glass = sim.SpawnItem(sim.Content.Item("/obj/item/stack/sheet/plasmaglass"), cmC.Position, true);
        glass.Amount = 2;
        sim.Give(cmC, glass);
        sim.GrinderInsert(cmC, gr, glass);
        Repower(sim);
        string grRun = sim.GrinderRun(cmC, gr, false);
        float flour = grB.Chem.Amount("/datum/reagent/consumable/flour"), si = grB.Chem.Amount("/datum/reagent/silicon"), pl = grB.Chem.Amount("/datum/reagent/toxin/plasma");
        Check(wheatNut > 0f && Mathf.Abs(flour - wheatNut) < 0.01f && Mathf.Abs(si - 40f) < 0.01f && Mathf.Abs(pl - 20f) < 0.01f && gr.Contents.Count == 0,
              "grinder: wheat → " + flour + " u flour (its nutriment " + wheatNut + "), 2 plasma glass → 40 silicon + 20 plasma (" + grRun + ")");
        // mixing: 30 u milk → 2 butter blocks
        grB.Chem.Clear();
        grB.Chem.Add("/datum/reagent/consumable/milk", 30f, 293f);
        gr.Timer = 0f;
        int butter0 = sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/butter").Count;
        sim.GrinderMix(cmC, gr);
        Check(sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/butter").Count == butter0 + 2 && grB.Chem.Amount("/datum/reagent/consumable/milk") < 0.01f,
              "grinder «mix»: 30 u milk → 2 butter blocks (MILK_TO_BUTTER_COEFF 15)");
        sim.EjectBeaker(null, gr);

        // chem heater: 10 % of the gap every 2 s → after 20 s about 1 − 0.95^20 ≈ 64 % of the way from 293 K to 500 K
        Machine ht = cmH[0];
        ItemEntity htB = grB;
        htB.Chem.Clear();
        htB.Chem.Add("/datum/reagent/water", 30f, 293f);
        htB.Chem.Temperature = 293f;
        sim.Give(cmC, htB);
        sim.InsertBeaker(cmC, ht, htB);
        ht.Target = 500f;
        ht.On = true;
        Repower(sim);
        for (int t = 0; t < 200; t++) sim.Tick(0.1f);
        float htT = htB.Chem.Temperature;
        Check(htT > 400f && htT < 450f, "chem heater: 20 s towards 500 K brings 293 K water to " + Mathf.RoundToInt(htT) + " K (BM 10 % of the gap per 2 s)");
        ht.On = false;
        sim.EjectBeaker(null, ht);
    }

    /// <summary>BlueMoon mail: SSmail, the letters, the mail bag, the dispenser and the bots that carry it. Last, because it
    /// lets the station run for minutes.</summary>
    static void RunMail(StationSim sim)
    {
        // BlueMoon mail (SSmail, mail.dm): patterns filtered by species, the crate arrives at cargo, only the recipient opens,
        // the letter is written for them, unopened mail disappears after 20 min, a cargo worker carries a letter to its recipient
        {
            MailPattern mlCookies = System.Array.Find(StationSim.MailPatterns, x => x.id == "family_babushka_cookies");
            CrewMember mlR = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c.Profile != null && c.Profile.species == "human" && c.Department != "supply");
            CrewMember mlOther = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct && c != mlR && c.Department != "supply");
            // a synthetic is never sent grandma's cookies (blacklisted_species = MAIL_RECIPIENT_SYNTH)
            string mlSp = mlR.Profile.species;
            mlR.Profile.species = "ipc";
            bool mlSynthCookies = false;
            for (int i = 0; i < 300; i++) { MailPattern mlP = sim.ChooseMailPattern(mlR); if (mlP != null && mlP.id == "family_babushka_cookies") mlSynthCookies = true; }
            int mlSynthWeight = StationSim.MailWeight(mlCookies, mlR);
            mlR.Profile.species = mlSp;
            Check(StationSim.MailPatterns.Length >= 20 && mlCookies != null && !mlSynthCookies && mlSynthWeight == 0 && StationSim.MailWeight(mlCookies, mlR) == 100,
                  "mail patterns (" + StationSim.MailPatterns.Length + ", no adult ones): grandma's cookies weigh 100 for a human and never reach a synthetic");

            for (int h = 0; h < mlR.Hands.Length; h++) if (mlR.Hands[h] != null) sim.Destroy(mlR.Hands[h]);
            for (int h = 0; h < mlOther.Hands.Length; h++) if (mlOther.Hands[h] != null) sim.Destroy(mlOther.Hands[h]);
            sim.QueueMail(mlR, mlCookies);
            Machine mlCrate = sim.DeliverMailCrate();
            ItemEntity mlMail = mlCrate != null ? mlCrate.Contents.Find(e => e.Mail != null && e.Mail.Recipient == mlR && e.Def.type == "/obj/item/mail/package" && e.Mail.Pattern == "family_babushka_cookies") : null;   // SSmail may have queued them an ordinary letter too
            bool mlInBay = mlCrate != null && sim.Map.File.areas[sim.Map.File.area[sim.Map.Index(mlCrate.X, mlCrate.Y)]].department == "supply";
            Check(mlCrate != null && mlMail != null && mlMail.Def.type == "/obj/item/mail/package" && mlInBay && sim.SealedMail.Contains(mlMail),
                  "the mail crate lands in the cargo bay with a sealed package for its recipient (crate " + (mlCrate != null ? mlCrate.X + "," + mlCrate.Y : "none") + ", mail " + (mlMail != null ? mlMail.Def.type : "none") + ", bay " + mlInBay + ")");

            sim.ToggleCloset(mlOther, mlCrate);
            sim.PickUp(mlOther, mlMail);
            ItemEntity mlCookie = mlMail.Contents.Find(e => e.Def.type.Contains("cookie"));
            string mlLocked = mlCookie != null ? sim.TakeFromStorage(mlOther, mlMail, mlCookie) : "no cookie";
            string mlDenied = sim.OpenMail(mlOther, mlMail);
            Unhold(sim, mlOther, mlMail);
            sim.Give(mlR, mlMail);
            mlR.ActiveHand = mlR.Hands[0] == mlMail ? 0 : 1;   // Z on the package in the active hand (attack_self)
            string mlOk = sim.OpenMail(mlR, mlMail);
            ItemEntity mlLetter = mlR.Hands[1 - mlR.ActiveHand];
            string mlText = mlLetter != null ? StationSim.PaperText(mlLetter) : "";
            int mlCookies5 = mlMail.Contents.FindAll(e => e.Def.type.Contains("cookie")).Count;
            Check(mlLocked != null && mlDenied.StartsWith("ОТКАЗАНО") && mlMail.Mail.Opened && mlMail.Def.type == "/obj/item/mail/package/opened" && mlText.Contains("Записка от бабули")
                  && !mlText.Contains("%%") && !mlText.Contains("%-") && mlCookies5 == 5 && !sim.SealedMail.Contains(mlMail),
                  "a sealed package stays shut to others (" + mlDenied + "); its recipient opens it: the letter in the other hand, written for them, and 5 cookies inside [" + mlOk + " | locked=" + mlLocked + " opened=" + mlMail.Mail.Opened + " type=" + mlMail.Def.type + " letter=" + (mlLetter != null) + " cookies=" + mlCookies5 + " canAct=" + mlR.CanAct + "]");
            sim.Destroy(mlMail);
            if (mlLetter != null) sim.Destroy(mlLetter);

            // MAIL_DISAPPEAR_TIME: an unopened letter is gone after 20 minutes
            sim.QueueMail(mlR, mlCookies);
            Machine mlCrate2 = sim.DeliverMailCrate();
            ItemEntity mlOld = mlCrate2.Contents.Find(e => e.Mail != null);
            mlOld.Mail.ExpiresAt = sim.Elapsed - 1f;
            sim.MailFire();
            Check(!sim.Items.Contains(mlOld) && !mlCrate2.Contents.Contains(mlOld), "an unopened letter disappears after 20 minutes (MAIL_DISAPPEAR_TIME)");

            // the mail bag and the dispenser (BM mailmat): the bag sweeps a tile, the dispenser takes the bag and gives each
            // one their own mail; a wrench folds it into a crate that unfolds again
            Machine mmM = sim.MailmatNear(mlR.Position);
            CrewMember mmC = sim.Crew.Find(c => !c.IsPlayer && c.CanAct && c.Job != null && (c.Job.id == "cargo_tech" || c.Job.id == "qm"));
            for (int h = 0; h < mmC.Hands.Length; h++) if (mmC.Hands[h] != null) sim.Destroy(mmC.Hands[h]);
            sim.QueueMail(mlR, mlCookies); sim.QueueMail(mlOther, mlCookies); sim.QueueMail(mlR, mlCookies);
            Machine mmCrate = sim.DeliverMailCrate();
            sim.ToggleCloset(mmC, mmCrate);
            ItemEntity mmBag = sim.SpawnItem(StationSim.MailBag, mmC.Position);
            sim.Give(mmC, mmBag);
            int mmOnTile = sim.ItemsAt(mmCrate.Cell).FindAll(x => StationSim.MailBagTakes(x.Def) && x.Holder == null && x.Container == null).Count;
            int mmGot = sim.GatherMail(mmC, mmBag, mmCrate.Cell);
            int mmR0 = StationSim.MailFor(mmM, mlR), mmO0 = StationSim.MailFor(mmM, mlOther);
            string mmLoad = sim.MailmatBag(mmC, mmM, mmBag);
            int mmRIn = StationSim.MailFor(mmM, mlR), mmOIn = StationSim.MailFor(mmM, mlOther);
            Vector2 mmOther0 = mlOther.Position;
            mlOther.Position = mmM.Center + new Vector2(0f, -1f);
            string mmOtherRes = sim.MailmatDispense(mlOther, mmM);
            mlOther.Position = mmOther0;
            Check(mmM != null && mmBag.Def.storage == 40 && mmOnTile >= 3 && mmGot == Mathf.Min(40, mmOnTile) && mmRIn >= mmR0 + 2 && mmOIn >= mmO0 + 1
                  && StationSim.MailFor(mmM, mlOther) == 0 && StationSim.MailFor(mmM, mlR) == mmRIn,
                  "the mail bag (40) sweeps the 3 letters off the crate's tile, the dispenser takes them from the bag (" + mmLoad + ") and gives " + mlOther.FirstName + " only theirs (" + mmOtherRes + ")");
            Int2 mmCell = mmM.Cell;
            int mmBefore = mmM.Contents.Count;
            sim.MailmatFold(mmC, mmM);
            ItemEntity mmDeployer = sim.Items.Find(x => x.Def.type == StationSim.MailmatDeployer);
            bool mmGone = sim.MailmatNear(mlR.Position) == null && mmM.Contents.Count == 0;
            sim.Destroy(mmBag);
            mmC.Position = new Vector2(mmCell.x + 0.5f, mmCell.y + 0.5f);
            sim.Give(mmC, mmDeployer);
            string mmDeploy = mmDeployer != null ? sim.DeployMailmat(mmC, mmDeployer) : "no crate";
            Machine mmM2 = sim.MailmatNear(mlR.Position);
            Check(mmGone && mmDeployer != null && mmDeploy == "Развёртывание успешно!" && mmM2 != null && mmM2.Cell == mmCell,
                  "a wrench folds the dispenser into a crate, its " + mmBefore + " letters fall out; used in hand the crate unfolds it again (" + mmDeploy + ")");
            foreach (ItemEntity mmE in sim.Items.ToArray()) if (mmE.Mail != null && mmE.Holder == null && mmE.Container == null) sim.Destroy(mmE);

            // bots: a cargo worker carries the crate's mail to the dispenser in a bag; the recipient fetches their own
            sim.QueueMail(mlR, mlCookies);
            Machine mmCrate2 = sim.DeliverMailCrate();
            ItemEntity mmLetter = mmCrate2.Contents.Find(x => x.Mail != null);
            for (int h = 0; h < mmC.Hands.Length; h++) if (mmC.Hands[h] != null) sim.Destroy(mmC.Hands[h]);
            sim.Rejuvenate(mmC); sim.Rejuvenate(mlR);   // late in the run everyone is tired: no rest breaks mid-check
            // earlier checks (security, combat) may have left either of them on record: officers would come for them mid-check
            foreach (CrewMember mmWho in new[] { mmC, mlR }) { SecurityRecord mmRec = sim.RecordOf(mmWho); mmRec.Status = WantedStatus.None; mmRec.Warrant = false; }
            sim.Teleport(mmC, mmCrate2.Center + new Vector2(0f, -1f));   // short walks (Teleport gets them out of bed first): the worker at the crate, the recipient by the dispenser
            sim.Teleport(mlR, mmM2.Center + new Vector2(1f, -1f));   // wherever the run left them (even out in space), they wait by the dispenser
            sim.StartMailmatRunForTest(mmC, mmCrate2, mmM2);
            bool mmStarted = mmC.Obj.Kind == ObjKind.Mail;
            string mmTrace = "";
            for (int t = 0; t < 900 && mmLetter.Container != mmM2; t++) { sim.Tick(0.1f); if (t % 60 == 0) mmTrace += " | " + (t / 10) + "s " + mmC.Cell.x + "," + mmC.Cell.y + " " + mmC.Obj.Kind + "/" + mmC.Obj.Stage + (mmC.BuckledTo >= 0 ? " seated" : "") + (mmC.CarriedBy != null ? " carried" : "") + (mmC.InMachine != null ? " in " + mmC.InMachine.Cls : ""); }
            Debug.Log("MAIL TRACE" + mmTrace);
            bool mmLoaded = mmLetter.Container == mmM2;
            string mmWhere = " at " + mmC.Cell.x + "," + mmC.Cell.y + " for " + mmM2.X + "," + mmM2.Y + " crate " + mmCrate2.X + "," + mmCrate2.Y + " path " + mmC.Path.Count + (mmC.Travelling ? " T" : "") + " bag " + (mmC.Hands[0] != null ? mmC.Hands[0].Def.name : "-");
            Objective mmRObj = mlR.Obj;
            Vector2 mmR0Pos = mlR.Position;
            sim.Teleport(mlR, mmM2.Center + new Vector2(1f, -1f));
            mlR.Obj = new Objective();
            bool mmFetch = false;
            for (int k = 0; k < 40 && !mmFetch; k++) mmFetch = sim.TryFetchMailForTest(mlR);
            for (int t = 0; t < 600 && mmLetter.Holder != mlR && !mmLetter.Mail.Opened; t++) sim.Tick(0.1f);
            Check(mmStarted && mmLoaded && mmFetch && (mmLetter.Holder == mlR || mmLetter.Mail.Opened),
                  "a cargo worker bags the crate's mail and loads the dispenser; " + mlR.FirstName + " walks over and takes the letter out by fingerprint (started " + mmStarted + ", loaded " + mmLoaded
                  + ", fetch " + mmFetch + ", letter with " + (mmLetter.Holder != null ? mmLetter.Holder.FirstName : mmLetter.Container != null ? mmLetter.Container.Cls : "floor") + ", worker " + mmC.Obj.Kind + "/" + mmC.Obj.Stage + mmWhere + "; recipient " + mlR.Obj.Kind + " at " + mlR.Cell + " " + sim.Atmos.Pressure(sim.Map.Index(mlR.Cell.x, mlR.Cell.y)).ToString("0") + " kPa " + sim.Atmos.Temp[sim.Map.Index(mlR.Cell.x, mlR.Cell.y)].ToString("0") + " K, dead " + mlR.Dead + " canAct " + mlR.CanAct + " brute " + mlR.Brute.ToString("0") + " burn " + mlR.Burn.ToString("0") + ")");
            mlR.Obj = mmRObj;
            mlR.Position = mmR0Pos;
            Repower(sim);   // the bots walked for minutes: the station's cells are charged back so later checks start as before
        }
    }

    static void Tick(StationSim sim, float seconds) { for (float t = 0f; t < seconds; t += 0.1f) sim.Tick(0.1f); }

    /// <summary>R&D, fabrication, robotics, security, atmos and engineering tasks.</summary>
    /// <summary>Lattice, plating, floor and prying; crafting rods and tiles; magazines and rounds; seats and fireman carry.</summary>
    static void RunBuilding(StationSim sim)
    {
        CrewMember p = sim.Player;
        p.Brute = p.Burn = p.Oxy = p.Tox = 0f; p.Knockdown = p.Stun = p.StamCrit = 0f; p.Cuffed = false; p.Resting = false;
        p.BuckledTo = -1; p.CarriedBy = null; p.Carrying = null;
        StationMap map = sim.Map;
        // A space tile next to open floor.
        Int2 space = new Int2(-1, -1), stand = new Int2(-1, -1);
        for (int y = 2; y < map.Height - 2 && space.x < 0; y++)
            for (int x = 2; x < map.Width - 2 && space.x < 0; x++)
            {
                int i = map.Index(x, y);
                if (map.File.turfKind[i] != StationFile.TurfSpace || sim.HasLattice(i) || map.ObjectsAt(x, y).Count > 0) continue;
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int j = map.Index(x + d.x, y + d.y);
                    if (map.File.turfKind[j] == StationFile.TurfFloor && !map.IsSolid(x + d.x, y + d.y) && map.DoorAt(x + d.x, y + d.y) == null) { space = new Int2(x, y); stand = new Int2(x + d.x, y + d.y); break; }
                }
            }
        Check(space.x >= 0, "a space tile beside the hull for building");
        if (space.x < 0) return;
        p.Position = new Vector2(stand.x + 0.5f, stand.y + 0.5f);
        foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
        ItemEntity metal = sim.SpawnItem("/obj/item/stack/sheet/metal/ten", p.Position);
        sim.Give(p, metal);
        string cr = sim.Craft(p, metal, StationSim.MetalRecipes[0], 3);
        ItemEntity rods = p.Hands[0] != null && StationSim.IsRods(p.Hands[0].Def) ? p.Hands[0] : p.Hands[1];
        Check(rods != null && StationSim.IsRods(rods.Def) && rods.Amount == 6 && metal.Amount == 7, "craft: 3 sheets → 6 rods (" + cr + ")");
        string ct = sim.Craft(p, metal, StationSim.MetalRecipes[1], 2);
        ItemEntity tiles = null;
        foreach (ItemEntity h in p.Hands) if (h != null && StationSim.IsFloorTile(h.Def)) tiles = h;
        if (tiles == null) tiles = p.Backpack.Find(e => StationSim.IsFloorTile(e.Def));
        Check(tiles != null && tiles.Amount == 8 && metal.Amount == 5, "craft: 2 sheets → 8 floor tiles (" + ct + ")");
        int si = map.Index(space.x, space.y);
        bool solidBefore = map.IsSolid(space.x, space.y);
        string r1 = sim.Build(p, space, rods);
        Check(solidBefore && map.Lattice.Contains(si) && !map.IsSolid(space.x, space.y) && rods.Amount == 5, "rods over space: walkable lattice (" + r1 + ")");
        string r2 = sim.Build(p, space, tiles);
        Check(map.File.turfKind[si] == StationFile.TurfFloor && !sim.Atmos.IsSpace(si) && System.Array.IndexOf(map.File.plating, si) >= 0 && tiles.Amount == 7, "tile on lattice: sealed plating (" + r2 + ")");
        int plateSprite = map.File.turfSprite[si];
        string r3 = sim.Build(p, space, tiles);
        Check(System.Array.IndexOf(map.File.plating, si) < 0 && map.File.turfSprite[si] != plateSprite && tiles.Amount == 6, "tile on plating: floor (" + r3 + ")");
        ItemEntity bar = sim.SpawnItem("/obj/item/crowbar", p.Position);
        int itemsBefore = sim.Items.Count;
        string r4 = sim.Build(p, space, bar);
        Check(System.Array.IndexOf(map.File.plating, si) >= 0 && sim.Items.Count == itemsBefore + 1, "crowbar pries the tile back up (" + r4 + ")");
        StationFile fresh = StationFile.Load("BoxStation");
        Check(fresh.turfKind[si] == StationFile.TurfSpace, "building does not change the cached station file");

        // Ammunition.
        foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
        ItemEntity wt = sim.SpawnItem("/obj/item/gun/ballistic/automatic/wt550", p.Position);
        sim.Give(p, wt);
        p.ActiveHand = System.Array.IndexOf(p.Hands, wt);
        Check(wt.Rounds == 32 && wt.HasMag, "WT-550 spawns with a full magazine (" + wt.Rounds + ")");
        for (int i = 0; i < 3; i++) { sim.Fire(p, wt, p.Position + Vector2.right * 3f); p.Recoil = 0f; }
        Check(wt.Rounds == 29, "three shots use three rounds (" + wt.Rounds + ")");
        string ej = sim.EjectMag(p, wt);
        ItemEntity mag = p.OtherHand;
        Check(!wt.HasMag && wt.Rounds == 0 && mag != null && mag.Def.kind == "ammo" && mag.Rounds == 29, "magazine ejected into the other hand (" + ej + ")");
        Check(sim.Fire(p, wt, p.Position + Vector2.right * 3f) != null, "empty gun does not fire");
        string ld = sim.LoadAmmo(p, wt, mag);
        Check(wt.HasMag && wt.Rounds == 29, "magazine back in (" + ld + ")");
        foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
        ItemEntity rev = sim.SpawnItem("/obj/item/gun/ballistic/revolver/detective", p.Position);
        sim.Give(p, rev);
        for (int i = 0; i < 6; i++) { sim.Fire(p, rev, p.Position + Vector2.right * 3f); p.Recoil = 0f; }
        ItemEntity box = sim.SpawnItem("/obj/item/ammo_box/c38", p.Position);
        sim.Give(p, box);
        string lr = sim.LoadAmmo(p, rev, box);
        Check(rev.Rounds == 6, "revolver emptied and reloaded from a speed loader (" + lr + ")");

        // Seats and carrying.
        foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
        int seat = -1;
        for (int k = 0; k < map.File.objects.Length && seat < 0; k++)
            if (map.File.objects[k].kind == "seat" && !map.Removed[k] && !sim.Crew.Exists(c => c.BuckledTo == k)) seat = k;
        Check(seat >= 0, "a chair on the map");
        if (seat < 0) return;
        StationObject so = map.File.objects[seat];
        p.Position = new Vector2(so.x + 0.5f, so.y + 0.5f);
        string sit = sim.DropPersonOn(p, p, new Int2(so.x, so.y), false);
        Check(p.BuckledTo == seat && !p.CanMove, "drag yourself onto a chair: seated (" + (sit ?? "ok") + ")");
        sim.MovePlayer(Vector2.right, 0.1f, null);
        Check(p.BuckledTo < 0, "moving gets up from the chair");
        CrewMember bot = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.CarriedBy == null && c.BuckledTo < 0);
        bot.Position = p.Position + new Vector2(0.6f, 0f);
        bot.Obj = new Objective();
        sim.Grab(p, bot); sim.Grab(p, bot);
        p.Intent = StationSim.IntentHelp;
        Check(sim.DropPersonOn(p, bot, p.Cell, true) != null && bot.CarriedBy == null, "fireman carry needs the grab intent (BM)");
        p.Intent = StationSim.IntentGrab;
        string ca = sim.DropPersonOn(p, bot, p.Cell, true);
        sim.Tick(0.05f);
        Check(bot.CarriedBy == p && p.Carrying == bot && bot.Lying && (bot.Position - p.Position).magnitude < 0.01f, "aggressive grab + drag onto yourself: fireman carry (" + (ca ?? "ok") + ")");
        sim.PutDown(p);
        Check(bot.CarriedBy == null && p.Carrying == null, "put the carried person down");
        sim.Grab(p, bot);
        string seatDrop = sim.DropPersonOn(p, bot, new Int2(so.x, so.y), false);
        Check(bot.BuckledTo == seat, "drag a grabbed person onto a chair: seated (" + (seatDrop ?? "ok") + ")");
        sim.Unbuckle(bot, p);
        p.Intent = StationSim.IntentHelp;
        RunControls(sim, bot);
    }

    /// <summary>BM keybinding actions, mouse drops into machines, crawling, piggyback, block and parry, admin tools, destruction.</summary>
    static void RunControls(StationSim sim, CrewMember bot)
    {
        CrewMember p = sim.Player;
        sim.Rejuvenate(p); sim.Rejuvenate(bot);
        foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
        // Quick equip
        ItemDef tb = ContentDB.Instance.Items.Find(d => d.slot == "belt");
        if (tb != null)
        {
            ItemEntity belt = sim.SpawnItem(tb, p.Position, false);
            p.Worn.Remove("belt");
            sim.Give(p, belt);
            p.ActiveHand = System.Array.IndexOf(p.Hands, belt);
            string q = sim.QuickEquip(p);
            ItemEntity worn; p.Worn.TryGetValue("belt", out worn);
            Check(worn == belt, "E quick equip puts a belt on the belt slot (" + q + ")");
            string back = sim.SlotHotkey(p, "belt");
            Check(p.HeldItem == belt || belt.Def.storage > 0, "Shift+E with an empty hand takes from the belt (" + back + ")");
            if (p.HeldItem != null) sim.Drop(p, p.HeldItem);
        }
        // Give
        ItemEntity gift = sim.SpawnItem("/obj/item/stack/rods", p.Position);
        sim.Give(p, gift);
        p.ActiveHand = System.Array.IndexOf(p.Hands, gift);
        bot.Position = p.Position + new Vector2(0.7f, 0f);
        bot.Hands[0] = null; bot.Hands[1] = null;
        string g = sim.GiveItem(p, bot);
        Check(g == null && gift.Holder == bot, "Ctrl+G gives the held item to the person next to you (" + (g ?? "ok") + ")");
        // Block and parry
        bot.Facing = 3; p.Position = bot.Position + new Vector2(-0.8f, 0f); p.Facing = 2;
        float before = p.Damage;
        p.Blocking = true;
        for (int i = 0; i < 4; i++) sim.Attack(bot, p, null);
        Check(p.Damage <= before + 0.01f && p.StaminaLoss > 0f, "F block: blows in front stopped, stamina spent");
        p.Blocking = false; p.StaminaLoss = 0f; p.StamCrit = 0f; p.ParryCooldown = 0f;
        bot.StaminaLoss = 0f; bot.StamCrit = 0f;
        sim.StartParry(p);
        float bs = bot.StaminaLoss;
        for (int k = 0; k < 8 && p.ParryTimer > 0f; k++) sim.Attack(bot, p, null);   // a bare-handed swing misses 8 % of the time
        Check(p.Damage <= before + 0.01f && bot.StaminaLoss > bs, "Insert parry turns the blow and staggers the attacker (dmg " + p.Damage.ToString("0.#") + "/" + before.ToString("0.#") + ", attacker stamina " + bs.ToString("0") + " -> " + bot.StaminaLoss.ToString("0") + ", bot acts " + bot.CanAct + ", you act " + p.CanAct + ", parry " + p.ParryTimer.ToString("0.00") + ")");
        sim.Rejuvenate(p); sim.Rejuvenate(bot);
        // Crawling while lying
        p.Resting = true;
        Int2 from = p.Cell, to = new Int2(from.x, from.y - 1);
        if (sim.Map.IsSolid(to.x, to.y)) to = new Int2(from.x + 1, from.y);
        if (sim.CrawlCheck(p, to) == null) { sim.Crawl(p, to); Check(p.Cell == to, "lying: drag yourself onto the next tile to crawl"); }
        p.Resting = false;
        // Body into a sleeper and out
        Machine sl = sim.MachinesOf("sleeper").Count > 0 ? sim.MachinesOf("sleeper")[0] : null;
        if (sl != null)
        {
            p.Position = sl.Center + new Vector2(0f, -0.9f);
            bot.Position = p.Position + new Vector2(0.5f, 0f);
            bot.Brute = 40f; bot.Knockdown = 5f;
            sim.Grab(p, bot);
            string r = sim.PutPersonIn(p, bot, sl);
            Check(r == null && bot.InMachine == sl && sl.Occupant == bot, "drag a person into a sleeper (" + (r ?? "ok") + ")");
            sim.UpdateAreaPower();
            Tick(sim, 3f);
            Check(bot.Brute < 40f || !sim.Powered(sl), "the sleeper treats its occupant");
            sim.EjectOccupant(sl, false);
            Check(bot.InMachine == null && sl.Occupant == null, "sleeper opened: the person is out");
            sim.Rejuvenate(bot);
        }
        // Piggyback
        p.Position = bot.Position + new Vector2(0.6f, 0f);
        bot.Obj = new Objective();
        sim.Grab(bot, p);
        string pb = sim.Piggyback(p, bot);
        Check(pb == null && p.CarriedBy == bot && !p.Lying, "drag yourself onto who holds you: piggyback, upright (" + (pb ?? "ok") + ")");
        sim.PutDown(bot);
        Check(p.CarriedBy == null && !p.Piggyback, "off the back again");
        // Admin: smite, rejuvenate, possess and back
        sim.Smite(bot, "lightning");
        Check(bot.Burn >= 30f && bot.Knockdown > 0f, "smite: lightning burns and knocks down");
        sim.Rejuvenate(bot);
        Check(bot.Damage == 0f && !bot.Dead, "rejuvenate heals everything");
        CrewMember me = sim.Player;
        Check(sim.Possess(bot) == null && sim.Player == bot && bot.IsPlayer && !me.IsPlayer, "control: the player takes over another body");
        sim.Possess(me);
        Check(sim.Player == me, "control back to the own body");
        // Destruction: a wall takes hits and falls into plating
        Int2 wall = new Int2(-1, -1);
        for (int y = 30; y < sim.Map.Height - 30 && wall.x < 0; y++)
            for (int x = 30; x < sim.Map.Width - 30; x++)
            {
                int i = sim.Map.Index(x, y);
                if (sim.Map.File.turfKind[i] == StationFile.TurfWall && !sim.Map.IsSolid(x, y - 1) && sim.Map.File.turfKind[sim.Map.Index(x, y - 1)] == StationFile.TurfFloor) { wall = new Int2(x, y); break; }
            }
        Check(wall.x >= 0, "a wall to test on");
        if (wall.x >= 0)
        {
            p.Position = new Vector2(wall.x + 0.5f, wall.y - 0.5f);
            sim.DamageWall(wall, 20f, p, "bullet", new Vector2(wall.x + 0.5f, wall.y + 0.1f));
            Check(sim.WallMarks.Exists(m => m.Cell == sim.Map.Index(wall.x, wall.y) && m.Kind == WallMark.Hole), "a bullet leaves a hole in the wall");
            ItemDef pick = ContentDB.Instance.Items.Find(d => d.type.Contains("pickaxe"));
            ItemEntity pk = pick != null ? sim.SpawnItem(pick, p.Position, false) : null;
            for (int i = 0; i < 60 && sim.Map.File.turfKind[sim.Map.Index(wall.x, wall.y)] == StationFile.TurfWall; i++) sim.HitWall(p, wall, pk);
            Check(sim.Map.File.turfKind[sim.Map.Index(wall.x, wall.y)] == StationFile.TurfFloor && !sim.Map.IsSolid(wall.x, wall.y), "hit enough, the wall collapses into plating");
        }
        // Explosion breaks a window at its centre
        int win = -1;
        for (int k = 0; k < sim.Map.File.objects.Length && win < 0; k++) if (!sim.Map.Removed[k] && sim.Map.File.objects[k].kind == "window") win = k;
        StationObject wo = sim.Map.File.objects[win];
        sim.Explosion(new Vector2(wo.x + 0.5f, wo.y + 0.5f), 3, 1f, false, null);
        Check(sim.Map.Removed[win], "an explosion shatters the window at its centre");
        sim.Rejuvenate(p);
        // Barricade from planks, then smashed
        ItemDef wood = ContentDB.Instance.Items.Find(d => StationSim.IsWoodPlank(d));
        Int2 open = new Int2(-1, -1);
        for (int y = 40; y < sim.Map.Height - 40 && open.x < 0; y++)
            for (int x = 40; x < sim.Map.Width - 40; x++)
            {
                bool clear = true;
                for (int dy = -1; dy <= 0 && clear; dy++) if (sim.Map.IsSolid(x, y + dy) || sim.Map.DoorAt(x, y + dy) != null || sim.Map.File.turfKind[sim.Map.Index(x, y + dy)] != StationFile.TurfFloor) clear = false;
                if (clear && !sim.Crew.Exists(c => c.Cell == new Int2(x, y - 1) && c != p)) { open = new Int2(x, y); break; }
            }
        if (wood != null && open.x >= 0)
        {
            p.Position = new Vector2(open.x + 0.5f, open.y + 0.5f);
            p.Facing = 0;
            Int2 front = new Int2(open.x, open.y - 1);
            ItemEntity pl = sim.SpawnItem(wood, p.Position, false);
            pl.Amount = 10;
            sim.Give(p, pl);
            int objs = sim.Map.File.objects.Length;
            string br = sim.BuildBarricade(p, pl);
            Check(br == null && sim.Map.File.objects.Length == objs + 1 && sim.Map.IsSolid(front.x, front.y), "5 planks: a barricade in front of you (" + (br ?? "ok") + ")");
            int bk = sim.Map.File.objects.Length - 1;
            for (int i = 0; i < 60 && !sim.Map.Removed[bk]; i++) sim.HitObject(p, bk, pl);
            Check(sim.Map.Removed[bk] && !sim.Map.IsSolid(front.x, front.y), "the barricade is smashed to planks");
        }
        // Table: climb on, then walk off it
        Int2 tc = new Int2(-1, -1);
        for (int k = 0; k < sim.Map.File.objects.Length && tc.x < 0; k++)
        {
            StationObject o = sim.Map.File.objects[k];
            if (o.kind == "table" && !sim.Map.Removed[k] && !sim.Map.IsSolid(o.x, o.y - 1) && !sim.Map.IsSolid(o.x, o.y - 2) && sim.Map.File.turfKind[sim.Map.Index(o.x, o.y - 1)] == StationFile.TurfFloor && !sim.Map.IsTable(o.x, o.y - 1) && sim.Map.DoorAt(o.x, o.y) == null) tc = new Int2(o.x, o.y);
        }
        if (tc.x >= 0)
        {
            p.Position = new Vector2(tc.x + 0.5f, tc.y - 0.5f);
            bool up = sim.ClimbOnto(p, tc);
            for (int i = 0; i < 20; i++) sim.MovePlayer(Vector2.down, 0.05f, null);
            Check(up && p.Cell.y < tc.y && p.Position.y < tc.y - 0.35f, "climb on a table and walk off it again (y " + p.Position.y.ToString("0.00") + ")");
        }
        // Reagent containers: own capacity and portion
        ItemDef beakerDef = ContentDB.Instance.Items.Find(d => d.type == "/obj/item/reagent_containers/glass/beaker");
        ItemDef beerDef = ContentDB.Instance.Items.Find(d => d.type == "/obj/item/reagent_containers/food/drinks/beer");
        ItemDef mugDef = ContentDB.Instance.Items.Find(d => d.type == "/obj/item/reagent_containers/food/drinks/mug/tea");
        Check(beakerDef != null && beakerDef.volume == 60f && beakerDef.transfer == 10f, "beaker: 60 units, poured by 10 (BM)");
        if (beerDef != null && mugDef != null && beakerDef != null)
        {
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
            ItemEntity beer = sim.SpawnItem(beerDef, p.Position, false);
            Check(beer.Units == 30f && beerDef.volume == 50f, "a can of beer holds 30 of 50 units");
            sim.Give(p, beer);
            p.ActiveHand = System.Array.IndexOf(p.Hands, beer);
            sim.Consume(p, beer);
            Check(beer.Units == 25f && sim.Items.Contains(beer), "a sip takes 5 units, the can stays");
            ItemEntity beaker = sim.SpawnItem(beakerDef, p.Position, false);
            sim.FillWith(beaker, "water", p.Position);
            Check(beaker.Units == 60f, "a beaker fills to 60 at a sink (" + beaker.Units + ", " + beaker.Reagent + ")");
            ItemEntity mug = sim.SpawnItem(mugDef, p.Position, false);
            mug.Units = 0f;
            sim.Pour(p, beaker, mug);
            Check(beaker.Units == 50f && mug.Units == 10f, "pouring moves one portion (10) from the beaker into the mug (" + beaker.Units + " → " + mug.Units + ")");
            Check(StationSim.ThrowRange(mug) > StationSim.ThrowRange(sim.SpawnItem("/obj/item/storage/toolbox/mechanical", p.Position)), "a mug flies further than a toolbox");
        }
        // Chemistry: BM reactions in a beaker, metabolism, overdose, booze
        if (beakerDef != null)
        {
            Check(Chem.Count > 500 && Chem.Reactions.Count > 300, "BM chemistry loaded: " + Chem.Count + " reagents, " + Chem.Reactions.Count + " reactions");
            ItemEntity bk = sim.SpawnItem(beakerDef, p.Position, false);
            ReagentHolder h = StationSim.HolderOf(bk);
            h.Add("/datum/reagent/carbon", 10f, AtmosGrid.T20C);
            h.Add("/datum/reagent/oxygen", 10f, AtmosGrid.T20C);
            h.Add("/datum/reagent/consumable/sugar", 10f, AtmosGrid.T20C);
            Check(Mathf.Abs(h.Amount("/datum/reagent/medicine/bicaridine") - 30f) < 0.01f && h.Amount("/datum/reagent/carbon") < 0.01f, "carbon + oxygen + sugar 10 each → 30 bicaridine (BM recipe)");
            CrewMember pt = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
            if (pt != null)
            {
                sim.Rejuvenate(pt);
                pt.Brute = 30f;
                pt.Chem = null;
                StationSim.Blood(pt).Add("/datum/reagent/medicine/bicaridine", 10f, 310f);
                Tick(sim, 10f);
                Check(pt.Brute < 30f - 3f, "bicaridine in the blood heals bruises as it metabolises (brute " + pt.Brute.ToString("0.0") + ")");
                sim.Rejuvenate(pt);
                pt.Chem = null;
                StationSim.Blood(pt).Add("/datum/reagent/medicine/bicaridine", 40f, 310f);
                Tick(sim, 6f);
                Check(pt.Brute > 0f, "40 units of bicaridine is an overdose (od 30): it bruises instead (" + pt.Brute.ToString("0.0") + ")");
                sim.Rejuvenate(pt);
                pt.Chem = null;
                pt.Alcohol = 0f;
                StationSim.Blood(pt).Add("/datum/reagent/consumable/ethanol/vodka", 30f, 310f);
                Tick(sim, 20f);
                Check(pt.Alcohol > 3f && pt.Alcohol < 60f, "vodka makes one drunk as it metabolises (" + pt.Alcohol.ToString("0") + ")");
                sim.Rejuvenate(pt);
                pt.Chem = null;
                pt.Alcohol = 0f;
            }
        }
        // Species (BM /datum/species): modifiers and traits
        Check(CrewCatalog.Instance.Species.Count >= 15, "BM roundstart species: " + CrewCatalog.Instance.Species.Count);
        CrewMember sp = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.InMachine == null && !c.Cuffed);
        if (sp != null)
        {
            string was = sp.Profile.species;
            bool spAi = sim.CrewAiDisabled;
            sim.CrewAiDisabled = true;   // the body is under test, not its errands
            sim.Rejuvenate(sp);
            sp.Profile.species = "ethereal";   // brutemod 1.25
            sim.Tick(0.1f);
            sp.Brute += 20f;
            sim.Tick(0.1f);
            Check(Mathf.Abs(sp.Brute - 25f) < 0.6f, "ethereal: brutemod 1.25 — 20 brute lands as 25 (" + sp.Brute.ToString("0.0") + ")");
            sim.Rejuvenate(sp);
            sp.Profile.species = "ipc";        // NOBREATH, RESISTLOWPRESSURE
            int vac = -1;
            for (int i = 0; i < sim.Map.Width * sim.Map.Height && vac < 0; i++) if (sim.Atmos.IsSpace(i) && sim.Map.File.turfKind[i] == StationFile.TurfSpace) vac = i;
            Vector2 keep = sp.Position;
            sp.Obj = new Objective();
            sim.Teleport(sp, new Vector2(vac % sim.Map.Width + 0.5f, vac / sim.Map.Width + 0.5f));
            Tick(sim, 5f);
            Check(sp.Oxy < 1f, "IPC in vacuum: NOBREATH, no suffocation (oxy " + sp.Oxy.ToString("0.0") + ")");
            sp.Profile.species = "human";
            sim.Rejuvenate(sp);
            foreach (string slot in new[] { "suit", "head", "mask", "back" }) { ItemEntity wsuit; if (sp.Worn.TryGetValue(slot, out wsuit) && wsuit != null) { sp.Worn.Remove(slot); sim.Destroy(wsuit); } }
            Tick(sim, 3f);
            Check(sp.Oxy > 3f, "a human in vacuum suffocates (oxy " + sp.Oxy.ToString("0.0") + ", at " + sp.Cell.x + "," + sp.Cell.y + " space " + sim.Atmos.IsSpace(sim.Map.Index(sp.Cell.x, sp.Cell.y)) + ")");
            sim.Teleport(sp, keep);
            sim.Rejuvenate(sp);
            sp.Profile.species = "plasmaman";
            foreach (string slot in new[] { "head", "uniform" }) sp.Worn.Remove(slot);
            Tick(sim, 3f);
            Check(sp.Burn > 3f, "a plasmaman without the envirosuit catches fire in oxygen (burn " + sp.Burn.ToString("0.0") + ")");
            sp.Profile.species = was;
            sim.Rejuvenate(sp);
            sim.CrewAiDisabled = spAi;
        }
        // Traitors (BM antagonists/traitor): objectives, uplink, bot behaviour
        Check(Antags.Steal.Length >= 15 && Antags.Uplink.Length >= 100, "BM traitor data: " + Antags.Steal.Length + " steal targets, " + Antags.Uplink.Length + " uplink items");
        Check(!System.Array.Exists(Antags.Uplink, u => u.item.Contains("sword/bananium")) && System.Array.Exists(Antags.Uplink, u => u.roles.Length > 0) && System.Array.Exists(Antags.Uplink, u => u.stock > 0),
              "the traitor uplink sells only purchasable_from & UPLINK_TRAITORS, with BM restricted_roles and limited_stock");
        CrewMember tr = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && !sim.IsSecurity(c));
        CrewMember victim = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c != tr && c.Antag == null);
        if (tr != null && victim != null)
        {
            sim.Rejuvenate(tr); sim.Rejuvenate(victim);
            AntagState st = sim.MakeTraitor(tr);
            Check(st.Objectives.Count == StationSim.TraitorObjectives + 1 && st.Objectives[st.Objectives.Count - 1].Kind == "escape" && st.TC == 20, "a traitor gets " + StationSim.TraitorObjectives + " objectives + escape and 20 TC");
            // Steal: the target item lies a few tiles away, nobody else around
            StealTarget target = Antags.Steal[0];
            Vector2 lonely = Vector2.zero;
            foreach (Int2 h in sim.Map.Hallway)
            {
                Vector2 hp = new Vector2(h.x + 0.5f, h.y + 0.5f);
                if (!sim.Crew.Exists(c => c != tr && c != victim && (c.Position - hp).magnitude < 10f) && sim.Map.Passable(h.x + 3, h.y, null)) { lonely = hp; break; }
            }
            tr.Position = lonely;
            victim.Position = lonely + new Vector2(30f, 30f);
            ItemEntity loot = sim.SpawnItem(sim.Content.Item(target.item), lonely + new Vector2(3f, 0f), true);
            st.Objectives.Clear();
            AntagObjective so = sim.MakeObjective(tr, "steal");
            so.Steal = target;
            st.Objectives.Add(so);
            tr.AntagGoal = so;
            tr.Obj = new Objective { Kind = ObjKind.Antag, Timer = 90f };
            for (int i = 0; i < 600 && sim.HoldsSteal(tr, target) == null; i++) sim.Tick(0.1f);
            Check(sim.HoldsSteal(tr, target) != null, "a bot traitor goes and steals " + target.name + " (" + (loot.Holder != null ? loot.Holder.FirstName : "lies at " + loot.Pos) + ")");
            // Assassinate: alone with the victim, armed from the uplink
            sim.Rejuvenate(victim);
            StationRect trRoom = sim.Map.File.thunderhome;
            sim.Teleport(tr, new Vector2(trRoom.x + 4.5f, trRoom.y + 4.5f));   // ThunderHome: a closed room nobody wanders into
            sim.Teleport(victim, tr.Position + new Vector2(2f, 0f));   // (Teleport stands a seated person up first)
            foreach (CrewMember w in sim.Crew) if (w != tr && w != victim && (w.Position - tr.Position).magnitude < 12f) w.Position = sim.HasCave ? sim.MiningDock : w.Position + new Vector2(0f, 40f);
            victim.Obj = new Objective { Kind = ObjKind.Wait, Timer = 120f };
            st.Objectives.Clear();
            AntagObjective ko = sim.MakeObjective(tr, "assassinate");
            ko.Target = victim;
            st.Objectives.Add(ko);
            tr.AntagGoal = ko;
            tr.Obj = new Objective { Kind = ObjKind.Antag, Timer = 90f };
            string koTrace = "";
            for (int i = 0; i < 900 && !victim.Dead; i++) { sim.Tick(0.1f); if (i % 100 == 0) koTrace += " | tr " + tr.Cell.x + "," + tr.Cell.y + " " + tr.Obj.Kind + " v " + victim.Cell.x + "," + victim.Cell.y + " " + victim.Obj.Kind; }
            Check(victim.Dead && sim.ObjectiveDone(tr, ko), "a bot traitor kills the target when nobody looks (" + koTrace + "; victim dmg " + victim.Damage.ToString("0") + ", dist " + (victim.Position - tr.Position).magnitude.ToString("0.0") + ", TC left " + st.TC + ", bought: " + string.Join(", ", st.Bought.ToArray()) + ")");
            // Uplink purchase
            UplinkItem cheap = null;
            foreach (UplinkItem u in Antags.Uplink) if (u.cost <= st.TC && (cheap == null || u.cost < cheap.cost)) cheap = u;
            int tcBefore = st.TC;
            string buy = cheap != null ? sim.BuyUplink(tr, cheap) : "nothing affordable";
            Check(buy == null && st.TC == tcBefore - cheap.cost, "the uplink trades telecrystals for the item (" + (cheap != null ? cheap.name + " for " + cheap.cost : "-") + ")");
            tr.Antag = null; tr.AntagGoal = null;
            sim.Rejuvenate(victim);
        }
        // The supermatter by BM supermatter.dm: the start-up procedure, ten minutes of running, the collectors' power
        {
            Machine smc = sim.MachinesOf("supermatter")[0];
            sim.EngineStartup(null);
            Repower(sim);
            bool smThreats = sim.Threats;
            sim.Threats = false;   // the start-up is checked, not random events (something thrown into the crystal)
            string smLog = "";
            float smMinInt = 100f;
            for (int min = 1; min <= 10; min++)
            {
                for (int t = 0; t < 600; t++) { sim.Tick(0.1f); smMinInt = Mathf.Min(smMinInt, sim.SmIntegrity); }
                PowerNet smNet = sim.MainNet;
                int smTile = sim.Map.Index(smc.X, smc.Y);
                smLog += "m" + min + ": int " + sim.SmIntegrity.ToString("0.0") + " EER " + sim.SmPower.ToString("0") + " T " + sim.SmTemp.ToString("0") + " tileP " + sim.Atmos.Pressure(smTile).ToString("0") + " mol " + sim.SmCombined.ToString("0.0")
                       + " ratio " + sim.SmGasRatio.ToString("0.00") + " coll " + sim.CollectorOutput.ToString("0") + "kW net " + (smNet != null ? smNet.Generation.ToString("0") + "/" + smNet.Demand.ToString("0") : "-") + " smes " + sim.SmesCharge.ToString("0") + " | ";
            }
            sim.Threats = smThreats;
            Debug.Log("SM DIAG " + smLog);
            Check(!sim.EngineDestroyed && smMinInt > 90f && sim.CollectorOutput > 20f && sim.SmPower > 300f,
                  "the supermatter runs after the BM start-up: lowest integrity " + smMinInt.ToString("0.0") + "%, EER " + sim.SmPower.ToString("0") + ", collectors " + sim.CollectorOutput.ToString("0") + " kW");
        }
        // RimWorld "cannot reach": a task nobody can path to is left alone for a minute instead of being retried every think
        {
            Int2 rock = new Int2(-1, -1);
            for (int y = 30; y < sim.Map.Height - 3 && rock.x < 0; y++)   // above ThunderHome's sealed corner
                for (int x = 3; x < sim.Map.Width - 3 && rock.x < 0; x++)
                {
                    bool solid = true;
                    for (int dy = -2; dy <= 2 && solid; dy++)
                        for (int dx = -2; dx <= 2 && solid; dx++) solid = sim.Map.IsSolid(x + dx, y + dy);
                    if (solid) rock = new Int2(x, y);
                }
            StationTask walled = sim.CreateTask(TaskKind.Repair, "engineering", rock, null, "test: walled off", 3);
            for (int i = 0; i < 30; i++) sim.Tick(0.1f);
            Check(rock.x >= 0 && walled.Unreachable.Count > 0 && !sim.Crew.Exists(c => c.Obj.Task == walled),
                  "a task inside solid rock is marked unreachable for " + walled.Unreachable.Count + " who tried, and nobody keeps retrying it");
            walled.Done = true;
        }
        // BM human/updatehealth damage slowdown: deficiency 40+ slows by deficiency / 75
        {
            CrewMember hurt = new CrewMember();
            hurt.Brute = 30f;
            float none = StationSim.DamageSlowdown(hurt);
            hurt.Brute = 60f;
            Check(none == 0f && Mathf.Abs(StationSim.DamageSlowdown(hurt) - 0.8f) < 0.001f, "damage slowdown as in BM: 30 brute → 0, 60 brute → " + StationSim.DamageSlowdown(hurt).ToString("0.00"));
        }
        // Mining (BM mineral/random, mineral/attackby + gets_drilled, ore_redemption smelt_ore, equipment_vendor, mining shuttle)
        {
            OreDef miIron = Mining.Ore("/obj/item/stack/ore/iron"), miPlasma = Mining.Ore("/obj/item/stack/ore/plasma");
            int miWeights = 0;
            foreach (OreSpawn s in Mining.Spawn) miWeights += s.weight;
            Check(miIron != null && miIron.points == 1f && miPlasma != null && miPlasma.points == 15f && miIron.spread == 20f && Mining.Chance == 13 && miWeights == 100 && Mining.Prizes.Length > 40,
                  "BM mining data: iron 1 point (vein spread 20 %), plasma 15, 13 % of rock holds ore, spawn weights " + miWeights + ", " + Mining.Prizes.Length + " vendor prizes");
            StationAsteroid miCave = sim.Map.File.asteroid;
            float miShare = sim.HasCave ? sim.Minerals.Count / (float)miCave.rock.Length : 0f;
            Check(sim.HasCave && miShare > 0.08f && miShare < 0.45f, "the mining level (Lavaland): " + miCave.rock.Length + " rock, " + sim.Minerals.Count + " with ore (" + (miShare * 100f).ToString("0") + " %, veins spread)");
            ItemEntity miPick = sim.SpawnItem(sim.Content.Item("/obj/item/pickaxe"), p.Position, true);
            ItemEntity miDrill = sim.SpawnItem(sim.Content.Item("/obj/item/pickaxe/drill/diamonddrill"), p.Position, true);
            Check(Mathf.Abs(StationSim.DigSeconds(miPick) - 4f) < 0.01f && Mathf.Abs(StationSim.DigSeconds(miDrill) - 1.6f) < 0.01f && StationSim.DigSeconds(null) < 0f,
                  "dig time 40 ds × toolspeed: pickaxe 4 s, diamond drill 1.6 s, bare hands can't");
            sim.Destroy(miPick); sim.Destroy(miDrill);
            // Flight and excavation are tested on a fresh shift in RunMiningFlightChecks.
            // BM shaft miners: an explorer mask and an air tank, breathing from it on Lavaland (internals)
            CrewMember miMiner = sim.Crew.Find(c => c.Job != null && c.Job.id == "mining");
            Check(miMiner != null && StationSim.BreathesInternals(miMiner), "a shaft miner starts with an explorer mask and an oxygen tank and breathes from it");
            // smelt, claim, spend
            ItemEntity miPlasmaOre = sim.SpawnItem(sim.Content.Item("/obj/item/stack/ore/plasma"), p.Position, true);
            miPlasmaOre.Amount = 4;
            sim.Give(p, miPlasmaOre);
            int miSilo0;
            sim.Silo.TryGetValue("plasma", out miSilo0);
            float miPts0 = sim.OrmPoints;
            sim.SmeltOre(p, new List<ItemEntity> { miPlasmaOre });
            int miSilo1;
            sim.Silo.TryGetValue("plasma", out miSilo1);
            Check(miSilo1 - miSilo0 == 8000 && Mathf.Abs(sim.OrmPoints - miPts0 - 60f) < 0.01f, "the redemption machine smelts 4 plasma ore into 8000 units of silo plasma and banks 4 × 15 points");
            ItemEntity miId = p.IdCard;
            if (miId != null)
            {
                int miCard0 = miId.MiningPoints;
                string miClaim = sim.ClaimPoints(p);
                MiningPrize miCheap = null;
                foreach (MiningPrize pr in Mining.Prizes) if (pr.cost <= miId.MiningPoints && (miCheap == null || pr.cost < miCheap.cost)) miCheap = pr;
                int miCard1 = miId.MiningPoints;
                string miBuy = miCheap != null ? sim.BuyMiningPrize(p, miCheap, p.Position) : "-";
                Check(miCard1 >= miCard0 + 60 && miCheap != null && miId.MiningPoints == miCard1 - miCheap.cost, "points go onto the ID card and buy from the mining vendor (" + miClaim + " / " + miBuy + ")");
            }
        }
        // Vehicles (BM ridden vehicles: riding vehicle_move_delay, keycheck, wheelchair relaymove, legs_required, handle_ride)
        {
            VehicleDef veSec = Vehicles.Def("/obj/vehicle/ridden/secway"), veChair = Vehicles.Def("/obj/vehicle/ridden/wheelchair"), veCart = Vehicles.Def("/obj/vehicle/ridden/janicart");
            Check(veSec != null && veSec.delay == 2f && veSec.key == "/obj/item/key/security" && veSec.sprintDelay == 1f && veCart != null && veCart.key == "/obj/item/key/janitor"
                  && veChair != null && veChair.legs == 0 && veChair.armDelay == 10f,
                  "BM vehicles: secway 2 ds a tile (sprint 1) with the security key, janicart with the janitor key, wheelchair run_delay × 4 / arms with no legs");
            int veSecways = sim.VehicleList.FindAll(v => v.Def == veSec).Count, veChairs = sim.VehicleList.FindAll(v => v.Def == veChair).Count, veCarts = sim.VehicleList.FindAll(v => v.Def == veCart).Count;
            Check(veSecways == 3 && veChairs == 2 && veCarts == 1, "BoxStation's vehicles: " + veSecways + " secways, " + veChairs + " wheelchairs, " + veCarts + " janicart");
            StationRect veRoom = sim.Map.File.thunderhome;
            Vehicle veV = sim.VehicleList.Find(v => v.Def == veSec);
            sim.Rejuvenate(p);
            if (p.CarriedBy != null) sim.PutDown(p.CarriedBy);   // earlier tests can leave the player on a bot's shoulders
            p.Knockdown = 0f; p.Stun = 0f; p.Resting = false;
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Destroy(h);
            veV.Pos = new Vector2(veRoom.x + 3.5f, veRoom.y + 9.5f);
            p.Position = veV.Pos + new Vector2(-0.8f, 0f);
            string veMount = sim.Mount(p, veV);
            Vector2 veStart = p.Position;
            for (int i = 0; i < 30; i++) sim.MovePlayer(Vector2.right, 1f / 30f, null);
            float veNoKey = (p.Position - veStart).magnitude;
            ItemEntity veKey = sim.SpawnItem(sim.Content.Item("/obj/item/key/security"), p.Position, true);
            sim.Give(p, veKey);
            veStart = p.Position;
            for (int i = 0; i < 30; i++) sim.MovePlayer(Vector2.right, 1f / 30f, null);
            float veRode = (p.Position - veStart).magnitude;
            sim.Tick(0.05f);
            float veWant = StationSim.PlayerSpeed * StationSim.RunDelay / 2f;
            if (p.Vehicle != veV || (veV.Pos - p.Position).magnitude >= 0.01f)
                Debug.Log("STARFORGE STATION TEST      secway: vehicle " + (p.Vehicle == veV) + " gap " + (veV.Pos - p.Position).magnitude + " act " + p.CanAct + " move " + p.CanMove + " dmg " + p.Damage
                          + " stun " + p.Stun + " kd " + p.Knockdown + " buckled " + p.BuckledTo + " rest " + p.Resting + " escort " + (p.EscortedBy != null) + " grab " + (p.GrabbedBy != null) + " carried " + (p.CarriedBy != null));
            Check(p.Vehicle == veV && veNoKey < 0.01f && Mathf.Abs(veRode - veWant) < 0.3f && (veV.Pos - p.Position).magnitude < 0.01f,
                  "secway: no key, no ride; with the key it rolls " + veRode.ToString("0.00") + " tiles a second (BM 2 ds vs a runner's 2.5: " + veWant.ToString("0.00") + ") and carries its rider (" + veMount + ")");
            p.Stun = 2f;
            sim.Tick(0.05f);
            Check(p.Vehicle == null && veV.Rider == null, "a stunned rider falls off (handle_ride → Unbuckle)");
            sim.Rejuvenate(p);
            // the wheelchair: no legs needed, pushed with the arms
            p.LimbMissing[4] = true; p.LimbMissing[5] = true;
            string veNoLegs = sim.Mount(p, veV);
            Vehicle veW = sim.VehicleList.Find(v => v.Def == veChair);
            veW.Pos = new Vector2(veRoom.x + 3.5f, veRoom.y + 11.5f);
            p.Position = veW.Pos;
            string veSit = sim.Mount(p, veW);
            veStart = p.Position;
            for (int i = 0; i < 30; i++) sim.MovePlayer(Vector2.right, 1f / 30f, null);
            float veTwo = (p.Position - veStart).magnitude;
            p.LimbMissing[2] = true;
            veStart = p.Position;
            for (int i = 0; i < 30; i++) sim.MovePlayer(Vector2.right, 1f / 30f, null);
            float veOne = (p.Position - veStart).magnitude;
            Check(veNoLegs.Contains("ног") && p.Vehicle == veW && Mathf.Abs(veTwo - StationSim.PlayerSpeed * 2.5f / 5f) < 0.2f && Mathf.Abs(veOne - veTwo / 2f) < 0.15f,
                  "no legs: no secway, but a wheelchair rolls " + veTwo.ToString("0.00") + " tiles/s with two arms and " + veOne.ToString("0.00") + " with one (" + veSit + ")");
            sim.Dismount(p);
            sim.Rejuvenate(p);
            sim.Destroy(veKey);
        }
        // Paperwork (BM paper.dm, pen colour, stamps, paperbin, fax send/receive, photocopier toner and blanks.json)
        {
            ItemDef pwRedPen = sim.Content.Item("/obj/item/pen/red"), pwCap = sim.Content.Item("/obj/item/stamp/captain"), pwFolder = sim.Content.Item("/obj/item/folder/blue");
            Check(Blanks.All.Length >= 20 && pwRedPen != null && pwRedPen.ink == "red" && pwCap != null && pwCap.stampMark == "stamp-cap" && pwFolder != null && pwFolder.storage == 10,
                  "BM paperwork data: " + Blanks.All.Length + " blank forms, the red pen writes red, the captain's stamp leaves stamp-cap, a folder holds 10 sheets");
            sim.Rejuvenate(p);
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Destroy(h);
            ItemEntity pwBin = sim.SpawnItem(sim.Content.Item("/obj/item/paper_bin"), p.Position, true);
            string pwTake = sim.TakePaper(p, pwBin);
            ItemEntity pwSheet = p.HeldItem;
            Check(pwSheet != null && StationSim.IsPaper(pwSheet.Def) && pwBin.Papers == 29, "a paper bin gives a sheet (30 → " + pwBin.Papers + "): " + pwTake);
            ItemEntity pwPen = sim.SpawnItem(pwRedPen, p.Position, true);
            sim.Give(p, pwPen);
            sim.WritePaper(p, pwSheet, pwPen, "Запрос на доступ в отсек РНД.");
            string pwLong = new string('a', 6000);
            sim.WritePaper(p, pwSheet, pwPen, pwLong);
            string pwText = StationSim.PaperText(pwSheet);
            ItemEntity pwStamp = sim.SpawnItem(pwCap, p.Position, true);
            sim.StampPaper(p, pwSheet, pwStamp);
            Check(pwText.Contains("Запрос на доступ") && pwText.Contains("#b3261e") && pwText.Length <= StationSim.MaxPaperLength + 40 && pwSheet.Stamps != null && pwSheet.Stamps.Contains("stamp-cap"),
                  "writing in red ink, capped at MAX_PAPER_LENGTH (" + pwText.Length + " chars with markup), and the captain's stamp on it");
            sim.Destroy(pwPen); sim.Destroy(pwStamp);
            // fax to another department, and to Central Command
            List<KeyValuePair<int, string>> pwFaxes = sim.Faxes();
            Check(pwFaxes.Count >= 2, "fax machines on the station: " + pwFaxes.Count);
            if (pwFaxes.Count >= 2)
            {
                StationObject pwTo = sim.Map.File.objects[pwFaxes[1].Key];
                string pwSent = sim.SendFax(p, pwSheet, pwFaxes[0].Key, pwFaxes[1].Key);
                Check(pwSheet.Holder == null && sim.Items.Contains(pwSheet) && (pwSheet.Pos - new Vector2(pwTo.x + 0.5f, pwTo.y + 0.5f)).magnitude < 1f && pwSheet.Stamps.Contains("stamp-cap"),
                      "the sheet itself leaves the hand and comes out of the other fax, stamp and all (" + pwSent + ")");
                ItemEntity pwReq = sim.SpawnItem(sim.Content.Item("/obj/item/paper"), p.Position, true);
                sim.Give(p, pwReq);
                int pwSheets0 = sim.Items.FindAll(e => StationSim.IsPaper(e.Def)).Count;
                sim.SendFax(p, pwReq, pwFaxes[0].Key, -1);
                for (int i = 0; i < 100; i++) sim.Tick(0.5f);
                StationObject pwFrom = sim.Map.File.objects[pwFaxes[0].Key];
                ItemEntity pwReply = sim.Items.Find(e => StationSim.IsPaper(e.Def) && e.Stamps != null && e.Stamps.Contains("stamp-centcom") && (e.Pos - new Vector2(pwFrom.x + 0.5f, pwFrom.y + 0.5f)).magnitude < 1f);
                Check(pwReply != null && !sim.Items.Contains(pwReq), "Central Command answers a fax with a stamped reply at the sender's fax");
            }
            // the photocopier: a copy keeps words and stamps, uses 0.125 toner and a sheet; blank forms; an empty cartridge stops it
            int pwCopier = -1;
            for (int k = 0; k < sim.Map.File.objects.Length && pwCopier < 0; k++) if (sim.Map.File.objects[k].type != null && sim.Map.File.objects[k].type.StartsWith("/obj/machinery/photocopier")) pwCopier = k;
            ItemEntity pwOrig = sim.SpawnItem(sim.Content.Item("/obj/item/paper"), p.Position, true);
            pwOrig.Text = "Приказ №1"; pwOrig.Stamps = new List<string> { "stamp-ok" };
            string pwCopy = sim.CopyPaper(p, pwOrig, pwCopier);
            StationObject pwCo = sim.Map.File.objects[pwCopier];
            ItemEntity pwDup = sim.Items.Find(e => e != pwOrig && StationSim.IsPaper(e.Def) && StationSim.PaperText(e) == "Приказ №1" && e.Stamps != null && e.Stamps.Contains("stamp-ok"));
            string pwBlank = sim.PrintBlank(p, Blanks.All[0], pwCopier);
            bool pwBlankOut = sim.Items.Exists(e => StationSim.IsPaper(e.Def) && StationSim.PaperText(e).StartsWith(Blanks.All[0].code) && (e.Pos - new Vector2(pwCo.x + 0.5f, pwCo.y + 0.5f)).magnitude < 1f);
            float pwToner = sim.CopierToner(pwCopier);
            int pwPaper = sim.CopierSheets(pwCopier);
            for (int i = 0; i < 40; i++) sim.CopyPaper(p, pwOrig, pwCopier);
            string pwEmpty = sim.CopyPaper(p, pwOrig, pwCopier);
            Check(pwDup != null && pwBlankOut && Mathf.Abs(pwToner - 4.75f) < 0.001f && pwPaper == 28 && pwEmpty.Contains("кончил"),
                  "the photocopier copies words and stamps, prints the blank " + Blanks.All[0].code + ", 0.125 toner and one sheet a page (" + pwCopy + " / " + pwBlank + " / " + pwEmpty + ")");
        }
        // Languages (BM /datum/language scramble, language_holder, get_selected_language, ",x" prefix, AssignLanguage)
        {
            LanguageDef laDrac = Languages.Get("draconic"), laAcra = Languages.Get("acratarian");
            Check(Languages.All.Count >= 30 && laDrac != null && laDrac.key == "o" && laDrac.syllables.Length == 84 && laDrac.space == 40f && laDrac.priority == 90
                  && Languages.Get("common").priority == 100 && Languages.ByKey('o') == laDrac && System.Array.IndexOf(Languages.For("lizard").spoken, "draconic") >= 0
                  && Languages.For("human").spoken.Length == 1 && System.Array.IndexOf(Languages.For("ipc").whitelist, "machine") >= 0 && Languages.MaxExtra == 1
                  && laAcra != null && laAcra.complex && laAcra.additions == 95f,
                  "BM language data: " + Languages.All.Count + " languages, Draconic ,o with 84 syllables, space 40 %, priority 90 under Common's 100; lizards speak it, IPCs may pick Machine, one extra language");
            System.Random laR = new System.Random(7);
            string laLine = "Где тут ближайший шлюз, друг?";
            string laOne = Languages.Scramble(laDrac, laLine, laR), laTwo = Languages.Scramble(laDrac, laLine, laR);
            bool laSyll = true;
            foreach (string w in laOne.TrimEnd('?').Replace(". ", " ").Split(' '))
            {
                string rest = w.ToLowerInvariant();
                while (rest.Length > 0)
                {
                    string hit = null;
                    foreach (string sy in laDrac.syllables) if (rest.StartsWith(sy) && (hit == null || sy.Length > hit.Length)) hit = sy;
                    if (hit == null) break;
                    rest = rest.Substring(hit.Length);
                }
                if (rest.Length > 0 && w.Length > 0) laSyll = false;
            }
            for (int i = 0; i < 60; i++) Languages.Scramble(laDrac, "строка " + i, laR);
            string laThree = Languages.Scramble(laDrac, laLine, laR);
            Check(laOne == laTwo && laOne.EndsWith("?") && laOne.Length >= laLine.Length - 2 && char.IsUpper(laOne[0]) && laSyll && laDrac.CacheOrder.Count == Languages.CacheLength
                  && !string.IsNullOrEmpty(laThree) && Languages.Scramble(laAcra, laLine, laR).Length > 0,
                  "scramble as BM: draconic syllables, capitalised, the question mark kept, the same line twice the same until 50 newer lines push it out (" + laOne + ")");

            // Who understands what; the player has no draconic until it is picked as the additional language.
            CrewMember laLiz = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Profile != null);
            CrewMember laHum = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Profile != null && c != laLiz);
            string laLizSpecies = laLiz.Profile.species, laHumSpecies = laHum.Profile.species, laPSpecies = p.Profile.species;
            Objective laLizObj = laLiz.Obj, laHumObj = laHum.Obj;
            Vector2 laLizPos = laLiz.Position, laHumPos = laHum.Position;
            laLiz.Profile.species = "lizard";
            laHum.Profile.species = "human";
            p.Profile.species = "human";
            p.Profile.languages.Clear();
            laLiz.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            laHum.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            laLiz.Position = p.Position + new Vector2(1f, 0f);
            laHum.Position = p.Position + new Vector2(-1f, 0f);
            sim.Say(laLiz, "Ссспокойной смены всем", "draconic");
            ChatMessage laHeard = sim.Radio.Log[sim.Radio.Log.Count - 1];
            p.Profile.languages.Add("draconic");
            sim.Say(laLiz, "Ссспокойной смены всем", "draconic");
            ChatMessage laClear = sim.Radio.Log[sim.Radio.Log.Count - 1];
            // the log keeps the line as said (each client hears it its own way): what the player reads is LocalTextFor
            p.Profile.languages.Clear();
            string laJumble = sim.LocalTextFor(p, laHeard, 1f);
            p.Profile.languages.Add("draconic");
            string laPlain = sim.LocalTextFor(p, laClear, 1f);
            Check(!sim.Understands(laHum, "draconic") && sim.Understands(laLiz, "draconic") && laHeard.Language == "draconic" && laJumble != "Ссспокойной смены всем"
                  && laPlain == "Ссспокойной смены всем" && laClear.Verb == "шипит" && sim.SpokenLanguage(laLiz) == "common",
                  "a lizard's Draconic is a jumble of syllables to a human and plain once the language is learned; lizards hiss and still default to Common (" + laJumble + ")");

            // ",o": spoken only if the speaker knows the language, the prefix goes either way; after the radio prefix too.
            p.Profile.languages.Clear();
            sim.PlayerSpeaks(",o Привет");
            string laNoLang = sim.LastLanguage + "/" + sim.LastSpeech;
            p.Profile.languages.Add("draconic");
            sim.PlayerSpeaks(",o Привет");
            string laLang = sim.LastLanguage + "/" + sim.LastSpeech;
            sim.PlayerSpeaks("; ,o Проверка связи");
            string laRadio = sim.LastLanguage + "/" + sim.LastSpeech;
            Check(laNoLang == "common/Привет" && laLang == "draconic/Привет" && laRadio == "draconic/Проверка связи",
                  "the ,o prefix: Common when the speaker doesn't know Draconic, Draconic when they do, after ';' on the radio too (" + laNoLang + " · " + laLang + " · " + laRadio + ")");

            // A bot addressed in a language it doesn't know answers that it doesn't understand.
            // (the radio log is capped, so listen to what is posted)
            bool laPuzzled = false;
            System.Action<ChatMessage> laListen = m => { if (m.Text.Contains("понимаю") || m.Text.Contains("на общем") || m.Text.Contains("этого языка") || m.Text.Contains("ни слова")) laPuzzled = true; };
            sim.Radio.Received += laListen;
            string laHumName = laHum.Profile.name;
            laHum.Profile.name = "Зебедия Тестова";   // first names repeat on the crew; this one answers to it alone
            sim.PlayerSpeaks(",o Зебедия, где капитан?");
            for (int i = 0; i < 80; i++) sim.Tick(0.05f);
            laHum.Profile.name = laHumName;
            sim.Radio.Received -= laListen;
            Check(laPuzzled, "a human asked in Draconic answers that it doesn't understand");

            // Two lizards side by side now and then talk Draconic between themselves.
            laHum.Profile.species = "lizard";
            int laDracLines = 0;
            for (int i = 0; i < 60; i++) { sim.Say(laLiz, "Как смена?"); if (sim.LastLanguage == "draconic") laDracLines++; }
            laHum.Profile.species = "human";
            int laAlone = 0;
            for (int i = 0; i < 20; i++) { sim.Say(laLiz, "Как смена?"); if (sim.LastLanguage == "draconic") laAlone++; }
            Check(laDracLines > 5 && laDracLines < 45 && laAlone == 0, "lizards next to each other use Draconic in " + laDracLines + "/60 lines, a lizard among humans never");

            laLiz.Profile.species = laLizSpecies;
            laHum.Profile.species = laHumSpecies;
            p.Profile.species = laPSpecies;
            p.Profile.languages.Clear();
            laLiz.Obj = laLizObj;
            laHum.Obj = laHumObj;
            laLiz.Position = laLizPos;
            laHum.Position = laHumPos;
        }
        // Bloodsuckers (BM antagonists/bloodsucker as compiled: datum, LifeTick, coffin, Feed, powers, the sun)
        {
            BloodRules bsR = Bloodsuckers.Rules;
            BloodPowerDef bsFeedDef = Bloodsuckers.Power("feed"), bsMasq = Bloodsuckers.Power("masquerade"), bsFort = Bloodsuckers.Power("fortitude");
            bool bsTutorialClean = Bloodsuckers.Tutorial.Length >= 40;
            foreach (string l in Bloodsuckers.Tutorial) if (l.Contains("оргазм") || l.Contains("соити")) bsTutorialClean = false;
            Check(bsFeedDef != null && bsFeedDef.cooldown == 3f && bsFeedDef.bloodcost == 0f && bsMasq != null && bsMasq.bloodcost == 20f && bsMasq.drain == 0.1f
                  && bsFort != null && bsFort.bloodcost == 60f && Bloodsuckers.Power("mesmerize").range == 2 && Bloodsuckers.Power("haste").range == 15
                  && bsR.regen == 0.3f && bsR.feedAmount == 15f && bsR.maxBlood == 600f && bsR.nightSeconds == 900f && bsR.rankCost == 0.2f && bsR.weight == 6f
                  && System.Array.IndexOf(bsR.protectedJobs, "Head of Security") >= 0 && bsTutorialClean,
                  "BM bloodsucker data: Feed 3 s, Masquerade 20 blood and 0.1/s, Fortitude 60, Mesmerize 2 tiles, Haste 15; regen 0.3, feed 15, 600 blood, a rank every 900 s for 20 %; "
                  + Bloodsuckers.Tutorial.Length + " tutorial lines without the 18+ one");

            float bsSol = sim.SolTimer;
            CrewMember bsV = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && c.Profile != null && !sim.IsSecurity(c));
            CrewMember bsT = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && c.Profile != null && c != bsV && !sim.IsSecurity(c));
            Objective bsVObj = bsV.Obj, bsTObj = bsT.Obj;
            Vector2 bsVPos = bsV.Position, bsTPos = bsT.Position;
            sim.Rejuvenate(bsV);
            sim.Rejuvenate(bsT);
            bsV.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            bsT.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            sim.MakeBloodsucker(bsV);
            BloodsuckerState bsS = StationSim.Vamp(bsV);
            Check(bsS != null && bsS.Get("feed") != null && bsS.Get("masquerade") != null && bsS.Get("veil") != null && bsS.Get("tutorial") != null && bsS.Unspent == 1
                  && bsV.Antag.Objectives.Count == 3 && bsV.Antag.Objectives[0].Kind == "lair" && sim.SolTimer > 0f && bsV.NoCrit == false,
                  "a new bloodsucker has Feed, Masquerade, Veil and the tutorial, one unspent rank, the lair, hearts and survive objectives; the sun starts");

            // LifeTick: 0.1 a tick awake; brute heals by regen + additional regen at half a blood a point.
            bsV.BloodVolume = 500f;
            bsV.Brute = 10f;
            sim.BloodsuckerLife(bsV);
            sim.BloodsuckerLife(bsV);
            Check(Mathf.Abs(bsV.Brute - 9.1f) < 0.001f && Mathf.Abs(bsV.BloodVolume - 499.35f) < 0.001f && bsS.AdditionalRegen == 0.3f,
                  "LifeTick as BM: two ticks heal 0.3 then 0.6 brute for 0.15 + 0.3 blood plus 0.1 + 0.1 drain (brute " + bsV.Brute.ToString("0.###") + ", blood " + bsV.BloodVolume.ToString("0.###") + ")");

            // The coffin: claimed as the lair, torpor while hurt, the rank spent on a power for 20 % of max blood.
            Machine bsCoffin = null;
            foreach (Machine m in sim.Machines) if (StationSim.IsCoffin(m) && m.Occupant == null && sim.CoffinResident(m) == null) { bsCoffin = m; break; }   // bot bloodsuckers may hold the others
            bsV.Position = bsCoffin.Center + new Vector2(0f, -1f);
            if (!bsCoffin.Opened) sim.ToggleCloset(bsV, bsCoffin);
            float bsBefore = bsV.BloodVolume;
            sim.PutPersonIn(bsV, bsV, bsCoffin);
            bool bsClaimed = bsS.Coffin == bsCoffin && bsS.Lair == bsCoffin.Area && sim.CoffinResident(bsCoffin) == bsV;
            bool bsTorpor = bsV.Torpor;
            Check(bsClaimed && bsTorpor && bsS.Level == 1 && bsS.Unspent == 0 && bsS.Get("fortitude") != null && bsS.Get("fortitude").Level == 1 && bsS.Get("feed").Level == 1
                  && Mathf.Abs(bsS.Regen - 0.35f) < 0.0001f && bsS.FeedAmount == 17f && bsS.MaxBlood == 700f && Mathf.Abs(bsV.BloodVolume - (bsBefore - 120f)) < 0.001f,
                  "a coffin is claimed as the lair, a hurt bloodsucker sleeps in torpor and the rank buys Fortitude for 120 blood: regen 0.35, feed 17, 700 blood, every power level 1");
            sim.BloodsuckerLife(bsV);
            float bsCoffinBrute = bsV.Brute;
            for (int i = 0; i < 8 && bsV.InMachine != null; i++) sim.BloodsuckerLife(bsV);
            Check(Mathf.Abs(bsCoffinBrute - 6.5f) < 0.001f && !bsV.Torpor && bsV.InMachine == null && bsV.Brute <= 0f,
                  "torpor in the coffin heals four times faster (9.1 → " + bsCoffinBrute.ToString("0.###") + " brute in a tick), ends once brute is gone, and the bot climbs out");

            // Death is torpor; three times max health of burns is final.
            StationRect bsHome = sim.Map.File.thunderhome;   // a closed room: nobody else next to the victim
            bsV.Position = new Vector2(bsHome.x + 3.5f, bsHome.y + 3.5f);
            bsT.Position = new Vector2(bsHome.x + 2.5f, bsHome.y + 3.5f);
            bsV.Brute = 210f;
            sim.Die(bsV);
            bool bsTorporNotDead = !bsV.Dead && bsV.Torpor && !bsV.CanAct;
            bsV.Brute = 0f;
            sim.BloodsuckerLife(bsV);
            bool bsWoke = !bsV.Torpor;
            Check(bsTorporNotDead && bsWoke, "a bloodsucker beaten to death falls into torpor instead and gets up once healed");

            // Feed: silent from the wrist (0.3 of 17 every 2 s after 4.25 s), aggressive from the grabbed neck knocks the victim out.
            bsV.BloodVolume = 400f;
            bsT.BloodVolume = 560f;
            string bsFeed = sim.UsePower(bsV, "feed");
            for (int i = 0; i < 66; i++) sim.Tick(0.1f);
            float bsSilentTaken = 560f - bsT.BloodVolume;
            bool bsAwake = bsT.Stun <= 0f;
            sim.UsePower(bsV, "feed");
            sim.Grab(bsV, bsT);
            sim.Grab(bsV, bsT);
            bsS.Get("feed").ReadyAt = 0f;
            bsT.Stun = 2.4f;   // held still through the windup (bots try to break grabs)
            string bsLoud = sim.UsePower(bsV, "feed");
            for (int i = 0; i < 25; i++) sim.Tick(0.1f);
            bool bsKnocked = bsT.Stun > 4f && bsT.Knockdown > 1.5f;
            sim.UsePower(bsV, "feed");
            sim.ReleaseGrab(bsV);
            Check(bsFeed == null && bsLoud == null && Mathf.Abs(bsSilentTaken - 5.1f) < 0.3f && bsAwake && bsKnocked && !bsS.Get("feed").Active,
                  "Feed as BM: from the wrist 0.3 × 17 = " + bsSilentTaken.ToString("0.0") + " blood a sip and the victim stays up; from a tight grab the victim is out cold");

            // Masquerade: costs 20, stops healing and gives back crit and breathing; Fortitude: brute ×0.8 × 0.6, no knockdown.
            bsV.BloodVolume = 500f;
            sim.UsePower(bsV, "masquerade");
            sim.Tick(0.1f);
            bool bsMasqOn = bsS.Masquerade && !bsV.NoCrit && !StationSim.HasTrait(bsV, "NOBREATH") && !sim.HandleHealing(bsV, 1f) && Mathf.Abs(bsV.BloodVolume - 480f) < 0.1f;
            sim.UsePower(bsV, "masquerade");
            sim.Tick(0.1f);
            bool bsMasqOff = !bsS.Masquerade && bsV.NoCrit && StationSim.HasTrait(bsV, "NOBREATH");
            bsS.Get("fortitude").ReadyAt = 0f;
            sim.UsePower(bsV, "fortitude");
            bsV.PrevBrute = bsV.Brute = 0f;
            bsV.PrevKnockdown = bsV.Knockdown = 0f;
            bsV.Brute = 10f;
            bsV.Knockdown = 4f;
            sim.BloodsuckerDamage(bsV);
            float bsFortBrute = bsV.Brute, bsFortKnock = bsV.Knockdown;
            sim.UsePower(bsV, "fortitude");
            bsV.Brute = 0f;
            bsV.Knockdown = 0f;
            Check(bsMasqOn && bsMasqOff && Mathf.Abs(bsFortBrute - 4.8f) < 0.001f && bsFortKnock == 0f && Mathf.Abs(bsS.FortitudeResist - 1f) < 0.001f,
                  "Masquerade: 20 blood, no regeneration, crit and breathing like a mortal; Fortitude at level 1: 10 brute → " + bsFortBrute.ToString("0.0") + ", no knockdown");

            // Frenzy below 25 + 10 × rank, out at 250 + 10 × rank (with a 2 s paralysis).
            bsV.BloodVolume = 20f;
            bsV.Cuffed = true;
            sim.BloodsuckerLife(bsV);
            bool bsFrenzy = bsS.Frenzied && !bsV.Cuffed && StationSim.VampMuted(bsV) && sim.UsePower(bsV, "masquerade") != null;
            bsV.BloodVolume = 265f;
            sim.BloodsuckerLife(bsV);
            Check(bsFrenzy && !bsS.Frenzied && bsV.Knockdown >= 2f, "frenzy at 20 blood (below 35): cuffs torn, mute, only Feed; over 260 the bloodsucker comes to");
            bsV.Knockdown = 0f;

            // Mesmerize: face to face, 6 s, then 13.8 + 1.2 × level seconds frozen.
            BloodPower bsMes = sim.BuyPower(bsV, "mesmerize");
            bsMes.Level = 1;
            bsV.BloodVolume = 500f;
            bsT.Stun = 0f;
            bsT.Knockdown = 0f;
            bsV.Position = new Vector2(bsHome.x + 3.5f, bsHome.y + 3.5f);
            bsT.Position = new Vector2(bsHome.x + 2.5f, bsHome.y + 3.5f);
            bsT.SetFacing(bsV.Position - bsT.Position);
            string bsMesm = sim.FirePower(bsV, "mesmerize", bsT.Position, bsT);
            for (int i = 0; i < 61; i++) sim.Tick(0.1f);
            Check(bsMesm == null && bsT.Stun >= 14.5f && bsT.Mesmerized > 0f && bsV.BloodVolume <= 450.01f && bsV.BloodVolume > 447f,
                  "Mesmerize: after 6 s of the stare the victim stands frozen for 15 s (level 1) and the 50 blood is paid only then (" + bsMesm + ", stun " + bsT.Stun.ToString("0.0")
                  + ", mesm " + bsT.Mesmerized.ToString("0.0") + ", blood " + bsV.BloodVolume.ToString("0.0") + ", active " + bsMes.Active + " timer " + bsMes.Timer.ToString("0.0")
                  + " dist " + (bsT.Position - bsV.Position).magnitude.ToString("0.0") + " vconsc " + (!bsV.Torpor && bsV.Stun <= 0f) + ")");
            bsT.Stun = 0f;
            bsT.Mesmerized = 0f;

            // Trespass: two steps through a door, never through a wall.
            sim.BuyPower(bsV, "trespass");
            Int2 bsDoor = new Int2(-1, -1), bsFrom = bsDoor, bsTo = bsDoor, bsWall = bsDoor, bsWallFrom = bsDoor;
            for (int x = 2; x < sim.Map.Width - 2 && bsDoor.x < 0; x++)
                for (int y = 2; y < sim.Map.Height - 2 && bsDoor.x < 0; y++)
                    if (sim.Map.DoorAt(x, y) != null && !sim.Map.IsSolid(x - 1, y) && !sim.Map.IsSolid(x + 1, y) && sim.Map.DoorAt(x - 1, y) == null && sim.Map.DoorAt(x + 1, y) == null)
                    { bsDoor = new Int2(x, y); bsFrom = new Int2(x - 1, y); bsTo = new Int2(x + 1, y); }
            for (int x = 2; x < sim.Map.Width - 2 && bsWall.x < 0; x++)
                for (int y = 2; y < sim.Map.Height - 2 && bsWall.x < 0; y++)
                    if (sim.Map.File.turfKind[sim.Map.Index(x, y)] == StationFile.TurfWall && !sim.Map.IsSolid(x - 1, y) && !sim.Map.IsSolid(x + 1, y))
                    { bsWall = new Int2(x, y); bsWallFrom = new Int2(x - 1, y); }
            bsV.BloodVolume = 500f;
            bsV.Position = new Vector2(bsWallFrom.x + 0.5f, bsWallFrom.y + 0.5f);
            string bsWallTry = sim.FirePower(bsV, "trespass", new Vector2(bsWall.x + 1.5f, bsWall.y + 0.5f), null);
            bsV.Position = new Vector2(bsFrom.x + 0.5f, bsFrom.y + 0.5f);
            string bsDoorTry = sim.FirePower(bsV, "trespass", new Vector2(bsTo.x + 0.5f, bsTo.y + 0.5f), null);
            Check(bsDoor.x >= 0 && bsWallTry == "Стена на пути." && bsDoorTry == null && bsV.Cell == bsTo && Mathf.Abs(bsV.BloodVolume - 470f) < 0.01f,
                  "Trespass: through the door at " + bsDoor.x + "," + bsDoor.y + " for 30 blood, but a wall stops it");
            bsV.Stun = 0f;

            // The sun (BlueMoon): no burning, a rank to everyone every 900 s and Vanishing Act to those with a lair.
            sim.SolTimer = 0.05f;
            sim.Tick(0.1f);
            Check(bsS.Unspent == 1 && bsS.Get("gohome") != null && sim.SolTimer > 890f, "the sun gives a rank every 900 s (BlueMoon took the burning out) and Vanishing Act to a bloodsucker with a lair");

            // The bot hunts when low on blood.
            bsV.BloodVolume = 300f;
            bool bsHunts = sim.BotVampChoice(bsV) == "vamp_feed";

            // Final death: burns of three times max health.
            bsV.Burn = 400f;
            sim.BloodsuckerLife(bsV);
            Check(bsHunts && bsS.FinalDeath && bsV.Dead, "a hungry bot bloodsucker goes hunting; 400 burns are its final death");

            sim.Rejuvenate(bsV);
            bsV.Antag = null;
            bsV.AntagGoal = null;
            bsV.NoCrit = false;
            bsV.Profile.languages.Remove("vampiric");
            sim.ReleaseCoffin(bsCoffin);
            bsV.Obj = bsVObj;
            bsT.Obj = bsTObj;
            bsV.Position = bsVPos;
            bsT.Position = bsTPos;
            sim.SolTimer = bsSol;
            sim.ArmedPower = null;
        }
        // Frozen bodies (BM #3552, BODYTEMP_FROZEN_THRESHOLD 154 K): no brain decay and no cold damage while frozen
        {
            CrewMember fzC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && !sim.IsSecurity(c));
            Vector2 fzPos = fzC.Position;
            Objective fzObj = fzC.Obj;
            StationRect fzHome = sim.Map.File.thunderhome;
            fzC.Position = new Vector2(fzHome.x + 2.5f, fzHome.y + 2.5f);
            sim.Kill(fzC);
            int fzI = sim.Map.Index(fzC.Cell.x, fzC.Cell.y);
            float fzTemp = sim.Atmos.Temp[fzI];
            float fzBrain0 = fzC.Organ[StationSim.Brain], fzBurn0 = fzC.Burn;
            fzC.BodyTemp = 100f;   // a body that has been out in the cold (BM checks bodytemperature)
            for (int i = 0; i < 30; i++) { sim.Atmos.Temp[fzI] = 100f; sim.Tick(0.1f); }
            float fzBrainCold = fzC.Organ[StationSim.Brain], fzBurnCold = fzC.Burn;
            fzC.BodyTemp = 293f;   // thawed
            for (int i = 0; i < 30; i++) { sim.Atmos.Temp[fzI] = 293f; sim.Tick(0.1f); }
            float fzBrainWarm = fzC.Organ[StationSim.Brain];
            sim.Atmos.Temp[fzI] = fzTemp;
            Check(fzBrainCold == fzBrain0 && fzBurnCold == fzBurn0 && fzBrainWarm > fzBrainCold,
                  "a corpse at 100 K keeps its brain (" + fzBrain0.ToString("0.0") + " → " + fzBrainCold.ToString("0.0") + ") and takes no cold burns; at 293 K it decays (" + fzBrainWarm.ToString("0.0") + ")");
            sim.Rejuvenate(fzC);
            fzC.Position = fzPos;
            fzC.Obj = fzObj;
        }
        // MODsuits (BM modules/mod): the MOD core from the crafting menu, the shell assembled step by step, the suit on the back,
        // a cell and a module through the panel, deploy, activation sealing piece by piece 0.9 s apart, cell drain, shutdown
        {
            CrewMember mdC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && !c.Cuffed);
            Vector2 mdOld = mdC.Position;
            Objective mdObj = mdC.Obj;
            mdC.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            ItemEntity mdBag;
            mdC.Worn.TryGetValue("back", out mdBag);
            if (mdBag != null) sim.Unequip(mdC, "back");
            for (int h = 0; h < mdC.Hands.Length; h++) if (mdC.Hands[h] != null) sim.Destroy(mdC.Hands[h]);
            Vector2 mdAt = mdC.Position;
            System.Func<string, int, ItemEntity> mdSpawn = (t, n) => { ItemEntity e = sim.SpawnItem(sim.Content.Item(t), mdAt, true); if (e != null && n > 1) e.Amount = n; return e; };

            // the core: cable 5, rods 2, glass 1, a heart and a screwdriver within reach (recipes_misc.dm mod_core)
            FoodRecipe mdCoreR = Crafting.Get("mod_core");
            mdSpawn("/obj/item/stack/cable_coil", 10); mdSpawn("/obj/item/stack/rods", 2); mdSpawn("/obj/item/stack/sheet/glass", 1);
            ItemEntity mdShriver = mdSpawn("/obj/item/screwdriver", 1);
            int mdMissNoHeart = mdCoreR != null ? sim.RecipeMissing(mdCoreR, sim.Surroundings(mdC)).Count : -1;
            mdSpawn("/obj/item/organ/heart", 1);
            string mdCoreRes = mdCoreR != null ? sim.CraftFood(mdC, mdCoreR) : "no recipe";
            ItemEntity mdCore = mdC.HeldItem;
            Check(mdCoreR != null && mdCoreR.time == 70 && mdMissNoHeart == 1 && mdCore != null && mdCore.Def.type == "/obj/item/mod/construction/core" && mdShriver.Def != null && sim.Items.Contains(mdShriver),
                  "the MOD core is crafted from 5 cable, 2 rods, glass and a heart with a screwdriver in 7 s; without the heart one thing is missing (" + mdCoreRes + ")");

            // the shell: core → screwdriver → helmet, chestplate, gauntlets, boots → wrench → screwdriver → plating
            ItemEntity mdShell = mdSpawn("/obj/item/mod/construction/shell", 1);
            List<string> mdSteps = new List<string>();
            System.Action<ItemEntity> mdUse = h => { sim.ModUse(mdC, h, mdShell); mdSteps.Add(StationSim.ShellStep(mdShell.Def)); };
            string mdEarly = sim.ModUse(mdC, mdSpawn("/obj/item/mod/construction/helmet", 1), mdShell);
            mdUse(mdCore);
            mdUse(mdShriver);
            foreach (string mdP in new[] { "helmet", "chestplate", "gauntlets", "boots" }) mdUse(mdSpawn("/obj/item/mod/construction/" + mdP, 1));
            mdUse(mdSpawn("/obj/item/wrench", 1));
            mdUse(mdShriver);
            string mdBuilt = sim.ModUse(mdC, mdSpawn("/obj/item/mod/construction/armor/engineering", 1), mdShell);
            ItemEntity mdSuit = sim.Items.Find(e => e.Mod != null && (e.Pos - mdAt).magnitude < 1f);
            Check(StationSim.ShellStep(mdShell.Def) == "screwed_assembly" || !sim.Items.Contains(mdShell), "the shell is used up by the plating");
            Check(mdEarly == "Нужно ядро MOD (MOD core)." && string.Join(",", mdSteps.ToArray()) == "core,screwed_core,helmet,chestplate,gauntlets,boots,wrenched_assembly,screwed_assembly"
                  && mdSuit != null && mdSuit.Mod.Theme.id == "engineering" && mdSuit.Mod.Cell == null && mdSuit.Mod.Parts[0] != null && mdSuit.Mod.Parts[3] != null,
                  "the MOD shell takes the core, a screwdriver, the four parts, a wrench and a screwdriver, each step its own sprite; the plating makes an engineering MODsuit without a cell (" + string.Join(",", mdSteps.ToArray()) + "; " + mdBuilt + ")");

            if (mdSuit != null)
            {
                ModSuitState mdM = mdSuit.Mod;
                sim.PickUp(mdC, mdSuit);
                bool mdOn = sim.Equip(mdC, mdSuit) && StationSim.WornMod(mdC) == mdM;
                string mdNoCell = sim.ModToggleActivate(mdC);
                sim.ModUse(mdC, mdShriver, mdSuit);
                bool mdOpen = mdM.Open;
                ItemEntity mdCell = mdSpawn("/obj/item/stock_parts/cell/high", 1);
                sim.ModUse(mdC, mdCell, mdSuit);
                string mdMagRes = sim.ModUse(mdC, mdSpawn("/obj/item/mod/module/magboot", 1), mdSuit);
                sim.ModUse(mdC, mdShriver, mdSuit);
                sim.ModDeployAll(mdC);
                ItemEntity mdHead, mdFeet;
                mdC.Worn.TryGetValue("head", out mdHead);
                mdC.Worn.TryGetValue("feet", out mdFeet);
                Check(mdOn && mdNoCell.StartsWith("Сначала разверните") && mdOpen && !mdM.Open && mdM.Cell == mdCell && mdM.Cell.Charge == 10000f && mdM.Get("magboot") != null
                      && mdHead == mdM.Parts[0] && mdFeet == mdM.Parts[3] && StationSim.ModSlowdown(mdC) > 0f,
                      "worn on the back, the MOD takes a high cell (10000) and a magboot module through the screwdriver panel and deploys its four pieces (" + mdMagRes + ")");

                string mdAct = sim.ModToggleActivate(mdC);
                Tick(sim, 1.0f);
                bool mdBootsFirst = mdM.Parts[3].Def.type.EndsWith("/sealed") && !mdM.Parts[0].Def.type.EndsWith("/sealed") && !mdM.Active;
                Tick(sim, 4.0f);
                bool mdSealed = mdM.Active && mdM.Parts[0].Def.type.EndsWith("/sealed") && mdC.Worn["back"].Def.type.EndsWith("/sealed");
                ItemEntity mdSuitW;
                mdC.Worn.TryGetValue("suit", out mdSuitW);
                bool mdProof = mdSuitW != null && mdSuitW.Def.pressureProof && mdM.Parts[0].Def.pressureProof;
                sim.ModToggleModule(mdC, mdM.Get("magboot"));
                float mdC0 = mdM.Cell.Charge;
                Tick(sim, 2.0f);
                float mdDrain = (mdC0 - mdM.Cell.Charge) / 2f;
                float mdWant = mdM.Theme.cellDrain + mdM.Get("magboot").Def.active;
                foreach (ModModuleState mdX in mdM.Modules) if (mdX.Def.type != mdM.Get("magboot").Def.type) mdWant += mdX.Active ? mdX.Def.active : mdX.Def.idle;
                Check(mdAct == "MODsuit запускается…" && mdBootsFirst && mdSealed && mdProof && StationSim.ModOn(mdC, "magboot") && Mathf.Abs(mdDrain - mdWant) < 0.6f,
                      "activation seals boots first and the helmet last, 0.9 s a step; the sealed suit holds pressure, the magboots work and the cell drains " + mdDrain.ToString("0.##") + "/s (BM " + mdWant.ToString("0.##") + ")");

                mdM.Cell.Charge = 0.01f;
                Tick(sim, 0.3f);
                bool mdDead = !mdM.Active && !mdM.Parts[0].Def.type.EndsWith("/sealed");
                string mdOff = sim.TakeFromSlot(mdC, "back");
                ItemEntity mdHead2;
                mdC.Worn.TryGetValue("head", out mdHead2);
                Check(mdDead && mdOff == null && StationSim.WornMod(mdC) == null && mdHead2 == null && !mdM.Deployed[0] && mdC.HeldItem == mdSuit,
                      "an empty cell shuts the suit down; taking the MOD off the back retracts every piece (" + mdOff + ")");
                if (mdC.HeldItem == mdSuit) sim.Destroy(mdSuit);
            }
            for (int h = 0; h < mdC.Hands.Length; h++) if (mdC.Hands[h] != null) sim.Destroy(mdC.Hands[h]);
            if (mdBag != null) { sim.PickUp(mdC, mdBag); sim.Equip(mdC, mdBag); }
            mdC.Position = mdOld;
            mdC.Obj = mdObj;
        }

        // Reach (BM Adjacent): an item on a diagonal table tile, offset to the far corner, is still in reach; two tiles away is not.
        // The Robotics Surgery windoor takes its type's dir (eastright: EAST), not the map default.
        {
            CrewMember rcC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            Vector2 rcOld = rcC.Position;
            rcC.Position = new Vector2(145.5f, 98.5f);
            ItemEntity rcGloves = sim.SpawnItem("/obj/item/clothing/gloves/color/latex", new Vector2(146.95f, 99.95f));
            ItemEntity rcFar = sim.SpawnItem("/obj/item/clothing/gloves/color/latex", new Vector2(147.5f, 99.5f));
            bool rcNear = sim.Adjacent(rcC, rcGloves.Pos), rcFarOk = sim.Adjacent(rcC, rcFar.Pos);
            DoorState rcDoor = null;
            foreach (DoorState rcD in sim.Map.Doors) if (rcD.Info.name == "Robotics Surgery") rcDoor = rcD;
            Check(rcNear && !rcFarOk && (rcGloves.Pos - rcC.Position).magnitude > 1.6f && rcDoor != null && rcDoor.Info.dir == 4,
                  "an item in the far corner of a diagonal table tile is in reach (BM Adjacent), two tiles away is not; the Robotics Surgery windoor faces east");
            sim.Destroy(rcGloves);
            sim.Destroy(rcFar);
            rcC.Position = rcOld;
        }

        // Closets and crates (BM closet open / close): what fell out on opening goes back in on closing, every time
        {
            CrewMember clC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            List<string> clBad = new List<string>();
            int clChecked = 0;
            foreach (Machine clM in sim.Machines)
            {
                if (clM.Cls != "closet" || clM.Contents.Count < 2 || clM.Opened) continue;
                if (clChecked >= 25) break;
                clChecked++;
                clM.Locked = false;
                int clBefore = clM.Contents.Count;
                sim.ToggleCloset(clC, clM);
                int clOut = sim.ItemsAt(clM.Cell) != null ? sim.ItemsAt(clM.Cell).Count : 0;
                sim.ToggleCloset(clC, clM);
                if (clM.Contents.Count != clBefore || clOut < clBefore) clBad.Add(clM.Info.type + " " + clBefore + "→out " + clOut + "→in " + clM.Contents.Count);
            }
            Check(clChecked > 5 && clBad.Count == 0, "closets and crates take back on closing everything that fell out on opening (" + clChecked + " checked" + (clBad.Count > 0 ? "; " + string.Join("; ", clBad.ToArray()) : "") + ")");
        }

        // Walls joined at runtime (BM smooth_icon): a new wall next to an old one changes both sprites; taking it away restores them
        {
            StationFile wsF = sim.Map.File;
            Int2 wsCell = new Int2(-1, -1), wsWall = new Int2(-1, -1);
            for (int wsI = 0; wsI < wsF.turfKind.Length && wsCell.x < 0; wsI++)
            {
                if (wsF.turfKind[wsI] != StationFile.TurfWall || wsF.turfSmooth[wsI] < 0) continue;
                int wx = wsI % sim.Map.Width, wy = wsI / sim.Map.Width;
                foreach (Int2 d in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
                {
                    int nx = wx + d.x, ny = wy + d.y;
                    if (!sim.Map.InBounds(nx, ny) || wsF.turfKind[sim.Map.Index(nx, ny)] != StationFile.TurfFloor) continue;
                    if (sim.Crew.Exists(c => c.Cell == new Int2(nx, ny)) || sim.MachineAt(new Int2(nx, ny)) != null || sim.Map.DoorAt(nx, ny) != null) continue;
                    wsCell = new Int2(nx, ny); wsWall = new Int2(wx, wy); break;
                }
            }
            sim.ResmoothAround(wsWall);   // the import keys sprites by the raw neighbours; the same picture, a different index
            int wsOld = wsF.turfSprite[sim.Map.Index(wsWall.x, wsWall.y)];
            sim.SetTurf(wsCell, StationFile.TurfWall, true);
            int wsJoined = wsF.turfSprite[sim.Map.Index(wsWall.x, wsWall.y)];
            bool wsNewSet = wsF.turfSmooth[sim.Map.Index(wsCell.x, wsCell.y)] >= 0;
            sim.SetTurf(wsCell, StationFile.TurfFloor, false);
            int wsBack = wsF.turfSprite[sim.Map.Index(wsWall.x, wsWall.y)];
            Check(wsCell.x >= 0 && wsJoined != wsOld && wsBack == wsOld && wsNewSet,
                  "a wall built next to a wall joins it (the old wall's sprite changes) and breaking it gives the old edge back (BM smooth_icon)");
        }

        // Taking things off someone (BM strippable): a dead body's worn item comes into the free hand
        {
            CrewMember stA = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            CrewMember stB = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c != stA && c.Worn.ContainsKey("head") == false && c.Worn.ContainsKey("uniform"));
            if (stB == null) stB = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c != stA && c.Worn.ContainsKey("uniform"));
            Vector2 stOld = stA.Position;
            stA.Position = stB.Position + new Vector2(1f, 0f);
            for (int h = 0; h < stA.Hands.Length; h++) if (stA.Hands[h] != null) sim.Destroy(stA.Hands[h]);
            ItemEntity stUni = stB.Worn["uniform"];
            string stRes = sim.StripItem(stA, stB, "uniform");
            Check(stRes != null && stA.HeldItem == stUni && !stB.Worn.ContainsKey("uniform"), "stripping takes the jumpsuit off into the free hand (" + stRes + ")");
            for (int stH = 0; stH < stA.Hands.Length; stH++) if (stA.Hands[stH] == stUni) stA.Hands[stH] = null;
            sim.Equip(stB, stUni);
            stA.Position = stOld;
        }

        // Stack crafting (BM stack recipes): cardboard makes a box into the hand, metal builds a stool in front of you
        {
            CrewMember scC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            for (int h = 0; h < scC.Hands.Length; h++) if (scC.Hands[h] != null) sim.Destroy(scC.Hands[h]);
            ItemEntity scMetal = sim.SpawnItem(sim.Content.ItemLike("/obj/item/stack/sheet/metal"), scC.Position, true);
            scMetal.Amount = 20;
            sim.PickUp(scC, scMetal);
            List<CraftRecipe> scList = sim.RecipesFor(scMetal);
            CraftRecipe scStool = scList.Find(r => r.Result == "/obj/structure/chair/stool");
            int scObjs = sim.Map.File.objects.Length;
            string scRes = scStool != null ? sim.Craft(scC, scMetal, scStool, 1) : "no stool recipe";
            bool scBuilt = sim.Map.File.objects.Length == scObjs + 1 && sim.Map.File.objects[scObjs].type == "/obj/structure/chair/stool" && scMetal.Amount == 19;
            Check(scList.Count > 50 && scStool != null && scBuilt, "metal has the BM stack recipes (" + scList.Count + ") and a stool is built in front of the crafter (" + scRes + ")");
            sim.Destroy(scMetal);
        }

        // Harm intent on an item: a swing, glassware breaks
        {
            CrewMember hiC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            ItemEntity hiBeaker = sim.SpawnItem(sim.Content.ItemLike("/obj/item/reagent_containers/glass/beaker"), hiC.Position + new Vector2(0.6f, 0f), true);
            ItemEntity hiWrench = sim.SpawnItem("/obj/item/wrench", hiC.Position);
            sim.HitItem(hiC, hiBeaker, hiWrench);
            Check(!sim.Items.Contains(hiBeaker) && hiC.AttackAnim > 0f, "hitting a beaker with a wrench (harm intent) swings and breaks it");
            sim.Destroy(hiWrench);
        }


        // A coffin from planks (BM wood stack_recipe "coffin": 5 planks) — a bot bloodsucker with no coffin in reach makes its own lair
        {
            CrewMember cfC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && !sim.IsSecurity(c));
            Vector2 cfPos = cfC.Position;
            Objective cfObj = cfC.Obj;
            float cfSol = sim.SolTimer;
            StationRect cfHome = sim.Map.File.thunderhome;
            cfC.Position = new Vector2(cfHome.x + 3.5f, cfHome.y + 3.5f);
            cfC.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            sim.MakeBloodsucker(cfC);
            ItemDef cfWood = sim.Content.ItemLike("/obj/item/stack/sheet/mineral/wood");
            ItemEntity cfPlanks = sim.SpawnItem(cfWood, cfC.Position, true);
            cfPlanks.Amount = 6;
            sim.PickUp(cfC, cfPlanks);
            cfC.SetFacing(new Vector2(0f, -1f));
            int cfClosets = sim.MachinesOf("closet").Count;
            Machine cfMade;
            string cfRes = sim.BuildCoffin(cfC, cfPlanks, out cfMade);
            bool cfBuilt = cfRes == null && cfMade != null && StationSim.IsCoffin(cfMade) && sim.MachinesOf("closet").Count == cfClosets + 1 && cfPlanks.Amount == 1 && cfMade.Opened;
            cfC.Position = cfMade != null ? cfMade.Center + new Vector2(0f, 1f) : cfC.Position;
            string cfIn = cfMade != null ? sim.PutPersonIn(cfC, cfC, cfMade) : "no coffin";
            Check(cfBuilt && cfIn == null && StationSim.Vamp(cfC).Coffin == cfMade && cfC.InMachine == cfMade,
                  "5 planks make a coffin (" + cfRes + "), the bloodsucker lies in it and claims it as the lair (" + cfIn + ")");
            if (cfC.InMachine != null) sim.EjectOccupant(cfC.InMachine, false);
            if (cfMade != null) sim.ReleaseCoffin(cfMade);
            cfC.Antag = null;
            cfC.NoCrit = false;
            cfC.Profile.languages.Remove("vampiric");
            sim.Rejuvenate(cfC);
            cfC.Position = cfPos;
            cfC.Obj = cfObj;
            sim.SolTimer = cfSol;
        }
        // Surgery (BM /datum/surgery, surgery_step initiate/get_chance, surgery/get_propability_multiplier, heal/success)
        {
            SurgeryDef suTend = Surgeries.Get("healing/brute/basic");
            SurgeryDef suTendNow = suTend;
            SurgeryStepDef suHeal = Surgeries.Step("heal/brute/basic");
            Check(Surgeries.All.Length >= 60 && Surgeries.Ported.Count >= 35 && suTend != null && string.Join(" ", suTend.steps) == "incise retract_skin incise clamp_bleeders heal/brute/basic close"
                  && suHeal != null && suHeal.brute == 10f && suHeal.bonus == 15f && StationSim.ToolPercent(Surgeries.Step("incise"), sim.SpawnItem(sim.Content.Item("/obj/item/scalpel"), p.Position, true)) == 100f,
                  "BM surgery data: " + Surgeries.All.Length + " operations (" + Surgeries.Ported.Count + " ported), tend bruises = incise, retract, incise, clamp, heal 10 + damage/15, close; scalpel 100 %");
            CrewMember suP = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && !StationSim.RoboticBody(c) && c.Job != null && c.Job.department != "medical");
            Int2 suOp = sim.OperatingTables[0];
            sim.Rejuvenate(suP);
            suP.Obj = new Objective { Kind = ObjKind.Wait, Timer = 9999f };
            suP.Position = new Vector2(suOp.x + 0.5f, suOp.y + 0.5f);
            suP.Resting = true;
            p.Position = suP.Position + new Vector2(0f, -1f);
            ItemEntity suScalpel = sim.SpawnItem(sim.Content.Item("/obj/item/scalpel"), p.Position, true);
            suP.Surgery = new Surgery { Def = suTend, Zone = "chest", Surgeon = p };
            float suAwake = sim.StepChance(p, suP, suScalpel);
            StationSim.Blood(suP).Add("/datum/reagent/medicine/morphine", 5f, 310f);
            float suMorphine = sim.StepChance(p, suP, suScalpel);
            suP.Position = new Vector2(suOp.x + 0.5f, suOp.y - 2.5f);
            StationSim.Blood(suP).Clear();
            float suFloor = sim.StepChance(p, suP, suScalpel);
            suP.Position = new Vector2(suOp.x + 0.5f, suOp.y + 0.5f);
            Check(Mathf.Abs(suAwake - 40f) < 0.01f && Mathf.Abs(suMorphine - 100f) < 0.01f && suFloor <= 0f,
                  "step chance as BM: scalpel on an operating table, patient awake 40 %, on morphine 100 %, awake on the floor 0 % (" + suAwake + " / " + suMorphine + " / " + suFloor + ")");
            // tend wounds on a sedated patient: every step at 100 %, the heal step repeats until the bruises are gone
            StationSim.Blood(suP).Add("/datum/reagent/toxin/chloralhydrate", 10f, 310f);
            suP.Brute = 60f;
            suP.Surgery = null;
            foreach (SurgeryDef sd in sim.SurgeriesFor(suP, "chest")) if (sd.id.StartsWith("healing/brute")) suTendNow = sd;   // the researched upgrade replaces the basic one
            string suStart = sim.StartSurgery(p, suP, suTendNow, "chest");
            string[] suTools = { "/obj/item/scalpel", "/obj/item/retractor", "/obj/item/scalpel", "/obj/item/hemostat", "/obj/item/hemostat", "/obj/item/cautery" };
            string suLast = "";
            for (int suJ = 0; suJ < suTools.Length && suP.Surgery != null; suJ++)
            {
                ItemEntity suTool = sim.SpawnItem(sim.Content.Item(suTools[suJ]), p.Position, true);
                suLast = sim.SurgeryStep(p, suP, suTool);
                sim.Destroy(suTool);
            }
            Check(suP.Surgery == null && suP.Brute < 1f, "tend wounds (bruises) on a sedated patient: 60 brute healed by the repeating heal step (" + suStart + " … " + suLast + ")");
            // brain surgery: the saw deals 50 brute (BM apply_damage), fix_brain takes 60 off the brain
            suP.Organ[StationSim.Brain] = 70f;
            suP.Brute = 0f;
            SurgeryDef suBrain = Surgeries.Get("brain_surgery");
            bool suListed = sim.SurgeriesFor(suP, "head").Contains(suBrain);
            sim.StartSurgery(p, suP, suBrain, "head");
            string[] suBrainTools = { "/obj/item/scalpel", "/obj/item/retractor", "/obj/item/circular_saw", "/obj/item/hemostat", "/obj/item/hemostat", "/obj/item/cautery" };
            float suAfterSaw = -1f;
            for (int suI = 0, suTries = 0; suI < suBrainTools.Length && suP.Surgery != null && suTries < 40; suTries++)
            {
                ItemEntity suTool = sim.SpawnItem(sim.Content.Item(suBrainTools[suI]), p.Position, true);
                int suStep = suP.Surgery.Step;
                sim.SurgeryStep(p, suP, suTool);
                sim.Destroy(suTool);
                if (suP.Surgery == null || suP.Surgery.Step != suStep) { if (suBrainTools[suI].Contains("saw")) suAfterSaw = suP.Brute; suI++; }
            }
            Check(suListed && suP.Surgery == null && Mathf.Abs(suP.Organ[StationSim.Brain] - 10f) < 0.01f && suAfterSaw >= 50f,
                  "brain surgery: the saw deals 50 brute, fix_brain takes 60 off the brain (70 → " + suP.Organ[StationSim.Brain] + ", brute after the saw " + suAfterSaw + ")");
            // advanced operations come with their techweb node; a researched one replaces the basic version
            SurgeryDef suLobo = Surgeries.Get("advanced/lobotomy");
            bool suHadAdv = sim.Researched.Contains("adv_surgery"), suHadImp = sim.Researched.Contains("imp_wt_surgery");
            sim.Researched.Remove("adv_surgery");
            sim.Researched.Remove("imp_wt_surgery");
            bool suHidden = !sim.SurgeriesFor(suP, "head").Contains(suLobo);
            sim.Researched.Add("adv_surgery");
            bool suShown = sim.SurgeriesFor(suP, "head").Contains(suLobo);
            sim.Researched.Remove("adv_surgery");
            sim.Researched.Add("imp_wt_surgery");
            bool suReplaced = !sim.SurgeriesFor(suP, "chest").Contains(suTend) && sim.SurgeriesFor(suP, "chest").Contains(Surgeries.Get("healing/brute/upgraded"));
            sim.Researched.Remove("imp_wt_surgery");
            if (suHadAdv) sim.Researched.Add("adv_surgery");
            if (suHadImp) sim.Researched.Add("imp_wt_surgery");
            Check(suHidden && suShown && suReplaced, "lobotomy needs the adv_surgery node; with imp_wt_surgery the upgraded tend wounds replaces the basic one");
            // a synthetic body gets the mechanic operations
            string suSpecies = suP.Profile.species;
            suP.Profile.species = "ipc";
            bool suRobo = sim.SurgeriesFor(suP, "chest").Exists(sd => sd.id.StartsWith("robot_healing")) && !sim.SurgeriesFor(suP, "chest").Exists(sd => sd.id.StartsWith("healing/"));
            suP.Profile.species = suSpecies;
            Check(suRobo, "an IPC (ROBOTIC_LIMBS) is repaired with the mechanic operations, not tend wounds");
            // a bot doctor sets a broken rib
            suP.Fractured = true;
            CrewMember suDoc = sim.Crew.Find(c => c.Department == "medical" && !c.IsPlayer && !c.Dead) ?? p;
            int suOps = sim.BotSurgery(suDoc, suP);
            Check(!suP.Fractured && suOps > 0, "a bot doctor runs the needed operations: the broken rib is set (" + suOps + " operations)");
            StationSim.Blood(suP).Clear();
            suP.Resting = false;
            suP.Obj = new Objective();
            sim.Rejuvenate(suP);
        }
        // Hydroponics (BM hydroponics.dm process, seeds.dm harvest/prepare_result, seed_extractor seedify, weedinvasion)
        {
            SeedDef hyTom = Botany.Seed("/obj/item/seeds/tomato");
            Check(Botany.Seeds.Length > 100 && hyTom != null && hyTom.maturation == 8 && hyTom.production == 6 && hyTom.yield == 3 && hyTom.potency == 10 && System.Array.IndexOf(hyTom.traits, "repeated_harvest") >= 0,
                  "BM seeds: " + Botany.Seeds.Length + ", tomato maturation 8, production 6, yield 3, potency 10, repeated harvest");
            Machine hySeeds = sim.MachinesOf("vending").Find(m => m.Type.Contains("hydroseeds"));
            Check(hySeeds != null && hySeeds.Stock.Count > 20, "MegaSeed Servitor stocked from BM product_categories (" + (hySeeds != null ? hySeeds.Stock.Count : 0) + " kinds)");
            Machine hyTray = sim.MachinesOf("hydro_tray").Find(m => !m.Type.Contains("/soil") && sim.LightPowered(m.Area));
            PlantTray hyT = hyTray.Plant;
            hyT.Seed = null; hyT.Weeds = 0f; hyT.Pests = 0f; hyT.Toxic = 0f; hyT.Water = 100f;
            p.Position = hyTray.Center + new Vector2(0f, -1f);
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Destroy(h);
            ItemEntity hySeed = sim.SpawnItem(sim.Content.Item("/obj/item/seeds/tomato"), p.Position, true);
            sim.Give(p, hySeed);
            string hyPlanted = sim.TrayUse(p, hyTray, hySeed);
            Check(hyT.Seed != null && hyT.Age == 1 && Mathf.Approximately(hyT.Health, hyTom.endurance) && !sim.Items.Contains(hySeed), "a tomato seed is planted: age 1, health = endurance (" + hyPlanted + ")");
            hyT.Nutri.Add("/datum/reagent/plantnutriment/eznutriment", 10f, 293f);   // earlier tests ran the station long enough to drain the tray
            float hyNutri0 = hyT.Nutri.Total;
            sim.TrayCycle(hyTray);
            Check(hyT.Age == 2 && hyT.Nutri.Total < hyNutri0 && hyT.Water < 100f, "a tray cycle ages the plant, drains a unit of nutrient and 1-6 water (water " + hyT.Water + ", nutrients " + hyT.Nutri.Total.ToString("0.#") + ")");
            for (int i = 0; i < 40 && !hyT.Harvest && !hyT.Dead; i++) { hyT.Water = 100f; hyT.Weeds = 0f; hyT.Pests = 0f; if (hyT.Nutri.Total < 2f) hyT.Nutri.Add("/datum/reagent/plantnutriment/eznutriment", 10f, 293f); sim.TrayCycle(hyTray); }
            Check(hyT.Harvest && hyT.Age > hyT.Seed.Production, "the tomato bears fruit after maturation and production (age " + hyT.Age + ", production " + hyT.Seed.Production + ")");
            if (hyT.Harvest)
            {
                PlantSeed hyGrown = hyT.Seed;
                int hyBefore = sim.Items.Count;
                string hyHv = sim.TrayHand(p, hyTray);
                List<ItemEntity> hyFruit = sim.Items.GetRange(hyBefore, sim.Items.Count - hyBefore).FindAll(e => e.Seed != null);
                bool hyRightReagents = hyFruit.Count > 0 && hyFruit.TrueForAll(e => {
                    SeedDef hyd = e.Seed.Def;
                    foreach (ReagentAmount hyr in hyd.reagents) if (Mathf.Abs(e.Chem.Amount(hyr.id) - (1f + Mathf.Round(e.Seed.Potency * hyr.amount))) > 0.01f) return false;
                    return true; });
                Check(hyFruit.Count == hyGrown.Yield && hyRightReagents && hyT.Seed != null && !hyT.Harvest,
                      "harvest: yield " + hyGrown.Yield + " products, each with 1 + round(potency × multiplier) of its reagents; the tomato keeps growing (" + hyHv + ")");
                ItemEntity hyOne = hyFruit.Find(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/grown/tomato") ?? hyFruit[0];
                int hySeedsBefore = sim.Items.FindAll(e => e.Def.type.StartsWith("/obj/item/seeds/")).Count;
                string hyEx = sim.ExtractSeeds(p, hyOne, hyTray.Center);
                int hyGot = sim.Items.FindAll(e => e.Def.type.StartsWith("/obj/item/seeds/")).Count - hySeedsBefore;
                Check(hyGot >= 1 && hyGot <= 4 && !sim.Items.Contains(hyOne), "the seed extractor gives 1-4 seeds of the product (" + hyEx + ")");
            }
            // watering from a bucket, feeding from a bottle
            hyT.Water = 20f;
            ItemEntity hyBucket = sim.SpawnItem(sim.Content.ItemLike("/obj/item/reagent_containers/glass/bucket"), p.Position, true);
            sim.FillWith(hyBucket, "вода", p.Position);
            sim.Give(p, hyBucket);
            string hyWet = sim.TrayUse(p, hyTray, hyBucket);
            ItemEntity hyEz = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/glass/bottle/nutrient/ez"), p.Position, true);
            sim.Give(p, hyEz);
            float hyEz0 = hyT.Nutri.Amount("/datum/reagent/plantnutriment/eznutriment");
            sim.TrayUse(p, hyTray, hyEz);
            Check(hyT.Water > 20f && hyT.Nutri.Amount("/datum/reagent/plantnutriment/eznutriment") > hyEz0, "water from a bucket fills the tray, E-Z-Nutrient goes into its beaker (" + hyWet + ")");
            // a dead plant and the weeds
            hyT.Health = 0f; hyT.Water = 0f; hyT.Nutri.Clear();   // a watered, fed plant heals 1-2 in the same cycle (BM order)
            sim.TrayCycle(hyTray);
            Check(hyT.Dead, "a plant at 0 health dies");
            sim.TrayHand(p, hyTray);
            hyT.Weeds = 10f;
            for (int i = 0; i < 30 && hyT.Seed == null; i++) { hyT.Weeds = 10f; sim.TrayCycle(hyTray); }
            Check(hyT.Seed != null && System.Array.Exists(Botany.Weeds, w => w.seed == hyT.Seed.Def.type), "weeds at 10 overrun an empty tray (" + (hyT.Seed != null ? hyT.Seed.Name : "-") + ")");
            // the botanist bot picks a ready crop for the kitchen
            CrewMember hyBot = sim.Crew.Find(c => c.Job != null && c.Job.id == "hydro" && !c.IsPlayer && !c.Dead);
            if (hyBot != null)
            {
                hyT.Seed = PlantSeed.Of(hyTom); hyT.Dead = false; hyT.Age = 10;
                hyT.Harvest = true;
                Vector2 hyHome = hyBot.Position;
                hyBot.Position = hyTray.Center + new Vector2(0f, -0.9f);
                int hyProduce = sim.Produce;
                string hyDid = sim.TendTrays(hyBot);
                hyBot.Position = hyHome;
                Check(sim.Produce > hyProduce && !hyT.Harvest, "a botanist bot harvests a ready tray for the kitchen (" + hyDid + ")");
            }
        }
        // Kitchen (BM food_and_drinks: microwave_act, slice, rolling pin, processor, gibber, table recipes, food mixtures, bites)
        {
            Check(Kitchen.Recipes.Length > 300 && Kitchen.Processor.Length >= 8 && Kitchen.Mixtures.Length >= 5 && Kitchen.Cooked("/obj/item/reagent_containers/food/snacks/meat/slab") == "/obj/item/reagent_containers/food/snacks/meat/steak/plain",
                  "BM kitchen data: " + Kitchen.Recipes.Length + " table recipes, " + Kitchen.Processor.Length + " processor recipes, " + Kitchen.Mixtures.Length + " food mixtures, slab → plain steak");
            Machine mw = sim.MachinesOf("microwave")[0];
            Vector2 at = mw.Center + new Vector2(0f, -1f);
            p.Position = at;
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Destroy(h);
            ItemEntity slab = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/meat/slab"), at, true);
            ItemEntity rock = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/badrecipe"), at, true);
            sim.Give(p, slab);
            string ins = sim.MicrowaveInsert(p, mw, slab);
            sim.Give(p, rock);
            sim.MicrowaveInsert(p, mw, rock);
            mw.Dirty = 0;
            mw.Broken = false;
            string st = sim.MicrowaveStart(p, mw);
            for (int i = 0; i < 120 && mw.Cooking > 0f; i++) sim.Tick(0.1f);
            ItemEntity steak = sim.Items.Find(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/meat/steak/plain" && (e.Pos - mw.Center).magnitude < 1f);
            Check(steak != null && mw.Contents.Count == 0 && mw.Dirty == 3 && steak.Chem != null && steak.Chem.Amount("/datum/reagent/consumable/nutriment") > 0f,
                  "microwave: 10 s, slab → steak with the slab's nutriment, a snack without cooked_type burns; dirt +1 per dish, +1 more for the mess (" + ins + " / " + st + ", dirt " + mw.Dirty + ")");
            mw.Dirty = StationSim.MicrowaveMaxDirt;
            ItemEntity again = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/meat/slab"), at, true);
            sim.Give(p, again);
            string dirty = sim.MicrowaveInsert(p, mw, again);
            ItemEntity soap = sim.SpawnItem(sim.Content.ItemLike("/obj/item/soap"), at, true);
            sim.Give(p, soap);
            sim.MicrowaveInsert(p, mw, soap);
            Check(again.Container == null && mw.Dirty == 0, "a filthy microwave takes nothing until it is washed with soap (" + dirty + ")");
            sim.Destroy(again); sim.Destroy(soap);
            // knife on a pizza on a table, rolling pin on dough
            Int2 table = new Int2(-1, -1);
            for (int dy = -6; dy <= 6 && table.x < 0; dy++)
                for (int dx = -6; dx <= 6 && table.x < 0; dx++)
                    if (sim.Map.IsTable(mw.X + dx, mw.Y + dy)) table = new Int2(mw.X + dx, mw.Y + dy);
            Vector2 tp = new Vector2(table.x + 0.5f, table.y + 0.5f);
            p.Position = tp + new Vector2(0f, -0.9f);
            ItemEntity pizza = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/pizza/margherita"), tp, true);
            float pizzaNutri = pizza.Chem.Amount("/datum/reagent/consumable/nutriment");
            ItemEntity knife = sim.SpawnItem(sim.Content.Item("/obj/item/kitchen/knife"), p.Position, true);
            sim.Give(p, knife);
            string cut = sim.KitchenUse(p, knife, pizza);
            List<ItemEntity> slices = sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/pizzaslice/margherita");
            Check(slices.Count == 6 && Mathf.Abs(slices[0].Chem.Amount("/datum/reagent/consumable/nutriment") - pizzaNutri / 6f) < 0.01f, "a knife slices a margherita on the table into 6 slices sharing its reagents (" + cut + ")");
            ItemEntity dough = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/dough"), tp, true);
            ItemEntity pin = sim.SpawnItem(sim.Content.Item("/obj/item/kitchen/rollingpin"), p.Position, true);
            sim.Give(p, pin);
            string rolled = sim.KitchenUse(p, pin, dough);
            Check(sim.Items.Exists(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/flatdough"), "a rolling pin flattens dough (" + rolled + ")");
            // food mixture: flour + water in a beaker = dough
            ItemEntity bk = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/glass/beaker/large"), p.Position, true);
            StationSim.HolderOf(bk).Add("/datum/reagent/consumable/flour", 30f, 293f);
            int doughs = sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/dough").Count;
            string mix = sim.FillWith(bk, "вода", p.Position);
            Check(sim.Items.FindAll(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/dough").Count == doughs + 2, "flour 30 + water in a beaker → 2 dough (BM dough reaction 15 + 10): " + mix);
            // table recipe: steak + bun → burger, with their reagents and the burger's bonus
            ItemEntity bun = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/bun"), tp, true);
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Destroy(h);   // knife and rolling pin away: crafting reaches hands and tiles, not the backpack
            sim.Give(p, steak);
            FoodRecipe burger = System.Array.Find(Kitchen.Recipes, r => r.id == "burger");
            List<string> miss = sim.RecipeMissing(burger, sim.Surroundings(p));
            string made = miss.Count == 0 ? sim.CraftFood(p, burger) : string.Join(", ", miss.ToArray());
            ItemEntity bg = sim.Items.Find(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/burger/plain");
            Check(bg != null && bun.Def != null && !sim.Items.Contains(bun) && bg.Chem.Amount("/datum/reagent/consumable/nutriment/vitamin") >= 1f, "table recipe: plain steak + bun → burger with their reagents and its bonus vitamin (" + made + ")");
            // eating bite by bite
            if (bg != null)
            {
                foreach (ItemEntity h in p.Hands) if (h != null && h != bg) sim.Destroy(h);
                if (bg.Holder != p) sim.Give(p, bg);
                float biteBefore = bg.Chem.Total;
                sim.Consume(p, bg);
                Check(sim.Items.Contains(bg) && Mathf.Abs(biteBefore - bg.Chem.Total - bg.Def.bite) < 0.01f, "food is eaten in bites of bitesize (" + bg.Def.bite + " of " + biteBefore.ToString("0.#") + " units)");
                for (int i = 0; i < 40 && sim.Items.Contains(bg); i++) sim.Consume(p, bg);
                Check(!sim.Items.Contains(bg), "the last bite finishes the burger");
            }
            // processor: slab → raw meatball; gibber: monkey → monkey slab
            ItemEntity slab2 = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/food/snacks/meat/slab"), p.Position, true);
            string pr = sim.ProcessFood(p, slab2, p.Position);
            Check(sim.Items.Exists(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/rawmeatball"), "the food processor turns a slab into a raw meatball (" + pr + ")");
            sim.SpawnCreature("monkey", p.Position + new Vector2(0.5f, 0f), null);
            string gib = sim.GibMonkey(p.Position);
            Check(sim.Items.Exists(e => e.Def.type == "/obj/item/reagent_containers/food/snacks/meat/slab/monkey"), "the gibber makes monkey meat (" + gib + ")");
        }
        // Xenobiology (BM simple_animal/slime, slime_extracts.dm)
        Check(sim.Creatures.Exists(c => c.Kind == "slime" && c.Colour == "grey"), "grey slimes in the xenobiology pens (" + sim.Creatures.Count + " creatures)");
        Check(StationSim.ColourDef("grey") != null && StationSim.ColourDef("grey").mutations.Length == 4 && StationSim.SlimeReactionCount > 30, "BM mutation table and " + StationSim.SlimeReactionCount + " extract reactions");
        {
            Vector2 pen = new Vector2(sim.Map.File.thunderhome.x + 8.5f, sim.Map.File.thunderhome.y + 9.5f);   // an open room with nobody else in it
            p.Position = pen + new Vector2(-3f, 0f);
            Creature baby = sim.SpawnCreature("slime", pen, "grey");
            baby.Nutrition = 1000f;
            for (int i = 0; i < 400 && !baby.Adult; i++) { baby.Nutrition = Mathf.Max(baby.Nutrition, 990f); sim.Tick(0.5f); }
            Check(baby.Adult, "a well-fed baby slime grows up after 10 growth steps (" + baby.AmountGrown + ")");
            baby.MutationChance = 99f;
            baby.AmountGrown = 10;
            List<Creature> kids = sim.SlimeSplit(baby);
            Check(kids.Count == 4 && kids.Exists(k => k.Colour != "grey") && kids.TrueForAll(k => System.Array.IndexOf(StationSim.ColourDef("grey").mutations, k.Colour) >= 0 || k.Colour == "grey"), "an adult splits into 4 babies that mutate by the table (" + string.Join(", ", kids.ConvertAll(k => k.Colour).ToArray()) + ")");
            Creature hungry = kids[0];
            hungry.Nutrition = 100f;
            for (int k = 1; k < kids.Count; k++) kids[k].Nutrition = 1000f;   // the siblings are fed, only this one hunts
            Creature monkey = sim.SpawnCreature("monkey", hungry.Position + new Vector2(0.8f, 0f), null);
            for (int i = 0; i < 300 && !monkey.Dead; i++) sim.Tick(0.2f);
            Check(monkey.Dead && hungry.Nutrition > 150f, "a hungry slime eats a monkey (nutrition " + hungry.Nutrition.ToString("0") + ")");
            hungry.Dead = true;
            hungry.Position = pen;
            int itemsBefore = sim.Items.Count;
            string pr = sim.ProcessCreatures(pen, true);
            ItemEntity ex = sim.Items.Find(e => e.Def.type == StationSim.ColourDef(hungry.Colour).extract);
            Check(ex != null, "the slime processor gives the extract (" + pr + ")");
            ItemEntity grey = sim.SpawnItem(sim.Content.Item("/obj/item/slime_extract/grey"), pen, true);
            ItemEntity syr = sim.SpawnItem(sim.Content.Item("/obj/item/reagent_containers/glass/beaker"), pen, false);
            StationSim.HolderOf(syr).Add("/datum/reagent/blood", 5f, 310f);
            int cubes = sim.Items.FindAll(e => StationSim.IsMonkeyCube(e.Def)).Count;
            string rx = sim.Pour(p, syr, grey);
            Check(sim.Items.FindAll(e => StationSim.IsMonkeyCube(e.Def)).Count >= cubes + 3, "grey extract + blood → 3 monkey cubes (" + rx + ")");
        }
        // Command: go to a point, work priorities
        CrewMember worker = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.CanAct && c.Job != null && c.Job.id != "janitor" && !c.Cuffed && !sim.AreaName(c).Contains("Brig") && !sim.AreaName(c).Contains("Prison") && !sim.AreaName(c).Contains("Cell") && sim.SafeAir(c.Cell));   // in good air: bad air sends anyone running   // not someone locked up
        if (worker != null)
        {
            sim.Rejuvenate(worker);
            { SecurityRecord wr = sim.RecordOf(worker); wr.Status = WantedStatus.None; wr.Warrant = false; sim.Incidents.RemoveAll(x => x.Perp == worker); foreach (CrewMember of in sim.Crew) if (of.Obj != null && of.Obj.Incident != null && of.Obj.Incident.Perp == worker) sim.FinishObjective(of); }   // earlier checks may have left them wanted: officers would come for them and they would run
            worker.ChangeOpinion(p, 60f);
            Int2 dest = worker.Cell;
            foreach (Int2 h in sim.Map.Hallway) if ((new Vector2(h.x, h.y) - worker.Position).magnitude > 5f && (new Vector2(h.x, h.y) - worker.Position).magnitude < 12f && sim.SafeAir(h)) { dest = h; break; }
            int took = sim.Command(p, new List<CrewMember> { worker }, 2, dest);
            Check(took == 1 && worker.Obj.Kind == ObjKind.GoTo, "command «go to»: the person heads for the point");
            string goTrace = "from " + worker.Cell.x + "," + worker.Cell.y + (worker.BuckledTo >= 0 ? " seated" : "") + " path " + worker.Path.Count;
            for (int i = 0; i < 400 && worker.Obj.Kind == ObjKind.GoTo; i++) { sim.Tick(0.1f); if (i % 40 == 0 || worker.Obj.Kind != ObjKind.GoTo) { int wi = sim.Map.Index(worker.Cell.x, worker.Cell.y); goTrace += " > " + worker.Cell.x + "," + worker.Cell.y + ":" + worker.Obj.Kind + (worker.Travelling ? "T" : "") + worker.Path.Count + (worker.Obj.Kind == ObjKind.Flee ? " [" + worker.Obj.Text + " p" + sim.Atmos.Pressure(wi).ToString("0") + " fire" + sim.Atmos.Fire[wi].ToString("0.0") + " pl" + sim.Atmos.Plasma[wi].ToString("0.0") + " T" + sim.Atmos.Temp[wi].ToString("0") + "]" : ""); } }
            Check(worker.Obj.Kind == ObjKind.Wait && (worker.Position - new Vector2(dest.x + 0.5f, dest.y + 0.5f)).magnitude < 2f, "…arrives and holds position (" + worker.Obj.Kind + " at " + worker.Cell.x + "," + worker.Cell.y + " for " + dest.x + "," + dest.y + ", " + sim.AreaName(worker) + "; " + goTrace + ")");
            sim.Command(p, new List<CrewMember> { worker }, 9, p.Cell);
            StationTask clean = new StationTask { Kind = TaskKind.Clean, Dept = "service", Cell = worker.Cell };
            Check(!sim.CanDoTask(worker, clean), "by department a non-janitor does not clean");
            StationSim.SetWorkPriority(worker, TaskKind.Clean, 1);
            Check(sim.CanDoTask(worker, clean), "work priority 1 on cleaning: now they clean too (RimWorld work tab)");
            StationSim.SetWorkPriority(worker, TaskKind.Clean, 0);
            Check(!sim.CanDoTask(worker, clean), "work switched off: never");
            StationSim.SetWorkPriority(worker, TaskKind.Clean, -1);
        }
        // Console
        StationUI ui = UnityEngine.Object.FindObjectOfType<StationUI>();
        if (ui != null) Check(ui.RunCommand("heal me") != null && p.Damage == 0f, "console: heal me");
    }

    /// <summary>The BM atmos port against BM's own numbers (gas_mixture share, auxmos generic fire, LINDA_fire, vent_pump, pump).</summary>
    /// <summary>A bot shaft miner's whole trip, run last: it keeps the station going for minutes.</summary>
    static void RunMinerTrip(StationSim sim)
    {
        // a bot miner's trip: out, dig towards the ore, back, smelt
        CrewMember miBot = sim.Crew.Find(c => c.Job != null && c.Job.id == "mining" && !c.IsPlayer && !c.Dead);
        if (miBot != null)
        {
            sim.Rejuvenate(miBot);
            int miVeins0 = sim.Minerals.Count;
            float miBank0 = sim.OrmPoints;
            // the trip starts from the supply department (earlier tests may have left the bot somewhere it has no access out of)
            List<Int2> sup = sim.Map.DepartmentSpots("supply");
            if (sup != null && sup.Count > 0) sim.Teleport(miBot, new Vector2(sup[0].x + 0.5f, sup[0].y + 0.5f));
            bool miPath = sim.PathTo(miBot, new Int2((int)sim.MiningDock.x, (int)sim.MiningDock.y));
            miBot.Travelling = false;
            miBot.Obj = new Objective { Kind = ObjKind.Mining, Timer = 400f };
            bool miWent = false;
            string miTrace = "";
            for (int i = 0; i < 1200 && miBot.Obj.Kind == ObjKind.Mining; i++) { sim.Tick(0.5f); if (sim.InCave(miBot.Position)) miWent = true; if (i % 25 == 0) miTrace += " " + miBot.Obj.Stage + "@" + miBot.Cell + (miBot.Travelling ? "t" : "") + "/" + miBot.Obj.Timer.ToString("0"); }
            Check(miWent && sim.Minerals.Count < miVeins0 && miBot.Obj.Kind != ObjKind.Mining && !sim.InCave(miBot.Position),
                  "a bot shaft miner flies out, digs " + (miVeins0 - sim.Minerals.Count) + " ore veins, comes back and smelts (bank " + miBank0.ToString("0") + " → " + sim.OrmPoints.ToString("0") + "; went " + miWent + ", path to dock " + miPath + ", now " + miBot.Obj.Kind + " at " + miBot.Cell + "; trace" + miTrace + ")");
        }
    }

    static void RunAtmosBM()
    {
        // A sealed 5x1 corridor: one tile full, the rest empty.
        AtmosGrid g = new AtmosGrid(7, 3);
        for (int y = 0; y < 3; y++) for (int x = 0; x < 7; x++) g.InitTile(x + y * 7, false, y != 1 || x == 0 || x == 6);
        for (int x = 1; x < 6; x++) { g.O2[x + 7] = 0f; g.N2[x + 7] = 0f; }
        g.AddMoles(1 + 7, AtmosGrid.GO2, 100f, AtmosGrid.T20C);
        g.Activate(8);
        float before = 0f; for (int x = 1; x < 6; x++) before += g.Moles(x + 7);
        for (int c = 0; c < 400; c++) g.Process();
        float after = 0f, lo = float.MaxValue, hi = 0f;
        for (int x = 1; x < 6; x++) { float m = g.Moles(x + 7); after += m; lo = Mathf.Min(lo, m); hi = Mathf.Max(hi, m); }
        Check(Mathf.Abs(after - before) < 0.01f, "BM share(): moles are conserved (" + before.ToString("0.000") + " → " + after.ToString("0.000") + ")");
        Check(hi - lo < 1f, "BM share(): a closed corridor evens out to the BM sharing threshold, MINIMUM_MOLES_DELTA_TO_MOVE (" + lo.ToString("0.0") + "…" + hi.ToString("0.0") + " mol)");
        // One share step by hand: tile with 100 mol and one neighbour, adjacent 1 -> 50 / 2 moved each way? BM: delta = (100 - 0) / (adj + 1).
        AtmosGrid s = new AtmosGrid(4, 3);
        for (int y = 0; y < 3; y++) for (int x = 0; x < 4; x++) s.InitTile(x + y * 4, false, y != 1 || x == 0 || x == 3);
        s.O2[5] = 100f; s.N2[5] = 0f; s.O2[6] = 0f; s.N2[6] = 0f;
        s.Activate(5);
        s.Process();
        Check(Mathf.Abs(s.O2[6] - 50f) < 0.01f, "BM share(): one cycle moves (100 − 0) / (1 + 1) = 50 mol (" + s.O2[6].ToString("0.00") + ")");

        // Plasma fire: 10 plasma + 30 O2, lit at 700 K -> CO2, heat, a hotspot; it spreads to a plasma-filled neighbour.
        AtmosGrid f = new AtmosGrid(5, 3);
        for (int y = 0; y < 3; y++) for (int x = 0; x < 5; x++) f.InitTile(x + y * 5, false, y != 1 || x == 0 || x == 4);
        for (int x = 1; x < 4; x++) { f.AddMoles(x + 5, AtmosGrid.GPlasma, 10f, AtmosGrid.T20C); f.AddMoles(x + 5, AtmosGrid.GO2, 30f, AtmosGrid.T20C); }
        f.Ignite(6, 700f);
        Check(f.Fire[6] > 0f, "a spark over plasma and oxygen starts a hotspot (hotspot_expose)");
        float maxT = 0f;
        for (int c = 0; c < 40; c++) { f.Process(); maxT = Mathf.Max(maxT, f.Temp[6]); }
        Check(f.CO2[6] > 1f && maxT > 1000f, "plasma burns into CO2 and the tile heats up (max " + maxT.ToString("0") + " K, CO2 " + f.CO2[6].ToString("0.0") + ")");
        Check(f.CO2[8] > 0.5f, "the fire spreads to the next tiles along the corridor (CO2 at the far end " + f.CO2[8].ToString("0.0") + ")");

        // Vent: into a vacuum room it does nothing (BM vent_pump returns on zero environment pressure).
        {
            // Use the pipeline formulas directly: a pressure pump fills 200 L per cycle toward its target.
            GasMix input = GasMix.Air(4000f, 2000f), output = new GasMix { Volume = 2000f };
            float target = 300f;
            for (int c = 0; c < 400 && output.Pressure < target - 1f; c++)
            {
                float mol = Mathf.Min((target - output.Pressure) * 200f / (input.Temp * AtmosGrid.R), input.Moles * Mathf.Min(1f, 200f / input.Volume));
                output.Add(input.Take(mol));
            }
            Check(Mathf.Abs(output.Pressure - target) < 2f, "pressure pump: output reaches its target (" + output.Pressure.ToString("0") + " kPa)");
            GasMix va = GasMix.Air(400f, 1000f), vb = GasMix.Air(100f, 3000f);
            GasMix.Equalize(va, vb);
            Check(Mathf.Abs(va.Pressure - vb.Pressure) < 0.5f && Mathf.Abs(va.Pressure - 175f) < 1f, "open valve: two pipelines become one (" + va.Pressure.ToString("0") + " = " + vb.Pressure.ToString("0") + " kPa)");
        }

    }

    static void RunSystems(StationSim sim)
    {
        ContentDB db = ContentDB.Instance;
        Check(db.Items.Count > 1000 && db.Designs.Count > 800 && db.Nodes.Count > 100, "content: items " + db.Items.Count + ", designs " + db.Designs.Count + ", nodes " + db.Nodes.Count);
        Check(sim.Items.Count > 1500, "items on the map: " + sim.Items.Count);
        Check(sim.MachinesOf("protolathe").Count > 0 && sim.MachinesOf("rnd_console").Count > 0 && sim.MachinesOf("mechfab").Count > 0, "R&D machines on the map");

        // Research
        sim.ResearchPoints = 50000f;
        int before = sim.Researched.Count, designs = sim.KnownDesigns.Count;
        TechNode pick = null;
        foreach (TechNode n in db.Nodes) if (sim.CanResearch(n) && (pick == null || n.cost < pick.cost)) pick = n;
        Check(pick != null && sim.Research(pick, null) && sim.Researched.Count == before + 1 && sim.KnownDesigns.Count >= designs, "research a node (" + (pick != null ? pick.name : "-") + ")");

        // Fabrication
        Machine lathe = sim.MachinesOf("protolathe")[0];
        lathe.Broken = false;
        sim.UpdateAreaPower();
        List<DesignDef> available = sim.DesignsFor(lathe);
        DesignDef d = available.Find(x => sim.CanAfford(x));
        string err = d != null ? sim.Fabricate(lathe, d, null) : "no design";
        int itemsBefore = sim.Items.Count;
        Tick(sim, 25f);
        Check(err == null && sim.Items.Exists(i => i.Def.type == d.path && i.Holder == null && (i.Pos - lathe.Center).magnitude < 2f), "protolathe prints '" + (d != null ? d.name : "-") + "' (" + available.Count + " designs, err " + (err ?? "none") + ")");

        // Robotics
        Machine fab = sim.MachinesOf("mechfab")[0];
        // a cyborg by hand (BM robot_suit attackby): limbs in any order change the frame's sprite; the chest needs wire and a cell,
        // the head two flashes, the MMI a brain and goes in last with the frame on the floor
        {
            Vector2 rbAt = fab.Center + new Vector2(0.4f, -0.5f);
            System.Func<string, ItemEntity> rbSpawn = t => sim.SpawnItem(t, rbAt);
            CrewMember rbC = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c.CanAct);
            ItemEntity rbSuit = rbSpawn(StationSim.RobotSuit), rbChest = rbSpawn("/obj/item/bodypart/chest/robot"), rbHead = rbSpawn("/obj/item/bodypart/head/robot");
            ItemEntity rbMmi = rbSpawn("/obj/item/mmi");
            string rbChestEarly = sim.ModUse(rbC, rbChest, rbSuit);
            string rbHeadEarly = sim.ModUse(rbC, rbHead, rbSuit);
            sim.ModUse(rbC, rbSpawn("/obj/item/bodypart/r_leg/robot"), rbSuit);
            string rbState1 = rbSuit.Def.type;
            sim.ModUse(rbC, rbSpawn("/obj/item/bodypart/l_arm/robot"), rbSuit);
            string rbState2 = rbSuit.Def.type;
            string rbMmiEarly = sim.ModUse(rbC, rbMmi, rbSuit);
            ItemEntity rbCable = rbSpawn("/obj/item/stack/cable_coil");
            rbCable.Amount = 5;
            sim.ModUse(rbC, rbCable, rbChest);
            sim.ModUse(rbC, rbSpawn("/obj/item/stock_parts/cell/high"), rbChest);
            sim.ModUse(rbC, rbSpawn(StationSim.Flash), rbHead);
            sim.ModUse(rbC, rbSpawn(StationSim.Flash), rbHead);
            foreach (ItemEntity rbP in new[] { rbChest, rbHead, rbSpawn("/obj/item/bodypart/r_arm/robot"), rbSpawn("/obj/item/bodypart/l_leg/robot") }) sim.ModUse(rbC, rbP, rbSuit);
            string rbEmptyMmi = sim.ModUse(rbC, rbMmi, rbSuit);
            sim.ModUse(rbC, rbSpawn("/obj/item/organ/brain"), rbMmi);
            int borgs = sim.Crew.FindAll(c => c.IsSilicon).Count;
            string rbLive = sim.ModUse(rbC, rbMmi, rbSuit);
            Check(rbChestEarly == "Сначала проложите в груди провод." && rbHeadEarly == "Сначала вставьте в голову две вспышки." && rbState1 == StationSim.RobotSuit + "/frame_16"
                  && rbState2 == StationSim.RobotSuit + "/frame_17" && sim.Content.Item(rbState2) != null && rbMmiEarly.StartsWith("ММИ ставится последним") && rbCable.Amount == 4
                  && rbEmptyMmi == "Пустой ММИ — сначала вставьте мозг." && rbLive == "Киборг ожил." && sim.Crew.FindAll(c => c.IsSilicon).Count == borgs + 1 && !sim.Items.Contains(rbSuit),
                  "a cyborg is built by hand: limbs onto the endoskeleton in any order (sprite frame_16 → frame_17), the chest wired and powered, two flashes in the head, the brain into the MMI, the MMI last (" + rbLive + ")");
        }
        foreach (string part in StationSim.Assemblies[0].Parts) sim.SpawnItem(part, fab.Center + new Vector2(0.4f, -0.5f));
        Check(sim.Assemble(StationSim.Assemblies[0], fab, null) == null && sim.Items.Exists(i => i.Def.kind == "mech"), "Ripley mech assembled");

        // earlier checks leave holes in the hull: patch them, a culprit drifting into space would leave the officer nothing to reach
        foreach (int hole in sim.Breaches.ToArray()) sim.SealBreach(sim.Map.FromIndex(hole));
        Tick(sim, 2f);
        // Security: a crime in front of an officer
        CrewMember officer = sim.Crew.Find(c => !c.IsPlayer && sim.IsSecurity(c) && c.CanAct && c.Job.id == "officer") ?? sim.Crew.Find(c => !c.IsPlayer && sim.IsSecurity(c) && c.CanAct);
        // a civilian or service worker (an engineer may well run into rooms an officer has no access to, as in BM)
        CrewMember perp = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !sim.IsSecurity(c) && c.CanAct && !c.Job.head && (c.Department == "service" || c.Department == "civilian"))
                       ?? sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !sim.IsSecurity(c) && c.CanAct && !c.Job.head);
        if (officer != null && perp != null)
        {
            // a stretch of hallway far from windows and space (earlier checks blow windows out: a culprit would flee into space)
            foreach (Int2 hc in sim.Map.Hallway)
            {
                bool clear = true;
                for (int dy = -4; dy <= 4 && clear; dy++)
                    for (int dx = -4; dx <= 4 && clear; dx++)
                    {
                        int hx = hc.x + dx, hy = hc.y + dy;
                        if (!sim.Map.InBounds(hx, hy) || sim.Map.File.turfKind[sim.Map.Index(hx, hy)] == StationFile.TurfSpace) clear = false;
                        else foreach (int k in sim.Map.ObjectsAt(hx, hy)) if (sim.Map.File.objects[k].kind == "window" || sim.Map.File.objects[k].kind == "grille") clear = false;
                    }
                if (!clear || sim.Map.IsSolid(hc.x + 1, hc.y)) continue;
                sim.Teleport(officer, new Vector2(hc.x + 0.5f, hc.y + 0.5f));
                break;
            }
            perp.Position = officer.Position + new Vector2(1f, 0f);
            // next to the officer on open floor (not inside a window: the culprit would be pushed out into space)
            foreach (Int2 nd in new[] { new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1), new Int2(0, -1) })
            {
                Int2 nc = new Int2(officer.Cell.x + nd.x, officer.Cell.y + nd.y);
                if (sim.Map.IsSolid(nc.x, nc.y) || sim.Map.DoorAt(nc.x, nc.y) != null) continue;
                perp.Position = new Vector2(nc.x + 0.5f, nc.y + 0.5f);
                break;
            }
            perp.Traits.temper = 1f;
            perp.Traits.tag = "rude";
            sim.Alert = AlertLevel.Green;   // the warning comes first at green code only (earlier events may have raised it)
            sim.ReportCrime(perp, CrimeKind.Vandalism, "тест", 1);
            Check(sim.RecordOf(perp).Crimes.Count > 0, "crime recorded with witnesses");
            bool warned = false;
            string trace = "";
            SecurityIncident inc = sim.Incidents.Find(x => x.Perp == perp && !x.Resolved);
            for (int i = 0; i < 3000 && sim.RecordOf(perp).Status != WantedStatus.Incarcerated; i++)
            {
                sim.Tick(0.1f);
                if (sim.Crew.Exists(c => c.Obj.Kind == ObjKind.Warn && c.Obj.Target == perp)) warned = true;
                if (i % 100 == 0 && inc != null)
                    trace += " [" + (i / 10) + "s " + (inc.Officer != null ? inc.Officer.FirstName + ":" + inc.Officer.Obj.Kind + " d=" + (inc.Officer.Position - perp.Position).magnitude.ToString("0") : "-") + (inc.Resolved ? " resolved" : "") + " perp " + perp.Cell.x + "," + perp.Cell.y + " " + sim.AreaName(perp) + (inc.Officer != null ? " off " + inc.Officer.Cell.x + "," + inc.Officer.Cell.y + " stuck " + inc.Officer.Obj.Stuck.ToString("0") : "") + "]";
                if (inc != null && inc.Resolved && sim.RecordOf(perp).Status != WantedStatus.Detained && perp.EscortedBy == null) break;
            }
            SecurityRecord r = sim.RecordOf(perp);
            log.Add("     security: warned=" + warned + " status=" + r.Status + " warrant=" + r.Warrant + " cuffed=" + perp.Cuffed + " warnings=" + r.Warnings + trace);
            Check(warned, "officer warns the culprit first (green code)");
            Check(r.Status == WantedStatus.Incarcerated || r.Status == WantedStatus.Watch, "culprit ends in the brig or under watch (" + r.Status + ")");
        }
        else Check(false, "officer and culprit exist");

        // Closets: open dumps the contents on the tile, close takes everything back.
        Machine closet = sim.MachinesOf("closet").Find(m => m.Contents.Count > 0 && !m.Locked);
        CrewMember tester = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon);
        if (closet != null)
        {
            int inside = closet.Contents.Count;
            sim.ToggleCloset(tester, closet);
            int onTile = sim.ItemsAt(closet.Cell) != null ? sim.ItemsAt(closet.Cell).Count : 0;
            sim.ToggleCloset(tester, closet);
            Check(onTile >= inside && closet.Contents.Count >= inside, "closet opens and closes with its contents (" + inside + " items)");
        }
        else Check(false, "a closet with contents exists");
        Machine secure = sim.MachinesOf("closet").Find(m => m.Locked);
        Check(secure != null && sim.ToggleCloset(tester, secure) != null, "secure closets start locked");

        // Door buttons move their shutters; vending machines have their real stock.
        Machine button = sim.MachinesOf("door_button").Find(m => sim.DoorsWithId(m.Info.id).Exists(x => x.Info.kind == "shutter") && m.Info.access.Length == 0);
        if (button != null)
        {
            DoorState sh = sim.DoorsWithId(button.Info.id).Find(x => x.Info.kind == "shutter");
            bool was = sh.Open;
            string br = sim.PressButton(sim.Player, button);
            Check(br == null && sh.Open != was, "a door button toggles its shutters (" + button.Name + ", " + (br ?? "ok") + ")");
        }
        else Check(false, "a public shutter button exists");
        Machine robodrobe = sim.MachinesOf("vending").Find(m => m.Name == "RoboDrobe");
        Check(robodrobe != null && robodrobe.Stock.Count > 3 && robodrobe.Stock.TrueForAll(v => !v.type.Contains("/food/")), "RoboDrobe sells robotics gear, not food");
        Check(sim.BrigCells.Count >= 2, "brig cells found: " + sim.BrigCells.Count);

        // Power: rooms whose APC hangs in maintenance (areastring) are lit.
        int bar = System.Array.FindIndex(sim.Map.File.areas, a => a.path == "/area/service/bar");
        PowerNet mn = sim.MainNet;
        Machine bapc = sim.ApcOf(bar);
        Check(bar >= 0 && sim.AreaPowered(bar), "the bar has power (APC in maintenance)" + (mn != null ? " main " + mn.Supply.ToString("0") + "/" + mn.Demand.ToString("0") + " gen " + mn.Generation.ToString("0") : "") + (bapc != null ? " apc net " + bapc.Net + " cell " + bapc.Charge.ToString("0") + " ch " + bapc.ChannelPowered[0] + " on " + bapc.On + " broken " + bapc.Broken : " no apc") + " smes " + sim.SmesCharge.ToString("0"));

        // Combat: fists bring a person to crit in roughly a dozen hits; a stun prod drops stamina to crit in three.
        CrewMember boxer = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c != tester);
        // (someone who breathes: NOBREATH species do not suffocate in crit)
        CrewMember dummy = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && c != tester && c != boxer && !sim.IsSecurity(c) && !StationSim.HasTrait(c, "NOBREATH"));
        dummy.Position = boxer.Position + new Vector2(1f, 0f);
        foreach (Vector2 dOff in new[] { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f) })
        {
            // a floor tile beside the boxer, never a wall (which bot is the boxer changes with the station's state)
            Vector2 dp = boxer.Position + dOff;
            if (sim.Map.File.turfKind[sim.Map.Index(Mathf.FloorToInt(dp.x), Mathf.FloorToInt(dp.y))] == StationFile.TurfFloor && !sim.Map.IsSolid(Mathf.FloorToInt(dp.x), Mathf.FloorToInt(dp.y))) { dummy.Position = dp; break; }
        }
        int hits = 0;
        boxer.Zone = "chest";
        while (!dummy.Critical && hits < 40) { sim.Attack(boxer, dummy, null); hits++; }
        Check(dummy.Critical && hits >= 8 && hits <= 22, "punches to critical condition (BM punchdamagelow..high by species): " + hits);
        float oxy = dummy.Oxy;
        for (int i = 0; i < 30; i++) sim.Tick(0.1f);
        Check(dummy.Oxy > oxy, "critical condition suffocates (" + oxy.ToString("0.0") + " -> " + dummy.Oxy.ToString("0.0") + ", crit " + dummy.Critical + " dead " + dummy.Dead + " dmg " + dummy.Damage.ToString("0")
              + " species " + dummy.Profile.species + " nobreath " + StationSim.HasTrait(dummy, "NOBREATH") + " antag " + (dummy.Antag != null ? dummy.Antag.Role : "-") + " torpor " + dummy.Torpor + ")");
        dummy.Brute = dummy.Oxy = 0f;
        ItemDef batonDef = ContentDB.Instance.ItemLike("/obj/item/melee/baton");
        ItemEntity baton = sim.SpawnItem(batonDef, boxer.Position, false);
        int prods = 0;
        while (dummy.StamCrit <= 0f && prods < 10) { sim.Attack(boxer, dummy, baton); prods++; }
        Check(dummy.StamCrit > 0f && prods <= 4 && dummy.Brute < 1f, "stun prod: stamina crit after " + prods + " hits, no brute damage");

        // Feedback: a hit plays sounds and animation cues.
        List<string> sounds = new List<string>();
        sim.SoundAt += (id, at) => sounds.Add(id);
        dummy.StamCrit = 0f; dummy.StaminaLoss = 0f;
        sim.Attack(boxer, dummy, null);
        Check(sounds.Count > 0 && boxer.AttackAnim > 0f, "a punch plays a sound and animates (" + string.Join(",", sounds.ToArray()) + ")");

        // Equipment: everyone is dressed in their job outfit; security carries weapons in slots.
        int dressed = 0, humans = 0;
        foreach (CrewMember c in sim.Crew) if (!c.IsSilicon) { humans++; if (c.Worn.ContainsKey("uniform") && c.Worn.ContainsKey("feet") && c.Worn.ContainsKey("id")) dressed++; }
        Check(dressed == humans, "crew wear uniform, shoes and ID in slots (" + dressed + "/" + humans + ")");
        ItemEntity belt;
        Check(sim.Crew.Exists(c => c.Job != null && c.Job.id == "officer" && c.Worn.TryGetValue("belt", out belt) && belt.Def.kind == "baton"), "officers carry the baton on the belt");
        Sprite[] dressedSprite = CharacterSprites.ForCrew(boxer);
        ItemEntity suit = boxer.Worn["uniform"];
        boxer.Worn.Remove("uniform");
        Sprite[] nakedSprite = CharacterSprites.ForCrew(boxer);
        boxer.Worn["uniform"] = suit;
        Check(dressedSprite != null && nakedSprite != null && dressedSprite[0] != nakedSprite[0], "taking the jumpsuit off changes the sprite");

        // Windows: shutters keep their window solid; punching breaks the pane (shards, air) and maybe the hand.
        int shutWin = 0, shutSolid = 0;
        foreach (DoorState sd in sim.Map.Doors)
        {
            if (!sd.ButtonOnly || !sim.OnStation(sd.Info.x, sd.Info.y)) continue;   // the station's (Lavaland ruins map their own open ones)
            if (!sim.Map.ObjectsAt(sd.Info.x, sd.Info.y).Exists(k => sim.Map.File.objects[k].kind == "window")) continue;
            shutWin++;
            if (sim.Map.IsSolid(sd.Info.x, sd.Info.y) && !sim.Map.Passable(sd.Info.x, sd.Info.y, null)) shutSolid++;
        }
        Check(shutWin > 0 && shutSolid == shutWin, "windows under shutters stay solid (" + shutSolid + "/" + shutWin + ")");
        int win = -1;
        for (int k = 0; k < sim.Map.File.objects.Length && win < 0; k++)
        {
            StationObject o = sim.Map.File.objects[k];
            if (o.kind == "window" && o.type.Contains("fulltile") && !o.type.Contains("reinforced") && sim.Map.DoorAt(o.x, o.y) == null) win = k;
        }
        if (win >= 0)
        {
            StationObject wo = sim.Map.File.objects[win];
            boxer.Position = new Vector2(wo.x + 0.5f, wo.y - 0.5f);
            boxer.BrokenArm[0] = boxer.BrokenArm[1] = false;
            int shards = sim.Items.FindAll(i => i.Def.type == "/obj/item/shard").Count;
            int punches = 0;
            while (!sim.Map.Removed[win] && punches < 60) { boxer.ActiveHand = boxer.BrokenArm[0] ? 1 : 0; boxer.BrokenArm[1] = false; sim.HitObject(boxer, win, null); punches++; }
            Check(sim.Map.Removed[win] && sim.Items.FindAll(i => i.Def.type == "/obj/item/shard").Count > shards, "fists break a window into shards (" + punches + " punches)");
            int windowCell = sim.Map.Index(wo.x, wo.y);
            Inflatable airbag = sim.InflatableAt(new Int2(wo.x, wo.y));
            bool airbagSealed = airbag == null || sim.AirbagsUsed.Contains(windowCell) && sim.Atmos.IsBlocked(windowCell);
            if (airbag != null) sim.Deflate(airbag, false);
            bool anotherPane = sim.Map.ObjectsAt(wo.x, wo.y).Exists(k => !sim.Map.Removed[k]
                && (sim.Map.File.objects[k].kind == "window" && sim.Map.File.objects[k].dense
                    || sim.Map.File.objects[k].kind == "fan" || sim.Map.File.objects[k].kind == "flaps"));
            Check(airbagSealed && (anotherPane || !sim.Atmos.IsBlocked(windowCell)),
                "a broken pane releases air unless another pane or its WhiteMoon airbag seals the tile");
            boxer.BrokenArm[0] = true;
            ItemEntity setter = sim.SpawnItem(ContentDB.Instance.Item("/obj/item/bonesetter"), boxer.Position, false);
            sim.Give(dummy, setter);
            Check(sim.SetBones(dummy, boxer) == null && !boxer.HasFracture, "a bonesetter sets a broken arm");
        }
        else Check(false, "a plain window exists");

        // Power network: APCs hang on cables; cutting the cable under one drains its cell and sheds its channels.
        PowerNet mainNet = sim.MainNet;
        int onMain = sim.MachinesOf("apc").FindAll(a => mainNet != null && a.Net == mainNet.Id).Count;
        Check(sim.Nets.Count > 10 && onMain > 100, "power nets built from cables: " + sim.Nets.Count + " nets, " + onMain + " APCs on the main net");
        Check(sim.MachinesOf("smes").FindAll(s => s.NetIn >= 0).Count >= 10, "SMES units have input terminals");
        Machine barApc = sim.ApcOf(bar);
        if (barApc != null && barApc.Net >= 0)
        {
            Int2 under = barApc.Cell;
            List<Cable> knots = new List<Cable>(sim.CablesAt(under));
            CrewMember sparky = sim.Crew.Find(c => !c.IsSilicon && c.Job != null && c.Job.id == "engineer");
            sparky.Position = barApc.Center;
            for (int h = 0; h < sparky.Hands.Length; h++) if (sparky.Hands[h] != null) sim.Destroy(sparky.Hands[h]);
            ItemDef cutters = ContentDB.Instance.ItemLike("/obj/item/wirecutters");
            sim.Give(sparky, sim.SpawnItem(cutters, sparky.Position, false));
            sim.CrewAiDisabled = true;   // nobody fixes the cable while its effect is measured
            foreach (Cable k in knots) sim.CutCable(sparky, k);
            barApc.Charge = barApc.Capacity * 0.2f;
            for (int i = 0; i < 40; i++) sim.Tick(0.5f);
            sim.CrewAiDisabled = false;
            bool dark = !barApc.ChannelPowered[0] || barApc.Charge < barApc.Capacity * 0.2f;
            Check(barApc.Net < 0 && dark, "cutting the cable under the bar APC cuts it off (net " + barApc.Net + ", cell " + Mathf.RoundToInt(barApc.Charge / barApc.Capacity * 100f) + "%, equipment " + barApc.ChannelPowered[0] + ")");
            Check(sim.Tasks.Exists(t => !t.Done && t.Kind == TaskKind.RepairCable), "a cut cable becomes an engineering task");
            foreach (Cable k in new List<Cable>(sim.CutCables)) sim.RestoreCable(k);
            for (int i = 0; i < 4; i++) sim.Tick(0.5f);
            Check(barApc.Net >= 0 && barApc.Supplied > 0.5f, "restoring the cable reconnects the APC");
        }
        else Check(false, "the bar APC is on a cable");
        Machine grav = sim.MachinesOf("gravity").Count > 0 ? sim.MachinesOf("gravity")[0] : null;
        if (grav != null)
        {
            grav.Broken = true;
            for (int i = 0; i < 3; i++) sim.Tick(0.5f);
            bool lost = !sim.Gravity;
            grav.Broken = false;
            for (int i = 0; i < 3; i++) sim.Tick(0.5f);
            Check(lost && sim.Gravity, "a broken gravity generator drops gravity, a fixed one restores it");
        }

        // Directional windows block the step across their edge (also for paths).
        int edgeTiles = 0, edgeOk = 0;
        for (int y = 0; y < sim.Map.Height && edgeTiles < 40; y++)
            for (int x = 0; x < sim.Map.Width && edgeTiles < 40; x++)
            {
                byte e = sim.Map.EdgesAt(x, y);
                if (e == 0) continue;
                edgeTiles++;
                int nx = x + ((e & 4) != 0 ? 1 : (e & 8) != 0 ? -1 : 0), ny = y + ((e & 1) != 0 ? 1 : (e & 2) != 0 ? -1 : 0);
                if (sim.Map.EdgeBlocked(x, y, nx, ny) && sim.Map.EdgeBlocked(nx, ny, x, y)) edgeOk++;
            }
        Check(edgeTiles > 0 && edgeOk == edgeTiles, "directional windows block their edge (" + edgeOk + "/" + edgeTiles + ")");

        // Access lives on the ID card: without it the doors stay shut.
        CrewMember cardless = sim.Crew.Find(c => !c.IsSilicon && c.Job != null && c.Job.id == "engineer");
        if (cardless != null)
        {
            bool hadAccess = cardless.Access.Has(10);
            ItemEntity card = cardless.Worn["id"];
            cardless.Worn.Remove("id");
            bool after = cardless.Access.Has(10);
            cardless.Worn["id"] = card;
            Check(hadAccess && !after, "access comes from the ID card (engineer without card: no engineering access)");
        }

        // Cuffed people cannot fight; bleeding drips; healing does not raise the dead; a defibrillator does.
        CrewMember cuffed = boxer;
        cuffed.Cuffed = true;
        float dmgBefore = dummy.Damage;
        sim.Attack(cuffed, dummy, null);
        Check(Mathf.Approximately(dummy.Damage, dmgBefore), "cuffed people cannot attack");
        cuffed.Cuffed = false;
        foreach (int hole in sim.Breaches.ToArray()) sim.SealBreach(sim.Map.FromIndex(hole));
        float drips0 = sim.Elapsed;   // the station keeps 500 stains at most: count the new ones, not the total
        sim.Wound(dummy, "chest", 1.5f);
        float blood0 = dummy.BloodVolume;
        Tick(sim, 6f);
        Check(sim.Messes.Exists(m => m.Born >= drips0 && m.Sprite.StartsWith("fx_bm_")) && dummy.BloodVolume < blood0, "bleeding drips and loses blood (" + blood0.ToString("0") + " -> " + dummy.BloodVolume.ToString("0") + ")");
        dummy.Bleed[1] = 0f;
        sim.Die(dummy);
        dummy.Brute = 120f;
        sim.UseMedical(boxer, dummy, sim.SpawnItem(ContentDB.Instance.ItemLike("/obj/item/stack/medical/bruise_pack"), boxer.Position, false));
        Check(dummy.Dead, "medicine alone does not raise the dead");
        dummy.Brute = 20f; dummy.Oxy = 0f; dummy.BloodVolume = 560f;
        ItemDef defibDef = ContentDB.Instance.ItemLike("/obj/item/defibrillator");
        if (defibDef != null) sim.Give(boxer, sim.SpawnItem(defibDef, boxer.Position, false));
        string defib = sim.Defibrillate(boxer, dummy);
        Check(defibDef != null && defib == null && !dummy.Dead, "a defibrillator revives a fresh repaired body (" + (defib ?? "ok") + ")");

        // A disabler bolt flies and drops stamina at range.
        CrewMember shooter = sim.Crew.Find(c => !c.IsSilicon && c.Job != null && c.Job.id == "officer");
        if (shooter != null)
        {
            ItemEntity gun;
            shooter.Worn.TryGetValue("suit_storage", out gun);
            dummy.StaminaLoss = 0f; dummy.StamCrit = 0f; dummy.Knockdown = 0f; dummy.Resting = false;
            sim.Unbuckle(dummy, null);
            if (dummy.CarriedBy != null) sim.PutDown(dummy.CarriedBy);
            if (dummy.InMachine != null) sim.EjectOccupant(dummy.InMachine, false);
            dummy.Obj = new Objective();
            dummy.Position = new Vector2(30.5f, 30.5f);
            Vector2 spot = Vector2.zero;
            foreach (Int2 h in sim.Map.Hallway)
                if (sim.Map.Passable(h.x + 1, h.y, null) && sim.Map.Passable(h.x + 2, h.y, null) && sim.Map.Passable(h.x + 3, h.y, null) && sim.Map.DoorAt(h.x + 1, h.y) == null && sim.Map.DoorAt(h.x + 2, h.y) == null) { spot = new Vector2(h.x + 0.5f, h.y + 0.5f); break; }
            shooter.Position = spot;
            dummy.Position = spot + new Vector2(3f, 0f);
            string fr = null;
            int shots = 0;
            while (dummy.StaminaLoss <= 0f && shots < 10)
            {
                shooter.Recoil = 0f;
                shooter.Velocity = Vector2.zero;
                shooter.Position = spot;
                dummy.Position = spot + new Vector2(3f, 0f);
                fr = sim.Fire(shooter, gun, dummy.Position + new Vector2(0f, 0.2f));
                shots++;
                for (int i = 0; i < 6; i++) sim.Tick(0.05f);
            }
            Check(gun != null && fr == null && dummy.StaminaLoss > 0f, "a disabler shot travels and hits (" + shots + " shots, stamina " + dummy.StaminaLoss.ToString("0") + ", spot " + spot + ", dead " + dummy.Dead + ", lying " + dummy.Lying + ", dmg " + dummy.Damage.ToString("0") + ", charge " + (gun != null ? gun.Charge.ToString("0") : "-") + ", last " + sim.LastShot + ", dummy at " + dummy.Position + ")");
        }

        // Comms: the captain calls the shuttle, it can be recalled.
        CrewMember capt = sim.Crew.Find(c => c.Job != null && c.Job.id == "captain") ?? sim.Player;
        bool wasCmd = capt.Access.Has(19);
        Check(!wasCmd || (sim.CallShuttle(capt, "тест") == null && sim.Shuttle == ShuttleState.Called && sim.RecallShuttle(capt) == null), "comms console calls and recalls the shuttle");

        // Atmos: breach vents a room, sealing lets vents refill it
        Int2 cell = sim.Map.Hallway[sim.Map.Hallway.Count / 2];
        Int2 probe = new Int2(cell.x + 1, cell.y);
        int pi = sim.Map.Index(probe.x, probe.y);
        float p0 = sim.Atmos.Pressure(pi);
        sim.Breach(cell, "тест");
        Tick(sim, 4f);
        float p1 = sim.Atmos.Pressure(pi);
        Check(p1 < p0 - 20f, "breach vents air: " + p0.ToString("0") + " -> " + p1.ToString("0") + " kPa");
        Check(sim.Tasks.Exists(t => !t.Done && t.Kind == TaskKind.SealBreach), "breach creates an engineering task");
        sim.SealBreach(cell);
        Tick(sim, 40f);
        Check(sim.Atmos.Pressure(pi) > 60f, "vents refill after sealing: " + sim.Atmos.Pressure(pi).ToString("0") + " kPa");

        // Atmospherics: pipe nets carry the air; scrubbers take CO2 into the waste loop; a wrench takes a pipe off.
        int ventsOn = sim.MachinesOf("vent").FindAll(v => v.PipeA >= 0).Count, scrubOn = sim.MachinesOf("scrubber").FindAll(s => s.PipeA >= 0).Count;
        Check(sim.Pipes.Count > 5000 && ventsOn > 250 && scrubOn > 250, "pipe nets: " + sim.Pipes.Count + " pipes, " + sim.PipeNets.Count + " nets, vents connected " + ventsOn + ", scrubbers " + scrubOn);
        GasMix distroNet = sim.DistroNet;
        Check(distroNet != null && distroNet.Pressure > 100f, "the distribution loop holds air (" + (distroNet != null ? distroNet.Describe() : "-") + ")");
        Machine scrub = sim.MachinesOf("scrubber").Find(s => s.PipeA >= 0 && sim.EnvPowered(s.Area) && !sim.Atmos.IsBlocked(sim.Map.Index(s.X, s.Y)));
        if (scrub != null)
        {
            int si = sim.Map.Index(scrub.X, scrub.Y);
            sim.Atmos.AddGas(si, 0f, 0f, 30f, 0f, AtmosGrid.T20C);
            GasMix waste = sim.PipeNet(scrub.PipeA);
            float co2Before = waste.CO2;
            Tick(sim, 3f);
            Check(waste.CO2 > co2Before, "a scrubber pulls CO2 into the waste loop (" + co2Before.ToString("0.0") + " -> " + waste.CO2.ToString("0.0") + " mol)");
        }
        else Check(false, "a working scrubber exists");
        PipeSeg distroPipe = sim.Pipes.Find(pp => pp.Color == "supply" && distroNet != null && sim.PipeNet(pp.Net) == distroNet);
        CrewMember fitter = sim.Crew.Find(c => !c.IsSilicon && c.Job != null && c.Job.id == "atmos") ?? sim.Crew.Find(c => !c.IsSilicon && c.Job != null && c.Job.id == "engineer");
        if (distroPipe != null && fitter != null)
        {
            fitter.Position = new Vector2(distroPipe.X + 0.5f, distroPipe.Y + 0.5f);
            sim.Give(fitter, sim.SpawnItem(ContentDB.Instance.ItemLike("/obj/item/wrench"), fitter.Position, false));
            int pipesBefore = sim.Pipes.Count;
            string un = sim.UnwrenchPipe(fitter, distroPipe);
            Tick(sim, 0.5f);
            Check(un == null && sim.Pipes.Count == pipesBefore - 1 && sim.Tasks.Exists(t => !t.Done && t.Kind == TaskKind.RepairPipe), "a wrench takes a pipe off and engineers get a task");
            sim.RestorePipe(distroPipe);
            Tick(sim, 0.5f);
            Check(sim.Pipes.Count == pipesBefore, "the pipe goes back");
        }

        // Engineering: a broken APC is fixed by bots
        Machine apc = sim.MachinesOf("apc").Find(a => sim.Map.File.areas[a.Area].department == "hallway");
        apc.Broken = true;
        sim.UpdateAreaPower();
        StationTask task = sim.CreateTask(TaskKind.FixPower, "engineering", apc.Cell, null, "тест APC", 3);
        Check(!sim.AreaPowered(apc.Area), "broken APC cuts area power");
        Tick(sim, 150f);
        Check(task.Done && !apc.Broken && sim.AreaPowered(apc.Area), "engineer bot repairs the APC (assignee " + (task.Assignee != null ? task.Assignee.Name : "-") + ")");
        int done = sim.Tasks.FindAll(t => t.Done).Count;
        log.Add("     tasks done " + done + "/" + sim.Tasks.Count + ", engine " + sim.EmittersOn + ", smes " + sim.SmesCharge.ToString("0") + ", radio " + sim.Radio.Log.Count);
        Check(sim.EmittersOn, "engineers started the engine");
    }

    /// <summary>Composes a few crew sprites, checks legs and uniforms are there and writes Build/characters_test.png.</summary>
    static void CheckCharacterSprites(CrewCatalog cat)
    {
        System.Random rng = new System.Random(7);
        string[] jobs = { "assistant", "scientist", "engineer", "officer", "doctor", "captain" };
        Texture2D sheet = null;
        int legs = 0;
        for (int j = 0; j < jobs.Length; j++)
            for (int u = 0; u < 2; u++)
            {
                CharacterProfile p = CharacterProfile.Random(rng, cat);
                p.jobId = jobs[j];
                Sprite[] s = CharacterSprites.Get(p, cat.Job(jobs[j]), u == 0);
                Texture2D tex = s[0].texture;
                Color32[] px = tex.GetPixels32();
                int tw = tex.width, th = tex.height, k = th / 32;   // detailed sprites are upscaled k times
                if (sheet == null) { sheet = new Texture2D(tw, th * jobs.Length * 2, TextureFormat.RGBA32, false); sheet.SetPixels32(new Color32[sheet.width * sheet.height]); }
                sheet.SetPixels32(0, (j * 2 + u) * th, tw, th, px);
                // legs: something opaque in the bottom rows of the front frame
                bool hasLegs = false;
                for (int y = 0; y < 6 * k && !hasLegs; y++) for (int x = 8 * k; x < 24 * k; x++) if (px[y * tw + x].a > 0) { hasLegs = true; break; }
                if (hasLegs) legs++;
            }
        sheet.Apply();
        System.IO.Directory.CreateDirectory("Build");
        System.IO.File.WriteAllBytes("Build/characters_test.png", sheet.EncodeToPNG());
        Check(legs == jobs.Length * 2, "character sprites have legs (" + legs + "/" + jobs.Length * 2 + ")");
    }
}
