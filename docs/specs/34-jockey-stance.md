# 34 – The jockey wheel's leg at the ball's height, not the horizon (TestTrailer 0.0.31)

From the owner's run of 0.0.30 (`Latest (79).log`, 2 December 2026).

- 0.0.30 set the leg level to the horizon after a rope, a put-back or a push of over 1 m. At 14:44:48 an S was unhitched
  by the key on a 17° slope, slid 1 m in two seconds, and its leg went 0.67 → 1.30 m (the most): the coupling stood
  0.43–0.84 m over the car's ball and hitched only at 0.59 m (14:45:28).
- The owner: the drawbar where the hitch is. `JockeyLogic.StanceRest(Mount.Y, Layout.Ground)`: the leg holds the clamp
  as high over the ground under it as when the trailer stands on its wheels with the coupling on the towing car's ball –
  the drawbar along the ground, the coupling where a car on that ground has its ball. `Jockey.Stance` replaces
  `Jockey.Level` (and `JockeyLogic.LevelRest` is gone).
- A push counts from 2 m (was 1 m), and not in the first 5 s after parking (`Rig._parkedAt`).
- The log: «jockey wheel: its leg set to its stance, the coupling at the ball's height over the ground (…): a → b m».

Not played yet. To check: unhitch on a slope – the leg stays; winch a trailer off a rock or put it back on its wheels –
the coupling at the ball's height, it hitches.
