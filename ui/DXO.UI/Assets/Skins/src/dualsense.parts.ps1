# DualSense, traced over a straight-down photo (DualSense_Controller_Chroma_Pearl.jpg, Wikimedia Commons).
$script:name = "DualSense"

# triggers and bumpers peek over the top edge
P "trigger_l" "trigger" "M262 74C276 40 340 22 412 24C448 26 470 36 478 54" 4.5
P "trigger_r" "trigger" "M1338 74C1324 40 1260 22 1188 24C1152 26 1130 36 1122 54" 4.5
P "shoulder_l" "button" "M256 78C300 62 380 50 470 50C484 50 492 52 496 56C420 52 330 60 262 86Z" 3.5
P "shoulder_r" "button" "M1344 78C1300 62 1220 50 1130 50C1116 50 1108 52 1104 56C1180 52 1270 60 1338 86Z" 3.5

# body
P "body" "outline" "M800 44L540 44C520 44 505 50 495 56C400 48 310 56 250 76C205 90 175 130 160 175C125 280 100 430 88 600C78 760 85 900 112 975C135 1030 175 1052 215 1048C250 1044 268 1020 285 990C320 920 350 830 385 760C415 700 450 668 500 656C540 648 580 646 620 646L980 646C1020 646 1060 648 1100 656C1150 668 1185 700 1215 760C1250 830 1280 920 1315 990C1332 1020 1350 1044 1385 1048C1425 1052 1465 1030 1488 975C1515 900 1522 760 1512 600C1500 430 1475 280 1440 175C1425 130 1395 90 1350 76C1290 56 1200 48 1105 56C1095 50 1080 44 1060 44Z" 6

# two-tone seam where the white shell meets the core
P "seam_l" "detail" "M548 316C470 360 400 440 345 540C290 640 250 790 225 905C214 955 205 990 200 1012" 2.5
P "seam_r" "detail" "M1052 316C1130 360 1200 440 1255 540C1310 640 1350 790 1375 905C1386 955 1395 990 1400 1012" 2.5

# touchpad and the light strip that wraps it
P "touchpad" "button" "M523 48H1077C1083 48 1087 53 1086 60L1066 236C1061 272 1036 298 1000 298H600C564 298 539 272 534 236L514 60C513 53 517 48 523 48Z" 4.5
P "lightbar" "detail" "M500 62L526 262C532 300 568 322 610 324H990C1032 322 1068 300 1074 262L1100 62" 2.5

# create / options
P "btn_select" "button" (RRect 465 100 36 74 18) 4 @{ rot = @(-8, 465, 100) }
P "btn_select.x" "detail" "M452 52l-6 -10M465 50v-12M478 52l6 -10" 2.5
P "btn_start" "button" (RRect 1135 100 36 74 18) 4 @{ rot = @(8, 1135, 100) }
P "btn_start.x" "detail" "M1124 38h22M1124 46h22M1124 54h22" 2.5

# d-pad: four separate arrow keys around (350,258)
$arm = "M315 140H385Q393 140 393 148V198L354 236Q350 240 346 236L307 198V148Q307 140 315 140Z"
$tri = "M350 164L340 180H360Z"
P "dpad_up" "button" $arm 4.5
P "dpad_up.glyph" "glyph" $tri 2.5
P "dpad_right" "button" $arm 4.5 @{ rot = @(90, 350, 258) }
P "dpad_right.glyph" "glyph" $tri 2.5 @{ rot = @(90, 350, 258) }
P "dpad_down" "button" $arm 4.5 @{ rot = @(180, 350, 258) }
P "dpad_down.glyph" "glyph" $tri 2.5 @{ rot = @(180, 350, 258) }
P "dpad_left" "button" $arm 4.5 @{ rot = @(270, 350, 258) }
P "dpad_left.glyph" "glyph" $tri 2.5 @{ rot = @(270, 350, 258) }

# face buttons with their shapes
P "btn_north" "button" (Circ 1250 160 48) 4.5
P "btn_north.glyph" "glyph" "M1250 137L1273 177H1227Z" 3
P "btn_west" "button" (Circ 1148 258 49) 4.5
P "btn_west.glyph" "glyph" (RRect 1148 258 38 38 2) 3
P "btn_east" "button" (Circ 1354 258 48) 4.5
P "btn_east.glyph" "glyph" (Circ 1354 258 21) 3
P "btn_south" "button" (Circ 1252 358 49) 4.5
P "btn_south.glyph" "glyph" "M1234 340L1270 376M1270 340L1234 376" 3

# sticks: well, then the cap that moves
P "stick_l.well" "detail" (Circ 566 448 126) 2.5
P "stick_l.base" "detail" (Circ 566 448 104) 2.5
P "stick_l" "stick" (Circ 566 448 92) 4.5 @{ travel = 34 }
P "stick_l.x" "stick" (Circ 566 448 66) 2.5 @{ travel = 34 }
P "stick_r.well" "detail" (Circ 1034 448 126) 2.5
P "stick_r.base" "detail" (Circ 1034 448 104) 2.5
P "stick_r" "stick" (Circ 1034 448 92) 4.5 @{ travel = 34 }
P "stick_r.x" "stick" (Circ 1034 448 66) 2.5 @{ travel = 34 }

# speaker grille: 5 + 4 holes
foreach ($i in 0..4) { P "grille$i" "detail" (Circ (748 + $i * 26) 349 6.5) 1 @{ fill = 1 } }
foreach ($i in 0..3) { P "grille$($i+5)" "detail" (Circ (761 + $i * 26) 371 6.5) 1 @{ fill = 1 } }

# centre: DXO mark where the home button is, mute, mic light, USB port
P "btn_home" "button" (RRect 800 445 120 50 25) 4.5
T "btn_home.glyph" "DXO" 800 456 28
P "btn_mute" "button" (RRect 800 538 76 24 12) 4
P "mic" "detail" "M792 618h16" 3
P "port" "detail" (RRect 800 650 168 10 5) 2.5
