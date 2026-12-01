"""One-off: trace the v6 Hairline silhouette into a centre-line skeleton and a fill mask.

Usage: py -3.12 trace_silhouette.py <30_hairline_rest.webp> <31_hairline_events.webp> <out dir>
Writes silhouette-skeleton.png (1 = centre line) and silhouette-fill.png (1 = inside), both on a
grid 8x the v6 pixel grid, cropped to the figure plus a margin.
"""
import sys
import numpy as np
from PIL import Image
import scipy.ndimage as ndi

S = 8
BOX = (74, 74, 172, 200)  # v6 px; the figure spans x 80-165, y 80-193


def thin(img):
    """Zhang-Suen thinning, vectorised."""
    img = img.copy().astype(np.uint8)
    changed = True
    while changed:
        changed = False
        for step in (0, 1):
            p = np.pad(img, 1)
            P2 = p[:-2, 1:-1]; P3 = p[:-2, 2:]; P4 = p[1:-1, 2:]; P5 = p[2:, 2:]
            P6 = p[2:, 1:-1]; P7 = p[2:, :-2]; P8 = p[1:-1, :-2]; P9 = p[:-2, :-2]
            nb = [P2, P3, P4, P5, P6, P7, P8, P9]
            B = sum(n.astype(np.int32) for n in nb)
            seq = nb + [P2]
            A = sum(((seq[i] == 0) & (seq[i + 1] == 1)).astype(np.int32) for i in range(8))
            if step == 0:
                c = (P2 * P4 * P6 == 0) & (P4 * P6 * P8 == 0)
            else:
                c = (P2 * P4 * P8 == 0) & (P2 * P6 * P8 == 0)
            m = (img == 1) & (B >= 2) & (B <= 6) & (A == 1) & c
            if m.any():
                img[m] = 0
                changed = True
    return img


acc = None
for path in sys.argv[1:3]:
    a = np.asarray(Image.open(path).convert("L").crop(BOX)).astype(np.float32)
    acc = a if acc is None else acc + a
g = np.clip((acc / 2.0 - 20.0) / (235.0 - 20.0), 0, 1)
hi = Image.fromarray((g * 255).astype(np.uint8)).resize((g.shape[1] * S, g.shape[0] * S), Image.BICUBIC)
gh = ndi.gaussian_filter(np.asarray(hi).astype(np.float32) / 255.0, sigma=S * 0.3)
line = gh > 0.40
lab, n = ndi.label(line, structure=np.ones((3, 3)))
sizes = ndi.sum(line, lab, range(1, n + 1))
line = lab == (1 + int(np.argmax(sizes)))          # the figure only (drops ring arcs at the corners)
fill = ndi.binary_fill_holes(line)
skel = thin(line)
ys, xs = np.nonzero(fill)
m = 3 * S
y0, y1, x0, x1 = ys.min() - m, ys.max() + 1 + m, xs.min() - m, xs.max() + 1 + m
print("figure v6 px x", BOX[0] + xs.min() / S, BOX[0] + (xs.max() + 1) / S, "y", BOX[1] + ys.min() / S, BOX[1] + (ys.max() + 1) / S)
print("crop origin v6 px", BOX[0] + x0 / S, BOX[1] + y0 / S, "size hi px", x1 - x0, y1 - y0)
out = sys.argv[3]
Image.fromarray((skel[y0:y1, x0:x1] * 255).astype(np.uint8)).convert("1").save(out + "/silhouette-skeleton.png")
Image.fromarray((fill[y0:y1, x0:x1] * 255).astype(np.uint8)).convert("1").save(out + "/silhouette-fill.png")
