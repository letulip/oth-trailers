# Test Trailer – a box on wheels behind any car, to learn how a trailer behaves

The spec of a test mod, asked for by the owner on 22 November 2026 together with another modder who builds trailers
for the game. Their first try failed four ways: the trailer fell through the ground, spun "like a fan", held the car
like an anchor, and rolled the car over in every turn at any speed. This mod is a test bench, not the trailer players
get: a plain box on wheels in three sizes, switched in the game, with numbers in the log, to find a setup the game's
physics carries – then the real trailers (the owner's pictures: a box trailer like the Pike 1902, a folding camper like
the Wilde Adventurer, a hard shell with a pop-top like the Decamp Cross X5, the Sasquatch XC) are built on it.

One branch (`feat/test-trailer`), stage by stage, each stage played by the owner before the next one starts. Nothing
here is checked in the game yet.

## 1. What the game gives

Read offline from the game of 13 November 2026 (`decomp/`, `game/probe/`), with what still has to be read in the game
marked so.

**Every car has a hitch point with coordinates.** The "tow bar" the first try looked for is only a cosmetic mesh
(`Parts/<Car>_CosmeticParts/Visual/Rear_Bumper/TowBar`, an upgrade, off by default, its LODs under it): no transform at
the ball. But every car carries the winch's rear attach point, a transform with a sphere collider:
`Winch/WinchAttachPoints/Rear`. In car space, from the prefabs in `game/probe/`:

| Car | Rear point (x, y, z) m | Car | Rear point (x, y, z) m |
|---|---|---|---|
| Protector | 0, 0.486, −1.870 | Brick | 0, 0.508, −1.768 |
| Tinny | 0, 0.410, −1.694 | DingDing | 0, 0.619, −1.840 |
| Wombat | 0, 0.559, −1.962 | Burro | 0, 0.715, −2.976 |
| Mammoth | 0, 0.935, −2.238 | BlastWagon | 0, 0.688, −2.783 |
| Cumbre | 0, 0.559, −2.776 | Marshal | 0, 0.731, −2.050 |
| Boar | 0, 0.577, −2.024 | Bull | 0, 0.533, −1.930 |
| GrandWoodman | 0, 0.434, −2.579 | Woodman | 0, 0.410, −2.583 |
| Lynx | 0, 0.549, −1.518 | Polyana | 0, 0.537, −1.705 |
| Roamer | 0, 0.531, −2.588 | RustOx | 0, 0.431, −2.460 |
| Timberbox | 0, 0.681, −2.383 | TrailBurner | 0, 0.559, −2.300 |
| Trailrat | 0, 0.512, −1.990 | Grizzly | 0, −0.021, −1.351 (look) |

The hitch is that point, moved back by the tow bar's reach when the tow bar is fitted (its mesh's bounds, read offline
in stage 1). The long cars of the other mods move this point with their body (to check per car in stage 1).

**The car's body.** The car's root has the `Rigidbody` (the Protector: 1600 kg, centre of mass at (0, 0.45, −0.03), a
`CoM` node), the `NetworkObject`, Vehicle Physics Pro's `VPVehicleController`. The class sets the mass (the Wagon class
2000 kg). VPP re-applies the inertia every step (`Inertia.DoUpdate`, game-engine.md). The hitch points sit near the
centre of mass's height (0.41–0.73 m against 0.45 m): a horizontal pull there tilts the car little – a trailer that rolls
the car over in a turn is held too stiffly, not hitched too high (section 3).

**Joints on the car work in this game.** The game hangs its own rigid bodies on the car with `ConfigurableJoint`s: the
camping lantern, the pan, the whip lights (`dump_Car_Protector(Clone).txt`). A jointed body behind the car is the
game's own way, not a foreign one.

**The winch is not a joint.** `VehicleWinchSystem` pulls cars and movable objects with its own rope solver in
`FixedUpdateNetwork` (`ApplyAlongRope`, `InverseMassAlong`, the tension stored): a rope, slack or taut, not a rigid
hitch. It shows two things: the game moves bodies in Fusion's network step, and a car can be pulled by a body that is
not a car. Its code is the model for the safety limits below, not for the hitch.

**The step.** Fusion runs at 50 ticks a second (NetDiag: `tick 50/s`); physics is stepped by Fusion's physics add-on
(`Il2CppFusion.Addons.Physics`, a `ClientPhysicsSimulation` mode). Which mode the game uses, and whether a client's game
steps physics at all, is read in stage 0. Every body in the scene, the mod's included, is stepped with the cars.

**Who runs the car.** The host runs every car's physics, the clients' too (`VehicleBase.FixedUpdateNetwork` with the
player's input, game-engine.md, Multiplayer). So a trailer that pulls on a car must pull on the host's copy of it.

**No networked objects of a mod's own.** Fusion spawns only prefabs in its table, built with the game: a mod cannot
spawn a networked trailer. The trailer is a plain Unity object each game makes for itself, and what has to be shared
(which car tows which size) goes through the Photon room's custom properties – never a hook or Fusion's reliable data
(game-engine.md, Multiplayer: UnfoldingTent 0.2.0 crashed the game that way, 20.11.2026).

## 2. The four failures and what each one was

From the symptoms; the first try's code would confirm them (worth a look if the other modder shares it).

| Symptom | Usual cause in Unity's physics | The bench's rule |
|---|---|---|
| Falls through the ground | colliders on a layer that does not collide with the terrain, or created inside it; wheel colliders with no suspension room; a body made when physics is stepped by script and never stepped | the car's own layer (Car, 7, which meets the terrain), made above the ground at a raycast height, its wheels' rest within their travel |
| Spins like a fan | the trailer's colliders inside the car's (the drawbar in the bumper): the solver pushes them apart every step; or the joint's anchors apart at its creation (auto-configured anchor), snapped together at once; or an inertia tensor from a thin collider | collisions between the trailer and its car ignored pair by pair; anchors set by hand and the trailer placed so they meet before the joint is made; the inertia set from the box's size; `maxDepenetrationVelocity` low |
| An anchor: the car does not move | a body on the joint that is kinematic or frozen (infinite mass), a body or drawbar dragging on the ground, braked wheels, or a mass far above the car's | always dynamic, nothing but the wheels under the floor, `brakeTorque` 0 and `motorTorque` a hair above 0 so the wheels roll, the mass 20–90 % of the car's |
| The car rolls over in every turn | angular axes locked (a fixed joint or locked angles): the trailer's turn and roll are forced into the car | a ball joint: positions locked, the three angles free within limits (jackknife ±90°, pitch ±30°, roll ±25°) |

## 3. The trailer

**Sizes**, switched by a key, from the owner's pictures:

| Preset | Body L × W × H | Axles | Mass | Like |
|---|---|---|---|---|
| S | 2.4 × 1.4 × 0.9 m | 1 | 400 kg | a small box trailer |
| M | 3.6 × 1.8 × 1.6 m | 1 | 800 kg | the Pike 1902, the Sasquatch XC |
| L | 4.6 × 2.0 × 2.2 m | 2 (tandem) | 1400 kg | the Decamp Cross X5, the Wilde Adventurer |

The drawbar is 1.2 m (S) to 1.5 m (L) from the body's front to the coupling. The axle (the tandem's middle) at 58 % of
the body's length from its front, so 8–12 % of the mass rests on the hitch (tongue weight): a trailer with its mass
behind the axle sways and lifts the car's rear.

**Body.** One `Rigidbody` on the car's layer: the preset's mass, centre of mass set by hand low (a third of the body's
height over the floor) and ahead of the axle by the tongue weight's share; inertia tensor from the box's size
(`m/12·(h²+l²)` and so on), set by hand; interpolation on; `solverIterations` 12, `solverVelocityIterations` 4;
`maxDepenetrationVelocity` 1 m/s; `maxAngularVelocity` 7. Collider: one box for the body, its floor 0.45 m over the
ground (nothing drags), the drawbar without a collider. `Physics.IgnoreCollision` with every collider of its car.

**Wheels.** Unity's `WheelCollider`, two or four, radius 0.35 m (S) to 0.4 m (L), 25 kg each; suspension travel 0.2 m;
spring = load per wheel / (half the travel) (M: 800·9.81/2/0.1 ≈ 39 000 N/m), damper for a damping ratio of 0.4;
target 0.5; `brakeTorque` 0, `motorTorque` 1e-4 (a wheel with no torque at all locks up in PhysX's sleep);
sideways friction the stock curve (this keeps the trailer behind the car), forward friction stiffness 0.5;
`ConfigureVehicleSubsteps(5, 12, 15)` on the first wheel. If the wheel colliders misbehave in the game's step (stage 2
says), the fallback is the bench's own raycast wheels: a spring and a damper per wheel and a sideways friction impulse,
the way VPP's are built.

**Hitch.** A `ConfigurableJoint` on the trailer: `connectedBody` the car's rigid body; `anchor` the coupling in the
trailer's space, `autoConfigureConnectedAnchor` off and `connectedAnchor` the hitch point in the car's space; x, y, z
motion locked; angular x (pitch) limited ±30°, y (yaw) ±90°, z (roll) ±25°, the limits soft (a spring and a bounce of
0); `projectionMode` position and rotation (0.05 m, 5°) so the coupling never drifts apart; `enableCollision` off;
`connectedMassScale` so the car counts at most four times the trailer in the solver (a heavy car and a light trailer
jitter otherwise); no break force – the bench's own safety detaches instead.

**Making it.** Only with the car standing still and upright, behind the car on the ground: the yaw the car's, each
wheel's contact found by a raycast down, the body set so the coupling sits exactly on the hitch point, then the joint.
When there is no room (the camp's overlap check, as UnfoldingTent's), it says so on the screen and makes nothing.

**Safety.** It detaches itself, with a line on the screen and in the log, when the joint's force passes 8 times the
trailer's weight for half a second, the jackknife passes 100°, the trailer turns over (more than 60° off upright) or the
car does, or the trailer falls more than 2 m below its car – the four failures above end there instead of in a spin.

## 4. Controls and numbers

- `N`: hitch a trailer, or drop it; `Shift+N`: the next size (S → M → L); while driving only, the car standing to
  hitch. N is bound to nothing in the game's input actions (read from the public beta's cars bundle on 19.11.2026: the
  free letters were B, J, N, U, X; T is the game's, J Paired Planks', U the tent's) – checked again in stage 0.
  From 0.0.8 the key is `T` («это трейлер»): the cars bundle of 13 November 2026 binds T only in the UI map
  (`UI/ModsSort`), free while driving; `Shift+T` the next size, `Ctrl+T` removes the trailer (section 13).
- On the screen, a line under the car's HUD: the size, the hitch force in kN, the angle between car and trailer, the
  trailer's roll, each wheel on the ground or not.
- In the log every second while towing, and at every event: speed, the car's roll and pitch, the trailer's yaw, roll and
  sway (the yaw's swing over the last second), the hitch force, the wheels' contacts, frame cost. A run's summary when it
  ends: the largest of each.

## 5. Stages

0. **The probe** (one solo session and one co-op, no trailer). Log: the physics add-on's `ClientPhysicsSimulation`,
   `Physics.simulationMode`, the fixed step, Fusion's tick; on the player's car its rigid body (mass, centre of mass,
   inertia, interpolation, solver iterations, layer) and the rear point's world position; the layer matrix's row for
   the car's layer; on a client, whether its own car's rigid body is kinematic and whether the game's whip lights swing
   (a client that steps physics). The keys (N, Shift+N) still free in the game's input actions. Answers: can a client's game run
   a trailer at all, and on whose physics.
1. **The box at the hitch, no physics.** The trailer drawn where it would hang, carried as the car's child, each size on
   each car: offline pictures of all 22 cars and the long ones, then in the game. Checks the hitch point per car (the tow
   bar's reach, the long cars), the wheels' height, the look.
2. **The trailer, solo.** The body, the wheels, the joint, the safety, the keys, the numbers. The owner drives each
   size: straight at 30 and 60 km/h, a slalom, a 90° turn at 20 and 40 km/h, a steep climb and descent, an off-camber
   slope, reversing, a jackknife on purpose. Pass: no fall through, no spin, the car drives with each size, no roll-over
   in turns a car alone takes; the log's numbers per case into a table here.
3. **Tuning.** From stage 2's numbers: masses, tongue weight, limits, the wheels' spring and friction, the mass scale,
   the raycast wheels if the wheel colliders failed. Each change one at a time, played.
4. **Co-op.** Which car tows which size goes into the Photon room (`trailer.<player>` = "1|size"), every game makes the
   trailer behind that car. On the host it is the real one: its physics pulls the car, the client's too, since the host
   runs it. On a client by stage 0's answer: the same body if the client steps physics and predicts its car, else a
   follower (the trailer's yaw from the hitch's path, no forces). Played with the host and a client both towing.
5. **After the bench.** The models from the pictures, a trailer bought and kept (a save and the shop are the hard part:
   the game's catalog and save hold cars only, see the long cars' ItemIds), the camping fold-outs like the tent's.

## 6. Where the code comes from

A new mod, `src/TestTrailer/`, adding no car. From UnfoldingTent (`feat/unfolding-tent`), copied, not shared: the cars'
tracking from `VehicleBase.Spawned` with the wreck guard first (`Mod.cs`, `Tents.Track`), the key while driving and the
game's notification (`Pitch.cs`), the overlap check before making it (`Tent.Clear`), the Photon room for co-op
(`Net.cs`), the box and quad builders of `Shape.cs` for the body's mesh. Nothing of the tent's look.

## 7. Stage 0 and 1 build (0.0.1)

`src/TestTrailer`, one DLL, nothing but logs and a drawn box: no rigid body, no collider, no joint, nothing sent, no
Harmony patch but the `VehicleBase.Spawned` prefix that notes the cars (the wreck guard first: a `Broken_Car_*` name,
or a `BrokenCarBehaviour` component on the car). This player's car is the one whose `NetworkObject.InputAuthority` is
`OverlandNetworkRunner.LocalPlayerRef`, looked for three times a second, and not at all while no car is spawned (the
menus). A step that throws is paused for 5 s and logged; after 5 failures it stops for the session.

**Standing only.** The wheels' ground is measured at rest, so the probe and the box want the car below 0.5 m/s (its root
rigid body's velocity, or its moves if that read fails): F11, N and Shift+N on a moving car say "Stop the car …" on the
screen and in the log and do nothing.

**The probe** (lines «Test Trailer probe: …»), for every car of this player once it has been found for 2 s and stands
(after 30 s of waiting it is probed anyway: "never stood still … probed anyway, the wheels' ground may be off"), the
session's part only for a new runner; a car is told apart by its root's pointer and instance id, so a new car at a
reused pointer is probed. All of it again by F11 while driving, standing:

- `physics:` `Physics.simulationMode`, `Time.fixedDeltaTime`, `Physics.defaultSolverIterations`,
  `defaultSolverVelocityIterations` (both Unity calls the game build may have stripped: then "unread"), `Physics.gravity`.
- `Fusion:` the runner (`OverlandNetworkRunner.Instance.NetworkRunner`): `IsServer`, `IsClient`, `IsSinglePlayer`,
  `GameMode`, `Mode`, `TickRate`, `DeltaTime`.
- `Fusion physics add-on:` the `RunnerSimulatePhysics3D` on the runner's object (else any `RunnerSimulatePhysicsBase`
  under it or under `OverlandNetworkRunner`'s): `ClientPhysicsSimulation`, `PhysicsAuthority`, `PhysicsTiming`,
  `SetUnityFixedTimestep`, `DeltaTimeMultiplier`, `enabled`.
- `keys:` every binding of every map of `GameInput.PlayerInputActions.asset` (the player's rebinding first) on
  `<Keyboard>/n`, `/b`, `/x`, `/f11`, with the map and action; "N free" when none has N.
- `body:` the root's `Rigidbody`: mass, centre of mass, inertia tensor and its rotation, interpolation, collision
  detection, solver iterations (position, velocity), max depenetration and angular velocity, kinematic or not; the
  root's layer and its name.
- `Winch/WinchAttachPoints/Rear:` car space and world; `tow bar:` whether `Parts/<X>_CosmeticParts/Visual/Rear_Bumper/TowBar`
  exists and is fitted, and if fitted its drawn bounds in car space and the height at its rear-most end (from LOD0's
  vertices if the mesh is readable, else the bounds' middle – the line says which); `hitch:` the point the box uses and
  which of the two it is.
- `wheel …:` each `VPFunselektor3DRaycastWheelCollider` under `Axles/WheelColliders` (every car's wheel type in the
  prefabs): the drawn wheel's centre (`wheelTransform`) and the collider node's in car space, radius, suspension travel,
  bottom; `ground:` the median of the wheels' bottoms (one drooped wheel does not set it) and the lowest, the car's
  ground in car space.
- `layer … collides with:` and `ignores:` the car layer's row of the collision matrix (`Physics.GetIgnoreLayerCollision`).
- `accessory bodies move (standing): yes/no (N bodies, K kinematic; most moved … mm relative to the car in 1 s, the car
  went … m)`: the active rigid bodies under the car other than its own (lantern, pan, whip lights, shackles), sampled
  every frame for a second after the probe. Then `accessory bodies move while driving: …`, the same for a second, by
  itself the first time the car drives faster than 3 m/s within 3 minutes of the probe (else "not read"). On a client
  "no" while driving means its game does not step physics.

**The box** (lines «Test Trailer: …»): N toggles it on this player's car (or moves it there from a car this player no
longer drives), Shift+N picks the next size (S → M → L) and rebuilds it if shown, only while the game's driving
controls are on and the car stands. A child of the car's root on the car's layer,
mesh built in code (body box, drawbar from the body's front at floor height to the coupling head, 12-sided wheels
beside the body, axle beams), the coupling's tip on the hitch, the wheels' bottoms on the measured ground, the floor
0.45 m over it, the axle (the tandem's middle, its axles 0.9 m apart) at 58 % of the body's length. Each press logs
the size, the coupling and where it came from, the axle(s), the floor's and the coupling's heights over the car's
ground, the body's span, the drawbar's slope over the rod's own run (the drawbar less the 0.2 m coupling head) and
the material (a copy of the car body's with
`_Main_Texture`, `_Livery_Texture`, `_AO_Texture` white, `_Mask_Texture` black, `_BaseColor`/`_Color` grey where the
shader has them; URP Lit when it has none, or with `LitShader = true`). It goes with the car, by N, and when the
active scene changes (not at an additive scene's unload).

**What the owner does, one session** (solo, then if possible as a client in someone's co-op session):

1. Drive any car; stop and press F11 once, then drive off faster than about 10 km/h for a few seconds: the moving read
   of the accessories is taken by itself (F11 works standing only).
2. Standing: N (size S), Shift+N (M), Shift+N (L), look at each from behind and the side (the coupling at the bumper, the wheels
   on the ground, nothing through the car), N to hide it.
3. Do it with the tow bar fitted at the mechanic, and without.
4. Two or three different cars (a short one like the Tinny, a long one like the Burro, one of the long cars of the
   other mods if at hand).
5. Send `MelonLoader/Latest.log`; screenshots of anything that looks wrong.

## 8. Stage 2 build (0.0.2)

What the 0.0.1 probe read in the owner's game (Mammoth, solo, 23 November 2026): `Physics.simulationMode` Script,
fixed step 0.02 s; Fusion 50 ticks a second; `RunnerSimulatePhysics3D` on the runner's object, `ClientPhysicsSimulation`
SimulateAlways, `PhysicsTiming` FixedUpdateNetwork, `SetUnityFixedTimestep` True – the game's physics is stepped by
Fusion's add-on, not by Unity's FixedUpdate. The car: 3200 kg, centre of mass (0, 0.65, −0.05), interpolation None,
Discrete, solver 10/10, layer 7 Car, which collides with Default, Car, Terrain, Objects, BrokenCar, Tree, Rock,
CampableRock, Lobby and the camera and tool layers. The keys probe failed on a null; 0.0.2 names each read on the way
and falls back to the input asset's JSON.

The base is the owner's earlier prototype, Trailer Lab (0.1.x): a rigid body with passive raycast wheels and a ball
joint. Its one recorded run had no wheel find the ground: its wheel mounts were set from the hitch's height, so their
rays (about 0.9 m) ended above the ground about a metre under the hitch, and the trailer hung on the ball and swung
like a pendulum, up to 13.8 kN on the hitch. Its forces were also added in `OnFixedUpdate`, which the game's Fusion-led
step does not follow. 0.0.2 sets the wheels from the ground the car's own wheels stand on, and steps them with Fusion.

**What it does** (N while driving, solo or host):

- **Refuses** (a line on the screen, «Test Trailer: size M not hitched: …» in the log): no car, no runner, a client
  game («Stage 2 is solo/host only for now»), the car moving (0.5 m/s or more) or leaning over 40° (20° until 0.0.23), no ground under a
  wheel, the ground behind too uneven (more than 25° of pitch or 25° of roll to the car), something in the trailer's
  volume (layers Default, Car, BrokenCar, Tree, Rock, CampableRock, Objects; the towing car ignored: «No room for the
  trailer: 'X' (Layer, its top … m over the ground under the trailer)»; Default only from 0.35 m over the ground, so a
  bumpy ground mesh on Default does not count, the others from 0.15 m), no physics add-on to step with. A trailer
  being replaced this frame (Shift+N, or N on another car) is taken out of the physics at once (its box off, its body
  kinematic without collisions) and never counts as in the way.
- **The body:** its own GameObject in the car's scene (not the car's child), on the car's layer. `Rigidbody`: the size's
  mass (S 400, M 800, L 1400 kg), centre of mass a third of the body's height over the floor and ahead of the axle so
  11 % of the mass rests on the ball (logged as Trailer Lab's TonguePercent), inertia from two boxes (body 85 %,
  chassis and wheels 15 %, Trailer Lab's BoxInertia), interpolation None as the car's (in Script mode Unity's
  interpolation is likely ignored, and where it is not it lags the ball), ContinuousSpeculative, solver 12/4,
  maxDepenetrationVelocity 1, maxAngularVelocity 7, damping 0.04/0.12. One `BoxCollider`, the body only (its bottom the
  floor, 0.45 m over the ground); `Physics.IgnoreCollision` with every collider of the towing car once the box and the
  body exist, checked on one pair with `Physics.GetIgnoreCollision` (logged), and set again every 2 s for colliders the
  car gets later (by instance id). No collider on the drawbar or the wheels.
- **The wheels** (Trailer Lab's PassiveWheel): two, four on L, radius 0.35/0.38/0.40 m, beside the body. Three rays each
  (the tread's middle and two shoulders) on Trailer Lab's ground layers (Default, Terrain, Rock, CampableRock, Objects,
  Lobby, DefaultNotOccludingCamera, DefaultAllowingPlacedTools), skipping the trailer and the towing car and loose
  bodies. Travel 0.30 m; spring rate the wheel's load × ω² (ω 10.68 rad/s, 1.7 Hz: 8.6 cm static compression), damper
  1.5 × load × ω, side grip up to 0.75 of the normal force, rolling resistance 1.5 %. Their forces go in once per
  physics step, in Fusion's: the add-on's `OnBeforeSimulate`, dt the add-on's `PhysicsSimulationDeltaTime` (DeltaTime ×
  DeltaTimeMultiplier) if readable, else the runner's `DeltaTime` (logged which). If the car's body is gone in the
  middle of a frame, the step makes the trailer kinematic and removes the joint at once, and the frame detaches it. If it cannot join that
  step, it refuses; if the step never calls in 1.5 s, it detaches – never Unity's FixedUpdate.
- **Placing it:** the coupling exactly on the hitch, the car's yaw; pitched and rolled round the coupling (two passes)
  so each wheel stands at its static compression on the ground its rays find. The joint is made and connected with the
  trailer at the car's own rotation, so its zero angles are the car's pose, and only then is the trailer turned to the
  placed pose (the pitch and roll to the car are logged); the car's velocity at the coupling and
  its spin. At hitching each wheel's ground is logged (collider, layer, hit distance, compression); a wheel with none
  logs every hit of a ray on all layers (name, layer, distance, trigger, body kinematic or dynamic) and nothing is made.
- **The hitch:** with the tow bar fitted, the tow ball estimated from the tow bar's LOD0 bounds as Trailer Lab did
  (their top less 2.5 cm, their rear plus 3.5 cm); else the winch's rear attach point; the line says which. The tow bar
  is never shown by the mod. A `ConfigurableJoint` on the trailer: anchor the coupling, connected anchor the hitch in the
  car's space (set by hand), positions locked. Its axis is up and its secondary axis right, so the joint's X (the twist)
  is the yaw, free; its Y the pitch, ±30°; its Z (along the trailer) the roll, ±35°. Y and Z are soft limits sharing
  Unity's one `angularYZLimitSpring`: set from the pitch (the trailer's inertia round the hitch at 2 Hz, damping ratio
  0.8), which leaves the roll stiffer and more than critically damped (both logged). Projection position and rotation
  (0.05 m, 5°), no collision with the car. `connectedMassScale` is left at 1: Unity scales the connected body's inverse
  mass with it, so the 4:1 idea needs numbers first (stage 3).
- **Detaches** (a line on the screen and «… ended after … – why» in the log): the hitch force over 8 × the trailer's
  weight for 0.5 s; a jackknife over 100°; the trailer or the car over 60° off upright; the trailer's coupling more than
  2 m below the car's hitch; no wheel on the ground for 2 s; the car gone; the active scene changed; a failure in the
  step.
- **Numbers:** «Test Trailer telemetry: …» once a second: the size, car and trailer speed (km/h), the angle between car
  and trailer, the trailer's roll, the car's roll and pitch, the hitch force (kN) and its vertical part (kg), each wheel
  (its ground and layer, compression, vertical force in N, or «air»), the physics steps the wheels ran in that second
  (about 50) and their cost. At the end the run's largest of each and the fewest steps in a second.
- Unity calls the game itself never makes are guarded: `Joint.currentForce` (without it no overload check and no hitch
  numbers, said once), `Physics.IgnoreCollision` and `Physics.GetIgnoreCollision`, `Joint.enablePreprocessing` (a
  failure is in the hitching lines). A failing telemetry line is said once and the checks go on; if the checks
  themselves fail, the trailer is detached, never left running unchecked.

**What the owner does** (solo, or hosting; with the tow bar fitted and without; each size S, M, L; on one car first,
then a light one and a heavy one): hitch standing on flat ground, then

1. straight at 30 km/h, then at 60 km/h;
2. a slalom;
3. a 90° turn at 20 km/h, then at 40 km/h;
4. a steep climb and the descent;
5. an off-camber slope;
6. reversing;
7. a jackknife on purpose (reverse with the wheel turned until it detaches).

Note for each what was seen (sway that grows or dies, the car pulled about, a wheel in the ground, a detach), and send
`MelonLoader/Latest.log`. Pass: no fall through, no spin, the car drives with each size, no roll-over in turns the car
alone takes; the telemetry's numbers per case go into a table here.

## 9. Stage 3 build (0.0.3)

**What 0.0.2 showed** (the owner, 23 November 2026, `Latest (57).log`, Mammoth and Protector): it drives and every
wheel finds the ground. But a parked trailer crept sideways on any slope; while driving it jerked, not smooth like the
car; the long L box caught bumps with its lower edges and stopped; on a side slope the Mammoth with L showed the
trailer's roll at −32° (near the ±35° joint limit), a 42 kN hitch spike and the car rolled to 47°; two tight turns
ended in "jackknifed" (over 100°); one hitching on a slope was refused, a wheel's ray 4 cm short.

**What changed, and why:**

- **The car's own wheels** (the owner's decision). Radius, tyre width and track from the car's rear wheel colliders
  (`VPFunselektor3DRaycastWheelCollider.radius`, `tireWidth`, their positions); suspension travel the car's, at most
  0.35 m; spring 1.7 Hz on the wheel's load as before. The drawn tyres are copies of the car's rear wheels as it wears
  them now (the LODGroup under `Axles/WheelMeshes/RL` and `RR`; TireShop's tyres too), colliders removed; the plain
  12-sided wheel only if the copy fails. A copy is made under an inactive holder (nothing in it wakes), stripped of every
  component but Transform, LODGroup, MeshFilter and MeshRenderer, then shown; the car's renderers' property blocks (its
  livery, its dirt) are copied to the copies at hitching and every 2 s.
- **The car's grip.** The tyre: the car's rear left wheel's friction as it drives now (`VehicleBase.m_wheelState` to
  find the wheel, `GetWheelTireFriction(i)` as `TireFrictionStandard`, its `settings`), else the car's
  `VPVehicleController.tireData.tireSettings`. The surface: the game's ground material under each trailer wheel – the
  car's `groundMaterialManager.GetGroundMaterial(car, GroundMaterialHit{collider, physicMaterial, hitPoint})`, its
  `Config.Grip` (and terrain layer for the name), read when the wheel's ground changes and four times a second. VPP's own
  slip-to-force curve (`GetTireForce` with the wheel's `ContactPatch`) is native and wants the car's per-wheel state,
  so it is not used: the trailer takes the same coefficients – lateral peak friction while sticking, lateral limit
  friction while sliding, sticking again below `maxAdherentVelocity` – each × the surface's grip. If the ground
  material cannot be read, every wheel takes the car's own current grip (said once). The configs' wetness modifiers
  (`WetnessGripModifier` and the like) are left out for now: rain does not change the trailer's grip in this build.
  `GetGroundMaterial` hands back a `GroundMaterial` the car's wheels share and sets its current terrain layer and
  physic material (its code is native), so before each call the writable fields (`CurrentTerrainLayer`,
  `CurrentPhysicMaterial`, `customData`) of every material the car can be reading – its wheel states' own, the manager's
  `fallback`, any handed to the trailer before – are saved, and put back right after; one `GroundMaterialHit` is reused. At hitching the car's rear left
  wheel's own `tireForceMult` and `dynamicGrip` (grip, target, tyre tier) are logged beside it, to see how the game
  combines them.
- **Stick-slip (fix 1).** Each wheel keeps a stick point at its contact, held sideways by a spring (3 Hz on the wheel's
  load) and a critical damper up to the peak friction × the normal force; past it the tyre slides at the limit friction
  and drags the stick point along; it sticks again when it slides slower than the adherent speed and the spring alone
  (not the damper) is within the peak grip. The damper works on the tyre's sideways speed at the contact point, not at
  the hub; a stick point more than 1 m off sideways is set again at the contact; a wheel whose rays miss keeps its
  stick point for 3 steps (a rut, a bump) before it is dropped. Forward it rolls freely (no brake), with 1.5 % rolling
  resistance. A parked trailer
  should not creep on a slope; each wheel's state (sticking or sliding, its offset, its sideways slip) is in the
  telemetry.
- **Level drawbar, high floor.** The drawbar is level at the hitch's height and the body's floor is there too, so the
  clearance under the body is the hitch's height; the wheels stand beside the body at ground + radius with fenders over
  them and hangers down to the axles (looks only). The axle is set where the body's centre of mass puts 11 % of the mass
  on the ball (sizes, masses and the 11 % as before).
- **Drawn from the drawn car (fix 2).** The physics body has no renderers; its looks are a separate object placed every
  LateUpdate. The drawn car is its `NetworkRigidbody3D`'s `InterpolationTarget` when it has one other than the root
  (Fusion then moves that child and leaves the root at the body's pose; its offset from the root taken at hitching),
  else the root. Until 150 frames with the car faster than 1 m/s have been seen (no time limit while towing) the look
  is placed at carDrawn × inverse(carPhysics) × trailerPhysics while the mod measures, in those frames only, how far the
  drawn car is from its `Rigidbody` pose and whether it moves in frames with no physics step. Then it picks a mode and logs it («Test Trailer: drawing: … mode … – why», with `Physics.autoSyncTransforms`):
  - **DrawnCar** – the drawn car is 1 mm or more from its body's pose on average: Fusion interpolates it, and the same
    formula keeps the ball on its drawn tow bar;
  - **OwnInterpolation** – the drawn car is at its body's pose but moves in at least a fifth of the frames without a
    step (its body's pose itself reads interpolated): the trailer's and the car's poses after the last two finished
    steps (recorded in the add-on's `OnAfterSimulate`, joined and left with the same delegate; at the start of
    `OnBeforeSimulate` if it cannot be joined, logged) are interpolated by the runner's `LocalAlpha` (or the time since
    the last step over its dt, clamped, if that is unreadable – logged when used), and the look is carDrawn ×
    inverse(carInterpolated) × trailerInterpolated;
  - **Raw** – the drawn car is at its body's pose and does not move between steps: the car itself is not interpolated,
    so interpolating the trailer alone would pull the ball off the car; the trailer is drawn at its step pose with
    the car, and the log says interpolation cannot help. The telemetry gives the
  hitch force's spread over the second's steps and its largest step-to-step jump, to tell real oscillation from noise.
- **The box does not meet the ground (fix 3).** `Physics.IgnoreCollision` between the box and every `TerrainCollider`
  (all found by type once at hitching; after that only a terrain collider a wheel stands on that is not ignored yet;
  by instance id). Trees, rocks, cars and objects still meet it. M and L
  have their lower front and rear edges chamfered (45°, 0.25 m) in the look.
- **Roll free at the hitch (fix 4):** the joint's roll is free; pitch ±45° soft (widened from 30°: whether Unity's PhysX
  joint measures its swing in the car's frame or the trailer's is in the engine's native code, not in the game's, so a
  limited pitch could catch the roll at large turn angles). The telemetry logs the joint's yaw, pitch and roll to the
  car each second, with the second's largest pitch and roll measured every step, so the off-camber run shows it.
- **L lower and wider (fix 5):** its centre of mass a quarter of the body's height over the floor; its track the car's,
  or the body's width and a tyre, whichever is wider.
- **Jackknife (fix 6):** the joint's yaw is free to ±85°, then a soft stop (a spring and damper from the trailer's yaw
  inertia round the hitch at 2 Hz, damping 0.8); it detaches only past 110°.
- **Hitching on slopes (fix 7):** at hitching each wheel's rays look 0.3 m past its travel; a wheel that far hangs
  at full travel and the trailer settles.

**Safety in 0.0.3:** unhitching and every detach first take the trailer out of the physics at once (its object
deactivated, the body and the joint with it), then leave Fusion's step, then destroy it – never a kinematic body still
on the car's hitch for a tick. Each step compares the car's body with the last step's: a jump over 2 m or 30° (the game
recovering, resetting or flipping the car) deactivates the trailer before the step and detaches it («the car was moved
by the game»). A failure in drawing it ends this trailer only.

**Log lines** at hitching: «Test Trailer: size M hitched to '…'» (body, floor height, coupling), «… wheels from the
car's rear wheels: radius, width, travel, track, axles; looks: N of N wheels the car's own drawn wheels», «… grip: tyre
… (peak, limit, adherent speed; the car's rear left now: tireForceMult, grip, tier on its surface); surfaces …», «… mass:
…» (CoM, 11 %, inertia, the terrain ignore), «… hitch: …» (yaw soft stop, pitch, roll free), «… wheels at hitching; …»
(ground, compression, surface, grip, friction), «… steps with Fusion …»; once, «… Fusion draws the car … from its rigid
body's pose …»; every second «Test Trailer telemetry: …» with each wheel's surface, grip, friction, sticking or
sliding and the hitch force's spread and jump; at the end the summary with the largest spread.

**What the owner does** (solo or hosting, the same car first, then a second car with different wheels):

1. Park with the trailer on a side slope for 30 s, the car standing: does the trailer stay where it is?
2. With L, drive over bumps and a crest.
3. With L, an off-camber slope.
4. A tight turn until the soft stop (it should hold near 85° and detach only past 110°).
5. On two different cars: are the trailer's wheels the car's own, and does it look as smooth as the car while driving?

Send `MelonLoader/Latest.log`; a screenshot or a clip of any jerk or creep.

## 10. Stage 4 build (0.0.4)

Built by [`specs/04-axle-and-z-drawbar.md`](specs/04-axle-and-z-drawbar.md), after 0.0.3 was played on 24 November 2026
(`Latest (58).log`): the floor no longer at the hitch's height but on the frame over the axle (axle centre at ground +
the wheel's radius, leaf springs 0.15 m, frame 0.12 m, the drawbar's line at the frame's middle, the floor on it), the
centre of mass a quarter of the body's height over that floor for L, a third for S and M, the axle placed for 11 % on
the ball as before; a Z drawbar from that line to the hitch at 45° (refused past 0.6 m either way; its two rods overlap
at the bend); fenders 0.13 m over the static wheel top; the axles drawn with the wheels and 0.7 m leaf springs hung by
their ends under the hangers, their middles riding on the axle (never into the rails, never more than their arch below
the hangers); the copied wheels straight – the side from the car's own wheels (`WheelTransformUpdater.m_isLeftWheel`
only when the two corners' flags disagree, else the nodes' x in car space), the base turn identity for a left wheel and
180° about up for a right one (as every car's prefab has its right LODGroup node), the turn of the updater's
`wheelTransform` and the nodes between it and the copy reset, the scale the source's absolute, the spin about the axle
advanced every drawn frame from the ground speed while the wheel is on the ground or within 0.5 s of leaving it, then
slowing.

**The bump stop** (reviewed): a linear ramp from 0.04 to 0.10 m over the static height; its stiffness from each wheel's
effective vertical mass (the body free: 1 / (1/M + z²/Ix + x²/Iz) at the wheel's place round the centre of mass, about
125 kg for S) so that ω·dt = 0.9 at the 50 Hz step with the spring counted; its own damper while compressing at ζ 0.7;
the compression predicted one step ahead (now + dt × the closing speed) so a fast wheel does not skip the ramp; its
force in a step at most what stops the wheel's mass plus its weight; and the wheel's whole normal force (spring, damper,
bump) at most 8 × its weight. At hitching no wheel may start inside the ramp: if one would, the trailer is pitched up
round the coupling until the highest wheel is at most 0.03 m over its static height, or it is refused («the ground
behind the car is too uneven»).

**Log lines** at hitching: «Test Trailer: size M hitched to '…': … floor x m over the ground on its axle(s) (axle centre
a m + springs 0.15 + frame 0.12), drawbar line l m, step ±s m over r m (Z, 45°), the hitch h m over the ground …»;
«Test Trailer: wheels: side from the car's wheel (…), base rotation identity (left) / 180° about up (right); left from
'…': camber c° and toe t° of the source dropped, wheelTransform … ; … bump stop at +0.10 m over static (a linear ramp
from +0.04 m, stiffness k N/m and damper c N·s/m from the smallest effective wheel mass m kg, ω·dt …)»; the wheels at
hitching one line per axle («axle at z …: left … ; right …», and «pitched up x° more so no wheel starts in its bump stop»
when it had to); a refusal «… not hitched: the hitch is x m over the drawbar's line, y m more than the Z's 0.6 m» with
«The hitch is y m too high/low for this trailer» on the screen. In the telemetry a wheel at its bump stop reads
«AT BUMP STOP».

**The run** (the spec's): on the Protector and the Mammoth, each size – the wheels from the side at 20–40 km/h (no
wobble), the Z (the step at the car's end, level elsewhere), bumps (no wheel through a fender or the frame); the L on
the Mammoth across the kind of slope that turned it over in 0.0.3; a tight turn and a crest. Send `Latest.log`.

## 11. Roll and frame (0.0.5)

Built by [`specs/10-roll-and-frame.md`](specs/10-roll-and-frame.md), after 0.0.4 was played (`Latest (59).log`): M on
the Mammoth turned over on a side slope at about 38°, where the car itself tips at 47° (its centre of mass 0.83 m up,
wheels at ±0.90 m; the game's cars have no anti-roll bar and no righting help, they stand by their shape).

- **The weight low, the mass as it is.** Chassis 20 % at the rails' middle, shell 15 % at the box's centre, load 65 %
  packed on the floor as high as puts the whole at the floor + 0.2 of the box's height (S 0.15). The inertia is the
  three boxes' round that centre. On the Mammoth: S 44.7°, M 45.1°, L 44.6° standing on a side slope (0.0.4: 40, 40, 42).
- **Springs 1.2 Hz** on each wheel's load (ω 7.54 rad/s, sag 0.173 m; ζ 0.75 as before); a travel under 0.346 m gets
  the spring that sags half of it.
- **A roll stop at the coupling.** The joint's roll stays free; each physics step, past ±25° between the trailer's up
  and the car's (round the trailer's forward axis), a torque along that axis – 2 Hz on the roll inertia round the
  drawbar's line, ζ 0.8 on the relative roll rate – turns the trailer back and the car the other way, the spring's part
  capped by twice the trailer's weight × its half track and by half the car's righting moment, the whole at 1.5 × that,
  and nothing on the way back in that would pull the trailer outward.
- **L's tandem** spaced by the car's wheel: its diameter + 0.12 m, at least 0.9 m (the Mammoth 1.16, the Protector
  0.96; at 0.9 the Mammoth's wheels overlapped by 0.14 m). The wheels' log line gives the spacing.
- **The frame** as long as the flat bottom (M, L: 0.25 m in from each end), square ends (for lamps or shackles later),
  the drawbar's level run from the front cross member; **the collider** a convex mesh of the chamfered body (M, L), a box on S.

**Log lines** at hitching: «… (lower edges chamfered 0.25 m, the collider too; the rails as long as the flat bottom, square ends)»;
«… springs 1.20 Hz on the load (ω 7.54 rad/s, sag 0.173 m) …»; «mass: CoM … m over the floor (… of the body's height;
chassis 20 %, shell 15 %, load 65 % packed x m high), h m over the ground; turns over on a side slope at a° standing (the
car: b°, …) …; collider: convex mesh of the chamfered body …»; «hitch: … roll stop: free to ±25° against the car, then
k N·m/rad, c N·m·s/rad from I kg·m² round the drawbar's line, the spring at most t N·m, with the damper 1.5 t (the
car's righting moment r) …». In the
telemetry, a second the stop acted: «roll stop x N·m at most, n steps».

**The run** (the spec's): M and L on the Mammoth along the slope that turned 0.0.4's M over and across ruts; one wheel
into a hole and over a rock at walking pace; crests and the end of a ramp. Send `Latest.log`.

## 12. One wheel set (0.0.7)

[`specs/12-one-wheel-set.md`](specs/12-one-wheel-set.md). The owner chose one wheel for every car instead of the car's
own size (24 November 2026), the car's look kept: «сороковые колеса, диски переиспользуем… от самого тягача».

- **The wheel:** radius 0.40 m, travel 0.35 m on every car (`WheelSpec.Standard`, `MaxTravel`); the copy of the car's
  rear wheel scaled as a whole by 0.40 / its radius (the Mammoth 0.77, the Protector 0.95), the tyre's width for the
  rays with it; the grip the car's tyre's.
- **The height:** the floor 0.67 m over the ground, the drawbar's line 0.61 m, whatever the car. The Z's step: the
  Protector 0.18 m, the Mammoth 0.50 m → over `LiftAt` 0.40, so the hangers grow by `LiftHeight` 0.10 m: floor 0.77,
  step 0.40. A ball up to 1.31 m over the ground hitches.
- **Tandem:** 0.92 m apart on every car; S and L beside the body by the tyre (L no longer at the car's track).
- **In the author's arches** (M): the wheel's top 0.13 m over the floor, 0.03 m lifted, under the arch's 0.36 m
  (`tools/model_fit.py`, `preview/model/fit_M_0.0.7.png`).
- **Log:** «wheels: one set, radius 0.400 m, from the car's rear wheels, scaled (… scaled by k)», and in the size line
  «+ lift 0.10» with «lift 4": the step would be … m, over 0.4» or «no lift».

## 13. Park, lamps, T (0.0.8)

[`specs/13-t-lamps-park-coop.md`](specs/13-t-lamps-park-coop.md), its 0.0.8 part, asked for on 24 November 2026: «самое
важное – сейвы не сломать», tail lamps, unhitching so the trailer stays, T instead of N. Solo and host only, as before.

- **Backups** (`Backups.cs`): in `OnInitializeMelon`, before any world loads, a thread of its own (System.IO only) copies
  every save folder that exists – `Documents` (and `%USERPROFILE%\Documents`, OneDrive's) `\My Games\over the hill\Saves`,
  `AppData\LocalLow\Funselektor\over the hill\My Games\over the hill\Saves` and `...\Steam\<id>\Saves` for each id – as
  it is into `UserData/TestTrailer/Backups/<yyyy-MM-dd_HH-mm-ss>/<source>/`; the sources are only read. A folder over
  500 MB is skipped and logged; each file is read through a stream sharing read, write and delete, retried once after
  200 ms, else skipped and named; links (reparse points) are left out; the copy keeps each file's last-write time. No
  new copy when the saves are as in the newest one (the same files, sizes and times). The newest 5 of our folders are
  kept, and besides them the oldest one at least 7 days older than the newest. Nothing waits on it.
- **Keys** (`Keys.cs`): T, Shift+T, Ctrl+T (the preferences' `Key`, N moved to T once), F11. The probe's «keys:» line
  reads T and N in every map: the game binds T only in `UI/ModsSort`, and the keys act only while `Driving` is on.
- **Lamps** (`Lamps.cs`): the towing car's `LightsController` – `rearlights`, `brakingRearlights`, `reverselights`
  (`TurnableLights`: `Lights`, `Config`, `ShaderParameterID`). Each frame each group's level is its first light's
  intensity over `Config.Intensity` while that light is on; when it is disabled, inactive or unread, the car shader's own
  value for the group (`carMaterialPropertyBlock` at `ShaderParameterID`); the log says which source each group uses
  («lamps: 'rearlights' level from …»). The
  lenses: M the model's `Material.020` (the author's red strips at the back corners) given a lens material of its own;
  S and L red boxes 12 x 9 cm on the frame rails' square rear ends; every size white reverse boxes 0.13 m inboard of them.
  The lens material is URP Unlit with `_BaseColor` red × (3 × tail + 8 × brake), white × 6 × reverse, so bloom catches
  it; without URP Unlit, a tinted copy of the trailer's material. Each side a red point light (2.5 m, 4 m braking) and a
  white spot back; their intensity the level × the car's own `Config.Intensity`. Parked: off.
- **Park** (`Trailer.cs`, `Jockey.cs`, `Wheel.cs`): T with the car under 0.5 m/s. In the frame the joint's motions are
  set free and the joint destroyed; inside the physics step the same happens at once when the car's body is gone or the
  game moves it (2 m or 30° in one step), the frame finishing it. Parked, the step brakes the wheels (`Wheel.Braked`:
  the stick point held in the ground's plane both ways, peak grip sticking, limit grip sliding) and steps the jockey
  wheel: a ray from its clamp beside the coupling head (0.12, 0, -0.2), a spring preloaded with the tow-ball load,
  sagging 2 cm more under it again, critically damped on the effective mass at the clamp, holding the coupling at the
  height it had on the ball. Still for a second (under 0.03 m/s and 0.03 rad/s): `Rigidbody.Sleep`, and no forces while
  asleep. The car's colliders stay ignored until none of their bounds overlaps the trailer's (checked each frame).
  Turned over past 45°: put upright in place, its heading kept, held. Its own checks: turned over past 60°, 2 m below
  where it last stood, no wheel on the ground for 2 s while moving – then removed. A hitched trailer is now parked,
  not removed, for every check but a failure of our own (the step failing or silent).
- **Held** (out of reach): built from the file, put upright, or – with no ground under any wheel while slower than
  0.5 m/s – nothing loaded within 50 m under its centre of mass: the body is kinematic, no forces. Ground far below
  (a ledge) lets it fall instead. Twice a second the frame casts a 50 m ray under every wheel and lets go once all find
  ground, near or far: it never hangs over loaded ground.
- **Leaving a world**: the active scene is looked at first thing every frame, and a trailer whose objects went with
  their world counts as the world going: a parked one is kept from its last pose, never written away. Our own failures
  (the step failing or silent, a parked trailer's own checks, drawing) end the trailer but keep its line; only Ctrl+T
  removes it. With the profile's name unread, nothing is kept or loaded in that world. The kept trailer is looked at
  until it is built (no session yet: again).
- **Hitch again**: the parked trailer's place is kept as the ground point under its coupling in its own frame
  (coupling + R·(0, Ground, 0)), the same for every car, as every trailer stands at the same height (spec 12). For a
  car, its coupling would be that point − R·(0, the car's Ground, 0): «T – hitch» when the car's hitch is within 0.2 m of
  it across the ground and 0.25 m in height (since 0.0.28 its drawbar's 12°: S 0.60, M 0.76, L 0.91 m), within 60° of the trailer's heading, under 1 m/s. T builds the trailer
  again for that car (the Z for its hitch) where it stands: made at the car's rotation, the joint connected, turned back
  (the limits centred on the car); the joint's linear motions limited to the gap, the limit shrinking to none over 0.5 s,
  then locked. Refused, it is built parked again where it stood.
- **Map** (`MapMark.cs`): when the map is open (`MapView` found and enabled), a copy of `mapIconPrefab` under
  `aboveFogOfWarTransform`, labelled «Trailer M», not interactable, placed by `MapView.WorldToUIPosition`. First the
  local car is put through it and compared, on the map's layer, with the nearest player pin (`playerIndicators`'
  `MovingParent`): more than 6 px off, no icon. Any failure gives the icon up for the session.
- **Kept** (`Keep.cs`): `UserData/TestTrailer/Parked.cfg`, a header line and one line per profile's parked trailer,
  `profile;map;size;x,y,z;yaw;pitch;roll;time` (the ground point under the coupling, Unity's Euler angles, UTC). The
  profile by reflection as the other mods (`Profile.Name`, else `LegacyName`, else `Header.Name`); the map
  `SceneLoader.CurrentScene.name`, else the active scene's. Written on parking, hitching, removing, every 30 s while a
  parked one moved 5 cm or 2°, leaving a world and leaving the game: temporary file, `.1`…`.5` rotated, moved over.
  Loaded once the player's car has stood 2 s (or at the first T): built parked at its place, moved up to 2 m aside (and
  with the ground there up to 2 m up or down) if its room is taken, held until the ground answers. A file without the
  header (an empty one too) or unreadable is set aside as `.bad-<date>` and the newest readable `.n` used; the temporary
  file is flushed to the disk before it is moved over.
- **Log:** «backups: game saves n folders, … MB, to '…'; 5 kept»; the probe's «keys: T: UI/ModsSort only, free while
  driving»; «lamps: lenses: tail/brake the model's 'Material.020' …; tail/brake from 'rearlights' (k lights, configured
  intensity …)/'brakingRearlights' …, reverse from 'reverselights' …», and in the telemetry «lamps tail a, brake b,
  reverse c (the car shader's …)»; «parked at (x, y, z), jockey wheel on '<ground>' …»; «kept: 1 trailer in Parked.cfg for
  '<profile>' on '<map>'»; «world: profile …, map …»; «loaded: 1 parked … held until the ground answers», «let go: …»;
  «map icon: world-to-map checked against the game's pin, off by x px» or «map icon: not drawn …»; «parked trailer asleep
  / awake»; «'<car>''s hitch in reach …», «hitched again by '<car>' (gap x m …, the joint centred on the car …)», «hitched
  again: the gap of x m closed»; «collisions with the car back»; «removed: …».

**The run** (the spec's): T on a car, Shift+T, the lamps in the dark (tail with the headlights, brake, reverse); stop,
T: it stands on its jockey wheel on flat ground and on a slope for a minute; back up to it, «T – hitch», T, drive off;
from the side at 20°; the «backups:» line and the folder; park, drive far and back, the map; leave the game and come
back; recover the car while towing; hitch it with the Pik-Up and the Mammoth. Send `Latest.log`.

## 14. Co-op, first step (0.0.9)

[`specs/13-t-lamps-park-coop.md`](specs/13-t-lamps-park-coop.md), section «Co-op, first step»; what the game allows in
[`specs/05-coop.md`](specs/05-coop.md). The host's physics only: every player with the mod tows and sees every trailer.

- **One keeper per player** (`Keeper.cs`, 0.0.8's trailer logic made per player): this game's own, and on the host one
  per guest with the mod, acting with the host's copy of that guest's car (the car whose network object's input
  authority is the guest's `PlayerRef`, `Cars.OfPlayer`). What a keeper says goes to its player: this game's own on the
  screen, a guest's into the host's message. `Trailers.cs` holds them, reads the world (profile, map) once a world and
  watches the active scene first thing every frame.
- **The room property** (`Coop.cs`): only each player's Photon custom property `trailer`
  (`LocalPlayer.SetCustomProperties`, read four times a second from `CurrentRoom.Players`), never Fusion's reliable
  data, RPCs or a hook on its path. Everyone: `v=1;p=<PlayerRef.Raw>;want=<S|M|L>;act=<T>,<ST>,<CT>` – the player's own
  number (one actor per number: a second claim is dropped), and a counter per key, so the host acts on each press once
  and none merge (counters seen for the first time are not acted on; a guest presses nothing before its number is
  known). The host adds `host=1;t=<id>:<size>:<owner raw>:<car NetworkId.Raw>` for a hitched
  trailer, `…:0:<x>,<y>,<z>,<yaw>,<pitch>,<roll>` for a parked one (the ground point under its coupling, Euler angles),
  joined by `|`, and `say=<raw>:<n>:<text>|…` – the last line its checks gave each guest (refusals and «Trailer M
  hitched» alike), shown on that guest's screen once per n. Written only on change: the list's shape, a press or a line
  at most five times a second, a parked trailer's moving pose at most twice a second.
- **The host flag** is trusted only from the room's master client. A failed look round takes this game's message out
  of the room and tries again 5 s later (said once per kind). A guest that sees no `host=1` within 5 s of entering the room says so once; its T then shows «The
  host has no trailer mod: towing is off here». The flag going away later clears the drawn trailers.
- **On the host:** a guest's press runs `Toggle`, `NextSize` or `RemoveKey` (asked twice on the guest's side already) on
  its keeper; Shift+T without a trailer only changes the message's `want`. A guest leaving (its message gone): departures
  are read before arrivals, its hitched trailer is parked where it stands; its keeper is then known by name only (no
  newcomer given its number inherits it), and the same name back takes it again. Players go by the names the game shows
  (`OverlandSessionPlayers.GetPlayerName`; the Photon nickname is empty in this game): a guest whose name cannot be read
  gets a trailer for the session only, never kept under a made-up name. After a host migration the new host loads its
  kept trailers; a game that becomes a guest gives up its physics.
- **Any car hitches any parked trailer:** T with no trailer of one's own, near another player's parked one (within 4 m),
  hands it to this player's keeper and hitches it with the usual checks; hitched, it is this player's (one trailer
  each: the other's line leaves `Parked.cfg`); refused, it goes back to its owner, parked. So the host can hitch a guest's
  trailer and the guest take it back.
- **Kept:** the host's `Parked.cfg` lines for guests carry a ninth field, the owner's Photon nickname; a guest's kept
  trailer loads on the host once that guest's car has stood 2 s. A guest's own game keeps and loads none (the file is not even read for it).
  The previous file is kept as `.1` only on a park, hitch or remove, or at most every 10 minutes for a moving pose.
- **On a guest** (`Ghosts.cs`): every listed trailer is a Rig in its ghost mode – the same looks, lamps and jockey wheel,
  its collider off, its body kinematic with collisions off, no physics step. Hitched: built from the car with that
  network id in this game; each drawn frame the coupling sits on that car's drawn hitch, the axle follows the coupling's
  path as on a trailing arm (it moves only along the trailer's length, `-AxleZ` behind), its height and roll from rays
  to the ground under its two wheels, the pitch from coupling and axle, the wheels turning at the axle's speed, the
  lamps reading that car's `LightsController` as this game shows it. Parked: eased to the host's pose over 0.2 s, built
  from any car here. This player's «T – hitch» and «Your trailer is parked x m away» come from its own drawn trailer and
  its drawn car; the host checks again on T.
- **Corrections:** on a guest, each drawn frame with one or two new Fusion ticks compares its car's rigid body with where
  its velocity and its acceleration over the last ticks (`runner.Tick`, `DeltaTime`) put it; more than 5 cm off counts as a
  correction (Fusion's rollback to the host's snapshot and resimulation, as a player sees it – not Fusion's own count).
  Counted towing or not and logged each second while the car moves, so the trailer's share reads against the baseline
  («own car corrected k times (not towing)»). A parked copy is built again when the guest changes car (its wheels).
- **Log:** «co-op: in a room as the host / a guest (player N)», «co-op: told the room …», «co-op: player N ('name') has the
  trailer mod», «co-op: player N ('name') pressed T, wants M – the host's copy of its car '…'», «co-op: to player N:
  «…»», «co-op: player N left …», «co-op: host flag seen (player N, after x s in the room)» / «host flag missing after 5
  s …», «co-op: the host says «…»», «guest: drawing n trailers (hitched h, parked p)», «guest: a drawn copy of size …», and
  each second while this guest tows «guest: towing M behind '…' (… km/h); own car corrected k times this second in f
  ticked frames (… the largest x m)». A guest keeper's lines on the host carry «[player N]».

**The run** (the spec's): a host and a guest, both with the mod: both tow; each sees the other's trailer behind the
other's car, the lamps too; side by side, then one behind the other through a turn. The guest parks, the host hitches the
guest's trailer, and back. The guest starts and brakes hard on a slope: the corrections line. Each sends `Latest.log`.

## 15. Three models (0.0.10)

[`specs/14-three-models.md`](specs/14-three-models.md): the author's Min, Med and Max as S, M and L; the binary format's
version 2 (axles, spare wheels, rails' ends). The pictures: `tools/model_fit.py` (in Blender), `preview/model/fit_three.png`.

## 16. Playtest fixes (0.0.12)

[`specs/15-playtest-fixes.md`](specs/15-playtest-fixes.md), from the playtest of 0.0.11 (`Latest (64).log`).

- **Drawbar** (`Look.Body`, `Shape.Sweep`): one square tube along the Z – the frame's front cross member, the step's two
  ends, the coupling – each point a ring of four corners on the bisecting plane, pushed out by 1/cos of half the bend (a
  mitre), so the sections share it; the coupling head the same tube 0.12 × 0.10 m for its last 0.17 m after a 0.03 m
  taper (`HeadHalfX`, `HeadHalfY`, `HeadTaper`); both ends capped. No box, no overlap.
- **Stick points** (`Wheel.StickGains`, `Wheel.SetStick`, `Rig.Sticks`): each contact's effective mass across and along,
  1 / (1/M + Σ (r × n)ᵢ² / Iᵢ) round the centre of mass on the boxes' inertia, ÷ the number of wheels hitched and ÷ the
  wheels and the jockey wheel parked (they all push the same way); the dt the step itself uses (the add-on's); the spring ω = min(3 Hz, 0.5 / dt), ζ = min(1, 0.5 / (2 ω dt)): at 50 Hz 3 Hz and ζ 0.66, c·dt/m = 0.5 (0.0.11:
  about 1.5 on the true mass, so the stick point rang and tipped into sliding). The handbrake uses across and along gains
  of their own. The hitch log's «wheels:» line ends with «stick points on the effective mass at each contact, the
  smallest … kg across and … kg along a wheel (its load … kg), the jockey wheel's … kg: … Hz, ζ …, ω·dt …, c·dt/m …».
- **Jockey wheel** (`Jockey.Grip`): a stick point both ways in the ground's plane on the effective mass at its contact,
  0.7 of its load sticking, 0.55 sliding, sticking again under the tyre's adherent speed.
- **Standing** (`Rig.Standing`): a hitched trailer while its car is under 0.1 m/s, a parked one always; once a minute
  for the first 5 minutes of a standing (and after a wake), later only a minute it drifted over 0.5 cm or anything slid: «standing: drifted x cm in the last minute (y cm sideways), wheels sliding n of m steps –
  M parked[, asleep], the jockey wheel sliding in k frames» or «… hitched, '<car>' standing».
- **Dirt** (`Dirt.cs`): at hitching «dirt: the car body '…', shader '…', n properties: name(type[,flags][=dust|mud|…])
  …» (the game's names from `PropertyBlockSetter`'s Dust, Mud, Snow, Sand, Wet, Rain and Damage ids), «dirt: its block
  now holds …», and «dirt: k floats and vectors from '…' copied every 2 s while towing …: names; never
  livery/texture/tex/main/colour/color/mask/light/lamp/emission/fade/switchable, never textures». The values come from the whole renderer's block, else each material's own block (`GetPropertyBlock(block, i)`), and the
  game's seven amounts from the car's `PropertyBlockSetter.GetMaterialPropertyValue` where the blocks give none («dirt:
  read from …»); Float, Range, Int and Vector; a lost body renderer is found again («found again: '…', its bounds …»).
  Then every 2 s the values onto the model's and the frame's renderers (their property blocks: the tinted materials keep their
  colours), and «dirt: '<name>' (the game's mud) a → b» on a change over 0.02 (each at most every 10 s). The trailer's
  material copies keep the car material's own dirt and damage textures; only the livery, main and AO textures are white
  on them, as before. Parked or loaded from the file: nothing copied (it keeps what it had; a loaded one starts clean).
- **Remove** (`Keeper.ParkedLine`): parking by T says «Trailer parked: T – hitch, Ctrl+T twice – remove»; within 15 m of
  one's own parked trailer it comes once per approach (again after the car has been more than 25 m away, or a new park) («'<car>' x m from its parked trailer: «…»»); on a guest
  from its drawn trailer. Ctrl+T works at any distance; it takes the trailer, its map icon and its Parked.cfg line away,
  and T then puts a new one behind the car. The probe: «keys: Ctrl: …; Shift: … (our Ctrl+T and Shift+T read the
  keyboard itself …)», the maps now found in the asset's JSON as well.
- **Map icon** (`MapMark.Dress`): `Icons/trailer.png` embedded (`TestTrailer.Icons.trailer.png`), `ImageConversion.LoadImage`
  into a bilinear, clamped texture, `Sprite.Create`, `MapIcon.SetIconSprite`; the icon image black (preserving its aspect),
  the background shown and white, `hasFixedColor` set; colours set again at each look. «map icon: the owner's
  trailer.png (128×128) black on the prefab's background ('…') white, at the prefab's size w×h».
- **Kept poses and sunk trailers** (`Rig.Settle`, `Rig.FromAbove`, `Keeper.KeepSettled`; 0.0.11's L was kept 2 m under
  the ground – `Latest (64).log`: on leaving, its car vanished first and it was parked again and kept while the world was
  being torn down; `Latest (65).log`: loaded, its rays started under the terrain and it was held for good). The rig keeps
  its last settled pose – asleep, or still (under 0.05 m/s, 0.01 m/s up or down, 0.05 rad/s) for a second with every
  wheel on the ground and, parked, its coupling within 0.1 m of the jockey wheel's height. Only T's own unhitch keeps the
  pose «measured now»; parking because the car went or moved, a player leaving, leaving the world or the game keep the
  settled pose («from the settled pose at hh:mm:ss») only when it is fresh – settled within 3 s and within 2 m of where
  the trailer is (one monotonic clock); else nothing is written («kept: not written now – …») until it settles again, and
  the periodic save waits too. Leaving the world unsettled, the pose measured now is kept only if the ground from above
  confirms it within 0.3 m under the coupling and every wheel; else «not kept: it had not settled and the ground under it
  could not be confirmed» and the file keeps its previous line.
  Loading (and a held trailer every 2 s) looks for the ground from above: rays from 30 m above the coupling's and each
  wheel's place, 60 m down, every hit looked at (64 at a time, cast again under the lowest when the buffer is full) –
  only ground the wheels would stand on (normal at least 0.5 up), at most 3 m over the kept height (no roof, bridge or
  overhang); the one nearest the kept height, the terrain only when it lies above it and the nearest is over 0.3 m off
  (a trailer kept on a bridge or a deck stays there). Within 0.3 m it is not moved; else it goes on the found ground, its
  heading kept, pitched and rolled to its wheels; a wheel may stand at most 0.03 m over its static height and hang its
  travel, else the trailer is lifted until the highest wheel touches and settles («loaded: the kept height was x m under
  the ground found from above; placed on it (…)», «held: …»; a wheel's ground not found: «… not placed from above» and
  held).
- **Jockey wheel's look** (`Rig.JockeyLook`, `Shape.Tyre`): a hub of our material, radius 0.075 m (`Jockey.HubRadius`),
  0.07 m wide, in a black tyre (a tinted copy at 0.05) from 0.075 to 0.12 m with 0.012 m chamfers, 16 sides; the same on
  the guests' drawn copies (they are the same rig).
- **Corner stands** (`Stands.cs`, `Rig.StandsLook`, `Rig.StandsFrame`): from `Model.Stands`, at (0, FloorY, Front) in the
  trailer's space; post, foot (its top at the post's bottom) and a 6 cm collar at the rear bar's height, in the model's
  Alu colour (grey without one). Parked and still a second (or asleep), each slides down at 0.25 m/s, its foot's ground
  found by a ray from 0.2 m over the foot as the wheels take it, up to the post's length less 5 cm; hitched again
  (`Placement.StandSlides` carries the slides into the new rig) up in 0.4 s. Down: compression-only along the ground's
  normal, no preload, at most half the trailer's weight; a stick point in the plane (0.7, sliding 0.55); the gains on
  the effective mass at the foot (vertical, and the smaller of across and along) ÷ (wheels + 1 + stands), the same rule
  as the wheels'. Logs: «stands: n corner stands from the model …» at building, «stands: 2 lowered to the ground (left
  0.41 m, right 0.38 m), steadying with up to … N each (…)» once per parking, «stands: up» on hitching; the «standing:»
  line ends with each stand's load. A guest's parked copy lowers them once eased to the host's pose (looks only).
- **Stands, after review:** a foot found already in the ground comes up to its surface (no preload); slides carry into a
  rebuilt rig only of the same size; moved over 5 cm or 2° on its feet, they go down again once it is still («stands:
  the trailer moved …»); a foot with no ground in reach goes back up and looks again every 2 s. Parked, every in-plane
  stick point (each braked wheel's two directions, the jockey wheel's and each stand's two) shares the body: each
  contact's mass ÷ the count of those directions, and ÷ more if the sum on the smallest of them would pass ω·dt 0.5 or
  c·dt/m 0.5; the stands' vertical springs ÷ (wheels + 1 + stands). The «wheels:» line ends «parked: n in-plane
  directions share the body (÷ d): the whole system's worst ω·dt …, c·dt/m … on the smallest … kg …».

## 17. Playtest fixes (0.0.13)

[`specs/16-playtest-0012.md`](specs/16-playtest-0012.md), from the playtest of 0.0.12 (`Latest (66).log`).

- **Lamps** (`TrailerLamps`): no red point lights; the lens glow (URP Unlit's HDR colour) tail 1.6, braking + 1.2,
  reverse 2.5; at each tail lens a `LensFlareComponentSRP` copied from the car's `rearlights` (else `brakingRearlights`)
  first lens flare – `lensFlareData`, `scale`, occlusion (`useOcclusion`, radius, offset, samples), `allowOffScreen`, the
  attenuation curves and distances, `attenuationByLightShape` with a disabled spot looking back as `lightOverride` – its
  intensity each frame the larger of the car's rear and braking flares' as they are, off with them. The reverse spot at
  0.4 of the car's reverse light, 5 m. Logs: the car's groups now name their flare («a lens flare ('…', intensity …,
  scale …)»), and once when towing «lamps: halos: n copies of the car's rear lens flare (…)».
- **Righting** (`Rig.Upright`): the ground from above at the coupling (`FromAbove`, forced), pitched and rolled to the
  wheels, then `FreeSpot` (out of anything it would stand in, up to 2 m aside); else its own height as before. A held
  trailer whose own rays find no ground is forced onto the ground from above every 2 s and moved out of what it stands in.
  A hitch refused for «no ground under the trailer's wheels» builds it behind the car as a new T («hitched behind '…' as a
  new T would: its own place had no ground»).
- **Masks** (`Look.MaskTexture`, `Look.PartMask`): the car shader's `_Mask_Texture` (R lights, G glass, B paint) a 4×4
  plain texture of one kind: the base material (frame, drawbar, stands) paint; each model part paint, or glass when named
  glass/window, `Material.013`, or darker than 0.05 (not charcoal, black, tyre). «masks: the model's parts on the car
  shader's mask …: Alu paint, Material.013 glass, …». `_AO_Texture` stays white.
- **Stands** (`CornerStand`): `MaxSlide` 1.0 m; the post slides its own length less 5 cm (`PostTravel`), then the inner
  tube (0.75 of the post's thickness) shows between the post's bottom and the foot. «stands: … slides up to 1.00 m (the
  post 0.xx, then its inner tube)».
- **Map icon** (`MapMark.Zoom`): each look, the scale of the first other active `MapIcon` on the same layer; the
  background left as the prefab has it. «map icon: scaled with the map's zoom as the game's icon '…'».
- **Following the car** (`Keeper.Follow`, `FollowTick`, `Beside`): the step's game-move check (2 m or 30° in one step)
  marks the rig `FollowCar`; the frame ends it («follows the car: size M taken away where it was …») and drops its kept
  line; when the car has stood 1 s, `Spawn` puts the same size behind it («follows the car: size M hitched behind '…' at
  its new place»), else parked behind, right or left of it on the ground from above («… parked behind of '…' – «T –
  hitch»»). T or Ctrl+T in between cancel the follow.

**Why M turned over four times** (`Latest (66).log`, telemetry before each): 11:54:32 downhill (car pitch −15 to −17°)
at 30–36 km/h on gravel, the car rolling ±10–14°, one trailer wheel in the air and the other at its bump stop – it
bounced over. 12:02:07 downhill at 40–44 km/h into a turn: the trailer ran faster than the car (48–52 km/h), pushed and
jackknifed (17°, 47°, 67°, 79°) while the car rolled 30° – it has no brake of its own to hold back. 12:12:59 a steep side
slope at walking pace: the trailer rolled 18° one way, the car 7° the other, the roll stop at its cap (7.9 kN·m), then a
37° turn and the car's 28° roll took it over. 12:13:54 a bumpy track at 32–40 km/h: the roll swung −11° to +34° with a
wheel in the air, the roll stop at its cap (9.9 kN·m), both wheels in the air at the end. The single axle on rough tracks
at 30–45 km/h leaves the ground, the roll stop is capped at half the car's righting moment, and downhill the trailer
pushes (the overrun brake of spec 08 is not built yet).

**After review (0.0.13):** a held trailer is forced onto the ground from above only when none of its wheels' own long
rays finds ground (else only when the kept height is over 0.3 m off), «held: …» said when it changes; `Beside` finds the
ground at each spot first (`Rig.FindGround`: 10 m over the car's height down 30 m, qualified as the wheels take it) and
passes a spot without; Shift+T while a follow waits picks its size; every tinted part's `_Main_Texture` and
`_Livery_Texture` a plain sRGB texture of its own colour (the frame's grey), so a painted area wears the colour whichever
the shader takes; the halo's direction from the disabled spot on its own object, `lightOverride` not set (if the pipeline
wants an enabled light, it shows from every side); the map icon's scale from a point-of-interest icon not selected,
else another.

## 18. Overrun brake (0.0.14)

[`specs/17-overrun-brake.md`](specs/17-overrun-brake.md). `Rig.Overrun`, called each hitched step before the wheels:
the push is −(the joint's force on the trailer · the trailer's forward) – `currentForce` is the force on the trailer's
own body (0.0.12's telemetry: standing, its vertical part is +52 kg on S, the tongue load the car holds up) – low-passed
`dt / (0.1 + dt)`. `BrakeOn` 0.08 and `BrakeOff` 0.04 of the trailer's weight; the fade 0 → 1 over 0.2 s while on, back
while off, to 0 at once in reverse; the total `fade × 0.6 × push` split evenly over all the wheels (`Wheel.BrakeAsk`; a
lifted wheel's share is lost); none while re-hitching or with `currentForce` unread. In `Wheel.Step` (not braked) the
wheel gives `min(ask × min(1, |v| / 0.6), √(peak² − sideways²))` against its rolling speed (`Wheel.Braking`). Reverse: `NetworkedVehicleStatus.GearboxGear
< 0` (found on the car at hitching; Vehicle Physics counts reverse gears negative) or the car's velocity along its own
forward under −0.3 m/s. Logs: «brake: overrun, on over … kN (0.08 of the trailer's weight), off under … kN, …», the
telemetry's «; brake: push … kN (this second's largest …), braking … kN (n of m steps)[, reverse latch]», «brake: the
reverse latch holds it off (the trailer pushes … kN, …)».

## 19. Dirt layer (0.0.15)

[`specs/18-dirt-layer.md`](specs/18-dirt-layer.md). The models are OTHM v5 (`tools/bake_model.py`): one UV0 atlas of the
whole body (`smart_project`, 66°, island margin 0.004, the last 1 % of the square kept free for faces the bake adds
itself) instead of 0.0.12's box projection, 1 per 4 m, and an ambient-occlusion map baked on it (Cycles, the ground
included, 1024²), stored as a PNG at the end of the `.bin` (`TrailerModel.AoPng`). `Look.SetAo` loads it once per model
(RGBA32, mipmaps, linear, clamped) and sets it as every model part's `_AO_Texture` in `Rig.ModelLook`; the «masks:» line
ends «AO the model's baked map (1024×1024)», or «white (no map)». The frame, drawbar, stands and jockey wheel keep the
white AO of `Look.Plain` (their UVs are a hair round the texture's middle).

## 20. Car units (0.0.16)

[`specs/19-car-units.md`](specs/19-car-units.md). `Look.InCarUnits(mesh, origin)` rewrites a mesh's vertices to
`(v − origin) × 0.01` and its bounds; `Rig.CarMesh` does it and notes the mesh, and `Rig.Part` scales a part of such a
mesh 100. `Rig._carOrigin` = (0, Layout.Ground + 0.12, Layout.BodyCentre.Z): the body/frame/drawbar mesh, the model mesh
(its own space at (0, FloorY, Front), so its origin `_carOrigin − (0, FloorY, Front)`) and the jockey clamp are drawn from
it, their parts placed at it. The unit box (springs, stands, the jockey's post), the axles, the jockey's hub and tyre and
the plain wheels are in car units from their own pivots; every size set on a unit-box part goes ×100 (`Rig.Sized`,
`CornerStand.Draw`). The copied car wheels are the car's own meshes, already in its units. Colliders, lenses and the
layout are unchanged. `Dirt` adds «the car's damage layout: …» at hitching and «on the trailer: _Damage x (read back from
'…''s block)» on a damage change; `Look.DamageTextures` names our copies' `_Damage_Texture` and `_Damage_Normal`.

## 21. Playtest fixes (0.0.17)

[`specs/20-playtest-0016.md`](specs/20-playtest-0016.md).

- **Brake** (`Rig.Overrun`): `PushFilter` 0.4 s, `BrakeHold` 0.3 s over the on line before it engages; no braking in a
  step where the last step left a wheel off the ground or at its bump stop. Telemetry «…; wheels in the air or at the bump
  stop n of m steps».
- **Shocks** (`Wheel`): `_rebound` = 2 × compression, at most `0.5 × m / dt` on the wheel's effective vertical mass
  (`SetBump`), compression at most half the rebound; the normal force takes the compression damper while closing, the
  rebound damper while extending. The bump stop on rebound only 0.3 of its spring (`BumpRebound`). The «wheels:» line's
  bump part ends «shocks rebound 2 × compression within c·dt/m 0.5: compression … N·s/m, rebound … N·s/m (c·dt/m … / …
  on … kg)».
- **Spares** (`Rig.CopySpare`): the car's `Visual/Rear/SpareWheel/spare_wheel_rear` under its cosmetic parts (0.0.45: or
  that group's `<car>_wheel`, `Measure.RearSpare`); radius =
  half the sum of its largest mesh's two larger extents in the spare's own space; scale 0.40 / radius; upright, its outer
  face to the back (`SparePose.Turn`; 0.0.44: its turn and scale on the car not read, spec 44); centred by its first renderer's bounds; blocks from its renderers, or the road wheel's
  when it is inactive and its blocks are empty. The «wheels:» line: «n of n spares: the car's own rear spare '…'[ (not
  fitted)], drawn radius … m scaled by …, its own blocks / the road wheel's blocks …».
- **Map** (`MapMark`): many icons, one per parked trailer (`Trailer.MapIcon` lists them: own, the host's keepers, the
  host's list on a guest, labelled with `Coop.PlayerName`); each icon's localScale = a point-of-interest icon's lossyScale
  ÷ our layer's lossyScale, every frame (from `MapView.POIMapIconsByPOI`, else an icon beside ours); the background
  `UIManager.GetPlayerColor(owner)`, kept per player and per icon. «map icon: as big on the screen as …», «map icon: the
  background its owner's player colour, from the game's UIManager.GetPlayerColor (…)».
- **Colour once** (`Look.Tinted`, `Look.Plain`): on the car shader the paint's `_Color` white (the colour in its
  textures); glass sets its colour back (`Look.SetColour`). The «masks:» line says so.

**After review (0.0.17):** the bump stop's rebound share blends from 1.0 to 0.3 over a rebound speed of 0–0.1 m/s; the
brake fades out (not zeroed) once a wheel has been off the ground for 0.1 s – a wheel on its stop still brakes – and the
telemetry counts «wheels in the air n of m steps, at the bump stop k»; the spare copy is centred on all its renderers'
bounds, its radius from its tyre's mesh, its blocks looked at every 2 s (the car's spare's own when fitted or not empty,
else the road wheel's first renderer's block on every renderer of it; a switch said «spares: now …»); the map's POI icon
looked for at most once a second while none is found, and a player's colour kept when the game reads none for them.

## 22. Wheel tracks (0.0.18)

[`specs/21-wheel-tracks.md`](specs/21-wheel-tracks.md). `Tracks.Make` (`Tracks.cs`), called in `Rig.Looks` after the
wheels: the car's `Measure.CarWheels.LeftUpdater` (else the right one) `traxColliderGameObject`; the probe logs it and the
TraxManager; each wheel a shell (inactive) under the look with a copy of it, components kept only of Transform,
MeshFilter, MeshRenderer, SkinnedMeshRenderer, LODGroup and the four collider kinds (colliders `isTrigger`), its layer as
the source's, its scale the source's lossy scale × `Layout.Wheels.Scale`; its turn the source's relative to the car
(`_turn`), kept relative to the trailer. `Tracks.Place` each drawn frame: hitched, the wheel's own `Contact` while
`Grounded`; a guest's copy a ray from 0.5 m over its hub; on when the trailer moves 0.1 m/s or more and the rig is older
than the car's `traxActivateDelay`; parked off. The «tracks:» line at hitching; the telemetry's «tracks: n wheels
pressing».

**After review (0.0.18):** the copies are stripped in order – scripts (MonoBehaviour), joints, bodies – each on its own,
then checked: a copy with anything else left is dropped and logged. A source with a renderer or a mesh (Trax most likely
draws it) gets its copies' colliders switched off, so no game script's trigger can see them; only a source with colliders
and nothing renderable keeps them, as triggers on its own layer. Each copy sits at the car's own offset of its trax object
from its drawn wheel's middle (in the car's frame, ×0.40 / r, mirrored across for a right wheel) from our wheel's hub. The
probe runs once per car (by its root), not on every build.

## 23. Portals (0.0.19)

[`specs/22-portals.md`](specs/22-portals.md). `World.Map` takes `AnalyticsManager.GetCurrentAreaName()` first.
`Trailer.PortalWatch`, first thing each frame (not on a guest): the rising edge of
`PortalNetworkManager.IsPortalTransitionPending`, the portal's name from `GetPortalPOI(pendingPortalId)`; every keeper's
`PortalTravel`: a hitched rig is ended (its kept line dropped), `_followSize` its size and `_portal` set; a parked one only
logged. `Keeper.SceneChanged` keeps the follow while `_portal`; `Trailer.SceneChanged` keeps the guest keepers with
`PortalPending`. `FollowTick` builds it once the new car stands 1 s (`Spawn`, else `Beside`) and logs «portal: arrived in
'…', …». `Keep` reads the world first, so a trailer parked soon after arriving is kept under the new area.
`EnsureLoaded` adopts a 'FusionLevelLoader' line into the current area once.

**After review (0.0.19):** the area is latched by `Trailer.AreaKnown` – read at most once a second from 2 s after the world
began with this player's car there; placeholders (empty, Unknown, None, anything with loader or menu: `World.Placeholder`)
never count; after a scene change a name equal to the previous world's is taken only after 15 s and only when no portal
happened (a reload into the same area), else it keeps waiting and says so once. Until then every keep waits (the latest
queued, written once the area is known) and nothing is loaded; the «world:» line gives both names. An old
'FusionLevelLoader' line is adopted only when the ground from above confirms its coupling and wheels within 0.3 m in this
area (`OldLineFits`), else left for a later area, said once per area. `Mine.PortalTravel` runs guarded, the edge noted
after; a guest's trailer still waiting a minute after the portal is given up. If no real name arrives within 15 s of this player's car being there, the
world is kept and loaded under the old shared name 'FusionLevelLoader' («area unknown: keeping under the old shared name
…»); a real name arriving later in that world takes over (`AreaLater`), and its parked trailers' lines move to it once,
when the ground confirms their place (`Keeper.AreaRenamed`).

## 24. The test kit and its fixes (0.0.20)

[`test-plan.md`](test-plan.md): `tools/check.py` (build, `dotnet test`, versions, dashes, models, embedded files, bincheck
against both game builds), the unit tests (`tests/TestTrailer.Tests` on the Unity-free `src/TestTrailer/Pure/*.cs` and
`Model.cs`) and `tools/log_check.py LOG --route`. The extraction kept the behaviour; then:

- **A queued keep never crosses worlds.** `Keeper.SceneChanged` drops a keep still waiting for the area's name
  (`Pure/KeepQueue.cs`) and says so: «the keep waiting for the area's name dropped with its world (…); the file keeps its
  previous line». `KeepNow` writes a trailer whose objects are gone only from its settled pose kept in memory; measured,
  or with none, it refuses («not kept: the trailer's objects are gone …»).
- **Lamp levels** (`Pure/LampLevel.cs`, `Latest (69).log`: the reverse light read 0.28 for 0.3 s, then nothing): the first
  source that reads – the group's first light while on, the shader value in the LightsController's block, the shader
  value in the car's `PropertyBlockSetter` (`GetMaterialPropertyValue` at the group's `ShaderParameterID`), the
  controller's `AreHeadlightsOn` / `AreBrakingLightsOn` / `AreReverseLightsOn`, the car's gear for reverse – held 0.3 s
  (rises at once, falls 0.3 s after the last higher reading); each change of source logged (20 a group at most).
- **Hitched sticks:** across and along each ÷ the whole-system divisor as parked (`Gains.Shared`, `Gains.Parked` over the
  wheels' effective masses): two equal wheels stay ÷ 2; L's tandem (its wheels' effective masses differ) ÷ about 4.3
  instead of 4, so the wheels' sum on the smallest stays within ω·dt 0.5 and c·dt/m 0.5 (it reached 0.54). The stick line
  in the log gives both divisors and the worst sums.
- `AreaNames.Placeholder` matches whole names (ignoring case): FusionLevelLoader, MainMenu, Bootstrap, PersistentObjects,
  Unknown, None, the mod's own «?», and empty. A backup made in the same second as the last gets `_2`, `_3` … and stays
  ours (pruned and compared). Parked.cfg's «the previous file kept as .1» only when there was one.

## 25. The winch on a hitched trailer (0.0.21)

[`specs/23-winch.md`](specs/23-winch.md). `WinchRear` (one per keeper, `Keeper.LateTick` before drawing): while
`Rig.Hitched`, `Rig.RearInCar` gives the trailer's rear centre – (0, `Layout.LineY`, `Layout.Back` − 0.05) in the trailer's
space from its body's pose – in the car body's space; the car's `Winch/WinchAttachPoints/Rear` is set there by world
position (its rotation untouched). `RearPoints` (`Pure/WinchLogic.cs`) remembers the point's local position and rotation
the first time a car's point is moved and gives them back on `Release`: not hitched (unhitched, parked, removed, Shift+T
rebuilding, the car gone), hitched to another car (released first), `Keeper.SceneChanged` (then the originals are
forgotten), `Keeper.Quit`. `Measure.HitchOf` takes the point's original local position while it is moved, so a rebuild in
the same frame hitches where the car's own point is. `WinchPatch` patches `VehicleWinchSystem.ApplyAlongRope` by name in
`OnInitializeMelon`; its prefix finds the pulled body among the moved points (`WinchRear.Active`, by the car body's
instance id) and, where `WinchRedirect.Redirects` (host or alone, the towing car's body, `pB` within 0.5 m of the moved
point), sets `bodyB` to the trailer's body and `bIsDynamic` true and lets the game's method run. `WinchProbe` (once a
second over `Cars.Every`) says each winch's attach – `WinchIsAttached` rising, `IsStaticAnchor`,
`WinchedMovableObjectRigidbody`, `WinchedCarPlayerRef`, `WinchAttachPointInCar`, `WinchAnchorPoint`, the target's nearest
attach point – and its release.

## 26. Winch playtest fixes (0.0.22)

[`specs/24-winch-fixes.md`](specs/24-winch-fixes.md).
- **The Rear point:** `WinchRear` (static) with `RearRegistry<(Vector3, Quaternion)>`.
  - `Hold(rig)` runs from `Keeper.LateTick` while hitched. It moves the point when `WinchModes.Decide(hitched, own,
    other)` is `AtTrailer`, and otherwise calls `Back`. `own` is the towing car's `VehicleWinchSystem.WinchState` not
    `Disabled`, or a `ManualPointSelectionState`. `other` is any other tracked car's winch within its `MaxWinchRange` plus
    5 m. Both are read at most 4 times a second.
  - `Back(rig)` (`RearRegistry.BackBy`, only the mover's) is called first thing in `Rig.Park` and `Rig.Destroy`.
  - `Sweep` runs from `Mod.OnUpdate` and `OnLateUpdate` over `RearRegistry.Stale`.
  - `Trailer.SceneChanged` and `Trailer.Quit` call `SceneChanged` / `BackAll`.
  - Each rig has an `Id` and its car's `CarId`, read once.
- **Own winch:** the `ApplyAlongRope` prefix's `Own` logs the towing car's own winch once a second.
- **Put-back:** `Rig.Upright` goes through `FreePlace.Tries` with `FromAbove(…, force)` and `Room(…, carCounts: true)`.
  With no free place it sets `Rig.NoFreePlace`, and `Keeper.Park` ends the trailer through `EndOnFailure`.
  `Rig.ParkedCheck` puts a turned-over parked trailer back the same way.
- **The line:** `Keeper.EndOnFailure` takes the Parked.cfg line out (`KeptLine.Keeps` is false for a failure or no free
  place).
- **Held:** while `Rig.Held`, `TryHitch` refuses and `Hint` says why once per approach.

## 27. A light trailer rides softer (0.0.23)

[`specs/25-light-springs.md`](specs/25-light-springs.md).
- `Gains.Lightness(load)` is 0 at `HeavyLoad` (300 kg a wheel) and over, 1 at `LightLoad` (180 kg) and under.
- `Gains.SpringOmega(load)`, `Gains.BumpFrom(load)` and `Gains.Travel(travel, g, load)` follow it: 1.2 → 1.0 Hz, +0.04 →
  +0.06 m, the travel plus the extra sag.
- `Wheel` takes all three in its constructor; `Wheel.BumpFrom` is the wheel's own now, no longer a constant.
- Test: `GainsTests.LightWheelsRideSofter` – heavy wheels exactly as before, light ones 1.0 Hz and +0.06 m, the room over
  static the same for all, S light and M, L heavy as built.

## 28. A shorter log, a new trailer on a slope, the map icon's zoom (0.0.23)

[`specs/26-playtest-0022.md`](specs/26-playtest-0022.md).
- `Pure/TelemetryGate.cs`: `Quiet(car, trailer, air, stop, rollStop)` and `Write(quiet, wasQuiet, sinceWritten)`;
  `Rig` keeps `_telemetryQuiet` and `_telemetryWritten`. Tests: `TelemetryGateTests`.
- `Rig.MaxSpawnTilt` 40°, `MaxRollFix` 25°; `Keeper` logs a new trailer put on with the car leaning over 20° (route H7).
- `MapMark.Zoom` takes a cabin's icon from `MapView.mapIcons` first; `ZoomProbe` logs the zoom and the scales (route L10).

## 29. A shorter log while driving (0.0.24)

[`specs/27-log-every-5s.md`](specs/27-log-every-5s.md).
- `TelemetryGate.MovingEvery` 5 s; `Rig`'s telemetry keeps its counters until a line is written and says «this line
  covers N s»; quiet is judged on the second's own counts (`_airAt`, `_stopAt`, `_rollStopAt`), the fewest steps in a
  second on `_stepsTotalAt`.
- `Ghosts` (a guest's own car): the same gate, «in the last N s».
- `WinchRear.Hold` returns when the car is no longer alive.
- Tests: `TelemetryGateTests.EveryFiveSecondsMovingThirtyStanding`.

## 30. The trailer's own winch points (0.0.25)

[`specs/28-trailer-winch-points.md`](specs/28-trailer-winch-points.md).
- `Hooks.cs` (`TrailerHooks`): `Make` from `Rig`'s build (host rigs and drawn copies), `Remove` in `Rig.Destroy`, `Frame`
  from `Mod.OnLateUpdate` (the points after their trailers, the ropes' anchors after the points), `Near` (host rigs only)
  and `NearAny` (the probe), `IsHook` (never ground in `Rig.IsGround`).
- `WinchPatch.Prefix`: a static anchor near a point – `Rig.WinchPull`, `TrailerHooks.Hold`; `Rig.WinchPulled` turns the
  parked wheels' handbrake off (`ParkedStep`).
- `Keeper.LateTick` no longer calls `WinchRear.Hold`; `WinchRear`'s put-back and sweep stay for safety.
- `WinchHookLogic` (Pure): the points' offsets, the match distance, `Share`. Tests: `WinchTests.HookShareByMass`,
  `WinchTests.HooksOnEverySize`.

## 31. The drawn rope follows the point (0.0.26)

[`specs/29-winch-rope-follows.md`](specs/29-winch-rope-follows.md).
- `TrailerHooks.Scan` (4 Hz, every machine) and `Follow` (every frame): `WinchAnchorPoint` on the host
  (`WinchPatch.Physics`), the winch's `dummyRigidbodyAnchor` everywhere; `TrailerHooks.HasRope(rig)`.
- `Rig.OnRope`: `ParkedStep`'s handbrake, `StandsFrame(!OnRope)`, `Jockey.Rolling`.

## 32. The rope-end body kept apart, the force capped (0.0.27)

[`specs/30-winch-dummy-apart.md`](specs/30-winch-dummy-apart.md).
- `TrailerHooks.KeepApart` / `Together` (the winch's pointer → the dummy's colliders and `Rig.Box`), `IsRopeDummy` in
  `Rig.IsGround` and `Rig.Room`.
- `WinchPatch.Prefix`: `WinchHookLogic.Capped(wanted, maxTension, share)`. Test: `WinchTests.HookForceCapped`.

## 33. Hitching on a rise (0.0.28)

[`specs/31-hitch-height-by-pitch.md`](specs/31-hitch-height-by-pitch.md).
- `Pure/HitchLogic.cs`: `HeightLimit(Layout.AxleZ)` (12°, at least 0.25 m), `CloseSeconds(gap)` (0.5 s per 0.25 m).
- `Rig.HitchHeightLimit` in `Keeper.TryHitch`, `Keeper`'s hint and `Ghosts`' hint; `Rig._closeSeconds` for the joint's
  closing. `Keeper.HitchHeight` (0.25 m) is no longer used for a parked trailer. Tests: `HitchLogicTests`.

## 34. On a rock, not gone (0.0.29)

[`specs/32-stranded-not-removed.md`](specs/32-stranded-not-removed.md).
- `Pure/Stranded.cs`: `Stranded.Falling` in `Rig.Check` and `Rig.ParkedCheck`; `UprightTries` in `Rig.Upright` (no place:
  `NoPlace`, put back: `PutBack`) and `Rig.ParkedCheck` (`Due`). Tests: `StrandedTests`.
- `Rig.NoFreePlace` removed; `Keeper.Park` no longer ends a trailer for it.

## 35. The jockey wheel's leg, the anti-roll link (0.0.30)

[`specs/33-jockey-level-anti-roll.md`](specs/33-jockey-level-anti-roll.md).
- `Pure/JockeyLogic.cs`: `ArmRest`, `LevelRest`; `Jockey.Level`; `Rig.ParkedStep` levels after a rope (`_ropeWas`) or a
  push (`_jockeyArmedAt`), the let-go after a put-back levels too.
- `Gains.AntiRoll(load)`, `Wheel.AntiRollRate` / `AntiRollForce`, `Rig.AntiRoll()` before each wheel step (hitched and
  parked). Tests: `JockeyAndRollTests`.

## 36. The jockey wheel's leg at the ball's height (0.0.31)

[`specs/34-jockey-stance.md`](specs/34-jockey-stance.md).
- `JockeyLogic.StanceRest`, `Jockey.Stance` (replacing `Level`); `JockeyLogic.MovedFar` 2 m, `SettleAfterKey` 5 s
  (`Rig._parkedAt`). Test: `JockeyAndRollTests.StanceHoldsTheCouplingAtTheBallsHeight`.

## 37. The jump guard (0.0.32)

[`specs/35-jump-guard.md`](specs/35-jump-guard.md).
- `WinchPatch.Prepared` (postfix on `PrepareAttachToStaticAnchorPoint`) → `TrailerHooks.KeepAllApart`.
- `Pure/JumpGuard.cs`; `Rig.ParkedCheck` keeps `_guardPos` a frame back and puts the trailer back at `_settledBase` /
  `_settledRot` («put back after a jump», the jockey wheel's leg at its stance). Test: `StrandedTests.JumpIsAFault`.

## 38. The winch's pull-through (0.0.33)

[`specs/36-winch-pull-through.md`](specs/36-winch-pull-through.md).
- `Pure/WinchBoost.cs` (`Step`, `Share`), `Rig.Boost` / `Rig.BoostTold`; `WinchPatch.Prefix` raises the share by it
  before `WinchHookLogic.Capped`. Tests: `WinchBoostTests`.

## 39. The frame-rate line (0.0.34)

[`specs/37-perf-line.md`](specs/37-perf-line.md).
- `Perf.cs` (`PerfProbe.Frame`, `AddUpdate`, `AddStep`), `Mod.OnUpdate`/`OnLateUpdate` timed, `Rig.Step` → `StepInner`,
  `TrailerHooks.Count`; `tools/log_check.py` `perf_summary`.

## 40. Trees see-through over the trailer (0.0.35)

[`specs/38-see-through.md`](specs/38-see-through.md).
- `SeeThrough.cs` (`SeeThroughPatch`, a postfix on `GlobalCapsuleMask.Update`), `Pure/SeeThroughLogic.cs`,
  `TrailerHooks.Rigs()`. Tests: `SeeThroughTests`.

## 41. The first build on the beta (0.0.37)

[`specs/39-first-build.md`](specs/39-first-build.md).
- `Pure/BuildClock.cs` (`FirstStep.Silent`, `BuildClock`), `Rig.Built`, `Rig.Lap` in `Create`, `Build` and `Looks`;
  `Check`/`ParkedCheck` from the build's end; `tools/log_check.py` «builds timed». Tests: `BuildClockTests`.

## 42. The map icon as big as the game's icons (0.0.38)

[`specs/40-map-icon-size.md`](specs/40-map-icon-size.md).
- `MapMark.SizeUp`, `MapMark.Width`, `Pure/MapSize.cs` (`MapSize.Factor`). Tests: `MapSizeTests`.

