using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A cloning console record (BM datum/data/record of computer/cloning): who was scanned and where
    /// their body is, so a pod can grow them back.</summary>
    public class CloneRecord
    {
        public string Id;          // a short hash of the name (BM md5(real_name)[2..6])
        public string Name;
        public string Occupation;
        public string BloodType;
        public CrewMember Body;    // the scanned body: the pod revives this same person
    }

    /// <summary>
    /// Cloning after BM (machinery/cloning.dm, computer/cloning.dm) on this sim's mind model:
    ///  • the console links the DNA scanner beside it (findscanner) and the pods within a few tiles;
    ///  • a scan of the scanner's occupant makes a record; a body already in the base scans to no effect,
    ///    a silicon or a husk cannot be scanned at all;
    ///  • Clone takes a record and a free powered pod: the body itself is drawn into the pod and grows back —
    ///    cellular damage (cloneloss, 130 at the start, maim_clone) fades a point per two seconds to the pod's
    ///    heal level, and with it wounds close, organs mend and blood returns (the pod's stable heart and lungs);
    ///  • go_out: what cloneloss is left becomes brain damage, the bad mutation easy_randmut hid in the genes
    ///    manifests, and the person wakes up and steps out;
    ///  • a power cut ejects an unfinished body (still dead, too little brain damage to matter);
    ///  • autoprocess (BM Toggle_autoprocess) clones every record as soon as a pod is free.
    /// </summary>
    public partial class StationSim
    {
        public const float CloneInitialDamage = 130f, CloneHealLevel = 60f, CloneSpeed = 1f, CloneTickPeriod = 2f;
        public const int ClonePodRange = 4;

        // ------------------------------------------------------------ the map's pods and consoles

        /// <summary>The clonepods and cloning consoles stand on the maps as plain objects: make them machines.</summary>
        void AdoptCloningMachines(ref int id)
        {
            StationFile f = Map.File;
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (Map.Removed[k] || o.type == null) continue;
                string cls = o.type.StartsWith("/obj/machinery/clonepod") ? "clonepod"
                    : o.type.StartsWith("/obj/machinery/computer/cloning") ? "clone_console" : null;
                if (cls == null) continue;
                StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = cls, type = o.type, name = o.name, obj = k, dir = o.dir };
                Machine m = new Machine { Id = id++, Cls = cls, Type = o.type, X = o.x, Y = o.y, Name = o.name, ObjIndex = k, Info = sm };
                m.Area = f.area[o.x + o.y * f.width];
                m.Dept = "medical";
                Machines.Add(m);
                List<Machine> l;
                if (!byClass.TryGetValue(m.Cls, out l)) { l = new List<Machine>(); byClass[m.Cls] = l; }
                l.Add(m);
                int key = m.X + m.Y * Map.Width;
                if (!machineAt.ContainsKey(key)) machineAt[key] = m;
            }
        }

        // ------------------------------------------------------------ links

        /// <summary>findcloner: the pods of a console are the ones within a few tiles of it.</summary>
        public List<Machine> ClonePods(Machine console)
        {
            List<Machine> pods = new List<Machine>();
            if (console == null) return pods;
            foreach (Machine p in MachinesOf("clonepod"))
                if (Chebyshev(p.Cell, console.Cell) <= ClonePodRange) pods.Add(p);
            return pods;
        }

        /// <summary>findscanner: the DNA scanner beside the console, powered and whole.</summary>
        public Machine CloneScanner(Machine console)
        {
            Machine s = ConsoleScanner(console);
            return s != null && !s.Broken && Powered(s) ? s : null;
        }

        public Machine AvailablePod(Machine console)
        {
            foreach (Machine p in ClonePods(console))
                if (!p.Broken && Powered(p) && p.CloneOccupant == null) return p;
            return null;
        }

        static string RecordId(CrewMember c)
        {
            int h = (c.Name ?? "?").GetHashCode();
            return ((h & 0xFFFF).ToString("X4"));
        }

        void CloneMessage(Machine console, string text)
        {
            console.CloneMessage = text;
            console.CloneMessageAt = Elapsed;
        }

        // ------------------------------------------------------------ the console's work

        /// <summary>Scan: a record of the scanner's occupant (scan_occupant). null: it worked.</summary>
        public string CloneScan(CrewMember user, Machine console)
        {
            if (!Powered(console) || console.Broken) return "Консоль обесточена.";
            Machine s = CloneScanner(console);
            if (s == null || s.Occupant == null) return "Сканер не подключён или пуст.";
            CrewMember o = s.Occupant;
            if (o.IsSilicon || !HasDna(o)) return "Ошибка: тело не имеет уникальной структуры ДНК.";
            if (IsBloodsucker(o)) return "Анализ невозможен: кровь этого человека не похожа на человеческую.";
            if (o.Husk) return "Тело обуглено, ДНК разрушена.";
            string id = RecordId(o);
            if (console.CloneRecords.Exists(r => r.Body == o || r.Id == id)) return "Этот человек уже в базе данных.";
            console.CloneRecords.Add(new CloneRecord { Id = id, Name = o.Name, Occupation = o.JobName, BloodType = o.BloodType, Body = o });
            CloneMessage(console, "Запись о " + o.Name + " создана.");
            Sfx("button", console.Center);
            return null;
        }

        /// <summary>Clone: a record into a free pod (BM Clone). null: it worked.</summary>
        public string CloneStart(CrewMember user, Machine console, CloneRecord rec)
        {
            if (!Powered(console) || console.Broken) return "Консоль обесточена.";
            if (rec == null || !console.CloneRecords.Contains(rec)) return "Нет такой записи.";
            if (ClonePods(console).Count == 0) return "Ошибка: капсула не подключена.";
            Machine pod = AvailablePod(console);
            if (pod == null) return "Ошибка: капсулы заняты.";
            string err = GrowClone(pod, rec);
            if (err != null) return err;
            console.CloneRecords.Remove(rec);
            CloneMessage(console, rec.Name + " → растёт в капсуле...");
            return null;
        }

        public string CloneDelete(CrewMember user, Machine console, CloneRecord rec)
        {
            if (rec == null || !console.CloneRecords.Contains(rec)) return "Нет такой записи.";
            if (user.Access.Has(19) || user.Job != null && user.Job.head)
            {
                console.CloneRecords.Remove(rec);
                CloneMessage(console, rec.Name + " → запись удалена.");
                Sfx("button", console.Center);
                return null;
            }
            return "Удаление записей доступно только главам отделов.";
        }

        public string CloneAutoprocessToggle(CrewMember user, Machine console)
        {
            if (!Powered(console) || console.Broken) return "Консоль обесточена.";
            console.CloneAutoprocess = !console.CloneAutoprocess;
            return console.CloneAutoprocess ? "Автоклонирование включено: свободная капсула берёт первую запись сама." : "Автоклонирование выключено.";
        }

        /// <summary>The pod's panel (BM attack_hand with req_access): a crewman with medical access opens it early.</summary>
        public string CloneRelease(CrewMember user, Machine pod)
        {
            if (pod.CloneOccupant == null) return "Капсула пуста.";
            if (Chebyshev(user.Cell, pod.Cell) > 2) return "Слишком далеко от капсулы.";
            if (user.Access.Has(5) || user.Access.Has(19) || user.Job != null && user.Job.head) { CloneEject(pod, true); return null; }
            return "Отказано: нужна карта доступа медблока.";
        }

        // ------------------------------------------------------------ the pod

        /// <summary>growclone: the body itself is drawn into the pod and starts over (our model: the same body,
        /// not a new one — the mind never leaves it).</summary>
        string GrowClone(Machine pod, CloneRecord rec)
        {
            CrewMember b = rec.Body;
            if (b == null || !Crew.Contains(b)) return "Ошибка: тело записи утеряно.";
            if (!b.Dead) return "Ошибка: разум уже активен в другом теле.";
            if (IsBloodsucker(b)) return "Ошибка: это существо не может быть клонировано.";
            if (b.Husk) return "Ошибка: тело обуглено, ДНК разрушена.";
            if (b.InMachine != null) EjectOccupant(b.InMachine, false);
            Unbuckle(b, null);
            if (b.CarriedBy != null) { b.CarriedBy.Carrying = null; b.CarriedBy = null; }
            if (b.GrabbedBy != null) ReleaseGrab(b.GrabbedBy);
            foreach (CrewMember o in Crew) if (o.PullPerson == b) StopPull(o);
            pod.CloneOccupant = b;
            pod.CloneTick = 0f;
            pod.CloneMutation = null;
            b.InMachine = pod;
            b.Position = pod.Center;
            b.Velocity = Vector2.zero;
            b.Path.Clear();
            b.Travelling = false;
            b.CloneLoss = CloneInitialDamage;
            b.Knockdown = 0f; b.Sleeping = 0f; b.Stun = 0f;   // the pod holds the body, not a stun
            // BM easy_randmut: one bad mutation with its block set to the true sequence; it manifests on the way out
            DnaState d = Dna(b);
            if (d != null)
            {
                List<MutationDef> bad = Mutations.FindAll(m => !m.locked && (m.quality == "NEGATIVE" || m.quality == "MINOR_NEGATIVE") && d.Genes.ContainsKey(m.type));
                if (bad.Count > 0)
                {
                    MutationDef m = bad[rng.Next(bad.Count)];
                    d.Genes[m.type] = TrueSequence(m.type);
                    pod.CloneMutation = m.type;
                }
            }
            Sfx("hiss", pod.Center);
            Notice("Капсула клонирования оживает: внутри растёт тело " + rec.Name + ".");
            return null;
        }

        /// <summary>get_completion: how far the body has grown back, in percent.</summary>
        public float CloneCompletion(Machine pod)
        {
            if (pod.CloneOccupant == null) return 0f;
            return Mathf.Clamp01((CloneInitialDamage - pod.CloneOccupant.CloneLoss) / (CloneInitialDamage - CloneHealLevel)) * 100f;
        }

        public string ClonePodStatus(Machine pod)
        {
            if (pod.Broken || !Powered(pod)) return pod.Name + ": нет питания или сломана.";
            if (pod.CloneOccupant == null) return pod.Name + ": свободна.";
            return pod.Name + ": растит " + pod.CloneOccupant.FirstName + ", готовность " + Mathf.RoundToInt(CloneCompletion(pod)) + "%.";
        }

        /// <summary>clonepod process, one 2 s machine tick per pod with a body inside, and the console's autoprocess.</summary>
        void TickCloning(float dt)
        {
            foreach (Machine pod in MachinesOf("clonepod"))
            {
                CrewMember b = pod.CloneOccupant;
                if (b == null) { pod.CloneTick = 0f; continue; }
                if (b.InMachine != pod) { pod.CloneOccupant = null; continue; }
                if (pod.Broken || !Powered(pod)) { CloneEject(pod, false); continue; }
                pod.CloneTick += dt;
                if (pod.CloneTick < CloneTickPeriod) continue;
                pod.CloneTick -= CloneTickPeriod;
                // the body rebuilds: cellular damage fades, wounds close, organs mend, blood returns
                b.CloneLoss = Mathf.Max(CloneHealLevel, b.CloneLoss - CloneSpeed);
                b.Brute = Mathf.Max(0f, b.Brute - 5f);
                b.Burn = Mathf.Max(0f, b.Burn - 5f);
                b.Tox = Mathf.Max(0f, b.Tox - 5f);
                b.Oxy = Mathf.Max(0f, b.Oxy - 20f);
                b.Radiation = Mathf.Max(0f, b.Radiation - 5f);
                b.BloodVolume = Mathf.Min(BloodMaximum, b.BloodVolume + 40f);
                for (int z = 0; z < 6; z++) { b.Bleed[z] = 0f; b.Limb[z] = Mathf.Max(0f, b.Limb[z] - 5f); }
                for (int o = 0; o < 8; o++) b.Organ[o] = Mathf.Max(0f, b.Organ[o] - 5f);
                if (b.CloneLoss <= CloneHealLevel) CloneEject(pod, true);
            }
            foreach (Machine console in MachinesOf("clone_console"))
            {
                if (!console.CloneAutoprocess || console.Broken || !Powered(console) || console.CloneRecords.Count == 0) continue;
                Machine pod = AvailablePod(console);
                if (pod == null) continue;
                for (int i = console.CloneRecords.Count - 1; i >= 0 && pod != null; i--)
                {
                    CloneRecord rec = console.CloneRecords[i];
                    if (GrowClone(pod, rec) == null)
                    {
                        console.CloneRecords.RemoveAt(i);
                        CloneMessage(console, rec.Name + " → растёт в капсуле...");
                        pod = AvailablePod(console);
                    }
                }
            }
        }

        /// <summary>go_out: the clone steps out; grown = whether it finished (a power cut dumps a still dead body).</summary>
        void CloneEject(Machine pod, bool grown)
        {
            CrewMember b = pod.CloneOccupant;
            if (b == null) return;
            string mutation = pod.CloneMutation;
            pod.CloneOccupant = null;
            pod.CloneMutation = null;
            b.InMachine = null;
            Vector2 at = pod.Center;
            foreach (Int2 off in new[] { new Int2(0, -1), new Int2(1, 0), new Int2(-1, 0), new Int2(0, 1) })
                if (!Map.IsSolid(pod.X + off.x, pod.Y + off.y)) { at = new Vector2(pod.X + off.x + 0.5f, pod.Y + off.y + 0.5f); break; }
            b.Position = at;
            float left = Mathf.Max(0f, b.CloneLoss);
            b.CloneLoss = 0f;
            if (!grown) { Notice("Капсула клонирования потеряла питание: недоклонированное тело выброшено.", b); Sfx("hiss", pod.Center); return; }
            b.Dead = false;
            b.DeathTime = -1f;
            b.Organ[Brain] = Mathf.Min(99f, b.Organ[Brain] + left);   // BM go_out: adjustOrganLoss(ORGAN_SLOT_BRAIN, getCloneLoss())
            b.Knockdown = 6f;
            DnaState d = Dna(b);
            if (d != null && mutation != null && d.Genes.ContainsKey(mutation))
            {
                d.Genes[mutation] = TrueSequence(mutation);
                DomutCheck(b);   // the hidden mutation manifests with the first breath outside
            }
            Notice(b.IsPlayer ? "Капсула клонирования раскрывается — вы снова среди живых." : b.FirstName + " выбирается из капсулы клонирования.", b);
            Sfx("hiss", pod.Center);
        }
    }
}
