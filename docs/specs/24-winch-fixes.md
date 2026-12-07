# 24 – Fixes from the winch playtest of 0.0.21 (TestTrailer 0.0.22)

**Why.** The owner played 0.0.21 (`26-11-29_11-1-56.log`) and found three faults.
- **The towing car's Rear point was never put back.** No «back at» line on any unhitch, park, turn-over, Ctrl+T or
  rebuild, and the point stayed where the trailer's tail had been. The game's own winch then started from it. 0.0.21's
  restore hung on a per-keeper poll in `Keeper.LateTick`. The code checked out (the IL too): every frame that was not
  hitched called its release. Yet the log has no release line and no warning, and the rope's probe line (written only
  while a moved point was registered) kept its entry for minutes after the trailer was gone. So that poll never ran
  the release, and the reason could not be pinned without a live run.
- **The car's own winch started at the trailer's tail.** The owner winched `Broken_Car_Trailrat` with his towing car.
  The game took the moved Rear point as the rope's start, with 0 calls redirected and up to 32 000 of force. The pulled
  car was dragged into the trailer and it turned over.
- **A removed trailer stayed in Parked.cfg.** At 11:15:33 a parked trailer turned over 175° and was removed, but its
  line was kept («built again on loading»). At 11:19:12 the mod said «parked 504 m away» for a trailer that was not
  there.
- **A put-back next to a car.** At 11:13:59 a trailer was put back on its wheels beside the broken car with «no ground
  loaded within 50 m under the right wheel» and held kinematic. It was then hitched at 37° at 11:15:26 and turned over
  within 1 s.

**What.**
- **The Rear point, one registry:** `WinchRear` is static. `RearRegistry` (Pure/WinchLogic.cs) holds every moved point:
  its original pose once per car and which rig moved it.
  - `Rig.Park` and `Rig.Destroy` call `WinchRear.Back(this, …)` first, so every end of hitching puts the point back at
    once: park by key, park by check, remove, rebuild, the car gone.
  - `BackBy` restores only the mover's own point, so a rebuild's new rig keeps its point.
  - `WinchRear.Sweep` runs every Update and every LateUpdate. It puts back any point whose mover is no longer hitched to
    that car («by the sweep: …» – a line there means a direct path was missed).
  - A scene change and the game closing put back every point.
- **The car's own winch:** the point stands at the trailer's tail only while hitched, with the car's own winch not in
  use and another car's winch in reach (`WinchModes`). "Not in use" means `WinchState` is `Disabled` and
  `ManualPointSelectionState` is `None`. "In reach" means within that winch's `MaxWinchRange` plus 5 m. Otherwise the
  point is at the car's own rear. Each change of mode is logged: «winch: '…''s rear point at the trailer's tail / at the
  car's own rear – why».
  - Probe (a): `WinchPatch.Own` logs, once a second, the towing car's own winch in `ApplyAlongRope`: `pA` in the car's
    space against the trailer's tail, what it pulls, `bIsDynamic`, `mode` and `|towardsB|`.
  - (b) is not done: the reaction on the winching car is applied inside the game's method (a native
    `Rigidbody.AddForceAtPosition` that no managed patch sees), so nothing reliable can redirect it to the trailer.
    Hence (c), the mode rule above.
- **A free place for every put-back:** `Rig.Upright` tries where the trailer lay, then 0.5, 1, 1.5 and 2 m to its right,
  left, back and front (`FreePlace.Tries`). It takes the first try where the ground from above answers under every
  wheel and `Room` finds nothing in the way – bodies, cars (the one it was hitched to included) and static colliders.
  - A parked trailer that turns over is put back the same way, and goes on («the parked trailer turned over; it lay …:
    put back on its wheels …»).
  - With no free place, the trailer is removed together with its line, and the screen says «Trailer removed: no free
    place to put it back on its wheels».
- **No line for a trailer that is not there** (`KeptLine`): a trailer that ends in a whole world (its checks, a failure,
  no free place) takes its Parked.cfg line with it («kept: its line taken out of Parked.cfg with it …»). Only a world
  going or the game closing keeps the line.
- **Held still means no hitching:** while a trailer is held kinematic until the ground answers, there is no «T – hitch»
  and no hitch. The log and the screen say why: «The trailer is held still until its wheels find the ground».

**The run.**
1. Hitch, then unhitch with T: «… back at (0.000, 0.508, -2.842) – parked: unhitched by the key».
2. Shift+T while hitched: a «back at» line from the old rig, then «moved» from the new one.
3. With no other winch near, look at the mode line: «at the car's own rear – no other car's winch in reach».
4. Winch with the towing car itself: «at the car's own rear – this car's own winch in use». The own-winch probe line
   gives `pA` at the car's bumper.
5. Tip a parked trailer over: put back on a free place, or removed with its line.
6. A trailer held still: T says why, with no hitch.
