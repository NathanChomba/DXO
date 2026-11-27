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

def frags(ids, stick):
    return {n: (f"{stick}.a{n}", "stick") for n in ids}

def zone(zid, d):
    return {"id": zid, "role": "button", "zone": 1, "d": d}

def text(tid, t, x, y, size, weight):
    return {"id": tid, "role": "text", "text": t, "x": x, "y": y, "size": size, "weight": weight}

def shoulders(d):
    return [zone("shoulder_l", d), zone("shoulder_r", mirror_x(d))]

XBOX_DPAD = [zone("dpad_up", rect(560, 467, 620, 535)), zone("dpad_down", rect(560, 595, 620, 660)),
             zone("dpad_left", rect(492, 535, 560, 595)), zone("dpad_right", rect(620, 535, 686, 595))]
XBOX_MAP = {
    0: ("body", "outline"),
    1: ("btn_home.g1", "glyph"), 2: ("btn_home.g2", "glyph"), 3: ("btn_home.g3", "glyph"), 4: ("btn_home.g4", "glyph"),
    5: ("btn_north", "button"), 8: ("btn_north.glyph", "glyph"),
    10: ("btn_west", "button"), 14: ("btn_west.glyph", "glyph"),
    11: ("btn_east", "button"), 15: ("btn_east.glyph", "glyph"),
    22: ("btn_south", "button"), 25: ("btn_south.glyph", "glyph"),
    12: ("btn_select", "button"), 16: ("btn_select.g1", "glyph"), 17: ("btn_select.g2", "glyph"),
    13: ("btn_start", "button"), 18: ("btn_start.g1", "glyph"), 19: ("btn_start.g2", "glyph"), 20: ("btn_start.g3", "glyph"),
    7: ("stick_l", "stick"), 9: ("stick_l.x", "stick"), 29: ("stick_r", "stick"), 30: ("stick_r.x", "stick"),
}
XBOX_EXTRA = XBOX_DPAD + [zone("btn_home", circ(800, 195, 62))] + shoulders(
    "M268 160C280 120 340 85 430 70C470 64 500 66 520 82L530 108C450 105 340 125 268 160Z")

SKINS = {
    "ds4": ("n4", "DualShock 4", {
        0: ("body", "outline"), 2: ("btn_select", "button"), 3: ("btn_start", "button"),
        5: ("dpad_up", "button"), 8: ("dpad_left", "button"), 9: ("dpad_right", "button"), 14: ("dpad_down", "button"),
        6: ("btn_north", "button"), 7: ("btn_north.glyph", "glyph"), 10: ("btn_west", "button"), 12: ("btn_west.glyph", "glyph"),
        11: ("btn_east", "button"), 13: ("btn_east.glyph", "glyph"), 15: ("btn_south", "button"), 16: ("btn_south.glyph", "glyph"),
        17: ("stick_l", "stick"), 28: ("stick_l.x", "stick"), 27: ("stick_r", "stick"), 32: ("stick_r.x", "stick"),
        33: ("btn_home", "button"),
    }, set(), [zone("touchpad", rrect(801, 278, 462, 272, 24))] + shoulders(
        "M264 128V108C300 88 420 84 462 100V124C400 118 320 120 264 128Z")),

    "ds3": ("n3", "DualShock 3", {
        0: ("body", "outline"), 3: ("dpad_up", "button"), 7: ("dpad_left", "button"), 8: ("dpad_right", "button"), 28: ("dpad_down", "button"),
        4: ("btn_north", "button"), 5: ("btn_north.glyph", "glyph"), 22: ("btn_west", "button"), 27: ("btn_west.glyph", "glyph"),
        23: ("btn_east", "button"), 24: ("btn_east.glyph", "glyph"), 30: ("btn_south", "button"), 32: ("btn_south.glyph", "glyph"),
        10: ("btn_select", "button"), 17: ("btn_start", "button"),
        26: ("btn_home", "button"), 29: ("btn_home.g1", "glyph"), 31: ("btn_home.g2", "glyph"),
        33: ("stick_l", "stick"), 34: ("stick_l.x", "stick"), 35: ("stick_r", "stick"), 36: ("stick_r.x", "stick"),
    }, {1, 2, 9, 11, 12, 13, 14, 15, 16, 18, 19, 20, 21},  # traced lettering, set as real text below
       shoulders("M255 170V150C290 135 400 132 435 150V170C400 160 290 160 255 170Z") + [
        text("label_l", "L", 348, 221, 46, 700), text("label_r", "R", 1258, 221, 46, 700),
        text("label_select", "SELECT", 655, 384, 26, 600), text("label_start", "START", 946, 384, 26, 600)]),

    "dualsense": ("n5", "DualSense", {
        0: ("body", "outline"), 2: ("btn_select", "button"), 5: ("btn_start", "button"),
        8: ("dpad_up", "button"), 11: ("dpad_left", "button"), 12: ("dpad_right", "button"), 17: ("dpad_down", "button"),
        9: ("btn_north", "button"), 10: ("btn_north.glyph", "glyph"), 13: ("btn_west", "button"), 15: ("btn_west.glyph", "glyph"),
        14: ("btn_east", "button"), 16: ("btn_east.glyph", "glyph"), 18: ("btn_south", "button"), 19: ("btn_south.glyph", "glyph"),
        31: ("stick_l", "stick"), 33: ("stick_l.x", "stick"), **frags([32, 34, 35, 36, 47, 50], "stick_l"),
        40: ("stick_r", "stick"), 41: ("stick_r.x", "stick"), **frags([42, 43, 44, 45, 46, 49], "stick_r"),
        48: ("btn_home.glyph", "glyph"), 51: ("btn_mute", "button"),
    }, set(), [zone("touchpad", "M545 100H1055L1030 330C1025 355 1005 370 980 370H620C595 370 575 355 570 330Z"),
               zone("btn_home", rrect(800, 530, 110, 72, 20))] + shoulders(
        "M258 132V110C300 86 400 70 445 78L452 100C400 98 320 108 258 132Z")),

    "xbox-series": ("nx", "Xbox Series X|S", XBOX_MAP, set(), XBOX_EXTRA),
    "xbox-one": ("nx", "Xbox One", XBOX_MAP, {21, 23, 24}, XBOX_EXTRA),

    "switch-pro": ("nsw", "Switch Pro", {
        0: ("body", "outline"), 1: ("btn_north", "button"), 8: ("btn_north.glyph", "glyph"),
        13: ("btn_west", "button"), 17: ("btn_west.glyph", "glyph"), 14: ("btn_east", "button"), 18: ("btn_east.glyph", "glyph"),
        19: ("btn_south", "button"), 24: ("btn_south.glyph", "glyph"),
        4: ("btn_select", "button"), 5: ("btn_select.glyph", "glyph"), 6: ("btn_start", "button"), 7: ("btn_start.glyph", "glyph"),
        11: ("btn_home", "button"), 16: ("btn_home.glyph", "glyph"),
        26: ("dpad_up.glyph", "glyph"), 32: ("dpad_down.glyph", "glyph"), 30: ("dpad_left.glyph", "glyph"), 31: ("dpad_right.glyph", "glyph"),
        9: ("stick_l", "stick"), 10: ("stick_l.x", "stick"), 28: ("stick_r", "stick"), 29: ("stick_r.x", "stick"),
    }, set(), [zone("dpad_up", rect(538, 447, 612, 521)), zone("dpad_down", rect(538, 595, 612, 669)),
               zone("dpad_left", rect(463, 521, 538, 595)), zone("dpad_right", rect(612, 521, 687, 595))] + shoulders(
        "M212 196C236 150 290 98 372 66C420 50 470 44 500 46L556 70V80C470 84 330 112 212 196Z")),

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
        p = dict(e)
        if p.get("zone"):
            p.setdefault("w", 0)
        parts.append(p)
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
    doc = {"version": 2, "name": name, "source": "converted from DXO line art", "width": 1600, "height": 1100, "parts": parts}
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
