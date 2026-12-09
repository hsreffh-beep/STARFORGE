using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The jukebox (SierraBay12 jukebox, its Europa library; BM /obj/machinery/jukebox on the map): a click opens the
    /// track list; the chosen track plays from the jukebox for everyone around it, fading with distance (falloff 3 tiles
    /// clear, silent beyond 12); "Стоп" stops it. Without power in its area it falls silent.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[][] JukeboxTracks =
        {
            new[] { "in_orbit", "Chronox — In Orbit" }, new[] { "nebula", "Pulse Emitter — Nebula" }, new[] { "monument", "Six Umbrellas — Monument" },
            new[] { "torn", "Macamoto — Torn" }, new[] { "martian_cowboy", "Martian Cowboy" }, new[] { "wild_encounters", "Wild Encounters" },
            new[] { "eighties_all_over_again", "80s All Over Again" }, new[] { "as_far_as_it_gets", "As Far As It Gets" },
        };
        /// <summary>Jukebox object index -> the track playing.</summary>
        public readonly Dictionary<int, string> JukeboxPlaying = new Dictionary<int, string>();

        public int JukeboxAt(Int2 cell)
        {
            foreach (int k in Map.ObjectsAt(cell.x, cell.y))
                if (!Map.Removed[k] && Map.File.objects[k].type != null && Map.File.objects[k].type.StartsWith("/obj/machinery/jukebox")) return k;
            return -1;
        }

        public bool JukeboxPowered(int k)
        {
            StationObject o = Map.File.objects[k];
            int i = Map.Index(o.x, o.y);
            return AreaPowered(Map.File.area[i]);
        }

        public string PlayJukebox(CrewMember c, int k, string track)
        {
            if (k < 0) return null;
            if (track == null) { JukeboxPlaying.Remove(k); Sfx("button", c.Position); return "Музыка смолкла."; }
            if (!JukeboxPowered(k)) return "Автомат обесточен.";
            JukeboxPlaying[k] = track;
            Sfx("button", c.Position);
            string title = track;
            foreach (string[] t in JukeboxTracks) if (t[0] == track) title = t[1];
            return "Играет: " + title + ".";
        }
    }
}
