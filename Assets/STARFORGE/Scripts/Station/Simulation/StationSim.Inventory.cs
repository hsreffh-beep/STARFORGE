using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// SS13 inventory: body slots, belt, ID, back, pockets and suit storage; one active hand that does the work.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] BodySlots = { "uniform", "suit", "feet", "gloves", "ears", "eyes", "mask", "head", "neck" };
        public static readonly string[] BeltSlots = { "id", "belt", "back", "pocket_l", "pocket_r", "suit_storage" };

        public static string SlotName(string s)
        {
            switch (s)
            {
                case "uniform": return "Форма";
                case "suit": return "Костюм";
                case "feet": return "Обувь";
                case "gloves": return "Перчатки";
                case "ears": return "Уши";
                case "eyes": return "Очки";
                case "mask": return "Маска";
                case "head": return "Голова";
                case "id": return "ID-карта";
                case "belt": return "Пояс";
                case "back": return "Спина";
                case "pocket_l": return "Карман";
                case "pocket_r": return "Карман";
                case "suit_storage": return "Хранилище";
                case "neck": return "Шея";
                default: return s;
            }
        }

        public bool Fits(CrewMember c, ItemEntity e, string slot)
        {
            switch (slot)
            {
                case "pocket_l": case "pocket_r": return e.Def.wclass <= 2;
                case "suit_storage": return c.Worn.ContainsKey("suit") && e.Def.wclass <= 3;
                case "id": return e.Def.kind == "id" || e.Def.slot == "id";
                default: return e.Def.slot == slot;
            }
        }

        /// <summary>Puts the item in the active hand into a slot.</summary>
        public string PutInSlot(CrewMember c, string slot)
        {
            ItemEntity e = c.HeldItem;
            if (e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            ItemEntity old;
            if (c.Worn.TryGetValue(slot, out old) && old != null) return SlotName(slot) + ": занято.";
            if (!Fits(c, e, slot)) return e.Def.name + " сюда не помещается.";
            c.Hands[c.ActiveHand] = null;
            c.Worn[slot] = e;
            e.Holder = c;
            if (slot == "back") OnBackOn(c, e);
            return null;
        }

        /// <summary>A bag (or a MOD with a storage module) on the back: what it carries becomes the backpack.</summary>
        void OnBackOn(CrewMember c, ItemEntity e)
        {
            foreach (ItemEntity i in e.Contents) { i.InItem = null; i.Holder = c; c.Backpack.Add(i); }
            e.Contents.Clear();
            if (e.Mod != null) e.Mod.Wearer = c;
        }

        /// <summary>The bag comes off: its contents go with it (BM storage stays in the item); a MOD retracts its pieces.</summary>
        void OnBackOff(CrewMember c, ItemEntity e)
        {
            if (e.Mod != null) OnModRemoved(c, e);
            foreach (ItemEntity i in c.Backpack) { i.Holder = null; i.InItem = e; e.Contents.Add(i); }
            c.Backpack.Clear();
        }

        /// <summary>Takes the item from a slot into the active hand (it must be free).</summary>
        public string TakeFromSlot(CrewMember c, string slot)
        {
            ItemEntity e;
            if (!c.Worn.TryGetValue(slot, out e) || e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (c.HeldItem != null) return "Рука занята.";
            ModSuitState wm = WornMod(c);
            if (wm != null && System.Array.IndexOf(wm.Parts, e) >= 0) return "Это часть MOD — сверните её на панели костюма.";
            c.Worn.Remove(slot);
            if (slot == "back") OnBackOff(c, e);
            c.Hands[c.ActiveHand] = e;
            if (slot == "uniform")   // pockets and the ID fall out with the jumpsuit, like in SS13
                foreach (string s in new[] { "pocket_l", "pocket_r" })
                {
                    ItemEntity p;
                    if (c.Worn.TryGetValue(s, out p) && p != null) { c.Worn.Remove(s); p.Holder = null; p.Pos = c.Position; AddToCell(p); if (ItemsChanged != null) ItemsChanged(c.Cell); }
                }
            return null;
        }

        /// <summary>BM Adjacent(): on your tile or one of the eight around it, not through a window or wall edge (or within 1.6 for loose positions).</summary>
        /// <summary>BM turf/Adjacent: your own tile or a neighbouring one that is not a wall; a diagonal one only when
        /// one of the two tiles beside the corner is open; never through a window's edge.</summary>
        public bool Adjacent(CrewMember c, Vector2 pos) { return AdjacentCells(c.Cell, Cell(pos)); }

        public bool AdjacentCells(Int2 a, Int2 b) { return AdjacentCells(a, b, false); }

        /// <summary>targetSolid: the tile itself may be a wall (hitting or working on it), only the way to it must be open.</summary>
        public bool AdjacentCells(Int2 a, Int2 b, bool targetSolid)
        {
            if (a == b) return true;
            int dx = b.x - a.x, dy = b.y - a.y;
            if (Mathf.Abs(dx) > 1 || Mathf.Abs(dy) > 1) return false;
            if (!targetSolid && Blocks(b)) return false;
            if (dx != 0 && dy != 0)
            {
                bool viaX = !Blocks(new Int2(a.x + dx, a.y)) && !Map.EdgeBlocked(a.x, a.y, a.x + dx, a.y) && !Map.EdgeBlocked(a.x + dx, a.y, b.x, b.y);
                bool viaY = !Blocks(new Int2(a.x, a.y + dy)) && !Map.EdgeBlocked(a.x, a.y, a.x, a.y + dy) && !Map.EdgeBlocked(a.x, a.y + dy, b.x, b.y);
                return viaX || viaY;
            }
            return !Map.EdgeBlocked(a.x, a.y, b.x, b.y);
        }

        /// <summary>A wall, a full window or a shut door between you and what is on that tile (tables and racks hold things, they do not hide them).</summary>
        bool Blocks(Int2 t)
        {
            if (!Map.InBounds(t.x, t.y)) return true;
            if (Map.File.turfKind[Map.Index(t.x, t.y)] != StationFile.TurfFloor && !Map.Lattice.Contains(Map.Index(t.x, t.y)) && Map.IsSolid(t.x, t.y)) return true;
            DoorState d = Map.DoorAt(t.x, t.y);
            if (d != null && !d.Open) return true;
            if (Map.IsSolid(t.x, t.y) && !Map.IsTable(t.x, t.y))
            {
                // a dense object: a wall-like one (full window, grille) blocks; a dense machine or closet does not hide what sits on it
                foreach (int k in Map.ObjectsAt(t.x, t.y))
                {
                    if (Map.Removed[k]) continue;
                    StationObject o = Map.File.objects[k];
                    if (o.dense && (o.kind == "window" || o.kind == "grille" || o.kind == "wall")) return true;
                }
            }
            return false;
        }

        /// <summary>The player picks up only into the active hand; a busy hand does not pass the item to the other one.</summary>
        public string PickUpActive(CrewMember c, ItemEntity e)
        {
            if (e == null) return null;
            if (e.Def.anchored) return e.Def.name + " не сдвинуть с места.";
            if (c.HeldItem != null) return "Рука занята: " + c.HeldItem.Def.name + ".";
            if (c.BrokenArm[c.ActiveHand]) { Pain(c, 15f); return "Рука сломана: пальцы не держат. Нужен костоправ (X — сменить руку)."; }
            if (!Adjacent(c, e.Pos)) return "Слишком далеко.";
            if (!HandsFree(c)) return "Вы не можете это сделать.";
            if (e.Container != null) { e.Container.Contents.Remove(e); e.Container = null; }
            else RemoveFromCell(e);
            if (ItemsChanged != null) ItemsChanged(Cell(e.Pos));
            c.Hands[c.ActiveHand] = e;
            e.Holder = c;
            if (!string.IsNullOrEmpty(e.Origin) && e.Origin != c.Department && IsRestrictedOrigin(e.Origin) && !EntitledTo(c, e.Origin))
                ReportCrime(c, CrimeKind.Theft, "кража: " + e.Def.name, 1);
            e.Origin = "";
            return null;
        }

        public string StoreInBackpack(CrewMember c)
        {
            ItemEntity e = c.HeldItem;
            if (e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (e.Def.wclass > 3) return e.Def.name + " слишком большой для рюкзака.";
            int cap = BackCapacity(c);
            if (cap == 0) return c.Worn.ContainsKey("back") ? "Без модуля хранения в MOD ничего не положить." : "На спине нет рюкзака.";
            if (c.Backpack.Count >= cap) return "Рюкзак полон.";
            c.Hands[c.ActiveHand] = null;
            c.Backpack.Add(e);
            return null;
        }

        public string TakeFromBackpack(CrewMember c, ItemEntity e)
        {
            if (!c.Backpack.Contains(e)) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (c.HeldItem != null) return "Рука занята.";
            c.Backpack.Remove(e);
            c.Hands[c.ActiveHand] = e;
            return null;
        }

        /// <summary>Puts the held item on a table (or the floor) at the cell.</summary>
        /// <summary>Help intent: the item goes exactly where the cursor points on the table.</summary>
        public bool PlaceAtPos(CrewMember c, Vector2 at)
        {
            Int2 cell = Cell(at);
            ItemEntity e = c.HeldItem;
            if (e == null || !HandsFree(c) || !AdjacentCells(c.Cell, cell)) return false;
            Unhold(c, e);
            e.Pos = new Vector2(Mathf.Clamp(at.x, cell.x + 0.2f, cell.x + 0.8f), Mathf.Clamp(at.y, cell.y + 0.2f, cell.y + 0.85f));
            AddToCell(e);
            if (ItemsChanged != null) ItemsChanged(cell);
            return true;
        }

        public bool PlaceAt(CrewMember c, Int2 cell)
        {
            ItemEntity e = c.HeldItem;
            if (e == null || !HandsFree(c) || !AdjacentCells(c.Cell, cell)) return false;
            Unhold(c, e);
            e.Pos = new Vector2(cell.x + 0.5f + (Random01 - 0.5f) * 0.3f, cell.y + 0.55f + (Random01 - 0.5f) * 0.2f);
            AddToCell(e);
            if (ItemsChanged != null) ItemsChanged(cell);
            return true;
        }

        /// <summary>Throws the held item toward a point: it flies up to 6 tiles, hits the first person on the way.</summary>
        public string Throw(CrewMember c, Vector2 target)
        {
            ItemEntity e = c.HeldItem;
            if (e != null && !HandsFree(c)) return "Вы не можете этого сделать.";
            if (e == null) return "Нечего бросать.";
            if (e.Def.anchored) return null;
            Vector2 dir = target - c.Position;
            float dist = Mathf.Min(ThrowRange(e), dir.magnitude);
            dir.Normalize();
            Unhold(c, e);
            Vector2 p = c.Position;
            CrewMember hit = null;
            for (float t = 0.5f; t <= dist; t += 0.25f)
            {
                Vector2 q = c.Position + dir * t;
                if (Map.IsSolid(Mathf.FloorToInt(q.x), Mathf.FloorToInt(q.y)))
                {
                    ThrownInto(e, Cell(q), q, c);
                    break;
                }
                p = q;
                hit = Crew.Find(o => o != c && !o.Dead && (o.Position - q).magnitude < 0.45f);
                if (hit != null) break;
            }
            e.Pos = p;
            AddToCell(e);
            ZoneItemLanded(e, p);   // a bolt onto an anomaly sets it off (StationSim.Zone)
            if (hit == null && Weightless(p)) StartDrift(e, dir * 3.5f);   // zero-g: it keeps going (StationSim.Drift)
            Splash(e, p);
            if (ItemsChanged != null) ItemsChanged(Cell(p));
            Notice(c.FirstName + " бросает " + e.Def.name + (hit != null ? " в " + hit.FirstName + "!" : "."), c);
            if (hit != null && ForceOf(e) > 0)
            {
                float tf = Mathf.Max(ThrowForceOf(e), ForceOf(e) * 0.6f);
                hit.Brute += tf * (1f - ArmorOf(hit, "chest", 0) / 100f);
                if (e.Def.sharp && tf >= 8f) Wound(hit, "chest", 0.4f);
                hit.HitAnim = 0.3f;
                Sfx(tf >= 8f ? "genhit" : "tap", hit.Position);
                AfterScuffle(c, hit, ForceOf(e) > 10 ? 2 : 1);
            }
            if (hit != null) TryEmbed(e, hit);   // taped things stick (StationSim.Tape)
            if (hit != null && IsPaperPlane(e.Def)) PaperPlaneHit(e, hit, c);
            return null;
        }

        /// <summary>How far an item flies: light things across the room, a toolbox a few tiles, a crate barely (BM throw_range by w_class).</summary>
        public static float ThrowRange(ItemEntity e)
        {
            int w = e.Def.wclass;
            float r = w <= 1 ? 7f : w == 2 ? 6.5f : w == 3 ? 5f : w == 4 ? 3.2f : 2f;
            if (e.Def.kind == "sheet" || e.Amount > 10) r = Mathf.Min(r, 4f);
            return r;
        }

        /// <summary>A thrown item hits something solid: windows, grilles and barricades take its throw force; heavy ones clang off walls.</summary>
        void ThrownInto(ItemEntity e, Int2 cell, Vector2 at, CrewMember by)
        {
            float tf = Mathf.Max(ThrowForceOf(e), ForceOf(e) * 0.6f) + (e.Def.wclass >= 4 ? 6f : 0f);
            foreach (int k in Map.ObjectsAt(cell.x, cell.y).ToArray())
            {
                if (Map.Removed[k] || !Breakable(Map.File.objects[k])) continue;
                if (tf < 3f) { Sfx("tap", at); return; }
                float left = Integrity(k) - tf;
                objIntegrity[k] = left;
                Sfx(Map.File.objects[k].kind == "window" ? "glasshit" : "grillehit", at);
                if (objIntegrity[k] <= 0f) Break(k, by);
                return;
            }
            Sfx(tf >= 8f ? "clangsmall" : "tap", at);
            if (Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfWall && tf >= 12f) DamageWall(cell, tf * 0.3f, by, "blunt", at);
        }

        /// <summary>Climbing onto a table or counter (BM: drag yourself onto it), after a short action.</summary>
        public bool ClimbOnto(CrewMember c, Int2 cell)
        {
            if (!Map.IsTable(cell.x, cell.y) || !HandsFree(c) || !AdjacentCells(c.Cell, cell)) return false;
            DoorState shut = Map.DoorAt(cell.x, cell.y);
            if (shut != null && !shut.Open) return false;   // a closed shutter or windoor over the counter
            if (Map.EdgeBlocked(c.Cell.x, c.Cell.y, cell.x, cell.y)) return false;
            c.Position = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            return true;
        }
    }
}
