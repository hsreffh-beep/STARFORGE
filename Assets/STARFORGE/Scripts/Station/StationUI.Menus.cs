using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Saved character slots (PlayerPrefs JSON), like the BlueMoon character list.</summary>
    public static class CharacterSlots
    {
        public const int Count = 10;
        [Serializable] class Slots { public List<CharacterProfile> list = new List<CharacterProfile>(); public int current; }

        static Slots Read()
        {
            try
            {
                string json = PlayerPrefs.GetString("sf.characters", "");
                if (!string.IsNullOrEmpty(json)) { Slots s = JsonUtility.FromJson<Slots>(json); if (s != null && s.list != null) return s; }
            }
            catch (Exception e) { Debug.LogWarning("STARFORGE: character slots unreadable: " + e.Message); }
            return new Slots();
        }

        static void Write(Slots s) { PlayerPrefs.SetString("sf.characters", JsonUtility.ToJson(s)); PlayerPrefs.Save(); }

        public static List<CharacterProfile> All() { return Read().list; }
        public static int Current { get { return Read().current; } }

        public static CharacterProfile LoadCurrent()
        {
            Slots s = Read();
            return s.current >= 0 && s.current < s.list.Count ? s.list[s.current].Clone() : null;
        }

        public static void SaveCurrent(CharacterProfile p) { Save(Current, p); }

        public static void Save(int slot, CharacterProfile p)
        {
            Slots s = Read();
            while (s.list.Count <= slot) s.list.Add(null);
            s.list[slot] = p.Clone();
            s.list.RemoveAll(x => x == null);
            s.current = Mathf.Clamp(slot, 0, s.list.Count - 1);
            Write(s);
        }

        public static void Select(int slot) { Slots s = Read(); s.current = slot; Write(s); }

        public static void Delete(int slot)
        {
            Slots s = Read();
            if (slot >= 0 && slot < s.list.Count) s.list.RemoveAt(slot);
            s.current = Mathf.Clamp(s.current, 0, Mathf.Max(0, s.list.Count - 1));
            Write(s);
        }
    }

    public partial class StationUI
    {
        GamePhase settingsReturn = GamePhase.MainMenu;
        int settingsTab, creatorTab, previewDir;
        bool previewUniform = true;
        Vector2 creatorScroll, jobScroll, quirkScroll;
        string quirkSearch = "";
        int editingSlot;

        // ------------------------------------------------------------ main menu

        void MenuShade()
        {
            theme.Fill(new Rect(0, 0, W, H), new Color(0.01f, 0.015f, 0.03f, 0.45f));
            theme.Fill(new Rect(0, 0, W * 0.42f, H), new Color(0.01f, 0.015f, 0.03f, 0.55f));
        }

        void DrawMainMenu()
        {
            MenuShade();
            float x = 70, y = H * 0.18f;
            GUIStyle big = new GUIStyle(theme.Title);
            big.fontSize = 54;
            GUI.Label(new Rect(x, y, 600, 70), "STARFORGE", big);
            GUI.Label(new Rect(x + 4, y + 66, 600, 22), UITheme.Colored("NTSS BOX STATION · ERIDA", UITheme.Dim), theme.H2);
            y += 130;
            string[] labels = { "Начать смену", "Персонаж", "Настройки", "Выход" };
            for (int i = 0; i < labels.Length; i++)
            {
                Rect r = new Rect(x, y, 300, 44);
                if (GUI.Button(r, "   " + labels[i], i == 0 ? theme.ButtonPrimary : theme.ButtonGhost))
                {
                    game.Sound.Click();
                    if (i == 0) game.Phase = GamePhase.Jobs;
                    if (i == 1) { editingSlot = CharacterSlots.Current; game.Phase = GamePhase.Creator; }
                    if (i == 2) { settingsReturn = GamePhase.MainMenu; game.Phase = GamePhase.Settings; }
                    if (i == 3) Application.Quit();
                }
                y += 52;
            }
            CharacterProfile p = game.Profile;
            Rect card = new Rect(x, H - 150, 300, 96);
            theme.Box(card);
            Sprite[] f = CharacterSprites.Get(p, game.Catalog.Job(p.jobId));
            theme.Sprite(new Rect(card.x + 8, card.y + 8, 80, 80), f[0]);
            GUI.Label(new Rect(card.x + 96, card.y + 16, 200, 20), "<b>" + p.name + "</b>", theme.H2);
            GUI.Label(new Rect(card.x + 96, card.y + 38, 200, 18), UITheme.Colored(SpeciesName(p.species) + ", " + p.age + " лет", UITheme.Dim), theme.Small);
            GUI.Label(new Rect(card.x + 96, card.y + 58, 200, 18), UITheme.Colored("Ботов на станции: " + game.BotCount, UITheme.Dim), theme.Small);
            GUI.Label(new Rect(W - 520, H - 30, 510, 20), UITheme.Colored("Карта и спрайты: BlueMoon-Station (AGPL v3 / CC BY-SA 3.0)", UITheme.Dim), theme.Right);
        }

        string SpeciesName(string id)
        {
            SpeciesDef s = game.Catalog.Species.Find(x => x.id == id);
            return s != null ? s.name : id;
        }

        // ------------------------------------------------------------ settings

        static List<Vector2> ResolutionChoices()
        {
            List<Vector2> l = new List<Vector2>();
            foreach (Resolution r in Screen.resolutions)
            {
                Vector2 v = new Vector2(r.width, r.height);
                if (r.height >= 600 && !l.Contains(v)) l.Add(v);
            }
            if (l.Count == 0) foreach (Vector2 v in new[] { new Vector2(1280, 720), new Vector2(1600, 900), new Vector2(1920, 1080) }) l.Add(v);
            if (l.Count > 12) l = l.GetRange(l.Count - 12, 12);
            return l;
        }

        static readonly string[] SettingsTabs = { "Игра", "Графика", "Звук", "Интерфейс", "Управление" };

        void DrawSettings()
        {
            MenuShade();
            Rect r = new Rect((W - 720) * 0.5f, (H - 520) * 0.5f, 720, 520);
            theme.Panel(r, "Настройки", UITheme.Teal);
            Block(r);
            for (int i = 0; i < SettingsTabs.Length; i++)
                if (GUI.Button(new Rect(r.x + 12, r.y + 48 + i * 34, 150, 30), SettingsTabs[i], settingsTab == i ? theme.TabActive : theme.Tab)) settingsTab = i;
            float x = r.x + 180, y = r.y + 52, w = r.width - 196;
            GameSettings s = game.Settings;
            switch (settingsTab)
            {
                case 0:
                    GUI.Label(new Rect(x, y, w, 20), "Ботов на станции: <b>" + game.BotCount + "</b>", theme.Label);
                    game.BotCount = Mathf.RoundToInt(theme.Slider(new Rect(x, y + 22, w, 20), game.BotCount, 0f, 80f));
                    GUI.Label(new Rect(x, y + 46, w, 36), UITheme.Colored("Боты занимают свободные слоты профессий BlueMoon. Больше 50 — заметная нагрузка.", UITheme.Dim), theme.Small);
                    y += 90;
                    GUI.Label(new Rect(x, y, w, 20), "Скорость времени: " + game.TimeScale.ToString("0.#") + "×", theme.Label);
                    game.TimeScale = Mathf.Round(theme.Slider(new Rect(x, y + 22, w, 20), game.TimeScale, 0.5f, 3f) * 2f) / 2f;
                    break;
                case 1:
                    if (game.Renderer != null)
                    {
                        game.Renderer.LightingEnabled = theme.Toggle(new Rect(x, y, w, 26), "Динамическое освещение и тени от стен", game.Renderer.LightingEnabled);
                        y += 32;
                        game.Renderer.GasOverlay = theme.Toggle(new Rect(x, y, w, 26), "Подсветка газов, огня и разгерметизации", game.Renderer.GasOverlay);
                        y += 32;
                    }
                    s.Fullscreen = theme.Toggle(new Rect(x, y, w, 26), "Полноэкранный режим", s.Fullscreen);
                    y += 32;
                    // Resolution: the window sizes the monitor supports; the HUD rescales itself to any of them.
                    GUI.Label(new Rect(x, y, w, 20), "Разрешение: " + Screen.width + "×" + Screen.height, theme.Label);
                    y += 24;
                    List<Vector2> sizes = ResolutionChoices();
                    float rw = (w - 12) / 4f;
                    for (int i = 0; i < sizes.Count; i++)
                    {
                        Vector2 v = sizes[i];
                        bool cur = Screen.width == (int)v.x && Screen.height == (int)v.y;
                        if (GUI.Button(new Rect(x + (i % 4) * (rw + 4), y + (i / 4) * 32, rw, 28), (int)v.x + "×" + (int)v.y, cur ? theme.ButtonPrimary : theme.Button))
                        {
                            s.ResWidth = (int)v.x;
                            s.ResHeight = (int)v.y;
                            s.Apply();
                        }
                    }
                    y += ((sizes.Count + 3) / 4) * 32 + 8;
                    s.VSync = theme.Toggle(new Rect(x, y, w, 26), "Вертикальная синхронизация", s.VSync);
                    y += 32;
                    s.ShowOverlays = theme.Toggle(new Rect(x, y, w, 26), "Покачивание при ходьбе", s.ShowOverlays);
                    y += 40;
                    GUI.Label(new Rect(x, y, w, 20), UITheme.Colored("Масштаб камеры фиксирован: 2×. Колёсико мыши выбирает часть тела.", UITheme.Dim), theme.Small);
                    break;
                case 2:
                    GUI.Label(new Rect(x, y, w, 20), "Общая громкость: " + Mathf.RoundToInt(s.MasterVolume * 100f) + "%", theme.Label);
                    s.MasterVolume = theme.Slider(new Rect(x, y + 22, w, 20), s.MasterVolume, 0f, 1f);
                    AudioListener.volume = s.MasterVolume;
                    break;
                case 3:
                    GUI.Label(new Rect(x, y, w, 20), "Масштаб интерфейса", theme.Label);
                    float sw = w / GameSettings.UiScales.Length;
                    for (int i = 0; i < GameSettings.UiScales.Length; i++)
                        if (GUI.Button(new Rect(x + i * sw, y + 24, sw - 6, 30), (GameSettings.UiScales[i] * 100f).ToString("0") + "%",
                            Mathf.Approximately(s.UiScale, GameSettings.UiScales[i]) ? theme.ButtonPrimary : theme.Button)) s.UiScale = GameSettings.UiScales[i];
                    GUI.Label(new Rect(x, y + 70, w, 20), "Эмоут вашего персонажа в критическом состоянии (над головой и в чате):", theme.Label);
                    s.CritEmote = GUI.TextField(new Rect(x, y + 92, w, 28), s.CritEmote ?? "", 80, theme.Field);
                    GUI.Label(new Rect(x, y + 128, w, 20), "Эмоут смерти (пусто — «Его тело застывает, а глаза мертвы и безжизненны.»):", theme.Label);
                    s.DeathEmote = GUI.TextField(new Rect(x, y + 150, w, 28), s.DeathEmote ?? "", 120, theme.Field);
                    break;
                case 4:
                    string keys = "WASD — ходьба · Shift — шаг/бег · 1–4 — интент: помощь, толчок, захват, удар · C — боевой режим · колесо — часть тела\n" +
                                  "ЛКМ по человеку — действие интента · ЛКМ с оружием — выстрел в курсор · Shift+ЛКМ — осмотр · ПКМ — меню клетки\n" +
                                  "Ctrl+ЛКМ — тащить (тело, предмет, шкаф) · Alt+ПКМ — альтернативное действие (замок шкафа, режим е-гана)\n" +
                                  "ЛКМ по предмету — взять тот, что под курсором · по столу — положить в точку курсора (помощь) или ломать (другие интенты)\n" +
                                  "Шлюз: отвёртка — панель, кусачки/мультитул — провода, лом — раздвинуть обесточенный · E — действие рядом\n" +
                                  "Z — использовать предмет в руке · Q — бросить/отпустить · X — сменить руку · G — кинуть · B — лечь/встать · R — сопротивляться\n" +
                                  "T / Enter — сказать, ; — общая рация · Tab — экипаж, J — задачи, O — приказы (главы)\nF2 или ` — панель администратора, Esc — меню";
                    GUI.Label(new Rect(x, y, w, 260), keys, theme.Label);
                    break;
            }
            if (GUI.Button(new Rect(r.xMax - 236, r.yMax - 46, 220, 34), "Сохранить и назад", theme.ButtonPrimary))
            {
                s.Apply();
                s.Save();
                game.SaveBotCount();
                game.Phase = settingsReturn;
            }
        }

        // ------------------------------------------------------------ character editor

        static readonly string[] CreatorTabs = { "Общее", "Внешность", "Особенности", "Прошлое", "Экипировка" };

        void DrawCreator()
        {
            MenuShade();
            CharacterProfile p = game.Profile;
            Rect r = new Rect(16, 16, W - 32, H - 32);
            theme.Panel(r, "Настройка персонажа · " + p.name, UITheme.Teal);
            Block(r);

            // Slots
            Rect slots = new Rect(r.x + 10, r.y + 46, 210, r.height - 56);
            theme.BoxLight(slots);
            GUI.Label(new Rect(slots.x + 10, slots.y + 6, 190, 20), "<b>Персонажи</b>", theme.H2);
            List<CharacterProfile> all = CharacterSlots.All();
            float sy = slots.y + 30;
            for (int i = 0; i < all.Count; i++)
            {
                if (GUI.Button(new Rect(slots.x + 6, sy, 198, 26), (i + 1) + "  " + all[i].name, i == editingSlot ? theme.TabActive : theme.Tab))
                {
                    editingSlot = i;
                    game.Profile = all[i].Clone();
                    CharacterSlots.Select(i);
                }
                sy += 28;
            }
            if (all.Count < CharacterSlots.Count && GUI.Button(new Rect(slots.x + 6, sy + 4, 198, 26), "+ Новый персонаж", theme.Button))
            {
                editingSlot = all.Count;
                game.Profile = game.NewRandomProfile();
            }
            if (GUI.Button(new Rect(slots.x + 6, slots.yMax - 66, 198, 28), "Случайная внешность", theme.Button)) game.RandomizeProfile();
            if (all.Count > 0 && GUI.Button(new Rect(slots.x + 6, slots.yMax - 34, 198, 28), "Удалить персонажа", theme.ButtonDanger))
            {
                CharacterSlots.Delete(editingSlot);
                editingSlot = 0;
                game.Profile = CharacterSlots.LoadCurrent() ?? game.NewRandomProfile();
            }

            // Preview
            Rect pv = new Rect(r.xMax - 300, r.y + 46, 290, r.height - 56);
            theme.BoxLight(pv);
            GUI.Label(new Rect(pv.x + 10, pv.y + 6, 270, 20), "<b>Внешний вид</b>", theme.H2);
            if (GUI.Button(new Rect(pv.x + 8, pv.y + 30, 134, 26), "По профессии", previewUniform ? theme.TabActive : theme.Tab)) previewUniform = true;
            if (GUI.Button(new Rect(pv.x + 148, pv.y + 30, 134, 26), "Повседневное", !previewUniform ? theme.TabActive : theme.Tab)) previewUniform = false;
            Rect stage = new Rect(pv.x + 10, pv.y + 64, 270, 300);
            for (int ty = 0; ty < 4; ty++)
                for (int tx = 0; tx < 3; tx++)
                    theme.Fill(new Rect(stage.x + tx * 90 + 1, stage.y + ty * 75 + 1, 88, 73), (tx + ty) % 2 == 0 ? new Color(0.22f, 0.24f, 0.27f) : new Color(0.25f, 0.27f, 0.3f));
            JobDef job = game.SelectedJob ?? game.Catalog.Job(p.jobId) ?? game.Catalog.Job("assistant");
            Sprite[] frames = CharacterSprites.Get(p, job, previewUniform);
            theme.Sprite(new Rect(stage.x + 15, stage.y + 20, 240, 240), frames[previewDir]);
            string[] dirs = { "Спереди", "Сзади", "Справа", "Слева" };
            if (GUI.Button(new Rect(pv.x + 8, stage.yMax + 8, 40, 28), "◄", theme.Button)) previewDir = (previewDir + 3) % 4;
            GUI.Label(new Rect(pv.x + 50, stage.yMax + 12, 190, 20), dirs[previewDir], theme.Center);
            if (GUI.Button(new Rect(pv.xMax - 48, stage.yMax + 8, 40, 28), "►", theme.Button)) previewDir = (previewDir + 1) % 4;
            for (int d = 0; d < 4; d++) theme.Sprite(new Rect(pv.x + 12 + d * 68, stage.yMax + 46, 60, 60), frames[d]);

            // Tabs and content
            Rect content = new Rect(slots.xMax + 10, r.y + 46, pv.x - slots.xMax - 20, r.height - 104);
            for (int i = 0; i < CreatorTabs.Length; i++)
                if (GUI.Button(new Rect(content.x + i * 122, content.y, 118, 28), CreatorTabs[i], creatorTab == i ? theme.TabActive : theme.Tab)) creatorTab = i;
            Rect body = new Rect(content.x, content.y + 34, content.width, content.height - 34);
            theme.BoxLight(body);
            switch (creatorTab)
            {
                case 0: CreatorGeneral(p, body); break;
                case 1: CreatorLooks(p, body); break;
                case 2: CreatorQuirks(p, body); break;
                case 3: CreatorBio(p, body); break;
                case 4: CreatorLoadout(p, body); break;
            }

            if (GUI.Button(new Rect(content.x, r.yMax - 48, 160, 34), "◄ Меню", theme.Button)) { CharacterSlots.Save(editingSlot, p); game.Phase = GamePhase.MainMenu; }
            GUI.enabled = p.name.Trim().Length >= 2;
            if (GUI.Button(new Rect(content.x + 170, r.yMax - 48, 200, 34), "Сохранить", theme.Button)) { CharacterSlots.Save(editingSlot, p); Toast("Персонаж сохранён."); }
            if (GUI.Button(new Rect(content.xMax - 240, r.yMax - 48, 240, 34), "Выбрать профессию ►", theme.ButtonPrimary)) { CharacterSlots.Save(editingSlot, p); game.Phase = GamePhase.Jobs; }
            GUI.enabled = true;
            if (toast != null && Time.unscaledTime < toastUntil) GUI.Label(new Rect((W - 300) * 0.5f, 60, 300, 30), toast, theme.Toast);
        }

        void CreatorGeneral(CharacterProfile p, Rect b)
        {
            float x = b.x + 14, y = b.y + 14, lw = 130, fw = b.width - lw - 40;
            GUI.Label(new Rect(x, y + 5, lw, 20), "Имя", theme.Label);
            p.name = GUI.TextField(new Rect(x + lw, y, fw - 100, 28), p.name, 40, theme.Field);
            if (GUI.Button(new Rect(x + lw + fw - 94, y, 94, 28), "Случайно", theme.Button)) p.name = CharacterProfile.RandomName(new System.Random(), p.species, p.female);
            y += 40;
            GUI.Label(new Rect(x, y + 5, lw, 20), "Возраст: " + p.age, theme.Label);
            p.age = Mathf.RoundToInt(theme.Slider(new Rect(x + lw, y + 4, fw, 20), p.age, 21f, 80f));
            y += 40;
            GUI.Label(new Rect(x, y + 5, lw, 20), "Вид", theme.Label);
            float bx = x + lw;
            foreach (SpeciesDef s in game.Catalog.Species)
            {
                if (GUI.Button(new Rect(bx, y, 118, 30), s.name, p.species == s.id ? theme.ButtonPrimary : theme.Button))
                {
                    p.species = s.id;
                    p.skin = s.id == "human" ? CharacterProfile.SkinTones[1] : CharacterProfile.ScaleTones[0];
                }
                bx += 124;
            }
            y += 42;
            GUI.Label(new Rect(x, y + 5, lw, 20), "Телосложение", theme.Label);
            if (GUI.Button(new Rect(x + lw, y, 140, 30), "Мужское", !p.female ? theme.ButtonPrimary : theme.Button)) p.female = false;
            if (GUI.Button(new Rect(x + lw + 146, y, 140, 30), "Женское", p.female ? theme.ButtonPrimary : theme.Button)) p.female = true;
            y += 46;
            GUI.Label(new Rect(x, y, b.width - 28, 60), UITheme.Colored("Все персонажи — взрослые сотрудники NanoTrasen (21+). Профессия выбирается перед сменой; униформа и стартовые инструменты зависят от неё.", UITheme.Dim), theme.Small);
        }

        void CreatorLooks(CharacterProfile p, Rect b)
        {
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            creatorScroll = GUI.BeginScrollView(view, creatorScroll, new Rect(0, 0, view.width - 20, 760));
            float x = 10, y = 8, lw = 130, fw = view.width - lw - 50;
            p.skin = Palette(x, y, p.species == "human" ? "Кожа" : "Чешуя", p.species == "human" ? CharacterProfile.SkinTones : CharacterProfile.ScaleTones, p.skin);
            y += 40;
            List<HairDef> hair = game.Catalog.Hair;
            if (hair.Count > 0)
            {
                int hi = Mathf.Max(0, hair.FindIndex(h => h.id == p.hair));
                GUI.Label(new Rect(x, y + 5, lw, 20), "Причёска", theme.Label);
                if (GUI.Button(new Rect(x + lw, y, 32, 28), "◄", theme.Button)) hi = (hi + hair.Count - 1) % hair.Count;
                GUI.Label(new Rect(x + lw + 38, y + 5, fw - 120, 20), hair[hi].name + UITheme.Colored("  " + (hi + 1) + "/" + hair.Count, UITheme.Dim), theme.Label);
                if (GUI.Button(new Rect(x + lw + fw - 76, y, 32, 28), "►", theme.Button)) hi = (hi + 1) % hair.Count;
                if (GUI.Button(new Rect(x + lw + fw - 40, y, 40, 28), "?", theme.Button)) hi = UnityEngine.Random.Range(0, hair.Count);
                p.hair = hair[hi].id;
            }
            y += 38;
            p.hairColor = Palette(x, y, "Цвет волос", CharacterProfile.HairColors, p.hairColor);
            y += 40;
            p.eyes = Palette(x, y, "Глаза", CharacterProfile.EyeColors, p.eyes);
            y += 48;
            theme.Fill(new Rect(x, y, view.width - 40, 1), UITheme.Line);
            y += 10;
            GUI.Label(new Rect(x, y, 400, 20), "<b>Части тела</b>  " + UITheme.Colored("(BlueMoon, без 18+)", UITheme.Dim), theme.H2);
            y += 28;
            p.ears = AccessoryPicker(x, y, "ears", "Уши", p.ears); y += 36;
            p.tail = AccessoryPicker(x, y, "tails", "Хвост", p.tail); y += 36;
            p.snout = AccessoryPicker(x, y, "snouts", "Морда", p.snout); y += 36;
            p.horns = AccessoryPicker(x, y, "horns", "Рога", p.horns); y += 36;
            p.frills = AccessoryPicker(x, y, "frills", "Гребень", p.frills); y += 36;
            p.wings = AccessoryPicker(x, y, "wings", "Крылья", p.wings); y += 44;
            p.mutant1 = Palette(x, y, "Основной цвет", CharacterProfile.HairColors, p.mutant1); y += 40;
            p.mutant2 = Palette(x, y, "Второй цвет", CharacterProfile.SkinTones, p.mutant2); y += 40;
            p.mutant3 = Palette(x, y, "Третий цвет", CharacterProfile.EyeColors, p.mutant3);
            GUI.EndScrollView();
        }

        string AccessoryPicker(float x, float y, string group, string label, string current)
        {
            List<AccessoryDef> list = ContentDB.Instance.Accessories.FindAll(a => a.group == group);
            int idx = list.FindIndex(a => a.id == current);
            GUI.Label(new Rect(x, y + 5, 130, 20), label, theme.Label);
            if (GUI.Button(new Rect(x + 130, y, 32, 28), "◄", theme.Button)) idx = idx <= -1 ? list.Count - 1 : idx - 1;
            GUI.Label(new Rect(x + 168, y + 5, 260, 20), idx >= 0 ? list[idx].name : UITheme.Colored("нет", UITheme.Dim), theme.Label);
            if (GUI.Button(new Rect(x + 432, y, 32, 28), "►", theme.Button)) idx = idx >= list.Count - 1 ? -1 : idx + 1;
            if (GUI.Button(new Rect(x + 470, y, 54, 28), "нет", theme.Button)) idx = -1;
            return idx >= 0 && idx < list.Count ? list[idx].id : "";
        }

        Color Palette(float x, float y, string label, Color[] colors, Color current)
        {
            GUI.Label(new Rect(x, y + 6, 130, 20), label, theme.Label);
            for (int i = 0; i < colors.Length; i++)
            {
                Rect c = new Rect(x + 130 + i * 34, y, 30, 30);
                bool sel = Mathf.Abs(colors[i].r - current.r) + Mathf.Abs(colors[i].g - current.g) + Mathf.Abs(colors[i].b - current.b) < 0.02f;
                theme.Fill(c, sel ? UITheme.Teal : new Color(0.1f, 0.15f, 0.2f));
                theme.Fill(new Rect(c.x + 3, c.y + 3, c.width - 6, c.height - 6), colors[i]);
                if (GUI.Button(c, "", GUIStyle.none)) return colors[i];
            }
            return current;
        }

        void CreatorQuirks(CharacterProfile p, Rect b)
        {
            int balance = 0, positives = 0;
            foreach (string q in p.quirks) { QuirkDef d = ContentDB.Instance.Quirk(q); if (d != null) { balance -= d.value; if (d.value > 0) positives++; } }
            GUI.Label(new Rect(b.x + 12, b.y + 10, 500, 20), "Положительных: <b>" + positives + "/6</b>   Баланс очков: " + UITheme.Colored(balance.ToString(), balance < 0 ? UITheme.Red : UITheme.Green), theme.Label);
            quirkSearch = GUI.TextField(new Rect(b.x + 12, b.y + 34, b.width - 24, 26), quirkSearch, 40, theme.Field);
            Rect view = new Rect(b.x + 4, b.y + 66, b.width - 8, b.height - 70);
            List<QuirkDef> list = ContentDB.Instance.Quirks.FindAll(q => quirkSearch.Length == 0 || q.name.ToLower().Contains(quirkSearch.ToLower()));
            quirkScroll = GUI.BeginScrollView(view, quirkScroll, new Rect(0, 0, view.width - 20, list.Count * 58));
            float y = 0;
            foreach (QuirkDef q in list)
            {
                bool on = p.quirks.Contains(q.id);
                Rect row = new Rect(4, y, view.width - 28, 54);
                Color col = q.value > 0 ? UITheme.Green : (q.value < 0 ? UITheme.Red : UITheme.Dim);
                theme.Fill(row, on ? new Color(col.r, col.g, col.b, 0.14f) : new Color(1f, 1f, 1f, 0.02f));
                theme.Fill(new Rect(row.x, row.y, 3, row.height), col);
                GUI.Label(new Rect(row.x + 10, row.y + 4, row.width - 80, 18), "<b>" + UITheme.Colored(q.name, col) + "</b>", theme.Small);
                GUI.Label(new Rect(row.x + 10, row.y + 22, row.width - 80, 32), UITheme.Colored(q.desc, UITheme.Dim), theme.Small);
                GUI.Label(new Rect(row.xMax - 70, row.y + 4, 64, 18), (q.value > 0 ? "+" : "") + q.value + " оч.", theme.Right);
                if (GUI.Button(row, "", GUIStyle.none))
                {
                    if (on) p.quirks.Remove(q.id);
                    else if (q.value <= 0 || positives < 6) p.quirks.Add(q.id);
                }
                y += 58;
            }
            GUI.EndScrollView();
        }

        void CreatorBio(CharacterProfile p, Rect b)
        {
            GUI.Label(new Rect(b.x + 12, b.y + 10, b.width - 24, 20), "Прошлое и характер персонажа (видно при осмотре):", theme.Dimmed);
            p.bio = GUI.TextArea(new Rect(b.x + 12, b.y + 34, b.width - 24, b.height - 48), p.bio ?? "", 1500, theme.Area);
        }

        static readonly string[] LoadoutItems = { "/obj/item/flashlight", "/obj/item/analyzer", "/obj/item/multitool", "/obj/item/screwdriver", "/obj/item/wrench",
                                                   "/obj/item/stack/medical/bruise_pack", "/obj/item/extinguisher", "/obj/item/crowbar", "/obj/item/stock_parts/cell/high", "/obj/item/tank/internals/oxygen" };

        void CreatorLoadout(CharacterProfile p, Rect b)
        {
            int points = 8 - p.loadout.Count * 2;
            GUI.Label(new Rect(b.x + 12, b.y + 10, b.width - 24, 20), "Личные вещи в рюкзаке. Осталось очков: <b>" + points + "</b>", theme.Label);
            float y = b.y + 40;
            foreach (string t in LoadoutItems)
            {
                ItemDef d = ContentDB.Instance.Item(t);
                if (d == null) continue;
                bool on = p.loadout.Contains(t);
                Rect row = new Rect(b.x + 10, y, b.width - 20, 40);
                theme.Fill(row, on ? new Color(0.1f, 0.5f, 0.55f, 0.18f) : new Color(1f, 1f, 1f, 0.02f));
                theme.Sprite(new Rect(row.x + 4, row.y + 4, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(row.x + 44, row.y + 4, row.width - 150, 18), "<b>" + d.name + "</b>", theme.Small);
                GUI.Label(new Rect(row.x + 44, row.y + 21, row.width - 150, 18), UITheme.Colored(d.desc, UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(row.xMax - 96, row.y + 6, 90, 28), on ? "Убрать" : "Взять · 2", on ? theme.ButtonDanger : theme.Button))
                {
                    if (on) p.loadout.Remove(t);
                    else if (points >= 2) p.loadout.Add(t);
                }
                y += 44;
                if (y > b.yMax - 44) break;
            }
        }

        // ------------------------------------------------------------ job board

        static readonly string[][] BoardColumns =
        {
            new[] { "command", "medical" },
            new[] { "supply", "security", "robotics" },
            new[] { "engineering", "science", "service", "civilian" },
        };

        void DrawJobs()
        {
            MenuShade();
            Rect r = new Rect(16, 16, W - 32, H - 32);
            theme.Panel(r, "Выберите профессию · " + game.Profile.name, UITheme.Teal);
            Block(r);
            JobDef sel = game.SelectedJob;
            Rect info = new Rect(r.x + 10, r.y + 46, 300, r.height - 104);
            theme.BoxLight(info);
            if (sel == null) GUI.Label(new Rect(info.x + 12, info.y + 12, 276, 80), UITheme.Colored("Профессия не выбрана. Выберите должность справа, чтобы увидеть описание, доступы и подчинение.", UITheme.Dim), theme.Small);
            else
            {
                DepartmentInfo d = CrewCatalog.Department(sel.department);
                theme.Sprite(new Rect(info.x + 10, info.y + 10, 110, 110), CharacterSprites.Get(game.Profile, sel)[0]);
                GUI.Label(new Rect(info.x + 128, info.y + 18, 166, 24), "<b>" + sel.name + "</b>", theme.H1);
                GUI.Label(new Rect(info.x + 128, info.y + 46, 166, 20), UITheme.Colored(d.Name, d.Color), theme.Small);
                GUI.Label(new Rect(info.x + 128, info.y + 66, 166, 36), UITheme.Colored(sel.title + (sel.head ? " · глава" : ""), UITheme.Dim), theme.Small);
                float y = info.y + 130;
                GUI.Label(new Rect(info.x + 12, y, 276, 60), JobBonus(sel.department), theme.Small);
                y += 64;
                string skills = "";
                foreach (SkillValue s in sel.skills) skills += SkillName(s.id) + " " + s.value + "  ";
                GUI.Label(new Rect(info.x + 12, y, 276, 40), "Навыки: " + (skills.Length > 0 ? skills : "базовые"), theme.Small);
                y += 40;
                GUI.Label(new Rect(info.x + 12, y, 276, 20), "Доступов на ID-карте: " + sel.access.Length, theme.Small);
                y += 20;
                GUI.Label(new Rect(info.x + 12, y, 276, 20), "Рация: " + d.Channel + " (" + d.RadioKey + ")", theme.Small);
                y += 20;
                if (!string.IsNullOrEmpty(sel.supervisors)) GUI.Label(new Rect(info.x + 12, y, 276, 36), UITheme.Colored("Подчиняется: " + sel.supervisors, UITheme.Dim), theme.Small);
            }

            float bx = info.xMax + 12, colW = (r.xMax - bx - 12 - 2 * 10) / 3f;
            for (int c = 0; c < 3; c++)
            {
                float y = r.y + 46;
                foreach (string dept in BoardColumns[c])
                {
                    List<JobDef> jobs = game.Catalog.Jobs.FindAll(j => j.department == dept);
                    if (jobs.Count == 0) continue;
                    DepartmentInfo d = CrewCatalog.Department(dept);
                    float h = 32 + jobs.Count * 26;
                    Rect box = new Rect(bx + c * (colW + 10), y, colW, h);
                    theme.BoxLight(box);
                    theme.Fill(new Rect(box.x, box.y, box.width, 2), d.Color);
                    GUI.Label(new Rect(box.x + 10, box.y + 6, colW - 20, 20), "<b>" + UITheme.Colored(d.Name, d.Color) + "</b>", theme.H2);
                    float jy = box.y + 30;
                    foreach (JobDef j in jobs)
                    {
                        string slots = j.slots >= 99 ? "∞" : ("0/" + j.slots);
                        bool chosen = sel == j;
                        string name = j.head ? UITheme.Colored(j.name, UITheme.Gold) : j.name;
                        if (GUI.Button(new Rect(box.x + 4, jy, colW - 8, 24), name, chosen ? theme.TabActive : theme.Tab)) { game.SelectedJob = j; game.Profile.jobId = j.id; game.Sound.Click(); }
                        GUI.Label(new Rect(box.xMax - 60, jy + 3, 52, 18), UITheme.Colored(slots, UITheme.Dim), theme.Right);
                        jy += 26;
                    }
                    y += h + 10;
                }
            }
            if (!string.IsNullOrEmpty(game.LoadError))
                GUI.Label(new Rect(info.x, r.yMax - 84, r.width - 30, 30), UITheme.Colored("Ошибка загрузки: " + game.LoadError, UITheme.Red), theme.Small);
            if (GUI.Button(new Rect(info.x, r.yMax - 48, 160, 34), "◄ Меню", theme.Button)) game.Phase = GamePhase.MainMenu;
            if (GUI.Button(new Rect(info.x + 170, r.yMax - 48, 200, 34), "Персонаж", theme.Button)) { editingSlot = CharacterSlots.Current; game.Phase = GamePhase.Creator; }
            GUI.enabled = sel != null;
            if (GUI.Button(new Rect(r.xMax - 270, r.yMax - 48, 256, 34), "Отправиться на станцию", theme.ButtonPrimary))
            {
                game.Phase = GamePhase.Loading;
                StartCoroutine(LoadNextFrame());
            }
            GUI.enabled = true;
        }

        System.Collections.IEnumerator LoadNextFrame()
        {
            yield return null;
            game.StartShift();
        }

        static string JobBonus(string dept)
        {
            switch (dept)
            {
                case "command": return "Широкий доступ, приказы подчинённым (O), смена кода угрозы на коммуникационной консоли.";
                case "security": return "Дубинка, наручники, дизейблер. Консоль записей СБ, ордера, бриг. Видите метку розыска.";
                case "engineering": return "Набор инструментов. Ремонт APC, ламп и машин быстрее, двигатель и пробоины — ваша работа.";
                case "science": return "Анализатор. Консоль РНД, протолат, деструктивный анализатор, исследования техвеба.";
                case "robotics": return "Инструменты. Экзофаб, сборка киборгов, MODsuit и меха «Рипли», ремонт киборгов.";
                case "medical": return "Аптечки. Лечение раненых, реанимация, монитор экипажа.";
                case "supply": return "Заказы на консоли карго, снабжение отделов материалами.";
                case "service": return "Кухня, бар, гидропоника или уборка — от вас зависят еда и порядок на станции.";
                default: return "Свободная роль: помогайте отделам, берите задачи.";
            }
        }

        static string SkillName(string id)
        {
            switch (id)
            {
                case "engineering": return "Инженерия";
                case "science": return "Наука";
                case "robotics": return "Робототехника";
                case "medicine": return "Медицина";
                case "combat": return "Бой";
                case "social": return "Общение";
                case "logistics": return "Логистика";
                case "piloting": return "Пилотирование";
                case "cooking": return "Готовка";
                case "botany": return "Ботаника";
                default: return id;
            }
        }
    }
}
