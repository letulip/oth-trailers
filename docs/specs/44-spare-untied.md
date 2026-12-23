# 44 – The trailer's spare wheel untied from the pose of the car's (Overland Trailers 0.0.44)

The owner's screenshot of 9 December 2026: a friend laid the car's spare wheel in its bed with a mod that moves
cosmetics, and the spare on the trailer's back lay down too, half inside the wall.

The trailer's spare is a copy of the car's own rear spare (spec 20: it gets dirty as a spare), and `Rig.CopySpare` gave
the copy the turn the car's spare had relative to the car at that moment, and its scale there.

## What changes

The copy's turn and scale on the car are not read. In the game's files every car's rear spare (21 of 21;
`spare_wheel_rear` on 14, see spec 45 for the other 7) is made alike – its axle along its own x, its outer face to -x – so one turn (`Pure/SparePose.cs`) stands any of them upright with
the outer face to the back, and its size comes from its tyre's mesh alone. The Woodman's and the Trail Burner's spares,
which lean on their cars (15° and 9°), now stand straight on the trailer.

## Not changed

Which wheel it is (the car's own rear spare, else its left rear road wheel), its dirt and colours, followed every 2 s.
