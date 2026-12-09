using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>An implant inside someone (BM /obj/item/implant).</summary>
    public class ImplantState
    {
        public string Type;
        public ReagentHolder Chem;      // chem implant: up to 50 u
        public string Trigger;          // adrenaline implant: the emote that fires it (SierraBay12 adrenalin.dm)
        public int Uses;
        public float ImplantedAt;
    }

    /// <summary>
    /// Implants of BM (code/game/objects/items/implants): an implanter loaded with an implant puts it into someone —
    /// at once into yourself, after 5 s into another (do_mob 50); an implant case's implant goes into an empty implanter
    /// (implantcase attackby implanter), and a chem implant case takes up to 50 u from a syringe or beaker. Every implant
    /// of a type is one per body (implant(): no allow_multiple). Tracking implants show on the prisoner management
    /// console with where their bearer is (and keep working 10 min after death); chem implants release 1, 5 or 10 u
    /// from it, and all of it on death (deathgasp). The console needs brig access (ACCESS_BRIG 2).
    /// </summary>
    public partial class StationSim
    {
        public const int AccessBrig = 2;
        public const float ChemImplantVolume = 50f, ImplantDelay = 5f, TrackingPostmortem = 600f;

        static readonly Dictionary<string, string> ImplantNamesRu = new Dictionary<string, string>
        {
            { "/obj/item/implant/tracking", "следящий имплант" }, { "/obj/item/implant/chem", "химический имплант" },
            { "/obj/item/implant/mindshield", "щит разума" }, { "/obj/item/implant/fake_mindshield", "щит разума (поддельный)" },
            { "/obj/item/implant/exile", "имплант изгнания" }, { "/obj/item/implant/freedom", "имплант свободы" },
            { "/obj/item/implant/adrenalin", "адреналиновый имплант" }, { "/obj/item/implant/radio", "имплант рации" },
            { "/obj/item/implant/explosive", "взрывной имплант" }, { "/obj/item/implant/gps", "GPS-имплант" },
        };

        public static string ImplantName(string type)
        {
            if (string.IsNullOrEmpty(type)) return "пусто";
            string n;
            if (ImplantNamesRu.TryGetValue(type, out n)) return n;
            foreach (KeyValuePair<string, string> kv in ImplantNamesRu) if (type.StartsWith(kv.Key + "/")) return kv.Value;
            return "имплант (" + type.Substring(type.LastIndexOf('/') + 1) + ")";
        }

        public static bool IsImplanter(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/implanter"); }
        public static bool IsImplantCase(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/implantcase"); }

        /// <summary>The implant an implanter or case holds now (its imp_type until it is used or moved).</summary>
        public string ImplantIn(ItemEntity e)
        {
            if (e == null || !(IsImplanter(e.Def) || IsImplantCase(e.Def))) return null;
            if (e.ImplantSlot == null)
            {
                string imp = "";
                foreach (ImplantHolderDef h in Gear.implants) if (h.type == e.Def.type) { imp = h.implant; break; }
                e.ImplantSlot = "#" + imp;          // "#" marks the slot as initialised; "#" alone is empty
            }
            return e.ImplantSlot.Length > 1 ? e.ImplantSlot.Substring(1) : "";
        }

        void SetImplantIn(ItemEntity e, string type) { e.ImplantSlot = "#" + (type ?? ""); }

        public bool HasImplant(CrewMember c, string type)
        {
            foreach (ImplantState i in c.Implants) if (i.Type == type || i.Type.StartsWith(type + "/")) return true;
            return false;
        }

        /// <summary>implanter/attack + implant/implant(): the implant goes in, one of a type per body.</summary>
        public string Implant(CrewMember user, CrewMember target, ItemEntity implanter)
        {
            string imp = ImplantIn(implanter);
            if (string.IsNullOrEmpty(imp)) return "Имплантер пуст.";
            if (target.IsSilicon) return "Не удалось имплантировать " + target.FirstName + ".";
            foreach (ImplantState i in target.Implants) if (i.Type == imp) return "Не удалось имплантировать " + target.FirstName + ": такой имплант уже есть.";
            ImplantState s = new ImplantState { Type = imp, ImplantedAt = Elapsed };
            if (imp.StartsWith("/obj/item/implant/chem"))
            {
                s.Chem = new ReagentHolder(ChemImplantVolume);
                if (implanter.Chem != null && implanter.Chem.Total > 0f) implanter.Chem.TransferTo(s.Chem, implanter.Chem.Total);
            }
            if (imp.StartsWith("/obj/item/implant/adrenalin"))
            {
                // SierraBay12: 1-5 uses, set off by an emote of the bearer's choosing (here drawn from Sierra's list)
                string[] trig = { "nod", "shrug", "smile", "smirk", "blush", "sigh", "squint", "eyeroll" };
                s.Trigger = trig[rng.Next(trig.Length)];
                s.Uses = 1 + rng.Next(5);
                if (target.IsPlayer) Notice("Адреналиновый имплант срабатывает от эмоции *" + s.Trigger + " (зарядов: " + s.Uses + ").");
            }
            target.Implants.Add(s);
            SetImplantIn(implanter, "");
            return user == target ? "Вы имплантировали себя: " + ImplantName(imp) + "." : user.FirstName + " имплантирует " + target.FirstName + ": " + ImplantName(imp) + ".";
        }

        public static float ImplantSeconds(CrewMember user, CrewMember target) { return user == target ? 0f : ImplantDelay; }

        /// <summary>Z with an implanter and a case in the hands: the case's implant goes into the empty implanter (or back);
        /// a syringe or beaker fills a chem implant case.</summary>
        public string ImplantHandsUse(CrewMember c, ItemEntity held, ItemEntity other)
        {
            if (held == null || other == null) return null;
            ItemEntity implanter = IsImplanter(held.Def) ? held : IsImplanter(other.Def) ? other : null;
            ItemEntity box = IsImplantCase(held.Def) ? held : IsImplantCase(other.Def) ? other : null;
            if (implanter != null && box != null)
            {
                string a = ImplantIn(implanter), b = ImplantIn(box);
                if (a.Length == 0 && b.Length > 0)
                {
                    SetImplantIn(implanter, b); SetImplantIn(box, "");
                    if (box.Chem != null && box.Chem.Total > 0f) { implanter.Chem = new ReagentHolder(ChemImplantVolume); box.Chem.TransferTo(implanter.Chem, box.Chem.Total); }
                    return "Имплант заряжен в имплантер: " + ImplantName(b) + ".";
                }
                if (a.Length > 0 && b.Length == 0)
                {
                    SetImplantIn(box, a); SetImplantIn(implanter, "");
                    if (implanter.Chem != null && implanter.Chem.Total > 0f) { box.Chem = new ReagentHolder(ChemImplantVolume); implanter.Chem.TransferTo(box.Chem, implanter.Chem.Total); }
                    return "Имплант убран в кейс.";
                }
                return a.Length > 0 ? "И имплантер, и кейс заняты." : "Оба пусты.";
            }
            ItemEntity container = held.Def.volume > 0f && held.Chem != null ? held : other.Def.volume > 0f && other.Chem != null ? other : null;
            ItemEntity chemCase = box != null && ImplantIn(box).StartsWith("/obj/item/implant/chem") ? box : null;
            if (container != null && chemCase != null && container != chemCase)
            {
                if (chemCase.Chem == null) chemCase.Chem = new ReagentHolder(ChemImplantVolume);
                float moved = container.Chem.TransferTo(chemCase.Chem, Mathf.Min(container.Def.transfer > 0f ? container.Def.transfer : 5f, ChemImplantVolume - chemCase.Chem.Total));
                return moved > 0f ? "Вы заливаете " + Mathf.RoundToInt(moved) + " ед. в химический имплант (" + Mathf.RoundToInt(chemCase.Chem.Total) + "/50)." : "Нечего заливать или имплант полон.";
            }
            return null;
        }

        // ------------------------------------------------------------ prisoner management console

        public bool CanUsePrisonerConsole(CrewMember c) { return GodMode || c.Access.Has(AccessBrig); }

        public struct TrackedImplant { public CrewMember Who; public ImplantState Implant; }

        public List<TrackedImplant> TrackedImplants(string kind)
        {
            List<TrackedImplant> list = new List<TrackedImplant>();
            foreach (CrewMember c in Crew)
                foreach (ImplantState i in c.Implants)
                {
                    if (!i.Type.StartsWith(kind)) continue;
                    if (kind == "/obj/item/implant/tracking" && c.Dead && c.DeathTime >= 0f && Elapsed - c.DeathTime > TrackingPostmortem) continue;
                    list.Add(new TrackedImplant { Who = c, Implant = i });
                }
            return list;
        }

        /// <summary>implant/chem activate(n): n units into the bloodstream.</summary>
        public string ChemImplantInject(CrewMember user, CrewMember target, ImplantState imp, float amount)
        {
            if (!CanUsePrisonerConsole(user)) return "Доступ запрещён.";
            if (imp == null || imp.Chem == null || imp.Chem.Total <= 0f) return "Имплант пуст.";
            float moved = InjectFrom(imp.Chem, target, Mathf.Min(amount, imp.Chem.Total));
            Notice(target.FirstName + " чувствует укол изнутри.", target);
            return "Введено " + Mathf.RoundToInt(moved) + " ед.";
        }

        /// <summary>Deathgasp: a chem implant empties itself into a body that has just died.</summary>
        void ChemImplantsOnDeath(CrewMember c)
        {
            foreach (ImplantState i in c.Implants)
                if (i.Chem != null && i.Chem.Total > 0f) InjectFrom(i.Chem, c, i.Chem.Total);
        }

        /// <summary>"Message holder": a voice in the head of the tracked person.</summary>
        public string PrisonerMessage(CrewMember user, CrewMember target, string text)
        {
            if (!CanUsePrisonerConsole(user)) return "Доступ запрещён.";
            if (string.IsNullOrEmpty(text)) return null;
            if (target.IsPlayer) Notice("Вы слышите голос в голове: «" + text + "»");
            return "Сообщение отправлено " + target.FirstName + ".";
        }
    }
}
