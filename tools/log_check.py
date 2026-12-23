#!/usr/bin/env python3
"""What a MelonLoader log says about the test trailer (docs/test-plan.md): the version, TestTrailer's warnings and
errors, the game starts and worlds, and the playtest's numbers – driving seconds, wheels in the air, the overrun brake,
the largest hitch force, rollovers, detaches with their reasons, trailers held and never let go, loads placed from
above, where Parked.cfg's writes came from, portal and follow events, wheel tracks, dirt and damage reaching the
trailer, map icon lines and the lamps. With --route, the test plan's scenarios seen or missing, each by the log line
that proves it (the ids are docs/test-plan.md's).

Usage: python3 tools/log_check.py LOG [LOG...] [--route]
python3, standard library only.
"""
import re
import sys
from collections import Counter
from pathlib import Path

TAG = r"(?:\[player \d+\] )?"
TT = "Test Trailer: " + TAG
DRIVING_KMH = 3.0

TELEMETRY = re.compile(
    r"Test Trailer telemetry: (?P<size>[SML]), car (?P<car>[\d.]+) km/h, trailer (?P<trailer>[\d.]+) km/h, "
    r"angle (?P<angle>[+-]?[\d.]+)°, trailer roll (?P<roll>[+-]?[\d.]+)°.*?hitch (?P<hitch>[\d.]+) kN")
BRAKE = re.compile(r"braking (?P<kn>[\d.]+) kN \((?P<on>\d+) of (?P<steps>\d+) steps\)")
AIR = re.compile(r"wheels in the air (?P<air>\d+) of (?P<steps>\d+) steps, at the bump stop (?P<stop>\d+)")
TRACKS = re.compile(r"tracks: (?P<n>\d+) wheels pressing")
LAMPS = re.compile(r"lamps tail (?P<tail>[\d.]+), brake (?P<brake>[\d.]+), reverse (?P<reverse>[\d.]+)")
STAMP = re.compile(r"^\[(\d\d:\d\d:\d\d)")
WHEELS = {"S": 2, "M": 2, "L": 4}

# The test plan's scenarios (docs/test-plan.md) and the line that proves each was played
COVERS = re.compile(r"this line covers (\d+) s")

ROUTE = [
    ("H1", "hitching: a new trailer behind the car (T)", TT + r"size [SML] hitched to '"),
    ("H2", "hitching: the next size (Shift+T)", TT + r"removed: rebuilt as size [SML]|" + TT + r"size [SML] chosen"),
    ("H3", "hitching: unhitched and parked standing (T)", r"parked at .* – unhitched by the key"),
    ("H4", "hitching: unhitch refused while moving", TT + r"not unhitched: the car is moving"),
    ("H5", "hitching: a parked trailer hitched again (T)", TT + r"hitched again by '"),
    ("H6", "hitching: too far from the coupling, not hitched", TT + r"not hitched: .*from the coupling"),
    ("H7", "hitching: a new trailer with the car leaning over 20°", TT + r"a new trailer with the car leaning \d+°"),
    ("H8", "the first build timed, kept on the car", r"Test Trailer: build: .*the first of this run"),
    ("D1", "driving: bumps (a wheel at its bump stop)", r"at the bump stop [1-9]"),
    ("D2", "driving: side slope (the trailer rolled 20° or more)", r"Test Trailer telemetry: .*trailer roll [+-](?:[2-9]\d|1\d\d)\.\d°"),
    ("D3", "driving: downhill turn, the overrun brake on", r"braking [\d.]+ kN \([1-9]\d* of"),
    ("D4", "driving: reversing, the brake held off", TT + r"brake: the reverse latch holds it off"),
    ("D5", "driving: water", TT + r"dirt: '_Wet_Amount'"),
    ("D6", "driving: mud", TT + r"dirt: '_Dirt_Amount'"),
    ("D7", "driving: snow", TT + r"dirt: '_Snow_Amount'"),
    ("D8", "driving: sand", TT + r"dirt: '_Sand_Amount'"),
    ("P1", "parking: a minute parked on a slope", TT + r"standing: drifted .* – [SML] parked"),
    ("P2", "parking: the stands lowered", TT + r"stands: .*lowered to the ground"),
    ("P3", "parking: the jockey wheel on the ground", r"parked at .*jockey wheel on '"),
    ("P4", "parking: Ctrl+T near", TT + r"removed: removed by Ctrl\+T"),
    ("P5", "parking: far from the parked trailer (Ctrl+T removes it)", TT + r"Your trailer is parked [\d.]+ m away"),
    ("P6", "parking: Ctrl+T for a trailer in another area", TT + r"removed: the trailer kept on '"),
    ("E1", "events: recover (the car moved by the game)", r"the car was moved by the game"),
    ("E2", "events: fast travel (the trailer follows the car)", TT + r"follows the car: size [SML] (?:taken away|hitched behind)"),
    ("E3", "events: portal with the trailer hitched", TT + r"portal: (?:activated .*it travels|arrived in)"),
    ("E4", "events: portal with the trailer parked", TT + r"portal: the parked trailer stays in"),
    ("E5", "events: quit and reload (the kept trailer loaded)", TT + r"loaded: 1 parked"),
    ("E6", "events: rollover (put back on its wheels)", r"turned over \(\d+° off upright\)"),
    ("L1", "looks: tail lamps lit (night or headlights)", r"lamps tail (?!0\.00)[\d.]+,"),
    ("L2", "looks: brake lamps", r"lamps tail [\d.]+, brake (?!0\.00)[\d.]+,"),
    ("L3", "looks: reverse lamp", r"lamps tail [\d.]+, brake [\d.]+, reverse (?!0\.00)[\d.]+"),
    ("L4", "looks: the car's dirt copied onto the trailer", TT + r"dirt: \d+ values copied onto the trailer"),
    ("L5", "looks: scratches (damage) on the trailer", TT + r"dirt: on the trailer: _Damage"),
    ("L6", "looks: wheel tracks behind the trailer", r"tracks: [1-9]\d* wheels pressing"),
    ("L7", "looks: map icon in the owner's colour", TT + r"map icon: the background its owner's player colour"),
    ("L8", "looks: map icon with the map's zoom", TT + r"map icon: (?:scaled with the map's zoom|as big on the screen)"),
    ("L10", "looks: map icon at another zoom (the zoom probe)", TT + r"map icon: zoom [\d.]+: ours follows"),
    ("L11", "looks: map icon sized as the game's icons", TT + r"map icon: sized as the game's"),
    ("L9", "looks: map icon where the trailer is", TT + r"map icon: world-to-map checked"),
    ("S1", "saves: the backup folder", TT + r"backups: (?:game saves|the game's saves are as in the newest copy)"),
    ("S2", "saves: Parked.cfg written", TT + r"kept: 1 trailer in Parked\.cfg"),
    ("S3", "saves: the area known by its name", TT + r"world: profile .*, area '(?!FusionLevelLoader)"),
    ("S4", "saves: loaded in another area (0 parked here)", TT + r"loaded: 0 parked here"),
    ("C1", "co-op: the host's flag seen by a guest", TT + r"co-op: host flag seen"),
    ("C2", "co-op: a guest draws the trailers", TT + r"guest: drawing \d+ trailer"),
    ("C3", "co-op: the host hitches a guest's parked trailer", TT + r"co-op: .*'s trailer hitched by"),
    ("C4", "co-op: a guest's trailer through a portal", r"Test Trailer: \[player \d+\] portal:"),
    ("C5", "co-op: a guest joins", TT + r"co-op: player \d+ \("),
    ("C6", "co-op: a guest leaves", TT + r"co-op: player \d+ left"),
    ("W1", "winch: a rope on the trailer's front point", TT + r"winch: .*rope on the trailer's front \(drawbar\) point"),
    ("W2", "winch: a rope on the trailer's rear point", TT + r"winch: .*rope on the trailer's rear \(frame\) point"),
    ("W3", "winch: the trailer pulled (hitched, with its car)", TT + r"winch: .*on the trailer × [\d.]+ \(it \d+ kg with its car\)"),
    ("W5", "winch: the trailer pulled by a rope", TT + r"winch: the trailer pulled by a rope"),
]


def pct(part, whole):
    return f"{100.0 * part / whole:.1f} %" if whole else "–"


def short(reason):
    reason = re.sub(r"\([^)]*\)", "", reason)
    reason = re.sub(r"[+-]?\d+(?:\.\d+)?", "#", reason)
    return re.sub(r"\s+", " ", reason).strip(" ;,.")[:90]


def analyse(path):
    text = Path(path).read_text(encoding="utf-8", errors="replace")
    lines = text.splitlines()
    out = []
    versions = re.findall(r"(?:TestTrailer|Overland Trailers) v(\S+)", text)
    worlds = [l for l in lines if re.search(TT + r"world: profile", l)]
    areas = Counter(m.group(1) for l in worlds for m in [re.search(r"(?:area|map) '([^']*)'", l)] if m)
    warnings = [l for l in lines if re.search(r"\[WARNING\] \[(?:TestTrailer|Overland Trailers)\]", l)]
    errors = [l for l in lines if re.search(r"\[ERROR\] \[(?:TestTrailer|Overland Trailers)\]", l)]
    failed = [l for l in lines if ("[TestTrailer]" in l or "[Overland Trailers]" in l) and "Test Trailer probe" not in l
              and re.search(r"Exception|failed \(|failed:", l)]
    out.append(f"== {Path(path).name}")
    out.append(f"version: {', '.join(sorted(set(versions))) or 'not found'} ({len(versions)} game start{'s' if len(versions) != 1 else ''}); "
               f"worlds: {len(worlds)} ({', '.join(f'{a} ×{n}' for a, n in areas.items()) or 'none'})")
    out.append(f"TestTrailer warnings {len(warnings)}, errors {len(errors)}, lines naming an exception or a failure {len(failed)}")
    for l in (errors + warnings + failed)[:5]:
        out.append("    " + l[:220])

    # telemetry (one line a second while hitched until 0.0.23; since 0.0.24 a line covers 5 s moving, 30 s standing, and
    # says so: «this line covers N s»)
    seconds = driving = air = air_steps = stop = brake_on = brake_steps = 0
    sizes = Counter()
    hitch_max, hitch_at, roll_max, braking_max = 0.0, "", 0.0, 0.0
    press_seconds = press_wheels = wheel_seconds = 0
    lamp_on = Counter()
    lamp_max = Counter()
    for l in lines:
        m = TELEMETRY.search(l)
        if not m:
            continue
        cov = COVERS.search(l)
        span = int(cov.group(1)) if cov else 1
        seconds += span
        size = m.group("size")
        sizes[size] += span
        hitch = float(m.group("hitch"))
        if hitch > hitch_max:
            hitch_max = hitch
            s = STAMP.search(l)
            hitch_at = s.group(1) if s else ""
        roll_max = max(roll_max, abs(float(m.group("roll"))))
        lm = LAMPS.search(l)
        if lm:
            for k in ("tail", "brake", "reverse"):
                v = float(lm.group(k))
                lamp_max[k] = max(lamp_max[k], v)
                if v > 0.0:
                    lamp_on[k] += span
        if float(m.group("car")) < DRIVING_KMH:
            continue
        driving += span
        a = AIR.search(l)
        if a:
            air += int(a.group("air"))
            air_steps += int(a.group("steps"))
            stop += int(a.group("stop"))
        b = BRAKE.search(l)
        if b:
            brake_on += int(b.group("on"))
            brake_steps += int(b.group("steps"))
            braking_max = max(braking_max, float(b.group("kn")))
        t = TRACKS.search(l)
        if t:
            n = int(t.group("n"))
            press_seconds += span * (n > 0)
            press_wheels += span * n
            wheel_seconds += span * WHEELS[size]
    out.append(f"telemetry: {seconds} s hitched ({', '.join(f'{k} {v} s' for k, v in sorted(sizes.items())) or 'none'}), "
               f"driving (car ≥ {DRIVING_KMH:.0f} km/h) {driving} s")
    out.append(f"wheels in the air: {pct(air, air_steps)} of driving steps; at the bump stop {pct(stop, air_steps)}"
               + ("" if air_steps else " (no such field: before 0.0.17)"))
    reverse = sum(1 for l in lines if re.search(TT + r"brake: the reverse latch holds it off", l))
    out.append(f"overrun brake on: {pct(brake_on, brake_steps)} of driving steps (the largest second's mean {braking_max:.2f} kN); "
               f"held off in reverse {reverse} time{'s' if reverse != 1 else ''}" + ("" if brake_steps else " (no brake field: before 0.0.14)"))
    largest = [float(x) for x in re.findall(r"Largest: .*?hitch ([\d.]+) kN", text)]
    out.append(f"largest hitch force: {hitch_max:.2f} kN in a telemetry second{f' at {hitch_at}' if hitch_at else ''}"
               f"{f', {max(largest):.2f} kN in the trailer summaries' if largest else ''}; largest trailer roll {roll_max:.1f}°")

    # parking, detaches, rollovers
    parks = [re.sub(r".*asleep when still – ", "", l) for l in lines if re.search(TT + r"parked at \(", l)]
    reasons = Counter(short(p.split(";")[0]) for p in parks)
    rollovers = sum(1 for p in parks if "turned over" in p) + sum(1 for l in lines if re.search(TT + r"the parked trailer turned over", l))
    rescued = [l for l in lines if re.search(TT + r"the parked trailer .*put back where it last stood", l)]
    detaches = {r: n for r, n in reasons.items() if r != "unhitched by the key"}
    out.append(f"parked {len(parks)} time{'s' if len(parks) != 1 else ''}: unhitched by the key {reasons.get('unhitched by the key', 0)}, "
               f"detached {sum(detaches.values())}" + (": " + "; ".join(f"{r} ×{n}" for r, n in detaches.items()) if detaches else ""))
    out.append(f"rollovers: {rollovers}; put back from under the ground: {len(rescued)}")

    # held and never let go: a hold started, then neither let go nor ended before the next trailer or the log's end
    never, pending = 0, False
    for l in lines:
        if re.search(r"held until the ground answers|" + TT + r"held still \(kinematic\)", l):
            pending = True
        elif re.search(TT + r"let go:", l):
            pending = False
        elif pending and re.search(TT + r"(?:removed:|size [SML] (?:hitched to|built parked)|size [SML] parked \(last car)|TestTrailer v", l):
            never += 1
            pending = False
    never += pending
    held = sum(1 for l in lines if re.search(r"held until the ground answers|" + TT + r"held still \(kinematic\)", l))
    out.append(f"held until the ground answers: {held}, never let go: {never}")
    above = sum(1 for l in lines if re.search(TT + r"loaded: the kept height was", l))
    out.append(f"loads placed from above: {above}")

    # Parked.cfg
    kept = [l for l in lines if re.search(TT + r"kept: \d+ trailers? in Parked\.cfg", l)]
    sources = Counter(short(l.split(" – ", 1)[1]) if " – " in l else "?" for l in kept)
    loaded = Counter(short(re.split(r" \(| at | – |;", re.sub(r".*loaded: ", "", l))[0]) for l in lines if re.search(TT + r"loaded: ", l))
    adopted = sum(1 for l in lines if re.search(TT + r"kept: the trailer kept under .* adopted into", l))
    out.append(f"Parked.cfg written {len(kept)} times: " + ("; ".join(f"{s} ×{n}" for s, n in sources.most_common(6)) or "none"))
    out.append("loaded: " + ("; ".join(f"{s} ×{n}" for s, n in loaded.most_common(4)) or "none") + f"; old shared-name lines adopted {adopted}")

    # portal and follow
    portal = [re.sub(r".*portal: ", "", l)[:80] for l in lines if re.search(TT + r"portal: ", l)]
    follow = [re.sub(r".*follows the car: ", "", l)[:80] for l in lines if re.search(TT + r"follows the car: ", l)]
    out.append(f"portal events {len(portal)}" + (f" ({'; '.join(portal[:3])})" if portal else "")
               + f"; follow events {len(follow)}" + (f" ({'; '.join(follow[:3])})" if follow else ""))

    # looks
    out.append(f"tracks: pressing in {pct(press_seconds, driving)} of driving seconds, {pct(press_wheels, wheel_seconds)} of wheel-seconds"
               if wheel_seconds else "tracks: no tracks field (before 0.0.18)")
    dirt = [l for l in lines if re.search(TT + r"dirt: '_[A-Za-z]+_Amount'|" + TT + r"dirt: '_Damage'", l)]
    onto = sum(1 for l in lines if re.search(TT + r"dirt: \d+ values copied onto the trailer", l))
    damage = [re.sub(r".*on the trailer: ", "", l)[:60] for l in lines if re.search(TT + r"dirt: on the trailer: ", l)]
    changed = Counter(m.group(1) for l in dirt for m in [re.search(r"dirt: '(_[A-Za-z_]+)'", l)] if m)
    out.append(f"dirt and damage: the car's amounts changed {len(dirt)} times ({', '.join(f'{k} ×{n}' for k, n in changed.items()) or 'none'}); "
               f"copied onto the trailer {onto} times; damage read back on the trailer {len(damage)}" + (f" (last {damage[-1]})" if damage else ""))
    icon = [re.sub(r".*map icon: ", "", l) for l in lines if re.search(TT + r"map icon: ", l)]
    icon_kinds = Counter(short(i)[:60] for i in icon)
    out.append(f"map icon lines {len(icon)}" + (": " + "; ".join(f"{k} ×{n}" for k, n in icon_kinds.most_common(5)) if icon else ""))
    out.append(f"lamps (telemetry seconds lit): tail {lamp_on['tail']}, brake {lamp_on['brake']}, reverse {lamp_on['reverse']} "
               f"(the largest {lamp_max['tail']:.2f}/{lamp_max['brake']:.2f}/{lamp_max['reverse']:.2f}); "
               f"lamps lines {sum(1 for l in lines if re.search(TT + r'lamps: ', l))}")
    out.extend(perf_summary(lines))
    out.extend(corrections_summary(lines))
    return out, text


# A guest's own car corrected (Ghosts.Corrections): towing each size against the baseline without a trailer, moving at
# 5 km/h or more. Whether the trailer's pull, unknown to the guest's prediction, adds corrections is read here.
CORRECTED = re.compile(r"guest: (?:towing (?P<size>\w) behind '[^']*'|'[^']*') \((?P<kmh>[\d.]+) km/h\); own car corrected (?P<n>\d+) times"
                       r".*? in the last (?P<s>\d+) s in (?P<frames>\d+) frames.*?the largest (?P<largest>[\d.]+) m")


def corrections_summary(lines):
    rows = [m for l in lines for m in [CORRECTED.search(l)] if m]
    if not rows:
        return ["guest corrections: none (not a guest, or a version without the count)"]
    groups = {}
    for m in rows:
        if float(m.group("kmh")) < 5:
            continue
        groups.setdefault(f"towing {m.group('size')}" if m.group("size") else "no trailer", []).append(m)
    if not groups:
        return ["guest corrections: none while moving"]
    out = ["guest corrections, own car moving at 5 km/h or more (more than 5 cm off its path):"]
    for key in sorted(groups, key=lambda k: (k != "no trailer", k)):
        ms = groups[key]
        n = sum(int(m.group("n")) for m in ms)
        s = sum(int(m.group("s")) for m in ms)
        frames = sum(int(m.group("frames")) for m in ms)
        largest = sorted(float(m.group("largest")) for m in ms)
        thin = " – too little to compare (under 5 min)" if s < 300 else ""
        out.append(f"  {key}: {s} s, {n / max(s, 1):.2f} a second, {pct(n, frames)} of the judged frames; the largest a line median "
                   f"{largest[len(largest) // 2]:.2f} m, at most {largest[-1]:.2f} m{thin}")
    return out


# spec 37: the 10 s frame-rate lines, the windows with a trailer against those without, by the game's mode
PERF = re.compile(r"perf: (?P<s>\d+) s, (?P<fps>[\d.]+) fps \(1 % low (?P<low>[\d.]+)\), frame (?P<p50>[\d.]+) / (?P<p95>[\d.]+) / (?P<worst>\d+) ms.*?"
                  r"the mod (?P<mod>[\d.]+) ms a frame.*?trailers (?P<n>\d+) \(hitched (?P<h>\d+), parked (?P<p>\d+), drawn copies (?P<d>\d+)\); (?P<mode>[a-z ?]+), (?P<players>\d+) player")


def perf_summary(lines):
    rows = [m for l in lines for m in [PERF.search(l)] if m]
    if not rows:
        return ["perf: no frame-rate lines (before 0.0.34)"]
    out = []
    groups = {}
    for m in rows:
        state = "hitched" if int(m.group("h")) else "parked or drawn" if int(m.group("n")) else "no trailer"
        groups.setdefault((m.group("mode"), state), []).append(m)
    for (mode, state), ms in sorted(groups.items()):
        def med(key):
            v = sorted(float(x.group(key)) for x in ms)
            return v[len(v) // 2]
        out.append(f"perf {mode}, {state}: {len(ms)} windows ({len(ms) * 10 / 60:.1f} min), fps median {med('fps'):.1f}, 1 % low median {med('low'):.1f}, "
                   f"frame 95 % median {med('p95'):.1f} ms, the mod median {med('mod'):.3f} ms a frame")
    # spec 39: the build's steps, for the first build of the run and any of 250 ms or more
    builds = [re.sub(r".*Test Trailer: build: ", "", l) for l in lines if "Test Trailer: build: " in l]
    out.append(f"builds timed {len(builds)}" + ("".join(f"\n  {b[:220]}" for b in builds[:6]) if builds else " (before 0.0.37, or none slow)"))
    return out


def route(text):
    out = ["route (docs/test-plan.md):"]
    seen = 0
    for rid, what, pattern in ROUTE:
        n = len(re.findall(pattern, text))
        seen += n > 0
        out.append(f"  {'seen   ' if n else 'MISSING'} {rid} {what}" + (f" ({n})" if n else ""))
    out.append(f"  {seen} of {len(ROUTE)} seen")
    return out


def main(argv):
    files = [a for a in argv if not a.startswith("--")]
    if not files:
        print(__doc__)
        return 2
    for path in files:
        lines, text = analyse(path)
        print("\n".join(lines))
        if "--route" in argv:
            print("\n".join(route(text)))
        print()
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
