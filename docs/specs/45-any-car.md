# 45 – Any car: a moved tow bar, the colour, the spare, a car check (Overland Trailers 0.0.45)

After spec 44 the owner asked what else could go wrong depending on the car. Every read of the car was checked against
the game's files (all 21 cars, the beta of 5 December 2026) and the logs so far. All 21 carry the same hitch point,
wheels, lamps and tow bar; three reads could still go wrong.

## What changes

1. **A tow bar a mod has moved** (`Pure/TowBarTrust.cs`, `Measure.HitchOf`). With a tow bar fitted the hitch is its ball,
   wherever it is drawn. On the game's cars and ours the ball is within 0.5 m of the winch's rear point; over 0.7 m the
   bar is not used and the winch's rear point is the hitch, as with no tow bar. The log's «coupling at» line says so.
2. **The colour and the dirt** (`Look.BodyRenderer`) come from the largest drawn part of the car, its cosmetics left out
   (unless nothing else is drawn): one a mod had made bigger could have been taken for the body.
3. **The spare** (`Measure.RearSpare`): on Boar, Cumbre, Lynx, Marshal, Polyana, Roamer and Wombat the rear spare is named
   for the car, not `spare_wheel_rear`, so the trailer wore a road wheel there. It is now the car's spare on all 21.
4. **The car check** (`Pure/CarCheck.cs`): one line a hitching, «car check: all as it should be | …» or «car check: n odd –
   …», with what was taken from the car: the hitch, the wheels and the radius they are drawn with, the spare, the body,
   the lamps, the tyre, the tracks.

## Not changed

A tow bar or tyres fitted at the mechanic while a trailer is hitched: the trailer is built for the car as it was, until
it is hitched again. To be looked at in the playtest.
