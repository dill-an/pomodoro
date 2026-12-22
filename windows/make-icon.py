"""Draws PomoCat.ico from the first idle frame, like scripts/make-icon.swift does for the Mac. Needs Pillow."""
import json
from pathlib import Path
from PIL import Image, ImageDraw

here = Path(__file__).parent
sprites = here.parent / "cat_sprites"
info = json.loads((sprites / "cat_sheet.json").read_text())
w, h = info["cell"]
row = info["animations"]["idle"]["row"]
cat = Image.open(sprites / info["image"]).convert("RGBA").crop((0, row * h, w, (row + 1) * h))
cat = cat.crop(cat.getbbox())


def icon(size):
    big = Image.new("RGBA", (size * 4, size * 4))
    ImageDraw.Draw(big).rounded_rectangle((0, 0, size * 4 - 1, size * 4 - 1), size * 0.72, fill=(168, 212, 222, 255))
    tile = big.resize((size, size), Image.LANCZOS)
    exact = size * 0.84 / cat.height
    unit = exact if size < 48 else int(exact)  # whole pixels where they fit
    art = cat.resize((round(cat.width * unit), round(cat.height * unit)), Image.LANCZOS if size < 48 else Image.NEAREST)
    tile.alpha_composite(art, ((size - art.width) // 2, (size - art.height) // 2))
    return tile


sizes = [16, 20, 24, 32, 48, 64, 128, 256]
images = [icon(s) for s in sizes]
images[-1].save(here / "PomoCat.ico", sizes=[(s, s) for s in sizes], append_images=images[:-1])
