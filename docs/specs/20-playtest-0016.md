# 20 – Fixes from the playtest of 0.0.16 (TestTrailer 0.0.17)

The owner played 0.0.16 (`Latest (67).log`): the dirt shows on the walls now. Four things.

1. **It hops «like a goat» on bumps.** A wheel was in the air 13 % of the driving seconds and the overrun brake was on
   in 178 of 417, set off by push spikes from bumps (3–7 kN for an instant, 0.02–0.7 kN braking on average).
   - The brake takes only a sustained push: the filter 0.4 s (was 0.1), over the on line for 0.3 s before it engages, and
     no braking in a step with a wheel in the air or at its bump stop.
   - The shocks two-way, as real ones: rebound (extending) twice compression, both within c·dt/m ≤ 0.5 on the wheel's
     effective vertical mass.
   - The bump stop absorbs: damped on closing as before, and on rebound only 0.3 of its spring pushes back.
   - The telemetry says «wheels in the air or at the bump stop n of m steps» each second.
2. **Spares dirty as the car's own spare.** Every car has `Parts/<Car>_CosmeticParts/Visual/Rear/SpareWheel/
   spare_wheel_rear` (inactive when the player has not fitted it). Our spares are copies of it – stripped as a wheel copy,
   turned as it hangs on the car, scaled from its own drawn radius to 0.40 m – wearing its renderers' blocks every 2 s,
   or the road wheel's when it is not fitted and its own are empty; a car without one keeps the road-wheel copy.
3. **The map icon.** It grew as the map zoomed in: it is now as big on the screen as one of the game's point-of-interest
   icons (their world scale over our layer's, every frame). Its background is its owner's player colour – the game's own
   (`UIManager.GetPlayerColor`, the pins' colours): the local player's yellow for one's own, a friend's colour for theirs,
   the last known after they left. Every parked trailer this game knows is on the map – one's own, and in co-op the other
   players' (the host's keepers, or the host's list on a guest) – labelled «Trailer M – <name>».
4. **Walls darker than before.** On painted areas the shader multiplies the main texture by `_Color`, so the colour came
   twice (sand turned olive). Painted materials keep their colour in `_Main_Texture`/`_Livery_Texture` with a white
   `_Color`; glass keeps its colour in `_Color`.

## Run

Drive a bumpy track at 30–40 km/h: fewer wheels in the air, braking only downhill. A car with its spare fitted: the
trailer's spares as dirty as it. Open the map and zoom; in co-op, both players' parked trailers in their colours. The sand
wall sand. Send `Latest.log`.
