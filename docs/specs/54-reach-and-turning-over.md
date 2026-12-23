# 54 – the hitch's reach as a setting, and turning over by roll (Overland Trailers 0.0.55)

From the owner's playtest of 0.0.54 with two friends, 12 December 2026 (the owner hosting, Latest (107).log; the guests'
Latest - 2026-12-12T184741.445.log and 26-12-12_11-55-19.log): the friends asked for the hitching distance in the settings,
and a trailer came off the hitch whenever its car hung nose-down over a crest.

## HitchReach

- `[TestTrailer] HitchReach`, metres, 0.3 by default (0.0.54: 0.2 fixed; the owner chose 0.3 after the friends' log,
  13 December 2026): how far across the car's ball may stand from a parked trailer's
  coupling for «T – hitch» and T. Kept between 0.1 and 1 m (`Pure/HitchReach`); the height limit is spec 31's as before.
- Co-op: the host hitches, so each player tells the room its own as `reach=<metres>` (0.00, a point whatever the
  culture); the host uses that player's. A player of 0.0.54 tells none and is taken at the default, 0.3 m. A guest's «T – hitch» hint
  uses its own setting, the same the host checks.
- The gap is closed by the joint's shrinking limit as before (spec 31: 0.5 s per 0.25 m), so a reach of 1 m closes in
  2 s.

## Turned over

0.0.54 let a hitched trailer go when the car or the trailer was 60° off upright in any direction. In Latest (107).log
10 of the 17 detaches were «the car turned over (60–61° off upright)», among them a car nosing down over a crest at
pitch −50° to −61° with the joint at +46° pitch: on its wheels, with the trailer behind it.

Now (`Pure/TurnOver`): turned over is on its side – its right axis more than 60° off level – or on its roof – its up
axis more than 100° off the world's. Pitch alone keeps the trailer on the ball. The other checks stay: the hitch force
over 8 times the trailer's weight for 0.5 s, the coupling 2 m below the car's hitch, no wheel on the ground for 2 s
while falling, a jackknife past 110°. A parked trailer's righting is unchanged (60° off upright).

## To check in the game

- [ ] `HitchReach = 0.5`: «T – hitch» shows at about 0.4 m across, and T hitches; the gap closes without a jolt.
- [ ] By default «T – hitch» shows at about 0.3 m across.
- [ ] As a guest with `HitchReach = 0.5` under a host with 0.3: the same; the host's log says «within 0.50».
- [ ] Over a crest nose-down and up a steep bank: the trailer stays on; on its side the car lets it go as before.
- [ ] The stutter's baseline: as a guest, at least 5 minutes driving without a trailer and 5 with one, on the same
      kind of ground. `tools/log_check.py` puts the guest's own car's corrections side by side («guest corrections»);
      12 December had 1.5 minutes without a trailer against 43 with one, too little to compare.

The log says `hitches within … m across (HitchReach)` at the start and `within <reach> / <height> m wanted` on a refusal.
