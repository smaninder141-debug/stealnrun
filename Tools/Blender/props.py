"""Hand-held and carried things (GDD §4.2, §8): the five guns and the duffel bag. Each gun fits its WeaponDef's model size
(width, height, length), is centred on its bounds and points its muzzle along -Y (forward in Unity). Slots: Metal, then
Accent (tinted per weapon by the game, so each gun keeps its colour). The bag sits on its base (origin at the bottom
centre), 0.5 x 0.32 x 0.7 m, long along Y; slots Canvas (tinted by the game), Strap. Original designs, made from code."""
import sys, os, bmesh, math
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
objs = []


def gun(name, length, height, width, parts):
    """parts: (kind, centre (x, along, z), size (x, along, z), material) in a frame where 'along' runs muzzle-forward
    from the back of the gun (0) to the muzzle (length); converted to Blender (forward = -Y) and centred."""
    bm = bmesh.new()
    # Metal parts first: Unity orders a mesh's material slots by the first face that uses each.
    for kind, (x, a, z), (sx, sa, sz), mat in sorted(parts, key=lambda p: p[3]):
        c = (x, -(a - length / 2), z - height / 2)
        if kind == "box":
            box(bm, c, (sx, sa, sz), mat=mat, bevel=min(sx, sa, sz) * 0.18)
        else:  # barrel along the gun
            tube(bm, (c[0], c[1] + sa / 2, c[2]), (c[0], c[1] - sa / 2, c[2]), sx / 2, sx / 2, segments=10, mat=mat)
    o = finish(mesh_object(name, bm), ["Metal", "Accent"])
    recalc_normals(o)
    objs.append(o)


# Pistol 0.05 x 0.14 x 0.22: slide, frame, angled grip, trigger guard.
gun("Pistol", 0.22, 0.14, 0.05, [
    ("box", (0, 0.11, 0.115), (0.034, 0.22, 0.045), 0),
    ("box", (0, 0.12, 0.08), (0.03, 0.17, 0.03), 1),
    ("box", (0, 0.04, 0.04), (0.032, 0.05, 0.085), 1),
    ("box", (0, 0.085, 0.055), (0.012, 0.04, 0.005), 0),
])
# SMG 0.06 x 0.2 x 0.42: receiver, barrel shroud, magazine, grip, stubby stock.
gun("SMG", 0.42, 0.2, 0.06, [
    ("box", (0, 0.22, 0.14), (0.05, 0.22, 0.06), 0),
    ("tube", (0, 0.37, 0.15), (0.03, 0.10, 0.03), 0),
    ("box", (0, 0.24, 0.06), (0.028, 0.04, 0.12), 0),
    ("box", (0, 0.15, 0.07), (0.035, 0.04, 0.09), 1),
    ("box", (0, 0.05, 0.135), (0.03, 0.10, 0.04), 1),
])
# Shotgun 0.07 x 0.12 x 0.8: long barrel over a tube magazine, pump, receiver, wooden-style stock.
gun("Shotgun", 0.8, 0.12, 0.07, [
    ("tube", (0, 0.58, 0.095), (0.028, 0.44, 0.028), 0),
    ("tube", (0, 0.55, 0.065), (0.024, 0.36, 0.024), 0),
    ("box", (0, 0.5, 0.065), (0.045, 0.14, 0.04), 1),
    ("box", (0, 0.3, 0.085), (0.05, 0.14, 0.06), 0),
    ("box", (0, 0.12, 0.06), (0.045, 0.24, 0.07), 1),
])
# Rifle 0.06 x 0.16 x 0.9: barrel, handguard, receiver with a carry rail, curved-ish magazine, grip, stock.
gun("Rifle", 0.9, 0.16, 0.06, [
    ("tube", (0, 0.8, 0.12), (0.018, 0.2, 0.018), 0),
    ("box", (0, 0.6, 0.12), (0.048, 0.24, 0.05), 1),
    ("box", (0, 0.38, 0.12), (0.05, 0.22, 0.06), 0),
    ("box", (0, 0.38, 0.157), (0.02, 0.16, 0.014), 0),
    ("box", (0, 0.43, 0.05), (0.03, 0.05, 0.1), 0),
    ("box", (0, 0.3, 0.06), (0.035, 0.04, 0.08), 1),
    ("box", (0, 0.13, 0.11), (0.045, 0.26, 0.07), 1),
])
# Taser 0.06 x 0.13 x 0.18: a chunky body with a wide cartridge front, grip.
gun("Taser", 0.18, 0.13, 0.06, [
    ("box", (0, 0.1, 0.1), (0.05, 0.16, 0.055), 1),
    ("box", (0, 0.17, 0.1), (0.056, 0.03, 0.06), 0),
    ("box", (0, 0.04, 0.04), (0.04, 0.05, 0.08), 1),
])

# Duffel bag: a rounded body along Y, flat-ish base, two handles, an end pocket.
bm = bmesh.new()
L, W, H = 0.7, 0.5, 0.32
def bag_ring(y, rx, rz, grow=1.0):
    loop = []
    for i in range(14):
        t = 2 * math.pi * i / 14
        z = max(math.sin(t) * rz, -rz * 0.8)  # a flat base
        loop.append((math.cos(t) * rx * grow, y, H / 2 + z * grow))
    return loop


def bag_size(u):
    e = 1.0 - (2 * u - 1) ** 6        # ends gathered in
    return W / 2 * (0.75 + 0.25 * e), H / 2 * (0.7 + 0.3 * e)


def band(bm, loops, mat):
    vs = [[bm.verts.new(p) for p in loop] for loop in loops]
    for a, c in zip(vs, vs[1:]):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], c[j], c[i])).material_index = mat
    return vs


body = band(bm, [bag_ring(-L / 2 + L * k / 8, *bag_size(k / 8)) for k in range(9)], 0)
bm.faces.new(list(reversed(body[0])))
bm.faces.new(body[-1])
for y in (-0.2, 0.2):  # straps hugging the body
    u = (y + L / 2) / L
    rx, rz = bag_size(u)
    band(bm, [bag_ring(y - 0.022, rx, rz, 1.035), bag_ring(y + 0.022, rx, rz, 1.035)], 1)
for sx in (-0.07, 0.07):  # handles: arcs over the top
    pts = [(sx, -0.17 + 0.34 * k / 6, H + 0.005 + math.sin(math.pi * k / 6) * 0.08) for k in range(7)]
    for p0, p1 in zip(pts, pts[1:]):
        tube(bm, p0, p1, 0.012, 0.012, segments=6, mat=1)
zmin = min(v.co.z for v in bm.verts)
for v in bm.verts:
    v.co.z -= zmin
bag = finish(mesh_object("LootBag", bm), ["Canvas", "Strap"])
recalc_normals(bag)
objs.append(bag)

export("Props", objs)
if "--preview" in sys.argv:
    import bpy
    x = 0
    for o in objs:
        o.location.x = x
        o.scale = (3, 3, 3) if o.name != "LootBag" else (1, 1, 1)
        x += 0.9
    preview(sys.argv[-1], distance=4.5, height=1.2, target=(x / 2 - 0.45, 0, 0.15), angles=(-60,), size=(1400, 600))
