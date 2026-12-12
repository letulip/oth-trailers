# 46 – M and L unfold, and every trailer has a kitchen (Overland Trailers 0.0.46)

The author made M and L unfold (`Trailer_Med_V1.blend`, `Trailer_Max_V1.blend`, 10 December 2026): the roof goes up on a
canvas, an awning comes out of the left wall on two legs, a drawer with a stove slides out under it. The owner: do it as
the S trailer's tent, on the same key; give S the drawer too; leave everything else as it was.

## What it does

- **The key is S's** (`[OverlandTrailerTent] Key`, «[»), with S's rules: near the trailer, standing, outdoors; by itself
  at a camp within 20 m; closed by itself when driven. What a player has open goes to the others as S's tent does
  (`roof=1`); a player on an older version sees M and L closed.
- **M and L**: the roof goes up (0.40 m on M, 0.35 m on L) with its canvas; the drawer slides out (0.9 m); the awning
  comes out; its legs go down to the ground, each as far as the ground under it. Three seconds, the same back.
- **S**: the front box on its right side, ahead of the wheel, slides out 0.55 m with the same kitchen behind it, with the
  tent. With no room beside it the tent opens alone.
- **M and L do not open** where the trailer leans over 30°, where a leg finds no ground 0.6 to 3.2 m under the awning, or
  where something stands in the way of the roof, the awning or the drawer; the game says which.

## How

- `tools/bake_fold.py` (Blender) takes out of the author's files only what unfolds and writes `Fold/<size>.bin` in the
  body's space. The bodies (`Models/*.bin`) are not touched: the author's newer bodies in those files are not taken.
- The lid and the drawer's hatch are the body's own triangles: while open they are left out of its mesh and drawn apart
  (`Camp/FoldOut.cs`), in the body's own materials, so a livery covers them. M's hatch is a frame on the wall: the wall's
  patch inside it is copied, painted as the wall there.
- `Pure/Fold.cs`: the reader, and `FoldPose`, where each part is at a time from 0 to 1. `Camp/PopTop` is M's and L's tent
  for `TrailerCamp`; S's `RoofTent` drives its drawer.
- No colliders: the raised roof, the awning and the drawer do not stop a car.

## Not taken

The author's awning bag on the wall: it would change the folded trailer. The awning comes straight out from under the
roof's edge.
