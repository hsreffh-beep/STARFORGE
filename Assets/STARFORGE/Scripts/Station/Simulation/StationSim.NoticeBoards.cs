using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Notice boards and desk bells of BM. The notice board (game/objects/structures/noticeboard.dm) takes the papers lying
    /// on its tile at round start and up to 5 notices in all: a paper or a photo is pinned with a click; the window lists
    /// them to read or take down. The desk bell (modular_bluemoon krashly other.dm) dings for everyone around (0.3 s
    /// between rings); each ring may snap its clapper (prob(times_rang / 20) %); a punch (harm intent) counts 50 rings
    /// and one in ten breaks it outright; a screwdriver fixes it.
    /// </summary>
    public partial class StationSim
    {
        public const int MaxNotices = 5;
        readonly HashSet<Machine> boardsLoaded = new HashSet<Machine>();
        class BellState { public float TimesRang, Last = -10f; public bool Broken; }
        readonly Dictionary<Machine, BellState> bells = new Dictionary<Machine, BellState>();
        System.Random bellRng;

        public void LoadNoticeBoard(Machine m)
        {
            if (!boardsLoaded.Add(m)) return;
            List<ItemEntity> here = ItemsAt(m.Cell);
            if (here == null) return;
            foreach (ItemEntity e in new List<ItemEntity>(here))
            {
                if (m.Contents.Count >= MaxNotices) break;
                if (IsPaper(e.Def)) StoreIn(m, e);
            }
        }

        /// <summary>attackby with a paper or a photo: pinned.</summary>
        public string PinNotice(CrewMember c, Machine m, ItemEntity e)
        {
            LoadNoticeBoard(m);
            if (!IsPaper(e.Def) && !IsPhoto(e.Def)) return null;
            if (m.Contents.Count >= MaxNotices) return "На " + m.Name + " не осталось места!";
            StoreIn(m, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы прикалываете " + ItemName(e) + " к доске.";
        }

        public string TakeNotice(CrewMember c, Machine m, ItemEntity e)
        {
            if (e == null || !m.Contents.Contains(e)) return null;
            if ((m.Center - c.Position).magnitude > 1.9f) return "Слишком далеко.";
            m.Contents.Remove(e);
            e.Container = null;
            e.Pos = c.Position;
            Give(c, e);
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы снимаете " + ItemName(e) + " с доски.";
        }

        BellState Bell(Machine m) { BellState s; if (!bells.TryGetValue(m, out s)) bells[m] = s = new BellState(); return s; }
        public bool BellBroken(Machine m) { return Bell(m).Broken; }

        /// <summary>attack_hand: ring (harm intent: a punch).</summary>
        public string RingBell(CrewMember c, Machine m, bool punch)
        {
            BellState s = Bell(m);
            if (Elapsed < s.Last + 0.3f) return null;
            if (bellRng == null) bellRng = new System.Random(2357);
            if (punch && !s.Broken)
            {
                s.TimesRang += 50f;
                if (bellRng.Next(10) == 0) s.TimesRang = float.MaxValue;   // this punch surely breaks it
                Notice(c.FirstName + " со всей силы бьёт кулаком по звонку.", c);
            }
            if (s.Broken) return "Звонок сломан: молоточек сорвался. Почините отвёрткой.";
            s.Last = Elapsed;
            // check_clapper: 0.05 % a ding
            if (s.TimesRang >= 10000f || bellRng.NextDouble() * 100.0 < s.TimesRang / 20f)
            {
                s.Broken = true;
                return "Молоточек срывается с пружины. Отличная работа, вы его сломали.";
            }
            Sfx("ding", m.Center);
            s.TimesRang++;
            return "Дзынь!";
        }

        public string FixBell(Machine m)
        {
            BellState s = Bell(m);
            if (!s.Broken) return "Звонок в порядке.";
            s.Broken = false; s.TimesRang = 0f;
            return "Вы ставите молоточек обратно.";
        }
    }
}
