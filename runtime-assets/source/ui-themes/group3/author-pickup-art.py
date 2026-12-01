"""Author the Hairline pick-up row sprites: the barcode patterns and the block-reveal stages.

The approved mocks (`pickup.py`, `hairline_style.py`) are the judge; this script draws their geometry 1:1 in 1080p px
(one texel per px, so every bar and cell lands on whole pixels at 1920x1080).

  pickup-barcode-0..7   72 x 12   the mock's eight patterns: bars 1-3 px from random.Random(0x2066 + i * 7919), start
                                  and end guards shared by all eight.
  pickup-mask-16/8/4    390 x 48  a row's reveal mask per stage: the cells the mock's block reveal keeps (16 px cells
                                  show none, 8 px show 45 %, 4 px show 85 %), inside the row's three reveal rects.
  pickup-blocks-16/8/4  390 x 48  the same stage's solid cells (75 %, 55 %, 20 % of the hidden ones) with their per-cell
                                  alpha (0.35-0.6) baked in.

The reveal rects are row px from the row's top-left: the header 210 x 18 (wide enough for "[ACQUIRED]  TWO-HANDED"),
the name 300 x 24 at y 22, and the barcode and number column 72 x 44 at (318, 2). The mock seeds its cells per row;
a baked sprite is one pattern, so every stage uses one seed and the stages differ by their cell size, as in the mock.

Ink is neutral white; the prefab and the attachment set colour and alpha.
Writes ../sprites/Hairline/pickup-*.png and merges their rows (no 9-slice) into ../sprites/Hairline/borders.tsv.
With --sheet <png> it also writes a preview sheet (not shipped): every sprite at 4x on dark grey.

Run: py -3.12 runtime-assets/source/ui-themes/group3/author-pickup-art.py   (needs numpy, Pillow)
"""
import argparse
import importlib.util
import random
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
SPRITES = HERE.parent / "sprites" / "Hairline"
_spec = importlib.util.spec_from_file_location("group2_art", HERE.parent / "group2" / "author-group2-art.py")
group2 = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(group2)   # reuses group 2's borders merge

BARCODE_W, BARCODE_H, BARCODE_PATTERNS = 72, 12, 8
ROW_W, ROW_H = 390, 48
REVEAL_RECTS = ((0, 0, 210, 18), (0, 22, 300, 46), (318, 2, 390, 46))   # x0, y0, x1, y1 from the row's top-left
STAGES = ((16, 0.0, 0.75), (8, 0.45, 0.55), (4, 0.85, 0.2))             # cell px, shown share, solid share of the rest
SEED = 7


def barcode_bars(index):
    """Pattern `index`: (offset, width) bars, the mock's generator."""
    rng = random.Random(0x2066 + index * 7919)
    bars, x = [(0, 1), (2, 1)], 4
    while True:
        w, gap = rng.choice((1, 1, 2, 2, 3)), rng.choice((1, 1, 2, 3))
        if x + w + gap > BARCODE_W - 5:
            break
        bars.append((x, w))
        x += w + gap
    return bars + [(BARCODE_W - 3, 1), (BARCODE_W - 1, 1)]


def barcode_alpha(index):
    alpha = np.zeros((BARCODE_H, BARCODE_W), np.uint8)
    for off, w in barcode_bars(index):
        alpha[:, off:off + w] = 255
    return alpha


def stage_alpha(cell, show, solid_share):
    """The mock's block reveal for one stage in row px: the keep mask and the solid cells' alpha."""
    keep = np.zeros((ROW_H, ROW_W), np.uint8)
    solid = np.zeros((ROW_H, ROW_W), np.uint8)
    for x0, y0, x1, y1 in REVEAL_RECTS:
        for by in range(y0, y1, cell):
            for bx in range(x0, x1, cell):
                r = ((bx * 73856093) ^ (by * 19349663) ^ (SEED * 83492791) ^ (cell * 2654435761)) % 1000 / 1000.0
                ys, xs = slice(by, min(by + cell, y1)), slice(bx, min(bx + cell, x1))
                if r < show:
                    keep[ys, xs] = 255
                elif r < show + solid_share * (1 - show):
                    solid[ys, xs] = int(255 * (0.35 + 0.25 * ((r * 7) % 1)))
    return keep, solid


def white(alpha):
    rgba = np.full(alpha.shape + (4,), 255, np.uint8)
    rgba[..., 3] = alpha
    return Image.fromarray(rgba, "RGBA")


def sprites():
    out = {f"pickup-barcode-{i}": white(barcode_alpha(i)) for i in range(BARCODE_PATTERNS)}
    for cell, show, solid_share in STAGES:
        keep, solid = stage_alpha(cell, show, solid_share)
        out[f"pickup-mask-{cell}"] = white(keep)
        out[f"pickup-blocks-{cell}"] = white(solid)
    return out


def sheet(images, path, scale=4, gap=8):
    """Every sprite at `scale`x (nearest), white on dark grey, one per line."""
    tiles = [img.resize((img.width * scale, img.height * scale), Image.NEAREST) for img in images.values()]
    out = Image.new("RGBA", (max(t.width for t in tiles) + 2 * gap, sum(t.height + gap for t in tiles) + gap), (40, 42, 46, 255))
    y = gap
    for tile in tiles:
        out.alpha_composite(tile, (gap, y))
        y += tile.height + gap
    out.convert("RGB").save(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sheet", type=Path, help="also write a preview sheet (not shipped) here")
    args = parser.parse_args()
    group2.SPRITES = SPRITES
    images = sprites()
    for name, img in images.items():
        img.save(SPRITES / f"{name}.png", optimize=True)
        print(f"{name:18s} {img.width}x{img.height} px")
    group2.write_borders(list(images))
    if args.sheet:
        sheet(images, args.sheet)
        print(f"sheet {args.sheet}")


if __name__ == "__main__":
    main()
