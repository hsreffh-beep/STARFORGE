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
        static readonly string[] AdminTabs = { "Предметы", "Экипаж", "События", "Игрок", "Станция", "MC", "Runtime", "VV" };

        void DrawAdmin()
        {
            Rect r = new Rect(W - 560, 90, 550, Mathf.Min(H - 190, 600));
            theme.Panel(r, "Панель администратора", UITheme.Red);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { showAdmin = false; adminTyping = false; return; }
            for (int i = 0; i < AdminTabs.Length; i++)
                if (GUI.Button(new Rect(r.x + 10 + i * 66, r.y + 44, 63, 26), AdminTabs[i], adminTab == i ? theme.TabActive : theme.Tab)) { adminTab = i; adminScroll = Vector2.zero; }
            Rect b = new Rect(r.x + 10, r.y + 78, r.width - 20, r.height - 88);
            CrewMember p = Sim.Player;
            switch (adminTab)
            {
                case 0: AdminItems(b); break;
                case 6: AdminRuntime(b); break;
                case 7: AdminVV(b); break;
                case 1: AdminCrew(b); break;
                case 2: AdminEvents(b); break;
                case 3:
                    {
                        float y = b.y;
                        Sim.GodMode = theme.Toggle(new Rect(b.x, y, b.width, 26), "Режим бога (без урона, все доступы на консолях)", Sim.GodMode); y += 32;
                        Sim.NoClip = theme.Toggle(new Rect(b.x, y, b.width, 26), "Сквозь стены (no-clip)", Sim.NoClip); y += 36;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "Полный доступ на ID-карте", theme.Button)) { List<int> all = new List<int>(); for (int a = 1; a < 300; a++) all.Add(a); p.Access = new AccessSet(all); Toast("Все доступы выданы."); }
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Вылечить себя", theme.Button)) { p.Brute = p.Burn = p.Oxy = p.Tox = 0f; p.Dead = false; p.Stun = 0f; p.Cuffed = false; p.EscortedBy = null; p.BrigTimer = 0f; }
                        y += 34;
                        if (GUI.Button(new Rect(b.x, y, 250, 28), "+1000 кредитов", theme.Button)) p.Credits += 1000;
                        if (GUI.Button(new Rect(b.x + 260, y, 250, 28), "Надеть MODsuit", theme.Button))
                        {
                            Sim.Assemble(StationSim.Assemblies[1], null, null);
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
            Rect view = new Rect(b.x, b.y + 32, b.width, b.height - 32);
            adminScroll = GUI.BeginScrollView(view, adminScroll, new Rect(0, 0, view.width - 20, list.Count * 36));
            float y = 0;
            foreach (ItemDef d in list)
            {
                theme.Sprite(new Rect(2, y + 2, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(40, y + 2, view.width - 160, 18), d.name, theme.Small);
                GUI.Label(new Rect(40, y + 18, view.width - 160, 16), UITheme.Colored(d.type, UITheme.Dim), Mini(theme.Small));
                if (GUI.Button(new Rect(view.width - 116, y + 4, 90, 26), "Создать", theme.Button))
                {
                    ItemEntity e = Sim.SpawnItem(d, Sim.Player.Position, true);
                    Sim.Give(Sim.Player, e);
                }
                y += 36;
            }
            GUI.EndScrollView();
        }

        void AdminCrew(Rect b)
        {
            Rect view = b;
            adminScroll = GUI.BeginScrollView(view, adminScroll, new Rect(0, 0, view.width - 20, Sim.Crew.Count * 30));
            float y = 0;
            foreach (CrewMember c in Sim.Crew)
            {
                GUI.Label(new Rect(2, y + 4, 230, 20), (c.Dead ? UITheme.Colored(c.Name, UITheme.Red) : c.Name) + UITheme.Colored(" · " + c.JobName, UITheme.Dim), theme.Small);
                float x = 236;
                if (GUI.Button(new Rect(x, y, 44, 26), "ТП", theme.Button)) Sim.Player.Position = c.Position + new Vector2(0.8f, 0f);
                if (GUI.Button(new Rect(x + 48, y, 60, 26), "Лечить", theme.Button)) { c.Brute = c.Burn = c.Oxy = c.Tox = 0f; c.Dead = false; c.Integrity = 100f; c.Charge = 100f; }
                if (GUI.Button(new Rect(x + 112, y, 70, 26), "Розыск", theme.Button)) Sim.SetStatus(c, WantedStatus.Wanted, true, null);
                if (GUI.Button(new Rect(x + 186, y, 70, 26), "Оглушить", theme.Button)) c.Stun = 6f;
                y += 30;
            }
            GUI.EndScrollView();
        }

        void AdminEvents(Rect b)
        {
            float y = b.y;
            string[] names = { "Случайное событие", "Поломка APC", "Поломка машины", "Грязь в коридоре", "Травма у бота", "Перегрев двигателя", "Утечка плазмы и пожар перед вами", "Пробоина перед вами (метеорит)", "Бот хулиганит (шалость)", "Пожар перед вами" };
            for (int i = 0; i < names.Length; i++)
            {
                Rect r = new Rect(b.x + (i % 2) * 262, y + (i / 2) * 34, 256, 28);
                if (!GUI.Button(r, names[i], theme.Button)) continue;
                int f = Sim.Player.Facing;
                Vector2 ahead = Sim.Player.Position + new Vector2(f == 2 ? 3f : f == 3 ? -3f : 0f, f == 1 ? 3f : f == 0 ? -3f : 0f);
                Int2 cell = new Int2(Mathf.FloorToInt(ahead.x), Mathf.FloorToInt(ahead.y));
                int idx = Sim.Map.InBounds(cell.x, cell.y) ? Sim.Map.Index(cell.x, cell.y) : -1;
                switch (i)
                {
                    case 0: Sim.RandomEvent(); break;
                    case 1: { List<Machine> apcs = Sim.MachinesOf("apc"); Machine a = apcs[Random.Range(0, apcs.Count)]; a.Broken = true; Sim.UpdateAreaPower(); Sim.CreateTask(TaskKind.FixPower, "engineering", a.Cell, null, "нет питания в " + Sim.Map.File.areas[a.Area].name, 2); break; }
                    case 2: { List<Machine> l = Sim.MachinesOf("protolathe"); if (l.Count > 0) { l[0].Broken = true; Sim.CreateTask(TaskKind.Repair, "engineering", l[0].Cell, null, l[0].Name + " неисправен", 2); } break; }
                    case 3: { Int2 c = Sim.Player.Cell; Sim.AddMess(c, "fx_dirt"); Sim.CreateTask(TaskKind.Clean, "service", c, null, "грязь", 1); break; }
                    case 4: { CrewMember v = Sim.Crew.Find(x => !x.IsPlayer && !x.IsSilicon && !x.Dead); if (v != null) { v.Brute += 60f; Sim.CreateTask(TaskKind.Medical, "medical", v.Cell, v, v.Name + " ранен(а)", 2); } break; }
                    case 5: Sim.EngineHeat += 40f; break;
                    case 6: if (idx >= 0) { Sim.Atmos.AddGas(idx, 0f, 0f, 0f, 60f, 300f); Sim.Atmos.Ignite(idx, 700f); } break;
                    case 7: if (idx >= 0) Sim.Breach(cell, "метеорит"); break;
                    case 8: { CrewMember m = Sim.Crew.Find(x => !x.IsPlayer && !x.IsSilicon && !x.Dead && !Sim.IsSecurity(x)); if (m != null) { m.MischiefCooldown = 0f; m.Boredom = 100f; m.Traits.mischief = 1f; } break; }
                    case 9: if (idx >= 0) { Sim.Atmos.AddGas(idx, 20f, 0f, 0f, 20f, 300f); Sim.Atmos.Ignite(idx, 800f); } break;
                }
                Toast(names[i]);
            }
            GUI.Label(new Rect(b.x, y + 180, b.width, 40), UITheme.Colored("События «перед вами» происходят в трёх клетках по направлению взгляда персонажа.", UITheme.Dim), theme.Small);
        }
    }
}
