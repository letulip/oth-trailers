# 36 – The winch's pull-through for a stuck trailer (TestTrailer 0.0.33)

The owner (3 December 2026, after `Latest (82).log`): on rocks with a step a parked trailer could be neither towed nor
winched up – «он цепляется, с ним не заехать, он тяжелый. И не затащить его никак». The rope gave the trailer only its
mass's share of the game's pull (`WinchHookLogic.Share`: S behind a 2000 kg car 0.20, at most 6.4 kN).

## The change

- `WinchBoost` (one per rig): while the rope is tense (the game's pull at least 1 kN) and the trailer moves slower than
  0.1 m/s for 2 s, the share rises over 2 s to 1 – the winch's whole pull, capped at its `maxTension` (32 kN); crawling
  slower than 0.3 m/s it stays; at 0.3 m/s or more, or with the rope slack, it falls back over 0.5 s. Rolling on level
  ground it never rises, so 0.0.27's cap against jerks stands there.
- The towing car's own rope on its own trailer is never boosted (the two only pull on each other).
- The log: «pull-through – its share of the winch rising from … to 1», «pull-through off», and the per-second rope line
  gives the level over the share.

Not played yet. To check: winch a trailer up a rock step it would not climb before; on level ground the pull stays as
gentle as 0.0.32.
