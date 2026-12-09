using System.Collections.Generic;
using System;
using UnityEngine;

namespace Starforge
{
    /// <summary>Looks and identity of a crew member or the player. Serialisable for saves.</summary>
    [Serializable]
    public class CharacterProfile
    {
        public string name = "Новый сотрудник";
        public string species = "human";
        public bool female;
        public Color skin = new Color(1f, 0.86f, 0.74f);
        public string hair = "hair_a";
        public Color hairColor = new Color(0.35f, 0.22f, 0.12f);
        public Color eyes = new Color(0.25f, 0.45f, 0.75f);
        public string jobId = "assistant";
        public int age = 25;
        // The adult module is intentional. Old characters and generated crew default to No.
        public LewdPreference erpPreference, restraintPreference, nonConPreference;
        public bool requireLewdBarrier, textOnlyLewd;
        public float lewdTolerance = 1f;
        public int genitalStyle, genitalSize = 2, chestSize, bellySize, hipsSize;
        public bool customAnatomyColor;
        public Color anatomyColor = new Color(0.72f, 0.43f, 0.38f);
        // anatomy variants (ids in AdultCatalog.PenisTypes / VulvaTypes / BreastShapes); old saves get the defaults
        public string penisType = "human", vulvaType = "human", breastShape = "pair";
        public bool testicles = true;
        public int testicleSize = 2;
        public string bio = "";
        public string ears = "", tail = "", snout = "", horns = "", frills = "", wings = "";
        public Color mutant1 = new Color(0.85f, 0.45f, 0.2f);
        public Color mutant2 = new Color(0.95f, 0.9f, 0.85f);
        public Color mutant3 = new Color(0.25f, 0.2f, 0.2f);
        public List<string> quirks = new List<string>();
        public List<string> loadout = new List<string>();
        public List<string> languages = new List<string>();   // BM additional languages (character setup, max_languages)
        // BM character setup, more of it (Tools/import_appearance.py): facial hair, underwear, hair gradient, markings
        public string facial = "";
        public Color facialColor = new Color(0.35f, 0.22f, 0.12f);
        public bool facialMatchHair = true;
        public string gradient = "";
        public Color gradientColor = new Color(0.85f, 0.75f, 0.6f);
        public string underwear = "", undershirt = "", socks = "";
        public Color underwearColor = Color.white, undershirtColor = Color.white, socksColor = Color.white;
        public string marking = "";
        public float height = 1f;           // 0.92 .. 1.08: a slightly shorter or taller person
        public float build = 1f;            // 0.92 .. 1.1: slimmer or broader (width)

        // BM character setup, the rest of it (STARFORGE character tabs)
        // identity
        public bool noName;                 // shown as "Неизвестный" until an ID card says otherwise
        public bool hideCkey;               // the player's account name stays hidden in the round-end and admin lists
        public bool customBlood;
        public Color bloodColor = new Color(0.55f, 0.02f, 0.02f);
        public bool suitTail = true;        // space suits make room for a tail
        // PDA
        public Color pdaColor = new Color(0.36f, 0.75f, 0.65f);
        public string pdaStyle = "Классический", pdaModel = "Стандартный", pdaRingtone = "Бип", pdaTheme = "Нанотрейзен";
        // clothes and gear
        public string backpack = "Рюкзак", uplink = "КПК", jumpsuit = "Комбинезон";
        // background
        public string flavor = "", flavorSilicon = "", smell = "", speciesLore = "", oocNotes = "", deathEmote = "", secRecord = "", medRecord = "";
        // looks
        public string customSpecies = "";   // the species' name as shown on examine
        public bool advancedColors, allowGlow, alienParts;
        public float bodySize = 1f;         // 0.5 .. 2: the sprite's size (BM body_size)
        public float normalSize = 1f;       // the size clothes and hit boxes are fitted to
        public int weight = 70;             // kg
        // eyes
        public string eyeShape = "Обычные";
        public bool eyeGlow, heterochromia;
        public Color eyesRight = new Color(0.25f, 0.45f, 0.75f);
        // body parts and their colours (advanced colours)
        public Color tailColor1 = new Color(0.3f, 0.3f, 0.3f), tailColor2 = new Color(0f, 1f, 1f);
        public Color earsColor1 = new Color(0.3f, 0.3f, 0.3f), earsColor2 = new Color(0f, 1f, 1f);
        public Color snoutColor1 = new Color(0.37f, 0.37f, 0.37f), snoutColor2 = new Color(0.3f, 0.3f, 0.3f);
        public Color wingsColor = Color.white, spineColor = Color.white, hornsColor = new Color(0.49f, 0.29f, 0.25f);
        public string legs = "Обычные", taur = "", meat = "Обычное", spine = "";
        // markings and tattoos, per body part
        public List<MarkingEntry> markings = new List<MarkingEntry>();
        // modifications: limbs (l_arm, r_arm, l_leg, r_leg: "" own, else a prosthesis brand) and organs
        public string[] limbs = { "", "", "", "" };
        public string[] organs = { "", "", "", "", "", "" };   // eyes, ears, heart, lungs, liver, stomach
        // speech and voice
        public string sayVerb = "", accent = "", laugh = "", voice = "", deathSound = "";
        public string scream = "";          // WhiteMoon scream_types: whose scream the *scream emote and pain use ("" = by sex)
        public bool russianVerbs = true, runechatCustom;
        public Color runechatColor = new Color(0f, 1f, 1f);
        public int voiceSpeed = 8;
        public float voicePitch = 0.9f, voiceVariance = 0.4f;

        public static readonly string[] Prostheses = { "Стандартная", "Xion", "Bishop", "Cybersolutions", "Grayson", "Hephaestus", "Nanotrasen", "Talon", "Veymed", "Morpheus" };
        public static readonly string[] OrganKinds = { "Органический", "Кибернетический", "Улучшенный кибернетический" };
        public static readonly string[] OrganNames = { "Глаза", "Уши", "Сердце", "Лёгкие", "Печень", "Желудок" };
        public static readonly string[] LimbNames = { "Левая рука", "Правая рука", "Левая нога", "Правая нога" };

        /// <summary>The plating colour of a prosthesis brand (the limb is drawn in it).</summary>
        public static Color ProsthesisColor(string brand)
        {
            switch (brand)
            {
                case "Xion": return new Color(0.42f, 0.44f, 0.4f);
                case "Bishop": return new Color(0.88f, 0.9f, 0.94f);
                case "Cybersolutions": return new Color(0.5f, 0.52f, 0.58f);
                case "Grayson": return new Color(0.34f, 0.36f, 0.42f);
                case "Hephaestus": return new Color(0.55f, 0.5f, 0.32f);
                case "Nanotrasen": return new Color(0.62f, 0.68f, 0.78f);
                case "Talon": return new Color(0.3f, 0.26f, 0.22f);
                case "Veymed": return new Color(0.92f, 0.86f, 0.8f);
                case "Morpheus": return new Color(0.48f, 0.5f, 0.52f);
                default: return new Color(0.6f, 0.62f, 0.65f);
            }
        }

        public static readonly Color[] SkinTones =
        {
            new Color(1f, 0.88f, 0.78f), new Color(0.98f, 0.82f, 0.68f), new Color(0.90f, 0.72f, 0.56f),
            new Color(0.76f, 0.56f, 0.40f), new Color(0.58f, 0.40f, 0.27f), new Color(0.40f, 0.27f, 0.18f),
        };
        public static readonly Color[] ScaleTones =
        {
            new Color(0.35f, 0.70f, 0.35f), new Color(0.25f, 0.55f, 0.65f), new Color(0.70f, 0.55f, 0.30f),
            new Color(0.65f, 0.30f, 0.30f), new Color(0.55f, 0.55f, 0.60f), new Color(0.85f, 0.80f, 0.70f),
        };
        public static readonly Color[] HairColors =
        {
            new Color(0.10f, 0.08f, 0.07f), new Color(0.35f, 0.22f, 0.12f), new Color(0.60f, 0.40f, 0.20f),
            new Color(0.90f, 0.78f, 0.50f), new Color(0.70f, 0.25f, 0.12f), new Color(0.85f, 0.85f, 0.85f),
            new Color(0.30f, 0.35f, 0.80f), new Color(0.80f, 0.30f, 0.60f),
        };
        public static readonly Color[] EyeColors =
        {
            new Color(0.25f, 0.45f, 0.75f), new Color(0.30f, 0.55f, 0.30f), new Color(0.40f, 0.25f, 0.12f),
            new Color(0.45f, 0.45f, 0.50f), new Color(0.75f, 0.55f, 0.10f), new Color(0.60f, 0.15f, 0.15f),
        };

        static readonly string[] MaleNames = { "Алекс", "Виктор", "Дмитрий", "Иван", "Лео", "Марк", "Никита", "Олег", "Павел", "Роман", "Сергей", "Тимур", "Фёдор", "Эрик", "Ян", "Кай", "Арсений", "Гордей", "Лукас", "Мирон" };
        static readonly string[] FemaleNames = { "Алиса", "Вера", "Дарья", "Ева", "Злата", "Ирина", "Кира", "Лана", "Мира", "Нина", "Ольга", "Полина", "Рита", "София", "Тая", "Юлия", "Ника", "Агата", "Элина", "Майя" };
        static readonly string[] Surnames = { "Винтер", "Орлов", "Стоун", "Кравец", "Новак", "Лебедев", "Рейн", "Кейн", "Мартин", "Соколов", "Шторм", "Блэк", "Грей", "Фокс", "Ворон", "Миллер", "Хант", "Север", "Вольф", "Марс", "Дрейк", "Зорин", "Ким", "Рид" };
        static readonly string[] LizardNames = { "Скасс", "Ришша", "Тхал", "Ксар", "Висса", "Шерр", "Заксис", "Тирр" };
        static readonly string[] MothNames = { "Пыльца", "Светоч", "Лунный Мех", "Тихий Шорох", "Шёлк", "Мерцание" };

                public CharacterProfile Clone()
        {
            CharacterProfile c = (CharacterProfile)MemberwiseClone();
            c.quirks = new List<string>(quirks);
            c.loadout = new List<string>(loadout);
            c.languages = new List<string>(languages ?? new List<string>());
            c.markings = new List<MarkingEntry>();
            if (markings != null) foreach (MarkingEntry m in markings) c.markings.Add(new MarkingEntry { zone = m.zone, id = m.id, color = m.color, color2 = m.color2, color3 = m.color3 });
            c.limbs = (string[])(limbs ?? new string[4]).Clone();
            c.organs = (string[])(organs ?? new string[6]).Clone();
            return c;
        }

        public static CharacterProfile Random(System.Random rng, CrewCatalog catalog)
        {
            CharacterProfile p = new CharacterProfile();
            double roll = rng.NextDouble();
            // Mostly humans, then the other BM roundstart species (plasmamen only with their envirosuit, so not at random).
            p.species = "human";
            if (roll >= 0.5 && catalog.Species.Count > 1)
            {
                List<SpeciesDef> pool = catalog.Species.FindAll(s => s.id != "human" && s.breath != "plasma" && s.breath != "tox");
                if (pool.Count > 0) p.species = pool[rng.Next(pool.Count)].id;
            }
            if (catalog.Species.Find(s => s.id == p.species) == null) p.species = "human";
            p.female = rng.NextDouble() < 0.5;
            p.skin = p.species == "human" ? SkinTones[rng.Next(SkinTones.Length)] : ScaleTones[rng.Next(ScaleTones.Length)];
            p.hairColor = HairColors[rng.Next(HairColors.Length)];
            p.eyes = EyeColors[rng.Next(EyeColors.Length)];
            if (catalog.Hair.Count > 0)
            {
                HairDef h = catalog.Hair[rng.Next(Mathf.Min(catalog.Hair.Count, 120))];
                p.hair = p.species == "human" ? h.id : (rng.NextDouble() < 0.7 ? "bald" : h.id);
            }
            p.name = RandomName(rng, p.species, p.female);
            p.age = 20 + rng.Next(35);
            p.mutant1 = HairColors[rng.Next(HairColors.Length)];
            p.mutant2 = SkinTones[rng.Next(SkinTones.Length)];
            // a beard on some men, plain underwear on everyone (BM random_underwear): drawn from the person's own name,
            // not from the shift's generator, so adding looks never changes who comes on shift or what happens on it
            System.Random look = new System.Random(p.name.GetHashCode() ^ 0x5f3759df);
            List<AppearanceDef> beards = AppearanceDB.Facial;
            if (!p.female && p.species == "human" && beards.Count > 0 && look.NextDouble() < 0.3) p.facial = beards[look.Next(beards.Count)].id;
            AppearanceDef uw = AppearanceDB.Underwear.Find(a => a.color && a.gender != "FEMALE");
            if (uw != null) { p.underwear = uw.id; p.underwearColor = new Color(0.9f, 0.9f, 0.92f); }

            if (p.species == "lizard")
            {
                List<AccessoryDef> list = ContentDB.Instance.Accessories;
                AccessoryDef tail = list.Find(a => a.group == "tails" && a.name.ToLower().Contains("smooth")) ?? list.Find(a => a.group == "tails");
                AccessoryDef snout = list.Find(a => a.group == "snouts" && a.name.ToLower().Contains("round")) ?? list.Find(a => a.group == "snouts");
                if (tail != null) p.tail = tail.id;
                if (snout != null) p.snout = snout.id;
                p.mutant1 = p.skin;
            }
            return p;
        }

        public static string RandomName(System.Random rng, string species, bool female)
        {
            if (species == "lizard") return LizardNames[rng.Next(LizardNames.Length)] + "-" + LizardNames[rng.Next(LizardNames.Length)].ToLower();
            if (species == "moth") return MothNames[rng.Next(MothNames.Length)];
            string first = female ? FemaleNames[rng.Next(FemaleNames.Length)] : MaleNames[rng.Next(MaleNames.Length)];
            return first + " " + Surnames[rng.Next(Surnames.Length)];
        }

        /// <summary>The new look fields in the sprite cache key.</summary>
        string LooksKey
        {
            get
            {
                System.Text.StringBuilder b = new System.Text.StringBuilder("|L");
                if (markings != null) foreach (MarkingEntry m in markings) b.Append(m.zone).Append(m.id).Append(ColorUtility.ToHtmlStringRGB(m.color)).Append(ColorUtility.ToHtmlStringRGB(m.color2)).Append(ColorUtility.ToHtmlStringRGB(m.color3)).Append(';');
                if (limbs != null) foreach (string l in limbs) b.Append(l).Append(',');
                if (heterochromia) b.Append("H").Append(ColorUtility.ToHtmlStringRGB(eyesRight));
                if (advancedColors)
                    b.Append("A").Append(ColorUtility.ToHtmlStringRGB(tailColor1)).Append(ColorUtility.ToHtmlStringRGB(tailColor2)).Append(ColorUtility.ToHtmlStringRGB(earsColor1))
                     .Append(ColorUtility.ToHtmlStringRGB(earsColor2)).Append(ColorUtility.ToHtmlStringRGB(snoutColor1)).Append(ColorUtility.ToHtmlStringRGB(snoutColor2))
                     .Append(ColorUtility.ToHtmlStringRGB(wingsColor)).Append(ColorUtility.ToHtmlStringRGB(hornsColor));
                return b.ToString();
            }
        }

        public string AppearanceKey
        {
            get
            {
                return species + (female ? "f" : "m") + ColorUtility.ToHtmlStringRGB(skin) + hair + ColorUtility.ToHtmlStringRGB(hairColor)
                       + ColorUtility.ToHtmlStringRGB(eyes) + jobId + ears + tail + snout + horns + frills + wings
                       + ColorUtility.ToHtmlStringRGB(mutant1) + ColorUtility.ToHtmlStringRGB(mutant2) + ColorUtility.ToHtmlStringRGB(mutant3)
                       + "|" + facial + (facialMatchHair ? "" : ColorUtility.ToHtmlStringRGB(facialColor)) + "|" + gradient + ColorUtility.ToHtmlStringRGB(gradientColor)
                       + "|" + underwear + ColorUtility.ToHtmlStringRGB(underwearColor) + "|" + undershirt + ColorUtility.ToHtmlStringRGB(undershirtColor)
                       + "|" + socks + ColorUtility.ToHtmlStringRGB(socksColor) + "|" + marking + LooksKey;
            }
        }
    }

    /// <summary>One marking or tattoo on one body part (BM body markings, per zone), in up to three colours.</summary>
    [Serializable]
    public class MarkingEntry
    {
        public string zone = "chest";       // head, chest, l_arm, r_arm, l_leg, r_leg
        public string id = "";
        public Color color = Color.white, color2 = Color.white, color3 = Color.white;
    }

    /// <summary>Character traits that drive decisions (0..1).</summary>
    [Serializable]
    public class Personality
    {
        /// <summary>Speech style tag (like Barotrauma's dialog tags): professional, laid_back, rude, tough, joker, fearful, eccentric.</summary>
        public string tag = "professional";
        public float diligence;
        public float sociability;
        public float temper;
        public float mischief;

        public static Personality Random(System.Random rng)
        {
            Personality p = new Personality();
            p.diligence = (float)rng.NextDouble();
            p.sociability = (float)rng.NextDouble();
            p.temper = (float)rng.NextDouble();
            p.mischief = (float)(rng.NextDouble() * rng.NextDouble());
            string[] tags = { "professional", "professional", "laid_back", "laid_back", "rude", "tough", "joker", "fearful", "eccentric" };
            p.tag = tags[rng.Next(tags.Length)];
            if (p.tag == "rude") p.temper = Mathf.Max(p.temper, 0.5f);
            if (p.tag == "joker") p.mischief = Mathf.Max(p.mischief, 0.35f);
            return p;
        }

        public string Describe()
        {
            string a = diligence > 0.66f ? "трудолюбивый" : (diligence < 0.33f ? "ленивый" : "исполнительный");
            string b = sociability > 0.66f ? "общительный" : (sociability < 0.33f ? "замкнутый" : "сдержанный");
            string c = temper > 0.66f ? "вспыльчивый" : (temper < 0.33f ? "спокойный" : "уравновешенный");
            string s = a + ", " + b + ", " + c;
            if (mischief > 0.5f) s += ", склонен к шалостям";
            return s + " (" + TagName(tag) + ")";
        }

        public static string TagName(string tag)
        {
            switch (tag)
            {
                case "laid_back": return "расслабленный";
                case "rude": return "грубоватый";
                case "tough": return "крутой";
                case "joker": return "шутник";
                case "fearful": return "пугливый";
                case "eccentric": return "чудак";
                default: return "профессионал";
            }
        }
    }
}
