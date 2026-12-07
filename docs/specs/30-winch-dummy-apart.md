# 30 – The rope-end body kept apart, the rope's force capped (TestTrailer 0.0.27)

From the owner's run of 0.0.26 (`Latest (74).log`, 1 December 2026): the front point pulled well; on the rear point the
S trailer was thrown over 14 times in 24 s (from 52 N of pull) and each time put back 0.5–1 m aside; pulled by the front
while the car drove off, the game's pull reached 115 kN and the trailer got 23 kN (117 m in a minute).

## Why

- The game's rope-end body (`WinchDummyRigidbodyAnchor`, a kinematic body with a collider reaching about 1.8 m up) was
  moved by 0.0.26 to the trailer's point; the rear point is 0.1 m inside the body, so every frame it was pushed into the
  trailer's box and threw it. The put-back's free-place check then found it in the way.
- Past the winch's ceiling (`maxTension`, 32 kN) the game keeps the rope from stretching with more force; 0.0.25–0.0.26
  passed its share of that to the trailer.

## The change

- `TrailerHooks.KeepApart`: while a rope is on a point, `Physics.IgnoreCollision` between the rope-end body's colliders
  and the trailer's box; undone when the rope is off or the trailer goes (`Together`).
- `TrailerHooks.IsRopeDummy`: that body is neither ground (`Rig.IsGround`) nor in the way (`Rig.Room`).
- `WinchHookLogic.Capped`: the force on the trailer at most `maxTension` × the share (6.4 kN for S behind a 2000 kg car);
  the per-second line says when it was capped.

Not played yet. To check: the rear point pulls without throwing the trailer; a car driving off with the rope on pulls the
trailer without jerks.
