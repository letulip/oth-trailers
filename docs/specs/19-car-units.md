# 19 – The car's units: dirt by height on the trailer's walls (TestTrailer 0.0.16)

**Why.** The owner: the car's sides get dirt patches that grow bigger and higher the longer it drives (snow and desert
dust too), the trailer's stay clean. The game's car bodies are not meshes in metres: the Protector's body spans about 0.02
in height (−0.01..0.01 across, −0.02..0.02 along), its node (`Parts/Protector`) scales it 100, and its object space's
origin is the car root, about 0.12 m over the ground. The meshes carry only position, normal, tangent and UV0, so the
shader's «higher with the amount» comes from position – object-space height, tuned for that 0.01-unit space. Our meshes
were in metres from the floor: in the shader's eyes our walls stood 100 times higher than any car's.

**What.** Every trailer mesh that wears the car material is drawn in the car's units: its vertices ×0.01, its renderer
scaled 100, so its size in the world is unchanged. The model's body, the frame and drawbar, and the jockey wheel's clamp
from an origin placed as a car's – at ground + 0.12 m under the trailer, mid-body (in the trailer's space (0, Ground +
0.12, the body's middle)); the moving parts (axles, springs, stands, the jockey's post and wheel, plain wheels) from their
own pivots, low on the trailer as a car's running gear is. The colliders keep their own meshes in metres. The lamps'
lenses (their own unlit material) are unchanged. The same on the guests' drawn copies and parked.

**Scratches.** The car shader's scratches, cracks and dents come from its `_Damage_Texture` (R scratches, G cracks, B
dents) and `_Damage_Normal`, tiled by `_Tiling_Offset_Scratches`/`_Cracks`/`_Dents` and scaled by `_Damage`, masked by
the paint (B). At hitching the log gives the car's values of those tilings, `_Tiling_Offset`, `_Total_Coverage` and
`_Random_Seed`, and whether our material copies hold the damage textures; when `_Damage` changes, the value read back
from the trailer's own renderer.

**Log.** «car units: the trailer's meshes drawn ×100 from an origin at ground + 0.12 m (as the car's body: its mesh
0.01-unit, its node scale 100), for the car shader's dirt by height …»; «dirt: the car's damage layout: _Tiling_Offset=…,
…»; «dirt: … our material copies hold _Damage_Texture '…', _Damage_Normal '…'»; «dirt: on the trailer: _Damage x».

## Run

Drive a long way through mud, snow or desert: the patches grow up the trailer's walls as on the car; a crash: scratches.
Send `Latest.log`.
