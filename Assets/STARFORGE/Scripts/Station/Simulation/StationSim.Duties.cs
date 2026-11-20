using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// The work of the bar and of the heads of staff, for the crew bots.
    ///   - The bartender behind the bar serves whoever sits there: a BM cocktail (one of the ethanol drinks the reaction
    ///     table makes), mixed from the dispensers and poured into a glass. The guest gets it in hand, says thanks, pays
    ///     (into the bar's till) and drinks it sip by sip, really drinking it (StationSim.Consume: alcohol, mood, thirst).
    ///     A fight in the bar gets a shout and a call to security.
    ///   - A head of staff makes rounds of their department and has a word with whoever is at work, praising or pushing
    ///     them; every few minutes reports to the command channel with the department's real figures. The captain calls
    ///     the heads to a meeting on the bridge now and then and, on bad reports, raises the alert.
    /// </summary>
    public partial class StationSim
    {
        public int BarTill;            // credits the bar has taken
        System.Random dutyRng;
        System.Random DutyRng { get { return dutyRng ?? (dutyRng = new System.Random(Seed * 131 + 9)); } }   // its own dice: the shift's others stay as they were
        public int DrinksServed;
        float barTimer = 8f;
        readonly Dictionary<CrewMember, float> headReportAt = new Dictionary<CrewMember, float>();
        readonly Dictionary<CrewMember, float> headWordAt = new Dictionary<CrewMember, float>();
        float captainMeetingAt = 240f;
        List<string> cocktails;

        static readonly string[] Thanks = { "Спасибо!", "Вот это я понимаю.", "За здоровье станции!", "Отлично, то что нужно.", "О, прямо как я люблю." };
        static readonly string[] Praise = { "Хорошая работа, продолжай.", "Вижу, дело идёт. Молодец.", "Так держать.", "Отлично справляешься." };
        static readonly string[] Push = { "Шевелись, работа сама себя не сделает.", "Мне нужен результат к концу смены.", "Не стой столбом, займись делом.", "Где отчёт? Жду через десять минут." };

        List<string> Cocktails()
        {
            if (cocktails != null) return cocktails;
            cocktails = new List<string>();
            foreach (ReactionDef r in Chem.Reactions)
                if (r.results.Length > 0 && r.results[0].id.StartsWith("/datum/reagent/consumable/ethanol/") && !r.results[0].id.Contains("species_drink") && string.IsNullOrEmpty(r.effect))
                    cocktails.Add(r.results[0].id);
            return cocktails;
        }

        void TickDuties(float dt)
        {
            TickBar(dt);
            TickHeads(dt);
        }

        // ------------------------------------------------------------ the bar

        void TickBar(float dt)
        {
            barTimer -= dt;
            List<Int2> bar = Map.RoleSpots("bar");
            if (bar == null || bar.Count == 0) return;
            // guests drink what they were served, a sip at a time
            foreach (CrewMember g in Crew)
            {
                if (g.IsPlayer || g.Dead || g.IsSilicon || !g.CanAct) continue;
                ItemEntity h = g.HeldItem;
                if (h == null || h.Chem == null || h.Chem.Total <= 0.01f || !h.Def.type.Contains("drinkingglass")) continue;
                if ((float)DutyRng.NextDouble() < dt * 0.15f) Consume(g, h);
            }
            if (barTimer > 0f) return;
            barTimer = 25f + (float)DutyRng.NextDouble() * 20f;
            CrewMember tender = Crew.Find(c => !c.IsPlayer && !c.Dead && c.CanAct && c.Job != null && c.Job.id == "bartender" && NearAny(c.Position, bar, 7f));
            if (tender == null) return;
            // a fight in the bar
            CrewMember victim = Crew.Find(c => !c.Dead && c != tender && c.LastAttacker != null && Elapsed - c.LastAttackTime < 6f && NearAny(c.Position, bar, 7f));
            CrewMember brawler = victim != null ? victim.LastAttacker : null;
            if (brawler != null)
            {
                Say(tender, "Эй! Не в моём баре! Вон отсюда, " + brawler.FirstName + "!");
                Color sc;
                string chan = RadioSystem.ChannelOf("security", out sc);
                Transmit(tender, chan, sc, "Драка в баре, нужна охрана. Зачинщик — " + VisibleName(brawler) + ".");
                return;
            }
            // a guest at the bar with free hands
            CrewMember guest = null;
            foreach (CrewMember c in Crew)
            {
                if (c == tender || c.Dead || c.IsSilicon || !c.CanAct || c.IsPlayer || (c.Position - tender.Position).sqrMagnitude > 8f * 8f) continue;
                if (c.HeldItem != null && c.Hands[0] != null && c.Hands[1] != null) continue;
                if (!(c.Activity == CrewActivity.Eating || c.Activity == CrewActivity.Socializing || c.Activity == CrewActivity.Resting) || !NearAny(c.Position, bar, 7f)) continue;
                guest = c;
                break;
            }
            if (guest == null) return;
            List<string> list = Cocktails();
            if (list.Count == 0) return;
            string drink = list[DutyRng.Next(list.Count)];
            ReagentDef rd = Chem.Get(drink);
            ItemEntity glass = SpawnItem("/obj/item/reagent_containers/food/drinks/drinkingglass", tender.Position);
            if (glass == null) return;
            if (glass.Chem == null) glass.Chem = new ReagentHolder(50f);
            glass.Chem.Add(drink, 30f, AtmosGrid.T20C);
            glass.Chem.LastReaction = null;
            string name = rd != null ? rd.name : "коктейль";
            Sfx("drink", tender.Position);
            Say(tender, "Ваш «" + name + "», " + guest.FirstName + ". Приятного вечера.");
            Give(guest, glass);
            int price = 15 + DutyRng.Next(25);
            if (guest.Credits >= price) { guest.Credits -= price; BarTill += price; }
            DrinksServed++;
            Say(guest, Thanks[DutyRng.Next(Thanks.Length)]);
            guest.ChangeOpinion(tender, 3f);
        }

        static bool NearAny(Vector2 p, List<Int2> spots, float r)
        {
            foreach (Int2 s in spots) if ((new Vector2(s.x + 0.5f, s.y + 0.5f) - p).sqrMagnitude < r * r) return true;
            return false;
        }

        // ------------------------------------------------------------ the heads of staff

        void TickHeads(float dt)
        {
            foreach (CrewMember h in Crew)
            {
                if (h.IsPlayer || h.Dead || !h.CanAct || h.Job == null || !h.Job.head) continue;
                // a word with someone of the department at work nearby
                float wordAt;
                headWordAt.TryGetValue(h, out wordAt);
                if (Elapsed > wordAt)
                {
                    CrewMember w = Crew.Find(o => o != h && !o.Dead && !o.IsPlayer && o.Department == h.Department && (o.Position - h.Position).sqrMagnitude < 3f * 3f);
                    if (w != null)
                    {
                        headWordAt[h] = Elapsed + 90f + (float)DutyRng.NextDouble() * 60f;
                        bool good = w.Activity == CrewActivity.Working || w.Traits.diligence > 0.6f;
                        Say(h, w.FirstName + ", " + (good ? Praise[DutyRng.Next(Praise.Length)] : Push[DutyRng.Next(Push.Length)]).ToLowerInvariant());
                        w.ChangeOpinion(h, good ? 2f : -1f);
                        if (!good) w.Traits.diligence = Mathf.Min(1f, w.Traits.diligence + 0.05f);
                    }
                }
                // the department's report on the command channel
                float repAt;
                if (!headReportAt.TryGetValue(h, out repAt)) { repAt = Elapsed + 120f + (float)DutyRng.NextDouble() * 120f; headReportAt[h] = repAt; }
                if (Elapsed > repAt)
                {
                    headReportAt[h] = Elapsed + 300f + (float)DutyRng.NextDouble() * 180f;
                    string rep = HeadReport(h);
                    if (rep != null)
                    {
                        Color cc;
                        string chan = RadioSystem.ChannelOf("command", out cc);
                        Transmit(h, chan, cc, rep);
                    }
                }
            }
            // the captain's meeting of the heads on the bridge
            if (Elapsed > captainMeetingAt)
            {
                captainMeetingAt = Elapsed + 600f + (float)DutyRng.NextDouble() * 300f;
                CrewMember cap = Crew.Find(c => !c.IsPlayer && !c.Dead && c.CanAct && c.Job != null && c.Job.id == "captain");
                if (cap != null)
                {
                    Color cc;
                    string chan = RadioSystem.ChannelOf("command", out cc);
                    if (Breaches.Count > 0 || Alert != AlertLevel.Green)
                    {
                        // an emergency on the station: no meeting, the heads stay with their people; a bad state still raises the alert
                        captainMeetingAt = Elapsed + 120f;
                        if (Alert == AlertLevel.Green && Breaches.Count >= 4) { SetAlert(AlertLevel.Blue, cap); Transmit(cap, chan, cc, "Много пробоин. Объявляю синий код, инженерам — заделать корпус."); }
                        return;
                    }
                    Transmit(cap, chan, cc, "Главам отделов: совещание на мостике через минуту. Доклады по своим отделам.");
                    foreach (CrewMember h in Crew)
                        if (h != cap && !h.IsPlayer && !h.Dead && h.CanAct && h.Job != null && h.Job.head)
                            h.Order = new Objective { Kind = ObjKind.GoTo, Goal = cap.Cell, Timer = 40f, Text = "на совещании у капитана", OrderedBy = cap };
                    // bad news raises the alert
                    int dead = Crew.FindAll(c => c.Dead && !c.IsSilicon).Count, wanted = Crew.FindAll(c => !c.Dead && IsWanted(c)).Count;
                    if (Alert == AlertLevel.Green && (dead >= 2 || wanted >= 2 || Breaches.Count >= 4))
                    {
                        SetAlert(AlertLevel.Blue, cap);
                        Transmit(cap, chan, cc, "По итогам докладов объявляю синий код. Всем быть начеку.");
                    }
                }
            }
        }

        /// <summary>A head's report with the department's own figures (null: nothing to say).</summary>
        string HeadReport(CrewMember h)
        {
            string id = h.Job.id;
            switch (id)
            {
                case "chief_engineer":
                    return "Инженерия: генерация " + Mathf.RoundToInt(Generation) + " кВт при нагрузке " + Mathf.RoundToInt(Demand) + " кВт, SMES " + Mathf.RoundToInt(SmesCapacity > 0f ? SmesCharge / SmesCapacity * 100f : 0f) + "%, пробоин " + Breaches.Count + ".";
                case "cmo":
                    {
                        int hurt = 0, crit = 0, dead = 0;
                        foreach (CrewMember c in Crew) { if (c.IsSilicon) continue; if (c.Dead) dead++; else if (c.Critical) crit++; else if (c.Brute + c.Burn > 20f) hurt++; }
                        return "Медотдел: раненых " + hurt + ", в критическом " + crit + ", погибших " + dead + ".";
                    }
                case "hos":
                    {
                        int wanted = 0, held = 0;
                        foreach (CrewMember c in Crew) { if (c.Dead) continue; if (IsWanted(c)) wanted++; if (c.BrigTimer > 0f || c.Cuffed) held++; }
                        return "Безопасность: в розыске " + wanted + ", задержано " + held + ". Код " + AlertWord(Alert) + ".";
                    }
                case "rd":
                    return "Наука: очков исследований " + Mathf.FloorToInt(ResearchPoints) + ". Работаем дальше.";
                case "qm":
                    return "Снабжение: бюджет " + CargoBudget + " кр., касса бара " + BarTill + " кр.";
                case "hop":
                    return "Персонал: на смене " + Crew.FindAll(c => !c.Dead && !c.IsSilicon).Count + " человек.";
                case "captain":
                    return null;
                default:
                    return null;
            }
        }

        static string AlertWord(AlertLevel a)
        {
            switch (a)
            {
                case AlertLevel.Green: return "зелёный";
                case AlertLevel.Blue: return "синий";
                case AlertLevel.Red: return "красный";
                default: return a.ToString().ToLowerInvariant();
            }
        }
    }
}
