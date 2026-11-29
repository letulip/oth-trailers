# 15 – Fixes from the playtest of 0.0.11 (TestTrailer 0.0.12)

The owner played 0.0.11 (`Latest (64).log`) and asked for five things.

1. **The drawbar in one piece.** It was two rods overlapping at the bend and a box for the coupling head: seams and
   corners poking out. Now one square tube swept along rail front → step start → step end → coupling, mitred at each bend
   (a shared ring, nothing overlapping), the head the same tube 0.12 m wide after a 0.03 m taper, both ends capped.
2. **No sliding sideways.** Parked, the jockey wheel pushed only along the ground's normal: on a side slope the nose slid
   downhill round the braked axle (Parked.cfg rewritten «the parked trailer moved» for two minutes). It gets a stick point
   both ways in the ground's plane (grip 0.7 of its load, sliding 0.55). Hitched with the car standing, a wheel reported
   sliding in 63 of 137 standing seconds with 0.06–0.1 m/s of lateral slip: the stick spring and damper (3 Hz,
   critically damped on the wheel's load, explicit at 50 Hz) were too stiff for the much smaller mass the body really
   offers at a contact (it rolls and yaws), c·dt/m about 1.5. As the bump stop in spec 04: the stick springs now on the
   effective mass at each contact, across and along (1 / (1/M + Σ (r × n)ᵢ² / Iᵢ), shared by the wheels, parked by the
   wheels and the jockey wheel), ω·dt ≤ 0.5 and
   c·dt/m ≤ 0.5. Proof in the log: «standing: drifted x cm in the last minute (y cm sideways), wheels sliding n of m steps»
   once a minute for a standing hitched trailer (the car under 0.1 m/s) and a parked one (and when a parked one wakes).
3. **The car's dirt on the trailer.** The car's shader takes its dirt, wet and damage amounts from the game's
   PropertyBlockSetter through the car renderers' property blocks. A probe at hitching lists the car body shader's
   properties (named by the game's own ids where they match) and what its block holds; every 2 s while towing every
   Float, Range and Vector the block holds is copied onto the trailer's model and frame – never the livery, textures,
   colours, masks, lamps or fade. A change over 0.02 is logged. Parked, it stays as dirty as it was.
4. **Removing a parked trailer.** Ctrl+T twice within 3 s existed, but the owner never found it. Parking says «Trailer
   parked: T – hitch, Ctrl+T twice – remove»; within 15 m of it the line comes once per approach (again after more than 25 m away, or a new park). The probe
   now reads Ctrl and Shift in every map too (the bindings' maps from the asset's JSON) and says whether driving binds
   them; our keys read the keyboard itself, so a game binding there would act as well, not take them.
5. **The map icon.** The grey square was the prefab's empty sprite. The owner's `Icons/trailer.png` is embedded, loaded
   into a sprite and set on the icon, black on its white background, at the prefab's size.

6. **A kept trailer sunk into the ground** (`Latest (64).log`, `(65)`). On leaving the world the car vanished first; the
   trailer was parked again and kept while the world was being torn down, 2 m under the ground, and on loading its own
   rays started under the terrain, so it was held for good. Now only a settled pose is kept when the car goes, the world
   goes or the game ends (asleep, or still a second with its wheels on the ground); T's unhitch keeps the pose as it is.
   Loading, and a held trailer, look for the ground from above (30 m up, 60 m down) and put the trailer on it when the
   kept height is under it or more than 0.3 m off.

7. **The jockey wheel like a real one** («чёрный ободок небольшого радиуса по внешней кромке»): a grey hub (radius
   0.075 m, a little wider than the tyre so its face shows) in a black tyre ring out to 0.12 m with chamfered edges, 16
   sides; on the guests' drawn copies the same.
8. **The rear corner stands go down when parked.** The model's posts and feet are out of the body mesh (OTHM v4,
   Model.Stands) and drawn by the mod in the model's Alu colour, each with a collar where the post passes the rear bar.
   Hitched they stand as baked (raised). Parked, once the trailer has stood still a second (or sleeps), each post slides
   down at 0.25 m/s until its foot meets the ground under it, at most its length less 5 cm; hitched again they go up in
   0.4 s. Down, each is a corner steady: a compression-only spring along the ground's normal with no preload and a stick
   point in the ground's plane (0.7 / 0.55), its gains shared with the braked wheels and the jockey wheel (÷ wheels + 1 +
   stands) within ω·dt ≤ 0.5 and c·dt/m ≤ 0.5, forces only in the physics step and none asleep. A foot without ground in
   reach carries nothing. Nothing new is kept: loaded, they go down again once it is still. A guest's drawn copy lowers
   them (looks only) once the host lists it parked.

## Run

Park on a side slope for two minutes: the «standing:» lines say under a centimetre and no slides; hitched and standing,
the same. Drive through mud: «dirt: … → …» lines and a dirty trailer. Park, read the line, Ctrl+T twice next to it and
far away; T puts a new one. Open the map: the owner's icon. Send `Latest.log`.
