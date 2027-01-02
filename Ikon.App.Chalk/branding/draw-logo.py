"""Draws branding/logo.png: a piece of chalk that has just drawn a ring on a paving stone."""
import math
import random
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

SIZE = 1024
random.seed(4)

stone = Image.new("RGB", (SIZE, SIZE), "#5463A0")
sun = Image.new("L", (SIZE, SIZE), 0)
ImageDraw.Draw(sun).ellipse((-500, -560, 760, 640), fill=110)
stone.paste(Image.new("RGB", (SIZE, SIZE), "#7C8CC8"), mask=sun.filter(ImageFilter.GaussianBlur(190)))

line = Image.new("L", (SIZE, SIZE), 0)
pen = ImageDraw.Draw(line)
for i in range(1500):
    share = i / 1499
    turn = -0.62 + share * 6.75
    far = 268 + 9 * math.sin(turn * 2.1) + share * 14
    x, y, r = 480 + math.cos(turn) * far, 545 + math.sin(turn) * far, 39
    pen.ellipse((x - r, y - r, x + r, y + r), fill=255)
holes = Image.effect_noise((SIZE // 5, SIZE // 5), 90).resize((SIZE, SIZE), Image.Resampling.BICUBIC).point(lambda v: 255 if v > 96 else 150)
stone.paste(Image.new("RGB", (SIZE, SIZE), "#FFE07A"), mask=ImageChops.multiply(line, holes))

# Drawn lying flat in the middle, then turned and moved to where the ring ends
stick = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
shape = Image.new("L", (SIZE, SIZE), 0)
ImageDraw.Draw(shape).rounded_rectangle((302, 446, 722, 578), 44, fill=255)
colours = Image.new("RGBA", (SIZE, SIZE), "#FFFDF6")
pen = ImageDraw.Draw(colours)
pen.rectangle((482, 0, SIZE, SIZE), fill="#FF9B85")
shade = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
ImageDraw.Draw(shade).rectangle((0, 532, SIZE, SIZE), fill=(35, 40, 63, 38))
colours.alpha_composite(shade)
stick.paste(colours, mask=shape)
stick = stick.rotate(47, resample=Image.Resampling.BICUBIC).transform((SIZE, SIZE), Image.Transform.AFFINE, (1, 0, -266, 0, 1, 210))
shadow = Image.new("RGBA", (SIZE, SIZE), (18, 22, 44, 0))
shadow.putalpha(stick.getchannel("A").transform((SIZE, SIZE), Image.Transform.AFFINE, (1, 0, -18, 0, 1, -30)).point(lambda v: v * 90 // 255).filter(ImageFilter.GaussianBlur(14)))
picture = stone.convert("RGBA")
picture.alpha_composite(shadow)
picture.alpha_composite(stick)
picture.convert("RGB").save(Path(__file__).with_name("logo.png"))
