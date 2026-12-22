"""Regenerate src/EternitiesMap.App/Assets/starfield.png (deterministic, seed 11).

Usage: python tools/gen-starfield.py <output.png>
Requires Python 3 and Pillow (pip install pillow).
"""
import random
import sys

if len(sys.argv) != 2:
    raise SystemExit("Usage: python tools/gen-starfield.py <output.png> (requires Pillow: pip install pillow)")

try:
    from PIL import Image, ImageDraw, ImageFilter
except ImportError as ex:
    raise SystemExit("gen-starfield.py requires Pillow; install it with: pip install pillow") from ex

random.seed(11)
S = 768
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tints = [(255,255,255),(220,230,255),(255,240,215),(200,215,255),(235,220,255)]
d = ImageDraw.Draw(img)
for _ in range(110):  # faint dust
    x, y = random.randrange(S), random.randrange(S)
    c = random.choice(tints)
    d.point((x, y), fill=c + (random.randint(35, 90),))
for _ in range(28):  # small stars
    x, y = random.randrange(S), random.randrange(S)
    c = random.choice(tints)
    d.point((x, y), fill=c + (random.randint(110, 170),))
# a few soft brighter stars with halo
halo = Image.new("RGBA", (S, S), (0, 0, 0, 0))
hd = ImageDraw.Draw(halo)
cores = []
for _ in range(7):
    x, y = random.randrange(8, S-8), random.randrange(8, S-8)
    c = random.choice(tints)
    hd.ellipse((x-3, y-3, x+3, y+3), fill=c + (55,))
    cores.append((x, y, c))
halo = halo.filter(ImageFilter.GaussianBlur(2.2))
img = Image.alpha_composite(img, halo)
d = ImageDraw.Draw(img)
for x, y, c in cores:
    d.point((x, y), fill=c + (200,))
    for dx, dy in ((1,0),(-1,0),(0,1),(0,-1)):
        d.point((x+dx, y+dy), fill=c + (90,))
img.save(sys.argv[1], optimize=True)
