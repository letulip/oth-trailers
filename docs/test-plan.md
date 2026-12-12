# Test plan – TestTrailer

How a version is checked: first by machine, then by one playtest route in the game, then by the log of that playtest.

## 1. By machine – before every playtest

```
python3 tools/check.py
```

It builds the mod in Release (0 warnings), runs the unit tests (`dotnet test` from the repo root), checks that Mod.cs's
MelonInfo, README's «What it does (x)» and the top History entry name one version, that README.md and docs/ use the
short dash only, that every `Models/*.bin` is the OTHM version `Model.cs` reads, that the built DLL embeds every model
and icon byte for byte, and runs `tools/bincheck` of the oth-long-protector repository against `ref/Il2CppAssemblies`
and `ref/Il2CppAssemblies_beta_2026-11-17` (every game member the DLL names is there). PASS or FAIL per item; exit 1 on
any FAIL.

The unit tests (`tests/TestTrailer.Tests`, xUnit) need no game: they compile the mod's Unity-free sources
(`src/TestTrailer/Pure/*.cs` and `Model.cs`, which the mod compiles too) and cover:

- **Parked.cfg** – the line round trip (8 fields, a guest's 9th), bad lines refused, profiles and owners kept apart,
  `.1`…`.5` copies only on park, hitch or remove or every 10 minutes, an empty, garbled or foreign file set aside as
  `.bad-<date>` with the newest readable copy used, a bad line skipped and the rest kept;
- **area names** – placeholders never a name, the first real one chosen, when an area is known (the portal lag, a reload
  into the same area, the old shared name after 15 s), when an old `FusionLevelLoader` line is adopted;
- **backups** – a copy as it is (bytes and times) with the sources untouched, no new copy when nothing changed, 5 kept
  plus the oldest one at least 7 days older, only our stamped folders deleted, a folder over 500 MB skipped, linked
  folders left out – all on temporary folders;
- **layout** – every size with its author's body on hitches from 0.30 to 1.25 m and small, standard and big car wheels:
  the drawbar at least the size's own, 11 % on the ball, the axles where the model's arches are, the 4" lift only past a
  0.40 m step, `StepFits`, the tandem's spacing;
- **gains** – the stick points hitched and parked (with their shared divisions), the shocks and the bump stop, on the
  effective masses at every contact, at 50, 60 and 30 Hz: within ω·dt 0.5 and c·dt/m 0.5 (the bump stop by design ω·dt
  0.9 and a per-step limit);
- **overrun brake** – a 0.1 s bump spike never brakes, a sustained push brakes 0.3 s after it crosses the line, reverse
  lets go at once, a wheel in the air over 0.1 s fades it out, an unread force lets go, off under the off line;
- **models** – S, M and L read at the version `Model.cs` expects, sane measures, the lamp lenses, two rear stands, an
  ambient-occlusion PNG that decodes.

## 2. The playtest route – solo, about 25 minutes

Start with the log cleared (a fresh game start). Each step says what to do, what to look at, and the id of the log
line that proves it was played (`tools/log_check.py LOG --route` lists them seen or missing). The times are a guide.

### Hitching (3 min)

| Id | Do | Look at |
|----|----|---------|
| H1 | Stand the car on flat ground, press **T**. | The trailer appears behind the car on its wheels, the drawbar meeting the hitch. |
| H2 | **Shift+T** twice, then once more back to the size you want. | Each size rebuilt in place, never inside the car. |
| H4 | Drive off at walking pace and press **T**. | «Not unhitched: the car is moving» – it stays hitched. |
| H3 | Stop, press **T**. | Unhitched and parked: the jockey wheel comes down, the stands lower. |
| H6 | Back up to within about 0.5 m of the coupling, press **T**. | Not hitched, the message says how far. |
| H7 | Stand the car across a slope where it leans 25–35°, press **T**. | The trailer appears behind the car (refused only past 40°). |
| H8 | Right after starting the game, the first trailer of the run: **T** (on the beta too). | It stays on the car, even if the game stops for seconds as it is built; the log has «build: … the first of this run, N ms: …» with the slowest steps first. |
| H5 | Back until «T – hitch» shows, press **T**. | Hitched again, no jump of car or trailer. |
| H9 | Park on flat ground and on a slope (**T**), stand by 60 s; if it shakes or slides, press **F11** at once. | It stands still within a second or two, no rocking to the sides; the log has «calmed» in the first lines and «settling: done after 60 s … first asleep at +…» and, if it moved, «settling: +… turns back … slid: …» lines, the mark's line after F11. |
| H10 | Park across a steep side slope and on a nose-down slope; then push the parked trailer with the car; then put a winch rope on it and pull. | It stays within a few cm on the slope and is pushed or pulled only by a real force, staying where it was left; the log has «handbrake: a joint holds it», the settling lines a «joint» under a few cm, «the joint let go: a rope pulls it» on the rope. With `JointHandbrake = false` it behaves as 0.0.42. |
| H11 | With a mod that moves cosmetics, lay the car's rear spare down in its bed, then **T**. | The trailer's spare stands upright on its back, the outer face out; the log has «upright on the trailer, its pose on the car not read». |
| H12 | On each car new to the trailer: **T**, a minute with turns and reversing, **T**, back up, **T**. | It hangs on the car's rear, upright and calm; the log has «car check: all as it should be». |
| H13 | With a mod that moves cosmetics, move the fitted tow bar into the bed, then **T**. | The trailer hangs on the car's rear, not in the bed; the log has «moved by a mod, not used». |
| H14 | With the trailer hitched, fit a tow bar or other tyres at the mechanic. | What the coupling does; **T** twice puts it right. |
| H15 | Park M, then L, on level ground and press **[**; press it again. | The roof goes up on its canvas, the drawer slides out, the awning comes out and its legs reach the ground; all of it back the same way; the log has «unfolding». |
| H16 | The same on a slope, beside a tree, and with a livery on. | The legs reach the ground or the game says why it will not open; the lid and the hatch wear the livery. |
| H17 | S: **[**. | The tent as before, and the front box on the right side slides out with a kitchen. |
| H18 | Fit mud flaps at the mechanic, **T**; drive over bumps; change them with the trailer hitched; take them off. | The same flaps behind the trailer's wheels, swinging, clear of the tyres; changed and gone with the car's; the log has «mud flaps:». |
| H19 | Park on a steep slope, pull the trailer with the winch, let go of the rope; do it again nose up the slope. | It stops or slides, never over its axle or into the ground; the log has «taking hold over 1.5 s» and no «put back where it last stood». |
| H20 | Unfold a parked M or L, hitch it, drive off. | It stays unfolded on the hitch and folds as it drives off; the livery is on it at once. |
| H21 | Park the trailer, let it snow, the car beside it. | Body, wheels and spare go white with the car; the log has «parked in the weather». |
| H22 | The tools screen with the trailer hitched, then parked by the car: the campfire, the repair kit. | The icons after the game's tools with their numbers; each use takes one off, the car's own tools stay; the log has «trailer tools:». |
| H23 | Use up the repair kits, press again; drive to a point of interest. | Dimmed, and the game says why; restocked there. |
| H24 | Two players on 0.0.52 or later: change the livery («]»), hitched and parked. | Each sees the other's. |
| H25 | Two players on 0.0.54: the guest tows over bumps and follows the host's trailer. | The wheels of both go up and down on the guest's screen. |
| H26 | M and L, every livery, folded and unfolded. | The awning's bag, reflectors, windows and doors are there; the livery goes on over doors and hatches. |
| H25 | A guest with its trailer hitched, at a camp. | Unfolds on both screens; no ground tent for that player. |
| H26 | Snow and mud on S, M and L beside the car. | Patches of one size. |

### Driving (8 min)

| Id | Do | Look at |
|----|----|---------|
| D1 | Drive over bumps and a rough track at 30–40 km/h. | The trailer follows without bouncing off the ground or kicking the car. |
| D2 | Drive across a side slope of about 25°. | It leans, stays on its wheels, no creeping sideways. |
| D3 | Go down a hill and turn at the bottom, braking. | The trailer does not push the car round; the brake lamps light. |
| D4 | Reverse 10 m. | The trailer does not brake against the car; the reverse lamp lights. |
| D5 | Drive through water. | The trailer gets wet as the car does. |
| D6 | Drive through mud. | Mud on the trailer; tracks behind its wheels (L6). |
| D7 | Drive through snow. | Snow on the trailer; tracks in the snow. |
| D8 | Drive on sand. | Sand on the trailer. |

### Parking (4 min)

| Id | Do | Look at |
|----|----|---------|
| P1 | Park on a slope (**T**) and wait a full minute beside it. | It does not creep or slide; the stands carry the back. |
| P2 | Look at the back of the trailer. | Both stands lowered to the ground. |
| P3 | Look at the coupling. | The jockey wheel on the ground, the coupling at the ball's height. |
| P4 | **Ctrl+T** twice near it. | Removed; the map icon goes. Put a new one behind the car (**T**) and park it again. |
| P5 | Drive more than 200 m away. | «Your trailer is parked … m away (Ctrl+T removes it)» on the screen when you come back into the world. |
| P6 | In another area (after E4), **Ctrl+T** twice. | «Trailer removed»: the line kept for the other area goes. |

### Events (5 min)

| Id | Do | Look at |
|----|----|---------|
| E1 | With the trailer hitched, use the game's recover. | The trailer parks where it stood (it is not dragged along). |
| E2 | With the trailer hitched, fast travel. | The trailer follows the car and is hitched behind it at the new place. |
| E3 | With the trailer hitched, drive through a portal. | In the new area the trailer is behind the car, hitched. |
| E4 | Park the trailer, go through a portal alone, come back. | It stays parked in its own area, where you left it. |
| E6 | Tip the trailer over on a steep slope (or drop it off a ledge). | Parked and put back on its wheels where it lay. |
| E5 | Park it, quit to the menu, load the same profile. | It is built where it was, on the ground. |

### Looks (3 min, mostly during the steps above)

| Id | Do | Look at |
|----|----|---------|
| L1 | Drive at night or with the lights on. | Tail lamps lit with the car's. |
| L2 | Brake. | Brake lamps brighter. |
| L3 | Reverse. | The reverse lamp lit. |
| L4 | After mud, dust or snow on the car. | The trailer as dirty as the car. |
| L5 | Hit something with the car. | Scratches on the trailer as on the car. |
| L6 | In mud or snow, look back. | Tracks behind the trailer's wheels. |
| L7 | Open the map. | The trailer's icon in your player colour. |
| L8 | Zoom the map in and out, out to the closest zoom. | The icon is as big as the game's round icons beside it (cabins, mechanic) at every zoom; the log has «map icon: sized as the game's: …». |
| L9 | Compare the icon with where you parked. | It sits where the trailer is. |

### Saves (2 min)

| Id | Do | Look at |
|----|----|---------|
| S1 | Before playing, look at `UserData/TestTrailer/Backups/`. | A folder with this start's date (or none new if nothing changed). |
| S2 | After quitting with a parked trailer, open `UserData/TestTrailer/Parked.cfg`. | One line for your profile in this area. |
| S3 | – | The log's «world:» line names the area, not `FusionLevelLoader`. |
| S4 | Load the profile and go to another area. | No trailer there; «0 parked here» in the log. |

## 3. Co-op – two players, both with the mod

| Id | Do | Look at |
|----|----|---------|
| C5 | The guest joins the host's game. | The host's log names the player and that they have the mod. |
| C1 | The guest presses **T** in the guest's car. | The guest's log: «host flag seen»; the trailer appears behind the guest's car. |
| C2 | Both tow, the guest drives behind the host. | Each sees both trailers, following their cars. |
| C3 | The guest parks; the host backs up to the guest's trailer and presses **T**. | It is the host's now; the guest has none until **T**. |
| C4 | Both go through a portal with trailers hitched. | Both trailers in the new area behind their cars. |
| C6 | The guest leaves while towing. | The host parks the guest's trailer where it stood. |
| W1 | Park a trailer, aim the winch at its drawbar (front point) and pull. | The rope hooks on the drawbar; the trailer rolls toward the car, its handbrake off while pulled; parked again where it stops. |
| W2 | The same on the middle of the trailer's back (rear point). | The rope hooks there and pulls the trailer by its back. |
| W3 | Hitched: another car winches the trailer's rear point. | The trailer and its car are pulled together. |
| W4 | Hitched: hook something to the towing car's rear bumper. | The rope starts at the car's own rear point (it no longer moves to the trailer). |
| W5 | A guest winches a parked trailer (its own or the host's). | It hooks on the guest's screen and the host pulls the trailer. |

## 4. The log

```
python3 tools/log_check.py "Latest (N).log" --route
```

Says the version, TestTrailer's warnings and errors, the game starts and worlds, the driving seconds, wheels in the
air, the overrun brake on, the largest hitch force, rollovers, detaches with their reasons, trailers held and never
let go, loads placed from above, where Parked.cfg's writes came from, portal and follow events, tracks pressing, dirt
and damage reaching the trailer, the map icon lines and the lamps; with `--route` each step above seen or missing.
