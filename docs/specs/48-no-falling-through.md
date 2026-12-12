# 48 – a parked trailer neither goes over nor under the ground (Overland Trailers 0.0.48)

The owner's playtest of 0.0.47, 11 December 2026 (Latest (96).log, 08:45:54 to 08:46:19): an M on a side slope of 25–30°,
pulled by the winch and let go of. It rolled back, went over its axle, was put back, fell over again and sank through the
terrain. What the log and the code say:

- The joint handbrake (spec 43) came back on half a second after the rope, at once and in full, with the trailer rolling
  back at up to 1.5 m/s.
- The body's collider ignored every terrain collider, parked as well as hitched: the rear edge went into the ground and
  met nothing, so nothing stopped the trailer going over, and nothing kept it above the ground on its roof.
- The put-back was held and let go within one frame, with no physics step between, so the joint (dropped in the step)
  stayed tied to the old place, 1.67 m away, and tore at the trailer with 8.5 kN.
- Once under the terrain there was no way back: «no hit at all from above», left lying, removed with Ctrl+T.

## What changed

- **Parked, the body meets the terrain** (`Rig.MeetTerrain`); hitched it ignores it as before (a long box catches bumps).
  Tipped back, the rear edge is on the ground well before the centre of mass is past it, on a 35° slope too
  (`ParkedOverTests`). A trailer overlapping the ground comes out of it at 1 m/s at most.
- **The handbrake takes hold over 1.5 s** when it is made on a trailer rolling faster than 0.3 m/s (from 35 % of its grip).
  None on a trailer lying over 60° or with no wheel on the ground for half a second; made anew when the trailer leans 12°
  otherwise than it did.
- **Every put-back takes the handbrake off first** (`Rig.PutBack`); a trailer let go of starts from rest.
- **Under the ground it is put back**, not left and not taken away: no wheel on the ground for a second and the terrain
  over its middle, or nothing under it at all (or the older «fell through» checks). It goes where it last stood settled,
  else where its wheels last stood on the ground; three times a minute at most, then as before.

Also in 0.0.48, from the same playtest:

- The awning of M and L is one skin laid out anew on the author's shape (`tools/bake_fold.py`). His two skins, 4 mm apart,
  had been thinned out apart from each other and came through one another in stripes.
- The roof of M and L goes up 20 cm higher (0.60 and 0.55 m): the canvas 10 cm taller under its windows and over them.
- A trailer hitched while unfolded stays unfolded and folds as it drives off. It is built anew at each hitching; the state
  of the tent is handed over.
- The chosen livery goes on the trailer in the frame it is built, not up to half a second later.
- The mud flaps of S and M hang 5 cm further back.

## To check in the game

- [ ] Parked on a steep slope, pulled by the winch, the rope let go: it stops or slides, does not go over, stays on the ground.
- [ ] Put on its roof or side: it lies on the ground and is put back.
- [ ] Pulled by the winch over bumps: its body does not catch on the ground too much.
- [ ] The awning without stripes; the roof's height; hitched while unfolded; the livery on hitching; the flaps.
