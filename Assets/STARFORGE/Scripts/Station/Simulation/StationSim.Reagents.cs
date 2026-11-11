using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Chemistry in the world after BM: containers hold real reagents (Chemistry.cs) up to their volume and pour or are
    /// sipped in their own portion (amount_per_transfer_from_this). Sinks and tanks fill with water or fuel, containers
    /// pour into each other and react; pills and patches give everything at once, medipens and hyposprays inject,
    /// syringes inject their portion. In the body reagents metabolise every life tick (2 s, SSmobs): effects from BM's
    /// on_mob_life, overdose effects past the threshold, booze raising drunkenness, nutriment feeding.
    /// </summary>
    public partial class StationSim
    {
        public const float BloodstreamVolume = 1000f;
        const float LifeTick = 2f;   // SSmobs wait

        public static string VolumeText(ItemEntity e)
        {
            if (e.Chem == null) return "";
            if (e.Chem.Total <= 0.01f) return "Пусто (вмещает " + Mathf.RoundToInt(e.Chem.Volume) + " ед.)";
            return "Внутри: " + e.Chem.Detail() + " — " + Mathf.RoundToInt(e.Chem.Total) + " из " + Mathf.RoundToInt(e.Chem.Volume) + " ед. (по " + Mathf.RoundToInt(Mathf.Max(1f, e.Def.transfer)) + ")";
        }

        static string ReagentIdOf(string what)
        {
            if (string.IsNullOrEmpty(what)) return Chem.Water;
            if (what.StartsWith("/")) return what;
            string l = what.ToLowerInvariant();
            if (l.Contains("топлив") || l.Contains("fuel")) return Chem.Fuel;
            if (l.Contains("вод") || l.Contains("water")) return Chem.Water;
            ReagentDef d = Chem.Find(what);
            return d != null ? d.id : Chem.Water;
        }

        /// <summary>The holder of an item, made on first use (BM create_reagents).</summary>
        public static ReagentHolder HolderOf(ItemEntity e)
        {
            if (e.Chem == null && e.Def.volume > 0f) e.Chem = new ReagentHolder(e.Def.volume);
            if (e.Chem == null && IsSlimeExtract(e.Def)) e.Chem = new ReagentHolder(100f);   // BM slime_extract create_reagents(100)
            return e.Chem;
        }

        public static ReagentHolder Blood(CrewMember c)
        {
            if (c.Chem == null) c.Chem = new ReagentHolder(BloodstreamVolume) { Temperature = 310.15f };
            return c.Chem;
        }

        /// <summary>Fill a container to the brim from a sink or a tank.</summary>
        public string FillWith(ItemEntity e, string what, Vector2 at)
        {
            ReagentHolder h = HolderOf(e);
            if (h == null) return null;
            if (h.Free <= 0.01f) return e.Def.name + ": полно.";
            h.Add(ReagentIdOf(what), h.Free, AtmosGrid.T20C);
            Sfx("hiss", at);
            string fm = FoodMixtures(e);
            return e.Def.name + ": " + VolumeText(e).ToLower() + "." + (h.LastReaction != null ? " " + h.LastReaction : "") + (fm != null ? " " + fm : "");
        }

        /// <summary>Pour one portion (the source's transfer amount) from the held container into another (they may react).</summary>
        public string Pour(CrewMember c, ItemEntity from, ItemEntity to)
        {
            ReagentHolder a = HolderOf(from), b = HolderOf(to);
            if (a == null || b == null || from == to) return null;
            if (a.Total <= 0.01f) return from.Def.name + ": пусто.";
            if (b.Free <= 0.01f) return to.Def.name + ": полно.";
            b.LastReaction = null;
            float moved = a.TransferTo(b, Mathf.Max(1f, from.Def.transfer));
            Sfx("drink", c.Position);
            if (IsSlimeExtract(to.Def)) { string sx = SlimeExtractReact(c, to); if (sx != null) return sx; }
            string s = "Вы переливаете " + moved.ToString("0.#") + " ед. в " + to.Def.name + " (" + Mathf.RoundToInt(b.Total) + "/" + Mathf.RoundToInt(b.Volume) + ").";
            string fm = IsSnack(to.Def) ? null : FoodMixtures(to);
            if (fm != null) s += " " + fm;
            return b.LastReaction != null ? s + " " + b.LastReaction : s;
        }

        /// <summary>A thrown or dropped open container splashes out what is inside (BM SplashReagents).</summary>
        public void Splash(ItemEntity e, Vector2 at)
        {
            if (e.Chem == null || e.Chem.Total <= 0.01f || e.Def.type.Contains("/drinks/bottle") || e.Def.type.Contains("/pill") || e.Def.type.Contains("syringe") || e.Def.type.Contains("hypospray")) return;
            e.Chem.Clear();
            AddMess(Cell(at), "fx_bm_drip1");
            Sfx("drink", at);
        }

        // ------------------------------------------------------------ medicine: pills, patches, pens, syringes

        public static bool IsPill(ItemEntity e) { return e.Def.type.StartsWith("/obj/item/reagent_containers/pill"); }
        public static bool IsInjector(ItemEntity e) { string t = e.Def.type; return t.StartsWith("/obj/item/reagent_containers/hypospray") || t.StartsWith("/obj/item/reagent_containers/syringe"); }

        /// <summary>Pill swallowed, patch stuck on, medipen or hypospray jabbed, syringe pushed (on yourself or someone next to you).</summary>
        public string Medicate(CrewMember user, CrewMember patient, ItemEntity e)
        {
            ReagentHolder h = e.Chem;
            if (h == null || h.Total <= 0.01f) return e.Def.name + ": пусто.";
            if (patient != user && (user.Position - patient.Position).magnitude > 1.8f) return "Слишком далеко.";
            ReagentHolder blood = Blood(patient);
            string t = e.Def.type;
            float amount = IsPill(e) || t.Contains("medipen") ? h.Total : Mathf.Max(1f, e.Def.transfer);
            float moved = h.TransferTo(blood, amount);
            string who = patient == user ? "" : " " + patient.FirstName;
            string verb = t.Contains("/patch") ? "наклеивает пластырь" + who : IsPill(e) ? (patient == user ? "глотает таблетку" : "даёт таблетку" + who)
                        : t.Contains("syringe") ? "вкалывает шприц" + who : "делает укол" + who;
            Emote(user, verb + ".");
            Sfx(IsPill(e) ? "eat" : "tap", patient.Position);
            if (IsPill(e) || t.Contains("medipen") && h.Total <= 0.01f && t.Contains("/pill")) Destroy(e);
            else if (IsPill(e)) Destroy(e);
            if (patient != user) { user.ChangeOpinion(patient, 1f); patient.ChangeOpinion(user, 4f); }
            return moved > 0f ? null : "Не получилось.";
        }

        // ------------------------------------------------------------ metabolism

        /// <summary>Every 2 s of life: each reagent in the blood acts and is used up (BM metabolize / on_mob_life).</summary>
        void TickMetabolism(CrewMember c, float dt)
        {
            if (c.Chem == null || c.Chem.List.Count == 0 || c.IsSilicon) return;
            c.LifeTimer += dt;
            if (c.LifeTimer < LifeTick) return;
            c.LifeTimer -= LifeTick;
            bool liver = !c.OrganMissing[Liver];
            bool toxinLover = HasTrait(c, "TOXINLOVER");   // BM slimepeople: toxins heal them, anti-toxins hurt
            foreach (ReagentAmount a in c.Chem.List.ToArray())
            {
                ReagentDef d = Chem.Get(a.id);
                if (d == null) { c.Chem.Remove(a.id, a.amount); continue; }
                if (c.Dead) continue;
                foreach (ReagentEffect fx in d.effects) Apply(c, fx, toxinLover);
                if (d.od > 0f && a.amount >= d.od) foreach (ReagentEffect fx in d.odEffects) Apply(c, fx, toxinLover);
                if (d.booze > 0f) c.Alcohol += Mathf.Sqrt(a.amount) * d.booze * 0.005f * 0.5f * LifeTick;   // BM: sqrt(volume) * boozepwr * ALCOHOL_RATE * REM * delta_time
                if (d.nutri > 0f) c.Hunger = Mathf.Max(0f, c.Hunger - d.nutri * 0.5f * 0.25f);
                if (d.id.StartsWith("/datum/reagent/consumable") || d.id == Chem.Water) c.Thirst = Mathf.Max(0f, c.Thirst - 0.6f);
                c.Chem.Remove(a.id, d.metab * (liver ? 1f : 0.5f));
            }
        }

        static void Apply(CrewMember c, ReagentEffect fx, bool toxinLover)
        {
            float v = fx.v;
            if (toxinLover && fx.s == "tox") v = -v;
            switch (fx.s)
            {
                case "brute": c.Brute = Mathf.Max(0f, c.Brute + v); break;
                case "burn": c.Burn = Mathf.Max(0f, c.Burn + v); break;
                case "tox": c.Tox = Mathf.Max(0f, c.Tox + v); break;
                case "oxy": c.Oxy = Mathf.Max(0f, c.Oxy + v); break;
                case "stamina": c.StaminaLoss = Mathf.Clamp(c.StaminaLoss + v, 0f, 120f); break;
                case "organ_brain": c.Organ[Brain] = Mathf.Clamp(c.Organ[Brain] + v, 0f, 100f); break;
                case "organ_heart": c.Organ[Heart] = Mathf.Clamp(c.Organ[Heart] + v, 0f, 100f); break;
                case "organ_liver": c.Organ[Liver] = Mathf.Clamp(c.Organ[Liver] + v, 0f, 100f); break;
                case "organ_lungs": c.Organ[Lungs] = Mathf.Clamp(c.Organ[Lungs] + v, 0f, 100f); break;
                case "organ_stomach": c.Organ[Stomach] = Mathf.Clamp(c.Organ[Stomach] + v, 0f, 100f); break;
                case "organ_eyes": c.Organ[Eyes] = Mathf.Clamp(c.Organ[Eyes] + v, 0f, 100f); break;
                case "sleep": case "stun": if (v > 0f) c.Knockdown = Mathf.Max(c.Knockdown, v / 10f); else c.Knockdown = Mathf.Max(0f, c.Knockdown + v / 10f); break;
                case "losebreath": c.Oxy = Mathf.Max(0f, c.Oxy + v); break;
                case "nutrition": c.Hunger = Mathf.Clamp(c.Hunger - v * 0.1f, 0f, 100f); break;
                case "blood": c.BloodVolume = Mathf.Clamp(c.BloodVolume + v, 0f, 600f); break;
                case "nausea": c.Nausea = Mathf.Clamp(c.Nausea + v, 0f, 100f); break;
                case "dizzy": case "slur": case "drugged": case "hallucinate": c.Alcohol = Mathf.Max(0f, c.Alcohol + v * 0.02f); break;
                case "drowsy": if (v > 0f) c.StaminaLoss = Mathf.Min(120f, c.StaminaLoss + v * 0.5f); break;
            }
        }
    }
}
