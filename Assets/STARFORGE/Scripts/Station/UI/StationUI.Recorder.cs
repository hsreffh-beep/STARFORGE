using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The tape recorder's buttons (BM radial menu: Record, Play, Stop, Print Transcript, Eject).</summary>
    public partial class StationUI
    {
        ItemEntity openRecorder;
        readonly Dictionary<ChatMessage, bool> radioHeard = new Dictionary<ChatMessage, bool>();

        /// <summary>Decided once, when the message arrives: walking up to an intercom later does not replay old traffic.</summary>
        bool RadioHeard(StationSim sim, ChatMessage m)
        {
            bool heard;
            if (radioHeard.TryGetValue(m, out heard)) return heard;
            if (radioHeard.Count > 2000) radioHeard.Clear();
            heard = sim.HearsRadio(sim.Player, m.Channel);
            radioHeard[m] = heard;
            return heard;
        }

        public void OpenRecorder(ItemEntity e) { openRecorder = e; }

        void DrawRecorder(StationSim sim)
        {
            ItemEntity e = openRecorder;
            if (e == null) return;
            CrewMember me = sim.Player;
            if (me == null || e.Holder != me) { openRecorder = null; return; }
            Rect r = new Rect((W - 460) * 0.5f, 140, 460, 150);
            r = Movable("recorder0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, e.Def.name, UITheme.NeonCyan);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { openRecorder = null; return; }
            ItemEntity tape = sim.TapeIn(e);
            string state = tape == null ? "нет кассеты" : e.Mode == 1 ? UITheme.Colored("● ЗАПИСЬ", UITheme.Red) : e.Mode == 2 ? UITheme.Colored("▶ воспроизведение", UITheme.Green) : "стоп";
            string used = tape != null && tape.TapeData != null ? Mathf.FloorToInt(tape.TapeData.Used / 60f) + ":" + (Mathf.FloorToInt(tape.TapeData.Used) % 60).ToString("00") + " / 10:00, строк " + tape.TapeData.Lines.Count : "0:00 / 10:00";
            GUI.Label(new Rect(r.x + 16, r.y + 48, r.width - 32, 22), state + "   " + used, theme.Label);
            float x = r.x + 16, y = r.y + 82;
            if (GUI.Button(new Rect(x, y, 80, 32), "Запись", theme.Button)) Toast(sim.RecorderRecord(me, e) ?? "");
            if (GUI.Button(new Rect(x + 86, y, 80, 32), "Играть", theme.Button)) Toast(sim.RecorderPlay(me, e) ?? "");
            if (GUI.Button(new Rect(x + 172, y, 70, 32), "Стоп", theme.Button)) Toast(sim.RecorderStop(me, e) ?? "");
            if (GUI.Button(new Rect(x + 248, y, 90, 32), "Печать", theme.Button)) Toast(sim.RecorderPrint(me, e) ?? "");
            if (GUI.Button(new Rect(x + 344, y, 84, 32), "Извлечь", theme.Button)) Toast(sim.RecorderEject(me, e));
        }
    }
}
