using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class AccessDef { public int id; public string define, desc, ru; }
    [Serializable] public class AccessRegion { public int code; public string name, ru; public int[] ids = new int[0]; }
    [Serializable] class AccessFile { public AccessDef[] accesses = new AccessDef[0]; public AccessRegion[] regions = new AccessRegion[0]; }

    /// <summary>
    /// The identification console after BM card_mod (modular_computers/file_system/programs/card.dm) and access.dm:
    ///   - The card being changed sits in the console's slot: put in from the hand, or asked from the person standing at
    ///     the desk (a bot hands it over), and given back to its owner (into the ID slot) or to the clerk's hand.
    ///   - Whoever works it needs ACCESS_CHANGE_IDS (15) for every region; a department head without it may change only
    ///     the accesses of their own region and give only their department's jobs (BM department mode).
    ///   - Name and assignment are written on the card; a job template writes the job's access and title (and moves a bot
    ///     to that department); single accesses toggle by region with "all" and "none"; termination wipes the card.
    /// </summary>
    public partial class StationSim
    {
        public const int AccessChangeIds = 15;
        static AccessFile accessFile;
        readonly Dictionary<ItemEntity, CrewMember> cardOwners = new Dictionary<ItemEntity, CrewMember>();

        static AccessFile Access()
        {
            if (accessFile != null) return accessFile;
            TextAsset t = Resources.Load<TextAsset>("Data/access");
            accessFile = t != null ? JsonUtility.FromJson<AccessFile>(t.text) : new AccessFile();
            return accessFile;
        }

        public static AccessRegion[] AccessRegions { get { return Access().regions; } }

        public static string AccessName(int id)
        {
            foreach (AccessDef a in Access().accesses) if (a.id == id) return a.ru;
            return "доступ " + id;
        }

        /// <summary>The region a department head manages (BM card_mod region_access of the head's job).</summary>
        public static int RegionOfDept(string dept)
        {
            switch (dept)
            {
                case "security": return 2;
                case "medical": return 3;
                case "science": case "robotics": return 4;
                case "engineering": return 5;
                case "supply": return 6;
                case "service": case "civilian": return 1;
                default: return 0;
            }
        }

        public bool IdFullRights(CrewMember c) { return c != null && c.Access.Has(AccessChangeIds); }

        /// <summary>The regions this person may change: all with ACCESS_CHANGE_IDS, their own as a department head, else none.</summary>
        public List<int> IdRegions(CrewMember c)
        {
            List<int> l = new List<int>();
            if (IdFullRights(c)) { foreach (AccessRegion r in AccessRegions) l.Add(r.code); return l; }
            if (c != null && c.Job != null && c.Job.head) { int code = RegionOfDept(c.Department); if (code > 0) l.Add(code); }
            return l;
        }

        public bool IdCanEdit(CrewMember c, int access)
        {
            foreach (int code in IdRegions(c))
                foreach (AccessRegion r in AccessRegions)
                    if (r.code == code && Array.IndexOf(r.ids, access) >= 0) return true;
            return false;
        }

        public ItemEntity IdSlot(Machine m) { return m.Contents.Find(e => e.Def.kind == "id"); }

        public CrewMember CardOwner(ItemEntity card)
        {
            CrewMember o;
            if (cardOwners.TryGetValue(card, out o)) return o;
            return Crew.Find(c => c.Name == card.Registered);
        }

        void PutInSlot(Machine m, ItemEntity card)
        {
            if (card.Holder != null) Unhold(card.Holder, card);
            if (card.InItem != null) { card.InItem.Contents.Remove(card); card.InItem = null; }
            card.Container = m;
            m.Contents.Add(card);
            Sfx("click", m.Center);
        }

        /// <summary>A card from the hand into the slot.</summary>
        public string IdInsert(CrewMember c, Machine m, ItemEntity card)
        {
            if (card == null || card.Def.kind != "id") return "Это не ID-карта.";
            if (IdSlot(m) != null) return "В консоли уже есть карта.";
            if (!cardOwners.ContainsKey(card)) cardOwners[card] = Crew.Find(x => x.Name == card.Registered);
            PutInSlot(m, card);
            return "Карта " + (card.Registered ?? card.Def.name) + " в консоли.";
        }

        /// <summary>Asks the person at the desk for their card: a bot hands it over to a clerk it does not distrust.</summary>
        public string IdRequestCard(CrewMember clerk, CrewMember owner, Machine m)
        {
            if (owner == null || owner == clerk || owner.Dead) return null;
            if (IdSlot(m) != null) return "Сначала верните карту, которая уже в консоли.";
            if ((owner.Position - m.Center).magnitude > 4f) return owner.FirstName + " слишком далеко от консоли.";
            ItemEntity card = owner.IdCard;
            if (card == null) return "У " + owner.FirstName + " нет ID-карты.";
            if (!owner.IsPlayer && owner.OpinionOf(clerk) < -30f) { Say(owner, "Не отдам я тебе свою карту."); return owner.FirstName + " не доверяет вам карту."; }
            cardOwners[card] = owner;
            PutInSlot(m, card);
            if (!owner.IsPlayer) Say(owner, "Держите, только верните потом.");
            return owner.FirstName + " отдаёт карту.";
        }

        /// <summary>Takes the card out: to its owner's ID slot if they stand nearby, else into the clerk's hand.</summary>
        public string IdEject(CrewMember clerk, Machine m)
        {
            ItemEntity card = IdSlot(m);
            if (card == null) return null;
            m.Contents.Remove(card);
            card.Container = null;
            CrewMember owner = CardOwner(card);
            cardOwners.Remove(card);
            if (owner != null && !owner.Dead && owner != clerk && (owner.Position - m.Center).magnitude <= 4f)
            {
                card.Pos = owner.Position;
                Give(owner, card);
                Unhold(owner, card);
                owner.Worn["id"] = card;
                card.Holder = owner;
                if (!owner.IsPlayer) Say(owner, "Спасибо.");
                return "Карта возвращена: " + owner.Name + ".";
            }
            card.Pos = clerk.Position;
            Give(clerk, card);
            if (owner == clerk) { Unhold(clerk, card); clerk.Worn["id"] = card; card.Holder = clerk; }
            return "Вы забираете карту.";
        }

        public void IdSetAccess(CrewMember clerk, ItemEntity card, int access, bool on)
        {
            if (card == null || !IdCanEdit(clerk, access)) return;
            List<int> l = new List<int>(card.Access != null ? card.Access.Ids() : new int[0]);
            if (on && !l.Contains(access)) l.Add(access);
            if (!on) l.Remove(access);
            card.Access = new AccessSet(l);
        }

        public void IdSetRegion(CrewMember clerk, ItemEntity card, AccessRegion r, bool on)
        {
            foreach (int a in r.ids) IdSetAccess(clerk, card, a, on);
        }

        /// <summary>A job template: the job's access within what the clerk may change, its title; a bot owner moves to that job.</summary>
        public string IdApplyJob(CrewMember clerk, ItemEntity card, JobDef j)
        {
            if (card == null || j == null) return null;
            bool full = IdFullRights(clerk);
            if (!full && (clerk.Job == null || !clerk.Job.head || j.department != clerk.Department || j.head)) return "В режиме отдела можно назначать только должности своего отдела.";
            if (j.id == "captain" && (clerk.Job == null || clerk.Job.id != "captain")) return "Капитана назначает только капитан.";
            if (full) card.Access = new AccessSet(j.access);
            else
            {
                List<int> l = new List<int>();
                foreach (int a in card.Access != null ? card.Access.Ids() : new int[0]) if (!IdCanEdit(clerk, a)) l.Add(a);   // what the head cannot touch stays
                foreach (int a in j.access) if (IdCanEdit(clerk, a) && !l.Contains(a)) l.Add(a);
                card.Access = new AccessSet(l);
            }
            card.Assignment = j.name;
            CrewMember owner = CardOwner(card);
            if (owner != null && !owner.IsPlayer && !owner.IsSilicon)
            {
                owner.Job = j;
                owner.Obj = new Objective();
                owner.ChangeOpinion(clerk, 5f);
                Say(owner, "Спасибо! Иду на новое место.");
            }
            Notice((card.Registered ?? "Карта") + ": новая должность — " + j.name + ".");
            return null;
        }

        /// <summary>BM "terminate": the card loses every access and reads "Уволен".</summary>
        public string IdTerminate(CrewMember clerk, ItemEntity card)
        {
            if (card == null || !IdFullRights(clerk)) return "Увольнять может только тот, у кого есть доступ к изменению ID.";
            card.Access = new AccessSet(null);
            card.Assignment = "Уволен";
            Notice((card.Registered ?? "Карта") + " уволен(а): карта аннулирована.");
            return null;
        }
    }
}
