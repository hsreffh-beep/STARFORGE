using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// What items do beyond being held, after BlueMoon: storage (toolboxes, boxes, belts, kits keep their round-start
    /// contents), alt-click (open storage, roll a jumpsuit down, push a mask down, flip a welding visor, split a stack,
    /// loud headset, e-gun mode), use in hand (flashlights, visors, analyzers), and item properties in fights
    /// (throw force, sharp edges, armour, slowdown).
    /// </summary>
    public partial class StationSim
    {
        // ------------------------------------------------------------ storage

        /// <summary>Fills a storage item with its PopulateContents (called when it spawns).</summary>
        void PopulateStorage(ItemEntity box)
        {
            if (box.Def.storage <= 0 || box.Def.contents == null) return;
            foreach (string type in box.Def.contents)
            {
                ItemDef d = Content.Item(type);
                if (d == null || box.Contents.Count >= box.Def.storage) continue;
                ItemEntity e = new ItemEntity { Id = nextItemId++, Def = d, Pos = box.Pos, Amount = Mathf.Max(1, d.stack) };
                if (d.type.StartsWith("/obj/item/stack/cable_coil")) e.Amount = 30;
                if (d.type.StartsWith("/obj/item/radio") && d.type.EndsWith("/off")) e.Muted = true;   // BM radio/off in a kit: listening = FALSE, as when spawned loose
                e.InItem = box;
                box.Contents.Add(e);
                Items.Add(e);
            }
        }

        public bool CanStore(ItemEntity box, ItemEntity e)
        {
            if (box != null && box.Mail != null && !box.Mail.Opened) return false;   // sealed mail: locked storage
            return box != null && e != null && box != e && box.Def.storage > 0 && box.Contents.Count < box.Def.storage && e.Def.wclass <= Mathf.Max(1, box.Def.storageClass) && e.Def.storage <= 0;
        }

        /// <summary>Puts the item from the active hand into a storage item.</summary>
        public string PutInStorage(CrewMember c, ItemEntity box)
        {
            ItemEntity e = c.HeldItem;
            if (e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (!CanStore(box, e)) return e.Def.storage > 0 ? "Хранилище в хранилище не положить." : box.Contents.Count >= box.Def.storage ? box.Def.name + ": нет места." : e.Def.name + " не влезает.";
            c.Hands[c.ActiveHand] = null;
            e.Holder = null;
            e.InItem = box;
            box.Contents.Add(e);
            Sfx("tap", c.Position);
            return null;
        }

        public string TakeFromStorage(CrewMember c, ItemEntity box, ItemEntity e)
        {
            if (!box.Contents.Contains(e)) return null;
            if (box.Mail != null && !box.Mail.Opened) return "Конверт запечатан: откроет только получатель (Z).";
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            if (c.HeldItem != null) return "Рука занята.";
            box.Contents.Remove(e);
            e.InItem = null;
            c.Hands[c.ActiveHand] = e;
            e.Holder = c;
            Sfx("tap", c.Position);
            return null;
        }

        /// <summary>Storage within reach: held, worn, or lying next to you (also on a table).</summary>
        public bool StorageReach(CrewMember c, ItemEntity box)
        {
            if (box.Holder == c) return true;
            if (box.Holder == null && box.Container == null && box.InItem == null) return Adjacent(c, box.Pos);
            return false;
        }

        // ------------------------------------------------------------ alt-click

        /// <summary>BM AltClick on an item. Returns the message for the player (or null when there is nothing to do).</summary>
        public string AltClickItem(CrewMember c, ItemEntity e, out bool openStorage)
        {
            openStorage = false;
            if (e == null) return null;
            if (!HandsFree(c)) return "Вы не можете этого сделать.";
            string t = e.Def.type;
            if (IsPda(e.Def) && CardIn(e) != null) return EjectId(c, e);   // BM PDA AltClick: remove_id
            if (IsRadio(e.Def)) return TuneRadio(c, e);
            if (CarbonAttached(e) && e.Holder == c) return "Сначала оторвите копию.";   // carbon AltClick: copied first
            if (IsPaper(e.Def) && e.Holder == c) return FoldPaperPlane(c, e);   // paperplane.dm make_plane
            if (IsCards(e.Def) && (e.Holder == c || Adjacent(c, e.Pos))) return CardsAlt(c, e) ?? "";   // shuffle the deck, flip cards
            if (e.Def.storage > 0)
            {
                if (!StorageReach(c, e)) return "Слишком далеко.";
                openStorage = true;
                Sfx("tap", c.Position);
                return null;
            }
            if (e.Holder != c && !Adjacent(c, e.Pos)) return "Слишком далеко.";
            if (t.StartsWith("/obj/item/clothing/under"))
            {
                if (string.IsNullOrEmpty(e.Def.wornAlt)) return e.Def.name + ": этот комбинезон не закатать.";
                e.Rolled = !e.Rolled;
                return e.Rolled ? "Вы закатываете " + e.Def.name + " до пояса." : "Вы надеваете " + e.Def.name + " как положено.";
            }
            // BM adjust: a mask pulled down, a visor up, a cap flipped, a hardhat light, a coat open (its second worn look)
            if (t.StartsWith("/obj/item/clothing/") && !string.IsNullOrEmpty(e.Def.wornAlt) && !t.StartsWith("/obj/item/clothing/mask/breath") && !t.StartsWith("/obj/item/clothing/mask/gas"))
                return AdjustClothing(c, e);
            if (t.StartsWith("/obj/item/clothing/mask/breath") || t.StartsWith("/obj/item/clothing/mask/gas"))
            {
                e.On = !e.On;
                return e.On ? "Вы сдвигаете маску с лица." : "Вы натягиваете маску обратно.";
            }
            if (IsWeldingVisor(e))
            {
                e.On = !e.On;
                Sfx("button", c.Position);
                return e.On ? "Вы поднимаете сварочный щиток." : "Вы опускаете сварочный щиток.";
            }
            if (t.StartsWith("/obj/item/stack") && e.Amount > 1)
            {
                if (c.Hands[1 - c.ActiveHand] != null && e.Holder == c) return "Освободите вторую руку, чтобы отделить часть.";
                int part = e.Amount / 2;
                ItemEntity split = SpawnItem(e.Def, c.Position, false);
                split.Amount = part;
                e.Amount -= part;
                RemoveFromCell(split);
                if (c.Hands[1 - c.ActiveHand] == null) { c.Hands[1 - c.ActiveHand] = split; split.Holder = c; }
                else { split.Pos = c.Position; AddToCell(split); if (ItemsChanged != null) ItemsChanged(c.Cell); }
                return "Вы отделяете " + part + " шт. от " + e.Def.name + ".";
            }
            if (t.StartsWith("/obj/item/radio/headset"))
            {
                if (!t.Contains("heads")) return e.Def.name + ": громкого режима нет.";
                e.On = !e.On;
                return "Громкий режим гарнитуры " + (e.On ? "включён: ваши слова в рации выделяются." : "выключен.");
            }
            if (e.Def.kind == "gun" && t.Contains("e_gun"))
            {
                e.Mode = 1 - e.Mode;
                Sfx("button", c.Position);
                return e.Def.name + ": режим " + (e.Mode == 0 ? "оглушения (синий)" : "летальный (красный)") + ".";
            }
            if (t.StartsWith("/obj/item/card/id"))
            {
                if (c.Credits < 20) return "На счету меньше 20 кредитов.";
                ItemDef cash = Content.ItemLike("/obj/item/stack/spacecash");
                if (cash == null) return "Наличные недоступны.";
                c.Credits -= 20;
                SpawnItem(cash, c.Position, true);
                return "Вы снимаете со счёта 20 кредитов наличными.";
            }
            return null;
        }

        public static bool IsWeldingVisor(ItemEntity e)
        {
            string t = e.Def.type;
            return t.StartsWith("/obj/item/clothing/head/welding") || t.Contains("weldhat") || t.StartsWith("/obj/item/clothing/mask/gas/welding") || t.StartsWith("/obj/item/clothing/glasses/welding");
        }

        /// <summary>Is the player behind a lowered welding visor (dimmed, grid view; welding does not hurt the eyes)?</summary>
        public static bool BehindVisor(CrewMember c)
        {
            foreach (string s in new[] { "head", "mask", "eyes" })
            {
                ItemEntity e;
                if (c.Worn.TryGetValue(s, out e) && e != null && IsWeldingVisor(e) && !e.On) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ use in hand (attack_self)

        /// <summary>Z: BM attack_self for items that have one. Returns null when the item has nothing special to do.</summary>
        public string UseInHand(CrewMember c, ItemEntity e, out bool openStorage)
        {
            openStorage = false;
            string t = e.Def.type;
            if (IsRcd(e.Def) || IsRpd(e.Def)) return RapidInHand(c, e);   // BM attack_self: modes, loading matter
            if (IsPlumbRcd(e.Def)) return PlumbRcdInHand(c, e);           // the plumbing constructor's blueprints
            if (IsCards(e.Def)) return CardsInHand(c, e);                 // draw from a deck or hand, flip a card
            if (IsPaperPlane(e.Def)) return UnfoldPaperPlane(c, e);       // paperplane.dm attack_self
            if (e.Mail != null && !e.Mail.Opened) return OpenMail(c, e);   // attack_self: the fingerprint scanner
            if (e.Def.storage > 0)
            {
                // BM box attack_self: an empty box folds into cardboard, a full one opens
                ItemUseDef fu = UseOf(e.Def);
                if (fu != null && fu.action == "fold" && e.Contents.Count == 0) return UseByData(c, e);
                openStorage = true;
                return null;
            }
            if (e.Def.kind == "baton") return ToggleBaton(c, e);
            if (e.Def.kind == "id") { string ins = InsertHeldId(c, e); if (ins != null) return ins; }   // the card into the PDA
            string gearUse = GearInHand(c, e);   // health analyzers, door remotes, GPS, crew pinpointers (StationSim.Gear)
            if (gearUse != null) return gearUse;
            if (IsLightReplacer(e.Def)) return LightReplacerInHand(c, e);
            string asm = AssemblyInHand(c, e);   // timers, sensors, igniters, holders (StationSim.Assemblies)
            if (asm != null) return asm;
            if (IsRadio(e.Def)) return ToggleRadioMic(c, e);
            string forged = AssembleForged(c, e);   // a forged head + planks: the weapon (StationSim.Forging)
            if (forged != null) return forged;
            if (e.Def.type == "/obj/item/stack/stone")
            {
                // WhiteMoon stone: rough stone dressed into blocks, one at a time
                UseStack(c, e, 1);
                ItemEntity blk = SpawnItem("/obj/item/stack/sheet/mineral/stone", c.Position);
                if (blk != null) Give(c, blk);
                Sfx("picaxe", c.Position);
                return "Вы обтёсываете камень в блок.";
            }
            string heat = HeatInHand(c, e);   // a beaker over a lit welder or lighter (StationSim.HermitChain)
            if (heat != null) return heat;
            string smoke = SmokingInHand(c, e);   // light a cigarette, tread one out (StationSim.Smoking)
            if (smoke != null) return smoke;
            if (IsFlare(e.Def)) return LightFlare(c, e);   // BM flare: pull the cord once, it burns until the fuel is gone
            if (t.StartsWith("/obj/item/flashlight") || IsPda(e.Def))
            {
                e.On = !e.On;
                Sfx("button", c.Position);
                return e.Def.name + (e.On ? ": свет включён." : ": свет выключен.");
            }
            if (IsWeldingVisor(e))
            {
                e.On = !e.On;
                return e.On ? "Щиток поднят." : "Щиток опущен.";
            }
            if (e.Def.tool == "analyzer") return "Газоанализатор: " + Analyze(c.Cell).Replace("\n", " · ");
            if (e.Def.tool == "welder")
            {
                e.On = !e.On;
                Sfx("button", c.Position);
                return e.On ? "Сварочный аппарат зажжён." : "Сварочный аппарат погашен.";
            }
            // BM attack_self of masks, helmets, hardhats, caps: adjust (their second worn look)
            if (t.StartsWith("/obj/item/clothing/") && !t.StartsWith("/obj/item/clothing/under") && !string.IsNullOrEmpty(e.Def.wornAlt)) return AdjustClothing(c, e);
            return UseByData(c, e);   // BM attack_self from uses.json: toggles, squeaks, figures, dice, chairs
        }

        /// <summary>BM baton attack_self: on only with charge for a hit (cell >= hitcost), sparks as it comes alive.</summary>
        public string ToggleBaton(CrewMember c, ItemEntity e)
        {
            if (!e.On && e.Charge < 100f) { Sfx("button", c.Position); return e.Def.name + " не включается — батарея разряжена."; }
            e.On = !e.On;
            Sfx(e.On ? "sparks" : "button", c.Position);
            if (e.On) Effect("spark", c.Position + new Vector2(0.15f, 0.2f), c.Position, new Color(0.6f, 0.85f, 1f), 0.25f);
            return e.Def.name + (e.On ? " включена." : " выключена.");
        }

        /// <summary>A light the item gives off (flashlights, PDA light, lit welders), with its radius in tiles.</summary>
        public static float ItemLight(ItemEntity e)
        {
            if (e != null && e.Mod != null) return e.Mod.On("flashlight") ? 4f : 0f;   // MOD flashlight module
            if (e == null || !e.On) return 0f;
            string t = e.Def.type;
            if (IsFlare(e.Def)) return 7f;   // BM flare light_range 7
            if (t.StartsWith("/obj/item/flashlight")) return t.Contains("seclite") ? 4.5f : t.Contains("pen") ? 2f : 4f;
            if (IsPda(e.Def)) return 2.5f;   // BM modular computer flashlight, range 2.3
            if (e.Def.tool == "welder") return 1.5f;
            return UseLight(e);   // a lit lighter
        }

        // ------------------------------------------------------------ properties in fights

        /// <summary>Armour of the worn clothes on a zone against a damage kind (0 melee, 1 bullet, 2 laser), percent.</summary>
        public static float ArmorOf(CrewMember c, string zone, int kind)
        {
            string[] slots = zone == "head" ? new[] { "head", "mask" } : zone.EndsWith("arm") ? new[] { "suit", "uniform", "gloves" } : zone.EndsWith("leg") ? new[] { "suit", "uniform", "feet" } : new[] { "suit", "uniform" };
            float a = 0f;
            foreach (string s in slots)
            {
                ItemEntity e;
                if (c.Worn.TryGetValue(s, out e) && e != null && e.Def.armor != null && e.Def.armor.Length > kind) a += e.Def.armor[kind];
            }
            return Mathf.Clamp(a, 0f, 90f);
        }

        /// <summary>Blood gets on the clothes of someone bleeding, and on the hands and gloves of whoever beats them.</summary>
        public void Bloody(CrewMember c, bool hands)
        {
            foreach (string s in hands ? new[] { "gloves" } : new[] { "uniform", "suit", "feet" })
            {
                ItemEntity e;
                if (c.Worn.TryGetValue(s, out e) && e != null) e.Bloody = true;
            }
            if (hands) c.BloodyHands = true;
        }

        public float Slowdown(CrewMember c)
        {
            float s = 0f;
            foreach (ItemEntity e in c.Worn.Values) if (e != null && !(e.Def.type.Contains("magboots") && Gravity)) s += e.Def.slowdown;
            s += LegsMissing(c) * 1.5f;
            if (c.Carrying != null) s += 1f;   // a body on your shoulders   // hopping on one leg, crawling on none
            s += SpeciesSlowdown(c);
            s += c.LiquidSlow;
            s += SlowdownFromArtefacts(c);
            s += c.WeatherSlow;
            s += ModSlowdown(c);
            s += DamageSlowdown(c);
            s += ColdSlowdown(c);
            return Mathf.Clamp(s, -0.5f, 3.5f);
        }

        /// <summary>BM human/updatehealth: from 40 points of missing health (or stamina loss over 39) the wounded slow down by deficiency / 75.</summary>
        public static float DamageSlowdown(CrewMember c)
        {
            if (c.IsSilicon) return 0f;
            float deficiency = Mathf.Max(c.Damage, Mathf.Max(0f, c.StaminaLoss - 39f));
            return deficiency >= 40f ? deficiency / 75f : 0f;
        }
    }
}
