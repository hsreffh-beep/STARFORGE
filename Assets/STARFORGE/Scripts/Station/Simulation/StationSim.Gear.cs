using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class DoorRemoteDef { public string type, department; public bool all; public int[] access = new int[0]; public string[] domain = new string[0]; }
    [Serializable] public class GpsDef { public string type, tag; }
    [Serializable] public class GearFile { public DoorRemoteDef[] remotes = new DoorRemoteDef[0]; public string[] restricted = new string[0]; public GpsDef[] gps = new GpsDef[0]; public ImplantHolderDef[] implants = new ImplantHolderDef[0]; public TankDef[] tanks = new TankDef[0]; }
    [Serializable] public class ImplantHolderDef { public string type, implant; }

    /// <summary>
    /// Handheld gear from the tg wiki's object lists, after BM (Tools/import_gear.py → Data/gear.json):
    ///  • health analyzer (scanners.dm healthscan): overall status, damage by kind, limbs, organs, temperature, time of
    ///    death and whether a defibrillator can still help, bleeding, blood level and type; the advanced one lists
    ///    the reagents in the blood;
    ///  • door remotes of the heads (control_wand.dm): in hand they switch open / bolts / emergency access; pointed at
    ///    an airlock in sight they work it when the door's access is within the remote's region (plus its extra
    ///    access), except the bridge, security and the AI's rooms outside the remote's own domain; no power, no effect;
    ///  • GPS (gps.dm): its tag and position, and every other GPS signal with its area and distance;
    ///  • crew pinpointer (pinpointer.dm): switches on to the next person in a jumpsuit (suit sensors) and points the way.
    /// </summary>
    public partial class StationSim
    {
        public const int RemoteOpen = 0, RemoteBolt = 1, RemoteEmergency = 2;
        static readonly string[] RemoteModes = { "открыть", "болты", "аварийный доступ" };

        GearFile gear;
        GearFile Gear
        {
            get
            {
                if (gear == null) { TextAsset t = Resources.Load<TextAsset>("Data/gear"); gear = t != null ? JsonUtility.FromJson<GearFile>(t.text) : new GearFile(); }
                return gear;
            }
        }

        public static bool IsHealthAnalyzer(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/healthanalyzer"); }
        public static bool IsDoorRemote(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/door_remote"); }
        public static bool IsGps(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/gps"); }
        public static bool IsCrewPinpointer(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/pinpointer/crew"); }

        /// <summary>The handheld gear's attack_self; null when the item is none of it.</summary>
        string GearInHand(CrewMember c, ItemEntity e)
        {
            if (IsDoorRemote(e.Def))
            {
                e.Mode = (e.Mode + 1) % 3;
                Sfx("button", c.Position);
                return e.Def.name + ": режим — " + RemoteModes[e.Mode] + ".";
            }
            if (IsGps(e.Def)) return GpsReadout(c, e);
            if (IsCrewPinpointer(e.Def)) return TogglePinpointer(c, e);
            if (IsHealthAnalyzer(e.Def)) return HealthScan(c, c, e);
            return null;
        }

        // ------------------------------------------------------------ health analyzer

        /// <summary>BM healthscan, as text.</summary>
        public string HealthScan(CrewMember user, CrewMember t, ItemEntity scanner)
        {
            if (t.IsSilicon) return "Анализатор не читает синтетиков.";
            bool advanced = scanner != null && scanner.Def.type.Contains("/advanced");
            StringBuilder s = new StringBuilder();
            float health = 100f - t.Damage;
            string status = t.Dead ? "<b>МЁРТВ</b>" : t.Critical ? "критическое (" + Mathf.RoundToInt(health) + " %)" : Mathf.RoundToInt(health) + " % здоровья";
            s.Append("Результаты анализа субъекта — <b>" + VisibleName(t) + "</b>: " + status + ".");
            s.Append("\nТипы повреждений: травмы " + Mathf.RoundToInt(t.Brute) + " · ожоги " + Mathf.RoundToInt(t.Burn) + " · токсины " + Mathf.RoundToInt(t.Tox) + " · удушье " + Mathf.RoundToInt(t.Oxy) + ".");
            if (t.Brute > 0f) s.Append("\n" + UITheme.Colored("Обнаружены " + (t.Brute > 50f ? "серьёзные" : "незначительные") + " травмы.", UITheme.Amber));
            if (t.Burn > 0f) s.Append("\n" + UITheme.Colored("Обнаружены " + (t.Burn > 50f ? "серьёзные" : "незначительные") + " ожоги.", UITheme.Amber));
            if (t.Oxy > 0f) s.Append("\n" + UITheme.Colored("Обнаружено " + (t.Oxy > 50f ? "серьёзное" : "незначительное") + " кислородное голодание.", UITheme.Amber));
            if (t.Tox > 0f) s.Append("\n" + UITheme.Colored("Обнаружено " + (t.Tox > 50f ? "серьёзное" : "незначительное") + " отравление.", UITheme.Amber));
            if (t.StaminaLoss > 0f) s.Append("\nСубъект имеет признаки усталости: " + Mathf.RoundToInt(t.StaminaLoss) + " %.");
            s.Append("\nПульс: " + (HasPulse(t) ? t.Bpm + " уд/мин" : UITheme.Colored("нет", UITheme.Red)) + ", ритм: " + (t.Rhythm == RhythmNsr ? t.Rhythm : UITheme.Colored(t.Rhythm, UITheme.Amber)) + ".");
            // mode 1: every damaged limb
            for (int z = 0; z < 6; z++)
            {
                if (t.LimbMissing[z]) s.Append("\n" + UITheme.Colored(LimbNames[z] + ": отсутствует.", UITheme.Red));
                else if (t.Limb[z] >= 1f) s.Append("\n" + LimbNames[z] + ": " + Mathf.RoundToInt(t.Limb[z]) + (t.Bleed[z] > 0f ? ", кровотечение (" + BleedLevel(t.Bleed[z]) + ")" : "") + ".");
            }
            if (t.Diseases.Count > 0) s.Append("\n" + UITheme.Colored(DescribeDiseases(t), UITheme.Amber));
            if (t.Appendicitis > 0) s.Append("\n" + UITheme.Colored("Обнаружен аппендицит, стадия " + t.Appendicitis + " из 3: нужна операция.", UITheme.Amber));
            if (t.Deaf > 0f) s.Append("\nСубъект временно оглох.");
            for (int o = 0; o < OrganNames.Length; o++)
            {
                if (t.OrganMissing[o]) { s.Append("\n" + UITheme.Colored("У субъекта отсутствует орган: " + OrganNames[o] + "!", UITheme.Red)); continue; }
                if (t.Organ[o] >= 100f) s.Append("\n" + UITheme.Colored(OrganNames[o] + ": отказ.", UITheme.Red));
                else if (t.Organ[o] >= 50f) s.Append("\n" + UITheme.Colored(OrganNames[o] + ": тяжёлые повреждения.", UITheme.Amber));
                else if (t.Organ[o] >= 10f) s.Append("\n" + OrganNames[o] + ": лёгкие повреждения.");
            }
            if (t.HasFracture) s.Append("\n" + UITheme.Colored("Внимание: обнаружен перелом.", UITheme.Amber));
            s.Append("\nТемпература тела: " + (t.BodyTemp - 273.15f).ToString("0.0") + " °C.");
            if (t.Dead && t.DeathTime >= 0f)
            {
                float ago = Elapsed - t.DeathTime;
                bool defib = !t.OrganMissing[Brain] && t.Organ[Brain] < 100f;
                s.Append("\n" + UITheme.Colored("Субъект умер " + Mathf.RoundToInt(ago / 60f) + " мин. назад" + (defib ? (HeartStopped(t) ? ", требуется вмешательство в сердце для дефибрилляции." : ", дефибрилляция ещё возможна!") : "."), UITheme.Red));
            }
            if (t.BleedTotal > 0f) s.Append("\n" + UITheme.Colored("У субъекта кровотечение!", UITheme.Red));
            float vol = t.BloodVolume, pct = Mathf.Round(vol / BloodNormal * 100f);
            string integ = t.IntegratingBlood > 0f ? ", и ещё поступает " + Mathf.RoundToInt(t.IntegratingBlood / BloodNormal * 100f) + " %, " + Mathf.RoundToInt(t.IntegratingBlood) + " cl" : "";
            float scanned = vol + t.IntegratingBlood;
            if (scanned <= 336f) s.Append("\n" + UITheme.Colored("КРИТИЧЕСКИЙ УРОВЕНЬ крови " + pct + " %, " + Mathf.RoundToInt(vol) + " cl" + integ + ".", UITheme.Red) + " Группа: " + t.BloodType);
            else if (scanned <= BloodSafe) s.Append("\n" + UITheme.Colored("НИЗКИЙ УРОВЕНЬ крови " + pct + " %, " + Mathf.RoundToInt(vol) + " cl" + integ + ".", UITheme.Amber) + " Группа: " + t.BloodType);
            else s.Append("\nУровень крови " + pct + " %, " + Mathf.RoundToInt(vol) + " cl" + integ + ". Группа: " + t.BloodType);
            if (advanced && t.Chem != null && t.Chem.List.Count > 0)
            {
                s.Append("\nВ крови:");
                foreach (ReagentAmount a in t.Chem.List) { ReagentDef d = Chem.Get(a.id); s.Append(" " + (d != null ? d.name : a.id) + " " + a.amount.ToString("0.#") + " ед.;"); }
            }
            if (user != null) Sfx("button", user.Position);
            return s.ToString();
        }

        // ------------------------------------------------------------ door remotes

        DoorRemoteDef RemoteOf(ItemDef d)
        {
            DoorRemoteDef best = null;
            foreach (DoorRemoteDef r in Gear.remotes) if (d.type.StartsWith(r.type) && (best == null || r.type.Length > best.type.Length)) best = r;
            return best;
        }

        static bool AreaUnder(string area, string root) { return area == root || area.StartsWith(root + "/"); }

        /// <summary>control_wand.dm interact_remote on an airlock.</summary>
        public string DoorRemote(CrewMember c, ItemEntity e, DoorState d)
        {
            DoorRemoteDef r = RemoteOf(e.Def);
            if (r == null || d == null) return null;
            Vector2 at = new Vector2(d.Info.x + 0.5f, d.Info.y + 0.5f);
            if (!CanSee(c.Position, at, 8f)) return "Шлюз вне поля зрения.";
            Sfx("button", c.Position);
            if (d.ButtonOnly) return "Пульт не управляет этой дверью.";
            bool allowed = r.all || d.Public || new AccessSet(r.access).Allows(d.Info);
            StationArea area = Map.AreaAt(d.Info.x, d.Info.y);
            string ap = area != null ? area.path : "";
            if (allowed && !r.all)
            {
                bool restricted = false, mine = false;
                foreach (string ra in Gear.restricted) if (AreaUnder(ap, ra)) restricted = true;
                foreach (string dm in r.domain) if (AreaUnder(ap, dm)) mine = true;
                if (restricted && !mine) allowed = false;
            }
            if (!allowed) { DenyAt(d); return "Нет доступа!"; }
            if (d.Unpowered || !DoorPowered(d)) return e.Mode == RemoteOpen ? "Не поддаётся!" : "Ничего не происходит!";
            switch (e.Mode)
            {
                case RemoteOpen:
                    if (d.Bolted || d.Welded) return "Не поддаётся!";
                    d.Open = !d.Open;
                    d.CloseTimer = d.Open ? 5f : 0f;
                    return d.Open ? "Шлюз открыт." : "Шлюз закрыт.";
                case RemoteBolt:
                    d.Bolted = !d.Bolted;
                    Sfx(d.Bolted ? "bolts_down" : "bolts_up", at);
                    return d.Bolted ? "Болты опущены." : "Болты подняты.";
                default:
                    d.EmergencyAccess = !d.EmergencyAccess;
                    return d.EmergencyAccess ? "Аварийный доступ включён: шлюз открывается всем." : "Аварийный доступ выключен.";
            }
        }

        // ------------------------------------------------------------ GPS

        string GpsTag(ItemEntity e)
        {
            foreach (GpsDef g in Gear.gps) if (g.type == e.Def.type) return g.tag;
            return "COM0";
        }

        public Vector2 ItemWorldPos(ItemEntity e)
        {
            for (int k = 0; k < 8 && e != null; k++)
            {
                if (e.Holder != null) return e.Holder.Position;
                if (e.EmbeddedIn != null) return e.EmbeddedIn.Position;
                if (e.Container != null) return e.Container.Center;
                if (e.InItem != null) { e = e.InItem; continue; }
                return e.Pos;
            }
            return Vector2.zero;
        }

        static string Bearing(Vector2 d)
        {
            if (d.magnitude < 0.75f) return "здесь";
            float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            string[] n = { "восток", "северо-восток", "север", "северо-запад", "запад", "юго-запад", "юг", "юго-восток" };
            int i = Mathf.RoundToInt(((a % 360f) + 360f) % 360f / 45f) % 8;
            return Mathf.RoundToInt(d.magnitude) + " м на " + n[i];
        }

        string GpsReadout(CrewMember c, ItemEntity e)
        {
            Vector2 me = ItemWorldPos(e);
            StationArea a = Map.AreaAt((int)me.x, (int)me.y);
            StringBuilder s = new StringBuilder(GpsTag(e) + ": " + (a != null ? a.name : "космос") + " (" + (int)me.x + ", " + (int)me.y + ").");
            int n = 0;
            List<ItemEntity> signals = Items.FindAll(o => o != e && IsGps(o.Def));
            signals.Sort((x1, x2) => (ItemWorldPos(x1) - me).sqrMagnitude.CompareTo((ItemWorldPos(x2) - me).sqrMagnitude));   // the nearest first
            foreach (ItemEntity o in signals)
            {
                Vector2 p = ItemWorldPos(o);
                StationArea oa = Map.AreaAt((int)p.x, (int)p.y);
                s.Append("\n" + GpsTag(o) + ": " + (oa != null ? oa.name : "космос") + " (" + (int)p.x + ", " + (int)p.y + "), " + Bearing(p - me) + ".");
                if (++n >= 12) break;
            }
            if (n == 0) s.Append("\nДругих сигналов нет.");
            Sfx("button", c.Position);
            return s.ToString();
        }

        // ------------------------------------------------------------ crew pinpointer

        bool Trackable(CrewMember t)
        {
            ItemEntity u;
            return !t.IsSilicon && t.Worn.TryGetValue("uniform", out u) && u != null;
        }

        string TogglePinpointer(CrewMember c, ItemEntity e)
        {
            Sfx("screwdriver", c.Position);
            if (e.On) { e.On = false; return "Вы выключаете пинпоинтер."; }
            List<CrewMember> list = Crew.FindAll(t => t != c && Trackable(t));
            if (list.Count == 0) return "Пинпоинтер не находит сигналов.";
            int at = list.FindIndex(t => t.Id == e.SigCode);
            CrewMember next = list[(at + 1) % list.Count];
            e.SigCode = next.Id;
            e.On = true;
            return "Пинпоинтер наведён: " + PinName(next) + " — " + Bearing(next.Position - c.Position) + ".";
        }

        string PinName(CrewMember t) { ItemEntity id = t.IdCard; return id != null && !string.IsNullOrEmpty(id.Registered) ? id.Registered : "Неизвестный"; }

        /// <summary>What a switched-on crew pinpointer shows (examine / HUD).</summary>
        public string PinpointerReadout(CrewMember c, ItemEntity e)
        {
            if (!e.On) return null;
            CrewMember t = Crew.Find(x => x.Id == e.SigCode);
            if (t == null || !Trackable(t)) { e.On = false; return "Пинпоинтер потерял сигнал."; }
            return PinName(t) + ": " + Bearing(t.Position - c.Position) + (t.Dead ? ", сигнал жизни отсутствует" : t.Critical ? ", состояние критическое" : "") + ".";
        }
    }
}
