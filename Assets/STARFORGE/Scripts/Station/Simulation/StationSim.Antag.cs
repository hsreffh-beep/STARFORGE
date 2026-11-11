using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class StealTarget { public string id, name, item; public string[] alt = new string[0], exclude = new string[0]; public float difficulty; }
    [Serializable] public class UplinkItem { public string id, name, desc, item, category; public int cost; public string[] roles = new string[0]; public int stock = -1; }
    [Serializable] class AntagFile { public StealTarget[] steal = new StealTarget[0]; public UplinkItem[] uplink = new UplinkItem[0]; }

    /// <summary>BM traitor data (Tools/import_antag.py): steal targets and the InteQ uplink.</summary>
    public static class Antags
    {
        static AntagFile data;
        static AntagFile Data
        {
            get
            {
                if (data != null) return data;
                TextAsset t = Resources.Load<TextAsset>("Data/antag");
                data = t != null ? JsonUtility.FromJson<AntagFile>(t.text) : new AntagFile();
                return data;
            }
        }
        public static StealTarget[] Steal { get { return Data.steal; } }
        public static UplinkItem[] Uplink { get { return Data.uplink; } }
    }

    public class AntagObjective
    {
        public string Kind;          // assassinate, assassinate_once, steal, download, escape
        public CrewMember Target;
        public StealTarget Steal;
        public float Amount, Progress;
        public string Text;
        public bool Done, Announced;
    }

    public class AntagState
    {
        public string Role = "traitor";
        public int TC = 20;          // BM uplink starts with 20 telecrystals
        public readonly List<AntagObjective> Objectives = new List<AntagObjective>();
        public readonly List<string> Bought = new List<string>();
        public BloodsuckerState Vamp;   // Role "bloodsucker" (BM antagonists/bloodsucker)
    }

    /// <summary>
    /// Traitors after BM (antagonists/traitor, traitor_class/human): objectives forged like forge_single_objective —
    /// assassinate (or "kill once") at the assassin chance, otherwise steal a high-value item (download research 15 %),
    /// always "escape alive"; 20 telecrystals for the InteQ uplink. Bot traitors work their objectives between their
    /// normal jobs: they buy a weapon, wait until the victim is alone, steal when nobody looks, and security reacts
    /// to whatever witnesses report.
    /// </summary>
    public partial class StationSim
    {
        public const int TraitorObjectives = 2;   // config traitor_objectives_amount
        bool antagsRolled;
        public int PlayerAntagMode = 1;           // 0 never, 1 sometimes, 2 always (settings)

        public AntagObjective MakeObjective(CrewMember c, string kind)
        {
            AntagObjective o = new AntagObjective { Kind = kind };
            List<CrewMember> others = Crew.FindAll(x => x != c && !x.Dead && !x.IsSilicon && x.Antag == null);
            switch (kind)
            {
                case "assassinate":
                case "assassinate_once":
                    if (others.Count == 0) return null;
                    o.Target = others[rng.Next(others.Count)];
                    o.Text = kind == "assassinate" ? "Убейте " + o.Target.Name + ", " + o.Target.JobName.ToLower() + "." : "Убейте " + o.Target.Name + " (" + o.Target.JobName.ToLower() + ") хотя бы раз.";
                    break;
                case "steal":
                {
                    List<StealTarget> ok = new List<StealTarget>();
                    foreach (StealTarget s in Antags.Steal)
                        if (c.Job == null || Array.IndexOf(s.exclude, c.Job.title) < 0) ok.Add(s);
                    if (ok.Count == 0) return null;
                    o.Steal = ok[rng.Next(ok.Count)];
                    o.Text = "Украдите " + o.Steal.name + ".";
                    break;
                }
                case "download":
                    o.Amount = 6 + rng.Next(6);
                    o.Text = "Скачайте " + o.Amount + " технологий с консоли РНД.";
                    break;
                default:
                    o.Kind = "escape";
                    o.Text = "Доживите до конца смены и улетите на эвакуационном шаттле.";
                    break;
            }
            return o;
        }

        /// <summary>BM traitor_class/human forge_objectives.</summary>
        public AntagState MakeTraitor(CrewMember c)
        {
            AntagState a = new AntagState();
            c.Antag = a;
            for (int i = 0, tries = 0; i < TraitorObjectives && tries < 50; tries++)
            {
                string kind = Random01 < 0.35f ? (Random01 < 0.5f ? "assassinate" : "assassinate_once") : (Random01 < 0.15f ? "download" : "steal");
                AntagObjective o = MakeObjective(c, kind);
                if (o == null || a.Objectives.Exists(x => x.Kind == o.Kind && x.Target == o.Target && x.Steal == o.Steal)) continue;
                a.Objectives.Add(o);
                i++;
            }
            a.Objectives.Add(MakeObjective(c, "escape"));
            if (c.IsPlayer)
            {
                Notice("<b>Вы — агент InteQ.</b> Ваши задания (окно InteQ на верхней панели или консоль: objectives):");
                foreach (AntagObjective o in a.Objectives) Notice("• " + o.Text);
                Sfx("bang", c.Position);
            }
            return a;
        }

        /// <summary>A minute into the shift: traitors among the crew (one per twelve), maybe the player.</summary>
        void RollAntags()
        {
            antagsRolled = true;
            if (!Threats) return;
            List<CrewMember> pool = Crew.FindAll(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Job != null && !c.Job.head && !IsSecurity(c));
            int n = Mathf.Clamp(Crew.Count / 12, 1, 4);
            for (int i = 0; i < n && pool.Count > 0; i++)
            {
                CrewMember t = pool[rng.Next(pool.Count)];
                pool.Remove(t);
                MakeTraitor(t);
            }
            // BM dynamic: the Bloodsuckers ruleset (weight 6 against the traitors' 13), CEILING(pop / 39) + 1 of them, never
            // security, heads, miners and the other protected roles.
            BloodRules br = Bloodsuckers.Rules;
            if (Random01 < br.weight / (br.weight + br.traitorWeight))
            {
                List<CrewMember> vpool = Crew.FindAll(c => !c.IsPlayer && !c.IsSilicon && !c.Dead && c.Antag == null && c.Job != null && System.Array.IndexOf(br.protectedJobs, c.Job.title) < 0);
                int vn = Mathf.Min(2, Mathf.CeilToInt(Crew.Count / (float)br.capDenominator) + br.capOffset);
                for (int i = 0; i < vn && vpool.Count > 0; i++)
                {
                    CrewMember v = vpool[rng.Next(vpool.Count)];
                    vpool.Remove(v);
                    MakeBloodsucker(v);
                }
            }
            if (Player != null && Player.Antag == null && (PlayerAntagMode == 2 || (PlayerAntagMode == 1 && Random01 < 0.2f)))
            {
                if (Random01 < br.weight / (br.weight + br.traitorWeight)) MakeBloodsucker(Player);
                else MakeTraitor(Player);
            }
        }

        public bool ObjectiveDone(CrewMember c, AntagObjective o)
        {
            switch (o.Kind)
            {
                case "assassinate": return o.Target != null && o.Target.Dead;
                case "assassinate_once": return o.Target != null && (o.Target.Dead || o.Target.DiedOnce);
                case "steal": return o.Steal != null && HoldsSteal(c, o.Steal) != null;
                case "download": return o.Progress >= o.Amount;
                case "lair": return c.Antag != null && c.Antag.Vamp != null && c.Antag.Vamp.Coffin != null && c.Antag.Vamp.Lair >= 0;
                case "heartthief":
                {
                    int hearts = 0;
                    foreach (ItemEntity e in c.AllItems()) if (e.Def.type.StartsWith("/obj/item/organ/heart")) hearts++;
                    return hearts >= o.Amount;
                }
                case "survive": return !c.Dead;
                default: return !c.Dead && (Shuttle == ShuttleState.Docked || Shuttle == ShuttleState.Left) && InArrivals(c);
            }
        }

        public ItemEntity HoldsSteal(CrewMember c, StealTarget s)
        {
            foreach (ItemEntity e in c.AllItems())
                if (e.Def.type == s.item || Array.IndexOf(s.alt, e.Def.type) >= 0) return e;
            return null;
        }

        bool InArrivals(CrewMember c)
        {
            StationArea a = Map.AreaAt(c.Cell.x, c.Cell.y);
            return a != null && (a.role == "arrivals" || a.name.ToLowerInvariant().Contains("shuttle") || a.name.ToLowerInvariant().Contains("escape"));
        }

        void TickAntagObjectives(CrewMember c)
        {
            if (c.Antag == null) return;
            foreach (AntagObjective o in c.Antag.Objectives)
            {
                bool done = ObjectiveDone(c, o);
                if (done && !o.Announced && c.IsPlayer) { o.Announced = true; Notice(UITheme.Colored("Задание InteQ выполнено: " + o.Text, UITheme.Green)); }
                o.Done = done;
            }
        }

        /// <summary>Buy from the InteQ uplink: telecrystals for the item, delivered into the hands (or at the feet).</summary>
        /// <summary>BM restricted_roles: job gear shows up only in that job's uplink.</summary>
        public static bool UplinkForJob(CrewMember c, UplinkItem u)
        {
            return u.roles == null || u.roles.Length == 0 || (c.Job != null && Array.IndexOf(u.roles, c.Job.title) >= 0);
        }

        /// <summary>BM limited_stock: how many more of this one traitor may buy (-1: no limit).</summary>
        public static int UplinkLeft(CrewMember c, UplinkItem u)
        {
            if (u.stock < 0 || c.Antag == null) return -1;
            return Mathf.Max(0, u.stock - c.Antag.Bought.FindAll(n => n == u.name).Count);
        }

        public string BuyUplink(CrewMember c, UplinkItem u)
        {
            if (c.Antag == null) return "У вас нет аплинка.";
            if (!UplinkForJob(c, u)) return "Это снаряжение только для: " + string.Join(", ", u.roles) + ".";
            if (UplinkLeft(c, u) == 0) return "Больше не продаётся.";
            if (c.Antag.TC < u.cost) return "Не хватает телекристаллов: нужно " + u.cost + ", есть " + c.Antag.TC + ".";
            ItemDef d = Content.Item(u.item);
            if (d == null) return "Этот предмет недоступен.";
            c.Antag.TC -= u.cost;
            c.Antag.Bought.Add(u.name);
            ItemEntity e = SpawnItem(d, c.Position, true);
            Give(c, e);
            Sfx("bamf", c.Position);
            return null;
        }

        // ------------------------------------------------------------ bot traitors

        /// <summary>Between their jobs, now and then a bot traitor works on an objective (ObjKind.Antag).</summary>
        bool ChooseAntag(CrewMember c)
        {
            if (Vamp(c) != null) return !c.IsPlayer && ChooseBloodsucker(c);
            if (c.Antag == null || c.IsPlayer || Random01 > 0.35f) return false;
            AntagObjective o = c.Antag.Objectives.Find(x => !x.Done && x.Kind != "escape");
            if (o == null) return false;
            Objective obj = new Objective { Kind = ObjKind.Antag, Text = "занят(а) своими делами", Timer = 90f };
            SetObjective(c, obj, CrewActivity.Working);
            c.AntagGoal = o;
            return true;
        }

        bool Witnessed(CrewMember c, CrewMember except)
        {
            foreach (CrewMember w in Crew)
            {
                if (w == c || w == except || w.Dead || !w.CanAct || w.Antag != null) continue;
                if ((w.Position - c.Position).magnitude < 7f && CanSee(w.Position, c.Position, 7f)) return true;
            }
            return false;
        }

        void TickAntag(CrewMember c, Objective obj, float dt)
        {
            AntagObjective o = c.AntagGoal;
            if (o != null && o.Kind.StartsWith("vamp_")) { TickVampGoal(c, obj, dt); return; }
            obj.Timer -= dt;
            if (o == null || o.Done || obj.Timer <= 0f) { Finish(c); return; }
            switch (o.Kind)
            {
                case "assassinate":
                case "assassinate_once":
                {
                    CrewMember t = o.Target;
                    if (t == null || t.Dead) { Finish(c); return; }
                    ItemEntity weapon = c.FindItem(d => d.force >= 10 || d.kind == "gun");
                    if (weapon == null && c.Antag.TC > 0)
                    {
                        UplinkItem best = null;
                        foreach (UplinkItem u in Antags.Uplink)
                        {
                            if (u.category != "Оружие" || u.cost > c.Antag.TC || !UplinkForJob(c, u) || UplinkLeft(c, u) == 0) continue;
                            ItemDef d = Content.Item(u.item);
                            // a blade or an energy gun works at once; a ballistic gun from the uplink may come without rounds
                            bool usable = d != null && ((d.kind != "gun" && d.force >= 15) || (d.kind == "gun" && !d.type.Contains("/ballistic") && d.force > 0));
                            if (!usable) continue;
                            ItemDef bd = best != null ? Content.Item(best.item) : null;
                            // the hardest hitter they can afford, the cheaper one of equals
                            if (best == null || d.force > bd.force || (d.force == bd.force && u.cost < best.cost)) best = u;
                        }
                        if (best != null) BuyUplink(c, best);
                        weapon = c.FindItem(d => d.force >= 10 || d.kind == "gun");
                    }
                    float dist = (t.Position - c.Position).magnitude;
                    if (dist > 1.4f)
                    {
                        if (!c.Travelling || obj.Age > 1f) { obj.Age = 0f; PathTo(c, t.Cell); }
                        obj.Age += dt;
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    c.Velocity = Vector2.zero;
                    // Only when nobody else is looking (or the victim is already down).
                    if (Witnessed(c, t) && !t.Lying) { obj.Timer -= dt * 2f; return; }
                    c.AttackCooldownAI -= dt;
                    if (c.AttackCooldownAI > 0f) return;
                    c.AttackCooldownAI = 0.9f;
                    if (weapon != null && weapon.Def.kind == "gun") { if (Fire(c, weapon, t.Position) != null) Attack(c, t, null); }   // empty or flat: fists
                    else Attack(c, t, weapon);
                    return;
                }
                case "steal":
                {
                    if (HoldsSteal(c, o.Steal) != null) { o.Done = true; Finish(c); return; }
                    ItemEntity it = null;
                    float bd = float.MaxValue;
                    foreach (ItemEntity e in Items)
                    {
                        if (e.Def.type != o.Steal.item && Array.IndexOf(o.Steal.alt, e.Def.type) < 0) continue;
                        Vector2 at = e.Holder != null ? e.Holder.Position : e.Pos;
                        float d = (at - c.Position).sqrMagnitude;
                        if (d < bd) { bd = d; it = e; }
                    }
                    if (it == null) { obj.Timer = 0f; return; }
                    if (it.Holder != null && it.Holder != c) { obj.Timer -= dt * 3f; return; }   // someone carries it: not today
                    Vector2 where = it.Pos;
                    if ((where - c.Position).magnitude > 1.3f)
                    {
                        if (!c.Travelling || obj.Age > 2f) { obj.Age = 0f; PathTo(c, Cell(where)); }
                        obj.Age += dt;
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    c.Velocity = Vector2.zero;
                    if (Witnessed(c, null)) { obj.Timer -= dt; return; }
                    if (it.Container != null) { it.Container.Contents.Remove(it); it.Container = null; AddToCell(it); }
                    if (it.InItem != null) { it.InItem.Contents.Remove(it); it.InItem = null; AddToCell(it); }
                    if (PickUp(c, it) || HoldsSteal(c, o.Steal) != null) { Sfx("rustle", c.Position); o.Done = true; Finish(c); }
                    return;
                }
                case "download":
                {
                    Machine con = NearestMachine(c, "rnd_console");
                    if (con == null) { Finish(c); return; }
                    if ((con.Center - c.Position).magnitude > 1.6f)
                    {
                        if (!c.Travelling) PathTo(c, con.Cell);
                        FollowPath(c, BotSpeed, dt);
                        return;
                    }
                    c.Velocity = Vector2.zero;
                    o.Progress += dt / 10f;   // one technology every ten seconds at the console
                    if (o.Progress >= o.Amount) { o.Done = true; Finish(c); }
                    return;
                }
            }
            Finish(c);
        }
    }
}
