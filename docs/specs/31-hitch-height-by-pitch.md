# 31 – Hitching on a rise: the height from the drawbar's pitch (TestTrailer 0.0.28)

From the owner's run of 0.0.27 (`Latest (75).log`, 1 December 2026): a parked S on a rise would not hitch – about 30
refusals at 0.41–0.49 m in height with the car's ball 7–9 cm across. The owner: a height the trailer can take by its
allowed pitch should hitch; across keep 0.2 m.

## The change

- `HitchLogic.HeightLimit(axle)`: the height a car's ball may be above or below the coupling – the axle's distance from
  the coupling × tan 12°, at least 0.25 m: S 0.60 m, M 0.76 m, L 0.91 m (to the axles' middle). `Rig.HitchHeightLimit`;
  the refusal line names it. Across stays 0.2 m, the heading 60°.
- The same limit for the «T – hitch» hint, the host's and a guest's.
- `HitchLogic.CloseSeconds(gap)`: the joint's linear limit closes the gap over 0.5 s for every 0.25 m of it (at least
  0.5 s; 0.0.27 always 0.5 s), so half a metre takes a second, not a blow on the car's rear.

Not played yet. To check: hitch a trailer standing on a rise or in a dip (the log's «hitched again … gap … closed over
… s»); the car's rear is not thrown.
