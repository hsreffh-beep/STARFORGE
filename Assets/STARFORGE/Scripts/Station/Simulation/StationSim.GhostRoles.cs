﻿using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A sleeper, shell or spot a ghost can wake up in (BM /obj/effect/mob_spawn with a ghost role).</summary>
    public class GhostRole
    {
        public string Id, Name, Short, Flavour, Important, Where, Species;
        public Vector2 At;
        public int Uses = 1;
        public bool Taken { get { return Uses == 0; } }
        public string[] Slots = new string[0], Items = new string[0], Backpack = new string[0];
        public bool Hermit;
        public string Faction;
        public StationSim.AshNest Nest;
    }

    /// <summary>
    /// Ghost roles (BM code/game/objects/structures/ghost_role_spawners.dm, the ghost's "Spawners" menu): the dead
    /// pick a free spawner and wake up in it as someone new, with their own character's looks (can_load_appearance).
    ///   - every ghost-role spawner on the maps (Tools/import_station.py collect_ghost_roles: the sleepers of Lavaland's
    ///     ruins, the space ruins, CentCom...) with BM's own name, story, rules and outfit;
    ///   - the hermit (/obj/effect/mob_spawn/human/hermit) on the planetoid, one of BM's four pasts at random with its
    ///     outfit, in a home stocked to build the rest (sheets, boards, tools, an autolathe, generators);
    ///   - STARFORGE's own, placed each shift: a castaway of a crashed pod far out on the planetoid, a lone
    ///     xenoarchaeologist down in the dig cave, an astronaut adrift on a derelict in a space sector.
    /// A spawner is used up once its uses run out (BM: an empty sleeper is left).
    /// </summary>
    public partial class StationSim
    {
        public readonly List<GhostRole> GhostRoles = new List<GhostRole>();

        static readonly string[] HermitPasts =
        {
            "вы были помощником на небольшой торговой станции в нескольких секторах отсюда. Рейдеры напали на ваше судно, и в спасательном отсеке оставалась всего одна капсула. Так или иначе, вы спаслись — но не забудете испуганных лиц в момент вашего отлёта.",
            "вы изгнанник из кооператива «Тигр». Их технологический фанатизм заставил вас усомниться в их вере, и вас сочли еретиком. За несколько часов до казни друг сумел достать для вас капсулу и запустил её. Вы очнулись, когда приземлились, и с тех пор выживаете.",
            "вы были врачом на одной из станций Nanotrasen, но оставили позади тиранию корпорации. Вам не хватает чистого воздуха и тёплых полов — но лучше здесь, чем там.",
            "друзья подшучивали, что вы «играете не с полной колодой». На экскурсии по исследовательскому комплексу вы оказались один в спасательной капсуле и увидели большую красную кнопку. После быстрого и ужасающего полёта вы оказались здесь. С тех пор вы поумнели.",
        };
        static readonly string[][] HermitOutfits =
        {
            new[] { "/obj/item/clothing/under/misc/assistantformal", "/obj/item/clothing/shoes/sneakers/black", "/obj/item/storage/backpack" },
            new[] { "/obj/item/clothing/under/rank/prisoner", "/obj/item/clothing/shoes/sneakers/orange", "/obj/item/storage/backpack" },
            new[] { "/obj/item/clothing/under/rank/medical/doctor", "/obj/item/clothing/shoes/sneakers/black", "/obj/item/storage/backpack/medic", "/obj/item/clothing/suit/toggle/labcoat" },
            new[] { "/obj/item/clothing/under/color/grey/glorf", "/obj/item/clothing/shoes/sneakers/black", "/obj/item/storage/backpack" },
        };

        void InitGhostRoles()
        {
            GhostRoles.Clear();
            StationFile f = Map.File;
            bool hermitFromMap = false;
            // the spawners on the maps
            if (f.ghostRoles != null)
                foreach (StationGhostRole g in f.ghostRoles)
                {
                    if (!Map.InBounds(g.x, g.y) || Map.Away(g.x + g.y * Map.Width) || !g.type.StartsWith("/obj/effect/mob_spawn/human")) continue;   // a ruin not here this shift; non-humans later
                    Vector2 at = new Vector2(g.x + 0.5f, g.y + 0.5f);
                    bool hermit = g.type.EndsWith("/hermit");
                    hermitFromMap |= hermit;
                    StationSector s = SectorAt(at);
                    StationArea a = Map.AreaAt(g.x, g.y);
                    GhostRoles.Add(new GhostRole
                    {
                        Id = g.type, Hermit = hermit, At = at, Uses = g.uses == 0 ? 1 : g.uses,
                        Name = hermit ? "Отшельник" : Nice(g.name),
                        Short = hermit ? "Вы застряли в этом безбожном месте." : g.@short,
                        Flavour = hermit ? "Каждый день вы еле сводите концы с концами. Всё, чего вы хотите, — почувствовать мягкую траву между пальцами и свежий воздух Земли. Эти мысли развеивает воспоминание о том, как вы сюда попали: " : g.flavour,
                        Important = hermit ? "Вы не антагонист. Станция о вас не знает. В убежище есть металл, стекло, платы, инструменты, автолат и генераторы: стройте сами." : g.important,
                        Where = hermit && Planet != null ? Planet.name : (s != null ? s.name : "") + (a != null && !string.IsNullOrEmpty(a.name) ? ", " + a.name : ""),
                        Slots = g.slots ?? new string[0], Items = g.items ?? new string[0], Species = g.species,
                    });
                }
            // the planetoid's hermit when the map's spawner list is older than its home
            if (!hermitFromMap && f.levelPoints != null)
                foreach (StationNamedPoint p in f.levelPoints)
                    if (p.name == "ghostrole_hermit")
                        GhostRoles.Add(new GhostRole
                        {
                            Id = "hermit", Hermit = true, At = new Vector2(p.x + 0.5f, p.y + 0.5f), Name = "Отшельник", Where = Planet != null ? Planet.name : "планетоид",
                            Short = "Вы застряли в этом безбожном месте.",
                            Flavour = "Каждый день вы еле сводите концы с концами. Всё, чего вы хотите, — почувствовать мягкую траву между пальцами и свежий воздух Земли. Эти мысли развеивает воспоминание о том, как вы сюда попали: ",
                            Important = "Вы не антагонист. Станция о вас не знает. В убежище есть металл, стекло, платы, инструменты, автолат и генераторы: стройте сами.",
                        });
            AddOwnGhostRoles();
        }

        static string Nice(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Неизвестная роль";
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        /// <summary>STARFORGE's own ghost roles, placed for the shift.</summary>
        void AddOwnGhostRoles()
        {
            System.Random r = new System.Random(Seed * 13 + 5);
            // a castaway on the planetoid, far from the hermit (the two may meet)
            if (Planet != null && planetGround.Count > 0)
            {
                GhostRole h = GhostRoles.Find(g => g.Hermit);
                Vector2 home = h != null ? h.At : PlanetSector != null ? new Vector2(PlanetSector.x + PlanetSector.w * 0.5f, PlanetSector.y + PlanetSector.h * 0.5f) : Vector2.zero;
                for (int tries = 0; tries < 400; tries++)
                {
                    int i = planetGround[r.Next(planetGround.Count)];
                    int x = i % Map.Width, y = i / Map.Width;
                    if (Map.IsSolid(x, y) || (new Vector2(x, y) - home).magnitude < 40f) continue;
                    GhostRoles.Add(new GhostRole
                    {
                        Id = "sf_castaway", Name = "Потерпевший крушение", At = new Vector2(x + 0.5f, y + 0.5f), Where = Planet.name,
                        Short = "Ваша спасательная капсула разбилась о поверхность чужого мира.",
                        Flavour = "Вы летели на грузовом судне, когда двигатель взорвался. Капсула отстрелилась, вошла в атмосферу и рухнула здесь. Связи нет, еды на пару дней. Где-то на этом планетоиде, говорят, живёт отшельник — найдите его или выживайте сами.",
                        Important = "Вы не антагонист. Охотьтесь, ищите укрытие и людей.",
                        Slots = new[] { "uniform", "shoes", "back" }, Items = new[] { "/obj/item/clothing/under/misc/overalls", "/obj/item/clothing/shoes/workboots", "/obj/item/storage/backpack" },
                        Backpack = new[] { "/obj/item/storage/box/survival", "/obj/item/flashlight/flare", "/obj/item/kitchen/knife/combat/survival", "/obj/item/gps", "/obj/item/storage/firstaid/regular" },
                    });
                    break;
                }
            }
            // a lone xenoarchaeologist in the dig cave
            StationNamedPoint cave = System.Array.Find(Map.File.levelPoints ?? new StationNamedPoint[0], p => p.name == "xenoarch");
            if (cave != null)
                GhostRoles.Add(new GhostRole
                {
                    Id = "sf_xenoarch", Name = "Ксеноархеолог-одиночка", At = new Vector2(cave.x + 1.5f, cave.y + 0.5f), Where = "Ксеноархеология: нижний уровень",
                    Short = "Вы спустились в пещеру за находками и остались здесь дольше, чем собирались.",
                    Flavour = "Аванпост наверху давно не отвечает на ваши вызовы, а породы здесь хранят то, что старше человечества. Вы копаете, чистите и описываете. Иногда кажется, что артефакты отвечают.",
                    Important = "Вы не антагонист. Находки можно отнести на аванпост или станции.",
                    Slots = new[] { "uniform", "shoes", "back", "belt" }, Items = new[] { "/obj/item/clothing/under/rank/rnd/scientist", "/obj/item/clothing/shoes/workboots", "/obj/item/storage/backpack", "/obj/item/storage/belt/xenoarch" },
                    Backpack = new[] { "/obj/item/pickaxe", "/obj/item/xenoarch/clean/brush/basic", "/obj/item/xenoarch/clean/hammer/cm1", "/obj/item/xenoarch/help/scanner", "/obj/item/flashlight/lantern", "/obj/item/storage/box/survival" },
                });
            // an astronaut adrift on a derelict
            foreach (KeyValuePair<StationSector, string> kv in SectorContent)
            {
                if (kv.Value == "empty" || kv.Value == "asteroids") continue;
                StationSector s = kv.Key;
                Vector2 c = new Vector2(s.x + s.w * 0.5f, s.y + s.h * 0.5f);
                Vector2 best = Vector2.zero;
                float bd = float.MaxValue;
                for (int y = s.y; y < s.y + s.h; y++)
                    for (int x = s.x; x < s.x + s.w; x++)
                    {
                        if (!Map.InBounds(x, y) || Map.File.turfKind[x + y * Map.Width] != StationFile.TurfFloor || Map.IsSolid(x, y)) continue;
                        float d = (new Vector2(x, y) - c).sqrMagnitude;
                        if (d < bd) { bd = d; best = new Vector2(x + 0.5f, y + 0.5f); }
                    }
                if (bd == float.MaxValue) continue;
                GhostRoles.Add(new GhostRole
                {
                    Id = "sf_astronaut", Name = "Дрейфующий космонавт", At = best, Where = s.name,
                    Short = "Вы очнулись в скафандре на обломках, что дрейфуют в пустом секторе.",
                    Flavour = "Последнее, что вы помните, — сигнал тревоги и удар. Корабль разорвало, вы уцелели в его обломке. В баллоне кислород на несколько часов, вдали видна станция.",
                    Important = "Вы не антагонист. Доберитесь до станции или устройтесь здесь.",
                    Slots = new[] { "uniform", "shoes", "suit", "head", "mask", "back", "suit_storage" },
                    Items = new[] { "/obj/item/clothing/under/color/grey", "/obj/item/clothing/shoes/sneakers/black", "/obj/item/clothing/suit/space/eva", "/obj/item/clothing/head/helmet/space/eva", "/obj/item/clothing/mask/breath", "/obj/item/storage/backpack", "/obj/item/tank/internals/oxygen" },
                    Backpack = new[] { "/obj/item/radio", "/obj/item/flashlight/flare", "/obj/item/storage/box/survival" },
                });
                break;
            }
        }

        /// <summary>BM /obj/effect/mob_spawn/human/ash_walker: a large egg at each living nest; the ghost hatches as a walker
        /// of the tribe (a lizard in the tribe's wraps, a gladiator's helmet, a bone spear), and the tribe takes them as kin.</summary>
        void AddAshWalkerRoles()
        {
            foreach (AshNest n in AshNests)
            {
                if (n.Broken) continue;
                GhostRoles.Add(new GhostRole
                {
                    Id = "/obj/effect/mob_spawn/human/ash_walker", Name = "Пеплоход", At = n.At + new Vector2(1.5f, -1f), Uses = 2, Faction = "ashwalker", Nest = n,
                    Where = "Лаваленд, гнездо (" + (n.Side == "west" ? "запад" : n.Side == "east" ? "восток" : "племя") + ")",
                    Short = "Вы Пеплоход.",
                    Flavour = "Ваше племя поклоняется матери Некрополю, как вашей Спасительнице и Наставнице. Священные стены дворца Некрополя дали вашему Тендрилу и вашему Роду защиту. Однако на ваши земли спустились скитальцы с далёких Звёзд: их рудокопы накладывают руки на Некрополь. Охота должна быть здравой, цикл должен продолжаться, грядущие поколения должны жить!",
                    Important = "Племя вас не тронет. Приносите тела гнезду: из них вылупляются новые сородичи.",
                    Slots = new[] { "uniform", "head" }, Items = new[] { "/obj/item/clothing/under/costume/gladiator/ash_walker", "/obj/item/clothing/head/helmet/gladiator" },
                    Backpack = new[] { "/obj/item/spear/bonespear" },
                });
            }
        }

        public string GhostRoleUnavailable(GhostRole role)
        {
            if (role == null || !GhostRoles.Contains(role)) return "Роль больше не существует.";
            if (role.Taken) return "Все места уже заняты.";
            if (role.Nest != null && role.Nest.Broken) return "Гнездо разрушено.";
            int x = Mathf.FloorToInt(role.At.x), y = Mathf.FloorToInt(role.At.y);
            if (!Map.InBounds(x, y) || Map.Away(x, y)) return "Место пробуждения недоступно.";
            return null;
        }

        /// <summary>A ghost wakes in the spawner: a new person with the player's character's looks, the old body left
        /// where it lies. Returns the new crew member (null with an error in why).</summary>
        public CrewMember TakeGhostRole(GhostRole r, CharacterProfile looks, out string why)
        {
            why = GhostRoleUnavailable(r);
            if (why != null) return null;
            JobDef job = new JobDef { id = "ghostrole", title = "Ghost role", name = r.Name, department = "civilian", slots = 99, access = new int[0], color = "#9c8a6a" };
            // BM: the off-station Syndicate crews' IDs open their own base (DS-1 'Dune', the listening post): ACCESS_SYNDICATE 150, ACCESS_SYNDICATE_LEADER 151
            string rn = (r.Name ?? "").ToLowerInvariant();
            if (rn.Contains("syndicate") || rn.Contains("синдикат")) job.access = new[] { 150, 151 };
            List<OutfitItem> outfit = new List<OutfitItem>();
            string past = "";
            if (r.Hermit)
            {
                int k = rng.Next(HermitPasts.Length);
                past = HermitPasts[k];
                string[] o = HermitOutfits[k];
                outfit.Add(new OutfitItem { slot = "uniform", type = o[0] });
                outfit.Add(new OutfitItem { slot = "shoes", type = o[1] });
                outfit.Add(new OutfitItem { slot = "back", type = o[2] });
                if (o.Length > 3) outfit.Add(new OutfitItem { slot = "suit", type = o[3] });
                job.backpack = new[] { "/obj/item/flashlight", "/obj/item/kitchen/knife/combat/survival" };
            }
            else
            {
                for (int i = 0; i < r.Slots.Length && i < r.Items.Length; i++) outfit.Add(new OutfitItem { slot = r.Slots[i], type = r.Items[i] });
                job.backpack = r.Backpack;
            }
            job.outfit = outfit.ToArray();
            CharacterProfile p = looks != null ? looks.Clone() : new CharacterProfile();
            if (r.Faction == "ashwalker")
            {
                // BM species/lizard/ashwalker: the tribe's look whatever the ghost's character was
                p.species = "lizard";
                p.skin = new Color(0.42f, 0.5f, 0.28f);
                p.mutant1 = p.skin; p.mutant2 = new Color(0.78f, 0.72f, 0.55f); p.mutant3 = new Color(0.3f, 0.25f, 0.2f);
                p.hair = "bald";
                p.name = CharacterProfile.RandomName(rng, "lizard", p.female);
            }
            CrewMember c = AddMember(p, job, false);
            c.Faction = r.Faction;
            if (job.access.Length > 0)
            {
                // their ID (or a Syndicate one when the outfit has none) carries the base's access
                ItemEntity card = c.IdCard;
                if (card == null)
                {
                    card = SpawnItem("/obj/item/card/id/syndicate", r.At);
                    if (card != null) { RemoveFromCell(card); c.Worn["id"] = card; card.Holder = c; }
                }
                if (card != null) { card.Access = new AccessSet(job.access); card.Registered = p.name; }
            }
            c.Position = r.At;
            c.Path.Clear();
            c.Credits = 0;
            if (r.Uses > 0) r.Uses--;
            c.GhostRoleText = (r.Short ?? "") + "\n" + (r.Flavour ?? "") + past + (string.IsNullOrEmpty(r.Important) ? "" : "\n" + r.Important);
            Effect("anim:fx_point", r.At + new Vector2(0f, 0.6f), r.At, new Color(0.7f, 0.85f, 1f), 0.6f);
            if (r.Hermit) WakeHermitInPod(c);
            return c;
        }
    }
}
