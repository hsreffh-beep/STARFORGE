using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum CrewActivity { Idle, Working, Eating, Resting, Wandering, Socializing, Listening, Duty, Order, Emergency, Mischief, Detained }

    /// <summary>What a bot is doing right now (Barotrauma-style objective with stages).</summary>
    public enum ObjKind
    {
        None, Work, Eat, Rest, Wander, Socialize, Listen, Task, Follow, Wait, GoTo, Flee, Respond, Arrest, Escort,
        Warn, IssueWarrant, Mischief, Recharge, SeekHealing, Date, Carry, Antag, Mining, Mail, Phone
    }

    public class Objective
    {
        public ObjKind Kind;
        public Int2 Goal;
        public CrewMember Target;
        public StationTask Task;
        public Machine Machine;
        public SecurityIncident Incident;
        public float Timer;
        public float Age;
        public float Stuck;          // seconds without a path to the goal
        public float Search;         // officers: time until the next camera / sensor check
        public int Stage;
        public string Text = "";
        public bool FromOrder;
        public ItemEntity Mail;       // ObjKind.Mail: the letter being carried to its recipient
        public Machine Dest;          // ObjKind.Mail: the mail dispenser the bag goes to
        public CrewMember OrderedBy;
        public string Mischief;
    }

    public class ItemEntity
    {
        public int Id;
        public ItemDef Def;
        public Vector2 Pos;
        public CrewMember Holder;
        public int Amount = 1;
        public float Charge = 1000f;
        public int Rounds;              // ballistic guns, magazines, ammo boxes, casings
        public bool HasMag;             // detachable magazine in the gun
        public string Origin;   // department the item belongs to (for theft)
        public Machine Container;   // inside a closed closet or suit storage
        public int Mode;            // energy guns: 0 disable, 1 kill (e-gun)
        public float ReadyAt;       // proto-kinetic accelerator: when it has recharged (BM overheat_time)
        public float SmokeLeft = -1f;   // a lit cigarette: 2 s ticks of burning left (-1: never lit)
        public int RadioFreq;           // radios and intercoms: the frequency ×10 (0: FREQ_COMMON 145.9)
        public bool AsmUnsecured, AsmScanning;   // assemblies: unsecured by a screwdriver; a proximity sensor scanning
        public float AsmTime = -1f, AsmRest;     // assemblies: the timer / arming countdown (-1 idle), the sensor's rest
        public bool On;             // flashlights lit, welding visors down, headsets loud, masks pushed down
        public bool Rolled;         // jumpsuit rolled down
        public bool Bloody;         // clothes get blood on them
        public ItemEntity InItem;   // inside a toolbox, box, belt...
        public ModSuitState Mod;    // MOD control units (BM /obj/item/mod/control)
        public MailState Mail;      // envelopes and packages (BM /obj/item/mail)
        public string Label;        // a name given at making it (ChemMaster pills, patches, bottles)
        public bool Tinted;         // painted (BM add_atom_colour: the Color Mate)
        public Color Tint = Color.white;
        public int SigFreq = 1457, SigCode = 30;   // remote signalers: FREQ_SIGNALER 145.7, code 30 (BM defaults)
        public ReagentHolder Chem;  // reagent containers, pills, injectors (BM /datum/reagents)
        public int Uses = 1;        // slime extracts
        public PlantSeed Seed;      // seed packets and grown products: the seed with its stats (null: the type's own)
        public int MiningPoints;    // ID cards: points from the ore redemption machine (BM mining_points)
        public int RpdDir;          // RPD devices: the way a placed device faces (0: where the user looks; BM p_dir)
        public int Matter = -1;     // RCD matter units (-1: not set yet, StationSim.Matter)
        public CardState Cards;     // playing cards: the deck's, the hand's or the card's (StationSim.Cards)
        public int Price;           // a price tag on it (BM custom_price, StationSim.Camera)
        public int Fried;           // deep-fried with this power (BM /datum/component/fried): edible whatever it was
        public GasMix Air;          // gas tanks: air_contents (StationSim.Tanks)
        public bool Muted;          // radios and intercoms: the speaker switched off (BM listening = FALSE)
        public int Sticky;          // wrapped in sticky tape: 1 sticky, 2 super sticky, 3 pointy, 4 super pointy (StationSim.Tape)
        public CrewMember EmbeddedIn;  // stuck in someone
        public ItemEntity Cassette;  // tape recorders: the tape inside (StationSim.Recorder)
        public TapeState TapeData;  // tapes: what is recorded
        public string ImplantSlot;  // implanters and implant cases: "#" + the implant inside (null: not set yet, StationSim.ImplantIn)
        public string Text;         // paper: what is written (null: the type's own text)
        public List<string> Stamps; // paper: the stamp marks on it
        public int Papers = -1;     // paper bins: sheets left (-1: a full bin of 30); hand labelers: labels left
        public float Units { get { return Chem != null ? Chem.Total : 0f; } set { if (Chem == null) { if (value <= 0f) return; Chem = new ReagentHolder(Mathf.Max(value, Def.volume)); } if (Chem.Total <= 0f && value > 0f) Chem.Add(Starforge.Chem.Water, value, AtmosGrid.T20C); else Chem.SetTotal(value); } }
        public string Reagent { get { return Chem != null ? Chem.Describe() : ""; } }
        public readonly List<ItemEntity> Contents = new List<ItemEntity>();
        // a strange rock (StationSim.Xenoarch): where its find lies and how deep it has been dug
        public int XenoBase = -1, XenoSafe, XenoDepth, XenoDug;
        public string XenoFind;
        public AccessSet Access;    // ID cards: the access written on the card
        public string Registered;   // ID cards: owner name and assignment
        public string Assignment;
        public float Fuse = -1f;        // grenades: seconds to go off once armed (-1: not armed)
        public CrewMember PrimedBy;
    }

    public class ChatLine
    {
        public string Text;
        public bool Emote;
        public float Age, Life;
    }

    /// <summary>One person on the station: the player, a bot or a cyborg.</summary>
    public class CrewMember
    {
        public int Id;
        public CharacterProfile Profile;
        public string Language;   // selected language (BM selected_language); null — the spoken one with the highest priority
        public JobDef Job;
        public Personality Traits;
        public bool IsPlayer;
        public bool IsSilicon;
        public string BorgModel = "standard";   // cyborgs: BM robot_module (StationSim.Cyborgs)
        public bool BorgVtec, BorgSelfRepair, BorgLavaproof, BorgLockdown;   // upgrades in; locked down by the robotics console
        public string BodySprite;   // cyborg / mech body instead of a composed human
        public int Credits;

        public Vector2 Position;
        public Vector2 Velocity;
        /// <summary>0 = south, 1 = north, 2 = east, 3 = west (DMI order).</summary>
        public int Facing;

        // Health (SS13 damage types). 100 total = critical, 200 = dead.
        public float Brute, Burn, Oxy, Tox;
        public bool Dead;
        /// <summary>Left the station on the emergency shuttle or a pod (BM: escaped to CentCom). Out of the shift.</summary>
        public bool Evacuated;
        public bool Cryo;
        public float Radiation;          // BM mob radiation (rads): DNA console pulses add to it
        public DnaState Dna;             // genetics (StationSim.Genetics), made the first time it is looked at
        public float CloneLoss;          // BM cloneloss: cellular damage of a body growing back in a clonepod (StationSim.Cloning)
        public float Stutter;            // BM stuttering, Life ticks left
        public ItemEntity CavityItem;    // BM chest cavity_item (the cavity implant surgery)
        public ItemEntity DentalPill;    // BM dental implant: a pill wedged in a tooth, bitten to swallow it
        public bool Pacifist;            // BM pacifism brain trauma (the pacification surgery): no harming anyone
        /// <summary>BM bioware (advanced/bioware): one per kind - ligaments "hooked"/"reinforced", nerves "grounded"/"spliced", circulation "muscled"/"threaded".</summary>
        public string BioLigaments = "", BioNerves = "", BioCirculation = "";
        public bool MouthSewn;           // BM sew_up_the_mouth: TRAIT_MUTE from the stitches                // gone into cryogenic storage (StationSim.CryoStorage): out of the round
        public string EvacuatedOn;
        /// <summary>Aboard a shuttle still in bluespace transit (the arrival at shift start): not on the station yet.</summary>
        public bool InTransit;
        public int Riding = -1;   // the shuttle (StationSim.Shuttles index) carrying them to the other end of its run
        public float Stun;
        public bool Cuffed;
        public bool LewdOptOut, LewdBound, LewdBarrier;
        public float LewdArousal;
        internal float LewdDeviceReadyAt;
        public int LewdTies;                // rope ties drawn on the body (AdultCatalog.Tie* bits); tied legs set LewdBound
        internal float LewdAfterglowUntil;  // no second climax before this
        public CrewMember EscortedBy;
        public CrewMember LastAttacker;
        public float LastAttackTime;
        public float BrigTimer;
        public float Integrity = 100f;   // silicons
        public float Charge = 100f;      // silicons

        // Combat (BlueMoon): intents, target zone, stamina, knockdown, grabs.
        public int Intent;               // 0 help, 1 disarm, 2 grab, 3 harm
        public string Zone = "chest";    // head, chest, l_arm, r_arm, l_leg, r_leg
        public float StaminaLoss;        // 100 = stamina crit
        public float StaminaRegenDelay;
        public float StamCrit;           // seconds on the floor, unable to act (talking is fine)
        public float Knockdown;
        public float Sleeping;           // BM sleeping status, seconds left (StationSim.Dreams)
        public bool Resting;
        public bool Fractured;           // broken ribs: faster suffocation in crit
        public float Thirst;
        public CrewMember Grabbing;
        public CrewMember GrabbedBy;
        public int GrabLevel;            // 1 passive, 2 aggressive, 3 choke
        public float GrabCooldown;
        public float ResistCooldown;
        public bool Walking;
        public Int2 TrapCell = new Int2(-1, -1);   // the tile last checked for a mousetrap underfoot
        public float MechIntegrity;      // APLU Ripley armour while piloting
        public readonly List<ItemEntity> MechCargo = new List<ItemEntity>();   // hydraulic clamp hold
        public readonly List<ImplantState> Implants = new List<ImplantState>();   // BM implants (StationSim.Implants)
        public bool Husk;                // BM TRAIT_HUSK: burnt past saving by defib or Strange Reagent (StationSim.Revival)
        public readonly List<ItemEntity> Embedded = new List<ItemEntity>();   // things stuck in the body (StationSim.Tape)
        public readonly bool[] BrokenArm = new bool[2];   // per hand (0 right, 1 left): weak punches, dropped items until set

        // Animation cues for the view (set by the simulation, counted down by PawnView).
        public float AttackAnim, HitAnim;
        public float DodgeAnim; public Vector2 DodgeDir;
        public Vector2 PixelShift;
        public float Tilt;           // WhiteMoon pixel_shift tilt: the body leaned, degrees (±45), until the next step   // WhiteMoon pixel_shift: the sprite nudged in whole pixels (±16), until the next step   // SierraBay12 dodge_animation: a 6 px sidestep on a miss
        public Vector2 AttackDir, HitDir;
        public bool AttackRanged;
        public int SwingCount;          // alternates the arc of a melee swing (fore- and backhand)
        public float PainCooldown;       // pain sounds and moans
        public float GaspTimer;          // suffocating in crit
        public bool WasLying, WasCritical, WasDead;

        // Blood (BM blood_volume 560 = normal, below 336 you pass out, below 224 you die).
        public float BloodVolume = 560f;
        public string BloodType = "O+";
        public float IntegratingBlood;      // BM integrating_blood: transfused blood joining the bloodstream, 1 cl per life tick
        public float IntegrateTimer;
        public readonly float[] Bleed = new float[6];       // per zone (Zones order): units per second
        public readonly float[] Bruise = new float[6];      // bruises fade over time; drawn on the body
        public float DripTimer;
        public Vector2 LastDripPos;
        public float DeathTime = -1f;
        public string GhostRoleText;
        public string Faction;            // a tribe or crew of its own (ashwalker: the nest's walkers leave them be)      // a ghost role's story, shown when the ghost wakes up in it (StationSim.GhostRoles)

        // Organs (StationSim.Brain..Eyes) and limbs (Zones order): damage 0..100, missing parts, a smashed face.
        public readonly float[] Organ = new float[8];          // brain, heart, lungs, liver, stomach, eyes, ears, appendix
        public readonly bool[] OrganMissing = new bool[8];
        public float Deaf;                // BM ears.deaf: ticks of deafness left (StationSim.EarsAppendix)
        public int Appendicitis;          // 0 none, 1–3 the disease's stage
        public readonly List<DiseaseState> Diseases = new List<DiseaseState>();   // BM viruses and conditions (StationSim.Diseases)
        public readonly List<string> DiseaseResist = new List<string>();          // disease_resistances: cured ones do not come back
        public readonly float[] Limb = new float[6];
        public readonly bool[] LimbMissing = new bool[6];
        public bool Disfigured;
        public float Alcohol, Nausea;
        public Surgery Surgery;
        public float LastClinic = -999f;

        // Seats, beds, tables (buckled) and fireman carry.
        public int BuckledTo = -1;
        public float BlushUntil, TearsUntil, SighUntil;
        public float LiquidSlow;
        public string Rhythm = StationSim.RhythmNsr;   // Sierra cardiac rhythm (StationSim.Cardiac)
        public int Bpm = 75;
        public float Infarct;   // heart attack progress, 2 s ticks
        public bool Arrest;
        public float Hallucination;
        public float WeatherSlow;     // a blizzard or sandstorm dragging at the legs (StationSim.WeatherFx)   // SierraBay12 hallucinations: power, fades 0.5/s (StationSim.Hallucinations)     // V-fib: no pulse until a defibrillator shocks it   // wading: liquid on the floor slows the walk (StationSim.Liquids)   // WhiteMoon emote overlays (sim time): the face blushes, cries, sighs      // object index of the seat / bed / operating table
        public bool BuckledLying;
        public CrewMember Carrying, CarriedBy;
        public Vehicle Vehicle;          // riding a secway, a wheelchair, the janicart
        public bool Piggyback;               // CarriedBy is a piggyback ride (upright), not a fireman carry
        public Machine InMachine;            // inside a sleeper, cryo cell, closet, morgue tray or disposal bin
        public bool Blocking;                // holding the block key (BM active block)
        public float ParryTimer, ParryCooldown, JumpAnim, PointCooldown;
        public float CuffAnim;               // the cuffs snapping shut (seconds left), also when they come off
        public bool CuffAnimOff, WasCuffed;
        public int[] WorkPriority;
        public ReagentHolder Chem;           // reagents in the blood
        public float LifeTimer;
        public float PrevBrute, PrevBurn, PrevTox, PrevKnockdown, FireMsg;   // species damage modifiers
        public AntagState Antag;             // InteQ traitor (BM antagonists/traitor)
        public AntagObjective AntagGoal;
        public bool Torpor;                  // bloodsucker torpor: deathless sleep instead of death
        public bool NoCrit;                  // bloodsucker without Masquerade (NOSOFTCRIT / NOHARDCRIT)
        public float Mesmerized;             // seconds frozen and silent under a bloodsucker's stare
        public bool DiedOnce;
        public float AttackCooldownAI;           // RimWorld work tab per TaskKind: -1 department default, 0 off, 1..4

        // Pulling (ctrl + click), aiming and recoil for guns.
        public CrewMember PullPerson;
        public ItemEntity PullItem;
        public Creature PullCreature;   // an animal, alive or dead (BM: any movable mob can be pulled)
        public Machine PullCloset;          // a closet, crate, heater or portable machine
        public int PullObj = -1;            // a loose map object: tank, keg, chair, bookcase, frame (StationSim.Dragging)
        public Vector2 PullBody;            // where the pulled object or closet really is (continuous; its tile follows)
        public Vector2 PullBase;            // its own sprite offset (px, py) before the drag
        public Vector2 PullTarget;          // ctrl+click: where to push it
        public bool HasPullTarget;
        public Machine Handset;              // the telephone whose handset is in this crew member's hand
        public Vector2 PullVel;     // the pulled body or item's own velocity (rope physics: it lags, slides and swings)
        public Int2 PullLastCell;   // the puller's previous tile: a pulled closet steps into it (BM Move of the pulled atom)
        public Vector2 AimDir = Vector2.right;
        public Vector2 Drift;
        public float FireStacks;   // BM fire_stacks: how much is left to burn
        public bool OnFire;
        public Vector2 LastStepPos;
        public bool BloodyHands;          // footsteps every ~0.8 tiles                // without gravity you keep floating the way you pushed off
        public float AimTimer, Recoil;

        /// <summary>Runechat: the last lines said or emoted, drawn above the head.</summary>
        public readonly List<ChatLine> Lines = new List<ChatLine>();

        public float BleedTotal { get { float s = 0f; foreach (float b in Bleed) s += b; return s; } }

        /// <summary>The ID card that opens doors: worn in the ID slot or held in a hand.</summary>
        public ItemEntity IdCard
        {
            get
            {
                ItemEntity e;
                if (Worn.TryGetValue("id", out e) && e != null && e.Def.kind == "id") return e;
                ItemEntity inPda = e != null ? StationSim.CardIn(e) : null;   // a PDA with a card in the ID slot
                if (inPda != null) return inPda;
                foreach (ItemEntity h in Hands) if (h != null && h.Def.kind == "id") return h;
                foreach (ItemEntity h in Hands) { ItemEntity c2 = StationSim.CardIn(h); if (c2 != null) return c2; }
                return null;
            }
        }

        AccessSet ownAccess = new AccessSet(null);
        static readonly AccessSet NoAccess = new AccessSet(null);

        /// <summary>Access comes from the card (BM req_access checks the ID). Lose the card and the doors stay shut. Cyborgs keep their own.</summary>
        public AccessSet Access
        {
            get
            {
                if (IsSilicon) return ownAccess;
                ItemEntity id = IdCard;
                return id != null ? id.Access ?? NoAccess : NoAccess;
            }
            set
            {
                ItemEntity id = IdCard;
                if (id != null && !IsSilicon) id.Access = value;
                else ownAccess = value;
            }
        }

        public readonly ItemEntity[] Hands = new ItemEntity[2];
        public int ActiveHand;
        public readonly List<ItemEntity> Backpack = new List<ItemEntity>();
        public readonly Dictionary<string, ItemEntity> Worn = new Dictionary<string, ItemEntity>();

        // Needs, 0..100 (higher = more urgent).
        public float BodyTemp = StationSim.BodyTempNormal;
        /// <summary>Hitting back at an animal that went for this bot (StationSim.Fauna).</summary>
        internal float FaunaSwing;
        /// <summary>How long it has waited at a door that does not open (FollowPath gives up after a while).</summary>
        internal float DoorWait;   // K (BM bodytemperature)
        public float Confused;   // seconds: steps wander off course (BM confusion)
        public float Blurry;     // seconds: eye_blurry (a paper plane in the eye), the view goes dim
        public float FlashBlind; // seconds of white glare after a flash
        public float Hunger;
        public float Fatigue;
        public float Boredom;
        public float MoodBonus;

        public readonly Dictionary<int, float> Opinion = new Dictionary<int, float>();
        public readonly Dictionary<int, float> Romance = new Dictionary<int, float>();
        public int PartnerId;
        public readonly List<string> Memory = new List<string>();

        public CrewActivity Activity = CrewActivity.Idle;
        public string ActivityText = "";
        public Objective Obj = new Objective();
        public Objective Order;
        public float StayTimer;
        public bool Travelling;
        public readonly List<Int2> Path = new List<Int2>();
        public int PathIndex;
        public float ThinkTimer;
        public CrewMember Partner;
        public int TalkStep;
        public float TalkTimer;
        public Conversation Talk;
        public float RadioCooldown;
        public float MischiefCooldown;

        public string Bubble;
        public float BubbleTimer;

        public string Name { get { return Profile.name; } }
        public string FirstName { get { return Profile.name.Split(' ')[0]; } }
        public string JobName { get { return Job != null ? Job.name : "Без должности"; } }
        public string Department { get { return Job != null ? Job.department : "civilian"; } }
        public Int2 Cell { get { return new Int2(Mathf.FloorToInt(Position.x), Mathf.FloorToInt(Position.y)); } }
        public float Damage { get { return Brute + Burn + Oxy + Tox; } }
        public bool Critical { get { return !Dead && Damage >= 100f && !NoCrit; } }
        public bool CanAct { get { return !Dead && !Torpor && !Critical && Stun <= 0f && StamCrit <= 0f && Knockdown <= 0f && Sleeping <= 0f && !(IsSilicon && (Integrity <= 0f || Charge <= 0f)); } }
        public bool CanMove { get { return CanAct && !LewdBound && BuckledTo < 0 && CarriedBy == null && InMachine == null && EscortedBy == null && !Resting && !(GrabbedBy != null && GrabbedBy.GrabLevel >= 2); } }
        public bool Lying { get { return Dead || Torpor || Critical || StamCrit > 0f || Knockdown > 0f || Sleeping > 0f || Resting || (Stun > 0f && !IsSilicon) || (LimbMissing[4] && LimbMissing[5]) || (BuckledTo >= 0 && BuckledLying) || (CarriedBy != null && !Piggyback); } }
        public float Health { get { return 100f - Damage; } }   // SS13 health: 100 healthy, 0 crit, -100 dead
        public float Mood
        {
            get
            {
                float m = 60f - Hunger * 0.25f - Thirst * 0.2f - Fatigue * 0.2f - Boredom * 0.15f - Damage * 0.3f + MoodBonus;
                return Mathf.Clamp(m, 0f, 100f);
            }
        }

        public bool HasFracture { get { return Fractured || BrokenArm[0] || BrokenArm[1]; } }
        /// <summary>0..1 from entering critical condition (100) to death (200).</summary>
        public float CritProgress { get { return Dead ? 1f : Mathf.Clamp01((Damage - 100f) / 100f); } }

        /// <summary>Changes whenever worn clothing changes, so the view knows when to recompose the sprite.</summary>
        public int WornHash
        {
            get
            {
                int h = 17;
                foreach (KeyValuePair<string, ItemEntity> kv in Worn)
                    if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.Def.worn))
                        h += kv.Key.GetHashCode() * 31 + kv.Value.Def.worn.GetHashCode() + (kv.Value.Rolled ? 7 : 0) + (kv.Value.On ? 13 : 0) + (kv.Value.Bloody ? 101 : 0) + (kv.Value.Tinted ? kv.Value.Tint.GetHashCode() : 0);
                for (int z = 0; z < 6; z++) h += (LimbMissing[z] ? 3001 : Limb[z] > 40f ? 701 : 0) * (z + 1);
                return h + (BloodyHands ? 997 : 0) + (Disfigured ? 5003 : 0) + LewdTies * 7919;
            }
        }

        public ItemEntity HeldItem { get { return Hands[ActiveHand]; } }
        public ItemEntity OtherHand { get { return Hands[1 - ActiveHand]; } }

        public bool HasTool(string tool)
        {
            return FindItem(d => d.tool == tool) != null;
        }

        /// <summary>Everything carried: hands, worn, backpack, and what is inside carried storages.</summary>
        public IEnumerable<ItemEntity> AllItems()
        {
            List<ItemEntity> l = new List<ItemEntity>();
            foreach (ItemEntity i in Hands) if (i != null) l.Add(i);
            foreach (ItemEntity i in Worn.Values) if (i != null) l.Add(i);
            l.AddRange(Backpack);
            int n = l.Count;
            for (int k = 0; k < n; k++) if (l[k].Contents != null) l.AddRange(l[k].Contents);
            return l;
        }

        public ItemEntity FindItem(System.Predicate<ItemDef> pred)
        {
            foreach (ItemEntity i in Hands) if (i != null && pred(i.Def)) return i;
            foreach (ItemEntity i in Worn.Values) if (i != null && pred(i.Def)) return i;   // belt, pockets, suit storage
            foreach (ItemEntity i in Backpack) if (pred(i.Def)) return i;
            return null;
        }

        public bool PressureProof
        {
            get
            {
                if (IsSilicon || BodySprite == "mech_ripley") return true;
                ItemEntity suit, head;
                Worn.TryGetValue("suit", out suit);
                Worn.TryGetValue("head", out head);
                return suit != null && suit.Def.pressureProof && head != null && head.Def.pressureProof;
            }
        }

        public float OpinionOf(CrewMember other)
        {
            float v;
            return other != null && Opinion.TryGetValue(other.Id, out v) ? v : 0f;
        }

        public void ChangeOpinion(CrewMember other, float delta)
        {
            if (other == null || other == this) return;
            Opinion[other.Id] = Mathf.Clamp(OpinionOf(other) + delta, -100f, 100f);
        }

        public float RomanceWith(CrewMember other)
        {
            float v;
            return other != null && Romance.TryGetValue(other.Id, out v) ? v : 0f;
        }

        public void ChangeRomance(CrewMember other, float delta)
        {
            if (other == null || other == this) return;
            Romance[other.Id] = Mathf.Clamp(RomanceWith(other) + delta, 0f, 100f);
        }

        public void Remember(string fact)
        {
            Memory.Add(fact);
            if (Memory.Count > 12) Memory.RemoveAt(0);
        }

        public void SetFacing(Vector2 dir)
        {
            if (dir.sqrMagnitude < 0.0001f) return;
            if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y)) Facing = dir.x > 0 ? 2 : 3;
            else Facing = dir.y > 0 ? 1 : 0;
        }

        public void Heal(float amount)
        {
            float b = Mathf.Min(Brute, amount); Brute -= b; amount -= b;
            float u = Mathf.Min(Burn, amount); Burn -= u; amount -= u;
            float t = Mathf.Min(Tox, amount); Tox -= t; amount -= t;
            Oxy = Mathf.Max(0f, Oxy - amount);
        }
    }
}
