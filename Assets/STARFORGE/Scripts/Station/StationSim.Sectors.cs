using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Sectors of space (BM space z-levels with their ruins, stitched into one map by import_station.py): which sector a
    /// point is in, the notice when someone enters one, and the map's edge: drifting off one side of space brings you back
    /// in from the opposite side, as BM's linked space levels do (TRANSITIONEDGE).
    /// </summary>
    public partial class StationSim
    {
        public const float TransitionEdge = 2f;
        StationSector lastSector;

        /// <summary>Open space (no lattice, nothing dense): someone can float through it (BM space walking); paths for bots
        /// still go round it, the pathfinder sees it as solid.</summary>
        public bool OpenSpaceCell(int x, int y)
        {
            if (!Map.InBounds(x, y)) return false;
            int i = Map.Index(x, y);
            if (Map.File.turfKind[i] != StationFile.TurfSpace) return false;
            foreach (int k in Map.ObjectsAt(x, y)) if (!Map.Removed[k] && Map.File.objects[k].dense) return false;
            return true;
        }

        bool OpenSpace(Vector2 p)
        {
            return OpenSpaceCell(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
        }

        public StationSector SectorAt(Vector2 p)
        {
            StationSector[] all = Map.File.sectors;
            if (all == null) return null;
            StationSector station = null;
            foreach (StationSector s in all)
            {
                if (s.kind == "station") { station = s; continue; }
                // a ruin's sector reaches a little way into the space around it
                if (p.x >= s.x - 12 && p.x < s.x + s.w + 12 && p.y >= s.y - 12 && p.y < s.y + s.h + 12) return s;
            }
            if (station != null && p.x < station.x + station.w) return station;
            return null;   // open deep space between the ruins
        }

        public string SectorName(Vector2 p)
        {
            StationSector s = SectorAt(p);
            return s != null ? s.name : "Глубокий космос";
        }

        void NoteSector(CrewMember c)
        {
            if (!c.IsPlayer) return;
            StationSector s = SectorAt(c.Position);
            if (s == lastSector) return;
            lastSector = s;
            Notice(s != null ? "Сектор: " + s.name + " — " + s.desc : "Глубокий космос: вокруг только звёзды.");
        }

        /// <summary>BM space transitions: off the edge of space you come back in on the other side.</summary>
        void WrapSpace(CrewMember c, ref Vector2 pos)
        {
            int w = Map.Width, h = Map.Height;
            Vector2 to = pos;
            if (pos.x < TransitionEdge) to.x = w - TransitionEdge - 1f;
            else if (pos.x > w - TransitionEdge) to.x = TransitionEdge + 1f;
            if (pos.y < TransitionEdge) to.y = h - TransitionEdge - 1f;
            else if (pos.y > h - TransitionEdge) to.y = TransitionEdge + 1f;
            if (to == pos) return;
            if (!OpenSpace(to) && to.x != pos.x)
            {
                // the station's hull is right at the west edge: deep space loops on itself, you come out where it begins
                StationSector st = System.Array.Find(Map.File.sectors ?? new StationSector[0], s => s.kind == "station");
                if (st != null && st.w + 3 < w) to.x = st.w + 3f;
            }
            if (!OpenSpace(to)) return;
            pos = to;
            if (c.IsPlayer) Notice("Вас уносит за край сектора — и вы выплываете с другой стороны.");
        }
    }
}
