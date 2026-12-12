# 52 – the suspension of another player's trailer (Overland Trailers 0.0.54)

The owner, 11 December 2026: «в онлайн версии … подвеска у трейлеров не работает вообще, нет движения колес». Logs of
the same evening, the host's and a guest's, both on 0.0.51.

Only the player who hosts simulates trailers; everyone else draws a copy from the positions told. The host's log has the
springs working, 15 to 27 cm of travel. A copy has no springs: its wheels were drawn at one fixed height under the body.

Now a guest's copy of a hitched trailer looks for the ground under each of its wheels (rays, no physics, no forces),
and each wheel stands on it, within the travel the real one has. The body follows the ground's mean on each side through
a spring and a damper of the real one's stiffness (`Pure/CopyRide.cs`), so it dips and rolls late, as on the host. Where
the ground is not loaded the wheels stay where they were drawn before. A parked copy stands as told; only its wheels look
for the ground. Nothing new goes through the network.

## To check in the game

- [ ] Two players on 0.0.54, the guest's screen: over bumps the wheels of both trailers go up and down, the body sways.
- [ ] The guest's screen: a parked trailer stands still, its wheels on the ground.
- [ ] The host's screen: as before.
