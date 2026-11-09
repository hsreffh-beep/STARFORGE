using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A mark on a wall: a bullet hole, a dent from a heavy blow, a scratch from a blade, a laser scorch.</summary>
    public class WallMark
    {
        public const int Hole = 0, Dent = 1, Scratch = 2, Scorch = 3;
        public int Cell;
        public Vector2 Local;      // inside the tile, 0..1
        public int Kind;
        public float Rot;
    }

    /// <summary>
    /// Destruction: walls take damage from blades, heavy things, bullets, lasers and explosions, show cracks, holes,
    /// dents and scorches, chip and shake the camera, and finally collapse into plating with the metal left over.
    /// Windows, grilles, tables and barricades are hit by projectiles as well. Barricades are built from planks.
    /// </summary>
    public partial class StationSim
    {
        public readonly Dictionary<int, float> WallHp = new Dictionary<int, float>();   // damage taken per wall tile
        public readonly List<WallMark> WallMarks = new List<WallMark>();
        public int WallVersion;              // the renderer redraws marks and cracks when it changes

        /// <summary>Hull walls (next to space) are tougher than the ones between rooms.</summary>
        public float WallMax(int i)
        {
            Int2 c = Map.FromIndex(i);
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!Map.InBounds(c.x + dx, c.y + dy)) continue;
                    if (Map.File.turfKind[Map.Index(c.x + dx, c.y + dy)] == StationFile.TurfSpace) return 420f;
                }
            return 240f;
        }

        public float WallDamage(int i) { float d; return WallHp.TryGetValue(i, out d) ? d : 0f; }

        public static Color WallChipColor = new Color(0.62f, 0.64f, 0.68f);

        void AddMark(int i, Vector2 local, int kind)
        {
            WallMarks.Add(new WallMark { Cell = i, Local = local, Kind = kind, Rot = Random01 * 360f });
            if (WallMarks.Count > 900) WallMarks.RemoveAt(0);
        }

        /// <summary>
        /// Damages a wall tile. kind: "sharp", "blunt", "bullet", "laser", "explosion", "tool". hit is the world point
        /// of the impact (for the mark), or the tile centre. Returns a message, or null.
        /// </summary>
        public string DamageWall(Int2 cell, float dmg, CrewMember by, string kind) { return DamageWall(cell, dmg, by, kind, new Vector2(cell.x + 0.5f, cell.y + 0.5f)); }

        public string DamageWall(Int2 cell, float dmg, CrewMember by, string kind, Vector2 hit)
        {
            if (!Map.InBounds(cell.x, cell.y) || dmg <= 0f) return null;
            int i = Map.Index(cell.x, cell.y);
            if (Map.File.turfKind[i] != StationFile.TurfWall) return null;
            float max = WallMax(i);
            float now = WallDamage(i) + dmg;
            WallHp[i] = now;
            WallVersion++;
            Vector2 local = new Vector2(Mathf.Clamp(hit.x - cell.x, 0.12f, 0.88f), Mathf.Clamp(hit.y - cell.y, 0.12f, 0.88f));
            Vector2 face = hit;
            switch (kind)
            {
                case "bullet": AddMark(i, local, WallMark.Hole); Effect("shards", face, face, WallChipColor, 0.35f); break;
                case "laser": AddMark(i, local, WallMark.Scorch); Effect("spark", face, face, new Color(1f, 0.5f, 0.3f), 0.3f); break;
                case "sharp": AddMark(i, local, WallMark.Scratch); Effect("shards", face, face, WallChipColor, 0.3f); break;
                case "blunt":
                    AddMark(i, local, WallMark.Dent);
                    Effect("shards", face, face, WallChipColor, 0.45f);
                    Shake(face, Mathf.Clamp(dmg / 60f, 0.08f, 0.35f));
                    break;
                case "explosion": if (Random01 < 0.5f) AddMark(i, new Vector2(Random01, Random01), WallMark.Scorch); break;
                default: Effect("spark", face, face, new Color(1f, 0.8f, 0.4f), 0.2f); break;
            }
            if (now >= max) { BreakWall(cell, by, kind != "tool"); return "Стена рушится!"; }
            float k = now / max;
            if (by != null && by.IsPlayer)
                return k > 0.75f ? "Стена вот-вот рухнет." : k > 0.45f ? "По стене бегут глубокие трещины." : k > 0.15f ? "На стене трещины." : null;
            return null;
        }

        /// <summary>The wall collapses: plating underneath, metal sheets (and rods from a hull wall), debris, a shake.</summary>
        public void BreakWall(Int2 cell, CrewMember by, bool violent)
        {
            int i = Map.Index(cell.x, cell.y);
            bool hull = WallMax(i) > 300f;
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            SetTurf(cell, StationFile.TurfFloor, true);
            WallHp.Remove(i);
            WallMarks.RemoveAll(m => m.Cell == i);
            WallVersion++;
            ItemEntity sheets = SpawnItem("/obj/item/stack/sheet/metal", at + new Vector2(-0.15f, 0f));
            if (sheets != null) sheets.Amount = 2;
            if (hull) SpawnItem("/obj/item/stack/rods", at + new Vector2(0.2f, -0.1f));
            if (violent)
            {
                for (int n = 0; n < 3; n++) Effect("shards", at + RandInCircle() * 0.3f, at, WallChipColor, 0.7f);
                AddMess(cell, "fx_dirt");
                Sfx("break_stone", at);
                Shake(at, 0.55f);
            }
            else Sfx("clang", at);
            if (by != null) Notice(violent ? "Стена с грохотом обваливается!" : by.FirstName + " разбирает стену.", by);
            if (by != null && IsRestrictedOrigin(AreaDept(cell.x, cell.y))) ReportCrime(by, CrimeKind.Hooliganism, "разрушение стены", 2);
        }

        /// <summary>How a held item hits a wall: blades scratch, heavy things dent and shake, picks and drills dig.</summary>
        public float WallHitDamage(ItemEntity w, out string kind)
        {
            kind = "blunt";
            if (w == null) return 1f;
            string t = w.Def.type;
            if (t.Contains("pickaxe") || t.Contains("/drill") || t.Contains("jackhammer")) { kind = "blunt"; return 45f; }
            if (t.Contains("sledgehammer") || t.Contains("fireaxe") || t.Contains("/hammer")) { kind = "blunt"; return 35f; }
            if (w.Def.sharp) { kind = "sharp"; return Mathf.Max(2f, w.Def.force * 0.6f); }
            if (w.Def.kind == "gun") { kind = "blunt"; return 4f; }
            float heavy = w.Def.wclass >= 3 ? 1.4f : 0.8f;
            return Mathf.Max(2f, w.Def.force * heavy);
        }

        /// <summary>A melee blow on a wall tile (harm intent). Bare fists hurt the hand.</summary>
        public string HitWall(CrewMember c, Int2 cell, ItemEntity w)
        {
            Vector2 at = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            if (!AdjacentCells(c.Cell, Cell(at), true)) return "Слишком далеко.";
            ReadyWeapon(c, w);
            Vector2 dir = (at - c.Position).normalized;
            c.SetFacing(dir);
            c.AttackAnim = 0.22f;
            c.AttackDir = dir;
            c.AttackRanged = false;
            Vector2 hit = c.Position + dir * Mathf.Max(0.3f, (at - c.Position).magnitude - 0.45f) + new Vector2(0f, 0.25f);
            if (w == null)
            {
                Sfx("punch", at);
                c.Brute += 2f;
                Pain(c, 5f);
                if (!c.IsSilicon && Random01 < 0.06f) BreakArm(c, c.ActiveHand);
                DamageWall(cell, 0.5f, c, "blunt", hit);
                return "Вы бьёте стену кулаком. Больно.";
            }
            string kind;
            float dmg = WallHitDamage(w, out kind);
            Sfx(kind == "sharp" ? "clangsmall" : dmg >= 30f ? "picaxe" : "clang", at);
            return DamageWall(cell, dmg, c, kind, hit) ?? (kind == "sharp" ? "Лезвие скользит по металлу, оставляя борозду." : "Удар оставляет вмятину.");
        }

        /// <summary>A projectile stopped at a solid tile: hole or scorch in a wall, damage to a window, grille or barricade.</summary>
        void ProjectileImpact(Projectile p, Vector2 at, Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return;
            float dmg = p.Kind == "bullet" ? 3f : p.Kind == "laser" ? 2f : 0f;   // BM: a stray shot marks a wall, it takes a lot to bring one down
            if (dmg <= 0f) return;   // disabler bolts only fizzle
            int i = Map.Index(cell.x, cell.y);
            if (Map.File.turfKind[i] == StationFile.TurfWall) { DamageWall(cell, dmg, p.Owner, p.Kind == "bullet" ? "bullet" : "laser", at); return; }
            foreach (int k in Map.ObjectsAt(cell.x, cell.y).ToArray())
            {
                if (Map.Removed[k] || !Breakable(Map.File.objects[k])) continue;
                StationObject o = Map.File.objects[k];
                if (o.kind == "window" && p.Kind == "laser" && !o.type.Contains("reinforced") && Random01 < 0.5f) continue;   // lasers partly pass glass
                float glass = o.type.Contains("plasma") ? 0.25f : o.type.Contains("reinforced") ? 0.5f : 1.5f;
                float left = Integrity(k) - dmg * (o.kind == "window" ? glass : 1f);
                objIntegrity[k] = left;
                Sfx(o.kind == "window" ? "glasshit" : o.kind == "grille" ? "grillehit" : "woodhit", at);
                if (objIntegrity[k] <= 0f) Break(k, p.Owner);
                return;
            }
        }

        // ------------------------------------------------------------ barricades

        public static bool IsBarricade(StationObject o) { return o.type != null && o.type.StartsWith("/obj/structure/barricade"); }

        public static bool IsWoodPlank(ItemDef d) { return d.type.StartsWith("/obj/item/stack/sheet/mineral/wood"); }

        public static readonly CraftRecipe[] WoodRecipes =
        {
            new CraftRecipe { Name = "Деревянная баррикада", Result = "barricade", Cost = 5, Yield = 1, Time = 3f },
            new CraftRecipe { Name = "Гроб", Result = "coffin", Cost = 5, Yield = 1, Time = 1.5f },   // BM wood stack_recipe("coffin", 5, time = 15)
        };

        int barricadeSprite = -2;

        /// <summary>Builds a wooden barricade on the tile in front of the builder (BM: 5 planks, 3 seconds).</summary>
        public string BuildBarricade(CrewMember c, ItemEntity planks)
        {
            if (planks == null || planks.Amount < 5) return "Нужно 5 досок.";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null) return "Здесь не построить: впереди занято.";
            if (Crew.Exists(o => o.Cell == at)) return "Мешает человек.";
            if (barricadeSprite == -2)
            {
                barricadeSprite = -1;
                foreach (StationObject o in Map.File.objects) if (IsBarricade(o) && o.type.Contains("wooden")) { barricadeSprite = o.s; break; }
            }
            StationObject b = new StationObject();
            b.type = "/obj/structure/barricade/wooden";
            b.kind = "object";
            b.x = at.x; b.y = at.y;
            b.s = barricadeSprite;
            b.dense = true;
            int k = Map.AddObject(b);
            if (objIntegrity != null && objIntegrity.Length <= k) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            UseStack(c, planks, 5);
            Atmos.ActivateAround(Map.Index(at.x, at.y));
            Sfx("woodhit", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(at);
            Notice(c.FirstName + " сколачивает баррикаду.", c);
            return null;
        }
    }
}
