using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Station bots after BlueMoon (simple_animal/bot): the securitron walks its department and arrests anyone
    /// with a warrant, the firebot puts out hotspots and burning crew, the cleanbot scrubs the floor, the honkbot
    /// follows people and honks, the floorbot lays tiles over bare plating. They share
    /// the medibot's creature path, its department access, a patrol mode and a control panel that a card with
    /// robotics access can lock. Bots are switched on at round start and placed in their own departments.
    /// </summary>
    public partial class StationSim
    {
        public const int AccessRobotics = 29;

        public static bool IsBotKind(string kind)
        {
            return kind == "medbot" || kind == "secbot" || kind == "firebot" || kind == "cleanbot"
                   || kind == "honkbot" || kind == "floorbot";
        }

        static string BotLabel(string kind)
        {
            switch (kind)
            {
                case "secbot": return "секбот";
                case "firebot": return "пожарный бот";
                case "cleanbot": return "уборочный бот";
                case "honkbot": return "хонкбот";
                case "floorbot": return "флорбот";
                default: return "медбот";
            }
        }

        /// <summary>The department job's access, like BM copying access_card.access at Initialize().</summary>
        static AccessSet BotAccessFor(string kind)
        {
            List<int> ids = new List<int>();
            switch (kind)
            {
                case "secbot": ids.AddRange(new[] { 1, 2, 12 }); break;                 // security, brig, maintenance
                case "firebot": ids.AddRange(new[] { 10, 11, 24, 12, 13, 32 }); break;  // engineering, atmos, maintenance, external, construction
                case "cleanbot": ids.AddRange(new[] { 26, 12 }); break;                 // janitor, maintenance
                case "honkbot": ids.AddRange(new[] { 46, 12 }); break;                  // theatre, maintenance
                case "floorbot": ids.AddRange(new[] { 10, 11, 24, 12, 13, 32 }); break; // engineering, atmos, maintenance, external, construction
                default: ids.AddRange(new[] { 5, 12 }); break;                          // medbay, maintenance
            }
            return new AccessSet(ids);
        }

        /// <summary>Round start: one securitron, one firebot and one cleanbot in their own departments. A map
        /// without the area simply gets no bot of that kind.</summary>
        void InitBots()
        {
            SpawnBotInArea("secbot", "security", "Security Office", "Brig", "Security");
            SpawnBotInArea("firebot", "engineering", "Atmospherics", "Engineering", "Engineering Foyer");
            SpawnBotInArea("cleanbot", "service", "Service Hallway", "Custodial Closet", "Central Primary Hallway");
            SpawnBotInArea("honkbot", "service", "Theatre", "Clown Office", "Service Hallway");
            SpawnBotInArea("floorbot", "engineering", "Engineering Foyer", "Engineering", "Atmospherics");
        }

        void SpawnBotInArea(string kind, string dept, params string[] names)
        {
            StationArea area = null;
            foreach (string n in names)
            {
                area = System.Array.Find(Map.File.areas, a => a != null && a.name == n);
                if (area != null) break;
            }
            if (area == null)
                foreach (string n in names)
                {
                    area = System.Array.Find(Map.File.areas, a => a != null && a.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0);
                    if (area != null) break;
                }
            if (area == null) return;
            List<Int2> cells = BotAreaPoints(area);
            if (cells.Count == 0) return;
            Int2 at = cells[rng.Next(cells.Count)];
            SpawnBot(kind, new Vector2(at.x + 0.5f, at.y + 0.5f), dept);
        }

        List<Int2> BotAreaPoints(StationArea area)
        {
            List<Int2> cells = new List<Int2>();
            if (area == null) return cells;
            int ai = System.Array.IndexOf(Map.File.areas, area);
            for (int i = 0; i < Map.File.area.Length; i++)
            {
                if (Map.File.area[i] != ai) continue;
                Int2 cell = Map.FromIndex(i);
                if (Map.Away(cell.x, cell.y) || Map.IsSolid(cell.x, cell.y) || Map.DoorAt(cell.x, cell.y) != null) continue;
                cells.Add(cell);
            }
            return cells;
        }

        public Creature SpawnBot(string kind, Vector2 at, string dept)
        {
            Creature c = new Creature
            {
                Id = nextCreatureId++, Kind = kind, Type = kind, Label = BotLabel(kind), Health = 25f,
                Position = at, Goal = at, Home = at, Facing = 0,
                BotOn = true, BotPatrol = true, BotDept = dept, BotAccess = BotAccessFor(kind),
            };
            c.BotPatrolPoints = BotAreaPoints(Map.AreaAt(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)));
            if (c.BotPatrolPoints.Count == 0) c.BotPatrolPoints.Add(Cell(at));
            Creatures.Add(c);
            return c;
        }

        /// <summary>BM on/off from the panel: a stopped bot forgets its job and stands still.</summary>
        public bool BotIsOn(Creature c) { return c != null && (c.Kind == "medbot" ? c.MedOn : c.BotOn); }

        public bool BotAllowed(CrewMember user, Creature c)
        {
            if (c == null || !c.BotLocked) return true;
            return user != null && user.Access != null && user.Access.Has(AccessRobotics);
        }

        /// <summary>Swiping an ID on the bot: robotics access toggles the panel lock (BM locked).</summary>
        public string BotCardSwipe(CrewMember user, Creature c)
        {
            if (c == null || c.Dead) return "Бот сломан.";
            if (user == null || Chebyshev(user.Cell, Cell(c.Position)) > 1) return "Подойдите к боту вплотную.";
            if (user.Access == null || !user.Access.Has(AccessRobotics)) return "Нужен доступ робототехники.";
            if (c.BotOpen) return "Сначала закройте панель тех-обслуживания отвёрткой.";
            c.BotLocked = !c.BotLocked;
            Sfx("click", c.Position);
            return c.BotLocked ? "Панель бота заблокирована." : "Панель бота разблокирована.";
        }

        public string BotToggle(CrewMember user, Creature c)
        {
            if (c == null || c.Dead) return "Бот сломан.";
            if (!BotAllowed(user, c)) return "Панель заблокирована: нужен доступ робототехники.";
            if (c.Kind == "medbot") c.MedOn = !c.MedOn;
            else c.BotOn = !c.BotOn;
            c.Patient = null;
            c.BotTargetCrew = null;
            c.BotHasCell = false;
            c.BotPath = null;
            if (!BotIsOn(c)) c.Velocity = Vector2.zero;
            Sfx("click", c.Position);
            return BotIsOn(c) ? c.Name + " включён." : c.Name + " выключен.";
        }

        /// <summary>BM auto_patrol / stationary_mode. Medbots have no panel modes: they always tend the medbay.</summary>
        public string BotSetMode(CrewMember user, Creature c, bool patrol, bool stationary)
        {
            if (c == null || c.Dead) return "Бот сломан.";
            if (!BotAllowed(user, c)) return "Панель заблокирована: нужен доступ робототехники.";
            if (c.Kind == "medbot") return "Медбот всегда обходит медотсек.";
            c.BotPatrol = patrol;
            c.BotStationary = stationary;
            c.BotHasCell = false;
            c.BotPath = null;
            c.Velocity = Vector2.zero;
            Sfx("click", c.Position);
            return stationary ? c.Name + ": стационарный режим." : c.Name + ": патруль включён.";
        }

        public string BotModeName(Creature c)
        {
            if (c == null) return "";
            if (!BotIsOn(c)) return "выключен";
            if (c.Kind == "medbot") return "обход медотсека";
            if (c.BotStationary) return "стационарный";
            if (c.Kind == "honkbot") return c.BotTargetCrew != null ? "хонк" : c.BotPatrol ? "патруль" : "ожидание";
            if (c.Kind == "floorbot") return c.BotWorking ? "укладка плитки" : c.BotPatrol ? "патруль" : "ожидание";
            if (c.BotTargetCrew != null) return c.Kind == "secbot" ? "преследование" : "тушение";
            if (c.BotHasCell) return c.Kind == "cleanbot" ? "уборка" : "тушение";
            return c.BotPatrol ? "патруль" : "ожидание";
        }

        public static float BotMaxHealth(Creature c)
        {
            return c != null && c.Kind == "medbot" ? 20f : 25f;
        }

        /// <summary>BM attackby on a bot: a screwdriver opens the panel, a lit welder repairs 10 points through it,
        /// an ID locks the panel, and the open panel takes the BM upgrades. Returns null when the item is none of these.</summary>
        public string BotUseItem(CrewMember user, Creature c, ItemEntity it)
        {
            if (user == null || c == null || it == null || it.Def == null || c.Dead) return null;
            if ((c.Position - user.Position).magnitude > 1.7f) return null;
            string t = it.Def.type;
            if (t.StartsWith("/obj/item/card/id"))
            {
                if (c.BotOpen) return "Сначала закройте панель тех-обслуживания.";
                return BotCardSwipe(user, c);
            }
            if (it.Def.tool == "screwdriver")
            {
                if (c.BotLocked) return "Панель тех-обслуживания закрыта: сначала снимите замок ID с доступом робототехники.";
                c.BotOpen = !c.BotOpen;
                Sfx("screwdriver", c.Position);
                return c.BotOpen ? "Панель тех-обслуживания открыта." : "Панель тех-обслуживания закрыта.";
            }
            if (it.Def.tool == "welder")
            {
                if (!it.On) return "Сначала зажгите сварку.";
                if (c.Health >= BotMaxHealth(c)) return c.Name + " не требует ремонта.";
                if (!c.BotOpen) return "Сначала откройте панель тех-обслуживания отвёрткой.";
                c.Health = Mathf.Min(BotMaxHealth(c), c.Health + 10f);
                Sfx("welder", c.Position);
                Effect("spark", c.Position, c.Position + new Vector2(0f, 0.3f), new Color(1f, 0.85f, 0.4f), 0.3f);
                return "Вы завариваете корпус: целостность " + Mathf.RoundToInt(c.Health) + "/" + Mathf.RoundToInt(BotMaxHealth(c)) + ".";
            }
            string up = BotInstallUpgrade(user, c, it);
            return up;
        }

        /// <summary>The BM upgrades that fit an open, unlocked panel: a better mop or a broom in the cleanbot,
        /// the four machine boards in the medibot (each swaps one treatment reagent for a stronger one).</summary>
        string BotInstallUpgrade(CrewMember user, Creature c, ItemEntity it)
        {
            string t = it.Def.type;
            bool part = t.StartsWith("/obj/item/mop") || t.StartsWith("/obj/item/broom")
                        || t.StartsWith("/obj/item/circuitboard/machine/");
            if (!part) return null;
            if (!c.BotOpen) return "Сначала откройте панель тех-обслуживания отвёрткой.";
            if (!BotAllowed(user, c)) return "Панель заблокирована: нужен доступ робототехники.";
            if (c.Kind == "cleanbot")
            {
                if (t.StartsWith("/obj/item/mop/advanced"))
                {
                    if (c.BotUpgMop) return c.Name + " уже с продвинутой шваброй.";
                    c.BotUpgMop = true;
                }
                else if (t.StartsWith("/obj/item/broom"))
                {
                    if (c.BotUpgBroom) return c.Name + " уже с метлой.";
                    c.BotUpgBroom = true;
                }
                else return "Эта деталь не подходит уборочному боту.";
                Destroy(it);
                Sfx("screwdriver", c.Position);
                return "Вы устанавливаете " + it.Def.name + " в " + c.Name + ".";
            }
            if (c.Kind == "medbot")
            {
                string what;
                if (t == "/obj/item/circuitboard/machine/chem_master")
                {
                    if (c.BotUpgBrute) return c.Name + " уже с платой химмастера.";
                    c.BotUpgBrute = true; what = "салициловая кислота вместо бикаридина";
                }
                else if (t == "/obj/item/circuitboard/machine/chem_dispenser")
                {
                    if (c.BotUpgOxy) return c.Name + " уже с платой диспенсера.";
                    c.BotUpgOxy = true; what = "сальбутамол вместо дексалина";
                }
                else if (t == "/obj/item/circuitboard/machine/cryo_tube")
                {
                    if (c.BotUpgBurn) return c.Name + " уже с платой криокапсулы.";
                    c.BotUpgBurn = true; what = "оксандролон вместо келотана";
                }
                else if (t == "/obj/item/circuitboard/machine/sleeper")
                {
                    if (c.BotUpgTox) return c.Name + " уже с платой слипера.";
                    c.BotUpgTox = true; what = "пентетовая кислота вместо антитоксина";
                }
                else return "Эта деталь не подходит медботу.";
                Destroy(it);
                Sfx("screwdriver", c.Position);
                return "Плата установлена: " + what + ".";
            }
            return "Эта деталь не подходит этому боту.";
        }

        /// <summary>The installed upgrades for the control panel.</summary>
        public string BotUpgradeText(Creature c)
        {
            List<string> l = new List<string>();
            if (c == null) return "";
            if (c.BotUpgMop) l.Add("швабра");
            if (c.BotUpgBroom) l.Add("метла");
            if (c.BotUpgBrute) l.Add("салициловая кислота");
            if (c.BotUpgOxy) l.Add("сальбутамол");
            if (c.BotUpgBurn) l.Add("оксандролон");
            if (c.BotUpgTox) l.Add("пентетовая кислота");
            return l.Count == 0 ? "нет" : string.Join(", ", l.ToArray());
        }

        /// <summary>BM explode(): a bot that loses its last point of integrity comes apart into the parts it was
        /// made of (a proximity sensor, a bucket, a helmet, a first-aid kit, the robotic arm) and leaves the round.</summary>
        public void BotExplode(Creature c)
        {
            if (c == null) return;
            Vector2 at = c.Position;
            Creatures.Remove(c);
            Effect("spark", at, at + new Vector2(0f, 0.4f), new Color(1f, 0.8f, 0.35f), 0.35f);
            Sfx("sparks1", at);
            SpawnPart("/obj/item/assembly/prox_sensor", at);
            switch (c.Kind)
            {
                case "secbot":
                    SpawnPart("/obj/item/clothing/head/helmet/sec", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
                case "firebot":
                    SpawnPart("/obj/item/clothing/head/hardhat/red", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
                case "cleanbot":
                    SpawnPart("/obj/item/reagent_containers/glass/bucket", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
                case "honkbot":
                    SpawnPart("/obj/item/bikehorn", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
                case "floorbot":
                    SpawnPart("/obj/item/storage/toolbox/mechanical", at);
                    SpawnPart("/obj/item/stack/tile/plasteel", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
                default:
                    SpawnPart("/obj/item/storage/firstaid", at);
                    SpawnPart("/obj/item/healthanalyzer", at);
                    SpawnPart("/obj/item/bodypart/r_arm/robot", at);
                    break;
            }
        }

        void SpawnPart(string type, Vector2 at)
        {
            ItemDef d = Content.ItemLike(type);
            if (d != null) SpawnItem(d, at + new Vector2((float)rng.NextDouble() * 0.6f - 0.3f, (float)rng.NextDouble() * 0.6f - 0.3f), true);
        }

        void TickBot(Creature c, float dt, bool life)
        {
            if (c.BotSayTimer > 0f) c.BotSayTimer -= dt;
            if (c.BotActTimer > 0f) c.BotActTimer -= dt;
            if (c.BotPatrolWait > 0f) c.BotPatrolWait -= dt;
            if (c.BotHonk > 0f) c.BotHonk -= dt;
            if (!c.BotOn || c.Dead)
            {
                c.Velocity = Vector2.zero;
                c.BotTargetCrew = null;
                c.BotHasCell = false;
                c.BotWorking = false;
                c.BotHonk = 0f;
                c.BotPath = null;
                return;
            }
            switch (c.Kind)
            {
                case "secbot": TickSecbot(c, dt, life); break;
                case "firebot": TickFirebot(c, dt, life); break;
                case "cleanbot": TickCleanbot(c, dt, life); break;
                case "honkbot": TickHonkbot(c, dt, life); break;
                default: TickFloorbot(c, dt, life); break;
            }
        }

        // ------------------------------------------------------------ securitron

        void TickSecbot(Creature c, float dt, bool life)
        {
            if (life)
            {
                CrewMember want = FindWanted(c, 9f);
                if (want != c.BotTargetCrew)
                {
                    c.BotTargetCrew = want;
                    if (want != null) BotSay(c, "Внимание, " + want.FirstName + "! Вы задержаны.");
                }
            }
            CrewMember t = c.BotTargetCrew;
            if (t != null && (t.Dead || t.Cuffed || t.InMachine != null || t.CarriedBy != null || t.InTransit
                              || RecordOf(t).Status == WantedStatus.Detained || RecordOf(t).Status == WantedStatus.Incarcerated
                              || (t.Position - c.Position).sqrMagnitude > 18f * 18f))
            {
                c.BotTargetCrew = null;
                t = null;
            }
            if (t == null) { BotIdle(c, dt); return; }
            if ((t.Position - c.Position).magnitude <= 1.5f)
            {
                c.Velocity = Vector2.zero;
                FaceCreature(c, t.Position - c.Position);
                if (c.BotActTimer <= 0f) BotArrest(c, t);
                return;
            }
            BotGo(c, t.Position, 3.2f, dt);
        }

        CrewMember FindWanted(Creature c, float range)
        {
            CrewMember best = null;
            float bestD = range * range;
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.IsSilicon || p.InMachine != null || p.CarriedBy != null || p.InTransit || IsSecurity(p)) continue;
                SecurityRecord r;
                if (!SecRecords.TryGetValue(p.Id, out r)) continue;   // no record: not a suspect
                if (!r.Warrant && r.Status != WantedStatus.Wanted) continue;
                float d = (p.Position - c.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>BM secbot arrest: a stun baton hit, then handcuffs. The record goes to Detained and the
        /// security channel hears about it.</summary>
        void BotArrest(Creature c, CrewMember t)
        {
            c.BotActTimer = 5f;
            t.Stun = Mathf.Max(t.Stun, 8f);
            t.Velocity = Vector2.zero;
            t.Cuffed = true;
            RecordOf(t).Status = WantedStatus.Detained;
            c.BotArrests++;
            Sfx("handcuffs", t.Position);
            BotSay(c, "Сопротивление бесполезно.");
            StationArea a = Map.AreaAt(t.Cell.x, t.Cell.y);
            Color col;
            string ch = RadioSystem.ChannelOf("security", out col);
            Radio.Post(new ChatMessage
            {
                Time = TimeText, Channel = ch, Color = col, Speaker = c.Name,
                Text = "Задержан " + t.Name + (a != null ? " (" + a.name + ")" : "") + ".", System = true,
            });
            c.BotTargetCrew = null;
        }

        // ------------------------------------------------------------ firebot

        void TickFirebot(Creature c, float dt, bool life)
        {
            if (life)
            {
                CrewMember burn = FindBurningCrew(c, 11f);
                Int2 cell;
                bool fire = FindFireCell(c, 11f, out cell);
                c.BotTargetCrew = burn;
                c.BotHasCell = burn == null && fire;
                if (c.BotHasCell) c.BotTargetCell = cell;
                if ((burn != null || fire) && c.BotActTimer <= 0f) BotSay(c, "Обнаружен пожар!");
            }
            CrewMember p = c.BotTargetCrew;
            if (p != null)
            {
                if (!p.OnFire || p.Dead) { c.BotTargetCrew = null; }
                else if ((p.Position - c.Position).magnitude <= 1.6f)
                {
                    c.Velocity = Vector2.zero;
                    FaceCreature(c, p.Position - c.Position);
                    if (c.BotActTimer <= 0f)
                    {
                        c.BotActTimer = 0.8f;
                        ExtinguishPerson(p);
                        Sfx("firesnuff", p.Position);
                        BotSay(c, "Стой, падай и катись!");
                    }
                    return;
                }
                else { BotGo(c, p.Position, 3.4f, dt); return; }
            }
            if (c.BotHasCell)
            {
                if (!Map.InBounds(c.BotTargetCell.x, c.BotTargetCell.y)) { c.BotHasCell = false; }
                else
                {
                    int i = Map.Index(c.BotTargetCell.x, c.BotTargetCell.y);
                    Vector2 wp = new Vector2(c.BotTargetCell.x + 0.5f, c.BotTargetCell.y + 0.5f);
                    if (Atmos.Fire[i] <= 0f) { c.BotHasCell = false; }
                    else if ((wp - c.Position).magnitude <= 1.35f)
                    {
                        c.Velocity = Vector2.zero;
                        FaceCreature(c, wp - c.Position);
                        if (c.BotActTimer <= 0f)
                        {
                            c.BotActTimer = 0.8f;
                            Atmos.Extinguish(i, 150f);
                            Sfx("firesnuff", wp);
                            BotSay(c, "Пожар потушен.");
                        }
                        return;
                    }
                    else { BotGo(c, wp, 3.4f, dt); return; }
                }
            }
            BotIdle(c, dt);
        }

        CrewMember FindBurningCrew(Creature c, float range)
        {
            CrewMember best = null;
            float bestD = range * range;
            foreach (CrewMember p in Crew)
            {
                if (!p.OnFire || p.Dead || p.InMachine != null || p.CarriedBy != null || p.InTransit) continue;
                float d = (p.Position - c.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        /// <summary>The nearest burning tile in the bot's short scan (BM process_scan looks around it).</summary>
        bool FindFireCell(Creature c, float range, out Int2 cell)
        {
            cell = default(Int2);
            int r = Mathf.CeilToInt(range);
            Int2 here = Cell(c.Position);
            float best = range * range;
            bool found = false;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = here.x + dx, y = here.y + dy;
                    if (!Map.InBounds(x, y)) continue;
                    if (Atmos.Fire[Map.Index(x, y)] <= 0f) continue;
                    float d = dx * dx + dy * dy;
                    if (d >= best) continue;
                    best = d;
                    cell = new Int2(x, y);
                    found = true;
                }
            return found;
        }

        // ------------------------------------------------------------ cleanbot

        void TickCleanbot(Creature c, float dt, bool life)
        {
            Mess m = null;
            if (c.BotHasCell)
            {
                foreach (Mess q in Messes)
                    if (q != null && q.Cell == c.BotTargetCell) { m = q; break; }
                if (m == null) c.BotHasCell = false;
            }
            if (life && m == null)
            {
                m = FindMess(c, 10f);
                if (m != null) { c.BotTargetCell = m.Cell; c.BotHasCell = true; }
            }
            c.BotWorking = m != null;
            if (m == null) { BotIdle(c, dt); return; }
            if ((m.Pos - c.Position).magnitude <= 1.2f)
            {
                c.Velocity = Vector2.zero;
                FaceCreature(c, m.Pos - c.Position);
                if (c.BotActTimer <= 0f)
                {
                    c.BotActTimer = c.BotUpgMop ? 0.3f : 0.8f;
                    Messes.Remove(m);
                    if (MessesChanged != null) MessesChanged();
                    Sfx("spray", m.Pos);
                    BotSay(c, "ИДЁТ ОЧИСТКА.");
                }
                c.BotHasCell = false;
                return;
            }
            BotGo(c, m.Pos, c.BotUpgBroom ? 4.2f : 3f, dt);
        }

        Mess FindMess(Creature c, float range)
        {
            Mess best = null;
            float bestD = range * range;
            foreach (Mess m in Messes)
            {
                if (m == null) continue;
                float d = (m.Pos - c.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = m; }
            }
            return best;
        }

        // ------------------------------------------------------------ honkbot

        /// <summary>BM honkbot: the clown's bot wanders its department, finds the nearest person and honks at
        /// them (bikehorn.ogg, the sensor blink), following until they leave its short scan.</summary>
        void TickHonkbot(Creature c, float dt, bool life)
        {
            if (life) c.BotTargetCrew = FindHonkTarget(c, 8f);
            CrewMember p = c.BotTargetCrew;
            if (p != null && (p.Dead || p.InMachine != null || p.CarriedBy != null || p.InTransit
                              || (p.Position - c.Position).sqrMagnitude > 10f * 10f))
            {
                c.BotTargetCrew = null;
                p = null;
            }
            if (p == null) { BotIdle(c, dt); return; }
            if ((p.Position - c.Position).magnitude <= 1.5f)
            {
                c.Velocity = Vector2.zero;
                FaceCreature(c, p.Position - c.Position);
                if (c.BotActTimer <= 0f)
                {
                    c.BotActTimer = 10f;
                    c.BotHonk = 0.5f;
                    Sfx("bikehorn", c.Position);
                    BotSay(c, "ХОНК!");
                }
                return;
            }
            BotGo(c, p.Position, 2.6f, dt);
        }

        CrewMember FindHonkTarget(Creature c, float range)
        {
            CrewMember best = null;
            float bestD = range * range;
            foreach (CrewMember p in Crew)
            {
                if (p.Dead || p.IsSilicon || p.InMachine != null || p.CarriedBy != null || p.InTransit) continue;
                float d = (p.Position - c.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = p; }
            }
            return best;
        }

        // ------------------------------------------------------------ floorbot

        /// <summary>BM floorbot: it looks for plating (a floor with no tile), walks over and lays a tile, then
        /// goes on with its patrol. Hull breaches are left to the engineers for now.</summary>
        void TickFloorbot(Creature c, float dt, bool life)
        {
            bool tile = c.BotHasCell && IsPlatingTile(c.BotTargetCell)
                        && Map.File.turfKind[Map.Index(c.BotTargetCell.x, c.BotTargetCell.y)] == StationFile.TurfFloor;
            if (life && !tile)
            {
                Int2 cell;
                if (FindPlatingTile(c, 12f, out cell))
                {
                    c.BotTargetCell = cell;
                    c.BotHasCell = true;
                    c.BotPath = null;
                    tile = true;
                }
            }
            if (!tile) { c.BotWorking = false; BotIdle(c, dt); return; }
            Vector2 wp = new Vector2(c.BotTargetCell.x + 0.5f, c.BotTargetCell.y + 0.5f);
            c.BotWorking = (wp - c.Position).magnitude <= 1.35f;
            if (c.BotWorking)
            {
                c.Velocity = Vector2.zero;
                FaceCreature(c, wp - c.Position);
                if (c.BotActTimer <= 0f)
                {
                    c.BotActTimer = 0.9f;
                    SetTurf(c.BotTargetCell, StationFile.TurfFloor, false);
                    Sfx("step_floor", wp);
                    BotSay(c, "Плитка уложена.");
                    c.BotHasCell = false;
                    c.BotWorking = false;
                }
                return;
            }
            BotGo(c, wp, 3f, dt);
        }

        /// <summary>The nearest bare plating in the floorbot's short scan (BM process_scan PLACE_TILE).</summary>
        bool FindPlatingTile(Creature c, float range, out Int2 cell)
        {
            cell = default(Int2);
            int r = Mathf.CeilToInt(range);
            Int2 here = Cell(c.Position);
            float best = range * range;
            bool found = false;
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = here.x + dx, y = here.y + dy;
                    if (!Map.InBounds(x, y)) continue;
                    int i = Map.Index(x, y);
                    if (Map.File.turfKind[i] != StationFile.TurfFloor || !IsPlatingTile(new Int2(x, y))) continue;
                    if (Map.IsSolid(x, y) || Map.DoorAt(x, y) != null) continue;
                    float d = dx * dx + dy * dy;
                    if (d >= best) continue;
                    best = d;
                    cell = new Int2(x, y);
                    found = true;
                }
            return found;
        }

        // ------------------------------------------------------------ movement

        /// <summary>A patrol waypoint or a short pause; a stationary bot stays where it was left.</summary>
        void BotIdle(Creature c, float dt)
        {
            if (c.BotStationary || !c.BotPatrol || c.BotPatrolPoints == null || c.BotPatrolPoints.Count == 0)
            {
                c.Velocity = Vector2.zero;
                return;
            }
            if (c.BotHasCell)
            {
                Vector2 wp = new Vector2(c.BotTargetCell.x + 0.5f, c.BotTargetCell.y + 0.5f);
                if (BotGo(c, wp, 1.7f, dt)) { c.BotHasCell = false; c.BotPatrolWait = 2f + (float)rng.NextDouble() * 4f; }
                return;
            }
            if (c.BotPatrolWait > 0f) { c.Velocity = Vector2.zero; return; }
            c.BotTargetCell = c.BotPatrolPoints[rng.Next(c.BotPatrolPoints.Count)];
            c.BotHasCell = true;
            c.BotPath = null;
        }

        /// <summary>Walks to a world point along the department-access path, opening doors on the way. Returns
        /// true once the point is reached.</summary>
        bool BotGo(Creature c, Vector2 target, float speed, float dt)
        {
            if ((target - c.Position).sqrMagnitude < 0.04f) { c.Velocity = Vector2.zero; return true; }
            Int2 goal = Cell(target);
            if (c.BotPath == null || c.BotPath.Count == 0 || c.BotPathGoal != goal || Elapsed >= c.BotRepath)
            {
                if (c.BotPath == null) c.BotPath = new List<Int2>();
                c.BotPathGoal = goal;
                c.BotPathIndex = 0;
                c.BotRepath = Elapsed + 0.9f;
                if (!Paths.Find(Cell(c.Position), goal, c.BotAccess, c.BotPath) || c.BotPath.Count == 0)
                {
                    c.BotPath = null;
                    c.Velocity = Vector2.zero;
                    return false;
                }
            }
            while (c.BotPathIndex < c.BotPath.Count)
            {
                Int2 n = c.BotPath[c.BotPathIndex];
                if ((new Vector2(n.x + 0.5f, n.y + 0.5f) - c.Position).magnitude >= 0.28f) break;
                c.BotPathIndex++;
            }
            if (c.BotPathIndex >= c.BotPath.Count) { c.Velocity = Vector2.zero; return true; }
            Int2 next = c.BotPath[c.BotPathIndex];
            if (!OpenBotDoor(c, next)) { c.Velocity = Vector2.zero; c.BotPath = null; return false; }
            MoveCreature(c, new Vector2(next.x + 0.5f, next.y + 0.5f), speed, dt);
            FaceCreature(c, c.Velocity);
            return false;
        }

        bool OpenBotDoor(Creature c, Int2 cell)
        {
            foreach (DoorState d in Map.DoorsOn(cell.x, cell.y))
            {
                if (d.Passing) continue;
                if (d.Open) { d.CloseTimer = Mathf.Max(d.CloseTimer, 0.8f); continue; }
                if (d.Bolted || d.Welded || d.ButtonOnly || d.Unpowered) return false;
                bool allowed = d.Public || ScannerCut(d) || (c.BotAccess != null && c.BotAccess.Allows(d.Info));
                if (!allowed) return false;
                d.Open = true;
                d.CloseTimer = Mathf.Max(d.CloseTimer, 1.2f);
            }
            return true;
        }

        /// <summary>BM speak(): a local line the people around the bot hear.</summary>
        void BotSay(Creature c, string text)
        {
            if (c.BotSayTimer > 0f) return;
            c.BotSayTimer = 7f;
            if (NearestPerson(c, 9f) == null) return;
            Radio.Post(new ChatMessage
            {
                Time = TimeText, Channel = null, Color = new Color(0.55f, 0.85f, 1f),
                Speaker = c.Name, Text = text, System = true, Local = true, HasOrigin = true,
                Origin = c.Position, HearingRange = 9f,
            });
        }
    }
}
