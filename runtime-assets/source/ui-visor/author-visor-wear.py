"""Author the visor glass wear map (wear.png) and its judging contact sheet (wear-contact-sheet.png).

wear.png is 2048 x 1024, 8-bit RGBA, linear data with no colour chunk (drawn on a 2048 x 1152 grid, resampled on
saving): the whole view through the visor at rest, u right, v down as in the image, the aim point at the exact
centre.
  R  smudges: a few broad glove-wipe arcs, streaked and broken by holes, greasy smears, fingerprints
  G  scratches: many faint short hairlines, a dozen kinked and broken medium ones, a few deep nicks
  B  dust: clustered specks and a few fibres, dense at the top and the lower corners
  A  grime: blotchy film with short runs hanging from its blotches, over the whole map (the shader
     keeps it next to the frame)
0 is clean glass, 1 the strongest. The shader multiplies each channel by the light reaching the glass,
so in flat light nothing shows. The central part of the frame is kept nearly clean in every channel.

Every feature is drawn as an anti-aliased stroke or dab (distance to a polyline, a soft profile,
never narrower than about 1.5 texels), never as a noise field, and nothing repeats. Seeds are fixed:
running this again writes the same bytes.

The contact sheet simulates the game: (a) a lamp halo at 860 x 520 and a 1:1 window of 2560 x 1440,
(b) a daylight sheen band, (c) grime in a band along the frame, (d) flat light, (e) the raw channels.

Part of #1882 R10. Output is deterministic (fixed seed): two runs write byte-identical files.

    py -3.12 runtime-assets/source/ui-visor/author-visor-wear.py [output folder] [contact sheet path]

Needs numpy and Pillow (authored with numpy 2.4.6 and Pillow 12.2.0 on Python 3.12). The default
output folder is runtime-assets/source/ui-visor/visor/helmet/ beside this script. The contact sheet is written only
when a second argument gives its full file path; keep it out of visor/, where the bundle bake rejects any extra PNG.
"""
import math
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

W, H = 2048, 1152                      # drawing grid
OUT_W, OUT_H = 2048, 1024              # shipped size: Unity 2022.3 stores a non-power-of-two texture with mipmaps as RGBA32 whatever the BC7 override; the game reads the map by helmet UV, so the row count does not change how it looks
SEED = 18821001
CLEAN_CORE, CLEAN_EDGE = 0.17, 0.36     # frame heights from the aim point: nearly clean inside, full wear outside
CLEAN_FLOOR = 0.04                      # share of the wear left at the aim point
HAIRLINE = 0.7                          # Gaussian edge of every stroke, texels (full width at half height 1.65)

XX = np.arange(W, dtype=np.float64)[None, :] + 0.5
YY = np.arange(H, dtype=np.float64)[:, None] + 0.5


# ----------------------------------------------------------------------------------------------
# helpers (arrays are [row, col], row 0 = top)

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def screen(a, b):
    return 1.0 - (1.0 - a) * (1.0 - b)


def gblur(a, sx, sy=None):
    """Gaussian blur (sigma sx across, sy down) through the FFT, edges mirrored."""
    sy = sx if sy is None else sy
    px, py = int(3 * sx) + 1, int(3 * sy) + 1
    p = np.pad(a, ((py, py), (px, px)), mode="reflect")
    fy = np.fft.fftfreq(p.shape[0])[:, None]
    fx = np.fft.rfftfreq(p.shape[1])[None, :]
    g = np.exp(-2.0 * math.pi ** 2 * ((sx * fx) ** 2 + (sy * fy) ** 2))
    return np.fft.irfft2(np.fft.rfft2(p) * g, s=p.shape)[py:py + a.shape[0], px:px + a.shape[1]]


def noise(rng, sx, sy=None, shape=(H, W)):
    a = gblur(rng.standard_normal(shape), sx, sy)
    return (a - a.mean()) / a.std()


def blur1d(a, sigma):
    r = int(3 * sigma) + 1
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    return np.convolve(np.pad(a, r, mode="reflect"), k / k.sum(), mode="valid")


def curve1d(rng, knots, lo=0.0, hi=1.0):
    """A smooth random function on lo..hi with about `knots` bumps, values about -1.5..1.5."""
    k = rng.standard_normal(max(int(knots), 1) + 2)
    g = np.linspace(0.0, 1.0, 2048)
    x = g * (len(k) - 1)
    i = np.minimum(x.astype(int), len(k) - 2)
    f = x - i
    s = f * f * (3.0 - 2.0 * f)
    v = k[i] * (1.0 - s) + k[i + 1] * s
    grid = lo + g * (hi - lo)
    return lambda t: np.interp(t, grid, v)


def window(x0, x1, y0, y1):
    x0, x1 = max(int(math.floor(x0)), 0), min(int(math.ceil(x1)), W)
    y0, y1 = max(int(math.floor(y0)), 0), min(int(math.ceil(y1)), H)
    return (x0, x1, y0, y1) if x0 < x1 and y0 < y1 else None


def stroke(canvas, pts, core, soft, inten):
    """Max-combine one polyline: per point, a flat core half-width and an intensity; the edge falls
    off as a Gaussian of `soft` texels. Values between points follow the nearest point on the line."""
    pts = np.asarray(pts, dtype=np.float64)
    n = len(pts)
    core = np.broadcast_to(np.asarray(core, dtype=np.float64), (n,))
    inten = np.broadcast_to(np.asarray(inten, dtype=np.float64), (n,))
    pad = core.max() + 3.5 * soft + 1.0
    box = window(pts[:, 0].min() - pad, pts[:, 0].max() + pad, pts[:, 1].min() - pad, pts[:, 1].max() + pad)
    if box is None:
        return
    x0, x1, y0, y1 = box
    best = np.full((y1 - y0, x1 - x0), np.inf)
    arg = np.zeros_like(best)
    for i in range(n - 1):
        a, b = pts[i], pts[i + 1]
        sub = window(min(a[0], b[0]) - pad, max(a[0], b[0]) + pad, min(a[1], b[1]) - pad, max(a[1], b[1]) + pad)
        if sub is None:
            continue
        cx0, cx1, cy0, cy1 = sub
        X = np.arange(cx0, cx1, dtype=np.float64)[None, :] + 0.5
        Y = np.arange(cy0, cy1, dtype=np.float64)[:, None] + 0.5
        ab = b - a
        t = np.clip(((X - a[0]) * ab[0] + (Y - a[1]) * ab[1]) / max(ab @ ab, 1e-9), 0.0, 1.0)
        d = np.hypot(X - a[0] - t * ab[0], Y - a[1] - t * ab[1])
        s = (slice(cy0 - y0, cy1 - y0), slice(cx0 - x0, cx1 - x0))
        m = d < best[s]
        best[s] = np.where(m, d, best[s])
        arg[s] = np.where(m, i + t, arg[s])
    idx = np.arange(n)
    v = np.interp(arg, idx, inten) * np.exp(-0.5 * (np.maximum(best - np.interp(arg, idx, core), 0.0) / soft) ** 2)
    canvas[y0:y1, x0:x1] = np.maximum(canvas[y0:y1, x0:x1], v)


def dab(canvas, x, y, sigma, peak):
    box = window(x - 4 * sigma, x + 4 * sigma, y - 4 * sigma, y + 4 * sigma)
    if box is None:
        return
    x0, x1, y0, y1 = box
    X = np.arange(x0, x1)[None, :] + 0.5
    Y = np.arange(y0, y1)[:, None] + 0.5
    v = peak * np.exp(-0.5 * ((X - x) ** 2 + (Y - y) ** 2) / sigma ** 2)
    canvas[y0:y1, x0:x1] = np.maximum(canvas[y0:y1, x0:x1], v)


def walk(rng, mid, heading, length, curv=0.0, jitter=0.0, step=2.0):
    """A path of `length` texels centred on `mid`, starting along `heading` (radians, y down),
    bending by `curv` per texel with a random walk of `jitter` on the bend."""
    n = max(int(length / step), 2)
    k = curv + np.cumsum(rng.standard_normal(n) * jitter)
    th = heading + np.cumsum(k * step) - k[0] * step
    p = np.vstack([[0.0, 0.0], np.cumsum(np.stack([np.cos(th), np.sin(th)], 1) * step, 0)])
    return p - p[len(p) // 2] + np.asarray(mid, dtype=np.float64)


def arc(centre, radius, a_mid, length, along=0.0, step=2.0):
    """Points of a circular arc of `length` texels, its middle `along` texels past angle a_mid."""
    n = max(int(length / step), 2)
    a = a_mid + (along + np.linspace(-0.5, 0.5, n + 1) * length) / radius
    return np.stack([centre[0] + radius * np.cos(a), centre[1] + radius * np.sin(a)], 1)


def arc_centre(p, heading, radius, side):
    """Centre of the circle through p whose tangent at p is `heading`; side +1 / -1 picks the bend."""
    return (p[0] - side * radius * math.sin(heading), p[1] + side * radius * math.cos(heading))


def uv(u, v):
    return np.array([u * W, v * H])


def path_length(pts):
    return float(np.hypot(*np.diff(pts, axis=0).T).sum())


def sample(a, x, y):
    """Bilinear read of `a` at texel coordinates; outside the array it is mirrored, so the read has
    no seam anywhere (the noise fields do not tile)."""
    h, w = a.shape
    x, y = np.mod(x - 0.5, 2 * (w - 1)), np.mod(y - 0.5, 2 * (h - 1))
    x, y = np.where(x > w - 1, 2 * (w - 1) - x, x), np.where(y > h - 1, 2 * (h - 1) - y, y)
    x0, y0 = np.minimum(x.astype(int), w - 2), np.minimum(y.astype(int), h - 2)
    fx, fy = x - x0, y - y0
    return (a[y0, x0] * (1 - fx) + a[y0, x0 + 1] * fx) * (1 - fy) + (a[y0 + 1, x0] * (1 - fx) + a[y0 + 1, x0 + 1] * fx) * fy


# ----------------------------------------------------------------------------------------------
# R: glove-wipe arcs, greasy smears, fingerprints

def wipe(R, rng, p, heading, side, radius, length, bw, peak, fan, fine, blot):
    """A glove dragged once across the glass: a broad soft haze along an arc of band width bw, with
    an irregular outline and holes. Faint streaks along the stroke modulate it by about a quarter;
    their spacing changes 3:1 across the stroke, they merge and die out along it and fan apart by
    `fan` from start to end. `fine` (read stretched along the stroke) and `blot` break the film."""
    c = arc_centre(p, heading, radius, side)
    a_mid = math.atan2(p[1] - c[1], p[0] - c[0])
    pts = arc(c, radius, a_mid, length)
    pad = 1.6 * bw
    box = window(pts[:, 0].min() - pad, pts[:, 0].max() + pad, pts[:, 1].min() - pad, pts[:, 1].max() + pad)
    x0, x1, y0, y1 = box
    X, Y = np.broadcast_arrays(XX[:, x0:x1], YY[y0:y1])
    r = np.hypot(X - c[0], Y - c[1])
    da = (np.arctan2(Y - c[1], X - c[0]) - a_mid + math.pi) % (2.0 * math.pi) - math.pi
    s_al = da * radius
    t = s_al / length + 0.5
    tt = np.clip(t, 0.0, 1.0)
    q = r - radius
    off = 0.22 * bw * curve1d(rng, 4)(tt) + 0.18 * bw * sample(blot, X + rng.uniform(0, W), Y + rng.uniform(0, H))
    width = bw * (0.7 + 0.3 * np.tanh(curve1d(rng, 6)(tt)))
    across = np.exp(-((q - off) / (0.5 * width)) ** 2)
    rag0, rag1 = curve1d(rng, 7, -2 * bw, 2 * bw), curve1d(rng, 7, -2 * bw, 2 * bw)
    along = smoothstep(0.0, 0.32, t + 0.07 * rag0(q)) * smoothstep(0.0, 0.42, 1.0 - t + 0.07 * rag1(q))
    holes = smoothstep(-1.1, 0.7, 0.45 * sample(fine, s_al * 0.3 + rng.uniform(0, W), q + rng.uniform(0, H))
                       + 0.75 * sample(blot, X + rng.uniform(0, W), Y + rng.uniform(0, H)))
    span = 2.0 * bw + 60.0
    gq = np.arange(-span, span, 0.25)
    lanes = np.cumsum(1.0 + 2.0 * smoothstep(-0.8, 0.8, curve1d(rng, 4, -span, span)(gq))) * 0.25
    lane = np.interp(q * (1.0 + fan * (tt - 0.5)) + 5.0 * curve1d(rng, 3)(tt), gq, lanes)
    gl = np.arange(0.0, lanes[-1] + 1.0, 0.25)
    s1, s2 = (np.interp(lane, gl, blur1d(rng.standard_normal(gl.size), 4 * 3.0)) for _ in range(2))
    s1, s2 = s1 / s1.std(), s2 / s2.std()
    mix = 0.5 + 0.5 * np.sin(2.0 * math.pi * (1.5 * tt + 0.5 * curve1d(rng, 6, -span, span)(q)))
    life = smoothstep(-0.6, 0.9, sample(fine, s_al * 0.12 + rng.uniform(0, W), lane + rng.uniform(0, H)))
    streak = np.tanh(0.9 * (s1 * mix + s2 * (1.0 - mix))) * life
    mott = 0.75 + 0.25 * np.tanh(curve1d(rng, 8)(tt))
    v = peak * across * along * holes * mott * (1.0 + 0.25 * streak)
    R[y0:y1, x0:x1] = screen(R[y0:y1, x0:x1], v)


def smear(layer, rng, p, heading, length, width, peak):
    """A greasy fingertip drag: heavy where it started, thinning out along the drag."""
    pts = walk(rng, p, heading, length, curv=rng.normal() * 0.003, jitter=0.0004, step=3.0)
    t = np.linspace(0.0, 1.0, len(pts))
    inten = peak * smoothstep(0.0, 0.18, t) * smoothstep(0.0, 0.55, 1.0 - t)
    stroke(layer, pts, width * 0.35 * (1.0 - 0.5 * t), width * 0.45, inten)


def fingerprint(layer, p, angle, ax, ay, peak, warp, warp_lo, rng):
    """An oval print with ridges, partly smudged flat."""
    r = 1.3 * max(ax, ay)
    x0, x1, y0, y1 = window(p[0] - r, p[0] + r, p[1] - r, p[1] + r)
    dx, dy = XX[:, x0:x1] - p[0], YY[y0:y1] - p[1]
    ca, sa = math.cos(angle), math.sin(angle)
    xr, yr = ca * dx + sa * dy, -sa * dx + ca * dy
    wl, wh = warp_lo[y0:y1, x0:x1], warp[y0:y1, x0:x1]
    rho = np.hypot(xr / ax, yr / ay)
    cx, cy = rng.uniform(-0.25, 0.25) * ax, rng.uniform(-0.1, 0.35) * ay
    rr = np.hypot(xr - cx, 0.82 * (yr - cy))
    ridge = 0.5 + 0.5 * np.cos(2.0 * math.pi * rr / 6.0 + 1.4 * wh)
    env = 1.0 - smoothstep(0.70, 1.05, rho + 0.14 * wl)
    clarity = smoothstep(-0.7, 0.5, -wl + rng.normal() * 0.3)
    v = peak * env * (0.40 + 0.60 * (0.5 + (ridge - 0.5) * clarity))
    layer[y0:y1, x0:x1] = np.maximum(layer[y0:y1, x0:x1], v)


def author_r(rng):
    R = np.zeros((H, W))
    deg = math.radians
    fine, blot = noise(rng, 8.0), noise(rng, 22.0)
    for u, v, hd, side, radius, length, bw, peak, fan in (
            (0.80, 0.40, 98, -1, 1150, 0.28, 320, 0.50, 0.45),    # right side, downward sweep
            (0.15, 0.47, 72, 1, 760, 0.40, 280, 0.46, 0.12),      # left side
            (0.40, 0.22, 8, 1, 1350, 0.30, 200, 0.40, 0.15),      # across the top, under the brow
            (0.82, 0.80, -18, 1, 640, 0.22, 190, 0.42, 0.10),     # lower right
            (0.63, 0.25, -28, -1, 950, 0.26, 270, 0.36, 0.20)):   # wide faint one, upper right
        wipe(R, rng, uv(u, v), deg(hd), side, radius, length * W, bw, peak, fan, fine, blot)
    grease = np.zeros((H, W))
    for u, v, hd, length, width, peak in (
            (0.11, 0.79, 32, 170, 34, 0.34),
            (0.91, 0.61, 104, 130, 28, 0.30),
            (0.26, 0.15, -8, 230, 40, 0.20)):
        smear(grease, rng, uv(u, v), deg(hd), length, width, peak)
    mottle = np.clip(0.62 + 0.28 * noise(rng, 7.0) + 0.14 * noise(rng, 2.2), 0.0, 1.0)
    warp, warp_lo = noise(rng, 4.0), noise(rng, 18.0)
    for u, v, ang, ax, ay, peak in (
            (0.065, 0.865, 20, 40, 52, 0.36),
            (0.135, 0.925, 38, 36, 48, 0.28),
            (0.915, 0.875, -24, 41, 54, 0.34),
            (0.955, 0.80, -40, 34, 45, 0.22)):
        fingerprint(grease, uv(u, v), deg(ang), ax, ay, peak, warp, warp_lo, rng)
    return screen(R, grease * mottle)


# ----------------------------------------------------------------------------------------------
# G: scratches

def scratch(G, rng, pts, hw, inten):
    """One scratch: `inten` is its brightness per point (or one number); both ends taper."""
    n = len(pts)
    L = path_length(pts)
    t = np.linspace(0.0, 1.0, n)
    taper = smoothstep(0.0, rng.uniform(0.08, 0.40), t) * smoothstep(0.0, rng.uniform(0.08, 0.40), 1.0 - t)
    core = hw * (0.6 + 0.4 * np.tanh(curve1d(rng, 1 + L / 60.0)(t))) * np.sqrt(taper)
    stroke(G, pts, core, HAIRLINE, inten * taper)


def bowed(rng, mid, heading, length, sag):
    """A path of `length` texels whose chord runs along `heading`, bowed by `sag` (signed share of its
    length at the middle), with a faint wobble."""
    k = 8.0 * sag / length
    return walk(rng, mid, heading - 0.5 * k * length, length, k, 0.00003)


def runs_mask(rng, t, runs):
    """1 along a scratch, with soft gaps that break it into `runs` pieces."""
    mask = np.ones_like(t)
    for cut in np.sort(rng.uniform(0.15, 0.85, runs - 1)):
        gap = rng.uniform(0.03, 0.07)
        mask = mask * smoothstep(0.3 * gap, gap, np.abs(t - cut))
    return mask


def scratch_spot(rng):
    """A point on the glass, rarely inside the clean centre."""
    while True:
        x, y = rng.uniform(0.02, 0.98) * W, rng.uniform(0.04, 0.96) * H
        d = math.hypot((x - 0.5 * W) / H, (y - 0.5 * H) / H)
        if rng.random() < float(smoothstep(CLEAN_CORE, CLEAN_EDGE, d)):
            return np.array([x, y])


def author_g(rng):
    G = np.zeros((H, W))
    # hairlines: 2 to 9 % of the width, very faint, visibly bowed, fading in and out; most lean
    # within 12 degrees of the two wipe directions (20 and 115 degrees)
    for _ in range(16):
        pick = rng.random()
        base = 20.0 if pick < 0.35 else 115.0 if pick < 0.70 else None
        heading = math.radians(base + float(np.clip(rng.normal() * 6.0, -12.0, 12.0))) if base else rng.uniform(0.0, math.pi)
        length = W * 0.02 * 4.5 ** rng.random()
        pts = bowed(rng, scratch_spot(rng), heading, length, rng.choice((-1.0, 1.0)) * rng.uniform(0.03, 0.10))
        t = np.linspace(0.0, 1.0, len(pts))
        peak = float(np.clip(0.12 * math.exp(rng.normal() * 0.35), 0.08, 0.30))
        scratch(G, rng, pts, rng.uniform(0.1, 0.35), peak * (0.15 + 0.85 * smoothstep(-1.2, 1.0, curve1d(rng, 2 + length / 40.0)(t))))
    # real scratches: u, v, heading (degrees), length (share of width), sag, runs, companion offset (texels, 0 = none)
    for u, v, hd, length, sag, runs, twin in (
            (0.80, 0.27, 12, 0.18, 0.040, 3, 4.5),
            (0.22, 0.68, -35, 0.14, -0.060, 2, 0.0),
            (0.13, 0.30, 72, 0.10, 0.080, 3, 0.0),
            (0.62, 0.80, 158, 0.22, -0.030, 4, 0.0),
            (0.90, 0.68, 104, 0.08, 0.050, 2, 3.5),
            (0.42, 0.16, -8, 0.16, 0.025, 3, 0.0)):
        L = length * W
        pts = bowed(rng, uv(u, v), math.radians(hd), L, sag)
        t = np.linspace(0.0, 1.0, len(pts))
        bright = 0.2 + 0.7 * smoothstep(-1.0, 1.0, curve1d(rng, 2 + L / 50.0)(t))
        scratch(G, rng, pts, rng.uniform(0.35, 0.7), bright * runs_mask(rng, t, runs))
        if twin:
            d = np.gradient(pts, axis=0)
            nrm = np.stack([-d[:, 1], d[:, 0]], 1) / np.hypot(d[:, 0], d[:, 1])[:, None]
            i0 = int(len(pts) * rng.uniform(0.1, 0.4))
            i1 = min(len(pts), i0 + int(len(pts) * rng.uniform(0.3, 0.55)))
            tt = np.linspace(0.0, 1.0, i1 - i0)
            scratch(G, rng, (pts + nrm * twin)[i0:i1], rng.uniform(0.15, 0.35),
                    0.15 + 0.45 * smoothstep(-1.0, 1.0, curve1d(rng, 2 + L / 80.0)(tt)))
    # deep nicks: short, wide, bright
    for u, v, hd, length, hw in ((0.78, 0.52, 35, 28, 1.6), (0.15, 0.36, -70, 22, 1.3),
                                 (0.86, 0.30, 12, 40, 1.9), (0.27, 0.615, 110, 21, 1.4)):
        scratch(G, rng, walk(rng, uv(u, v), math.radians(hd), length, rng.normal() * 0.01, 0.0, step=1.0), hw, 1.0)
    return G


# ----------------------------------------------------------------------------------------------
# B: dust

def author_b(rng):
    B = np.zeros((H, W))
    u, v = XX / W, YY / H
    dens = 0.10 + 1.6 * (1.0 - v) ** 5 + 1.2 * np.exp(-(u ** 2 + (1.0 - v) ** 2) / 0.05) \
        + 1.2 * np.exp(-((1.0 - u) ** 2 + (1.0 - v) ** 2) / 0.05)
    dens = dens * np.clip(0.55 + 0.45 * noise(rng, 90.0), 0.05, None) * clean_mask() ** 2
    cdf = np.cumsum(dens.ravel())
    cdf /= cdf[-1]

    def draw_points(n):
        i = np.searchsorted(cdf, rng.random(n))
        return np.stack([i % W + rng.random(n), i // W + rng.random(n)], 1)

    def speck(x, y):
        s = min(3.2, 0.72 * (1.0 - rng.random()) ** (-1.0 / 2.4))
        peak = min(1.0, 0.35 + 0.25 * s) * rng.uniform(0.6, 1.0)
        dab(B, x, y, s, peak)
        if rng.random() < 0.3:
            dab(B, x + rng.normal() * s, y + rng.normal() * s, s * rng.uniform(0.5, 0.9), peak * 0.8)

    for cx, cy in draw_points(110):
        spread = rng.uniform(8.0, 55.0)
        for _ in range(int(min(45, 3 * (1.0 - rng.random()) ** (-1.0 / 1.3)))):
            speck(cx + rng.normal() * spread, cy + rng.normal() * spread * rng.uniform(0.5, 1.0))
    for x, y in draw_points(420):
        speck(x, y)
    for x, y in draw_points(10):
        length = rng.uniform(22.0, 110.0)
        pts = walk(rng, (x, y), rng.uniform(0, 2 * math.pi), length, rng.normal() * 0.03, 0.006, step=1.5)
        t = np.linspace(0.0, 1.0, len(pts))
        stroke(B, pts, 0.15, HAIRLINE, rng.uniform(0.45, 0.8) * smoothstep(0.0, 0.08, t) * smoothstep(0.0, 0.08, 1.0 - t))
    return B


# ----------------------------------------------------------------------------------------------
# A: grime

def author_a(rng):
    film = 0.6 * noise(rng, 45.0) + 0.35 * noise(rng, 14.0) + 0.15 * noise(rng, 4.0)
    film = smoothstep(-0.3, 1.7, film / film.std())
    streaks = 0.6 * noise(rng, 2.2, 30.0) + 0.6 * noise(rng, 7.0, 60.0) + 0.25 * noise(rng, 1.3, 14.0)
    streaks = smoothstep(0.3, 2.2, streaks / streaks.std())
    cdf = np.cumsum((film ** 3).ravel())
    cdf /= cdf[-1]
    drips = np.zeros((H, W))
    for i in np.searchsorted(cdf, rng.random(125)):
        x, y = i % W + rng.random(), i // W + rng.random()
        length = float(np.clip(math.exp(rng.normal(math.log(13.0), 0.6)), 6.0, 0.06 * H))
        pts = walk(rng, (x, y + 0.5 * length), math.radians(90 + rng.normal() * 3.0), length, 0.0, 0.0004, step=1.5)
        t = np.linspace(0.0, 1.0, len(pts))
        c0 = rng.uniform(0.4, 2.0)
        core = c0 * (0.5 + 0.5 * t) * (1.0 + 0.6 * smoothstep(0.80, 0.95, t) * smoothstep(0.0, 0.05, 1.0 - t))
        stroke(drips, pts, core, 1.0, rng.uniform(0.45, 0.85) * smoothstep(0.0, 0.25, t) * smoothstep(0.0, 0.04, 1.0 - t))
    return screen(screen(0.8 * film, 0.25 * streaks), 0.75 * drips)


def clean_mask():
    d = np.hypot((XX - 0.5 * W) / H, (YY - 0.5 * H) / H)
    return CLEAN_FLOOR + (1.0 - CLEAN_FLOOR) * smoothstep(CLEAN_CORE, CLEAN_EDGE, d)


def author_map(path):
    rngs = [np.random.default_rng(SEED + k) for k in range(4)]
    chans = [author_r(rngs[0]), author_g(rngs[1]), author_b(rngs[2]), author_a(rngs[3])]
    rgba = np.clip(np.stack(chans, -1) * clean_mask()[..., None], 0.0, 1.0)
    px = np.floor(rgba * 255.0 + 0.5).astype(np.uint8)
    # each channel is independent data, so it is resized as its own L image (no alpha premultiplication)
    out = [Image.fromarray(px[..., c], "L").resize((OUT_W, OUT_H), Image.LANCZOS) for c in range(4)]
    Image.merge("RGBA", out).save(path)


# ----------------------------------------------------------------------------------------------
# contact sheet

# The helmet at rest as the game draws it: how far the brow (top) and the chin piece (bottom) reach
# into the picture at 128 samples across, in 1/10000 of the picture height (the live rim measurement
# that runtime-assets/source/ui-visor/author-visor.py draws its rim mask from).
RIM_TOP_BAND = (
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 28, 28, 65, 65, 102, 102,
    138, 139, 171, 185, 185, 222, 222, 259, 259, 306, 306, 343, 343, 379, 380, 412,
    417, 463, 463, 481, 518, 519, 565, 565, 584, 602, 606, 639, 639, 671, 676, 704,
    722, 727, 759, 759, 778, 778, 778, 796, 796, 796, 796, 796, 801, 815, 815, 815,
    815, 815, 815, 815, 815, 815, 815, 815, 815, 815, 797, 778, 778, 741, 741, 727,
    722, 704, 676, 657, 639, 639, 620, 602, 583, 565, 537, 519, 519, 486, 481, 463,
    424, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222, 222,
    222, 222, 183, 65, 28, 28, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
RIM_CHIN = (
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    0, 0, 0, 42, 83, 120, 157, 201, 259, 296, 340, 403, 454, 500, 542, 574,
    621, 662, 704, 713, 759, 778, 796, 833, 852, 852, 870, 877, 898, 917, 917, 898,
    898, 898, 898, 870, 852, 833, 815, 796, 778, 731, 713, 676, 657, 621, 592, 556,
    519, 500, 454, 417, 380, 361, 301, 278, 240, 181, 139, 102, 55, 19, 0, 0,
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)

LAMP = (0.68, 0.40)
GAME = (860, 520)
BIG = (2560, 1440)


def to_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def resample(a, w, h):
    """A channel as the game samples it at w x h: area filtering when shrinking (mips), bilinear when growing."""
    im = Image.fromarray(a.astype(np.float32), "F")
    return np.asarray(im.resize((w, h), Image.BOX if w < a.shape[1] else Image.BILINEAR), dtype=np.float64)


def grid(w, h):
    y, x = np.mgrid[0:h, 0:w].astype(np.float64) + 0.5
    return x / w, y / h


def frame(w, h):
    """Helmet coverage and the brow and chin edges (texel rows from the top) at w x h."""
    at = (np.arange(128) + 0.5) / 128
    u = (np.arange(w) + 0.5) / w
    top = np.interp(u, at, RIM_TOP_BAND) * 1e-4 * h
    chin = h - np.interp(u, at, RIM_CHIN) * 1e-4 * h
    y = np.arange(h, dtype=np.float64)[:, None] + 0.5
    cover = np.maximum(np.clip(top[None, :] - y + 0.5, 0.0, 1.0), np.clip(y + 0.5 - chin[None, :], 0.0, 1.0))
    return cover, top, chin


def lamp_view(m, w, h):
    R, G, B = (resample(m[..., c], w, h) for c in range(3))
    u, v = grid(w, h)
    d = np.hypot((u - LAMP[0]) * w / h, v - LAMP[1])
    halo = 0.60 * np.exp(-(d / 0.17) ** 2)
    warm = np.array([1.0, 0.84, 0.62])
    scene = (0.004 + 0.010 * v)[..., None] * np.array([0.7, 0.8, 1.0]) \
        + (5.0 * np.exp(-0.5 * (d / 0.007) ** 2) + 0.10 * halo)[..., None] * warm
    return scene + (halo * (0.9 * R + 1.4 * G + 0.6 * B))[..., None] * warm


def daylight(w, h):
    u, v = grid(w, h)
    rng = np.random.default_rng(7)
    lo = gblur(rng.standard_normal((h // 6 + 1, w // 6 + 1)), 4.0)
    lo = resample(lo / lo.std(), w, h)
    horizon = 0.60 + 0.025 * np.sin(u * 7.0) + 0.012 * lo
    sky = np.array([0.30, 0.38, 0.52]) + (v / 0.6)[..., None] * np.array([0.25, 0.22, 0.16])
    ground = (np.array([0.075, 0.072, 0.060]) * (1.0 + 0.25 * lo)[..., None]) * (1.0 + 0.6 * (v - 0.6))[..., None]
    k = smoothstep(-0.006, 0.006, v - horizon)[..., None]
    return sky * (1.0 - k) + ground * k


def sheen_view(m, w, h):
    R, G, B = (resample(m[..., c], w, h) for c in range(3))
    u, v = grid(w, h)
    x = (u - 0.62) * w / h
    nrm = np.array([1.0, -0.45]) / math.hypot(1.0, 0.45)
    dl = x * nrm[0] + (v - 0.35) * nrm[1]
    sheen = 0.40 * np.exp(-0.5 * (dl / 0.12) ** 2)
    return daylight(w, h) * (1.0 + 0.25 * sheen[..., None]) + (sheen * (0.5 * R + 0.8 * G + 0.4 * B))[..., None]


def grime_view(m, w, h):
    A = resample(m[..., 3], w, h)
    _, top, chin = frame(w, h)
    y = np.arange(h, dtype=np.float64)[:, None] + 0.5
    band = 0.06 * h
    below = (top[None, :] > 0.5) * smoothstep(-1.0, 0.0, y - top) * (1.0 - smoothstep(0.0, band, y - top))
    above = (chin[None, :] < h - 0.5) * smoothstep(-1.0, 0.0, chin - y) * (1.0 - smoothstep(0.0, band, chin - y))
    g = (A * np.maximum(below, above))[..., None]
    return daylight(w, h) * (1.0 - 0.55 * g) + 0.05 * g * np.array([0.9, 0.75, 0.5])


def shown(lin, w, h, with_frame=True):
    img = to_srgb(lin)
    if with_frame:
        img = img * (1.0 - frame(w, h)[0])[..., None]
    return Image.fromarray(np.floor(img * 255.0 + 0.5).astype(np.uint8), "RGB")


def raw_panel(m, w, h):
    tiles = Image.new("RGB", (w, h), (24, 24, 24))
    tw, th = w // 2, (w // 2) * 9 // 16
    draw = ImageDraw.Draw(tiles)
    for i, name in enumerate("RGBA"):
        a = resample(m[..., i], tw, th)
        tile = Image.fromarray(np.floor(np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8), "L").convert("RGB")
        x, y = (i % 2) * tw, (i // 2) * (th + 18)
        tiles.paste(tile, (x, y + 18))
        draw.text((x + 4, y + 2), name, fill=(255, 255, 255))
    return tiles


def contact_sheet(map_path, path):
    m = np.asarray(Image.open(map_path), dtype=np.float64) / 255.0
    gw, gh = GAME
    bw, bh = BIG
    big = lamp_view(m, bw, bh)
    cx, cy = int(LAMP[0] * bw) - gw // 2, int(LAMP[1] * bh) - gh // 2
    flat = daylight(gw, gh)
    panels = [
        ("(a) lamp halo, 860 x 520", shown(lamp_view(m, gw, gh), gw, gh)),
        ("(a) lamp halo, 2560 x 1440, 860 x 520 window at 1:1 around the lamp", shown(big, bw, bh).crop((cx, cy, cx + gw, cy + gh))),
        ("(b) daylight sheen band, 860 x 520", shown(sheen_view(m, gw, gh), gw, gh)),
        ("(c) grime only, 6 % band under the brow and above the chin", shown(grime_view(m, gw, gh), gw, gh)),
        ("(d) flat light, no halo or sheen", shown(flat, gw, gh)),
        ("(e) raw channels R G B A", raw_panel(m, gw, gh)),
    ]
    label = 24
    sheet = Image.new("RGB", (2 * gw + 30, 3 * (gh + label + 10) + 10), (40, 40, 40))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.load_default(size=16)
    except TypeError:
        font = ImageFont.load_default()
    for i, (text, img) in enumerate(panels):
        x, y = 10 + (i % 2) * (gw + 10), 10 + (i // 2) * (gh + label + 10)
        draw.text((x, y), text, fill=(235, 235, 235), font=font)
        sheet.paste(img, (x, y + label))
    sheet.save(path)
    return m


def report(path, m):
    with open(path, "rb") as f:
        head = f.read(33)
    w, h, depth, colour = struct.unpack(">IIBB", head[16:26])
    channels = {0: 1, 2: 3, 4: 2, 6: 4}[colour]
    print("WEAR %s %dx%d depth %d channels %d" % (path, w, h, depth, channels))
    for i, name in enumerate("RGBA"):
        c = m[..., i]
        print("WEAR %s above 0.1 %.2f%% mean %.4f max %.3f" % (name, 100.0 * (c > 0.1).mean(), c.mean(), c.max()))


def main():
    out = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "visor", "helmet")
    os.makedirs(out, exist_ok=True)
    map_path = os.path.join(out, "wear.png")
    author_map(map_path)
    if len(sys.argv) > 2:
        m = contact_sheet(map_path, sys.argv[2])
    else:
        m = np.asarray(Image.open(map_path), dtype=np.float64) / 255.0
    report(map_path, m)


if __name__ == "__main__":
    main()
