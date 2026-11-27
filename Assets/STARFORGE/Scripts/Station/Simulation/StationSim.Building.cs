using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class CraftRecipe
    {
        public string Name, Result;
        public int Cost, Yield;
        public float Time;
        public string Category = "";                  // BM stack_recipe_list title ("beds", "sofas"...)
        public bool OnFloor, OnePerTurf, Structure;   // a structure is put down, not handed over
        public int MaxYield = 1;
    }

    /// <summary>
    /// Building after BlueMoon: metal sheets are crafted into rods and floor tiles; rods over space make a lattice you
    /// can walk on, a tile on the lattice makes plating (the tile is sealed and holds air), another tile covers the
    /// plating with a floor; a crowbar pries the floor tile back up, wirecutters take the lattice apart.
    /// Ammunition: ballistic guns hold rounds in a detachable magazine or an internal one (revolvers, shotguns),
    /// fire runs them down, magazines and ammo boxes reload them. And moving people: drag someone onto a chair to seat
    /// them, onto a bed or table to lay them down, onto yourself (aggressive grab) to carry them on your shoulders.
    /// </summary>
    public partial class StationSim
    {
        // ------------------------------------------------------------ turfs

        int latticeSprite = -2, platingSprite = -2, floorSprite = -2;

        void FindTurfSprites()
        {
            if (latticeSprite != -2) return;
            StationFile f = Map.File;
            // A lone lattice (no lattice neighbours) is the unsmoothed sprite a fresh one should use.
            HashSet<int> lat = new HashSet<int>();
            foreach (StationObject o in f.objects) if (o.kind == "lattice" && !o.type.Contains("catwalk")) lat.Add(o.x + o.y * f.width);
            latticeSprite = -1;
            int fallback = -1;
            foreach (StationObject o in f.objects)
            {
                if (o.kind != "lattice" || o.type.Contains("catwalk")) continue;
                if (fallback < 0) fallback = o.s;
                int i = o.x + o.y * f.width;
                if (!lat.Contains(i - 1) && !lat.Contains(i + 1) && !lat.Contains(i - f.width) && !lat.Contains(i + f.width)) { latticeSprite = o.s; break; }
            }
            if (latticeSprite < 0) latticeSprite = fallback;
            Dictionary<int, int> pl = new Dictionary<int, int>(), fl = new Dictionary<int, int>();
            HashSet<int> plating = new HashSet<int>(f.plating);
            for (int i = 0; i < f.turfKind.Length; i++)
            {
                if (f.turfKind[i] != StationFile.TurfFloor || f.turfSprite[i] < 0) continue;
                // the station's own plating and floor tiles (Lavaland's basalt is "plating" too, and there is far more of it)
                if (!OnStation(i % f.width, i / f.width)) continue;
                Dictionary<int, int> d = plating.Contains(i) ? pl : fl;
                int n; d.TryGetValue(f.turfSprite[i], out n); d[f.turfSprite[i]] = n + 1;
            }
            platingSprite = Most(pl);
            floorSprite = Most(fl);
        }

        static int Most(Dictionary<int, int> d)
        {
            int best = -1, bn = 0;
            foreach (KeyValuePair<int, int> kv in d) if (kv.Value > bn) { bn = kv.Value; best = kv.Key; }
            return best;
        }

        public int LatticeSprite { get { FindTurfSprites(); return latticeSprite; } }

        public static bool IsRods(ItemDef d) { return d.type.StartsWith("/obj/item/stack/rods"); }
        public static bool IsFloorTile(ItemDef d) { return d.type.StartsWith("/obj/item/stack/tile") && !d.type.Contains("brass"); }
        public static bool IsMetalSheet(ItemDef d) { return d.type.StartsWith("/obj/item/stack/sheet/metal"); }

        public bool HasLattice(int i)
        {
            if (Map.Lattice.Contains(i)) return true;
            foreach (int k in Map.ObjectsAt(i % Map.Width, i / Map.Width)) if (!Map.Removed[k] && Map.File.objects[k].kind == "lattice") return true;
            return false;
        }

        bool IsPlating(int i) { return System.Array.IndexOf(Map.File.plating, i) >= 0; }

        /// <summary>BM turf.intact: cables and pipes under a floor tile can't be reached (or seen without a T-ray) until
        /// the tile is pried up; on bare plating, lattice or open space they lie exposed.</summary>
        public bool UnderfloorExposed(Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return false;
            int i = Map.Index(cell.x, cell.y);
            int t = Map.File.turfKind[i];
            if (t == StationFile.TurfWall) return false;
            return t != StationFile.TurfFloor || IsPlating(i) || Breaches.Contains(i);
        }

        /// <summary>An explosion strips the tile off a floor (floor/ex_act → ScrapeAway to plating).</summary>
        public void StripTile(Int2 cell)
        {
            int i = Map.Index(cell.x, cell.y);
            if (Map.File.turfKind[i] != StationFile.TurfFloor || IsPlating(i)) return;
            if (platingSprite == -2) FindTurfSprites();
            if (platingSprite >= 0) Map.File.turfSprite[i] = platingSprite;
            SetPlating(i, true);
            Map.RecomputeCell(cell.x, cell.y);
            if (ObjectsChanged != null) ObjectsChanged(cell);
        }

        void SetPlating(int i, bool on)
        {
            // BM turf decals (tile colours, stripes, arrows) are part of the floor tile: they go with it (ChangeTurf)
            if (on && Map.File.turfKind[i] == StationFile.TurfFloor && System.Array.IndexOf(Map.File.plating, i) < 0)
                foreach (int k in Map.ObjectsAt(i % Map.Width, i / Map.Width).ToArray())
                    if (!Map.Removed[k] && Map.File.objects[k].type != null && Map.File.objects[k].type.StartsWith("/obj/effect/turf_decal")) Map.RemoveObject(k);
            List<int> l = new List<int>(Map.File.plating);
            if (on && !l.Contains(i)) l.Add(i);
            if (!on) l.Remove(i);
            Map.File.plating = l.ToArray();
            platingTiles = null;   // footsteps cache
        }

        /// <summary>What the held item would do on this tile: a label for the progress bar, or null.</summary>
        public string BuildLabel(CrewMember c, Int2 cell, ItemEntity h, out float seconds)
        {
            seconds = 0f;
            if (h == null || !Map.InBounds(cell.x, cell.y)) return null;
            int i = Map.Index(cell.x, cell.y);
            int turf = Map.File.turfKind[i];
            bool space = turf == StationFile.TurfSpace;
            if (IsRods(h.Def) && space && !HasLattice(i)) { seconds = 1f; return "Укладываете решётку"; }
            if (IsFloorTile(h.Def))
            {
                if (space && HasLattice(i)) { seconds = 1.5f; return "Кладёте покрытие на решётку"; }
                if (turf == StationFile.TurfFloor && Breaches.Contains(i)) { seconds = 2f; return "Заделываете пробоину плиткой"; }
                if (turf == StationFile.TurfFloor && IsPlating(i)) { seconds = 1f; return "Кладёте плитку"; }
            }
            if (h.Def.tool == "crowbar" && turf == StationFile.TurfFloor && !IsPlating(i) && !Breaches.Contains(i) && !Map.IsSolid(cell.x, cell.y) && DoorOrMachineFree(cell))
            { seconds = 0f; return "Поддеваете плитку"; }
            if (h.Def.tool == "wirecutter" && space && Map.Lattice.Contains(i)) { seconds = 1.5f; return "Разбираете решётку"; }
            if (h.Def.type.StartsWith(DuctStack) && turf == StationFile.TurfFloor && !DuctAt(cell)) { seconds = 0.5f; return "Прокладываете канал"; }   // stack/ducts afterattack
            if (h.Def.tool == "wrench" && DuctAt(cell) && MachineAt(cell) == null) { seconds = 0.5f; return "Откручиваете канал"; }
            return null;
        }

        bool DoorOrMachineFree(Int2 cell) { return Map.DoorAt(cell.x, cell.y) == null && MachineAt(cell) == null; }

        /// <summary>Does the building step (after the progress bar). Returns the message for the player.</summary>
        public string Build(CrewMember c, Int2 cell, ItemEntity h)
        {
            float t;
            string label = BuildLabel(c, cell, h, out t);
            if (label == null) return "Здесь это не сработает.";
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.9f) return "Слишком далеко.";
            if (h.Def.type.StartsWith(DuctStack)) return DuctStackOn(c, cell, h) ?? "Здесь уже есть канал.";
            if (h.Def.tool == "wrench" && DuctAt(cell)) return WrenchDuct(c, cell) ?? "Здесь нет канала.";
            if (Crew.Exists(o => o != c && o.Cell == cell && !IsRods(h.Def))) return "Мешает человек на клетке.";
            FindTurfSprites();
            int i = Map.Index(cell.x, cell.y);
            StationFile f = Map.File;
            string msg;
            if (IsRods(h.Def))
            {
                Map.Lattice.Add(i);
                UseStack(c, h, 1);
                Sfx("tap", c.Position);
                msg = "Решётка уложена: по ней можно ходить (но это всё ещё космос).";
            }
            else if (IsFloorTile(h.Def) && f.turfKind[i] == StationFile.TurfSpace)
            {
                f.turfKind[i] = StationFile.TurfFloor;
                f.turfSprite[i] = platingSprite;
                Map.Lattice.Remove(i);
                foreach (int k in Map.ObjectsAt(cell.x, cell.y).ToArray()) if (f.objects[k].kind == "lattice") Map.RemoveObject(k);
                SetPlating(i, true);
                Atmos.Seal(i, false);
                UseStack(c, h, 1);
                Sfx("step_plating", c.Position);
                msg = "Покрытие уложено: клетка герметична.";
            }
            else if (IsFloorTile(h.Def) && Breaches.Contains(i))
            {
                SealBreach(cell);
                foreach (StationTask task in Tasks) if (!task.Done && task.Kind == TaskKind.SealBreach && task.Cell == cell) task.Done = true;
                UseStack(c, h, 1);
                Sfx("step_plating", c.Position);
                msg = "Пробоина заделана.";
            }
            else if (IsFloorTile(h.Def))
            {
                f.turfSprite[i] = TileLook(i, h.Def.type, floorSprite);
                SetPlating(i, false);
                UseStack(c, h, 1);
                Sfx("step_floor", c.Position);
                msg = "Плитка уложена.";
            }
            else if (h.Def.tool == "crowbar")
            {
                string tile = PryTile(i);
                RememberTile(i, tile);
                f.turfSprite[i] = platingSprite;
                SetPlating(i, true);
                SpawnItem(tile, new Vector2(cell.x + 0.5f, cell.y + 0.4f));
                Sfx("crowbar", c.Position);
                msg = "Плитка снята: под ней голое покрытие и кабели.";
            }
            else
            {
                Map.Lattice.Remove(i);
                SpawnItem("/obj/item/stack/rods", new Vector2(cell.x + 0.5f, cell.y + 0.5f));
                Sfx("wirecut", c.Position);
                msg = "Решётка разобрана.";
            }
            Map.RecomputeCell(cell.x, cell.y);
            if (ObjectsChanged != null) ObjectsChanged(cell);
            return msg;
        }

        public void UseStack(CrewMember c, ItemEntity h, int n)
        {
            h.Amount -= n;
            if (h.Amount <= 0) Destroy(h);
        }

        // ------------------------------------------------------------ crafting (metal sheets)

        public static readonly CraftRecipe[] MetalRecipes =
        {
            new CraftRecipe { Name = "Металлические прутья", Result = "/obj/item/stack/rods", Cost = 1, Yield = 2, Time = 0.6f },
            new CraftRecipe { Name = "Напольная плитка", Result = "/obj/item/stack/tile/plasteel", Cost = 1, Yield = 4, Time = 0.8f },
        };

        public List<CraftRecipe> RecipesFor(ItemEntity sheet)
        {
            List<CraftRecipe> l = new List<CraftRecipe>();
            if (sheet == null) return l;
            if (IsWoodPlank(sheet.Def)) l.AddRange(WoodRecipes);
            l = BmRecipesFor(sheet, l);
            if (IsMetalSheet(sheet.Def)) foreach (CraftRecipe m in MetalRecipes) if (!l.Exists(o => o.Result == m.Result)) l.Insert(0, m);
            return l;
        }

        /// <summary>Turns sheets into the recipe's stack (times = how many batches), into the free hand or onto the floor.</summary>
        public string Craft(CrewMember c, ItemEntity sheet, CraftRecipe r, int times)
        {
            if (r.Result == "barricade") return BuildBarricade(c, sheet) ?? "Баррикада готова.";
            if (r.Result == "coffin") { Machine made; return BuildCoffin(c, sheet, out made) ?? "Гроб сколочен."; }
            if (sheet == null || sheet.Holder != c) return "Листы должны быть в руке.";
            if (r.Result.StartsWith("/obj/structure/door_assembly")) return PlaceAirlockAssembly(c, sheet, r.Result, r.Cost);   // BM airlock assembly
            if (r.Result == "/obj/structure/firelock_frame") return PlaceFirelockFrame(c, sheet, r.Cost);
            string framed = PlaceFrame(c, sheet, r.Result, r.Cost);   // girder, machine frame, computer frame (StationSim.Construction)
            if (framed != null) return framed;
            if (r.Structure) return BuildStructure(c, sheet, r) ?? r.Name + ": готово.";
            times = Mathf.Min(times, sheet.Amount / r.Cost);
            if (times <= 0) return "Не хватает листов: нужно " + r.Cost + ".";
            ItemDef d = Content.ItemLike(r.Result);
            if (d == null) return "Нет такого предмета: " + r.Result;
            UseStack(c, sheet, r.Cost * times);
            if (d.stack <= 0)
            {
                // a single item per batch (BM res_amount items), the first in the free hand, the rest at the feet
                ItemEntity first = null;
                for (int k = 0; k < Mathf.Min(20, r.Yield * times); k++)
                {
                    ItemEntity it = SpawnItem(d, c.Position + new Vector2((Random01 - 0.5f) * 0.4f, -0.2f), true);
                    if (first == null) first = it;
                }
                if (first != null) PickUp(c, first);
                Sfx("ratchet", c.Position);
                return r.Name + (r.Yield * times > 1 ? " ×" + r.Yield * times : "") + ".";
            }
            // Merge into a matching stack in the hands first.
            foreach (ItemEntity hnd in c.Hands)
                if (hnd != null && hnd.Def == d) { hnd.Amount += r.Yield * times; Sfx("ratchet", c.Position); return r.Name + ": +" + r.Yield * times + " (всего " + hnd.Amount + ")."; }
            ItemEntity e = SpawnItem(d, c.Position, false);
            e.Amount = r.Yield * times;
            Give(c, e);
            Sfx("ratchet", c.Position);
            return r.Name + ": " + e.Amount + " шт.";
        }

        // ------------------------------------------------------------ ammunition

        public static bool IsBallistic(ItemEntity g) { return g != null && g.Def.kind == "gun" && g.Def.type.StartsWith("/obj/item/gun/ballistic") && g.Def.maxAmmo > 0; }

        /// <summary>New guns come loaded, magazines and ammo boxes full.</summary>
        void InitAmmo(ItemEntity e)
        {
            if (IsBallistic(e)) { e.Rounds = e.Def.maxAmmo; e.HasMag = !e.Def.internalMag; }
            else if (e.Def.kind == "ammo") e.Rounds = Mathf.Max(1, e.Def.maxAmmo);
        }

        public static string AmmoText(ItemEntity g)
        {
            if (IsBallistic(g)) return g.Def.internalMag ? g.Rounds + "/" + g.Def.maxAmmo : g.HasMag ? g.Rounds + "/" + g.Def.maxAmmo : "нет магазина";
            if (g != null && g.Def.kind == "ammo") return g.Rounds + "/" + Mathf.Max(1, g.Def.maxAmmo) + " (" + g.Def.caliber + ")";
            return "";
        }

        /// <summary>One round out of the gun, a spent casing on the floor. False (and a dry click) when empty.</summary>
        bool UseRound(CrewMember c, ItemEntity gun)
        {
            if (!IsBallistic(gun)) return true;
            if (gun.Rounds <= 0) { Sfx("tap", c.Position); Notice("*щёлк*", c); return false; }
            gun.Rounds--;
            string casing = gun.Def.caliber == "shotgun" ? "/obj/item/ammo_casing/shotgun" : "/obj/item/ammo_casing";
            ItemEntity sp = SpawnItem(casing, c.Position + new Vector2((Random01 - 0.5f) * 0.8f, -0.3f - Random01 * 0.3f));
            if (sp != null) sp.Rounds = 0;
            return true;
        }

        /// <summary>Ammo into a gun or a magazine: a magazine is swapped in, boxes and speed loaders feed rounds one by one.</summary>
        public string LoadAmmo(CrewMember c, ItemEntity into, ItemEntity ammo)
        {
            if (into == null || ammo == null || ammo.Def.kind != "ammo") return null;
            bool isMag = ammo.Def.type.Contains("/magazine/");
            if (IsBallistic(into))
            {
                if (!into.Def.internalMag)
                {
                    if (!isMag || !ammo.Def.type.StartsWith(into.Def.magType)) return ammo.Def.name + " не подходит к " + into.Def.name + ".";
                    ItemEntity old = null;
                    if (into.HasMag) { old = SpawnItem(into.Def.magType, c.Position); if (old != null) old.Rounds = into.Rounds; }
                    into.Rounds = ammo.Rounds;
                    into.HasMag = true;
                    Destroy(ammo);
                    if (old != null) Give(c, old);
                    Sfx("ratchet", c.Position);
                    return "Магазин вставлен: " + into.Rounds + "/" + into.Def.maxAmmo + (old != null ? ". Старый — в руке." : ".");
                }
                if (ammo.Def.caliber != into.Def.caliber) return "Калибр не тот: нужен " + into.Def.caliber + ".";
                return Transfer(c, ammo, into, into.Def.maxAmmo);
            }
            if (into.Def.kind == "ammo" && into.Def.type.Contains("/magazine/") && !isMag)
            {
                if (ammo.Def.caliber != into.Def.caliber) return "Калибр не тот: нужен " + into.Def.caliber + ".";
                return Transfer(c, ammo, into, into.Def.maxAmmo);
            }
            return null;
        }

        string Transfer(CrewMember c, ItemEntity from, ItemEntity to, int cap)
        {
            int n = Mathf.Min(from.Rounds, cap - to.Rounds);
            if (n <= 0) return to.Rounds >= cap ? to.Def.name + " уже полон." : from.Def.name + " пуст.";
            from.Rounds -= n;
            to.Rounds += n;
            if (from.Rounds <= 0 && (from.Def.maxAmmo <= 1 || from.Def.type.StartsWith("/obj/item/ammo_casing"))) Destroy(from);
            Sfx("ratchet", c.Position);
            return "Заряжено " + n + ": " + to.Def.name + " " + to.Rounds + "/" + cap + ".";
        }

        /// <summary>Drops the magazine out into the free hand (or onto the floor).</summary>
        public string EjectMag(CrewMember c, ItemEntity gun)
        {
            if (!IsBallistic(gun)) return null;
            if (gun.Def.internalMag) return gun.Def.name + ": " + gun.Rounds + "/" + gun.Def.maxAmmo + ". Заряжается патронами по одному.";
            if (!gun.HasMag) return "Магазина нет.";
            ItemEntity mag = SpawnItem(gun.Def.magType, c.Position);
            if (mag == null) return "Не удалось извлечь магазин.";
            mag.Rounds = gun.Rounds;
            gun.Rounds = 0;
            gun.HasMag = false;
            Give(c, mag);
            Sfx("ratchet", c.Position);
            return "Магазин извлечён (" + mag.Rounds + "/" + gun.Def.maxAmmo + ").";
        }

        /// <summary>Bots with an empty gun reload from what they carry.</summary>
        void BotReload(CrewMember c)
        {
            ItemEntity gun = c.FindItem(d => d.kind == "gun" && d.type.StartsWith("/obj/item/gun/ballistic") && d.maxAmmo > 0);
            if (gun == null || gun.Rounds > 0) return;
            ItemEntity ammo = c.FindItem(d => d.kind == "ammo" && (d.type.StartsWith(gun.Def.magType) || (gun.Def.internalMag && d.caliber == gun.Def.caliber)));
            if (ammo == null || ammo.Rounds <= 0) return;
            if (LoadAmmo(c, gun, ammo) != null) Emote(c, "перезаряжает " + gun.Def.name + ".");
        }

        // ------------------------------------------------------------ seats, beds, tables, carrying

        public int SeatAt(Int2 cell, out string kind)
        {
            kind = null;
            foreach (int k in Map.ObjectsAt(cell.x, cell.y))
            {
                if (Map.Removed[k]) continue;
                string kd = Map.File.objects[k].kind;
                if (kd == "seat" || kd == "bed") { kind = kd; return k; }
                if (kd == "machine" && Map.File.objects[k].type.StartsWith("/obj/machinery/stasis")) { kind = "bed"; return k; }   // BM stasis: a bed you buckle onto
                if (kd == "table") { kind = Map.File.objects[k].type.StartsWith("/obj/structure/table/optable") ? "optable" : "table"; return k; }
            }
            return -1;
        }

        /// <summary>What dropping person t onto the cell would do (shown while dragging), or null.</summary>
        public string DropHint(CrewMember a, CrewMember t, Int2 cell, bool ontoSelf)
        {
            if (t == null) return null;
            if (ontoSelf && t != a)
            {
                if (a.IsPlayer && a.Intent != IntentGrab) return "Нужен интент «захват» (3)";
                return a.Grabbing == t && a.GrabLevel >= 2 || t.Lying ? "Взвалить на плечи" : "Нужен крепкий захват (2 раза)";
            }
            if (t == a && ontoSelf) return null;
            string kind;
            SeatAt(cell, out kind);
            string who = t == a ? "" : " " + t.FirstName;
            switch (kind)
            {
                case "seat": return t == a ? "Сесть" : "Усадить" + who;
                case "bed": return t == a ? "Лечь в кровать" : "Уложить" + who + " в кровать";
                case "optable": return "Уложить" + who + " на операционный стол";
                case "table": return a.Intent == IntentHarm && t != a && a.Grabbing == t && a.GrabLevel >= 2 ? "Приложить" + who + " об стол!" : t == a ? "Забраться на стол" : "Положить" + who + " на стол";
            }
            if (t != a && !Map.IsSolid(cell.x, cell.y)) return a.Carrying == t ? "Опустить" + who + " сюда" : "Перетащить" + who + " сюда";
            return null;
        }

        bool CanHandle(CrewMember a, CrewMember t)
        {
            if (t == a) return true;
            if ((t.Position - a.Position).magnitude > 1.7f && a.Carrying != t) return false;
            return a.Grabbing == t || a.PullPerson == t || a.Carrying == t || t.Lying || t.Cuffed || t.BuckledTo >= 0;
        }

        /// <summary>Mouse drop of a person onto a tile (BM MouseDrop): seat, bed, table, operating table, the floor or yourself.</summary>
        public string DropPersonOn(CrewMember a, CrewMember t, Int2 cell, bool ontoSelf)
        {
            if (!HandsFree(a) && t != a) return "Руки заняты или вы не в состоянии.";
            if (!CanHandle(a, t)) return "Сначала схватите " + t.FirstName + " (или тащите Ctrl+клик).";
            if (ontoSelf && t != a) return Carry(a, t);
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - a.Position).magnitude > 1.9f) return "Слишком далеко.";
            string kind;
            int k = SeatAt(cell, out kind);
            if (k >= 0 && Crew.Exists(o => o != t && o.BuckledTo == k)) return "Место занято.";
            if (a.Carrying == t) PutDown(a);
            switch (kind)
            {
                case "seat": Buckle(t, k, false); Notice(t == a ? a.FirstName + " садится." : a.FirstName + " усаживает " + t.FirstName + ".", a); return null;
                case "bed": case "optable": Buckle(t, k, true); Notice(t == a ? a.FirstName + " ложится." : a.FirstName + " укладывает " + t.FirstName + (kind == "bed" ? " в кровать." : " на операционный стол."), a); return null;
                case "table":
                    if (t != a && a.Intent == IntentHarm && a.Grabbing == t && a.GrabLevel >= 2)
                    {
                        t.Position = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
                        t.Brute += 8f;
                        HitBody(a, t, "head", 8f, null, Vector2.down);
                        t.Knockdown = Mathf.Max(t.Knockdown, 3f);
                        Sfx("woodhit", t.Position);
                        Pain(t, 12f);
                        Notice(a.FirstName + " прикладывает " + t.FirstName + " головой об стол!", a);
                        AfterScuffle(a, t, 2);
                        return null;
                    }
                    if (t == a) return ClimbOnto(a, cell) ? null : "Не получается забраться.";
                    ReleaseGrab(a);
                    t.Position = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
                    t.Knockdown = Mathf.Max(t.Knockdown, 2f);
                    Notice(a.FirstName + " кладёт " + t.FirstName + " на стол.", a);
                    return null;
            }
            if (t == a) return "Некуда.";
            if (Map.IsSolid(cell.x, cell.y)) return "Туда нельзя.";
            Unbuckle(t, a);
            t.Position = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            return null;
        }

        public void Buckle(CrewMember t, int k, bool lying)
        {
            Unbuckle(t, null);
            if (t.CarriedBy != null) PutDown(t.CarriedBy);
            if (t.GrabbedBy != null) ReleaseGrab(t.GrabbedBy);
            if (t.PullPerson != null) StopPull(t);
            foreach (CrewMember o in Crew) if (o.PullPerson == t) StopPull(o);
            StationObject o2 = Map.File.objects[k];
            t.BuckledTo = k;
            t.BuckledLying = lying;
            t.Position = new Vector2(o2.x + 0.5f, o2.y + 0.5f);
            t.Velocity = Vector2.zero;
            t.Resting = false;
            t.Path.Clear();
            t.Travelling = false;
            int dir = o2.dir;
            t.Facing = dir == 1 ? 1 : dir == 4 ? 2 : dir == 8 ? 3 : 0;
            Sfx("tap", t.Position);
        }

        public void Unbuckle(CrewMember t, CrewMember by)
        {
            if (t.BuckledTo < 0) return;
            t.BuckledTo = -1;
            t.BuckledLying = false;
            if (by != null && by != t) Notice(by.FirstName + " отстёгивает " + t.FirstName + ".", by);
        }

        /// <summary>Fireman carry: the person goes over your shoulders; you are slower and your hands are busy holding them.</summary>
        public string Carry(CrewMember a, CrewMember t)
        {
            if (t == a || a.IsSilicon || t.IsSilicon && t.BodySprite != null) return "Это не поднять.";
            if (a.Carrying != null) return "Вы уже кого-то несёте.";
            if (a.IsPlayer && a.Intent != IntentGrab) return "Взвалить на плечи можно только с интентом «захват» (3), как в BM.";
            if (!(a.Grabbing == t && a.GrabLevel >= 2) && !t.Lying) return "Сначала крепко схватите (захват два раза) или дождитесь, пока " + t.FirstName + " упадёт.";
            if ((t.Position - a.Position).magnitude > 1.7f) return "Слишком далеко.";
            Unbuckle(t, null);
            ReleaseGrab(a);
            StopPull(a);
            a.Carrying = t;
            t.CarriedBy = a;
            Sfx("swing", a.Position);
            Notice(a.FirstName + " взваливает " + t.FirstName + " себе на плечи.", a);
            return null;
        }

        public void PutDown(CrewMember a)
        {
            CrewMember t = a.Carrying;
            if (t == null) return;
            a.Carrying = null;
            t.CarriedBy = null;
            t.Position = a.Position + new Vector2(0f, -0.1f);
            if (t.Piggyback) { t.Piggyback = false; Notice(t.FirstName + " спрыгивает со спины " + a.FirstName + ".", a); return; }
            t.Knockdown = Mathf.Max(t.Knockdown, 1f);
            Notice(a.FirstName + " опускает " + t.FirstName + " на пол.", a);
        }

        /// <summary>Per tick: buckled people stay on their seat, carried people ride on the carrier's shoulders.</summary>
        void TickBuckle(CrewMember c, float dt)
        {
            if (c.BuckledTo >= 0)
            {
                if (Map.Removed[c.BuckledTo] || c.Dead && !c.BuckledLying) { Unbuckle(c, null); return; }
                StationObject o = Map.File.objects[c.BuckledTo];
                c.Position = new Vector2(o.x + 0.5f, o.y + 0.5f);
                c.Velocity = Vector2.zero;
                // Bots get up on their own after a while unless restrained or out cold.
                if (!c.IsPlayer && c.CanAct && !c.Cuffed && c.Obj.Kind != ObjKind.Eat && Random01 < dt * 0.03f) Unbuckle(c, null);
            }
            if (c.Carrying != null)
            {
                CrewMember t = c.Carrying;
                if (!c.CanAct || c.Lying || t.CarriedBy != c) { PutDown(c); return; }
                t.Position = c.Position;
                t.Velocity = Vector2.zero;
                if (!t.IsPlayer && t.CanAct && !t.Cuffed && Random01 < dt * 0.08f) { Notice(t.FirstName + " вырывается и спрыгивает с плеч!", t); PutDown(c); }
            }
        }
    }
}
