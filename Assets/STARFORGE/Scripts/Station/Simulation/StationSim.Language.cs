using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BlueMoon /datum/language (Tools/import_languages.py).</summary>
    [Serializable]
    public class LanguageDef
    {
        public string id, name, desc, key, flags = "";
        public string says = "says", asks = "asks", exclaims = "exclaims";
        public string[] syllables = new string[0];
        public float sentence = 5f, space = 55f;
        public int priority;
        public bool complex, restricted = true;
        public float apostrophe, additions;
        public string[] apostrophePrefix = new string[0], apostropheEnding = new string[0], prefixes = new string[0], endings = new string[0];

        // BM scramble_cache: the last 50 scrambled lines, oldest first
        [NonSerialized] public Dictionary<string, string> Cache = new Dictionary<string, string>();
        [NonSerialized] public List<string> CacheOrder = new List<string>();

        public bool Flag(string f) { return flags != null && flags.Contains(f); }
    }

    /// <summary>What a species' /datum/language_holder understands and speaks, and the restricted languages it may pick.</summary>
    [Serializable]
    public class SpeciesLanguages
    {
        public string id;
        public string[] understood = new string[0], spoken = new string[0], whitelist = new string[0];
    }

    [Serializable]
    class LanguageFile
    {
        public LanguageDef[] languages = new LanguageDef[0];
        public SpeciesLanguages[] species = new SpeciesLanguages[0];
        public int maxExtra = 1;
    }

    /// <summary>BlueMoon languages: scramble() for those who don't know the language, the species holders, the ",key" prefix.</summary>
    public static class Languages
    {
        public const string Common = "common";
        public const int CacheLength = 50;   // SCRAMBLE_CACHE_LEN

        static List<LanguageDef> all;
        static readonly Dictionary<string, LanguageDef> byId = new Dictionary<string, LanguageDef>();
        static readonly Dictionary<string, SpeciesLanguages> species = new Dictionary<string, SpeciesLanguages>();
        static int maxExtra = 1;
        static readonly SpeciesLanguages basic = new SpeciesLanguages { id = "", understood = new[] { Common }, spoken = new[] { Common } };

        static readonly Dictionary<string, string> Russian = new Dictionary<string, string>
        {
            { "common", "Общегалактический" }, { "draconic", "Драконий" }, { "machine", "Машинный" }, { "arachnid", "Арахнидский" },
            { "beachbum", "Пляжный" }, { "dwarf", "Дварфийский" }, { "aphasia", "Тарабарщина" }, { "corpspeak", "Корпоративный" },
            { "drone", "Язык дронов" }, { "acratarian", "Акратарский" }, { "cetria", "Цетрийский" }, { "demonic", "Демонический" },
            { "felinid", "Фелинидский" }, { "german", "Катценъяммер" }, { "vox", "Вокс-пиджин" }, { "buggy", "Жужжащий" },
            { "calcic", "Кальцийский" }, { "dunmeri", "Данмерис" }, { "moffic", "Моффийский" }, { "sergal", "Сергальский" },
            { "shadowtongue", "Язык теней" }, { "solcommon", "Солнечный общий" }, { "technorussian", "Технорусский" }, { "avian", "Птичий" },
            { "nyanese", "Нянский" }, { "monkey", "Обезьяний" }, { "mushroom", "Грибной" }, { "narsie", "Нар'Сийский" },
            { "neokanji", "Нео-Канджи" }, { "signlanguage", "Язык жестов" }, { "slime", "Слаймовый" }, { "swarmer", "Язык роя" },
            { "sylvan", "Сильван" }, { "tajaran", "Сииктайр" }, { "vampiric", "Кровососский" }, { "voltaic", "Вольтаик" },
            { "vulpkanin", "Канилунц" }, { "xenocommon", "Ксеноморфский" },
        };

        // say_mod verbs of the species and the atom defaults (verb_ask, verb_exclaim, verb_yell)
        static readonly Dictionary<string, string> Verbs = new Dictionary<string, string>
        {
            { "says", "говорит" }, { "asks", "спрашивает" }, { "exclaims", "восклицает" }, { "yells", "кричит" },
            { "hisses", "шипит" }, { "chitters", "стрекочет" }, { "beeps", "пищит" }, { "states", "констатирует" },
            { "rattles", "гремит" }, { "chirps", "щебечет" }, { "poofs", "пыхтит" }, { "buzzes", "жужжит" },
            { "bellows", "ревёт" }, { "gibbers", "тараторит" }, { "declares", "заявляет" }, { "meows", "мяукает" },
            { "purrs", "мурлычет" }, { "growls", "рычит" }, { "clicks", "щёлкает" }, { "honks", "хонкает" },
            { "flutters", "трепещет" }, { "shrieks", "визжит" }, { "squeaks", "пищит" }, { "barks", "лает" },
        };

        static void Load()
        {
            if (all != null) return;
            all = new List<LanguageDef>();
            TextAsset t = Resources.Load<TextAsset>("Data/languages");
            if (t == null) { Debug.LogError("STARFORGE: missing Resources/Data/languages"); return; }
            LanguageFile f = JsonUtility.FromJson<LanguageFile>(t.text);
            foreach (LanguageDef l in f.languages)
            {
                l.Cache = new Dictionary<string, string>();
                l.CacheOrder = new List<string>();
                all.Add(l);
                byId[l.id] = l;
            }
            foreach (SpeciesLanguages s in f.species) species[s.id] = s;
            maxExtra = f.maxExtra;
        }

        public static List<LanguageDef> All { get { Load(); return all; } }
        /// <summary>Additional languages a character may pick (Sandstorm max_languages; -1 is any number).</summary>
        public static int MaxExtra { get { Load(); return maxExtra; } }

        public static LanguageDef Get(string id)
        {
            Load();
            LanguageDef l;
            return id != null && byId.TryGetValue(id, out l) ? l : null;
        }

        /// <summary>get_message_language: the first language (in type order) whose key is the character after the comma.</summary>
        public static LanguageDef ByKey(char k)
        {
            Load();
            string s = k.ToString();
            foreach (LanguageDef l in all) if (l.key == s) return l;
            foreach (LanguageDef l in all) if (string.Equals(l.key, s, StringComparison.OrdinalIgnoreCase)) return l;
            return null;
        }

        /// <summary>The species' language holder; species without one get the base holder (Galactic Common).</summary>
        public static SpeciesLanguages For(string speciesId)
        {
            Load();
            SpeciesLanguages s;
            return speciesId != null && species.TryGetValue(speciesId, out s) ? s : basic;
        }

        /// <summary>On the character setup's list (SetLanguage): unrestricted, or whitelisted by the species.</summary>
        public static bool Pickable(LanguageDef l, string speciesId)
        {
            return l != null && (!l.restricted || Array.IndexOf(For(speciesId).whitelist, l.id) >= 0);
        }

        public static string Name(string id)
        {
            string n;
            if (id != null && Russian.TryGetValue(id, out n)) return n;
            LanguageDef l = Get(id);
            return l != null ? l.name : id;
        }

        /// <summary>say_mod: "!!" yells, "?" asks, "!" exclaims, anything else the species' say_mod.</summary>
        public static string Verb(string speciesSay, string text)
        {
            string v = speciesSay;
            if (text.EndsWith("!!")) v = "yells";
            else if (text.EndsWith("?")) v = "asks";
            else if (text.EndsWith("!")) v = "exclaims";
            string r;
            return !string.IsNullOrEmpty(v) && Verbs.TryGetValue(v, out r) ? r : "говорит";
        }

        static string Capitalize(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }
        static string Pick(string[] list, System.Random r) { return list.Length == 0 ? "" : list[r.Next(list.Length)]; }
        static bool Prob(float p, System.Random r) { return r.NextDouble() * 100.0 < p; }

        /// <summary>stars(): a quarter of the letters turn into asterisks (languages without syllables).</summary>
        public static string Stars(string phrase, System.Random r)
        {
            StringBuilder sb = new StringBuilder(phrase.Length);
            foreach (char ch in phrase) sb.Append(ch == ' ' || !Prob(25f, r) ? ch : '*');
            return sb.ToString();
        }

        /// <summary>/datum/language/proc/scramble, the BlueMoon version with apostrophes, prefixes and endings for complex languages.
        /// The same line always scrambles the same way while it is in the 50-line cache.</summary>
        public static string Scramble(LanguageDef l, string input, System.Random r)
        {
            if (l.syllables.Length == 0) return Stars(input, r);
            string cached;
            if (l.Cache.TryGetValue(input, out cached))
            {
                l.CacheOrder.Remove(input);
                l.CacheOrder.Add(input);
                return cached;
            }
            int size = input.Length;
            StringBuilder s = new StringBuilder();
            bool capitalize = true;
            while (s.Length < size)
            {
                string next = Pick(l.syllables, r);
                if (capitalize) { next = Capitalize(next); capitalize = false; }
                s.Append(next);
                int chance = r.Next(101);   // rand(100)
                if (chance <= l.sentence)
                {
                    s.Append(". ");
                    capitalize = true;
                    if (!l.complex) continue;
                    if (Prob(l.apostrophe, r)) { s.Append(Capitalize(Pick(l.apostrophePrefix, r))).Append('\''); capitalize = false; }
                    else if (Prob(l.additions, r)) { s.Append(Capitalize(Pick(l.prefixes, r))); capitalize = false; }
                }
                else if (chance <= l.space)
                {
                    s.Append(' ');
                    if (!l.complex) continue;
                    if (Prob(l.apostrophe, r)) s.Append(Pick(l.apostrophePrefix, r)).Append('\'');
                    else if (Prob(l.additions, r)) s.Append(Pick(l.prefixes, r));
                }
                else if (l.complex && Prob(l.apostrophe, r)) s.Append('\'').Append(Pick(l.apostropheEnding, r)).Append(' ');
                else if (l.complex && Prob(l.additions, r)) s.Append(Pick(l.endings, r)).Append(' ');
            }
            string text = s.ToString().Trim();
            // copytext_char(text, 1, -2): BM cuts the full stop and the letter before it
            if (text.EndsWith(".")) text = text.Substring(0, Mathf.Max(0, text.Length - 2));
            if (input.EndsWith("!") || input.EndsWith("?") || input.EndsWith(".")) text += input[input.Length - 1];
            l.Cache[input] = text;
            l.CacheOrder.Add(input);
            while (l.CacheOrder.Count > CacheLength) { l.Cache.Remove(l.CacheOrder[0]); l.CacheOrder.RemoveAt(0); }
            return text;
        }
    }

    public partial class StationSim
    {
        static readonly string[] Puzzled =
        {
            "Э-э… Я тебя не понимаю.", "Что? Можно на общем?", "Прости, я не знаю этого языка.", "Не понял ни слова.",
        };

        public string LastSpeech, LastLanguage;   // the last line said or transmitted, as spoken, and its language

        /// <summary>Languages from the species' holder plus the ones picked in the character setup (AssignLanguage grants them fully).</summary>
        public List<string> KnownLanguages(CrewMember c, bool spoken)
        {
            List<string> list = new List<string>();
            if (c == null || c.Profile == null) { list.Add(Languages.Common); return list; }
            SpeciesLanguages h = Languages.For(c.Profile.species);
            list.AddRange(spoken ? h.spoken : h.understood);
            if (c.Profile.languages != null)
                foreach (string id in c.Profile.languages)
                    if (!list.Contains(id) && Languages.Get(id) != null) list.Add(id);
            return list;
        }

        public bool Understands(CrewMember c, string lang) { return KnownLanguages(c, false).Contains(lang ?? Languages.Common); }
        public bool Speaks(CrewMember c, string lang) { return KnownLanguages(c, true).Contains(lang ?? Languages.Common); }

        /// <summary>get_selected_language: the chosen language if it can be spoken, else the spoken one with the highest default_priority.</summary>
        public string SpokenLanguage(CrewMember c)
        {
            if (!string.IsNullOrEmpty(c.Language) && Speaks(c, c.Language)) return c.Language;
            c.Language = null;
            string best = null;
            int top = 0;
            foreach (string id in KnownLanguages(c, true))
            {
                LanguageDef l = Languages.Get(id);
                int p = l != null ? l.priority : 0;
                if (best == null || p > top) { best = id; top = p; }
            }
            return best ?? Languages.Common;
        }

        /// <summary>",x" at the start (after the radio prefix): that language if the speaker can speak it. The three characters go either way.</summary>
        public string ParseLanguage(CrewMember c, ref string text)
        {
            if (text == null || text.Length < 2 || text[0] != ',') return null;
            LanguageDef l = Languages.ByKey(text[1]);
            if (l == null) return null;
            text = text.Substring(2).TrimStart();
            return Speaks(c, l.id) ? l.id : null;
        }

        /// <summary>What the listener makes of a line: the words if they know the language, its scramble otherwise.</summary>
        /// <summary>
        /// What one listener makes of a local line at a distance (each client decides for its own player): a language it does
        /// not know comes out as BM syllables, a whisper beyond 1.6 tiles and speech beyond 4.5 tiles break up. Seeded from
        /// the message, so the same line reads the same on every repaint and the shift's RNG is never touched.
        /// </summary>
        public string LocalTextFor(CrewMember listener, ChatMessage m, float distance)
        {
            string text = m.Text ?? "";
            if (!m.Local || m.System) return text;
            int seed = (m.Speaker ?? "").GetHashCode() ^ (m.Time ?? "").GetHashCode() ^ m.Origin.GetHashCode();
            if (listener != null && m.Speaker != VisibleName(listener) && !string.IsNullOrEmpty(m.Language) && !Understands(listener, m.Language))
            {
                LanguageDef l = Languages.Get(m.Language);
                if (l != null) text = Languages.Scramble(l, text, new System.Random(seed ^ 0x2A57));
            }
            if (m.Verb == "шепчет" && distance > 1.6f)
                text = Garble(text, 0.6f, new System.Random(seed ^ 0x5F31));
            else if (!string.IsNullOrEmpty(m.Verb) && distance > 4.5f)
            {
                float range = Mathf.Max(4.51f, m.HearingRange);
                text = Garble(text, Mathf.Clamp01((distance - 4.5f) / (range - 4.5f)), new System.Random(seed ^ 0x19C3));
            }
            return text;
        }

        public string HeardText(CrewMember listener, string lang, string text)
        {
            if (listener == null || Understands(listener, lang)) return text;
            LanguageDef l = Languages.Get(lang);
            return l != null ? Languages.Scramble(l, text, rng) : text;
        }

        /// <summary>The language icon in chat, as [Name]: hidden for an understood Common, for the rest shown unless the flags hide it.</summary>
        string LanguageTag(CrewMember listener, string lang)
        {
            LanguageDef l = Languages.Get(lang);
            if (l == null) return null;
            bool understood = listener == null || Understands(listener, lang);
            if (understood ? l.Flag("LANGUAGE_HIDE_ICON_IF_UNDERSTOOD") : l.Flag("LANGUAGE_HIDE_ICON_IF_NOT_UNDERSTOOD")) return null;
            return Languages.Name(lang);
        }

        string SpeechVerb(CrewMember c, string text)
        {
            // the character's own verb for plain lines (character setup); questions and shouts keep theirs
            if (c.Profile != null && !string.IsNullOrEmpty(c.Profile.sayVerb) && !text.TrimEnd().EndsWith("?") && !text.TrimEnd().EndsWith("!")) return c.Profile.sayVerb.Trim();
            SpeciesDef s = c.Profile != null ? CrewCatalog.Instance.Species.Find(x => x.id == c.Profile.species) : null;
            if (c.Profile != null && !c.Profile.russianVerbs)
            {
                // BM's own English verbs, untranslated
                string t = text.TrimEnd();
                return t.EndsWith("?") ? "asks" : t.EndsWith("!") ? "exclaims" : (s != null && !string.IsNullOrEmpty(s.say) ? s.say : "says");
            }
            return Languages.Verb(s != null ? s.say : "says", text);
        }

        /// <summary>Bots who share a native tongue with someone near them now and then use it among themselves.</summary>
        string BotLanguage(CrewMember c)
        {
            string lang = SpokenLanguage(c);
            if (c.IsPlayer || lang != Languages.Common) return lang;
            foreach (string id in KnownLanguages(c, true))
            {
                if (id == Languages.Common) continue;
                foreach (CrewMember o in Crew)
                {
                    if (o == c || o.Dead || o.IsPlayer || (o.Position - c.Position).sqrMagnitude > 36f || !Understands(o, id)) continue;
                    return Random01 < 0.35f ? id : lang;
                }
            }
            return lang;
        }

        /// <summary>A bot that heard the player in a language it doesn't know: a puzzled reply instead of an answer.</summary>
        string PuzzledLine() { return Puzzled[rng.Next(Puzzled.Length)]; }
    }
}
