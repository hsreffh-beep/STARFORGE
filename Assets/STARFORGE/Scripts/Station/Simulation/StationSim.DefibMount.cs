using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The defibrillator mount of BM (game/machinery/defibrillator_mount.dm). The mapped "loaded" mount holds a
    /// defibrillator. An empty hand takes its paddles (only one pair, held by one person at a time); walk more than a
    /// tile away and they snap back. A defibrillator goes in with a click; the paddles in hand snap back on a click.
    /// The clamps lock and unlock with an ID with medical, heads or security access (anyone on red alert); a locked
    /// defibrillator cannot be taken out, an unlocked one comes out with an empty hand on grab or disarm intent.
    /// </summary>
    public partial class StationSim
    {
        class MountState { public ItemEntity Defib, Paddles; public CrewMember Holder; public bool Clamped; }
        readonly Dictionary<Machine, MountState> mounts = new Dictionary<Machine, MountState>();
        static readonly int[] MountAccess = { 5, 19, 1 };   // ACCESS_MEDICAL, ACCESS_HEADS, ACCESS_SECURITY (req_one_access)

        MountState Mount(Machine m)
        {
            MountState s;
            if (!mounts.TryGetValue(m, out s))
            {
                s = new MountState();
                if (m.Type != null && m.Type.EndsWith("/loaded"))
                {
                    ItemEntity d = SpawnItem("/obj/item/defibrillator/loaded", m.Center);
                    if (d != null) { RemoveFromCell(d); d.Container = m; s.Defib = d; }
                }
                mounts[m] = s;
            }
            return s;
        }

        public bool MountHasDefib(Machine m) { return Mount(m).Defib != null; }
        public bool MountClamped(Machine m) { return Mount(m).Clamped; }
        public static bool IsMountPaddles(ItemEntity e) { return e != null && e.Label == "электроды стойки"; }

        /// <summary>on_attack_hand: the paddles into the hand.</summary>
        public string MountTakePaddles(CrewMember c, Machine m)
        {
            MountState s = Mount(m);
            if (s.Defib == null) return "Отсутствует дефибриллятор!";
            if (s.Paddles != null) return s.Holder == c ? "Вы уже держите электроды." : "Кто-то уже держит электроды.";
            ItemEntity p = SpawnItem("/obj/item/shockpaddles", c.Position);
            if (p == null) return null;
            p.Label = "электроды стойки";
            Give(c, p);
            s.Paddles = p; s.Holder = c;
            return "Вы снимаете электроды со стойки.";
        }

        void SnapBack(MountState s)
        {
            if (s.Paddles != null && Items.Contains(s.Paddles)) Destroy(s.Paddles);
            s.Paddles = null; s.Holder = null;
        }

        /// <summary>attackby: a defibrillator in, its paddles back, an ID on the clamps.</summary>
        public string MountUse(CrewMember c, Machine m, ItemEntity e)
        {
            MountState s = Mount(m);
            if (e == s.Paddles) { SnapBack(s); Sfx("click", m.Center); return "Электроды возвращаются на место."; }
            if (e.Def.type.StartsWith("/obj/item/defibrillator"))
            {
                if (s.Defib != null) return "В стойке уже есть дефибриллятор!";
                Unhold(c, e);
                e.Container = m;
                s.Defib = e;
                Sfx("click", m.Center);
                return "Вы вжимаете " + ItemName(e) + " в стойку — щелчок.";
            }
            if (e.Def.kind == "id")
            {
                if (!AccessAllows(c.Access, new int[0], MountAccess) && Alert != AlertLevel.Red) return "В доступе отказано.";
                if (s.Defib == null) return "Нечего закреплять: дефибриллятора нет.";
                s.Clamped = !s.Clamped;
                Sfx("button", m.Center);
                return s.Clamped ? "Зажимы закреплены." : "Зажимы откреплены.";
            }
            return null;
        }

        /// <summary>AltClick: the defibrillator out, unless clamped.</summary>
        public string MountTakeDefib(CrewMember c, Machine m)
        {
            MountState s = Mount(m);
            if (s.Defib == null) return "В стойке нет дефибриллятора.";
            if (s.Clamped) return "Зажимы стойки туго затянуты!";
            if (c.Hands[c.ActiveHand] != null && c.Hands[1 - c.ActiveHand] != null) return "Нужна свободная рука!";
            SnapBack(s);
            ItemEntity d = s.Defib;
            s.Defib = null;
            d.Container = null;
            d.Pos = c.Position;
            Give(c, d);
            return "Вы вынимаете " + ItemName(d) + " из стойки.";
        }

        void TickDefibMounts()
        {
            foreach (KeyValuePair<Machine, MountState> kv in mounts)
            {
                MountState s = kv.Value;
                if (s.Paddles == null) continue;
                bool held = s.Holder != null && s.Paddles.Holder == s.Holder;
                if (!held || (s.Holder.Position - kv.Key.Center).magnitude > 1.9f) { SnapBack(s); Sfx("click", kv.Key.Center); }
            }
        }
    }
}
