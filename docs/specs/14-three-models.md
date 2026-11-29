# 14 – The author's three models as S, M and L (TestTrailer 0.0.10)

The other modder's `Trailer_Min_V1`, `Trailer_Med_V1` and `Trailer_Max_V1` (25 November 2026) take the places of S's and
L's boxes and of M's first model (spec 11). The owner: «почистить и убрать всё лишнее, как делали до этого. Особенно
колеса, их все можно из игры переиспользовать».

## Baked

`tools/bake_model.py` (Blender, headless), a size at a time into `src/TestTrailer/Models/`:

| | Triangles in | out | Body (m) | Axles behind its front |
|---|---|---|---|---|
| S (Min) | 1 228 133 | 6 340 | 2.65 x 1.78 x 0.91 (an awning over it) | 1.64 |
| M (Med) | 1 318 834 | 5 430 | 3.34 x 2.40 x 1.50 | 2.06 |
| L (Max) | 1 425 545 | 876 | 5.07 x 2.40 x 1.50 | 2.33 and 3.23 |

- dropped: the wheels, hubs, axles and springs, the chassis, the A-frame, the coupler, the jockey wheel and its clamp, the
  cutters, the spare wheels; the number plate is a plain box; the gas bottle and jerry cans 1200-1500 triangles each;
- the spare wheels are the car's own wheel, copied and scaled as the trailer's are, where the author's hung (S and M one,
  L two);
- the lenses: LAMP_TAIL (red) and LAMP_REVERSE (white) in all three, told by their own colour (Min's names were swapped); the mod glows
  them as spec 13 says, and draws no boxes of its own for what the model has; the reverse lamp is on one side, as drawn;
- faces: wound as their normals (parts with a mirrored scale were inside out), open shells drawn from both sides;
- the collider: the convex hull of the body's parts.

## On our base

The frame's rails are as long as the model's own chassis, so nothing stands out in front of the body. The axles are where
the model's arches are; the drawbar is at least the size's own (S 1.20, M 1.51, L 1.50 m). L's axles are so near its middle
that 11 % on the ball needs the load packed 0.35 m forward of the body's middle. Masses as they were (350, 800, 1400 kg).

## Mended in the bake, to be taken out when the author mends them

- Med: its left wall was white (`Material.003`, the poster material has no faces; no file holds a texture): painted as the
  right one (`Material.009`).
- Med: the wheel wells were open right through between z 1.4 and 1.6 (the wall is cut to 1.6, the liner ends at 1.4):
  closed with an inner wall, a ceiling and the slopes' ends, black as the liner.
- Min: the LAMP_TAIL and LAMP_REVERSE names were swapped: right in our file.

## Run

S, M and L on the Protector and the Mammoth: the wheels in the arches, the spares, the lamps; L in turns and on ruts (its
axles 0.90 m apart under one pair of arches). In the log: «model 'S' / 'M' / 'L'», «spares the car's own wheel»,
«lenses: tail/brake the model's 'LAMP_TAIL'».
