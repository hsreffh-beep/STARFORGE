using UnityEngine;

namespace Starforge
{
    /// <summary>Medbay sleepers and cryo cells, from BlueMoon's machinery/sleeper.dm and
    /// atmospherics unary_devices/cryo.dm. A sleeper holds one patient and feeds the medicines its
    /// panel offers (10 u a dose, never more than 20 u of one reagent in the blood). A cryo cell
    /// cools whoever is inside below 0 C, drips the beaker into their blood and lets cryoxadone (or
    /// clonexadone for clone damage) heal them while they are cold; a healthy patient is released.</summary>
    public partial class StationSim
    {
        public const string MedEpinephrine = "/datum/reagent/medicine/epinephrine";
        public const string MedMorphine = "/datum/reagent/medicine/morphine";
        public const string MedSalbutamol = "/datum/reagent/medicine/salbutamol";
        public const string MedCharcoal = "/datum/reagent/medicine/charcoal";
        public const string MedSalglu = "/datum/reagent/medicine/salglu_solution";
        public const string Cryoxadone = "/datum/reagent/medicine/cryoxadone";
        public const string Clonexadone = "/datum/reagent/medicine/clonexadone";

        /// <summary>BM sleeper possible_chems, first tier: a stock machine (efficiency 1) offers these five.</summary>
        public static readonly string[] SleeperChems = { MedEpinephrine, MedMorphine, MedSalbutamol, MedCharcoal, MedSalglu };

        public const float SleeperDose = 10f;    // BM inject_chem: add_reagent(chem, 10)
        public const float SleeperChemCap = 20f; // BM chem_allowed: already in the blood + 10 <= 20 * efficiency
        public const float CryoTempK = 150f;     // the cell's working temperature
        public const float CryoSleepTemp = 273.15f;   // BM: below T0C the patient sleeps
        const float CryoBeakerEvery = 20f;       // BM beaker_transfer_count: every ten 2 s process ticks
        const float CryoBeakerDose = 2.5f;       // BM: efficiency * 2.5 u

        static string ReagentTitle(string id)
        {
            ReagentDef d = Chem.Get(id);
            return d != null && !string.IsNullOrEmpty(d.name) ? d.name : id;
        }

        /// <summary>A chem button on the sleeper's panel (BM inject_chem + chem_allowed).</summary>
        public string SleeperInject(CrewMember user, Machine m, string id)
        {
            if (m == null || m.Cls != "sleeper") return "Это не слипер.";
            CrewMember p = m.Occupant;
            if (p == null) return "Слипер пуст: сначала положите пациента.";
            if (!Powered(m)) return m.Name + ": нет питания.";
            bool known = false;
            foreach (string s in SleeperChems) if (s == id) { known = true; break; }
            if (!known) return "Слипер не подаёт это лекарство.";
            Blood(p);
            if (p.Chem.Amount(id) + SleeperDose > SleeperChemCap + 0.01f)
                return "В крови уже достаточно " + ReagentTitle(id) + " (не больше 20 ед.).";
            if (p.Damage > 125f && id != MedEpinephrine)   // BM: health > min_health (-25), epinephrine always allowed
                return "Пациент слишком тяжёл для этого лекарства: только эпинефрин.";
            ReagentHolder src = new ReagentHolder(SleeperDose);   // the sleeper's own supply
            src.Add(id, SleeperDose, AtmosGrid.T20C);
            if (InjectFrom(src, p, SleeperDose) <= 0f) return "Не удалось сделать укол.";
            Sfx("tap", m.Center);
            return null;
        }

        /// <summary>The cell's on/off switch (BM CtrlClick / the panel's door button).</summary>
        public string CryoToggle(CrewMember user, Machine m)
        {
            if (m == null || m.Cls != "cryo") return "Это не криокапсула.";
            if (!Powered(m)) return m.Name + ": нет питания.";
            if (!m.On && m.Opened) return "Сначала закройте капсулу: положите пациента внутрь.";
            m.On = !m.On;
            m.CryoTick = 0f;
            Sfx("click", m.Center);
            return m.On ? "Криокапсула включена: охлаждает и подаёт химию из бикера." : "Криокапсула выключена.";
        }

        /// <summary>One line for the window: power, who is inside and how cold, the beaker's contents.</summary>
        public string CryoStatus(Machine m)
        {
            if (m == null) return "";
            string s = m.On ? "включена" : "выключена";
            if (m.Occupant != null) s += ", внутри " + m.Occupant.FirstName + ", температура " + Mathf.RoundToInt(m.Occupant.BodyTemp) + " K";
            if (m.Beaker != null)
                s += ", бикер: " + m.Beaker.Def.name + (m.Beaker.Chem != null && m.Beaker.Chem.Total > 0f ? " (" + Mathf.RoundToInt(m.Beaker.Chem.Total) + " ед.)" : " (пуст)");
            else s += ", бикера нет";
            return s + ".";
        }

        /// <summary>BM cryo process(): the beaker into the blood, cryoxadone healing under 270 K,
        /// clonexadone mending clone damage under 273 K.</summary>
        void CryoProcess(Machine m, CrewMember c, float dt)
        {
            m.CryoTick += dt;
            if (m.CryoTick >= CryoBeakerEvery)
            {
                m.CryoTick = 0f;
                if (m.Beaker != null && m.Beaker.Chem != null && m.Beaker.Chem.Total > 0f)
                    InjectFrom(m.Beaker.Chem, c, CryoBeakerDose);
            }
            float k = dt / 2f;   // BM heals per two-second Life tick
            float t = c.BodyTemp;
            if (t < 270f && c.Chem != null && c.Chem.Amount(Cryoxadone) > 0f)
            {
                float power = Mathf.Max(0f, -0.00003f * t * t + 3f);   // BM cryoxadone on_mob_life
                c.Brute = Mathf.Max(0f, c.Brute - power * k);
                c.Burn = Mathf.Max(0f, c.Burn - power * k);
                c.Oxy = Mathf.Max(0f, c.Oxy - power * k);
                c.Tox = Mathf.Max(0f, c.Tox - power * k);
            }
            if (t < 273.15f && c.Chem != null && c.Chem.Amount(Clonexadone) > 0f)
            {
                float heal = Mathf.Max(0f, 0.00006f * t * t - 6f);     // BM clonexadone on_mob_life
                c.CloneLoss = Mathf.Max(0f, c.CloneLoss - heal * k);
            }
        }

        /// <summary>BM: the cell switches off and the healthy patient is let out, announced over the medical radio.</summary>
        void CryoDone(Machine m)
        {
            Sfx("hiss", m.Center);
            Color col;
            string ch = RadioSystem.ChannelOf("medical", out col);
            Radio.Post(new ChatMessage { Time = TimeText, Channel = ch, Color = col, Speaker = m.Name,
                                         Text = "Процедура завершена. Пациент выпускается.", System = true });
        }
    }
}
