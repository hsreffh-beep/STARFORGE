using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class BlankForm { public string code, category, name, text; }
    [Serializable] class BlanksFile { public BlankForm[] blanks = new BlankForm[0]; }

    public static class Blanks
    {
        static BlanksFile data;
        public static BlankForm[] All
        {
            get
            {
                if (data != null) return data.blanks;
                TextAsset t = Resources.Load<TextAsset>("Data/blanks");
                data = t != null ? JsonUtility.FromJson<BlanksFile>(t.text) : new BlanksFile();
                return data.blanks;
            }
        }
    }

    /// <summary>
    /// Paperwork after BM: paper takes up to 5000 characters written in the pen's ink, rubber stamps leave their mark,
    /// a paper bin holds 30 sheets, folders and clipboards hold papers; a fax sends the sheet itself to another fax
    /// (Central Command answers in a while); a photocopier copies a sheet or prints one of BM's blank forms, each page
    /// taking 0.125 of a 5-charge toner cartridge and a sheet of its 30.
    /// </summary>
    public partial class StationSim
    {
        public const int MaxPaperLength = 5000;     // MAX_PAPER_LENGTH
        public const float PaperTonerUse = 0.125f;  // PAPER_TONER_USE
        public const float TonerCharges = 5f;       // /obj/item/toner charges
        public const int CopierPaper = 30;          // photocopier starting_paper
        public const float CentcomReplySeconds = 45f;

        readonly Dictionary<int, float> copierToner = new Dictionary<int, float>();
        readonly Dictionary<int, int> copierPaper = new Dictionary<int, int>();
        readonly List<KeyValuePair<float, int>> centcomReplies = new List<KeyValuePair<float, int>>();

        public static bool IsPaper(ItemDef d) { return d.type == "/obj/item/paper" || d.type.StartsWith("/obj/item/paper/"); }
        public static bool IsPen(ItemDef d) { return d.type.StartsWith("/obj/item/pen") && !string.IsNullOrEmpty(d.ink); }
        public static bool IsStamp(ItemDef d) { return !string.IsNullOrEmpty(d.stampMark); }
        public static bool IsPaperBin(ItemDef d) { return d.type.StartsWith("/obj/item/paper_bin"); }
        public static string PaperText(ItemEntity e) { return e.Text ?? e.Def.text ?? ""; }

        static string InkHex(string ink)
        {
            switch (ink)
            {
                case "red": return "#b3261e";
                case "blue": return "#1f3fa8";
                case "green": return "#1d6b2a";
                case "dimgray": return "#5a5a5a";
                case "white": return "#f4f1e6";
                default: return "#1b1b1b";
            }
        }

        /// <summary>BM paper/ui_act "add_text": the pen's colour, never past MAX_PAPER_LENGTH.</summary>
        public string WritePaper(CrewMember c, ItemEntity paper, ItemEntity pen, string text)
        {
            if (paper == null || pen == null || !IsPen(pen.Def)) return "Нужна ручка.";
            if (IsManual(paper.Def)) return "Чернила не ложатся на эти страницы — руководство не исправить.";   // BM book.unique
            text = (text ?? "").Trim();
            if (text.Length == 0) return null;
            string now = PaperText(paper);
            int left = MaxPaperLength - now.Length;
            if (left <= 0) return "На бумаге больше нет места.";
            if (text.Length > left) text = text.Substring(0, left);
            text = text.Replace("<", "‹").Replace(">", "›");   // no markup injected through the pen
            paper.Text = now + (now.Length > 0 ? "\n" : "") + "<color=" + InkHex(pen.Def.ink) + ">" + text + "</color>";
            Sfx("rustle", c.Position);
            return "Вы пишете на листе.";
        }

        /// <summary>BM stamp attackby on paper: the stamp's on_paper_icon_state lands on the sheet.</summary>
        public string StampPaper(CrewMember c, ItemEntity paper, ItemEntity stamp)
        {
            if (paper == null || stamp == null || !IsStamp(stamp.Def)) return "Нужна печать.";
            if (paper.Stamps == null) paper.Stamps = new List<string>();
            paper.Stamps.Add(stamp.Def.stampMark);
            Sfx("tap", c.Position);
            return "Вы ставите печать: " + stamp.Def.name + ".";
        }

        /// <summary>A sheet from a paper bin (30 to start).</summary>
        public string TakePaper(CrewMember c, ItemEntity bin)
        {
            if (bin.Papers < 0) bin.Papers = 30;
            if (bin.Papers == 0) return bin.Def.name + ": бумага кончилась.";
            ItemDef pd = Content.Item("/obj/item/paper");
            if (pd == null) return null;
            bin.Papers--;
            ItemEntity p = SpawnItem(pd, c.Position, true);
            Give(c, p);
            Sfx("rustle", c.Position);
            return "Вы берёте лист (осталось " + bin.Papers + ").";
        }

        ItemEntity NewSheet(Vector2 at, string text, List<string> stamps)
        {
            ItemDef pd = Content.Item("/obj/item/paper");
            if (pd == null) return null;
            ItemEntity p = SpawnItem(pd, at, true);
            p.Text = text;
            if (stamps != null && stamps.Count > 0) p.Stamps = new List<string>(stamps);
            return p;
        }

        // ------------------------------------------------------------ fax

        /// <summary>The fax machines on the map (object index) with the area each stands in.</summary>
        public List<KeyValuePair<int, string>> Faxes()
        {
            List<KeyValuePair<int, string>> l = new List<KeyValuePair<int, string>>();
            for (int k = 0; k < Map.File.objects.Length; k++)
            {
                StationObject o = Map.File.objects[k];
                if (o.type == null || !o.type.StartsWith("/obj/machinery/fax")) continue;
                StationArea a = Map.AreaAt(o.x, o.y);
                l.Add(new KeyValuePair<int, string>(k, a != null ? a.name : "факс " + k));
            }
            return l;
        }

        /// <summary>BM fax/send: the sheet leaves the hand and comes out of the other fax; -1 is Central Command, which answers later.</summary>
        public string SendFax(CrewMember c, ItemEntity paper, int fromObj, int toObj)
        {
            if (paper == null || !IsPaper(paper.Def)) return "Вставьте в факс бумагу.";
            if (toObj == fromObj) return "Это этот же факс.";
            Destroy(paper);
            StationObject from = Map.File.objects[fromObj];
            if (toObj < 0)
            {
                centcomReplies.Add(new KeyValuePair<float, int>(Elapsed + CentcomReplySeconds, fromObj));
                Sfx("terminal_alert", new Vector2(from.x + 0.5f, from.y + 0.5f));
                return "Факс ушёл в отдел кадров NT на ЦентКоме.";
            }
            StationObject to = Map.File.objects[toObj];
            Vector2 at = new Vector2(to.x + 0.5f, to.y - 0.2f);
            paper.Pos = at;
            paper.Holder = null;
            Items.Add(paper);
            AddToCell(paper);
            if (ItemsChanged != null) ItemsChanged(Cell(at));
            Sfx("terminal_alert", at);
            StationArea a = Map.AreaAt(to.x, to.y);
            return "Факс отправлен: " + (a != null ? a.name : "факс") + ".";
        }

        void TickPaperwork()
        {
            for (int i = centcomReplies.Count - 1; i >= 0; i--)
            {
                if (Elapsed < centcomReplies[i].Key) continue;
                StationObject o = Map.File.objects[centcomReplies[i].Value];
                NewSheet(new Vector2(o.x + 0.5f, o.y - 0.2f), "<color=#1f3fa8>Отдел кадров NanoTrasen.\nВаш запрос получен и передан на рассмотрение. Ожидайте решения.</color>", new List<string> { "stamp-centcom" });
                Sfx("terminal_alert", new Vector2(o.x + 0.5f, o.y + 0.5f));
                centcomReplies.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------ photocopier

        public float CopierToner(int k) { float t; return copierToner.TryGetValue(k, out t) ? t : TonerCharges; }
        public int CopierSheets(int k) { int n; return copierPaper.TryGetValue(k, out n) ? n : CopierPaper; }

        string CopierUse(int k)
        {
            if (CopierToner(k) < PaperTonerUse) return "В копире кончился тонер.";
            if (CopierSheets(k) <= 0) return "В копире кончилась бумага.";
            copierToner[k] = CopierToner(k) - PaperTonerUse;
            copierPaper[k] = CopierSheets(k) - 1;
            return null;
        }

        /// <summary>A copy of the sheet comes out of the copier, words and stamps alike.</summary>
        public string CopyPaper(CrewMember c, ItemEntity paper, int k)
        {
            if (paper == null || !IsPaper(paper.Def)) return "Положите на стекло бумагу.";
            string err = CopierUse(k);
            if (err != null) return err;
            StationObject o = Map.File.objects[k];
            NewSheet(new Vector2(o.x + 0.5f, o.y - 0.3f), PaperText(paper), paper.Stamps);
            Sfx("terminal_alert", new Vector2(o.x + 0.5f, o.y + 0.5f));
            return "Копир выдаёт копию (тонер " + CopierToner(k).ToString("0.#") + "/" + TonerCharges + ", бумаги " + CopierSheets(k) + ").";
        }

        /// <summary>BM photocopier blanks (config/blanks.json): a NanoTrasen form to fill in.</summary>
        public string PrintBlank(CrewMember c, BlankForm form, int k)
        {
            string err = CopierUse(k);
            if (err != null) return err;
            StationObject o = Map.File.objects[k];
            ItemEntity p = NewSheet(new Vector2(o.x + 0.5f, o.y - 0.3f), form.code + " — " + form.name + "\n" + form.text, null);
            Sfx("terminal_alert", new Vector2(o.x + 0.5f, o.y + 0.5f));
            return p != null ? "Напечатан бланк " + form.code + "." : null;
        }

        /// <summary>A new toner cartridge in the copier.</summary>
        public string RefillToner(CrewMember c, ItemEntity toner, int k)
        {
            copierToner[k] = TonerCharges;
            Destroy(toner);
            return "Картридж заменён.";
        }

        /// <summary>A stack of paper into the copier's tray.</summary>
        public string LoadCopier(CrewMember c, ItemEntity paper, int k)
        {
            if (!string.IsNullOrEmpty(PaperText(paper)) || (paper.Stamps != null && paper.Stamps.Count > 0)) return null;
            copierPaper[k] = CopierSheets(k) + 1;
            Destroy(paper);
            return "Лист в лотке копира (" + CopierSheets(k) + ").";
        }
    }
}
