using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class TcommsDef { public string type, kind, id, network; public string[] autolinkers = new string[0]; public int[] freq = new int[0]; public bool longRange; }
    [Serializable] public class TcommsChannel { public string name; public int freq; }
    [Serializable] class TcommsFile { public TcommsDef[] machines = new TcommsDef[0]; public TcommsChannel[] channels = new TcommsChannel[0]; }

    /// <summary>One telecommunications machine of the map (BM /obj/machinery/telecomms).</summary>
    public class TcommsNode
    {
        public Machine M;
        public TcommsDef Def;
        public string Id, Network;
        public readonly List<TcommsNode> Links = new List<TcommsNode>();
        public readonly List<int> Freq = new List<int>();
        public bool Toggled = true;
        public float EmpTimer;
        public int Traffic;
        public readonly List<string> Log = new List<string>();   // servers: the last messages (BM log_entries)
        public StationSector Sector;
        public string Kind { get { return Def.kind; } }
    }

    /// <summary>A radio signal on its way through the network (BM datum/signal/subspace).</summary>
    public class TcommsSignal
    {
        public int Freq;
        public float Compression;            // BM: rand(35, 65) from a headset; the processor makes it 0
        public bool Done;                    // a broadcaster sent it out
        public readonly HashSet<StationSector> Levels = new HashSet<StationSector>();
        public StationSector From;
        public string ServerLog;
        public int Depth;
        public TcommsSignal Root;            // the headset's own signal: what reaches a broadcaster is reported to it
        public TcommsSignal Copy() { return new TcommsSignal { Freq = Freq, Compression = Compression, From = From, Depth = Depth, ServerLog = ServerLog, Root = Root ?? this }; }
    }

    /// <summary>
    /// BM telecommunications (code/game/machinery/telecomms): a headset's words reach the others only through the
    /// station's machines. A receiver (listening to the frequency, on the speaker's level or reached through a hub's
    /// relays) passes the signal to the hub, else to a bus; the hub hands it to the buses; a bus sends it through its
    /// processor (which decompresses it; without one the words come out as gibberish, BM Gibberish(compression + 40))
    /// and on to the channel's server (logged, at most 400 entries), the hub and the broadcasters; the broadcaster sends
    /// it out on its level, a relay on its own. Machines link at round start by shared autolinkers (within 20 tiles on
    /// one level; hubs and relays at any range); each needs power and must be switched on. A multitool links machines.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<TcommsNode> Telecomms = new List<TcommsNode>();
        Dictionary<string, TcommsDef> tcommsDefs;
        Dictionary<string, int> channelFreq;
        public TcommsNode TcommsBuffer;   // the multitool's buffer (BM multitool buffer)

        void InitTelecomms()
        {
            TextAsset t = Resources.Load<TextAsset>("Data/telecomms");
            if (t == null) return;
            TcommsFile f = JsonUtility.FromJson<TcommsFile>(t.text);
            tcommsDefs = new Dictionary<string, TcommsDef>();
            foreach (TcommsDef d in f.machines) tcommsDefs[d.type] = d;
            channelFreq = new Dictionary<string, int>();
            foreach (TcommsChannel c in f.channels) channelFreq[c.name] = c.freq;
            StationFile file = Map.File;
            for (int k = 0; k < file.objects.Length; k++)
            {
                StationObject o = file.objects[k];
                if (o.type == null || !o.type.StartsWith("/obj/machinery/telecomms/")) continue;
                TcommsDef def = TcommsDefOf(o.type);
                if (def == null) continue;
                Machine m = machinesByClass("tcomms").Find(x => x.ObjIndex == k);
                if (m == null)
                {
                    StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = "tcomms", type = o.type, name = o.name, obj = k, dir = o.dir };
                    m = new Machine { Cls = "tcomms", Type = o.type, X = o.x, Y = o.y, Name = o.name, Info = sm, ObjIndex = k, On = true };
                    m.Area = file.area[Map.Index(o.x, o.y)];
                    RegisterMachine(m);
                }
                AddTcommsNode(m, def);
            }
            foreach (TcommsNode n in Telecomms) AutolinkTcomms(n);
        }

        TcommsDef TcommsDefOf(string type)
        {
            if (tcommsDefs == null) return null;
            for (string t = type; t.Length > "/obj/machinery/telecomms".Length; t = t.Substring(0, t.LastIndexOf('/')))
            {
                TcommsDef d;
                if (tcommsDefs.TryGetValue(t, out d)) return d;
            }
            return null;
        }

        TcommsNode AddTcommsNode(Machine m, TcommsDef def)
        {
            TcommsNode n = new TcommsNode { M = m, Def = def, Id = def.id, Network = def.network, Sector = SectorAt(new Vector2(m.X + 0.5f, m.Y + 0.5f)) ?? StationSectorOf() };
            n.Freq.AddRange(def.freq);
            Telecomms.Add(n);
            return n;
        }

        /// <summary>BM LateInitialize/add_link: shared autolinkers, the same network, 20 tiles on one level (hub, relay: any).</summary>
        void AutolinkTcomms(TcommsNode a)
        {
            foreach (TcommsNode b in Telecomms)
            {
                if (a == b || a.Network != b.Network) continue;
                bool near = Mathf.Abs(a.M.X - b.M.X) <= 20 && Mathf.Abs(a.M.Y - b.M.Y) <= 20;
                bool range = (a.Sector == b.Sector && (near || a.Def.longRange || b.Def.longRange)) || (a.Def.longRange && b.Def.longRange);
                if (!range) continue;
                bool shared = false;
                foreach (string x in a.Def.autolinkers) if (Array.IndexOf(b.Def.autolinkers, x) >= 0) { shared = true; break; }
                if (!shared) continue;
                if (!a.Links.Contains(b)) a.Links.Add(b);
                if (!b.Links.Contains(a)) b.Links.Add(a);
            }
        }

        /// <summary>BM update_power: on when toggled, not broken, powered, not EMPed, still standing.</summary>
        public bool TcommsOn(TcommsNode n)
        {
            if (n == null || !n.Toggled || n.EmpTimer > 0f || n.M.Broken || !Machines.Contains(n.M)) return false;
            if (n.M.ObjIndex >= 0 && Map.Removed[n.M.ObjIndex]) return false;
            return Powered(n.M);
        }

        public TcommsNode TcommsOf(Machine m) { return Telecomms.Find(n => n.M == m); }

        bool Listening(TcommsNode n, TcommsSignal s) { return n.Freq.Count == 0 || n.Freq.Contains(s.Freq); }

        /// <summary>BM relay_information: to the linked machines of a kind that are on, on the same level unless long range.</summary>
        int TcommsRelay(TcommsNode from, TcommsSignal s, string kind, bool copy)
        {
            if (s.Depth >= 48) return 0;   // TELECOMMS_RELAY_MAX_DEPTH: circular links
            s.Depth++;
            int sent = 0;
            foreach (TcommsNode n in from.Links.ToArray())
            {
                if (kind != null && n.Kind != kind) continue;
                if (!TcommsOn(n)) continue;
                if (n.Sector != from.Sector && !from.Def.longRange && !n.Def.longRange) continue;
                if (sent >= 20) break;
                sent++;
                if (Listening(n, s)) n.Traffic++;
                TcommsReceive(n, copy ? s.Copy() : s, from);
            }
            s.Depth--;
            return sent;
        }

        /// <summary>BM receive_information of each machine.</summary>
        void TcommsReceive(TcommsNode n, TcommsSignal s, TcommsNode from)
        {
            switch (n.Kind)
            {
                case "hub":
                    if (!Listening(n, s)) return;
                    if (from != null && from.Kind == "receiver") TcommsRelay(n, s, "bus", true);
                    else { TcommsRelay(n, s, "relay", false); TcommsRelay(n, s, "broadcaster", false); }
                    break;
                case "bus":
                    if (!Listening(n, s)) return;
                    if (from == null || (from.Kind != "processor" && from != n))
                        if (TcommsRelay(n, s, "processor", false) > 0) return;
                    if (TcommsRelay(n, s, "server", false) > 0) return;
                    if (TcommsRelay(n, s, "hub", false) > 0) return;
                    TcommsRelay(n, s, "broadcaster", false);
                    break;
                case "processor":
                    if (!Listening(n, s)) return;
                    if (s.Compression > 0f) s.Compression = 0f;   // uncompress the subspace signal
                    if (from != null && from.Kind == "bus") TcommsReceive(from, s, n);   // straight back to its bus
                    else TcommsRelay(n, s, "server", false);
                    break;
                case "server":
                    if (!Listening(n, s)) return;
                    if (s.ServerLog != null)
                    {
                        n.Log.Add(s.Compression > 0f ? "[повреждённый файл] " + Gibberish(s.ServerLog, s.Compression + 50f) : s.ServerLog);
                        if (n.Log.Count > 400) n.Log.RemoveAt(0);
                    }
                    if (TcommsRelay(n, s, "hub", false) == 0) TcommsRelay(n, s, "broadcaster", false);
                    break;
                case "broadcaster":
                {
                    TcommsSignal root = s.Root ?? s;
                    root.Compression = root.Done ? Mathf.Min(root.Compression, s.Compression) : s.Compression;
                    root.Done = true;
                    if (n.Sector != null) root.Levels.Add(n.Sector);
                    if (root.From != null) root.Levels.Add(root.From);
                    break;
                }
                case "relay":
                {
                    TcommsSignal root = s.Root ?? s;
                    if (n.Sector != null) root.Levels.Add(n.Sector);
                    break;
                }
            }
        }

        public int ChannelFrequency(string channel)
        {
            int f;
            return channel != null && channelFreq != null && channelFreq.TryGetValue(channel, out f) ? f : 1459;
        }

        /// <summary>A headset's message on a channel, from a place: is it broadcast, and how garbled (0 = clear).</summary>
        public TcommsSignal TcommsSend(int freq, Vector2 from, string logLine)
        {
            TcommsSignal s = new TcommsSignal { Freq = freq, Compression = 35f + (float)rng.NextDouble() * 30f, From = SectorAt(from), ServerLog = logLine };
            if (s.From == null) s.From = StationSectorOf();   // open space around the station is the station's level
            // BM receiver check_receive_level: on the speaker's level, or a relay of a linked hub is there
            foreach (TcommsNode r in Telecomms)
            {
                if (r.Kind != "receiver" || !TcommsOn(r) || !Listening(r, s)) continue;
                bool hears = r.Sector == s.From;
                if (!hears)
                    foreach (TcommsNode h in r.Links)
                        if (h.Kind == "hub") foreach (TcommsNode rl in h.Links) if (rl.Kind == "relay" && TcommsOn(rl) && rl.Sector == s.From) hears = true;
                if (!hears) continue;
                TcommsSignal copy = s.Copy();   // its Root is s: a broadcaster that sends any copy marks s done
                if (TcommsRelay(r, copy, "hub", false) == 0) TcommsRelay(r, copy, "bus", false);
            }
            return s;
        }

        /// <summary>BM Gibberish(text, chance): each letter has chance % to become a random symbol.</summary>
        public string Gibberish(string text, float chance)
        {
            const string junk = "#$%&*@!?~^+=<>/\\|";
            char[] cs = text.ToCharArray();
            for (int i = 0; i < cs.Length; i++)
                if (cs[i] != ' ' && rng.NextDouble() * 100.0 < chance) cs[i] = junk[rng.Next(junk.Length)];
            return new string(cs);
        }

        /// <summary>Is there a telecommunications network at all? A map without one keeps the old always-on radio.</summary>
        public bool HasTelecomms { get { return Telecomms.Count > 0; } }

        StationSector StationSectorOf()
        {
            if (Map.File.sectors == null) return null;
            foreach (StationSector s in Map.File.sectors) if (s.kind == "station") return s;
            return null;
        }

        void TickTelecomms(float dt)
        {
            foreach (TcommsNode n in Telecomms)
            {
                if (n.EmpTimer > 0f) n.EmpTimer -= dt;
                if (n.Traffic > 0) n.Traffic = Mathf.Max(0, n.Traffic - 5);
            }
        }

        // ------------------------------------------------------------ the multitool interface (BM machine_interactions)

        public string TcommsToggle(TcommsNode n) { n.Toggled = !n.Toggled; return n.Id + (n.Toggled ? ": включено." : ": выключено."); }

        public string TcommsBufferAdd(TcommsNode n) { TcommsBuffer = n; return n.Id + " — в буфере мультитула."; }

        public string TcommsLink(TcommsNode n)
        {
            if (TcommsBuffer == null) return "Буфер мультитула пуст.";
            if (TcommsBuffer == n) return "Это та же машина.";
            if (!n.Links.Contains(TcommsBuffer)) n.Links.Add(TcommsBuffer);
            if (!TcommsBuffer.Links.Contains(n)) TcommsBuffer.Links.Add(n);
            return n.Id + " связан с " + TcommsBuffer.Id + ".";
        }

        public string TcommsUnlink(TcommsNode n, TcommsNode other)
        {
            n.Links.Remove(other);
            other.Links.Remove(n);
            return n.Id + " отвязан от " + other.Id + ".";
        }

        public string TcommsSetNetwork(TcommsNode n, string net)
        {
            n.Network = net;
            foreach (TcommsNode o in n.Links.ToArray()) { o.Links.Remove(n); }
            n.Links.Clear();   // BM: changing the network unlinks the machine
            return n.Id + ": сеть «" + net + "», связи сброшены.";
        }
    }
}
