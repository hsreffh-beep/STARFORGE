using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>An anomaly on the station (BM /obj/effect/anomaly).</summary>
    public class Anomaly
    {
        public string Kind;            // flux, grav, pyro, bluespace, vortex
        public Int2 Cell;
        public int Freq, Code;         // its core's signaler: a free frequency 120.1–159.9 and a code 1–100
        public float DeathTime, Timer, PyroTicks;
        public bool CanShock, Boing;
        public bool Announced;
        public string AreaName;
        public float AnnounceAt;
        public Vector2 Center { get { return new Vector2(Cell.x + 0.5f, Cell.y + 0.5f); } }
        public string Title
        {
            get
            {
                switch (Kind)
                {
                    case "flux": return "аномалия гиперэнергетического потока";
                    case "grav": return "гравитационная аномалия";
                    case "pyro": return "пирокластическая аномалия";
                    case "bluespace": return "блюспейс-аномалия";
                    default: return "вихревая аномалия";
                }
            }
        }
    }

    /// <summary>
    /// Anomalies by BM code/game/objects/effects/anomalies and the anomaly events (modules/events/anomaly). An event picks
    /// an area, the anomaly appears 2 s later and the station is told after 30 s (bluespace: 6 s). It lives 99 s; every
    /// 2 s it wanders one tile with SPT_PROB(45) and does its thing:
    ///   flux      shocks whoever stands on it (20 burn), detonates into an explosion;
    ///   grav      pulls loose things and people within 4 tiles a step closer, throws and floors whoever steps on it;
    ///   pyro      every 10 s breathes 5 mol O2 + 5 mol plasma at 1000 K; at the end 500 + 500 and an angry pyro slime;
    ///   bluespace teleports people within 1 tile up to 4 tiles away;
    ///   vortex    tears at the floor in a ring around it and throws loose things.
    /// A remote signaler set to the anomaly's frequency and code (an analyzer reads them off the anomaly) neutralizes it:
    /// a puff of smoke and its core drops. Scientists get the job on their board.
    /// </summary>
    public partial class StationSim
    {
        public const float AnomalyLifespan = 99f, AnomalyProcess = 2f, AnomalyMoveChance = 0.45f;
        public readonly List<Anomaly> Anomalies = new List<Anomaly>();
        float anomalyEventTimer = 600f;   // earliest_start 10 MINUTES

        static readonly string[] AnomalyKinds = { "flux", "flux", "grav", "pyro", "bluespace", "vortex" };
        static readonly int[] AnomalyWeights = { 15, 20, 25, 20, 15, 10 };   // weak flux, hyper flux, grav, pyro, bluespace, vortex
        static readonly int[] AnomalyMinPlayers = { 0, 10, 0, 0, 0, 20 };   // BM round_event_control min_players (anomaly_flux.dm, anomaly_vortex.dm)

        public static string AnomalyCore(string kind)
        {
            return "/obj/item/assembly/signaler/anomaly/" + (kind == "vortex" ? "vortex" : kind);
        }

        public static string FormatFreq(int f) { return (f / 10) + "." + (f % 10); }

        /// <summary>A free frequency: odd, 1201–1599 (sanitize_frequency free).</summary>
        int RandomFreeFreq() { int f = RandInt(rng, 1201, 1599); return f % 2 == 0 ? f + 1 : f; }

        public Anomaly SpawnAnomaly(string kind, Int2 cell)
        {
            Anomaly a = new Anomaly { Kind = kind, Cell = cell, Freq = RandomFreeFreq(), Code = RandInt(rng, 1, 100), DeathTime = Elapsed + AnomalyLifespan, Timer = AnomalyProcess };
            StationArea ar = Map.AreaAt(cell.x, cell.y);
            a.AreaName = ar != null ? ar.name : "станции";
            a.AnnounceAt = Elapsed + (kind == "bluespace" ? 4f : 28f);
            Anomalies.Add(a);
            CreateTask(TaskKind.Anomaly, "science", cell, null, a.Title + " в " + a.AreaName, 3);
            return a;
        }

        /// <summary>The anomaly event: a random hallway or room tile with air (anomaly_placer is_valid_destination).</summary>
        public Anomaly AnomalyEvent()
        {
            // a kind BM keeps for bigger crews is left out of a small shift
            int[] weights = new int[AnomalyWeights.Length];
            int total = 0;
            for (int j = 0; j < weights.Length; j++) { weights[j] = Crew.Count >= AnomalyMinPlayers[j] ? AnomalyWeights[j] : 0; total += weights[j]; }
            if (total <= 0) return null;
            int r = rng.Next(total), k = 0;
            while (r >= weights[k]) { r -= weights[k]; k++; }
            List<Int2> spots = new List<Int2>(Map.Hallway);
            for (int tries = 0; tries < 50 && spots.Count > 0; tries++)
            {
                Int2 c = spots[rng.Next(spots.Count)];
                int i = Map.Index(c.x, c.y);
                if (Map.IsSolid(c.x, c.y) || Atmos.IsSpace(i) || Map.DoorAt(c.x, c.y) != null) continue;
                return SpawnAnomaly(AnomalyKinds[k], c);
            }
            return null;
        }

        void TickAnomalies(float dt)
        {
            anomalyEventTimer -= dt;
            if (anomalyEventTimer <= 0f)
            {
                anomalyEventTimer = 900f + Random01 * 900f;
                if (Threats && Anomalies.Count == 0) AnomalyEvent();
            }
            for (int n = Anomalies.Count - 1; n >= 0; n--)
            {
                Anomaly a = Anomalies[n];
                if (!a.Announced && Elapsed >= a.AnnounceAt)
                {
                    a.Announced = true;
                    Announce("ВНИМАНИЕ: АНОМАЛИЯ. " + char.ToUpper(a.Title[0]) + a.Title.Substring(1) + " обнаружена на сканерах. Ожидаемое место соприкосновения: " + a.AreaName + ".");
                }
                // whoever walks into a flux or gravitational anomaly gets it right away (on_entered / Bumped)
                foreach (CrewMember c in Crew) if (!c.Dead && c.Cell == a.Cell) AnomalyTouch(a, c);
                a.Timer -= dt;
                if (a.Timer > 0f) continue;
                a.Timer += AnomalyProcess;
                AnomalyEffect(a);
                StationTask at = AnomalyTask(a);
                if (at != null && at.Assignee == null) at.Cell = a.Cell;   // the board shows where the anomaly drifted (scanners track it)
                if (Elapsed >= a.DeathTime) { Anomalies.RemoveAt(n); AnomalyDetonate(a); }
            }
        }

        void AnomalyTouch(Anomaly a, CrewMember c)
        {
            if (a.Kind == "flux" && a.CanShock)
            {
                a.CanShock = false;
                c.Burn += 20f;   // electrocute_act(shockdamage 20)
                c.Stun = Mathf.Max(c.Stun, 2f);
                Sfx("sparks", a.Center);
                Effect("spark", a.Center, c.Position, new Color(0.6f, 0.8f, 1f), 0.4f);
            }
            else if (a.Kind == "grav" && a.Boing && !c.Dead)
            {
                a.Boing = false;
                c.Knockdown = Mathf.Max(c.Knockdown, 4f);   // Paralyze(40)
                Vector2 away = c.Position - a.Center;
                if (away.sqrMagnitude < 0.01f) away = RandInCircle();
                DragTo(c, c.Position + away.normalized * 5f);
            }
            else if (a.Kind == "bluespace")
                TeleportRandom(c, 8);
        }

        void TeleportRandom(CrewMember c, int distance)
        {
            for (int tries = 0; tries < 20; tries++)
            {
                int x = c.Cell.x + RandInt(rng, -distance, distance), y = c.Cell.y + RandInt(rng, -distance, distance);
                if (!Map.InBounds(x, y) || Map.IsSolid(x, y) || Atmos.IsSpace(Map.Index(x, y)) || Map.DoorAt(x, y) != null) continue;
                Effect("anim:fx_point", c.Position, c.Position, new Color(0.4f, 0.6f, 1f), 0.5f);
                Teleport(c, new Vector2(x + 0.5f, y + 0.5f));
                Sfx("bamf", c.Position);
                return;
            }
        }

        /// <summary>anomalyEffect() every 2 s.</summary>
        public void AnomalyEffect(Anomaly a)
        {
            // move: SPT_PROB(ANOMALY_MOVECHANCE 45, 2 s) → 1 − 0.55²
            if (Random01 < 1f - (1f - AnomalyMoveChance) * (1f - AnomalyMoveChance))
            {
                int dx = RandInt(rng, -1, 1), dy = RandInt(rng, -1, 1);
                int x = a.Cell.x + dx, y = a.Cell.y + dy;
                if ((dx != 0 || dy != 0) && Map.InBounds(x, y) && !Map.IsSolid(x, y) && Map.DoorAt(x, y) == null) a.Cell = new Int2(x, y);
            }
            int i = Map.Index(a.Cell.x, a.Cell.y);
            switch (a.Kind)
            {
                case "flux":
                    a.CanShock = true;
                    foreach (CrewMember c in Crew) if (!c.Dead && c.Cell == a.Cell) AnomalyTouch(a, c);
                    break;
                case "grav":
                    a.Boing = true;
                    foreach (ItemEntity e in Items.ToArray())
                    {
                        if (e.Holder != null || e.Container != null) continue;
                        Vector2 d = a.Center - e.Pos;
                        if (d.magnitude > 4.5f || d.magnitude < 0.3f) continue;
                        Int2 from = Cell(e.Pos);
                        RemoveFromCell(e);
                        e.Pos += d.normalized;
                        AddToCell(e);
                        if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(Cell(e.Pos)); }
                    }
                    foreach (CrewMember c in Crew)
                    {
                        if (c.Dead) continue;
                        Vector2 d = a.Center - c.Position;
                        if (c.Cell == a.Cell) AnomalyTouch(a, c);
                        else if (d.magnitude <= 4.5f) DragTo(c, c.Position + d.normalized);
                    }
                    break;
                case "pyro":
                    a.PyroTicks += AnomalyProcess;
                    if (a.PyroTicks >= 10f && !Atmos.IsBlocked(i))
                    {
                        a.PyroTicks -= 10f;
                        Atmos.AddGas(i, 5f, 0f, 0f, 5f, 1000f);   // atmos_spawn_air O2=5;plasma=5;TEMP=1000
                    }
                    break;
                case "bluespace":
                    foreach (CrewMember c in Crew.ToArray())
                        if (!c.Dead && Mathf.Abs(c.Cell.x - a.Cell.x) <= 1 && Mathf.Abs(c.Cell.y - a.Cell.y) <= 1) TeleportRandom(c, 4);
                    break;
                case "vortex":
                {
                    // grav(rand(0, 3), rand(2, 3), 50, 25): a ring of tiles, 25 % of them take ex_act at HEAVY or LIGHT force.
                    // floor/ex_act: LIGHT only cracks the tile; HEAVY picks 1 / 2 / 3 (weights 100 / 75 / 100): 1 and 2 scrape
                    // the tile down to space, 3 strips it to plating (80 %) or cracks it. Loose things nearby are flung.
                    int rr = RandInt(rng, 0, 3);
                    bool heavy = RandInt(rng, 2, 3) == 2;
                    for (int t = -rr; t < rr; t++)
                        foreach (Int2 p in new[] { new Int2(a.Cell.x + t, a.Cell.y - rr), new Int2(a.Cell.x - t, a.Cell.y + rr), new Int2(a.Cell.x + rr, a.Cell.y + t), new Int2(a.Cell.x - rr, a.Cell.y - t) })
                        {
                            if (!Map.InBounds(p.x, p.y) || Map.IsSolid(p.x, p.y) || Map.DoorAt(p.x, p.y) != null) continue;
                            int j = Map.Index(p.x, p.y);
                            if (Atmos.IsSpace(j)) continue;
                            if (!heavy || Random01 >= 0.25f) continue;
                            float pk = Random01 * 275f;
                            if (pk < 175f) Breach(p, "вихревая аномалия");
                            else if (Random01 < 0.8f) StripTile(p);
                        }
                    foreach (ItemEntity e in Items.ToArray())
                    {
                        if (e.Holder != null || e.Container != null || (e.Pos - a.Center).magnitude > 2.5f) continue;
                        Int2 from = Cell(e.Pos);
                        RemoveFromCell(e);
                        e.Pos = a.Center + RandInCircle() * 4f;
                        if (Map.IsSolid(Cell(e.Pos).x, Cell(e.Pos).y)) e.Pos = a.Center;
                        AddToCell(e);
                        if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(Cell(e.Pos)); }
                    }
                    break;
                }
            }
        }

        /// <summary>detonate() when the anomaly's life runs out.</summary>
        void AnomalyDetonate(Anomaly a)
        {
            int i = Map.Index(a.Cell.x, a.Cell.y);
            switch (a.Kind)
            {
                case "flux":
                    Explosion(a.Center, 4, 2f, false, null);   // explosion(1, 4, 16): low devastation, wide reach
                    break;
                case "pyro":
                    if (!Atmos.IsBlocked(i)) Atmos.AddGas(i, 500f, 0f, 0f, 500f, 1000f);
                    Creature s = SpawnCreature("slime", a.Center, Random01 < 0.5f ? "red" : "orange");
                    if (s != null) { s.Adult = true; s.Nutrition = 0f; }   // rabid and grown
                    break;
                case "vortex":
                    Explosion(a.Center, 3, 1.5f, false, null);
                    break;
            }
            Effect("shards", a.Center, a.Center, new Color(0.6f, 0.6f, 0.7f), 0.6f);
            ResolveAnomalyTask(a);
        }

        void ResolveAnomalyTask(Anomaly a)
        {
            foreach (StationTask t in Tasks) if (!t.Done && t.Kind == TaskKind.Anomaly && t.Text != null && t.Text.Contains(a.Title) && t.Text.Contains(a.AreaName)) t.Done = true;
        }

        /// <summary>anomalyNeutralize(): smoke, the core drops, the anomaly is gone.</summary>
        public void NeutralizeAnomaly(Anomaly a)
        {
            if (!Anomalies.Remove(a)) return;
            Effect("smoke", a.Center, a.Center, new Color(0.4f, 0.4f, 0.4f), 1.2f);
            Sfx("hiss", a.Center);
            ItemEntity core = SpawnItem(AnomalyCore(a.Kind), a.Center);
            if (core == null) SpawnItem("/obj/item/assembly/signaler/anomaly", a.Center);
            ResolveAnomalyTask(a);
            Announce("Аномалия нейтрализована: " + a.Title + " (" + a.AreaName + ").");
        }

        /// <summary>A remote signaler sends its frequency and code: every anomaly whose core listens there is neutralized.</summary>
        public string SendSignal(CrewMember c, int freq, int code)
        {
            Sfx("multitool", c.Position);
            int n = 0;
            foreach (Anomaly a in Anomalies.ToArray()) if (a.Freq == freq && a.Code == code) { NeutralizeAnomaly(a); n++; }
            int pulsed = PulseSignalers(freq, code);   // signalers in assemblies on this frequency and code
            if (pulsed > 0 && n == 0) return "Сигнал отправлен: сработало сборок — " + pulsed + ".";
            return n > 0 ? "Сигнал отправлен: аномалия нейтрализована!" : "Сигнал отправлен (" + FormatFreq(freq) + ", код " + code + ").";
        }

        public Anomaly AnomalyAt(Int2 cell)
        {
            foreach (Anomaly a in Anomalies) if (a.Cell == cell) return a;
            return null;
        }

        public string AnalyzeAnomaly(Anomaly a)
        {
            return "Анализ... нестабильное поле " + a.Title + " колеблется на частоте " + FormatFreq(a.Freq) + ", код " + a.Code + ".";
        }

        /// <summary>A scientist at the anomaly: the analyzer reads it, the signaler sends its code.</summary>
        StationTask AnomalyTask(Anomaly a)
        {
            foreach (StationTask t in Tasks) if (!t.Done && t.Kind == TaskKind.Anomaly && t.Text != null && t.Text.Contains(a.Title) && t.Text.Contains(a.AreaName)) return t;
            return null;
        }

        void CompleteAnomalyTask(CrewMember c, StationTask t)
        {
            Anomaly best = null;
            float bd = 6f;
            foreach (Anomaly a in Anomalies) { float d = (a.Center - c.Position).magnitude; if (d < bd) { bd = d; best = a; } }
            if (best == null)
            {
                // it drifted off while the scientist walked: the job goes back on the board at its new place
                Anomaly gone = Anomalies.Find(a => t.Text != null && t.Text.Contains(a.Title) && t.Text.Contains(a.AreaName));
                if (gone != null) { t.Done = false; t.Assignee = null; t.Cell = gone.Cell; }
                return;
            }
            Say(c, "Частота " + FormatFreq(best.Freq) + ", код " + best.Code + "… сигнал!");
            NeutralizeAnomaly(best);
        }
    }
}
