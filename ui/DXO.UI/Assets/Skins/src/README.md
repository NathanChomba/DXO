# Controller skins

The drawings come from the line art in `lineart/` (supplied for DXO).

    python vectorize.py lineart/P5.jpg p5     # trace one image into numbered pieces (+ a labelled preview)
    python assemble.py ..                     # name the pieces and write ../<skin>.json

`assemble.py` says which piece is which button. Pieces the art draws as one line
(a plus-shaped d-pad, a touchpad joined to the body) get an invisible zone shape so
they still light up. Needs Python with numpy and Pillow; nothing in this folder ships.