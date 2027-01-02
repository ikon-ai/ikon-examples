"""Draws the icon: a white sheet with three bars, the longest on top in the accent. A ranking.

Run it in the app's folder, and then `ikon icon`: python3 branding/draw-logo.py. It needs Pillow.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
# Drawn larger and made smaller, so that the edges are smooth
TIMES = 4

STONE, SHEET, INK, ACCENT, RULE = "#F3F2EE", "#FFFFFF", "#14161A", "#F0532B", "#E2E1DB"

image = Image.new("RGB", (SIZE * TIMES, SIZE * TIMES), STONE)
draw = ImageDraw.Draw(image)


def box(*sides):
    return [side * TIMES for side in sides]


# The sheet, with a thin rule around it
draw.rounded_rectangle(box(148, 148, 876, 876), radius=120 * TIMES, fill=RULE)
draw.rounded_rectangle(box(156, 156, 868, 868), radius=112 * TIMES, fill=SHEET)

# Three bars: first, second, third
for y, right, colour in ((300, 760, ACCENT), (456, 620, INK), (612, 470, INK)):
    draw.rounded_rectangle(box(264, y, right, y + 112), radius=22 * TIMES, fill=colour)

image.resize((SIZE, SIZE), Image.LANCZOS).save(pathlib.Path(__file__).with_name("logo.png"))
