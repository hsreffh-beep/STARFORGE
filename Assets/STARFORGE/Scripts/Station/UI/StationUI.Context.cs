using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Right click on a tile: everything standing there (people, items, machines, doors, windows, grilles, tables,
    /// the floor itself) and, for the chosen thing, what can be done with it: examine, knock, hit, open, take...
    /// Also the hover label (name of what is under the cursor), examine output to the chat and the critical-condition
    /// white-out.
    /// </summary>
    public partial class StationUI
    {
        class TileAction
        {
            public string Label;
            public Action Run;
            public bool Danger;
        }

        class TileEntry
        {
            public string Label;
            public Sprite Icon;
            public readonly List<TileAction> Actions = new List<TileAction>();
            public TileEntry Add(string label, Action run, bool danger = false) { Actions.Add(new TileAction { Label = label, Run = run, Danger = danger }); return this; }
        }

        List<TileEntry> tileMenu;
        int tileMenuOpen = -1;
        Vector2 tileMenuAt;
        Int2 tileMenuCell;

        public bool TileMenuOpen { get { return tileMenu != null; } }

        /// <summary>A small menu of choices at the cursor (a ladder's up and down, and the like).</summary>
        public void OpenChoices(Int2 cell, string title, List<KeyValuePair<string, Action>> options)
        {
            TileEntry e = new TileEntry { Label = title };
            foreach (KeyValuePair<string, Action> o in options) e.Add(o.Key, o.Value);
            tileMenu = new List<TileEntry> { e };
            tileMenuCell = cell;
            tileMenuOpen = 0;
            tileMenuAt = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
        }
        public void CloseTileMenu() { tileMenu = null; }

        public void OpenTileMenu(Int2 cell, CrewMember who)
        {
            StationSim sim = Sim;
            CrewMember me = sim.Player;
            List<TileEntry> l = new List<TileEntry>();
            Vector2 center = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (!FogOfWar.Visible(center)) { tileMenu = null; Toast("Отсюда не видно."); return; }   // fog of war: no peeking by menu

            List<CrewMember> people = sim.Crew.FindAll(c => c.Cell == cell || c == who);
            foreach (CrewMember c in people)
            {
                CrewMember t = c;
                TileEntry e = new TileEntry { Label = t == me ? "Вы (" + t.Name + ")" : t.Name + " · " + t.JobName };
                e.Add("Осмотреть", () => ExamineToChat(sim.Examine(t)));
                if (t == me && StationSim.LewdEnabled(me)) e.Add("Меню взаимодействия (ERP)…", () => OpenErpPanel(null));
                if (t != me)
                {
                    e.Add(StationSim.LewdEnabled(me) && StationSim.LewdEnabled(t) ? "Меню взаимодействия (ERP)…" : "Меню взаимодействия…", () => OpenInteraction(t));
                    if (t.Critical || t.Dead) e.Add("Сердечно-лёгочная реанимация", () => { if (Near(t.Position, 1.7f)) game.StartAction("СЛР", 3f, () => sim.HelpPerson(me, t)); });
                    else if (t.Lying) e.Add("Помочь подняться", () => { if (Near(t.Position, 1.7f)) sim.HelpPerson(me, t); });
                    if (t.HasFracture && me.FindItem(d => d.tool == "boneset") != null)
                        e.Add("Вправить кости (костоправ)", () => { if (Near(t.Position, 1.7f)) game.StartAction("Вправляете кости", 4f, () => Toast(sim.SetBones(me, t))); });
                    if (t.Lying && !t.IsSilicon && t.Surgery == null)
                        foreach (SurgeryDef sd in sim.SurgeriesFor(t, me.Zone))
                        {
                            SurgeryDef s = sd;
                            e.Add("Хирургия: " + s.Name.ToLower() + " (" + StationSim.ZoneName(me.Zone) + ")", () => { if (Near(t.Position, 1.7f)) Toast(sim.StartSurgery(me, t, s, me.Zone)); else Toast("Подойдите к пациенту."); });
                        }
                    if (t.Surgery != null) e.Add("Прервать операцию", () => { t.Surgery = null; Toast("Операция прервана, рана открыта."); });
                    e.Add("Толкнуть", () => { if (Near(t.Position, 1.6f)) sim.Shove(me, t); });
                    e.Add("Схватить", () => { if (Near(t.Position, 1.6f)) Toast(sim.Grab(me, t)); });
                    e.Add("Ударить", () => game.TryAttack(t), true);
                }
                else if (me.HasFracture && me.FindItem(d => d.tool == "boneset") != null)
                    e.Add("Вправить себе кости", () => game.StartAction("Вправляете кости", 6f, () => Toast(sim.SetBones(me, me))));
                l.Add(e);
            }

            List<ItemEntity> items = sim.ItemsAt(cell);
            if (items != null)
                foreach (ItemEntity it in items.ToArray())
                {
                    ItemEntity i = it;
                    TileEntry e = new TileEntry { Label = i.Def.name + (i.Amount > 1 ? " ×" + i.Amount : ""), Icon = ContentDB.Instance.ItemSprite(i.Def) };
                    e.Add("Осмотреть", () => ExamineToChat(sim.DescribeItem(i)));
                    if (StationSim.IsRadio(i.Def))
                    {
                        e.Add(i.On ? "Микрофон: выключить" : "Микрофон: включить", () => Toast(sim.ToggleRadioMic(sim.Player, i)));
                        e.Add(i.Muted ? "Динамик: включить" : "Динамик: выключить", () => Toast(sim.ToggleRadioSpeaker(sim.Player, i)));
                        e.Add("Частота +0.2", () => Toast(sim.TuneRadio(sim.Player, i)));
                    }
                    if (i.Def.kind == "mech") e.Add("Забраться в кабину", () => game.ClickItem(i));
                    else if (!i.Def.anchored) e.Add("Взять в руку", () => game.ClickItem(i));
                    l.Add(e);
                }

            // the machine under the cursor (a wall mount only by its own sprite), else the one standing on the tile
            StationGame.PickResult cpk = game.Pick(game.MouseWorld());
            Machine m = cpk.Machine ?? (cpk.Object < 0 && cpk.Door == null ? sim.FloorMachineAt(cell) : null);
            if (m != null)
            {
                Machine mm = m;
                TileEntry e = new TileEntry { Label = m.Name + (m.Broken ? " (неисправен)" : ""), Icon = m.Type == AdultCatalog.Vendor ? AdultCatalog.Icon(m.Type) : AtlasSprite(m.ObjIndex) };
                e.Add("Осмотреть", () => ExamineToChat(sim.DescribeMachine(mm)));
                if (m.Cls == "closet")
                {
                    e.Add(m.Opened ? "Закрыть" : "Открыть", () => { if (Near(mm.Center, 1.9f)) { string r = sim.ToggleCloset(me, mm); if (r != null) Toast(r); } });
                    if (m.Opened && me.HeldItem != null) e.Add("Положить: " + me.HeldItem.Def.name, () => { if (Near(mm.Center, 1.9f)) sim.PutInto(me, mm, me.HeldItem); });
                    e.Add(m.Locked ? "Отпереть (ID)" : "Запереть (ID)", () => { if (Near(mm.Center, 1.9f)) Toast(sim.ToggleLock(me, mm) ?? (mm.Locked ? "Заперто." : "Отперто.")); });
                }
                else if (m.Cls != "camera" && m.Cls != "vent" && m.Cls != "scrubber")
                    e.Add(m.Cls == "door_button" ? "Нажать кнопку" : "Использовать", () => { if (Near(mm.Center, 1.9f)) game.UseMachine(mm); });
                if (m.Broken) e.Add("Починить", () => game.WorkOnTaskAt(mm.Cell));
                l.Add(e);
            }

            DoorState door = sim.Map.DoorAt(cell.x, cell.y);
            if (door != null)
            {
                DoorState d = door;
                bool glass = d.Info.kind == "windoor" || d.Info.type.Contains("glass") || d.Info.type.Contains("window");
                TileEntry e = new TileEntry { Label = (d.ButtonOnly ? "Гермозатвор" : d.Info.kind == "windoor" ? "Стеклянная дверь" : "Шлюз") + (string.IsNullOrEmpty(d.Info.name) ? "" : " «" + d.Info.name + "»") + (d.Open ? " (открыт)" : ""), Icon = sim.Map.File.sprites.Length > 0 ? (game.Atlas != null ? game.Atlas.Get(d.Info.closed) : null) : null };
                e.Add("Осмотреть", () => ExamineToChat(sim.DescribeDoor(d)));
                if (!d.Open) e.Add("Постучать", () => { if (Near(center, 1.8f)) sim.KnockOn(me, center, glass, d.ButtonOnly ? "гермозатвор" : "дверь"); });
                if (!d.Open && !d.ButtonOnly)
                    e.Add("Открыть", () =>
                    {
                        if (!Near(center, 1.8f)) return;
                        if (!d.Bolted && (d.Public || me.Access.Allows(d.Info) || sim.GodMode)) { d.Open = true; d.CloseTimer = 3f; }
                        else { sim.Sfx("denied", center); Toast(d.Bolted ? "Болты опущены." : "Доступ запрещён."); }
                    });
                l.Add(e);
            }

            foreach (int k in sim.TouchableObjects(cell))
            {
                int obj = k;
                StationObject o = sim.Map.File.objects[k];
                TileEntry e = new TileEntry { Label = sim.ObjectTitle(k), Icon = AtlasSprite(k) };
                e.Add("Осмотреть", () => ExamineToChat(sim.DescribeObject(obj)));
                switch (o.kind)
                {
                    case "window":
                        e.Add("Постучать", () => { if (Near(center, 1.8f)) sim.KnockOn(me, center, true, "окно"); });
                        e.Add(me.HeldItem != null ? "Ударить: " + me.HeldItem.Def.name : "Ударить кулаком", () => Toast(sim.HitObject(me, obj, me.HeldItem)), true);
                        break;
                    case "grille":
                        if (me.HeldItem != null && me.HeldItem.Def.tool == "wirecutter")
                            e.Add("Перекусить кусачками", () => { if (Near(center, 1.8f)) game.StartAction("Перекусываете решётку", 3f, () => sim.HitObject(me, obj, me.HeldItem)); });
                        e.Add("Ударить", () => Toast(sim.HitObject(me, obj, me.HeldItem)), true);
                        break;
                    case "table":
                        if (me.HeldItem != null) e.Add("Положить: " + me.HeldItem.Def.name, () => { if (Near(center, 1.7f)) sim.PlaceAt(me, cell); });
                        e.Add("Забраться", () => { if (Near(center, 1.7f)) game.StartAction("Забираетесь на стол", 1.5f, () => sim.ClimbOnto(me, cell)); });
                        break;
                    case "bed":
                        e.Add("Лечь", () => { if (Near(center, 1.2f)) { me.Resting = true; Toast("Вы ложитесь. B — встать."); } });
                        break;
                }
                l.Add(e);
            }

            List<Cable> cables = sim.CablesAt(cell);
            if (cables != null)
                foreach (Cable cb in cables.ToArray())
                {
                    Cable cab = cb;
                    TileEntry e = new TileEntry { Label = "Кабель (" + StationSim.CableColorName(cab.Color) + ", " + StationSim.CableShape(cab) + ")", Icon = SpriteLibrary.Get("fx_cable_" + cab.D1 + "-" + cab.D2) };
                    e.Add("Осмотреть", () => ExamineToChat("Это — <b>силовой кабель</b> (" + StationSim.CableColorName(cab.Color) + ", " + StationSim.CableShape(cab) + ").\nПередаёт энергию между SMES, генераторами и APC. Под напряжением бьёт током без изолированных перчаток."
                        + (me.FindItem(d => d.tool == "multitool") != null ? "\n" + sim.ReadNet(cab.Net) : "")));
                    if (me.FindItem(d => d.tool == "multitool") != null) e.Add("Проверить мультитулом", () => Toast(sim.ReadNet(cab.Net)));
                    if (me.FindItem(d => d.tool == "wirecutter") != null) e.Add("Перекусить кусачками", () => { if (Near(center, 1.8f)) game.StartAction("Перекусываете кабель", 1f, () => Toast(sim.CutCable(me, cab))); }, true);
                    l.Add(e);
                }

            List<PipeSeg> pipes = sim.PipesAt(cell);
            if (pipes != null)
                foreach (PipeSeg ps in pipes.ToArray())
                {
                    PipeSeg pipe = ps;
                    TileEntry e = new TileEntry { Label = StationSim.PipeTitle(pipe) + ", слой " + pipe.Layer };
                    e.Add("Осмотреть", () =>
                    {
                        GasMix g = sim.PipeNet(pipe.Net);
                        ExamineToChat("Это — <b>" + StationSim.PipeTitle(pipe) + "</b> (слой " + pipe.Layer + ").\nПо трубам газ идёт от баков атмоса к вентиляциям и от скрубберов к фильтрам. Гаечный ключ откручивает трубу — под давлением её сорвёт."
                                      + (me.FindItem(d => d.tool == "analyzer") != null && g != null ? "\nВнутри: " + g.Describe() : ""));
                    });
                    if (me.FindItem(d => d.tool == "wrench") != null) e.Add("Открутить гаечным ключом", () => { if (Near(center, 1.8f)) game.StartAction("Откручиваете трубу", 2f, () => Toast(sim.UnwrenchPipe(me, pipe))); }, true);
                    l.Add(e);
                }

            TileEntry floor = new TileEntry { Label = sim.Map.File.turfKind[sim.Map.Index(Mathf.Clamp(cell.x, 0, sim.Map.Width - 1), Mathf.Clamp(cell.y, 0, sim.Map.Height - 1))] == StationFile.TurfWall ? "Стена" : "Пол" };
            floor.Add("Осмотреть", () => ExamineToChat(sim.DescribeTurf(cell)));
            if (sim.Map.InBounds(cell.x, cell.y)) l.Add(floor);

            tileMenu = l;
            tileMenuCell = cell;
            tileMenuOpen = l.Count == 1 ? 0 : -1;
            tileMenuAt = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
        }

        bool Near(Vector2 at, float range)
        {
            if ((at - Sim.Player.Position).magnitude <= range) return true;
            Toast("Слишком далеко.");
            return false;
        }

        Sprite AtlasSprite(int objIndex)
        {
            if (game.Atlas == null || objIndex < 0 || objIndex >= Sim.Map.File.objects.Length) return null;
            return game.Atlas.Get(Sim.Map.File.objects[objIndex].s);
        }

        void DrawTileMenu()
        {
            if (tileMenu == null) return;
            const float rowH = 30f, w = 290f;
            float h = 34f + tileMenu.Count * (rowH + 2f);
            Rect r = new Rect(Mathf.Min(tileMenuAt.x + 10f, W - w - 250f), Mathf.Clamp(tileMenuAt.y - 10f, 8f, H - h - 8f), w, h);
            theme.Box(r);
            Block(r);
            StationArea area = Sim.Map.AreaAt(tileMenuCell.x, tileMenuCell.y);
            GUI.Label(new Rect(r.x + 10f, r.y + 6f, w - 20f, 20f), "<b>На клетке</b>" + UITheme.Colored("  " + (area != null ? area.name : "космос"), UITheme.Dim), theme.Small);
            float y = r.y + 30f;
            Rect sub = Rect.zero;
            for (int i = 0; i < tileMenu.Count; i++)
            {
                TileEntry e = tileMenu[i];
                Rect b = new Rect(r.x + 6f, y, w - 12f, rowH);
                if (GUI.Button(b, (e.Icon != null ? "        " : "  ") + e.Label + "  ›", tileMenuOpen == i ? theme.TabActive : theme.Button)) tileMenuOpen = i;
                if (e.Icon != null) theme.Sprite(new Rect(b.x + 4f, b.y + 3f, 24f, 24f), e.Icon);
                if (tileMenuOpen == i)
                {
                    float sh = 10f + e.Actions.Count * (rowH + 2f);
                    sub = new Rect(r.xMax + 4f, Mathf.Clamp(y - 5f, 8f, H - sh - 8f), 240f, sh);
                }
                y += rowH + 2f;
            }
            if (tileMenuOpen >= 0 && tileMenuOpen < tileMenu.Count)
            {
                theme.Box(sub);
                Block(sub);
                float sy = sub.y + 5f;
                foreach (TileAction a in tileMenu[tileMenuOpen].Actions)
                {
                    if (GUI.Button(new Rect(sub.x + 5f, sy, sub.width - 10f, rowH), a.Label, a.Danger ? theme.ButtonDanger : theme.Button))
                    {
                        Action run = a.Run;
                        tileMenu = null;
                        game.Sound.Click();
                        if (run != null) run();
                        return;
                    }
                    sy += rowH + 2f;
                }
            }
            Event ev = Event.current;
            if (ev.type == EventType.MouseDown && !r.Contains(ev.mousePosition) && !sub.Contains(ev.mousePosition)) { tileMenu = null; ev.Use(); }
            else if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Escape) { tileMenu = null; ev.Use(); }
            else if ((new Vector2(tileMenuCell.x + 0.5f, tileMenuCell.y + 0.5f) - Sim.Player.Position).magnitude > 12f) tileMenu = null;
        }

        /// <summary>SS13 examine: the description goes into the chat in blue.</summary>
        /// <summary>A person examined: a card in the chat (name, species and job on top, the rest below).</summary>
        public void ExamineCardToChat(string title, string sub, string body)
        {
            ChatMessage m = new ChatMessage { Time = Sim.TimeText, Channel = null, Color = new Color(0.55f, 0.75f, 1f), Speaker = "", Text = body, System = true, CardTitle = title, CardSub = sub, CardTag = "Осмотр" };
            Sim.Radio.Post(m);
        }

        public void ExamineToChat(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            ChatMessage m = new ChatMessage();
            m.Time = Sim.TimeText;
            m.Channel = null;
            m.Color = new Color(0.55f, 0.75f, 1f);
            m.Speaker = "";
            m.Text = text;
            m.System = true;
            Sim.Radio.Post(m);
        }

        /// <summary>Name of the topmost thing under the cursor, next to it (like the SS13 status bar).</summary>
        void DrawHoverLabel()
        {
            if (tileMenu != null || ModalOpen || Sim == null || Sim.Player == null || game.CameraRig == null) return;
            if (PointerOverUI) return;
            Vector2 w = game.MouseWorld();
            Int2 cell = new Int2(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
            if (!Sim.Map.InBounds(cell.x, cell.y)) return;
            StationGame.PickResult pk = game.Pick(w);
            string label = pk.Name;
            if (pk.Crew != null) label = pk.Crew.Name + (pk.Crew.Dead ? " (мёртв)" : pk.Crew.Critical ? " (без сознания)" : "");
            if (label == null) return;
            Vector2 mp = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
            Vector2 size = theme.Small.CalcSize(new GUIContent(label));
            Rect r = new Rect(mp.x + 16f, mp.y + 14f, size.x + 14f, 22f);
            theme.Fill(r, new Color(0.02f, 0.04f, 0.07f, 0.82f));
            GUI.Label(new Rect(r.x + 7f, r.y + 2f, size.x + 4f, 20f), label, theme.Small);
        }

        /// <summary>Critical condition: the world fades to white as death approaches; full white is death.</summary>
        void DrawCritWhiteout(CrewMember me)
        {
            // Damaged or missing eyes: the world goes dark (and blurry with drink).
            if (!me.Dead && (StationSim.Blind(me) || me.Organ[StationSim.Eyes] > 30f || me.Alcohol > 70f))
            {
                float dark = StationSim.Blind(me) ? 0.93f : me.Organ[StationSim.Eyes] > 30f ? 0.45f : 0.12f + 0.08f * Mathf.Sin(Time.unscaledTime * 1.7f);
                Color oc = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, dark);
                GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture, ScaleMode.StretchToFill);
                GUI.color = oc;
            }
            if (!me.Critical || me.Dead) { critWhite = 0f; return; }   // death has its own screen (StationUI.Death)
            float target = Mathf.Lerp(0.18f, 0.95f, me.CritProgress);
            critWhite = Mathf.MoveTowards(critWhite, target, Time.unscaledDeltaTime * 0.25f);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, critWhite);
            GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture, ScaleMode.StretchToFill);
            GUI.color = old;
            if (!me.Dead)
            {
                float a = 0.55f + 0.35f * Mathf.Sin(Time.unscaledTime * 2f);
                GUI.Label(new Rect(0, H * 0.42f, W, 30), UITheme.Colored("<size=20>Вы без сознания. Нужна помощь медиков…</size>", new Color(0.25f, 0.25f, 0.3f, a)), theme.Center);
            }
        }

        float critWhite;

        DoorState wiresDoor;
        public void OpenWires(DoorState d) { wiresDoor = d; }

        /// <summary>Airlock maintenance panel: the wires, each cut / mended with wirecutters or pulsed with a multitool.</summary>
        void DrawWires()
        {
            DoorState d = wiresDoor;
            if (d == null) return;
            CrewMember me = Sim.Player;
            Vector2 at = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f);
            if (!d.PanelOpen || (at - me.Position).magnitude > 2f) { wiresDoor = null; return; }
            int[] colors = Sim.WiresOf(d);
            Rect r = new Rect((W - 420f) * 0.5f, H * 0.3f, 420f, 70f + colors.Length * 34f + 40f);
            theme.Panel(r, "Панель шлюза: " + (string.IsNullOrEmpty(d.Info.name) ? "шлюз" : d.Info.name), UITheme.Amber);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { wiresDoor = null; return; }
            float y = r.y + 46f;
            bool cutters = me.FindItem(x => x.tool == "wirecutter") != null, multi = me.FindItem(x => x.tool == "multitool") != null;
            for (int i = 0; i < colors.Length; i++)
            {
                Color c = StationSim.WireTints[colors[i]];
                theme.Fill(new Rect(r.x + 14f, y + 12f, 150f, 5f), d.WireCut[i] ? new Color(c.r, c.g, c.b, 0.3f) : c);
                if (d.WireCut[i]) GUI.Label(new Rect(r.x + 70f, y + 2f, 40f, 24f), UITheme.Colored("✂", UITheme.Red), theme.Label);
                GUI.Label(new Rect(r.x + 170f, y + 4f, 80f, 20f), StationSim.WireColors[colors[i]], theme.Small);
                GUI.enabled = cutters;
                if (GUI.Button(new Rect(r.x + 250f, y, 74f, 26f), d.WireCut[i] ? "Срастить" : "Перерезать", theme.Button)) Toast(Sim.WorkWire(me, d, i, false));
                GUI.enabled = multi && !d.WireCut[i];
                if (GUI.Button(new Rect(r.x + 330f, y, 76f, 26f), "Импульс", theme.Button)) Toast(Sim.WorkWire(me, d, i, true));
                GUI.enabled = true;
                y += 34f;
            }
            string state = (d.Unpowered ? UITheme.Colored("● без питания", UITheme.Red) : UITheme.Colored("● питание", UITheme.Green)) + "   " + (d.Bolted ? UITheme.Colored("болты опущены", UITheme.Red) : "болты подняты") + (d.Forced ? "   " + UITheme.Colored("створки разжаты", UITheme.Amber) : "");
            GUI.Label(new Rect(r.x + 14f, y + 4f, r.width - 28f, 20f), state, theme.Small);
            GUI.Label(new Rect(r.x + 14f, y + 22f, r.width - 28f, 20f), UITheme.Colored("Какой провод за что отвечает — неизвестно: пробуйте мультитулом.", UITheme.Dim), theme.Small);
        }
    }
}
