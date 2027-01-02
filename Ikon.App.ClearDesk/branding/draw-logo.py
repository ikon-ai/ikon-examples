"""Draws the icon: five lanes on a pale desk, from the warm one that is yours to answer down to the pale one that needs nothing.

Run it in the app's folder, and then `ikon icon`: python3 branding/draw-logo.py. It needs Pillow.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
# Drawn larger and made smaller, so that the edges are smooth
TIMES = 4

DESK, INK = "#EDF0F5", "#161A26"
LANES = ["#FF7A45", "#FFB55C", "#7C9BD1", "#9AA6B8", "#C7CDD8"]
HEIGHTS = [560, 440, 330, 230, 140]

image = Image.new("RGB", (SIZE * TIMES, SIZE * TIMES), DESK)
draw = ImageDraw.Draw(image)


def box(*sides):
    return [side * TIMES for side in sides]


# The lanes stand on one line, each lower than the one before it
left, width, gap, floor = 202, 96, 35, 792
for index, (colour, height) in enumerate(zip(LANES, HEIGHTS)):
    x = left + index * (width + gap)
    draw.rounded_rectangle(box(x, floor - height, x + width, floor), radius=40 * TIMES, fill=colour)

# The desk's edge
draw.rounded_rectangle(box(170, 824, 854, 848), radius=12 * TIMES, fill=INK)

image.resize((SIZE, SIZE), Image.LANCZOS).save(pathlib.Path(__file__).with_name("logo.png"))
