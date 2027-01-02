"""Makes public/sounds: one mp3 for each instrument with its notes one after another, and sounds.json, which says where each note is.

    python3 scripts/make-sounds.py <folder for the downloads>

The recordings are from two libraries that Versilian Studios gave to everybody (CC0 1.0): VSCO 2 Community Edition and the
Versilian Community Sample Library. The guitar and the round bass are calculated here. Needs numpy and ffmpeg.
"""

import json
import subprocess
import sys
import urllib.parse
import urllib.request
from pathlib import Path

import numpy as np

RATE = 44100
GAP = 0.08
OUT = Path(__file__).resolve().parent.parent / "public" / "sounds"
CACHE = Path(sys.argv[1]) / "downloads"

VSCO = "https://raw.githubusercontent.com/sgossner/VSCO-2-CE/master/"
VCSL = "https://raw.githubusercontent.com/sgossner/VCSL/master/"
STRUCK = VCSL + "Idiophones/Struck Idiophones/"
DRUMS = VCSL + "Membranophones/Struck Membranophones/"

# For each instrument: the address with a gap for the note, the notes as the library names them, the longest a note may be in
# seconds, and what the library calls middle C (60 there is 60 here plus this many semitones)
PITCHED = {
    "trumpet": (VSCO + "Brass/Trumpet/susvib/Sum_SHTrumpet_susvib_{}_v1_rr1.wav", ["F2", "A2", "D#3", "G3", "A#3", "D4", "F4", "A4"], 2.9),
    "clarinet": (VSCO + "Woodwinds/Clarinet/susLong/DCClar_susLong_{}_v2_rr1_sum.wav", ["D2", "A#2", "D3", "F3", "A#3", "D4", "A#4"], 2.9),
    "flute": (VSCO + "Woodwinds/Flute/susvib/LDFlute_susvib_{}_v1_1.wav", ["C3", "E3", "A3", "C4", "E4", "A4", "C5"], 2.9),
    "sax": (VCSL + "Aerophones/Reed Aerophones/Tenor Saxophone/Vibrato/BrettTenor_Vib_Main_{}.wav", ["D2_var2", "F#2_var3", "A#2_var4", "D3_var1", "F#3_var2", "A#3_var3", "D4_var1", "G4_var3"], 2.9),
    "bass": (VSCO + "Strings/Solo Contrabass/Pizz/BKCtbss_Pizz_{}_rr1.wav", ["E0_v3", "G0_v3", "A#0_v3", "D1_v1", "F#1_v1", "A1_v1", "C#2_v1", "E2_v1"], 1.9),
    "piano": (VCSL + "Chordophones/Zithers/Upright Piano, Knight/Sustains/Player_vl2_rr1_{}.wav", ["F1", "C#2", "A2", "D#3", "A3", "D#4", "A4", "F5"], 3.2),
    "epiano": (VCSL + "Electrophones/TX81Z/FM Piano/FMPiano_{}_vl2.wav", ["C1", "G#1", "E2", "C3", "G#3", "E4", "C5"], 2.8),
    "vibes": (STRUCK + "Vibraphone/Soft Mallets/Vibes_soft_{}_v2_rr1_Main.wav", ["F2", "C3", "G3", "D4", "A4", "E5"], 2.6),
    "marimba": (STRUCK + "Marimba/Marimba_hit_Outrigger_{}_med_01.wav", ["F1", "C2", "G2", "F3", "C4", "G4", "B4", "F5"], 1.3),
    "kalimba": (VCSL + "Idiophones/Plucked Idiophones/Kalimba, Kenya/Mbira6_Normal_MainSpirit_{}_vl3_rr2.wav", ["B2_k8", "F#3_k5", "B3_k3", "D#4_k13", "A4_k1", "B4_k15"], 1.8),
    "bells": (STRUCK + "Glockenspiel/glock_medium_{}_01.wav", ["G4", "C5", "G5", "C6"], 2.0),
    "banjo": (VCSL + "Chordophones/Composite Chordophones/Strumstick/Finger/Strumstick_Finger_{}_vl2_rr1.wav", ["Str1_Main_D2", "Str1_Main_G2", "Str2_Main_B2", "Str3_Main_E3", "Str3_Main_A3", "Str3_Main_D4", "Str3_Main_G3"], 2.0),
}

# For each drum the recording, its length in seconds and its loudness
KIT = {
    "kick": (DRUMS + "Bass Drum 1/BDrumNew_hit_v5_rr1_Sum.wav", 0.42, 1.0),
    "snare": (DRUMS + "Snare Drum, Modern 1/Snare2_HitSN_v7_rr1_Mid.wav", 0.4, 0.95),
    "ghost": (DRUMS + "Snare Drum, Modern 1/Snare2_HitSN_v3_rr1_Mid.wav", 0.3, 0.6),
    "rim": (DRUMS + "Snare Drum, Modern 3/Snare4_Xstick_v2_rr1_Mid.wav", 0.3, 0.8),
    "hat": (STRUCK + "Hi-Hat Cymbal/HiHat_HitC_v2_rr1_Mid.wav", 0.16, 0.6),
    "hat2": (STRUCK + "Hi-Hat Cymbal/HiHat_HitC_v2_rr2_Mid.wav", 0.16, 0.6),
    "open": (STRUCK + "Hi-Hat Cymbal/HiHat_HitO_rr1_Mid.wav", 0.7, 0.6),
    "pedal": (STRUCK + "Hi-Hat Cymbal/HiHat_Close_rr1_Mid.wav", 0.2, 0.5),
    "ride": (STRUCK + "Suspended Cymbal 2/susCymb2_hit_stick_mp1.wav", 1.3, 0.5),
    "crash": (STRUCK + "Suspended Cymbal 1/susCymb1_hit_f1.wav", 2.4, 0.7),
    "tom": (DRUMS + "Tom 1/Stick/TomH_HitS_v3_rr1_Mid.wav", 0.6, 0.9),
    "floor": (DRUMS + "Tom 2/Stick/TomL_HitS_v3_rr1_Mid.wav", 0.7, 0.9),
    "shaker": (STRUCK + "Shaker, Small/Mid_ShakerDouble_Down_rr1.wav", 0.2, 0.5),
    "shaker2": (STRUCK + "Shaker, Small/Mid_ShakerHighFaster_Up_rr1.wav", 0.15, 0.4),
    "clap": (STRUCK + "Claps/Clap_rr1.wav", 0.35, 0.8),
    "conga": (DRUMS + "Conga/Quinto_HitN_v3_rr1_Sum.wav", 0.4, 0.8),
    "tumba": (DRUMS + "Conga/Tumba_HitN_v3_rr1_Sum.wav", 0.5, 0.8),
    "tambourine": (STRUCK + "Tambourine 1/Tamb1_Hit_v1_rr1_Mid.wav", 0.3, 0.5),
    "stick": (DRUMS + "Snare Drum, Modern 1/Snare2_stick_v1_rr1_Mid.wav", 0.2, 0.8),
}


def fetch(address: str) -> np.ndarray:
    file = CACHE / urllib.parse.quote(address.split("/master/")[1], safe="").replace("%", "_")

    if not file.exists():
        file.parent.mkdir(parents=True, exist_ok=True)
        scheme, rest = address.split("://")
        with urllib.request.urlopen(f"{scheme}://{urllib.parse.quote(rest)}") as answer:
            file.write_bytes(answer.read())

    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", str(file), "-ac", "1", "-ar", str(RATE), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)


def cut(sound: np.ndarray, longest: float, fade: float = 0.25) -> np.ndarray:
    """Starts the sound at its first loud moment, and lets it end softly."""
    level = np.abs(sound)
    start = max(0, int(np.argmax(level > level.max() * 0.03)) - 60)
    sound = sound[start : start + int(longest * RATE)].copy()
    sound[:60] *= np.linspace(0, 1, 60)
    tail = min(len(sound) // 2, int(fade * RATE))
    sound[-tail:] *= np.linspace(1, 0, tail) ** 2
    return sound


def level_of(sound: np.ndarray, seconds: float) -> float:
    piece = sound[: int(seconds * RATE)]
    return float(np.sqrt(np.mean(piece**2)))


def note_number(name: str) -> int:
    name = next(p for p in reversed(name.split("_")) if p[0] in "ABCDEFG" and p[-1].isdigit())
    return {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}[name[0]] + ("#" in name) + 12 * (int(name.strip("ABCDEFG#")) + 1)


def pitch_of(sound: np.ndarray, about: int) -> float:
    """The real pitch near a named one: the same note in any octave, measured from the sound itself."""
    piece = sound[int(0.12 * RATE) : int(0.12 * RATE) + 32768]
    piece = np.pad(piece, (0, max(0, 32768 - len(piece)))) * np.hanning(32768)
    power = np.abs(np.fft.rfft(piece, 1 << 18)) ** 2
    hertz = np.fft.rfftfreq(1 << 18, 1 / RATE)
    best = (-1.0, float(about))

    for octave in (0, 12, 24):
        for cents in range(-70, 71, 2):
            tone = 440 * 2 ** ((about + octave + cents / 100 - 69) / 12)
            total = sum(np.log1p(power[int(np.searchsorted(hertz, tone * k))] / power.max() * 1e4) / k for k in range(1, 7) if tone * k < RATE / 2)
            # A lower octave than the real one has silent odd partials
            if total > best[0] * (1.0 if octave == 0 else 1.12):
                best = (total, about + octave + cents / 100)

    return best[1]


def pluck(number: int, seconds: float, bright: float, rng: np.random.Generator) -> np.ndarray:
    """A plucked nylon string: a burst of noise that goes round in a string and loses its edge."""
    tone = 440 * 2 ** ((number - 69) / 12)
    period = RATE / tone
    whole = int(period - 0.5)
    part = period - 0.5 - whole
    burst = rng.uniform(-1, 1, whole + 1)
    for _ in range(3 if bright < 0.5 else 1):
        burst = 0.5 * (burst + np.roll(burst, 1))
    # Plucked at a fifth of the string
    burst -= 0.8 * np.roll(burst, int(whole * 0.21))
    line = burst.copy()
    sound = np.zeros(int(seconds * RATE))
    keep = 0.9972 ** (110 / max(tone, 60)) if tone < 200 else 0.9965
    before = 0.0
    for i in range(len(sound)):
        at = i % (whole + 1)
        now = line[at]
        sound[i] = now
        after = line[(at + 1) % (whole + 1)]
        soft = 0.5 * (now + after)
        value = (1 - part) * soft + part * before
        before = soft
        line[at] = keep * value
    spectrum = np.fft.rfft(sound)
    hertz = np.fft.rfftfreq(len(sound), 1 / RATE)
    # The wooden box: two warm bumps and a soft top
    body = 1 + 1.3 * np.exp(-(((hertz - 110) / 45) ** 2)) + 0.9 * np.exp(-(((hertz - 215) / 60) ** 2))
    body *= 1 / np.sqrt(1 + (hertz / (3200 if bright > 0.5 else 2300)) ** 4) * (hertz / (hertz + 45))
    return np.fft.irfft(spectrum * body, len(sound))


def round_bass(number: int, seconds: float) -> np.ndarray:
    tone = 440 * 2 ** ((number - 69) / 12)
    t = np.arange(int(seconds * RATE)) / RATE
    sound = np.zeros_like(t)
    for k in range(1, 14):
        if tone * k < 5000:
            sound += np.sin(2 * np.pi * tone * k * t + 0.3 * k) / k**1.25 * np.exp(-t * (1.1 + 1.6 * k))
    thump = np.sin(2 * np.pi * tone * 2 * t) * np.exp(-t * 40) * 0.25
    return np.tanh(1.6 * (sound + thump)) * np.minimum(1, t / 0.004)


def write(name: str, notes: list[tuple[str | float, np.ndarray]], book: dict) -> None:
    pieces, entries, at = [], [], GAP
    pieces.append(np.zeros(int(GAP * RATE)))
    for key, sound in notes:
        entries.append([key, round(at, 4), round(len(sound) / RATE, 3)])
        pieces += [sound, np.zeros(int(GAP * RATE))]
        at += len(sound) / RATE + int(GAP * RATE) / RATE
    whole = np.concatenate(pieces)
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-", "-c:a", "libmp3lame", "-b:a", "80k", str(OUT / f"{name}.mp3")], input=whole.astype(np.float32).tobytes(), check=True)
    book[name] = entries
    print(f"{name}: {len(notes)} notes, {(OUT / f'{name}.mp3').stat().st_size // 1024} kB, " + " ".join(str(e[0]) for e in entries))


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    book: dict = {}

    for name, (address, names, longest) in PITCHED.items():
        notes = []
        for n in names:
            sound = cut(fetch(address.format(n)), longest)
            sound *= 0.12 / level_of(sound, 0.6)
            notes.append((round(pitch_of(sound, note_number(n)), 2), sound * min(1, 0.97 / np.abs(sound).max())))
        write(name, notes, book)

    rng = np.random.default_rng(5)
    guitar = [(n, cut(pluck(n, 2.4, 0.4, rng), 2.4)) for n in (40, 45, 50, 55, 59, 64, 69, 74)]
    write("guitar", [(n, s * min(0.12 / level_of(s, 0.6), 0.97 / np.abs(s).max())) for n, s in guitar], book)
    deep = [(n, cut(round_bass(n, 1.6), 1.6)) for n in (28, 33, 38, 43, 48)]
    write("deep", [(n, s * min(0.16 / level_of(s, 0.6), 0.97 / np.abs(s).max())) for n, s in deep], book)

    kit = []
    for name, (address, longest, loud) in KIT.items():
        sound = cut(fetch(address), longest, longest * 0.6)
        kit.append((name, sound * (loud * 0.9 / np.abs(sound).max())))
    t = np.arange(int(0.32 * RATE)) / RATE
    thud = np.sin(2 * np.pi * (46 * t + 9 * (1 - np.exp(-t * 34)))) * np.exp(-t * 11)
    thud += np.exp(-t * 700) * rng.uniform(-0.35, 0.35, len(t))
    kit.append(("thud", cut(np.tanh(1.5 * thud), 0.32, 0.12) * 0.9))
    hiss = rng.normal(0, 1, int(0.34 * RATE))
    spectrum = np.fft.rfft(hiss) * (lambda f: np.exp(-(((f - 4200) / 2600) ** 2)))(np.fft.rfftfreq(len(hiss), 1 / RATE))
    sweep = np.fft.irfft(spectrum, len(hiss)) * np.hanning(len(hiss)) ** 0.8
    kit.append(("brush", sweep / np.abs(sweep).max() * 0.35))
    write("kit", kit, book)
    (OUT / "sounds.json").write_text(json.dumps(book, separators=(",", ":")) + "\n")


main()
