using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public class ZoneTrap { public Int2 Cell; public string Kind; public float Ready, ActiveUntil; public Int2 Pair = new Int2(-1, -1); }

    /// <summary>
    /// The Zone (SierraBay12 mods/anomaly: STALKER-style anomalies): fields of nearly invisible traps on the planetoid's
    /// open ground, a faint shimmer the only sign of them:
    ///   - Электра: a discharge (burns, stun), Жарка: a jet of flame, Трамплин: throws you 3-4 tiles and bruises you,
    ///     Вспышка: a blinding flash, Рвач: tears at whoever steps in, Телепорт: a pair, steps you to the other end;
    ///   - each recharges a few seconds after it goes off; a bolt (or anything) thrown onto one sets it off harmlessly;
    ///   - an anomaly detector held in the hand beeps faster the nearer one is and marks those within 3 tiles;
    ///   - artefacts lie in the fields: carried, each helps (the pearl closes wounds, the spirit-firefly heals burns, the
    ///     crystal draws out poison, the fireball warms and turns the flame jet, the spring keeps the discharge off, the
    ///     gravi-blocker keeps you on your feet at the springboard, the gravi-flyer lightens your step), and they sell.
    /// </summary>
    public partial class StationSim
    {
        public readonly List<ZoneTrap> ZoneTraps = new List<ZoneTrap>();
        public const string ZoneDetector = "/obj/item/anomaly_detector", ZoneBolt = "/obj/item/stack/anomaly_bolt";
        static readonly string[] ZoneKinds = { "electra", "zharka", "trampline", "vspishka", "rvach", "teleport" };
        static readonly string[] Artefacts = { "zjemchug", "svetlyak", "crystal", "fire_ball", "pruzhina", "gravi", "flyer" };
        float zoneTick;

        public static string ArtefactType(string a) { return "/obj/item/artefact/" + a; }
        bool CarriesArtefact(CrewMember c, string a)
        {
            string t = ArtefactType(a);
            foreach (ItemEntity e in c.AllItems()) if (e.Def.type == t) return true;
            return false;
        }

        void SpawnZone()
        {
            ZoneTraps.Clear();
            if (PlanetSector == null || planetGround.Count == 0) return;
            StationNamedPoint home = Map.File.levelPoints != null ? System.Array.Find(Map.File.levelPoints, q => q.name == "ghostrole_hermit") : null;
            System.Random r = new System.Random(Seed * 59 + 3);
            int fields = 0;
            for (int tries = 0; tries < 300 && fields < 6; tries++)
            {
                Int2 c = Map.FromIndex(planetGround[r.Next(planetGround.Count)]);
                if (home != null && (new Vector2(c.x - home.x, c.y - home.y)).sqrMagnitude < 20f * 20f) continue;
                if (ZoneTraps.Exists(z => (z.Cell.x - c.x) * (z.Cell.x - c.x) + (z.Cell.y - c.y) * (z.Cell.y - c.y) < 15 * 15)) continue;
                fields++;
                string kind = ZoneKinds[r.Next(ZoneKinds.Length)];
                int n = 4 + r.Next(4);
                List<ZoneTrap> made = new List<ZoneTrap>();
                for (int k = 0; k < n * 3 && made.Count < n; k++)
                {
                    Int2 p = new Int2(c.x + r.Next(-4, 5), c.y + r.Next(-4, 5));
                    if (!Map.InBounds(p.x, p.y) || Map.IsSolid(p.x, p.y) || IsPlanetWater(p) || !InPlanet(new Vector2(p.x, p.y))) continue;
                    if (ZoneTraps.Exists(z => z.Cell == p)) continue;
                    ZoneTrap z2 = new ZoneTrap { Cell = p, Kind = kind == "teleport" && made.Count % 2 == 1 ? "teleport" : (r.Next(4) == 0 ? ZoneKinds[r.Next(ZoneKinds.Length - 1)] : kind) };
                    ZoneTraps.Add(z2);
                    made.Add(z2);
                }
                // teleports come in pairs; a lone one turns into a springboard
                List<ZoneTrap> tp = made.FindAll(z => z.Kind == "teleport");
                for (int k = 0; k + 1 < tp.Count; k += 2) { tp[k].Pair = tp[k + 1].Cell; tp[k + 1].Pair = tp[k].Cell; }
                if (tp.Count % 2 == 1) tp[tp.Count - 1].Kind = "trampline";
                // an artefact or two in the middle of the field
                for (int a = 0; a < 1 + r.Next(2); a++)
                {
                    Vector2 at = new Vector2(c.x + 0.5f + r.Next(-2, 3), c.y + 0.5f + r.Next(-2, 3));
                    if (Map.IsSolid(Cell(at).x, Cell(at).y)) continue;
                    SpawnItem(ArtefactType(Artefacts[r.Next(Artefacts.Length)]), at);
                }
            }
        }

        public ZoneTrap TrapAt(Int2 c) { return ZoneTraps.Find(z => z.Cell == c); }

        /// <summary>The trap goes off (on who stepped in; null for a bolt).</summary>
        void FireTrap(ZoneTrap z, CrewMember who)
        {
            if (Elapsed < z.Ready) return;
            z.Ready = Elapsed + (z.Kind == "teleport" ? 2f : 5f);
            z.ActiveUntil = Elapsed + 1.2f;
            Vector2 at = new Vector2(z.Cell.x + 0.5f, z.Cell.y + 0.5f);
            switch (z.Kind)
            {
                case "electra":
                    Sfx("zap", at);
                    Effect("spark", at, at, new Color(0.6f, 0.8f, 1f), 0.6f);
                    if (who != null && !CarriesArtefact(who, "pruzhina")) { who.Burn += 25f; who.Knockdown = Mathf.Max(who.Knockdown, 3f); Pain(who, 30f); }
                    break;
                case "zharka":
                    Sfx("bamf", at);
                    Atmos.Ignite(Map.Index(z.Cell.x, z.Cell.y), 900f);
                    if (who != null) { float d = CarriesArtefact(who, "fire_ball") ? 6f : 30f; who.Burn += d; Pain(who, d); }
                    break;
                case "trampline":
                    Sfx("punch", at);
                    if (who != null && !CarriesArtefact(who, "gravi"))
                    {
                        Vector2 dir = Random.insideUnitCircle.normalized;
                        Vector2 to = at + dir * (3f + Random01);
                        if (!Map.IsSolid(Cell(to).x, Cell(to).y)) who.Position = to;
                        who.Brute += 15f;
                        who.Knockdown = Mathf.Max(who.Knockdown, 2f);
                    }
                    break;
                case "vspishka":
                    Flashbang(at, 3, null);
                    if (who != null) Hallucinate(who, 60f);
                    break;
                case "rvach":
                    Sfx("splat", at);
                    if (who != null) { who.Brute += 35f; Pain(who, 40f); who.Knockdown = Mathf.Max(who.Knockdown, 2f); AddMess(z.Cell, "fx_bm_drip1"); }
                    break;
                case "teleport":
                    Effect("mist", at, at, new Color(0.5f, 0.4f, 1f), 0.8f);
                    Sfx("phasein", at);
                    if (who != null && z.Pair.x >= 0) { ZoneTrap other = TrapAt(z.Pair); if (other != null) other.Ready = Elapsed + 2f; who.Position = new Vector2(z.Pair.x + 0.5f, z.Pair.y + 0.5f); }
                    break;
            }
        }

        /// <summary>Something thrown lands (StationSim.Inventory Throw): a bolt sets a trap off harmlessly.</summary>
        void ZoneItemLanded(ItemEntity e, Vector2 p)
        {
            ZoneTrap z = ZoneTraps.Count > 0 ? TrapAt(Cell(p)) : null;
            if (z != null) FireTrap(z, null);
        }

        void TickZone(float dt)
        {
            if (ZoneTraps.Count == 0) return;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon || c.InTransit) continue;
                ZoneTrap z = TrapAt(c.Cell);
                if (z != null) FireTrap(z, c);
            }
            zoneTick -= dt;
            if (zoneTick > 0f) return;
            zoneTick = 1f;
            foreach (CrewMember c in Crew)
            {
                if (c.Dead || c.IsSilicon) continue;
                // the artefacts' gifts, once a second
                if (CarriesArtefact(c, "zjemchug")) c.Brute = Mathf.Max(0f, c.Brute - 0.3f);
                if (CarriesArtefact(c, "svetlyak")) c.Burn = Mathf.Max(0f, c.Burn - 0.3f);
                if (CarriesArtefact(c, "crystal")) c.Tox = Mathf.Max(0f, c.Tox - 0.3f);
                if (CarriesArtefact(c, "fire_ball") && c.BodyTemp < BodyTempNormal) c.BodyTemp = Mathf.Min(BodyTempNormal, c.BodyTemp + 2f);
                // the detector beeps the nearer a trap is
                if (!c.IsPlayer) continue;
                ItemEntity det = c.FindItem(d => d.type == ZoneDetector);
                if (det == null || !(c.Hands[0] == det || c.Hands[1] == det)) continue;
                float best = 999f;
                foreach (ZoneTrap z in ZoneTraps) best = Mathf.Min(best, (new Vector2(z.Cell.x + 0.5f, z.Cell.y + 0.5f) - c.Position).magnitude);
                if (best < 8f) { Sfx("button", c.Position); if (best < 3f && Random01 < 0.3f) Notice("Детектор пищит не переставая: аномалия совсем рядом!"); }
            }
        }

        public float SlowdownFromArtefacts(CrewMember c) { return CarriesArtefact(c, "flyer") ? -0.3f : 0f; }

        /// <summary>Traps the player's detector shows (within 3 tiles of them, the detector in hand).</summary>
        public bool DetectorShows(ZoneTrap z)
        {
            CrewMember p = Player;
            if (p == null) return false;
            ItemEntity det = p.FindItem(d => d.type == ZoneDetector);
            if (det == null || !(p.Hands[0] == det || p.Hands[1] == det)) return false;
            return (new Vector2(z.Cell.x + 0.5f, z.Cell.y + 0.5f) - p.Position).sqrMagnitude < 9f;
        }
    }
}
