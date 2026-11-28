# Controller drawings sources

The skins one folder up are built from the line art in `lineart/`.

- `vectorize.py <image> <name> [x0,y0,x1,y1] [--solid=x0,y0,x1,y1]` traces one image into
  `<name>.comps.json` (one entry per connected piece, smoothed and curve-fitted) and
  `<name>.labels.png` (every piece numbered, for naming them). Transparent PNGs are laid on
  #080808 first. Solid shapes such as logos also get their filled outline; `--solid` forces
  that for the pieces inside a box (in the 1600 x 1100 output frame).
- `assemble.py <folder>` names the pieces (which button each one is), adds the invisible
  press zones, the face-button glyphs and the DXO wordmark, and writes the skin JSON files.

| Skin | Source |
|---|---|
| dualsense | `lineart/DualSense.png` → n5 |
| ds4 | `lineart/DualShock_4.png` → n4 |
| ds3 | `lineart/DualShock_3.png` → n3 |
| xbox-series | `lineart/Xbox_Series_XS.png` → nx |
| xbox-one | `lineart/Xbox_One.png` → nxo |
| switch-pro | `lineart/Switch_Pro.png` → nsw |
| generic | `lineart/ds3-pair.png`, right half (`887,0,1774,887`) → ng (no new art yet) |

Rebuild:

```
python vectorize.py lineart/DualSense.png n5 --solid=740,490,860,535
python vectorize.py lineart/DualShock_4.png n4
python vectorize.py lineart/DualShock_3.png n3 --solid=740,500,860,545
python vectorize.py lineart/Xbox_Series_XS.png nx --solid=715,145,885,205
python vectorize.py lineart/Xbox_One.png nxo --solid=715,145,885,205
python vectorize.py lineart/Switch_Pro.png nsw --solid=740,420,860,470
python assemble.py ..
```

The art's own DXO lettering is too small to trace cleanly, so assemble.py drops it and
draws the wordmark with clean geometry in the same box. The PlayStation and Xbox art
leaves the face buttons blank, so their glyphs (shapes and letters) are drawn too.
