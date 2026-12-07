# 29 – The drawn rope follows the trailer's point; no stands against a rope (TestTrailer 0.0.26)

From the owner's run of 0.0.25 (`26-11-30_19-59-21.log`, 30 November 2026): a rope on the M's drawbar point pulled it
(4–8.5 kN on the trailer for 77 s, every call on the point; hitched again after) but the drawn rope did not end at the
point, and the trailer moved in jerks – 1.2 m in a minute, its stands lowered again seven times.

## Why

- The game's static anchor: `PrepareAttachToStaticAnchorPoint` puts the winch's `dummyRigidbodyAnchor` (a body of the
  winch system) at the anchor once, and the Obi rope hangs on it. 0.0.25 moved the networked `WinchAnchorPoint` (the
  force's end) with the trailer, not that body: the force followed the point, the drawn rope stayed where it hooked.
- A parked trailer's stands go down once it is still a second and hold up to 3.9 kN each; the jockey wheel's stick
  point holds as well. Between pulls the trailer stopped, the stands went down, the next pull dragged it 5–6 cm off them.

## The change

- `TrailerHooks.Scan`, four times a second on every machine: a car's winch on a static anchor within 1 m of one of our
  points (a guest's drawn copies too) is followed. `Follow`, every frame: the host sets `WinchAnchorPoint` to the point;
  every machine moves the winch's `dummyRigidbodyAnchor` (its transform, and its position when kinematic) to the point.
  The log says once per rope «the drawn rope's end follows the trailer's … point».
- `Rig.OnRope`: a rope on one of its points, or pulled within the last half second. Then the handbrake is off, the stands
  stay up (`StandsFrame(false)`: «stands: up»), and the jockey wheel rolls (`Jockey.Rolling`: no stick point). The game's
  wreck lets go of its handbrake when a winch is attached in the same way; a slack rope on a slope lets the trailer roll
  until the rope holds it.

Not played yet. To check: the rope's end on the drawbar and the frame's back while the trailer moves, for the host and a
guest; a steady pull, no stands lowered while the rope is on («stands: up» once).
