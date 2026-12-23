# 41 – How a parked trailer settles, in the log (Overland Trailers 0.0.41)

The owner, 9 December 2026: at some moments, when the trailer was unhitched, it slid in place and could not settle – it
shook, went one way, then the other. Logs 64 to 91 and the friends' logs do not show it: without a winch rope on it no
parked trailer drifted more than 12 cm, and each was asleep 1 to 17 s after parking (every wake and every slide of metres
was under a rope, its handbrake off while the rope pulls). The log could not show it: a parked trailer said only its net
drift over a minute and when it woke, and a shake back and forth nets to nothing.

The base from this version on is the owner's Overland Trailers 0.0.40 (liveries, the roof tent), brought into this
repository as it was; its parking code is 0.0.38's.

## What changes

`Pure/SettleTrace.cs`: for 60 s after parking, 30 s after every wake, and 30 s after the player's mark – the probe key
(F11), which now also marks the moment in the log – every physics step of an awake parked trailer adds its velocity in its
own axes and each contact's state (each wheel, the jockey wheel, each lowered stand: on the ground, sliding). Every 2 s one
line, only when it moved:

«settling: +T s (why), the last 2.0 s: path P cm, net N cm forward/back and M cm right/left, turned Y°; turns back A along,
B across, C in yaw; fastest V cm/s over S awake steps; slid: left x/y, right x/y, jockey x/y, stand left x/y; awake».

A shake is many turns back with a long path and a short net move; a slide is one way and a long net move; «slid» says
which contact let go (x of its y steps on the ground). The window's last line: «settling: done after T s (why): path, turns
back, fastest, first asleep at +T s (or not asleep), lines of movement». The mark's line comes at once, with «the player's
mark:» in front.

## Not changed

Parking, the brakes, the jockey wheel, the stands, sleep: only measured. Only where the trailer's physics runs – solo or
the host; a guest's copy has none (the host's log has it).
