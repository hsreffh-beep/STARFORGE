using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// SS13-style HUD: equipment slots (the wardrobe unfolds from the bag button), hands with a swap button, backpack strip,
    /// pockets; on the right the intents, the body-zone selector, health / stamina / hunger / thirst and the action buttons.
    /// Icons come from the STARFORGE UI sheet in Resources/UI.
    /// </summary>
    public partial class StationUI
    {
        readonly Dictionary<string, Texture2D> uiTex = new Dictionary<string, Texture2D>();
        bool showWardrobe;   // folded until asked for: it should not cover the station
        bool showPack;
        Texture2D vignette;

        // Chooser for several things on one tile.
        List<ItemEntity> chooserItems;
        Machine chooserMachine;
        Vector2 chooserAt;

        Texture2D Tex(string name)
        {
            Texture2D t;
            if (!uiTex.TryGetValue(name, out t)) { t = Resources.Load<Texture2D>("UI/" + name); uiTex[name] = t; }
            return t;
        }

        static readonly string[] IntentIcons = { "intent_help", "intent_disarm", "intent_grab", "intent_harm" };
        static readonly Color[] IntentColors = { new Color(0.3f, 0.9f, 0.55f), new Color(0.35f, 0.6f, 1f), new Color(1f, 0.78f, 0.25f), new Color(1f, 0.35f, 0.3f) };

        float ChatRight { get { return 10f + ChatWidth; } }
        float ChatWidth { get { return Mathf.Clamp(W * 0.32f, 380f, 640f); } }
        const float ClusterWidth = 404f;

        void DrawHotbar(StationSim sim)
        {
            CrewMember me = sim.Player;
            if (game.Observer) { DrawObserverHud(sim); return; }
            DrawVignette(me);
            DrawVisor(me);
            DrawCritWhiteout(me);
            DrawGlareAndSmoke(sim, me);
            DrawSlotBar(sim, me);
            DrawCluster(sim, me);
            DrawBossBar(sim);
            if (chooserItems != null) DrawChooser(sim, me);
            DrawCameraOverlay();
            DrawStatusPanel(sim, me);
            DrawStorage();
            DrawTileMenu();
            DrawWires();
            DrawDragItemGhost(me);
            if (me.Dead && !game.AGhost) DrawDeathCard(sim);
            DrawRoleIntro();
        }

        /// <summary>A flashbang's white glare fading, and grey murk while standing inside a smoke cloud.</summary>
        void DrawGlareAndSmoke(StationSim sim, CrewMember me)
        {
            if (Event.current.type != EventType.Repaint) return;
            Color keep = GUI.color;
            if (me.Blurry > 0f) { GUI.color = new Color(0.05f, 0.05f, 0.07f, 0.45f * Mathf.Clamp01(me.Blurry / 4f)); GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); }
            if (me.FlashBlind > 0f) { GUI.color = new Color(1f, 1f, 0.97f, Mathf.Clamp01(me.FlashBlind / 2.5f)); GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); }
            if (sim.InSmoke(me.Position)) { GUI.color = new Color(0.5f, 0.5f, 0.53f, 0.55f); GUI.DrawTexture(new Rect(0, 0, W, H), Texture2D.whiteTexture); }
            GUI.color = keep;
        }

        // ------------------------------------------------------------ slots

        internal Vector2 DemoHandScreenPoint()
        {
            Vector2 p = slotRects["hand0"].center * Scale;
            return new Vector2(p.x, Screen.height - p.y);
        }

        readonly Dictionary<string, Rect> slotRects = new Dictionary<string, Rect>();
        string hudDragFrom;
        Vector2 hudDragStart;
        bool hudDragging;

        /// <summary>Which hand slot is under the mouse (screen space), -1 if none — for drags that start in the world.</summary>
        public int HandSlotAtMouse()
        {
            Vector2 m = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
            for (int h = 0; h < 2; h++) { Rect r; if (slotRects.TryGetValue("hand" + h, out r) && r.Contains(m)) return h; }
            return -1;
        }

        const float DollW = 227f, DollH = 344f;

        /// <summary>The zone frames drawn in doll.png (the first holographic doll, 227 × 344 px), StationSim.Zones order.</summary>
        static readonly Rect[] DollZones =
        {
            Rect.MinMaxRect(84, 18, 146, 82), Rect.MinMaxRect(86, 88, 144, 162),
            Rect.MinMaxRect(17, 106, 71, 196), Rect.MinMaxRect(156, 106, 211, 196),
            Rect.MinMaxRect(63, 258, 112, 332), Rect.MinMaxRect(118, 258, 168, 332),
        };

        /// <summary>Where a click lands for each zone: the whole picture split in six, so no part is a small target. Below
        /// the hands it is all legs, halved down the middle (the legs' frames are the smallest in the picture).</summary>
        static readonly Rect[] DollHits =
        {
            Rect.MinMaxRect(60, 0, 170, 85), Rect.MinMaxRect(74, 85, 156, 200),
            Rect.MinMaxRect(0, 85, 74, 200), Rect.MinMaxRect(156, 85, 227, 200),
            Rect.MinMaxRect(0, 200, 113.5f, 344), Rect.MinMaxRect(113.5f, 200, 227, 344),
        };

        /// <summary>The zone under a point of doll.png (its hit areas; off the picture, the nearest one), so a click
        /// anywhere on the display picks something.</summary>
        static int DollZoneAt(Vector2 p)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < DollHits.Length; i++)
            {
                Rect z = DollHits[i];
                float dx = Mathf.Max(0f, Mathf.Max(z.xMin - p.x, p.x - z.xMax)), dy = Mathf.Max(0f, Mathf.Max(z.yMin - p.y, p.y - z.yMax));
                float d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // the doll's animation state: when the target changed, each limb's last damage and when it was last hurt
        int dollShownZone = -1;
        float dollPickedAt = -9f;
        readonly float[] dollLimbSeen = new float[6];
        readonly float[] dollHurtAt = { -9f, -9f, -9f, -9f, -9f, -9f };

        void Outline2(Rect r, Color c, float t)
        {
            theme.Fill(new Rect(r.x, r.y, r.width, t), c); theme.Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            theme.Fill(new Rect(r.x, r.y, t, r.height), c); theme.Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        /// <summary>Lock-on corner brackets round a frame, sliding in from <paramref name="gap"/> px out.</summary>
        void Brackets2(Rect r, Color c, float gap, float len)
        {
            r = new Rect(r.x - gap, r.y - gap, r.width + gap * 2f, r.height + gap * 2f);
            float t = 2f;
            theme.Fill(new Rect(r.x, r.y, len, t), c); theme.Fill(new Rect(r.x, r.y, t, len), c);
            theme.Fill(new Rect(r.xMax - len, r.y, len, t), c); theme.Fill(new Rect(r.xMax - t, r.y, t, len), c);
            theme.Fill(new Rect(r.x, r.yMax - t, len, t), c); theme.Fill(new Rect(r.x, r.yMax - len, t, len), c);
            theme.Fill(new Rect(r.xMax - len, r.yMax - t, len, t), c); theme.Fill(new Rect(r.xMax - t, r.yMax - len, t, len), c);
        }

        // the health scale's animation: the shown value follows the real one, the lost part lingers as a ghost
        float hpShown = -1f, hpGhost = -1f, hpGhostHold;

        /// <summary>The health scale on the vital plate (health_*.png, 146 × 157): ten cells that go out one by one from the
        /// top as health falls, the last one partly. A hit leaves a pale ghost of the lost cells that drains after a moment;
        /// healing fills up smoothly; a pulse runs up the lit cells at a heartbeat, faster and redder as health drops;
        /// near death the cells throb. The heart on the plate beats with it.</summary>
        void DrawHealthCells(Rect plate, float health, int stage)
        {
            float dt = Mathf.Min(0.1f, Time.unscaledDeltaTime);
            if (hpShown < 0f) { hpShown = health; hpGhost = health; }
            if (health < hpShown) { if (hpGhost < hpShown) hpGhost = hpShown; hpShown = health; hpGhostHold = 0.45f; }   // hit: the ghost stays at the old level
            else hpShown = Mathf.MoveTowards(hpShown, health, dt * 0.6f);                                               // heal: fills up
            if (hpGhostHold > 0f) hpGhostHold -= dt; else hpGhost = Mathf.MoveTowards(hpGhost, hpShown, dt * 0.5f);
            if (hpGhost < hpShown) hpGhost = hpShown;

            float k = plate.width / 146f;
            const int N = 10;
            float x = plate.x + 100f * k, w = 26f * k, top = plate.y + 58f * k, step = 82f * k / N, ch = step - 1.6f * k;
            Color col = health > 0.5f ? Color.Lerp(new Color(1f, 0.85f, 0.25f), new Color(0.35f, 1f, 0.45f), (health - 0.5f) / 0.5f)
                                      : Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(1f, 0.85f, 0.25f), Mathf.Clamp01(health / 0.5f));
            if (stage == 4) col = new Color(0.75f, 0.12f, 0.1f);
            float t = Time.unscaledTime;
            float bpm = Mathf.Lerp(150f, 70f, health);                       // the heart races as health drops
            float beat = Mathf.Repeat(t * bpm / 60f, 1f);
            float throb = stage >= 3 ? 0.65f + 0.35f * Mathf.Sin(t * 10f) : 1f;
            float lit = hpShown * N, ghost = hpGhost * N;
            for (int c = 0; c < N; c++)
            {
                Rect cell = new Rect(x, top + (N - 1 - c) * step, w, ch);   // cell 0 is the bottom one
                theme.Fill(cell, new Color(0f, 0f, 0f, 0.55f));
                Rect inner = new Rect(cell.x + 1f, cell.y + 1f, cell.width - 2f, cell.height - 2f);
                theme.Fill(inner, new Color(col.r * 0.12f, col.g * 0.12f, col.b * 0.12f, 0.9f));
                float g = Mathf.Clamp01(ghost - c);
                if (g > 0f) theme.Fill(new Rect(inner.x, inner.y, inner.width * g, inner.height), new Color(1f, 0.95f, 0.9f, 0.55f));
                float f = Mathf.Clamp01(lit - c);
                if (f <= 0f) continue;
                // the pulse: a bright band travelling up the lit cells once a beat
                float wave = Mathf.Clamp01(1f - Mathf.Abs(beat * (lit + 2f) - c - 0.5f) / 1.5f);
                Color cc = Color.Lerp(col, Color.white, wave * 0.45f);
                cc.a = throb;
                theme.Fill(new Rect(inner.x, inner.y, inner.width * f, inner.height), cc);
                theme.Fill(new Rect(inner.x, inner.y, inner.width * f, 1f), new Color(1f, 1f, 1f, 0.25f * throb));
            }
            // the heart on the plate glows with each beat
            float pulse = Mathf.Pow(1f - Mathf.Clamp01(beat * 4f), 2f) + 0.6f * Mathf.Pow(1f - Mathf.Clamp01(Mathf.Abs(beat - 0.28f) * 5f), 2f);
            if (stage < 4 && Event.current.type == EventType.Repaint)
            {
                Rect heart = new Rect(plate.x + 96f * k, plate.y + 20f * k, 36f * k, 32f * k);
                Texture2D glow = radialGlow ?? (radialGlow = RadialGlowTex());
                Color gk = GUI.color;
                GUI.color = new Color(col.r, col.g, col.b, 0.55f * Mathf.Clamp01(pulse));
                GUI.DrawTexture(new Rect(heart.x - heart.width * 0.4f, heart.y - heart.height * 0.4f, heart.width * 1.8f, heart.height * 1.8f), glow);
                GUI.color = gk;
            }
        }

        static Texture2D radialGlow;
        static Texture2D RadialGlowTex()
        {
            const int S = 64;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, false);
            t.wrapMode = TextureWrapMode.Clamp;
            Color[] px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(S * 0.5f, S * 0.5f)) / (S * 0.5f);
                    float a = Mathf.Clamp01(1f - d);
                    px[x + y * S] = new Color(1f, 1f, 1f, a * a);
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>Where ScaleMode.ScaleToFit puts a w × h picture inside r (centred, aspect kept).</summary>
        static Rect FitRect(Rect r, float w, float h)
        {
            float k = Mathf.Min(r.width / w, r.height / h);
            return new Rect(r.x + (r.width - w * k) * 0.5f, r.y + (r.height - h * k) * 0.5f, w * k, h * k);
        }

        string SlotAt(Vector2 m)
        {
            foreach (KeyValuePair<string, Rect> kv in slotRects) if (kv.Value.Contains(m)) return kv.Key;
            return null;
        }

        ItemEntity ItemInSlot(CrewMember me, string slot)
        {
            if (slot == null) return null;
            if (slot.StartsWith("hand")) return me.Hands[slot == "hand0" ? 0 : 1];
            if (slot.StartsWith("pack:")) { int i = int.Parse(slot.Substring(5)); return i < me.Backpack.Count ? me.Backpack[i] : null; }
            ItemEntity e;
            return me.Worn.TryGetValue(slot, out e) ? e : null;
        }

        /// <summary>BM MouseDrop between inventory slots: into a hand, onto a body slot, into the bag.</summary>
        string HudDrop(StationSim sim, CrewMember me, string from, string to)
        {
            ItemEntity e = ItemInSlot(me, from);
            if (e == null || to == null || to == from) return null;
            int keep = me.ActiveHand;
            if (to.StartsWith("hand"))
            {
                int h = to == "hand0" ? 0 : 1;
                if (me.Hands[h] != null) return "Эта рука занята.";
                if (from.StartsWith("hand")) { me.Hands[h] = e; me.Hands[1 - h] = null; me.ActiveHand = h; return null; }
                me.ActiveHand = h;
                string r = from.StartsWith("pack:") ? sim.TakeFromBackpack(me, e) : sim.TakeFromSlot(me, from);
                if (r != null) me.ActiveHand = keep;
                return r;
            }
            if (!from.StartsWith("hand")) return "Сначала возьмите в руку.";
            me.ActiveHand = from == "hand0" ? 0 : 1;
            string res;
            ItemEntity worn;
            if (to.StartsWith("pack:") || (to == "back" && me.Worn.TryGetValue("back", out worn) && worn != null && worn.Mod == null)) res = sim.StoreInBackpack(me);
            else res = sim.PutInSlot(me, to);
            if (res != null) me.ActiveHand = keep;
            return res;
        }

        void HudDragEvents(StationSim sim, CrewMember me)
        {
            Event ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0)
            {
                string s = SlotAt(ev.mousePosition);
                hudDragFrom = ItemInSlot(me, s) != null ? s : null;
                hudDragStart = ev.mousePosition;
                hudDragging = false;
            }
            else if (ev.type == EventType.MouseDrag && hudDragFrom != null && (ev.mousePosition - hudDragStart).magnitude > 8f) hudDragging = true;
            else if (ev.type == EventType.MouseUp && ev.button == 0)
            {
                if (hudDragging)
                {
                    string r = HudDrop(sim, me, hudDragFrom, SlotAt(ev.mousePosition));
                    if (r != null) Toast(r); else game.Sound.Click();
                    GUIUtility.hotControl = 0;
                    ev.Use();
                }
                hudDragFrom = null;
                hudDragging = false;
            }
        }

        /// <summary>The dragged item follows the cursor, a little see-through.</summary>
        void DrawDragItemGhost(CrewMember me)
        {
            ItemEntity e = hudDragging ? ItemInSlot(me, hudDragFrom) : game.DragItem != null && game.DragItemMoved ? game.DragItem : null;
            if (e == null || Event.current.type != EventType.Repaint) return;
            Vector2 m = Event.current.mousePosition;
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            theme.Sprite(new Rect(m.x - 20, m.y - 20, 40, 40), ContentDB.Instance.ItemSprite(e.Def));
            GUI.color = old;
            string over = SlotAt(m);
            if (over != null && slotRects.ContainsKey(over)) Outline(slotRects[over], UITheme.NeonCyan);
        }

        void DrawSlotBar(StationSim sim, CrewMember me)
        {
            if (HudArt) { DrawSlotBarArt(sim, me); return; }   // the BlueMoon HUD art (StationUI.BmHud.cs)
            if (Event.current.type == EventType.Layout) slotRects.Clear();
            HudDragEvents(sim, me);
            const float s = 54f, g = 5f;
            string[] bar = { "id", "belt", "back", "hand0", "hand1", "pocket_l", "pocket_r", "suit_storage" };
            float total = s + g + bar.Length * (s + g) + 18f;
            float free = (W - ClusterWidth - 20f) - (ChatRight + 12f);
            float x0 = ChatRight + 12f + Mathf.Max(0f, (free - total) * 0.5f);
            Rect box = UIKit.HudPanel("hotbar", new Rect(x0, H - s - 26f, total, s + 18f), W, H, "Руки и снаряжение");
            theme.Box(box);
            Block(box);
            float x = box.x + 9f, y = box.y + 9f;

            // Wardrobe toggle and the unfolded body slots (2 × 4) above it.
            Rect toggle = new Rect(x, y, s, s);
            theme.BoxLight(toggle);
            GUI.Label(new Rect(toggle.x, toggle.y + 8, s, 20), showWardrobe ? "▼" : "▲", theme.Center);
            GUI.Label(new Rect(toggle.x, toggle.y + 30, s, 16), UITheme.Colored("одежда", UITheme.Dim), Mini(theme.Center));
            if (GUI.Button(toggle, "", GUIStyle.none)) showWardrobe = !showWardrobe;
            if (showWardrobe)
            {
                Rect wr = new Rect(0f, 0f, 2 * (s + g) + 6f, 4 * (s + g) + 8f);
                wr.x = box.x - wr.width - 6f;
                wr.y = box.yMax - wr.height;
                if (wr.x < ChatRight + 4f) { wr.x = ChatRight + 4f; wr.y = box.y - wr.height - 6f; }
                theme.Box(wr);
                Block(wr);
                for (int i = 0; i < StationSim.BodySlots.Length; i++)
                {
                    Rect r = new Rect(wr.x + 4f + (i % 2) * (s + g), wr.y + 4f + (i / 2) * (s + g), s, s);
                    DrawEquipSlot(sim, me, StationSim.BodySlots[i], r);
                }
            }
            x += s + g + 8f;

            foreach (string slot in bar)
            {
                Rect r = new Rect(x, y, s, s);
                slotRects[slot] = r;
                if (slot.StartsWith("hand"))
                {
                    int h = slot == "hand0" ? 0 : 1;
                    SlotBox(r, me.Hands[h], h == me.ActiveHand ? UITheme.Teal : UITheme.Line, h == 0 ? "Л" : "П");
                    ItemEntity hi = me.Hands[h];
                    if (hi != null && (StationSim.IsBallistic(hi) || hi.Def.kind == "ammo"))
                        GUI.Label(new Rect(r.x, r.yMax - 15, r.width - 3, 14), UITheme.Colored(StationSim.IsBallistic(hi) && !hi.Def.internalMag && !hi.HasMag ? "—" : hi.Rounds.ToString(), hi.Rounds > 0 ? UITheme.Amber : UITheme.Red), theme.Right);
                    else if (hi != null && hi.Def.volume > 0f)
                        GUI.Label(new Rect(r.x, r.yMax - 15, r.width - 3, 14), UITheme.Colored(Mathf.RoundToInt(hi.Units) + "/" + Mathf.RoundToInt(hi.Def.volume), hi.Units > 0f ? UITheme.Teal : UITheme.Dim), theme.Right);
                    else if (hi != null && hi.Amount > 1)
                        GUI.Label(new Rect(r.x, r.yMax - 15, r.width - 3, 14), UITheme.Colored(hi.Amount.ToString(), UITheme.Text), theme.Right);
                    if (h == me.ActiveHand) theme.Fill(new Rect(r.x, r.y, r.width, 2), UITheme.Teal);
                    if (GUI.Button(r, "", GUIStyle.none))
                    {
                        if (Event.current.button == 1 && me.Hands[h] != null) Toast(StationSim.ItemName(me.Hands[h]) + (string.IsNullOrEmpty(me.Hands[h].Def.desc) ? "" : " — " + me.Hands[h].Def.desc));
                        else if (h == me.ActiveHand && me.Hands[h] != null) game.UseHeld();
                        else if (hi != null && StationSim.IsPda(hi.Def) && me.HeldItem?.Def.kind == "id")
                            Toast(sim.InsertId(me, hi, me.HeldItem));
                        else if (me.Hands[h] != null && me.HeldItem != null && me.Hands[h].Def.storage > 0 && me.HeldItem.Def.volume <= 0f)
                        { string sr = sim.PutInStorage(me, me.Hands[h]); Toast(sr ?? ("Положено в " + me.Hands[h].Def.name + ".")); }   // BM attackby on a held box: the item goes in
                        else if (me.Hands[h] != null && me.HeldItem != null && sim.ModUse(me, me.HeldItem, me.Hands[h]) != null)
                        { string mr = sim.ModUse(me, me.HeldItem, me.Hands[h]); if (!string.IsNullOrEmpty(mr)) Toast(mr); game.Sound.Click(); }   // the active hand's item used on the other hand's (attackby)
                        else me.ActiveHand = h;
                    }
                    if (h == 0)
                    {
                        Rect swap = new Rect(r.xMax - 10f, r.y - 20f, 22f, 18f);
                        if (GUI.Button(swap, "⇄", theme.ButtonGhost)) me.ActiveHand = 1 - me.ActiveHand;
                    }
                }
                else DrawEquipSlot(sim, me, slot, r);
                x += s + g;
            }
            if (showPack) DrawPackStrip(sim, me, box);
        }

        void DrawEquipSlot(StationSim sim, CrewMember me, string slot, Rect r)
        {
            ItemEntity e;
            me.Worn.TryGetValue(slot, out e);
            slotRects[slot] = r;
            bool fits = e == null && me.HeldItem != null && sim.Fits(me, me.HeldItem, slot);
            SlotBox(r, e, fits ? UITheme.Green : UITheme.Line, StationSim.SlotName(slot));
            if (slot == "back" && e != null) GUI.Label(new Rect(r.x, r.y + 2, r.width - 4, 14), UITheme.Colored(e.Mod != null ? "MOD" : me.Backpack.Count + "/" + StationSim.BackCapacity(me), e.Mod != null ? UITheme.Teal : UITheme.Dim), Mini(theme.Right));
            if (r.Contains(Event.current.mousePosition) && e != null) tip = StationSim.ItemName(e);
            if (!GUI.Button(r, "", GUIStyle.none)) return;
            if (Event.current.button == 1) { if (e != null) Toast(StationSim.ItemName(e) + (string.IsNullOrEmpty(e.Def.desc) ? "" : " — " + e.Def.desc)); return; }
            string res = null;
            if (slot == "back" && e != null && me.HeldItem == null && (Event.current.control || Event.current.alt))
                res = sim.TakeFromSlot(me, slot);   // ctrl / alt + click: take the bag or the MOD off the back
            else if (slot == "back" && e != null)
            {
                // The bag: an item in hand goes in (on a MOD: tools, modules and the cell work its panel), an empty hand opens it.
                if (me.HeldItem != null) res = e.Mod != null ? (sim.ModUse(me, me.HeldItem, e) ?? sim.StoreInBackpack(me)) : sim.StoreInBackpack(me);
                else if (e.Mod != null) ShowMod = !ShowMod;
                else showPack = !showPack;
            }
            else if (me.HeldItem != null) res = e == null ? sim.PutInSlot(me, slot) : "Слот занят.";
            else if (e != null) res = sim.TakeFromSlot(me, slot);
            if (res != null) Toast(res); else game.Sound.Click();
        }

        void DrawPackStrip(StationSim sim, CrewMember me, Rect bar)
        {
            const float s = 46f, g = 4f;
            Rect r = new Rect(bar.x + 70f, bar.y - s - 18f, 12 * (s + g) + 12f, s + 12f);
            theme.Box(r);
            Block(r);
            for (int i = 0; i < 12; i++)
            {
                Rect c = new Rect(r.x + 6f + i * (s + g), r.y + 6f, s, s);
                slotRects["pack:" + i] = c;
                ItemEntity e = i < me.Backpack.Count ? me.Backpack[i] : null;
                SlotBox(c, e, UITheme.Line, "");
                if (c.Contains(Event.current.mousePosition) && e != null) tip = StationSim.ItemName(e);
                if (!GUI.Button(c, "", GUIStyle.none)) continue;
                string res = e != null ? sim.TakeFromBackpack(me, e) : sim.StoreInBackpack(me);
                if (res != null) Toast(res); else game.Sound.Click();
            }
        }

        // ------------------------------------------------------------ right cluster

        void DrawCluster(StationSim sim, CrewMember me)
        {
            Rect r = UIKit.HudPanel("cluster", new Rect(W - ClusterWidth - 10f, H - 296f, ClusterWidth, 286f), W, H, "Намерение, цель, тело");
            theme.Box(r);
            Block(r);

            // Intents 2 × 2
            const float it = 62f;
            for (int i = 0; i < 4; i++)
            {
                Rect c = new Rect(r.x + 10f + (i % 2) * (it + 6f), r.y + 10f + (i / 2) * (it + 6f), it, it);
                Texture2D tx = Tex(IntentIcons[i]);
                if (tx != null) GUI.DrawTexture(c, tx, ScaleMode.ScaleToFit);
                bool on = me.Intent == i;
                if (!on) theme.Fill(new Rect(c.x + 3f, c.y + 3f, c.width - 6f, c.height - 6f), new Color(0.07f, 0.08f, 0.09f, 0.55f));
                else { theme.Fill(new Rect(c.x - 2, c.yMax + 1, c.width + 4, 3), IntentColors[i]); }
                if (c.Contains(Event.current.mousePosition)) tip = (i + 1) + " — " + StationSim.IntentNames[i];
                if (GUI.Button(c, "", GUIStyle.none)) game.SetIntent(i);
            }

            if (game.CombatMode)
            {
                Rect cf = new Rect(r.x + 6f, r.y + 6f, 2 * it + 14f, 2 * it + 14f);
                Outline(cf, new Color(1f, 0.25f, 0.2f, 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 6f)));
                GUI.Label(new Rect(r.x + 8f, r.y + 2 * it + 18f, 2 * it + 12f, 16f), UITheme.Colored("БОЕВОЙ РЕЖИМ", UITheme.Red), Mini(theme.Center));
            }

            // Body-zone selector: the first holographic doll (doll.png, retoned), alive. A scan line runs down the
            // figure; the chosen zone's frame glows amber and lock-on brackets slide in when it changes; the zone under the
            // pointer lights up; a hurt limb flashes red and stays tinted by its damage; a bleeding one pulses; a lost one is
            // crossed out. A click anywhere on the display picks the nearest zone.
            Rect doll = new Rect(r.x + 148f, r.y + 8f, 152f, 146f);
            UIKit.Draw9(doll, UIKit.Field, 6f);
            Rect pic = FitRect(new Rect(doll.x + 3f, doll.y + 3f, doll.width - 6f, doll.height - 6f), DollW, DollH);
            Texture2D dt = Tex("doll");
            float now = Time.unscaledTime;
            if (dt != null)
            {
                Color dk = GUI.color;
                float flicker = Mathf.PerlinNoise(now * 3f, 0.37f) > 0.92f ? 0.82f : 1f;   // the hologram now and then flickers
                GUI.color = new Color(dk.r, dk.g, dk.b, dk.a * flicker);
                GUI.DrawTexture(pic, dt, ScaleMode.StretchToFill);
                GUI.color = dk;
            }
            Vector2 dm = Event.current.mousePosition;
            int hover = doll.Contains(dm) ? DollZoneAt(new Vector2((dm.x - pic.x) / pic.width * DollW, (dm.y - pic.y) / pic.height * DollH)) : -1;
            int chosen = System.Array.IndexOf(StationSim.Zones, me.Zone);
            if (chosen != dollShownZone) { dollShownZone = chosen; dollPickedAt = now; }
            System.Func<int, Rect> zoneRect = zi => new Rect(pic.x + DollZones[zi].x / DollW * pic.width, pic.y + DollZones[zi].y / DollH * pic.height,
                                                             DollZones[zi].width / DollW * pic.width, DollZones[zi].height / DollH * pic.height);
            for (int i = 0; i < StationSim.Zones.Length; i++)
            {
                Rect zr = zoneRect(i);
                if (me.Limb[i] > dollLimbSeen[i] + 0.5f) dollHurtAt[i] = now;   // a fresh hit
                dollLimbSeen[i] = me.Limb[i];
                if (me.LimbMissing[i])
                {
                    theme.Fill(zr, new Color(0f, 0f, 0f, 0.6f));
                    theme.Fill(new Rect(zr.x + 2f, zr.center.y - 1f, zr.width - 4f, 2f), new Color(Enamel.Red.r, Enamel.Red.g, Enamel.Red.b, 0.9f));
                    continue;
                }
                float hurt = Mathf.Clamp01(me.Limb[i] / 50f);
                float flash = Mathf.Clamp01(1f - (now - dollHurtAt[i]) / 0.5f);
                float bleed = me.Bleed[i] > 0f ? 0.5f + 0.5f * Mathf.Sin(now * 6f) : 0f;
                float red = Mathf.Max(hurt * 0.32f, Mathf.Max(flash * 0.6f, bleed * 0.4f));
                if (red > 0.01f) theme.Fill(zr, new Color(1f, 0.15f, 0.1f, red));
                if (StationSim.Prosthetic(me, i)) theme.Fill(new Rect(zr.x + 2f, zr.yMax - 4f, zr.width - 4f, 2f), new Color(0.7f, 0.75f, 0.82f, 0.8f));   // plating
                if (i == chosen)
                {
                    float glow = 0.16f + 0.08f * Mathf.Sin(now * 3.2f);
                    theme.Fill(zr, new Color(Enamel.Amber.r, Enamel.Amber.g, Enamel.Amber.b, glow));
                    Outline2(zr, new Color(Enamel.Amber.r, Enamel.Amber.g, Enamel.Amber.b, 0.75f + 0.25f * Mathf.Sin(now * 3.2f)), 1.5f);
                    float lockT = Mathf.Clamp01((now - dollPickedAt) / 0.22f);
                    float ease = 1f - (1f - lockT) * (1f - lockT);
                    Brackets2(zr, new Color(1f, 0.92f, 0.7f, 0.5f + 0.5f * ease), 2f + (1f - ease) * 10f, 5f);
                }
                else if (i == hover)
                {
                    // the whole area that takes the click, faintly, and the zone's frame
                    Rect hz = new Rect(pic.x + DollHits[i].x / DollW * pic.width, pic.y + DollHits[i].y / DollH * pic.height, DollHits[i].width / DollW * pic.width, DollHits[i].height / DollH * pic.height);
                    theme.Fill(hz, new Color(Enamel.Ivory.r, Enamel.Ivory.g, Enamel.Ivory.b, 0.06f));
                    Outline2(zr, new Color(Enamel.Ivory.r, Enamel.Ivory.g, Enamel.Ivory.b, 0.7f), 1f);
                }
            }
            // the scan line: a soft cyan band sweeping down the figure every few seconds
            float scan = Mathf.Repeat(now / 3.2f, 1f);
            if (scan < 0.75f)
            {
                float sy2 = pic.y + pic.height * (scan / 0.75f);
                for (int sb = 0; sb < 6; sb++) theme.Fill(new Rect(pic.x + 2f, sy2 - sb * 1.5f, pic.width - 4f, 1.5f), new Color(0.55f, 0.95f, 1f, 0.16f * (1f - sb / 6f)));
            }
            GUI.Label(new Rect(doll.x + 6f, doll.yMax - 20f, doll.width - 12f, 16f), UITheme.Colored(StationSim.ZoneName(me.Zone), Enamel.Amber), Mini(theme.Label));
            if (hover >= 0)
            {
                tip = "Цель: " + StationSim.ZoneName(StationSim.Zones[hover]) + (me.Bleed[hover] > 0f ? " — кровотечение" : "") + (me.Limb[hover] >= 1f ? " · урон " + Mathf.RoundToInt(me.Limb[hover]) : "");
                if (GUI.Button(doll, "", GUIStyle.none)) { me.Zone = StationSim.Zones[hover]; game.Sound.Click(); }
            }

            // Status column
            float sx = r.xMax - 92f, sy = r.y + 10f;
            float health = Mathf.Clamp01(me.Health / 100f);
            int stage = me.Dead || me.Critical ? 4 : health > 0.85f ? 0 : health > 0.6f ? 1 : health > 0.35f ? 2 : 3;
            Rect hr = new Rect(sx, sy, 82f, 82f);
            Texture2D ht = Tex("health_" + stage);
            if (ht != null)
            {
                Color old = GUI.color;
                if (stage >= 3) GUI.color = new Color(1f, 1f, 1f, 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * (stage == 4 ? 9f : 5f)));
                GUI.DrawTexture(hr, ht, ScaleMode.ScaleToFit);
                GUI.color = old;
                DrawHealthCells(FitRect(hr, ht.width, ht.height), me.Dead || me.Critical ? 0f : health, stage);
            }
            if (hr.Contains(Event.current.mousePosition)) tip = me.Dead ? "Мертвы" : me.Critical ? "Критическое состояние" : "Здоровье " + Mathf.RoundToInt(health * 100f) + "%";
            if (GUI.Button(hr, "", GUIStyle.none)) Toast(sim.HealthScan(me));
            sy += 88f;
            StatusBar(new Rect(sx - 4f, sy, 86f, 20f), "ic_run", 1f - Mathf.Clamp01(me.StaminaLoss / 100f), new Color(0.35f, 0.75f, 1f), "Выносливость");
            StatusBar(new Rect(sx - 4f, sy + 24f, 86f, 20f), "hunger", 1f - me.Hunger / 100f, UITheme.Amber, "Сытость");
            StatusBar(new Rect(sx - 4f, sy + 48f, 86f, 20f), "thirst", 1f - me.Thirst / 100f, new Color(0.3f, 0.6f, 1f), "Вода");
            StatusBar(new Rect(sx - 4f, sy + 72f, 86f, 20f), "ic_brain", me.Mood / 100f, new Color(0.7f, 0.45f, 1f), "Настроение");
            StatusBar(new Rect(sx - 4f, sy + 96f, 86f, 20f), "blood", (me.BloodVolume - StationSim.BloodDeath) / (StationSim.BloodNormal - StationSim.BloodDeath), new Color(0.85f, 0.12f, 0.15f), "Кровь");

            // Action buttons
            float bx = r.x + 10f, by = r.y + 160f, bw = 92f, bh = 26f;
            string[] labels = { "Сопрот. (R)", me.Resting ? "Встать (B)" : "Лечь (B)", "Бросить (Q)", game.ThrowMode ? "● Кинуть (G)" : "Кинуть (G)", me.Walking ? "Шаг (Shift)" : "Бег (Shift)", game.CombatMode ? "● Бой (C)" : "Бой (C)" };
            for (int i = 0; i < 6; i++)
            {
                Rect b = new Rect(bx + (i % 3) * (bw + 4f), by + (i / 3) * (bh + 4f), bw, bh);
                GUIStyle st = (i == 0 && (me.GrabbedBy != null || me.Cuffed)) || (i == 3 && game.ThrowMode) || (i == 5 && game.CombatMode) ? theme.ButtonDanger : theme.Button;
                if (!GUI.Button(b, labels[i], st)) continue;
                switch (i)
                {
                    case 0: game.Resist(); break;
                    case 1: game.ToggleRest(); break;
                    case 2: game.DropOrRelease(); break;
                    case 3: game.ToggleThrow(); break;
                    case 4: me.Walking = !me.Walking; break;
                    case 5: game.ToggleCombat(); break;
                }
            }
            // Conditions line
            List<string> cond = new List<string>();
            if (me.StamCrit > 0f) cond.Add(UITheme.Colored("Обессилен " + Mathf.CeilToInt(me.StamCrit) + " с", UITheme.Red));
            if (me.Knockdown > 0f) cond.Add(UITheme.Colored("Сбит с ног", UITheme.Amber));
            if (me.GrabbedBy != null) cond.Add(UITheme.Colored(me.GrabbedBy.GrabLevel >= 3 ? "Вас душат!" : "Вас схватили", UITheme.Red));
            if (me.Grabbing != null) cond.Add(UITheme.Colored((me.GrabLevel >= 3 ? "Душите " : me.GrabLevel == 2 ? "Крепко держите " : "Держите ") + me.Grabbing.FirstName, UITheme.Amber));
            if (me.Cuffed) cond.Add(UITheme.Colored("В наручниках", UITheme.Amber));
            if (me.Fractured) cond.Add(UITheme.Colored("Сломаны рёбра", UITheme.Red));
            if (me.BrokenArm[0] || me.BrokenArm[1]) cond.Add(UITheme.Colored("Перелом руки", UITheme.Red));
            if (me.BleedTotal > 0f) cond.Add(UITheme.Colored("Кровотечение (" + StationSim.BleedLevel(me.BleedTotal) + ")", UITheme.Red));
            if (me.BloodVolume < StationSim.BloodOkay) cond.Add(UITheme.Colored(me.BloodVolume < StationSim.BloodBad ? "Сильная кровопотеря" : "Головокружение", UITheme.Red));
            if (StationSim.Pulling(me)) cond.Add(UITheme.Colored("Тащите: Ctrl+ЛКМ рядом — подвинуть, Alt+ЛКМ — повернуть, Del — отпустить", UITheme.Teal));
            if (me.BrigTimer > 0f) cond.Add(UITheme.Colored("Срок " + Mathf.CeilToInt(me.BrigTimer) + " с", UITheme.Amber));
            if (me.BodySprite == "mech_ripley") cond.Add(UITheme.Colored("«Рипли» " + Mathf.RoundToInt(me.MechIntegrity / StationSim.MechMax * 100f) + "% · груз " + me.MechCargo.Count + "/15", UITheme.Teal));
            int ai = sim.BreathCell(me.Cell);
            float pressure = sim.Atmos.Pressure(ai), o2 = sim.Atmos.PartialO2(ai);
            if (me.InTransit)
            {
                // in a shuttle between docks: the air is the shuttle's, not the empty dock's
                ShuttleCraft ride = me.Riding >= 0 && me.Riding < sim.Shuttles.Count ? sim.Shuttles[me.Riding] : null;
                // coming in: where this end is; leaving: where its other end is
                ShuttleCraft end = ride == null ? null : ride.Mode == ShuttleMode.Arriving ? ride : ride.Pair;
                string dest = end == null ? "" : end.Info.home ? "станцию" : end.Kind == "mining_common" ? "Лаваленд" : "ЦентКом";
                cond.Add(UITheme.Colored(ride == null ? "Блюспейс-переход · шаттл прибытия" : "На борту: " + ride.Name.ToLowerInvariant() + " · курс на " + dest, UITheme.Teal));
            }
            else if (pressure < 60f) cond.Add(UITheme.Colored("Давление " + pressure.ToString("0") + " кПа", UITheme.Red));
            else if (o2 < 16f) cond.Add(UITheme.Colored("Мало кислорода", UITheme.Red));
            GUI.Label(new Rect(r.x + 10f, by + 2 * (bh + 4f) + 2f, r.width - 20f, 40f), cond.Count > 0 ? string.Join("  ·  ", cond.ToArray()) : UITheme.Colored(pressure.ToString("0") + " кПа · O2 " + o2.ToString("0") + " · " + (sim.Atmos.Temp[ai] - 273.15f).ToString("0") + "°C", UITheme.Dim), theme.Small);
        }

        void StatusBar(Rect r, string icon, float value, Color color, string name)
        {
            Texture2D t = Tex(icon);
            if (t != null) GUI.DrawTexture(new Rect(r.x, r.y, r.height, r.height), t, ScaleMode.ScaleToFit);
            value = Mathf.Clamp01(value);
            theme.Bar(new Rect(r.x + r.height + 4f, r.y + r.height * 0.5f - 3f, r.width - r.height - 4f, 6f), value, value < 0.25f ? UITheme.Red : color);
            if (r.Contains(Event.current.mousePosition)) tip = name + " " + Mathf.RoundToInt(value * 100f) + "%";
            if (GUI.Button(r, "", GUIStyle.none)) { statusPanel = statusPanel == name ? null : name; game.Sound.Click(); }
        }

        string statusPanel;

        /// <summary>A click on a status icon: how the character feels, in their own words (BM mood screen).</summary>
        void DrawStatusPanel(StationSim sim, CrewMember me)
        {
            if (statusPanel == null) return;
            List<string> lines = new List<string>();
            float m = me.Mood;
            string mood = m > 80f ? "Я чувствую себя прекрасно!" : m > 60f ? "Я в порядке." : m > 40f ? "Так себе денёк." : m > 25f ? "Я чувствую себя паршиво." : m > 10f ? "Я чувствую себя ужасно…" : "Я хочу умереть.";
            lines.Add("<b>Моё состояние:</b> " + UITheme.Colored(mood, m > 40f ? UITheme.Green : m > 25f ? UITheme.Amber : UITheme.Red));
            if (me.Hunger > 70f) lines.Add(UITheme.Colored("Я так хочу есть…", UITheme.Red));
            else if (me.Hunger > 40f) lines.Add(UITheme.Colored("Неплохо бы перекусить.", UITheme.Amber));
            if (me.Thirst > 70f) lines.Add(UITheme.Colored("Я так хочу пить…", UITheme.Red));
            else if (me.Thirst > 40f) lines.Add(UITheme.Colored("Пересохло в горле.", UITheme.Amber));
            if (me.Fatigue > 70f) lines.Add(UITheme.Colored("Глаза слипаются.", UITheme.Amber));
            if (me.Boredom > 70f) lines.Add(UITheme.Colored("Скукотища.", UITheme.Amber));
            if (me.StaminaLoss > 50f) lines.Add(UITheme.Colored("Я выдохся, нужно перевести дух.", UITheme.Amber));
            if (me.Damage > 30f) lines.Add(UITheme.Colored("Всё тело болит.", UITheme.Red));
            if (me.BleedTotal > 0f) lines.Add(UITheme.Colored("Я истекаю кровью!", UITheme.Red));
            if (me.BloodVolume < StationSim.BloodOkay) lines.Add(UITheme.Colored("Кружится голова…", UITheme.Red));
            for (int z = 2; z < 6; z++) if (me.LimbMissing[z]) lines.Add(UITheme.Colored("Нет конечности: " + StationSim.LimbNames[z] + ".", UITheme.Red));
            if (StationSim.HeartStopped(me)) lines.Add(UITheme.Colored("Сердце не бьётся!", UITheme.Red));
            if (me.Organ[StationSim.Liver] > 50f || me.OrganMissing[StationSim.Liver]) lines.Add(UITheme.Colored("Ноет правый бок.", UITheme.Amber));
            if (me.Organ[StationSim.Lungs] > 50f || me.OrganMissing[StationSim.Lungs]) lines.Add(UITheme.Colored("Не могу отдышаться.", UITheme.Amber));
            if (me.Organ[StationSim.Brain] > 40f) lines.Add(UITheme.Colored("Голова раскалывается, мысли путаются.", UITheme.Amber));
            if (StationSim.Blind(me)) lines.Add(UITheme.Colored("Я ничего не вижу!", UITheme.Red));
            if (me.Alcohol > 60f) lines.Add(UITheme.Colored("Я пьян в стельку.", UITheme.Amber));
            else if (me.Alcohol > 25f) lines.Add("Я навеселе.");
            if (me.Nausea > 50f) lines.Add(UITheme.Colored("Меня тошнит.", UITheme.Amber));
            if (me.BrokenArm[0] || me.BrokenArm[1]) lines.Add(UITheme.Colored("Рука сломана — пальцы не слушаются.", UITheme.Red));
            if (me.Profile != null && me.Profile.quirks != null)
                foreach (string q in me.Profile.quirks)
                {
                    QuirkDef qd = ContentDB.Instance.Quirk(q);
                    if (qd != null) lines.Add(UITheme.Colored("Особенность: " + qd.name, UITheme.Dim));
                }
            lines.Add(UITheme.Colored("Сытость " + Mathf.RoundToInt(100f - me.Hunger) + "% · вода " + Mathf.RoundToInt(100f - me.Thirst) + "% · выносливость " + Mathf.RoundToInt(100f - Mathf.Min(100f, me.StaminaLoss)) + "% · кровь " + Mathf.RoundToInt(me.BloodVolume / StationSim.BloodNormal * 100f) + "% (" + me.BloodType + ")", UITheme.Dim));
            foreach (ItemEntity held in me.Hands)
                if (held != null && StationSim.IsCrewPinpointer(held.Def) && held.On) { string pin = sim.PinpointerReadout(me, held); if (pin != null) lines.Add(UITheme.Colored("Пинпоинтер: " + pin, UITheme.Amber)); }
            float h = 34f + lines.Count * 20f;
            Rect r = new Rect(W - ClusterWidth - 10f, H - 296f - h - 8f, ClusterWidth, h);
            theme.Box(r);
            Block(r);
            float y = r.y + 8f;
            foreach (string l in lines) { GUI.Label(new Rect(r.x + 10f, y, r.width - 20f, 20f), l, theme.Small); y += 20f; }
            if (GUI.Button(new Rect(r.xMax - 30f, r.y + 4f, 24f, 20f), "×", theme.ButtonGhost)) statusPanel = null;
        }

        void Outline(Rect r, Color c)
        {
            theme.Fill(new Rect(r.x, r.y, r.width, 1), c);
            theme.Fill(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            theme.Fill(new Rect(r.x, r.y, 1, r.height), c);
            theme.Fill(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }

        // ------------------------------------------------------------ damage overlay

        /// <summary>Red edges when hurt (stronger near crit), darker when suffocating — BM damage overlays.</summary>
        void DrawVignette(CrewMember me)
        {
            if (vignette == null)
            {
                const int S = 128;
                vignette = new Texture2D(S, S, TextureFormat.RGBA32, false);
                Color32[] px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = (x - S * 0.5f) / (S * 0.5f), dy = (y - S * 0.5f) / (S * 0.5f);
                        float d = Mathf.Clamp01((Mathf.Sqrt(dx * dx + dy * dy) - 0.55f) / 0.6f);
                        px[x + y * S] = new Color32(255, 255, 255, (byte)(d * d * 255));
                    }
                vignette.SetPixels32(px);
                vignette.Apply();
                vignette.wrapMode = TextureWrapMode.Clamp;
            }
            float hurt = Mathf.Clamp01((me.Brute + me.Burn - 25f) / 75f);
            if (me.Critical || me.Dead) hurt = 1f;
            float oxy = Mathf.Clamp01(me.Oxy / 60f);
            Color old = GUI.color;
            if (hurt > 0f)
            {
                GUI.color = new Color(0.75f, 0.02f, 0.02f, hurt * (0.65f + 0.15f * Mathf.Sin(Time.unscaledTime * 3f)));
                GUI.DrawTexture(new Rect(0, 0, W, H), vignette, ScaleMode.StretchToFill);
            }
            if (oxy > 0f)
            {
                GUI.color = new Color(0f, 0f, 0.02f, oxy * 0.85f);
                GUI.DrawTexture(new Rect(0, 0, W, H), vignette, ScaleMode.StretchToFill);
            }
            GUI.color = old;
        }

        // ------------------------------------------------------------ chooser

        public void OpenChooser(Int2 cell, List<ItemEntity> items, Machine m)
        {
            chooserItems = new List<ItemEntity>(items);
            chooserMachine = StationSim.IsRoomAtmosDevice(m) ? null : m;
            chooserAt = new Vector2(Input.mousePosition.x / Scale, (Screen.height - Input.mousePosition.y) / Scale);
        }

        void DrawChooser(StationSim sim, CrewMember me)
        {
            int n = chooserItems.Count + (chooserMachine != null ? 1 : 0);
            float h = 34f + n * 32f;
            Rect r = new Rect(Mathf.Min(chooserAt.x + 12f, W - 300f), Mathf.Min(chooserAt.y, H - h - 10f), 280f, h);
            theme.Box(r);
            Block(r);
            GUI.Label(new Rect(r.x + 10f, r.y + 6f, 260f, 20f), "<b>Что взять?</b>", theme.Small);
            float y = r.y + 30f;
            if (chooserMachine != null)
            {
                if (GUI.Button(new Rect(r.x + 6f, y, 268f, 28f), chooserMachine.Name, theme.Button)) { Machine m = chooserMachine; chooserItems = null; game.UseMachine(m); return; }
                y += 32f;
            }
            foreach (ItemEntity e in chooserItems)
            {
                Rect b = new Rect(r.x + 6f, y, 268f, 28f);
                if (GUI.Button(b, "      " + e.Def.name, theme.Button)) { chooserItems = null; game.ClickItem(e); return; }
                theme.Sprite(new Rect(b.x + 4f, b.y + 2f, 24f, 24f), ContentDB.Instance.ItemSprite(e.Def));
                y += 32f;
            }
            Event ev = Event.current;
            if (ev.type == EventType.MouseDown && !r.Contains(ev.mousePosition)) { chooserItems = null; ev.Use(); }
        }
    }
}
