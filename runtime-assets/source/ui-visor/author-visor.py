"""Author the Y4NGZUI visor textures in Blender: the v1 rim mask (#1789 W4-C; its alpha is the live
helmet silhouette since #1882 R6-T), the three v2 fog noise tiles (#1789 W5-T), the five v3 on-glass
maps of the fog family (#1882 R6-T), the seven v4 blood and rain maps (#1882 R6-BT) and the three v5
crack and frost maps (#1882 R6-CT).

Run from the worktree root:
  blender.exe --background --factory-startup --python-exit-code 1 \
      --python runtime-assets/source/ui-visor/author-visor.py -- [--set v1|v2|v3|v4|v5|all] [--only <groups>]
      [--out <dir>] [--blend <path>]

Defaults: --set all, --out = this folder (writes visor/<group>/<name>.png, the Unity layout under
Assets/), --blend = this folder/VisorTextures.blend. --only limits v2 to v5 to some of fog (v2),
order, breath, condensation (v3), blood, rain (v4) and crack, frost (v5) (comma separated; a partial
run skips the .blend).

v1 (the rim mask; the rain sprites were retired in #1789 W5-R, the haze in W5-F, the colour blood
in W5-B). Every map comes from a Cycles bake:
  * the rim mask's colour is a procedural noise material baked as emission; its alpha is the live
    helmet silhouette at rest, drawn from two measured profiles (numpy only).
Bakes run at SUPERSAMPLE times the shipped size. This script then averages down to the shipped
size and writes 8-bit PNGs. Deterministic: fixed plans, fixed noise offsets,
seeded dither. World units: 1 unit = 10 shipped texels. Image rows run bottom-up (Unity UV v).

v2 (fog noise; the six crack maps and the frost tile this version also made were retired in #1882
R6-CT, see v5: their PNGs are no longer written):
  * fog noise tiles are seeded white noise with a wrapped Gaussian blur (numpy only).

v3 (the fog family's on-glass maps, numpy only; see "Version 3" below):
  * order maps: the fog noise tiles laid over the frame in screen units and blurred into broad soft
    patches, rank-equalised on the visible glass so a threshold moving at constant speed fogs or
    clears the glass at a steady pace. order-rim and order-clear are character only; the stage's
    live soft rim gives the shape;
  * order-breath: the patch a breath leaves inside its rect, first at the mouth, last at its edge;
  * condensation-normal: droplet caps on a wrapped tile, stored as a unit normal.

v4 (blood and rain on the glass, numpy only; see "Version 4" below):
  * blood: three impacts and three sprays, each a thickness channel and an arrival-order channel;
    the run start points of each map are printed for the stage;
  * rain: one repeating tile of fine beads (slope and the wetness each bead needs);
  * the brow and chin edge heights both stages use are printed from the rim mask's profiles.

v5 (cracks and frost on the glass, numpy only; see "Version 5" below):
  * cracks: one network walked out from one impact in three stages. web.png holds the distance to
    the nearest crack and when that crack point appears; plates.png the tilt of each plate of glass
    the cracks cut free and when it comes free;
  * frost: feather crystals rooted on the helmet's rim with fine rime between them.
    frost-crystals.png holds the ice thickness and the order it grows in.
"""
import math
import os
import struct
import sys
import time
import zlib

import bpy
import numpy as np

SUPERSAMPLE = 4
UNIT_TEXELS = 10.0
HERE = os.path.dirname(os.path.abspath(__file__))


V2_GROUPS = ("fog",)
V3_GROUPS = ("order", "breath", "condensation")
V4_GROUPS = ("blood", "rain")
V5_GROUPS = ("crack", "frost")
ALL_GROUPS = V2_GROUPS + V3_GROUPS + V4_GROUPS + V5_GROUPS
ALL_SETS = ("v1", "v2", "v3", "v4", "v5")


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = dict(out=HERE, blend=os.path.join(HERE, "VisorTextures.blend"), sets=ALL_SETS,
                only=ALL_GROUPS)
    i = 0
    while i < len(argv):
        key, value = argv[i], argv[i + 1] if i + 1 < len(argv) else None
        if value is None:
            raise SystemExit("missing value for " + key)
        if key == "--out":
            args["out"] = value
        elif key == "--blend":
            args["blend"] = value
        elif key == "--set":
            args["sets"] = ALL_SETS if value == "all" else {name: (name,) for name in ALL_SETS}[value]
        elif key == "--only":
            args["only"] = tuple(g for g in value.split(",") if g)
            unknown = set(args["only"]) - set(ALL_GROUPS)
            if unknown:
                raise SystemExit("unknown --only group " + ",".join(sorted(unknown)))
        else:
            raise SystemExit("unknown argument " + key)
        i += 2
    return args


# ----------------------------------------------------------------------------------------------
# numpy helpers (arrays are [row, col, ...], row 0 = bottom)

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def lerp(a, b, t):
    return a + (b - a) * t


def to_srgb(x):
    x = np.clip(x, 0.0, 1.0)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1.0 / 2.4) - 0.055)


def from_srgb(c):
    c = np.asarray(c, dtype=np.float64)
    return np.where(c <= 0.04045, c / 12.92, np.power((c + 0.055) / 1.055, 2.4))


def block_mean(a, f):
    h, w = a.shape[:2]
    return a.reshape(h // f, f, w // f, f, *a.shape[2:]).mean(axis=(1, 3))


def blur(a, sigma, wrap):
    if sigma <= 0:
        return a
    r = int(math.ceil(sigma * 3.0))
    k = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    k /= k.sum()
    mode = "wrap" if wrap else "edge"
    for axis in (0, 1):
        pad = [(0, 0)] * a.ndim
        pad[axis] = (r, r)
        p = np.pad(a, pad, mode=mode)
        acc = np.zeros_like(a)
        n = a.shape[axis]
        for i, kv in enumerate(k):
            sl = [slice(None)] * a.ndim
            sl[axis] = slice(i, i + n)
            acc += kv * p[tuple(sl)]
        a = acc
    return a


def gradient(h, spacing, wrap):
    if wrap:
        gx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) / (2.0 * spacing)
        gy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) / (2.0 * spacing)
    else:
        p = np.pad(h, 1, mode="edge")
        gx = (p[1:-1, 2:] - p[1:-1, :-2]) / (2.0 * spacing)
        gy = (p[2:, 1:-1] - p[:-2, 1:-1]) / (2.0 * spacing)
    return gx, gy


def write_png(path, rgb01, alpha01=None, seed=0):
    """8-bit PNG from bottom-up float arrays (already encoded), seeded triangular dither."""
    rng = np.random.default_rng(seed)
    chans = [rgb01[..., i] for i in range(3)] + ([alpha01] if alpha01 is not None else [])
    write_quantised(path, np.stack(chans, axis=-1), rng)


def write_gray(path, a01, seed):
    """8-bit greyscale PNG (one channel; Unity imports it as R8 / Alpha 8) from a bottom-up array."""
    write_quantised(path, np.asarray(a01, dtype=np.float64)[..., None], np.random.default_rng(seed))


def write_quantised(path, a, rng):
    """rng None: plain rounding (normal maps keep clear glass at exactly 128, 128, 255)."""
    dither = 0.0 if rng is None else (rng.random(a.shape) - rng.random(a.shape)) * 0.5
    q = np.clip(np.floor(a * 255.0 + 0.5 + dither), 0, 255).astype(np.uint8)[::-1]
    h, w, c = q.shape
    x = q.astype(np.int16)
    left = np.zeros_like(x); left[:, 1:] = x[:, :-1]
    up = np.zeros_like(x); up[1:] = x[:-1]
    ul = np.zeros_like(x); ul[1:, 1:] = x[:-1, :-1]
    p = left + up - ul
    pa, pb, pc = np.abs(p - left), np.abs(p - up), np.abs(p - ul)
    pred = np.where((pa <= pb) & (pa <= pc), left, np.where(pb <= pc, up, ul))
    filt = ((x - pred) & 0xFF).astype(np.uint8).reshape(h, w * c)
    raw = np.concatenate([np.full((h, 1), 4, np.uint8), filt], axis=1).tobytes()

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {1: 0, 3: 2, 4: 6}[c], 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(png)


def encode_normal(n):
    return np.clip(n * 0.5 + 0.5, 0.0, 1.0)


# ----------------------------------------------------------------------------------------------
# Blender scene helpers

SCENE = None


def reset_scene():
    global SCENE
    bpy.ops.wm.read_factory_settings(use_empty=True)
    SCENE = bpy.context.scene
    SCENE.name = "VisorTextures"
    SCENE.render.engine = "CYCLES"
    SCENE.cycles.device = "CPU"
    SCENE.cycles.samples = 1
    SCENE.unit_settings.system = "NONE"


def collection(name):
    col = bpy.data.collections.new(name)
    SCENE.collection.children.link(col)
    return col


def plane(col, name, w, h, origin=(0.0, 0.0)):
    ox, oy = origin
    me = bpy.data.meshes.new(name)
    me.from_pydata([(ox, oy, 0), (ox + w, oy, 0), (ox + w, oy + h, 0), (ox, oy + h, 0)], [], [(0, 1, 2, 3)])
    uv = me.uv_layers.new(name="UVMap")
    for i, c in enumerate([(0, 0), (1, 0), (1, 1), (0, 1)]):
        uv.data[i].uv = c
    ob = bpy.data.objects.new(name, me)
    col.objects.link(ob)
    return ob


class Nodes:
    """Tiny builder for shader node graphs: numbers become default values, sockets get linked."""

    def __init__(self, mat):
        self.nt = mat.node_tree
        for n in list(self.nt.nodes):
            self.nt.nodes.remove(n)

    def new(self, kind, **props):
        node = self.nt.nodes.new(kind)
        for k, v in props.items():
            setattr(node, k, v)
        return node

    def feed(self, socket, value):
        if isinstance(value, (int, float)):
            socket.default_value = value
        else:
            self.nt.links.new(value, socket)

    def math(self, op, a, b=None):
        node = self.new("ShaderNodeMath", operation=op)
        self.feed(node.inputs[0], a)
        if b is not None:
            self.feed(node.inputs[1], b)
        return node.outputs[0]

    def xyz(self, x, y, z):
        node = self.new("ShaderNodeCombineXYZ")
        for i, v in enumerate((x, y, z)):
            self.feed(node.inputs[i], v)
        return node.outputs[0]

    def rgb(self, r, g, b):
        node = self.new("ShaderNodeCombineColor", mode="RGB")
        for i, v in enumerate((r, g, b)):
            self.feed(node.inputs[i], v)
        return node.outputs[0]

    def uv(self):
        sep = self.new("ShaderNodeSeparateXYZ")
        self.nt.links.new(self.new("ShaderNodeTexCoord").outputs["UV"], sep.inputs[0])
        return sep.outputs["X"], sep.outputs["Y"]

    def position(self):
        return self.new("ShaderNodeNewGeometry").outputs["Position"]

    def noise3(self, vec, scale, detail, roughness):
        node = self.new("ShaderNodeTexNoise", noise_dimensions="3D")
        self.feed(node.inputs["Vector"], vec)
        node.inputs["Scale"].default_value = scale
        node.inputs["Detail"].default_value = detail
        node.inputs["Roughness"].default_value = roughness
        return node.outputs["Fac"]

    def emit(self, color):
        em = self.new("ShaderNodeEmission")
        self.feed(em.inputs["Color"], color)
        em.inputs["Strength"].default_value = 1.0
        return em.outputs[0]

    def output(self, shader):
        out = self.new("ShaderNodeOutputMaterial")
        self.nt.links.new(shader, out.inputs["Surface"])
        return out


def material(name):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    return mat


def bake_image(name, w, h):
    img = bpy.data.images.new(name, w, h, alpha=True, float_buffer=True, is_data=True)
    img.pixels.foreach_set(np.full(w * h * 4, -1.0, dtype=np.float32))
    return img


def read_image(img, dtype=np.float64):
    a = np.empty(img.size[0] * img.size[1] * 4, dtype=np.float32)
    img.pixels.foreach_get(a)
    return a.reshape(img.size[1], img.size[0], 4).astype(dtype, copy=False)


class BakeTarget:
    """The flat low plane of one texture with its bake images and (optional) field shader.
    world = (width, height) of the plane in world units; default w_px, h_px / UNIT_TEXELS."""

    def __init__(self, col, name, w_px, h_px, ss=SUPERSAMPLE, world=None):
        self.col = col
        self.w_px, self.h_px, self.ss = w_px, h_px, ss
        wu, hu = world if world is not None else (w_px / UNIT_TEXELS, h_px / UNIT_TEXELS)
        self.low = plane(col, "Bake_" + name, wu, hu)
        self.mat = material("Low_" + name)
        self.g = Nodes(self.mat)
        self.out = self.g.new("ShaderNodeOutputMaterial")
        self.tex = self.g.new("ShaderNodeTexImage")
        self.low.data.materials.append(self.mat)
        self.name = name

    def bake(self, label, highs=(), surface=None, dtype=np.float64):
        size = (self.w_px * self.ss, self.h_px * self.ss)
        img = bake_image("%s_%s" % (self.name, label), *size)
        self.tex.image = img
        self.g.nt.nodes.active = self.tex
        if surface is not None:
            self.g.nt.links.new(surface, self.out.inputs["Surface"])
        for lc in bpy.context.view_layer.layer_collection.children:
            lc.exclude = lc.collection is not self.col
        for ob in bpy.context.view_layer.objects:
            ob.select_set(False)
        for ob in highs:
            ob.select_set(True)
        self.low.select_set(True)
        bpy.context.view_layer.objects.active = self.low
        t0 = time.time()
        bpy.ops.object.bake(type="EMIT", use_selected_to_active=bool(highs), cage_extrusion=40.0,
                            max_ray_distance=0.0, margin=0, use_clear=False, target="IMAGE_TEXTURES",
                            save_mode="INTERNAL")
        data = read_image(img, dtype)
        print("VISOR_BAKE %s %s %dx%d %.1fs" % (self.name, label, size[0], size[1], time.time() - t0))
        self.tex.image = None
        bpy.data.images.remove(img)
        return data


# ----------------------------------------------------------------------------------------------
# Shading

def report(name, a):
    ys, xs = np.nonzero(a > 0.02)
    box = (xs.min(), ys.min(), xs.max(), ys.max()) if len(xs) else None
    print("VISOR_TEX %s %dx%d alpha mean %.3f max %.3f covered %.1f%% box(x0,y0,x1,y1)=%s" % (
        name, a.shape[1], a.shape[0], a.mean(), a.max(), 100.0 * (a > 0.02).mean(), box))


# ----------------------------------------------------------------------------------------------
# Textures

# The helmet at rest as the game draws it (the live rim mask of VisorRimMaskPass): a band along the top
# and one chin piece at the bottom centre, nothing at the sides. Measured from one Pilot capture of the
# RimMask debug view (#1789 W5-F, 2026-11-09, 1920 x 1080, standing, default field of view): how far
# each reaches into the picture at 128 samples across it, left to right, at u = (i + 0.5) / 128, in
# 1/10000 of the picture height. Two spots of the capture were repaired by hand: the hotbar's notches
# in the chin piece are filled, and the last tenth of the top band on the right mirrors the left.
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


def live_silhouette(w, h):
    """Coverage of the helmet at rest on a w x h picture (row 0 = bottom): 1 under the top band and
    the chin piece, a one-texel ramp at their edges, 0 on the glass."""
    at = (np.arange(len(RIM_TOP_BAND)) + 0.5) / len(RIM_TOP_BAND)
    u = (np.arange(w) + 0.5) / w
    band = np.interp(u, at, RIM_TOP_BAND) * 1e-4 * h
    chin = np.interp(u, at, RIM_CHIN) * 1e-4 * h
    row = np.arange(h, dtype=np.float64)[:, None]
    return np.maximum(np.clip(band[None, :] - (h - 1.0 - row), 0.0, 1.0), np.clip(chin[None, :] - row, 0.0, 1.0))


def author_rim(out):
    """The fallback rim mask. Its alpha is the live silhouette at rest: the stages use it only when
    the live mask cannot be drawn, and it then shapes the fog and keeps blood, cracks and rain off
    the helmet. Its colour (a soft rubber ring) is read by no shipped shader."""
    col = collection("Helmet_Rim")
    t = BakeTarget(col, "rim", 1024, 1024)
    t_ss = SUPERSAMPLE
    g = t.g
    u, v = g.uv()
    vec = g.xyz(u, v, 0.37)
    fields = g.emit(g.rgb(g.noise3(vec, 3.2, 3.0, 0.5), g.noise3(vec, 13.0, 4.0, 0.55), g.noise3(vec, 70.0, 2.0, 0.6)))
    fl = t.bake("fields", surface=fields)
    hgt, wid = fl.shape[:2]
    x = (np.arange(wid) + 0.5) / wid * 2.0 - 1.0
    y = (np.arange(hgt) + 0.5) / hgt * 2.0 - 1.0
    xx, yy = np.meshgrid(x, y)
    rho = (np.abs(xx) ** 4 + np.abs(yy) ** 4) ** 0.25
    low, mid, fine = fl[..., 0], fl[..., 1], fl[..., 2]
    rho_p = rho + 0.07 * (low - 0.5) + 0.025 * (mid - 0.5)
    band = smoothstep(0.72, 0.92, rho_p)
    grime = smoothstep(0.45, 0.8, fine) * band
    rubber = from_srgb(np.array([0.13, 0.125, 0.12]))
    dirt = from_srgb(np.array([0.27, 0.23, 0.18]))
    colr = lerp(rubber[None, None, :], dirt[None, None, :], (np.clip(0.35 * band + 0.5 * grime, 0, 1) * smoothstep(0.35, 0.7, mid))[..., None])
    # inner edge darkens a touch toward the frame; no drawn lip line (it read as an outline)
    colr = colr * (1.0 - 0.25 * smoothstep(0.8, 1.0, rho_p))[..., None]
    rgb = block_mean(colr, t_ss)
    a = live_silhouette(rgb.shape[1], rgb.shape[0])
    write_png(os.path.join(out, "visor/helmet/rim-mask.png"), to_srgb(rgb), a, 71)
    report("rim-mask", a)


# ----------------------------------------------------------------------------------------------
# Version 2 (#1789 W5-T): the fog noise tiles, numpy only.
#
# This version also made six crack maps (visor/crack/level-N-mask.png, level-N-normal.png) and the
# frost tile (visor/fog/frost-tile.png). #1882 R6-CT retired them: version 5 replaces them, this
# script no longer writes them, and their PNGs stay in the tree until the code slice removes them
# with their builder rows.

V2_ASPECT = 860.0 / 520.0


def report2(name, a, extra=""):
    print("VISOR_TEX2 %s %dx%d mean %.3f max %.3f covered %.1f%% %s" % (
        name, a.shape[1], a.shape[0], a.mean(), a.max(), 100.0 * (a > 0.05).mean(), extra))


FOG_NOISE = (("noise-hi", 256, 1.2, 17890301), ("noise-mid", 128, 2.0, 17890302), ("noise-lo", 128, 4.5, 17890303))


def fog_noise_tile(size, sigma, seed):
    """Seeded white noise, Gaussian blur with wrap-around (so the tile repeats), full 0..1 range."""
    a = blur(np.random.default_rng(seed).random((size, size)), sigma, wrap=True)
    return (a - a.min()) / (a.max() - a.min())


def author_fog_noise(out):
    for name, size, sigma, seed in FOG_NOISE:
        a = fog_noise_tile(size, sigma, seed)
        write_gray(os.path.join(out, "visor/fog/%s.png" % name), a, seed + 1)
        report2("fog/" + name, a, "sigma %.1f" % sigma)


def author_v2(out, only):
    if "fog" not in only:
        return 0
    author_fog_noise(out)
    return len(FOG_NOISE)

# ----------------------------------------------------------------------------------------------
# Version 3 (#1882 R6-T): the five on-glass maps of the fog family (weather fog, steam, breath).
#
# The fog stage makes fog from the scene behind the glass and takes its overall shape from the live
# helmet silhouette (a soft rim it builds every frame). These maps only add character: which spots
# fog a little sooner or dry a little later. None paints the rim's shape and nothing in them moves.
#
# The order maps fill the gameplay frame like the crack maps (the stage samples them in helmet space
# with no aspect correction), so their features are laid out in screen units:
# X = (u - 0.5) * V2_ASPECT, Y = v - 0.5, one unit = the frame height. The stage runs at 860 x 520,
# about one texel of a 512 map per pixel down the frame, so order-rim and order-clear hold nothing
# narrower than about 0.05 frame heights: finer features draw crisp blotches on the fog front.
#
# Their noise is the fog family's own noise tiles (FOG_NOISE) laid over the frame, each tile covering
# TILE_SPAN frame heights. The maps Lawson reviewed in the mock clips were made this way; the same
# offsets and weights are kept here so the baked maps are those maps.
#
# "Visible glass" is everything outside the live helmet silhouette at rest (live_silhouette above).

ORDER_PX = 512
BREATH_PX = 256
CONDENSATION_PX = 512
ORDER_GRAIN = 3.0 / 255.0           # fine grain on the order maps, so no level is one solid patch
TILE_SPAN = {"noise-lo": 1.9, "noise-mid": 0.83}    # frame heights one fog noise tile covers on the frame


def report3(name, text):
    print("VISOR_TEX3 %s %s" % (name, text))


def screen_grid(n):
    """Texel centres of an n x n frame-filling map: u, v (v up) and screen X, Y in frame heights."""
    c = (np.arange(n) + 0.5) / n
    u, v = np.meshgrid(c, c)
    return u, v, (u - 0.5) * V2_ASPECT, v - 0.5


def wrapped(tile, x, y):
    """Bilinear sample of a repeating tile at texel coordinates (x along a row, y across the rows)."""
    h, w = tile.shape
    x0, y0 = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - x0, y - y0
    near = tile[y0 % h, x0 % w] * (1.0 - fx) + tile[y0 % h, (x0 + 1) % w] * fx
    far = tile[(y0 + 1) % h, x0 % w] * (1.0 - fx) + tile[(y0 + 1) % h, (x0 + 1) % w] * fx
    return near * (1.0 - fy) + far * fy


def frame_noise(name, shift, n):
    """A fog noise tile laid over an n x n map of the whole frame in screen units, moved by `shift`
    frame heights so each map reads another part of it; zero mean, unit deviation, clipped at 2.5."""
    _, size, sigma, seed = next(t for t in FOG_NOISE if t[0] == name)
    per_height = size / TILE_SPAN[name]
    _, _, X, Y = screen_grid(n)
    a = wrapped(fog_noise_tile(size, sigma, seed), (X + shift) * per_height, size - 1.0 + (Y + 0.37 * shift) * per_height)
    return np.clip((a - a.mean()) / a.std(), -2.5, 2.5)


def equalise(field, where):
    """Rank transform: the histogram is flat over `where`, whose extremes become 0 and 1."""
    values = np.sort(field[where])
    return np.clip(np.searchsorted(values, field, side="left") / (values.size - 1.0), 0.0, 1.0)


def grained(a, where, rng):
    """Fine grain added to an equalised map, which is then equalised again: where the field is flat
    a level is a speckle and not a plateau; elsewhere the grain moves a level by a texel or two."""
    grain = blur(rng.standard_normal(a.shape), 1.0, wrap=False)
    return equalise(a + ORDER_GRAIN * grain / grain.std(), where)


# Order maps --------------------------------------------------------------------------------------

RIM_PAST_FRAME = (0.10, 0.06, 0.03)     # how far outside the frame's sides, bottom and top the helmet's rim runs, in frame heights


def rim_distances(n):
    """How far each texel of a frame-filling map is from the helmet's rim, in frame heights, read three
    ways: from the live silhouette alone; from the silhouette or the frame's border; and the same
    with the rim where it really runs, a little outside the border."""
    u, v, _, _ = screen_grid(n)
    solid = live_silhouette(n, n) >= 0.5
    ring = np.pad(solid, 1, mode="edge")
    ey, ex = np.nonzero(solid & ~(ring[:-2, 1:-1] & ring[2:, 1:-1] & ring[1:-1, :-2] & ring[1:-1, 2:]))
    oy, ox = np.nonzero(~solid)
    dist = np.zeros((n, n))
    dist[oy, ox] = np.concatenate([
        np.sqrt((((oy[i:i + 2048, None] - ey) / n) ** 2 + ((ox[i:i + 2048, None] - ex) * V2_ASPECT / n) ** 2).min(axis=1))
        for i in range(0, oy.size, 2048)])
    side, bottom, top = RIM_PAST_FRAME
    sides = np.minimum(u, 1.0 - u) * V2_ASPECT
    return (np.minimum(dist, np.minimum(sides, np.minimum(v, 1.0 - v))),
            np.minimum(dist, np.minimum(sides + side, np.minimum(v + bottom, 1.0 - v + top))), dist)


def character_only(field, glass, distances):
    """The field less its trend from the rim to the centre. A noise draw with patches this broad leans
    toward the rim or the centre by chance; left in, the map would add to, or work against, the shape
    the stage's soft rim gives. For each way of reading the distance in turn, three times over, the
    field's mean at each distance (twelve equal shares of the glass, joined by straight lines) is
    taken off. What "near the rim" means is then of little matter: the map's mean there and in the
    middle of the glass agree whichever of them is asked."""
    for _ in range(3):
        for distance in distances:
            edges = np.quantile(distance[glass], np.linspace(0.0, 1.0, 13))
            zones = [glass & (distance >= lo) & (distance <= hi) for lo, hi in zip(edges[:-1], edges[1:])]
            field = equalise(field - np.interp(distance, [distance[z].mean() for z in zones], [field[z].mean() for z in zones]), glass)
    return field


def order_rim_field(n):
    """Weather fog, character only: broad soft patches with no direction and no rim shape."""
    return blur(0.90 * frame_noise("noise-lo", 0.0, n) + 0.30 * frame_noise("noise-mid", 0.0, n), 12.0, wrap=False)


def order_side_field(n):
    """Steam from the left: the front crosses to the right and leads a little along the top, with
    soft billows. The fast steam bloom runs over the same map."""
    u, v, _, _ = screen_grid(n)
    return u - 0.10 * (v - 0.5) + 0.070 * frame_noise("noise-lo", 6.3, n) + 0.025 * frame_noise("noise-mid", 6.3, n)


def order_clear_field(n):
    """Clearing, character only: soft patches that hold on a little longer than their surroundings."""
    return blur(0.75 * frame_noise("noise-lo", 3.1, n) + 0.45 * frame_noise("noise-mid", 3.1, n), 9.0, wrap=False)


ORDER_MAPS = (("order-rim", order_rim_field, 18820101, True), ("order-side", order_side_field, 18820102, False),
              ("order-clear", order_clear_field, 18820103, True))       # name, field, seed, character only


def author_order(out):
    glass = live_silhouette(ORDER_PX, ORDER_PX) < 0.5
    distances = rim_distances(ORDER_PX)
    for name, field, seed, character in ORDER_MAPS:
        rng = np.random.default_rng(seed)
        a = field(ORDER_PX)
        a = grained(equalise(character_only(a, glass, distances) if character else a, glass), glass, rng)
        write_gray(os.path.join(out, "visor/fog/%s.png" % name), a, seed + 50)
        share = np.histogram(a[glass], bins=16, range=(0.0, 1.0))[0] * 100.0 / glass.sum()
        report3("fog/" + name, "%dx%d glass %.1f%% of the map, sixteenths of the range cover %.2f..%.2f%% of it" % (
            ORDER_PX, ORDER_PX, 100.0 * glass.mean(), share.min(), share.max()))
    return len(ORDER_MAPS)


def author_breath(out):
    """order-breath: the patch inside its rect, p across and q up. The mouth is at the bottom centre,
    a tenth of the way up (under the chin piece when the rect sits on it); the patch is a dome above
    it with an uneven outline. 0 at the mouth, 1 at the outline and everywhere outside. The left,
    right and top borders of the map are always outside, so the rect never cuts the patch there."""
    n = BREATH_PX
    rng = np.random.default_rng(18820401)
    c = (np.arange(n) + 0.5) / n
    p, q = np.meshgrid(c, c)
    mouth = 0.10
    ex = (p - 0.5) / 0.44
    ey = np.where(q >= mouth, (q - mouth) / (0.90 - mouth), (mouth - q) / (mouth + 0.06))
    reach = np.hypot(ex, ey) + 0.060 * frame_noise("noise-lo", 9.4, n) + 0.025 * frame_noise("noise-mid", 9.4, n)
    reach += 2.0 * smoothstep(0.05, 0.0, np.minimum(np.minimum(p, 1.0 - p), 1.0 - q))
    patch = reach < 1.0
    a = np.where(patch, grained(equalise(reach, patch), patch, rng), 1.0)
    write_gray(os.path.join(out, "visor/fog/order-breath.png"), a, 18820451)
    share = np.histogram(a[patch], bins=16, range=(0.0, 1.0))[0] * 100.0 / patch.sum()
    border = np.concatenate([a[:, 0], a[:, -1], a[-1, :]])
    report3("fog/order-breath", "%dx%d patch %.1f%% of the map, sixteenths of the range cover %.2f..%.2f%% of it, "
            "lowest value on the left, right and top borders %.3f" % (n, n, 100.0 * patch.mean(), share.min(), share.max(), border.min()))


def author_condensation(out):
    """condensation-normal: fine droplets as spherical caps on a wrapped tile, radius 5 to 18 texels
    (the stage reads about 3.5 texels per pixel, so finer drops average away). The slope is capped at
    0.75, so the stored normal stays well inside the unit circle. No dither: flat glass is exactly
    (128, 128, 255). Seed 11 and the top-down drawing order are those of the mock Lawson reviewed,
    so the drops lie where they lay in its clips."""
    n = CONDENSATION_PX
    rng = np.random.default_rng(11)
    height = np.zeros((n, n))
    for _ in range(700):
        cx, cy = rng.uniform(0.0, n), rng.uniform(0.0, n)
        r = float(np.clip(rng.lognormal(math.log(9.0), 0.35), 5.0, 18.0))
        span = int(math.ceil(r)) + 1
        ys, xs = np.mgrid[-span:span + 1, -span:span + 1]
        py, px = (int(cy) + ys) % n, (int(cx) + xs) % n
        d2 = ((int(cx) + xs - cx) ** 2 + (int(cy) + ys - cy) ** 2) / (r * r)
        height[py, px] = np.maximum(height[py, px], 0.5 * r * np.sqrt(np.clip(1.0 - d2, 0.0, 1.0)))
    gx, gy = gradient(blur(height[::-1], 0.7, wrap=True), 1.0, wrap=True)
    squeeze = np.minimum(1.0, 0.75 / np.maximum(np.hypot(gx, gy), 1e-9))
    nx, ny = -gx * squeeze, -gy * squeeze
    write_quantised(os.path.join(out, "visor/fog/condensation-normal.png"),
                    encode_normal(np.stack([nx, ny, np.sqrt(1.0 - nx * nx - ny * ny)], axis=-1)), None)
    report3("fog/condensation-normal", "%dx%d mean n.xy %.5f %.5f, longest n.xy %.3f, flat texels %.1f%%" % (
        n, n, nx.mean(), ny.mean(), np.hypot(nx, ny).max(), 100.0 * (np.hypot(nx, ny) < 1e-6).mean()))


def author_v3(out, only):
    written = 0
    if "order" in only:
        written += author_order(out)
    if "breath" in only:
        author_breath(out)
        written += 1
    if "condensation" in only:
        author_condensation(out)
        written += 1
    return written


# ----------------------------------------------------------------------------------------------
# Version 4 (#1882 R6-BT): blood and rain on the glass, numpy only.
#
# Blood: six maps, 512 square, two channels in an RGB file (B = 0), 10 texels of empty border.
#   R  thickness of the blood once the stamp has fully arrived, 0 = clear glass. A drop is a low flat
#      stain with a crisp contact line; a smear is a thin film.
#   G  arrival order, 0 = the first texel to get blood, 1 = the last. The stage moves a front from 0
#      to 1 and shows R where the front has passed G. The order is carried a few texels out past each
#      drop's edge, so filtering and mips never mix it with "never" (1).
# Impacts are round (any rotation, the impact point at the centre). Sprays travel +X (the source is
# off the left edge); the stage turns them so +X points away from the gore.
# The maps Lawson reviewed in the mock clips were made by this code with these seeds.
#
# Each map also has a short list of run start points (u, v, weight): the low points of its thickest
# parts, where a run can let go. They are printed, not stored; the stage keeps them as constants.
#
# Rain: one bead tile, 512 square, repeating with no seam. R, G = a bead's outward surface slope
# (0.5 = flat), B = the wetness the glass needs before that bead shows (1 = no bead).
#
# Both stages need the helmet's edges on the CPU (the live rim is a GPU texture). EDGE_SAMPLES heights
# of the top band's lower edge and of the chin piece's upper edge are printed from the measured
# profiles the fallback rim mask is drawn from.

BLOOD_PX = 512
BLOOD_BORDER = 10
BLOOD_DOME_FLOOR = 0.34     # thickness at the contact line, as a share of the dome's top
BLOOD_ORDER_SPREAD = 6      # texels the order is carried out past a drop's edge
RAIN_PX = 512
RAIN_SEED = 18820501
RAIN_BEADS = 480
RAIN_BEAD_R = (3.4, 12.0)   # texels
RAIN_BEAD_SHAPE = 2.0       # sizes follow a power law: many small, few large
RAIN_BEAD_GAP = 1.5         # texels of dry glass kept between two beads
RAIN_BEAD_LENS = 0.82       # how fast the slope rises toward the contact line (0 = a paraboloid)
EDGE_SAMPLES = 64


def report4(name, text):
    print("VISOR_TEX4 %s %s" % (name, text))


def unit_noise(rng, n, sigma):
    """Blurred white noise, zero mean, unit deviation."""
    a = blur(rng.standard_normal((n, n)), sigma, wrap=False)
    return (a - a.mean()) / a.std()


def ring_noise(rng, cells):
    """Smooth periodic noise over an angle: returns f(theta) in about -1..1."""
    v = rng.uniform(-1.0, 1.0, cells)

    def f(theta):
        x = (np.asarray(theta) / (2.0 * math.pi)) % 1.0 * cells
        i = np.floor(x).astype(np.int64)
        t = x - i
        t = t * t * (3.0 - 2.0 * t)
        return v[i % cells] * (1.0 - t) + v[(i + 1) % cells] * t
    return f


def pareto(rng, lo, hi, shape):
    """Sizes with many small and few large: lo * u^(-1/shape), cut at hi."""
    return float(min(hi, lo * (1.0 - rng.random()) ** (-1.0 / shape)))


def blood_dome(d, r):
    """Cross-section of a sessile drop: 1 at the centre, BLOOD_DOME_FLOOR at the contact line (d = r),
    with one texel of antialiasing outside it."""
    q = np.clip(1.0 - (d / np.maximum(r, 1e-6)) ** 2, 0.0, 1.0)
    return (BLOOD_DOME_FLOOR + (1.0 - BLOOD_DOME_FLOOR) * np.sqrt(q)) * np.clip(r - d + 0.5, 0.0, 1.0)


class BloodSheet:
    """One blood map being drawn: thickness T and order O (rows bottom-up, texels). Where two shapes
    overlap, the thicker one keeps its thickness and its order."""

    def __init__(self, rng):
        self.n, self.rng = BLOOD_PX, rng
        self.T = np.zeros((self.n, self.n))
        self.O = np.ones((self.n, self.n))
        self.starts = []        # (x, y, weight): where a run can start, texels

    def window(self, x0, y0, x1, y1):
        n, b = self.n, BLOOD_BORDER
        ix0, iy0 = max(b, int(math.floor(x0))), max(b, int(math.floor(y0)))
        ix1, iy1 = min(n - b, int(math.ceil(x1)) + 1), min(n - b, int(math.ceil(y1)) + 1)
        if ix1 <= ix0 or iy1 <= iy0:
            return None
        ys, xs = np.mgrid[iy0:iy1, ix0:ix1]
        return (slice(iy0, iy1), slice(ix0, ix1)), xs + 0.5, ys + 0.5

    def commit(self, sl, t, o):
        take = t > self.T[sl]
        self.O[sl] = np.where(take, o, self.O[sl])
        self.T[sl] = np.where(take, t, self.T[sl])

    def drop(self, x, y, r, h, o):
        self.smear(x, y, r, 1.0, 0.0, 0.0, h, o, o)

    def smear(self, x, y, r, dx, dy, length, h, o0, o1, tail=0.5):
        """A drop that struck the glass at (x, y) while travelling along (dx, dy): a flat stain with an
        uneven outline, a little thicker toward its middle, drawn out along its travel, and a thin
        narrow streak beyond it (`length`, texels). Not a ball: a drop on glass is a low, flat lens.
        Order runs from o0 where it struck to o1 at the streak's end."""
        rng = self.rng
        stretch = 1.0 + min(0.9, 0.22 * length / max(r, 1e-6))
        if rng.random() < 0.5:
            length = 0.0        # half the drops leave no streak, only the drawn-out stain
        long = r * stretch
        ex, ey = x + dx * (long + length), y + dy * (long + length)
        m = long + 2.0
        w = self.window(min(x, ex) - m, min(y, ey) - m, max(x, ex) + m, max(y, ey) + m)
        if w is None:
            return
        sl, xs, ys = w
        a = (xs - x) * dx + (ys - y) * dy
        q = -(xs - x) * dy + (ys - y) * dx
        # The stain: an ellipse, blunter where it struck, with a wavy outline.
        ang = np.arctan2(q, a)
        wave = 1.0 + (0.10 * np.cos(2.0 * ang + rng.uniform(0, 6.28)) + 0.08 * np.cos(3.0 * ang + rng.uniform(0, 6.28))
                      + 0.05 * np.cos(5.0 * ang + rng.uniform(0, 6.28))) * min(1.0, r / 5.0)
        centre = long - r
        dn = np.hypot((a - centre) / long, q / r) / wave
        inside = np.clip((1.0 - dn) * r + 0.5, 0.0, 1.0)
        t = h * (0.58 + 0.42 * (1.0 - np.clip(dn, 0.0, 1.0) ** 3)) * inside
        s = np.clip((a - centre) / max(long + length - centre, 1e-6), 0.0, 1.0)
        if length > 1.0:
            start = centre + long * 0.7
            u = np.clip((a - start) / max(length + long * 0.3, 1e-6), 0.0, 1.0)
            half = np.maximum(0.7, r * 0.34 * (1.0 - u) ** 0.7)
            beyond = np.maximum(a - (start + length + long * 0.3), 0.0)
            d = np.hypot(q, beyond)
            streak = h * tail * 0.75 * (1.0 - 0.7 * u) * np.clip(half - d + 0.5, 0.0, 1.0) * (a > start)
            t = np.maximum(t, streak)
        self.commit(sl, t, o0 + (o1 - o0) * s)

    def capsule(self, x0, y0, x1, y1, w0, w1, h0, h1, o0, o1):
        """A tapered finger from (x0, y0) to (x1, y1): half-width w0 to w1, thickness h0 to h1."""
        m = max(w0, w1) + 1
        w = self.window(min(x0, x1) - m, min(y0, y1) - m, max(x0, x1) + m, max(y0, y1) + m)
        if w is None:
            return
        sl, xs, ys = w
        vx, vy = x1 - x0, y1 - y0
        s = np.clip(((xs - x0) * vx + (ys - y0) * vy) / max(vx * vx + vy * vy, 1e-9), 0.0, 1.0)
        d = np.hypot(xs - (x0 + vx * s), ys - (y0 + vy * s))
        self.commit(sl, (h0 + (h1 - h0) * s) * blood_dome(d, w0 + (w1 - w0) * s), o0 + (o1 - o0) * s)

    def inside_border(self, t):
        n, b = self.n, BLOOD_BORDER
        keep = np.zeros((n, n), bool)
        keep[b:n - b, b:n - b] = True
        return np.where(keep, t, 0.0)

    def mass(self, blobs, iso, h, o, vary=1.0):
        """Blobs (x, y, r) merged as one liquid body, thickest where most of them overlap. `o` is an
        order array over the tile; `vary` scales the relief."""
        n = self.n
        ys, xs = np.mgrid[0:n, 0:n] + 0.5
        f = np.zeros((n, n))
        for bx, by, br in blobs:
            f += np.clip(1.0 - ((xs - bx) ** 2 + (ys - by) ** 2) / (br * br), 0.0, 1.0) ** 3
        f = f * (1.0 + 0.45 * unit_noise(self.rng, n, 5.0))       # an uneven outline, not arcs of circles
        gy, gx = np.gradient(f)
        edge = np.clip((f - iso) / np.maximum(np.hypot(gx, gy), 1e-6) + 0.5, 0.0, 1.0)
        # A low, flat pool with a rounded edge, a little thicker where its lobes overlap: not a ball.
        plateau = np.sqrt(np.clip((f - iso) / 0.45, 0.0, 1.0))
        relief = 0.72 * plateau + 0.28 * np.sqrt(np.clip((f - iso) / (f.max() - iso), 0.0, 1.0))
        t = h * edge * (0.5 + 0.5 * np.clip(relief * vary, 0.0, 1.0))
        self.commit((slice(0, n), slice(0, n)), self.inside_border(t), o)

    def film(self, t, o):
        self.commit((slice(0, self.n), slice(0, self.n)), self.inside_border(t), o)

    def done(self):
        """Thickness, order and run start points of the finished map."""
        grain = 0.90 + 0.10 * np.clip(unit_noise(self.rng, self.n, 5.0) * 0.5 + 0.5, 0.0, 1.0)     # so it dries and wears unevenly
        T = self.T * grain
        O = np.where(T > 0.004, self.O, np.nan)
        for _ in range(BLOOD_ORDER_SPREAD):
            p = np.pad(O, 1, mode="edge")
            near = np.fmin.reduce([p[1 + dy:1 + dy + self.n, 1 + dx:1 + dx + self.n] for dy in (-1, 0, 1) for dx in (-1, 0, 1)])
            O = np.where(np.isnan(O), near, O)
        return np.clip(T, 0.0, 1.0), np.clip(np.where(np.isnan(O), 1.0, O), 0.0, 1.0), list(self.starts)


BLOOD_IMPACT = {
    "impact-1": dict(seed=18820401, core=58.0, lobes=6, spines=5, streaks=70, sats=110, film=1.7, sag=0.0, hang=0),
    "impact-2": dict(seed=18820402, core=48.0, lobes=5, spines=6, streaks=90, sats=140, film=2.0, sag=0.0, hang=0),
    "impact-heavy": dict(seed=18820403, core=96.0, lobes=9, spines=6, streaks=80, sats=90, film=1.45, sag=0.3, hang=5),
}


def blood_impact(name):
    """An impact that spreads from the tile centre: an uneven merged body, thickest where its lobes
    overlap; a thin film thrown out around it in fine radial streaks, longer on one side; a few
    fingers; drops flung out along the streaks."""
    p = BLOOD_IMPACT[name]
    rng = np.random.default_rng(p["seed"])
    n = BLOOD_PX
    c = n * 0.5
    s = BloodSheet(rng)
    ys, xs = np.mgrid[0:n, 0:n] + 0.5
    dx, dy = xs - c, ys - c
    dist, theta = np.hypot(dx, dy), np.arctan2(dy, dx)
    reach = n * 0.5 - BLOOD_BORDER
    lean = rng.uniform(0.0, 2.0 * math.pi) if not p["hang"] else rng.uniform(math.pi * 1.2, math.pi * 1.8)   # the side it is thrown toward

    def toward(a):
        return 1.0 + 0.55 * math.cos(a - lean)

    # The body.
    core = p["core"]
    blobs = [(c + rng.uniform(-5, 5), c + rng.uniform(-5, 5), core * 1.2)]
    for i in range(p["lobes"]):
        a = 2.0 * math.pi * (i + rng.uniform(-0.45, 0.45)) / p["lobes"]
        r = core * rng.uniform(0.28, 0.62)
        d = core * rng.uniform(0.45, 1.05) * (0.8 + 0.25 * toward(a))
        blobs.append((c + math.cos(a) * d, c + math.sin(a) * d - p["sag"] * core * 0.4, r * 1.25))
    hang = []
    for i in range(p["hang"]):      # heavy lobes along the lower edge: where the runs start
        x = c + core * (-0.85 + 1.7 * (i + rng.uniform(0.15, 0.85)) / p["hang"])
        r = rng.uniform(17.0, 30.0)
        y = c - core * rng.uniform(0.80, 1.12) - p["sag"] * core * 0.4
        blobs.append((x, y, r * 1.25))
        hang.append((x, y - r * 0.45, r))

    # Order: the distance from the impact point, pulled ahead along some angles and roughened, so
    # the front is ragged and never a clean circle. The body fills over the first six tenths.
    tongue, rough = ring_noise(rng, 19), unit_noise(rng, n, 5.0)
    surface = 0.80 + 0.20 * np.clip(unit_noise(rng, n, 7.0) * 0.6 + 0.5, 0.0, 1.0)
    if p["sag"]:
        surface = surface * (0.72 + 0.28 * np.clip(0.5 - dy / (core * 2.4), 0.0, 1.0))     # more of it hangs low
    spread = np.clip(dist / (core * 1.9) * (1.0 - 0.30 * tongue(theta)) + 0.04 * rough, 0.0, 1.0)
    s.mass(blobs, 0.30, 1.0, 0.62 * spread, surface)
    body_reach = float(dist[s.T > 0.3].max())
    bins = np.floor((theta + math.pi) / (2.0 * math.pi) * 180.0).astype(np.int64) % 180
    edge_r = np.zeros(180)
    np.maximum.at(edge_r, bins[s.T > 0.3], dist[s.T > 0.3])

    def body_edge(a):
        return float(edge_r[int((a + math.pi) / (2.0 * math.pi) * 180.0) % 180])

    # The film: fine radial streaks, thin, with gaps. It leads the body a little.
    for _ in range(p["streaks"]):
        a = rng.uniform(0.0, 2.0 * math.pi)
        if rng.random() > toward(a) / 1.55:
            continue
        ca, sa = math.cos(a), math.sin(a)
        a = math.atan2(sa, ca)
        r0 = max(4.0, body_edge(a) - rng.uniform(3.0, 10.0))
        r1 = min(r0 + core * p["film"] * pareto(rng, 0.35, 1.6, 1.4) * toward(a) * 0.8, reach - 6.0)
        w0 = pareto(rng, 2.2, 7.0, 1.6)
        thick = rng.uniform(0.18, 0.45)
        o0, o1 = 0.55 * r0 / (core * 1.9), min(0.95, 0.15 + 0.80 * r1 / reach)
        s.capsule(c + ca * r0, c + sa * r0, c + ca * r1, c + sa * r1, w0, max(1.4, w0 * 0.55), thick, thick * 0.3, o0, o1)
        if rng.random() < 0.3:
            s.drop(c + ca * r1, c + sa * r1, max(2.4, w0 * 0.8), 0.6, o1)
    grain = unit_noise(rng, n, 2.2)
    haze = (0.07 + 0.03 * grain) * smoothstep(0.0, 0.3, 1.0 - dist / (body_reach * 1.25) + 0.12 * grain)
    s.film(np.clip(haze, 0.0, 0.2), 0.55 * spread)

    # Fingers: a few thick ones, uneven, that thin to a point or let a drop go.
    angles = []
    for i in range(p["spines"]):
        a = lean + rng.normal(0.0, 1.1) if rng.random() < 0.6 else rng.uniform(0.0, 2.0 * math.pi)
        angles.append(a)
        ca, sa = math.cos(a), math.sin(a)
        r0 = core * 0.7
        r1 = min(r0 + core * rng.uniform(0.5, 1.5) * toward(a), reach - 16.0)
        w0, w1 = rng.uniform(4.5, 8.5), rng.uniform(1.2, 2.6)
        bend = rng.uniform(-0.12, 0.12) * (r1 - r0)
        mx, my = c + ca * (r0 + r1) * 0.5 - sa * bend, c + sa * (r0 + r1) * 0.5 + ca * bend
        ex, ey = c + ca * r1, c + sa * r1
        o0, o1 = 0.25, min(0.9, 0.25 + 0.70 * r1 / reach)
        s.capsule(c + ca * r0, c + sa * r0, mx, my, w0, (w0 + w1) * 0.55, 0.85, 0.65, o0, (o0 + o1) * 0.5)
        s.capsule(mx, my, ex, ey, (w0 + w1) * 0.55, w1, 0.65, 0.45, (o0 + o1) * 0.5, o1)
        r = r1 + rng.uniform(6.0, 16.0)
        for _ in range(int(rng.integers(1, 4))):        # drops flung on past the tip
            if r > reach - 8.0:
                break
            rr = rng.uniform(3.0, 6.5)
            s.smear(c + ca * r, c + sa * r, rr, ca, sa, rr * rng.uniform(0.8, 3.0), 0.75, 0.28 + 0.68 * r / reach,
                    0.33 + 0.68 * r / reach)
            r += rng.uniform(12.0, 30.0)

    # Satellites: many small, few large; drawn out along the way they flew.
    for _ in range(p["sats"]):
        a = angles[int(rng.integers(len(angles)))] + rng.normal(0.0, 0.22) if rng.random() < 0.45 else rng.uniform(0.0, 2.0 * math.pi)
        if rng.random() > toward(a) / 1.55:
            continue
        r = body_reach * (0.9 + 1.7 * rng.random() ** 1.5)
        if r > reach - 6.0:
            continue
        rr = pareto(rng, 2.6, 10.0, 1.8)
        ca, sa = math.cos(a), math.sin(a)
        o = min(0.93, 0.28 + 0.66 * r / reach + rng.uniform(-0.03, 0.03))
        s.smear(c + ca * r, c + sa * r, rr, ca, sa, rr * rng.uniform(0.3, 3.2), min(1.0, 0.45 + rr / 13.0), o, o + 0.05)

    # Where a run can start: the low points of the body's thickest lower parts.
    for x, y, r in hang:
        s.starts.append((x, y, r / 30.0))
    for bx, by, br in sorted(blobs[1:], key=lambda b: b[1]):
        if by < c - core * 0.2 and len(s.starts) < 7:
            s.starts.append((bx, by - br * 0.3, br / 1.25 / (core * 0.62)))
    return s.done()


BLOOD_SPRAY = {
    "spray-fine": dict(seed=18820411, specks=380, drops=26, drop_r=(2.6, 6.0), blobs=0, blob_r=(0.0, 0.0), cone=0.50,
                       masses=0, mass_r=(0.0, 0.0), strings=5),
    "spray-mixed": dict(seed=18820412, specks=320, drops=45, drop_r=(2.8, 8.0), blobs=3, blob_r=(7.0, 11.0), cone=0.42,
                        masses=1, mass_r=(15.0, 21.0), strings=6),
    "spray-heavy": dict(seed=18820413, specks=360, drops=60, drop_r=(3.0, 10.0), blobs=6, blob_r=(9.0, 15.0), cone=0.60,
                        masses=3, mass_r=(27.0, 40.0), strings=7),
}


def blood_spray(name):
    """Drops thrown from a source off the left edge: each strikes at a point and leaves a short smear
    pointing away from the source. Many fly in strings, largest first. Order: the near (left) side
    first; a drop's smear follows its head."""
    p = BLOOD_SPRAY[name]
    rng = np.random.default_rng(p["seed"])
    n = BLOOD_PX
    s = BloodSheet(rng)
    src = (-0.55 * n, 0.5 * n)
    lo, hi = BLOOD_BORDER + 4.0, n - BLOOD_BORDER - 4.0

    def place(bias, margin=0.0):
        """A point in the cone; bias > 1 crowds the near side."""
        for _ in range(80):
            a = rng.normal(0.0, p["cone"] * 0.5)
            d = n * (0.58 + 1.45 * rng.random() ** bias)
            x, y = src[0] + math.cos(a) * d, src[1] + math.sin(a) * d
            if lo + margin < x < hi - margin and lo + margin < y < hi - margin:
                return x, y, math.cos(a), math.sin(a)
        return None

    def when(x):
        return float(np.clip(0.04 + 0.70 * (x - lo) / (hi - lo) + rng.uniform(-0.04, 0.04), 0.0, 0.78))

    # Masses: gore that landed in one piece. An uneven merged body drawn out along its travel, thin
    # streaks thrown on ahead of it, a heavy lower lobe. They spread, and the runs start here.
    if p["masses"]:
        ys, xs = np.mgrid[0:n, 0:n] + 0.5
        for _ in range(p["masses"]):
            got = place(1.8, 80.0)
            if got is None:
                continue
            x, y, ca, sa = got
            x = min(x, n * 0.58)
            big = rng.uniform(*p["mass_r"])
            blobs = [(x, y, big * 1.25)]
            for _ in range(int(rng.integers(4, 8))):
                t = rng.uniform(-0.3, 1.0)
                blobs.append((x + ca * big * 1.9 * t + rng.normal(0, big * 0.35), y + sa * big * 1.9 * t + rng.normal(0, big * 0.45),
                              big * rng.uniform(0.35, 0.7) * 1.25))
            low = min(blobs, key=lambda b: b[1] - b[2])
            blobs.append((low[0] + rng.normal(0, 4.0), low[1] - low[2] * 0.45, big * 0.5 * 1.25))
            d = np.hypot(xs - x, ys - y)
            o = when(x)
            surface = 0.78 + 0.22 * np.clip(unit_noise(rng, n, 6.0) * 0.6 + 0.5, 0.0, 1.0)
            s.mass(blobs, 0.30, 1.0, np.clip(o + 0.22 * d / (big * 3.0), 0.0, 1.0), surface)
            for _ in range(int(rng.integers(8, 15))):
                j = rng.normal(0.0, 0.45)
                fa, fs = ca * math.cos(j) - sa * math.sin(j), sa * math.cos(j) + ca * math.sin(j)
                r0, r1 = big * rng.uniform(0.6, 1.3), big * rng.uniform(1.8, 4.2)
                w0 = rng.uniform(1.8, 4.2)
                thick = rng.uniform(0.25, 0.5)
                x1, y1 = x + fa * r1, y + fs * r1
                if not (lo < x1 < hi and lo < y1 < hi):
                    continue
                s.capsule(x + fa * r0, y + fs * r0, x1, y1, w0, 1.2, thick, thick * 0.3, o + 0.1, min(0.95, o + 0.3))
                if rng.random() < 0.4:
                    s.drop(x1, y1, rng.uniform(2.2, 4.0), 0.6, min(0.95, o + 0.3))
            s.starts.append((blobs[-1][0], blobs[-1][1] - big * 0.25, 1.0))
    for _ in range(p["blobs"]):
        r = rng.uniform(*p["blob_r"])
        got = place(1.5, r * 1.6)
        if got is None:
            continue
        x, y, ca, sa = got
        o = when(x)
        s.smear(x, y, r, ca, sa, r * rng.uniform(1.0, 2.6), 1.0, o, o + 0.20, tail=0.5)
        if rng.random() < 0.5:
            s.drop(x + ca * r * 5.2, y + sa * r * 5.2, r * rng.uniform(0.18, 0.32), 0.7, o + 0.22)
        if r > 10.0:
            s.starts.append((x + ca * r * 0.4, y - r * 0.6, r / 16.0))
    for _ in range(p["strings"]):       # a string of drops along one line of flight, largest first
        got = place(1.6, 12.0)
        if got is None:
            continue
        x, y, ca, sa = got
        r = rng.uniform(p["drop_r"][0] * 1.3, p["drop_r"][1])
        for _ in range(int(rng.integers(4, 10))):
            if not (lo + r < x < hi - r and lo + r < y < hi - r) or r < 2.4:
                break
            o = when(x)
            s.smear(x, y, r, ca, sa, r * rng.uniform(1.0, 3.5), min(1.0, 0.5 + r / 16.0), o, o + 0.14)
            step = r * rng.uniform(3.0, 6.5)
            x, y, r = x + ca * step + rng.normal(0, 1.5), y + sa * step + rng.normal(0, 1.5), r * rng.uniform(0.62, 0.9)
    for _ in range(p["drops"]):
        got = place(1.25, 6.0)
        if got is None:
            continue
        x, y, ca, sa = got
        r = pareto(rng, p["drop_r"][0], p["drop_r"][1], 2.0)
        j = rng.normal(0.0, 0.10)
        ca, sa = ca * math.cos(j) - sa * math.sin(j), sa * math.cos(j) + ca * math.sin(j)
        o = when(x)
        s.smear(x, y, r, ca, sa, r * rng.uniform(0.8, 4.0), min(1.0, 0.5 + r / 16.0), o, o + 0.16)
    for _ in range(p["specks"]):
        got = place(1.0)
        if got is None:
            continue
        x, y, ca, sa = got
        r = pareto(rng, 1.8, 4.0, 2.4)
        o = when(x)
        s.smear(x, y, r, ca, sa, r * rng.uniform(0.0, 2.6), 0.62, o, o + 0.08)
    return s.done()


BLOOD_MAPS = (("impact-1", blood_impact), ("impact-2", blood_impact), ("impact-heavy", blood_impact),
              ("spray-fine", blood_spray), ("spray-mixed", blood_spray), ("spray-heavy", blood_spray))


def author_blood(out):
    for name, make in BLOOD_MAPS:
        t, o, starts = make(name)
        write_quantised(os.path.join(out, "visor/blood/%s.png" % name), np.stack([t, o, np.zeros_like(t)], axis=-1), None)
        report4("blood/" + name, "%dx%d covered %.1f%% mean thickness %.3f run starts (u, v, weight): %s" % (
            BLOOD_PX, BLOOD_PX, 100.0 * (t > 0.02).mean(), t.mean(),
            " ".join("(%.3f, %.3f, %.2f)" % (x / BLOOD_PX, y / BLOOD_PX, w) for x, y, w in starts) or "none"))
    return len(BLOOD_MAPS)


def rain_bead_tile():
    """Slope X, slope Y (+Y up the tile) and wetness threshold of the bead tile, rows top-down, and
    the number of beads placed. Beads are squashed ovals at random turns, placed large first so they
    find room, and wrap at the tile's edges."""
    n = RAIN_PX
    rng = np.random.default_rng(RAIN_SEED)
    radii = sorted((min(RAIN_BEAD_R[1], RAIN_BEAD_R[0] * (1.0 - rng.random()) ** (-1.0 / RAIN_BEAD_SHAPE))
                    for _ in range(RAIN_BEADS)), reverse=True)
    cell = 32
    cells = {}
    placed = []
    for r in radii:
        for _ in range(40):
            x, y = rng.random() * n, rng.random() * n
            cx, cy = int(x // cell), int(y // cell)
            clear = True
            for gy in (cy - 1, cy, cy + 1):
                for gx in (cx - 1, cx, cx + 1):
                    for ox, oy, orad in cells.get((gx % (n // cell), gy % (n // cell)), ()):
                        dx, dy = abs(x - ox), abs(y - oy)
                        dx, dy = min(dx, n - dx), min(dy, n - dy)
                        if dx * dx + dy * dy < (r + orad + RAIN_BEAD_GAP) ** 2:
                            clear = False
            if clear:
                cells.setdefault((cx, cy), []).append((x, y, r))
                placed.append((x, y, r, rng.uniform(0.80, 1.0), rng.uniform(0.0, math.pi), rng.random()))
                break
    order = np.argsort(np.argsort([p[2] for p in placed]))          # 0 = the smallest
    X, Y, T = np.zeros((n, n)), np.zeros((n, n)), np.ones((n, n))
    for (x, y, r, squash, turn, chance), rank in zip(placed, order):
        # Any size can come early; the largest need wetter glass.
        when = float(np.clip(0.05 + 0.65 * chance + 0.25 * (rank / max(len(placed) - 1, 1)) ** 2, 0.04, 0.96))
        m = int(r + 3)
        cols, rows = (np.arange(int(x) - m, int(x) + m + 1)), (np.arange(int(y) - m, int(y) + m + 1))
        dx, dy = np.meshgrid(cols + 0.5 - x, rows + 0.5 - y)
        c, s = math.cos(turn), math.sin(turn)
        a, b = (c * dx + s * dy) / r, (-s * dx + c * dy) / (r * squash)
        d = np.hypot(a, b)
        cover = np.clip((1.0 - d) * r * squash + 0.5, 0.0, 1.0)
        dn = np.minimum(d, 1.0)
        slope = dn * math.sqrt(1.0 - RAIN_BEAD_LENS) / np.sqrt(1.0 - RAIN_BEAD_LENS * dn * dn)
        length = np.maximum(np.hypot(dx, dy), 1e-6)
        ix = np.ix_(rows % n, cols % n)
        hit = cover > 0.0
        X[ix] = np.where(hit, dx / length * slope * cover, X[ix])
        Y[ix] = np.where(hit, -dy / length * slope * cover, Y[ix])
        T[ix] = np.where(hit, when, T[ix])
    return X, Y, T, len(placed)


def author_rain(out):
    """beads.png. No dither: dry glass is exactly 128, 128, 255."""
    x, y, t, count = rain_bead_tile()
    rgb = np.stack([x * 0.5 + 0.5, y * 0.5 + 0.5, t], axis=-1)[::-1]
    write_quantised(os.path.join(out, "visor/rain/beads.png"), rgb, None)
    report4("rain/beads", "%dx%d beads %d covered %.1f%% steepest slope %.3f" % (
        RAIN_PX, RAIN_PX, count, 100.0 * (t < 0.999).mean(), np.hypot(x, y).max()))
    return 1


def report_edges():
    """The helmet's two edges at rest for the blood and rain stages: how far the top band and the chin
    piece reach into the frame, in frame heights, at u = (i + 0.5) / EDGE_SAMPLES."""
    at = (np.arange(len(RIM_TOP_BAND)) + 0.5) / len(RIM_TOP_BAND)
    u = (np.arange(EDGE_SAMPLES) + 0.5) / EDGE_SAMPLES
    for name, side, profile in (("brow", "top", RIM_TOP_BAND), ("chin", "bottom", RIM_CHIN)):
        print("VISOR_EDGE %s %d heights from the %s of the frame: %s" % (
            name, EDGE_SAMPLES, side, " ".join("%.4f" % v for v in np.interp(u, at, profile) * 1e-4)))


def author_v4(out, only):
    written = 0
    if "blood" in only:
        written += author_blood(out)
    if "rain" in only:
        written += author_rain(out)
    if written:
        report_edges()
    return written


# ----------------------------------------------------------------------------------------------
# Version 5 (#1882 R6-CT): cracks and frost on the glass, numpy only.
#
# Cracks. One network of cracks, fixed to the helmet, walked out from one impact in three stages
# (crack level 1, level 2 and the break). The stage sends one number, the growth front (0..3; at rest
# it is the crack level) and shows every crack point whose time is behind the front. Two maps cover
# the rectangle WEB_MARGIN times the view in helmet space, so a slid helmet still finds cracks:
#   visor/crack/web.png     R distance to the nearest crack (0 on it, 255 = WEB_DMAX frame heights or
#                           more), G when that crack point appears (time / 3), B 0.
#   visor/crack/plates.png  R, G the tilt of the plate of glass this texel belongs to (128 = flat),
#                           B when the plate comes free (time / 3; 255 = never).
# The outermost texels of both are blank, so a clamped read outside the map finds clean glass.
#
# Frost. Feather crystals rooted on the helmet's rim and the edge of the view, with fine rime between
# them, over the view in helmet space:
#   visor/fog/frost-crystals.png  R ice thickness, G growth order (0 first, 255 last or no ice), B 0.
# The stage shows the ice whose order is behind its frost value; a falling value takes the tips first.
# A read outside the map folds back (Mirror addressing), so the ice goes on past the map's edge when
# the helmet slides.
#
# Lengths are frame heights: x right 0..V2_ASPECT inside the view, y up 0..1. These arrays are top
# row first. The decode rules and the numbers the stage needs are printed (VISOR_CRACK, VISOR_FROST).

# Cracks -----------------------------------------------------------------------------------------

WEB_MARGIN = 1.2
WEB_W, WEB_H = 1024, 512
PLATE_W, PLATE_H = 1024, 512
WEB_X0, WEB_X1 = (0.5 - 0.5 * WEB_MARGIN) * V2_ASPECT, (0.5 + 0.5 * WEB_MARGIN) * V2_ASPECT
WEB_Y0, WEB_Y1 = 0.5 - 0.5 * WEB_MARGIN, 0.5 + 0.5 * WEB_MARGIN
WEB_DMAX = 0.020  # the distance channel's reach
WEB_IMPACT = (0.70 * V2_ASPECT, 0.655)
WEB_SEED = 18820501
WEB_STEP = 0.0035  # walker step
WEB_EARLY = 0.0011  # a texel takes the earlier of two cracks this close in distance
WEB_TIP_THIN = 0.0012  # a crack's tip is this far short of a full line
WEB_OCC = 0.0030  # occupancy cell (cracks do not cross: a later one stops on an earlier one)

# Stage timing: a point at path distance s from where its stage's growth began appears at
# stage + min(WEB_CAP, WEB_START + delay + WEB_SPAN * min(1, s / WEB_REACH) ** WEB_EASE). The front the stage sends moves
# evenly; the ease is in the map. WEB_START and WEB_CAP keep every arrival inside its stage: at a held level
# (front 1, 2 or 3) all of that level's cracks are there and its plates free, and none of the next shows.
WEB_SPAN = (0.86, 0.86, 0.80)
WEB_REACH = (0.42, 0.62, 0.80)
WEB_EASE = (1.35, 1.35, 1.10)
WEB_START, WEB_CAP = 0.03, 0.93


class WebCrack:
    __slots__ = ("x", "y", "t", "s", "ang", "stage", "root", "radial", "ident", "done", "thin")

    def __init__(self, ident, stage, radial=False):
        self.x, self.y, self.t, self.s = [], [], [], []
        self.ang, self.stage, self.radial, self.ident, self.done, self.thin = 0.0, stage, radial, ident, False, 0.0


def web_stage_time(stage, s, delay):
    return stage + min(WEB_CAP, WEB_START + delay + WEB_SPAN[stage] * min(1.0, s / WEB_REACH[stage]) ** WEB_EASE[stage])


class WebNet:
    def __init__(self, seed=WEB_SEED):
        self.rng = np.random.default_rng(seed)
        self.cracks = []
        self.ow, self.oh = int((WEB_X1 - WEB_X0) / WEB_OCC) + 2, int((WEB_Y1 - WEB_Y0) / WEB_OCC) + 2
        self.occ = np.full((self.oh, self.ow), -1, dtype=np.int32)

    # -- growth ----------------------------------------------------------------------------------
    def cell(self, x, y):
        return int((y - WEB_Y0) / WEB_OCC), int((x - WEB_X0) / WEB_OCC)

    def inside(self, x, y, pad=0.0):
        return WEB_X0 - pad < x < WEB_X1 + pad and WEB_Y0 - pad < y < WEB_Y1 + pad

    def new(self, stage, radial=False, thin=0.0):
        """thin: how far short of a full line this crack stays (added to its distance): a hairline."""
        c = WebCrack(len(self.cracks), stage, radial)
        c.thin = thin
        self.cracks.append(c)
        return c

    def grow(self, c, x, y, ang, length, stage, s0, delay, drift=0.22, curl=0.0, kinks=4.0, kink=(0.07, 0.22),
             free=0.014, ignore=()):
        """Extend crack c from (x, y) by `length` along `ang`. s0: the path distance already run in this
        stage; the walker stops on another crack once it is `free` away from its start."""
        rng = self.rng
        if not c.x:
            c.x.append(x), c.y.append(y), c.t.append(web_stage_time(stage, s0, delay)), c.s.append(s0)
        run = 0.0
        ix, iy = WEB_IMPACT
        while run < length:
            ds = min(WEB_STEP, length - run)
            ang += curl * ds + rng.normal(0.0, drift) * math.sqrt(ds)
            if rng.random() < kinks * ds:
                ang += (1.0 if rng.random() < 0.5 else -1.0) * rng.uniform(*kink)
            hx, hy = x + math.cos(ang) * ds * 0.5, y + math.sin(ang) * ds * 0.5
            x, y = x + math.cos(ang) * ds, y + math.sin(ang) * ds
            run += ds
            if not self.inside(x, y):
                c.done = True
                break
            r, q = self.cell(hx, hy)
            hit = self.occ[r, q]
            if hit < 0 or hit == c.ident or hit in ignore:
                r, q = self.cell(x, y)
                hit = self.occ[r, q]
            near_impact = math.hypot(x - ix, y - iy) < 0.022
            if hit >= 0 and hit != c.ident and hit not in ignore and run > free and not near_impact:
                c.x.append(x), c.y.append(y), c.t.append(web_stage_time(stage, s0 + run, delay)), c.s.append(s0 + run)
                c.done = True
                break
            c.x.append(x), c.y.append(y), c.t.append(web_stage_time(stage, s0 + run, delay)), c.s.append(s0 + run)
        c.ang = ang
        self.mark(c)
        return c

    def mark(self, c):
        for i in range(len(c.x)):
            for f in (0.0, 0.5):
                j = min(i + 1, len(c.x) - 1)
                x, y = c.x[i] + (c.x[j] - c.x[i]) * f, c.y[i] + (c.y[j] - c.y[i]) * f
                if self.inside(x, y):
                    r, q = self.cell(x, y)
                    if self.occ[r, q] < 0:
                        self.occ[r, q] = c.ident

    def fork(self, parent, index, stage, length, s0, delay, side=None, spread=(0.30, 0.62), **kw):
        rng = self.rng
        i = max(1, min(len(parent.x) - 1, index))
        ang = math.atan2(parent.y[i] - parent.y[i - 1], parent.x[i] - parent.x[i - 1])
        side = side or (1.0 if rng.random() < 0.5 else -1.0)
        c = self.new(stage, thin=rng.uniform(0.0003, 0.0008))
        return self.grow(c, parent.x[i], parent.y[i], ang + side * rng.uniform(*spread), length, stage, s0, delay,
                         curl=-side * rng.uniform(0.0, 1.2), ignore=(parent.ident,), **kw)

    def at_radius(self, c, radius):
        """Index of the first vertex of a radial crack at or past `radius` from the impact, or None."""
        ix, iy = WEB_IMPACT
        for i in range(len(c.x)):
            if math.hypot(c.x[i] - ix, c.y[i] - iy) >= radius:
                return i
        return None

    def reach(self, c):
        return max(math.hypot(x - WEB_IMPACT[0], y - WEB_IMPACT[1]) for x, y in zip(c.x, c.y))

    def cross(self, stage, r_from, r_to, first=(1.05, 1.45), gap=(1.28, 1.75), chance=0.85, widest=1.25, base_delay=0.0,
              fade=None):
        """The web's cross cracks: between each pair of neighbouring radial cracks, chords at radii of
        that pair's own (so they do not line up into rings). fade: beyond this radius the chance falls to 0 at r_to."""
        rng = self.rng
        ix, iy = WEB_IMPACT
        radials = [(c, self.reach(c)) for c in self.cracks if c.radial]
        due = {}
        made = []
        r = r_from
        while r < r_to:
            alive = []
            for c, far in radials:
                if far >= r + 0.004:
                    i = self.at_radius(c, r)
                    if i is not None:
                        alive.append((math.atan2(c.y[i] - iy, c.x[i] - ix), c, i))
            alive.sort(key=lambda a: a[0])
            for k in range(len(alive)):
                a0, c0, i0 = alive[k]
                a1, c1, i1 = alive[(k + 1) % len(alive)]
                pair = (c0.ident, c1.ident)
                if c0 is c1:
                    continue
                if pair not in due:
                    due[pair] = r * rng.uniform(*first)
                if r < due[pair]:
                    continue
                due[pair] = r * rng.uniform(*gap)
                odds = chance if fade is None or r < fade else chance * max(0.0, (r_to - r) / (r_to - fade))
                if (a1 - a0) % (2.0 * math.pi) > widest or rng.random() > odds:
                    continue
                if rng.random() < 0.5:
                    (c0, i0), (c1, i1) = (c1, i1), (c0, i0)
                # The far end sits a little in or out, so the chord is not square to the radius.
                j = self.at_radius(c1, r * rng.uniform(0.86, 1.16))
                i1 = i1 if j is None else j
                dx, dy = c1.x[i1] - c0.x[i0], c1.y[i1] - c0.y[i0]
                dist = math.hypot(dx, dy)
                if dist < 0.004:
                    continue
                c = self.new(stage, thin=rng.uniform(0.0002, 0.0009))
                # It starts when the front on its radial passes, then runs across to the neighbour.
                start = max(c0.t[i0] - stage, 0.0)
                delay = min(0.9, base_delay + start + rng.uniform(0.0, 0.04))
                self.grow(c, c0.x[i0], c0.y[i0], math.atan2(dy, dx) + rng.uniform(-0.05, 0.05), dist * 1.3, stage, 0.0, delay,
                          drift=0.08, kinks=1.5, kink=(0.03, 0.10), free=min(0.008, dist * 0.5), ignore=(c0.ident,))
                made.append(c)
            r += 0.003
        return made

    # -- the three stages ------------------------------------------------------------------------
    def build(self):
        rng = self.rng
        ix, iy = WEB_IMPACT
        tau = 2.0 * math.pi

        # Stage 0 (level 1): a chip and six cracks, two of them long.
        base = rng.uniform(0.0, tau)
        angles = [base + tau * (k + rng.uniform(-0.28, 0.28)) / 6.0 for k in range(6)]
        lengths = [0.36, 0.11, 0.20, 0.30, 0.09, 0.16]
        firsts = []
        for ang, length in zip(angles, lengths):
            c = self.new(0, radial=True)
            self.grow(c, ix, iy, ang, length * rng.uniform(0.9, 1.1), 0, 0.0, rng.uniform(0.0, 0.05), curl=rng.uniform(-0.6, 0.6))
            firsts.append(c)
        for c in sorted(firsts, key=lambda c: -len(c.x))[:2]:
            i = int(len(c.x) * rng.uniform(0.35, 0.6))
            self.fork(c, i, 0, c.s[-1] * rng.uniform(0.25, 0.4), c.s[i], c.t[i] - WEB_SPAN[0] * min(1.0, c.s[i] / WEB_REACH[0]) ** WEB_EASE[0])
        for _ in range(7):                                           # the chip: short needles
            c = self.new(0, radial=False)
            self.grow(c, ix, iy, rng.uniform(0.0, tau), rng.uniform(0.006, 0.016), 0, 0.0, 0.0, kinks=0.0)

        # Stage 1 (level 2): the first cracks run on and fork, four more leave the impact, the first cross cracks.
        tips = [(c, len(c.x) - 1) for c in firsts if not c.done]
        for c, i in tips:
            self.grow(c, c.x[i], c.y[i], c.ang, rng.uniform(0.14, 0.42), 1, 0.0, rng.uniform(0.0, 0.10), curl=rng.uniform(-0.5, 0.5))
        gaps = sorted(angles)
        for k in rng.permutation(6)[:4]:
            a0, a1 = gaps[k], gaps[(k + 1) % 6] + (tau if k == 5 else 0.0)
            c = self.new(1, radial=True, thin=rng.uniform(0.0, 0.0003))
            self.grow(c, ix, iy, a0 + (a1 - a0) * rng.uniform(0.35, 0.65), rng.uniform(0.10, 0.30), 1, 0.0, rng.uniform(0.0, 0.12),
                      curl=rng.uniform(-0.6, 0.6))
        radials = [c for c in self.cracks if c.radial]
        for c in radials:
            # Forks: off the old part (they start at once) and off the new part (as its tip passes).
            n = len(c.x)
            for _ in range(int(rng.integers(0, 3)) if n > 30 else 0):
                i = int(n * rng.uniform(0.25, 0.9))
                if c.t[i] < 1.0:
                    self.fork(c, i, 1, rng.uniform(0.05, 0.16), 0.0, rng.uniform(0.0, 0.25))
                else:
                    self.fork(c, i, 1, rng.uniform(0.05, 0.18), c.s[i], c.t[i] - 1.0 - WEB_SPAN[1] * min(1.0, c.s[i] / WEB_REACH[1]) ** WEB_EASE[1])
        self.cross(1, 0.035, 0.11, chance=0.38, widest=1.4, base_delay=0.25)
        for _ in range(8):
            c = self.new(1)
            self.grow(c, ix, iy, rng.uniform(0.0, tau), rng.uniform(0.012, 0.030), 1, 0.0, 0.0, kinks=0.0)

        # Stage 2 (level 3, the break): a dense star, rings of cross cracks that cut cells, and the long
        # cracks run to the rim.
        for c in radials:
            if not c.done:
                i = len(c.x) - 1
                self.grow(c, c.x[i], c.y[i], c.ang, rng.uniform(0.25, 0.9), 2, 0.0, rng.uniform(0.0, 0.06), curl=rng.uniform(-0.4, 0.4))
        star = sorted(math.atan2(c.y[min(8, len(c.y) - 1)] - iy, c.x[min(8, len(c.x) - 1)] - ix) % tau for c in radials)
        for k in range(len(star)):
            a0, a1 = star[k], star[(k + 1) % len(star)] + (tau if k == len(star) - 1 else 0.0)
            count = max(1, int(round((a1 - a0) / 0.15)) - 1)
            for j in range(count):
                c = self.new(2, radial=True, thin=rng.uniform(0.0001, 0.0008))
                ang = a0 + (a1 - a0) * (j + 1 + rng.uniform(-0.25, 0.25)) / (count + 1)
                reach = rng.choice([rng.uniform(0.035, 0.09), rng.uniform(0.09, 0.19), rng.uniform(0.19, 0.34)], p=[0.45, 0.38, 0.17])
                self.grow(c, ix, iy, ang, reach, 2, 0.0, rng.uniform(0.0, 0.05), drift=0.16, curl=rng.uniform(-0.5, 0.5))
        self.cross(2, 0.016, 0.34, chance=0.9, fade=0.20)
        radials = [c for c in self.cracks if c.radial]
        for c in radials:
            n = len(c.x)
            late = [i for i in range(n) if c.t[i] >= 2.0]
            for _ in range(int(rng.integers(0, 3)) if len(late) > 40 else 0):
                i = late[int(len(late) * rng.uniform(0.15, 0.85))]
                self.fork(c, i, 2, rng.uniform(0.06, 0.22), c.s[i], c.t[i] - 2.0 - WEB_SPAN[2] * min(1.0, c.s[i] / WEB_REACH[2]) ** WEB_EASE[2])
        for _ in range(70):                                          # the crushed middle
            c = self.new(2)
            self.grow(c, ix, iy, rng.uniform(0.0, tau), rng.uniform(0.008, 0.05) * rng.uniform(0.4, 1.0), 2, 0.0, 0.0, kinks=0.0, drift=0.3)
        return self

    def segments(self):
        """(n, 8): x0, y0, x1, y1, t0, t1, thin0, thin1. A crack that ends in open glass thins to its tip."""
        out = []
        for c in self.cracks:
            n = len(c.x)
            taper = 0 if c.done else max(2, int(n * 0.3))
            thin = [c.thin + (WEB_TIP_THIN * ((i - (n - 1 - taper)) / taper) ** 2 if taper and i > n - 1 - taper else 0.0) for i in range(n)]
            for i in range(n - 1):
                out.append((c.x[i], c.y[i], c.x[i + 1], c.y[i + 1], c.t[i], c.t[i + 1], thin[i], thin[i + 1]))
        return np.asarray(out, dtype=np.float64)


def web_windows(seg, w, h, pad):
    """Per segment: the texel window it can reach, and the texel centres there in frame heights."""
    sx, sy = (WEB_X1 - WEB_X0) / w, (WEB_Y1 - WEB_Y0) / h
    for x0, y0, x1, y1, t0, t1, n0, n1 in seg:
        c0 = max(0, int((min(x0, x1) - pad - WEB_X0) / sx))
        c1 = min(w, int((max(x0, x1) + pad - WEB_X0) / sx) + 2)
        r0 = max(0, int((WEB_Y1 - max(y0, y1) - pad) / sy))
        r1 = min(h, int((WEB_Y1 - min(y0, y1) + pad) / sy) + 2)
        if c1 <= c0 or r1 <= r0:
            continue
        xs = WEB_X0 + (np.arange(c0, c1) + 0.5) * sx
        ys = WEB_Y1 - (np.arange(r0, r1) + 0.5) * sy
        vx, vy = x1 - x0, y1 - y0
        px, py = xs[None, :] - x0, ys[:, None] - y0
        u = np.clip((px * vx + py * vy) / max(vx * vx + vy * vy, 1e-18), 0.0, 1.0)
        d = np.hypot(px - vx * u, py - vy * u)
        yield (slice(r0, r1), slice(c0, c1)), d, t0 + (t1 - t0) * u, n0 + (n1 - n0) * u


def web_map(seg, w=WEB_W, h=WEB_H):
    """Distance (frame heights, capped at WEB_DMAX) and time (0..3) of the crack each texel belongs to."""
    dist = np.full((h, w), WEB_DMAX, dtype=np.float64)
    for sl, d, _, thin in web_windows(seg, w, h, WEB_DMAX):
        np.minimum(dist[sl], d + thin, out=dist[sl])
    sel = np.full((h, w), WEB_DMAX, dtype=np.float64)
    when = np.full((h, w), 3.0, dtype=np.float64)
    for sl, d, t, thin in web_windows(seg, w, h, WEB_DMAX):
        d = d + thin
        take = (d <= dist[sl] + WEB_EARLY) & (d < WEB_DMAX) & (t < when[sl])
        when[sl] = np.where(take, t, when[sl])
        sel[sl] = np.where(take, d, sel[sl])
    return sel, when


def plate_label(open_):
    """Connected patches of `open_` (4-neighbour): each texel gets the smallest flat index in its patch."""
    h, w = open_.shape
    big = h * w
    lab = np.where(open_, np.arange(big).reshape(h, w), big)
    while True:
        new = lab.copy()
        new[1:, :] = np.minimum(new[1:, :], lab[:-1, :])
        new[:-1, :] = np.minimum(new[:-1, :], lab[1:, :])
        new[:, 1:] = np.minimum(new[:, 1:], lab[:, :-1])
        new[:, :-1] = np.minimum(new[:, :-1], lab[:, 1:])
        new = np.where(open_, new, big)
        flat = np.append(new.ravel(), big)
        for _ in range(6):                      # pointer jumping: each value is the index of a texel of its patch
            flat = flat[flat]
        new = np.where(open_, flat[:-1].reshape(h, w), big)
        if np.array_equal(new, lab):
            return lab
        lab = new


PLATE_REACH = 0.44  # plates further than this from the impact are not tilted
PLATE_DISH, PLATE_DISH_FALL = 0.55, 0.16  # plates lean toward the impact (the glass is pushed in there)
PLATE_RANDOM, PLATE_AREA = 0.75, 0.0045  # each also leans its own way, small plates more


def plate_map(seg, when, seed=WEB_SEED + 1, w=PLATE_W, h=PLATE_H):
    """Tilt (x, y in -1..1) and release time (0..3) of the plate each texel belongs to."""
    rng = np.random.default_rng(seed)
    sx, sy = (WEB_X1 - WEB_X0) / w, (WEB_Y1 - WEB_Y0) / h
    wall = np.zeros((h, w), dtype=bool)
    thick = 0.80 * max(sx, sy)
    for sl, d, _, _ in web_windows(seg, w, h, thick):
        wall[sl] |= d <= thick
    xs = WEB_X0 + (np.arange(w) + 0.5) * sx
    ys = WEB_Y1 - (np.arange(h) + 0.5) * sy
    rx, ry = xs[None, :] - WEB_IMPACT[0], ys[:, None] - WEB_IMPACT[1]
    far = np.hypot(rx, ry) > PLATE_REACH
    lab = plate_label(~wall)
    big = h * w
    ids, inv, counts = np.unique(lab, return_inverse=True, return_counts=True)
    inv = inv.reshape(h, w)
    n = len(ids)
    open_plate = np.zeros(n, dtype=bool)
    open_plate[np.unique(inv[far])] = True                      # a plate that runs out of reach is not cut free
    open_plate[ids == big] = True
    area = counts * sx * sy
    # The plate's centre, for the lean toward the impact.
    cx = np.bincount(inv.ravel(), weights=np.broadcast_to(rx, (h, w)).ravel(), minlength=n) / counts
    cy = np.bincount(inv.ravel(), weights=np.broadcast_to(ry, (h, w)).ravel(), minlength=n) / counts
    cr = np.maximum(np.hypot(cx, cy), 1e-6)
    dish = PLATE_DISH * np.exp(-cr / PLATE_DISH_FALL)
    ang = rng.uniform(0.0, 2.0 * math.pi, n)
    mag = PLATE_RANDOM * rng.uniform(0.25, 1.0, n) * (0.35 + 0.65 * np.exp(-area / PLATE_AREA))
    tx = np.where(open_plate, 0.0, -cx / cr * dish + np.cos(ang) * mag)
    ty = np.where(open_plate, 0.0, -cy / cr * dish + np.sin(ang) * mag)
    # Released when the last crack of its outline has run: the latest time among its texels beside a crack.
    near = np.where(when < 3.0, when, -1.0)
    if near.shape != (h, w):
        near = near.reshape(h, near.shape[0] // h, w, near.shape[1] // w).max(axis=(1, 3))
    free = np.zeros(n)
    np.maximum.at(free, inv.ravel(), np.maximum(near, 0.0).ravel())
    free = np.where(open_plate, 3.0, free)
    tilt_x, tilt_y, release = tx[inv], ty[inv], free[inv]
    # A texel under a crack line belongs to no plate; the line hides the join, so it takes the mean of
    # the plates beside it.
    known = ~wall
    for _ in range(4):
        if known.all():
            break
        acc = [np.zeros((h, w)) for _ in range(4)]
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            ok = np.roll(known, (dy, dx), axis=(0, 1))
            for k, a in enumerate((tilt_x, tilt_y, release)):
                acc[k] += np.where(ok, np.roll(a, (dy, dx), axis=(0, 1)), 0.0)
            acc[3] += ok
        got = ~known & (acc[3] > 0)
        tilt_x = np.where(got, acc[0] / np.maximum(acc[3], 1), tilt_x)
        tilt_y = np.where(got, acc[1] / np.maximum(acc[3], 1), tilt_y)
        release = np.where(got, acc[2] / np.maximum(acc[3], 1), release)
        known = known | got
    return np.clip(tilt_x, -1.0, 1.0), np.clip(tilt_y, -1.0, 1.0), release, n - int(open_plate.sum())


def web_bytes(dist, when, tilt_x, tilt_y, release):
    """The 8-bit values the PNGs would hold (top row first). The outermost texels of both maps are blank
    (no crack, flat plate, never freed), so a clamped read outside the map finds clean glass."""
    web = np.stack([np.round(dist / WEB_DMAX * 255.0), np.round(when / 3.0 * 255.0)], axis=-1).astype(np.uint8)
    plates = np.stack([np.round((tilt_x * 0.5 + 0.5) * 255.0), np.round((tilt_y * 0.5 + 0.5) * 255.0),
                       np.round(release / 3.0 * 255.0)], axis=-1).astype(np.uint8)
    for a, blank in ((web, (255, 255)), (plates, (128, 128, 255))):
        a[0, :], a[-1, :], a[:, 0], a[:, -1] = blank, blank, blank, blank
    return web, plates


# Frost ------------------------------------------------------------------------------------------

FROST_DRAW_W, FROST_DRAW_H = 2048, 1024  # the size the ice is drawn at
FROST_W, FROST_H = 1024, 512  # the size of the map: each texel is the mean of 2 x 2 drawn ones
FROST_SEED = 18820502
FROST_STEP = 0.0030  # spine step
FROST_SPEED = 0.40  # frame heights a spine grows over the whole build (order 0..1)
FROST_BRANCH_SPEED = 0.90  # a side branch grows at this share of its spine's speed
FROST_REACH = (0.16, 0.30)  # how far from the rim crystals may reach: least and most along the rim
FROST_RIME_REACH = (0.030, 0.090)  # the fine rime band's depth along the rim
FROST_SEED_GAP = 0.016  # one crystal root per this much rim
FROST_FILM, FROST_FILM_WIDE = 0.30, 3.0  # the film beside a line: its thickness, and its reach in line widths
FROST_SHORTEST = 9  # a spine with fewer points than this is dropped
FROST_RIME_DONE = 0.70  # the rime band is complete at this share of the build; the crystals take all of it
FROST_CELL = 0.0045  # crystals do not grow through each other: occupancy cell


def frost_rim_distance(solid, q=4):
    """Distance (frame heights) from each texel to the helmet or the edge of the view, at 1/q size."""
    h, w = solid.shape[0] // q, solid.shape[1] // q
    small = solid.reshape(h, q, w, q).mean(axis=(1, 3)) >= 0.5
    ring = np.pad(small, 1, mode="constant", constant_values=True)      # the view's edge counts as rim
    inner = ring[1:-1, 1:-1]
    edge = ring & ~(np.roll(ring, 1, 0) & np.roll(ring, -1, 0) & np.roll(ring, 1, 1) & np.roll(ring, -1, 1))
    ey, ex = np.nonzero(edge)
    ey, ex = ey - 1, ex - 1
    oy, ox = np.nonzero(~inner)
    per = 1.0 / h
    dist = np.zeros((h, w))
    dist[oy, ox] = np.concatenate([
        np.sqrt(((oy[i:i + 1024, None] - ey) ** 2 + (ox[i:i + 1024, None] - ex) ** 2).min(axis=1)) * per
        for i in range(0, oy.size, 1024)])
    return dist


def frost_bilinear(a, x, y):
    """a at float texel coordinates (clamped)."""
    h, w = a.shape
    x, y = min(max(x, 0.0), w - 1.001), min(max(y, 0.0), h - 1.001)
    x0, y0 = int(x), int(y)
    fx, fy = x - x0, y - y0
    return (a[y0, x0] * (1 - fx) + a[y0, x0 + 1] * fx) * (1 - fy) + (a[y0 + 1, x0] * (1 - fx) + a[y0 + 1, x0 + 1] * fx) * fy


def frost_noise(rng, h, w, cells):
    """Value noise in 0..1, about `cells` cells down the map's height."""
    gh, gw = cells + 2, int(cells * w / h) + 2
    g = rng.random((gh, gw))
    y, x = np.linspace(0, gh - 1.001, h), np.linspace(0, gw - 1.001, w)
    y0, x0 = y.astype(int), x.astype(int)
    fy, fx = (y - y0)[:, None], (x - x0)[None, :]
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    a, b = g[y0][:, x0], g[y0][:, x0 + 1]
    c, d = g[y0 + 1][:, x0], g[y0 + 1][:, x0 + 1]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


class FrostNet:
    def __init__(self, solid, seed=FROST_SEED):
        self.rng = np.random.default_rng(seed)
        self.dist = frost_rim_distance(solid)                  # (h/4, w/4)
        self.dh, self.dw = self.dist.shape
        self.occ = -np.ones((int(1.0 / FROST_CELL) + 2, int(V2_ASPECT / FROST_CELL) + 2), dtype=np.int32)
        self.seg = []                                       # x0, y0, x1, y1, t0, t1, w0, w1
        self.crystals = 0

    def depth(self, x, y):
        """Distance to the rim at frame position (x right, y up)."""
        return frost_bilinear(self.dist, x / V2_ASPECT * self.dw - 0.5, (1.0 - y) * self.dh - 0.5)

    def inward(self, x, y):
        e = 0.006
        gx, gy = self.depth(x + e, y) - self.depth(x - e, y), self.depth(x, y + e) - self.depth(x, y - e)
        n = math.hypot(gx, gy)
        return (gx / n, gy / n) if n > 1e-9 else (0.0, 0.0)

    def cell(self, x, y):
        return int(y / FROST_CELL), int(x / FROST_CELL)

    def free(self, x, y, ident):
        if not (0.0 <= x < V2_ASPECT and 0.0 <= y < 1.0):
            return False
        r, c = self.cell(x, y)
        return self.occ[r, c] in (-1, ident)

    def line(self, ident, x, y, ang, length, t0, speed, w0, w1, curl, limit=None, wander=0.0):
        """Grow one line of a crystal; returns its points (x, y, t, ang). It stops at another crystal,
        at the helmet, or past `limit` from the rim."""
        rng = self.rng
        pts = [(x, y, t0, ang)]
        run = 0.0
        while run < length:
            ds = min(FROST_STEP, length - run)
            ang += curl * ds + (rng.normal(0.0, wander) * math.sqrt(ds) if wander else 0.0)
            nx, ny = x + math.cos(ang) * ds, y + math.sin(ang) * ds
            deep = self.depth(nx, ny)
            if not self.free(nx, ny, ident) or deep <= 0.0015 and run > 0.01 or (limit is not None and deep > limit):
                break
            f0, f1 = run / length, (run + ds) / length
            self.seg.append((x, y, nx, ny, t0 + run / speed, t0 + (run + ds) / speed,
                             w0 + (w1 - w0) * f0, w0 + (w1 - w0) * f1))
            x, y, run = nx, ny, run + ds
            pts.append((x, y, t0 + run / speed, ang))
        return pts

    def mark(self, ident, pts):
        for x, y, _, _ in pts:
            if 0.0 <= x < V2_ASPECT and 0.0 <= y < 1.0:
                r, c = self.cell(x, y)
                if self.occ[r, c] < 0:
                    self.occ[r, c] = ident

    def crystal(self, x, y, t0, reach):
        """A feather: a spine leaning into the glass, side branches at 60 degrees, shorter toward the tip."""
        rng = self.rng
        ident = self.crystals
        self.crystals += 1
        ix, iy = self.inward(x, y)
        if ix == 0.0 and iy == 0.0:
            return
        ang = math.atan2(iy, ix) + rng.normal(0.0, 0.45)
        length = min(reach * rng.uniform(0.6, 1.25), FROST_SPEED * (0.98 - t0))
        if length < 0.02:
            return
        curl = rng.normal(0.0, 2.2)
        first = len(self.seg)
        spine = self.line(ident, x, y, ang, length, t0, FROST_SPEED, rng.uniform(0.0026, 0.0034), 0.0010, curl, limit=reach, wander=0.5)
        if len(spine) < FROST_SHORTEST:
            del self.seg[first:]                            # blocked at once: a stub reads as a scratch, not as ice
            return
        self.mark(ident, spine)
        grown = (len(spine) - 1) * FROST_STEP
        gap = rng.uniform(0.0058, 0.0082)
        fan = math.radians(rng.uniform(52.0, 64.0))
        widest = grown * rng.uniform(0.34, 0.5)
        side = 1.0
        k = max(2, int(0.012 / FROST_STEP))
        while k < len(spine) - 1:
            bx, by, bt, bang = spine[k]
            f = k / (len(spine) - 1)
            # A fern: branches lengthen quickly from the root, then shorten to the tip.
            shape = min(1.0, f / 0.18) * (1.0 - f) ** 0.85
            blen = widest * shape * rng.uniform(0.75, 1.15)
            for s in ((side,) if rng.random() < 0.12 else (side, -side)):
                if blen > 0.006:
                    pts = self.line(ident, bx, by, bang + s * fan, blen, bt + 0.004, FROST_SPEED * FROST_BRANCH_SPEED,
                                    rng.uniform(0.0016, 0.0022), 0.0007, curl * 0.5 - s * 1.5)
                    self.mark(ident, pts)
                    # Its own short barbs, pointing forward.
                    if blen > 0.022:
                        j = 3
                        while j < len(pts) - 1:
                            qx, qy, qt, qang = pts[j]
                            g = j / (len(pts) - 1)
                            self.line(ident, qx, qy, qang - s * fan, blen * 0.32 * (1.0 - g), qt + 0.01, FROST_SPEED * FROST_BRANCH_SPEED * 0.8,
                                      0.0010, 0.0005, 0.0)
                            j += max(2, int(0.006 / FROST_STEP))
            side = -side
            k += max(1, int(round(gap * rng.uniform(0.8, 1.2) / FROST_STEP)))

    def build(self):
        rng = self.rng
        # Roots: along the rim (the helmet's edge and the edge of the view), earliest first.
        ys, xs = np.nonzero((self.dist > 0.004) & (self.dist < 0.012))
        order = rng.permutation(len(ys))
        taken = np.zeros((int(1.0 / FROST_SEED_GAP) + 2, int(V2_ASPECT / FROST_SEED_GAP) + 2), dtype=bool)
        roots = []
        vary = frost_noise(rng, 64, int(64 * V2_ASPECT), 5)
        for i in order:
            x, y = (xs[i] + 0.5) / self.dw * V2_ASPECT, 1.0 - (ys[i] + 0.5) / self.dh
            r, c = int(y / FROST_SEED_GAP), int(x / FROST_SEED_GAP)
            if taken[r, c]:
                continue
            taken[r, c] = True
            v = vary[min(63, int((1.0 - y) * 64)), min(vary.shape[1] - 1, int(x / V2_ASPECT * vary.shape[1]))]
            reach = FROST_REACH[0] + (FROST_REACH[1] - FROST_REACH[0]) * min(1.0, max(0.0, (v - 0.25) / 0.5))
            # Most start early; late ones fill the gaps the first left.
            roots.append((rng.random() ** 2.2 * 0.55, x, y, reach))
        roots.sort()
        for t0, x, y, reach in roots:
            self.crystal(x, y, t0, reach)
        self.vary = vary
        return self


def frost_even_pace(order, ice, done):
    """The order of the ice becomes its rank (0..done), so a front moving at constant speed covers the same
    amount of glass every second (the fog's order maps do the same). 1 where there is no ice."""
    ranked = np.sort(order[ice])
    return np.where(ice, done * np.searchsorted(ranked, order) / max(1, ranked.size), 1.0)


def frost_map(solid, seed=FROST_SEED, w=FROST_DRAW_W, h=FROST_DRAW_H):
    """(thickness 0..1, order 0..1, crystals, segments)."""
    f = FrostNet(solid, seed).build()
    seg = np.asarray(f.seg)
    thick, order = np.zeros((h, w)), np.ones((h, w))
    sx, sy = w / V2_ASPECT, float(h)
    for x0, y0, x1, y1, t0, t1, w0, w1 in seg:
        pad = max(w0, w1) * 5.5
        c0, c1 = max(0, int((min(x0, x1) - pad) * sx)), min(w, int((max(x0, x1) + pad) * sx) + 2)
        r0, r1 = max(0, int((1.0 - max(y0, y1) - pad) * sy)), min(h, int((1.0 - min(y0, y1) + pad) * sy) + 2)
        if c1 <= c0 or r1 <= r0:
            continue
        px = (np.arange(c0, c1) + 0.5) / sx
        py = 1.0 - (np.arange(r0, r1) + 0.5) / sy
        dx, dy = x1 - x0, y1 - y0
        ll = dx * dx + dy * dy
        u = np.clip(((px[None, :] - x0) * dx + (py[:, None] - y0) * dy) / max(ll, 1e-18), 0.0, 1.0)
        d = np.hypot(px[None, :] - (x0 + u * dx), py[:, None] - (y0 + u * dy))
        wide = w0 + (w1 - w0) * u
        # A ridge: full on the line, gone at about 2.4 widths; wider lines are thicker ice.
        # and a thin film of ice beside it, so a feather is a blade and not a comb.
        t = np.maximum(np.exp(-(d / wide) ** 2) * np.clip(wide / 0.0034, 0.4, 1.0), FROST_FILM * np.exp(-(d / (FROST_FILM_WIDE * wide)) ** 2))
        when = t0 + (t1 - t0) * u + d * 6.0                 # ice widens after its line has passed
        sl = (slice(r0, r1), slice(c0, c1))
        take = t > thick[sl]
        thick[sl] = np.where(take, t, thick[sl])
        order[sl] = np.where(take & (t > 0.02), np.minimum(when, 1.0), order[sl])

    order = frost_even_pace(order, thick > 0.02, 1.0)

    # Rime: fine grainy ice in a band along the rim, under and between the crystals.
    rng = np.random.default_rng(seed + 1)
    deep = np.kron(f.dist, np.ones((h // f.dh, w // f.dw)))
    k = np.array([1.0, 4.0, 6.0, 4.0, 1.0]) / 16.0
    for axis in (0, 1):                                      # smooth the 4 x 4 steps away
        for _ in range(2):
            p = np.pad(deep, [(2, 2) if a == axis else (0, 0) for a in (0, 1)], mode="edge")
            deep = sum(k[i] * (p[i:i + h] if axis == 0 else p[:, i:i + w]) for i in range(5))
    band = frost_noise(rng, h, w, 9)
    reach = FROST_RIME_REACH[0] + (FROST_RIME_REACH[1] - FROST_RIME_REACH[0]) * band
    grain = 0.55 * frost_noise(rng, h, w, 150) + 0.45 * frost_noise(rng, h, w, 420)
    rime = np.clip(1.0 - deep / reach, 0.0, 1.0) ** 0.8 * (0.42 + 0.5 * grain) * (deep > 0.0)
    rime_order = frost_even_pace(np.clip(deep / FROST_SPEED * 1.6 + 0.10 * grain, 0.0, 1.0), rime > 0.02, FROST_RIME_DONE)
    take = rime > thick
    order = np.where(take & (rime > 0.02), np.minimum(order, rime_order), order)
    thick = np.maximum(thick, rime)
    on_helmet = np.kron(f.dist <= 0.0, np.ones((h // f.dh, w // f.dw))) > 0.5
    return np.clip(thick, 0.0, 1.0), np.where(thick > 0.02, order, 1.0), f.crystals, len(seg), on_helmet


def frost_shrink(thick, order):
    """The drawn ice at the map's size: thickness is the mean; order is the mean over the texels that
    hold ice, weighted by their thickness (1 where none does)."""
    q = FROST_DRAW_H // FROST_H
    box = lambda a: a.reshape(FROST_H, q, FROST_W, q).sum(axis=(1, 3))
    weight = np.where(thick > 0.02, thick, 0.0)
    total = box(weight)
    return box(thick) / (q * q), np.where(total > 0.0, box(order * weight) / np.maximum(total, 1e-12), 1.0)


def frost_bytes(thick, order):
    return np.stack([np.round(thick * 255.0), np.round(order * 255.0)], axis=-1).astype(np.uint8)


def report5(name, text):
    print("VISOR_TEX5 %s %s" % (name, text))


def write_bytes(path, a):
    """8-bit RGB PNG from a top-row-first byte array of two or three channels (a missing blue is 0)."""
    if a.shape[2] == 2:
        a = np.concatenate([a, np.zeros_like(a[..., :1])], axis=-1)
    write_quantised(path, a[::-1] / 255.0, None)


def author_crack(out):
    net = WebNet().build()
    seg = net.segments()
    dist, when = web_map(seg)
    tilt_x, tilt_y, release, plates = plate_map(seg, when)
    web, plate = web_bytes(dist, when, tilt_x, tilt_y, release)
    write_bytes(os.path.join(out, "visor/crack/web.png"), web)
    write_bytes(os.path.join(out, "visor/crack/plates.png"), plate)
    report5("crack/web", "%dx%d cracks %d segments %d texels on a crack %.2f%% within reach of one %.1f%%" % (
        WEB_W, WEB_H, len(net.cracks), len(seg), 100.0 * (web[..., 0] == 0).mean(), 100.0 * (web[..., 0] < 255).mean()))
    report5("crack/plates", "%dx%d plates cut free %d texels on a tilted plate %.1f%%" % (
        PLATE_W, PLATE_H, plates, 100.0 * ((plate[..., 0] != 128) | (plate[..., 1] != 128)).mean()))
    print("VISOR_CRACK seed %d impact helmet uv %.4f %.4f map covers helmet uv %.2f..%.2f (map uv = (helmet uv - 0.5) / %.1f + 0.5)" % (
        WEB_SEED, WEB_IMPACT[0] / V2_ASPECT, WEB_IMPACT[1], 0.5 - 0.5 * WEB_MARGIN, 0.5 + 0.5 * WEB_MARGIN, WEB_MARGIN))
    print("VISOR_CRACK decode web: distance = R / 255 * %.3f frame heights; arrival = G / 255 * 3" % WEB_DMAX)
    print("VISOR_CRACK decode plates: tilt = (R, G) / 255 * 2 - 1 (128 = flat); release = B / 255 * 3 (255 = never)")
    print("VISOR_CRACK arrival = stage + min(%.2f, %.2f + delay + SPAN * min(1, s / REACH) ** EASE), s = path length run in the stage" % (
        WEB_CAP, WEB_START))
    length = np.hypot(seg[:, 2] - seg[:, 0], seg[:, 3] - seg[:, 1])
    stage_of = np.minimum(seg[:, 5].astype(int), 2)
    times = np.concatenate([seg[:, 4], seg[:, 5]])
    for stage in range(3):
        mine = stage_of == stage
        own = times[(times >= stage) & (times < stage + 1)]
        freed = np.unique(release[(release >= stage) & (release < stage + 1)])
        print("VISOR_CRACK stage %d (level %d): SPAN %.2f REACH %.2f EASE %.2f cracks begun %d length %.3f arrivals %.3f..%.3f last plate free %s" % (
            stage, stage + 1, WEB_SPAN[stage], WEB_REACH[stage], WEB_EASE[stage], sum(1 for c in net.cracks if c.stage == stage),
            length[mine].sum(), own.min(), own.max(), "%.3f" % freed.max() if freed.size else "none"))
    xs, ys = np.concatenate([seg[:, 0], seg[:, 2]]) / V2_ASPECT, np.concatenate([seg[:, 1], seg[:, 3]])
    print("VISOR_CRACK cracks reach helmet uv u %.3f..%.3f v %.3f..%.3f" % (xs.min(), xs.max(), ys.min(), ys.max()))
    return 2


def author_frost(out):
    solid = live_silhouette(FROST_DRAW_W, FROST_DRAW_H)[::-1] >= 0.5
    thick, order, crystals, lines, _ = frost_map(solid)
    frost = frost_bytes(*frost_shrink(thick, order))
    write_bytes(os.path.join(out, "visor/fog/frost-crystals.png"), frost)
    ice = frost[..., 0] > 5
    report5("fog/frost-crystals", "%dx%d (drawn at %dx%d) crystals %d lines %d under ice %.1f%% of the map, mean thickness there %.3f" % (
        FROST_W, FROST_H, FROST_DRAW_W, FROST_DRAW_H, crystals, lines, 100.0 * ice.mean(), frost[..., 0][ice].mean() / 255.0))
    print("VISOR_FROST seed %d decode: thickness = R / 255; order = G / 255 (0 first, 1 last or no ice); map uv = helmet uv, Mirror addressing outside 0..1" % FROST_SEED)
    print("VISOR_FROST spine speed %.2f branch share %.2f reach %.2f..%.2f rime %.3f..%.3f done at %.2f root gap %.3f film %.2f x %.1f shortest %d" % (
        FROST_SPEED, FROST_BRANCH_SPEED, FROST_REACH[0], FROST_REACH[1], FROST_RIME_REACH[0], FROST_RIME_REACH[1], FROST_RIME_DONE,
        FROST_SEED_GAP, FROST_FILM, FROST_FILM_WIDE, FROST_SHORTEST))
    print("VISOR_FROST shrink %dx: thickness = mean; order = mean weighted by thickness over texels above 0.02 (1 where none); "
          "ice beside a line is later by 6 x its distance; order is then its rank (crystals 0..1, rime 0..%.2f)" % (
              FROST_DRAW_H // FROST_H, FROST_RIME_DONE))
    grown = [100.0 * (ice & (frost[..., 1] <= 255.0 * f)).mean() for f in (0.25, 0.5, 0.75, 1.0)]
    print("VISOR_FROST under ice at order 0.25 0.50 0.75 1.00: " + " ".join("%.1f%%" % g for g in grown))
    return 1


def author_v5(out, only):
    written = 0
    if "crack" in only:
        written += author_crack(out)
    if "frost" in only:
        written += author_frost(out)
    return written


def main():
    args = parse_args()
    out = args["out"]
    reset_scene()
    t0 = time.time()
    written = 0
    if "v1" in args["sets"]:
        author_rim(out)
        written += 1
    if "v2" in args["sets"]:
        written += author_v2(out, args["only"])
    if "v3" in args["sets"]:
        written += author_v3(out, args["only"])
    if "v4" in args["sets"]:
        written += author_v4(out, args["only"])
    if "v5" in args["sets"]:
        written += author_v5(out, args["only"])
    if args["sets"] == ALL_SETS and args["only"] == ALL_GROUPS:
        for lc in bpy.context.view_layer.layer_collection.children:
            lc.exclude = False
        text = bpy.data.texts.new("author-visor.py")
        with open(os.path.abspath(__file__), "r", encoding="utf-8") as f:
            text.from_string(f.read())
        bpy.ops.wm.save_as_mainfile(filepath=args["blend"], compress=True)
    print("VISOR_AUTHOR_PASS %d textures %.1fs -> %s" % (written, time.time() - t0, out))


if __name__ == "__main__":
    main()
