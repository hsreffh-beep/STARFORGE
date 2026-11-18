using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Admin tools after BlueMoon (player panel actions, smites, buildmode turf editing, invisimin) and Barotrauma's
    /// debug console (explosion, fire, gas, heal, revive, control, fixitems, fixhulls). Also the screen shake requests.
    /// </summary>
    public partial class StationSim
    {
        public bool AdminInvisible;          // F8: bots do not notice the player (no crimes, no greetings)
        public bool CrewAiDisabled;          // console: disablecrewai
        public float PendingShake;           // camera shake asked by the simulation (explosions, walls breaking)

        /// <summary>Shakes the camera when the player is close enough to feel it.</summary>
        public void Shake(Vector2 at, float amount)
        {
            if (Player == null) return;
            float d = (Player.Position - at).magnitude;
            float k = amount * Mathf.Clamp01(1f - d / 14f);
            if (k > PendingShake) PendingShake = k;
        }

        public CrewMember FindCrew(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string q = name.ToLowerInvariant();
            if (q == "me" || q == "я") return Player;
            CrewMember best = null;
            foreach (CrewMember c in Crew)
            {
                string n = c.Name.ToLowerInvariant();
                if (n == q) return c;
                if (best == null && (n.StartsWith(q) || n.Contains(q) || c.JobName.ToLowerInvariant().StartsWith(q))) best = c;
            }
            return best;
        }

        /// <summary>BM "Rejuvenate": everything healed, limbs and organs back, revived.</summary>
        public void Rejuvenate(CrewMember c)
        {
            c.Brute = c.Burn = c.Oxy = c.Tox = 0f;
            c.StaminaLoss = 0f; c.StamCrit = 0f; c.Stun = 0f; c.Knockdown = 0f;
            c.Dead = false; c.WasDead = false;
            c.BloodVolume = 560f;
            c.BodyTemp = BodyTempNormal;
            for (int i = 0; i < c.Bleed.Length; i++) c.Bleed[i] = 0f;
            for (int i = 0; i < c.Organ.Length; i++) { c.Organ[i] = 0f; c.OrganMissing[i] = false; }
            for (int i = 0; i < c.Limb.Length; i++) { c.Limb[i] = 0f; c.LimbMissing[i] = false; }
            for (int i = 0; i < c.BrokenArm.Length; i++) c.BrokenArm[i] = false;
            c.Fractured = false; c.Disfigured = false; c.Alcohol = 0f; c.Nausea = 0f;
            c.Integrity = 100f; c.Charge = 100f;
            c.Cuffed = false; c.EscortedBy = null; c.Torpor = false; c.Mesmerized = 0f;
            c.Surgery = null;
            c.Chem = null;   // BM fully_heal purges the reagents
        }

        public void Kill(CrewMember c)
        {
            if (c.Dead) return;
            c.Oxy = Mathf.Max(c.Oxy, 200f);
            Die(c);
        }

        public void Teleport(CrewMember c, Vector2 to)
        {
            if (c.CarriedBy != null) PutDown(c.CarriedBy);
            if (c.InMachine != null) EjectOccupant(c.InMachine, false);
            Unbuckle(c, null);
            c.Position = to;
            c.Path.Clear();
            c.Travelling = false;
            Effect("anim:fx_point", to + new Vector2(0f, 0.6f), to, Color.white, 0.6f);
            Sfx("bamf", to);
        }

        /// <summary>Barotrauma "control": the player takes over another body; the old one is left to the AI.</summary>
        public string Possess(CrewMember c)
        {
            if (c == null) return "Нет такого человека.";
            if (c == Player) return "Это уже вы.";
            if (c.IsSilicon) return "В киборга вселиться нельзя.";
            CrewMember old = Player;
            if (old != null) { old.IsPlayer = false; old.Path.Clear(); old.Travelling = false; old.Blocking = false; }
            c.IsPlayer = true;
            c.Path.Clear();
            c.Travelling = false;
            Player = c;
            return null;
        }

        // ------------------------------------------------------------ smites (BM /datum/smite)

        public static readonly string[] SmiteIds = { "lightning", "fireball", "gib", "bonk", "brain_damage", "boneless", "bloodless", "fry", "rod", "supply_pod", "pie", "knot_shoes", "dock_pay", "scarify", "tabletide" };
        public static readonly string[] SmiteNames = { "Молния", "Огненный шар", "Разорвать (gib)", "Бонк", "Повреждение мозга", "Без костей", "Обескровить", "Поджарить", "Неподвижный стержень", "Капсула снабжения", "Торт в лицо", "Связать шнурки", "Вычесть зарплату", "Шрамы", "Приложить об стол" };

        public string Smite(CrewMember t, string id)
        {
            if (t == null) return "Нет цели.";
            Vector2 at = t.Position;
            switch (id)
            {
                case "lightning":
                    Effect("tracer", at + new Vector2(Random01 - 0.5f, 9f), at, new Color(0.75f, 0.85f, 1f), 0.4f);
                    Effect("spark", at, at, new Color(0.8f, 0.9f, 1f), 0.5f);
                    Sfx("zap", at); Sfx("explosionfar", at);
                    t.Burn += 35f; t.Stun = Mathf.Max(t.Stun, 5f); t.Knockdown = Mathf.Max(t.Knockdown, 5f);
                    Pain(t, 30f); Shake(at, 0.5f);
                    Notice("С неба бьёт молния в " + t.FirstName + "!", t);
                    break;
                case "fireball":
                    Explosion(at, 2, 0.5f, true, null);
                    break;
                case "gib":
                    for (int z = 1; z < 6; z++) if (!t.LimbMissing[z]) Dismember(t, z, RandInCircle().normalized, null);
                    Disembowel(t, Vector2.down, null);
                    Splatter(t, Vector2.zero, 14);
                    Kill(t);
                    Sfx("explosion1", at); Shake(at, 0.4f);
                    Notice(t.FirstName + " разрывает на части!", t);
                    break;
                case "bonk":
                    t.Brute += 6f; t.Knockdown = Mathf.Max(t.Knockdown, 3f);
                    Sfx("clang1", at);
                    Notice("БОНК! " + t.FirstName + " получает по голове.", t);
                    break;
                case "brain_damage":
                    t.Organ[Brain] = Mathf.Min(99f, t.Organ[Brain] + 60f);
                    Notice(t.FirstName + " глупеет на глазах.", t);
                    break;
                case "boneless":
                    BreakArm(t, 0); BreakArm(t, 1); t.Fractured = true;
                    t.Limb[4] = Mathf.Max(t.Limb[4], 60f); t.Limb[5] = Mathf.Max(t.Limb[5], 60f);
                    t.Knockdown = Mathf.Max(t.Knockdown, 4f);
                    Sfx("femur", at);
                    Notice("Кости " + t.FirstName + " превращаются в желе.", t);
                    break;
                case "bloodless":
                    t.BloodVolume = 170f;
                    Notice(t.FirstName + " бледнеет: крови почти не осталось.", t);
                    break;
                case "fry":
                    t.Burn += 70f; Sfx("zap", at);
                    Atmos.Ignite(Map.Index(t.Cell.x, t.Cell.y), 600f);
                    Notice(t.FirstName + " зажаривается заживо!", t);
                    break;
                case "rod":
                    ImmovableRod(t);
                    break;
                case "supply_pod":
                    {
                        Sfx("explosionfar", at); Shake(at, 0.6f);
                        Effect("shards", at, at, new Color(0.8f, 0.8f, 0.85f), 0.6f);
                        t.Brute += 25f; t.Knockdown = Mathf.Max(t.Knockdown, 4f);
                        SpawnItem("/obj/item/storage/toolbox/mechanical", at + new Vector2(0.4f, 0f));
                        Notice("Капсула снабжения обрушивается на " + t.FirstName + "!", t);
                        break;
                    }
                case "pie":
                    t.Stun = Mathf.Max(t.Stun, 2f);
                    Emote(t, "весь(вся) в креме.");
                    Sfx("splat", at);
                    break;
                case "knot_shoes":
                    t.Knockdown = Mathf.Max(t.Knockdown, 3f);
                    Sfx("bodyfall", at);
                    Notice(t.FirstName + " спотыкается о связанные шнурки.", t);
                    break;
                case "dock_pay":
                    t.Credits = t.Credits / 2;
                    Notice(t.FirstName + ": зарплата урезана вдвое.", t);
                    break;
                case "scarify":
                    t.Brute += 15f; t.Disfigured = true;
                    Notice("На " + t.FirstName + " проступают уродливые шрамы.", t);
                    break;
                case "tabletide":
                    t.Brute += 12f; t.Knockdown = Mathf.Max(t.Knockdown, 4f);
                    Sfx("woodhit", at); Shake(at, 0.3f);
                    Notice("Невидимая сила прикладывает " + t.FirstName + " об стол. Много раз.", t);
                    break;
                default: return "Нет такого наказания: " + id;
            }
            return null;
        }

        /// <summary>BM immovable rod: a line through the target that punches through floors (hull breaches) and people.</summary>
        void ImmovableRod(CrewMember t)
        {
            Vector2 dir = RandInCircle().normalized;
            if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y)) dir = new Vector2(Mathf.Sign(dir.x), 0f); else dir = new Vector2(0f, Mathf.Sign(dir.y));
            Vector2 start = t.Position - dir * 12f;
            Effect("tracer", start, t.Position + dir * 12f, new Color(0.7f, 0.7f, 0.75f), 0.5f);
            Sfx("meteorimpact", t.Position);
            for (int s = 0; s <= 24; s += 3)
            {
                Int2 c = Cell(start + dir * s);
                if (!Map.InBounds(c.x, c.y) || Map.File.turfKind[Map.Index(c.x, c.y)] != StationFile.TurfFloor) continue;
                if (Random01 < 0.5f) Breach(c, "неподвижный стержень");
            }
            foreach (CrewMember o in Crew)
            {
                Vector2 d = o.Position - start;
                float along = Vector2.Dot(d, dir);
                if (along < 0f || along > 24f || (d - dir * along).magnitude > 0.6f) continue;
                o.Brute += 45f; o.Knockdown = Mathf.Max(o.Knockdown, 3f); Pain(o, 40f);
            }
            Shake(t.Position, 0.8f);
            Notice("Сквозь станцию проносится неподвижный стержень!", t);
        }

        // ------------------------------------------------------------ explosions

        /// <summary>
        /// An explosion (BM dyn_explosion / Barotrauma "explosion"): damage falling off with distance, knockdown,
        /// shattered windows and grilles, a breach at the centre for big ones, fire for incendiary ones, shake.
        /// </summary>
        public void Explosion(Vector2 at, int radius, float power, bool fire, CrewMember by)
        {
            PrimeGibtoniteNear(at, radius);   // ex_act on gibtonite ore: a chain reaction
            radius = Mathf.Clamp(radius, 1, 12);
            Sfx(radius >= 4 ? "explosion2" : "explosion1", at);
            Effect("shards", at, at, new Color(1f, 0.7f, 0.3f), 0.8f);
            for (int k = 0; k < 6; k++) Effect("spark", at + RandInCircle() * radius * 0.6f, at, new Color(1f, 0.55f, 0.2f), 0.5f + Random01 * 0.4f);
            Shake(at, Mathf.Clamp01(0.25f + radius * 0.12f));
            Int2 c0 = Cell(at);
            foreach (CrewMember c in Crew)
            {
                if (c.InMachine != null) continue;
                float d = (c.Position - at).magnitude;
                if (d > radius) continue;
                float k = 1f - d / (radius + 0.5f);
                float dmg = (20f + 60f * power) * k;
                c.Brute += dmg * 0.6f; c.Burn += dmg * 0.4f;
                c.Knockdown = Mathf.Max(c.Knockdown, 2f + 3f * k);
                c.HitDir = (c.Position - at).sqrMagnitude > 0.01f ? (c.Position - at).normalized : Vector2.up;
                c.HitAnim = 0.3f;
                c.Drift += c.HitDir * 6f * k;
                if (k > 0.6f && power > 0.6f && Random01 < 0.4f) Dismember(c, 2 + RandRange(0, 4), c.HitDir, by);
                Pain(c, dmg);
            }
            for (int y = c0.y - radius; y <= c0.y + radius; y++)
                for (int x = c0.x - radius; x <= c0.x + radius; x++)
                {
                    if (!Map.InBounds(x, y)) continue;
                    float d = new Vector2(x - c0.x, y - c0.y).magnitude;
                    if (d > radius) continue;
                    foreach (int k in Map.ObjectsAt(x, y).ToArray())
                        if (!Map.Removed[k] && Breakable(Map.File.objects[k]) && Random01 < 1f - d / (radius + 1f)) Break(k, by);
                    int i = Map.Index(x, y);
                    if (fire && !Atmos.IsBlocked(i) && Random01 < 0.7f) { Atmos.AddGas(i, 0f, 0f, 0f, 2f, 500f); Atmos.Ignite(i, 700f); }
                    if (power >= 0.8f && d <= radius * 0.35f && Map.File.turfKind[i] == StationFile.TurfFloor && Random01 < 0.6f) Breach(new Int2(x, y), "взрыв");
                    if (d < radius * 0.7f) DamageWall(new Int2(x, y), power * 120f * (1f - d / radius), by, "explosion");
                }
            if (ItemsChanged != null) ItemsChanged(c0);
        }

        // ------------------------------------------------------------ buildmode turf editing

        int wallSprite = -2;

        int WallSprite()
        {
            if (wallSprite != -2) return wallSprite;
            Dictionary<int, int> d = new Dictionary<int, int>();
            StationFile f = Map.File;
            for (int i = 0; i < f.turfKind.Length; i++)
            {
                if (f.turfKind[i] != StationFile.TurfWall || f.turfSprite[i] < 0) continue;
                int n; d.TryGetValue(f.turfSprite[i], out n); d[f.turfSprite[i]] = n + 1;
            }
            wallSprite = d.Count > 0 ? Most(d) : -1;
            return wallSprite;
        }

        /// <summary>Buildmode: deletes a machine outright (its contents go with it).</summary>
        public void AdminDeleteMachine(Machine m)
        {
            if (m == null) return;
            if (m.ObjIndex >= 0) Map.RemoveObject(m.ObjIndex);
            Machines.Remove(m);
            List<Machine> l;
            if (byClass.TryGetValue(m.Cls, out l)) l.Remove(m);
            int key = m.X + m.Y * Map.Width;
            if (machineAt.ContainsKey(key) && machineAt[key] == m) machineAt.Remove(key);
            machineByObject = null;
            if (ObjectsChanged != null) ObjectsChanged(new Int2(m.X, m.Y));
        }

        /// <summary>Buildmode: deletes a map object (a table, a chair, a sign, a pipe, a decal).</summary>
        public void AdminDeleteObject(int k)
        {
            if (k < 0 || k >= Map.File.objects.Length || Map.Removed[k]) return;
            StationObject o = Map.File.objects[k];
            Machine m = Machines.Find(x => x.ObjIndex == k);
            if (m != null) { AdminDeleteMachine(m); return; }
            Map.RemoveObject(k);
            if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
        }

        /// <summary>Buildmode area brush: the tile joins an area (StrongDMM: paint /area over the map).</summary>
        public void SetArea(Int2 cell, int area)
        {
            if (!Map.InBounds(cell.x, cell.y) || area < 0 || area >= Map.File.areas.Length) return;
            Map.File.area[Map.Index(cell.x, cell.y)] = area;
            AreaVersion++;
            UpdateAreaPower();
        }

        /// <summary>Bumped whenever a tile changes area (the area overlay redraws).</summary>
        public int AreaVersion;

        public bool IsPlatingTile(Int2 cell) { return Map.InBounds(cell.x, cell.y) && System.Array.IndexOf(Map.File.plating, Map.Index(cell.x, cell.y)) >= 0; }

        /// <summary>Sets a tile to space, plating, floor or wall (buildmode, wall construction and destruction).</summary>
        public void SetTurf(Int2 cell, int kind, bool plating)
        {
            if (!Map.InBounds(cell.x, cell.y)) return;
            FindTurfSprites();
            int i = Map.Index(cell.x, cell.y);
            StationFile f = Map.File;
            f.turfKind[i] = kind;
            Breaches.Remove(i);
            if (kind == StationFile.TurfWall)
            {
                f.turfSprite[i] = WallSprite();
                if (f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth[i] = DefaultSmoothSet();
                Atmos.Seal(i, true);
                WallHp.Remove(i);
                foreach (ItemEntity e in new List<ItemEntity>(ItemsAt(cell) ?? new List<ItemEntity>())) e.Pos = new Vector2(cell.x + 0.5f, cell.y - 0.5f);
            }
            else if (kind == StationFile.TurfFloor)
            {
                f.turfSprite[i] = plating ? platingSprite : floorSprite;
                Map.Lattice.Remove(i);
                SetPlating(i, plating);
                Atmos.Seal(i, false);
            }
            else
            {
                f.turfSprite[i] = -1;
                Map.Lattice.Remove(i);
                SetPlating(i, false);
                Atmos.Breach(i);
            }
            if (kind != StationFile.TurfWall && f.turfSmooth.Length == f.turfKind.Length) f.turfSmooth[i] = -1;
            Map.RecomputeCell(cell.x, cell.y);
            if (ObjectsChanged != null) ObjectsChanged(cell);
            ResmoothAround(cell);
        }

        // ------------------------------------------------------------ wall smoothing (BM smooth_icon, corner smoothing)

        public static readonly Int2[] SmoothN8 = { new Int2(-1, 1), new Int2(0, 1), new Int2(1, 1), new Int2(-1, 0), new Int2(1, 0), new Int2(-1, -1), new Int2(0, -1), new Int2(1, -1) };
        int defaultSmoothSet = -2;

        /// <summary>The smoothing set most walls of the station use: what a newly built wall looks like.</summary>
        int DefaultSmoothSet()
        {
            if (defaultSmoothSet != -2) return defaultSmoothSet;
            Dictionary<int, int> d = new Dictionary<int, int>();
            foreach (int s in Map.File.turfSmooth) if (s >= 0) { int n; d.TryGetValue(s, out n); d[s] = n + 1; }
            defaultSmoothSet = d.Count > 0 ? Most(d) : -1;
            return defaultSmoothSet;
        }

        /// <summary>The joints of a wall tile from its neighbours: each wall around connects, the corners follow.</summary>
        public int SmoothMask(int x, int y)
        {
            int mask = 0;
            for (int k = 0; k < 8; k++)
            {
                int nx = x + SmoothN8[k].x, ny = y + SmoothN8[k].y;
                if (Map.InBounds(nx, ny) && Map.File.turfKind[Map.Index(nx, ny)] == StationFile.TurfWall) mask |= 1 << k;
            }
            return mask;
        }

        /// <summary>After a wall appears or goes: the tile and its 8 neighbours take the sprite for their new joints.</summary>
        public void ResmoothAround(Int2 cell)
        {
            StationFile f = Map.File;
            if (f.turfSmooth.Length != f.turfKind.Length || f.smoothSets.Length == 0) return;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = cell.x + dx, y = cell.y + dy;
                    if (!Map.InBounds(x, y)) continue;
                    int i = Map.Index(x, y);
                    int set = f.turfSmooth[i];
                    if (set < 0 || set >= f.smoothSets.Length || f.turfKind[i] != StationFile.TurfWall) continue;
                    int s = f.smoothSets[set].sprites[SmoothMask(x, y)];
                    if (s < 0 || s == f.turfSprite[i]) continue;
                    f.turfSprite[i] = s;
                    if (ObjectsChanged != null && (dx != 0 || dy != 0)) ObjectsChanged(new Int2(x, y));
                }
            if (ObjectsChanged != null) ObjectsChanged(cell);
        }

        // ------------------------------------------------------------ console helpers

        public static readonly string[] EventNames = { "random", "apc", "machine", "mess", "injury", "engineheat", "plasmaleak", "meteor", "mischief", "fire", "meteorwave", "meteorstorm" };
        public static readonly string[] EventTitles = { "Случайное событие", "Поломка APC", "Поломка машины", "Грязь в коридоре", "Травма у бота", "Перегрев двигателя", "Утечка плазмы и пожар", "Пробоина (метеорит)", "Бот хулиганит (шалость)", "Пожар", "Метеоритный дождь (BM, через 5 мин)", "Катастрофический метеоритный дождь (BM)" };

        /// <summary>Admin events ("Trigger Event"); "at" is where the local ones happen.</summary>
        public void TriggerEvent(int i, Int2 cell)
        {
            int idx = Map.InBounds(cell.x, cell.y) ? Map.Index(cell.x, cell.y) : -1;
            switch (i)
            {
                case 0: RandomEvent(); break;
                case 1: { List<Machine> apcs = MachinesOf("apc"); if (apcs.Count == 0) break; Machine a = apcs[RandRange(0, apcs.Count)]; a.Broken = true; UpdateAreaPower(); CreateTask(TaskKind.FixPower, "engineering", a.Cell, null, "нет питания в " + Map.File.areas[a.Area].name, 2); break; }
                case 2: { List<Machine> l = MachinesOf("protolathe"); if (l.Count > 0) { l[0].Broken = true; CreateTask(TaskKind.Repair, "engineering", l[0].Cell, null, l[0].Name + " неисправен", 2); } break; }
                case 3: AddMess(cell, "fx_dirt"); CreateTask(TaskKind.Clean, "service", cell, null, "грязь", 1); break;
                case 4: { CrewMember v = Crew.Find(x => !x.IsPlayer && !x.IsSilicon && !x.Dead); if (v != null) { v.Brute += 60f; CreateTask(TaskKind.Medical, "medical", v.Cell, v, v.Name + " ранен(а)", 2); } break; }
                case 5: SmDamage = Mathf.Min(SmDamage + 360f, SmExplosionPoint - 1f); break;
                case 6: if (idx >= 0) { Atmos.AddGas(idx, 0f, 0f, 0f, 60f, 300f); Atmos.Ignite(idx, 700f); } break;
                case 7: if (idx >= 0) { Breach(cell, "метеорит"); Shake(new Vector2(cell.x, cell.y), 0.6f); Sfx("meteorimpact", new Vector2(cell.x, cell.y)); } break;
                case 8: { CrewMember m = Crew.Find(x => !x.IsPlayer && !x.IsSilicon && !x.Dead && !IsSecurity(x)); if (m != null) { m.MischiefCooldown = 0f; m.Boredom = 100f; m.Traits.mischief = 1f; } break; }
                case 9: if (idx >= 0) { Atmos.AddGas(idx, 20f, 0f, 0f, 20f, 300f); Atmos.Ignite(idx, 800f); } break;
                case 10: StartMeteorWave("normal", -1, 300f); break;
                case 11: StartMeteorWave("catastrophic", -1, 300f); break;
            }
        }

        /// <summary>Barotrauma fixitems / BM "repair all": machines, lights, APCs and their tasks.</summary>
        public void FixAll()
        {
            foreach (Machine m in Machines) { m.Broken = false; m.On = true; }
            foreach (LightSource l in Lights) { l.Broken = false; l.Empty = false; }
            foreach (StationTask t in Tasks) if (t.Kind == TaskKind.Repair || t.Kind == TaskKind.FixPower || t.Kind == TaskKind.ReplaceLight) t.Done = true;
            UpdateAreaPower();
            PowerDirty = true;
        }

        /// <summary>Barotrauma fixhulls: every breach sealed.</summary>
        public int FixHulls()
        {
            int n = 0;
            foreach (int i in new List<int>(Breaches)) { if (SealBreach(Map.FromIndex(i))) n++; }
            foreach (StationTask t in Tasks) if (t.Kind == TaskKind.SealBreach) t.Done = true;
            return n;
        }

        /// <summary>Barotrauma oxygen / BM "fix air": normal air back in every non-space tile of an area (or everywhere).</summary>
        public int FixAir(int area)
        {
            int n = 0;
            StationFile f = Map.File;
            for (int i = 0; i < f.turfKind.Length; i++)
            {
                if (Atmos.IsSpace(i) || Atmos.IsBlocked(i) || f.turfKind[i] != StationFile.TurfFloor) continue;
                if (area >= 0) { Int2 c = Map.FromIndex(i); StationArea a = Map.AreaAt(c.x, c.y); if (a == null || System.Array.IndexOf(f.areas, a) != area) continue; }
                Atmos.Seal(i, false);
                Atmos.AddGas(i, 21.8f, 82f, 0f, 0f, 293f);
                n++;
            }
            return n;
        }
    }
}
