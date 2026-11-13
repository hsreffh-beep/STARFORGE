using System.Text.RegularExpressions;

namespace Starforge
{
    /// <summary>
    /// The last line against BlueMoon's 18+ content: map objects and item types whose type path or name match are dropped
    /// when the data loads, whatever an importer let through (the converters filter too; this catches what slipped).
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
