"""Authors the Immersive visor HUD assets (#1954): the element meshes and the sprite sheet.

    python author-immersive-hud.py --work <scratch dir> [--blender <blender.exe>] [--no-sheet] [--single-sprites] [--out <root>]

Writes, relative to runtime-assets/source/ui-themes/ (or --out):
    immersive/hud-elements.blend           every element, one collection each, one object per part
    immersive/hud-parts.tsv                one row per object: counts, box, fill range, strokes and their alphas
    mesh/Immersive/<element>.fbx           one file per element, one mesh object per part
    sprites/Immersive/hud-sprites.png      the sprite sheet, 8-bit sRGB, straight alpha
    sprites/Immersive/hud-sprites.rects.tsv, borders.tsv
    sprites/Immersive/<name>.png           with --single-sprites: every sprite cut from the sheet as its own file,
                                           and its row in borders.tsv

Needs Python 3.10+ with numpy, shapely 2.1+ (constrained Delaunay) and Pillow, and Blender 4.2+ (made with 5.1.1) as
--blender, the BLENDER environment variable or "blender" on PATH. Blender runs immersive_blender.py beside this file.
Geometry is deterministic. The sheet is an EEVEE render (32 samples); the FBX files carry a time stamp.

Spaces
    frame px   the visor frame's 2560 x 1440 canvas, origin top left, y down (VisorFrameRim / VisorFrameLayout).
    design px  the layout space the look was picked in: screen px of the stage 1b stills. DESIGN_FIT carries it
               to frame px, so nothing moved since the pick. Sizes: x / AX, y / AY, stroke widths / sqrt(AX AY).

Mesh contract (coordinator, 2026-11-13)
    position   x = frame x, y = -frame y, z = depth in frame px away from the eye (0 on the frame plane): the
               ShapePart convention of VisorFrameInk. Absolute parts sit where they are drawn; relative parts
               sit about their own origin (hud-parts.tsv says which and where the origin is).
    colour     straight alpha, 8-bit, RGB sRGB-encoded, never divided or multiplied by alpha.
               ink (band 1)   RGB = the colour's own bytes, alpha = 0.95 x level
               halo (band 2)  RGB = the colour's bytes, alpha = the ring's light gain
               edge (band 0)  black, alpha = 0.72 (weaker under level 0.35), fading out over the last px
    uv         the sprite sheet (v up); every stroke sits on the white block. The game ignores it for strokes.
    uv2.x      0..1 along a part that fills (0 at the empty end), linear in frame x between the two ends in
               hud-parts.tsv, not clamped (end caps run slightly below 0 and above 1). 0 on other parts.
               A part that fills is cut across at most every 4 frame px. A mark drawn into a part that fills
               with its own place (the stamina runner, place 0) carries that place on every vertex, uncut.
    uv2.y      band: 0 dark edge, 1 ink, 2 halo, 3 glow. The three vertices of a triangle share one band.
    glow       the top line's parts (vitals, contract) carry band 3: their own ink (band 1) blurred by a
               Gaussian of GLOW_SIGMA, times GLOW_GAIN, capped at GLOW_CAP, times GLOW_SCAN (the scan lines' mean
               brightness at light 1, which the glow takes as a flat factor), on a vertex grid: rows GLOW_STEP apart,
               columns GLOW_STEP apart, or on every GLOW_CUTS-th cut line of a part that fills (so the fill hides it
               with the ink). RGB the stroke's colour, uv2.x the stroke's place. The bytes are the look at light 1.
    triangles  in draw order inside an object: dark edge, glow, then light. Front faces are clockwise seen
               from the eye (Unity); the globe is a solid of ribbons and shows both sides. Unity renumbers the
               vertices on import and keeps the triangle order. Objects of one file draw in the order of
               hud-parts.tsv; a later absolute object's dark edge is cut away where an earlier one's ink lies.
    levels     a part is authored at one level. To show it at level L instead: multiply the alpha of bands 1 and 2
               by L / authored level, of band 0 by min(1, L / 0.35) / min(1, authored level / 0.35), and of band 3
               by L / authored level, at most GLOW_CAP x GLOW_SCAN.
    relative   single marks the game places (pips, carets, ticks, blocks, the warning triangle, the utility
               outline) are not bent or sheared: design sizes carried to frame px, about the origin named in
               hud-parts.tsv. The globe is in units of one frame px of y in every direction.
"""
import argparse
import json
import math
import os
import shutil
import subprocess
import numpy as np
import shapely
from shapely.geometry import Point, Polygon, LineString, LinearRing, box
from shapely.ops import unary_union
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))

# ---------------------------------------------------------------- the look's numbers
E_PX = 2.2            # how far the dark edge reaches beyond the ink, frame px
E_ALPHA = 0.72        # how much of the scene the dark edge takes away
E_FULL_LEVEL = 0.35   # strokes at or above this level get the full edge; dimmer ones a weaker edge
INK_MAX = 0.95        # ImmersiveStyle.InkAlphaMax
SIGMA = 3.5           # ImmersiveStyle.GlowBlurPx
GAIN = 0.33           # GlowGain 0.55 x GlowMix 0.6
HALO_RINGS = (3.2, 7.0, 12.0)
BAND_EDGE, BAND_INK, BAND_HALO, BAND_GLOW = 0.0, 1.0, 2.0, 3.0
CUT_PX = 4.0          # a part that fills is cut across at most this often, frame px

# The top line (vitals and contract card, candidate L): every stroke TOP_LINE_WEIGHT times the rest of the
# HUD's, its icons (the cross and the runner) half that change; its glow at Immersive light 1 is as tight as the
# halo (the same 3.5 px blur), low in strength, under fine faint scan lines.
TOP_LINE_WEIGHT = 1.75
TOP_LINE_ICON = 1.0 + (TOP_LINE_WEIGHT - 1.0) / 2.0
GLOW_SIGMA = 3.5      # frame px
GLOW_GAIN = 0.71
GLOW_CAP = 0.22
# The scan lines at light 1 (dip 0.25, a 0.3 px band and 0.9 px ramps every 3 px) leave 1 - 0.25 (0.3 + 0.9) / 3 of
# the brightness on average; the glow's mesh cannot follow the drifting lines, so it takes that mean.
GLOW_SCAN = 1.0 - 0.25 * (0.3 + 0.9) / 3.0
GLOW_STEP = 2.0       # frame px between glow rows, and between columns of a part that does not fill
GLOW_CUTS = 1         # a part that fills has a glow column on every cut line (at most CUT_PX apart)
GLOW_FLOOR = 1.0 / 255.0  # a grid cell whose corners are all below this is left out
GLOW_SS = 2           # samples per frame px where the light is drawn before the blur

SHEET_W, SHEET_H = 512, 256
MARG, TEX = 8.0, 2.0                   # sprite margin in design px; texels per design px
WHITE_UV = (4.0 / SHEET_W, 1.0 - 4.0 / SHEET_H)

# design px -> frame px: x' = (x - BX) / AX, y' = (y - BY) / AY (the stage 1b stills' frame fit)
AX, BX, AY, BY = 0.9220, 100.1, 0.9846, 12.5
STROKE_K = math.sqrt(AX * AY)


def fx(d):
    """A design length across, in frame px."""
    return d / AX


def fy(d):
    """A design length down, in frame px."""
    return d / AY


def fw(d):
    """A design stroke width, in frame px."""
    return d / STROKE_K


def srgb_to_lin(c):
    c = np.asarray(c, np.float64)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


def lin_to_srgb(c):
    c = np.clip(np.asarray(c, np.float64), 0.0, 1.0)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)


def rgb8(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], np.float64) / 255.0


# sRGB-encoded, as the game's ink writes them
INK, ACCENT, WARN, WHITE = rgb8('BEE5FB'), rgb8('3AA8FF'), rgb8('FFC21A'), rgb8('FFFFFF')
COLOUR_NAMES = {'BEE5FB': 'ink', '3AA8FF': 'accent', 'FFC21A': 'warning', 'FFFFFF': 'white'}


def edge_level(lv):
    return min(1.0, lv / E_FULL_LEVEL)


def _phi(x):
    return 0.5 * (1.0 + math.erf(x / math.sqrt(2.0)))


def ink_reach(w):
    """Half the width of the ink's soft rim, frame px."""
    return min(0.5, 0.4 * w)


def halo_alpha(w, lv, s):
    """The halo's light gain at offset s from a stroke of width w at level lv: a Gaussian of the stroke,
    faded out linearly between the last two rings."""
    peak = GAIN * (2.0 * _phi(w / (2.0 * SIGMA)) - 1.0) * lv
    var = 2.0 * (SIGMA * SIGMA + w * w / 12.0)
    last, fade0 = HALO_RINGS[-1], HALO_RINGS[-2]
    s = np.asarray(s, np.float64)
    return peak * np.exp(-np.square(np.maximum(s, -w / 2) + w / 2) / var) * np.clip((last - s) / (last - fade0), 0.0, 1.0)


# ---------------------------------------------------------------- the visor's lines in design px
# Measured on the stage 1b stills. The compass base line runs COMPASS_GAP px below the brow lip.
_COMPASS = [(720, 144), (780, 152), (840, 160), (900, 168), (960, 176), (1020, 184), (1080, 190), (1140, 192),
            (1200, 194), (1260, 194), (1320, 196), (1440, 196), (1500, 190), (1560, 183), (1620, 175),
            (1680, 167), (1740, 159), (1800, 152)]
COMPASS_GAP = 97


def _table(points, slope_left, slope_right, offset=0.0):
    xs = np.array([p[0] for p in points], np.float32)
    ys = np.array([p[1] for p in points], np.float32) + offset

    def f(x):
        x = np.asarray(x, np.float32)
        y = np.interp(x, xs, ys)
        y = np.where(x < xs[0], ys[0] + slope_left * (x - xs[0]), y)
        y = np.where(x > xs[-1], ys[-1] + slope_right * (x - xs[-1]), y)
        return y.astype(np.float32)
    return f


brow = _table(_COMPASS, 0.133, -0.125, -COMPASS_GAP)


def chin(x):
    """The hotbar's own arc with straight wings beside it: the glass's lower reference line."""
    x = np.asarray(x, np.float32)
    y = 1299 + 5.35e-4 * (np.clip(x, 940, 1620) - 1265) ** 2
    return (y + 0.21 * (np.maximum(x - 1620, 0) + np.maximum(940 - x, 0))).astype(np.float32)


B0, C0, EYE = float(brow(1280)), float(chin(1280)), 720.0


def between(x, yq):
    """Design y of the visor line that passes y = yq at x = 1280: flat at eye height, the rim's curve at the rim."""
    x = np.asarray(x, np.float64)
    yq = np.asarray(yq, np.float64)
    top = yq + (EYE - yq) / (EYE - B0) * (np.asarray(brow(x), np.float64) - B0)
    bot = yq + (yq - EYE) / (C0 - EYE) * (np.asarray(chin(x), np.float64) - C0)
    return np.where(yq < EYE, top, bot)


def design_to_frame(x, y):
    return (np.asarray(x, np.float64) - BX) / AX, (np.asarray(y, np.float64) - BY) / AY


# ---------------------------------------------------------------- flat shapes
def s_line(x0, y0, x1, y1, w):
    return LineString([(x0, y0), (x1, y1)]).buffer(w / 2.0, cap_style='flat')


def s_polyline(pts, w, closed=False):
    if closed:
        return LinearRing(pts).buffer(w / 2.0, join_style='round', quad_segs=2)
    return LineString(pts).buffer(w / 2.0, cap_style='flat', join_style='round', quad_segs=2)


def s_poly(pts):
    p = Polygon(pts)
    return p if p.is_valid else p.buffer(0)


def s_rect(x0, y0, x1, y1, width=None, radius=0.0):
    x0, x1 = min(x0, x1), max(x0, x1)
    y0, y1 = min(y0, y1), max(y0, y1)

    def rr(a0, b0, a1, b1, r):
        r = max(0.0, min(r, (a1 - a0) / 2.0, (b1 - b0) / 2.0))
        if r <= 0.01:
            return box(a0, b0, a1, b1)
        return box(a0 + r, b0 + r, a1 - r, b1 - r).buffer(r, quad_segs=8)
    outer = rr(x0, y0, x1, y1, radius)
    if width is None or x1 - x0 <= 2 * width or y1 - y0 <= 2 * width:
        return outer
    return outer.difference(rr(x0 + width, y0 + width, x1 - width, y1 - width, max(0.0, radius - width)))


def s_ellipse(cx, cy, rx, ry, width=None, n=48):
    def ring(ax, ay):
        return Polygon([(cx + ax * math.cos(2 * math.pi * i / n), cy + ay * math.sin(2 * math.pi * i / n)) for i in range(n)])
    outer = ring(rx, ry)
    if width is None or rx <= width or ry <= width:
        return outer
    return outer.difference(ring(rx - width, ry - width))


def map_shape(shape, fn, step=10.0):
    """Cut long edges into steps, then move every vertex with fn(x array, y array) -> (x, y)."""
    g = shapely.segmentize(shape, step)

    def tr(xy):
        x, y = fn(xy[:, 0], xy[:, 1])
        return np.stack([x, y], 1)
    out = shapely.transform(g, tr)
    return out if out.is_valid else out.buffer(0)


# ---------------------------------------------------------------- the mesher
def _polys(g):
    if g is None or g.is_empty:
        return []
    if isinstance(g, Polygon):
        return [g] if g.area > 1e-7 else []
    if hasattr(g, 'geoms'):
        return [p for q in g.geoms for p in _polys(q)]
    return []


def _triangulate(poly):
    """Constrained Delaunay, no added points: ear clipping put whole triangles on one ring of a curved band,
    which flattened the edge and halo ramps into facets."""
    xy = shapely.get_coordinates(shapely.constrained_delaunay_triangles(poly))
    if len(xy) == 0:
        return np.zeros((0, 2)), np.zeros((0, 3), np.int64)
    flat = xy.reshape(-1, 4, 2)[:, :3].reshape(-1, 2)
    verts, inv = np.unique(flat, axis=0, return_inverse=True)
    return verts, inv.reshape(-1, 3).astype(np.int64)


def _offsets(verts, inner, s_in, outer, s_out):
    """Each vertex of a band lies on one of its two rings and takes that ring's offset from the ink outline.
    A vertex on neither (where a hole or a cut passes) takes its share of the way between them."""
    if len(verts) == 0:
        return np.zeros(0)
    if inner is None or inner.is_empty:
        return np.full(len(verts), float(s_out))
    pts = shapely.points(verts)
    d_in = shapely.distance(pts, inner.boundary)
    d_out = shapely.distance(pts, outer.boundary)
    share = d_in / np.maximum(d_in + d_out, 1e-9)
    return np.where(d_in < 1e-6, float(s_in), np.where(d_out < 1e-6, float(s_out), s_in + (s_out - s_in) * share))


def _buf(shape, s):
    return shape if s == 0 else shape.buffer(s, join_style='mitre', mitre_limit=2.0)


def _gauss_blur(img, sigma):
    """A separable Gaussian over 4 sigma either side (OpenCV's reach for float images), zero outside."""
    r = int(math.ceil(4.0 * sigma))
    k = np.exp(-0.5 * np.square(np.arange(-r, r + 1) / sigma))
    k /= k.sum()
    out = np.apply_along_axis(lambda m: np.convolve(m, k, 'same'), 0, img)
    return np.apply_along_axis(lambda m: np.convolve(m, k, 'same'), 1, out)


class Mesh:
    """Triangles in draw order: every stroke's dark edge, the glow (when asked), then every stroke's light.
    Vertex rows: position (x, y down, z away), colour (sRGB RGB, straight alpha, 0..1), uv (sheet), uv2 (along, band)."""

    def __init__(self, along=None, cut=None):
        """along(x, y) -> uv2.x. cut: (x0, step): cut every region across at x0 + k step."""
        self.layers = {'edge': [], 'glow': [], 'light': []}
        self.lit = []          # (place, colour) and the vertices, colours and triangles of every ink region
        self.along = along or (lambda x, y: np.zeros(len(x)))
        self.cut = cut
        self.flat = True

    def add(self, layer, v, c, t, band, place=None):
        if len(t) == 0:
            return
        v = np.asarray(v, np.float64)
        if v.shape[1] == 2:
            v = np.concatenate([v, np.zeros((len(v), 1))], 1)
        elif np.abs(v[:, 2]).max() > 1e-9:
            self.flat = False
        uv = np.tile(np.array(WHITE_UV), (len(v), 1))
        along = np.full(len(v), float(place)) if place is not None else np.asarray(self.along(v[:, 0], v[:, 1]), np.float64)
        uv2 = np.stack([along, np.full(len(v), float(band))], 1)
        self.layers[layer].append((v, np.asarray(c, np.float64), uv, uv2, np.asarray(t, np.int64)))
        if band == BAND_INK:
            self.lit.append(((place, tuple(np.round(np.asarray(c)[0, :3], 6))), v, np.asarray(c, np.float64), np.asarray(t, np.int64)))

    def glow(self):
        """Band 3 from the ink drawn so far (the module notes): one grid for each place and colour of the strokes."""
        groups = {}
        for key, v, c, t in self.lit:
            groups.setdefault(key, []).append((v, c, t))
        for (place, rgb), entries in groups.items():
            self._glow(place, np.array(rgb), entries)

    def _glow(self, place, rgb, entries):
        pts = np.concatenate([v[:, :2] for v, _, _ in entries])
        reach = 4.0 * GLOW_SIGMA + GLOW_STEP
        lo = np.floor(pts.min(0) - reach)
        n = (np.ceil(pts.max(0) + reach) - lo).astype(int)
        ss = GLOW_SS
        acc = np.zeros((n[1] * ss, n[0] * ss))
        for v, c, t in entries:
            p, a = (v[:, :2] - lo) * ss, c[:, 3]
            for tri in t:
                q = p[tri]
                x0, y0 = np.floor(q.min(0)).astype(int)
                x1, y1 = np.ceil(q.max(0)).astype(int) + 1
                d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
                if abs(d) < 1e-12:
                    continue
                xs, ys = np.meshgrid(np.arange(x0, x1) + 0.5, np.arange(y0, y1) + 0.5)
                l0 = ((q[1, 1] - q[2, 1]) * (xs - q[2, 0]) + (q[2, 0] - q[1, 0]) * (ys - q[2, 1])) / d
                l1 = ((q[2, 1] - q[0, 1]) * (xs - q[2, 0]) + (q[0, 0] - q[2, 0]) * (ys - q[2, 1])) / d
                l2 = 1.0 - l0 - l1
                inside = (l0 >= -1e-9) & (l1 >= -1e-9) & (l2 >= -1e-9)
                sub = acc[y0:y1, x0:x1]
                np.maximum(sub, np.where(inside, l0 * a[tri[0]] + l1 * a[tri[1]] + l2 * a[tri[2]], 0.0), out=sub)
        g = np.clip(_gauss_blur(acc.reshape(n[1], ss, n[0], ss).mean((1, 3)), GLOW_SIGMA) * GLOW_GAIN, 0.0, GLOW_CAP) * GLOW_SCAN
        if place is None and self.cut is not None:
            cx, step = self.cut[0], self.cut[1] * GLOW_CUTS
            gx = cx + np.arange(math.floor((lo[0] - cx) / step), math.ceil((lo[0] + n[0] - cx) / step) + 1) * step
        else:
            gx = lo[0] + np.arange(0.0, n[0] + 1e-9, GLOW_STEP)
        gy = lo[1] + np.arange(0.0, n[1] + 1e-9, GLOW_STEP)
        # bilinear between pixel centres, nothing outside the blurred box
        fx_, fy_ = np.clip(gx - lo[0] - 0.5, 0.0, n[0] - 1.0), np.clip(gy - lo[1] - 0.5, 0.0, n[1] - 1.0)
        ix, iy = np.minimum(fx_.astype(int), n[0] - 2), np.minimum(fy_.astype(int), n[1] - 2)
        tx, ty = fx_ - ix, fy_ - iy
        top = g[iy][:, ix] * (1 - tx) + g[iy][:, ix + 1] * tx
        bot = g[iy + 1][:, ix] * (1 - tx) + g[iy + 1][:, ix + 1] * tx
        val = top * (1 - ty)[:, None] + bot * ty[:, None]
        cell = np.maximum(np.maximum(val[:-1, :-1], val[:-1, 1:]), np.maximum(val[1:, :-1], val[1:, 1:])) >= GLOW_FLOOR
        if not cell.any():
            return
        node = np.zeros(val.shape, bool)
        for dj in (0, 1):
            for di in (0, 1):
                node[dj:dj + cell.shape[0], di:di + cell.shape[1]] |= cell
        index = np.full(val.shape, -1, np.int64)
        index[node] = np.arange(int(node.sum()))
        jj, ii = np.nonzero(node)
        verts = np.stack([gx[ii], gy[jj]], 1)
        cols = np.concatenate([np.tile(rgb, (len(jj), 1)), val[jj, ii][:, None]], 1)
        cj, ci = np.nonzero(cell)
        a, b, c2, d2 = index[cj, ci], index[cj, ci + 1], index[cj + 1, ci + 1], index[cj + 1, ci]
        tris = np.concatenate([np.stack([a, b, c2], 1), np.stack([a, c2, d2], 1)])
        self.add('glow', verts, cols, tris, BAND_GLOW, place)

    def _pieces(self, region):
        if self.cut is None or region.is_empty:
            return _polys(region)
        x0, step = self.cut
        lo, _, hi, _ = region.bounds
        k0, k1 = math.floor((lo - x0) / step), math.ceil((hi - x0) / step)
        out = []
        for k in range(k0, k1):
            out += _polys(region.intersection(box(x0 + k * step, -1e6, x0 + (k + 1) * step, 1e6)))
        return out

    def _region(self, layer, region, value, band, inner, s_in, outer, s_out, place=None):
        for p in (_polys(region) if place is not None else self._pieces(region)):
            v, t = _triangulate(p)
            if len(t):
                self.add(layer, v, value(_offsets(v, inner, s_in, outer, s_out)), t, band, place)

    def shape(self, shape, col=INK, lv=1.0, w=2.4, edge=True, halo=True, keep_out=None, place=None):
        """shape: the ink's outline in frame px. w: its nominal stroke width (sets the halo). keep_out: where
        this stroke's dark edge must not go (the ink of objects drawn before it). place: the fill place of every
        vertex of this stroke, uncut; None takes the part's place along x."""
        if shape is None or shape.is_empty:
            return
        if not shape.is_valid:
            shape = shape.buffer(0)
        col = np.asarray(col, np.float64)
        f = ink_reach(w)
        ea = E_ALPHA * edge_level(lv)
        if edge and ea > 0:
            def edge_value(s):
                a = ea * np.clip(E_PX + 0.5 - s, 0.0, 1.0)
                return np.concatenate([np.zeros((len(s), 3)), a[:, None]], 1)
            g0, g1 = _buf(shape, E_PX - 0.5), _buf(shape, E_PX + 0.5)
            full, ramp = g0, g1.difference(g0)
            if keep_out is not None and not keep_out.is_empty:
                full, ramp = full.difference(keep_out), ramp.difference(keep_out)
            self._region('edge', full, edge_value, BAND_EDGE, None, 0.0, g0, E_PX - 0.5, place)
            self._region('edge', ramp, edge_value, BAND_EDGE, g0, E_PX - 0.5, g1, E_PX + 0.5, place)

        def light_value(s):
            # on the ink: 0.95 x level. From the rim's outer side outward: the halo's gain there (0 without a halo).
            a = np.where(s <= -f + 1e-6, INK_MAX * lv, halo_alpha(w, lv, s) if halo else 0.0)
            return np.concatenate([np.tile(col, (len(s), 1)), a[:, None]], 1)
        rings = [-f, f] + (list(HALO_RINGS) if halo else [])
        prev = _buf(shape, rings[0])
        self._region('light', prev, light_value, BAND_INK, None, 0.0, prev, rings[0], place)
        for i, (a, r) in enumerate(zip(rings[:-1], rings[1:])):
            cur = _buf(shape, r)
            self._region('light', cur.difference(prev), light_value, BAND_INK if i == 0 else BAND_HALO, prev, a, cur, r, place)
            prev = cur

    def arrays(self):
        """(v, c, uv, uv2, t): colours rounded to bytes, identical vertices merged, flat triangles wound
        counter-clockwise on screen (y down), which the FBX import turns into Unity's clockwise front faces."""
        vs, cs, us, bs, ts, n = [], [], [], [], [], 0
        for layer in ('edge', 'glow', 'light'):
            for v, c, uv, uv2, t in self.layers[layer]:
                vs.append(v); cs.append(c); us.append(uv); bs.append(uv2); ts.append(t + n)
                n += len(v)
        if not vs:
            return np.zeros((0, 3)), np.zeros((0, 4)), np.zeros((0, 2)), np.zeros((0, 2)), np.zeros((0, 3), np.int64)
        v, c, uv, uv2, t = (np.concatenate(a) for a in (vs, cs, us, bs, ts))
        c = np.floor(np.clip(c, 0.0, 1.0) * 255.0 + 0.5) / 255.0
        rows = np.round(np.concatenate([v, c, uv, uv2], 1), 5)
        _, first, inv = np.unique(rows, axis=0, return_index=True, return_inverse=True)
        order = np.sort(first)                       # keep the order of first appearance
        rank = np.empty(len(first), np.int64)
        rank[np.argsort(first)] = np.arange(len(first))
        t = rank[inv.reshape(-1)][t]
        v, c, uv, uv2 = v[order], c[order], uv[order], uv2[order]
        t = t[(t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])]
        if self.flat:
            p0, p1, p2 = v[t[:, 0]], v[t[:, 1]], v[t[:, 2]]
            area2 = (p1[:, 0] - p0[:, 0]) * (p2[:, 1] - p0[:, 1]) - (p2[:, 0] - p0[:, 0]) * (p1[:, 1] - p0[:, 1])
            t = t[np.abs(area2) > 1e-9]
            flip = area2[np.abs(area2) > 1e-9] > 0
            t[flip] = t[flip][:, [0, 2, 1]]
        return v, c, uv, uv2, t


# ---------------------------------------------------------------- parts and elements
class Part:
    """One object of an element: flat drawing calls, carried to frame px by its mode.

    mode  ('gap', curve, inset): design px; y = curve(x) + inset + v      a constant gap to a rim line
          ('between', yc):       design px; the visor line through y = yc at x = 1280, plus v scaled the same way
          ('frame',):            frame px already, about the part's own origin: not bent, not sheared
    fill  (x0, x1) in the mode's x: the part fills along x from x0 to x1 (uv2.x runs 0..1 between them).
    twins names of earlier parts this one never shows together with (a fill and its rest): their ink does
          not cut this part's dark edge.
    placed_by  what the game places the part by, for hud-parts.tsv.
    glow  the part carries band 3, the top line's glow (the module notes)."""

    def __init__(self, name, mode=('frame',), fill=None, twins=(), placed_by='frame px as drawn', glow=False):
        self.name, self.mode, self.fill, self.twins, self.placed_by = name, mode, fill, tuple(twins), placed_by
        self.glow = glow
        self.prims = []
        self.relative = mode[0] == 'frame'

    def fwd(self, x, v):
        x = np.asarray(x, np.float64)
        v = np.asarray(v, np.float64)
        if self.mode[0] == 'gap':
            return np.asarray(self.mode[1](x), np.float64) + self.mode[2] + v
        return between(x, self.mode[1] + v)

    def _add(self, shape, col, lv, w, space='mode', **kw):
        """space: 'mode' (the part's design px, bent by its mode), 'design' (design px, already bent) or 'frame'."""
        if lv > 0:
            self.prims.append((shape, np.asarray(col, np.float64), float(lv), float(w), space, kw))

    def line(self, x0, v0, x1, v1, width=2.4, col=INK, lv=1.0):
        if abs(x1 - x0) + abs(v1 - v0) > 1e-6:
            self._add(s_line(x0, v0, x1, v1, width), col, lv, width)

    def polyline(self, pts, width=2.4, col=INK, lv=1.0, closed=False):
        self._add(s_polyline(pts, width, closed), col, lv, width)

    def poly(self, pts, col=INK, lv=1.0, w=4.0):
        self._add(s_poly(pts), col, lv, w)

    def rect(self, x0, v0, x1, v1, col=INK, lv=1.0, width=None, radius=0, w=None):
        if w is None:
            w = width if width is not None else min(abs(x1 - x0), abs(v1 - v0), 4.0)
        self._add(s_rect(x0, v0, x1, v1, width, radius), col, lv, w)

    def ellipse(self, cx, cv, rx, ry, col=INK, lv=1.0, width=None):
        self._add(s_ellipse(cx, cv, rx, ry, width), col, lv, width if width is not None else min(rx, ry, 4.0))

    def design_shape(self, shape, col=INK, lv=1.0, w=2.4, **kw):
        """A shape already bent, in design px."""
        self._add(shape, col, lv, w, space='design', **kw)

    def frame_shape(self, shape, col=INK, lv=1.0, w=2.4, **kw):
        """A shape in frame px, drawn as it is: not bent, not sheared, w in frame px."""
        self._add(shape, col, lv, w, space='frame', **kw)

    def bend(self, x, v):
        return design_to_frame(x, self.fwd(x, v))

    def _frame_prims(self):
        for shape, col, lv, w, space, kw in self.prims:
            if self.relative or space == 'frame':
                yield shape, col, lv, w, kw
            elif space == 'design':
                yield map_shape(shape, design_to_frame), col, lv, w / STROKE_K, kw
            else:
                yield map_shape(shape, self.bend), col, lv, w / STROKE_K, kw

    def ink(self):
        """Where this part's ink lies, frame px."""
        return unary_union([_buf(shape, ink_reach(w)) for shape, _, _, w, _ in self._frame_prims()] or [Polygon()])

    def fill_frame(self):
        if self.fill is None:
            return None
        return tuple(self.fill) if self.relative else ((self.fill[0] - BX) / AX, (self.fill[1] - BX) / AX)

    def strokes(self):
        """'colour width level: ink alpha, edge alpha, halo alpha at each ring' for every kind of stroke, as bytes."""
        seen = []
        for _, col, lv, w, kw in self._frame_prims():
            name = COLOUR_NAMES[''.join(f'{int(round(c * 255)):02X}' for c in col)]
            halo = [int(round(float(halo_alpha(w, lv, s)) * 255)) for s in (ink_reach(w),) + HALO_RINGS] if kw.get('halo', True) else []
            edge = int(round(E_ALPHA * edge_level(lv) * 255)) if kw.get('edge', True) else 0
            row = f'{name} w{w:.2f} lv{lv:.2f}: ink {int(round(INK_MAX * lv * 255))} edge {edge} halo {"/".join(map(str, halo)) or "-"}'
            if row not in seen:
                seen.append(row)
        return '; '.join(seen)

    def arrays(self, keep_out=None):
        ends = self.fill_frame()
        along = cut = None
        if ends:
            along = lambda x, y: (np.asarray(x, np.float64) - ends[0]) / (ends[1] - ends[0])
            cut = (ends[0], (ends[1] - ends[0]) / math.ceil((ends[1] - ends[0]) / CUT_PX))
        m = Mesh(along, cut)
        for shape, col, lv, w, kw in self._frame_prims():
            m.shape(shape, col, lv, w, keep_out=keep_out, **kw)
        if self.glow:
            m.glow()
        return m.arrays()


class RawPart:
    """A part whose arrays were built by hand (the globe): same face as Part."""

    def __init__(self, name, arrays, placed_by, strokes):
        self.name, self._arrays, self.placed_by, self._strokes = name, arrays, placed_by, strokes
        self.twins, self.relative, self.fill = (), True, None

    def ink(self):
        return Polygon()

    def fill_frame(self):
        return None

    def strokes(self):
        return self._strokes

    def arrays(self, keep_out=None):
        return self._arrays


class Element:
    """One FBX file: named parts in draw order."""

    def __init__(self, name, parts):
        self.name, self.parts = name, parts

    def meshes(self):
        """[(object name, part, arrays)]. An absolute part's dark edge is cut away where the ink of earlier
        absolute parts lies; relative parts are placed by the game and cut nothing."""
        out, inks = [], {}
        for part in self.parts:
            earlier = [] if part.relative else [g for name, g in inks.items() if name not in part.twins]
            out.append((f'{self.name}-{part.name}', part, part.arrays(unary_union(earlier) if earlier else None)))
            if not part.relative:
                inks[part.name] = part.ink()
        return out


# ---------------------------------------------------------------- glyphs
def bolt(g, cx, cv, h, col=INK, lv=1.0):
    pts = [(0.16, -0.5), (-0.36, 0.09), (-0.03, 0.09), (-0.16, 0.5), (0.36, -0.09), (0.03, -0.09)]
    g.poly([(cx + px * h, cv + py * h) for px, py in pts], col, lv)


def warn_tri(g, cx, cv, h, sx=1.0, sy=1.0, width=2.0, col=WARN, lv=1.0):
    w = h * 1.12
    g.polyline([(cx, cv - sy * h / 2), (cx + sx * w / 2, cv + sy * h / 2), (cx - sx * w / 2, cv + sy * h / 2)], width, col, lv, closed=True)
    g.line(cx, cv - sy * h * 0.17, cx, cv + sy * h * 0.17, width, col, lv)
    g.line(cx, cv + sy * h * 0.31, cx, cv + sy * h * 0.34, width * 1.2, col, lv)


# The runner, frame px about the point it hangs on (y down): a running figure mid-stride, leaning forward.
RUNNER_W = 3.0                                    # frame px: a 2 px solid core and a 1 px rim, the health line's weight
RUNNER_HEAD = ((3.20, -7.32), 2.5)                # centre, radius to the rim's middle (a 2 px solid core)
RUNNER_LIMBS = [
    [(1.60, -3.52), (-2.40, 2.98)],                     # torso, shoulder to hip
    [(1.20, -2.52), (5.40, 0.08), (8.20, -2.52)],       # front arm, bent up
    [(1.20, -2.52), (-2.80, -2.32), (-5.20, -5.12)],    # back arm, swung back
    [(-2.40, 2.98), (2.80, 5.48), (1.60, 10.98)],       # front leg: thigh forward, shin down
    [(-2.40, 2.98), (-4.80, 7.28), (-9.80, 8.68)],      # back leg, kicked back
]


def runner(g, ox, oy, width=RUNNER_W, col=INK, lv=1.0, place=None):
    """The runner hanging on the frame point (ox, oy), carried there as it is: not bent, not sheared; its strokes are
    `width` wide and its head's radius grows by half of the change. The head is its own stroke: drawn as one shape with
    the body, the gap at the neck would mesh as solid ink."""
    (hx, hy), r = RUNNER_HEAD
    g.frame_shape(Point(ox + hx, oy + hy).buffer(r + (width - RUNNER_W) / 2.0, quad_segs=4), col, lv, width, place=place)
    body = [LineString([(ox + x, oy + y) for x, y in limb]).buffer(width / 2.0, cap_style='round', join_style='round',
                                                                  quad_segs=2) for limb in RUNNER_LIMBS]
    g.frame_shape(unary_union(body), col, lv, width, place=place)


# ---------------------------------------------------------------- elements
def vitals():
    """Top left, on the brow line carried on past the compass: the tube (candidate L's V2). Two hairline
    rails hold a solid health core; the lower rail's lit length is the stamina, over the whole tube; end caps close it
    and three notches above it mark the quarters. Health and stamina are two full-length objects each: the fill shows
    where uv2.x is below the value, the rest where it is above. The upper rail is drawn into both health objects at one
    level, so it reads whole at every value. The runner, left of the tube under the health number, is drawn into both
    stamina objects at place 0: lit while stamina is above 0, dim when it is spent. Offsets and widths are frame px,
    off the track's centre line, straight up and down."""
    mode = ('gap', brow, COMPASS_GAP)
    x0, x1 = 252, 602
    k, ki = TOP_LINE_WEIGHT, TOP_LINE_ICON
    off, core, rail, slit = 5.0 + 3.0 * k, 2.1 * k, 1.26 * k, 2.4 * k
    static = Part('static', mode, glow=True)

    def track_y(xf):
        return float(static.bend(xf * AX + BX, 0.0)[1])

    xs = np.linspace(x0, x1, 36)
    cx, cy = (np.asarray(a, np.float64) for a in static.bend(xs, np.zeros_like(xs)))

    def rail_shape(dy, w):
        return LineString(list(zip(cx, cy + dy))).buffer(w / 2.0, cap_style='flat')

    for xf, lv in ((cx[0] - 3.0, 0.9), (cx[-1] + 3.0, 0.5)):
        y = track_y(xf)
        static.frame_shape(s_line(xf, y - off - 3.5, xf, y + off + 3.5, 2.31 * k), lv=lv, w=2.31 * k)
    for q in (0.25, 0.5, 0.75):
        xf = cx[0] + (cx[-1] - cx[0]) * q
        y = track_y(xf)
        static.frame_shape(s_line(xf, y - off - 2.5, xf, y - off - 7.0, 1.68 * k), lv=0.5, w=1.68 * k)
    ox, oy = (float(a) for a in static.bend(164, -1))
    arm, cw = fx(8), fw(3.0) * ki
    static.frame_shape(unary_union([s_line(ox - arm, oy, ox + arm, oy, cw), s_line(ox, oy - arm, ox, oy + arm, cw)]), lv=0.85, w=cw)
    health_fill = Part('health-fill', mode, fill=(x0, x1), glow=True)
    health_fill.frame_shape(s_poly(list(zip(cx, cy - core)) + list(zip(cx[::-1], cy[::-1] + core))), lv=1.0, w=2.0 * core)
    health_fill.frame_shape(rail_shape(-off, rail), lv=0.4, w=rail)
    health_rest = Part('health-rest', mode, fill=(x0, x1), twins=('health-fill',), glow=True)
    health_rest.frame_shape(rail_shape(-off, rail), lv=0.4, w=rail)
    rx = 147.5
    ry = track_y(rx) + off + 9.0
    stamina_fill = Part('stamina-fill', mode, fill=(x0, x1), glow=True)
    stamina_fill.frame_shape(rail_shape(off, slit), lv=0.82, w=slit)
    runner(stamina_fill, rx, ry, RUNNER_W * ki, lv=0.8, place=0.0)
    stamina_rest = Part('stamina-rest', mode, fill=(x0, x1), twins=('stamina-fill',), glow=True)
    stamina_rest.frame_shape(rail_shape(off, rail), lv=0.24, w=rail)
    runner(stamina_rest, rx, ry, RUNNER_W * ki, lv=0.3, place=0.0)
    return Element('vitals', [static, health_fill, health_rest, stamina_fill, stamina_rest])


UTILITY_BOX = 56.0       # design px, the utility slot's outer box
SELECTED_LINE = 3.6      # frame px, a selected hotbar cell's stroke (VisorFrameLayout)


def utility():
    """The utility slot's outline, not sheared: the outer box's bottom right corner is the origin. The selected
    outline is a selected hotbar cell's stroke (level 1, 3.6 frame px) on the same centre line."""
    by = 'origin = the outline box\'s bottom right corner (right edge x 0, bottom edge y 0); the game places and shears it like a cell'
    w, h, sw = fx(UTILITY_BOX), fy(UTILITY_BOX), fw(2.0)
    plain = Part('outline', placed_by=by)
    plain.rect(-w, -h, 0, 0, lv=0.62, width=sw)
    hot = Part('outline-selected', placed_by=by)
    grow = (SELECTED_LINE - sw) / 2.0
    hot.rect(-w - grow, -h - grow, grow, grow, lv=1.0, width=SELECTED_LINE)
    return Element('utility', [plain, hot])


CAP_RATIO = 0.698       # IBM Plex Mono: cap height / em


def mono_width(n, cap, spacing=0.0):
    """Design px of n characters of the HUD font at that cap height: a sample width where the game measures live text."""
    return n * (0.6 * cap / CAP_RATIO + spacing) - spacing


# The contract card's check boxes (candidate L's Q3): a box's side is this share of a checklist row's cap
# height (VisorContractCardTable.RowCap); its outline is the top line's 1.68 frame px hairline at TOP_LINE_WEIGHT.
BOX_SIDE = round(0.80 * 14.8, 2)
BOX_LINE = 1.68 * TOP_LINE_WEIGHT


def contract():
    """Top right, on the brow line (candidate L's Q3). The line fills from the left as the card prints; the
    ticks are drawn as placed. Check boxes and print carets are single marks about their own origin: the game places
    one box before each checklist row (open, done or failed, at the row's level; the side row's smaller) and one caret
    after the printed text."""
    mode = ('gap', brow, COMPASS_GAP)
    xa, xb = 2012, 2492
    w = 2.0 * TOP_LINE_WEIGHT
    line = Part('line', mode, fill=(xa, xb), glow=True)
    line.line(xa, 0, xb, 0, w, lv=0.72)
    start = Part('start-tick', mode, glow=True)
    start.line(xa, 0, xa, 9, w, lv=0.72)
    end = Part('end-tick', mode, glow=True)
    end.line(xb, 0, xb, 9, w, lv=0.72)
    by = 'origin = the mark\'s bottom left corner, on the text base line; not sheared'
    side = BOX_SIDE
    box_open = Part('box-open', placed_by=by, glow=True)
    box_open.frame_shape(s_rect(0, -side, side, 0, width=BOX_LINE), lv=1.0, w=BOX_LINE)
    box_done = Part('box-done', placed_by=by, glow=True)
    box_done.frame_shape(s_rect(0, -side, side, 0), lv=1.0, w=min(side, 4.0))
    box_failed = Part('box-failed', placed_by=by, glow=True)
    box_failed.frame_shape(s_rect(0, -side, side, 0, width=BOX_LINE), col=WARN, lv=1.0, w=BOX_LINE)
    i = 2.6 + BOX_LINE / 2.0
    cross_x = unary_union([s_line(i, -side + i, side - i, -i, BOX_LINE * 1.1), s_line(i, -i, side - i, -side + i, BOX_LINE * 1.1)])
    box_failed.frame_shape(cross_x, col=WARN, lv=1.0, w=BOX_LINE)
    caret_title = Part('caret-title', placed_by=by, glow=True)
    caret_title.rect(0, -fy(18), fx(9), 0, lv=1.0)
    caret_goal = Part('caret-goal', placed_by=by, glow=True)
    caret_goal.rect(0, -fy(13), fx(7), 0, lv=0.9)
    return Element('contract', [line, start, end, box_open, box_done, box_failed, caret_title, caret_goal])


def charge_bar():
    """Ten ticks above the slot of an item with a charge, at the selected slot's lit level. The game dims each
    tick (unlit, or a slot that is not selected)."""
    by = 'origin = the first tick\'s foot (its centre line, on the bar\'s base line); not sheared'
    parts = []
    for i in range(10):
        tick = Part(f'tick-{i}', placed_by=by)
        tick.line(i * fx(8), -fy(10), i * fx(8), 0, fw(2.2), lv=1.0)
        parts.append(tick)
    return Element('charge-bar', parts)


AMMO_SAMPLE = 2          # rounds in the sample: the shotgun's two


def ammo_bar():
    """One block per round above the slot of a gun, drawn for a capacity of two: each block once filled (at the
    selected slot's lit level) and once open. The block width follows the capacity at run time."""
    by = f'origin = the bar\'s left end on its base line; not sheared; sample capacity {AMMO_SAMPLE}'
    span, gap = 58.0, 5.0
    w = (span - (AMMO_SAMPLE - 1) * gap) / AMMO_SAMPLE
    parts = []
    for i in range(AMMO_SAMPLE):
        x = i * (w + gap)
        full = Part(f'filled-{i}', placed_by=by)
        full.rect(fx(x), -fy(10), fx(x + w), 0, lv=1.0)
        parts.append(full)
    for i in range(AMMO_SAMPLE):
        x = i * (w + gap)
        hollow = Part(f'open-{i}', placed_by=by)
        hollow.rect(fx(x), -fy(10), fx(x + w), 0, lv=0.3, width=fw(1.6))
        parts.append(hollow)
    return Element('ammo-bar', parts)


def warning():
    """The warning triangle that leads a warning line."""
    tri = Part('triangle', placed_by='origin = on the text base line, under the triangle\'s centre; the text starts 24.95 frame px '
                                     '(23 design px) to the right; not sheared')
    warn_tri(tri, 0.0, -fy(8), 21, sx=1 / AX, sy=1 / AY, width=fw(2.0))
    return Element('warning', [tri])


CHAT_PITCH, CHAT_X, CHAT_ROWS = 31.0, 70.0, 4
CHAT_TYPED = mono_width(len('on my way'), 13.5)


def chat():
    """Lower left, on the visor line through y 1150. Drawn for one sample state: four lines above a typed line.
    The spine's height follows the number of lines and the underline the typed text; marker and caret are
    single marks about their own origin."""
    mode = ('between', 1150)
    x = CHAT_X
    top = -CHAT_PITCH - (CHAT_ROWS - 1) * CHAT_PITCH - 16
    spine = Part('spine', mode)
    spine.line(x - 12.5, top, x - 12.5, 7, 1.6, lv=0.5)
    spine.line(x - 12.5, top, x - 6, top, 1.6, lv=0.5)
    typing = Part('typing-line', mode)
    typing.line(x - 12.5, 7, x + CHAT_TYPED + 70, 7, 1.6, lv=0.6)
    typing.line(x + CHAT_TYPED + 70, 7, x + CHAT_TYPED + 70, 0, 1.6, lv=0.6)
    marker = Part('marker', placed_by='origin = the start of the new line\'s text, on its base line; not sheared')
    marker.rect(-fx(15), -fy(8), -fx(10), -fy(3), lv=1.0)
    caret = Part('caret', placed_by='origin = the caret\'s bottom left corner, on the text base line; not sheared')
    caret.rect(0, -fy(13), fx(7), 0, lv=1.0)
    return Element('chat', [spine, typing, marker, caret])


GLOBE_R, GLOBE_TILT = 142.0, 22.0        # design px; degrees the pole leans toward the eye
MARK_LOCAL = (52.0, -84.3, -101.8)       # the landing mark, in the globe's own axes (x right, y down, z away)
GLOBE_X, MOON_YC = 350.0, 650.0          # design px: the globe's centre x, and the card's visor line at x 1280
U_PX = 2.0 * math.tan(math.radians(33.5)) / 1440.0     # one screen px of depth, as a share of the plane's distance


def _ribbon(m, pts, dirs, half, col, lv, soft):
    """A closed loop of ribbon: pts (n, 3) centres, dirs (n, 3) unit width directions."""
    n = len(pts)

    def strip(layer, band, offs, vals):
        v = np.concatenate([pts + dirs * o for o in offs])
        c = np.concatenate([np.tile(np.asarray(val, np.float64), (n, 1)) for val in vals])
        t = []
        for j in range(len(offs) - 1):
            for i in range(n):
                a, b = j * n + i, j * n + (i + 1) % n
                t += [[a, b, b + n], [a, b + n, a + n]]
        m.add(layer, v, c, np.array(t), band)
    ea = E_ALPHA * edge_level(lv)
    e0, e1 = half + E_PX - 0.5, half + E_PX + 0.5
    strip('edge', BAND_EDGE, [-e1, -e0, e0, e1], [(0, 0, 0, 0), (0, 0, 0, ea), (0, 0, 0, ea), (0, 0, 0, 0)])
    full, none = tuple(col) + (INK_MAX * lv,), tuple(col) + (0.0,)
    i0, i1 = max(half - soft, 0.05), half + soft
    strip('light', BAND_INK, [-i1, -i0, i0, i1], [none, full, full, none])


def _rot(phi, tilt=GLOBE_TILT):
    a, b = math.radians(tilt), math.radians(phi)
    ry = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]])
    rx = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]])
    return rx @ ry


def globe_arrays():
    """The wire globe about its own centre, in its own axes (pole = y), not tilted and not turned. Six meridians
    and five parallels, each a ribbon lying on the sphere plus a fin standing on it, so a wire shows from every
    side without a camera-facing shader; no halo. The landing mark rides on the surface. One unit is 1 / AY
    design px in every direction (one frame px of y), so the globe is round when x and y show at one scale."""
    m = Mesh()
    r, half = GLOBE_R, 0.75

    def loop(points, tangents):
        normals = points / np.linalg.norm(points, axis=1, keepdims=True)
        binorm = np.cross(normals, tangents)
        binorm /= np.linalg.norm(binorm, axis=1, keepdims=True)
        _ribbon(m, points, binorm, half, ACCENT, 0.5, 0.7)
        _ribbon(m, points, normals, half, ACCENT, 0.5, 0.7)
    for k in range(6):
        th = math.radians(30 * k)
        t = np.linspace(0, 2 * math.pi, 48, endpoint=False)
        e1, e2 = np.array([math.cos(th), 0, math.sin(th)]), np.array([0.0, 1.0, 0.0])
        loop(r * (np.cos(t)[:, None] * e1 + np.sin(t)[:, None] * e2), -np.sin(t)[:, None] * e1 + np.cos(t)[:, None] * e2)
    for lat in (-60, -30, 0, 30, 60):
        rr, yy = r * math.cos(math.radians(lat)), -r * math.sin(math.radians(lat))
        n = 48 if abs(lat) < 45 else 32
        t = np.linspace(0, 2 * math.pi, n, endpoint=False)
        loop(np.stack([rr * np.cos(t), np.full(n, yy), rr * np.sin(t)], 1), np.stack([-np.sin(t), np.zeros(n), np.cos(t)], 1))
    p0 = np.array(MARK_LOCAL)
    p0 = p0 / np.linalg.norm(p0) * (r + 0.5)
    nrm = p0 / np.linalg.norm(p0)
    u = np.cross(nrm, [0.0, 1.0, 0.0])
    u /= np.linalg.norm(u)
    w = np.cross(nrm, u)
    flat = Mesh()
    flat.shape(s_ellipse(0, 0, 7, 7, width=2.0, n=24), INK, 1.0, 2.0)
    flat.shape(s_ellipse(0, 0, 2.2, 2.2, n=12), INK, 1.0, 2.0)
    for layer in ('edge', 'light'):
        for v, c, _, uv2, t in flat.layers[layer]:
            m.add(layer, p0[None, :] + v[:, 0:1] * u[None, :] + v[:, 1:2] * w[None, :], c, t, uv2[0, 1])
    v, c, uv, uv2, t = m.arrays()
    return v / AY, c, uv, uv2, t


def moon_card():
    """Left, at eye height, on the visor line through y 650. The leader fills from the landing mark outward;
    the globe and its rim sit about the globe's centre."""
    mode = ('between', MOON_YC)
    probe = Part('probe', mode)
    cx, cy = GLOBE_X, float(probe.fwd(GLOBE_X, 0.0))
    # where the landing mark shows, with the globe tilted and not turned (design px)
    p = _rot(0.0) @ (np.array(MARK_LOCAL) / np.linalg.norm(MARK_LOCAL) * GLOBE_R)
    k = 1.0 / (1.0 + p[2] * U_PX)
    mx, my = 1280.0 + (cx + p[0] - 1280.0) * k, 720.0 + (cy + p[1] - 720.0) * k
    x_el, x_end = 538.0, 1000.0
    xs = np.linspace(x_el, x_end, int((x_end - x_el) / 12) + 2)
    pts = [(mx + 9, my - 4)] + [(float(x), float(probe.fwd(x, -96))) for x in xs]
    leader = Part('leader', mode, fill=(mx + 9, x_end))
    leader.design_shape(LineString(pts).buffer(0.8, cap_style='flat', join_style='round', quad_segs=2), INK, 0.6, 1.6)
    weather = Part('weather-bolt', mode)
    bolt(weather, 716, 22, 22, WARN)
    caret = Part('caret', placed_by='origin = the caret\'s bottom left corner, on the text base line; not sheared')
    caret.rect(0, -fy(21), fx(8), 0, lv=1.0)
    gx, gy = design_to_frame(cx, cy)
    about = f'origin = the globe\'s centre, frame px ({float(gx):.2f}, {float(gy):.2f})'
    wire = f'accent w{1.5 / AY:.2f} lv0.50: ink {int(round(INK_MAX * 0.5 * 255))} edge {int(round(E_ALPHA * 255))} halo -; ' \
           f'ink w{2.0 / AY:.2f} lv1.00 (landing mark): ink {int(round(INK_MAX * 255))} edge {int(round(E_ALPHA * 255))} halo as a flat stroke'
    globe = RawPart('globe', globe_arrays(), about + f'; own axes (pole = y), radius {GLOBE_R / AY:.2f}; the game tilts it '
                    f'{GLOBE_TILT:.0f} degrees toward the eye and turns it about the pole; both sides of a triangle show', wire)
    rim = Part('globe-rim', placed_by=about + '; flat, does not turn')
    rr = GLOBE_R / math.sqrt(1.0 - (GLOBE_R * U_PX) ** 2)
    rim.ellipse(0, 0, rr / AY, rr / AY, col=ACCENT, lv=0.8, width=2.2 / AY)
    return Element('moon-card', [leader, weather, caret, globe, rim])


ELEMENTS = {'vitals': vitals, 'utility': utility, 'contract': contract, 'charge-bar': charge_bar, 'ammo-bar': ammo_bar,
            'warning': warning, 'chat': chat, 'moon-card': moon_card}


# ---------------------------------------------------------------- sprite sheet
def _sprite_defs():
    """name -> (w, h, (left, right) 3-slice borders or None, [(flat shape, level, stroke width)]), design px, origin top left."""
    e = 0.85
    defs = {}
    defs['keycap'] = (26, 26, (8, 8), [(s_rect(0, 0, 26, 26, width=1.6, radius=5), e, 1.6)])
    body = [(s_rect(0, 0, 19, 26, width=1.6, radius=8), e, 1.6), (s_line(0, 11, 19, 11, 1.4), e, 1.4),
            (s_line(9.5, 0, 9.5, 11, 1.4), e, 1.4)]
    defs['mouseL'] = (19, 26, None, body + [(s_rect(3, 3.5, 7.5, 8.5, radius=2), 1.0, 4.0)])
    defs['mouseR'] = (19, 26, None, body + [(s_rect(11.5, 3.5, 16, 8.5, radius=2), 1.0, 4.0)])
    defs['mouseM'] = (19, 26, None, body + [(s_rect(7.1, 2.5, 11.9, 14, radius=2), 1.0, 4.0)])
    defs['ring'] = (26, 26, None, [(s_ellipse(13, 13, 13, 13, width=1.6), e, 1.6)])
    defs['stick'] = (26, 26, None, [(s_ellipse(13, 13, 13, 13, width=1.6), e, 1.6),
                                    (s_ellipse(13, 13, 6.5, 6.5, width=1.4), e, 1.4)])
    c, a, t = 13.0, 13.0, 4.5
    cross_pts = [(c - t, c - a), (c + t, c - a), (c + t, c - t), (c + a, c - t), (c + a, c + t), (c + t, c + t),
                 (c + t, c + a), (c - t, c + a), (c - t, c + t), (c - a, c + t), (c - a, c - t), (c - t, c - t)]
    arms = {'up': (c - t, c - a, c + t, c - t + 1), 'down': (c - t, c + t - 1, c + t, c + a),
            'left': (c - a, c - t, c - t + 1, c + t), 'right': (c + t - 1, c - t, c + a, c + t)}
    for k, arm in arms.items():
        defs['dpad_' + k] = (26, 26, None, [(s_polyline(cross_pts, 1.4, closed=True), 0.5, 1.4), (s_rect(*arm), 1.0, 4.0)])
    defs['trig'] = (34, 26, (10, 8), [(s_polyline([(0, 26), (0, 8), (7, 0), (34, 0), (34, 26)], 1.6, closed=True), e, 1.6)])
    defs['pill'] = (40, 18, (11, 11), [(s_rect(0, 0, 40, 18, width=1.6, radius=9), e, 1.6)])
    return defs


SPRITE_DEFS = _sprite_defs()
SPRITES = {}


def _layout_sheet():
    rows = [['keycap', 'mouseL', 'mouseR', 'mouseM', 'ring', 'stick'],
            ['dpad_up', 'dpad_down', 'dpad_left', 'dpad_right', 'trig'], ['pill']]
    y = 4
    for row in rows:
        x, hmax = 14, 0
        for name in row:
            w, h, border, _ = SPRITE_DEFS[name]
            cw, ch = int((w + 2 * MARG) * TEX), int((h + 2 * MARG) * TEX)
            SPRITES[name] = dict(cell=(x, y, cw, ch), size=(w, h), border=border)
            x += cw + 4
            hmax = max(hmax, ch)
        assert x <= SHEET_W, row
        y += hmax + 4
    assert y <= SHEET_H


_layout_sheet()


def sprite_source(name):
    """The sprite's strokes in sheet texels (x right, y down from the sheet's top left): white ink with its dark
    edge and no halo, as premultiplied linear colours for the sheet's render. The game tints the sprite."""
    _, _, _, parts = SPRITE_DEFS[name]
    cx, cy, _, _ = SPRITES[name]['cell']
    m = Mesh()
    for shape, lv, sw in parts:
        m.shape(map_shape(shape, lambda x, y: (x / AX, y / AY), step=1e9), col=WHITE, lv=lv, w=sw / STROKE_K, halo=False)
    for layer in m.layers.values():                   # no byte rounding for the render
        for i, (v, c, uv, uv2, t) in enumerate(layer):
            layer[i] = (v, np.concatenate([srgb_to_lin(c[:, :3]) * c[:, 3:4], c[:, 3:4]], 1), uv, uv2, t)
    vs, cs, ts, n = [], [], [], 0
    for key in ('edge', 'light'):
        for v, c, _, _, t in m.layers[key]:
            vs.append(v); cs.append(c); ts.append(t + n)
            n += len(v)
    v, c, t = np.concatenate(vs), np.concatenate(cs), np.concatenate(ts)
    v = v.copy()
    v[:, 0] = v[:, 0] * TEX * AX + cx + MARG * TEX
    v[:, 1] = v[:, 1] * TEX * AY + cy + MARG * TEX
    zeros = np.zeros((len(v), 2))
    return v, c, zeros, zeros, t


def finish_sheet(render):
    """render: (SHEET_H, SHEET_W, 4) premultiplied linear float. Cuts every cell clean and adds the white block
    every plain stroke samples."""
    out = np.zeros((SHEET_H, SHEET_W, 4), np.float64)
    for s in SPRITES.values():
        x, y, cw, ch = s['cell']
        out[y:y + ch, x:x + cw] = render[y:y + ch, x:x + cw]
    out[0:8, 0:8] = 1.0
    return out


def straight_srgb8(premul):
    """Premultiplied linear float -> 8-bit sRGB with straight alpha, the form the sprite import reads."""
    a = np.clip(premul[..., 3], 0.0, 1.0)
    rgb = np.where(a[..., None] > 1e-6, premul[..., :3] / np.maximum(a[..., None], 1e-6), 0.0)
    out = np.concatenate([lin_to_srgb(rgb), a[..., None]], -1)
    return np.clip(out * 255.0 + 0.5, 0, 255).astype(np.uint8)


def rect_rows():
    """name, x, y, w, h (texels, top-left origin, y down), borders left, bottom, right, top (texels from the rect's
    edges, as Unity sprite borders), then the quad's size on the frame plane in frame px."""
    rows = [('white', 0, 0, 8, 8, 0, 0, 0, 0, 0.0, 0.0)]
    for name, s in SPRITES.items():
        x, y, cw, ch = s['cell']
        bl, br = s['border'] or (None, None)
        left = int((MARG + bl) * TEX) if bl is not None else 0
        right = int((MARG + br) * TEX) if br is not None else 0
        rows.append((name, x, y, cw, ch, left, 0, right, 0, round(cw / TEX / AX, 3), round(ch / TEX / AY, 3)))
    return rows


# ---------------------------------------------------------------- run
def run_blender(blender, job, work):
    path = os.path.join(work, 'blender-job.json')
    with open(path, 'w') as f:
        json.dump(job, f)
    r = subprocess.run([blender, '-b', '--factory-startup', '-P', os.path.join(HERE, 'immersive_blender.py'), '--', path],
                       capture_output=True, text=True)
    done = [ln for ln in r.stdout.splitlines() if ln.startswith('IMMERSIVE ')]
    if r.returncode != 0 or not any(ln.startswith('IMMERSIVE DONE') for ln in done):
        raise RuntimeError('blender failed:\n' + r.stdout[-4000:] + '\n' + r.stderr[-4000:])
    return done


def save_npz(path, arrays):
    v, c, uv, uv2, t = arrays
    np.savez(path, v=v.astype(np.float32), c=c.astype(np.float32), uv=uv.astype(np.float32), uv2=uv2.astype(np.float32),
             t=t.astype(np.int32))
    return path


def write_text(path, text):
    with open(path, 'w', newline='\n') as f:
        f.write(text)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    ap.add_argument('--work', required=True, help='a scratch folder outside the repository')
    ap.add_argument('--blender', default=os.environ.get('BLENDER') or shutil.which('blender') or 'blender')
    ap.add_argument('--out', default=os.path.dirname(HERE), help='root to write under (default: runtime-assets/source/ui-themes)')
    ap.add_argument('--no-sheet', action='store_true', help='keep the sprite sheet on disk; build meshes only')
    ap.add_argument('--single-sprites', action='store_true', help='also cut every sprite from the sheet into its own PNG')
    args = ap.parse_args()
    work = os.path.abspath(args.work)
    os.makedirs(work, exist_ok=True)
    out = os.path.abspath(args.out)
    d_imm, d_mesh, d_spr = (os.path.join(out, p) for p in ('immersive', 'mesh/Immersive', 'sprites/Immersive'))
    for d in (d_imm, d_mesh, d_spr):
        os.makedirs(d, exist_ok=True)
    sheet_png = os.path.join(d_spr, 'hud-sprites.png')

    # 1. the sprite sheet: Blender renders the sprite shapes flat, this converts the render
    sources = []
    for name in SPRITES:
        sources.append(dict(name='SPR_' + name, npz=save_npz(os.path.join(work, f'spr-{name}.npz'), sprite_source(name))))
    if not args.no_sheet:
        raw = os.path.join(work, 'sheet-raw.npy')
        run_blender(args.blender, dict(sheet=dict(out=raw, size=[SHEET_W, SHEET_H], objects=sources,
                                                  tmp=os.path.join(work, 'sheet-render.exr'))), work)
        sheet = finish_sheet(np.load(raw).astype(np.float64))
        np.save(os.path.join(work, 'sheet-premultiplied-linear.npy'), sheet.astype(np.float32))
        Image.fromarray(straight_srgb8(sheet), 'RGBA').save(sheet_png, optimize=True)
        head = '# name\tx\ty\tw\th\tborder_left\tborder_bottom\tborder_right\tborder_top\tframe_w\tframe_h\n' \
               '# x y w h: texels in hud-sprites.png, origin top left, y down. Borders: texels in from the rect, as Unity\n' \
               '# sprite borders (3-slice: the middle stretches). frame_w frame_h: the whole rect on the frame plane, frame px\n' \
               f'# (each sprite has {int(MARG * TEX)} texels of margin for its dark edge; {int(TEX)} texels per design px).\n'
        write_text(os.path.join(d_spr, 'hud-sprites.rects.tsv'), head + ''.join('\t'.join(str(c) for c in row) + '\n' for row in rect_rows()))
    borders = ['# name\tleft\tbottom\tright\ttop (px). The sheet is one sprite; its cells are in hud-sprites.rects.tsv.',
               'hud-sprites\t0\t0\t0\t0']
    if args.single_sprites:
        sheet_image = Image.open(sheet_png)
        for name, x, y, w, h, left, bottom, right, top, _, _ in rect_rows()[1:]:
            sheet_image.crop((x, y, x + w, y + h)).save(os.path.join(d_spr, name + '.png'), optimize=True)
            borders.append(f'{name}\t{left}\t{bottom}\t{right}\t{top}')
    write_text(os.path.join(d_spr, 'borders.tsv'), '\n'.join(borders) + '\n')

    # 2. the elements
    elements, table = [], []
    for name, make in ELEMENTS.items():
        parts = []
        for obj, part, arrays in make().meshes():
            v, c, uv, uv2, t = arrays
            parts.append(dict(name=obj, npz=save_npz(os.path.join(work, f'{obj}.npz'), arrays)))
            ends = part.fill_frame()
            bands = uv2[t][:, :, 1]
            assert np.all(bands.min(1) == bands.max(1)), obj
            count = ' '.join(f'{int(b)}:{int((bands[:, 0] == b).sum())}' for b in (0, 1, 2, 3) if b < 3 or (bands[:, 0] == b).any())
            cut = f'{(ends[1] - ends[0]) / math.ceil((ends[1] - ends[0]) / CUT_PX):.3f}' if ends else '-'
            table.append((name, obj, len(v), len(t), f'{v[:, 0].min():.1f}', f'{v[:, 1].min():.1f}', f'{v[:, 0].max():.1f}',
                          f'{v[:, 1].max():.1f}', f'{ends[0]:.2f}' if ends else '-', f'{ends[1]:.2f}' if ends else '-', cut,
                          ','.join(part.twins) or '-', count, part.placed_by, part.strokes()))
        elements.append(dict(name=name, fbx=os.path.join(d_mesh, name + '.fbx'), parts=parts))
    done = run_blender(args.blender, dict(build=dict(blend=os.path.join(d_imm, 'hud-elements.blend'), elements=elements,
                                                     sprite_sources=sources)), work)
    head = '# element\tobject\tvertices\ttriangles\tx_min\ty_min\tx_max\ty_max\tfill_x0\tfill_x1\tcut_step\ttwin_of\ttriangles_by_band\tplaced_by\tstrokes\n' \
           '# Objects in draw order. Box and fill ends: frame px, y down (the mesh stores -y). uv2.x = (x - fill_x0) / (fill_x1 - fill_x0).\n' \
           '# triangles_by_band: 0 dark edge, 1 ink, 2 halo, 3 glow. strokes: colour, width (frame px), level: the alpha bytes of the ink,\n' \
           '# of the dark edge and of the halo at the ink rim and at 3.2, 7 and 12 px out. RGB is the colour\'s own sRGB bytes.\n'
    write_text(os.path.join(d_imm, 'hud-parts.tsv'), head + ''.join('\t'.join(str(c) for c in row) + '\n' for row in table))
    for ln in done:
        print(ln)


if __name__ == '__main__':
    main()
