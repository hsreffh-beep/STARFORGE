using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Map structures you can touch: windows and grilles with integrity (knock, bang, break; glass shards and a leak
    /// when the pane goes), tables, seats and the rest, all with an examine text. Descriptions come from BlueMoon
    /// (station.json "descs") with a Russian line on what the thing is for.
    /// </summary>
    public partial class StationSim
    {
        /// <summary>Raised when a structure on a tile breaks or is removed (the renderer rebuilds that chunk).</summary>
        public event System.Action<Int2> ObjectsChanged;
        float[] objIntegrity;
        Dictionary<string, string> typeDescs;

        public string TypeDesc(string type)
        {
            if (typeDescs == null)
            {
                typeDescs = new Dictionary<string, string>();
                foreach (TypeDesc d in Map.File.descs) typeDescs[d.type] = d.desc;
            }
            string s;
            return type != null && typeDescs.TryGetValue(type, out s) ? s : "";
        }

        public static float MaxIntegrity(StationObject o)
        {
            switch (o.kind)
            {
                case "window": return o.type.Contains("plasma") ? 200f : o.type.Contains("reinforced") ? 100f : 50f;
                case "grille": return 50f;
                case "object": return IsBarricade(o) ? (o.type.Contains("wooden") ? 120f : o.type.Contains("plasteel") ? 400f : 220f) : 0f;
                case "table": return o.type.Contains("reinforced") ? 200f : 100f;
                default: return 0f;
            }
        }

        public float Integrity(int k)
        {
            StationObject o = Map.File.objects[k];
            float max = MaxIntegrity(o);
            if (max <= 0f) return 0f;
            if (objIntegrity == null) objIntegrity = new float[Map.File.objects.Length];
            if (objIntegrity[k] <= 0f && !Map.Removed[k]) objIntegrity[k] = max;
            return objIntegrity[k];
        }

        public static bool Breakable(StationObject o) { return o.kind == "window" || o.kind == "grille" || o.kind == "table" || IsBarricade(o); }

        /// <summary>Objects a person can point at on a tile, top first (decals last).</summary>
        /// <summary>A wall mount (APC, newscaster, fire or air alarm, switch, sign...): BM keeps it on the floor tile and
        /// draws it shifted onto the wall, so it is used by its own sprite, never by a click on the floor.</summary>
        public bool WallMounted(StationObject o) { return o != null && (Mathf.Abs(o.px) >= 8f || Mathf.Abs(o.py) >= 8f); }
        public bool WallMounted(Machine m) { return m != null && m.ObjIndex >= 0 && m.ObjIndex < Map.File.objects.Length && WallMounted(Map.File.objects[m.ObjIndex]); }

        /// <summary>The machine standing on a tile that a click on the floor of that tile may use (no wall mounts).</summary>
        System.Collections.Generic.Dictionary<int, Machine> machineByObject;
        int machineByObjectCount = -1;

        /// <summary>The machine a map object is (null for plain structures).</summary>
        public Machine MachineOfObject(int obj)
        {
            if (machineByObject == null || machineByObjectCount != Machines.Count)
            {
                machineByObject = new System.Collections.Generic.Dictionary<int, Machine>();
                foreach (Machine mm in Machines) if (mm.ObjIndex >= 0 && !machineByObject.ContainsKey(mm.ObjIndex)) machineByObject[mm.ObjIndex] = mm;
                machineByObjectCount = Machines.Count;
            }
            Machine m;
            return machineByObject.TryGetValue(obj, out m) ? m : null;
        }

        public Machine FloorMachineAt(Int2 cell)
        {
            Machine m = MachineAt(cell);
            return m != null && !WallMounted(m) ? m : null;
        }

        public List<int> TouchableObjects(Int2 cell)
        {
            List<int> l = new List<int>();
            foreach (int k in Map.ObjectsAt(cell.x, cell.y))
            {
                if (Map.Removed[k]) continue;
                StationObject o = Map.File.objects[k];
                if (o.kind == "closet" || o.kind == "machine" || o.kind == "computer") continue;   // listed as machines
                if (o.kind == "decal" || o.kind == "lattice") continue;                            // floor markings are not things
                if (WallMounted(o)) continue;                                                       // on the wall: by its sprite only
                l.Add(k);
            }
            l.Sort((a, b) =>
            {
                StationObject x = Map.File.objects[a], y = Map.File.objects[b];
                int dx = x.kind == "decal" ? 1 : 0, dy = y.kind == "decal" ? 1 : 0;
                return dx != dy ? dx.CompareTo(dy) : y.layer.CompareTo(x.layer);
            });
            return l;
        }

        public string ObjectTitle(int k)
        {
            StationObject o = Map.File.objects[k];
            string n = string.IsNullOrEmpty(o.name) ? o.kind : o.name;
            switch (o.kind)
            {
                case "window": return (o.type.Contains("plasma") ? "Плазменное окно" : o.type.Contains("reinforced") ? "Армированное окно" : "Окно") + (Integrity(k) < MaxIntegrity(o) ? " (трещины)" : "");
                case "grille": return "Решётка";
                case "table": return o.type.Contains("reinforced") ? "Армированный стол" : o.type.Contains("rack") ? "Стеллаж" : o.type.Contains("wood") ? "Деревянный стол" : "Стол";
                case "seat": return o.type.Contains("stool") ? "Табурет" : o.type.Contains("sofa") || o.type.Contains("bench") ? "Скамья" : "Стул";
                case "bed": return "Кровать";
                case "fan": return "Вентилятор";
                case "flaps": return "Пластиковые шторы";
                case "lattice": return "Каркасная решётка";
                case "decal": return "Разметка: " + n;
                default: return n;
            }
        }

        static string KindPurpose(StationObject o)
        {
            switch (o.kind)
            {
                case "window": return "Стекло в раме держит воздух и пропускает свет. ЛКМ — постучать. С интентом «Удар» — бить: голой рукой можно сломать кисть. Разбитое окно выпускает воздух и оставляет осколки.";
                case "grille": return "Решётка из металлических прутьев: не пускает людей, но пропускает воздух. Ломается ударами, режется кусачками.";
                case "table": return "Можно положить предмет из руки (ЛКМ) или забраться на стол (ЛКМ пустой рукой, 1,5 с).";
                case "seat": return "Место, чтобы присесть: экипаж отдыхает на стульях в перерывах.";
                case "bed": return "Здесь отдыхают и спят. Лечь — кнопка B.";
                case "fan": return "Маленький вентилятор у шлюза: держит воздух, но пропускает людей.";
                case "flaps": return "Шторы пропускают грузы и людей, но не воздух.";
                case "lattice": return "Опора для настила пола над космосом.";
                case "decal": return "Разметка на полу: показывает проходы, зоны и опасные места.";
                default: return "";
            }
        }

        /// <summary>SS13 examine text for a structure.</summary>
        public string DescribeObject(int k)
        {
            StationObject o = Map.File.objects[k];
            string s = "Это — <b>" + ObjectTitle(k) + "</b>.";
            string purpose = KindPurpose(o);
            if (purpose.Length > 0) s += "\n" + purpose;
            string bm = TypeDesc(o.type);
            if (bm.Length > 0) s += "\n<i>" + bm + "</i>";
            string stage = WindowStateText(k);
            if (stage.Length > 0) s += "\n" + stage;
            float max = MaxIntegrity(o);
            if (max > 0f)
            {
                float f = Integrity(k) / max;
                s += "\n" + (f >= 0.99f ? "Целое." : f > 0.6f ? "Есть царапины." : f > 0.3f ? "Покрыто трещинами." : "Вот-вот рассыплется!");
            }
            return s;
        }

        public string DescribeDoor(DoorState d)
        {
            string kind = d.ButtonOnly ? "Гермозатвор" : d.Info.kind == "windoor" ? "Стеклянная дверь" : "Шлюз";
            string s = "Это — <b>" + kind + "</b>" + (string.IsNullOrEmpty(d.Info.name) ? "" : " «" + d.Info.name + "»") + ".";
            s += d.ButtonOnly ? "\nОткрывается только кнопкой управления на стене." : "\nОткрывается сам, если ID-карта даёт доступ.";
            if (!d.Public) s += " Нужен доступ.";
            if (d.Bolted) s += "\nБолты опущены: дверь заблокирована.";
            string bm = TypeDesc(d.Info.type);
            if (bm.Length > 0) s += "\n<i>" + bm + "</i>";
            return s;
        }

        public string DescribeTurf(Int2 cell)
        {
            if (!Map.InBounds(cell.x, cell.y)) return "Пустота.";
            int i = Map.Index(cell.x, cell.y);
            int kind = Map.File.turfKind[i];
            StationArea a = Map.AreaAt(cell.x, cell.y);
            string where = a != null ? " (" + a.name + ")" : "";
            if (kind == StationFile.TurfWall) return "Это — <b>стена</b>" + where + ". Стальная переборка станции: держит воздух и не пропускает свет.";
            if (kind == StationFile.TurfSpace) return "Это — <b>открытый космос</b>. Без скафандра здесь не выжить.";
            float p = Atmos.Pressure(i);
            return "Это — <b>пол</b>" + where + ". Давление " + p.ToString("0") + " кПа, " + (Atmos.Temp[i] - 273.15f).ToString("0") + " °C" + (p < 70f ? " — воздуха мало!" : ".");
        }

        public string DescribeMachine(Machine m)
        {
            string s = "Это — <b>" + m.Name + "</b>.";
            string bm = TypeDesc(m.Info.type);
            if (bm.Length > 0) s += "\n<i>" + bm + "</i>";
            if (m.Cls == "mailmat") s += DescribeMailmat(m, Player);
            if (m.Broken) s += "\nНеисправно: нужен ремонт.";
            else if (!AreaPowered(m.Area) && m.Cls != "closet") s += "\nНет питания.";
            if (m.Cls == "closet") s += m.Opened ? "\nОткрыт." : m.Locked ? "\nЗаперт." : "\nЗакрыт.";
            return s;
        }

        public string DescribeItem(ItemEntity e)
        {
            string s = "Это — <b>" + ItemName(e) + "</b>" + (e.Amount > 1 ? " (" + e.Amount + " шт.)" : "") + ".";
            if (IsPda(e.Def) && CardIn(e) != null) s += "\nВ слоте ID: " + ItemName(CardIn(e)) + ". Alt + клик — извлечь.";
            if (e.Chem != null && e.Chem.Total > 0f && (e.Def.type.Contains("/pill") || e.Def.type.Contains("/bottle"))) s += "\nВнутри: " + e.Chem.Detail() + ".";
            if (!string.IsNullOrEmpty(e.Def.desc)) s += "\n<i>" + e.Def.desc + "</i>";
            if (IsGasTank(e.Def)) s += "\n" + DescribeTank(e);
            if (IsPhoto(e.Def) && !string.IsNullOrEmpty(e.Text)) s += "\n<i>" + e.Text + "</i>";
            if (IsCamera(e.Def)) s += "\nСнимков осталось: " + PicturesLeft(e) + ".";
            if (e.Price > 0) s += "\nЦенник: " + e.Price + " кр.";
            if (IsTransferValve(e.Def)) s += "\nБаллоны: " + (ValveTank(e, 0) != null ? ItemName(ValveTank(e, 0)) : "—") + ", " + (ValveTank(e, 1) != null ? ItemName(ValveTank(e, 1)) : "—") + "; устройство: " + (ValveDevice(e) != null ? ItemName(ValveDevice(e)) : "—") + (e.On ? "; клапан ОТКРЫТ" : "") + ".";
            if (e.Mail != null) s += "\n<b>ПОЧТОВОЕ АГЕНТСТВО ЦК</b>\n" + MailInfo(e) + (e.Mail.Opened ? "" : "\nОткроет только получатель: Z в руке.");
            if (e.Def.force > 0) s += "\nУрон: " + e.Def.force + ".";
            if (!string.IsNullOrEmpty(e.Def.slot)) s += "\nНадевается: " + SlotName(e.Def.slot) + ".";
            if (e.Def.kind == "baton" || e.Def.kind == "cell" || (e.Def.kind == "gun" && GunKind(e) != "bullet")) s += "\nЗаряд: " + Mathf.RoundToInt(e.Charge / 10f) + "%" + (e.Charge < 100f ? " — нужен зарядник." : ".");
            if (e.Def.armor != null && e.Def.armor.Length >= 3 && (e.Def.armor[0] > 0 || e.Def.armor[1] > 0 || e.Def.armor[2] > 0)) s += "\nБроня: удар " + e.Def.armor[0] + "%, пули " + e.Def.armor[1] + "%, лазер " + e.Def.armor[2] + "%.";
            if (e.Def.sharp) s += "\nОстрое: оставляет кровоточащие раны.";
            if (IsBallistic(e) || e.Def.kind == "ammo") s += "\nПатроны: " + AmmoText(e) + (IsBallistic(e) ? " · калибр " + e.Def.caliber : "") + ".";
            if (IsMetalSheet(e.Def)) s += "\nZ — меню крафта: прутья, плитка.";
            if (IsRods(e.Def)) s += "\nЛКМ по космосу рядом — решётка, по которой можно ходить.";
            if (IsFloorTile(e.Def)) s += "\nЛКМ по решётке — покрытие, по покрытию — плитка, по пробоине — заделать.";
            if (e.Chem != null) s += "\n" + VolumeText(e) + ".";
            if (e.Def.storage > 0) s += "\nВнутри: " + e.Contents.Count + " из " + e.Def.storage + " (Alt+клик — открыть).";
            if (e.Bloody) s += "\nПерепачкано кровью.";
            return s;
        }

        /// <summary>Help intent, empty hand: knock on a window or a door.</summary>
        public void KnockOn(CrewMember c, Vector2 at, bool glass, string what)
        {
            c.SetFacing(at - c.Position);
            c.AttackAnim = 0.15f;
            c.AttackDir = (at - c.Position).normalized;
            c.AttackRanged = false;
            Sfx(glass ? "glassknock" : "genhit", at);
            Notice(c.FirstName + " стучит в " + what + ".", c);
        }

        /// <summary>Harm intent on a window or grille: a weapon, or a bare fist that may break the hand.</summary>
        public string HitObject(CrewMember c, int k, ItemEntity weapon)
        {
            StationObject o = Map.File.objects[k];
            Vector2 at = new Vector2(o.x + 0.5f, o.y + 0.5f);
            if ((at - c.Position).magnitude > 1.8f) return "Слишком далеко.";
            if (!Breakable(o)) { Sfx(o.kind == "table" && o.type.Contains("wood") ? "woodhit" : "genhit", at); Notice(c.FirstName + " бьёт " + ObjectTitle(k).ToLower() + ".", c); return null; }
            ReadyWeapon(c, weapon);
            c.SetFacing(at - c.Position);
            c.AttackAnim = 0.22f;
            c.AttackDir = (at - c.Position).normalized;
            c.AttackRanged = false;
            if (o.kind == "grille" && weapon != null && weapon.Def.tool == "wirecutter")
            {
                Notice(c.FirstName + " перекусывает решётку.", c);
                Break(k, c);
                return null;
            }
            float dmg;
            int hand = c.ActiveHand;
            if (weapon == null)
            {
                dmg = c.BrokenArm[hand] ? 1f : 6f + Random01 * 3f;
                float risk = o.kind != "window" ? 0.05f : o.type.Contains("reinforced") || o.type.Contains("plasma") ? 0.22f : 0.14f;
                if (!c.BrokenArm[hand] && !c.IsSilicon && Random01 < risk) BreakArm(c, hand);
                else if (c.BrokenArm[hand]) Pain(c, 15f);
                c.Brute += 1f;
            }
            else dmg = Mathf.Max(3f, weapon.Def.force) * (weapon.Def.kind == "gun" ? 0.5f : 1f);
            float left = Integrity(k) - dmg;
            objIntegrity[k] = left;
            Sfx(o.kind == "window" ? "glasshit" : o.kind == "table" || IsBarricade(o) ? (o.type.Contains("wood") ? "woodhit" : "genhit") : "grillehit", at);
            if (IsBarricade(o) || dmg >= 15f) { Effect("shards", at, at, IsBarricade(o) ? new Color(0.55f, 0.38f, 0.2f) : WallChipColor, 0.35f); Shake(at, Mathf.Clamp(dmg / 80f, 0.05f, 0.25f)); }
            Effect("spark", at, at, o.kind == "window" ? new Color(0.7f, 0.9f, 1f) : new Color(1f, 0.8f, 0.4f), 0.15f);
            if (objIntegrity[k] <= 0f) Break(k, c);
            else Notice(c.FirstName + (weapon != null ? " бьёт " + ObjectTitle(k).ToLower() + " (" + weapon.Def.name + ")." : " бьёт кулаком " + ObjectTitle(k).ToLower() + "."), c);
            if (IsRestrictedOrigin(AreaDept(o.x, o.y)) || o.kind == "window") ReportCrime(c, CrimeKind.Hooliganism, "порча имущества: " + ObjectTitle(k).ToLower(), 1);
            return null;
        }

        string AreaDept(int x, int y)
        {
            StationArea a = Map.AreaAt(x, y);
            return a != null ? a.department : "";
        }

        /// <summary>A pane shatters (shards, the air goes if space is behind it), a grille falls apart.</summary>
        public void Break(int k, CrewMember by)
        {
            StationObject o = Map.File.objects[k];
            if (Map.Removed[k]) return;
            if (LogEvents && o.kind == "window") Debug.Log("STARFORGE WINDOW BROKEN at " + o.x + "," + o.y + " by " + (by != null ? by.Name + " (" + by.JobName + ")" : "-") + " t=" + Elapsed.ToString("0"));
            Map.RemoveObject(k);
            Vector2 at = new Vector2(o.x + 0.5f, o.y + 0.5f);
            if (o.kind == "window")
            {
                Sfx("glassbreak", at);
                Effect("shards", at, at, new Color(0.75f, 0.9f, 1f), 0.6f);
                int n = o.type.Contains("fulltile") ? 2 : 1;
                for (int i = 0; i < n; i++) SpawnItem("/obj/item/shard", at + new Vector2((Random01 - 0.5f) * 0.6f, (Random01 - 0.5f) * 0.6f));
                if (by != null) Notice(by.FirstName + " разбивает окно!", by);
                if (o.type.Contains("fulltile")) WindowAirbag(new Int2(o.x, o.y));
            }
            else if (IsBarricade(o))
            {
                Sfx("woodhit", at);
                Effect("shards", at, at, new Color(0.55f, 0.38f, 0.2f), 0.6f);
                Shake(at, 0.2f);
                ItemEntity planks = SpawnItem(o.type.Contains("wooden") ? "/obj/item/stack/sheet/mineral/wood" : "/obj/item/stack/sheet/metal", at);
                if (planks != null) planks.Amount = 2;
                if (by != null) Notice("Баррикада разлетается на доски.", by);
                Atmos.ActivateAround(Map.Index(o.x, o.y));
                if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
                return;
            }
            else if (o.kind == "table")
            {
                Sfx("genhit", at);
                SpawnItem(o.type.Contains("wood") ? "/obj/item/stack/sheet/mineral/wood" : "/obj/item/stack/sheet/metal", at);
                if (by != null) Notice((o.type.Contains("rack") ? "Стеллаж" : "Стол") + " разваливается на части.", by);
            }
            else
            {
                Sfx("grillehit", at);
                if (by != null) Notice("Решётка разваливается.", by);
            }
            // The tile holds air only while a pane, fan or flaps is still there; a bare grille lets it through.
            int idx = Map.Index(o.x, o.y);
            bool blocked = Map.File.turfKind[idx] == StationFile.TurfWall;
            foreach (int j in Map.ObjectsAt(o.x, o.y))
            {
                if (Map.Removed[j]) continue;
                string kd = Map.File.objects[j].kind;
                if ((kd == "window" && Map.File.objects[j].dense) || kd == "fan" || kd == "flaps" || kd == "inflatable") blocked = true;
            }
            DoorState d = Map.DoorAt(o.x, o.y);
            if (d != null && !d.Open && !d.Info.windoor) blocked = true;
            Atmos.SetBlocked(idx, blocked);
            if (ObjectsChanged != null) ObjectsChanged(new Int2(o.x, o.y));
        }
    }
}
