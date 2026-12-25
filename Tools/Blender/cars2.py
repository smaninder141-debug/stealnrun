"""The hero cars (ROADMAP M25.2 beauty corner, then M25.6; GDD §14.14): the Sedan and the Cruiser to the full target.
Each body is ONE skin drawn through cross-sections from tail to nose (hood, glasshouse and deck are the same surface),
smoothed once, with the wheel arches cut out of it. Glass, lamps, pillars and shut lines are faces of that skin with
their own material, so they follow its curves exactly. Sizes match the VehicleDef rows (cars.py): the car faces -Y,
origin on the ground at its centre, wheelbase 0.62 x length, track width - 0.3, wheels 0.35 m.
Output Art/Models/Cars2.fbx:
  <Kind>_Body      Paint, Paint2 (the Cruiser's white doors and roof)
  <Kind>_Details   Glass, Trim, Chrome, Light, Tail, Indicator, Plate, Grille, Livery
  <Kind>_Interior  Seat, Dash, Carpet
  Cruiser_LightBar Housing, LensRed, LensBlue, LensClear
  Wheel2           Tyre, Rim, Brake (axis along X, the same on both sides)
Original designs, made from code. Run headless: blender --background --factory-startup --python Tools/Blender/cars2.py
[-- --preview out.png]"""
import sys, os, bmesh, math
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
WHEEL_R, WHEEL_W, ARCH_R = 0.35, 0.24, 0.425
KINDS = {"Sedan": dict(W=1.90, H=1.45, L=4.60, police=False), "Cruiser": dict(W=1.95, H=1.45, L=4.80, police=True)}
MATS = ["Paint", "Paint2", "Glass", "Trim", "Chrome", "Light", "Tail", "Indicator", "Plate", "Grille", "Livery"]
PAINT, PAINT2, GLASS, TRIM, CHROME, LIGHT, TAIL, INDICATOR, PLATE, GRILLE, LIVERY = range(11)
RF, RR = 0.42, 0.36                       # how round the nose and the tail are, seen from above
# The line of the deck and the hood, tail to nose (share of the length, height), and where the cabin sits.
HOOD = [(0, .86), (.03, .945), (.16, .985), (.30, .99), (.70, .99), (.86, .945), (.97, .85), (1, .79)]
BACK0, BACK1, FRONT1, FRONT0 = 0.165, 0.37, 0.55, 0.715      # rear window foot, roof rear, roof front, windscreen foot
GAPS = (0.15, 0.318, 0.47, 0.632)                             # boot lid, rear door, between the doors, front door


def interp(points, u):
    for (u0, h0), (u1, h1) in zip(points, points[1:]):
        if u <= u1:
            k = (u - u0) / max(1e-6, u1 - u0)
            k = k * k * (3 - 2 * k)
            return h0 + (h1 - h0) * k
    return points[-1][1]


class Shape:
    def __init__(self, W, H, L):
        self.W, self.H, self.L = W, H, L

    def corner(self, f):
        ef, er = self.L / 2 - f, f + self.L / 2
        if ef < RF:
            return RF - math.sqrt(RF * RF - (RF - ef) ** 2)
        if er < RR:
            return RR - math.sqrt(RR * RR - (RR - er) ** 2)
        return 0.0

    def cabin(self, u):
        """0 on the deck and the hood, 1 under the roof; the glass slopes are nearly straight and round into the roof."""
        if u <= BACK0 or u >= FRONT0:
            return 0.0
        if u < BACK1:
            return math.sin((u - BACK0) / (BACK1 - BACK0) * math.pi / 2) ** 0.9
        if u > FRONT1:
            return math.sin((FRONT0 - u) / (FRONT0 - FRONT1) * math.pi / 2) ** 0.9
        return 1.0

    def lines(self, f):
        u = (f + self.L / 2) / self.L
        c = self.corner(f)
        hw = self.W / 2 - 0.015 - 0.02 * (2 * u - 1) ** 2 - 0.75 * c
        wz = self.L * 0.31                                         # the wings swell over the wheels
        hw += 0.022 * (math.exp(-((f - wz) / 0.40) ** 2) + math.exp(-((f + wz) / 0.40) ** 2))
        th = interp(HOOD, u) - 0.25 * c
        k = self.cabin(u)
        roof = self.H - 0.012 - 0.03 * ((u - 0.46) / 0.12) ** 2
        t = th + k * (roof - th)
        belt = min(0.90 + 0.05 * (1 - u), t - 0.05)
        wr = min(hw - 0.12, (hw - 0.12) + ((self.W / 2 - 0.015) * 0.72 - (hw - 0.12)) * k ** 0.7)
        zb = 0.21 + (0.20 if f > 0 else 0.35) * c
        return u, hw, t, belt, wr, zb, k

    def section(self, f):
        """The right half of the cross-section at f metres forward of the centre: 14 points, floor centre to roof centre."""
        u, hw, t, belt, wr, zb, k = self.lines(f)
        h = belt - zb
        p8 = (hw - 0.045, belt)
        p10 = (wr + 0.035, max(t - 0.06, belt + 0.02))
        p9 = ((p8[0] + p10[0]) / 2 + 0.012 * k, (p8[1] + p10[1]) / 2)
        return [(0.0, zb), (hw * 0.6, zb), (hw - 0.10, zb + 0.005), (hw - 0.02, zb + 0.07), (hw - 0.004, zb + 0.30 * h),
                (hw + 0.010, zb + 0.58 * h), (hw + 0.004, zb + 0.82 * h), (hw - 0.012, zb + 0.95 * h), p8, p9, p10,
                (wr - 0.03, t - 0.012), (wr * 0.5, t + 0.008), (0.0, t + 0.014)]

    def side_x(self, f, z):
        """How far out the body's side is at that height (for things that sit on the doors)."""
        pts = self.section(f)[3:9]
        for (x0, z0), (x1, z1) in zip(pts, pts[1:]):
            if z <= z1:
                return x0 + (x1 - x0) * (z - z0) / max(1e-6, z1 - z0)
        return pts[-1][0]


def stations(L):
    key = set()
    for e in (0.0, 0.015, 0.05, 0.10, 0.17, 0.26, 0.30, 0.36, 0.46):
        key.add(round(L / 2 - e, 4))
    for e in (0.0, 0.015, 0.05, 0.10, 0.17, 0.26, 0.31, 0.40):
        key.add(round(-L / 2 + e, 4))
    for u in (0.18, 0.30, 0.345, 0.37, 0.43, 0.462, 0.478, 0.52, 0.56, 0.575, 0.615, 0.66, 0.705, 0.725, BACK0, FRONT0):
        key.add(round(-L / 2 + L * u, 4))
    for u in GAPS:
        for d in (-0.003, 0.003):
            key.add(round(-L / 2 + L * u + d, 4))
    fs = sorted(key)
    n = int(L / 0.12)
    for i in range(1, n):
        f = -L / 2 + L * i / n
        if min(abs(f - q) for q in fs) > 0.045:
            fs.append(f)
    return sorted(fs)


def skin_material(um, ef, er, band, gap, police):
    top, side = band >= 11, 3 <= band <= 7
    if band <= 1:
        return TRIM
    if gap is not None:
        if gap == GAPS[0]:
            if band >= 8:
                return TRIM
        elif 2 <= band <= 7:
            return TRIM
    if top and 0.705 < um < 0.725:
        return TRIM                                                # the cowl at the foot of the windscreen
    if top and (0.575 < um < 0.705 or 0.18 < um < 0.345):
        return GLASS
    if band == 12 and 0.43 < um < 0.52:
        return GLASS                                               # a glass panel in the roof
    if band in (8, 9):
        if 0.30 < um < 0.462 or 0.478 < um < 0.615:
            return GLASS
        if 0.462 <= um <= 0.478 or 0.615 <= um < 0.645:
            return TRIM                                            # the pillar between the doors, the mirror's patch
    if band in (6, 7):
        if ef < 0.30:
            return LIGHT
        if ef < 0.36:
            return INDICATOR
        if er < 0.26:
            return TAIL
    if police and ((side and 0.318 < um < 0.632) or (band >= 10 and 0.37 < um < 0.56)):
        return PAINT2
    return PAINT


def text_mesh(bm, string, size, centre, right, up, out, depth, mat, place=None):
    """Raised letters. `place(vertex)` may move each vertex (to lay the word on a curved door)."""
    curve = bpy.data.curves.new("Text", 'FONT')
    curve.body, curve.size, curve.extrude = string, size, depth * 0.5
    curve.align_x, curve.align_y = 'CENTER', 'CENTER'
    obj = bpy.data.objects.new("Text", curve)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    m = Matrix((Vector(right), Vector(up), Vector(out))).transposed().to_4x4()
    m.translation = Vector(centre)
    me.transform(m)
    if place:
        for v in me.vertices:
            v.co = place(v.co)
    before = len(bm.faces)
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    for i in range(before, len(bm.faces)):
        bm.faces[i].material_index = mat
    bpy.data.objects.remove(obj)
    bpy.data.curves.remove(curve)
    bpy.data.meshes.remove(me)


def solid_ring(bm, a, b, r_out, r_in, segments=24, mat=0):
    """A tube with a wall, closed all round."""
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    side = axis.cross(Vector((0, 0, 1)) if abs(axis.z) < 0.9 else Vector((1, 0, 0))).normalized()
    up = axis.cross(side)
    loops = []
    for c, r in ((a, r_out), (b, r_out), (b, r_in), (a, r_in)):
        loops.append([bm.verts.new(c + (side * math.cos(2 * math.pi * i / segments) + up * math.sin(2 * math.pi * i / segments)) * r)
                      for i in range(segments)])
    for k in range(4):
        p, q = loops[k], loops[(k + 1) % 4]
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((p[i], p[j], q[j], q[i])).material_index = mat


def build(name, W, H, L, police):
    shape = Shape(W, H, L)
    fs = stations(L)
    bm = bmesh.new()
    rings = []
    for f in fs:
        half = shape.section(f)
        pts = half + [(-x, z) for (x, z) in reversed(half[1:-1])]
        rings.append([bm.verts.new((x, -f, z)) for (x, z) in pts])
    n = len(rings[0])                                              # 26
    for a, b, fa, fb in zip(rings, rings[1:], fs, fs[1:]):
        fm = (fa + fb) / 2
        um = (fm + L / 2) / L
        gap = next((g for g in GAPS if abs(fm - (-L / 2 + L * g)) < 0.0031 and fb - fa < 0.0065), None)
        for i in range(n):
            j = (i + 1) % n
            band = i if i <= 12 else 25 - i
            face = bm.faces.new((a[i], a[j], b[j], b[i]))
            face.material_index = skin_material(um, L / 2 - fm, fm + L / 2, band, gap, police)
    crease = bm.edges.layers.float.new('crease_edge')
    for a, b in zip(rings, rings[1:]):
        for i, wgt in ((7, 0.75), (19, 0.75), (10, 0.45), (16, 0.45), (4, 0.4), (22, 0.4)):
            e = bm.edges.get((a[i], b[i]))
            if e:
                e[crease] = wgt
    bm.faces.new(list(reversed(rings[0]))).material_index = PAINT
    bm.faces.new(rings[-1]).material_index = PAINT
    hull = mesh_object(name + "_Hull", bm)
    finish(hull, MATS)
    recalc_normals(hull)
    sub = hull.modifiers.new("Smooth", 'SUBSURF')
    sub.levels = 1
    sub.render_levels = 1
    apply_modifiers(hull)

    # Wheel arches: cut from each side; what the cut leaves inside the body is the dark wheel well.
    wz = L * 0.62 * 0.5
    arches = []
    for f in (wz, -wz):
        for sx in (1, -1):
            x = sx * (shape.lines(f)[1] - 0.08)
            arches.append((x, f))
            apply_boolean(hull, cutter_cylinder("arch", (x, -f, WHEEL_R), ARCH_R, 0.42, segments=32))
    me = hull.data
    for p in me.polygons:
        c = p.center
        for (x, f) in arches:
            d = math.hypot(c.y + f, c.z - WHEEL_R)
            inner = x - math.copysign(0.21, x)
            if (abs(d - ARCH_R) < 0.012 and abs(c.x - x) < 0.215 and abs(p.normal.x) < 0.35) or (d < ARCH_R and abs(c.x - inner) < 0.004):
                p.material_index = TRIM

    # Everything that is not skin: fittings on the nose and tail, mirrors, handles, and for the police the bars and words.
    det = bmesh.new()
    front, rear = L / 2, -L / 2

    def dbox(cx, f, cz, sx, sf, sz, mat, bevel=0.0):
        box(det, (cx, -f, cz), (sx, sf, sz), mat=mat, bevel=bevel)
    nose_t = shape.lines(front)[2]
    # nose: a slim grille between the lamps, the lamps carried round onto the front, the plate, the lower intake
    dbox(0, front + 0.004, nose_t - 0.095, 0.80, 0.02, 0.075, GRILLE, 0.004)
    for z in (-0.017, 0.017):
        dbox(0, front + 0.012, nose_t - 0.095 + z, 0.76, 0.012, 0.007, CHROME)
    for sx in (1, -1):
        dbox(sx * 0.51, front + 0.003, nose_t - 0.09, 0.20, 0.02, 0.07, LIGHT, 0.006)
        dbox(sx * 0.50, front + 0.004, 0.37, 0.15, 0.02, 0.045, LIGHT, 0.006)                     # low lamps in the bumper
    dbox(0, front + 0.004, 0.355, 0.74, 0.02, 0.085, GRILLE, 0.004)
    for z in (0.335, 0.375):
        dbox(0, front + 0.012, z, 0.70, 0.012, 0.007, TRIM)
    # tail: one light bar across, the plate in a dark recess, an exhaust
    tail_t = shape.lines(rear)[2]
    dbox(0, rear - 0.003, tail_t - 0.125, 1.02, 0.02, 0.07, TAIL, 0.006)
    dbox(0, rear - 0.003, tail_t - 0.30, 0.44, 0.016, 0.17, TRIM, 0.004)
    dbox(0, rear - 0.004, 0.40, 0.90, 0.02, 0.08, TRIM, 0.004)
    tube(det, (0.42, -rear - 0.03, 0.285), (0.42, -rear + 0.045, 0.285), 0.032, 0.032, segments=12, mat=CHROME)
    # number plates: flat cards with their own mapping (added below)
    plates = [(front + 0.006, nose_t - 0.225, 1), (rear - 0.012, tail_t - 0.30, -1)]
    # mirrors, on the dark patch ahead of the front glass
    fm = -L / 2 + L * 0.645
    u, hw, t, belt, wr, zb, k = shape.lines(fm)
    for sx in (1, -1):
        dbox(sx * (hw + 0.0), fm, belt + 0.055, 0.10, 0.05, 0.03, TRIM)
        blob(det, (sx * (hw + 0.115), -(fm - 0.005), belt + 0.085), (0.19, 0.085, 0.125), mat=PAINT2 if police else PAINT, rings=6, segments=10)
        dbox(sx * (hw + 0.115), fm - 0.045, belt + 0.085, 0.15, 0.006, 0.09, CHROME, 0.002)
    # door handles
    for uu in (0.345, 0.50):
        fh = -L / 2 + L * uu
        zh = shape.lines(fh)[3] - 0.075
        for sx in (1, -1):
            dbox(sx * (shape.side_x(fh, zh) + 0.008), fh, zh, 0.022, 0.17, 0.028, CHROME, 0.006)
    if police:
        # the push bar
        for sx in (1, -1):
            tube(det, (sx * 0.36, -(front + 0.10), 0.30), (sx * 0.36, -(front + 0.10), nose_t - 0.02), 0.028, 0.028, segments=10, mat=TRIM)
            tube(det, (sx * 0.36, -(front - 0.05), 0.33), (sx * 0.36, -(front + 0.10), 0.33), 0.022, 0.022, segments=8, mat=TRIM)
        for z in (0.42, nose_t - 0.06):
            tube(det, (-0.62, -(front + 0.10), z), (0.62, -(front + 0.10), z), 0.026, 0.026, segments=10, mat=TRIM)
        # a spot lamp by the driver's pillar, an aerial on the boot
        fsx = -L / 2 + L * 0.66
        sx_ = shape.lines(fsx)[1]
        tube(det, (sx_ + 0.03, -fsx, shape.lines(fsx)[3] + 0.16), (sx_ + 0.03, -(fsx + 0.11), shape.lines(fsx)[3] + 0.16), 0.055, 0.05, segments=12, mat=CHROME)
        tube(det, (sx_ + 0.03, -(fsx + 0.11), shape.lines(fsx)[3] + 0.16), (sx_ + 0.03, -(fsx + 0.115), shape.lines(fsx)[3] + 0.16), 0.045, 0.045, segments=12, mat=LIGHT)
        fa = -L / 2 + L * 0.10
        tube(det, (0.35, -fa, shape.lines(fa)[2]), (0.35, -fa + 0.12, shape.lines(fa)[2] + 0.75), 0.006, 0.003, segments=6, mat=TRIM)
        # the word on the doors, laid on the curve of the side
        fd = -L / 2 + L * 0.475
        zd = 0.60
        for sx in (1, -1):
            text_mesh(det, "POLICE", 0.26, (sx * (W / 2), -fd, zd), (0, sx, 0), (0, 0, 1), (sx, 0, 0), 0.004, LIVERY,
                      place=lambda co, sx=sx: Vector((sx * (shape.side_x(-co.y, co.z) + (0.0045 if (sx * co.x) > W / 2 else 0.0005)), co.y, co.z)))
            text_mesh(det, "BRIGHTWATER", 0.075, (sx * (W / 2), -fd, zd + 0.215), (0, sx, 0), (0, 0, 1), (sx, 0, 0), 0.004, LIVERY,
                      place=lambda co, sx=sx: Vector((sx * (shape.side_x(-co.y, co.z) + (0.0045 if (sx * co.x) > W / 2 else 0.0005)), co.y, co.z)))
    det_obj = finish(mesh_object(name + "_Fittings", det), MATS)
    recalc_normals(det_obj)

    # Split by material: the paint is the body, the rest are the details.
    bpy.ops.object.select_all(action='DESELECT')
    hull.select_set(True)
    det_obj.select_set(True)
    bpy.context.view_layer.objects.active = hull
    bpy.ops.object.join()

    def part(suffix, keep, slots):
        bm2 = bmesh.new()
        bm2.from_mesh(hull.data)
        bmesh.ops.delete(bm2, geom=[f for f in bm2.faces if f.material_index not in keep], context='FACES')
        for f in bm2.faces:
            f.material_index = keep.index(f.material_index)
        o = finish(mesh_object(name + suffix, bm2), slots, smooth=False)
        sharpen(o, 42)
        return o
    body = part("_Body", [PAINT, PAINT2], ["Paint", "Paint2"])
    details = part("_Details", list(range(2, 11)), MATS[2:])
    uv_box(body, 1.0)
    uv_box(details, 1.0)
    bpy.data.objects.remove(hull)
    # the plates, mapped edge to edge
    bmp = bmesh.new()
    bmp.from_mesh(details.data)
    uv = bmp.loops.layers.uv.verify()
    for (f, z, sign) in plates:
        vs = [bmp.verts.new((sx * 0.155 * sign * -1, -f, z + sz * 0.078)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        face = bmp.faces.new(vs)
        face.material_index = PLATE - 2
        for loop, c in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            loop[uv].uv = c
    bmp.to_mesh(details.data)
    bmp.free()

    # The cabin you see through the glass: a floor, door cards, a dash with a wheel, seats.
    room = bmesh.new()
    SEAT, DASH, CARPET = 0, 1, 2
    f0, f1 = -L / 2 + L * 0.20, -L / 2 + L * 0.70
    inner = W / 2 - 0.13
    box(room, (0, -(f0 + f1) / 2, 0.30), (inner * 2, f1 - f0, 0.04), mat=CARPET)
    for sx in (1, -1):
        box(room, (sx * inner, -(f0 + f1) / 2, 0.58), (0.04, f1 - f0, 0.56), mat=DASH)
    box(room, (0, -(f0 + 0.02), 0.62), (inner * 2, 0.05, 0.62), mat=CARPET)
    box(room, (0, -(-L / 2 + L * 0.27), 0.90), (inner * 2, L * 0.13, 0.03), mat=DASH)            # the shelf under the rear glass
    fdash = -L / 2 + L * 0.665
    box(room, (0, -fdash, 0.80), (inner * 2, 0.34, 0.22), mat=DASH, bevel=0.04)
    box(room, (0, -(fdash + 0.12), 0.55), (inner * 2, 0.10, 0.50), mat=CARPET)
    box(room, (0, -(-L / 2 + L * 0.50), 0.42), (0.20, L * 0.22, 0.22), mat=DASH, bevel=0.03)     # the tunnel between the seats
    solid_ring(room, (0.37, -(fdash - 0.24), 0.86), (0.37, -(fdash - 0.215), 0.875), 0.185, 0.160, 18, DASH)
    tube(room, (0.37, -(fdash - 0.23), 0.865), (0.37, -(fdash - 0.05), 0.80), 0.03, 0.035, segments=8, mat=DASH)
    box(room, (0.37, -(fdash - 0.23), 0.867), (0.33, 0.02, 0.035), mat=DASH)
    fseat = -L / 2 + L * 0.485
    for sx in (1, -1):
        x = sx * 0.37
        box(room, (x, -fseat, 0.42), (0.50, 0.50, 0.14), mat=SEAT, bevel=0.04)
        back = box(room, (x, -(fseat - 0.27), 0.74), (0.48, 0.13, 0.60), mat=SEAT, bevel=0.04)
        box(room, (x, -(fseat - 0.30), 1.12), (0.26, 0.10, 0.18), mat=SEAT, bevel=0.035)
    fr = -L / 2 + L * 0.315
    box(room, (0, -fr, 0.42), (inner * 2 - 0.1, 0.50, 0.14), mat=SEAT, bevel=0.04)
    box(room, (0, -(fr - 0.26), 0.72), (inner * 2 - 0.1, 0.13, 0.56), mat=SEAT, bevel=0.04)
    for sx in (1, -1):
        box(room, (sx * 0.42, -(fr - 0.28), 1.06), (0.24, 0.09, 0.15), mat=SEAT, bevel=0.03)
    if police:                                                     # the cage behind the front seats
        box(room, (0, -(fseat - 0.40), 0.92), (inner * 2, 0.02, 0.62), mat=DASH)
    interior = finish(mesh_object(name + "_Interior", room), ["Seat", "Dash", "Carpet"], smooth=False)
    recalc_normals(interior)
    sharpen(interior, 40)
    uv_box(interior, 1.0)
    out = [body, details, interior]

    if police:
        bar = bmesh.new()
        fb = -L / 2 + L * 0.47
        zr = shape.lines(fb)[2] + 0.014
        box(bar, (0, -fb, zr + 0.035), (1.16, 0.30, 0.05), mat=0, bevel=0.012)
        for sx in (1, -1):
            box(bar, (sx * 0.5, -fb, zr + 0.012), (0.06, 0.20, 0.05), mat=0)
            box(bar, (sx * 0.335, -fb, zr + 0.085), (0.48, 0.28, 0.07), mat=1 if sx > 0 else 2, bevel=0.022)
        box(bar, (0, -fb, zr + 0.082), (0.19, 0.26, 0.062), mat=3, bevel=0.018)
        lightbar = finish(mesh_object("Cruiser_LightBar", bar), ["Housing", "LensRed", "LensBlue", "LensClear"], smooth=False)
        recalc_normals(lightbar)
        sharpen(lightbar, 40)
        uv_box(lightbar, 1.0)
        out.append(lightbar)
    return out


def revolve_x(bm, outline, segments, mat):
    """Turns a closed outline [(x, radius)] round the X axis."""
    loops = [[bm.verts.new((x, math.cos(2 * math.pi * i / segments) * r, math.sin(2 * math.pi * i / segments) * r)) for i in range(segments)]
             for (x, r) in outline]
    for k in range(len(loops)):
        a, b = loops[k], loops[(k + 1) % len(loops)]
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((a[i], a[j], b[j], b[i])).material_index = mat


def wheel():
    TYRE, RIM, BRAKE = 0, 1, 2
    hw, rim_r = WHEEL_W / 2, 0.235
    bm = bmesh.new()
    revolve_x(bm, [(-hw, rim_r), (-hw, 0.295), (-hw + 0.012, 0.325), (-hw + 0.04, WHEEL_R - 0.004), (-hw + 0.07, WHEEL_R),
                   (hw - 0.07, WHEEL_R), (hw - 0.04, WHEEL_R - 0.004), (hw - 0.012, 0.325), (hw, 0.295), (hw, rim_r)], 36, TYRE)
    solid_ring(bm, (-hw + 0.004, 0, 0), (hw - 0.004, 0, 0), rim_r + 0.002, rim_r - 0.022, 36, RIM)          # the barrel
    for sx in (1, -1):
        solid_ring(bm, (sx * (hw - 0.002), 0, 0), (sx * (hw + 0.006), 0, 0), rim_r + 0.012, rim_r - 0.02, 36, RIM)   # the lip
        face = sx * (hw - 0.035)
        tube(bm, (face - sx * 0.03, 0, 0), (face + sx * 0.012, 0, 0), 0.062, 0.052, segments=18, mat=RIM)             # the hub
        for i in range(5):
            a = math.radians(i * 72 + 90)
            for off in (-0.16, 0.16):                               # two slim spokes side by side
                a0, a1 = a + off * 0.55, a + off
                p0 = (face, math.cos(a0) * 0.05, math.sin(a0) * 0.05)
                p1 = (face - sx * 0.012, math.cos(a1) * (rim_r - 0.015), math.sin(a1) * (rim_r - 0.015))
                tube(bm, p0, p1, 0.024, 0.019, segments=6, mat=RIM, squash=(1.0, 0.6))
            b = math.radians(i * 72 + 90 + 36)                     # wheel nuts between them
            tube(bm, (face + sx * 0.008, math.cos(b) * 0.036, math.sin(b) * 0.036), (face + sx * 0.02, math.cos(b) * 0.036, math.sin(b) * 0.036),
                 0.008, 0.008, segments=6, mat=RIM)
    tube(bm, (-0.012, 0, 0), (0.012, 0, 0), 0.165, 0.165, segments=28, mat=BRAKE)                                    # the disc
    box(bm, (0, 0.135, 0.06), (0.07, 0.07, 0.12), mat=BRAKE, bevel=0.01)                                             # the caliper
    o = finish(mesh_object("Wheel2", bm), ["Tyre", "Rim", "Brake"], smooth=False)
    recalc_normals(o)
    sharpen(o, 40)
    uv_box(o, 1.0)
    uv_cylinder(o, centre=(0, 0), axis='X', scale=0.22, radius=WHEEL_R, material="Tyre")
    return o


objs = []
for kind, spec in KINDS.items():
    objs += build(kind, **spec)
w = wheel()
objs.append(w)
for o in objs:
    o.data.calc_loop_triangles()
    print("OBJECT", o.name, len(o.data.loop_triangles), "tris", [m.name for m in o.data.materials])
export("Cars2", objs)
if "--preview" in sys.argv:
    x = 0.0
    for kind, spec in KINDS.items():
        for o in objs:
            if o.name.startswith(kind):
                o.location.x = x
        wz = spec["L"] * 0.62 * 0.5
        for f in (wz, -wz):
            for sx in (1, -1):
                c = w.copy()
                bpy.context.scene.collection.objects.link(c)
                c.location = (x + sx * (spec["W"] - 0.3) / 2, -f, WHEEL_R)
        x += 3.4
    w.location = (0, 0, -20)
    look = {"Paint": ((0.02, 0.07, 0.20), 0.22, 0.4, 1), "Paint2": ((0.85, 0.85, 0.83), 0.25, 0.1, 1), "Indicator": ((0.9, 0.45, 0.05), 0.2, 0.0, 1),
            "Plate": ((0.85, 0.85, 0.8), 0.4, 0.0, 1), "Grille": ((0.015, 0.015, 0.015), 0.5, 0.0, 1), "Livery": ((0.02, 0.05, 0.25), 0.4, 0.0, 1),
            "Seat": ((0.10, 0.09, 0.08), 0.7, 0.0, 1), "Dash": ((0.04, 0.04, 0.045), 0.6, 0.0, 1), "Carpet": ((0.03, 0.03, 0.03), 0.9, 0.0, 1),
            "Housing": ((0.03, 0.03, 0.03), 0.4, 0.0, 1), "LensRed": ((0.8, 0.04, 0.03), 0.1, 0.0, 1), "LensBlue": ((0.03, 0.10, 0.8), 0.1, 0.0, 1),
            "LensClear": ((0.9, 0.9, 0.9), 0.1, 0.0, 1), "Brake": ((0.35, 0.35, 0.36), 0.4, 1.0, 1)}
    preview_lit(sys.argv[-1], target=(1.7, 0, 0.7), distance=8.5, height=1.6, angles=(-38, 38, 150, 215, 90), size=(1400, 700), look=look, lens=50)
