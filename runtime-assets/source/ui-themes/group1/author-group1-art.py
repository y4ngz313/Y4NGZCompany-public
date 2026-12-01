"""Author the Hairline group-1 HUD art (#1523 S2, G2 fixes S5a): vitals, hotbar and clock sprites plus the compass tape.

Every shape is measured off the approved v6 sheet `30_hairline_rest.webp` (1672 x 941) and
`31_hairline_events.webp` and drawn here in canvas units (u): one unit is 1672 / 900 = 1.858 sheet
px, 2.133 screen px at 1920x1080 and 2.4 at 2560x1080. Sprites are drawn at PX = 3 texels per unit
with 4x4 supersampling, so they stay crisp from 1080p to 1440p without mipmaps (the bundle builder
imports sprites without them). Ink is neutral white; the prefabs tint orange, red or black. Every sprite is
placed in its prefab at (texels / PX) units, so the geometry drawn here is the geometry on screen.
Gate G2 (bind-point amendments 10-14) closed the ring, dropped the battery glyph, the ring tick and the
Locked overlay, widened the compass pitch 1.5x, set the hotbar brackets to whole texels and added the
hotbar plate (#1523 G3e removed the plate and its sprite again).

The silhouette comes from `silhouette-skeleton.png` and `silhouette-fill.png` beside this script
(the v6 figure traced by `trace-silhouette.py`, grid 8x the sheet pixel).

Writes:
  ../sprites/Hairline/<name>.png and the matching rows of ../sprites/Hairline/borders.tsv
  ../textures/Hairline/compass-tape.png (tileable; the prefab RawImage scrolls it with uvRect)

Run: py -3.12 runtime-assets/source/ui-themes/group1/author-group1-art.py   (needs numpy, scipy, Pillow)
"""
import math
from pathlib import Path

import numpy as np
import scipy.ndimage as ndi
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).resolve().parent
SPRITES = HERE.parent / "sprites" / "Hairline"
TEXTURES = HERE.parent / "textures" / "Hairline"
FONT = HERE.parent / "IBMPlexMono" / "IBMPlexMono-Light.ttf"
PX = 3                      # texels per canvas unit
SS = 4                      # supersampling per texel
SHEET = 1672 / 900.0        # v6 sheet px per canvas unit
TRACE = 8                   # silhouette trace grid per sheet px


class Canvas:
    """Coverage buffer in canvas units, origin top-left, y down."""

    def __init__(self, w_px, h_px):
        self.w, self.h = w_px, h_px
        self.a = np.zeros((h_px * SS, w_px * SS), np.float32)
        s = 1.0 / (PX * SS)
        self.x = (np.arange(w_px * SS) + 0.5) * s
        self.y = (np.arange(h_px * SS) + 0.5) * s

    def union(self, mask, alpha=1.0):
        np.maximum(self.a, mask.astype(np.float32) * alpha, out=self.a)

    def rect(self, x0, y0, x1, y1, alpha=1.0):
        mx = (self.x >= x0) & (self.x < x1)
        my = (self.y >= y0) & (self.y < y1)
        self.union(my[:, None] & mx[None, :], alpha)

    def outline(self, x0, y0, x1, y1, t, alpha=1.0):
        self.rect(x0, y0, x1, y0 + t, alpha)
        self.rect(x0, y1 - t, x1, y1, alpha)
        self.rect(x0, y0, x0 + t, y1, alpha)
        self.rect(x1 - t, y0, x1, y1, alpha)

    def arc(self, cx, cy, r0, r1, a0, a1, alpha=1.0):
        """Ring sector r0..r1 between bearings a0..a1 (degrees clockwise from up)."""
        dx = self.x[None, :] - cx
        dy = self.y[:, None] - cy
        r = np.hypot(dx, dy)
        b = (np.degrees(np.arctan2(dx, -dy)) + 360.0) % 360.0
        inside = (b >= a0) & (b <= a1) if a0 <= a1 else (b >= a0) | (b <= a1)
        self.union((r >= r0) & (r <= r1) & inside, alpha)

    def segment(self, x0, y0, x1, y1, width, alpha=1.0, cap=True):
        px = self.x[None, :]
        py = self.y[:, None]
        vx, vy = x1 - x0, y1 - y0
        L2 = vx * vx + vy * vy
        t = ((px - x0) * vx + (py - y0) * vy) / L2
        if cap:
            t = np.clip(t, 0, 1)
            d = np.hypot(px - (x0 + t * vx), py - (y0 + t * vy))
            self.union(d <= width / 2, alpha)
        else:
            d = np.abs((px - x0) * vy - (py - y0) * vx) / math.sqrt(L2)
            self.union((d <= width / 2) & (t >= 0) & (t <= 1), alpha)

    def image(self):
        a = self.a.reshape(self.h, SS, self.w, SS).mean(axis=(1, 3))
        rgba = np.zeros((self.h, self.w, 4), np.uint8)
        rgba[..., :3] = 255
        rgba[..., 3] = np.round(np.clip(a, 0, 1) * 255).astype(np.uint8)
        return Image.fromarray(rgba, "RGBA")


def px(units):
    return int(round(units * PX))


def sheet(v):
    return v / SHEET


# ---------------------------------------------------------------- vitals

RING_R_OUT = sheet(79.3)      # outer radius 42.68 u
RING_T = sheet(4.5)           # stroke 2.42 u
RING_BOX = 88.0


def ring():
    # A closed circle (amendment 10): the prefab's radial fill, clockwise from the top, shows stamina.
    c = Canvas(px(RING_BOX), px(RING_BOX))
    m = RING_BOX / 2
    c.arc(m, m, RING_R_OUT - RING_T, RING_R_OUT, 0.0, 360.0)
    return c


def silhouette(kind):
    """Outline (2 sheet px stroke on the traced centre line) or fill, resampled to PX."""
    sk = np.asarray(Image.open(HERE / "silhouette-skeleton.png").convert("L")) > 0
    fill = np.asarray(Image.open(HERE / "silhouette-fill.png").convert("L")) > 0
    if kind == "outline":
        d = ndi.distance_transform_edt(~sk)
        w = 2.0 * TRACE                                # 2 sheet px
        mask = ndi.gaussian_filter((d <= w / 2).astype(np.float32), sigma=TRACE * 0.35) > 0.5
    else:
        mask = ndi.gaussian_filter(fill.astype(np.float32), sigma=TRACE * 0.35) > 0.5
    h, w = mask.shape
    tw, th = px(w / TRACE / SHEET), px(h / TRACE / SHEET)
    big = Image.fromarray((mask * 255).astype(np.uint8))
    a = np.asarray(big.resize((tw, th), Image.BOX)).astype(np.uint8)
    rgba = np.zeros((th, tw, 4), np.uint8)
    rgba[..., :3] = 255
    rgba[..., 3] = a
    return Image.fromarray(rgba, "RGBA")


# Mic (V1 mock-up, #1523 W1a): 14 x 14 px line art at 1080p (2.1333 px per unit): a 6 x 9 px capsule
# outline with round ends, a U-shaped cradle under it, a 3 px stem and a 7 px base line, 1 px strokes.
MIC_PX_PER_UNIT = 1080 / 506.25
MIC_BOX = 20 / PX              # 6.667 u, 14.2 px


def mic():
    u = 1 / MIC_PX_PER_UNIT
    t = 1.0 * u
    c = Canvas(px(MIC_BOX), px(MIC_BOX))
    cx = MIC_BOX / 2
    r = 3.0 * u                 # capsule half-width: 6 px wide
    top = 0.5 * u
    upper, lower = top + r, top + 9.0 * u - r
    c.arc(cx, upper, r - t, r, 270.0, 90.0)
    c.arc(cx, lower, r - t, r, 90.0, 270.0)
    c.rect(cx - r, upper, cx - r + t, lower)
    c.rect(cx + r - t, upper, cx + r, lower)
    cradle = r + 2.0 * u
    c.arc(cx, lower, cradle - t, cradle, 90.0, 270.0)
    c.rect(cx - cradle, lower - 1.0 * u, cx - cradle + t, lower)
    c.rect(cx + cradle - t, lower - 1.0 * u, cx + cradle, lower)
    stem_top = lower + cradle - t
    c.rect(cx - t / 2, stem_top, cx + t / 2, stem_top + 3.0 * u)
    base_y = stem_top + 3.0 * u
    c.rect(cx - 3.5 * u, base_y, cx + 3.5 * u, base_y + t)
    return c


# One bar (amendment 12): the frame starts on the text column (sheet x 224, the weight ink) and ends where the
# v6 meter did (sheet x 310.5), y 176.6-190.8. A 2-texel frame, a 2-texel gap, then the fill: the prefab's
# Battery/Meter is inset METER_INSET on every side.
METER = (140 / PX, 23 / PX)   # 46.667 x 7.667 u
METER_T = 2 / PX
METER_INSET = 4 / PX


def meter_frame():
    w, h = METER
    c = Canvas(px(w), px(h))
    c.outline(0, 0, w, h, METER_T)
    return c


def utility_frame():
    # Dashed utility box, sheet 73 x 48 px, stroke 1.6 px: corner arms, two short and one long dash on
    # the long edges, two short dashes on the short edges. It frames the utility icon only.
    w, h, t = sheet(73.0), sheet(48.0), sheet(1.6)
    c = Canvas(px(w), px(h))
    arm_x, arm_y = sheet(10.5), sheet(11.0)
    for x0, x1 in ((0, arm_x), (w - arm_x, w)):
        c.rect(x0, 0, x1, t)
        c.rect(x0, h - t, x1, h)
    for y0, y1 in ((0, arm_y), (h - arm_y, h)):
        c.rect(0, y0, t, y1)
        c.rect(w - t, y0, w, y1)
    cx, cy = w / 2, h / 2
    long_dash, short_dash = sheet(11.0), sheet(4.5)
    for y0, y1 in ((0, t), (h - t, h)):
        c.rect(cx - long_dash / 2, y0, cx + long_dash / 2, y1)
        for s in (-1, 1):
            mid = cx + s * sheet(19.5)
            c.rect(mid - short_dash / 2, y0, mid + short_dash / 2, y1)
    side_dash = sheet(3.5)
    for x0, x1 in ((0, t), (w - t, w)):
        for s in (-1, 1):
            mid = cy + s * sheet(4.5)
            c.rect(x0, mid - side_dash / 2, x1, mid + side_dash / 2)
    return c


# ---------------------------------------------------------------- hotbar

# White slots on the sheet are 59, 60 and 67 px between bracket posts (mean 33.4 u) and 74 px tall;
# the selected slot is 74 x 74 px. Live note 1 (#1523 W1a): the unselected frame is square like the
# selected bracket box. Pitch 48 u, set by the prefab's layout group. The bracket stroke is
# 4 whole texels (#1523 S6, "3 px"): 1.333 u, 2.84 px at 1920x1080 and 3.2 px at 2560x1080,
# opaque across its width and growing inward.
# #1523 W1c (Lawson's pick): the equipped slot is the same four brackets tinted orange over a faint
# fill, so the selected sprite is the plain bracket set; the T tops, the tick and the bar are gone.
SLOT = (40.0, 40.0)
SLOT_T = 4 / PX
ARM_X, ARM_Y = 23 / PX, 24 / PX


def brackets(c, x0, y0, w, h):
    t = SLOT_T
    x1, y1 = x0 + w, y0 + h
    c.rect(x0, y0, x0 + ARM_X, y0 + t)                # top-left
    c.rect(x0, y0, x0 + t, y0 + ARM_Y)
    c.rect(x1 - ARM_X, y0, x1, y0 + t)                # top-right
    c.rect(x1 - t, y0, x1, y0 + ARM_Y)
    c.rect(x0, y1 - t, x0 + ARM_X, y1)                # bottom-left
    c.rect(x0, y1 - ARM_Y, x0 + t, y1)
    c.rect(x1 - ARM_X, y1 - t, x1, y1)                # bottom-right
    c.rect(x1 - t, y1 - ARM_Y, x1, y1)


def slot_frame():
    w, h = SLOT
    c = Canvas(px(w), px(h))
    brackets(c, 0, 0, w, h)
    return c


def slot_frame_selected():
    # The equipped slot's brackets: the resting set, tinted orange by the prefab (W1c).
    return slot_frame()


# ---------------------------------------------------------------- clock

def compass_caret():
    # Sheet "^" at x 831-840, y 24-32: two strokes of 1.5 px meeting at the top.
    w, h = 6.0, 5.0
    c = Canvas(px(w), px(h))
    t = sheet(1.6)
    c.segment(0.4, h - 0.4, w / 2, 0.6, t)
    c.segment(w / 2, 0.6, w - 0.4, h - 0.4, t)
    return c


def ship_leaving():
    # Hairline ship-leaving glyph (vanilla shipClockIcon slot): hull, cabin and a departure arrow.
    w, h = 13.0, 9.0
    c = Canvas(px(w), px(h))
    t = 0.85
    hull = [(0.6, 4.6), (9.4, 4.6), (8.0, 7.6), (2.0, 7.6), (0.6, 4.6)]
    for (x0, y0), (x1, y1) in zip(hull, hull[1:]):
        c.segment(x0, y0, x1, y1, t)
    c.rect(3.0, 2.0, 3.0 + t, 4.6)
    c.rect(3.0, 2.0, 6.6, 2.0 + t)
    c.rect(6.6 - t, 2.0, 6.6, 4.6)
    c.segment(9.6, 3.0, 12.4, 0.6, t)
    c.segment(12.4, 0.6, 10.4, 0.6, t)
    c.segment(12.4, 0.6, 12.4, 2.6, t)
    return c


def solid():
    # Rules, ticks and the battery fill: a flat white square the prefab stretches and tints.
    c = Canvas(4, 4)
    c.rect(0, 0, 4 / PX, 4 / PX)
    return c


# Compass tape: 360 degrees over 819 u, 1.5x the v6 pitch (amendment 13; v6 draws N to E as 253.5 sheet px
# = 136.5 u). N sits at u = 0.5, so the prefab's uvRect.x is yaw / 360 with no offset. Pattern per 90
# degrees, read off the sheet's N-E quarter and made symmetric about the 45-degree post: short dash, two
# long dashes, the post, then the mirror; letters at the cardinals. Dashes are 1.5 sheet px of white at
# 42 % alpha. The tape is 8 u tall, just the letters' cap height plus 0.77 u, so the prefab's caret can
# sit above its top edge.
TAPE_W_PX, TAPE_H = 2457, 8.0
LETTER_SIZE = 9.25            # u, sheet cap 11.5 px
DASH_T, DASH_A = sheet(1.5), 0.42     # the HUD blends in linear space: 0.42 lands on the sheet's grey
DASHES = [(5.5, 7.5), (11.5, 25.0), (29.0, 41.5), (48.5, 61.0), (65.0, 78.5), (82.5, 84.5)]


def compass_tape():
    w = TAPE_W_PX / PX
    c = Canvas(TAPE_W_PX, px(TAPE_H))
    mid = TAPE_H / 2

    def x_of(bearing):
        return ((bearing / 360.0 + 0.5) % 1.0) * w

    for q in range(4):
        base = q * 90.0
        for d0, d1 in DASHES:
            a, b = x_of(base + d0), x_of(base + d1)
            if b < a:
                b += w
            for shift in (0.0, -w):
                c.rect(a + shift, mid - DASH_T / 2, b + shift, mid + DASH_T / 2, DASH_A)
        x = x_of(base + 45.0)
        c.rect(x - sheet(1.0), mid - sheet(4.0), x + sheet(1.0), mid + sheet(4.0), 0.7)
    img = c.image()
    # Cardinal letters, Plex Mono Light, centred on the line.
    hi = Image.new("L", (TAPE_W_PX * SS, px(TAPE_H) * SS), 0)
    draw = ImageDraw.Draw(hi)
    font = ImageFont.truetype(str(FONT), int(round(LETTER_SIZE * PX * SS)))
    for q, letter in enumerate("NESW"):
        x = x_of(q * 90.0) * PX * SS
        l, t_, r, b = font.getbbox(letter)
        for shift in (0, -TAPE_W_PX * SS, TAPE_W_PX * SS):
            draw.text((x + shift - (l + r) / 2, mid * PX * SS - (t_ + b) / 2), letter, font=font, fill=255)
    letters = np.asarray(hi).astype(np.float32).reshape(px(TAPE_H), SS, TAPE_W_PX, SS).mean(axis=(1, 3)) / 255.0
    rgba = np.asarray(img).copy()
    a = np.maximum(rgba[..., 3].astype(np.float32) / 255.0, letters)
    rgba[..., 3] = np.round(a * 255).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA")


SPRITE_SET = {
    "vitals-ring": ring,
    "vitals-silhouette": lambda: silhouette("outline"),
    "vitals-silhouette-fill": lambda: silhouette("fill"),
    "vitals-mic": mic,
    "battery-meter-frame": meter_frame,
    "utility-frame": utility_frame,
    "slot-frame": slot_frame,
    "slot-frame-selected": slot_frame_selected,
    "compass-caret": compass_caret,
    "ship-leaving": ship_leaving,
    "solid": solid,
}
BORDERS = {}   # left, bottom, right, top texels; no group-1 sprite has any


def write_borders(names):
    """Merge the border rows for `names` into borders.tsv, keeping every other row."""
    path = SPRITES / "borders.tsv"
    lines = path.read_text(encoding="utf-8").splitlines()
    header = [l for l in lines if l.startswith("#")]
    rows = [l for l in lines if l and not l.startswith("#") and l.split("\t")[0] not in names]
    rows += [n + "\t" + "\t".join(str(v) for v in BORDERS.get(n, (0, 0, 0, 0))) for n in names]
    path.write_text("\n".join(header + rows) + "\n", encoding="utf-8", newline="\n")


def main():
    SPRITES.mkdir(parents=True, exist_ok=True)
    TEXTURES.mkdir(parents=True, exist_ok=True)
    for name, make in SPRITE_SET.items():
        out = make()
        img = out if isinstance(out, Image.Image) else out.image()
        img.save(SPRITES / f"{name}.png", optimize=True)
        print(f"{name:24s} {img.width}x{img.height} px = {img.width / PX:.3f} x {img.height / PX:.3f} u")
    write_borders(list(SPRITE_SET))
    tape = compass_tape()
    tape.save(TEXTURES / "compass-tape.png", optimize=True)
    print(f"compass-tape             {tape.width}x{tape.height} px")


if __name__ == "__main__":
    main()
