using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class Projectile
    {
        public Vector2 Pos, Dir;
        public float Speed = 22f, Range = 12f, Travelled;
        public CrewMember Owner;
        public string Kind;      // disabler, laser, bullet, kinetic
        public float Damage;     // kinetic force: its brute damage before the pressure cut
        public Color Color;
        /// <summary>A beast's shot (megafauna death bolts): it passes other beasts and hits people for Damage.</summary>
        public Creature Beast;
    }

    /// <summary>
    /// The body after BlueMoon: blood volume and bleeding per zone (drips, drag trails, splatter that flies off a hit and
    /// dries), bandages and cautery, death and the defibrillator, runechat and emotes, speech that blurs with distance,
    /// decompression that pulls people and things, pulling with ctrl + click, and projectiles.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] BloodTypes = { "O-", "O+", "A-", "A+", "B-", "B+", "AB-", "AB+" };
        public const float BloodNormal = 560f, BloodOkay = 500f, BloodBad = 336f, BloodDeath = 224f;
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public string LastShot = "";   // where the last projectile ended (debug / tests)

        /// <summary>The player's own lines for critical condition and death (Settings); {name} is replaced.</summary>
        public string PlayerCritEmote = "задыхается!";
        public string PlayerDeathEmote = "";

        static string He(CrewMember c) { return c.Profile != null && c.Profile.female ? "Её" : "Его"; }

        // ------------------------------------------------------------ speech, runechat, emotes

        void PushLine(CrewMember c, string text, bool emote)
        {
            c.Lines.Add(new ChatLine { Text = text, Emote = emote, Life = 4f + text.Length * 0.05f });
            if (c.Lines.Count > 3) c.Lines.RemoveAt(0);
        }

        /// <summary>SierraBay12 adrenaline implant: its emote shakes off stuns and knockdowns and floods the blood with
        /// stimulants (adrenaline 5, a painkiller 10, synaptizine 1), while uses last.</summary>
        void AdrenalineTrigger(CrewMember c, string key)
        {
            foreach (ImplantState s in c.Implants)
            {
                if (s.Trigger != key || s.Uses < 1) continue;
                s.Uses--;
                c.Stun = 0f;
                c.Knockdown = 0f;
                ReagentHolder b = Blood(c);
                if (b != null)
                {
                    b.Add("/datum/reagent/medicine/epinephrine", 5f, AtmosGrid.T20C);
                    b.Add("/datum/reagent/medicine/morphine", 10f, AtmosGrid.T20C);
                    b.Add("/datum/reagent/medicine/synaptizine", 1f, AtmosGrid.T20C);
                }
                if (c.IsPlayer) Notice("Вас пронзает внезапный прилив сил!");
                return;
            }
        }

        /// <summary>WhiteMoon interactions: id, menu label, what is seen ({0} the one doing it, {1} the other).</summary>
        static readonly string[][] Gestures =
        {
            new[] { "handshake", "Пожать руку", "{0} пожимает руку {1}." }, new[] { "highfive", "Дай пять!", "{0} даёт пять {1}!" },
            new[] { "fistbump", "Удар кулачками", "{0} стукается кулачками с {1}." }, new[] { "headpat", "Погладить по голове", "{0} гладит {1} по голове." },
            new[] { "pat", "Похлопать по плечу", "{0} хлопает {1} по плечу." }, new[] { "salute", "Отдать честь", "{0} отдаёт честь {1}." },
            new[] { "cheer", "Подбодрить", "{0} подбадривает {1}!" }, new[] { "beckon", "Подозвать", "{0} подзывает {1} жестом." },
        };

        /// <summary>A friendly gesture to someone within reach (distance_allowed 0: next to them; salute, cheer and beckon from
        /// across the room): the act is seen, the other warms to you a little, a headpat cheers them.</summary>
        public string Gesture(CrewMember p, CrewMember t, string id)
        {
            string[] g = System.Array.Find(Gestures, x => x[0] == id);
            if (g == null || t == null) return null;
            bool far = id == "salute" || id == "cheer" || id == "beckon";
            if ((t.Position - p.Position).magnitude > (far ? 7f : 1.6f)) return "Слишком далеко.";
            if (!far && t.Dead) return "Сейчас не выйдет.";
            Facing(p, t.Position);
            Emote(p, string.Format(g[2], "", t.FirstName).Trim().Substring(0).Replace("  ", " "));
            float gain = id == "headpat" ? 2f : id == "highfive" || id == "fistbump" ? 1.5f : 1f;
            t.ChangeOpinion(p, gain);
            if (id == "headpat" || id == "cheer") t.MoodBonus += 4f;
            if (id == "headpat" && t.Profile != null) FaceEmote(t, "blush");
            if (id == "highfive" || id == "handshake" || id == "fistbump") Sfx("wm_clap", p.Position);
            if (id == "beckon" && !t.IsPlayer && t.Obj.Kind != ObjKind.Follow) { t.Path.Clear(); t.Travelling = false; }
            return null;
        }

        /// <summary>WhiteMoon emotes (modular_skyrat/modules/emotes): *key -> the action and its sound.</summary>
        static readonly string[][] EmoteTable =
        {
            new[] { "blush", "краснеет.", "wm_blush" }, new[] { "clap", "хлопает в ладоши.", "wm_clap" }, new[] { "snap", "щёлкает пальцами.", "wm_snap" },
            new[] { "snore", "храпит.", "wm_snore" }, new[] { "yawn", "зевает.", "wm_yawn_m1" }, new[] { "sweatdrop", "покрывается испариной.", "wm_sweatdrop" },
            new[] { "realize", "вдруг всё понимает!", "wm_realize" }, new[] { "question", "озадаченно склоняет голову?", "wm_question" },
            new[] { "annoyed", "раздражённо вздыхает.", "wm_annoyed" }, new[] { "purr", "мурлычет.", "wm_feline_purr" }, new[] { "meow", "мяукает.", "wm_meow" },
            new[] { "hiss", "шипит.", "wm_hiss" }, new[] { "bark", "лает.", "wm_bark2" }, new[] { "howl", "воет.", "wm_howl" }, new[] { "growl", "рычит.", "wm_growl" },
            new[] { "awoo", "тянет: «Ау-у-у!»", "wm_awoo" }, new[] { "nya", "мяукает: «Ня!»", "wm_nya" }, new[] { "weh", "выдаёт: «Вех!»", "wm_weh" },
            new[] { "squish", "хлюпает.", "wm_slime_squish" }, new[] { "peep", "пищит.", "wm_peep_once" }, new[] { "hoot", "ухает.", "wm_hoot" },
            new[] { "caw", "каркает.", "wm_caw" }, new[] { "moo", "мычит.", "wm_moo" }, new[] { "baa", "блеет.", "wm_baa" }, new[] { "honk", "гогочет.", "wm_goose_honk" },
            new[] { "yes", "утвердительно пищит.", "wm_synth_yes" }, new[] { "no", "отрицательно пищит.", "wm_synth_no" },
            new[] { "scream", "кричит!", "" }, new[] { "cry", "плачет.", "" }, new[] { "sigh", "вздыхает.", "" },
            new[] { "smirk", "ухмыляется.", "" }, new[] { "eyeroll", "закатывает глаза.", "" }, new[] { "squint", "щурится.", "" },
            new[] { "blep", "показывает кончик языка.", "" }, new[] { "tilt", "склоняет голову набок.", "" }, new[] { "huff", "фыркает.", "" },
            new[] { "wave", "машет рукой.", "" }, new[] { "nod", "кивает.", "" }, new[] { "shrug", "пожимает плечами.", "" }, new[] { "smile", "улыбается.", "" },
        };

        public static string[][] EmoteList { get { return EmoteTable; } }
        public static string[][] GestureList { get { return Gestures; } }
        public static string[] EmoteKeys { get { string[] k = new string[EmoteTable.Length]; for (int i = 0; i < k.Length; i++) k[i] = EmoteTable[i][0]; return k; } }

        public void Emote(CrewMember c, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            {
                string key = (text.StartsWith("*") ? text.Substring(1) : text).Trim().ToLowerInvariant();
                foreach (string[] e in EmoteTable)
                {
                    if (e[0] != key) continue;
                    text = e[1];
                    string snd = e[2];
                    if (key == "scream") snd = ScreamSound(c) ?? (c.Profile != null && c.Profile.female ? "wm_scream_f1" : "wm_scream_m");
                    if (!string.IsNullOrEmpty(snd)) Sfx(snd, c.Position);
                    AdrenalineTrigger(c, key);
                    if (key == "blush") FaceEmote(c, "blush");
                    if (key == "cry") FaceEmote(c, "cry");
                    if (key == "sigh") FaceEmote(c, "sigh");
                    break;
                }
            }
            FaceEmote(c, text);
            PushLine(c, text, true);
            ChatMessage m = Message(c, null, new Color(0.8f, 0.82f, 0.9f), "<i>" + text + "</i>");
            m.Verb = "";
            m.HearingRange = 9f;
            Radio.Post(m);
        }

        /// <summary>WhiteMoon emote visuals (emote_bodypart_overlay.dm): a blush, tears, a sigh's breath on the face, read
        /// from what the emote says (*blush, *cry, *sigh and their Russian words).</summary>
        public void FaceEmote(CrewMember c, string text)
        {
            string t = text.ToLowerInvariant();
            if (t.Contains("красне") || t.Contains("смущ") || t.Contains("зарде") || t.Contains("blush")) c.BlushUntil = Elapsed + 8f;
            if (t.Contains("плач") || t.Contains("рыда") || t.Contains("слез") || t.Contains("слёз") || t.Contains("всхлип") || t.Contains("cry")) c.TearsUntil = Elapsed + 8f;
            if (t.Contains("вздых") || t.Contains("sigh")) c.SighUntil = Elapsed + 1.5f;
        }

        /// <summary>Speech further than a few tiles away comes through broken: "Пр-***т".</summary>
        public static string Garble(string text, float k, System.Random r)
        {
            if (k <= 0f) return text;
            char[] ch = text.ToCharArray();
            for (int i = 1; i < ch.Length; i++)
                if (char.IsLetterOrDigit(ch[i]) && r.NextDouble() < k) ch[i] = r.Next(5) == 0 ? '#' : r.Next(3) == 0 ? '-' : '*';
            return new string(ch);
        }

        void TickLines(CrewMember c, float dt)
        {
            for (int i = c.Lines.Count - 1; i >= 0; i--)
            {
                c.Lines[i].Age += dt;
                if (c.Lines[i].Age > c.Lines[i].Life) c.Lines.RemoveAt(i);
            }
        }

        public string CritEmote(CrewMember c) { return c.IsPlayer && !string.IsNullOrEmpty(PlayerCritEmote) ? PlayerCritEmote : "задыхается!"; }

        public string DeathEmote(CrewMember c)
        {
            if (c.Profile != null && !string.IsNullOrEmpty(c.Profile.deathEmote)) return VisibleName(c) + " " + c.Profile.deathEmote.Trim();   // the character's own (character setup)
            if (c.IsPlayer && !string.IsNullOrEmpty(PlayerDeathEmote)) return PlayerDeathEmote;
            return He(c) + " тело застывает, а глаза мертвы и безжизненны.";
        }

        /// <summary>Death from any cause: the death rattle, the emote over the body, the clock for the defibrillator starts.</summary>
        public readonly List<string> DeathLog = new List<string>();

        public void Die(CrewMember c)
        {
            if (!c.Dead && BloodsuckerDeath(c) && !c.Dead) return;   // a bloodsucker falls into torpor instead
            c.DiedOnce = true;
            if (c.Dead) return;
            ChemImplantsOnDeath(c);   // deathgasp: chem implants empty into the body
            StationArea where = Map.AreaAt(c.Cell.x, c.Cell.y);
            int ti = Map.InBounds(c.Cell.x, c.Cell.y) ? Map.Index(c.Cell.x, c.Cell.y) : 0;
            DeathLog.Add(TimeText + " " + c.Name + " (" + c.JobName + ") в " + (where != null ? where.name : "?") + ": brute " + c.Brute.ToString("0") + " burn " + c.Burn.ToString("0")
                         + " oxy " + c.Oxy.ToString("0") + " tox " + c.Tox.ToString("0") + " кровь " + c.BloodVolume.ToString("0") + " давление " + Atmos.Pressure(ti).ToString("0")
                         + " O2 " + Atmos.PartialO2(ti).ToString("0") + (c.LastAttacker != null && Elapsed - c.LastAttackTime < 30f ? " убийца " + c.LastAttacker.Name : ""));
            c.Dead = true;
            c.DeathTime = Elapsed;
            c.Velocity = Vector2.zero;
            ReleaseGrab(c);
            OnDeath(c);
        }

        // ------------------------------------------------------------ blood

        /// <summary>Opens a wound on a zone: bleeding in units per second (BM bleed_rate).</summary>
        public void Wound(CrewMember t, string zone, float bleed)
        {
            if (t.IsSilicon || bleed <= 0f || HasTrait(t, "NOBLOOD")) return;
            int z = System.Array.IndexOf(Zones, zone);
            if (z < 0) z = 1;
            if (Prosthetic(t, z)) return;   // plating does not bleed
            t.Bleed[z] = Mathf.Min(4f, t.Bleed[z] + bleed);
        }

        /// <summary>The colour of this person's blood: their own if the character setup says so (BM custom blood colour).</summary>
        public static Color BloodColor(CrewMember c)
        {
            if (c != null && c.Profile != null && c.Profile.customBlood) return c.Profile.bloodColor;
            return new Color(0.55f, 0.02f, 0.02f);
        }

        /// <summary>Blood flies off a hit: drops arc away from the attacker and land as stains a tile or two further.</summary>
        public void Splatter(CrewMember t, Vector2 dir, int drops)
        {
            if (t.IsSilicon) return;
            string d = Mathf.Abs(dir.x) > Mathf.Abs(dir.y) ? (dir.x > 0 ? "e" : "w") : (dir.y > 0 ? "n" : "s");
            Effect("anim:fx_bm_hit" + (1 + rng.Next(3)) + "_" + d, t.Position + new Vector2(0f, 0.25f), t.Position, Color.white, 0.55f);
            for (int i = 0; i < drops; i++)
            {
                float ang = Mathf.Atan2(dir.y, dir.x) + (Random01 - 0.5f) * 1.4f;
                float dist = 0.6f + Random01 * (1.2f + drops * 0.15f);
                Vector2 to = t.Position + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * dist;
                Int2 c = new Int2(Mathf.FloorToInt(to.x), Mathf.FloorToInt(to.y));
                if (Map.IsSolid(c.x, c.y) && !Map.IsTable(c.x, c.y)) to = t.Position + (to - t.Position) * 0.4f;
                VisualEffect e = new VisualEffect { Kind = "drop", From = t.Position + new Vector2(0f, 0.3f), To = to, Color = BloodColor(t), Life = 0.25f + dist * 0.12f };
                e.Land = Random01 < 0.4f ? "fx_bm_floor" + (1 + rng.Next(7)) : "fx_bm_drip" + (1 + rng.Next(5));
                Effects.Add(e);
            }
        }

        /// <summary>Per tick: blood loss and its effects, drips and trails, clotting of small wounds, bruises fading.</summary>
        void TickBlood(CrewMember c, float dt)
        {
            if (c.IsSilicon) return;
            for (int z = 0; z < 6; z++)
            {
                c.Bruise[z] = Mathf.Max(0f, c.Bruise[z] - dt * 0.15f);
                if (c.Bleed[z] > 0f && c.Bleed[z] < 0.35f) c.Bleed[z] = Mathf.Max(0f, c.Bleed[z] - dt * 0.006f);   // small cuts clot
            }
            float bleed = c.BleedTotal;
            if (c.Dead) bleed *= 0.2f;   // no heartbeat, only seeping
            if (c.BioCirculation == "threaded") bleed *= 0.25f;   // bioware vein threading: bleed_mod 0.25
            if (bleed > 0f)
            {
                if (bleed > 0.3f) Bloody(c, false);
                c.BloodVolume = Mathf.Max(0f, c.BloodVolume - bleed * dt);
                c.DripTimer -= dt;
                bool moving = (c.Position - c.LastDripPos).magnitude > 0.7f;
                if (c.DripTimer <= 0f || (moving && bleed > 0.6f))
                {
                    c.DripTimer = Mathf.Clamp(1.4f / bleed, 0.4f, 6f);
                    Vector2 v = c.Position - c.LastDripPos;
                    if (moving && (c.Lying || bleed > 1.2f))
                    {
                        string d = Mathf.Abs(v.x) > Mathf.Abs(v.y) ? (v.x > 0 ? "e" : "w") : (v.y > 0 ? "n" : "s");
                        AddBlood(c.Position, "fx_bm_trails_" + (bleed > 1.5f ? "2" : "1") + "_" + d);
                    }
                    else AddBlood(c.Position + new Vector2((Random01 - 0.5f) * 0.4f, (Random01 - 0.5f) * 0.3f), bleed > 1.5f && Random01 < 0.4f ? "fx_bm_floor" + (1 + rng.Next(7)) : "fx_bm_drip" + (1 + rng.Next(5)));
                    c.LastDripPos = c.Position;
                }
            }
            else if (!c.Dead && c.BloodVolume < BloodNormal && !IsBloodsucker(c)) c.BloodVolume = Mathf.Min(BloodNormal, c.BloodVolume + dt * 0.12f);
            if (c.Dead || IsBloodsucker(c)) return;   // bloodsuckers: no marrow, and their blood is their hunger (HandleStarving)
            // BM handle_blood: dizzy, then oxygen loss, then fainting, then death.
            if (c.BloodVolume < BloodOkay) c.StaminaRegenDelay = Mathf.Max(c.StaminaRegenDelay, 0.5f);
            if (c.BloodVolume < 420f) c.Oxy += dt * (c.BloodVolume < BloodBad ? 2f : 0.4f);
            if (c.BloodVolume < BloodBad && c.Knockdown <= 0f && Random01 < dt * 0.1f) { c.Knockdown = 4f; if (c.IsPlayer) Notice("В глазах темнеет, ноги подкашиваются…", c); }
            if (c.BloodVolume < BloodDeath) Die(c);
        }

        void AddBlood(Vector2 pos, string sprite)
        {
            Int2 cell = new Int2(Mathf.FloorToInt(pos.x), Mathf.FloorToInt(pos.y));
            if (!Map.InBounds(cell.x, cell.y) || Map.File.turfKind[Map.Index(cell.x, cell.y)] != StationFile.TurfFloor) return;
            Mess m = new Mess { Cell = cell, Sprite = sprite, Pos = pos, Born = Elapsed, Rot = sprite.Contains("trails") ? 0f : rng.Next(4) * 90f };
            Messes.Add(m);
            if (Messes.Count > 500) Messes.RemoveAt(0);
            if (sprite.StartsWith("fx_bm_floor") && rng.Next(4) == 0) CreateTask(TaskKind.Clean, "service", cell, null, "кровь на полу", 1);
            if (MessesChanged != null) MessesChanged();
        }

        /// <summary>Gauze, a bruise pack or sutures stop the bleeding of the worst zone; a welder cauterizes it (and burns).</summary>
        public string StopBleeding(CrewMember user, CrewMember patient, ItemEntity tool)
        {
            int worst = -1;
            for (int z = 0; z < 6; z++) if (patient.Bleed[z] > 0f && (worst < 0 || patient.Bleed[z] > patient.Bleed[worst])) worst = z;
            if (worst < 0) return null;
            if (tool != null && tool.Def.tool == "welder")
            {
                patient.Bleed[worst] = 0f;
                patient.Burn += 6f;
                Pain(patient, 15f);
                Notice(user.FirstName + " прижигает рану " + (user == patient ? "себе" : patient.FirstName) + " (" + ZoneName(Zones[worst]) + ").", user);
                return "Кровь остановлена прижиганием.";
            }
            patient.Bleed[worst] = 0f;
            Notice(user.FirstName + " перевязывает " + (user == patient ? "себе " : patient.FirstName + " ") + ZoneName(Zones[worst]) + ".", user);
            return "Кровотечение остановлено.";
        }

        public static string BleedLevel(float b) { return b > 1.5f ? "обильное" : b > 0.6f ? "умеренное" : "слабое"; }

        // ------------------------------------------------------------ revival

        /// <summary>
        /// A defibrillator brings back a body only if it is still fresh (5 minutes), repaired below 180 damage
        /// and has blood. Medics heal the wounds first; healing alone never raises the dead.
        /// </summary>
        public string Defibrillate(CrewMember medic, CrewMember patient)
        {
            if (medic.FindItem(d => d.type.StartsWith("/obj/item/defibrillator") || d.type.StartsWith("/obj/item/shockpaddles")) == null) return "Нужен дефибриллятор.";
            if (!patient.Dead) return ShockLivingHeart(medic, patient);   // Sierra cardiac: V-fib in a living patient
            Sfx("defib", patient.Position);
            if (patient.OrganMissing[Brain]) return "В теле нет мозга. Дефибриллятор бессилен.";
            if (patient.Organ[Brain] >= 100f) return "Тело остыло: мозг погиб. Дефибриллятор не поможет.";
            if (HeartStopped(patient)) return "Сердце отсутствует или разрушено — нужна пересадка.";
            if (patient.Husk) return "Тело обуглено до хаска — дефибриллятор бессилен.";
            if (patient.Damage >= 180f) return "Слишком тяжёлые повреждения: сначала обработайте раны.";
            if (patient.BloodVolume < BloodBad) return "Слишком мало крови: сначала переливание.";
            patient.Dead = false;
            patient.DeathTime = -1f;
            patient.Arrest = false;
            patient.Infarct = 0f;
            patient.Oxy = Mathf.Min(patient.Oxy, 40f);
            patient.Organ[Brain] = Mathf.Min(99f, patient.Organ[Brain]);
            patient.Knockdown = 6f;
            Notice(medic.FirstName + " разряжает дефибриллятор — " + patient.FirstName + " делает судорожный вдох!", medic);
            patient.ChangeOpinion(medic, 25f);
            return null;
        }

        // ------------------------------------------------------------ examine

        /// <summary>SS13 examine of a person: clothes, hands, restraints, injuries, bleeding, fractures, blood loss.</summary>
        public string ExamineBody(CrewMember t, CrewMember viewer)
        {
            bool self = t == viewer;
            string he = self ? "Вы" : (t.Profile != null && t.Profile.female ? "Она" : "Он");
            System.Text.StringBuilder s = new System.Text.StringBuilder();
            if (t.Husk) s.Append(UITheme.Colored("Обугленное до неузнаваемости тело (хаск).\n", UITheme.Red));
            s.Append("Это — <b>" + (self ? t.Name : VisibleName(t)) + "</b>" + (t.IsSilicon ? ", киборг." : t.Disfigured && !self ? "." : ", " + t.JobName.ToLower() + "."));
            if (!t.IsSilicon)
            {
                List<string> worn = new List<string>();
                foreach (string slot in new[] { "head", "eyes", "mask", "ears", "neck", "suit", "uniform", "gloves", "belt", "feet", "back" })
                { ItemEntity e; if (t.Worn.TryGetValue(slot, out e) && e != null) worn.Add("\n  " + UITheme.Colored(SlotName(slot), UITheme.Dim) + "  " + e.Def.name); }
                s.Append("\n" + (worn.Count > 0 ? (self ? "На вас: " : "На " + (he == "Она" ? "ней" : "нём") + ": ") + string.Join("", worn.ToArray()) : UITheme.Colored(he + (self ? " полностью раздеты." : " без одежды."), UITheme.Amber)));
                ItemEntity card = t.IdCard;
                if (card != null) s.Append("\nID-карта: " + (card.Registered ?? "без имени") + (string.IsNullOrEmpty(card.Assignment) ? "" : ", " + card.Assignment) + ".");
                for (int h = 0; h < 2; h++)
                    if (t.Hands[h] != null) s.Append("\nВ " + (h == 0 ? "правой" : "левой") + " руке: " + t.Hands[h].Def.name + ".");
            }
            if (t.Cuffed) s.Append("\n" + UITheme.Colored(he + (self ? " скованы" : " скован(а)") + " наручниками!", UITheme.Amber));
            if (t.BuckledTo >= 0) { string sk; SeatAt(t.Cell, out sk); s.Append("\n" + he + (sk == "seat" ? (self ? " сидите." : " сидит.") : sk == "optable" ? " на операционном столе." : (self ? " лежите." : " лежит."))); }
            if (t.CarriedBy != null) s.Append("\n" + UITheme.Colored(he + " на плечах у " + t.CarriedBy.FirstName + ".", UITheme.Amber));
            if (t.Carrying != null) s.Append("\n" + (self ? "Вы несёте " : he + " несёт ") + t.Carrying.FirstName + " на плечах.");
            if (!t.IsSilicon)
            {
                for (int z = 0; z < 6; z++)
                    if (t.LimbMissing[z]) s.Append("\n" + UITheme.Colored(z == 0 ? "У тела нет головы!" : "Нет конечности: " + LimbNames[z] + " — кровавый обрубок.", UITheme.Red));
                if (t.Disfigured) s.Append("\n" + UITheme.Colored("Лицо изуродовано до неузнаваемости.", UITheme.Red));
                if (t.OrganMissing[Eyes] && !t.LimbMissing[0]) s.Append("\n" + UITheme.Colored("Пустые окровавленные глазницы.", UITheme.Red));
                else if (Blind(t)) s.Append("\n" + UITheme.Colored("Глаза мутные, взгляд не фокусируется.", UITheme.Amber));
                if (t.Surgery != null) s.Append("\n" + UITheme.Colored("Идёт операция: " + t.Surgery.Def.Name.ToLower() + ", шаг " + (t.Surgery.Step + 1) + " из " + t.Surgery.Def.Steps.Length + " — " + StepName(t.Surgery.Def.Steps[t.Surgery.Step]) + ".", UITheme.Amber));
            }
            if (!t.IsSilicon && t.Profile != null)
            {
                CharacterProfile tp = t.Profile;
                if (!string.IsNullOrEmpty(tp.customSpecies)) s.Append("\n" + UITheme.Colored("Вид: " + tp.customSpecies + ".", UITheme.Dim));
                List<string> pros = new List<string>();
                for (int z = 2; z <= 5; z++) if (Prosthetic(t, z)) pros.Add(CharacterProfile.LimbNames[z - 2].ToLower() + " (" + tp.limbs[z - 2] + (ProsthesisDown(t, z) ? ", не работает" : "") + ")");
                if (pros.Count > 0) s.Append("\nПротезы: " + string.Join(", ", pros.ToArray()) + ".");
                if (!string.IsNullOrEmpty(tp.flavor) && (!t.Disfigured || self)) s.Append("\n" + UITheme.Colored(tp.flavor, new Color(0.8f, 0.82f, 0.9f)));
            }
            if (t.Dead) { s.Append("\n" + UITheme.Colored(DeathEmote(t), UITheme.Red)); return s.ToString(); }
            if (t.Critical) s.Append("\n" + UITheme.Colored(he + (self ? " без сознания" : " без сознания и едва дышит") + ".", UITheme.Red));
            else if (t.StamCrit > 0f || t.Knockdown > 0f) s.Append("\n" + he + " лежит на полу.");
            if (t.Brute > 60f) s.Append("\n" + UITheme.Colored("Тяжёлые побои: тело в кровоподтёках.", UITheme.Red));
            else if (t.Brute > 25f) s.Append("\n" + UITheme.Colored("Заметные синяки и ссадины.", UITheme.Amber));
            else if (t.Brute > 5f) s.Append("\nНесколько ссадин.");
            if (t.Burn > 40f) s.Append("\n" + UITheme.Colored("Сильные ожоги.", UITheme.Red));
            else if (t.Burn > 10f) s.Append("\n" + UITheme.Colored("Ожоги.", UITheme.Amber));
            for (int z = 0; z < 6; z++)
                if (t.Bleed[z] > 0f) s.Append("\n" + UITheme.Colored(BleedLevel(t.Bleed[z]).Substring(0, 1).ToUpper() + BleedLevel(t.Bleed[z]).Substring(1) + " кровотечение: " + ZoneName(Zones[z]) + ".", UITheme.Red));
            if (t.BrokenArm[0]) s.Append("\n" + UITheme.Colored("Правая рука неестественно согнута — перелом.", UITheme.Amber));
            if (t.BrokenArm[1]) s.Append("\n" + UITheme.Colored("Левая рука неестественно согнута — перелом.", UITheme.Amber));
            if (t.Fractured) s.Append("\n" + UITheme.Colored(self ? "Каждый вдох отдаётся болью в рёбрах." : "Дышит тяжело, держится за рёбра.", UITheme.Amber));
            if (t.BloodVolume < BloodBad) s.Append("\n" + UITheme.Colored("Кожа белая как мел, губы синие.", UITheme.Red));
            else if (t.BloodVolume < BloodOkay) s.Append("\nКожа бледная.");
            if (t.Alcohol > 60f) s.Append("\n" + (self ? "Вы сильно пьяны." : he + " еле стоит на ногах, от " + (he == "Она" ? "неё" : "него") + " разит перегаром."));
            else if (t.Alcohol > 25f) s.Append("\n" + (self ? "Вы навеселе." : "Щёки раскраснелись, пахнет спиртным."));
            if (self)
            {
                if (HeartStopped(t)) s.Append("\n" + UITheme.Colored("Сердце не бьётся!", UITheme.Red));
                else if (t.Organ[Heart] > 50f) s.Append("\n" + UITheme.Colored("Колет в груди, сердце сбивается с ритма.", UITheme.Amber));
                if (t.OrganMissing[Lungs] || t.Organ[Lungs] > 50f) s.Append("\n" + UITheme.Colored("Каждый вдох даётся с трудом, во рту привкус крови.", UITheme.Amber));
                if (t.OrganMissing[Liver] || t.Organ[Liver] > 50f) s.Append("\n" + UITheme.Colored("Тупая боль в правом боку, кожа желтеет.", UITheme.Amber));
                if (t.Organ[Brain] > 40f) s.Append("\n" + UITheme.Colored("Мысли путаются, голова раскалывается.", UITheme.Amber));
                if (t.Nausea > 50f) s.Append("\nВас мутит.");
                s.Append("\nГруппа крови: " + t.BloodType + ". Настроение: " + MoodText(t) + ".");
            }
            return s.ToString();
        }

        public static string MoodText(CrewMember c)
        {
            float m = c.Mood;
            return m > 80f ? "прекрасно" : m > 60f ? "хорошо" : m > 40f ? "нормально" : m > 25f ? "так себе" : m > 10f ? "ужасно" : "хочется умереть";
        }

        // ------------------------------------------------------------ decompression

        float vacuumTimer, windNoticeAt;

        /// <summary>Air rushing out of a tile drags people and loose things along (BM high_pressure_movements, from the
        /// pressure difference the last air cycle actually moved, not from what sleeping tiles still hold).</summary>
        void TickVacuum(float dt)
        {
            vacuumTimer -= dt;
            if (vacuumTimer > 0f) return;
            float step = 0.1f;
            vacuumTimer = step;
            foreach (CrewMember c in Crew)
            {
                if (c.IsSilicon || c.BodySprite == "mech_ripley" || c.Dead && c.GrabbedBy != null || c.InTransit) continue;
                // BM (tg) experience_pressure_difference: magboots (negate gravity) hold you against the wind, a seat belt too
                if (c.BuckledTo >= 0 || Magboots(c)) continue;
                Vector2 pull;
                float diff = PressureGradient(c.Cell, out pull);
                if (diff < 25f) continue;
                // a push, never a knockdown (tg high_pressure_movements only moves you), and never faster than half a walk:
                // you can always fight your way to the breach to patch it
                float speed = Mathf.Min(PlayerSpeed * 0.5f, diff / 40f);
                DragTo(c, c.Position + pull * speed * step);
                if (c.IsPlayer && diff > 60f && windNoticeAt < Elapsed) { windNoticeAt = Elapsed + 8f; Notice("Воздух рвётся наружу и тянет вас за собой!", c); }
            }
            if (Player == null) return;
            Int2 pc = Player.Cell;
            for (int y = pc.y - 12; y <= pc.y + 12; y++)
                for (int x = pc.x - 12; x <= pc.x + 12; x++)
                {
                    List<ItemEntity> l = ItemsAt(new Int2(x, y));
                    if (l == null || l.Count == 0) continue;
                    Vector2 pull;
                    float diff = PressureGradient(new Int2(x, y), out pull);
                    if (diff < 20f) continue;
                    foreach (ItemEntity e in l.ToArray())
                    {
                        if (e.Def.anchored || e.Def.kind == "mech") continue;
                        Vector2 to = e.Pos + pull * Mathf.Min(8f, diff / 10f) * step;
                        Int2 tc = new Int2(Mathf.FloorToInt(to.x), Mathf.FloorToInt(to.y));
                        if (tc.x != x || tc.y != y)
                        {
                            if (!Map.InBounds(tc.x, tc.y) || (Map.IsSolid(tc.x, tc.y) && !Map.IsTable(tc.x, tc.y)) || Map.EdgeBlocked(x, y, tc.x, tc.y)) continue;
                            RemoveFromCell(e);
                            e.Pos = to;
                            AddToCell(e);
                            if (ItemsChanged != null) { ItemsChanged(new Int2(x, y)); ItemsChanged(tc); }
                        }
                        else { e.Pos = to; if (ItemsChanged != null) ItemsChanged(tc); }
                    }
                }
        }

        /// <summary>Where the air rushes on a tile and how hard (kPa difference), for the wind effect.</summary>
        public float WindAt(Int2 cell, out Vector2 dir) { return PressureGradient(cell, out dir); }

        static readonly Vector2[] WindDirs = { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f) };

        float PressureGradient(Int2 cell, out Vector2 dir)
        {
            dir = Vector2.zero;
            if (!Map.InBounds(cell.x, cell.y)) return 0f;
            int i = Map.Index(cell.x, cell.y);
            if (Atmos.IsBlocked(i)) return 0f;
            int d;
            float diff = Atmos.FreshPressureDiff(i, out d);
            if (diff > 0f) dir = WindDirs[d & 3];
            return diff;
        }

        // ------------------------------------------------------------ pulling

        /// <summary>Ctrl + click: start pulling a person, a body, an item or a closet (again to let go).</summary>
        public string StartPull(CrewMember c, CrewMember person, ItemEntity item, Machine closet) { return StartPull(c, person, item, closet, -1); }

        /// <summary>Ctrl + click: start pulling a person, an item, a loose machine or a loose map object (again to let go).</summary>
        public string StartPull(CrewMember c, CrewMember person, ItemEntity item, Machine closet, int obj)
        {
            if (!HandsFree(c)) return "Вы не можете тащить.";
            Vector2 at = person != null ? person.Position : item != null ? item.Pos : closet != null ? closet.Center
                : obj >= 0 ? new Vector2(Map.File.objects[obj].x + 0.5f, Map.File.objects[obj].y + 0.5f) : c.Position;
            if (!Adjacent(c, at)) return "Слишком далеко.";
            bool same = (person != null && c.PullPerson == person) || (item != null && c.PullItem == item) || (closet != null && c.PullCloset == closet) || (obj >= 0 && c.PullObj == obj);
            StopPull(c);
            if (same) return "Вы отпускаете.";
            if (item != null && (item.Def.anchored || item.Holder != null)) return "Это не сдвинуть.";
            if (closet != null && !MachineMovable(closet)) return closet.Cls == "closet" ? "Прикручено к полу — не сдвинуть." : "Это не сдвинуть.";
            if (obj >= 0 && !ObjectMovable(obj)) return "Прикручено к полу — не сдвинуть.";
            c.PullPerson = person; c.PullItem = item; c.PullCloset = closet; c.PullObj = obj;
            BeginDrag(c);
            c.PullLastCell = c.Cell;
            c.PullVel = Vector2.zero;
            Sfx("swing", at);
            string what = person != null ? person.FirstName : item != null ? item.Def.name : closet != null ? closet.Name : (Map.File.objects[obj].name ?? "это");
            Notice(c.FirstName + " тащит " + what + ".", c);
            return null;
        }

        /// <summary>BM update_pull_movespeed: dragging a lying, unbuckled body costs PULL_PRONE_SLOWDOWN (0.6).</summary>
        public static float PullSlowdown(CrewMember c)
        {
            CrewMember t = c.PullPerson;
            return t != null && t.Lying && t.BuckledTo < 0 ? 0.6f : 0f;
        }

        public void StopPull(CrewMember c)
        {
            if (c.PullObj >= 0 || c.PullCloset != null) EndDrag(c);
            c.PullPerson = null; c.PullItem = null; c.PullCreature = null; c.PullCloset = null; c.PullObj = -1; c.HasPullTarget = false;
        }

        /// <summary>Ctrl + click on an animal or its body: pull it (again to let go). BM start_pulling works on any mob.</summary>
        public string StartPullCreature(CrewMember c, Creature cr)
        {
            if (!HandsFree(c)) return "Вы не можете тащить.";
            if ((cr.Position - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            bool same = c.PullCreature == cr;
            StopPull(c);
            if (same) return "Вы отпускаете.";
            FaunaDef d = cr.Kind == "fauna" ? FaunaOf(cr.Type) : null;
            if (d != null && d.pixelW > 64 && !cr.Dead) return "Слишком большое — не сдвинуть.";
            c.PullCreature = cr;
            c.PullVel = Vector2.zero;
            Sfx("swing", cr.Position);
            Notice(c.FirstName + " тащит " + (cr.Dead ? "тело: " : "") + cr.Name + ".", c);
            return null;
        }

        /// <summary>Weightless here: no gravity without magboots, or out in open space (pulled things keep drifting).</summary>
        bool WeightlessAt(CrewMember who, Vector2 at)
        {
            Int2 cell = Cell(at);
            return OpenSpaceCell(cell.x, cell.y) || (!Gravity && (who == null || !Magboots(who)));
        }

        /// <summary>
        /// The rope of a pull (SS14 PullingSystem: a distance joint with a max length; BM: the pulled atom follows its puller).
        /// The pulled thing keeps its own velocity: floor friction slows it, and only a taut rope drags it, at least as fast as
        /// the puller walks away plus a spring that takes up the slack. Turning around no longer snaps it behind you: it
        /// stays put until the rope tightens again. Never closer than 0.55 tiles: it does not stand inside the puller.
        /// </summary>
        static Vector2 RopeVelocity(Vector2 puller, Vector2 pullerVel, Vector2 at, Vector2 vel, float rest, float friction, float dt)
        {
            vel *= Mathf.Max(0f, 1f - friction * dt);
            Vector2 d = puller - at;
            float dist = d.magnitude;
            if (dist > rest)
            {
                Vector2 n = d / dist;
                float along = Vector2.Dot(vel, n);
                float want = Mathf.Max(Vector2.Dot(pullerVel, n), 0f) + (dist - rest) * 10f;
                if (along < want) vel += n * (want - along);
                // sideways swing is damped harder than the pull itself, so a body rounds corners instead of orbiting
                Vector2 side = vel - n * Vector2.Dot(vel, n);
                vel -= side * Mathf.Min(1f, dt * 4f);
            }
            else if (dist < 0.55f && dist > 0.001f) vel -= d / dist * (0.55f - dist) * 6f;
            if (vel.sqrMagnitude > 64f) vel = vel.normalized * 8f;
            return vel;
        }

        /// <summary>Moves a dragged person, sliding along a wall on one axis when the straight step is blocked.</summary>
        bool SlideDrag(CrewMember t, Vector2 to, ref Vector2 vel)
        {
            if (DragTo(t, to)) return true;
            Vector2 pos = t.Position;
            if (DragTo(t, new Vector2(to.x, pos.y))) { vel.y = 0f; return true; }
            if (DragTo(t, new Vector2(pos.x, to.y))) { vel.x = 0f; return true; }
            vel = Vector2.zero;
            return false;
        }

        bool ItemStepFree(Vector2 from, Vector2 to)
        {
            Int2 a = Cell(from), b = Cell(to);
            if (a == b) return true;
            if (!Map.InBounds(b.x, b.y) || (Map.IsSolid(b.x, b.y) && !Map.IsTable(b.x, b.y)) || Map.EdgeBlocked(a.x, a.y, b.x, b.y)) return false;
            DoorState dr = Map.DoorAt(b.x, b.y);
            return dr == null || dr.Open;
        }

        void TickPull(CrewMember c, float dt)
        {
            if (c.PullPerson == null && c.PullItem == null && c.PullCreature == null && c.PullCloset == null && c.PullObj < 0) return;
            if (!HandsFree(c)) { StopPull(c); return; }
            if (c.PullObj >= 0 || c.PullCloset != null) { TickDragBody(c, dt); return; }   // StationSim.Dragging: rope physics
            if (c.PullPerson != null)
            {
                CrewMember t = c.PullPerson;
                if ((t.Position - c.Position).magnitude > 2.6f) { StopPull(c); return; }
                float friction = WeightlessAt(t, t.Position) ? 0.1f : t.Lying ? 9f : 7f;
                c.PullVel = RopeVelocity(c.Position, c.Velocity, t.Position, c.PullVel, t.Lying ? 1.0f : 0.85f, friction, dt);
                if (c.PullVel.sqrMagnitude > 0.0004f) SlideDrag(t, t.Position + c.PullVel * dt, ref c.PullVel);
                if (t.Lying && c.Velocity.sqrMagnitude > 0.01f && t.BleedTotal > 0f) t.DripTimer -= dt * 2f;   // dragging a bleeding body smears it
            }
            else if (c.PullCreature != null)
            {
                Creature cr = c.PullCreature;
                if (!Creatures.Contains(cr) || (cr.Position - c.Position).magnitude > 2.6f) { StopPull(c); return; }
                float friction = WeightlessAt(null, cr.Position) ? 0.1f : cr.Dead ? 9f : 7f;
                c.PullVel = RopeVelocity(c.Position, c.Velocity, cr.Position, c.PullVel, 0.9f, friction, dt);
                if (c.PullVel.sqrMagnitude < 0.0004f) return;
                Vector2 to = cr.Position + c.PullVel * dt;
                if (!ItemStepFree(cr.Position, to))
                {
                    Vector2 tx = new Vector2(to.x, cr.Position.y), ty = new Vector2(cr.Position.x, to.y);
                    if (ItemStepFree(cr.Position, tx)) { to = tx; c.PullVel.y = 0f; }
                    else if (ItemStepFree(cr.Position, ty)) { to = ty; c.PullVel.x = 0f; }
                    else { c.PullVel = Vector2.zero; return; }
                }
                cr.Position = to;
            }
            else if (c.PullItem != null)
            {
                ItemEntity e = c.PullItem;
                if (e.Holder != null || e.Container != null || (e.Pos - c.Position).magnitude > 2.6f) { StopPull(c); return; }
                float friction = WeightlessAt(null, e.Pos) ? 0.1f : 8f;
                c.PullVel = RopeVelocity(c.Position, c.Velocity, e.Pos, c.PullVel, 0.7f, friction, dt);
                if (c.PullVel.sqrMagnitude < 0.0004f) return;
                Vector2 to = e.Pos + c.PullVel * dt;
                if (!ItemStepFree(e.Pos, to))
                {
                    Vector2 tx = new Vector2(to.x, e.Pos.y), ty = new Vector2(e.Pos.x, to.y);
                    if (ItemStepFree(e.Pos, tx)) { to = tx; c.PullVel.y = 0f; }
                    else if (ItemStepFree(e.Pos, ty)) { to = ty; c.PullVel.x = 0f; }
                    else { c.PullVel = Vector2.zero; return; }
                }
                Int2 a = Cell(e.Pos), b = Cell(to);
                RemoveFromCell(e);
                e.Pos = to;
                AddToCell(e);
                if (ItemsChanged != null) { ItemsChanged(a); if (a != b) ItemsChanged(b); }
            }
        }

        /// <summary>Slides a closet one tile; its contents (or the items on its open tile) come with it.</summary>
        public bool MoveCloset(Machine m, Int2 to)
        {
            if (!DragFree(m.Cell, to, true)) return false;   // through open airlocks, not through walls, shut doors, things or people
            Int2 from = m.Cell;
            Map.MoveObject(m.ObjIndex, to.x, to.y);
            m.X = to.x; m.Y = to.y;
            RelinkMachineAt(from);   // a vent or scrubber under it is found again
            machineAt[to.x + to.y * Map.Width] = m;
            // the renderer draws the closet from its new chunk (it vanished when dragged out of its own)
            RaiseObjectMoved(m.ObjIndex, from, to);
            if (ObjectsChanged != null) { ObjectsChanged(from); ObjectsChanged(to); }
            if (ContainerChanged != null) ContainerChanged(m);
            // the items lying in an open closet ride along
            if (m.Opened)
            {
                List<ItemEntity> riding = ItemsAt(from);
                if (riding != null)
                    foreach (ItemEntity e in new List<ItemEntity>(riding))
                    {
                        if (e.Def.anchored) continue;
                        RemoveFromCell(e);
                        e.Pos += new Vector2(to.x - from.x, to.y - from.y);
                        AddToCell(e);
                    }
                if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(to); }
            }
            if (Random01 < 0.5f) Sfx("swing", m.Center);
            return true;
        }

        // ------------------------------------------------------------ guns

        /// <summary>
        /// A shot toward a point, in any intent. Spread grows with recoil and moving and shrinks with the combat skill;
        /// energy guns use their cell (disabler 20 shots, laser 10).
        /// </summary>
        static string ImpactSprite(Projectile p) { return p.Kind == "bullet" ? "impact_bullet" : p.Kind == "laser" ? "impact_laser" : p.Kind == "kinetic" ? "kinetic_blast" : "impact_energy"; }

        public string Fire(CrewMember c, ItemEntity gun, Vector2 target)
        {
            if (gun == null || gun.Def.kind != "gun") return null;
            if (!HandsFree(c)) return "Вы не можете стрелять.";
            string kind = GunKind(gun);
            if (kind == "kinetic")
            {
                // kinetic_accelerator.dm: it recharges by itself, overheat_time 16 deciseconds (20 for the premium one)
                if (Elapsed < gun.ReadyAt) { Sfx("denied", c.Position); return gun.Def.name + ": перезаряжается."; }
                gun.ReadyAt = Elapsed + (gun.Def.type.Contains("premium") ? 2f : 1.6f);
            }
            float cost = kind == "disabler" ? 50f : kind == "laser" ? 100f : 0f;
            if (gun.Charge < cost) { Sfx("denied", c.Position); return gun.Def.name + ": батарея разряжена."; }
            if (!UseRound(c, gun)) return gun.Def.name + ": пусто. Z — извлечь магазин; магазин или патроны в другой руке + Z — зарядить.";
            gun.Charge -= cost;
            ReadyWeapon(c, gun);
            Vector2 dir = (target - c.Position);
            if (dir.sqrMagnitude < 0.01f) dir = c.AimDir;
            dir.Normalize();
            float skill = c.Job != null ? c.Job.Skill("combat") : 10f;
            float spread = Mathf.Lerp(7f, 1.5f, skill / 100f) + c.Recoil + (c.Velocity.sqrMagnitude > 0.1f ? 5f : 0f);
            float ang = Mathf.Atan2(dir.y, dir.x) + (Random01 - 0.5f) * spread * Mathf.Deg2Rad * 2f;
            Vector2 shot = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            c.Recoil = Mathf.Min(14f, c.Recoil + (kind == "bullet" ? 5f : 3f));
            c.AimDir = dir;
            c.AimTimer = 1.5f;
            c.SetFacing(dir);
            c.AttackAnim = 0.22f;
            c.AttackDir = dir;
            c.AttackRanged = true;
            Color col = kind == "disabler" ? new Color(0.35f, 0.75f, 1f) : kind == "laser" ? new Color(1f, 0.2f, 0.15f) : kind == "kinetic" ? new Color(0.75f, 0.9f, 1f) : new Color(1f, 0.9f, 0.5f);
            // /obj/item/projectile/kinetic: range 3 tiles (4 for the premium one), 40 brute (50); others fly 12
            float range = kind == "kinetic" ? (gun.Def.type.Contains("premium") ? 4f : 3f) : 12f;
            Projectiles.Add(new Projectile { Pos = c.Position + new Vector2(0f, 0.25f) + shot * 0.35f, Dir = shot, Owner = c, Kind = kind, Color = col, Speed = kind == "bullet" ? 30f : kind == "kinetic" ? 16f : 22f, Range = range,
                                             Damage = kind == "kinetic" ? (gun.Def.type.Contains("premium") ? 50f : 40f) : 0f });
            Sfx(kind == "disabler" ? "disabler" : kind == "laser" ? "laser" : kind == "kinetic" ? "kinetic_accel" : gun.Def.type.Contains("shotgun") ? "shotgun" : "gunshot", c.Position);
            Effect("spark", c.Position + new Vector2(0f, 0.25f) + shot * 0.45f, c.Position, col, 0.12f);
            Effect("muzzle", c.Position + new Vector2(0f, 0.25f) + shot * 0.5f, c.Position + new Vector2(0f, 0.25f) + shot * 1.2f, col, 0.08f);
            // BM muzzle flash (projectiles_muzzle.dmi) and the kick: shake_camera on the shooter, harder for shotguns
            Effect("proj:" + (kind == "bullet" ? "muzzle_bullet" : kind == "laser" ? "muzzle_laser" : "muzzle_stun"), c.Position + new Vector2(0f, 0.25f) + shot * 0.62f, c.Position + new Vector2(0f, 0.25f) + shot * 2f, Color.white, 0.1f);
            Shake(c.Position, kind == "bullet" ? (gun.Def.type.Contains("shotgun") ? 0.4f : 0.2f) : 0.05f);
            if (kind == "bullet")
            {
                // the spent casing jumps out to the right of the barrel and rattles on the deck (sound: Tools/gen_sounds.py)
                Vector2 side = new Vector2(shot.y, -shot.x);
                Effect("casing", c.Position + new Vector2(0f, 0.2f), c.Position + side * 0.8f - shot * 0.2f, new Color(0.85f, 0.65f, 0.25f), 2.5f);
                Sfx("casing", c.Position + side * 0.8f);
            }
            return null;
        }

        public static string GunKind(ItemEntity gun)
        {
            string t = gun.Def.type;
            if (t.StartsWith("/obj/item/gun/energy/kinetic_accelerator")) return "kinetic";
            if (t.Contains("disabler") || t.Contains("taser") || (t.Contains("e_gun") && gun.Mode == 0)) return "disabler";
            if (t.Contains("energy") || t.Contains("laser")) return "laser";
            return "bullet";
        }

        void TickProjectiles(float dt)
        {
            foreach (CrewMember c in Crew)
            {
                if (c.Recoil > 0f) c.Recoil = Mathf.Max(0f, c.Recoil - dt * 10f);
                if (c.AimTimer > 0f) c.AimTimer -= dt;
            }
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                Projectile p = Projectiles[i];
                float move = p.Speed * dt;
                bool done = false;
                for (float s = 0f; s < move && !done; s += 0.1f)
                {
                    Vector2 prev = p.Pos;
                    p.Pos += p.Dir * 0.1f;
                    p.Travelled += 0.1f;
                    Int2 a = Cell(prev), b = Cell(p.Pos);
                    DoorState door = Map.DoorAt(b.x, b.y);
                    bool wall = (Map.IsSolid(b.x, b.y) && !Map.IsTable(b.x, b.y)) || (a != b && Map.EdgeBlocked(a.x, a.y, b.x, b.y)) || (door != null && !door.Open && !door.Info.windoor);
                    if (wall)
                    {
                        Effect("spark", prev, prev, p.Color, 0.2f);
                        Effect("proj:" + ImpactSprite(p), prev, prev, Color.white, 0.25f);   // temp_visual/impact_effect
                        if (p.Kind == "kinetic") KineticStrike(p, prev, b);
                        ProjectileImpact(p, prev, b);
                        LastShot = "wall " + b.x + "," + b.y + (door != null ? " door" : "") + (Map.IsSolid(b.x, b.y) ? " solid" : "");
                        Sfx(p.Kind == "bullet" ? "genhit" : "tap", prev);
                        done = true;
                        break;
                    }
                    foreach (CrewMember t in Crew)
                    {
                        if (t == p.Owner || t.Dead || (t.Position + new Vector2(0f, 0.2f) - p.Pos).magnitude > 0.33f) continue;
                        if (t.Lying && Random01 < 0.6f) continue;   // shots fly over people on the floor
                        if (p.Beast != null) BeastShotHits(p, t); else HitByProjectile(p, t);
                        LastShot = "hit " + t.Name;
                        done = true;
                        break;
                    }
                    if (!done)
                        foreach (Creature cr in Creatures)
                        {
                            // animals, slimes and monkeys are shot too (BM: a projectile hits any mob in its way)
                            if (cr.Dead || p.Beast != null || cr.Lift > 0.5f || (cr.Position - p.Pos).magnitude > 0.38f) continue;
                            float dmg = p.Kind == "disabler" ? 6f : p.Kind == "laser" ? 20f : p.Kind == "kinetic" ? p.Damage * KineticPressureMult(Cell(cr.Position)) : 25f;
                            if (p.Kind == "kinetic") KineticStrike(p, cr.Position, Cell(cr.Position));
                            cr.Health -= dmg;
                            Effect("spark", p.Pos, p.Pos, p.Color, 0.2f);
                            Sfx(p.Kind == "bullet" ? "genhit" : "tap", p.Pos);
                            if (cr.Kind == "fauna") FaunaStruck(p.Owner, cr);
                            else if (cr.Health <= 0f) { cr.Dead = true; cr.PreyCrew = null; cr.PreyAnimal = null; }
                            LastShot = "hit " + cr.Name;
                            done = true;
                            break;
                        }
                    if (p.Travelled > p.Range) { done = true; LastShot = "range"; if (p.Kind == "kinetic") KineticStrike(p, p.Pos, Cell(p.Pos)); }   // on_range: strike_thing
                }
                if (done) Projectiles.RemoveAt(i);
            }
        }

        /// <summary>
        /// get_pressure_damage_multiplier(turf, LAVALAND_EQUIPMENT_EFFECT_PRESSURE 50 kPa, pressure_decrease 0.25): full
        /// damage at or below 50 kPa, a quarter from one atmosphere, linear between.
        /// </summary>
        public float KineticPressureMult(Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return 1f;
            float kpa = Atmos.Pressure(Map.Index(cell.x, cell.y));
            const float th = 50f, atm = 101.325f;
            if (kpa <= th) return 1f;
            if (kpa >= atm) return 0.25f;
            return Mathf.Lerp(1f, 0.25f, (kpa - th) / (atm - th));
        }

        /// <summary>kinetic.dm strike_thing: a mineral turf is drilled, and the kinetic blast bursts where it struck.</summary>
        void KineticStrike(Projectile p, Vector2 at, Int2 cell)
        {
            if (IsMineralRock(cell)) Dig(p.Owner, cell);
            Vector2 c = Map.InBounds(cell.x, cell.y) && Map.IsSolid(cell.x, cell.y) ? new Vector2(cell.x + 0.5f, cell.y + 0.5f) : at;
            Effect("proj:kinetic_blast", c, c, Color.white, 0.4f);   // temp_visual/kinetic_blast, duration 4
            Shake(c, 0.08f);
        }

        void HitByProjectile(Projectile p, CrewMember t)
        {
            CrewMember a = p.Owner;
            t.HitAnim = 0.3f;
            t.HitDir = p.Dir;
            Effect("spark", t.Position + new Vector2(0f, 0.25f), t.Position, p.Color, 0.22f);
            Effect("proj:" + ImpactSprite(p), t.Position + new Vector2(0f, 0.25f), t.Position, Color.white, 0.25f);
            string zone = a != null ? a.Zone ?? "chest" : "chest";
            if (t.BodySprite == "mech_ripley") { t.MechIntegrity -= p.Kind == "disabler" ? 0f : 20f; if (t.MechIntegrity <= 0f) ExitMech(t, true); return; }
            if (p.Kind == "kinetic")
            {
                float kd = p.Damage * KineticPressureMult(t.Cell) * (1f - ArmorOf(t, zone, 0) / 100f);   // flag BOMB, brute
                t.Brute += kd;
                HitBody(a, t, zone, kd, null, Vector2.zero);
                Pain(t, kd);
                KineticStrike(p, t.Position, t.Cell);
                Notice((a != null ? a.FirstName : "Кто-то") + " попадает кинетическим зарядом в " + t.FirstName + ".", t);
            }
            else if (p.Kind == "disabler")
            {
                DamageStamina(t, 30f);
                Sfx("taserhit", t.Position);
                Notice((a != null ? a.FirstName : "Кто-то") + " попадает из дизейблера в " + t.FirstName + ".", t);
            }
            else if (p.Kind == "laser")
            {
                t.Burn += 20f * (1f - ArmorOf(t, zone, 2) / 100f);
                HitBody(a, t, zone, 20f * (1f - ArmorOf(t, zone, 2) / 100f), null, Vector2.zero);
                Pain(t, 20f);
                Notice((a != null ? a.FirstName : "Кто-то") + " попадает лазером в " + t.FirstName + " (" + ZoneName(zone) + ").", t);
            }
            else
            {
                t.Brute += 25f * (1f - ArmorOf(t, zone, 1) / 100f);
                HitBody(a, t, zone, 25f * (1f - ArmorOf(t, zone, 1) / 100f), null, Vector2.zero);
                if (ArmorOf(t, zone, 1) < 30f) Wound(t, zone, 1.2f);
                Splatter(t, p.Dir, 5);
                Pain(t, 25f);
                Notice((a != null ? a.FirstName : "Кто-то") + " попадает пулей в " + t.FirstName + " (" + ZoneName(zone) + ").", t);
            }
            if (a == null) return;
            t.LastAttacker = a;
            t.LastAttackTime = Elapsed;
            bool lawful = IsSecurity(a) && ArrestJustified(a, t);
            t.ChangeOpinion(a, p.Kind == "disabler" && lawful ? -3f : -25f);
            if (!lawful) ReportCrime(a, CrimeKind.Assault, "стрельба в " + t.Name, p.Kind == "disabler" ? 2 : 3);
            if (!t.IsPlayer && t.CanAct && !t.Cuffed) ReactToAttack(t, a);
        }
    }
}
