using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Death and the ghost's screens (BM observer HUD, screen_ghost.dmi buttons):
    ///   - the death card: the screen dims to a dark red, "you died", of what, where and when, and the choice to leave
    ///     the body as a ghost or go back to the menu;
    ///   - the observer bar: follow (the crew manifest with who is alive, in crit or dead), teleport (every area of
    ///     every sector), to the body, back into the body (once it lives again), ghost roles.
    /// </summary>
    public partial class StationUI
    {
        bool ghostManifest, ghostTeleport, ghostRoles;
        Vector2 ghostScroll;
        string ghostFilter = "";
        List<KeyValuePair<string, Vector2>> ghostPoints;
        StationSim ghostPointsSim;

        static string CauseOfDeath(CrewMember c)
        {
            if (c.OrganMissing[StationSim.Brain] || c.Organ[StationSim.Brain] >= 100f) return "смерть мозга";
            if (c.LimbMissing[0]) return "обезглавливание";
            if (c.BloodVolume < 250f && !c.IsSilicon) return "потеря крови";
            float best = c.Brute; string why = "тяжёлые травмы";
            if (c.Burn > best) { best = c.Burn; why = "ожоги"; }
            if (c.Oxy > best) { best = c.Oxy; why = "удушье"; }
            if (c.Tox > best) { best = c.Tox; why = "отравление"; }
            return best > 0f ? why : "неизвестно";
        }

        void DrawDeathCard(StationSim sim)
        {
            CrewMember me = sim.Player;
            float since = sim.Elapsed - me.DeathTime;
            float k = Mathf.Clamp01(since / 2.5f);
            Color keep = GUI.color;
            GUI.color = new Color(0.12f, 0.0f, 0.02f, 0.78f * k);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = keep;
            if (since < 1.2f) return;   // a moment of silence first
            float a = Mathf.Clamp01((since - 1.2f) / 1.2f);
            GUI.color = new Color(1f, 1f, 1f, a);
            float pw = 520f, ph = 270f;
            Rect r = new Rect((W - pw) * 0.5f, (H - ph) * 0.5f + (1f - a) * 40f, pw, ph);
            UIKit.Panel9(r);
            Block(r);
            const string title = "ВЫ ПОГИБЛИ";
            PixelFont.Draw(new Vector2(r.center.x - PixelFont.Measure(title, 4f) * 0.5f, r.y + 24f), title, 4f, new Color(1f, 0.42f, 0.38f, a));
            StationArea where = sim.Map.AreaAt(me.Cell.x, me.Cell.y);
            string line = "Причина: " + CauseOfDeath(me) + ". " + (where != null ? where.name : "Неизвестно где") + ", " + sim.TimeText + ".";
            GUI.Label(new Rect(r.x + 30f, r.y + 78f, r.width - 60f, 22f), line, theme.Label);
            if (me.LastAttacker != null && me.DeathTime - me.LastAttackTime < 30f)
                GUI.Label(new Rect(r.x + 30f, r.y + 102f, r.width - 60f, 22f), UITheme.Colored("Последний, кто вас ранил: " + me.LastAttacker.Name + ".", UITheme.Dim), theme.Small);
            GUI.Label(new Rect(r.x + 30f, r.y + 128f, r.width - 60f, 44f), UITheme.Colored("Тело ещё могут оживить: дефибриллятор, клонирование, хирургия. Призраком можно следить за станцией и вернуться в тело, когда оно оживёт.", UITheme.Dim), theme.Small);
            Rect b1 = new Rect(r.center.x - 230f, r.yMax - 58f, 220f, 36f), b2 = new Rect(r.center.x + 10f, r.yMax - 58f, 220f, 36f);
            if (GUI.Button(b1, "Стать призраком", theme.ButtonPrimary)) game.BecomeObserver();
            if (GUI.Button(b2, "В главное меню", theme.Button)) game.QuitToMenu();
            GUI.color = keep;
        }

        void GhostButton(Rect r, string icon, string label, bool on, System.Action act)
        {
            if (GUI.Button(r, GUIContent.none, on ? theme.ButtonPrimary : theme.Button)) { act(); game.Sound.Click(); }
            Texture2D t = SpriteLibrary.Texture("ui_ghost_" + icon);
            if (t != null) GUI.DrawTexture(new Rect(r.x + 6f, r.y + (r.height - 32f) * 0.5f, 32f, 32f), t, ScaleMode.ScaleToFit);
            GUI.Label(new Rect(r.x + 42f, r.y, r.width - 44f, r.height), label, new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleLeft });
        }

        void DrawObserverHud(StationSim sim)
        {
            CrewMember me = sim.Player;
            // a faint cold tint over the world: the living colours are gone
            Color keep = GUI.color;
            GUI.color = new Color(0.25f, 0.35f, 0.55f, 0.12f);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture);
            GUI.color = keep;
            CrewMember f = game.ObserverFollowing;
            string hint = f != null ? "Вы следуете за: " + f.Name + " (" + f.JobName + "). WASD — отпустить."
                                    : "Вы призрак: живые вас не видят. WASD — лететь, Shift — быстрее, клик по человеку — следовать.";
            GUI.Label(new Rect(0, H - 118f, W, 22f), UITheme.Colored(hint, new Color(0.75f, 0.85f, 1f)), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter });
            float bw = 150f, bh = 44f, gap = 8f, total = bw * 5 + gap * 4;
            float x = (W - total) * 0.5f, y = H - 90f;
            Rect bar = new Rect(x - 10f, y - 8f, total + 20f, bh + 16f);
            UIKit.Panel9(bar);
            Block(bar);
            GhostButton(new Rect(x, y, bw, bh), "orbit", "Манифест", ghostManifest, () => { ghostManifest = !ghostManifest; ghostTeleport = ghostRoles = false; ghostScroll = Vector2.zero; });
            GhostButton(new Rect(x + (bw + gap), y, bw, bh), "teleport", "Телепорт", ghostTeleport, () => { ghostTeleport = !ghostTeleport; ghostManifest = ghostRoles = false; ghostScroll = Vector2.zero; });
            GUI.enabled = !game.ObserverOnly;
            GhostButton(new Rect(x + (bw + gap) * 2, y, bw, bh), "jumptomob", "К телу", false, () => game.ObserverJump(me.Position));
            bool alive = !me.Dead;
            GhostButton(new Rect(x + (bw + gap) * 3, y, bw, bh), "reenter_corpse", alive ? "В тело!" : "В тело", alive && Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f, () => { string e = game.ReenterCorpse(); if (e != null) Toast(e); });
            GUI.enabled = true;
            GhostButton(new Rect(x + (bw + gap) * 4, y, bw, bh), "spawners", "Роли призраков", ghostRoles, () => { ghostRoles = !ghostRoles; ghostManifest = ghostTeleport = false; ghostScroll = Vector2.zero; });
            if (ghostManifest) DrawGhostManifest(sim);
            if (ghostTeleport) DrawGhostTeleport(sim);
            if (ghostRoles) DrawGhostRoles(sim);
        }

        void DrawGhostManifest(StationSim sim)
        {
            Rect r = new Rect(W - 470f, 90f, 460f, Mathf.Min(H - 220f, 600f));
            int alive = 0, dead = 0;
            foreach (CrewMember c in sim.Crew) if (c.Dead) dead++; else alive++;
            theme.Panel(r, "Манифест · живы " + alive + " · мертвы " + dead, UITheme.Teal);
            Block(r);
            List<CrewMember> list = new List<CrewMember>(sim.Crew);
            list.Sort((a, b) => a.Dead != b.Dead ? (a.Dead ? 1 : -1) : string.Compare(a.Department, b.Department, System.StringComparison.Ordinal));
            Rect view = new Rect(r.x + 8f, r.y + 42f, r.width - 16f, r.height - 50f);
            ghostScroll = GUI.BeginScrollView(view, ghostScroll, new Rect(0, 0, view.width - 20f, list.Count * 26f));
            float y = 0f;
            foreach (CrewMember c in list)
            {
                DepartmentInfo d = CrewCatalog.Department(c.Department);
                string st = c.Dead ? UITheme.Colored("мёртв", UITheme.Red) : c.Critical ? UITheme.Colored("при смерти", UITheme.Amber) : c.Lying ? UITheme.Colored("без сознания", UITheme.Amber) : UITheme.Colored("жив", UITheme.Green);
                StationArea where = sim.Map.InBounds(c.Cell.x, c.Cell.y) ? sim.Map.AreaAt(c.Cell.x, c.Cell.y) : null;
                theme.Fill(new Rect(0, y + 6f, 3f, 14f), d.Color);
                GUI.Label(new Rect(8f, y, view.width - 110f, 26f), UITheme.Colored(c.Name, c == sim.Player ? UITheme.Teal : UITheme.Text) + "  " + UITheme.Colored(c.JobName, d.Color) + "  " + st
                          + (where != null ? "  " + UITheme.Colored(where.name, UITheme.Dim) : ""), theme.Small);
                if (GUI.Button(new Rect(view.width - 104f, y + 2f, 80f, 22f), "Следить", theme.Button)) { game.ObserverFollow(c); ghostManifest = false; }
                y += 26f;
            }
            GUI.EndScrollView();
        }

        /// <summary>Every area of the map with its middle, by sector (BM ghost teleport lists GLOB.teleportlocs).</summary>
        List<KeyValuePair<string, Vector2>> GhostPoints(StationSim sim)
        {
            if (ghostPoints != null && ghostPointsSim == sim) return ghostPoints;
            ghostPointsSim = sim;
            StationFile f = sim.Map.File;
            int n = f.areas.Length, w = sim.Map.Width;
            double[] sx = new double[n], sy = new double[n];
            int[] cnt = new int[n];
            for (int i = 0; i < f.area.Length; i++) { int a = f.area[i]; sx[a] += i % w; sy[a] += i / w; cnt[a]++; }
            ghostPoints = new List<KeyValuePair<string, Vector2>>();
            HashSet<string> seen = new HashSet<string>();
            for (int a = 0; a < n; a++)
            {
                StationArea ar = f.areas[a];
                if (cnt[a] < 4 || ar.path.StartsWith("/area/space") || ar.path == "/area/starforge/void" || string.IsNullOrEmpty(ar.name)) continue;
                Vector2 c = new Vector2((float)(sx[a] / cnt[a]) + 0.5f, (float)(sy[a] / cnt[a]) + 0.5f);
                StationSector s = sim.SectorAt(c);
                string label = (s != null ? s.name + " · " : "") + ar.name;
                if (!seen.Add(label)) continue;
                ghostPoints.Add(new KeyValuePair<string, Vector2>(label, c));
            }
            ghostPoints.Sort((p, q) => string.Compare(p.Key, q.Key, System.StringComparison.Ordinal));
            return ghostPoints;
        }

        void DrawGhostTeleport(StationSim sim)
        {
            Rect r = new Rect(W - 470f, 90f, 460f, Mathf.Min(H - 220f, 600f));
            theme.Panel(r, "Телепорт", UITheme.Teal);
            Block(r);
            ghostFilter = GUI.TextField(new Rect(r.x + 12f, r.y + 42f, r.width - 24f, 24f), ghostFilter ?? "");
            List<KeyValuePair<string, Vector2>> all = GhostPoints(sim);
            List<KeyValuePair<string, Vector2>> list = string.IsNullOrEmpty(ghostFilter) ? all : all.FindAll(p => p.Key.ToLowerInvariant().Contains(ghostFilter.ToLowerInvariant()));
            Rect view = new Rect(r.x + 8f, r.y + 74f, r.width - 16f, r.height - 82f);
            ghostScroll = GUI.BeginScrollView(view, ghostScroll, new Rect(0, 0, view.width - 20f, list.Count * 24f));
            float y = 0f;
            foreach (KeyValuePair<string, Vector2> p in list)
            {
                if (GUI.Button(new Rect(0f, y, view.width - 22f, 22f), p.Key, new GUIStyle(theme.ButtonGhost) { alignment = TextAnchor.MiddleLeft })) { game.ObserverJump(p.Value); ghostTeleport = false; }
                y += 24f;
            }
            GUI.EndScrollView();
        }

        internal void DemoShowGuestRoles()
        {
            ghostManifest = ghostTeleport = false;
            ghostRoles = true;
        }

        GhostRole selectedGhostRole;
        Vector2 roleListScroll, roleDetailScroll;
        string roleSearch = "";
        bool showUnavailableRoles;

        void DrawGhostRoles(StationSim sim)
        {
            List<GhostRole> roles = sim.GhostRoles;
            float width = Mathf.Min(640f, W - 28f);
            Rect r = new Rect(W - width - 14f, 84f, width, Mathf.Min(H - 110f, 600f));
            theme.Panel(r, "Гостевые роли", UITheme.Teal);
            Block(r);
            float y = r.y + 42f;
            string next = GUI.TextField(new Rect(r.x + 12f, y, width - 184f, 28f), roleSearch, 80, theme.Field);
            bool showAll = theme.Toggle(new Rect(r.xMax - 164f, y + 2f, 152f, 25f), "Показать занятые", showUnavailableRoles);
            if (next != roleSearch || showAll != showUnavailableRoles) roleListScroll = Vector2.zero;
            roleSearch = next;
            showUnavailableRoles = showAll;

            string filter = roleSearch.Trim();
            var matches = new List<GhostRole>();
            foreach (GhostRole role in roles)
            {
                if (!showUnavailableRoles && sim.GhostRoleUnavailable(role) != null) continue;
                if (filter.Length > 0 && (role.Name ?? "").IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0
                    && (role.Where ?? "").IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                matches.Add(role);
            }
            if (!matches.Contains(selectedGhostRole))
            {
                selectedGhostRole = matches.Count > 0 ? matches[0] : null;
                roleDetailScroll = Vector2.zero;
            }
            if (selectedGhostRole == null)
            {
                GUI.Label(new Rect(r.x + 12f, y + 42f, width - 24f, 32f),
                    filter.Length > 0 ? "По этому запросу ролей нет." : "Доступных ролей нет.", theme.Dimmed);
                return;
            }

            float listWidth = Mathf.Clamp(width * 0.40f, 120f, 246f);
            Rect list = new Rect(r.x + 12f, y + 40f, listWidth, r.yMax - y - 52f);
            roleListScroll = GUI.BeginScrollView(list, roleListScroll, new Rect(0f, 0f, list.width - 18f, matches.Count * 48f));
            for (int i = 0; i < matches.Count; i++)
            {
                GhostRole entry = matches[i];
                Rect row = new Rect(0f, i * 48f, list.width - 20f, 44f);
                if (GUI.Button(row, "", entry == selectedGhostRole ? theme.TabActive : theme.Tab))
                {
                    selectedGhostRole = entry;
                    roleDetailScroll = Vector2.zero;
                }
                GUI.Label(new Rect(row.x + 8f, row.y + 3f, row.width - 16f, 19f), entry.Name, theme.Small);
                string remaining = entry.Uses < 0 ? "Без ограничения" : entry.Uses == 0 ? "Занято" : "Мест: " + entry.Uses;
                GUI.Label(new Rect(row.x + 8f, row.y + 23f, row.width - 16f, 17f), remaining, theme.Dimmed);
            }
            GUI.EndScrollView();

            GhostRole chosen = selectedGhostRole;
            Rect details = new Rect(list.xMax + 12f, list.y, r.xMax - list.xMax - 24f, list.height);
            theme.BoxLight(details);
            GUI.Label(new Rect(details.x + 10f, details.y + 6f, details.width - 20f, 25f), chosen.Name, theme.H2);
            GUI.Label(new Rect(details.x + 10f, details.y + 33f, details.width - 20f, 23f), (chosen.Where ?? "").TrimStart(',', ' '), theme.Dimmed);
            string problem = sim.GhostRoleUnavailable(chosen);
            string story = string.Join("\n\n", new[] { chosen.Short, chosen.Flavour, chosen.Important }).Trim();
            GUIStyle wrap = new GUIStyle(theme.Label) { wordWrap = true };
            Rect scroll = new Rect(details.x + 10f, details.y + 62f, details.width - 20f, Mathf.Max(1f, details.height - 118f));
            float textWidth = scroll.width - 19f;
            float textHeight = wrap.CalcHeight(new GUIContent(story), textWidth);
            roleDetailScroll = GUI.BeginScrollView(scroll, roleDetailScroll, new Rect(0f, 0f, textWidth, textHeight));
            GUI.Label(new Rect(0f, 0f, textWidth, textHeight), story, wrap);
            GUI.EndScrollView();

            if (problem != null) GUI.Label(new Rect(details.x + 10f, details.yMax - 57f, details.width - 20f, 20f), problem, theme.Dimmed);
            float bw = (details.width - 26f) * 0.5f;
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && problem == null;
            if (GUI.Button(new Rect(details.x + 10f, details.yMax - 34f, bw, 26f), "Посмотреть", theme.Button))
                game.ObserverJump(chosen.At);
            if (GUI.Button(new Rect(details.x + 16f + bw, details.yMax - 34f, bw, 26f), "Проснуться", theme.ButtonPrimary))
            {
                game.TakeGhostRole(chosen);
                if (!game.Observer) ghostRoles = false;
            }
            GUI.enabled = enabled;
        }

        string roleIntroTitle, roleIntroText;
        float roleIntroAt;

        /// <summary>A ghost role's story when the ghost wakes up in it (BM flavour_text + important_info).</summary>
        public void ShowRoleIntro(string title, string text) { roleIntroTitle = title; roleIntroText = text; roleIntroAt = Time.unscaledTime; }

        void DrawRoleIntro()
        {
            if (string.IsNullOrEmpty(roleIntroText)) return;
            float age = Time.unscaledTime - roleIntroAt;
            float a = Mathf.Clamp01(age / 0.6f) * Mathf.Clamp01((40f - age) / 1f);
            if (a <= 0f) { roleIntroText = null; return; }
            Color keep = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            float pw = Mathf.Min(640f, W - 40f);
            GUIStyle st = new GUIStyle(theme.Small) { wordWrap = true };
            float th = st.CalcHeight(new GUIContent(roleIntroText), pw - 40f);
            Rect r = new Rect((W - pw) * 0.5f, 70f, pw, th + 90f);
            UIKit.Panel9(r);
            Block(r);
            PixelFont.Draw(new Vector2(r.x + 20f, r.y + 18f), roleIntroTitle.ToUpperInvariant(), 3f, new Color(0.75f, 0.88f, 1f, a));
            GUI.Label(new Rect(r.x + 20f, r.y + 54f, pw - 40f, th + 4f), roleIntroText, st);
            if (GUI.Button(new Rect(r.xMax - 36f, r.y + 10f, 26f, 24f), "×", theme.ButtonGhost)) roleIntroText = null;
            GUI.color = keep;
        }
    }
}
