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

SKINS = {
    # key: (pieces file, name, {piece: (id, role, extra)}, drop, [extra parts])
    "dualsense": ("p5", "DualSense", {
        0: ("body", "outline"), 4: ("btn_select", "button"), 5: ("btn_start", "button"),
        6: ("dpad_up", "button"), 10: ("dpad_left", "button"), 11: ("dpad_right", "button"), 12: ("dpad_down", "button"),
        7: ("btn_north", "button"), 8: ("btn_west", "button"), 9: ("btn_east", "button"), 13: ("btn_south", "button"),
        18: ("stick_l", "stick"), 19: ("stick_l.x", "stick"), 20: ("stick_r", "stick"), 21: ("stick_r.x", "stick"),
        25: ("btn_mute", "button"),
    }, {22, 23, 24}, [
        {"id": "touchpad", "role": "button", "zone": 1, "d": "M512 78H1088L1060 330C1052 360 1030 372 1000 372H600C570 372 548 360 540 330Z"},
        {"id": "btn_home", "role": "button", "zone": 1, "d": rrect(800, 513, 132, 50, 25)},
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M236 100L240 78C300 55 380 45 425 50L430 75C360 80 290 90 236 100Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M236 100L240 78C300 55 380 45 425 50L430 75C360 80 290 90 236 100Z")},
        {"id": "mark", "role": "text", "text": "DXO", "x": 800, "y": 526, "size": 34, "weight": 500},
    ]),
    "ds4": ("p4", "DualShock 4", {
        0: ("body", "outline"), 1: ("btn_select", "button"), 2: ("btn_start", "button"),
        3: ("btn_north", "button"), 7: ("btn_west", "button"), 8: ("btn_east", "button"), 10: ("btn_south", "button"),
        4: ("dpad_up", "button"), 5: ("dpad_left", "button"), 6: ("dpad_right", "button"), 9: ("dpad_down", "button"),
        11: ("stick_l", "stick"), 13: ("stick_l.x", "stick"), 12: ("stick_r", "stick"), 14: ("stick_r.x", "stick"),
        15: ("btn_home", "button"),
    }, set(), [
        {"id": "touchpad", "role": "button", "zone": 1, "d": rrect(801, 262, 500, 292, 26)},
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M240 108V95C280 75 380 68 425 80V102C380 92 290 95 240 108Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M240 108V95C280 75 380 68 425 80V102C380 92 290 95 240 108Z")},
    ]),
    "ds3": ("p3", "DualShock 3", {
        0: ("body", "outline"), 5: ("dpad_up", "button"), 8: ("dpad_left", "button"), 9: ("dpad_right", "button"), 16: ("dpad_down", "button"),
        2: ("dpad_up.glyph", "glyph"), 12: ("dpad_left.glyph", "glyph"), 13: ("dpad_right.glyph", "glyph"), 23: ("dpad_down.glyph", "glyph"),
        4: ("btn_north", "button"), 10: ("btn_west", "button"), 11: ("btn_east", "button"), 20: ("btn_south", "button"),
        6: ("btn_home", "button"), 7: ("btn_home.glyph", "glyph"), 14: ("btn_select", "button"), 15: ("btn_start", "button"),
        24: ("stick_l", "stick"), 25: ("stick_l.x", "stick"), 26: ("stick_r", "stick"), 27: ("stick_r.x", "stick"),
    }, set(), [
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M265 108V95C300 80 400 78 435 92V108Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M265 108V95C300 80 400 78 435 92V108Z")},
    ]),
    "xbox-one": ("one", "Xbox One", {
        0: ("body", "outline"), 4: ("btn_north", "button"), 10: ("btn_west", "button"), 11: ("btn_east", "button"), 12: ("btn_south", "button"),
        8: ("btn_select", "button"), 9: ("btn_start", "button"),
        6: ("stick_l", "stick"), 7: ("stick_l.x", "stick"), 15: ("stick_r", "stick"), 16: ("stick_r.x", "stick"),
    }, set(), [
        {"id": "dpad_up", "role": "button", "zone": 1, "d": rect(568, 456, 634, 529)},
        {"id": "dpad_down", "role": "button", "zone": 1, "d": rect(568, 596, 634, 670)},
        {"id": "dpad_left", "role": "button", "zone": 1, "d": rect(495, 529, 568, 596)},
        {"id": "dpad_right", "role": "button", "zone": 1, "d": rect(634, 529, 707, 596)},
        {"id": "btn_home", "role": "button", "zone": 1, "d": rrect(800, 173, 170, 60, 30)},
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M290 155C300 120 360 80 440 60C500 45 560 55 598 75V102C540 95 420 105 330 135C305 145 295 152 290 155Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M290 155C300 120 360 80 440 60C500 45 560 55 598 75V102C540 95 420 105 330 135C305 145 295 152 290 155Z")},
    ]),
    "xbox-series": ("series", "Xbox Series X|S", {
        0: ("body", "outline"), 4: ("btn_north", "button"), 11: ("btn_west", "button"), 12: ("btn_east", "button"), 14: ("btn_south", "button"),
        9: ("btn_select", "button"), 10: ("btn_start", "button"),
        7: ("stick_l", "stick"), 8: ("stick_l.x", "stick"), 18: ("stick_r", "stick"), 19: ("stick_r.x", "stick"),
    }, set(), [
        {"id": "dpad_up", "role": "button", "zone": 1, "d": rect(568, 451, 645, 523)},
        {"id": "dpad_down", "role": "button", "zone": 1, "d": rect(568, 602, 645, 676)},
        {"id": "dpad_left", "role": "button", "zone": 1, "d": rect(494, 523, 568, 602)},
        {"id": "dpad_right", "role": "button", "zone": 1, "d": rect(645, 523, 719, 602)},
        {"id": "btn_home", "role": "button", "zone": 1, "d": rrect(800, 177, 170, 60, 30)},
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M296 150C306 116 366 78 446 58C506 44 564 54 600 76V102C540 98 420 108 336 136C312 144 300 150 296 150Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M296 150C306 116 366 78 446 58C506 44 564 54 600 76V102C540 98 420 108 336 136C312 144 300 150 296 150Z")},
    ]),
    "switch-pro": ("sw", "Switch Pro", {
        0: ("body", "outline"), 1: ("btn_north", "button"), 8: ("btn_north.glyph", "glyph"),
        13: ("btn_west", "button"), 17: ("btn_west.glyph", "glyph"), 14: ("btn_east", "button"), 18: ("btn_east.glyph", "glyph"),
        19: ("btn_south", "button"), 24: ("btn_south.glyph", "glyph"),
        4: ("btn_select", "button"), 5: ("btn_select.glyph", "glyph"), 6: ("btn_start", "button"), 7: ("btn_start.glyph", "glyph"),
        11: ("btn_home", "button"), 16: ("btn_home.glyph", "glyph"),
        26: ("dpad_up.glyph", "glyph"), 32: ("dpad_down.glyph", "glyph"), 30: ("dpad_left.glyph", "glyph"), 31: ("dpad_right.glyph", "glyph"),
        9: ("stick_l", "stick"), 10: ("stick_l.x", "stick"), 28: ("stick_r", "stick"), 29: ("stick_r.x", "stick"),
    }, set(), [
        {"id": "dpad_up", "role": "button", "zone": 1, "d": rect(538, 447, 612, 521)},
        {"id": "dpad_down", "role": "button", "zone": 1, "d": rect(538, 595, 612, 669)},
        {"id": "dpad_left", "role": "button", "zone": 1, "d": rect(463, 521, 538, 595)},
        {"id": "dpad_right", "role": "button", "zone": 1, "d": rect(612, 521, 687, 595)},
        {"id": "shoulder_l", "role": "button", "zone": 1, "d": "M212 196C236 150 290 98 372 66C420 50 470 44 500 46L556 70V80C470 84 330 112 212 196Z"},
        {"id": "shoulder_r", "role": "button", "zone": 1, "d": mirror_x("M212 196C236 150 290 98 372 66C420 50 470 44 500 46L556 70V80C470 84 330 112 212 196Z")},
    ]),
    # Generic: the Series shape with plain buttons and no share key.
    "generic": ("series", "Generic pad", {
        0: ("body", "outline"), 4: ("btn_north", "button"), 11: ("btn_west", "button"), 12: ("btn_east", "button"), 14: ("btn_south", "button"),
        9: ("btn_select", "button"), 10: ("btn_start", "button"),
        7: ("stick_l", "stick"), 8: ("stick_l.x", "stick"), 18: ("stick_r", "stick"), 19: ("stick_r.x", "stick"),
    }, {13}, [
        {"id": "dpad_up", "role": "button", "zone": 1, "d": rect(568, 451, 645, 523)},
        {"id": "dpad_down", "role": "button", "zone": 1, "d": rect(568, 602, 645, 676)},
        {"id": "dpad_left", "role": "button", "zone": 1, "d": rect(494, 523, 568, 602)},
        {"id": "dpad_right", "role": "button", "zone": 1, "d": rect(645, 523, 719, 602)},
        {"id": "btn_home", "role": "button", "zone": 1, "d": rrect(800, 177, 170, 60, 30)},
    ]),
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
        if role == "stick":
            p["travel"] = 28
        parts.append(p)
    doc = {"version": 2, "name": name, "source": "traced from DXO line art", "width": 1600, "height": 1100, "parts": parts}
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
        else:
            svg.append(f'<path d="{p["d"]}" stroke-width="{p["w"]}"/>')
    svg.append("</svg>")
    os.makedirs(os.path.join(HERE, "out"), exist_ok=True)
    open(os.path.join(HERE, "out", key + ".svg"), "w", encoding="utf-8").write("".join(svg))
    print(key, len(parts), "parts")
