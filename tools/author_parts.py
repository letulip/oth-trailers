"""What the author added to M and L on 10 December 2026, into the bodies (docs/specs/53-author-parts.md).

Run inside Blender from the repo root (the author's .blend files in models/source, a body as tools/bake_model.py left it):
  blender -b --factory-startup -Y -P tools/author_parts.py -- M
  blender -b --factory-startup -Y -P tools/author_parts.py -- L
then tools/bake_fold.py for that size (the hatch's triangles) and tools/snow_scale.py.

The body's layout (UV0) stays: the liveries and the players' PNGs lie on it. So nothing is unwrapped anew:
- out go the old door, the hatches and windows the author moved, and the walls he cut (L's front and rear, M's front);
- in come his: what is of a wall's colour wears the body's own painted part, its uv the wall's carried on (a livery goes
  over it as over the wall); all else goes to parts named PLAIN_...: no livery, a white shadow map, uv by a box;
- the shadow map is baked anew on the same layout, so the old door leaves no shade on the wall.
Binary layout: tools/bake_model.py. A body that has them already is left as it is.
"""
import bpy
import math
import struct
import sys
from mathutils import Vector

size = sys.argv[sys.argv.index("--") + 1]
SCALE, UV_A_METRE = 0.5, 0.16
PATH = f"src/TestTrailer/Models/{size}.bin"
floor, front = {"M": (0.9, -3.67), "L": (0.85, -5.26)}[size]      # bake_model.py's
WALLS = {"M": ("Material.006", "Material.009"), "L": ("Material.009", "MAT_POSTER_LEFT_BODY")}[size]      # what a livery paints

# The boxes are in the author's own units and axes, as Blender shows them (x to the trailer's left, y back, z up): OUT,
# the old triangles that go (the part, the box all their corners are in); WHOLE, objects taken as they are; FACES, faces
# of the body the box holds (and of these materials); MOVE, triangles that only shift
if size == "M":
    SOURCE, BODY = "Trailer_Med_V1", "BODY_MAIN"
    OUT = [("Material.013", (2.30, 1.31, 0.99), (2.42, 2.43, 3.21)), ("Material", (2.30, 1.31, 0.99), (2.42, 2.43, 3.21)),      # the door
           ("Material.013", (2.32, -2.24, 1.10), (2.42, -0.92, 2.02)),                                                           # the kitchen's hatch
           ("Material.006", (-2.36, -3.68, 2.23), (2.36, -2.94, 3.68))]                                                          # the front's upper panel
    WHOLE = ["AWNING_SIDE_CLOSED", "DOOR_MAIN", "DOOR_HANDLE", "WINDOW_LEFT.002", "WINDOW_LEFT.003",
             "PANEL_SIDE_11", "PANEL_SIDE_L2", "PANEL_SIDE_R1", "PANEL_SIDE_R2",
             "REFLECTOR_1", "REFLECTOR_2", "REFLECTOR_3", "REFLECTOR_4", "REFLECTOR_5", "REFLECTOR_6", "REFLECTOR_9", "REFLECTOR_10"]
    FACES = [((-2.4, -3.7, 2.2), (2.4, -2.94, 3.7), ("MAT_POSTER_LEFT_BODY", "Material.006", "Material.011", "Material.014"))]
    MOVE = []
else:
    SOURCE, BODY = "Trailer_Max_V1", "MAIN_BODY"
    OUT = [("Material.013", (2.32, 2.83, 0.95), (2.42, 3.95, 3.17)), ("Material", (2.32, 2.83, 0.95), (2.42, 3.95, 3.17)),      # the door
           ("Material.013", (2.35, -2.91, 2.44), (2.45, -1.59, 3.36)), ("Material.013", (2.35, -2.91, 0.94), (2.45, -1.59, 1.86)),
           ("Material.013", (-2.45, -2.91, 2.44), (-2.35, -1.59, 3.36)), ("Material.013", (-2.45, 3.09, 2.44), (-2.35, 4.41, 3.36)),
           ("MAT_POSTER_LEFT_BODY", (-2.3, 4.80, 0.9), (2.3, 4.84, 3.6)),                                                       # the rear
           ("MAT_POSTER_LEFT_BODY", (-1.8, -5.2, 1.2), (1.8, -4.5, 3.3))]                                                       # the front
    WHOLE = ["AWNING_SIDE", "AWNING_REAR", "DOOR_MAIN", "DOOR_HANDLE", "WINDOW_LEFT", "WINDOW_LEFT.001", "WINDOW_RIGHT", "WINDOW_RIGHT.001",
             "WINDOW_RIGHT.002", "WINDOW_RIGHT2", "REFLECTOR_1", "REFLECTOR_2", "REFLECTOR_4", "REFLECTOR_5", "REFLECTOR_6", "REFLECTOR_7",
             "REFLECTOR_8", "REFLECTOR_9", "REFLECTOR_10", "REFLECTOR_11"]
    FACES = [((-2.29, 4.72, 0.91), (2.29, 4.826, 3.585), ("MAT_POSTER_LEFT_BODY", "Material.004")),
             ((-1.8, -5.2, 1.2), (1.8, -4.5, 3.3), ("MAT_POSTER_LEFT_BODY", "Material.003"))]
    # the rear's warning triangle, down to the recess
    MOVE = [(("Alu", "Material.020"), (1.7, 4.86, 3.1), (2.4, 4.94, 3.7), (-0.22, -0.125, -2.155))]
PAINTED = ("MAT_POSTER_LEFT_BODY",)
if size == "M":
    PAINTED += ("Material.006",)
# The author's other materials: the part they go to (a name with GLASS is glass on the car shader's mask)
PLAIN = {"Material.013": "PLAIN_GLASS", "Material.003": "PLAIN_GLASS_PANE", "Material.007": "PLAIN_GLASS_PANE", "Material.014": "PLAIN_GLASS_PANE",
         "Material.011": "PLAIN_FRAME", "Material.004": "PLAIN_DARK", "Material.008": "PLAIN_CANVAS", "Alu": "PLAIN_ALU", "Material.016": "PLAIN_REFLECTOR"}


def to_trailer(v):
    return Vector((-v[0] * SCALE, (v[2] - floor) * SCALE, -(v[1] - front) * SCALE))


def author(p):
    return (-p[0] / SCALE, front - p[2] / SCALE, floor + p[1] / SCALE)


def inside(q, lo, hi):
    return all(a - 1e-4 <= x <= b + 1e-4 for x, a, b in zip(q, lo, hi))


# --- the body as it is ---------------------------------------------------------------------------------------------------
data = open(PATH, "rb").read()
at = 8


def rd(f):
    global at
    v = struct.unpack_from("<" + f, data, at)
    at += struct.calcsize("<" + f)
    return v


rd("10f"), rd(f"{rd('i')[0]}f")
lower = bytearray(data)
for f in ("3f", "10f"):
    for _ in range(rd("i")[0]):
        here, v = at, rd(f)
        if f == "3f" and size == "L":      # the spares hang 5 cm lower: the awning's rear bag is over them
            struct.pack_into("<3f", lower, here, v[0], v[1] - 0.05, v[2])
head = bytes(lower[:at])
vertices = [list(rd("8f")) for _ in range(rd("i")[0])]
parts = []            # [look (r, g, b, a, metallic, smoothness), name, triangles]
for _ in range(rd("i")[0]):
    look = rd("6f")
    name = rd(f"{rd('i')[0]}s")[0].decode()
    idx = rd(f"{rd('i')[0]}i")
    parts.append([look, name, [idx[k:k + 3] for k in range(0, len(idx), 3)]])
start = at
rd(f"{3 * rd('i')[0]}f"), rd(f"{rd('i')[0]}i")
collider = data[start:at]
png = rd(f"{rd('i')[0]}s")[0]
if at != len(data):
    sys.exit(f"{len(data) - at} bytes past the body's end")
if any(p[1].startswith("PLAIN_") for p in parts):
    print(f"{size}: has the author's parts already, left as it is")
    sys.exit(0)
P = [Vector(v[:3]) for v in vertices]
by_name = {p[1]: p for p in parts}


class Wall:
    """A painted triangle of the body: its plane, and its uv carried on over that plane"""

    def __init__(self, part, t):
        self.part = part
        a, b, c = (P[i] for i in t)
        self.a, self.e1, self.e2 = a, b - a, c - a
        n = self.e1.cross(self.e2)
        self.area, self.n = n.length / 2, n.normalized()
        self.uv = [Vector(vertices[i][6:8]) for i in t]

    def bary(self, p):
        d = p - self.a
        d11, d12, d22, g1, g2 = self.e1.dot(self.e1), self.e1.dot(self.e2), self.e2.dot(self.e2), d.dot(self.e1), d.dot(self.e2)
        det = d11 * d22 - d12 * d12
        return (d22 * g1 - d12 * g2) / det, (d11 * g2 - d12 * g1) / det

    def at(self, p):
        s, t = self.bary(p)
        return self.uv[0] + (self.uv[1] - self.uv[0]) * s + (self.uv[2] - self.uv[0]) * t

    def off(self, p):
        s, t = self.bary(p)
        return max(0.0, -s, -t, s + t - 1.0)


walls = [Wall(w, t) for w in WALLS for t in by_name[w][2] if (P[t[1]] - P[t[0]]).cross(P[t[2]] - P[t[0]]).length > 0.01]


def wall_of(p, n):
    """The wall a painted face lies on: looking its way, the nearest plane (12 cm at most), then the triangle over it"""
    near = [w for w in walls if w.n.dot(n) > 0.97 and abs((p - w.a).dot(w.n)) < 0.12]
    if not near:
        return None
    flat = min(abs((p - w.a).dot(w.n)) for w in near)
    near = [w for w in near if abs((p - w.a).dot(w.n)) < flat + 0.005]
    return min(near, key=lambda w: (w.off(p), -w.area))


# --- out, and moved ------------------------------------------------------------------------------------------------------
for name, lo, hi in OUT:
    part = by_name[name]
    kept = [t for t in part[2] if not all(inside(author(P[i]), lo, hi) for i in t)]
    print(f"OUT {name}: {len(part[2]) - len(kept)} triangles {lo}..{hi}")
    if len(kept) == len(part[2]):
        sys.exit("nothing of it there")
    part[2] = kept
for names, lo, hi, by in MOVE:
    moving = {i for n in names for t in by_name[n][2] if all(inside(author(P[i]), lo, hi) for i in t) for i in t}
    staying = {i for p in parts for t in p[2] for i in t if not (p[1] in names and all(inside(author(P[j]), lo, hi) for j in t))}
    print(f"MOVE {names}: {len(moving)} vertices by {by}")
    if not moving or moving & staying:
        sys.exit("nothing to move, or shared with what stays")
    for i in moving:
        vertices[i][:3] = to_trailer(Vector(author(P[i])) + Vector(by))
        P[i] = Vector(vertices[i][:3])

# --- in ------------------------------------------------------------------------------------------------------------------
bpy.ops.wm.open_mainfile(filepath=f"models/source/{SOURCE}.blend")
deps = bpy.context.evaluated_depsgraph_get()
index, looks, added, spread = {}, {}, {}, 0.0


def srgb(c):
    return c * 12.92 if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055


def look_of(mat):
    for n in mat.node_tree.nodes:
        if n.type == "BSDF_PRINCIPLED":
            c = [round(srgb(x), 3) for x in n.inputs["Base Color"].default_value[:3]]
            return (*c, 1.0, n.inputs["Metallic"].default_value, 1.0 - n.inputs["Roughness"].default_value)


def vertex(p, n, uv):
    row = tuple(round(x, 5) for x in (*p, *n, *uv))
    if row not in index:
        index[row] = len(vertices)
        vertices.append(list(row))
        P.append(Vector(row[:3]))
    return index[row]


def box_uv(p, n):
    a = max(range(3), key=lambda i: abs(n[i]))
    u, v = ((p.z + 2.5, p.y), (p.x, p.z + 2.5), (p.x, p.y))[a]
    return 0.5 + u * UV_A_METRE, 0.5 + v * UV_A_METRE


def take(o, boxes=None):
    """An object's triangles; boxes: only the faces wholly in one, of its materials"""
    global spread
    me = o.evaluated_get(deps).to_mesh()
    me.calc_loop_triangles()
    w = o.matrix_world
    nm = w.to_3x3().inverted_safe().transposed()
    for t in me.loop_triangles:
        ps = [w @ me.vertices[i].co for i in t.vertices]
        poly = [w @ me.vertices[i].co for i in me.polygons[t.polygon_index].vertices]
        slot = o.material_slots[t.material_index].material if t.material_index < len(o.material_slots) else None
        if slot is None or (boxes and not any(slot.name in mats and all(inside(q, lo, hi) for q in poly) for lo, hi, mats in boxes)):
            continue
        qs = [to_trailer(p) for p in ps]
        g = (qs[1] - qs[0]).cross(qs[2] - qs[0])
        if g.length < 1e-9:
            continue
        ns = []
        for l in t.loops:
            n = (nm @ Vector(me.corner_normals[l].vector)).normalized()
            ns.append(Vector((-n.x, n.z, -n.y)))
        if g.dot(ns[0] + ns[1] + ns[2]) < 0:
            qs[1], qs[2], ns[1], ns[2] = qs[2], qs[1], ns[2], ns[1]
            g = -g
        flat = g.normalized()
        middle = (qs[0] + qs[1] + qs[2]) / 3
        wall = None
        if slot.name in PAINTED:
            pts = [to_trailer(p) for p in poly]
            mid = sum(pts, Vector()) / len(pts)
            wall = wall_of(mid, flat)
            if wall is None:      # a reveal, a sill: the wall's colour at its edge
                wall = min((w for w in walls if abs((mid - w.a).dot(w.n)) < 0.12), key=lambda w: (w.off(mid), -w.area), default=None)
                if wall is None:
                    sys.exit(f"{o.name}: a painted face at {tuple(round(x, 2) for x in author(mid))} on no wall")
            part, uvs = wall.part, [wall.at(q) for q in qs]
            others = [x for x in walls if x.part == wall.part and x.n.dot(wall.n) > 0.999 and abs((x.a - wall.a).dot(wall.n)) < 0.005]
            for q in qs:
                best = min(others, key=lambda x: (x.off(q), -x.area))
                spread = max(spread, (best.at(q) - wall.at(q)).length)
        else:
            part = PLAIN[slot.name]
            looks.setdefault(part, look_of(slot))
            uvs = [box_uv(q, flat) for q in qs]
        added.setdefault(part, []).append(tuple(vertex(q, n, uv) for q, n, uv in zip(qs, ns, uvs)))
    o.evaluated_get(deps).to_mesh_clear()


for name in WHOLE:
    take(bpy.data.objects[name])
take(bpy.data.objects[BODY], FACES)
for name, tris in sorted(added.items()):
    print(f"IN {name}: {len(tris)} triangles")
    if name in by_name:
        by_name[name][2] += tris
    else:
        parts.append([looks[name], name, tris])
print(f"the walls' uv carried on: within {spread:.4f} of the triangle over each corner")
if spread > 0.01:
    sys.exit("a painted face reaches over two pieces of the layout")
print("gone:", [p[1] for p in parts if not p[2]])
parts = [p for p in parts if p[2]]
far = [i for p in parts if p[1] in WALLS for t in p[2] for i in t if not all(0 <= x <= 1 for x in vertices[i][6:8])]
if far:
    sys.exit(f"{len(far)} painted corners off the layout")

# --- the shadow map, anew on the same layout (bake_model.py's way) --------------------------------------------------------
bpy.ops.wm.read_factory_settings(use_empty=True)
ao = bpy.data.images.new("ao", 1024, 1024, alpha=False)


def mesh(name, tris, out=0.0):
    me = bpy.data.meshes.new(name)
    at = [P[i] + (P[t[1]] - P[t[0]]).cross(P[t[2]] - P[t[0]]).normalized() * out for t in tris for i in t]
    me.from_pydata([(q.x, -q.z, q.y) for q in at], [], [(3 * k, 3 * k + 1, 3 * k + 2) for k in range(len(tris))])
    layer = me.uv_layers.new(name="atlas")
    for k, i in enumerate(i for t in tris for i in t):
        layer.data[k].uv = vertices[i][6:8]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    node = mat.node_tree.nodes.new("ShaderNodeTexImage")
    node.image = ao
    mat.node_tree.nodes.active = node
    me.materials.append(mat)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


baked, over = [], []
fresh = {t for tris in added.values() for t in tris}


def texels(t):
    a, b, c = (Vector(vertices[i][6:8]) * 1024 for i in t)
    return abs((b - a).x * (c - a).y - (b - a).y * (c - a).x) / 2


for p in parts:      # a face drawn from both sides (add() in bake_model.py: the face, then its back) bakes as its front
    tris, last = [], None
    for t in p[2]:
        key = frozenset(tuple(round(x, 4) for x in P[i]) for i in t)
        if key != last:
            tris.append(t)
            last = key
        else:
            last = None
    if p[1].startswith("PLAIN_"):
        mesh(p[1], tris)
        continue
    old = [t for t in tris if t not in fresh]
    if old:
        baked.append(mesh(p[1], old))
    # a door or a hatch shares the wall's texels with the wall it covers: it bakes last, over the covered wall's black,
    # and 6 mm out: two of M's hatches lie a millimetre inside the wall
    top = [t for t in tris if t in fresh and texels(t) > 2]
    side = [t for t in tris if t in fresh and texels(t) <= 2]
    if top:
        over.append(mesh(p[1] + " over", top, 0.006))
    if side:
        mesh(p[1] + " edges", side)
bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 2.5, -0.67))
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 96
sc.world = bpy.data.worlds.new("w")
sc.world.light_settings.distance = 0.3
sc.render.bake.margin = 4
bpy.ops.object.select_all(action="DESELECT")
for o in baked:
    o.select_set(True)
bpy.context.view_layer.objects.active = baked[0]
bpy.ops.object.bake(type="AO", use_selected_to_active=False)
if over:
    sc.render.bake.margin = 2
    bpy.ops.object.select_all(action="DESELECT")
    for o in over:
        o.select_set(True)
    bpy.context.view_layer.objects.active = over[0]
    bpy.ops.object.bake(type="AO", use_selected_to_active=False, use_clear=False)
out = f"preview/model/{size}_ao.png"
ao.filepath_raw = out; ao.file_format = "PNG"; ao.save()
png = open(out, "rb").read()

with open(PATH, "wb") as f:
    f.write(head + struct.pack("<i", len(vertices)) + b"".join(struct.pack("<8f", *v) for v in vertices) + struct.pack("<i", len(parts)))
    for look, name, tris in parts:
        raw = name.encode()
        f.write(struct.pack("<6f", *look) + struct.pack("<i", len(raw)) + raw + struct.pack(f"<{3 * len(tris) + 1}i", 3 * len(tris), *(i for t in tris for i in t)))
    f.write(collider + struct.pack("<i", len(png)) + png)
print(f"{size}: {len(data)} -> {len(head)} + ... bytes, {sum(len(p[2]) for p in parts)} triangles, {len(vertices)} vertices, parts {[p[1] for p in parts]}")
