# 18 – The dirt layer: an atlas and a baked AO on the models (TestTrailer 0.0.15)

**Why.** The owner saw no dirt patches on the trailer, though the car's dirt amounts were copied onto it (spec 15) and
the mask painted (spec 16). The car shader gathers its dirt by its ambient-occlusion map (`_AO_Texture`, the cars'
AO_Dirty) on UV0: dirt sits where the map is dark – in corners, under edges, low on the body. The trailer had a white AO
everywhere and a box-projected UV (one tile per 4 m), so the dirt had nowhere to gather and showed, if at all, as an even
film.

**What.** The bake (OTHM v5) gives every model one UV atlas of the whole body, every face its own place (a smart
projection, as a car's atlas is laid out), and bakes an ambient-occlusion map on it (Cycles, the ground included, so the
underside and the low edges darken; 1024²), stored as a PNG at the end of the model's `.bin`. The mod loads it once per
model and sets it as each model part's `_AO_Texture`; the car's tiled damage texture goes on the same layout. The frame,
drawbar, stands and jockey wheel keep a white AO.

**Log.** The «masks:» line ends with «AO the model's baked map (1024×1024)», or «white (no map)» / «white (the map did not
load)».

## Run

Drive through mud and dust with each size: the dirt gathers low and in the corners, as on the car. Send `Latest.log`.
