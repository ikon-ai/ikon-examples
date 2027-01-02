"""Draws the icon: a table seen from the end, with three people behind it.

Run it in the app's folder, and then `ikon icon`: python3 branding/draw-logo.py. It needs Pillow.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
# Drawn larger and made smaller, so that the edges are smooth
TIMES = 4

WALL, TABLE, EDGE, GAP = "#CFDFEA", "#F4F8FB", "#FFFFFF", "#F5BD4F"
PEOPLE = [(250, 372, 104, "#2B59F0"), (774, 372, 104, "#0E8A64"), (512, 318, 128, "#E2571A")]
TABLE_TOP = 640

image = Image.new("RGB", (SIZE * TIMES, SIZE * TIMES), WALL)
draw = ImageDraw.Draw(image)


def box(*sides):
    return [side * TIMES for side in sides]


for x, y, r, color in PEOPLE:
    shoulders = r * 1.75
    draw.rounded_rectangle(box(x - shoulders, y + r * 1.22, x + shoulders, SIZE), radius=int(shoulders * 0.86) * TIMES, fill=color)
    # A line of wall around the head and the front person keeps the three apart at the smallest size
    draw.ellipse(box(x - r - 14, y - r - 14, x + r + 14, y + r + 14), fill=WALL)
    draw.ellipse(box(x - r, y - r, x + r, y + r), fill=color)

draw.rounded_rectangle(box(-60, TABLE_TOP - 26, SIZE + 60, SIZE + 200), radius=90 * TIMES, fill=EDGE)
draw.rectangle(box(0, TABLE_TOP + 10, SIZE, SIZE), fill=TABLE)

# The sheet that they are all looking at, with one place still open
draw.rounded_rectangle(box(300, 716, 724, 1100), radius=40 * TIMES, fill=EDGE, outline="#C3D3DE", width=8 * TIMES)
draw.rounded_rectangle(box(360, 784, 620, 820), radius=18 * TIMES, fill="#13212E")
draw.rounded_rectangle(box(360, 862, 664, 898), radius=18 * TIMES, fill="#13212E")
draw.rounded_rectangle(box(360, 932, 520, 984), radius=26 * TIMES, fill=GAP)

image.resize((SIZE, SIZE), Image.LANCZOS).save(pathlib.Path(__file__).with_name("logo.png"))
