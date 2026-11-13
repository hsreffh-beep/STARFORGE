using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class SafeBloodDef { public string type; public string[] safe = new string[0]; }
    [Serializable] public class IvNumbers { public float inject = 5f, dripfeed = 1f, packMult = 2f, take = 4f, period = 2f; }
    [Serializable] public class MedicalFile { public SafeBloodDef[] safeBlood = new SafeBloodDef[0]; public string[] randomPack = new string[0]; public IvNumbers iv = new IvNumbers(); }

    /// <summary>
    /// Medbay after BlueMoon (Tools/import_medical.py → Data/medical.json):
    ///  • blood types and get_safe_blood: blood of a type the body does not take poisons it (blood on_mob_life,
    ///    adjustToxLoss(rand(2,8) * REM)); injected blood joins the bloodstream 1 cl per life tick (integrating_blood);
    ///  • blood packs filled with 200 units of their type (blood_pack.dm Initialize);
    ///  • the IV drip (iv_drip.dm): a container on the hook, a person on the needle, inject 5 u per 2 s (10 from a
    ///    blood pack), or take 4 u of the person's blood per 2 s into the container; the needle rips out (3 brute to an
    ///    arm) when the person is more than a tile away; attack_hand detaches, then ejects, then switches the mode;
    ///  • the stasis bed (stasis.dm): whoever lies buckled on a powered bed that is on is in stasis — no metabolism,
    ///    no bleeding, no organ or brain decay; switching it takes a 5 s cooldown.
    /// </summary>
    public partial class StationSim
    {
        public const float BloodSafe = 475f;        // BM BLOOD_VOLUME_SAFE
        public const float BloodMaximum = 2000f;    // BM BLOOD_VOLUME_MAXIMUM
        const float Rem = 0.5f;                     // BM REM (REAGENTS_EFFECT_MULTIPLIER)
        const float StasisToggleCooldown = 5f;      // stasis.dm last_stasis_sound / 5 SECONDS

        MedicalFile medical;
        readonly Dictionary<string, string[]> safeBlood = new Dictionary<string, string[]>();

        MedicalFile Medical
        {
            get
            {
                if (medical != null) return medical;
                TextAsset t = Resources.Load<TextAsset>("Data/medical");
                medical = t != null ? JsonUtility.FromJson<MedicalFile>(t.text) : new MedicalFile();
                foreach (SafeBloodDef s in medical.safeBlood) safeBlood[s.type] = s.safe;
                return medical;
            }
        }

        /// <summary>BM get_safe_blood: does a body of type recipient take blood of type donor.</summary>
        public bool BloodCompatible(string recipient, string donor)
        {
            if (Medical == null || string.IsNullOrEmpty(recipient) || string.IsNullOrEmpty(donor)) return false;
            string[] ok;
            return safeBlood.TryGetValue(recipient, out ok) && Array.IndexOf(ok, donor) >= 0;
        }

        /// <summary>A fresh blood pack: its type recorded on the blood (the random pack picks one, like its Initialize).</summary>
        void InitBloodPack(ItemEntity e)
        {
            string bt = e.Def.bloodType;
            if (string.IsNullOrEmpty(bt) || e.Chem == null) return;
            if (bt == "random") { string[] pick = Medical.randomPack; bt = pick.Length > 0 ? pick[(e.Id * 7919 & 0x7fffffff) % pick.Length] : "O-"; }   // its own pick: the round's random stream stays as it was
            e.Chem.BloodType = bt;
        }

        public static bool IsBloodPack(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/reagent_containers/blood"); }

        /// <summary>BM drip_containers: blood packs, chem packs, glass and food/drink containers.</summary>
        public static bool IvTakes(ItemDef d)
        {
            if (d == null || d.volume <= 0f) return false;
            string t = d.type;
            return t.StartsWith("/obj/item/reagent_containers/blood") || t.StartsWith("/obj/item/reagent_containers/chem_pack")
                || t.StartsWith("/obj/item/reagent_containers/glass") || t.StartsWith("/obj/item/reagent_containers/food");
        }

        // ------------------------------------------------------------ the map's IV drips and stasis beds

        /// <summary>BoxStation's IV drips and stasis beds stand on the map as plain objects: make them machines.</summary>
        void AdoptMedicalMachines(ref int id)
        {
            StationFile f = Map.File;
            for (int k = 0; k < f.objects.Length; k++)
            {
                StationObject o = f.objects[k];
                if (Map.Removed[k] || o.type == null) continue;
                string cls = o.type.StartsWith("/obj/machinery/iv_drip") ? "iv_drip" : o.type.StartsWith("/obj/machinery/stasis") ? "stasis" : null;
                if (cls == null) continue;
                StationMachine sm = new StationMachine { x = o.x, y = o.y, cls = cls, type = o.type, name = o.name, obj = k, dir = o.dir };
                Machine m = new Machine { Id = id++, Cls = cls, Type = o.type, X = o.x, Y = o.y, Name = cls == "iv_drip" ? "капельница" : "стазис-кровать", ObjIndex = k, Info = sm };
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

        // ------------------------------------------------------------ stasis

        /// <summary>BM IS_IN_STASIS: buckled onto a stasis bed that is on and powered.</summary>
        public bool InStasis(CrewMember c)
        {
            if (c.BuckledTo < 0 || c.IsSilicon) return false;
            StationObject o = Map.File.objects[c.BuckledTo];
            if (o.type == null || !o.type.StartsWith("/obj/machinery/stasis")) return false;
            Machine m = MachineAt(new Int2(o.x, o.y));
            return m != null && m.Cls == "stasis" && m.On && Powered(m);
        }

        /// <summary>stasis.dm AltClick: switch the bed (5 s between switches).</summary>
        public string ToggleStasis(CrewMember c, Machine m)
        {
            if (m.StasisCooldown > Elapsed) return "Стазис-кровать ещё переключается.";
            m.On = !m.On;
            m.StasisCooldown = Elapsed + StasisToggleCooldown;
            Sfx("button", m.Center);
            return m.On ? "Стазис-кровать включена" + (Powered(m) ? "." : ", но нет питания.") : "Стазис-кровать выключена.";
        }

        // ------------------------------------------------------------ blood in the body

        /// <summary>BM blood reaction_mob, INJECT: the blood starts joining the bloodstream (adjust_integration_blood).</summary>
        public void BloodInjected(CrewMember c, float amount)
        {
            if (c.IsSilicon || amount <= 0f) return;
            c.IntegratingBlood = Mathf.Clamp(c.IntegratingBlood + Mathf.Round(amount * 10f) / 10f, 0f, Mathf.Max(0f, BloodMaximum - c.BloodVolume));
        }

        /// <summary>BM handle_blood: 1 cl of the transfused blood joins the volume each life tick.</summary>
        void TickIntegration(CrewMember c, float dt)
        {
            if (c.IntegratingBlood <= 0f || c.Dead || c.IsSilicon) return;
            c.IntegrateTimer += dt;
            while (c.IntegrateTimer >= LifeTick && c.IntegratingBlood > 0f)
            {
                c.IntegrateTimer -= LifeTick;
                float d = Mathf.Min(1f, c.IntegratingBlood);
                c.IntegratingBlood -= d;
                if (c.BloodVolume < BloodMaximum) c.BloodVolume += d;
            }
        }

        /// <summary>BM blood on_mob_life: blood the body does not take is poison.</summary>
        void BloodOnMobLife(CrewMember c)
        {
            if (IsBloodsucker(c)) return;   // TRAIT_NOMARROW
            if (!BloodCompatible(c.BloodType, c.Chem.BloodType)) c.Tox += RandInt(rng, 2, 8) * Rem;
        }

        /// <summary>BM transfer_blood_to: blood out of a person into a container, recorded as their type.</summary>
        public float TransferBloodTo(CrewMember donor, ReagentHolder to, float amount)
        {
            if (donor.IsSilicon || to == null || donor.BloodVolume <= 0f) return 0f;
            if (donor.BloodVolume < BloodBad) return 0f;
            amount = Mathf.Min(amount, donor.BloodVolume, to.Free);
            if (amount <= 0f) return 0f;
            donor.BloodVolume -= amount;
            if (to.BloodType == null || to.Amount(Chem.Blood) <= 0f) to.BloodType = donor.BloodType;
            return to.Add(Chem.Blood, amount, AtmosGrid.T20C);
        }

        /// <summary>A container's reagents into a person's blood by needle (BM trans_to with INJECT).</summary>
        public float InjectFrom(ReagentHolder from, CrewMember p, float amount)
        {
            Blood(p);
            float blood0 = p.Chem.Amount(Chem.Blood);
            float moved = from.TransferTo(p.Chem, amount);
            float blood = p.Chem.Amount(Chem.Blood) - blood0;
            if (blood > 0f) BloodInjected(p, blood);
            return moved;
        }

        // ------------------------------------------------------------ IV drip

        public string IvInsert(CrewMember c, Machine m, ItemEntity e)
        {
            if (!IvTakes(e.Def)) return null;
            if (m.Beaker != null) return "На капельнице уже висит ёмкость.";
            Unhold(c, e);
            RemoveFromCell(e);
            if (e.Chem == null) e.Chem = new ReagentHolder(e.Def.volume);
            m.Beaker = e;
            e.Container = m;
            Sfx("tap", m.Center);
            return "Вы вешаете " + e.Def.name + " на капельницу.";
        }

        /// <summary>BM MouseDrop: the needle into a person next to the drip (or out of the one it is in).</summary>
        public string IvAttach(CrewMember c, Machine m, CrewMember p)
        {
            if (m.IvPatient != null) { CrewMember was = m.IvPatient; m.IvPatient = null; return was.FirstName + " отсоединён(а) от капельницы."; }
            if (p.IsSilicon) return "Капельница пищит: «Внимание, неподходящее существо»!";
            if (Chebyshev(m.Cell, p.Cell) > 1 || Chebyshev(c.Cell, p.Cell) > 1) return "Нужно стоять рядом — и капельница, и пациент.";
            if (m.Beaker == null) return "На капельнице нет ёмкости.";
            m.IvPatient = p;
            m.IvTimer = 0f;
            Emote(c, p == c ? "ставит себе капельницу." : "подсоединяет капельницу к " + p.FirstName + ".");
            return null;
        }

        /// <summary>BM on_attack_hand: detach, else eject the container, else switch inject / take.</summary>
        public string IvHand(CrewMember c, Machine m)
        {
            if (m.IvPatient != null) { string n = m.IvPatient.FirstName; m.IvPatient = null; return n + " отсоединён(а) от капельницы."; }
            if (m.Beaker != null) return EjectBeaker(c, m);
            return IvToggleMode(c, m);
        }

        public string IvToggleMode(CrewMember c, Machine m)
        {
            m.IvInject = !m.IvInject;
            return "Капельница теперь " + (m.IvInject ? "проводит инъекции." : "берёт кровь.");
        }

        public string IvStatus(Machine m)
        {
            string s = "Капельница: режим " + (m.IvInject ? "инъекции" : "сбора крови") + ".";
            if (m.Beaker != null) s += " Ёмкость: " + m.Beaker.Def.name + (m.Beaker.Chem != null ? ", " + Mathf.RoundToInt(m.Beaker.Chem.Total) + "/" + Mathf.RoundToInt(m.Beaker.Chem.Volume) + " ед." + (m.Beaker.Chem.BloodType != null && m.Beaker.Chem.Amount(Chem.Blood) > 0f ? " (кровь " + m.Beaker.Chem.BloodType + ")" : "") : "");
            else s += " Ёмкости нет.";
            if (m.IvPatient != null) s += " Подключён(а): " + m.IvPatient.FirstName + ".";
            return s;
        }

        static int Chebyshev(Int2 a, Int2 b) { return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y)); }

        /// <summary>iv_drip.dm process, every 2 s per drip with someone on the needle.</summary>
        void TickIvDrips(float dt)
        {
            List<Machine> l;
            if (!byClass.TryGetValue("iv_drip", out l)) return;
            IvNumbers iv = Medical.iv;
            foreach (Machine m in l)
            {
                CrewMember p = m.IvPatient;
                if (p == null) continue;
                m.IvTimer += dt;
                if (m.IvTimer < iv.period) continue;
                m.IvTimer -= iv.period;
                if (Chebyshev(m.Cell, p.Cell) > 1 || p.InMachine != null || p.CarriedBy != null)
                {
                    m.IvPatient = null;
                    int arm = 2 + rng.Next(2);
                    p.Brute += 3f; p.Limb[arm] += 3f;
                    if (p.IsPlayer) Notice("Игла капельницы вырывается из руки!", p);
                    continue;
                }
                ItemEntity b = m.Beaker;
                if (b == null || b.Chem == null) continue;
                if (m.IvInject)
                {
                    if (b.Chem.Total <= 0f) continue;
                    float amount = iv.inject * (IsBloodPack(b.Def) ? iv.packMult : 1f);
                    InjectFrom(b.Chem, p, amount);
                }
                else
                {
                    float amount = Mathf.Min(b.Chem.Free, iv.take);
                    if (amount <= 0f) { if (Random01 < 0.05f) { Notice("Капельница звенит.", p); Sfx("ping", m.Center); } continue; }
                    if (p.BloodVolume < BloodSafe && Random01 < 0.05f) { Notice("Капельница гудит.", p); Sfx("beep", m.Center); }
                    TransferBloodTo(p, b.Chem, amount);
                }
            }
        }

        // ------------------------------------------------------------ medics

        /// <summary>
        /// A medic sets up a transfusion: a blood pack the patient takes (O- if nothing closer matches), from their
        /// hands or medbay, on the nearest free drip in the room, wheeled up beside the patient.
        /// </summary>
        public string BotTransfuse(CrewMember c, CrewMember p)
        {
            if (p.IsSilicon || IsBloodsucker(p)) return "Переливание не нужно.";
            Machine drip = null;
            float best = 12f;
            foreach (Machine m in MachinesOf("iv_drip"))
            {
                if (m.Broken || (m.IvPatient != null && m.IvPatient != p)) continue;
                float d = (m.Center - p.Position).magnitude;
                if (d < best && (Chebyshev(m.Cell, p.Cell) <= 1 || m.Area == AreaIndexAt(p.Cell) || (InMedbay(m.Cell) && InMedbay(p.Cell)))) { best = d; drip = m; }
            }
            if (drip == null) return "Капельницы рядом нет — кровь " + p.BloodType + " ставить некуда.";
            if (drip.IvPatient == p && drip.IvInject && drip.Beaker != null && drip.Beaker.Chem != null && drip.Beaker.Chem.Amount(Chem.Blood) > 1f && BloodCompatible(p.BloodType, drip.Beaker.Chem.BloodType)) return null;
            ItemEntity pack = FindBloodFor(c, p);
            if (pack == null) return "Нет крови группы " + p.BloodType + ".";
            if (Chebyshev(drip.Cell, p.Cell) > 1 && !WheelDripTo(drip, p.Cell)) return "Капельницу не подкатить.";
            drip.IvPatient = null;
            if (drip.Beaker != null) EjectBeaker(null, drip);
            if (pack.Container != null) { pack.Container.Contents.Remove(pack); if (pack.Container.Beaker == pack) pack.Container.Beaker = null; pack.Container = null; pack.Pos = p.Position; AddToCell(pack); }
            if (pack.InItem != null) { pack.InItem.Contents.Remove(pack); pack.InItem = null; pack.Pos = p.Position; AddToCell(pack); }
            if (pack.Holder != null && pack.Holder != c) Unhold(pack.Holder, pack);
            IvInsert(c, drip, pack);
            drip.IvInject = true;
            drip.IvPatient = p;
            drip.IvTimer = 0f;
            Notice(c.FirstName + " ставит " + p.FirstName + " капельницу с кровью (" + pack.Chem.BloodType + ").", c);
            return null;
        }

        int AreaIndexAt(Int2 cell) { return Map.InBounds(cell.x, cell.y) ? Map.File.area[cell.x + cell.y * Map.Width] : -1; }

        ItemEntity FindBloodFor(CrewMember c, CrewMember p)
        {
            Func<ItemEntity, bool> fits = e => IsBloodPack(e.Def) && e.Chem != null && e.Chem.Amount(Chem.Blood) >= 20f && BloodCompatible(p.BloodType, e.Chem.BloodType);
            ItemEntity own = c.FindItem(d => IsBloodPack(d));
            if (own != null && fits(own)) return own;
            ItemEntity found = null;
            float best = float.MaxValue;
            foreach (ItemEntity e in Items)
            {
                if (!fits(e) || (e.Holder != null && e.Holder != c)) continue;
                Vector2 at = e.Container != null ? e.Container.Center : e.InItem != null ? e.InItem.Pos : e.Pos;
                if (!InMedbay(Cell(at))) continue;
                float d = (at - p.Position).sqrMagnitude + (e.Chem.BloodType == p.BloodType ? 0f : 50f);   // the exact type first, O- after
                if (d < best) { best = d; found = e; }
            }
            return found;
        }

        /// <summary>A drip rolls on its wheels: to a free tile beside the patient.</summary>
        bool WheelDripTo(Machine m, Int2 near)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    Int2 to = new Int2(near.x + dx, near.y + dy);
                    if ((dx == 0 && dy == 0) || !Map.InBounds(to.x, to.y) || Map.IsSolid(to.x, to.y) || Map.DoorAt(to.x, to.y) != null || machineAt.ContainsKey(to.x + to.y * Map.Width)) continue;
                    int from = m.X + m.Y * Map.Width;
                    if (machineAt.ContainsKey(from) && machineAt[from] == m) machineAt.Remove(from);
                    Map.MoveObject(m.ObjIndex, to.x, to.y);
                    m.X = to.x; m.Y = to.y;
                    machineAt[to.x + to.y * Map.Width] = m;
                    return true;
                }
            return false;
        }
    }
}
