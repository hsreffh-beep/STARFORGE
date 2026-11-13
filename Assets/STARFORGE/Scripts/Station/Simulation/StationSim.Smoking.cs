using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Smoking after BM cigs_lighters.dm (Tools/import_smokables.py):
    ///  • a cigarette, cigar or pipe is lit by something burning (a lit lighter or match, a lit welder, another lit
    ///    cigarette, a lit energy blade — ignition_effect); in hand with the flame in the other hand, or the lighter used
    ///    on yourself with the cigarette in your mouth (help_light_cig);
    ///  • lit, it burns smoketime ticks of 2 s; in the mouth (mask slot) each tick it gives REAGENTS_METABOLISM (0.4 u) of
    ///    its reagents to the smoker (nicotine, menthol...), elsewhere they just burn away; a puff of smoke every 4-8 ticks;
    ///  • burnt out it leaves its butt (type_butt); used in hand while lit it is trodden out and leaves ash and the butt.
    /// </summary>
    public partial class StationSim
    {
        const float ReagentsMetabolism = 0.4f;   // REAGENTS_METABOLISM

        public static bool IsSmokable(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/clothing/mask/cigarette"); }
        public static bool IsFlare(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/flashlight/flare") && !d.type.Contains("torch") && !d.type.Contains("candle"); }

        /// <summary>flashlight.dm flare attack_self: fuel rand(800, 1000) ticks; once on it stays on until it is spent.</summary>
        string LightFlare(CrewMember c, ItemEntity e)
        {
            if (e.SmokeLeft < 0f) e.SmokeLeft = 800 + rng.Next(201);
            if (e.SmokeLeft < 1f) return e.Def.name + ": топливо кончилось!";
            if (e.On) return e.Def.name + " уже горит.";
            e.On = true;
            Sfx("firelight", c.Position);
            Emote(c, "зажигает " + e.Def.name + ".");
            return null;
        }

        /// <summary>BM ignition_effect: does this item light a cigarette now.</summary>
        public static bool IsFlame(ItemEntity e)
        {
            if (e == null) return false;
            string t = e.Def.type;
            if (t.StartsWith("/obj/item/lighter") || t.StartsWith("/obj/item/match")) return e.On;
            if (e.Def.tool == "welder") return e.On;
            if (IsSmokable(e.Def) || IsFlare(e.Def)) return e.On;
            if (t.StartsWith("/obj/item/melee/transforming/energy")) return e.On;
            return false;
        }

        public string LightSmokable(CrewMember c, ItemEntity cig, ItemEntity flame)
        {
            if (cig == null || !IsSmokable(cig.Def)) return null;
            if (cig.On) return cig.Def.name + " уже горит.";
            if (!IsFlame(flame)) return "Нужен огонь: зажжённая зажигалка, спичка или сварка.";
            cig.On = true;
            if (cig.SmokeLeft < 0f) cig.SmokeLeft = cig.Def.smokeTime > 0f ? cig.Def.smokeTime : 300f;
            Sfx(flame.Def.type.StartsWith("/obj/item/lighter") ? "lighter" : "welder", c.Position);
            Emote(c, flame.Def.tool == "welder" ? "прикуривает от сварки. Смело." : "прикуривает " + cig.Def.name + ".");
            return null;
        }

        /// <summary>attack_self of a lit cigarette: trodden out; of a flame with an unlit one in the mouth: lit.</summary>
        string SmokingInHand(CrewMember c, ItemEntity e)
        {
            if (IsMousetrap(e.Def)) return ArmMousetrap(c, e);
            if (IsSmokable(e.Def))
            {
                if (e.On) { PutOutSmokable(c, e, true); return "Вы бросаете " + e.Def.name + " и затаптываете."; }
                foreach (ItemEntity h in c.Hands) if (h != null && h != e && IsFlame(h)) return LightSmokable(c, e, h) ?? "Вы прикуриваете.";
                return null;
            }
            if (IsFlame(e))
            {
                ItemEntity mouth;
                if (c.Worn.TryGetValue("mask", out mouth) && mouth != null && IsSmokable(mouth.Def) && !mouth.On) return LightSmokable(c, mouth, e) ?? "Вы прикуриваете.";
            }
            return null;
        }

        /// <summary>BM wasted: the butt drops where it was (and ash, when trodden out).</summary>
        void PutOutSmokable(CrewMember c, ItemEntity e, bool trodden)
        {
            Vector2 at = ItemWorldPos(e);
            if (trodden) AddMess(Cell(at), "fx_bm_ash");
            string butt = e.Def.butt;
            Destroy(e);
            if (!string.IsNullOrEmpty(butt)) SpawnItem(butt, at);
        }

        // ------------------------------------------------------------ mousetrap (assembly/mousetrap.dm)

        public static bool IsMousetrap(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/assembly/mousetrap"); }

        /// <summary>attack_self: arm it, or disarm it.</summary>
        string ArmMousetrap(CrewMember c, ItemEntity e)
        {
            e.On = !e.On;
            Sfx(e.On ? "button" : "tap", c.Position);
            return e.On ? "Вы взводите мышеловку." : "Вы осторожно разряжаете мышеловку.";
        }

        /// <summary>triggered: bare feet — knocked down 6 s and 1 brute to a leg; a bare hand — stunned 6 s and 1 brute;
        /// a mouse — splat; it snaps and is no longer armed.</summary>
        public void TriggerMousetrap(ItemEntity trap, CrewMember victim, Creature mouse, bool hand)
        {
            if (!trap.On) return;
            trap.On = false;
            Vector2 at = ItemWorldPos(trap);
            Sfx("snap", at);
            if (victim != null)
            {
                ItemEntity cover;
                bool bare = hand ? !(victim.Worn.TryGetValue("gloves", out cover) && cover != null) : !(victim.Worn.TryGetValue("feet", out cover) && cover != null);
                if (bare)
                {
                    int zone = hand ? 2 + victim.ActiveHand % 2 : 4 + rng.Next(2);
                    victim.Brute += 1f; victim.Limb[zone] += 1f;
                    if (hand) victim.Stun = Mathf.Max(victim.Stun, 6f); else victim.Knockdown = Mathf.Max(victim.Knockdown, 6f);
                    Pain(victim, 10f);
                }
                Notice(victim.FirstName + (hand ? " прищемляет пальцы мышеловкой!" : " случайно наступает на мышеловку!"), victim);
            }
            if (mouse != null) { mouse.Dead = true; if (Player != null && (Player.Position - at).magnitude < 8f) Notice("ШМЯК! Мышеловка прихлопнула мышь."); }
        }

        /// <summary>Crossed: someone running (not walking) onto an armed trap, or a mouse, sets it off.</summary>
        void TickMousetraps()
        {
            foreach (CrewMember c in Crew)
            {
                Int2 cell = c.Cell;
                if (cell == c.TrapCell) continue;
                c.TrapCell = cell;
                if (c.Walking || c.Lying || c.IsSilicon || c.InMachine != null || c.InTransit) continue;
                List<ItemEntity> l = ItemsAt(cell);
                if (l == null) continue;
                foreach (ItemEntity e in l.ToArray()) if (e.On && IsMousetrap(e.Def)) { TriggerMousetrap(e, c, null, false); break; }
            }
            foreach (Creature cr in Creatures)
            {
                if (cr.Dead || cr.Kind != "fauna" || cr.Type == null || !cr.Type.Contains("/mouse")) continue;
                List<ItemEntity> l = ItemsAt(Cell(cr.Position));
                if (l == null) continue;
                foreach (ItemEntity e in l.ToArray()) if (e.On && IsMousetrap(e.Def)) { TriggerMousetrap(e, null, cr, false); break; }
            }
        }

        float smokeTimer;

        void TickSmoking(float dt)
        {
            TickMousetraps();
            smokeTimer += dt;
            if (smokeTimer < LifeTick) return;
            smokeTimer -= LifeTick;
            foreach (ItemEntity e in Items.ToArray())
            {
                if (e.On && IsFlare(e.Def))
                {
                    e.SmokeLeft = Mathf.Max(0f, e.SmokeLeft - 1f);   // flare process: fuel - 1, out at 0 for good
                    if (e.SmokeLeft < 1f) { e.On = false; Sfx("firesnuff", ItemWorldPos(e)); }
                    continue;
                }
                if (!e.On || !IsSmokable(e.Def)) continue;
                e.SmokeLeft -= 1f;
                if (e.SmokeLeft < 1f)
                {
                    CrewMember who = e.Holder;
                    PutOutSmokable(who, e, false);
                    if (who != null && who.IsPlayer) Notice(e.Def.name + " догорает.", who);
                    continue;
                }
                if (Random01 < 1f / 6f) { Vector2 at = ItemWorldPos(e); Effect("puff", at + new Vector2(0f, 0.3f), at + new Vector2(0f, 1f), new Color(0.75f, 0.75f, 0.78f), 1.6f); }
                if (e.Chem == null || e.Chem.Total <= 0f) continue;
                CrewMember smoker = e.Holder;
                ItemEntity mask;
                if (smoker != null && smoker.Worn.TryGetValue("mask", out mask) && mask == e && !smoker.IsSilicon)
                {
                    float moved = e.Chem.TransferTo(Blood(smoker), ReagentsMetabolism);
                    if (moved <= 0f) e.Chem.RemoveAny(ReagentsMetabolism);
                }
                else e.Chem.RemoveAny(ReagentsMetabolism);
            }
        }
    }
}
