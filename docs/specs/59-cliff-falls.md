# 59 – off a cliff: the trailer lands below, never into the car, and stays on a car past vertical (Overland Trailers 0.0.55)

The owner's solo playtest on the mesa near (-1300, 89, -1150), 13 December 2026, `Latest (109).log`.

## What went wrong, from the log

1. **A trailer that fell off the cliff came back on top** (07:19:18, 07:21:16, 07:23:45, 07:28:44). A parked trailer 2 s
   with no wheel on the ground and falling faster than 3 m/s (spec 32's rule, made for one falling through the world) was
   «rescued»: put back where it last stood settled, on top. The ground was there below it: the log's
   «fell through the ground (-13.6 m below where it last stood)» is 13.6 m *over* the ground found under it.
2. **Put back into the car** (07:28:44). The owner unhitched by T at the edge and the trailer fell; rule 1 put it back
   where it stood 4 s before – where his car stood. The put-back looked under the ground (spec 55), not at the car.
3. **«Jackknifed 120°» when jumping nose-first** (07:19:16). The turn between car and trailer was taken from both
   forwards flattened onto the world's ground; with the car past vertical its flattened forward flips, and 120° came out
   with the trailer straight behind.
4. **«The car turned over (100°, on its roof)» hanging on the winch** (07:23:43). Backing down the cliff on the winch
   with the trailer hanging, the car went a little past vertical; spec 54 took any tilt past 100° for the roof.

## Now

1. Falling is rescued only with no ground under the trailer at all (a 50 m ray from its centre of mass finds none); with
   ground below it falls and lands there. The same for a hitched one: off a cliff with the car it stays on the ball.
   Under the terrain or inside a rock is still put out (spec 55), and sinking 2 m under the ground found below.
2. The put-back place is checked for room, cars counted (`Room`); taken – put on the ground on top of where it is, on a
   free place 0.5 … 2 m aside if need be (`LiftOut` with `FreePlace`), as righting does.
3. The jackknife's turn is measured in the car's own frame (`TurnOver.Yaw`), and only while the trailer lies within 60°
   of the car's floor; folded further up or down it is a fold in pitch, not a jackknife.
4. The roof is upside down: past 150°, or past 100° leaning 45° or more to a side. Pitch alone past vertical keeps the
   trailer on. On its side (60° of roll) as before.

## To check in the game

- [ ] Off the mesa's edge nose-first with the trailer: it stays on the ball, or comes off and stays below – never back on top.
- [ ] Backing down on the winch with the trailer hanging: it stays on.
- [ ] Push a parked trailer off the edge with the car: it falls and stays below, never in the car.
- [ ] A real jackknife on level ground and a car on its roof still let it go.
