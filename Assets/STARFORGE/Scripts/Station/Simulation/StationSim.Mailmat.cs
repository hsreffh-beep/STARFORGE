using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The mail bag and the mail dispenser (BM mail.dm: /obj/item/storage/bag/mail, /obj/machinery/mailmat).
    /// The bag holds 40 letters, packages and papers and picks up every letter on a tile in one click (click_gather);
    /// on the dispenser it unloads its letters in 2 s, or, empty, takes the dispenser's back. Anyone presses a finger to
    /// the dispenser and gets their own mail at their feet; a wrench folds it into a crate (7 s), Alt+click empties it (3 s).
    /// </summary>
    public partial class StationSim
    {
        public const string MailBag = "/obj/item/storage/bag/mail", Mailmat = "/obj/machinery/mailmat", MailmatDeployer = "/obj/item/mailmat_deployer";

        public static bool IsMailBag(ItemDef d) { return d != null && Kitchen.IsA(d.type, MailBag); }
        public static bool IsMail(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/mail/"); }

        /// <summary>Its can_hold: mail, small deliveries and paper.</summary>
        public static bool MailBagTakes(ItemDef d) { return IsMail(d) || d.type.StartsWith("/obj/item/small_delivery") || IsPaper(d); }

        /// <summary>The map's mail dispensers become machines; the bag gets BM's capacity (max_items 40, up to NORMAL).</summary>
        void InitMailmat()
        {
            ItemDef bag = Content.Item(MailBag);
            if (bag != null) { bag.storage = 40; bag.storageClass = 3; }
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (o.type != Mailmat || Map.Removed[k]) continue;
                Machine existing = MachineAt(new Int2(o.x, o.y));
                if (existing != null && existing.ObjIndex == k) { existing.Cls = "mailmat"; continue; }
                RegisterMailmat(k, o);
            }
        }

        Machine RegisterMailmat(int k, StationObject o)
        {
            StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = "mailmat", type = Mailmat, name = "Mail Dispenser", obj = k, dir = o.dir };
            Machine m = new Machine { Cls = "mailmat", Type = Mailmat, X = o.x, Y = o.y, Name = "Почтомат", Info = sm, ObjIndex = k };
            m.Area = Map.File.area[Map.Index(o.x, o.y)];
            RegisterMachine(m);
            return m;
        }

        public Machine MailmatNear(Vector2 at)
        {
            Machine best = null;
            float bd = float.MaxValue;
            foreach (Machine m in machinesByClass("mailmat"))
            {
                if (m.ObjIndex >= 0 && Map.Removed[m.ObjIndex]) continue;
                float d = (m.Center - at).sqrMagnitude;
                if (d < bd) { bd = d; best = m; }
            }
            return best;
        }

        public static int MailFor(Machine m, CrewMember c) { return m.Contents.FindAll(e => e.Mail != null && e.Mail.Recipient == c).Count; }

        // ------------------------------------------------------------ the bag

        /// <summary>click_gather: every letter, package and paper on the tile goes into the bag (as many as fit).</summary>
        public int GatherMail(CrewMember c, ItemEntity bag, Int2 cell)
        {
            List<ItemEntity> here = ItemsAt(cell);
            if (here == null) return 0;
            int n = 0;
            foreach (ItemEntity e in new List<ItemEntity>(here))
            {
                if (e.Holder != null || e.Container != null || !MailBagTakes(e.Def)) continue;
                if (bag.Contents.Count >= bag.Def.storage) break;
                RemoveFromCell(e);
                PutInto(e, bag);
                n++;
            }
            if (n > 0) { Sfx("rustle1", c.Position); if (ItemsChanged != null) ItemsChanged(cell); }
            return n;
        }

        // ------------------------------------------------------------ the dispenser

        /// <summary>A bag on the dispenser: its letters go in; an empty bag takes the dispenser's letters back.</summary>
        public string MailmatBag(CrewMember c, Machine m, ItemEntity bag)
        {
            List<ItemEntity> mail = bag.Contents.FindAll(e => IsMail(e.Def));
            if (mail.Count > 0)
            {
                foreach (ItemEntity e in mail) { bag.Contents.Remove(e); e.InItem = null; if (!Items.Contains(e)) Items.Add(e); StoreIn(m, e); }   // back in the world's list (PutInto took it out)
                Sfx("rustle1", m.Center);
                return "Вы загружаете письма в почтомат: " + mail.Count + ". Внутри теперь " + m.Contents.Count + ".";
            }
            if (m.Contents.Count == 0) return "И мешок, и почтомат пусты!";
            int taken = 0;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                if (bag.Contents.Count >= bag.Def.storage) break;
                m.Contents.Remove(e);
                e.Container = null;
                PutInto(e, bag);
                taken++;
            }
            Sfx("rustle1", m.Center);
            return "Вы выгружаете письма из почтомата в мешок: " + taken + ".";
        }

        public string MailmatInsert(CrewMember c, Machine m, ItemEntity mail)
        {
            if (!IsMail(mail.Def)) return null;
            Unhold(c, mail);
            if (!Items.Contains(mail)) Items.Add(mail);
            StoreIn(m, mail);
            Sfx("rustle1", m.Center);
            return "Вы загружаете " + mail.Def.name + " в почтомат.";
        }

        /// <summary>attack_hand: the finger on the scanner; the user's own mail drops at their feet.</summary>
        public string MailmatDispense(CrewMember c, Machine m)
        {
            if (c.IsSilicon) return null;
            if (m.Contents.Count == 0) return "Внутри почтомата нет писем и посылок!";
            List<ItemEntity> mine = m.Contents.FindAll(e => e.Mail != null && e.Mail.Recipient == c);
            foreach (ItemEntity e in mine)
            {
                m.Contents.Remove(e);
                e.Container = null;
                e.Pos = c.Position + new Vector2((Random01 - 0.5f) * 0.4f, -0.2f);
                AddToCell(e);
            }
            if (mine.Count > 0 && ItemsChanged != null) ItemsChanged(c.Cell);
            Sfx(mine.Count > 0 ? "ping" : "denied", m.Center);
            Notice(c.FirstName + " прикладывает палец к сканеру почтомата" + (mine.Count > 0 ? " и получает конвертов: " + mine.Count + "." : ", но писем для н" + (c.Profile != null && c.Profile.female ? "её" : "его") + " нет..."), c);
            return mine.Count > 0 ? "Почтомат выдал ваших писем и посылок: " + mine.Count + " — у ваших ног." : "Тут нет писем и посылок для вас...";
        }

        void DropAllMail(Machine m)
        {
            foreach (ItemEntity e in m.Contents)
            {
                e.Container = null;
                e.Pos = m.Center + new Vector2((Random01 - 0.5f) * 0.6f, -0.3f - Random01 * 0.3f);
                AddToCell(e);
            }
            m.Contents.Clear();
            if (ItemsChanged != null) ItemsChanged(m.Cell);
        }

        /// <summary>AltClick: everything inside falls out in front of it.</summary>
        public string MailmatEmpty(CrewMember c, Machine m)
        {
            if (m.Contents.Count == 0) return "Внутри почтомата нет писем и посылок!";
            int n = m.Contents.Count;
            DropAllMail(m);
            Notice(c.FirstName + " опустошает хранилище писем почтомата.", c);
            return "Высыпано писем и посылок: " + n + ".";
        }

        /// <summary>A wrench folds the dispenser back into its crate (the letters fall out).</summary>
        public string MailmatFold(CrewMember c, Machine m)
        {
            if (m.Broken) return "Механизмы сборки-разборки критически повреждены!";
            DropAllMail(m);
            Map.RemoveObject(m.ObjIndex);
            Machines.Remove(m);
            List<Machine> l;
            if (byClass.TryGetValue("mailmat", out l)) l.Remove(m);
            int key = m.X + m.Y * Map.Width;
            if (machineAt.ContainsKey(key) && machineAt[key] == m) machineAt.Remove(key);
            SpawnItem(MailmatDeployer, m.Center);
            Sfx("buzzsigh", m.Center);
            if (ObjectsChanged != null) ObjectsChanged(m.Cell);
            return "Почтомат сложен в ящик.";
        }

        /// <summary>The crate used in hand: a dispenser unfolds on the user's tile if it is free (7 s in BM).</summary>
        public string DeployMailmat(CrewMember c, ItemEntity crate)
        {
            Int2 at = c.Cell;
            if (Map.IsSolid(at.x, at.y) || MachineAt(at) != null || Map.DoorAt(at.x, at.y) != null) return "Тут уже что-то есть!";
            foreach (int k in Map.ObjectsAt(at.x, at.y)) if (!Map.Removed[k] && Map.File.objects[k].kind != "decal") return "Тут уже что-то есть!";
            StructureTemplate t = TemplateFor(Mailmat);
            if (t == null) return "Не из чего развернуть.";
            StationObject n = new StationObject { type = Mailmat, kind = "machine", name = "Mail Dispenser", s = t.s, layer = t.layer, dense = true, dir = 2, x = at.x, y = at.y };
            int idx = Map.AddObject(n);
            if (objIntegrity != null && objIntegrity.Length <= idx) System.Array.Resize(ref objIntegrity, Map.File.objects.Length);
            RegisterMailmat(idx, n);
            Destroy(crate);
            // the user steps off the new machine
            foreach (Int2 d in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
                if (!Map.IsSolid(at.x + d.x, at.y + d.y)) { c.Position = new Vector2(at.x + d.x + 0.5f, at.y + d.y + 0.5f); break; }
            Sfx("ping", new Vector2(at.x + 0.5f, at.y + 0.5f));
            if (ObjectsChanged != null) ObjectsChanged(at);
            return "Развёртывание успешно!";
        }

        public string DescribeMailmat(Machine m, CrewMember who)
        {
            string s = "\nВнутри <b>" + (m.Contents.Count > 0 ? m.Contents.Count.ToString() : "нет") + "</b> писем и посылок. Загружают руками или мешком для писем; гаечный ключ складывает автомат, Alt+клик высыпает всё.";
            if (m.Contents.Count > 0 && who != null && !who.IsSilicon)
            {
                int mine = MailFor(m, who);
                s += mine > 0 ? "\n<color=#7CFC7C><b>Тут есть " + mine + " писем и посылок для вас!</b></color>" : "\nТут нет писем и посылок для вас...";
            }
            return s;
        }
    }
}
