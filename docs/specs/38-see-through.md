# 38 – Trees see-through over the trailer (TestTrailer 0.0.35)

Players asked for the game's see-through of trees (vegetation dithering away between the camera and the car) to hold the
trailer as well.

## What the game does

`GlobalCapsuleMask.Update` (its native code, build of 31 October 2026) sets three global shader values every frame for The
Visual Engine's vegetation: `TVE_CapsuleAPos` (its `cameraPos`), `TVE_CapsuleBPos` (its `playerPos`, the player's car) and
`TVE_CapsuleRadius` (its `capsuleRadius`) – one capsule; vegetation inside it dithers away. A trailer off the line from the
camera to the car (the camera beside, a turn) stays behind the leaves.

## The change

- `SeeThroughPatch`: a postfix on `GlobalCapsuleMask.Update`; while it is active and the player's own trailer is hitched
  (the host's, or a guest's drawn copy behind its car), `SeeThroughLogic.Cover` moves the far end to whichever of the car
  and the trailer body's two ends is farthest from the camera, and widens the radius just enough to hold the car as the
  game did and the body's ends with its half width and 0.3 m – at most 8 m, never under the game's. With no trailer the
  game's capsule is left as it is.
- The log says once «the trees' capsule now covers the hitched …» with the game's radius and the new one.

Not played yet. To check: drive through a wood with the camera beside the trailer – the trees in front of it fade as for
the car.

## 0.0.36: the December 2026 beta

The beta's `GlobalCapsuleMask` has no `playerPos` or `capsuleRadius`: it takes the car's root and body bounds (`SetCar`,
`carRoot`, `bodyCenter`, `carSize`, clear and dithered ring scales). 0.0.35 compiled against the current game would have
thrown a MissingMethodException out of the game's Update every frame there – a log line and an exception each frame,
the frame rate down in any mode. `SeeThroughPatch.Apply` now patches only when both members exist, and the work sits in
its own method (`Cover`), so a member the game lacks fails once inside the postfix's try. `tools/check.py` checks against
`ref/Il2CppAssemblies_beta_2026-12-05` as well; the two members are listed as guarded at run time.

