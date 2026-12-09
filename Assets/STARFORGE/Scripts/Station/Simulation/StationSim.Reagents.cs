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
            WetFromReagents(Cell(at), e.Chem.Amount(Chem.Water), e.Chem.Amount("/datum/reagent/lube"));
            SpillHolder(Cell(at), e.Chem);   // it stays on the floor as liquid and runs (StationSim.Liquids)
            e.Chem.Clear();
            AddMess(Cell(at), "fx_bm_drip1");
            Sfx("drink", at);
        }

        // ------------------------------------------------------------ medicine: pills, patches, pens, syringes

        public static bool IsPill(ItemEntity e) { return e.Def.type.StartsWith("/obj/item/reagent_containers/pill"); }
        public static bool IsInjector(ItemEntity e) { string t = e.Def.type; return t.StartsWith("/obj/item/reagent_containers/hypospray") || t.StartsWith("/obj/item/reagent_containers/syringe") || t.StartsWith(HypoMk2); }

        /// <summary>Pill swallowed, patch stuck on, medipen or hypospray jabbed, syringe pushed (on yourself or someone next to you).</summary>
        public string Medicate(CrewMember user, CrewMember patient, ItemEntity e)
        {
            ReagentHolder h = e.Chem;
            if (h == null || h.Total <= 0.01f) return e.Def.name + ": пусто.";
            if (patient != user && (user.Position - patient.Position).magnitude > 1.8f) return "Слишком далеко.";
            ReagentHolder blood = Blood(patient);
            string t = e.Def.type;
            float amount = IsPill(e) || t.Contains("medipen") ? h.Total : IsHypoMk2(e.Def) ? HypoMk2Dose(e) : Mathf.Max(1f, e.Def.transfer);
            float blood0 = blood.Amount(Chem.Blood);
            string revive = null;
            if (patient.Dead && IsPill(e) && h.Amount(StrangeReagent) > 0f) revive = StrangeReagentDose(patient, h.Amount(StrangeReagent));   // BM: a carbon takes it by INGEST
            float moved = h.TransferTo(blood, amount);
            SynthfleshUnhusk(patient);
            if (revive != null) Notice(revive, patient);
            if (IsInjector(e) && blood.Amount(Chem.Blood) > blood0) BloodInjected(patient, blood.Amount(Chem.Blood) - blood0);   // BM blood reaction_mob, INJECT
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
                if (d.id == Chem.Blood) BloodOnMobLife(c);
                GeneticReagentLife(c, d.id);   // mutadone, potassium iodide, pentetic acid (StationSim.Mutations)
                SleepReagentLife(c, d.id, a.amount, d.od);   // chloral hydrate, fake beer, a morphine overdose (StationSim.Dreams)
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
                case "sleep": if (v > 0f) c.Sleeping = Mathf.Max(c.Sleeping, v / 10f); else c.Sleeping = Mathf.Max(0f, c.Sleeping + v / 10f); break;   // AdjustSleeping (StationSim.Dreams)
                case "stun": if (v > 0f) c.Knockdown = Mathf.Max(c.Knockdown, v / 10f); else c.Knockdown = Mathf.Max(0f, c.Knockdown + v / 10f); break;
                case "losebreath": c.Oxy = Mathf.Max(0f, c.Oxy + v); break;
                case "nutrition": c.Hunger = Mathf.Clamp(c.Hunger - v * 0.1f, 0f, 100f); break;
                case "blood": c.BloodVolume = Mathf.Clamp(c.BloodVolume + v, 0f, 600f); break;
                case "nausea": c.Nausea = Mathf.Clamp(c.Nausea + v, 0f, 100f); break;
                case "hallucinate": Hallucinate(c, v * 0.5f); break;
                case "dizzy": case "slur": case "drugged": c.Alcohol = Mathf.Max(0f, c.Alcohol + v * 0.02f); break;
                case "drowsy": if (v > 0f) c.StaminaLoss = Mathf.Min(120f, c.StaminaLoss + v * 0.5f); break;
            }
        }
    
        bool chemHooked;

        /// <summary>BM on_reaction for the effect reactions (recipes/pyrotechnics.dm): an explosion of dyn_explosion size
        /// (modifier + units / strengthdiv; range = sqrt(2 * power)), a flash (flash_powder: stun and blind around), smoke
        /// (smoke_powder: a cloud carrying the mix), a bang (sonic_powder), fire (phlogiston, napalm), cold, an EMP, a push
        /// (sorium) or a pull (liquid dark matter), foam.</summary>
        void HookChemistry()
        {
            if (chemHooked) return;
            chemHooked = true;
            ReagentHolder.ReactionEffect = (h, r, mult) =>
            {
                Vector2 at;
                if (!HolderPosition(h, out at)) return;
                ChemEffect(r, mult, at);
            };
        }

        /// <summary>How many chemical effects went off (tests).</summary>
        public int ChemEffects;

        public void ChemEffect(ReactionDef r, float mult, Vector2 at)
        {
            Int2 cell = Cell(at);
            ChemEffects++;
            if (r.effect != null && r.effect.StartsWith("anomaly:")) { ReactionAnomaly(r.effect.Substring(8), at); return; }
            switch (r.effect)
            {
                case "explosion":
                    {
                        float power = r.modifier + Mathf.Round(mult / Mathf.Max(0.1f, r.strengthdiv));
                        if (power <= 0f) return;
                        int range = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(2f * power)));
                        Notice("Раствор взрывается!");
                        Explosion(at, Mathf.Min(range, 12), Mathf.Clamp01(0.3f + range * 0.08f), false, null);
                        break;
                    }
                case "flash":
                    Flashbang(at, Mathf.Clamp(Mathf.RoundToInt(mult / 10f) + 1, 1, 7), null);
                    break;
                case "bang":
                    Flashbang(at, Mathf.Clamp(Mathf.RoundToInt(mult / 12f) + 1, 1, 6), null);
                    break;
                case "smoke":
                    MakeSmoke(at, Mathf.Clamp(1.5f + mult / 15f, 1.5f, 6f), 12f, new Color(0.75f, 0.75f, 0.8f, 0.8f));
                    break;
                case "fire":
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!Map.InBounds(cell.x + dx, cell.y + dy)) continue;
                            int i = Map.Index(cell.x + dx, cell.y + dy);
                            Atmos.AddGas(i, 5f + mult * 0.2f, 0f, 0f, 2f + mult * 0.1f, 600f);
                            Atmos.Ignite(i, 900f);
                        }
                    Sfx("bamf", at);
                    break;
                case "cold":
                    if (Map.InBounds(cell.x, cell.y)) Atmos.Temp[Map.Index(cell.x, cell.y)] = Mathf.Max(20f, Atmos.Temp[Map.Index(cell.x, cell.y)] - mult * 8f);
                    break;
                case "emp":
                    Emp(at, Mathf.Clamp(mult / 12f + 1f, 1f, 6f));
                    break;
                case "push":
                case "pull":
                    {
                        float reach = Mathf.Clamp(mult / 10f + 2f, 2f, 6f);
                        foreach (CrewMember c in Crew)
                        {
                            Vector2 d = c.Position - at;
                            if (c.Dead || d.magnitude > reach || (r.effect == "push" && d.magnitude < 0.05f)) continue;
                            Vector2 dir = r.effect == "push" ? d.normalized : -d.normalized;
                            for (float k = 0f; k < 2.5f; k += 0.25f) if (!DragTo(c, c.Position + dir * 0.25f)) break;
                            c.Knockdown = Mathf.Max(c.Knockdown, 1.5f);
                        }
                        Sfx("bamf", at);
                        break;
                    }
                case "foam":
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (Map.InBounds(cell.x + dx, cell.y + dy) && !Map.IsSolid(cell.x + dx, cell.y + dy))
                            {
                                AddMess(new Int2(cell.x + dx, cell.y + dy), "fx_foam");
                                int fi = Map.Index(cell.x + dx, cell.y + dy);
                                if (Atmos.Fire[fi] > 0f) Atmos.Fire[fi] = 0f;   // firefighting foam puts fires out
                            }
                    break;
            }
        }

        /// <summary>Where a reagent holder is: an item on the floor, in someone's hands or bag, in a machine; a person's blood.</summary>
        bool HolderPosition(ReagentHolder h, out Vector2 at)
        {
            at = Vector2.zero;
            foreach (ItemEntity e in Items) if (e.Chem == h) { at = ItemWorldPos(e); return true; }   // also inside a grenade casing
            foreach (CrewMember c in Crew)
            {
                if (c.Chem == h) { at = c.Position; return true; }
                foreach (ItemEntity e in c.AllItems()) if (e.Chem == h) { at = c.Position; return true; }
            }
            foreach (Machine m in Machines)
            {
                if (m.Contents == null) continue;
                foreach (ItemEntity e in m.Contents) if (e.Chem == h) { at = m.Center; return true; }
            }
            return false;
        }
    }
}
