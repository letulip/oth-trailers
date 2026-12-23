# 51 – the S trailer's left rear box takes the paint (Overland Trailers 0.0.53)

The owner, 11 December 2026: «на маленьком трейлере у нас слева сзади черный фрагмент остался, как раньше были 3 блока
справа … он должен цвет принимать».

The box behind the left wheel. Its long side was in the painted part all along, but the shadow map baked with the model is
black there (10 to 17 of 255, the same side of the right box 250), and the car's shader multiplies the paint by it. Its
ends and lid were in the charcoal part, which no livery paints.

`tools/paint_block.py` mends `Models/S.bin`: the twelve triangles of the ends and the lid go to the painted part, after its
own, so the triangle numbers the kitchen's hatch is cut out by stand; the shadow map under the four outside faces takes the
right box's tones. Nothing else in the file changes. `tools/bake_model.py` run again for S needs it run after.

## To check in the game

- [ ] S, the left rear box: the trailer's colour in factory sand and in every livery, dirt and snow on it as on the rest.
