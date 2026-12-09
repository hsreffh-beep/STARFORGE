using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The 18+ part of the character editor: the "Интимное 18+" page of the appearance tab (anatomy variants with picture
    /// cards cut from the live preview, sizes in words), the ERP consent tab and the interaction menu (Ctrl+Shift+LMB on a
    /// person or yourself, or right click → «Меню взаимодействия»): the old wheel's social actions and the ERP panel.
    /// </summary>
    public partial class StationUI
    {
        static readonly string[] ConsentLabels = { "No", "Ask", "Yes" };
        static readonly string[] GenitalStyles = { "Нет", "Пенис", "Вульва", "Оба" };
        static readonly string[] AnatomySections = { "Пах", "Грудь", "Живот", "Ягодицы" };
        static readonly string[] AppearancePageNames = { "Тело и лицо", "Интимное 18+" };
        static readonly string[] PenisSizeWords = { "крошечный", "маленький", "средний", "большой", "огромный" };
        static readonly string[] TesticleSizeWords = { "маленькие", "небольшие", "средние", "большие", "огромные" };
        static readonly string[] ChestSizeWords = { "нет", "маленькая", "средняя", "большая", "очень большая" };
        static readonly string[] BellySizeWords = { "нет", "небольшой", "округлый", "большой", "очень большой" };
        static readonly string[] HipsSizeWords = { "нет", "небольшие", "округлые", "пышные", "очень пышные" };

        // the part of a 32×32 preview frame each card shows (pixels from the bottom-left), and the side it is seen from
        static readonly Rect GroinCrop = new Rect(5, 0, 22, 22), ChestCrop = new Rect(6, 5, 20, 20);
        static readonly Rect BellyCrop = new Rect(6, 0, 20, 20), HipsCrop = new Rect(4, 0, 24, 24);

        int anatomySection;
        int appearancePage;
        int creatorPreviewMode;
        bool creatorPreviewChosen;
        const int ConsentTab = 9;
        GUIStyle cardLabel;

        /// <summary>The switch at the top of the appearance tab. Returns the rest of the tab for the chosen page.</summary>
        Rect AppearancePages(CharacterProfile p, Rect b)
        {
            bool adult = p.age >= 18;
            if (!adult) appearancePage = 0;
            float tw = Mathf.Min(220f, (b.width - 24f) / 2f);
            bool enabled = GUI.enabled;
            for (int i = 0; i < AppearancePageNames.Length; i++)
            {
                GUI.enabled = enabled && (i == 0 || adult);
                if (GUI.Button(new Rect(b.x + 8 + i * (tw + 6), b.y + 8, tw, 30), AppearancePageNames[i],
                               i == appearancePage ? theme.TabActive : theme.Tab) && i != appearancePage)
                {
                    appearancePage = i;
                    creatorScroll = Vector2.zero;
                    colorOpen = null;
                    creatorPreviewChosen = true;
                    if (i == 1 && creatorPreviewMode < 2) creatorPreviewMode = 2;
                    else if (i == 0 && creatorPreviewMode >= 2) creatorPreviewMode = 0;
                    game.Sound.Click();
                }
            }
            GUI.enabled = enabled;
            if (!adult)
                GUI.Label(new Rect(b.x + 16 + 2 * (tw + 6), b.y + 13, b.width - 2 * (tw + 6) - 24, 22),
                    UITheme.Colored("доступно с 18 лет", UITheme.Dim), theme.Small);
            theme.Fill(new Rect(b.x + 8, b.y + 44, b.width - 16, 1), Color.Lerp(Enamel.Body, Color.white, 0.09f));
            return new Rect(b.x, b.y + 46, b.width, b.height - 46);
        }

        void CreatorAnatomy(CharacterProfile p, Rect b)
        {
            if (cardLabel == null) cardLabel = new GUIStyle(theme.Small) { alignment = TextAnchor.UpperCenter, wordWrap = true, richText = true };
            BeginCreatorPage(b, out float x, out float y, out float w);
            w = Mathf.Min(w, 720f);

            float tabWidth = w / AnatomySections.Length;
            for (int i = 0; i < AnatomySections.Length; i++)
                if (GUI.Button(new Rect(x + i * tabWidth, y, tabWidth - 4, 32), AnatomySections[i],
                    i == anatomySection ? theme.TabActive : theme.Tab))
                {
                    anatomySection = i;
                    previewDir = i == 3 ? 1 : 0;
                    colorOpen = null;
                }
            y += 42f;

            // calm / aroused, shared by the doll on the left and the picture cards
            // (the doll's own mode buttons still work: "Рабочая" here keeps the doll dressed until this is clicked)
            int wasMode = creatorPreviewMode == 3 ? 1 : 0;
            int mode = CreatorSegments(x, ref y, w, "Вид", new[] { "Спокойно", "Возбуждение" }, wasMode);
            if (mode != wasMode) { creatorPreviewMode = mode == 1 ? 3 : 2; creatorPreviewChosen = true; }
            bool aroused = creatorPreviewMode == 3;
            y += 4f;

            switch (anatomySection)
            {
                case 0: AnatomyGroin(p, x, ref y, w, aroused); break;
                case 1:
                    y = CtHeader(x, y, w, "Грудь", AdultCatalog.BreastNames[System.Array.IndexOf(AdultCatalog.BreastShapes, AdultCatalog.Pick(AdultCatalog.BreastShapes, p.breastShape))].ToLowerInvariant());
                    p.chestSize = AnatomyWordSize(x, ref y, w, "Размер", p.chestSize, 0, 4, ChestSizeWords);
                    SizeCards(p, x, ref y, w, aroused, ChestCrop, 0, 4, ChestSizeWords, v => p.chestSize = v, () => p.chestSize);
                    if (p.chestSize > 0)
                    {
                        y = CtHeader(x, y + 4f, w, "Форма", null);
                        p.breastShape = VariantCards(p, x, ref y, w, aroused, ChestCrop, 0, AdultCatalog.BreastShapes, AdultCatalog.BreastNames,
                            v => p.breastShape = v, () => p.breastShape);
                    }
                    break;
                case 2:
                    y = CtHeader(x, y, w, "Живот", null);
                    p.bellySize = AnatomyWordSize(x, ref y, w, "Объём", p.bellySize, 0, 4, BellySizeWords);
                    SizeCards(p, x, ref y, w, aroused, BellyCrop, 2, 4, BellySizeWords, v => p.bellySize = v, () => p.bellySize);
                    break;
                case 3:
                    y = CtHeader(x, y, w, "Ягодицы", "вид сзади");
                    p.hipsSize = AnatomyWordSize(x, ref y, w, "Объём", p.hipsSize, 0, 4, HipsSizeWords);
                    SizeCards(p, x, ref y, w, aroused, HipsCrop, 1, 4, HipsSizeWords, v => p.hipsSize = v, () => p.hipsSize);
                    break;
            }

            y += 8f;
            y = CtHeader(x, y, w, "Цвет", null);
            y = CtToggle(x, y, w, "Свой цвет интимных частей (иначе — цвет кожи)", ref p.customAnatomyColor);
            if (p.customAnatomyColor)
                p.anatomyColor = ColorRow("anatomy", x, ref y, w, "Цвет", CharacterProfile.SkinTones, p.anatomyColor);
            y += 6f;
            GUI.Label(new Rect(x, y, w, 40), UITheme.Colored("Предпросмотр без одежды виден только в редакторе. Графика — WhiteMoon / Skyrat / S.P.L.U.R.T. (CC BY-SA 3.0).", UITheme.Dim),
                new GUIStyle(theme.Small) { wordWrap = true });
            EndCreatorPage(y + 44f);
        }

        void AnatomyGroin(CharacterProfile p, float x, ref float y, float w, bool aroused)
        {
            y = CtHeader(x, y, w, "Пах", null);
            p.genitalStyle = CreatorSegments(x, ref y, w, "Набор", GenitalStyles, p.genitalStyle);
            if (p.genitalStyle == 0)
            {
                GUI.Label(new Rect(x + 112, y, w - 112, 24), UITheme.Colored("Выберите набор, чтобы настроить вид и размер.", UITheme.Dim), theme.Small);
                y += 30f;
                return;
            }
            if (p.genitalStyle == 1 || p.genitalStyle == 3)
            {
                y += 6f;
                y = CtHeader(x, y, w, "Пенис", AdultCatalog.PenisNames[System.Array.IndexOf(AdultCatalog.PenisTypes, AdultCatalog.Pick(AdultCatalog.PenisTypes, p.penisType))].ToLowerInvariant());
                p.genitalSize = AnatomyWordSize(x, ref y, w, "Размер", p.genitalSize, 0, 4, PenisSizeWords);
                int keepStyle = p.genitalStyle;
                p.genitalStyle = 1;   // the cards show this part alone
                p.penisType = VariantCards(p, x, ref y, w, aroused, GroinCrop, 0, AdultCatalog.PenisTypes, AdultCatalog.PenisNames,
                    v => p.penisType = v, () => p.penisType);
                p.genitalStyle = keepStyle;
                y = CtToggle(x, y, w, "Яички", ref p.testicles);
                if (p.testicles) p.testicleSize = AnatomyWordSize(x, ref y, w, "Яички", p.testicleSize, 0, 4, TesticleSizeWords);
            }
            if (p.genitalStyle == 2 || p.genitalStyle == 3)
            {
                y += 6f;
                y = CtHeader(x, y, w, "Вульва", AdultCatalog.VulvaNames[System.Array.IndexOf(AdultCatalog.VulvaTypes, AdultCatalog.Pick(AdultCatalog.VulvaTypes, p.vulvaType))].ToLowerInvariant());
                int keepStyle = p.genitalStyle;
                p.genitalStyle = 2;
                p.vulvaType = VariantCards(p, x, ref y, w, aroused, GroinCrop, 0, AdultCatalog.VulvaTypes, AdultCatalog.VulvaNames,
                    v => p.vulvaType = v, () => p.vulvaType);
                p.genitalStyle = keepStyle;
            }
        }

        /// <summary>A grid of picture cards, one per variant: each card is the live preview wearing that variant, zoomed in.
        /// Returns the chosen id.</summary>
        string VariantCards(CharacterProfile p, float x, ref float y, float w, bool aroused, Rect crop, int facing,
                            string[] ids, string[] names, System.Action<string> set, System.Func<string> get)
        {
            string current = get();
            string chosen = AdultCatalog.Pick(ids, current);
            CardGrid(x, ref y, w, ids.Length, i =>
            {
                set(ids[i]);
                Sprite[] frames = CharacterSprites.AnatomyPreview(p, aroused);
                set(current);
                return frames[facing];
            }, i => names[i], i => ids[i] == chosen, i => chosen = ids[i], crop);
            return chosen;
        }

        /// <summary>The same cards for the sizes min..max of one part. Returns the chosen size.</summary>
        int SizeCards(CharacterProfile p, float x, ref float y, float w, bool aroused, Rect crop, int facing, int max,
                      string[] words, System.Action<int> set, System.Func<int> get)
        {
            int current = get(), chosen = current;
            CardGrid(x, ref y, w, max, i =>
            {
                set(i + 1);
                Sprite[] frames = CharacterSprites.AnatomyPreview(p, aroused);
                set(current);
                return frames[facing];
            }, i => words[i + 1], i => i + 1 == chosen, i => chosen = i + 1, crop);
            set(chosen);
            return chosen;
        }

        void CardGrid(float x, ref float y, float w, int count, System.Func<int, Sprite> picture, System.Func<int, string> label,
                      System.Func<int, bool> selected, System.Action<int> choose, Rect crop)
        {
            const float cw = 96f, ch = 120f, gap = 6f;
            int cols = Mathf.Max(1, Mathf.FloorToInt((w + gap) / (cw + gap)));
            for (int i = 0; i < count; i++)
            {
                Rect r = new Rect(x + i % cols * (cw + gap), y + i / cols * (ch + gap), cw, ch);
                bool sel = selected(i), over = r.Contains(Event.current.mousePosition);
                theme.Fill(r, sel ? new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.22f)
                                  : over ? Color.Lerp(Enamel.Body, Color.white, 0.06f) : Color.Lerp(Enamel.Body, Color.black, 0.22f));
                if (sel)
                {
                    theme.Fill(new Rect(r.x, r.y, r.width, 2), UITheme.NeonCyan);
                    theme.Fill(new Rect(r.x, r.yMax - 2, r.width, 2), UITheme.NeonCyan);
                    theme.Fill(new Rect(r.x, r.y, 2, r.height), UITheme.NeonCyan);
                    theme.Fill(new Rect(r.xMax - 2, r.y, 2, r.height), UITheme.NeonCyan);
                }
                Rect pic = new Rect(r.x + 8, r.y + 8, cw - 16, cw - 16);
                theme.Fill(pic, Color.Lerp(Enamel.Body, Color.black, 0.3f));
                if (Event.current.type == EventType.Repaint) DrawCrop(pic, picture(i), crop);
                GUI.Label(new Rect(r.x + 3, pic.yMax + 3, r.width - 6, ch - cw), sel ? "<b>" + label(i) + "</b>" : label(i), cardLabel);
                if (GUI.Button(r, "", GUIStyle.none)) { choose(i); game.Sound.Click(); }
            }
            y += Mathf.CeilToInt((float)count / cols) * (ch + gap) + 4f;
        }

        /// <summary>Draws the part <paramref name="crop"/> (pixels from the frame's bottom-left) of a sprite, crisp.</summary>
        static void DrawCrop(Rect r, Sprite s, Rect crop)
        {
            if (s == null) return;
            Texture t = s.texture;
            Rect px = new Rect(s.rect.x + crop.x, s.rect.y + crop.y, crop.width, crop.height);
            GUI.DrawTextureWithTexCoords(r, t, new Rect(px.x / t.width, px.y / t.height, px.width / t.width, px.height / t.height), true);
        }

        /// <summary>A size slider with the size in words beside it.</summary>
        int AnatomyWordSize(float x, ref float y, float w, string title, int value, int min, int max, string[] words)
        {
            GUI.Label(new Rect(x, y + 4, 104, 24), title, theme.Label);
            value = Mathf.RoundToInt(theme.Slider(new Rect(x + 112, y + 6, Mathf.Max(1f, w - 262), 20), Mathf.Clamp(value, min, max), min, max));
            GUI.Label(new Rect(x + w - 142, y + 4, 142, 24), "<b>" + words[Mathf.Clamp(value, 0, words.Length - 1)] + "</b>", theme.Label);
            y += 34;
            return value;
        }

        void CreatorConsent(CharacterProfile p, Rect b)
        {
            BeginCreatorPage(b, out float x, out float y, out float w);
            w = Mathf.Min(w, 600f);
            y = CtHeader(x, y, w, "Согласие", "");
            p.erpPreference = (LewdPreference)CreatorSegments(x, ref y, w, "ERP", ConsentLabels, (int)p.erpPreference);
            y = CtToggle(x, y, w, "Только текстовый отыгрыш", ref p.textOnlyLewd);
            if (!p.textOnlyLewd)
            {
                p.restraintPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Связывание", ConsentLabels, (int)p.restraintPreference);
                p.nonConPreference = (LewdPreference)CreatorSegments(x, ref y, w, "Non-con", ConsentLabels, (int)p.nonConPreference);
                y = CtToggle(x, y, w, "Требовать защиту в интимной сцене", ref p.requireLewdBarrier);
                y += 10f;
                y = CtHeader(x, y, w, "Возбуждение", "");
                GUI.Label(new Rect(x, y + 4, 130, 24), "Порог", theme.Label);
                float tolerance = p.lewdTolerance > 0f ? p.lewdTolerance : 1f;
                p.lewdTolerance = Mathf.Round(theme.Slider(new Rect(x + 130, y + 4, w - 180, 20), tolerance, 0.5f, 2f) * 20f) / 20f;
                GUI.Label(new Rect(x + w - 46, y + 4, 46, 24), p.lewdTolerance.ToString("0.00") + "×", theme.Center);
                y += 34f;
            }
            Rect note = new Rect(x, y + 6, w, 68);
            string instructions = p.textOnlyLewd ? "Игровые приглашения и эффекты ERP отключены."
                : "Сцены, связывание и Non-con подтверждаются отдельно. /lewd stop останавливает сцену. Внешность — во вкладке «Внешность» → «Интимное 18+».";
            GUI.Label(note, instructions, new GUIStyle(theme.Label) { wordWrap = true });
            EndCreatorPage(y + 74);
        }

        int CreatorSegments(float x, ref float y, float w, string title, string[] labels, int selected)
        {
            selected = Mathf.Clamp(selected, 0, labels.Length - 1);
            GUI.Label(new Rect(x, y + 5, 108, 22), title, theme.Label);
            float width = Mathf.Max(1f, (w - 112) / labels.Length);
            for (int i = 0; i < labels.Length; i++)
                if (GUI.Button(new Rect(x + 112 + i * width, y, Mathf.Max(1f, width - 4), 28), labels[i], i == selected ? theme.TabActive : theme.Tab))
                    selected = i;
            y += 34;
            return selected;
        }

        // ------------------------------------------------------------ the interaction menu (social actions + ERP, WhiteMoon style)

        bool erpPanelOpen;
        CrewMember erpTarget;     // null: actions on yourself
        int erpTab;
        int erpTieMask = AdultCatalog.TieBody;
        int erpSelfTieMask = AdultCatalog.TieBody;
        Vector2 erpScroll;
        static readonly string[] ErpTabs = { "По телу", "Игрушки и BDSM" };
        static readonly StationSim.LewdAction[] ErpToyActions = { StationSim.LewdAction.Hug, StationSim.LewdAction.Caress, StationSim.LewdAction.Toy,
            StationSim.LewdAction.Dress, StationSim.LewdAction.Spank, StationSim.LewdAction.Tickle, StationSim.LewdAction.NegotiatedScene };
        bool erpShowAll;
        int erpMode;                // with someone: 0 interactions (what the wheel had), 1 ERP
        int interactCat;
        List<StationSim.WheelOption> interactOptions;
        CrewMember interactOptionsFor;
        float interactOptionsAt;
        static readonly string[] InteractCats = { "Общение", "Близость", "Помощь", "Приказы", "Специалист" };

        /// <summary>Demo / screenshots: the appearance tab's intimate page with a preview mode (2 calm, 3 aroused).</summary>
        public void DemoAnatomy(int previewMode)
        {
            creatorTab = 2;
            appearancePage = 1;
            creatorPreviewMode = Mathf.Clamp(previewMode, 0, 3);
            creatorPreviewChosen = true;
            colorOpen = null;
            pickerOptions = null;
        }

        public const int ConsentTabIndex = ConsentTab;

        /// <summary>The right-click menu's "ERP…": the interaction menu on its ERP page.</summary>
        void OpenLewdChoices(StationSim sim, CrewMember target) { OpenErpPanel(target); }

        /// <summary>The interaction menu with this person (null: yourself, which is ERP only).</summary>
        public void OpenInteraction(CrewMember target)
        {
            erpPanelOpen = true;
            erpTarget = target;
            erpScroll = Vector2.zero;
            interactOptions = null;
            erpMode = target == null ? 1 : 0;
            game.Sound.Click();
        }

        /// <summary>The interaction menu opened on its ERP page.</summary>
        public void OpenErpPanel(CrewMember target)
        {
            OpenInteraction(target);
            erpMode = 1;
        }

        public void CloseInteraction() { erpPanelOpen = false; }

        /// <summary>Which of the menu's interaction tabs an action of Sim.WheelOptions belongs to.</summary>
        static int InteractCatOf(StationSim.WheelOption o)
        {
            if (!string.IsNullOrEmpty(o.Group)) return 4;
            switch (o.Id)
            {
                case "flirt": case "date": case "private": case "hug": return 1;
                case "give": case "heal": case "follow": case "unfollow": case "access": case "repair_borg": return 2;
                case "order": case "escort": case "unescort": case "brig": case "uncuff": return 3;
                default: return 0;
            }
        }

        void ErpCommand(StationSim sim, string command) { SendEmote(sim, command); }

        /// <summary>One action button, greyed with the reason when the action is not possible now.</summary>
        bool ErpButton(Rect r, string label, string why, GUIStyle style = null)
        {
            bool keep = GUI.enabled;
            GUI.enabled = keep && why == null;
            bool pressed = GUI.Button(r, new GUIContent(label, why ?? ""), style ?? theme.Button);
            GUI.enabled = keep;
            if (why != null && r.Contains(Event.current.mousePosition)) erpHint = why;
            return pressed;
        }

        string erpHint;

        void ErpStatus(StationSim sim, CrewMember c, float x, ref float y, float w, bool me)
        {
            GUI.Label(new Rect(x, y, 170, 20), "<b>" + (me ? "Вы" : sim.VisibleName(c)) + "</b>", theme.Label);
            int pct = StationSim.LewdArousalPercent(c);
            theme.Bar(new Rect(x + 176, y + 6, w - 236, 10), pct / 100f, Color.Lerp(new Color(0.85f, 0.45f, 0.65f), new Color(1f, 0.25f, 0.45f), pct / 100f));
            GUI.Label(new Rect(x + w - 54, y, 54, 20), pct + "%", theme.Right);
            y += 22f;
            List<string> tags = new List<string>();
            if (c.LewdBarrier) tags.Add("защита");
            if (c.LewdTies != 0) tags.Add("связан(а): " + StationSim.TieText(c.LewdTies));
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn)
                if (kv.Value != null && AdultCatalog.IsRestraint(kv.Value.Def.type)) tags.Add(kv.Value.Def.name.ToLowerInvariant());
            if (tags.Count > 0)
            {
                GUI.Label(new Rect(x + 8, y, w - 8, 18), UITheme.Colored(string.Join(" · ", tags.ToArray()), UITheme.Dim), theme.Small);
                y += 20f;
            }
            y += 4f;
        }

        /// <summary>Tie choice: four toggles (body, arms, legs, groin), the ones allowed lit.</summary>
        int ErpTieToggles(float x, float y, float w, int mask, int allowed)
        {
            float bw = (w - 12f) / 4f;
            for (int i = 0; i < AdultCatalog.TieBits.Length; i++)
            {
                int bit = AdultCatalog.TieBits[i];
                bool keep = GUI.enabled;
                GUI.enabled = keep && (allowed & bit) != 0;
                if (GUI.Button(new Rect(x + i * (bw + 4f), y, bw, 26), AdultCatalog.TieNames[i], (mask & bit) != 0 ? theme.TabActive : theme.Tab))
                    mask ^= bit;
                GUI.enabled = keep;
            }
            return mask & allowed;
        }

        void DrawErpPanel(StationSim sim)
        {
            if (!erpPanelOpen) return;
            CrewMember me = sim.Player;
            if (me == null) { erpPanelOpen = false; return; }
            if (erpTarget != null && (erpTarget == me || !sim.Crew.Contains(erpTarget))) erpTarget = null;
            bool erp = StationSim.LewdEnabled(me);
            bool erpWith = erpTarget == null ? erp : erp && StationSim.LewdEnabled(erpTarget);
            if (erpTarget == null) erpMode = 1;
            else if (!erpWith) erpMode = 0;

            Rect r = new Rect(W - 600f, 110f, 560f, Mathf.Min(620f, H - 150f));
            r = Movable("erp0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, erpTarget == null ? "Меню взаимодействия · вы" : "Меню взаимодействия · " + sim.VisibleName(erpTarget), UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { erpPanelOpen = false; return; }
            float x = r.x + 14f, y = r.y + 44f, w = r.width - 28f;
            erpHint = null;

            // who: yourself, the one you opened it on, ERP players nearby
            List<CrewMember> near = erp ? sim.LewdPartnersNear(me, 4f) : new List<CrewMember>();
            if (erpTarget != null && !near.Contains(erpTarget)) near.Insert(0, erpTarget);
            float px = x;
            if (GUI.Button(new Rect(px, y, 92, 26), "Вы сами", erpTarget == null ? theme.TabActive : theme.Tab)) { erpTarget = null; interactOptions = null; }
            px += 96f;
            for (int i = 0; i < near.Count && px + 110f <= x + w; i++)
            {
                string n = sim.VisibleName(near[i]);
                if (n.Length > 14) n = n.Substring(0, 13) + "…";
                if (GUI.Button(new Rect(px, y, 110, 26), n, erpTarget == near[i] ? theme.TabActive : theme.Tab)) { erpTarget = near[i]; interactOptions = null; }
                px += 114f;
            }
            y += 34f;

            // with someone: interactions | ERP
            if (erpTarget != null)
            {
                float mw = (w - 4f) / 2f;
                if (GUI.Button(new Rect(x, y, mw, 30), "Взаимодействие", erpMode == 0 ? theme.TabActive : theme.Tab)) erpMode = 0;
                bool keep = GUI.enabled;
                GUI.enabled = keep && erpWith;
                if (GUI.Button(new Rect(x + mw + 4f, y, mw, 30),
                        new GUIContent("ERP", erpWith ? "" : !erp ? "ERP выключено у вас" : "Этот персонаж не участвует в ERP"),
                        erpMode == 1 ? theme.TabActive : theme.Tab)) erpMode = 1;
                GUI.enabled = keep;
                y += 38f;
            }

            if (erpMode == 0) { DrawInteractPage(sim, me, erpTarget, r, x, y, w); return; }

            if (!erp)
            {
                string why = me.Profile != null && me.Profile.age < 18 ? "ERP доступно только взрослым персонажам."
                    : me.LewdOptOut ? "Вы вышли из ERP до конца смены." : "ERP выключено в профиле персонажа (вкладка «ERP» в редакторе).";
                GUI.Label(new Rect(x, y, w, 40), why, new GUIStyle(theme.Label) { wordWrap = true });
                if (me.LewdOptOut && GUI.Button(new Rect(x, y + 48, 200, 30), "Вернуться в ERP", theme.ButtonPrimary)) ErpCommand(sim, "/lewd on");
                return;
            }

            ErpStatus(sim, me, x, ref y, w, true);
            if (erpTarget != null) ErpStatus(sim, erpTarget, x, ref y, w, false);
            theme.Fill(new Rect(x, y, w, 1), Color.Lerp(Enamel.Body, Color.white, 0.09f));
            y += 8f;

            // invitations to answer and the running scene
            foreach (StationSim.LewdInvite inv in sim.LewdInvitesFor(me))
            {
                theme.Fill(new Rect(x, y, w, 30), new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.12f));
                GUI.Label(new Rect(x + 8, y + 6, w - 230, 20), inv.From + ": " + inv.Action + UITheme.Colored("  " + Mathf.CeilToInt(inv.SecondsLeft) + " с", UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(x + w - 214, y + 2, 104, 26), "Принять", theme.ButtonPrimary)) ErpCommand(sim, "/lewd accept " + inv.Number);
                if (GUI.Button(new Rect(x + w - 106, y + 2, 104, 26), "Отказать", theme.Button)) ErpCommand(sim, "/lewd decline " + inv.Number);
                y += 34f;
            }
            string scene = sim.LewdSceneText(me);
            if (scene != null)
            {
                GUI.Label(new Rect(x, y + 4, w - 150, 20), "Сейчас: " + scene, theme.Label);
                if (GUI.Button(new Rect(x + w - 140, y, 140, 26), "Завершить", theme.Button)) ErpCommand(sim, "/lewd stop");
                y += 32f;
            }

            Rect view = new Rect(x - 4, y, w + 8, r.yMax - 92f - y);
            erpScroll = GUI.BeginScrollView(view, erpScroll, new Rect(0, 0, view.width - 20, erpPageHeight));
            float vx = 4f, vy = 0f, vw = view.width - 28f;
            if (erpTarget == null) ErpSelfPage(sim, me, vx, ref vy, vw);
            else ErpPartnerPage(sim, me, erpTarget, vx, ref vy, vw);
            if (Event.current.type == EventType.Repaint) erpPageHeight = vy + 8f;
            GUI.EndScrollView();

            // the hint for a greyed button, then the safeword
            float fy = r.yMax - 86f;
            GUI.Label(new Rect(x, fy, w, 20), UITheme.Colored(erpHint ?? "Каждое действие с партнёром требует его согласия. Стоп-слово снимает всё сразу.", UITheme.Dim), theme.Small);
            if (GUI.Button(new Rect(x, r.yMax - 58f, (w - 8f) / 2f, 40), "Стоп-слово", theme.ButtonDanger)) ErpCommand(sim, "/lewd stop");
            if (GUI.Button(new Rect(x + (w + 8f) / 2f, r.yMax - 58f, (w - 8f) / 2f, 40), "Выйти из ERP до конца смены", theme.Button)) ErpCommand(sim, "/lewd off");
        }

        /// <summary>The interactions tab: who they are, how they feel about you, and the old wheel's actions as buttons.</summary>
        void DrawInteractPage(StationSim sim, CrewMember me, CrewMember t, Rect r, float x, float y, float w)
        {
            DepartmentInfo dep = CrewCatalog.Department(t.Department);
            GUI.Label(new Rect(x, y, w * 0.6f, 20), "<b>" + sim.VisibleName(t) + "</b>  " + UITheme.Colored(t.JobName, dep.Color), theme.Label);
            float trust = Mathf.Clamp(t.OpinionOf(me), -100f, 100f), rom = Mathf.Clamp(t.RomanceWith(me), 0f, 100f);
            GUI.Label(new Rect(x + w * 0.6f, y, w * 0.4f, 20), UITheme.Colored("доверие " + Mathf.RoundToInt(trust) + " · ♥ " + Mathf.RoundToInt(rom), UITheme.Dim), theme.Right);
            y += 22f;
            theme.Bar(new Rect(x, y, w / 2f - 4f, 6), (trust + 100f) / 200f, trust >= 0f ? UITheme.Teal : UITheme.Red);
            theme.Bar(new Rect(x + w / 2f + 4f, y, w / 2f - 4f, 6), rom / 100f, new Color(1f, 0.45f, 0.7f));
            y += 16f;

            if (interactOptions == null || interactOptionsFor != t || Time.unscaledTime >= interactOptionsAt)
            {
                interactOptions = Sim.WheelOptions(t);
                interactOptionsFor = t;
                interactOptionsAt = Time.unscaledTime + 0.5f;
            }
            List<int> cats = new List<int>();
            for (int k = 0; k < InteractCats.Length; k++) if (interactOptions.Exists(o => InteractCatOf(o) == k)) cats.Add(k);
            if (cats.Count == 0)
            {
                GUI.Label(new Rect(x, y + 6, w, 24), UITheme.Colored("Сейчас с этим персонажем ничего не сделать.", UITheme.Dim), theme.Label);
                return;
            }
            if (!cats.Contains(interactCat)) interactCat = cats[0];
            float tw = (w - 4f * (cats.Count - 1)) / cats.Count;
            for (int i = 0; i < cats.Count; i++)
                if (GUI.Button(new Rect(x + i * (tw + 4f), y, tw, 28), InteractCats[cats[i]], interactCat == cats[i] ? theme.TabActive : theme.Tab)) interactCat = cats[i];
            y += 36f;

            List<StationSim.WheelOption> items = interactOptions.FindAll(o => InteractCatOf(o) == interactCat);
            Rect view = new Rect(x - 4, y, w + 8, r.yMax - 44f - y);
            erpScroll = GUI.BeginScrollView(view, erpScroll, new Rect(0, 0, view.width - 20, interactPageHeight));
            float bw = (view.width - 34f) / 2f, vy = 0f;
            string group = null;
            int col = 0;
            for (int i = 0; i < items.Count; i++)
            {
                StationSim.WheelOption o = items[i];
                if (o.Group != group && !string.IsNullOrEmpty(o.Group))
                {
                    if (col != 0) { col = 0; vy += 38f; }
                    GUI.Label(new Rect(4f, vy + 2, view.width - 28f, 20), UITheme.Colored(o.Group, UITheme.Dim), theme.Small);
                    vy += 22f;
                }
                group = o.Group;
                Rect br = new Rect(4f + col * (bw + 6f), vy, bw, 34);
                if (ErpButton(br, o.Label, o.Locked ? "Закрыто: " + o.Hint : null)) RunInteraction(t, o);
                col++;
                if (col == 2) { col = 0; vy += 38f; }
            }
            if (col != 0) vy += 38f;
            if (Event.current.type == EventType.Repaint) interactPageHeight = vy + 4f;
            GUI.EndScrollView();
            GUI.Label(new Rect(x, r.yMax - 38f, w, 22), UITheme.Colored(erpHint ?? "Ctrl+Shift+ЛКМ по персонажу или по себе — это меню. Esc — закрыть.", UITheme.Dim), theme.Small);
        }

        float interactPageHeight = 200f;

        /// <summary>What a wheel pick did: orders and the borg model open their own windows, the rest goes to Sim.Interact.</summary>
        void RunInteraction(CrewMember t, StationSim.WheelOption o)
        {
            if (o.Id == "order") { orderTarget = t; showOrders = true; erpPanelOpen = false; }
            else if (o.Id == "borg_model") { Sim.PendingBorgChoice = t; erpPanelOpen = false; }
            else
            {
                string res = Sim.Interact(t, o.Id);
                if (!string.IsNullOrEmpty(res)) Toast(res);
                interactOptions = null;   // trust and what is possible may have changed
            }
            game.Sound.Click();
        }

        float erpPageHeight = 300f;

        void ErpSelfPage(StationSim sim, CrewMember me, float x, ref float y, float w)
        {
            ErpBodyRow(me, "Ваше тело", x, ref y, w);
            // WhiteMoon lewd/self: what your own body allows, greyed with the reason when "show all" is on
            erpShowAll = theme.Toggle(new Rect(x, y, Mathf.Min(w, 360f), 24f), "Показывать недоступные (с причиной)", erpShowAll);
            y += 30f;
            List<LewdInteractionDef> own = new List<LewdInteractionDef>();
            List<string> ownWhy = new List<string>();
            foreach (LewdInteractionDef d in StationSim.LewdInteractions)
            {
                if (d.usage != "self") continue;
                string why = sim.LewdSelfInteractionCheck(me, d);
                if (why != null && !erpShowAll) continue;
                own.Add(d);
                ownWhy.Add(why);
            }
            if (own.Count > 0)
            {
                y = CtHeader(x, y, w, "Ласкать себя", null);
                float hw = (w - 6f) / 2f;
                int col = 0;
                for (int i = 0; i < own.Count; i++)
                {
                    Rect br = new Rect(x + col * (hw + 6f), y, hw, 32);
                    if (ErpButton(br, own[i].Label, ownWhy[i])) ErpCommand(sim, "/lewd do self " + own[i].id);
                    if (ownWhy[i] == null && br.Contains(Event.current.mousePosition)) erpHint = own[i].Hint;
                    col++;
                    if (col == 2) { col = 0; y += 36f; }
                }
                if (col != 0) y += 36f;
                y += 4f;
            }
            y = CtHeader(x, y + 4f, w, "Предметы", null);
            ItemEntity held = me.HeldItem;
            string heldType = held != null ? held.Def.type : null;
            bool hands = StationSim.LewdHandsBound(me);
            string toyWhy = hands ? "Ваши руки связаны." : held == null || held.Def.kind != "adult_device" ? "Возьмите игрушку в активную руку." : null;
            if (ErpButton(new Rect(x, y, w, 30), held != null && held.Def.kind == "adult_device" ? "Использовать: " + held.Def.name : "Использовать игрушку в руке", toyWhy))
                ErpCommand(sim, "/lewd self toy");
            y += 34f;
            string wearWhy = heldType == null || !AdultCatalog.IsRestraint(heldType) ? "Возьмите фиксатор в руку (кляп, повязка, ошейник…)." : null;
            if (ErpButton(new Rect(x, y, w, 30), wearWhy == null ? "Надеть: " + held.Def.name : "Надеть фиксатор из руки", wearWhy))
                ErpCommand(sim, "/lewd self wear");
            y += 34f;
            if (ErpButton(new Rect(x, y, w, 30), me.LewdBarrier ? "Снять защиту" : "Надеть защиту (презерватив)",
                    me.LewdBarrier || me.FindItem(d => d.type == AdultCatalog.Barrier) != null ? null : "Нет презерватива при себе."))
                ErpCommand(sim, "/lewd self protect");
            y += 40f;

            y = CtHeader(x, y, w, "Обвязка верёвкой", "себе — корпус и пах");
            erpSelfTieMask = ErpTieToggles(x, y, w, erpSelfTieMask, AdultCatalog.TieBody | AdultCatalog.TieGroin);
            y += 32f;
            string tieWhy = heldType != AdultCatalog.Rope ? "Возьмите мягкие путы в активную руку." : hands ? "Ваши руки связаны."
                : !Permits(me.Profile.restraintPreference) ? "Связывание не разрешено в профиле." : erpSelfTieMask == 0 ? "Выберите, что обвязать." : null;
            if (ErpButton(new Rect(x, y, w, 30), "Обвязать себя", tieWhy)) ErpCommand(sim, "/lewd self tie " + erpSelfTieMask);
            y += 34f;
            if (me.LewdTies != 0 && GUI.Button(new Rect(x, y, w, 30), "Развязать себя (" + StationSim.TieText(me.LewdTies) + ")", theme.ButtonPrimary))
                ErpCommand(sim, "/lewd untie");
            if (me.LewdTies != 0) y += 34f;
            GUI.Label(new Rect(x, y + 4, w, 40), UITheme.Colored("Фиксаторы снимаются в инвентаре (слот) или стоп-словом. ЛКМ по себе с игрушкой — то же, что «Использовать»; Z включает вибратор.", UITheme.Dim),
                new GUIStyle(theme.Small) { wordWrap = true });
            y += 44f;
        }

        static bool Permits(LewdPreference p) { return p == LewdPreference.Ask || p == LewdPreference.Yes; }

        /// <summary>What this body has (WhiteMoon's genitals list): a pink chip when bare, grey under clothes; the mouth and
        /// hands when they are not free.</summary>
        void ErpBodyRow(CrewMember c, string who, float x, ref float y, float w)
        {
            GUI.Label(new Rect(x, y + 2, 96, 20), UITheme.Colored(who, UITheme.Dim), theme.Small);
            float left = x + 100f, cx = left;
            List<KeyValuePair<string, int>> chips = new List<KeyValuePair<string, int>>();
            foreach (string part in StationSim.LewdParts)
                if (StationSim.LewdHas(c, part)) chips.Add(new KeyValuePair<string, int>(StationSim.LewdPartName(part), StationSim.LewdCovered(c, part) ? 1 : 0));
            if (c.Worn.TryGetValue("mask", out ItemEntity mask) && mask != null) chips.Add(new KeyValuePair<string, int>("рот закрыт", 2));
            if (StationSim.LewdHandsBound(c)) chips.Add(new KeyValuePair<string, int>("руки связаны", 2));
            if (chips.Count == 0) chips.Add(new KeyValuePair<string, int>("анатомия не задана", 1));
            foreach (KeyValuePair<string, int> chip in chips)
            {
                float cw = theme.Small.CalcSize(new GUIContent(chip.Key)).x + 18f;
                if (cx + cw > x + w && cx > left) { cx = left; y += 26f; }
                Rect cr = new Rect(cx, y, cw, 22);
                Color fill = chip.Value == 0 ? new Color(1f, 0.45f, 0.72f, 0.38f) : chip.Value == 1 ? new Color(0.45f, 0.5f, 0.58f, 0.25f) : new Color(UITheme.Amber.r, UITheme.Amber.g, UITheme.Amber.b, 0.3f);
                theme.Fill(cr, fill);
                string tip = chip.Value == 0 ? "открыто" : chip.Value == 1 ? "под одеждой" : "";
                GUI.Label(cr, new GUIContent(chip.Value == 1 ? UITheme.Colored(chip.Key, UITheme.Dim) : chip.Key, tip), theme.Center);
                if (chip.Value == 1 && cr.Contains(Event.current.mousePosition)) erpHint = chip.Key + ": под одеждой. Снимите форму и верхнюю одежду (инвентарь).";
                cx += cw + 4f;
            }
            y += 28f;
        }

        void ErpPartnerPage(StationSim sim, CrewMember me, CrewMember t, float x, ref float y, float w)
        {
            ErpBodyRow(me, "Вы", x, ref y, w);
            ErpBodyRow(t, sim.VisibleName(t), x, ref y, w);
            y += 4f;
            erpTab = Mathf.Clamp(erpTab, 0, ErpTabs.Length - 1);
            float tw = (w - 4f * (ErpTabs.Length - 1)) / ErpTabs.Length;
            for (int i = 0; i < ErpTabs.Length; i++)
                if (GUI.Button(new Rect(x + i * (tw + 4f), y, tw, 28), ErpTabs[i], erpTab == i ? theme.TabActive : theme.Tab)) erpTab = i;
            y += 36f;
            float bw = (w - 6f) / 2f;
            if (erpTab == 0)
            {
                erpShowAll = theme.Toggle(new Rect(x, y, Mathf.Min(w, 360f), 24f), "Показывать недоступные (с причиной)", erpShowAll);
                y += 30f;
                int shown = 0;
                foreach (string cat in StationSim.LewdCategories)
                {
                    List<LewdInteractionDef> list = new List<LewdInteractionDef>();
                    List<string> whys = new List<string>();
                    foreach (LewdInteractionDef d in StationSim.LewdInteractions)
                    {
                        if (d.category != cat) continue;
                        string why = sim.LewdInteractionCheck(me, t, d);
                        if (why != null && !erpShowAll) continue;
                        list.Add(d);
                        whys.Add(why);
                    }
                    if (list.Count == 0) continue;
                    y = CtHeader(x, y, w, cat, null);
                    int col = 0;
                    for (int i = 0; i < list.Count; i++)
                    {
                        Rect br = new Rect(x + col * (bw + 6f), y, bw, 32);
                        if (ErpButton(br, list[i].Label, whys[i])) ErpCommand(sim, "/lewd do " + t.Id + " " + list[i].id);
                        if (whys[i] == null && br.Contains(Event.current.mousePosition)) erpHint = list[i].Hint;
                        shown++;
                        col++;
                        if (col == 2) { col = 0; y += 36f; }
                    }
                    if (col != 0) y += 36f;
                    y += 4f;
                }
                if (shown == 0)
                {
                    string none = StationSim.LewdInteractions.Length == 0 ? "Нет файла Resources/Data/lewd_interactions.json."
                        : "Сейчас ничего не доступно: подойдите вплотную, снимите одежду или включите «Показывать недоступные».";
                    GUI.Label(new Rect(x, y, w, 40), UITheme.Colored(none, UITheme.Dim), new GUIStyle(theme.Small) { wordWrap = true });
                    y += 44f;
                }
                GUI.Label(new Rect(x, y + 4, w, 36), UITheme.Colored("Первое действие приглашает партнёра в сцену; после согласия действия идут сразу. Тексты появляются в чате розовым у тех, кто в ERP.", UITheme.Dim),
                    new GUIStyle(theme.Small) { wordWrap = true });
                y += 40f;
                return;
            }

            int c2 = 0;
            foreach (StationSim.LewdAction a in ErpToyActions)
            {
                string label = StationSim.LewdActionLabel(a);
                if (a == StationSim.LewdAction.Toy && me.HeldItem != null && AdultCatalog.IsToy(me.HeldItem.Def.type)) label = "Использовать: " + me.HeldItem.Def.name;
                if (a == StationSim.LewdAction.Dress && me.HeldItem != null && AdultCatalog.IsRestraint(me.HeldItem.Def.type)) label = "Надеть: " + me.HeldItem.Def.name;
                if (ErpButton(new Rect(x + c2 * (bw + 6f), y, bw, 34), label, sim.LewdCheck(me, t, a, 0)))
                    ErpCommand(sim, "/lewd request " + t.Id + " " + (int)a);
                c2++;
                if (c2 == 2) { c2 = 0; y += 38f; }
            }
            if (c2 != 0) y += 38f;
            y += 6f;
            y = CtHeader(x, y, w, "Связать верёвкой", "шибари, видно на персонаже");
            erpTieMask = ErpTieToggles(x, y, w, erpTieMask, AdultCatalog.TieAll);
            y += 32f;
            if (ErpButton(new Rect(x, y, w, 32), "Предложить связать: " + (erpTieMask == 0 ? "—" : StationSim.TieText(erpTieMask)),
                    sim.LewdCheck(me, t, StationSim.LewdAction.Restraint, erpTieMask)))
                ErpCommand(sim, "/lewd request " + t.Id + " " + (int)StationSim.LewdAction.Restraint + " " + erpTieMask);
            y += 36f;
            if (t.LewdTies != 0 && GUI.Button(new Rect(x, y, w, 30), "Развязать партнёра (" + StationSim.TieText(t.LewdTies) + ")", theme.ButtonPrimary))
                ErpCommand(sim, "/lewd untie " + t.Id);
            if (t.LewdTies != 0) y += 34f;
            GUI.Label(new Rect(x, y + 4, w, 36), UITheme.Colored("То же с предметом в руке: ЛКМ по партнёру (намерение «помощь»). Внутри сцены — сразу, иначе — приглашение.", UITheme.Dim),
                new GUIStyle(theme.Small) { wordWrap = true });
            y += 40f;
        }
    }
}
