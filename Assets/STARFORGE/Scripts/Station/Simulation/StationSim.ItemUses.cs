using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>One BM attack_self behaviour (Tools/import_uses.py → Resources/Data/uses.json).</summary>
    [System.Serializable]
    public class ItemUseDef
    {
        public string type, action, result, text, title, sound, soundOff, onText, offText;
        public string[] lines = new string[0];
        public int sides;
        public float forceOn, throwforceOn, light;
        public bool sharpOn;
    }

    [System.Serializable] class ItemUseFile { public ItemUseDef[] uses = new ItemUseDef[0]; }

    /// <summary>
    /// What BM items do in hand, from BM's own vars: transforming weapons and lighters switch on (force_on,
    /// throwforce_on, the "on" sprite, their sounds), plushies squeak, action figures say their line, dice roll their
    /// sides, coins flip, an empty box folds into cardboard, a folded chair stands up as its structure.
    /// </summary>
    public partial class StationSim
    {
        static Dictionary<string, ItemUseDef> useByType;

        public static ItemUseDef UseOf(ItemDef d)
        {
            if (useByType == null)
            {
                useByType = new Dictionary<string, ItemUseDef>();
                TextAsset t = Resources.Load<TextAsset>("Data/uses");
                if (t != null) foreach (ItemUseDef u in JsonUtility.FromJson<ItemUseFile>(t.text).uses) useByType[u.type] = u;
            }
            ItemUseDef r;
            return d != null && useByType.TryGetValue(d.type, out r) ? r : null;
        }

        /// <summary>The force an item hits with now: BM transforming weapons use force_on while active.</summary>
        public static float ForceOf(ItemEntity e)
        {
            if (e == null) return 0f;
            if (e.On) { ItemUseDef u = UseOf(e.Def); if (u != null && u.action == "toggle" && u.forceOn > 0f) return u.forceOn; }
            return e.Def.force;
        }

        public static float ThrowForceOf(ItemEntity e)
        {
            if (e == null) return 0f;
            if (e.On) { ItemUseDef u = UseOf(e.Def); if (u != null && u.action == "toggle" && u.throwforceOn > 0f) return u.throwforceOn; }
            return e.Def.throwforce;
        }

        public static bool SharpOf(ItemEntity e)
        {
            if (e == null) return false;
            if (e.On) { ItemUseDef u = UseOf(e.Def); if (u != null && u.sharpOn) return true; }
            return e.Def.sharp;
        }

        /// <summary>BM attack_self for the items uses.json describes; null when the item has none of these.</summary>
        string UseByData(CrewMember c, ItemEntity e)
        {
            ItemUseDef u = UseOf(e.Def);
            if (u == null) return null;
            switch (u.action)
            {
                case "toggle":
                    e.On = !e.On;
                    string snd = e.On ? u.sound : u.soundOff;
                    Sfx(string.IsNullOrEmpty(snd) ? "button" : snd, c.Position);
                    if (ItemsChanged != null) ItemsChanged(c.Cell);
                    return e.Def.name + " " + (e.On ? (u.onText ?? "включается") : (u.offText ?? "выключается")) + (e.On && u.forceOn > e.Def.force ? " (урон " + u.forceOn + ")." : ".");
                case "squeak":
                    if (u.lines.Length > 0) Sfx(u.lines[rng.Next(u.lines.Length)], c.Position);
                    return e.Def.name + " пищит.";
                case "say":
                    string line = u.lines.Length > 0 ? u.lines[rng.Next(u.lines.Length)] : "...";
                    Say(c, "«" + line + "» — " + e.Def.name + ".");
                    return null;
                case "roll":
                    if (u.sides > 0)
                    {
                        int n = 1 + rng.Next(u.sides);
                        Notice(c.FirstName + " бросает " + e.Def.name + ": выпало " + n + (n == u.sides ? " — максимум!" : n == 1 ? " — единица." : "."), c);
                        Sfx("rustle2", c.Position);
                        return "Выпало " + n + " из " + u.sides + ".";
                    }
                    string side = u.lines.Length > 0 ? u.lines[rng.Next(u.lines.Length)] : "heads";
                    string ru = side == "heads" ? "орёл" : side == "tails" ? "решка" : side;
                    Notice(c.FirstName + " подбрасывает " + e.Def.name + ": " + ru + ".", c);
                    return "Выпало: " + ru + ".";
                case "read":
                    return e.Def.name + ": " + (u.text.Length > 300 ? u.text.Substring(0, 300) + "…" : u.text);
                case "fold":
                    if (e.Contents.Count > 0) return "Сначала опустошите " + e.Def.name.ToLowerInvariant() + ".";
                    ItemDef res = Content.Item(u.result);
                    if (res == null) return null;
                    int hand = System.Array.IndexOf(c.Hands, e);
                    Destroy(e);
                    ItemEntity sheet = SpawnItem(res, c.Position, true);
                    if (hand >= 0 && c.Hands[hand] == null) { c.Hands[hand] = sheet; sheet.Holder = c; RemoveFromCell(sheet); }
                    Sfx("rustle1", c.Position);
                    return "Вы складываете коробку: " + res.name + ".";
                case "deploy":
                    StructureTemplate tpl = TemplateFor(u.result);
                    if (tpl == null) return null;
                    Int2 at = Cell(c.Position + FacingVec(c.Facing));
                    if (Map.IsSolid(at.x, at.y) || MachineAt(at) != null) at = c.Cell;
                    string err = PlaceStructure(tpl, at, c.Facing == 0 ? 2 : c.Facing == 1 ? 1 : c.Facing == 2 ? 4 : 8);
                    if (err != null) return err;
                    Destroy(e);
                    return "Вы раскладываете: " + tpl.name + ".";
            }
            return null;
        }

        /// <summary>BM adjust (adjustmask, weldingvisortoggle, hardhat light, flipping a cap, opening a coat): the clothing's
        /// second worn look (import_content wornAlt) on or off.</summary>
        public string AdjustClothing(CrewMember c, ItemEntity e)
        {
            if (e == null || string.IsNullOrEmpty(e.Def.wornAlt)) return null;
            e.Rolled = !e.Rolled;
            string t = e.Def.type, n = e.Def.name;
            Sfx("rustle1", c.Position);
            if (t.Contains("/hardhat")) return e.Rolled ? "Фонарь каски включён." : "Фонарь каски выключен.";
            if (t.Contains("/mask/")) return e.Rolled ? "Вы спускаете " + n + " с лица." : "Вы надеваете " + n + " на лицо.";
            if (t.Contains("/head/welding") || t.Contains("/glasses/welding") || t.Contains("visor")) return e.Rolled ? "Щиток поднят." : "Щиток опущен.";
            if (t.Contains("/soft")) return e.Rolled ? "Вы разворачиваете " + n + " козырьком назад." : "Вы разворачиваете " + n + " козырьком вперёд.";
            if (t.Contains("/suit/")) return e.Rolled ? "Вы расстёгиваете " + n + "." : "Вы застёгиваете " + n + ".";
            return "Вы поправляете " + n + ".";
        }

        /// <summary>The light an item with a BM toggle gives while on (a lit lighter).</summary>
        public static float UseLight(ItemEntity e)
        {
            if (e != null && e.Rolled && e.Def.type.Contains("/hardhat")) return 4f;   // BM hardhat light (brightness_on 4)
            if (e == null || !e.On) return 0f;
            ItemUseDef u = UseOf(e.Def);
            return u != null ? u.light : 0f;
        }
    }
}
