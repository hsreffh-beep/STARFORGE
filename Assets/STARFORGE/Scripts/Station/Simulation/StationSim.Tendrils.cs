using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A necropolis tendril (BM structure/spawner/lavaland): it lets out its beast every 30 s while fewer than
    /// three of them live, takes 250 damage and, killed, drops a necropolis chest's prize and collapses 5 s later into
    /// a burning pit 5 x 5 (BM: a chasm).</summary>
    public class Tendril
    {
        public int Id;
        public Vector2 Pos;
        public string Mob;
        public float Integrity = 250f, SpawnTimer = 30f, CollapseTimer = -1f, Hurt;
        public bool Dead;
        public readonly List<Creature> Spawned = new List<Creature>();
    }

    public partial class StationSim
    {
        public readonly List<Tendril> Tendrils = new List<Tendril>();
        int nextTendrilId = 1;

        /// <summary>BM LavalandGenerator mob_spawn_list: tendrils of goliaths 3, watchers 2, legions 3 (by weight).</summary>
        static readonly string[] TendrilMobs = { "/mob/living/simple_animal/hostile/asteroid/goliath/beast/tendril", "/mob/living/simple_animal/hostile/asteroid/basilisk/watcher/tendril", "/mob/living/simple_animal/hostile/asteroid/hivelord/legion/tendril" };
        static readonly int[] TendrilWeights = { 3, 2, 3 };
        public const int TendrilWeightTotal = 8;

        /// <summary>BM crate/necropolis/tendril/all: one prize from the chest.</summary>
        static readonly string[] NecropolisLoot = {
            "/obj/item/shared_storage/red", "/obj/item/reagent_containers/glass/bottle/potion/flight", "/obj/item/ship_in_a_bottle", "/obj/item/voodoo",
            "/obj/item/book_of_babel", "/obj/item/jacobs_ladder", "/obj/item/wisp_lantern", "/obj/item/pickaxe/rosegold", "/obj/item/bedsheet/cosmos",
            "/obj/item/melee/skateboard/hoverboard", "/obj/item/disk/tech_disk/illegal", "/obj/item/clothing/suit/space/hardsuit/cult", "/obj/item/katana/lavaland",
            "/obj/item/soulstone/anybody", "/obj/item/rod_of_asclepius", "/obj/item/book/granter/spell/summonitem", "/obj/item/borg/upgrade/modkit/lifesteal",
            "/obj/item/clothing/neck/necklace/memento_mori", "/obj/item/warp_cube/red", "/obj/item/immortality_talisman", "/obj/item/gun/magic/wand/book/healing",
            "/obj/item/nullrod/scythe/talking", "/obj/item/nullrod/armblade", "/obj/item/grenade/clusterbuster/inferno", "/obj/item/gun/magic/wand/book/shock" };

        public Tendril SpawnTendril(Vector2 at, string mob)
        {
            Tendril t = new Tendril { Id = nextTendrilId++, Pos = at, Mob = mob };
            Tendrils.Add(t);
            return t;
        }

        /// <summary>A tendril for a cave spawn that rolled one (its beast picked by BM's weights).</summary>
        Tendril SpawnTendril(Vector2 at, System.Random fr)
        {
            int roll = fr.Next(TendrilWeightTotal);
            for (int k = 0; k < TendrilMobs.Length; k++)
            {
                roll -= TendrilWeights[k];
                if (roll < 0) return FaunaOf(TendrilMobs[k]) != null ? SpawnTendril(at, TendrilMobs[k]) : null;
            }
            return null;
        }

        void TickTendrils(float dt)
        {
            for (int k = Tendrils.Count - 1; k >= 0; k--)
            {
                Tendril t = Tendrils[k];
                if (t.Hurt > 0f) t.Hurt -= dt;
                if (t.Dead)
                {
                    if (t.CollapseTimer < 0f) continue;
                    t.CollapseTimer -= dt;
                    if (t.CollapseTimer <= 0f) { TendrilCollapse(t); Tendrils.RemoveAt(k); }
                    continue;
                }
                t.Spawned.RemoveAll(sc => sc.Dead || !Creatures.Contains(sc));
                if (NobodyNear(t.Pos, 40f)) continue;
                t.SpawnTimer -= dt;
                if (t.SpawnTimer > 0f || t.Spawned.Count >= 3) continue;
                t.SpawnTimer = 30f;   // BM spawner component: spawn_time 300
                Creature c = SpawnFauna(t.Mob, t.Pos + new Vector2(0f, -1f));
                if (c == null) continue;
                t.Spawned.Add(c);
                Effect("ring", t.Pos, new Vector2(1.2f, 0f), new Color(1f, 0.45f, 0.2f), 0.5f);
                Notice(c.Label + " вылезает из тендрила.", null);
            }
        }

        bool NobodyNear(Vector2 at, float r)
        {
            foreach (CrewMember m in Crew) if (!m.Dead && (m.Position - at).sqrMagnitude < r * r) return false;
            return true;
        }

        /// <summary>Hits a tendril (harm intent with a held item's force, or a fist).</summary>
        public string HitTendril(CrewMember a, Tendril t, float dmg)
        {
            if (t.Dead) return "Тендрил уже гибнет.";
            t.Integrity -= dmg;
            t.Hurt = 0.3f;
            Sfx("punch", t.Pos);
            if (t.Integrity > 0f) return "Вы бьёте по тендрилу некрополя (" + Mathf.RoundToInt(t.Integrity) + "/250).";
            t.Dead = true;
            t.CollapseTimer = 5f;   // BM effect/collapse: addtimer 50
            Notice("Тендрил корчится от ярости, земля вокруг трескается! Назад!", null);
            Notice("Тендрил выпускает что-то ценное из своих усиков!", null);
            Sfx("meteorimpact", t.Pos);
            List<string> loot = new List<string>(NecropolisLoot);
            while (loot.Count > 0)
            {
                int pick = rng.Next(loot.Count);
                if (SpawnItem(loot[pick], t.Pos + new Vector2(0f, -1f)) != null) break;
                loot.RemoveAt(pick);
            }
            return "Тендрил повержен - отходите!";
        }

        /// <summary>BM collapse(): the ground within 2 tiles falls in (here a pit of burning rock: lava for the rest of
        /// the shift).</summary>
        void TendrilCollapse(Tendril t)
        {
            Shake(t.Pos, 0.8f);
            Sfx("meteorimpact", t.Pos);
            Notice("Тендрил уходит в глубины, а земля вокруг превращается в огненную пропасть!", null);
            Int2 o = Cell(t.Pos);
            int lavaSprite = -1;
            foreach (int li in lavaCells) { lavaSprite = Map.File.turfSprite[li]; break; }
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int x = o.x + dx, y = o.y + dy;
                    if (!Map.InBounds(x, y) || Map.IsSolid(x, y)) continue;
                    int i = Map.Index(x, y);
                    if (lavaSprite >= 0) Map.File.turfSprite[i] = lavaSprite;
                    lavaCells.Add(i);
                    Map.SetHazard(i, true);
                    Map.RecomputeCell(x, y);
                    Effect("boom", new Vector2(x + 0.5f, y + 0.5f), new Vector2(0.7f, 0f), new Color(1f, 0.6f, 0.3f), 0.6f);
                    if (ObjectsChanged != null) ObjectsChanged(new Int2(x, y));
                }
        }

        /// <summary>The living tendril on a tile (null: none).</summary>
        public Tendril TendrilAt(Int2 cell)
        {
            foreach (Tendril t in Tendrils) if (!t.Dead && Cell(t.Pos) == cell) return t;
            return null;
        }
    }
}
