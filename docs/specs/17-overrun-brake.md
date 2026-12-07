# 17 – The overrun brake (TestTrailer 0.0.14)

The owner (28 November 2026): «тормоз наката, но не слишком выраженный, потому что прицеп явно будет машину толкать, и не
только для M, а для всех вариаций прицепов». Spec 08's overrun part; in 0.0.12's log (12:02:07) M ran 48–52 km/h behind a
40–44 km/h car downhill into a turn, pushed it and jackknifed.

- **The push:** the joint's force on the trailer along its drawbar toward its back (the car pushing back on it), read in
  the physics step a step old (`Joint.currentForce`), low-passed over 0.1 s.
- **On and off:** on over 0.08 of the trailer's weight, off under 0.04 (hysteresis), the same for every size: S (350 kg)
  0.27 / 0.14 kN, M (800 kg) 0.63 / 0.31 kN, L (1400 kg) 1.10 / 0.55 kN; a light S is not braked by small bumps.
- **Moderate:** while on, up to 60 % of the push – the car still feels the trailer – faded in over 0.2 s and out as the
  push falls, shared over all the wheels (a lifted wheel's share is lost, not put on the others) as a force against their
  rolling, each at most what its grip leaves beside its sideways force and scaled by its speed up to 0.6 m/s, so it
  never locks. None while re-hitching (the gap closing) or with the joint's force unread. The parked handbrake is as it
  was.
- **Reverse latch:** off while the car's networked gear (`NetworkedVehicleStatus.GearboxGear`) is under 0, or the car
  moves backward along its own forward faster than 0.3 m/s.
- **Where:** only inside the physics step with the wheels, on the host's or a single player's trailers; guests draw.
- **Log:** at hitching «brake: overrun, on over x kN …»; each second in the telemetry «brake: push x kN (this second's
  largest …), braking y kN (n of m steps)»; «brake: the reverse latch holds it off …» when it blocks a push.

## Run

Downhill with M and L, into a turn: the telemetry's push and braking, no jackknife from the trailer running faster than
the car. Reverse up to something: the latch line, no brake. On flat ground S over bumps: no braking. Send `Latest.log`.
