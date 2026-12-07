# 37 – A frame-rate line every 10 s (TestTrailer 0.0.34)

Players said the game seemed to slow while a trailer was about (online or offline, not known). To compare sessions with a
trailer and without one, the mod writes one line every 10 s, trailer or not:

«perf: 10 s, 58.3 fps (1 % low 31.2), frame 16.8 / 21.0 / 45 ms (median / 95 % / worst); the mod 0.312 ms a frame (0.200
update, 0.112 physics, 0.056 ms a step over 100 steps); trailers 1 (hitched 1, parked 0, drawn copies 0); solo, 1 player»

- The frames per second over the window and its 1 % low (the slowest 1 % of frames), the frame time's median, 95th
  percentile and worst.
- The mod's own time per frame: its Update and LateUpdate (`PerfProbe.AddUpdate` in `Mod`), and its physics steps for
  every trailer (`Rig.Step` wraps `StepInner`, `PerfProbe.AddStep`), with the time per step.
- The trailers here (`TrailerHooks.Count`): hitched and parked (the host's or solo), drawn copies (a guest's); the game's
  mode (solo, host, guest) and the session's players.
- `tools/log_check.py` groups the windows by mode and by «hitched» / «parked or drawn» / «no trailer»: the median fps, 1 %
  low, 95 % frame time and the mod's cost.

How to compare: one session driving without a trailer, one with a hitched trailer on the same road, a few minutes each;
the same in co-op if the slowing is online.
