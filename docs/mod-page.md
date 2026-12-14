# OverlandTrailers – Overland Trailers (Nexus: Hitch'n'Tow, mods/177)

Texts for Nexus. The kit for the page – these texts, the archive, the pictures and the owner's list – is in
`preview/nexus/OverlandTrailers` (not in git). Category Gameplay; tags Gameplay, Models/Meshes, Textures, AI-Generated
Content and AI Media; requirement MelonLoader (off site). The models are by MordecaiRSA.

## Short description (305 characters)

```text
Co-op compatible! Overland Trailers – hitch a camping trailer to any car and take it off-road: three sizes with working suspension, lights and brakes. In camp they unfold: a tent, or a pop-up roof with an awning and a kitchen. Six liveries, campfires and repair kits on board. Nothing goes into your save.
```

## Full description

```text
Overland Trailers

Wouldn't it be great to bring a camper along, right off the road? Press T and a trailer stands behind your car. Tow it through the mud, unhitch it where you like, unfold it and make camp.

Main features
- Three trailers, for any car: the small one, 2.7 m long and 400 kg; the medium one, 3.3 m and 800 kg; the big one, 5.1 m and 1400 kg on two axles.
- A real trailer, not a decoration: its own weight and suspension, tyres with your car's grip on every ground, brakes that work when it pushes on the hitch. It sways, leans and can turn over if you hurry.
- It belongs to your car: the car's own wheels, spare and mud flaps, tail, brake and reversing lights that follow the car's, dirt, snow and scratches that come with the trip, ruts in the mud behind it.
- It unfolds. The small one opens a roof tent with a ladder; on the medium and the big one the roof goes up on its canvas and an awning comes out on two legs. A kitchen slides out of all three. In camp they open by themselves, or press [ when you stand still.
- The trailer is your bed: in camp nobody sleeping in it needs a ground tent.
- Supplies on board: campfires (3, 4 and 6 by size) and repair kits (2, 3 and 5), on the game's own tools screen, without taking a slot in your car. Restocked at points of interest and cabins.
- Six liveries, changed with ]: factory sand, chalk white, brick red, forest green, graphite and sand stripes. Or paint your own: put a PNG into UserData/TrailerLiveries/S, M or L.
- Leave it anywhere: a parked trailer stands on its handbrake and jockey wheel, has an icon on the map and is still there the next time you play. Any winch can be hooked to it.

Keys (while driving)
- T – put a trailer behind the car; unhitch and park it; hitch it again: back up to it until "T – hitch" shows.
- Shift+T – the next size.
- Ctrl+T, twice – take the trailer away.
- [ – unfold and fold.
- ] – the next livery.
The keys can be changed in UserData/MelonPreferences.cfg: Key under [TestTrailer], Key under [OverlandTrailerTent], CycleKey under [TrailerLiveries].

Hitching distance – HitchReach
- By default the tow ball has to come within 30 cm of the trailer's coupling for "T – hitch" to show.
- To hitch from further away, open UserData/MelonPreferences.cfg and change HitchReach under [TestTrailer]: in metres, from 0.1 to 1. For example, HitchReach = 0.5 hitches from 50 cm.
- The line appears in the file after the first start of the game with the mod.
- In co-op each player's own setting counts.

Getting started
1. Install MelonLoader 0.7.x for Over the Hill (the mod is built with 0.7.3 github.com/LavaGang/MelonLoader/releases/) and launch the game once so it can set itself up.
2. Put OverlandTrailers.dll into the game's Mods folder.
3. Stop on level ground with some room behind the car and press T.

Important
- Co-op: every player needs the mod, the same version of it. You see each other's trailers, their liveries, and how they unfold. If the host doesn't have the mod, there is no towing in that session.
- Your save: the mod never reads or changes it, so it can be taken out at any time. To be on the safe side it copies the save folder into UserData/TestTrailer/Backups at each start of the game and keeps the last five copies.
- The awning, the raised roof and the kitchen are for the look: nothing bumps into them, and you can't walk in.
- TrailerTools = false under [TestTrailer] takes the campfire and the repair kit off the tools screen; TrailerNights and TrailerRepairKits set how many there are.
- One file for the current game and its December 2026 public beta. A game update may break the mod until it is updated.
- The trailers' 3D models are used with their author's permission and may not be reused without it.
- Windows only. Not affiliated with Funselektor; the game belongs to Funselektor.

Many thanks to MordecaiRSA for the trailers' 3D models.

Huge respect and thanks to Funselektor for Over the Hill – a wonderful game that we love to play. Everything here is built on their work.

If you like it – endorsement would be most appreciated! =)

News from the workshop, plans and your requests – on my Patreon, all open to everyone: [url=https://www.patreon.com/letulip]https://www.patreon.com/letulip[/url]
Новости мастерской, планы и ваши заявки на русском – на Boosty, всё открыто для всех: [url=https://boosty.to/letulip]https://boosty.to/letulip[/url]

P.S. MelonLoader's own log can show a red error "Exception while Contacting RemoteAPI Host (https://api.melonloader.com/…)" when MelonLoader cannot reach its server, a yellow warning "Class::Init signatures have been exhausted, using a substitute!" on every start, and "Failed to restore … fields/methods" after a game update. They come from MelonLoader itself, not from this mod, and do not stop it: every version here is played in the game before it goes up. If something does go wrong, please attach MelonLoader/Latest.log to a bug report.
```

## Changes

```text
0.0.55 – A setting for how close the tow ball must come to hitch: HitchReach, 30 cm by default (was 20 cm), from 0.1 to 1 m. A trailer no longer comes off the hitch when the car only noses down over a crest or climbs a steep bank – only when the car or the trailer lies on its side or roof. A trailer that tumbles into a hill or a rock no longer stays stuck there: it is put on the ground on top. With every tool slot of the car empty, the tools screen's stick now reaches the chains, the jerry can and the trailer's campfire and repair kit. A T pressed again right after the trailer hitches no longer parks it: within 1.5 s it stays on the hitch. The lines on the screen and the settings' comments in Simplified Chinese while the game is in it (a first draft). A trailer falling off a cliff lands below instead of coming back on top, and is never put back inside your car; it stays on the hitch while the car hangs on its winch past vertical.
0.0.54 – First release: three trailers for any car, with suspension, brakes and lights of their own; a tent on the small one, a pop-up roof and an awning on the medium and the big one, a kitchen in all three; six liveries and your own PNGs; campfires and repair kits on board; parked trailers kept between sessions and shown on the map; co-op.
```

## Not checked in the game yet

- 0.0.55: HitchReach set to another reach, alone and as a guest; a trailer under the hill or inside a rock put on top (spec 55); the Chinese lines (spec 58); the trailer staying on the hitch when the car noses off a cliff (spec 59).
- 0.0.54 on the current game: played on the December 2026 beta only (the gate finds every game member it names in both).
- The repair kit's restocking: no line of it in the logs.
- A portal with a trailer on the hitch; a host without the mod; a player without the mod in the session.

Checked in the game with 0.0.55 by the owner alone (13–14 December 2026, Latest (109).log and Latest (112).log) and in
co-op as the host and a guest (13 December 2026, both logs read): no warnings and no errors of this mod; hitched with
17 and 27 cm to go at the 0.3 m default; T pressed again right after hitching kept the trailer on the hitch (twice); the
car down its winch past vertical kept the trailer on the hitch; a trailer pushed off a cliff's edge and one that went
off it with the car landed below and stayed there, neither back on top nor inside the car; with every tool slot empty
the stick reached the trailer's things; a host's S came off once lying on its side in a fast turn and was put back on
its wheels; a guest's M hitched and was removed three times, and the guest saw the host's S in its livery.

Checked in the game with 0.0.54 by the owner and friends in co-op on the December 2026 beta (11 December 2026, the owner's
Latest (101).log as a guest and as the host, a friend's log as a guest and alone, both read): no warnings and no errors of
this mod; all three sizes hitched, unhitched, parked and kept; liveries seen by the others; M, L and S unfolding, by key
and at a camp; campfires out of the S and the M; two trailers turned over and put back on their wheels.
