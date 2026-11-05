using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The network side of the interface: the «Сетевая игра» menu panel, the host's replay of a client's clicks in that
    /// client's copy of the HUD, the client's capture of its own interface events, and a small status badge.
    /// </summary>
    public partial class StationUI
    {
        float netScale, netW, netH;
        public static int NetDebug;   // > 0: log that many replayed interface events
        /// <summary>Where Toast messages go instead of this screen (a remote player's copy on the host; a client's own).</summary>
        public Action<string> ToastSink;
        public Machine OpenMachineNow { get { return openMachine; } }
        string netPortText, netIpText;
        List<string> netMyIps;

        /// <summary>A message from the host: shown even though local ones are muted on a client.</summary>
        public void NetToast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            toast = text;
            toastUntil = Time.unscaledTime + 3f;
        }

        /// <summary>First thing in OnGUI: the host runs its remote players' queued clicks; a client records its own.</summary>
        void NetGuiHook()
        {
            if (game == null || !enabled) return;
            if (game.NetRole == NetRole.Host) { game.NetReplayGui(); return; }
            if (game.NetRole != NetRole.Client || game.Phase != GamePhase.Playing) return;
            Event e = Event.current;
            if (e.type != EventType.MouseDown && e.type != EventType.MouseUp && e.type != EventType.MouseDrag && e.type != EventType.ScrollWheel) return;
            GuiEvt g = new GuiEvt { Type = e.type, Pos = e.mousePosition, Delta = e.delta, Button = e.button, Clicks = e.clickCount, Mods = e.modifiers, Scale = Scale, W = W, H = H };
            game.NetSendGui(g, this);
        }

        /// <summary>Host: one event of a remote player, run through their HUD at their screen size and scale.</summary>
        public void RemoteEvent(GuiEvt e)
        {
            if (theme == null) theme = new UITheme();
            Event saved = Event.current;
            Matrix4x4 m = GUI.matrix;
            netScale = e.Scale > 0f ? e.Scale : 1f;
            netW = e.W; netH = e.H;
            Event ev = new Event();
            ev.type = e.Type;
            ev.mousePosition = e.Pos / netScale;   // in interface units: the matrix is set before this event becomes current
            ev.delta = e.Delta;
            ev.button = e.Button;
            ev.clickCount = e.Clicks;
            ev.modifiers = e.Mods;
            try
            {
                GUI.matrix = Matrix4x4.Scale(new Vector3(netScale, netScale, 1f));
                Event.current = ev;
                Vector2 seen = Event.current.mousePosition;
                int hot0 = GUIUtility.hotControl;
                if (game.Phase == GamePhase.Playing) DrawHud();
                if (NetDebug > 0) { NetDebug--; Debug.Log("STARFORGE NET gui " + e.Type + " raw " + e.Pos + " seen " + seen + " scale " + netScale + " W " + netW + " H " + netH + " hot " + hot0 + "->" + GUIUtility.hotControl + " used " + (Event.current.type == EventType.Used)); }
            }
            finally
            {
                GUI.matrix = m;
                Event.current = saved;
                netScale = 0f;
            }
        }

        /// <summary>Self-test: an interface click at a point given in interface units, as a client would capture it.</summary>
        public GuiEvt NetDemoEvent(EventType t, Vector2 guiPos)
        {
            return new GuiEvt { Type = t, Pos = guiPos * Scale, Button = 0, Clicks = 1, Scale = Scale, W = W, H = H };
        }

        /// <summary>The centre of an intent button in the HUD (DrawCluster).</summary>
        public Vector2 IntentCenter(int i)
        {
            Rect r = new Rect(W - ClusterWidth - 10f, H - 296f, ClusterWidth, 286f);
            const float it = 62f;
            return new Vector2(r.x + 10f + (i % 2) * (it + 6f) + it * 0.5f, r.y + 10f + (i / 2) * (it + 6f) + it * 0.5f);
        }

        void DrawNetBadge()
        {
            if (game.NetRole == NetRole.None) return;
            string s;
            if (game.NetRole == NetRole.Host)
            {
                s = "СЕРВЕР · игроков: " + (game.Remotes.Count + 1);
                if (netMyIps == null) netMyIps = NetListener.LocalAddresses();
                if (netMyIps.Count > 0) s += " · " + string.Join(", ", netMyIps.ToArray()) + ":" + game.NetPortNumber;
            }
            else s = "СЕТЬ · подключено к " + game.NetJoinAddress;
            GUIStyle st = new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(W - 620, H - 22, 610, 18), UITheme.Colored(s, UITheme.Teal), st);
        }

        void PanelNetwork(Rect c, Color acc)
        {
            if (netPortText == null) netPortText = game.NetPortNumber.ToString();
            if (netIpText == null) netIpText = PlayerPrefs.GetString("sf.net.ip", "127.0.0.1");
            if (netMyIps == null) netMyIps = NetListener.LocalAddresses();
            float y = c.y;
            GUI.Label(new Rect(c.x, y, c.width, 58), "Совместная смена по локальной сети или через виртуальную (Radmin VPN, Hamachi, ZeroTier): один игрок создаёт сервер, остальные подключаются по его IP. Персонаж — из редактора, должность выбирается дальше.", holoLabel);
            y += 64;
            CharacterCard(new Rect(c.x, y, c.width, 96), game.Profile, acc, 0);
            y += 108;
            GUI.Label(new Rect(c.x, y, 120, 26), UITheme.Colored("ПОРТ", UITheme.Dim), holoSmall);
            netPortText = GUI.TextField(new Rect(c.x + 120, y, 120, 26), netPortText, 5, theme.Field);
            int port;
            if (int.TryParse(netPortText, out port) && port > 0 && port < 65536) game.NetPortNumber = port;
            y += 34;
            GUI.Label(new Rect(c.x, y, c.width, 20), UITheme.Colored("Ваши адреса: " + (netMyIps.Count > 0 ? string.Join(", ", netMyIps.ToArray()) : "—") + "  (в Radmin VPN — адрес 26.x.x.x)", UITheme.Dim), holoSmall);
            y += 28;
            float bw = (c.width - 12) * 0.5f;
            if (HoloButton("net.host", new Rect(c.x, y, bw, 46), "СОЗДАТЬ СЕРВЕР  ▸", acc))
            {
                game.NetHostPending = true;
                game.NetJoinPending = false;
                game.Settings.Save();
                StartTransition(() => game.Phase = GamePhase.Jobs);
            }
            y += 58;
            GUI.Label(new Rect(c.x, y, 120, 26), UITheme.Colored("IP ХОСТА", UITheme.Dim), holoSmall);
            netIpText = GUI.TextField(new Rect(c.x + 120, y, c.width - 120, 26), netIpText, 64, theme.Field);
            y += 34;
            if (HoloButton("net.join", new Rect(c.x, y, bw, 46), "ПОДКЛЮЧИТЬСЯ  ▸", acc))
            {
                game.NetJoinPending = true;
                game.NetHostPending = false;
                game.NetJoinAddress = netIpText.Trim();
                PlayerPrefs.SetString("sf.net.ip", game.NetJoinAddress);
                PlayerPrefs.Save();
                StartTransition(() => game.Phase = GamePhase.Jobs);
            }
            y += 56;
            string st = !string.IsNullOrEmpty(game.NetStatus) ? game.NetStatus : "";
            if (st.Length > 0) GUI.Label(new Rect(c.x, y, c.width, 40), UITheme.Colored(st, UITheme.Amber), holoSmall);
        }
    }
}
