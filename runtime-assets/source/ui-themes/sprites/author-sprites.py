"""Author the Y4NGZUI theme 9-slice sprites (#1523 V2b) pixel by pixel.

Writes <theme>/<name>.png and <theme>/borders.tsv beside this script. Pixels per unit is 100, so
one sprite pixel is one canvas unit at Image.pixelsPerUnitMultiplier 1: 2.133 screen px at 1080p
on the vanilla HUD canvas (reference 900 x 450, reference PPU 100). The sheets draw 1 px hairlines
and 2 px rules at 1672 px wide, about 1.15 and 2.3 px at 1080p, so the renderer uses multiplier 2
for sheet weight. Geometry is read off the approved v6 rest sheets; docs/assets/31-ui-themes-bundle.md
tables every sprite.

Colour: strokes and fills the renderer tints are neutral white (255, 255, 255).

Run: py -3.12 runtime-assets/source/ui-themes/sprites/author-sprites.py
"""
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
WHITE = (255, 255, 255, 255)
CORNER = (255, 255, 255, 96)  # Hairline "rounded small": a soft corner pixel.


class Sprite:
    def __init__(self, w, h):
        self.img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        self.w, self.h = w, h

    def px(self, x, y, c):
        """Set one pixel; y counts from the TOP (image space)."""
        self.img.putpixel((x, y), c)

    def rect(self, x0, y0, x1, y1, c):
        """Fill the inclusive rectangle x0..x1, y0..y1 (top-down)."""
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.px(x, y, c)

    def outline(self, x0, y0, x1, y1, t, c):
        self.rect(x0, y0, x1, y0 + t - 1, c)
        self.rect(x0, y1 - t + 1, x1, y1, c)
        self.rect(x0, y0, x0 + t - 1, y1, c)
        self.rect(x1 - t + 1, y0, x1, y1, c)

    def brackets(self, x0, y0, x1, y1, arm):
        """Four 1 px L-shaped corners, each arm `arm` px long including the joint."""
        for cx, dx in ((x0, 1), (x1, -1)):
            for cy, dy in ((y0, 1), (y1, -1)):
                for i in range(arm):
                    self.px(cx + dx * i, cy, WHITE)
                    self.px(cx, cy + dy * i, WHITE)


def hairline():
    out = {}
    s = Sprite(24, 24)                       # card / plate: bracket corners, no fill
    s.brackets(0, 0, 23, 23, 8)
    out["frame-panel"] = (s, (9, 9, 9, 9))
    s = Sprite(12, 6)                        # label strip: 1 px rule under the label
    s.rect(0, 5, 11, 5, WHITE)
    out["frame-strip"] = (s, (3, 3, 3, 3))
    s = Sprite(16, 16)                       # hotbar slot: short brackets
    s.brackets(0, 0, 15, 15, 6)
    out["frame-slot"] = (s, (7, 7, 7, 7))
    s = Sprite(16, 20)                       # selected slot: brackets + 2 px bar 2 px below
    s.brackets(0, 0, 15, 15, 6)
    s.rect(0, 18, 15, 19, WHITE)
    out["frame-slot-selected"] = (s, (7, 10, 7, 7))
    s = Sprite(8, 8)                         # one top-left corner; flip/rotate for the others
    s.rect(0, 0, 7, 0, WHITE)
    s.rect(0, 0, 0, 7, WHITE)
    out["bracket-corner"] = (s, (2, 2, 2, 2))
    s = Sprite(12, 8)                        # meter track: 1 px outline, soft corners
    s.outline(0, 0, 11, 7, 1, WHITE)
    for x, y in ((0, 0), (11, 0), (0, 7), (11, 7)):
        s.px(x, y, CORNER)
    out["meter-track"] = (s, (3, 3, 3, 3))
    s = Sprite(8, 8)                         # meter fill: solid, soft corners (inset 2 in the track)
    s.rect(0, 0, 7, 7, WHITE)
    for x, y in ((0, 0), (7, 0), (0, 7), (7, 7)):
        s.px(x, y, CORNER)
    out["meter-fill"] = (s, (2, 2, 2, 2))
    return out


def write(theme, sprites):
    folder = HERE / theme
    folder.mkdir(exist_ok=True)
    rows = ["# name\tleft\tbottom\tright\ttop (Unity spriteBorder x, y, z, w; pixels)"]
    for name, (sprite, border) in sprites.items():
        sprite.img.save(folder / f"{name}.png", optimize=True)
        rows.append(name + "\t" + "\t".join(str(b) for b in border))
    (folder / "borders.tsv").write_text("\n".join(rows) + "\n", encoding="utf-8", newline="\n")
    print(theme, len(sprites), "sprites")


write("Hairline", hairline())
