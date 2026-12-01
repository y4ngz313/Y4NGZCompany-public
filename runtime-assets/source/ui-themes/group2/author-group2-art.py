"""Author the Hairline group-2 HUD art (#1523 S9): scan, notification, control-tip and contract-card sprites.

Shapes are measured off the approved v6 sheets `31_hairline_events.webp` (1672 x 941) and
`33_hairline_motion.webp` and the scan VFX concept `2026-10-21-scan-vfx-concepts/01`. Two unit systems:

  u   the HUD canvas unit (900 x 450 Expand): 1672 / 900 = 1.858 sheet px, 2.133 screen px at 1920x1080.
      Scan, Notifications and ControlTips sprites are drawn at PX = 3 texels per unit, as group 1.
  cu  Contracted's card unit: 0.75 screen px at 1080p once the card docks (scale 0.75), so one sheet px is
      1080 / 941 / 0.75 = 1.530 cu. ContractCard sprites are drawn at CARD_PX = 1.5 texels per card unit
      (2 texels per screen px docked at 1080p, 0.75 during the larger intro pose).

Every sprite is placed in its prefab at (texels / density) units, so the geometry drawn here is the geometry on
screen. Ink is neutral white; the prefabs tint red (status ticks, the card's fault), orange (the belt's warning) or
the scan class colour. The total and global rules, the scan box strokes, ticks and pin marks, the red status ticks and
the contract card's rule, tick, done mark and fault bar reuse group 1's `solid`; the tip rule uses `scan-line`. The
card chrome has no plate: one closing bottom-right corner (a 9-slice), bracket markers for the objective rows and
C2's 16 px warning triangle for the belt. Whole texels at CARD_PX (2 per screen px docked).

Writes ../sprites/Hairline/<name>.png and merges the matching rows of ../sprites/Hairline/borders.tsv.
With --render-icons <dir> it also writes render-only art the G3 renderer needs (not shipped): render-bolt.png,
a stand-in for Contracted's contract icon.

Run: py -3.12 runtime-assets/source/ui-themes/group2/author-group2-art.py   (needs numpy, Pillow)
"""
import argparse
import math
from pathlib import Path

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
SPRITES = HERE.parent / "sprites" / "Hairline"
PX = 3                      # texels per HUD canvas unit (group 1's density)
CARD_PX = 1.5               # texels per card unit
SS = 4                      # supersampling per texel
SHEET = 1672 / 900.0        # v6 sheet px per HUD canvas unit
CARD_SHEET = 1080 / 941 / 0.75   # card units per v6 sheet px


class Canvas:
    """Coverage buffer in units (origin top-left, y down) at `ppu` texels per unit."""

    def __init__(self, w_px, h_px, ppu=PX):
        self.w, self.h = w_px, h_px
        self.a = np.zeros((h_px * SS, w_px * SS), np.float32)
        s = 1.0 / (ppu * SS)
        self.x = (np.arange(w_px * SS) + 0.5) * s
        self.y = (np.arange(h_px * SS) + 0.5) * s

    def union(self, mask, alpha=1.0):
        np.maximum(self.a, mask.astype(np.float32) * alpha, out=self.a)

    def cut(self, mask):
        self.a[mask] = 0.0

    def rect_mask(self, x0, y0, x1, y1):
        mx = (self.x >= x0) & (self.x < x1)
        my = (self.y >= y0) & (self.y < y1)
        return my[:, None] & mx[None, :]

    def rect(self, x0, y0, x1, y1, alpha=1.0):
        self.union(self.rect_mask(x0, y0, x1, y1), alpha)

    def outline(self, x0, y0, x1, y1, t, alpha=1.0):
        self.rect(x0, y0, x1, y0 + t, alpha)
        self.rect(x0, y1 - t, x1, y1, alpha)
        self.rect(x0, y0, x0 + t, y1, alpha)
        self.rect(x1 - t, y0, x1, y1, alpha)

    def ring(self, cx, cy, r0, r1, alpha=1.0):
        r = np.hypot(self.x[None, :] - cx, self.y[:, None] - cy)
        self.union((r >= r0) & (r <= r1), alpha)

    def segment(self, x0, y0, x1, y1, width, alpha=1.0):
        px_, py_ = self.x[None, :], self.y[:, None]
        vx, vy = x1 - x0, y1 - y0
        t = np.clip(((px_ - x0) * vx + (py_ - y0) * vy) / (vx * vx + vy * vy), 0, 1)
        self.union(np.hypot(px_ - (x0 + t * vx), py_ - (y0 + t * vy)) <= width / 2, alpha)

    def polygon_mask(self, points):
        """Even-odd fill of a closed polygon."""
        px_, py_ = self.x[None, :], self.y[:, None]
        inside = np.zeros(self.a.shape, bool)
        for (xa, ya), (xb, yb) in zip(points, points[1:] + points[:1]):
            if ya == yb:
                continue
            crosses = (py_ >= min(ya, yb)) & (py_ < max(ya, yb))
            xi = xa + (py_ - ya) * (xb - xa) / (yb - ya)
            inside ^= crosses & (px_ < xi)
        return inside

    def image(self):
        a = self.a.reshape(self.h, SS, self.w, SS).mean(axis=(1, 3))
        rgba = np.zeros((self.h, self.w, 4), np.uint8)
        rgba[..., :3] = 255
        rgba[..., 3] = np.round(np.clip(a, 0, 1) * 255).astype(np.uint8)
        return Image.fromarray(rgba, "RGBA")


def px(units, ppu=PX):
    return int(round(units * ppu))


def scan_line():
    # A soft 1 px line for rotated and filled strokes (the scan line, the cage struts): 4 texels tall with the
    # outer two transparent, so bilinear filtering anti-aliases a quad 1.333 u (2.8 px at 1920x1080) tall into
    # a 0.667 u core. The prefab stretches it along x.
    rgba = np.zeros((4, 4, 4), np.uint8)
    rgba[..., :3] = 255
    rgba[1:3, :, 3] = 255
    return Image.fromarray(rgba, "RGBA")


# ---------------------------------------------------------------- scan (u)

# Pick F (#1523 W1a) draws its stem, dot, edge and plate with `solid`; only the node line has its own sprite.
STROKE = 0.65                 # 1.4 px at 1920x1080 (the cursor ring's stroke)


# ---------------------------------------------------------------- notifications (u)

# Sheet 31's escalation glyph: a filled triangle 25 x 23 sheet px with the "!" knocked out.
BADGE = (14.0, 12.667)


def warning_badge():
    w, h = BADGE
    c = Canvas(px(w), px(h))
    m = 0.35
    tri = [(w / 2, m), (w - m, h - m), (m, h - m)]
    c.union(c.polygon_mask(tri))
    # Soften the three points with a stroke along the edges, then cut the mark.
    for a, b in zip(tri, tri[1:] + tri[:1]):
        c.segment(a[0], a[1], b[0], b[1], 2 * m)
    bar_w = 1.5
    c.cut(c.rect_mask(w / 2 - bar_w / 2, h * 0.36, w / 2 + bar_w / 2, h * 0.68))
    c.cut(c.rect_mask(w / 2 - bar_w / 2, h * 0.75, w / 2 + bar_w / 2, h * 0.75 + bar_w))
    return c


# ---------------------------------------------------------------- control tips cursor (u)

RING_R = 6.0                  # thin cursor ring, 25.6 px across at 1920x1080
HOLD_R = (6.6, 7.7)           # the hold arc sits just outside it


def cursor_ring():
    s = 2 * RING_R + 0.667
    c = Canvas(px(s), px(s))
    c.ring(s / 2, s / 2, RING_R - STROKE, RING_R)
    return c


def cursor_hold():
    # A closed ring; the prefab's radial-360 fill from the top, clockwise, shows the hold progress.
    s = 2 * HOLD_R[1] + 0.667
    c = Canvas(px(s), px(s))
    c.ring(s / 2, s / 2, HOLD_R[0], HOLD_R[1])
    return c


# ---------------------------------------------------------------- contract card (cu)

def cu(sheet_px):
    return sheet_px * CARD_SHEET


# The card's closing corner: arms 10 px, stroke 1.5 px docked. The bracket marker: 14 px square, two halves with
# 4 px arms and a 1.5 px stroke. The state marks (card-done, card-failed) share the 14 px square's texel count.
# C2: the belt's warning triangle, 16 px, outlined, with the "!". Whole texels at CARD_PX (2 per px docked).
CORNER_ARM_T = 20             # texels: 10 px docked
CORNER_STROKE_T = 3           # texels: 1.5 px docked
CORNER_BORDER_T = CORNER_ARM_T + 2   # slice line 2 transparent texels past the arm ends
BRACKET_T = 28                # texels: 14 px docked
BRACKET_ARM_T = 8             # texels: 4 px docked
BRACKET_STROKE_T = 3
BOX_T = 28                    # texels: 14 px docked
BOX_STROKE_T = 2
WARNING_T = 32                # texels: 16 px docked
WARNING_STROKE_T = 2.4        # the mock-up's 1.2 px outline


def card_corner():
    # 9-slice: only the bottom-right corner is drawn, its outer edges on the sprite's right and bottom edges. The
    # slice line sits 2 texels past the arm ends, so bilinear sampling of the stretched edge bands only ever blends
    # transparent texels.
    n = 2 * CORNER_BORDER_T + 2
    s = n / CARD_PX
    arm, t = CORNER_ARM_T / CARD_PX, CORNER_STROKE_T / CARD_PX
    c = Canvas(n, n, CARD_PX)
    c.rect(s - arm, s - t, s, s)
    c.rect(s - t, s - arm, s, s - t)
    return c


def card_bracket():
    # [ ]: the left half's stroke on the sprite's left edge and the right half's on its right edge.
    s, arm, t = BRACKET_T / CARD_PX, BRACKET_ARM_T / CARD_PX, BRACKET_STROKE_T / CARD_PX
    c = Canvas(BRACKET_T, BRACKET_T, CARD_PX)
    for x0, x1, stroke_x in ((0, arm, 0), (s - arm, s, s - t)):
        c.rect(x0, 0, x1, t)
        c.rect(x0, s - t, x1, s)
        c.rect(stroke_x, 0, stroke_x + t, s)
    return c


def card_done():
    # [X]: drawn over Box, 3 px clear of the outline.
    s, t = BOX_T / CARD_PX, BOX_STROKE_T / CARD_PX
    c = Canvas(BOX_T, BOX_T, CARD_PX)
    inset = 4.0
    c.segment(inset, inset, s - inset, s - inset, t)
    c.segment(s - inset, inset, inset, s - inset, t)
    return c


def card_failed():
    # [!]: a bar and a dot inside Box.
    s, t = BOX_T / CARD_PX, BOX_STROKE_T / CARD_PX
    c = Canvas(BOX_T, BOX_T, CARD_PX)
    c.rect(s / 2 - t / 2, s * 0.22, s / 2 + t / 2, s * 0.6)
    c.rect(s / 2 - t / 2, s * 0.7, s / 2 + t / 2, s * 0.7 + t)
    return c


def card_warning():
    # C2's outlined triangle with the "!" (the stock ContractHudLineArt Warning, on its 40-unit square).
    s, t = WARNING_T / CARD_PX, WARNING_STROKE_T / CARD_PX
    c = Canvas(WARNING_T, WARNING_T, CARD_PX)
    k = s / 40.0
    tri = [(20 * k, 4 * k), (37 * k, 35 * k), (3 * k, 35 * k)]
    for a, b in zip(tri, tri[1:] + tri[:1]):
        c.segment(a[0], a[1], b[0], b[1], t)
    c.segment(20 * k, 14 * k, 20 * k, 25 * k, t)
    c.segment(20 * k, 29 * k, 20 * k, 31 * k, t)
    return c


def render_bolt():
    # Render-only stand-in for Contracted's contract icon: sheet 31's outlined bolt, 15 x 25 sheet px.
    w, h = cu(15.0) + 2.0, cu(25.0) + 2.0
    c = Canvas(px(w, CARD_PX), px(h, CARD_PX), CARD_PX)
    k = CARD_SHEET
    pts = [(9.5, 0.5), (1.0, 14.0), (7.0, 14.0), (5.0, 24.5), (14.0, 9.5), (8.0, 9.5), (10.5, 0.5)]
    pts = [(1.0 + x * k, 1.0 + y * k) for x, y in pts]
    for a, b in zip(pts, pts[1:] + pts[:1]):
        c.segment(a[0], a[1], b[0], b[1], cu(1.6))
    return c


SPRITE_SET = {
    "scan-line": scan_line,
    "warning-badge": warning_badge,
    "cursor-ring": cursor_ring,
    "cursor-hold": cursor_hold,
    "card-corner": card_corner,
    "card-bracket": card_bracket,
    "card-done": card_done,
    "card-failed": card_failed,
    "card-warning": card_warning,
}
CARD_SPRITES = {"card-corner", "card-bracket", "card-done", "card-failed", "card-warning"}
BORDERS = {"card-corner": (CORNER_BORDER_T,) * 4}   # left, bottom, right, top texels; every other group-2 sprite has none


def write_borders(names):
    """Merge the border rows for `names` into borders.tsv, keeping every other row."""
    path = SPRITES / "borders.tsv"
    lines = path.read_text(encoding="utf-8").splitlines()
    header = [l for l in lines if l.startswith("#")]
    rows = [l for l in lines if l and not l.startswith("#") and l.split("\t")[0] not in names]
    rows += [n + "\t" + "\t".join(str(v) for v in BORDERS.get(n, (0, 0, 0, 0))) for n in names]
    path.write_text("\n".join(header + rows) + "\n", encoding="utf-8", newline="\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--render-icons", type=Path, help="also write render-only art (not shipped) here")
    args = parser.parse_args()
    for name, make in SPRITE_SET.items():
        out = make()
        img = out if isinstance(out, Image.Image) else out.image()
        img.save(SPRITES / f"{name}.png", optimize=True)
        density, unit = (CARD_PX, "cu") if name in CARD_SPRITES else (PX, "u")
        print(f"{name:16s} {img.width}x{img.height} px = {img.width / density:.3f} x {img.height / density:.3f} {unit}")
    write_borders(list(SPRITE_SET))
    if args.render_icons:
        args.render_icons.mkdir(parents=True, exist_ok=True)
        bolt = render_bolt().image()
        bolt.save(args.render_icons / "render-bolt.png", optimize=True)
        print(f"render-bolt      {bolt.width}x{bolt.height} px (render only)")


if __name__ == "__main__":
    main()
