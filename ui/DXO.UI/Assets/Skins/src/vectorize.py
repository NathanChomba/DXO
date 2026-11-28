"""Turn a line-art controller image into vector parts.

Light lines on a dark background -> threshold -> thin to 1px centrelines ->
trace into polylines -> simplify -> one entry per connected piece, with the
average line thickness. Writes <out>.comps.json and <out>.labels.png (every
piece numbered) so the pieces can be named by hand.
"""
import json, sys, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont

# --solid=x0,y0,x1,y1 (output frame): pieces inside this box are lettering, keep their filled outline
SOLID = [tuple(int(v) for v in a.split("=", 1)[1].split(",")) for a in sys.argv[1:] if a.startswith("--solid=")]
sys.argv = [a for a in sys.argv if not a.startswith("--solid=")]
src, out = sys.argv[1], sys.argv[2]
W, H, M = 1600, 1100, 40

src_img = Image.open(src)
if src_img.mode in ("RGBA", "LA", "P"):  # transparent art: lay it on the DXO background first
    src_img = src_img.convert("RGBA")
    bgimg = Image.new("RGBA", src_img.size, (8, 8, 8, 255))
    src_img = Image.alpha_composite(bgimg, src_img)
src_img = src_img.convert("L")
if len(sys.argv) > 3:  # optional crop "x0,y0,x1,y1" in source pixels
    src_img = src_img.crop(tuple(int(v) for v in sys.argv[3].split(",")))
g = np.asarray(src_img, dtype=np.float32)
bg = np.median(g)
ink = g > bg + 0.45 * (np.percentile(g, 99.7) - bg)

ys, xs = np.nonzero(ink)
x0, x1, y0, y1 = xs.min(), xs.max(), ys.min(), ys.max()
scale = min((W - 2 * M) / (x1 - x0 + 1), (H - 2 * M) / (y1 - y0 + 1))
ox = (W - (x1 - x0 + 1) * scale) / 2 - x0 * scale
oy = (H - (y1 - y0 + 1) * scale) / 2 - y0 * scale

# resample the mask onto the 1600 x 1100 frame (keeps lines >= 2px)
img = Image.fromarray((ink * 255).astype(np.uint8))
big = img.transform((W, H), Image.AFFINE, (1 / scale, 0, -ox / scale, 0, 1 / scale, -oy / scale), resample=Image.BILINEAR)
mask = np.asarray(big) > 100

def thin(b):
    """Zhang-Suen thinning."""
    b = b.copy().astype(np.uint8)
    b[0, :] = b[-1, :] = b[:, 0] = b[:, -1] = 0
    while True:
        changed = False
        for step in (0, 1):
            P = np.pad(b, 1)
            p2, p3, p4 = P[:-2, 1:-1], P[:-2, 2:], P[1:-1, 2:]
            p5, p6, p7 = P[2:, 2:], P[2:, 1:-1], P[2:, :-2]
            p8, p9 = P[1:-1, :-2], P[:-2, :-2]
            nb = [p2, p3, p4, p5, p6, p7, p8, p9]
            B = sum(n.astype(np.int32) for n in nb)
            seq = nb + [p2]
            A = sum(((seq[i] == 0) & (seq[i + 1] == 1)).astype(np.int32) for i in range(8))
            if step == 0:
                c = (p2 * p4 * p6 == 0) & (p4 * p6 * p8 == 0)
            else:
                c = (p2 * p4 * p8 == 0) & (p2 * p6 * p8 == 0)
            rm = (b == 1) & (B >= 2) & (B <= 6) & (A == 1) & c
            if rm.any():
                b[rm] = 0
                changed = True
        if not changed:
            return b.astype(bool)

sk = thin(mask)

# connected pieces of the line mask (8-neighbour), to group the centrelines
lab = np.zeros(mask.shape, np.int32)
nlab = 0
for y, x in zip(*np.nonzero(mask)):
    if lab[y, x]:
        continue
    nlab += 1
    stack = [(y, x)]
    lab[y, x] = nlab
    while stack:
        cy, cx = stack.pop()
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                ny, nx = cy + dy, cx + dx
                if 0 <= ny < H and 0 <= nx < W and mask[ny, nx] and not lab[ny, nx]:
                    lab[ny, nx] = nlab
                    stack.append((ny, nx))

# trace skeleton into chains
pts = set(zip(*np.nonzero(sk)))
N8 = [(-1, -1), (-1, 0), (-1, 1), (0, -1), (0, 1), (1, -1), (1, 0), (1, 1)]
def nbrs(p):
    return [(p[0] + d[0], p[1] + d[1]) for d in N8 if (p[0] + d[0], p[1] + d[1]) in pts]
deg = {p: len(nbrs(p)) for p in pts}
nodes = {p for p, d in deg.items() if d != 2}
used = set()
def ekey(a, b): return (a, b) if a < b else (b, a)
chains = []
def walk(start, nxt):
    chain = [start, nxt]
    used.add(ekey(start, nxt))
    prev, cur = start, nxt
    while cur not in nodes:
        cand = [q for q in nbrs(cur) if q != prev and ekey(cur, q) not in used]
        if not cand:
            break
        q = cand[0]
        used.add(ekey(cur, q))
        chain.append(q)
        prev, cur = cur, q
        if cur == start:
            break
    return chain
for n in nodes:
    for q in nbrs(n):
        if ekey(n, q) not in used:
            chains.append(walk(n, q))
for p in pts:  # pure loops with no nodes
    for q in nbrs(p):
        if ekey(p, q) not in used:
            chains.append(walk(p, q))

def rdp(P, eps):
    if len(P) < 3:
        return P
    a, b = np.array(P[0], float), np.array(P[-1], float)
    ab = b - a
    L = np.hypot(*ab)
    arr = np.array(P, float)
    if L == 0:
        d = np.hypot(*(arr - a).T)
    else:
        d = np.abs(ab[0] * (arr[:, 1] - a[1]) - ab[1] * (arr[:, 0] - a[0])) / L
    i = int(np.argmax(d))
    if d[i] > eps:
        return rdp(P[: i + 1], eps)[:-1] + rdp(P[i:], eps)
    return [P[0], P[-1]]

def relax(xy, closed, k=6, passes=3):
    """Take the pixel staircase out of a centreline: average each point with
    its neighbours along the line (ends of open lines stay put, so lines
    still meet where they should)."""
    a = np.array(xy, float)
    n = len(a)
    if n < 5:
        return xy
    w = np.ones(2 * k + 1) / (2 * k + 1)
    for _ in range(passes):
        if closed:
            core = a[:-1] if np.allclose(a[0], a[-1]) else a
            pad = np.concatenate([core[-k:], core, core[:k]])
            sm = np.stack([np.convolve(pad[:, i], w, mode="valid") for i in (0, 1)], 1)
            a = np.concatenate([sm, sm[:1]]) if len(core) < n else sm
        else:
            pad = np.concatenate([np.repeat(a[:1], k, 0), a, np.repeat(a[-1:], k, 0)])
            sm = np.stack([np.convolve(pad[:, i], w, mode="valid") for i in (0, 1)], 1)
            sm[0], sm[-1] = a[0], a[-1]
            a = sm
    return [tuple(p) for p in a]

def smooth(poly, closed):
    """Catmull-Rom through the simplified points -> cubic Bezier path."""
    p = poly
    n = len(p)
    if n < 3:
        return "M%.1f %.1f" % p[0] + "".join("L%.1f %.1f" % q for q in p[1:])
    s = "M%.1f %.1f" % p[0]
    for i in range(n - 1):
        p0 = p[i - 1] if i > 0 else (p[-2] if closed else p[0])
        p1, p2 = p[i], p[i + 1]
        p3 = p[i + 2] if i + 2 < n else (p[1] if closed else p[-1])
        c1 = (p1[0] + (p2[0] - p0[0]) / 6, p1[1] + (p2[1] - p0[1]) / 6)
        c2 = (p2[0] - (p3[0] - p1[0]) / 6, p2[1] - (p3[1] - p1[1]) / 6)
        s += "C%.1f %.1f %.1f %.1f %.1f %.1f" % (c1 + c2 + p2)
    return s + ("Z" if closed else "")

comps = {}
for ch in chains:
    if len(ch) < 8 and (deg.get(ch[0], 0) == 1 or deg.get(ch[-1], 0) == 1):
        continue  # spurs from thinning; short links between junctions are kept
    xy = [(float(c[1]), float(c[0])) for c in ch]
    closed = ch[0] == ch[-1] or math.dist(xy[0], xy[-1]) < 3
    xy = relax(xy, closed)
    simp = rdp(xy, 1.4)
    cid = int(lab[ch[len(ch) // 2]])
    comps.setdefault(cid, {"d": [], "len": 0})
    comps[cid]["d"].append(smooth(simp, closed))
    comps[cid]["len"] += len(ch)

def outline_of(cid):
    """Solid shapes (logos): trace the edge of the filled area instead of its centre."""
    m = lab == cid
    er = m.copy()
    er[1:-1, 1:-1] = m[1:-1, 1:-1] & m[:-2, 1:-1] & m[2:, 1:-1] & m[1:-1, :-2] & m[1:-1, 2:]
    edge = m & ~er
    epts = set(zip(*np.nonzero(edge)))
    seen, loops = set(), []
    for p0 in sorted(epts):
        if p0 in seen:
            continue
        loop, cur, prev = [p0], p0, None
        seen.add(p0)
        while True:
            nxt = None
            for d in N8:
                q = (cur[0] + d[0], cur[1] + d[1])
                if q in epts and q not in seen:
                    nxt = q
                    break
            if nxt is None:
                break
            seen.add(nxt)
            loop.append(nxt)
            cur = nxt
        if len(loop) > 12:
            loops.append(loop)
    out = ""
    for lp in loops:
        xy = [(float(c[1]), float(c[0])) for c in lp] + [(float(lp[0][1]), float(lp[0][0]))]
        xy = relax(xy, True, k=2, passes=2)
        out += smooth(rdp(xy, 0.8), True)
    return out

result = []
for cid, c in comps.items():
    ys_, xs_ = np.nonzero(lab == cid)
    area = len(xs_)
    width = area / max(c["len"], 1)
    bw, bh = xs_.max() - xs_.min() + 1, ys_.max() - ys_.min() + 1
    in_solid = any(xs_.min() >= b[0] and ys_.min() >= b[1] and xs_.max() <= b[2] and ys_.max() <= b[3] for b in SOLID)
    if in_solid or (area / (bw * bh) > 0.3 and width > 5 and bw > 14 and bh > 14):
        c["solid"] = outline_of(cid)
    result.append({
        "n": len(result), "id": cid, "d": "".join(c["d"]), "w": round(max(1.6, min(width, 9)), 1),
        "bbox": [int(xs_.min()), int(ys_.min()), int(xs_.max()), int(ys_.max())],
        "cx": round(float(xs_.mean()), 1), "cy": round(float(ys_.mean()), 1), "len": c["len"],
        **({"solid": c["solid"]} if c.get("solid") else {}),
    })
result.sort(key=lambda r: (r["bbox"][1] // 40, r["bbox"][0]))
for i, r in enumerate(result):
    r["n"] = i
json.dump(result, open(out + ".comps.json", "w"), indent=1)

# labelled preview
im = Image.new("RGB", (W, H), (12, 12, 14))
dr = ImageDraw.Draw(im)
cols = [(255, 90, 90), (90, 200, 255), (120, 255, 120), (255, 200, 60), (220, 120, 255), (255, 255, 255)]
for r in result:
    col = cols[r["n"] % len(cols)]
    m = (lab == r["id"])
    arr = np.asarray(im).copy()
    arr[m] = col
    im = Image.fromarray(arr)
    dr = ImageDraw.Draw(im)
try:
    font = ImageFont.truetype("arialbd.ttf", 22)
except Exception:
    font = ImageFont.load_default()
for r in result:
    dr.text((r["bbox"][0], r["bbox"][1] - 22), str(r["n"]), fill=(255, 255, 255), font=font, stroke_width=3, stroke_fill=(0, 0, 0))
im.save(out + ".labels.png")
print(f"{len(result)} pieces, scale {scale:.3f}")
