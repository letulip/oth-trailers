# 43 – The handbrake as a joint, with a switch back (Overland Trailers 0.0.43)

The owner's `Latest (94).log` of 9 December 2026 (0.0.42): the rocking was gone (asleep in 3–5 s on flat ground), and the
new settling line showed what still moved the trailer – no wheel ever slid, yet the handbrake's stick points stretched
24–33 cm on flat ground and up to 95 cm on a 22° side slope (1.66 kN on the left wheel), and on 22–34° slopes the trailer
went 0.5–1.5 m in its first 4 s. The handbrake was a spring at each wheel, ours, a force once a physics step; such a spring
stays steady only under about 2 kN/m a wheel at the game's step (Gains.Parked), so the trailer hung on it. At 1 m the stick
point is set again where the wheel is, so a steeper slope would have let it creep on.

## What changes

`JointHandbrake` in the preferences (`UserData/MelonPreferences.cfg`, section `[TestTrailer]`), on by default:

- `true`: parked, one ConfigurableJoint to the world at the ground under the centre of mass, with drives along and across
  the trailer and in yaw – the physics engine's own, steady at any stiffness. 3 Hz on the whole trailer, critically damped
  (S: some 63 kN/m, about 30 times a wheel's spring), each way at most the tyres' peak grip on its weight, in yaw that at
  half the track. It stands within about 2 cm. Past the grip the drive gives no more and the trailer slides; its point is
  dragged along, and a trailer turned round past its yaw grip (a car pushing it) gets a new joint where it stands – it is
  not pulled back. The wheels and the jockey wheel then give only their load; the stands as before.
- `false`: 0.0.42's springs at each wheel and the jockey wheel, unchanged.

The joint is taken away while a winch rope is on the trailer (it rolls, as before), while it is held still (put back on its
wheels, the ground not there), and does not exist on a guest's copy. Calming (spec 42) stays.

The log: «handbrake: a joint holds it: … N/m … at most N N …» when it is made, «handbrake: the joint let go: why» when it
is taken away; the settling line has a «joint» contact (its pull, its offset). The loaded line says which handbrake is on.

## Not changed

Hitched driving, the overrun brake, the stands, sleep, the parked file.
