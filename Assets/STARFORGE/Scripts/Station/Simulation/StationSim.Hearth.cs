using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A fireplace on the map (BM structure/fireplace).</summary>
    public class Hearth
    {
        public int Obj, X, Y, Dir;
        public float Px, Py;     // the map object's pixel offset (the 64 px sprite sits where the mapper put it)
        public float Fuel;       // seconds of burning stacked up while it is cold
        public float BurnLeft;   // seconds left while it burns
        public bool Lit;
        public Vector2 Center { get { return new Vector2(X + Px / 32f + 1f, Y + Py / 32f + 1f); } }   // the middle of the 64 x 64 sprite
    }

    /// <summary>
    /// BM fireplace.dm: wood and paper go in as fuel (a log 1000 s, a sheet of wood 1000 s each up to the cap, paper 50 s,
    /// a paper bin 50 s a sheet; at most 5000 s), a lighter, a lit match, a flare or a lit welder lights it, it burns
    /// down and goes out. While it burns it warms the room (hotspot_expose 500 K on its tile: here the air around it
    /// creeps up to a warm 300 K), lights the room by how much fuel is left (light 1 to 6) and people sitting by it feel
    /// better. The fire is drawn with BM's fireplace_fire1/fire4 and fireplace_glow overlays.
    /// </summary>
    public partial class StationSim
    {
        public const float HearthLog = 1000f, HearthPaper = 50f, HearthMax = 5000f;
        public readonly List<Hearth> Hearths = new List<Hearth>();
        float hearthCozyAt;

        void InitHearths()
        {
            StationFile f = Map.File;
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (o.type == null || !o.type.StartsWith("/obj/structure/fireplace") || Map.Removed[k]) continue;
                Hearths.Add(new Hearth { Obj = k, X = o.x, Y = o.y, Dir = o.dir, Px = o.px, Py = o.py });
            }
        }

        public Hearth HearthAt(Int2 cell)
        {
            foreach (Hearth h in Hearths)
            {
                if (Map.Removed[h.Obj]) continue;
                Vector2 c = h.Center;   // the 64 px fireplace covers about two tiles around its middle
                if (cell.x + 0.5f >= c.x - 1.1f && cell.x + 0.5f <= c.x + 1.1f && cell.y + 0.5f >= c.y - 1.1f && cell.y + 0.5f <= c.y + 1.1f) return h;
            }
            return null;
        }

        /// <summary>What a fireplace burns for, in seconds (0: it does not burn).</summary>
        public static float HearthFuelOf(ItemEntity e)
        {
            if (e == null) return 0f;
            string t = e.Def.type;
            if (t.StartsWith("/obj/item/grown/log")) return HearthLog;
            if (t.StartsWith("/obj/item/stack/sheet/mineral/wood")) return HearthLog * Mathf.Max(1, e.Amount);
            if (t.StartsWith("/obj/item/paper_bin")) return HearthPaper * Mathf.Max(1, e.Contents.Count);
            if (t == "/obj/item/paper" || t.StartsWith("/obj/item/paper/")) return HearthPaper;
            return 0f;
        }

        public float HearthLeft(Hearth h) { return h.Lit ? h.BurnLeft : h.Fuel; }

        /// <summary>Feeds the fire what is in the hand.</summary>
        public string FeedHearth(CrewMember c, Hearth h, ItemEntity e)
        {
            float fuel = HearthFuelOf(e);
            if (fuel <= 0f) return null;
            float space = HearthMax - HearthLeft(h);
            if (space < 1f) return "В камин больше не влезет.";
            if (e.Def.type.StartsWith("/obj/item/stack/sheet/mineral/wood"))
            {
                int logs = Mathf.Min(e.Amount, Mathf.Max(1, Mathf.FloorToInt(space / HearthLog)));
                AddHearthFuel(h, logs * HearthLog);
                e.Amount -= logs;
                if (e.Amount <= 0) Destroy(e);
                Sfx("woodhit", h.Center);
                return "Вы подкладываете в камин доски (" + logs + ").";
            }
            AddHearthFuel(h, Mathf.Min(fuel, space));
            Destroy(e);
            Sfx("pageturn", h.Center);
            return "Вы бросаете в камин " + e.Def.name + ".";
        }

        void AddHearthFuel(Hearth h, float s)
        {
            if (h.Lit) h.BurnLeft = Mathf.Min(HearthMax, h.BurnLeft + s);
            else h.Fuel = Mathf.Clamp(h.Fuel + s, 0f, HearthMax);
        }

        public string LightHearth(CrewMember c, Hearth h, ItemEntity flame)
        {
            if (h.Lit) return "Камин уже горит.";
            if (h.Fuel <= 0f) return "Камину нужно топливо: дрова или бумага.";
            if (!IsFlame(flame)) return "Нужен огонь: зажигалка, спичка или горящая сварка.";
            h.Lit = true;
            h.BurnLeft = h.Fuel;
            h.Fuel = 0f;
            Sfx("ignite", h.Center);
            Notice(c.FirstName + " разжигает камин.", c);
            return "Камин разгорается.";
        }

        public string HearthText(Hearth h)
        {
            if (h.Lit) return "Камин горит, тепло и уютно. Огня хватит ещё на " + Mathf.CeilToInt(h.BurnLeft / 60f) + " мин.";
            return h.Fuel > 0f ? "В камине лежат дрова (" + Mathf.CeilToInt(h.Fuel / 60f) + " мин. огня). Нужно разжечь." : "Холодный камин. Положите дрова или бумагу.";
        }

        /// <summary>BM light by burn_time_remaining: 0-500 ds light 1 ... 2000+ light 6 (here in seconds / 10).</summary>
        public static float HearthLight(Hearth h)
        {
            if (!h.Lit) return 0f;
            float s = h.BurnLeft * 10f;
            return s < 500f ? 1f : s < 1000f ? 2f : s < 1500f ? 3f : s < 2000f ? 4f : 6f;
        }

        void TickHearths(float dt)
        {
            bool cozy = Elapsed >= hearthCozyAt;
            if (cozy) hearthCozyAt = Elapsed + 5f;
            foreach (Hearth h in Hearths)
            {
                if (!h.Lit) continue;
                if (Map.Removed[h.Obj]) { h.Lit = false; continue; }
                h.BurnLeft -= dt;
                if (h.BurnLeft <= 0f) { h.Lit = false; h.BurnLeft = 0f; Notice("Камин догорает и гаснет.", null); continue; }
                // the warmth: the hearth tile and the one in front creep up to a warm 300 K
                Int2 front = new Int2(h.X, h.Y - 1);
                foreach (Int2 t in new[] { new Int2(h.X, h.Y), front })
                {
                    if (!Map.InBounds(t.x, t.y)) continue;
                    int i = Map.Index(t.x, t.y);
                    if (Atmos.Temp[i] < 300f) Atmos.Temp[i] = Mathf.Min(300f, Atmos.Temp[i] + dt * 0.8f);
                }
                // sitting by the fire (BM: no mood event of its own here; the comfy fire sound and warmth)
                if (cozy)
                    foreach (CrewMember c in Crew)
                        if (!c.Dead && !c.IsSilicon && (c.Position - h.Center).sqrMagnitude < 9f) { c.MoodBonus = Mathf.Max(c.MoodBonus, 6f); c.Boredom = Mathf.Max(0f, c.Boredom - 1f); }
            }
        }
    }
}
