using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class SurgeryTool { public string key; public float pct; }

    /// <summary>A BM /datum/surgery_step: the tools it takes with their success percent, its time, healing numbers.</summary>
    [Serializable]
    public class SurgeryStepDef
    {
        public string id, name;
        public SurgeryTool[] tools = new SurgeryTool[0];
        public float time, brute, burn, bonus;
        public bool repeatable;
        public string[] chems = new string[0];
    }

    /// <summary>A BM /datum/surgery (Tools/import_surgery.py).</summary>
    [Serializable]
    public class SurgeryDef
    {
        public string id, name, desc, node, replaced;
        public string[] steps = new string[0], zones = new string[0];
        public bool bodypart = true, robotic, tech, lying = true, anesthetic, healing;
        public float bonus;

        public string Name { get { return Surgeries.RussianName(this); } }
        public string[] Steps { get { return steps; } }
    }

    [Serializable] class SurgeryFile { public SurgeryDef[] surgeries = new SurgeryDef[0]; public SurgeryStepDef[] steps = new SurgeryStepDef[0]; }

    public static class Surgeries
    {
        static SurgeryFile data;
        static readonly Dictionary<string, SurgeryStepDef> steps = new Dictionary<string, SurgeryStepDef>();
        static readonly Dictionary<string, SurgeryDef> byId = new Dictionary<string, SurgeryDef>();
        static List<SurgeryDef> ported;

        static SurgeryFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/surgery");
                data = t != null ? JsonUtility.FromJson<SurgeryFile>(t.text) : new SurgeryFile();
                foreach (SurgeryStepDef s in data.steps) steps[s.id] = s;
                foreach (SurgeryDef s in data.surgeries) byId[s.id] = s;
                return data;
            }
        }

        public static SurgeryDef[] All { get { return Data.surgeries; } }
        public static SurgeryDef Get(string id) { SurgeryDef s; return Data != null && byId.TryGetValue(id, out s) ? s : null; }
        public static SurgeryStepDef Step(string id) { SurgeryStepDef s; return Data != null && steps.TryGetValue(id, out s) ? s : null; }

        /// <summary>Steps whose success() STARFORGE carries out (the rest of BM's operations are not offered yet).</summary>
        static readonly string[] Plain = { "incise", "incise/nobleed", "clamp_bleeders", "retract_skin", "saw", "drill", "close", "incise_heart",
            "mechanic_open", "mechanic_close", "mechanic_wrench", "mechanic_unwrench", "open_hatch", "pry_off_plating", "prepare_electronics",
            "cut_wires", "add_plating", "reset_compound_fracture", "repair_innards", "seal_veins" };
        static readonly string[] Effects = { "fix_brain", "fix_robot_brain", "fix_eyes", "lobotomize", "lobectomy", "hepatectomy", "gastrectomy",
            "coronary_bypass", "filter_blood", "toxichealing", "revive", "reshape_face", "sever_limb", "detach_limb", "add_prosthetic",
            "replace_limb", "manipulate_organs", "repair_bone_hairline", "repair_bone_compound",
            "ventricular_electrotherapy", "handle_cavity", "embalming", "insert_pill", "extract_implant", "pacify", "sew_up_the_mouth", "unsew_up_the_mouth",
            "reshape_ligaments", "reinforce_ligaments", "ground_nerves", "splice_nerves", "muscled_veins", "thread_veins" };

        public static bool Implemented(string step)
        {
            return Array.IndexOf(Plain, step) >= 0 || Array.IndexOf(Effects, step) >= 0 || step.StartsWith("heal/") || step.StartsWith("robot_heal/");
        }

        /// <summary>The operations whose every step STARFORGE implements.</summary>
        public static List<SurgeryDef> Ported
        {
            get
            {
                if (ported != null) return ported;
                ported = new List<SurgeryDef>();
                foreach (SurgeryDef s in All) if (Array.TrueForAll(s.steps, Implemented)) ported.Add(s);
                return ported;
            }
        }

        static readonly Dictionary<string, string> RU = new Dictionary<string, string>
        {
            { "healing/brute/basic", "Обработка ран (ушибы)" }, { "healing/brute/upgraded", "Обработка ран (ушибы, улучшенная)" },
            { "healing/brute/upgraded/femto", "Обработка ран (ушибы, фемто)" }, { "healing/burn/basic", "Обработка ран (ожоги)" },
            { "healing/burn/upgraded", "Обработка ран (ожоги, улучшенная)" }, { "healing/burn/upgraded/femto", "Обработка ран (ожоги, фемто)" },
            { "healing/combo", "Обработка ран (комбинированная)" }, { "healing/combo/upgraded", "Обработка ран (комбинированная, улучшенная)" },
            { "healing/combo/upgraded/femto", "Обработка ран (комбинированная, фемто)" }, { "brain_surgery", "Операция на мозге" },
            { "eye_surgery", "Операция на глазах" }, { "amputation", "Ампутация" }, { "amputation/robotic", "Отсоединение протеза" },
            { "prosthetic_replacement", "Пришивание конечности" }, { "augmentation", "Аугментация" }, { "augmentation/synth", "Замена протеза" },
            { "organ_manipulation", "Операция на органах" }, { "organ_manipulation/soft", "Операция на органах (мягкие ткани)" },
            { "organ_manipulation/mechanic", "Замена узлов" }, { "organ_manipulation/mechanic/soft", "Замена узлов (мягкие части)" },
            { "repair_bone_hairline", "Сращивание трещины кости" }, { "repair_bone_compound", "Лечение открытого перелома" },
            { "cardioversion", "Экстренная кардиоверсия" }, { "cavity_implant", "Имплантация в полость" }, { "embalming", "Бальзамирование" },
            { "dental_implant", "Зубной имплант" }, { "implant_removal", "Извлечение импланта" }, { "implant_removal/mechanic", "Извлечение импланта (синтетик)" },
            { "advanced/pacify", "Пацификация" }, { "sew_up_the_mouth", "Зашивание рта" }, { "unsew_up_the_mouth", "Расшивание рта" },
            { "advanced/bioware/ligament_hook", "Крючки связок" }, { "advanced/bioware/ligament_reinforcement", "Укрепление связок" },
            { "advanced/bioware/nerve_grounding", "Заземление нервов" }, { "advanced/bioware/nerve_splicing", "Сращивание нервов" },
            { "advanced/bioware/muscled_veins", "Мышечная оболочка вен" }, { "advanced/bioware/vein_threading", "Прошивка вен" },
            { "repair_bone_hairline/biomech", "Ремонт трещины каркаса" }, { "repair_bone_compound/biomech", "Ремонт перелома каркаса" },
            { "repair_puncture", "Ушивание колотой раны" }, { "repair_puncture/biomech", "Заделка пробоины" },
            { "plastic_surgery", "Пластическая хирургия" }, { "lobectomy", "Лобэктомия (лёгкие)" }, { "hepatectomy", "Гепатэктомия (печень)" },
            { "gastrectomy", "Гастрэктомия (желудок)" }, { "coronary_bypass", "Коронарное шунтирование" }, { "blood_filter", "Фильтрация крови" },
            { "advanced/toxichealing", "Детоксикация тела" }, { "advanced/revival", "Хирургическое оживление" }, { "advanced/lobotomy", "Лоботомия" },
            { "robot_healing/basic", "Ремонт корпуса" }, { "robot_healing/upgraded", "Ремонт корпуса (улучшенный)" },
            { "robot_healing/upgraded/femto", "Ремонт корпуса (фемто)" }, { "robot_brain_surgery", "Ремонт позитронного мозга" },
        };

        public static string RussianName(SurgeryDef s) { string r; return RU.TryGetValue(s.id, out r) ? r : s.name; }

        static readonly Dictionary<string, string> StepRU = new Dictionary<string, string>
        {
            { "reshape_ligaments", "перестроить связки" }, { "reinforce_ligaments", "укрепить связки" }, { "ground_nerves", "заземлить нервы" },
            { "splice_nerves", "срастить нервы" }, { "muscled_veins", "нарастить мышцу на венах" }, { "thread_veins", "прошить вены" },
            { "incise", "надрез скальпелем" }, { "incise/nobleed", "надрез скальпелем" }, { "clamp_bleeders", "зажим сосудов" },
            { "retract_skin", "разведение кожи" }, { "saw", "распил кости" }, { "drill", "сверление" }, { "close", "прижигание" },
            { "incise_heart", "надрез сердца" }, { "fix_brain", "восстановление мозга" }, { "fix_eyes", "восстановление глаз" },
            { "lobotomize", "лоботомия" }, { "lobectomy", "удаление поражённой доли" }, { "hepatectomy", "удаление поражённой ткани печени" },
            { "gastrectomy", "удаление поражённой ткани желудка" }, { "coronary_bypass", "шунтирование" }, { "filter_blood", "фильтрация крови" },
            { "toxichealing", "очистка тканей" }, { "revive", "разряд в мозг" }, { "reshape_face", "изменение лица" },
            { "sever_limb", "отсечение конечности" }, { "detach_limb", "отсоединение протеза" }, { "add_prosthetic", "пришить конечность" },
            { "replace_limb", "поставить протез" }, { "manipulate_organs", "вставить или извлечь орган" },
            { "repair_bone_hairline", "срастить трещину" }, { "reset_compound_fracture", "вправить кость" }, { "repair_bone_compound", "закрепить кость" },
            { "repair_innards", "сшить ткани" }, { "seal_veins", "запаять сосуды" }, { "mechanic_open", "откручивание панели" },
            { "mechanic_close", "закручивание панели" }, { "mechanic_wrench", "затяжка болтов" }, { "mechanic_unwrench", "откручивание болтов" },
            { "open_hatch", "открытие люка" }, { "pry_off_plating", "снятие обшивки" }, { "prepare_electronics", "подготовка электроники" },
            { "cut_wires", "перерезание проводов" }, { "add_plating", "установка обшивки" }, { "fix_robot_brain", "перепрошивка мозга" },
        };

        public static string StepName(string id)
        {
            string r;
            if (StepRU.TryGetValue(id, out r)) return r;
            if (id.StartsWith("heal/") || id.StartsWith("robot_heal/")) return id.StartsWith("robot") ? "ремонт повреждений" : "обработка ран";
            SurgeryStepDef s = Step(id);
            return s != null ? s.name : id;
        }
    }

    /// <summary>
    /// Surgery after BM: an operation is its BM step list; each step takes one of its tools and succeeds with
    /// prob(tool percent × (0.5 + surface + patient + operation)) — operating table +0.5, stasis bed +0.4, roller bed +0.35,
    /// table +0.3, bed +0.1; a patient awake without painkillers −0.6 (stunned −0.2, restrained −0.4, drunk +0.2, asleep or
    /// on morphine 0); operations needing full anaesthesia −0.5 more on a conscious patient. A failed step does nothing unless
    /// the step says otherwise (tend wounds hurts). Advanced operations come with their techweb node; a better one hides the
    /// one it replaces (replaced_by). Synthetic bodies take the mechanic operations.
    /// </summary>
    public partial class StationSim
    {
        public static string StepName(string key) { return Surgeries.StepName(key); }

        static int ZoneLimb(string zone)
        {
            switch (zone)
            {
                case "eyes": case "mouth": return 0;
                case "groin": return 1;
                default: return Mathf.Max(0, Array.IndexOf(Zones, zone));
            }
        }

        public static bool RoboticBody(CrewMember c) { return HasTrait(c, "ROBOTIC_LIMBS"); }

        bool NodeOpen(SurgeryDef s) { return !s.tech || (!string.IsNullOrEmpty(s.node) && Researched.Contains(s.node)); }

        /// <summary>Our zone selector has no eyes, mouth or groin: the head stands for the eyes and mouth, the chest for the groin.</summary>
        public static string SurgeryZone(SurgeryDef s, string zone)
        {
            if (Array.IndexOf(s.zones, zone) >= 0) return zone;
            if (zone == "head") return Array.IndexOf(s.zones, "eyes") >= 0 ? "eyes" : Array.IndexOf(s.zones, "mouth") >= 0 ? "mouth" : zone;
            if (zone == "chest" && Array.IndexOf(s.zones, "groin") >= 0) return "groin";
            return zone;
        }

        /// <summary>BM can_start plus the wound the operation targets (a fracture to set, a bleeding puncture to sew).</summary>
        public bool SurgeryAvailable(CrewMember p, SurgeryDef s, string zone)
        {
            zone = SurgeryZone(s, zone);
            if (p.IsSilicon || Array.IndexOf(s.zones, zone) < 0 || s.robotic != RoboticBody(p) || !NodeOpen(s)) return false;
            SurgeryDef better = !string.IsNullOrEmpty(s.replaced) ? Surgeries.Get(s.replaced) : null;
            if (better != null && better.tech && NodeOpen(better) && Surgeries.Ported.Contains(better)) return false;
            int zi = ZoneLimb(zone);
            if (s.bodypart == p.LimbMissing[zi]) return false;
            switch (s.id)
            {
                case "embalming": if (!p.Dead || p.Husk) return false; break;                       // a corpse not yet embalmed
                case "dental_implant": if (p.DentalPill != null) return false; break;
                case "implant_removal": case "implant_removal/mechanic": if (p.Implants.Count == 0) return false; break;
                case "advanced/pacify": if (p.Pacifist) return false; break;
                case "sew_up_the_mouth": if (p.MouthSewn) return false; break;                      // !HAS_TRAIT_FROM(TRAIT_MUTE, ORGAN_TRAIT)
                case "unsew_up_the_mouth": if (!p.MouthSewn) return false; break;
                // bioware: one modification of each kind (BM bioware_surgery can_start)
                case "advanced/bioware/ligament_hook": case "advanced/bioware/ligament_reinforcement": if (p.BioLigaments != "") return false; break;
                case "advanced/bioware/nerve_grounding": case "advanced/bioware/nerve_splicing": if (p.BioNerves != "") return false; break;
                case "advanced/bioware/muscled_veins": case "advanced/bioware/vein_threading": if (p.BioCirculation != "") return false; break;
            }
            foreach (string st in s.steps)
            {
                if (st.StartsWith("repair_bone") && !FractureAt(p, zone)) return false;
                if (st == "repair_innards" && p.Bleed[zi] <= 0f) return false;
            }
            return true;
        }

        static bool FractureAt(CrewMember p, string zone)
        {
            switch (zone) { case "chest": return p.Fractured; case "r_arm": return p.BrokenArm[0]; case "l_arm": return p.BrokenArm[1]; }
            return false;
        }

        /// <summary>The operations on this zone, the ones the patient actually needs first.</summary>
        public List<SurgeryDef> SurgeriesFor(CrewMember p, string zone)
        {
            List<SurgeryDef> l = new List<SurgeryDef>();
            foreach (SurgeryDef s in Surgeries.Ported) if (SurgeryAvailable(p, s, zone)) l.Add(s);
            l.Sort((a, b) => (SurgeryNeeded(p, b, zone) ? 1 : 0) - (SurgeryNeeded(p, a, zone) ? 1 : 0));
            return l;
        }

        /// <summary>Whether the operation would do this patient good now (for bots and the menu order).</summary>
        public bool SurgeryNeeded(CrewMember p, SurgeryDef s, string zone)
        {
            zone = SurgeryZone(s, zone);
            string last = s.steps[s.steps.Length - 1] == "close" || s.steps[s.steps.Length - 1] == "mechanic_close" ? s.steps[s.steps.Length - 2] : s.steps[s.steps.Length - 1];
            SurgeryStepDef st = Surgeries.Step(last);
            if (last.StartsWith("heal/") || last.StartsWith("robot_heal/")) return (st.brute > 0f && p.Brute > 25f) || (st.burn > 0f && p.Burn > 25f);
            switch (last)
            {
                case "fix_brain": case "fix_robot_brain": return !p.OrganMissing[Brain] && p.Organ[Brain] > 20f;
                case "fix_eyes": return !p.OrganMissing[Eyes] && p.Organ[Eyes] > 20f;
                case "lobectomy": return !p.OrganMissing[Lungs] && p.Organ[Lungs] > 30f;
                case "hepatectomy": return !p.OrganMissing[Liver] && p.Organ[Liver] > 30f;
                case "gastrectomy": return !p.OrganMissing[Stomach] && p.Organ[Stomach] > 30f;
                case "coronary_bypass": return !p.OrganMissing[Heart] && p.Organ[Heart] > 30f;
                case "toxichealing": return p.Tox > 20f;
                case "revive": return p.Dead;
                case "reshape_face": return p.Disfigured;
                case "add_prosthetic": case "replace_limb": return p.LimbMissing[ZoneLimb(zone)];
                case "manipulate_organs":
                    if (zone == "head") return p.OrganMissing[Brain] || p.OrganMissing[Eyes];
                    return p.OrganMissing[Heart] || p.OrganMissing[Lungs] || p.OrganMissing[Liver] || p.OrganMissing[Stomach];
                case "repair_bone_hairline": case "repair_bone_compound": return FractureAt(p, zone);
                case "seal_veins": return p.Bleed[ZoneLimb(zone)] > 0f;
            }
            return false;
        }

        public string StartSurgery(CrewMember surgeon, CrewMember p, SurgeryDef s, string zone)
        {
            if (s.lying && !p.Lying) return p.FirstName + " должен лежать — уложите пациента на операционный стол.";
            if (!SurgeryAvailable(p, s, zone)) return "Эту операцию сейчас не провести.";
            zone = SurgeryZone(s, zone);
            p.Surgery = new Surgery { Def = s, Zone = zone, Surgeon = surgeon };
            Notice(surgeon.FirstName + " накрывает " + p.FirstName + " хирургической простынёй: " + s.Name.ToLower() + " (" + ZoneName(zone) + ").", surgeon);
            return "Операция начата. Шаг 1: " + StepName(s.steps[0]) + ".";
        }

        /// <summary>Seconds a step takes (BM time in deciseconds).</summary>
        public static float StepSeconds(CrewMember p)
        {
            if (p.Surgery == null) return 2f;
            SurgeryStepDef st = Surgeries.Step(p.Surgery.Def.steps[p.Surgery.Step]);
            return st != null ? Mathf.Max(0.5f, st.time / 10f) : 2f;
        }

        /// <summary>BM get_implement_type: tool behaviours first, then item paths in list order; an open hand or any item where allowed.</summary>
        public static float ToolPercent(SurgeryStepDef st, ItemEntity e)
        {
            if (st == null) return 0f;
            foreach (SurgeryTool t in st.tools)
            {
                if (t.key == "hand" && e == null) return t.pct;
                if (e != null && !t.key.StartsWith("/") && t.key != "hand" && t.key != "any" && e.Def.tool == t.key) return t.pct;
            }
            if (e == null) return 0f;
            foreach (SurgeryTool t in st.tools)
                if (t.key.StartsWith("/") && Kitchen.IsA(e.Def.type, t.key)) return t.pct;
            foreach (SurgeryTool t in st.tools) if (t.key == "any") return t.pct;
            return 0f;
        }

        /// <summary>BM surgery/get_propability_multiplier: where the patient lies and how much it hurts.</summary>
        public float SurgeryMultiplier(CrewMember p, SurgeryDef s)
        {
            float m = 0.5f;
            Int2 c = p.Cell;
            float surface = 0f;
            foreach (int k in Map.ObjectsAt(c.x, c.y))
            {
                string t = Map.File.objects[k].type ?? "";
                float v = t.StartsWith("/obj/structure/table/optable") ? 0.5f : t.StartsWith("/obj/machinery/stasis") ? 0.4f : t.StartsWith("/obj/structure/bed/roller") ? 0.35f
                        : t.StartsWith("/obj/structure/table") ? 0.3f : t.StartsWith("/obj/structure/bed") ? 0.1f : 0f;
                surface = Mathf.Max(surface, v);
            }
            if (surface == 0f && Map.IsTable(c.x, c.y)) surface = 0.3f;
            m += surface;
            bool conscious = !(p.Dead || p.Critical || Sedated(p));
            if (conscious && !RoboticBody(p))
            {
                float pain = p.Stun > 0f || p.Knockdown > 0f || p.StamCrit > 0f ? -0.2f : p.Cuffed ? -0.4f : -0.6f;
                if (Painkilled(p)) pain = 0f;
                else if (p.Alcohol > 20f) pain += 0.2f;
                m += pain;
            }
            if (s.anesthetic && conscious) m -= 0.5f;
            return m + s.bonus;
        }

        static bool Painkilled(CrewMember p) { return p.Chem != null && (p.Chem.Amount("/datum/reagent/medicine/morphine") >= 1f || p.Chem.Amount("/datum/reagent/consumable/vitfro") >= 1f); }
        static bool Sedated(CrewMember p) { return p.Chem != null && (p.Chem.Amount("/datum/reagent/toxin/chloralhydrate") >= 1f || p.Chem.Amount("/datum/reagent/medicine/morphine") >= 30f); }

        public float StepChance(CrewMember surgeon, CrewMember p, ItemEntity tool)
        {
            if (p.Surgery == null) return 0f;
            SurgeryStepDef st = Surgeries.Step(p.Surgery.Def.steps[p.Surgery.Step]);
            float c = ToolPercent(st, tool) * SurgeryMultiplier(p, p.Surgery.Def);
            if (surgeon == p) c = Mathf.Min(c, RoboticBody(p) ? 80f : 20f);   // operating on yourself
            return Mathf.Clamp(c, 0f, 100f);
        }

        /// <summary>One step with the tool in hand (BM initiate → success / failure). On the last step the operation ends.</summary>
        public string SurgeryStep(CrewMember surgeon, CrewMember p, ItemEntity tool)
        {
            Surgery s = p.Surgery;
            if (s == null) return null;
            if (s.Def.lying && !p.Lying) { p.Surgery = null; return "Пациент встал — операция прервана."; }
            string id = s.Def.steps[s.Step];
            SurgeryStepDef st = Surgeries.Step(id);
            float chance = StepChance(surgeon, p, tool);
            if (ToolPercent(st, tool) <= 0f) return "Нужен инструмент для шага «" + StepName(id) + "».";
            if (chance <= 0f) return "Условия слишком ужасны: пациент бьётся от боли. Нужен стол, обезболивание или наркоз.";
            surgeon.SetFacing(p.Position - surgeon.Position);
            surgeon.AttackAnim = 0.2f;
            surgeon.AttackDir = (p.Position - surgeon.Position).normalized;
            bool conscious = !(p.Dead || p.Critical || Sedated(p)) && !Painkilled(p) && !RoboticBody(p);
            if (conscious) { Pain(p, 8f); p.StaminaLoss = Mathf.Min(100f, p.StaminaLoss + 40f); if (Random01 < 0.4f) Emote(p, "дёргается от боли!"); }
            string result;
            if (id.StartsWith("heal/") || id.StartsWith("robot_heal/") || id == "toxichealing" || id == "filter_blood")
                result = RepeatStep(surgeon, p, st, chance, tool);   // BM: these steps run over and over while there is something to fix
            else if (Random01 * 100f >= chance)
            {
                Notice(surgeon.FirstName + " ошибается: " + StepName(id) + " — не выходит!", surgeon);
                return "Неудача (шанс " + Mathf.RoundToInt(chance) + "%). Попробуйте снова.";
            }
            else result = StepSuccess(surgeon, p, s, id, tool);
            if (result != null && result.StartsWith("!")) return result.Substring(1);   // the step could not be done with this
            Sfx(id == "saw" ? "crack" : id == "close" ? "hiss" : id.Contains("bone") ? "bonesetter" : id.StartsWith("mechanic") ? "screwdriver" : "tap", p.Position);
            Notice(surgeon.FirstName + ": " + StepName(id) + " (" + ZoneName(s.Zone) + " " + p.FirstName + ").", surgeon);
            s.Step++;
            if (s.Step < s.Def.steps.Length) return (result != null ? result + " " : "Готово. ") + "Следующий шаг: " + StepName(s.Def.steps[s.Step]) + ".";
            p.Surgery = null;
            p.ChangeOpinion(surgeon, 15f);
            return result ?? "Операция завершена.";
        }

        /// <summary>Tend wounds, robot repair, detox, blood filter: repeat while there is damage, each try at the step's chance.</summary>
        string RepeatStep(CrewMember surgeon, CrewMember p, SurgeryStepDef st, float chance, ItemEntity tool)
        {
            float b0 = p.Brute, f0 = p.Burn, t0 = p.Tox;
            for (int i = 0; i < 40; i++)
            {
                bool left = st.id == "toxichealing" ? p.Tox >= 1f || p.Oxy >= 1f
                          : st.id == "filter_blood" ? p.Chem != null && p.Chem.Total > 0.01f && i < 1
                          : (st.brute > 0f && p.Brute > 0.01f) || (st.burn > 0f && p.Burn > 0.01f);
                if (!left) break;
                if (Random01 * 100f >= chance)
                {
                    // heal/failure: the wounds get worse; toxichealing/failure: 25 brute
                    if (st.id == "toxichealing") p.Brute += 25f;
                    else if (st.brute > 0f || st.burn > 0f)
                    {
                        float bd = st.burn * 0.8f + (st.bonus > 0f ? Mathf.Round(p.Brute / (st.bonus * 2f) * 10f) / 10f : 0f);
                        float fd = st.brute * 0.8f + (st.bonus > 0f ? Mathf.Round(p.Burn / (st.bonus * 2f) * 10f) / 10f : 0f);
                        p.Brute += bd; p.Burn += fd;
                    }
                    Notice(surgeon.FirstName + " ошибается — ткани повреждены.", surgeon);
                    break;
                }
                if (st.id == "toxichealing") { p.Tox = Mathf.Max(0f, p.Tox - 15f); p.Oxy = Mathf.Max(0f, p.Oxy - 20f); p.StaminaLoss = Mathf.Max(0f, p.StaminaLoss - 30f); continue; }
                if (st.id == "filter_blood") { foreach (ReagentAmount a in p.Chem.List.ToArray()) p.Chem.Remove(a.id, 10f); continue; }
                // heal/success: healing + damage / missinghpbonus (a fifth of the bonus for the dead)
                float div = p.Dead ? st.bonus * 5f : st.bonus;
                float hb = st.brute > 0f ? st.brute + (st.bonus > 0f ? Mathf.Round(p.Brute / div * 10f) / 10f : 0f) : 0f;
                float hf = st.burn > 0f ? st.burn + (st.bonus > 0f ? Mathf.Round(p.Burn / div * 10f) / 10f : 0f) : 0f;
                p.Brute = Mathf.Max(0f, p.Brute - hb);
                p.Burn = Mathf.Max(0f, p.Burn - hf);
            }
            if (st.id == "toxichealing") return "Токсины выведены: −" + Mathf.RoundToInt(t0 - p.Tox) + ".";
            if (st.id == "filter_blood") return "Кровь отфильтрована.";
            return "Раны обработаны: ушибы −" + Mathf.RoundToInt(Mathf.Max(0f, b0 - p.Brute)) + ", ожоги −" + Mathf.RoundToInt(Mathf.Max(0f, f0 - p.Burn)) + ".";
        }

        /// <summary>The steps' BM success(); "!…" means the step could not be done with what is in hand.</summary>
        string StepSuccess(CrewMember surgeon, CrewMember p, Surgery s, string id, ItemEntity tool)
        {
            int zi = ZoneLimb(s.Zone);
            switch (id)
            {
                case "incise": Wound(p, Zones[zi], 0.3f); Splatter(p, Vector2.down, 1); return null;
                case "incise_heart": Wound(p, Zones[zi], 0.3f); p.Brute += 10f; return null;
                case "clamp_bleeders": case "repair_innards": p.Bleed[zi] *= 0.3f; return null;
                case "close": case "seal_veins": p.Bleed[zi] = 0f; return null;
                case "saw": p.Brute += 50f; p.Limb[zi] += 50f; Splatter(p, Vector2.down, 1); return null;   // apply_damage(50, BRUTE)
                case "fix_brain": case "fix_robot_brain": p.Organ[Brain] = Mathf.Max(0f, p.Organ[Brain] - 60f); return "Повреждения мозга устранены.";
                case "fix_eyes": p.Organ[Eyes] = 0f; return "Зрение восстановлено (поначалу будет мутным).";
                case "lobotomize": p.Organ[Brain] = Mathf.Min(99f, p.Organ[Brain] + 50f); return "Часть мозга удалена.";
                case "lobectomy": p.Organ[Lungs] = 0f; return "Поражённая доля лёгкого удалена.";
                case "hepatectomy": p.Organ[Liver] = 0f; return "Поражённая ткань печени удалена.";
                case "gastrectomy": p.Organ[Stomach] = 0f; return "Поражённая ткань желудка удалена.";
                case "coronary_bypass": p.Organ[Heart] = 0f; return "Шунт поставлен.";
                case "revive":
                    p.Oxy = Mathf.Max(0f, p.Oxy - 50f);
                    if (!p.Dead) return "Пациент жив.";
                    if (p.OrganMissing[Brain] || p.Organ[Brain] >= 100f || HeartStopped(p) || p.Damage >= 180f || p.BloodVolume < BloodBad)
                        return "…тело дёргается и снова замирает.";
                    p.Dead = false; p.DeathTime = -1f; p.Knockdown = 6f;
                    p.Organ[Brain] = Mathf.Min(99f, p.Organ[Brain] + 50f);   // MAD SCIENCE
                    Emote(p, "судорожно вдыхает!");
                    return p.FirstName + " приходит в себя!";
                case "reshape_face":
                    if (p.Disfigured) { p.Disfigured = false; p.Limb[0] = Mathf.Min(p.Limb[0], 20f); return p.FirstName + " снова можно узнать."; }
                    if (p.Profile != null) { string old = p.Name; p.Profile.name = CharacterProfile.RandomName(rng, p.Profile.species, p.Profile.female); return old + " теперь выглядит как " + p.Name + "."; }
                    return null;
                case "sever_limb": case "detach_limb":
                    if (zi == 1) return "!Торс не отрезать.";
                    Dismember(p, zi, Vector2.down, surgeon);
                    return "Конечность отделена: " + LimbNames[zi] + ".";
                case "add_prosthetic": case "replace_limb":
                    if (tool == null || LimbIndexOf(tool.Def) != zi) return "!Нужна конечность для этого места (" + LimbNames[zi] + ") в руке.";
                    if (!p.LimbMissing[zi]) { Dismember(p, zi, Vector2.down, surgeon); p.Brute -= 10f; }
                    p.LimbMissing[zi] = false; p.Limb[zi] = id == "replace_limb" ? 0f : 20f;
                    if (zi == 0) { p.OrganMissing[Brain] = false; p.OrganMissing[Eyes] = false; }
                    Destroy(tool);
                    return "Конечность на месте.";
                case "manipulate_organs":
                    if (tool != null && tool.Def.kind == "organ" && OrganIndexOf(tool.Def) >= 0)
                    {
                        int o = OrganIndexOf(tool.Def);
                        if ((s.Zone == "head") != (o == Brain || o == Eyes || o == Ears)) return "!Этот орган не отсюда.";
                        if (!p.OrganMissing[o]) return "!Место " + OrganNames[o] + " занято.";
                        p.OrganMissing[o] = false; p.Organ[o] = Mathf.Clamp(tool.Charge, 0f, 60f);
                        Destroy(tool);
                        return "Орган на месте: " + OrganNames[o] + ".";
                    }
                    int worst = -1;
                    int[] pool = s.Zone == "head" ? new[] { Brain, Eyes, Ears } : new[] { Heart, Lungs, Liver, Stomach, Appendix };
                    if (s.Zone != "head" && p.Appendicitis > 0 && !p.OrganMissing[Appendix]) pool = new[] { Appendix };   // the inflamed appendix comes out first (appendectomy)
                    foreach (int o in pool) if (!p.OrganMissing[o] && (worst < 0 || p.Organ[o] > p.Organ[worst])) worst = o;
                    if (worst < 0) return "Извлекать нечего.";
                    RemoveOrgan(p, worst, p.Position + new Vector2(0.4f, -0.2f));
                    return "Извлечено: " + OrganNames[worst] + ".";
                case "repair_bone_hairline": case "repair_bone_compound":
                    if (s.Zone == "chest") p.Fractured = false; else if (s.Zone == "r_arm") p.BrokenArm[0] = false; else if (s.Zone == "l_arm") p.BrokenArm[1] = false;
                    if (tool != null && tool.Def.stack > 0 && tool.Amount > 1) tool.Amount--; else if (tool != null && tool.Def.stack > 0) Destroy(tool);
                    return "Кость срослась.";
                case "ventricular_electrotherapy":
                    // emergency_cardioversion_recovery.dm: heart −15, brain −5; a stopped body is jolted (ghetto_defib)
                    if (!p.OrganMissing[Heart]) p.Organ[Heart] = Mathf.Max(0f, p.Organ[Heart] - 15f);
                    if (!p.OrganMissing[Brain]) p.Organ[Brain] = Mathf.Max(0f, p.Organ[Brain] - 5f);
                    if (!p.Dead) return "Сердце простимулировано.";
                    Sfx("bodyfall", p.Position);
                    if (p.Husk) return "Разряд проходит через сердце, но ничего не происходит: жизнь окончательно покинула тело.";
                    if (p.DeathTime >= 0f && Elapsed - p.DeathTime > 300f) return "Разряд проходит через сердце, но тело уже разложилось.";
                    if (p.Brute >= 180f || p.Burn >= 180f) return "Сердце сокращается, но тело слишком изранено.";
                    if (p.OrganMissing[Brain] || p.Organ[Brain] >= 100f) return "Сердце запускается, но без мозга сокращения быстро стихают.";
                    p.Dead = false; p.DeathTime = -1f; p.Knockdown = 6f;
                    Emote(p, "судорожно вдыхает!");
                    return p.FirstName + " приходит в себя!";
                case "handle_cavity":
                    // cavity_implant.dm: something no bigger than normal goes in, or what is there comes out
                    if (p.CavityItem != null)
                    {
                        ItemEntity got = p.CavityItem;
                        p.CavityItem = null;
                        got.Container = null; got.Pos = surgeon.Position;
                        if (!Give(surgeon, got)) { got.Pos = p.Position; AddToCell(got); }
                        return "Вы достаёте " + ItemName(got) + " из груди " + p.FirstName + ".";
                    }
                    if (tool == null) return "!Внутри ничего нет.";
                    if (tool.Def.wclass > 3 || tool.Def.kind == "organ") return "!" + ItemName(tool) + " не помещается в грудную полость.";
                    Unhold(surgeon, tool);
                    tool.Pos = p.Position;
                    p.CavityItem = tool;
                    return "Вы прячете " + ItemName(tool) + " в грудную полость " + p.FirstName + ".";
                case "extract_implant":
                    // implant_removal.dm: the first implant comes out; into an empty implant case in hand or on the
                    // patient's tile, otherwise it is lost
                    if (p.Implants.Count == 0) return "!Имплантов не найдено.";
                    {
                        ImplantState imp = p.Implants[0];
                        p.Implants.RemoveAt(0);
                        ItemEntity box = null;
                        foreach (ItemEntity h in surgeon.Hands) if (h != null && IsImplantCase(h.Def) && ImplantIn(h) == "") { box = h; break; }
                        if (box == null) { List<ItemEntity> here = ItemsAt(p.Cell); if (here != null) box = here.Find(x => IsImplantCase(x.Def) && ImplantIn(x) == ""); }
                        string got = "Вы извлекаете " + ImplantName(imp.Type) + " из " + p.FirstName + ".";
                        if (box == null) return got;
                        SetImplantIn(box, imp.Type);
                        return got + " Он помещён в " + ItemName(box) + ".";
                    }
                case "pacify":
                    p.Pacifist = true;   // gain_trauma(/datum/brain_trauma/severe/pacifism, TRAUMA_RESILIENCE_LOBOTOMY)
                    return p.FirstName + " больше не способен(на) причинить вред.";
                case "sew_up_the_mouth":
                    p.MouthSewn = true;   // ADD_TRAIT(TRAIT_MUTE, ORGAN_TRAIT)
                    return "Рот " + p.FirstName + " зашит.";
                case "unsew_up_the_mouth":
                    p.MouthSewn = false;
                    return "Швы с рта " + p.FirstName + " сняты.";
                case "reshape_ligaments": p.BioLigaments = "hooked"; return "Связки " + p.FirstName + " перестроены в крючки: конечности легко отрываются, но и встают на место руками.";
                case "reinforce_ligaments": p.BioLigaments = "reinforced"; return "Связки " + p.FirstName + " укреплены: конечности не оторвать.";
                case "ground_nerves": p.BioNerves = "grounded"; return "Нервы " + p.FirstName + " заземлены: удары током больше не страшны.";
                case "splice_nerves": p.BioNerves = "spliced"; return "Нервы " + p.FirstName + " сращены: оглушение проходит вдвое быстрее.";
                case "muscled_veins": p.BioCirculation = "muscled"; return "Вены " + p.FirstName + " обросли мышцей: кровь течёт и без сердца.";
                case "thread_veins": p.BioCirculation = "threaded"; return "Вены " + p.FirstName + " прошиты: кровотечения вчетверо слабее.";
                case "embalming":
                    p.Husk = true;   // ADD_TRAIT(target, TRAIT_HUSK): no smell, and no coming back by defib
                    return "Тело забальзамировано.";
                case "insert_pill":
                    if (tool == null || !IsPill(tool)) return "!Нужна таблетка.";
                    if (p.DentalPill != null) return "!Зуб уже занят.";
                    Unhold(surgeon, tool);
                    p.DentalPill = tool;
                    return "Таблетка вставлена в зуб " + p.FirstName + ".";
            }
            return null;   // the plain steps: cut, clamp, retract, drill, the mechanic panel work
        }

        /// <summary>Bioware ligament hook (TRAIT_LIMBATTACHMENT): a severed limb pushed back onto its stump takes, no surgery.</summary>
        public string AttachLimbByHand(CrewMember user, CrewMember p, ItemEntity limb)
        {
            if (p.BioLigaments != "hooked" || limb == null) return null;
            int zi = LimbIndexOf(limb.Def);
            if (zi < 0 || zi == 1) return "Это сюда не встанет.";
            if (!p.LimbMissing[zi]) return "У " + p.FirstName + " уже есть " + LimbNames[zi] + ".";
            p.LimbMissing[zi] = false;
            p.Limb[zi] = 20f;
            if (zi == 0) { p.OrganMissing[Brain] = false; p.OrganMissing[Eyes] = false; }
            Destroy(limb);
            Sfx("crack", p.Position);
            Pain(p, 20f);
            return "Конечность защёлкивается на крючках связок " + p.FirstName + ".";
        }

        /// <summary>A step's success() run directly (the editor tests).</summary>
        public string SurgeryStepForTest(CrewMember surgeon, CrewMember p, Surgery s, string id, ItemEntity tool) { return StepSuccess(surgeon, p, s, id, tool); }

        /// <summary>activate_pill: bite down on the dental pill — it is swallowed (INGEST).</summary>
        public string BiteDentalPill(CrewMember c)
        {
            if (c.DentalPill == null) return null;
            ItemEntity pill = c.DentalPill;
            c.DentalPill = null;
            if (pill.Chem != null && pill.Chem.Total > 0f) pill.Chem.TransferTo(Blood(c), pill.Chem.Total);
            Destroy(pill);
            return "Вы раскусываете таблетку в зубе.";
        }

        // ------------------------------------------------------------ bots

        /// <summary>Bot doctors in the medbay run through every operation the patient needs (they have the medbay's tools at hand).</summary>
        public int BotSurgery(CrewMember doc, CrewMember p)
        {
            int done = 0;
            for (int z = 0; z < 6; z++)
            {
                if (!p.LimbMissing[z] || z == 1) continue;
                ItemEntity limb = null;
                float bd = 4f;
                foreach (ItemEntity e in Items)
                    if (e.Holder == null && e.Container == null && LimbIndexOf(e.Def) == z && (e.Pos - p.Position).magnitude < bd) { bd = (e.Pos - p.Position).magnitude; limb = e; }
                if (limb == null) continue;
                p.Surgery = new Surgery { Def = Surgeries.Get("prosthetic_replacement"), Zone = Zones[z], Surgeon = doc };
                if (StepSuccess(doc, p, p.Surgery, "add_prosthetic", limb) != null) done++;
            }
            foreach (SurgeryDef s in Surgeries.Ported)
            {
                if (s.id == "advanced/revival" || s.id.StartsWith("advanced/lobotomy") || s.id == "plastic_surgery" && !p.Disfigured) continue;
                foreach (string zone in s.zones)
                {
                    if (!SurgeryAvailable(p, s, zone) || !SurgeryNeeded(p, s, zone)) continue;
                    if (Array.IndexOf(s.steps, "add_prosthetic") >= 0 || Array.IndexOf(s.steps, "manipulate_organs") >= 0 || Array.IndexOf(s.steps, "replace_limb") >= 0 || Array.IndexOf(s.steps, "sever_limb") >= 0 || Array.IndexOf(s.steps, "detach_limb") >= 0) continue;
                    p.Surgery = new Surgery { Def = s, Zone = zone, Surgeon = doc };
                    foreach (string st in s.steps)
                    {
                        if (st == "saw") continue;   // the bots skip the saw's 50 brute: they heal in the same visit anyway
                        SurgeryStepDef sd = Surgeries.Step(st);
                        if (st.StartsWith("heal/") || st.StartsWith("robot_heal/") || st == "toxichealing" || st == "filter_blood") RepeatStep(doc, p, sd, 100f, null);
                        else StepSuccess(doc, p, p.Surgery, st, null);
                    }
                    done++;
                }
            }
            for (int z = 0; z < 6; z++) p.Bleed[z] = 0f;
            p.Surgery = null;
            if (done > 0)
            {
                Sfx("hiss", p.Position);
                Notice(doc.FirstName + " оперирует " + p.FirstName + " (" + done + " " + (done == 1 ? "операция" : "операций") + ").", doc);
            }
            return done;
        }
    }
}
