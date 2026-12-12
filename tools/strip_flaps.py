"""Take the author's mud flaps out of the bodies (docs/specs/47-mudflaps.md): the car's own hang in their places.

Run from the repo root: python3 tools/strip_flaps.py
Rewrites src/TestTrailer/Models/{S,M,L}.bin (OTHM v5, tools/bake_model.py) without the triangles of the two plates behind
the wheels and without the vertices only they used; everything else byte for byte. A body without them is left as it is.
"""
import struct

PART = "Material.014"
# the right plate's box in the body's space, its mirror the left one's
PLATES = {"S": ((0.70, -0.368, -2.102), (1.00, -0.120, -2.067)),
          "M": ((0.95, -0.243, -2.524), (1.25, 0.005, -2.489)),
          "L": ((0.95, -0.218, -3.744), (1.25, 0.030, -3.709))}

for size, (low, high) in PLATES.items():
    path = f"src/TestTrailer/Models/{size}.bin"
    data = open(path, "rb").read()
    at = 8

    def rd(f):
        global at
        v = struct.unpack_from("<" + f, data, at)
        at += struct.calcsize("<" + f)
        return v

    rd("10f"); rd(f"{rd('i')[0]}f")
    for f in ("3f", "10f"):
        for _ in range(rd("i")[0]):
            rd(f)
    head = data[:at]
    n = rd("i")[0]
    vertices = [rd("8f") for _ in range(n)]
    parts = []
    for _ in range(rd("i")[0]):
        look = rd("6f")
        name = rd(f"{rd('i')[0]}s")[0]
        parts.append([look, name, list(rd(f"{rd('i')[0]}i"))])
    tail = data[at:]

    def plate(i):
        x, y, z = vertices[i][:3]
        return all(a - 0.002 <= c <= b + 0.002 for c, a, b in zip((abs(x), y, z), low, high))

    out = 0
    for part in parts:
        if part[1].decode() != PART:
            continue
        kept = []
        for t in range(0, len(part[2]), 3):
            tri = part[2][t:t + 3]
            if all(plate(i) for i in tri):
                out += 1
            else:
                kept += tri
        part[2] = kept
    if not out:
        print(f"{size}: no plates, left as it is")
        continue
    if out != 24:
        raise SystemExit(f"{size}: {out} triangles in the plates' boxes, 24 looked for")
    used = sorted({i for p in parts for i in p[2]})
    number = {old: new for new, old in enumerate(used)}
    empty = [p[1].decode() for p in parts if not p[2]]
    with open(path, "wb") as f:
        f.write(head + struct.pack("<i", len(used)))
        for i in used:
            f.write(struct.pack("<8f", *vertices[i]))
        f.write(struct.pack("<i", len(parts)))
        for look, name, idx in parts:
            f.write(struct.pack("<6f", *look) + struct.pack("<i", len(name)) + name)
            f.write(struct.pack("<i", len(idx)) + struct.pack(f"<{len(idx)}i", *(number[i] for i in idx)))
        f.write(tail)
    print(f"{size}: {out} triangles out, {n - len(used)} of {n} vertices; parts left empty: {empty or 'none'}")
