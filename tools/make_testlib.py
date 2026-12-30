"""Builds a small fake music library for testing Vinyl.

Real FLAC files written by hand: a short square-wave beep, then silence
(constant subframes keep them tiny), with Vorbis comments and, for some albums,
an embedded front cover. Needs Pillow for the covers.
Usage: python -I tools/make_testlib.py [out-folder]      (default: testdata/Music)
"""
import os, sys, struct, zlib, hashlib, shutil, json

RATE = 8000

# ---------- FLAC writer ----------
def crc8(data):
    c = 0
    for b in data:
        c ^= b
        for _ in range(8):
            c = ((c << 1) ^ 0x07) & 0xFF if c & 0x80 else (c << 1) & 0xFF
    return c

def crc16(data):
    c = 0
    for b in data:
        c ^= b << 8
        for _ in range(8):
            c = ((c << 1) ^ 0x8005) & 0xFFFF if c & 0x8000 else (c << 1) & 0xFFFF
    return c

def utf8_num(n):
    # FLAC's "UTF-8" coding of the frame's first sample number (up to 36 bits)
    if n < 0x80: return bytes([n])
    for length, lead, limit in ((2, 0xC0, 0x800), (3, 0xE0, 0x10000), (4, 0xF0, 0x200000), (5, 0xF8, 0x4000000), (6, 0xFC, 0x80000000), (7, 0xFE, 1 << 36)):
        if n < limit:
            tail = []
            for _ in range(length - 1):
                tail.append(0x80 | (n & 0x3F)); n >>= 6
            return bytes([lead | n]) + bytes(reversed(tail))
    raise ValueError(n)

def frame(sample_no, blocksize, value):
    hdr = bytearray([0xFF, 0xF9])  # sync + reserved 0 + variable blocksize
    bs_code = 0x6 if blocksize <= 256 else 0x7
    hdr.append((bs_code << 4) | 0x0)          # sample rate from STREAMINFO
    hdr.append((0x0 << 4) | (0x1 << 1))       # mono, 8 bits per sample
    hdr += utf8_num(sample_no)
    hdr += bytes([blocksize - 1]) if bs_code == 0x6 else struct.pack(">H", blocksize - 1)
    hdr.append(crc8(hdr))
    body = bytes(hdr) + bytes([0x00, value & 0xFF])  # constant subframe
    return body + struct.pack(">H", crc16(body))

def block(btype, data, last=False):
    return bytes([(0x80 if last else 0) | btype]) + len(data).to_bytes(3, "big") + data

def vorbis(tags):
    vendor = b"vinyl-testlib"
    out = struct.pack("<I", len(vendor)) + vendor + struct.pack("<I", len(tags))
    for k, v in tags:
        e = (k + "=" + v).encode("utf-8"); out += struct.pack("<I", len(e)) + e
    return out

def picture(png, w, h):
    mime = b"image/jpeg"
    return (struct.pack(">I", 3) + struct.pack(">I", len(mime)) + mime + struct.pack(">I", 0)
            + struct.pack(">IIII", w, h, 24, 0) + struct.pack(">I", len(png)) + png)

def write_flac(path, seconds, tags, png=None, beep_hz=330):
    total = int(seconds * RATE)
    frames = []; pos = 0
    half = max(16, RATE // (2 * beep_hz))
    beep_end = min(total, int(0.6 * RATE)); hi = True
    while pos < beep_end:
        n = min(half, beep_end - pos)
        if n < 16: break
        frames.append(frame(pos, n, 40 if hi else -40)); pos += n; hi = not hi
    while pos < total:
        n = min(4096, total - pos)
        if n < 16: n = total - pos if total - pos >= 16 else 16
        frames.append(frame(pos, n, 0)); pos += n
    si = struct.pack(">HH", 16, 4096) + (0).to_bytes(3, "big") + (0).to_bytes(3, "big")
    packed = (RATE << 44) | (0 << 41) | (7 << 36) | pos  # rate 20b, channels-1 3b, bps-1 5b, total samples 36b
    si += packed.to_bytes(8, "big") + bytes(16)
    blocks = [(0, si), (4, vorbis(tags))]
    if png: blocks.append((6, picture(png, 300, 300)))
    meta = b"".join(block(t, d, i == len(blocks) - 1) for i, (t, d) in enumerate(blocks))
    with open(path, "wb") as f:
        f.write(b"fLaC" + meta + b"".join(frames))

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from testcovers import cover

# ---------- the library ----------
RAW = [
  ["Air", "Moon Safari", 1998, "La femme d'argent|7:11;Sexy Boy|4:58;All I Need|4:28;Kelly Watch the Stars|3:44;Talisman|4:16;Remember|2:34;You Make It Easy|4:00;Ce matin-là|3:38;New Star in the Sky|5:38;Le voyage de Pénélope|3:10"],
  ["Aphex Twin", "Selected Ambient Works 85–92", 1992, "Xtal;Tha;Pulsewidth;Ageispolis;i;Green Calx;Heliosphan;We Are the Music Makers;Schottkey 7th Path;Ptolemy;Hedphelym;Delphium;Actium"],
  ["Arctic Monkeys", "AM", 2013, "Do I Wanna Know?;R U Mine?;One for the Road;Arabella;I Want It All;No. 1 Party Anthem;Mad Sounds;Fireside;Why'd You Only Call Me When You're High?;Snap Out of It;Knee Socks;I Wanna Be Yours"],
  ["Björk", "Homogenic", 1997, "Hunter;Jóga;Unravel;Bachelorette;All Neon Like;5 Years;Immature;Alarm Call;Pluto;All Is Full of Love"],
  ["Boards of Canada", "Music Has the Right to Children", 1998, "Wildlife Analysis|1:16;An Eagle in Your Mind|6:23;The Color of the Fire|1:45;Telephasic Workshop|6:35;Triangles & Rhombuses|1:50;Sixtyten|5:48;Turquoise Hexagon Sun|5:07;Kaini Industries|1:00;Bocuma|1:35;Roygbiv|2:31;Rue the Whirl|6:39;Aquarius|5:58;Olson|1:31;Pete Standing Alone|6:07;Smokes Quantity|3:07;Open the Light|4:25;One Very Important Thought|1:14"],
  ["Bonobo", "Black Sands", 2010, "Prelude;Kiara;Kong;Eyesdown;El Toro;We Could Forever;1009;All in Forms;The Keeper;Stay the Same;Animals;Black Sands"],
  ["Burial", "Untrue", 2007, "Untitled|0:45;Archangel|3:58;Near Dark|3:54;Ghost Hardware|4:53;Endorphin|2:57;Etched Headplate|5:59;In McDonalds|2:09;Untrue|6:16;Shell of Light|4:40;Dog Shelter|2:59;Homeless|5:20;UK|1:43;Raver|4:58"],
  ["Daft Punk", "Discovery", 2001, "One More Time|5:20;Aerodynamic|3:27;Digital Love|4:58;Harder, Better, Faster, Stronger|3:44;Crescendolls|3:31;Nightvision|1:44;Superheroes|3:57;High Life|3:21;Something About Us|3:51;Voyager|3:47;Veridis Quo|5:44;Short Circuit|3:26;Face to Face|3:58;Too Long|10:00"],
  ["Daft Punk", "Random Access Memories", 2013, "Give Life Back to Music|4:34;The Game of Love|5:21;Giorgio by Moroder|9:04;Within|3:48;Instant Crush|5:37;Lose Yourself to Dance|5:53;Touch|8:18;Get Lucky|6:09;Beyond|4:50;Motherboard|5:41;Fragments of Time|4:39;Doin' It Right|4:11;Contact|6:21"],
  ["Fleetwood Mac", "Rumours", 1977, "Second Hand News;Dreams;Never Going Back Again;Don't Stop;Go Your Own Way;Songbird;The Chain;You Make Loving Fun;I Don't Want to Know;Oh Daddy;Gold Dust Woman"],
  ["Khruangbin", "Con Todo El Mundo", 2018, "Cómo Me Quieres;Lady and Man;Maria También;August 10;Como Te Quiero;Shades of Man;Evan Finds the Third Room;Rules;Friday Morning;Order of Operations"],
  ["LCD Soundsystem", "Sound of Silver", 2007, "Get Innocuous!;Time to Get Away;North American Scum;Someone Great;All My Friends;Us v Them;Watch the Tapes;Sound of Silver;New York, I Love You but You're Bringing Me Down"],
  ["Massive Attack", "Blue Lines", 1991, "Safe from Harm;One Love;Blue Lines;Be Thankful for What You've Got;Five Man Army;Unfinished Sympathy;Daydreaming;Lately;Hymn of the Big Wheel"],
  ["Massive Attack", "Mezzanine", 1998, "Angel|6:18;Risingson|5:29;Teardrop|5:29;Inertia Creeps|5:56;Exchange|4:11;Dissolved Girl|6:07;Man Next Door|5:55;Black Milk|6:20;Mezzanine|5:54;Group Four|8:13;(Exchange)|4:11"],
  ["Nirvana", "Nevermind", 1991, "Smells Like Teen Spirit;In Bloom;Come as You Are;Breed;Lithium;Polly;Territorial Pissings;Drain You;Lounge Act;Stay Away;On a Plain;Something in the Way"],
  ["Pink Floyd", "The Dark Side of the Moon", 1973, "Speak to Me;Breathe;On the Run;Time;The Great Gig in the Sky;Money;Us and Them;Any Colour You Like;Brain Damage;Eclipse"],
  ["Portishead", "Dummy", 1994, "Mysterons|5:02;Sour Times|4:11;Strangers|3:58;It Could Be Sweet|4:20;Wandering Star|4:51;It's a Fire|3:48;Numb|3:54;Roads|5:05;Pedestal|3:39;Biscuit|5:01;Glory Box|5:06"],
  ["Portishead", "Third", 2008, "Silence;Hunter;Nylon Smile;The Rip;Plastic;We Carry On;Deep Water;Machine Gun;Small;Magic Doors;Threads"],
  ["Radiohead", "OK Computer", 1997, "Airbag|4:44;Paranoid Android|6:23;Subterranean Homesick Alien|4:27;Exit Music (For a Film)|4:24;Let Down|4:59;Karma Police|4:21;Fitter Happier|1:57;Electioneering|3:50;Climbing Up the Walls|4:45;No Surprises|3:48;Lucky|4:19;The Tourist|5:24"],
  ["Radiohead", "In Rainbows", 2007, "15 Step|3:57;Bodysnatchers|4:02;Nude|4:15;Weird Fishes/Arpeggi|5:18;All I Need|3:48;Faust Arp|2:09;Reckoner|4:50;House of Cards|5:28;Jigsaw Falling into Place|4:08;Videotape|4:39"],
  ["Tame Impala", "Currents", 2015, "Let It Happen;Nangs;The Moment;Yes I'm Changing;Eventually;Gossip;The Less I Know the Better;Past Life;Disciples;'Cause I'm a Man;Reality in Motion;Love/Paranoia;New Person, Same Old Mistakes"],
  ["Tycho", "Awake", 2014, "Awake;Montana;L;Dye;See;Apogee;Spectre;Plains"],
]
GENRE = {"Air": "Downtempo", "Aphex Twin": "Ambient", "Arctic Monkeys": "Indie rock", "Björk": "Art pop", "Boards of Canada": "Electronic", "Bonobo": "Downtempo", "Burial": "Dubstep", "Daft Punk": "House", "Fleetwood Mac": "Soft rock", "Khruangbin": "Psych funk", "LCD Soundsystem": "Dance punk", "Massive Attack": "Trip hop", "Nirvana": "Grunge", "Pink Floyd": "Prog rock", "Portishead": "Trip hop", "Radiohead": "Alt rock", "Tame Impala": "Psych pop", "Tycho": "Chillwave"}
MIXES = {
    "YT Chill Mix": [
        ("Massive Attack - Teardrop (Official Video).flac", [("TITLE", "Teardrop"), ("ARTIST", "Massive Attack")]),
        ("Portishead – Glory Box [HD].flac", []), ("Bonobo - Kerala (Official Video).flac", []), ("track_07.flac", []),
        ("Khruangbin - Maria También (Audio).flac", []), ("Nujabes - Aruarian Dance.flac", [("TITLE", "Aruarian Dance"), ("ARTIST", "Nujabes")]),
        ("videoplayback (3).flac", []), ("Tycho - Awake.flac", []), ("Air - La Femme d'Argent (Live).flac", []),
        ("Emancipator - Soon It Will Be Cold Enough.flac", [("TITLE", "Soon It Will Be Cold Enough"), ("ARTIST", "Emancipator")])],
    "YT Road Trip": [("Daft Punk - Get Lucky (Radio Edit).flac", []), ("Tame Impala - The Less I Know The Better (Official Video).flac", []), ("01 - Unknown.flac", []), ("Fleetwood Mac - Dreams.flac", [("TITLE", "Dreams"), ("ARTIST", "Fleetwood Mac")])],
}
LIVE = {"Live recordings": {
    "_files": [("Massive Attack - Teardrop (live, Glastonbury 2008).flac", "Massive Attack", 341), ("Air - Sexy Boy (live).flac", "Air", 302)],
    "Radiohead": {"2003 — Glastonbury": "There There;2 + 2 = 5;Sit Down. Stand Up.;Karma Police;Paranoid Android;Lucky;Everything in Its Right Place",
                  "2008 — Victoria Park": {"CD1": "15 Step;Bodysnatchers;Nude;Pyramid Song;Weird Fishes/Arpeggi", "CD2": "Reckoner;Videotape;Idioteque;Fake Plastic Trees"}},
    "Portishead": {"1997 — Roseland NYC": "Humming;Cowboys;All Mine;Mysterons;Sour Times;Glory Box"}}}

def h(s):
    v = 7
    for ch in s: v = (v * 31 + ord(ch)) & 0xFFFFFFFF
    return v

def safe(n): return "".join("_" if c in '\\/:*?"<>|' else c for c in n)

def secs(d): m, s = d.split(":"); return int(m) * 60 + int(s)

def main(out):
    if os.path.isdir(out): shutil.rmtree(out)
    os.makedirs(out)
    count = 0
    for i, (artist, album, year, tracks) in enumerate(RAW):
        d = os.path.join(out, safe(artist), safe(album)); os.makedirs(d, exist_ok=True)
        png = cover(album)
        if png and i % 3 == 0:  # some libraries keep the picture next to the songs
            with open(os.path.join(d, "cover.jpg"), "wb") as f: f.write(png)
        items = tracks.split(";")
        for k, t in enumerate(items):
            n, _, dur = t.partition("|")
            sec = secs(dur) if dur else 140 + h(n) % 220
            tags = [("TITLE", n), ("ARTIST", artist), ("ALBUMARTIST", artist), ("ALBUM", album), ("DATE", str(year)), ("TRACKNUMBER", str(k + 1)), ("TRACKTOTAL", str(len(items))), ("GENRE", GENRE.get(artist, ""))]
            write_flac(os.path.join(d, "%02d - %s.flac" % (k + 1, safe(n))), sec, tags, png, 260 + (k * 37) % 300); count += 1
    for mix, files in MIXES.items():
        d = os.path.join(out, mix); os.makedirs(d)
        for k, (fn, tags) in enumerate(files):
            write_flac(os.path.join(d, fn), 160 + h(fn) % 200, tags); count += 1
        # a playlist folder keeps its own order in a synced file
        with open(os.path.join(d, ".player-order"), "w", encoding="utf-8") as f:
            f.write("\n".join(fn for fn, _ in files) + "\n")
        with open(os.path.join(d, ".vinyl-folder.json"), "w", encoding="utf-8") as f:
            json.dump({"type": "playlist"}, f)
    def live(base, node, artist):
        nonlocal count
        for name, v in node.items():
            if name == "_files":
                for fn, a, sec in v:
                    write_flac(os.path.join(base, fn), sec, [("TITLE", fn.split(" - ", 1)[1].rsplit(".", 1)[0]), ("ARTIST", a)]); count += 1
                continue
            d = os.path.join(base, safe(name)); os.makedirs(d, exist_ok=True)
            a = name if name in ("Radiohead", "Portishead") else artist
            if isinstance(v, str):
                for k, n in enumerate(v.split(";")):
                    write_flac(os.path.join(d, "%02d %s.flac" % (k + 1, safe(n))), 150 + h(n) % 260, [("TITLE", n), ("ARTIST", a), ("ALBUM", name), ("TRACKNUMBER", str(k + 1))]); count += 1
            else:
                live(d, v, a)
    live(out, LIVE, "")
    with open(os.path.join(out, "Live recordings", ".vinyl-folder.json"), "w", encoding="utf-8") as f:
        json.dump({"type": "other"}, f)
    print(count, "files in", out)

if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "..", "testdata", "Music"))
