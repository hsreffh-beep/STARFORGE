using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One alarm a monitoring console lists (BM /datum/alarm_listener: atmos, fire, power).</summary>
    public struct StationAlarm
    {
        public string Kind;     // "atmos", "fire", "power"
        public int Area;
        public string AreaName;
    }

    /// <summary>A slot machine's state (BM code/game/machinery/slotmachine.dm).</summary>
    public class SlotState
    {
        public readonly string[,] Reels = new string[5, 3];   // [column, row]; row 1 is the middle line
        public int Money = 3000, Plays, Jackpots, Balance, Bet = 5, FreeSpins, WinStreak, LossStreak, WinningLine, BonusMult = 1;
        public float SpinLeft;                                 // seconds until the reels stop (SPIN_TIME 5 s)
        public string Result = "", ResultType = "", NearMiss = "";
        public readonly List<string> History = new List<string>();
        public CrewMember Player;
    }

    /// <summary>
    /// Computers of BM that only show or act on station state: the station and atmospheric alert consoles
    /// (station_alert.dm / atmos_alert.dm), the operating computer next to an operating table (Operating.dm), the APC
    /// control console of the chief engineer (apc_control.dm) and the slot machine (slotmachine.dm, its BM payout rules).
    /// </summary>
    public partial class StationSim
    {
        public const int AccessCE = 56, AccessEngine = 10;
        public const int SlotSpinMin = 5, SlotSpinMax = 100, SlotSmallPrize = 50, SlotBigPrize = 150, SlotScatterBase = 5;
        public const float SlotSpinTime = 5f;
        static readonly string[] SlotSymbols = { "seven", "cherry", "cherry", "cherry", "banana", "banana", "banana", "strawberry", "strawberry", "strawberry",
                                                 "grape", "grape", "grape", "diamond", "diamond", "diamond", "star", "star", "star", "watermelon", "watermelon", "watermelon", "wild", "scatter" };
        static readonly int[][] Paylines = { new[] { 1, 1, 1, 1, 1 }, new[] { 0, 0, 0, 0, 0 }, new[] { 2, 2, 2, 2, 2 }, new[] { 0, 1, 2, 1, 0 }, new[] { 2, 1, 0, 1, 2 } };
        readonly Dictionary<int, SlotState> slots = new Dictionary<int, SlotState>();

        // ------------------------------------------------------------ alert consoles

        /// <summary>The alarms a console of this class sees: atmos (an air alarm in danger), fire (an area on alert) and
        /// power (an area whose APC has run dry). The atmos alert console lists only atmos alarms.</summary>
        public List<StationAlarm> ActiveAlarms(bool atmosOnly)
        {
            List<StationAlarm> list = new List<StationAlarm>();
            HashSet<int> seen = new HashSet<int>();
            foreach (Machine a in machinesByClass("air_alarm"))
                if (a.Danger >= 2 && !a.Broken && seen.Add(a.Area)) list.Add(Alarm("atmos", a.Area));
            if (atmosOnly) return list;
            if (AreaFire != null)
                for (int i = 0; i < AreaFire.Length; i++) if (AreaFire[i]) list.Add(Alarm("fire", i));
            foreach (Machine apc in machinesByClass("apc"))
                if (!apc.Broken && apc.Capacity > 0f && apc.Charge <= 0f && apc.Area >= 0) list.Add(Alarm("power", apc.Area));
            return list;
        }

        StationAlarm Alarm(string kind, int area)
        {
            StationArea a = area >= 0 && area < Map.File.areas.Length ? Map.File.areas[area] : null;
            return new StationAlarm { Kind = kind, Area = area, AreaName = a != null ? a.name : "?" };
        }

        // ------------------------------------------------------------ operating computer

        /// <summary>Operating.dm find_table(): the operating table on one of the four tiles next to the computer.</summary>
        public Int2? OperatingTableOf(Machine m)
        {
            foreach (Int2 t in OperatingTables)
                if (Mathf.Abs(t.x - m.X) + Mathf.Abs(t.y - m.Y) == 1 || (Mathf.Abs(t.x - m.X) == 1 && Mathf.Abs(t.y - m.Y) == 1)) return t;
            return null;
        }

        /// <summary>table.check_patient(): whoever lies on the table.</summary>
        public CrewMember PatientOn(Int2 table)
        {
            foreach (CrewMember c in Crew)
                if (c.Cell.x == table.x && c.Cell.y == table.y && c.Lying) return c;
            return null;
        }

        // ------------------------------------------------------------ APC control console

        public bool CanUseApcControl(CrewMember c) { return GodMode || c.Access.Has(AccessCE); }

        /// <summary>apc_control "toggle-minor": a channel of a remote APC, 0 off, 1 on, 2 auto.</summary>
        public string ApcControlChannel(CrewMember c, Machine apc, int channel, int mode)
        {
            if (!CanUseApcControl(c)) return "Доступ запрещён: нужен доступ старшего инженера.";
            if (apc == null || apc.Cls != "apc" || apc.Broken) return "APC не отвечает.";
            if (channel < 0 || channel > 2) return null;
            apc.Channel[channel] = Mathf.Clamp(mode, 0, 2);
            return null;
        }

        /// <summary>apc_control "breaker": the main breaker of a remote APC.</summary>
        public string ApcControlBreaker(CrewMember c, Machine apc)
        {
            if (!CanUseApcControl(c)) return "Доступ запрещён: нужен доступ старшего инженера.";
            if (apc == null || apc.Cls != "apc" || apc.Broken) return "APC не отвечает.";
            apc.On = !apc.On;
            return null;
        }

        // ------------------------------------------------------------ slot machine

        public SlotState Slot(Machine m)
        {
            SlotState s;
            if (!slots.TryGetValue(m.Id, out s))
            {
                s = new SlotState();
                System.Random r = new System.Random(m.Id * 7919 + 17);   // per machine, so it does not shift the station's dice
                s.Jackpots = r.Next(1, 5);                           // "false hope"
                s.Plays = r.Next(75, 201);
                for (int col = 0; col < 5; col++) for (int row = 0; row < 3; row++) s.Reels[col, row] = SlotSymbols[r.Next(SlotSymbols.Length)];
                slots[m.Id] = s;
            }
            return s;
        }

        /// <summary>Holochips in: credits from the player's account into the machine's balance.</summary>
        public string SlotInsert(CrewMember c, Machine m, int amount)
        {
            if (amount <= 0) return null;
            if (c.Credits < amount) return "Недостаточно кредитов.";
            SlotState s = Slot(m);
            c.Credits -= amount;
            s.Balance += amount;
            Sfx("coin", m.Center);
            return null;
        }

        /// <summary>give_payout(): the balance comes back out as a holochip, straight to the account.</summary>
        public int SlotCashOut(CrewMember c, Machine m)
        {
            SlotState s = Slot(m);
            int n = s.Balance;
            s.Balance = 0;
            c.Credits += n;
            return n;
        }

        public void SlotSetBet(Machine m, int bet)
        {
            SlotState s = Slot(m);
            if (s.SpinLeft <= 0f) s.Bet = Mathf.Clamp(bet, SlotSpinMin, SlotSpinMax);
        }

        /// <summary>slot_machine/spin(): pays the bet (or a free spin) and starts the reels.</summary>
        public string SlotSpin(CrewMember c, Machine m)
        {
            SlotState s = Slot(m);
            if (!Powered(m)) return "Автомат без питания.";
            if (s.SpinLeft > 0f) return "Подождите, барабаны ещё крутятся.";
            if (s.Balance < s.Bet && s.FreeSpins <= 0) return "Недостаточно кредитов: нужно хотя бы " + s.Bet + ".";
            if (s.FreeSpins > 0) s.FreeSpins--;
            else { s.Balance -= s.Bet; s.Money += s.Bet; }
            s.Plays++;
            s.SpinLeft = SlotSpinTime;
            s.Player = c;
            s.Result = ""; s.ResultType = ""; s.NearMiss = ""; s.BonusMult = 1; s.WinningLine = 0;
            Sfx("slot_wheel", m.Center);
            return null;
        }

        void TickSlots(float dt)
        {
            foreach (KeyValuePair<int, SlotState> kv in slots)
            {
                SlotState s = kv.Value;
                if (s.SpinLeft <= 0f) continue;
                s.SpinLeft -= dt;
                RollReels(s);
                if (s.SpinLeft <= 0f)
                {
                    s.SpinLeft = 0f;
                    Machine m = MachineById(kv.Key);
                    SlotPrizes(s, m);
                }
            }
        }

        void RollReels(SlotState s)
        {
            for (int col = 0; col < 5; col++)
            {
                s.Reels[col, 2] = s.Reels[col, 1];
                s.Reels[col, 1] = s.Reels[col, 0];
                s.Reels[col, 0] = SlotSymbols[rng.Next(SlotSymbols.Length)];
            }
        }

        public static int SlotActiveLines(int bet) { return bet >= 25 ? 3 : bet >= 10 ? 2 : 1; }

        /// <summary>get_lines(): the longest run from the leftmost reel on an active payline (wild counts, scatter breaks).</summary>
        public static int SlotBestLine(SlotState s, out int line)
        {
            int best = 0; line = 0;
            for (int li = 0; li < SlotActiveLines(s.Bet); li++)
            {
                string target = null;
                int run = 0;
                for (int col = 0; col < 5; col++)
                {
                    string sym = s.Reels[col, Paylines[li][col]];
                    if (sym == "scatter") break;
                    if (sym == "wild") { run++; continue; }
                    if (target == null) { target = sym; run++; }
                    else if (sym == target) run++;
                    else break;
                }
                if (run >= 3 && run > best) { best = run; line = li + 1; }
            }
            return best;
        }

        /// <summary>check_pairs(): the most of one symbol (plus wilds) on the middle row.</summary>
        public static int SlotPairs(SlotState s)
        {
            Dictionary<string, int> counts = new Dictionary<string, int>();
            int wild = 0;
            for (int col = 0; col < 5; col++)
            {
                string sym = s.Reels[col, 1];
                if (sym == "wild") { wild++; continue; }
                if (sym == "scatter") continue;
                int n; counts.TryGetValue(sym, out n); counts[sym] = n + 1;
            }
            int best = counts.Count == 0 ? wild : 0;
            foreach (int n in counts.Values) best = Mathf.Max(best, n + wild);
            return best;
        }

        /// <summary>count_scatters(): reels with a scatter anywhere in view.</summary>
        public static int SlotScatters(SlotState s)
        {
            int n = 0;
            for (int col = 0; col < 5; col++) for (int row = 0; row < 3; row++) if (s.Reels[col, row] == "scatter") { n++; break; }
            return n;
        }

        /// <summary>give_prizes(): BM's payouts, bonus, free spins, scatter and near-miss rules.</summary>
        public void SlotPrizes(SlotState s, Machine m)
        {
            int line;
            int len = SlotBestLine(s, out line);
            s.WinningLine = line;
            float betMult = s.Bet / (float)SlotSpinMin;
            int won = 0;
            int chance = s.LossStreak >= 5 ? Mathf.Min(1 + (s.LossStreak - 4) * 2, 15) : 1;
            bool bonus = false;
            if (SlotPairs(s) >= 2 && len < 3 && rng.Next(100) < chance) { s.BonusMult = new[] { 2, 2, 2, 3, 3, 5 }[rng.Next(6)]; bonus = true; }
            bool jackpot = true;
            for (int col = 0; col < 5; col++) if (s.Reels[col, 1] != "seven" && s.Reels[col, 1] != "wild") { jackpot = false; break; }
            if (jackpot)
            {
                won = s.Money;
                s.Jackpots++;
                s.Balance += s.Money;
                s.Money = 0;
                s.Result = "МЕГА ДЖЕКПОТ! 7-7-7-7-7! +" + won + " кр.!";
                s.ResultType = "jackpot";
                s.WinStreak++; s.LossStreak = 0; s.WinningLine = 1;
                if (m != null) Announce("Поздравляем " + (s.Player != null ? s.Player.Name : "игрока") + " с джекпотом на игровом автомате!");
            }
            else if (len >= 4)
            {
                won = Mathf.RoundToInt((len == 5 ? SlotBigPrize : SlotSmallPrize) * betMult * s.BonusMult);
                s.Result = (len == 5 ? "КРУПНЫЙ ВЫИГРЫШ! +" : "Выигрыш! +") + won + " кр." + (bonus ? " (x" + s.BonusMult + " БОНУС!)" : "");
                s.ResultType = "win";
                s.WinStreak++; s.LossStreak = 0;
                SlotGive(s, won);
            }
            else if (len == 3)
            {
                int free = rng.Next(1, 4) * (bonus ? s.BonusMult : 1);
                s.FreeSpins += free;
                s.Result = "Бесплатные вращения: " + free + (bonus ? " (x" + s.BonusMult + " БОНУС!)" : "");
                s.ResultType = "small";
                s.WinStreak++; s.LossStreak = 0;
            }
            else if (bonus)
            {
                won = s.Bet * s.BonusMult;
                s.Result = "БОНУС x" + s.BonusMult + "! +" + won + " кр.";
                s.ResultType = "bonus";
                s.WinStreak++; s.LossStreak = 0;
                SlotGive(s, won);
            }
            else
            {
                s.ResultType = "lose";
                s.WinStreak = 0; s.LossStreak++;
                s.Result = s.LossStreak >= 5 ? "Горячий автомат! " + s.LossStreak + " проигрышей подряд — шанс бонуса растёт!" : "Не повезло… Попробуйте ещё!";
            }
            int scatters = SlotScatters(s);
            if (scatters >= 3)
            {
                int sw = Mathf.RoundToInt(SlotScatterBase * betMult * scatters);
                won += sw;
                if (s.ResultType == "lose") { s.Result = "СКАТТЕР x" + scatters + "! +" + sw + " кр."; s.ResultType = "win"; s.WinStreak++; }
                else s.Result += " +" + sw + " (скаттер)";
                SlotGive(s, sw);
            }
            if (s.ResultType == "lose")
            {
                int sevens = 0;
                for (int col = 0; col < 5; col++) if (s.Reels[col, 1] == "seven" || s.Reels[col, 1] == "wild") sevens++;
                if (sevens >= 3) s.NearMiss = "Почти! " + sevens + "/5 семёрок!";
            }
            s.History.Add(s.ResultType + ": ставка " + s.Bet + ", выигрыш " + won);
            if (s.History.Count > 5) s.History.RemoveAt(0);
            if (m != null && s.ResultType != "lose") Sfx(s.ResultType == "jackpot" ? "slot_jackpot" : "slot_money", m.Center);
            if (s.FreeSpins > 0 && m != null && s.Player != null) SlotSpin(s.Player, m);
        }

        static void SlotGive(SlotState s, int amount)
        {
            s.Money = Mathf.Max(0, s.Money - amount);
            s.Balance += amount;
        }

        // ------------------------------------------------------------ vault bank machine (bank_machine.dm)

        public const int BankSiphonStep = 200;
        public const float BankProcess = 2f, BankWarningGap = 40f;
        public class BankState { public bool Siphoning; public int Credits; public float Tick, NextWarning; public CrewMember Thief; }
        readonly Dictionary<int, BankState> banks = new Dictionary<int, BankState>();

        public BankState Bank(Machine m)
        {
            BankState s;
            if (!banks.TryGetValue(m.Id, out s)) { s = new BankState(); banks[m.Id] = s; }
            return s;
        }

        /// <summary>"siphon": station credits start flowing out of the cargo budget, 200 every machine tick (2 s).</summary>
        public string BankSiphon(CrewMember c, Machine m)
        {
            if (!Powered(m)) return "Нет питания.";
            BankState s = Bank(m);
            s.Siphoning = true; s.Thief = c;
            return "Выкачка кредитов станции началась!";
        }

        /// <summary>"halt" / end_syphon(): the loot comes out as a holochip — into the account of whoever stops it.</summary>
        public int BankHalt(CrewMember c, Machine m)
        {
            BankState s = Bank(m);
            int n = s.Credits;
            s.Siphoning = false; s.Credits = 0;
            if (c != null) c.Credits += n;
            return n;
        }

        void TickBanks(float dt)
        {
            foreach (KeyValuePair<int, BankState> kv in banks)
            {
                BankState s = kv.Value;
                if (!s.Siphoning) continue;
                s.Tick -= dt;
                if (s.Tick > 0f) continue;
                s.Tick += BankProcess;
                Machine m = MachineById(kv.Key);
                if (m == null || !Powered(m)) { Notice("Банковская машина: недостаточно питания, выкачка остановлена."); BankHalt(s.Thief, m); continue; }
                if (CargoBudget < BankSiphonStep) { Notice("Банковская машина: бюджет карго исчерпан, выкачка остановлена."); BankHalt(s.Thief, m); continue; }
                CargoBudget -= BankSiphonStep;
                s.Credits += BankSiphonStep;
                if (Elapsed >= s.NextWarning && rng.Next(100) < 15)
                {
                    StationArea a = Map.AreaAt(m.X, m.Y);
                    Radio.Post(new ChatMessage { Time = TimeText, Channel = "Общий", Color = RadioSystem.GeneralColor, Speaker = m.Name,
                                                 Text = "Несанкционированное снятие кредитов в " + (a != null ? a.name : "хранилище") + "!!", System = true });
                    s.NextWarning = Elapsed + BankWarningGap;
                }
            }
        }

        Machine MachineById(int id)
        {
            foreach (Machine m in Machines) if (m.Id == id) return m;
            return null;
        }
    }
}
