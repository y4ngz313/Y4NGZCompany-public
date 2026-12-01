"""Review images for the visor textures.

v1 (#1789 W4-C; rain retired in W5-R, haze in W5-F, colour blood in W5-B): contact sheet of the rim
texture and the rim mock composites at 1080p on-screen scale. Mock only: alpha blend, roughly what an
HDRP/Lit transparent overlay does; the game is the judge (no refraction).

v2 (#1789 W5-T; its blood masks were retired in #1882 R6-BT, its crack maps and frost tile in #1882
R6-CT): contact sheet of the three fog noise maps, fog noise summed at three scales with a centre
clearing, and 2x2 tiles of the noise maps with seam numbers.

v3 (#1882 R6-T): the five on-glass maps of the fog family (order-rim, order-side, order-clear,
order-breath, condensation-normal). The fog is a film on the visor glass, so this part composites the
way the fog stage does, at the stage's 860 x 520: the scene behind the glass is blurred and bent, the
fog takes its shape from a soft rim built from the helmet silhouette (rim-mask's alpha), and the maps
only add character. It prints the measured facts of the five PNGs and of rim-mask (`MEASURE` lines:
size, colour type, bytes, SHA-256, order-map histograms and plateaus, rim against centre, the normal's
length, mean and seam), writes a sheet of the maps and a sheet of stills, and writes mp4 clips (frames
are piped to ffmpeg): weather fog arriving and clearing, a steam hit, three breaths, a faked helmet
turn. A mock in numpy, not the fog stage: the game is the judge.

v4 (#1882 R6-BT): the six blood maps and the rain bead tile. Blood and rain are on the visor glass, so
this part composites the way the two stages are to work, at 860 x 520: blood is painted into a kept
canvas (thickness, age, colour share) by maps whose front moves through their arrival order and by
runs, and is shown as an absorbing, drying liquid; rain is drops simulated on the CPU, drawn as domes
into a half-size height target, with the bead tile on wet glass, and bends and lights the scene. The
stages draw rain, then blood, then fog. It prints the measured facts of the seven PNGs (`MEASURE`
lines), writes a sheet of the maps and a sheet of stills, and writes mp4 clips: blood (a heavy hit,
then creature blood), rain (light rain, a storm, looking up, under a roof) and both (rain and blood
in faked helmet turns). A mock in numpy, not the stages: the game is the judge.

v5 (#1882 R6-CT): the two crack maps and the frost map. Cracks and frost are on the visor glass, in
helmet space, so this part composites the way their stages are to work, at 860 x 520. The crack stage
is one draw that reads two maps (distance to the nearest crack and when it appears; tilt of the plate
of glass and when it comes free) and shows what lies behind a growth front (0..3: level 1, level 2,
the break). The frost is part of the fog composite: one read of a map of ice thickness and growth
order; it grows root to tip and melts tips first. The stages draw rain, then cracks, then blood, then
fog with its frost. It prints the measured facts of the three PNGs (`MEASURE` lines), writes a sheet
of the maps and a sheet of stills, and writes mp4 clips: cracks (level 1, level 2 and the break),
frost (weather fog with frost growing and melting) and turn (cracks and frost in faked helmet turns).
A mock in numpy, not the stages: the game is the judge.

  py -3.12 runtime-assets/source/ui-visor/preview-visor.py <textures root holding visor/> <out dir> [v1|v2|all]
  py -3.12 runtime-assets/source/ui-visor/preview-visor.py <root> <out dir> v3|v3-measure [<background image>] [<clips>]
  py -3.12 runtime-assets/source/ui-visor/preview-visor.py <root> <out dir> v4|v4-measure [<background image>] [<clips>]
  py -3.12 runtime-assets/source/ui-visor/preview-visor.py <root> <out dir> v5|v5-measure [<background image>] [<clips>]
`all` is v1 and v2. `v3-measure`, `v4-measure` and `v5-measure` skip the stills and the clips. <clips>
limits the clips: a comma list of weather, steam, breath, turn (v3), blood, rain, both (v4) or cracks,
frost, turn (v5); `stills` in a v3 list also writes each still of the sheet at window size.
Without a background image (`-` also means none) the scene is the drawn bright outdoor.
Needs numpy and Pillow; the clips also need ffmpeg on PATH.
"""
import hashlib
import math
import os
import shutil
import struct
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ADDRESSES = [
    ("helmet", "rim-mask"),
]


def load(root, group, name):
    """Float RGBA in [0,1], top-down rows (image order)."""
    im = Image.open(os.path.join(root, "visor", group, name + ".png")).convert("RGBA")
    return np.asarray(im, dtype=np.float64) / 255.0


def lin(c):
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * x ** (1 / 2.4) - 0.055)


def resize(a, w, h):
    """Premultiplied Lanczos resize of a float RGBA (or RGB) array."""
    if a.shape[2] == 4:
        pm = np.concatenate([a[..., :3] * a[..., 3:], a[..., 3:]], axis=-1)
    else:
        pm = a
    chans = [np.asarray(Image.fromarray(pm[..., i].astype(np.float32), "F").resize((w, h), Image.LANCZOS)) for i in range(pm.shape[2])]
    out = np.clip(np.stack(chans, axis=-1).astype(np.float64), 0.0, None)
    if a.shape[2] == 4:
        al = np.clip(out[..., 3:], 0.0, 1.0)
        out = np.concatenate([np.clip(out[..., :3] / np.maximum(al, 1e-6), 0, 1), al], axis=-1)
    return out


def decode_normal(nm):
    n = nm[..., :3] * 2.0 - 1.0
    n[..., 1] = -n[..., 1]  # image rows run top-down here; flip so +y means up the screen in (x, y) math below
    return n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6)


LIGHT = np.array([-0.5, 0.55, 0.67]); LIGHT /= np.linalg.norm(LIGHT)


def lit_over(bg_lin, col, nm, x, y, w, h, tint=(1.0, 1.0, 1.0), spec=0.9, smooth=220, light=LIGHT, ambient=0.85):
    """Alpha-blend a colour map (sRGB RGBA) onto a linear background with a Blinn highlight."""
    c = resize(col, w, h)
    n = decode_normal(resize(nm, w, h)) if nm is not None else None
    H, W = bg_lin.shape[:2]
    x0, y0, x1, y1 = max(0, x), max(0, y), min(W, x + w), min(H, y + h)
    if x0 >= x1 or y0 >= y1:
        return
    cs = c[y0 - y:y1 - y, x0 - x:x1 - x]
    a = cs[..., 3:]
    albedo = lin(cs[..., :3]) * np.array(tint)
    shade = albedo * ambient
    out = bg_lin[y0:y1, x0:x1] * (1 - a) + shade * a
    if n is not None:
        ns = n[y0 - y:y1 - y, x0 - x:x1 - x]
        # n is in (x right, y down-flipped-to-up) image space; the screen y axis points down
        nn = np.stack([ns[..., 0], -ns[..., 1], ns[..., 2]], axis=-1)
        hv = light + np.array([0.0, 0.0, 1.0]); hv /= np.linalg.norm(hv)
        hl = np.array([hv[0], -hv[1], hv[2]])
        s = np.clip(nn @ hl, 0, 1) ** smooth * spec
        out = out + s[..., None] * np.clip(a * 3.0, 0, 1)
    bg_lin[y0:y1, x0:x1] = out


def corridor(w, h, seed=3):
    """Photo-free dark corridor: floor/ceiling gradient, a warm lamp, cold side strips."""
    yy, xx = np.mgrid[0:h, 0:w] / np.array([h, w])[:, None, None]
    base = np.stack([0.010 + 0.012 * (1 - yy), 0.012 + 0.014 * (1 - yy), 0.016 + 0.02 * (1 - yy)], axis=-1)
    lamp = np.exp(-(((xx - 0.55) * 2.2) ** 2 + ((yy - 0.18) * 4.5) ** 2))[..., None] * np.array([0.9, 0.62, 0.32])
    strip = (np.exp(-((xx - 0.12) * 40) ** 2) + np.exp(-((xx - 0.9) * 55) ** 2))[..., None] * np.array([0.05, 0.09, 0.12]) * (yy[..., None] < 0.75)
    vanish = np.exp(-(((xx - 0.52) * 6) ** 2 + ((yy - 0.55) * 7) ** 2))[..., None] * np.array([0.03, 0.035, 0.04])
    return base + lamp * 0.55 + strip + vanish


def bright_outdoor(w, h):
    yy, xx = np.mgrid[0:h, 0:w] / np.array([h, w])[:, None, None]
    sky = np.stack([0.30 + 0.25 * yy, 0.36 + 0.22 * yy, 0.46 + 0.12 * yy], axis=-1)
    ground = np.stack([0.10 + 0.0 * xx, 0.085 + 0.0 * xx, 0.06 + 0.0 * xx], axis=-1)
    horizon = smoothstep(0.58, 0.62, yy)[..., None]
    return sky * (1 - horizon) + ground * horizon


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def save(path, lin_rgb):
    Image.fromarray((srgb(lin_rgb) * 255 + 0.5).astype(np.uint8), "RGB").save(path)
    print("PREVIEW", path)


def font(size):
    for name in ("consola.ttf", "arial.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def tile_view(img, kind, cell):
    """One contact-sheet cell: colour maps over a dark | bright split, normals raw."""
    h, w = img.shape[:2]
    s = min(cell / w, cell / h)
    tw, th = max(1, int(w * s)), max(1, int(h * s))
    r = resize(img, tw, th)
    canvas = np.zeros((cell, cell, 3))
    yy, xx = np.mgrid[0:cell, 0:cell]
    checker = ((xx // 16 + yy // 16) % 2)[..., None]
    dark = np.array([0.02, 0.022, 0.026]) + 0.01 * checker
    bright = np.array([0.62, 0.64, 0.66]) + 0.06 * checker
    canvas[:] = np.where((xx < cell // 2)[..., None], dark, bright)
    ox, oy = (cell - tw) // 2, (cell - th) // 2
    if kind == "normal":
        canvas[oy:oy + th, ox:ox + tw] = lin(r[..., :3])
    else:
        a = r[..., 3:]
        canvas[oy:oy + th, ox:ox + tw] = canvas[oy:oy + th, ox:ox + tw] * (1 - a) + lin(r[..., :3]) * a
    return canvas


def contact_sheet(root, out):
    cell, pad, label = 300, 12, 34
    cols = 4
    rows = math.ceil(len(ADDRESSES) / cols)
    W, H = cols * (cell + pad) + pad, rows * (cell + pad + label) + pad + 40
    sheet = np.full((H, W, 3), 0.008)
    names = []
    for i, (g, n) in enumerate(ADDRESSES):
        img = load(root, g, n)
        kind = "normal" if "normal" in n else "color"
        r, c = divmod(i, cols)
        x, y = pad + c * (cell + pad), 40 + pad + r * (cell + pad + label)
        sheet[y:y + cell, x:x + cell] = tile_view(img, kind, cell)
        names.append((x, y + cell + 4, "%s/%s  %dx%d" % (g, n, img.shape[1], img.shape[0])))
    im = Image.fromarray((srgb(sheet) * 255 + 0.5).astype(np.uint8), "RGB")
    d = ImageDraw.Draw(im)
    d.text((pad, 10), "y4ngz-ui-visor: %d textures  (colour maps: left half dark, right half bright; normal maps raw)" % len(ADDRESSES), fill=(220, 220, 220), font=font(18))
    for x, y, t in names:
        d.text((x, y), t, fill=(200, 200, 200), font=font(15))
    path = os.path.join(out, "visor-contact-sheet.png")
    im.save(path)
    print("PREVIEW", path)


def rim(root, out):
    col = load(root, "helmet", "rim-mask")
    for bgname, bg in (("dark", corridor(1920, 1080)), ("bright", bright_outdoor(1920, 1080))):
        lit_over(bg, col, None, 0, 0, 1920, 1080)
        save(os.path.join(out, "visor-composite-rim-%s.png" % bgname), bg)
    a = np.repeat(col[..., 3:], 3, axis=-1)
    save(os.path.join(out, "visor-rim-alpha.png"), lin(a))


# ----------------------------------------------------------------------------------------------
# v2

V2_ADDRESSES = [("fog", "noise-hi"), ("fog", "noise-mid"), ("fog", "noise-lo")]


def load_raw(root, group, name):
    """Float array in [0,1], top-down rows: (h, w) for greyscale PNGs, (h, w, 3) for RGB."""
    im = Image.open(os.path.join(root, "visor", group, name + ".png"))
    return np.asarray(im.convert("L" if im.mode in ("L", "I", "I;16") else "RGB"), dtype=np.float64) / 255.0


def resize1(a, w, h):
    return resize(a[..., None], w, h)[..., 0]


def sample(img, x, y, wrap):
    """Bilinear sample of a (h, w[, c]) array at float pixel coordinates (wrap: repeat, else clamp)."""
    h, w = img.shape[:2]
    x0, y0 = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - x0, y - y0
    if img.ndim == 3:
        fx, fy = fx[..., None], fy[..., None]

    def at(yy, xx):
        if wrap:
            return img[yy % h, xx % w]
        return img[np.clip(yy, 0, h - 1), np.clip(xx, 0, w - 1)]

    top = at(y0, x0) * (1 - fx) + at(y0, x0 + 1) * fx
    bot = at(y0 + 1, x0) * (1 - fx) + at(y0 + 1, x0 + 1) * fx
    return top * (1 - fy) + bot * fy


def gray_lin(a):
    """A data map shown as its raw value on screen."""
    return lin(np.repeat(np.clip(a, 0, 1)[..., None], 3, axis=-1))


def label(path, lin_rgb, lines, size=18):
    im = Image.fromarray((srgb(lin_rgb) * 255 + 0.5).astype(np.uint8), "RGB")
    d = ImageDraw.Draw(im)
    for i, t in enumerate(lines):
        d.text((12, 8 + i * (size + 6)), t, fill=(235, 235, 235), font=font(size), stroke_width=2, stroke_fill=(0, 0, 0))
    im.save(path)
    print("PREVIEW", path)


def contact_sheet_v2(root, out):
    cell, pad, lab, cols = 340, 12, 34, 3
    rows = math.ceil(len(V2_ADDRESSES) / cols)
    W, H = cols * (cell + pad) + pad, rows * (cell + pad + lab) + pad + 40
    sheet = np.full((H, W, 3), 0.008)
    names = []
    for i, (g, n) in enumerate(V2_ADDRESSES):
        a = load_raw(root, g, n)
        h, w = a.shape[:2]
        s = min(cell / w, cell / h)
        tw, th = max(1, int(w * s)), max(1, int(h * s))
        if a.ndim == 3:
            view = lin(resize(a, tw, th))
        else:
            box = np.asarray(Image.fromarray((a * 255).astype(np.uint8), "L").resize((tw, th), Image.BOX), dtype=np.float64) / 255
            view = gray_lin(box)
        r, c = divmod(i, cols)
        x, y = pad + c * (cell + pad), 40 + pad + r * (cell + pad + lab)
        ox, oy = (cell - tw) // 2, (cell - th) // 2
        sheet[y:y + cell, x:x + cell] = 0.03
        sheet[y + oy:y + oy + th, x + ox:x + ox + tw] = view
        kb = os.path.getsize(os.path.join(root, "visor", g, n + ".png")) / 1024
        names.append((x, y + cell + 4, "%s/%s %dx%d %s %.0f KB" % (g, n, w, h, "RGB" if a.ndim == 3 else "L", kb)))
    im = Image.fromarray((srgb(sheet) * 255 + 0.5).astype(np.uint8), "RGB")
    d = ImageDraw.Draw(im)
    d.text((pad, 10), "y4ngz-ui-visor v2: %d maps, raw values" % len(V2_ADDRESSES),
           fill=(220, 220, 220), font=font(18))
    for x, y, t in names:
        d.text((x, y), t, fill=(200, 200, 200), font=font(14))
    path = os.path.join(out, "visor-v2-contact-sheet.png")
    im.save(path)
    print("PREVIEW", path)


def seam(a):
    """Mean step across the wrap edge over the mean step inside the tile (about 1 = seamless)."""
    inside = (np.abs(np.diff(a, axis=0)).mean() + np.abs(np.diff(a, axis=1)).mean()) / 2
    edge = (np.abs(a[0] - a[-1]).mean() + np.abs(a[:, 0] - a[:, -1]).mean()) / 2
    return edge / max(inside, 1e-9)


def tiles_2x2(root, out):
    for name, up in (("noise-hi", 2), ("noise-mid", 4), ("noise-lo", 4)):
        a = load_raw(root, "fog", name)
        t = np.tile(a, (2, 2))
        t = np.repeat(np.repeat(t, up, axis=0), up, axis=1)
        label(os.path.join(out, "visor-v2-%s-2x2.png" % name), gray_lin(t),
              ["fog/%s 2x2 (x%d nearest); seam ratio %.2f (1.0 = edge step like any inside step)" % (name, up, seam(a))])
        print("SEAM %s %.3f range %.3f..%.3f mean %.3f" % (name, seam(a), a.min(), a.max(), a.mean()))


def fog_composite(root, out):
    """Noise hi/mid/lo summed at three scales (as the fog stage would layer them), with a centre
    clearing, as raw density and over the corridor."""
    W, H = 1920, 1080
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float64)
    dens = np.zeros((H, W))
    for name, px, wt, drift in (("noise-hi", 300.0, 0.25, (0.0, 0.0)), ("noise-mid", 520.0, 0.35, (37.0, 11.0)),
                                ("noise-lo", 1100.0, 0.40, (71.0, 53.0))):
        a = load_raw(root, "fog", name)
        s = a.shape[0] / px
        dens += wt * sample(a, (xx + drift[0]) * s, (yy + drift[1]) * s, wrap=True)
    r = np.hypot((xx - W / 2) / (W / 2), (yy - H / 2) / (H / 2))
    clear = smoothstep(0.2, 0.85, r)
    fog = np.clip((dens - 0.25) * 1.6, 0, 1) * (0.25 + 0.75 * clear)
    label(os.path.join(out, "visor-v2-fog-noise-sum.png"), gray_lin(fog),
          ["fog density: hi (300 px tile) + mid (520) + lo (1100), centre clearing"])
    bg = corridor(W, H)
    soft = resize(bg, W // 8, H // 8)
    soft = resize(soft, W, H)
    img = bg * (1 - 0.6 * fog[..., None]) + (soft * 1.6 + np.array([0.05, 0.055, 0.06])) * 0.6 * fog[..., None]
    label(os.path.join(out, "visor-v2-fog-composite.png"), img, ["fog noise over the corridor (mock: blur mix + grey veil)"])


def preview_v2(root, out):
    contact_sheet_v2(root, out)
    tiles_2x2(root, out)
    fog_composite(root, out)

# ----------------------------------------------------------------------------------------------
# v3 (#1882 R6-T): the five on-glass maps of the fog family, composited the way the fog stage does

V3_FILES = ("order-rim", "order-side", "order-clear", "order-breath", "condensation-normal")
STAGE_W, STAGE_H = 860, 520             # the fog stage's picture
CLIP_W, CLIP_H, CLIP_FPS, CLIP_STRIP = 1920, 1080, 30, 64   # that picture stretched to a 16:9 window, captions under it
HELMET_SRGB = 0.012                     # the helmet is near black in the game's frame
MOCK = "Python mock of the fog stage's rule over a still picture, not the game."

# The stage's rule in numbers: the ones behind the clips Lawson kept on 2026-11-10. Lengths are in
# frame heights. When the stage's own numbers move, change them here and the preview follows.
MAX_OPACITY, NOISE_CONTRAST, GRAIN_DEPTH = 0.92, 2.0, 0.25
FOG_GREY, GREY_MIX, NIGHT_CAP, GLOW_THRESHOLD, GLOW_GAIN = 0.5, 0.35, 1.2, 0.45, 1.5
NOISE_LAYERS = (("noise-hi", 0.37, 0.25), ("noise-mid", 0.83, 0.35), ("noise-lo", 1.9, 0.40))   # tile, its size, its weight
SOFT_SPREAD, SOFT_SIGMA, SOFT_GAIN = 0.06, 0.16, 1.4    # soft rim: silhouette grown, blurred, rimNear = saturate(soft * gain)
# Or rimNear straight from the distance to the silhouette, as (distance, rimNear) pairs joined by
# straight lines; None uses the three numbers above. The stage as built on 2026-11-10 measured
# ((0.0, 0.99), (0.10, 0.61), (0.20, 0.03), (0.24, 0.0)).
SOFT_BY_DISTANCE = None
EDGE_TERM = (0.40, 0.10, 0.06, 0.03)    # the rim just outside the view: reach, then its gap past the sides, the bottom, the top
FRONT_EDGE, FRONT_FLOOR, RAGGED, RIM_SHARE = 0.30, 0.35, 0.12, 0.65
CENTRE_THICKNESS, RIM_BLUR = 0.8, 0.3
THICK_PERIOD, THICK_DEPTH = 9.0, 0.12
FROSTED, FROSTED_FULL = (0.12, 0.60), (0.60, 0.95)      # cover over which the scene blurs, then blurs wider
SHADOW, SHADOW_FLOOR, SHADOW_GAIN = (0.55, 1.0), 0.20, 0.25
EDGE_PEAK, EDGE_END, EDGE_GAIN, EDGE_BEND, EDGE_LIGHT, EDGE_SCENE, EDGE_FADE = 0.20, 0.55, 0.0004, 0.005, 0.15, 0.6, (0.5, 0.85)
DROPLET_TILING, DROPLET_SCATTER = 3.6, 0.004
BLOOM = (0.3, 2.5, 0.9)                 # steam hit: rise seconds, dry seconds, opacity
BREATH = (0.08, 0.6, 0.80, 3.2)         # exhale end and clear (share of a breath), strength, seconds per breath
BREATH_RECT = (0.5, 0.18, 0.6, 0.30)    # centre u, centre v (v up), width and height in frame heights


def v3_path(root, name):
    return os.path.join(root, "visor", "fog", name + ".png")


def load_bytes(root, name):
    """The PNG's own 8-bit values, top-down: (h, w) for greyscale, (h, w, 3) for RGB."""
    return np.asarray(Image.open(v3_path(root, name)))


def largest_plateau(a, keep):
    """Side of the largest square of one value inside keep."""
    h, w = a.shape
    best = 0
    prev = np.zeros(w, dtype=np.int64)
    for i in range(h):
        row = np.zeros(w, dtype=np.int64)
        same_up = (a[i] == a[i - 1]) if i else np.zeros(w, dtype=bool)
        for j in range(w):
            if not keep[i, j]:
                continue
            if i and j and same_up[j] and a[i, j] == a[i, j - 1] and a[i, j] == a[i - 1, j - 1]:
                row[j] = 1 + min(prev[j], row[j - 1], prev[j - 1])
            else:
                row[j] = 1
        best = max(best, int(row.max()))
        prev = row
    return best


def longest_patch(a, keep):
    """Connected patches of one value inside keep (joined along texel sides): the longer side of the
    longest one's box, its texels, and the texels of the largest one. On a slope a level is a thin
    line along the front, so these run long without being wide; largest_plateau gives the width."""
    h, w = a.shape
    value, seen = a.tolist(), (~keep).tolist()
    longest, most = (0, 0), 0
    for sy in range(h):
        for sx in range(w):
            if seen[sy][sx]:
                continue
            seen[sy][sx] = True
            stack, count, y0, y1, x0, x1 = [(sy, sx)], 0, sy, sy, sx, sx
            while stack:
                y, x = stack.pop()
                count += 1
                y0, y1, x0, x1 = min(y0, y), max(y1, y), min(x0, x), max(x1, x)
                for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                    if 0 <= ny < h and 0 <= nx < w and not seen[ny][nx] and value[ny][nx] == value[sy][sx]:
                        seen[ny][nx] = True
                        stack.append((ny, nx))
            longest, most = max(longest, (max(y1 - y0, x1 - x0) + 1, count)), max(most, count)
    return longest[0], longest[1], most


def mean3(a):
    """3x3 mean of a (h, w) map, the border repeated."""
    h, w = a.shape
    p = np.pad(a.astype(np.float64), 1, mode="edge")
    return sum(p[i:i + h, j:j + w] for i in range(3) for j in range(3)) / 9.0


def narrow_parts(a, glass, across, levels=(64, 128, 192)):
    """How much of the glass (%) is fogged or clear in parts thinner than `across` frame heights, on a
    frame-filling map: at each level, what opening the area under it with a disc that wide takes off
    and what closing fills in. The 3x3 mean is read, so the grain does not count; a patch's corners
    count, so this is never 0."""
    h, w = a.shape
    ry, rx = across / 2.0 * h, across / 2.0 * w * STAGE_H / STAGE_W
    disc = [(dy, dx) for dy in range(-int(ry), int(ry) + 1) for dx in range(-int(rx), int(rx) + 1)
            if (dy / ry) ** 2 + (dx / rx) ** 2 <= 1.0]
    k = max(int(ry), int(rx))

    def spread(mask, grow):
        p = np.pad(mask, k, mode="edge")
        out = np.zeros_like(mask) if grow else np.ones_like(mask)
        for dy, dx in disc:
            part = p[k + dy:k + dy + h, k + dx:k + dx + w]
            out = (out | part) if grow else (out & part)
        return out

    soft, shares = mean3(a), []
    for level in levels:
        under = soft < level
        opened, closed = spread(spread(under, False), True), spread(spread(under, True), False)
        shares.append((100.0 * (under & ~opened & glass).sum() / glass.sum(), 100.0 * (closed & ~under & glass).sum() / glass.sum()))
    return shares


def fine_share(a, shortest):
    """Share (%) of a frame-filling map's variance in waves shorter than `shortest` frame heights
    (Hann window, so the map's border does not count as a step)."""
    h, w = a.shape
    power = np.abs(np.fft.fft2((a - a.mean()) * np.hanning(h)[:, None] * np.hanning(w)[None, :])) ** 2
    per_height = np.hypot(np.fft.fftfreq(h, 1.0 / h)[:, None], np.fft.fftfreq(w, 1.0 / w)[None, :] * STAGE_H / STAGE_W)
    return 100.0 * power[per_height > 1.0 / shortest].sum() / power.sum()


def gauss(a, sigma, wrap=False):
    """Gaussian blur of a (h, w[, c]) array by sigma pixels, reach 4 sigma; the border repeats, or wraps."""
    r = max(1, int(4.0 * sigma + 0.5))
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    k /= k.sum()
    for axis in (0, 1):
        n = a.shape[axis]
        p = np.pad(a, [(r, r) if i == axis else (0, 0) for i in range(a.ndim)], mode="wrap" if wrap else "edge")
        a = sum(kv * (p[i:i + n] if axis == 0 else p[:, i:i + n]) for i, kv in enumerate(k))
    return a


def gauss_small(a, sigma):
    """gauss worked out on a smaller copy and read back bilinearly: for a blur that is redone every frame."""
    k = max(1, int(sigma / 2.5))
    if k == 1:
        return gauss(a, sigma)
    h, w = a.shape[:2]
    p = np.pad(a, ((0, -h % k), (0, -w % k), (0, 0)), mode="edge")
    small = gauss(p.reshape(p.shape[0] // k, k, p.shape[1] // k, k, -1).mean(axis=(1, 3)), sigma / k)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float64)
    return sample(small, (xx + 0.5) / k - 0.5, (yy + 0.5) / k - 0.5, wrap=False)


def stretch(a, w, h):
    """A (h, w) field resized as a bilinear texture read would."""
    return np.asarray(Image.fromarray(a.astype(np.float32), "F").resize((w, h), Image.BILINEAR), dtype=np.float64)


def distance_from(solid, per_row, per_col):
    """Distance from each texel outside `solid` to the nearest texel of it (0 inside); per_row and
    per_col are the size of a texel along each axis."""
    ring = np.pad(solid, 1, mode="edge")
    ey, ex = np.nonzero(solid & ~(ring[:-2, 1:-1] & ring[2:, 1:-1] & ring[1:-1, :-2] & ring[1:-1, 2:]))
    oy, ox = np.nonzero(~solid)
    dist = np.zeros(solid.shape)
    dist[oy, ox] = np.concatenate([
        np.sqrt((((oy[i:i + 2048, None] - ey) * per_row) ** 2 + ((ox[i:i + 2048, None] - ex) * per_col) ** 2).min(axis=1))
        for i in range(0, oy.size, 2048)])
    return dist


def rim_fields(root, w=STAGE_W, h=STAGE_H):
    """The helmet at rest on the stage picture (rim-mask's alpha: the fallback copy of the live
    silhouette) and rimNear, 1 at the helmet's edge falling to 0 out in the glass. The soft rim is
    worked out at a quarter of the size: the stage builds it smaller still."""
    rim = np.clip(resize1(load(root, "helmet", "rim-mask")[..., 3], w, h), 0.0, 1.0)
    q, pad = 4, int(0.6 * h)
    padded = np.pad(rim, pad, mode="edge")
    small = np.asarray(Image.fromarray(padded.astype(np.float32), "F").resize(
        (padded.shape[1] // q, padded.shape[0] // q), Image.BOX), dtype=np.float64)
    if SOFT_BY_DISTANCE:
        xs, ys = zip(*SOFT_BY_DISTANCE)
        near = np.maximum(np.interp(distance_from(small >= 0.5, q / h, q / h), xs, ys), small)
    else:
        r = SOFT_SPREAD * h / q
        k = int(math.ceil(r))
        grown = np.pad(small, k, mode="edge")
        spread = small
        for dy in range(-k, k + 1):
            for dx in range(-k, k + 1):
                if dx * dx + dy * dy <= r * r:
                    spread = np.maximum(spread, grown[k + dy:k + dy + small.shape[0], k + dx:k + dx + small.shape[1]])
        near = np.clip(gauss(spread, SOFT_SIGMA * h / q) * SOFT_GAIN, 0.0, 1.0)
    near = stretch(near, padded.shape[1], padded.shape[0])[pad:pad + h, pad:pad + w]
    yy, xx = np.mgrid[0:h, 0:w]
    u, v = (xx + 0.5) / w, 1.0 - (yy + 0.5) / h
    reach, gap_side, gap_bottom, gap_top = EDGE_TERM
    d = np.minimum(np.minimum(u, 1.0 - u) * w / h + gap_side, np.minimum(v + gap_bottom, 1.0 - v + gap_top))
    return rim, np.maximum(near, (1.0 - np.clip(d / reach, 0.0, 1.0)) ** 2)


def measure_v3(root):
    total = 0
    for group, name in [("fog", name) for name in V3_FILES] + [("helmet", "rim-mask")]:
        with open(os.path.join(root, "visor", group, name + ".png"), "rb") as f:
            data = f.read()
        w, h, depth, colour = struct.unpack(">IIBB", data[16:26])
        total += len(data) if group == "fog" else 0
        print("MEASURE file %s/%s.png %dx%d depth %d colour-type %d bytes %d sha256 %s" % (
            group, name, w, h, depth, colour, len(data), hashlib.sha256(data).hexdigest()))
    print("MEASURE total bytes of the five fog maps %d (budget 12,000,000; largest file budget 3,000,000)" % total)

    rim, rim_near = rim_fields(root)
    alpha = load(root, "helmet", "rim-mask")[..., 3]
    print("MEASURE rim fallback helmet/rim-mask alpha covers %.2f%% of the picture (%.2f%% of the 860x520 stage picture)" % (
        100.0 * alpha.mean(), 100.0 * rim.mean()))
    glass = stretch(rim, 512, 512) < 0.5
    near = stretch(rim_near, 512, 512)
    c = (np.arange(512) + 0.5) / 512
    u, v = np.meshgrid(c, c)
    far = np.minimum(distance_from(~glass, 1.0 / 512, STAGE_W / STAGE_H / 512),
                     np.minimum(np.minimum(u, 1.0 - u) * STAGE_W / STAGE_H, np.minimum(v, 1.0 - v)))
    # "Near the rim" and "the centre" read two ways: by the stage's own soft rim, and by plain distance
    # from the helmet silhouette or the frame's border, in frame heights.
    zones = (("rimNear >= 0.5", glass & (near >= 0.5), "rimNear <= 0.05", glass & (near <= 0.05)),
             ("within 0.10 of the rim", glass & (far <= 0.10), "0.25 or more from it", glass & (far >= 0.25)))
    for name in V3_FILES[:3]:
        a = load_bytes(root, name)
        share = np.histogram(a[glass], bins=16, range=(0, 256))[0] * 100.0 / glass.sum()
        long_side, long_texels, most_texels = longest_patch(a, glass)
        print("MEASURE order fog/%s glass %.1f%% of the map; sixteenths %s (min %.2f max %.2f %%); range on glass %d..%d; "
              "largest one-value square %d px as written, %d px after a 3x3 mean; longest connected one-value patch "
              "%d px long (%d texels); largest connected one-value patch %d texels" % (
                  name, 100.0 * glass.mean(), " ".join("%.2f" % s for s in share), share.min(), share.max(),
                  a[glass].min(), a[glass].max(), largest_plateau(a, glass), largest_plateau(np.floor(mean3(a) + 0.5), glass),
                  long_side, long_texels, most_texels))
        if name == "order-side":
            cols = np.nonzero(glass.any(axis=0))[0]
            left, right = glass & (np.arange(512) < cols[0] + 26)[None, :], glass & (np.arange(512) > cols[-1] - 26)[None, :]
            top, bottom = glass & (np.arange(512) < 256)[:, None], glass & (np.arange(512) >= 256)[:, None]
            print("MEASURE side fog/order-side mean in the left twentieth %.1f, in the right twentieth %.1f; "
                  "top half %.1f, bottom half %.1f (lower fogs sooner)" % (
                      a[left].mean(), a[right].mean(), a[top].mean(), a[bottom].mean()))
        else:
            for ring_name, ring, centre_name, centre in zones:
                print("MEASURE character fog/%s mean near the rim (%s, %.1f%% of the glass) %.1f; in the centre "
                      "(%s, %.1f%% of the glass) %.1f; difference %.1f%% of the centre mean" % (
                          name, ring_name, 100.0 * ring.sum() / glass.sum(), a[ring].mean(), centre_name,
                          100.0 * centre.sum() / glass.sum(), a[centre].mean(),
                          100.0 * abs(a[ring].mean() - a[centre].mean()) / a[centre].mean()))
            print("MEASURE fine fog/%s parts thinner than 0.05 frame heights, %% of the glass at levels 64, 128, 192: "
                  "opening takes off %s; closing fills in %s. Variance in waves shorter than 0.10 frame heights %.2f%%, "
                  "shorter than 0.05 %.2f%% (3x3 mean: %.2f%%, %.2f%%)" % (
                      (name,) + tuple(" ".join("%.2f" % s[i] for s in narrow_parts(a, glass, 0.05)) for i in (0, 1)) + (
                          fine_share(a.astype(np.float64), 0.10), fine_share(a.astype(np.float64), 0.05),
                          fine_share(mean3(a), 0.10), fine_share(mean3(a), 0.05))))

    a = load_bytes(root, "order-breath")
    n = a.shape[0]
    patch = a < 255
    share = np.histogram(a[patch], bins=16, range=(0, 256))[0] * 100.0 / patch.sum()
    my, mx = np.unravel_index(np.argmin(a), a.shape)
    mouth = a[int(0.85 * n):int(0.95 * n), int(0.45 * n):int(0.55 * n)]      # around p 0.5, q 0.10, where the patch is authored to start
    long_side, long_texels, most_texels = longest_patch(a, patch)
    print("MEASURE breath fog/order-breath patch %.1f%% of the map; sixteenths of the patch %s (min %.2f max %.2f %%); "
          "at the mouth (p 0.5, q 0.10; q up) %d, within 0.05 of it mean %.1f; lowest value %d at p %.3f q %.3f; "
          "lowest value on the left, right and top borders %d, on the bottom border %d; "
          "largest one-value square inside the patch %d px; longest connected one-value patch %d px long (%d texels); "
          "largest connected one-value patch %d texels" % (
              100.0 * patch.mean(), " ".join("%.2f" % s for s in share), share.min(), share.max(), a[int(0.90 * n), n // 2],
              mouth.mean(), a.min(), (mx + 0.5) / n, 1.0 - (my + 0.5) / n,
              min(a[:, 0].min(), a[:, -1].min(), a[0].min()), a[-1].min(), largest_plateau(a, patch),
              long_side, long_texels, most_texels))

    a = load_bytes(root, "condensation-normal").astype(np.float64) / 255.0 * 2.0 - 1.0
    flat = (load_bytes(root, "condensation-normal") == np.array([128, 128, 255])).all(axis=-1)
    print("MEASURE normal fog/condensation-normal unit-length error max %.4f; mean n %.5f %.5f %.5f; longest n.xy %.3f; "
          "flat texels %.1f%%; seam (step across the tile edge over the step inside) x %.2f y %.2f" % (
              np.abs(np.linalg.norm(a, axis=-1) - 1.0).max(), a[..., 0].mean(), a[..., 1].mean(), a[..., 2].mean(),
              np.hypot(a[..., 0], a[..., 1]).max(), 100.0 * flat.mean(), seam(a[..., 0]), seam(a[..., 1])))


def maps_sheet(root, out):
    """The five maps as written, and the glass at rest: helmet, soft rim, breath rect."""
    cell, lab = 384, 26
    im = Image.new("RGB", (cell * 6, cell + lab), (0, 0, 0))
    d = ImageDraw.Draw(im)
    for i, name in enumerate(V3_FILES):
        im.paste(Image.open(v3_path(root, name)).convert("RGB").resize((cell, cell), Image.LANCZOS), (i * cell, lab))
        d.text((i * cell + 6, 4), "fog/" + name, fill=(255, 210, 110), font=font(16))
    rim, rim_near = rim_fields(root)
    rest = np.repeat((0.15 + 0.6 * rim_near * (1.0 - rim))[..., None], 3, axis=-1) * (1.0 - rim[..., None])
    panel = Image.fromarray((rest * 255 + 0.5).astype(np.uint8), "RGB").resize((cell, cell * STAGE_H // STAGE_W), Image.BILINEAR)
    cu, cv, rw, rh = BREATH_RECT
    rw = rw * STAGE_H / STAGE_W
    ImageDraw.Draw(panel).rectangle([(cu - rw / 2) * panel.width, (1 - cv - rh / 2) * panel.height,
                                     (cu + rw / 2) * panel.width, (1 - cv + rh / 2) * panel.height], outline=(255, 210, 110))
    im.paste(panel, (5 * cell, lab + (cell - panel.height) // 2))
    d.text((5 * cell + 6, 4), "glass at rest: helmet, soft rim, breath rect", fill=(255, 210, 110), font=font(16))
    path = os.path.join(out, "visor-v3-maps.png")
    im.save(path)
    print("PREVIEW", path)


# The front rule (the stage's VisorFogFrontModel)
def ragged(order, grain):
    return (order + RAGGED * grain) / (1.0 + RAGGED)


def arrived(front, order):
    x = front - order
    return smoothstep(0.0, FRONT_EDGE, x) * (FRONT_FLOOR + (1.0 - FRONT_FLOOR) * smoothstep(0.0, 0.5, x))


def cleared(front, order):
    return smoothstep(0.0, 0.35, front - order)


class Visor:
    """The mock stage: a scene behind the glass, the helmet in front of it and the fog on the glass."""

    def __init__(self, root, background):
        w, h = self.w, self.h = STAGE_W, STAGE_H
        if background:
            back = np.asarray(Image.open(background).convert("RGB").resize((w, h), Image.LANCZOS), dtype=np.float64) / 255.0
        else:
            back = srgb(bright_outdoor(w, h))
        self.back = back
        self.rim, self.rim_near = rim_fields(root)
        self.still = self.frame(self.rim)                       # the camera frame: world plus helmet
        world = lin(back)

        # The stage's blur pyramid as Gaussians of about its reach, each kept as a world part and a
        # helmet part, so a slid helmet takes its share of every blur with it.
        luma = self.still @ np.array([0.2126, 0.7152, 0.0722])
        self.glow = gauss(self.still * (np.clip(luma - GLOW_THRESHOLD, 0.0, None) / np.maximum(luma, 1e-4))[..., None], 0.031 * h)
        self.levels = []
        for sigma in (0.0031, 0.010, 0.031):
            of_world = gauss(world, sigma * h)
            self.levels.append((of_world, gauss(self.still, sigma * h) - of_world))

        # Helmet space at rest is screen space: u right, v up.
        yy, xx = np.mgrid[0:h, 0:w]
        self.xx, self.yy = xx.astype(np.float64), yy.astype(np.float64)
        u, v = (xx + 0.5) / w, 1.0 - (yy + 0.5) / h
        self.map_rim, self.map_clear, self.side = (stretch(load_raw(root, "fog", name), w, h)
                                                   for name in ("order-rim", "order-clear", "order-side"))
        cu, cv, rw, rh = BREATH_RECT
        rw = rw * h / w
        p, q = (u - (cu - 0.5 * rw)) / rw, (v - (cv - 0.5 * rh)) / rh
        patch = load_raw(root, "fog", "order-breath")
        inside = (p >= 0.0) & (p <= 1.0) & (q >= 0.0) & (q <= 1.0)
        self.breath_order = np.where(inside, sample(patch, p * patch.shape[1] - 0.5, (1.0 - q) * patch.shape[0] - 0.5, wrap=False), 1.0)

        x, y = u * w / h, v
        self.n = sum(weight * sample(tile, x * tile.shape[0] / size, -y * tile.shape[0] / size, wrap=True)
                     for tile, size, weight in ((load_raw(root, "fog", name), size, weight) for name, size, weight in NOISE_LAYERS))
        # The droplet normal, read through mips as the GPU would at this size.
        drops = load_raw(root, "fog", "condensation-normal")[..., :2] * 2.0 - 1.0
        texels = drops.shape[0] * DROPLET_TILING / h
        drops = gauss(drops, 0.5 * max(texels - 1.0, 0.0) + 0.3, wrap=True)
        self.drops = sample(drops, x * DROPLET_TILING * drops.shape[1], -y * DROPLET_TILING * drops.shape[0], wrap=True)

    def frame(self, rim):
        return lin(self.back * (1.0 - rim[..., None]) + HELMET_SRGB * rim[..., None])

    def moved(self, a, offset):
        """A helmet-space field after the helmet slid by offset (x, y) pixels."""
        if offset == (0.0, 0.0):
            return a
        return sample(a, self.xx - offset[0], self.yy - offset[1], wrap=False)

    @staticmethod
    def state(**kw):
        base = dict(time=0.0, haze=0.0, arrive=0.0, clear=0.0, steam=False, bloom=0.0, breath=0.0)
        base.update(kw)
        return base

    def ice(self, st, rim_near, drops, offset):
        """The frost on the glass, or None: the fog stage alone has none (FrostVisor, v5, adds it)."""
        return None

    def draw(self, st, offset=(0.0, 0.0), follow=True, source=None):
        """One frame. offset: how far the helmet has slid, in pixels. follow=False leaves the maps,
        the droplets and the breath rect fixed to the screen (no helmet transform). source: the picture
        another stage hands this one, in place of the camera frame; its blurs are then made from it."""
        h = self.h
        on_helmet = (lambda a: self.moved(a, offset)) if follow else (lambda a: a)
        rim, rim_near = self.moved(self.rim, offset), self.moved(self.rim_near, offset)
        n = on_helmet(self.n)
        contrasted = np.clip(0.5 + (n - 0.5) * NOISE_CONTRAST, 0.0, 1.0)
        thick = 1.0 - THICK_DEPTH * (0.5 - 0.5 * np.cos(2.0 * math.pi * (st["time"] / THICK_PERIOD + n)))

        # How much fog: steam crosses by order-side; weather fog grows in from the soft rim, with
        # order-rim as character, and dries back to it with order-clear.
        if st["steam"]:
            order_in = on_helmet(self.side)
        else:
            order_in = np.clip((1.0 - rim_near) * RIM_SHARE + on_helmet(self.map_rim) * (1.0 - RIM_SHARE), 0.0, 1.0)
        amount = arrived(st["arrive"], ragged(order_in, n))
        if st["clear"] > 0.0:
            order_out = np.clip(rim_near * RIM_SHARE + on_helmet(self.map_clear) * (1.0 - RIM_SHARE), 0.0, 1.0)
            amount = amount * (1.0 - cleared(st["clear"], ragged(order_out, 1.0 - n)))
        body = np.clip(amount * thick * (CENTRE_THICKNESS + (1.0 - CENTRE_THICKNESS) * rim_near), 0.0, 1.0)
        cover = MAX_OPACITY * body * (1.0 - GRAIN_DEPTH * (1.0 - contrasted))   # the fog, thinned by its grain
        even = MAX_OPACITY * body                                                # the same cover before the grain
        front = amount                                                           # where the fronts are
        extra = []
        if st["bloom"] > 0.0:
            extra.append((arrived(st["bloom"], ragged(on_helmet(self.side), n)), BLOOM[2]))
        if st["breath"] > 0.0:
            extra.append((arrived(st["breath"], on_helmet(self.breath_order)), BREATH[2]))
        for film, strength in extra:
            cover = 1.0 - (1.0 - cover) * (1.0 - np.clip(strength * film, 0.0, 1.0))
            even = 1.0 - (1.0 - even) * (1.0 - np.clip(strength * film, 0.0, 1.0))
            front = 1.0 - (1.0 - front) * (1.0 - film)

        # Wet edge and droplet scatter: the scene is read at an offset. The edge bends with the
        # front's slope, so it fades out where the front is flat.
        band = smoothstep(0.0, EDGE_PEAK, front) * (1.0 - smoothstep(EDGE_PEAK, EDGE_END, front))
        gy, gx = np.gradient(front)
        slope = np.hypot(gx, gy)
        length = np.minimum(slope * h * EDGE_GAIN, EDGE_BEND) / EDGE_BEND / np.maximum(slope, 1e-7)
        dx, dy = np.where(slope > 1e-7, gx * length, 0.0), np.where(slope > 1e-7, gy * length, 0.0)
        fade = (1.0 - smoothstep(EDGE_FADE[0], EDGE_FADE[1], rim_near)) * (1.0 - rim)
        drops = on_helmet(self.drops)
        ice = self.ice(st, rim_near, drops, offset if follow else (0.0, 0.0))
        veil, blur_even = (cover, even) if ice is None else (np.maximum(cover, ice[0]), np.maximum(even, ice[1]))
        scatter = DROPLET_SCATTER * np.clip(veil, 0.0, 1.0)
        ox = (dx * band * EDGE_BEND + drops[..., 0] * scatter) * fade * h
        oy = (dy * band * EDGE_BEND - drops[..., 1] * scatter) * fade * h

        glow = self.glow
        if source is not None:
            frame = source
            luma = frame @ np.array([0.2126, 0.7152, 0.0722])
            glow = gauss_small(frame * (np.clip(luma - GLOW_THRESHOLD, 0.0, None) / np.maximum(luma, 1e-4))[..., None], 0.031 * h)
            half, quarter, ambient = (gauss_small(frame, sigma * h) for sigma in (0.0031, 0.010, 0.031))
        elif offset == (0.0, 0.0):
            frame = self.still
            half, quarter, ambient = (of_world + of_helmet for of_world, of_helmet in self.levels)
        else:
            frame = self.frame(rim)
            half, quarter, ambient = (of_world + self.moved(of_helmet, offset) for of_world, of_helmet in self.levels)
        source2, half2, quarter2 = (sample(image, self.xx + ox, self.yy + oy, wrap=False) for image in (frame, half, quarter))

        blur_cover = np.clip(blur_even * (1.0 + RIM_BLUR * rim_near), 0.0, 1.0)[..., None]
        blurred = half2 + (quarter2 - half2) * smoothstep(FROSTED_FULL[0], FROSTED_FULL[1], blur_cover)
        base = source2 + (blurred - source2) * smoothstep(FROSTED[0], FROSTED[1], blur_cover)
        cap = ambient * NIGHT_CAP + glow
        fog = np.minimum(ambient + (FOG_GREY - ambient) * GREY_MIX, cap)
        colour = base + (fog - base) * cover[..., None] + glow * cover[..., None] * GLOW_GAIN
        if ice is not None:
            colour = self.iced(colour, ice, fog, quarter2, cap)
        colour = colour + (band * fade * EDGE_LIGHT)[..., None] * (quarter2 * EDGE_SCENE + glow)

        colour = colour + (frame - colour) * rim[..., None]                      # nothing on the helmet
        darkness = SHADOW_FLOOR + SHADOW_GAIN * min(1.0, max(0.0, st["haze"]))
        return colour * (1.0 - smoothstep(SHADOW[0], SHADOW[1], rim_near) * darkness * veil * (1.0 - rim))[..., None]


def ramp(time, start, seconds):
    return min(1.0, max(0.0, (time - start) / seconds))


def weather(time, start=0.7, arrive=4.5, hold=4.0, leave=5.0, level=0.80):
    """Weather fog: haze rises, holds and falls. Returns (state, what happens). The fronts follow the
    stage: arrive front = peak haze * 1.5, clear front = (1 - haze / peak) * 1.35."""
    peak = level * ramp(time, start, arrive)
    haze = peak * (1.0 - ramp(time, start + arrive + hold, leave))
    phase = "clear glass"
    if time >= start:
        phase = "weather fog creeps in from the helmet rim"
    if time >= start + arrive:
        phase = "the fog stays: its thickness changes slowly in place, nothing travels"
    if time >= start + arrive + hold:
        phase = "the fog dries from the middle of the glass back to the rim"
    return Visor.state(time=time, haze=haze, arrive=peak * 1.5, clear=(1.0 - haze / peak) * 1.35 if peak > 0.0 else 0.0), phase


def steam(time):
    """Steam: light haze from the valve's side, one hit that blooms and dries back, then the steam ends."""
    peak = 0.45 * ramp(time, 0.6, 1.2) + 0.30 * ramp(time, 3.0, 0.8)
    haze = (0.45 * ramp(time, 0.6, 1.2) + 0.30 * ramp(time, 3.0, 0.8) * (1.0 - ramp(time, 5.0, 1.5))) * (1.0 - ramp(time, 8.5, 3.5))
    phase = "clear glass"
    if time >= 0.6:
        phase = "steam haze comes in from the valve's side (left)"
    if time >= 3.0:
        phase = "the steam hit: it blooms across the glass in %.1f s and dries back over %.1f s" % BLOOM[:2]
    if time >= 5.8:
        phase = "steam haze stays"
    if time >= 8.5:
        phase = "the steam is gone: the glass dries back to the rim"
    since, (rise, dry, _) = time - 3.0, BLOOM
    bloom = float(smoothstep(0.0, rise, since) * (1.0 - smoothstep(rise, rise + dry, since))) if 0.0 <= since < rise + dry else 0.0
    return Visor.state(time=time, haze=haze, arrive=peak * 1.5, clear=(1.0 - haze / peak) * 1.35 if peak > 0.0 else 0.0,
                       steam=True, bloom=bloom), phase


def breaths(time, first=0.8, count=3):
    """`count` breaths, one every BREATH[3] seconds from `first`; the glass stays clear after the last."""
    end, clear_at, _, period = BREATH
    since = time - first
    phase = (since / period) % 1.0 if 0.0 <= since < count * period else 0.0
    return Visor.state(time=time, breath=float(smoothstep(0.0, end, phase) * (1.0 - smoothstep(end, clear_at, phase))))


def slide(time):
    """A faked fast turn: the helmet lags a few pixels, then catches up."""
    x = 0.0
    for start, way in ((1.0, -1.0), (3.2, 1.0), (7.0, -1.0), (9.2, 1.0)):
        s = time - start
        if 0.0 <= s < 1.2:
            x += way * 0.03 * STAGE_H * math.sin(math.pi * min(1.0, s / 0.18) / 2.0) * (1.0 - float(smoothstep(0.25, 1.2, s)))
    return (round(x, 2), round(-0.25 * x, 2))


def window(lin_rgb, w=CLIP_W, h=CLIP_H):
    """The finished stage picture, enlarged as the game stretches it to the window."""
    return Image.fromarray((srgb(lin_rgb) * 255 + 0.5).astype(np.uint8), "RGB").resize((w, h), Image.BILINEAR)


class Clip:
    """An mp4 written by piping raw frames to ffmpeg; captions sit under the picture, never on the glass."""

    def __init__(self, path, note=None):
        exe = shutil.which("ffmpeg")
        if exe is None:
            raise SystemExit("ffmpeg is not on PATH")
        self.path, self.frames, self.note = path, 0, note or MOCK
        self.proc = subprocess.Popen(
            [exe, "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", "%dx%d" % (CLIP_W, CLIP_H + CLIP_STRIP),
             "-r", str(CLIP_FPS), "-i", "-", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "18",
             "-movflags", "+faststart", path], stdin=subprocess.PIPE)

    def add(self, lin_rgb, text):
        im = Image.new("RGB", (CLIP_W, CLIP_H + CLIP_STRIP), (0, 0, 0))
        im.paste(window(lin_rgb), (0, 0))
        d = ImageDraw.Draw(im)
        for i, line in enumerate((text, self.note)):
            d.text((12, CLIP_H + 8 + 24 * i), line, fill=(235, 235, 235), font=font(18))
        self.proc.stdin.write(im.tobytes())
        self.frames += 1

    def close(self):
        self.proc.stdin.close()
        if self.proc.wait() != 0:
            raise SystemExit("ffmpeg failed for " + self.path)
        print("PREVIEW %s %.1f s %d bytes" % (self.path, self.frames / CLIP_FPS, os.path.getsize(self.path)))


# Stills: name, state, caption
STILLS = (("weather-2.0", weather(2.0)[0], "weather fog, 2.0 s: first fog at the rim"),
          ("weather-3.0", weather(3.0)[0], "weather fog, 3.0 s: creeping in"),
          ("weather-4.0", weather(4.0)[0], "weather fog, 4.0 s"),
          ("weather-7.0", weather(7.0)[0], "weather fog, 7.0 s: full"),
          ("weather-10.6", weather(10.6)[0], "weather fog, 10.6 s: drying from the middle"),
          ("weather-12.0", weather(12.0)[0], "weather fog, 12.0 s: back at the rim"),
          ("steam-2.6", steam(2.6)[0], "steam haze from the left, 2.6 s"),
          ("steam-4.6", steam(4.6)[0], "steam hit drying back, 4.6 s"),
          ("breath-1.06", breaths(1.06), "breath at its fullest"),
          ("breath-1.9", breaths(1.9), "breath drying from its thin edge"))


def stills_v3(visor, out, single):
    """One sheet of the ten stills at a third of the window; `single` also writes each at full size."""
    cols, w, h, lab = 4, CLIP_W // 3, CLIP_H // 3, 24
    sheet = Image.new("RGB", (cols * w, 3 * (h + lab)), (0, 0, 0))
    d = ImageDraw.Draw(sheet)
    for i, (name, st, text) in enumerate(STILLS):
        full = window(visor.draw(st))
        if single:
            full.save(os.path.join(out, "visor-v3-still-%s.png" % name))
        x, y = (i % cols) * w, (i // cols) * (h + lab)
        sheet.paste(full.resize((w, h), Image.LANCZOS), (x, y))
        d.text((x + 6, y + h + 3), text, fill=(235, 235, 235), font=font(15))
    d.text((2 * w + 6, 2 * (h + lab) + 8), MOCK, fill=(255, 210, 110), font=font(15))
    path = os.path.join(out, "visor-v3-stills.png")
    sheet.save(path)
    print("PREVIEW", path)


def clip_weather(visor, out):
    clip = Clip(os.path.join(out, "visor-v3-weather.mp4"))
    for k in range(15 * CLIP_FPS):
        st, phase = weather(k / CLIP_FPS)
        clip.add(visor.draw(st), "Weather fog on the glass: " + phase + ".")
    clip.close()


def clip_steam(visor, out):
    clip = Clip(os.path.join(out, "visor-v3-steam.mp4"))
    for k in range(13 * CLIP_FPS):
        st, phase = steam(k / CLIP_FPS)
        clip.add(visor.draw(st), "Steam: " + phase + ".")
    clip.close()


def clip_breath(visor, out):
    clip = Clip(os.path.join(out, "visor-v3-breath.mp4"))
    for k in range(11 * CLIP_FPS):
        clip.add(visor.draw(breaths(k / CLIP_FPS)),
                 "Three breaths on clear glass: a patch blooms above the chin piece and dries from its thin edge inward.")
    clip.close()


def clip_turn(visor, out):
    clip = Clip(os.path.join(out, "visor-v3-turn.mp4"))
    st = Visor.state(time=3.0, haze=0.60, arrive=0.60 * 1.5, breath=0.8)
    for k in range(12 * CLIP_FPS):
        time = k / CLIP_FPS
        follow = time < 6.0
        clip.add(visor.draw(st, offset=slide(time), follow=follow),
                 "Faked fast turns, the helmet slid up to 3% of the picture height. " + (
                     "The fog, its droplets and the breath patch slide with the helmet. The world stays." if follow else
                     "WITHOUT the helmet transform: the droplets and the breath patch stay on the screen and slip against the rim."))
    clip.close()


V3_CLIPS = (("weather", clip_weather), ("steam", clip_steam), ("breath", clip_breath), ("turn", clip_turn))


def preview_v3(root, out, pictures, background, only):
    measure_v3(root)
    maps_sheet(root, out)
    if not pictures:
        return
    visor = Visor(root, background)
    stills_v3(visor, out, single=only is not None and "stills" in only)
    for name, clip in V3_CLIPS:
        if only is None or name in only:
            clip(visor, out)


# ----------------------------------------------------------------------------------------------
# v4 (#1882 R6-BT): blood and rain on the glass, composited the way the two stages are to work
#
# A stand-in for the blood stage (paint into a kept canvas, then composite), for the rain stage (drops
# simulated on the CPU, drawn as domes into a half-size height target, then composite) and for the C#
# side that feeds them. Everything on the glass is in helmet space. The stages draw rain, then blood,
# then fog. The numbers are the ones behind the clips Lawson reviewed; when the stages' own numbers
# move, change them here and the preview follows. Lengths are in frame heights, times in seconds.

V4_BLOOD = ("impact-1", "impact-2", "impact-heavy", "spray-fine", "spray-mixed", "spray-heavy")
MOCK_V4 = "Python mock of the blood and rain stages' rules over a still picture, not the game."
SW, SH = STAGE_W, STAGE_H
ASPECT = SW / SH
PIX_Y, PIX_X = np.mgrid[0:SH, 0:SW].astype(np.float64)
AT_X, AT_Y = (PIX_X + 0.5) / SH, 1.0 - (PIX_Y + 0.5) / SH      # frame space: X right 0..ASPECT, Y up 0..1
HALF_W, HALF_H = (SW + 1) // 2, (SH + 1) // 2                  # the rain stage's height target
HALF_Y, HALF_X = np.mgrid[0:HALF_H, 0:HALF_W].astype(np.float64)
LUMA = np.array([0.2126, 0.7152, 0.0722])

# The blood stage. Canvas: R thickness, G age, B the live bead of a run, A the creature's share of the
# colour (0 = human red, 1 = the creature's colour).
# Run start points of each map as author-visor.py prints them: (u, v, weight), v up.
BLOOD_RUN_STARTS = {
    "impact-1": ((0.445, 0.391, 0.84), (0.579, 0.403, 0.66)),
    "impact-2": ((0.528, 0.414, 0.76), (0.429, 0.425, 0.83)),
    "impact-heavy": ((0.384, 0.290, 0.83), (0.431, 0.267, 0.95), (0.491, 0.294, 0.92), (0.573, 0.258, 0.98),
                     (0.645, 0.305, 0.57), (0.573, 0.262, 0.49), (0.431, 0.271, 0.48)),
    "spray-fine": (),
    "spray-mixed": ((0.419, 0.223, 1.00),),
    "spray-heavy": ((0.192, 0.477, 1.00), (0.571, 0.370, 1.00), (0.551, 0.426, 1.00), (0.316, 0.668, 0.88),
                    (0.708, 0.276, 0.90), (0.429, 0.592, 0.64), (0.845, 0.270, 0.88), (0.358, 0.731, 0.69)),
}
BLOOD_MAX_STAMPS = 12               # maps arriving plus runs moving, per frame (as today)
# Paint
BLOOD_FRONT_SOFT = 0.14             # order units over which a texel fills once the front reaches it
BLOOD_AGE_RESET = 4.0               # as today: a stamp moves the age to 0 in proportion to saturate(thickness x this)
BLOOD_GONE_START, BLOOD_GONE_PER_THICK, BLOOD_GONE_RATE = 3.2, 4.5, 0.45   # wearing away: seconds, seconds per thickness, thickness per second
BLOOD_RAIN_LOW, BLOOD_RAIN_HIGH = 0.08, 0.6    # as today: rain height below / above which rain does nothing / all it can
BLOOD_RAIN_DRAG, BLOOD_RAIN_SAG, BLOOD_RAIN_ERASE = 0.22, 0.012, 0.35      # per second: under a bead; under wet glass; thickness lost
# Composite
BLOOD_WET_HOLD, BLOOD_WET_SPAN, BLOOD_WET_PER_THICK = 0.4, 1.6, 2.5
BLOOD_DRY_START, BLOOD_DRY_SPAN, BLOOD_DRY_PER_THICK = 0.8, 2.0, 3.0
BLOOD_DENSITY = 4.2                 # optical depth of thickness 1
BLOOD_SIGMA = np.array([0.55, 2.6, 2.9])       # absorption of human blood, per channel
BLOOD_BODY = np.array([0.30, 0.012, 0.010])    # its own colour under light (it is not a clear filter)
BLOOD_DRY_DENSER, BLOOD_DRY_BODY = 0.9, 0.45   # dry blood absorbs this much more and reflects this share
BLOOD_DRY_BROWN = np.array([1.0, 1.9, 1.3])    # dry body colour: toward brown
BLOOD_OVERLAP_DARK = 1.2            # extra absorption where two colours share a pixel half and half
BLOOD_BODY_K, BLOOD_AMBIENT_FLOOR, BLOOD_AMBIENT_SCENE = 2.2, 0.30, 0.30   # the floor keeps blood readable in a dark scene
BLOOD_BODY_DEEP = 0.55              # thick blood gives back this much less of its own colour: dark crimson, not paint
BLOOD_DISTORTION, BLOOD_NORMAL_GAIN = 0.035, 5.0   # refraction (UV per unit of thickness gradient), normal slope
BLOOD_SPEC_GAIN, BLOOD_SPEC_POWER, BLOOD_SPEC_FLOOR = 1.2, 220.0, 0.10
BLOOD_EDGE_DARK = 0.2               # the contact line reads darker (meniscus)
BLOOD_DOME_FLOOR = 0.34             # a run's thickness at its contact line, as a share of its top
BLOOD_KEY = np.array([-0.4472136, 0.5366563, 0.7155418])       # as today
BLOOD_HALFWAY = (BLOOD_KEY + np.array([0.0, 0.0, 1.0])) / np.linalg.norm(BLOOD_KEY + np.array([0.0, 0.0, 1.0]))
BRACKEN = (0.152, 0.186, 0.076)     # docs/BLOODFX_CREATURE_BLOOD.md: the Bracken's blood as BloodVFX draws it
CREATURE_SATURATION = 1.5           # the creature's colour is pushed this far from grey so it reads on a dark scene
# Runs (the C# side)
BLOOD_RUN_SPEED = 0.26              # frame heights per second a full run reaches
BLOOD_RUN_RESPONSE = 2.2            # how fast a run takes up its speed, per second
BLOOD_RUN_LOSS = 2.4                # mass a run leaves behind per frame height travelled
BLOOD_RUN_STOP = 0.07               # a run with less mass than this stops and leaves a bead
BLOOD_RUN_HALF = (0.0030, 0.0046)   # half-width of the trail at no mass and at full mass
BLOOD_RUN_BEAD = (0.0062, 0.0125)   # bead radius
BLOOD_RUN_WOBBLE = 0.010            # how far a run strays sideways
BLOOD_EDGE_SPEED = 0.10             # along the chin piece's edge, per unit of slope
BLOOD_MERGE = 1.2                   # runs whose beads come this close (in bead radii) merge

# The rain stage. Weather: what the C# side is told.
RAIN_LIGHT = dict(rate=8.0, wind=0.04, gust=0.03, wet=0.65, wet_rise=0.10, brow=2.5, size=1.0, vmax=0.85, streak=0.0)
RAIN_STORM = dict(rate=14.0, wind=0.30, gust=0.12, wet=1.00, wet_rise=0.25, brow=0.9, size=1.25, vmax=1.25, streak=1.0)
RAIN_LOOK_FLOOR = 0.35              # as today: the share of the rain that lands when looking level
# Drops
DROP_R_MIN, DROP_R_MAX, DROP_R_SHAPE = 0.0075, 0.024, 2.6      # landing radius: a power law, many small and few large
DROP_R_GONE, DROP_R_CAP = 0.0045, 0.034
DROP_R_CRIT = 0.0175                # a drop this large cannot hold on (x 0.9..1.2 per drop)
DROP_EVAP_WET, DROP_EVAP_DRY = 0.0004, 0.0035                  # radius lost per second in the rain / under a roof
DROP_LAND_S, DROP_LAND_SPREAD = 0.09, 0.5                      # a landing drop is this much wider and flat for this long
DROP_HOLD = (0.2, 1.2)              # seconds a too-large drop holds before it runs
DROP_RUN_BASE, DROP_RUN_PER_R, DROP_RUN_MIN, DROP_RUN_RESPONSE = 0.20, 22.0, 0.10, 5.0
DROP_RUN_SHED = 0.012               # radius a run leaves behind per frame height travelled
DROP_RUN_STOP = 0.0105              # below this it stops and sits
DROP_RUN_STRAY = 0.25               # sideways speed as a share of its speed
DROP_RESIDUE_GAP, DROP_RESIDUE_R, DROP_RESIDUE_CHANCE = (0.020, 0.050), (0.0055, 0.0085), 0.6
DROP_TRAIL_SHARE, DROP_TRAIL_HEIGHT, DROP_TRAIL_DECAY = 0.55, 0.42, 1.2
DROP_STREAK_LEN, DROP_STREAK_HEIGHT = (0.02, 0.06), 0.16      # storm: a landing drop arrives as a short streak along the wind
DROP_MERGE_REACH = 0.85
DROP_HANG_GROW, DROP_HANG_LET_GO = 0.012, (0.016, 0.021)       # a bead on the brow edge grows this fast and lets go at this radius
DROP_EDGE_SLIDE, DROP_EDGE_SLIDE_R = 0.12, 0.024               # a large bead on the chin edge slides along it
DROP_RESTING_CAP, DROP_RUNNER_CAP = 384, 16                    # as today
# Height target, as today's passes with other constants
RAIN_BLUR_SIGMA, RAIN_IN_BLACK, RAIN_OUT_BLACK, RAIN_OUT_WHITE = 1.0, 0.10, 6.0 / 255.0, 220.0 / 255.0
# Composite. Today's slope is per height texel, so drops flatten as the stage gets larger; here the
# slope is per frame height, scaled so the stock 520-high frame gives today's value of 3.
RAIN_DISTORTION, RAIN_NORMAL_SCALE = 0.2, 3.0 * SH / 520.0
RAIN_TILE_SPAN = 0.55               # the bead tile covers this many frame heights
RAIN_TILE_BEND = 0.18               # a fine bead bends the view this much of a large drop's bend
RAIN_WIPE = 14.0                    # water this high has taken the fine beads with it
RAIN_RING_DARK, RAIN_RING_FROM, RAIN_RING_TO = 0.35, 0.62, 0.97    # the dark ring at a bead's contact line
RAIN_LIGHT_GAIN = 2.5               # a large drop is lit as if this much steeper than its height slope
RAIN_PEAK_R = 0.028                 # a drop this large is a full-height dome; smaller ones are lower
RAIN_BEND_FULL = 0.6                # water this high bends the view in full; lower water bends it less
RAIN_TILE_RING = 0.85               # a fine bead's ring is this much of a large drop's
RAIN_GLINT, RAIN_GLINT_POWER, RAIN_GLINT_FLOOR, RAIN_GLINT_LUM = 1.0, 48.0, 0.12, 3.0
RAIN_KEY = np.array([-0.45, 0.65, 0.62]) / np.linalg.norm([-0.45, 0.65, 0.62])
RAIN_WET_FALL, RAIN_DRY_S = 0.02, 8.0          # wetness lost per second when the rain thins; seconds to dry under a roof (as today)


def sat(x):
    return np.clip(x, 0.0, 1.0)


def lane_noise(seed, y):
    """Smooth 1D noise along a run's lane: the same lane gives the same crooked path."""
    y = y * 14.0
    i = math.floor(y)
    t = y - i
    t = t * t * (3.0 - 2.0 * t)

    def h(k):
        return math.sin(seed * 12.9898 + k * 78.233) * 43758.5453 % 1.0 * 2.0 - 1.0
    return h(i) * (1.0 - t) + h(i + 1) * t


class Glass:
    """The scene for the blood and rain mocks: the picture behind the glass, the helmet, and the two
    helmet edges that water and blood meet (Y per pixel column, -1 where there is none)."""

    def __init__(self, root, background):
        self.visor = Visor(root, background)        # the scene, and the fog stage for the stage-order still
        self.rim = self.visor.rim
        solid = self.rim > 0.5
        lower, upper = solid.copy(), solid.copy()
        lower[:SH // 2] = False
        upper[SH // 2:] = False
        self.chin = np.where(lower.any(axis=0), 1.0 - np.argmax(lower, axis=0) / SH, -1.0)
        last = SH - 1 - np.argmax(upper[::-1], axis=0)
        self.brow = np.where(upper.any(axis=0), 1.0 - (last + 1) / SH, -1.0)

    def frame(self, offset=(0.0, 0.0)):
        """The camera frame (linear) and the rim mask, the helmet slid by offset pixels."""
        rim = self.visor.moved(self.rim, offset)
        return self.visor.frame(rim), rim

    def chin_at(self, x):
        """Y of the chin piece's top edge at frame X, -1 where the glass runs off the view."""
        return float(self.chin[int(min(SW - 1, max(0, x * SH)))])

    def brow_at(self, x):
        """Y of the top band's lower edge at frame X, -1 where there is none."""
        return float(self.brow[int(min(SW - 1, max(0, x * SH)))])


class BloodMap:
    """One blood map (thickness, order) with its mips, read the way a trilinear sampler would."""

    def __init__(self, root, name):
        a = load_raw(root, "blood", name)[..., :2]
        self.size = a.shape[0]
        self.levels = [a]
        while a.shape[0] > 8:
            a = a.reshape(a.shape[0] // 2, 2, a.shape[1] // 2, 2, 2).mean(axis=(1, 3))
            self.levels.append(a)
        self.starts = [(u - 0.5, v - 0.5, w) for u, v, w in BLOOD_RUN_STARTS[name]]

    def read(self, lu, lv, lod):
        lod = min(max(lod, 0.0), len(self.levels) - 1.001)
        k = int(lod)
        f = lod - k
        out = 0.0
        for level, weight in ((k, 1.0 - f), (k + 1, f)):
            a = self.levels[level]
            n = a.shape[0]
            out = out + sample(a, lu * n - 0.5, (1.0 - lv) * n - 0.5, wrap=False) * weight
        return out


def creature_optics(colour):
    """Absorption and body colour for a creature's blood from the colour BloodVFX draws it with: the
    same total absorption as human blood, shared out by the colour's hue."""
    c = np.asarray(colour, dtype=np.float64)
    c = np.clip(c / max(c.max(), 1e-6), 0.02, 1.0) * 0.86
    sigma = -np.log(c)
    sigma = sigma * (BLOOD_SIGMA.sum() / sigma.sum())
    body = np.asarray(colour, dtype=np.float64)
    grey = body @ LUMA
    body = np.clip(grey + (body - grey) * CREATURE_SATURATION, 0.0, None)
    body = body / max(body.max(), 1e-6) * BLOOD_BODY.max() * 0.8
    return sigma, body


class Blood:
    """The blood stage: the canvas, the paint pass and the composite pass."""

    def __init__(self, creature=BRACKEN):
        self.R, self.G, self.B, self.A = (np.zeros((SH, SW)) for _ in range(4))
        self.G += 99.0
        self.sigma_alt, self.body_alt = creature_optics(creature)

    def paint(self, dt, stamps, rain=None, wet_glass=0.0):
        """rain: the rain stage's levelled height at frame size, or None; wet_glass: its wetness."""
        R, G, A = self.R, self.G, self.A
        G = G + dt
        if rain is not None:
            level = sat((rain - BLOOD_RAIN_LOW) / (BLOOD_RAIN_HIGH - BLOOD_RAIN_LOW))
            shift = (BLOOD_RAIN_DRAG * level + BLOOD_RAIN_SAG * wet_glass) * dt * SH      # pixels: read from above
            R, G, A = (sample(a, PIX_X, PIX_Y - shift, wrap=False) for a in (R, G, A))
            R = np.maximum(0.0, R - level * BLOOD_RAIN_ERASE * dt)
        R = np.maximum(0.0, R - BLOOD_GONE_RATE * dt * smoothstep(0.0, 1.0, G - BLOOD_GONE_START - BLOOD_GONE_PER_THICK * R))
        B = np.zeros((SH, SW))
        for st in stamps:
            got = st.evaluate()
            if got is None:
                continue
            sl, m, live = got
            if m is not None:
                r, g, a = R[sl], G[sl], A[sl]
                A[sl] = np.where(m > 1e-4, (a * r + st.mix * m) / np.maximum(r + m, 1e-6), a)
                G[sl] = g * (1.0 - sat(m * BLOOD_AGE_RESET) * (m >= r * 0.6))
                R[sl] = np.maximum(r, m)
            if live is not None:
                B[sl] = np.maximum(B[sl], live)
                A[sl] = A[sl] + (st.mix - A[sl]) * sat(live * 4.0)
        self.R, self.G, self.B, self.A = R, G, B, A

    def composite(self, frame, rim, offset=(0.0, 0.0)):
        """frame: the picture the stage gets (the camera frame, or the rain stage's output). The canvas
        is read in helmet space: the screen position less the helmet's slide."""
        R, G, B, A = self.R, self.G, self.B, self.A
        if offset != (0.0, 0.0):
            R, G, B, A = (sample(a, PIX_X - offset[0], PIX_Y - offset[1], wrap=False) for a in (R, G, B, A))
        keep = 1.0 - rim
        th = np.maximum(R, B)
        live = (B > 0.001).astype(np.float64)
        wet = np.maximum((1.0 - smoothstep(BLOOD_WET_HOLD, BLOOD_WET_HOLD + BLOOD_WET_SPAN, G - BLOOD_WET_PER_THICK * R)) * (R > 0.001), live)
        dry = smoothstep(BLOOD_DRY_START, BLOOD_DRY_START + BLOOD_DRY_SPAN, G - BLOOD_DRY_PER_THICK * R) * (1.0 - live)

        # Gradient of the thickness over +-1.5 px (four more canvas reads), as today.
        p = np.pad(th, 2, mode="edge")
        gx = ((p[2:-2, 3:-1] + p[2:-2, 4:]) - (p[2:-2, 1:-3] + p[2:-2, :-4])) * 0.5
        gy = ((p[1:-3, 2:-2] + p[:-4, 2:-2]) - (p[3:-1, 2:-2] + p[4:, 2:-2])) * 0.5     # +y up the screen
        bend = np.clip(BLOOD_DISTORTION * wet * keep, 0.0, None)
        ox = np.clip(gx * bend, -BLOOD_DISTORTION, BLOOD_DISTORTION) * SH
        oy = np.clip(gy * bend, -BLOOD_DISTORTION, BLOOD_DISTORTION) * SH
        src = sample(frame, PIX_X + ox, PIX_Y - oy, wrap=False)

        mix = sat(A)[..., None]
        sigma = BLOOD_SIGMA + (self.sigma_alt - BLOOD_SIGMA) * mix + BLOOD_OVERLAP_DARK * 4.0 * mix * (1.0 - mix)
        body = BLOOD_BODY + (self.body_alt - BLOOD_BODY) * mix
        body = body * (1.0 + (BLOOD_DRY_BROWN * BLOOD_DRY_BODY - 1.0) * dry[..., None])
        slope = np.hypot(gx, gy)
        depth = th * BLOOD_DENSITY * (1.0 + BLOOD_DRY_DENSER * dry) * (1.0 + BLOOD_EDGE_DARK * sat(slope * 2.0))
        through = np.exp(-depth[..., None] * sigma)
        ambient = BLOOD_AMBIENT_FLOOR + BLOOD_AMBIENT_SCENE * (src @ LUMA)
        shown = (1.0 - np.exp(-th * BLOOD_BODY_K)) * (1.0 - BLOOD_BODY_DEEP * smoothstep(0.45, 1.0, th))
        colour = src * through + body * (ambient * shown)[..., None]

        nx, ny = -gx * BLOOD_NORMAL_GAIN, -gy * BLOOD_NORMAL_GAIN
        nz = 1.0 / np.sqrt(nx * nx + ny * ny + 1.0)
        ndh = sat((nx * BLOOD_HALFWAY[0] + ny * BLOOD_HALFWAY[1] + BLOOD_HALFWAY[2]) * nz)
        spec = ndh ** BLOOD_SPEC_POWER * BLOOD_SPEC_GAIN * wet * sat(th * 3.0) * (BLOOD_SPEC_FLOOR + src @ LUMA)
        colour = colour + spec[..., None]
        return frame + (colour - frame) * keep[..., None]


# Stamps: what the C# side hands the paint pass each frame.
class MapStamp:
    """A blood map arriving: its front moves from 0 to past 1 over `seconds`."""

    def __init__(self, tex, x, y, scale, rot, strength, seconds, mix=0.0, delay=0.0):
        self.tex, self.x, self.y, self.scale, self.rot, self.strength, self.seconds, self.mix = tex, x, y, scale, rot, strength, seconds, mix
        self.age = -delay
        self.front = 0.0

    def step(self, dt):
        self.age += dt
        t = min(1.0, max(0.0, self.age / self.seconds))
        self.front = (1.0 + BLOOD_FRONT_SOFT) * t ** 0.85
        return self.age < self.seconds + 2.0 * dt

    def evaluate(self):
        if self.age <= 0.0:
            return None
        half = self.scale * 0.7072 * SH
        cx, cy = self.x * SH, (1.0 - self.y) * SH
        x0, x1 = max(0, int(cx - half)), min(SW, int(cx + half) + 2)
        y0, y1 = max(0, int(cy - half)), min(SH, int(cy + half) + 2)
        if x1 <= x0 or y1 <= y0:
            return None
        sl = (slice(y0, y1), slice(x0, x1))
        dx, dy = AT_X[sl] - self.x, AT_Y[sl] - self.y
        c, s = math.cos(self.rot), math.sin(self.rot)
        lu, lv = (c * dx + s * dy) / self.scale + 0.5, (c * dy - s * dx) / self.scale + 0.5
        inside = (lu >= 0.0) & (lu <= 1.0) & (lv >= 0.0) & (lv <= 1.0)
        tex = self.tex.read(lu, lv, math.log2(max(self.tex.size / (self.scale * SH), 1.0)))
        m = tex[..., 0] * self.strength * smoothstep(0.0, BLOOD_FRONT_SOFT, self.front - tex[..., 1]) * inside
        return sl, m, None

    def start(self, i):
        """Run start point i of the map in frame space."""
        ax, ay, w = self.tex.starts[i]
        c, s = math.cos(self.rot), math.sin(self.rot)
        return self.x + (c * ax - s * ay) * self.scale, self.y + (s * ax + c * ay) * self.scale, w


def blood_dome(d, r):
    q = sat(1.0 - (d / np.maximum(r, 1e-9)) ** 2)
    return (BLOOD_DOME_FLOOR + (1.0 - BLOOD_DOME_FLOOR) * np.sqrt(q)) * sat((r - d) * SH + 0.5)


class CapsuleStamp:
    """A run's step: a thin capsule from where its head was to where it is (kept), and the bead at
    its head (live, redrawn every frame). No texture read."""

    def __init__(self, x0, y0, x1, y1, half, thick, bead=0.0, mix=0.0, bead_thick=0.95, flat=1.0):
        self.a, self.b, self.half, self.thick, self.bead, self.mix = (x0, y0), (x1, y1), half, thick, bead, mix
        self.bead_thick, self.flat = bead_thick, flat

    def evaluate(self):
        (x0, y0), (x1, y1) = self.a, self.b
        m = max(self.half, self.bead * 1.5 * max(1.0, self.flat)) + 2.0 / SH
        px0, px1 = max(0, int((min(x0, x1) - m) * SH)), min(SW, int((max(x0, x1) + m) * SH) + 2)
        py0, py1 = max(0, int((1.0 - max(y0, y1) - m) * SH)), min(SH, int((1.0 - min(y0, y1) + m) * SH) + 2)
        if px1 <= px0 or py1 <= py0:
            return None
        sl = (slice(py0, py1), slice(px0, px1))
        X, Y = AT_X[sl], AT_Y[sl]
        vx, vy = x1 - x0, y1 - y0
        s = sat(((X - x0) * vx + (Y - y0) * vy) / max(vx * vx + vy * vy, 1e-12))
        d = np.hypot(X - (x0 + vx * s), Y - (y0 + vy * s))
        kept = self.thick * blood_dome(d, self.half) if self.half > 0.0 else None
        live = None
        if self.bead > 0.0:
            # A bead: rounder below, drawn out above (a teardrop); `flat` widens it into a pool.
            ex, ey = (X - x1) / self.flat, (Y - y1)
            ey = np.where(ey > 0.0, ey / 1.45, ey)
            live = self.bead_thick * blood_dome(np.hypot(ex, ey), self.bead)
        return sl, kept, live


class PoolStamp(CapsuleStamp):
    """Blood that has come to rest: the bead is kept (written to the canvas), not live."""

    def evaluate(self):
        got = CapsuleStamp.evaluate(self)
        if got is None:
            return None
        sl, kept, live = got
        if live is not None:
            kept = live if kept is None else np.maximum(kept, live)
        return sl, kept, None


class BloodRun:
    """One run of blood down the glass: it sticks and slips, thins as it goes, stops in a bead, or
    collects on the chin piece's edge and creeps along it."""

    def __init__(self, x, y, mass, delay, mix, seed):
        self.x0, self.y0, self.x, self.y, self.mass, self.delay, self.mix, self.seed = x, y, x, y, mass, delay, mix, seed
        self.speed, self.edge, self.alive, self.started, self.px, self.py = 0.0, False, True, False, x, y

    def radius(self):
        return BLOOD_RUN_BEAD[0] + (BLOOD_RUN_BEAD[1] - BLOOD_RUN_BEAD[0]) * min(1.0, self.mass)

    def step(self, dt, glass, out):
        m = min(1.0, self.mass)
        self.px, self.py = self.x, self.y
        r = self.radius()
        if not self.edge:
            # Stick and slip: the run holds, lets go, holds again, by where it is on the glass.
            grip = 0.30 + 0.70 * (0.5 + 0.5 * lane_noise(self.seed + 31.0, self.y * 1.7))
            target = BLOOD_RUN_SPEED * m ** 0.7 * grip
            self.speed += (target - self.speed) * min(1.0, dt * BLOOD_RUN_RESPONSE)
            self.y -= self.speed * dt
            self.x = self.x0 + BLOOD_RUN_WOBBLE * lane_noise(self.seed, self.y) * min(1.0, (self.y0 - self.y) * 12.0)
            self.mass -= self.speed * dt * BLOOD_RUN_LOSS
            half = (BLOOD_RUN_HALF[0] + (BLOOD_RUN_HALF[1] - BLOOD_RUN_HALF[0]) * m) * (1.0 + 0.3 * lane_noise(self.seed + 7.0, self.y * 2.3))
            edge = glass.chin_at(self.x)
            if self.y - r * 0.4 <= edge:
                self.y = edge + r * 0.4
                self.edge = True
                out.append(PoolStamp(self.px, self.py, self.x, self.y, half, 0.3 + 0.3 * m, bead=r, mix=self.mix, flat=1.0 + 1.6 * m))
                return
            if self.y < -0.03:
                self.alive = False
                return
            if self.mass < BLOOD_RUN_STOP:
                self.alive = False
                out.append(PoolStamp(self.px, self.py, self.x, self.y, half, 0.3 + 0.3 * m, bead=r * 0.9, mix=self.mix))
                return
            out.append(CapsuleStamp(self.px, self.py, self.x, self.y, half, 0.3 + 0.3 * m, bead=r, mix=self.mix))
        else:
            # On the chin piece: creep down along its edge and leave a line of blood on it.
            e0, e1 = glass.chin_at(self.x - 0.01), glass.chin_at(self.x + 0.01)
            if e0 < 0.0 or e1 < 0.0:
                self.alive = False
                return
            slope = (e1 - e0) / 0.02
            self.speed += (-slope * BLOOD_EDGE_SPEED * 3.0 * m - self.speed) * min(1.0, dt * BLOOD_RUN_RESPONSE)
            self.x += self.speed * dt
            self.y = glass.chin_at(self.x) + r * 0.4
            self.mass -= (abs(self.speed) * BLOOD_RUN_LOSS * 2.5 + 0.05) * dt
            if self.mass < BLOOD_RUN_STOP * 0.6 or self.y < 0.0:
                self.alive = False
                out.append(PoolStamp(self.px, self.py, self.x, self.y, 0.0046, 0.8, bead=r, mix=self.mix, flat=1.8))
                return
            out.append(CapsuleStamp(self.px, self.py, self.x, self.y, 0.0050, 0.8, bead=r, mix=self.mix, flat=1.5))

    def finish(self, out):
        """Stop here: the run's last stamp writes its bead into the canvas as kept blood."""
        self.alive = False
        out.append(PoolStamp(self.x, self.y, self.x, self.y, 0.0, 0.0, bead=self.radius() * 0.9, mix=self.mix))


class BloodSim:
    """The C# side of the blood stage: events become map stamps and runs."""

    def __init__(self, glass, maps, seed=1):
        self.glass, self.maps, self.rng = glass, maps, np.random.default_rng(seed)
        self.stamps, self.runs = [], []

    def add_runs(self, stamp, count, strength, mix, delay=(0.1, 2.6)):
        starts = stamp.tex.starts
        for n, i in enumerate(sorted(range(len(starts)), key=lambda i: -starts[i][2])[:count]):
            x, y, w = stamp.start(i)
            # The first run is the fullest; the rest carry less and stop sooner.
            mass = strength * (0.5 + 0.5 * min(1.0, w)) * (1.15 if n == 0 else self.rng.uniform(0.15, 0.8))
            self.runs.append(BloodRun(x, y, min(1.3, mass), stamp.seconds + self.rng.uniform(*delay) * (0.3 if n == 0 else 1.0),
                                      mix, float(self.rng.uniform(0.0, 100.0))))

    def own_hit(self, strength, u, v, mix=0.0):
        """The player's own hit at (u, v). strength 0.35..1 as today (damage 0..50)."""
        rng = self.rng
        k = (strength - 0.35) / 0.65
        heavy = strength >= 0.9
        name = "impact-heavy" if heavy else ("impact-1", "impact-2")[int(rng.integers(2))]
        rot = rng.uniform(-0.17, 0.17) if heavy else rng.uniform(0.0, 2.0 * math.pi)
        st = MapStamp(self.maps[name], u * ASPECT, v, 0.26 + 0.36 * k, rot, 0.75 + 0.25 * k, 0.33, mix)
        self.stamps.append(st)
        self.add_runs(st, int(0.2 + 5.6 * k ** 1.3), 0.35 + 0.75 * k, mix)

    def spray(self, angle, near, u, v, mix=0.0, gib=True):
        """Blood thrown at the glass from outside. angle: the way it travels across the glass
        (radians, counter-clockwise from +u). near 0..1: 1 = arm's length, 0 = five metres."""
        rng, maps = self.rng, self.maps
        if not gib:
            self.stamps.append(MapStamp(maps["spray-fine"], u * ASPECT, v, 0.42 + 0.2 * near, angle + rng.uniform(-0.17, 0.17), 0.8, 0.12, mix))
        elif near > 0.66:
            st = MapStamp(maps["spray-heavy"], u * ASPECT, v, 0.85 + 0.10 * near, angle + rng.uniform(-0.1, 0.1), 1.0, 0.20, mix)
            self.stamps.append(st)
            self.add_runs(st, 7, 0.8 + 0.3 * near, mix, delay=(0.25, 1.8))
            c, s = math.cos(angle), math.sin(angle)
            self.stamps.append(MapStamp(maps["spray-mixed"], u * ASPECT + c * 0.42, v + s * 0.42 + rng.uniform(-0.08, 0.08), 0.8,
                                        angle + rng.uniform(-0.3, 0.3), 0.9, 0.16, mix, delay=0.05))
            self.stamps.append(MapStamp(maps["spray-fine"], u * ASPECT + c * 0.80, v + s * 0.80 + rng.uniform(-0.08, 0.08), 0.85,
                                        angle + rng.uniform(-0.3, 0.3), 0.9, 0.16, mix, delay=0.10))
        elif near > 0.33:
            st = MapStamp(maps["spray-mixed"], u * ASPECT, v, 0.7 + 0.5 * near, angle + rng.uniform(-0.15, 0.15), 0.95, 0.17, mix)
            self.stamps.append(st)
            self.add_runs(st, 3, 0.6, mix, delay=(0.3, 1.6))
        else:
            self.stamps.append(MapStamp(maps["spray-fine"], u * ASPECT, v, 0.62 + 0.4 * near, angle + rng.uniform(-0.15, 0.15), 0.9, 0.14, mix))

    def step(self, dt):
        """Advance by dt; returns this frame's stamps for the paint pass: never more than
        BLOOD_MAX_STAMPS. A map that is arriving and a run that is moving keep their slots. A run that
        is due waits for a free slot. A map that is due and finds none ends the lightest moving run:
        that run's last stamp, this frame, writes its bead into the canvas, and the map begins on the
        next frame."""
        out = []
        moving = [r for r in self.runs if r.alive and r.started]
        room = BLOOD_MAX_STAMPS - len(moving) - sum(1 for s in self.stamps if s.age > 0.0)
        ended, kept = [], []
        for s in self.stamps:
            if s.age > 0.0:
                if s.step(dt):
                    kept.append(s)
            elif s.age + dt <= 0.0:
                s.age += dt
                kept.append(s)
            elif room > 0:
                room -= 1
                if s.step(dt):
                    kept.append(s)
            else:
                rest = [r for r in moving if r not in ended]
                if rest:
                    ended.append(min(rest, key=lambda r: r.mass))
                kept.append(s)
        self.stamps = kept
        out.extend(s for s in kept if s.age > 0.0)
        for run in self.runs:
            if not run.alive:
                continue
            if run in ended:
                run.finish(out)
                continue
            if not run.started:
                if run.delay > 0.0:
                    run.delay -= dt
                    continue
                if room <= 0:
                    continue
                room -= 1
                run.started = True
            run.step(dt, self.glass, out)
        live = [r for r in self.runs if r.alive]
        for i, a in enumerate(live):            # a faster run that catches another takes it up
            for b in live[i + 1:]:
                if a.alive and b.alive and a.delay <= 0.0 and b.delay <= 0.0 and a.edge == b.edge:
                    if math.hypot(a.x - b.x, a.y - b.y) < BLOOD_MERGE * max(a.radius(), b.radius()):
                        lead, tail = (a, b) if (a.y < b.y) else (b, a)
                        lead.mass = min(1.4, lead.mass + tail.mass)
                        lead.mix = (lead.mix + tail.mix) * 0.5 if lead.mix != tail.mix else lead.mix
                        tail.alive = False
        self.runs = live
        return out


class Drop:
    __slots__ = ("x", "y", "r", "age", "state", "hold", "speed", "seed", "px", "py", "dx", "dy", "crit", "gone",
                 "next", "edge", "let_go")

    def __init__(self, x, y, r, seed, state="rest"):
        self.x, self.y, self.r, self.seed, self.state = x, y, r, seed, state
        self.age, self.hold, self.speed, self.px, self.py, self.dx, self.dy = 0.0, 0.0, 0.0, x, y, 0.0, -1.0
        self.crit, self.gone, self.next, self.edge, self.let_go = DROP_R_CRIT, 0.0, 0.03, False, 0.0


class Rain:
    """The rain stage: the drop rule (the C# side), the height passes and the composite pass."""

    def __init__(self, glass, root, seed=1882):
        self.glass, self.rng = glass, np.random.default_rng(seed)
        self.drops = []
        self.trail = np.zeros((HALF_H, HALF_W))
        self.time, self.carry, self.wet, self.dry, self.brow_in, self.wind = 0.0, 0.0, 0.0, 0.0, 1.0, 0.0
        # The bead tile through mips, as a trilinear read at this size, laid over the view at rest.
        a = load_raw(root, "rain", "beads")
        n = a.shape[0]
        tile = np.stack([a[..., 0] * 2.0 - 1.0, a[..., 1] * 2.0 - 1.0, a[..., 2]], axis=-1)
        f = min(1.0, max(0.0, math.log2(n / (RAIN_TILE_SPAN * SH))))
        levels = (tile, tile.reshape(n // 2, 2, n // 2, 2, 3).mean(axis=(1, 3)))
        u, v = AT_X / RAIN_TILE_SPAN, AT_Y / RAIN_TILE_SPAN
        self.tile = sum(sample(lv, u * lv.shape[1] - 0.5, -v * lv.shape[0] - 0.5, wrap=True) * w for lv, w in zip(levels, (1.0 - f, f)))
        # The wetness is uneven over the glass (in the shader: a few sines of the helmet-space position, no read).
        patch = gauss(np.random.default_rng(7).random((SH, SW)), 0.09 * SH)
        self.patch = (patch - patch.min()) / (patch.max() - patch.min())

    # The C# side
    def resting(self):
        return [d for d in self.drops if d.state != "run"]

    def runners(self):
        return [d for d in self.drops if d.state == "run"]

    def step(self, dt, weather=RAIN_LIGHT, look=RAIN_LOOK_FLOOR):
        """weather: RAIN_LIGHT, RAIN_STORM, or None under a roof. look: 0.35 looking level .. 1 looking up."""
        rng = self.rng
        self.time += dt
        raining = weather is not None
        if raining:
            self.wind = weather["wind"] + weather["gust"] * math.sin(self.time * 0.9) * math.sin(self.time * 0.37 + 1.0)
            target = weather["wet"] * min(1.0, 0.6 + 0.4 * look / RAIN_LOOK_FLOOR * 0.5)
            self.wet = min(target, self.wet + weather["wet_rise"] * dt) if self.wet < target else max(target, self.wet - RAIN_WET_FALL * dt)
            self.dry = max(0.0, self.dry - weather["wet_rise"] * dt)     # beads come back as fast as glass wets
        else:
            self.dry = min(1.0, self.dry + dt / RAIN_DRY_S)
            if self.dry >= 1.0:                                           # the glass is dry: it starts over
                self.wet, self.dry = 0.0, 0.0
        gx, gy = math.sin(self.wind), -math.cos(self.wind)
        stamps = []

        # Landings.
        if raining:
            self.carry += weather["rate"] * look / RAIN_LOOK_FLOOR * dt
            while self.carry >= 1.0:
                self.carry -= 1.0
                if len(self.resting()) >= DROP_RESTING_CAP:
                    continue
                r = min(DROP_R_MAX, DROP_R_MIN * (1.0 - rng.random()) ** (-1.0 / DROP_R_SHAPE)) * weather["size"]
                x, y = rng.uniform(0.0, ASPECT), rng.uniform(0.0, 1.0)
                if weather["streak"] > 0.0 and r > 0.009:
                    length = rng.uniform(*DROP_STREAK_LEN) * weather["streak"]
                    stamps.append((x - gx * length, y - gy * length, x, y, DROP_TRAIL_SHARE * r, DROP_STREAK_HEIGHT))
                onto = self.touching(x, y, r)
                if onto is not None:                    # it lands on a drop: they are one drop now
                    onto.r = min(DROP_R_CAP, (onto.r ** 3 + r ** 3) ** (1.0 / 3.0))
                    onto.age = min(onto.age, DROP_LAND_S * 0.5)
                    continue
                d = Drop(x, y, r, float(rng.uniform(0.0, 100.0)))
                d.crit = DROP_R_CRIT * rng.uniform(0.9, 1.2)
                d.hold = rng.uniform(*DROP_HOLD)
                self.drops.append(d)
            # Water gathers on the brow's edge and lets go.
            self.brow_in -= dt
            if self.brow_in <= 0.0:
                self.brow_in = rng.exponential(weather["brow"])
                x = rng.uniform(0.12, 0.88) * ASPECT
                edge = self.glass.brow_at(x)
                if edge > 0.0:
                    d = Drop(x, edge - 0.004, 0.006, float(rng.uniform(0.0, 100.0)), "hang")
                    d.let_go = rng.uniform(*DROP_HANG_LET_GO)
                    d.age = DROP_LAND_S
                    self.drops.append(d)

        evap = DROP_EVAP_WET if raining else DROP_EVAP_DRY
        for d in list(self.drops):
            if d not in self.drops:                     # a run took it up earlier in this step
                continue
            d.age += dt
            if d.state == "hang":
                d.r += DROP_HANG_GROW * dt * (1.0 if raining else 0.0)
                d.y = self.glass.brow_at(d.x) - d.r * 0.55
                if not raining:
                    d.r -= evap * dt
                if d.r >= d.let_go:
                    d.state, d.speed = "run", DROP_RUN_MIN
                elif d.r < DROP_R_GONE:
                    self.drops.remove(d)
            elif d.state == "rest":
                d.r -= evap * dt
                if d.r < DROP_R_GONE:
                    self.drops.remove(d)
                    continue
                if d.edge:
                    if d.r > DROP_EDGE_SLIDE_R:        # too much water on the chin's edge: it slides off along it
                        e0, e1 = self.glass.chin_at(d.x - 0.01), self.glass.chin_at(d.x + 0.01)
                        if e0 < 0.0 or e1 < 0.0:
                            self.drops.remove(d)
                            continue
                        d.x += (-1.0 if e1 > e0 else 1.0) * DROP_EDGE_SLIDE * dt
                        d.y = self.glass.chin_at(d.x) + d.r * 0.4
                elif d.r > d.crit:
                    d.hold -= dt
                    if d.hold <= 0.0 and len(self.runners()) < DROP_RUNNER_CAP:
                        d.state, d.speed = "run", DROP_RUN_MIN
            else:
                self.run(d, dt, gx, gy, weather["vmax"] if raining else 0.85, stamps)

        self.trail *= math.exp(-dt / DROP_TRAIL_DECAY)
        for fx, fy, tx, ty, r, height in stamps:
            self.capsule(fx, fy, tx, ty, r, height)

    def touching(self, x, y, r, skip=None):
        for o in self.drops:
            if o is not skip and o.state != "run":
                reach = (o.r + r) * DROP_MERGE_REACH
                if (o.x - x) ** 2 + (o.y - y) ** 2 < reach * reach:
                    return o
        return None

    def run(self, d, dt, gx, gy, vmax, stamps):
        rng = self.rng
        grip = 0.35 + 0.65 * (0.5 + 0.5 * lane_noise(d.seed, d.gone * 0.65))            # stick and slip
        target = min(vmax, max(DROP_RUN_MIN, DROP_RUN_BASE + DROP_RUN_PER_R * (d.r - 0.012))) * grip
        d.speed += (target - d.speed) * min(1.0, dt * DROP_RUN_RESPONSE)
        stray = DROP_RUN_STRAY * lane_noise(d.seed + 5.0, d.gone * 0.5)
        vx, vy = gx * d.speed - gy * stray * d.speed, gy * d.speed + gx * stray * d.speed
        d.px, d.py = d.x, d.y
        d.x += vx * dt
        d.y += vy * dt
        step = math.hypot(vx, vy) * dt
        d.dx, d.dy = (vx * dt / step, vy * dt / step) if step > 1e-9 else (gx, gy)
        d.gone += step
        d.r -= DROP_RUN_SHED * step
        stamps.append((d.px, d.py, d.x, d.y, DROP_TRAIL_SHARE * d.r, DROP_TRAIL_HEIGHT))
        o = self.touching(d.x, d.y, d.r, skip=d)
        while o is not None:                            # it takes up what it meets, and shifts toward it
            share = o.r ** 3 / (o.r ** 3 + d.r ** 3)
            d.x += (o.x - d.x) * share
            d.r = min(DROP_R_CAP, (o.r ** 3 + d.r ** 3) ** (1.0 / 3.0))
            self.drops.remove(o)
            o = self.touching(d.x, d.y, d.r, skip=d)
        d.next -= step
        if d.next <= 0.0:
            d.next = rng.uniform(*DROP_RESIDUE_GAP)
            if rng.random() < DROP_RESIDUE_CHANCE and len(self.resting()) < DROP_RESTING_CAP:
                res = Drop(d.px + rng.uniform(-0.3, 0.3) * d.r, d.py, rng.uniform(*DROP_RESIDUE_R), float(rng.uniform(0.0, 100.0)))
                res.age, res.crit = DROP_LAND_S, 1.0
                self.drops.append(res)
        chin = self.glass.chin_at(d.x)
        if chin >= 0.0 and d.y - d.r * 0.4 <= chin:     # it meets the chin piece: it sits on its edge
            d.y, d.state, d.edge, d.crit, d.speed = chin + d.r * 0.4, "rest", True, 1.0, 0.0
        elif d.y < -0.05 or d.x < -0.05 or d.x > ASPECT + 0.05:
            self.drops.remove(d)
        elif d.r < DROP_RUN_STOP:
            d.state, d.crit, d.speed = "rest", 1.0, 0.0

    # The height passes
    def capsule(self, fx, fy, tx, ty, r, height):
        ax, ay, bx, by, rp = fx * HALF_H, (1.0 - fy) * HALF_H, tx * HALF_H, (1.0 - ty) * HALF_H, max(r * HALF_H, 0.6)
        x0, x1 = int(max(0, min(ax, bx) - rp - 1)), int(min(HALF_W, max(ax, bx) + rp + 2))
        y0, y1 = int(max(0, min(ay, by) - rp - 1)), int(min(HALF_H, max(ay, by) + rp + 2))
        if x1 <= x0 or y1 <= y0:
            return
        xs, ys = HALF_X[y0:y1, x0:x1] + 0.5, HALF_Y[y0:y1, x0:x1] + 0.5
        vx, vy = bx - ax, by - ay
        s = np.clip(((xs - ax) * vx + (ys - ay) * vy) / max(vx * vx + vy * vy, 1e-9), 0.0, 1.0)
        d2 = ((xs - ax - vx * s) ** 2 + (ys - ay - vy * s) ** 2) / (rp * rp)
        self.trail[y0:y1, x0:x1] = np.maximum(self.trail[y0:y1, x0:x1], height * np.sqrt(np.clip(1.0 - d2, 0.0, 1.0)))

    def height(self):
        """The levelled height (half size, helmet space)."""
        h = np.zeros((HALF_H, HALF_W))
        for d in self.drops:
            land = min(1.0, d.age / DROP_LAND_S)
            r = d.r * (1.0 + DROP_LAND_SPREAD * (1.0 - land)) * HALF_H
            # The dome's height goes with its radius, so every drop has about the same slope (and so the
            # same bend and no crushed, speckled view in the small ones).
            peak = min(1.0, max(0.0, d.r / RAIN_PEAK_R)) * (0.5 + 0.5 * land)
            running = d.state == "run"
            ax, ay = (d.dx, -d.dy) if running else (0.0, 1.0)          # the way it points, pixel space (y down)
            tail = 1.0 + 1.4 * d.speed if running else 1.0
            cx, cy = d.x * HALF_H, (1.0 - d.y) * HALF_H
            m = r * tail * 1.25 + 2
            x0, x1 = int(max(0, cx - m)), int(min(HALF_W, cx + m + 1))
            y0, y1 = int(max(0, cy - m)), int(min(HALF_H, cy + m + 1))
            if x1 <= x0 or y1 <= y0:
                continue
            xs, ys = HALF_X[y0:y1, x0:x1] + 0.5 - cx, HALF_Y[y0:y1, x0:x1] + 0.5 - cy
            along, across = xs * ax + ys * ay, -xs * ay + ys * ax
            along = np.where(along < 0.0, along / tail, along)           # drawn out behind
            angle = np.arctan2(across, along)
            # Not a disc: two slow lobes, by the drop's own seed, and a fuller lower half.
            rr = r * (1.0 + 0.10 * np.cos(2.0 * angle + d.seed) + 0.06 * np.cos(3.0 * angle + d.seed * 1.7)
                      + (0.0 if running else 0.07) * np.cos(angle))
            q = np.clip(1.0 - (along * along + across * across) / (rr * rr), 0.0, 1.0)
            h[y0:y1, x0:x1] = np.maximum(h[y0:y1, x0:x1], peak * np.sqrt(q))
        h = gauss(np.maximum(h, self.trail), RAIN_BLUR_SIGMA)
        return np.where(h <= RAIN_IN_BLACK, 0.0,
                        RAIN_OUT_BLACK + sat((h - RAIN_IN_BLACK) / (1.0 - RAIN_IN_BLACK)) * (RAIN_OUT_WHITE - RAIN_OUT_BLACK))

    def level(self):
        """The height at frame size, helmet space: what the blood paint pass reads."""
        return sample(self.height(), (PIX_X + 0.5) * HALF_W / SW - 0.5, (PIX_Y + 0.5) * HALF_H / SH - 0.5, wrap=False)

    # The composite pass
    def composite(self, frame, rim, offset=(0.0, 0.0), level=None):
        h = self.level() if level is None else level
        tile, patch = self.tile, self.patch
        if offset != (0.0, 0.0):
            h, tile, patch = (sample(a, PIX_X - offset[0], PIX_Y - offset[1], wrap=False) for a in (h, tile, patch))
        # Large drops: the slope of the height, central differences two frame pixels apart (as today).
        p = np.pad(h, 2, mode="edge")
        gx = (p[2:-2, 4:] - p[2:-2, :-4]) * 0.5
        gy = (p[:-4, 2:-2] - p[4:, 2:-2]) * 0.5
        nx, ny = -gx * RAIN_NORMAL_SCALE, -gy * RAIN_NORMAL_SCALE
        inv = 1.0 / np.sqrt(nx * nx + ny * ny + 1.0)
        nx, ny = nx * inv, ny * inv
        # Fine beads: the tile, where the glass is wet enough for that bead and no larger water has wiped it.
        wet = self.wet * (0.65 + 0.7 * patch)
        there = (smoothstep(-0.03, 0.03, wet - tile[..., 2]) * smoothstep(-0.03, 0.03, tile[..., 2] - self.dry * 1.03)
                 * (tile[..., 2] < 0.985))
        there = there * (1.0 - sat(h * RAIN_WIPE))
        mx, my = tile[..., 0] * there, tile[..., 1] * there
        # A drop bends the view in step with its height: a small low drop reads about its own radius away,
        # not several (which shows as speckle over busy ground), and the bend is nil at the contact line.
        grip = sat(h / RAIN_BEND_FULL)
        bx, by = nx * grip + mx * RAIN_TILE_BEND, ny * grip + my * RAIN_TILE_BEND
        # A bead never shows the helmet: where its bent read would land on the rim, the bend turns round
        # and reads the scene on the other side. One rim read at the bent position, then one frame read.
        ox, oy = -bx * RAIN_DISTORTION * SH, by * RAIN_DISTORTION * SH
        turn = 1.0 - 2.0 * sample(rim, PIX_X + ox, PIX_Y + oy, wrap=False)
        refracted = sample(frame, PIX_X + ox * turn, PIX_Y + oy * turn, wrap=False)
        # Light: a dark ring where the surface turns steep, and a small glint toward the key light. A large
        # drop's slope in the height target is shallow next to a tile bead's, so it is lit steeper.
        sx, sy = nx * RAIN_LIGHT_GAIN + mx, ny * RAIN_LIGHT_GAIN + my
        long = np.hypot(sx, sy)
        steep = np.minimum(long, 0.999)
        sx, sy = sx * steep / np.maximum(long, 1e-9), sy * steep / np.maximum(long, 1e-9)
        sz = np.sqrt(1.0 - steep * steep)
        ring = smoothstep(RAIN_RING_FROM, RAIN_RING_TO, steep) * RAIN_RING_DARK * (1.0 - (1.0 - RAIN_TILE_RING) * there)
        lum = refracted @ LUMA
        glint = sat(sx * RAIN_KEY[0] + sy * RAIN_KEY[1] + sz * RAIN_KEY[2]) ** RAIN_GLINT_POWER * RAIN_GLINT * (RAIN_GLINT_FLOOR + sat(lum * RAIN_GLINT_LUM))
        water = np.maximum(sat(h * 16.0), there)
        rain = refracted * (1.0 - ring)[..., None] + (glint * sat(steep * 6.0))[..., None]
        return frame + (rain - frame) * (water * (1.0 - rim))[..., None]


def fog_over(visor, still, st):
    """The fog stage drawn over `still` at rest. The fog stage's input is the blood stage's output, so
    its blur levels and glow come from that picture."""
    kept = visor.still, visor.glow, visor.levels
    luma = still @ LUMA
    visor.still = still
    visor.glow = gauss(still * (np.clip(luma - GLOW_THRESHOLD, 0.0, None) / np.maximum(luma, 1e-4))[..., None], 0.031 * SH)
    visor.levels = [(gauss(still, sigma * SH), 0.0) for sigma in (0.0031, 0.010, 0.031)]
    picture = visor.draw(st)
    visor.still, visor.glow, visor.levels = kept
    return picture


def measure_v4(root):
    total = 0
    for group, name in [("blood", name) for name in V4_BLOOD] + [("rain", "beads")]:
        path = os.path.join(root, "visor", group, name + ".png")
        with open(path, "rb") as f:
            data = f.read()
        w, h, depth, colour = struct.unpack(">IIBB", data[16:26])
        total += len(data)
        print("MEASURE file %s/%s.png %dx%d depth %d colour-type %d bytes %d sha256 %s" % (
            group, name, w, h, depth, colour, len(data), hashlib.sha256(data).hexdigest()))
        a = np.asarray(Image.open(path).convert("RGB"))
        if group == "blood":
            t, o = a[..., 0], a[..., 1]
            ys, xs = np.nonzero(t)
            print("MEASURE blood blood/%s blood on %.1f%% of the map, thicker than half on %.1f%%; thickest %d; order on "
                  "the blood %d..%d; blue max %d; empty border %d texels; run start points %d" % (
                      name, 100.0 * (t > 5).mean(), 100.0 * (t > 127).mean(), t.max(), o[t > 5].min(), o[t > 5].max(),
                      a[..., 2].max(), min(xs.min(), ys.min(), w - 1 - xs.max(), h - 1 - ys.max()), len(BLOOD_RUN_STARTS[name])))
        else:
            x, y = a[..., 0] / 255.0 * 2.0 - 1.0, a[..., 1] / 255.0 * 2.0 - 1.0
            dry = (a == np.array([128, 128, 255])).all(axis=-1)
            print("MEASURE beads rain/beads dry glass (128, 128, 255) on %.1f%% of the tile; steepest slope %.3f; "
                  "threshold on the beads %d..%d; seam (step across the tile edge over the step inside) x %.2f y %.2f" % (
                      100.0 * dry.mean(), np.hypot(x, y).max(), a[..., 2][~dry].min(), a[..., 2][~dry].max(), seam(x), seam(y)))
    print("MEASURE total bytes of the seven v4 maps %d" % total)


def maps_sheet_v4(root, out):
    """The six blood maps (thickness over arrival order) and the bead tile (slope over threshold)."""
    cell, lab = 256, 24
    im = Image.new("RGB", (cell * 7, 2 * cell + lab), (0, 0, 0))
    d = ImageDraw.Draw(im)
    for i, (group, name) in enumerate([("blood", name) for name in V4_BLOOD] + [("rain", "beads")]):
        a = np.asarray(Image.open(os.path.join(root, "visor", group, name + ".png")).convert("RGB"))
        upper, lower = (a[..., 0], a[..., 1]) if group == "blood" else (a, a[..., 2])
        for row, part in enumerate((upper, lower)):
            im.paste(Image.fromarray(part).convert("RGB").resize((cell, cell), Image.LANCZOS), (i * cell, lab + row * cell))
        d.text((i * cell + 6, 4), "%s/%s: %s" % (group, name, "R over G" if group == "blood" else "RGB over B"),
               fill=(255, 210, 110), font=font(14))
    path = os.path.join(out, "visor-v4-maps.png")
    im.save(path)
    print("PREVIEW", path)


def caption(time, steps):
    """steps: (from time, text), ascending. The text of the last step that has started."""
    text = steps[0][1]
    for start, t in steps:
        if time >= start:
            text = t
    return text


def advance(seconds, sim, blood, rain=None, weather=None):
    """Run the blood stage (and the rain stage under it) for `seconds`; returns the rain height."""
    dt, level = 1.0 / CLIP_FPS, None
    for _ in range(int(round(seconds * CLIP_FPS))):
        if rain is not None:
            rain.step(dt, weather, RAIN_LOOK_FLOOR)
            level = rain.level()
        for _ in range(2):
            blood.paint(dt / 2, sim.step(dt / 2), rain=level, wet_glass=rain.wet if rain is not None else 0.0)
    return level


def stills_v4(glass, maps, root, out):
    """One sheet of eight stills at a third of the window."""
    dt = 1.0 / CLIP_FPS
    frame, rim = glass.frame()
    shots = []

    sim, blood = BloodSim(glass, maps, 1), Blood()
    sim.own_hit(1.0, 0.46, 0.60)
    for seconds, text in ((0.4, "heavy hit, 0.4 s: spreading from the point it landed on"), (2.1, "heavy hit, 2.5 s: wet, the runs under way"),
                          (5.5, "heavy hit, 8.0 s: drying from the thin edges, wearing away")):
        advance(seconds, sim, blood)
        shots.append((text, blood.composite(frame, rim)))

    sim, blood = BloodSim(glass, maps, 8), Blood()
    sim.spray(math.pi / 2 + 0.25, 0.5, 0.50, 0.42, mix=1.0)
    advance(2.0, sim, blood)
    shots.append(("creature blood (the Bracken's colour), 2.0 s", blood.composite(frame, rim)))

    rain = Rain(glass, root)
    for _ in range(10 * CLIP_FPS):
        rain.step(dt, RAIN_LIGHT, RAIN_LOOK_FLOOR)
    shots.append(("light rain, looking level, after 10 s", rain.composite(frame, rim)))

    rain, sim, blood = Rain(glass, root), BloodSim(glass, maps, 1), Blood()
    for _ in range(10 * CLIP_FPS):
        rain.step(dt, RAIN_STORM, RAIN_LOOK_FLOOR)
    shots.append(("storm, looking level, after 10 s", rain.composite(frame, rim)))
    sim.own_hit(1.0, 0.46, 0.60)
    level = advance(2.5, sim, blood, rain, RAIN_STORM)
    both = blood.composite(rain.composite(frame, rim, level=level), rim)
    shots.append(("a heavy hit in the storm, 2.5 s: rain first, blood over it", both))
    shots.append(("the same under weather fog: the fog stage draws last",
                  fog_over(glass.visor, both, Visor.state(time=3.0, haze=0.60, arrive=0.60 * 1.5))))

    cols, w, h, lab = 4, CLIP_W // 3, CLIP_H // 3, 24
    sheet = Image.new("RGB", (cols * w, 2 * (h + lab) + lab), (0, 0, 0))
    d = ImageDraw.Draw(sheet)
    for i, (text, picture) in enumerate(shots):
        x, y = (i % cols) * w, (i // cols) * (h + lab)
        sheet.paste(window(picture).resize((w, h), Image.LANCZOS), (x, y))
        d.text((x + 6, y + h + 3), text, fill=(235, 235, 235), font=font(15))
    d.text((6, 2 * (h + lab) + 3), MOCK_V4, fill=(255, 210, 110), font=font(15))
    path = os.path.join(out, "visor-v4-stills.png")
    sheet.save(path)
    print("PREVIEW", path)


def clip_blood(glass, maps, root, out):
    clip = Clip(os.path.join(out, "visor-v4-blood.mp4"), MOCK_V4)
    frame, rim = glass.frame()
    sim, blood = BloodSim(glass, maps, 1), Blood()
    steps = ((0.0, "Clear glass."),
             (0.8, "A heavy hit on the player: the blood lands at a point and spreads over a third of a second."),
             (1.4, "The thick lower parts let go and run. A run slows as it thins and stops in a bead, or collects on the chin piece's edge."),
             (5.0, "It dries from the thin edges inward and darkens."),
             (7.5, "Creature blood in the creature's own colour, thrown from below: the same drops, smears and runs."),
             (10.5, "Dry blood wears away, thin parts first."))
    events = [(0.8, lambda: sim.own_hit(1.0, 0.46, 0.60)), (7.5, lambda: sim.spray(math.pi / 2 + 0.25, 0.5, 0.50, 0.42, mix=1.0))]
    dt = 1.0 / CLIP_FPS
    for k in range(14 * CLIP_FPS):
        time = k * dt
        while events and events[0][0] < time + dt:
            events.pop(0)[1]()
        advance(dt, sim, blood)
        clip.add(blood.composite(frame, rim), caption(time, steps))
    clip.close()


def clip_rain(glass, maps, root, out):
    clip = Clip(os.path.join(out, "visor-v4-rain.mp4"), MOCK_V4)
    frame, rim = glass.frame()
    rain = Rain(glass, root)
    steps = ((0.0, "Light rain, looking level. Fine beads sit on the wet glass; larger drops land, grow, let go and run.", RAIN_LIGHT, RAIN_LOOK_FLOOR),
             (5.0, "A storm, looking level: larger drops that arrive along the wind. A run takes up the beads in its path.", RAIN_STORM, RAIN_LOOK_FLOOR),
             (9.0, "The storm, looking up into it: about three times as many drops land.", RAIN_STORM, 1.0),
             (11.0, "Under a roof: nothing new lands. Small beads dry first, the large drops last.", None, RAIN_LOOK_FLOOR))
    dt = 1.0 / CLIP_FPS
    for _ in range(8 * CLIP_FPS):           # the clip opens on glass that has been out in the rain a while
        rain.step(dt, RAIN_LIGHT, RAIN_LOOK_FLOOR)
    for k in range(15 * CLIP_FPS):
        now = [s for s in steps if k * dt >= s[0]][-1]
        rain.step(dt, now[2], now[3])
        clip.add(rain.composite(frame, rim), now[1])
    clip.close()


def clip_both(glass, maps, root, out):
    """Faked fast turns with rain and blood on the glass: with the helmet transform, then without."""
    clip = Clip(os.path.join(out, "visor-v4-both.mp4"), MOCK_V4)
    rain, sim, blood = Rain(glass, root), BloodSim(glass, maps, 1), Blood()
    dt = 1.0 / CLIP_FPS
    for k in range(-8 * CLIP_FPS, 12 * CLIP_FPS):       # rain for a while, and a hit two seconds before the clip opens
        time = k * dt
        if k == -2 * CLIP_FPS:
            sim.own_hit(1.0, 0.50, 0.58)
        if k == int(5.4 * CLIP_FPS):        # a second hit, so there is blood on the glass in the second half too
            sim.own_hit(0.8, 0.56, 0.50)
        level = advance(dt, sim, blood, rain, RAIN_LIGHT)
        if k < 0:
            continue
        follow = time < 6.0
        offset = slide(time)
        frame, rim = glass.frame(offset)
        on_glass = offset if follow else (0.0, 0.0)
        clip.add(blood.composite(rain.composite(frame, rim, on_glass, level), rim, on_glass),
                 "Faked fast turns, the helmet slid up to 3% of the picture height. " + (
                     "Rain and blood slide with the helmet. The world stays." if follow else
                     "WITHOUT the helmet transform: rain and blood stay on the screen and slip against the helmet's edge."))
    clip.close()


V4_CLIPS = (("blood", clip_blood), ("rain", clip_rain), ("both", clip_both))


def preview_v4(root, out, pictures, background, only):
    measure_v4(root)
    maps_sheet_v4(root, out)
    if not pictures:
        return
    glass = Glass(root, background)
    maps = {name: BloodMap(root, name) for name in V4_BLOOD}
    stills_v4(glass, maps, root, out)
    for name, clip in V4_CLIPS:
        if only is None or name in only:
            clip(glass, maps, root, out)


# ----------------------------------------------------------------------------------------------
# v5 (#1882 R6-CT): cracks and frost on the glass, composited the way their stages are to work
#
# A stand-in for the crack stage (one draw: two maps and one growth front), for the C# side that feeds
# it, and for the frost, which is part of the fog composite (FrostVisor adds one read of the frost map
# to Visor.draw). Everything on the glass is in helmet space. The stages draw rain, then cracks, then
# blood, then fog with its frost. The numbers are the ones behind the clips Lawson reviewed; when the
# stages' own numbers move, change them here and the preview follows. Lengths are in frame heights,
# times in seconds.

V5_FILES = (("crack", "web"), ("crack", "plates"), ("fog", "frost-crystals"))
MOCK_V5 = "Python mock of the crack stage's and the frost's rules over a still picture, not the game."

# The crack maps as author-visor.py prints them (VISOR_CRACK): both cover CRACK_MARGIN times the view
# round its centre, web's R reaches CRACK_DMAX, and the impact is at CRACK_IMPACT (helmet uv, v up).
CRACK_MARGIN, CRACK_DMAX, CRACK_IMPACT = 1.2, 0.020, (0.70, 0.655)
# The crack stage. The front runs 0..3: level 1 is 0..1, level 2 is 1..2, the break 2..3.
CRACK_ARRIVE_SOFT = 0.035           # a crack point fades in over this much of the front's travel
CRACK_CORE_HALF = 0.00154           # half width of the crack line on the helmet (0.8 px of the 520 px stage at helmet scale 1)
CRACK_CORE_PIXELS = 0.80            # and never thinner than this many pixels, however small the helmet is drawn
CRACK_HALO_LEN, CRACK_HALO_GAIN = 0.0030, 0.22      # the soft light beside the line (the glass is out of focus this close)
CRACK_LINE_DARK = 0.62              # a crack blocks this much of the view behind its line
CRACK_LINE_BASE, CRACK_LINE_GLINT, CRACK_WEB_BASE = 0.08, 3.0, 0.55    # light a crack gives back: always; where its face meets the key light; where plates are free
CRACK_GLINT_POWER, CRACK_TWIST, CRACK_TWIST_FREQ, CRACK_KEY_TURN = 2.2, 2.4, (19.0, 13.0), 3.0     # the face turns along the crack, so the glint breaks into runs that move with the key light
CRACK_LINE_BEND, CRACK_LINE_BEND_REACH = 0.0030, 0.0030                # the view bends beside a crack: how far, how wide
CRACK_PLATE_BEND = 0.0085           # a freed plate shifts the view behind it by tilt x this
CRACK_PLATE_SOFT = 0.06             # front travel over which a freed plate takes its tilt
CRACK_FACET_GAIN, CRACK_FACET_POWER, CRACK_FACET_SLOPE = 0.22, 14.0, 1.6   # a plate turned toward the key light is lit a little
CRACK_PLATE_HAZE = 0.10             # a tilted plate passes this much less of the view per unit tilt
CRACK_TIP_FROM, CRACK_TIP_TO, CRACK_TIP_GAIN, CRACK_TIP_LEN = 0.012, 0.11, 2.2, 0.0028     # the running tip: front travel behind the front, gain, reach
CRACK_FLASH_LINE, CRACK_FLASH_LEN, CRACK_FLASH_VEIL, CRACK_FLASH_REACH = 1.6, 0.0040, 0.40, 0.30   # the flash: along the cracks, and a veil round the impact
CRACK_LIGHT_GAIN = 1.9              # crack light is this much of the scene light round it
CRACK_LIGHT_TAPS = tuple((r * math.cos(math.radians(a)), r * math.sin(math.radians(a)))       # where that light is read besides the pixel itself
                         for r, a in ((0.07, 90), (0.07, 210), (0.07, 330), (0.21, 30), (0.21, 150), (0.21, 270)))
CRACK_BRUISE_GAIN, CRACK_BRUISE_REACH, CRACK_BRUISE_DARK = 0.55, 0.030, 0.45   # the crushed middle after the break: milky, and it hides the view
CRACK_WHITE = np.array([0.90, 0.95, 1.0])
CRACK_KEY_WORLD = np.array([0.45, 0.75, 0.48]) / np.linalg.norm([0.45, 0.75, 0.48])        # as today
CRACK_KEY_SCREEN_Z = 1.6                                                                    # as today
# The front over time (the C# side)
CRACK_GROW_S = (0.45, 0.60, 0.42)   # seconds the front takes over level 1, level 2 and the break
CRACK_TIP_FADE_S = 0.12             # the running tip's glint dies this long after the front stops
CRACK_FLASH_S, CRACK_FLASH_SMALL = 0.30, 0.22       # the break's flash; a rise to level 1 or 2 flashes this much of it
CRACK_SHARD_S, CRACK_SHARD_OVER = 0.40, 0.9         # freed plates overshoot their tilt by this much and settle

# The frost. `frost` is VisorFogModel's frost over FrostMax (0..1); `melt` is 1 while the frost falls.
FROST_RIM_SHARE = 0.25              # how much of the order comes from the live rim (the rest from the map)
FROST_EDGE, FROST_MELT_EDGE = 0.06, 0.22            # order units over which ice appears; wider (softer) while it melts
FROST_OPACITY = 0.92                # the thickest ice hides this much of the view
FROST_GAMMA = 0.60                  # thin ice shows more than its thickness says
FROST_RIDGE_LIFT = 0.25             # the thick ridges of a crystal are this much brighter again
FROST_LIFT = 1.45                   # ice is this much brighter than fog in the same light: up to this much above the fog's night cap
FROST_BLUR = 1.6                    # ice blurs the view as fog this much denser would
FROST_MELT_LOD = 2.0                # melting ice loses its fine shape: the map is read this many mips lower
FROST_MELT_THIN = 0.45              # melting ice is this much less white (wet, see-through)
FROST_SPARKLE, FROST_SPARKLE_POWER = 1.1, 9.0       # facets that catch the light (the droplet grain the fog already reads): gain, sharpness
FROST_MELT_HYSTERESIS = 0.01 / 0.45                 # the frost must fall (or rise) this much of its range before the melt look turns on (or off)
FROST_MELT_EASE_S = 0.4             # and the melt value then moves the whole way in this long
FROST_GAME = "In the game frost builds in 20 s (after 6 s in the cold) and melts in 12 s; here about 3 times faster."


class MipMap:
    """A map with its mips, read the way a trilinear sampler would. `a` is (h, w, c), top row first."""

    def __init__(self, a):
        self.levels = [a]
        while min(a.shape[0], a.shape[1]) > 8:
            a = a.reshape(a.shape[0] // 2, 2, a.shape[1] // 2, 2, a.shape[2]).mean(axis=(1, 3))
            self.levels.append(a)

    def read(self, u, v, lod):
        """u right 0..1, v up 0..1 (clamped); lod: log2 of texels per screen pixel."""
        lod = min(max(lod, 0.0), len(self.levels) - 1.001)
        k = int(lod)
        f = lod - k
        out = None
        for level, weight in ((k, 1.0 - f), (k + 1, f)):
            if weight <= 0.0:
                continue
            a = self.levels[level]
            r = sample(a, u * a.shape[1] - 0.5, (1.0 - v) * a.shape[0] - 0.5, wrap=False) * weight
            out = r if out is None else out + r
        return out


def block_pack(a):
    """What block compression does to each 8-bit channel of a (h, w, c) map in 0..1 (BC4 and BC5 exactly
    so, BC7 about so): a 4 x 4 block keeps its lowest and highest value and six steps between. Only the
    top mip is packed here; the GPU packs every mip."""
    h, w, c = a.shape
    b = a.reshape(h // 4, 4, w // 4, 4, c)
    lo, hi = b.min(axis=(1, 3), keepdims=True), b.max(axis=(1, 3), keepdims=True)
    lo, hi = np.round(lo * 255.0) / 255.0, np.round(hi * 255.0) / 255.0
    span = np.maximum(hi - lo, 1e-9)
    return (lo + np.round((b - lo) / span * 7.0) / 7.0 * span).reshape(h, w, c)


def crack_key(yaw=0.0, pitch=0.0):
    """Today's rule: the fixed world light turned into the camera's space, z replaced, normalised."""
    cy, sy, cp, sp = math.cos(yaw), math.sin(yaw), math.cos(pitch), math.sin(pitch)
    x, y, z = CRACK_KEY_WORLD
    x, z = cy * x - sy * z, sy * x + cy * z
    y, z = cp * y - sp * z, sp * y + cp * z
    v = np.array([x, y, CRACK_KEY_SCREEN_Z])
    return v / np.linalg.norm(v)


def crack_sway(time):
    """The key light as the head sways a little (in the game the camera never holds still)."""
    return crack_key(0.10 * math.sin(2.0 * math.pi * time / 5.3) + 0.04 * math.sin(2.0 * math.pi * time / 1.9),
                     0.03 * math.sin(2.0 * math.pi * time / 3.7))


def crack_twist(x, y):
    """How far the crack face is turned at a place on the glass (-1..1): slow, no texture."""
    return (np.sin(x * CRACK_TWIST_FREQ[0] + 1.7 * np.sin(y * CRACK_TWIST_FREQ[1]))
            * np.cos(y * CRACK_TWIST_FREQ[0] * 0.8 - 1.3 * np.sin(x * CRACK_TWIST_FREQ[1] * 1.1)))


class Cracks:
    """The crack stage: one draw that reads the two maps, the rim and the picture it is handed."""

    def __init__(self, root):
        web, plates = load_raw(root, "crack", "web")[..., :2], load_raw(root, "crack", "plates")
        self.web, self.plates = MipMap(block_pack(web)), MipMap(block_pack(plates))
        self.lod_plates = math.log2(max(1.0, plates.shape[1] / (CRACK_MARGIN * SW)))

    def composite(self, frame, rim, front, key=None, flash=0.0, shard=1.0, tip=1.0, offset=(0.0, 0.0), scale=1.0):
        """frame: the picture the stage gets (the rain stage's output). front: 0..3. flash: 1 falling to 0
        after a rise. shard: plate tilt gain (1 at rest). tip: 1 while the front moves. offset: the
        helmet's slide in pixels (x right, y down); scale: the helmet's scale."""
        key = crack_key() if key is None else key
        hu = ((PIX_X + 0.5 - offset[0]) / SW - 0.5) / scale + 0.5           # helmet space, v up
        hv = ((1.0 - (PIX_Y + 0.5 - offset[1]) / SH) - 0.5) / scale + 0.5
        mu, mv = (hu - 0.5) / CRACK_MARGIN + 0.5, (hv - 0.5) / CRACK_MARGIN + 0.5
        inside = ((mu >= 0.0) & (mu <= 1.0) & (mv >= 0.0) & (mv <= 1.0)).astype(np.float64)
        a = self.web.read(mu, mv, 0.0)                                      # read 1: always the top mip
        b = self.plates.read(mu, mv, max(0.0, self.lod_plates - math.log2(scale)))     # read 2
        age = front - a[..., 1] * 3.0                                       # front travel since this crack point appeared
        on = smoothstep(0.0, CRACK_ARRIVE_SOFT, age) * inside
        d = CRACK_DMAX * scale * (1.0 - on * (1.0 - a[..., 0]))             # distance on the screen to the nearest crack that is there
        gy, gx = np.gradient(d)                                             # the way out of the crack: the distance's own slope, no read
        gy = -gy
        slope = np.hypot(gx, gy)
        nx, ny = gx / np.maximum(slope, 1e-9), gy / np.maximum(slope, 1e-9)
        core = on * np.exp(-(d / max(CRACK_CORE_HALF * scale, CRACK_CORE_PIXELS / SH)) ** 2)
        halo = on * np.exp(-d / CRACK_HALO_LEN)

        # Plates the cracks have cut free shift the view behind them; the view also bends beside a crack
        # (not on it: the slope has no direction on the line itself).
        freed = smoothstep(0.0, CRACK_PLATE_SOFT, front - b[..., 2] * 3.0) * inside
        tx, ty = (b[..., 0] * 2.0 - 1.0) * freed * shard, (b[..., 1] * 2.0 - 1.0) * freed * shard
        groove = CRACK_LINE_BEND * 2.33 * (d / CRACK_LINE_BEND_REACH) * np.exp(-(d / CRACK_LINE_BEND_REACH) ** 2) * on
        sx, sy = (tx * CRACK_PLATE_BEND + nx * groove) * SH, -(ty * CRACK_PLATE_BEND + ny * groove) * SH
        # Never the helmet: where the bent read would land on the rim it turns round (as the rain stage does).
        turn = 1.0 - 2.0 * sample(rim, PIX_X + sx, PIX_Y + sy, wrap=False)                  # read 3
        refracted = sample(frame, PIX_X + sx * turn, PIX_Y + sy * turn, wrap=False)         # read 4

        # The light round this pixel: its own and six taps on two rings (reads 5 to 10, no extra ramp).
        own = frame @ LUMA
        light = own.copy()
        for ax, ay in CRACK_LIGHT_TAPS:
            light += sample(own, PIX_X + ax * SH, PIX_Y - ay * SH, wrap=False)
        light *= CRACK_LIGHT_GAIN / (1.0 + len(CRACK_LIGHT_TAPS))

        # The crack face: turned along the crack, lit where it meets the key light.
        phi = CRACK_TWIST * math.pi * crack_twist(hu * ASPECT, hv) + CRACK_KEY_TURN * math.atan2(key[1], key[0])
        glint = (0.5 + 0.5 * np.cos(phi)) ** CRACK_GLINT_POWER * min(1.0, math.hypot(key[0], key[1]) * 2.2)
        line = core * (CRACK_LINE_BASE + CRACK_WEB_BASE * freed + CRACK_LINE_GLINT * glint) + halo * CRACK_HALO_GAIN * (0.35 + 1.4 * glint)
        # A plate turned toward the key light.
        fx, fy = tx * CRACK_FACET_SLOPE, ty * CRACK_FACET_SLOPE
        facet = sat((fx * key[0] + fy * key[1] + key[2]) / np.sqrt(fx * fx + fy * fy + 1.0))
        facet = (facet ** CRACK_FACET_POWER - key[2] ** CRACK_FACET_POWER) * CRACK_FACET_GAIN * freed
        haze = CRACK_PLATE_HAZE * np.hypot(tx, ty)
        # The running tip, the crushed middle after the break, and the flash.
        spark = on * (1.0 - smoothstep(CRACK_TIP_FROM, CRACK_TIP_TO, age)) * tip * CRACK_TIP_GAIN * np.exp(-d / CRACK_TIP_LEN)
        reach = np.hypot((hu - CRACK_IMPACT[0]) * ASPECT, hv - CRACK_IMPACT[1])
        bruise = np.exp(-(reach / CRACK_BRUISE_REACH) ** 2) * float(smoothstep(2.0, 2.3, front)) * inside
        burst = 0.0
        if flash > 0.0:
            burst = flash * (CRACK_FLASH_LINE * on * np.exp(-d / CRACK_FLASH_LEN) + CRACK_FLASH_VEIL * np.exp(-(reach / CRACK_FLASH_REACH) ** 2) * inside)

        colour = refracted * ((1.0 - CRACK_LINE_DARK * core) * (1.0 - haze) * (1.0 - CRACK_BRUISE_DARK * bruise))[..., None]
        colour = colour + CRACK_WHITE * ((line + np.maximum(facet, -0.5 * haze) + spark + burst + CRACK_BRUISE_GAIN * bruise) * light)[..., None]
        return frame + (colour - frame) * (1.0 - rim)[..., None]


def crack_drive(time, hits):
    """What the C# side sends at `time`: front, flash, shard, tip. hits: (time, crack level after it).
      * The front runs toward the highest level reached, CRACK_GROW_S[k] seconds over level k + 1, from
        where it is: a rise during a rise goes on with no jump; a hit that raises nothing changes nothing.
      * flash: 1 falling to 0 over CRACK_FLASH_S from the latest rise, times CRACK_FLASH_SMALL unless
        that rise reached level 3.
      * shard: 1 + CRACK_SHARD_OVER falling to 1 over CRACK_SHARD_S from the instant the front passes 2.
      * tip: 1 while the front moves, falling to 0 over CRACK_TIP_FADE_S after it stops.
    All four are functions of time, never of drawn frames."""
    front, target, now = 0.0, 0, None
    rise_at, rise_level, break_at, stop_at = None, 0, None, None
    for at, level in sorted(hits) + [(time, 0)]:
        if at > time:
            continue
        if now is not None:
            left = at - now
            while left > 0.0 and front < target:
                k = min(2, int(front))
                need = (k + 1 - front) * CRACK_GROW_S[k]
                if k == 2 and target == 3 and break_at is None:
                    break_at = at - left
                step = min(left, need)
                front = k + 1.0 if step == need else front + step / CRACK_GROW_S[k]
                left -= step
                if front >= target:
                    stop_at = at - left
        now = at
        if level > target:
            target, rise_at, rise_level, stop_at = level, at, level, None
    flash = over = 0.0
    if rise_at is not None:
        flash = max(0.0, 1.0 - (time - rise_at) / CRACK_FLASH_S) ** 2 * (1.0 if rise_level == 3 else CRACK_FLASH_SMALL)
    if break_at is not None:
        over = CRACK_SHARD_OVER * max(0.0, 1.0 - (time - break_at) / CRACK_SHARD_S) ** 2
    tip = 0.0 if rise_at is None else 1.0 if stop_at is None else 1.0 - min(1.0, (time - stop_at) / CRACK_TIP_FADE_S)
    return dict(front=front, flash=flash, shard=1.0 + over, tip=tip)


def crack_level(front):
    if front <= 0.0:
        return "clean glass"
    return ("level 1" if front <= 1.0 else "level 2" if front <= 2.0 else "level 3, the break") + (" (cracks running)" if front % 1.0 else "")


class FrostMelt:
    """What the C# side keeps to send `melt`: whether the frost is falling, with hysteresis, so a frost
    value that flips between rising and falling every frame does not make the look flicker."""

    def __init__(self):
        self.falling, self.mark, self.value = False, 0.0, 0.0

    def step(self, frost, dt):
        if frost <= 0.0:                                    # no frost (and every reset): nothing carries over
            self.falling, self.mark, self.value = False, 0.0, 0.0
            return 0.0
        if self.falling:
            self.mark = min(self.mark, frost)               # the lowest value since the fall began
            if frost > self.mark + FROST_MELT_HYSTERESIS:
                self.falling, self.mark = False, frost
        else:
            self.mark = max(self.mark, frost)               # the highest value since the rise began
            if frost < self.mark - FROST_MELT_HYSTERESIS:
                self.falling, self.mark = True, frost
        step = dt / FROST_MELT_EASE_S
        self.value += min(step, max(-step, (1.0 if self.falling else 0.0) - self.value))
        return self.value


class FrostRun:
    """A frost value over time as straight lines through (time, frost) keys, with the melt value it gives."""

    def __init__(self, keys):
        self.keys, self.rule, self.frost = keys, FrostMelt(), 0.0

    def at(self, time, dt=1.0 / CLIP_FPS):
        """Call once per frame, in order."""
        keys = self.keys
        self.frost = keys[-1][1]
        for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
            if time <= t1:
                self.frost = v0 if time <= t0 else v0 + (v1 - v0) * (time - t0) / (t1 - t0)
                break
        return dict(frost=self.frost, melt=self.rule.step(self.frost, dt))

    def say(self):
        if self.frost <= 0.0:
            return "Clear glass"
        if self.rule.falling:
            return "Melting: the tips go first, the ice turns wet and loses its shape"
        return "Full frost" if self.frost >= 1.0 else "Frost grows in from the rim as feather crystals"


class FrostVisor(Visor):
    """The fog stage with the frost in it. st takes three more values: frost (0..1), melt (0..1) and
    strength (the Fog strength setting, 0..2; here it acts on the frost only)."""

    def __init__(self, root, background):
        Visor.__init__(self, root, background)
        a = load_raw(root, "fog", "frost-crystals")[..., :2]
        self.frost = MipMap(block_pack(a))
        self.frost_lod = math.log2(max(1.0, a.shape[1] / self.w))

    def ice(self, st, rim_near, drops, offset):
        if st.get("frost", 0.0) <= 0.0:
            return None
        melt, strength = st.get("melt", 0.0), st.get("strength", 1.0)
        hu, hv = (self.xx + 0.5 - offset[0]) / self.w, 1.0 - (self.yy + 0.5 - offset[1]) / self.h
        # Outside the map the read folds back (a Mirror sampler), so the ice goes on past the map's edge when
        # the helmet slides. Inside the map the coordinates are left as they are.
        fu = np.where((hu < 0.0) | (hu > 1.0), 1.0 - np.abs(1.0 - np.mod(hu, 2.0)), hu)
        fv = np.where((hv < 0.0) | (hv > 1.0), 1.0 - np.abs(1.0 - np.mod(hv, 2.0)), hv)
        f = self.frost.read(fu, fv, self.frost_lod + melt * FROST_MELT_LOD)           # the one frost read
        order = sat((1.0 - rim_near) * FROST_RIM_SHARE + f[..., 1] * (1.0 - FROST_RIM_SHARE))
        edge = FROST_EDGE + (FROST_MELT_EDGE - FROST_EDGE) * melt
        body = smoothstep(0.0, edge, st["frost"] * (1.0 + edge) - order) * f[..., 0]
        layer = FROST_OPACITY * body ** FROST_GAMMA * (1.0 - FROST_MELT_THIN * melt)
        amount = 1.0 - (1.0 - layer) ** strength           # Fog strength stacks layers of the same ice: more of it, never opaque
        ridge = sat(body * 1.6 - 0.6) ** 2 * (1.0 - 0.6 * melt)
        sparkle = FROST_SPARKLE * sat(drops[..., 0] * 0.6 + drops[..., 1] * 0.8) ** FROST_SPARKLE_POWER * body * (1.0 - melt)
        return amount, sat(amount * FROST_BLUR), ridge, sparkle

    def iced(self, colour, ice, fog, quarter, cap):
        """Ice is FROST_LIFT times the capped fog colour, its ridges brighter again; a facet adds the cap."""
        amount, _, ridge, sparkle = ice
        frost = np.minimum(np.maximum(fog, quarter) * FROST_LIFT, cap * FROST_LIFT) * (1.0 + FROST_RIDGE_LIFT * ridge)[..., None]
        return colour + (frost - colour) * amount[..., None] + sparkle[..., None] * cap

    def scene(self, offset=(0.0, 0.0)):
        """The camera frame (linear) and the rim mask, the helmet slid by offset pixels."""
        rim = self.moved(self.rim, offset)
        return self.frame(rim), rim


def measure_v5(root):
    total = 0
    for group, name in V5_FILES:
        path = os.path.join(root, "visor", group, name + ".png")
        with open(path, "rb") as f:
            data = f.read()
        w, h, depth, colour = struct.unpack(">IIBB", data[16:26])
        total += len(data)
        print("MEASURE file %s/%s.png %dx%d depth %d colour-type %d bytes %d sha256 %s" % (
            group, name, w, h, depth, colour, len(data), hashlib.sha256(data).hexdigest()))
        a = np.asarray(Image.open(path).convert("RGB"))
        edge = np.concatenate([a[0], a[-1], a[:, 0], a[:, -1]])
        if name == "web":
            near = a[..., 0] < 255
            when = a[..., 1][near] / 255.0 * 3.0
            print("MEASURE web crack/web on a crack (R 0) %.2f%% of the map, within reach of one (R under 255) %.1f%%; arrival there %.3f..%.3f; "
                  "arrivals behind front 1, 2, 3: %.1f%%, %.1f%%, %.1f%% of the texels in reach; blue max %d; border texels blank (255, 255, 0): %s" % (
                      100.0 * (a[..., 0] == 0).mean(), 100.0 * near.mean(), when.min(), when.max(), 100.0 * (when <= 1.0).mean(),
                      100.0 * (when <= 2.0).mean(), 100.0 * (when <= 3.0).mean(), a[..., 2].max(), bool((edge == np.array([255, 255, 0])).all())))
        elif name == "plates":
            tilted = (a[..., 0] != 128) | (a[..., 1] != 128)
            free = a[..., 2][a[..., 2] < 255] / 255.0 * 3.0
            print("MEASURE plates crack/plates on a tilted plate %.1f%% of the map; tilt at most %.3f; plates come free at %.3f..%.3f; "
                  "free by front 1, 2, 3: %.1f%%, %.1f%%, %.1f%% of the map; border texels blank (128, 128, 255): %s" % (
                      100.0 * tilted.mean(), np.hypot(a[..., 0] / 255.0 * 2.0 - 1.0, a[..., 1] / 255.0 * 2.0 - 1.0)[tilted].max(), free.min(), free.max(),
                      100.0 * (a[..., 2] <= 85).mean(), 100.0 * (a[..., 2] <= 170).mean(), 100.0 * (a[..., 2] < 255).mean(),
                      bool((edge == np.array([128, 128, 255])).all())))
        else:
            ice = a[..., 0] > 5
            print("MEASURE frost fog/frost-crystals ice (R over 5) on %.1f%% of the map; thickest %d; mean thickness on the ice %.3f; order on the ice %d..%d; "
                  "ice behind order 0.25, 0.5, 0.75, 1: %.1f%%, %.1f%%, %.1f%%, %.1f%% of the map; blue max %d" % (
                      100.0 * ice.mean(), a[..., 0].max(), a[..., 0][ice].mean() / 255.0, a[..., 1][ice].min(), a[..., 1][ice].max(),
                      *(100.0 * (ice & (a[..., 1] <= 255.0 * f)).mean() for f in (0.25, 0.5, 0.75, 1.0)), a[..., 2].max()))
    print("MEASURE total bytes of the three v5 maps %d" % total)


def maps_sheet_v5(root, out):
    """Each map's channels as written: web R and G, plates R, G and B, frost R and G."""
    w, h, lab = 512, 256, 24
    parts = [("%s/%s %s" % (group, name, "RGB"[k]), np.asarray(Image.open(os.path.join(root, "visor", group, name + ".png")).convert("RGB"))[..., k])
             for group, name, count in (("crack", "web", 2), ("crack", "plates", 3), ("fog", "frost-crystals", 2)) for k in range(count)]
    cols = 4
    im = Image.new("RGB", (cols * w, 2 * (h + lab)), (0, 0, 0))
    d = ImageDraw.Draw(im)
    for i, (text, part) in enumerate(parts):
        x, y = (i % cols) * w, (i // cols) * (h + lab)
        im.paste(Image.fromarray(part).convert("RGB").resize((w, h), Image.LANCZOS), (x, y + lab))
        d.text((x + 6, y + 4), text, fill=(255, 210, 110), font=font(14))
    path = os.path.join(out, "visor-v5-maps.png")
    im.save(path)
    print("PREVIEW", path)


def stills_v5(visor, cracks, out):
    """One sheet of eight stills at a third of the window."""
    frame, rim = visor.scene()
    shots = [("cracks, level %d (front %d)" % (level, level), cracks.composite(frame, rim, float(level), tip=0.0)) for level in (1, 2, 3)]
    shots.append(("the break under way (front 2.5, the flash fading)", cracks.composite(frame, rim, 2.5, flash=0.35, shard=1.3)))
    for value, melt, text in ((0.4, 0.0, "frost 0.4, growing"), (1.0, 0.0, "full frost"), (0.5, 1.0, "frost 0.5, melting: tips first, wet")):
        shots.append((text, visor.draw(Visor.state(time=3.0, frost=value, melt=melt))))
    shots.append(("level 3 under full frost: the fog stage draws last",
                  visor.draw(Visor.state(time=3.0, frost=1.0), source=cracks.composite(frame, rim, 3.0, tip=0.0))))
    cols, w, h, lab = 4, CLIP_W // 3, CLIP_H // 3, 24
    sheet = Image.new("RGB", (cols * w, 2 * (h + lab) + lab), (0, 0, 0))
    d = ImageDraw.Draw(sheet)
    for i, (text, picture) in enumerate(shots):
        x, y = (i % cols) * w, (i // cols) * (h + lab)
        sheet.paste(window(picture).resize((w, h), Image.LANCZOS), (x, y))
        d.text((x + 6, y + h + 3), text, fill=(235, 235, 235), font=font(15))
    d.text((6, 2 * (h + lab) + 3), MOCK_V5, fill=(255, 210, 110), font=font(15))
    path = os.path.join(out, "visor-v5-stills.png")
    sheet.save(path)
    print("PREVIEW", path)


def clip_cracks(visor, cracks, out):
    """Level 1, then 2, then the break, each held."""
    clip = Clip(os.path.join(out, "visor-v5-cracks.mp4"), MOCK_V5)
    frame, rim = visor.scene()
    hits = ((0.8, 1), (4.0, 2), (7.4, 3))
    for k in range(11 * CLIP_FPS):
        time = k / CLIP_FPS
        drive = crack_drive(time, hits)
        clip.add(cracks.composite(frame, rim, key=crack_sway(time), **drive),
                 "Cracks: %s. One impact; each level runs the same cracks further, and the break frees plates of glass." % crack_level(drive["front"]))
    clip.close()


def clip_frost(visor, cracks, out):
    """Weather fog and frost together; the fog dries, the frost stays, then melts."""
    clip = Clip(os.path.join(out, "visor-v5-frost.mp4"), "Python mock, not the game. " + FROST_GAME)
    run = FrostRun([(1.5, 0.0), (7.5, 1.0), (10.5, 1.0), (14.7, 0.0)])
    for k in range(15 * CLIP_FPS):
        time = k / CLIP_FPS
        st, phase = weather(time, start=0.7, arrive=4.0, hold=2.8, leave=4.0)
        st.update(run.at(time))
        clip.add(visor.draw(st), "Fog: %s. Frost: %s." % (phase, run.say().lower()))
    clip.close()


def clip_turn_v5(visor, cracks, out):
    """Faked fast turns with cracks (level 3) and frost on the glass: with the helmet transform, then without."""
    clip = Clip(os.path.join(out, "visor-v5-turn.mp4"), MOCK_V5)
    st = Visor.state(time=3.0, frost=0.85)
    for k in range(12 * CLIP_FPS):
        time = k / CLIP_FPS
        follow = time < 6.0
        offset = slide(time)
        yaw = sum(way * 0.55 * float(smoothstep(0.0, 0.5, time - start)) for start, way in ((1.0, -1.0), (3.2, 1.0), (7.0, -1.0), (9.2, 1.0)))
        frame, rim = visor.scene(offset)
        cracked = cracks.composite(frame, rim, 3.0, key=crack_key(yaw), tip=0.0, offset=offset if follow else (0.0, 0.0))
        clip.add(visor.draw(st, offset, follow, source=cracked),
                 "Cracks (level 3) and frost. Faked fast turns: the helmet slides up to 3% of the picture height. " + (
                     "Cracks and frost slide with the helmet." if follow else "WITHOUT the helmet transform: they stay on the screen and slip against the rim."))
    clip.close()


V5_CLIPS = (("cracks", clip_cracks), ("frost", clip_frost), ("turn", clip_turn_v5))


def preview_v5(root, out, pictures, background, only):
    measure_v5(root)
    maps_sheet_v5(root, out)
    if not pictures:
        return
    visor, cracks = FrostVisor(root, background), Cracks(root)
    stills_v5(visor, cracks, out)
    for name, clip in V5_CLIPS:
        if only is None or name in only:
            clip(visor, cracks, out)


def main():
    root, out = sys.argv[1], sys.argv[2]
    which = sys.argv[3] if len(sys.argv) > 3 else "all"
    os.makedirs(out, exist_ok=True)
    if which in ("v1", "all"):
        contact_sheet(root, out)
        rim(root, out)
    if which in ("v2", "all"):
        preview_v2(root, out)
    background = sys.argv[4] if len(sys.argv) > 4 and sys.argv[4] != "-" else None
    only = set(sys.argv[5].split(",")) if len(sys.argv) > 5 else None
    if which in ("v3", "v3-measure"):
        preview_v3(root, out, which == "v3", background, only)
    if which in ("v4", "v4-measure"):
        preview_v4(root, out, which == "v4", background, only)
    if which in ("v5", "v5-measure"):
        preview_v5(root, out, which == "v5", background, only)


if __name__ == "__main__":
    main()
