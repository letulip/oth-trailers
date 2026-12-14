# 55 – a trailer under the hill or inside a rock (Overland Trailers 0.0.55)

The source is the owner's playtest of 0.0.54 on 12 December 2026: Latest (107).log, the owner hosting, 12:25–12:36. The
place is a mesa near (-1300, 89, -1150) in R2A1_Desert. The friends' report: «a trailer fell into the hill and stuck
there; it could not be pulled out».

## What the log shows

- Trailers turned over on the mesa's edge and tumbled at 15–20 m/s. Then they lay 40 m lower, at 47–49 m, under the
  terrain, on rocks inside the hill. The room was told those positions for minutes (p10's trailer at 47.50 from 12:29 to
  12:31).
- Standing there on their wheels, they were taken as settled. «Fell through the ground» put them back where they last
  stood settled, and that place was inside the hill too (12:28:30: «put back where it last stood settled 127 s ago,
  (-1304.07, 49.29, -1134.87)»).
- The check for «under the ground» looked only when no wheel had been on the ground for a second, and only 40 m up.
  The hill's top was 40–42 m over the trailer.
- The ground from above was looked for from 30 m over the kept height. A trailer kept 40 m down never saw the surface.
- Righting put trailers where their own wheels' rays then found ground 7–24 m under the coupling's: an edge. They fell
  off at once (12:28:45, 12:34:00, 12:34:47, 12:35:17).

## Now (`Pure/Buried`)

A spot is **buried** when one vertical ray from 120 m above down to the spot meets one of these:

- the terrain more than 1 m above it;
- a rock's surface more than 1 m above it, where a ray from the spot straight up does not meet that rock from below.
  That means the spot is inside the rock. A rock seen from below is an overhang, and the spot is fine.

The way out is the highest surface facing up on that ray: terrain or a rock's top.

- **Kept poses.** The poses a rescue goes back to – the settled one and the last one on its wheels – are kept only under
  the open sky. The check runs again only after the pose moves 0.25 m. The first refusal is said in the log: «where it
  stands now, … is under the terrain …: not kept as a place to go back to».
- **Standing buried.** A parked trailer standing on its wheels under the terrain or inside a rock is rescued
  («the parked trailer stands under the terrain (…)»). The check runs twice a second. The «under the ground» ray now
  starts 120 m up.
- **Rescue.** It goes back to the kept pose. With no kept pose, or with one that is itself buried (kept before 0.0.55),
  it goes onto the ground on top of where it is. It stays upright with its heading kept, and is held until the ground
  answers.
- **Righting** first tries where the trailer lay and the places 0.5–2 m aside, on their own level. Only when none fits
  does it try them again, lifted out of a hill or a rock onto the ground on top.
- **The held trailer** (placed from above every 2 s) and **a trailer loaded from Parked.cfg** are lifted out the same
  way. A kept line inside the hill comes out on loading.
- **Every placement from above.** Each wheel's own long ray – the one that lets a held trailer go – must find the ground
  found from above for that wheel, at most 1 m lower. Otherwise the place is refused as «an edge or a hole», and
  righting tries the next one.
- A bridge, a roof or a tree over a trailer counts as before (not buried). Only the terrain and the Rock and
  CampableRock layers count.

## Not changed

The body still uses ContinuousSpeculative collisions. A trailer tumbling at 20 m/s can still go through a rock's face.
What changes is that it no longer stays there.

## To check in the game

- [ ] On the mesa near (-1300, 89, -1150): turn a parked trailer over the edge. It ends on the ground – on top or below
      the cliff – and never at 47–49 m under the surface.
- [ ] A trailer righted next to a big rock: put beside it, not inside it and not on its top, unless there is no other
      place.
- [ ] The log has no «let go: … the lowest N m under the ground at its coupling» with N over 1.
- [ ] Parked under a rock overhang: it stays there, with no «not kept as a place to go back to».

The log lines are «stands under the terrain», «inside a rock», «lifted N m onto the ground on top», «an edge or a hole»
and «not kept as a place to go back to».
