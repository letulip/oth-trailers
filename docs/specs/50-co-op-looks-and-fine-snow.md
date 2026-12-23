# 50 – co-op: the livery, the unfolding; and finer snow (Overland Trailers 0.0.52)

From the owner's playtest, 11 December 2026: «снег на прицепе получился слишком крупный»; «в мультиплеере цвет не видно у
друзей»; «трейлер у товарища не раскрывается в лагере, а палатка раскрывается», while the friend's camp unfolded the
owner's own trailer.

## The livery

Chosen with «]», it was put on this game's own trailer and told to nobody. Now each player's message in the room has
`paint=<size>:<livery>,…`, and every game puts it on that player's trailer, hitched or parked (`Finishes.UpdateOthers`,
`Pure/PaintNames.cs`). A picture of the player's own (a PNG in `UserData/TrailerLiveries`) is told by its name: a friend
who has the same file sees it, another sees factory sand, and the log says so. Everyone needs 0.0.52; an older version
neither tells nor draws it.

## The unfolding

A guest's copy of a hitched trailer is moved by its look alone, its root object staying where it was hitched. The camp
looked at the root, so to the guest's game its trailer was not at the fire: it stayed folded, and was not counted in place
of a ground tent. The host's trailers have a body that moves, so the host's own unfolded. Now the place it is drawn at is
looked at (`Rig.Place`): at the camp, for the ground tents, and for the trailer's tools.

Two more on the way there:

- Its speed was taken from one frame to the next, and over 1.5 m/s it was folded till that camp ended. A 3 cm correction
  of the guest's car was enough. Now over a quarter of a second, and after a jolt it opens again.
- Another player's trailer opened only where this game found room for it as well. Its owner's game has looked already.

## The snow

The car shader lays snow, dirt, sand and dust by noise at UV0 × `_Tiling_Offset`. A metre of the Protector's side is 0.158
of its texture; of the trailers' 0.12 (S), 0.078 (M) and 0.048 (L), so the patches came up to two, two and three times the
car's. The layout itself stays: the liveries and the shadow map are drawn on it. `_Tiling_Offset` is read for nothing else,
so each part of a model has its own (`Pure/SnowScale.cs`, found by `tools/snow_scale.py` from the models and the shader's
own arithmetic), and the car's is no longer copied over it. Two parts with two very different scales in one are drawn as
two; the triangles that unfold stay in the first, in their numbers.

The S's tent cover stays streaked: its layout is stretched 25 to 1, and the tent takes the part whole.

## To check in the game

- [ ] Two players on 0.0.52: each sees the other's livery, changed while driving, hitched and parked.
- [ ] A guest's trailer at a camp, hitched: unfolds on both screens, and no ground tent is put up for that player.
- [ ] Snow and mud on S, M and L beside the car: patches of one size.

The log says `liveries:` and `unfolding: camp:`.
