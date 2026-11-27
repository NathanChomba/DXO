# DualShock 4, traced over Dualshock_4_Layout.svg and checked against
# Playstation_4_Controller.png (Wikimedia Commons).
$script:name = "DualShock 4"

P "trigger_l" "trigger" "M300 116C342 94 420 90 456 104" 4.5
P "trigger_r" "trigger" "M1300 116C1258 94 1180 90 1144 104" 4.5
P "shoulder_l" "button" "M290 142V128C330 110 420 104 462 118V134C420 124 340 128 290 142Z" 3.5
P "shoulder_r" "button" "M1310 142V128C1270 110 1180 104 1138 118V134C1180 124 1260 128 1310 142Z" 3.5

P "body" "outline" "M800 146H495C450 132 420 125 385 125C340 125 300 135 275 150C240 200 215 240 200 280C175 350 150 470 132 580C118 670 108 760 106 815C104 880 140 945 200 962C240 972 290 970 330 955C370 935 390 900 402 862L465 682C470 668 480 662 492 658A136 136 0 0 0 676 654H924A136 136 0 0 0 1108 658C1120 662 1130 668 1135 682L1198 862C1210 900 1230 935 1270 955C1310 970 1360 972 1400 962C1460 945 1496 880 1494 815C1492 760 1482 670 1468 580C1450 470 1425 350 1400 280C1385 240 1360 200 1325 150C1300 135 1260 125 1215 125C1180 125 1150 132 1105 146Z" 6
P "grip_l" "detail" "M112 758C134 822 222 862 320 878C358 882 388 872 402 862" 2.5
P "grip_r" "detail" "M1488 758C1466 822 1378 862 1280 878C1242 882 1212 872 1198 862" 2.5
P "stickbase_l" "detail" (Circ 579 548 127) 2.5
P "stickbase_r" "detail" (Circ 1021 548 127) 2.5

# light bar along the front edge, touchpad with its texture
P "lightbar" "detail" "M590 138H1010" 3
P "touchpad" "button" (RRect 800 271 458 250 24) 4.5
P "touchpad.x" "detail" (RRect 800 271 430 222 14) 2.5
foreach ($i in 0..9) { P "pad$i" "detail" "M598 $(184 + $i * 20)H1004" 4 @{ dash = "0 14" } }

P "btn_select" "button" (RRect 518 212 44 78 22) 4
T "label_share" "SHARE" 518 162 17 600
P "btn_start" "button" (RRect 1082 212 44 78 22) 4
T "label_options" "OPTIONS" 1090 162 17 600

# d-pad in its dish
P "dpad.dish" "detail" (Circ 368 348 162) 3
P "dpad.pivot" "detail" (Circ 366 346 50) 2.5
foreach ($a in 0, 90, 180, 270) {
  P "dpad.arrow$a" "detail" "M346 226L368 204L390 226Z" 3 @{ rot = @($a, 368, 348) }
}
$arm = "M337 235H395Q405 235 404 247L400 300L370 326Q366 329 362 326L332 300L328 247Q327 235 337 235Z"
P "dpad_up" "button" $arm 4.5 @{ rot = @(0, 366, 346) }
P "dpad_right" "button" $arm 4.5 @{ rot = @(90, 366, 346) }
P "dpad_down" "button" $arm 4.5 @{ rot = @(180, 366, 346) }
P "dpad_left" "button" $arm 4.5 @{ rot = @(270, 366, 346) }

# face buttons in their dish
P "face.dish" "detail" (Circ 1232 348 162) 3
P "btn_north" "button" (Circ 1232 246 43) 4.5
P "btn_north.glyph" "glyph" "M1232 218L1262 264H1202Z" 3.5
P "btn_west" "button" (Circ 1130 347 43) 4.5
P "btn_west.glyph" "glyph" (RRect 1130 347 46 46 2) 3.5
P "btn_east" "button" (Circ 1334 347 43) 4.5
P "btn_east.glyph" "glyph" (Circ 1334 347 27) 3.5
P "btn_south" "button" (Circ 1232 448 43) 4.5
P "btn_south.glyph" "glyph" "M1210 426L1254 470M1254 426L1210 470" 3.5

# sticks
P "stick_l.well" "detail" (Circ 578 540 92) 3
P "stick_l" "stick" (Circ 578 537 80) 4.5 @{ travel = 30 }
P "stick_l.x" "stick" (Circ 578 533 66) 2.5 @{ travel = 30 }
P "stick_l.y" "stick" (Circ 578 531 50) 2.5 @{ travel = 30 }
P "stick_r.well" "detail" (Circ 1022 540 92) 3
P "stick_r" "stick" (Circ 1022 537 80) 4.5 @{ travel = 30 }
P "stick_r.x" "stick" (Circ 1022 533 66) 2.5 @{ travel = 30 }
P "stick_r.y" "stick" (Circ 1022 531 50) 2.5 @{ travel = 30 }

# speaker 5-4-3, centre button
$n = 0
foreach ($row in @(@(446, 750, 5), @(464, 762, 4), @(482, 775, 3))) {
  foreach ($i in 0..($row[2] - 1)) { P "grille$n" "detail" (Circ ($row[1] + $i * 25) $row[0] 6) 2.5; $n++ }
}
P "btn_home" "button" (Circ 800 545 36) 4.5
T "btn_home.glyph" "DXO" 800 552 19
