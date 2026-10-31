using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM ridden vehicle type (Tools/import_vehicles.py).</summary>
    [Serializable]
    public class VehicleDef
    {
        public string type, name, desc, key, sprite;
        public float delay, armDelay, sprintDelay, charge, regen;
        public int legs, arms;
    }

    [Serializable] class VehicleFile { public VehicleDef[] vehicles = new VehicleDef[0]; }

    public static class Vehicles
    {
        static VehicleFile data;
        static VehicleFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/vehicles");
                data = t != null ? JsonUtility.FromJson<VehicleFile>(t.text) : new VehicleFile();
                return data;
            }
        }
        public static VehicleDef[] All { get { return Data.vehicles; } }

        /// <summary>The type's own entry, or its nearest parent's.</summary>
        public static VehicleDef Def(string type)
        {
            VehicleDef best = null;
            foreach (VehicleDef v in Data.vehicles) if (Kitchen.IsA(type, v.type) && (best == null || v.type.Length > best.type.Length)) best = v;
            return best;
        }
    }

    public class Vehicle
    {
        public VehicleDef Def;
        public Vector2 Pos;
        public int Dir;            // 0 south, 1 north, 2 east, 3 west (BYOND .dmi order)
        public CrewMember Rider;
        public float Charge;       // secway sprint charge
    }

    /// <summary>
    /// Ridden vehicles after BM: buckle onto one (enough legs or arms for it), drive it a tile every vehicle_move_delay
    /// deciseconds — a human runs at RUN_DELAY 2.5, a secway rolls at 2, an ATV at 0.8 — but only with its exact key in
    /// a hand (keycheck); a wheelchair is pushed with the arms, run_delay × 4 / arms, and needs no legs. An incapacitated
    /// rider falls off (handle_ride → Unbuckle).
    /// </summary>
    public partial class StationSim
    {
        public const float RunDelay = 2.5f;     // config movespeed.txt RUN_DELAY: a running human, PlayerSpeed tiles a second
        public readonly List<Vehicle> VehicleList = new List<Vehicle>();

        static int DirIndex(int byondDir) { switch (byondDir) { case 1: return 1; case 4: return 2; case 8: return 3; default: return 0; } }

        void InitVehicles()
        {
            VehicleList.Clear();
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (o.type == null || !o.type.StartsWith("/obj/vehicle/ridden")) continue;
                VehicleDef d = Vehicles.Def(o.type);
                if (d == null) continue;
                VehicleList.Add(new Vehicle { Def = d, Pos = new Vector2(o.x + 0.5f, o.y + 0.5f), Dir = DirIndex(o.dir), Charge = d.charge });
                Map.RemoveObject(k);   // drawn and moved as a vehicle from now on
            }
        }

        public Vehicle VehicleAt(Vector2 w, float r)
        {
            Vehicle best = null;
            float bd = r;
            foreach (Vehicle v in VehicleList)
            {
                float d = (v.Pos - w).magnitude;
                if (d < bd) { bd = d; best = v; }
            }
            return best;
        }

        static int ArmsOf(CrewMember c) { return (c.LimbMissing[2] ? 0 : 1) + (c.LimbMissing[3] ? 0 : 1); }
        static int LegsOf(CrewMember c) { return 2 - LegsMissing(c); }

        /// <summary>BM ridden/buckle: legs_required and arms_required.</summary>
        public string Mount(CrewMember c, Vehicle v)
        {
            if (v.Rider != null) return v.Def.name + ": уже занято.";
            if (!c.CanAct || c.Cuffed) return "Вы не можете сесть.";
            if (LegsOf(c) < v.Def.legs) return "Без ног на " + v.Def.name + " не уехать.";
            if (ArmsOf(c) < v.Def.arms) return "Без рук " + v.Def.name + " не сдвинуть.";
            if (c.BuckledTo >= 0) Unbuckle(c, null);
            v.Rider = c;
            c.Vehicle = v;
            c.Position = v.Pos;
            c.Velocity = Vector2.zero;
            Sfx("button", v.Pos);
            return "Вы садитесь: " + v.Def.name + (string.IsNullOrEmpty(v.Def.key) ? "." : ". Чтобы ехать, держите ключ в руке.");
        }

        public string Dismount(CrewMember c)
        {
            Vehicle v = c.Vehicle;
            if (v == null) return null;
            v.Rider = null;
            c.Vehicle = null;
            return "Вы слезаете: " + v.Def.name + ".";
        }

        /// <summary>BM keycheck: the exact key type in one of the hands (key_type_exact).</summary>
        public static bool HasVehicleKey(CrewMember c, Vehicle v)
        {
            if (string.IsNullOrEmpty(v.Def.key)) return true;
            foreach (ItemEntity h in c.Hands) if (h != null && h.Def.type == v.Def.key) return true;
            return false;
        }

        /// <summary>Deciseconds a tile: the vehicle's delay, a wheelchair's run_delay × 4 / arms; never under a tick (0.5).</summary>
        public static float VehicleDelay(CrewMember c, Vehicle v)
        {
            if (v.Def.armDelay > 0f)
            {
                int arms = Mathf.Min(ArmsOf(c), 2);
                return arms == 0 ? float.MaxValue : v.Def.armDelay / arms;
            }
            return Mathf.Max(0.5f, v.Def.delay);
        }

        /// <summary>Tiles a second on the vehicle: a runner's speed scaled by RUN_DELAY over the vehicle's delay.</summary>
        public static float VehicleSpeed(CrewMember c, Vehicle v)
        {
            float d = VehicleDelay(c, v);
            return d >= float.MaxValue ? 0f : PlayerSpeed * RunDelay / d;
        }

        void TickVehicles(float dt)
        {
            foreach (Vehicle v in VehicleList)
            {
                if (v.Def.charge > 0f) v.Charge = Mathf.Min(v.Def.charge, v.Charge + v.Def.regen * dt * 10f);
                CrewMember r = v.Rider;
                if (r == null) continue;
                if (r.Dead || !r.CanAct || r.Cuffed || r.CarriedBy != null || r.Vehicle != v)
                {
                    // handle_ride: an incapacitated rider is unbuckled
                    if (r.Vehicle == v) r.Vehicle = null;
                    v.Rider = null;
                    if (!r.Dead) Notice(r.FirstName + " падает с " + v.Def.name + ".", r);
                    continue;
                }
                v.Pos = r.Position;
                v.Dir = r.Facing;
            }
        }
    }
}
