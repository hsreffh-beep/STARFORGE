using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Shield wall generators of BM (game/machinery/shieldgen.dm, /obj/machinery/shieldwallgen). A generator starts loose:
    /// wrench it down on a cable knot, swipe an ID with its access (teleporter; the xenobiology ones xenobiology) to
    /// unlock its controls, and switch it on. Each machine tick (2 s) it draws rand(50, 200) W from the net's surplus into
    /// its store (at most 500) and spends 50; out of power it shuts down. Switched on, it looks up to 8 tiles in each
    /// direction for another active generator and fills the tiles between with shield walls (dense: nothing walks
    /// through, a shot gets through one time in ten); each wall drains 10 a tick, half from each generator; whoever
    /// stands where a wall appears is torn apart (gib). A wall goes when either generator stops.
    /// </summary>
    public partial class StationSim
    {
        public const int ShieldRange = 8;
        public const float ShieldMaxPower = 500f;
        class ShieldGenState { public bool Anchored, Unlocked, Active, Pending; public float Power; public float Timer; }
        class ShieldWallSeg { public Machine A, B; public readonly List<int> Objects = new List<int>(); }
        readonly Dictionary<Machine, ShieldGenState> shieldGens = new Dictionary<Machine, ShieldGenState>();
        readonly List<ShieldWallSeg> shieldWalls = new List<ShieldWallSeg>();
        System.Random shieldRng;

        ShieldGenState ShieldGen(Machine m) { ShieldGenState s; if (!shieldGens.TryGetValue(m, out s)) shieldGens[m] = s = new ShieldGenState(); return s; }
        public bool ShieldGenActive(Machine m) { return ShieldGen(m).Active; }
        public float ShieldGenPower(Machine m) { return ShieldGen(m).Power; }
        public bool ShieldGenAnchored(Machine m) { return ShieldGen(m).Anchored; }
        public int ShieldWallTiles { get { int n = 0; foreach (ShieldWallSeg s in shieldWalls) n += s.Objects.Count; return n; } }

        int[] ShieldGenAccess(Machine m) { return m.Type != null && m.Type.Contains("xenobiology") ? new[] { 55 } : new[] { 17 }; }

        /// <summary>attackby: a wrench (fasten/unfasten), an ID (lock/unlock).</summary>
        public string ShieldGenUse(CrewMember c, Machine m, ItemEntity e)
        {
            ShieldGenState s = ShieldGen(m);
            if (e.Def.tool == "wrench")
            {
                if (s.Active) return "Сначала выключите генератор!";
                s.Anchored = !s.Anchored;
                Sfx("ratchet", m.Center);
                return s.Anchored ? "Вы прикручиваете генератор к полу." : "Вы откручиваете генератор.";
            }
            if (e.Def.kind == "id")
            {
                int[] acc = m.Info != null && m.Info.access.Length > 0 ? m.Info.access : ShieldGenAccess(m);
                if (!AccessAllows(c.Access, acc, m.Info != null ? m.Info.oneAccess : new int[0])) return "Доступ запрещён.";
                s.Unlocked = !s.Unlocked;
                return s.Unlocked ? "Вы разблокируете управление." : "Вы блокируете управление.";
            }
            return null;
        }

        /// <summary>interact: on/off.</summary>
        public string ShieldGenToggle(CrewMember c, Machine m)
        {
            ShieldGenState s = ShieldGen(m);
            if (!s.Anchored) return m.Name + " нужно прикрутить к полу!";
            if (!s.Unlocked && !(c != null && c.IsSilicon)) return "Управление заблокировано!";
            if (s.Power <= 0f) return m.Name + " нужно запитать от кабеля!";
            if (s.Active) { s.Active = false; ClearShieldWalls(m); Sfx("shield_down", m.Center); return "Вы выключаете " + m.Name + "."; }
            s.Active = true; s.Pending = true;
            Sfx("shield_up", m.Center);
            return "Вы включаете " + m.Name + ".";
        }

        void TickShieldGens(float dt)
        {
            List<Machine> gens = machinesByClass("shieldwallgen");
            if (gens.Count == 0) return;
            if (shieldRng == null) shieldRng = new System.Random(7717);
            foreach (Machine m in gens)
            {
                ShieldGenState s = ShieldGen(m);
                s.Timer -= dt;
                if (s.Timer > 0f) continue;
                s.Timer += 2f;
                // power(): from the surplus of the net under it
                if (s.Anchored)
                {
                    PowerNet net = NetOf(NodeNet(m.Cell));
                    float surplusW = net != null ? net.Surplus * 1000f : 0f;
                    s.Power += Mathf.Min(50 + shieldRng.Next(151), surplusW);
                }
                // walls drain 10 a tick each, half from each generator
                float drain = 50f;
                foreach (ShieldWallSeg w in shieldWalls) if (w.A == m || w.B == m) drain += w.Objects.Count * 5f;
                s.Power = Mathf.Clamp(s.Power - drain, 0f, ShieldMaxPower);
                if (!s.Active) continue;
                if (s.Power <= 0f)
                {
                    s.Active = false;
                    ClearShieldWalls(m);
                    Notice(m.Name + " отключается без питания!");
                    continue;
                }
                if (s.Pending)
                {
                    int made = 0;
                    foreach (int d in new[] { 1, 2, 4, 8 }) if (SetupShieldField(m, d)) made++;
                    if (made > 0) s.Pending = false;
                }
            }
        }

        bool SetupShieldField(Machine m, int dir)
        {
            Int2 v = DirVec(dir);
            Machine other = null;
            int steps = 0;
            for (int i = 1; i <= ShieldRange; i++)
            {
                Int2 c = new Int2(m.X + v.x * i, m.Y + v.y * i);
                Machine at = MachineAt(c);
                if (at != null && at.Cls == "shieldwallgen") { other = at; break; }
                steps++;
            }
            if (other == null || steps == 0 || !ShieldGen(other).Active) return false;
            if (shieldWalls.Exists(w => (w.A == m && w.B == other) || (w.A == other && w.B == m))) return true;
            StructureTemplate t = TemplateFor("/obj/machinery/shieldwall");
            if (t == null) return false;
            ShieldWallSeg seg = new ShieldWallSeg { A = m, B = other };
            for (int i = 1; i <= steps; i++)
            {
                Int2 c = new Int2(m.X + v.x * i, m.Y + v.y * i);
                foreach (CrewMember p in Crew)
                    if (p.Cell == c && !p.Dead) { p.Brute += 300f; p.Dead = true; p.DeathTime = Elapsed; Notice("Щит возникает прямо там, где стоит " + p.FirstName + "!", p); }
                StationObject n = new StationObject { type = t.type, kind = t.kind, name = t.name, s = t.s, layer = t.layer, dense = true, dir = dir, x = c.x, y = c.y };
                int idx = Map.AddObject(n);
                if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
                seg.Objects.Add(idx);
                Atmos.ActivateAround(Map.Index(c.x, c.y));
                if (ObjectsChanged != null) ObjectsChanged(c);
            }
            shieldWalls.Add(seg);
            return true;
        }

        void ClearShieldWalls(Machine m)
        {
            for (int i = shieldWalls.Count - 1; i >= 0; i--)
            {
                ShieldWallSeg w = shieldWalls[i];
                if (w.A != m && w.B != m) continue;
                foreach (int k in w.Objects)
                {
                    StationObject o = Map.File.objects[k];
                    if (!Map.Removed[k]) Map.RemoveObject(k);
                    Atmos.ActivateAround(Map.Index(o.x, o.y));
                    if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
                }
                shieldWalls.RemoveAt(i);
                Machine other = w.A == m ? w.B : w.A;
                if (ShieldGen(other).Active) ShieldGen(other).Pending = true;
            }
        }

        /// <summary>Admin and test helper: power straight into a generator's store.</summary>
        public void ChargeShieldGen(Machine m, float w) { ShieldGen(m).Power = Mathf.Min(ShieldMaxPower, ShieldGen(m).Power + w); }

        /// <summary>Admin and test helper: a machine set down on another free tile (its map object and lookup follow).</summary>
        public bool PutMachineAt(Machine m, Int2 to)
        {
            if (!Map.InBounds(to.x, to.y) || MachineAt(to) != null) return false;
            Int2 from = m.Cell;
            if (m.ObjIndex >= 0) Map.MoveObject(m.ObjIndex, to.x, to.y);
            int key = from.x + from.y * Map.Width;
            if (machineAt.ContainsKey(key) && machineAt[key] == m) machineAt.Remove(key);
            m.X = to.x; m.Y = to.y;
            machineAt[to.x + to.y * Map.Width] = m;
            if (ObjectsChanged != null) { ObjectsChanged(from); ObjectsChanged(to); }
            return true;
        }

        /// <summary>A loose generator can be dragged into place (BM anchored = FALSE).</summary>
        public bool ShieldGenLoose(Machine m) { return m.Cls == "shieldwallgen" && !ShieldGen(m).Anchored; }
    }
}
