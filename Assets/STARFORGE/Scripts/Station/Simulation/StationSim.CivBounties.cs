using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Civilian bounties of BM (game/machinery/civilian_bountys.dm, cargo/bounty.dm random_bounty, the jobs' bounty_types,
    /// exports/civilain_bounty.dm). At the civilian bounty terminal an ID gets five offers — three from its job's kind
    /// (security, engineering, mining, medical, science and slimes, chef, botany, robotics and mechs; "random" for cargo,
    /// the HoP and the QM) and two assistant ones — no sooner than 5 min after the last; one is taken. Things on the
    /// bounty pad (within 4 tiles of the terminal) that the bounty wants are sent off; done, it leaves a bounty cube worth
    /// the bounty's reward. The cube sells on the supply shuttle for its value + 20 % while fresh (the speedy delivery
    /// bonus is lost after 5 min), and its maker's account gets 15 % of the sale (the pricetag holder cut).
    /// </summary>
    public partial class StationSim
    {
        public const float CivBountyCooldown = 300f, CubeSpeedBonus = 0.2f, CubeHolderCut = 0.15f, CubeNag = 300f;
        class CivAccount { public List<BountyDef> Offers; public Bounty Current; public float Timer = -1000f; }
        class CubeInfo { public CrewMember Holder; public int Value; public float Made; }
        readonly Dictionary<CrewMember, CivAccount> civAccounts = new Dictionary<CrewMember, CivAccount>();
        readonly Dictionary<ItemEntity, CubeInfo> cubes = new Dictionary<ItemEntity, CubeInfo>();
        readonly Dictionary<Machine, CrewMember> civInserted = new Dictionary<Machine, CrewMember>();
        System.Random civRng;
        System.Random CivRng { get { if (civRng == null) civRng = new System.Random(4441); return civRng; } }

        CivAccount CivOf(CrewMember c) { CivAccount a; if (!civAccounts.TryGetValue(c, out a)) civAccounts[c] = a = new CivAccount(); return a; }
        public List<BountyDef> CivOffers(CrewMember c) { CivAccount a = CivOf(c); return a.Offers ?? new List<BountyDef>(); }
        public Bounty CivCurrent(CrewMember c) { return CivOf(c).Current; }
        public CrewMember CivCardHolder(Machine terminal) { CrewMember c; return civInserted.TryGetValue(terminal, out c) ? c : null; }

        /// <summary>The job's bounty_types (BM job datums).</summary>
        static string CivKind(JobDef j)
        {
            string id = j != null ? j.id : "";
            switch (id)
            {
                case "brigdoc": case "doctor": case "paramedic": case "cmo": return "med";
                case "officer": case "peacekeeper": case "warden": case "hos": return "sec";
                case "cargo_tech": case "hop": case "qm": return "random";
                case "mining": return "mine";
                case "chief_engineer": case "atmos": case "engineer": return "eng";
                case "rd": case "geneticist": case "scientist": return "sci";
                case "chemist": return "chem";
                case "virologist": return "viro";
                case "roboticist": return "robo";
                case "bartender": case "bouncer": return "drink";
                case "hydro": return "grow";
                case "cook": return "chef";
                default: return "basic";
            }
        }

        static List<BountyDef> BountiesOf(params string[] cats)
        {
            List<BountyDef> l = new List<BountyDef>();
            foreach (BountyDef d in BountyData.bounties) if (System.Array.IndexOf(cats, d.cat) >= 0) l.Add(d);
            return l;
        }

        /// <summary>random_bounty(guided): the item bounties of that kind (reagent, virus and 18+ ones are not here: null).</summary>
        BountyDef RandomCivBounty(string kind)
        {
            System.Random r = CivRng;
            List<BountyDef> pool;
            switch (kind)
            {
                case "basic": pool = BountiesOf("assistant"); break;
                case "robo":
                    {
                        int w = r.Next(130);   // pickweight mech 25, roboticist 35, cyborglimbs 35, bot 35
                        pool = BountiesOf(w < 25 ? "mech" : w < 60 ? "roboticist" : w < 95 ? "cyborglimbs" : "bot");
                        break;
                    }
                case "chef": pool = BountiesOf("chef"); break;
                case "sec": pool = BountiesOf("security"); break;
                case "sci": pool = BountiesOf(r.Next(2) == 0 ? "science" : "slime"); break;
                case "eng": pool = BountiesOf("engineering"); break;
                case "mine": pool = BountiesOf("mining"); break;
                case "med": pool = BountiesOf("medical"); break;
                case "grow": pool = BountiesOf("botany"); break;
                case "random":
                    {
                        string[] kinds = { "basic", "robo", "chef", "sec", "drink", "chem", "viro", "sci", "eng", "mine", "med", "grow", "silly", "gardencook", "gardencook", "lewd", "med", "sci" };
                        string k = kinds[r.Next(kinds.Length)];
                        if (k == "silly") { pool = BountiesOf("silly"); break; }
                        if (k == "gardencook") { pool = BountiesOf("gardencook"); break; }
                        if (k == "random" || k == "drink" || k == "chem" || k == "viro" || k == "lewd") return null;
                        return RandomCivBounty(k);
                    }
                default: return null;
            }
            return pool.Count > 0 ? pool[r.Next(pool.Count)] : null;
        }

        void AppendCivBounties(List<BountyDef> into, string kind, int amount)
        {
            int target = into.Count + amount, attempts = 0;
            while (into.Count < target && attempts++ < amount * 4)
            {
                BountyDef b = RandomCivBounty(kind);
                if (b != null) into.Add(b);
            }
        }

        public string CivInsertId(CrewMember c, Machine terminal)
        {
            if (c.IdCard == null) return "Нужна ID-карта.";
            civInserted[terminal] = c;
            Sfx("terminal", terminal.Center);
            return "Вы вставляете карту в " + terminal.Name + ".";
        }

        /// <summary>add_bounties: 3 of the job's kind + 2 assistant ones, once per 5 min.</summary>
        public string CivNewOffers(Machine terminal)
        {
            CrewMember c = CivCardHolder(terminal);
            if (c == null) return "Сначала вставьте ID-карту.";
            CivAccount a = CivOf(c);
            if ((a.Current != null && Elapsed < a.Timer + CivBountyCooldown) || (a.Offers != null && a.Offers.Count > 0))
                return "Сеть ID ещё не готова: попробуйте через " + Mathf.CeilToInt((a.Timer + CivBountyCooldown - Elapsed) / 60f) + " мин.";
            List<BountyDef> offers = new List<BountyDef>();
            AppendCivBounties(offers, CivKind(c.Job), 3);
            AppendCivBounties(offers, "basic", 2);
            if (offers.Count == 0) return "Не удалось собрать список заданий. Попробуйте ещё раз.";
            a.Timer = Elapsed;
            a.Offers = offers;
            return "Предложено заданий: " + offers.Count + ".";
        }

        public string CivPick(Machine terminal, int index)
        {
            CrewMember c = CivCardHolder(terminal);
            if (c == null) return null;
            CivAccount a = CivOf(c);
            if (a.Offers == null || index < 0 || index >= a.Offers.Count) return null;
            a.Current = new Bounty { Def = a.Offers[index], Reward = a.Offers[index].reward };
            a.Offers = null;
            return "Задание принято: " + a.Current.Def.name + ".";
        }

        Machine CivPadFor(Machine terminal)
        {
            foreach (Machine p in machinesByClass("civ_pad")) if (Mathf.Abs(p.X - terminal.X) <= 4 && Mathf.Abs(p.Y - terminal.Y) <= 4) return p;
            return null;
        }

        /// <summary>send: what the bounty wants goes off the pad; done, a bounty cube.</summary>
        public string CivSend(Machine terminal)
        {
            CrewMember c = CivCardHolder(terminal);
            if (c == null) return "Сначала вставьте ID-карту.";
            CivAccount a = CivOf(c);
            if (a.Current == null) return "Сначала примите задание.";
            Machine pad = CivPadFor(terminal);
            if (pad == null) return "Телепад не найден.";
            List<ItemEntity> here = ItemsAt(pad.Cell);
            int sent = 0;
            if (here != null)
                foreach (ItemEntity e in new List<ItemEntity>(here))
                    if (BountyApplies(a.Current, e)) { a.Current.Shipped += e.Def.type.StartsWith("/obj/item/stack") ? Mathf.Max(1, e.Amount) : 1; Destroy(e); sent++; }
            if (sent == 0) return "Подходящих предметов нет. Отправка отменена.";
            Sfx("hiss", pad.Center);
            string report = "Найдено целей: " + sent + " (" + a.Current.Shipped + "/" + a.Current.Def.count + ").";
            if (a.Current.Done)
            {
                ItemEntity cube = SpawnItem("/obj/item/bounty_cube", pad.Center);
                if (cube != null)
                {
                    cube.Label = a.Current.Reward + " кр. куб награды (" + c.Name + ")";
                    cubes[cube] = new CubeInfo { Holder = c, Value = a.Current.Reward, Made = Elapsed };
                    Announce("Карго: куб награды за «" + a.Current.Def.name + "» сформирован (" + c.Name + ", " + c.JobName + "). Премия за быструю доставку сгорит через 5 мин.");
                }
                a.Current = null;
                report += " Задание выполнено! Отдайте куб награды в карго.";
            }
            return report;
        }

        /// <summary>exports/civilain_bounty.dm get_cost and the pricetag holder cut; null when it is not a cube.</summary>
        public int? SellBountyCube(ItemEntity e)
        {
            CubeInfo ci;
            if (!cubes.TryGetValue(e, out ci)) return null;
            float bonus = Elapsed - ci.Made <= CubeNag ? CubeSpeedBonus : 0f;
            int price = Mathf.RoundToInt(ci.Value * (1f + bonus));
            int cut = Mathf.RoundToInt(price * CubeHolderCut);
            if (ci.Holder != null) ci.Holder.Credits += cut;
            cubes.Remove(e);
            return price - cut;
        }
    }
}
