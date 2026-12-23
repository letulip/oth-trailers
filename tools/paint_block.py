"""The S trailer's box behind its left wheel in the trailer's paint (docs/specs/51-left-block.md).

    ../oth-long-protector/.venv/bin/python tools/paint_block.py

Rewrites src/TestTrailer/Models/S.bin (OTHM v5, tools/bake_model.py): the box's ends and lid go from the charcoal part to
the painted one, after that part's own triangles (Fold/S.bin counts them), and the shadow map under the box's four
outside faces, baked black, takes the tones of the same faces of the box on the right. Run again, it finds nothing to do.
"""
import io
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

PATH = Path(__file__).resolve().parents[1] / "src/TestTrailer/Models/S.bin"
FROM, TO = "Charcoal", "Dark_Green_Greyw/Wrap"
LOW, HIGH = np.array([-0.887, 0.02, -2.54]), np.array([-0.688, 0.72, -2.06])
# the face's side (axis, at the low or the high end) and its tone: the right box's, the middle of its texels
TONES = {(0, "low"): 250, (2, "low"): 222, (2, "high"): 120, (1, "high"): 234}

data = PATH.read_bytes()
at = 8


def rd(f):
    global at
    v = struct.unpack_from("<" + f, data, at)
    at += struct.calcsize("<" + f)
    return v


rd("10f"), rd(f"{rd('i')[0]}f")
for f in ("3f", "10f"):
    for _ in range(rd("i")[0]):
        rd(f)
n = rd("i")[0]
vertices = np.frombuffer(data, "<f4", n * 8, at).reshape(n, 8)
at += 32 * n
head = data[:at]
parts = []
for _ in range(rd("i")[0]):
    look = rd("6f")
    name = rd(f"{rd('i')[0]}s")[0].decode()
    parts.append([look, name, np.array(rd(f"{rd('i')[0]}i")).reshape(-1, 3)])
start = at
rd(f"{3 * rd('i')[0]}f"), rd(f"{rd('i')[0]}i")
collider = data[start:at]
png = data[at + 4:at + 4 + rd("i")[0]]
rest = data[at + len(png):]
by_name = {p[1]: p for p in parts}


def of_box(t):
    """Which side of the box a triangle lies on, or None"""
    p = vertices[t, :3]
    if (p < LOW - 0.006).any() or (p > HIGH + 0.006).any():
        return None
    for axis in range(3):
        for end, v in (("low", LOW[axis]), ("high", HIGH[axis])):
            if (abs(p[:, axis] - v) < 0.006).all():
                return axis, end
    return None


moving = [i for i, t in enumerate(by_name[FROM][2]) if of_box(t)]
if not moving:
    raise SystemExit("the box is painted already, nothing done")
if len(moving) != 12:
    raise SystemExit(f"{len(moving)} charcoal triangles of the box, 12 looked for")
by_name[TO][2] = np.concatenate([by_name[TO][2], by_name[FROM][2][moving]])
by_name[FROM][2] = np.delete(by_name[FROM][2], moving, 0)

ao = Image.open(io.BytesIO(png))
print("the shadow map:", ao.size, ao.mode)
draw, (w, h), faces = ImageDraw.Draw(ao), ao.size, 0
for t in by_name[TO][2]:
    tone = TONES.get(of_box(t))
    if tone is None:
        continue
    corners = [(u * w, (1 - v) * h) for u, v in vertices[t, 6:]]
    colour = tone if ao.mode == "L" else (tone,) * 3 + (255,) * (len(ao.getbands()) - 3)
    draw.polygon(corners, fill=colour)
    draw.line(corners + corners[:1], fill=colour, width=7, joint="curve")      # its margin, for the smaller mips
    faces += 1
if faces != 16:
    raise SystemExit(f"{faces} triangles of the box's outside, 16 looked for")
out = io.BytesIO()
ao.save(out, "PNG")
with open(PATH, "wb") as f:
    f.write(head + struct.pack("<i", len(parts)))
    for look, name, t in parts:
        b = name.encode()
        f.write(struct.pack("<6f", *look) + struct.pack("<i", len(b)) + b + struct.pack("<i", t.size) + t.astype("<i4").tobytes())
    f.write(collider + struct.pack("<i", len(out.getvalue())) + out.getvalue() + rest)
print(f"{len(moving)} triangles moved, {faces} repainted in the shadow map; {len(data)} -> {PATH.stat().st_size} bytes")
