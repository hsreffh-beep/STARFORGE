using System;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class ChangelogEntry { public string title, version, date; public string[] lines = new string[0]; public int[] depth = new int[0]; }
    [Serializable] public class ChangelogFile { public ChangelogEntry[] entries = new ChangelogEntry[0]; }

    /// <summary>
    /// The changelog window (main menu, "Список изменений"): every change ever made, from MODLOG.md
    /// (Tools/build_changelog.py → Data/changelog.json), newest first. The versions down the left with a filter, the
    /// chosen one on the right: its items and, indented under them, what exactly changed.
    /// </summary>
    public partial class StationUI
    {
        public bool ShowChangelog;
        ChangelogFile changelog;
        int changelogSel;
        string changelogFilter = "";
        Vector2 changelogListScroll, changelogTextScroll;

        ChangelogFile Changelog()
        {
            if (changelog != null) return changelog;
            TextAsset t = Resources.Load<TextAsset>("Data/changelog");
            changelog = t != null ? JsonUtility.FromJson<ChangelogFile>(t.text) : new ChangelogFile();
            return changelog;
        }

        void DrawChangelogButton()
        {
            Rect b = new Rect(W - 260, 56, 230, 30);
            if (GUI.Button(b, "Список изменений", theme.Button)) { ShowChangelog = !ShowChangelog; game.Sound.Click(); }
        }

        void DrawChangelog()
        {
            if (!ShowChangelog) return;
            ChangelogFile f = Changelog();
            float k = UIKit.Ease("changelog", true, 6f);
            Color keep = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f * k);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, k);
            float pw = Mathf.Min(1180f, W - 60f), ph = Mathf.Min(780f, H - 80f);
            Rect r = new Rect((W - pw) * 0.5f, (H - ph) * 0.5f + (1f - k) * 30f, pw, ph);
            UIKit.Panel9(r);
            Block(r);
            PixelFont.Draw(new Vector2(r.x + 24f, r.y + 20f), "СПИСОК ИЗМЕНЕНИЙ", 3f, new Color(Enamel.Ivory.r, Enamel.Ivory.g, Enamel.Ivory.b, k));
            GUI.Label(new Rect(r.x + 24f, r.y + 50f, 600f, 20f), UITheme.Colored(f.entries.Length + " записей, от первой версии до этой", UITheme.Dim), theme.Small);
            if (GUI.Button(new Rect(r.xMax - 42f, r.y + 14f, 28f, 26f), "×", theme.ButtonGhost) || (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)) { ShowChangelog = false; GUI.color = keep; return; }
            // the list of versions, with a filter
            float lw = Mathf.Min(380f, pw * 0.34f);
            changelogFilter = GUI.TextField(new Rect(r.x + 20f, r.y + 80f, lw, 24f), changelogFilter ?? "");
            Rect listView = new Rect(r.x + 20f, r.y + 110f, lw, r.height - 130f);
            string flt = (changelogFilter ?? "").ToLowerInvariant();
            int shown = 0;
            for (int i = 0; i < f.entries.Length; i++) if (Matches(f.entries[i], flt)) shown++;
            changelogListScroll = GUI.BeginScrollView(listView, changelogListScroll, new Rect(0, 0, lw - 20f, shown * 46f));
            float y = 0f;
            for (int i = 0; i < f.entries.Length; i++)
            {
                ChangelogEntry e = f.entries[i];
                if (!Matches(e, flt)) continue;
                Rect row = new Rect(0, y, lw - 22f, 42f);
                bool sel = i == changelogSel;
                if (sel) theme.Fill(row, new Color(Enamel.Amber.r, Enamel.Amber.g, Enamel.Amber.b, 0.16f));
                if (GUI.Button(row, GUIContent.none, GUIStyle.none)) { changelogSel = i; changelogTextScroll = Vector2.zero; }
                string head = (string.IsNullOrEmpty(e.version) ? "" : "v" + e.version + "  ") + (string.IsNullOrEmpty(e.date) ? "" : e.date);
                GUI.Label(new Rect(8f, y + 2f, row.width - 12f, 18f), UITheme.Colored(head.Length > 0 ? head : "—", sel ? Enamel.Amber : UITheme.Dim), theme.Small);
                GUI.Label(new Rect(8f, y + 20f, row.width - 12f, 20f), UITheme.Colored(Short(e.title, 60), sel ? Enamel.Ivory : UITheme.Text), theme.Small);
                y += 46f;
            }
            GUI.EndScrollView();
            // the chosen entry
            if (changelogSel >= 0 && changelogSel < f.entries.Length)
            {
                ChangelogEntry e = f.entries[changelogSel];
                Rect tv = new Rect(listView.xMax + 20f, r.y + 80f, r.xMax - listView.xMax - 40f, r.height - 100f);
                GUIStyle st = new GUIStyle(theme.Label) { wordWrap = true, richText = true };
                GUIStyle sub = new GUIStyle(theme.Small) { wordWrap = true, richText = true };
                float total = 40f;
                for (int i = 0; i < e.lines.Length; i++)
                {
                    int d = i < e.depth.Length ? e.depth[i] : 0;
                    total += (d == 0 ? st : sub).CalcHeight(new GUIContent(e.lines[i]), tv.width - 40f - d * 22f) + 8f;
                }
                changelogTextScroll = GUI.BeginScrollView(tv, changelogTextScroll, new Rect(0, 0, tv.width - 20f, total));
                GUI.Label(new Rect(0f, 0f, tv.width - 24f, 34f), "<b>" + e.title + "</b>", new GUIStyle(theme.H2) { wordWrap = true });
                float ty = 42f;
                for (int i = 0; i < e.lines.Length; i++)
                {
                    int d = i < e.depth.Length ? e.depth[i] : 0;
                    GUIStyle s = d == 0 ? st : sub;
                    float x0 = 6f + d * 22f, w = tv.width - 40f - d * 22f;
                    float h = s.CalcHeight(new GUIContent(e.lines[i]), w);
                    theme.Fill(new Rect(x0, ty + 8f, d == 0 ? 6f : 4f, d == 0 ? 6f : 4f), d == 0 ? Enamel.Amber : UITheme.Dim);
                    GUI.Label(new Rect(x0 + 14f, ty, w, h), d == 0 ? e.lines[i] : UITheme.Colored(e.lines[i], UITheme.Dim), s);
                    ty += h + 8f;
                }
                GUI.EndScrollView();
            }
            GUI.color = keep;
        }

        static bool Matches(ChangelogEntry e, string flt)
        {
            if (string.IsNullOrEmpty(flt)) return true;
            if ((e.title ?? "").ToLowerInvariant().Contains(flt)) return true;
            foreach (string l in e.lines) if (l.ToLowerInvariant().Contains(flt)) return true;
            return false;
        }

        static string Short(string s, int n) { return s == null ? "" : s.Length <= n ? s : s.Substring(0, n - 1) + "…"; }
    }
}
