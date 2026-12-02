using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>Medibot (BM simple_animal/bot/medbot): a walking first-aid kit. Every two seconds it looks over the
    /// crew around it, walks up to the one whose damage passes the threshold and has none of the matching medicine in
    /// the blood yet, and jabs the BM treatment dose (15 u of bicaridine / dexalin / kelotane / antitoxin, the
    /// synthesizer inside refills its own kit). A critical patient is declared over the medical radio; a healthy
    /// patient earns a quip. Two bots start in Medbay Central; a click nearby switches one off and on.</summary>
    public partial class StationSim
    {
        public const string MedbotBruteChem = "/datum/reagent/medicine/bicaridine";
        public const string MedbotOxyChem = "/datum/reagent/medicine/dexalin";
        public const string MedbotBurnChem = "/datum/reagent/medicine/kelotane";
        public const string MedbotToxChem = "/datum/reagent/medicine/antitoxin";
        // The four machine boards (BM medbot/attackby) swap a basic reagent for the stronger one
        public const string MedbotBruteUpg = "/datum/reagent/medicine/sal_acid";
        public const string MedbotOxyUpg = "/datum/reagent/medicine/salbutamol";
        public const string MedbotBurnUpg = "/datum/reagent/medicine/oxandrolone";
        public const string MedbotToxUpg = "/datum/reagent/medicine/pen_acid";

        const float MedbotThreshold = 10f;    // BM heal_threshold: the least damage of one kind it reacts to
        const float MedbotOxyThreshold = 25f; // BM: oxygen damage counts from 15 + heal_threshold
        const float MedbotDose = 15f;         // BM injection_amount
        const float MedbotSpeed = 2.2f;
        const float MedbotVision = 9f;        // BM's scan is short-range; this keeps the bot in its department

        static bool IsMedbayFloor(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string n = name.ToLowerInvariant();
            if (!n.Contains("medbay")) return false;
            return !(n.Contains("brig") || n.Contains("office") || n.Contains("storage") || n.Contains("dispatch")
                     || n.Contains("post") || n.Contains("ds-1") || n.Contains("lounge") || n.Contains("factory"));
        }

        /// <summary>Round start: two medibots in the main medbay. The maps place none (BM builds bots by hand), so
        /// the department starts staffed: one near the middle, one across the room.</summary>
        void InitMedbots()
        {
            StationArea medbay = null;
            foreach (StationArea a in Map.File.areas)
                if (a != null && IsMedbayFloor(a.name) && (medbay == null || (a.name.Contains("Central") && !medbay.name.Contains("Central")))) medbay = a;
            if (medbay == null) return;
            List<Int2> cells = new List<Int2>();
            for (int i = 0; i < Map.File.area.Length; i++)
            {
                int ai = Map.File.area[i];
                if (ai < 0 || ai >= Map.File.areas.Length || Map.File.areas[ai] != medbay) continue;
                Int2 cell = Map.FromIndex(i);
                if (Map.Away(cell.x, cell.y) || Map.IsSolid(cell.x, cell.y) || Map.DoorAt(cell.x, cell.y) != null) continue;
                cells.Add(cell);
            }
            if (cells.Count == 0) return;
            Int2 first = cells[rng.Next(cells.Count)];
            SpawnMedbot(new Vector2(first.x + 0.5f, first.y + 0.5f));
            if (cells.Count < 2) return;
            Int2 second = first; float bestD = -1f;
            foreach (Int2 cell in cells)
            {
                int dx = cell.x - first.x, dy = cell.y - first.y;
                float d = dx * dx + dy * dy;
                if (d > bestD) { bestD = d; second = cell; }
            }
            if (bestD > 4f) SpawnMedbot(new Vector2(second.x + 0.5f, second.y + 0.5f));
        }

        public Creature SpawnMedbot(Vector2 at)
        {
            Creature c = new Creature { Id = nextCreatureId++, Kind = "medbot", Type = "medbot", Label = "медбот",
                                        Health = 20f, Position = at, Goal = at, Home = at, Facing = 0, MedOn = true };
            Creatures.Add(c);
            return c;
        }

        /// <summary>A click nearby: off duty (stops and forgets the patient) or back on (BM on/off).</summary>
        public string MedbotToggle(CrewMember user, Creature c)
        {
            if (c == null || c.Dead) return "Медбот сломан.";
            if (Chebyshev(user.Cell, Cell(c.Position)) > 1) return "Медбот далеко: подойдите вплотную.";
            c.MedOn = !c.MedOn;
            c.Patient = null;
            if (!c.MedOn) c.Velocity = Vector2.zero;
            Sfx("click", c.Position);
            return c.MedOn ? "Медбот включён: обходит медотсек и лечит раненых." : "Медбот выключен.";
        }

        void TickMedbot(Creature c, float dt, bool life)
        {
            if (c.MedTimer > 0f) c.MedTimer -= dt;
            if (!c.MedOn || c.Dead) { c.Velocity = Vector2.zero; c.Patient = null; return; }
            if (life)
            {
                CrewMember want = PickMedbotPatient(c);
                if (want != c.Patient)
                {
                    if (want == null && c.Patient != null && Chebyshev(Cell(c.Position), Cell(c.Patient.Position)) <= 1)
                        MedbotSay(c, "Все вылечены!");   // BM's quip when the patient no longer needs help
                    c.Patient = want;
                }
                if (c.Patient != null && c.Patient.Critical && c.MedTimer <= 0f) MedbotDeclare(c, c.Patient);
            }
            CrewMember p = c.Patient;
            if (p == null || p.Dead || p.InMachine != null || p.CarriedBy != null || p.InTransit) { c.Patient = null; MedbotWander(c, dt); return; }
            if (Chebyshev(Cell(c.Position), Cell(p.Position)) <= 1)
            {
                c.Velocity = Vector2.zero;
                FaceCreature(c, p.Position - c.Position);
                if (life) MedbotInject(c, p);   // BM process: one jab per two seconds
                return;
            }
            ChaseCreature(c, p.Position, MedbotSpeed, dt);
            FaceCreature(c, c.Velocity);
        }

        void MedbotWander(Creature c, float dt)
        {
            if (c.WanderTimer <= 0f)
            {
                c.WanderTimer = 3f + (float)rng.NextDouble() * 6f;
                c.Goal = c.Home + new Vector2((float)rng.NextDouble() * 12f - 6f, (float)rng.NextDouble() * 12f - 6f);
                Int2 gc = Cell(c.Goal);
                if (!Map.InBounds(gc.x, gc.y) || Map.IsSolid(gc.x, gc.y) || Map.Away(gc.x, gc.y)) c.Goal = c.Home;
            }
            if ((c.Goal - c.Position).magnitude > 0.2f) { MoveCreature(c, c.Goal, MedbotSpeed * 0.5f, dt); FaceCreature(c, c.Velocity); }
            else c.Velocity = Vector2.zero;
        }

        /// <summary>The nearest crew member the bot can actually help right now: hurt past the threshold, without the
        /// matching medicine in the blood yet (BM assess_patient: "if they're already medicated don't bother").</summary>
        CrewMember PickMedbotPatient(Creature c)
        {
            CrewMember best = null; float bestD = MedbotVision * MedbotVision;
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.IsSilicon || p.InMachine != null || p.CarriedBy != null || p.InTransit) continue;
                if (MedbotChemFor(c, p) == null) continue;
                float d = (p.Position - c.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>BM medicate_patient's order: brute, oxygen, burn, toxin — the first kind that needs treating.</summary>
        string MedbotChemFor(CrewMember p)
        {
            return MedbotChemFor(null, p);
        }

        string MedbotChemFor(Creature bot, CrewMember p)
        {
            string brute = bot != null && bot.BotUpgBrute ? MedbotBruteUpg : MedbotBruteChem;
            string oxy = bot != null && bot.BotUpgOxy ? MedbotOxyUpg : MedbotOxyChem;
            string burn = bot != null && bot.BotUpgBurn ? MedbotBurnUpg : MedbotBurnChem;
            string tox = bot != null && bot.BotUpgTox ? MedbotToxUpg : MedbotToxChem;
            if (p.Brute >= MedbotThreshold && (p.Chem == null || p.Chem.Amount(brute) <= 0f)) return brute;
            if (p.Oxy >= MedbotOxyThreshold && (p.Chem == null || p.Chem.Amount(oxy) <= 0f)) return oxy;
            if (p.Burn >= MedbotThreshold && (p.Chem == null || p.Chem.Amount(burn) <= 0f)) return burn;
            if (p.Tox >= MedbotThreshold && (p.Chem == null || p.Chem.Amount(tox) <= 0f)) return tox;
            return null;
        }

        void MedbotInject(Creature c, CrewMember p)
        {
            string id = MedbotChemFor(c, p);
            if (id == null) { c.Patient = null; return; }
            if (c.Kit == null) c.Kit = new ReagentHolder(MedbotDose * 4f);
            if (c.Kit.Amount(id) < MedbotDose) c.Kit.Add(id, MedbotDose - c.Kit.Amount(id), AtmosGrid.T20C);   // the synthesizer tops itself up
            if (InjectFrom(c.Kit, p, MedbotDose) <= 0f) return;
            Sfx("tap", c.Position);
            MedbotSay(c, p.Critical ? "Держитесь, пациент! Провожу стабилизацию." : "Обнаружено повреждение: провожу лечение.");
        }

        /// <summary>BM speak(): a line the people around hear (local, cyan, from the bot itself).</summary>
        void MedbotSay(Creature c, string text)
        {
            if (c.MedTimer > 0f) return;
            c.MedTimer = 8f;
            CrewMember at = NearestPerson(c, 9f);
            if (at == null) return;
            Radio.Post(new ChatMessage { Time = TimeText, Channel = null, Color = new Color(0.55f, 0.85f, 1f),
                                         Speaker = "Медбот", Text = text, System = true, Local = true, HasOrigin = true,
                                         Origin = c.Position, HearingRange = 9f });
        }

        /// <summary>BM declare(): a critical patient is announced on the medical channel, once a minute at most.</summary>
        void MedbotDeclare(Creature c, CrewMember p)
        {
            c.MedTimer = 60f;
            Color col; string ch = RadioSystem.ChannelOf("medical", out col);
            StationArea a = Map.AreaAt(p.Cell.x, p.Cell.y);
            Radio.Post(new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = "Медбот",
                                         Text = "Внимание: пациент в критическом состоянии: " + p.Name + (a != null ? " (" + a.name + ")" : "") + ". Нужна помощь!",
                                         System = true });
        }
    }
}
