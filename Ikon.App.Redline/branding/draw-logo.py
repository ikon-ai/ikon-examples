"""Draws the icon: two pages side by side, a word that went on the left, the word that came on the right, and the ribbon between them.

Run it in the app's folder, and then `ikon icon`: python3 branding/draw-logo.py. It needs Pillow.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
# Drawn larger and made smaller, so that the edges are smooth
TIMES = 4

TABLE, SHEET, LINE, GONE, COME = "#F4F5F8", "#FFFFFF", "#D5D9E2", "#E5372B", "#2A4BD7"
GONE_WASH, COME_WASH = (253, 229, 226), (226, 232, 255)

image = Image.new("RGB", (SIZE * TIMES, SIZE * TIMES), TABLE)
draw = ImageDraw.Draw(image)


def box(*sides):
    return [side * TIMES for side in sides]


# The ribbon runs from the old words to the new ones, and turns from the one colour to the other on the way
for x in range(300 * TIMES, 724 * TIMES):
    share = (x - 300 * TIMES) / (424 * TIMES)
    colour = tuple(round(a + (b - a) * share) for a, b in zip(GONE_WASH, COME_WASH))
    draw.line([(x, 440 * TIMES), (x, 584 * TIMES)], fill=colour)

# The two pages
for left in (120, 584):
    draw.rounded_rectangle(box(left, 176, left + 320, 848), radius=52 * TIMES, fill=SHEET)

    for y, width in ((292, 200), (372, 150), (652, 190), (732, 120)):
        draw.rounded_rectangle(box(left + 60, y - 18, left + 60 + width, y + 18), radius=18 * TIMES, fill=LINE)

# The band of the changed clause on each page, and the word that went and the word that came
draw.rectangle(box(120, 440, 440, 584), fill=GONE_WASH)
draw.rectangle(box(584, 440, 904, 584), fill=COME_WASH)
draw.rounded_rectangle(box(180, 484, 380, 540), radius=28 * TIMES, fill=GONE)
draw.rounded_rectangle(box(644, 484, 800, 540), radius=28 * TIMES, fill=COME)

image.resize((SIZE, SIZE), Image.LANCZOS).save(pathlib.Path(__file__).with_name("logo.png"))
