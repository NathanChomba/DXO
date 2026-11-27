"""Add the controller's solid outline ("silhouette" part) to skins.

The 3D view extrudes this shape into the controller's body. It is the line
art's ink mask placed exactly as vectorize.py places it, with everything the
outside can't reach filled in, then traced with marching squares and
curve-fitted into one closed path.

usage: silhouette.py <skins folder>   (sources as listed in README.md)
"""
import json, os, sys
import numpy as np
from collections import defaultdict, deque
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..")
W, H, M = 1600, 1100, 40
SOURCES = {
    "ds4": ("ds4.png", None), "ds3": ("ds3.png", None), "dualsense": ("dualsense.png", None),
    "xbox-series": ("xbox.png", None), "xbox-one": ("xbox.png", None),
    "generic": ("ds3-pair.png", "887,0,1774,887"), "switch-pro": ("SW.jpg", None),
}

def mask_for(src, crop):
    im = Image.open(os.path.join(HERE, "lineart", src)).convert("L")
    if crop:
        im = im.crop(tuple(int(v) for v in crop.split(",")))
    g = np.asarray(im, dtype=np.float32)
    bg = np.median(g)
    ink = g > bg + 0.45 * (np.percentile(g, 99.7) - bg)
    ys, xs = np.nonzero(ink)
    x0, x1, y0, y1 = xs.min(), xs.max(), ys.min(), ys.max()
    scale = min((W - 2 * M) / (x1 - x0 + 1), (H - 2 * M) / (y1 - y0 + 1))
    ox = (W - (x1 - x0 + 1) * scale) / 2 - x0 * scale
    oy = (H - (y1 - y0 + 1) * scale) / 2 - y0 * scale
    big = Image.fromarray((ink * 255).astype(np.uint8)).transform(
        (W, H), Image.AFFINE, (1 / scale, 0, -ox / scale, 0, 1 / scale, -oy / scale), resample=Image.BILINEAR)
    return np.asarray(big) > 100

def solid(mask):
    """Everything the border can't reach without crossing ink."""
    out = np.zeros(mask.shape, bool)
    q = deque()
    for x in range(W):
        for y in (0, H - 1):
            if not mask[y, x] and not out[y, x]:
                out[y, x] = True; q.append((y, x))
    for y in range(H):
        for x in (0, W - 1):
            if not mask[y, x] and not out[y, x]:
                out[y, x] = True; q.append((y, x))
    while q:
        y, x = q.popleft()
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            ny, nx = y + dy, x + dx
            if 0 <= ny < H and 0 <= nx < W and not out[ny, nx] and not mask[ny, nx]:
                out[ny, nx] = True; q.append((ny, nx))
    return ~out

def trace(fill):
    """Marching squares on a softened copy -> the longest closed loop."""
    g = np.asarray(Image.fromarray((fill * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2.5)), np.float32)
    iso = 127.5
    segs = []
    on = g > iso
    tl, tr, br, bl = on[:-1, :-1], on[:-1, 1:], on[1:, 1:], on[1:, :-1]
    ys, xs = np.nonzero((tl != tr) | (tl != br) | (tl != bl))  # cells the edge passes through
    def lerp(p, q, a, b):
        t = (iso - a) / (b - a)
        return (p[0] + t * (q[0] - p[0]), p[1] + t * (q[1] - p[1]))
    for y, x in zip(ys, xs):
        a, b, c, d = g[y, x], g[y, x + 1], g[y + 1, x + 1], g[y + 1, x]
        idx = (a > iso) * 8 | (b > iso) * 4 | (c > iso) * 2 | (d > iso) * 1
        if idx in (0, 15):
            continue
        E = {}
        if (a > iso) != (b > iso): E["t"] = lerp((x, y), (x + 1, y), a, b)
        if (b > iso) != (c > iso): E["r"] = lerp((x + 1, y), (x + 1, y + 1), b, c)
        if (d > iso) != (c > iso): E["b"] = lerp((x, y + 1), (x + 1, y + 1), d, c)
        if (a > iso) != (d > iso): E["l"] = lerp((x, y), (x, y + 1), a, d)
        k = list(E.values())
        if len(k) == 2:
            segs.append((k[0], k[1]))
        elif len(k) == 4:
            segs.append((E["l"], E["t"])); segs.append((E["b"], E["r"]))
    key = lambda p: (round(p[0], 3), round(p[1], 3))
    adj = defaultdict(list)
    for i, (p, q) in enumerate(segs):
        adj[key(p)].append(i); adj[key(q)].append(i)
    used = [False] * len(segs)
    best = []
    for i in range(len(segs)):
        if used[i]:
            continue
        used[i] = True
        loop = [segs[i][0], segs[i][1]]
        while True:
            k2 = key(loop[-1]); nxt = next((j for j in adj[k2] if not used[j]), None)
            if nxt is None:
                break
            used[nxt] = True
            p, q = segs[nxt]
            loop.append(q if key(p) == k2 else p)
        if len(loop) > len(best):
            best = loop
    return best

def rdp(P, eps):
    if len(P) < 3: return P
    a, b = np.array(P[0]), np.array(P[-1]); ab = b - a; L = np.hypot(*ab); arr = np.array(P)
    d = np.hypot(*(arr - a).T) if L == 0 else np.abs(ab[0] * (arr[:, 1] - a[1]) - ab[1] * (arr[:, 0] - a[0])) / L
    i = int(np.argmax(d))
    return rdp(P[:i + 1], eps)[:-1] + rdp(P[i:], eps) if d[i] > eps else [P[0], P[-1]]

def path(loop):
    P = rdp([tuple(map(float, p)) for p in loop], 0.9)
    if P[0] != P[-1]: P.append(P[0])
    n = len(P); s = "M%.1f %.1f" % P[0]
    for i in range(n - 1):
        p0 = P[i - 1] if i > 0 else P[-2]; p1, p2 = P[i], P[i + 1]; p3 = P[i + 2] if i + 2 < n else P[1]
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        s += "C%.1f %.1f %.1f %.1f %.1f %.1f" % (c1 + c2 + p2)
    return s + "Z"

cache = {}
for key, (src, crop) in SOURCES.items():
    f = os.path.join(OUT, key + ".json")
    if not os.path.exists(f):
        continue
    if (src, crop) not in cache:
        cache[(src, crop)] = path(trace(solid(mask_for(src, crop))))
    doc = json.load(open(f, encoding="utf-8"))
    doc["parts"] = [p for p in doc["parts"] if p.get("role") != "silhouette"]
    doc["parts"].insert(0, {"id": "silhouette", "role": "silhouette", "d": cache[(src, crop)], "w": 0})
    with open(f, "w", encoding="utf-8") as fh:
        json.dump(doc, fh, separators=(",", ":")); fh.write("\n")
    print(key, len(cache[(src, crop)]), "chars")
