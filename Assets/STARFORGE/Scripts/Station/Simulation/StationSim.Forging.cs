using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ForgeStation { public string Kind; public Int2 Cell; public float Fuel, Temp; public ItemEntity OnAnvil; public int Hits; public string Making; }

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
            int cost = kind == "forge" ? 10 : 5;
            if (stone == null || stone.Def.type != "/obj/item/stack/sheet/mineral/stone" || stone.Amount < cost) return "Нужно " + cost + " каменных блоков.";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (PlaceSmithy(kind, at) == null) return "Здесь не построить: место занято.";
            UseStack(c, stone, cost);
            Sfx("ratchet", c.Position);
            return kind == "forge" ? "Вы складываете горн." : kind == "anvil" ? "Вы ставите наковальню." : "Вы выкладываете чан для воды.";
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

        void TickSmithy(float dt)
        {
            foreach (ForgeStation s in Smithy)
            {
                if (s.Kind != "forge") continue;
                if (s.Fuel > 0f) { s.Fuel = Mathf.Max(0f, s.Fuel - dt); s.Temp = Mathf.Min(100f, s.Temp + 5f * dt); }
                else s.Temp = Mathf.Max(0f, s.Temp - 5f * dt);
            }
        }

        void SetupHermitSmithy(Vector2 home, HashSet<int> used)
        {
            foreach (string k in new[] { "forge", "anvil", "basin" })
            {
                Int2 t = HomeTile(home, used);
                if (t.x >= 0) PlaceSmithy(k, t);
            }
        }
    }
}
