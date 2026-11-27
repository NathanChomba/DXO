# Controller drawing sources

The skins one folder up are built from the line art in `lineart/`.

- `vectorize.py <image> <name> [x0,y0,x1,y1]` traces one image into `<name>.comps.json`
  (one entry per connected piece, smoothed and curve-fitted) and `<name>.labels.png`
  (every piece numbered, for naming them). Solid shapes such as logos and letters
  also get their filled outline.
- `assemble.py <folder>` names the pieces (which button each one is), adds the
  invisible press zones and printed labels, and writes the skin JSON files.

| Skin | Source |
|---|---|
| ds4 | `lineart/ds4.png` → n4 |
| ds3 | `lineart/ds3.png` → n3 |
| dualsense | `lineart/dualsense.png` → n5 |
| xbox-series, xbox-one | `lineart/xbox.png` → nx (Xbox One drops the share button) |
| generic | `lineart/ds3-pair.png`, right half (`887,0,1774,887`) → ng |
| switch-pro | `lineart/SW.jpg` → nsw |

- `silhouette.py <folder>` adds each skin's solid outline (role `silhouette`), which the
  3D controller on the Shortcuts page extrudes into the body. The flat drawing ignores it.

Rebuild: run the five `vectorize.py` lines, then `python assemble.py ..` and
`python silhouette.py ..` from this folder.
