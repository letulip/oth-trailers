# 57 – T right after hitching keeps the trailer hitched (Overland Trailers 0.0.55)

The report came from a friend on 13 December 2026: he took the repair kit out of the trailer, and the trailer came off,
though he says he pressed nothing.

## What the logs show

Log 107 (the host) and the friend's `26-12-12_11-55-19.log` (player 10, a guest), 12 December 2026:

- 12:31:41 – he removed his trailer with Ctrl+T.
- 12:32:26.9 and 12:32:27.3 (his clock) – his game sent T twice, 0.38 s apart.
- 12:32:26.7 (host) – the first T hitched a new M behind his car; 12:32:27.3 – the second T parked it, as T does.
- 12:32:34 – he took the repair kit out of the parked M (it works within 15 m, hitched or not); 12:32:54 – hitched it
  again.

The repair did not unhitch anything. The host's answer reaches a guest about 0.6 s after the press, so a second T before
anything changes on screen is natural; he has five such repeats under 1.2 s that evening (the others while backing up,
harmless). The other friend's repair the same evening (L, still hitched) went without a detach.

## Now (`UnhitchGuard`, `Keeper.Hitched`, `Keeper.Unhitch`)

- Every hitch (a new trailer, a parked one hitched again, one hitched as new because its own place had no ground)
  records the time.
- T on a trailer hitched less than 1.5 s ago keeps it hitched; the player is told «Trailer M hitched» again.
- One way only: T while backing up to a parked trailer works on every press, as before. A deliberate T 1.5 s after
  hitching parks it as before. Shift+T and Ctrl+T are not changed.
- The log line is «not unhitched: T N s after it hitched (under 1.5 s: the press after the one that hitched it, spec 57)
  – kept hitched».

## To check in the game

- [ ] Back up to a parked trailer pressing T fast and often: it hitches and stays hitched.
- [ ] After 2 s, T parks it.
- [ ] As a guest: the same, and the log line above in the host's log.
