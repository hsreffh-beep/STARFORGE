using System;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class XenoHammer { public string type; public int depth; public float speed; }
    [Serializable] public class XenoBrush { public string type; public float speed; }
    [Serializable] public class XenoFind { public string type; public int weight; }

    /// <summary>Tools and finds of BlueMoon's xenoarchaeology (Tools/import_xenoarch.py → Data/xenoarch.json).</summary>
    [Serializable]
    public class XenoData
    {
        public XenoHammer[] hammers = new XenoHammer[0];
        public XenoBrush[] brushes = new XenoBrush[0];
        public string scanner = "", scannerAdv = "", tape = "", rock = "";
        public XenoFind[] basic = new XenoFind[0], advanced = new XenoFind[0], ultimate = new XenoFind[0];

        static XenoData loaded;
        public static XenoData Get
        {
            get
            {
                if (loaded != null) return loaded;
                TextAsset t = Resources.Load<TextAsset>("Data/xenoarch");
                loaded = t != null ? JsonUtility.FromJson<XenoData>(t.text) : new XenoData();
                return loaded;
            }
        }
    }

    /// <summary>
    /// Xenoarchaeology (BM modular_splurt/code/modules/research/xenoarch/strange_rock.dm): a strange rock hides a find at a
    /// depth only a scanner tells. 69 % a common one at 30-40 cm (safe margin 3-6), 30 % an advanced one at 40-60 (6-12),
    /// 1 % an exceptional one at 70-100 (12-14). Hammers take off their centimetres in one go (cleandepth, cleanspeed ds),
    /// the brush one centimetre at a time; reach the find's depth exactly with the brush and it comes out, dig past it and
    /// the rock crumbles with whatever was inside. The tape tells how deep you are.
    /// </summary>
    public partial class StationSim
    {
        public static bool IsStrangeRock(ItemDef d) { return d != null && d.type == "/obj/item/strangerock"; }

        static XenoHammer HammerOf(ItemDef d) { return d == null ? null : Array.Find(XenoData.Get.hammers, h => h.type == d.type); }
        static XenoBrush BrushOf(ItemDef d) { return d == null ? null : Array.Find(XenoData.Get.brushes, b => b.type == d.type); }

        public static bool IsXenoTool(ItemDef d)
        {
            XenoData x = XenoData.Get;
            return d != null && (HammerOf(d) != null || BrushOf(d) != null || d.type == x.scanner || d.type == x.scannerAdv || d.type == x.tape);
        }

        /// <summary>How long the work takes, BM do_after: the hammer's cleanspeed, the brush's brushspeed, a scan 3 s (1 s
        /// with the advanced scanner), the tape 1 s.</summary>
        public static float XenoSeconds(ItemEntity tool)
        {
            XenoHammer h = HammerOf(tool.Def);
            if (h != null) return Mathf.Max(0.3f, h.speed / 10f);
            XenoBrush b = BrushOf(tool.Def);
            if (b != null) return Mathf.Max(0.3f, b.speed / 10f);
            return tool.Def.type == XenoData.Get.scanner ? 3f : 1f;
        }

        public static string XenoLabel(ItemEntity tool)
        {
            if (HammerOf(tool.Def) != null) return "Вы откалываете породу";
            if (BrushOf(tool.Def) != null) return "Вы смахиваете пыль";
            return tool.Def.type == XenoData.Get.tape ? "Вы измеряете глубину" : "Вы сканируете камень";
        }

        /// <summary>The rock's secret, rolled once by its own number (strangerock/Initialize).</summary>
        void XenoInit(ItemEntity rock)
        {
            if (rock.XenoBase >= 0) return;
            System.Random r = new System.Random(rock.Id * 7349 + Seed);
            int roll = r.Next(1, 101);
            XenoFind[] table;
            if (roll <= 69) { table = XenoData.Get.basic; rock.XenoBase = r.Next(30, 41); rock.XenoSafe = r.Next(3, 7); }
            else if (roll <= 99) { table = XenoData.Get.advanced; rock.XenoBase = r.Next(40, 61); rock.XenoSafe = r.Next(6, 13); }
            else { table = XenoData.Get.ultimate; rock.XenoBase = r.Next(70, 101); rock.XenoSafe = r.Next(12, 15); }
            rock.XenoDepth = r.Next(rock.XenoBase - rock.XenoSafe, rock.XenoBase + 1);
            rock.XenoDug = 0;
            int total = 0;
            foreach (XenoFind f in table) total += Mathf.Max(0, f.weight);
            rock.XenoFind = "/obj/item/ancientartifact/useless";
            if (total > 0)
            {
                int k = r.Next(total);
                foreach (XenoFind f in table) { k -= Mathf.Max(0, f.weight); if (k < 0) { rock.XenoFind = f.type; break; } }
            }
        }

        public string XenoWork(CrewMember c, ItemEntity tool, ItemEntity rock)
        {
            if (rock == null || !IsStrangeRock(rock.Def) || !Items.Contains(rock)) return "Камня больше нет.";
            XenoInit(rock);
            Vector2 at = rock.Holder != null ? rock.Holder.Position : rock.Pos;
            XenoHammer h = HammerOf(tool.Def);
            if (h != null)
            {
                rock.XenoDug += h.depth;
                Sfx("picaxe", at);
                if (rock.XenoDug > rock.XenoDepth) { Crumble(rock, at); return "Странный камень крошится — всё, что было внутри, потеряно."; }
                return "Вы снимаете " + h.depth + " см породы.";
            }
            if (BrushOf(tool.Def) != null)
            {
                if (rock.XenoDug < rock.XenoDepth) { rock.XenoDug++; return "Вы смахиваете 1 см пыли."; }
                if (rock.XenoDug > rock.XenoDepth) { Crumble(rock, at); return "Камень рассыпался прямо под кистью."; }
                ItemDef d = Content.Item(rock.XenoFind) ?? Content.Item("/obj/item/ancientartifact/useless");
                Destroy(rock);
                if (d == null) return "Внутри ничего не оказалось.";
                ItemEntity find = SpawnItem(d, at, true);
                Sfx("rustle", at);
                Effect("spark", at, at, new Color(1f, 0.85f, 0.5f), 0.6f);
                if (c != null && c.HeldItem == null) PickUp(c, find);
                return "Вы откапываете находку: " + d.name + "!";
            }
            XenoData x = XenoData.Get;
            if (tool.Def.type == x.tape) return rock.XenoDug <= 0 ? "Этот камень ещё не трогали." : "Прокопано: " + rock.XenoDug + " см.";
            if (tool.Def.type == x.scanner) return "Базовая глубина: " + rock.XenoBase + " см. Безопасный запас: " + rock.XenoSafe + " см.";
            if (tool.Def.type == x.scannerAdv) return "Базовая глубина: " + rock.XenoBase + " см. Безопасный запас: " + rock.XenoSafe + " см. Находка на " + rock.XenoDepth + " см.";
            return null;
        }

        void Crumble(ItemEntity rock, Vector2 at)
        {
            Destroy(rock);
            Sfx("picaxe", at);
            Effect("shards", at, at, new Color(0.5f, 0.4f, 0.35f), 0.6f);
        }
    }
}
