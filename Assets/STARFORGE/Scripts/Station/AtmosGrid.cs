using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Tile gas simulation after SS13 (LINDA): every open tile holds O2, N2, CO2 and plasma in moles plus a temperature.
    /// Only "active" tiles (with a difference to a neighbour) are processed. Space is an infinite vacuum.
    /// Pressure follows PV = nRT with the SS13 tile volume of 2500 L.
    /// </summary>
    public class AtmosGrid
    {
        public const float TileVolume = 2500f;
        public const float R = 8.31f;
        public const float T20C = 293.15f;
        public const float StandardO2 = 21.82f, StandardN2 = 82.10f;
        const float ShareRatio = 0.22f;
        const float SpaceShare = 0.45f;
        const float SettleMoles = 0.05f;

        public readonly int Width, Height;
        public readonly float[] O2, N2, CO2, Plasma, Temp;
        public readonly float[] Fire;              // > 0 while a hotspot burns
        readonly bool[] blocked;                   // walls, closed doors, windows
        readonly bool[] space;
        readonly bool[] active;
        readonly List<int> activeList = new List<int>();
        readonly List<int> next = new List<int>();
        public int ActiveCount { get { return activeList.Count; } }
        public int FireCount;

        public AtmosGrid(int width, int height)
        {
            Width = width;
            Height = height;
            int n = width * height;
            O2 = new float[n]; N2 = new float[n]; CO2 = new float[n]; Plasma = new float[n]; Temp = new float[n];
            Fire = new float[n];
            blocked = new bool[n];
            space = new bool[n];
            active = new bool[n];
        }

        public void InitTile(int i, bool isSpace, bool isBlocked)
        {
            space[i] = isSpace;
            blocked[i] = isBlocked;
            if (isSpace || isBlocked)
            {
                O2[i] = N2[i] = CO2[i] = Plasma[i] = 0f;
                Temp[i] = isSpace ? 2.7f : T20C;
                return;
            }
            O2[i] = StandardO2;
            N2[i] = StandardN2;
            Temp[i] = T20C;
        }

        public bool IsSpace(int i) { return space[i]; }
        public bool IsBlocked(int i) { return blocked[i]; }
        public float Moles(int i) { return O2[i] + N2[i] + CO2[i] + Plasma[i]; }

        /// <summary>Pressure in kPa.</summary>
        public float Pressure(int i)
        {
            if (space[i]) return 0f;
            return Moles(i) * R * Temp[i] / TileVolume;
        }

        public float PartialO2(int i)
        {
            float m = Moles(i);
            return m > 0f ? Pressure(i) * O2[i] / m : 0f;
        }

        public void Activate(int i)
        {
            if (i < 0 || i >= active.Length || active[i] || blocked[i] || space[i]) return;
            active[i] = true;
            activeList.Add(i);
        }

        public void ActivateAround(int i)
        {
            Activate(i);
            int x = i % Width, y = i / Width;
            if (x > 0) Activate(i - 1);
            if (x < Width - 1) Activate(i + 1);
            if (y > 0) Activate(i - Width);
            if (y < Height - 1) Activate(i + Width);
        }

        /// <summary>A wall, window or door changed: the tile may now connect or separate rooms.</summary>
        public void SetBlocked(int i, bool b)
        {
            if (blocked[i] == b) return;
            blocked[i] = b;
            if (!b && !space[i] && Moles(i) <= 0f) Temp[i] = T20C;
            ActivateAround(i);
        }

        /// <summary>Turns a tile into open space (hull breach).</summary>
        public void Breach(int i)
        {
            space[i] = true;
            blocked[i] = false;
            O2[i] = N2[i] = CO2[i] = Plasma[i] = 0f;
            ActivateAround(i);
        }

        /// <summary>Closes a breach again (patched wall or floor).</summary>
        public void Seal(int i, bool asWall)
        {
            space[i] = false;
            blocked[i] = asWall;
            O2[i] = N2[i] = CO2[i] = Plasma[i] = 0f;
            Temp[i] = T20C;
            ActivateAround(i);
        }

        public void AddGas(int i, float o2, float n2, float co2, float plasma, float temp)
        {
            if (blocked[i] || space[i]) return;
            float before = Moles(i), added = o2 + n2 + co2 + plasma;
            if (before + added > 0f && added > 0f) Temp[i] = (Temp[i] * before + temp * added) / (before + added);
            O2[i] = Mathf.Max(0f, O2[i] + o2);
            N2[i] = Mathf.Max(0f, N2[i] + n2);
            CO2[i] = Mathf.Max(0f, CO2[i] + co2);
            Plasma[i] = Mathf.Max(0f, Plasma[i] + plasma);
            Activate(i);
        }

        public void Ignite(int i, float temperature)
        {
            if (blocked[i] || space[i]) return;
            Temp[i] = Mathf.Max(Temp[i], temperature);
            Activate(i);
        }

        /// <summary>One atmos step: share gas between neighbours, vent to space, burn plasma.</summary>
        public void Process()
        {
            next.Clear();
            FireCount = 0;
            for (int k = 0; k < activeList.Count; k++)
            {
                int i = activeList[k];
                active[i] = false;
                if (blocked[i] || space[i]) continue;
                float maxDiff = 0f;
                int x = i % Width, y = i / Width;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= Width || ny >= Height) continue;
                    int j = nx + ny * Width;
                    if (blocked[j]) continue;
                    if (space[j])
                    {
                        float lost = Moles(i) * SpaceShare;
                        if (lost > 0.01f)
                        {
                            O2[i] *= 1f - SpaceShare; N2[i] *= 1f - SpaceShare; CO2[i] *= 1f - SpaceShare; Plasma[i] *= 1f - SpaceShare;
                            maxDiff = Mathf.Max(maxDiff, lost);
                        }
                        continue;
                    }
                    float diff = Mathf.Abs(Moles(i) - Moles(j)) + Mathf.Abs(Temp[i] - Temp[j]) * 0.01f;
                    if (diff < SettleMoles && Plasma[i] < 0.01f && Plasma[j] < 0.01f) continue;
                    Share(i, j);
                    maxDiff = Mathf.Max(maxDiff, diff);
                    if (!active[j]) next.Add(j);
                }
                Burn(i);
                if (Fire[i] > 0f) FireCount++;
                if (maxDiff > SettleMoles || Fire[i] > 0f) next.Add(i);
            }
            activeList.Clear();
            foreach (int i in next) Activate(i);
        }

        void Share(int a, int b)
        {
            float ma = Moles(a), mb = Moles(b);
            float heatA = Temp[a] * ma, heatB = Temp[b] * mb;
            Move(O2, a, b); Move(N2, a, b); Move(CO2, a, b); Move(Plasma, a, b);
            float na = Moles(a), nb = Moles(b);
            float heat = (heatB - heatA) * ShareRatio;
            if (na > 0f) Temp[a] = Mathf.Max(2.7f, (heatA + heat) / na);
            if (nb > 0f) Temp[b] = Mathf.Max(2.7f, (heatB - heat) / nb);
        }

        static void Move(float[] gas, int a, int b)
        {
            float delta = (gas[b] - gas[a]) * ShareRatio;
            gas[a] += delta;
            gas[b] -= delta;
        }

        /// <summary>Plasma fire: needs plasma, oxygen and heat; makes CO2 and more heat.</summary>
        void Burn(int i)
        {
            if (Plasma[i] < 0.3f || O2[i] < 0.3f || Temp[i] < 373f)
            {
                Fire[i] = Mathf.Max(0f, Fire[i] - 0.25f);
                return;
            }
            // A plasma fire burns for a while, not in a flash: a share of the fuel per step (BM plasma burn rate).
            float burned = Mathf.Min(Plasma[i], Mathf.Min(O2[i] * 0.5f, 0.25f + Plasma[i] * 0.05f));
            Plasma[i] -= burned;
            O2[i] -= burned * 2f;
            if (O2[i] < 0f) O2[i] = 0f;
            CO2[i] += burned;
            float m = Moles(i);
            if (m > 0f) Temp[i] += burned * 3000f / m;
            Fire[i] = 1f;
        }
    }
}
