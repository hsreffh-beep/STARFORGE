using System;

namespace Starforge
{
    /// <summary>Integer grid coordinate (Unity 5.6 has no Vector2Int).</summary>
    [Serializable]
    public struct Int2 : IEquatable<Int2>
    {
        public int x;
        public int y;

        public Int2(int x, int y) { this.x = x; this.y = y; }

        public static readonly Int2 Zero = new Int2(0, 0);

        public static Int2 operator +(Int2 a, Int2 b) { return new Int2(a.x + b.x, a.y + b.y); }
        public static Int2 operator -(Int2 a, Int2 b) { return new Int2(a.x - b.x, a.y - b.y); }
        public static bool operator ==(Int2 a, Int2 b) { return a.x == b.x && a.y == b.y; }
        public static bool operator !=(Int2 a, Int2 b) { return a.x != b.x || a.y != b.y; }

        public bool Equals(Int2 other) { return x == other.x && y == other.y; }
        public override bool Equals(object obj) { return obj is Int2 && Equals((Int2)obj); }
        public override int GetHashCode() { return (x * 73856093) ^ (y * 19349663); }
        public override string ToString() { return "(" + x + ", " + y + ")"; }
    }

    /// <summary>Rotation 0..3 = East, North, West, South (counter-clockwise, 90° steps).</summary>
    public static class Dirs
    {
        public static readonly Int2[] Vectors = { new Int2(1, 0), new Int2(0, 1), new Int2(-1, 0), new Int2(0, -1) };
        public static readonly string[] Letters = { "E", "N", "W", "S" };
        public static readonly string[] Names = { "восток", "север", "запад", "юг" };

        public static int Wrap(int rot) { return ((rot % 4) + 4) % 4; }
        public static Int2 Vec(int rot) { return Vectors[Wrap(rot)]; }
        public static int Opposite(int rot) { return Wrap(rot + 2); }

        /// <summary>Direction of a unit step, or -1 if the step is not one of the four axes.</summary>
        public static int FromStep(Int2 step)
        {
            for (int i = 0; i < 4; i++) if (Vectors[i] == step) return i;
            return -1;
        }
    }
}
