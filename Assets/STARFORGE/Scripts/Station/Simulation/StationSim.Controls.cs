using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// What BlueMoon's keybindings and mouse drops do beyond clicking: quick equip (E), belt / suit storage / backpack
    /// hotkeys (Shift+E/Q/B), giving (Ctrl+G) and showing (Shift+G) the held item, pointing (Shift+middle click),
    /// whispering, jumping, active block (F) and parry (Insert); piggyback rides, crawling while lying, and bodies put
    /// into sleepers, cryo cells, disposal bins, closets and morgue trays.
    /// </summary>
    public partial class StationSim
    {
        static readonly string[] QuickSlots = { "id", "belt", "back", "pocket_l", "pocket_r", "suit_storage" };

        /// <summary>BM quick_equip: the held item goes to the best free slot. Null when nothing could be done.</summary>
        public string QuickEquip(CrewMember c)
        {
            ItemEntity e = c.HeldItem;
            if (e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (!string.IsNullOrEmpty(e.Def.slot) && System.Array.IndexOf(BodySlots, e.Def.slot) >= 0)
            {
                ItemEntity old;
                if (c.Worn.TryGetValue(e.Def.slot, out old) && old != null) return SlotName(e.Def.slot) + ": уже надето " + old.Def.name + ".";
                Equip(c, e);
                Sfx("rustle", c.Position);
                return "Вы надеваете " + e.Def.name + ".";
            }
            foreach (string s in QuickSlots)
            {
                ItemEntity old;
                if (c.Worn.TryGetValue(s, out old) && old != null) continue;
                if (!Fits(c, e, s)) continue;
                if ((s == "pocket_l" || s == "pocket_r") && !c.Worn.ContainsKey("uniform")) continue;
                if (PutInSlot(c, s) == null) { Sfx("rustle", c.Position); return e.Def.name + " → " + SlotName(s).ToLower() + "."; }
            }
            // Into a worn storage (belt, then the bag), like BM's equip_to_best_slot falling back to storage.
            ItemEntity belt;
            if (c.Worn.TryGetValue("belt", out belt) && belt != null && belt.Def.storage > 0 && CanStore(belt, e) && belt.Contents.Count < belt.Def.storage)
                return StoreInto(c, belt, e);
            if (StoreInBackpack(c) == null) { Sfx("rustle", c.Position); return e.Def.name + " → рюкзак."; }
            return null;
        }

        string StoreInto(CrewMember c, ItemEntity box, ItemEntity e)
        {
            c.Hands[c.ActiveHand] = null;
            box.Contents.Add(e);
            e.InItem = box;
            e.Holder = null;
            Sfx("rustle", c.Position);
            return e.Def.name + " → " + box.Def.name + ".";
        }

        /// <summary>
        /// Shift+E / Shift+Q / Shift+B (BM quick_equip_belt, suit storage, bag): with something in hand put it there
        /// (inside the belt or bag if it is a container), with an empty hand take the last thing out.
        /// </summary>
        public string SlotHotkey(CrewMember c, string slot)
        {
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            ItemEntity h = c.HeldItem;
            if (slot == "back")
            {
                if (h != null) { string r = StoreInBackpack(c); if (r == null) Sfx("rustle", c.Position); return r ?? h.Def.name + " → рюкзак."; }
                if (c.Backpack.Count == 0) return "Рюкзак пуст.";
                ItemEntity last = c.Backpack[c.Backpack.Count - 1];
                string t = TakeFromBackpack(c, last);
                if (t == null) Sfx("rustle", c.Position);
                return t ?? "Вы достаёте " + last.Def.name + " из рюкзака.";
            }
            ItemEntity worn;
            c.Worn.TryGetValue(slot, out worn);
            if (h != null)
            {
                if (worn == null) { string r = PutInSlot(c, slot); if (r == null) Sfx("rustle", c.Position); return r ?? h.Def.name + " → " + SlotName(slot).ToLower() + "."; }
                if (worn.Def.storage > 0)
                {
                    if (!CanStore(worn, h) || worn.Contents.Count >= worn.Def.storage) return worn.Def.name + ": не помещается.";
                    return StoreInto(c, worn, h);
                }
                return SlotName(slot) + ": занято.";
            }
            if (worn == null) return SlotName(slot) + ": пусто.";
            if (worn.Def.storage > 0 && worn.Contents.Count > 0)
            {
                ItemEntity last = worn.Contents[worn.Contents.Count - 1];
                worn.Contents.Remove(last);
                last.InItem = null;
                c.Hands[c.ActiveHand] = last;
                last.Holder = c;
                Sfx("rustle", c.Position);
                return "Вы достаёте " + last.Def.name + ".";
            }
            string res = TakeFromSlot(c, slot);
            if (res == null) Sfx("rustle", c.Position);
            return res ?? "Вы берёте " + worn.Def.name + ".";
        }

        /// <summary>Ctrl+G (BM give): offer the held item to the person next to you; bots take it when a hand is free and they do not hate you.</summary>
        public string GiveItem(CrewMember c, CrewMember to)
        {
            ItemEntity e = c.HeldItem;
            if (e == null) return "В руке ничего нет.";
            if (to == null || to == c) return "Некому передать: встаньте рядом или наведите курсор на человека.";
            if ((to.Position - c.Position).magnitude > 1.7f || !Adjacent(c, to.Position)) return "Слишком далеко.";
            if (to.Dead || !to.CanAct) return to.FirstName + " не может взять.";
            if (to.Hands[0] != null && to.Hands[1] != null) return "У " + to.FirstName + " заняты руки.";
            if (!to.IsPlayer && to.OpinionOf(c) < -30f) { Say(to, "Не надо мне ничего от тебя."); return null; }
            c.Hands[c.ActiveHand] = null;
            int hand = to.Hands[to.ActiveHand] == null ? to.ActiveHand : 1 - to.ActiveHand;
            to.Hands[hand] = e;
            e.Holder = to;
            Sfx("rustle", to.Position);
            Notice(c.FirstName + " передаёт " + to.FirstName + " " + e.Def.name + ".", c);
            if (!to.IsPlayer) to.ChangeOpinion(c, 2f);
            return null;
        }

        /// <summary>The person nearest to where c faces, within reach (Ctrl+G without a cursor target).</summary>
        public CrewMember FacingPerson(CrewMember c, float reach)
        {
            Vector2 f = FacingVec(c.Facing);
            CrewMember best = null;
            float bd = float.MaxValue;
            foreach (CrewMember o in Crew)
            {
                if (o == c || o.Dead || o.CarriedBy != null || o.InMachine != null) continue;
                Vector2 d = o.Position - c.Position;
                if (d.magnitude > reach) continue;
                float score = d.magnitude - Vector2.Dot(d.normalized, f);
                if (score < bd) { bd = score; best = o; }
            }
            return best;
        }

        /// <summary>Shift+G (BM show held item).</summary>
        public string ShowItem(CrewMember c)
        {
            if (c.HeldItem == null) return "В руке ничего нет.";
            Emote(c, "показывает " + c.HeldItem.Def.name + ".");
            return null;
        }

        /// <summary>Shift+middle click (BM pointed): an arrow over the thing and an emote.</summary>
        public void Point(CrewMember c, Vector2 at, string what)
        {
            if (c.PointCooldown > 0f) return;
            c.PointCooldown = 1f;
            c.SetFacing(at - c.Position);
            Effect("anim:fx_point", at + new Vector2(0f, 0.55f), at, Color.white, 2.5f);
            Emote(c, "указывает на " + (string.IsNullOrEmpty(what) ? "это место" : what) + ".");
        }

        /// <summary>Whisper (BM MODE_WHISPER): clear next to the speaker, broken up a little further, unheard beyond.</summary>
        public void Whisper(CrewMember c, string text)
        {
            if (string.IsNullOrEmpty(text) || c.Dead) return;
            string lang = c.IsPlayer ? (ParseLanguage(c, ref text) ?? SpokenLanguage(c)) : SpokenLanguage(c);
            if (string.IsNullOrEmpty(text)) return;
            text = SlurSpeech(c, text);
            string heard = c == Player ? text : HeardText(Player, lang, text);
            c.Bubble = "<i>" + heard + "</i>";
            c.BubbleTimer = 2.5f + heard.Length * 0.03f;
            ChatMessage m = Message(c, null, new Color(0.7f, 0.74f, 0.82f), text);
            m.Verb = "шепчет";
            m.Language = lang;
            m.HearingRange = 3f;
            Radio.Post(m);
            float dist = Player != null ? (Player.Position - c.Position).magnitude : float.PositiveInfinity;
            if (c != Player && dist <= 1.6f) return;
            // Bots next to the whispering player may answer quietly.
            if (c == Player)
            {
                CrewMember near = Nearest(c, 1.6f, false);
                if (near != null && Random01 < 0.6f) { string l = Line("reply_generic", near, c); if (l != null) Whisper(near, l); }
            }
        }

        /// <summary>Space (BM jump): a short hop forward; onto a table in front, or over a person lying in the way.</summary>
        public string Jump(CrewMember c)
        {
            if (!c.CanMove || c.Lying) return "Сейчас не прыгнуть.";
            if (c.JumpAnim > 0f || c.StaminaLoss > 70f) return null;
            Vector2 f = FacingVec(c.Facing);
            c.JumpAnim = 0.4f;
            DamageStamina(c, 12f);
            Sfx("swing", c.Position);
            Int2 ahead = Cell(c.Position + f);
            if (Map.IsTable(ahead.x, ahead.y))
            {
                if (!ClimbOnto(c, ahead)) return "Не допрыгнуть.";
                return null;
            }
            Int2 far = Cell(c.Position + f * 2f);
            bool body = Crew.Exists(o => o != c && o.Lying && o.Cell == ahead);
            if (body && !Map.IsSolid(far.x, far.y) && !Map.EdgeBlocked(ahead.x, ahead.y, far.x, far.y) && !Map.EdgeBlocked(c.Cell.x, c.Cell.y, ahead.x, ahead.y))
                c.Position = new Vector2(far.x + 0.5f, far.y + 0.5f);
            else c.Drift += f * 2.5f;
            return null;
        }

        // ------------------------------------------------------------ block and parry

        /// <summary>Insert (BM parry): a short window in which a melee blow is turned aside and the attacker loses balance.</summary>
        public string StartParry(CrewMember c)
        {
            if (!HandsFree(c)) return "Вы не можете парировать.";
            if (c.ParryCooldown > 0f) return null;
            c.ParryTimer = 0.45f;
            c.ParryCooldown = 1.8f;
            c.AttackAnim = 0.22f;
            c.AttackDir = FacingVec(c.Facing);
            c.AttackRanged = false;
            Sfx("swing", c.Position);
            return null;
        }

        static bool Faces(CrewMember c, Vector2 from) { return Vector2.Dot(FacingVec(c.Facing), from - c.Position) > 0f; }

        /// <summary>A melee blow against a blocking or parrying target facing the attacker. True when it was stopped.</summary>
        /// <summary>SierraBay12 dodge_animation: the one missed steps aside (never towards the attacker), 0.5 s out and back.</summary>
        public void Dodge(CrewMember t, Vector2 from)
        {
            Vector2 away = t.Position - from;
            Vector2[] dirs = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
            Vector2 d;
            do d = dirs[rng.Next(4)]; while (away.sqrMagnitude > 0.01f && Vector2.Dot(d, away.normalized) < -0.7f);
            t.DodgeDir = d;
            t.DodgeAnim = 0.5f;
        }

        bool Deflect(CrewMember attacker, CrewMember target, ItemEntity weapon)
        {
            if (!target.CanAct || !Faces(target, attacker.Position)) return false;
            if (target.ParryTimer > 0f)
            {
                target.ParryTimer = 0f;
                DamageStamina(attacker, 30f);
                attacker.Knockdown = Mathf.Max(attacker.Knockdown, weapon != null ? 0.8f : 0f);
                Sfx("parry", target.Position);
                Effect("spark", Vector2.Lerp(target.Position, attacker.Position, 0.5f) + new Vector2(0f, 0.3f), target.Position, new Color(1f, 0.9f, 0.5f), 0.3f);
                Notice(target.FirstName + " парирует удар " + attacker.FirstName + "!", target);
                return true;
            }
            if (target.Blocking)
            {
                ItemEntity shield = target.HeldItem;
                float cost = (weapon != null ? 10f + weapon.Def.force : 8f) * (shield != null && shield.Def.type.Contains("shield") ? 0.4f : shield != null ? 0.8f : 1.3f);
                DamageStamina(target, cost);
                Sfx("block", target.Position);
                Notice(target.FirstName + " блокирует удар" + (shield != null ? " (" + shield.Def.name + ")" : "") + ".", target);
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------ piggyback and crawling

        /// <summary>Drag yourself onto the one holding you (BM piggyback): you ride on their back, they carry you.</summary>
        public string Piggyback(CrewMember rider, CrewMember mount)
        {
            if (mount == null || mount == rider) return "Не на кого забраться.";
            if ((mount.Position - rider.Position).magnitude > 1.7f) return "Слишком далеко.";
            if (rider.Lying || !rider.CanAct) return "Сначала встаньте.";
            if (mount.Carrying != null || mount.Lying || mount.IsSilicon) return mount.FirstName + " не может вас нести.";
            if (rider.GrabbedBy != mount && !(rider.IsPlayer && mount.OpinionOf(rider) > 20f))
                return mount.FirstName + " должен(на) вас держать (или хорошо к вам относиться).";
            if (rider.GrabbedBy != null) ReleaseGrab(rider.GrabbedBy);
            mount.Carrying = rider;
            rider.CarriedBy = mount;
            rider.Piggyback = true;
            Sfx("swing", mount.Position);
            Notice(rider.FirstName + " забирается на закорки к " + mount.FirstName + ".", rider);
            return null;
        }

        /// <summary>Drag yourself onto a neighbouring tile while lying (BM crawling): slow, but it works without legs.</summary>
        public string CrawlCheck(CrewMember c, Int2 to)
        {
            if (!c.Lying || c.Dead || c.Critical && c.CritProgress > 0.5f) return "Нельзя ползти.";
            if (c.BuckledTo >= 0 || c.CarriedBy != null || c.InMachine != null) return "Вы закреплены.";
            Int2 from = c.Cell;
            if (Mathf.Abs(to.x - from.x) + Mathf.Abs(to.y - from.y) != 1) return "Только на соседнюю клетку.";
            if (Map.IsSolid(to.x, to.y) || Map.EdgeBlocked(from.x, from.y, to.x, to.y)) return "Туда не проползти.";
            DoorState d = Map.DoorAt(to.x, to.y);
            if (d != null && !d.Open) return "Дверь закрыта.";
            return null;
        }

        public float CrawlTime(CrewMember c) { return Mathf.Max(1f, c.StaminaLoss * 0.05f + (c.Critical ? 2f : 0f)); }

        public void Crawl(CrewMember c, Int2 to)
        {
            if (CrawlCheck(c, to) != null) return;
            c.Position = new Vector2(to.x + 0.5f, to.y + 0.5f);
            if (c.BleedTotal > 0.3f) AddMess(c.Cell, "fx_bm_drip1");
            Sfx("tap", c.Position);
        }

        // ------------------------------------------------------------ bodies in machines

        public static bool HoldsPeople(Machine m)
        {
            switch (m.Cls)
            {
                case "sleeper": case "cryo": case "morgue": case "disposal": case "closet": case "cryopod": case "dna_scanner": return true;
                default: return false;
            }
        }

        static string MachineVerb(Machine m)
        {
            switch (m.Cls)
            {
                case "sleeper": return "в слипер";
                case "cryo": return "в криокапсулу";
                case "cryopod": return IsCryoTele(m) ? "в телепорт ЦК" : "в криохранилище";
                case "dna_scanner": return "в ДНК-сканер";
                case "morgue": return "в морг";
                case "disposal": return "в мусоропровод";
                default: return "в " + m.Name.ToLower();
            }
        }

        /// <summary>What dropping person t onto machine m would do, for the drag hint.</summary>
        public string MachineDropHint(CrewMember a, CrewMember t, Machine m)
        {
            if (m == null || !HoldsPeople(m)) return null;
            if (m.Occupant != null) return m.Name + ": занято";
            if (m.Cls == "closet" && !m.Opened) return "Шкаф закрыт";
            return (t == a ? "Залезть " : "Поместить " + t.FirstName + " ") + MachineVerb(m);
        }

        /// <summary>Put t into m (BM MouseDrop_T on a sleeper, cryo cell, disposal bin, closet or morgue tray).</summary>
        public string PutPersonIn(CrewMember a, CrewMember t, Machine m)
        {
            if (m == null || !HoldsPeople(m)) return "Сюда не поместить.";
            if (m.Occupant != null) return m.Name + ": уже занято.";
            if ((m.Center - a.Position).magnitude > 1.9f) return "Слишком далеко.";
            if (t != a && !CanHandle(a, t)) return "Сначала схватите " + t.FirstName + " (или тащите Ctrl+клик).";
            if (m.Cls == "closet" && !m.Opened) return "Шкаф закрыт.";
            if (m.Cls == "cryopod") { string cr = CryoRefusal(a, t, m); if (cr != null) return cr; }
            if (m.Cls == "dna_scanner" && !HasDna(t)) return "У " + t.FirstName + " нет ДНК для сканера.";
            if (m.Cls == "morgue" && !t.Dead && t != a) Notice(a.FirstName + " запихивает живого человека в морг!", a);
            if (a.Carrying == t) { a.Carrying = null; t.CarriedBy = null; }
            if (t.CarriedBy != null) { t.CarriedBy.Carrying = null; t.CarriedBy = null; }
            if (t.GrabbedBy != null) ReleaseGrab(t.GrabbedBy);
            foreach (CrewMember o in Crew) if (o.PullPerson == t) StopPull(o);
            Unbuckle(t, null);
            t.InMachine = m;
            m.Occupant = t;
            if (m.Cls == "sleeper" || m.Cls == "cryo") m.Opened = false;
            t.Position = m.Center;
            t.Velocity = Vector2.zero;
            t.Path.Clear();
            t.Travelling = false;
            if (m.Cls == "closet")
            {
                m.Opened = false;
                CollectIntoCloset(m);   // the items lying inside go in with the person (BM close → take_contents)
                if (m.ObjIndex >= 0 && (m.Info.type == null || !m.Info.type.StartsWith("/obj/structure/closet/crate"))) Map.SetDense(m.ObjIndex, true);
                Sfx("closet_close", m.Center);
                if (ContainerChanged != null) ContainerChanged(m);
            }
            else Sfx(m.Cls == "disposal" ? "tap" : "hiss", m.Center);
            if (t == a && IsCoffin(m)) OnCoffinClosed(a, m);
            if (m.Cls == "cryopod") OnCryoClosed(m, t);   // coffin/close(): claim, torpor, ranks
            if (m.Cls == "disposal") m.Timer = Mathf.Max(m.Timer, 3f);   // the bin flushes with whoever is inside
            Notice(t == a ? a.FirstName + " забирается " + MachineVerb(m) + "." : a.FirstName + " помещает " + t.FirstName + " " + MachineVerb(m) + ".", a);
            return null;
        }

        /// <summary>Out of the machine onto a free tile next to it (resisting from inside, opening the closet, pulling the tray).</summary>
        public void EjectOccupant(Machine m, bool notify)
        {
            CrewMember t = m.Occupant;
            if (t == null) return;
            m.Occupant = null;
            t.InMachine = null;
            if (m.Cls == "sleeper" || m.Cls == "cryo") m.Opened = true;
            if (m.Cls == "cryo") m.On = false;   // BM open_machine: the cell switches off
            Vector2 at = m.Center;
            foreach (Int2 d in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
                if (!Map.IsSolid(m.X + d.x, m.Y + d.y)) { at = new Vector2(m.X + d.x + 0.5f, m.Y + d.y + 0.5f); break; }
            t.Position = at;
            if (m.Cls == "closet" && !m.Opened)
            {
                m.Opened = true;
                DumpCloset(m);
                if (ContainerChanged != null) ContainerChanged(m);
                Sfx("closet_open", m.Center);
                if (m.ObjIndex >= 0 && (m.Info.type == null || !m.Info.type.StartsWith("/obj/structure/closet/crate"))) Map.SetDense(m.ObjIndex, false);
            }
            if (notify) Notice(t.FirstName + " выбирается наружу" + (m.Cls == "closet" ? " из шкафа." : "."), t);
        }

        /// <summary>A flushed disposal bin carries its occupant down the pipes to the outlet (bruised).</summary>
        void FlushOccupant(Machine bin, Vector2 outlet)
        {
            CrewMember t = bin.Occupant;
            if (t == null) return;
            bin.Occupant = null;
            t.InMachine = null;
            t.Position = outlet;
            t.Brute += 6f;
            t.Knockdown = Mathf.Max(t.Knockdown, 2f);
            Pain(t, 8f);
            Notice(t.FirstName + " вылетает из мусорной трубы.", t);
        }

        /// <summary>Per tick for someone inside a machine: sleepers stabilise, cryo heals and preserves, the morgue keeps a body.</summary>
        void TickOccupant(CrewMember c, float dt)
        {
            Machine m = c.InMachine;
            if (m == null) return;
            c.Position = m.Center;
            c.Velocity = Vector2.zero;
            bool powered = Powered(m);
            switch (m.Cls)
            {
                case "sleeper":
                    if (!powered || c.Dead) break;
                    c.Oxy = Mathf.Max(0f, c.Oxy - dt * 2f);
                    c.Tox = Mathf.Max(0f, c.Tox - dt * 0.8f);
                    c.Brute = Mathf.Max(0f, c.Brute - dt * 0.25f);
                    c.Burn = Mathf.Max(0f, c.Burn - dt * 0.25f);
                    c.Alcohol = Mathf.Max(0f, c.Alcohol - dt * 1.5f);
                    break;
                case "cryo":
                    if (!powered || !m.On) break;   // BM: off or unpowered the cell does nothing
                    if (!c.OrganMissing[Brain]) c.Organ[Brain] = Mathf.Max(0f, c.Organ[Brain] - dt * 0.4f);
                    for (int i = 0; i < c.Organ.Length; i++) if (i != Brain && !c.OrganMissing[i]) c.Organ[i] = Mathf.Max(0f, c.Organ[i] - dt * 0.3f);
                    if (c.Dead) break;
                    c.BodyTemp = Mathf.MoveTowards(c.BodyTemp, CryoTempK, dt * 60f);   // the cell's pipes cool the air, the air the patient
                    if (c.BodyTemp < CryoSleepTemp) c.Sleeping = Mathf.Max(c.Sleeping, 2f);   // BM: below T0C, sleepytime
                    CryoProcess(m, c, dt);
                    if (c.Damage <= 0.5f) { m.On = false; CryoDone(m); EjectOccupant(m, false); }   // BM autoeject
                    break;
                case "morgue":
                    if (c.Dead && !c.OrganMissing[Brain]) c.Organ[Brain] = Mathf.Max(0f, c.Organ[Brain] - dt / 3f);   // the tray keeps the body
                    break;
            }
            // Bots climb out when they are able to (players resist out with R or move).
            if (!c.IsPlayer && !c.Dead && c.CanAct && m.Cls != "morgue" && m.Cls != "cryopod" && m.Cls != "dna_scanner" && !(m.Cls == "sleeper" && c.Damage > 20f) && !(m.Cls == "cryo" && c.Damage > 10f))
                EjectOccupant(m, true);
        }
    }
}
