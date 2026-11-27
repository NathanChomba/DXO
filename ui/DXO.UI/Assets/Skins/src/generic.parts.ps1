# Generic pad: DXO's own neutral design for any controller DXO doesn't know by
# name. Common proportions (the same frame as the traced pads), no brand layout.
$script:name = "Generic pad"

P "trigger_l" "trigger" "M380 104C430 80 510 70 580 74" 4.5
P "trigger_r" "trigger" "M1220 104C1170 80 1090 70 1020 74" 4.5
P "shoulder_l" "button" "M352 144C392 108 460 92 548 88C578 87 598 92 606 102C520 106 440 122 362 152Z" 3.5
P "shoulder_r" "button" "M1248 144C1208 108 1140 92 1052 88C1022 87 1002 92 994 102C1080 106 1160 122 1238 152Z" 3.5

P "body" "outline" "M800 100C650 100 480 116 380 142C318 160 272 222 242 300C206 398 166 536 146 656C128 766 124 876 136 942C150 998 204 1028 258 1026C302 1023 332 994 362 954C402 904 442 854 482 818C512 794 548 782 594 780H1006C1052 782 1088 794 1118 818C1158 854 1198 904 1238 954C1268 994 1298 1023 1342 1026C1396 1028 1450 998 1464 942C1476 876 1472 766 1454 656C1434 536 1394 398 1358 300C1328 222 1282 160 1220 142C1120 116 950 100 800 100Z" 6
P "grip_l" "detail" "M336 1016C374 958 422 892 470 846" 2.5
P "grip_r" "detail" "M1264 1016C1226 958 1178 892 1130 846" 2.5

# d-pad
P "dpad.dish" "detail" (Circ 400 340 124) 3
P "dpad_up" "button" "M400 340L364 304V236Q364 226 374 226H426Q436 226 436 236V304Z" 4.5
P "dpad_down" "button" "M400 340L364 376V444Q364 454 374 454H426Q436 454 436 444V376Z" 4.5
P "dpad_left" "button" "M400 340L364 304H296Q286 304 286 314V366Q286 376 296 376H364Z" 4.5
P "dpad_right" "button" "M400 340L436 304H504Q514 304 514 314V366Q514 376 504 376H436Z" 4.5

# four face buttons, marked with dots for their position only
P "face.dish" "detail" (Circ 1200 340 150) 3
P "btn_north" "button" (Circ 1200 246 46) 4.5
P "btn_north.glyph" "glyph" (Circ 1200 246 7) 5
P "btn_west" "button" (Circ 1106 340 46) 4.5
P "btn_west.glyph" "glyph" (Circ 1106 340 7) 5
P "btn_east" "button" (Circ 1294 340 46) 4.5
P "btn_east.glyph" "glyph" (Circ 1294 340 7) 5
P "btn_south" "button" (Circ 1200 434 46) 4.5
P "btn_south.glyph" "glyph" (Circ 1200 434 7) 5

# back / start / centre button (DXO mark)
P "btn_select" "button" (RRect 690 300 74 28 14) 4
P "btn_start" "button" (RRect 910 300 74 28 14) 4
P "btn_home" "button" (Circ 800 420 48) 4.5
T "btn_home.glyph" "DXO" 800 429 22

# sticks, side by side below
P "stick_l.well" "detail" (Circ 590 590 108) 2.5
P "stick_l" "stick" (Circ 590 590 88) 4.5 @{ travel = 30 }
P "stick_l.x" "stick" (Circ 590 590 60) 2.5 @{ travel = 30 }
P "stick_r.well" "detail" (Circ 1010 590 108) 2.5
P "stick_r" "stick" (Circ 1010 590 88) 4.5 @{ travel = 30 }
P "stick_r.x" "stick" (Circ 1010 590 60) 2.5 @{ travel = 30 }
