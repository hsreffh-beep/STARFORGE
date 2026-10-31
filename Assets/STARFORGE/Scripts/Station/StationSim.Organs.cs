using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A surgery in progress on one patient (BM surgery datum: a list of steps, each needing its tool).</summary>
    public class Surgery
    {
        public SurgeryDef Def;
        public string Zone;
        public int Step;
        public CrewMember Surgeon;
    }

    public class SurgeryDef
    {
        public string Id, Name;
        public string[] Zones;
        public string[] Steps;   // tool keys: scalpel hemostat retractor saw cautery boneset bonegel organ limb
        public string Hint;
    }

    /// <summary>
    /// Organs, limbs and surgery after BlueMoon: brain, heart, lungs, liver, stomach and eyes each take damage and fail
    /// in their own way; limbs take the hits aimed at them, can be cut off by sharp weapons and sewn back on; a smashed
    /// face makes a person unrecognisable; alcohol goes through the liver and may come back up. Surgery is a chain of
    /// tool steps on a lying patient, best on an operating table.
    /// </summary>
    public partial class StationSim
    {
        public const int Brain = 0, Heart = 1, Lungs = 2, Liver = 3, Stomach = 4, Eyes = 5;
        public static readonly string[] OrganNames = { "мозг", "сердце", "лёгкие", "печень", "желудок", "глаза" };
        public static readonly string[] OrganTypes = { "/obj/item/organ/brain", "/obj/item/organ/heart", "/obj/item/organ/lungs", "/obj/item/organ/liver", "/obj/item/organ/stomach", "/obj/item/organ/eyes" };
        public static readonly string[] LimbNames = { "голова", "торс", "левая рука", "правая рука", "левая нога", "правая нога" };

        public static readonly SurgeryDef[] Surgeries =
        {
            new SurgeryDef { Id = "tend", Name = "Обработка ран", Zones = new[] { "head", "chest", "l_arm", "r_arm", "l_leg", "r_leg" },
                             Steps = new[] { "scalpel", "hemostat", "retractor", "hemostat", "cautery" }, Hint = "снимает тяжёлые побои с части тела" },
            new SurgeryDef { Id = "bones", Name = "Сращивание костей", Zones = new[] { "chest", "l_arm", "r_arm" },
                             Steps = new[] { "scalpel", "retractor", "boneset", "bonegel", "cautery" }, Hint = "переломы рёбер и рук" },
            new SurgeryDef { Id = "organs", Name = "Восстановление органов", Zones = new[] { "chest", "head" },
                             Steps = new[] { "scalpel", "hemostat", "retractor", "saw", "hemostat", "cautery" }, Hint = "лечит повреждённые органы в груди или глаза" },
            new SurgeryDef { Id = "implant", Name = "Пересадка органа", Zones = new[] { "chest", "head" },
                             Steps = new[] { "scalpel", "hemostat", "retractor", "saw", "organ", "cautery" }, Hint = "вставить недостающий орган (держите его в руке)" },
            new SurgeryDef { Id = "extract", Name = "Извлечение органа", Zones = new[] { "chest", "head" },
                             Steps = new[] { "scalpel", "hemostat", "retractor", "saw", "hemostat", "cautery" }, Hint = "вынимает самый повреждённый орган" },
            new SurgeryDef { Id = "brain", Name = "Операция на мозге", Zones = new[] { "head" },
                             Steps = new[] { "scalpel", "retractor", "saw", "hemostat", "cautery" }, Hint = "устраняет повреждения мозга" },
            new SurgeryDef { Id = "face", Name = "Пластика лица", Zones = new[] { "head" },
                             Steps = new[] { "scalpel", "retractor", "hemostat", "cautery" }, Hint = "возвращает изуродованному лицу узнаваемость" },
            new SurgeryDef { Id = "attach", Name = "Пришивание конечности", Zones = new[] { "head", "l_arm", "r_arm", "l_leg", "r_leg" },
                             Steps = new[] { "limb", "hemostat", "cautery" }, Hint = "держите в руке оторванную конечность или протез" },
        };

        public static readonly string[] StepNames = { "scalpel", "надрез скальпелем", "hemostat", "зажим", "retractor", "расширитель", "saw", "распил кости",
                                                      "cautery", "прижигание", "boneset", "костоправ", "bonegel", "костный гель", "organ", "орган", "limb", "конечность" };

        public static string StepName(string key)
        {
            for (int i = 0; i + 1 < StepNames.Length; i += 2) if (StepNames[i] == key) return StepNames[i + 1];
            return key;
        }

        // ------------------------------------------------------------ names

        /// <summary>The name others see: a smashed face (or a full mask) hides it, the ID card can still tell it.</summary>
        public string VisibleName(CrewMember c)
        {
            if (c == null) return "";
            if (!c.Disfigured || c == Player) return c.Name;
            ItemEntity id = c.IdCard;
            return id != null && !string.IsNullOrEmpty(id.Registered) ? id.Registered + " (?)" : "Неизвестный";
        }

        /// <summary>Drunk or brain-damaged speech: stretched vowels, stutter, lost words.</summary>
        public string SlurSpeech(CrewMember c, string text)
        {
            if (c.IsSilicon) return text;
            float drunk = Mathf.Clamp01((c.Alcohol - 30f) / 70f), brain = Mathf.Clamp01((c.Organ[Brain] - 40f) / 60f);
            if (drunk <= 0f && brain <= 0f) return text;
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            foreach (char ch in text)
            {
                s.Append(ch);
                if ("аеёиоуыэюяaeiou".IndexOf(char.ToLower(ch)) >= 0 && Random01 < drunk * 0.35f) s.Append(ch);
                if (char.IsLetter(ch) && Random01 < brain * 0.06f) s.Append("-" + ch);
            }
            string r = s.ToString();
            if (brain > 0.5f && Random01 < 0.3f) r += "… э-э…";
            if (drunk > 0.6f && Random01 < 0.3f) r += " *ик*";
            return r;
        }

        // ------------------------------------------------------------ per tick

        void TickOrgans(CrewMember c, float dt)
        {
            if (c.IsSilicon) return;
            // Limb damage follows the body total, so healing anything heals the limbs in proportion.
            float sum = 0f;
            for (int z = 0; z < 6; z++) sum += c.Limb[z];
            float tot = c.Brute + c.Burn;
            if (sum > tot + 0.01f && sum > 0f) { float k = tot / sum; for (int z = 0; z < 6; z++) c.Limb[z] *= k; }

            for (int h = 0; h < 2; h++)
                if (c.Hands[h] != null && !HasArm(c, h)) Drop(c, c.Hands[h]);

            if (c.Dead)
            {
                // Without a heartbeat the brain dies in about five minutes; past that no defibrillator helps.
                if (!c.OrganMissing[Brain]) c.Organ[Brain] = Mathf.Min(100f, c.Organ[Brain] + dt / 3f);
                return;
            }
            if (c.OrganMissing[Brain] || c.Organ[Brain] >= 100f) { Die(c); return; }

            // Brain: starves of oxygen in crit or when blood runs low.
            if (c.Oxy > 50f || c.BloodVolume < BloodBad) c.Organ[Brain] = Mathf.Min(100f, c.Organ[Brain] + dt * (c.Oxy > 90f ? 0.5f : 0.15f));
            else if (c.Organ[Brain] > 0f && c.Organ[Brain] < 40f) c.Organ[Brain] = Mathf.Max(0f, c.Organ[Brain] - dt * 0.02f);

            // Heart: gone or destroyed means cardiac arrest — no circulation, suffocation from the inside.
            if (HeartStopped(c)) { c.Oxy += dt * 4f; if (c.IsPlayer && Random01 < dt * 0.2f) Notice("Сердце не бьётся…", c); }
            else if (c.Organ[Heart] > 50f && Random01 < dt * 0.015f)
            {
                Emote(c, "хватается за грудь.");
                DamageStamina(c, 30f);
            }

            // Lungs.
            if (c.OrganMissing[Lungs]) c.Oxy += dt * 3f;
            else if (c.Organ[Lungs] > 50f)
            {
                c.Oxy += dt * 0.3f;
                if (Random01 < dt * 0.03f) { Emote(c, "кашляет кровью!"); AddBlood(c.Position, "fx_bm_drip" + (1 + rng.Next(5))); }
            }

            // Liver: clears alcohol and toxins; heavy drinking and poison wear it down; without it toxins pile up.
            bool liver = !c.OrganMissing[Liver] && c.Organ[Liver] < 100f;
            float eff = liver ? 1f - c.Organ[Liver] / 150f : 0f;
            c.Alcohol = Mathf.Max(0f, c.Alcohol - dt * (0.02f + 0.25f * eff));
            if (c.Alcohol > 40f) c.Organ[Liver] = Mathf.Min(100f, c.Organ[Liver] + dt * (c.Alcohol - 40f) * 0.002f);
            if (c.Alcohol > 120f) c.Tox += dt * 0.3f;
            if (liver) c.Tox = Mathf.Max(0f, c.Tox - dt * 0.05f * eff);
            else c.Tox += dt * 0.15f;
            if (c.Tox > 30f) c.Organ[Liver] = Mathf.Min(100f, c.Organ[Liver] + dt * 0.05f);

            // Stomach: nausea from drink and poison ends in vomiting.
            if (c.Alcohol > 50f) c.Nausea += dt * (c.Alcohol - 50f) * 0.05f;
            if (c.Tox > 40f) c.Nausea += dt * 0.5f;
            if (c.Organ[Stomach] > 60f) c.Nausea += dt * 0.3f;
            c.Nausea = Mathf.Max(0f, c.Nausea - dt);
            if (c.Nausea >= 100f) Vomit(c);
            if (c.Alcohol > 70f && !c.Lying && Random01 < dt * 0.02f) { c.Knockdown = 1.5f; Emote(c, "спотыкается и падает."); }
        }

        public static bool HeartStopped(CrewMember c) { return !c.IsSilicon && (c.OrganMissing[Heart] || c.Organ[Heart] >= 100f); }
        public static bool Blind(CrewMember c) { return !c.IsSilicon && (c.OrganMissing[Eyes] || c.Organ[Eyes] >= 80f); }

        /// <summary>Hand 0 is the right arm, hand 1 the left.</summary>
        public static bool HasArm(CrewMember c, int hand) { return c.IsSilicon || !c.LimbMissing[hand == 0 ? 3 : 2]; }
        public static int LegsMissing(CrewMember c) { return c.IsSilicon ? 0 : (c.LimbMissing[4] ? 1 : 0) + (c.LimbMissing[5] ? 1 : 0); }

        /// <summary>Organ damage, missing parts, broken bones, bleeding: things a doctor should see.</summary>
        public static bool NeedsSurgery(CrewMember c)
        {
            if (c.IsSilicon) return false;
            for (int i = 0; i < 6; i++) if (c.OrganMissing[i] || c.Organ[i] > 30f) return true;
            for (int z = 0; z < 6; z++) if (c.LimbMissing[z] || c.Limb[z] > 45f) return true;
            return c.Disfigured || c.HasFracture;
        }

        /// <summary>Symptoms that send a bot to the medbay on its own.</summary>
        public static bool HasSymptoms(CrewMember c)
        {
            if (c.IsSilicon || c.Dead) return false;
            // Only what really needs a doctor: a scratch or a bruise is walked off at the workplace.
            if (c.Damage > 50f || c.BleedTotal > 0.5f || c.BloodVolume < BloodOkay || c.HasFracture || c.Tox > 40f || c.Disfigured) return true;
            for (int i = 0; i < 6; i++) if (c.OrganMissing[i] || c.Organ[i] > 50f) return true;
            for (int z = 0; z < 6; z++) if (c.LimbMissing[z]) return true;
            return false;
        }

        public void Vomit(CrewMember c)
        {
            c.Nausea = 0f;
            c.Alcohol = Mathf.Max(0f, c.Alcohol - 15f);
            c.Hunger = Mathf.Min(100f, c.Hunger + 15f);
            c.Tox = Mathf.Max(0f, c.Tox - 5f);
            c.Knockdown = Mathf.Max(c.Knockdown, 1.5f);
            Emote(c, "сгибается пополам, и " + (c.Profile != null && c.Profile.female ? "её" : "его") + " тошнит!");
            Int2 cell = c.Cell;
            Vector2 at = c.Position + Dir4(c.Facing) * 0.45f;
            if (Map.InBounds(cell.x, cell.y) && Map.File.turfKind[Map.Index(cell.x, cell.y)] == StationFile.TurfFloor)
            {
                Messes.Add(new Mess { Cell = new Int2(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)), Sprite = "fx_bm_vomit" + (1 + rng.Next(3)), Pos = at, Born = Elapsed, Rot = 0f });
                CreateTask(TaskKind.Clean, "service", cell, null, "рвота на полу", 1);
                if (MessesChanged != null) MessesChanged();
            }
        }

        static Vector2 Dir4(int facing) { return facing == 0 ? Vector2.down : facing == 1 ? Vector2.up : facing == 2 ? Vector2.right : Vector2.left; }

        // ------------------------------------------------------------ eating and drinking

        public static float AlcoholOf(ItemDef d)
        {
            string t = d.type;
            if (t.Contains("vodka") || t.Contains("whiskey")) return 35f;
            if (t.Contains("wine") || t.Contains("flask")) return 25f;
            if (t.Contains("champagne") || t.Contains("trappist") || t.Contains("bitters")) return 20f;
            if (t.EndsWith("/beer")) return 15f;
            return 0f;
        }

        /// <summary>Eat or drink what is in the hand. Alcohol goes to the blood and through the liver.</summary>
        public string Consume(CrewMember c, ItemEntity e)
        {
            if (e == null) return null;
            if (e.Def.kind == "food")
            {
                if (c.OrganMissing[Stomach]) return "Вы не можете есть: нет желудка.";
                c.Hunger = Mathf.Max(0f, c.Hunger - 40f);
                c.MoodBonus += 5f;
                Sfx("eat", c.Position);
                Destroy(e);
                return "Вы поели.";
            }
            if (e.Def.kind != "drink" && !(e.Def.volume > 0f && e.Def.type.Contains("/glass/"))) return null;
            float alc = AlcoholOf(e.Def);
            if (e.Def.volume > 0f)
            {
                // A sip is the container's transfer amount (BM amount_per_transfer_from_this); refilled with
                // something else, it no longer holds what the label says.
                if (e.Units <= 0.01f) return e.Def.name + ": пусто.";
                bool original = e.Reagent == e.Def.reagent && e.Def.reagentAmount > 0f;
                float sip = Mathf.Min(Mathf.Max(5f, e.Def.transfer), e.Units);
                e.Units -= sip;
                if (e.Units <= 0.01f) { e.Units = 0f; e.Reagent = ""; }
                alc = original ? alc * sip / Mathf.Max(10f, e.Def.reagentAmount) : 0f;
                c.Thirst = Mathf.Max(0f, c.Thirst - sip * 1.5f);
                c.Alcohol += alc;
                c.MoodBonus += alc > 0f ? 1f : 0.5f;
                Sfx("drink", c.Position);
                if (e.Units <= 0f) return "Вы допиваете " + e.Def.name + ".";
                return c.Alcohol > 90f ? "Комната плывёт перед глазами…" : c.Alcohol > 50f ? "Вы заметно пьяны." : null;
            }
            c.Thirst = Mathf.Max(0f, c.Thirst - 35f);
            c.Alcohol += alc;
            c.MoodBonus += alc > 0f ? 4f : 2f;
            Sfx("drink", c.Position);
            if (alc <= 0f) return "Вы пьёте " + e.Def.name + ".";
            return c.Alcohol > 90f ? "Комната плывёт перед глазами…" : c.Alcohol > 50f ? "Вы заметно пьяны." : c.Alcohol > 25f ? "По телу разливается тепло." : "Приятно обжигает горло.";
        }

        // ------------------------------------------------------------ damage, dismemberment, disembowelment

        /// <summary>A melee hit on a zone: the limb takes it, organs beneath a battered limb take part of it, sharp edges may cut it off.</summary>
        void HitBody(CrewMember a, CrewMember t, string zone, float dmg, ItemEntity weapon, Vector2 dir)
        {
            if (t.IsSilicon) return;
            int zi = System.Array.IndexOf(Zones, zone);
            if (zi < 0) zi = 1;
            if (t.LimbMissing[zi]) { zi = 1; zone = "chest"; }
            t.Limb[zi] += dmg;
            bool sharp = weapon != null && (weapon.Def.sharp || weapon.Def.force >= 15);
            if (zi == 0)
            {
                if (t.Limb[0] > 40f) t.Organ[Brain] = Mathf.Min(100f, t.Organ[Brain] + dmg * 0.15f);
                if (Random01 < 0.15f) t.Organ[Eyes] = Mathf.Min(100f, t.Organ[Eyes] + dmg * 0.4f);
                if (!t.Disfigured && t.Limb[0] > 60f)
                {
                    t.Disfigured = true;
                    Notice("Лицо " + t.FirstName + " превращается в кровавое месиво — не узнать!", t);
                }
            }
            else if (zi == 1 && t.Limb[1] > 30f)
            {
                int o = Heart + rng.Next(4);   // heart, lungs, liver, stomach
                if (!t.OrganMissing[o]) t.Organ[o] = Mathf.Min(100f, t.Organ[o] + dmg * (sharp ? 0.5f : 0.25f));
            }
            if (!sharp || weapon == null) return;
            float force = weapon.Def.force;
            if (zi >= 2 && force >= 10f && t.Limb[zi] > 50f)
            {
                float chance = Mathf.Clamp(force / 100f * (t.Limb[zi] - 50f) / 30f, 0.03f, 0.35f);
                if (Random01 < chance) { Dismember(t, zi, dir, a); return; }
            }
            if (zi == 0 && force >= 15f && t.Limb[0] > 100f && (t.Critical || t.Dead) && Random01 < 0.2f) { Dismember(t, 0, dir, a); return; }
            if (zi == 1 && t.Lying && t.Limb[1] > 70f && Random01 < 0.12f + force / 200f) Disembowel(t, dir, a);
        }

        public void Dismember(CrewMember t, int zi, Vector2 dir, CrewMember by)
        {
            if (zi == 1 || t.LimbMissing[zi] || t.IsSilicon) return;
            t.LimbMissing[zi] = true;
            t.Limb[zi] = 0f;
            t.Brute += 10f;
            t.Bleed[zi] = 3f;
            Vector2 to = t.Position + (dir.sqrMagnitude > 0.01f ? dir.normalized : Vector2.down) * (0.8f + Random01 * 0.6f);
            ItemEntity part = SpawnItem("/obj/item/bodypart/" + Zones[zi], to);
            if (part != null) { part.Bloody = true; part.Registered = t.Name; }
            Splatter(t, dir, 7);
            Sfx("crack", t.Position);
            Sfx("blood", t.Position);
            Pain(t, 40f);
            if (zi == 0)
            {
                t.OrganMissing[Brain] = true;
                t.OrganMissing[Eyes] = true;
                Notice("Голова " + t.FirstName + " слетает с плеч!", t);
                Die(t);
            }
            else
            {
                Notice((by != null ? by.FirstName + " отсекает " : "Отлетает ") + LimbNames[zi] + " " + t.FirstName + "!", t);
                if (zi >= 4) t.Knockdown = Mathf.Max(t.Knockdown, 3f);
                else
                {
                    int hand = zi == 3 ? 0 : 1;
                    t.BrokenArm[hand] = false;
                    if (t.Hands[hand] != null) Drop(t, t.Hands[hand]);
                    if (t.ActiveHand == hand && HasArm(t, 1 - hand)) t.ActiveHand = 1 - hand;
                }
            }
            if (by != null) ReportCrime(by, CrimeKind.Assault, "отсечение конечности: " + t.Name, 4);
        }

        /// <summary>A sharp blow into an opened belly spills an organ onto the floor.</summary>
        public void Disembowel(CrewMember t, Vector2 dir, CrewMember by)
        {
            List<int> left = new List<int>();
            foreach (int o in new[] { Stomach, Liver, Lungs }) if (!t.OrganMissing[o]) left.Add(o);
            if (left.Count == 0) return;
            int org = left[rng.Next(left.Count)];
            RemoveOrgan(t, org, t.Position + (dir.sqrMagnitude > 0.01f ? dir.normalized : Vector2.down) * 0.7f);
            t.Bleed[1] = Mathf.Min(4f, t.Bleed[1] + 2.5f);
            Splatter(t, dir, 6);
            Sfx("blood", t.Position);
            Notice("Из распоротого живота " + t.FirstName + " вываливается " + OrganNames[org] + "!", t);
        }

        ItemEntity RemoveOrgan(CrewMember t, int org, Vector2 at)
        {
            if (t.OrganMissing[org]) return null;
            t.OrganMissing[org] = true;
            ItemEntity e = SpawnItem(OrganTypes[org], at);
            if (e != null) { e.Bloody = true; e.Registered = t.Name; e.Charge = t.Organ[org]; }
            t.Organ[org] = 0f;
            return e;
        }

        public static int OrganIndexOf(ItemDef d)
        {
            for (int i = 0; i < OrganTypes.Length; i++) if (d.type.StartsWith(OrganTypes[i])) return i;
            return -1;
        }

        public static int LimbIndexOf(ItemDef d)
        {
            for (int z = 0; z < 6; z++) if (d.type.StartsWith("/obj/item/bodypart/" + Zones[z])) return z;
            return -1;
        }

        // ------------------------------------------------------------ surgery

        /// <summary>Operating table 100 %, other table 80 %, bed or floor 60 %.</summary>
        public float SurgerySurface(CrewMember p)
        {
            Int2 c = p.Cell;
            foreach (int k in Map.ObjectsAt(c.x, c.y))
                if (Map.File.objects[k].type != null && Map.File.objects[k].type.StartsWith("/obj/structure/table/optable")) return 1f;
            if (Map.IsTable(c.x, c.y)) return 0.8f;
            return 0.6f;
        }

        public bool SurgeryAvailable(CrewMember p, SurgeryDef s, string zone)
        {
            if (System.Array.IndexOf(s.Zones, zone) < 0 || p.IsSilicon) return false;
            int zi = System.Array.IndexOf(Zones, zone);
            if (s.Id == "attach") return p.LimbMissing[zi];
            if (zi >= 0 && p.LimbMissing[zi]) return false;
            switch (s.Id)
            {
                case "bones": return zone == "chest" ? p.Fractured : p.BrokenArm[zone == "r_arm" ? 0 : 1];
                case "face": return p.Disfigured;
                case "brain": return !p.OrganMissing[Brain] && p.Organ[Brain] > 0f;
                case "implant":
                    if (zone == "head") return p.OrganMissing[Brain] || p.OrganMissing[Eyes];
                    return p.OrganMissing[Heart] || p.OrganMissing[Lungs] || p.OrganMissing[Liver] || p.OrganMissing[Stomach];
                case "extract": return true;
                case "organs":
                    if (zone == "head") return p.Organ[Eyes] > 0f && !p.OrganMissing[Eyes];
                    for (int o = Heart; o <= Stomach; o++) if (!p.OrganMissing[o] && p.Organ[o] > 0f) return true;
                    return false;
                default: return true;
            }
        }

        public List<SurgeryDef> SurgeriesFor(CrewMember p, string zone)
        {
            List<SurgeryDef> l = new List<SurgeryDef>();
            foreach (SurgeryDef s in Surgeries) if (SurgeryAvailable(p, s, zone)) l.Add(s);
            return l;
        }

        public string StartSurgery(CrewMember surgeon, CrewMember p, SurgeryDef s, string zone)
        {
            if (!p.Lying) return p.FirstName + " должен лежать — уложите пациента на операционный стол.";
            if (!SurgeryAvailable(p, s, zone)) return "Эта операция сейчас не нужна.";
            p.Surgery = new Surgery { Def = s, Zone = zone, Surgeon = surgeon };
            Notice(surgeon.FirstName + " накрывает " + p.FirstName + " хирургической простынёй: " + s.Name.ToLower() + " (" + ZoneName(zone) + ").", surgeon);
            return "Операция начата. Шаг 1: " + StepName(s.Steps[0]) + ".";
        }

        /// <summary>Tool quality for a step: the proper tool works best, an improvised one sometimes slips.</summary>
        public static float ToolFor(string step, ItemEntity e, string zone)
        {
            if (e == null) return 0f;
            ItemDef d = e.Def;
            switch (step)
            {
                case "scalpel": return d.tool == "scalpel" ? 1f : d.sharp ? 0.6f : 0f;
                case "hemostat": return d.tool == "hemostat" ? 1f : d.tool == "wirecutter" ? 0.6f : 0f;
                case "retractor": return d.tool == "retractor" ? 1f : d.tool == "crowbar" ? 0.5f : 0f;
                case "saw": return d.tool == "saw" ? 1f : d.sharp && d.force >= 10 ? 0.5f : 0f;
                case "cautery": return d.tool == "cautery" ? 1f : d.tool == "welder" ? 0.7f : 0f;
                case "boneset": return d.tool == "boneset" ? 1f : d.tool == "wrench" ? 0.4f : 0f;
                case "bonegel": return d.type.Contains("bone_gel") ? 1f : d.type.Contains("sticky_tape") ? 0.5f : 0f;
                case "organ": return d.kind == "organ" && OrganIndexOf(d) >= 0 && (zone == "head") == (OrganIndexOf(d) == Brain || OrganIndexOf(d) == Eyes) ? 1f : 0f;
                case "limb": return LimbIndexOf(d) >= 0 && Zones[LimbIndexOf(d)] == zone ? 1f : 0f;
            }
            return 0f;
        }

        /// <summary>One step with the tool in hand. Returns a message; on the last step the procedure takes effect.</summary>
        public string SurgeryStep(CrewMember surgeon, CrewMember p, ItemEntity tool)
        {
            Surgery s = p.Surgery;
            if (s == null) return null;
            if (!p.Lying) { p.Surgery = null; return "Пациент встал — операция прервана."; }
            string step = s.Def.Steps[s.Step];
            float q = ToolFor(step, tool, s.Zone);
            if (q <= 0f) return "Нужен инструмент: " + StepName(step) + ".";
            float chance = q * SurgerySurface(p) * (p.Critical || p.StamCrit > 0f || p.Dead ? 1f : 0.85f);
            if (surgeon.Job != null) chance *= Mathf.Lerp(0.85f, 1.1f, surgeon.Job.Skill("medicine") / 100f);
            int zi = Mathf.Max(0, System.Array.IndexOf(Zones, s.Zone));
            surgeon.SetFacing(p.Position - surgeon.Position);
            surgeon.AttackAnim = 0.2f;
            surgeon.AttackDir = (p.Position - surgeon.Position).normalized;
            if (!p.Dead && !p.Critical && p.StamCrit <= 0f) { Pain(p, 8f); if (Random01 < 0.4f) Emote(p, "дёргается от боли!"); }
            if (Random01 > Mathf.Min(0.98f, chance))
            {
                p.Brute += 6f;
                p.Limb[zi] += 6f;
                Wound(p, s.Zone, 0.4f);
                Splatter(p, Vector2.down, 2);
                Notice(surgeon.FirstName + " ошибается: " + StepName(step) + " — рука соскальзывает!", surgeon);
                return "Неудача: инструмент соскользнул. Попробуйте снова.";
            }
            Sfx(step == "saw" ? "crack" : step == "cautery" ? "hiss" : step == "boneset" ? "bonesetter" : step == "bonegel" ? "bonegel" : "tap", p.Position);
            if (step == "scalpel" || step == "saw") { Wound(p, s.Zone, 0.3f); Splatter(p, Vector2.down, 1); }
            if (step == "hemostat" || step == "cautery") p.Bleed[zi] = 0f;
            if (step == "organ" || step == "limb") { ApplyPart(p, s, tool); }
            Notice(surgeon.FirstName + ": " + StepName(step) + " (" + ZoneName(s.Zone) + " " + p.FirstName + ").", surgeon);
            s.Step++;
            if (s.Step < s.Def.Steps.Length) return "Готово. Следующий шаг: " + StepName(s.Def.Steps[s.Step]) + ".";
            string done = FinishSurgery(surgeon, p, s);
            p.Surgery = null;
            p.ChangeOpinion(surgeon, 15f);
            return done;
        }

        void ApplyPart(CrewMember p, Surgery s, ItemEntity part)
        {
            if (s.Def.Id == "attach")
            {
                int zi = LimbIndexOf(part.Def);
                p.LimbMissing[zi] = false;
                p.Limb[zi] = 20f;
                if (zi == 0) { p.OrganMissing[Brain] = false; p.OrganMissing[Eyes] = false; }
            }
            else
            {
                int o = OrganIndexOf(part.Def);
                p.OrganMissing[o] = false;
                p.Organ[o] = Mathf.Clamp(part.Charge, 0f, 60f);
            }
            Destroy(part);
        }

        string FinishSurgery(CrewMember surgeon, CrewMember p, Surgery s)
        {
            int zi = Mathf.Max(0, System.Array.IndexOf(Zones, s.Zone));
            p.Bleed[zi] = 0f;
            switch (s.Def.Id)
            {
                case "tend":
                    float h = Mathf.Min(p.Brute, Mathf.Max(20f, p.Limb[zi]));
                    p.Brute -= h;
                    p.Limb[zi] = Mathf.Max(0f, p.Limb[zi] - h);
                    return "Раны обработаны: −" + Mathf.RoundToInt(h) + " урона.";
                case "bones":
                    if (s.Zone == "chest") p.Fractured = false; else p.BrokenArm[s.Zone == "r_arm" ? 0 : 1] = false;
                    return "Кости срослись.";
                case "organs":
                    if (s.Zone == "head") p.Organ[Eyes] = 0f;
                    else for (int o = Heart; o <= Stomach; o++) p.Organ[o] = Mathf.Max(0f, p.Organ[o] - 60f);
                    return "Органы восстановлены.";
                case "brain":
                    p.Organ[Brain] = 0f;
                    return "Повреждения мозга устранены.";
                case "face":
                    p.Disfigured = false;
                    p.Limb[0] = Mathf.Min(p.Limb[0], 20f);
                    return p.FirstName + " снова можно узнать.";
                case "extract":
                    int worst = -1;
                    int[] pool = s.Zone == "head" ? new[] { Brain, Eyes } : new[] { Heart, Lungs, Liver, Stomach };
                    foreach (int o in pool) if (!p.OrganMissing[o] && (worst < 0 || p.Organ[o] > p.Organ[worst])) worst = o;
                    if (worst < 0) return "Извлекать нечего.";
                    RemoveOrgan(p, worst, p.Position + new Vector2(0.4f, -0.2f));
                    return "Извлечено: " + OrganNames[worst] + ".";
                case "implant":
                    return "Орган на месте.";
                case "attach":
                    return "Конечность пришита.";
            }
            return "Операция завершена.";
        }

        /// <summary>Bot doctors in the medbay run through every needed operation (they have the medbay's tools at hand).</summary>
        public int BotSurgery(CrewMember doc, CrewMember p)
        {
            int done = 0;
            for (int z = 0; z < 6; z++)
            {
                if (!p.LimbMissing[z]) continue;
                ItemEntity limb = null;
                float bd = 4f;
                foreach (ItemEntity e in Items)
                    if (e.Holder == null && e.Container == null && LimbIndexOf(e.Def) == z && (e.Pos - p.Position).magnitude < bd) { bd = (e.Pos - p.Position).magnitude; limb = e; }
                if (limb == null) continue;
                p.Surgery = new Surgery { Def = System.Array.Find(Surgeries, s => s.Id == "attach"), Zone = Zones[z], Surgeon = doc };
                ApplyPart(p, p.Surgery, limb);
                FinishSurgery(doc, p, p.Surgery);
                done++;
            }
            foreach (string id in new[] { "bones", "organs", "brain", "face", "tend" })
            {
                SurgeryDef s = System.Array.Find(Surgeries, d => d.Id == id);
                foreach (string zone in s.Zones)
                {
                    if (!SurgeryAvailable(p, s, zone)) continue;
                    if (id == "tend" && p.Limb[System.Array.IndexOf(Zones, zone)] < 25f) continue;
                    p.Surgery = new Surgery { Def = s, Zone = zone, Surgeon = doc };
                    FinishSurgery(doc, p, p.Surgery);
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

        // ------------------------------------------------------------ medics bring patients in

        public bool InMedbay(Int2 cell)
        {
            StationArea a = Map.AreaAt(cell.x, cell.y);
            return a != null && (a.role == "medbay" || a.department == "medical");
        }

        List<Int2> opTables;

        public List<Int2> OperatingTables
        {
            get
            {
                if (opTables != null) return opTables;
                opTables = new List<Int2>();
                for (int k = 0; k < Map.File.objects.Length; k++)
                {
                    StationObject o = Map.File.objects[k];
                    if (o.type != null && o.type.StartsWith("/obj/structure/table/optable")) opTables.Add(new Int2(o.x, o.y));
                }
                return opTables;
            }
        }

        /// <summary>The medic drags a patient who needs more than first aid to the nearest reachable operating table.</summary>
        bool CarryToMedbay(CrewMember medic, CrewMember p)
        {
            if (medic.IsSilicon || medic.Department != "medical" || !p.Lying || InMedbay(p.Cell)) return false;
            if (Carry(medic, p) != null && StartPull(medic, p, null, null) != null) return false;
            Int2 goal = new Int2(-1, -1);
            float bd = float.MaxValue;
            foreach (Int2 t in OperatingTables)
            {
                float d = (new Vector2(t.x, t.y) - medic.Position).sqrMagnitude;
                if (d < bd && Crew.Find(o => o != p && o.Cell == t) == null) { bd = d; goal = t; }
            }
            if (goal.x < 0) { List<Int2> mb = Map.RoleSpots("medbay"); if (mb == null || mb.Count == 0) { StopPull(medic); return false; } goal = mb[rng.Next(mb.Count)]; }
            medic.Order = new Objective { Kind = ObjKind.Carry, Goal = goal, Target = p, Timer = 90f, Text = "несёт " + p.FirstName + " в медотсек" };
            TransmitDept(medic, "Несу " + p.Name + " в медотсек, готовьте операционную.");
            return true;
        }

        void TickCarry(CrewMember c, Objective o, float dt)
        {
            CrewMember p = o.Target;
            o.Timer -= dt;
            if (p == null || (c.PullPerson != p && c.Carrying != p) || o.Timer <= 0f) { StopPull(c); PutDown(c); Finish(c); return; }
            if (o.Stage == 0)
            {
                o.Stage = 1;
                if (!Paths.Find(c.Cell, o.Goal, c.Access, c.Path)) { StopPull(c); TreatPatient(c, p); Finish(c); return; }
                c.PathIndex = 0;
                c.Travelling = c.Path.Count > 0;
                return;
            }
            if (c.Travelling) { if (FollowPath(c, BotSpeed * 0.7f, dt)) c.Travelling = false; return; }
            StopPull(c);
            PutDown(c);
            string seatKind;
            int seat = SeatAt(o.Goal, out seatKind);
            if (seat >= 0 && (seatKind == "optable" || seatKind == "bed")) Buckle(p, seat, true);
            else p.Position = new Vector2(o.Goal.x + 0.5f, o.Goal.y + 0.5f);
            p.Knockdown = Mathf.Max(p.Knockdown, 3f);
            TreatPatient(c, p);
            Finish(c);
        }

        /// <summary>A doctor's full treatment: wounds, bleeding, surgery where it is done, bones, defibrillator.</summary>
        public void TreatPatient(CrewMember c, CrewMember p)
        {
            p.Heal(70f);
            for (int z = 0; z < 6; z++) p.Bleed[z] = 0f;
            if (p.BloodVolume < BloodOkay && InMedbay(p.Cell)) { p.BloodVolume = Mathf.Max(p.BloodVolume, BloodOkay); Notice(c.FirstName + " ставит " + p.FirstName + " капельницу с кровью (" + p.BloodType + ").", c); }
            if (InMedbay(p.Cell) && c.Department == "medical") BotSurgery(c, p);
            else if (p.HasFracture && c.FindItem(d => d.tool == "boneset") != null) SetBones(c, p);
            if (p.Dead)
            {
                string r = Defibrillate(c, p);
                if (r != null) Say(c, r.Contains("мозг") || r.Contains("остыло") ? "Поздно. Отвезу в морг." : r);
            }
            p.ChangeOpinion(c, 12f);
        }
    }
}
