"""How the baked models (src/TestTrailer/Models/*.bin) sit on the bench's frame, wheels and Z drawbar, the layout computed
as TestTrailer's Layout does, drawn one-sided (a face seen from behind is missing, as in the game).

Run inside Blender: blender -b --python tools/model_fit.py -- OUT_DIR
"""
import bpy, math, struct, sys
from mathutils import Matrix, Vector
out = sys.argv[sys.argv.index("--") + 1]
TONGUE, SPRINGS, FRAME, R, LIFT, LIFT_AT, LOAD = 0.11, 0.15, 0.12, 0.40, 0.10, 0.40, 0.65
DRAWBAR = {"S": 1.2, "M": 1.35, "L": 1.5}
MASS = {"S": 350, "M": 800, "L": 1400}
CARS = {"Mammoth": (-1.111, 0.269), "Protector": (-0.735, 0.231), "Rust Ox": (-0.581, 0.278)}

def B(p): return Vector((-p[0], -p[2], p[1]))

def read(size):
    b = open(f"src/TestTrailer/Models/{size}.bin", "rb").read(); o = 0
    def rd(f):
        nonlocal o
        v = struct.unpack_from("<" + f, b, o); o += struct.calcsize("<" + f); return v
    assert rd("4s")[0] == b"OTHM" and rd("i")[0] == 5
    m = dict(zip(("L", "W", "H", "WX", "RX", "AF", "AB", "AT", "RF", "RB"), rd("10f")))
    m["axles"] = rd(f"{rd('i')[0]}f"); m["spares"] = [rd("3f") for _ in range(rd("i")[0])]; m["stands"] = [rd("10f") for _ in range(rd("i")[0])]
    n = rd("i")[0]; v = rd(f"{8*n}f"); m["P"] = [v[8*i:8*i+3] for i in range(n)]; m["N"] = [v[8*i+3:8*i+6] for i in range(n)]
    m["parts"] = []
    for _ in range(rd("i")[0]):
        col = rd("4f"); rd("2f"); name = rd(f"{rd('i')[0]}s")[0].decode(); m["parts"].append((name, col, rd(f"{rd('i')[0]}i")))
    n = rd("i")[0]; m["hull"] = [rd("3f") for _ in range(n)]; m["hullidx"] = rd(f"{rd('i')[0]}i")
    o += 4 + struct.unpack_from("<i", b, o)[0]; assert o == len(b), "bytes left over"
    return m

def material(name, col):
    m = bpy.data.materials.new(name); m.diffuse_color = (*[(c/12.92 if c <= 0.04045 else ((c+0.055)/1.055)**2.4) for c in col[:3]], 1); return m

def obj(name, verts, faces, col, at=(0, 0, 0)):
    me = bpy.data.meshes.new(name); me.from_pydata([B((v[0]+at[0], v[1]+at[1], v[2]+at[2])) for v in verts], [], faces); me.materials.append(material(name, col))
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob); return ob

def box(c, h, col):
    v = [(c[0]+sx*h[0], c[1]+sy*h[1], c[2]+sz*h[2]) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    obj("box", v, [(0,1,3,2),(4,6,7,5),(0,4,5,1),(2,3,7,6),(0,2,6,4),(1,5,7,3)], col).data.validate()

def wheel(c, w, col, spare=False):
    bpy.ops.mesh.primitive_cylinder_add(radius=R, depth=w, vertices=32, location=B(c), rotation=(math.pi/2, 0, 0) if spare else (0, math.pi/2, 0))
    bpy.context.object.data.materials.append(material("tyre", col))

for size in "SML":
    m = read(size)
    agree = sum(1 for _, _, idx in m["parts"] for i in range(0, len(idx), 3)
                if (Vector(m["P"][idx[i+1]])-Vector(m["P"][idx[i]])).cross(Vector(m["P"][idx[i+2]])-Vector(m["P"][idx[i]])).dot(sum((Vector(m["N"][k]) for k in idx[i:i+3]), Vector())) > 0)
    total = sum(len(i) for _, _, i in m["parts"]) // 3
    hc = sum((Vector(p) for p in m["hull"]), Vector()) / len(m["hull"])
    for car, (ground, tyre) in CARS.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        axle = ground + R; lift = LIFT if -(axle + SPRINGS + FRAME/2) > LIFT_AT else 0.0
        rail = axle + SPRINGS + lift; line = rail + FRAME/2; floor = rail + FRAME
        mid = sum(m["axles"]) / len(m["axles"]); a = mid - m["L"]/2
        D = max(DRAWBAR[size], -(a / (1 - 1/(1-TONGUE))) - m["L"]/2); front = -D; back = front - m["L"]
        axles = [front - x for x in m["axles"]]; axz = front - mid; want = axz * (1-TONGUE)
        loadz = (want - (front+back)/2) / LOAD; com = (front+back)/2 + LOAD*loadz
        tongue = (com - axz) / -axz
        target = (0.15 if size == "S" else 0.2) * m["H"]
        tip = math.degrees(math.atan(m["WX"] / (floor - ground + target)))
        top = R - (floor - axle)
        if True:
            print(f"FIT {size} {car}: winding agrees {agree}/{total}, hull {len(m['hull'])}; drawbar {D:.3f}, axles z {[round(z,3) for z in axles]}, tongue {100*tongue:.1f}% "
                  f"(load {loadz:+.2f} m), floor {floor-ground:.2f}, step {-line:+.2f}, lift {lift:.2f}, wheel top over floor {top:+.2f} (arch {m['AT']:.2f}), tips {tip:.1f} deg, width over wheels {2*m['WX']+tyre:.2f}")
        for k, (name, col, idx) in enumerate(m["parts"]):
            used = sorted(set(idx)); at = {v: i for i, v in enumerate(used)}
            obj(name, [m["P"][v] for v in used], [(at[idx[i]], at[idx[i+2]], at[idx[i+1]]) for i in range(0, len(idx), 3)], col, (0, floor, front))
        red, blue, dark = (0.75, 0.2, 0.2), (0.25, 0.35, 0.85), (0.12, 0.12, 0.12)
        for s in (-1, 1): box((s*m["RX"], line, front+(m["RF"]+m["RB"])/2), (0.04, FRAME/2, (m["RF"]-m["RB"])/2), red)
        for z in (front+m["RF"]-0.04, front+m["RB"]+0.04): box((0, line, z), (m["RX"], FRAME/2-0.01, 0.04), red)
        ss = -(0.2 + abs(line)); pts = [(front+m["RF"], line), (ss, line), (-0.2, 0.0), (0.0, 0.0)]
        for (z0, y0), (z1, y1) in zip(pts, pts[1:]):
            k = max(1, int(abs(z1-z0)/0.03))
            for i in range(k):
                t = (i+0.5)/k; box((0, y0+(y1-y0)*t, z0+(z1-z0)*t), (0.05, 0.05, abs(z1-z0)/k/2+0.01), blue)
        for z in axles:
            box((0, axle, z), (m["WX"], 0.035, 0.035), dark)
            for s in (-1, 1): wheel((s*m["WX"], axle, z), tyre, dark)
        for p in m["spares"]: wheel((p[0], floor+p[1], front+p[2]-tyre/2-0.01), tyre, dark, True)
        sc = bpy.context.scene; sc.render.engine = "BLENDER_WORKBENCH"; sh = sc.display.shading
        sh.light = "STUDIO"; sh.color_type = "MATERIAL"; sh.show_backface_culling = True; sh.show_cavity = True
        for o in sc.collection.objects:
            if o.type == "MESH" and o.name.startswith("box"):
                import bmesh
                bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.to_mesh(o.data); bm.free()
        sc.render.resolution_x, sc.render.resolution_y = 800, 520
        w = bpy.data.worlds.new("w"); sc.world = w; w.color = (0.6, 0.62, 0.65)
        sh.background_type = "WORLD"
        cam = bpy.data.cameras.new("c"); cam.type = "ORTHO"; cam.ortho_scale = 3.6 + m["L"]; co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); sc.camera = co
        target_ = B((0, floor + 0.35, (back)/2))
        for name, off in {"left": (-20, 0, 0), "right": (20, 0, 0), "rear": (0, 0, -20), "front": (0, 0, 20), "q1": (-13, 8, 13), "q2": (13, 7, -13)}.items():
            off = B(off); co.location = target_ + off; z = off.normalized(); up = Vector((0, 0, 1)); x = up.cross(z).normalized(); y = z.cross(x)
            co.rotation_euler = Matrix((x, y, z)).transposed().to_euler()
            sc.render.filepath = f"{out}/{size}_{car.replace(' ', '')}_{name}.png"; bpy.ops.render.render(write_still=True)
