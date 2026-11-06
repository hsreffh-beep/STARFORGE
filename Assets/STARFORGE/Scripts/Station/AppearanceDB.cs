using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable]
    public class AppearanceDef
    {
        public string id, name, sprite, spriteF = "", gender = "";
        public bool color;
    }

    /// <summary>BM sprite accessories of the character setup beyond hair (Resources/Data/appearance.json).</summary>
    public static class AppearanceDB
    {
        [Serializable] class FileData
        {
            public List<AppearanceDef> facial = new List<AppearanceDef>(), underwear = new List<AppearanceDef>(), undershirt = new List<AppearanceDef>(),
                socks = new List<AppearanceDef>(), gradients = new List<AppearanceDef>(), markings = new List<AppearanceDef>();
        }
        static FileData data;
        static readonly Dictionary<string, AppearanceDef> cache = new Dictionary<string, AppearanceDef>();

        static FileData D
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/appearance");
                data = t != null ? JsonUtility.FromJson<FileData>(t.text) : new FileData();
                return data;
            }
        }

        public static List<AppearanceDef> Facial { get { return D.facial; } }
        public static List<AppearanceDef> Underwear { get { return D.underwear; } }
        public static List<AppearanceDef> Undershirt { get { return D.undershirt; } }
        public static List<AppearanceDef> Socks { get { return D.socks; } }
        public static List<AppearanceDef> Gradients { get { return D.gradients; } }
        public static List<AppearanceDef> Markings { get { return D.markings; } }

        public static AppearanceDef Find(List<AppearanceDef> list, string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return list.Find(a => a.id == id);
        }

        /// <summary>Russian names for the common words of BM accessory names.</summary>
        public static string Ru(string n)
        {
            string[,] w = {
                { "Beard", "Борода" }, { "Moustache", "Усы" }, { "Sideburns", "Бакенбарды" }, { "Mutton Chops", "Бакенбарды-котлеты" }, { "with", "и" },
                { "Long", "длинная" }, { "Very", "очень" }, { "Full", "полная" }, { "Shaved", "бритьё" }, { "Boxers", "Боксёры" }, { "Briefs", "Брифы" },
                { "Boxer", "Боксёры-" }, { "Long John Bottoms", "Кальсоны" }, { "Long John Shirt", "Нательная рубаха" }, { "Shirt", "Футболка" },
                { "Tank Top", "Майка" }, { "Tank top", "Майка" }, { "Knee-high", "Гольфы" }, { "Knee-High", "Гольфы" }, { "Normal", "Носки" }, { "Short", "Короткие" },
                { "Striped", "полосатые" }, { "Longsleeve", "Лонгслив" }, { "Cowboy", "Ковбойская" }, { "Sports", "спортивная" }, { "Jersey", "джерси" },
                { "Bowling", "боулинг" }, { "Black", "чёрная" }, { "Red", "красная" }, { "Blue", "синяя" }, { "Green", "зелёная" }, { "White", "белая" },
                { "Navy", "тёмно-синяя" }, { "Shortsleeved", "с коротким рукавом" }, { "Partial", "Частично" }, { "Fade", "переход" }, { "fade", "переход" },
            };
            // longest words first, so "Long John Shirt" is not eaten by "Long" and "Shirt"
            List<int> order = new List<int>();
            for (int i = 0; i < w.GetLength(0); i++) order.Add(i);
            order.Sort((x, y) => w[y, 0].Length.CompareTo(w[x, 0].Length));
            foreach (int i in order) n = n.Replace(w[i, 0], w[i, 1]);
            return n.Replace("\\'", "'");
        }
    }
}
