# Over the Hill trailers – TestTrailer, a box on wheels behind the car

Trailers for the game Over the Hill, built as a MelonLoader mod. This repository starts with a test bench: a plain box
on wheels in three sizes behind any car, with numbers in the log, to learn how a trailer behaves in the game's physics
before real trailers are built. Not a mod for players yet and not on Nexus.

The spec, the game's facts it rests on and the stages, each played before the next: [`docs/test-trailer.md`](docs/test-trailer.md).
What comes next, in order: [`docs/specs/`](docs/specs/README.md).
How a version is checked – the gate (`tools/check.py`), the unit tests without the game (`tests/TestTrailer.Tests`), the
playtest route and the log check (`tools/log_check.py`): [`docs/test-plan.md`](docs/test-plan.md).

## What it does (0.0.55)

- **T** puts a trailer behind the car you drive, alone or in co-op, only with the car
  standing, upright and with room behind it. **T** again with the car standing unhitches it and parks it where it
  stands; backing up until the car's hitch is within `HitchReach` of the coupling (0.3 m by default; and 0.25 m in height), under 1 m/s, shows
  «T – hitch», and **T** hitches it again – any car may. **Shift+T** the next size, rebuilt in place (hitched or
  parked). **Ctrl+T** removes your trailer (asked twice within 3 s). **F11** writes the probe into the log again. The
  keys work only while driving (the game binds T only in its UI map). One trailer per player.
- **Backups first:** at each game start, before any world loads, every save folder the game uses
  (`Documents\My Games\over the hill\Saves`, OneDrive's, `AppData\LocalLow\Funselektor\over the hill\Steam\<id>\Saves`)
  is copied as it is into `UserData/TestTrailer/Backups/<date time>/` (no new copy when nothing changed), the last 5
  kept and the oldest one at least 7 days older than the newest. The mod never reads or writes the
  game's save; the log's «backups:» line says what was copied where.
- **Tail lamps:** tail, brake and reverse lamps follow the towing car's own (its `LightsController`'s rear, braking and
  reverse lights, read every frame; when a light reads nothing, the car shader's value, then the controller's flags, then
  the car's gear for reverse, each level held 0.3 s against flicker): glowing lenses (M wears the author's red lenses, S and L small lamp boxes on the
  frame's rear ends, every size white reverse boxes beside them) and a small red light and a white spot each side.
  Parked, they are off.
- **Parked:** a body of its own with no car – on a jockey wheel under the coupling (held at the height it had on the
  ball), its wheels braked, asleep when still; the car's collisions with it come back once the car no longer overlaps
  it. When the game moves the car (a recover, a reset, a portal), the car goes, or the towing goes wrong (overload,
  jackknife, turned over), a hitched trailer is parked where it stands instead of removed – put back on its wheels first
  if it lies on its side. Where no ground answers under its wheels (not loaded yet), it is held still until it does.
- **A winch on the towing car pulls the trailer:** while hitched, with the car's own winch not in use and another car's
  winch in reach, the car's `Winch/WinchAttachPoints/Rear` stands at the trailer's rear; that winch hooked to the car's
  rear pulls the trailer there (the game's own rope force, on the host or alone), and the car follows through the
  drawbar. The point is put back on the car at every end of hitching; the car's own winch always starts at its own rear.
- **On the map:** a parked trailer gets an icon of the game's own kind with the label «Trailer M» – drawn only once the
  map's own world-to-map transform has been checked against the game's pin for your car (otherwise none, and the log
  says why).
- **A campfire and a repair kit out of the trailer:** hitched, or parked within 15 m, your trailer adds two icons to the
  game's tools screen with how many it has left – nights S 3, M 4, L 6, repairs S 2, M 3, L 5. They are the game's own
  camp and repair; the car's slots and the game's save are not touched. Restocked at points of interest and cabins.
- **Kept between sessions:** parked trailers are kept in `UserData/TestTrailer/Parked.cfg` (profile, map, size, place;
  never in the game's save), written whole to a temporary file and moved over, the previous file kept as `.1`…`.5`.
  Loading a world with that profile and map, once your car stands, the trailer is built where it was (moved aside up to
  2 m if something stands there). A hitched trailer is not kept.
- **Sizes:** the author's three models: S 2.7 m long and 400 kg, M 3.3 m and 800 kg, L 5.1 m and 1400 kg on a tandem axle
  (0.90 m apart); 11 % of the mass on the ball.
- **The trailer:** a rigid body of its own with a box collider that meets trees, rocks and cars but not the ground.
  One wheel set on every car: 0.40 m radius, 0.35 m travel, drawn as the towing car's own rear wheel scaled to that
  size; the car's tyre friction on the grip of the surface under each wheel (the game's ground materials). The wheels
  stick sideways and slide past the grip. The wheels' forces go in once per physics step, in Fusion's own step
  (`OnBeforeSimulate` of its physics add-on).
- **The body on its axle:** each axle hangs under the frame on leaf springs – the floor 0.67 m over the ground behind
  every car, 0.77 m with the 4" lift when the drawbar would step more than 0.40 m up to the ball; a bump stop 0.10 m
  over the static height, fenders 0.13 m over the wheels.
- **The hitch:** a ball joint on the tow ball (estimated from the tow bar when it is fitted) or on the winch's rear
  attach point every car has. Free to roll, pitch ±45° soft, a soft stop at 85° of turn; a Z drawbar to the hitch's
  height, rebuilt for each car that hitches it; a hitch more than 0.6 m above or below the drawbar's line is refused.
- **Drawing:** hitched, the trailer is drawn from the drawn car (Fusion's interpolation target); parked, from its own
  physics pose.
- **The probe:** the game's physics step and Fusion's, the car's rigid body, hitch point, wheels and the ground under
  them, the layers it collides with, which keys the game binds (T and N in every map, and whether driving takes them).
- **Co-op, first step:** every player with the mod tows and sees every trailer. The host's game simulates all of them
  (its own and the guests', hitched or parked) on its copies of the players' cars; a guest's T, Shift+T and Ctrl+T go to
  the host, which runs the same checks and answers on that player's screen. Guests build no trailer physics: they draw
  the host's list – a hitched trailer from the hitch of the car they see, its axle following the coupling's path, its
  lamps following that car; a parked one at the host's pose. Data goes only through each player's Photon room property
  `trailer`. Without the mod on the host (no flag within 5 s), T says «The host has no trailer mod: towing is off here».
  The host keeps every parked trailer of the session in its `Parked.cfg`, the guests' under their names; a guest keeps
  none. A player leaving parks their hitched trailer on the host. Any player may hitch another's
  parked trailer when they have none: it is theirs then.

Settings in `UserData/MelonPreferences.cfg`, section `[TestTrailer]`: `Key` (T; a `Key` left at 0.0.7's N is moved to T
once), `ProbeKey` (F11), `HitchReach` (0.3: how far across, in metres, the ball may be from the coupling for T to hitch, 0.1 to 1; in co-op each player's own, told to the host), `TrailerTools`, `TrailerNights` ("3, 4, 6" – S, M and L), `TrailerRepairKits` ("2, 3, 5"), `LitShader` (false: the box wears a plain copy of the car body's material; true: Unity's URP Lit).

## History

- **0.0.55** – [`docs/specs/54-reach-and-turning-over.md`](docs/specs/54-reach-and-turning-over.md): the hitch's reach
  across is a setting, `HitchReach` (0.3 m by default, 0.1 to 1 m; 0.0.54 had 0.2 fixed); a hitched trailer comes off only when the car or the
  trailer lies on its side or roof, not when either is pitched steeply.
  [`docs/specs/55-out-of-the-hill.md`](docs/specs/55-out-of-the-hill.md): a trailer under the terrain or inside a rock
  is put onto the ground on top; such a place is never kept to go back to; a righting place where the wheels' own rays
  find ground far lower (an edge) is refused.
  [`docs/specs/56-tools-row-start.md`](docs/specs/56-tools-row-start.md): with every tool slot empty, the stick on the
  tools screen starts on the first icon of the row (the game chose none), so the chains, the jerry can and the
  trailer's tools can be reached.
  [`docs/specs/57-no-unhitch-right-after-hitch.md`](docs/specs/57-no-unhitch-right-after-hitch.md): T within 1.5 s of
  hitching keeps the trailer hitched (the press after the one that hitched it).
  [`docs/specs/58-chinese.md`](docs/specs/58-chinese.md): the lines on the screen and the settings' comments in
  Simplified Chinese while the game is (our first draft, the translator's sheet «Overland Trailers»).
  [`docs/specs/59-cliff-falls.md`](docs/specs/59-cliff-falls.md): off a cliff a trailer lands below instead of coming
  back on top, is never put back into a car, and stays on a car nosing past vertical or hanging on its winch (the owner's
  Latest (109).log). Played by the owner alone (Latest (109).log, Latest (112).log) and in co-op (13 December 2026):
  the cliff, the winch, T after hitching, the 0.3 m reach and the empty tools row as above; not played: another
  `HitchReach`, a trailer inside a hill (55), Chinese (58), a car nosing off a cliff with the trailer staying on.
- **0.0.54** – [`docs/specs/52-copies-ride.md`](docs/specs/52-copies-ride.md) and
  [`docs/specs/53-author-parts.md`](docs/specs/53-author-parts.md): in co-op the wheels of the trailers a guest sees go
  up and down; the author's new parts on M and L: the awning's bag, reflectors, windows and hatches, L's rear. Played by
  the owner and friends in co-op (logs of 11 December 2026).
- **0.0.53** – [`docs/specs/51-left-block.md`](docs/specs/51-left-block.md): the small trailer's left rear box, black
  before, takes the trailer's colour. Not played yet.
- **0.0.52** – [`docs/specs/50-co-op-looks-and-fine-snow.md`](docs/specs/50-co-op-looks-and-fine-snow.md): in co-op the
  other players see your trailer's livery, and a guest's hitched trailer unfolds at a camp; the snow and the dirt on the
  trailers are as fine as on the car. Not played yet.
- **0.0.51** – the trailer's campfire and repair kit can be chosen with the stick beside other mods' icons (RealFuel,
  TireShop), which it went past. Not played yet.
- **0.0.50** – [`docs/specs/49-supplies-and-snow.md`](docs/specs/49-supplies-and-snow.md): campfires and repair kits out
  of the trailer, more of them in a bigger one; snow and rain on a parked trailer, its wheels and spare. Not played yet.
- **0.0.49** – placing a camp with a trailer by: where no camp can be put only the campfire's circle is red, the ground
  tent's place the trailer stands for no longer comes back.
- **0.0.48** – [`docs/specs/48-no-falling-through.md`](docs/specs/48-no-falling-through.md): a parked trailer's body meets
  the ground, so it neither goes over its axle nor sinks through the terrain, and one found under it is put back; the
  handbrake takes hold gently of a rolling trailer; the awning without stripes, the roof 20 cm higher; hitched while
  unfolded it stays unfolded. Not played yet.
- **0.0.47** – [`docs/specs/47-mudflaps.md`](docs/specs/47-mudflaps.md): the car's own mud flaps, as fitted at the
  mechanic, hang behind the trailer's wheels and swing; the author's fixed plates are out of the bodies. Not played yet.
- **0.0.46** – [`docs/specs/46-unfolding.md`](docs/specs/46-unfolding.md): the M and L trailers unfold on the S tent's key
  – the roof goes up on its canvas, an awning comes out on two legs – and all three have a kitchen that slides out. Not
  played yet.
- **0.0.45** – [`docs/specs/45-any-car.md`](docs/specs/45-any-car.md): a tow bar moved away from the car's rear by a
  cosmetics mod is no longer the hitch; the trailer's colour and dirt never come from a cosmetic; the car's own spare on
  the seven cars that name it differently; a «car check» line in the log at each hitching. Not played yet.
- **0.0.44** – [`docs/specs/44-spare-untied.md`](docs/specs/44-spare-untied.md): the trailer's spare wheel always stands
  upright on its back; it took its turn and size from the car's own spare, so a mod that lays that one in the bed laid
  the trailer's down too. Not played yet.
- **0.0.43** – [`docs/specs/43-joint-handbrake.md`](docs/specs/43-joint-handbrake.md): parked, the handbrake is a joint
  of the physics engine – the trailer stands within about 2 cm and slides only past its tyres' grip (0.0.42's soft springs
  let it go 0.5–1.5 m down a side slope without a wheel sliding); `JointHandbrake = false` in the preferences brings the
  springs back. Not played yet.
- **0.0.42** – [`docs/specs/42-calm-after-unhitch.md`](docs/specs/42-calm-after-unhitch.md): unhitched, the trailer no
  longer rocks for 8–9 s – for its first 3 s parked a drag against its motion, fading out, none on a rope or above
  1.5 m/s; the settling line also says its speed at the unhitch, its pitch and roll, and each contact's grip, stick
  offset and load. Not played yet.
- **0.0.41** – [`docs/specs/41-settling.md`](docs/specs/41-settling.md): on the owner's Overland Trailers 0.0.40, how a
  parked trailer settles is in the log – for 60 s after parking and 30 s after a wake or the probe key, every 2 s its path,
  net move, turns back and which wheel, the jockey wheel or a stand slid – to find the trailer that shakes in place after
  the unhitch. Not played yet.
- **0.0.40** – the owner's build: Overland Trailers, the roof tent on the S trailer (`Camp/`, its key «[»). Played by the
  owner (logs of 8 December 2026).
- **0.0.39** – the owner's build: the trailers' liveries, from the catalogue shared with TrailerLiveries
  (`src/TrailerLiveries`).
- **0.0.38** – [`docs/specs/40-map-icon-size.md`](docs/specs/40-map-icon-size.md): the map icon is as big on the screen
  as the game's icons beside it, measured from their round backgrounds (it was some 2.5 times as big, at the map icon
  prefab's own size). Not played yet.
- **0.0.37** – [`docs/specs/39-first-build.md`](docs/specs/39-first-build.md): on the December 2026 beta the first
  trailer of the run froze the game for 8.5 s and the first-step watchdog, counting from the start of the build, took it
  off; it counts from the build's end now (1.5 s and 30 frames), and the build's steps are timed in one line for the first
  build of the run and any of 250 ms or more. Not played yet.
- **0.0.36** – on the December 2026 beta the see-through patch of 0.0.35 named two members the beta's
  GlobalCapsuleMask no longer has (playerPos, capsuleRadius) and would have failed from inside the game's Update every
  frame: the patch is put only where the game has them, its work in a method of its own that fails once. Not played yet.
- **0.0.35** – [`docs/specs/38-see-through.md`](docs/specs/38-see-through.md): the game's see-through for trees covers a
  hitched trailer too (its capsule stretched over the trailer's body, at most 8 m wide). Not played yet.
- **0.0.34** – [`docs/specs/37-perf-line.md`](docs/specs/37-perf-line.md): every 10 s a frame-rate line (fps, 1 % low,
  frame times, the mod's own cost a frame and a physics step, the trailers here, solo/host/guest); `tools/log_check.py`
  compares the windows with a trailer against those without. Not played yet.
- **0.0.33** – [`docs/specs/36-winch-pull-through.md`](docs/specs/36-winch-pull-through.md): a trailer stuck on a tense
  rope for 2 s gets, over 2 s, the winch's whole pull (up to 32 kN) instead of its mass's share; back to the share once it
  goes. Not played yet.
- **0.0.32** – [`docs/specs/35-jump-guard.md`](docs/specs/35-jump-guard.md), from the run of 0.0.31: the winch's
  rope-end body never collides with a trailer from the moment it is put at a static point; a parked trailer that jumps
  more than 50 m in a frame is put back where it stood settled, never taken away for it. Not played yet.
- **0.0.31** – [`docs/specs/34-jockey-stance.md`](docs/specs/34-jockey-stance.md), from the run of 0.0.30: after a rope,
  a put-back or a push the jockey wheel's leg holds the coupling at the ball's height over the ground (not level to the
  horizon, which lifted it 0.6 m on a slope); a push counts from 2 m, not in the first 5 s after parking. Not played yet.
- **0.0.30** – [`docs/specs/33-jockey-level-anti-roll.md`](docs/specs/33-jockey-level-anti-roll.md), from the run of 0.0.29:
  the jockey wheel's leg 0.3–1.3 m and set level to the horizon after a rope, a put-back or a push (the drawbar no longer
  lies on the ground); an anti-roll link across the light trailer's axle (S as stiff again in roll, its bounce as soft).
  Not played yet.
- **0.0.29** – [`docs/specs/32-stranded-not-removed.md`](docs/specs/32-stranded-not-removed.md), from four logs of
  1 December: a trailer with no wheel down is let go of or taken away only when it falls (on its belly on a rock it stays);
  turned over with no free place to stand it stays lying, tried again every 5 s (three in a row, then 60 s), no longer
  removed. Not played yet.
- **0.0.28** – [`docs/specs/31-hitch-height-by-pitch.md`](docs/specs/31-hitch-height-by-pitch.md), from the run of 0.0.27: a
  parked trailer hitches with the car's ball up to its drawbar's 12° in height from the coupling (S 0.60 m, M 0.76, L 0.91;
  was 0.25 m for all), 0.2 m across as before; the gap closes over 0.5 s per 0.25 m. Not played yet.
- **0.0.27** – [`docs/specs/30-winch-dummy-apart.md`](docs/specs/30-winch-dummy-apart.md), from the run of 0.0.26: the
  game's rope-end body no longer collides with the trailer it sits in, nor counts as ground or in the way; the rope's force
  on the trailer at most the winch's ceiling × the share. Not played yet.
- **0.0.26** – [`docs/specs/29-winch-rope-follows.md`](docs/specs/29-winch-rope-follows.md), from the run of 0.0.25: the
  drawn rope's end follows the trailer's point (the game's dummy anchor body moved with it, on every machine); on a rope the
  stands stay up, the jockey wheel rolls and the handbrake is off. Not played yet.
- **0.0.25** – [`docs/specs/28-trailer-winch-points.md`](docs/specs/28-trailer-winch-points.md): the trailer's own winch
  points, as a wreck's – on the drawbar and at the middle of the frame's back; a rope on one pulls the trailer (the host
  applies the game's pull scaled to the trailer's mass, the anchor follows the trailer, the handbrake off meanwhile); the
  towing car's rear point stays on its bumper. Not played yet.
- **0.0.24** – [`docs/specs/27-log-every-5s.md`](docs/specs/27-log-every-5s.md): the telemetry line and a guest's line about
  its own car every 5 s while driving (was every second), each covering the time since the last; the winch's rear point
  left alone once the car is destroyed. Not played yet.
- **0.0.23** – [`docs/specs/25-light-springs.md`](docs/specs/25-light-springs.md), from the playtest of 0.0.22: a light
  trailer rides softer – the springs 1.0 Hz at 180 kg a wheel and under (1.2 at 300 kg and over, as before), the bump
  stop's ramp from +0.06 m, the travel grown by the extra sag; S 400 kg (was 350); M and L unchanged.
  [`docs/specs/26-playtest-0022.md`](docs/specs/26-playtest-0022.md): the telemetry line every 30 s while standing still;
  a new trailer with the car leaning up to 40° (was 20°) and rolled up to 25° to it (was 20°); the map icon as big as a
  cabin's icon, which follows the zoom. Not played yet.
- **0.0.22** – [`docs/specs/24-winch-fixes.md`](docs/specs/24-winch-fixes.md), from the playtest of 0.0.21: the Rear point
  put back at every end of hitching (one registry, the rig's own Park and Destroy, a sweep every frame); the car's own
  winch starts at its own rear (the point at the trailer's tail only for another car's winch in reach); a turned-over
  trailer put back on a free place (the ground under every wheel, nothing in the way), else removed with its line; no
  Parked.cfg line for a trailer that is not there; no hitching while a trailer is held still. Not played yet.
- **0.0.21** – [`docs/specs/23-winch.md`](docs/specs/23-winch.md): a winch hooked to a towing car's rear pulls the
  trailer's rear – the car's Rear winch point moved to the trailer's rear while hitched (put back exactly after), the
  game's rope force (`VehicleWinchSystem.ApplyAlongRope`) redirected to the trailer's body there; a probe of every winch
  attach and of the rope's arguments once a second. Not played yet.
- **0.0.20** – the test kit (`tests/TestTrailer.Tests`, `tools/check.py`, `tools/log_check.py`,
  [`docs/test-plan.md`](docs/test-plan.md)) and what it found: a keep waiting for the area's name is dropped with its
  world (never written in the next one); the reverse lamp lights when the car's light reads nothing (shader value, flags,
  gear; held 0.3 s); a hitched tandem's stick gains scaled as the parked system's (within c·dt/m 0.5); area placeholders
  matched whole; a second backup in one second gets a suffix. Not played yet.
- **0.0.19** – [`docs/specs/22-portals.md`](docs/specs/22-portals.md): a hitched trailer travels through a portal with the
  car (put behind the new car in the new area, as after a fast travel), a parked one stays in its area; Parked.cfg keyed by
  the game's own area name (it was 'FusionLevelLoader' for every area; old lines adopted into the first area after
  loading). Not played yet.
- **0.0.18** – [`docs/specs/21-wheel-tracks.md`](docs/specs/21-wheel-tracks.md): wheel tracks in mud and snow – each trailer
  wheel carries a copy of the car's own wheel trax object (MicroSplat Trax), at its contact while it rolls on the ground;
  a probe of the car's trax object and the TraxManager in the log. Not played yet.
- **0.0.17** – [`docs/specs/20-playtest-0016.md`](docs/specs/20-playtest-0016.md), from the playtest of 0.0.16
  (`Latest (67).log`): calmer on bumps (the overrun brake only on a sustained push, never with a wheel in the air or at
  its stop; shocks with rebound twice compression; an absorbing bump stop); the spares copied from the car's own rear
  spare; the map icon as big on the screen as the game's, on each owner's player colour, every player's parked trailer on
  the map; the walls' colour applied once. Not played yet.
- **0.0.16** – [`docs/specs/19-car-units.md`](docs/specs/19-car-units.md): the trailer's meshes that wear the car material
  drawn in the car's own units (0.01-unit meshes scaled 100, the body's origin at ground + 0.12 m as a car's), so the car
  shader's dirt grows up the trailer's walls by height as on the car; the damage layout and the trailer's own _Damage in
  the log. Not played yet.
- **0.0.15** – [`docs/specs/18-dirt-layer.md`](docs/specs/18-dirt-layer.md): the models baked as OTHM v5, one UV atlas of the
  whole body (as a car's) and a baked ambient-occlusion map on it as each part's `_AO_Texture`, so the car's dirt gathers
  on the trailer where it would on a car. Not played yet.
- **0.0.14** – [`docs/specs/17-overrun-brake.md`](docs/specs/17-overrun-brake.md): an overrun brake on every size, moderate
  (on when the trailer pushes the car with more than 0.08 of its own weight, off under 0.04, up to 60 % of the push,
  faded over 0.2 s, shared over all wheels, scaled down toward standstill so it never locks, off in reverse and while
  re-hitching). Not played yet.
- **0.0.13** – [`docs/specs/16-playtest-0012.md`](docs/specs/16-playtest-0012.md), from the playtest of 0.0.12
  (`Latest (66).log`): tail lamps calibrated to the car's with its own halo (no red lights; braking only a little brighter);
  righting onto the found ground and a stuck trailer hitchable; the car shader's paint and glass masks, so dirt and damage
  show; telescopic stands reaching 1.0 m; the map icon scaling with the map's zoom on the game's beige; a hitched
  trailer following the car through a fast travel, a teleport or a recover. Not played yet.
- **0.0.12** – [`docs/specs/15-playtest-fixes.md`](docs/specs/15-playtest-fixes.md), from the playtest of 0.0.11
  (`Latest (64).log`): the drawbar one swept piece; no more sliding sideways (the jockey wheel grips, the wheels' stick
  springs from the effective mass) and a «standing:» line proving it; the car's dirt, wet and damage on the trailer;
  «Trailer parked: T – hitch, Ctrl+T twice – remove» on parking and once per approach; the owner's icon on the map. Not played yet.
- **0.0.11** – M's left wall painted as the right one, its wheel wells closed; the lamps' names right in all three models.
  Not played yet.
- **0.0.10** – [`docs/specs/14-three-models.md`](docs/specs/14-three-models.md): S, M and L are the author's three models
  (`Trailer_Min_V1`, `Med`, `Max`), cleaned; their spare wheels are the car's own wheel too. Not played yet.
- **0.0.9** – [`docs/specs/13-t-lamps-park-coop.md`](docs/specs/13-t-lamps-park-coop.md), its co-op part: one trailer per
  player, the host's physics only, the guests drawing the host's list; the room property `trailer`; a guest's own
  car's corrections counted while it tows. Not played yet.
- **0.0.8** – [`docs/specs/13-t-lamps-park-coop.md`](docs/specs/13-t-lamps-park-coop.md), its 0.0.8 part: the game's
  saves copied at each start; T, Shift+T, Ctrl+T instead of N; tail, brake and reverse lamps following the car's; park
  and hitch again (a jockey wheel, the handbrake, sleep; any car); a parked trailer on the map and kept between sessions
  in `Parked.cfg`. Not played yet.
- **0.0.7** – [`docs/specs/12-one-wheel-set.md`](docs/specs/12-one-wheel-set.md): one 0.40 m wheel on every car (the car's
  own rim and tyre scaled to it), the trailer at the same height behind every car; the Z drawbar takes the ball's
  height, and a 0.10 m (4") lift when it would step more than 0.40 m. Played on 24 November 2026 (38 min, M on the
  Protector, Brick, BlastWagon, Mammoth – lifted – and Rust Ox, S and L on the Brick; no errors).
- **0.0.6** – [`docs/specs/11-first-model.md`](docs/specs/11-first-model.md): M is the author's first model (`Trailer
  V1.fbx`, baked by `tools/bake_model.py`: its own wheels, axle, springs, chassis, coupler and jockey wheel dropped) on
  our frame, the car's wheels in its arches. Played with 0.0.7's wheels.
- **0.0.5** – [`docs/specs/10-roll-and-frame.md`](docs/specs/10-roll-and-frame.md): each size's weight packed low
  (the centre of mass at the floor + 0.2 of the box's height, S 0.15; the mass unchanged), springs 1.2 Hz (were 1.7), a
  soft roll stop at the coupling past ±25° against the car, the frame's rails as long as the flat bottom (square ends), a collider
  with the body's chamfers, L's tandem spaced by the car's wheel (no overlap on the Mammoth). Not played yet.
- **0.0.4** – stage 4 ([`docs/specs/04-axle-and-z-drawbar.md`](docs/specs/04-axle-and-z-drawbar.md)): the body on its
  axle on leaf springs (the floor and the centre of mass down by 0.10–0.31 m), a Z drawbar, a bump stop, the wheels drawn
  straight (no figure eight). Played (`Latest (59).log`): the Z and the wheels good; M on the Mammoth turned over on a
  side slope at about 38° («сильно валкий»), and the rails stuck out under the chamfers.
- **0.0.3** – stage 3: the car's own wheels and grip, stick-slip, the trailer drawn from the drawn car, the box no
  longer meeting the ground, roll free at the hitch, a soft yaw stop, L lower and wider, longer rays at hitching.
  Played on 24 November 2026 («очень хорошо, трейлер ведёт себя сильно лучше»): calm on the Protector; on the Mammoth
  the L, its floor at 1.1 m, turned over twice on slopes, and the wheels wobbled in a figure eight.
- **0.0.2** – stage 2, the first towed body (the core of the earlier Trailer Lab prototype with its wheels stepped in
  Fusion's step). Played on the Mammoth and a Protector: it drives and its wheels find the ground; it crept sideways on
  slopes, jerked while driving, its long box caught bumps, and two tight turns ended in a jackknife.
- **0.0.1** – stages 0 and 1: the probe (physics stepped by Fusion's add-on, `SimulateAlways`, 50 ticks a second) and the
  box drawn at the hitch without physics.

## Building

The mod is built against the game's interop assemblies, which MelonLoader generates on the player's machine and which
stay out of git:

1. Copy `Over the hill/MelonLoader/Il2CppAssemblies` into `ref/Il2CppAssemblies` in this repository.
2. `dotnet build src/TestTrailer -c Release`
3. Put `src/TestTrailer/bin/Release/net6.0/TestTrailer.dll` into the game's `Mods` folder (MelonLoader 0.7.3).
4. Before a playtest: `python3 tools/check.py` (the build, `dotnet test`, versions, dashes, models, embedded files and
   bincheck against both game builds in `ref/` – [`docs/test-plan.md`](docs/test-plan.md)).

Rules the code keeps, each learned in the game: the Harmony prefix on `VehicleBase.Spawned` skips the world's wrecks
first; no native hooks and no data of its own on Fusion's network path (a mod's data between players goes through the
Photon room's custom properties); every Unity call the game itself never makes is guarded.
