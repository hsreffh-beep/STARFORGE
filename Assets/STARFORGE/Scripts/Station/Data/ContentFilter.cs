using System.Text.RegularExpressions;

namespace Starforge
{
    /// <summary>
    /// Restricts legacy bulk imports. The intentional STARFORGE ERP catalogue lives in AdultCatalog
    /// and is registered separately through its own availability and consent checks.
    /// Short stems are whole words, so "cum" in "documents" or "член" in "членов экипажа" are not caught.
    /// </summary>
    public static class ContentFilter
    {
        static readonly Regex Adult = new Regex(
            @"(genital|horny|arous|lewd|\bvore|breast|penis|vagina|testic|womb|\bcum\b|femcum|cumshot|cumming|semen|milker|milking|\bsex|fetish|pregnan|nympho|bondage|" +
            @"lactat|masoch|sadis|exhibitionis|condom|dildo|buttplug|bdsm|vibrator|chastity|fleshlight|aphro|crocin|crotch|\bnude|nsfw|\berp\b|" +
            @"генитал|секс|эрот|возбужд|оргазм|беремен|бондаж|лактац|\bчлен\b|вагин|фетиш|нимфо|мастурб|похот|сперм|семен[иь]|интим)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static bool IsAdult(string type, string name)
        {
            return (type != null && Adult.IsMatch(type)) || (name != null && Adult.IsMatch(name));
        }
    }
}
