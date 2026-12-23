"""Bake an author's trailer model (FBX) into the bench's own binary model, embedded in TestTrailer.dll.

Run inside Blender (5.x), a size at a time:
  blender -b --python tools/bake_model.py -- S "models/source/Trailer_Min_V1.fbx" src/TestTrailer/Models/S.bin
  blender -b --python tools/bake_model.py -- M "models/source/Trailer_Med_V1.fbx" src/TestTrailer/Models/M.bin
  blender -b --python tools/bake_model.py -- L "models/source/Trailer_Max_V1.fbx" src/TestTrailer/Models/L.bin

What it does (docs/specs/14-three-models.md):
- drops what the bench draws itself: the wheels, hubs, axles and leaf springs, the chassis, the A-frame and the coupler,
  the jockey wheel and its clamp, the mud flaps (the car's own hang there), the spare wheels (the car's own wheel is drawn in their places, kept as points), and the
  author's cutters (CUT_*);
- the number plate (108 000 triangles) becomes a plain box of its size; the gas bottle and the jerry cans are decimated
  to 1200-1500 triangles;
- scales the model by 0.5 (it is built about twice real size) and moves it into the trailer's space: x right, y up, z
  toward the car, the body's floor at y 0, its front at z 0;
- one submesh per colour (sRGB; equal colours merged), the lamps' lenses apart as LAMP_TAIL (red) and LAMP_REVERSE
  (white) by their own colour, so the names are right where the author swapped them (Min); hard edges kept; every triangle wound as its normal says (objects with a
  mirrored scale too); open shells (a wheel arch, a mount) drawn from both sides;
- a texture layout (UV0) as the game's cars have: one atlas of the whole body (smart projection, every face its own
  place), and an ambient-occlusion map baked on it (Cycles, the ground under the wheels included) – the car shader's
  _AO_Texture, which it uses for where dirt gathers; its tiled damage texture goes on the same layout;
- the rear corner stands (JACKBAR posts and JACKPLATE feet) out of the body, kept as measures, so the mod lowers them
  to the ground when the trailer is parked (a model with one stand gets its mirror on the other side);
- a convex collider of the body, at most 100 vertices.

Binary layout (little endian): b"OTHM", int version 5, floats length, width, height, wheelX, railX, archFront, archBack,
archTop, railFront, railBack, int axleCount + floats (each axle behind the body's front), int spareCount + per spare 3 floats (the middle of
its inner face, against the wall), int standCount + per stand 10 floats (post x, z, bottom y, top y, half
size; foot x, z, half x, half z, thickness), int vertexCount x (3 floats position, 3 floats normal, 2 floats uv), int submeshCount, per
submesh: 4 floats colour (sRGB), 2 floats metallic, smoothness, int nameLength + utf-8 name, int indexCount + indices;
int colliderVertexCount + positions, int colliderIndexCount + indices; int pngLength + the AO map (PNG, 1024²).
"""
import bpy
import bmesh
import math
import re
import struct
import sys
from mathutils import Vector

size, source, out = sys.argv[sys.argv.index("--") + 1:][:3]
SCALE = 0.5
MAX_HULL = 100
UV_METRES = 4.0
# Measures in the model's own units (Blender, z up, the front toward -y): floor = the body's bottom, on our frame; roof =
# the body's top (S without its awning); half = half the body's width; wheel = the tyres' middle; rail = our rails'
# middle, inside the model's own chassis rails; arch = the wheel wells' opening;
# rails = the model's own chassis rails' ends (ours are as long)
MODELS = {
    "S": dict(floor=1.15, front=-3.325, back=1.981, roof=2.975, half=1.775, axles=[-0.05], wheel=1.72, rail=1.27,
              arch=(-0.92, 0.82, 1.629), rails=(-2.219, 1.981), hull=r"BODY_MAIN|FRONT STORE|OUTBOX\d|PLATE1|AWNING"),
    "M": dict(floor=0.9, front=-3.67, back=3.0, roof=3.905, half=2.4, axles=[0.45], wheel=2.21, rail=1.62,
              arch=(-0.42, 1.32, 1.62), rails=(-2.8, 2.5), hull=r"BODY_MAIN|ROOF_MAIN|STORAGE_FRONT.*"),
    "L": dict(floor=0.85, front=-5.26, back=4.875, roof=3.855, half=2.4, axles=[-0.6, 1.2], wheel=2.21, rail=1.62,
              arch=(-1.57, 2.17, 1.57), rails=(-4.61, 4.59), hull=r"MAIN_BODY|ROOF_MAIN"),
}
M = MODELS[size]
# Ours for what the author has not mended yet (the owner's word, 25 November 2026): a wall painted as the other one, and the
# wheel wells closed from their liner's top (z 1.4) to the opening's (1.6), each as four corners on the +x side, mirrored
PAINT = {"M": {("BODY_MAIN", "Material.003"): "Material.009"}}.get(size, {})
WELLS = {"M": ("Material.004", [
    ((1.9, -0.2, 1.4), (1.9, 1.1, 1.4), (1.9, 1.03, 1.6), (1.9, -0.13, 1.6)),        # the inner wall, up from the liner
    ((1.9, -0.13, 1.6), (1.9, 1.03, 1.6), (2.26, 1.03, 1.6), (2.26, -0.13, 1.6)),    # the ceiling, out to the wall
    ((1.9, 1.1, 1.4), (2.26, 1.1, 1.4), (2.26, 1.03, 1.6), (1.9, 1.03, 1.6)),        # the slopes' upper ends
    ((1.9, -0.2, 1.4), (2.26, -0.2, 1.4), (2.26, -0.13, 1.6), (1.9, -0.13, 1.6)),
])}.get(size)
DROP = re.compile(r"(AxleAssembly|SuspensionVisuals|WheelPivot_[LR]|TrailerAxle|WHEEL_HUB_\w+|RIM_\w+|TYRE_\w+|LEAFSPRING_\w+|"
                  r"CHASSIS_MAIN|TONGUE_[\w ]+|HITCH_COUPLER|Jockey[\w ]+|CUT_\w+|MUDFLAP_\w+)(\.\d+)?$")
DECIMATE = ((re.compile(r"GASBOTTLE_ACTUAL"), 1500), (re.compile(r"JERRYCAN_ACTUAL"), 1200))
BOX = re.compile(r"CA Lic Plate")
HULL = re.compile(rf"({M['hull']})$")


def to_trailer(v):
    return Vector((-v.x * SCALE, (v.z - M["floor"]) * SCALE, -(v.y - M["front"]) * SCALE))


def srgb(c):
    return c * 12.92 if c <= 0.0031308 else 1.055 * (c ** (1 / 2.4)) - 0.055


def bounds(o):
    ps = [o.matrix_world @ v.co for v in o.data.vertices]
    return Vector(tuple(min(p[i] for p in ps) for i in range(3))), Vector(tuple(max(p[i] for p in ps) for i in range(3)))


def triangles(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=source)
bpy.context.view_layer.update()
before = sum(triangles(o) for o in bpy.data.objects if o.type == "MESH")

# The spare wheels: where they hang, before they go
spares = []
for o in bpy.data.objects:
    if o.type == "MESH" and o.name.startswith("TYRE_SPARE"):
        lo, hi = bounds(o)
        spares.append(to_trailer(Vector(((lo.x + hi.x) / 2, max(lo.y, M["back"]), (lo.z + hi.z) / 2))))
spares.sort(key=lambda p: p.x)

# The rear corner stands: post and foot measured, then out of the body (drawn and lowered by the mod)
STAND = re.compile(r"(JACKBAR|JACKPLATE)_\w+(\.\d+)?$")
posts, feet = [], []
for o in bpy.data.objects:
    if o.type == "MESH" and STAND.match(o.name):
        lo, hi = bounds(o)
        a, b = to_trailer(lo), to_trailer(hi)
        lo, hi = Vector(tuple(min(a[i], b[i]) for i in range(3))), Vector(tuple(max(a[i], b[i]) for i in range(3)))
        (posts if o.name.startswith("JACKBAR") else feet).append((lo, hi))
stands = []
for lo, hi in posts:
    cx, cz = (lo.x + hi.x) / 2, (lo.z + hi.z) / 2
    foot = min(feet, key=lambda f: ((f[0].x + f[1].x) / 2 - cx) ** 2 + ((f[0].z + f[1].z) / 2 - cz) ** 2) if feet else None
    fx, fz = ((foot[0].x + foot[1].x) / 2, (foot[0].z + foot[1].z) / 2) if foot else (cx, cz)
    fhx, fhz, ft = ((foot[1].x - foot[0].x) / 2, (foot[1].z - foot[0].z) / 2, foot[1].y - foot[0].y) if foot else (0.05, 0.05, 0.01)
    stands.append([cx, cz, lo.y, hi.y, max(hi.x - lo.x, hi.z - lo.z) / 2, fx, fz, fhx, fhz, max(ft, 0.008)])
if len(stands) == 1:
    s = list(stands[0]); s[0], s[5] = -s[0], -s[5]; stands.append(s)
stands.sort(key=lambda s: s[0])

dropped = []
for name in [o.name for o in bpy.data.objects]:
    if DROP.match(name) or STAND.match(name):
        dropped.append(name)
        o = bpy.data.objects[name]
        bpy.data.objects.remove(o, do_unlink=True)
left = [o for o in bpy.data.objects if o.type == "MESH"]
for word in ("RIM", "TYRE", "AXLE", "SPRING", "HITCH", "JOCKEY", "CHASSIS", "TONGUE", "CUT_"):
    for o in left:
        if word in o.name.upper():
            sys.exit(f"'{o.name}' was to be dropped")

for o in left:
    for pattern, target in DECIMATE:
        if pattern.match(o.name):
            m = o.modifiers.new("decimate", "DECIMATE")
            m.ratio = min(1.0, target / max(1, triangles(o)))
            bpy.context.view_layer.objects.active = o
            with bpy.context.temp_override(object=o, active_object=o):
                bpy.ops.object.modifier_apply(modifier=m.name)

# The atlas: one UV layout for every part together, every face its own place (as a car's), the last 3 % of the square
# kept free for faces the bake adds itself (the plate's box, the wells' patches); then the AO map baked on it
AO_SIZE, RESERVED = 1024, (0.99, 0.99)
meshes = [o for o in bpy.data.objects if o.type == "MESH" and not BOX.match(o.name)]
for o in meshes:
    layer = o.data.uv_layers.new(name="atlas")
    o.data.uv_layers.active = layer
    layer.active_render = True
bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004, area_weight=0.0, correct_aspect=True, scale_to_bounds=False)
bpy.ops.object.mode_set(mode="OBJECT")
for o in meshes:
    for d in o.data.uv_layers["atlas"].data:
        d.uv = (d.uv[0] * 0.97, d.uv[1] * 0.97)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.device = "CPU"; sc.cycles.samples = 96
if sc.world is None:
    sc.world = bpy.data.worlds.new("w")
sc.world.light_settings.distance = 0.6        # 0.3 m at the bench's scale
ao = bpy.data.images.new("ao", AO_SIZE, AO_SIZE, alpha=False)
blank = bpy.data.materials.new("bake")
for o in meshes:
    if not o.data.materials:
        o.data.materials.append(blank)
for m in {m for o in meshes for m in o.data.materials if m}:
    m.use_nodes = True
    node = m.node_tree.nodes.new("ShaderNodeTexImage"); node.image = ao; m.node_tree.nodes.active = node
ground_z = M["floor"] - 0.67 / SCALE              # the ground under the wheels, as the bench stands it
bpy.ops.mesh.primitive_plane_add(size=80, location=(0, (M["front"] + M["back"]) / 2, ground_z))
plane = bpy.context.object
bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
sc.render.bake.margin = 4
bpy.ops.object.bake(type="AO", use_selected_to_active=False)
bpy.data.objects.remove(plane, do_unlink=True)
ao_png = f"preview/model/{size}_ao.png"   # a look at it; the map itself goes into the .bin
ao.filepath_raw = ao_png; ao.file_format = "PNG"; ao.save()
ao_bytes = open(ao_png, "rb").read()
deps = bpy.context.evaluated_depsgraph_get()

positions, normals, index_of = [], [], {}
groups = {}    # (name, colour) -> [colour, metallic, smoothness, indices]
hull_points = []
parts = []
flipped = degenerate = doubled = paint_count = 0


uvs = []


def vertex(p, n, uv):
    uv = (round(uv[0], 5), round(uv[1], 5)) if uv is not None else RESERVED
    k = (round(p.x, 5), round(p.y, 5), round(p.z, 5), round(n.x, 3), round(n.y, 3), round(n.z, 3), uv)
    if k not in index_of:
        index_of[k] = len(positions)
        positions.append(p)
        normals.append(n)
        uvs.append(uv)
    return index_of[k]


def look(mat, lamp):
    """The group a material's faces go to: its colour (linear -> sRGB), and the lenses of a lamp apart"""
    colour, metallic, roughness = (0.5, 0.5, 0.5, 1.0), 0.0, 0.5
    if mat and mat.use_nodes:
        for n in mat.node_tree.nodes:
            if n.type == "BSDF_PRINCIPLED":
                colour = tuple(n.inputs["Base Color"].default_value)
                metallic, roughness = n.inputs["Metallic"].default_value, n.inputs["Roughness"].default_value
    name = mat.name if mat else "none"
    if lamp and colour[0] > 0.5 and colour[1] < 0.1:
        name = "LAMP_TAIL"
    elif lamp and colour[0] > 0.5 and colour[1] > 0.6:
        name = "LAMP_REVERSE"
    shown = tuple(round(srgb(c), 3) for c in colour[:3]) + (1.0,)
    key = name if name.startswith("LAMP_") else shown
    if key not in groups:
        groups[key] = [name, shown, metallic, 1.0 - roughness, []]
    return groups[key][4]


def add(a, b, c, na, nb, nc, idx, both, ua=None, ub=None, uc=None):
    global flipped, degenerate, doubled
    g = (b - a).cross(c - a)
    if g.length < 1e-8:
        degenerate += 1
        return
    mean = na + nb + nc
    if g.dot(mean) < 0:
        flipped += 1
        b, c, nb, nc, ub, uc = c, b, nc, nb, uc, ub
    idx.extend((vertex(a, na, ua), vertex(b, nb, ub), vertex(c, nc, uc)))
    if both:
        doubled += 1
        idx.extend((vertex(a, -na, ua), vertex(c, -nc, uc), vertex(b, -nb, ub)))


for o in sorted(bpy.data.objects, key=lambda o: o.name):
    if o.type != "MESH":
        continue
    if HULL.match(o.name):
        hull_points.extend(to_trailer(o.matrix_world @ v.co) for v in o.data.vertices)
    if BOX.match(o.name):
        lo, hi = bounds(o)
        a, b = to_trailer(lo), to_trailer(hi)
        low = Vector(tuple(min(a[i], b[i]) for i in range(3)))
        high = Vector(tuple(max(a[i], b[i]) for i in range(3)))
        idx = look(o.data.materials[0] if o.data.materials else None, False)
        for axis in range(3):
            for side in (0, 1):
                u, v = (axis + 1) % 3, (axis + 2) % 3
                quad = []
                for su, sv in ((0, 0), (1, 0), (1, 1), (0, 1)):
                    p = Vector((0, 0, 0))
                    p[axis] = high[axis] if side else low[axis]
                    p[u] = high[u] if su else low[u]
                    p[v] = high[v] if sv else low[v]
                    quad.append(p)
                n = Vector((0, 0, 0))
                n[axis] = 1.0 if side else -1.0
                add(quad[0], quad[1], quad[2], n, n, n, idx, False)
                add(quad[0], quad[2], quad[3], n, n, n, idx, False)
        parts.append((o.name, 12, "a box"))
        continue
    ev = o.evaluated_get(deps)
    me = ev.to_mesh()
    bm = bmesh.new()
    bm.from_mesh(me)
    open_shell = len(bm.faces) < 1000 and any(e.is_boundary or (e.is_manifold and not e.is_contiguous) for e in bm.edges)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(me)
    bm.free()
    world = o.matrix_world
    normal_matrix = world.to_3x3().inverted_safe().transposed()
    corner = me.corner_normals
    lamp = o.name.startswith("LAMP_")
    atlas = me.uv_layers.get("atlas")
    for poly in me.polygons:
        mat = me.materials[poly.material_index] if poly.material_index < len(me.materials) else None
        painted = PAINT.get((o.name, mat.name if mat else ""))
        if painted:
            mat = bpy.data.materials[painted]
            paint_count += 1
        ps, ns, us = [], [], []
        for li in poly.loop_indices:
            us.append(tuple(atlas.data[li].uv) if atlas else None)
            ps.append(to_trailer(world @ me.vertices[me.loops[li].vertex_index].co))
            nb = (normal_matrix @ Vector(corner[li].vector)).normalized()
            ns.append(Vector((-nb.x, nb.z, -nb.y)))
        # against nearly-zero normals of sliver faces
        add(*ps, *ns, look(mat, lamp), open_shell, *us)
    parts.append((o.name, len(me.polygons), "both sides" if open_shell else ""))
    ev.to_mesh_clear()

if PAINT and not paint_count:
    sys.exit(f"nothing to paint: {PAINT} (the author mended it? then take it out)")
if WELLS:
    well_idx = look(bpy.data.materials[WELLS[0]], False)
    for quad in WELLS[1]:
        for side in (1, -1):
            a, b, c, d = (to_trailer(Vector((side * x, y, z))) for x, y, z in quad)
            n = (b - a).cross(c - a).normalized()
            add(a, b, c, n, n, n, well_idx, True)
            add(a, c, d, n, n, n, well_idx, True)

# The collider: the convex hull of the body's parts, its points snapped coarser until it has at most 100 vertices
step = 0.0
while True:
    bm = bmesh.new()
    seen = set()
    for p in hull_points:
        q = tuple(round(c / step) * step for c in p) if step else tuple(round(c, 5) for c in p)
        if q not in seen:
            seen.add(q)
            bm.verts.new(q)
    result = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    if len(bm.verts) <= MAX_HULL:
        break
    bm.free()
    step += 0.01
bm.verts.index_update()
centre = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
collider_pos = [v.co.copy() for v in bm.verts]
collider_idx = []
for f in bm.faces:
    a, b, c = (v.index for v in f.verts)
    pa, pb, pc = collider_pos[a], collider_pos[b], collider_pos[c]
    if (pb - pa).cross(pc - pa).dot(pa - centre) < 0:
        b, c = c, b
    collider_idx += [a, b, c]
bm.free()

measures = [(M["back"] - M["front"]) * SCALE, 2 * M["half"] * SCALE, (M["roof"] - M["floor"]) * SCALE, M["wheel"] * SCALE,
            M["rail"] * SCALE, -(M["arch"][0] - M["front"]) * SCALE, -(M["arch"][1] - M["front"]) * SCALE,
            (M["arch"][2] - M["floor"]) * SCALE, -(M["rails"][0] - M["front"]) * SCALE, -(M["rails"][1] - M["front"]) * SCALE]
axles = [(a - M["front"]) * SCALE for a in M["axles"]]
ordered = [groups[k] for k in sorted(groups, key=lambda k: groups[k][0]) if groups[k][4]]
with open(out, "wb") as f:
    f.write(b"OTHM" + struct.pack("<i", 5) + struct.pack("<10f", *measures))
    f.write(struct.pack("<i", len(axles)) + struct.pack(f"<{len(axles)}f", *axles))
    f.write(struct.pack("<i", len(spares)))
    for p in spares:
        f.write(struct.pack("<3f", *p))
    f.write(struct.pack("<i", len(stands)))
    for s in stands:
        f.write(struct.pack("<10f", *s))
    f.write(struct.pack("<i", len(positions)))
    for p, n, uv in zip(positions, normals, uvs):
        f.write(struct.pack("<8f", *p, *n, *uv))
    f.write(struct.pack("<i", len(ordered)))
    for name, colour, metallic, smooth, idx in ordered:
        raw = name.encode("utf-8")
        f.write(struct.pack("<4f", *colour) + struct.pack("<2f", metallic, smooth) + struct.pack("<i", len(raw)) + raw)
        f.write(struct.pack("<i", len(idx)) + struct.pack(f"<{len(idx)}i", *idx))
    f.write(struct.pack("<i", len(collider_pos)))
    for p in collider_pos:
        f.write(struct.pack("<3f", *p))
    f.write(struct.pack("<i", len(collider_idx)) + struct.pack(f"<{len(collider_idx)}i", *collider_idx))
    f.write(struct.pack("<i", len(ao_bytes)) + ao_bytes)

lo = [round(min(p[i] for p in positions), 3) for i in range(3)]
hi = [round(max(p[i] for p in positions), 3) for i in range(3)]
print(f"BAKED {size} {out}: {before} triangles in, {sum(len(g[4]) for g in ordered) // 3} out, {len(positions)} vertices, "
      f"{len(ordered)} colours; hull {len(collider_pos)} vertices (snapped {step:.2f} m); bounds {lo}..{hi}; "
      f"{flipped} triangles wound the other way, {degenerate} degenerate left out, {doubled} drawn from both sides")
print("MEASURES", [round(m, 3) for m in measures], "axles", [round(a, 3) for a in axles], "spares", [tuple(round(c, 3) for c in p) for p in spares])
print("STANDS", [[round(v, 3) for v in s] for s in stands])
print("DROPPED", sorted(dropped))
print("PARTS", parts)
for name, colour, metallic, smooth, idx in ordered:
    print("COLOUR", name, colour[:3], len(idx) // 3)
