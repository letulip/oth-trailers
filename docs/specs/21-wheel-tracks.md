# 21 – Wheel tracks in mud and snow (TestTrailer 0.0.18)

**Why.** The owner: the trailer leaves no tracks in mud or snow. The game draws tracks with MicroSplat Trax: each car
wheel's `WheelTransformUpdater` has a `traxColliderGameObject` (switched on after `traxActivateDelay`, placed by its
native `UpdateTraxCollider`, `SetTraxActive`), and the scene's TraxManager (`SceneReferences.Instance.TraxManager`)
gathers such objects; there is a layer `DeformTerrain` (6). Our wheel copies strip everything but their meshes, so they
carried none.

**What.**
- A probe once per car, at hitching: the car's rear-left updater's trax object – its name, layer, active state, every component (a
  collider's kind and size, a mesh's name and size, a renderer's material, shader and world size), its place and turn
  relative to the wheel's collider and the car, its scale, `traxActivateDelay`, `traxColliderActive` – and the TraxManager
  (present, enabled, the layers its camera draws if it has one) and which layers DeformTerrain collides with.
- Each trailer wheel gets a copy of it: its scripts, joints and bodies taken off (a copy with anything else left is
  dropped), its meshes and renderers kept; its colliders off when it has anything renderable (no game script's trigger
  can see them), else kept as triggers on its own layer; scaled by 0.40 / the car's wheel's radius; each drawn frame at
  the car's own offset of it from its wheel, from our wheel's hub, turned as the car's is relative to the car; on while the wheel is on the ground and
  the trailer rolls faster than 0.1 m/s (after the car's own delay once hitched), off in the air, standing or parked.
- Guests' drawn copies: the same, their contacts from rays under their wheels.
- No registration with the TraxManager is made: what it reads of the objects is not known yet – the probe's log says
  how it gathers them (its camera's layers), the next step if they are not drawn.

**Log.** «tracks probe: …»; «tracks: the car's wheel trax object '…' (…) copied under n wheels, scaled by k, …»; in the
telemetry «tracks: n wheels pressing».

## Run

Tow through mud and snow: the trailer's wheels leave tracks beside the car's. Send `Latest.log`.
