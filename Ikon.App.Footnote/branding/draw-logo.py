"""Draws the icon: a page with four lines of text, one of them under the marker, and the number of a footnote.

Run it in the app's folder, and then `ikon icon`: python3 branding/draw-logo.py. It needs Pillow.
"""

import pathlib

from PIL import Image, ImageDraw

SIZE = 1024
# Drawn larger and made smaller, so that the edges are smooth
TIMES = 4

ROOM, PAPER, INK, MARKER, LINE = "#EEF1EF", "#FFFFFF", "#17211E", "#D9F24B", "#C9D2CE"

image = Image.new("RGB", (SIZE * TIMES, SIZE * TIMES), ROOM)
draw = ImageDraw.Draw(image)


def box(*sides):
    return [side * TIMES for side in sides]


# The page, with a soft edge under it
draw.rounded_rectangle(box(232, 196, 800, 868), radius=64 * TIMES, fill="#DDE3E0")
draw.rounded_rectangle(box(224, 180, 792, 852), radius=64 * TIMES, fill=PAPER)

# Lines of text. The second is the quoted one: the marker lies over it
for y, right in ((330, 640), (566, 690), (684, 560)):
    draw.rounded_rectangle(box(312, y - 20, right, y + 20), radius=20 * TIMES, fill=LINE)

draw.rounded_rectangle(box(288, 392, 716, 504), radius=22 * TIMES, fill=MARKER)
draw.rounded_rectangle(box(312, 428, 692, 468), radius=20 * TIMES, fill=INK)

# The number of the footnote, on the page's corner
draw.rounded_rectangle(box(676, 112, 876, 312), radius=56 * TIMES, fill=ROOM)
draw.rounded_rectangle(box(696, 132, 856, 292), radius=44 * TIMES, fill=INK)
draw.polygon(box(752, 196, 790, 172, 800, 172, 800, 256, 772, 256, 772, 206, 752, 218), fill=PAPER)

image.resize((SIZE, SIZE), Image.LANCZOS).save(pathlib.Path(__file__).with_name("logo.png"))
