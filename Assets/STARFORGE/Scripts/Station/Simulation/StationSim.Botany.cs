using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM seed (/obj/item/seeds): what it grows and its stats (Tools/import_botany.py).</summary>
    [Serializable]
    public class SeedDef
    {
        public string type, plantname, product, sprite;
        public int lifespan, endurance, maturation, production, yield, potency, growthstages, instability, weed_rate, weed_chance;
        public ReagentAmount[] reagents = new ReagentAmount[0];   // reagents_add: id -> potency multiplier
        public string[] mutates = new string[0];
        public string[] traits = new string[0];
    }

    [Serializable] public class PlantEffect { public string target; public float k, lo, hi, c; public bool round; }
    [Serializable] public class PlantChem { public string id; public PlantEffect[] effects = new PlantEffect[0]; }
    [Serializable] public class GrownLink { public string product, seed; }
    [Serializable] public class WeedPick { public string seed; public int weight; }

    [Serializable]
    class BotanyFile
    {
        public SeedDef[] seeds = new SeedDef[0];
        public GrownLink[] grown = new GrownLink[0];
        public PlantChem[] chems = new PlantChem[0];
        public WeedPick[] weeds = new WeedPick[0];
    }

    public static class Botany
    {
        static BotanyFile data;
        static readonly Dictionary<string, SeedDef> seeds = new Dictionary<string, SeedDef>();
        static readonly Dictionary<string, string> seedOfProduct = new Dictionary<string, string>();
        static readonly Dictionary<string, PlantChem> chems = new Dictionary<string, PlantChem>();

        static BotanyFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/botany");
                data = t != null ? JsonUtility.FromJson<BotanyFile>(t.text) : new BotanyFile();
                foreach (SeedDef s in data.seeds) seeds[s.type] = s;
                foreach (GrownLink g in data.grown) seedOfProduct[g.product] = g.seed;
                foreach (PlantChem c in data.chems) chems[c.id] = c;
                return data;
            }
        }

        public static SeedDef[] Seeds { get { return Data.seeds; } }
        public static WeedPick[] Weeds { get { return Data.weeds; } }
        public static SeedDef Seed(string type) { SeedDef s; return Data != null && type != null && seeds.TryGetValue(type, out s) ? s : null; }
        public static SeedDef SeedOfProduct(string type) { string s; return Data != null && seedOfProduct.TryGetValue(type, out s) ? Seed(s) : null; }
        public static PlantChem Chem(string id) { PlantChem c; return Data != null && chems.TryGetValue(id, out c) ? c : null; }
    }

    /// <summary>A seed with its own stats: bought ones are the type's, extracted ones carry what the plant became.</summary>
    public class PlantSeed
    {
        public SeedDef Def;
        public int Lifespan, Endurance, Maturation, Production, Yield, Potency, WeedRate, WeedChance;
        public float Instability;

        public static PlantSeed Of(SeedDef d)
        {
            return new PlantSeed { Def = d, Lifespan = d.lifespan, Endurance = d.endurance, Maturation = d.maturation, Production = d.production, Yield = d.yield,
                                   Potency = d.potency, Instability = d.instability, WeedRate = d.weed_rate, WeedChance = d.weed_chance };
        }

        public PlantSeed Copy() { return (PlantSeed)MemberwiseClone(); }
        public bool Has(string trait) { return Array.IndexOf(Def.traits, trait) >= 0; }
        public string Name { get { return Def.plantname; } }
    }

    /// <summary>A hydroponics tray or soil patch (BM /obj/machinery/hydroponics).</summary>
    public class PlantTray
    {
        public PlantSeed Seed;
        public float Water = 100f, Health, Pests, Weeds, Toxic;
        public int Age, LastProduce;
        public bool Dead, Harvest, Soil;
        public float Timer;
        public readonly ReagentHolder Nutri = new ReagentHolder(20f);   // create_reagents(20), maxnutri
        public float YieldMod = 1f;
    }

    /// <summary>
    /// Hydroponics after BM: every 200 ds a tray ages its plant, applies what is in its nutrient beaker (on_hydroponics_apply
    /// of each reagent), drains a unit of it, drinks 1–6 water; dry, starved, dark, poisoned, pest- or weed-ridden plants
    /// lose health, old ones wither; instability mutates stats and species; the crop is ready after maturation plus
    /// production; weeds can take over. Harvest gives yield products with 1 + round(potency × multiplier) of each reagent.
    /// </summary>
    public partial class StationSim
    {
        public const float TrayCycleSeconds = 20f;   // cycledelay 200 ds

        void InitBotany()
        {
            foreach (Machine m in machinesByClass("hydro_tray"))
            {
                m.Plant = new PlantTray { Soil = m.Type.Contains("/soil") };
                m.Plant.Nutri.Add("/datum/reagent/plantnutriment/eznutriment", 10f, AtmosGrid.T20C);   // half filled at Initialize
                m.Plant.Timer = Random01 * TrayCycleSeconds;
            }
        }

        static int RandInt(System.Random r, int lo, int hi) { return lo <= hi ? r.Next(lo, hi + 1) : r.Next(hi, lo + 1); }
        bool Prob(float pct) { return Random01 * 100f < pct; }

        void TickBotany(float dt)
        {
            foreach (Machine m in machinesByClass("hydro_tray"))
            {
                PlantTray t = m.Plant;
                if (t == null) continue;
                t.Timer += dt;
                if (t.Timer < TrayCycleSeconds) continue;
                t.Timer -= TrayCycleSeconds;
                TrayCycleTick(m, t);
                if (m.Type.Contains("/automagic")) AutoHydro(m, t);
            }
        }

        /// <summary>hydroponics/constructable/automagic/process: dead plants are cleared, ripe ones harvested onto the floor
        /// (harvest_userless), and a plant without repeated_harvest goes with its harvest.</summary>
        void AutoHydro(Machine m, PlantTray t)
        {
            if (t.Seed == null) return;
            if (t.Dead) { t.Dead = false; t.Seed = null; return; }
            if (t.Harvest) HarvestTray(null, m);
        }

        void AdjHealth(PlantTray t, float a) { if (t.Seed != null && !t.Dead) t.Health = Mathf.Clamp(t.Health + a, 0f, t.Seed.Endurance); }
        static void AdjWater(PlantTray t, float a) { t.Water = Mathf.Clamp(t.Water + a, 0f, 100f); if (a > 0f) AdjToxic(t, -Mathf.Round(a / 4f)); }
        static void AdjToxic(PlantTray t, float a) { t.Toxic = Mathf.Clamp(t.Toxic + a, 0f, 100f); }
        static void AdjPests(PlantTray t, float a) { t.Pests = Mathf.Clamp(t.Pests + a, 0f, 10f); }
        static void AdjWeeds(PlantTray t, float a) { t.Weeds = Mathf.Clamp(t.Weeds + a, 0f, 10f); }

        /// <summary>The seed setters with BM's bounds (seeds.dm adjust_*).</summary>
        static void AdjSeed(PlantSeed s, string stat, float a)
        {
            int v = Mathf.RoundToInt(a);
            switch (stat)
            {
                case "potency": s.Potency = Mathf.Clamp(s.Potency + v, 0, 100); break;
                case "yield": if (s.Yield != -1) s.Yield = Mathf.Clamp(s.Yield + v, 0, 10); break;
                case "endurance": s.Endurance = Mathf.Clamp(s.Endurance + v, 10, 100); break;
                case "lifespan": s.Lifespan = Mathf.Clamp(s.Lifespan + v, 10, 100); break;
                case "production": s.Production = Mathf.Clamp(s.Production + v, 1, 10); break;
                case "instability": s.Instability = Mathf.Clamp(s.Instability + a, 0f, 100f); break;
                case "weed_rate": s.WeedRate = Mathf.Clamp(s.WeedRate + v, 0, 10); break;
                case "weed_chance": s.WeedChance = Mathf.Clamp(s.WeedChance + v, 0, 67); break;
            }
        }

        void MutateSeed(PlantSeed s, int life, int end, int prod, int yld, int pot, int wr, int wc, int stab)
        {
            AdjSeed(s, "lifespan", RandInt(rng, -life, life));
            AdjSeed(s, "endurance", RandInt(rng, -end, end));
            AdjSeed(s, "production", RandInt(rng, -prod, prod));
            AdjSeed(s, "yield", RandInt(rng, -yld, yld));
            AdjSeed(s, "potency", RandInt(rng, -pot, pot));
            AdjSeed(s, "instability", RandInt(rng, -stab, stab));
            AdjSeed(s, "weed_rate", RandInt(rng, -wr, wr));
            AdjSeed(s, "weed_chance", RandInt(rng, -wc, wc));
        }

        void Mutate(PlantTray t) { if (t.Seed != null) MutateSeed(t.Seed, 2, 5, 1, 2, 25, 2, 5, 3); }
        void HardMutate(PlantTray t) { if (t.Seed != null) MutateSeed(t.Seed, 4, 10, 2, 4, 50, 4, 10, 3); }

        /// <summary>BM mutatespecie: one of the mutatelist species takes over, hard-mutated and young again.</summary>
        public bool MutateSpecies(PlantTray t)
        {
            if (t.Seed == null || t.Dead || t.Seed.Def.mutates.Length == 0) return false;
            SeedDef nd = null;
            for (int i = 0; i < 6 && nd == null; i++) nd = Botany.Seed(t.Seed.Def.mutates[rng.Next(t.Seed.Def.mutates.Length)]);
            if (nd == null) return false;
            t.Seed = PlantSeed.Of(nd);
            HardMutate(t);
            t.Age = 0;
            t.Health = t.Seed.Endurance;
            t.Harvest = false;
            t.Weeds = 0f;
            return true;
        }

        /// <summary>Every reagent in the tray acts on the plant (BM apply_chemicals → on_hydroponics_apply).</summary>
        void ApplyPlantChems(PlantTray t)
        {
            foreach (ReagentAmount a in t.Nutri.List.ToArray())
            {
                PlantChem pc = Botany.Chem(a.id);
                if (pc == null || a.amount < 1f) continue;
                foreach (PlantEffect e in pc.effects)
                {
                    float v = e.k != 0f ? a.amount * e.k : e.lo != 0f || e.hi != 0f ? RandInt(rng, Mathf.RoundToInt(e.lo), Mathf.RoundToInt(e.hi)) : e.c;
                    if (e.round) v = Mathf.Round(v);
                    switch (e.target)
                    {
                        case "water": AdjWater(t, v); break;
                        case "health": AdjHealth(t, v); break;
                        case "toxic": AdjToxic(t, v); break;
                        case "pests": AdjPests(t, v); break;
                        case "weeds": AdjWeeds(t, v); break;
                        case "consume": t.Nutri.Remove(a.id, a.amount); break;
                        case "mutatespecie": MutateSpecies(t); break;
                        case "mutation_roll": if (t.Seed != null) AdjSeed(t.Seed, "instability", 5); break;
                        default: if (t.Seed != null) AdjSeed(t.Seed, e.target, v); break;
                    }
                }
            }
        }

        /// <summary>One tray cycle now (tests, admin).</summary>
        public void TrayCycle(Machine m) { if (m.Plant != null) TrayCycleTick(m, m.Plant); }

        void TrayCycleTick(Machine m, PlantTray t)
        {
            PlantSeed s = t.Seed;
            if (s != null && !t.Dead)
            {
                t.Age++;
                if (t.Age < s.Maturation) t.LastProduce = t.Age;
                // Nutrients: what is in the beaker acts, then a unit drains; none left hurts all but weeds
                ApplyPlantChems(t);
                if (t.Seed != s) return;   // a new species took the tray this cycle
                t.Nutri.RemoveAny(1f);
                if (t.Nutri.Total <= 0f && !s.Has("weed_hardy")) AdjHealth(t, -RandInt(rng, 1, 3));
                // Light: mushrooms need little, everything else needs the lights on
                bool lit = t.Soil || LightPowered(m.Area);
                if (!lit) AdjHealth(t, s.Has("fungal_metabolism") ? -1f : -2f);
                // Water: drinks 1-6; dry plants wither, a watered and fed one recovers and grows weeds
                AdjWater(t, -RandInt(rng, 1, 6));
                if (t.Water <= 10f && !s.Has("fungal_metabolism"))
                {
                    AdjHealth(t, -RandInt(rng, 0, 1));
                    if (t.Water <= 0f) AdjHealth(t, -RandInt(rng, 0, 2));
                }
                else if (t.Water > 10f && t.Nutri.Total > 0f)
                {
                    AdjHealth(t, RandInt(rng, 1, 2));
                    if (Prob(s.WeedChance)) AdjWeeds(t, s.WeedRate);
                    else if (Prob(5f)) AdjWeeds(t, 1f);
                }
                // Toxins
                if (t.Toxic >= 40f && t.Toxic < 80f) { AdjHealth(t, -1f); AdjToxic(t, -RandInt(rng, 1, 10)); }
                else if (t.Toxic >= 80f) { AdjHealth(t, -3f); AdjToxic(t, -RandInt(rng, 1, 10)); }
                // Pests and weeds
                bool carnivore = s.Has("carnivory");
                if (t.Pests >= 8f) { if (!carnivore) AdjHealth(t, -2f); else { AdjHealth(t, 2f); AdjPests(t, -1f); } }
                else if (t.Pests >= 4f) { if (!carnivore) AdjHealth(t, -1f); else { AdjHealth(t, 1f); if (Prob(50f)) AdjPests(t, -1f); } }
                else if (carnivore) { AdjHealth(t, -2f); if (Prob(5f)) AdjPests(t, -1f); }
                if (t.Weeds >= 5f && !s.Has("weed_hardy")) AdjHealth(t, -1f);
                // Instability mutates
                if (s.Instability >= 60f && Prob(s.Instability / 2f) && s.Def.mutates.Length > 0) { MutateSpecies(t); s = t.Seed; s.Instability /= 2f; }
                if (s.Instability >= 40 && Prob(s.Instability)) HardMutate(t);
                if (s.Instability >= 20 && Prob(s.Instability)) Mutate(t);
                // Health and age
                if (t.Health <= 0f) { PlantDies(t); AdjWeeds(t, 1f); }
                if (t.Age > s.Lifespan) AdjHealth(t, -RandInt(rng, 1, 5));
                if (!t.Dead && t.Age > s.Production && t.Age - t.LastProduce > s.Production && !t.Harvest)
                {
                    if (s.Yield != -1) t.Harvest = true;
                    else t.LastProduce = t.Age;
                }
                if (Prob(5f)) AdjPests(t, 1f);
            }
            else if (s == null && t.Water > 10f && t.Nutri.Total > 0f && Prob(10f)) AdjWeeds(t, 1f);
            // Weeds overrun the tray
            if (t.Weeds >= 10f && Prob(50f) && (t.Seed == null || (!t.Seed.Has("weed_hardy") && !t.Seed.Has("fungal_metabolism")))) WeedInvasion(t);
        }

        void PlantDies(PlantTray t)
        {
            t.Health = 0f;
            t.Harvest = false;
            t.Pests = 0f;
            t.LastProduce = 0;
            t.Dead = true;
        }

        /// <summary>BM weedinvasion: one of the weeds (reishi, nettle, harebell…) takes the tray.</summary>
        void WeedInvasion(PlantTray t)
        {
            int total = 0;
            foreach (WeedPick w in Botany.Weeds) total += w.weight;
            if (total == 0) return;
            int roll = rng.Next(total);
            foreach (WeedPick w in Botany.Weeds)
            {
                roll -= w.weight;
                if (roll >= 0) continue;
                SeedDef d = Botany.Seed(w.seed);
                if (d == null) return;
                Plant(t, PlantSeed.Of(d));
                t.Weeds = 0f;
                return;
            }
        }

        static void Plant(PlantTray t, PlantSeed s)
        {
            t.Seed = s;
            t.Dead = false;
            t.Harvest = false;
            t.Age = 1;
            t.LastProduce = 0;
            t.Health = s.Endurance;
        }

        public static PlantSeed SeedOfItem(ItemEntity e)
        {
            if (e == null) return null;
            if (e.Seed != null) return e.Seed;
            SeedDef d = Botany.Seed(e.Def.type);
            return d != null ? PlantSeed.Of(d) : null;
        }

        public static bool IsSeedItem(ItemDef d) { return d.type.StartsWith("/obj/item/seeds/") && Botany.Seed(d.type) != null; }

        // ------------------------------------------------------------ the tray in hand

        /// <summary>BM hydroponics attackby: seeds plant, containers water and feed (compost for food), analyzer reads, cultivator weeds, spade digs.</summary>
        public string TrayUse(CrewMember c, Machine m, ItemEntity e)
        {
            PlantTray t = m.Plant;
            if (t == null || e == null) return null;
            string type = e.Def.type;
            if (IsSeedItem(e.Def))
            {
                if (t.Seed != null) return m.Name + ": здесь уже что-то посажено.";
                PlantSeed s = SeedOfItem(e);
                Destroy(e);
                Plant(t, s);
                Sfx("rustle", m.Center);
                return "Вы сажаете " + s.Name + ".";
            }
            if (type.StartsWith("/obj/item/plant_analyzer")) return TrayReport(t, true);
            if (type.StartsWith("/obj/item/cultivator"))
            {
                if (t.Weeds <= 0f) return "Сорняков нет.";
                t.Weeds = 0f;
                Sfx("rustle", m.Center);
                return "Вы выпалываете сорняки.";
            }
            if (type.StartsWith("/obj/item/shovel/spade"))
            {
                if (t.Seed == null && t.Weeds <= 0f) return "Тут нечего выкапывать.";
                t.Seed = null; t.Dead = false; t.Harvest = false; t.Age = 0; t.Weeds = 0f;
                Sfx("rustle", m.Center);
                return "Вы выкапываете всё из " + m.Name + ".";
            }
            ReagentHolder h = e.Chem;
            if (h == null) return null;
            if (h.Total <= 0.01f) return e.Def.name + ": пусто.";
            bool compost = IsSnack(e.Def) || IsPill(e);
            if (t.Nutri.Total >= t.Nutri.Volume && h.Amount(Chem.Water) < 1f && !compost) return m.Name + ": полон.";
            float amount = compost ? h.Total : Mathf.Max(1f, e.Def.transfer);
            float water = h.Amount(Chem.Water);
            if (water >= 1f)
            {
                float w = water * Mathf.Min(1f, amount / h.Total);
                AdjWater(t, Mathf.Round(w));
                h.Remove(Chem.Water, w);
                amount -= w;
            }
            if (amount > 0f) h.TransferTo(t.Nutri, amount);
            Sfx(compost ? "rustle" : "drink", m.Center);
            if (compost)
            {
                Vector2 at = c.Position;
                Destroy(e);
                ItemDef trash = !string.IsNullOrEmpty(e.Def.trash) ? Content.Item(e.Def.trash) : null;
                if (trash != null) SpawnItem(trash, at, true);
                return "Вы закапываете " + e.Def.name + " в " + m.Name + " как компост.";
            }
            return "Вы поливаете " + m.Name + ": вода " + Mathf.RoundToInt(t.Water) + "/100, удобрения " + Mathf.RoundToInt(t.Nutri.Total) + "/20.";
        }

        /// <summary>BM attack_hand: pick the crop, clear a dead plant, or look at it.</summary>
        public string TrayHand(CrewMember c, Machine m)
        {
            PlantTray t = m.Plant;
            if (t == null) return null;
            if (t.Harvest && t.Seed != null) return HarvestTray(c, m);
            if (t.Dead && t.Seed != null)
            {
                string n = t.Seed.Name;
                t.Seed = null; t.Dead = false; t.Age = 0;
                Sfx("rustle", m.Center);
                return "Вы убираете засохшие " + n + ".";
            }
            return TrayReport(t, false);
        }

        public string TrayReport(PlantTray t, bool analyzer)
        {
            string s = "";
            if (t.Seed == null) s = "Лоток пуст.";
            else
            {
                PlantSeed p = t.Seed;
                s = p.Name + (t.Dead ? " (погибло)" : t.Harvest ? " — урожай готов" : "") + ".";
                if (analyzer)
                    s += " Возраст " + t.Age + ", здоровье " + Mathf.RoundToInt(t.Health) + "/" + p.Endurance + "; срок " + p.Lifespan + ", выносливость " + p.Endurance
                         + ", созревание " + p.Maturation + ", плодоношение " + p.Production + ", урожай " + p.Yield + ", сила " + p.Potency + ", нестабильность " + Mathf.RoundToInt(p.Instability) + ".";
            }
            s += " Вода " + Mathf.RoundToInt(t.Water) + "/100, удобрения " + Mathf.RoundToInt(t.Nutri.Total) + "/20";
            if (analyzer || t.Weeds >= 5f || t.Pests >= 5f || t.Toxic >= 40f)
                s += ", сорняки " + Mathf.RoundToInt(t.Weeds) + "/10, вредители " + Mathf.RoundToInt(t.Pests) + "/10, токсины " + Mathf.RoundToInt(t.Toxic) + "/100";
            return s + ".";
        }

        /// <summary>BM seeds/harvest: yield products at the harvester's feet, each with 1 + round(potency × multiplier) of the seed's reagents.</summary>
        public string HarvestTray(CrewMember c, Machine m)
        {
            PlantTray t = m.Plant;
            PlantSeed s = t.Seed;
            int count = s.Yield <= 0 ? 0 : t.YieldMod == 0f ? Mathf.Min(s.Yield, 1) : Mathf.RoundToInt(s.Yield * t.YieldMod);
            Vector2 at = c != null && (c.Position - m.Center).magnitude < 1.9f ? c.Position : m.Center + new Vector2(0f, -0.6f);
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                PlantSeed from = s;
                // an unstable plant may bear the fruit of a mutation (MUTATE_EARLY at 30+)
                if (s.Instability >= 30 && s.Def.mutates.Length > 0 && Prob(s.Instability / 3f))
                {
                    SeedDef md = Botany.Seed(s.Def.mutates[rng.Next(s.Def.mutates.Length)]);
                    if (md != null) { from = PlantSeed.Of(md); from.Instability = Mathf.Round(s.Instability * 0.5f); }
                }
                ItemDef pd = Content.Item(from.Def.product);
                if (pd == null) continue;
                ItemEntity p = SpawnItem(pd, at + new Vector2((i % 3 - 1) * 0.15f, (i / 3) * 0.1f), true);
                GrowProduct(p, from);
                made++;
            }
            t.Harvest = false;
            t.LastProduce = t.Age;
            string name = s.Name;
            if (!s.Has("repeated_harvest")) { t.Seed = null; t.Dead = false; }
            Sfx("rustle", m.Center);
            return made > 0 ? "Вы собираете " + made + " шт.: " + name + "." : "Ничего полезного собрать не вышло.";
        }

        /// <summary>BM prepare_result: the seed's reagents into the fresh product, and the seed goes with it (for the extractor).</summary>
        void GrowProduct(ItemEntity p, PlantSeed s)
        {
            float total = 0f;
            foreach (ReagentAmount r in s.Def.reagents) total += 1f + Mathf.Round(s.Potency * r.amount);
            p.Chem = new ReagentHolder(Mathf.Max(p.Def.volume, total, 1f));
            foreach (ReagentAmount r in s.Def.reagents) p.Chem.Add(r.id, 1f + Mathf.Round(s.Potency * r.amount), AtmosGrid.T20C);
            p.Chem.LastReaction = null;
            p.Seed = s.Copy();
        }

        // ------------------------------------------------------------ seed extractor

        /// <summary>BM seedify: a product becomes rand(1, 4) × seed_multiplier copies of its seed.</summary>
        public string ExtractSeeds(CrewMember c, ItemEntity e, Vector2 at)
        {
            PlantSeed s = e != null ? (e.Seed ?? (Botany.SeedOfProduct(e.Def.type) != null ? PlantSeed.Of(Botany.SeedOfProduct(e.Def.type)) : null)) : null;
            ItemDef sd = s != null ? Content.Item(s.Def.type) : null;
            if (sd == null) return "Из этого семян не достать.";
            int n = RandInt(rng, 1, 4);
            Destroy(e);
            for (int i = 0; i < n; i++)
            {
                ItemEntity seed = SpawnItem(sd, at + new Vector2((i - 1.5f) * 0.12f, -0.6f), true);
                seed.Seed = s.Copy();
            }
            Sfx("juicer", at);
            return "Экстрактор выдаёт " + n + " " + Plural(n, "пакетик", "пакетика", "пакетиков") + " семян: " + s.Name + ".";
        }

        // ------------------------------------------------------------ the botanist at work

        static readonly string[] StaplePlants = { "/obj/item/seeds/tomato", "/obj/item/seeds/potato", "/obj/item/seeds/wheat", "/obj/item/seeds/carrot",
                                                  "/obj/item/seeds/cabbage", "/obj/item/seeds/corn", "/obj/item/seeds/apple", "/obj/item/seeds/banana",
                                                  "/obj/item/seeds/onion", "/obj/item/seeds/soya", "/obj/item/seeds/eggplant", "/obj/item/seeds/chili" };

        /// <summary>
        /// A botanist bot looks after the trays around them (one job per call): pick the crop for the kitchen, clear the
        /// dead, sow staples, water, feed, weed and spray. Returns what was done, or null if everything is fine.
        /// </summary>
        public string TendTrays(CrewMember c)
        {
            Machine best = null;
            int bestNeed = 0;
            float bd = float.MaxValue;
            foreach (Machine m in machinesByClass("hydro_tray"))
            {
                PlantTray t = m.Plant;
                if (t == null) continue;
                float d = (m.Center - c.Position).sqrMagnitude;
                if (d > 100f) continue;
                int need = t.Harvest ? 6 : t.Dead ? 5 : t.Water < 40f ? 4 : t.Seed == null ? 3 : t.Nutri.Total < 3f ? 2 : t.Weeds >= 3f || t.Pests >= 3f ? 1 : 0;
                if (need > bestNeed || (need == bestNeed && need > 0 && d < bd)) { best = m; bestNeed = need; bd = d; }
            }
            if (best == null) return null;
            PlantTray tr = best.Plant;
            c.SetFacing(best.Center - c.Position);
            switch (bestNeed)
            {
                case 6:
                {
                    int y = tr.Seed.Yield;
                    int before = Items.Count;
                    HarvestTray(c, best);
                    // the crop goes to the kitchen (the smartfridge stock the cook draws on)
                    for (int i = Items.Count - 1; i >= before; i--) if (Kitchen.IsA(Items[i].Def.type, "/obj/item/reagent_containers/food/snacks/grown") || Items[i].Def.type.StartsWith("/obj/item/grown")) Destroy(Items[i]);
                    Produce += Mathf.Max(1, y);
                    return "собирает урожай";
                }
                case 5: tr.Seed = null; tr.Dead = false; tr.Age = 0; return "убирает засохшее растение";
                case 4: AdjWater(tr, 100f); Sfx("drink", best.Center); return "поливает растения";
                case 3:
                {
                    SeedDef d = Botany.Seed(StaplePlants[rng.Next(StaplePlants.Length)]);
                    if (d == null) return null;
                    Plant(tr, PlantSeed.Of(d));
                    return "сажает " + d.plantname;
                }
                case 2: tr.Nutri.Add("/datum/reagent/plantnutriment/eznutriment", 10f, AtmosGrid.T20C); return "подкармливает растения";
                case 1: tr.Weeds = 0f; tr.Pests = 0f; return "пропалывает и опрыскивает";
            }
            return null;
        }
    }
}
