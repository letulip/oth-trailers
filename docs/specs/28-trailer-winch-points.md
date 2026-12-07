# 28 – The trailer's own winch points, as a wreck's (TestTrailer 0.0.25)

The owner (1 December 2026): a trailer left on a slope or above should be pulled by a winch, as the game's wreck is,
instead of hitched again where it stands; two points of its own – on the drawbar and at the middle of the frame's back;
the towing car's rear point may stay on its bumper.

## What the game does (its native code, build of 31 October 2026; the November update kept these methods)

- The wreck (`Broken_Car_Protector`) is a Fusion network object with a `NetworkRigidbody3D`; a winch hooks it as a movable
  object (`RPC_AttachToMovableObjectAnchorPoint`, the state's `WinchedMovableObjectRigidbody`). Our trailer is not a
  network object (the host simulates it, guests draw copies), and a new networked prefab is out of a mod's reach.
- `VehicleWinchSystem.UpdateOverlappedObjects`: `Physics.OverlapCapsuleNonAlloc` with layer mask 0x800 – layer 11,
  `AttachableObjects` – and the global trigger setting. `UpdatePotentialAnchorPoints` takes each anchor's position from
  its collider's parent. `AttachToAnchorPoint`: a collider with no rigid body is a static world point
  (`RPC_AttachWinchToStaticObject`); the networked `WinchAnchorPoint` holds it, and the game pulls the winching car toward
  it (`ApplyAlongRope` with no body B).

## The change

- `TrailerHooks`: two points on every trailer (the host's and a guest's drawn copies) – the drawbar 0.4 m behind the
  coupling and 0.1 m inside the body's back, both at the frame's line; each a parent object at the point with a 0.25 m
  sphere under it on layer 11, no body, a trigger when `Physics.queriesHitTriggers` is on (else solid, its collisions with
  the trailer ignored); outside the trailer's hierarchy, moved after it every frame. The trailer's own rays never take
  them for ground.
- `WinchPatch` (the host or solo): `ApplyAlongRope` with no body B and its end within 1 m of a host trailer's point – the
  trailer gets the opposite force at its point, scaled by its mass over the winching car's (at most 1; hitched, the
  trailer with its car), and the rope's anchor is moved to where the point is now; every frame the anchor follows the
  point while the rope is on it. The towing car's own rope on its own trailer: the full force back (they only pull on
  each other). The game's force on the winching car is left as it is: the car is pulled toward the trailer as well.
- A parked trailer pulled by a rope has its handbrake off for half a second after each pull; held still (kinematic) it is
  not pulled.
- The towing car's rear winch point stays on the car (0.0.21–0.0.24 moved it to the trailer's tail while hitched).
- The log: the points once a session, «'car''s rope on the trailer's front (drawbar) point», once a second the game's
  pull, the share and the force on the trailer, «the trailer pulled by a rope», «rope off the trailer's … point»; the
  winch probe's attach line names our point.

Not played yet. To check: W1–W5 of the test plan; and whether anything else of the game reacts to the points (the camera,
placing tools).
