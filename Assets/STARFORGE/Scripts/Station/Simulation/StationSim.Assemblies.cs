using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Assemblies after BM code/modules/assembly (tg wiki "General items"):
    ///  • every assembly starts secured; a screwdriver (in the other hand, Z) unsecures it so it can be attached;
    ///    two unsecured assemblies, one in each hand, Z: an assembly holder with both (holder.dm assemble);
    ///  • timer (timer.dm): Z starts or stops the countdown, time 5 s; at zero it beeps and pulses;
    ///  • proximity sensor (proximity.dm): Z arms it — a 10 s countdown, then it scans; anything moving within its
    ///    sensitivity (1 tile) pulses it, then it rests 3 s (next_activate); Z again stops it;
    ///  • igniter (igniter.dm): activate — sparks and hotspot_expose(700, 10) on its tile (lights plasma or fuel);
    ///  • remote signaler: a signal on its frequency and code pulses it (signaler.dm receive_signal);
    ///  • a pulse in a holder activates the other part (holder.dm process_activation): timer → igniter, prox → igniter,
    ///    signaler → igniter...
    /// </summary>
    public partial class StationSim
    {
        public static bool IsAssembly(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/assembly/") && !d.type.StartsWith("/obj/item/assembly/control") && !d.type.StartsWith("/obj/item/assembly/flash") && !d.type.StartsWith("/obj/item/assembly/signaler/anomaly"); }
        public static bool IsAssemblyHolder(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/assembly_holder"); }
        static bool IsTimer(ItemDef d) { return d.type.StartsWith("/obj/item/assembly/timer"); }
        static bool IsProx(ItemDef d) { return d.type.StartsWith("/obj/item/assembly/prox_sensor"); }
        static bool IsIgniter(ItemDef d) { return d.type.StartsWith("/obj/item/assembly/igniter"); }
        static bool IsSignaler(ItemDef d) { return d.type.StartsWith("/obj/item/assembly/signaler") && !d.type.Contains("/anomaly"); }

        const float TimerTime = 5f, ProxArm = 10f, ProxRest = 3f;
        readonly List<ItemEntity> runningAssemblies = new List<ItemEntity>();

        static string AsmName(ItemEntity e)
        {
            string t = e.Def.type;
            return IsTimer(e.Def) ? "таймер" : IsProx(e.Def) ? "датчик движения" : IsIgniter(e.Def) ? "воспламенитель" : IsSignaler(e.Def) ? "сигналер" : e.Def.name;
        }

        /// <summary>Z on an assembly or a holder (null: not one).</summary>
        string AssemblyInHand(CrewMember c, ItemEntity e)
        {
            if (IsAssemblyHolder(e.Def))
            {
                // the holder's trigger: the timer or the sensor in it starts (signalers wait for their code)
                foreach (ItemEntity part in e.Contents) if (IsTimer(part.Def) || IsProx(part.Def)) return ActivateAssembly(c, part);
                return "В сборке нечего запускать вручную: она ждёт сигнала.";
            }
            if (!IsAssembly(e.Def) || IsMousetrap(e.Def)) return null;
            ItemEntity other = c.Hands[0] == e ? c.Hands[1] : c.Hands[0];
            if (other != null && other.Def.tool == "screwdriver")
            {
                e.AsmUnsecured = !e.AsmUnsecured;   // screwdriver_act → toggle_secure
                if (e.AsmUnsecured) { e.AsmTime = -1f; e.AsmScanning = false; runningAssemblies.Remove(e); }
                Sfx("screwdriver", c.Position);
                return AsmName(e) + (e.AsmUnsecured ? ": раскреплён — можно соединить с другой деталью." : ": закреплён и готов к работе.");
            }
            if (other != null && IsAssembly(other.Def) && !IsMousetrap(other.Def) && e.AsmUnsecured && other.AsmUnsecured) return Assemble(c, e, other);
            if (e.AsmUnsecured) return AsmName(e) + " раскреплён: закрепите отвёрткой, чтобы он работал.";
            if (IsSignaler(e.Def)) return null;   // the signaler keeps its own send in hand
            return ActivateAssembly(c, e);
        }

        /// <summary>holder.dm assemble: both parts into a holder, which comes into the hand.</summary>
        string Assemble(CrewMember c, ItemEntity a, ItemEntity b)
        {
            ItemDef hd = Content.Item("/obj/item/assembly_holder");
            if (hd == null) return null;
            Unhold(c, a); Unhold(c, b);
            ItemEntity h = SpawnItem(hd, c.Position, false);
            RemoveFromCell(h);
            foreach (ItemEntity part in new[] { a, b })
            {
                RemoveFromCell(part);
                part.InItem = h; part.Holder = null; part.AsmUnsecured = false;
                h.Contents.Add(part);
            }
            Give(c, h);
            h.Label = AsmName(a) + "-" + AsmName(b) + " (сборка)";
            Sfx("screwdriver", c.Position);
            return "Вы соединяете " + AsmName(a) + " и " + AsmName(b) + ".";
        }

        /// <summary>activate(): what the part does when used or pulsed.</summary>
        public string ActivateAssembly(CrewMember c, ItemEntity e)
        {
            if (e.AsmUnsecured) return AsmName(e) + " не закреплён.";
            if (IsTimer(e.Def))
            {
                if (e.AsmTime >= 0f) { e.AsmTime = -1f; runningAssemblies.Remove(e); return "Таймер остановлен."; }
                e.AsmTime = TimerTime;
                if (!runningAssemblies.Contains(e)) runningAssemblies.Add(e);
                Sfx("button", ItemWorldPos(e));
                return "Таймер запущен: " + TimerTime + " с.";
            }
            if (IsProx(e.Def))
            {
                if (e.AsmScanning || e.AsmTime >= 0f) { e.AsmScanning = false; e.AsmTime = -1f; runningAssemblies.Remove(e); return "Датчик движения выключен."; }
                e.AsmTime = ProxArm;
                if (!runningAssemblies.Contains(e)) runningAssemblies.Add(e);
                Sfx("button", ItemWorldPos(e));
                return "Датчик движения взведётся через " + ProxArm + " с.";
            }
            if (IsIgniter(e.Def)) { Ignite(e); IgniteGibtonite(e); return "Воспламенитель щёлкает искрой."; }
            return null;
        }

        /// <summary>igniter activate: sparks, hotspot_expose(700, 10) on its tile.</summary>
        void Ignite(ItemEntity e)
        {
            Vector2 at = ItemWorldPos(e);
            Int2 cell = Cell(at);
            Effect("spark", at, at, new Color(1f, 0.8f, 0.3f), 0.3f);
            Sfx("sparks" + (1 + rng.Next(3)), at);
            if (Map.InBounds(cell.x, cell.y)) Atmos.HotspotExpose(Map.Index(cell.x, cell.y), 700f, 10f);
        }

        /// <summary>pulse(): in a holder the other part activates; on its own it only beeps.</summary>
        void PulseAssembly(ItemEntity e)
        {
            Vector2 at = ItemWorldPos(e);
            Sfx("beep", at);
            ItemEntity h = e.InItem;
            if (h != null && IsTransferValve(h.Def)) { ToggleTransferValve(h); return; }   // an assembly on a tank transfer valve opens it
            if (h == null || !IsAssemblyHolder(h.Def)) return;
            if (h.InItem != null && IsTransferValve(h.InItem.Def)) ToggleTransferValve(h.InItem);
            if (h.InItem != null && IsBuildableCasing(h.InItem.Def) && h.InItem.Mode == CasingReady && e != null && !IsIgniter(e.Def)) { DetonateCasing(h.InItem); return; }   // nadeassembly → master.prime()   // a holder on the valve: its pulse reaches the valve too
            foreach (ItemEntity part in h.Contents.ToArray()) if (part != e) ActivateAssembly(null, part);
        }

        /// <summary>signaler.dm receive_signal: every signaler on the frequency and code pulses.</summary>
        int PulseSignalers(int freq, int code)
        {
            int n = 0;
            foreach (ItemEntity e in Items.ToArray())
                if (IsSignaler(e.Def) && !e.AsmUnsecured && e.SigFreq == freq && e.SigCode == code && e.InItem != null && (IsAssemblyHolder(e.InItem.Def) || IsTransferValve(e.InItem.Def))) { PulseAssembly(e); n++; }
            return n;
        }

        void TickAssemblies(float dt)
        {
            for (int i = runningAssemblies.Count - 1; i >= 0; i--)
            {
                ItemEntity e = runningAssemblies[i];
                if (!Items.Contains(e) || e.AsmUnsecured) { runningAssemblies.RemoveAt(i); continue; }
                if (e.AsmTime >= 0f)
                {
                    e.AsmTime -= dt;
                    if (e.AsmTime > 0f) continue;
                    e.AsmTime = -1f;
                    if (IsTimer(e.Def)) { runningAssemblies.RemoveAt(i); PulseAssembly(e); continue; }   // timer_end
                    if (IsProx(e.Def)) { e.AsmScanning = true; Sfx("beep", ItemWorldPos(e)); }       // armed: scanning
                }
                if (IsProx(e.Def) && e.AsmScanning)
                {
                    if (e.AsmRest > 0f) { e.AsmRest -= dt; continue; }
                    Vector2 at = ItemWorldPos(e);
                    bool moved = false;
                    foreach (CrewMember c in Crew) if (!c.Dead && c.Velocity.sqrMagnitude > 0.01f && (c.Position - at).magnitude <= 1.5f) { moved = true; break; }
                    if (!moved) foreach (Creature cr in Creatures) if (!cr.Dead && cr.Velocity.sqrMagnitude > 0.01f && (cr.Position - at).magnitude <= 1.5f) { moved = true; break; }
                    if (moved) { e.AsmRest = ProxRest; PulseAssembly(e); }   // sense: pulse, next_activate + 3 s
                }
            }
        }
    }
}
