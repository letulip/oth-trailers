# 35 – No more trailers thrown 5 km by a winch (TestTrailer 0.0.32)

From the owner's run of 0.0.31 (`Latest (82).log`, 3 December 2026): at 16:05:21.201 a winch hooked a parked S by its
drawbar; 55 ms later the trailer was 5183 m below where it had stood and was taken away («fell through the ground»). The
rope pulled 53 N: a physics fault, not the rope.

## Why (most likely)

The game puts the winch's rope-end body (`dummyRigidbodyAnchor`, a kinematic body with a collider about 1.8 m tall) at
the static point as it hooks it – inside the trailer's drawbar. 0.0.27 kept the two apart, but only once its quarter-second
scan found the rope; for the first physics steps they overlapped.

## The change

- `WinchPatch.Prepared`, a postfix on `VehicleWinchSystem.PrepareAttachToStaticAnchorPoint`: the moment the game puts the
  rope-end body at a static point, `TrailerHooks.KeepAllApart` stops it colliding with every trailer – before the first
  physics step. The scan and `KeepApart`/`Together` stay.
- `JumpGuard`: a parked trailer more than 50 m from where it was a frame ago is put back where it last stood settled, held
  until the ground answers (its jockey wheel's leg at its stance), and the log says from where to where, how fast and
  whether a rope was on it. It is never taken away for that; a real fall through the ground (2 m under where it last
  stood, slower) still is.

Not played yet. To check: hooking a winch to a parked trailer never throws it; if it ever jumps, the log's warning says so
and the trailer is back.
