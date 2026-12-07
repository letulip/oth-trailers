# 27 – A shorter log while driving (TestTrailer 0.0.24)

From the co-op logs of 0.0.23 (30 November 2026): the host's log 2.8 MB in 43 minutes, 2.1 MB of it the telemetry line
written every second while driving; a guest's line about its own car every second (0.37 MB in 26 minutes). A player's
solo log the same day: 2.5 MB, 2.2 of it telemetry.

- `TelemetryGate.Write`: a line every 5 s while anything moves (`MovingEvery`), every 30 s standing still, at once when
  it changes between the two.
- The host's telemetry line covers the time since the line before: the steps, wheels in the air and at the bump stop, the
  brake, the hitch force's spread and largest jump, the joint's largest pitch and roll, the roll stop; it ends with «this
  line covers N s». The speeds, angles and the hitch force are the moment's. The trailer's «Largest» summary still takes
  every second.
- The guest's line «own car corrected N times in the last N s» the same way.
- `tools/log_check.py` counts each line's seconds from «this line covers N s» (1 for older logs).
- The winch's rear point is no longer held when the towing car is already destroyed (a scene change; the log of
  30 November warned of a NullReferenceException once, harmless: the trailer parked in the same frame).

Not played yet. To check: the log's size after an hour of driving (about a fifth of 0.0.23's telemetry).
