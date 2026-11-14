using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>What a tape holds (BM /obj/item/tape: storedinfo, timestamp, used_capacity).</summary>
    public class TapeState
    {
        public readonly List<string> Lines = new List<string>();
        public readonly List<float> Stamps = new List<float>();
        public float Used;              // seconds of tape used
    }

    /// <summary>
    /// The tape recorder of BM (items/devices/taperecorder.dm): a tape of 10 minutes (max_capacity 10 MINUTES); recording
    /// takes a second of tape a second and writes down every line spoken within hearing as "[mm:ss] Name: words";
    /// playback says the lines again with the pauses between them, skipping silences over 14 s ("Skipping N seconds of
    /// silence"); a transcript prints on paper (30 s between prints); the tape comes out and goes in. Z: record / stop,
    /// Alt+click: play, eject in the menu. e.Mode: 0 stopped, 1 recording, 2 playing.
    /// </summary>
    public partial class StationSim
    {
        public const float TapeCapacity = 600f, RecorderHearing = 7f, RecorderSilenceSkip = 14f, RecorderPrintCooldown = 30f;

        public static bool IsRecorder(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/taperecorder"); }
        public static bool IsTape(ItemDef d) { return d != null && (d.type == "/obj/item/tape" || d.type.StartsWith("/obj/item/tape/")); }

        readonly List<ItemEntity> recorders = new List<ItemEntity>();

        /// <summary>The tape inside (starting_tape_type: a recorder starts with one, /empty ones without).</summary>
        public ItemEntity TapeIn(ItemEntity rec)
        {
            if (rec.ImplantSlot == null)
            {
                rec.ImplantSlot = "#";
                if (!rec.Def.type.EndsWith("/empty"))
                {
                    ItemEntity t = SpawnItem("/obj/item/tape", rec.Pos);
                    if (t != null) { RemoveFromCell(t); Items.Remove(t); rec.Cassette = t; }
                }
            }
            return rec.Cassette;
        }

        static TapeState TapeOf(ItemEntity tape) { if (tape.TapeData == null) tape.TapeData = new TapeState(); return tape.TapeData; }

        static string Stamp(float s) { int t = Mathf.FloorToInt(s + 0.01f);   /* 30 ticks of 0.1 s are 2.9999 s */ return string.Format("{0:00}:{1:00}", t / 60, t % 60); }

        public string RecorderRecord(CrewMember c, ItemEntity rec)
        {
            ItemEntity tape = TapeIn(rec);
            if (tape == null) return "В диктофоне нет кассеты!";
            if (rec.Mode == 1) return RecorderStop(c, rec);
            if (rec.Mode == 2) return "Сначала остановите воспроизведение.";
            TapeState s = TapeOf(tape);
            if (s.Used >= TapeCapacity) return "Кассета заполнена!";
            rec.Mode = 1;
            if (!recorders.Contains(rec)) recorders.Add(rec);
            return "Запись пошла.";
        }

        public string RecorderStop(CrewMember c, ItemEntity rec)
        {
            int was = rec.Mode;
            rec.Mode = 0;
            return was == 1 ? "Запись остановлена." : was == 2 ? "Воспроизведение остановлено." : null;
        }

        public string RecorderPlay(CrewMember c, ItemEntity rec)
        {
            ItemEntity tape = TapeIn(rec);
            if (tape == null) return "В диктофоне нет кассеты!";
            if (rec.Mode == 1) return "Сначала остановите запись.";
            if (rec.Mode == 2) return RecorderStop(c, rec);
            TapeState s = TapeOf(tape);
            if (s.Lines.Count == 0) return "На кассете ничего нет.";
            rec.Mode = 2;
            rec.Rounds = 0;            // the line to play next
            rec.ReadyAt = Elapsed;     // when
            if (!recorders.Contains(rec)) recorders.Add(rec);
            return "Воспроизведение…";
        }

        /// <summary>eject(): the tape into the hand (or onto the floor).</summary>
        public string RecorderEject(CrewMember c, ItemEntity rec)
        {
            ItemEntity tape = TapeIn(rec);
            if (tape == null) return "Кассеты нет.";
            rec.Mode = 0;
            rec.Cassette = null;
            tape.Pos = ItemWorldPos(rec);
            Items.Add(tape);
            ItemEntity other = c.OtherHand;
            if (other == null) { tape.Holder = c; c.Hands[1 - c.ActiveHand] = tape; }
            else { AddToCell(tape); if (ItemsChanged != null) ItemsChanged(Cell(tape.Pos)); }
            return "Вы достаёте кассету.";
        }

        public string RecorderInsert(CrewMember c, ItemEntity rec, ItemEntity tape)
        {
            if (TapeIn(rec) != null) return "Кассета уже внутри.";
            Unhold(c, tape);
            Items.Remove(tape);
            rec.Cassette = tape;
            return "Вы вставляете кассету.";
        }

        /// <summary>print_transcript(): the lines on a sheet of paper, then 30 s before the next.</summary>
        public string RecorderPrint(CrewMember c, ItemEntity rec)
        {
            ItemEntity tape = TapeIn(rec);
            if (tape == null || TapeOf(tape).Lines.Count == 0) return "Нечего распечатывать.";
            if (rec.Mode != 0) return "Сначала остановите диктофон.";
            if (Elapsed < rec.AsmRest) return "Принтер ещё не готов.";
            ItemEntity paper = SpawnItem("/obj/item/paper", c.Position);
            if (paper == null) return null;
            paper.Text = "<b>Расшифровка записи:</b>\n" + string.Join("\n", TapeOf(tape).Lines.ToArray());
            paper.Label = "расшифровка";
            rec.AsmRest = Elapsed + RecorderPrintCooldown;
            return "Диктофон печатает расшифровку.";
        }

        /// <summary>Hear(): a recording recorder in earshot writes the line down.</summary>
        void RecordSpeech(CrewMember c, string text)
        {
            foreach (ItemEntity rec in recorders)
            {
                if (rec.Mode != 1 || rec.Cassette == null || !Items.Contains(rec)) continue;
                if ((ItemWorldPos(rec) - c.Position).magnitude > RecorderHearing) continue;
                TapeState s = TapeOf(rec.Cassette);
                s.Lines.Add("[" + Stamp(s.Used) + "] " + VisibleName(c) + ": " + text);
                s.Stamps.Add(s.Used);
            }
        }

        void TickRecorders(float dt)
        {
            for (int n = recorders.Count - 1; n >= 0; n--)
            {
                ItemEntity rec = recorders[n];
                if (!Items.Contains(rec) || rec.Mode == 0 || rec.Cassette == null) { recorders.RemoveAt(n); continue; }
                TapeState s = TapeOf(rec.Cassette);
                if (rec.Mode == 1)
                {
                    s.Used += dt;
                    if (s.Used >= TapeCapacity) { s.Used = TapeCapacity; rec.Mode = 0; Notice("Диктофон: кассета закончилась."); }
                    continue;
                }
                if (Elapsed < rec.ReadyAt) continue;
                int i = rec.Rounds;
                if (i >= s.Lines.Count) { rec.Mode = 0; continue; }
                RecorderSay(rec, s.Lines[i]);
                float gap = i + 1 < s.Stamps.Count ? s.Stamps[i + 1] - s.Stamps[i] : 1f;
                if (gap > RecorderSilenceSkip) { RecorderSay(rec, "Пропуск " + Mathf.RoundToInt(gap) + " с тишины."); gap = 1f; }
                rec.ReadyAt = Elapsed + Mathf.Max(1f, gap);
                rec.Rounds = i + 1;
            }
        }

        void RecorderSay(ItemEntity rec, string line)
        {
            Vector2 at = ItemWorldPos(rec);
            Radio.Post(new ChatMessage { Time = TimeText, Speaker = rec.Def.name, Text = line, Color = RadioSystem.LocalColor, Local = true, Verb = "говорит",
                                         HasOrigin = true, Origin = at, HearingRange = 9f });
        }
    }
}
