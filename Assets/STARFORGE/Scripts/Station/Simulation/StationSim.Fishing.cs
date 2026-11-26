using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class FishingLine { public Vector2 Float; public float BiteAt, BiteEnd; public bool Biting; public ItemEntity Rod; }

    /// <summary>
    /// Fishing (Celadon/Shiptest code/modules/fishing): a rod cast into water within 5 tiles; a bob floats, and after a
    /// wait (shorter with a master's rod, half with a worm on the hook) a fish bites: click again with the rod while it
    /// pulls (1.5 s, the short form of Celadon's reel minigame) and it is landed. What bites depends on the water: a sea
    /// world gives bass, trout, salmon, perch and clownfish; a jungle catfish, guppies and angelfish; cold water trout and
    /// salmon; a station pool goldfish and guppies; very rarely a plasma tetra.
    /// </summary>
    public partial class StationSim
    {
        public readonly Dictionary<int, FishingLine> Lines = new Dictionary<int, FishingLine>();
        public const float CastRange = 5f;

        public static bool IsRod(ItemEntity e) { return e != null && e.Def.tool == "fishing"; }

        bool FishableAt(Int2 c)
        {
            if (IsPlanetWater(c) || IsPool(c)) return true;
            return LiquidHeightAt(c) >= LiquidWaist;
        }

        /// <summary>A click with a rod: cast, strike when it bites, or reel the line back in.</summary>
        public string UseRod(CrewMember c, ItemEntity rod, Int2 at)
        {
            FishingLine l;
            if (Lines.TryGetValue(c.Id, out l))
            {
                Lines.Remove(c.Id);
                if (!l.Biting) return "Вы сматываете леску.";
                return LandFish(c, l);
            }
            Vector2 target = new Vector2(at.x + 0.5f, at.y + 0.5f);
            if ((target - c.Position).magnitude > CastRange) return "Слишком далеко: до воды не добросить.";
            if (!FishableAt(at)) return "Удочку закидывают в воду.";
            float wait = 4f + Random01 * 8f;
            if (rod.Def.type.Contains("/master")) wait *= 0.6f;
            ItemEntity worm = c.FindItem(d => d.type == "/obj/item/bait/worm");
            if (worm != null) { wait *= 0.5f; Destroy(worm); }
            Lines[c.Id] = new FishingLine { Float = target, BiteAt = Elapsed + wait, Rod = rod };
            Facing(c, target);
            Sfx("splat", target);
            Effect("mist", c.Position, target, new Color(0.8f, 0.9f, 1f), 0.4f);
            return "Вы закидываете удочку" + (worm != null ? " с червяком" : "") + ". Ждите поклёвки.";
        }

        string LandFish(CrewMember c, FishingLine l)
        {
            string[] pool;
            string air = Planet != null && InPlanet(l.Float) ? Planet.air : "";
            if (air == "earth") pool = new[] { "bass", "trout", "salmon", "perch", "clownfish", "perch" };
            else if (air == "jungle") pool = new[] { "catfish", "guppy", "angelfish", "catfish", "bass" };
            else if (air == "cold") pool = new[] { "trout", "salmon", "trout" };
            else pool = new[] { "goldfish", "guppy", "goldfish", "angelfish" };
            string fish = Random01 < 0.03f ? "plastetra" : pool[rng.Next(pool.Length)];
            ItemEntity f = SpawnItem("/obj/item/reagent_containers/food/snacks/fish/" + fish, c.Position);
            Sfx("splat", l.Float);
            Effect("mist", l.Float, c.Position, new Color(0.8f, 0.95f, 1f), 0.5f);
            if (f == null) return "Сорвалась!";
            Give(c, f);
            return "Есть! Вы вытаскиваете: " + f.Def.name + ".";
        }

        void TickFishing(float dt)
        {
            if (Lines.Count == 0) return;
            foreach (KeyValuePair<int, FishingLine> kv in new List<KeyValuePair<int, FishingLine>>(Lines))
            {
                FishingLine l = kv.Value;
                CrewMember c = Crew.Find(m => m.Id == kv.Key);
                if (c == null || c.Dead || !(c.Hands[0] == l.Rod || c.Hands[1] == l.Rod) || (c.Position - l.Float).magnitude > CastRange + 1f) { Lines.Remove(kv.Key); continue; }
                if (Random01 < dt * 1.2f) Effect("mist", l.Float, l.Float, new Color(1f, 0.4f, 0.35f, 0.7f), 0.3f);   // the bob
                if (!l.Biting && Elapsed >= l.BiteAt)
                {
                    l.Biting = true;
                    l.BiteEnd = Elapsed + 1.5f;
                    Sfx("splat", l.Float);
                    if (c.IsPlayer) Notice("Клюёт! Подсекайте — кликните удочкой!");
                }
                else if (l.Biting && Random01 < dt * 6f) Effect("mist", l.Float, l.Float + Random.insideUnitCircle * 0.3f, new Color(0.9f, 0.95f, 1f), 0.25f);
                if (l.Biting && Elapsed > l.BiteEnd)
                {
                    l.Biting = false;
                    l.BiteAt = Elapsed + 5f + Random01 * 8f;
                    if (c.IsPlayer) Notice("Сорвалась... ждите следующей поклёвки.");
                }
            }
        }
    }
}
