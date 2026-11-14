using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class DyeEntry { public string key, color, type; }
    [Serializable] public class DyeFile { public DyeEntry[] registry = new DyeEntry[0], keys = new DyeEntry[0], colors = new DyeEntry[0]; }

    /// <summary>
    /// The washing machine of BM (game/machinery/washing_machine.dm → Tools/import_dye.py → Data/dye.json). With the door
    /// open up to 5 things go in; the first one that has a dye colour (a crayon, a stamp...) becomes the colour source.
    /// Shut and started, it runs 20 s; then everything inside loses its blood (clean_blood: the bloodstains and the blood
    /// the detective could find), a hairless hide turns into wet leather and the corgi costume into corgi meat, and
    /// whatever has a dye registry key takes the look of the registry's item for the source's colour (a jumpsuit washed
    /// with a red crayon comes out a red jumpsuit); the colour source is used up.
    /// </summary>
    public partial class StationSim
    {
        public const int WasherCapacity = 5;
        public const float WashTime = 20f;
        static DyeFile dyeData;
        static DyeFile DyeData
        {
            get
            {
                if (dyeData == null) { TextAsset t = Resources.Load<TextAsset>("Data/dye"); dyeData = t != null ? JsonUtility.FromJson<DyeFile>(t.text) : new DyeFile(); }
                return dyeData;
            }
        }

        readonly Dictionary<Machine, float> washing = new Dictionary<Machine, float>();
        readonly Dictionary<Machine, ItemEntity> washColor = new Dictionary<Machine, ItemEntity>();

        static string DyeColorOf(ItemDef d) { foreach (DyeEntry e in DyeData.colors) if (e.type == d.type) return e.color; return null; }
        static string DyeKeyOf(ItemDef d) { foreach (DyeEntry e in DyeData.keys) if (e.type == d.type) return e.key; return null; }
        static string DyeTarget(string key, string color) { foreach (DyeEntry e in DyeData.registry) if (e.key == key && e.color == color) return e.type; return null; }

        public bool Washing(Machine m) { float t; return washing.TryGetValue(m, out t) && t > 0f; }

        /// <summary>washing_machine/attackby: into the open drum.</summary>
        public string WasherLoad(CrewMember c, Machine m, ItemEntity e)
        {
            if (Washing(m)) return m.Name + " занята.";
            if (!m.Opened) return "Сначала откройте люк!";
            if (m.Contents.Count >= WasherCapacity) return "Стиральная машина полна!";
            StoreIn(m, e);
            if (DyeColorOf(e.Def) != null && !washColor.ContainsKey(m)) washColor[m] = e;
            if (ContainerChanged != null) ContainerChanged(m);
            return "Вы кладёте " + ItemName(e) + " в " + m.Name + ".";
        }

        public string WasherDoor(CrewMember c, Machine m)
        {
            if (Washing(m)) return m.Name + " занята.";
            m.Opened = !m.Opened;
            Sfx(m.Opened ? "closet_open" : "closet_close", m.Center);
            return m.Opened ? "Вы открываете люк." : "Вы закрываете люк.";
        }

        /// <summary>on_attack_hand with the door open: the drum emptied.</summary>
        public string WasherUnload(CrewMember c, Machine m)
        {
            if (Washing(m)) return m.Name + " занята.";
            if (!m.Opened) return "Сначала откройте люк!";
            if (m.Contents.Count == 0) return m.Name + " пуста.";
            DumpCloset(m);
            washColor.Remove(m);
            return "Вы вынимаете бельё.";
        }

        /// <summary>on_attack_hand with the door shut: the cycle starts.</summary>
        public string WasherStart(CrewMember c, Machine m)
        {
            if (Washing(m)) return m.Name + " уже стирает.";
            if (m.Opened) return "Закройте люк.";
            if (m.Broken || !AreaPowered(m.Area)) return m.Name + " не работает.";
            washing[m] = WashTime;
            Sfx("washer", m.Center);
            return m.Name + " начинает стирку.";
        }

        void TickWashers(float dt)
        {
            foreach (Machine m in machinesByClass("washer"))
            {
                float left;
                if (!washing.TryGetValue(m, out left) || left <= 0f) continue;
                left -= dt;
                washing[m] = left;
                if (left > 0f) continue;
                WashCycle(m);
            }
        }

        /// <summary>wash_cycle: clean_blood and machine_wash for each thing inside.</summary>
        void WashCycle(Machine m)
        {
            ItemEntity src;
            washColor.TryGetValue(m, out src);
            string color = src != null && m.Contents.Contains(src) ? DyeColorOf(src.Def) : null;
            foreach (ItemEntity e in new List<ItemEntity>(m.Contents))
            {
                e.Bloody = false;
                Traces tr;
                if (traces.TryGetValue(e, out tr)) tr.Blood.Clear();
                if (e == src) continue;
                string t = e.Def.type;
                if (t.StartsWith("/obj/item/stack/sheet/hairlesshide")) { ReplaceInWasher(m, e, "/obj/item/stack/sheet/wetleather", Mathf.Max(1, e.Amount)); continue; }
                if (t.StartsWith("/obj/item/clothing/suit/hooded/ian_costume")) { ReplaceInWasher(m, e, "/obj/item/reagent_containers/food/snacks/meat/slab/corgi", 1); continue; }
                if (color == null) continue;
                string key = DyeKeyOf(e.Def);
                string target = key != null ? DyeTarget(key, color) : null;
                ItemDef td = target != null ? Content.Item(target) : null;
                if (td != null) e.Def = td;   // dye_item: the registry item's look and name
            }
            if (src != null && m.Contents.Contains(src)) { m.Contents.Remove(src); src.Container = null; Destroy(src); }
            washColor.Remove(m);
            Sfx("ping", m.Center);
            if (ContainerChanged != null) ContainerChanged(m);
        }

        void ReplaceInWasher(Machine m, ItemEntity old, string type, int amount)
        {
            m.Contents.Remove(old);
            old.Container = null;
            Destroy(old);
            ItemEntity n = SpawnItem(type, m.Center);
            if (n == null) return;
            n.Amount = amount;
            StoreIn(m, n);
        }
    }
}
