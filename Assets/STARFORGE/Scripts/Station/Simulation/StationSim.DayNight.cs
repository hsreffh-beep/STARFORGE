using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Day and night on the open ground of the worlds (the planetoid, Lavaland's surface):
    ///   - the planetoid turns: a day of DayMinutes (24 by default), the sun up at a quarter, highest at half, down at
    ///     three quarters; the sky's light follows it, with a warm band at dawn and dusk and a dim night of the world's
    ///     own colour (moonlit blue on the ocean world, green-black in the jungle, bright blue-white on snow, purple over
    ///     the desert, red-brown on the rock);
    ///   - a lava world and Lavaland never see night: the ground is lit by the molten rock and the ash-red sky;
    ///   - the air follows the sun: the planetoid's ground warms by day and cools at night (a desert hotter, snow colder).
    /// Indoors (any other area) is lit by lamps only (StationRenderer.RecomputeLights asks SkyAt per tile).
    /// </summary>
    public partial class StationSim
    {
        public float DayMinutes = 24f;
        public float DayTime = 0.32f;   // 0..1 of a day: the shift starts in the morning
        bool[] outdoor;
        float dayAirAt;

        /// <summary>The sun's height: -1 midnight, 0 at the horizon, 1 noon.</summary>
        public float SunHeight { get { return Mathf.Sin((DayTime - 0.25f) * Mathf.PI * 2f); } }

        public string DayPhase
        {
            get
            {
                float s = SunHeight;
                if (s > 0.25f) return "день";
                if (s > -0.15f) return DayTime < 0.5f ? "утро" : "вечер";
                return "ночь";
            }
        }

        void TickDayNight(float dt)
        {
            DayTime = Mathf.Repeat(DayTime + dt / Mathf.Max(60f, DayMinutes * 60f), 1f);
            if (Planet == null || Elapsed < dayAirAt) return;
            dayAirAt = Elapsed + 10f;
            if (Planet.air == "lava") return;
            // the ground air drifts toward the hour's temperature
            float baseT = Planet.air == "cold" ? 248f : Planet.air == "desert" ? 318f : Planet.air == "jungle" ? 303f : Planet.air == "thin" ? 282f : 293f;
            float swing = Planet.air == "desert" ? 22f : Planet.air == "cold" ? 14f : Planet.air == "thin" ? 18f : 9f;
            float target = baseT + swing * SunHeight;
            foreach (int i in planetGround)
                if (Atmos.Fire[i] <= 0f) Atmos.Temp[i] = Mathf.Lerp(Atmos.Temp[i], target, 0.08f);
        }

        /// <summary>Whether a tile is under the open sky (planet ground, Lavaland's outdoors).</summary>
        public bool IsOutdoor(int i)
        {
            if (outdoor == null)
            {
                StationFile f = Map.File;
                bool[] areaOut = new bool[f.areas.Length];
                for (int a = 0; a < f.areas.Length; a++)
                {
                    string p = f.areas[a].path ?? "";
                    areaOut[a] = p == "/area/starforge/planetoid" || p.StartsWith("/area/lavaland/surface/outdoors");
                }
                outdoor = new bool[f.area.Length];
                for (int k = 0; k < f.area.Length; k++) outdoor[k] = areaOut[f.area[k]];
            }
            return i >= 0 && i < outdoor.Length && outdoor[i];
        }

        /// <summary>The sky's light on an outdoor tile now (Color.clear indoors).</summary>
        public Color SkyAt(int i)
        {
            if (!IsOutdoor(i)) return Color.clear;
            bool onPlanetoid = PlanetSector != null && Map.File.areas[Map.File.area[i]].path == "/area/starforge/planetoid";
            string air = onPlanetoid && Planet != null ? Planet.air : "lava";
            if (air == "lava") return new Color(0.78f, 0.5f, 0.38f);   // Lavaland and lava worlds: always day, ash-red light
            Color day, night;
            switch (air)
            {
                case "jungle": day = new Color(0.86f, 0.96f, 0.8f); night = new Color(0.05f, 0.1f, 0.09f); break;
                case "cold": day = new Color(0.94f, 0.97f, 1.04f); night = new Color(0.14f, 0.18f, 0.3f); break;
                case "desert": day = new Color(1.04f, 0.94f, 0.76f); night = new Color(0.11f, 0.08f, 0.18f); break;
                case "thin": day = new Color(0.98f, 0.82f, 0.72f); night = new Color(0.1f, 0.06f, 0.08f); break;
                default: day = new Color(0.98f, 0.96f, 0.9f); night = new Color(0.08f, 0.11f, 0.22f); break;
            }
            float s = SunHeight;
            float light = Mathf.Clamp01(s * 2.4f + 0.35f);
            Color c = Color.Lerp(night, day, light * light * (3f - 2f * light));
            float dusk = Mathf.Exp(-(s / 0.2f) * (s / 0.2f));   // the sun at the horizon: orange
            c = Color.Lerp(c, new Color(1f, 0.55f, 0.32f) * Mathf.Max(0.35f, light), dusk * 0.55f);
            return c;
        }
    }
}
