using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class SkillValue { public string id; public int value; }
    [Serializable] public class OutfitItem { public string slot; public string type; }

    /// <summary>A station job imported from BlueMoon (Tools/import_characters.py → jobs.json).</summary>
    [Serializable]
    public class JobDef
    {
        public string id;
        public string title;
        public string name;
        public string department;
        public int slots;
        public int spawnSlots;
        public bool head;
        public string supervisors;
        public string color;
        public int[] access = new int[0];
        public string uniform;
        public string shoes;
        public string hat;
        public SkillValue[] skills = new SkillValue[0];
        public OutfitItem[] outfit = new OutfitItem[0];   // BM /datum/outfit/job: what is worn at round start
        public string[] backpack = new string[0];         // backpack_contents

        public int Skill(string skill)
        {
            foreach (SkillValue s in skills) if (s.id == skill) return s.value;
            return 10;
        }
    }

    /// <summary>A BM species (Tools/import_characters.py from /datum/species and config ROUNDSTART_RACES).</summary>
    [Serializable]
    public class SpeciesDef
    {
        public string id, name, body, breath = "o2", blood = "", say = "says";
        public bool greyscale;
        public float speedmod, brutemod = 1f, burnmod = 1f, coldmod = 1f, heatmod = 1f, stunmod = 1f, siemens = 1f, punchLow = 1f, punchHigh = 10f;
        public string[] traits = new string[0];
    }
    [Serializable] public class HairDef { public string id; public string name; public string sprite; }

    [Serializable] class JobFile { public JobDef[] jobs = new JobDef[0]; }
    [Serializable] class CharacterFile { public SpeciesDef[] species = new SpeciesDef[0]; public HairDef[] hair = new HairDef[0]; }

    public class DepartmentInfo
    {
        public string Id;
        public string Name;
        public string RadioKey;
        public string Channel;
        public Color Color;

        public DepartmentInfo(string id, string name, string key, string channel, Color color)
        {
            Id = id; Name = name; RadioKey = key; Channel = channel; Color = color;
        }
    }

    /// <summary>Jobs, species, hair and departments.</summary>
    public class CrewCatalog
    {
        public readonly List<JobDef> Jobs = new List<JobDef>();
        public readonly List<SpeciesDef> Species = new List<SpeciesDef>();
        public readonly List<HairDef> Hair = new List<HairDef>();

        public static readonly DepartmentInfo[] Departments =
        {
            new DepartmentInfo("command", "Командование", ":c", "Командование", new Color(0.35f, 0.55f, 1f)),
            new DepartmentInfo("security", "Служба безопасности", ":s", "Безопасность", new Color(1f, 0.35f, 0.32f)),
            new DepartmentInfo("engineering", "Инженерный отдел", ":e", "Инженерия", new Color(1f, 0.70f, 0.25f)),
            new DepartmentInfo("science", "Научный отдел", ":n", "Наука", new Color(0.80f, 0.45f, 1f)),
            new DepartmentInfo("robotics", "Робототехника", ":n", "Наука", new Color(0.75f, 0.60f, 1f)),
            new DepartmentInfo("medical", "Медицинский отдел", ":m", "Медицина", new Color(0.45f, 0.80f, 1f)),
            new DepartmentInfo("supply", "Карго", ":u", "Снабжение", new Color(0.85f, 0.65f, 0.35f)),
            new DepartmentInfo("service", "Сервис", ":v", "Сервис", new Color(0.50f, 0.90f, 0.50f)),
            new DepartmentInfo("civilian", "Гражданские", ";", "Общий", new Color(0.80f, 0.80f, 0.80f)),
        };

        static CrewCatalog instance;
        public static CrewCatalog Instance
        {
            get
            {
                if (instance == null) instance = Load();
                return instance;
            }
        }

        /// <summary>The sprite set a species is drawn with (its own BM limbs, or human ones).</summary>
        public static string BodyOf(string species)
        {
            SpeciesDef s = Instance.Species.Find(x => x.id == species);
            return s != null && !string.IsNullOrEmpty(s.body) ? s.body : species;
        }

        static CrewCatalog Load()
        {
            CrewCatalog c = new CrewCatalog();
            TextAsset jobs = Resources.Load<TextAsset>("Data/jobs");
            TextAsset chars = Resources.Load<TextAsset>("Data/characters");
            if (jobs != null) c.Jobs.AddRange(JsonUtility.FromJson<JobFile>(jobs.text).jobs);
            if (chars != null)
            {
                CharacterFile cf = JsonUtility.FromJson<CharacterFile>(chars.text);
                c.Species.AddRange(cf.species);
                c.Hair.AddRange(cf.hair);
            }
            if (c.Jobs.Count == 0) Debug.LogError("STARFORGE: Resources/Data/jobs.json is missing or empty");
            return c;
        }

        public JobDef Job(string id)
        {
            foreach (JobDef j in Jobs) if (j.id == id) return j;
            return null;
        }

        public JobDef JobByTitle(string title)
        {
            foreach (JobDef j in Jobs) if (j.title == title) return j;
            return null;
        }

        public static DepartmentInfo Department(string id)
        {
            foreach (DepartmentInfo d in Departments) if (d.Id == id) return d;
            return Departments[Departments.Length - 1];
        }

        public HairDef HairById(string id)
        {
            foreach (HairDef h in Hair) if (h.id == id) return h;
            return Hair.Count > 0 ? Hair[0] : null;
        }
    }
}
