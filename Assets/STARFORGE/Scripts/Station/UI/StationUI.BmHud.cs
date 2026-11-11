using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The BlueMoon HUD art (Resources/UI/hud, Tools/import_hud.py): the hotbar of pictured slots, the folding wardrobe
    /// with the player's own sprite in the middle (it changes as clothes go on and shows a try-on preview while a held item
    /// that fits is over a slot), the chat frame with its tabs, and the round status panel. The art is drawn 9-sliced, so
    /// frames keep their corners at any size; everything written on it is live.
    /// </summary>
    public partial class StationUI
    {
        Texture2D Hud(string name) { return Tex("hud/" + name); }
        bool HudArt { get { return Hud("hud_hotbar") != null && Hud("hud_wardrobe") != null; } }

        int dollFacing;   // 0 south, 1 north, 2 east, 3 west (DMI order)
        public void SetWardrobe(bool open) { showWardrobe = open; }

        /// <summary>Draws a part of a texture (art pixels, y down) into a screen rect.</summary>
        static void Part(Rect dest, Texture2D t, float x, float y, float w, float h)
        {
            if (t == null || dest.width <= 0f || dest.height <= 0f || Event.current.type != EventType.Repaint) return;
            GUI.DrawTextureWithTexCoords(dest, t, new Rect(x / t.width, 1f - (y + h) / t.height, w / t.width, h / t.height), true);
        }

        /// <summary>9-slice: borders l, top, r, bottom in art pixels, drawn at s screen units per art pixel.</summary>
        static void Slice(Rect r, Texture2D t, float l, float top, float rt, float b, float s)
        {
            if (t == null) return;
            float tw = t.width, th = t.height;
            float[] sx = { 0f, l, tw - rt, tw }, sy = { 0f, top, th - b, th };
            float[] dx = { r.x, r.x + l * s, r.xMax - rt * s, r.xMax }, dy = { r.y, r.y + top * s, r.yMax - b * s, r.yMax };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                    Part(new Rect(dx[i], dy[j], dx[i + 1] - dx[i], dy[j + 1] - dy[j]), t, sx[i], sy[j], sx[i + 1] - sx[i], sy[j + 1] - sy[j]);
        }

        /// <summary>Art pixels of a fixed-size picture drawn at s from origin o, to screen.</summary>
        static Rect ArtRect(Vector2 o, float s, float x0, float y0, float x1, float y1)
        {
            return new Rect(o.x + x0 * s, o.y + y0 * s, (x1 - x0) * s, (y1 - y0) * s);
        }

        // ------------------------------------------------------------ hotbar and wardrobe

        static readonly string[] HotbarSlots = { "back", "belt", "pocket_l", "pocket_r", "hand0", "hand1", "id" };

        void DrawSlotBarArt(StationSim sim, CrewMember me)
        {
            if (Event.current.type == EventType.Layout) slotRects.Clear();
            HudDragEvents(sim, me);
            Texture2D bar = Hud("hud_hotbar");
            const float s = 0.75f;                     // screen units per art pixel
            float sw = 75f * s, sh = 80f * s, gap = 4f;
            float barH = (bar.height - 26f) * s;
            float total = HotbarSlots.Length * (sw + gap) - gap + 2f * 26f;
            float free = (W - ClusterWidth - 20f) - (ChatRight + 12f);
            float x0 = ChatRight + 12f + Mathf.Max(0f, (free - total) * 0.5f);
            Rect box = new Rect(x0, H - barH - 8f, total, barH);
            // the bar (its top tab is drawn on its own: the middle of a 9-slice would stretch it)
            if (Event.current.type == EventType.Repaint)
            {
                float tw = bar.width, bh = bar.height - 26f;
                float l = 40f, rt = 40f;
                Part(new Rect(box.x, box.y, l * s, box.height), bar, 0f, 26f, l, bh);
                Part(new Rect(box.x + l * s, box.y, box.width - (l + rt) * s, box.height), bar, l, 26f, tw - l - rt, bh);
                Part(new Rect(box.xMax - rt * s, box.y, rt * s, box.height), bar, tw - rt, 26f, rt, bh);
            }
            Block(box);
            // the tab on top folds the wardrobe out and back in
            Rect tab = new Rect(box.center.x - 102f * s * 0.5f, box.y - 22f * s, 102f * s, 30f * s);
            Color keep = GUI.color;
            if (showWardrobe) GUI.color = new Color(0.75f, 1f, 1f, 1f);
            Part(tab, bar, 228f, 0f, 102f, 30f);
            GUI.color = keep;
            Block(tab);
            if (tab.Contains(Event.current.mousePosition)) tip = showWardrobe ? "Свернуть одежду" : "Одежда";
            if (GUI.Button(tab, "", GUIStyle.none)) showWardrobe = !showWardrobe;

            float x = box.x + 26f, y = box.y + (box.height - sh) * 0.5f;
            foreach (string slot in HotbarSlots)
            {
                Rect r = new Rect(x, y, sw, sh);
                slotRects[slot] = r;
                Texture2D art = Hud("hud_slot_" + slot);
                bool pictured = art != null;
                if (art == null) art = Hud("hud_slot_empty");
                if (art != null) GUI.DrawTexture(r, art, ScaleMode.StretchToFill, true);
                Rect inner = new Rect(r.x + 10f, r.y + 11f, r.width - 20f, r.height - 22f);
                if (slot.StartsWith("hand"))
                {
                    int h = slot == "hand0" ? 0 : 1;
                    ItemEntity hi = me.Hands[h];
                    ItemOnArt(inner, hi);
                    if (h == me.ActiveHand) { Outline(new Rect(r.x + 4f, r.y + 5f, r.width - 8f, r.height - 10f), UITheme.Teal); theme.Fill(new Rect(r.x + 10f, r.yMax - 7f, r.width - 20f, 2f), UITheme.Teal); }
                    if (hi != null && (StationSim.IsBallistic(hi) || hi.Def.kind == "ammo"))
                        GUI.Label(new Rect(r.x, r.yMax - 22, r.width - 9, 14), UITheme.Colored(StationSim.IsBallistic(hi) && !hi.Def.internalMag && !hi.HasMag ? "—" : hi.Rounds.ToString(), hi.Rounds > 0 ? UITheme.Amber : UITheme.Red), theme.Right);
                    else if (hi != null && hi.Def.volume > 0f)
                        GUI.Label(new Rect(r.x, r.yMax - 22, r.width - 9, 14), UITheme.Colored(Mathf.RoundToInt(hi.Units) + "/" + Mathf.RoundToInt(hi.Def.volume), hi.Units > 0f ? UITheme.Teal : UITheme.Dim), theme.Right);
                    else if (hi != null && hi.Amount > 1)
                        GUI.Label(new Rect(r.x, r.yMax - 22, r.width - 9, 14), UITheme.Colored(hi.Amount.ToString(), UITheme.Text), theme.Right);
                    if (hi != null && r.Contains(Event.current.mousePosition)) Tip(hi.Def.name + (hi.Amount > 1 ? " ×" + hi.Amount : "") + "\n" + hi.Def.desc);
                    else if (r.Contains(Event.current.mousePosition)) tip = h == 0 ? "Левая рука" : "Правая рука";
                    if (GUI.Button(r, "", GUIStyle.none))
                    {
                        if (Event.current.button == 1 && me.Hands[h] != null) Toast(me.Hands[h].Def.name + (string.IsNullOrEmpty(me.Hands[h].Def.desc) ? "" : " — " + me.Hands[h].Def.desc));
                        else if (h == me.ActiveHand && me.Hands[h] != null) game.UseHeld();
                        else if (me.Hands[h] != null && me.HeldItem != null && sim.ModUse(me, me.HeldItem, me.Hands[h]) != null)
                        { string mr = sim.ModUse(me, me.HeldItem, me.Hands[h]); if (!string.IsNullOrEmpty(mr)) Toast(mr); game.Sound.Click(); }
                        else me.ActiveHand = h;
                    }
                    if (h == 0)
                    {
                        Rect swap = new Rect(r.xMax - 9f, r.y - 16f, 22f, 18f);
                        if (GUI.Button(swap, "⇄", theme.ButtonGhost)) me.ActiveHand = 1 - me.ActiveHand;
                    }
                }
                else
                {
                    ItemEntity e;
                    me.Worn.TryGetValue(slot, out e);
                    ItemOnArt(inner, e);
                    if (e == null && !pictured) GUI.Label(new Rect(r.x, r.y + r.height * 0.5f - 8f, r.width, 16f), UITheme.Colored(StationSim.SlotName(slot), UITheme.Dim), Mini(theme.Center));
                    EquipSlotInput(sim, me, slot, r, e);
                }
                x += sw + gap;
            }
            if (showWardrobe) DrawWardrobeArt(sim, me, box);
            if (showPack) DrawPackStrip(sim, me, new Rect(box.x - 60f, box.y - 12f, box.width, box.height));
        }

        /// <summary>An item over a pictured slot: the slot's own icon dimmed away under it.</summary>
        void ItemOnArt(Rect inner, ItemEntity e)
        {
            if (e == null) return;
            theme.Fill(inner, new Color(0.02f, 0.05f, 0.1f, 0.88f));
            theme.Sprite(new Rect(inner.x + 2f, inner.y + 2f, inner.width - 4f, inner.height - 4f), ContentDB.Instance.ItemSprite(e));
        }

        /// <summary>Clicks, tooltips and the "fits" glow of a body or belt slot (the old DrawEquipSlot without its look).</summary>
        void EquipSlotInput(StationSim sim, CrewMember me, string slot, Rect r, ItemEntity e)
        {
            slotRects[slot] = r;
            bool fits = e == null && me.HeldItem != null && sim.Fits(me, me.HeldItem, slot);
            if (fits) Outline(new Rect(r.x + 4f, r.y + 5f, r.width - 8f, r.height - 10f), UITheme.Green);
            if (slot == "back" && e != null) GUI.Label(new Rect(r.x, r.y + 6, r.width - 8, 14), UITheme.Colored(e.Mod != null ? "MOD" : me.Backpack.Count + "/" + StationSim.BackCapacity(me), e.Mod != null ? UITheme.Teal : UITheme.Dim), Mini(theme.Right));
            if (r.Contains(Event.current.mousePosition)) tip = e != null ? e.Def.name : StationSim.SlotName(slot);
            if (!GUI.Button(r, "", GUIStyle.none)) return;
            if (Event.current.button == 1) { if (e != null) Toast(e.Def.name + (string.IsNullOrEmpty(e.Def.desc) ? "" : " — " + e.Def.desc)); return; }
            string res = null;
            if (slot == "back" && e != null && me.HeldItem == null && (Event.current.control || Event.current.alt))
                res = sim.TakeFromSlot(me, slot);
            else if (slot == "back" && e != null)
            {
                if (me.HeldItem != null) res = e.Mod != null ? (sim.ModUse(me, me.HeldItem, e) ?? sim.StoreInBackpack(me)) : sim.StoreInBackpack(me);
                else if (e.Mod != null) ShowMod = !ShowMod;
                else showPack = !showPack;
            }
            else if (me.HeldItem != null) res = e == null ? sim.PutInSlot(me, slot) : "Слот занят.";
            else if (e != null) res = sim.TakeFromSlot(me, slot);
            if (res != null) Toast(res); else game.Sound.Click();
        }

        // where each body slot sits on hud_wardrobe (art pixels): left column, right column
        static readonly string[] WardrobeSlots = { "head", "mask", "eyes", "uniform", "suit", "ears", "gloves", "suit_storage", "feet" };
        static readonly Rect[] WardrobeBoxes =
        {
            new Rect(48, 115, 82, 85), new Rect(48, 217, 82, 83), new Rect(48, 312, 82, 76), new Rect(48, 400, 82, 80), new Rect(48, 490, 82, 75),
            new Rect(310, 115, 82, 85), new Rect(310, 217, 82, 83), new Rect(310, 312, 82, 76), new Rect(310, 400, 82, 80),
        };

        void DrawWardrobeArt(StationSim sim, CrewMember me, Rect bar)
        {
            Texture2D t = Hud("hud_wardrobe");
            float s = Mathf.Clamp((H - 200f) / t.height, 0.45f, 0.66f);
            Rect r = new Rect(bar.x, bar.y - t.height * s - 20f, t.width * s, t.height * s);
            if (r.y < 92f) r.y = 92f;
            Vector2 o = new Vector2(r.x, r.y);
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            Block(r);
            // the header chevron, the cross and the bottom chevron fold it away
            foreach (Rect fold in new[] { ArtRect(o, s, 312, 35, 354, 75), ArtRect(o, s, 362, 35, 402, 75), ArtRect(o, s, 195, 566, 245, 598) })
            {
                if (fold.Contains(Event.current.mousePosition)) tip = "Свернуть";
                if (GUI.Button(fold, "", GUIStyle.none)) { showWardrobe = false; return; }
            }

            string hover = null;
            for (int i = 0; i < WardrobeSlots.Length; i++)
            {
                string slot = WardrobeSlots[i];
                Rect a = WardrobeBoxes[i];
                Rect b = ArtRect(o, s, a.x, a.y, a.xMax, a.yMax);
                Rect icon = ArtRect(o, s, a.x + 8, a.y + 30, a.xMax - 8, a.yMax - 6);
                ItemEntity e;
                me.Worn.TryGetValue(slot, out e);
                ItemOnArt(icon, e);
                if (slot == "suit_storage") GUI.Label(ArtRect(o, s, a.x, a.y + 4, a.xMax, a.y + 28), UITheme.Colored("Хранилище", UITheme.Text), Mini(theme.Center));
                if (b.Contains(Event.current.mousePosition)) hover = slot;
                EquipSlotInput(sim, me, slot, b, e);
            }

            // the player, as dressed now; holding something that fits over a slot shows it on (trying it on)
            Rect doll = ArtRect(o, s, 140, 140, 302, 500);
            ItemEntity held = me.HeldItem;
            bool preview = hover != null && held != null && sim.Fits(me, held, hover) && !string.IsNullOrEmpty(held.Def.worn);
            Sprite[] frames = me.BodySprite != null ? CharacterSprites.Body(me.BodySprite) : null;
            if (frames == null) frames = preview ? CharacterSprites.ForCrew(me, hover, held) : CharacterSprites.ForCrew(me);
            if (frames != null && frames.Length > 0)
            {
                float side = Mathf.Min(doll.width * 1.3f, doll.height);
                Rect d = new Rect(doll.center.x - side * 0.5f, doll.center.y - side * 0.5f, side, side);
                // a soft holo floor under the feet
                theme.Fill(new Rect(d.x + side * 0.22f, d.yMax - side * 0.1f, side * 0.56f, 2f), new Color(0.35f, 0.75f, 1f, 0.45f));
                theme.Sprite(d, frames[Mathf.Clamp(dollFacing, 0, frames.Length - 1)]);
                if (preview) GUI.Label(new Rect(doll.x, doll.y - 4f, doll.width, 16f), UITheme.Colored("примерка: " + held.Def.name, UITheme.Green), Mini(theme.Center));
            }
            // turn the doll around
            Rect left = ArtRect(o, s, 150, 506, 200, 532), right = ArtRect(o, s, 242, 506, 292, 532);
            if (GUI.Button(left, "⟲", theme.ButtonGhost)) dollFacing = DollTurn(dollFacing, -1);
            if (GUI.Button(right, "⟳", theme.ButtonGhost)) dollFacing = DollTurn(dollFacing, 1);
            if (GUI.Button(doll, "", GUIStyle.none)) dollFacing = DollTurn(dollFacing, 1);
        }

        /// <summary>South → east → north → west around (frames are S, N, E, W).</summary>
        static int DollTurn(int f, int dir)
        {
            int[] ring = { 0, 2, 1, 3 };
            int i = System.Array.IndexOf(ring, f);
            return ring[(i + dir + 4) % 4];
        }

        // ------------------------------------------------------------ status panel (top left)

        void DrawStatusArt(StationSim sim, CrewMember me)
        {
            Texture2D t = Hud("hud_status");
            const float s = 0.72f;
            Rect r = new Rect(10f, 10f, t.width * s, t.height * s);
            Vector2 o = new Vector2(r.x, r.y);
            GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true);
            Block(r);
            Color alert = sim.Alert == AlertLevel.Green ? UITheme.Green : (sim.Alert == AlertLevel.Blue ? new Color(0.45f, 0.65f, 1f) : UITheme.Red);
            string shuttle = sim.Shuttle == ShuttleState.Called ? Clock(sim.ShuttleTimer) : sim.Shuttle == ShuttleState.Docked ? "у станции " + Clock(sim.ShuttleTimer) : sim.Shuttle == ShuttleState.Left ? "улетел" : "—";
            GUI.Label(ArtRect(o, s, 116, 22, 300, 50), "Время: " + sim.TimeText, theme.Small);
            GUI.Label(ArtRect(o, s, 116, 50, 300, 78), "Код: " + UITheme.Colored(sim.AlertName, alert), theme.Small);
            GUI.Label(ArtRect(o, s, 116, 78, 284, 106), "Шаттл: " + shuttle, theme.Small);
            theme.Fill(ArtRect(o, s, 28, 121, 38, 131), alert);
            GUI.Label(ArtRect(o, s, 44, 112, 270, 140), UITheme.Colored(sim.StationName, new Color(0.55f, 0.75f, 1f)), theme.Small);
            // the right column: health, satiety, water, the air around
            float health = Mathf.Clamp(100f - me.Damage, 0f, 100f);
            float bodyC = me.BodyTemp - 273.15f;
            Color tc = me.BodyTemp > StationSim.BodyHeatDamageLimit ? UITheme.Red : me.BodyTemp < StationSim.BodyColdDamageLimit ? new Color(0.5f, 0.75f, 1f) : UITheme.Text;
            string air = UITheme.Colored(bodyC.ToString("0.0") + "°C", tc);
            GUI.Label(ArtRect(o, s, 326, 20, 420, 50), UITheme.Colored(Mathf.RoundToInt(health) + "%", health > 60f ? UITheme.Green : health > 30f ? UITheme.Amber : UITheme.Red), theme.Small);
            GUI.Label(ArtRect(o, s, 326, 50, 420, 80), Mathf.RoundToInt(100f - me.Hunger) + "%", theme.Small);
            GUI.Label(ArtRect(o, s, 326, 78, 420, 108), Mathf.RoundToInt(100f - me.Thirst) + "%", theme.Small);
            GUI.Label(ArtRect(o, s, 326, 108, 420, 138), air, theme.Small);
            if (ArtRect(o, s, 286, 108, 420, 138).Contains(Event.current.mousePosition)) tip = "Температура тела (норма 37 °C; ниже −13 °C и выше 57 °C — урон)";
            // what the old panel also said: where you are, power, research
            StationArea area = sim.Map.AreaAt(me.Cell.x, me.Cell.y);
            float smes = sim.SmesCapacity > 0f ? sim.SmesCharge / sim.SmesCapacity : 0f;
            string power = "SMES " + Mathf.RoundToInt(smes * 100f) + "% " + (sim.Generation >= sim.Demand ? UITheme.Colored("▲", UITheme.Green) : UITheme.Colored("▼", UITheme.Amber));
            Rect line = new Rect(r.x + 8f, r.yMax - 2f, r.width + 60f, 18f);
            GUI.Label(new Rect(line.x + 1, line.y + 1, line.width, line.height), UITheme.Colored(StripTags((area != null ? area.name : "") + "   SMES " + Mathf.RoundToInt(smes * 100f) + "%   РНД " + Mathf.FloorToInt(sim.ResearchPoints)), new Color(0f, 0f, 0f, 0.8f)), theme.Small);
            GUI.Label(line, UITheme.Colored(area != null ? area.name : "", UITheme.Teal) + "   " + power + "   РНД " + Mathf.FloorToInt(sim.ResearchPoints), theme.Small);
        }

        static string StripTags(string s) { return System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", ""); }

        // ------------------------------------------------------------ chat frame

        const float ChatArt = 0.62f;

        /// <summary>The chat's frame, tabs and input row from the BlueMoon art. Returns the rect left for the messages.</summary>
        Rect DrawChatFrameArt(Rect box, out Rect input, out Rect send)
        {
            Texture2D t = Hud("hud_chat");
            float s = ChatArt;
            Slice(box, t, 82f, 14f, 150f, 80f, s);
            Block(box);
            // tabs over the top edge
            string[] tabArt = { "hud_tab_a", "hud_tab_b", "hud_tab_c", "hud_tab_d" };
            float tx = box.x + 8f, ts = 0.56f;
            for (int i = 0; i < ChatTabs.Length; i++)
            {
                Texture2D ta = Hud(tabArt[i]);
                float w = (ta != null ? ta.width : 90f) * ts, h = (ta != null ? ta.height : 55f) * ts;
                if (i > 0) w = Mathf.Max(w, 62f);
                Rect tr = new Rect(tx, box.y - h + 9f, w, h);
                Color keep = GUI.color;
                GUI.color = chatTab == i ? Color.white : new Color(0.7f, 0.8f, 0.95f, 0.75f);
                if (ta != null) GUI.DrawTexture(tr, ta, ScaleMode.StretchToFill, true);
                GUI.color = keep;
                Rect label = i == 0 ? new Rect(tr.x + tr.width * 0.52f, tr.y, tr.width * 0.46f, tr.height) : tr;
                GUI.Label(label, UITheme.Colored(ChatTabs[i], chatTab == i ? Color.white : UITheme.Dim), Mini(theme.Center));
                Block(tr);
                if (GUI.Button(tr, "", GUIStyle.none)) chatTab = i;
                tx += w + 3f;
            }
            float th = t.height;
            input = new Rect(box.x + 84f * s, box.yMax - (th - 186f) * s, box.width - (84f + 555f - 408f) * s, 44f * s);
            send = new Rect(box.xMax - (555f - 470f) * s, box.yMax - (th - 189f) * s, 55f * s, 40f * s);
            return new Rect(box.x + 30f * s, box.y + 14f * s + 6f, box.width - 70f * s, box.height - (14f + 82f) * s - 10f);
        }

        GUIStyle chatFieldArt;
        GUIStyle ChatFieldArt()
        {
            if (chatFieldArt == null)
            {
                chatFieldArt = new GUIStyle(theme.Field);
                chatFieldArt.normal.background = null; chatFieldArt.focused.background = null; chatFieldArt.hover.background = null; chatFieldArt.active.background = null;
                chatFieldArt.padding = new RectOffset(8, 8, 4, 2);
            }
            return chatFieldArt;
        }
    }
}
