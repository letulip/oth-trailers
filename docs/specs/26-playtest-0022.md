# 26 – From the playtest of 0.0.22: a shorter log, a new trailer on a slope, the map icon's zoom (TestTrailer 0.0.23)

From `Latest (70).log` (29 November 2026), with spec 25 in the same version.

## A shorter log

- The log was 4.8 MB; 4.2 MB of it was the telemetry line (about 870 characters), written every second while hitched,
  standing still included (4818 lines in 80 minutes).
- `TelemetryGate`: the line every second while anything moves; standing still (car and trailer under 0.5 m/s, no wheel
  in the air or at its bump stop, the roll stop idle) the first still second is written, saying the next come every 30 s,
  then one every 30 s. The second's maxima and the trailer's «Largest» line still count every second.

## A new trailer with the car on a slope

- 0.0.22 refused **T** when the car leaned over 20° (9 refusals at 22–35°) and when the ground behind would roll the
  trailer over 20° to the car (2). The owner: while the car is within the game's incline gauge, the trailer goes on.
- The gauge's marks look like 15° steps to 45° (read from the screenshot; the game's code does not say). The car turns
  over near 46°, the trailers near 47–49° standing.
- Now: the car may lean up to 40° (`Rig.MaxSpawnTilt`), the trailer may stand rolled up to 25° to the car – the roll
  stop's free range (`MaxRollFix`); the pitch limit stays 25°. Hitching a parked trailer never had a lean limit.
- A new trailer put on with the car leaning over 20° says so in the log («a new trailer with the car leaning …»).

## The map icon's zoom

- 0.0.20 made ours as big on the screen as a point of interest's icon. Those keep one size at every zoom (0.0.22: world
  scale 1); the cabins' icons follow the zoom, and ours stayed big when zoomed in.
- Now ours follows a cabin's icon (an active `MapView.mapIcons` entry that is not a point of interest, not selected),
  the point of interest only when there is none.
- A probe: when the map's zoom (`MapManager.MapCurrentZoom`) has changed by a quarter, at most 8 lines a session: the
  zoom, the icon ours follows and a point of interest's, their world scales and ours.

Not played yet. To check: the log's size after an hour; **T** with the car leaning 25–35°; zoom the map in fully – ours
as small as the cabins.
