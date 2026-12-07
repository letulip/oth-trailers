# 23 – The winch on a hitched trailer (TestTrailer 0.0.21)

**Why.** The owner: when the trailer is hitched, another car's winch hooked to this car's rear should hold the trailer's
rear instead. The game's winch (`VehicleWinchSystem`, interop only – no method bodies) anchors a rope to a static world
point, to a player car (its `PlayerRef` and a car-local point chosen by the private `GetClosestAttachPoint(Vector3)`
among the car's `Winch/WinchAttachPoints` children, one of them `Rear`) or to a movable `NetworkObject`; its force goes
through the private `ApplyAlongRope(towardsB, pA, pB, bodyB, bIsDynamic, mode)` from its `FixedUpdateNetwork`.

**What.**
- **The Rear point at the trailer's rear:** while hitched, every drawn frame (`Keeper.LateTick`, after physics, before
  drawing), the towing car's `Winch/WinchAttachPoints/Rear` is put at the trailer's rear centre at the frame's height
  (the drawbar's line, `Layout.LineY`; 0.05 m behind the body's back, `Layout.Back`), taken from both bodies' physics
  poses into the car body's space (`Rig.RearInCar`). Its original local position and rotation are remembered once per car
  and put back exactly when the trailer is no longer hitched to that car – unhitched, parked, removed, rebuilt in another
  size, hitched to another car, the world changing, the game closing (`WinchRear`, the state in `Pure/WinchLogic.cs`:
  `RearPoints`). `Measure.HitchOf` reads the car's own point, never the moved one. A car with no `Rear`: said once,
  nothing done.
- **The rope's pull on the trailer:** a Harmony prefix on `ApplyAlongRope` (looked up by name; not found or not patched:
  said once, the game's winch as it is). When `bodyB` is a car towing a trailer here and `pB` is within 0.5 m of its moved
  `Rear` point (`WinchRedirect.Redirects`), the call goes on with `bodyB` the trailer's body and `bIsDynamic` true: the
  game's own rope force, computed from the trailer's motion at `pB`, on the trailer, its reaction on the winching car as
  before; the car follows through the drawbar. Only where the trailer has physics (host or alone); on a guest left alone.
- **The probe, always on:** once per winch attach (polled once a second over the tracked cars): which car's winch, the
  anchor's kind (a static world point, a movable object, a player's car), the target car, the attach point's name and
  local position (the target's nearest `WinchAttachPoints` child to the anchor's local position, «(moved to the trailer's
  rear)» when it is ours); its release. While a rope pulls near a towing car, once a second: the winch's car, `bodyB`
  (whose, and whether it is the towing car's body), `pB` against the moved `Rear` point (world, distance, and in the car's
  space against the point's own and moved local positions), `bIsDynamic`, `mode`, `|towardsB|`, the calls and the
  redirects that second.

**Not here.** The towing car's own winch from its `Rear` point while hitched starts at the trailer's rear (the point is
moved) and pulls the car there; a rope to the trailer itself (it is no car or network object of the game's).

**Log lines.**
- «winch: VehicleWinchSystem.ApplyAlongRope patched …» (or «… not found / not patched …») at the start.
- «winch: '<car>''s Winch/WinchAttachPoints/Rear moved to the trailer's rear (local (…) → (…), 0.05 m behind its body at
  the frame's height) …» once per hitch; «… back at (…) – <why>» when put back.
- «winch: '<car>''s winch attached to player N's car '<car>' from its point (…), at (…) in its space – its point 'Rear'
  (moved to the trailer's rear) at (…), 0.03 m away»; «winch: '<car>''s winch released».
- «winch: '<winch car>''s rope near '<towing car>' (towing a trailer): bodyB '<car>' (the towing car's body), pB (…) 0.04 m
  from the moved Rear point (…), in the car's space (…) (the Rear's own (…), moved (…)); bIsDynamic True, mode Force,
  |towardsB| …; 50 calls this second, 50 redirected to the trailer».

**The run.** Host (or one player with a second car, or a co-op friend): hitch a trailer to car A and stand. With car B
behind, winch to car A's rear: the attach line names 'Rear' «(moved to the trailer's rear)»; the rope's end shows at the
trailer's rear. Reel in: the trailer is pulled back and car A follows through the drawbar; the once-a-second line counts
redirects. Unhitch (T): «… back at (…) – not hitched»; winch car A again: the rope goes to the car's own rear.

**If the redirect does not fire,** the once-a-second line says why: `bodyB` not the towing car's body (the game pulls a
dummy anchor body or the car by another body – then the line names it), `pB` more than 0.5 m from the moved point (the
game keeps the anchor as a car-local position chosen at attach time – the car-space numbers show whether `pB` is the
point's own or moved local position), or no line at all (no `ApplyAlongRope` call on this game: the winch's state
authority is another player's, or the method is called under another name). Likely with a guest's winch: the guest's game
picks the attach point among its own (unmoved) points and, if its game runs the rope, the trailer has no physics there –
so the first run is the host winching with a second car; the attach line on each game says which point was taken.
