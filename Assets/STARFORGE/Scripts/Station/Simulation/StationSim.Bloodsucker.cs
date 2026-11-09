using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM bloodsucker power (/datum/action/cooldown/bloodsucker, Tools/import_bloodsucker.py).</summary>
    [Serializable]
    public class BloodPowerDef
    {
        public string id, name, desc;
        public float bloodcost, cooldown, drain;
        public int range;
        public bool targeted, amToggle, amSingleUse, canBuy, warnConstant, canUseInTorpor, mustBeCapacitated, canBeImmobilized, canBeStaked, cooldownStatic;
        public bool mustBeConscious = true;
    }

    /// <summary>The numbers of the BM (Citadel) bloodsucker datum, its life tick, Feed and the round-start ruleset.</summary>
    [Serializable]
    public class BloodRules
    {
        public float regen = 0.3f, feedAmount = 15f, maxBlood = 600f, passiveDrain = 0.1f;
        public int unspent = 1;
        public float rankRegen = 0.05f, rankFeed = 2f, rankMax = 100f, rankHealth = 10f, rankCost = 0.2f, bruteMod = 0.8f, stunMod = 0.5f;
        public float frenzyEnter = 25f, frenzyExit = 250f, frenzyPerRank = 10f, finalBurn = 3f, coffinMult = 4f, nightSeconds = 900f;
        public float feedSilent = 4.5f, feedLoud = 2.5f, feedPerLevel = 0.25f, feedMin = 1.5f, feedTick = 2f, silentMult = 0.3f, noticeRange = 2f;
        public float volumeNormal = 560f, volumeSafe = 475f, volumeOkay = 336f, volumeBad = 224f, volumeSurvive = 122f, nutritionFed = 350f;
        public float weight = 6f, traitorWeight = 13f;
        public int capDenominator = 39, capOffset = 1;
        public string[] protectedJobs = new string[0];
    }

    [Serializable]
    class BloodsuckerFile
    {
        public BloodRules rules = new BloodRules();
        public BloodPowerDef[] powers = new BloodPowerDef[0];
        public string[] tutorial = new string[0];
    }

    public static class Bloodsuckers
    {
        static BloodsuckerFile data;
        /// <summary>Powers with their mechanics ported (the vassal-only, the disabled Forced Evolution and the vassal tutorial are not).</summary>
        public static readonly string[] Ported = { "feed", "masquerade", "veil", "fortitude", "cloak", "haste", "lunge", "brawn", "mesmerize", "trespass", "gohome", "tutorial" };

        static readonly Dictionary<string, string> Russian = new Dictionary<string, string>
        {
            { "feed", "Кормление" }, { "masquerade", "Маскарад" }, { "veil", "Вуаль многих лиц" }, { "fortitude", "Стойкость" },
            { "cloak", "Покров тьмы" }, { "haste", "Бессмертная скорость" }, { "lunge", "Хищный бросок" }, { "brawn", "Мощь" },
            { "mesmerize", "Гипноз" }, { "trespass", "Проникновение" }, { "gohome", "Исчезновение" }, { "tutorial", "Обратиться к инстинктам" },
            { "levelup", "Форсированная эволюция" }, { "vassal/recuperate", "Кровавое восстановление" },
        };

        static readonly Dictionary<string, string> Hints = new Dictionary<string, string>
        {
            { "feed", "Рядом с жертвой — тихо из запястья (0,3 крови за глоток); если крепко держите — быстро и жертва без сознания." },
            { "masquerade", "Изобразить живого: сердце бьётся, дыхание и крит как у смертных; регенерация останавливается." },
            { "veil", "Чужое лицо и имя, пока сила включена." },
            { "fortitude", "Урон −30…70 %, иммунитет к оглушению, бегать нельзя." },
            { "cloak", "Нельзя включить на глазах; тело становится почти прозрачным." },
            { "haste", "Рывок к точке до 15 клеток, сбивает всех на пути." },
            { "lunge", "Включите и кликните по человеку в 2–4 клетках: прыжок и сбитая с ног жертва." },
            { "brawn", "Снять наручники, вырваться из захвата или шкафа; удар, отбрасывающий цель; выбить дверь." },
            { "mesmerize", "Цель в 2 клетках, лицом к лицу: 6 с взгляда — и она замирает на 14 с." },
            { "trespass", "Туманом на две клетки — сквозь окна и двери, но не стены." },
            { "gohome", "Перед рассветом: через 10 с — в свой гроб." },
            { "tutorial", "Прислушаться к себе (обучение BlueMoon)." },
        };

        static void Load()
        {
            if (data != null) return;
            TextAsset t = Resources.Load<TextAsset>("Data/bloodsucker");
            data = t != null ? JsonUtility.FromJson<BloodsuckerFile>(t.text) : new BloodsuckerFile();
            if (t == null) Debug.LogError("STARFORGE: missing Resources/Data/bloodsucker");
        }

        public static BloodRules Rules { get { Load(); return data.rules; } }
        public static BloodPowerDef[] Powers { get { Load(); return data.powers; } }
        public static string[] Tutorial { get { Load(); return data.tutorial; } }

        public static BloodPowerDef Power(string id)
        {
            foreach (BloodPowerDef p in Powers) if (p.id == id) return p;
            return null;
        }

        public static bool IsPorted(string id) { return Array.IndexOf(Ported, id) >= 0; }

        public static string Name(string id)
        {
            string n;
            if (Russian.TryGetValue(id, out n)) return n;
            BloodPowerDef p = Power(id);
            return p != null ? p.name : id;
        }

        public static string Hint(string id) { string h; return Hints.TryGetValue(id, out h) ? h : ""; }
    }

    public class BloodPower
    {
        public BloodPowerDef Def;
        public int Level;              // level_current: every rank raises all owned powers
        public bool Active;
        public float ReadyAt;          // next_use_time
        public float Timer;            // windups (Gohome 10 s, Mesmerize 6 s, Brawn on a closet or a door 2.5 s)
        public CrewMember Target;
        public Machine Machine;
        public int Stage;
    }

    /// <summary>/datum/antagonist/bloodsucker: rank, regeneration, the lair, powers and what they are doing right now.</summary>
    public class BloodsuckerState
    {
        public float Regen, FeedAmount, MaxBlood, AdditionalRegen, TotalDrank;
        public int Level, Unspent;
        public Machine Coffin;
        public int Lair = -1;
        public readonly List<BloodPower> Powers = new List<BloodPower>();
        public bool Frenzied, FinalDeath, PendingRank;
        public float LifeTimer;
        public string VeilName;
        public float FortitudeResist = 1f;
        public float Alpha = 1f;        // Cloak of Darkness
        // Feed
        public CrewMember FeedTarget;
        public bool FeedSilent, FeedGrappled, FeedStarted, FeedNoticed, FeedWasAlive;
        public float FeedWindup, FeedTimer, FeedTaken;

        public BloodsuckerState(BloodRules r)
        {
            Regen = r.regen;
            FeedAmount = r.feedAmount;
            MaxBlood = r.maxBlood;
            Unspent = r.unspent;
        }

        public BloodPower Get(string id) { return Powers.Find(p => p.Def.id == id); }
        public bool On(string id) { BloodPower p = Get(id); return p != null && p.Active; }
        public bool Masquerade { get { return On("masquerade"); } }
        public bool Feeding { get { return FeedTarget != null && FeedStarted; } }
    }

    public partial class StationSim
    {
        /// <summary>BM /obj/effect/sunlight after BlueMoon removed the daylight: every 900 s each bloodsucker gains a rank
        /// (spent in a coffin) and those with a lair get Vanishing Act. Below zero: no bloodsuckers yet.</summary>
        public float SolTimer = -1f;
        /// <summary>A targeted power waiting for the player's click (BM ranged ability).</summary>
        public string ArmedPower;
        readonly Dictionary<Machine, CrewMember> coffinResident = new Dictionary<Machine, CrewMember>();

        public static BloodsuckerState Vamp(CrewMember c) { return c != null && c.Antag != null ? c.Antag.Vamp : null; }
        public static bool IsBloodsucker(CrewMember c) { return Vamp(c) != null && !Vamp(c).FinalDeath; }
        public static bool IsCoffin(Machine m) { return m != null && m.Cls == "closet" && m.Info != null && m.Info.type != null && m.Info.type.StartsWith("/obj/structure/closet/crate/coffin"); }
        public static bool InCoffin(CrewMember c) { return IsCoffin(c.InMachine); }

        /// <summary>Default traits of a bloodsucker (defaultTraits) as the species checks see them; Masquerade gives back breath
        /// and crit (but not while in torpor), torpor adds the pressure resistances.</summary>
        static bool BloodsuckerTrait(CrewMember c, string trait)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath) return false;
            switch (trait)
            {
                case "NOBREATH": return !v.Masquerade || c.Torpor;
                case "RESISTCOLD": case "RADIMMUNE": case "NOHUNGER": return true;
                case "RESISTLOWPRESSURE": case "RESISTHIGHPRESSURE": return c.Torpor;
            }
            return false;
        }

        // ------------------------------------------------------------ becoming one

        /// <summary>on_gain: Feed, Masquerade, Veil and the BlueMoon tutorial; brute ×0.8 and stuns ×0.5; objectives (lair, hearts, survive); the sun starts.</summary>
        public AntagState MakeBloodsucker(CrewMember c)
        {
            if (c == null || c.IsSilicon) return null;
            if (Vamp(c) != null) return c.Antag;
            BloodRules r = Bloodsuckers.Rules;
            AntagState a = c.Antag ?? new AntagState();
            a.Role = "bloodsucker";
            a.TC = 0;
            a.Vamp = new BloodsuckerState(r);
            c.Antag = a;
            foreach (string id in new[] { "feed", "masquerade", "veil", "tutorial" }) BuyPower(c, id);
            a.Objectives.Add(new AntagObjective { Kind = "lair", Text = "Создайте убежище с помощью гроба и защищайте его до конца смены." });
            int hearts = 2 + rng.Next(2);
            a.Objectives.Add(new AntagObjective { Kind = "heartthief", Amount = hearts, Text = "Украсть и держать при себе " + hearts + " сердца." });
            a.Objectives.Add(new AntagObjective { Kind = "survive", Text = "Дожить до конца смены и не быть окончательно убитым." });
            c.BloodVolume = Mathf.Min(c.BloodVolume, a.Vamp.MaxBlood);
            if (SolTimer < 0f) SolTimer = r.nightSeconds;
            if (c.IsPlayer)
            {
                Notice("<b>Вы — " + c.Name + ", потомок одного из древних вампиров!</b> Окно «Кровосос» на верхней панели: кровь, силы, ранг и задания.");
                foreach (AntagObjective o in a.Objectives) Notice("• " + o.Text);
                Notice("Говорите \",b\" на древнем языке сородичей. Ложитесь в гроб, чтобы занять логово и повышать ранг.");
            }
            if (c.Profile != null && !c.Profile.languages.Contains("vampiric")) c.Profile.languages.Add("vampiric");   // grant_language(/datum/language/vampiric)
            return a;
        }

        public BloodPower BuyPower(CrewMember c, string id)
        {
            BloodsuckerState v = Vamp(c);
            BloodPowerDef d = Bloodsuckers.Power(id);
            if (v == null || d == null || v.Get(id) != null) return null;
            BloodPower p = new BloodPower { Def = d, Level = v.Level };
            v.Powers.Add(p);
            return p;
        }

        // ------------------------------------------------------------ ranks and the lair

        /// <summary>The sun tick: rank up everyone (RankUp), Vanishing Act to those with a lair.</summary>
        void TickSol(float dt)
        {
            if (SolTimer < 0f) return;
            SolTimer -= dt;
            if (SolTimer > 0f) return;
            SolTimer = Bloodsuckers.Rules.nightSeconds;
            foreach (CrewMember c in Crew)
            {
                if (!IsBloodsucker(c) || c.Dead) continue;
                RankUp(c);
                if (Vamp(c).Coffin != null) BuyPower(c, "gohome");
            }
        }

        public void RankUp(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null) return;
            v.Unspent++;
            if (InCoffin(c)) SpendRank(c, null);
            else if (c.IsPlayer) Notice("Вы стали древнее! Ложитесь в свой гроб, чтобы сгустить кровь и стать сильнее." + (v.Unspent >= 2 ? " Гроб можно найти в часовне или собрать из досок." : ""));
        }

        /// <summary>The new powers a rank can buy (bloodsucker_can_buy and not owned).</summary>
        public List<BloodPowerDef> RankOptions(CrewMember c)
        {
            List<BloodPowerDef> list = new List<BloodPowerDef>();
            BloodsuckerState v = Vamp(c);
            if (v == null) return list;
            foreach (BloodPowerDef d in Bloodsuckers.Powers)
                if (d.canBuy && Bloodsuckers.IsPorted(d.id) && v.Get(d.id) == null) list.Add(d);
            return list;
        }

        /// <summary>SpendRank in the coffin: a new power costs 20 % of max blood; then every power levels, regen +0.05,
        /// Feed +2, max blood +100, and the next unspent rank is offered at once (BlueMoon). choice "" = not now; a bot picks.</summary>
        public string SpendRank(CrewMember c, string choice)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.Unspent <= 0) return "Нет непотраченных рангов.";
            if (!InCoffin(c)) return "Ранг тратится только в гробу.";
            BloodRules r = Bloodsuckers.Rules;
            List<BloodPowerDef> options = RankOptions(c);
            if (options.Count > 0)
            {
                if (choice == null && c.IsPlayer) { v.PendingRank = true; return null; }
                if (choice == null) choice = BotRankChoice(c, options).id;
                if (choice == "") { v.PendingRank = false; return "Вы сдерживаете сгущение крови."; }
                BloodPowerDef d = options.Find(o => o.id == choice);
                if (d == null) return "Эту силу не изучить.";
                float cost = v.MaxBlood * r.rankCost;
                if (c.BloodVolume < cost) { v.PendingRank = false; return "Нужно " + cost.ToString("0") + " крови, чтобы стать древнее."; }
                AddBlood(c, -cost);
                BuyPower(c, d.id);
                if (c.IsPlayer) Notice("Вы научились: " + Bloodsuckers.Name(d.id) + ".");
            }
            foreach (BloodPower p in v.Powers) p.Level++;   // LevelUpPowers
            v.Regen += r.rankRegen;
            v.FeedAmount += r.rankFeed;
            v.MaxBlood += r.rankMax;
            v.Level++;
            v.Unspent--;
            v.PendingRank = false;
            if (c.IsPlayer) Notice("Теперь вы кровосос ранга " + v.Level + ": сила, здоровье, кормление, регенерация и запас крови выросли, силы стали сильнее.");
            Sfx("bang", c.Position);
            if (v.Unspent > 0) return SpendRank(c, null);
            return null;
        }

        static readonly string[] BotPowerOrder = { "fortitude", "haste", "brawn", "cloak", "mesmerize", "lunge", "trespass" };

        BloodPowerDef BotRankChoice(CrewMember c, List<BloodPowerDef> options)
        {
            foreach (string id in BotPowerOrder) { BloodPowerDef d = options.Find(o => o.id == id); if (d != null) return d; }
            return options[0];
        }

        /// <summary>The coffin closes over a bloodsucker (coffin/close): claim it as the lair, torpor if hurt, spend ranks.</summary>
        void OnCoffinClosed(CrewMember c, Machine m)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || !IsCoffin(m)) return;
            CrewMember owner;
            coffinResident.TryGetValue(m, out owner);
            if (v.Coffin == null && owner == null)
            {
                v.Coffin = m;
                v.Lair = m.Area;
                coffinResident[m] = c;
                StationArea area = Map.AreaAt(m.X, m.Y);
                if (c.IsPlayer) Notice("Вы заняли " + m.Name.ToLower() + " как место бессмертного покоя. Ваше логово — " + (area != null ? area.name : "здесь") + ".");
            }
            if (HandleHealing(c, 0f)) { TorporBegin(c); if (c.IsPlayer) Notice("Вы погружаетесь в мёртвый сон торпора и будете исцеляться, пока не восстановитесь."); }
            SpendRank(c, null);
        }

        public CrewMember CoffinResident(Machine m) { CrewMember c; return m != null && coffinResident.TryGetValue(m, out c) ? c : null; }

        /// <summary>BM wood stack_recipe("coffin"): 5 planks, one per turf, on the floor in front of the builder. Looks like the
        /// map's coffins (their sprite and open sprite).</summary>
        public string BuildCoffin(CrewMember c, ItemEntity planks, out Machine made)
        {
            made = null;
            if (planks == null || planks.Amount < 5 || !IsWoodPlank(planks.Def)) return "Нужно 5 досок.";
            Int2 at = Cell(c.Position + FacingVec(c.Facing));
            if (!Map.InBounds(at.x, at.y) || Map.IsSolid(at.x, at.y) || Map.DoorAt(at.x, at.y) != null || MachineAt(at) != null)
            {
                at = c.Cell;   // facing a wall: right where they stand
                if (MachineAt(at) != null || Map.DoorAt(at.x, at.y) != null) return "Здесь не построить.";
            }
            if (Map.File.turfKind[Map.Index(at.x, at.y)] != StationFile.TurfFloor) return "Гроб ставится на пол.";
            Machine tpl = null;
            foreach (Machine k in machinesByClass("closet")) if (IsCoffin(k) && k.ObjIndex >= 0) { tpl = k; break; }
            if (tpl == null) return "Не из чего взять образец гроба.";
            StationObject to = Map.File.objects[tpl.ObjIndex];
            StationObject o = new StationObject { type = to.type, kind = to.kind, name = to.name, s = to.s, layer = to.layer, dense = false, dir = to.dir, x = at.x, y = at.y };
            int k2 = Map.AddObject(o);
            if (objIntegrity != null && objIntegrity.Length <= k2) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            StationMachine sm = new StationMachine { x = at.x, y = at.y, cls = "closet", type = tpl.Info.type, name = tpl.Info.name, obj = k2, spriteOpen = tpl.Info.spriteOpen, spriteBody = tpl.Info.spriteBody, dir = tpl.Info.dir };
            Machine m = new Machine { Cls = "closet", Type = sm.type, X = at.x, Y = at.y, Name = tpl.Name, Info = sm, ObjIndex = k2, Opened = true };
            m.Area = Map.File.area[Map.Index(at.x, at.y)];
            RegisterMachine(m);
            UseStack(c, planks, 5);
            Sfx("woodhit", c.Position);
            if (ObjectsChanged != null) ObjectsChanged(at);
            Notice(c.FirstName + " сколачивает гроб.", c);
            made = m;
            return null;
        }

        /// <summary>A free tile next to the machine that the bot can walk to (a coffin itself is solid when shut).</summary>
        bool PathNextTo(CrewMember c, Machine m)
        {
            foreach (Int2 d in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
            {
                Int2 n = new Int2(m.X + d.x, m.Y + d.y);
                if (Map.IsSolid(n.x, n.y) && Map.DoorAt(n.x, n.y) == null) continue;
                if (n == c.Cell || PathTo(c, n)) return true;
            }
            return false;
        }

        /// <summary>UnclaimCoffin: the coffin is nobody's lair any more.</summary>
        public void ReleaseCoffin(Machine m)
        {
            CrewMember c = CoffinResident(m);
            if (c == null) return;
            coffinResident.Remove(m);
            BloodsuckerState v = Vamp(c);
            if (v != null && v.Coffin == m) { v.Coffin = null; v.Lair = -1; }
        }

        // ------------------------------------------------------------ life

        void AddBlood(CrewMember c, float value)
        {
            BloodsuckerState v = Vamp(c);
            c.BloodVolume = Mathf.Clamp(c.BloodVolume + value, 0f, v != null ? v.MaxBlood : 2000f);
        }

        /// <summary>Every 2 s (BiologicalLife): the 0.1 drain while awake, healing, starving and frenzy, death and torpor.</summary>
        void TickBloodsuckers(float dt)
        {
            TickSol(dt);
            foreach (CrewMember c in Crew)
            {
                if (c.Mesmerized > 0f) c.Mesmerized -= dt;
                BloodsuckerState v = Vamp(c);
                c.NoCrit = v != null && !v.FinalDeath && !v.Masquerade;
                if (v == null || v.FinalDeath) continue;
                TickVampPowers(c, v, dt);
                v.LifeTimer += dt;
                if (v.LifeTimer < 2f) continue;
                v.LifeTimer -= 2f;
                BloodsuckerLife(c);
            }
        }

        /// <summary>One LifeTick of a bloodsucker (every 2 s).</summary>
        public void BloodsuckerLife(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath || c.Dead) return;
            BloodRules r = Bloodsuckers.Rules;
            if (VampConscious(c) && !v.Feeding) AddBlood(c, -r.passiveDrain);
            HandleHealing(c, 1f);
            HandleStarving(c, v, r);
            HandleVampDeath(c, v, r);
            if (!c.IsPlayer && !v.FinalDeath) TickBotVamp(c, v);
        }

        static bool VampConscious(CrewMember c) { return !c.Dead && !c.Torpor && !(c.Critical) && c.Stun <= 0f; }

        /// <summary>HandleHealing: regen_rate + additional_regen of brute and toxins (toxins twice), stamina and brain; in the coffin
        /// during torpor ×4 and burns too, regrowing a limb at a time; asleep ×2 and a fifth of the burns. Masquerade stops it.
        /// mult 0 only answers whether there is something to heal.</summary>
        public bool HandleHealing(CrewMember c, float mult)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.Masquerade) return false;
            BloodRules r = Bloodsuckers.Rules;
            float actual = v.Regen + v.AdditionalRegen;
            c.StaminaLoss = Mathf.Max(0f, c.StaminaLoss - (1.5f + actual * 7f * mult));
            c.Organ[Brain] = Mathf.Max(0f, c.Organ[Brain] - actual * 4f * mult);
            float costMult = 1f, fireheal = 0f;
            if (InCoffin(c) && (mult == 0f || c.Torpor))
            {
                mult *= r.coffinMult;
                fireheal = Mathf.Min(c.Burn, v.Regen);
                for (int o = 0; o < c.Organ.Length; o++) if (o != Brain) c.Organ[o] = 0f;   // CureDisabilities, regenerate_organs
                for (int z = 0; z < c.LimbMissing.Length; z++)
                {
                    if (!c.LimbMissing[z] || z == 0) continue;
                    if (c.BloodVolume < 50f * costMult + 5f) break;
                    c.LimbMissing[z] = false;                    // check_limbs: one limb a tick, back damaged
                    c.Limb[z] = 60f;
                    AddBlood(c, 50f);                            // BM adds the 50 instead of taking it
                    Sfx("splat", c.Position);
                    return true;
                }
            }
            else if (c.Torpor || c.Stun > 0f)
            {
                mult *= 2f;
                fireheal = Mathf.Min(c.Burn, v.Regen * 0.2f);
            }
            float bruteheal = Mathf.Min(c.Brute, actual), toxinheal = Mathf.Min(c.Tox, actual);
            if (bruteheal + fireheal + toxinheal <= 0f) return false;
            if (mult == 0f) return true;
            c.Brute = Mathf.Max(0f, c.Brute - bruteheal * mult);   // heal_damage stops at zero on each part
            c.Burn = Mathf.Max(0f, c.Burn - fireheal * mult);
            c.Tox = Mathf.Max(0f, c.Tox - toxinheal * mult * 2f);
            AddBlood(c, (bruteheal * -0.5f + fireheal * -1f + toxinheal * -0.2f) / mult * costMult);
            return true;
        }

        /// <summary>HandleStarving: blood is the food; frenzy below 25 + 10 × rank and out of it at 250 + 10 × rank; the higher
        /// the blood the better the extra regeneration; at zero blood the body burns.</summary>
        void HandleStarving(CrewMember c, BloodsuckerState v, BloodRules r)
        {
            c.Hunger = 0f;
            c.Thirst = 0f;
            float b = c.BloodVolume;
            if (b >= r.frenzyExit + v.Level * r.frenzyPerRank && v.Frenzied) ExitFrenzy(c, v);
            if (b < r.frenzyEnter + v.Level * r.frenzyPerRank && !v.Frenzied) EnterFrenzy(c, v);
            else if (b < r.volumeBad) v.AdditionalRegen = 0.1f;
            else if (b < r.volumeOkay) v.AdditionalRegen = 0.2f;
            else if (b < r.volumeNormal) v.AdditionalRegen = 0.3f;
            else if (b < 700f) v.AdditionalRegen = 0.4f;
            else v.AdditionalRegen = 0.5f;
            if (b <= 0f) c.Burn += v.Level;
        }

        /// <summary>HandleDeath: burns of three times the max health (100 + 10 a rank), or no heart, head or brain — final death;
        /// otherwise torpor ends once brute and toxins are healed.</summary>
        void HandleVampDeath(CrewMember c, BloodsuckerState v, BloodRules r)
        {
            float maxHealth = 100f + v.Level * r.rankHealth;
            if (c.Burn >= maxHealth * r.finalBurn || c.OrganMissing[Heart] || c.OrganMissing[Brain] || c.LimbMissing[0]) { FinalDeath(c); return; }
            float total = c.Brute + c.Burn + c.Tox;
            if (c.Torpor && (total <= 0f || (c.Tox <= 0f && c.Brute <= 0f)) && total < maxHealth) TorporEnd(c);
        }

        /// <summary>Die() for a bloodsucker: torpor instead of death (unless it is final).</summary>
        bool BloodsuckerDeath(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath) return false;
            BloodRules r = Bloodsuckers.Rules;
            if (c.Burn >= (100f + v.Level * r.rankHealth) * r.finalBurn || c.OrganMissing[Heart] || c.LimbMissing[0]) { FinalDeath(c); return true; }
            if (!c.Torpor) TorporBegin(c);
            return true;
        }

        public void TorporBegin(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || c.Torpor) return;
            c.Torpor = true;
            c.Velocity = Vector2.zero;
            ReleaseGrab(c);
            foreach (BloodPower p in v.Powers) if (p.Active && !p.Def.canUseInTorpor) Deactivate(c, p);
            if (c.IsPlayer) Notice("Ваше бессмертное тело не отпускает душу в бездну. Вы впадаете в торпор.");
        }

        public void TorporEnd(CrewMember c)
        {
            if (!c.Torpor) return;
            c.Torpor = false;
            for (int o = 0; o < c.Organ.Length; o++) c.Organ[o] = Mathf.Min(c.Organ[o], 0f);
            if (c.IsPlayer) Notice("Вы оправились от торпора.");
        }

        /// <summary>FinalDeath: everything drops; elders (rank 4+) crumble to dust, fledglings burst.</summary>
        public void FinalDeath(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath) return;
            foreach (BloodPower p in v.Powers) if (p.Active) Deactivate(c, p);
            v.FinalDeath = true;
            c.Torpor = false;
            Notice(v.Level >= 4 ? "Кожа " + c.FirstName + " сохнет и трескается, плоть и кости рассыпаются в пыль."
                                : "Кожа " + c.FirstName + " разрывается каскадом крови — от тела остаётся влажная горстка плоти.", c);
            Sfx("splat", c.Position);
            for (int i = 0; i < 6; i++) Splatter(c, RandInCircle().normalized + new Vector2(0.01f, 0f), 2);
            Die(c);
        }

        void EnterFrenzy(CrewMember c, BloodsuckerState v)
        {
            v.Frenzied = true;
            foreach (BloodPower p in v.Powers) if (p.Active && !p.Def.canUseInTorpor) Deactivate(c, p);
            if (c.Cuffed) { c.Cuffed = false; Notice(c.FirstName + " в бешенстве рвёт наручники!", c); }
            if (c.IsPlayer) Notice("<b>Кровь! Вам нужна кровь, сейчас же!</b> Вы впадаете в бешенство: быстрее бегаете, хватаете сразу крепко, но не можете говорить и пользоваться силами, кроме Кормления.");
            else Notice(c.FirstName + " выглядит лишённым сознания и диким!", c);
        }

        void ExitFrenzy(CrewMember c, BloodsuckerState v)
        {
            v.Frenzied = false;
            c.Knockdown = Mathf.Max(c.Knockdown, 2f);   // Paralyze(2 SECONDS)
            if (c.IsPlayer) Notice("Вы приходите в себя.");
        }

        /// <summary>Damage already scaled by the species: brute ×0.8 (physiology), Fortitude on brute and burns, stuns ×0.5 (none with Fortitude).</summary>
        public void BloodsuckerDamage(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath) return;
            float db = c.Brute - c.PrevBrute, df = c.Burn - c.PrevBurn, ds = c.Knockdown - c.PrevKnockdown;
            BloodRules r = Bloodsuckers.Rules;
            if (db > 0f) c.Brute = c.PrevBrute + db * r.bruteMod * v.FortitudeResist;
            if (df > 0f && v.FortitudeResist < 1f) c.Burn = c.PrevBurn + df * v.FortitudeResist;
            if (ds > 0f) c.Knockdown = v.On("fortitude") ? c.PrevKnockdown : c.PrevKnockdown + ds * r.stunMod;
        }

        /// <summary>Who can not talk right now: feeding (the mouth is busy) or in a frenzy.</summary>
        public static bool VampMuted(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            return v != null && !v.FinalDeath && (v.Frenzied || v.Feeding);
        }

        /// <summary>The name others see while the Veil of Many Faces is on.</summary>
        public static string VeilName(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            return v != null && v.On("veil") ? v.VeilName : null;
        }

        /// <summary>Cloak of Darkness: nearly invisible a few tiles away.</summary>
        public static bool Cloaked(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            return v != null && v.On("cloak") && v.Alpha < 0.5f;
        }

        // ------------------------------------------------------------ powers

        public static float PowerCooldownLeft(BloodPower p, float now) { return Mathf.Max(0f, p.ReadyAt - now); }

        /// <summary>CheckCanPayCost + CheckCanUse (+ the power's own checks): null when it may fire.</summary>
        string CanUsePower(CrewMember c, BloodPower p)
        {
            BloodsuckerState v = Vamp(c);
            if (p.ReadyAt > Elapsed) return Bloodsuckers.Name(p.Def.id) + " ещё не готова (" + (p.ReadyAt - Elapsed).ToString("0") + " с).";
            if (c.BloodVolume < p.Def.bloodcost) return "Нужно " + p.Def.bloodcost.ToString("0") + " крови.";
            if (!p.Def.canUseInTorpor && c.Torpor) return "Не в торпоре.";
            if (p.Def.mustBeConscious && (c.Dead || c.Critical && !c.NoCrit)) return "Вы без сознания.";
            if (p.Def.mustBeCapacitated && !p.Def.canBeImmobilized && (c.Stun > 0f || c.Knockdown > 0f || c.StamCrit > 0f)) return "Вы не стоите на ногах.";
            if (p.Def.warnConstant && c.BloodVolume <= 0f) return "Нет крови, чтобы поддерживать силу.";
            if (v.Frenzied && p.Def.id != "feed" && p.Def.id != "trespass") return "В бешенстве — только Кормление.";
            return null;
        }

        void PayCost(CrewMember c, BloodPower p) { c.BloodVolume = Mathf.Max(0f, c.BloodVolume - p.Def.bloodcost); }

        void StartCooldown(BloodPower p) { p.ReadyAt = Elapsed + p.Def.cooldown; }

        /// <summary>The power's button (Trigger): toggles switch off when on; targeted powers arm for the next click.</summary>
        public string UsePower(CrewMember c, string id)
        {
            BloodsuckerState v = Vamp(c);
            BloodPower p = v != null ? v.Get(id) : null;
            if (p == null) return "Нет такой силы.";
            if (p.Active) { Deactivate(c, p); return null; }
            if (c.IsPlayer && ArmedPower == id) { ArmedPower = null; return "Сила отменена."; }
            string err = CanUsePower(c, p);
            if (err != null) return err;
            switch (id)
            {
                case "feed": return StartFeed(c, p);
                case "tutorial":
                    StartCooldown(p);
                    if (c.IsPlayer) foreach (string line in Bloodsuckers.Tutorial) Notice(line.StartsWith("## ") ? "<b>" + line.Substring(3) + "</b>" : line);
                    return null;
                case "brawn":
                {
                    string free = BrawnBreakFree(c, p);
                    if (free != null) return free == "" ? null : free;
                    break;
                }
                case "gohome":
                    if (v.Coffin == null) return "Ваш гроб уничтожен.";
                    PayCost(c, p);
                    p.Active = true;
                    p.Timer = 10f;
                    p.Stage = 0;
                    Notice("Свет вокруг " + c.FirstName + " мигает…", c);
                    return null;
                case "cloak":
                    foreach (CrewMember o in Crew)
                        if (o != c && !o.Dead && o.CanAct && CanSee(o.Position, c.Position, 9f)) return "Вас видят — сначала скройтесь.";
                    break;
            }
            if (p.Def.targeted || id == "lunge")
            {
                if (id == "lunge") { PayCost(c, p); p.Active = true; c.StaminaLoss = Mathf.Max(c.StaminaLoss, 0f); }
                if (c.IsPlayer) { ArmedPower = id; return id == "lunge" ? "Кликните по человеку в 2–4 клетках." : "Выберите цель."; }
                return null;
            }
            if (p.Def.amToggle)
            {
                PayCost(c, p);
                p.Active = true;
                OnPowerOn(c, v, p);
                return null;
            }
            PayCost(c, p);
            StartCooldown(p);
            return null;
        }

        void OnPowerOn(CrewMember c, BloodsuckerState v, BloodPower p)
        {
            switch (p.Def.id)
            {
                case "veil":
                    v.VeilName = CharacterProfile.RandomName(rng, c.Profile != null ? c.Profile.species : "human", rng.Next(2) == 0);
                    Notice("Воздух вокруг " + c.FirstName + " дрожит — лицо меняется.", c);
                    break;
                case "fortitude":
                    v.FortitudeResist = Mathf.Max(0.3f, 0.7f - p.Level * 0.1f);
                    c.Walking = true;
                    if (c.Vehicle != null) Dismount(c);
                    break;
                case "masquerade":
                    if (c.IsPlayer) Notice("Сердце фальшиво бьётся в мёртвой груди. Вы снова похожи на смертного; регенерация остановлена.");
                    break;
                case "cloak":
                    v.Alpha = 1f;
                    break;
            }
        }

        public void Deactivate(CrewMember c, BloodPower p)
        {
            BloodsuckerState v = Vamp(c);
            if (p == null || !p.Active) return;
            p.Active = false;
            switch (p.Def.id)
            {
                case "feed": EndFeed(c, false); break;
                case "veil": v.VeilName = null; break;
                case "fortitude": v.FortitudeResist = 1f; c.Walking = false; break;
                case "cloak": v.Alpha = 1f; break;
            }
            if (c.IsPlayer && ArmedPower == p.Def.id) ArmedPower = null;
            StartCooldown(p);
            if (p.Def.amSingleUse) v.Powers.Remove(p);
        }

        /// <summary>Per tick: constant blood costs (Masquerade 0.1/s and Fortitude 0.25/s while awake; Cloak 0.4/s, Veil and
        /// Lunge 0.2/s), Feed, Vanishing Act, Cloak fading, Mesmerize windup, Brawn on a closet or a door.</summary>
        void TickVampPowers(CrewMember c, BloodsuckerState v, float dt)
        {
            for (int i = v.Powers.Count - 1; i >= 0; i--)
            {
                BloodPower p = v.Powers[i];
                if (!p.Active) continue;
                if (p.Def.drain > 0f && (VampConscious(c) || (p.Def.id != "masquerade" && p.Def.id != "fortitude")))
                {
                    c.BloodVolume = Mathf.Max(0f, c.BloodVolume - p.Def.drain * dt);
                    if (c.BloodVolume <= 0f && p.Def.warnConstant) { Deactivate(c, p); continue; }
                }
                switch (p.Def.id)
                {
                    case "feed": TickFeed(c, v, p, dt); break;
                    case "gohome": TickGoHome(c, v, p, dt); break;
                    case "cloak": v.Alpha = Mathf.Max(35f / 255f, v.Alpha - Mathf.Min(75f, 10f + 5f * p.Level) / 255f * dt * 2f); if (!VampConscious(c)) Deactivate(c, p); break;
                    case "fortitude": c.Walking = true; break;
                    case "mesmerize": TickMesmerize(c, p, dt); break;
                    case "brawn": TickBrawnPry(c, p, dt); break;
                }
            }
        }

        // ------------------------------------------------------------ Feed

        bool CanFeedFrom(CrewMember c, CrewMember t, bool grappled)
        {
            if (t == null || t == c || t.IsSilicon || t.BloodVolume <= 0f || t.Profile == null) return false;
            if (HasTrait(t, "NOBLOOD")) return false;
            if (!grappled && IsBloodsucker(t)) return false;
            return true;
        }

        /// <summary>FindMyTarget + ActivatePower: the grabbed one, else someone next to you (the living first).</summary>
        string StartFeed(CrewMember c, BloodPower p)
        {
            BloodsuckerState v = Vamp(c);
            BloodRules r = Bloodsuckers.Rules;
            CrewMember t = null;
            bool grappled = false;
            if (c.Grabbing != null)
            {
                if (!CanFeedFrom(c, c.Grabbing, true)) return "Из " + c.Grabbing.FirstName + " не выпить крови.";
                t = c.Grabbing;
                grappled = true;
            }
            else
            {
                List<CrewMember> alive = new List<CrewMember>(), dead = new List<CrewMember>();
                foreach (CrewMember o in Crew)
                    if ((o.Position - c.Position).magnitude <= 1.5f && CanFeedFrom(c, o, false)) (o.Dead ? dead : alive).Add(o);
                if (alive.Count == 0) alive = dead;
                if (alive.Count == 0) return "Рядом некого кормить.";
                t = alive[rng.Next(alive.Count)];
            }
            v.FeedTarget = t;
            v.FeedGrappled = grappled;
            v.FeedSilent = !grappled || c.GrabLevel <= 1;
            v.FeedWindup = Mathf.Max(r.feedMin, (v.FeedSilent ? r.feedSilent : r.feedLoud) - r.feedPerLevel * p.Level);
            v.FeedStarted = false;
            v.FeedNoticed = false;
            v.FeedTaken = 0f;
            v.FeedTimer = 0f;
            v.FeedWasAlive = !t.Dead;
            p.Active = true;
            if (c.IsPlayer) Notice(v.FeedSilent ? "Вы тихо берёте " + t.FirstName + " за запястье…" : "Вы впиваетесь в шею " + t.FirstName + "!");
            return null;
        }

        void TickFeed(CrewMember c, BloodsuckerState v, BloodPower p, float dt)
        {
            CrewMember t = v.FeedTarget;
            BloodRules r = Bloodsuckers.Rules;
            if (t == null || (t.Position - c.Position).magnitude > 1.6f || (v.FeedGrappled && c.Grabbing != t) || !VampConscious(c)) { EndFeed(c, true); return; }
            if (!v.FeedStarted)
            {
                v.FeedWindup -= dt;
                if (v.FeedWindup > 0f) return;
                v.FeedStarted = true;
                if (!v.FeedSilent)
                {
                    FeedVictimEffects(c, t, p);
                    Notice(c.FirstName + " смыкает рот на шее " + t.FirstName + "!", c);
                    ReportCrime(c, CrimeKind.Assault, "пьёт кровь " + t.Name, 3);
                }
                else
                {
                    // Only people who AREN'T the target notice: within notice_range, awake, not bloodsuckers, not silicons.
                    foreach (CrewMember o in Crew)
                    {
                        if (o == c || o == t || o.Dead || !o.CanAct || o.IsSilicon || IsBloodsucker(o)) continue;
                        if ((o.Position - c.Position).magnitude <= r.noticeRange + 0.5f && CanSee(o.Position, c.Position, r.noticeRange + 0.5f)) { v.FeedNoticed = true; break; }
                    }
                    if (c.IsPlayer) Notice(v.FeedNoticed ? "Вас заметили, пока вы пили!" : "Вы вонзаете клыки в запястье " + t.FirstName + ". Никто не заметил." + (t.Dead ? "" : " Жертва ошеломлена и не запомнит этого."));
                    if (v.FeedNoticed) ReportCrime(c, CrimeKind.Assault, "пьёт кровь из запястья " + t.Name, 2);
                }
                return;
            }
            v.FeedTimer += dt;
            if (v.FeedTimer < r.feedTick) return;
            v.FeedTimer -= r.feedTick;
            v.FeedTaken += HandleFeeding(c, t, v.FeedSilent ? r.silentMult : 1f);
            if (!v.FeedSilent) FeedVictimEffects(c, t, p);
            if (t.BloodVolume <= 0f) Deactivate(c, p);
        }

        /// <summary>HandleFeeding: min(feed_amount, their blood) × mult (silent 0.3); dead blood is worth a third.</summary>
        public float HandleFeeding(CrewMember c, CrewMember t, float mult)
        {
            BloodsuckerState v = Vamp(c);
            float taken = Mathf.Min(v.FeedAmount, t.BloodVolume) * mult;
            t.BloodVolume -= taken;
            if (t.Dead) taken /= 3f;
            AddBlood(c, taken);
            v.TotalDrank += taken;
            if (t.Chem != null && c.Chem != null && t.Chem.Total > 0f) t.Chem.TransferTo(c.Chem, 1f);   // trans_to(owner, 1)
            return taken;
        }

        /// <summary>ApplyVictimEffects: out cold for 5 s, knocked down 4 s + 0.5 s a level, a bit of stamina.</summary>
        void FeedVictimEffects(CrewMember c, CrewMember t, BloodPower p)
        {
            if (IsBloodsucker(t)) return;
            t.Stun = Mathf.Max(t.Stun, 5f);
            t.Knockdown = Mathf.Max(t.Knockdown, 4f + 0.5f * p.Level);
            t.StaminaLoss += 5f;
        }

        /// <summary>DeactivatePower: an aggressive feed torn off bleeds the victim (15 blood, a head wound, 10 brute, a scream).</summary>
        void EndFeed(CrewMember c, bool torn)
        {
            BloodsuckerState v = Vamp(c);
            CrewMember t = v.FeedTarget;
            BloodPower p = v.Get("feed");
            v.FeedTarget = null;
            if (p != null && p.Active) { p.Active = false; StartCooldown(p); }
            if (t == null) return;
            if (torn && v.FeedStarted && !v.FeedSilent)
            {
                t.BloodVolume = Mathf.Max(0f, t.BloodVolume - 15f);
                Wound(t, "head", 0.5f);
                t.Brute += 10f;
                Splatter(t, (t.Position - c.Position).normalized, 3);
                Notice("Зубы " + c.FirstName + " вырывает из горла " + t.FirstName + " — кровь брызжет во все стороны!", c);
                if (!t.Dead) Emote(t, "кричит!");
            }
            else if (c.IsPlayer && v.FeedStarted) Notice("Вы отпускаете " + t.FirstName + ".");
            v.FeedStarted = false;
        }

        // ------------------------------------------------------------ targeted powers

        /// <summary>The player's click with an armed power (InterceptClickOn → ClickWithPower).</summary>
        public string FireArmedPower(CrewMember c, Vector2 at, CrewMember who)
        {
            string id = ArmedPower;
            ArmedPower = null;
            return FirePower(c, id, at, who);
        }

        public string FirePower(CrewMember c, string id, Vector2 at, CrewMember who)
        {
            BloodsuckerState v = Vamp(c);
            BloodPower p = v != null ? v.Get(id) : null;
            if (p == null) return null;
            if (id == "lunge") return PowerLunge(c, p, who);
            string err = CanUsePower(c, p);
            if (err != null) return err;
            switch (id)
            {
                case "haste": return PowerHaste(c, p, at);
                case "brawn": return PowerBrawn(c, p, at, who);
                case "mesmerize": return PowerMesmerize(c, p, who);
                case "trespass": return PowerTrespass(c, p, at);
            }
            return null;
        }

        void Succeeded(CrewMember c, BloodPower p) { PayCost(c, p); StartCooldown(p); }

        /// <summary>Immortal Haste: a dash of up to 15 tiles; everyone you pass is knocked down for 1 s + 0.5 s a level.</summary>
        string PowerHaste(CrewMember c, BloodPower p, Vector2 at)
        {
            Int2 goal = Cell(at);
            if (goal == c.Cell) return "Не на свою клетку.";
            if ((at - c.Position).magnitude > p.Def.range + 0.5f) return "Слишком далеко.";
            if (c.GrabbedBy != null && c.GrabbedBy.GrabLevel >= 2) return "Вас держат!";
            Succeeded(c, p);
            if (c.PullPerson != null) StopPull(c);
            Vector2 pos = c.Position, dir = (new Vector2(goal.x + 0.5f, goal.y + 0.5f) - pos).normalized;
            float dist = (new Vector2(goal.x + 0.5f, goal.y + 0.5f) - pos).magnitude;
            List<CrewMember> hit = new List<CrewMember>();
            for (float s = 0.5f; s <= dist + 0.01f; s += 0.5f)
            {
                Vector2 next = pos + dir * Mathf.Min(s, dist);
                Int2 cell = Cell(next);
                if (Map.IsSolid(cell.x, cell.y) && Map.DoorAt(cell.x, cell.y) == null) break;
                DoorState d = Map.DoorAt(cell.x, cell.y);
                if (d != null && !d.Open) break;
                c.Position = next;
                foreach (CrewMember o in Crew)
                {
                    if (o == c || o.Dead || hit.Contains(o) || (o.Position - c.Position).magnitude > 1.5f) continue;
                    hit.Add(o);
                    o.Knockdown = Mathf.Max(o.Knockdown, 1f + 0.5f * p.Level);
                    Sfx("punch", o.Position);
                }
            }
            c.Path.Clear();
            c.Travelling = false;
            Notice(c.FirstName + " срывается с места с нечеловеческой скоростью!", c);
            return null;
        }

        /// <summary>Predatory Lunge (BM tackler: range 4, at least 2 tiles, 3 s knockdown, 50 stamina): leap at the person and bring them down.</summary>
        string PowerLunge(CrewMember c, BloodPower p, CrewMember t)
        {
            if (t == null || t == c || t.Dead) return "Нужно кликнуть по человеку.";
            float d = (t.Position - c.Position).magnitude;
            if (d < 1.5f || d > 4.5f) return "Прыжок — на 2–4 клетки.";
            if (!CanSee(c.Position, t.Position, 5f)) return "Не допрыгнуть.";
            c.Position = t.Position - (t.Position - c.Position).normalized * 0.9f;
            c.StaminaLoss += 50f;
            t.Knockdown = Mathf.Max(t.Knockdown, 3f);
            c.SetFacing(t.Position - c.Position);
            Sfx("swing", t.Position);
            Notice(c.FirstName + " прыгает на " + t.FirstName + " и сбивает с ног!", c);
            AfterScuffle(c, t, 2);
            Deactivate(c, p);
            return null;
        }

        /// <summary>Brawn without a target first: cuffs off, a grabber thrown off, a closet busted from inside (2.5 s). "" — done.</summary>
        string BrawnBreakFree(CrewMember c, BloodPower p)
        {
            if (c.Cuffed)
            {
                c.Cuffed = false;
                Succeeded(c, p);
                Notice(c.FirstName + " разрывает наручники!", c);
                Sfx("bang", c.Position);
                return "";
            }
            if (c.GrabbedBy != null)
            {
                CrewMember g = c.GrabbedBy;
                int pull = g.GrabLevel;
                ReleaseGrab(g);
                g.Knockdown = Mathf.Max(g.Knockdown, pull + 2f);   // pull_power * 10 + 20 ds
                Vector2 away = (g.Position - c.Position).normalized;
                Int2 to = Cell(g.Position + away * pull);
                if (!Map.IsSolid(to.x, to.y)) g.Position = new Vector2(to.x + 0.5f, to.y + 0.5f);
                Succeeded(c, p);
                Notice(c.FirstName + " отшвыривает " + g.FirstName + "!", c);
                return "";
            }
            if (c.InMachine != null && c.InMachine.Cls == "closet")
            {
                p.Active = true;
                p.Machine = c.InMachine;
                p.Timer = 2.5f;
                p.Stage = 1;
                Sfx("bang", c.Position);
                return "";
            }
            return null;
        }

        /// <summary>Brawn on a person: punch high × 1.4 + 15 brute, sometimes a knockdown, thrown back min(5, 1 + level) tiles;
        /// on a door: 2.5 s and it is forced open; on a closet: 2.5 s and it bursts.</summary>
        string PowerBrawn(CrewMember c, BloodPower p, Vector2 at, CrewMember t)
        {
            if (c.InMachine != null) return "Сначала выберитесь наружу.";
            int powerlevel = Mathf.Min(5, 1 + p.Level);
            if (t != null && t != c)
            {
                if ((t.Position - c.Position).magnitude > 1.6f) return "Слишком далеко.";
                Succeeded(c, p);
                SpeciesDef s = SpeciesOf(c);
                float hit = (s != null ? s.punchHigh : 9f) * 1.4f + 15f;
                if (rng.Next(5 + powerlevel + 1) >= 5) t.Knockdown = Mathf.Max(t.Knockdown, Mathf.Min(5, rng.Next(10, 10 * powerlevel + 1)) / 10f);
                t.Brute += hit;
                Vector2 dir = (t.Position - c.Position).normalized;
                for (int i = 0; i < powerlevel; i++)
                {
                    Int2 next = Cell(t.Position + dir);
                    if (Map.IsSolid(next.x, next.y)) { t.Brute += 3f; break; }
                    t.Position += dir;
                }
                c.AttackAnim = 0.22f;
                c.AttackDir = dir;
                t.HitAnim = 0.3f;
                t.HitDir = dir;
                Sfx("punch", t.Position);
                Notice(c.FirstName + " бьёт " + t.FirstName + " с чудовищной силой!", c);
                AfterScuffle(c, t, 3);
                return null;
            }
            Int2 cell = Cell(at);
            if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            DoorState door = Map.DoorAt(cell.x, cell.y);
            Machine closet = null;
            foreach (Machine m in machinesByClass("closet")) if (m.X == cell.x && m.Y == cell.y) { closet = m; break; }
            if (door == null && closet == null) return "Мощь — по человеку, двери или шкафу.";
            p.Active = true;
            p.Timer = 2.5f;
            p.Stage = door != null ? 2 : 3;
            p.Machine = closet;
            p.Target = null;
            p.ReadyAt = Elapsed;   // locked until it fires
            p.Machine = closet;
            prying[c] = cell;
            Notice(c.FirstName + " упирается в " + (door != null ? door.Info.name : closet.Name).ToLower() + "…", c);
            return null;
        }

        readonly Dictionary<CrewMember, Int2> prying = new Dictionary<CrewMember, Int2>();

        void TickBrawnPry(CrewMember c, BloodPower p, float dt)
        {
            p.Timer -= dt;
            if (p.Timer > 0f) return;
            p.Active = false;
            Succeeded(c, p);
            if (p.Stage == 1 && c.InMachine != null)
            {
                Machine m = c.InMachine;
                m.Locked = false;
                m.Welded = false;
                EjectOccupant(m, false);
                Notice(c.FirstName + " вышибает " + m.Name.ToLower() + " изнутри!", c);
                Sfx("bang", m.Center);
                return;
            }
            Int2 cell;
            if (!prying.TryGetValue(c, out cell)) return;
            prying.Remove(c);
            if (p.Stage == 2)
            {
                DoorState d = Map.DoorAt(cell.x, cell.y);
                if (d == null || (new Vector2(cell.x + 0.5f, cell.y + 0.5f) - c.Position).magnitude > 1.6f) return;
                c.Stun = Mathf.Max(c.Stun, 1f);
                d.Open = true;
                d.CloseTimer = 3f;
                Sfx("bang", c.Position);
                Notice(c.FirstName + " раздирает створки " + d.Info.name + "!", c);
            }
            else if (p.Stage == 3 && p.Machine != null)
            {
                p.Machine.Locked = false;
                p.Machine.Welded = false;
                if (!p.Machine.Opened) ToggleCloset(c, p.Machine);
                Sfx("bang", p.Machine.Center);
            }
        }

        static bool Facing(CrewMember a, CrewMember b)
        {
            Vector2 to = b.Position - a.Position;
            return to.sqrMagnitude < 0.01f || Vector2.Dot(FacingVec(a.Facing), to.normalized) > 0.5f;
        }

        /// <summary>Mesmerize: a conscious person in 2 tiles, you facing them and them facing you (unless lying); 6 s of the
        /// stare (both still), then they stand frozen for 13.8 s + 1.2 s a level. Pays only on success.</summary>
        string PowerMesmerize(CrewMember c, BloodPower p, CrewMember t)
        {
            if (t == null || t == c) return "Нужно выбрать человека.";
            if (IsBloodsucker(t)) return "На сородичей не действует.";
            if (t.Dead || t.Critical || t.Stun > 0f) return t.FirstName + " без сознания.";
            if (t.IsSilicon) return "У него нет глаз.";
            if ((t.Position - c.Position).magnitude > p.Def.range + 0.5f) return "Слишком далеко.";
            c.SetFacing(t.Position - c.Position);
            if (!t.Lying && !Facing(t, c)) return t.FirstName + " должен смотреть на вас.";
            p.Active = true;
            p.Target = t;
            p.Timer = 6f;
            t.Velocity = Vector2.zero;
            if (!t.IsPlayer) t.Path.Clear();
            Notice("Глаза " + c.FirstName + " вспыхивают, взгляд " + t.FirstName + " стекленеет…", c);
            return null;
        }

        void TickMesmerize(CrewMember c, BloodPower p, float dt)
        {
            CrewMember t = p.Target;
            if (t == null || t.Dead || (t.Position - c.Position).magnitude > p.Def.range + 0.7f || !VampConscious(c)) { p.Active = false; p.Target = null; StartCooldown(p); return; }
            t.Velocity = Vector2.zero;
            if (!t.IsPlayer) t.Travelling = false;
            p.Timer -= dt;
            if (p.Timer > 0f) return;
            p.Active = false;
            p.Target = null;
            Succeeded(c, p);
            float time = 13.8f + 1.2f * p.Level;
            t.Stun = Mathf.Max(t.Stun, time);
            t.Mesmerized = Mathf.Max(t.Mesmerized, time);
            t.SetFacing(c.Position - t.Position);
            Notice(t.FirstName + " застывает, как статуя.", c);
        }

        /// <summary>Trespass: two steps toward the click, through windows and doors but not walls; mist for 0.5–2 s.</summary>
        string PowerTrespass(CrewMember c, BloodPower p, Vector2 at)
        {
            Int2 goal = Cell(at), from = c.Cell;
            if (goal == from) return "Не на свою клетку.";
            for (int i = 0; i < 2; i++)
            {
                if (from != goal) from = new Int2(from.x + Math.Sign(goal.x - from.x), from.y + Math.Sign(goal.y - from.y));
                else break;
                if (!Map.InBounds(from.x, from.y) || Map.File.turfKind[Map.Index(from.x, from.y)] == StationFile.TurfWall)
                    return i == 0 ? "Стена на пути." : "Стена в месте назначения.";
            }
            Succeeded(c, p);
            float mist = Mathf.Max(0.5f, 2f - p.Level * 0.25f);
            if (c.InMachine != null) EjectOccupant(c.InMachine, false);
            if (c.GrabbedBy != null) ReleaseGrab(c.GrabbedBy);
            c.Position = new Vector2(from.x + 0.5f, from.y + 0.5f);
            c.Stun = Mathf.Max(c.Stun, mist);
            c.Path.Clear();
            Effect("anim:fx_smoke", c.Position, c.Position, new Color(0.6f, 0.1f, 0.15f), mist);
            Notice(c.FirstName + " рассыпается кровавым туманом…", c);
            return null;
        }

        /// <summary>Vanishing Act: lights flicker for 10 s, then into your coffin (seen in the light — everything is dropped).</summary>
        void TickGoHome(CrewMember c, BloodsuckerState v, BloodPower p, float dt)
        {
            p.Timer -= dt;
            if (p.Timer > 0f) return;
            p.Active = false;
            v.Powers.Remove(p);
            Machine coffin = v.Coffin;
            if (coffin == null) return;
            if (Witnessed(c, null)) foreach (ItemEntity it in new List<ItemEntity>(c.AllItems())) if (it.Holder == c) Drop(c, it);
            if (c.Cuffed) c.Cuffed = false;
            if (c.InMachine != null) EjectOccupant(c.InMachine, false);
            if (coffin.Occupant != null && coffin.Occupant != c) EjectOccupant(coffin, false);
            Effect("anim:fx_smoke", c.Position, c.Position, new Color(0.6f, 0.1f, 0.15f), 1.5f);
            c.InMachine = coffin;
            coffin.Occupant = c;
            coffin.Opened = false;
            c.Position = coffin.Center;
            c.Path.Clear();
            c.Travelling = false;
            Sfx("closet_close", coffin.Center);
            OnCoffinClosed(c, coffin);
        }

        // ------------------------------------------------------------ the bot bloodsucker

        /// <summary>Between jobs a bot bloodsucker claims a coffin, feeds when its blood runs low (sleepers and lone people,
        /// out of sight), and leaves the coffin once torpor and ranks are done.</summary>
        void TickBotVamp(CrewMember c, BloodsuckerState v)
        {
            BloodRules r = Bloodsuckers.Rules;
            if (InCoffin(c) && !c.Torpor && v.Unspent <= 0 && !v.Frenzied) { EjectOccupant(c.InMachine, false); return; }
            if (c.InMachine != null || !c.CanAct) return;
            BloodPower feed = v.Get("feed");
            if (feed != null && feed.Active)
            {
                // humane: stop before the victim faints (BM feeds on until told to stop)
                if (v.FeedTarget != null && (v.FeedTarget.BloodVolume <= r.volumeSafe && !v.Frenzied || c.BloodVolume >= v.MaxBlood - 5f)) Deactivate(c, feed);
                return;
            }
            if (v.Frenzied && c.Obj.Kind != ObjKind.Antag) { Finish(c); StartBotVampGoal(c, "feed", 60f); }
            if (c.Brute + c.Burn + c.Tox >= 60f && v.Coffin != null && c.Obj.Kind != ObjKind.Antag) { Finish(c); StartBotVampGoal(c, "coffin", 90f); }
        }

        bool ChooseBloodsucker(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            if (v == null || v.FinalDeath) return false;
            BloodRules r = Bloodsuckers.Rules;
            if (v.Frenzied || c.BloodVolume < r.volumeNormal - 120f) return StartBotVampGoal(c, "feed", 90f);
            if (v.Coffin == null && Random01 < 0.5f) return StartBotVampGoal(c, "coffin", 120f);
            if (v.Unspent > 0 && v.Coffin != null && Random01 < 0.5f) return StartBotVampGoal(c, "coffin", 120f);
            return false;
        }

        /// <summary>What a bot bloodsucker would set out to do now ("vamp_feed", "vamp_coffin") or null.</summary>
        public string BotVampChoice(CrewMember c)
        {
            if (!ChooseBloodsucker(c)) return null;
            return c.AntagGoal != null ? c.AntagGoal.Kind : null;
        }

        bool StartBotVampGoal(CrewMember c, string kind, float time)
        {
            Objective obj = new Objective { Kind = ObjKind.Antag, Text = kind == "feed" ? "ищет кого-то" : "идёт по делам", Timer = time };
            SetObjective(c, obj, CrewActivity.Working);
            c.AntagGoal = new AntagObjective { Kind = "vamp_" + kind };
            return true;
        }

        /// <summary>No coffin within reach: fetch 5 planks (a stack lying around) and knock a coffin together in the department.</summary>
        void TickBuildCoffin(CrewMember c, Objective obj, float dt)
        {
            ItemEntity planks = c.FindItem(d => IsWoodPlank(d));
            if (planks != null && planks.Amount >= 5)
            {
                c.Velocity = Vector2.zero;
                Machine made;
                if (BuildCoffin(c, planks, out made) == null) { obj.Machine = made; obj.Stage = 0; obj.Timer = Mathf.Max(obj.Timer, 20f); }
                else Finish(c);
                return;
            }
            ItemEntity best = null;
            float bd = float.MaxValue;
            foreach (ItemEntity e in Items)
            {
                if (!IsWoodPlank(e.Def) || e.Amount < 5 || e.Holder != null || e.Container != null || e.InItem != null) continue;
                float d = (e.Pos - c.Position).sqrMagnitude;
                if (d < bd) { bd = d; best = e; }
            }
            if (best == null) { Finish(c); return; }
            if ((best.Pos - c.Position).magnitude > 1.2f)
            {
                if (!c.Travelling || obj.Age > 3f) { obj.Age = 0f; if (!PathTo(c, Cell(best.Pos))) { Finish(c); return; } }
                obj.Age += dt;
                if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                return;
            }
            c.Velocity = Vector2.zero;
            if (!PickUp(c, best)) Finish(c);
        }

        CrewMember PickVictim(CrewMember c)
        {
            BloodsuckerState v = Vamp(c);
            BloodRules r = Bloodsuckers.Rules;
            CrewMember best = null;
            float bs = float.MaxValue;
            foreach (CrewMember t in Crew)
            {
                if (!CanFeedFrom(c, t, false) || t.Dead || t.IsPlayer && !v.Frenzied || t.InMachine != null) continue;
                if (t.BloodVolume <= r.volumeSafe + 20f && !v.Frenzied) continue;
                float d = (t.Position - c.Position).magnitude;
                float score = d - (t.Resting || t.Lying ? 25f : 0f) + (IsSecurity(t) ? 40f : 0f);
                if (score < bs) { bs = score; best = t; }
            }
            return best;
        }

        /// <summary>ObjKind.Antag for a bot bloodsucker: walk to the coffin and lie in it, or stalk a victim and feed when nobody watches.</summary>
        void TickVampGoal(CrewMember c, Objective obj, float dt)
        {
            BloodsuckerState v = Vamp(c);
            string kind = c.AntagGoal.Kind;
            obj.Timer -= dt;
            if (v == null || obj.Timer <= 0f) { Finish(c); return; }
            if (kind == "vamp_coffin")
            {
                Machine m = obj.Machine ?? v.Coffin;
                if (m == null && obj.Stage == 0)
                {
                    // the nearest free coffin the bot can actually reach (most sit behind chapel or maintenance access)
                    List<Machine> coffins = machinesByClass("closet").FindAll(k => IsCoffin(k) && k.Occupant == null && CoffinResident(k) == null);
                    coffins.Sort((a, b) => (a.Center - c.Position).sqrMagnitude.CompareTo((b.Center - c.Position).sqrMagnitude));
                    foreach (Machine k in coffins) if (PathNextTo(c, k)) { m = k; break; }
                    if (m == null) obj.Stage = 1;   // none: build one from planks
                }
                if (m == null) { TickBuildCoffin(c, obj, dt); return; }
                obj.Machine = m;
                if ((m.Center - c.Position).magnitude > 1.6f)   // next to it, diagonals too (PutPersonIn takes 1.9)
                {
                    if (!c.Travelling || obj.Age > 3f) { obj.Age = 0f; if (!PathNextTo(c, m)) { obj.Machine = null; if (m != v.Coffin) obj.Stage = 1; else Finish(c); return; } }
                    obj.Age += dt;
                    if (FollowPath(c, BotSpeed, dt)) c.Travelling = false;
                    return;
                }
                c.Velocity = Vector2.zero;
                if (m.Occupant != null) { Finish(c); return; }
                if (!m.Opened) ToggleCloset(c, m);
                PutPersonIn(c, c, m);
                Finish(c);
                return;
            }
            // vamp_feed
            CrewMember t = obj.Target;
            if (t == null || !CanFeedFrom(c, t, false) || t.Dead || (t.BloodVolume <= Bloodsuckers.Rules.volumeSafe && !v.Frenzied)) { t = PickVictim(c); obj.Target = t; }
            if (t == null) { Finish(c); return; }
            float dist = (t.Position - c.Position).magnitude;
            if (dist > 1.3f)
            {
                if (!c.Travelling || obj.Age > 1.5f) { obj.Age = 0f; PathTo(c, t.Cell); }
                obj.Age += dt;
                FollowPath(c, BotSpeed, dt);
                return;
            }
            c.Velocity = Vector2.zero;
            if (!v.Frenzied && Witnessed(c, t)) { obj.Timer -= dt * 2f; return; }   // not in front of others
            if (v.Frenzied && c.Grabbing != t) { Grab(c, t); Grab(c, t); }       // frenzy grabs aggressively at once
            BloodPower feed = v.Get("feed");
            if (feed == null || feed.Active || feed.ReadyAt > Elapsed) return;
            if (UsePower(c, "feed") == null) Finish(c);
        }
    }
}
