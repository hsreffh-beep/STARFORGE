using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The HUD in the BlueMoon style, drawn with UIKit (crisp, generated panels): the hotbar with BlueMoon's own slot
    /// silhouettes, the wardrobe (a window you can drag anywhere, folding open and shut) with the player's own sprite in
    /// the middle — it changes as clothes go on and shows a try-on preview while a held item that fits is over a slot —
    /// and BlueMoon's extra inventory drawer below it (underwear, undershirt, socks), the chat frame with its tabs and the
    /// round status panel. An empty slot shows what goes there; once something is in it, only the thing is drawn.
    /// </summary>
    public partial class StationUI
    {
        Texture2D Hud(string name) { return Tex("hud/" + name); }
        bool HudArt { get { return Hud("slot_head") != null; } }

        int dollFacing;   // 0 south, 1 north, 2 east, 3 west (DMI order)
        GUIStyle miniC, miniR, miniL;
        GUIStyle MiniOf(ref GUIStyle s, TextAnchor a) { if (s == null) { s = new GUIStyle(theme.Small); s.fontSize = 10; s.wordWrap = false; s.alignment = a; s.richText = true; } return s; }
        GUIStyle MiniC() { return MiniOf(ref miniC, TextAnchor.MiddleCenter); }
        GUIStyle MiniR() { return MiniOf(ref miniR, TextAnchor.MiddleRight); }
        GUIStyle MiniL() { return MiniOf(ref miniL, TextAnchor.MiddleLeft); }
        bool showExtra;   // BM "toggle extra inventory": the underwear drawer

        public void SetWardrobe(bool open, bool extra = false) { showWardrobe = open; showExtra = extra; }

        static string SlotIcon(string slot)
        {
            switch (slot)
            {
                case "eyes": return "slot_glasses";
                case "feet": return "slot_shoes";
                case "pocket_l": case "pocket_r": return "slot_pocket";
                case "hand0": return "slot_hand_l";
                case "hand1": return "slot_hand_r";
                default: return "slot_" + slot;
            }
        }

        /// <summary>A slot: the frame (lit for the active hand, green when the held thing fits), the silhouette of what goes
        /// there while it is empty, the thing itself once it is in.</summary>
        void NeoSlot(Rect r, string slot, ItemEntity e, bool active, bool fits)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            // a recessed socket; the hand in use is lit amber from inside, a socket the held thing fits lit teal
            UIKit.Draw9(r, active ? UIKit.SlotHot : fits ? UIKit.SlotGood : hover ? UIKit.SlotHot : UIKit.Slot, 6f);
            if (active) theme.Fill(new Rect(r.x + 6f, r.yMax - 4f, r.width - 12f, 2f), Enamel.Amber);
            Rect inner = new Rect(r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f);
            if (e != null) ItemPicture(inner, e);
            else UIKit.Pixel(inner, Hud(SlotIcon(slot)), new Color(1f, 1f, 1f, hover ? 0.75f : 0.45f));
        }

        /// <summary>An item as it looks now: a filled glass shows its drink, a beaker its coloured filling.</summary>
        void ItemPicture(Rect r, ItemEntity e)
        {
            Sprite whole, overlay;
            Color tint;
            bool look = ContainerArt.Look(e, out whole, out overlay, out tint);
            theme.Sprite(r, whole ?? ContentDB.Instance.ItemSprite(e));
            Sprite cell = PowerArt.CellOverlay(e, Time.unscaledTime);
            if (cell != null) theme.Sprite(r, cell);
            if (!look || whole != null || overlay == null) return;
            Color keep = GUI.color;
            GUI.color = new Color(keep.r * tint.r, keep.g * tint.g, keep.b * tint.b, keep.a * tint.a);
            theme.Sprite(r, overlay);
            GUI.color = keep;
        }

        // ------------------------------------------------------------ hotbar

        static readonly string[] HotbarSlots = { "back", "belt", "suit_storage", "pocket_l", "pocket_r", "hand0", "hand1", "id" };   // the suit's storage sits with the belt and pockets
        const float HotSlot = 52f;

        void DrawSlotBarArt(StationSim sim, CrewMember me)
        {
            if (Event.current.type == EventType.Layout) slotRects.Clear();
            HudDragEvents(sim, me);
            float gap = 6f;
            float total = HotbarSlots.Length * (HotSlot + gap) - gap + 28f;
            float free = (W - ClusterWidth - 20f) - (ChatRight + 12f);
            float x0 = ChatRight + 12f + Mathf.Max(0f, (free - total) * 0.5f);
            Rect box = UIKit.HudPanel("hotbar", new Rect(x0, H - HotSlot - 30f, total, HotSlot + 20f), W, H, "Руки и снаряжение");
            UIKit.Panel9(box);
            Block(box);

            // the wardrobe's tab on top of the bar
            Rect tab = new Rect(box.x + 14f, box.y - 27f, 128f, 30f);
            float wk = UIKit.Ease("wardrobe_tab", showWardrobe, 9f);
            UIKit.Draw9(tab, showWardrobe ? UIKit.TabOn : UIKit.Tab, 9f);
            Color tabInk = showWardrobe ? Enamel.Hex(0x1A1408) : Enamel.Ivory;
            GUI.Label(new Rect(tab.x + 12f, tab.y + 5f, 90f, 20f), UITheme.Colored("Одежда", tabInk), theme.Small);
            GUI.Label(new Rect(tab.xMax - 24f, tab.y + 5f, 18f, 20f), UITheme.Colored(showWardrobe ? "▾" : "▴", tabInk), theme.Center);
            Block(tab);
            StationNetDemo.Control("wardrobe", tab);
            if (tab.Contains(Event.current.mousePosition)) tip = showWardrobe ? "Свернуть одежду" : "Одежда (бельё — кнопкой внизу панели)";
            if (GUI.Button(tab, "", GUIStyle.none)) { showWardrobe = !showWardrobe; game.Sound.Click(); }

            float x = box.x + 14f, y = box.y + 10f;
            foreach (string slot in HotbarSlots)
            {
                Rect r = new Rect(x, y, HotSlot, HotSlot);
                slotRects[slot] = r;
                if (slot.StartsWith("hand"))
                {
                    int h = slot == "hand0" ? 0 : 1;
                    ItemEntity hi = me.Hands[h];
                    NeoSlot(r, slot, hi, h == me.ActiveHand, false);
                    if (hi != null && (StationSim.IsBallistic(hi) || hi.Def.kind == "ammo"))
                        GUI.Label(new Rect(r.x, r.yMax - 17, r.width - 5, 14), UITheme.Colored(StationSim.IsBallistic(hi) && !hi.Def.internalMag && !hi.HasMag ? "—" : hi.Rounds.ToString(), hi.Rounds > 0 ? UITheme.Amber : UITheme.Red), theme.Right);
                    else if (hi != null && hi.Def.volume > 0f)
                        GUI.Label(new Rect(r.x, r.yMax - 17, r.width - 5, 14), UITheme.Colored(Mathf.RoundToInt(hi.Units) + "/" + Mathf.RoundToInt(hi.Def.volume), hi.Units > 0f ? UITheme.Teal : UITheme.Dim), MiniR());
                    else if (hi != null && hi.Amount > 1)
                        GUI.Label(new Rect(r.x, r.yMax - 17, r.width - 5, 14), UITheme.Colored(hi.Amount.ToString(), UITheme.Text), theme.Right);
                    if (hi != null && r.Contains(Event.current.mousePosition)) Tip(hi.Def.name + (hi.Amount > 1 ? " ×" + hi.Amount : "") + "\n" + hi.Def.desc);
                    else if (r.Contains(Event.current.mousePosition)) tip = h == 0 ? "Левая рука" : "Правая рука";
                    if (GUI.Button(r, "", GUIStyle.none))
                    {
                        if (Event.current.button == 1 && me.Hands[h] != null) Toast(me.Hands[h].Def.name + (string.IsNullOrEmpty(me.Hands[h].Def.desc) ? "" : " — " + me.Hands[h].Def.desc));
                        else if (h == me.ActiveHand && me.Hands[h] != null) game.UseHeld();
                        else if (hi != null && StationSim.IsPda(hi.Def) && me.HeldItem?.Def.kind == "id")
                            Toast(sim.InsertId(me, hi, me.HeldItem));
                        else if (me.Hands[h] != null && me.HeldItem != null && me.Hands[h].Def.storage > 0 && me.HeldItem.Def.volume <= 0f)
                        { string sr = sim.PutInStorage(me, me.Hands[h]); Toast(sr ?? ("Положено в " + me.Hands[h].Def.name + ".")); }   // BM attackby on a held box: the item goes in
                        else if (me.Hands[h] != null && me.HeldItem != null && me.HeldItem.Def.volume > 0f && (me.Hands[h].Def.volume > 0f || StationSim.IsSlimeExtract(me.Hands[h].Def)))
                        { Toast(sim.Pour(me, me.HeldItem, me.Hands[h])); }   // from the bottle in this hand into the glass in the other (BM afterattack on a held container)
                        else if (me.Hands[h] != null && me.HeldItem != null && sim.ModUse(me, me.HeldItem, me.Hands[h]) != null)
                        { string mr = sim.ModUse(me, me.HeldItem, me.Hands[h]); if (!string.IsNullOrEmpty(mr)) Toast(mr); game.Sound.Click(); }
                        else me.ActiveHand = h;
                    }
                    if (h == 0)
                    {
                        Rect sb = new Rect(r.xMax - 6f, r.y - 22f, 20f, 18f);
                        if (GUI.Button(sb, "⇄", theme.ButtonGhost)) me.ActiveHand = 1 - me.ActiveHand;
                        if (sb.Contains(Event.current.mousePosition)) tip = "Сменить руку (X)";
                    }
                }
                else
                {
                    ItemEntity e;
                    me.Worn.TryGetValue(slot, out e);
                    NeoSlot(r, slot, e, false, e == null && me.HeldItem != null && sim.Fits(me, me.HeldItem, slot));
                    EquipSlotInput(sim, me, slot, r, e);
                }
                x += HotSlot + gap;
            }
            DrawWardrobeArt(sim, me, box);
            if (showPack) DrawPackStrip(sim, me, new Rect(box.x - 60f, box.y - 12f, box.width, box.height));
        }

        /// <summary>Clicks, tooltips and the bag counter of a body or belt slot.</summary>
        void EquipSlotInput(StationSim sim, CrewMember me, string slot, Rect r, ItemEntity e)
        {
            slotRects[slot] = r;
            if (slot == "feet") StationNetDemo.Control("feet", r);
            if (slot == "back" && e != null) GUI.Label(new Rect(r.x, r.y + 3, r.width - 5, 14), UITheme.Colored(e.Mod != null ? "MOD" : me.Backpack.Count + "/" + StationSim.BackCapacity(me), e.Mod != null ? UITheme.Teal : UITheme.Dim), MiniR());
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
            else if (me.HeldItem != null)
            {
                if (e != null) res = "Слот занят.";
                else if (game.NetRole == NetRole.Client) game.RequestGear(me, slot, me.HeldItem, true);
                else if (GIn.V == null) res = sim.PutInSlot(me, slot);
            }
            else if (e != null)
            {
                if (game.NetRole == NetRole.Client) game.RequestGear(me, slot, e);
                else if (GIn.V == null) res = sim.TakeFromSlot(me, slot);
            }
            if (res != null) Toast(res); else game.Sound.Click();
        }

        // ------------------------------------------------------------ wardrobe

        static readonly string[] WardrobeLeft = { "head", "mask", "eyes", "uniform", "suit" };
        static readonly string[] WardrobeRight = { "ears", "neck", "gloves", "feet" };   // BM neck slot: ties, scarves, cloaks, collars
        static readonly string[] ExtraSlots = { "underwear", "shirt", "socks" };
        static readonly string[] ExtraNames = { "Бельё", "Майка", "Носки" };

        void DrawWardrobeArt(StationSim sim, CrewMember me, Rect bar)
        {
            float k = UIKit.Ease("wardrobe", showWardrobe, 6f);
            if (k <= 0.01f) return;
            float ek = UIKit.Ease("wardrobe_extra", showExtra && showWardrobe, 6f);
            const float pw = 330f, ph = 440f, drawer = 92f;
            float h = ph + drawer * ek;
            Rect home = new Rect(bar.x, bar.y - ph - 40f, pw, ph);
            if (home.y < 96f) home.y = 96f;
            Rect r = UIKit.Movable("wardrobe", home, 36f, 70f, W, H);
            r.y -= drawer * ek;   // the drawer opens upward: the panel never covers the hotbar
            r.height = h;
            r.y += (1f - k) * 26f;
            Color keep = GUI.color;
            GUI.color = new Color(keep.r, keep.g, keep.b, keep.a * k);
            UIKit.Panel9(r);
            Block(r);
            bool live = showWardrobe && k > 0.9f;

            // title bar: grip, hanger, name, fold
            UIKit.Grip(new Rect(r.x + 12f, r.y + 15f, 12f, 8f));
            theme.Fill(new Rect(r.x + 30f, r.y + 12f, 4f, 14f), Enamel.Amber);
            GUI.Label(new Rect(r.x + 40f, r.y + 7f, 160f, 24f), "<b>Одежда</b>", theme.H2);
            theme.Fill(new Rect(r.x + 12f, r.y + 36f, r.width - 24f, 1f), Enamel.Outline);
            theme.Fill(new Rect(r.x + 12f, r.y + 37f, r.width - 24f, 1f), Enamel.Hex(0x3A4148));
            Rect fold = new Rect(r.xMax - 44f, r.y + 7f, 30f, 24f);
            if (fold.Contains(Event.current.mousePosition)) tip = "Свернуть (перетащите заголовок, чтобы передвинуть; ПКМ по нему — на место)";
            if (GUI.Button(fold, "▾", theme.ButtonGhost) && live) { showWardrobe = false; game.Sound.Click(); }

            // two columns of slots with their names; the player in the middle
            string hover = null;
            for (int i = 0; i < WardrobeLeft.Length; i++) hover = WardrobeSlotAt(sim, me, WardrobeLeft[i], new Rect(r.x + 22f, r.y + 46f + i * 68f, 50f, 50f), live) ?? hover;
            for (int i = 0; i < WardrobeRight.Length; i++) hover = WardrobeSlotAt(sim, me, WardrobeRight[i], new Rect(r.xMax - 72f, r.y + 46f + i * 68f, 50f, 50f), live) ?? hover;

            Rect doll = new Rect(r.x + 80f, r.y + 50f, r.width - 160f, 300f);
            ItemEntity held = me.HeldItem;
            bool preview = hover != null && held != null && sim.Fits(me, held, hover) && !string.IsNullOrEmpty(held.Def.worn);
            Sprite[] frames = me.BodySprite != null ? CharacterSprites.Body(me.BodySprite) : null;
            if (frames == null) frames = preview ? CharacterSprites.ForCrew(me, hover, held) : CharacterSprites.ForCrew(me);
            Vector2 feet = new Vector2(doll.center.x, doll.y + 238f);
            // the fitting screen: a recessed display with a lit floor line under the figure
            UIKit.Draw9(new Rect(doll.x + 4f, doll.y + 4f, doll.width - 8f, feet.y - doll.y + 6f), UIKit.Field, 6f);
            theme.Fill(new Rect(feet.x - 46f, feet.y, 92f, 1f), Color.Lerp(Enamel.Amber, Enamel.Recess, 0.4f));
            if (frames != null && frames.Length > 0)
            {
                const float side = 128f;   // 4 × 32: every sprite pixel the same size
                float bob = Mathf.Round(Mathf.Sin(Time.unscaledTime * 1.6f) * 1.5f);
                theme.Sprite(new Rect(Mathf.Round(doll.center.x - side * 0.5f), Mathf.Round(feet.y - side + 6f + bob), side, side), frames[Mathf.Clamp(dollFacing, 0, frames.Length - 1)]);
            }
            if (preview) GUI.Label(new Rect(doll.x - 6f, doll.y - 2f, doll.width + 12f, 18f), UITheme.Colored("примерка: " + held.Def.name, UITheme.Green), MiniC());
            Rect left = new Rect(doll.center.x - 52f, feet.y + 12f, 44f, 24f), right = new Rect(doll.center.x + 8f, feet.y + 12f, 44f, 24f);
            if (GUI.Button(left, "⟲", theme.ButtonGhost) && live) dollFacing = DollTurn(dollFacing, -1);
            if (GUI.Button(right, "⟳", theme.ButtonGhost) && live) dollFacing = DollTurn(dollFacing, 1);
            GUI.Label(new Rect(doll.x, feet.y + 40f, doll.width, 16f), UITheme.Colored(me.Name, UITheme.Dim), MiniC());

            // the bottom bar folds BlueMoon's extra inventory out
            Rect extraBar = new Rect(r.x + 14f, r.y + ph - 38f, r.width - 28f, 28f);
            UIKit.Draw9(extraBar, showExtra ? UIKit.TabOn : UIKit.Tab, 6f);
            GUI.Label(extraBar, UITheme.Colored((showExtra ? "▴  " : "▾  ") + "Бельё и прочее", showExtra ? Enamel.Hex(0x1A1408) : Enamel.Ivory), theme.Center);
            if (GUI.Button(extraBar, "", GUIStyle.none) && live) { showExtra = !showExtra; game.Sound.Click(); }
            if (ek > 0.02f)
            {
                Color k2 = GUI.color;
                GUI.color = new Color(k2.r, k2.g, k2.b, k2.a * ek);
                for (int i = 0; i < ExtraSlots.Length; i++)
                {
                    Rect s = new Rect(r.x + 40f + i * 100f, r.y + ph + 2f, 50f, 50f);
                    DrawAppearanceSlot(me, i, s, live && ek > 0.9f);
                }
                GUI.color = k2;
            }
            GUI.color = keep;
        }

        /// <summary>One wardrobe slot with its name under it; returns the slot when the mouse is over it.</summary>
        string WardrobeSlotAt(StationSim sim, CrewMember me, string slot, Rect s, bool live)
        {
            ItemEntity e;
            me.Worn.TryGetValue(slot, out e);
            NeoSlot(s, slot, e, false, e == null && me.HeldItem != null && sim.Fits(me, me.HeldItem, slot));
            GUI.Label(new Rect(s.x - 8f, s.yMax + 1f, s.width + 16f, 14f), UITheme.Colored(StationSim.SlotName(slot), UITheme.Dim), MiniC());
            if (live) EquipSlotInput(sim, me, slot, s, e);
            return s.Contains(Event.current.mousePosition) ? slot : null;
        }

        /// <summary>
        /// The extra inventory: underwear, undershirt and socks are part of the character's look in STARFORGE
        /// (CharacterProfile), so the slot shows the current style and a click changes it (right click: back).
        /// </summary>
        void DrawAppearanceSlot(CrewMember me, int i, Rect s, bool live)
        {
            List<AppearanceDef> list = i == 0 ? AppearanceDB.Underwear : i == 1 ? AppearanceDB.Undershirt : AppearanceDB.Socks;
            CharacterProfile p = me.Profile;
            string cur = p == null ? "" : i == 0 ? p.underwear : i == 1 ? p.undershirt : p.socks;
            AppearanceDef def = list != null ? list.Find(a => a.id == cur) : null;
            UIKit.Draw9(s, s.Contains(Event.current.mousePosition) ? UIKit.SlotHot : UIKit.Slot, 6f);
            UIKit.Pixel(new Rect(s.x + 5f, s.y + 5f, s.width - 10f, s.height - 10f), Hud("slot_" + ExtraSlots[i]), new Color(1f, 1f, 1f, def != null ? 0.95f : 0.4f));
            GUI.Label(new Rect(s.x - 22f, s.yMax + 1f, s.width + 44f, 14f), UITheme.Colored(ExtraNames[i], UITheme.Dim), MiniC());
            if (s.Contains(Event.current.mousePosition)) tip = ExtraNames[i] + ": " + (def != null ? def.name : "нет") + "\nЛКМ — следующий вариант, ПКМ — предыдущий";
            if (!live || p == null || list == null || !GUI.Button(s, "", GUIStyle.none)) return;
            List<AppearanceDef> fit = list.FindAll(a => string.IsNullOrEmpty(a.gender) || a.gender == (p.female ? "f" : "m"));
            if (fit.Count == 0) return;
            int at = fit.FindIndex(a => a.id == cur);
            at = (at + (Event.current.button == 1 ? -1 : 1) + fit.Count) % fit.Count;
            if (i == 0) p.underwear = fit[at].id; else if (i == 1) p.undershirt = fit[at].id; else p.socks = fit[at].id;
            game.Sound.Click();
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
            Rect r = UIKit.HudPanel("status", new Rect(10f, 10f, 326f, 92f), W, H, "Станция и самочувствие");
            UIKit.Panel9(r);
            Block(r);
            Color alert = sim.Alert == AlertLevel.Green ? UITheme.Green : (sim.Alert == AlertLevel.Blue ? new Color(0.45f, 0.65f, 1f) : UITheme.Red);
            string shuttle = sim.Shuttle == ShuttleState.Called ? Clock(sim.ShuttleTimer) : sim.Shuttle == ShuttleState.Docked ? "у станции " + Clock(sim.ShuttleTimer) : sim.Shuttle == ShuttleState.Left ? "улетел" : "—";
            // the clock: amber digits in a recessed display
            Rect clock = new Rect(r.x + 14f, r.y + 12f, 86f, 34f);
            UIKit.Draw9(clock, UIKit.Field, 6f);
            GUI.Label(clock, UITheme.Colored("<b>" + sim.TimeText + "</b>", Enamel.Amber), ClockStyle());
            // the alert lamp and its legend; a red alert blinks
            bool lampOn = sim.Alert == AlertLevel.Green || sim.Alert == AlertLevel.Blue || Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f;
            Rect lamp = new Rect(r.x + 112f, r.y + 15f, 12f, 12f);
            theme.Fill(lamp, Enamel.Outline);
            theme.Fill(new Rect(lamp.x + 1f, lamp.y + 1f, 10f, 10f), lampOn ? alert : Color.Lerp(alert, Enamel.RecessLow, 0.75f));
            theme.Fill(new Rect(lamp.x + 2f, lamp.y + 2f, 4f, 3f), new Color(1f, 1f, 1f, lampOn ? 0.45f : 0.1f));
            GUI.Label(new Rect(r.x + 130f, r.y + 10f, 90f, 20f), UITheme.Colored("Код " + sim.AlertName.ToLower(), lampOn ? UITheme.Text : UITheme.Dim), theme.Small);
            GUI.Label(new Rect(r.x + 112f, r.y + 30f, 110f, 20f), UITheme.Colored("Шаттл: ", UITheme.Dim) + shuttle, theme.Small);
            GUI.Label(new Rect(r.x + 14f, r.y + 58f, 200f, 20f), UITheme.Colored(sim.StationName, UITheme.Dim), MiniL());
            // engraved divider: a dark line with a lit one beside it
            theme.Fill(new Rect(r.x + 218f, r.y + 12f, 1f, r.height - 24f), Enamel.Outline);
            theme.Fill(new Rect(r.x + 219f, r.y + 12f, 1f, r.height - 24f), Enamel.Hex(0x3A4148));
            float health = Mathf.Clamp(100f - me.Damage, 0f, 100f);
            Color tc = me.BodyTemp > StationSim.BodyHeatDamageLimit ? UITheme.Red : me.BodyTemp < StationSim.BodyColdDamageLimit ? new Color(0.5f, 0.75f, 1f) : UITheme.Text;
            string[] icons = { "icon_heart", "icon_food", "icon_water", "icon_temp" };
            string[] values =
            {
                UITheme.Colored(Mathf.RoundToInt(health) + "%", health > 60f ? UITheme.Green : health > 30f ? UITheme.Amber : UITheme.Red),
                Mathf.RoundToInt(100f - me.Hunger) + "%", Mathf.RoundToInt(100f - me.Thirst) + "%",
                UITheme.Colored((me.BodyTemp - 273.15f).ToString("0.0") + "°C", tc),
            };
            string[] tips = { "Здоровье", "Сытость", "Вода", "Температура тела (норма около 37 °C; ниже −13 °C и выше 57 °C — урон)" };
            for (int i = 0; i < 4; i++)
            {
                Rect row = new Rect(r.x + 226f, r.y + 6f + i * 20f, 96f, 20f);
                UIKit.Picture(new Rect(row.x, row.y + 2f, 16f, 16f), Hud(icons[i]));
                GUI.Label(new Rect(row.x + 22f, row.y, 74f, 20f), values[i], theme.Small);
                if (row.Contains(Event.current.mousePosition)) tip = tips[i];
            }
            StationArea area = sim.Map.AreaAt(me.Cell.x, me.Cell.y);
            float smes = sim.SmesCapacity > 0f ? sim.SmesCharge / sim.SmesCapacity : 0f;
            string power = "SMES " + Mathf.RoundToInt(smes * 100f) + "% " + (sim.Generation >= sim.Demand ? UITheme.Colored("▲", UITheme.Green) : UITheme.Colored("▼", UITheme.Amber));
            Rect line = new Rect(r.x + 10f, r.yMax + 3f, r.width + 80f, 18f);
            GUI.Label(new Rect(line.x + 1, line.y + 1, line.width, line.height), UITheme.Colored(StripTags((area != null ? area.name : "") + "   SMES " + Mathf.RoundToInt(smes * 100f) + "%   РНД " + Mathf.FloorToInt(sim.ResearchPoints)), new Color(0f, 0f, 0f, 0.85f)), theme.Small);
            GUI.Label(line, UITheme.Colored(area != null ? area.name : "", UITheme.Teal) + "   " + power + "   РНД " + Mathf.FloorToInt(sim.ResearchPoints), theme.Small);
        }

        static string StripTags(string s) { return System.Text.RegularExpressions.Regex.Replace(s, "<[^>]+>", ""); }

        // ------------------------------------------------------------ chat frame

        /// <summary>The chat's frame, tabs and input row. Returns the rect left for the messages.</summary>
        Rect DrawChatFrameArt(Rect box, out Rect input, out Rect send)
        {
            DrawChatBackground(box);
            Block(box);
            DrawChatTabsArt(box);
            input = new Rect(box.x + 10f, box.yMax - 40f, box.width - 92f, 30f);
            UIKit.Draw9(input, UIKit.Field, 6f);
            Rect smile = new Rect(box.xMax - 78f, box.yMax - 40f, 30f, 30f);
            send = new Rect(box.xMax - 44f, box.yMax - 40f, 34f, 30f);
            UIKit.Picture(smile, Hud("icon_smile"));
            UIKit.Picture(send, Hud("icon_send"));
            if (smile.Contains(Event.current.mousePosition)) tip = "Эмоут (M)";
            if (send.Contains(Event.current.mousePosition)) tip = "Отправить (Enter)";
            if (GUI.Button(smile, "", GUIStyle.none) && !Typing) OpenChat("* ");
            return new Rect(box.x + 10f, box.y + 8f, box.width - 18f, box.height - 56f);
        }

        GUIStyle clockStyle;
        GUIStyle ClockStyle()
        {
            if (clockStyle == null) { clockStyle = new GUIStyle(theme.H1); clockStyle.alignment = TextAnchor.MiddleCenter; clockStyle.fontSize = 20; clockStyle.richText = true; }
            return clockStyle;
        }

        GUIStyle chatFieldArt;
        GUIStyle ChatFieldArt()
        {
            if (chatFieldArt == null)
            {
                chatFieldArt = new GUIStyle(theme.Field);
                chatFieldArt.normal.background = null; chatFieldArt.focused.background = null; chatFieldArt.hover.background = null; chatFieldArt.active.background = null;
                chatFieldArt.padding = new RectOffset(10, 8, 6, 2);
            }
            return chatFieldArt;
        }
    }
}
