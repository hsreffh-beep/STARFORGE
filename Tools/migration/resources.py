"""Audio and the other resources.

Audio: OGG Vorbis (the identification header gives channels and sample rate; the last page's granule position over
the rate gives the length), WAV (RIFF fmt chunk), MP3 (the first frame header: rate, channels; length from the
bitrate), MIDI (format, tracks). Related systems: the .dm files that name the sound.
Other files: images (decoded with PIL: size, mode), fonts, JSON / XML (parsed), HTML / CSS / JS (size, lines),
archives (ZIP listing only: members, uncompressed size, unsafe paths — nothing is unpacked), everything else by size.
"""
import json, os, struct, wave, zipfile
import xml.etree.ElementTree as ET


def ogg_info(path):
    with open(path, "rb") as f:
        head = f.read(4096)
        if not head.startswith(b"OggS"):
            raise ValueError("not an Ogg stream")
        i = head.find(b"\x01vorbis")
        if i < 0:
            j = head.find(b"OpusHead")
            if j < 0:
                raise ValueError("no Vorbis/Opus header")
            ch = head[j + 9]
            rate = struct.unpack("<I", head[j + 12:j + 16])[0]
            codec, granule_rate = "opus", 48000
        else:
            ch = head[i + 11]
            rate = struct.unpack("<I", head[i + 12:i + 16])[0]
            codec, granule_rate = "vorbis", rate
        size = os.path.getsize(path)
        f.seek(max(0, size - 65536))
        tail = f.read()
        k = tail.rfind(b"OggS")
        granule = struct.unpack("<q", tail[k + 6:k + 14])[0] if k >= 0 else -1
    return {"codec": codec, "channels": ch, "sample_rate": rate, "duration": round(granule / float(granule_rate), 3) if granule > 0 and granule_rate else None}


def wav_info(path):
    w = wave.open(path, "rb")
    try:
        return {"codec": "pcm", "channels": w.getnchannels(), "sample_rate": w.getframerate(), "bits": w.getsampwidth() * 8,
                "duration": round(w.getnframes() / float(w.getframerate()), 3)}
    finally:
        w.close()


def mp3_info(path):
    rates = [44100, 48000, 32000]
    bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]
    data = open(path, "rb").read(65536)
    i = 10 + ((data[6] << 21) | (data[7] << 14) | (data[8] << 7) | data[9]) if data[:3] == b"ID3" else 0
    while i < len(data) - 4:
        if data[i] == 0xFF and (data[i + 1] & 0xE0) == 0xE0:
            b = data[i + 2]
            br = bitrates[(b >> 4) & 15] if ((b >> 4) & 15) < 15 else 0
            rate = rates[(b >> 2) & 3] if ((b >> 2) & 3) < 3 else 0
            ch = 1 if (data[i + 3] >> 6) == 3 else 2
            dur = os.path.getsize(path) * 8 / (br * 1000.0) if br else None
            return {"codec": "mp3", "channels": ch, "sample_rate": rate, "bitrate_kbps": br, "duration": round(dur, 3) if dur else None}
        i += 1
    raise ValueError("no MP3 frame")


def midi_info(path):
    d = open(path, "rb").read(14)
    if d[:4] != b"MThd":
        raise ValueError("not MIDI")
    fmt, tracks, div = struct.unpack(">HHH", d[8:14])
    return {"codec": "midi", "format": fmt, "tracks": tracks, "division": div}


EMPTY = "source defect: empty file (0 bytes) in BlueMoon"


def sniff(path):
    """The real container, by its first bytes (BM has MP3 and WAV files named .ogg)."""
    h = open(path, "rb").read(12)
    if h.startswith(b"OggS"):
        return ".ogg"
    if h.startswith(b"RIFF") and h[8:12] == b"WAVE":
        return ".wav"
    if h.startswith(b"ID3") or (len(h) > 1 and h[0] == 0xFF and (h[1] & 0xE0) == 0xE0):
        return ".mp3"
    if h.startswith(b"MThd"):
        return ".mid"
    return None


def audio(path):
    ext = os.path.splitext(path)[1].lower()
    if os.path.getsize(path) == 0:
        raise ValueError(EMPTY)
    real = sniff(path)
    fn = {".ogg": ogg_info, ".wav": wav_info, ".mp3": mp3_info, ".mid": midi_info, ".midi": midi_info}.get(real or ext)
    if fn is None:
        raise ValueError("unknown audio format")
    out = fn(path)
    if real and real != ext and not (real == ".mid" and ext == ".midi"):
        out["extension_mismatch"] = "named %s, really %s" % (ext, real)
    return out


def other(path, cat):
    """What can be checked without unpacking or running anything."""
    if cat == "Image":
        from PIL import Image
        im = Image.open(path)
        im.verify()
        im = Image.open(path)
        return {"width": im.width, "height": im.height, "mode": im.mode, "format": im.format}
    if cat == "JSON Data":
        json.load(open(path, encoding="utf-8-sig"))
        return {"valid": True}
    if cat == "XML Data":
        ET.parse(path)
        return {"valid": True}
    if cat in ("HTML", "CSS", "JavaScript", "TypeScript", "Text", "Documentation", "YAML", "Python Source", "C# Source", "Script", "TOML", "CSV", "SQL"):
        with open(path, encoding="utf-8", errors="replace") as f:
            return {"lines": sum(1 for _ in f)}
    if cat == "Font":
        head = open(path, "rb").read(4)
        kind = {b"\x00\x01\x00\x00": "truetype", b"OTTO": "opentype", b"wOFF": "woff", b"wOF2": "woff2", b"true": "truetype"}.get(head, "unknown")
        return {"font_format": kind}
    if cat == "Archive":
        if not zipfile.is_zipfile(path):
            return {"archive": "not a zip (left alone)"}
        with zipfile.ZipFile(path) as z:
            names = z.infolist()
            unsafe = [n.filename for n in names if n.filename.startswith(("/", "\\")) or ".." in n.filename.replace("\\", "/").split("/") or ":" in n.filename]
            return {"members": len(names), "uncompressed": sum(n.file_size for n in names), "unsafe_paths": unsafe[:10], "unpacked": False}
    return {}
