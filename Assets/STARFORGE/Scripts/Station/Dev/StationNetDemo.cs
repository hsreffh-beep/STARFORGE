using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Self-test of network play, started from the command line: <c>-sfnet host</c> opens a shift and waits for a player;
    /// <c>-sfnet join 127.0.0.1</c> joins it and plays a short script (walk, say something, open a door, pick up an item),
    /// logging what each side sees. <c>-sfnetshot DIR</c> saves screenshots, <c>-sfnettime S</c> how long to stay.
    /// </summary>
    public class StationNetDemo : MonoBehaviour
    {
        StationGame game;
        string role, address, shotDir;
        float stay = 40f;

        public static void AttachIfRequested(StationGame game)
        {
            string[] a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, "-sfnet");
            if (i < 0 || i + 1 >= a.Length) return;
            HangWatch.Start();
            StationNetDemo d = game.gameObject.AddComponent<StationNetDemo>();
            d.game = game;
            d.role = a[i + 1];
            d.address = i + 2 < a.Length && !a[i + 2].StartsWith("-") ? a[i + 2] : "127.0.0.1";
            int s = Array.IndexOf(a, "-sfnetshot");
            d.shotDir = s >= 0 && s + 1 < a.Length ? a[s + 1] : null;
            int t = Array.IndexOf(a, "-sfnettime");
            if (t >= 0 && t + 1 < a.Length) float.TryParse(a[t + 1], out d.stay);
            d.StartCoroutine(d.Run());
        }

        static void Log(string s) { Debug.Log("STARFORGE NETDEMO: " + s); }
        void OnDisable() { Log(role + " demo disabled (active " + gameObject.activeInHierarchy + ")"); }
        void OnDestroy() { Log(role + " demo destroyed"); }

        IEnumerator Shot(string name)
        {
            if (shotDir == null) yield break;
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, name + ".png"));
            { float tw = Time.realtimeSinceStartup + (0.5f); while (Time.realtimeSinceStartup < tw) yield return null; }
        }

        IEnumerator Run()
        {
            { float tw = Time.realtimeSinceStartup + (1f); while (Time.realtimeSinceStartup < tw) yield return null; }
            game.SelectedJob = game.Catalog.Job(role == "host" ? "captain" : "engineer") ?? game.Catalog.Job("assistant");
            game.Profile = game.Profile.Clone();
            game.Profile.name = role == "host" ? "Хост Хостов" : "Клиент Клиентов";
            if (role == "host") { game.BotCount = 0; game.NetHostPending = true; game.StartShift(saveProfile: false); }
            else { game.NetJoinPending = true; game.NetJoinAddress = address; game.StartShift(saveProfile: false); }
            float until = Time.realtimeSinceStartup + 120f;   // a client loads the whole map first
            while (game.Phase != GamePhase.Playing && Time.realtimeSinceStartup < until) yield return null;
            Log(role + " playing=" + (game.Phase == GamePhase.Playing) + " role=" + game.NetRole + " status=" + game.NetStatus);
            if (game.Phase != GamePhase.Playing) { Application.Quit(); yield break; }
            if (role == "host") yield return HostRun();
            else yield return ClientRun();
            Application.Quit();
        }

        IEnumerator HostRun()
        {
            float end = Time.realtimeSinceStartup + stay;
            int seen = 0;
            while (Time.realtimeSinceStartup < end)
            {
                { float tw = Time.realtimeSinceStartup + (2f); while (Time.realtimeSinceStartup < tw) yield return null; }
                foreach (RemotePlayer rp in game.Remotes)
                    Log("host sees " + rp.Name + " crew " + rp.Crew.Id + " intent " + rp.Crew.Intent + " at " + rp.Crew.Position.ToString("F2") + " hands " + (rp.Crew.Hands[0] != null ? rp.Crew.Hands[0].Def.name : "-") + "/" + (rp.Crew.Hands[1] != null ? rp.Crew.Hands[1].Def.name : "-")
                        + " sent " + rp.Peer.BytesOut + " recv " + rp.Peer.BytesIn);
                if (game.Remotes.Count > 0 && seen == 0) { seen = 1; yield return Shot("net_host"); }
                else if (game.Remotes.Count > 0 && seen == 1 && game.Sim.Radio.Log.Exists(m => m.Text != null && m.Text.Contains("Привет со второго компьютера!")))
                {
                    seen = 2;  // the client has finished walking and sent its chat message
                    CrewMember rc = game.Remotes[0].Crew;
                    Vector2 at = rc.Position;
                    foreach (Vector2 dv in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                        if (game.Sim.Map.Passable(Mathf.FloorToInt(rc.Position.x + dv.x), Mathf.FloorToInt(rc.Position.y + dv.y), null)) { at = rc.Position + dv; break; }
                    ItemEntity wr = game.Sim.SpawnItem("/obj/item/wrench", at);
                    Log("host put a wrench #" + (wr != null ? wr.Id : 0) + " at " + at.ToString("F2"));
                }
            }
            foreach (ChatMessage m in game.Sim.Radio.Log) if (m.Local) Log("host chat: " + m.Speaker + ": " + m.Text);
            yield return Shot("net_host_end");
        }

        IEnumerator ClientRun()
        {
            StationSim sim = game.Sim;
            CrewMember me = sim.Player;
            Log("client crew " + me.Id + " " + me.Name + " at " + me.Position.ToString("F2") + " crew " + sim.Crew.Count + " items " + sim.Items.Count + " hands " + (me.Hands[0] != null ? me.Hands[0].Def.name : "-"));
            { float tw = Time.realtimeSinceStartup + (1.5f); while (Time.realtimeSinceStartup < tw) yield return null; }
            yield return Shot("net_client_start");
            // walk: a few seconds to the right, then up, as held keys
            Vector2 p0 = me.Position;
            yield return Walk("right", 1.2f);
            yield return Walk("down", 0.8f);
            { float tw = Time.realtimeSinceStartup + (1f); while (Time.realtimeSinceStartup < tw) yield return null; }
            Log("client walked " + p0.ToString("F2") + " -> " + me.Position.ToString("F2"));
            // say something
            game.NetSendChat("Привет со второго компьютера!");
            { float tw = Time.realtimeSinceStartup + (1f); while (Time.realtimeSinceStartup < tw) yield return null; }
            // pick up the wrench the host puts at this player's feet
            ItemEntity it = null;
            float wait = Time.realtimeSinceStartup + 15f;
            while (it == null && Time.realtimeSinceStartup < wait) { it = sim.NearestFloorItem(me.Position, 1.6f, d => d.type == "/obj/item/wrench"); { float tw = Time.realtimeSinceStartup + (0.3f); while (Time.realtimeSinceStartup < tw) yield return null; } }
            if (it != null)
            {
                Log("client goes for " + it.Def.name + " #" + it.Id + " at " + it.Pos.ToString("F2"));
                game.NetDemoClick(it.Pos, 0);
                { float tw = Time.realtimeSinceStartup + (1.5f); while (Time.realtimeSinceStartup < tw) yield return null; }
                Log("client hands after click: " + (me.Hands[0] != null ? me.Hands[0].Def.name + "#" + me.Hands[0].Id : "-") + " / " + (me.Hands[1] != null ? me.Hands[1].Def.name + "#" + me.Hands[1].Id : "-") + " item holder " + (it.Holder != null ? it.Holder.Name : "none"));
            }
            else Debug.LogError("STARFORGE NETDEMO: expected wrench not found");
            yield return Shot("net_client_mid");
            // an interface click: the «harm» intent button of the HUD, replayed in the host's copy of this HUD
            Vector2 ic = game.UI.IntentCenter(3);
            game.NetSendGui(game.UI.NetDemoEvent(EventType.MouseDown, ic), game.UI);
            game.NetSendGui(game.UI.NetDemoEvent(EventType.MouseUp, ic), game.UI);
            { float tw = Time.realtimeSinceStartup + (1.5f); while (Time.realtimeSinceStartup < tw) yield return null; }
            Log("client intent after HUD click: " + me.Intent);
            float end = Time.realtimeSinceStartup + Mathf.Max(5f, stay - 20f);
            while (Time.realtimeSinceStartup < end) { float tw = Time.realtimeSinceStartup + (1f); while (Time.realtimeSinceStartup < tw) yield return null; }
            int local = 0, sys = 0;
            foreach (ChatMessage m in sim.Radio.Log) { if (m.Local) local++; if (m.System) sys++; }
            Log("client network: " + game.NetStatus);
            Log("client log: local " + local + " system " + sys + " last: " + (sim.Radio.Log.Count > 0 ? sim.Radio.Log[sim.Radio.Log.Count - 1].Text : "-"));
            Log("client crew " + sim.Crew.Count + " items " + sim.Items.Count + " at " + me.Position.ToString("F2"));
            yield return Shot("net_client_end");
        }

        IEnumerator Walk(string dir, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) { game.NetDemoHold(dir); yield return null; }
            game.NetDemoHold(null);
        }

        IEnumerator GoTo(Vector2 target, float maxSeconds)
        {
            CrewMember me = game.Sim.Player;
            float end = Time.realtimeSinceStartup + maxSeconds;
            while (Time.realtimeSinceStartup < end && (target - me.Position).magnitude > 0.9f)
            {
                Vector2 d = target - me.Position;
                game.NetDemoHold(Mathf.Abs(d.x) > Mathf.Abs(d.y) ? (d.x > 0 ? "right" : "left") : (d.y > 0 ? "up" : "down"));
                yield return null;
            }
            game.NetDemoHold(null);
        }
    }
}
