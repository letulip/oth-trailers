# 33 – The jockey wheel's leg level to the horizon; an anti-roll link on the light trailer (TestTrailer 0.0.30)

From the owner's run of 0.0.29 (`Latest (78).log`, 2 December 2026).

## The drawbar in the ground

- At 11:44:21 an S was let go of (the hitch force over 8× its weight for 0.5 s) with its coupling on a rock: the jockey
  wheel armed «−0.04 m under its clamp». Winched off onto level ground at 11:45, its leg stayed −0.04 m: the drawbar lay on
  the ground, the coupling 0.8–1.1 m under the car's ball, and it would not hitch (Ctrl+T at 11:46:40).
- `JockeyLogic.ArmRest`: the leg is 0.3–1.3 m whenever it is set.
- `Jockey.Level`, `JockeyLogic.LevelRest`: the leg set so the trailer stands level to the horizon – the clamp's distance
  to the axle × tan of its pitch – once a rope is off, after a put-back on its wheels, or when a parked trailer was pushed
  more than 1 m from where its leg was set; when it is slower than 0.3 m/s. The log: «jockey wheel: its leg set level to
  the horizon (…): a → b m». Unhitched by the key the leg still holds the coupling at the ball's height.

## The light trailer turning over

- S turned over five times at 20–36 km/h (11:53: rolled 57° with the car at 25°); 3.4 % of its driving steps had a wheel
  in the air – it tips, it does not bounce much.
- `Gains.AntiRoll(load)`: an anti-roll link across each axle – the wheel compressed more than its partner is pushed up,
  the other let down, by the difference × the spring's rate × `Lightness` (S 178 kg a wheel: as stiff again in roll; its
  bounce as soft as 0.0.23 made it; M and L none). `Rig.AntiRoll` sets each wheel's push from the axle's compressions a
  step ago. The vertical model: S's roll against the car 14.6° → 12° on one road, the time in the air unchanged.

Not played yet. To check: S at 20–40 km/h over bumps – fewer turnovers; a trailer winched off a rock stands level and
hitches.
