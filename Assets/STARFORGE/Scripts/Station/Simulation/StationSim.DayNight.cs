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
        bool[] outdoor, homeLit;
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

        /// <summary>The planetoid's weather (Celadon weather controllers): clear, rain, storm, snow, blizzard, dust,
        /// sandstorm, ash; Power eases toward the spell's strength, a new spell every few minutes.</summary>
        public string Weather = "clear";
        public float WeatherPower;
        float weatherTarget, weatherNext = 30f;

        static readonly string[][] WeatherTable =
        {
            new[] { "earth", "clear:5", "rain:3", "storm:1" },
            new[] { "jungle", "clear:2", "rain:5", "storm:2" },
            new[] { "cold", "clear:2", "snow:5", "blizzard:2" },
            new[] { "desert", "clear:4", "dust:3", "sandstorm:2" },
            new[] { "thin", "clear:4", "dust:4" },
            new[] { "lava", "ash:5", "clear:1" },
        };

        /// <summary>Sets the weather now (admin panel, demos): kind and strength 0..1, held for a few minutes.</summary>
        public void SetWeather(string kind, float power)
        {
            Weather = kind;
            WeatherPower = weatherTarget = Mathf.Clamp01(power);
            weatherNext = Elapsed + 300f;
        }

        void TickWeather(float dt)
        {
            WeatherPower = Mathf.MoveTowards(WeatherPower, weatherTarget, dt / 25f);
            if (Planet == null || Elapsed < weatherNext) return;
            weatherNext = Elapsed + 180f + Random01 * 240f;
            string[] row = System.Array.Find(WeatherTable, w => w[0] == Planet.air) ?? WeatherTable[0];
            int total = 0;
            for (int k = 1; k < row.Length; k++) total += int.Parse(row[k].Split(':')[1]);
            int pick = rng.Next(total);
            for (int k = 1; k < row.Length; k++)
            {
                string[] kv = row[k].Split(':');
                pick -= int.Parse(kv[1]);
                if (pick >= 0) continue;
                if (kv[0] != Weather) { Weather = kv[0]; WeatherPower = 0f; }
                weatherTarget = kv[0] == "clear" ? 0f : 0.45f + Random01 * 0.55f;
                break;
            }
        }

        void TickDayNight(float dt)
        {
            TickWeather(dt);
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
                int home = System.Array.FindIndex(f.areas, ar => ar.path == "/area/starforge/hermit");
                outdoor = new bool[f.area.Length];
                homeLit = new bool[f.area.Length];
                for (int k = 0; k < f.area.Length; k++) { outdoor[k] = areaOut[f.area[k]]; homeLit[k] = f.area[k] == home; }
            }
            return i >= 0 && i < outdoor.Length && (outdoor[i] || homeLit[i]);
        }

        /// <summary>The sky's light on an outdoor tile now (Color.clear indoors).</summary>
        public Color SkyAt(int i)
        {
            if (!IsOutdoor(i)) return Color.clear;
            if (homeLit[i]) { Color o = SkyOf(PlanetSector != null && Planet != null ? Planet.air : "lava"); return new Color(o.r * 0.42f, o.g * 0.42f, o.b * 0.42f); }   // the hermit's home: daylight through the gaps and windows
            bool onPlanetoid = PlanetSector != null && Map.File.areas[Map.File.area[i]].path == "/area/starforge/planetoid";
            return SkyOf(onPlanetoid && Planet != null ? Planet.air : "lava");
        }

        Color SkyOf(string air)
        {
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
