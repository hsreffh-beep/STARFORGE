using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class DiseaseEffect { public int stage; public float prob, value; public string kind, text; }
    [Serializable] public class DiseaseDef
    {
        public string type, name, desc, agent, cureText, severity;
        public int maxStages;
        public float stageProb = 4f, cureChance = 8f, infectivity = 65f, permeability = 1f;
        public string[] cures = new string[0];
        public bool curable = true, airborne, contagious = true;
        public DiseaseEffect[] effects = new DiseaseEffect[0];
    }
    [Serializable] public class DiseaseFile { public DiseaseDef[] diseases = new DiseaseDef[0]; }

    public class DiseaseState { public DiseaseDef Def; public int Stage = 1; }

    /// <summary>
    /// Diseases of BM (code/datums/diseases, Tools/import_diseases.py → Data/diseases.json). Every life tick (2 s), for
    /// each disease (handle_diseases): with infectivity % it spreads (airborne ones: to people within 2 tiles in view
    /// who breathe the room's air, prob(50 × permeability − 1); spaceacillin in the blood stops it), then stage_act:
    /// without the cure the stage rises at stage_prob %, with all the cures in the blood it falls at cure_chance % and is
    /// cured at cure_chance % (resistance after); then the stage's own effects from the BM code roll — coughs, sneezes,
    /// messages, toxin / brute / burn / oxygen damage, stuns, dizziness, vomiting, organ damage, a cure while lying down.
    /// An outbreak (BM disease_outbreak) picks one of the contagious ones once a shift. Their dice are their own.
    /// </summary>
    public partial class StationSim
    {
        static DiseaseFile diseaseData;
        float diseaseTimer, outbreakAt = -1f;

        public static DiseaseFile DiseaseData
        {
            get
            {
                if (diseaseData == null) { TextAsset t = Resources.Load<TextAsset>("Data/diseases"); diseaseData = t != null ? JsonUtility.FromJson<DiseaseFile>(t.text) : new DiseaseFile(); }
                return diseaseData;
            }
        }

        public static DiseaseDef DiseaseByType(string type)
        {
            foreach (DiseaseDef d in DiseaseData.diseases) if (d.type == type) return d;
            return null;
        }

        static readonly Dictionary<string, string> EmoteRu = new Dictionary<string, string>
        {
            { "cough", "кашляет." }, { "sneeze", "чихает." }, { "groan", "стонет." }, { "moan", "стонет." }, { "gasp", "задыхается." },
            { "drool", "пускает слюну." }, { "twitch", "дёргается." }, { "shiver", "дрожит." }, { "scream", "кричит!" }, { "faint", "падает в обморок." },
            { "collapse", "падает." }, { "yawn", "зевает." }, { "stare", "смотрит в пустоту." }, { "choke", "давится." }, { "blink", "моргает." },
            { "giggle", "хихикает." }, { "laugh", "смеётся." }, { "flip", "кувыркается." }, { "dance", "танцует." }, { "burp", "рыгает." }, { "frown", "хмурится." },
        };

        public bool HasDisease(CrewMember c, string type) { return c.Diseases.Exists(d => d.Def.type == type); }

        /// <summary>CanContractDisease + infect: no copy for the dead, the resistant or the one already ill with it.</summary>
        public bool Infect(CrewMember c, DiseaseDef d)
        {
            if (c == null || d == null || c.Dead || c.IsSilicon || HasDisease(c, d.type) || c.DiseaseResist.Contains(d.type)) return false;
            c.Diseases.Add(new DiseaseState { Def = d });
            return true;
        }

        static bool HasAllCures(CrewMember c, DiseaseDef d)
        {
            if (!d.curable || d.cures.Length == 0 || c.Chem == null) return false;
            foreach (string r in d.cures) if (c.Chem.Amount(r) <= 0f) return false;
            return true;
        }

        public void CureDisease(CrewMember c, DiseaseState s)
        {
            c.Diseases.Remove(s);
            if (!c.DiseaseResist.Contains(s.Def.type)) c.DiseaseResist.Add(s.Def.type);
        }

        void TickDiseases(float dt)
        {
            if (outbreakAt < 0f) outbreakAt = 1200f + (float)EventRng.NextDouble() * 2400f;
            if (outbreakAt > 0f && Elapsed >= outbreakAt)
            {
                outbreakAt = 0f;   // once a shift
                List<DiseaseDef> pool = new List<DiseaseDef>();
                foreach (DiseaseDef d in DiseaseData.diseases) if (d.contagious && d.curable && d.severity != "biohazard" && d.severity != "dangerous") pool.Add(d);
                List<CrewMember> people = Crew.FindAll(c => !c.Dead && !c.IsSilicon && !c.IsPlayer);
                if (pool.Count > 0 && people.Count > 0) Infect(people[EventRng.Next(people.Count)], pool[EventRng.Next(pool.Count)]);
            }
            diseaseTimer -= dt;
            if (diseaseTimer > 0f) return;
            diseaseTimer += 2f;
            foreach (CrewMember c in Crew.ToArray())
            {
                if (c.Diseases.Count == 0 || c.IsSilicon) continue;
                foreach (DiseaseState s in c.Diseases.ToArray())
                {
                    if (!c.Diseases.Contains(s)) continue;
                    if (EventRng.NextDouble() * 100.0 < s.Def.infectivity) SpreadDisease(c, s.Def);
                    if (c.Dead) continue;
                    DiseaseStage(c, s);
                }
            }
        }

        /// <summary>spread(): airborne, two tiles, through open air only.</summary>
        void SpreadDisease(CrewMember c, DiseaseDef d)
        {
            if (!d.airborne || !d.contagious) return;
            if (c.Chem != null && c.Chem.Amount("/datum/reagent/medicine/spaceacillin") > 0f) return;
            foreach (CrewMember o in Crew)
            {
                if (o == c || o.Dead || o.IsSilicon || BreathesInternals(o)) continue;
                if ((o.Position - c.Position).magnitude > 2.5f || !CanSee(c.Position, o.Position, 3f)) continue;
                if (EventRng.NextDouble() * 100.0 < 50.0 * d.permeability - 1.0) Infect(o, d);
            }
        }

        /// <summary>stage_act(): progress or recovery, then the stage's symptoms.</summary>
        void DiseaseStage(CrewMember c, DiseaseState s)
        {
            DiseaseDef d = s.Def;
            bool cure = HasAllCures(c, d);
            s.Stage = Mathf.Min(s.Stage, d.maxStages);
            if (!cure) { if (EventRng.NextDouble() * 100.0 < d.stageProb) s.Stage = Mathf.Min(s.Stage + 1, d.maxStages); }
            else if (EventRng.NextDouble() * 100.0 < d.cureChance) s.Stage = Mathf.Max(s.Stage - 1, 1);
            if (cure && EventRng.NextDouble() * 100.0 < d.cureChance) { CureDisease(c, s); if (c.IsPlayer) Notice("Вам становится лучше."); return; }
            for (int i = 0; i < d.effects.Length; i++)
            {
                DiseaseEffect e = d.effects[i];
                if (e.stage != s.Stage) continue;
                // a message and the cure under one guard roll once together
                DiseaseEffect next = i + 1 < d.effects.Length ? d.effects[i + 1] : null;
                bool paired = e.kind == "message" && next != null && next.stage == e.stage && Mathf.Approximately(next.prob, e.prob) && (next.kind == "cure" || next.kind == "cure_lying");
                if (EventRng.NextDouble() * 100.0 >= e.prob) { if (paired) i++; continue; }
                if (paired)
                {
                    i++;
                    if (next.kind == "cure_lying" && !c.Lying) continue;
                    CureDisease(c, s);
                    if (c.IsPlayer) Notice("Вам становится лучше.");
                    return;
                }
                if (DiseaseEffectOn(c, s, e)) return;
            }
        }

        /// <summary>One symptom; true when it ended the disease.</summary>
        bool DiseaseEffectOn(CrewMember c, DiseaseState s, DiseaseEffect e)
        {
            switch (e.kind)
            {
                case "emote": { string ru; if (EmoteRu.TryGetValue(e.text ?? "", out ru)) Emote(c, ru); break; }
                case "message": if (c.IsPlayer && !string.IsNullOrEmpty(e.text)) Notice(e.text); break;
                case "tox": c.Tox = Mathf.Max(0f, c.Tox + e.value); break;
                case "brute": c.Brute = Mathf.Max(0f, c.Brute + e.value); break;
                case "burn": c.Burn = Mathf.Max(0f, c.Burn + e.value); break;
                case "oxy": c.Oxy = Mathf.Max(0f, c.Oxy + e.value); break;
                case "stamina": c.StaminaLoss = Mathf.Clamp(c.StaminaLoss + e.value, 0f, 200f); break;
                case "stun": c.Stun = Mathf.Max(c.Stun, e.value / 10f); break;
                case "knockdown": c.Knockdown = Mathf.Max(c.Knockdown, e.value / 10f); break;
                case "dizzy": case "jitter": c.Confused = Mathf.Max(c.Confused, e.value / 10f); break;
                case "vomit": Emote(c, "сгибается, и его рвёт."); c.Hunger = Mathf.Min(100f, c.Hunger + 10f); break;
                case "cure": CureDisease(c, s); return true;
                case "cure_lying": if (c.Lying) { CureDisease(c, s); return true; } break;
                default:
                    if (e.kind != null && e.kind.StartsWith("organ:"))
                    {
                        int o = OrganSlotIndex(e.kind.Substring(6));
                        if (o >= 0 && !c.OrganMissing[o]) c.Organ[o] = Mathf.Clamp(c.Organ[o] + e.value, 0f, 100f);
                    }
                    break;
            }
            return false;
        }

        static int OrganSlotIndex(string slot)
        {
            switch (slot)
            {
                case "brain": return Brain;
                case "heart": return Heart;
                case "lungs": return Lungs;
                case "liver": return Liver;
                case "stomach": return Stomach;
                case "eyes": return Eyes;
                case "ears": return Ears;
                case "appendix": return Appendix;
                default: return -1;
            }
        }

        public string DescribeDiseases(CrewMember c)
        {
            if (c.Diseases.Count == 0) return "";
            List<string> l = new List<string>();
            foreach (DiseaseState s in c.Diseases)
                l.Add(s.Def.name + " (стадия " + s.Stage + "/" + s.Def.maxStages + (string.IsNullOrEmpty(s.Def.cureText) ? "" : ", лечение: " + s.Def.cureText) + ")");
            return "Обнаружены болезни: " + string.Join("; ", l.ToArray()) + ".";
        }
    }
}
