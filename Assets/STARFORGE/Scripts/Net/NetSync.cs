using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Starforge
{
    /// <summary>Message kinds of the STARFORGE network protocol.</summary>
    public static class NetMsg
    {
        public const int Version = 1;
        // client → host
        public const byte Hello = 1, Input = 2, Gui = 3, Chat = 4, Bye = 9;
        // host → client
        public const byte Welcome = 10, Snap = 11, ChatOut = 12, Sound = 13, Effect = 14, Toast = 15, Ui = 16, Map = 17, Air = 18, Refuse = 19;
    }

    /// <summary>
    /// Field-by-field copying of plain game objects (crew members, the station's own counters, the open window) by
    /// reflection: numbers, flags, strings, vectors, enums, arrays of them and references to crew, machines and items
    /// (sent as ids). Each side builds the same table from the same compiled types, so a field travels as its index.
    /// </summary>
    public class FieldTable
    {
        public enum K : byte { Bool, Int, Float, Str, Vec2, Int2, Enum, Crew, Mach, Item, FloatArr, BoolArr, IntArr, Color }

        public class F { public FieldInfo Info; public K Kind; }

        public readonly List<F> Fields = new List<F>();

        public FieldTable(Type t, BindingFlags flags, ICollection<string> exclude, Predicate<FieldInfo> extra)
        {
            List<FieldInfo> all = new List<FieldInfo>(t.GetFields(flags));
            all.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (FieldInfo fi in all)
            {
                if (exclude != null && exclude.Contains(fi.Name)) continue;
                if (extra != null && !extra(fi)) continue;
                Type ft = fi.FieldType;
                K k;
                if (ft == typeof(bool)) k = K.Bool;
                else if (ft == typeof(int)) k = K.Int;
                else if (ft == typeof(float)) k = K.Float;
                else if (ft == typeof(string)) k = K.Str;
                else if (ft == typeof(Vector2)) k = K.Vec2;
                else if (ft == typeof(Int2)) k = K.Int2;
                else if (ft == typeof(Color)) k = K.Color;
                else if (ft.IsEnum) k = K.Enum;
                else if (ft == typeof(CrewMember)) k = K.Crew;
                else if (ft == typeof(Machine)) k = K.Mach;
                else if (ft == typeof(ItemEntity)) k = K.Item;
                else if (ft == typeof(float[])) k = K.FloatArr;
                else if (ft == typeof(bool[])) k = K.BoolArr;
                else if (ft == typeof(int[])) k = K.IntArr;
                else continue;
                if (fi.IsInitOnly && k != K.FloatArr && k != K.BoolArr && k != K.IntArr) continue;
                if (fi.IsLiteral) continue;
                Fields.Add(new F { Info = fi, Kind = k });
            }
        }

        /// <summary>The field's value as something comparable: references become ids, arrays copies.</summary>
        public static object Get(F f, object o)
        {
            object v = f.Info.GetValue(o);
            switch (f.Kind)
            {
                case K.Crew: return v != null ? ((CrewMember)v).Id : 0;
                case K.Mach: return v != null ? ((Machine)v).Id : 0;
                case K.Item: return v != null ? ((ItemEntity)v).Id : 0;
                case K.Enum: return Convert.ToInt32(v);
                case K.FloatArr: return v != null ? ((float[])v).Clone() : null;
                case K.BoolArr: return v != null ? ((bool[])v).Clone() : null;
                case K.IntArr: return v != null ? ((int[])v).Clone() : null;
                default: return v;
            }
        }

        public static bool Same(F f, object a, object b)
        {
            if (a == null || b == null) return a == b;
            switch (f.Kind)
            {
                case K.FloatArr: { float[] x = (float[])a, y = (float[])b; if (x.Length != y.Length) return false; for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false; return true; }
                case K.BoolArr: { bool[] x = (bool[])a, y = (bool[])b; if (x.Length != y.Length) return false; for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false; return true; }
                case K.IntArr: { int[] x = (int[])a, y = (int[])b; if (x.Length != y.Length) return false; for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false; return true; }
                default: return a.Equals(b);
            }
        }

        public static void Write(BinaryWriter w, F f, object v)
        {
            switch (f.Kind)
            {
                case K.Bool: w.Write((bool)v); break;
                case K.Int: case K.Enum: case K.Crew: case K.Mach: case K.Item: w.Write((int)v); break;
                case K.Float: w.Write((float)v); break;
                case K.Str: w.Write(v != null); if (v != null) w.Write((string)v); break;
                case K.Vec2: { Vector2 p = (Vector2)v; w.Write(p.x); w.Write(p.y); break; }
                case K.Int2: { Int2 p = (Int2)v; w.Write(p.x); w.Write(p.y); break; }
                case K.Color: { Color c = (Color)v; w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); break; }
                case K.FloatArr: { float[] a = (float[])v; w.Write(a != null ? a.Length : -1); if (a != null) foreach (float x in a) w.Write(x); break; }
                case K.BoolArr: { bool[] a = (bool[])v; w.Write(a != null ? a.Length : -1); if (a != null) foreach (bool x in a) w.Write(x); break; }
                case K.IntArr: { int[] a = (int[])v; w.Write(a != null ? a.Length : -1); if (a != null) foreach (int x in a) w.Write(x); break; }
            }
        }

        public static object Read(BinaryReader r, F f)
        {
            switch (f.Kind)
            {
                case K.Bool: return r.ReadBoolean();
                case K.Int: case K.Enum: case K.Crew: case K.Mach: case K.Item: return r.ReadInt32();
                case K.Float: return r.ReadSingle();
                case K.Str: return r.ReadBoolean() ? r.ReadString() : null;
                case K.Vec2: return new Vector2(r.ReadSingle(), r.ReadSingle());
                case K.Int2: return new Int2(r.ReadInt32(), r.ReadInt32());
                case K.Color: return new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                case K.FloatArr: { int n = r.ReadInt32(); if (n < 0) return null; float[] a = new float[n]; for (int i = 0; i < n; i++) a[i] = r.ReadSingle(); return a; }
                case K.BoolArr: { int n = r.ReadInt32(); if (n < 0) return null; bool[] a = new bool[n]; for (int i = 0; i < n; i++) a[i] = r.ReadBoolean(); return a; }
                case K.IntArr: { int n = r.ReadInt32(); if (n < 0) return null; int[] a = new int[n]; for (int i = 0; i < n; i++) a[i] = r.ReadInt32(); return a; }
            }
            return null;
        }

        /// <summary>Sets a received value (ids resolved through the mirror; read-only arrays filled in place).</summary>
        public static void Set(F f, object o, object v, StationSim sim)
        {
            switch (f.Kind)
            {
                case K.Crew: { int id = (int)v; f.Info.SetValue(o, id != 0 ? sim.Crew.Find(c => c.Id == id) : null); return; }
                case K.Mach: { int id = (int)v; f.Info.SetValue(o, id != 0 ? sim.MirrorMachine(id) : null); return; }
                case K.Item: { int id = (int)v; f.Info.SetValue(o, id != 0 ? sim.MirrorItemById(id) : null); return; }
                case K.Enum: f.Info.SetValue(o, Enum.ToObject(f.Info.FieldType, (int)v)); return;
                case K.FloatArr: case K.BoolArr: case K.IntArr:
                    {
                        Array src = (Array)v;
                        Array dst = (Array)f.Info.GetValue(o);
                        if (f.Info.IsInitOnly) { if (src != null && dst != null) Array.Copy(src, dst, Math.Min(src.Length, dst.Length)); }
                        else f.Info.SetValue(o, src);
                        return;
                    }
                default: f.Info.SetValue(o, v); return;
            }
        }

        /// <summary>Writes the fields that changed since <paramref name="last"/> (all when it is null) and remembers them.</summary>
        public void WriteDelta(BinaryWriter w, object o, ref object[] last)
        {
            if (last == null) last = new object[Fields.Count];
            List<int> changed = new List<int>();
            object[] now = new object[Fields.Count];
            for (int i = 0; i < Fields.Count; i++)
            {
                now[i] = Get(Fields[i], o);
                if (last[i] == null && now[i] == null) continue;
                if (last[i] == null || !Same(Fields[i], last[i], now[i])) changed.Add(i);
            }
            w.Write((short)changed.Count);
            foreach (int i in changed)
            {
                w.Write((short)i);
                Write(w, Fields[i], now[i]);
                last[i] = now[i];
            }
        }

        /// <summary>Reads a delta written by <see cref="WriteDelta"/> into the cache of values for this object.</summary>
        public void ReadDelta(BinaryReader r, object[] values)
        {
            int n = r.ReadInt16();
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadInt16();
                values[i] = Read(r, Fields[i]) ?? NullMark;
            }
        }

        /// <summary>A value received as null (a string or array that was cleared), unlike one never received.</summary>
        public static readonly object NullMark = new object();

        public void Apply(object o, object[] values, StationSim sim)
        {
            for (int i = 0; i < Fields.Count; i++)
            {
                object v = values[i];
                if (v == null) continue;
                if (v == NullMark) { if (!Fields[i].Info.IsInitOnly) Fields[i].Info.SetValue(o, null); continue; }
                Set(Fields[i], o, v, sim);
            }
        }
    }

    /// <summary>Small helpers for building and reading messages.</summary>
    public static class NetIO
    {
        public static BinaryWriter Begin(byte kind, out MemoryStream ms)
        {
            ms = new MemoryStream();
            BinaryWriter w = new BinaryWriter(ms);
            w.Write(kind);
            return w;
        }

        public static byte[] End(BinaryWriter w, MemoryStream ms) { w.Flush(); return ms.ToArray(); }

        public static void WriteVec(BinaryWriter w, Vector2 v) { w.Write(v.x); w.Write(v.y); }
        public static Vector2 ReadVec(BinaryReader r) { return new Vector2(r.ReadSingle(), r.ReadSingle()); }
        public static void WriteStr(BinaryWriter w, string s) { w.Write(s != null); if (s != null) w.Write(s); }
        public static string ReadStr(BinaryReader r) { return r.ReadBoolean() ? r.ReadString() : null; }
        public static void WriteColor(BinaryWriter w, Color c) { w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a); }
        public static Color ReadColor(BinaryReader r) { return new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
    }
}
