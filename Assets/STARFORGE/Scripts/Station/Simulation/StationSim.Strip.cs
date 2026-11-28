using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Taking things off someone (BM datum/strippable): drag the body onto yourself, pick a slot, and after strip_delay
    /// (4 s, the hands 2 s) the item is in your hand. A conscious target sees it and resists the theft; witnesses report it.
    /// </summary>
    public partial class StationSim
    {
        public static readonly string[] StripSlots = { "head", "mask", "eyes", "ears", "suit", "uniform", "gloves", "feet", "belt", "id", "back", "suit_storage", "neck" };
        public static readonly string[] StripSlotNames = { "Голова", "Маска", "Глаза", "Уши", "Костюм", "Форма", "Перчатки", "Обувь", "Пояс", "ID-карта", "Спина", "Хранилище", "Шея" };

        public static float StripDelay(string slot) { return slot.StartsWith("hand") ? 2f : 4f; }

        /// <summary>What is in a slot of the target: "hand0" / "hand1" or a worn slot.</summary>
        public static ItemEntity StripItemIn(CrewMember t, string slot)
        {
            if (slot == "hand0") return t.Hands[0];
            if (slot == "hand1") return t.Hands.Length > 1 ? t.Hands[1] : null;
            ItemEntity e;
            return t.Worn.TryGetValue(slot, out e) ? e : null;
        }

        public bool CanStrip(CrewMember thief, CrewMember t)
        {
            return thief != t && t != null && !t.IsSilicon && (t.Position - thief.Position).magnitude <= 1.7f && HandsFree(thief);
        }

        /// <summary>The strip itself, after the delay: the item goes to the thief's free hand (or at their feet).</summary>
        public string StripItem(CrewMember thief, CrewMember t, string slot)
        {
            if (!CanStrip(thief, t)) return "Слишком далеко.";
            ItemEntity e = StripItemIn(t, slot);
            if (e == null) return "Там уже ничего нет.";
            if (thief.HeldItem != null) return "Рука занята.";
            ModSuitState m = WornMod(t);
            if (m != null && System.Array.IndexOf(m.Parts, e) >= 0) return "Это часть MOD — сначала снимите сам костюм со спины.";
            if (slot.StartsWith("hand")) t.Hands[slot == "hand0" ? 0 : 1] = null;
            else
            {
                t.Worn.Remove(slot);
                if (slot == "back") OnBackOff(t, e);
            }
            e.Holder = null;
            Give(thief, e);
            Sfx("rustle1", t.Position);
            bool awake = !t.Dead && !t.Critical && t.CanAct;
            if (awake && !t.IsPlayer) { t.ChangeOpinion(thief, -30f); Say(t, "Эй! Отдай " + e.Def.name + "!"); }
            if (!t.Dead) ReportCrime(thief, CrimeKind.Theft, "снял(а) " + e.Def.name + " с " + t.Name, 1);
            return "Вы сняли " + e.Def.name + " с " + (t.Dead ? "тела " : "") + t.FirstName + ".";
        }

        /// <summary>Harm intent on an item (BM attacked_by on an obj): a swing with the attack animation, the hit sound, a knock
        /// of a few pixels; glassware and light bulbs shatter.</summary>
        public void HitItem(CrewMember a, ItemEntity e, ItemEntity weapon)
        {
            Vector2 dir = (e.Pos - a.Position).sqrMagnitude > 0.0001f ? (e.Pos - a.Position).normalized : FacingVec(a.Facing);
            a.SetFacing(dir);
            a.AttackAnim = 0.22f;
            a.AttackDir = dir;
            a.AttackRanged = false;
            float force = weapon != null ? weapon.Def.force : 3f;
            Sfx(weapon != null ? "genhit" : "punch", e.Pos);
            Effect("spark", e.Pos, e.Pos, new Color(1f, 0.9f, 0.7f), 0.15f);
            string t = e.Def.type;
            bool fragile = t.Contains("/reagent_containers/glass/") || t.Contains("/drinks/bottle") || t.Contains("/light/bulb") || t.Contains("/light/tube");
            if (fragile && force >= 5f)
            {
                Vector2 at = e.Pos;
                Destroy(e);
                SpawnItem("/obj/item/shard", at);
                Sfx("glassbreak1", at);
                Notice(a.FirstName + " разбивает " + e.Def.name + ".", a);
                return;
            }
            if (e.Def.anchored || Map.IsTable(Cell(e.Pos).x, Cell(e.Pos).y)) return;
            Int2 from = Cell(e.Pos);
            Vector2 to = e.Pos + dir * Mathf.Clamp(force / 60f, 0.05f, 0.25f);
            Int2 tc = Cell(to);
            if (tc != from && (Map.IsSolid(tc.x, tc.y) || Map.EdgeBlocked(from.x, from.y, tc.x, tc.y))) return;
            RemoveFromCell(e);
            e.Pos = to;
            AddToCell(e);
            if (ItemsChanged != null) { ItemsChanged(from); ItemsChanged(tc); }
        }

        /// <summary>The visible slots of a person for the strip panel, in BM order: hands first.</summary>
        public static List<KeyValuePair<string, string>> StripList(CrewMember t)
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            l.Add(new KeyValuePair<string, string>("hand0", "Левая рука"));
            l.Add(new KeyValuePair<string, string>("hand1", "Правая рука"));
            for (int i = 0; i < StripSlots.Length; i++) l.Add(new KeyValuePair<string, string>(StripSlots[i], StripSlotNames[i]));
            return l;
        }
    }
}
