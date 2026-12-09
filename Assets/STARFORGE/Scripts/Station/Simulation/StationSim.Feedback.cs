using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A short visual effect: a shot tracer, an impact spark or glass shards.</summary>
    public class VisualEffect
    {
        public string Kind;          // tracer, spark, shards
        public Vector2 From, To;
        public Color Color = Color.white;
        public float Age, Life = 0.25f;
        public string Land;          // a blood drop leaves this stain where it lands
    }

    /// <summary>
    /// Feedback of the simulation for the view: positional sounds (BlueMoon sound files), effects, pain voices,
    /// falls, gasping in critical condition and the death rattle. The simulation only raises events.
    /// </summary>
    public partial class StationSim
    {
        /// <summary>Sound id (Resources/Sounds, a group like "punch" picks a random variant) and where it is heard.</summary>
        public event System.Action<string, Vector2> SoundAt;
        public readonly List<VisualEffect> Effects = new List<VisualEffect>();
        bool[] doorSoundOpen;

        public void Sfx(string id, Vector2 pos)
        {
            if (MirrorMode) return;   // a client hears the host's sounds
            if (SoundAt != null) SoundAt(id, pos);
        }

        /// <summary>Raised for every visual effect (the network host sends them to its clients).</summary>
        public event System.Action<VisualEffect> EffectAdded;

        public void Effect(string kind, Vector2 from, Vector2 to, Color color, float life)
        {
            if (MirrorMode) return;   // a client sees only the host's effects
            EffectNet(kind, from, to, color, life);
        }

        public void EffectNet(string kind, Vector2 from, Vector2 to, Color color, float life)
        {
            if (Effects.Count > 64) Effects.RemoveAt(0);
            VisualEffect fx = new VisualEffect { Kind = kind, From = from, To = to, Color = color, Life = life };
            Effects.Add(fx);
            if (EffectAdded != null) EffectAdded(fx);
        }

        /// <summary>WhiteMoon scream_types chosen in the character editor: the sound, or null for the sex's default.</summary>
        public static readonly string[] ScreamTypes = { "По умолчанию", "Человеческий", "Человеческий 2", "Нет", "Роботизированный", "Классический (Вильгельм)", "Ящеричий", "Кошачий", "Мотылька", "Обезьяний", "Слаймовый" };

        string ScreamSound(CrewMember c)
        {
            string s = c.Profile != null ? c.Profile.scream : "";
            bool f = c.Profile != null && c.Profile.female;
            switch (s)
            {
                case "Человеческий": return f ? "scream_f" : "scream_m";
                case "Человеческий 2": return f ? "wm_scream_f1" : "wm_scream_m";
                case "Нет": return "";
                case "Роботизированный": return "wmscr_robot";
                case "Классический (Вильгельм)": return "wmscr_wilhelm";
                case "Ящеричий": return "wmscr_lizard";
                case "Кошачий": return "wmscr_cat";
                case "Мотылька": return "wmscr_moth";
                case "Обезьяний": return "wmscr_monkey";
                case "Слаймовый": return "wmscr_jelly";
                default: return null;
            }
        }

        string Voice(CrewMember c, string what)
        {
            bool f = c.Profile != null && c.Profile.female;
            switch (what)
            {
                case "scream": { string sc = ScreamSound(c); return sc ?? (f ? "scream_f" : "scream_m"); }
                case "gasp": return f ? "gasp_f" : "gasp_m";
                default: return what;
            }
        }

        /// <summary>A hurt person groans; a hard hit makes them scream (with a cooldown so fights are not a choir).</summary>
        void Pain(CrewMember c, float damage)
        {
            if (c.IsSilicon || c.Dead || c.PainCooldown > 0f) return;
            if (damage >= 14f || (c.Critical && Random01 < 0.5f)) { Sfx(Voice(c, "scream"), c.Position); c.PainCooldown = 3.5f; }
            else if (Random01 < 0.45f) { Sfx("oof", c.Position); c.PainCooldown = 1.6f; }
        }

        /// <summary>Per person: falls, crit and death cues. Called from TickBody.</summary>
        bool[] platingTiles;
        string[] stepKind;

        /// <summary>Footsteps (BM footstep sounds): running is heard, walking (shift) is quiet; plating clanks, floors tap.</summary>
        void Footsteps(CrewMember c)
        {
            if ((c.Position - c.LastStepPos).magnitude < 0.85f) return;
            c.LastStepPos = c.Position;
            if (c.Walking || c.Lying || c.IsSilicon || c.BodySprite != null || Player == null || (c.Position - Player.Position).sqrMagnitude > 64f) return;
            if (!Gravity && !Magboots(c)) return;
            EnsureStepKinds();
            Int2 cell = c.Cell;
            if (!Map.InBounds(cell.x, cell.y)) return;
            int ci = Map.Index(cell.x, cell.y);
            // BM footstep families: the planet's ground, the turf's own (wood, carpet, grass, sand...), plating, floor
            string kind;
            if (!planetStep.TryGetValue(ci, out kind)) kind = stepKind[ci];
            if (kind == null) kind = platingTiles[ci] ? "plating" : "floor";
            Sfx("step_" + kind, c.Position);
        }

        void EnsureStepKinds()
        {
            if (platingTiles == null)
            {
                platingTiles = new bool[Map.Width * Map.Height];
                foreach (int i in Map.File.plating) if (i >= 0 && i < platingTiles.Length) platingTiles[i] = true;
                if (stepKind != null) return;   // kept across plating changes: pried and laid tiles edit it
                stepKind = new string[Map.Width * Map.Height];
                if (Map.File.steps != null)
                    foreach (StationStepSet st in Map.File.steps)
                        foreach (int i in st.cells) if (i >= 0 && i < stepKind.Length) stepKind[i] = st.kind;
            }
        }

        // ------------------------------------------------------------ floor tiles (BM floor_tile)

        static readonly string[][] TileOfStep = { new[] { "wood", "/obj/item/stack/tile/wood" }, new[] { "carpet", "/obj/item/stack/tile/carpet" }, new[] { "grass", "/obj/item/stack/tile/grass" } };
        Dictionary<string, int> tileSprite;

        /// <summary>A stack type without its amount suffix (/fifty, /ten...): the tile itself.</summary>
        static string BaseTile(string type)
        {
            foreach (string s in new[] { "/fifty", "/sixty", "/thirty", "/twenty", "/ten", "/four", "/loaded", "/cyborg" })
                if (type.EndsWith(s)) return type.Substring(0, type.Length - s.Length);
            return type;
        }

        void LearnTileSprites()
        {
            if (tileSprite != null) return;
            EnsureStepKinds();
            tileSprite = new Dictionary<string, int>();
            for (int i = 0; i < stepKind.Length; i++)
            {
                if (stepKind[i] == null || platingTiles[i] || Map.File.turfKind[i] != StationFile.TurfFloor) continue;
                foreach (string[] t in TileOfStep) if (t[0] == stepKind[i] && !tileSprite.ContainsKey(t[1])) tileSprite[t[1]] = Map.File.turfSprite[i];
            }
        }

        /// <summary>The tile a crowbar pries off this floor (BM floor_tile): wood, carpet, grass, else a steel tile.</summary>
        string PryTile(int i)
        {
            EnsureStepKinds();
            foreach (string[] t in TileOfStep) if (t[0] == stepKind[i]) return t[1];
            return "/obj/item/stack/tile/plasteel";
        }

        /// <summary>Prying: the tile keeps the look of the floor it came from, so it goes back down the same.</summary>
        void RememberTile(int i, string tile)
        {
            LearnTileSprites();
            if (tile != "/obj/item/stack/tile/plasteel" || !tileSprite.ContainsKey(tile)) tileSprite[tile] = Map.File.turfSprite[i];
            stepKind[i] = null;
        }

        /// <summary>The floor sprite for a tile put down (null: the plain floor) and its footsteps.</summary>
        int TileLook(int i, string type, int plain)
        {
            LearnTileSprites();
            string b = BaseTile(type);
            foreach (string[] t in TileOfStep) if (b.StartsWith(t[1])) stepKind[i] = t[0];
            int s;
            if (tileSprite.TryGetValue(b, out s)) return s;
            foreach (string[] t in TileOfStep) if (b.StartsWith(t[1]) && tileSprite.TryGetValue(t[1], out s)) return s;
            return plain;
        }

        void TickFeedback(CrewMember c, float dt)
        {
            Footsteps(c);
            if (c.AttackAnim > 0f) c.AttackAnim -= dt;
            if (c.HitAnim > 0f) c.HitAnim -= dt;
            if (c.DodgeAnim > 0f) c.DodgeAnim -= dt;
            if (c.PainCooldown > 0f) c.PainCooldown -= dt;
            bool lying = c.Lying && !c.Resting;
            if (lying && !c.WasLying && !c.IsSilicon && c.BodySprite == null) Sfx("bodyfall", c.Position);
            c.WasLying = lying;
            if (c.Critical && !c.WasCritical)
            {
                Sfx(Voice(c, "gasp"), c.Position);
                c.GaspTimer = 4f;
                if (c.IsPlayer) Notice("Вы падаете. Темнеет в глазах, воздуха не хватает…", c);
            }
            c.WasCritical = c.Critical;
            if (c.Critical && !c.IsSilicon)
            {
                c.GaspTimer -= dt;
                if (c.GaspTimer <= 0f) { c.GaspTimer = 5f + Random01 * 4f; Sfx(Voice(c, "gasp"), c.Position); Emote(c, CritEmote(c)); }
            }
            if (c.Dead && !c.WasDead && !c.IsSilicon) { Sfx("deathgasp", c.Position); Emote(c, DeathEmote(c)); }
            c.WasDead = c.Dead;
        }

        void TickEffects(float dt)
        {
            for (int i = Effects.Count - 1; i >= 0; i--)
            {
                Effects[i].Age += dt;
                if (Effects[i].Age < Effects[i].Life) continue;
                if (Effects[i].Land != null) AddBlood(Effects[i].To, Effects[i].Land);
                Effects.RemoveAt(i);
            }
            // Door motors: an airlock hisses, a blast door rumbles.
            if (doorSoundOpen == null || doorSoundOpen.Length != Map.Doors.Length)
            {
                doorSoundOpen = new bool[Map.Doors.Length];
                for (int d = 0; d < Map.Doors.Length; d++) doorSoundOpen[d] = Map.Doors[d].Open;
            }
            if (Player == null) return;
            for (int d = 0; d < Map.Doors.Length; d++)
            {
                DoorState s = Map.Doors[d];
                if (s.Open == doorSoundOpen[d]) continue;
                doorSoundOpen[d] = s.Open;
                Vector2 at = new Vector2(s.Info.x + 0.5f, s.Info.y + 0.5f);
                if ((at - Player.Position).sqrMagnitude > 160f) continue;
                if (s.ButtonOnly) Sfx("blastdoor", at);
                else if (s.Manual) Sfx(s.Info.type != null && s.Info.type.Contains("transparent") ? "stonedoor" : "doorcreaky", at);   // BM mineral_door openSound: a creaky wooden door, the glass one grinds
                else if (s.Info.kind == "windoor") Sfx(s.Open ? "door_open" : "door_close", at);
                else Sfx(s.Open ? "airlock_open" : "airlock_close", at);
            }
        }

        /// <summary>Weapons are drawn from the belt, holster or backpack into the active hand before use.</summary>
        void ReadyWeapon(CrewMember c, ItemEntity weapon)
        {
            if (weapon == null || weapon.Holder != c || c.Hands[0] == weapon || c.Hands[1] == weapon) return;
            string slot = null;
            foreach (KeyValuePair<string, ItemEntity> kv in c.Worn) if (kv.Value == weapon) { slot = kv.Key; break; }
            if (slot != null) c.Worn.Remove(slot); else c.Backpack.Remove(weapon);
            ItemEntity held = c.Hands[c.ActiveHand];
            if (held != null)
            {
                // Whatever was in the hand goes where the weapon was (or the backpack).
                if (slot != null && Fits(c, held, slot)) c.Worn[slot] = held;
                else if (c.Backpack.Count < 12) c.Backpack.Add(held);
                else { held.Holder = null; held.Pos = c.Position; AddToCell(held); if (ItemsChanged != null) ItemsChanged(c.Cell); }
            }
            c.Hands[c.ActiveHand] = weapon;
            if (!c.IsPlayer) Notice(c.FirstName + " достаёт " + weapon.Def.name + ".", c);
        }

        /// <summary>Breaks the bone of an arm: weak punches and a hand that lets go until a bonesetter sets it.</summary>
        public void BreakArm(CrewMember c, int hand)
        {
            if (c.IsSilicon || c.BrokenArm[hand]) return;
            c.BrokenArm[hand] = true;
            Sfx("crack", c.Position);
            Sfx(Voice(c, "scream"), c.Position);
            c.PainCooldown = 3f;
            Notice(c.FirstName + ": хруст! " + (hand == 0 ? "Правая" : "Левая") + " рука сломана.", c);
            ItemEntity e = c.Hands[hand];
            if (e != null) Drop(c, e);
        }

        /// <summary>Bonesetter (and bone gel when there is some): sets broken arms and ribs.</summary>
        public string SetBones(CrewMember medic, CrewMember patient)
        {
            if (!patient.HasFracture) return patient.FirstName + ": переломов нет.";
            if (medic.FindItem(d => d.tool == "boneset") == null) return "Нужен костоправ (bonesetter).";
            ItemEntity gel = medic.FindItem(d => d.type.StartsWith("/obj/item/stack/medical/bone_gel"));
            patient.BrokenArm[0] = patient.BrokenArm[1] = false;
            patient.Fractured = false;
            patient.Brute = Mathf.Max(0f, patient.Brute - 5f);
            Sfx("bonesetter", patient.Position);
            if (gel != null) { gel.Amount--; if (gel.Amount <= 0) Destroy(gel); }
            Notice(medic.FirstName + " вправляет кости " + (medic == patient ? "себе" : patient.FirstName) + (gel != null ? " и закрепляет костным гелем." : "."), medic);
            patient.ChangeOpinion(medic, 8f);
            return null;
        }
    }
}
