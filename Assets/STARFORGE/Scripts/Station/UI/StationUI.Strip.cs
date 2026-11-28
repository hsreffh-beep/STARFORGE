using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>The strip panel (BM strippable UI): the target's hands and worn slots, each with its item and a take button.</summary>
    public partial class StationUI
    {
        public CrewMember StripTarget;
        float stripOpenedAt;

        public void OpenStrip(CrewMember t) { StripTarget = t; stripOpenedAt = Time.unscaledTime; game.Sound.Click(); }

        internal void BeginStrip(CrewMember me, CrewMember target, string slot, ItemEntity item)
        {
            if (!game.CanQueueAction || !Sim.CanStrip(me, target) || me.HeldItem != null) return;
            game.StartAction("Снимаете " + item.Def.name, StationSim.StripDelay(slot), () =>
            {
                if (StationSim.StripItemIn(target, slot) == item) Toast(Sim.StripItem(me, target, slot));
            });
        }

        void DrawStrip(StationSim sim)
        {
            CrewMember me = sim.Player, t = StripTarget;
            if (t == null || !sim.CanStrip(me, t)) { StripTarget = null; return; }
            List<KeyValuePair<string, string>> slots = StationSim.StripList(t);
            Rect r = new Rect(W - 420, 110, 400, 56 + slots.Count * 36);
            r = Movable("strip", r);   // drag it by its title out of the way
            Matrix4x4 keep = GUI.matrix;
            PopIn(stripOpenedAt, r.center);
            theme.BeginCyber();
            theme.CyberPanel(r, (t.Dead ? "Тело · " : "") + t.Name, t.Dead ? UITheme.NeonPink : UITheme.NeonCyan, "STRIP :: " + slots.Count + " SLOTS");
            Block(r);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 28, 24), "×", theme.Button)) { StripTarget = null; theme.EndCyber(); GUI.matrix = keep; return; }
            float y = r.y + 46;
            foreach (KeyValuePair<string, string> s in slots)
            {
                ItemEntity e = StationSim.StripItemIn(t, s.Key);
                Rect row = new Rect(r.x + 12, y, r.width - 24, 32);
                if (e != null) theme.Fill(row, new Color(UITheme.NeonCyan.r, UITheme.NeonCyan.g, UITheme.NeonCyan.b, 0.06f));
                GUI.Label(new Rect(row.x + 6, row.y + 7, 110, 18), UITheme.Colored(s.Value.ToUpperInvariant(), UITheme.Dim), theme.CyberMono);
                if (e != null)
                {
                    theme.Sprite(new Rect(row.x + 118, row.y, 32, 32), ContentDB.Instance.ItemSprite(e.Def));
                    GUI.Label(new Rect(row.x + 156, row.y + 7, row.width - 260, 18), e.Def.name, theme.Small);
                    GUI.enabled = game.CanQueueAction && me.HeldItem == null;
                    string slot = s.Key;
                    if (slot == "feet") StationNetDemo.Control("strip", new Rect(row.xMax - 96, row.y + 3, 92, 26));
                    if (GUI.Button(new Rect(row.xMax - 96, row.y + 3, 92, 26), "Снять", theme.Button))
                    {
                        if (game.NetRole == NetRole.Client) game.RequestGear(t, slot, e);
                        else if (GIn.V == null) BeginStrip(me, t, slot, e);
                    }
                    GUI.enabled = true;
                }
                else GUI.Label(new Rect(row.x + 156, row.y + 7, row.width - 160, 18), UITheme.Colored("—", UITheme.Dim), theme.Small);
                y += 36;
            }
            if (me.HeldItem != null) GUI.Label(new Rect(r.x + 14, r.yMax - 22, r.width - 28, 18), UITheme.Colored("Освободите руку, чтобы снимать вещи.", UITheme.Amber), theme.Small);
            theme.EndCyber();
            GUI.matrix = keep;
        }
    }
}
