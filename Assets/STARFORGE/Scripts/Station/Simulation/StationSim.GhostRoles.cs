using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A sleeper a ghost can wake up in (BM /obj/effect/mob_spawn with a ghost role).</summary>
    public class GhostRole
    {
        public string Id, Name, Short, Flavour, Important;
        public Vector2 At;
        public bool Taken;
        public string Where;
    }

    /// <summary>
    /// Ghost roles (BM code/game/objects/structures/ghost_role_spawners.dm, the "Spawners" menu of a ghost): the dead
    /// pick a free sleeper and wake up in it as someone new, with their own character's looks (can_load_appearance).
    ///   - Hermit (/obj/effect/mob_spawn/human/hermit, "malfunctioning cryostasis sleeper"): on the planetoid, in BM's
    ///     space hermit's home. One of four pasts at random (BM Initialize: the trader's assistant, the exile from the
    ///     Tiger cooperative, the doctor who fled Nanotrasen, the one who pressed the red button), the outfit that goes
    ///     with it, and the kit at the home to build the rest (sheets, boards, tools, an autolathe, generators).
    /// The sleeper is used up once taken (BM: an empty cryostasis sleeper is left).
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
            if (Map.File.levelPoints == null) return;
            foreach (StationNamedPoint p in Map.File.levelPoints)
            {
                if (p.name != "ghostrole_hermit") continue;
                Vector2 at = new Vector2(p.x + 0.5f, p.y + 0.5f);
                StationSector s = SectorAt(at);
                GhostRoles.Add(new GhostRole
                {
                    Id = "hermit", Name = "Отшельник", At = at,
                    Where = Planet != null ? Planet.name : (s != null ? s.name : "планетоид"),
                    Short = "Вы застряли в этом безбожном месте.",
                    Flavour = "Каждый день вы еле сводите концы с концами. Всё, чего вы хотите, — почувствовать мягкую траву между пальцами и свежий воздух Земли. Эти мысли развеивает воспоминание о том, как вы сюда попали: ",
                    Important = "Вы не антагонист. Станция о вас не знает. В убежище есть металл, стекло, платы, инструменты, автолат и генераторы: стройте сами.",
                });
            }
        }

        /// <summary>A ghost wakes in the sleeper: a new person with the player's character's looks, the old body left
        /// where it lies. Returns the new crew member (null with an error in why).</summary>
        public CrewMember TakeGhostRole(GhostRole r, CharacterProfile looks, out string why)
        {
            why = null;
            if (r == null || r.Taken) { why = "Эту роль уже заняли."; return null; }
            JobDef job = new JobDef { id = "hermit", title = "Hermit", name = r.Name, department = "civilian", slots = 99, access = new int[0], color = "#9c8a6a" };
            int past = rng.Next(HermitPasts.Length);
            List<OutfitItem> outfit = new List<OutfitItem>();
            string[] o = HermitOutfits[past];
            outfit.Add(new OutfitItem { slot = "uniform", type = o[0] });
            outfit.Add(new OutfitItem { slot = "shoes", type = o[1] });
            outfit.Add(new OutfitItem { slot = "back", type = o[2] });
            if (o.Length > 3) outfit.Add(new OutfitItem { slot = "suit", type = o[3] });
            job.outfit = outfit.ToArray();
            job.backpack = new[] { "/obj/item/flashlight", "/obj/item/kitchen/knife/combat/survival" };
            CharacterProfile p = looks != null ? looks.Clone() : new CharacterProfile();
            CrewMember c = AddMember(p, job, false);
            c.Position = r.At;
            c.Path.Clear();
            c.Credits = 0;
            r.Taken = true;
            c.GhostRoleText = r.Short + " " + r.Flavour + HermitPasts[past] + "\n" + r.Important;
            Effect("anim:fx_point", r.At + new Vector2(0f, 0.6f), r.At, new Color(0.7f, 0.85f, 1f), 0.6f);
            return c;
        }
    }
}
