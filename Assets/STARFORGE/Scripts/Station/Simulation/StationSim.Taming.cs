using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Taming animals (SierraBay12 mods/petting_zoo, taming.dm and commanded.dm): trust 0-100, raised by feeding it by hand.
    ///   25 cautious: it leaves alone the one who feeds it; 50 curious: it attacks no one unless provoked;
    ///   75 tamed: it has an owner, follows them, can be told to stay (a click with an empty hand toggles stay and
    ///   follow), and defends its owner from whoever hurts them. Hostile beasts take longer to win over than critters,
    ///   bosses never. A tamed animal that is struck by its owner loses trust.
    /// </summary>
    public partial class StationSim
    {
        public const float TrustCautious = 25f, TrustCurious = 50f, TrustTamed = 75f;

        public string FeedCreature(CrewMember c, Creature cr, ItemEntity food)
        {
            if (cr == null || cr.Kind != "fauna" || cr.Dead || food == null || food.Def.kind != "food") return null;
            FaunaDef d = FaunaOf(cr.Type);
            if (d == null || IsMegafauna(cr.Type)) return "Эту тварь не приручить.";
            if ((cr.Position - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            Unhold(c, food);
            Destroy(food);
            float gain = d.role == "hostile" ? 9f : 18f;
            cr.Trust = Mathf.Min(100f, cr.Trust + gain);
            cr.Feeder = c;
            faunaGrudge.Remove(cr);
            Effect("anim:fx_point", cr.Position + new Vector2(0f, 0.6f), cr.Position, new Color(1f, 0.6f, 0.7f), 0.5f);
            Sfx("eat", cr.Position);
            if (cr.Trust >= TrustTamed && cr.Owner == null)
            {
                cr.Owner = c;
                cr.Stay = false;
                return cr.Label + " теперь ваш(а)! Ходит за вами; клик пустой рукой — «стоять» / «за мной».";
            }
            string mood = cr.Trust >= TrustCurious ? "доверяет вам" : cr.Trust >= TrustCautious ? "присматривается к вам" : "настороженно ест";
            return cr.Label + " " + mood + " (доверие " + Mathf.RoundToInt(cr.Trust) + ").";
        }

        public string CommandPet(CrewMember c, Creature cr)
        {
            if (cr == null || cr.Owner != c || cr.Dead) return null;
            cr.Stay = !cr.Stay;
            Sfx("button", c.Position);
            return cr.Label + (cr.Stay ? ": стоять." : ": за мной.");
        }

        /// <summary>Who a tamed or half-tamed animal will not attack (PickFoe asks).</summary>
        bool SparedByTrust(Creature cr, CrewMember p)
        {
            if (cr.Trust >= TrustCurious) return true;
            return cr.Trust >= TrustCautious && cr.Feeder == p;
        }

        /// <summary>A tamed animal's own behaviour: following its owner, guarding them. True when it acted this tick.</summary>
        bool TickPet(Creature cr, FaunaDef d, float dt)
        {
            if (cr.Owner == null) return false;
            if (cr.Owner.Dead || cr.Trust < TrustTamed) { cr.Owner = null; return false; }
            CrewMember grudge;
            if (faunaGrudge.TryGetValue(cr, out grudge) && grudge != cr.Owner) return false;   // fighting for its owner
            if (cr.Stay) { cr.Velocity = Vector2.zero; return true; }
            Vector2 to = cr.Owner.Position - cr.Position;
            if (to.magnitude > 1.8f) { ChaseCreature(cr, cr.Owner.Position, d.speed, dt); FaceCreature(cr, to); }
            else cr.Velocity = Vector2.zero;
            return true;
        }

        /// <summary>Someone hurt a pet's owner: the pet turns on them.</summary>
        public void PetDefends(CrewMember owner, CrewMember attacker)
        {
            if (owner == null || attacker == null || owner == attacker) return;
            foreach (Creature cr in Creatures)
                if (cr.Owner == owner && !cr.Dead && (cr.Position - owner.Position).sqrMagnitude < 64f) faunaGrudge[cr] = attacker;
        }
    }
}
