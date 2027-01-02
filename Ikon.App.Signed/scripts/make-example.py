"""Writes public/example/card.json: the made-up card of the first page, as real pen strokes, and the times of its song.

The letters come from handwriting fonts (SIL Open Font License), thinned to the line a pen would follow, with the
width of the letter as the pressure. Change SIGNERS, PLACES and SONG and run:

    pip install numpy pillow scikit-image
    python scripts/make-example.py <folder with the .ttf files of the Google Fonts named in HANDS> <what 'ikon ai speech transcribe
        public/example/song.mp3 --model ElevenScribe3 --field timestamps=Word --format json' wrote>
"""
import difflib, json, math, random, re, sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt
from skimage.morphology import skeletonize

WIDTH = 460
EM = 160
HANDS = {
    "reenie": ("ReenieBeanie.ttf", 60, 41), "nothing": ("NothingYouCouldDo.ttf", 36, 52), "covered": ("CoveredByYourGrace.ttf", 47, 46),
    "gochi": ("GochiHand-Regular.ttf", 43, 45), "patrick": ("PatrickHand-Regular.ttf", 41, 47), "caveat": ("Caveat%5Bwght%5D.ttf", 50, 45), "kalam": ("Kalam-Regular.ttf", 36, 49),
}
folder = Path(sys.argv[1])
rnd = random.Random(14)
glyphs = {}


def trace(mask):
    """The centre lines of a letter, as paths of (x, y, half width)."""
    line, wide = skeletonize(mask), distance_transform_edt(mask)
    points = {(int(x), int(y)) for y, x in zip(*np.nonzero(line))}
    near = lambda p: [q for q in ((p[0] + dx, p[1] + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if dx or dy) if q in points]
    paths, left = [], set(points)
    while left:
        ends = [p for p in left if len([q for q in near(p) if q in left]) <= 1]
        at = min(ends or left, key=lambda p: p[0] + p[1] * 0.35)
        path = [at]
        left.discard(at)
        while True:
            options = [q for q in near(path[-1]) if q in left]
            if not options:
                break
            back = path[max(0, len(path) - 7)]
            ahead = (path[-1][0] - back[0], path[-1][1] - back[1])
            step = max(options, key=lambda q: (q[0] - path[-1][0]) * ahead[0] + (q[1] - path[-1][1]) * ahead[1])
            # What lies beside the line belongs to it
            for q in options:
                if abs(q[0] - step[0]) + abs(q[1] - step[1]) == 1:
                    left.discard(q)
            left.discard(step)
            path.append(step)
        # A short line is a leftover of thinning, except a dot, which touches nothing
        is_dot = all(q in path or abs(q[0] - path[0][0]) + abs(q[1] - path[0][1]) > 8 for q in points)
        if len(path) > 5 or is_dot or not paths:
            paths.append([(x, y, float(wide[y, x])) for x, y in path])
    return sorted(paths, key=lambda p: min(q[0] for q in p))


def letter(hand, char):
    if (hand, char) not in glyphs:
        font = ImageFont.truetype(str(folder / HANDS[hand][0]), EM)
        picture = Image.new("L", (EM * 2, EM * 2), 0)
        ImageDraw.Draw(picture).text((EM // 2, EM // 4), char, font=font, fill=255)
        glyphs[hand, char] = ([[((x - EM / 2) / EM, (y - EM / 4) / EM, w / EM) for x, y, w in p] for p in trace(np.array(picture) > 110)], font.getlength(char) / EM)
    return glyphs[hand, char]


def smooth(path):
    for _ in range(3):
        path = [path[0]] + [tuple((a + 2 * b + c) / 4 for a, b, c in zip(path[i - 1], path[i], path[i + 1])) for i in range(1, len(path) - 1)] + [path[-1]] if len(path) > 2 else path
    return path[::4] + ([path[-1]] if len(path) % 4 != 1 else []) if len(path) > 8 else path


def write(text, hand, pen, color, x, y, scale=1.0, width=WIDTH - 40):
    """Words in lines, from the left edge x and the top y."""
    size, lead = HANDS[hand][1] * scale, HANDS[hand][2] * scale
    strokes, at, line = [], x, 0
    for word in text.split(" "):
        long = sum(letter(hand, c)[1] for c in word) * size
        if at > x and at + long > x + width:
            at, line = x + rnd.uniform(-3, 5), line + 1
        for char in word:
            paths, advance = letter(hand, char)
            dy = rnd.uniform(-1.2, 1.2)
            for path in paths:
                strokes.append(stroke([(at + px * size, y + line * lead + py * size + dy, min(1, pw * 14)) for px, py, pw in smooth(path)], pen, color))
            at += advance * size
        at += size * 0.27
    return strokes, y + (line + 1) * lead


def stroke(points, pen, color):
    flat = []
    for px, py, pressure in points:
        flat += [round(px, 1), round(py, 1), round(max(0.15, pressure), 2)]
    return {"pen": pen, "color": color, "points": flat}


# Doodles: each is a list of lines in a box of 100, through which a soft curve is drawn

def curve(points, count=9):
    if len(points) < 3:
        return points
    out, ends = [], [points[0]] + points + [points[-1]]
    for i in range(1, len(ends) - 2):
        a, b, c, d = ends[i - 1:i + 3]
        for k in range(count):
            t = k / count
            out.append(tuple(0.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1)))
    return out + [points[-1]]


def ring(cx, cy, rx, ry, begin=-0.4, turn=1.06):
    return [(cx + rx * math.cos(begin + a / 22 * math.tau * turn), cy + ry * math.sin(begin + a / 22 * math.tau * turn)) for a in range(23)]


def fill(points, gap=7):
    """Goes to and fro inside an outline, as somebody who colours in."""
    out, side = [], False
    low, high = min(p[1] for p in points), max(p[1] for p in points)
    y = low + gap * 0.7
    while y < high - 1:
        xs = sorted(a[0] + (y - a[1]) / (b[1] - a[1]) * (b[0] - a[0]) for a, b in zip(points, points[1:] + points[:1]) if (a[1] - y) * (b[1] - y) < 0)
        if len(xs) >= 2:
            ends = [(xs[0] + 1.5, y), (xs[-1] - 1.5, y + gap * 0.45)]
            out += ends[::-1] if side else ends
            side = not side
        y += gap
    return out


BUS = curve([(4, 62), (3, 34), (9, 25), (50, 23), (90, 24), (97, 34), (98, 63), (97, 66)], 6)
DUCK = curve([(38, 38), (30, 24), (42, 14), (54, 22), (52, 36), (70, 42), (92, 34), (86, 60), (64, 72), (38, 66), (34, 50), (40, 38)], 6)
GLOVE = curve([(30, 92), (28, 62), (12, 48), (18, 40), (32, 50), (30, 20), (39, 18), (43, 44), (45, 12), (55, 12), (55, 44), (60, 16), (69, 19), (66, 48), (73, 32), (81, 36), (73, 66), (71, 92)], 5)
CUP = curve([(18, 38), (22, 74), (32, 88), (62, 88), (72, 74), (76, 38)], 6)
DOODLES = {
    "bus": lambda main, second: [("felt", second, fill([(6, 40), (95, 40), (95, 62), (6, 62)], 8)), ("ink", main, BUS), ("ink", main, [(4, 64), (98, 65)]), ("ink", main, ring(24, 68, 9, 9)), ("ink", main, ring(76, 68, 9, 9)),
                                 ("ink", main, curve([(10, 31), (28, 30), (28, 42), (10, 43), (10, 31)], 4)), ("ink", main, curve([(35, 30), (53, 30), (53, 42), (35, 42), (35, 30)], 4)), ("ink", main, curve([(60, 30), (77, 30), (77, 42), (60, 42), (60, 30)], 4)), ("ink", main, curve([(84, 31), (92, 31), (92, 60), (84, 60), (84, 31)], 4))],
    "duck": lambda main, second: [("crayon", second, fill(DUCK, 6)), ("ink", main, DUCK), ("ink", main, curve([(30, 25), (18, 29), (30, 33)])), ("ink", main, ring(42, 23, 1.6, 1.6)), ("ink", main, curve([(56, 48), (68, 56), (80, 48)]))],
    "duckling": lambda main, second: [("crayon", second, fill(DUCK, 9)), ("ink", main, DUCK), ("ink", main, curve([(30, 25), (18, 29), (30, 33)])), ("ink", main, ring(42, 23, 2.4, 2.4))],
    "glove": lambda main, second: [("crayon", second, fill(GLOVE, 6)), ("ink", main, GLOVE), ("ink", main, [(29, 78), (72, 79)]), ("ink", main, [(29, 84), (72, 85)])],
    "cup": lambda main, second: [("felt", second, fill([(22, 44), (73, 44), (69, 78), (30, 86), (25, 78)], 8)), ("ink", main, CUP), ("ink", main, ring(47, 38, 29, 6)), ("ink", main, curve([(74, 46), (92, 46), (88, 68), (70, 72)])),
                                 ("ink", main, curve([(36, 28), (30, 20), (38, 12), (33, 3)])), ("ink", main, curve([(52, 28), (46, 20), (54, 12), (49, 3)]))],
    "moon": lambda main, second: [("gold", main, curve([(60, 6), (30, 14), (14, 46), (28, 80), (62, 92), (84, 82), (56, 72), (44, 48), (52, 22), (60, 6)], 5)), ("gold", main, fill([(56, 10), (30, 18), (18, 46), (30, 76), (60, 88), (52, 72), (40, 48), (48, 22)], 6))],
    "star": lambda main, second: [("gold", main, [(50, 4), (62, 38), (97, 38), (69, 59), (80, 94), (50, 73), (20, 94), (31, 59), (3, 38), (38, 38), (50, 4)])],
    "dog": lambda main, second: [("crayon", second, fill(curve([(30, 34), (28, 60), (40, 78), (60, 78), (72, 60), (70, 34), (50, 24)], 5), 7)), ("ink", main, curve([(30, 34), (50, 24), (70, 34), (73, 58), (62, 78), (50, 82), (38, 78), (27, 58), (30, 34)], 6)),
                                 ("felt", main, curve([(30, 32), (14, 34), (12, 62), (24, 64), (29, 44)], 5)), ("felt", main, curve([(70, 32), (86, 34), (88, 62), (76, 64), (71, 44)], 5)), ("ink", main, ring(41, 48, 2, 2.4)), ("ink", main, ring(59, 48, 2, 2.4)), ("felt", main, ring(50, 60, 4, 2.6)),
                                 ("ink", main, curve([(50, 63), (49, 69), (41, 70)])), ("ink", main, curve([(50, 63), (52, 69), (60, 70)]))],
    "note": lambda main, second: [("ink", main, [(34, 78), (36, 18), (78, 10), (76, 68)]), ("felt", main, ring(26, 80, 9, 6)), ("felt", main, ring(68, 70, 9, 6)), ("ink", main, [(36, 28), (77, 20)])],
    "heart": lambda main, second: [("felt", main, curve([(50, 90), (12, 50), (10, 24), (30, 12), (50, 32), (70, 12), (90, 24), (88, 50), (50, 90)], 7))],
    "line": lambda main, second: [("ink", main, curve([(0, 50), (24, 46), (50, 54), (76, 46), (100, 50)], 6))],
}


def doodle(name, x, y, size, main, second=0):
    return [stroke([(x + p[0] * size / 100 + rnd.uniform(-0.25, 0.25), y + p[1] * size / 100 + rnd.uniform(-0.25, 0.25), 0.5 + 0.25 * math.sin(i * 0.5)) for i, p in enumerate(points)], pen, color) for pen, color, points in DOODLES[name](main, second)]


# Colours by number: 0 violet ink, 1 blue, 2 red, 3 green, 4 orange, 5 pink, 6 brown, 7 yellow
SIGNERS = [
    {"id": "tomas", "name": "Tomas", "words": "You saw me running and held the bus. I was only out for milk!", "hand": "covered", "pen": "ink", "color": 1, "art": [("bus", 268, 118, 170, 1, 7)]},
    {"id": "priya", "name": "Priya", "words": "My glove lived in your lost box for two winters, between the scarves and the odd socks.", "hand": "nothing", "pen": "ink", "color": 0, "art": [("glove", 300, -170, 110, 0, 2)], "down": 218},
    {"id": "aino", "name": "Aino", "words": "Pysäytit koko bussin, jotta seitsemän ankanpoikaa pääsi yli tien.", "hand": "reenie", "pen": "ballpoint", "color": 3, "art": [("duck", 150, 138, 80, 6, 7), ("duckling", 236, 172, 44, 6, 7), ("duckling", 284, 175, 40, 6, 7), ("duckling", 328, 171, 43, 6, 7), ("duckling", 376, 176, 38, 6, 7)]},
    {"id": "jo", "name": "Jo", "words": "You know my dog is Biscuit. I am still just \"Biscuit's dad\".", "hand": "gochi", "pen": "ink", "color": 6, "art": [("dog", 326, 118, 120, 6, 4)]},
    {"id": "walt", "name": "Walt", "words": "You sang at every red light. We all hoped for more red lights.", "hand": "caveat", "pen": "ink", "color": 2, "art": [("note", 366, 128, 62, 2), ("note", 310, 146, 44, 5)]},
    {"id": "lena", "name": "Lena", "words": "Tea from your flask at four in the morning. You saw my face and you didn't ask.", "hand": "kalam", "pen": "ink", "color": 0, "art": [("cup", 340, 178, 92, 0, 4)]},
    {"id": "femi", "name": "Femi", "words": "22 years of nights. Now go and see what mornings look like!", "hand": "covered", "pen": "felt", "color": 5, "art": [("star", 330, -150, 60, 0), ("star", 290, -80, 34, 0)], "down": 218},
    {"id": "depot", "name": "Mags, Ola & the depot", "words": "Nobody folds a timetable into a hat like you.", "hand": "patrick", "pen": "ink", "color": 3, "art": [("heart", 392, 78, 42, 2)]},
    {"id": "sam", "name": "Sam", "words": "Sweet dreams, Nina", "hand": "reenie", "pen": "gold", "color": 0, "scale": 1.25, "art": [("moon", 338, 20, 92, 0), ("star", 300, 84, 26, 0)]},
]

sheets = []
for signer in SIGNERS:
    down = signer.get("down", 0)
    strokes, end = write(signer["words"], signer["hand"], signer["pen"], signer["color"], 18, 12 + down, signer.get("scale", 1))
    sign, bottom = write(signer["name"], signer["hand"], signer["pen"], signer["color"], 30, end + 10, signer.get("scale", 1) * 1.12, 300)
    art = [s for a in signer["art"] for s in doodle(a[0], a[1], a[2] + down, *a[3:])]
    if signer["id"] != "sam":
        strokes += [stroke([(p[0], p[1], 0.4) for p in curve([(28, bottom + 2), (90, bottom - 3), (160, bottom + 3)], 8)], signer["pen"], signer["color"])]
    strokes += sign + art
    low = max(max(s["points"][1::3]) for s in strokes)
    sheets.append({"id": signer["id"], "name": signer["name"], "words": signer["words"], "height": round(max(150, low + 18)), "strokes": strokes})

PLACES = {
    "tomas": (0, 70, 50, 830, -0.012), "priya": (0, 120, 556, 700, 0.01), "aino": (1, 70, 70, 860, 0.012), "jo": (1, 80, 570, 800, -0.014), "depot": (1, 150, 1000, 690, 0.012),
    "walt": (2, 70, 80, 860, -0.01), "lena": (2, 76, 620, 850, 0.012), "femi": (3, 70, 70, 850, 0.012), "sam": (3, 110, 870, 800, -0.02),
}
CHORUS = [("Nina, Nina, take a bow", []), ("Someone else has the night bus now", [])]
SONG = [
    ("I ran, you held the bus for me", ["tomas"]), ("I only went for milk, you see", ["tomas"]), ("My lost glove wintered in your box", ["priya"]), ("Among the scarves and odd old socks", ["priya"]), *CHORUS,
    ("You stopped the whole bus in the road", ["aino"]), ("While seven little ducklings strode", ["aino"]), ("My dog is Biscuit, that you know", ["jo"]), ("I'm “Biscuit's dad” still, even so", ["jo"]), *CHORUS,
    ("You sang whenever lights were red", ["walt"]), ("“More red lights, please,” is what we said", ["walt"]), ("Hot tea at four, straight from your flask", ["lena"]), ("You saw my face and didn't ask", ["lena"]), *CHORUS,
]

heard = json.loads(Path(sys.argv[2]).read_text())["result"]["words"]
plain = lambda w: re.sub(r"[^a-z']", "", w.lower().replace("’", "'"))
seconds = lambda v: v if isinstance(v, (int, float)) else sum(float(x) * 60**i for i, x in enumerate(reversed(v.split(":"))))
said = [(k, word) for k, (line, _) in enumerate(SONG) for word in line.split()]
match = difflib.SequenceMatcher(None, [plain(w) for _, w in said], [plain(w["text"]) for w in heard], autojunk=False)
times = {a + i: heard[b + i] for a, b, n in match.get_matching_blocks() for i in range(n)}
print(f"{len(times)} of {len(said)} words of the song were found")
lines = [{"words": [], "from": who} for _, who in SONG]
for i, (k, word) in enumerate(said):
    lines[k]["words"].append({"text": word, "start": round(seconds(times[i]["start"]), 2), "end": round(seconds(times[i]["end"]), 2)})
for line in lines:
    line["start"], line["end"] = line["words"][0]["start"], line["words"][-1]["end"]

photos = {"priya": "/example/gloves.jpg", "femi": "/example/depot.jpg"}
for sheet in sheets:
    sheet["photo"] = photos.get(sheet["id"], "")
card = {
    "cover": {"title": "Last stop, Nina!", "name": "Nina", "paper": "#0B4B57", "inside": "#FFF8EA", "foil": "gold", "type": 0, "art": "/example/cover.jpg"},
    "signatures": sheets,
    "spots": [{"id": k, "page": p, "x": x, "y": y, "width": w, "turn": t} for k, (p, x, y, w, t) in PLACES.items()],
    "song": {"lines": lines, "seconds": 84},
}
out = Path("public/example/card.json")
out.write_text(json.dumps(card, separators=(",", ":"), ensure_ascii=False))
print(len(sheets), "signatures,", sum(len(s["strokes"]) for s in sheets), "strokes,", out.stat().st_size // 1024, "KB")
