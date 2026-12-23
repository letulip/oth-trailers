# 53 – the author's new parts on M and L (Overland Trailers 0.0.54)

The owner, 11 December 2026: the awning's long bag on M and L, the reflectors all round, the changed rear of L, the new
windows. The models are the author's of 10 December (`models/source`, not in git), from which 0.0.46 took only what
unfolds.

- **M**: the awning's bag on the left wall; eight reflectors; the front window; a second, large hatch on the left; the
  kitchen's hatch with a painted front; the door with its handle; the dark strip along the bottom of the sides.
- **L**: the bags on the left wall and over the rear; ten reflectors; the rear's dark recess at the bottom, the warning
  triangle in it; the front window and panel; a large hatch on the left, a lower one on the right; the windows, the
  door with its handle. The spare wheels hang 5 cm lower, clear of the rear bag.

Left as they were: M's number plate and its reversing lamp's place, which the author took off and moved.

`tools/author_parts.py` puts them into `Models/M.bin` and `L.bin`. The models' layout stays, for the liveries lie on it:
what is of a wall's colour carries on the wall's own uv, so a stripe goes over a door as over the wall; the rest goes to
parts named `PLAIN_...`, with no livery and no shadow map. The shadow map is baked anew on the same layout. After it come
`tools/bake_fold.py` for that size and `tools/snow_scale.py`.

## To check in the game

- [ ] M and L: the bag on the left wall (L: over the rear too), folded and unfolded; the cloth comes out of it.
- [ ] The reflectors round both; L's rear; the windows, hatches and doors.
- [ ] Every livery: it goes on over the doors and the hatches; the bag, the reflectors and the dark parts keep their own.
- [ ] Dirt and snow on the new parts as on the rest. L's spare wheels clear of the bag.
