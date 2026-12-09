using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Admin / debug panel (F2): spawn items, manage crew, trigger events, player cheats, station state, MC timings.</summary>
    public partial class StationUI
    {
        bool adminTyping;
        int adminTab;
        string adminSearch = "";
        Vector2 adminScroll;
        static readonly string[] AdminTabs = { "Игроки", "Предметы", "События", "Я", "Станция", "MC", "Runtime", "VV", "Метки", "Команды", "Карта" };

        void DrawAdmin()
        {
            Rect r = new Rect(W - 950, 90, 940, Mathf.Min(H - 190, 640));
            theme.Panel(r, "Панель администратора  ·  F6", UITheme.Red);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { showAdmin = false; adminTyping = false; return; }
            for (int i = 0; i < AdminTabs.Length; i++)
                if (GUI.Button(new Rect(r.x + 10 + i * 83, r.y + 44, 81, 26), AdminTabs[i], adminTab == i ? theme.TabActive : theme.Tab)) { adminTab = i; adminScroll = Vector2.zero; }
            Rect b = new Rect(r.x + 10, r.y + 78, r.width - 20, r.height - 88);
            CrewMember p = Sim.Player;
            switch (adminTab)
            {
                case 0: AdminPlayers(b); break;
                case 1: AdminItems(b); break;
                case 2: AdminEvents(b); break;
                case 6: AdminRuntime(b); break;
                case 7: AdminVV(b); break;
                case 8: AdminTags(b); break;
                case 9: AdminCommands(b); break;
                case 10: AdminMap(b); break;
                case 3:
                    {
                        float y = b.y;
                        Sim.GodMode = theme.Toggle(new Rect(b.x, y, b.width, 26), "Режим бога (без урона, все доступы на консолях)", Sim.GodMode); y += 32;
                        Sim.NoClip = theme.Toggle(new Rect(b.x, y, b.width, 26), "Сквозь стены (no-clip)", Sim.NoClip); y += 32;
                        bool fov = theme.Toggle(new Rect(b.x, y, b.width, 26), "Туман войны (видно только то, что видит персонаж)", FogOfWar.Enabled); y += 36;
                        if (fov != FogOfWar.Enabled) { FogOfWar.Enabled = fov; PlayerPrefs.SetInt("sf.fov", fov ? 1 : 0); PlayerPrefs.Save(); }
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Полный доступ на ID-карте", theme.Button)) { List<int> all = new List<int>(); for (int a = 1; a < 300; a++) all.Add(a); p.Access = new AccessSet(all); Toast("Все доступы выданы."); }
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Вылечить себя", theme.Button)) { p.Brute = p.Burn = p.Oxy = p.Tox = 0f; p.Dead = false; p.Stun = 0f; p.Cuffed = false; p.EscortedBy = null; p.BrigTimer = 0f; }
                        y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "+1000 кредитов", theme.Button)) p.Credits += 1000;
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Надеть MODsuit", theme.Button))
                        {
                            Sim.Assemble(StationSim.Assemblies[0], null, null);
                            ItemEntity suit = Sim.NearestFloorItem(p.Position, 2f, d => d.type.StartsWith("/obj/item/mod/control"));
                            if (suit != null) { Sim.Give(p, suit); Sim.Equip(p, suit); }
                        }
                        y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Мех «Рипли» рядом", theme.Button)) Sim.SpawnItem(Sim.MechDef(), p.Position + new Vector2(1f, 0f), true);
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Собрать киборга рядом", theme.Button)) Sim.AddCyborg(p.Position + new Vector2(1f, 0f), "engineering");
                        y += 40;
                        Vector2 mw = game.MouseWorld();
                        GUI.Label(new Rect(b.x, y, b.width, 20), "Позиция: " + p.Position.x.ToString("0.0") + ", " + p.Position.y.ToString("0.0") + "   Курсор: " + Mathf.FloorToInt(mw.x) + ", " + Mathf.FloorToInt(mw.y), theme.Small);
                        y += 24;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Телепорт к курсору (через 1 с)", theme.Button)) StartCoroutine(TeleportSoon());
                        break;
                    }
                case 4:
                    {
                        float y = b.y;
                        if (GUI.Button(new Rect(b.xMax - 200, y + 40, 200, 26), "Телепорт в ThunderHome", theme.ButtonPrimary)) TeleportToThunderHome();
                        GUI.Label(new Rect(b.x, y, b.width, 20), "Код угрозы:", theme.Label);
                        string[] names = { "Зелёный", "Синий", "Красный" };
                        for (int i = 0; i < 3; i++) if (GUI.Button(new Rect(b.x + 120 + i * 130, y - 2, 124, 26), names[i], theme.Button)) Sim.SetAlert((AlertLevel)i, null);
                        y += 34;
                        GUI.Label(new Rect(b.x, y, b.width, 20), "Скорость времени: " + game.TimeScale.ToString("0.#") + "×", theme.Label);
                        game.TimeScale = Mathf.Round(theme.Slider(new Rect(b.x + 200, y, b.width - 200, 20), game.TimeScale, 0.5f, 6f) * 2f) / 2f;
                        y += 32;
                        game.Renderer.LightingEnabled = theme.Toggle(new Rect(b.x, y, b.width, 26), "Освещение", game.Renderer.LightingEnabled); y += 30;
                        game.Renderer.GasOverlay = theme.Toggle(new Rect(b.x, y, b.width, 26), "Оверлей газов", game.Renderer.GasOverlay); y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Починить всё", theme.Button))
                        {
                            foreach (Machine m in Sim.Machines) { m.Broken = false; m.On = true; }
                            foreach (LightSource l in Sim.Lights) l.Broken = false;
                            foreach (StationTask t in Sim.Tasks) if (t.Kind == TaskKind.Repair || t.Kind == TaskKind.FixPower || t.Kind == TaskKind.ReplaceLight) t.Done = true;
                            Sim.UpdateAreaPower();
                            Sim.PowerDirty = true;
                        }
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Запустить двигатель", theme.Button)) Sim.SetEmitters(true, null);
                        y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "+20 000 очков РНД", theme.Button)) Sim.ResearchPoints += 20000f;
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Заполнить рудный силос", theme.Button)) foreach (string k in new List<string>(Sim.Silo.Keys)) Sim.Silo[k] += 200000;
                        y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Зарядить SMES", theme.Button)) { foreach (Machine m in Sim.MachinesOf("smes")) m.Charge = m.Capacity; Sim.UpdateAreaPower(); }
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Изучить всё", theme.Button)) { Sim.ResearchPoints += 10000000f; foreach (TechNode n in ContentDB.Instance.Nodes) Sim.Research(n, null); }
                        y += 40;
                        // the isolated levels (BM z-levels): nobody drifts there, admins step in
                        GUI.Label(new Rect(b.x, y, b.width, 20), "Изолированные уровни:", theme.Label);
                        y += 24;
                        string[] lv = { "centcom", "tdome_admin", "tdome_one", "tdome_two", "arena", "lavaland", "xenoarch_outpost", "xenoarch", "empty_1", "empty_2", "empty_3" };
                        string[] lvn = { "ЦентКом", "Тандердом: ложа", "Тандердом: красные", "Тандердом: зелёные", "Арена ЦК", "Лаваленд", "Ксеноарх: аванпост", "Ксеноарх: пещера", "Пустой сектор 1", "Пустой сектор 2", "Пустой сектор 3" };
                        for (int li = 0; li < lv.Length; li++)
                            if (GUI.Button(new Rect(b.x + (li % 3) * 172, y + (li / 3) * 32, 166, 28), lvn[li], theme.Button)) TeleportToLevel(lv[li], lvn[li]);
                        break;
                    }
                case 5:
                    {
                        float y = b.y;
                        GUI.Label(new Rect(b.x, y, b.width, 20), "<b>Master Controller</b>   FPS " + Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)), theme.H2);
                        y += 26;
                        foreach (KeyValuePair<string, float> kv in Sim.Timings)
                        {
                            GUI.Label(new Rect(b.x, y, 160, 18), kv.Key, theme.Small);
                            theme.Bar(new Rect(b.x + 160, y + 5, 240, 8), kv.Value / 5f, kv.Value > 3f ? UITheme.Amber : UITheme.Teal);
                            GUI.Label(new Rect(b.x + 410, y, 120, 18), kv.Value.ToString("0.00") + " мс", theme.Small);
                            y += 22;
                        }
                        y += 10;
                        string stats = "Экипаж: " + Sim.Crew.Count + "   Предметов: " + Sim.Items.Count + "   Машин: " + Sim.Machines.Count + "\n" +
                                       "Активных клеток атмоса: " + Sim.Atmos.ActiveCount + "   Пожаров: " + Sim.Atmos.FireCount + "   Пробоин: " + Sim.Breaches.Count + "\n" +
                                       "Задач: " + Sim.Tasks.FindAll(t => !t.Done).Count + "   Инцидентов СБ: " + Sim.Incidents.FindAll(i => !i.Resolved).Count + "   Грязи: " + Sim.Messes.Count + "\n" +
                                       "Еда на кухне: " + Sim.FoodStock + "   Урожай: " + Sim.Produce + "   Время: " + Sim.TimeText + " (" + Mathf.RoundToInt(Sim.Elapsed) + " с)";
                        GUI.Label(new Rect(b.x, y, b.width, 80), stats, theme.Small);
                        break;
                    }
            }
        }

        System.Collections.IEnumerator TeleportSoon()
        {
            yield return new WaitForSeconds(1f);
            if (Sim != null && Sim.Player != null) Sim.Player.Position = game.MouseWorld();
        }

        void AdminItems(Rect b)
        {
            GUI.SetNextControlName("adminSearch");
            adminSearch = GUI.TextField(new Rect(b.x, b.y, b.width, 26), adminSearch, 60, theme.Field);
            adminTyping = GUI.GetNameOfFocusedControl() == "adminSearch";
            string q = adminSearch.ToLowerInvariant();
            List<ItemDef> list = new List<ItemDef>();
            foreach (ItemDef d in ContentDB.Instance.Items)
            {
                if (q.Length > 0 && !d.name.ToLowerInvariant().Contains(q) && !d.type.Contains(q)) continue;
                list.Add(d);
                if (list.Count >= 200) break;
            }
            // every BM mob too (the fauna engine runs them all): the same search
            List<FaunaDef> mobs = new List<FaunaDef>();
            if (q.Length >= 2 && StationSim.FaunaData != null)
                foreach (FaunaDef f in StationSim.FaunaData.defs)
                {
                    if (!f.name.ToLowerInvariant().Contains(q) && !f.type.Contains(q) && !(f.bmName ?? "").ToLowerInvariant().Contains(q)) continue;
                    mobs.Add(f);
                    if (mobs.Count >= 100) break;
                }
            // and every BM structure and machine the map has none of (import_station templates)
            List<StructureTemplate> objs = new List<StructureTemplate>();
            if (q.Length >= 2)
                foreach (StructureTemplate t in Sim.PlaceableTemplates)
                {
                    if (t.type.Contains("|") || (!t.name.ToLowerInvariant().Contains(q) && !t.type.Contains(q))) continue;
                    objs.Add(t);
                    if (objs.Count >= 100) break;
                }
            Rect view = new Rect(b.x, b.y + 32, b.width, b.height - 32);
            adminScroll = GUI.BeginScrollView(view, adminScroll, new Rect(0, 0, view.width - 20, (list.Count + mobs.Count + objs.Count) * 36));
            float y = 0;
            foreach (StructureTemplate t in objs)
            {
                GUI.Label(new Rect(40, y + 2, view.width - 160, 18), "объект: " + t.name, theme.Small);
                GUI.Label(new Rect(40, y + 18, view.width - 160, 16), UITheme.Colored(t.type + "  (" + t.kind + (string.IsNullOrEmpty(t.cls) ? "" : ", " + t.cls) + ")", UITheme.Dim), Mini(theme.Small));
                if (GUI.Button(new Rect(view.width - 116, y + 4, 90, 26), "Создать", theme.Button))
                {
                    Vector2 front = Sim.Player.Position + StationSim.FacingVec(Sim.Player.Facing);
                    string err = Sim.PlaceStructure(t, new Int2(Mathf.FloorToInt(front.x), Mathf.FloorToInt(front.y)), 2);
                    Toast(err ?? "Создано: " + t.name);
                }
                y += 36;
            }
            foreach (FaunaDef f in mobs)
            {
                GUI.Label(new Rect(40, y + 2, view.width - 160, 18), "моб: " + f.name, theme.Small);
                GUI.Label(new Rect(40, y + 18, view.width - 160, 16), UITheme.Colored(f.type + "  (" + f.role + (string.IsNullOrEmpty(f.special) ? "" : ", " + f.special) + ", " + f.health + " HP)", UITheme.Dim), Mini(theme.Small));
                if (GUI.Button(new Rect(view.width - 116, y + 4, 90, 26), "Создать", theme.Button))
                    Sim.SpawnFauna(f.type, Sim.Player.Position + new Vector2(1.5f, 0f));
                y += 36;
            }
            foreach (ItemDef d in list)
            {
                theme.Sprite(new Rect(2, y + 2, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(40, y + 2, view.width - 160, 18), d.name, theme.Small);
                GUI.Label(new Rect(40, y + 18, view.width - 160, 16), UITheme.Colored(d.type, UITheme.Dim), Mini(theme.Small));
                if (GUI.Button(new Rect(view.width - 220, y + 4, 100, 26), "Buildmode", BuildItem == d ? theme.ButtonPrimary : theme.Button)) { BuildItem = d; BuildMode = 1; Toast("Buildmode «спавн»: ЛКМ — " + d.name + ", ПКМ — удалить предмет."); }
                if (GUI.Button(new Rect(view.width - 116, y + 4, 90, 26), "Создать", theme.Button))
                {
                    ItemEntity e = Sim.SpawnItem(d, Sim.Player.Position, true);
                    Sim.Give(Sim.Player, e);
                }
                y += 36;
            }
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------ player panel (BM show_player_panel)

        CrewMember ppTarget;
        string ppText = "";

        public void OpenPlayerPanel(CrewMember c)
        {
            ppTarget = c;
            showAdmin = true;
            adminTab = 0;
        }

        void AdminPlayers(Rect b)
        {
            Rect list = new Rect(b.x, b.y, 250, b.height);
            adminScroll = GUI.BeginScrollView(list, adminScroll, new Rect(0, 0, list.width - 20, Sim.Crew.Count * 28));
            float y = 0;
            foreach (CrewMember c in Sim.Crew)
            {
                string n = (c.Dead ? UITheme.Colored(c.Name, UITheme.Red) : c.Critical ? UITheme.Colored(c.Name, UITheme.Amber) : c.Name) + (c.IsPlayer ? UITheme.Colored("  ВЫ", UITheme.Teal) : "");
                if (GUI.Button(new Rect(0, y, list.width - 22, 26), n + "\n", ppTarget == c ? theme.TabActive : theme.Tab)) ppTarget = c;
                y += 28;
            }
            GUI.EndScrollView();
            Rect p = new Rect(b.x + 262, b.y, b.width - 262, b.height);
            CrewMember t = ppTarget;
            if (t == null) { GUI.Label(new Rect(p.x, p.y, p.width, 60), UITheme.Colored("Выберите человека слева или кликните по нему в режиме призрака (F5).", UITheme.Dim), theme.Small); return; }
            float py = p.y;
            GUI.Label(new Rect(p.x, py, p.width, 22), "<b>" + t.Name + "</b>  " + UITheme.Colored(t.JobName + " · " + Sim.AreaName(t), UITheme.Dim), theme.H2);
            py += 24;
            string state = (t.Dead ? "мёртв" : t.Critical ? "крит" : "жив") + "   урон " + Mathf.RoundToInt(t.Damage) + " (Б" + Mathf.RoundToInt(t.Brute) + " О" + Mathf.RoundToInt(t.Burn) + " Т" + Mathf.RoundToInt(t.Tox) + " К" + Mathf.RoundToInt(t.Oxy) + ")   кровь " + Mathf.RoundToInt(t.BloodVolume) +
                           "   " + (t.Cuffed ? "в наручниках   " : "") + (Sim.IsWanted(t) ? "в розыске   " : "") + "цель: " + t.Obj.Kind;
            GUI.Label(new Rect(p.x, py, p.width, 36), UITheme.Colored(state, UITheme.Dim), theme.Small);
            py += 40;
            string[] acts = { "Лечить", "Убить", "VV", "ТП к нему", "Притянуть", "Вселиться", "Следить (F5)", t.Cuffed ? "Снять наручники" : "Наручники", "Розыск", "Оглушить", "В бриг", "В ThunderHome" };
            for (int i = 0; i < acts.Length; i++)
            {
                Rect br = new Rect(p.x + (i % 4) * (p.width / 4f), py + (i / 4) * 32, p.width / 4f - 4, 28);
                if (!GUI.Button(br, acts[i], i == 1 ? theme.ButtonDanger : theme.Button)) continue;
                switch (i)
                {
                    case 0: Sim.Rejuvenate(t); Toast(t.FirstName + " здоров(а)."); break;
                    case 1: Sim.Kill(t); break;
                    case 2: ViewVariables(t); return;
                    case 3: Sim.Teleport(Sim.Player, t.Position + new Vector2(0.8f, 0f)); break;
                    case 4: Sim.Teleport(t, Sim.Player.Position + new Vector2(0.8f, 0f)); break;
                    case 5: { string r = Sim.Possess(t); Toast(r ?? "Теперь вы — " + t.Name + "."); break; }
                    case 6: game.WatchInGhost(t); break;
                    case 7: t.Cuffed = !t.Cuffed; if (!t.Cuffed) t.EscortedBy = null; break;
                    case 8: Sim.SetStatus(t, WantedStatus.Wanted, true, null); break;
                    case 9: t.Stun = Mathf.Max(t.Stun, 6f); break;
                    case 10: Sim.Incarcerate(t); break;
                    case 11: { StationRect th = Sim.Map.File.thunderhome; if (th != null && th.w > 0) Sim.Teleport(t, new Vector2(th.x + th.w * 0.5f, th.y + th.h * 0.5f)); break; }
                }
            }
            py += 3 * 32 + 8;
            GUI.Label(new Rect(p.x, py, p.width, 18), UITheme.Colored("ТЕКСТ — сказать его голосом (forcesay), голос в голове (subtle message), рассказчик (narrate)", UITheme.Dim), theme.Small);
            py += 20;
            GUI.SetNextControlName("ppText");
            ppText = GUI.TextField(new Rect(p.x, py, p.width, 26), ppText, 200, theme.Field);
            adminTyping = GUI.GetNameOfFocusedControl() == "ppText" || GUI.GetNameOfFocusedControl() == "adminSearch";
            py += 30;
            if (GUI.Button(new Rect(p.x, py, p.width / 3f - 4, 26), "Сказать", theme.Button) && ppText.Length > 0) { Sim.Say(t, ppText); ppText = ""; }
            if (GUI.Button(new Rect(p.x + p.width / 3f, py, p.width / 3f - 4, 26), "Голос в голове", theme.Button) && ppText.Length > 0)
            {
                if (t.IsPlayer) Sim.Notice("<i>Голос в голове: " + ppText + "</i>");
                else { t.ChangeOpinion(Sim.Player, 0f); Sim.Emote(t, "вздрагивает и озирается."); }
                ppText = "";
            }
            if (GUI.Button(new Rect(p.x + p.width * 2f / 3f, py, p.width / 3f - 4, 26), "Рассказчик", theme.Button) && ppText.Length > 0) { Sim.Announce(ppText); ppText = ""; }
            py += 36;
            GUI.Label(new Rect(p.x, py, p.width, 18), UITheme.Colored("НАКАЗАНИЯ (smites)", UITheme.Dim), theme.Small);
            py += 20;
            for (int i = 0; i < StationSim.SmiteIds.Length; i++)
            {
                Rect br = new Rect(p.x + (i % 3) * (p.width / 3f), py + (i / 3) * 30, p.width / 3f - 4, 26);
                if (GUI.Button(br, StationSim.SmiteNames[i], theme.ButtonDanger)) { string r = Sim.Smite(t, StationSim.SmiteIds[i]); if (r != null) Toast(r); }
            }
        }

        void AdminEvents(Rect b)
        {
            float y = b.y;
            for (int i = 0; i < StationSim.EventTitles.Length; i++)
            {
                Rect r = new Rect(b.x + (i % 2) * (b.width / 2f), y + (i / 2) * 34, b.width / 2f - 6, 28);
                if (!GUI.Button(r, StationSim.EventTitles[i] + (i >= 6 ? " (перед вами)" : ""), theme.Button)) continue;
                int f = Sim.Player.Facing;
                Vector2 ahead = Sim.Player.Position + new Vector2(f == 2 ? 3f : f == 3 ? -3f : 0f, f == 1 ? 3f : f == 0 ? -3f : 0f);
                Sim.TriggerEvent(i, new Int2(Mathf.FloorToInt(ahead.x), Mathf.FloorToInt(ahead.y)));
                Toast(StationSim.EventTitles[i]);
            }
            float yy = y + ((StationSim.EventTitles.Length + 1) / 2) * 34 + 10;
            GUI.Label(new Rect(b.x, yy, b.width, 40), UITheme.Colored("События «перед вами» происходят в трёх клетках по направлению взгляда. В консоли (F3): triggerevent list.", UITheme.Dim), theme.Small);
            yy += 44;
            if (GUI.Button(new Rect(b.x, yy, 250, 28), "Взрыв у курсора (r=3)", theme.ButtonDanger)) Sim.Explosion(game.MouseWorld(), 3, 0.6f, true, null);
            if (GUI.Button(new Rect(b.x + 260, yy, 250, 28), "Заделать все пробоины", theme.Button)) Toast("Заделано: " + Sim.FixHulls());
        }

        // ------------------------------------------------------------ tags (BM Ctrl+middle click, F9)

        readonly List<object> tags = new List<object>();

        public void TagObject(StationGame.PickResult r, Int2 cell)
        {
            object o = (object)r.Crew ?? (object)r.Item ?? (object)r.Machine ?? (object)r.Door;
            if (o == null && r.Object >= 0) o = Sim.Map.File.objects[r.Object];
            if (o == null) { Toast("Нечего пометить."); return; }
            if (tags.Contains(o)) { tags.Remove(o); Toast("Метка снята."); return; }
            tags.Add(o);
            Toast("Помечено: " + VVTitle(o) + " (F9 — метки).");
        }

        static Vector2 PosOf(object o)
        {
            if (o is CrewMember) return ((CrewMember)o).Position;
            if (o is ItemEntity) return ((ItemEntity)o).Holder != null ? ((ItemEntity)o).Holder.Position : ((ItemEntity)o).Pos;
            if (o is Machine) return ((Machine)o).Center;
            if (o is DoorState) return new Vector2(((DoorState)o).Info.x + 0.5f, ((DoorState)o).Info.y + 0.5f);
            if (o is StationObject) return new Vector2(((StationObject)o).x + 0.5f, ((StationObject)o).y + 0.5f);
            return Vector2.zero;
        }

        void AdminTags(Rect b)
        {
            if (tags.Count == 0) { GUI.Label(new Rect(b.x, b.y, b.width, 40), UITheme.Colored("Меток нет. Ctrl + средняя кнопка мыши по объекту — пометить (как в BM).", UITheme.Dim), theme.Small); return; }
            float y = b.y;
            foreach (object o in tags.ToArray())
            {
                GUI.Label(new Rect(b.x, y + 4, b.width - 260, 20), o.GetType().Name + "  " + UITheme.Colored(VVTitle(o), UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(b.xMax - 250, y, 80, 26), "VV", theme.Button)) { ViewVariables(o); return; }
                if (GUI.Button(new Rect(b.xMax - 166, y, 80, 26), "К нему", theme.Button)) Sim.Teleport(Sim.Player, PosOf(o) + new Vector2(0.8f, 0f));
                if (GUI.Button(new Rect(b.xMax - 82, y, 80, 26), "Снять", theme.Button)) tags.Remove(o);
                y += 30;
            }
        }

        // ------------------------------------------------------------ buildmode (F7)

        public int BuildMode = -1;
        public ItemDef BuildItem;
        int buildRadius = 3;
        int buildSmite;
        public static readonly string[] BuildModeNames = { "Базовый", "Спавн", "Взрыв", "Наказание", "Переменные", "Телепорт", "Зона" };
        static readonly string[] BuildModeHelp = {
            "ЛКМ: космос → покрытие → пол → стена.  ПКМ: удалить объект под курсором, иначе стена → пол → покрытие → космос.",
            "ЛКМ: создать выбранный предмет.  ПКМ: удалить предмет под курсором.",
            "ЛКМ: взрыв.  ПКМ: пожар.  Колесо над панелью — радиус.",
            "ЛКМ по человеку: выбранное наказание.",
            "ЛКМ: View Variables того, что под курсором.",
            "ЛКМ: перенестись сюда.  ПКМ: притянуть сюда выбранного в панели игроков.",
            "ЛКМ: закрасить клетку выбранной зоной (Area).  ПКМ: взять зону с клетки.  Зону выбрать: F6 → Карта." };

        /// <summary>A world click in buildmode. Returns true when it was used.</summary>
        public bool BuildClick(bool left, bool right, Vector2 w, Int2 cell)
        {
            if (BuildMode < 0 || (!left && !right)) return false;
            if (!Sim.Map.InBounds(cell.x, cell.y)) return true;
            int i = Sim.Map.Index(cell.x, cell.y);
            int turf = Sim.Map.File.turfKind[i];
            StationGame.PickResult r = game.Pick(w);
            switch (BuildMode)
            {
                case 0:
                    {
                        bool plating = Sim.IsPlatingTile(cell);
                        if (left)
                        {
                            // BM: a tile on space makes plating, another tile the floor, then a wall
                            if (turf == StationFile.TurfSpace) Sim.SetTurf(cell, StationFile.TurfFloor, true);
                            else if (turf == StationFile.TurfFloor && plating) Sim.SetTurf(cell, StationFile.TurfFloor, false);
                            else if (turf == StationFile.TurfFloor) Sim.SetTurf(cell, StationFile.TurfWall, true);
                            break;
                        }
                        // right: whatever stands there goes first (an item, an animal, a machine, a structure), then the turf steps down
                        if (r.Item != null) { Sim.Destroy(r.Item); break; }
                        Creature cr = Sim.CreatureAt(w, 0.5f);
                        if (cr != null) { Sim.Creatures.Remove(cr); break; }
                        if (r.Machine != null) { Sim.AdminDeleteMachine(r.Machine); break; }
                        if (r.Object >= 0) { Sim.AdminDeleteObject(r.Object); break; }
                        int top = -1;
                        foreach (int k in Sim.Map.ObjectsAt(cell.x, cell.y))
                            if (!Sim.Map.Removed[k] && (top < 0 || Sim.Map.File.objects[k].layer > Sim.Map.File.objects[top].layer)) top = k;
                        if (top >= 0) { Sim.AdminDeleteObject(top); break; }
                        if (turf == StationFile.TurfWall) Sim.SetTurf(cell, StationFile.TurfFloor, false);
                        else if (turf == StationFile.TurfFloor && !plating) Sim.SetTurf(cell, StationFile.TurfFloor, true);
                        else if (turf == StationFile.TurfFloor) Sim.SetTurf(cell, StationFile.TurfSpace, false);
                        break;
                    }
                case 1:
                    if (left) { if (BuildItem == null) Toast("Выберите предмет: F6 → Предметы → Buildmode."); else Sim.SpawnItem(BuildItem, w, true); }
                    else if (r.Item != null) Sim.Destroy(r.Item);
                    break;
                case 2:
                    if (left) Sim.Explosion(w, buildRadius, 0.6f, true, null);
                    else { Sim.Atmos.AddGas(i, 20f, 0f, 0f, 20f, 300f); Sim.Atmos.Ignite(i, 800f); }
                    break;
                case 3:
                    if (r.Crew != null) { string s = Sim.Smite(r.Crew, StationSim.SmiteIds[buildSmite]); if (s != null) Toast(s); }
                    break;
                case 4: { VVPicking = true; TryVVPick(r, cell); break; }
                case 5:
                    if (left) Sim.Teleport(Sim.Player, w);
                    else if (ppTarget != null) Sim.Teleport(ppTarget, w);
                    break;
                case 6:
                    if (left) { if (PaintArea < 0) Toast("Выберите зону: F6 → Карта → area."); else Sim.SetArea(cell, PaintArea); }
                    else { PaintArea = Sim.Map.File.area[i]; Toast("Зона: " + Sim.Map.File.areas[PaintArea].name); }
                    break;
            }
            return true;
        }

        void DrawBuildmode()
        {
            float width = Mathf.Min(W - 20f, 800f);
            Rect r = new Rect((W - width) * 0.5f, 86, width, BuildMode == 3 ? 134 : 101);
            r = UIKit.Movable("admin0", r, 34f, 118f, W, H);
            theme.Fill(r, new Color(0.03f, 0.02f, 0.04f, 0.9f));
            theme.Fill(new Rect(r.x, r.y, r.width, 2), UITheme.Red);
            Block(r);
            GUI.Label(new Rect(r.x + 10, r.y + 8, r.width - 132, 26), "Режим строительства", theme.H2);
            float tabWidth = (r.width - 16f) / BuildModeNames.Length;
            for (int i = 0; i < BuildModeNames.Length; i++)
                if (GUI.Button(new Rect(r.x + 8 + i * tabWidth, r.y + 40, tabWidth - 4, 26), BuildModeNames[i], BuildMode == i ? theme.TabActive : theme.Tab)) BuildMode = i;
            if (GUI.Button(new Rect(r.xMax - 108, r.y + 8, 100, 26), "Выкл (F7)", theme.ButtonDanger)) { BuildMode = -1; return; }
            string extra = BuildMode == 1 ? "   Предмет: " + (BuildItem != null ? BuildItem.name : "не выбран") : BuildMode == 2 ? "   Радиус: " + buildRadius : "";
            GUI.Label(new Rect(r.x + 10, r.y + 73, r.width - 20, 22), UITheme.Colored("BUILDMODE · " + BuildModeHelp[BuildMode] + extra, UITheme.Amber), theme.Small);
            if (BuildMode == 2 && r.Contains(Event.current.mousePosition) && Event.current.type == EventType.ScrollWheel) { buildRadius = Mathf.Clamp(buildRadius + (Event.current.delta.y < 0 ? 1 : -1), 1, 10); Event.current.Use(); }
            if (BuildMode == 3)
                for (int i = 0; i < StationSim.SmiteIds.Length && i < 7; i++)
                    if (GUI.Button(new Rect(r.x + 8 + i * 106, r.y + 101, 102, 26), StationSim.SmiteNames[i], buildSmite == i ? theme.TabActive : theme.Tab)) buildSmite = i;
        }

        // ------------------------------------------------------------ F1 help, F2 screenshot, F12 minimal HUD, debug overlays

        public bool ShowHelp, MinimalHud;
        GUIStyle leftSmall, conStyle;

        /// <summary>Left-aligned, wrapping small text (Mini() caches whatever style asked first).</summary>
        GUIStyle LeftSmall()
        {
            if (leftSmall == null) { leftSmall = new GUIStyle(theme.Small); leftSmall.alignment = TextAnchor.UpperLeft; leftSmall.wordWrap = true; leftSmall.richText = true; }
            return leftSmall;
        }

        GUIStyle ConStyle()
        {
            if (conStyle == null) { conStyle = new GUIStyle(theme.Small); conStyle.alignment = TextAnchor.MiddleLeft; conStyle.wordWrap = false; conStyle.richText = true; conStyle.clipping = TextClipping.Clip; }
            return conStyle;
        }

        void DrawHelp()
        {
            Rect r = new Rect((W - 900) * 0.5f, 70, 900, Mathf.Min(H - 120, 680));
            r = Movable("admin1", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Управление  ·  F1", UITheme.Teal);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { ShowHelp = false; return; }
            float colW = (r.width - 40) / 3f;
            int perCol = Mathf.CeilToInt(Keybinds.Actions.Length / 2f);
            for (int i = 0; i < Keybinds.Actions.Length; i++)
            {
                int col = i / perCol, row = i % perCol;
                Rect rr = new Rect(r.x + 14 + col * colW, r.y + 48 + row * 19, colW - 10, 19);
                GUI.Label(rr, UITheme.Colored(Keybinds.Label(Keybinds.Actions[i]), UITheme.Amber) + "  " + Keybinds.Names[i], ConStyle());
            }
            GUI.Label(new Rect(r.x + 14 + 2 * colW, r.y + 48, colW - 10, r.height - 60), UITheme.Colored(
                "<b>Мышь (как в BM)</b>\nЛКМ — действие / удар по интенту\nПКМ — что можно сделать здесь\nShift+ЛКМ — осмотреть\nShift+СКМ — указать\nСКМ — сменить руку\nCtrl+ЛКМ — тащить\nCtrl+ПКМ — положить в точку\nCtrl+СКМ — пометить (админ)\nAlt+клик — особое действие\nКолесо — часть тела\nЗажать ЛКМ на себе/человеке и отпустить — перетащить: на стул, кровать, стол, в слипер, криокапсулу, шкаф, морг, мусоропровод; на себя — на плечи (интент «захват»); себя — на закорки, лёжа — ползти.\n\n" +
                "<b>Постоянные</b>\n1–4 — интенты\nCtrl+WASD — повернуться\nShift — шаг/бег\nDelete — перестать тащить\nEnter — сказать, ; — общая рация\n* или me — эмоут, # — шёпот\n:e :s :m :n :u :v :c — отделы\n~ — консоль", UITheme.Text), LeftSmall());
        }

        public string TakeScreenshot()
        {
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "Screenshots");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, "STARFORGE_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Toast("Скриншот: " + path);
            return "Скриншот: " + path;
        }

        /// <summary>debugai: what each bot is doing, above its head (Barotrauma debugai).</summary>
        void DrawDebugAi()
        {
            Camera cam = game.CameraRig.Cam;
            foreach (CrewMember c in Sim.Crew)
            {
                if (c.IsPlayer || c.InMachine != null) continue;
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(c.Position.x, c.Position.y + 1.25f, 0f));
                if (sp.z < 0f || sp.x < 0 || sp.y < 0 || sp.x > Screen.width || sp.y > Screen.height) continue;
                Vector2 g = new Vector2(sp.x / Scale, (Screen.height - sp.y) / Scale);
                string s = c.Obj.Kind + (c.Obj.Task != null ? ": " + StationSim.TaskName(c.Obj.Task.Kind) : "") + (c.Order != null ? " [приказ " + c.Order.Kind + "]" : "") + (c.Travelling ? " →" : "");
                Vector2 size = ConStyle().CalcSize(new GUIContent(s));
                Rect rr = new Rect(g.x - size.x * 0.5f - 4, g.y - 20, size.x + 8, 20);
                theme.Fill(rr, new Color(0f, 0f, 0f, 0.6f));
                GUI.Label(new Rect(rr.x + 4, rr.y, rr.width, rr.height), UITheme.Colored(s, UITheme.Amber), ConStyle());
            }
        }

        void DrawFps()
        {
            GUI.Label(new Rect(W - 120, H - 24, 110, 20), UITheme.Colored("FPS " + Mathf.RoundToInt(1f / Mathf.Max(0.0001f, Time.smoothDeltaTime)), UITheme.Green), theme.Right);
        }
    }
}
