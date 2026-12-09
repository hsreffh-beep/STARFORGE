using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Windows of the BM monitoring consoles: station / atmos alerts, operating computer, APC control, slot machine.</summary>
    public partial class StationUI
    {
        static readonly Dictionary<string, string> AlarmKindRu = new Dictionary<string, string> { { "atmos", "Атмосфера" }, { "fire", "Пожар" }, { "power", "Питание" } };

        void DrawAlertConsole(Machine m, Rect b, bool atmosOnly)
        {
            List<StationAlarm> alarms = Sim.ActiveAlarms(atmosOnly);
            string[] kinds = atmosOnly ? new[] { "atmos" } : new[] { "fire", "atmos", "power" };
            float colW = b.width / kinds.Length;
            for (int k = 0; k < kinds.Length; k++)
            {
                Rect col = new Rect(b.x + k * colW, b.y, colW - 8, b.height);
                theme.BoxLight(col);
                List<StationAlarm> mine = alarms.FindAll(a => a.Kind == kinds[k]);
                GUI.Label(new Rect(col.x + 10, col.y + 6, col.width - 20, 22), "<b>" + AlarmKindRu[kinds[k]] + "</b>  " +
                          (mine.Count == 0 ? UITheme.Colored("тревог нет", UITheme.Green) : UITheme.Colored(mine.Count + " трев.", UITheme.Red)), theme.Label);
                float y = col.y + 34;
                foreach (StationAlarm a in mine)
                {
                    if (y > col.yMax - 22) break;
                    GUI.Label(new Rect(col.x + 14, y, col.width - 24, 20), UITheme.Colored("● ", UITheme.Red) + a.AreaName, theme.Small);
                    y += 22;
                }
            }
        }

        void DrawOperatingComputer(Machine m, Rect b)
        {
            Int2? table = Sim.OperatingTableOf(m);
            if (table == null) { GUI.Label(new Rect(b.x, b.y, b.width, 24), UITheme.Colored("Операционный стол не найден рядом с консолью.", UITheme.Amber), theme.Label); return; }
            CrewMember p = Sim.PatientOn(table.Value);
            if (p == null) { GUI.Label(new Rect(b.x, b.y, b.width, 24), "Стол свободен. Уложите пациента на операционный стол.", theme.Label); return; }
            string stat = p.Dead ? UITheme.Colored(p.Name + " — мёртв", UITheme.Red) : p.Critical ? UITheme.Colored("Без сознания", UITheme.Amber) : UITheme.Colored("В сознании", UITheme.Green);
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>" + p.Name + "</b>   " + stat + "   группа крови " + p.BloodType, theme.Label); y += 28;
            float hp = Mathf.Clamp(p.Health, -100f, 100f);
            Rect bar = new Rect(b.x, y, b.width, 16);
            theme.BoxLight(bar);
            GUI.color = hp > 50 ? UITheme.Green : hp > 0 ? UITheme.Amber : UITheme.Red;
            GUI.DrawTexture(new Rect(bar.x + 2, bar.y + 2, (bar.width - 4) * (hp + 100f) / 200f, bar.height - 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(bar.x, bar.y - 2, bar.width, 20), "Здоровье " + Mathf.RoundToInt(p.Health) + " / 100", theme.Small);
            y += 24;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Травмы <b>" + Mathf.RoundToInt(p.Brute) + "</b>   Ожоги <b>" + Mathf.RoundToInt(p.Burn) +
                      "</b>   Токсины <b>" + Mathf.RoundToInt(p.Tox) + "</b>   Удушье <b>" + Mathf.RoundToInt(p.Oxy) + "</b>", theme.Label);
            y += 30;
            if (p.Surgery == null || p.Surgery.Def == null)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("Операций не идёт.", UITheme.Dim), theme.Label);
                return;
            }
            SurgeryDef d = p.Surgery.Def;
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Операция:</b> " + d.Name + UITheme.Colored("   (" + p.Surgery.Zone + ")", UITheme.Dim), theme.Label); y += 26;
            for (int i = 0; i < d.Steps.Length; i++)
            {
                SurgeryStepDef st = Surgeries.Step(d.Steps[i]);
                string name = Surgeries.StepName(d.Steps[i]);
                string mark = i < p.Surgery.Step ? UITheme.Colored("✓ ", UITheme.Green) : i == p.Surgery.Step ? UITheme.Colored("▶ ", UITheme.NeonCyan) : "   ";
                string tools = "";
                if (i == p.Surgery.Step && st != null && st.tools.Length > 0)
                {
                    List<string> t = new List<string>();
                    foreach (SurgeryTool tool in st.tools) t.Add(tool.key + " " + Mathf.RoundToInt(tool.pct) + "%");
                    tools = UITheme.Colored("   инструменты: " + string.Join(", ", t.ToArray()), UITheme.Dim);
                }
                GUI.Label(new Rect(b.x + 6, y, b.width - 6, 20), mark + name + tools, theme.Small);
                y += 20;
                if (y > b.yMax - 20) break;
            }
        }

        string prisonerMsg = "";

        void DrawPrisonerConsole(Machine m, Rect b)
        {
            if (!Sim.CanUsePrisonerConsole(Sim.Player)) { GUI.Label(new Rect(b.x, b.y, b.width, 24), UITheme.Colored("Требуется доступ брига.", UITheme.Amber), theme.Label); return; }
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Химические импланты</b>", theme.Label); y += 26;
            List<StationSim.TrackedImplant> chem = Sim.TrackedImplants("/obj/item/implant/chem");
            if (chem.Count == 0) { GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("нет", UITheme.Dim), theme.Small); y += 22; }
            foreach (StationSim.TrackedImplant t in chem)
            {
                GUI.Label(new Rect(b.x, y + 4, 330, 20), t.Who.Name + "  ·  " + Mathf.RoundToInt(t.Implant.Chem != null ? t.Implant.Chem.Total : 0f) + " ед.", theme.Small);
                float[] doses = { 1f, 5f, 10f };
                for (int i = 0; i < 3; i++)
                    if (GUI.Button(new Rect(b.x + 340 + i * 64, y, 60, 26), "×" + doses[i], theme.Button)) Toast(Sim.ChemImplantInject(Sim.Player, t.Who, t.Implant, doses[i]));
                y += 30;
            }
            y += 8;
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Следящие импланты</b>", theme.Label); y += 26;
            prisonerMsg = GUI.TextField(new Rect(b.x, y, 330, 24), prisonerMsg ?? "");
            GUI.Label(new Rect(b.x + 340, y + 2, 300, 22), UITheme.Colored("← сообщение для «Написать»", UITheme.Dim), theme.Small);
            y += 30;
            List<StationSim.TrackedImplant> track = Sim.TrackedImplants("/obj/item/implant/tracking");
            if (track.Count == 0) GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("нет", UITheme.Dim), theme.Small);
            foreach (StationSim.TrackedImplant t in track)
            {
                StationArea a = Sim.Map.AreaAt(t.Who.Cell.x, t.Who.Cell.y);
                GUI.Label(new Rect(b.x, y + 4, 330, 20), t.Who.Name + "  ·  " + (a != null ? a.name : "неизвестно") + (t.Who.Dead ? UITheme.Colored("  (мёртв)", UITheme.Red) : ""), theme.Small);
                if (GUI.Button(new Rect(b.x + 340, y, 120, 26), "Написать", theme.Button)) Toast(Sim.PrisonerMessage(Sim.Player, t.Who, prisonerMsg) ?? "Введите текст.");
                y += 30;
                if (y > b.yMax - 30) break;
            }
        }

        void DrawBankMachine(Machine m, Rect b)
        {
            StationSim.BankState s = Sim.Bank(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Баланс станции (бюджет карго): <b>" + Sim.CargoBudget + " кр.</b>", theme.Label);
            GUI.Label(new Rect(b.x, b.y + 28, b.width, 22), s.Siphoning ? UITheme.Colored("ВЫКАЧКА ИДЁТ: снято " + s.Credits + " кр.", UITheme.Red) : UITheme.Colored("Простой.", UITheme.Dim), theme.Label);
            if (!s.Siphoning) { if (GUI.Button(new Rect(b.x, b.y + 64, 220, 32), "Начать выкачку", theme.Button)) Toast(Sim.BankSiphon(Sim.Player, m)); }
            else if (GUI.Button(new Rect(b.x, b.y + 64, 220, 32), "Остановить и забрать", theme.Button)) Toast("Голочип на " + Sim.BankHalt(Sim.Player, m) + " кр.");
        }

        string dnaBlock;
        Vector2 cloneScroll;
        const string DnaCycle = "ATGCX";

        /// <summary>BM cloning console: the last message, the scanner's occupant and the scan, the records with
        /// their clone and delete keys, the pods with their growth, autoprocess.</summary>
        void DrawCloningConsole(Machine m, Rect b)
        {
            List<CloneRecord> records = m.CloneRecords;
            List<Machine> pods = Sim.ClonePods(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), Sim.Elapsed - m.CloneMessageAt < 15f && !string.IsNullOrEmpty(m.CloneMessage) ? m.CloneMessage : UITheme.Colored("Готово к работе.", UITheme.Dim), theme.Label);
            Machine sc = Sim.CloneScanner(m);
            CrewMember occ = sc != null ? sc.Occupant : null;
            string scanState = sc == null ? "Сканер не подключён: нужен ДНК-сканер рядом." : occ == null ? "Сканер пуст." : "В сканере: " + occ.Name + (occ.Dead ? " (мёртв)" : "");
            GUI.Label(new Rect(b.x, b.y + 26, b.width - 152, 22), scanState, theme.Label);
            if (GUI.Button(new Rect(b.x + b.width - 148, b.y + 24, 148, 26), "Сканировать", theme.Button))
                Toast(Sim.CloneScan(Sim.Player, m) ?? "Запись создана.");
            float content = 42f + records.Count * 24f + pods.Count * 44f + 14f;
            cloneScroll = GUI.BeginScrollView(new Rect(b.x, b.y + 58, b.width, b.height - 58), cloneScroll, new Rect(0, 0, b.width - 20, content));
            float y = 0f;
            GUI.Label(new Rect(4, y, 300, 22), "Записи (" + records.Count + ")", theme.H2);
            if (GUI.Button(new Rect(b.width - 162, y - 4, 154, 26), m.CloneAutoprocess ? "Автоклон: вкл." : "Автоклон: выкл.", m.CloneAutoprocess ? theme.TabActive : theme.Button))
                Toast(Sim.CloneAutoprocessToggle(Sim.Player, m));
            y += 30;
            foreach (CloneRecord rec in records)
            {
                bool dead = rec.Body == null || rec.Body.Dead;
                GUI.Label(new Rect(4, y, b.width - 224, 22), rec.Id + " · " + rec.Name +
                          UITheme.Colored("  · " + rec.Occupation + " · кровь " + rec.BloodType + " · " + (dead ? "мёртв" : "жив"), UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(b.width - 216, y - 2, 104, 24), "Клонировать", theme.Button))
                    Toast(Sim.CloneStart(Sim.Player, m, rec) ?? rec.Name + " растёт в капсуле.");
                if (GUI.Button(new Rect(b.width - 108, y - 2, 100, 24), "Удалить", theme.ButtonDanger))
                    Toast(Sim.CloneDelete(Sim.Player, m, rec) ?? "Запись удалена.");
                y += 24;
            }
            y += 8;
            GUI.Label(new Rect(4, y, 300, 22), "Капсулы (" + pods.Count + ")", theme.H2);
            y += 28;
            foreach (Machine pod in pods)
            {
                bool busy = pod.CloneOccupant != null;
                GUI.Label(new Rect(4, y, b.width - 112, 22), Sim.ClonePodStatus(pod), theme.Small);
                if (busy)
                {
                    theme.Fill(new Rect(4, y + 24, b.width - 200, 8), new Color(0.14f, 0.19f, 0.21f, 0.9f));
                    theme.Fill(new Rect(4, y + 24, Mathf.Max(2f, (b.width - 200) * Sim.CloneCompletion(pod) / 100f), 8), UITheme.NeonCyan);
                }
                if (busy && GUI.Button(new Rect(b.width - 108, y - 2, 100, 24), "Извлечь", theme.Button))
                    Toast(Sim.CloneRelease(Sim.Player, pod) ?? "Капсула открыта.");
                y += 44;
            }
            GUI.EndScrollView();
        }

        /// <summary>BM DNA console (genetic sequencer): the occupant's 8 blocks; a block's genes, each clicked to cycle
        /// A → T → G → C → X; the joker fills the first unknown gene; scramble.</summary>
        void DrawDnaConsole(Machine m, Rect b)
        {
            CrewMember o = Sim.GeneticsOccupant(m);
            if (o == null) { GUI.Label(new Rect(b.x, b.y, b.width, 22), UITheme.Colored(Sim.ConsoleScanner(m) == null ? "Сканер не подключён." : "В сканере нет живого пациента.", UITheme.Dim), theme.Label); return; }
            DnaState d = Sim.Dna(o);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Пациент: " + o.Name + "   · облучение " + Mathf.RoundToInt(o.Radiation) + UITheme.Colored("   · джокер " + (Sim.JokerIn(m) > 0f ? Mathf.CeilToInt(Sim.JokerIn(m)) + " с" : "готов"), UITheme.Dim), theme.Label);
            float bw = (b.width - 7 * 6) / 8f;
            for (int i = 0; i < d.Index.Count; i++)
            {
                string t = d.Index[i];
                bool on = d.Active.Contains(t);
                if (GUI.Button(new Rect(b.x + i * (bw + 6), b.y + 28, bw, 40), Sim.BlockName(t) + (on ? "\n<b>активна</b>" : ""), dnaBlock == t ? theme.TabActive : theme.Tab)) dnaBlock = t;
            }
            if (dnaBlock == null || !d.Genes.ContainsKey(dnaBlock)) dnaBlock = d.Index.Count > 0 ? d.Index[0] : null;
            if (dnaBlock == null) return;
            string genes = d.Genes[dnaBlock], def = d.Default[dnaBlock];
            MutationDef md = StationSim.Mutation(dnaBlock);
            GUI.Label(new Rect(b.x, b.y + 76, b.width, 22), Sim.BlockName(dnaBlock) + (Sim.MutationDiscovered(dnaBlock) && md != null ? UITheme.Colored("  — " + md.desc, UITheme.Dim) : ""), theme.Label);
            int pairs = genes.Length / 2;
            float cw = Mathf.Min(34f, (b.width - 8) / Mathf.Max(1, pairs));
            for (int k = 0; k < genes.Length; k++)
            {
                int col = k / 2, row = k % 2;
                Rect r = new Rect(b.x + col * cw, b.y + 104 + row * 34, cw - 4, 30);
                char g = genes[k];
                string label = g == 'X' ? UITheme.Colored("X", UITheme.Red) : (def[k] == 'X' ? UITheme.Colored(g.ToString(), UITheme.Amber) : g.ToString());
                if (GUI.Button(r, label, theme.Button))
                {
                    int ci = DnaCycle.IndexOf(g);
                    char ng = DnaCycle[(ci + 1) % 4 == 4 ? 0 : (ci < 0 || ci >= 3 ? 0 : ci + 1)];
                    Toast(Sim.PulseGene(m, dnaBlock, k, ng) ?? "");
                }
            }
            float y = b.y + 180;
            if (GUI.Button(new Rect(b.x, y, 180, 28), "Джокер (первый X)", theme.Button)) { int xi = genes.IndexOf('X'); Toast(xi < 0 ? "Неизвестных генов нет." : Sim.PulseGene(m, dnaBlock, xi, 'J') ?? "Ген восстановлен."); }
            if (GUI.Button(new Rect(b.x + 188, y, 180, 28), "Перемешать ДНК", theme.Button)) Toast(Sim.ScrambleDna(m) ?? "");
        }

        static readonly Color[] ColorMateSwatches =
        {
            Color.white, new Color(0.9f, 0.2f, 0.2f), new Color(1f, 0.55f, 0.1f), new Color(1f, 0.9f, 0.2f), new Color(0.3f, 0.85f, 0.3f),
            new Color(0.2f, 0.8f, 0.9f), new Color(0.25f, 0.4f, 1f), new Color(0.65f, 0.3f, 0.95f), new Color(1f, 0.45f, 0.8f), new Color(0.55f, 0.55f, 0.55f),
        };

        /// <summary>BM Colormate (tint mode): the item, the colour (swatches and RGB), paint, clear, take out.</summary>
        void DrawColorMate(Machine m, Rect b)
        {
            ItemEntity e = Sim.ColorMateItem(m);
            Color col = Sim.ColorMateColor(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), e != null ? "Внутри: " + StationSim.ItemName(e) + (e.Tinted ? UITheme.Colored("  · окрашен #" + ColorUtility.ToHtmlStringRGB(e.Tint), UITheme.Dim) : "") : UITheme.Colored("Пусто — положите одежду, рюкзак, пояс или кошелёк.", UITheme.Dim), theme.Label);
            float y = b.y + 30;
            for (int i = 0; i < ColorMateSwatches.Length; i++)
            {
                Color prev = GUI.color;
                GUI.color = ColorMateSwatches[i];
                if (GUI.Button(new Rect(b.x + i * 40, y, 34, 34), "", theme.Button)) Sim.SetColorMateColor(m, ColorMateSwatches[i]);
                GUI.color = prev;
            }
            y += 44;
            string[] ch = { "R", "G", "B" };
            float[] v = { col.r, col.g, col.b };
            for (int k = 0; k < 3; k++)
            {
                GUI.Label(new Rect(b.x, y, 24, 22), ch[k], theme.Label);
                v[k] = GUI.HorizontalSlider(new Rect(b.x + 28, y + 6, b.width - 120, 16), v[k], 0f, 1f);
                GUI.Label(new Rect(b.x + b.width - 84, y, 84, 22), Mathf.RoundToInt(v[k] * 255f).ToString(), theme.Small);
                y += 26;
            }
            Color nc = new Color(v[0], v[1], v[2], 1f);
            if (nc != col) Sim.SetColorMateColor(m, nc);
            Color pc = GUI.color;
            GUI.color = nc;
            GUI.Box(new Rect(b.x, y + 4, 60, 28), "", theme.Button);
            GUI.color = pc;
            GUI.Label(new Rect(b.x + 70, y + 8, 200, 22), "#" + ColorUtility.ToHtmlStringRGB(nc) + (StationSim.ColorMateValid(nc) ? "" : UITheme.Colored("  слишком тёмный", UITheme.Red)), theme.Small);
            y += 44;
            if (GUI.Button(new Rect(b.x, y, 140, 28), "Покрасить", theme.Button)) Toast(Sim.ColorMatePaint(Sim.Player, m));
            if (GUI.Button(new Rect(b.x + 148, y, 140, 28), "Сбросить цвет", theme.Button)) Toast(Sim.ColorMateClear(m));
            if (e != null && GUI.Button(new Rect(b.x + 296, y, 140, 28), "Достать", theme.Button)) Toast(Sim.ColorMateTake(Sim.Player, m) ?? "");
        }

        /// <summary>A plumbing machine: its buffer and pipes, bolting and turning; the synthesizer's reagent and amount
        /// (BM ChemSynthesizer).</summary>
        /// <summary>BM pool controller: the temperature, what is in the water, the drain.</summary>
        void DrawPoolController(Machine m, Rect b)
        {
            StationSim.PoolState s = Sim.PoolOfController(m);
            if (s == null) { GUI.Label(new Rect(b.x, b.y, b.width, 22), "Бассейн не найден.", theme.Label); return; }
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Бассейн: " + s.Cells.Count + " клеток" + (s.Drained ? UITheme.Colored(" · слит", UITheme.Amber) : ""), theme.Label);
            y += 26;
            GUI.Label(new Rect(b.x, y, 220, 22), "Температура: " + StationSim.PoolTempName(s.Temperature), theme.Label);
            if (GUI.Button(new Rect(b.x + 230, y, 34, 24), "−", theme.Button)) Toast(Sim.PoolTemp(m, -1));
            if (GUI.Button(new Rect(b.x + 268, y, 34, 24), "+", theme.Button)) Toast(Sim.PoolTemp(m, 1));
            y += 30;
            GUI.Label(new Rect(b.x, y, b.width, 22), "В воде: " + (s.Chem.Total > 0f ? s.Chem.Describe() + " (" + Mathf.RoundToInt(s.Chem.Total) + " ед.)" : UITheme.Colored("только вода", UITheme.Dim)), theme.Label);
            y += 26;
            if (GUI.Button(new Rect(b.x, y, 170, 26), "Слить реагенты", theme.Button)) Toast(Sim.ClearPool(m));
            if (GUI.Button(new Rect(b.x + 178, y, 170, 26), s.Drained ? "Наполнить бассейн" : "Слить бассейн", theme.Button)) Toast(Sim.PoolDrain(m));
            y += 34;
            GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Ёмкость в руке — залить реагенты (до 100 ед., меньше 10 ед. отвергается).", UITheme.Dim), theme.Small);
        }

        /// <summary>BM holodeck control console: the program list (restricted ones when emagged).</summary>
        void DrawHolodeck(Machine m, Rect b)
        {
            List<HoloProgram> progs = Sim.HoloPrograms(m);
            if (progs.Count == 0) { GUI.Label(new Rect(b.x, b.y, b.width, 22), "Голодек не найден.", theme.Label); return; }
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Сейчас: " + (Sim.HoloLoaded != null ? Sim.HoloLoaded.name : "выключено") + (m.Emagged ? UITheme.Colored("  · протоколы безопасности отключены", UITheme.Red) : ""), theme.Label);
            int cols = Mathf.Max(1, Mathf.FloorToInt(b.width / 230f));
            for (int i = 0; i < progs.Count; i++)
            {
                Rect r = new Rect(b.x + (i % cols) * 230, b.y + 30 + (i / cols) * 30, 222, 26);
                if (r.yMax > b.yMax) break;
                string n = progs[i].name.StartsWith("Holodeck - ") ? progs[i].name.Substring(11) : progs[i].name;
                if (GUI.Button(r, (progs[i].restricted ? "⚠ " : "") + n, Sim.HoloLoaded == progs[i] ? theme.TabActive : theme.Button)) Toast(Sim.LoadHoloProgram(m, progs[i].id));
            }
        }

        string plumbReagentText = "", plumbAmountText = "10";

        void DrawPlumbing(Machine m, Rect b)
        {
            StationSim.PlumbState s = Sim.Plumb(m);
            if (s == null) return;
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 22), "Буфер: " + Mathf.RoundToInt(m.Chem.Total) + "/" + Mathf.RoundToInt(m.Chem.Volume) + " ед." + (m.Chem.Total > 0f ? "  " + UITheme.Colored(m.Chem.Describe(), UITheme.Dim) : ""), theme.Label);
            y += 24;
            GUI.Label(new Rect(b.x, y, b.width, 22), (s.Anchored ? "Прикручен" : UITheme.Colored("Не прикручен — гаечный ключ", UITheme.Amber)) + " · смотрит " + (s.Dir == 1 ? "на север" : s.Dir == 2 ? "на юг" : s.Dir == 4 ? "на восток" : "на запад") + " · " + Sim.PlumbPipesText(m), theme.Small);
            y += 24;
            if (GUI.Button(new Rect(b.x, y, 140, 26), "Повернуть", theme.Button)) Toast(Sim.PlumbRotate(m));
            y += 36;
            if (s.Kind.type.EndsWith("/filter") || s.Kind.type.EndsWith("/reaction_chamber"))
            {
                // the reagent typed by name (BM: GLOB.name2reagent)
                GUI.Label(new Rect(b.x, y, 80, 22), "Реагент:", theme.Label);
                plumbReagentText = GUI.TextField(new Rect(b.x + 80, y, 200, 24), plumbReagentText ?? "");
                ReagentDef pick = string.IsNullOrEmpty(plumbReagentText) ? null : Chem.Find(plumbReagentText);
                GUI.Label(new Rect(b.x + 290, y, b.width - 290, 22), pick != null ? UITheme.Colored(pick.name, UITheme.Dim) : "", theme.Small);
                y += 30;
                if (s.Kind.type.EndsWith("/filter"))
                {
                    if (pick != null && GUI.Button(new Rect(b.x, y, 140, 26), "Влево +", theme.Button)) Sim.SetFilter(m, pick.id, true, true);
                    if (pick != null && GUI.Button(new Rect(b.x + 148, y, 140, 26), "Вправо +", theme.Button)) Sim.SetFilter(m, pick.id, false, true);
                    y += 34;
                    for (int side = 0; side < 2; side++)
                    {
                        List<string> l = side == 0 ? s.Left : s.Right;
                        GUI.Label(new Rect(b.x, y, b.width, 22), side == 0 ? "Влево (восток):" : "Вправо (запад):", theme.Label);
                        y += 22;
                        foreach (string id in l.ToArray())
                        {
                            ReagentDef d = Chem.Get(id);
                            if (GUI.Button(new Rect(b.x, y, 240, 22), "× " + (d != null ? d.name : id), theme.Button)) Sim.SetFilter(m, id, side == 0, false);
                            y += 24;
                        }
                        y += 6;
                    }
                    GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("Остальное идёт прямо (юг).", UITheme.Dim), theme.Small);
                    return;
                }
                GUI.Label(new Rect(b.x, y, 80, 22), "Количество:", theme.Label);
                plumbAmountText = GUI.TextField(new Rect(b.x + 90, y, 60, 24), plumbAmountText ?? "10");
                float want;
                if (pick != null && float.TryParse(plumbAmountText, out want) && want > 0f && GUI.Button(new Rect(b.x + 160, y, 120, 24), "Добавить", theme.Button)) Sim.SetChamberRecipe(m, pick.id, want);
                y += 32;
                GUI.Label(new Rect(b.x, y, b.width, 22), s.Emptying ? UITheme.Colored("Реакция прошла — опустошается.", UITheme.Amber) : "Ждёт все реагенты рецепта:", theme.Label);
                y += 24;
                foreach (KeyValuePair<string, float> rq in new List<KeyValuePair<string, float>>(s.Required))
                {
                    ReagentDef d = Chem.Get(rq.Key);
                    if (GUI.Button(new Rect(b.x, y, 300, 22), "× " + (d != null ? d.name : rq.Key) + ": " + m.Chem.Amount(rq.Key).ToString("0.#") + "/" + rq.Value.ToString("0.#"), theme.Button)) Sim.SetChamberRecipe(m, rq.Key, 0f);
                    y += 24;
                }
                return;
            }
            if (s.Kind.type.EndsWith("/pill_press"))
            {
                string[] pk = { "pill", "patch", "bottle" }, pn = { "Таблетки", "Пластыри", "Бутылочки" };
                for (int q = 0; q < 3; q++)
                    if (GUI.Button(new Rect(b.x + q * 118, y, 112, 26), (s.Product == pk[q] ? "> " : "") + pn[q], theme.Button)) Sim.SetPress(m, pk[q], 0, null);
                y += 34;
                GUI.Label(new Rect(b.x, y, 200, 22), "Объём: " + s.Volume + " ед. (5–" + StationSim.PressMax(s.Product) + ")", theme.Label);
                if (GUI.Button(new Rect(b.x + 210, y, 34, 24), "−5", theme.Button)) Sim.SetPress(m, null, s.Volume - 5, null);
                if (GUI.Button(new Rect(b.x + 248, y, 34, 24), "+5", theme.Button)) Sim.SetPress(m, null, s.Volume + 5, null);
                y += 30;
                GUI.Label(new Rect(b.x, y, 80, 22), "Название:", theme.Label);
                string nn = GUI.TextField(new Rect(b.x + 90, y, 220, 24), s.ProductName ?? "");
                if (nn != s.ProductName) Sim.SetPress(m, null, 0, nn.Length > 40 ? nn.Substring(0, 40) : nn);
                y += 30;
                GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("В очереди на выдачу: " + s.Stored.Count, UITheme.Dim), theme.Small);
                return;
            }
            if (s.Kind.type.EndsWith("/bottler"))
            {
                GUI.Label(new Rect(b.x, y, 200, 22), "Наливать: " + s.Wanted + " ед.", theme.Label);
                if (GUI.Button(new Rect(b.x + 210, y, 34, 24), "−5", theme.Button)) Sim.SetBottler(m, s.Wanted - 5);
                if (GUI.Button(new Rect(b.x + 248, y, 34, 24), "+5", theme.Button)) Sim.SetBottler(m, s.Wanted + 5);
                y += 30;
                GUI.Label(new Rect(b.x, y, b.width, 40), UITheme.Colored("Берёт ёмкость с клетки позади, наполняет и ставит вперёд; переполненную — в сторону.", UITheme.Dim), theme.Small);
                return;
            }
            if (s.Kind.type.EndsWith("/splitter"))
            {
                GUI.Label(new Rect(b.x, y, 140, 22), "Прямо (юг): " + s.Straight, theme.Label);
                if (GUI.Button(new Rect(b.x + 150, y, 30, 24), "−", theme.Button)) Sim.SetSplitter(m, s.Straight - 1, 0);
                if (GUI.Button(new Rect(b.x + 184, y, 30, 24), "+", theme.Button)) Sim.SetSplitter(m, s.Straight + 1, 0);
                y += 30;
                GUI.Label(new Rect(b.x, y, 140, 22), "В сторону (восток): " + s.Side, theme.Label);
                if (GUI.Button(new Rect(b.x + 150, y, 30, 24), "−", theme.Button)) Sim.SetSplitter(m, 0, s.Side - 1);
                if (GUI.Button(new Rect(b.x + 184, y, 30, 24), "+", theme.Button)) Sim.SetSplitter(m, 0, s.Side + 1);
                return;
            }
            if (s.Kind.type.EndsWith("/acclimator"))
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), "Сейчас " + Mathf.RoundToInt(m.Chem.Temperature) + " K" + (s.Emptying ? UITheme.Colored("  · опустошается", UITheme.Amber) : ""), theme.Label);
                y += 26;
                GUI.Label(new Rect(b.x, y, 160, 22), "Цель: " + Mathf.RoundToInt(s.Target) + " K", theme.Label);
                if (GUI.Button(new Rect(b.x + 160, y, 44, 24), "−10", theme.Button)) Sim.SetAcclimator(m, s.Target - 10f, -1f, false);
                if (GUI.Button(new Rect(b.x + 208, y, 44, 24), "+10", theme.Button)) Sim.SetAcclimator(m, s.Target + 10f, -1f, false);
                y += 30;
                GUI.Label(new Rect(b.x, y, 160, 22), "Допуск: ±" + Mathf.RoundToInt(s.Allowed) + " K", theme.Label);
                if (GUI.Button(new Rect(b.x + 160, y, 44, 24), "−1", theme.Button)) Sim.SetAcclimator(m, -1f, Mathf.Max(0f, s.Allowed - 1f), false);
                if (GUI.Button(new Rect(b.x + 208, y, 44, 24), "+1", theme.Button)) Sim.SetAcclimator(m, -1f, s.Allowed + 1f, false);
                y += 30;
                if (GUI.Button(new Rect(b.x, y, 140, 26), s.Enabled ? "Выключить" : "Включить", theme.Button)) Sim.SetAcclimator(m, -1f, -1f, true);
                return;
            }
            if (!s.Kind.type.EndsWith("/synthesizer")) return;
            if (!Sim.Powered(m)) GUI.Label(new Rect(b.x, y - 6, b.width, 20), UITheme.Colored("Нет питания: синтезатор стоит.", UITheme.Amber), theme.Small);
            y += 16;
            GUI.Label(new Rect(b.x, y, 120, 22), "За цикл:", theme.Label);
            for (int a = 0; a <= 5; a++)
                if (GUI.Button(new Rect(b.x + 90 + a * 40, y, 34, 24), (s.Amount == a ? "> " : "") + a, theme.Button)) Sim.SetSynth(m, null, a);
            y += 32;
            int cols = Mathf.Max(1, Mathf.FloorToInt(b.width / 150f));
            for (int k = 0; k < StationSim.SynthReagents.Length; k++)
            {
                string id = StationSim.SynthReagents[k];
                ReagentDef d = Chem.Get(id);
                if (d == null) continue;
                Rect r = new Rect(b.x + (k % cols) * 150, y + (k / cols) * 28, 144, 24);
                if (r.yMax > b.yMax) break;
                if (GUI.Button(r, (s.Reagent == id ? "> " : "") + d.name, theme.Button)) Sim.SetSynth(m, id, -1);
            }
        }

        Vector2 cryoScroll;

        /// <summary>BM CryopodConsole: the frozen crew, and the retrieval packages to hand out.</summary>
        void DrawCryoConsole(Machine m, Rect b)
        {
            float half = (b.width - 12) / 2f;
            GUI.Label(new Rect(b.x, b.y, half, 22), "Ушли в криосон: " + Sim.FrozenCrewList.Count, theme.Label);
            Rect fv = new Rect(b.x, b.y + 26, half, b.height - 26);
            cryoScroll = GUI.BeginScrollView(fv, cryoScroll, new Rect(0, 0, half - 20, Sim.FrozenCrewList.Count * 24));
            for (int i = 0; i < Sim.FrozenCrewList.Count; i++)
                GUI.Label(new Rect(0, i * 24, half - 24, 22), Sim.FrozenCrewList[i].Name + UITheme.Colored(" — " + Sim.FrozenCrewList[i].Job, UITheme.Dim), theme.Small);
            GUI.EndScrollView();
            float x = b.x + half + 12, y = b.y;
            GUI.Label(new Rect(x, y, half, 22), "Хранилище вещей" + UITheme.Colored("   · главы и смотритель", UITheme.Dim), theme.Label);
            y += 26;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                GUI.Label(new Rect(x, y + 4, half - 130, 22), StationSim.ItemName(e), theme.Small);
                if (GUI.Button(new Rect(x + half - 124, y + 2, 116, 24), "Выдать", theme.Button)) { Toast(Sim.CryoRetrieve(Sim.Player, m, e)); break; }
                y += 30;
            }
            if (m.Contents.Count == 0) GUI.Label(new Rect(x, y, half, 22), UITheme.Colored("Пусто.", UITheme.Dim), theme.Small);
        }

        string pianoDraft;
        Machine pianoDraftFor;

        /// <summary>BM song editor: the song text (BPM: line first), repeats, play and stop.</summary>
        void DrawPiano(Machine m, Rect b)
        {
            StationSim.Song s = Sim.SongOf(m);
            if (pianoDraftFor != m) { pianoDraftFor = m; pianoDraft = s.Text.Length > 0 ? s.Text : "BPM: 120\nC,E,G,C4/2,G3/2,E,C"; }
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Темп " + StationSim.Bpm(s) + " BPM · повторов " + s.Repeat + (s.Playing ? UITheme.Colored("   · играет", UITheme.Green) : "") + (s.Loose ? UITheme.Colored("   · не прикручено", UITheme.Red) : ""), theme.Label);
            GUI.Label(new Rect(b.x, b.y + 22, b.width, 20), UITheme.Colored("Аккорды через «,», ноты аккорда через «-», «/2» — вдвое короче. Нота: A-G, b/#/n, октава 1-9.", UITheme.Dim), theme.Small);
            pianoDraft = GUI.TextArea(new Rect(b.x, b.y + 46, b.width, b.height - 86), pianoDraft ?? "", 20000, theme.Area);
            float y = b.y + b.height - 32;
            if (GUI.Button(new Rect(b.x, y, 140, 28), "Сохранить", theme.Button)) Toast(Sim.SetSong(m, pianoDraft) ?? "Песня записана.");
            if (GUI.Button(new Rect(b.x + 148, y, 40, 28), "−", theme.Button)) Sim.SetSongRepeat(m, s.Repeat - 1);
            if (GUI.Button(new Rect(b.x + 192, y, 40, 28), "+", theme.Button)) Sim.SetSongRepeat(m, s.Repeat + 1);
            if (!s.Playing && GUI.Button(new Rect(b.x + b.width - 140, y, 140, 28), "Играть", theme.Button)) { Sim.SetSong(m, pianoDraft); Toast(Sim.StartSong(Sim.Player, m) ?? ""); }
            if (s.Playing && GUI.Button(new Rect(b.x + b.width - 140, y, 140, 28), "Стоп", theme.Button)) Sim.StopSong(m);
        }

        static readonly string[] JaniCartSlots = { "bag", "mop", "broom", "spray", "replacer", "sign" };

        /// <summary>BM janitorialcart radial menu: the bucket, and a button for each tool in the cart.</summary>
        void DrawJaniCart(Machine m, Rect b)
        {
            ReagentHolder bk = Sim.CartBucket(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Ведро: " + bk.Total.ToString("0") + " / " + StationSim.JaniCartVolume.ToString("0") + " ед." + UITheme.Colored("   · швабру смачивают кликом по тележке, ломом ведро выливают", UITheme.Dim), theme.Label);
            float y = b.y + 30;
            foreach (string slot in JaniCartSlots)
            {
                ItemEntity e = Sim.CartItem(m, slot);
                string extra = slot == "sign" ? " (" + Sim.CartSigns(m) + "/" + StationSim.JaniCartSigns + ")" : "";
                GUI.Label(new Rect(b.x + 4, y + 4, b.width - 140, 22), StationSim.CartSlotName(slot) + extra + ": " + (e != null ? StationSim.ItemName(e) : UITheme.Colored("нет", UITheme.Dim)), theme.Small);
                if (e != null && GUI.Button(new Rect(b.x + b.width - 128, y + 2, 116, 24), "Взять", theme.Button)) Toast(Sim.TakeFromCart(Sim.Player, m, slot) ?? "");
                y += 30;
            }
        }

        /// <summary>BM NoticeBoard: the pinned notices, read or take down.</summary>
        void DrawNoticeBoard(Machine m, Rect b)
        {
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Объявлений: " + m.Contents.Count + " / " + StationSim.MaxNotices + UITheme.Colored("   · приколоть — кликните по доске бумагой или фото", UITheme.Dim), theme.Label);
            float y = b.y + 30;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                GUI.Label(new Rect(b.x + 4, y + 4, b.width - 260, 22), StationSim.ItemName(e), theme.Small);
                if (StationSim.IsPaper(e.Def) && GUI.Button(new Rect(b.x + b.width - 250, y + 2, 116, 24), "Читать", theme.Button)) OpenPaper(e);
                if (GUI.Button(new Rect(b.x + b.width - 128, y + 2, 116, 24), "Снять", theme.Button)) { Toast(Sim.TakeNotice(Sim.Player, m, e) ?? ""); break; }
                y += 30;
            }
        }

        Vector2 mirrorHairScroll, mirrorFacialScroll;

        /// <summary>BM mirror: hair styles, and facial hair for men.</summary>
        void DrawMirror(Machine m, Rect b)
        {
            CrewMember me = Sim.Player;
            if (me.Profile == null) return;
            bool beard = !me.Profile.female;
            float colW = beard ? (b.width - 12) / 2f : b.width;
            GUI.Label(new Rect(b.x, b.y, colW, 22), "Причёска (сейчас: " + me.Profile.hair + ")", theme.Label);
            List<HairDef> hair = Sim.HairStyles;
            Rect hv = new Rect(b.x, b.y + 26, colW, b.height - 26);
            mirrorHairScroll = GUI.BeginScrollView(hv, mirrorHairScroll, new Rect(0, 0, colW - 20, (hair.Count + 1) * 26));
            if (GUI.Button(new Rect(0, 0, colW - 24, 24), "Налысо", me.Profile.hair == "bald" ? theme.TabActive : theme.Tab)) Toast(Sim.MirrorHair(me, m, "bald") ?? "");
            for (int i = 0; i < hair.Count; i++)
                if (GUI.Button(new Rect(0, (i + 1) * 26, colW - 24, 24), hair[i].name, me.Profile.hair == hair[i].id ? theme.TabActive : theme.Tab)) Toast(Sim.MirrorHair(me, m, hair[i].id) ?? "");
            GUI.EndScrollView();
            if (!beard) return;
            List<AppearanceDef> fac = StationSim.FacialStyles;
            GUI.Label(new Rect(b.x + colW + 12, b.y, colW, 22), "Лицо", theme.Label);
            Rect fv = new Rect(b.x + colW + 12, b.y + 26, colW, b.height - 26);
            mirrorFacialScroll = GUI.BeginScrollView(fv, mirrorFacialScroll, new Rect(0, 0, colW - 20, (fac.Count + 1) * 26));
            if (GUI.Button(new Rect(0, 0, colW - 24, 24), "Побриться", string.IsNullOrEmpty(me.Profile.facial) ? theme.TabActive : theme.Tab)) Toast(Sim.MirrorFacial(me, m, "") ?? "");
            for (int i = 0; i < fac.Count; i++)
                if (GUI.Button(new Rect(0, (i + 1) * 26, colW - 24, 24), fac[i].name, me.Profile.facial == fac[i].id ? theme.TabActive : theme.Tab)) Toast(Sim.MirrorFacial(me, m, fac[i].id) ?? "");
            GUI.EndScrollView();
        }

        /// <summary>BM CivCargoHoldTerminal: the ID's bounty, the offers to pick, send the pad.</summary>
        void DrawCivBounty(Machine m, Rect b)
        {
            CrewMember who = Sim.CivCardHolder(m);
            if (who == null) { GUI.Label(new Rect(b.x, b.y, b.width, 22), UITheme.Colored("Вставьте ID-карту (кликните по терминалу с картой).", UITheme.Amber), theme.Label); return; }
            StationSim.Bounty cur = Sim.CivCurrent(who);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Карта: <b>" + who.Name + "</b> (" + who.JobName + ")   Счёт: " + who.Credits + " кр.", theme.Label);
            float y = b.y + 28;
            if (cur != null)
            {
                GUI.Label(new Rect(b.x, y, b.width, 22), "Задание: <b>" + cur.Def.name + "</b> " + cur.Shipped + "/" + cur.Def.count + UITheme.Colored("   награда " + cur.Reward + " кр. (ваша доля 15 % при продаже куба)", UITheme.Dim), theme.Small);
                GUI.Label(new Rect(b.x, y + 20, b.width, 40), UITheme.Colored("<i>" + cur.Def.desc + "</i>", UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(b.x, y + 64, 200, 28), "Отправить с телепада", theme.Button)) Toast(Sim.CivSend(m));
                return;
            }
            List<BountyDef> offers = Sim.CivOffers(who);
            if (offers.Count == 0) { if (GUI.Button(new Rect(b.x, y, 220, 28), "Получить задания", theme.Button)) Toast(Sim.CivNewOffers(m)); return; }
            for (int i = 0; i < offers.Count; i++)
            {
                GUI.Label(new Rect(b.x + 4, y + 4, b.width - 160, 22), offers[i].name + UITheme.Colored("  ×" + offers[i].count + "  " + offers[i].reward + " кр.", UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(b.x + b.width - 140, y + 2, 120, 24), "Принять", theme.Button)) { Toast(Sim.CivPick(m, i) ?? ""); break; }
                y += 30;
            }
        }

        /// <summary>BM turret control panel: lock (ID with AI upload access), on/off, stun/lethal for the area's turrets.</summary>
        void DrawTurretPanel(Machine m, Rect b)
        {
            bool locked = Sim.TurretPanelLocked(m) && !Sim.Player.IsSilicon;
            bool on = Sim.TurretPanelEnabled(m), lethal = Sim.TurretPanelLethal(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), (locked ? UITheme.Colored("Панель заблокирована — проведите ID с доступом к загрузке ИИ.", UITheme.Amber) : "Панель разблокирована.") +
                      "   Турели: " + (on ? (lethal ? UITheme.Colored("ПОРАЖЕНИЕ", UITheme.Red) : UITheme.Colored("оглушение", UITheme.Teal)) : UITheme.Colored("отключены", UITheme.Dim)), theme.Label);
            GUI.enabled = !locked;
            if (GUI.Button(new Rect(b.x, b.y + 30, 180, 28), on ? "Отключить" : "Включить", theme.Button)) Toast(Sim.TurretPanelSet(Sim.Player, m, !on, lethal));
            if (GUI.Button(new Rect(b.x + 188, b.y + 30, 220, 28), lethal ? "Режим: оглушение" : "Режим: на поражение", theme.Button)) Toast(Sim.TurretPanelSet(Sim.Player, m, on, !lethal));
            GUI.enabled = true;
        }

        /// <summary>BM washing machine: the door, the drum, the wash.</summary>
        void DrawWasher(Machine m, Rect b)
        {
            bool busy = Sim.Washing(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), (busy ? UITheme.Colored("Идёт стирка…", UITheme.Teal) : m.Opened ? "Люк открыт." : "Люк закрыт.") + "   В барабане: " + m.Contents.Count + " / " + StationSim.WasherCapacity +
                      UITheme.Colored("   · положить — кликните с вещью в руке (мелок или печать красят)", UITheme.Dim), theme.Label);
            GUI.enabled = !busy;
            if (GUI.Button(new Rect(b.x, b.y + 28, 160, 28), m.Opened ? "Закрыть люк" : "Открыть люк", theme.Button)) Toast(Sim.WasherDoor(Sim.Player, m));
            if (GUI.Button(new Rect(b.x + 168, b.y + 28, 160, 28), "Стирать", theme.Button)) Toast(Sim.WasherStart(Sim.Player, m));
            if (GUI.Button(new Rect(b.x + 336, b.y + 28, 160, 28), "Вынуть всё", theme.Button)) Toast(Sim.WasherUnload(Sim.Player, m));
            GUI.enabled = true;
            float y = b.y + 66;
            foreach (ItemEntity e in m.Contents) { GUI.Label(new Rect(b.x + 4, y, b.width, 20), StationSim.ItemName(e) + (e.Bloody ? UITheme.Colored("  (в крови)", UITheme.Red) : ""), theme.Small); y += 20; }
        }

        /// <summary>BM smartfridge: its contents by name, take one or five.</summary>
        void DrawFridge(Machine m, Rect b)
        {
            List<KeyValuePair<string, int>> list = Sim.FridgeList(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Внутри: " + m.Contents.Count + " / " + StationSim.FridgeCapacity(m) + UITheme.Colored("   · положить — кликните с вещью в руке (сумка — всё подходящее)", UITheme.Dim), theme.Label);
            Rect view = new Rect(b.x, b.y + 28, b.width, b.height - 28);
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, list.Count * 30));
            float y = 0;
            foreach (KeyValuePair<string, int> kv in list)
            {
                GUI.Label(new Rect(4, y + 4, view.width - 200, 22), kv.Key + UITheme.Colored("  ×" + kv.Value, UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(view.width - 190, y + 2, 76, 24), "Взять", theme.Button)) { Toast(Sim.FridgeVend(Sim.Player, m, kv.Key, 1) ?? ""); break; }
                if (kv.Value > 1 && GUI.Button(new Rect(view.width - 108, y + 2, 76, 24), "×5", theme.Button)) { Toast(Sim.FridgeVend(Sim.Player, m, kv.Key, 5) ?? ""); break; }
                y += 30;
            }
            GUI.EndScrollView();
        }

        string biogenCat = "Food";

        /// <summary>BM Biogenerator: biomass, the container, Activate, the designs by category (×1 / ×5).</summary>
        void DrawBiogen(Machine m, Rect b)
        {
            bool busy = Sim.BiogenProcessing(m);
            string beaker = m.Beaker != null ? m.Beaker.Def.name + " (" + Mathf.RoundToInt(m.Beaker.Units) + "/" + Mathf.RoundToInt(m.Beaker.Def.volume) + ")" : UITheme.Colored("нет ёмкости", UITheme.Amber);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Биомасса: <b>" + Mathf.FloorToInt(Sim.Biomass(m)) + "</b>   Урожая внутри: " + m.Contents.Count + "   Ёмкость: " + beaker + (busy ? UITheme.Colored("   перерабатывает…", UITheme.Teal) : ""), theme.Label);
            GUI.enabled = !busy;
            if (GUI.Button(new Rect(b.x, b.y + 26, 160, 26), "Переработать", theme.Button)) Toast(Sim.BiogenActivate(Sim.Player, m));
            if (m.Beaker != null && GUI.Button(new Rect(b.x + 168, b.y + 26, 160, 26), "Достать ёмкость", theme.Button)) Toast(Sim.EjectBeaker(Sim.Player, m));
            string[] cats = { "Food", "Botany Chemicals", "Organic Materials" };
            string[] names = { "Еда", "Химия для ботаники", "Органика" };
            for (int i = 0; i < cats.Length; i++)
                if (GUI.Toggle(new Rect(b.x + i * 170, b.y + 58, 164, 24), biogenCat == cats[i], names[i], theme.Button)) biogenCat = cats[i];
            List<BiogenDesign> list = new List<BiogenDesign>();
            foreach (BiogenDesign d in StationSim.BiogenData.designs) if (d.category == biogenCat) list.Add(d);
            Rect view = new Rect(b.x, b.y + 88, b.width, b.height - 88);
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, list.Count * 30));
            float y = 0;
            foreach (BiogenDesign d in list)
            {
                GUI.Label(new Rect(4, y + 4, view.width - 200, 22), d.name + UITheme.Colored("   " + Sim.BiogenCost(m, d) + " биомассы", UITheme.Dim), theme.Small);
                if (GUI.Button(new Rect(view.width - 190, y + 2, 76, 24), "×1", theme.Button)) Toast(Sim.BiogenCreate(Sim.Player, m, d, 1));
                if (GUI.Button(new Rect(view.width - 108, y + 2, 76, 24), "×5", theme.Button)) Toast(Sim.BiogenCreate(Sim.Player, m, d, 5));
                y += 30;
            }
            GUI.EndScrollView();
            GUI.enabled = true;
        }

        /// <summary>BM SatelliteControl: every satellite with its mode and switch, and the shield coverage.</summary>
        void DrawSatControl(Machine m, Rect b)
        {
            List<Machine> sats = Sim.MachinesOf("satellite");
            int cov = Sim.Coverage(sats);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Покрытие щита: <b>" + cov + " / " + StationSim.ShieldCoverageGoal + "</b>" +
                      (Sim.StationGoal.Length > 0 ? "   Директива: " + Sim.StationGoal + (Sim.StationGoalDone ? UITheme.Colored(" — выполнена", UITheme.Green) : "") : ""), theme.Label);
            if (sats.Count == 0) { GUI.Label(new Rect(b.x, b.y + 30, b.width, 22), UITheme.Colored("Спутников нет. Закажите их в карго (Shield Generator Satellite).", UITheme.Dim), theme.Small); return; }
            Rect view = new Rect(b.x, b.y + 28, b.width, b.height - 28);
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, sats.Count * 32));
            float y = 0;
            foreach (Machine s in sats)
            {
                GUI.Label(new Rect(4, y + 4, view.width - 160, 22), "#" + Sim.SatelliteNumber(s) + "  " + s.Name + "  M-SHIELD  " +
                          (s.Opened ? UITheme.Colored("PRIMARY", UITheme.Green) : UITheme.Colored("STANDBY", UITheme.Dim)) + "  сбито: " + Sim.SatelliteKills(s), theme.Small);
                if (GUI.Button(new Rect(view.width - 150, y + 2, 126, 26), s.Opened ? "Выключить" : "Включить", theme.Button)) Toast(Sim.SatControlToggle(Sim.Player, m, s));
                y += 32;
            }
            GUI.EndScrollView();
        }

        /// <summary>BM bounty console: CentCom's bounties, their progress, Claim.</summary>
        void DrawBountyConsole(Rect b)
        {
            List<StationSim.Bounty> list = Sim.Bounties;
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Задания ЦентКома. Счёт карго: <b>" + Sim.CargoBudget + " кр.</b> Отправляйте нужное шаттлом снабжения.", theme.Small);
            Rect view = new Rect(b.x, b.y + 26, b.width, b.height - 26);
            machineScroll = GUI.BeginScrollView(view, machineScroll, new Rect(0, 0, view.width - 20, list.Count * 52));
            float y = 0;
            foreach (StationSim.Bounty x in list)
            {
                string head = (x.HighPriority ? UITheme.Colored("[ВАЖНО] ", UITheme.Amber) : "") + "<b>" + x.Def.name + "</b>  " + x.Reward + " кр.  " +
                              (x.Claimed ? UITheme.Colored("получено", UITheme.Dim) : UITheme.Colored(x.Shipped + "/" + x.Def.count, x.Done ? UITheme.Green : UITheme.Dim));
                GUI.Label(new Rect(4, y, view.width - 130, 22), head, theme.Small);
                GUI.Label(new Rect(4, y + 20, view.width - 130, 30), UITheme.Colored("<i>" + x.Def.desc + "</i>", UITheme.Dim), theme.Small);
                if (x.Done && !x.Claimed && GUI.Button(new Rect(view.width - 120, y + 6, 96, 28), "Получить", theme.Button)) Toast(Sim.ClaimBounty(x));
                y += 52;
            }
            GUI.EndScrollView();
        }

        void DrawApcControl(Machine m, Rect b)
        {
            if (!Sim.CanUseApcControl(Sim.Player)) { GUI.Label(new Rect(b.x, b.y, b.width, 24), UITheme.Colored("Требуется ID старшего инженера.", UITheme.Amber), theme.Label); return; }
            List<Machine> apcs = Sim.MachinesOf("apc");
            string[] chn = { "Обор.", "Свет", "Среда" };
            string[] modes = { "выкл", "вкл", "авто" };
            machineScroll = GUI.BeginScrollView(b, machineScroll, new Rect(0, 0, b.width - 20, apcs.Count * 30));
            float y = 0;
            foreach (Machine apc in apcs)
            {
                StationArea a = Sim.Map.AreaAt(apc.X, apc.Y);
                float pct = apc.Capacity > 0f ? apc.Charge / apc.Capacity * 100f : 0f;
                string state = apc.Broken ? UITheme.Colored("сломан", UITheme.Red) : !apc.On ? UITheme.Colored("выкл", UITheme.Amber) : UITheme.Colored(Mathf.RoundToInt(pct) + "%", pct > 30 ? UITheme.Green : UITheme.Amber);
                GUI.Label(new Rect(4, y + 4, 240, 22), (a != null ? a.name : "?") + "  " + state, theme.Small);
                if (GUI.Button(new Rect(250, y + 2, 64, 24), apc.On ? "Рубильник" : "Включить", theme.Button)) Toast(Sim.ApcControlBreaker(Sim.Player, apc) ?? "Готово.");
                for (int ch = 0; ch < 3; ch++)
                {
                    int cur = apc.Channel[ch];
                    if (GUI.Button(new Rect(320 + ch * 110, y + 2, 106, 24), chn[ch] + ": " + modes[cur], theme.Button))
                        Toast(Sim.ApcControlChannel(Sim.Player, apc, ch, (cur + 1) % 3) ?? chn[ch] + " → " + modes[(cur + 1) % 3]);
                }
                y += 30;
            }
            GUI.EndScrollView();
        }

        static readonly Dictionary<string, string> SlotIcons = new Dictionary<string, string>
        {
            { "seven", "<color=#ff4a4a><b>7</b></color>" }, { "cherry", "<color=#ff5d8a>♥</color>" }, { "banana", "<color=#ffe14a>)</color>" },
            { "strawberry", "<color=#ff3b5c>♦</color>" }, { "grape", "<color=#b06cff>●</color>" }, { "diamond", "<color=#7fe9ff>◆</color>" },
            { "star", "<color=#ffd84a>★</color>" }, { "watermelon", "<color=#5cff7a>◐</color>" }, { "wild", "<color=#ff9cf5><b>W</b></color>" },
            { "scatter", "<color=#7ef0c6><b>S</b></color>" },
        };

        void DrawSlotMachine(Machine m, Rect b)
        {
            SlotState s = Sim.Slot(m);
            GUI.Label(new Rect(b.x, b.y, b.width, 22), "Джекпот: <b>" + s.Money + " кр.</b>   Игр: " + s.Plays + "   Джекпотов: " + s.Jackpots +
                      "   Бесплатных вращений: " + s.FreeSpins, theme.Label);
            float cw = 72, ch = 52, x0 = b.x + (b.width - cw * 5) * 0.5f, y0 = b.y + 32;
            int lines = StationSim.SlotActiveLines(s.Bet);
            for (int col = 0; col < 5; col++)
                for (int row = 0; row < 3; row++)
                {
                    Rect cell = new Rect(x0 + col * cw, y0 + row * ch, cw - 4, ch - 4);
                    theme.BoxLight(cell);
                    bool lit = s.SpinLeft <= 0f && s.WinningLine > 0 && new[] { 1, 0, 2, -1, -1 }[s.WinningLine - 1] == row;
                    string sym;
                    SlotIcons.TryGetValue(s.Reels[col, row] ?? "", out sym);
                    GUI.Label(cell, "<size=30>" + (lit ? "<b>" + sym + "</b>" : sym) + "</size>", theme.Center);
                }
            float y = y0 + ch * 3 + 8;
            GUI.Label(new Rect(b.x, y, b.width, 22), s.SpinLeft > 0f ? UITheme.Colored("Барабаны крутятся…", UITheme.NeonCyan) :
                      (s.ResultType == "lose" ? s.Result : UITheme.Colored(s.Result, UITheme.Green)) + (s.NearMiss.Length > 0 ? UITheme.Colored("   " + s.NearMiss, UITheme.Amber) : ""), theme.Label);
            y += 30;
            GUI.Label(new Rect(b.x, y + 4, 300, 22), "Баланс в автомате: <b>" + s.Balance + " кр.</b>   На счету: " + Sim.Player.Credits, theme.Label);
            GUI.Label(new Rect(b.x + 330, y + 4, 200, 22), "Ставка: <b>" + s.Bet + "</b> (линий: " + lines + ")", theme.Label);
            int[] bets = { 5, 10, 25, 50, 100 };
            for (int i = 0; i < bets.Length; i++)
                if (GUI.Button(new Rect(b.x + 530 + i * 44, y, 40, 26), bets[i].ToString(), theme.Button)) Sim.SlotSetBet(m, bets[i]);
            y += 34;
            if (GUI.Button(new Rect(b.x, y, 110, 30), "+20 кр.", theme.Button)) Toast(Sim.SlotInsert(Sim.Player, m, 20) ?? "Внесено 20 кр.");
            if (GUI.Button(new Rect(b.x + 116, y, 110, 30), "+100 кр.", theme.Button)) Toast(Sim.SlotInsert(Sim.Player, m, 100) ?? "Внесено 100 кр.");
            if (GUI.Button(new Rect(b.x + 232, y, 130, 30), "Забрать", theme.Button)) Toast("Выдано " + Sim.SlotCashOut(Sim.Player, m) + " кр.");
            GUI.enabled = s.SpinLeft <= 0f;
            if (GUI.Button(new Rect(b.xMax - 200, y, 200, 30), "<b>ДЁРНУТЬ РЫЧАГ</b>", theme.Button)) { string e = Sim.SlotSpin(Sim.Player, m); if (e != null) Toast(e); }
            GUI.enabled = true;
            y += 40;
            for (int i = s.History.Count - 1; i >= 0 && y < b.yMax - 18; i--, y += 18)
                GUI.Label(new Rect(b.x, y, b.width, 18), UITheme.Colored(s.History[i], UITheme.Dim), theme.Small);
        }
    }
}
