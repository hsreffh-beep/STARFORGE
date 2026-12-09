using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum LewdPreference { No, Ask, Yes }

    /// <summary>
    /// Explicitly authored STARFORGE content. Legacy imported station data still passes through ContentFilter.
    /// Items, restraint clothing and their art follow WhiteMoon (Skyrat lewd_items) and BlueMoon's KinkMate stock.
    /// </summary>
    public static class AdultCatalog
    {
        public const string Vendor = "/obj/machinery/vending/lustwish";
        public const string Wand = "/obj/item/starforge_adult/wand";
        public const string Rope = "/obj/item/starforge_adult/silk_rope";
        public const string Barrier = "/obj/item/starforge_adult/barrier";
        public const string Vibrator = "/obj/item/starforge_adult/vibrator";
        public const string Dildo = "/obj/item/starforge_adult/dildo";
        public const string Fleshlight = "/obj/item/starforge_adult/fleshlight";
        public const string Feather = "/obj/item/starforge_adult/feather";
        public const string Paddle = "/obj/item/starforge_adult/spanking_pad";
        // restraint clothing: worn in its slot like any clothes (E), drawn on the body; the blindfold is a BM blindfold subtype
        public const string BallGag = "/obj/item/clothing/mask/starforge_ballgag";
        public const string Blindfold = "/obj/item/clothing/glasses/blindfold/starforge_kinky";
        public const string Collar = "/obj/item/clothing/neck/starforge_collar";
        public const string Headphones = "/obj/item/clothing/ears/starforge_kinkphones";
        public const string Mittens = "/obj/item/clothing/gloves/starforge_ballmittens";
        public const string Shackles = "/obj/item/clothing/suit/starforge_shackles";
        public const string Straitjacket = "/obj/item/clothing/suit/starforge_latex_straitjacket";

        /// <summary>Rope ties (CrewMember.LewdTies bits) and the strip drawn for each, tinted with the rope colour.</summary>
        public const int TieBody = 1, TieArms = 2, TieLegs = 4, TieGroin = 8, TieAll = TieBody | TieArms | TieLegs | TieGroin;
        public static readonly int[] TieBits = { TieBody, TieArms, TieLegs, TieGroin };
        public static readonly string[] TieNames = { "Корпус", "Руки", "Ноги", "Пах" };
        public static readonly string[] TieSprites = { "tie_body", "tie_arms", "tie_legs", "tie_groin" };
        public static readonly string[] TieSlots = { "lewd_tie_body", "lewd_tie_arms", "lewd_tie_legs", "lewd_tie_groin" };
        public const string RopeTint = "#E8709E";

        static readonly Dictionary<string, string> iconFiles = new Dictionary<string, string>
        {
            { Vendor, "icon_vendor" }, { Wand, "icon_wand" }, { Rope, "icon_rope" }, { Barrier, "icon_barrier" },
            { Vibrator, "icon_vibrator" }, { Dildo, "icon_dildo" }, { Fleshlight, "icon_fleshlight" }, { Feather, "icon_feather" },
            { Paddle, "icon_paddle" }, { BallGag, "icon_ballgag" }, { Blindfold, "icon_blindfold" }, { Collar, "icon_collar" },
            { Headphones, "icon_headphones" }, { Mittens, "icon_mittens" }, { Shackles, "icon_shackles" }, { Straitjacket, "icon_straitjacket" },
        };

        public static IEnumerable<ItemDef> CreateItems()
        {
            yield return Device(Wand, "Интимный вибратор", "Ручной вибратор-«палочка». Z — включить, ЛКМ по себе или по партнёру — использовать.", 2);
            yield return Device(Vibrator, "Вибратор", "Небольшой вибратор. Z — включить, ЛКМ по себе или по партнёру — использовать.", 2);
            yield return Device(Dildo, "Дилдо", "Игрушка из мягкого силикона. ЛКМ по себе или по партнёру — использовать.", 2);
            yield return Device(Fleshlight, "Мастурбатор", "Мягкий мастурбатор в корпусе. ЛКМ по себе или по партнёру — использовать.", 2);
            yield return Device(Feather, "Перо", "Длинное мягкое перо. ЛКМ по себе или по партнёру — пощекотать.", 1);
            yield return Device(Paddle, "Шлёпалка", "Кожаная шлёпалка. ЛКМ по партнёру — отшлёпать.", 2);
            yield return Device(Rope, "Мягкие путы", "Шёлковая верёвка для шибари. ЛКМ по себе или по партнёру — выбрать, что связать.", 2);
            yield return Device(Barrier, "Презерватив", "Одноразовая барьерная защита. Z — надеть или снять.", 1);
            yield return Wear(BallGag, "Кляп-шарик", "Мешает говорить внятно. Надевается на лицо (E).", "mask", "worn_ballgag");
            yield return Wear(Blindfold, "Повязка на глаза", "Плотная повязка: в ней ничего не видно.", "eyes", "worn_blindfold");
            yield return Wear(Collar, "Кожаный ошейник", "Ошейник с кольцом.", "neck", "worn_collar");
            yield return Wear(Headphones, "Наушники", "Мягкие розовые наушники.", "ears", "worn_headphones");
            yield return Wear(Mittens, "Варежки-шары", "В них нельзя ничего держать и использовать.", "gloves", "worn_mittens");
            yield return Wear(Shackles, "Кандалы", "Скованные цепочкой браслеты: руки не свободны.", "suit", "worn_shackles");
            yield return Wear(Straitjacket, "Латексная смирительная рубашка", "Руки остаются прижаты к телу.", "suit", "worn_straitjacket");
        }

        static ItemDef Device(string type, string name, string desc, int wclass)
        {
            return new ItemDef { type = type, name = name, desc = desc, s = -1, wclass = wclass, kind = "adult_device" };
        }

        static ItemDef Wear(string type, string name, string desc, string slot, string worn)
        {
            return new ItemDef { type = type, name = name, desc = desc, s = -1, wclass = 2, kind = "clothing", slot = slot, worn = ArtFolder + worn };
        }

        public static bool IsAdult(string type) { return type != null && iconFiles.ContainsKey(type) && type != Vendor; }

        /// <summary>Toys used on yourself (Z) or on a partner (the ERP panel).</summary>
        public static bool IsToy(string type) { return type == Wand || type == Vibrator || type == Dildo || type == Fleshlight; }

        /// <summary>Restraint clothing: putting it on someone else needs their consent to restraint play.</summary>
        public static bool IsRestraint(string type)
        {
            return type == BallGag || type == Blindfold || type == Collar || type == Headphones || type == Mittens || type == Shackles || type == Straitjacket;
        }

        /// <summary>Restraints that leave the hands useless while worn.</summary>
        public static bool BindsHands(string type) { return type == Mittens || type == Shackles || type == Straitjacket; }

        /// <summary>LustWish shop tab: 1 clothes, 2 bondage, 3 toys, 4 protection.</summary>
        public static int ShopTab(ItemDef item)
        {
            if (item.type == Barrier) return 4;
            if (IsRestraint(item.type) || item.type == Rope || item.type == Paddle) return 2;
            if (item.kind == "adult_device") return 3;
            return 1;
        }

        /// <summary>Penis variants: sheet Characters/adult_wm/penis_&lt;id&gt; (Tools/build_adult_wm.py keeps the same list).</summary>
        public static readonly string[] PenisTypes = { "human", "knotted", "barbknot", "flared", "tapered", "thick", "hemi", "hemiknot", "nondescript", "tentacle", "sheath", "slit" };
        public static readonly string[] PenisNames = { "Человеческий", "С узлом", "С узлом и шипами", "Расширенный", "Сужающийся", "Толстый", "Гемипенис", "Гемипенис с узлом", "Нейтральный", "Щупальце", "В чехле", "Щель" };
        public static readonly string[] VulvaTypes = { "human", "hairy", "furred", "spade", "cloaca", "gaping", "dentata", "tentacle" };
        public static readonly string[] VulvaNames = { "Обычная", "С волосами", "Меховая", "Спейд", "Клоака", "Раскрытая", "Дентата", "Щупальца" };
        public static readonly string[] BreastShapes = { "pair", "quad", "sextuple" };
        public static readonly string[] BreastNames = { "Две", "Четыре", "Шесть" };

        /// <summary>The id if the list has it, otherwise the list's first (default) entry.</summary>
        public static string Pick(string[] ids, string id)
        {
            return System.Array.IndexOf(ids, id) >= 0 ? id : ids[0];
        }

        /// <summary>Resources/Characters subfolder with the WhiteMoon (Skyrat lewd_items, S.P.L.U.R.T.) art: icons, worn layers, anatomy.</summary>
        public const string ArtFolder = "adult_wm/";

        static readonly Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>();

        /// <summary>Item and LustWish icons (32×32) from WhiteMoon, CC BY-SA 3.0 — see docs/CREDITS_WHITEMOON.md.</summary>
        public static Sprite Icon(string type)
        {
            if (type == null || !iconFiles.TryGetValue(type, out string name)) return null;
            if (icons.TryGetValue(type, out Sprite cached)) return cached;
            Texture2D tex = Resources.Load<Texture2D>("Characters/" + ArtFolder + name);
            Sprite icon = null;
            if (tex != null)
                icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 32, 0, SpriteMeshType.FullRect);
            else
                Debug.LogWarning("STARFORGE: Characters/" + ArtFolder + name + " is missing");
            icons[type] = icon;
            return icon;
        }
    }
}
