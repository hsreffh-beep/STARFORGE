using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// General items of BM:
    ///  • hand labeler (paperwork/handlabeler.dm): Z switches it on and sets the text (up to MAX_NAME_LEN 42); on, it
    ///    sticks a label on an item or a machine: the name gets "(text)", if the result fits in 64 characters; 30 labels,
    ///    a refill restores them; people can't be labeled;
    ///  • broom (items/broom.dm): Z takes it in both hands (the other hand must be free); wielded, every step pushes up to
    ///    BROOM_PUSH_LIMIT 20 loose items from the tile you leave and the tile you enter one tile on, straight into a
    ///    disposal bin standing there; a click with it sweeps a tile the same way (grab intent: toward you).
    /// </summary>
    public partial class StationSim
    {
        public const int LabelsMax = 30, LabelTextMax = 42, LabelNameMax = 64, BroomPushLimit = 20;

        public static bool IsLabeler(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/hand_labeler") && !d.type.StartsWith("/obj/item/hand_labeler_refill"); }
        public static bool IsLabelerRefill(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/hand_labeler_refill"); }
        public static bool IsBroom(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/broom"); }

        public int LabelsLeft(ItemEntity labeler) { if (labeler.Papers < 0) labeler.Papers = LabelsMax; return labeler.Papers; }

        /// <summary>attack_self: on with this text, or off.</summary>
        public string SetLabeler(CrewMember c, ItemEntity labeler, bool on, string text)
        {
            if (!on) { labeler.On = false; return "Этикетировщик выключен."; }
            text = (text ?? "").Trim();
            if (text.Length > LabelTextMax) text = text.Substring(0, LabelTextMax);
            if (text.Length == 0) { labeler.On = false; return "Неверный текст!"; }
            labeler.On = true;
            labeler.Text = text;
            return "Текст этикетки: «" + text + "».";
        }

        /// <summary>afterattack: the label on an item.</summary>
        public string LabelItem(CrewMember c, ItemEntity labeler, ItemEntity target)
        {
            if (!labeler.On) return null;
            string err = LabelCheck(labeler, ItemName(target));
            if (err != null) return err;
            target.Label = ItemName(target) + " (" + labeler.Text + ")";
            labeler.Papers--;
            return "Вы наклеиваете на " + ItemName(target) + " этикетку «" + labeler.Text + "».";
        }

        /// <summary>afterattack on a machine: its name gets the label.</summary>
        public string LabelMachine(CrewMember c, ItemEntity labeler, Machine m)
        {
            if (!labeler.On) return null;
            string err = LabelCheck(labeler, m.Name);
            if (err != null) return err;
            m.Name = m.Name + " (" + labeler.Text + ")";
            labeler.Papers--;
            return "Вы наклеиваете на " + m.Name + " этикетку.";
        }

        string LabelCheck(ItemEntity labeler, string name)
        {
            if (LabelsLeft(labeler) <= 0) return "Этикетки кончились!";
            if (string.IsNullOrEmpty(labeler.Text)) return "Текст не задан!";
            if (name.Length + labeler.Text.Length > LabelNameMax) return "Этикетка слишком длинная!";
            return null;
        }

        /// <summary>attackby refill: back to 30 labels, the refill is used up.</summary>
        public string RefillLabeler(CrewMember c, ItemEntity labeler, ItemEntity refill)
        {
            labeler.Papers = LabelsMax;
            Destroy(refill);
            return "Вы вставляете рулон этикеток.";
        }

        // ------------------------------------------------------------ toilet (structures/watercloset.dm)

        public const int ToiletCisternMax = 5;       // WEIGHT_CLASS_HUGE: the combined size the cistern holds
        public const int ToiletItemMax = 3;          // WEIGHT_CLASS_NORMAL: the biggest thing that fits

        /// <summary>on_attack_hand and attackby. m.Opened: the lid is up; m.Flip: the cistern lid is off.</summary>
        public string UseToilet(CrewMember c, Machine m)
        {
            ItemEntity held = c.HeldItem;
            if (held != null && held.Def.tool == "crowbar") return null;            // the 3 s cistern job: ToiletCistern
            if (held != null && m.Flip && c.Intent != IntentHarm && held.Def.volume <= 0f)
            {
                if (held.Def.wclass > ToiletItemMax) return held.Def.name + " не помещается!";
                int w = 0;
                foreach (ItemEntity e in m.Contents) w += e.Def.wclass;
                if (w + held.Def.wclass > ToiletCisternMax) return "Бачок полон!";
                c.Hands[c.ActiveHand] = null;
                held.Holder = null;
                StoreIn(m, held);
                return "Вы аккуратно кладёте " + held.Def.name + " в бачок.";
            }
            if (held != null && IsMonkeyCube(held.Def)) { Unhold(c, held); ExpandCube(held, m.Center + new Vector2(0f, -1f)); return "Кубик разбухает в воде — это обезьяна!"; }
            if (held != null && held.Def.volume > 0f)
            {
                if (!m.Opened) return null;
                FillWith(held, "вода", m.Center);
                return "Вы набираете воду из унитаза. Фу.";
            }
            if (held != null) return null;
            if (m.Flip && !m.Opened)
            {
                if (m.Contents.Count == 0) return "Бачок пуст.";
                ItemEntity e = m.Contents[rng.Next(m.Contents.Count)];
                m.Contents.Remove(e);
                e.Container = null;
                if (c.Hands[c.ActiveHand] == null) { e.Holder = c; c.Hands[c.ActiveHand] = e; }
                else { e.Pos = m.Center; AddToCell(e); if (ItemsChanged != null) ItemsChanged(m.Cell); }
                return "Вы находите в бачке " + e.Def.name + ".";
            }
            m.Opened = !m.Opened;
            Sfx("button", m.Center);
            return null;
        }

        /// <summary>Crowbar, 3 s: the cistern lid comes off or goes back.</summary>
        public string ToiletCistern(CrewMember c, Machine m)
        {
            m.Flip = !m.Flip;
            Sfx("stonedoor", m.Center);
            return m.Flip ? "Вы снимаете крышку бачка!" : "Вы ставите крышку бачка на место!";
        }

        /// <summary>A swirlie: someone held in an aggressive grab, standing on the toilet. Lid up: 3 s and 5 suffocation
        /// (none with internals on); lid down: slammed in, 5 brute.</summary>
        public string ToiletSwirlie(CrewMember c, Machine m, CrewMember victim)
        {
            if (victim.Cell != m.Cell) return victim.FirstName + " должен стоять над унитазом!";
            if (c.GrabLevel < 2) return "Нужен захват покрепче!";
            if (m.Opened)
            {
                if (!BreathesInternals(victim)) victim.Oxy += 5f;
                Sfx("toilet_flush", m.Center);
                return c.FirstName + " макает " + victim.FirstName + " в унитаз!";
            }
            victim.Brute += 5f;
            Sfx("bang", m.Center);
            return c.FirstName + " впечатывает " + victim.FirstName + " в унитаз!";
        }

        // ------------------------------------------------------------ linen (structures/bedsheet_bin.dm)

        public const int LinenBinFull = 10, BedsheetCloth = 3;

        public static bool IsBedsheet(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/bedsheet"); }
        static bool IsLinen(ItemDef d) { return IsBedsheet(d) || (d != null && d.type.StartsWith("/obj/item/reagent_containers/rag/towel")); }

        /// <summary>The bin's sheets (m.Sheets), set on first use: 10, none in an /empty bin. m.Beaker is the thing hidden
        /// among the sheets; m.Contents the sheets put back in.</summary>
        public int LinenLeft(Machine m)
        {
            if (!m.FilingFilled) { m.FilingFilled = true; m.Sheets = m.Type != null && m.Type.EndsWith("/empty") ? 0 : LinenBinFull; }
            m.Opened = m.Sheets == 0;                  // the empty bin's look
            return m.Sheets;
        }

        public string UseLinenBin(CrewMember c, Machine m)
        {
            LinenLeft(m);
            ItemEntity held = c.HeldItem;
            if (held != null && IsLinen(held.Def))
            {
                c.Hands[c.ActiveHand] = null; held.Holder = null;
                StoreIn(m, held);
                m.Sheets++; m.Opened = false;
                return "Вы кладёте " + held.Def.name + " в корзину.";
            }
            if (held != null)
            {
                if (m.Sheets <= 0 || m.Beaker != null || held.Def.wclass >= 4) return null;
                c.Hands[c.ActiveHand] = null; held.Holder = null;
                StoreIn(m, held);
                m.Contents.Remove(held);
                m.Beaker = held;
                return "Вы прячете " + held.Def.name + " между простынями.";
            }
            if (m.Sheets <= 0) return "В корзине нет белья.";
            m.Sheets--;
            ItemEntity sheet = null;
            for (int i = m.Contents.Count - 1; i >= 0; i--) if (IsLinen(m.Contents[i].Def)) { sheet = m.Contents[i]; m.Contents.RemoveAt(i); sheet.Container = null; break; }
            if (sheet == null)
            {
                string type = m.Type != null && m.Type.Contains("/towel") ? "/obj/item/reagent_containers/rag/towel" : "/obj/item/bedsheet";
                sheet = SpawnItem(type, m.Center);
                if (sheet == null) return null;
                RemoveFromCell(sheet);
            }
            sheet.Holder = c; c.Hands[c.ActiveHand] = sheet;
            string msg = "Вы достаёте " + sheet.Def.name + " из корзины.";
            if (m.Beaker != null)
            {
                ItemEntity h = m.Beaker; m.Beaker = null;
                h.Container = null; h.Pos = m.Center; AddToCell(h);
                if (ItemsChanged != null) ItemsChanged(m.Cell);
                msg += " Из простыни выпадает " + h.Def.name + "!";
            }
            m.Opened = m.Sheets == 0;
            return msg;
        }

        /// <summary>attack_self: down on the floor, covering whoever lies there, or smoothed out beneath.</summary>
        public string CoverWithBedsheet(CrewMember c, ItemEntity sheet)
        {
            Drop(c, sheet);
            sheet.On = !sheet.On;
            return sheet.On ? "Вы укрываетесь простынёй." : "Вы расстилаете простыню под собой.";
        }

        /// <summary>attackby wirecutters or anything sharp: 3 pieces of cloth (6 from a double sheet).</summary>
        public string TearBedsheet(CrewMember c, ItemEntity sheet, ItemEntity tool)
        {
            if (!(tool.Def.tool == "wirecutter" || tool.Def.sharp)) return null;
            int n = BedsheetCloth * (sheet.Def.type.Contains("/double") ? 2 : 1);
            Vector2 at = c.Position;
            Destroy(sheet);
            ItemEntity cloth = SpawnItem("/obj/item/stack/sheet/cloth", at);
            if (cloth != null) cloth.Amount = n;
            return "Вы разрываете простыню на ткань (" + n + ").";
        }

        // ------------------------------------------------------------ broom

        readonly Dictionary<CrewMember, Int2> broomCells = new Dictionary<CrewMember, Int2>();

        /// <summary>two_handed: wield with the other hand free.</summary>
        public string WieldBroom(CrewMember c, ItemEntity broom)
        {
            if (broom.On) { broom.On = false; return "Вы перехватываете метлу одной рукой."; }
            if (c.OtherHand != null) return "Нужна свободная вторая рука.";
            broom.On = true;
            return "Вы берёте метлу обеими руками и готовитесь толкать МУСОР.";
        }

        public static Int2 FacingStep(int facing) { return facing == 1 ? new Int2(0, 1) : facing == 2 ? new Int2(1, 0) : facing == 3 ? new Int2(-1, 0) : new Int2(0, -1); }

        /// <summary>sweep(): up to 20 loose items from a tile one tile on (or toward the sweeper on grab intent), into a
        /// disposal bin if one stands on the destination. Returns how many moved.</summary>
        public int Sweep(CrewMember c, Int2 from, bool towardSelf)
        {
            Int2 step = FacingStep(c.Facing);
            Int2 to = towardSelf ? c.Cell : new Int2(from.x + step.x, from.y + step.y);
            if (to == from) return 0;
            Machine bin = MachineAt(to);
            if (bin != null && bin.Cls != "disposal") bin = null;
            if (bin == null && !Map.Passable(to.x, to.y, null)) return 0;
            List<ItemEntity> here = ItemsAt(from);
            if (here == null || here.Count == 0) return 0;
            int n = 0;
            foreach (ItemEntity e in new List<ItemEntity>(here))
            {
                if (e.Def.anchored || e.Holder != null || e.Container != null) continue;
                if (bin != null) { StoreIn(bin, e); bin.Timer = 3f; }
                else
                {
                    RemoveFromCell(e);
                    e.Pos = new Vector2(to.x + 0.5f, to.y + 0.5f) + (e.Pos - new Vector2(from.x + 0.5f, from.y + 0.5f));
                    AddToCell(e);
                }
                if (++n >= BroomPushLimit) break;
            }
            if (n > 0)
            {
                Sfx("thudswoosh", new Vector2(from.x + 0.5f, from.y + 0.5f));
                if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(to); }
            }
            return n;
        }

        void TickBrooms()
        {
            foreach (CrewMember c in Crew)
            {
                ItemEntity h = c.HeldItem;
                bool wielding = h != null && IsBroom(h.Def) && h.On && !c.Dead;
                if (!wielding) { if (h != null && IsBroom(h.Def) && h.On && c.OtherHand != null) h.On = false; broomCells.Remove(c); continue; }
                Int2 last;
                if (broomCells.TryGetValue(c, out last) && last != c.Cell)
                {
                    Sweep(c, last, false);   // do_sweep: the tile you leave...
                    Sweep(c, c.Cell, false); // ...and the one you step on, pushed on ahead of you
                }
                broomCells[c] = c.Cell;
            }
        }
    }
}
