# 47 – the car's own mud flaps on the trailer (Overland Trailers 0.0.47)

The trailers' mud flaps were two plates of the author's, baked into the body: fixed, the same on every car. The owner,
10 December 2026: take them out of the bake and hang the car's, so that what is picked at the mechanic, its shape and its
colour, is on the trailer too.

## What it does

- Behind the trailer's wheels (L: behind its rear axle) hang the mud flaps fitted behind the car's rear wheels: any of the
  game's six, or the flip-flops, with the car's dirt. None on the car: none on the trailer.
- Changed at the mechanic with the trailer hitched, they change on it within 2 seconds.
- They swing with the bumps, the braking and the wind of the ride; a guest sees the same on the trailers he is drawn.

## How

- `tools/strip_flaps.py` takes the plates' 24 triangles out of `Models/{S,M,L}.bin`, nothing else; `tools/bake_model.py`
  drops them from now on (`MUDFLAP_*`).
- `Flaps.cs`: the active child of `Parts/<Car>_CosmeticParts/Visual/Fender/Mudflap_RL` and `_RR` copied at the game's own
  size (0.33 m wide, 0.34 m long), whatever the car's corner is scaled to; its joints, bodies, colliders and the game's
  components taken off. The variants, the bones and their places are the same on all 21 cars of the game.
- `Pure/FlapSwing.cs`: the two bones turned by a small pendulum of our own, from where the trailer is drawn. The game's
  flaps swing on physics joints, which jerk on a guest (Fusion steps them again on every resimulation); ours cannot.
- The hinge is where the author's plates' tops were; on S it is 7 cm higher, up under the fender. Since
  0.0.48 those of S and M are 5 cm further back.

## To check in the game

- [ ] The flaps fitted at the mechanic are on the trailer, of each size; a car without any has none on it.
- [ ] They swing, and do not go into the tyre.
- [ ] Changed at the mechanic with the trailer hitched.
- [ ] Two players: each sees the other's.

The log says `mud flaps: left Mudflap_03, right Mudflap_03`.
