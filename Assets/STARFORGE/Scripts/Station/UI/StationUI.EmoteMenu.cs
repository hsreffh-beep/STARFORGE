using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The emote menu (WhiteMoon emote panel): a button by the chat line opens a grid of every *emote with its Russian
    /// line, and "Мои" — emotes of your own: whatever is typed in the chat line (an *emote or "me ...") is saved with
    /// one click and sent later with one click; right click removes one. Kept in PlayerPrefs across sessions.
    /// </summary>
    public partial class StationUI
    {
        bool emoteMenuOpen;
        int emoteMenuTab;
        Vector2 emoteMenuScroll;
        static List<string> savedEmotes;

        static List<string> SavedEmotes()
        {
            if (savedEmotes != null) return savedEmotes;
            savedEmotes = new List<string>();
            string raw = PlayerPrefs.GetString("sf.myemotes", "");
            foreach (string s in raw.Split('\n')) if (s.Trim().Length > 0) savedEmotes.Add(s);
            return savedEmotes;
        }

        static void StoreEmotes() { PlayerPrefs.SetString("sf.myemotes", string.Join("\n", SavedEmotes().ToArray())); PlayerPrefs.Save(); }

        void SendEmote(StationSim sim, string text)
        {
            if (game.NetRole == NetRole.Client) game.NetSendChat(text); else sim.PlayerSpeaks(text);
            game.Sound.Click();
        }

        /// <summary>The ☺ button left of the chat's send arrow and the menu above the chat.</summary>
        void DrawEmoteMenu(StationSim sim, Rect chatBox, Rect send)
        {
            Rect btn = send.width > 0f ? new Rect(send.x - 30f, send.y, 26f, send.height) : new Rect(chatBox.xMax - 64f, chatBox.yMax - 32f, 26f, 26f);
            if (GUI.Button(btn, "☺", emoteMenuOpen ? theme.TabActive : theme.Tab)) emoteMenuOpen = !emoteMenuOpen;
            if (!emoteMenuOpen) return;
            Rect r = new Rect(chatBox.x, chatBox.y - 300f, Mathf.Max(chatBox.width, 420f), 292f);
            UIKit.Panel9(r);
            Block(r);
            string[] tabs = { "Эмоции", "Жесты", "Мои" };
            for (int i = 0; i < tabs.Length; i++)
                if (GUI.Button(new Rect(r.x + 8 + i * 96, r.y + 6, 92, 22), tabs[i], emoteMenuTab == i ? theme.TabActive : theme.Tab)) { emoteMenuTab = i; emoteMenuScroll = Vector2.zero; }
            if (GUI.Button(new Rect(r.xMax - 30, r.y + 6, 24, 22), "×", theme.ButtonGhost)) { emoteMenuOpen = false; return; }
            Rect view = new Rect(r.x + 8, r.y + 34, r.width - 16, r.height - (emoteMenuTab == 2 ? 74 : 42));
            List<KeyValuePair<string, string>> items = new List<KeyValuePair<string, string>>();
            if (emoteMenuTab == 0) foreach (string[] e in StationSim.EmoteList) items.Add(new KeyValuePair<string, string>("*" + e[0], e[1]));
            if (emoteMenuTab == 1) foreach (string[] g in StationSim.GestureList) items.Add(new KeyValuePair<string, string>("gesture:" + g[0], g[1]));
            if (emoteMenuTab == 2) foreach (string s in SavedEmotes()) items.Add(new KeyValuePair<string, string>(s, s));
            const int cols = 3;
            float cw = (view.width - 18f) / cols, ch = 30f;
            emoteMenuScroll = GUI.BeginScrollView(view, emoteMenuScroll, new Rect(0, 0, view.width - 18f, Mathf.Max(view.height, Mathf.Ceil(items.Count / (float)cols) * (ch + 4f))));
            for (int i = 0; i < items.Count; i++)
            {
                Rect c = new Rect((i % cols) * cw, (i / cols) * (ch + 4f), cw - 4f, ch);
                string label = emoteMenuTab == 0 ? items[i].Key + " · " + items[i].Value : items[i].Value;
                if (GUI.Button(c, label.Length > 34 ? label.Substring(0, 33) + "…" : label, theme.Button))
                {
                    string key = items[i].Key;
                    if (emoteMenuTab == 2 && Event.current.button == 1) { SavedEmotes().Remove(key); StoreEmotes(); break; }
                    if (emoteMenuTab == 1)
                    {
                        CrewMember near = null;
                        float best = 2f;
                        foreach (CrewMember cm in sim.Crew) if (cm != sim.Player && !cm.Dead && (cm.Position - sim.Player.Position).magnitude < best) { best = (cm.Position - sim.Player.Position).magnitude; near = cm; }
                        if (near == null) Toast("Рядом никого."); else { string res = sim.Interact(near, key); if (!string.IsNullOrEmpty(res)) Toast(res); }
                    }
                    else SendEmote(sim, key);
                }
            }
            GUI.EndScrollView();
            if (emoteMenuTab == 2)
            {
                string typed = chatInput != null ? chatInput.Trim() : "";
                GUI.enabled = typed.Length > 0 && !SavedEmotes().Contains(typed);
                if (GUI.Button(new Rect(r.x + 8, r.yMax - 34, r.width - 16, 26), typed.Length > 0 ? "Сохранить: " + (typed.Length > 40 ? typed.Substring(0, 39) + "…" : typed) : "Наберите эмоцию в строке чата, чтобы сохранить", theme.ButtonPrimary))
                { SavedEmotes().Add(typed); StoreEmotes(); }
                GUI.enabled = true;
            }
        }
    }
}
