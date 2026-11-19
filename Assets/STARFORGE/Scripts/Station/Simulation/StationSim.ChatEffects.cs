using UnityEngine;

namespace Starforge
{
    /// <summary>The state a line was spoken in, carried with the message so the chat can show it: shivering speech
    /// trembles, a drunk line sways, a choking one fades out, radio static eats letters. The chat draws it (each effect
    /// can be switched off there); the words themselves stay as the speaker said them.</summary>
    public partial class StationSim
    {
        /// <summary>Effect ids, in the order of the chat settings list.</summary>
        public static readonly string[] SpeechEffects = { "tremor", "shout", "drunk", "suffocate", "cold", "muffle", "static", "halluc", "drugs", "dizzy" };
        public static readonly string[] SpeechEffectNames = { "Дрожь", "Встряска при крике", "Опьянение", "Удушье", "Озноб", "Приглушённость", "Помехи рации", "Галлюцинации", "Вещества", "Головокружение" };
        /// <summary>The same samples as plain words (the effect adds the stammer, the dots, the "Ммф").</summary>
        public static readonly string[] SpeechEffectWords = { "Я не боюсь", "Стоять!", "Ещё по одной", "Воздуха", "Холодно", "помогите", "приём", "Они за тобой", "Как красиво", "Всё кружится" };
        public static readonly string[] SpeechEffectSamples = { "Я н-не боюсь", "Стоять!", "Ещё по одной", "Воздуха...", "Х-холодно", "Ммф, помогите", "[Общий] ...приём...", "Они за тобой", "Как красиво", "Всё кружится" };

        /// <summary>The speaker's state that colours a line (null: none). One effect per line, the strongest first.</summary>
        public string SpeechEffect(CrewMember c)
        {
            if (c == null || c.IsSilicon || c.Dead) return null;
            if (c.Oxy > 25f) return "suffocate";
            ItemEntity mask = WornIn(c, "mask");
            if (mask != null && mask.Def != null && mask.Def.type != null && (mask.Def.type.Contains("muzzle") || mask.Def.type.Contains("gag"))) return "muffle";
            if (c.BodyTemp < BodyTempNormal - 4f) return "cold";   // shivering under about 33 °C
            if (c.Stutter > 0f) return "tremor";
            if (c.Chem != null && (c.Chem.Amount("mindbreaker") > 0f || c.Chem.Amount("mushroomhallucinogen") > 0f)) return "halluc";
            if (c.Chem != null && c.Chem.Amount("space_drugs") > 0f) return "drugs";
            if (c.Alcohol > 30f) return "drunk";
            if (c.Confused > 0f) return "dizzy";
            return null;
        }
    }
}
