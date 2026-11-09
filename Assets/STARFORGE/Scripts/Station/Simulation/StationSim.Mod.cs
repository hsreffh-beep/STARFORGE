using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>A BM /datum/mod_theme (Tools/import_mod.py).</summary>
    [Serializable]
    public class ModThemeDef
    {
        public string id, type, name, desc, skin, plating;
        public int[] armor = new int[3];
        public int complexityMax = 18;
        public float cellDrain = 5f, slowdownInactive = 1.1f, slowdownActive;
        public string[] inbuilt = new string[0], blacklist = new string[0];
    }

    /// <summary>A BM /obj/item/mod/module: complexity, how it works (passive, usable, toggle, active) and what it costs a second / a use.</summary>
    [Serializable]
    public class ModModuleDef
    {
        public string type, name, desc, kind = "passive";
        public int complexity;
        public float idle, active, use, cooldown;
        public bool removable = true;
        public string[] incompatible = new string[0];
    }

    [Serializable] public class ModStepDef { public string step, wants, label; }
    [Serializable] public class ModRulesDef { public float stepTime = 0.9f; public int complexityMax = 18; public float cellDrain = 5f; }

    [Serializable]
    class ModFile
    {
        public ModThemeDef[] themes = new ModThemeDef[0];
        public ModModuleDef[] modules = new ModModuleDef[0];
        public ModStepDef[] steps = new ModStepDef[0];
        public ModRulesDef rules = new ModRulesDef();
    }

    public static class Mods
    {
        static ModFile data;
        public static readonly string[] Pieces = { "helmet", "chestplate", "gauntlets", "boots" };
        public static readonly string[] PieceSlots = { "head", "suit", "gloves", "feet" };
        public static readonly string[] PieceNames = { "Шлем", "Нагрудник", "Перчатки", "Ботинки" };
        static readonly string[] PiecePath = { "/obj/item/clothing/head/mod/", "/obj/item/clothing/suit/mod/", "/obj/item/clothing/gloves/mod/", "/obj/item/clothing/shoes/mod/" };
        /// <summary>Modules whose effect STARFORGE runs (the others install, cost power and show, like the rest of the BM list).</summary>
        public static readonly string[] Working = { "flashlight", "magboot", "t_ray", "meson", "storage", "jetpack", "noslip", "welding", "rad_protection", "emp_shield" };

        static void Load()
        {
            if (data != null) return;
            TextAsset t = Resources.Load<TextAsset>("Data/mod");
            data = t != null ? JsonUtility.FromJson<ModFile>(t.text) : new ModFile();
            if (t == null) Debug.LogError("STARFORGE: missing Resources/Data/mod");
            // BM: the theme's armour is shared by every piece
            foreach (ModThemeDef th in data.themes)
                for (int i = 0; i < 4; i++)
                    foreach (string suf in new[] { "", "/sealed" })
                    {
                        ItemDef d = ContentDB.Instance.Item(PiecePath[i] + th.id + suf);
                        if (d != null) d.armor = (int[])th.armor.Clone();
                    }
        }

        public static ModThemeDef[] Themes { get { Load(); return data.themes; } }
        public static ModModuleDef[] Modules { get { Load(); return data.modules; } }
        public static ModStepDef[] Steps { get { Load(); return data.steps; } }
        public static ModRulesDef Rules { get { Load(); return data.rules; } }

        public static ModThemeDef Theme(string id) { foreach (ModThemeDef t in Themes) if (t.id == id) return t; return null; }
        public static ModThemeDef ThemeByPlating(string type) { foreach (ModThemeDef t in Themes) if (t.plating == type) return t; return null; }
        public static ModModuleDef Module(string type) { foreach (ModModuleDef m in Modules) if (m.type == type) return m; return null; }
        public static string PieceType(int i, ModThemeDef th, bool sealedPiece) { return PiecePath[i] + th.id + (sealedPiece ? "/sealed" : ""); }
        public static string ControlType(ModThemeDef th, bool sealedSuit) { return "/obj/item/mod/control/" + th.id + (sealedSuit ? "/sealed" : ""); }
        public static string Short(ModModuleDef m) { return m.type.Substring(m.type.LastIndexOf('/') + 1); }
        public static bool Works(ModModuleDef m) { string s = Short(m); return Array.IndexOf(Working, s) >= 0 || m.type.Contains("/storage"); }
    }

    public class ModModuleState
    {
        public ModModuleDef Def;
        public ItemEntity Item;     // the module item, given back when it is pried out
        public bool Active;
        public float ReadyAt;
    }

    /// <summary>/obj/item/mod/control: theme, cell, modules, the four pieces and whether they are out, sealing state.</summary>
    public class ModSuitState
    {
        public ModThemeDef Theme;
        public bool Open, Active;
        public int Sealing;          // 0 idle, +1..+4 sealing (boots, gauntlets, chestplate, helmet), -1..-4 unsealing
        public float StepTimer;
        public ItemEntity Cell;
        public readonly List<ModModuleState> Modules = new List<ModModuleState>();
        public readonly ItemEntity[] Parts = new ItemEntity[4];
        public readonly bool[] Deployed = new bool[4];
        public readonly ItemEntity[] Overslot = new ItemEntity[4];   // what was worn in the slot before the piece went over it
        public CrewMember Wearer;
        public int Complexity { get { int n = 0; foreach (ModModuleState m in Modules) n += m.Def.complexity; return n; } }
        public bool Activating { get { return Sealing != 0; } }
        public ModModuleState Get(string shortName) { return Modules.Find(m => Mods.Short(m.Def) == shortName || (shortName == "storage" && m.Def.type.Contains("/storage"))); }
        public bool On(string shortName) { ModModuleState m = Get(shortName); return m != null && Active && (m.Active || m.Def.kind == "passive" || m.Def.kind == "usable"); }
    }

    public partial class StationSim
    {
        // ------------------------------------------------------------ hand assembly (mod_construction.dm)

        public static bool IsModShell(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/mod/construction/shell"); }
        public static string ShellStep(ItemDef d) { return d.type == "/obj/item/mod/construction/shell" ? "start" : d.type.Substring("/obj/item/mod/construction/shell/".Length); }
        public static ModSuitState ModOf(ItemEntity e) { return e != null ? e.Mod : null; }

        /// <summary>The MOD on someone's back, if any.</summary>
        public static ModSuitState WornMod(CrewMember c)
        {
            ItemEntity b;
            return c != null && c.Worn.TryGetValue("back", out b) && b != null ? b.Mod : null;
        }

        void SetDef(ItemEntity e, string type)
        {
            ItemDef d = Content.Item(type);
            if (d == null) return;
            e.Def = d;
            if (e.Holder == null && e.InItem == null && e.Container == null && ItemsChanged != null) ItemsChanged(Cell(e.Pos));
        }

        void GiveBack(CrewMember c, string type, Vector2 at)
        {
            ItemDef d = Content.Item(type);
            if (d == null) return;
            ItemEntity e = SpawnItem(d, at, true);
            if (c != null) PickUp(c, e);
        }

        static bool IsTool(ItemEntity h, string tool) { return h != null && h.Def.tool == tool; }

        /// <summary>Something in the hand used on a MOD shell or a MOD control unit (attackby, screwdriver_act, crowbar_act).
        /// Returns null when the item has nothing to do with MODs, otherwise the message (empty: done silently).</summary>
        public string ModUse(CrewMember c, ItemEntity held, ItemEntity target)
        {
            if (target == null || held == null || held == target) return null;
            if (IsModShell(target.Def)) return ShellUse(c, held, target);
            if (target.Mod != null) return ControlUse(c, held, target);
            return RoboUse(c, held, target);   // cyborg endoskeleton, robot chest / head, MMI
        }

        string ShellUse(CrewMember c, ItemEntity h, ItemEntity shell)
        {
            string step = ShellStep(shell.Def);
            string P = "/obj/item/mod/construction/";
            Vector2 at = shell.Holder != null ? shell.Holder.Position : shell.Pos;
            Func<string, string, string> part = (wants, next) =>
            {
                if (!h.Def.type.StartsWith(P + wants)) return null;
                Destroy(h);
                SetDef(shell, P + "shell/" + next);
                Sfx("rustle1", at);
                return "";
            };
            Func<string, string> tool = next => { SetDef(shell, P + "shell/" + next); Sfx("screwdriver", at); return ""; };
            switch (step)
            {
                case "start": return part("core", "core") ?? "Нужно ядро MOD (MOD core).";
                case "core":
                    if (IsTool(h, "screwdriver")) return tool("screwed_core");
                    if (IsTool(h, "crowbar")) { SetDef(shell, P + "shell"); GiveBack(c, P + "core", at); return "Ядро вынуто."; }
                    return "Ядро болтается — закрутите отвёрткой.";
                case "screwed_core":
                    if (IsTool(h, "screwdriver")) return tool("core");
                    return part("helmet", "helmet") ?? "Не хватает шлема.";
                case "helmet":
                    if (IsTool(h, "crowbar")) { SetDef(shell, P + "shell/screwed_core"); GiveBack(c, P + "helmet", at); return "Шлем снят."; }
                    return part("chestplate", "chestplate") ?? "Не хватает нагрудника.";
                case "chestplate":
                    if (IsTool(h, "crowbar")) { SetDef(shell, P + "shell/helmet"); GiveBack(c, P + "chestplate", at); return "Нагрудник снят."; }
                    return part("gauntlets", "gauntlets") ?? "Не хватает перчаток.";
                case "gauntlets":
                    if (IsTool(h, "crowbar")) { SetDef(shell, P + "shell/chestplate"); GiveBack(c, P + "gauntlets", at); return "Перчатки сняты."; }
                    return part("boots", "boots") ?? "Не хватает ботинок.";
                case "boots":
                    if (IsTool(h, "wrench")) { SetDef(shell, P + "shell/wrenched_assembly"); Sfx("ratchet", at); return ""; }
                    if (IsTool(h, "crowbar")) { SetDef(shell, P + "shell/gauntlets"); GiveBack(c, P + "boots", at); return "Ботинки сняты."; }
                    return "Сборка не закреплена — нужен гаечный ключ.";
                case "wrenched_assembly":
                    if (IsTool(h, "screwdriver")) return tool("screwed_assembly");
                    if (IsTool(h, "wrench")) { SetDef(shell, P + "shell/boots"); Sfx("ratchet", at); return ""; }
                    return "Сборка болтается — закрутите отвёрткой.";
                case "screwed_assembly":
                {
                    if (!h.Def.type.StartsWith(P + "armor")) return IsTool(h, "screwdriver") ? "" : "Осталась внешняя броня (MOD external plating).";
                    ModThemeDef th = Mods.ThemeByPlating(h.Def.type) ?? Mods.Theme("standard");
                    Destroy(h);
                    CrewMember holder = shell.Holder;
                    Destroy(shell);
                    ItemEntity suit = MakeModSuit(th, at);
                    if (holder != null) PickUp(holder, suit);
                    Sfx("rustle1", at);
                    return "MODsuit «" + th.name + "» собран. Наденьте его на спину и разверните части.";
                }
            }
            return null;
        }

        /// <summary>new /obj/item/mod/control(theme): the four pieces inside, the theme's inbuilt modules, no cell.</summary>
        public ItemEntity MakeModSuit(ModThemeDef th, Vector2 at)
        {
            ItemDef d = Content.Item(Mods.ControlType(th, false));
            if (d == null) return null;
            ItemEntity e = SpawnItem(d, at, true);
            ModSuitState m = new ModSuitState { Theme = th };
            e.Mod = m;
            for (int i = 0; i < 4; i++)
            {
                ItemDef pd = Content.Item(Mods.PieceType(i, th, false));
                if (pd != null) m.Parts[i] = new ItemEntity { Id = nextItemId++, Def = pd };
            }
            foreach (string t in th.inbuilt)
            {
                ModModuleDef md = Mods.Module(t);
                if (md != null) m.Modules.Add(new ModModuleState { Def = md });
            }
            return e;
        }

        string ControlUse(CrewMember c, ItemEntity h, ItemEntity ctl)
        {
            ModSuitState m = ctl.Mod;
            if (IsTool(h, "screwdriver"))
            {
                if (m.Active || m.Activating) return "Сначала выключите костюм.";
                m.Open = !m.Open;
                Sfx("screwdriver", c.Position);
                return m.Open ? "Панель MOD открыта: можно ставить модули и батарею, ломом — снять модуль." : "Панель MOD закрыта.";
            }
            if (h.Def.type.StartsWith("/obj/item/mod/module/"))
            {
                if (!m.Open) return "Сначала откройте панель отвёрткой.";
                return InstallModule(m, h);
            }
            if (h.Def.kind == "cell")
            {
                if (!m.Open) return "Сначала откройте панель отвёрткой.";
                ItemEntity old = m.Cell;
                Unhold(c, h);
                RemoveFromCell(h);
                Items.Remove(h);
                if (h.Charge == 1000f) h.Charge = CellMax(h.Def);   // a fresh cell is full
                m.Cell = h;
                if (old != null) { Items.Add(old); old.Pos = c.Position; PickUp(c, old); }
                Sfx("button", c.Position);
                return "Батарея установлена: " + Mathf.RoundToInt(h.Charge) + " / " + CellMax(h.Def) + ".";
            }
            if (IsTool(h, "crowbar"))
            {
                if (!m.Open) return "Сначала откройте панель отвёрткой.";
                ModModuleState last = m.Modules.FindLast(x => x.Def.removable);
                if (last == null) return "Снимать нечего.";
                return UninstallModule(c, m, last);
            }
            return null;
        }

        /// <summary>BM stock cell maxcharge by type.</summary>
        public static float CellMax(ItemDef d)
        {
            string t = d.type;
            if (t.Contains("bluespace")) return 40000f;
            if (t.Contains("hyper")) return 30000f;
            if (t.Contains("super")) return 20000f;
            if (t.Contains("high")) return 10000f;
            return 1000f;
        }

        /// <summary>install(): no incompatible module, not on the theme's blacklist, within complexity_max.</summary>
        public string InstallModule(ModSuitState m, ItemEntity item)
        {
            ModModuleDef md = Mods.Module(item.Def.type);
            if (md == null) return "Это не модуль MOD.";
            foreach (ModModuleState o in m.Modules)
                if (Array.IndexOf(o.Def.incompatible, md.type) >= 0 || Array.IndexOf(md.incompatible, o.Def.type) >= 0 || o.Def.type == md.type)
                    return md.name + " несовместим с " + o.Def.name + ".";
            if (Array.IndexOf(m.Theme.blacklist, md.type) >= 0) return "Этот костюм не принимает " + md.name + ".";
            if (m.Complexity + md.complexity > m.Theme.complexityMax) return "Слишком сложно: " + (m.Complexity + md.complexity) + " из " + m.Theme.complexityMax + ".";
            if (item.Holder != null) Unhold(item.Holder, item);
            RemoveFromCell(item);
            Items.Remove(item);
            m.Modules.Add(new ModModuleState { Def = md, Item = item });
            return md.name + " установлен (сложность " + m.Complexity + "/" + m.Theme.complexityMax + ").";
        }

        public string UninstallModule(CrewMember c, ModSuitState m, ModModuleState mod)
        {
            if (!m.Open) return "Сначала откройте панель отвёрткой.";
            if (!mod.Def.removable) return mod.Def.name + " встроен в костюм.";
            m.Modules.Remove(mod);
            ItemEntity it = mod.Item;
            if (it == null) { ItemDef d = Content.Item(mod.Def.type); if (d != null) it = new ItemEntity { Id = nextItemId++, Def = d }; }
            if (it != null) { it.Pos = c.Position; Items.Add(it); AddToCell(it); PickUp(c, it); }
            Sfx("crowbar", c.Position);
            return mod.Def.name + " снят.";
        }

        // ------------------------------------------------------------ wearing it (mod_activation.dm)

        /// <summary>deploy(): the piece goes onto its slot; what was worn there rides inside it (overslot).</summary>
        public string ModDeploy(CrewMember c, int i)
        {
            ModSuitState m = WornMod(c);
            if (m == null) return "MOD не надет на спину.";
            if (m.Deployed[i]) return null;
            if ((m.Active || m.Activating) && i != 0) return "Сначала выключите костюм.";
            ItemEntity piece = m.Parts[i];
            if (piece == null) return null;
            string slot = Mods.PieceSlots[i];
            ItemEntity old;
            if (c.Worn.TryGetValue(slot, out old) && old != null) { c.Worn.Remove(slot); old.Holder = null; m.Overslot[i] = old; }
            if (i == 1)   // suit storage hangs off the chestplate
            {
                ItemEntity st;
                if (c.Worn.TryGetValue("suit_storage", out st) && st != null && old == null) { c.Worn.Remove("suit_storage"); st.Holder = null; Give(c, st); }
            }
            c.Worn[slot] = piece;
            piece.Holder = c;
            m.Deployed[i] = true;
            if (m.Active) SetDef(piece, Mods.PieceType(i, m.Theme, true));
            Sfx("hiss", c.Position);
            return null;
        }

        /// <summary>conceal(): the piece comes back into the control unit and the overslot item returns to the slot.</summary>
        public string ModRetract(CrewMember c, int i)
        {
            ModSuitState m = c != null ? WornMod(c) : null;
            if (m == null || !m.Deployed[i]) return null;
            if ((m.Active || m.Activating) && i != 0) return "Сначала выключите костюм.";
            RetractPiece(c, m, i);
            return null;
        }

        void RetractPiece(CrewMember c, ModSuitState m, int i)
        {
            string slot = Mods.PieceSlots[i];
            ItemEntity piece = m.Parts[i];
            if (c != null)
            {
                ItemEntity cur;
                if (c.Worn.TryGetValue(slot, out cur) && cur == piece) c.Worn.Remove(slot);
                if (m.Overslot[i] != null) { c.Worn[slot] = m.Overslot[i]; m.Overslot[i].Holder = c; m.Overslot[i] = null; }
            }
            if (piece != null) { piece.Holder = null; SetDef(piece, Mods.PieceType(i, m.Theme, false)); }
            m.Deployed[i] = false;
        }

        public void ModDeployAll(CrewMember c) { for (int i = 0; i < 4; i++) ModDeploy(c, i); }
        public void ModRetractAll(CrewMember c) { for (int i = 0; i < 4; i++) ModRetract(c, i); }

        /// <summary>toggle_activate(): needs every piece but the helmet out (BlueMoon), a charged cell and the panel shut; then
        /// boots, gauntlets, chestplate, helmet seal one by one, activation_step_time apart.</summary>
        public string ModToggleActivate(CrewMember c)
        {
            ModSuitState m = WornMod(c);
            if (m == null) return "MOD не надет на спину.";
            if (m.Activating) return "Костюм уже " + (m.Sealing > 0 ? "запускается." : "выключается.");
            if (!m.Active)
            {
                for (int i = 1; i < 4; i++) if (!m.Deployed[i]) return "Сначала разверните все части (кроме шлема).";
                if (m.Cell == null || m.Cell.Charge <= 0f) return "Нет заряда: вставьте батарею (панель → отвёртка).";
                if (m.Open) return "Закройте панель отвёрткой.";
                m.Sealing = 1;
            }
            else m.Sealing = -1;
            m.StepTimer = Mods.Rules.stepTime;
            foreach (ModModuleState md in m.Modules) if (md.Active) md.Active = false;
            Sfx("hiss", c.Position);
            return m.Sealing > 0 ? "MODsuit запускается…" : "MODsuit выключается…";
        }

        static readonly int[] SealOrder = { 3, 2, 1, 0 };   // boots, gauntlets, chestplate, helmet

        void FinishSeal(CrewMember c, ModSuitState m, bool on)
        {
            m.Active = on;
            m.Sealing = 0;
            ItemEntity ctl;
            if (c.Worn.TryGetValue("back", out ctl) && ctl != null) SetDef(ctl, Mods.ControlType(m.Theme, on));
            if (c.IsPlayer) Notice(on ? "Системы запущены. Части загерметизированы. Добро пожаловать, " + c.FirstName + "." : "Системы выключены. Части разгерметизированы. До свидания, " + c.FirstName + ".");
        }

        /// <summary>Per tick for every worn MOD: sealing steps; while active the cell pays cell_drain plus each module's idle or active
        /// cost a second; an empty cell shuts the suit down at once (force_deactivate).</summary>
        void TickMods(float dt)
        {
            foreach (CrewMember c in Crew)
            {
                ModSuitState m = WornMod(c);
                if (m == null) continue;
                m.Wearer = c;
                if (m.Activating)
                {
                    m.StepTimer -= dt;
                    if (m.StepTimer > 0f) continue;
                    m.StepTimer = Mods.Rules.stepTime;
                    int k = Mathf.Abs(m.Sealing) - 1;
                    if (k < 4)
                    {
                        int i = SealOrder[k];
                        if (m.Deployed[i]) SetDef(m.Parts[i], Mods.PieceType(i, m.Theme, m.Sealing > 0));
                        m.Sealing += m.Sealing > 0 ? 1 : -1;
                        Sfx("hiss", c.Position);
                        continue;
                    }
                    FinishSeal(c, m, m.Sealing > 0);
                    continue;
                }
                if (!m.Active || m.Cell == null) continue;
                float drain = m.Theme.cellDrain;
                foreach (ModModuleState md in m.Modules) drain += md.Active ? md.Def.active : md.Def.idle;
                m.Cell.Charge = Mathf.Max(0f, m.Cell.Charge - drain * dt);
                if (m.Cell.Charge <= 0f) ForceDeactivate(c, m);
            }
        }

        void ForceDeactivate(CrewMember c, ModSuitState m)
        {
            for (int i = 0; i < 4; i++) if (m.Deployed[i]) SetDef(m.Parts[i], Mods.PieceType(i, m.Theme, false));
            foreach (ModModuleState md in m.Modules) md.Active = false;
            FinishSeal(c, m, false);
            if (c.IsPlayer) Notice("Заряд кончился — MODsuit отключился.");
        }

        /// <summary>The MOD comes off the back: pieces retract, the suit shuts down.</summary>
        void OnModRemoved(CrewMember c, ItemEntity ctl)
        {
            ModSuitState m = ctl.Mod;
            if (m == null) return;
            if (m.Active || m.Activating) { for (int i = 0; i < 4; i++) if (m.Deployed[i]) SetDef(m.Parts[i], Mods.PieceType(i, m.Theme, false)); m.Active = false; m.Sealing = 0; SetDef(ctl, Mods.ControlType(m.Theme, false)); }
            for (int i = 0; i < 4; i++) if (m.Deployed[i]) RetractPiece(c, m, i);
            foreach (ModModuleState md in m.Modules) md.Active = false;
            m.Wearer = null;
        }

        /// <summary>A toggle / active module switched on or off from the panel (on_activation / on_deactivation), use_power_cost
        /// for usable ones; most need the suit active (allowed_inactive aside).</summary>
        public string ModToggleModule(CrewMember c, ModModuleState md)
        {
            ModSuitState m = WornMod(c);
            if (m == null || !m.Modules.Contains(md)) return null;
            if (!m.Active) return "Сначала активируйте костюм.";
            if (md.Def.kind == "passive") return md.Def.name + " работает сам, пока костюм активен.";
            if (md.ReadyAt > Elapsed) return "Перезарядка…";
            if (md.Def.kind == "usable")
            {
                if (m.Cell == null || m.Cell.Charge < md.Def.use) return "Не хватает заряда.";
                m.Cell.Charge -= md.Def.use;
                md.ReadyAt = Elapsed + md.Def.cooldown;
                return md.Def.type.Contains("/storage") ? "Хранилище костюма — слот спины." : md.Def.name + ": использовано.";
            }
            md.Active = !md.Active;
            md.ReadyAt = Elapsed + md.Def.cooldown;
            Sfx("button", c.Position);
            return null;
        }

        // ------------------------------------------------------------ module effects

        /// <summary>Slowdown of the deployed pieces: slowdown_active / slowdown_inactive spread over the four parts (update_speed).</summary>
        public static float ModSlowdown(CrewMember c)
        {
            ModSuitState m = WornMod(c);
            if (m == null) return 0f;
            int n = 0;
            for (int i = 0; i < 4; i++) if (m.Deployed[i]) n++;
            return (m.Active ? m.Theme.slowdownActive : m.Theme.slowdownInactive) * n / 4f;
        }

        public static bool ModOn(CrewMember c, string module) { ModSuitState m = WornMod(c); return m != null && m.On(module); }

        /// <summary>Slots in the back: a bag holds 12, a MOD with a storage module as many (STORAGE_VOLUME_BACKPACK), a bare MOD none.</summary>
        public static int BackCapacity(CrewMember c)
        {
            ItemEntity b;
            if (!c.Worn.TryGetValue("back", out b) || b == null) return 0;
            if (b.Mod != null) return b.Mod.Get("storage") != null ? 12 : 0;
            return 12;
        }
    }
}
