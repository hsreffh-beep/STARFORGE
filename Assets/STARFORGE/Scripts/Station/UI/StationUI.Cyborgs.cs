using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Cyborg model choice (BM pick_module radial: one tile per model with its picture) and the robotics console
    /// (computer/robotics.dm: every cyborg with its state, lockdown).
    /// </summary>
    public partial class StationUI
    {
        void DrawBorgChooser(StationSim sim)
        {
            CrewMember borg = sim.PendingBorgChoice;
            if (borg == null) return;
            if (borg.Dead || !sim.Crew.Contains(borg)) { sim.PendingBorgChoice = null; return; }
            Rect r = new Rect((W - 660) * 0.5f, 110, 660, 360);
            r = Movable("cyborgs0", r);   // drag it by its title out of the way (StationUI.Movable)
            theme.Panel(r, "Модель киборга: " + borg.Name, UITheme.Amber);
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { sim.PendingBorgChoice = null; return; }
            float tw = (r.width - 32 - 2 * 8) / 3f, th = 92f;
            for (int i = 0; i < StationSim.BorgModels.Length; i++)
            {
                BorgModel m = StationSim.BorgModels[i];
                Rect cell = new Rect(r.x + 16 + (i % 3) * (tw + 8), r.y + 46 + (i / 3) * (th + 8), tw, th);
                bool current = borg.BorgModel == m.Id;
                if (GUI.Button(cell, "", current ? theme.TabActive : theme.Tab)) { Toast(sim.SetBorgModel(borg, m.Id)); sim.PendingBorgChoice = null; return; }
                Sprite[] body = CharacterSprites.Body(m.Body);
                if (body != null && body.Length > 0) theme.Sprite(new Rect(cell.x + 6, cell.y + 10, 72, 72), body[0]);
                GUI.Label(new Rect(cell.x + 84, cell.y + 10, cell.width - 90, 20), "<b>" + m.Name + "</b>", theme.Label);
                GUI.Label(new Rect(cell.x + 84, cell.y + 32, cell.width - 90, 54), UITheme.Colored(m.Desc, UITheme.Dim), LeftSmall());
            }
        }

        void DrawRoboticsConsole(Rect b)
        {
            List<CrewMember> borgs = Sim.Crew.FindAll(c => c.IsSilicon);
            if (borgs.Count == 0) { GUI.Label(new Rect(b.x, b.y, b.width, 40), UITheme.Colored("Киборгов на станции нет. Соберите их в робототехнике: эндоскелет, шесть частей, ММИ с мозгом.", UITheme.Dim), theme.Label); return; }
            float y = b.y;
            GUI.Label(new Rect(b.x, y, b.width, 20), UITheme.Colored("Имя · модель · заряд · износ · где · модули", UITheme.Dim), theme.Small);
            y += 24;
            foreach (CrewMember c in borgs)
            {
                Rect row = new Rect(b.x, y, b.width, 44);
                theme.BoxLight(row);
                Sprite[] body = CharacterSprites.Body(c.BodySprite ?? "cyborg_standard");
                if (body != null && body.Length > 0) theme.Sprite(new Rect(row.x + 4, row.y + 4, 36, 36), body[0]);
                string mods = (c.BorgVtec ? "VTEC " : "") + (c.BorgSelfRepair ? "самопочинка " : "") + (c.BorgLavaproof ? "лавостойкость" : "");
                string state = c.Dead ? UITheme.Colored("отключён", UITheme.Red) : c.BorgLockdown ? UITheme.Colored("заблокирован", UITheme.Amber) : UITheme.Colored(c.ActivityText, UITheme.Dim);
                GUI.Label(new Rect(row.x + 46, row.y + 3, row.width - 230, 20), "<b>" + c.Name + "</b>  " + StationSim.BorgModelById(c.BorgModel).Name + "   заряд " + Mathf.RoundToInt(c.Charge) + "%   износ " + Mathf.RoundToInt(100f - c.Integrity) + "%", theme.Small);
                GUI.Label(new Rect(row.x + 46, row.y + 22, row.width - 230, 20), state + "   " + UITheme.Colored(Sim.AreaName(c) + (mods.Length > 0 ? " · " + mods : ""), UITheme.Dim), theme.Small);
                bool rights = Sim.Player.Access.Has(29) || Sim.Player.Access.Has(30);
                GUI.enabled = rights && !c.Dead;
                if (GUI.Button(new Rect(row.xMax - 178, row.y + 8, 84, 28), c.BorgLockdown ? "Снять" : "Блокировка", c.BorgLockdown ? theme.ButtonPrimary : theme.ButtonDanger)) Toast(Sim.LockdownBorg(Sim.Player, c));
                if (GUI.Button(new Rect(row.xMax - 90, row.y + 8, 84, 28), "Модель…", theme.Button)) { Sim.PendingBorgChoice = c; CloseMachine(); return; }
                GUI.enabled = true;
                y += 48;
                if (y > b.yMax - 48) break;
            }
            GUI.Label(new Rect(b.x, b.yMax - 20, b.width, 20), UITheme.Colored("Улучшения (VTEC, самопочинка, перезапуск, переименование) печатает экзофаб; ставятся кликом по киборгу.", UITheme.Dim), LeftSmall());
        }
    }
}
