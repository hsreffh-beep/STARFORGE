using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// SS13 click modifiers and the finer input: what is under the cursor by its drawn sprite (not just the tile),
    /// ctrl + click to pull, alt + right click for the alternate action, shift to walk, C for combat mode (face the
    /// cursor), the mouse wheel to pick the body zone, guns that fire at the cursor in any intent, airlock tools.
    /// </summary>
    public partial class StationGame
    {
        public class PickResult
        {
            public CrewMember Crew;
            public ItemEntity Item;
            public Machine Machine;
            public int Object = -1;
            public DoorState Door;
            public LightSource Lamp;
            public Creature Creature;   // an animal or its body
            public string Name;
        }

        /// <summary>The topmost thing whose sprite covers the point: people, then items, then objects by layer, then doors.</summary>
        public PickResult Pick(Vector2 w)
        {
            PickResult r = PickAny(w);
            // fog of war: what this player cannot see cannot be pointed at (hover names, clicks, the right-click menu).
            // A network client's cursor (GIn.V) is judged by that client, not by the host's fog.
            if (GIn.V == null && (!FogOfWar.Visible(w) || (r.Crew != null && r.Crew != Sim.Player && !FogOfWar.Visible(r.Crew.Position))
                || (r.Item != null && !FogOfWar.Visible(r.Item.Pos)) || (r.Machine != null && !FogOfWar.Visible(r.Machine.Center))))
                return new PickResult();
            return r;
        }

        PickResult PickAny(Vector2 w)
        {
            PickResult r = new PickResult();
            r.Crew = Picking.CrewAt(Sim, w);
            if (r.Crew != null) { r.Name = r.Crew.Name; return r; }
            // animals, slimes, monkeys — and their bodies: named under the cursor, pulled with ctrl + click
            Creature cr = Sim.CreatureAt(w + new Vector2(0f, 0.15f), 0.5f);
            if (cr != null && (GIn.V != null || FogOfWar.Visible(cr.Position))) { r.Creature = cr; r.Name = cr.Name + (cr.Dead ? " (мёртв)" : ""); return r; }
            int cx = Mathf.FloorToInt(w.x), cy = Mathf.FloorToInt(w.y);
            for (int dy = 1; dy >= -1 && r.Item == null; dy--)
                for (int dx = -1; dx <= 1 && r.Item == null; dx++)
                {
                    List<ItemEntity> l = Sim.ItemsAt(new Int2(cx + dx, cy + dy));
                    if (l == null) continue;
                    for (int i = l.Count - 1; i >= 0; i--)
                        if (Picking.ItemOpaque(l[i], w)) { r.Item = l[i]; break; }   // only on the item's own pixels
                }
            if (r.Item != null) { r.Name = StationSim.ItemName(r.Item); return r; }
            // Prefer a fixture's own tile when opaque pixels of neighboring objects overlap.
            float best = float.NegativeInfinity;
            bool bestOnTile = false;
            StationFile f = Sim.Map.File;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    foreach (int k in Sim.Map.ObjectsAt(cx + dx, cy + dy))
                    {
                        if (Sim.Map.Removed[k] || Sim.IsDragged(k) || Sim.Map.Away(cx + dx, cy + dy)) continue;
                        StationObject o = f.objects[k];
                        if (o.kind == "decal" || o.kind == "lattice" || !atlas.Valid(o.s)) continue;
                        if (!Picking.ObjectOpaque(atlas, o, w)) continue;
                        bool wallFixture = Sim.WallMounted(o) || (o.type != null &&
                            o.type.StartsWith("/obj/machinery/light") && !o.type.StartsWith("/obj/machinery/light/floor"));
                        bool onTile = dx == 0 && dy == 0 && !wallFixture;
                        if (r.Object >= 0 && (onTile == bestOnTile ? o.layer <= best : !onTile)) continue;
                        bestOnTile = onTile;
                        best = o.layer;
                        r.Object = k;
                    }
            if (r.Object >= 0)
            {
                // several machines can share a tile (a portable pump on its connector): take the one this sprite is
                r.Lamp = Sim.FixtureForObject(r.Object);
                r.Machine = r.Lamp == null ? Sim.MachineOfObject(r.Object) : null;
                r.Name = r.Machine != null ? r.Machine.Name : Sim.ObjectTitle(r.Object);
                return r;
            }
            r.Door = Sim.Map.DoorAt(cx, cy);
            if (r.Door != null) r.Name = r.Door.Firelock ? "Пожарная дверь" : r.Door.ButtonOnly ? "Гермозатвор" : string.IsNullOrEmpty(r.Door.Info.name) ? "Шлюз" : r.Door.Info.name;
            return r;
        }

        bool shiftUsed;
        void MarkShiftUsed() { shiftUsed = true; }

        /// <summary>What dropping the dragged person here would do (BM MouseDrop_T): machines, crawling, piggyback, seats.</summary>
        string DropHintAt(CrewMember p, CrewMember dragged, Int2 cell, CrewMember who)
        {
            Machine m = Sim.MachineAt(cell);
            if (m != null && StationSim.HoldsPeople(m) && who != p) return Sim.MachineDropHint(p, dragged, m);
            if (m != null && m.Cls == "iv_drip") return m.IvPatient != null ? "Отсоединить капельницу" : (dragged == p ? "Поставить себе капельницу" : "Подсоединить капельницу к " + dragged.FirstName);
            if (dragged == p)
            {
                if (who != null && who != p) return p.GrabbedBy == who || who.OpinionOf(p) > 20f ? "Забраться на закорки к " + who.FirstName : who.FirstName + " должен(на) вас держать";
                if (p.Lying && Sim.CrawlCheck(p, cell) == null) return "Проползти сюда";
            }
            return Sim.DropHint(p, dragged, cell, who == p);
        }

        void DropDragged(CrewMember p, CrewMember dragged, Int2 cell, CrewMember who)
        {
            Machine m = Sim.MachineAt(cell);
            if (m != null && StationSim.HoldsPeople(m) && who != p)
            {
                StartAction(dragged == p ? "Залезаете" : "Помещаете " + dragged.FirstName, dragged == p ? 1f : 2.5f, () => { string r = Sim.PutPersonIn(p, dragged, m); if (r != null) UI.Toast(r); });
                return;
            }
            if (m != null && m.Cls == "iv_drip")
            {
                string iv = Sim.IvAttach(p, m, dragged);
                UI.Toast(iv ?? Sim.IvStatus(m));
                return;
            }
            if (dragged == p && who != null && who != p)
            {
                string pb = Sim.Piggyback(p, who);
                if (pb != null) UI.Toast(pb);
                return;
            }
            if (dragged == p && p.Lying && Sim.CrawlCheck(p, cell) == null)
            {
                Int2 to = cell;
                CancelActions(null);   // crawling is moving: it does not queue
                StartAction("Ползёте", Sim.CrawlTime(p), () => Sim.Crawl(p, to)).WhileDown = true;
                return;
            }
            if (who == p && dragged != p && !(p.Grabbing == dragged && p.GrabLevel >= 2))
            {
                if (!Sim.CanStrip(p, dragged)) { UI.Toast("Подойдите ближе."); return; }
                UI.OpenStrip(dragged);
                return;
            }
            if (who == p && dragged != p)
            {
                StartAction("Взваливаете " + dragged.FirstName + " на плечи", 2f, () => { string cr = Sim.DropPersonOn(p, dragged, cell, true); if (cr != null) UI.Toast(cr); });
                return;
            }
            string dr = Sim.DropPersonOn(p, dragged, cell, false);
            if (dr != null) UI.Toast(dr); else Sound.Click();
        }

        /// <summary>Keys and the wheel that do not depend on what is under the cursor.</summary>
        void HandleModifierKeys()
        {
            CrewMember p = Sim.Player;
            // Shift tapped alone toggles walk / run; held with a click it examines.
            if (GIn.GetKeyDown(KeyCode.LeftShift) || GIn.GetKeyDown(KeyCode.RightShift)) shiftUsed = false;
            if ((GIn.GetKeyUp(KeyCode.LeftShift) || GIn.GetKeyUp(KeyCode.RightShift)) && !shiftUsed)
            {
                p.Walking = !p.Walking;
                Sound.Click();
            }
            if (Keybinds.Down("combat")) ToggleCombat();
            if (!UI.PointerOverUI)
            {
                wheelAcc += GIn.GetAxis("Mouse ScrollWheel") * Settings.WheelSensitivity;
                float wheel = wheelAcc;
                if (Mathf.Abs(wheel) > 0.08f)
                {
                    wheelAcc = 0f;
                    int i = System.Array.IndexOf(StationSim.Zones, p.Zone);
                    i = (i + (wheel < 0f ? 1 : StationSim.Zones.Length - 1)) % StationSim.Zones.Length;
                    p.Zone = StationSim.Zones[i];
                    Sound.Click();
                }
            }
            if (CombatMode && p.CanAct)
            {
                Vector2 d = MouseWorld() - p.Position;
                if (d.sqrMagnitude > 0.04f) { p.SetFacing(d); p.AimDir = d.normalized; }
            }
        }

        public void ToggleCombat()
        {
            CombatMode = !CombatMode;
            Sim.Sfx(CombatMode ? "combat_on" : "combat_off", Sim.Player.Position);
            UI.Toast(CombatMode ? "Боевой режим: вы смотрите на курсор." : "Боевой режим выключен.");
        }

        /// <summary>Clicks with modifiers. Returns true when the click was used.</summary>
        bool HandleModifierClick(bool left, bool right, Vector2 w, Int2 cell, CrewMember who)
        {
            CrewMember p = Sim.Player;
            bool ctrl = GIn.GetKey(KeyCode.LeftControl) || GIn.GetKey(KeyCode.RightControl);
            bool alt = GIn.GetKey(KeyCode.LeftAlt) || GIn.GetKey(KeyCode.RightAlt);
            bool shift = GIn.GetKey(KeyCode.LeftShift) || GIn.GetKey(KeyCode.RightShift);
            if (shift) shiftUsed = true;
            if (left && ctrl)
            {
                PickResult r = Pick(w);
                if (r.Crew == p) { Sim.StopPull(p); return true; }
                if (r.Crew == null && r.Item == null)
                {
                    Creature cr = Sim.CreatureAt(w, 0.55f);   // an animal or its body
                    if (cr != null) { string cp = Sim.StartPullCreature(p, cr); if (cp != null) UI.Toast(cp); return true; }
                }
                Machine mach = r.Machine != null && (r.Machine.Cls == "closet" || Sim.MachineMovable(r.Machine)) ? r.Machine : null;
                int obj = -1;
                if (r.Crew == null && r.Item == null && mach == null)
                {
                    if (r.Object >= 0 && Sim.ObjectMovable(r.Object)) obj = r.Object;
                    else if (r.Machine == null && r.Door == null)
                    {
                        // a frame or a loose thing on the tile even if the cursor is off its sprite
                        Frame f = Sim.FrameAt(cell);
                        if (f != null && Sim.ObjectMovable(f.Obj)) obj = f.Obj;
                        else foreach (int k in Sim.Map.ObjectsAt(cell.x, cell.y)) if (Sim.ObjectMovable(k)) { obj = k; break; }
                    }
                }
                bool nothing = r.Crew == null && r.Item == null && mach == null && obj < 0;
                if (nothing && StationSim.Pulling(p))
                {
                    // SS14: ctrl+click a tile next to you and the pulled thing goes there
                    string pr = Sim.PushPulled(p, cell);
                    if (pr != null) UI.Toast(pr);
                    return true;
                }
                if (nothing)
                {
                    if (r.Object >= 0 || r.Machine != null) UI.Toast("Прикручено к полу — не сдвинуть.");
                    Sim.StopPull(p);
                    return true;
                }
                string res = Sim.StartPull(p, r.Crew, r.Item, mach, obj);
                if (res != null) UI.Toast(res);
                return true;
            }
            if ((right || left) && alt)
            {
                // BM AltClick (alt + left click; alt + right click works too).
                PickResult r = Pick(w);
                AltClick(r, cell);
                return true;
            }
            if (left && !StationSim.HandsFree(p) && !shift)
            {
                UI.Toast(p.Cuffed ? "Руки скованы. R — попытаться освободиться." : "Вы не можете действовать.");
                return true;
            }
            // Guns fire at the cursor in any intent (BM: a ranged click), not only at a person.
            ItemEntity held = p.HeldItem;
            if (left && !shift && held != null && held.Def.kind == "gun" && who != p)
            {
                if (attackCooldown > 0f) return true;
                attackCooldown = 0.35f;
                string res = Sim.Fire(p, held, w);
                if (res != null) UI.Toast(res);
                return true;
            }
            return false;
        }

        /// <summary>Alt + right click: the alternate action (BM AltClick) — lock a closet, switch a gun's mode.</summary>
        void AltClick(PickResult r, Int2 cell)
        {
            CrewMember p = Sim.Player;
            // BM simple_rotation: Alt+click turns a loose chair, bed or frame (the one being pulled, or one next to you)
            if (r.Crew == null && r.Item == null && r.Machine == null)
            {
                int turn = r.Object >= 0 && (Sim.ObjectMovable(r.Object) || StationSim.Turnable(Sim.Map.File.objects[r.Object])) ? r.Object : -1;
                if (turn < 0)   // the cursor beside the sprite: the furniture on that tile
                    foreach (int tk in Sim.Map.ObjectsAt(cell.x, cell.y))
                        if (!Sim.Map.Removed[tk] && StationSim.Turnable(Sim.Map.File.objects[tk])) { turn = tk; break; }
                Int2 pulled;
                if (turn < 0 && p.PullObj >= 0 && Sim.PulledCell(p, out pulled) && pulled == cell) turn = p.PullObj;
                if (turn < 0) { Frame f = Sim.FrameAt(cell); if (f != null && Sim.ObjectMovable(f.Obj)) turn = f.Obj; }
                if (turn >= 0) { string rr = Sim.RotateObj(p, turn); if (rr != null) UI.Toast(rr); return; }
            }
            ItemEntity target = r.Item ?? (r.Crew == p ? p.HeldItem : null);
            if (target != null && !(target.Def.kind == "gun" && target.Def.type.Contains("e_gun") && r.Item == null && false))
            {
                bool open;
                string res = Sim.AltClickItem(p, target, out open);
                if (open) { UI.OpenStorage(target); return; }
                if (res != null) { UI.Toast(res); return; }
            }
            if (r.Machine != null && r.Machine.Cls == "mailmat")
            {
                if ((r.Machine.Center - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return; }
                Machine mm = r.Machine;
                StartAction("Опустошаете почтомат", 3f, () => UI.Toast(Sim.MailmatEmpty(p, mm)));
                return;
            }
            if (r.Machine != null && r.Machine.Cls == "ext_cabinet")
            {
                if ((r.Machine.Center - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return; }
                r.Machine.Opened = !r.Machine.Opened;
                Sim.Sfx(r.Machine.Opened ? "closet_open" : "closet_close", r.Machine.Center);
                return;
            }
            if (r.Machine != null && r.Machine.Cls == "closet")
            {
                if ((r.Machine.Center - p.Position).magnitude > 1.9f) { UI.Toast("Слишком далеко."); return; }
                string res = Sim.ToggleLock(p, r.Machine);
                UI.Toast(res ?? (r.Machine.Locked ? r.Machine.Name + ": заперт." : r.Machine.Name + ": отперт."));
                return;
            }
            ItemEntity it = r.Item ?? p.HeldItem;
            if (it != null && it.Def.kind == "gun" && it.Def.type.Contains("e_gun"))
            {
                it.Mode = 1 - it.Mode;
                Sim.Sfx("button", p.Position);
                UI.Toast(it.Def.name + ": режим " + (it.Mode == 0 ? "оглушения (синий)" : "летальный (красный)") + ".");
                return;
            }
            // nothing to turn or switch here: Alt does nothing else (looking at a tile's contents is the right click)
        }

        /// <summary>Cable work on a tile: a coil lays cable toward you, wirecutters cut the top cable, a multitool reads the net.</summary>
        bool ClickCable(Int2 cell)
        {
            CrewMember p = Sim.Player;
            ItemEntity h = p.HeldItem;
            if (h == null) return false;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if ((at - p.Position).magnitude > 1.8f) return false;
            List<Cable> l = Sim.CablesAt(cell);
            if (h.Def.type.StartsWith("/obj/item/stack/cable_coil"))
            {
                string r = Sim.LayCable(p, cell);
                UI.Toast(r ?? "Кабель проложен (осталось " + (h.Amount) + ").");
                return true;
            }
            if (l == null || l.Count == 0) return false;
            if ((h.Def.tool == "wirecutter" || h.Def.tool == "multitool") && !Sim.UnderfloorExposed(cell)) { UI.Toast("Кабель под плиткой: сначала снимите её ломом."); return true; }
            if (h.Def.tool == "wirecutter")
            {
                Cable top = l[l.Count - 1];
                StartAction("Перекусываете кабель", 1f, () => UI.Toast(Sim.CutCable(p, top)));
                return true;
            }
            if (h.Def.tool == "multitool") { Sim.Sfx("multitool", at); UI.Toast(Sim.ReadNet(l[l.Count - 1].Net)); return true; }
            return false;
        }

        /// <summary>Pipes: a wrench unfastens the top pipe of the tile (watch the pressure), an analyzer reads tile, pipes and canisters.</summary>
        bool ClickPipe(Int2 cell)
        {
            CrewMember p = Sim.Player;
            ItemEntity h = p.HeldItem;
            if (h == null) return false;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (h.Def.tool == "analyzer")
            {
                if ((at - p.Position).magnitude > 6f) return false;
                Sim.Sfx("multitool", at);
                UI.ExamineToChat("<b>Газоанализатор</b>\n" + Sim.Analyze(cell));
                return true;
            }
            if ((at - p.Position).magnitude > 1.8f) return false;
            List<PipeSeg> l = Sim.PipesAt(cell);
            if (h.Def.tool != "wrench" || l == null || l.Count == 0) return false;
            PipeSeg top = l[l.Count - 1];
            GasMix g = Sim.PipeNet(top.Net);
            if (g != null && g.Pressure > 500f) UI.Toast("Осторожно: в трубе " + g.Pressure.ToString("0") + " кПа — её сорвёт!");
            StartAction("Откручиваете трубу", 2f, () => UI.Toast(Sim.UnwrenchPipe(p, top)));
            return true;
        }

        /// <summary>An anomaly: an analyzer reads its frequency and code (BM anomaly attackby TOOL_ANALYZER).</summary>
        bool ClickAnomaly(Int2 cell)
        {
            CrewMember p = Sim.Player;
            Anomaly a = Sim.AnomalyAt(cell);
            if (a == null) return false;
            if ((a.Center - p.Position).magnitude > 1.8f) { UI.Toast(char.ToUpper(a.Title[0]) + a.Title.Substring(1) + ". Слишком далеко."); return true; }
            ItemEntity h = p.HeldItem;
            if (h != null && (h.Def.tool == "analyzer" || h.Def.type.StartsWith("/obj/item/analyzer"))) { UI.Toast(Sim.AnalyzeAnomaly(a)); return true; }
            if (h != null && h.Def.type == "/obj/item/anomaly_neutralizer") { Sim.Destroy(h); Sim.NeutralizeAnomaly(a); UI.Toast("Схемы нейтрализатора сгорают, но аномалия погашена!"); return true; }
            UI.Toast(char.ToUpper(a.Title[0]) + a.Title.Substring(1) + ": узнать частоту и код можно анализатором, погасить — сигналером.");
            return true;
        }

        /// <summary>A click on an airlock: tools first (screwdriver, crowbar, wirecutters / multitool on the open panel), then open or buzz.</summary>
        bool ClickAirlock(Int2 cell)
        {
            CrewMember p = Sim.Player;
            DoorState d = Sim.Map.DoorAt(cell.x, cell.y);
            if (d == null) return false;
            if (p.HeldItem != null && StationSim.IsDoorRemote(p.HeldItem.Def)) { UI.Toast(Sim.DoorRemote(p, p.HeldItem, d)); return true; }   // BM control wand: at range, in sight
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if ((at - p.Position).magnitude > 1.8f) return false;
            ItemEntity h = p.HeldItem;
            string tool = h != null ? h.Def.tool : null;
            if (tool == "screwdriver" && d.Firelock) { UI.Toast(Sim.ToggleFirelockBolts(p, d)); return true; }   // BM firedoor: boltslocked
            if (tool == "wrench" && d.Firelock && d.Welded) { StartAction("Откручиваете болты пожарной двери", 5f, () => UI.Toast(Sim.DismantleFirelock(p, d))); return true; }
            if (tool == "screwdriver") { StartAction(d.PanelOpen ? "Закручиваете панель" : "Откручиваете панель", 1.5f, () => UI.Toast(Sim.TogglePanel(p, d))); return true; }
            if (tool == "crowbar" && d.Firelock) { StartAction(d.Open ? "Закрываете пожарную дверь" : "Открываете пожарную дверь ломом", d.Open ? 0.5f : Sim.FirelockHoldingPressure(d) ? 1.5f : 0.8f, () => UI.Toast(Sim.PryFirelock(p, d))); return true; }
            if (tool == "welder" && h.On) { StartAction(d.Welded ? "Срезаете шов" : "Завариваете шлюз", 4f, () => UI.Toast(Sim.WeldDoor(p, d))); return true; }   // BM: 4 s
            // BM try_to_crowbar: panel open, welded, unpowered, not bolted, closed — the electronics come out, the airlock is an assembly
            if (tool == "crowbar" && StationSim.AirlockLocked(d) == null) { StartAction("Вынимаете электронику шлюза", 4f, () => UI.Toast(Sim.DismantleAirlock(p, d))); return true; }
            if (tool == "crowbar") { StartAction("Раздвигаете створки ломом", 2f, () => UI.Toast(Sim.PryDoor(p, d))); return true; }
            if (d.PanelOpen && (h == null || tool == "wirecutter" || tool == "multitool")) { UI.OpenWires(d); return true; }
            if (d.Open) return false;
            if (d.Firelock) { Sim.Sfx("knock", at); UI.Toast("Вы стучите по пожарной двери. Открыть её можно ломом или сбросом пожарной тревоги."); return true; }
            if (d.ButtonOnly) { UI.Toast("Гермозатвор открывается кнопкой на стене."); return true; }
            if (d.Unpowered) { UI.Toast("Шлюз обесточен: не реагирует. Можно раздвинуть ломом."); return true; }
            if (d.Bolted) { Sim.DenyAt(d); return true; }
            if (d.Public || StationSim.ScannerCut(d) || p.Access.Allows(d.Info) || Sim.GodMode) { d.Open = true; d.CloseTimer = 3f; return true; }
            Sim.DenyAt(d);
            return true;
        }
    }
}
