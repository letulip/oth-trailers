# 42 – The rocking after the unhitch calmed, and what rocks it in the log (Overland Trailers 0.0.42)

The owner's `Latest (93).log` of 9 December 2026 (0.0.41, the S trailer behind the Protector, three unhitches, two marks
with F11): nothing slid – both wheels and the jockey wheel held in every step – yet in the first 1–2 s the trailer went
20–35 cm, always forward, at up to 56–78 cm/s, then rocked back and forth 2–3 times, 10–20 cm to the sides, its path every
2 s 73 → 23 → 8 → 3 cm, asleep only after 8–9 s. That is the «slides to the sides» the owner saw: a rocking, not a slide,
and far more than a trailer on its handbrake moves. What drives it is not in that log.

## What changes

The settling line (spec 41) says more:

- in its first line, the trailer's speed at the unhitch («at the start x cm/s forward and y cm/s right»): whether it was
  already moving when it was let go;
- the body's pitch and roll range in those 2 s;
- for each contact – each wheel, the jockey wheel, each stand – beside the steps it slid: its largest grip in the ground's
  plane (kN), its stick point's largest offset (cm) and its largest load (kN): which of them pushes.

And the rocking is calmed (`Pure/SettleTrace.cs`, `Calm`): for the first 3 s parked, while slower than 1.5 m/s and with no
rope on it, a drag against its motion and its turning, 4 per second at the unhitch fading to none at 3 s – a body left to
it keeps under 4 % of a speed after the first second. A roll down a slope or a fall is not held: faster than 1.5 m/s it
does nothing, and after 3 s nothing at all. Nothing is pushed once the trailer is still, so it falls asleep as before. The
settling line says «calmed r/s» while it acts.

## Not changed

The handbrake, the wheels, the jockey wheel, the stands, sleep. A winch rope: no calming under it.
