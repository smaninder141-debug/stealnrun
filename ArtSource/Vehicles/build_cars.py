# Greybox vehicles for Steal and Run. Run inside Buildings_Greybox.blend (needs the SR_* helpers in
# bpy.app.driver_namespace: SR_Prop, SR_coll, SR_newb, SR_attach).
#
# Sizes, colours and wheel positions follow Assets/_Game/Data/Vehicles/*.asset and VehicleDef:
#   wheelbase = size.z * 0.62, track = size.x - 0.3, wheel radius 0.35, axle 0.35 m, clearance 0.3 m.
# Blender: front = -Y, left = +X, origin = floor centre. Length incl. bumpers = size.z, width without
# mirrors = size.x, roof = size.y (light bars and antennas sit above, as in VehicleSetup.cs).
import bpy, math
from mathutils import Vector

ns = bpy.app.driver_namespace
Prop, get_coll, newb, attach = ns["SR_Prop"], ns["SR_coll"], ns["SR_newb"], ns["SR_attach"]

# ---------------------------------------------------------------- data (mirrors the .asset files)
CARS = {  # key: (width x, height y, length z, colour, seats, trunk bags)
    "Compact":   (1.75, 1.45, 3.8, (0.85, 0.80, 0.30), 4, 2),
    "Sedan":     (1.90, 1.45, 4.6, (0.55, 0.60, 0.68), 4, 3),
    "Muscle":    (1.95, 1.35, 4.8, (0.75, 0.25, 0.15), 2, 2),
    "Sports":    (1.95, 1.20, 4.4, (0.90, 0.15, 0.20), 2, 1),
    "SUV":       (2.05, 1.80, 4.8, (0.25, 0.35, 0.28), 5, 4),
    "Pickup":    (2.05, 1.80, 5.3, (0.50, 0.38, 0.25), 4, 5),
    "Van":       (2.10, 2.20, 5.4, (0.88, 0.88, 0.85), 6, 8),
    "Cruiser":   (1.95, 1.45, 4.8, (0.12, 0.16, 0.35), 4, 3),
    "PoliceSUV": (2.05, 1.80, 4.9, (0.12, 0.16, 0.35), 5, 4),
}
R_W, Z_AX, CLR = 0.35, 0.35, 0.3


def mat(n, c, rough=0.5, emit=0.0):
    m = bpy.data.materials.get(n) or bpy.data.materials.new(n)
    m.use_nodes = True
    b = next(nd for nd in m.node_tree.nodes if nd.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Roughness"].default_value = rough
    if emit:
        for k in ("Emission Color", "Emission"):
            if k in b.inputs:
                b.inputs[k].default_value = (*c, 1)
                break
        if "Emission Strength" in b.inputs:
            b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*c, 1)
    return n


for k, v in CARS.items():
    mat("GB_Paint_" + k, v[3], 0.35)
mat("GB_CarGlass", (0.22, 0.30, 0.38), 0.05)
_g = bpy.data.materials["GB_CarGlass"]                       # see-through, so the interior shows
next(nd for nd in _g.node_tree.nodes if nd.type == "BSDF_PRINCIPLED").inputs["Alpha"].default_value = 0.35
_g.diffuse_color = (0.22, 0.30, 0.38, 0.35)
if hasattr(_g, "surface_render_method"):
    _g.surface_render_method = "BLENDED"
mat("GB_Interior", (0.20, 0.19, 0.18), 0.8)
mat("GB_Seat", (0.30, 0.27, 0.24), 0.9)
mat("GB_Screen", (0.15, 0.40, 0.60), 0.2, 0.6)
mat("GB_Tyre", (0.06, 0.06, 0.07), 0.9)
mat("GB_Rim", (0.70, 0.72, 0.75), 0.3)
mat("GB_Trim", (0.12, 0.12, 0.13), 0.6)
mat("GB_Headlight", (1.0, 0.96, 0.82), 0.2, 2.0)
mat("GB_Taillight", (0.85, 0.05, 0.05), 0.3, 1.5)
mat("GB_Indicator", (1.0, 0.55, 0.05), 0.3, 1.0)
mat("GB_Chrome", (0.85, 0.86, 0.88), 0.15)
mat("GB_SirenBlue", (0.1, 0.3, 1.0), 0.2, 3.0)
mat("GB_SirenRed", (1.0, 0.08, 0.08), 0.2, 3.0)
mat("GB_White", (0.95, 0.95, 0.95), 0.4)


# ---------------------------------------------------------------- builder
def side_poly(p, pts, w, m):
    """(y, z) profile extruded across width w, centred on x = 0. Profiles must be convex or simple."""
    p.poly([(-w / 2, y, z) for y, z in pts], (w, 0, 0), m)


def lower_profile(L, top, yf, yr, arch_r=0.44):
    pts = list(top)

    def arch(yc):
        out = [(yc + arch_r, CLR), (yc + arch_r, Z_AX)]
        for i in range(1, 8):
            t = i * math.pi / 8
            out.append((yc + arch_r * math.cos(t), Z_AX + arch_r * math.sin(t)))
        return out + [(yc - arch_r, Z_AX), (yc - arch_r, CLR)]

    return pts + [(L / 2 - 0.05, CLR + 0.02)] + arch(yr) + arch(yf) + [(-L / 2 + 0.05, CLR + 0.02)]


def wheel(name, coll, loc, wide=0.26, spokes=5):
    w = Prop(name)
    w.cyl(0, 0, 0, R_W, wide, "GB_Tyre", seg=16, axis="X")
    w.cyl(0, 0, 0, R_W * 0.62, wide + 0.02, "GB_Rim", seg=12, axis="X")
    w.cyl(0, 0, 0, R_W * 0.2, wide + 0.05, "GB_Trim", seg=8, axis="X")
    for k in range(spokes):
        a = k * 2 * math.pi / spokes
        w.rbox(0, 0.13 * math.cos(a), 0.13 * math.sin(a), wide + 0.03, 0.05, 0.16, "GB_Trim", a, 'X')
    return w.build(coll, loc)


# ---------------------------------------------------------------- cabin: hollow + interior
FLOOR = 0.45          # cabin floor; body underside is 0.32
GLASS_T = 0.03        # glass thickness left after hollowing
PATCH_Z = 0.72        # floor patch over a wheel arch that reaches into the cabin (tyre top is 0.70)


def _isect(p, u, q, v):
    det = u[0] * (-v[1]) + u[1] * v[0]
    t = ((q[0] - p[0]) * (-v[1]) + (q[1] - p[1]) * v[0]) / det
    return (p[0] + t * u[0], p[1] + t * u[1])


def _inset(a, b, d):
    u = (b[0] - a[0], b[1] - a[1])
    n = math.hypot(*u)
    u = (u[0] / n, u[1] / n)
    return (a[0] + d * u[1], a[1] - d * u[0]), u


def cabin_profile(gh, d=GLASS_T):
    """(y, z) outline of the cabin: the glasshouse inset by d, run straight down to the floor"""
    a0, a1, c1, c0 = gh
    p1, u1 = _inset(a0, a1, d)
    p2, u2 = _inset(a1, c1, d)
    p3, u3 = _inset(c1, c0, d)
    P1 = _isect(p1, u1, (0, a0[1]), (1, 0))
    P2, P3 = _isect(p1, u1, p2, u2), _isect(p2, u2, p3, u3)
    P4 = _isect(p3, u3, (0, c0[1]), (1, 0))
    return [(P1[0], FLOOR), P1, P2, P3, P4, (P4[0], FLOOR)]


def top_z(prof, y):
    """inner roof height of a cabin profile at y"""
    pts = prof[1:-1]
    for (y0, z0), (y1, z1) in zip(pts, pts[1:]):
        if y0 <= y <= y1 and y1 > y0:
            return z0 + (z1 - z0) * (y - y0) / (y1 - y0)
    return min(p[1] for p in pts)


def apply_cut(body, cutter_prop, coll):
    co = cutter_prop.build(coll, (0, 0, 0))
    co.matrix_world = body.matrix_world.copy()
    m = body.modifiers.new("cabin", 'BOOLEAN')
    m.operation, m.solver, m.object = 'DIFFERENCE', 'EXACT', co
    m.use_self, m.use_hole_tolerant, m.material_mode = True, True, 'TRANSFER'
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(body.evaluated_get(dg))
    body.modifiers.remove(m)
    old = body.data
    body.data = me
    bpy.data.meshes.remove(old)
    bpy.data.objects.remove(co, do_unlink=True)


def tag_cabin_glass(body, gh):
    """faces the cut made above the belt line become glass (except the flat ceiling)"""
    import bmesh
    names = [m.name if m else "" for m in body.data.materials]
    if "GB_CarGlass" not in names:
        body.data.materials.append(bpy.data.materials["GB_CarGlass"])
        names.append("GB_CarGlass")
    ii, gi = names.index("GB_Interior"), names.index("GB_CarGlass")
    a0, c0 = gh[0], gh[-1]
    n = Vector((0, -(c0[1] - a0[1]), c0[0] - a0[0])).normalized()
    co = Vector((0, a0[0], a0[1]))
    bm = bmesh.new()
    bm.from_mesh(body.data)
    faces = [f for f in bm.faces if f.material_index == ii]
    geom = faces + list({e for f in faces for e in f.edges}) + list({v for f in faces for v in f.verts})
    bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-4, plane_co=co, plane_no=n)
    for f in bm.faces:
        if f.material_index == ii and (f.calc_center_median() - co).dot(n) > 0.002 and f.normal.z > -0.95:
            f.material_index = gi
    bm.to_mesh(body.data)
    bm.free()


def build_interior(key, R, coll, prof, belt, xin, yf, yr):
    """seats where VehicleDef.SeatLocalPosition puts passengers, dash, wheel, police cage"""
    W, H, L, _c, seats, _b = CARS[key]
    police = key in ("Cruiser", "PoliceSUV")
    I = Prop(f"VEH_{key}_Interior")
    y_in, y_out = prof[0][0], prof[-1][0]
    patches = []
    for yc in (yf, yr):                                    # close the floor where an arch reaches in
        lo, hi = max(y_in, yc - 0.44), min(y_out, yc + 0.44)
        if lo < hi:
            I.box(0, (lo + hi) / 2, PATCH_Z, 2 * xin, hi - lo, 0.08, "GB_Interior")
            for sx in (-1, 1):                             # inner wheel-tub wall, so the arch doesn't show the cabin
                I.box(sx * (W / 2 - 0.33), (lo + hi) / 2, CLR + 0.02, 0.02, hi - lo, PATCH_Z - CLR - 0.02, "GB_Interior")
            patches.append((lo, hi))
    y0 = -0.1 * L                                          # row 0 seat (Unity z = 0.1 L, forward = -Y here)
    dash_back = max(y_in + 0.28, y0 - 0.5)
    I.box(0, (y_in + dash_back) / 2, belt - 0.265, 2 * xin, dash_back - y_in, 0.26, "GB_Trim")      # top just under the windscreen
    dx = 0.24 * W                                          # driver sits on +X (Unity -X)
    I.box(dx, dash_back - 0.07, belt - 0.005, 0.38, 0.12, 0.05, "GB_Interior")            # gauge hood
    I.box(dx, dash_back + 0.003, belt - 0.12, 0.3, 0.006, 0.09, "GB_Screen")              # gauges
    I.box(0, dash_back + 0.003, belt - 0.2, 0.24, 0.006, 0.14, "GB_Screen")               # centre screen
    I.rbox(dx, dash_back + 0.06, belt - 0.08, 0.05, 0.14, 0.05, "GB_Trim", 0, 'X')       # column
    I.cyl(dx, dash_back + 0.14, belt - 0.08, 0.18, 0.035, "GB_Trim", seg=16, axis="Y")   # wheel
    I.cyl(dx, dash_back + 0.13, belt - 0.08, 0.06, 0.05, "GB_Interior", seg=10, axis="Y")
    I.box(0, y0, FLOOR, 0.2, 0.6, 0.22, "GB_Trim")                                       # centre console
    skipped, last_back = [], y0
    for row in range((seats + 1) // 2):
        by = y0 + 0.24 * L * row
        if by + 0.37 > y_out:                              # outside the cabin (pickup bed)
            skipped += [s for s in (2 * row, 2 * row + 1) if s < seats]
            continue
        both = 2 * row + 1 < seats
        z0 = PATCH_Z + 0.08 if any(by - 0.25 < hi and by + 0.25 > lo for lo, hi in patches) else FLOOR   # cushion over an arch
        if row == 0 or not both:
            parts = [(-side * 0.24 * W, 0.5) for side in ((-1, 1) if both else (-1,))]
        else:
            parts = [(0, 2 * xin - 0.08)]
        roof = min(top_z(prof, by + 0.25), top_z(prof, by + 0.37)) - 0.04
        hb = max(0.2, min(0.55, roof - (z0 + 0.13) - 0.16))
        for x, w in parts:
            I.box(x, by, z0, w, 0.5, 0.13, "GB_Seat")
            I.box(x, by + 0.31, z0 + 0.13, w, 0.12, hb, "GB_Seat")
        heads = [(-side * 0.24 * W) for side in ((-1, 1) if both else (-1,))]
        for x in heads:
            I.box(x, by + 0.31, z0 + 0.13 + hb + 0.01, 0.26, 0.1, min(0.15, roof - (z0 + 0.14 + hb)), "GB_Seat")
        last_back = by + 0.37
        if police and row == 0:                            # cage between front and back
            yc = by + 0.45
            top = top_z(prof, yc) - 0.02
            cw = 2 * xin - 0.02                            # 1 cm clear of the side glass
            I.box(0, yc, FLOOR, cw, 0.04, belt - FLOOR, "GB_Trim")
            I.box(0, yc, top - 0.04, cw, 0.04, 0.04, "GB_Trim")
            n = int(cw / 0.11)
            for k in range(n + 1):
                I.box(-cw / 2 + 0.02 + k * (cw - 0.04) / n, yc, belt, 0.02, 0.02, top - belt, "GB_Trim")
    shelf_end = min([y_out] + [lo for lo, hi in patches if lo > last_back])
    if seats <= 2 and shelf_end - last_back > 0.1:         # 2-seaters: shelf behind the seats, up to the arch patch
        I.box(0, (last_back + shelf_end) / 2, FLOOR, 2 * xin, shelf_end - last_back, belt - FLOOR - 0.06, "GB_Interior")
    o = I.build(coll, (0, 0, 0))
    o.parent = R
    o.location = (0, 0, 0)
    return o, skipped


def make_car(key, loc, lower_top, gh, roof, details, cabin=None, glass=None):
    """cabin (van only): (y, z) cabin outline and belt height when there is no separate glasshouse.
    glass (van only): fn(prop, L, W) adding window panes; holes for them come from VAN_HOLES."""
    W, H, L = CARS[key][:3]
    coll = get_coll("VEH_" + key, get_coll("Vehicles"))
    for o in list(coll.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    R = newb("VEH_" + key, coll, loc)
    wb, tr = L * 0.62, W - 0.3
    yf, yr = -wb / 2, wb / 2
    paint = "GB_Paint_" + key
    b = Prop(f"VEH_{key}_Body")
    side_poly(b, lower_profile(L, lower_top, yf, yr), W, paint)
    if gh:                                                     # glasshouse, roof panel, A and C pillars
        gw = W * 0.86
        side_poly(b, gh, gw, "GB_CarGlass")
        if roof:
            side_poly(b, roof, W * 0.88, paint)
        a0, a1, c0, c1 = gh[0], gh[1], gh[-1], gh[-2]
        for sx in (-1, 1):
            xo = sx * gw / 2 - (0.0 if sx > 0 else 0.04)
            b.poly([(xo, a0[0], a0[1]), (xo, a1[0], a1[1]), (xo, a1[0] + 0.12, a1[1]), (xo, a0[0] + 0.14, a0[1])], (0.04, 0, 0), paint)
            b.poly([(xo, c0[0], c0[1]), (xo, c1[0], c1[1]), (xo, c1[0] - 0.14, c1[1]), (xo, c0[0] - 0.16, c0[1])], (0.04, 0, 0), paint)
    details(b, L, W, H, yf, yr, paint)
    attach(b, R)
    body = bpy.data.objects[f"VEH_{key}_Body"]
    bpy.context.view_layer.update()
    if gh:
        prof, belt, xin = cabin_profile(gh), gh[0][1], W * 0.43 - GLASS_T
    else:
        prof, belt, xin = cabin
    c = Prop("_cut")
    side_poly(c, prof, 2 * xin, "GB_Interior")
    apply_cut(body, c, coll)
    if gh:
        tag_cabin_glass(body, gh)
    else:                                                  # one-box van: punch window holes, panes go in their own object
        for pts, x0, x1 in VAN_HOLES:
            h = Prop("_cut")
            h.poly([(x0, y, z) for y, z in pts], (x1 - x0, 0, 0), "GB_Interior")
            apply_cut(body, h, coll)
        g = Prop(f"VEH_{key}_Glass")
        glass(g, L, W)
        go = g.build(coll, (0, 0, 0))
        go.parent = R
        go.location = (0, 0, 0)
    interior, skipped = build_interior(key, R, coll, prof, belt, xin, yf, yr)
    for nm, sx, sy in (("Wheel_FL", 1, yf), ("Wheel_FR", -1, yf), ("Wheel_RL", 1, yr), ("Wheel_RR", -1, yr)):
        o = wheel(f"VEH_{key}_{nm}", coll, (sx * tr / 2, sy, Z_AX))
        o.parent = R
        o.location = (sx * tr / 2, sy, Z_AX)
    SKIPPED[key] = skipped
    return R


SKIPPED = {}


# ---------------------------------------------------------------- shared details (all flush with L/2)
def lights(b, L, W, zf, zr, hw=0.32, th=0.12, plate=True):
    for sx in (-1, 1):
        b.box(sx * (W / 2 - 0.12 - hw / 2), -L / 2 + 0.03, zf, hw, 0.04, th, "GB_Headlight")
        b.box(sx * (W / 2 - 0.03), -L / 2 + 0.14, zf, 0.06, 0.08, th * 0.8, "GB_Indicator")
        b.box(sx * (W / 2 - 0.12 - hw / 2), L / 2 - 0.03, zr, hw, 0.04, th, "GB_Taillight")
    if plate:
        b.box(0, -L / 2 + 0.005, 0.42, 0.52, 0.02, 0.12, "GB_White")
        b.box(0, L / 2 - 0.005, zr - 0.18, 0.52, 0.02, 0.12, "GB_White")


def bumpers(b, L, W, zf=0.36, zr=0.36, h=0.16, m="GB_Trim"):
    b.box(0, -L / 2 + 0.06, zf, W - 0.04, 0.12, h, m)
    b.box(0, L / 2 - 0.06, zr, W - 0.04, 0.12, h, m)


def mirrors(b, y, z, W):
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.04), y, z, 0.1, 0.06, 0.09, "GB_Trim")


def door_lines(b, ys, zlo, zhi, W):
    for y in ys:
        for sx in (-1, 1):
            b.box(sx * (W / 2 + 0.003), y, zlo, 0.01, 0.015, zhi - zlo, "GB_Trim")
    for y in ys[:-1]:
        for sx in (-1, 1):
            b.box(sx * (W / 2 + 0.01), y + 0.35, zhi - 0.18, 0.025, 0.16, 0.03, "GB_Chrome")


def exhaust(b, L, x, r=0.035):
    b.cyl(x, L / 2 - 0.04, 0.29, r, 0.1, "GB_Chrome", seg=8, axis="Y")      # pokes 1 cm out under the bumper


def strip(b, x, w, p0, p1, m, t=0.012):
    """flat strip lying on a straight (y, z) body line from p0 to p1"""
    b.poly([(x - w / 2, p0[0], p0[1] + 0.004), (x - w / 2, p1[0], p1[1] + 0.004),
            (x - w / 2, p1[0], p1[1] + 0.004 + t), (x - w / 2, p0[0], p0[1] + 0.004 + t)], (w, 0, 0), m)


# police
def lightbar(b, y, z, W):
    b.box(0, y, z, W * 0.62, 0.32, 0.05, "GB_Trim")
    for sx in (-1, 1):
        b.box(sx * W * 0.16, y, z + 0.05, W * 0.28, 0.28, 0.1, "GB_SirenBlue" if sx < 0 else "GB_SirenRed")
    b.box(0, y, z + 0.05, 0.12, 0.28, 0.1, "GB_White")


def push_bar(b, L, z0):
    for sx in (-0.42, 0.42):
        b.box(sx, -L / 2 + 0.03, z0, 0.06, 0.06, 0.5, "GB_Trim")
    for dz in (0.14, 0.42):
        b.box(0, -L / 2 + 0.03, z0 + dz, 0.95, 0.06, 0.06, "GB_Trim")


def white_doors(b, y0, y1, zlo, zhi, W):
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.002), (y0 + y1) / 2, zlo, 0.012, y1 - y0, zhi - zlo, "GB_White")


def side_stripe(b, L, W, z):
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.006), 0, z, 0.012, L - 0.4, 0.08, "GB_SirenBlue")


# ---------------------------------------------------------------- the nine cars
def compact_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.66, 0.78, hw=0.28, th=0.14)
    bumpers(b, L, W)
    b.box(0, -L / 2 + 0.005, 0.55, 0.6, 0.03, 0.1, "GB_Trim")
    mirrors(b, -0.95, 0.98, W)
    door_lines(b, [-0.98, 0.32], 0.36, 0.92, W)
    b.box(0, 1.55, 1.41, W * 0.82, 0.3, 0.04, p)                    # hatch spoiler, top = 1.45
    b.box(0, 1.84, 0.98, W * 0.7, 0.02, 0.32, "GB_CarGlass")         # hatch glass
    exhaust(b, L, -0.55)


def sedan_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.66, 0.76)
    bumpers(b, L, W)
    b.box(0, -L / 2 + 0.01, 0.52, 0.8, 0.03, 0.16, "GB_Chrome")
    b.box(0, -L / 2 + 0.0, 0.54, 0.7, 0.02, 0.12, "GB_Trim")
    mirrors(b, -0.85, 1.0, W)
    door_lines(b, [-0.92, 0.15, 1.18], 0.36, 0.92, W)
    for x in (-W * 0.42, W * 0.42):                                    # trunk lid shut lines
        b.box(x, 1.8, 0.94, 0.015, 0.84, 0.004, "GB_Trim")
    b.box(0, 1.38, 0.94, W * 0.84, 0.015, 0.004, "GB_Trim")
    exhaust(b, L, -0.6)


def muscle_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.68, 0.78, hw=0.22, th=0.12)
    for sx in (-1, 1):
        b.cyl(sx * (W / 2 - 0.42), -L / 2 + 0.02, 0.74, 0.08, 0.04, "GB_Headlight", seg=10, axis="Y")
    bumpers(b, L, W, m="GB_Chrome", h=0.12)
    b.box(0, -L / 2 + 0.005, 0.6, W * 0.75, 0.03, 0.2, "GB_Trim")    # full-width grille
    b.box(0, -1.45, 0.87, 0.55, 0.7, 0.1, p)                          # hood scoop
    b.box(0, -1.81, 0.91, 0.45, 0.02, 0.06, "GB_Trim")
    for sx in (-0.2, 0.2):                                            # twin stripes: hood, roof, trunk
        strip(b, sx, 0.14, (-2.3, 0.85), (-1.8, 0.876), "GB_White")
        strip(b, sx, 0.14, (-1.1, 0.912), (-0.95, 0.92), "GB_White")
        strip(b, sx, 0.14, (-0.35, 1.35), (0.35, 1.35), "GB_White", t=0.006)
        strip(b, sx, 0.14, (1.0, 0.95), (2.25, 0.95), "GB_White")
    b.box(0, 2.25, 0.95, W * 0.9, 0.14, 0.06, p)                       # ducktail
    mirrors(b, -0.85, 1.0, W)
    door_lines(b, [-0.9, 0.45], 0.36, 0.92, W)
    exhaust(b, L, -0.45, 0.05)
    exhaust(b, L, 0.45, 0.05)


def sports_d(b, L, W, H, yf, yr, p):
    for sx in (-1, 1):
        x = sx * (W / 2 - 0.3)
        b.poly([(x - 0.18, -L / 2 + 0.04, 0.6), (x + 0.18, -L / 2 + 0.04, 0.6), (x + 0.18, -L / 2 + 0.37, 0.68), (x - 0.18, -L / 2 + 0.37, 0.68)], (0, 0, 0.03), "GB_Headlight")
        b.box(sx * (W / 2 - 0.3), L / 2 - 0.03, 0.72, 0.42, 0.04, 0.07, "GB_Taillight")
        b.box(sx * (W / 2 + 0.005), 0.55, 0.48, 0.02, 0.6, 0.22, "GB_Trim")       # side intakes
    b.box(0, L / 2 - 0.03, 0.72, 0.5, 0.04, 0.05, "GB_Taillight")
    b.box(0, -L / 2 + 0.06, 0.36, W * 0.8, 0.12, 0.12, "GB_Trim")                # splitter
    b.box(0, L / 2 - 0.1, 0.33, W * 0.7, 0.2, 0.12, "GB_Trim")                  # diffuser
    for sx in (-0.5, 0.5):
        b.box(sx, 1.95, 0.9, 0.05, 0.1, 0.2, "GB_Trim")
    b.box(0, 1.98, 1.1, W * 0.92, 0.3, 0.04, p)                                 # wing, top 1.14
    b.box(0, 1.98, 1.1, 0.04, 0.3, 0.09, "GB_Trim")
    for sx in (-1, 1):
        b.box(sx * W * 0.46, 1.98, 1.02, 0.03, 0.32, 0.14, "GB_Trim")
    mirrors(b, -0.7, 0.88, W)
    door_lines(b, [-0.75, 0.5], 0.36, 0.8, W)
    exhaust(b, L, 0, 0.06)


def suv_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.88, 1.05, hw=0.34, th=0.16)
    bumpers(b, L, W, zf=0.38, zr=0.38, h=0.22)
    b.box(0, -L / 2 + 0.01, 0.62, W * 0.6, 0.04, 0.32, "GB_Trim")
    for k in range(4):
        b.box(0, -L / 2 + 0.0, 0.66 + k * 0.07, W * 0.56, 0.02, 0.03, "GB_Chrome")
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.005), 0, 0.32, 0.03, L - 0.3, 0.2, "GB_Trim")      # cladding
        b.box(sx * 0.75, 0.8, 1.74, 0.06, 2.6, 0.06, "GB_Trim")                  # roof rails, top 1.80
    b.box(0, L / 2 - 0.02, 1.2, 0.5, 0.02, 0.03, "GB_Trim")                       # rear wiper
    mirrors(b, -1.05, 1.22, W)
    door_lines(b, [-1.15, 0.1, 1.25], 0.4, 1.08, W)


def pickup_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.92, 1.0, hw=0.34, th=0.16, plate=False)
    bumpers(b, L, W, zf=0.4, zr=0.4, h=0.22, m="GB_Chrome")
    b.box(0, -L / 2 + 0.01, 0.66, W * 0.7, 0.04, 0.34, "GB_Chrome")
    b.box(0, -L / 2 + 0.0, 0.7, W * 0.62, 0.02, 0.26, "GB_Trim")
    by0, by1, bz0, bz1 = 0.12, L / 2, 0.85, 1.28                       # open bed: the 5 bags ride here
    for sx in (-1, 1):
        b.box(sx * (W / 2 - 0.05), (by0 + by1) / 2, bz0, 0.1, by1 - by0, bz1 - bz0, p)
        b.box(sx * (W / 2 - 0.05), (by0 + by1) / 2, bz1, 0.12, by1 - by0, 0.03, "GB_Trim")
        b.box(sx * (W / 2 - 0.05), by1 - 0.04, 1.0, 0.1, 0.04, 0.22, "GB_Taillight")
    b.box(0, by0 + 0.04, bz0, W - 0.1, 0.08, bz1 - bz0 + 0.1, p)
    b.box(0, by1 - 0.06, bz0, W - 0.1, 0.1, bz1 - bz0, p)              # tailgate
    b.box(0, by1 - 0.005, bz0 + 0.2, 0.5, 0.02, 0.1, "GB_Chrome")
    b.box(0, (by0 + by1) / 2, bz0, W - 0.2, by1 - by0 - 0.1, 0.02, "GB_Trim")
    for k in range(5):
        b.box(0, by0 + 0.4 + k * 0.45, bz0 + 0.02, W - 0.3, 0.05, 0.01, "GB_Tyre")
    mirrors(b, -1.4, 1.24, W)
    door_lines(b, [-1.5, -0.35, 0.08], 0.42, 1.1, W)
    b.box(0, 0.0, 1.77, 1.0, 0.12, 0.03, "GB_Indicator")              # cab marker lights


def van_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.9, 1.0, hw=0.3, th=0.2, plate=False)
    bumpers(b, L, W, zf=0.38, zr=0.38, h=0.24)
    b.box(0, -L / 2 + 0.01, 0.62, W * 0.55, 0.04, 0.26, "GB_Trim")
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.003), -1.1, 0.4, 0.01, 0.02, 1.7, "GB_Trim")
        b.box(sx * 0.7, 0.4, 2.15, 0.05, 3.6, 0.05, "GB_Trim")            # roof rack, top 2.20
    for y in (-1.2, 0.0, 1.2, 2.2):
        b.box(0, y, 2.17, 1.45, 0.05, 0.03, "GB_Trim")
    b.box(-(W / 2 + 0.003), 0.55, 0.4, 0.01, 0.02, 1.7, "GB_Trim")        # sliding door (right side)
    b.box(-(W / 2 + 0.004), -0.25, 1.95, 0.012, 1.5, 0.03, "GB_Trim")
    b.box(-(W / 2 + 0.01), -0.9, 1.05, 0.025, 0.2, 0.04, "GB_Chrome")
    b.box(0, L / 2 - 0.005, 0.4, 0.02, 0.02, 1.75, "GB_Trim")              # rear doors
    mirrors(b, -1.99, 1.33, W)
    b.box(0, -0.8, 0.31, W - 0.1, 1.6, 0.04, "GB_Trim")


def _ws(t, dy=0.0):                       # point on the van's windscreen slope (body line), shifted dy along Y
    return (-2.05 + 0.45 * t + dy, 1.18 + 0.9 * t)


VAN_SIDE = [(-1.93, 1.3), (-1.59, 1.98), (-1.18, 1.98), (-1.18, 1.3)]
VAN_HOLES = [  # ((y, z) outline, x from, x to): windscreen, both cab side windows, two rear windows
    ([_ws(0.08, -0.1), _ws(0.92, -0.1), _ws(0.92, 0.4), _ws(0.08, 0.4)], -0.85, 0.85),
    (VAN_SIDE, -1.2, 1.2),
    ([(2.4, 1.47), (2.4, 1.88), (2.8, 1.88), (2.8, 1.47)], 0.15, 0.81),
    ([(2.4, 1.47), (2.4, 1.88), (2.8, 1.88), (2.8, 1.47)], -0.81, -0.15),
]
VAN_CABIN = ([(-1.96, FLOOR), (-1.96, 1.24), (-1.50, 2.11), (2.6, 2.11), (2.64, 2.05), (2.64, FLOOR)], 1.24, 2.10 / 2 - 0.05)


def van_glass(g, L, W):
    g.poly([(-0.86, *_ws(0.08, 0.02)), (-0.86, *_ws(0.92, 0.02)), (-0.86, *_ws(0.92, 0.03)), (-0.86, *_ws(0.08, 0.03))], (1.72, 0, 0), "GB_CarGlass")
    for sx in (-1, 1):
        g.poly([(sx * (W / 2 - 0.025) - 0.005, y, z) for y, z in VAN_SIDE], (0.01, 0, 0), "GB_CarGlass")
    for x in (-0.48, 0.48):
        g.box(x, L / 2 - 0.025, 1.47, 0.66, 0.01, 0.41, "GB_CarGlass")


def cruiser_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.66, 0.76)
    bumpers(b, L, W)
    push_bar(b, L, 0.3)
    b.box(0, -L / 2 + 0.01, 0.52, 0.8, 0.03, 0.16, "GB_Trim")
    white_doors(b, -1.0, 1.22, 0.4, 0.9, W)
    side_stripe(b, L, W, 0.62)
    mirrors(b, -0.9, 1.0, W)
    door_lines(b, [-1.0, 0.1, 1.22], 0.36, 0.92, W)
    lightbar(b, 0.15, 1.38, W)
    b.cyl(0.6, 0.85, 1.38, 0.01, 0.3, "GB_Trim", seg=4, axis="Z")         # antenna
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.01), -1.3, 0.78, 0.02, 0.18, 0.06, "GB_SirenBlue")
    exhaust(b, L, -0.6)


def psuv_d(b, L, W, H, yf, yr, p):
    lights(b, L, W, 0.88, 1.05, hw=0.34, th=0.16)
    bumpers(b, L, W, zf=0.38, zr=0.38, h=0.22)
    push_bar(b, L, 0.34)
    b.box(0, -L / 2 + 0.01, 0.62, W * 0.6, 0.04, 0.32, "GB_Trim")
    white_doors(b, -1.2, 1.3, 0.45, 1.06, W)
    side_stripe(b, L, W, 0.75)
    for sx in (-1, 1):
        b.box(sx * (W / 2 + 0.005), 0, 0.32, 0.03, L - 0.3, 0.2, "GB_Trim")
    mirrors(b, -1.1, 1.22, W)
    door_lines(b, [-1.2, 0.05, 1.3], 0.4, 1.08, W)
    lightbar(b, -0.2, 1.68, W)
    b.box(0, L / 2 - 0.01, 1.5, W * 0.5, 0.03, 0.08, "GB_SirenBlue")
    b.box(0, L / 2 - 0.05, 0.48, 1.0, 0.04, 0.03, "GB_Chrome")


# lower-body top line (y, z) front→rear, glasshouse, roof panel, details
SHAPES = {
    "Compact": ([(-1.9, 0.35), (-1.9, 0.74), (-1.78, 0.83), (-1.05, 0.92), (1.8, 0.95), (1.9, 0.86), (1.9, 0.35)],
                [(-1.05, 0.92), (-0.42, 1.38), (1.42, 1.38), (1.8, 0.95)],
                [(-0.46, 1.37), (1.46, 1.37), (1.42, 1.45), (-0.4, 1.45)], compact_d),
    "Sedan": ([(-2.3, 0.35), (-2.3, 0.74), (-2.18, 0.84), (-0.95, 0.92), (1.3, 0.94), (2.18, 0.94), (2.3, 0.82), (2.3, 0.35)],
              [(-0.95, 0.92), (-0.28, 1.38), (0.72, 1.38), (1.3, 0.94)],
              [(-0.32, 1.37), (0.76, 1.37), (0.72, 1.45), (-0.26, 1.45)], sedan_d),
    # muscle + sports cabins sit far enough forward for the seat at Unity z = 0.1 L
    "Muscle": ([(-2.4, 0.35), (-2.4, 0.78), (-2.3, 0.85), (-0.95, 0.92), (1.0, 0.95), (2.3, 0.95), (2.4, 0.84), (2.4, 0.35)],
               [(-0.95, 0.92), (-0.35, 1.29), (0.35, 1.29), (1.0, 0.95)],
               [(-0.4, 1.28), (0.39, 1.28), (0.35, 1.35), (-0.35, 1.35)], muscle_d),
    "Sports": ([(-2.2, 0.35), (-2.2, 0.58), (-2.05, 0.68), (-0.8, 0.82), (1.6, 0.9), (2.15, 0.92), (2.2, 0.76), (2.2, 0.35)],
               [(-0.8, 0.82), (-0.15, 1.14), (0.45, 1.14), (1.6, 0.9)],
               [(-0.2, 1.13), (0.5, 1.13), (0.45, 1.2), (-0.15, 1.2)], sports_d),
    "SUV": ([(-2.4, 0.35), (-2.4, 0.96), (-2.28, 1.04), (-1.2, 1.12), (2.3, 1.14), (2.4, 1.06), (2.4, 0.35)],
            [(-1.2, 1.12), (-0.66, 1.68), (2.2, 1.68), (2.33, 1.14)],
            [(-0.7, 1.67), (2.26, 1.67), (2.22, 1.74), (-0.64, 1.74)], suv_d),
    "Pickup": ([(-2.65, 0.35), (-2.65, 0.98), (-2.55, 1.06), (-1.55, 1.12), (0.08, 1.12), (0.08, 0.85), (2.65, 0.85), (2.65, 0.35)],
               [(-1.55, 1.12), (-1.0, 1.7), (-0.02, 1.7), (0.08, 1.12)],
               [(-1.04, 1.69), (0.0, 1.69), (-0.03, 1.77), (-1.0, 1.77)], pickup_d),
    "Van": ([(-2.7, 0.35), (-2.7, 0.98), (-2.55, 1.08), (-2.05, 1.18), (-1.6, 2.08), (-1.45, 2.17), (2.62, 2.17), (2.7, 2.08), (2.7, 0.35)],
            None, None, van_d),
    "Cruiser": ([(-2.4, 0.35), (-2.4, 0.74), (-2.28, 0.84), (-1.0, 0.92), (1.35, 0.94), (2.28, 0.94), (2.4, 0.82), (2.4, 0.35)],
                [(-1.0, 0.92), (-0.3, 1.34), (0.78, 1.34), (1.35, 0.94)],
                [(-0.34, 1.33), (0.82, 1.33), (0.78, 1.38), (-0.28, 1.38)], cruiser_d),
    "PoliceSUV": ([(-2.45, 0.35), (-2.45, 0.96), (-2.33, 1.04), (-1.25, 1.12), (2.35, 1.14), (2.45, 1.06), (2.45, 0.35)],
                  [(-1.25, 1.12), (-0.7, 1.62), (2.25, 1.62), (2.38, 1.14)],
                  [(-0.74, 1.61), (2.29, 1.61), (2.25, 1.68), (-0.68, 1.68)], psuv_d),
}


def build_all(y_row=-215.0):
    x = 0.0
    for key, (low, gh, roof, det) in SHAPES.items():
        W = CARS[key][0]
        x += W / 2 + 2.5
        extra = dict(cabin=VAN_CABIN, glass=van_glass) if key == "Van" else {}
        make_car(key, (x, y_row, 0), low, gh, roof, det, **extra)
        x += W / 2 + 2.5


def report():
    bpy.context.view_layer.update()
    rows = []
    for key, (W, H, L, *_r) in CARS.items():
        R = bpy.data.objects["VEH_" + key]
        body = [o for o in R.children if o.name.endswith("_Body")][0]
        pts = [body.matrix_world @ v.co - R.location for v in body.data.vertices]
        # width without mirrors: ignore verts further out than the body sides
        wx = max(abs(p.x) for p in pts if abs(p.x) <= W / 2 + 0.02) * 2
        mirror = max(abs(p.x) for p in pts) - W / 2
        ly = max(p.y for p in pts) - min(p.y for p in pts)
        hz = max(p.z for p in pts)          # police: includes light bar + antenna
        rows.append((key, round(wx, 2), W, round(ly, 2), L, round(hz, 2), H, round(mirror, 2)))
    return rows


build_all()
for r in report():
    print("%-10s W %.2f/%.2f  L %.2f/%.2f  H %.2f/%.2f  mirror +%.2f" % r)
