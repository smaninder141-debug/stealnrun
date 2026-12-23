"""Every car in Steal and Run (GDD §7), built from a side profile per kind: a rounded hull with wheel arches, a glasshouse,
a roof, bumpers and lights. Sizes match the VehicleDef rows (VehicleSetup): length, width, height, wheelbase 0.62 x
length, track width - 0.3, wheels 0.35 m radius. Origin on the ground at the centre; the car faces -Y (forward in Unity).
Per kind two meshes: <Kind>_Body (one slot, Paint: the colour comes from the game) and <Kind>_Details (Glass, Trim,
Light, Tail). Plus one Wheel (Tyre, Rim), axis along X. Original designs, made from code."""
import sys, os, bmesh, math
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
WHEEL_R, WHEEL_W, BOTTOM = 0.35, 0.24, 0.32

# name: (width, height, length, hull top profile [(fraction from rear, height)], cabin (rear window base, roof rear,
#        roof front, windshield base), glasshouse top width share, extras)
KINDS = {
    "Compact":   (1.75, 1.45, 3.8, [(0, .84), (.05, .92), (.65, .93), (.93, .85), (1, .76)], (.04, .12, .55, .72), .80, {}),
    "Sedan":     (1.90, 1.45, 4.6, [(0, .88), (.08, .95), (.55, .97), (.72, .93), (.95, .86), (1, .78)], (.20, .33, .55, .70), .78, {}),
    "Muscle":    (1.95, 1.35, 4.8, [(0, .86), (.06, .90), (.50, .93), (.95, .89), (1, .78)], (.15, .36, .52, .66), .76, {"scoop": True}),
    "Sports":    (1.95, 1.20, 4.4, [(0, .80), (.06, .86), (.40, .88), (.60, .82), (.95, .66), (1, .58)], (.17, .40, .56, .73), .72, {"spoiler": True}),
    "SUV":       (2.05, 1.80, 4.8, [(0, 1.05), (.05, 1.12), (.70, 1.13), (.95, 1.05), (1, .95)], (.02, .06, .60, .72), .86, {}),
    "Pickup":    (2.05, 1.80, 5.3, [(0, 1.04), (.03, 1.10), (.72, 1.13), (.95, 1.05), (1, .95)], (.40, .42, .60, .72), .86, {"bed": (.02, .385)}),
    "Van":       (2.10, 2.20, 5.4, [(0, 1.00), (.03, 1.05), (.80, 1.06), (.97, .98), (1, .90)], (.01, .03, .74, .85), .92, {"panels": (.02, .70)}),
    "Cruiser":   (1.95, 1.45, 4.8, [(0, .88), (.08, .95), (.55, .97), (.72, .93), (.95, .86), (1, .78)], (.20, .33, .55, .70), .78, {"pushbar": True}),
    "PoliceSUV": (2.05, 1.80, 4.9, [(0, 1.05), (.05, 1.12), (.70, 1.13), (.95, 1.05), (1, .95)], (.02, .06, .60, .72), .86, {"pushbar": True}),
}


def profile(points, u):
    for (u0, h0), (u1, h1) in zip(points, points[1:]):
        if u <= u1:
            k = (u - u0) / max(1e-6, u1 - u0)
            k = k * k * (3 - 2 * k)
            return h0 + (h1 - h0) * k
    return points[-1][1]


def hull_ring(w, b, t):
    """A cross-section: flat floor, near-vertical sides, a rounded shoulder that leans in (tumblehome)."""
    side_top = max(b + 0.1, t - 0.17)
    pts = [(w - 0.07, b), (w, b + 0.07), (w, side_top), (w - 0.025, t - 0.05), (w - 0.09, t), (0.0, t + 0.01)]
    return pts + [(-x, z) for (x, z) in reversed(pts[:-1])]


def build(name, W, H, L, top, cabin, top_share, extra):
    half, R_END = W * 0.5, 0.22
    # Hull: rings along the car (f = metres forward of the centre), each end rounded off like a bumper.
    fs = sorted(set([-L / 2 + e for e in (0, .02, .06, .12, .22)] + [L / 2 - e for e in (0, .02, .06, .12, .22)] +
                    [-L / 2 + L * k / 16 for k in range(1, 16)] + [-L / 2 + L * u for (u, _) in top]))
    bm = bmesh.new()
    loops = []
    for f in fs:
        e = min(f + L / 2, L / 2 - f)
        s = R_END - math.sqrt(max(0.0, R_END ** 2 - (R_END - e) ** 2)) if e < R_END else 0.0
        t = profile(top, (f + L / 2) / L) - s * 0.6
        b = BOTTOM + s * 0.5
        loops.append([bm.verts.new((x, -f, z)) for (x, z) in hull_ring(half - 0.02 - s, b, t)])
    for a, c in zip(loops, loops[1:]):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], c[j], c[i]))
    bm.faces.new(list(reversed(loops[0])))
    bm.faces.new(loops[-1])
    hull = mesh_object(name + "_Body", bm)
    recalc_normals(hull)

    # Wheel arches: cut from each side so the wheels sit in them.
    wz = L * 0.62 * 0.5
    for f in (wz, -wz):
        for sx in (1, -1):
            apply_boolean(hull, cutter_cylinder("arch", (sx * (half - 0.08), -f, WHEEL_R), WHEEL_R + 0.07, 0.42))
    if "bed" in extra:  # the pickup's load bed: hollow out the rear deck
        u0, u1 = extra["bed"]
        f0, f1 = -L / 2 + L * u0 + 0.06, -L / 2 + L * u1
        apply_boolean(hull, cutter_box("bed", (0, -(f0 + f1) / 2, 1.2), (W - 0.2, f1 - f0, 1.2 - 0.25 + 0.6)))

    # Glasshouse: a tapered loft from the beltline to the roof.
    rw, rr, rf, ws = (-L / 2 + L * u for u in cabin)
    belt = lambda f: profile(top, (f + L / 2) / L) - 0.02
    roof = H - 0.05
    hb, ht = half - 0.06, (half - 0.06) * top_share
    det = bmesh.new()
    rings = []
    for f, z in ((rw, belt(rw) + 0.02), (rr, roof), (rf, roof), (ws, belt(ws) + 0.02)):
        bz = min(belt(f), z - 0.02)
        k = (z - bz) / max(0.01, roof - bz)
        w_top = hb + (ht - hb) * min(1.0, k)
        rings.append([det.verts.new(v) for v in ((hb, -f, bz), (w_top, -f, z), (-w_top, -f, z), (-hb, -f, bz))])
    for a, c in zip(rings, rings[1:]):
        for i in range(4):
            j = (i + 1) % 4
            det.faces.new((a[i], a[j], c[j], c[i]))
    det.faces.new(list(reversed(rings[0])))
    det.faces.new(rings[-1])
    # material 0 = Glass for all of it so far

    # Paint parts of the cabin go in the body: roof, pillars, the van's side panels.
    paint = bmesh.new()
    box(paint, (0, -(rr + rf) / 2, H - 0.035), (ht * 2 + 0.05, rf - rr + 0.1, 0.07), bevel=0.02)
    pillar_f = [(rr + rf) / 2] + ([rr - 0.02] if rr - rw > 0.25 else [])
    for f in pillar_f:
        for sx in (1, -1):  # a strip lying on the sloped side glass, from the beltline to the roof
            z0 = belt(f)
            pts = []
            for (x, z) in ((hb, z0), (ht, roof)):
                for out in (0.0, 0.022):
                    for df in (-0.05, 0.05):
                        pts.append(paint.verts.new((sx * (x + out), -(f + df), z)))
            # pts: bottom(in,-),bottom(in,+),bottom(out,-),bottom(out,+), top(...) same order
            q = lambda *k: paint.faces.new([pts[i] for i in k])
            for face in ((0, 1, 3, 2), (4, 6, 7, 5), (2, 3, 7, 6), (0, 4, 5, 1), (0, 2, 6, 4), (1, 5, 7, 3)):
                q(*face)
    if "panels" in extra:
        u0, u1 = extra["panels"]
        f0, f1 = -L / 2 + L * u0, -L / 2 + L * u1
        box(paint, (0, -(f0 + f1) / 2, (belt(0) + roof) / 2), (hb * 2 + 0.03, f1 - f0, roof - belt(0)))
    if extra.get("spoiler"):
        f = -L / 2 + 0.15
        box(paint, (0, -f, top[0][1] + 0.16), (W - 0.3, 0.22, 0.04))
        for sx in (1, -1):
            box(paint, (sx * (half - 0.4), -f, top[0][1] + 0.07), (0.05, 0.12, 0.16))
    if extra.get("scoop"):
        box(paint, (0, -(L / 2 - L * 0.22), profile(top, 0.78) + 0.04), (0.5, 0.6, 0.1), bevel=0.02)
    if "bed" in extra:  # tailgate, the bed's back wall
        box(paint, (0, -(-L / 2 + L * extra["bed"][0] + 0.03), 0.8), (W - 0.06, 0.06, 0.5))
    paint_obj = mesh_object("paint", paint)
    hull.data.update()
    join = [hull, paint_obj]
    import bpy
    bpy.ops.object.select_all(action='DESELECT')
    for o in join:
        o.select_set(True)
    bpy.context.view_layer.objects.active = hull
    bpy.ops.object.join()
    finish(hull, ["Paint"])

    # Details: bumpers and grille (Trim), headlights (Light), tail lights (Tail), mirrors.
    front, rear = L / 2, -L / 2
    hood_front = profile(top, 0.97)
    for f, sign in ((front, 1), (rear, -1)):
        box(det, (0, -(f + sign * 0.01), 0.45), (W - 0.12, 0.16, 0.16), mat=1, bevel=0.03)
    box(det, (0, -(front + 0.0), (0.55 + hood_front) / 2 - 0.02), (W * 0.36, 0.05, hood_front - 0.58), mat=1)
    for sx in (1, -1):
        box(det, (sx * (half - 0.33), -(front - 0.02), hood_front - 0.1), (0.36, 0.08, 0.1), mat=2, bevel=0.015)
        box(det, (sx * (half - 0.26), -(rear + 0.02), profile(top, 0.03) - 0.12), (0.3, 0.06, 0.1), mat=3, bevel=0.01)
        box(det, (sx * (half + 0.06), -(ws - 0.08), belt(ws) + 0.12), (0.12, 0.07, 0.09), mat=1, bevel=0.015)
    if extra.get("pushbar"):
        box(det, (0, -(front + 0.12), 0.62), (W * 0.62, 0.06, 0.42), mat=1, bevel=0.02)
        for sx in (1, -1):
            box(det, (sx * W * 0.2, -(front + 0.07), 0.62), (0.06, 0.12, 0.42), mat=1)
    det_obj = finish(mesh_object(name + "_Details", det), ["Glass", "Trim", "Light", "Tail"])
    recalc_normals(det_obj)
    recalc_normals(hull)
    return [hull, det_obj]


objs = []
for name, args in KINDS.items():
    objs += build(name, *args)

# The wheel: a tyre with rounded shoulders and a rim face on both sides, axis along X.
bm = bmesh.new()
rings = [(-WHEEL_W / 2, WHEEL_R * 0.66), (-WHEEL_W / 2, WHEEL_R * 0.92), (-WHEEL_W / 2 + 0.03, WHEEL_R),
         (WHEEL_W / 2 - 0.03, WHEEL_R), (WHEEL_W / 2, WHEEL_R * 0.92), (WHEEL_W / 2, WHEEL_R * 0.66)]
loops = [[bm.verts.new((x, math.cos(2 * math.pi * i / 20) * r, math.sin(2 * math.pi * i / 20) * r)) for i in range(20)] for (x, r) in rings]
for a, c in zip(loops, loops[1:]):
    for i in range(20):
        j = (i + 1) % 20
        bm.faces.new((a[i], a[j], c[j], c[i]))
for sx, loop in ((-1, loops[0]), (1, loops[-1])):
    hub = bm.verts.new((sx * (WHEEL_W / 2 - 0.03), 0, 0))
    for i in range(20):
        j = (i + 1) % 20
        f = bm.faces.new((loop[i], loop[j], hub) if sx > 0 else (loop[j], loop[i], hub))
        f.material_index = 1
wheel = finish(mesh_object("Wheel", bm), ["Tyre", "Rim"])
recalc_normals(wheel)
objs.append(wheel)

export("Cars", objs)
if "--preview" in sys.argv:
    import bpy
    # Line the cars up for a look, with wheels.
    x = 0.0
    for name in KINDS:
        W, H, L = KINDS[name][:3]
        for o in (bpy.data.objects[name + "_Body"], bpy.data.objects[name + "_Details"]):
            o.location.x = x
        wz = L * 0.62 * 0.5
        for f in (wz, -wz):
            for sx in (1, -1):
                w = wheel.copy(); bpy.context.scene.collection.objects.link(w)
                w.location = (x + sx * (W - 0.3) / 2, -f, WHEEL_R)
        x += 3.2
    wheel.hide_render = True
    preview(sys.argv[-1], distance=24, height=7, target=(x / 2 - 1.6, 0, 0.6), angles=(-50, 230), size=(1400, 600))
