"""Bake what unfolds on the trailers (docs/specs/46-unfolding.md) out of the author's .blend files, beside the bodies,
which stay as they are (src/TestTrailer/Models/*.bin is only read).

Run inside Blender from the repo root:
  blender -b --factory-startup -Y -P tools/bake_fold.py -- M models/source/Trailer_Med_V1.blend
  blender -b --factory-startup -Y -P tools/bake_fold.py -- L models/source/Trailer_Max_V1.blend
  blender -b --factory-startup -Y -P tools/bake_fold.py -- S models/source/Trailer_Med_V1.blend   (S's kitchen is M's, smaller)

Out: src/TestTrailer/Fold/<size>.bin, everything in the body's own space (Models/<size>.bin's: x right, y up from the
body's bottom, z toward the car from its front), in the open position. Little endian:
b"OTHF", int version 1; floats rise (the roof's), slide (the drawer's, along x, signed: out); the awning's five: wall x,
y it hangs at, outer x, z from, z to (all 0: none); the drawer's box out of the wall: x, y, z from and to (6 floats);
int legs, each x, z, top y, length as modelled (a leg's mesh is 1 m long, down from its top);
int cuts, each: int kind, the body part's name, int count + triangle numbers in that part (they move: the lid, the hatch);
int pieces, each: int kind, int vertices x 8 floats (position, normal, uv), int submeshes, each: the name, int 1 = wears
the body's part of that name / 0 = its own colour, 3 floats colour (sRGB), int count + indices.
Kinds: 0 the roof, 1 its canvas, 2 the awning, 3 a leg, 4 the kitchen's drawer. A name: int length + utf-8.
"""
import bpy
import math
import struct
import sys
from mathutils import Vector

size, source = sys.argv[sys.argv.index("--") + 1:][:2]
bpy.ops.wm.open_mainfile(filepath=source)
SCALE, UV_METRES = 0.5, 4.0
TALLER, WINDOW = 0.1, "Material.007"     # the roof's canvas under its windows and over them (the owner, 11 December 2026)
ROOF, CANVAS, AWNING, LEG, KITCHEN = range(5)
GEO = {"M": (0.9, -3.67), "L": (0.85, -5.26)}          # bake_model.py's floor and front
floor, front = GEO["L" if size == "L" else "M"]
# The author's objects; panel: the drawer's front from this x on is not taken (the body's own hatch goes out with it)
OBJ = {"M": dict(roof=("ROOF_MAIN", "ROOF_MAIN_OPEN"), canvas="ROOF_AWNING", awning="AWNING SIDE_OPEN", panel=4.125,
                 stoves=("STOVEPLATE_1", "STOVE_PLATE_2")),
       "L": dict(roof=("ROOF_MAIN.001", "ROOF_EXPANDED"), canvas="ROOF_CANVAS", awning="AWNING_OPEN", panel=4.205,
                 stoves=("STOVE_PLATE_1", "STOVE_PLATE_2"))}["L" if size == "L" else "M"]
# The bodies' own parts that move, by the box every vertex of theirs is in: part, low, high (Models/*.bin)
CUTS = {"M": [(ROOF, "Material.004", (-1.21, 1.395, -3.34), (1.21, 1.51, -0.33)),
              (KITCHEN, "PLAIN_GLASS", (-1.21, 0.10, -1.37), (-1.16, 0.56, -0.71)),
              (KITCHEN, "Material.009", (-1.21, 0.10, -1.37), (-1.16, 0.56, -0.71))],
        "L": [(ROOF, "Material.004", (-1.21, 1.395, -5.07), (1.21, 1.51, -1.09)),
              (KITCHEN, "PLAIN_GLASS", (-1.23, 0.04, -1.84), (-1.17, 0.51, -1.17)),
              (KITCHEN, "Material.009", (-1.23, 0.04, -1.84), (-1.176, 0.51, -1.17))],
        "S": [(KITCHEN, "Dark_Green_Greyw/Wrap", (0.687, 0.08, -1.23), (0.89, 0.82, -0.645))]}[size]


def body():
    b = open(f"src/TestTrailer/Models/{size}.bin", "rb").read()
    o = 8
    def rd(f):
        nonlocal o
        v = struct.unpack_from("<" + f, b, o)
        o += struct.calcsize("<" + f)
        return v
    rd("10f"); rd(f"{rd('i')[0]}f")
    for n in ("3f", "10f"):
        for _ in range(rd("i")[0]):
            rd(n)
    n = rd("i")[0]
    v = rd(f"{8 * n}f")
    parts = {}
    for _ in range(rd("i")[0]):
        rd("6f")
        name = rd(f"{rd('i')[0]}s")[0].decode()
        parts[name] = rd(f"{rd('i')[0]}i")
    return [Vector(v[8 * i:8 * i + 3]) for i in range(n)], [v[8 * i + 6:8 * i + 8] for i in range(n)], parts


P, UV, PARTS = body()
cuts = []
for kind, part, lo, hi in CUTS:
    idx = PARTS[part]
    inside = [k for k in range(len(idx) // 3) if all(lo[a] <= P[j][a] <= hi[a] for j in idx[3 * k:3 * k + 3] for a in range(3))]
    if kind == ROOF:   # not the body's own deck under the lid (y 1.4)
        inside = [k for k in inside if not any(abs(P[j].y - 1.4) < 0.0008 for j in idx[3 * k:3 * k + 3])]
        deck = [k for k in range(len(idx) // 3) if all(abs(P[j].y - 1.4) < 0.0008 for j in idx[3 * k:3 * k + 3])]
        area = sum((P[idx[3 * k + 1]] - P[idx[3 * k]]).cross(P[idx[3 * k + 2]] - P[idx[3 * k]]).length / 2 for k in deck)
        print(f"DECK under the lid: {len(deck)} triangles, {area:.2f} m2")
    if not inside:
        sys.exit(f"nothing of '{part}' in its box")
    pts = [P[j] for k in inside for j in idx[3 * k:3 * k + 3]]
    print("CUT", kind, part, len(inside), [tuple(round(f(p[a] for p in pts), 3) for a in range(3)) for f in (min, max)])
    cuts.append((kind, part, inside, pts))


def to_trailer(v):
    return Vector((-v.x * SCALE, (v.z - floor) * SCALE, -(v.y - front) * SCALE))


def srgb(c):
    return c * 12.92 if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055


def colour(mat):
    for n in mat.node_tree.nodes:
        if n.type == "BSDF_PRINCIPLED":
            return tuple(round(srgb(c), 3) for c in n.inputs["Base Color"].default_value[:3])
    return (0.5, 0.5, 0.5)


class Piece:
    def __init__(self, kind):
        self.kind, self.vertices, self.index, self.groups = kind, [], {}, {}

    def vertex(self, p, n, uv=None):
        if uv is None:    # a box projection, 1 per 4 m, by the side the face looks to
            a = max(range(3), key=lambda i: abs(n[i]))
            z = p.z + 2.6     # the bodies reach from 0 to -5.1
            u, v = ((z, p.y), (p.x, z), (p.x, p.y))[a]
            uv = (0.5 + u / UV_METRES / 2, 0.5 + v / UV_METRES / 2)
        row = tuple(round(x, 5) for x in (*p, *n, *uv))
        if row not in self.index:
            self.index[row] = len(self.vertices)
            self.vertices.append(row)
        return self.index[row]

    def triangle(self, key, ps, ns, uvs=(None, None, None), both=False):
        a, b, c = ps
        g = (b - a).cross(c - a)
        if g.length < 1e-9:
            return
        order = (0, 1, 2) if g.dot(ns[0] + ns[1] + ns[2]) >= 0 else (0, 2, 1)
        out = self.groups.setdefault(key, [])
        out += [self.vertex(ps[i], ns[i], uvs[i]) for i in order]
        if both:
            out += [self.vertex(ps[i], -ns[i], uvs[i]) for i in (order[0], order[2], order[1])]

    def mesh(self, o, move=None, keep=None, both=False):
        """An object's triangles, its vertices through `move` (to_trailer), only the faces `keep` says"""
        move = move or to_trailer
        me = o.data
        me.calc_loop_triangles()
        w = o.matrix_world
        nm = w.to_3x3().inverted_safe().transposed()
        cn = me.corner_normals
        for t in me.loop_triangles:
            ps = [w @ me.vertices[i].co for i in t.vertices]
            if keep and not keep(ps):
                continue
            mat = me.materials[t.material_index]
            qs = [move(p) for p in ps]
            # the normal through the same move: the difference of two moved points
            ns = []
            for p, l in zip(ps, t.loops):
                n = (nm @ Vector(cn[l].vector)).normalized()
                ns.append(NORMAL(n))
            self.triangle((mat.name, 0, colour(mat)), qs, ns, both=both)


def plain(n):
    return Vector((-n.x, n.z, -n.y))


NORMAL = plain
pieces, legs, rise, awning = [], [], 0.0, (0.0,) * 5


def bounds(o):
    ps = [o.matrix_world @ v.co for v in o.data.vertices]
    return [Vector(tuple(f(p[i] for p in ps) for i in range(3))) for f in (min, max)]


obj = bpy.data.objects
if size != "S":
    shut, open_ = (bounds(obj[n]) for n in OBJ["roof"])
    rise = (open_[0].z - shut[0].z) * SCALE + 2 * TALLER
    canvas = obj[OBJ["canvas"]]
    for p in canvas.data.polygons:
        p.use_smooth = True
    canvas.data.set_sharp_from_angle(angle=math.radians(40))
    # the roof higher than the author's: the canvas taller under its windows and over them, the windows as they are
    glass = [to_trailer(canvas.matrix_world @ canvas.data.vertices[i].co).y for p in canvas.data.polygons
             if canvas.data.materials[p.material_index].name == WINDOW for i in p.vertices]
    ws = [to_trailer(canvas.matrix_world @ v.co).y for v in canvas.data.vertices]
    c0, w0, w1, c1 = min(ws), min(glass), max(glass), max(ws)
    print(f"CANVAS {c0:.3f} to {c1:.3f}, its windows {w0:.3f} to {w1:.3f}: {2 * TALLER:.2f} m taller")
    def taller(p):
        q = to_trailer(p)
        y = q.y
        q.y = (y + TALLER * (y - c0) / (w0 - c0) if y < w0 else y + TALLER if y <= w1
               else y + TALLER + TALLER * (y - w1) / (c1 - w1))
        return q
    pieces.append(Piece(CANVAS))
    pieces[-1].mesh(canvas, move=taller)
    sheet = obj[OBJ["awning"]]
    # One skin, laid out anew on the author's (a hang along x, level along the trailer), seen from both sides. His has two
    # skins 4 mm apart; thinned out (0.0.46) the lower one came through the upper in stripes.
    lo, hi = bounds(sheet)
    inv = sheet.matrix_world.inverted()
    def height(x):
        x = min(max(x, lo.x + 0.002), hi.x - 0.002)
        top, down = (inv @ Vector((x, (lo.y + hi.y) / 2 + 0.013, z)) for z in (hi.z + 1, lo.z - 1))
        hit, at, _, _ = sheet.ray_cast(top, (down - top).normalized())
        if not hit:
            sys.exit(f"the awning has nothing at x {x:.3f}")
        return (sheet.matrix_world @ at).z
    ACROSS, ALONG = 24, 6
    rows = []
    for i in range(ACROSS + 1):
        x = lo.x + (hi.x - lo.x) * i / ACROSS
        e = (hi.x - lo.x) / ACROSS / 2
        x0, x1 = max(x - e, lo.x + 0.002), min(x + e, hi.x - 0.002)
        rows.append((x, height(x), Vector((-(height(x1) - height(x0)) / (x1 - x0), 0, 1)).normalized()))
    cloth = Piece(AWNING)
    mat = sheet.data.materials[0]
    for (xa, za, na), (xb, zb, nb) in zip(rows, rows[1:]):
        for j in range(ALONG):
            ya, yb = (lo.y + (hi.y - lo.y) * (j + d) / ALONG for d in (0, 1))
            q = [to_trailer(Vector(p)) for p in ((xa, ya, za), (xb, ya, zb), (xb, yb, zb), (xa, yb, za))]
            n = [plain(v) for v in (na, nb, nb, na)]
            for t in ((0, 1, 2), (0, 2, 3)):
                cloth.triangle((mat.name, 0, colour(mat)), [q[k] for k in t], [n[k] for k in t], both=True)
    pieces.append(cloth)
    lo, hi = bounds(sheet)
    a, b = to_trailer(lo), to_trailer(hi)
    awning = (a.x, max(a.y, b.y), b.x, min(a.z, b.z), max(a.z, b.z))
    rod = obj["AWNING_ROD_L1"].data.materials[0]
    for n in ("AWNING_ROD_L1", "AWNING_ROD_L2"):
        lo, hi = bounds(obj[n])
        mid = to_trailer((lo + hi) / 2)
        top, length, r = awning[1], (hi.z - lo.z) * SCALE, max(0.0125, (hi.x - lo.x) * SCALE / 2)
        legs.append((mid.x, mid.z, top, length))
        leg = Piece(LEG)
        for k in range(10):
            a0, a1 = (2 * math.pi * (k + d) / 10 for d in (0, 1))
            n0, n1 = (Vector((math.cos(x), 0, math.sin(x))) for x in (a0, a1))
            c = Vector((mid.x, top, mid.z))
            q = [c + n0 * r, c + n1 * r, c + n1 * r - Vector((0, 1, 0)), c + n0 * r - Vector((0, 1, 0))]
            key = (rod.name, 0, colour(rod))
            leg.triangle(key, (q[0], q[1], q[2]), (n0, n1, n1))
            leg.triangle(key, (q[0], q[2], q[3]), (n0, n1, n0))
            up = Vector((0, 1, 0))
            leg.triangle(key, (c, q[0], q[1]), (up, up, up))
        pieces.append(leg)

# The drawer: the author's without its front, the body's own hatch being that
kit, box = obj["KITCHENETTE"], Piece(KITCHEN)
hatch = next(c for c in cuts if c[0] == KITCHEN)
hlo, hhi = (Vector(tuple(f(p[a] for p in hatch[3]) for a in range(3))) for f in (min, max))
klo, khi = bounds(kit)
inside = lambda ps: max(p.x for p in ps) <= OBJ["panel"] + 0.01 and not all(abs(p.x - ps[0].x) < 0.001 and p.x > OBJ["panel"] - 0.01 for p in ps)
if size != "S":
    # out so far that the hatch stands where the author's front does (its outer face)
    slide = to_trailer(khi).x - hlo.x
    box.mesh(kit, keep=inside)
    for n in OBJ["stoves"]:
        box.mesh(obj[n])
else:
    # M's, mirrored to the right side, narrower and shorter, behind the S's own box, whose whole body goes out
    slide, depth = 0.55, 0.55
    lo, hi = Vector((2.4, -2.18, 1.14)), Vector((4.13, -0.99, 1.86))
    zmid, half, low, high = (hlo.z + hhi.z) / 2, (hhi.z - hlo.z) / 2 - 0.035, hlo.y + 0.03, 0.50
    def to_s(p):
        u = ((p[a] - lo[a]) / (hi[a] - lo[a]) for a in range(3))
        x, y, z = u
        return Vector((hlo.x + slide - depth + x * depth, low + z * (high - low), zmid + half - 2 * half * y))
    NORMAL = lambda n: Vector((n.x, n.z, -n.y))
    box.mesh(kit, move=to_s, keep=inside)
    for n in OBJ["stoves"]:
        a, b = bounds(obj[n])
        c = (a + b) / 2
        at = to_s(c)
        # round still: one scale both ways
        box.mesh(obj[n], move=lambda p, c=c, at=at: at + Vector(((p.x - c.x) * 0.38, (p.z - c.z) * 0.3 + 0.012, -(p.y - c.y) * 0.38)))
pieces.append(box)
xs = [v[0] for v in box.vertices]
ends = (hlo.x + slide, hhi.x + slide)
room = (min(*xs, *ends), hlo.y, hlo.z, max(*xs, *ends), hhi.y, hhi.z)

name = lambda s: struct.pack("<i", len(s.encode())) + s.encode()
out = f"src/TestTrailer/Fold/{size}.bin"
with open(out, "wb") as f:
    f.write(b"OTHF" + struct.pack("<i", 1) + struct.pack("<13f", rise, slide, *awning, *room))
    f.write(struct.pack("<i", len(legs)) + b"".join(struct.pack("<4f", *l) for l in legs))
    f.write(struct.pack("<i", len(cuts)))
    for kind, part, tris, _ in cuts:
        f.write(struct.pack("<i", kind) + name(part) + struct.pack(f"<{len(tris) + 1}i", len(tris), *tris))
    f.write(struct.pack("<i", len(pieces)))
    for p in pieces:
        f.write(struct.pack("<2i", p.kind, len(p.vertices)) + b"".join(struct.pack("<8f", *v) for v in p.vertices))
        f.write(struct.pack("<i", len(p.groups)))
        for (mat, worn, rgb), idx in p.groups.items():
            f.write(name(mat) + struct.pack("<i3f", worn, *rgb) + struct.pack(f"<{len(idx) + 1}i", len(idx), *idx))
print(f"FOLD {size}: rise {rise:.3f}, slide {slide:.3f}, awning {[round(x, 3) for x in awning]}, room {[round(x, 3) for x in room]}, legs {[[round(x, 3) for x in l] for l in legs]}")
for p in pieces:
    lo, hi = ([round(f(v[a] for v in p.vertices), 3) for a in range(3)] for f in (min, max))
    print("PIECE", p.kind, len(p.vertices), "vertices", lo, hi, {k: len(i) // 3 for k, i in p.groups.items()})
