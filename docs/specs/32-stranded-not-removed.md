# 32 – On a rock, not gone: falling only, and lying instead of removed (TestTrailer 0.0.29)

From four logs of 1 December 2026 (`Latest (76).log` on 0.0.27; `26-12-1_16-58-1.log`, `26-12-1_18-7-19.log`,
`26-12-1_22-0-29.log` on 0.0.28): the mod took 11 trailers away on its own, nearly all among rocks (`Rock`,
`CampableRock`) – what the owner saw as «stuck in the textures».

## What the logs showed

- 5 × «no wheel on the ground for 2 s»: an M on its belly on a CampableRock (22:29), its wheels in the air; hitched it
  was let go of after 2 s – four times in a row as it was hitched again (22:35–22:36) – and parked it was taken away
  («… while it moved»: three times in 22-0-29, once in 16-58 at the same rocks).
- 5 × «no free place within 2 m to put it back on its wheels»: turned over among rocks 2–8.7 m high; taken away with its
  line. At 22:18 it was put back six times in three seconds on a steep rock before the first rule took it.
- 1 × «fell through the ground (12.1 m)» on 0.0.27: asleep on a rock, 12 m lower 1.5 s later – a free fall through the
  rock's collider; taking that one away stays.

## The change

- `Stranded.Falling(noGround, vy)`: with no wheel down for 2 s a trailer is let go of (hitched) or taken away (parked)
  only when it sinks faster than 3 m/s; on its belly it stays (the car drags it off, a winch pulls it).
- `UprightTries`: a turned-over trailer with no free place stays parked, lying, and is tried again every 5 s; three tries
  in a row (no place, or put back and over again within 10 s) – then 60 s before the next. The log says «left lying,
  tried again in … s». `Rig.NoFreePlace` and the keeper's removal for it are gone; `KeptLine.End.NoFreePlace` stays for the
  file's rule.
- Falling through the ground by more than 2 m under where it last stood still takes it away.

Not played yet. To check: a trailer on its belly on a rock stays hitched and comes off when the car pulls; a turned-over
trailer among rocks stays lying (winch it or Ctrl+T); no «Trailer removed» but for a fall.
