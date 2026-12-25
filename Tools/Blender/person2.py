"""The hero person (ROADMAP M25.2 beauty corner, then M25.5; GDD §14.14): a proportioned figure, 1.8 m tall, facing -Y,
with a sculpted face, hands with fingers, and clothes that sit over the body (hems, cuffs and a collar with thickness).
It keeps the rigid parts and the pivots of person.py, so the game's animation drives it unchanged:
  Hips, Torso (0, 0, 0.95) · Thigh_L/R (+-0.098, 0, 0.95) · Shin_L/R at the knee (z 0.52) · UpperArm_L/R (+-0.2, 0, 1.43)
  Forearm_L/R at the elbow (z 1.15) · Head (0, 0, 1.47)
Material slots by name; slot 0 is Cloth on every clothed part (tinted per outfit): Cloth, Shoe, Sole, Skin, Hair, Eye,
Iris, Lip, Brow, Belt, Metal, Shirt. Output Art/Models/Person2.fbx. Original design, made from code.
Run headless: blender --background --factory-startup --python Tools/Blender/person2.py [-- --preview out.png]"""
import sys, os, bmesh, math
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
HIP_Z, SHOULDER_Z, NECK_Z, KNEE_Z, ELBOW_Z = 0.95, 1.43, 1.47, 0.52, 1.15
HIP_X, SHOULDER_X = 0.098, 0.2
SEG = 18
parts = []


def part(name, bm, mats, origin):
    o = finish(mesh_object(name, bm), mats, smooth=False)
    recalc_normals(o)
    sharpen(o, 55)
    uv_box(o, 1.0)
    set_origin(o, origin)
    parts.append(o)
    return o


def smooth(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def bump(x, centre, width):
    return math.exp(-((x - centre) / width) ** 2)


# ------------------------------------------------------------------------------------------------ hips and torso

bm = bmesh.new()
loft(bm, [(0.765, 0.085, 0.078, 0, 0.004), (0.80, 0.150, 0.098, 0, 0.004), (0.86, 0.176, 0.110, 0, 0.004), (0.93, 0.176, 0.112, 0, 0.006), (0.99, 0.166, 0.108, 0, 0.004),
          (1.03, 0.158, 0.102, 0, 0.002)], segments=SEG, mat=0)
loft(bm, [(0.985, 0.170, 0.112, 0, 0.004), (1.022, 0.168, 0.110, 0, 0.004)], segments=SEG, mat=1)          # belt
box(bm, (0, -0.110, 1.003), (0.05, 0.012, 0.042), mat=2, bevel=0.004)                                    # buckle
part("Hips", bm, ["Cloth", "Belt", "Metal"], (0, 0, HIP_Z))

bm = bmesh.new()
JACKET = [  # z, half width, half depth, y offset: a short jacket, gathered at the hem, full over the chest
    (0.950, 0.176, 0.118, 0.004), (0.962, 0.184, 0.124, 0.004), (0.985, 0.190, 0.128, 0.004), (1.03, 0.188, 0.126, 0.003),
    (1.09, 0.178, 0.118, 0.002), (1.16, 0.172, 0.112, 0.000), (1.24, 0.184, 0.120, -0.006), (1.32, 0.198, 0.128, -0.010),
    (1.385, 0.206, 0.120, -0.004), (1.43, 0.180, 0.100, 0.004), (1.462, 0.110, 0.082, 0.008), (1.478, 0.084, 0.076, 0.010)]
loft(bm, [(z, rx, ry, 0, oy) for (z, rx, ry, oy) in JACKET], segments=SEG + 4, mat=0)
loft(bm, [(1.468, 0.086, 0.080, 0, 0.010), (1.528, 0.078, 0.073, 0, 0.012)], segments=SEG, mat=0)          # the collar, standing
loft(bm, [(1.470, 0.066, 0.062, 0, 0.012), (1.536, 0.061, 0.058, 0, 0.012)], segments=SEG, mat=1)          # the shirt inside it
# the zip: a thin strip down the front that follows the jacket
fronts = [(z, oy - ry) for (z, rx, ry, oy) in JACKET[1:10]]
for (z0, y0), (z1, y1) in zip(fronts, fronts[1:]):
    vs = [bm.verts.new((sx * 0.007, y - d, z)) for (z, y) in ((z0, y0), (z1, y1)) for d in (0.004, -0.004) for sx in (-1, 1)]
    for q in ((0, 1, 5, 4), (2, 6, 7, 3), (0, 4, 6, 2), (1, 3, 7, 5), (0, 2, 3, 1), (4, 5, 7, 6)):
        bm.faces.new([vs[i] for i in q]).material_index = 2
box(bm, (0, fronts[-1][1] - 0.006, fronts[-1][0] - 0.012), (0.012, 0.008, 0.03), mat=2, bevel=0.002)      # the zip's pull
part("Torso", bm, ["Cloth", "Shirt", "Metal"], (0, 0, HIP_Z))

# ------------------------------------------------------------------------------------------------ legs

for side, sx in (("L", 1), ("R", -1)):
    x = HIP_X * sx
    bm = bmesh.new()
    limb(bm, [((x, 0.0, 0.965), 0.094), ((x * 1.02, -0.004, 0.82), 0.091), ((x * 1.03, -0.008, 0.66), 0.075),
              ((x * 1.04, -0.012, KNEE_Z), 0.064)], segments=SEG - 4, mat=0)
    part("Thigh_" + side, bm, ["Cloth"], (x, 0, HIP_Z))

    kx = x * 1.04
    bm = bmesh.new()
    blob(bm, (kx, -0.012, KNEE_Z), (0.128, 0.128, 0.128), mat=0, rings=6, segments=SEG - 6)
    limb(bm, [((kx, -0.012, KNEE_Z - 0.01), 0.063), ((kx, -0.004, 0.40), 0.061), ((x * 1.05, 0.002, 0.22), 0.049),
              ((x * 1.05, 0.002, 0.085), 0.054)], segments=SEG - 4, mat=0)                               # the trouser leg, open over the shoe
    fx = x * 1.05
    loft(bm, [(0.000, 0.047, 0.138, fx, -0.052), (0.008, 0.051, 0.144, fx, -0.052), (0.030, 0.051, 0.144, fx, -0.052)],
         segments=SEG - 2, mat=2)                                                                        # sole
    loft(bm, [(0.028, 0.049, 0.140, fx, -0.052), (0.060, 0.048, 0.132, fx, -0.046), (0.085, 0.045, 0.105, fx, -0.026),
              (0.110, 0.043, 0.075, fx, -0.006), (0.150, 0.042, 0.055, fx, 0.004)], segments=SEG - 2, mat=1)   # upper
    for k in range(4):                                                                                   # laces
        box(bm, (fx, -0.075 + k * 0.022, 0.082 + k * 0.011), (0.05, 0.006, 0.005), mat=2)
    part("Shin_" + side, bm, ["Cloth", "Shoe", "Sole"], (kx, -0.012, KNEE_Z))

# ------------------------------------------------------------------------------------------------ arms and hands

for side, sx in (("L", 1), ("R", -1)):
    s = SHOULDER_X * sx
    elbow = (s * 1.12, 0.005, ELBOW_Z)
    bm = bmesh.new()
    blob(bm, (s * 0.94, 0.0, 1.385), (0.122, 0.124, 0.122), mat=0, rings=7, segments=SEG - 6)            # the shoulder
    limb(bm, [((s * 0.95, 0.0, 1.395), 0.058), ((s * 1.04, 0.0, 1.30), 0.057), (elbow, 0.050)], segments=SEG - 6, mat=0)
    part("UpperArm_" + side, bm, ["Cloth"], (s, 0, SHOULDER_Z))

    bm = bmesh.new()
    blob(bm, elbow, (0.100, 0.100, 0.100), mat=0, rings=6, segments=SEG - 6)
    wx = s * 1.158
    limb(bm, [((s * 1.12, 0.005, ELBOW_Z - 0.01), 0.049), ((s * 1.14, -0.010, 1.03), 0.044), ((s * 1.152, -0.016, 0.955), 0.039),
              ((s * 1.155, -0.018, 0.945), 0.036), ((wx, -0.019, 0.915), 0.037)], segments=SEG - 6, mat=0)   # sleeve and cuff
    limb(bm, [((wx, -0.019, 0.935), 0.027), ((wx, -0.020, 0.890), 0.026)], segments=10, mat=1)            # wrist
    # the hand: the palm faces the thigh, fingers hang and curl a little
    hx = s * 1.165
    inward = -sx
    blob(bm, (hx, -0.024, 0.848), (0.030, 0.082, 0.105), mat=1, rings=6, segments=10)
    for k, (y, length) in enumerate(((-0.054, 0.072), (-0.033, 0.082), (-0.012, 0.078), (0.008, 0.062))):
        top = Vector((hx, y, 0.805))
        p1 = top + Vector((inward * 0.004, 0, -length * 0.42))
        p2 = p1 + Vector((inward * 0.010, 0, -length * 0.33))
        p3 = p2 + Vector((inward * 0.012, 0, -length * 0.25))
        limb(bm, [(top + Vector((0, 0, 0.012)), 0.0098), (p1, 0.0092), (p2, 0.0084), (p3, 0.0070)], segments=6, mat=1)
        for p in (p1, p2):                                                                               # knuckles
            blob(bm, p, (0.020, 0.020, 0.018), mat=1, rings=4, segments=6)
    t0 = Vector((hx + inward * 0.006, -0.058, 0.872))
    limb(bm, [(t0, 0.0125), (t0 + Vector((inward * 0.010, -0.022, -0.030)), 0.0110), (t0 + Vector((inward * 0.016, -0.030, -0.062)), 0.0085)],
         segments=6, mat=1)
    part("Forearm_" + side, bm, ["Cloth", "Skin"], elbow)

# ------------------------------------------------------------------------------------------------ head

SKIN, HAIR, EYE, IRIS, LIP, BROW = range(6)
CENTRE = Vector((0, 0.004, 1.686))
RX, RY, RZ = 0.077, 0.094, 0.117


def skull(dx, dy, dz, hair=0.0):
    """A point of the head for a direction from its centre (front is -y, up +z): an egg shaped by the features."""
    front = max(0.0, -dy)
    x, y, z = dx * RX, dy * RY, dz * RZ
    jaw = smooth(-0.10, -0.85, dz)                                   # the lower face narrows to the chin
    x *= 1.0 - 0.20 * jaw * (0.6 + 0.4 * front)
    y *= 1.0 - 0.10 * jaw * (1 - front)
    if dy > 0:                                                       # the back of the skull is fuller above, tucks in at the neck
        y *= 1.0 + 0.04 * bump(dz, 0.25, 0.5) - 0.24 * smooth(-0.3, -0.9, dz)
    z -= 0.006 * jaw * front                                         # the chin sits a little lower at the front
    f = 0.0                                                          # how far the face comes forward here (metres)
    f -= 0.006 * smooth(0.25, 0.95, front) * (1 - bump(dx, 0, 0.35))  # the face is flatter than an egg
    f -= 0.006 * smooth(0.25, 0.75, dz)                              # the forehead leans back
    f += 0.0055 * bump(dz, 0.22, 0.07) * bump(abs(dx), 0.26, 0.36)   # brow ridge
    f -= 0.0105 * bump(dz, 0.085, 0.075) * bump(abs(dx), 0.40, 0.16)  # eye sockets
    f += 0.0035 * bump(dz, -0.08, 0.11) * bump(abs(dx), 0.60, 0.20)  # cheekbones
    ridge = smooth(0.24, -0.16, dz) * smooth(-0.285, -0.215, dz)     # the nose: a ridge that grows to the tip
    f += (0.005 + 0.026 * smooth(0.20, -0.19, dz)) * ridge * bump(dx, 0, 0.075 + 0.085 * smooth(0.0, -0.2, dz))
    f += 0.0045 * bump(dz, -0.47, 0.11) * bump(dx, 0, 0.30)          # the mouth's mound
    f -= 0.0030 * bump(dz, -0.465, 0.022) * bump(dx, 0, 0.20)        # the line between the lips
    f -= 0.0030 * bump(dz, -0.63, 0.05) * bump(dx, 0, 0.25)          # the hollow under the lower lip
    f += 0.0085 * bump(dz, -0.82, 0.13) * bump(dx, 0, 0.26)          # chin
    y -= f * smooth(0.0, 0.35, front)
    p = Vector((x, y, z))
    if hair:
        p += Vector((dx, dy * 1.0, dz)).normalized() * hair
    return CENTRE + p


def sphere_grid(bm, lon, lat, point, keep, mat):
    """A grid over the sphere of directions; point(dx, dy, dz) places a vertex, keep(dx, dy, dz) says which faces stay."""
    rows = []
    for j in range(lat + 1):
        th = math.pi * j / lat
        row = []
        for i in range(lon):
            ph = 2 * math.pi * i / lon
            d = (math.sin(th) * math.sin(ph), -math.sin(th) * math.cos(ph), math.cos(th))
            row.append((bm.verts.new(point(*d)), d))
        rows.append(row)
    for j in range(lat):
        for i in range(lon):
            k = (i + 1) % lon
            quad = [rows[j][i], rows[j][k], rows[j + 1][k], rows[j + 1][i]]
            if all(keep(*d) for _, d in quad):
                try:
                    bm.faces.new([v for v, _ in quad]).material_index = mat
                except ValueError:
                    pass
    bmesh.ops.remove_doubles(bm, verts=[v for row in rows for v, _ in row], dist=1e-6)


def hairline(dx, dy, dz):
    """Above this the head is hair: high on the forehead, down round the ears, low at the nape."""
    front = -dy
    if front > 0:
        return 0.50 - 0.28 * smooth(0.55, 0.95, abs(dx)) + 0.06 * bump(dx, 0, 0.25)
    return 0.22 - 0.70 * smooth(0.0, 0.6, dy)


bm = bmesh.new()
loft(bm, [(1.44, 0.050, 0.050, 0, 0.016), (1.52, 0.046, 0.047, 0, 0.016), (1.59, 0.048, 0.050, 0, 0.012)], segments=14, mat=SKIN)   # neck
sphere_grid(bm, 56, 40, lambda dx, dy, dz: skull(dx, dy, dz), lambda dx, dy, dz: True, SKIN)


def hair_point(dx, dy, dz):
    edge = dz - hairline(dx, dy, dz)
    # Below the hairline the shell sinks under the skin, so the line where it shows is smooth, not stepped.
    lift = -0.004 + 0.016 * smooth(-0.06, 0.16, edge) + 0.007 * bump(dz, 0.80, 0.30) * smooth(0.2, -0.6, dy)
    return skull(dx, dy, dz, lift)


sphere_grid(bm, 56, 40, hair_point, lambda dx, dy, dz: dz > hairline(dx, dy, dz) - 0.22, HAIR)
for ex in (-1, 1):
    eye = skull(ex * 0.40, -0.90, 0.085) + Vector((0, 0.0075, 0))
    blob(bm, eye, (0.025, 0.020, 0.0165), mat=EYE, rings=6, segments=10)
    tube(bm, eye + Vector((0, -0.0094, 0)), eye + Vector((0, -0.0104, 0)), 0.0066, 0.0062, segments=10, mat=IRIS)
    blob(bm, eye + Vector((0, 0.001, 0.0066)), (0.029, 0.020, 0.0085), mat=SKIN, rings=4, segments=10)     # the upper lid
    blob(bm, eye + Vector((0, 0.002, -0.0075)), (0.027, 0.018, 0.006), mat=SKIN, rings=4, segments=10)     # the lower lid
    brow = skull(ex * 0.38, -0.90, 0.215)
    tube(bm, brow + Vector((-ex * 0.014, -0.0012, -0.002)), brow + Vector((ex * 0.016, 0.003, 0.0005)), 0.0042, 0.0026, segments=6, mat=BROW,
         squash=(1.0, 0.55))
    ear = skull(ex * 0.99, 0.06, -0.02) + Vector((ex * 0.004, 0.004, 0))
    blob(bm, ear + Vector((-ex * 0.002, 0.004, -0.004)), (0.014, 0.028, 0.052), mat=SKIN, rings=6, segments=8)
mouth = skull(0, -1, -0.465)
blob(bm, mouth + Vector((0, 0.0068, 0.0046)), (0.044, 0.009, 0.0080), mat=LIP, rings=4, segments=10)      # upper lip
blob(bm, mouth + Vector((0, 0.0072, -0.0054)), (0.038, 0.010, 0.0100), mat=LIP, rings=4, segments=10)     # lower lip
part("Head", bm, ["Skin", "Hair", "Eye", "Iris", "Lip", "Brow"], (0, 0, NECK_Z))

for o in parts:
    o.data.calc_loop_triangles()
print("TRIS", sum(len(o.data.loop_triangles) for o in parts), {o.name: len(o.data.loop_triangles) for o in parts})
export("Person2", parts)
if "--preview" in sys.argv:
    look = {"Cloth": ((0.10, 0.16, 0.26), 0.85, 0.0, 1), "Shirt": ((0.80, 0.78, 0.74), 0.8, 0.0, 1), "Sole": ((0.82, 0.82, 0.80), 0.6, 0.0, 1),
            "Shoe": ((0.45, 0.10, 0.08), 0.6, 0.0, 1), "Iris": ((0.10, 0.06, 0.03), 0.2, 0.0, 1), "Lip": ((0.60, 0.33, 0.30), 0.45, 0.0, 1),
            "Brow": ((0.09, 0.06, 0.04), 0.7, 0.0, 1), "Belt": ((0.05, 0.04, 0.03), 0.5, 0.0, 1), "Metal": ((0.6, 0.6, 0.62), 0.3, 1.0, 1)}
    if "--face" in sys.argv:
        preview_lit(sys.argv[-1], target=(0, 0, 1.69), distance=0.75, height=0.02, angles=(0, 40, 90), size=(640, 640), look=look, lens=60,
                    ground=False)
    else:
        preview_lit(sys.argv[-1], target=(0, 0, 0.92), distance=4.6, height=0.25, angles=(0, 40, 180, 90), size=(520, 860), look=look, lens=60)
