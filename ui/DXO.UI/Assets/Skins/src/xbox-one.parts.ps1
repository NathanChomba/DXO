# Xbox One controller, traced over a top-down photo
# (Xbox_One_Controller,_Ocean_Shadow.jpg, Wikimedia Commons). Shown as what games see.
$script:name = "Xbox One"

P "trigger_l" "trigger" "M410 120C460 94 535 84 590 94" 4.5
P "trigger_r" "trigger" "M1190 120C1140 94 1065 84 1010 94" 4.5
P "shoulder_l" "button" "M352 154C384 118 444 98 524 95C562 94 590 102 606 120L598 130C560 116 470 116 404 146C384 156 368 164 352 154Z" 3.5
P "shoulder_r" "button" "M1248 154C1216 118 1156 98 1076 95C1038 94 1010 102 994 120L1002 130C1040 116 1130 116 1196 146C1216 156 1232 164 1248 154Z" 3.5

P "body" "outline" "M800 118H612C600 108 580 96 545 93C470 90 390 112 350 150C300 195 255 265 225 340C185 440 140 560 118 670C100 760 92 860 100 940C108 1010 160 1062 228 1072C270 1078 300 1060 325 1030C370 975 420 900 468 850C500 818 540 802 600 800H1000C1060 802 1100 818 1132 850C1180 900 1230 975 1275 1030C1300 1060 1330 1078 1372 1072C1440 1062 1492 1010 1500 940C1508 860 1500 760 1482 670C1460 560 1415 440 1375 340C1345 265 1300 195 1250 150C1210 112 1130 90 1055 93C1020 96 1000 108 988 118Z" 6

# glossy top plate around the centre button, the back shell showing inside each grip
P "plate" "detail" "M612 120C640 170 660 230 702 252C742 266 858 266 898 252C940 230 960 170 988 120" 2.5
P "grip_l" "detail" "M338 1046C378 982 424 912 476 862" 2.5
P "grip_r" "detail" "M1262 1046C1222 982 1176 912 1124 862" 2.5

# centre button (DXO mark), view, menu
P "btn_home" "button" (Circ 800 205 55) 4.5
T "btn_home.glyph" "DXO" 800 215 25
P "btn_select" "button" (Circ 692 345 32) 4
P "btn_select.glyph" "glyph" "M680 333h14v10h-14zM686 341h14v10h-14z" 2.5
P "btn_start" "button" (Circ 908 345 32) 4
P "btn_start.glyph" "glyph" "M896 336h24M896 345h24M896 354h24" 2.5

# left stick
P "stick_l.well" "detail" (Circ 420 330 112) 2.5
P "stick_l" "stick" (Circ 420 330 95) 4.5 @{ travel = 30 }
P "stick_l.x" "stick" (Circ 420 330 62) 2.5 @{ travel = 30 }

# d-pad: one plus-shaped key in a round recess
P "dpad.recess" "detail" (Circ 600 590 122) 3
$up    = "M563 478H637V545H600Z"
P "dpad_up" "button" "M600 590L563 553V486Q563 476 573 476H627Q637 476 637 486V553Z" 4.5
P "dpad_down" "button" "M600 590L563 627V694Q563 704 573 704H627Q637 704 637 694V627Z" 4.5
P "dpad_left" "button" "M600 590L563 553H496Q486 553 486 563V617Q486 627 496 627H563Z" 4.5
P "dpad_right" "button" "M600 590L637 553H704Q714 553 714 563V617Q714 627 704 627H637Z" 4.5

# right stick
P "stick_r.well" "detail" (Circ 1000 565 112) 2.5
P "stick_r" "stick" (Circ 1000 565 95) 4.5 @{ travel = 30 }
P "stick_r.x" "stick" (Circ 1000 565 62) 2.5 @{ travel = 30 }

# A B X Y
P "btn_north" "button" (Circ 1187 254 48) 4.5
T "btn_north.glyph" "Y" 1187 270 44 600
P "btn_west" "button" (Circ 1089 352 48) 4.5
T "btn_west.glyph" "X" 1089 368 44 600
P "btn_east" "button" (Circ 1285 352 48) 4.5
T "btn_east.glyph" "B" 1285 368 44 600
P "btn_south" "button" (Circ 1187 450 48) 4.5
T "btn_south.glyph" "A" 1187 466 44 600
