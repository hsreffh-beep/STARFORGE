using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Scripted smoke test for built players:
    ///   STARFORGE.exe -sfstation -sfshotdir C:\shots [-sfjob scientist] [-sfquit]
    /// Walks through menus and station systems (R&D, protolathe, cyborg assembly, security, atmos, wheel, admin, blackout),
    /// takes a screenshot per step and logs what the simulation did. Inactive in normal play.
    /// </summary>
    public class StationDemo : MonoBehaviour
    {
        public static bool Active;
        StationGame game;
        string dir;
        bool quit;
        string job = "scientist";

        public static void AttachIfRequested(StationGame game)
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-sfstation") < 0) return;
            Active = true;
            StationDemo d = game.gameObject.AddComponent<StationDemo>();
            d.game = game;
            int i = Array.IndexOf(args, "-sfshotdir");
            d.dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Application.persistentDataPath;
            i = Array.IndexOf(args, "-sfjob");
            if (i >= 0 && i + 1 < args.Length) d.job = args[i + 1];
            d.quit = Array.IndexOf(args, "-sfquit") >= 0;
            d.StartCoroutine(d.Run());
        }

        void Log(string s) { Debug.Log("STARFORGE DEMO: " + s); }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            Application.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return new WaitForSeconds(0.6f);
        }

        IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        void Near(Machine m)
        {
            StationSim sim = game.Sim;
            for (int d = 0; d < 4; d++)
            {
                Int2 p = new Int2(m.X + Dirs.Vec(d).x, m.Y + Dirs.Vec(d).y);
                if (!sim.Map.IsSolid(p.x, p.y)) { sim.Player.Position = new Vector2(p.x + 0.5f, p.y + 0.5f); return; }
            }
            sim.Player.Position = m.Center;
        }

        IEnumerator Run()
        {
            yield return Wait(2.5f);
            yield return Shot("01_menu");
            // The holographic menu: panels, settings tabs, the docking screen.
            int[] menuPanels = { 0, 2, 3, 4, 5, 6 };
            foreach (int mp in menuPanels) { game.UI.DemoOpenPanel(mp); yield return Wait(1.2f); yield return Shot("00_menu_panel" + mp); }
            game.UI.DemoOpenPanel(-1);
            int lq = game.Settings.LightQuality;
            game.Settings.LightQuality = 3;
            game.Phase = GamePhase.Settings;
            for (int ti = 0; ti < 6; ti++) { game.UI.DemoSettingsTab(ti); yield return Wait(0.9f); yield return Shot("00_settings_tab" + ti); }
            game.Settings.LightQuality = 1;
            game.UI.DemoSettingsTab(0);
            yield return Wait(0.6f);
            yield return Shot("00_settings_light1");
            game.Settings.LightQuality = lq;
            game.Phase = GamePhase.Loading;
            game.UI.DemoLoading();
            yield return Wait(0.5f);
            yield return Shot("00_loading");
            game.Phase = GamePhase.MainMenu;
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfmenuonly") >= 0) { Application.Quit(); yield break; }
            game.Phase = GamePhase.Creator;
            yield return Wait(0.8f);
            yield return Shot("02_creator");
            game.SelectedJob = game.Catalog.Job(job);
            game.Profile.jobId = job;
            game.Phase = GamePhase.Jobs;
            yield return Wait(0.8f);
            yield return Shot("03_jobs");
            game.StartShift();
            StationSim sim = game.Sim;
            if (sim == null || sim.Player == null) { Log("shift failed: " + game.LoadError); yield break; }
            Log("shift started: crew=" + sim.Crew.Count + " items=" + sim.Items.Count + " machines=" + sim.Machines.Count + " lights=" + sim.Lights.Count);
            yield return Wait(3f);
            yield return Shot("04_station");

            // Walk like a player would (no teleport) and check that the camera keeps up.
            Vector2[] dirs = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };
            for (int wk = 0; wk < 4; wk++)
                for (float t = 0f; t < 1.5f; t += Time.deltaTime)
                {
                    sim.MovePlayer(dirs[wk], Mathf.Min(Time.deltaTime, 0.1f), null);
                    yield return null;
                }
            yield return Wait(1f);
            Vector3 camPos = game.CameraRig.Position;
            Log("camera follow: player=" + sim.Player.Position + " camera=" + camPos + " gap=" + ((Vector2)camPos - sim.Player.Position).magnitude.ToString("0.00")
                + " target=" + (game.CameraRig.Target == sim.Player) + " cams=" + Camera.allCamerasCount + " main=" + (Camera.main == game.CameraRig.Cam));

            // R&D
            Machine rnd = sim.MachinesOf("rnd_console").Count > 0 ? sim.MachinesOf("rnd_console")[0] : null;
            if (rnd != null)
            {
                sim.ResearchPoints += 30000f;
                Near(rnd);
                yield return Wait(0.5f);
                game.UI.OpenMachine(rnd);
                yield return Wait(0.5f);
                yield return Shot("05_rnd");
                int before = sim.Researched.Count;
                TechNode pick = null;
                foreach (TechNode n in ContentDB.Instance.Nodes) if (sim.CanResearch(n) && (pick == null || n.cost < pick.cost)) pick = n;
                bool ok = pick != null && sim.Research(pick, sim.Player);
                Log("research '" + (pick != null ? pick.name : "-") + "': " + ok + " nodes " + before + "->" + sim.Researched.Count + " designs=" + sim.KnownDesigns.Count);
            }

            // Protolathe
            Machine lathe = null;
            foreach (Machine m in sim.MachinesOf("protolathe")) if (lathe == null || m.Dept == "science") lathe = m;
            if (lathe != null)
            {
                lathe.Broken = false;
                Near(lathe);
                yield return Wait(0.4f);
                game.UI.OpenMachine(lathe);
                List<DesignDef> designs = sim.DesignsFor(lathe);
                DesignDef d = designs.Find(x => sim.CanAfford(x));
                string err = d != null ? sim.Fabricate(lathe, d, sim.Player) : "no designs";
                yield return Wait(0.6f);
                yield return Shot("06_protolathe");
                Log("protolathe designs=" + designs.Count + " print '" + (d != null ? d.name : "-") + "' error=" + (err ?? "none"));
                int items = sim.Items.Count;
                yield return Wait(d != null ? Mathf.Min(25f, (d.time > 0 ? d.time : d.TotalMaterial / 4000f) + 2f) : 0.5f);
                Log("protolathe queue=" + lathe.Queue.Count + " items " + items + "->" + sim.Items.Count);
            }

            // Robotics: cyborg assembly at the exofab
            Machine fab = sim.MachinesOf("mechfab").Count > 0 ? sim.MachinesOf("mechfab")[0] : null;
            if (fab != null)
            {
                fab.Broken = false;
                Near(fab);
                foreach (string part in StationSim.Assemblies[0].Parts) sim.SpawnItem(part, fab.Center + new Vector2(0.5f, -0.6f));
                game.UI.OpenMachine(fab);
                yield return Wait(0.4f);
                Click("Сборка");
                yield return Wait(0.4f);
                yield return Shot("07_assembly");
                int borgs = sim.Crew.FindAll(c => c.IsSilicon).Count;
                string err = sim.Assemble(StationSim.Assemblies[0], fab, sim.Player);
                Log("cyborg assembly error=" + (err ?? "none") + " borgs " + borgs + "->" + sim.Crew.FindAll(c => c.IsSilicon).Count);
            }
            game.UI.CloseMachine();

            // Security: a bot vandalises in front of an officer
            CrewMember officer = sim.Crew.Find(c => !c.IsPlayer && c.Department == "security" && c.Job != null && c.Job.id == "officer" && c.CanAct)
                                 ?? sim.Crew.Find(c => !c.IsPlayer && sim.IsSecurity(c) && c.CanAct);
            CrewMember perp = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !sim.IsSecurity(c) && c.CanAct && c.Job != null && !c.Job.head);
            if (officer != null && perp != null)
            {
                perp.Position = FreeSpotNear(officer.Cell, perp);
                perp.Traits.temper = 0.95f;
                perp.Traits.tag = "rude";
                sim.ReportCrime(perp, CrimeKind.Vandalism, "разбил стекло в " + sim.AreaName(perp), 1);
                sim.Player.Position = FreeSpotNear(officer.Cell, sim.Player);
                game.TimeScale = 1f;
                bool shot = false;
                for (int t = 0; t < 90; t++)
                {
                    yield return Wait(0.5f);
                    CrewMember handler = sim.Crew.Find(c => c.Obj.Target == perp && c.Obj.Incident != null);
                    if (handler != null) officer = handler;
                    if (!shot && officer.Obj.Kind == ObjKind.Warn) { yield return Shot("08_security_warn"); shot = true; }
                    if (perp.Cuffed && perp.EscortedBy != null) break;
                    if (sim.RecordOf(perp).Status == WantedStatus.Incarcerated) break;
                    sim.Player.Position = FreeSpotNear(officer.Cell, sim.Player);
                }
                yield return Shot("09_security_arrest");
                SecurityRecord rec = sim.RecordOf(perp);
                Log("security: officer=" + officer.Name + " obj=" + officer.Obj.Kind + " perp=" + perp.Name + " status=" + rec.Status + " warrant=" + rec.Warrant + " cuffed=" + perp.Cuffed + " crimes=" + rec.Crimes.Count);
                for (int t = 0; t < 60 && rec.Status != WantedStatus.Incarcerated; t++) yield return Wait(0.5f);
                Log("security final: status=" + rec.Status + " brig=" + perp.BrigTimer.ToString("0"));
            }
            else Log("security: no officer or perp");

            // Atmos: breach near the player
            Int2 pc = sim.Player.Cell;
            Int2 hole = new Int2(pc.x + 3, pc.y);
            sim.Breach(hole, "тест");
            int pi = sim.Map.Index(pc.x, pc.y);
            float p0 = sim.Atmos.Pressure(pi);
            yield return Wait(4f);
            yield return Shot("10_breach");
            Log("breach: pressure at player " + p0.ToString("0") + " -> " + sim.Atmos.Pressure(pi).ToString("0") + " kPa, active tiles=" + sim.Atmos.ActiveCount + ", tasks=" + sim.Tasks.FindAll(x => !x.Done && x.Kind == TaskKind.SealBreach).Count);
            sim.SealBreach(hole);

            // Interaction wheel on the nearest bot
            CrewMember near = sim.Nearest(sim.Player, 30f, false);
            if (near != null)
            {
                near.Position = sim.Player.Position + new Vector2(1f, 0f);
                yield return Wait(0.3f);
                game.UI.OpenWheelAt(near, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
                yield return Wait(0.4f);
                yield return Shot("11_wheel");
                game.UI.CloseWheel();

                // A fist fight up close: swings, flinches, the fall into crit and the darker body.
                CrewMember victim = sim.Nearest(near, 40f, false);
                if (victim != null && victim != sim.Player)
                {
                    victim.Position = near.Position + new Vector2(1f, 0f);
                    sim.Player.Position = near.Position + new Vector2(0.5f, -1.6f);
                    int oldScale = game.CameraRig.PixelScale;
                    game.CameraRig.PixelScale = Mathf.Min(5, oldScale + 1);
                    near.Zone = "chest";
                    for (int h = 0; h < 6; h++) { sim.Attack(near, victim, null); yield return Wait(0.35f); }
                    sim.Attack(near, victim, null);
                    yield return Wait(0.08f);
                    yield return Shot("15_fight_hit");
                    int guard = 0;
                    while (!victim.Critical && guard++ < 30) { sim.Attack(near, victim, null); yield return Wait(0.3f); }
                    yield return Wait(1.2f);
                    yield return Shot("16_fight_crit");
                    Log("fight: victim critical=" + victim.Critical + " damage=" + victim.Damage.ToString("0") + " fractured=" + victim.Fractured);
                    victim.Heal(200f);
                    game.CameraRig.PixelScale = oldScale;
                }
            }

            // Right click on a window tile: everything on it and what can be done.
            int winObj = -1;
            for (int k2 = 0; k2 < sim.Map.File.objects.Length && winObj < 0; k2++)
            {
                StationObject o = sim.Map.File.objects[k2];
                if (o.kind != "window" || sim.Map.DoorAt(o.x, o.y) == null) continue;
                if (sim.Map.Passable(o.x, o.y - 1, sim.Player.Access) && sim.SafeAir(new Int2(o.x, o.y - 1))) winObj = k2;
            }
            if (winObj >= 0)
            {
                StationObject wo = sim.Map.File.objects[winObj];
                sim.Player.Position = new Vector2(wo.x + 0.5f, wo.y - 0.5f);
                yield return Wait(0.8f);
                game.UI.OpenTileMenu(new Int2(wo.x, wo.y), null);
                yield return Wait(0.3f);
                yield return Shot("17_tile_menu");
                game.UI.CloseTileMenu();
                sim.KnockOn(sim.Player, new Vector2(wo.x + 0.5f, wo.y + 0.5f), true, "окно");
                game.UI.ExamineToChat(sim.DescribeObject(winObj));
            }

            // Communications console.
            Machine comms = sim.MachinesOf("comms").Count > 0 ? sim.MachinesOf("comms")[0] : null;
            if (comms != null)
            {
                sim.Player.Position = FreeSpotNear(comms.Cell, sim.Player);
                yield return Wait(0.8f);
                sim.CallShuttle(sim.Player, "демонстрация");
                sim.MessageCentcom(sim.Player, "Проверка связи.");
                game.UI.OpenMachine(comms);
                yield return Wait(0.5f);
                yield return Shot("18_comms");
                game.UI.CloseMachine();
                sim.RecallShuttle(sim.Player);
            }

            // Engineering view: a T-ray scanner shows the cables under the floor; then an APC up close.
            Machine apcShot = sim.MachinesOf("apc").Find(ap => ap.Net >= 0 && sim.Map.File.areas[ap.Area].department == "engineering") ?? sim.MachinesOf("apc")[0];
            sim.Player.Position = FreeSpotNear(apcShot.Cell, sim.Player);
            ItemDef scanner = ContentDB.Instance.ItemLike("/obj/item/t_scanner");
            if (scanner != null)
            {
                ItemEntity ts = sim.SpawnItem(scanner, sim.Player.Position, false);
                if (sim.Player.HeldItem != null) sim.StoreInBackpack(sim.Player);
                sim.PickUpActive(sim.Player, ts);
            }
            yield return Wait(1.5f);
            yield return Shot("20_cables");
            game.UI.OpenMachine(apcShot);
            yield return Wait(0.5f);
            yield return Shot("21_apc");
            game.UI.CloseMachine();
            Machine pm = sim.MachinesOf("power_monitor").Count > 0 ? sim.MachinesOf("power_monitor")[0] : null;
            if (pm != null)
            {
                sim.Player.Position = FreeSpotNear(pm.Cell, sim.Player);
                yield return Wait(0.6f);
                game.UI.OpenMachine(pm);
                yield return Wait(0.5f);
                yield return Shot("22_power_monitor");
                game.UI.CloseMachine();
            }
            // ThunderHome: the admin test room, with a plasma fire, smoke of gas and a flashlight.
            StationRect th = sim.Map.File.thunderhome;
            if (th != null && th.w > 0)
            {
                game.UI.TeleportToThunderHome();
                ItemDef torch = ContentDB.Instance.ItemLike("/obj/item/flashlight");
                if (torch != null) { ItemEntity fl = sim.SpawnItem(torch, sim.Player.Position, false); if (sim.Player.HeldItem != null) sim.StoreInBackpack(sim.Player); sim.PickUpActive(sim.Player, fl); fl.On = true; }
                int fi = sim.Map.Index(th.x + 18, th.y + 13);
                sim.Atmos.AddGas(fi, 40f, 0f, 0f, 40f, 300f);
                sim.Atmos.Ignite(fi, 900f);
                int pi2 = sim.Map.Index(th.x + 8, th.y + 4);
                sim.Atmos.AddGas(pi2, 0f, 0f, 0f, 30f, 293f);
                yield return Wait(2.5f);
                yield return Shot("26_thunderhome_fire");
                for (int y = th.y + 1; y < th.y + th.h - 1; y++)
                    for (int x = th.x + 1; x < th.x + th.w - 1; x++) { int i = sim.Map.Index(x, y); sim.Atmos.Plasma[i] = 0f; sim.Atmos.Fire[i] = 0f; sim.Atmos.Temp[i] = AtmosGrid.T20C; }
            }

            // Atmospherics: the pumps and pipes of the air chain, then the atmos console.
            Machine airPump = sim.MachinesOf("pump").Find(pp => pp.Name == "Air to Distro");
            if (airPump != null)
            {
                sim.Player.Position = FreeSpotNear(airPump.Cell, sim.Player);
                yield return Wait(1.5f);
                yield return Shot("23_pipes");
                game.UI.OpenMachine(airPump);
                yield return Wait(0.5f);
                yield return Shot("24_pump");
                game.UI.CloseMachine();
            }
            Machine ac = sim.MachinesOf("atmos_console").Count > 0 ? sim.MachinesOf("atmos_console")[0] : null;
            if (ac != null)
            {
                sim.Player.Position = FreeSpotNear(ac.Cell, sim.Player);
                yield return Wait(0.6f);
                game.UI.OpenMachine(ac);
                yield return Wait(0.5f);
                yield return Shot("25_atmos_console");
                game.UI.CloseMachine();
            }
            Log("atmos: distro " + (sim.DistroNet != null ? sim.DistroNet.Describe() : "-") + " waste " + (sim.WasteNet != null ? sim.WasteNet.Describe() : "-"));
            Log("power: main " + (sim.MainNet != null ? sim.MainNet.Supply.ToString("0") + "/" + sim.MainNet.Demand.ToString("0") : "-") + " nets " + sim.Nets.Count + " cables " + sim.Cables.Count + " gravity " + sim.Gravity);

            // Critical condition from the player's eyes: the white-out grows toward death.
            sim.Player.Brute = 150f;
            yield return Wait(4f);
            yield return Shot("19_crit_white");
            sim.Player.Heal(200f);
            yield return Wait(0.5f);

            // Admin / MC
            game.UI.ToggleAdmin();
            game.UI.AdminTab(5);
            yield return Wait(0.6f);
            yield return Shot("12_admin_mc");
            game.UI.ToggleAdmin();

            // Blackout in the player's area
            int area = sim.Map.File.area[sim.Map.Index(sim.Player.Cell.x, sim.Player.Cell.y)];
            foreach (Machine apc in sim.MachinesOf("apc")) if (apc.Area == area) apc.Broken = true;
            sim.UpdateAreaPower();
            yield return Wait(1.5f);
            yield return Shot("13_blackout");

            // Let the station live for a while and summarise
            game.TimeScale = 3f;
            yield return Wait(30f);
            int done = 0, open = 0;
            foreach (StationTask t in sim.Tasks) if (t.Done) done++; else open++;
            Dictionary<CrewActivity, int> acts = new Dictionary<CrewActivity, int>();
            foreach (CrewMember c in sim.Crew) { int n; acts.TryGetValue(c.Activity, out n); acts[c.Activity] = n + 1; }
            string a = "";
            foreach (KeyValuePair<CrewActivity, int> kv in acts) a += kv.Key + "=" + kv.Value + " ";
            Log("summary: elapsed=" + sim.Elapsed.ToString("0") + " tasks done=" + done + " open=" + open + " incidents=" + sim.Incidents.Count + " radio=" + sim.Radio.Log.Count + " borgs=" + sim.Crew.FindAll(c => c.IsSilicon).Count + " engine=" + sim.EmittersOn + " smes=" + sim.SmesCharge.ToString("0") + " activities: " + a);
            foreach (KeyValuePair<string, float> kv in sim.Timings) Log("MC " + kv.Key + " " + kv.Value.ToString("0.00") + " ms");
            int k = 0;
            foreach (ChatMessage m in sim.Radio.Log) if (k++ < 60) Log("CHAT [" + (m.Channel ?? "рядом") + "] " + m.Speaker + ": " + m.Text);
            game.TimeScale = 1f;
            yield return Shot("14_after");
            if (quit) Application.Quit();
        }

        /// <summary>A walkable, breathable cell next to <paramref name="around"/> (not the cell itself).</summary>
        Vector2 FreeSpotNear(Int2 around, CrewMember who)
        {
            StationSim sim = game.Sim;
            for (int r = 1; r <= 3; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        Int2 p = new Int2(around.x + dx, around.y + dy);
                        if ((dx == 0 && dy == 0) || !sim.Map.Passable(p.x, p.y, who.Access) || !sim.SafeAir(p) || sim.Map.DoorAt(p.x, p.y) != null) continue;
                        if (sim.Crew.Exists(c => c != who && c.Cell == p)) continue;
                        return new Vector2(p.x + 0.5f, p.y + 0.5f);
                    }
            return new Vector2(around.x + 0.5f, around.y + 0.5f);
        }

        void Click(string tab) { if (tab == "Сборка") game.UI.SetMachineTab(1); }
    }
}
