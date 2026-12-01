"""Author the Hairline contract-kind sprites (#1523 W1a): one line-art icon per MoonContractType.

The card's Header/Icon shows `contract-<kind>`, `<kind>` the MoonContractType name in lower case (`salvage` for
None); Contracted names it (ContractHudCardSource.IconNameOf) and the Hairline catalog resolves it. Seven kinds keep
the stock ContractHudLineArt shapes they had (Beacon, Case, Bolt, Target, Warning, Document, Shield), drawn on the
same 40-unit square; the eight kinds that shared one fall-back or a stock shape get their own: a crescent (shadow
raid), a trolley (payload), a bin (waste disposal), a floppy disk (data retrieval), corner reticle (extermination),
an arrow out of a bracket (extraction), a cross (exorcism) and a lit bomb (defusal).

Ink is neutral white; the prefab tints it. 64 x 64 texels (1.6 per unit) with 4x4 supersampling, a 2.5 unit stroke:
1.75 px in the docked 28 px slot, 3.6 px at the 58 px intro pose.

Writes ../sprites/Hairline/contract-<kind>.png and merges their rows (no 9-slice) into ../sprites/Hairline/borders.tsv.
With --sheet <png> it also writes a preview sheet (not shipped): each icon at 28 and 58 px on the card plate.

Run: py -3.12 runtime-assets/source/ui-themes/group3/author-group3-art.py   (needs numpy, Pillow)
"""
import argparse
import importlib.util
import math
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
SPRITES = HERE.parent / "sprites" / "Hairline"
_spec = importlib.util.spec_from_file_location("group2_art", HERE.parent / "group2" / "author-group2-art.py")
group2 = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(group2)   # reuses group 2's coverage Canvas and borders merge

SIDE_T = 64                  # texels
PPU = SIDE_T / 40.0          # the stock 40-unit icon square
W = 2.5                      # stroke, units


class Icon(group2.Canvas):
    def __init__(self):
        super().__init__(SIDE_T, SIDE_T, PPU)

    def poly(self, *points, closed=False):
        pts = list(points) + ([points[0]] if closed else [])
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            self.segment(x0, y0, x1, y1, W)

    def arc(self, cx, cy, r, start, end, keep=None):
        # Degrees from +x toward +y (down), as ContractHudLineArt.Arc; `keep` drops points (a crescent's clip).
        steps = max(8, int(abs(end - start) / 6))
        pts = []
        for i in range(steps + 1):
            a = math.radians(start + (end - start) * i / steps)
            p = (cx + math.cos(a) * r, cy + math.sin(a) * r)
            if keep is None or keep(p):
                pts.append(p)
            elif len(pts) > 1:
                self.poly(*pts)
                pts = []
            else:
                pts = []
        if len(pts) > 1:
            self.poly(*pts)


def salvage():                # stock Case
    c = Icon()
    c.poly((5, 13), (35, 13), (35, 34), (5, 34), closed=True)
    c.poly((13, 13), (13, 7), (27, 7), (27, 13))
    return c


def whistleblower():          # stock Document
    c = Icon()
    c.poly((9, 4), (30, 4), (30, 36), (9, 36), closed=True)
    for y in (13, 20, 27):
        c.poly((14, y), (25, y))
    return c


def blackoutaudit():          # stock Bolt
    c = Icon()
    c.poly((23, 3), (10, 23), (21, 23), (16, 37), (31, 16), (21, 16), (23, 3))
    return c


def shadowraid():             # a crescent: circle A less circle B
    c = Icon()
    a, ra, b, rb = (19, 21), 15.0, (27, 15), 12.0
    c.arc(*a, ra, 0, 360, keep=lambda p: math.dist(p, b) >= rb)
    c.arc(*b, rb, 0, 360, keep=lambda p: math.dist(p, a) <= ra)
    return c


def containmentbreach():      # stock Shield
    c = Icon()
    c.poly((20, 3), (34, 9), (31, 26), (20, 37), (9, 26), (6, 9), closed=True)
    return c


def survey():                 # stock Beacon
    c = Icon()
    c.poly((20, 13), (20, 35))
    c.poly((12, 35), (28, 35))
    c.arc(20, 10, 3, 0, 360)
    for r in (9, 15):
        c.arc(20, 10, r, 120, 240)
        c.arc(20, 10, r, -60, 60)
    return c


def defuse():                 # stock Warning
    c = Icon()
    c.poly((20, 4), (37, 35), (3, 35), closed=True)
    c.poly((20, 14), (20, 25))
    c.poly((20, 29), (20, 31))
    return c


def payload():                # a trolley
    c = Icon()
    c.poly((3, 8), (8, 8), (13, 28), (34, 28))
    c.poly((10, 13), (36, 13), (33, 23), (12, 23))
    c.arc(16, 33, 2.5, 0, 360)
    c.arc(30, 33, 2.5, 0, 360)
    return c


def wastedisposal():          # a bin
    c = Icon()
    c.poly((7, 10), (33, 10))
    c.poly((16, 10), (16, 5), (24, 5), (24, 10))
    c.poly((10, 10), (12, 36), (28, 36), (30, 10))
    for x0, x1 in ((15.5, 16), (20, 20), (24.5, 24)):
        c.poly((x0, 15), (x1, 31))
    return c


def pestcontrol():            # stock Target
    c = Icon()
    c.arc(20, 20, 12, 0, 360)
    c.poly((20, 2), (20, 12))
    c.poly((20, 28), (20, 38))
    c.poly((2, 20), (12, 20))
    c.poly((28, 20), (38, 20))
    return c


def lgudataretrieval():       # a floppy disk
    c = Icon()
    c.poly((5, 5), (30, 5), (35, 10), (35, 35), (5, 35), closed=True)
    c.poly((12, 5), (12, 14), (27, 14), (27, 5))
    c.poly((10, 35), (10, 22), (30, 22), (30, 35))
    return c


def lguextermination():       # corner reticle with a cross
    c = Icon()
    for x, y, sx, sy in ((4, 4, 1, 1), (36, 4, -1, 1), (4, 36, 1, -1), (36, 36, -1, -1)):
        c.poly((x + sx * 9, y), (x, y), (x, y + sy * 9))
    c.poly((14, 14), (26, 26))
    c.poly((26, 14), (14, 26))
    return c


def lguextraction():          # an arrow up out of a bracket
    c = Icon()
    c.poly((5, 22), (5, 35), (35, 35), (35, 22))
    c.poly((20, 29), (20, 4))
    c.poly((12, 12), (20, 4), (28, 12))
    return c


def lguexorcism():            # a cross
    c = Icon()
    c.poly((20, 3), (20, 37))
    c.poly((10, 13), (30, 13))
    return c


def lgudefusal():             # a bomb: the body, its cap on top and a lit fuse curling right
    c = Icon()
    c.arc(18, 26, 11, 0, 360)
    c.poly((14, 15), (14, 11), (22, 11), (22, 15))
    c.arc(25, 11, 7, 180, 270)
    for a in (-60, -15, 30):
        r = math.radians(a)
        c.poly((25 + math.cos(r) * 3, 4 + math.sin(r) * 3), (25 + math.cos(r) * 6.5, 4 + math.sin(r) * 6.5))
    return c


# MoonContractType order (Contracted), `salvage` for None.
KINDS = {
    "salvage": salvage, "whistleblower": whistleblower, "blackoutaudit": blackoutaudit, "shadowraid": shadowraid,
    "containmentbreach": containmentbreach, "survey": survey, "defuse": defuse, "payload": payload,
    "wastedisposal": wastedisposal, "pestcontrol": pestcontrol, "lgudataretrieval": lgudataretrieval,
    "lguextermination": lguextermination, "lguextraction": lguextraction, "lguexorcism": lguexorcism,
    "lgudefusal": lgudefusal,
}


def sheet(images, path):
    """Each icon at the docked 28 px and the intro 58 px, white on the card plate over a mid-grey."""
    cell = 90
    out = Image.new("RGBA", (cell * len(images), cell * 2), (60, 64, 70, 255))
    plate = Image.new("RGBA", (cell - 6, cell - 6), (0, 0, 0, 217))
    for i, img in enumerate(images):
        for row, size in enumerate((28, 58)):
            out.alpha_composite(plate, (i * cell + 3, row * cell + 3))
            icon = img.resize((size, size), Image.BILINEAR)
            out.alpha_composite(icon, (i * cell + (cell - size) // 2, row * cell + (cell - size) // 2))
    out.save(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--sheet", type=Path, help="also write a preview sheet (not shipped) here")
    args = parser.parse_args()
    group2.SPRITES = SPRITES
    images = []
    names = []
    for kind, make in KINDS.items():
        name = "contract-" + kind
        img = make().image()
        img.save(SPRITES / f"{name}.png", optimize=True)
        images.append(img)
        names.append(name)
        print(f"{name:26s} {img.width}x{img.height} px")
    group2.write_borders(names)
    if args.sheet:
        sheet(images, args.sheet)
        print(f"sheet {args.sheet}")


if __name__ == "__main__":
    main()
