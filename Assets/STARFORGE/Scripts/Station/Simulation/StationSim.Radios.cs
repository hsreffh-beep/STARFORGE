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

        // ------------------------------------------------------------ listening (radio.dm receive → canhear_range)

        List<ItemEntity> speakers = new List<ItemEntity>();
        float speakersAt = -10f;

        /// <summary>The speaker switch (BM listening, on by default): off, the radio stays silent.</summary>
        public string ToggleRadioSpeaker(CrewMember c, ItemEntity e)
        {
            if (!IsRadio(e.Def)) return null;
            e.Muted = !e.Muted;
            Sfx("button", c.Position);
            return e.Def.name + ": динамик " + (e.Muted ? "выключен" : "включён") + ".";
        }

        public static bool IsHeadset(ItemDef d) { return d != null && d.type.StartsWith("/obj/item/radio/headset"); }

        int FrequencyOfChannel(string channel)
        {
            if (string.IsNullOrEmpty(channel)) return 0;
            if (channelFreq != null) { int f; if (channelFreq.TryGetValue(channel, out f)) return f; }
            if (channel == "Общий") return FreqCommon;
            float mhz;
            return float.TryParse(channel, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out mhz) ? Mathf.RoundToInt(mhz * 10f) : 0;
        }

        /// <summary>Does this person hear a message on this radio channel? A headset on the ears (or a silicon's built-in
        /// radio) hears the channels; without one only a radio or an intercom does, with its speaker on, tuned to that
        /// frequency, within its canhear_range (3 tiles, an intercom 2) — or held.</summary>
        public bool HearsRadio(CrewMember p, string channel)
        {
            if (p == null || p.IsSilicon || GodMode) return true;
            if (IsDeaf(p)) return false;
            ItemEntity ears;
            if (p.Worn.TryGetValue("ears", out ears) && ears != null && IsHeadset(ears.Def)) return true;
            int f = FrequencyOfChannel(channel);
            if (f == 0) return true;   // not a radio frequency (system feeds)
            if (Elapsed - speakersAt > 1f || Elapsed < speakersAt)
            {
                speakersAt = Elapsed;
                speakers = Items.FindAll(e => IsRadio(e.Def));
            }
            foreach (ItemEntity e in speakers)
            {
                if (e.Muted || RadioFreq(e) != f || !Items.Contains(e)) continue;
                if (e.Holder == p) return true;
                if (IsHeadset(e.Def) && e.Holder != null) continue;   // BM headsets: canhear_range 0, only the one wearing it hears
                if ((ItemWorldPos(e) - p.Position).magnitude <= CanHearRange(e.Def) + 0.5f) return true;
            }
            return false;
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
