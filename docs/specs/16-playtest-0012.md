# 16 – Fixes from the playtest of 0.0.12 (TestTrailer 0.0.13)

The owner played 0.0.12 (`Latest (66).log`).

1. **Lamps.** The car's tail lamps wear a small red halo and get only a little brighter braking; ours blinded and lit
   the ground. Our red point lights are gone; the lens glow is calibrated low (tail 1.6, braking adds 1.2, reverse 2.5
   in URP Unlit's HDR colour, was 3, 8 and 6); at each tail lens a copy of the car's own rear lens flare
   (`LensFlareComponentSRP`: its data, scale, occlusion and attenuation, a disabled spot looking back for its shape) as
   strong as the car's flare is at that moment; the reverse spot at 0.4 of the car's reverse light, 5 m.
2. **Rolled over into a rock.** Righting put the trailer back at its own height, inside a rock, held for good, and every
   hitch was refused («no ground under the trailer's wheels»). Righting now uses the ground from above, as loading does,
   then moves it out of anything it would stand in (up to 2 m aside); a held trailer is forced onto the ground from above
   when its own rays find none; and a stuck trailer is hitched behind the car as a new one would be when its own place
   has no ground.
3. **No dirt or scratches.** Our material copy set the car shader's mask black since 0.0.1; the mask is R lights, G glass,
   B paint, so the trailer was «no paint» and the dirt and damage the game puts on paint never showed. The frame, drawbar
   and the model's parts are painted (B = 1), the model's glass parts glass (G = 1: named glass/window, the author's
   'Material.013', or very dark).
4. **Stands that reach.** 0.60 m did not reach flat ground. Telescopic: the post slides to its length less 5 cm, then an
   inner tube (three quarters as thick, the same colour) comes out of it, 1.0 m below the baked foot in all.
5. **Map icon.** It kept one size at every zoom and its background was pure white. It now takes its scale from another of
   the game's icons on the same layer at each look, and keeps the prefab's own background colour; the icon black.
6. **Following the car.** A fast travel parked the hitched trailer 300 m behind. When the game moves the car while
   hitched (a fast travel, a teleport, a recover), the trailer is taken away where it was, and once the car stands at its
   new place (under 0.5 m/s for 1 s) the same size is put hitched behind it as T does; with no room there, parked behind
   or beside it on the ground, «T – hitch» on the screen. A parked trailer stays where it is.

## Run

Drive at night behind another car: the halo, braking only a little brighter, no lit ground. Turn the trailer over by a
rock: it comes back on top, hitchable. Drive through mud: the trailer dirty. Park on flat ground: both stands down. Open
the map and zoom. Fast travel while towing: the trailer behind the car at the new place. Send `Latest.log`.
