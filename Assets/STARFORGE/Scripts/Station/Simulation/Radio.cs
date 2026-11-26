using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ChatMessage
    {
        public string CardTitle, CardSub, CardTag;   // shown as a compact card in the chat (a person examined, WhiteMoon/BM style)
        public string Time;
        public string Channel;
        public Color Color;
        public string Speaker;
        public string Job;
        public string Text;
        public bool Local;
        public bool System;
        public string Verb;       // local speech: "говорит", "шипит", "спрашивает"… ("" — an emote)
        public string Language;   // shown as [Драконий] unless the language hides its icon
        public int ForCrew;       // a personal system notice: only this crew member's player sees it (network games)
        public bool HasOrigin;    // local speech/emotes carry their source so each client can apply its own LOS filter
        public Vector2 Origin;
        public float HearingRange = 9f;
        public int SpeakerId = -1;   // the speaker: their chat bubble follows them as they walk
        public string Effect;        // the speaker's state the chat shows the line in (StationSim.SpeechEffects), or null
        public bool Head;            // spoken by a head of staff (the chat can mark them)
        public string Department;    // the speaker's department (job colours, custom department colours)
        public string JobColor;      // the job colour (JobDef.color), for "colour by job"
        // this client's view of a local line, decided once when it reaches the client (never sent over the network):
        // heard or not, and the words as heard then (garbled by distance or an unknown language)
        public bool HearDone, Heard;
        public string HeardText;
        public float SeenAt = -1f;
    }

    /// <summary>
    /// Radio channels as in SS13 headsets: ";" general, ":e" engineering, ":s" security, ":m" medical,
    /// ":n" (or ":r") science, ":u" supply, ":v" service, ":c" command. No prefix = say out loud.
    /// </summary>
    public class RadioSystem
    {
        public const int MaxLog = 1000;   // the chat settings choose how many of them to show
        public readonly List<ChatMessage> Log = new List<ChatMessage>();
        public event Action<ChatMessage> Received;

        public static readonly Color GeneralColor = new Color(0.45f, 0.95f, 0.45f);
        public static readonly Color LocalColor = new Color(0.90f, 0.92f, 0.95f);
        public static readonly Color SystemColor = new Color(1f, 0.75f, 0.30f);

        /// <summary>Splits a typed line into channel and text. Returns null channel for local speech.</summary>
        public static string ParseChannel(string input, out string text, out Color color)
        {
            text = input.Trim();
            color = LocalColor;
            if (text.StartsWith(";"))
            {
                text = text.Substring(1).Trim();
                color = GeneralColor;
                return "Общий";
            }
            if (text.Length >= 2 && text[0] == ':')
            {
                string key = ":" + char.ToLowerInvariant(text[1]);
                if (key == ":r") key = ":n";
                foreach (DepartmentInfo d in CrewCatalog.Departments)
                {
                    if (d.RadioKey != key) continue;
                    text = text.Substring(2).Trim();
                    color = d.Color;
                    return d.Channel;
                }
            }
            return null;
        }

        public static string ChannelOf(string department, out Color color)
        {
            DepartmentInfo d = CrewCatalog.Department(department);
            if (d.RadioKey == ";") { color = GeneralColor; return "Общий"; }
            color = d.Color;
            return d.Channel;
        }

        /// <summary>A network client's mirror: only messages from the host are logged.</summary>
        public bool Mirror;

        public void Post(ChatMessage m) { if (!Mirror) PostNet(m); }

        public void PostNet(ChatMessage m)
        {
            Log.Add(m);
            if (Log.Count > MaxLog) Log.RemoveAt(0);
            if (Received != null) Received(m);
        }
    }

#pragma warning disable 0649   // filled by JsonUtility
    [Serializable] class DialogueGroup { public string key; public string[] lines = new string[0]; }
#pragma warning restore 0649
    [Serializable] class DialogueFile { public DialogueGroup[] groups = new DialogueGroup[0]; }

    /// <summary>Line templates from Resources/Data/dialogue.json with {player}, {job}, {other}, {area}.</summary>
    public class DialogueBank
    {
        readonly Dictionary<string, string[]> groups = new Dictionary<string, string[]>();

        public static DialogueBank Load()
        {
            DialogueBank b = new DialogueBank();
            TextAsset t = Resources.Load<TextAsset>("Data/dialogue");
            if (t == null) return b;
            DialogueFile f = JsonUtility.FromJson<DialogueFile>(t.text);
            foreach (DialogueGroup g in f.groups) if (g != null && !string.IsNullOrEmpty(g.key)) b.groups[g.key] = g.lines;
            return b;
        }

        public bool Has(string key) { return groups.ContainsKey(key); }

        public string Pick(string key, System.Random rng, string player, string job, string other, string area)
        {
            string[] lines;
            if (!groups.TryGetValue(key, out lines) || lines.Length == 0) return null;
            string s = lines[rng.Next(lines.Length)];
            return s.Replace("{player}", player ?? "").Replace("{job}", job ?? "").Replace("{other}", other ?? "").Replace("{area}", area ?? "станции");
        }
    }
}
