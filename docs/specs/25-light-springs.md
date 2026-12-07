# 25 – A light trailer rides softer (TestTrailer 0.0.23)

From the playtest of 0.0.22 (`Latest (70).log`, 29 November 2026): the small trailer hopped on bumps.

## What the log showed

- One rule for every size until now: the springs 1.2 Hz on the wheel's load, travel 0.35 m, the shocks 1.5 × load × ω
  (rebound twice compression) within c·dt/m 0.5, the bump stop's ramp from +0.04 to +0.10 m over static.
- Above 15 km/h, S (behind the Protector in R1A1_Valley) had a wheel in the air in 7.6 % of the steps, M (behind the Brick
  on the desert's dunes) in 2.6 %; S's pitch to the car reached 26° where M's reached 15°; S was parked by turning over
  eight times, M once. The roads were not the same.
- A vertical model of both trailers (pitch about the ball, roll about the drawbar's line, the ball on the road, the wheel's
  force law of `Wheel.cs` at 50 Hz) on one bumpy road at 30 km/h: S and M alike (a wheel in the air 5.3 % and 5.1 %, the
  bump stop about 6 times a second). On S, 1.0 Hz halves the time in the air and the ramp from +0.06 cuts the bump stop's
  hits by a quarter and the roll against the car from 19° to 15°.

## The change

- `Gains.SpringOmega(load)`: 1.2 Hz at 300 kg a wheel and over, 1.0 Hz at 180 kg and under, linear between.
- `Gains.BumpFrom(load)`: the bump stop's ramp from +0.04 m (heavy) to +0.06 m (light), on the same scale; it still ends
  at the drawn limit +0.10 m (S's arches leave 0.11 m over the static tyre).
- `Gains.Travel(travel, g, load)`: the travel grows by the extra sag, so the room over static stays 0.177 m.
- S 400 kg, 50 kg more on the owner's word (178 kg a wheel: 1.0 Hz, sag 0.25 m, travel 0.43 m); M 800 kg (356 kg) and
  L 1400 kg (312 kg) exactly as before.
- The log's wheels line gives the travel and, for a light wheel, the softer spring and the ramp's start.

Not played yet. To check: S on the same rough road as before – fewer hops, no turning over on small bumps; M and L
unchanged.
