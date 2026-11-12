using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The admin panel's "Команды" and "Карта" tabs.
    /// Команды: every console command as a button, by section, with its arguments in a field (the console still works).
    /// Карта: the map the way StrongDMM shows it — the Environment tree (area / turf / obj / mob, each type with how many
    /// there are), the areas over the map (Show Area, Area Borders, names), the area brush, and what an area runs on
    /// (its APC, its power channels; areas off the station run on endless power).
    /// </summary>
    public partial class StationUI
    {
        // ------------------------------------------------------------ commands

        static readonly string[] CommandSections = { "Люди", "Предметы", "Мир", "Антаги", "Вид и отладка", "Все" };
        static readonly Dictionary<string, int> CommandSection = new Dictionary<string, int>
        {
            { "heal", 0 }, { "healme", 0 }, { "revive", 0 }, { "kill", 0 }, { "killall", 0 }, { "control", 0 }, { "teleport", 0 }, { "bring", 0 },
            { "smite", 0 }, { "giveaffliction", 0 }, { "cuff", 0 }, { "uncuff", 0 }, { "wanted", 0 }, { "say", 0 }, { "crew", 0 }, { "godmode", 0 },
            { "noclip", 0 }, { "money", 0 }, { "vv", 0 },
            { "spawnitem", 1 }, { "give", 1 }, { "reagent", 1 }, { "chems", 1 }, { "items", 1 }, { "research", 1 }, { "mail", 1 },
            { "fire", 2 }, { "gas", 2 }, { "explosion", 2 }, { "oxygen", 2 }, { "power", 2 }, { "fixitems", 2 }, { "fixhulls", 2 }, { "triggerevent", 2 },
            { "narrate", 2 }, { "timescale", 2 }, { "alert", 2 }, { "shuttle", 2 }, { "breakwall", 2 }, { "level", 2 }, { "sectors", 2 }, { "thunderhome", 2 },
            { "traitor", 3 }, { "bloodsucker", 3 }, { "objectives", 3 }, { "tc", 3 },
            { "fov", 4 }, { "freecam", 4 }, { "invis", 4 }, { "buildmode", 4 }, { "debugai", 4 }, { "lighting", 4 }, { "togglehud", 4 }, { "disablecrewai", 4 },
            { "enablecrewai", 4 }, { "fps", 4 }, { "screenshot", 4 }, { "bindkey", 4 }, { "unbindkey", 4 }, { "help", 4 }, { "clear", 4 },
        };
        int commandSection;

        public void OpenAdminTab(int tab) { adminTab = Mathf.Clamp(tab, 0, AdminTabs.Length - 1); adminScroll = Vector2.zero; }
        readonly Dictionary<string, string> commandArgs = new Dictionary<string, string>();
        string commandReply;

        void AdminCommands(Rect b)
        {
            if (commands == null) RegisterCommands();
            for (int i = 0; i < CommandSections.Length; i++)
                if (GUI.Button(new Rect(b.x + i * 124, b.y, 120, 24), CommandSections[i], commandSection == i ? theme.TabActive : theme.Tab)) { commandSection = i; adminScroll = Vector2.zero; }
            List<ConsoleCommand> list = new List<ConsoleCommand>();
            foreach (ConsoleCommand c in commands.Values)
            {
                int sec;
                if (!CommandSection.TryGetValue(c.Name, out sec)) sec = 2;
                if (commandSection == CommandSections.Length - 1 || sec == commandSection) if (!list.Contains(c)) list.Add(c);
            }
            list.Sort((ca, cb) => string.Compare(ca.Name, cb.Name, System.StringComparison.Ordinal));
            Rect view = new Rect(b.x, b.y + 32, b.width, b.height - 66);
            adminScroll = GUI.BeginScrollView(view, adminScroll, new Rect(0, 0, view.width - 20, list.Count * 52));
            float y = 0;
            foreach (ConsoleCommand c in list)
            {
                GUI.Label(new Rect(4, y + 2, 170, 22), "<b>" + c.Name + "</b>", theme.Label);
                GUI.Label(new Rect(4, y + 24, view.width - 30, 20), UITheme.Colored(c.Help, UITheme.Dim), theme.Small);
                string arg;
                commandArgs.TryGetValue(c.Name, out arg);
                if (!string.IsNullOrEmpty(c.Args))
                {
                    GUI.SetNextControlName("cmdarg_" + c.Name);
                    string nv = GUI.TextField(new Rect(180, y + 2, view.width - 330, 22), arg ?? "", theme.Field);
                    if (nv != arg) commandArgs[c.Name] = nv;
                    if (string.IsNullOrEmpty(nv)) GUI.Label(new Rect(186, y + 3, view.width - 340, 20), UITheme.Colored(c.Args, UITheme.Dim), theme.Small);
                    if (GUI.GetNameOfFocusedControl() == "cmdarg_" + c.Name) adminTyping = true;
                }
                if (GUI.Button(new Rect(view.width - 140, y + 2, 110, 24), "Выполнить", theme.ButtonPrimary))
                {
                    string line = c.Name + (string.IsNullOrEmpty(arg) ? "" : " " + arg);
                    commandReply = RunCommand(line) ?? "Готово: " + line;
                }
                y += 52;
            }
            GUI.EndScrollView();
            if (commandReply != null) GUI.Label(new Rect(b.x, b.yMax - 28, b.width, 24), UITheme.Colored(commandReply, UITheme.Teal), LeftSmall());
        }

        // ------------------------------------------------------------ the map: StrongDMM's Environment tree and areas

        /// <summary>View → Show Area / Area Borders (StrongDMM): the areas over the map, coloured, with their names.</summary>
        public static bool ShowAreas, AreaBorders = true;
        /// <summary>The area the brush paints (buildmode «Зона»).</summary>
        public int PaintArea = -1;
        int mapRoot;             // 0 area, 1 turf, 2 obj, 3 mob
        string mapFilter = "";
        readonly HashSet<string> mapOpen = new HashSet<string> { "/area", "/turf", "/obj", "/mob", "/turf/open", "/obj/machinery", "/obj/structure", "/mob/living" };
        int mapSelectedArea = -1;

        void AdminMap(Rect b)
        {
            StationFile f = Sim.Map.File;
            float x = b.x;
            ShowAreas = theme.Toggle(new Rect(x, b.y, 200, 24), "Show Area (зоны)", ShowAreas);
            AreaBorders = theme.Toggle(new Rect(x + 210, b.y, 200, 24), "Area Borders", AreaBorders);
            if (GUI.Button(new Rect(b.xMax - 200, b.y, 200, 24), BuildMode == 6 ? "Кисть зоны: вкл" : "Кисть зоны (buildmode)", BuildMode == 6 ? theme.ButtonPrimary : theme.Button)) BuildMode = BuildMode == 6 ? -1 : 6;
            string[] roots = { "area", "turf", "obj", "mob" };
            for (int i = 0; i < roots.Length; i++)
                if (GUI.Button(new Rect(x + i * 92, b.y + 30, 88, 24), roots[i], mapRoot == i ? theme.TabActive : theme.Tab)) { mapRoot = i; adminScroll = Vector2.zero; }
            GUI.SetNextControlName("mapfilter");
            mapFilter = GUI.TextField(new Rect(x + 380, b.y + 30, b.width - 380, 24), mapFilter, theme.Field);
            if (GUI.GetNameOfFocusedControl() == "mapfilter") adminTyping = true;
            if (mapFilter.Length == 0) GUI.Label(new Rect(x + 388, b.y + 31, 200, 22), UITheme.Colored("Filter", UITheme.Dim), theme.Small);

            // the types of this root, by path, with counts (what the map holds)
            Dictionary<string, int> counts = new Dictionary<string, int>();
            if (mapRoot == 0) { int[] n = new int[f.areas.Length]; foreach (int a in f.area) n[a]++; for (int a = 0; a < f.areas.Length; a++) counts[f.areas[a].path] = n[a]; }
            else if (mapRoot == 1)
            {
                HashSet<int> pl = new HashSet<int>(f.plating);
                for (int i = 0; i < f.turfKind.Length; i++)
                {
                    string t = f.turfKind[i] == StationFile.TurfSpace ? "/turf/open/space" : f.turfKind[i] == StationFile.TurfWall ? (f.turfSprite[i] < 0 ? "/turf/closed/indestructible/void" : "/turf/closed/wall")
                             : pl.Contains(i) ? "/turf/open/floor/plating" : System.Array.IndexOf(f.planetary, i) >= 0 ? "/turf/open/floor/plating/asteroid/basalt" : "/turf/open/floor";
                    int c; counts.TryGetValue(t, out c); counts[t] = c + 1;
                }
            }
            else if (mapRoot == 2) { for (int k = 0; k < f.objects.Length; k++) if (!Sim.Map.Removed[k] && f.objects[k].type != null) { int c; counts.TryGetValue(f.objects[k].type, out c); counts[f.objects[k].type] = c + 1; } }
            else foreach (Creature cr in Sim.Creatures) if (!cr.Dead) { string t = cr.Kind == "fauna" ? cr.Type : "/mob/living/simple_animal/" + cr.Kind; int c; counts.TryGetValue(t, out c); counts[t] = c + 1; }

            // a tree of path segments: a node opens on click; leaves act (area: brush + info, obj: go to one, mob: spawn)
            List<string> paths = new List<string>(counts.Keys);
            paths.Sort(System.StringComparer.Ordinal);
            List<KeyValuePair<string, bool>> rows = new List<KeyValuePair<string, bool>>();   // path, is a leaf type
            HashSet<string> seen = new HashSet<string>();
            string filter = mapFilter.Trim().ToLowerInvariant();
            foreach (string full in paths)
            {
                if (filter.Length > 0 && !full.ToLowerInvariant().Contains(filter) && !(mapRoot == 0 && AreaName(full).ToLowerInvariant().Contains(filter))) continue;
                string[] seg = full.Trim('/').Split('/');
                string acc = "";
                for (int s = 0; s < seg.Length; s++)
                {
                    acc += "/" + seg[s];
                    bool leaf = s == seg.Length - 1;
                    if (s > 0 && filter.Length == 0)
                    {
                        string parent = acc.Substring(0, acc.LastIndexOf('/'));
                        if (!mapOpen.Contains(parent)) break;
                    }
                    if (seen.Add(acc)) rows.Add(new KeyValuePair<string, bool>(acc, counts.ContainsKey(acc)));   // a type with subtypes: one row
                }
            }
            float infoW = mapRoot == 0 && mapSelectedArea >= 0 ? 280 : 0;
            Rect view = new Rect(b.x, b.y + 62, b.width - infoW - (infoW > 0 ? 10 : 0), b.height - 62);
            adminScroll = GUI.BeginScrollView(view, adminScroll, new Rect(0, 0, view.width - 20, rows.Count * 22));
            float y = 0;
            foreach (KeyValuePair<string, bool> row in rows)
            {
                string p = row.Key;
                int depth = p.Split('/').Length - 2;
                string name = p.Substring(p.LastIndexOf('/') + 1);
                int cnt;
                bool isType = counts.TryGetValue(p, out cnt);
                bool hasKids = false;
                foreach (string k in paths) if (k.Length > p.Length && k.StartsWith(p + "/")) { hasKids = true; break; }
                float ix = 4 + depth * 16;
                if (hasKids && GUI.Button(new Rect(ix, y + 1, 18, 20), mapOpen.Contains(p) ? "▾" : "▸", theme.Small)) { if (!mapOpen.Remove(p)) mapOpen.Add(p); }
                string label = name + (isType ? UITheme.Colored("  ×" + cnt, UITheme.Dim) : "") + (mapRoot == 0 && isType ? UITheme.Colored("   " + AreaName(p), UITheme.Teal) : "");
                if (GUI.Button(new Rect(ix + 20, y, view.width - ix - 44, 22), label, LeftSmall()) && isType) MapPick(p);
                y += 22;
            }
            GUI.EndScrollView();
            if (infoW > 0) AreaInfo(new Rect(b.xMax - infoW, b.y + 62, infoW, b.height - 62));
        }

        string AreaName(string path)
        {
            foreach (StationArea a in Sim.Map.File.areas) if (a.path == path) return a.name;
            return "";
        }

        void MapPick(string path)
        {
            StationFile f = Sim.Map.File;
            if (mapRoot == 0)
            {
                for (int a = 0; a < f.areas.Length; a++) if (f.areas[a].path == path) { mapSelectedArea = a; PaintArea = a; }
                ShowAreas = true;
                Toast("Зона «" + f.areas[PaintArea].name + "» — кисть зоны в buildmode (ЛКМ закрасить, ПКМ взять).");
                return;
            }
            if (mapRoot == 1)
            {
                BuildMode = 0;
                Toast("Турфы ставит buildmode «Базовый»: ЛКМ космос → покрытие → пол → стена, ПКМ — обратно.");
                return;
            }
            if (mapRoot == 2)
            {
                // the next one of this type: the admin goes there
                List<int> all = new List<int>();
                for (int k = 0; k < f.objects.Length; k++) if (!Sim.Map.Removed[k] && f.objects[k].type == path) all.Add(k);
                if (all.Count == 0) return;
                int pick = all[(mapCycle++) % all.Count];
                Sim.Teleport(Sim.Player, new Vector2(f.objects[pick].x + 0.5f, f.objects[pick].y - 0.5f));
                Toast(path + " (" + ((mapCycle - 1) % all.Count + 1) + "/" + all.Count + ")");
                return;
            }
            // a mob: one more of it next to the admin (fauna types)
            if (StationSim.FaunaOf(path) != null) { Sim.SpawnFauna(path, Sim.Player.Position + new Vector2(1.5f, 0f)); Toast("Создано: " + StationSim.FaunaOf(path).name); }
        }
        int mapCycle;

        void AreaInfo(Rect r)
        {
            StationFile f = Sim.Map.File;
            if (mapSelectedArea < 0 || mapSelectedArea >= f.areas.Length) return;
            StationArea a = f.areas[mapSelectedArea];
            { Color oc = GUI.color; GUI.color = new Color(0f, 0f, 0f, 0.35f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = oc; }
            float y = r.y + 8;
            GUI.Label(new Rect(r.x + 10, y, r.width - 20, 22), "<b>" + a.name + "</b>", theme.Label); y += 24;
            GUI.Label(new Rect(r.x + 10, y, r.width - 20, 40), UITheme.Colored(a.path, UITheme.Dim), theme.Small); y += 40;
            string need = a.power == 1 ? "не нужно (бесконечная энергия)" : a.power == 2 ? "никогда (космос)" : "от APC";
            GUI.Label(new Rect(r.x + 10, y, r.width - 20, 22), "Питание: " + need, theme.Small); y += 22;
            Machine apc = Sim.ApcOf(mapSelectedArea);
            GUI.Label(new Rect(r.x + 10, y, r.width - 20, 22), "APC: " + (apc == null ? (a.power == 0 ? UITheme.Colored("нет — делит общую сеть", UITheme.Amber) : "не нужен") : apc.Name + (apc.Broken ? " (сломан)" : "") + ", заряд " + Mathf.RoundToInt(apc.Capacity > 0f ? apc.Charge / apc.Capacity * 100f : 0f) + " %"), theme.Small); y += 22;
            bool eq = Sim.AreaPower != null && mapSelectedArea < Sim.AreaPower.Length && Sim.AreaPower[mapSelectedArea];
            GUI.Label(new Rect(r.x + 10, y, r.width - 20, 22), "Оборудование " + Mark(eq) + "  Свет " + Mark(Sim.LightPowered(mapSelectedArea)) + "  Среда " + Mark(Sim.EnvPowered(mapSelectedArea)), theme.Small); y += 26;
            if (!string.IsNullOrEmpty(a.department)) { GUI.Label(new Rect(r.x + 10, y, r.width - 20, 22), "Отдел: " + a.department, theme.Small); y += 22; }
            if (apc != null && GUI.Button(new Rect(r.x + 10, y, r.width - 20, 26), "К APC зоны", theme.Button)) Sim.Teleport(Sim.Player, new Vector2(apc.X + 0.5f, apc.Y - 0.5f));
            y += 32;
            if (GUI.Button(new Rect(r.x + 10, y, r.width - 20, 26), a.power == 1 ? "Сделать питание от APC" : "Бесконечная энергия", theme.Button))
            {
                a.power = a.power == 1 ? 0 : 1;
                Sim.UpdateAreaPower();
            }
        }

        static string Mark(bool on) { return on ? UITheme.Colored("●", UITheme.Teal) : UITheme.Colored("○", UITheme.Red); }

        /// <summary>Show Area: the area names over the map, at each area's middle (StrongDMM area labels).</summary>
        void DrawAreaLabels(StationSim sim)
        {
            if (!ShowAreas) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            StationFile f = sim.Map.File;
            if (areaMid == null || areaMidVersion != sim.AreaVersion)
            {
                areaMidVersion = sim.AreaVersion;
                Vector2[] sum = new Vector2[f.areas.Length];
                int[] n = new int[f.areas.Length];
                for (int i = 0; i < f.area.Length; i++) { int a = f.area[i]; if (f.areas[a].power == 2) continue; sum[a] += new Vector2(i % f.width + 0.5f, i / f.width + 0.5f); n[a]++; }
                areaMid = new Vector2[f.areas.Length];
                areaCount = n;
                for (int a = 0; a < n.Length; a++) areaMid[a] = n[a] > 0 ? sum[a] / n[a] : new Vector2(-999f, -999f);
            }
            GUIStyle st = LeftSmall();
            for (int a = 0; a < areaMid.Length; a++)
            {
                if (areaCount[a] < 4) continue;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(areaMid[a].x, areaMid[a].y, 0f));
                if (sp.z < 0f || sp.x < 0 || sp.y < 0 || sp.x > Screen.width || sp.y > Screen.height) continue;
                Vector2 gp = new Vector2(sp.x / Scale, (Screen.height - sp.y) / Scale);
                string txt = f.areas[a].name.ToUpperInvariant();
                Vector2 size = st.CalcSize(new GUIContent(txt));
                Rect lr = new Rect(gp.x - size.x * 0.5f - 4, gp.y - 10, size.x + 8, 20);
                Color old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(lr, Texture2D.whiteTexture);
                GUI.color = AreaColor(a, 1f);
                GUI.Label(new Rect(lr.x + 4, lr.y + 1, lr.width, 20), txt, st);
                GUI.color = old;
            }
        }
        Vector2[] areaMid;
        int[] areaCount;
        int areaMidVersion = -1;

        /// <summary>A colour per area (stable: hashed from its index), like StrongDMM's area tints.</summary>
        public static Color AreaColor(int a, float alpha)
        {
            float h = Mathf.Repeat(a * 0.61803398f, 1f);
            Color c = Color.HSVToRGB(h, 0.65f, 1f);
            c.a = alpha;
            return c;
        }
    }
}
