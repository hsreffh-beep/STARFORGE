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
            // a beard on some men, plain underwear on everyone (BM random_underwear), a slight spread of height and build
            List<AppearanceDef> beards = AppearanceDB.Facial;
            if (!p.female && p.species == "human" && beards.Count > 0 && rng.NextDouble() < 0.3) p.facial = beards[rng.Next(beards.Count)].id;
            AppearanceDef uw = AppearanceDB.Underwear.Find(a => a.color && a.gender != "FEMALE");
            if (uw != null) { p.underwear = uw.id; p.underwearColor = new Color(0.9f, 0.9f, 0.92f); }
            // height and build are not drawn (stretching broke the pixel art); the draws stay so the crew rolls the same
            p.height = 0.95f + (float)rng.NextDouble() * 0.1f;
            p.build = 0.96f + (float)rng.NextDouble() * 0.08f;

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

        public string AppearanceKey
        {
            get
            {
                return species + (female ? "f" : "m") + ColorUtility.ToHtmlStringRGB(skin) + hair + ColorUtility.ToHtmlStringRGB(hairColor)
                       + ColorUtility.ToHtmlStringRGB(eyes) + jobId + ears + tail + snout + horns + frills + wings
                       + ColorUtility.ToHtmlStringRGB(mutant1) + ColorUtility.ToHtmlStringRGB(mutant2) + ColorUtility.ToHtmlStringRGB(mutant3)
                       + "|" + facial + (facialMatchHair ? "" : ColorUtility.ToHtmlStringRGB(facialColor)) + "|" + gradient + ColorUtility.ToHtmlStringRGB(gradientColor)
                       + "|" + underwear + ColorUtility.ToHtmlStringRGB(underwearColor) + "|" + undershirt + ColorUtility.ToHtmlStringRGB(undershirtColor)
                       + "|" + socks + ColorUtility.ToHtmlStringRGB(socksColor) + "|" + marking;
            }
        }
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
