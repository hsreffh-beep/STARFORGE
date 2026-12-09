using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Weather that does something (SierraBay12 mods/weather, BM ash storms), for whoever is out under the open sky:
    ///   - snow: a blizzard chills the body and drags at the legs, unless a winter coat, a space suit or a hardsuit keeps
    ///     it off;
    ///   - sandstorm and dust: grit flays exposed skin and slows the walk; a suit and a mask keep it off;
    ///   - ash: a burning ash storm (Lavaland), only a sealed suit keeps it off;
    ///   - rain: puts out fires and burning people, wets the ground;
    ///   - storm: as rain, and lightning strikes near people now and then, burning and stunning whoever it hits.
    /// The stronger the weather, the harder it bites. Indoors and in the hermit's home nothing of it reaches you.
    /// </summary>
    public partial class StationSim
    {
        float weatherFxTimer, lightningTimer = 20f;

        bool UnderSky(CrewMember c)
        {
            if (!Map.InBounds(c.Cell.x, c.Cell.y)) return false;
            int i = Map.Index(c.Cell.x, c.Cell.y);
            return IsOutdoor(i) && !(homeLit != null && i < homeLit.Length && homeLit[i]);
        }

        bool WornHas(CrewMember c, string slot, params string[] words)
        {
            ItemEntity e;
            if (!c.Worn.TryGetValue(slot, out e) || e == null) return false;
            foreach (string w in words) if (e.Def.type.Contains(w)) return true;
            return false;
        }

        void TickWeatherFx(float dt)
        {
            weatherFxTimer -= dt;
            float pw = WeatherPower;
            string w = Weather;
            if (weatherFxTimer <= 0f)
            {
                weatherFxTimer = 2f;
                foreach (CrewMember c in Crew)
                {
                    c.WeatherSlow = 0f;
                    if (c.Dead || c.IsSilicon || c.InTransit || pw < 0.05f || !UnderSky(c)) continue;
                    bool sealedSuit = WornHas(c, "suit", "space", "hardsuit", "mod", "bomb", "fire", "radiation");
                    switch (w)
                    {
                        case "snow":
                            if (!sealedSuit && !WornHas(c, "suit", "winter", "coat", "jacket")) { c.BodyTemp -= 1.5f * pw; if (c.IsPlayer && Random01 < 0.05f) Notice("Метель пробирает до костей."); }
                            c.WeatherSlow = 0.4f * pw;
                            break;
                        case "sandstorm":
                        case "dust":
                            if (!sealedSuit && !WornHas(c, "mask", "gas", "breath")) { c.Brute += (w == "sandstorm" ? 0.6f : 0.2f) * pw; if (c.IsPlayer && Random01 < 0.05f) Notice("Песок сечёт кожу."); }
                            c.WeatherSlow = (w == "sandstorm" ? 0.3f : 0.1f) * pw;
                            break;
                        case "ash":
                            if (!sealedSuit) { c.Burn += 1f * pw; if (c.IsPlayer && Random01 < 0.08f) Notice("Горячий пепел жжёт кожу! Укройтесь!"); }
                            break;
                        case "rain":
                        case "storm":
                            if (c.OnFire && Random01 < 0.5f * pw) { c.OnFire = false; if (c.IsPlayer) Notice("Дождь гасит огонь на вас."); }
                            break;
                    }
                }
                // rain puts out fires on open ground
                if ((w == "rain" || w == "storm") && pw > 0.2f)
                    foreach (CrewMember c in Crew)
                    {
                        if (!c.IsPlayer || !UnderSky(c)) continue;
                        for (int k = 0; k < 6; k++)
                        {
                            Int2 t = Cell(c.Position + Random.insideUnitCircle * 8f);
                            if (!Map.InBounds(t.x, t.y)) continue;
                            int i = Map.Index(t.x, t.y);
                            if (IsOutdoor(i) && Atmos.Fire[i] > 0f) Atmos.Fire[i] = 0f;
                        }
                    }
            }
            // lightning near people under a storm
            if (w != "storm" || pw < 0.4f) return;
            lightningTimer -= dt;
            if (lightningTimer > 0f) return;
            lightningTimer = 12f + Random01 * 25f / pw;
            CrewMember near = Crew.Find(c => c.IsPlayer && UnderSky(c));
            if (near == null) return;
            Vector2 at = near.Position + Random.insideUnitCircle * 10f;
            Int2 cell = Cell(at);
            if (!Map.InBounds(cell.x, cell.y) || !IsOutdoor(Map.Index(cell.x, cell.y))) return;
            Vector2 c0 = new Vector2(cell.x + 0.5f, cell.y + 0.5f);
            Effect("spark", c0 + Vector2.up * 6f, c0, new Color(0.85f, 0.9f, 1f), 0.4f);
            Effect("spark", c0, c0, new Color(0.85f, 0.9f, 1f), 0.6f);
            Sfx("zap", c0);
            PendingShake = Mathf.Max(PendingShake, 0.25f);
            foreach (CrewMember c in Crew)
                if (!c.Dead && (c.Position - c0).sqrMagnitude < 2.2f) { c.Burn += 20f; c.Knockdown = Mathf.Max(c.Knockdown, 3f); Notice("В " + c.FirstName + " бьёт молния!", c); }
            if (!IsPlanetWater(cell) && Random01 < 0.3f) Atmos.Ignite(Map.Index(cell.x, cell.y), 800f);
        }
    }
}
