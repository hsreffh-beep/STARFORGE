using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class SlimeColour { public string name, extract; public string[] mutations = new string[0]; }
    [Serializable]
    public class SlimeReaction
    {
        public string id, name, colour;
        public ReagentAmount[] required = new ReagentAmount[0], results = new ReagentAmount[0];
        public string[] items = new string[0];
        public int count = 1;
        public bool slime, monkey;
    }
    [Serializable] class SlimeFile { public SlimeColour[] colours = new SlimeColour[0]; public SlimeReaction[] reactions = new SlimeReaction[0]; }

    /// <summary>A slime or a monkey (BM simple_animal/slime, carbon/monkey) wandering the xenobiology pens.</summary>
    public class Creature
    {
        public int Id;
        public string Kind;          // "slime", "monkey"
        public string Colour = "grey";
        public bool Adult, Dead, Processed;
        public float Nutrition = 700f, Health = 150f, MutationChance = 30f;
        public int AmountGrown;
        public Vector2 Position, Velocity, Goal;
        public CrewMember PreyCrew;
        public Creature PreyAnimal;
        public float LifeTimer, WanderTimer;
        /// <summary>Fauna (StationSim.Fauna): its BM type, its name, where it lives, which way it faces (S N E W).</summary>
        public string Type, Label;
        public Vector2 Home, TentacleAt;
        public int Facing;
        public float AttackTimer, SpecialTimer, Hurt, Telegraph, AttackAnim;
        public float Windup, Recover;   // a melee swing: the wind-up you can see and step out of, then the recovery
        // medibot (StationSim.Medbot)
        public bool MedOn;                    // BM on: a click nearby switches the bot off and on
        public CrewMember Patient;            // the one it is walking to (synced: the game shows the name)
        public float MedTimer;                // a shared cooldown: no chatter, one radio declare per minute
        public ReagentHolder Kit;             // its synthesized chemistry (never synced, server-side only)
        // bots (StationSim.Bots): secbot, firebot and cleanbot share the medibot's creature path
        public bool BotOn = true;             // BM on: the panel switches the bot off and on
        public bool BotLocked;                // BM locked: only a card with robotics access changes anything
        public bool BotPatrol = true;         // BM auto_patrol: walk its own department between jobs
        public bool BotStationary;            // BM stationary_mode: stand where it was left
        public string BotDept;
        public AccessSet BotAccess;           // the department's job access, copied at spawn
        public List<Int2> BotPatrolPoints;    // the reachable floor of its own area
        public List<Int2> BotPath;
        public int BotPathIndex;
        public Int2 BotPathGoal;
        public float BotRepath, BotSayTimer, BotScanTimer, BotActTimer, BotPatrolWait;
        public CrewMember BotTargetCrew;      // secbot: the wanted suspect; firebot: who is burning
        public bool BotHasCell;
        public Int2 BotTargetCell;
        public int BotArrests;
        public bool BotWorking;               // cleanbot: on its way to a mess; floorbot: laying a tile
        public float BotHonk;                 // honkbot: the sensor blink and the horn (sprite)
        public bool BotOpen;                  // BM open: the maintenance panel is off (repairs and upgrades work)
        public bool BotUpgMop;                // cleanbot: an advanced mop scrubs faster
        public bool BotUpgBroom;              // cleanbot: a broom walks faster
        public bool BotUpgBrute;              // medbot: chem master board, salicylic acid for brute
        public bool BotUpgOxy;                // medbot: chem dispenser board, salbutamol for oxygen
        public bool BotUpgBurn;               // medbot: cryo tube board, oxandrolone for burns
        public bool BotUpgTox;                // medbot: sleeper board, pentetic acid for toxins
        /// <summary>How high it flies (the ash drake's swoop): 0 on the ground, 1 out of reach.</summary>
        public float Lift;
        public float Trust;            // SierraBay12 taming: 0-100 (StationSim.Taming)
        public CrewMember Feeder, Owner;
        public bool Stay;
        public string Name { get { return Kind == "fauna" ? Label : Kind == "medbot" ? "Медбот" : Kind == "secbot" ? "Секбот" : Kind == "firebot" ? "Пожарный бот" : Kind == "cleanbot" ? "Уборочный бот" : Kind == "honkbot" ? "Хонкбот" : Kind == "floorbot" ? "Флорбот" : Kind == "monkey" ? "обезьяна" : (Adult ? "взрослый " : "маленький ") + Colour + " слайм"; } }
    }

    /// <summary>
    /// Xenobiology after BM (simple_animal/slime): slimes get hungry (15 % per life tick lose 1 nutrition, adults 2),
    /// hunt when below their grow line (25 %) or their hunger line, latch on and feed (+7..15 nutrition a tick, the
    /// victim takes clone/toxin damage), above the grow line they spend 20 nutrition per growth step; ten steps make a
    /// baby an adult and an adult splits into four babies, each mutating with mutation_chance into one of the four
    /// colours of the BM mutation table. The slime processor turns dead slimes into extracts; extracts react with
    /// reagents (plasma, blood, water…) as in slime_extracts.dm. Monkey cubes in water become monkeys.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<Creature> Creatures = new List<Creature>();
        int nextCreatureId = 1;
        static SlimeFile slimeData;

        static SlimeFile SlimeData
        {
            get
            {
                if (slimeData != null) return slimeData;
                TextAsset t = Resources.Load<TextAsset>("Data/slimes");
                slimeData = t != null ? JsonUtility.FromJson<SlimeFile>(t.text) : new SlimeFile();
                return slimeData;
            }
        }

        public static SlimeColour ColourDef(string c) { return Array.Find(SlimeData.colours, x => x.name == c); }
        public static int SlimeReactionCount { get { return SlimeData.reactions.Length; } }

        public Creature SpawnCreature(string kind, Vector2 at, string colour)
        {
            Creature c = new Creature { Id = nextCreatureId++, Kind = kind, Position = at, Goal = at, Colour = colour ?? "grey" };
            if (kind == "monkey") { c.Health = 100f; c.Nutrition = 0f; }
            Creatures.Add(c);
            return c;
        }

        /// <summary>Two grey babies in the xenobiology pens at round start (BM maps start the lab empty but with cubes and a grey core).</summary>
        void InitXenobio()
        {
            StationArea lab = Array.Find(Map.File.areas, a => a.name == "Xenobiology Lab");
            if (lab == null) return;
            int li = Array.IndexOf(Map.File.areas, lab);
            List<Int2> tiles = new List<Int2>();
            for (int i = 0; i < Map.File.area.Length; i++)
            {
                if (Map.File.area[i] != li) continue;
                Int2 c = Map.FromIndex(i);
                if (!Map.IsSolid(c.x, c.y) && Map.File.turfKind[i] == StationFile.TurfFloor) tiles.Add(c);
            }
            for (int k = 0; k < 2 && tiles.Count > 0; k++)
            {
                Int2 t = tiles[rng.Next(tiles.Count)];
                SpawnCreature("slime", new Vector2(t.x + 0.5f, t.y + 0.5f), "grey");
            }
        }

        float SlimeMax(Creature s) { return s.Adult ? 1200f : 1000f; }
        float SlimeGrow(Creature s) { return s.Adult ? 1000f : 800f; }
        float SlimeHunger(Creature s) { return s.Adult ? 600f : 500f; }

        void TickCreatures(float dt)
        {
            for (int k = Creatures.Count - 1; k >= 0; k--)
            {
                Creature c = Creatures[k];
                if (c.Dead) continue;
                if (c.Health <= 0f)
                {
                    if (c.Kind == "fauna") { FaunaDef fd = FaunaOf(c.Type); if (fd != null) FaunaDies(c, fd); else c.Dead = true; continue; }
                    c.Dead = true; c.PreyCrew = null; c.PreyAnimal = null; continue;
                }
                c.LifeTimer += dt;
                bool life = c.LifeTimer >= 2f;
                if (life) c.LifeTimer -= 2f;
                if (c.AttackAnim > 0f) c.AttackAnim -= dt;
                if (c.Kind == "fauna" && FaunaAsleep(c)) continue;   // nobody within 40 tiles: it rests where it is
                if (c.Kind == "slime") TickSlime(c, dt, life); else if (c.Kind == "fauna") TickFauna(c, dt); else if (c.Kind == "medbot") TickMedbot(c, dt, life);
                else if (IsBotKind(c.Kind) && c.Kind != "medbot") TickBot(c, dt, life); else TickMonkey(c, dt);
            }
            TickFaunaFoes(dt);
            TickAshWalkers(dt);
            TickTentacles(dt);
            TickBossHazards(dt);
            TickTendrils(dt);
            TickHearths(dt);
            TickLampLooks();
            TickBlueprints();
        }

        const float CreatureRadius = 0.28f;

        /// <summary>Can a creature cross from one tile to the next: walls, window edges, closed doors; a diagonal needs
        /// one of the two orthogonal ways open (no slipping through wall corners).</summary>
        bool CreatureStepOk(Int2 a, Int2 b)
        {
            if (a == b) return true;
            if (!Map.InBounds(b.x, b.y) || Map.IsSolid(b.x, b.y) || (Map.Hazard(b.x, b.y) && !Map.Hazard(a.x, a.y))) return false;   // no walking into lava
            DoorState door = Map.DoorAt(b.x, b.y);
            if (door != null && !door.Open) return false;
            if (Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) == 2)
            {
                Int2 h = new Int2(b.x, a.y), v = new Int2(a.x, b.y);
                return (CreatureStepOk(a, h) && CreatureStepOk(h, b)) || (CreatureStepOk(a, v) && CreatureStepOk(v, b));
            }
            return !Map.EdgeBlocked(a.x, a.y, b.x, b.y);
        }

        /// <summary>The body (a circle of CreatureRadius) at p fits: its centre tile and the tiles its edge reaches.</summary>
        bool CreatureFits(Vector2 from, Vector2 p)
        {
            Int2 a = Cell(from);
            if (!CreatureStepOk(a, Cell(p))) return false;
            for (int i = 0; i < 4; i++)
            {
                Vector2 probe = p + FacingVec(i) * CreatureRadius;
                if (!CreatureStepOk(Cell(p), Cell(probe))) return false;
            }
            return true;
        }

        void MoveCreature(Creature c, Vector2 to, float speed, float dt)
        {
            Vector2 d = to - c.Position;
            if (d.magnitude < 0.1f) { c.Velocity = Vector2.zero; return; }
            Vector2 step = d.normalized * Mathf.Min(d.magnitude, Mathf.Min(speed * dt, 0.3f));   // never more than a third of a tile at once
            Vector2 start = c.Position;
            if (CreatureFits(c.Position, c.Position + step)) c.Position += step;
            else
            {
                // slide along the wall: the free axis alone
                bool moved = false;
                if (Mathf.Abs(step.x) > 0.0001f && CreatureFits(c.Position, c.Position + new Vector2(step.x, 0f))) { c.Position += new Vector2(step.x, 0f); moved = true; }
                if (Mathf.Abs(step.y) > 0.0001f && CreatureFits(c.Position, c.Position + new Vector2(0f, step.y))) { c.Position += new Vector2(0f, step.y); moved = true; }
                if (!moved) c.Goal = c.Position;
            }
            c.Velocity = (c.Position - start) / Mathf.Max(dt, 0.001f);
        }

        void Wander(Creature c, float dt, float speed)
        {
            c.WanderTimer -= dt;
            if (c.WanderTimer <= 0f)
            {
                c.WanderTimer = 2f + Random01 * 4f;
                c.Goal = c.Position + new Vector2(Random01 * 4f - 2f, Random01 * 4f - 2f);
            }
            MoveCreature(c, c.Goal, speed, dt);
        }

        void TickMonkey(Creature c, float dt) { Wander(c, dt, 1.2f); }

        void TickSlime(Creature s, float dt, bool life)
        {
            // Feeding: latched on the victim.
            if (s.PreyAnimal != null || s.PreyCrew != null)
            {
                Vector2 vp = s.PreyAnimal != null ? s.PreyAnimal.Position : s.PreyCrew.Position;
                if (CreatureStepOk(Cell(s.Position), Cell(vp))) s.Position = vp + new Vector2(0f, 0.15f);
                else { s.PreyAnimal = null; s.PreyCrew = null; return; }   // torn off at a door or a wall edge
                if (!life) return;
                bool done;
                if (s.PreyAnimal != null)
                {
                    s.PreyAnimal.Health -= RandRange(2, 5) + RandRange(1, 3);
                    done = s.PreyAnimal.Health <= 0f;
                    if (done) s.PreyAnimal.Dead = true;
                }
                else
                {
                    CrewMember v = s.PreyCrew;
                    if (!v.IsSilicon && !HasTrait(v, "ROBOTIC_LIMBS")) { v.Tox += RandRange(2, 5) + RandRange(1, 3); Pain(v, 5f); }
                    done = v.Dead || (v.Position - s.Position).magnitude > 1.5f;
                }
                s.Nutrition = Mathf.Min(SlimeMax(s), s.Nutrition + RandRange(7, 16));
                s.Health = Mathf.Min(s.Adult ? 200f : 150f, s.Health + 3f);
                if (done) { s.PreyAnimal = null; s.PreyCrew = null; }
                return;
            }
            if (life) SlimeNutrition(s);
            bool hungry = (s.Nutrition < SlimeGrow(s) && Random01 < 0.25f) || s.Nutrition < SlimeHunger(s);
            if (hungry)
            {
                // Monkeys first; people only when starving.
                Creature monkey = null;
                float bd = 49f;
                foreach (Creature m in Creatures)
                {
                    if (m.Kind != "monkey" || m.Dead) continue;
                    float d = (m.Position - s.Position).sqrMagnitude;
                    if (d < bd && CanSee(s.Position, m.Position, 7f)) { bd = d; monkey = m; }
                }
                if (monkey != null)
                {
                    MoveCreature(s, monkey.Position, 1.6f, dt);
                    if ((monkey.Position - s.Position).magnitude < 0.6f && !Creatures.Exists(o => o.PreyAnimal == monkey)) s.PreyAnimal = monkey;
                    return;
                }
                if (s.Nutrition < (s.Adult ? 300f : 200f))
                {
                    CrewMember v = null;
                    float vd = 25f;
                    foreach (CrewMember p in Crew)
                    {
                        if (p.Dead || p.IsSilicon || p.InMachine != null) continue;
                        float d = (p.Position - s.Position).sqrMagnitude;
                        if (d < vd && CanSee(s.Position, p.Position, 5f)) { vd = d; v = p; }
                    }
                    if (v != null)
                    {
                        MoveCreature(s, v.Position, 1.6f, dt);
                        if ((v.Position - s.Position).magnitude < 0.6f) { s.PreyCrew = v; Notice("Слайм присасывается к " + v.FirstName + "!", v); }
                        return;
                    }
                }
            }
            Wander(s, dt, 0.9f);
        }

        /// <summary>BM handle_nutrition: hunger, growth steps, evolving and splitting.</summary>
        void SlimeNutrition(Creature s)
        {
            if (Random01 < 0.15f) s.Nutrition -= 1f + (s.Adult ? 1f : 0f);
            if (s.Nutrition <= 0f && Random01 < 0.75f) s.Health -= RandRange(0, 6);
            else if (s.Nutrition >= SlimeGrow(s) && s.AmountGrown < 10) { s.Nutrition -= 20f; s.AmountGrown++; }
            if (s.AmountGrown >= 10)
            {
                if (!s.Adult) { s.Adult = true; s.AmountGrown = 0; s.Health = 200f; Sfx("bamf", s.Position); }
                else SlimeSplit(s);
            }
        }

        public List<Creature> SlimeSplit(Creature s)
        {
            List<Creature> babies = new List<Creature>();
            SlimeColour def = ColourDef(s.Colour);
            for (int i = 0; i < 4; i++)
            {
                string colour = s.Colour;
                if (s.MutationChance >= 100f) colour = "rainbow";
                else if (def != null && def.mutations.Length >= 4 && Random01 * 100f < s.MutationChance) colour = def.mutations[rng.Next(4)];
                if (ColourDef(colour) == null) colour = s.Colour;
                Creature b = SpawnCreature("slime", s.Position + (i == 0 ? Vector2.zero : RandInCircle() * 0.6f), colour);
                b.MutationChance = Mathf.Clamp(s.MutationChance + RandRange(-5, 6), 0f, 100f);
                babies.Add(b);
            }
            Creatures.Remove(s);
            Sfx("bamf", s.Position);
            return babies;
        }

        public Creature CreatureAt(Vector2 w, float r)
        {
            Creature best = null;
            float bd = r * r;
            foreach (Creature c in Creatures)
            {
                float d = (c.Position - w).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>Hitting a slime or a monkey (any weapon; BM slimes also hate water and cold, not modelled).</summary>
        public string HitCreature(CrewMember a, Creature c, ItemEntity w)
        {
            if ((c.Position - a.Position).magnitude > 1.6f) return "Слишком далеко.";
            float dmg = w != null ? Mathf.Max(5f, w.Def.force) : 6f;
            c.Health -= dmg;
            a.SetFacing(c.Position - a.Position);
            a.AttackAnim = 0.22f;
            a.AttackDir = (c.Position - a.Position).normalized;
            SwingTrail(a, c.Position - new Vector2(0f, 0.25f), w);
            Sfx(w != null ? "genhit" : "punch", c.Position);
            if (c.Kind == "fauna") { FaunaStruck(a, c); return c.Dead ? Cap(c.Name) + " погибает." : null; }
            if (IsBotKind(c.Kind))
            {
                if (c.Health > 0f) return null;
                c.Dead = true;
                BotExplode(c);   // BM explode: the bot comes apart into its parts
                return c.Name + " разлетается на части!";
            }
            if (c.Health <= 0f) { c.Dead = true; c.PreyCrew = null; c.PreyAnimal = null; return c.Name + " погибает."; }
            return null;
        }

        /// <summary>BM slime processor: every dead slime nearby gives its extract; the monkey recycler turns dead monkeys into cubes.</summary>
        public string ProcessCreatures(Vector2 at, bool slimes)
        {
            int n = 0;
            foreach (Creature c in Creatures.ToArray())
            {
                if (!c.Dead || (c.Position - at).magnitude > 6f || (c.Kind == "slime") != slimes) continue;
                Creatures.Remove(c);
                if (slimes)
                {
                    SlimeColour def = ColourDef(c.Colour);
                    ItemDef ex = def != null ? Content.Item(def.extract) : null;
                    if (ex != null) { SpawnItem(ex, at + new Vector2(0f, -0.6f), true); n++; }
                }
                else
                {
                    ItemDef cube = Content.Item("/obj/item/reagent_containers/food/snacks/cube/monkey");
                    if (cube != null) { SpawnItem(cube, at + new Vector2(0f, -0.6f), true); n++; }
                }
            }
            Sfx("hiss", at);
            return n == 0 ? (slimes ? "Рядом нет мёртвых слаймов." : "Рядом нет мёртвых обезьян.") : (slimes ? "Экстрактов: " + n + "." : "Обезьяньих кубиков: " + n + ".");
        }

        public static bool IsMonkeyCube(ItemDef d) { return d.type.StartsWith("/obj/item/reagent_containers/food/snacks/cube/monkey"); }
        public static bool IsSlimeExtract(ItemDef d) { return d.type.StartsWith("/obj/item/slime_extract/"); }

        /// <summary>A monkey cube in water becomes a monkey (BM cube Expand on water).</summary>
        public Creature ExpandCube(ItemEntity cube, Vector2 at)
        {
            Destroy(cube);
            Sfx("bamf", at);
            return SpawnCreature("monkey", at, null);
        }

        /// <summary>Reagents put into a slime extract: the BM extract reaction for its colour (results, items, a new slime...).</summary>
        public string SlimeExtractReact(CrewMember c, ItemEntity extract)
        {
            ReagentHolder h = HolderOf(extract);
            if (h == null) return null;
            string colour = extract.Def.type.Substring("/obj/item/slime_extract/".Length);
            foreach (SlimeReaction r in SlimeData.reactions)
            {
                if (r.colour.Replace(" ", "") != colour) continue;
                bool ok = r.required.Length > 0;
                foreach (ReagentAmount need in r.required) if (h.Amount(need.id) < need.amount) ok = false;
                if (!ok) continue;
                foreach (ReagentAmount need in r.required) h.Remove(need.id, need.amount);
                Vector2 at = extract.Holder != null ? extract.Holder.Position : extract.Pos;
                foreach (ReagentAmount res in r.results) h.Add(res.id, res.amount, AtmosGrid.T20C);
                foreach (string it in r.items)
                {
                    ItemDef d = Content.Item(it);
                    for (int k = 0; k < Mathf.Max(1, r.count) && d != null; k++) SpawnItem(d, at + RandInCircle() * 0.4f, true);
                }
                if (r.slime) SpawnCreature("slime", at, colour == "grey" ? "grey" : r.colour);
                if (r.monkey) SpawnCreature("monkey", at, null);
                extract.Uses--;
                if (extract.Uses <= 0 && r.results.Length == 0) Destroy(extract);
                Sfx("bamf", at);
                return "Экстракт реагирует: " + r.name + ".";
            }
            return null;
        }
    }
}
