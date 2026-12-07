# 39 – The first build on the beta: the watchdog and the build's steps timed (TestTrailer 0.0.37)

The owner's test of 6 December 2026 on the game's public beta of December 2026 (`Latest (87).log`, with CosmeticMix
0.4.1's frame-rate line beside the mod's own): the mod's presence costs 0.02–0.05 ms a frame without a trailer and
0.3–1.9 ms with one; the frame rate in the world was 20–50 fps with the mod and without it (the host without the mod
23 fps, with it 35). But the first trailer of the run froze the game for 8.5 s (05:16:54–05:17:02, one frame), and on the
game before the beta the first build took 0.25–0.4 s (logs 80, 82). Every step of the build was many times slower: from
the model's masks to the tracks probe 2.7 s, to the winch points 0.8 s, to the dirt probe 1.0 s, the lamps' halos 0.4 s.
The second build, right after it, took 0.05 s; one after a reload into the world 0.45 s.

## The watchdog

A trailer whose physics step never called its wheels within 1.5 s was taken off («Fusion's physics step never called
the wheels in 1.5 s (OnBeforeSimulate silent)»). The 1.5 s counted from the trailer's making, so the 8.5 s build itself
took it off on the next frame, and it was built again at once.

Now (`Pure/BuildClock.cs`, `FirstStep.Silent`) the time counts from the END of the build (`Rig.Built`: `_builtAt`,
`_builtFrame`), and the trailer is silent only after 1.5 s AND 30 frames without a step: a freeze of the game right after
the build does not take it off either.

## The build's steps timed

`BuildClock` times each step of `Rig.Create` – measuring the car, the physics add-on, the tyre, the surfaces, the body's
layout and place, the material, the damage textures, the body's mesh, the model (masks), the car's wheels copied, spares,
tracks (probe), axles and leaves, the trailer's lamps, the jockey wheel, the stands, the car's drawn source, the rigid
body, apart from the car's colliders, terrain, stick points, the joint and the place, winch points, the car's lamps, the
dirt probe, joining Fusion's step, the first drawing (lamps, halos), the build's log lines – and says them in one line,
the slowest first, for the first build of the run and for any build of 250 ms or more:

«Test Trailer: build: size S hitched, the first of this run, 8512 ms: tracks (probe) 2731, the model (masks) 2400, …;
9 steps under 5 ms, 12 ms in all (the first-step watchdog counts from here: 1.5 s and 30 frames)»

`tools/log_check.py` lists these lines («builds timed»). With them the next step is chosen: the slow part made once at
the world's loading (under its loading screen) instead of at the key, or made cheaper.

## Not changed

The frame-rate line, the build itself, everything the trailer does after it.
