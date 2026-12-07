# 40 – The map icon as big as the game's icons (TestTrailer 0.0.38)

The owner's beta playtest of 6 December 2026 (`Latest (89).log` and a screenshot of the map at its closest zoom): «at the
closest zoom our trailer icon is huge». The log shows the icon kept the game's icons' world scale at every zoom (zoom 1 to
2.0, ours 1 on the screen) – it followed a point of interest's icon, as every log since 0.0.23 shows: the cabin's icon
spec 26 looked for first was never found. So it never grew with the zoom; it was too big from the start: at the map icon
prefab's own size (100×100) its round background stood about 76 px in the 1280-wide screenshot against about 30 for the
game's icons beside it, some 2.5 times.

## What changes

`MapMark.SizeUp`, once a second until done: the width on the screen (`RectTransform.GetWorldCorners`) of a game icon's
round background – from the map's own list (`MapView.mapIcons`), the points of interest (`POIMapIconsByPOI`), then the icons
beside ours, not selected, not ours – against our own round background, each divided by its icon's world scale
(`Pure/MapSize.cs`, `MapSize.Factor`, kept between a tenth and three times). Ours is then scaled by that factor on top of the
world scale it follows, so the zoom works as before and the factor does not change with it. Where no game icon shows a
round background yet, their picture against ours, measured again until one does.

The log, once: «map icon: sized as the game's: the round background of the game's icon '…' (N px on the screen at world
scale 1) against ours (M px at 1) – ours × F». A failure to measure is said once, and ours stays at the prefab's size.

## Not changed

The zoom following (spec 20, 26), the place on the map, the colours, the label.
