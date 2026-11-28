"""Name the traced pieces and write the app skins.

Pieces come from vectorize.py (the person's line art, traced as-is). Each
piece is given a zone (a button the engine knows) or stays a detail line.
Where the art draws several buttons as one line (a plus-shaped d-pad, a
touchpad joined to the body), an invisible "zone" shape is added so that
part can still light up on its own.
"""
import json, sys, os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else HERE

def rect(x0, y0, x1, y1):
    return f"M{x0} {y0}H{x1}V{y1}H{x0}Z"

def rrect(cx, cy, w, h, r):
    x, y = cx - w / 2, cy - h / 2
    return (f"M{x+r} {y}H{x+w-r}A{r} {r} 0 0 1 {x+w} {y+r}V{y+h-r}A{r} {r} 0 0 1 {x+w-r} {y+h}"
            f"H{x+r}A{r} {r} 0 0 1 {x} {y+h-r}V{y+r}A{r} {r} 0 0 1 {x+r} {y}Z")

def mirror_x(d):
    """Mirror a path made of absolute M/L/H/V/C/Z commands about x = 800."""
    out, num, nums, cmd = [], "", [], ""
    toks = []
    i = 0
    import re
    for t in re.findall(r"[MLHVCZ]|-?\d+(?:\.\d+)?", d):
        toks.append(t)
    res = []
    c = None
    idx = 0
    for t in toks:
        if t.isalpha():
            c = t; idx = 0; res.append(t); continue
        v = float(t)
        if c == "H" or (c in "MLC" and idx % 2 == 0):
            v = 1600 - v
        res.append(f"{v:g}")
        idx += 1
    s = ""
    for t in res:
        s += t if t.isalpha() else (" " + t if s and not s[-1].isalpha() else t)
    return s

def circ(cx, cy, r):
    return f"M{cx-r} {cy}A{r} {r} 0 1 0 {cx+r} {cy}A{r} {r} 0 1 0 {cx-r} {cy}Z"

def zone(zid, d):
    return {"id": zid, "role": "button", "zone": 1, "d": d}

def text(tid, t, x, y, size, weight):
    return {"id": tid, "role": "text", "text": t, "x": x, "y": y, "size": size, "weight": weight}

def shoulders(d):
    return [zone("shoulder_l", d), zone("shoulder_r", mirror_x(d))]

def pieces_of(src):
    return {pc["n"]: pc for pc in json.load(open(os.path.join(HERE, src + ".comps.json")))}

def centre(src, n):
    b = pieces_of(src)[n]["bbox"]
    return (b[0] + b[2]) / 2, (b[1] + b[3]) / 2, (b[2] - b[0]) / 2

def ps_glyphs(src, north, east, south, west):
    """The new art leaves the face buttons blank: draw the PlayStation shapes in them."""
    out = []
    cx, cy, r = centre(src, north); k = r * 0.46
    out.append(glyph("btn_north.glyph", f"M{cx:.1f} {cy - k:.1f}L{cx + k * 0.95:.1f} {cy + k * 0.62:.1f}H{cx - k * 0.95:.1f}Z"))
    cx, cy, r = centre(src, east)
    out.append(glyph("btn_east.glyph", circ(round(cx, 1), round(cy, 1), round(r * 0.4, 1))))
    cx, cy, r = centre(src, south); k = r * 0.36
    out.append(glyph("btn_south.glyph", f"M{cx - k:.1f} {cy - k:.1f}L{cx + k:.1f} {cy + k:.1f}M{cx + k:.1f} {cy - k:.1f}L{cx - k:.1f} {cy + k:.1f}"))
    cx, cy, r = centre(src, west); k = r * 0.36
    out.append(glyph("btn_west.glyph", rect(round(cx - k, 1), round(cy - k, 1), round(cx + k, 1), round(cy + k, 1))))
    return out

def xbox_glyphs(src, north, east, south, west):
    """Face-button letters (the new art leaves them blank)."""
    out = []
    for zid, n, t in (("btn_north", north, "Y"), ("btn_east", east, "B"), ("btn_south", south, "A"), ("btn_west", west, "X")):
        cx, cy, r = centre(src, n)
        size = round(r * 0.78)
        out.append(text(zid + ".glyph", t, round(cx + size * 0.06, 1), round(cy + size * 0.36, 1), size, 600))
    return out

def glyph(gid, d):
    return {"id": gid, "role": "glyph", "d": d, "w": 3.4}

def moved(d, dx, dy):
    """Shift an absolute M/L/C/Z path."""
    import re
    vals = re.findall(r"[MLCZ]|-?\d+(?:\.\d+)?", d)
    out, i = "", 0
    for t in vals:
        if t.isalpha():
            out += t; i = 0; continue
        v = float(t) + (dx if i % 2 == 0 else dy)
        out += ("" if out[-1].isalpha() else " ") + f"{v:.1f}"
        i += 1
    return out

def brand(x0, y0, x1, y1):
    """The DXO wordmark, drawn with clean geometry inside the box the art prints it in
    (tracing letters this small leaves wobbly edges)."""
    h = y1 - y0
    sw = round(h * 0.18, 1)
    k = (x1 - x0) / (3.81 * h)                # stretch to the printed width
    wd, wx, wo, gap = 1.18 * h * k, 1.10 * h * k, 1.23 * h * k, 0.15 * h * k
    i = sw / 2                                 # strokes sit inside the box
    t, btm = y0 + i, y1 - i
    f = lambda v: f"{v:.1f}"
    # D: square-ish left, round right
    dx0, dx1 = x0 + i, x0 + wd - i
    r = (btm - t) * 0.42
    d = (f"M{f(dx0)} {f(t)}H{f(dx1 - r)}A{f(r)} {f(r)} 0 0 1 {f(dx1)} {f(t + r)}V{f(btm - r)}"
         f"A{f(r)} {f(r)} 0 0 1 {f(dx1 - r)} {f(btm)}H{f(dx0)}Z")
    # X
    xx0 = x0 + wd + gap + i; xx1 = xx0 + wx - 2 * i
    x = f"M{f(xx0)} {f(t)}L{f(xx1)} {f(btm)}M{f(xx1)} {f(t)}L{f(xx0)} {f(btm)}"
    # O: rounded rectangle
    ox0 = x0 + wd + gap + wx + gap + i; ox1 = x1 - i
    r = (btm - t) * 0.36
    o = (f"M{f(ox0 + r)} {f(t)}H{f(ox1 - r)}A{f(r)} {f(r)} 0 0 1 {f(ox1)} {f(t + r)}V{f(btm - r)}"
         f"A{f(r)} {f(r)} 0 0 1 {f(ox1 - r)} {f(btm)}H{f(ox0 + r)}A{f(r)} {f(r)} 0 0 1 {f(ox0)} {f(btm - r)}"
         f"V{f(t + r)}A{f(r)} {f(r)} 0 0 1 {f(ox0 + r)} {f(t)}Z")
    return [{"id": f"brand.{n}", "role": "detail", "d": p, "w": sw} for n, p in (("d", d), ("x", x), ("o", o))]

def wedge_dpad(cx, cy, r):
    """Four 90 degree wedges for a round (disc) d-pad."""
    k = r * 0.7071
    def w(a, b):
        return f"M{cx} {cy}L{cx + a[0] * k:.1f} {cy + a[1] * k:.1f}A{r} {r} 0 0 1 {cx + b[0] * k:.1f} {cy + b[1] * k:.1f}Z"
    return [zone("dpad_up", w((-1, -1), (1, -1))), zone("dpad_right", w((1, -1), (1, 1))),
            zone("dpad_down", w((1, 1), (-1, 1))), zone("dpad_left", w((-1, 1), (-1, -1)))]

def cross_dpad(x0, y0, x1, y1):
    """Four arm zones for a plus-shaped d-pad drawn as one line."""
    a, b = x0 + (x1 - x0) / 3, x0 + 2 * (x1 - x0) / 3
    c, d = y0 + (y1 - y0) / 3, y0 + 2 * (y1 - y0) / 3
    return [zone("dpad_up", rect(round(a), y0, round(b), round(c))), zone("dpad_down", rect(round(a), round(d), round(b), y1)),
            zone("dpad_left", rect(x0, round(c), round(a), round(d))), zone("dpad_right", rect(round(b), round(c), x1, round(d)))]

def face(north, east, south, west):
    return {north: ("btn_north", "button"), east: ("btn_east", "button"), south: ("btn_south", "button"), west: ("btn_west", "button")}

def dpad(up, right, down, left):
    return {up: ("dpad_up", "button"), right: ("dpad_right", "button"), down: ("dpad_down", "button"), left: ("dpad_left", "button")}

def stick(side, cap, *inner):
    """The cap (and the rings inside it) move with the stick; the base ring around it stays put."""
    m = {cap: (f"stick_{side}", "stick")}
    for i, n in enumerate(inner):
        m[n] = (f"stick_{side}.r{i}", "stick")
    return m

XBOX_HOME = zone("btn_home", rrect(800, 176, 196, 72, 22))
XBOX_SHOULDERS = "M252 196C290 140 380 92 498 58L590 92C500 100 400 120 320 155C295 166 272 180 252 196Z"

SKINS = {
    "dualsense": ("n5", "DualSense", {
        0: ("body", "outline"), 1: ("btn_select", "button"), 2: ("btn_start", "button"), 22: ("btn_mute", "button"),
        **face(4, 6, 10, 5), **dpad(3, 8, 9, 7), **stick("l", 12, 15, 16), **stick("r", 14, 17, 18),
    }, {19, 20, 21}, [zone("touchpad", "M512 82H1088L1060 328C1054 358 1032 374 1000 374H600C568 374 546 358 540 328Z"),
               zone("btn_home", rrect(800, 513, 128, 54, 16))] + shoulders(
        "M236 98C240 70 300 50 385 42L422 46L430 80C360 82 292 90 236 98Z") + ps_glyphs("n5", 4, 6, 10, 5) + brand(750, 500, 850, 526)),

    "ds4": ("n4", "DualShock 4", {
        0: ("body", "outline"), 1: ("btn_select", "button"), 2: ("btn_start", "button"), 15: ("btn_home", "button"),
        **face(3, 8, 10, 7), **dpad(4, 6, 9, 5), **stick("l", 11, 13), **stick("r", 12, 14),
    }, set(), [zone("touchpad", rrect(800, 222, 470, 228, 14))] + shoulders(
        "M240 112V92C280 72 380 64 422 72L428 102C360 100 290 104 240 112Z")
       + ps_glyphs("n4", 3, 8, 10, 7) + brand(752, 451, 847, 478)),

    "ds3": ("n3", "DualShock 3", {
        0: ("body", "outline"), 6: ("btn_home", "button"), 14: ("btn_select", "button"), 15: ("btn_start", "button"),
        **face(4, 11, 20, 10), **dpad(5, 9, 16, 8), **stick("l", 24, 25), **stick("r", 26, 27),
    }, {17, 18, 19}, shoulders("M266 112V82C300 68 400 66 436 74V106C390 100 310 102 266 112Z") + ps_glyphs("n3", 4, 11, 20, 10)
       + brand(748, 508, 851, 536)),

    "xbox-series": ("nx", "Xbox Series X|S", {
        0: ("body", "outline"), 9: ("btn_select", "button"), 10: ("btn_start", "button"),
        **face(4, 12, 14, 11), **stick("l", 6, 7, 8), **stick("r", 17, 18, 19),
    }, {1, 2, 3}, wedge_dpad(607, 563, 113) + [XBOX_HOME] + shoulders(XBOX_SHOULDERS) + xbox_glyphs("nx", 4, 12, 14, 11)
       + brand(725, 155, 875, 198)),

    "xbox-one": ("nxo", "Xbox One", {
        0: ("body", "outline"), 8: ("btn_select", "button"), 9: ("btn_start", "button"),
        **face(4, 11, 12, 10), **stick("l", 6, 7), **stick("r", 15, 16),
    }, {1, 2, 3}, cross_dpad(493, 454, 710, 673) + [XBOX_HOME] + shoulders(XBOX_SHOULDERS) + xbox_glyphs("nxo", 4, 11, 12, 10)
       + brand(725, 151, 875, 195)),

    "switch-pro": ("nsw", "Switch Pro", {
        0: ("body", "outline"), **face(1, 14, 19, 13),
        8: ("btn_north.glyph", "glyph"), 17: ("btn_west.glyph", "glyph"), 18: ("btn_east.glyph", "glyph"), 24: ("btn_south.glyph", "glyph"),
        4: ("btn_select", "button"), 5: ("btn_select.glyph", "glyph"), 6: ("btn_start", "button"), 7: ("btn_start.glyph", "glyph"),
        11: ("btn_home", "button"), 12: ("btn_home.ring", "glyph"), 16: ("btn_home.glyph", "glyph"),
        26: ("dpad_up.glyph", "glyph"), 32: ("dpad_down.glyph", "glyph"), 30: ("dpad_left.glyph", "glyph"), 31: ("dpad_right.glyph", "glyph"),
        **stick("l", 3, 9, 10), **stick("r", 27, 28, 29),
    }, {20, 21, 22}, cross_dpad(462, 446, 688, 670) + shoulders(
        "M206 210C258 124 378 62 500 42L560 62C450 72 318 112 206 210Z") + brand(746, 431, 853, 460)),

    # no new art for the generic pad yet: still the right half of lineart/ds3-pair.png
    "generic": ("ng", "Generic pad", {
        0: ("body", "outline"), 2: ("dpad_up", "button"), 4: ("dpad_left", "button"), 5: ("dpad_right", "button"), 12: ("dpad_down", "button"),
        1: ("btn_north", "button"), 3: ("btn_north.glyph", "glyph"), 6: ("btn_west", "button"), 10: ("btn_west.glyph", "glyph"),
        7: ("btn_east", "button"), 11: ("btn_east.glyph", "glyph"), 14: ("btn_south", "button"), 17: ("btn_south.glyph", "glyph"),
        8: ("btn_select", "button"), 9: ("btn_start", "button"), 13: ("btn_home", "button"),
        15: ("stick_l", "stick"), 18: ("stick_l.x", "stick"), 16: ("stick_r", "stick"), 19: ("stick_r.x", "stick"),
    }, set(), shoulders("M272 125V105C320 88 420 86 474 105V125C420 115 320 115 272 125Z")),
}

for key, (src, name, names, drop, extra) in SKINS.items():
    pieces = json.load(open(os.path.join(HERE, src + ".comps.json")))
    parts = []
    # zone shapes first, so the traced lines draw over them
    for e in extra:
        if e.get("zone"):
            parts.append({**e, "w": 0})
    for pc in pieces:
        n = pc["n"]
        if n in drop:
            continue
        pid, role = names.get(n, (f"line{n}", "detail"))
        w = pc["w"] * 1.8  # measured thickness runs low where lines meet
        w = min(max(w, 5.0), 7.0) if role == "outline" else max(2.4, min(w, 7.0))
        p = {"id": pid, "role": role, "d": pc["d"], "w": round(w, 1)}
        if pc.get("solid") and role in ("glyph", "detail"):
            # logos, letters and thick marks: the filled shape itself (even-odd keeps the holes)
            p.update(d=pc["solid"], w=1.2, fill=1)
        if role == "stick":
            p["travel"] = 28
        parts.append(p)
    parts += [dict(e) for e in extra if not e.get("zone")]  # printed glyphs and labels on top
    doc = {"version": 2, "name": name, "source": "converted from DXO line art (" + src + ")", "width": 1600, "height": 1100, "parts": parts}
    with open(os.path.join(OUT, key + ".json"), "w", encoding="utf-8") as f:
        json.dump(doc, f, separators=(",", ":"))
        f.write("\n")
    # preview svg
    svg = ['<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1600 1100" fill="none" stroke="#EEEEF2" stroke-linecap="round" stroke-linejoin="round">']
    for p in parts:
        if p["role"] == "text":
            svg.append(f'<text x="{p["x"]}" y="{p["y"]}" fill="#EEEEF2" stroke="none" font-family="Segoe UI" font-weight="{p["weight"]}" font-size="{p["size"]}" text-anchor="middle" letter-spacing="4">{p["text"]}</text>')
        elif p.get("zone"):
            svg.append(f'<path d="{p["d"]}" stroke="#FF3B3B" stroke-width="2" stroke-dasharray="6 6" class="zone"/>')
        elif p.get("fill"):
            svg.append(f'<path d="{p["d"]}" stroke-width="{p["w"]}" fill="#EEEEF2" fill-rule="evenodd"/>')
        else:
            svg.append(f'<path d="{p["d"]}" stroke-width="{p["w"]}"/>')
    svg.append("</svg>")
    os.makedirs(os.path.join(HERE, "out"), exist_ok=True)
    open(os.path.join(HERE, "out", key + ".svg"), "w", encoding="utf-8").write("".join(svg))
    print(key, len(parts), "parts")
