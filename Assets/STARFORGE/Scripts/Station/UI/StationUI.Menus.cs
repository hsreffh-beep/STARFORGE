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
        static readonly string[] PreviewModes = { "Рабочая", "Повседневная", "Без одежды", "Возбуждение" };
        Vector2 creatorScroll, jobScroll, quirkScroll;
        string quirkSearch = "";
        int editingSlot;

        // ------------------------------------------------------------ main menu

        void MenuShade()
        {
            theme.Fill(new Rect(0, 0, W, H), new Color(0.02f, 0.018f, 0.015f, 0.5f));
            theme.Fill(new Rect(0, 0, W * 0.42f, H), new Color(0.02f, 0.018f, 0.015f, 0.5f));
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

        // ------------------------------------------------------------ character editor

        static readonly string[] CreatorTabs = { "Личность", "Прошлое", "Внешность", "Маркинги", "Модификации", "Речь", "Бельё", "Особенности", "Экипировка", "ERP" };

        GUIStyle creatorName, creatorTabText;

        /// <summary>A tab written as a word: the open one bright with a short accent line under it. True when clicked.</summary>
        bool WordTab(Rect r, string label, bool on)
        {
            bool over = r.Contains(Event.current.mousePosition) && GUI.enabled;
            Color ink = on ? Enamel.Ivory : over ? Color.Lerp(UITheme.Dim, Enamel.Ivory, 0.6f) : UITheme.Dim;
            GUI.Label(r, UITheme.Colored(label, ink), creatorTabText);
            if (on) theme.Fill(new Rect(r.x + 10, r.yMax - 3, r.width - 20, 2), UITheme.Amber);
            return GUI.Button(r, "", GUIStyle.none);
        }

        void DrawCreator()
        {
            EnsureHoloTextures();
            MenuShade();
            if (creatorName == null || creatorName.font != theme.FontHead)
            {
                creatorName = new GUIStyle(theme.Title) { font = theme.FontHead, fontSize = Mathf.RoundToInt(28 * UITheme.FontScale), alignment = TextAnchor.MiddleLeft, wordWrap = false };
                creatorTabText = new GUIStyle(theme.Label) { alignment = TextAnchor.MiddleCenter, wordWrap = false, fontSize = Mathf.RoundToInt(14 * UITheme.FontScale) };
            }
            CharacterProfile p = game.Profile;
            Rect r = new Rect(16, 16, W - 32, H - 32);
            theme.Box(r);
            Block(r);
            bool modal = PickerOpen;
            if (modal) GUI.enabled = false;
            JobDef job = game.SelectedJob ?? game.Catalog.Job(p.jobId) ?? game.Catalog.Job("assistant");
            Color line = Color.Lerp(Enamel.Body, Color.white, 0.09f), well = Color.Lerp(Enamel.Body, Color.black, 0.22f);

            // the header: the name large, who they are under it
            string shownName = p.name.Trim().Length > 0 ? p.name : "Без имени";
            GUI.Label(new Rect(r.x + 24, r.y + 12, r.width * 0.6f, 36), UITheme.Colored(shownName, Enamel.Ivory), creatorName);
            GUI.Label(new Rect(r.x + 25, r.y + 48, r.width * 0.7f, 20), UITheme.Colored(SpeciesName(p.species) + ", " + p.age + " " + YearsWord(p.age)
                + (p.female ? ", женщина" : ", мужчина") + " · " + (job != null ? job.name : "ассистент"), UITheme.Dim), theme.Small);
            theme.Fill(new Rect(r.x + 16, r.y + 76, r.width - 32, 1), line);
            float top = r.y + 90, bottom = r.yMax - 16;

            // the characters: small cards with their face, name and species
            float slotWidth = Mathf.Clamp(r.width * 0.15f, 156f, 214f);
            Rect slots = new Rect(r.x + 16, top, slotWidth, bottom - top);
            GUI.Label(new Rect(slots.x + 2, slots.y, slots.width, 18), UITheme.Colored("Персонажи", UITheme.Dim), theme.Small);
            List<CharacterProfile> all = CharacterSlots.All();
            float sy = slots.y + 24, cardH = 48f;
            for (int i = 0; i < all.Count && sy + cardH <= slots.yMax - 112; i++)
            {
                Rect card = new Rect(slots.x, sy, slots.width, cardH);
                bool on = i == editingSlot, over = card.Contains(Event.current.mousePosition) && GUI.enabled;
                theme.Fill(card, on ? Color.Lerp(Enamel.Body, UITheme.Amber, 0.16f) : over ? Color.Lerp(Enamel.Body, Color.white, 0.06f) : well);
                if (on) theme.Fill(new Rect(card.x, card.y, 3, card.height), UITheme.Amber);
                Sprite[] face = CharacterSprites.Get(all[i], game.Catalog.Job(all[i].jobId));
                if (face != null && face.Length > 0) theme.Sprite(new Rect(card.x + 6, card.y + 4, 40, 40), face[0]);
                GUI.Label(new Rect(card.x + 52, card.y + 6, card.width - 58, 20), UITheme.Colored(all[i].name, on ? Enamel.Ivory : Color.Lerp(Enamel.Ivory, Enamel.Muted, 0.2f)), new GUIStyle(theme.Label) { wordWrap = false });
                GUI.Label(new Rect(card.x + 52, card.y + 26, card.width - 58, 18), UITheme.Colored(SpeciesName(all[i].species), UITheme.Dim), new GUIStyle(theme.Small) { wordWrap = false });
                if (GUI.Button(card, "", GUIStyle.none))
                {
                    editingSlot = i;
                    game.Profile = all[i].Clone();
                    CharacterSlots.Select(i);
                }
                sy += cardH + 4;
            }
            if (all.Count < CharacterSlots.Count && GUI.Button(new Rect(slots.x, sy + 4, slots.width, 30), "Новый персонаж", theme.Button))
            {
                editingSlot = all.Count;
                game.Profile = game.NewRandomProfile();
            }
            if (GUI.Button(new Rect(slots.x, slots.yMax - 68, slots.width, 30), "Случайная внешность", theme.Button)) game.RandomizeProfile();
            if (all.Count > 0 && GUI.Button(new Rect(slots.x, slots.yMax - 34, slots.width, 30), "Удалить", theme.ButtonDanger))
            {
                CharacterSlots.Delete(editingSlot);
                editingSlot = 0;
                game.Profile = CharacterSlots.LoadCurrent() ?? game.NewRandomProfile();
            }

            // the preview: the character standing on a warm floor, lit from above, turned with the four small views
            float previewWidth = Mathf.Clamp(r.width * 0.25f, 230f, 340f);
            Rect pv = new Rect(slots.xMax + 16, top, previewWidth, bottom - top);
            bool canPreviewAdult = p.age >= 18;
            if (!canPreviewAdult && creatorPreviewMode >= 2) creatorPreviewMode = 0;
            bool previewButtonsEnabled = GUI.enabled;
            float modeWidth = pv.width / 2f;
            for (int i = 0; i < PreviewModes.Length; i++)
            {
                GUI.enabled = previewButtonsEnabled && (i < 2 || canPreviewAdult);
                if (WordTab(new Rect(pv.x + i % 2 * modeWidth, pv.y + i / 2 * 26, modeWidth, 26), PreviewModes[i], i == creatorPreviewMode))
                {
                    creatorPreviewMode = i;
                    creatorPreviewChosen = true;
                }
            }
            GUI.enabled = previewButtonsEnabled;
            Rect stage = new Rect(pv.x, pv.y + 60, pv.width, Mathf.Max(150f, pv.height - 60 - 70));
            // a soft vertical light: lighter above, the floor darker, the horizon a faint line
            const int bands = 24;
            for (int k = 0; k < bands; k++)
            {
                float f0 = k / (float)bands;
                Color c = Color.Lerp(Color.Lerp(Enamel.Body, Color.white, 0.07f), Color.Lerp(Enamel.Body, Color.black, 0.35f), f0 * f0);
                theme.Fill(new Rect(stage.x, stage.y + stage.height * f0, stage.width, stage.height / bands + 1f), c);
            }
            JobDef jobLook = job;
            bool casual = creatorPreviewMode == 1;
            bool showUnderlayers = !creatorPreviewChosen && (creatorTab == 6 || creatorTab == 3);
            List<string> wear = new List<string>();
            if (casual)
            {
                // Outfit fallback is preview-only. Any uniform from the loadout takes its place.
                wear.Add("/obj/item/clothing/under/sweater");
                wear.AddRange(p.loadout);
            }
            else if (creatorTab == 8) wear.AddRange(p.loadout);
            if (loadoutHover != null) wear.Add(loadoutHover);
            Sprite[] frames = creatorPreviewMode >= 2 ? CharacterSprites.AnatomyPreview(p, creatorPreviewMode == 3)
                : showUnderlayers ? CharacterSprites.Get(p, null, true)
                : CharacterSprites.Get(p, casual ? null : jobLook, true, wear);
            float side = Mathf.Max(64f, Mathf.Floor(Mathf.Min(stage.width - 24f, stage.height - 40f) / 32f) * 32f);
            Rect dollRect = new Rect(Mathf.Round(stage.center.x - side / 2f), stage.yMax - 22f - side, side, side);
            Tex(new Rect(dollRect.center.x - side * 0.24f, dollRect.yMax - side * 0.07f, side * 0.48f, side * 0.09f), radialTex, new Color(0f, 0f, 0f, 0.55f));   // the shadow at the feet
            Matrix4x4 dollKeep = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(Mathf.Clamp(p.build, 0.9f, 1.12f), Mathf.Clamp(p.height, 0.9f, 1.1f)),
                new Vector2(dollRect.center.x, dollRect.yMax));
            if (Mathf.Abs(previewTilt) > 0.1f)
                GUIUtility.RotateAroundPivot(previewTilt, new Vector2(dollRect.center.x, dollRect.yMax));
            theme.Sprite(dollRect, frames[previewDir]);
            GUI.matrix = dollKeep;
            if (GUI.Button(new Rect(stage.x + 6, stage.y + 6, 28, 24), new GUIContent("↶", "Наклонить влево"), theme.ButtonGhost)) previewTilt = Mathf.Clamp(previewTilt - 15f, -45f, 45f);
            if (GUI.Button(new Rect(stage.x + 36, stage.y + 6, 28, 24), new GUIContent("↷", "Наклонить вправо"), theme.ButtonGhost)) previewTilt = Mathf.Clamp(previewTilt + 15f, -45f, 45f);
            if (Mathf.Abs(previewTilt) > 0.1f && GUI.Button(new Rect(stage.x + 66, stage.y + 6, 28, 24), new GUIContent("0", "Ровно"), theme.ButtonGhost)) previewTilt = 0f;
            string[] dirs = { "Спереди", "Сзади", "Справа", "Слева" };
            float facingWidth = pv.width / 4f;
            for (int d = 0; d < 4; d++)
            {
                Rect facing = new Rect(pv.x + d * facingWidth, stage.yMax + 8, facingWidth - 4, 58);
                bool on = previewDir == d, over = facing.Contains(Event.current.mousePosition) && GUI.enabled;
                theme.Fill(facing, on ? Color.Lerp(Enamel.Body, UITheme.Amber, 0.16f) : over ? Color.Lerp(Enamel.Body, Color.white, 0.06f) : well);
                if (on) theme.Fill(new Rect(facing.x, facing.yMax - 2, facing.width, 2), UITheme.Amber);
                theme.Sprite(new Rect(facing.center.x - 16f, facing.y + 4f, 32f, 32f), frames[d]);
                GUI.Label(new Rect(facing.x, facing.y + 38, facing.width, 16), UITheme.Colored(dirs[d], on ? Enamel.Ivory : UITheme.Dim), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter, wordWrap = false });
                if (GUI.Button(facing, "", GUIStyle.none)) previewDir = d;
            }

            // the tabs, written as words, and the open page under them
            Rect content = new Rect(pv.xMax + 20, top, r.xMax - pv.xMax - 36, bottom - top - 50);
            float tx = content.x, ty = content.y;
            for (int i = 0; i < CreatorTabs.Length; i++)
            {
                float lw = creatorTabText.CalcSize(new GUIContent(CreatorTabs[i])).x + 24f;
                if (tx + lw > content.xMax && tx > content.x) { tx = content.x; ty += 30f; }
                if (WordTab(new Rect(tx, ty, lw, 28), CreatorTabs[i], creatorTab == i))
                {
                    creatorTab = i;
                    colorOpen = null;
                    loadoutHover = null;
                    creatorScroll = Vector2.zero;
                    creatorPreviewChosen = false;
                    bool intimate = i == 2 && appearancePage == 1 && canPreviewAdult;
                    if (intimate && creatorPreviewMode < 2) creatorPreviewMode = 2;
                    else if (!intimate && creatorPreviewMode >= 2) creatorPreviewMode = 0;
                }
                tx += lw;
            }
            float tabsHeight = ty - content.y + 34f;
            theme.Fill(new Rect(content.x, content.y + tabsHeight - 4f, content.width, 1), line);
            Rect body = new Rect(content.x, content.y + tabsHeight + 4f, content.width, content.height - tabsHeight - 4f);
            switch (creatorTab)
            {
                case 0: CreatorIdentity(p, body); break;
                case 1: CreatorBackground(p, body); break;
                case 2: CreatorAppearance(p, body); break;
                case 3: CreatorMarkings(p, body); break;
                case 4: CreatorMods(p, body); break;
                case 5: CreatorSpeech(p, body); break;
                case 6: CreatorUnder(p, body); break;
                case 7: CreatorQuirks(p, body); break;
                case 8: CreatorLoadoutFull(p, body); break;
                case ConsentTab: CreatorConsent(p, body); break;
            }

            // the foot: back to the menu, save, and on to the job
            theme.Fill(new Rect(content.x, bottom - 46, content.width, 1), line);
            float footerWidth = Mathf.Min(220f, (content.width - 16f) / 3f);
            if (GUI.Button(new Rect(content.x, bottom - 36, footerWidth, 36), "В меню", theme.Button)) { CharacterSlots.Save(editingSlot, p); StartTransition(() => game.Phase = GamePhase.MainMenu); }
            GUI.enabled = p.name.Trim().Length >= 2 && !modal;
            if (GUI.Button(new Rect(content.x + footerWidth + 8, bottom - 36, footerWidth, 36), "Сохранить", theme.Button)) { CharacterSlots.Save(editingSlot, p); Toast("Сохранено."); }
            if (GUI.Button(new Rect(content.xMax - footerWidth, bottom - 36, footerWidth, 36), "Дальше: должность", theme.ButtonPrimary)) { CharacterSlots.Save(editingSlot, p); game.Phase = GamePhase.Jobs; }
            if (p.name.Trim().Length < 2)
                GUI.Label(new Rect(content.x + 2 * footerWidth + 16, bottom - 36, content.width - 3 * footerWidth - 24, 36), UITheme.Colored("Нужно имя хотя бы из двух букв.", UITheme.Dim), new GUIStyle(theme.Small) { alignment = TextAnchor.MiddleCenter });
            GUI.enabled = true;
            if (modal) DrawPicker();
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
            CharacterProfile sp = p;
            string was = p.species;
            string chosen = OptionRow(x, y, lw + fw, "Вид", SpeciesOptions(), p.species, false, id => SetSpecies(sp, id));
            if (chosen != was) SetSpecies(p, chosen);
            y += 42;
            GUI.Label(new Rect(x, y + 5, lw, 20), "Телосложение", theme.Label);
            if (GUI.Button(new Rect(x + lw, y, 140, 30), "Мужское", !p.female ? theme.ButtonPrimary : theme.Button)) p.female = false;
            if (GUI.Button(new Rect(x + lw + 146, y, 140, 30), "Женское", p.female ? theme.ButtonPrimary : theme.Button)) p.female = true;
            y += 46;
            CreatorLanguages(p, x, ref y, lw, fw);
            GUI.Label(new Rect(x, y, b.width - 28, 60), UITheme.Colored("Все персонажи — взрослые сотрудники NanoTrasen (21+). Профессия выбирается перед сменой; униформа и стартовые инструменты зависят от неё.", UITheme.Dim), theme.Small);
        }

        /// <summary>BM character setup: the species' own languages and the additional ones (unrestricted or whitelisted, max_languages).</summary>
        void CreatorLanguages(CharacterProfile p, float x, ref float y, float lw, float fw)
        {
            if (p.languages == null) p.languages = new List<string>();
            SpeciesLanguages own = Languages.For(p.species);
            p.languages.RemoveAll(id => !Languages.Pickable(Languages.Get(id), p.species) || System.Array.IndexOf(own.spoken, id) >= 0);
            List<string> names = new List<string>();
            foreach (string id in own.spoken) { LanguageDef d = Languages.Get(id); names.Add(Languages.Name(id) + (d != null ? UITheme.Colored(" ," + d.key, UITheme.Dim) : "")); }
            GUI.Label(new Rect(x, y + 5, lw, 20), "Языки", theme.Label);
            GUI.Label(new Rect(x + lw, y + 5, fw, 20), string.Join(", ", names.ToArray()), theme.Label);
            y += 30;
            List<LanguageDef> pick = Languages.All.FindAll(l => Languages.Pickable(l, p.species) && System.Array.IndexOf(own.spoken, l.id) < 0);
            if (Languages.MaxExtra == 0 || pick.Count == 0) { y += 10; return; }
            string current = p.languages.Count > 0 ? p.languages[0] : null;
            int idx = pick.FindIndex(l => l.id == current);
            GUI.Label(new Rect(x, y + 5, lw, 20), "Доп. язык", theme.Label);
            if (GUI.Button(new Rect(x + lw, y, 32, 28), "◄", theme.Button)) idx = idx <= -1 ? pick.Count - 1 : idx - 1;
            GUI.Label(new Rect(x + lw + 38, y + 5, 260, 20), idx >= 0 ? Languages.Name(pick[idx].id) + UITheme.Colored(" ," + pick[idx].key, UITheme.Dim) : UITheme.Colored("нет", UITheme.Dim), theme.Label);
            if (GUI.Button(new Rect(x + lw + 302, y, 32, 28), "►", theme.Button)) idx = idx >= pick.Count - 1 ? -1 : idx + 1;
            if (GUI.Button(new Rect(x + lw + 340, y, 54, 28), "нет", theme.Button)) idx = -1;
            p.languages.Clear();
            if (idx >= 0) p.languages.Add(pick[idx].id);
            y += 34;
            GUI.Label(new Rect(x + lw, y, fw, 20), UITheme.Colored("Говорить на языке: «,ключ текст» (после префикса рации). Кто язык не знает, слышит набор слогов.", UITheme.Dim), theme.Small);
            y += 30;
        }

        float looksHeight = 600f, bodyHeight = 600f;

        void SetSpecies(CharacterProfile p, string id)
        {
            if (p.species == id) return;
            p.species = id;
            p.skin = id == "human" ? CharacterProfile.SkinTones[1] : CharacterProfile.ScaleTones[0];
        }

        /// <summary>Face and hair: skin / scales / fur, hairstyle with search, hair and eye colours (presets, your palette, HSV).</summary>
        void CreatorLooks(CharacterProfile p, Rect b)
        {
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            creatorScroll = GUI.BeginScrollView(view, creatorScroll, new Rect(0, 0, view.width - 20, looksHeight));
            float x = 10, y = 8, w = view.width - 40;
            bool human = p.species == "human";
            p.skin = ColorRow("skin", x, ref y, w, human ? "Кожа" : "Чешуя / мех", human ? CharacterProfile.SkinTones : CharacterProfile.ScaleTones, p.skin);
            y += 4;
            CharacterProfile hp = p;
            if (game.Catalog.Hair.Count > 0) p.hair = OptionRow(x, y, w, "Причёска", HairOptions(), p.hair, false, id => hp.hair = id);
            y += 38;
            p.hairColor = ColorRow("hair", x, ref y, w, "Цвет волос", CharacterProfile.HairColors, p.hairColor);
            // BM hair gradient: a second colour fading in over the hair
            p.gradient = OptionRow(x, y, w, "Градиент", AppOptions(AppearanceDB.Gradients), p.gradient, true, id => hp.gradient = id);
            y += 38;
            if (!string.IsNullOrEmpty(p.gradient)) p.gradientColor = ColorRow("grad", x, ref y, w, "Цвет градиента", CharacterProfile.HairColors, p.gradientColor);
            p.facial = OptionRow(x, y, w, "Борода, усы", AppOptions(AppearanceDB.Facial), p.facial, true, id => hp.facial = id);
            y += 38;
            if (!string.IsNullOrEmpty(p.facial))
            {
                p.facialMatchHair = theme.Toggle(new Rect(x + 130, y, 300, 24), "Цвет как у волос", p.facialMatchHair);
                y += 30;
                if (!p.facialMatchHair) p.facialColor = ColorRow("facial", x, ref y, w, "Цвет бороды", CharacterProfile.HairColors, p.facialColor);
            }
            p.eyes = ColorRow("eyes", x, ref y, w, "Глаза", CharacterProfile.EyeColors, p.eyes);
            y += 6;
            y += 6;
            GUI.Label(new Rect(x, y, w, 40), UITheme.Colored("Клик по названию или «Найти» — список с поиском. Квадрат справа от цветов раскрывает точную настройку: оттенок, насыщенность, яркость, код #RRGGBB и «★ В мою палитру» — ваши цвета появятся во всех строках.", UITheme.Dim), theme.Small);
            y += 46;
            if (Event.current.type == EventType.Repaint) looksHeight = y + 20;
            GUI.EndScrollView();
        }

        /// <summary>Body parts (BlueMoon sprite accessories, SFW) with search and the three body colours (fur, markings, horns).</summary>
        void CreatorBody(CharacterProfile p, Rect b)
        {
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            creatorScroll = GUI.BeginScrollView(view, creatorScroll, new Rect(0, 0, view.width - 20, bodyHeight));
            float x = 10, y = 8, w = view.width - 40;
            GUI.Label(new Rect(x, y, 500, 22), "<b>Части тела</b>  " + UITheme.Colored("BlueMoon, без 18+", UITheme.Dim), theme.H2);
            y += 30;
            CharacterProfile bp = p;
            p.ears = OptionRow(x, y, w, "Уши", AccessoryOptions("ears"), p.ears, true, id => bp.ears = id); y += 36;
            p.tail = OptionRow(x, y, w, "Хвост", AccessoryOptions("tails"), p.tail, true, id => bp.tail = id); y += 36;
            p.snout = OptionRow(x, y, w, "Морда", AccessoryOptions("snouts"), p.snout, true, id => bp.snout = id); y += 36;
            p.horns = OptionRow(x, y, w, "Рога", AccessoryOptions("horns"), p.horns, true, id => bp.horns = id); y += 36;
            p.frills = OptionRow(x, y, w, "Гребень", AccessoryOptions("frills"), p.frills, true, id => bp.frills = id); y += 36;
            p.wings = OptionRow(x, y, w, "Крылья", AccessoryOptions("wings"), p.wings, true, id => bp.wings = id); y += 36;
            p.marking = OptionRow(x, y, w, "Узор тела", AppOptions(AppearanceDB.Markings), p.marking, true, id => bp.marking = id); y += 44;
            theme.Fill(new Rect(x, y, w, 1), UITheme.Line);
            y += 10;
            GUI.Label(new Rect(x, y, 500, 22), "<b>Окрас</b>  " + UITheme.Colored("шерсть, пятна и полосы, рога и когти (матричные части берут все три)", UITheme.Dim), theme.H2);
            y += 30;
            p.mutant1 = ColorRow("m1", x, ref y, w, "Основной", CharacterProfile.HairColors, p.mutant1);
            p.mutant2 = ColorRow("m2", x, ref y, w, "Второй", CharacterProfile.SkinTones, p.mutant2);
            p.mutant3 = ColorRow("m3", x, ref y, w, "Третий", CharacterProfile.EyeColors, p.mutant3);
            if (GUI.Button(new Rect(x + 130, y + 4, 220, 28), "Окрас как у кожи", theme.Button)) { p.mutant1 = p.skin; p.mutant2 = Color.Lerp(p.skin, Color.white, 0.6f); p.mutant3 = Color.Lerp(p.skin, Color.black, 0.5f); }
            y += 40;
            if (Event.current.type == EventType.Repaint) bodyHeight = y + 20;
            GUI.EndScrollView();
        }

        /// <summary>Underwear, undershirt and socks (BM character setup), each with its colour when BM lets you colour it.</summary>
        void CreatorUnder(CharacterProfile p, Rect b)
        {
            Rect view = new Rect(b.x + 4, b.y + 4, b.width - 8, b.height - 8);
            creatorScroll = GUI.BeginScrollView(view, creatorScroll, new Rect(0, 0, view.width - 20, underHeight));
            float x = 10, y = 8, w = view.width - 40;
            GUI.Label(new Rect(x, y, 600, 22), "<b>Нижнее бельё</b>  " + UITheme.Colored("видно, когда персонаж без униформы; превью — «Повседневное»", UITheme.Dim), theme.H2);
            y += 32;
            CharacterProfile up = p;
            AppearanceDef d;
            p.undershirt = OptionRow(x, y, w, "Верх", AppOptions(AppearanceDB.Undershirt), p.undershirt, true, id => up.undershirt = id); y += 38;
            d = AppearanceDB.Find(AppearanceDB.Undershirt, p.undershirt);
            if (d != null && d.color) p.undershirtColor = ColorRow("ushirt", x, ref y, w, "Цвет верха", ClothColors, p.undershirtColor);
            p.underwear = OptionRow(x, y, w, "Низ", AppOptions(AppearanceDB.Underwear), p.underwear, true, id => up.underwear = id); y += 38;
            d = AppearanceDB.Find(AppearanceDB.Underwear, p.underwear);
            if (d != null && d.color) p.underwearColor = ColorRow("uwear", x, ref y, w, "Цвет низа", ClothColors, p.underwearColor);
            p.socks = OptionRow(x, y, w, "Носки", AppOptions(AppearanceDB.Socks), p.socks, true, id => up.socks = id); y += 38;
            d = AppearanceDB.Find(AppearanceDB.Socks, p.socks);
            if (d != null && d.color) p.socksColor = ColorRow("socks", x, ref y, w, "Цвет носков", ClothColors, p.socksColor);
            y += 8;
            if (GUI.Button(new Rect(x + 130, y, 200, 28), "Случайный комплект", theme.Button))
            {
                System.Random rng = new System.Random();
                List<AppearanceDef> tops = AppearanceDB.Undershirt, bots = AppearanceDB.Underwear, sk = AppearanceDB.Socks;
                if (tops.Count > 0) p.undershirt = tops[rng.Next(tops.Count)].id;
                if (bots.Count > 0) p.underwear = bots[rng.Next(bots.Count)].id;
                if (sk.Count > 0) p.socks = sk[rng.Next(sk.Count)].id;
                p.undershirtColor = ClothColors[rng.Next(ClothColors.Length)];
                p.underwearColor = ClothColors[rng.Next(ClothColors.Length)];
                p.socksColor = ClothColors[rng.Next(ClothColors.Length)];
            }
            if (GUI.Button(new Rect(x + 336, y, 140, 28), "Снять всё", theme.Button)) { p.undershirt = ""; p.underwear = ""; p.socks = ""; }
            y += 40;
            if (Event.current.type == EventType.Repaint) underHeight = y + 20;
            GUI.EndScrollView();
        }

        float underHeight = 400f;

        static readonly Color[] ClothColors =
        {
            new Color(0.95f, 0.95f, 0.95f), new Color(0.15f, 0.15f, 0.17f), new Color(0.55f, 0.56f, 0.6f), new Color(0.2f, 0.3f, 0.6f),
            new Color(0.62f, 0.14f, 0.14f), new Color(0.2f, 0.45f, 0.25f), new Color(0.85f, 0.7f, 0.25f), new Color(0.45f, 0.3f, 0.55f),
            new Color(0.95f, 0.6f, 0.65f), new Color(0.4f, 0.75f, 0.85f),
        };

        List<KeyValuePair<string, string>> AppOptions(List<AppearanceDef> list)
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            foreach (AppearanceDef a in list) l.Add(new KeyValuePair<string, string>(a.id, AppearanceDB.Ru(a.name)));
            return l;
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
                theme.Fill(c, sel ? UITheme.Amber : Color.Lerp(Enamel.Body, Color.black, 0.35f));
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
                theme.Fill(row, on ? new Color(UITheme.Amber.r, UITheme.Amber.g, UITheme.Amber.b, 0.16f) : new Color(1f, 1f, 1f, 0.02f));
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

        /// <summary>The old one-page job board (kept for reference; StationUI.JobFlow draws the job choice now).</summary>
        void DrawJobBoard()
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
            if (GUI.Button(new Rect(info.x, r.yMax - 48, 160, 34), "◄ Меню", theme.Button)) StartTransition(() => game.Phase = GamePhase.MainMenu);
            if (GUI.Button(new Rect(info.x + 170, r.yMax - 48, 200, 34), "Персонаж", theme.Button)) { editingSlot = CharacterSlots.Current; game.Phase = GamePhase.Creator; }
            GUI.enabled = sel != null;
            if (GUI.Button(new Rect(r.xMax - 270, r.yMax - 48, 256, 34), "Отправиться на станцию", theme.ButtonPrimary))
            {
                LaunchShift();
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
