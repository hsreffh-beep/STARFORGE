using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Home-made chemical grenades of BM (grenades/chem_grenade.dm). A casing goes EMPTY → WIRED → READY (e.Mode 0, 1, 2):
    ///  • a piece of cable (det_time 5 s) or an assembly holder (its own trigger: timer, proximity sensor, signaler)
    ///    wires it;
    ///  • wired, it takes up to two beakers or bottles that have something in them;
    ///  • a screwdriver seals it once at least one container is in (wirecutters take it back to WIRED);
    ///  • Z arms it: with an assembly the assembly is used (the timer starts, the sensor arms...) and its pulse sets the
    ///    grenade off; without one the 5 s fuse runs;
    ///  • it goes off: the containers pour together where it is and the mix reacts (explosions, smoke, foam, fire, flash —
    ///    StationSim.Reagents ChemEffect); a casing that held nothing just clicks and falls open.
    /// </summary>
    public partial class StationSim
    {
        public const int CasingEmpty = 0, CasingWired = 1, CasingReady = 2, CasingMaxBeakers = 2;

        public static bool IsBuildableCasing(ItemDef d)
        {
            if (d == null) return false;
            string t = d.type;
            return t == "/obj/item/grenade/chem_grenade" || t == "/obj/item/grenade/chem_grenade/large" || t == "/obj/item/grenade/chem_grenade/adv_release";
        }

        static bool IsGrenadeContainer(ItemDef d)
        {
            return d != null && (d.type.StartsWith("/obj/item/reagent_containers/glass/beaker") || d.type.StartsWith("/obj/item/reagent_containers/glass/bottle"));
        }

        public List<ItemEntity> CasingBeakers(ItemEntity casing)
        {
            List<ItemEntity> l = new List<ItemEntity>();
            foreach (ItemEntity e in casing.Contents) if (IsGrenadeContainer(e.Def)) l.Add(e);
            return l;
        }

        public ItemEntity CasingAssembly(ItemEntity casing)
        {
            foreach (ItemEntity e in casing.Contents) if (IsAssemblyHolder(e.Def)) return e;
            return null;
        }

        void PutInCasing(CrewMember c, ItemEntity casing, ItemEntity part)
        {
            Unhold(c, part);
            part.InItem = casing; part.Holder = null;
            casing.Contents.Add(part);
        }

        /// <summary>attackby on a casing; null when the item does nothing to it.</summary>
        public string CasingUse(CrewMember c, ItemEntity casing, ItemEntity tool)
        {
            if (!IsBuildableCasing(casing.Def) || tool == null) return null;
            if (casing.Fuse >= 0f) return "Граната уже взведена!";
            switch (casing.Mode)
            {
                case CasingEmpty:
                    if (tool.Def.type.StartsWith("/obj/item/stack/cable_coil"))
                    {
                        if (tool.Amount <= 1) Destroy(tool); else tool.Amount--;
                        casing.Mode = CasingWired;
                        return "Вы протягиваете провод: запал на 5 секунд.";
                    }
                    if (IsAssemblyHolder(tool.Def))
                    {
                        PutInCasing(c, casing, tool);
                        casing.Mode = CasingWired;
                        return "Вы ставите в оболочку " + ItemName(tool) + ".";
                    }
                    if (tool.Def.tool == "screwdriver") return "Сначала нужен механизм взведения (провод или сборка)!";
                    return null;
                case CasingWired:
                    if (IsGrenadeContainer(tool.Def))
                    {
                        if (CasingBeakers(casing).Count >= CasingMaxBeakers) return "Больше ёмкостей не поместится!";
                        if (tool.Chem == null || tool.Chem.Total <= 0f) return "Внутри " + tool.Def.name + " ничего нет!";
                        PutInCasing(c, casing, tool);
                        return "Вы добавляете " + tool.Def.name + " в гранату.";
                    }
                    if (tool.Def.tool == "screwdriver")
                    {
                        if (CasingBeakers(casing).Count == 0) return "Нужна хотя бы одна ёмкость перед пломбированием!";
                        casing.Mode = CasingReady;
                        Sfx("screwdriver", c.Position);
                        return "Вы закрываете оболочку: граната готова.";
                    }
                    return null;
                default:
                    if (tool.Def.tool == "wirecutter") { casing.Mode = CasingWired; return "Вы вскрываете пломбу."; }
                    return null;
            }
        }

        /// <summary>attack_self on a READY casing: the assembly is used, or the 5 s fuse runs.</summary>
        string PrimeCasing(CrewMember c, ItemEntity casing)
        {
            if (casing.Mode != CasingReady) return casing.Mode == CasingEmpty ? casing.Def.name + ": пустая оболочка — нет механизма взведения." : casing.Def.name + " не запломбирована (отвёртка).";
            ItemEntity asm = CasingAssembly(casing);
            if (asm != null)
            {
                string r = null;
                foreach (ItemEntity part in asm.Contents.ToArray()) { string s = ActivateAssembly(c, part); if (s != null) r = s; }
                casing.PrimedBy = c;
                return r ?? "Сборка в гранате ничего не делает сама.";
            }
            casing.Fuse = 5f;
            casing.PrimedBy = c;
            Primed.Add(casing);
            Sfx("armbomb", c.Position);
            Notice(c.FirstName + " взводит " + casing.Def.name + "!", c);
            return "Вы взвели " + casing.Def.name + "! 5 с.";
        }

        /// <summary>prime(): the containers pour together where the grenade is and the mix reacts; then it is gone.</summary>
        public void DetonateCasing(ItemEntity casing)
        {
            Vector2 at = WhereIs(casing);
            List<ItemEntity> beakers = CasingBeakers(casing);
            beakers.RemoveAll(b => b.Chem == null || b.Chem.Total <= 0f);
            Primed.Remove(casing);
            if (beakers.Count == 0) { Sfx("screwdriver", at); casing.Mode = CasingEmpty; return; }
            Sfx("bamf", at);
            ItemEntity main = beakers[0];
            main.Chem.Volume = Mathf.Max(main.Chem.Volume, 1000f);
            for (int i = 1; i < beakers.Count; i++) beakers[i].Chem.TransferTo(main.Chem, beakers[i].Chem.Total);   // the mix reacts here
            ChemSplash(main.Chem, at);
            foreach (ItemEntity part in casing.Contents.ToArray()) Items.Remove(part);
            if (casing.Holder != null) Unhold(casing.Holder, casing);
            Destroy(casing);
        }

        /// <summary>chem_splash: what is left of the mix lands on everyone within 2 tiles (touch) and the floor.</summary>
        void ChemSplash(ReagentHolder mix, Vector2 at)
        {
            if (mix == null || mix.Total <= 0f) return;
            List<CrewMember> hit = Crew.FindAll(t => !t.Dead && (t.Position - at).magnitude <= 2.5f && CanSee(at, t.Position, 3f));
            float each = hit.Count > 0 ? mix.Total / (hit.Count + 1) : 0f;
            foreach (CrewMember t in hit) { if (t.Chem != null) mix.TransferTo(t.Chem, each * 0.2f); }
            Effect("mist", at, at, new Color(0.6f, 1f, 0.9f), 0.6f);
            mix.SetTotal(0f);
        }
    }
}
