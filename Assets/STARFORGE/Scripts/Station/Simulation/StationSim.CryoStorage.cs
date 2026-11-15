using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Cryogenic storage of BM (game/machinery/cryopod.dm). Anyone alive can be put into a cryogenic freezer (the dead
    /// cannot; nor a conscious player other than yourself). TIME_TO_DESPAWN (30 s) after the pod closes, an occupant with
    /// no player behind it is moved into storage (cryoMob): the gear goes into a "cryogenic retrieval package" kept by the
    /// oversight console (dropped on the floor without one), except the person's own ID and PDA, which are destroyed; the
    /// console lists them among the frozen crew, and the announcement system says "%PERSON, %RANK, уходит в криосон."
    /// (the teleporter pods: "телепортируется на аванпост ЦК."). The console hands a package out to heads of staff or the
    /// warden (req_one_access HEADS, ARMORY), one every 120 s. A pod whose occupant dies opens.
    /// </summary>
    public partial class StationSim
    {
        public const float CryoDespawnTime = 30f, CryoConsoleCooldown = 120f;

        public class FrozenCrew { public string Name, Job; }
        public readonly List<FrozenCrew> FrozenCrewList = new List<FrozenCrew>();
        readonly Dictionary<Machine, float> cryoConsoleReady = new Dictionary<Machine, float>();

        static bool IsCryoTele(Machine m) { return m.Type.StartsWith("/obj/machinery/cryopod/tele"); }

        /// <summary>MouseDrop_T's refusals; null when t may go in.</summary>
        string CryoRefusal(CrewMember a, CrewMember t, Machine m)
        {
            if (t.Dead) return "Мёртвых нельзя поместить " + (IsCryoTele(m) ? "в телепорт." : "в криосон.");
            if (t != a && t.IsPlayer && t.CanAct) return "Нельзя поместить " + t.FirstName + " в " + m.Name + ": " + t.FirstName + " в сознании.";
            return null;
        }

        void OnCryoClosed(Machine m, CrewMember t)
        {
            m.Timer = CryoDespawnTime;   // COOLDOWN_START(despawn_world_time, TIME_TO_DESPAWN)
            if (t.IsPlayer) Notice("Вас окутывает холодный воздух. Чувства уходят внутрь.", t);
        }

        void TickCryopods(float dt)
        {
            foreach (Machine m in MachinesOf("cryopod"))
            {
                CrewMember t = m.Occupant;
                if (t == null) continue;
                if (t.Dead) { EjectOccupant(m, true); continue; }
                m.Timer -= dt;
                if (!t.IsPlayer && m.Timer <= 0f) CryoMob(t, m);
            }
        }

        Machine CryoConsoleFor(Machine pod)
        {
            Machine best = null; float bd = float.MaxValue;
            foreach (Machine c in MachinesOf("cryo_console"))
            {
                float d = (c.Center - pod.Center).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>cryoMob: the gear into a retrieval package, the person out of the round.</summary>
        public void CryoMob(CrewMember t, Machine pod)
        {
            bool tele = pod != null && IsCryoTele(pod);
            Machine console = pod != null ? CryoConsoleFor(pod) : null;
            string job = t.Job != null ? t.Job.name : "N/A";
            FrozenCrewList.Add(new FrozenCrew { Name = t.Name, Job = job });
            Announce(t.Name + ", " + job + (tele ? ", телепортируется на аванпост ЦК." : ", уходит в криосон."));
            if (pod != null) Notice(pod.Name + " гудит и шипит, " + (tele ? "отправляя " + t.Name + " на ЦК." : "перемещая " + t.Name + " в хранилище."), t);

            ItemEntity package = SpawnItem("/obj/item/storage/box", pod != null ? pod.Center : t.Position);
            if (package != null) package.Label = (tele ? "early leave" : "cryogenic") + " retrieval package: " + t.Name;
            foreach (ItemEntity e in new List<ItemEntity>(t.AllItems()))
            {
                if (e.InItem != null) continue;   // inside a bag: it travels in the bag
                Unhold(t, e);
                t.Backpack.Remove(e);
                bool own = (e.Def.kind == "id" || e.Def.type.StartsWith("/obj/item/modular_computer/pda") || e.Def.type.StartsWith("/obj/item/pda")) && (e.Label == null || e.Label == t.Name || e.Label.Contains(t.Name));
                if (own) { Destroy(e); continue; }
                if (package != null) { RemoveFromCell(e); package.Contents.Add(e); e.InItem = package; e.Holder = null; e.Container = null; }
            }
            if (package != null)
            {
                if (package.Contents.Count == 0) Destroy(package);
                else if (console != null) StoreIn(console, package);
            }

            if (pod != null) { pod.Occupant = null; }
            t.InMachine = null;
            StopPull(t);
            foreach (StationTask k in Tasks) if (k.Assignee == t) k.Assignee = null;
            t.Cryo = true;
            t.InTransit = true;
            t.Riding = -1;
            t.Velocity = Vector2.zero;
            t.Travelling = false;
            t.Bubble = null;
        }

        /// <summary>ui_act "item": heads of staff or the warden take a package, one each 120 s.</summary>
        public string CryoRetrieve(CrewMember c, Machine console, ItemEntity package)
        {
            if (!console.Contents.Contains(package)) return package.Def.name + " уже не в хранилище.";
            int[] one = console.Info.oneAccess;
            if (console.Info.access.Length == 0 && (one == null || one.Length == 0)) one = new[] { 19, 3 };   // ACCESS_HEADS, ACCESS_ARMORY
            if (!AccessAllows(c.Access, console.Info.access, one))
            { Sfx("buzz-two", console.Center); return "Доступ запрещён."; }
            float ready;
            if (cryoConsoleReady.TryGetValue(console, out ready) && Elapsed < ready)
            { Sfx("buzz-two", console.Center); return "ОЖИДАЙТЕ " + Mathf.CeilToInt(ready - Elapsed) + " СЕКУНД."; }
            cryoConsoleReady[console] = Elapsed + CryoConsoleCooldown;
            console.Contents.Remove(package);
            package.Container = null;
            package.Pos = c.Position;
            Give(c, package);
            if (ContainerChanged != null) ContainerChanged(console);
            return "Консоль радостно пищит и выдаёт " + ItemName(package) + ".";
        }
    }
}
