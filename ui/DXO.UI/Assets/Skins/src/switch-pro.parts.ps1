# Switch Pro Controller, traced over a top-down photo
# (Nintendo_Switch_Pro_Controller_Zelda.jpg, Wikimedia Commons).
$script:name = "Switch Pro"

P "trigger_l" "trigger" "M262 168C290 120 340 96 420 92" 4.5
P "trigger_r" "trigger" "M1338 168C1310 120 1260 96 1180 92" 4.5
P "shoulder_l" "button" "M246 214C262 172 300 136 342 122C370 113 410 110 450 110L452 126C400 126 360 132 330 146C296 162 270 190 258 222Z" 3.5
P "shoulder_r" "button" "M1354 214C1338 172 1300 136 1258 122C1230 113 1190 110 1150 110L1148 126C1200 126 1240 132 1270 146C1304 162 1330 190 1342 222Z" 3.5

P "body" "outline" "M800 110H448C405 110 365 112 340 122C295 140 262 180 246 215C232 262 220 322 210 400C196 500 172 600 160 700C150 800 150 900 168 965C188 1020 236 1042 276 1036C316 1030 343 1005 368 960C398 905 425 830 448 790C464 758 476 738 498 733C518 729 548 728 588 728H1012C1052 728 1082 729 1102 733C1124 738 1136 758 1152 790C1175 830 1202 905 1232 960C1257 1005 1284 1030 1324 1036C1364 1042 1412 1020 1432 965C1450 900 1450 800 1440 700C1428 600 1404 500 1390 400C1380 322 1368 262 1354 215C1338 180 1305 140 1260 122C1235 112 1195 110 1152 110Z" 6

# the grips are separate shells, joined on a diagonal
P "seam_l" "detail" "M413 690L200 410" 2.5
P "seam_r" "detail" "M1187 690L1400 410" 2.5
T "mark" "DXO" 800 196 22

# left stick
P "stick_l.well" "detail" (Circ 403 330 92) 2.5
P "stick_l" "stick" (Circ 403 330 64) 4.5 @{ travel = 26 }
P "stick_l.x" "stick" (Circ 403 330 44) 2.5 @{ travel = 26 }

# minus, plus, capture, home
P "btn_select" "button" (Circ 630 240 25) 4
P "btn_select.glyph" "glyph" "M618 240H642" 3.5
P "btn_start" "button" (Circ 963 240 25) 4
P "btn_start.glyph" "glyph" "M951 240H975M963 228V252" 3.5
P "btn_capture" "detail" (RRect 696 335 42 42 8) 4
P "btn_capture.x" "detail" (Circ 696 335 11) 2.5
P "btn_home" "button" (Circ 890 335 30) 4
P "btn_home.glyph" "glyph" "M878 340L890 328L902 340V348H878Z" 2.5

# d-pad: one cross with arrows
P "dpad_up" "button" "M588 518L551 481V411Q551 401 561 401H615Q625 401 625 411V481Z" 4.5
P "dpad_up.glyph" "glyph" "M588 424L580 438H596Z" 2.5
P "dpad_down" "button" "M588 518L551 555V625Q551 635 561 635H615Q625 635 625 625V555Z" 4.5
P "dpad_down.glyph" "glyph" "M588 612L580 598H596Z" 2.5
P "dpad_left" "button" "M588 518L551 481H481Q471 481 471 491V545Q471 555 481 555H551Z" 4.5
P "dpad_left.glyph" "glyph" "M494 518L508 510V526Z" 2.5
P "dpad_right" "button" "M588 518L625 481H695Q705 481 705 491V545Q705 555 695 555H625Z" 4.5
P "dpad_right.glyph" "glyph" "M682 518L668 510V526Z" 2.5

# right stick
P "stick_r.well" "detail" (Circ 988 522 92) 2.5
P "stick_r" "stick" (Circ 988 522 70) 4.5 @{ travel = 28 }
P "stick_r.x" "stick" (Circ 988 522 48) 2.5 @{ travel = 28 }

# X Y A B in Nintendo's positions
P "btn_north" "button" (Circ 1158 243 45) 4.5
T "btn_north.glyph" "X" 1158 258 38 600
P "btn_west" "button" (Circ 1056 333 45) 4.5
T "btn_west.glyph" "Y" 1056 348 38 600
P "btn_east" "button" (Circ 1263 335 45) 4.5
T "btn_east.glyph" "A" 1263 350 38 600
P "btn_south" "button" (Circ 1163 425 45) 4.5
T "btn_south.glyph" "B" 1163 440 38 600
