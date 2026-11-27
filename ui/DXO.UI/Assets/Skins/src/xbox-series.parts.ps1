# Xbox Series X|S controller, traced over a top-down photo
# (Xbox_Wireless_Controller,_Model_1914_'Shock_Blue'.jpg, Wikimedia Commons). Shown as what games see.
$script:name = "Xbox Series X|S"

# textured triggers peeking over the bumpers
P "trigger_l" "trigger" "M424 92C474 66 544 56 604 58" 4.5
P "trigger_r" "trigger" "M1176 92C1126 66 1056 56 996 58" 4.5
P "trigger_l.x" "detail" "M450 84l10 -10M478 76l9 -10M506 70l8 -10M534 66l7 -9M562 63l6 -9" 2.5
P "trigger_r.x" "detail" "M1150 84l-10 -10M1122 76l-9 -10M1094 70l-8 -10M1066 66l-7 -9M1038 63l-6 -9" 2.5
P "shoulder_l" "button" "M362 132C400 92 470 72 560 66C590 64 605 70 610 80C520 86 440 104 362 132Z" 3.5
P "shoulder_r" "button" "M1238 132C1200 92 1130 72 1040 66C1010 64 995 70 990 80C1080 86 1160 104 1238 132Z" 3.5

P "body" "outline" "M800 78C650 78 470 100 370 128C310 150 265 220 235 300C200 400 160 540 140 660C122 770 118 880 130 945C145 1000 200 1030 255 1028C300 1025 330 995 360 955C400 905 440 855 480 818C510 794 545 782 590 780H1010C1055 782 1090 794 1120 818C1160 855 1200 905 1240 955C1270 995 1300 1025 1345 1028C1400 1030 1455 1000 1470 945C1482 880 1478 770 1460 660C1440 540 1400 400 1365 300C1335 220 1290 150 1230 128C1130 100 950 78 800 78Z" 6
P "grip_l" "detail" "M330 1020C370 960 420 890 470 845" 2.5
P "grip_r" "detail" "M1270 1020C1230 960 1180 890 1130 845" 2.5

# centre button (DXO mark), view, menu, share
P "btn_home" "button" (Circ 800 180 58) 4.5
T "btn_home.glyph" "DXO" 800 190 25
P "btn_select" "button" (Circ 688 320 35) 4
P "btn_select.glyph" "glyph" "M676 308h14v10h-14zM682 316h14v10h-14z" 2.5
P "btn_start" "button" (Circ 912 320 35) 4
P "btn_start.glyph" "glyph" "M900 311h24M900 320h24M900 329h24" 2.5
P "btn_share" "detail" (RRect 800 405 86 44 22) 4
P "btn_share.x" "detail" "M800 412V394M792 400L800 392L808 400M786 404V416H814V404" 2.5

# left stick
P "stick_l.well" "detail" (Circ 400 315 104) 2.5
P "stick_l" "stick" (Circ 400 315 88) 4.5 @{ travel = 28 }
P "stick_l.x" "stick" (Circ 400 315 60) 2.5 @{ travel = 28 }

# hybrid d-pad: a faceted dish with the cross on it
P "dpad.dish" "detail" (Circ 600 575 122) 3
P "dpad_up" "button" "M600 575L566 541V470A118 118 0 0 1 634 470V541Z" 4.5
P "dpad_down" "button" "M600 575L566 609V680A118 118 0 0 0 634 680V609Z" 4.5
P "dpad_left" "button" "M600 575L566 541H495A118 118 0 0 0 495 609H566Z" 4.5
P "dpad_right" "button" "M600 575L634 541H705A118 118 0 0 1 705 609H634Z" 4.5

# right stick
P "stick_r.well" "detail" (Circ 1000 555 104) 2.5
P "stick_r" "stick" (Circ 1000 555 88) 4.5 @{ travel = 28 }
P "stick_r.x" "stick" (Circ 1000 555 60) 2.5 @{ travel = 28 }

# A B X Y
P "btn_north" "button" (Circ 1182 232 48) 4.5
T "btn_north.glyph" "Y" 1182 248 44 600
P "btn_west" "button" (Circ 1086 328 48) 4.5
T "btn_west.glyph" "X" 1086 344 44 600
P "btn_east" "button" (Circ 1278 328 48) 4.5
T "btn_east.glyph" "B" 1278 344 44 600
P "btn_south" "button" (Circ 1182 424 48) 4.5
T "btn_south.glyph" "A" 1182 440 44 600
