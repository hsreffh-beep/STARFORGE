using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ForgeStation { public string Kind; public Int2 Cell; public float Fuel, Temp, Water, Boost, Tick; public bool Lit; public ItemEntity OnAnvil; public int Hits; public string Making; }

    /// <summary>
    /// Smithing, after WhiteMoon modular_skyrat/modules/reagent_forging (forge.dm, anvil.dm, water_basin.dm, reagent_component):
    ///   - the forge burns wood (each plank 30 s of fuel); its heat climbs 5 a second to 100 while it burns and falls
    ///     when it does not; from 50 it works (MIN_FORGE_TEMP);
    ///   - a metal sheet put in a working forge comes out a white-hot billet; it stays workable for a minute
    ///     (FORGE_HEATING_DURATION), then cools to a cold billet that goes back into the forge;
    ///   - on the anvil the billet takes a smith's hammer: pick what to make (a sword or katana blade, a dagger blade, a
    ///     spear, axe, hammer or staff head) and strike it six times; the hot forging is quenched in a water basin;
    ///   - a finished head with wooden planks in the other hand becomes the weapon;
    ///   - a weapon held in the forge with a beaker of at least 100 u of one reagent (MINIMUM_IMBUING_REAGENT_AMOUNT) in
    ///     the other hand is imbued with it: every hit then injects 2 u of it into whoever it strikes.
    /// The hermit's shelter has a forge, an anvil and a basin; stone blocks build more (10, 5 and 5 in hand).
    /// </summary>
    public partial class StationSim
    {
        public readonly List<ForgeStation> Smithy = new List<ForgeStation>();
        public readonly Dictionary<int, float> HotUntil = new Dictionary<int, float>();   // item id -> when it cools
        public readonly Dictionary<int, string> Imbued = new Dictionary<int, string>();   // weapon item id -> reagent
        static readonly string[][] ForgeHeads =
        {
            new[] { "blade", "Клинок меча" }, new[] { "katanablade", "Клинок катаны" }, new[] { "daggerblade", "Клинок кинжала" },
            new[] { "spearhead", "Наконечник копья" }, new[] { "axehead", "Топорище" }, new[] { "hammerhead", "Навершие молота" }, new[] { "staffhead", "Навершие посоха" },
        };
        static readonly Dictionary<string, string> HeadWeapon = new Dictionary<string, string>
        { { "blade", "sword" }, { "katanablade", "katana" }, { "daggerblade", "dagger" }, { "spearhead", "spear" }, { "axehead", "axe" }, { "hammerhead", "hammer" }, { "staffhead", "staff" } };

        public static List<string[]> ForgeChoices { get { return new List<string[]>(ForgeHeads); } }
        public ForgeStation SmithyAt(Int2 c) { return Smithy.Find(s => s.Cell.x == c.x && s.Cell.y == c.y); }

        public ForgeStation PlaceSmithy(string kind, Int2 c)
        {
            if (!Map.InBounds(c.x, c.y) || Map.IsSolid(c.x, c.y) || SmithyAt(c) != null) return null;
            ForgeStation s = new ForgeStation { Kind = kind, Cell = c };
            Smithy.Add(s);
            Map.SetSolidExtra(Map.Index(c.x, c.y), true);
            return s;
        }

        /// <summary>Stone blocks in hand build a forge (10), an anvil (5) or a water basin (5) in front of you.</summary>
        public string BuildSmithy(CrewMember c, ItemEntity stone, string kind)
        {
            int cost = kind == "forge" || kind == "sauna" ? 10 : 5;   // a throwing wheel: 5
            if (stone == null || stone.Def.type != "/obj/item/stack/sheet/mineral/stone" || stone.Amount < cost) return "Нужно " + cost + " каменных блоков.";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (PlaceSmithy(kind, at) == null) return "Здесь не построить: место занято.";
            UseStack(c, stone, cost);
            Sfx("ratchet", c.Position);
            return kind == "forge" ? "Вы складываете горн." : kind == "anvil" ? "Вы ставите наковальню." : kind == "sauna" ? "Вы складываете печь для сауны." : "Вы выкладываете чан для воды.";
        }

        bool IsHot(ItemEntity e) { float t; return e != null && HotUntil.TryGetValue(e.Id, out t) && Elapsed < t; }

        /// <summary>A click on a forge, an anvil or a basin with what is in hand (forgeHead: the choice for the anvil).</summary>
        public string UseSmithy(CrewMember c, ForgeStation s, ItemEntity h, string forgeHead)
        {
            Vector2 at = new Vector2(s.Cell.x + 0.5f, s.Cell.y + 0.5f);
            if ((at - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            string t = h != null ? h.Def.type : "";
            if (s.Kind == "forge")
            {
                if (t.StartsWith("/obj/item/stack/sheet/mineral/wood"))
                {
                    int n = Mathf.Min(h.Amount, 5);
                    s.Fuel += n * 30f;
                    UseStack(c, h, n);
                    Sfx("firelight", at);
                    return "Вы подкладываете дрова (" + n + "). Топлива на " + Mathf.RoundToInt(s.Fuel) + " с.";
                }
                if (s.Temp < 50f) return "Горн холодный (" + Mathf.RoundToInt(s.Temp) + "): подкиньте дров и дайте разгореться до 50.";
                string fired = FireCeramic(c, h);
                if (fired != null) return fired;
                if (t == "/obj/item/stack/sheet/glass")
                {
                    // WhiteMoon glassblowing: a glass sheet melted into a gather on the blowpipe
                    UseStack(c, h, 1);
                    ItemEntity mg = SpawnItem("/obj/item/glassblowing/molten_glass", c.Position);
                    if (mg == null) return "Не выходит.";
                    HotUntil[mg.Id] = Elapsed + 25f;   // BASELINE_HEATING_DURATION
                    Give(c, mg);
                    Sfx("firelight", at);
                    return "Стекло плавится в тягучий ком: выдувайте форму (в руке), пока не остыло — 25 секунд.";
                }
                if (t == "/obj/item/stack/sheet/metal" || t == "/obj/item/forging/billet")
                {
                    if (t == "/obj/item/stack/sheet/metal") UseStack(c, h, 1); else Destroy(h);
                    ItemEntity b = SpawnItem("/obj/item/forging/hot_billet", c.Position);
                    if (b == null) return "Не выходит.";
                    HotUntil[b.Id] = Elapsed + 60f;
                    Give(c, b);
                    Sfx("firelight", at);
                    return "Металл раскаляется добела: несите на наковальню, пока горячий (минута).";
                }
                if (h != null && h.Def.type.StartsWith("/obj/item/forging/reagent_weapon"))
                {
                    ItemEntity beaker = null;
                    foreach (ItemEntity o in c.Hands) if (o != null && o != h && o.Chem != null && o.Chem.Total >= 100f) beaker = o;
                    if (beaker == null) return "Чтобы пропитать оружие, держите во второй руке ёмкость со 100+ ед. реагента.";
                    ReagentAmount top = beaker.Chem.List[0];
                    foreach (ReagentAmount a in beaker.Chem.List) if (a.amount > top.amount) top = a;
                    if (top.amount < 100f) return "Нужно не меньше 100 ед. одного реагента.";
                    beaker.Chem.Remove(top.id, 100f);
                    Imbued[h.Id] = top.id;
                    ReagentDef rd = Chem.Get(top.id);
                    Sfx("firelight", at);
                    Effect("mist", at, c.Position, rd != null ? rd.Tint : Color.white, 0.6f);
                    return h.Def.name + " пропитан: " + (rd != null ? rd.name : top.id) + ".";
                }
                return "Горн: " + Mathf.RoundToInt(s.Temp) + "°, топлива на " + Mathf.RoundToInt(s.Fuel) + " с. Дрова — разжечь, лист металла — заготовка.";
            }
            if (s.Kind == "sauna") return UseSauna(c, s, h, at);
            if (s.Kind == "wheel") return "Гончарный круг: положите на него глину.";
            if (s.Kind == "anvil")
            {
                if (s.OnAnvil == null)
                {
                    if (t != "/obj/item/forging/hot_billet") return "На наковальню кладут раскалённую заготовку.";
                    if (!IsHot(h)) return "Заготовка остыла: снова в горн.";
                    Unhold(c, h);
                    RemoveFromCell(h);
                    h.Container = null;
                    s.OnAnvil = h;
                    s.Hits = 0;
                    s.Making = null;
                    Sfx("clang1", at);
                    return "Заготовка на наковальне: бейте молотом.";
                }
                if (h == null || h.Def.tool != "hammer") return "Нужен кузнечный молот.";
                if (!IsHot(s.OnAnvil))
                {
                    ItemEntity cold = SpawnItem("/obj/item/forging/billet", at);
                    Destroy(s.OnAnvil); s.OnAnvil = null;
                    return cold != null ? "Заготовка остыла на наковальне: снова в горн." : "Заготовка остыла.";
                }
                if (s.Making == null) s.Making = forgeHead ?? "blade";
                s.Hits++;
                Sfx(s.Hits % 2 == 0 ? "clang1" : "clang2", at);
                Effect("spark", at + new Vector2(0f, 0.2f), at + Random.insideUnitCircle * 0.6f, new Color(1f, 0.7f, 0.3f), 0.3f);
                if (s.Hits < 6) return "Удар (" + s.Hits + "/6).";
                string head = s.Making;
                Destroy(s.OnAnvil); s.OnAnvil = null;
                ItemEntity hot = SpawnItem("/obj/item/forging/hot/" + head, at);
                if (hot != null) HotUntil[hot.Id] = Elapsed + 60f;
                return "Поковка готова: остудите её в чане с водой.";
            }
            // the water basin quenches a hot forging
            if (h != null && h.Def.type.StartsWith("/obj/item/forging/hot/"))
            {
                string head = h.Def.type.Substring("/obj/item/forging/hot/".Length);
                Destroy(h);
                ItemEntity done = SpawnItem("/obj/item/forging/head/" + head, c.Position);
                if (done != null) Give(c, done);
                Sfx("hiss", at);
                Effect("mist", at, at + Vector2.up, new Color(0.9f, 0.9f, 0.95f), 0.8f);
                return "Шипение и пар: " + (done != null ? done.Def.name : head) + " закалён.";
            }
            return "Чан с водой: в нём закаляют горячие поковки.";
        }

        /// <summary>A finished head in one hand, wooden planks in the other: the weapon (WhiteMoon crafting bench).</summary>
        public string AssembleForged(CrewMember c, ItemEntity head)
        {
            if (head == null || !head.Def.type.StartsWith("/obj/item/forging/head/")) return null;
            ItemEntity wood = null;
            foreach (ItemEntity o in c.Hands) if (o != null && o != head && o.Def.type.StartsWith("/obj/item/stack/sheet/mineral/wood")) wood = o;
            if (wood == null) return "Для рукояти нужны деревянные доски во второй руке.";
            string w;
            if (!HeadWeapon.TryGetValue(head.Def.type.Substring("/obj/item/forging/head/".Length), out w)) return null;
            UseStack(c, wood, 1);
            Destroy(head);
            ItemEntity made = SpawnItem("/obj/item/forging/reagent_weapon/" + w, c.Position);
            if (made != null) Give(c, made);
            Sfx("ratchet", c.Position);
            return made != null ? "Вы насаживаете рукоять: " + made.Def.name + "." : null;
        }

        /// <summary>reagent_component: an imbued weapon's hit injects 2 u of its reagent.</summary>
        void ImbuedHit(ItemEntity weapon, CrewMember target)
        {
            string r;
            if (weapon == null || !Imbued.TryGetValue(weapon.Id, out r)) return;
            ReagentHolder b = Blood(target);
            if (b != null) b.Add(r, 2f, AtmosGrid.T20C);
        }

        // ------------------------------------------------------------ Celadon sauna oven (mod_celadon/sauna)

        /// <summary>The sauna oven: wood feeds it (150 a plank, 3000 at most), a click lights or puts it out, water on the
        /// stones (5 u a pour, 25 of steam) makes steam that warms everyone within 3 tiles; with too much fuel and dry
        /// stones it overheats and sparks.</summary>
        string UseSauna(CrewMember c, ForgeStation s, ItemEntity h, Vector2 at)
        {
            string t = h != null ? h.Def.type : "";
            if (t.StartsWith("/obj/item/stack/sheet/mineral/wood"))
            {
                if (s.Fuel > 3000f) return "Печь полна.";
                s.Fuel += 150f * h.Amount;
                UseStack(c, h, h.Amount);
                return "Вы подбрасываете дрова в печь (топлива " + Mathf.RoundToInt(s.Fuel) + ").";
            }
            if (h != null && h.Chem != null && h.Chem.Amount(Chem.Water) > 0f)
            {
                h.Chem.Remove(Chem.Water, 5f);
                s.Water += 25f;
                if (s.Lit) { s.Boost = 10f; Sfx("hiss", at); Effect("mist", at, at + Vector2.up, new Color(0.95f, 0.95f, 1f), 1.2f); }
                return "Вы плещете воду на камни.";
            }
            if (s.Lit)
            {
                if (s.Fuel > 2500f && s.Water <= 0f) { c.Burn += 5f; return "Печь раскалена — не притронуться!"; }
                s.Lit = false;
                Sfx("button", at);
                return "Вы гасите печь.";
            }
            if (s.Fuel <= 0f) return "Нет дров.";
            s.Lit = true;
            Sfx("firelight", at);
            return "Вы разжигаете печь сауны.";
        }

        void TickSauna(ForgeStation s, float dt)
        {
            s.Tick -= dt;
            if (s.Tick > 0f || !s.Lit) return;
            s.Tick = 2f;   // SSobj process
            Vector2 at = new Vector2(s.Cell.x + 0.5f, s.Cell.y + 0.5f);
            bool over = s.Fuel > 2500f && s.Water <= 0f;
            if (over && Random01 < 0.1f) { Effect("spark", at, at, new Color(1f, 0.6f, 0.3f), 0.4f); Sfx("zap", at); }
            if (over && Random01 < 0.02f) Atmos.Ignite(Map.Index(s.Cell.x, s.Cell.y), 700f);
            if (s.Water > 0f)
            {
                s.Water -= 1f;
                int i = Map.Index(s.Cell.x, s.Cell.y);
                float temp = Atmos.Temp[i] + 25f + s.Fuel * 0.015f + (s.Boost > 0f ? 10f : 0f);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (Map.InBounds(s.Cell.x + dx, s.Cell.y + dy)) { int j = Map.Index(s.Cell.x + dx, s.Cell.y + dy); Atmos.Temp[j] = Mathf.Max(Atmos.Temp[j], Mathf.Min(temp, 340f)); }
                foreach (CrewMember m in Crew)
                    if (!m.Dead && (m.Position - at).sqrMagnitude < 9.5f && m.BodyTemp < BodyTempNormal + 3f) { m.BodyTemp += 2f; if (m.IsPlayer && Random01 < 0.05f) Notice("Вас обволакивает приятное тепло сауны."); }
                if (Random01 < 0.2f) WetFromReagents(Cell(at + Random.insideUnitCircle * 2f), 5f, 0f);
                if (Random01 < 0.5f) Effect("mist", at, at + new Vector2(Random.Range(-0.6f, 0.6f), 1f), new Color(0.95f, 0.95f, 1f, 0.6f), 1.2f);
            }
            if (s.Boost > 0f) s.Boost -= 1f;
            s.Fuel -= 1f;
            if (s.Fuel <= 0f) { s.Fuel = 0f; s.Lit = false; }
        }

        // ------------------------------------------------------------ WhiteMoon ceramics (primitive_production/ceramics.dm)

        static readonly Dictionary<string, string> Fired = new Dictionary<string, string>
        {
            { "/obj/item/ceramic/plate", "/obj/item/plate/ceramic" }, { "/obj/item/ceramic/tray", "/obj/item/plate/oven_tray/ceramic" },
            { "/obj/item/ceramic/bowl", "/obj/item/reagent_containers/glass/bowl/ceramic" }, { "/obj/item/ceramic/cup", "/obj/item/reagent_containers/glass/beaker/ceramic" },
            { "/obj/item/ceramic/brick", "/obj/item/stack/sheet/ceramic_brick" },
        };
        public static readonly string[][] WheelShapes = { new[] { "plate", "Тарелка" }, new[] { "bowl", "Миска" }, new[] { "cup", "Чашка" }, new[] { "tray", "Поднос" }, new[] { "brick", "Кирпичи" } };

        /// <summary>Sand worked into water (the sea, a pool, a flood, a sink) becomes clay, a piece of sand a piece of clay.</summary>
        public string MakeClay(CrewMember c, ItemEntity sand, Int2 cell)
        {
            if (sand == null || sand.Def.type != "/obj/item/stack/ore/glass") return null;
            bool water = IsPlanetWater(cell) || IsPool(cell) || LiquidHeightAt(cell) >= LiquidAnkles;
            if (!water) foreach (Machine m in Machines) if (m.X == cell.x && m.Y == cell.y && m.Type != null && m.Type.Contains("/sink")) water = true;
            if (!water || (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.7f) return null;
            int n = sand.Amount;
            UseStack(c, sand, n);
            ItemEntity clay = SpawnItem("/obj/item/stack/clay", c.Position);
            if (clay != null) { clay.Amount = n; Give(c, clay); }
            Sfx("splat", c.Position);
            return "Вы размачиваете песок в воде: глина ×" + n + ".";
        }

        /// <summary>The throwing wheel: a piece of clay thrown into the chosen shape (StationGame runs the spinning).</summary>
        public string ThrowClay(CrewMember c, ForgeStation s, ItemEntity clay, string shape)
        {
            if (clay == null || clay.Def.type != "/obj/item/stack/clay") return "На круг кладут глину.";
            UseStack(c, clay, 1);
            ItemEntity made = SpawnItem("/obj/item/ceramic/" + shape, new Vector2(s.Cell.x + 0.5f, s.Cell.y - 0.3f));
            Sfx("splat", c.Position);
            return made != null ? "Вы вытягиваете на круге: " + made.Def.name + ". Теперь обжечь в горне." : "Глина разваливается.";
        }

        /// <summary>A shaped piece of clay fired in a working forge.</summary>
        string FireCeramic(CrewMember c, ItemEntity h)
        {
            string to;
            if (h == null || !Fired.TryGetValue(h.Def.type, out to)) return null;
            Destroy(h);
            ItemEntity done = SpawnItem(to, c.Position);
            if (done != null) { if (to.StartsWith("/obj/item/stack")) done.Amount = 5; Give(c, done); }
            Sfx("firelight", c.Position);
            return "Вы обжигаете изделие: " + (done != null ? done.Def.name : to) + ".";
        }

        public static readonly string[][] GlassShapes = { new[] { "globe", "Шар" }, new[] { "lens", "Линза" }, new[] { "plate", "Тарелка" }, new[] { "bowl", "Миска" }, new[] { "cup", "Чашка" } };

        /// <summary>Molten glass blown into a shape while it is still hot (WhiteMoon glassblowing).</summary>
        public string BlowGlass(CrewMember c, ItemEntity molten, string shape)
        {
            if (molten == null || molten.Def.type != "/obj/item/glassblowing/molten_glass") return null;
            if (!IsHot(molten)) { Destroy(molten); ItemEntity back = SpawnItem("/obj/item/stack/sheet/glass", c.Position); if (back != null) Give(c, back); return "Стекло остыло и потрескалось: снова в горн."; }
            Destroy(molten);
            string to = shape == "globe" ? "/obj/item/glassblowing/glass_globe" : shape == "lens" ? "/obj/item/glassblowing/glass_lens" : shape == "plate" ? "/obj/item/plate/glass"
                      : shape == "bowl" ? "/obj/item/reagent_containers/glass/bowl/blown" : "/obj/item/reagent_containers/glass/beaker/blown";
            ItemEntity made = SpawnItem(to, c.Position);
            if (made != null) Give(c, made);
            Sfx("hiss", c.Position);
            return made != null ? "Вы выдуваете: " + made.Def.name + "." : "Не вышло.";
        }

        void TickSmithy(float dt)
        {
            foreach (ForgeStation s in Smithy)
            {
                if (s.Kind == "sauna") { TickSauna(s, dt); continue; }
                if (s.Kind != "forge") continue;
                if (s.Fuel > 0f) { s.Fuel = Mathf.Max(0f, s.Fuel - dt); s.Temp = Mathf.Min(100f, s.Temp + 5f * dt); }
                else s.Temp = Mathf.Max(0f, s.Temp - 5f * dt);
            }
        }

        void SetupHermitSmithy(Vector2 home, HashSet<int> used)
        {
            foreach (string k in new[] { "forge", "anvil", "basin", "sauna" })
            {
                Int2 t = HomeTile(home, used);
                if (t.x >= 0) PlaceSmithy(k, t);
            }
        }
    }
}
