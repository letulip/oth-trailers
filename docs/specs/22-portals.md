# 22 – Portals: the hitched trailer travels, the area's own name (TestTrailer 0.0.19)

**Why.** The owner: the trailer does not travel with us between areas through portals. A portal (`Portal`,
`PortalNetworkManager`: `RPC_ActivatePortal`, `LoadSceneWithSmallDelay`, `ResolvePendingPortalArrival`) loads the new
area's scene and makes the players' cars anew at its spawn points, so the rig saw «the car is gone» and «the active scene
changed» and parked the trailer in the old area. And Parked.cfg's area key was `SceneLoader.CurrentScene`, which is
'FusionLevelLoader' in every area.

**What.**
- **The area's own name:** `AnalyticsManager.GetCurrentAreaName()` (static; present in both game builds), else the game's
  current scene, else the active scene. «world: profile '…', area '…' (area '…' (AnalyticsManager.GetCurrentAreaName),
  SceneLoader.CurrentScene '…', active scene '…')». Placeholders never count; after a scene change a name equal to the
  previous world's waits (it may lag after a portal), taken after 15 s only when no portal happened; keeps wait for it. A
  line kept under 'FusionLevelLoader' (0.0.18 and before) is adopted into an area only when the ground there confirms its
  place; only the current area's line is built. No real name within 15 s of the car being there: that world
  is kept and loaded under the old shared name 'FusionLevelLoader' (as 0.0.18), and a name arriving later takes over.
- **Detection without a hook:** `PortalNetworkManager.IsPortalTransitionPending` (static) polled every frame on the host or
  a single player; as it turns on, every hitched trailer this game runs travels – this player's and, on the host, every
  guest's. Nothing on Fusion's network path is hooked or patched.
- **Travelling:** the trailer is taken away (no parked line left in the old area); once the player's new car stands in
  the new area (under 0.5 m/s for 1 s) the same size is put hitched behind it, as after a fast travel (spec 16); with no
  room there, parked behind or beside it on found ground, «T – hitch». A parked trailer stays in its own area. The guests'
  keepers with a trailer on its way stay across the scene change; their «want» is unchanged.

**Log.** «portal: activated (to the portal '…' (id n)), the trailer M hitched – it travels»; «portal: arrived in '…', the
trailer put behind '…'»; «portal: the parked trailer stays in '…'»; «kept: the trailer kept under 'FusionLevelLoader' …
adopted into '…'».

## Run

Tow through a portal: the trailer behind the car in the new area. Park, go through, come back: the parked trailer where
it was. A friend towing through the portal with you: theirs behind theirs. Send `Latest.log`.
