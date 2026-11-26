using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The way onto the station: "Начать игру" → the class (a department, on a card with a view of its real rooms drawn
    /// from the station map — Tools/dept_previews.py — and the head of the department in uniform) → the position in it
    /// (a list with each job's slots, chain of command, access and skills) → the arrivals shuttle and the start of the shift.
    /// </summary>
    public partial class StationUI
    {
        int jobStage;                 // 0 the classes, 1 the positions of the chosen class
        string jobDept;               // the chosen class
        float jobStageT;              // the slide-in of the stage
        Vector2 posScroll;
        readonly Dictionary<string, Texture2D> deptArt = new Dictionary<string, Texture2D>();

        static readonly string[] ClassOrder = { "command", "security", "engineering", "medical", "science", "robotics", "supply", "service", "civilian" };

        static string ClassBlurb(string d)
        {
            switch (d)
            {
                case "command": return "Руководство станцией и контроль над персоналом.";
                case "security": return "Защита станции и поддержание порядка.";
                case "engineering": return "Двигатель, питание, атмосфера и ремонт.";
                case "medical": return "Забота о здоровье экипажа и лечение.";
                case "science": return "Исследования, технологии и аномалии.";
                case "robotics": return "Киборги, мехи и MOD-костюмы.";
                case "supply": return "Поставки, шахты и снабжение станции.";
                case "service": return "Кухня, бар, гидропоника и порядок.";
                default: return "Свободная роль: помогать всем отделам.";
            }
        }

        static string ClassMotto(string d)
        {
            switch (d)
            {
                case "command": return "Порядок. Контроль. Лидерство.";
                case "security": return "Закон. Защита. Бдительность.";
                case "engineering": return "Свет, воздух и тяга — на вас.";
                case "medical": return "Спасти всех, кого можно спасти.";
                case "science": return "Знание — тоже оружие.";
                case "robotics": return "Железо, которое думает.";
                case "supply": return "Всё нужное — вовремя.";
                case "service": return "Сытый экипаж — живой экипаж.";
                default: return "Каждые руки на счету.";
            }
        }

        static string ClassAbout(string d)
        {
            switch (d)
            {
                case "command": return "Командный отдел отвечает за руководство станцией, принятие важных решений и координацию работы всего экипажа.";
                case "security": return "Служба безопасности следит за законом, ведёт досье, задерживает нарушителей и защищает станцию от угроз.";
                case "engineering": return "Инженеры запускают суперматерию, держат питание и атмосферу, чинят пробоины и строят новое.";
                case "medical": return "Медики лечат раны и болезни, переливают кровь, оперируют и возвращают к жизни.";
                case "science": return "Учёные изучают технологии, ксенобиологию и аномалии, печатают новое оборудование.";
                case "robotics": return "Робототехники собирают киборгов, мехов и MOD-костюмы и чинят синтетиков.";
                case "supply": return "Карго заказывает и развозит грузы, шахтёры добывают руду на Лаваленде.";
                case "service": return "Повара, бармены, ботаники и уборщики делают станцию местом, где можно жить.";
                default: return "Ассистенты берутся за любую работу и помогают отделам там, где не хватает рук.";
            }
        }

        Texture2D DeptArt(string d)
        {
            Texture2D t;
            if (deptArt.TryGetValue(d, out t)) return t;
            string id = d == "civilian" ? "living" : d;
            t = Resources.Load<Texture2D>("UI/dept_" + id);
            if (t != null) t.filterMode = FilterMode.Point;
            deptArt[d] = t;
            return t;
        }

        List<JobDef> JobsOf(string dept) { return game.Catalog.Jobs.FindAll(j => j.department == dept); }

        JobDef HeadOf(string dept)
        {
            List<JobDef> l = JobsOf(dept);
            JobDef h = l.Find(j => j.head);
            return h ?? (l.Count > 0 ? l[0] : null);
        }

        static string Slots(List<JobDef> jobs)
        {
            int total = 0;
            foreach (JobDef j in jobs) { if (j.slots >= 99) return "∞"; total += j.slots; }
            return "0 / " + total;
        }

        void DrawJobs()
        {
            EnsureHoloTextures();
            EnsureHoloStyles();
            MenuShade();
            if (Event.current.type == EventType.Repaint) jobStageT += Time.unscaledDeltaTime * 3f;
            float a = Ease(jobStageT);
            Block(new Rect(0, 0, W, H));
            // the header strip: the emblem, the terminal's name, who is choosing
            theme.Fill(new Rect(0, 0, W, 64), new Color(0.01f, 0.025f, 0.06f, 0.85f));
            theme.Fill(new Rect(0, 63, W, 1), new Color(0.3f, 0.6f, 1f, 0.5f));
            Tex(new Rect(18, 6, 52, 52), Emblem(), new Color(0.55f, 0.8f, 1f, 1f));
            GUI.Label(new Rect(80, 8, 600, 28), UITheme.Colored(Spaced("STARFORGE"), Color.white), holoHead);
            GUI.Label(new Rect(80, 34, 600, 20), UITheme.Colored("Терминал распределения экипажа", new Color(0.55f, 0.75f, 0.95f)), holoSmall);
            GUI.Label(new Rect(W - 420, 12, 400, 20), UITheme.Colored("Добро пожаловать, " + game.Profile.name + ".", Color.white), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
            GUI.Label(new Rect(W - 420, 32, 400, 20), UITheme.Colored("Смена ещё не началась · шаттл прибытия у причала", UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
            if (jobStage == 0) DrawClasses(a); else DrawPositions(a);
        }

        void SetJobStage(int s) { jobStage = s; jobStageT = 0f; posScroll = Vector2.zero; game.Sound.Click(); }

        // ------------------------------------------------------------ stage 1: the classes

        void DrawClasses(float a)
        {
            float top = 84f, side = Mathf.Min(420f, W * 0.27f);
            Rect grid = new Rect(28, top + 66, W - side - 84, H - top - 66 - 84);
            theme.Fill(new Rect(28, top + 4, 4, 46), new Color(0.3f, 0.6f, 1f));
            GUI.Label(new Rect(44, top, 600, 34), UITheme.Colored("Выбор класса", Color.white), new GUIStyle(holoHead) { fontSize = 28 });
            GUI.Label(new Rect(44, top + 34, 900, 20), UITheme.Colored("Выберите направление вашей будущей работы на станции.", new Color(0.7f, 0.8f, 0.92f)), holoSmall);
            if (jobDept == null) jobDept = game.SelectedJob != null ? game.SelectedJob.department : "command";
            List<string> classes = new List<string>();
            foreach (string d in ClassOrder) if (JobsOf(d).Count > 0) classes.Add(d);
            int cols = W > 1500 ? 3 : 2;
            int rows = Mathf.CeilToInt(classes.Count / (float)cols);
            float gap = 16f;
            float cw = (grid.width - gap * (cols - 1)) / cols, ch = Mathf.Min(170f, (grid.height - gap * (rows - 1)) / rows);
            for (int k = 0; k < classes.Count; k++)
            {
                string d = classes[k];
                float appear = Ease((jobStageT - k * 0.06f) * 2f);
                Rect r = new Rect(grid.x + (k % cols) * (cw + gap), grid.y + (k / cols) * (ch + gap) + (1f - appear) * 24f, cw, ch);
                if (ClassCard(d, r, d == jobDept, appear * a)) { if (jobDept == d) SetJobStage(1); else { jobDept = d; game.Sound.Click(); } }
            }
            // the info panel of the chosen class
            Rect info = new Rect(W - side - 28, top, side, H - top - 84);
            ClassInfo(info, jobDept, a);
            // the bottom bar: back, a hint, next
            Rect bar = new Rect(0, H - 64, W, 64);
            theme.Fill(bar, new Color(0.01f, 0.025f, 0.06f, 0.85f));
            if (HoloButton("jobs.back", new Rect(28, H - 54, 180, 44), "◂  Назад", new Color(0.4f, 0.6f, 0.9f))) StartTransition(() => game.Phase = GamePhase.MainMenu);
            // the station map for the shift (reloads onto it)
            int si = System.Array.IndexOf(StationGame.Stations, StationGame.StationId);
            if (HoloButton("jobs.map", new Rect(220, H - 54, 300, 44), "Станция: " + StationGame.StationNames[Mathf.Max(0, si)] + "  ▸", new Color(0.4f, 0.8f, 0.7f)))
                game.SetStation(StationGame.Stations[(si + 1) % StationGame.Stations.Length]);
            GUI.Label(new Rect(240, H - 54, W - 480, 44), UITheme.Colored("ⓘ  Выберите класс, чтобы увидеть доступные должности. Двойной клик — сразу к должностям.", UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter });
            if (HoloButton("jobs.next", new Rect(W - 236, H - 54, 208, 44), "Далее  ▸", new Color(0.4f, 0.55f, 1f))) SetJobStage(1);
        }

        /// <summary>A class card: the view of the department's rooms, tinted in its colour, its head in uniform, the name,
        /// a line about it and the slots. True when clicked.</summary>
        bool ClassCard(string d, Rect r, bool selected, float alpha)
        {
            DepartmentInfo di = CrewCatalog.Department(d);
            Color col = di.Color;
            bool hover = r.Contains(Event.current.mousePosition);
            float lift = (hover ? 1f : 0f) + (selected ? 1f : 0f);
            Texture2D art = DeptArt(d);
            if (art != null) { GUI.color = new Color(0.55f + lift * 0.12f, 0.6f + lift * 0.12f, 0.7f + lift * 0.1f, alpha); GUI.DrawTexture(r, art, ScaleMode.ScaleAndCrop); GUI.color = Color.white; }
            theme.Fill(r, new Color(col.r * 0.12f, col.g * 0.12f, col.b * 0.2f, 0.45f * alpha));
            theme.Fill(new Rect(r.x, r.y, r.width * 0.62f, r.height), new Color(0.01f, 0.02f, 0.05f, 0.45f * alpha));   // the text side darker
            // the frame: thin, brighter and glowing when chosen
            Color fc = new Color(col.r, col.g, col.b, (selected ? 1f : hover ? 0.75f : 0.45f) * alpha);
            float bw = selected ? 2f : 1f;
            theme.Fill(new Rect(r.x, r.y, r.width, bw), fc); theme.Fill(new Rect(r.x, r.yMax - bw, r.width, bw), fc);
            theme.Fill(new Rect(r.x, r.y, bw, r.height), fc); theme.Fill(new Rect(r.xMax - bw, r.y, bw, r.height), fc);
            if (selected)
            {
                Tex(new Rect(r.x - 20, r.y - 20, r.width + 40, r.height + 40), radialTex, new Color(col.r, col.g, col.b, 0.12f * (0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 3f))));
                Brackets(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), fc, 14);
            }
            // the head of the department, dressed for the job
            JobDef head = HeadOf(d);
            if (head != null)
            {
                Sprite[] f = CharacterSprites.Get(game.Profile, head);
                float s = Mathf.Min(r.height * 0.62f, 96f);
                Tex(new Rect(r.x + 14 - 8, r.y + 10 - 8, s + 16, s + 16), radialTex, new Color(col.r, col.g, col.b, 0.35f * alpha));
                if (f != null && f.Length > 0) theme.Sprite(new Rect(r.x + 14, r.y + 6, s, s), f[0]);
            }
            DepartmentInfo dd = di;
            GUI.Label(new Rect(r.x + 16, r.yMax - 76, r.width - 110, 28), UITheme.Colored("<b>" + dd.Name + "</b>", new Color(1f, 1f, 1f, alpha)), new GUIStyle(holoHead) { fontSize = 20 });
            GUI.Label(new Rect(r.x + 16, r.yMax - 48, r.width * 0.62f, 40), UITheme.Colored(ClassBlurb(d), new Color(0.78f, 0.85f, 0.95f, alpha)), holoSmall);
            GUI.Label(new Rect(r.xMax - 110, r.yMax - 34, 96, 24), UITheme.Colored("☺ " + Slots(JobsOf(d)), new Color(0.85f, 0.92f, 1f, alpha)), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleRight });
            if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0) { Event.current.Use(); return true; }
            return false;
        }

        void ClassInfo(Rect info, string d, float a)
        {
            DepartmentInfo di = CrewCatalog.Department(d);
            Color col = di.Color;
            theme.Fill(info, new Color(0.015f, 0.03f, 0.07f, 0.88f));
            Brackets(info, new Color(col.r, col.g, col.b, 0.7f), 18);
            float x = info.x + 22, w = info.width - 44, y = info.y + 20;
            JobDef head = HeadOf(d);
            if (head != null)
            {
                Sprite[] f = CharacterSprites.Get(game.Profile, head);
                Tex(new Rect(x - 10, y - 10, 100, 100), radialTex, new Color(col.r, col.g, col.b, 0.4f));
                if (f != null && f.Length > 0) theme.Sprite(new Rect(x, y, 80, 80), f[Mathf.FloorToInt(Time.unscaledTime * 0.8f) % Mathf.Min(4, f.Length)]);
            }
            GUI.Label(new Rect(x + 96, y + 8, w - 96, 30), UITheme.Colored("<b>" + di.Name + "</b>", col), new GUIStyle(holoHead) { fontSize = 22 });
            GUI.Label(new Rect(x + 96, y + 42, w - 96, 20), UITheme.Colored("«" + ClassMotto(d) + "»", UITheme.Dim), holoSmall);
            y += 100;
            theme.Fill(new Rect(x, y, w, 1), new Color(col.r, col.g, col.b, 0.4f));
            y += 12;
            GUI.Label(new Rect(x, y, w, 70), UITheme.Colored(ClassAbout(d), new Color(0.82f, 0.88f, 0.96f)), holoSmall);
            y += 76;
            GUI.Label(new Rect(x, y, w, 20), UITheme.Colored("<b>Особенности:</b>", Color.white), holoSmall);
            y += 22;
            GUI.Label(new Rect(x + 14, y, w - 14, 60), UITheme.Colored(JobBonus(d), new Color(0.75f, 0.82f, 0.92f)), holoSmall);
            y += 64;
            GUI.Label(new Rect(x, y, w, 20), UITheme.Colored("<b>Должности:</b>", Color.white), holoSmall);
            y += 22;
            GUI.Label(new Rect(x, y, w, 18), UITheme.Colored("Рация: " + di.Channel + " (" + di.RadioKey + ")", UITheme.Dim), holoSmall);
            y += 22;
            foreach (JobDef j in JobsOf(d))
            {
                if (y > info.yMax - 26) break;
                GUI.Label(new Rect(x + 4, y, w - 4, 20), UITheme.Colored("◆ ", col) + UITheme.Colored(j.name, j.head ? UITheme.Gold : new Color(0.85f, 0.9f, 0.96f)), holoSmall);
                y += 20;
            }
        }

        // ------------------------------------------------------------ stage 2: the positions

        void DrawPositions(float a)
        {
            string d = jobDept ?? "command";
            DepartmentInfo di = CrewCatalog.Department(d);
            Color col = di.Color;
            List<JobDef> jobs = JobsOf(d);
            if (game.SelectedJob == null || game.SelectedJob.department != d) { game.SelectedJob = jobs.Count > 0 ? jobs[0] : null; if (game.SelectedJob != null) game.Profile.jobId = game.SelectedJob.id; }
            float top = 84f;
            if (HoloButton("pos.back", new Rect(28, top, 200, 40), "◂  К классам", new Color(0.4f, 0.6f, 0.9f))) { SetJobStage(0); return; }
            // the class on the left, with its picture
            Rect left = new Rect(28, top + 56, Mathf.Min(400f, W * 0.28f), H - top - 56 - 84);
            theme.Fill(left, new Color(0.015f, 0.03f, 0.07f, 0.88f));
            Texture2D art = DeptArt(d);
            if (art != null) { GUI.color = new Color(0.6f, 0.65f, 0.75f, a); GUI.DrawTexture(new Rect(left.x, left.y, left.width, left.width * 0.5f), art, ScaleMode.ScaleAndCrop); GUI.color = Color.white; }
            Brackets(left, new Color(col.r, col.g, col.b, 0.7f), 18);
            float x = left.x + 20, w = left.width - 40, y = left.y + left.width * 0.5f + 14;
            GUI.Label(new Rect(x, y, w, 30), UITheme.Colored("<b>" + di.Name + "</b>", col), new GUIStyle(holoHead) { fontSize = 22 });
            y += 32;
            GUI.Label(new Rect(x, y, w, 20), UITheme.Colored(ClassBlurb(d), new Color(0.8f, 0.86f, 0.95f)), holoSmall);
            y += 30;
            GUI.Label(new Rect(x, y, w, 80), UITheme.Colored(ClassAbout(d), new Color(0.72f, 0.8f, 0.9f)), holoSmall);
            // the positions on the right
            Rect list = new Rect(left.xMax + 20, top + 56, W - left.xMax - 48, H - top - 56 - 84 - 120);
            GUI.Label(new Rect(list.x, top + 8, list.width, 30), UITheme.Colored(Spaced("Выбор должности"), Color.white), new GUIStyle(holoHead) { fontSize = 20 });
            theme.Fill(list, new Color(0.015f, 0.03f, 0.07f, 0.82f));
            float rowH = 58f;
            Rect view = new Rect(0, 0, list.width - 20, jobs.Count * (rowH + 6));
            posScroll = GUI.BeginScrollView(new Rect(list.x + 8, list.y + 8, list.width - 16, list.height - 16), posScroll, view);
            for (int k = 0; k < jobs.Count; k++)
            {
                JobDef j = jobs[k];
                float appear = Ease((jobStageT - k * 0.05f) * 2.5f);
                Rect r = new Rect((1f - appear) * 30f, k * (rowH + 6), view.width, rowH);
                bool sel = game.SelectedJob == j, hover = r.Contains(Event.current.mousePosition);
                theme.Fill(r, sel ? new Color(col.r * 0.25f, col.g * 0.25f, col.b * 0.35f, 0.9f) : new Color(0.03f, 0.06f, 0.12f, hover ? 0.95f : 0.75f));
                Color fc = new Color(col.r, col.g, col.b, sel ? 1f : hover ? 0.6f : 0.25f);
                theme.Fill(new Rect(r.x, r.y, r.width, 1), fc); theme.Fill(new Rect(r.x, r.yMax - 1, r.width, 1), fc);
                theme.Fill(new Rect(r.x, r.y, sel ? 4 : 2, r.height), fc);
                Sprite[] f = CharacterSprites.Get(game.Profile, j);
                if (f != null && f.Length > 0) theme.Sprite(new Rect(r.x + 12, r.y + 3, 52, 52), f[0]);
                GUI.Label(new Rect(r.x + 76, r.y + 7, r.width - 200, 24), UITheme.Colored("<b>" + j.name + "</b>", j.head ? UITheme.Gold : Color.white), new GUIStyle(holoLabel) { fontSize = 17 });
                GUI.Label(new Rect(r.x + 76, r.y + 31, r.width - 200, 20), UITheme.Colored(j.title + (string.IsNullOrEmpty(j.supervisors) ? "" : " · подчиняется: " + j.supervisors), UITheme.Dim), holoSmall);
                GUI.Label(new Rect(r.xMax - 110, r.y, 96, rowH), UITheme.Colored(j.slots >= 99 ? "∞" : "0 / " + j.slots, new Color(0.8f, 0.88f, 1f)), new GUIStyle(holoLabel) { alignment = TextAnchor.MiddleRight });
                if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    if (sel && Event.current.clickCount > 1) { Event.current.Use(); LaunchShift(); }
                    else { game.SelectedJob = j; game.Profile.jobId = j.id; game.Sound.Click(); Event.current.Use(); }
                }
            }
            GUI.EndScrollView();
            // the chosen position: what it gives
            JobDef s = game.SelectedJob;
            Rect desc = new Rect(list.x, list.yMax + 10, list.width, 110);
            theme.Fill(desc, new Color(0.015f, 0.03f, 0.07f, 0.88f));
            Brackets(desc, new Color(col.r, col.g, col.b, 0.5f), 12);
            if (s != null)
            {
                string skills = "";
                foreach (SkillValue sv in s.skills) skills += SkillName(sv.id) + " " + sv.value + "   ";
                GUI.Label(new Rect(desc.x + 16, desc.y + 10, desc.width - 32, 24), UITheme.Colored("<b>" + s.name + "</b>" + (s.head ? "  · глава отдела" : ""), col), holoLabel);
                GUI.Label(new Rect(desc.x + 16, desc.y + 36, desc.width - 32, 20), UITheme.Colored("Навыки: " + (skills.Length > 0 ? skills : "базовые"), new Color(0.8f, 0.86f, 0.95f)), holoSmall);
                GUI.Label(new Rect(desc.x + 16, desc.y + 58, desc.width - 32, 20), UITheme.Colored("Доступов на ID-карте: " + s.access.Length + "   ·   рация: " + di.Channel + " (" + di.RadioKey + ")", UITheme.Dim), holoSmall);
                GUI.Label(new Rect(desc.x + 16, desc.y + 80, desc.width - 32, 20), UITheme.Colored(string.IsNullOrEmpty(s.supervisors) ? "Подчиняется: командованию станции." : "Подчиняется: " + s.supervisors, UITheme.Dim), holoSmall);
            }
            if (!string.IsNullOrEmpty(game.LoadError))
                GUI.Label(new Rect(28, H - 96, W - 56, 24), UITheme.Colored("Ошибка загрузки: " + game.LoadError, UITheme.Red), holoSmall);
            Rect bar = new Rect(0, H - 64, W, 64);
            theme.Fill(bar, new Color(0.01f, 0.025f, 0.06f, 0.85f));
            if (HoloButton("pos.char", new Rect(28, H - 54, 200, 44), "Персонаж", new Color(0.4f, 0.6f, 0.9f))) { editingSlot = CharacterSlots.Current; game.Phase = GamePhase.Creator; }
            GUI.Label(new Rect(250, H - 54, W - 560, 44), UITheme.Colored("Вы прилетите на станцию шаттлом прибытия вместе с остальным экипажем.", UITheme.Dim), new GUIStyle(holoSmall) { alignment = TextAnchor.MiddleCenter });
            GUI.enabled = s != null;
            if (HoloButton("pos.go", new Rect(W - 296, H - 54, 268, 44), "Выбрать должность  ▸", new Color(0.4f, 0.55f, 1f))) LaunchShift();
            GUI.enabled = true;
        }
    }
}
