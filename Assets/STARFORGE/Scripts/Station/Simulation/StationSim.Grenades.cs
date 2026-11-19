using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Grenades as BlueMoon has them (objects/items/grenades): Z in hand arms one (attack_self → preprime: "armbomb"
    /// sound, the "_active" look, det_time 5 s), you throw it or not, and it goes off where it is:
    ///  • flashbang (flashbang.dm): everyone who sees it is flashed unless their eyes are protected — knocked down
    ///    max(200 / distance, 60) ds and confused; everyone in range hears the bang (on the tile itself: down for 20 s);
    ///  • stingbang: a flash in 1 tile and a ring of rubber pellets (stingballs) — stamina hits that fall off with range;
    ///  • syndicate minibomb: explosion(1, 2, 4); C4: a 10 s timer and explosion(0, 0, 3);
    ///  • EMP: lights out, cells drained, cyborgs stunned in 5 tiles (empulse);
    ///  • smoke bomb: a cloud that hides what is in it for 15 s;
    ///  • chemical casings (cleaner, teargas, pyro, cryo, metal foam): what the BM preset grenade puts out — cleaning
    ///    foam scrubs the floor, teargas burns eyes and stamina, pyro sets the air on fire, cryo freezes it, metal foam
    ///    seals hull breaches; an empty casing does nothing.
    /// </summary>
    public partial class StationSim
    {
        public class SmokeCloud { public Vector2 At; public float Radius, Left; public Color Color; }

        public readonly List<ItemEntity> Primed = new List<ItemEntity>();
        public readonly List<SmokeCloud> Smoke = new List<SmokeCloud>();

        public static bool IsGrenade(ItemDef d)
        {
            if (d == null || !d.type.StartsWith("/obj/item/grenade")) return false;
            return !d.type.StartsWith("/obj/item/grenade/barrier");   // a barrier deploys, it does not go off
        }

        public static float FuseOf(ItemDef d) { return d.type.StartsWith("/obj/item/grenade/plastic") ? 10f : 5f; }

        /// <summary>BM grenade attack_self → preprime.</summary>
        public string PrimeGrenade(CrewMember c, ItemEntity e)
        {
            if (e == null || !IsGrenade(e.Def)) return null;
            if (e.Fuse >= 0f) return e.Def.name + " уже взведена!";
            if (IsBuildableCasing(e.Def)) return PrimeCasing(c, e);   // home-made chemical grenade (StationSim.ChemGrenades)
            if (IsEmptyCasing(e.Def)) return e.Def.name + ": пустая оболочка — в ней нечему срабатывать.";
            e.Fuse = FuseOf(e.Def);
            e.PrimedBy = c;
            Primed.Add(e);
            Sfx("armbomb", c.Position);
            Notice(c.FirstName + " взводит " + e.Def.name + "!", c);
            return "Вы взвели " + e.Def.name + "! " + Mathf.RoundToInt(e.Fuse) + " с.";
        }

        static bool IsEmptyCasing(ItemDef d)
        {
            string t = d.type;
            return t == "/obj/item/grenade/chem_grenade" || t == "/obj/item/grenade/chem_grenade/large" || t == "/obj/item/grenade/chem_grenade/adv_release";
        }

        /// <summary>Where a grenade is now: in a hand, a bag, a closet or on the floor.</summary>
        Vector2 WhereIs(ItemEntity e)
        {
            if (e.Holder != null) return e.Holder.Position;
            if (e.EmbeddedIn != null) return e.EmbeddedIn.Position;   // a taped grenade stuck to someone
            if (e.Container != null) return e.Container.Center;
            if (e.InItem != null) return WhereIs(e.InItem);
            return e.Pos;
        }

        void TickGrenades(float dt)
        {
            for (int i = Primed.Count - 1; i >= 0; i--)
            {
                ItemEntity e = Primed[i];
                e.Fuse -= dt;
                if (e.Fuse > 0f) continue;
                Primed.RemoveAt(i);
                if (IsBuildableCasing(e.Def)) { DetonateCasing(e); continue; }
                Vector2 at = WhereIs(e);
                CrewMember by = e.PrimedBy;
                string type = e.Def.type;
                if (e.Holder != null) Unhold(e.Holder, e);
                else if (e.InItem != null) { e.InItem.Contents.Remove(e); e.InItem = null; }
                else if (e.Container != null) { e.Container.Contents.Remove(e); e.Container = null; }
                Destroy(e);
                Detonate(type, at, by);
            }
            for (int i = Smoke.Count - 1; i >= 0; i--) { Smoke[i].Left -= dt; if (Smoke[i].Left <= 0f) Smoke.RemoveAt(i); }
            foreach (CrewMember c in Crew)
            {
                if (c.Confused > 0f) c.Confused = Mathf.Max(0f, c.Confused - dt);
                if (c.FlashBlind > 0f) c.FlashBlind = Mathf.Max(0f, c.FlashBlind - dt);
                if (c.Blurry > 0f) c.Blurry = Mathf.Max(0f, c.Blurry - dt);
            }
        }

        /// <summary>Inside a smoke cloud nobody sees or is seen (bots lose their target, the player's view goes grey).</summary>
        public bool InSmoke(Vector2 p)
        {
            foreach (SmokeCloud s in Smoke) if ((p - s.At).sqrMagnitude < s.Radius * s.Radius) return true;
            return false;
        }

        public void Detonate(string type, Vector2 at, CrewMember by)
        {
            Int2 c0 = Cell(at);
            if (type.StartsWith("/obj/item/grenade/flashbang")) { Flashbang(at, 7, by); return; }
            if (type.StartsWith("/obj/item/grenade/stingbang"))
            {
                Flashbang(at, 1, by);
                float reach = type.Contains("mega") ? 7f : 5f;
                foreach (CrewMember t in Crew)
                {
                    if (t.Dead) continue;
                    float d = (t.Position - at).magnitude;
                    if (d > reach || !CanSee(at, t.Position, reach + 0.5f)) continue;
                    float k = 1f - d / (reach + 1f);
                    t.StaminaLoss = Mathf.Min(200f, t.StaminaLoss + 45f * k);
                    if (type.Contains("shred")) t.Brute += 12f * k;
                    t.HitAnim = 0.3f; t.HitDir = (t.Position - at).sqrMagnitude > 0.01f ? (t.Position - at).normalized : Vector2.up;
                }
                for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; Effect("spark", at, at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * reach * 0.6f, new Color(1f, 0.85f, 0.5f), 0.3f); }
                return;
            }
            if (type.StartsWith("/obj/item/grenade/syndieminibomb")) { Explosion(at, 4, 0.9f, false, by); return; }
            if (type.StartsWith("/obj/item/grenade/plastic")) { Explosion(at, 3, 0.6f, false, by); return; }
            if (type.StartsWith("/obj/item/grenade/empgrenade")) { Emp(at, 5f); return; }
            if (type.StartsWith("/obj/item/grenade/smokebomb")) { MakeSmoke(at, 3.5f, 15f, new Color(0.62f, 0.62f, 0.66f)); return; }
            if (type.StartsWith("/obj/item/grenade/clusterbuster"))
            {
                Sfx("bang", at);
                for (int i = 0; i < 6; i++) SpawnItem("/obj/item/soap", at + RandInCircle() * 1.6f);
                Effect("mist", at, at, new Color(0.6f, 1f, 0.9f), 0.6f);
                return;
            }
            // BM preset chemical grenades
            Sfx("bamf", at);
            if (type.Contains("cleaner"))
            {
                Messes.RemoveAll(m => Mathf.Abs(m.Cell.x - c0.x) <= 3 && Mathf.Abs(m.Cell.y - c0.y) <= 3);   // space cleaner foam
                if (MessesChanged != null) MessesChanged();
                for (int y = c0.y - 3; y <= c0.y + 3; y++)
                    for (int x = c0.x - 3; x <= c0.x + 3; x++) CleanGraffiti(new Int2(x, y));
                MakeSmoke(at, 3f, 4f, new Color(0.75f, 0.9f, 1f));
            }
            else if (type.Contains("teargas"))
            {
                MakeSmoke(at, 3.5f, 12f, new Color(0.85f, 0.85f, 0.55f));
                foreach (CrewMember t in Crew)
                {
                    if (t.Dead || (t.Position - at).magnitude > 3.5f) continue;
                    ItemEntity mask;
                    if (t.Worn.TryGetValue("mask", out mask) && mask != null && mask.Def.type.Contains("gas")) continue;
                    t.StaminaLoss = Mathf.Min(200f, t.StaminaLoss + 40f);
                    t.FlashBlind = Mathf.Max(t.FlashBlind, 3f);
                    Say(t, "Кха-кха!");
                }
            }
            else if (type.Contains("pyro"))
            {
                for (int y = c0.y - 2; y <= c0.y + 2; y++)
                    for (int x = c0.x - 2; x <= c0.x + 2; x++)
                    {
                        if (!Map.InBounds(x, y)) continue;
                        int i = Map.Index(x, y);
                        if (Atmos.IsBlocked(i)) continue;
                        Atmos.AddGas(i, 0f, 0f, 0f, 3f, 600f);
                        Atmos.Ignite(i, 900f);
                    }
            }
            else if (type.Contains("cryo"))
            {
                for (int y = c0.y - 3; y <= c0.y + 3; y++)
                    for (int x = c0.x - 3; x <= c0.x + 3; x++)
                        if (Map.InBounds(x, y) && !Atmos.IsBlocked(Map.Index(x, y))) Atmos.Temp[Map.Index(x, y)] = Mathf.Min(Atmos.Temp[Map.Index(x, y)], 120f);
                MakeSmoke(at, 3f, 5f, new Color(0.7f, 0.9f, 1f));
            }
            else if (type.Contains("metal_foam"))
            {
                int closedUp = 0;
                foreach (int i in new List<int>(Breaches))
                {
                    Int2 b = Map.FromIndex(i);
                    if (Mathf.Abs(b.x - c0.x) <= 3 && Mathf.Abs(b.y - c0.y) <= 3 && SealBreach(b)) closedUp++;
                }
                MakeSmoke(at, 2.5f, 4f, new Color(0.7f, 0.72f, 0.75f));
                if (closedUp > 0) Notice("Металлическая пена застывает: пробоин заделано — " + closedUp + ".");
            }
        }

        /// <summary>flashbang.dm: flash everyone who sees it (eyes unprotected), bang everyone in range.</summary>
        void Flashbang(Vector2 at, int range, CrewMember by)
        {
            Sfx("flashbang", at);
            Effect("flash", at, at, Color.white, 0.5f);
            for (int i = 0; i < 7; i++) Effect("spark", at, at + RandInCircle() * 1.2f, new Color(1f, 0.95f, 0.8f), 0.25f);
            Shake(at, 0.5f);
            foreach (CrewMember t in Crew)
            {
                if (t.Dead) continue;
                float d = Mathf.Max(Mathf.Abs(t.Cell.x - Cell(at).x), Mathf.Abs(t.Cell.y - Cell(at).y));
                if (d > range) continue;
                // bang: heard through walls, but it only floors the one on the tile
                Soundbang(t, EventRng.Next(0, 6), 15f);   // soundbang_act(1, stun, rand(0, 5)): the ears ring
                if (d < 0.5f) { t.Knockdown = Mathf.Max(t.Knockdown, 20f); t.Confused = Mathf.Max(t.Confused, 40f); }
                else t.Confused = Mathf.Max(t.Confused, Mathf.Max(20f / d, 6f));
                // flash: only those who see it and have no eye protection
                if (!CanSee(at, t.Position, range + 0.5f) || EyesProtected(t)) continue;
                t.Knockdown = Mathf.Max(t.Knockdown, Mathf.Max(20f / Mathf.Max(1f, d), 6f));
                t.Confused = Mathf.Max(t.Confused, Mathf.Max(30f / Mathf.Max(1f, d), 10f));
                t.FlashBlind = Mathf.Max(t.FlashBlind, 2.5f);
                if (by != null && t != by) AfterScuffle(by, t, 1);
            }
        }

        /// <summary>BM empulse (light): lamps blow, cells and APCs drain, cyborgs lock up.</summary>
        public void Emp(Vector2 at, float radius)
        {
            Sfx("empulse", at);
            Effect("flash", at, at, new Color(0.45f, 0.75f, 1f), 0.4f);
            foreach (LightSource l in Lights)
                if ((new Vector2(l.Info.x + 0.5f, l.Info.y + 0.5f) - at).magnitude <= radius && Random01 < 0.6f) l.Broken = true;
            foreach (Machine m in Machines)
                if ((m.Center - at).magnitude <= radius && (m.Cls == "apc" || m.Cls == "smes" || m.Cls == "recharger" || m.Cls == "cell_charger")) m.Charge *= 0.25f;
            foreach (CrewMember t in Crew)
            {
                if ((t.Position - at).magnitude > radius) continue;
                if (t.IsSilicon) { t.Stun = Mathf.Max(t.Stun, 6f); t.Charge = Mathf.Max(0f, t.Charge - 40f); }
                else EmpBody(t, (t.Position - at).magnitude, radius);   // prostheses and cyber organs
                foreach (ItemEntity e in t.Hands) if (e != null && e.Charge > 0f) e.Charge *= 0.2f;
            }
            PowerDirty = true;
        }

        public void MakeSmoke(Vector2 at, float radius, float seconds, Color color)
        {
            Sfx("smoke", at);
            Smoke.Add(new SmokeCloud { At = at, Radius = radius, Left = seconds, Color = color });
        }
    }
}
