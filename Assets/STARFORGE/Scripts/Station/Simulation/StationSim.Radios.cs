using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    /// <summary>
    /// Station bounced radios and intercoms after BM radio.dm / intercom.dm (tg wiki "General items"):
    ///  • a radio starts on FREQ_COMMON 145.9 with its microphone off (broadcasting FALSE);
    ///  • with the microphone on it hears speech within canhear_range (3 tiles, an intercom 2) and talks it into the
    ///    station's telecomms on its frequency (receiver, hub, processor, server, broadcaster — StationSim.Telecomms);
    ///  • Z on a handheld radio, or a click on an intercom on the wall, switches the microphone; Alt + click tunes it
    ///    0.2 MHz up through the free band 144.1–148.9 (freerange radios: 120.1–159.9).
    /// </summary>
    public partial class StationSim
    {
        public const int FreqCommon = 1459;
        readonly HashSet<ItemEntity> liveMics = new HashSet<ItemEntity>();

        public static bool IsRadio(ItemDef d)
        {
            if (d == null || !d.type.StartsWith("/obj/item/radio")) return false;
            string t = d.type;
            return !t.StartsWith("/obj/item/radio/headset") && !t.Contains("/borg") && !t.Contains("electropack");
        }

        public static bool IsIntercom(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/radio/intercom"); }

        static float CanHearRange(ItemDef d) { return IsIntercom(d) ? 2f : 3f; }

        static bool FreeRange(ItemDef d) { return d.type.Contains("/command") || d.type.Contains("ratvar"); }

        public static string FreqText(int f) { return (f / 10) + "." + (f % 10); }

        int RadioFreq(ItemEntity e) { if (e.RadioFreq <= 0) e.RadioFreq = FreqCommon; return e.RadioFreq; }

        /// <summary>The broadcasting toggle.</summary>
        public string ToggleRadioMic(CrewMember c, ItemEntity e)
        {
            if (!IsRadio(e.Def)) return null;
            if (e.Holder != c && (ItemWorldPos(e) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            e.On = !e.On;
            if (e.On) liveMics.Add(e); else liveMics.Remove(e);
            Sfx("button", c.Position);
            return e.Def.name + ": микрофон " + (e.On ? "включён" : "выключен") + ", частота " + FreqText(RadioFreq(e)) + ".";
        }

        /// <summary>The frequency knob: 0.2 MHz up, round the band (odd frequencies only, like BM sanitize_frequency).</summary>
        public string TuneRadio(CrewMember c, ItemEntity e)
        {
            if (!IsRadio(e.Def)) return null;
            if (e.Holder != c && (ItemWorldPos(e) - c.Position).magnitude > 1.6f) return "Слишком далеко.";
            int lo = FreeRange(e.Def) ? 1201 : 1441, hi = FreeRange(e.Def) ? 1599 : 1489;
            int f = RadioFreq(e) + 2;
            if (f > hi) f = lo;
            if (f % 2 == 0) f++;
            e.RadioFreq = f;
            Sfx("button", c.Position);
            string ch = ChannelOfFrequency(f);
            return e.Def.name + ": частота " + FreqText(f) + (ch != null ? " (" + ch + ")" : "") + ".";
        }

        public string ChannelOfFrequency(int f)
        {
            if (channelFreq == null) return f == FreqCommon ? "Общий" : null;
            foreach (KeyValuePair<string, int> kv in channelFreq) if (kv.Value == f) return kv.Key;
            return null;
        }

        /// <summary>radio Hear → talk_into: every microphone in range passes the words on.</summary>
        void RelayToRadios(CrewMember c, string text)
        {
            if (liveMics.Count == 0) return;
            HashSet<int> sent = new HashSet<int>();
            foreach (ItemEntity e in new List<ItemEntity>(liveMics))
            {
                if (!Items.Contains(e) || !e.On) { liveMics.Remove(e); continue; }
                Vector2 at = ItemWorldPos(e);
                if ((at - c.Position).magnitude > CanHearRange(e.Def) + 0.5f) continue;
                int f = RadioFreq(e);
                if (!sent.Add(f)) continue;   // one transmission a frequency, however many radios heard it
                TcommsSignal s = TcommsSend(f, at, VisibleName(c) + " (" + e.Def.name + "): " + text);
                if (!s.Done) continue;
                string heard = s.Compression > 0f ? Gibberish(text, s.Compression + 40f) : text;
                string ch = ChannelOfFrequency(f) ?? FreqText(f);
                ChatMessage m = Message(c, ch, RadioSystem.GeneralColor, heard);
                Radio.Post(m);
            }
        }
    }
}
