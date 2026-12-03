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
    /// Walks through menus and station systems (R&D, protolathe, cyborg assembly, security, atmos, interaction menu, admin, blackout),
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
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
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

        /// <summary>Lattice, plating and floor over space, the craft window, a seated crewman and a fireman carry.</summary>
        IEnumerator BuildingDemo()
        {
            StationSim sim = game.Sim;
            CrewMember p = sim.Player;
            StationMap map = sim.Map;
            Vector2 home = p.Position;
            Int2 space = new Int2(-1, -1), stand = new Int2(-1, -1);
            float best = float.MaxValue;
            for (int y = 3; y < map.Height - 3; y++)
                for (int x = 3; x < map.Width - 4; x++)
                {
                    if (map.File.turfKind[map.Index(x, y)] != StationFile.TurfSpace || map.File.turfKind[map.Index(x + 1, y)] != StationFile.TurfSpace
                        || map.File.turfKind[map.Index(x + 2, y)] != StationFile.TurfSpace || sim.HasLattice(map.Index(x, y))) continue;
                    if (map.IsSolid(x - 1, y) || map.File.turfKind[map.Index(x - 1, y)] != StationFile.TurfFloor || map.DoorAt(x - 1, y) != null) continue;
                    float d = (new Vector2(x, y) - home).sqrMagnitude;
                    if (d < best) { best = d; space = new Int2(x, y); stand = new Int2(x - 1, y); }
                }
            if (space.x < 0) { Log("building: no space tile"); yield break; }
            p.Position = new Vector2(stand.x + 0.5f, stand.y + 0.5f);
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
            ItemEntity rods = sim.SpawnItem("/obj/item/stack/rods/fifty", p.Position); sim.Give(p, rods);
            ItemEntity tiles = sim.SpawnItem("/obj/item/stack/tile/plasteel", p.Position); tiles.Amount = 20; sim.Give(p, tiles);
            // Three tiles of lattice, the first two covered with plating, the first with a floor tile.
            for (int i = 0; i < 3; i++) { p.Position = new Vector2(space.x + i - 0.5f, space.y + 0.5f); sim.Build(p, new Int2(space.x + i, space.y), rods); }
            for (int i = 0; i < 2; i++) { p.Position = new Vector2(space.x + i - 0.5f, space.y + 0.5f); sim.Build(p, new Int2(space.x + i, space.y), tiles); }
            sim.Build(p, space, tiles);
            p.Position = new Vector2(stand.x + 0.5f, stand.y + 0.5f);
            p.Brute = p.Oxy = 0f;
            foreach (ItemEntity h in p.Hands) if (h != null) sim.Drop(p, h);
            ItemEntity metal = sim.SpawnItem("/obj/item/stack/sheet/metal/fifty", p.Position); sim.Give(p, metal);
            game.UI.OpenCraft(metal);
            yield return Wait(1.2f);
            Log("building: lattice=" + map.Lattice.Count + " sealed=" + !sim.Atmos.IsSpace(map.Index(space.x, space.y)));
            yield return Shot("27_building_craft");
            game.UI.CloseCraft();
            sim.Drop(p, metal);
            p.Position = new Vector2(stand.x + 0.5f, stand.y + 0.5f);

            // A chair: someone sits on it; the player carries another person on the shoulders.
            int seat = -1;
            float sd = float.MaxValue;
            for (int k = 0; k < map.File.objects.Length; k++)
            {
                StationObject o = map.File.objects[k];
                if (o.kind != "seat" || map.Removed[k] || sim.Crew.Exists(c => c.BuckledTo == k)) continue;
                float d = (new Vector2(o.x, o.y) - home).sqrMagnitude;
                if (d < sd) { sd = d; seat = k; }
            }
            if (seat >= 0)
            {
                StationObject so = map.File.objects[seat];
                CrewMember sitter = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
                CrewMember carried = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c != sitter);
                p.Position = new Vector2(so.x + 1.5f, so.y + 0.5f);
                if (map.IsSolid(so.x + 1, so.y)) p.Position = new Vector2(so.x - 0.5f, so.y + 0.5f);
                sitter.Position = p.Position; sitter.Obj = new Objective();
                sim.Grab(p, sitter);
                Log("seat: " + (sim.DropPersonOn(p, sitter, new Int2(so.x, so.y), false) ?? "ok"));
                carried.Position = p.Position + new Vector2(0f, -0.6f); carried.Obj = new Objective();
                sim.Grab(p, carried); sim.Grab(p, carried);
                p.Intent = StationSim.IntentGrab;
                Log("carry: " + (sim.DropPersonOn(p, carried, p.Cell, true) ?? "ok"));
                yield return Wait(1.2f);
                yield return Shot("28_seat_carry");
                sim.PutDown(p);
                sim.Unbuckle(sitter, null);
            }
            p.Position = home;
            p.Intent = StationSim.IntentHelp;
            yield return Wait(0.5f);
        }

        /// <summary>Wall damage and a barricade, the console, the player panel, buildmode and the F1 key list.</summary>
        IEnumerator AdminDemo()
        {
            StationSim sim = game.Sim;
            CrewMember p = sim.Player;
            StationMap map = sim.Map;
            Vector2 home = p.Position;
            Int2 wall = new Int2(-1, -1);
            float best = float.MaxValue;
            for (int y = 3; y < map.Height - 3; y++)
                for (int x = 3; x < map.Width - 3; x++)
                {
                    if (map.File.turfKind[map.Index(x, y)] != StationFile.TurfWall || map.File.turfKind[map.Index(x + 1, y)] != StationFile.TurfWall) continue;
                    if (map.IsSolid(x, y - 1) || map.IsSolid(x + 1, y - 1) || map.File.turfKind[map.Index(x, y - 1)] != StationFile.TurfFloor || map.DoorAt(x, y - 1) != null) continue;
                    float d = (new Vector2(x, y) - home).sqrMagnitude;
                    if (d < best) { best = d; wall = new Int2(x, y); }
                }
            if (wall.x >= 0)
            {
                p.Position = new Vector2(wall.x + 1f, wall.y - 1.5f);
                for (int i = 0; i < 7; i++) sim.DamageWall(wall, 18f, p, "bullet", new Vector2(wall.x + 0.2f + i * 0.1f, wall.y + 0.25f + (i % 3) * 0.2f));
                sim.DamageWall(new Int2(wall.x + 1, wall.y), 60f, p, "blunt", new Vector2(wall.x + 1.5f, wall.y + 0.4f));
                sim.DamageWall(new Int2(wall.x + 1, wall.y), 50f, p, "sharp", new Vector2(wall.x + 1.4f, wall.y + 0.6f));
                sim.DamageWall(new Int2(wall.x + 1, wall.y), 40f, p, "laser", new Vector2(wall.x + 1.7f, wall.y + 0.3f));
                if (map.File.turfKind[map.Index(wall.x - 1, wall.y)] == StationFile.TurfWall) sim.BreakWall(new Int2(wall.x - 1, wall.y), p, true);
                ItemDef wood = ContentDB.Instance.Items.Find(d => StationSim.IsWoodPlank(d));
                if (wood != null)
                {
                    p.Facing = 2;
                    ItemEntity pl = sim.SpawnItem(wood, p.Position, false); pl.Amount = 10; sim.Give(p, pl);
                    Log("barricade: " + (sim.BuildBarricade(p, pl) ?? "ok"));
                    sim.Drop(p, pl);
                    p.Facing = 1;
                }
                yield return Wait(1.5f);
                yield return Shot("29_wall_damage");
            }
            game.UI.ToggleConsole();
            game.UI.RunCommand("help heal");
            game.UI.RunCommand("crew");
            game.UI.RunCommand("triggerevent list");
            yield return Wait(0.8f);
            yield return Shot("30_console");
            game.UI.ToggleConsole();
            CrewMember t = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
            if (t != null) game.UI.OpenPlayerPanel(t);
            yield return Wait(0.8f);
            yield return Shot("31_player_panel");
            game.UI.ToggleAdmin();
            game.UI.BuildMode = 0;
            game.UI.ShowHelp = true;
            yield return Wait(0.8f);
            yield return Shot("32_help_buildmode");
            game.UI.ShowHelp = false;
            game.UI.BuildMode = -1;
            game.UI.DebugAi = true;
            p.Position = home;
            yield return Wait(1.5f);
            yield return Shot("33_debugai");
            game.UI.DebugAi = false;

            // Animations: a closet door mid-swing, the fire cabinet open, cuffs snapping on a bot, a protolathe printing.
            Machine closet = null;
            float cd = float.MaxValue;
            foreach (Machine m in sim.MachinesOf("closet"))
            {
                if (m.Info.type.Contains("crate") || m.Opened) continue;
                float dd = (m.Center - home).sqrMagnitude;
                if (dd < cd) { cd = dd; closet = m; }
            }
            if (closet != null)
            {
                p.Position = closet.Center + new Vector2(1.2f, -1.2f);
                CrewMember b = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && !c.Cuffed);
                if (b != null) { b.Position = closet.Center + new Vector2(-0.2f, -1.4f); b.Obj = new Objective(); b.Facing = 0; }
                yield return Wait(0.6f);
                Machine cab = null;
                float cb = float.MaxValue;
                foreach (Machine m in sim.MachinesOf("ext_cabinet")) { float dd = (m.Center - closet.Center).sqrMagnitude; if (dd < cb) { cb = dd; cab = m; } }
                if (cab != null && cb < 60f) cab.Opened = true;
                sim.ToggleCloset(p, closet);
                if (b != null) b.Cuffed = true;
                yield return null;
                yield return null;
                yield return new WaitForSecondsRealtime(0.09f);
                yield return Shot("34_closet_swing");
                yield return Wait(0.8f);
                yield return Shot("35_closet_open_cuffs");
                sim.ToggleCloset(p, closet);
                if (b != null) b.Cuffed = false;
            }
            List<Machine> lathes = sim.MachinesOf("protolathe");
            if (lathes.Count > 0)
            {
                Machine l = lathes[0];
                l.Broken = false;
                sim.UpdateAreaPower();
                List<DesignDef> ds = sim.DesignsFor(l);
                DesignDef dsg = ds.Find(x => sim.CanAfford(x));
                if (dsg != null) Log("lathe: " + (sim.Fabricate(l, dsg, p) ?? "ok"));
                p.Position = l.Center + new Vector2(0f, -1.5f);
                yield return Wait(1f);
                yield return Shot("36_protolathe_working");
            }
            p.Position = home;
            yield return Wait(0.5f);
            CrewMember near = sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && (c.Position - p.Position).magnitude < 12f) ?? sim.Crew.Find(c => !c.IsPlayer && !c.IsSilicon && !c.Dead);
            if (near != null)
            {
                near.Position = p.Position + new Vector2(1f, 0f);
                near.Obj = new Objective();
                game.UI.OpenInteraction(near);
                yield return Wait(0.6f);
                yield return Shot("37_interaction");
                game.UI.CloseInteraction();
                game.UI.DemoCommand(near);
                yield return Wait(0.6f);
                yield return Shot("38_command");
                game.UI.DemoCommand(null);
            }
        }

        IEnumerator CheckCargoDelivery()
        {
            StationSim sim = game.Sim;
            CargoPack pack = sim.CargoPacks.Find(p => p.Cost <= sim.CargoBudget && p.Items != null && p.Items.Length > 0
                && p.Structures.Length == 0 && p.Access != null && p.Access.Length > 0 && p.Crate != null && p.Crate.Contains("/secure"));
            List<Int2> bay = sim.Map.RoleSpots("cargo");
            int free = bay == null ? -1 : bay.FindIndex(cell => !sim.Map.Away(cell.x, cell.y) && !sim.Map.IsSolid(cell.x, cell.y)
                && sim.Map.File.turfKind[sim.Map.Index(cell.x, cell.y)] == StationFile.TurfFloor
                && sim.MachineAt(cell) == null && sim.Map.DoorAt(cell.x, cell.y) == null);
            if (pack == null || free < 0)
            {
                Debug.LogError("STARFORGE cargo check: no test crate or unloading tile");
                yield break;
            }

            CrewMember player = sim.Player;
            int balance = sim.CargoBudget;
            string requestError = sim.RequestCargo(pack, player, "Для пополнения аварийных запасов отдела");
            var request = sim.CargoRequests.Count > 0 ? sim.CargoRequests[0] : null;
            Machine console = sim.Machines.Find(m => m.Cls == "cargo" && !sim.Map.Away(m.X, m.Y)
                && !sim.MachineUnpowered(m) && (m.Type == null || !m.Type.Contains("/request")));
            if (requestError != null || request == null || console == null || sim.CargoBudget != balance
                || sim.ResolveCargoRequest(request, player, true, console) == null)
            {
                Debug.LogError("STARFORGE cargo check: requisition or ID check failed");
                yield break;
            }
            Near(console);
            game.CameraRig.SnapTo(console.Center);
            game.UI.MinimalHud = false;
            game.UI.OpenMachine(console);
            game.UI.DemoCargoRequests();
            yield return Wait(0.8f);
            yield return Shot("cargo_request");

            AccessSet originalAccess = player.Access;
            player.Access = new AccessSet(new[] { 31 });
            yield return Shot("cargo_approve");
            game.UI.showCargoFlight = true;
            yield return Wait(0.5f);
            yield return Shot("cargo_flight");
            game.UI.showCargoFlight = false;
            string error = sim.ResolveCargoRequest(request, player, true, console);
            player.Access = originalAccess;
            game.UI.CloseMachine();
            game.UI.MinimalHud = true;
            if (error != null || sim.CargoRequests.Count != 0 || sim.PendingDeliveries != 1)
            {
                Debug.LogError("STARFORGE cargo check: approved requisition did not queue the order");
                yield break;
            }
            Log("cargo check: requisition queued unpaid, assistant refused, Cargo ID approved");

            // Keep the only unloading tile occupied long enough for the shuttle to arrive.
            Int2 tile = bay[free];
            bay.Clear();
            bay.Add(tile);
            Vector2 previous = player.Position;
            player.Position = new Vector2(tile.x + 0.5f, tile.y + 0.5f);
            for (int i = 0; i < 100 && sim.BlockedCargoDeliveries == 0; i++) sim.Tick(0.5f);
            bool blocked = error == null && sim.BlockedCargoDeliveries == 1 && sim.MachineAt(tile) == null;
            player.Position = previous;
            for (int i = 0; i < 8 && sim.PendingDeliveries > 0; i++) sim.Tick(0.5f);
            Machine crate = sim.MachineAt(tile);
            if (!blocked || sim.PendingDeliveries != 0 || sim.CargoBudget != balance - pack.Cost
                || crate == null || !crate.Locked || crate.Contents.Count == 0)
            {
                Debug.LogError("STARFORGE cargo check: order did not wait and unload as a locked crate");
                yield break;
            }

            Near(crate);
            game.CameraRig.SnapTo(crate.Center);
            yield return Wait(0.8f);
            Vector2 corner = new Vector2(tile.x, tile.y);
            bool visible = Array.Exists(game.Renderer.GetComponentsInChildren<SpriteRenderer>(),
                view => view.enabled && view.sprite != null && view.transform.parent != null && view.transform.parent.name == "Closets"
                && ((Vector2)view.transform.position - corner).sqrMagnitude < 0.01f);
            if (!visible) Debug.LogError("STARFORGE cargo check: delivered crate has no live sprite");
            else Debug.Log("STARFORGE cargo check: blocked unloading resumed, crate is locked, stocked and visible");
            yield return Shot("cargo_crate");

            Vector2 lens = corner + new Vector2(21f / 32f, 7.5f / 32f);
            SpriteRenderer lamp = Array.Find(game.Renderer.GetComponentsInChildren<SpriteRenderer>(),
                v => v.name == "LockLamp" && ((Vector2)v.transform.position - lens).sqrMagnitude < 0.00001f);
            bool red = lamp != null && lamp.enabled && lamp.color.r > lamp.color.g
                && Mathf.Abs(lamp.bounds.size.x - 6f / 32f) < 0.001f && Mathf.Abs(lamp.bounds.size.y - 1f / 32f) < 0.001f;
            var access = new List<int>(crate.Info.access);
            if (crate.Info.oneAccess.Length > 0) access.Add(crate.Info.oneAccess[0]);
            player.Access = new AccessSet(access);
            string lockError = sim.ToggleLock(player, crate);
            player.Access = originalAccess;
            yield return Wait(0.3f);
            bool green = lockError == null && lamp != null && lamp.enabled && lamp.color.g > lamp.color.r;
            yield return Shot("cargo_crate_unlocked");
            string openError = sim.ToggleCloset(player, crate);
            yield return Wait(0.3f);
            if (red && green && openError == null && !lamp.enabled)
                Log("crate lamp check: aligned with the lens, red locked / green unlocked / off open");
            else Debug.LogError("STARFORGE crate lamp check: position, size or lock state is incorrect");
            yield return Shot("cargo_crate_open");
        }

        IEnumerator CheckResearchAnalyzer()
        {
            StationSim sim = game.Sim;
            Machine analyzer = sim.MachinesOf("analyzer").Find(m => !sim.Map.Away(m.X, m.Y) && sim.Powered(m));
            Machine console = sim.MachinesOf("rnd_console").Find(m => !sim.Map.Away(m.X, m.Y) && sim.Powered(m));
            CrewMember player = sim.Player;
            if (analyzer == null || console == null)
            {
                Debug.LogError("STARFORGE research check: no active analyst equipment");
                yield break;
            }
            Near(analyzer);
            game.CameraRig.SnapTo(analyzer.Center);
            ItemEntity sample = sim.SpawnItem("/obj/item/pen", player.Position);
            if (sample == null || !sim.Give(player, sample) || player.HeldItem != sample)
            {
                Debug.LogError("STARFORGE research check: could not hold sample");
                yield break;
            }
            game.UI.MinimalHud = false;
            game.UI.OpenMachine(analyzer);
            yield return Wait(0.8f);
            if (sim.LoadSample(analyzer, player) != null) { Debug.LogError("Analyzer load failed"); yield break; }
            yield return Wait(0.4f);
            yield return Shot("research_analyzer");
            float before = sim.ResearchPoints;
            string wrongDevice = sim.AnalyzeSample(console, player, out _);
            string result = sim.AnalyzeSample(analyzer, player, out int gained);
            if (wrongDevice != null && result == null && player.HeldItem == null && sim.ResearchPoints == before + gained)
                Log("research check: console refused, analyzer consumed sample and awarded points");
            else Debug.LogError("STARFORGE research check: analysis did not award points on the right device");
            game.UI.CloseMachine();
        }

        IEnumerator HoverFrame(string name, Vector2 screen, string expected)
        {
            Log("hover pointer " + name + " " + Mathf.RoundToInt(screen.x) + " " + Mathf.RoundToInt(Screen.height - screen.y));
            float deadline = Time.realtimeSinceStartup + 20f;
            while (game.UI.DemoHoverText != expected && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (game.UI.DemoHoverText != expected)
                Debug.LogError("STARFORGE hover mismatch " + name + " expected [" + expected + "] displayed [" + game.UI.DemoHoverText
                    + "] cursor " + Input.mousePosition + " picked [" + game.Pick(game.MouseWorld()).Name + "] blocked " + game.UI.PointerOverUI);
            yield return Shot("hover_" + name);
        }

        // Choose an interior sprite pixel so rounding to a physical mouse coordinate still hits the same object.
        Vector2 HoverPixel(StationObject pane, Func<StationGame.PickResult, bool> matches)
        {
            Vector2 best = Vector2.zero;
            float bestScore = float.MinValue;
            Vector2 center = new Vector2(pane.x + 0.5f, pane.y + 0.5f);
            for (int y = 0; y < 32; y += 2)
                for (int x = 0; x < 32; x += 2)
                {
                    Vector2 p = new Vector2(pane.x + (x + 0.5f) / 32f, pane.y + (y + 0.5f) / 32f);
                    if (!matches(game.Pick(p))) continue;
                    float score = -(p - center).sqrMagnitude;
                    for (int d = 0; d < 4; d++)
                    {
                        Int2 dir = Dirs.Vec(d);
                        if (matches(game.Pick(p + new Vector2(dir.x, dir.y) / 16f))) score += 1f;
                    }
                    if (score > bestScore) { bestScore = score; best = p; }
                }
            return best;
        }

        IEnumerator CheckWindowHover()
        {
            StationSim sim = game.Sim;
            CrewMember player = sim.Player;
            StationObject[] objects = sim.Map.File.objects;
            int window = -1;
            float best = float.MaxValue;
            Vector2 stand = player.Position;
            for (int i = 0; i < objects.Length; i++)
            {
                StationObject o = objects[i];
                if (o.kind != "window" || sim.Map.Removed[i] || sim.Map.Away(o.x, o.y) || sim.ObjectTitle(i) != "Армированное окно") continue;
                if (sim.ShuttleAt(new Int2(o.x, o.y)) != null) continue;
                for (int d = 0; d < 4; d++)
                {
                    Int2 at = new Int2(o.x + Dirs.Vec(d).x, o.y + Dirs.Vec(d).y);
                    Vector2 center = new Vector2(at.x + 0.5f, at.y + 0.5f);
                    float distance = (center - player.Position).sqrMagnitude;
                    if (distance >= best || !sim.Map.InBounds(at.x, at.y) || sim.Map.IsSolid(at.x, at.y)
                        || sim.ShuttleAt(at) != null || sim.Map.File.turfKind[sim.Map.Index(at.x, at.y)] != StationFile.TurfFloor) continue;
                    stand = center;
                    best = distance;
                    window = i;
                }
            }
            if (window < 0) { Debug.LogError("STARFORGE hover check: missing reinforced window"); yield break; }
            player.Position = stand;
            game.CameraRig.PixelScale = 3f;
            game.CameraRig.SnapTo(stand);
            yield return Wait(1f);
            StationObject pane = objects[window];
            Vector2 point = HoverPixel(pane, hit => hit.Object == window);
            if (point == Vector2.zero) { Debug.LogError("STARFORGE hover check: window has no visible hit"); yield break; }
            yield return HoverFrame("window", game.CameraRig.Cam.WorldToScreenPoint(point), "Армированное окно");
            Vector2 centerOfPane = new Vector2(pane.x + 0.5f, pane.y + 0.5f);
            ItemEntity tool = sim.SpawnItem("/obj/item/crowbar", player.Position);
            sim.HitObject(player, window, tool);
            yield return Wait(0.5f);
            yield return HoverFrame("cracked", game.CameraRig.Cam.WorldToScreenPoint(point), "Армированное окно (трещины)");
            ItemEntity onWindow = sim.SpawnItem("/obj/item/crowbar", centerOfPane);
            Vector2 item = HoverPixel(pane, hit => onWindow != null && hit.Item == onWindow);
            if (item == Vector2.zero) { Debug.LogError("STARFORGE hover check: missing crowbar sprite"); yield break; }
            yield return HoverFrame("item", game.CameraRig.Cam.WorldToScreenPoint(item), StationSim.ItemName(onWindow));
            yield return HoverFrame("inventory", game.UI.DemoHandScreenPoint(), "Левая рука");
        }

        IEnumerator Run()
        {
            yield return Wait(2.5f);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfpolishcheck") >= 0)
            {
                yield return Shot("menu");
                game.UI.DemoOpenPanel(0);
                yield return Wait(0.7f);
                yield return Shot("menu_round");
                game.UI.DemoOpenPanel(-1);
                game.Profile = new CharacterProfile { name = "Тест станции" };
                game.Phase = GamePhase.Creator;
                yield return Wait(0.5f);
                yield return Shot("creator");
                game.SelectedJob = game.Catalog.Job("assistant");
                game.BotCount = 0;
                game.StartShift(saveProfile: false);
                if (game.Phase == GamePhase.Playing)
                {
                    game.UI.SkipArrival();
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfsurfacecheck") >= 0)
                    {
                        var world = game.Sim;
                        var meshes = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
                        int floors = Array.FindAll(meshes, m => m.name.StartsWith("FloorTransitions_")).Length;
                        int joins = Array.FindAll(meshes, m => m.name.StartsWith("FixtureJoins_")).Length;
                        Log("surface transitions: floor batches " + floors + ", fixture batches " + joins);
                        if (floors == 0 || joins == 0) Debug.LogError("Surface check found no transition geometry");
                        foreach (string kind in new[] { "table", "computer" })
                        {
                            StationObject pair = Array.Find(world.Map.File.objects, obj =>
                                obj.kind == kind && !world.Map.Away(obj.x,obj.y) && world.Map.InBounds(obj.x+1,obj.y)
                                && world.Map.ObjectsAt(obj.x+1,obj.y).Exists(k => !world.Map.Removed[k]
                                    && world.Map.File.objects[k].type == obj.type && world.Map.File.objects[k].dir == obj.dir));
                            if (pair == null) continue;
                            world.Teleport(world.Player, new Vector2(pair.x + .5f, pair.y - .5f));
                            game.CameraRig.SnapTo(world.Player.Position);
                            game.UI.MinimalHud = true;
                            yield return Wait(1.0f);
                            yield return Shot("surface_" + kind);
                        }
                        Application.Quit(floors > 0 && joins > 0 ? 0 : 1);
                        yield break;
                    }
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfhovercheck") >= 0)
                    {
                        yield return CheckWindowHover();
                        Application.Quit();
                        yield break;
                    }
                    StationSim polishSim = game.Sim;
                    Machine locker = polishSim.Machines.Find(m => m.Cls == "closet" && m.Locked && !m.Broken
                        && m.ObjIndex >= 0 && !polishSim.Map.Removed[m.ObjIndex] && !polishSim.Map.Away(m.X, m.Y)
                        && m.Info.spriteOpen >= 0);
                    if (locker != null)
                    {
                        Near(locker);
                        game.CameraRig.SnapTo(locker.Center);
                        game.UI.MinimalHud = true;
                        yield return Wait(1.0f);
                        yield return Shot("locker_locked");
                        locker.Locked = false;
                        yield return Wait(0.3f);
                        yield return Shot("locker_unlocked");
                        string error = polishSim.ToggleCloset(polishSim.Player, locker);
                        if (error != null) Debug.LogError("STARFORGE polish check: " + error);
                        yield return Wait(0.6f);
                        yield return Shot("locker_open");
                    }
                    else Debug.LogError("STARFORGE polish check: no suitable secure locker");
                    if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfcargocheck") >= 0)
                    {
                        yield return CheckCargoDelivery();
                        yield return CheckResearchAnalyzer();
                        Machine alarm = polishSim.MachinesOf("air_alarm").Find(m => polishSim.Powered(m) && !polishSim.Map.Away(m.X,m.Y));
                        if (alarm != null)
                        {
                            Near(alarm);
                            game.CameraRig.SnapTo(alarm.Center);
                            game.UI.OpenMachine(alarm);
                            yield return Wait(0.7f);
                            yield return Shot("engineering_diagnostics");
                            game.UI.CloseMachine();
                        }
                        CrewMember oldBody = polishSim.Player;
                        oldBody.Dead = true;
                        game.BecomeObserver();
                        game.UI.MinimalHud = false;
                        game.UI.DemoShowGuestRoles();
                        yield return Wait(0.7f);
                        yield return Shot("guest_roles");
                        GhostRole role = polishSim.GhostRoles.Find(r => r.Uses == 1 && polishSim.GhostRoleUnavailable(r) == null);
                        if (role != null) game.TakeGhostRole(role);
                        if (role == null || role.Uses != 0 || game.Observer || polishSim.Player == oldBody)
                            Debug.LogError("STARFORGE guest check: failed to claim and inhabit a limited role");
                        else
                        {
                            Debug.Log("STARFORGE guest check: claimed limited role and entered a new body");
                            yield return Shot("guest_intro");
                        }
                    }
                }
                else Debug.LogError("STARFORGE polish check: failed to start the shift");
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sferpcreator") >= 0)
            {
                game.Profile = game.Profile.Clone();
                game.Profile.age = 25;
                game.Profile.genitalStyle = 1;
                game.Profile.chestSize = 2;
                game.Profile.bellySize = 2;
                game.Profile.hipsSize = 2;
                game.Phase = GamePhase.Creator;
                for (int mode = 0; mode < 4; mode++)
                {
                    game.UI.DemoAnatomy(mode);   // Внешность → Интимное 18+
                    yield return Wait(0.5f);
                    yield return Shot("creator_body_" + mode);
                }
                game.UI.DemoCreator(StationUI.ConsentTabIndex, null, false);
                yield return Wait(0.5f);
                yield return Shot("creator_preferences");
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sferppanel") >= 0)
            {
                // the ERP panel on yourself with the rope ties drawn on the body
                game.Profile = new CharacterProfile { name = "Тест ERP", erpPreference = LewdPreference.Yes, restraintPreference = LewdPreference.Yes };
                game.SelectedJob = game.Catalog.Job("assistant");
                game.StartShift(saveProfile: false);
                if (game.Phase == GamePhase.Playing)
                {
                    game.UI.SkipArrival();
                    game.Sim.Player.LewdTies = AdultCatalog.TieBody | AdultCatalog.TieGroin;
                    game.CameraRig.SnapTo(game.Sim.Player.Position);
                    game.UI.OpenErpPanel(null);
                    yield return Wait(1.2f);
                    yield return Shot("erp_panel");
                }
                else Debug.LogError("ERP panel preview failed: the shift did not start");
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sflustwish") >= 0)
            {
                game.Profile = new CharacterProfile { name = "Тест LustWish", erpPreference = LewdPreference.Ask };
                game.SelectedJob = game.Catalog.Job("assistant");
                game.StartShift(saveProfile: false);
                Machine shop = game.Sim?.Machines.Find(m => m.Type == AdultCatalog.Vendor);
                if (game.Phase == GamePhase.Playing && shop != null)
                {
                    game.UI.SkipArrival();
                    Near(shop);
                    game.CameraRig.SnapTo(game.Sim.Player.Position);
                    game.UI.OpenMachine(shop);
                    yield return Wait(1.2f);
                    yield return Shot("lustwish");
                }
                else Debug.LogError("LustWish preview failed to open");
                Application.Quit();
                yield break;
            }
            yield return Shot("01_menu");
            // The holographic menu: panels, settings tabs, the docking screen.
            int[] menuPanels = { 0, 2, 3, 4, 5 };
            foreach (int mp in menuPanels) { game.UI.DemoOpenPanel(mp); yield return Wait(1.2f); yield return Shot("00_menu_panel" + mp); }
            game.UI.DemoOpenPanel(-1);
            int lq = game.Settings.LightQuality;
            game.Settings.LightQuality = 3;
            game.Phase = GamePhase.Settings;
            for (int ti = 0; ti < 6; ti++) { game.UI.DemoSettingsTab(ti); yield return Wait(0.9f); yield return Shot("00_settings_tab" + ti); }
            // the interface looks on the Interface tab (not saved: the player's own look stays)
            UiLook.NoSave = true;
            UiLook lookKeep = UiLook.Current.Copy();
            int[] lookIds = { 2, 5, 4 };
            game.UI.DemoSettingsTab(3);
            foreach (int li in lookIds) { UiLook.Set(UiLook.Presets[li], false); yield return Wait(0.9f); yield return Shot("00_look" + li); }
            UiLook.Set(lookKeep, false);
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
            game.UI.DemoCreator(2, "skin", false);
            yield return Wait(0.5f);
            yield return Shot("02_creator_looks");
            game.UI.DemoCreator(2, null, false);
            yield return Wait(0.5f);
            yield return Shot("02_creator_body");
            // the other character tabs: background, markings, modifications, speech, loadout
            int[] ctabs = { 1, 3, 4, 5, 8 };
            foreach (int ct in ctabs) { game.UI.DemoCreator(ct, null, false); yield return Wait(0.5f); yield return Shot("02_creator_tab" + ct); }
            game.UI.DemoCreator(0, null, true);
            yield return Wait(0.5f);
            yield return Shot("02_creator_picker");
            game.UI.DemoCreator(0, null, false);
            game.SelectedJob = game.Catalog.Job(job);
            game.Profile.jobId = job;
            game.Phase = GamePhase.Jobs;
            yield return Wait(0.8f);
            yield return Shot("03_jobs");
            game.StartShift();
            bool showIntro = Array.IndexOf(Environment.GetCommandLineArgs(), "-sfintro") >= 0;
            if (!showIntro) game.UI.SkipArrival();   // demos and spot checks look at the station, not the opening titles
            else
            {
                // -sfintro: two pictures of the opening: in bluespace and the title card, then quit
                yield return Wait(1.6f);
                yield return Shot("intro_transit");
                yield return Wait(4.2f);
                yield return Shot("intro_title");
                yield return Wait(4.4f);
                yield return Shot("intro_docked");   // the arrivals shuttle at its dock, the player aboard
                Application.Quit();
                yield break;
            }
            StationSim sim = game.Sim;
            if (sim == null || sim.Player == null) { Log("shift failed: " + game.LoadError); yield break; }
            Log("shift started: crew=" + sim.Crew.Count + " items=" + sim.Items.Count + " machines=" + sim.Machines.Count + " lights=" + sim.Lights.Count);
            yield return Wait(3f);
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfplanets") >= 0)
            {
                // -sfplanets: every planetoid type in turn, seen from above round the hermit's home, by day and by night
                foreach (string plType in new[] { "beach", "jungle", "snow", "sand", "rock", "lava" })
                {
                    StationSim.NextPlanet = plType;
                    game.StartShift();
                    StationSim.NextPlanet = null;
                    game.UI.SkipArrival();
                    StationSim plSim = game.Sim;
                    StationNamedPoint plHome = Array.Find(plSim.Map.File.levelPoints, q => q.name == "ghostrole_hermit");
                    if (plHome == null) break;
                    plSim.Teleport(plSim.Player, new Vector2(plHome.x + 0.5f, plHome.y - 6.5f));
                    game.CameraRig.PixelScale = 0.75f;
                    plSim.DayTime = 0.5f;
                    plSim.SetWeather(plType == "beach" ? "rain" : plType == "jungle" ? "storm" : plType == "snow" ? "snow" : plType == "sand" ? "sandstorm" : plType == "rock" ? "dust" : "ash", 0.9f);
                    yield return Wait(4f);
                    yield return Shot("planet_" + plType + "_day");
                    plSim.DayTime = 0.74f;
                    yield return Wait(4f);
                    yield return Shot("planet_" + plType + "_dusk");
                    plSim.DayTime = 0.0f;
                    yield return Wait(4f);
                    yield return Shot("planet_" + plType + "_night");
                    game.CameraRig.PixelScale = 2f;
                }
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfvisual") >= 0)
            {
                // -sfvisual: the visual benchmark: every planet type close up (the landed shuttle, a shore, a meadow edge)
                // and from above, at noon, at dusk and at night, then Lavaland and the station; one picture each, then quit
                string[] vsTypes = { "beach", "jungle", "snow", "sand", "rock", "lava" };
                foreach (string vsType in vsTypes)
                {
                    StationSim.NextPlanet = vsType;
                    game.StartShift();
                    StationSim.NextPlanet = null;
                    game.UI.SkipArrival();
                    StationSim vs = game.Sim;
                    StationNamedPoint vsHome = Array.Find(vs.Map.File.levelPoints, q => q.name == "ghostrole_hermit");
                    if (vsHome == null) break;
                    vs.SetWeather("clear", 0f);
                    vs.DayTime = 0.5f;
                    vs.Teleport(vs.Player, new Vector2(vsHome.x + 0.5f, vsHome.y - 6.5f));
                    game.CameraRig.PixelScale = 2f;
                    yield return Wait(3f);
                    yield return Shot("vis_" + vsType + "_shuttle");
                    // a shore or a ground edge near the home: the nearest tile where two grounds meet
                    Int2 vsEdge = new Int2(-1, -1);
                    float vsBest = float.MaxValue;
                    StationSector vsS = vs.PlanetSector;
                    for (int y = vsS.y + 4; y < vsS.y + vsS.h - 4; y++)
                        for (int x = vsS.x + 4; x < vsS.x + vsS.w - 4; x++)
                        {
                            int i = vs.Map.Index(x, y);
                            if (vs.Map.File.turfKind[i] != StationFile.TurfFloor || vs.Map.File.turfKind[i + 1] != StationFile.TurfFloor) continue;
                            if (vs.Map.File.turfSprite[i] == vs.Map.File.turfSprite[i + 1]) continue;
                            float d = (new Vector2(x, y) - new Vector2(vsHome.x, vsHome.y - 18)).sqrMagnitude;
                            if (d < vsBest) { vsBest = d; vsEdge = new Int2(x, y); }
                        }
                    if (vsEdge.x >= 0)
                    {
                        vs.Teleport(vs.Player, new Vector2(vsEdge.x + 0.5f, vsEdge.y + 0.5f));
                        yield return Wait(2.5f);
                        yield return Shot("vis_" + vsType + "_edge");
                    }
                    vs.Teleport(vs.Player, new Vector2(vsHome.x + 0.5f, vsHome.y - 6.5f));
                    game.CameraRig.PixelScale = 1f;
                    yield return Wait(2.5f);
                    yield return Shot("vis_" + vsType + "_day");
                    vs.DayTime = 0.02f;
                    yield return Wait(3f);
                    yield return Shot("vis_" + vsType + "_night");
                    game.CameraRig.PixelScale = 2f;
                }
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfvfx") >= 0)
            {
                // -sfvfx: the effects (VfxView): a burst of gunfire, an explosion and a fire, in frames over time, then quit
                Vector2 vfxMe = sim.Player.Position;
                Vector2 vfxDir = Vector2.right;
                for (int vfxK = 0; vfxK < 5; vfxK++)
                {
                    Vector2 vfxM0 = vfxMe + new Vector2(0f, 0.25f) + vfxDir * 0.5f;
                    sim.Effect("muzzle", vfxM0, vfxM0 + vfxDir * 0.7f, new Color(1f, 0.8f, 0.4f), 0.08f);
                    sim.Effect("tracer", vfxM0, vfxMe + new Vector2(6f, 0.25f + (vfxK - 2) * 0.3f), new Color(1f, 0.85f, 0.5f), 0.12f);
                    sim.Effect("casing", vfxMe + new Vector2(0f, 0.2f), vfxMe + new Vector2(-0.4f, -0.6f), new Color(0.85f, 0.65f, 0.25f), 3f);
                    if (vfxK == 1) yield return Shot("vfx_01_gunfire");
                    yield return Wait(0.09f);
                }
                Vector2 vfxBoom = vfxMe + new Vector2(5f, 3f);
                sim.Explosion(vfxBoom, 3, 0.25f, false, null);
                yield return Wait(0.12f);
                yield return Shot("vfx_03_blast_fireball");
                yield return Wait(0.9f);
                yield return Shot("vfx_04_blast_smoke");
                // a fire on the floor in front of the player
                for (int vfxFy = -1; vfxFy <= 1; vfxFy++)
                    for (int vfxFx = 3; vfxFx <= 6; vfxFx++)
                    {
                        int vfxFi = sim.Map.Index(Mathf.FloorToInt(vfxMe.x) + vfxFx, Mathf.FloorToInt(vfxMe.y) - 3 + vfxFy);
                        if (sim.Atmos.IsBlocked(vfxFi)) continue;
                        sim.Atmos.Plasma[vfxFi] = 20f; sim.Atmos.O2[vfxFi] = 40f; sim.Atmos.Temp[vfxFi] = 900f; sim.Atmos.Fire[vfxFi] = 1f;
                    }
                yield return Wait(2.5f);
                yield return Shot("vfx_05_fire");
                yield return Wait(4f);
                yield return Shot("vfx_06_aftermath");
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfchat") >= 0)
            {
                // -sfchat: announcements as cards, speech in the speaker's state, the chat looks and the settings window
                sim.Announce("ЦентКом: шахтёрскому отделу — дрон-разведчик MD-7 потерял связь и совершил жёсткую посадку на поверхности. Груз останется заперт, поторопитесь.");
                sim.Announce("ВНИМАНИЕ: МЕТЕОРЫ. Метеоры обнаружены на пути столкновения со станцией. Экипажу укрыться во внутренних отсеках.");
                sim.Announce("Код угрозы: СИНИЙ. На станции замечена подозрительная активность.");
                string[] fx = StationSim.SpeechEffects;
                for (int i = 0; i < fx.Length; i++)
                {
                    bool radio = fx[i] == "static";
                    sim.Radio.Post(new ChatMessage { Time = sim.TimeText, Speaker = i % 2 == 0 ? "Лео Новак" : "Ирина Марс", Job = "Инженер", Department = "engineering", Head = i == 1,
                        Text = StationSim.SpeechEffectWords[i], Verb = radio ? null : (fx[i] == "shout" ? "кричит" : "говорит"), Local = !radio,
                        Channel = radio ? "Общий" : null, Color = radio ? RadioSystem.GeneralColor : RadioSystem.LocalColor, Effect = fx[i] });
                }
                yield return Wait(1.2f);
                int[] looks = { 0, 6, 8, 4, 1 };
                foreach (int lk in looks) { game.UI.DemoChat(lk, -1); yield return Wait(0.9f); yield return Shot("chat_style" + lk); }
                game.UI.DemoChat(6, 0);
                for (int st = 0; st < 6; st++) { game.UI.DemoChat(6, st); yield return Wait(0.8f); yield return Shot("chat_settings" + st); }
                game.UI.DemoChat(0, -1);
                // the doll: a hurt leg, a bleeding arm, the target on the head; then the HUD in two other looks
                sim.Player.Limb[4] = 30f; sim.Player.Brute += 30f; sim.Player.Bleed[2] = 0.6f; sim.Player.Zone = "head";
                yield return Wait(0.3f);
                yield return Shot("chat_hud");
                UiLook.NoSave = true;
                UiLook dKeep = UiLook.Current.Copy();
                UiLook.Set(UiLook.Presets[2], false); yield return Wait(0.6f); yield return Shot("hud_look2");
                UiLook.Set(UiLook.Presets[4], false); yield return Wait(0.6f); yield return Shot("hud_look4");
                UiLook.Set(dKeep, false);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfrejoin") >= 0)
            {
                // -sfrejoin: the shift, back to the menu, a new shift; the light must look the same and Refresh must not throw
                int rjErrors = 0;
                Application.LogCallback rjCount = (msg, st, type) => { if (type == LogType.Exception || type == LogType.Error) rjErrors++; };
                Application.logMessageReceived += rjCount;
                yield return Shot("rejoin_1_first");
                game.QuitToMenu();
                yield return Wait(2.5f);
                yield return Shot("rejoin_2_menu");
                game.StartShift();
                game.UI.SkipArrival();
                yield return Wait(4f);
                yield return Shot("rejoin_3_second");
                game.QuitToMenu();
                yield return Wait(1.5f);
                game.StartShift();
                game.UI.SkipArrival();
                yield return Wait(4f);
                yield return Shot("rejoin_4_third");
                Application.logMessageReceived -= rjCount;
                Log("rejoin: errors after the first shift " + rjErrors);
                Application.Quit();
                yield break;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sflight") >= 0)
            {
                // -sflight: how light looks: a flashlight in a dark maintenance tunnel, lava, a computer screen, the HUD layout mode
                Int2 dark = new Int2(-1, -1);
                float best = 0f;
                for (int y = 2; y < sim.Map.Height - 2; y += 2)
                    for (int x = 2; x < sim.Map.Width - 2; x += 2)
                    {
                        StationArea ar = sim.Map.AreaAt(x, y);
                        if (ar == null || ar.path == null || !ar.path.Contains("/maintenance/") || sim.Map.IsSolid(x, y) || sim.Map.DoorAt(x, y) != null) continue;
                        // a roomy stretch of maintenance: the most walkable tiles around
                        float lampDist = 0f;
                        for (int dy = -3; dy <= 3; dy++)
                            for (int dx = -3; dx <= 3; dx++)
                                if (sim.Map.InBounds(x + dx, y + dy) && !sim.Map.IsSolid(x + dx, y + dy) && sim.AreaOf(new Int2(x + dx, y + dy)) == ar) lampDist++;
                        if (lampDist > best) { best = lampDist; dark = new Int2(x, y); }
                    }
                game.UI.MinimalHud = true;
                if (dark.x >= 0)
                {
                    sim.Teleport(sim.Player, new Vector2(dark.x + 0.5f, dark.y + 0.5f));
                    // lights out around it: a blackout tunnel
                    foreach (LightSource l in sim.Lights) if (Mathf.Abs(l.Info.x - dark.x) <= 16 && Mathf.Abs(l.Info.y - dark.y) <= 12) l.Empty = true;   // tubes out
                    sim.PowerDirty = true;
                    yield return Wait(1.2f);
                    yield return Shot("light_dark");
                    ItemEntity fl = sim.SpawnItem("/obj/item/flashlight", sim.Player.Position);
                    if (fl != null)
                    {
                        sim.RemoveFromCellForTest(fl);
                        if (sim.Player.Hands[0] != null) sim.Player.Hands[1] = sim.Player.Hands[0];
                        sim.Player.Hands[0] = fl; fl.Holder = sim.Player; fl.On = true;
                    }
                    yield return Wait(1.2f);
                    yield return Shot("light_flashlight");
                    Log("light: dark spot " + dark.x + "," + dark.y + " (" + best + " tiles from a lamp), flashlight " + (fl != null));
                }
                // lava: the first lava tile with walkable ground beside it
                Int2 lav = new Int2(-1, -1);
                for (int y = 1; y < sim.Map.Height - 1 && lav.x < 0; y++)
                    for (int x = 1; x < sim.Map.Width - 1 && lav.x < 0; x++)
                        if (!sim.IsLava(new Int2(x, y)) && !sim.Map.IsSolid(x, y) && sim.IsLava(new Int2(x + 1, y)) && sim.IsLava(new Int2(x + 2, y)) && sim.IsLava(new Int2(x + 1, y + 1))) lav = new Int2(x, y);
                if (lav.x >= 0)
                {
                    sim.Teleport(sim.Player, new Vector2(lav.x + 0.5f, lav.y + 0.5f));
                    sim.Rejuvenate(sim.Player);
                    yield return Wait(1.4f);
                    yield return Shot("light_lava");
                }
                StationObject comp = null;
                foreach (StationObject o in sim.Map.File.objects) if (o.kind == "computer") { comp = o; break; }
                if (comp != null)
                {
                    sim.Teleport(sim.Player, new Vector2(comp.x + 0.5f, comp.y - 1.5f));
                    sim.Rejuvenate(sim.Player);
                    yield return Wait(1.2f);
                    yield return Shot("light_monitor");
                }
                // atmospherics: the gas in the pipes (PipeGasView)
                int atmosArea = System.Array.FindIndex(sim.Map.File.areas, aa => aa.path == "/area/engineering/atmos");
                if (atmosArea >= 0)
                {
                    float sx = 0f, sy = 0f; int cnt = 0;
                    for (int y = 0; y < sim.Map.Height; y++)
                        for (int x = 0; x < sim.Map.Width; x++)
                            if (sim.Map.File.area[x + y * sim.Map.Width] == atmosArea && !sim.Map.IsSolid(x, y)) { sx += x; sy += y; cnt++; }
                    if (cnt > 0)
                    {
                        sim.Teleport(sim.Player, new Vector2(sx / cnt + 0.5f, sy / cnt + 0.5f));
                        sim.Rejuvenate(sim.Player);
                        yield return Wait(2.2f);
                        yield return Shot("light_pipes");
                        Log("pipe gas: " + PipeGasView.LastQuads + " quads");
                    }
                }
                game.UI.MinimalHud = false;
                UIKit.HudEdit = true;
                yield return Wait(0.8f);
                yield return Shot("hud_edit");
                UIKit.HudEdit = false;
                Application.Quit();
                yield break;
            }
            int spotArg = Array.IndexOf(Environment.GetCommandLineArgs(), "-sfspot");
            if (spotArg >= 0)
            {
                // -sfspot x y: stand there, look, take one picture, quit (spot checks of the map)
                string[] sa = Environment.GetCommandLineArgs();
                sim.Player.Position = new Vector2(float.Parse(sa[spotArg + 1]) + 0.5f, float.Parse(sa[spotArg + 2]) + 0.5f);
                game.UI.MinimalHud = true;
                if (Array.IndexOf(sa, "-sfmail") >= 0)
                {
                    // -sfmail: a mail run lands now; stand beside the opened crate
                    MailPattern mp = sim.ChooseMailPattern(sim.Player);
                    if (mp != null) sim.QueueMail(sim.Player, mp);
                    sim.MailFire();
                    Machine crate = sim.DeliverMailCrate();
                    Machine mm = crate != null ? sim.MailmatNear(crate.Center) : null;
                    if (crate != null && mm != null)
                    {
                        // the whole chain: the crate's mail into a bag, the bag into the dispenser, a finger on the scanner
                        sim.ToggleCloset(sim.Player, crate);
                        ItemEntity bag = sim.SpawnItem(StationSim.MailBag, crate.Center);
                        sim.Give(sim.Player, bag);
                        int got = sim.GatherMail(sim.Player, bag, crate.Cell);
                        sim.MailmatBag(sim.Player, mm, bag);
                        Near(mm);
                        string res = sim.MailmatDispense(sim.Player, mm);
                        game.UI.Toast("Мешок собрал писем: " + got + ". " + res);
                        Log("mail: bag " + got + ", dispenser " + mm.Contents.Count + ", " + res);
                    }
                }
                int lightArg = Array.IndexOf(sa, "-sflight");
                if (lightArg >= 0)
                {
                    // -sflight 0..3: the lighting level for this picture (renderer and post-processing)
                    int spotLq = int.Parse(sa[lightArg + 1]);
                    game.Settings.LightQuality = spotLq;
                    game.Renderer.LightQuality = spotLq;
                    game.Renderer.LightingEnabled = spotLq > 0;
                    if (game.Post != null) game.Post.Quality = spotLq;
                    sim.PowerDirty = true;
                }
                yield return Wait(2f);
                int doorArg = Array.IndexOf(sa, "-sfopendoors");
                if (doorArg >= 0)
                {
                    // -sfopendoors SECONDS: open the doors and shutters around, take the picture that long after (mid-swing)
                    float after = float.Parse(sa[doorArg + 1], System.Globalization.CultureInfo.InvariantCulture);
                    foreach (DoorState d in sim.Map.Doors)
                        if (Mathf.Abs(d.Info.x - sim.Player.Position.x) < 14f && Mathf.Abs(d.Info.y - sim.Player.Position.y) < 9f) { d.Open = !d.Open || d.ButtonOnly ? !d.Open : d.Open; d.CloseTimer = 30f; d.Anim = d.Open ? 0f : 1f; }
                    yield return Wait(after);
                }
                int closetArg = Array.IndexOf(sa, "-sfopenclosets");
                if (closetArg >= 0)
                {
                    // -sfopenclosets SECONDS: open every other closet around (the rest stay shut), picture that long after
                    float after = float.Parse(sa[closetArg + 1], System.Globalization.CultureInfo.InvariantCulture);
                    int n = 0;
                    foreach (Machine m in sim.Machines)
                        if (m.Cls == "closet" && Mathf.Abs(m.X - sim.Player.Position.x) < 14f && Mathf.Abs(m.Y - sim.Player.Position.y) < 9f && (n++ % 2 == 0)) m.Opened = true;
                    yield return Wait(after);
                }
                if (Array.IndexOf(sa, "-sfwardrobe") >= 0) { game.UI.MinimalHud = false; game.UI.SetWardrobe(true, true); sim.PlayerSpeaks("Проверка: облачко следует за мной"); yield return Wait(0.8f); }   // -sfwardrobe: the clothing panel open
                if (Array.IndexOf(sa, "-sfrnd") >= 0)
                {
                    // -sfrnd: the R&D console's tech map, a few nodes researched, one selected
                    Machine rc = sim.MachinesOf("rnd_console").Count > 0 ? sim.MachinesOf("rnd_console")[0] : null;
                    if (rc != null)
                    {
                        sim.Player.Position = rc.Center + new Vector2(0f, -1f);
                        sim.ResearchPoints += 60000f;
                        int rndDone = 0;
                        foreach (TechNode tn in ContentDB.Instance.Nodes) if (rndDone < 9 && sim.CanResearch(tn) && sim.Research(tn, sim.Player)) rndDone++;
                        game.UI.MinimalHud = false;
                        game.UI.OpenMachine(rc);
                        yield return Wait(1.2f);
                    }
                }
                if (Array.IndexOf(sa, "-sfmeteors") >= 0)
                {
                    // -sfmeteors: five BM meteors streak past the player and a wrench is thrown; the picture is mid-flight
                    string[] kinds = { "big", "flaming", "irradiated", "medium", "dust" };
                    Vector2 pp = sim.Player.Position;
                    for (int mk = 0; mk < kinds.Length; mk++)
                        sim.LaunchMeteor(kinds[mk], pp + new Vector2(-4.5f - mk * 0.4f, 3.2f - mk * 1.3f), new Int2((int)pp.x + 9, (int)pp.y + 1 - mk * 2));
                    yield return Wait(0.12f);
                    ItemEntity wrench = sim.SpawnItem("/obj/item/wrench", pp);
                    if (wrench != null) { sim.Give(sim.Player, wrench); sim.Throw(sim.Player, pp + new Vector2(5f, 1.5f)); }
                    yield return Wait(0.1f);
                }
                if (Array.IndexOf(sa, "-sflevels") >= 0)
                {
                    // -sflevels: the isolated levels and a space sector with this shift's ruin, one picture each, then quit
                    sim.GodMode = true;
                    foreach (string pt in new[] { "centcom", "tdome_admin", "arena", "lavaland", "xenoarch" })
                    {
                        Vector2 at;
                        if (!sim.LevelPoint(pt, out at)) continue;
                        sim.Teleport(sim.Player, at);
                        yield return Wait(1.6f);
                        yield return Shot("level_" + pt);
                    }
                    foreach (StationSector sec in sim.Map.File.sectors)
                    {
                        ShuttleCraft ruin;
                        if (sec.kind != "space" || !sim.SectorRuin.TryGetValue(sec, out ruin)) continue;
                        sim.Player.Position = ruin.Center + new Vector2(0f, -3f);
                        yield return Wait(1.6f);
                        yield return Shot("sector_ruin");
                        break;
                    }
                    // a run through bluespace on the lavaland shuttle: engines warming, the jump from inside, the outpost
                    ShuttleCraft lsh = sim.ShuttleOfKind("mining_common");
                    if (lsh != null)
                    {
                        // by a click on the shuttle's own console, the way a player does it
                        int con = lsh.Objects.Find(ko => sim.Map.File.objects[ko].type == "/obj/machinery/computer/shuttle/mining/common");
                        Int2 cc = con >= 0 ? new Int2(sim.Map.File.objects[con].x, sim.Map.File.objects[con].y) : new Int2((int)lsh.Center.x, (int)lsh.Center.y);
                        Int2 stand = cc;
                        foreach (Int2 nd in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
                            if (!sim.Map.IsSolid(cc.x + nd.x, cc.y + nd.y) && lsh.CellSet.Contains(sim.Map.Index(cc.x + nd.x, cc.y + nd.y))) { stand = new Int2(cc.x + nd.x, cc.y + nd.y); break; }
                        sim.Teleport(sim.Player, new Vector2(stand.x + 0.5f, stand.y + 0.5f));
                        Log("console click at " + cc + ": " + game.ClickShuttleConsole(cc));
                        yield return Wait(0.6f);
                        yield return Shot("console_window");
                        // the window's button for the xenoarch outpost
                        ShuttleCraft outpost = sim.Route(lsh).Find(o => o.Id.Contains("xenoarch"));
                        Log("fly: " + sim.FlyTo(sim.Player, outpost) + " mode " + lsh.Mode);
                        yield return Wait(2.5f);
                        yield return Shot("jump_ignite");
                        yield return Wait(3.4f);
                        yield return Shot("jump_leaving");   // the dash into the jump: the player aboard the flying copy
                        yield return Wait(4.6f);
                        yield return Shot("jump_bluespace");
                        yield return Wait(14f);
                        yield return Shot("jump_exit");
                        yield return Wait(4f);
                        yield return Shot("jump_docked");
                        // the station's dock it left: plating, not a hole; and the mining shuttle at Lavaland's mining station
                        sim.Teleport(sim.Player, lsh.Center + new Vector2(0f, -4f));
                        yield return Wait(1.2f);
                        yield return Shot("dock_left");
                        ShuttleCraft mine = sim.Shuttles.Find(o => o.Id == "mining_away");
                        if (mine != null)
                        {
                            sim.Teleport(sim.Player, mine.Center + new Vector2(0f, -5f));
                            yield return Wait(1.6f);
                            yield return Shot("lavaland_mine");
                        }
                        // the fauna: a goliath on Lavaland, Ian on the station
                        foreach (string ft in new[] { "/goliath/beast", "/corgi/Ian", "/hostile/carp" })
                        {
                            Creature fc = sim.Creatures.Find(o => o.Kind == "fauna" && o.Type.EndsWith(ft) && !o.Dead);
                            if (fc == null) continue;
                            sim.Teleport(sim.Player, fc.Position + new Vector2(-2.5f, -1.5f));
                            sim.Rejuvenate(sim.Player);
                            yield return Wait(1.4f);
                            yield return Shot("fauna_" + ft.Substring(ft.LastIndexOf('/') + 1).ToLower());
                        }
                    }
                    Application.Quit();
                    yield break;
                }
                if (Array.IndexOf(sa, "-sfareas") >= 0)
                {
                    // -sfareas: the areas over the map (StrongDMM Show Area), the admin panel's map and command tabs
                    StationUI.ShowAreas = true;
                    yield return Wait(1.2f);
                    yield return Shot("areas_overlay");
                    game.UI.ToggleAdmin();
                    game.UI.OpenAdminTab(10);
                    yield return Wait(0.8f);
                    yield return Shot("admin_map");
                    game.UI.OpenAdminTab(9);
                    yield return Wait(0.8f);
                    yield return Shot("admin_commands");
                    Application.Quit();
                    yield break;
                }
                if (Array.IndexOf(sa, "-sfshuttle") >= 0)
                {
                    // -sfshuttle: the emergency shuttle flies in, docks, and leaves with the pods: pictures of each, then quit
                    ShuttleCraft em = sim.ShuttleOfKind("emergency");
                    if (em != null)
                    {
                        sim.Player.Position = new Vector2(em.Info.portX - 3.5f, em.Info.portY + 0.5f);
                        sim.Shuttle = ShuttleState.Called;
                        sim.ShuttleTimer = 7f;
                        yield return Wait(4.4f);
                        yield return Shot("shuttle_approach");
                        yield return Wait(3.8f);
                        yield return Shot("shuttle_docked");
                        // aboard for the launch: the camera rides along to the jump
                        Int2 seat = sim.SeatAboard(em);
                        sim.Teleport(sim.Player, new Vector2(seat.x + 0.5f, seat.y + 0.5f));
                        sim.ShuttleTimer = 1f;
                        yield return Wait(2.4f);
                        yield return Shot("shuttle_leaving");
                        yield return Wait(1.9f);
                        yield return Shot("shuttle_jump");
                        yield return Wait(3.5f);
                        yield return Shot("shift_end");
                    }
                    Application.Quit();
                    yield break;
                }
                yield return Shot("spot");
                Application.Quit();
                yield break;
            }
            yield return Shot("04_station");
            yield return BuildingDemo();
            yield return AdminDemo();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-sfadminonly") >= 0) { Application.Quit(); yield break; }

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
                foreach (string part in StationSim.BorgParts) sim.SpawnItem(part, fab.Center + new Vector2(0.5f, -0.6f));
                game.UI.OpenMachine(fab);
                yield return Wait(0.4f);
                Click("Сборка");
                yield return Wait(0.4f);
                yield return Shot("07_assembly");
                int borgs = sim.Crew.FindAll(c => c.IsSilicon).Count;
                string err = sim.BuildBorgByHand(sim.Player, sim.FindBorgParts(null, fab.Center));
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

            // Interaction menu on the nearest bot
            CrewMember near = sim.Nearest(sim.Player, 30f, false);
            if (near != null)
            {
                near.Position = sim.Player.Position + new Vector2(1f, 0f);
                yield return Wait(0.3f);
                game.UI.OpenInteraction(near);
                yield return Wait(0.4f);
                yield return Shot("11_interaction");
                game.UI.CloseInteraction();

                // A fist fight up close: swings, flinches, the fall into crit and the darker body.
                CrewMember victim = sim.Nearest(near, 40f, false);
                if (victim != null && victim != sim.Player)
                {
                    victim.Position = near.Position + new Vector2(1f, 0f);
                    sim.Player.Position = near.Position + new Vector2(0.5f, -1.6f);
                    float oldScale = game.CameraRig.PixelScale;
                    game.CameraRig.PixelScale = Mathf.Min(5f, oldScale + 1f);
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
