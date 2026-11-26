using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Close combat after BlueMoon: four intents (help, disarm, grab, harm), aimed body zones, stamina and stamina crit,
    /// knockdowns, three grab levels with choking, critical condition with suffocation and broken ribs.
    /// </summary>
    public partial class StationSim
    {
        public const int IntentHelp = 0, IntentDisarm = 1, IntentGrab = 2, IntentHarm = 3;
        public static readonly string[] IntentNames = { "Помощь", "Толчок", "Захват", "Удар" };
        public static readonly string[] Zones = { "head", "chest", "l_arm", "r_arm", "l_leg", "r_leg" };

        public static string ZoneName(string z)
        {
            switch (z)
            {
                case "head": return "голову";
                case "l_arm": return "левую руку";
                case "r_arm": return "правую руку";
                case "l_leg": return "левую ногу";
                case "r_leg": return "правую ногу";
                case "eyes": return "глаза";
                case "mouth": return "рот";
                case "groin": return "пах";
                default: return "грудь";
            }
        }

        /// <summary>Harm intent: fists, a weapon, a stun baton (stamina) or a gun.</summary>
        /// <summary>
        /// The look of a melee blow, by what does it: a blade cuts an arc that trails behind the edge (fore- and backhand in
        /// turn), a lit energy blade leaves a wide glowing slash in its colour, a spear or a knife thrusts in a line, a club
        /// or a fist lands with a burst at the target.
        /// </summary>
        public void SwingTrail(CrewMember a, Vector2 at, ItemEntity w)
        {
            a.SwingCount++;
            string flip = a.SwingCount % 2 == 0 ? "1" : "0";
            Vector2 from = a.Position + new Vector2(0f, 0.25f), to = at + new Vector2(0f, 0.25f);
            if (w == null) { Effect("bash", to, from, new Color(1f, 0.95f, 0.85f), 0.16f); return; }
            string t = w.Def.type;
            bool energy = t.StartsWith("/obj/item/melee/transforming/energy") || t.Contains("plasmasword") || t.Contains("/dualsaber");
            if (energy && (w.On || !t.StartsWith("/obj/item/melee/transforming"))) { Effect("eslash" + flip, from, to, BladeColor(t), 0.24f); return; }
            bool pointy = t.Contains("/spear") || t.Contains("knife") || t.Contains("dagger") || t.Contains("rapier") || t.Contains("/screwdriver") || t.Contains("lance");
            if (SharpOf(w) && pointy) { Effect("thrust", from, to, new Color(0.9f, 0.95f, 1f), 0.16f); return; }
            if (SharpOf(w) || t.Contains("sword") || t.Contains("katana") || t.Contains("axe") || t.Contains("sabre") || t.Contains("blade")) { Effect("slash" + flip, from, to, new Color(0.92f, 0.96f, 1f), 0.2f); return; }
            Effect("bash", to, from, new Color(1f, 0.9f, 0.7f), 0.18f);
        }

        static Color BladeColor(string t)
        {
            if (t.Contains("bananium")) return new Color(1f, 0.95f, 0.2f);
            if (t.Contains("/cx")) return new Color(0.22f, 1f, 0.97f);
            if (t.Contains("ert_") || t.Contains("blue")) return new Color(0.4f, 0.75f, 1f);
            if (t.Contains("green")) return new Color(0.35f, 1f, 0.35f);
            if (t.Contains("purple")) return new Color(0.8f, 0.45f, 1f);
            if (t.Contains("plasmasword")) return new Color(1f, 0.35f, 0f);
            return new Color(1f, 0.22f, 0.18f);   // sword_color red
        }

        public void Attack(CrewMember attacker, CrewMember target, ItemEntity weapon)
        {
            // the player may beat a corpse or hit themselves (BM attack on any mob); bots never do
            if (target == null || ((attacker == target || target.Dead) && !attacker.IsPlayer) || !HandsFree(attacker)) return;
            bool self = attacker == target;
            if (attacker.Pacifist && attacker.Intent == IntentHarm) { if (attacker.IsPlayer) Notice("Вы не хотите никому навредить!", attacker); return; }   // BM TRAIT_PACIFISM
            if (!HasArm(attacker, attacker.ActiveHand)) { if (attacker.IsPlayer) Notice("Этой руки больше нет.", attacker); return; }
            ReadyWeapon(attacker, weapon);
            string kind = weapon != null ? weapon.Def.kind : "";
            bool shot = kind == "gun";
            bool stamina = kind == "baton" || (weapon != null && weapon.Def.type.Contains("disabler"));
            string zone = attacker.Zone ?? "chest";
            Vector2 dir = self ? FacingVec(attacker.Facing) : (target.Position - attacker.Position).normalized;
            attacker.SetFacing(dir);
            attacker.AttackAnim = 0.22f;
            attacker.AttackDir = dir;
            attacker.AttackRanged = shot;
            if (!shot) SwingTrail(attacker, target.Position, weapon);
            if (shot && !UseRound(attacker, weapon)) return;
            if (shot)
            {
                bool disabler = weapon.Def.type.Contains("disabler");
                Sfx(disabler ? "disabler" : "laser", attacker.Position);
                Effect("tracer", attacker.Position + new Vector2(0f, 0.25f), target.Position + new Vector2(0f, 0.25f),
                       disabler ? new Color(0.45f, 0.85f, 1f) : new Color(1f, 0.25f, 0.2f), 0.18f);
            }
            if (!stamina && !shot && Random01 < (zone == "head" ? 0.2f : 0.08f) && !target.Lying)
            {
                Sfx("punchmiss", attacker.Position);
                Dodge(target, attacker.Position);
                Notice(attacker.FirstName + " промахивается по " + target.FirstName + ".", attacker);
                return;
            }
            if (!shot && Deflect(attacker, target, weapon)) return;
            target.HitAnim = 0.3f;
            target.HitDir = dir;
            string text;
            if (target.BodySprite == "mech_ripley")
            {
                float hit = stamina ? 0f : (weapon != null ? Mathf.Max(5f, ForceOf(weapon)) : 2f) * (shot ? 1f : 0.6f);
                target.MechIntegrity -= hit;
                Sfx("genhit", target.Position);
                Effect("spark", target.Position, target.Position, new Color(1f, 0.85f, 0.4f), 0.2f);
                Notice(attacker.FirstName + " бьёт по броне «Рипли»" + (hit < 3f ? " — без толку." : "."), attacker);
                if (target.MechIntegrity <= 0f) ExitMech(target, true);
                AfterScuffle(attacker, target, 1);
                return;
            }
            float pain;
            if (stamina && kind == "baton" && !weapon.On)
            {
                if (!attacker.IsPlayer && weapon.Charge >= 100f) ToggleBaton(attacker, weapon);   // officers switch it on first
                else stamina = false;   // BM: a baton that is off only bludgeons
            }
            if (stamina && kind == "baton")
            {
                if (weapon.Charge < 100f) { weapon.On = false; Sfx("tap", target.Position); Notice(attacker.FirstName + " тычет разряженной дубинкой — без толку.", attacker); AfterScuffle(attacker, target, 1); return; }
                weapon.Charge -= 100f;   // ten hits per cell, then the recharger
                if (weapon.Charge < 100f) weapon.On = false;   // BM deductcharge: switches off when the cell can't take another hit
            }
            if (stamina)
            {
                // Stun prod / disabler: stamina damage only. At 100 the target collapses for ~5 s.
                pain = kind == "baton" ? 35f : 30f;
                DamageStamina(target, pain);
                if (kind == "baton") Sfx("baton", target.Position); else Sfx("taserhit", target.Position);
                Effect("spark", target.Position + new Vector2(0f, 0.3f), target.Position, new Color(0.6f, 0.9f, 1f), 0.2f);
                text = attacker.FirstName + (kind == "baton" ? " бьёт дубинкой " : " стреляет из дизейблера в ") + target.FirstName;
                pain *= 0.3f;
            }
            else if (shot)
            {
                pain = 20f;
                target.Burn += pain;
                Effect("spark", target.Position + new Vector2(0f, 0.3f), target.Position, new Color(1f, 0.5f, 0.2f), 0.25f);
                text = attacker.FirstName + " стреляет в " + target.FirstName;
            }
            else
            {
                int hand = attacker.ActiveHand;
                bool brokenHand = attacker.BrokenArm[hand];
                float dmg = weapon != null ? Mathf.Max(5f, ForceOf(weapon)) : PunchDamage(attacker, Random01) + (attacker.Traits.tag == "tough" ? 1.5f : 0f);
                if (brokenHand) dmg *= 0.3f;                    // punching with a broken arm hurts the puncher most
                if (zone == "head") dmg *= 1.15f;
                if (target.Lying) dmg *= 1.3f;                  // stomping someone on the floor
                if (attacker.BodySprite == "mech_ripley") dmg = 25f;
                dmg *= 1f - ArmorOf(target, zone, 0) / 100f;   // armour (BM MELEE)
                target.Brute += dmg;
                ImbuedHit(weapon, target);
                if (!self) PetDefends(target, attacker);   // a tamed pet turns on whoever hurts its owner   // a reagent-forged weapon injects its reagent (StationSim.Forging)
                DamageStamina(target, dmg * 0.6f);
                pain = dmg;
                Sfx(weapon != null ? "genhit" : "punch", target.Position);
                int zi = System.Array.IndexOf(Zones, zone);
                if (zi >= 0) target.Bruise[zi] += dmg;
                HitBody(attacker, target, zone, dmg, weapon, dir);
                bool sharp = weapon != null && (SharpOf(weapon) || ForceOf(weapon) >= 15);
                if (sharp) Wound(target, zone, 0.25f + ForceOf(weapon) / 40f);
                else if ((zone == "head" && Random01 < 0.25f) || (target.Lying && Random01 < 0.35f) || target.Brute > 60f && Random01 < 0.2f) Wound(target, zone, 0.15f + Random01 * 0.2f);
                if (target.Lying || sharp || target.BleedTotal > 0f) Splatter(target, dir, target.Lying ? 4 : 2);
                string verb = weapon != null && !string.IsNullOrEmpty(weapon.Def.verb) ? weapon.Def.verb : "бьёт";
                text = attacker.FirstName + " " + verb + " " + target.FirstName + (weapon != null ? " (" + weapon.Def.name + ")" : "") + " в " + ZoneName(zone);
                if (weapon == null && target.BleedTotal > 0f) { Bloody(attacker, true); NoteHandBlood(attacker, target); }
                if (weapon != null && (sharp || target.BleedTotal > 0f)) AddBlood(weapon, target);   // the weapon carries the blood (StationSim.Forensics)
                if (brokenHand) { text += " сломанной рукой — сам вскрикивает от боли"; Pain(attacker, 15f); }
                // Ribs: a hard hit to a battered chest can break them (3–5 %, more with heavy weapons).
                if (zone == "chest" && !target.Fractured && target.Brute > 50f && Random01 < 0.03f + (weapon != null ? ForceOf(weapon) / 500f : 0.01f))
                {
                    target.Fractured = true;
                    Sfx("crack", target.Position);
                    text += ". Хруст рёбер!";
                }
            }
            Pain(target, pain);
            Notice(text + ".", attacker);
            if (self || target.Dead) return;   // no grudge, no crime report and no reaction from yourself or a corpse
            target.LastAttacker = attacker;
            target.LastAttackTime = Elapsed;
            bool lawful = IsSecurity(attacker) && ArrestJustified(attacker, target);
            target.ChangeOpinion(attacker, stamina && lawful ? -3f : -25f);
            if (!lawful)
                ReportCrime(attacker, target.Dead || target.Critical ? CrimeKind.Assault : CrimeKind.Assault,
                            (weapon != null ? weapon.Def.name + ": " : "") + "нападение на " + target.Name, weapon != null && ForceOf(weapon) > 10 ? 3 : 2);
            if (!target.IsPlayer && target.CanAct && !target.Cuffed) ReactToAttack(target, attacker);
        }

        /// <summary>A combat line in the local chat, seen only by those nearby (red, like BM).</summary>
        void Notice(string text, CrewMember at)
        {
            if (at == null) return;
            ChatMessage m = new ChatMessage();
            m.Time = TimeText;
            m.Channel = null;
            m.Color = new Color(1f, 0.42f, 0.38f);
            m.Speaker = "";
            m.Text = text;
            m.System = true;
            m.Local = true;
            m.HasOrigin = true;
            m.Origin = at.Position;
            m.HearingRange = 9f;
            Radio.Post(m);
        }

        public void DamageStamina(CrewMember c, float amount)
        {
            if (c.IsSilicon) return;
            c.StaminaLoss = Mathf.Min(120f, c.StaminaLoss + amount);
            c.StaminaRegenDelay = 3f;
            if (c.StaminaLoss >= 100f && c.StamCrit <= 0f)
            {
                c.StamCrit = 5f;
                ReleaseGrab(c);
                c.Velocity = Vector2.zero;
            }
        }

        /// <summary>Disarm intent, left click: may knock the target down, or knocks the item out of their hand.</summary>
        public void Disarm(CrewMember a, CrewMember t)
        {
            if (t == null || t == a || t.Dead || !HandsFree(a)) return;
            Lunge(a, t);
            Sfx("swing", t.Position);
            float r = Random01;
            if (r < 0.3f && !t.Lying)
            {
                t.Knockdown = 2f;
                Notice(a.FirstName + " сбивает " + t.FirstName + " с ног!", a);
            }
            else if (r < 0.75f && t.HeldItem != null)
            {
                ItemEntity e = t.HeldItem;
                Drop(t, e);
                Notice(a.FirstName + " выбивает " + e.Def.name + " из рук " + t.FirstName + ".", a);
            }
            else Notice(a.FirstName + " пытается обезоружить " + t.FirstName + ".", a);
            AfterScuffle(a, t, 1);
        }

        /// <summary>Disarm intent, right click: a shove. Into a wall, a table or another person — they fall.</summary>
        public void Shove(CrewMember a, CrewMember t)
        {
            if (t == null || t == a || t.Dead || !HandsFree(a)) return;
            Lunge(a, t);
            Sfx("swing", t.Position);
            Vector2 dir = (t.Position - a.Position).normalized;
            Vector2 to = t.Position + dir;
            Int2 cell = new Int2(Mathf.FloorToInt(to.x), Mathf.FloorToInt(to.y));
            bool obstacle = Map.IsSolid(cell.x, cell.y) || Crew.Exists(o => o != t && o != a && o.Cell == cell);
            if (obstacle || t.Lying) { t.Knockdown = Mathf.Max(t.Knockdown, 2.5f); Notice(a.FirstName + " толкает " + t.FirstName + " — тот падает!", a); }
            else { t.Position = new Vector2(cell.x + 0.5f, cell.y + 0.5f); Notice(a.FirstName + " отталкивает " + t.FirstName + ".", a); }
            AfterScuffle(a, t, 1);
        }

        /// <summary>Grab intent: passive grab, then aggressive (holds still), then a choke on the neck.</summary>
        public string Grab(CrewMember a, CrewMember t)
        {
            if (t == null || t == a || t.Dead) return null;
            if (!HandsFree(a)) return "Руки заняты: вы скованы или не в силах.";
            if ((t.Position - a.Position).magnitude > 1.6f || !Adjacent(a, t.Position)) return "Слишком далеко.";
            if (a.Grabbing != t)
            {
                ReleaseGrab(a);
                if (t.GrabbedBy != null) ReleaseGrab(t.GrabbedBy);
                a.Grabbing = t;
                t.GrabbedBy = a;
                a.GrabLevel = 1;
                Lunge(a, t);
                Sfx("swing", t.Position);
                Notice(a.FirstName + " хватает " + t.FirstName + ".", a);
                if (!t.IsPlayer) t.Velocity = Vector2.zero;
                return null;
            }
            if (a.GrabLevel >= 3) return "Вы уже душите " + t.FirstName + ".";
            a.GrabLevel++;
            Lunge(a, t);
            if (a.GrabLevel == 3) Sfx(Voice(t, "gasp"), t.Position);
            Notice(a.GrabLevel == 2 ? a.FirstName + " крепко схватил " + t.FirstName + "!" : a.FirstName + " хватает " + t.FirstName + " за шею и душит!", a);
            AfterScuffle(a, t, a.GrabLevel == 3 ? 3 : 1);
            return null;
        }

        /// <summary>Hands can do things: conscious, not stunned, not cuffed (talking and the radio stay possible).</summary>
        public static bool HandsFree(CrewMember c) { return c != null && c.CanAct && !c.Cuffed && (c.IsSilicon || !(c.LimbMissing[2] && c.LimbMissing[3])); }

        /// <summary>The attacker leans into the target; the target flinches away.</summary>
        void Lunge(CrewMember a, CrewMember t)
        {
            Vector2 dir = (t.Position - a.Position).normalized;
            a.SetFacing(dir);
            a.AttackAnim = 0.22f;
            a.AttackDir = dir;
            a.AttackRanged = false;
            t.HitAnim = 0.2f;
            t.HitDir = dir;
        }

        public void ReleaseGrab(CrewMember a)
        {
            if (a == null || a.Grabbing == null) return;
            a.Grabbing.GrabbedBy = null;
            a.Grabbing = null;
            a.GrabLevel = 0;
        }

        /// <summary>Resist: break free from a grab (harder the tighter it is) or wriggle out of cuffs.</summary>
        public bool Resist(CrewMember c)
        {
            if (c.ResistCooldown > 0f) return false;
            c.ResistCooldown = 1.2f;
            if (c.InMachine != null)
            {
                Machine m = c.InMachine;
                if (m.Cls == "closet" && (m.Locked || m.Welded) && Random01 > 0.15f) { Sfx("closet_close", m.Center); Notice("Кто-то колотит изнутри " + m.Name.ToLower() + ".", c); return false; }
                EjectOccupant(m, true);
                return true;
            }
            if (c.GrabbedBy != null)
            {
                int lvl = c.GrabbedBy.GrabLevel;
                float chance = lvl <= 1 ? 0.6f : lvl == 2 ? 0.25f : 0.1f;
                if (Random01 < chance) { Notice(c.FirstName + " вырывается из захвата!", c); ReleaseGrab(c.GrabbedBy); return true; }
                Notice(c.FirstName + " пытается вырваться.", c);
                return false;
            }
            if (c.BuckledTo >= 0)
            {
                if (!c.Cuffed || Random01 < 0.3f) { Unbuckle(c, null); Notice(c.FirstName + (c.BuckledLying ? " поднимается." : " встаёт."), c); return true; }
                Notice(c.FirstName + " пытается освободиться.", c);
                return false;
            }
            if (c.CarriedBy != null)
            {
                if (Random01 < 0.4f) { Notice(c.FirstName + " вырывается!", c); PutDown(c.CarriedBy); return true; }
                Notice(c.FirstName + " дёргается на плечах у " + c.CarriedBy.FirstName + ".", c);
                return false;
            }
            if (c.Resting) { c.Resting = false; return true; }
            if (c.Cuffed && c.IsPlayer) { PlayerResist(); return true; }
            return false;
        }

        /// <summary>Help intent on someone on the floor: help them up, or CPR when they are in critical condition.</summary>
        public string HelpPerson(CrewMember a, CrewMember t)
        {
            Sfx("swing", t.Position);
            if (t.Critical || t.Dead)
            {
                t.Oxy = Mathf.Max(0f, t.Oxy - 12f);
                Notice(a.FirstName + " делает " + t.FirstName + " сердечно-лёгочную реанимацию.", a);
                a.ChangeOpinion(t, 2f);
                t.ChangeOpinion(a, 10f);
                return null;
            }
            if (t.Knockdown > 0f || t.Resting) { t.Knockdown = 0f; t.Resting = false; Notice(a.FirstName + " помогает " + t.FirstName + " подняться.", a); return null; }
            Notice(a.FirstName + " трясёт " + t.FirstName + " за плечо.", a);
            return null;
        }

        void AfterScuffle(CrewMember a, CrewMember t, int severity)
        {
            t.LastAttacker = a;
            t.LastAttackTime = Elapsed;
            t.ChangeOpinion(a, -10f * severity);
            if (!(IsSecurity(a) && ArrestJustified(a, t))) ReportCrime(a, severity >= 3 ? CrimeKind.Assault : CrimeKind.Hooliganism, "драка с " + t.Name, severity);
            if (!t.IsPlayer && t.CanAct && !t.Cuffed) ReactToAttack(t, a);
        }

        /// <summary>Per tick: stamina, knockdowns, grabs, choking, crit suffocation, thirst.</summary>
        void TickBody(CrewMember c, float dt)
        {
            // Officers top their baton up at the brig rechargers between calls (bots only).
            if (!c.IsPlayer && c.Obj.Kind != ObjKind.Arrest)
            {
                ItemEntity bt = c.FindItem(d => d.kind == "baton");
                if (bt != null && bt.Charge < 1000f) bt.Charge = Mathf.Min(1000f, bt.Charge + dt * 6f);
                BotReload(c);
            }
            TickSpecies(c, dt);
            TickBuckle(c, dt);
            TickOccupant(c, dt);
            bool stasis = InStasis(c);   // BM IS_IN_STASIS: Life() stops — no metabolism, blood or organs
            if (!stasis) TickMetabolism(c, dt);
            if (c.ParryTimer > 0f) c.ParryTimer -= dt;
            if (c.ParryCooldown > 0f) c.ParryCooldown -= dt;
            if (c.JumpAnim > 0f) c.JumpAnim -= dt;
            if (c.PointCooldown > 0f) c.PointCooldown -= dt;
            if (c.CuffAnim > 0f) c.CuffAnim -= dt;
            if (c.Cuffed != c.WasCuffed)
            {
                // Whoever put them on or took them off, the wrists show it: a snap and a glint.
                c.WasCuffed = c.Cuffed;
                c.CuffAnim = 0.6f;
                c.CuffAnimOff = !c.Cuffed;
                Effect("spark", c.Position + new Vector2(0f, 0.05f), c.Position, new Color(0.85f, 0.9f, 1f), 0.25f);
            }
            if (c.Blocking && (!c.CanAct || c.StaminaLoss >= 90f)) c.Blocking = false;
            TickFeedback(c, dt);
            TickLines(c, dt);
            if (!stasis) { TickBlood(c, dt); TickIntegration(c, dt); }
            if (!stasis || c.Dead) TickOrgans(c, dt);
            TickPull(c, dt);
            if (c.ResistCooldown > 0f) c.ResistCooldown -= dt;
            if (c.Knockdown > 0f) c.Knockdown -= dt;
            if (c.StamCrit > 0f)
            {
                c.StamCrit -= dt;
                if (c.StamCrit <= 0f) c.StaminaLoss = 70f;
            }
            else if (c.StaminaRegenDelay > 0f) c.StaminaRegenDelay -= dt;
            else c.StaminaLoss = Mathf.Max(0f, c.StaminaLoss - dt * 9f);
            if (!c.IsSilicon && !c.Dead) c.Thirst = Mathf.Min(100f, c.Thirst + dt * (c.IsPlayer ? 0.12f : 0.25f));
            if (c.IsPlayer && !c.Dead) c.Hunger = Mathf.Min(100f, c.Hunger + dt * 0.1f);

            if (c.Grabbing != null)
            {
                CrewMember t = c.Grabbing;
                if (t.Dead && c.GrabLevel > 1) c.GrabLevel = 1;
                if (!c.CanAct || (t.Position - c.Position).magnitude > 2.2f) ReleaseGrab(c);
                else if (c.GrabLevel >= 3) { t.Oxy += 5f * dt; DamageStamina(t, 6f * dt); }
                if (c.Grabbing != null && c.Velocity.sqrMagnitude > 0.01f)
                {
                    // Pull the grabbed person behind you.
                    Vector2 behind = c.Position - c.Velocity.normalized * 0.8f;
                    if (!DragTo(t, Vector2.Lerp(t.Position, behind, Mathf.Min(1f, dt * 8f))) && (t.Position - c.Position).magnitude > 1.6f) ReleaseGrab(c);
                }
            }
            if (c.GrabbedBy != null && !c.IsPlayer && c.CanAct && Random01 < dt * 0.5f) Resist(c);

            // Critical condition: suffocating, faster with broken ribs; 200 damage is death (Environment checks it).
            if (c.Critical && !c.IsSilicon) c.Oxy += dt * (c.Fractured ? 2f : 1f);
        }
    }
}
