using System.Text.RegularExpressions;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Form fields on paper (BM paper.dm add_field_input, field_regex \[_+\]): every [____] on a sheet is a blank to fill
    /// with a pen, each on its own and once.
    ///   - The text is at most MAX_PAPER_INPUT_FIELD_LENGTH (64) characters, in the pen's colour.
    ///   - Shorthands:
    ///       - %sign or %s: your signature, your name in a hand-written look;
    ///       - %time or %t: the station time;
    ///       - %date or %d: today's date;
    ///       - %job or %j: the assignment on your ID card (or your job).
    /// The NanoTrasen blanks the photocopier prints (config/blanks.json) are full of such fields: a requisition, an
    /// incident report or a transfer request is filled in field by field and signed.
    /// </summary>
    public partial class StationSim
    {
        public const int MaxPaperFieldLength = 64;
        static readonly Regex FieldRegex = new Regex(@"\[_+\]");
        static readonly string[] Months = { "января", "февраля", "марта", "апреля", "мая", "июня", "июля", "августа", "сентября", "октября", "ноября", "декабря" };

        public static int PaperFieldCount(ItemEntity paper) { return paper == null ? 0 : FieldRegex.Matches(PaperText(paper)).Count; }

        /// <summary>add_field_input: the k-th empty field of the sheet filled in. Returns what happened.</summary>
        public string FillPaperField(CrewMember c, ItemEntity paper, ItemEntity pen, int field, string text)
        {
            if (paper == null || pen == null || !IsPen(pen.Def)) return "Нужна ручка.";
            if (IsManual(paper.Def)) return "Чернила не ложатся на эти страницы.";
            text = (text ?? "").Trim();
            if (text.Length == 0) return null;
            string body = PaperText(paper);
            MatchCollection ms = FieldRegex.Matches(body);
            if (field < 0 || field >= ms.Count) return "На листе нет такого поля.";
            string key = text.ToLowerInvariant();
            bool signature = key == "%sign" || key == "%s";
            if (signature) text = "<i>" + c.Name + "</i>";
            else if (key == "%time" || key == "%t") text = TimeText;
            else if (key == "%date" || key == "%d") text = System.DateTime.Now.Day + " " + Months[System.DateTime.Now.Month - 1] + " 2565";
            else if (key == "%job" || key == "%j") { ItemEntity id = IdCardOf(c); text = id != null && !string.IsNullOrEmpty(id.Assignment) ? id.Assignment : c.JobName; }
            else
            {
                if (text.Length > MaxPaperFieldLength) text = text.Substring(0, MaxPaperFieldLength);
                text = text.Replace("<", "‹").Replace(">", "›");
            }
            Match m = ms[field];
            paper.Text = body.Substring(0, m.Index) + "<color=" + InkHex(pen.Def.ink) + ">" + text + "</color>" + body.Substring(m.Index + m.Length);
            Sfx("rustle", c.Position);
            return signature ? "Вы расписываетесь в поле." : "Вы заполняете поле.";
        }

        ItemEntity IdCardOf(CrewMember c)
        {
            ItemEntity w;
            if (c.Worn.TryGetValue("id", out w) && w != null)
            {
                if (w.Def.kind == "id") return w;
                foreach (ItemEntity i in w.Contents) if (i.Def.kind == "id") return i;   // a PDA with the card in it
            }
            return null;
        }
    }
}
