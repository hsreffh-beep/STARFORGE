using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The character editor's tabs after BM's character setup: identity with the PDA and gear, background texts,
    /// looks (body colours and size, eyes and hair, body parts), markings per body part, modifications (prostheses
    /// and organs), speech and voice with languages, and the loadout by category.
    /// </summary>
    public partial class StationUI
    {
        static List<KeyValuePair<string, string>> Choices(params string[] items)
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            foreach (string s in items) l.Add(new KeyValuePair<string, string>(s, s));
            return l;
        }

        float CtHeader(float x, float y, float w, string title, string note)
        {
            theme.Fill(new Rect(x, y + 2, 3, 18), Enamel.Amber);
            GUI.Label(new Rect(x + 10, y, w - 10, 22), "<b>" + title + "</b>" + (string.IsNullOrEmpty(note) ? "" : "  " + UITheme.Colored(note, UITheme.Dim)), theme.H2);
            return y + 30f;
        }

        float CtToggle(float x, float y, float w, string label, ref bool v)
        {
            v = theme.Toggle(new Rect(x, y, Mathf.Min(w, 460f), 26f), label, v);
            return y + 30f;
        }

        float CtText(float x, float y, float w, string label, ref string v, int max)
        {
            GUI.Label(new Rect(x, y + 5, 130, 20), label, theme.Label);
            v = GUI.TextField(new Rect(x + 130, y, w - 130, 28), v ?? "", max, theme.Field);
            return y + 36f;
        }

        float creatorPageHeight = 900f;

        void BeginCreatorPage(Rect b, out float x, out float y, out float w)
        {
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            creatorScroll = GUI.BeginScrollView(view, creatorScroll, new Rect(0, 0, view.width - 20, creatorPageHeight));
            x = 10; y = 8; w = view.width - 40;
        }

        void EndCreatorPage(float y)
        {
            if (Event.current.type == EventType.Repaint) creatorPageHeight = y + 30f;
            GUI.EndScrollView();
        }

        // ------------------------------------------------------------ identity, PDA, gear

        static readonly Color[] BloodColors =
        {
            new Color(0.55f, 0.02f, 0.02f), new Color(0.2f, 0.45f, 0.95f), new Color(0.2f, 0.75f, 0.25f), new Color(0.6f, 0.2f, 0.8f),
            new Color(0.95f, 0.75f, 0.1f), new Color(0.9f, 0.9f, 0.9f), new Color(0.05f, 0.05f, 0.05f), new Color(1f, 0.45f, 0.7f),
        };
        static readonly Color[] PdaColors =
        {
            new Color(0.36f, 0.75f, 0.65f), new Color(0.94f, 0.65f, 0.24f), new Color(0.44f, 0.64f, 0.85f), new Color(0.88f, 0.33f, 0.25f),
            new Color(0.71f, 0.55f, 1f), new Color(0.6f, 0.82f, 0.29f), new Color(0.9f, 0.9f, 0.9f),
        };

        void CreatorIdentity(CharacterProfile p, Rect b)
        {
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            y = CtHeader(x, y, w, "Личность", null);
            GUI.Label(new Rect(x, y + 5, 130, 20), "Имя", theme.Label);
            p.name = GUI.TextField(new Rect(x + 130, y, w - 130 - 110, 28), p.name, 40, theme.Field);
            if (GUI.Button(new Rect(x + w - 104, y, 104, 28), "Случайное", theme.Button)) p.name = CharacterProfile.RandomName(new System.Random(), p.species, p.female);
            y += 38;
            GUI.Label(new Rect(x, y + 5, 130, 20), "Возраст: " + p.age, theme.Label);
            p.age = Mathf.RoundToInt(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.age, 21f, 80f));
            y += 36;
            y = CtToggle(x, y, w, "Без имени (до проверки ID-карты — «Неизвестный»)", ref p.noName);
            y = CtToggle(x, y, w, "Скрывать ckey в списках", ref p.hideCkey);
            y = CtToggle(x, y, w, "Свой цвет крови", ref p.customBlood);
            if (p.customBlood) p.bloodColor = ColorRow("blood", x, ref y, w, "Цвет крови", BloodColors, p.bloodColor);
            y = CtToggle(x, y, w, "Скафандры имеют хвост", ref p.suitTail);
            y += 8;
            y = CtHeader(x, y, w, "КПК", "цвет и вид интерфейса, звонок");
            p.pdaColor = ColorRow("pda", x, ref y, w, "Цвет интерфейса", PdaColors, p.pdaColor);
            CharacterProfile pp = p;
            p.pdaStyle = OptionRow(x, y, w, "Стиль КПК", Choices("Классический", "Моно", "Ретро-терминал", "Стекло", "Минимал"), p.pdaStyle, false, v => pp.pdaStyle = v); y += 38;
            p.pdaModel = OptionRow(x, y, w, "Модель КПК", Choices("Стандартный", "Тонкий", "Защищённый", "Раскладной", "Наручный"), p.pdaModel, false, v => pp.pdaModel = v); y += 38;
            p.pdaRingtone = OptionRow(x, y, w, "Рингтон", Choices("Бип", "Трель", "Звонок", "Хонк", "Писк", "Аккорд", "Тишина"), p.pdaRingtone, false, v => pp.pdaRingtone = v); y += 38;
            p.pdaTheme = OptionRow(x, y, w, "Тема КПК", Choices("Нанотрейзен", "Тёмная", "Светлая", "Синдикат", "Терминал", "Ретро"), p.pdaTheme, false, v => pp.pdaTheme = v); y += 46;
            y = CtHeader(x, y, w, "Одежда и снаряжение", null);
            p.backpack = OptionRow(x, y, w, "Рюкзак", Choices("Рюкзак", "Сумка через плечо", "Вещмешок", "Отдельская сумка", "Без сумки"), p.backpack, false, v => pp.backpack = v); y += 38;
            p.uplink = OptionRow(x, y, w, "Место аплинка", Choices("КПК", "Наушник", "Ручка", "Имплант"), p.uplink, false, v => pp.uplink = v); y += 38;
            p.jumpsuit = OptionRow(x, y, w, "Стиль комбинезона", Choices("Комбинезон", "Юбка-комбинезон"), p.jumpsuit, false, v => pp.jumpsuit = v); y += 38;
            GUI.Label(new Rect(x, y, w, 40), UITheme.Colored("Все персонажи — взрослые сотрудники NanoTrasen (21+). Аплинк выдаётся только агентам Синдиката.", UITheme.Dim), theme.Small);
            y += 40;
            EndCreatorPage(y);
        }

        // ------------------------------------------------------------ background

        static readonly string[] BackgroundNames = { "Описание при осмотре", "Описание силикона", "Запах (если понюхать)", "Предыстория вида", "ООС-заметки", "Эмоут смерти", "Записи СБ", "Медицинские записи" };

        void CreatorBackground(CharacterProfile p, Rect b)
        {
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            y = CtHeader(x, y, w, "Прошлое", "видно при осмотре, в консолях записей и в OOC");
            string[] vals = { p.flavor, p.flavorSilicon, p.smell, p.speciesLore, p.oocNotes, p.deathEmote, p.secRecord, p.medRecord };
            int[] heights = { 96, 60, 40, 80, 60, 30, 80, 80 };
            int[] limits = { 1500, 800, 300, 1500, 800, 120, 1500, 1500 };
            for (int i = 0; i < vals.Length; i++)
            {
                GUI.Label(new Rect(x, y, w, 20), BackgroundNames[i] + UITheme.Colored("  " + (vals[i] ?? "").Length + "/" + limits[i], UITheme.Dim), theme.Label);
                y += 22;
                vals[i] = GUI.TextArea(new Rect(x, y, w, heights[i]), vals[i] ?? "", limits[i], theme.Area);
                y += heights[i] + 10;
            }
            p.flavor = vals[0]; p.flavorSilicon = vals[1]; p.smell = vals[2]; p.speciesLore = vals[3]; p.oocNotes = vals[4]; p.deathEmote = vals[5]; p.secRecord = vals[6]; p.medRecord = vals[7];
            p.bio = p.flavor;   // the old single text is the examine text
            EndCreatorPage(y);
        }

        // ------------------------------------------------------------ looks

        void CreatorAppearance(CharacterProfile p, Rect b)
        {
            b = AppearancePages(p, b);
            if (appearancePage == 1) { CreatorAnatomy(p, b); return; }
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            CharacterProfile ap = p;
            y = CtHeader(x, y, w, "Внешность", null);
            GUI.Label(new Rect(x, y + 5, 130, 20), "Пол", theme.Label);
            if (GUI.Button(new Rect(x + 130, y, 140, 30), "Мужской", !p.female ? theme.ButtonPrimary : theme.Button)) p.female = false;
            if (GUI.Button(new Rect(x + 276, y, 140, 30), "Женский", p.female ? theme.ButtonPrimary : theme.Button)) p.female = true;
            y += 40;
            string was = p.species;
            string chosen = OptionRow(x, y, w, "Вид", SpeciesOptions(), p.species, false, id => SetSpecies(ap, id));
            if (chosen != was) SetSpecies(p, chosen);
            y += 40;
            y = CtText(x, y, w, "Своя раса", ref p.customSpecies, 40);
            y = CtToggle(x, y, w, "Продвинутые цвета (свой цвет у каждой части)", ref p.advancedColors);
            y = CtToggle(x, y, w, "Чужие части (уши, хвосты других видов)", ref p.alienParts);
            y = CtToggle(x, y, w, "Разрешить свечение (глаза и маркинги светятся в темноте)", ref p.allowGlow);
            if (GUI.Button(new Rect(x + 130, y, 200, 28), "Случайное тело", theme.Button)) game.RandomizeProfile();
            y += 42;

            y = CtHeader(x, y, w, "Цвет тела и размер", null);
            bool human = p.species == "human";
            p.skin = ColorRow("skin", x, ref y, w, human ? "Кожа" : "Чешуя / мех", human ? CharacterProfile.SkinTones : CharacterProfile.ScaleTones, p.skin);
            p.mutant1 = ColorRow("m1", x, ref y, w, "Основной цвет", CharacterProfile.HairColors, p.mutant1);
            p.mutant2 = ColorRow("m2", x, ref y, w, "Вторичный цвет", CharacterProfile.SkinTones, p.mutant2);
            p.mutant3 = ColorRow("m3", x, ref y, w, "Третичный цвет", CharacterProfile.EyeColors, p.mutant3);
            GUI.Label(new Rect(x, y + 5, 130, 20), "Размер: " + Mathf.RoundToInt(p.bodySize * 100f) + "%", theme.Label);
            p.bodySize = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.bodySize, 0.5f, 2f) * 20f) / 20f;
            y += 32;
            GUI.Label(new Rect(x, y + 5, 130, 20), "Нормализ.: " + Mathf.RoundToInt(p.normalSize * 100f) + "%", theme.Label);
            p.normalSize = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.normalSize, 0.8f, 1.2f) * 20f) / 20f;
            y += 32;
            GUI.Label(new Rect(x, y + 5, 130, 20), "Вес: " + p.weight + " кг", theme.Label);
            p.weight = Mathf.RoundToInt(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.weight, 35f, 200f));
            y += 40;

            y = CtHeader(x, y, w, "Глаза и волосы", null);
            p.eyeShape = OptionRow(x, y, w, "Форма глаз", Choices("Обычные", "Узкие", "Круглые", "Миндалевидные", "Кошачьи", "Без зрачков"), p.eyeShape, false, v => ap.eyeShape = v); y += 38;
            y = CtToggle(x, y, w, "Светящиеся глаза", ref p.eyeGlow);
            y = CtToggle(x, y, w, "Гетерохромия", ref p.heterochromia);
            p.eyes = ColorRow("eyes", x, ref y, w, p.heterochromia ? "Левый глаз" : "Глаза", CharacterProfile.EyeColors, p.eyes);
            if (p.heterochromia) p.eyesRight = ColorRow("eyesr", x, ref y, w, "Правый глаз", CharacterProfile.EyeColors, p.eyesRight);
            if (game.Catalog.Hair.Count > 0) p.hair = OptionRow(x, y, w, "Причёска", HairOptions(), p.hair, false, id => ap.hair = id);
            y += 38;
            p.hairColor = ColorRow("hair", x, ref y, w, "Цвет волос", CharacterProfile.HairColors, p.hairColor);
            p.facial = OptionRow(x, y, w, "Борода", AppOptions(AppearanceDB.Facial), p.facial, true, id => ap.facial = id);
            y += 38;
            if (!string.IsNullOrEmpty(p.facial))
            {
                y = CtToggle(x + 130, y, w - 130, "Цвет как у волос", ref p.facialMatchHair);
                if (!p.facialMatchHair) p.facialColor = ColorRow("facial", x, ref y, w, "Цвет бороды", CharacterProfile.HairColors, p.facialColor);
            }
            p.gradient = OptionRow(x, y, w, "Градиент", AppOptions(AppearanceDB.Gradients), p.gradient, true, id => ap.gradient = id);
            y += 38;
            if (!string.IsNullOrEmpty(p.gradient)) p.gradientColor = ColorRow("grad", x, ref y, w, "Цвет градиента", CharacterProfile.HairColors, p.gradientColor);
            y += 8;

            y = CtHeader(x, y, w, "Части тела", p.advancedColors ? "у каждой свой цвет" : "цвета — основной/вторичный/третичный");
            p.tail = OptionRow(x, y, w, "Хвост", AccessoryOptions("tails"), p.tail, true, id => ap.tail = id); y += 36;
            if (p.advancedColors && !string.IsNullOrEmpty(p.tail)) { p.tailColor1 = ColorRow("tail1", x, ref y, w, "Основной цвет", CharacterProfile.HairColors, p.tailColor1); p.tailColor2 = ColorRow("tail2", x, ref y, w, "Вторичный цвет", CharacterProfile.HairColors, p.tailColor2); }
            p.ears = OptionRow(x, y, w, "Уши", AccessoryOptions("ears"), p.ears, true, id => ap.ears = id); y += 36;
            if (p.advancedColors && !string.IsNullOrEmpty(p.ears)) { p.earsColor1 = ColorRow("ears1", x, ref y, w, "Основной цвет", CharacterProfile.HairColors, p.earsColor1); p.earsColor2 = ColorRow("ears2", x, ref y, w, "Вторичный цвет", CharacterProfile.HairColors, p.earsColor2); }
            p.snout = OptionRow(x, y, w, "Морда", AccessoryOptions("snouts"), p.snout, true, id => ap.snout = id); y += 36;
            if (p.advancedColors && !string.IsNullOrEmpty(p.snout)) { p.snoutColor1 = ColorRow("snout1", x, ref y, w, "Основной цвет", CharacterProfile.HairColors, p.snoutColor1); p.snoutColor2 = ColorRow("snout2", x, ref y, w, "Вторичный цвет", CharacterProfile.HairColors, p.snoutColor2); }
            p.legs = OptionRow(x, y, w, "Ноги", Choices("Обычные", "Пальцеходящие", "Птичьи"), p.legs, false, v => ap.legs = v); y += 36;
            p.wings = OptionRow(x, y, w, "Декор. крылья", AccessoryOptions("wings"), p.wings, true, id => ap.wings = id); y += 36;
            if (p.advancedColors && !string.IsNullOrEmpty(p.wings)) p.wingsColor = ColorRow("wings", x, ref y, w, "Цвет", CharacterProfile.HairColors, p.wingsColor);
            p.frills = OptionRow(x, y, w, "Гребень", AccessoryOptions("frills"), p.frills, true, id => ap.frills = id); y += 36;
            p.spine = OptionRow(x, y, w, "Шея и позвоночник", Choices("Нет", "Гребень", "Шипы", "Пластины"), string.IsNullOrEmpty(p.spine) ? "Нет" : p.spine, false, v => ap.spine = v); y += 36;
            if (p.spine == "Нет") p.spine = "";
            if (!string.IsNullOrEmpty(p.spine)) p.spineColor = ColorRow("spine", x, ref y, w, "Цвет", CharacterProfile.HairColors, p.spineColor);
            p.taur = OptionRow(x, y, w, "Тело тавра", Choices("Нет", "Нага", "Конь", "Олень", "Волк", "Кот", "Дрейк", "Паук"), string.IsNullOrEmpty(p.taur) ? "Нет" : p.taur, false, v => ap.taur = v); y += 36;
            if (p.taur == "Нет") p.taur = "";
            p.meat = OptionRow(x, y, w, "Тип мяса", Choices("Обычное", "Ящериное", "Птичье", "Синтетическое", "Растительное"), p.meat, false, v => ap.meat = v); y += 36;
            p.horns = OptionRow(x, y, w, "Рога", AccessoryOptions("horns"), p.horns, true, id => ap.horns = id); y += 36;
            if (p.advancedColors && !string.IsNullOrEmpty(p.horns)) p.hornsColor = ColorRow("horns", x, ref y, w, "Цвет", CharacterProfile.HairColors, p.hornsColor);
            if (!string.IsNullOrEmpty(p.taur)) { GUI.Label(new Rect(x + 130, y, w - 130, 20), UITheme.Colored("Тело тавра пока видно только при осмотре: спрайтов тавров в игре ещё нет.", UITheme.Dim), theme.Small); y += 24; }
            EndCreatorPage(y);
        }

        // ------------------------------------------------------------ markings

        /// <summary>One marking's block: its name line and three colour rows, plus the open colour editor.</summary>
        float MarkEntryH(int gi)
        {
            float hh = 30f + 3f * 34f + 6f;
            if (colorOpen != null && colorOpen.StartsWith("mk" + gi) && colorOpen.Length == ("mk" + gi).Length + 1) hh += 124f;
            return hh;
        }

        static readonly string[] ZoneNamesRu = { "Голова", "Грудь", "Левая рука", "Правая рука", "Левая нога", "Правая нога" };

        void CreatorMarkings(CharacterProfile p, Rect b)
        {
            if (p.markings == null) p.markings = new List<MarkingEntry>();
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            y = CtHeader(x, y, w, "Маркинги и татуировки", "по частям тела, в три цвета");
            CharacterProfile mp = p;
            if (GUI.Button(new Rect(x, y, 230, 28), "+ Добавить на всё тело…", theme.Button))
                OpenPicker("Маркинг на всё тело", AppOptions(AppearanceDB.Markings), "", id =>
                {
                    foreach (string z in StationSim.Zones) mp.markings.Add(new MarkingEntry { zone = z, id = id, color = mp.mutant1, color2 = mp.mutant2, color3 = mp.mutant3 });
                });
            if (GUI.Button(new Rect(x + 236, y, 200, 28), "Удалить все маркинги", theme.ButtonDanger)) p.markings.Clear();
            y += 38;
            float colW = (w - 12f) / 2f;
            float rowY = y, maxH = 0f;
            for (int z = 0; z < 6; z++)
            {
                string zone = StationSim.Zones[z];
                float cx = x + (z % 2) * (colW + 12f);
                if (z % 2 == 0 && z > 0) { rowY += maxH + 12f; maxH = 0f; }
                float cy = rowY;
                List<MarkingEntry> mine = p.markings.FindAll(m => m.zone == zone);
                float h = 64f;
                if (mine.Count == 0) h += 30f;
                foreach (MarkingEntry mm in mine) h += MarkEntryH(p.markings.IndexOf(mm));
                theme.Fill(new Rect(cx, cy, colW, h), new Color(0f, 0f, 0f, 0.18f));
                theme.Fill(new Rect(cx, cy, colW, 1), UITheme.Line);
                GUI.Label(new Rect(cx + 8, cy + 6, colW - 120, 22), "<b>" + ZoneNamesRu[z] + "</b>", theme.Label);
                if (mine.Count > 0 && GUI.Button(new Rect(cx + colW - 96, cy + 4, 90, 24), "Очистить", theme.ButtonDanger)) p.markings.RemoveAll(m => m.zone == zone);
                string zz = zone;
                if (GUI.Button(new Rect(cx + 8, cy + 32, colW - 16, 26), "+ Добавить маркинг…", theme.Button))
                    OpenPicker("Маркинг: " + ZoneNamesRu[z], AppOptions(AppearanceDB.Markings), "", id => mp.markings.Add(new MarkingEntry { zone = zz, id = id, color = mp.mutant1, color2 = mp.mutant2, color3 = mp.mutant3 }));
                float iy = cy + 64f;
                if (mine.Count == 0) GUI.Label(new Rect(cx + 8, iy, colW - 16, 20), UITheme.Colored("На этой части тела нет разметок.", UITheme.Dim), theme.Small);
                for (int i = 0; i < mine.Count; i++)
                {
                    MarkingEntry me = mine[i];
                    int gi = p.markings.IndexOf(me);
                    Rect row = new Rect(cx + 8, iy, colW - 16, MarkEntryH(gi) - 6f);
                    theme.Fill(row, new Color(1f, 1f, 1f, 0.03f));
                    GUI.Label(new Rect(row.x + 6, row.y + 2, 30, 20), UITheme.Colored("#" + (gi + 1), UITheme.Dim), theme.Small);
                    if (GUI.Button(new Rect(row.x + 36, row.y + 2, 24, 22), "▲", theme.Button) && gi > 0) { p.markings.RemoveAt(gi); p.markings.Insert(gi - 1, me); }
                    if (GUI.Button(new Rect(row.x + 62, row.y + 2, 24, 22), "▼", theme.Button) && gi < p.markings.Count - 1) { p.markings.RemoveAt(gi); p.markings.Insert(gi + 1, me); }
                    if (GUI.Button(new Rect(row.xMax - 28, row.y + 2, 24, 22), "×", theme.ButtonDanger)) { p.markings.Remove(me); break; }
                    AppearanceDef d = AppearanceDB.Find(AppearanceDB.Markings, me.id);
                    Rect nm = new Rect(row.x + 92, row.y + 2, row.width - 126, 22);
                    theme.Fill(nm, Color.Lerp(Enamel.Body, Color.black, 0.25f));
                    GUI.Label(new Rect(nm.x + 6, nm.y + 2, nm.width - 8, 20), d != null ? AppearanceDB.Ru(d.name) : me.id, theme.Small);
                    MarkingEntry pick = me;
                    if (GUI.Button(nm, "", GUIStyle.none)) OpenPicker("Маркинг", AppOptions(AppearanceDB.Markings), me.id, id => pick.id = id);
                    // BM colour pick per channel: presets and your palette in a row, the HSV + hex editor under it, seen live on the doll
                    Color[] mkPresets = { p.mutant1, p.mutant2, p.mutant3, p.skin, p.hairColor, Color.white, new Color(0.1f, 0.1f, 0.1f), new Color(0.75f, 0.15f, 0.15f), new Color(0.2f, 0.45f, 0.85f) };
                    float ry = row.y + 28f;
                    me.color = ColorRow("mk" + gi + "a", row.x + 4, ref ry, row.width - 8, "Основной", mkPresets, me.color);
                    me.color2 = ColorRow("mk" + gi + "b", row.x + 4, ref ry, row.width - 8, "Второй", mkPresets, me.color2);
                    me.color3 = ColorRow("mk" + gi + "c", row.x + 4, ref ry, row.width - 8, "Третий", mkPresets, me.color3);
                    iy += MarkEntryH(gi);
                }
                maxH = Mathf.Max(maxH, h);
            }
            y = rowY + maxH + 16f;
            EndCreatorPage(y);
        }

        /// <summary>The next colour after this one in the palette row (body tones, hair colours, the player's own).</summary>
        Color NextPaletteColor(Color c)
        {
            List<Color> all = new List<Color>();
            all.AddRange(CharacterProfile.HairColors);
            all.AddRange(CharacterProfile.SkinTones);
            all.AddRange(CharacterProfile.ScaleTones);
            all.AddRange(UserPalette());
            all.Add(Color.white);
            int i = all.FindIndex(a => Same(a, c));
            return all[(i + 1) % all.Count];
        }

        // ------------------------------------------------------------ modifications

        void CreatorMods(CharacterProfile p, Rect b)
        {
            if (p.limbs == null || p.limbs.Length != 4) p.limbs = new[] { "", "", "", "" };
            if (p.organs == null || p.organs.Length != 6) p.organs = new[] { "", "", "", "", "", "" };
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            y = CtHeader(x, y, w, "Конечности", null);
            GUI.Label(new Rect(x, y, w, 52), UITheme.Colored("Протез — дешёвая кибернетика: держит 20 урона вместо 50, не лечится лекарствами (только сваркой и кабелями), ЭМИ его обжигает и оглушает, зато он не получает ран и не кровоточит.", UITheme.Dim), theme.Small);
            y += 52;
            List<KeyValuePair<string, string>> limbOpts = new List<KeyValuePair<string, string>>();
            limbOpts.Add(new KeyValuePair<string, string>("", "Своя"));
            foreach (string br in CharacterProfile.Prostheses) limbOpts.Add(new KeyValuePair<string, string>(br, "Протез: " + br));
            CharacterProfile lp = p;
            for (int i = 0; i < 4; i++)
            {
                int li = i;
                p.limbs[i] = OptionRow(x, y, w, CharacterProfile.LimbNames[i], limbOpts, p.limbs[i] ?? "", false, v => lp.limbs[li] = v);
                if (!string.IsNullOrEmpty(p.limbs[i])) theme.Fill(new Rect(x + w - 8, y + 4, 8, 20), CharacterProfile.ProsthesisColor(p.limbs[i]));
                y += 38;
            }
            y += 8;
            y = CtHeader(x, y, w, "Органы", "кибернетические чувствительны к ЭМИ");
            for (int i = 0; i < 6; i++)
            {
                int oi = i;
                string cur = string.IsNullOrEmpty(p.organs[i]) ? CharacterProfile.OrganKinds[0] : p.organs[i];
                string n = OptionRow(x, y, w, CharacterProfile.OrganNames[i], Choices(CharacterProfile.OrganKinds), cur, false, v => lp.organs[oi] = v == CharacterProfile.OrganKinds[0] ? "" : v);
                p.organs[i] = n == CharacterProfile.OrganKinds[0] ? "" : n;
                y += 38;
            }
            GUI.Label(new Rect(x, y, w, 60), UITheme.Colored("Улучшенные кибернетические глаза защищают от вспышек. Под ЭМИ кибер-глаза слепнут, кибер-уши сбивают с толку, кибер-сердце сбивает дыхание; протезы обжигает, человека сбивает с ног.", UITheme.Dim), theme.Small);
            y += 60;
            EndCreatorPage(y);
        }

        // ------------------------------------------------------------ speech and voice

        string langSearch = "";

        /// <summary>BM's language descriptions in Russian (by the language's English name).</summary>
        static readonly Dictionary<string, string> LangRu = new Dictionary<string, string>
        {
            { "Rachnidian", "Язык пауков: множество конечностей в тонких, танцевальных движениях. Свист и удары различимы даже по радио." },
            { "Beachtongue", "Древний язык далёкой Пляжной Планеты. Люди волшебным образом овладевают им под действием космических наркотиков." },
            { "Draconic", "Общий язык ящеролюдей, сложенный из шипения и сухого треска." },
            { "Dwarvish", "Язык дварфов." },
            { "Encoded Audio Language", "Эффективный язык закодированных тонов, разработанный синтетиками и киборгами." },
            { "Chimpanzee", "Угггх-угггх-мраххх." },
            { "Mushroom", "Язык из периодических выбросов споронасыщенного воздуха." },
            { "Neo-Kanji", "Смесь древних азиатских диалектов Земли. Официальный язык паучьего клана." },
            { "Space Sign Language", "Те, кто не может говорить, могут выучить его вместо речи." },
            { "Slime", "Мелодичный и сложный язык слизней. Часть нот не слышна человеку." },
            { "Sylvan", "Сложный древний язык существ, похожих на лозу." },
            { "Siiktajr", "Традиционный язык Ахдомая из выразительного воя и щебета. Родной для таярян." },
            { "Voltaic", "Искрящийся язык, созданный управлением электрическим разрядом." },
            { "Canilunzt", "Гортанный язык системы Ваззенд: рыки, лай, визг и движения ушами и хвостом." },
            { "Xenomorph", "Общий язык ксеноформов." },
            { "Acratarian", "Основной язык Акратара, планеты Акрадоров в системе Триос." },
            { "Cetria", "Редкий язык кеткринов: шипение, мурлыканье и изредка рычание." },
            { "Altus Temetric", "Родной язык существ с иных миров, тех, кого человек назвал бы демоном или бесом." },
            { "Felinid", "Язык фелинидов: мурлыканье, мяуканье и шипение. Ня~" },
            { "Katzenjammer", "Модернизированный немецкий, скрещённый с австрийским, швейцарским и необерлинским." },
            { "Skrellian", "Мелодичный и сложный язык скреллов Кербалака." },
            { "Rootsong", "Скрип и шорох модулированных волн дион, понятный каждой нимфе гештальта." },
            { "Sagaru", "Основной язык сергалов с Тала: низкое шипение и горловое рычание." },
            { "Buggy", "Едва различимый язык насекомоподобных рас." },
            { "Calcic", "Рваный и рубленый язык плазменных людей. Понимают его и скелеты." },
            { "Dunmeri", "Родной язык тёмных эльфов Лаваленда." },
            { "Moffic", "Язык мотыльковых, почти невозможно разобрать." },
            { "Sol Common", "Древний земной латинский, возрождённый, чтобы дать человечеству самобытность." },
            { "Technorussian", "Язык русских колонистов, перемешанный с техническими терминами." },
            { "Avian", "Птичьи песни и крики, в основном приятные человеческому слуху." },
            { "Nyanese", "Межгалактический язык кошачьих, часто используемый, чтобы раздражать богов." },
            { "Marish", "Мягкий, мурлыкающий язык шейдкинов, полный протяжных слогов." },
        };

        void CreatorSpeech(CharacterProfile p, Rect b)
        {
            float x, y, w;
            BeginCreatorPage(b, out x, out y, out w);
            CharacterProfile sp = p;
            y = CtHeader(x, y, w, "Речь", null);
            y = CtText(x, y, w, "Глагол речи", ref p.sayVerb, 24);
            GUI.Label(new Rect(x + 130, y - 8, w - 130, 18), UITheme.Colored("Пусто — «говорит». Например: шипит, мурлычет, бормочет.", UITheme.Dim), theme.Small);
            y += 14;
            y = CtToggle(x, y, w, "Использовать русские глаголы", ref p.russianVerbs);
            p.accent = OptionRow(x, y, w, "Акцент", Choices("Нет", "Шипящий", "Рычащий", "Мурлыкающий", "Жужжащий", "Щёлкающий", "Скандинавский", "Южный"), string.IsNullOrEmpty(p.accent) ? "Нет" : p.accent, false, v => sp.accent = v); y += 38;
            if (p.accent == "Нет") p.accent = "";
            p.laugh = OptionRow(x, y, w, "Смех", Choices("Обычный", "Хихиканье", "Гоготание", "Мурлыканье", "Шипение", "Писк"), string.IsNullOrEmpty(p.laugh) ? "Обычный" : p.laugh, false, v => sp.laugh = v); y += 38;
            p.scream = OptionRow(x, y, w, "Крик", Choices(StationSim.ScreamTypes), string.IsNullOrEmpty(p.scream) ? "По умолчанию" : p.scream, false, v => sp.scream = v); y += 38;   // WhiteMoon scream_types
            if (p.scream == "По умолчанию") p.scream = "";
            y = CtToggle(x, y, w, "Свой цвет руначата", ref p.runechatCustom);
            if (p.runechatCustom) p.runechatColor = ColorRow("rune", x, ref y, w, "Цвет руначата", PdaColors, p.runechatColor);
            y += 6;
            y = CtHeader(x, y, w, "Голос", "звук при речи над головой");
            p.voice = OptionRow(x, y, w, "Звук голоса", Choices("Нет", "Мягкий", "Высокий", "Низкий", "Робот", "Писк", "Шёпот"), string.IsNullOrEmpty(p.voice) ? "Нет" : p.voice, false, v => sp.voice = v); y += 38;
            if (p.voice == "Нет") p.voice = "";
            GUI.Label(new Rect(x, y + 5, 130, 20), "Скорость: " + p.voiceSpeed, theme.Label);
            p.voiceSpeed = Mathf.RoundToInt(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.voiceSpeed, 1f, 16f)); y += 32;
            GUI.Label(new Rect(x, y + 5, 130, 20), "Высота: " + p.voicePitch.ToString("0.00"), theme.Label);
            p.voicePitch = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.voicePitch, 0.5f, 1.6f) * 100f) / 100f; y += 32;
            GUI.Label(new Rect(x, y + 5, 130, 20), "Разброс: " + p.voiceVariance.ToString("0.00"), theme.Label);
            p.voiceVariance = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 130, 20), p.voiceVariance, 0f, 1f) * 100f) / 100f; y += 32;
            p.deathSound = OptionRow(x, y, w, "Звук смерти", Choices("Обычный", "Хрип", "Вздох", "Тишина", "Писк"), string.IsNullOrEmpty(p.deathSound) ? "Обычный" : p.deathSound, false, v => sp.deathSound = v); y += 44;

            // languages: the species' own, plus up to three more
            if (p.languages == null) p.languages = new List<string>();
            SpeciesLanguages own = Languages.For(p.species);
            p.languages.RemoveAll(id => !Languages.Pickable(Languages.Get(id), p.species) || Array.IndexOf(own.spoken, id) >= 0);
            const int maxLang = 3;
            y = CtHeader(x, y, w, "Дополнительные языки", "не более " + maxLang + "; лишние отключатся при сохранении");
            List<string> ownNames = new List<string>();
            foreach (string id in own.spoken) ownNames.Add(Languages.Name(id));
            GUI.Label(new Rect(x, y, w, 20), UITheme.Colored("Свои языки вида: " + string.Join(", ", ownNames.ToArray()), UITheme.Dim), theme.Small);
            y += 24;
            langSearch = GUI.TextField(new Rect(x, y, w, 26), langSearch ?? "", 40, theme.Field);
            if (string.IsNullOrEmpty(langSearch)) GUI.Label(new Rect(x + 8, y + 4, w, 20), UITheme.Colored("Поиск языка по названию или описанию", UITheme.Dim), theme.Small);
            y += 32;
            string q = (langSearch ?? "").Trim().ToLowerInvariant();
            foreach (LanguageDef l in Languages.All)
            {
                if (!Languages.Pickable(l, p.species) || Array.IndexOf(own.spoken, l.id) >= 0) continue;
                string desc;
                if (!LangRu.TryGetValue(l.name ?? "", out desc)) desc = l.desc ?? "";
                if (q.Length > 0 && !(l.name ?? "").ToLowerInvariant().Contains(q) && !desc.ToLowerInvariant().Contains(q) && !Languages.Name(l.id).ToLowerInvariant().Contains(q)) continue;
                bool on = p.languages.Contains(l.id);
                GUIContent dc = new GUIContent(UITheme.Colored(desc, UITheme.Dim));
                float dh = theme.Small.CalcHeight(dc, w - 70);
                Rect row = new Rect(x, y, w, 26 + dh);
                theme.Fill(row, on ? new Color(Enamel.Teal.r, Enamel.Teal.g, Enamel.Teal.b, 0.14f) : new Color(1f, 1f, 1f, 0.02f));
                GUI.Label(new Rect(row.x + 8, row.y + 3, w - 80, 20), "<b>" + (l.name ?? l.id) + "</b>" + UITheme.Colored("  ," + l.key, UITheme.Dim), theme.Label);
                GUI.Label(new Rect(row.x + 8, row.y + 23, w - 70, dh), dc, theme.Small);
                bool want = theme.Toggle(new Rect(row.xMax - 48, row.y + 2, 48, 24), "", on);
                if (want != on)
                {
                    if (want && p.languages.Count < maxLang) p.languages.Add(l.id);
                    else if (!want) p.languages.Remove(l.id);
                }
                y += row.height + 4;
            }
            EndCreatorPage(y);
        }

        // ------------------------------------------------------------ loadout

        static readonly string[] LoadoutCats = { "Голова", "Очки", "Маска", "Шея", "Верхняя одежда", "Форма", "Перчатки", "Обувь", "Аксессуары", "Руки", "Рюкзак" };
        static readonly string[][] LoadoutPaths =
        {
            new[] { "/obj/item/clothing/head/" }, new[] { "/obj/item/clothing/glasses/" }, new[] { "/obj/item/clothing/mask/" }, new[] { "/obj/item/clothing/neck/" },
            new[] { "/obj/item/clothing/suit/" }, new[] { "/obj/item/clothing/under/" }, new[] { "/obj/item/clothing/gloves/" }, new[] { "/obj/item/clothing/shoes/" },
            new[] { "/obj/item/clothing/accessory/" },
            new[] { "/obj/item/toy/", "/obj/item/lighter", "/obj/item/storage/fancy/cigarettes", "/obj/item/pen", "/obj/item/flashlight", "/obj/item/instrument/", "/obj/item/camera", "/obj/item/canvas" },
            new[] { "/obj/item/flashlight", "/obj/item/analyzer", "/obj/item/multitool", "/obj/item/screwdriver", "/obj/item/wrench", "/obj/item/stack/medical/bruise_pack",
                    "/obj/item/extinguisher", "/obj/item/crowbar", "/obj/item/stock_parts/cell/high", "/obj/item/tank/internals/oxygen", "/obj/item/storage/box/", "/obj/item/book/", "/obj/item/reagent_containers/food/drinks/" },
        };
        /// <summary>Loadout leaves out gear that is a job's or an antagonist's (armour, space suits, weapons, special-op kits).</summary>
        static readonly string[] LoadoutBanned = { "armor", "space", "hardsuit", "syndi", "ert", "centcom", "admin", "debug", "chameleon", "deathsquad", "ninja", "wizard", "abductor",
            "cult", "clock", "nuke", "elite", "bomb", "radiation", "fire", "magboots", "combat", "swat", "riot", "sec", "hos", "warden", "captain", "spacesuit", "mod", "shielded", "bulletproof",
            "reactive", "xeno", "changeling", "thermal", "night", "meson", "chronos", "plasmaman", "envirosuit", "emergency", "yellow", "insulated", "tackler", "krav", "sneakers/marisa", "gas/syndicate" };
        const int LoadoutPoints = 10;
        int loadoutCat;
        string loadoutHover;
        string loadoutSearch = "";
        Vector2 loadoutScroll;
        Dictionary<int, List<ItemDef>> loadoutLists;

        List<ItemDef> LoadoutList(int cat)
        {
            if (loadoutLists == null) loadoutLists = new Dictionary<int, List<ItemDef>>();
            List<ItemDef> l;
            if (loadoutLists.TryGetValue(cat, out l)) return l;
            l = new List<ItemDef>();
            HashSet<string> names = new HashSet<string>();
            foreach (ItemDef d in ContentDB.Instance.Items)
            {
                if (d == null || string.IsNullOrEmpty(d.type) || string.IsNullOrEmpty(d.name)) continue;
                bool fits = false;
                foreach (string pre in LoadoutPaths[cat]) if (d.type.StartsWith(pre)) { fits = true; break; }
                if (!fits) continue;
                string t = d.type.ToLowerInvariant();
                bool banned = false;
                foreach (string bad in LoadoutBanned) if (t.Contains(bad)) { banned = true; break; }
                if (banned || AdultCatalog.IsAdult(d.type) || ContentFilter.IsAdult(d.type, d.name) || ContentFilter.IsAdult(null, d.desc)) continue;
                if (!names.Add(d.name)) continue;   // one of each look
                l.Add(d);
            }
            l.Sort((a, c) => string.Compare(a.name, c.name, StringComparison.OrdinalIgnoreCase));
            loadoutLists[cat] = l;
            return l;
        }

        void CreatorLoadoutFull(CharacterProfile p, Rect b)
        {
            int used = p.loadout.Count;
            float x = b.x + 12, y = b.y + 10, w = b.width - 24;
            GUI.Label(new Rect(x, y, w * 0.6f, 22), "Личные вещи: в рюкзаке к началу смены. Осталось очков: " + UITheme.Colored((LoadoutPoints - used).ToString(), LoadoutPoints - used > 0 ? Enamel.Teal : Enamel.Red), theme.Label);
            if (GUI.Button(new Rect(x + w - 110, y - 2, 110, 26), "Очистить", theme.ButtonDanger)) p.loadout.Clear();
            y += 28;
            // categories
            float cx = x, cy = y;
            for (int i = 0; i < LoadoutCats.Length; i++)
            {
                float cw = theme.Small.CalcSize(new GUIContent(LoadoutCats[i])).x + 22f;
                if (cx + cw > x + w) { cx = x; cy += 30; }
                if (GUI.Button(new Rect(cx, cy, cw, 26), LoadoutCats[i], loadoutCat == i ? theme.TabActive : theme.Tab)) { loadoutCat = i; loadoutScroll = Vector2.zero; }
                cx += cw + 4f;
            }
            y = cy + 32;
            bool chosenOnly = loadoutCat < 0;
            if (GUI.Button(new Rect(x, y, 160, 26), "Выбрано (" + used + ")", chosenOnly ? theme.TabActive : theme.Tab)) { loadoutCat = -1; loadoutScroll = Vector2.zero; }
            loadoutSearch = GUI.TextField(new Rect(x + 166, y, w - 166, 26), loadoutSearch ?? "", 40, theme.Field);
            if (string.IsNullOrEmpty(loadoutSearch)) GUI.Label(new Rect(x + 174, y + 4, 300, 20), UITheme.Colored("Поиск вещей", UITheme.Dim), theme.Small);
            y += 32;
            List<ItemDef> list;
            if (chosenOnly) { list = new List<ItemDef>(); foreach (string t in p.loadout) { ItemDef d = ContentDB.Instance.Item(t); if (d != null) list.Add(d); } }
            else list = LoadoutList(loadoutCat);
            string q = (loadoutSearch ?? "").Trim().ToLowerInvariant();
            if (q.Length > 0) list = list.FindAll(d => d.name.ToLowerInvariant().Contains(q) || (d.desc ?? "").ToLowerInvariant().Contains(q));
            Rect view = new Rect(b.x + 4, y, b.width - 8, b.yMax - y - 6);
            loadoutScroll = GUI.BeginScrollView(view, loadoutScroll, new Rect(0, 0, view.width - 20, list.Count * 48));
            if (Event.current.type == EventType.Repaint) loadoutHover = null;
            float ry = 0;
            int first = Mathf.Max(0, Mathf.FloorToInt(loadoutScroll.y / 48f) - 1), last = Mathf.Min(list.Count, first + Mathf.CeilToInt(view.height / 48f) + 3);
            ry = first * 48f;
            for (int i = first; i < last; i++)
            {
                ItemDef d = list[i];
                bool on = p.loadout.Contains(d.type);
                Rect row = new Rect(4, ry, view.width - 28, 44);
                if (Event.current.type == EventType.Repaint && row.Contains(Event.current.mousePosition)) loadoutHover = d.type;   // tried on the doll
                theme.Fill(row, on ? new Color(Enamel.Teal.r, Enamel.Teal.g, Enamel.Teal.b, 0.16f) : new Color(1f, 1f, 1f, 0.02f));
                theme.Sprite(new Rect(row.x + 4, row.y + 6, 32, 32), ContentDB.Instance.ItemSprite(d));
                GUI.Label(new Rect(row.x + 44, row.y + 4, row.width - 160, 18), "<b>" + d.name + "</b>", theme.Small);
                GUI.Label(new Rect(row.x + 44, row.y + 22, row.width - 160, 18), UITheme.Colored(d.desc, UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(row.xMax - 100, row.y + 8, 94, 28), on ? "Убрать" : "Взять · 1", on ? theme.ButtonDanger : theme.Button))
                {
                    if (on) p.loadout.Remove(d.type);
                    else if (used < LoadoutPoints) p.loadout.Add(d.type);
                    else Toast("Очки экипировки закончились.");
                }
                ry += 48f;
            }
            GUI.EndScrollView();
        }
    }
}
