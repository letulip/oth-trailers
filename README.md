# Over the Hill trailers – TestTrailer, a box on wheels behind the car

Trailers for the game Over the Hill, built as a MelonLoader mod. This repository starts with a test bench: a plain box
on wheels in three sizes behind any car, with numbers in the log, to learn how a trailer behaves in the game's physics
before real trailers are built. Not a mod for players yet and not on Nexus.

The spec, the game's facts it rests on and the stages, each played before the next: [`docs/test-trailer.md`](docs/test-trailer.md).
What comes next, in order: [`docs/specs/`](docs/specs/README.md).

## What it does (0.0.18)

- **T** puts a trailer behind the car you drive, alone or in co-op, only with the car
  standing, upright and with room behind it. **T** again with the car standing unhitches it and parks it where it
  stands; backing up until the car's hitch is within 0.2 m of the coupling (and 0.25 m in height), under 1 m/s, shows
  «T – hitch», and **T** hitches it again – any car may. **Shift+T** the next size, rebuilt in place (hitched or
  parked). **Ctrl+T** removes your trailer (asked twice within 3 s). **F11** writes the probe into the log again. The
  keys work only while driving (the game binds T only in its UI map). One trailer per player.
- **Backups first:** at each game start, before any world loads, every save folder the game uses
  (`Documents\My Games\over the hill\Saves`, OneDrive's, `AppData\LocalLow\Funselektor\over the hill\Steam\<id>\Saves`)
  is copied as it is into `UserData/TestTrailer/Backups/<date time>/` (no new copy when nothing changed), the last 5
  kept and the oldest one at least 7 days older than the newest. The mod never reads or writes the
  game's save; the log's «backups:» line says what was copied where.
- **Tail lamps:** tail, brake and reverse lamps follow the towing car's own (its `LightsController`'s rear, braking and
  reverse lights, read every frame): glowing lenses (M wears the author's red lenses, S and L small lamp boxes on the
  frame's rear ends, every size white reverse boxes beside them) and a small red light and a white spot each side.
  Parked, they are off.
- **Parked:** a body of its own with no car – on a jockey wheel under the coupling (held at the height it had on the
  ball), its wheels braked, asleep when still; the car's collisions with it come back once the car no longer overlaps
  it. When the game moves the car (a recover, a reset, a portal), the car goes, or the towing goes wrong (overload,
  jackknife, turned over), a hitched trailer is parked where it stands instead of removed – put back on its wheels first
  if it lies on its side. Where no ground answers under its wheels (not loaded yet), it is held still until it does.
- **On the map:** a parked trailer gets an icon of the game's own kind with the label «Trailer M» – drawn only once the
  map's own world-to-map transform has been checked against the game's pin for your car (otherwise none, and the log
  says why).
- **Kept between sessions:** parked trailers are kept in `UserData/TestTrailer/Parked.cfg` (profile, map, size, place;
  never in the game's save), written whole to a temporary file and moved over, the previous file kept as `.1`…`.5`.
  Loading a world with that profile and map, once your car stands, the trailer is built where it was (moved aside up to
  2 m if something stands there). A hitched trailer is not kept.
- **Sizes:** the author's three models: S 2.7 m long and 350 kg, M 3.3 m and 800 kg, L 5.1 m and 1400 kg on a tandem axle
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
once), `ProbeKey` (F11), `LitShader` (false: the box wears a plain copy of the car body's material; true: Unity's URP Lit).

## History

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

Rules the code keeps, each learned in the game: the Harmony prefix on `VehicleBase.Spawned` skips the world's wrecks
first; no native hooks and no data of its own on Fusion's network path (a mod's data between players goes through the
Photon room's custom properties); every Unity call the game itself never makes is guarded.
