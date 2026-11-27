# DualShock 3, traced over a top-down photo (PS3_SIXAXIS.jpg, Wikimedia Commons).
$script:name = "DualShock 3"
function Ell($cx, $cy, $rx, $ry) { "M$(F($cx-$rx)) $(F $cy)A$(F $rx) $(F $ry) 0 1 0 $(F($cx+$rx)) $(F $cy)A$(F $rx) $(F $ry) 0 1 0 $(F($cx-$rx)) $(F $cy)Z" }

# L2 on top of the shoulder, L1 just below it
P "trigger_l" "trigger" "M304 122C330 112 478 112 492 126L494 150C460 140 330 140 300 150Z" 3.5
P "trigger_r" "trigger" "M1296 122C1270 112 1122 112 1108 126L1106 150C1140 140 1270 140 1300 150Z" 3.5
P "shoulder_l" "button" "M298 158C332 148 462 148 496 158L498 186C462 176 332 176 288 190Z" 3.5
P "shoulder_r" "button" "M1302 158C1268 148 1138 148 1104 158L1102 186C1138 176 1268 176 1312 190Z" 3.5

P "body" "outline" "M800 222H560C540 222 520 220 508 212C506 170 504 140 492 124C478 110 330 110 304 120C288 126 278 150 272 185C212 222 168 284 150 360C136 430 124 520 114 620C102 740 94 840 102 905C112 955 160 988 220 986C275 984 312 955 345 905C380 852 410 780 428 730C433 712 437 694 440 680A165 165 0 0 0 734 682H866A165 165 0 0 0 1160 680C1163 694 1167 712 1172 730C1190 780 1220 852 1255 905C1288 955 1325 984 1380 986C1440 988 1488 955 1498 905C1506 840 1498 740 1486 620C1476 520 1464 430 1450 360C1432 284 1388 222 1328 185C1322 150 1312 126 1296 120C1270 110 1122 110 1108 124C1096 140 1094 170 1092 212C1080 220 1060 222 1040 222Z" 6

# the two raised domes, the stick collars
P "dome_l" "detail" "M146 360A220 192 0 0 0 470 530" 2.5
P "dome_r" "detail" "M1454 360A220 192 0 0 1 1130 530" 2.5

# player lights along the front edge
P "leds" "detail" "M742 236H858" 4 @{ dash = "10 25" }

# d-pad: four arrow keys around (368,335)
$arm = "M341 237H395Q403 237 403 245V295L372 317Q368 320 364 317L333 295V245Q333 237 341 237Z"
P "dpad_up" "button" $arm 4.5 @{ rot = @(0, 368, 335) }
P "dpad_right" "button" $arm 4.5 @{ rot = @(90, 368, 335) }
P "dpad_down" "button" $arm 4.5 @{ rot = @(180, 368, 335) }
P "dpad_left" "button" $arm 4.5 @{ rot = @(270, 368, 335) }

# face buttons
P "btn_north" "button" (Circ 1232 235 46) 4.5
P "btn_north.glyph" "glyph" "M1232 209L1257 251H1207Z" 3.5
P "btn_west" "button" (Circ 1132 335 46) 4.5
P "btn_west.glyph" "glyph" (RRect 1132 335 44 44 2) 3.5
P "btn_east" "button" (Circ 1332 335 46) 4.5
P "btn_east.glyph" "glyph" (Circ 1332 335 24) 3.5
P "btn_south" "button" (Circ 1232 435 46) 4.5
P "btn_south.glyph" "glyph" "M1212 415L1252 455M1252 415L1212 455" 3.5

# select, start, centre button
T "label_select" "SELECT" 663 316 22 600
P "btn_select" "button" (RRect 663 348 70 34 6) 4
T "label_start" "START" 930 316 22 600
P "btn_start" "button" "M896 328L970 348L896 370Z" 4
P "btn_home" "button" (Circ 800 432 42) 4.5
T "btn_home.glyph" "DXO" 800 439 18

# sticks
P "stick_l.well" "detail" (Circ 588 590 114) 2.5
P "stick_l" "stick" (Circ 588 590 92) 4.5 @{ travel = 32 }
P "stick_l.x" "stick" (Circ 588 590 66) 2.5 @{ travel = 32 }
P "stick_r.well" "detail" (Circ 1012 590 114) 2.5
P "stick_r" "stick" (Circ 1012 590 92) 4.5 @{ travel = 32 }
P "stick_r.x" "stick" (Circ 1012 590 66) 2.5 @{ travel = 32 }
