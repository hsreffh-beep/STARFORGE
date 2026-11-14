using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Teleporter control console, power station and hub windows (BM tgui Teleporter).</summary>
    public partial class StationUI
    {
        void DrawTeleporter(Machine m, Rect b)
        {
            TeleporterRig r = Sim.TeleporterOf(m);
            if (r == null || r.Console == null) { GUI.Label(new Rect(b.x, b.y, b.width, 24), UITheme.Colored("Ошибка: хаб или станция телепорта не найдены рядом.", UITheme.Amber), theme.Label); return; }
            float y = b.y;
            string status = r.Calibrating > 0f ? UITheme.Colored("калибровка " + Mathf.CeilToInt(r.Calibrating) + " с", UITheme.NeonCyan)
                          : Sim.HubReady(r) ? UITheme.Colored("ГОТОВ — войдите в хаб", UITheme.Green) : UITheme.Colored("не активен", UITheme.Dim);
            GUI.Label(new Rect(b.x, y, b.width, 22), "Цель: <b>" + (r.Target != null ? Sim.BeaconPlace(r.Target) : "нет") + "</b>   Хаб: " + status +
                      "   Калибровка: " + (r.Calibrated || r.Accuracy >= 3 ? UITheme.Colored("да", UITheme.Green) : UITheme.Colored("нет (сбой " + (30 - r.Accuracy * 10) + "%)", UITheme.Amber)), theme.Label);
            y += 30;
            if (GUI.Button(new Rect(b.x, y, 200, 30), r.Engaged ? "Выключить станцию" : "Включить станцию", theme.Button)) Toast(Sim.TeleporterToggle(r) ?? "");
            if (m == r.Console && GUI.Button(new Rect(b.x + 206, y, 200, 30), "Калибровать", theme.Button)) Toast(Sim.TeleporterCalibrate(r));
            y += 40;
            if (m != r.Console) return;
            GUI.Label(new Rect(b.x, y, b.width, 22), "<b>Маяки слежения</b>", theme.Label); y += 26;
            List<ItemEntity> beacons = Sim.TeleportBeacons();
            if (beacons.Count == 0) GUI.Label(new Rect(b.x, y, b.width, 22), UITheme.Colored("Маяков не найдено. Их печатают на протолате (Bluespace).", UITheme.Dim), theme.Small);
            int i = 0;
            foreach (ItemEntity e in beacons)
            {
                if (y > b.yMax - 30) break;
                string place = Sim.BeaconPlace(e) + (e.Holder != null ? " (у " + e.Holder.Name + ")" : "");
                if (GUI.Button(new Rect(b.x + (i % 2) * 300, y, 294, 28), (r.Target == e ? "▶ " : "") + place, theme.Button)) Toast(Sim.TeleporterSetTarget(r, e) ?? "Цель захвачена: " + place);
                if (i % 2 == 1) y += 32;
                i++;
            }
        }
    }
}
