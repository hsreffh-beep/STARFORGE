using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    public enum CrimeKind { Vandalism, Theft, Assault, Trespass, Hooliganism, Murder, ResistingArrest }
    public enum WantedStatus { None, Watch, Wanted, Detained, Incarcerated, Released }

    public class CrimeEntry
    {
        public CrimeKind Kind;
        public string Text;
        public string Time;
        public string Area;
        public int Severity;
        public int Witnesses;
        public bool Camera;
    }

    public class SecurityRecord
    {
        public CrewMember Who;
        public WantedStatus Status;
        public bool Warrant;
        public int Warnings;
        public string Note = "";
        public readonly List<CrimeEntry> Crimes = new List<CrimeEntry>();
    }

    public class SecurityIncident
    {
        public int Id;
        public CrewMember Perp;
        public CrimeEntry Crime;
        public Vector2 LastSeen;
        public CrewMember Officer;
        public bool Resolved;
        public bool Refused;
        public float RetryAt;        // an officer lost the culprit; try again after this time
    }

    /// <summary>A security officer's demand to the player, answered in the UI.</summary>
    public class Demand
    {
        public CrewMember Officer;
        public string Text;
        public float Deadline;
        public SecurityIncident Incident;
    }

    /// <summary>Security records, crimes with witnesses, warrants, arrests and the brig (BlueMoon security console rules).</summary>
    public partial class StationSim
    {
        public readonly Dictionary<int, SecurityRecord> SecRecords = new Dictionary<int, SecurityRecord>();
        public readonly List<SecurityIncident> Incidents = new List<SecurityIncident>();
        public Demand PlayerDemand;
        int nextIncident = 1;

        public static string CrimeName(CrimeKind k)
        {
            switch (k)
            {
                case CrimeKind.Vandalism: return "Вандализм";
                case CrimeKind.Theft: return "Кража";
                case CrimeKind.Assault: return "Нападение";
                case CrimeKind.Trespass: return "Незаконное проникновение";
                case CrimeKind.Murder: return "Убийство";
                case CrimeKind.ResistingArrest: return "Сопротивление аресту";
                default: return "Хулиганство";
            }
        }

        public static string StatusName(WantedStatus s)
        {
            switch (s)
            {
                case WantedStatus.Watch: return "Под наблюдением";
                case WantedStatus.Wanted: return "В розыске";
                case WantedStatus.Detained: return "Задержан";
                case WantedStatus.Incarcerated: return "В заключении";
                case WantedStatus.Released: return "Освобождён";
                default: return "Нет";
            }
        }

        void Records(CrewMember c)
        {
            SecurityRecord r = new SecurityRecord();
            r.Who = c;
            SecRecords[c.Id] = r;
        }

        public SecurityRecord RecordOf(CrewMember c)
        {
            SecurityRecord r;
            if (!SecRecords.TryGetValue(c.Id, out r)) { Records(c); r = SecRecords[c.Id]; }
            return r;
        }

        public bool IsSecurity(CrewMember c) { return c != null && c.Department == "security" && !c.IsSilicon; }

        /// <summary>
        /// A crime happened. Only crew who can see it (or a powered camera in the area) know about it;
        /// witnesses shout, report on the security channel and think worse of the culprit.
        /// </summary>
        public void ReportCrime(CrewMember perp, CrimeKind kind, string text, int severity)
        {
            if (perp == null || perp.Dead) return;
            if (AdminInvisible && perp == Player) return;
            List<CrewMember> witnesses = new List<CrewMember>();
            foreach (CrewMember c in Crew)
                if (c != perp && c.CanAct && !c.IsPlayer && CanSee(c.Position, perp.Position, Cloaked(perp) ? 2f : 7f)) witnesses.Add(c);
            bool camera = false;
            StationArea area = Map.AreaAt(perp.Cell.x, perp.Cell.y);
            int areaIndex = Map.File.area[Map.Index(perp.Cell.x, perp.Cell.y)];
            foreach (Machine cam in machinesByClass("camera"))
                if (cam.Area == areaIndex && Powered(cam) && (cam.Center - perp.Position).magnitude < 9f) { camera = true; break; }
            if (witnesses.Count == 0 && !camera) { perp.Remember("никто не видел: " + text); return; }

            CrimeEntry e = new CrimeEntry();
            e.Kind = kind;
            e.Text = text;
            e.Time = TimeText;
            e.Area = area != null ? area.name : "";
            e.Severity = severity;
            e.Witnesses = witnesses.Count;
            e.Camera = camera;
            SecurityRecord rec = RecordOf(perp);
            rec.Crimes.Add(e);
            if (rec.Status == WantedStatus.None || rec.Status == WantedStatus.Released) rec.Status = WantedStatus.Watch;
            if (severity >= 3 && rec.Status != WantedStatus.Incarcerated) { rec.Status = WantedStatus.Wanted; rec.Warrant = true; }

            foreach (CrewMember w in witnesses)
            {
                w.ChangeOpinion(perp, -6f * severity);
                w.Remember(perp.FirstName + ": " + CrimeName(kind).ToLower());
            }
            CrewMember loud = witnesses.Count > 0 ? witnesses[0] : null;
            if (loud != null) Say(loud, Line("witness_shout", loud, perp));
            CrewMember reporter = witnesses.Find(w => !IsSecurity(w)) ?? loud;
            if (reporter != null && !IsSecurity(reporter))
                Reply(reporter, "Безопасность", CrewCatalog.Department("security").Color,
                      "СБ, " + perp.Name + ": " + CrimeName(kind).ToLower() + " в " + e.Area + "!", 1.5f + Random01);
            else if (camera && reporter == null)
                Notice("Камера наблюдения в «" + e.Area + "» зафиксировала: " + CrimeName(kind).ToLower() + " (" + perp.Name + ").");

            if (perp.IsPlayer && IsSecurity(perp)) return;
            if (Incidents.Exists(i => !i.Resolved && i.Perp == perp)) return;
            SecurityIncident inc = new SecurityIncident();
            inc.Id = nextIncident++;
            inc.Perp = perp;
            inc.Crime = e;
            inc.LastSeen = perp.Position;
            Incidents.Add(inc);
        }

        void TickSecurity(float dt)
        {
            foreach (SecurityIncident inc in Incidents)
            {
                if (inc.Resolved) continue;
                if (inc.Perp.Dead) { inc.Resolved = true; continue; }
                foreach (CrewMember c in Crew)
                    if (IsSecurity(c) && c.CanAct && CanSee(c.Position, inc.Perp.Position, 9f)) { inc.LastSeen = inc.Perp.Position; break; }
                if (inc.Officer != null && (inc.Officer.Dead || !inc.Officer.CanAct || inc.Officer.Obj.Incident != inc)) inc.Officer = null;
                if (inc.Officer != null || Elapsed < inc.RetryAt) continue;
                CrewMember best = null;
                float bd = float.MaxValue;
                foreach (CrewMember c in Crew)
                {
                    if (!IsSecurity(c) || c.IsPlayer || !c.CanAct || c == inc.Perp || c.Obj.Incident != null) continue;
                    float d = (c.Position - inc.LastSeen).sqrMagnitude;
                    if (d < bd) { bd = d; best = c; }
                }
                if (best == null) continue;
                inc.Officer = best;
                AssignIncident(best, inc);
            }
            Incidents.RemoveAll(i => i.Resolved && Elapsed > 0f && Incidents.Count > 40);
            if (PlayerDemand != null && Elapsed > PlayerDemand.Deadline) PlayerRespond(false);
        }

        // ------------------------------------------------------------ combat

        public bool ArrestJustified(CrewMember officer, CrewMember target)
        {
            if (!IsSecurity(officer)) return false;
            SecurityRecord r = RecordOf(target);
            return r.Warrant || Alert != AlertLevel.Green || r.Status == WantedStatus.Wanted;
        }

        public bool Cuff(CrewMember officer, CrewMember target)
        {
            if (target.Cuffed || (officer.Position - target.Position).magnitude > 1.6f || !Adjacent(officer, target.Position)) return false;
            if (target.CanAct && !target.Lying && target.GrabbedBy != officer && Random01 < 0.5f) return false;   // a standing, free person twists away
            ItemEntity cuffs = officer.FindItem(d => d.kind == "cuffs");
            if (cuffs == null && !officer.IsSilicon) return false;
            target.Cuffed = true;
            target.Velocity = Vector2.zero;
            RecordOf(target).Status = WantedStatus.Detained;
            if (!IsSecurity(officer)) ReportCrime(officer, CrimeKind.Assault, "надел наручники на " + target.Name, 2);
            return true;
        }

        /// <summary>Someone puts the handcuffs from their hand on a person (after a 3 s action in the UI).</summary>
        public bool CuffBy(CrewMember c, CrewMember t)
        {
            ItemEntity cuffs = c.HeldItem;
            if (t.Cuffed || cuffs == null || cuffs.Def.kind != "cuffs" || (c.Position - t.Position).magnitude > 1.8f) return false;
            Destroy(cuffs);   // the cuffs are now on the wrists
            t.Cuffed = true;
            Sfx("handcuffs", t.Position);
            t.Velocity = Vector2.zero;
            ReleaseGrab(c);
            if (!t.IsPlayer) { Finish(t); t.Activity = CrewActivity.Detained; t.ActivityText = "в наручниках"; }
            RecordOf(t).Status = WantedStatus.Detained;
            if (!ArrestJustified(c, t)) ReportCrime(c, CrimeKind.Assault, "незаконное задержание " + t.Name, 2);
            return true;
        }

        public void StartEscort(CrewMember officer, CrewMember target)
        {
            if (!target.Cuffed) return;
            target.EscortedBy = officer;
        }

        public void Incarcerate(CrewMember target) { Incarcerate(target, null); }

        /// <summary>Locks the prisoner in a brig cell; its timer console counts the sentence and opens the door at the end.</summary>
        public void Incarcerate(CrewMember target, BrigCell cell)
        {
            SecurityRecord r = RecordOf(target);
            int severity = 1;
            foreach (CrimeEntry e in r.Crimes) severity = Mathf.Max(severity, e.Severity);
            target.EscortedBy = null;
            target.Cuffed = false;   // cuffs come off inside the cell
            target.BrigTimer = 45f * severity;
            if (cell != null && cell.Floor.Count > 0)
            {
                cell.Prisoner = target;
                Int2 spot = cell.Spot;
                foreach (Int2 f in cell.Floor) if (!Crew.Exists(o => o != target && o.Cell == f)) { spot = f; break; }
                target.Position = new Vector2(spot.x + 0.5f, spot.y + 0.5f);
            }
            r.Status = WantedStatus.Incarcerated;
            r.Warrant = false;
            foreach (SecurityIncident i in Incidents) if (i.Perp == target) i.Resolved = true;
            if (!target.IsPlayer)
            {
                target.Obj = new Objective { Kind = ObjKind.Wait, Timer = target.BrigTimer, Text = "в камере брига" };
                target.Activity = CrewActivity.Detained;
                target.ActivityText = "в камере брига";
            }
            else Notice("Вы в камере брига. Срок: " + Mathf.CeilToInt(target.BrigTimer) + " с.");
        }

        void Release(CrewMember c)
        {
            c.BrigTimer = 0f;
            c.Cuffed = false;
            c.EscortedBy = null;
            SecurityRecord r = RecordOf(c);
            r.Status = WantedStatus.Released;
            CrewMember warden = Crew.Find(x => !x.Dead && (x.Job != null && (x.Job.id == "warden" || x.Job.id == "hos")) && !x.IsPlayer);
            if (warden != null) TransmitDept(warden, c.Name + " отбыл срок и освобождён.");
            else Notice(c.Name + " освобождён из брига.");
            if (!c.IsPlayer) { c.Obj = new Objective(); c.Activity = CrewActivity.Idle; }
            c.Boredom = 0f;
            c.MischiefCooldown = 300f;
        }

        public void SetStatus(CrewMember target, WantedStatus s, bool warrant, CrewMember by)
        {
            SecurityRecord r = RecordOf(target);
            r.Status = s;
            r.Warrant = warrant;
            if (warrant && by != null) Transmit(by, "Безопасность", CrewCatalog.Department("security").Color, "Выдан ордер на арест: " + target.Name + ".");
            if (s == WantedStatus.Wanted && !Incidents.Exists(i => !i.Resolved && i.Perp == target))
            {
                SecurityIncident inc = new SecurityIncident();
                inc.Id = nextIncident++;
                inc.Perp = target;
                inc.Crime = r.Crimes.Count > 0 ? r.Crimes[r.Crimes.Count - 1] : new CrimeEntry { Kind = CrimeKind.Hooliganism, Text = "по решению СБ", Severity = 1, Time = TimeText };
                inc.LastSeen = target.Position;
                inc.Refused = true;
                Incidents.Add(inc);
            }
        }

        /// <summary>Player answers an officer's warning.</summary>
        public void PlayerRespond(bool comply)
        {
            Demand d = PlayerDemand;
            PlayerDemand = null;
            if (d == null) return;
            if (comply)
            {
                Say(Player, "Хорошо, хорошо. Больше не буду.");
                RecordOf(Player).Warnings++;
                d.Incident.Resolved = true;
                Say(d.Officer, Line("officer_ok", d.Officer, Player));
                d.Officer.Obj = new Objective();
            }
            else
            {
                Say(Player, "Отстань.");
                d.Incident.Refused = true;
                Say(d.Officer, Line("officer_refused", d.Officer, Player));
                d.Officer.Obj.Stage = 2;
            }
        }

        public void PlayerResist()
        {
            CrewMember p = Player;
            if (p == null || !p.Cuffed) return;
            if (Random01 < 0.2f)
            {
                p.Cuffed = false;
                p.EscortedBy = null;
                Notice("Вы вырвались из наручников!");
                ReportCrime(p, CrimeKind.ResistingArrest, "вырвался из наручников", 2);
            }
            else Notice("Не получилось освободиться.");
        }

        void CheckTrespass(CrewMember c, Vector2 pos) { }

        void OnDeath(CrewMember c)
        {
            if (c.LastAttacker != null && Elapsed - c.LastAttackTime < 15f && !c.LastAttacker.Dead)
            {
                ReportCrime(c.LastAttacker, CrimeKind.Murder, "убийство " + c.Name, 3);
                if (Alert == AlertLevel.Green) SetAlert(AlertLevel.Blue, null);
            }
            CreateTask(TaskKind.Medical, "medical", c.Cell, c, "датчик костюма: " + c.Name + " без признаков жизни", 3);
        }

        public bool IsWanted(CrewMember c)
        {
            SecurityRecord r = RecordOf(c);
            return r.Status == WantedStatus.Wanted || r.Warrant;
        }
    }
}
