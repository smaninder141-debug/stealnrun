"""The beauty corner (ROADMAP M25.2, GDD §14.14): one Downtown crossing built to the full target — the Brightwater
Savings bank front, the buildings across from it, the street and its furniture. Everything is solid geometry mapped
at real size (1 UV unit = 1 m), so the surfaces of Tools/Textures tile on it. Output: Art/Models/Corner.fbx.

Layout (Blender: Z up, metres). The crossing is at the origin: one street runs along X, one along Y, each 10 m wide
with 4 m pavements. The bank stands on the +X +Y block and faces -Y. Objects: Street, Bank, Bank_Glass, Bank_Interior,
Block_<n> / Block_<n>_Glass, and one each of the furniture pieces (LampPost, Signal, Hydrant, Bench, Bin, Bollard,
StreetSign, Tree / Tree_Leaves, Planter), which the scene script places. Material slots are named for the surface
they take (Asphalt, Concrete, Granite, Limestone, LimestonePlain, Brick, Plaster, Bronze, PaintDark, Glass, ...).
Original design, made from code; the lettering uses Blender's built-in font.
Run headless: blender --background --factory-startup --python Tools/Blender/corner.py [-- --preview out.png]"""
import sys, os, bmesh, math, random
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
random.seed(11)
OBJS = []
ROAD, WALK, KERB = 5.0, 4.0, 0.15          # half the road's width, the pavement's width, the kerb's height
LINE = ROAD + WALK                           # where the buildings start
FAR = 64.0                                   # how far the streets are built out from the crossing


# ------------------------------------------------------------------------------------------------ building blocks

class Frame:
    """A wall's own axes: s runs along it, o out of it (toward the viewer), z up."""
    def __init__(self, origin, u, n):
        self.p = Vector((origin[0], origin[1], 0.0))
        self.u = Vector((u[0], u[1], 0.0))
        self.n = Vector((n[0], n[1], 0.0))

    def w(self, s, o, z):
        return self.p + self.u * s + self.n * o + Vector((0, 0, z))


WORLD = Frame((0, 0), (1, 0), (0, -1))       # s = x, o = -y: for pieces described from the front


def fbox(bm, f, s0, s1, o0, o1, z0, z1, mat=0):
    """A box in a wall's frame."""
    c = [bm.verts.new(f.w(s, o, z)) for s in (s0, s1) for o in (o0, o1) for z in (z0, z1)]
    # index = 4*si + 2*oi + zi
    for q in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        bm.faces.new([c[i] for i in q]).material_index = mat


def fprism(bm, f, s0, s1, outline, mat=0):
    """A shape drawn in (o, z) and pushed along the wall from s0 to s1: awnings, sills with a slope, brackets."""
    a = [bm.verts.new(f.w(s0, o, z)) for (o, z) in outline]
    b = [bm.verts.new(f.w(s1, o, z)) for (o, z) in outline]
    _close(bm, a, b, mat)


def fslab(bm, f, outline, o0, o1, mat=0):
    """A shape drawn in (s, z) on the wall and given a thickness from o0 to o1: gables, arches, plaques."""
    a = [bm.verts.new(f.w(s, o0, z)) for (s, z) in outline]
    b = [bm.verts.new(f.w(s, o1, z)) for (s, z) in outline]
    _close(bm, a, b, mat)


def prism(bm, points, z0, z1, mat=0):
    """A flat outline (x, y) given height."""
    a = [bm.verts.new((x, y, z0)) for (x, y) in points]
    b = [bm.verts.new((x, y, z1)) for (x, y) in points]
    _close(bm, a, b, mat)


def _close(bm, a, b, mat):
    n = len(a)
    faces = [bm.faces.new(a), bm.faces.new(list(reversed(b)))]
    for i in range(n):
        j = (i + 1) % n
        faces.append(bm.faces.new((a[i], b[i], b[j], a[j])))
    for face in faces:
        face.material_index = mat


def lathe(bm, centre, profile, segments=24, mat=0):
    """A turned shape about a vertical axis: profile is [(radius, z)] from the bottom up; both ends are capped."""
    rings = [[bm.verts.new((centre[0] + math.cos(2 * math.pi * i / segments) * r, centre[1] + math.sin(2 * math.pi * i / segments) * r, z))
              for i in range(segments)] for (r, z) in profile]
    faces = []
    for a, b in zip(rings, rings[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    faces.append(bm.faces.new(list(reversed(rings[0]))))
    faces.append(bm.faces.new(rings[-1]))
    for face in faces:
        face.material_index = mat


def sweep(bm, path, profile, away_from, mat=0):
    """A moulding: the outline `profile` [(o, z)] carried along a flat path [(x, y)], mitred at the corners.
    o grows on the side of the path that faces away from the point `away_from`."""
    n = len(path)
    rings = []
    for k, (x, y) in enumerate(path):
        def normal(a, b):
            d = Vector((b[0] - a[0], b[1] - a[1], 0)).normalized()
            m = Vector((d.y, -d.x, 0))
            mid = Vector(((a[0] + b[0]) / 2 - away_from[0], (a[1] + b[1]) / 2 - away_from[1], 0))
            return m if m.dot(mid) > 0 else -m
        n0 = normal(path[k - 1], path[k]) if k > 0 else None
        n1 = normal(path[k], path[k + 1]) if k < n - 1 else None
        if n0 is None:
            m = n1
        elif n1 is None:
            m = n0
        else:
            m = (n0 + n1).normalized()
            m = m / max(0.3, m.dot(n0))
        rings.append([bm.verts.new((x + m.x * o, y + m.y * o, z)) for (o, z) in profile])
    faces = []
    c = len(profile)
    for a, b in zip(rings, rings[1:]):
        for i in range(c):
            j = (i + 1) % c
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    faces.append(bm.faces.new(list(reversed(rings[0]))))
    faces.append(bm.faces.new(rings[-1]))
    for face in faces:
        face.material_index = mat


def text(bm, f, s, z, o, string, size, depth, mat=0, spacing=1.0):
    """Raised lettering on a wall, centred on (s, z), standing `o` off it."""
    curve = bpy.data.curves.new("Text", 'FONT')
    curve.body = string
    curve.size = size
    curve.extrude = depth * 0.5
    curve.align_x = 'CENTER'
    curve.align_y = 'CENTER'
    curve.space_character = spacing
    obj = bpy.data.objects.new("Text", curve)
    bpy.context.scene.collection.objects.link(obj)
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(deps))
    right = (-f.n).cross(Vector((0, 0, 1)))
    m = Matrix((right, Vector((0, 0, 1)), f.n)).transposed().to_4x4()
    m.translation = f.w(s, o + depth * 0.5, z)
    me.transform(m)
    before = len(bm.faces)
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    for i in range(before, len(bm.faces)):
        bm.faces[i].material_index = mat
    bpy.data.objects.remove(obj)
    bpy.data.curves.remove(curve)
    bpy.data.meshes.remove(me)


def make(bm, name, mats, soften=0.0, angle=35.0, recalc=True, into=None, uv=True):
    o = finish(mesh_object(name, bm), mats, smooth=False)
    if recalc:
        recalc_normals(o)
    sharpen(o, angle)
    if soften > 0:
        soften_edges(o, soften)
    if uv:
        uv_box(o, 1.0)
    (OBJS if into is None else into).append(o)
    return o


def arc(cx, cy, r, a0, a1, steps=8):
    return [(cx + math.cos(math.radians(a0 + (a1 - a0) * k / steps)) * r, cy + math.sin(math.radians(a0 + (a1 - a0) * k / steps)) * r)
            for k in range(steps + 1)]


# ------------------------------------------------------------------------------------------------ the street

def street():
    mats = ["Asphalt", "Concrete", "Granite"]
    bm = bmesh.new()
    fbox(bm, WORLD, -FAR, FAR, -FAR, FAR, -0.5, 0.0, 0)
    R = 3.0
    for sx in (1, -1):
        for sy in (1, -1):
            # The block's pavement: a square with its street corner rounded off.
            corner = [(sx * (ROAD + R - math.cos(t) * R), sy * (ROAD + R - math.sin(t) * R)) for t in [math.radians(a) for a in range(0, 91, 10)]]
            edge = [(sx * FAR, sy * ROAD)] + [(sx * (ROAD + R), sy * ROAD)] + corner[-2:0:-1] + [(sx * ROAD, sy * (ROAD + R)), (sx * ROAD, sy * FAR)]
            prism(bm, edge + [(sx * FAR, sy * FAR)], -0.2, KERB, 1)
            sweep(bm, edge, [(-0.18, -0.3), (-0.18, KERB + 0.005), (-0.035, KERB + 0.005), (0.0, KERB - 0.03), (0.0, -0.3)],
                  (sx * 40, sy * 40), 2)
    make(bm, "Street", mats, angle=50)


# ------------------------------------------------------------------------------------------------ the bank

BX0, BX1 = LINE, LINE + 24.0                 # the bank's plot along X
CX = (BX0 + BX1) / 2
YP, YC, YW, YB = 11.5, 12.3, 15.5, 30.0      # podium front, column line, front wall, back wall
ZP = KERB + 1.2                              # podium top
COL_H, COL_R = 8.0, 0.5
ZE = ZP + COL_H                              # underside of the entablature
ARCH, FRIEZE, CORN = 0.75, 0.75, 0.6
ZT = ZE + ARCH + FRIEZE + CORN               # top of the cornice
COLS = [CX + d for d in (-7.5, -4.5, -1.5, 1.5, 4.5, 7.5)]
LIME, PLAIN, BRONZE, DARK, ROOM, LIT, LAMP = 0, 1, 2, 3, 4, 5, 6
BANK_MATS = ["Limestone", "LimestonePlain", "Bronze", "PaintDark", "Interior", "InteriorLight", "LampGlass"]


def column(bm, x, y, z0, height, r):
    """A fluted column with a turned base and a plain capital under a square slab."""
    base, cap = 0.42 * r * 2, 0.5 * r * 2
    fbox(bm, WORLD, x - r * 1.42, x + r * 1.42, -y - r * 1.42, -y + r * 1.42, z0, z0 + base * 0.34, PLAIN)
    lathe(bm, (x, y), [(r * 1.34, z0 + base * 0.34), (r * 1.38, z0 + base * 0.44), (r * 1.34, z0 + base * 0.56), (r * 1.16, z0 + base * 0.62),
                       (r * 1.14, z0 + base * 0.72), (r * 1.24, z0 + base * 0.80), (r * 1.24, z0 + base * 0.90), (r * 1.06, z0 + base)], 28, PLAIN)
    flutes, per = 20, 6
    zs = [z0 + base + (height - base - cap) * k / 8 for k in range(9)]
    rings = []
    for k, z in enumerate(zs):
        t = k / 8.0
        rad = r * (1.0 - 0.15 * t ** 1.7)                       # entasis: the shaft swells and tapers
        ring = []
        for i in range(flutes * per):
            a = 2 * math.pi * i / (flutes * per)
            u = (i % per) / per
            dip = math.sin(math.pi * (u - 0.1) / 0.8) if 0.1 < u < 0.9 else 0.0
            if k in (0, 8):
                dip = 0.0                                       # the flutes die out at the ends
            rr = rad * (1.0 - 0.055 * dip)
            ring.append(bm.verts.new((x + math.cos(a) * rr, y + math.sin(a) * rr, z)))
        rings.append(ring)
    n = flutes * per
    faces = []
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    faces.append(bm.faces.new(list(reversed(rings[0]))))
    faces.append(bm.faces.new(rings[-1]))
    for face in faces:
        face.material_index = PLAIN
    zc = z0 + height - cap
    rt = r * 0.85
    lathe(bm, (x, y), [(rt, zc), (rt * 1.05, zc + cap * 0.08), (rt * 1.05, zc + cap * 0.16), (rt, zc + cap * 0.20), (rt, zc + cap * 0.34),
                       (rt * 1.12, zc + cap * 0.40), (rt * 1.38, zc + cap * 0.62), (rt * 1.42, zc + cap * 0.70)], 28, PLAIN)
    fbox(bm, WORLD, x - rt * 1.5, x + rt * 1.5, -y - rt * 1.5, -y + rt * 1.5, zc + cap * 0.70, z0 + height, PLAIN)


def entablature(bm, f, s0, s1, lettering=None, dentils=True):
    """Architrave, frieze and cornice along a wall, from the top of the columns up."""
    z = ZE
    fbox(bm, f, s0, s1, -0.3, 0.00, z, z + ARCH * 0.36, PLAIN)
    fbox(bm, f, s0, s1, -0.3, 0.04, z + ARCH * 0.36, z + ARCH * 0.72, PLAIN)
    fbox(bm, f, s0, s1, -0.3, 0.08, z + ARCH * 0.72, z + ARCH * 0.90, PLAIN)
    fbox(bm, f, s0, s1, -0.3, 0.14, z + ARCH * 0.90, z + ARCH, PLAIN)            # the fillet that closes the architrave
    z += ARCH
    fbox(bm, f, s0, s1, -0.3, 0.02, z, z + FRIEZE, PLAIN)
    if lettering:
        text(bm, f, (s0 + s1) / 2, z + FRIEZE * 0.5, 0.02, lettering, 0.44, 0.05, BRONZE, spacing=1.12)
    z += FRIEZE
    fbox(bm, f, s0, s1, -0.3, 0.10, z, z + 0.10, PLAIN)
    if dentils:
        k = int((s1 - s0) / 0.24)
        step = (s1 - s0) / k
        for i in range(k):
            a = s0 + i * step
            fbox(bm, f, a + step * 0.2, a + step * 0.8, 0.10, 0.24, z + 0.10, z + 0.25, PLAIN)
    fbox(bm, f, s0, s1, -0.3, 0.14, z + 0.10, z + 0.25, PLAIN)
    fbox(bm, f, s0 - 0.0, s1 + 0.0, -0.3, 0.50, z + 0.25, z + 0.42, PLAIN)       # the corona: the big overhang
    fbox(bm, f, s0, s1, -0.3, 0.56, z + 0.42, z + 0.50, PLAIN)
    fbox(bm, f, s0, s1, -0.3, 0.64, z + 0.50, z + CORN, PLAIN)


def bank_window(bm, glass, f, s, z0, w, h, panes=(2, 4)):
    """A tall bronze window in a stone surround, with a sill and a hood on brackets. The opening is in the wall already."""
    fr = 0.07
    for side in (-1, 1):                                                                       # the surround: two jambs and a head
        a, b = sorted((s + side * w / 2, s + side * (w / 2 + 0.22)))
        fbox(bm, f, a, b, -0.10, 0.10, z0 - 0.02, z0 + h, PLAIN)
    fbox(bm, f, s - w / 2 - 0.22, s + w / 2 + 0.22, -0.10, 0.10, z0 + h, z0 + h + 0.22, PLAIN)
    fbox(bm, f, s - w / 2 - 0.34, s + w / 2 + 0.34, 0.0, 0.26, z0 - 0.20, z0 - 0.02, PLAIN)        # sill
    fbox(bm, f, s - w / 2 - 0.26, s + w / 2 + 0.26, 0.0, 0.08, z0 - 0.62, z0 - 0.20, PLAIN)        # apron under the sill
    fbox(bm, f, s - w / 2 - 0.30, s + w / 2 + 0.30, 0.0, 0.16, z0 + h + 0.22, z0 + h + 0.36, PLAIN)
    fbox(bm, f, s - w / 2 - 0.44, s + w / 2 + 0.44, 0.0, 0.34, z0 + h + 0.36, z0 + h + 0.50, PLAIN)  # hood
    for side in (-1, 1):
        fprism(bm, f, s + side * (w / 2 + 0.30) - 0.07, s + side * (w / 2 + 0.30) + 0.07,
               [(0.0, z0 + h - 0.10), (0.10, z0 + h + 0.02), (0.28, z0 + h + 0.36), (0.0, z0 + h + 0.36)], PLAIN)   # bracket
    # The frame sits back in the opening.
    d0, d1 = -0.24, -0.16
    fbox(bm, f, s - w / 2, s - w / 2 + fr, d0, d1, z0, z0 + h, BRONZE)
    fbox(bm, f, s + w / 2 - fr, s + w / 2, d0, d1, z0, z0 + h, BRONZE)
    fbox(bm, f, s - w / 2, s + w / 2, d0, d1, z0, z0 + fr, BRONZE)
    fbox(bm, f, s - w / 2, s + w / 2, d0, d1, z0 + h - fr, z0 + h, BRONZE)
    nx, nz = panes
    for i in range(1, nx):
        x = s - w / 2 + w * i / nx
        fbox(bm, f, x - 0.025, x + 0.025, d0 + 0.01, d1 + 0.01, z0, z0 + h, BRONZE)
    for j in range(1, nz):
        z = z0 + h * j / nz
        fbox(bm, f, s - w / 2, s + w / 2, d0 + 0.01, d1 + 0.01, z - 0.025, z + 0.025, BRONZE)
    fbox(glass, f, s - w / 2 + fr * 0.5, s + w / 2 - fr * 0.5, -0.215, -0.205, z0 + fr * 0.5, z0 + h - fr * 0.5, 0)


def wall(bm, f, s0, s1, z0, z1, thick, openings, mat):
    """A wall with openings [(centre, width, bottom, top)] left in it; built of solid pieces."""
    cuts = sorted(openings)
    s = s0
    for (c, w, zb, zt) in cuts:
        fbox(bm, f, s, c - w / 2, -thick, 0.0, z0, z1, mat)
        if zb > z0:
            fbox(bm, f, c - w / 2, c + w / 2, -thick, 0.0, z0, zb, mat)
        if zt < z1:
            fbox(bm, f, c - w / 2, c + w / 2, -thick, 0.0, zt, z1, mat)
        s = c + w / 2
    fbox(bm, f, s, s1, -thick, 0.0, z0, z1, mat)


def pilaster(bm, f, s, z0, z1, w=0.9, out=0.14):
    fbox(bm, f, s - w / 2 - 0.08, s + w / 2 + 0.08, 0.0, out + 0.08, z0, z0 + 0.30, PLAIN)
    fbox(bm, f, s - w / 2 - 0.04, s + w / 2 + 0.04, 0.0, out + 0.04, z0 + 0.30, z0 + 0.44, PLAIN)
    fbox(bm, f, s - w / 2, s + w / 2, 0.0, out, z0 + 0.44, z1 - 0.40, PLAIN)
    fbox(bm, f, s - w / 2 - 0.04, s + w / 2 + 0.04, 0.0, out + 0.04, z1 - 0.40, z1 - 0.28, PLAIN)
    fbox(bm, f, s - w / 2 - 0.10, s + w / 2 + 0.10, 0.0, out + 0.10, z1 - 0.28, z1, PLAIN)


def lamp_standard(bm, x, y, z0):
    """A bronze lamp on a pedestal: a turned post and a glass globe."""
    lathe(bm, (x, y), [(0.20, z0), (0.22, z0 + 0.06), (0.16, z0 + 0.14), (0.09, z0 + 0.30), (0.07, z0 + 0.60), (0.085, z0 + 0.72),
                       (0.06, z0 + 0.82), (0.05, z0 + 1.70), (0.075, z0 + 1.78), (0.06, z0 + 1.86), (0.15, z0 + 1.96), (0.16, z0 + 2.02)], 16, BRONZE)
    lathe(bm, (x, y), [(0.10, z0 + 2.02), (0.20, z0 + 2.10), (0.25, z0 + 2.24), (0.24, z0 + 2.40), (0.17, z0 + 2.52), (0.06, z0 + 2.58)], 16, LAMP)
    lathe(bm, (x, y), [(0.07, z0 + 2.57), (0.09, z0 + 2.62), (0.03, z0 + 2.70), (0.015, z0 + 2.80)], 12, BRONZE)


def bank():
    bm = bmesh.new()
    glass = bmesh.new()
    front = Frame((BX0, YW), (1, 0), (0, -1))                    # the front wall, s from the west corner
    west = Frame((BX0, YB), (0, -1), (-1, 0))                    # the side on the cross street, s from the back
    east = Frame((BX1, YW), (0, 1), (1, 0))
    back = Frame((BX1, YB), (-1, 0), (0, 1))
    width, depth = BX1 - BX0, YB - YW

    base = bmesh.new()
    # Podium: a block of dressed stone the whole building stands on, paved on top.
    fbox(base, WORLD, BX0, BX1, -YB, -YP, KERB - 0.1, ZP - 0.08, LIME)
    fbox(base, WORLD, BX0 - 0.06, BX1 + 0.06, -YB, -YP + 0.06, ZP - 0.08, ZP, PLAIN)
    fbox(base, WORLD, BX0 - 0.05, BX1 + 0.05, -YP - 0.0, -YP + 0.05, KERB - 0.1, KERB + 0.22, PLAIN)   # base course
    # Steps across the portico, between two pedestals that carry the lamps.
    rise, tread, n = (ZP - KERB) / 7.0, 0.35, 7
    sx0, sx1 = CX - 7.0, CX + 7.0
    for j in range(1, n):
        fbox(base, WORLD, sx0, sx1, -YP, -(YP - (n - j) * tread), KERB - 0.1, KERB + j * rise, PLAIN)
    for side in (-1, 1):
        px = CX + side * 7.7
        fbox(base, WORLD, px - 0.7, px + 0.7, -YP - 0.5, -(YP - 2.25), KERB - 0.1, ZP + 0.35, LIME)
        fbox(base, WORLD, px - 0.78, px + 0.78, -YP - 0.58, -(YP - 2.33), ZP + 0.35, ZP + 0.50, PLAIN)
        lamp_standard(bm, px, YP - 1.3, ZP + 0.50)
        # The terrace parapet from the pedestal out to the corner, and back along the side.
        x_out = BX0 if side < 0 else BX1
        a, b = sorted((px + side * 0.7, x_out))
        fbox(base, WORLD, a, b, -YP - 0.34, -YP, ZP, ZP + 0.78, LIME)
        fbox(base, WORLD, a - 0.04, b + 0.04, -YP - 0.40, -YP + 0.06, ZP + 0.78, ZP + 0.90, PLAIN)
    for x in (BX0, BX1):
        s = 1 if x == BX0 else -1
        fbox(base, WORLD, min(x, x + s * 0.34), max(x, x + s * 0.34), -YW, -YP - 0.34, ZP, ZP + 0.78, LIME)
        fbox(base, WORLD, min(x - s * 0.06, x + s * 0.40), max(x - s * 0.06, x + s * 0.40), -YW, -YP - 0.34, ZP + 0.78, ZP + 0.90, PLAIN)

    # The portico: six columns, their entablature with the name on it, and the pediment.
    for x in COLS:
        column(bm, x, YC, ZP, COL_H, COL_R)
    px0, px1 = COLS[0] - 0.75, COLS[-1] + 0.75
    porch = Frame((px0, YC - 0.62), (1, 0), (0, -1))
    plen = px1 - px0
    entablature(bm, porch, 0.0, plen, "BRIGHTWATER  SAVINGS")
    for x, n_ in ((px0, (-1, 0)), (px1, (1, 0))):                # the portico's returns back to the wall
        side = Frame((x, YC - 0.62) if n_[0] < 0 else (x, YW), (0, 1) if n_[0] < 0 else (0, -1), n_)
        entablature(bm, side, 0.0, YW - (YC - 0.62))
    fbox(bm, WORLD, px0 + 0.3, px1 - 0.3, -YW, -(YC - 0.32), ZE + 0.05, ZE + 0.25, PLAIN)      # the porch ceiling
    for x in COLS[1:-1]:                                          # beams over the columns, back to the wall
        fbox(bm, WORLD, x - 0.35, x + 0.35, -YW, -(YC - 0.32), ZE - 0.02, ZE + 0.06, PLAIN)
    rise_p = 2.7
    mid = plen / 2
    ped = Frame((px0, YC - 0.62), (1, 0), (0, -1))
    fslab(bm, ped, [(-0.1, ZT), (plen + 0.1, ZT), (mid, ZT + rise_p)], -(YW - YC + 0.62), -0.05, PLAIN)      # the tympanum
    slope = math.atan2(rise_p, mid + 0.6)
    t = 0.42 / math.cos(slope)
    for a, b in (((-0.66, ZT), (mid, ZT + rise_p + 0.22)), ((plen + 0.66, ZT), (mid, ZT + rise_p + 0.22))):   # raking cornices
        fslab(bm, ped, [a, b, (b[0], b[1] + t), (a[0], a[1] + t)], -(YW - YC + 0.62), 0.64, PLAIN)
        fslab(bm, ped, [(a[0] * 0.985 + mid * 0.015, a[1] - 0.0), (b[0], b[1] - 0.16), b, a], -(YW - YC + 0.62), 0.30, PLAIN)
    # The emblem in the gable: a bronze disc with a sun over three waves (the bank's own mark).
    ey, ez = YC - 0.62 - 0.05, ZT + rise_p * 0.40
    tube(bm, (CX, ey, ez), (CX, ey - 0.06, ez), 0.86, 0.86, segments=40, mat=BRONZE)
    tube(bm, (CX, ey - 0.06, ez), (CX, ey - 0.10, ez), 0.86, 0.80, segments=40, mat=BRONZE)
    tube(bm, (CX, ey - 0.06, ez + 0.22), (CX, ey - 0.12, ez + 0.22), 0.26, 0.24, segments=24, mat=BRONZE)
    for k in range(3):
        fbox(bm, ped, mid - 0.56 + k * 0.05, mid + 0.56 - k * 0.05, 0.11, 0.15, ez - 0.20 - k * 0.15, ez - 0.13 - k * 0.15, BRONZE)

    # The front wall behind the columns: the doorway, two tall windows, and one more in each wing.
    wz0, wh = ZP + 1.25, 5.2
    wins = [CX - 10.25, CX - 6.0, CX + 6.0, CX + 10.25]
    door_w, door_h = 2.7, 4.7
    openings = [(x - BX0, 1.7, wz0, wz0 + wh) for x in wins] + [(CX - BX0, door_w, ZP, ZP + door_h)]
    wall(bm, front, 0.0, width, ZP, ZE + 0.02, 0.45, openings, LIME)
    for x in wins:
        bank_window(bm, glass, front, x - BX0, wz0, 1.7, wh)
    for x in COLS:                                                # a pilaster on the wall behind every column
        pilaster(bm, front, x - BX0, ZP, ZE)
    for s in (0.5, width - 0.5):
        pilaster(bm, front, s, ZP, ZE, w=1.0)
    # Wings: the entablature carries on along the wall either side of the portico.
    entablature(bm, front, 0.0, px0 - BX0 - 0.0)
    entablature(bm, front, px1 - BX0, width)
    # The doorway: a stone frame with its own hood, bronze doors with glass above.
    c = CX - BX0
    for side in (-1, 1):
        a, b = sorted((c + side * door_w / 2, c + side * (door_w / 2 + 0.34)))
        fbox(bm, front, a, b, -0.12, 0.14, ZP, ZP + door_h, PLAIN)
    fbox(bm, front, c - door_w / 2 - 0.34, c + door_w / 2 + 0.34, -0.12, 0.14, ZP + door_h, ZP + door_h + 0.30, PLAIN)
    fbox(bm, front, c - door_w / 2 - 0.50, c + door_w / 2 + 0.50, 0.0, 0.22, ZP + door_h + 0.30, ZP + door_h + 0.50, PLAIN)
    fbox(bm, front, c - door_w / 2 - 0.66, c + door_w / 2 + 0.66, 0.0, 0.46, ZP + door_h + 0.50, ZP + door_h + 0.68, PLAIN)
    fslab(bm, front, [(c - door_w / 2 - 0.66, ZP + door_h + 0.68), (c + door_w / 2 + 0.66, ZP + door_h + 0.68), (c, ZP + door_h + 1.30)], 0.0, 0.40, PLAIN)
    for side in (-1, 1):
        fprism(bm, front, c + side * (door_w / 2 + 0.42) - 0.09, c + side * (door_w / 2 + 0.42) + 0.09,
               [(0.0, ZP + door_h - 0.25), (0.14, ZP + door_h - 0.05), (0.40, ZP + door_h + 0.50), (0.0, ZP + door_h + 0.50)], PLAIN)
    d0, d1 = -0.30, -0.20
    leaf_h = 3.3
    fbox(bm, front, c - door_w / 2, c + door_w / 2, d0, d1 + 0.02, ZP + leaf_h, ZP + leaf_h + 0.14, BRONZE)        # transom bar
    for a, b in ((c - door_w / 2, c - door_w / 2 + 0.09), (c + door_w / 2 - 0.09, c + door_w / 2)):
        fbox(bm, front, a, b, d0, d1 + 0.02, ZP, ZP + door_h, BRONZE)
    fbox(bm, front, c - door_w / 2, c + door_w / 2, d0, d1 + 0.02, ZP + door_h - 0.09, ZP + door_h, BRONZE)
    for i in range(1, 4):                                         # the fanlight's bars
        x = c - door_w / 2 + door_w * i / 4
        fbox(bm, front, x - 0.02, x + 0.02, d0 + 0.02, d1, ZP + leaf_h + 0.14, ZP + door_h - 0.09, BRONZE)
    fbox(glass, front, c - door_w / 2 + 0.05, c + door_w / 2 - 0.05, -0.255, -0.245, ZP + leaf_h + 0.10, ZP + door_h - 0.05, 0)
    for side in (-1, 1):                                          # two leaves, each a frame with panels and a glazed top
        a, b = sorted((c + side * 0.01, c + side * (door_w / 2 - 0.09)))
        fbox(bm, front, a, b, d0, d1 - 0.02, ZP + 0.02, ZP + leaf_h, BRONZE)
        for (zb, zt) in ((0.20, 0.95), (1.10, 1.75)):
            fbox(bm, front, a + 0.14, b - 0.14, d1 - 0.02, d1 + 0.015, ZP + zb, ZP + zt, BRONZE)
            fbox(bm, front, a + 0.22, b - 0.22, d1 + 0.015, d1 + 0.035, ZP + zb + 0.08, ZP + zt - 0.08, BRONZE)
        fbox(bm, front, a + 0.14, b - 0.14, d1 - 0.02, d1 + 0.012, ZP + 1.92, ZP + leaf_h - 0.14, DARK)                # the glazed top, behind a grille
        for k in range(1, 5):
            x = a + 0.14 + (b - a - 0.28) * k / 5
            fbox(bm, front, x - 0.012, x + 0.012, d1 + 0.012, d1 + 0.03, ZP + 1.92, ZP + leaf_h - 0.14, BRONZE)
        hx = c + side * 0.16
        tube(bm, front.w(hx, d1 + 0.09, ZP + 1.0), front.w(hx, d1 + 0.09, ZP + 1.62), 0.022, 0.022, segments=10, mat=BRONZE)
        for hz in (1.06, 1.56):
            tube(bm, front.w(hx, d1 - 0.02, ZP + hz), front.w(hx, d1 + 0.09, ZP + hz), 0.016, 0.016, segments=8, mat=BRONZE)
    for side in (-1, 1):                                          # a bronze lantern on the wall either side of the door
        lx = c + side * 3.0
        fbox(bm, front, lx - 0.07, lx + 0.07, 0.14, 0.30, ZP + 3.15, ZP + 3.22, BRONZE)
        lathe(bm, (front.w(lx, 0.36, 0).x, front.w(lx, 0.36, 0).y), [(0.02, ZP + 2.55), (0.10, ZP + 2.62), (0.13, ZP + 2.70)], 10, BRONZE)
        lathe(bm, (front.w(lx, 0.36, 0).x, front.w(lx, 0.36, 0).y), [(0.11, ZP + 2.70), (0.14, ZP + 2.86), (0.13, ZP + 3.06), (0.09, ZP + 3.12)], 10, LAMP)
        lathe(bm, (front.w(lx, 0.36, 0).x, front.w(lx, 0.36, 0).y), [(0.15, ZP + 3.12), (0.10, ZP + 3.20), (0.02, ZP + 3.30)], 10, BRONZE)
        fbox(bm, front, lx - 0.28, lx + 0.28, 0.0, 0.03, ZP + 1.30, ZP + 1.95, BRONZE)            # a plaque under it

    # The sides on the cross street and the far side: windows between pilasters, the entablature all round.
    for f in (west, east):
        bays = [depth * (k + 0.5) / 4 for k in range(4)]
        wall(bm, f, 0.0, depth, ZP, ZE + 0.02, 0.45, [(s, 1.7, wz0, wz0 + wh) for s in bays], LIME)
        for s in bays:
            bank_window(bm, glass, f, s, wz0, 1.7, wh)
        for k in range(5):
            pilaster(bm, f, min(depth - 0.5, max(0.5, depth * k / 4)), ZP, ZE, w=1.0)
        entablature(bm, f, 0.0, depth)
    wall(bm, back, 0.0, width, ZP, ZE + 0.02, 0.45, [], LIME)
    entablature(bm, back, 0.0, width, dentils=False)
    # The attic: a plain parapet above the cornice, set back, with a coping. The roof is a flat slab behind it.
    for f, length in ((front, width), (west, depth), (east, depth), (back, width)):
        fbox(bm, f, 0.0, length, -0.5, -0.10, ZT, ZT + 1.25, LIME)
        fbox(bm, f, -0.0, length + 0.0, -0.56, -0.04, ZT + 1.25, ZT + 1.40, PLAIN)
    fbox(bm, WORLD, BX0 + 0.4, BX1 - 0.4, -YB + 0.4, -YW - 0.4, ZT - 0.2, ZT + 0.3, DARK)
    make(bm, "Bank", BANK_MATS, angle=40)
    make(base, "Bank_Base", BANK_MATS, soften=0.012, angle=40)

    make(glass, "Bank_Glass", ["Glass"], angle=40)

    # What shows through the glass: a banking hall with a floor, a far wall, a counter and lit panels overhead.
    room = bmesh.new()
    fbox(room, WORLD, BX0 + 0.5, BX1 - 0.5, -YB + 0.5, -YW - 0.46, ZP - 0.06, ZP, 0)
    fbox(room, WORLD, BX0 + 0.5, BX1 - 0.5, -YB + 0.5, -YB + 0.6, ZP, ZE, 1)
    fbox(room, WORLD, BX0 + 0.5, BX1 - 0.5, -YB + 0.5, -YW - 0.46, ZE - 0.3, ZE - 0.2, 1)
    fbox(room, WORLD, BX0 + 3.0, BX1 - 3.0, -YW - 8.6, -YW - 7.8, ZP, ZP + 1.15, 2)                # the counter
    fbox(room, WORLD, BX0 + 2.9, BX1 - 2.9, -YW - 8.7, -YW - 7.7, ZP + 1.15, ZP + 1.20, 3)
    for k in range(5):
        x = BX0 + 3.0 + (width - 6.0) * (k + 0.5) / 5
        fbox(room, WORLD, x - 1.2, x + 1.2, -YW - 6.5, -YW - 2.0, ZE - 0.34, ZE - 0.30, 4)
        fbox(room, WORLD, x - 0.3, x + 0.3, -YW - 12.0, -YW - 11.4, ZP, ZE - 0.3, 1)            # piers down the hall
    make(room, "Bank_Interior", ["InteriorFloor", "Interior", "Wood", "Bronze", "InteriorLight"], angle=40)


# ------------------------------------------------------------------------------------------------ the neighbours

WALL, TRIM, BASE, FDARK, FLIGHT, SHOP, AWN, LETTER, ROOF = 0, 1, 2, 3, 4, 5, 8, 10, 11
BLOCK_MATS = ["LimestonePlain", "Granite", "PaintDark", "PaintLight", "Shop1", "Shop2", "Shop3", "Awning1", "Awning2", "SignLetter", "Roof"]
ROOM_MATS = ["ShopFloor", "ShopInterior", "InteriorLight", "Shop1", "Shop2", "Shop3", "Blind", "RoomDark", "WindowLit"]
R_FLOOR, R_WALL, R_GLOW, R_GOODS, R_BLIND, R_DARK, R_LIT = 0, 1, 2, 3, 6, 7, 8
SHOP_NAMES = ["HARBOR BOOKS", "LUNA CAFE", "FINCH & PARKER", "CORNER DELI", "BLOOM FLORIST", "COPPER KETTLE", "NORTHSIDE HARDWARE",
              "RED DOOR RECORDS", "PINE PHARMACY", "GOLDEN NOODLE", "TIDEWATER BAKERY", "ATLAS TRAVEL", "MIDTOWN SHOES", "THE DAILY GRIND",
              "BAY CAMERA", "SUNRISE LAUNDRY", "OAK & IRON", "PAPER LANTERN", "QUICK KEYS", "BLUE HERON GRILL"]
SHOPS = [0]
GLASS = bmesh.new()       # all the neighbours' panes, and what shows behind them
ROOMS = bmesh.new()


def sash_window(bm, f, s, z0, w, h, frame):
    fbox(bm, f, s - w / 2 - 0.10, s + w / 2 + 0.10, -0.05, 0.13, z0 - 0.13, z0, TRIM)                 # sill
    fbox(bm, f, s - w / 2 - 0.16, s + w / 2 + 0.16, -0.05, 0.05, z0 + h, z0 + h + 0.28, TRIM)         # lintel
    fbox(bm, f, s - 0.10, s + 0.10, -0.05, 0.085, z0 + h, z0 + h + 0.32, TRIM)                        # keystone
    d0, d1, fr = -0.21, -0.14, 0.055
    fbox(bm, f, s - w / 2, s - w / 2 + fr, d0, d1, z0, z0 + h, frame)
    fbox(bm, f, s + w / 2 - fr, s + w / 2, d0, d1, z0, z0 + h, frame)
    fbox(bm, f, s - w / 2, s + w / 2, d0, d1, z0, z0 + fr, frame)
    fbox(bm, f, s - w / 2, s + w / 2, d0, d1, z0 + h - fr, z0 + h, frame)
    fbox(bm, f, s - w / 2, s + w / 2, d0 + 0.015, d1 + 0.015, z0 + h * 0.5 - 0.025, z0 + h * 0.5 + 0.025, frame)   # where the sashes meet
    fbox(bm, f, s - 0.015, s + 0.015, d0 + 0.01, d1, z0 + h * 0.5, z0 + h, frame)
    fbox(GLASS, f, s - w / 2 + fr * 0.5, s + w / 2 - fr * 0.5, -0.180, -0.172, z0 + fr * 0.5, z0 + h - fr * 0.5, 0)
    drop = random.choice((0.0, 0.15, 0.3, 0.3, 0.5, 0.8)) * h
    if drop > 0:
        fbox(ROOMS, f, s - w / 2, s + w / 2, -0.30, -0.28, z0 + h - drop, z0 + h, R_BLIND)
    fbox(ROOMS, f, s - w / 2, s + w / 2, -0.37, -0.35, z0, z0 + h, R_LIT if random.random() < 0.3 else R_DARK)


def shop(bm, f, i, span, bw, zt, ground):
    """A shop front across `span` bays: a painted timber front, glass, a door, a name board, maybe an awning, a room behind."""
    k = SHOPS[0]
    SHOPS[0] += 1
    paint = SHOP + k % 3
    a, b = i * bw, (i + span) * bw
    fbox(bm, f, a + 0.32, b - 0.32, 0.0, 0.06, zt + 0.08, ground - 0.12, paint)
    fbox(bm, f, a + 0.28, b - 0.28, 0.0, 0.10, zt + 0.03, zt + 0.08, paint)
    text(bm, f, (a + b) / 2, (zt + 0.08 + ground - 0.12) / 2, 0.06, SHOP_NAMES[k % len(SHOP_NAMES)], 0.30, 0.025, LETTER, 1.08)
    door = i + random.randrange(span)
    d0, d1 = -0.27, -0.20
    for j in range(i, i + span):
        sa, sb = j * bw + 0.28, (j + 1) * bw - 0.28
        mid = (sa + sb) / 2
        fbox(bm, f, sa, sb, d0, d1, zt - 0.07, zt, paint)
        fbox(bm, f, sa, sa + 0.06, d0, d1, 0, zt, paint)
        fbox(bm, f, sb - 0.06, sb, d0, d1, 0, zt, paint)
        fbox(bm, f, sa, sb, d0, d1, zt - 0.68, zt - 0.62, paint)                                   # transom
        if j == door:
            for x in (mid - 0.52, mid + 0.46):
                fbox(bm, f, x, x + 0.06, d0, d1, 0, zt - 0.62, paint)
            fbox(bm, f, mid - 0.46, mid + 0.46, d0 + 0.01, d1 - 0.01, 0.02, 0.28, paint)           # the leaf: kick rail, stiles, top rail
            fbox(bm, f, mid - 0.46, mid - 0.38, d0 + 0.01, d1 - 0.01, 0.28, zt - 0.64, paint)
            fbox(bm, f, mid + 0.38, mid + 0.46, d0 + 0.01, d1 - 0.01, 0.28, zt - 0.64, paint)
            fbox(bm, f, mid - 0.46, mid + 0.46, d0 + 0.01, d1 - 0.01, zt - 0.74, zt - 0.64, paint)
            tube(bm, f.w(mid + 0.31, d1 + 0.05, 0.95), f.w(mid + 0.31, d1 + 0.05, 1.35), 0.014, 0.014, segments=8, mat=FDARK)
            for z in (0.98, 1.32):
                tube(bm, f.w(mid + 0.31, d1 - 0.02, z), f.w(mid + 0.31, d1 + 0.05, z), 0.010, 0.010, segments=6, mat=FDARK)
            for (x0, x1) in ((sa + 0.06, mid - 0.52), (mid + 0.52, sb - 0.06)):
                fbox(bm, f, x0, x1, d0, d1 + 0.04, 0, 0.5, paint)
            fbox(GLASS, f, sa + 0.03, sb - 0.03, -0.239, -0.231, 0.05, zt - 0.03, 0)
        else:
            fbox(bm, f, sa + 0.06, sb - 0.06, d0 - 0.02, d1 + 0.05, 0, 0.5, paint)                 # stall riser and its sill
            fbox(bm, f, sa + 0.03, sb - 0.03, d0 - 0.03, d1 + 0.07, 0.5, 0.55, paint)
            fbox(bm, f, mid - 0.03, mid + 0.03, d0, d1, 0.55, zt - 0.62, paint)
            fbox(GLASS, f, sa + 0.03, sb - 0.03, -0.239, -0.231, 0.52, zt - 0.03, 0)
            fbox(ROOMS, f, mid - 0.9, mid + 0.9, -1.5, -0.7, 0, 0.75, R_GOODS + (k + j) % 3)       # a display behind the glass
    if random.random() < 0.55:
        fprism(bm, f, a + 0.12, b - 0.12, [(0.0, zt + 0.02), (1.35, zt - 0.50), (1.35, zt - 0.74), (1.31, zt - 0.74), (1.31, zt - 0.535),
                                           (0.0, zt - 0.03)], AWN + k % 2)
    D = 6.0
    fbox(ROOMS, f, a + 0.05, b - 0.05, -D, -0.36, 0.0, 0.03, R_FLOOR)
    fbox(ROOMS, f, a + 0.05, b - 0.05, -D - 0.1, -D, 0, zt, R_WALL)
    fbox(ROOMS, f, a + 0.05, b - 0.05, -D, -0.36, zt - 0.02, zt + 0.05, R_WALL)
    fbox(ROOMS, f, a, a + 0.1, -D, -0.36, 0, zt, R_WALL)
    fbox(ROOMS, f, b - 0.1, b, -D, -0.36, 0, zt, R_WALL)
    for t in (1, 2, 3):
        fbox(ROOMS, f, a + 0.6, b - 0.6, -D * t / 3.5 - 0.15, -D * t / 3.5 + 0.15, zt - 0.06, zt - 0.03, R_GLOW)
    fbox(ROOMS, f, a + 0.4, b - 0.4, -D, -D + 0.45, 0, 2.2, R_GOODS + k % 3)                      # shelves on the far wall
    fbox(ROOMS, f, a + 1.0, min(b - 0.5, a + 3.2), -3.4, -2.7, 0, 1.0, R_GOODS + (k + 1) % 3)     # the counter


def facade(bm, f, L, floors, ground, storey, top, ends, frame):
    """One street face: shops between stone piers, then floors of sash windows, then the cornice."""
    zt = ground - 0.75
    n = max(2, round(L / 3.4))
    bw = L / n
    for i in range(n + 1):
        s = i * bw
        a, b = max(0.0, s - 0.28), min(L, s + 0.28)
        fbox(bm, f, a, b, -0.35, 0.05, 0.0, zt, TRIM)
        fbox(bm, f, max(0, a - 0.04), min(L, b + 0.04), -0.35, 0.10, 0.0, 0.5, BASE)
        fbox(bm, f, max(0, a - 0.03), min(L, b + 0.03), -0.35, 0.09, zt - 0.22, zt - 0.08, TRIM)
    fbox(bm, f, 0, L, -0.35, 0.0, zt, ground, WALL)
    fbox(bm, f, 0, L, -0.35, 0.09, ground - 0.07, ground, TRIM)
    fbox(bm, f, 0, L, -0.35, 0.15, ground, ground + 0.20, TRIM)
    i = 0
    while i < n:
        span = min(n - i, random.choice((2, 2, 3)))
        if n - i - span == 1:
            span += 1
        shop(bm, f, i, span, bw, zt, ground)
        i += span
    m = max(2, round(L / 2.35))
    ww = L / m
    for k in range(floors):
        zf = ground + k * storey
        z0, h, w = zf + 0.95, 1.85, 1.15
        wall(bm, f, 0, L, zf, zf + storey, 0.35, [((j + 0.5) * ww, w, z0, z0 + h) for j in range(m)], WALL)
        fbox(bm, f, 0, L, -0.3, 0.04, zf + 0.72, zf + 0.82, TRIM)                                # a course under the sills
        for j in range(m):
            sash_window(bm, f, (j + 0.5) * ww, z0, w, h, frame)
    fbox(bm, f, 0, L, -0.35, 0.0, ground + floors * storey, top, WALL)
    for s in (0.0, L - 0.55):
        fbox(bm, f, s, s + 0.55, -0.3, 0.06, ground + 0.20, top - 0.55, TRIM)                    # stone strips up the corners

    def band(o, z0, z1):
        fbox(bm, f, -o if ends[0] else 0.0, L + o if ends[1] else L, -0.35, o, z0, z1, TRIM)
    band(0.10, top - 0.55, top - 0.40)
    k = int(L / 0.55)
    for i in range(k):
        s = (i + 0.5) * L / k
        fbox(bm, f, s - 0.09, s + 0.09, 0.10, 0.42, top - 0.40, top - 0.22, TRIM)
    band(0.50, top - 0.22, top - 0.06)
    band(0.58, top - 0.06, top + 0.04)


def building(name, x0, y0, x1, y1, floors, wall_mat, streets, ground=4.4, storey=3.3, frame=FLIGHT):
    bm = bmesh.new()
    top = ground + floors * storey + 0.75
    sides = {'S': (Frame((x0, y0), (1, 0), (0, -1)), x1 - x0, 'W', 'E'), 'E': (Frame((x1, y0), (0, 1), (1, 0)), y1 - y0, 'S', 'N'),
             'N': (Frame((x1, y1), (-1, 0), (0, 1)), x1 - x0, 'E', 'W'), 'W': (Frame((x0, y1), (0, -1), (-1, 0)), y1 - y0, 'N', 'S')}
    for key, (f, L, left, right) in sides.items():
        if key in streets:
            facade(bm, f, L, floors, ground, storey, top, (left in streets, right in streets), frame)
        else:
            fbox(bm, f, 0, L, -0.35, 0, 0, top, WALL)
        fbox(bm, f, 0, L, -0.35, 0, top, top + 0.9, WALL)
        fbox(bm, f, 0, L, -0.42, 0.06, top + 0.9, top + 1.0, TRIM)
    fbox(bm, WORLD, x0 + 0.3, x1 - 0.3, -y1 + 0.3, -y0 - 0.3, top - 0.3, top + 0.1, ROOF)
    cx, cy = (x0 + x1) / 2 + random.uniform(-3, 3), (y0 + y1) / 2 + random.uniform(-3, 3)
    fbox(bm, WORLD, cx - 2.0, cx + 1.6, -cy - 1.5, -cy + 1.5, top, top + 2.6, WALL)              # the stair head
    fbox(bm, WORLD, cx - 2.15, cx + 1.75, -cy - 1.65, -cy + 1.65, top + 2.6, top + 2.72, TRIM)
    for d in ((4.0, 1.0), (-5.0, -2.5), (3.0, -4.0)):                                            # plant on the roof
        fbox(bm, WORLD, cx + d[0] - 0.7, cx + d[0] + 0.7, -cy - d[1] - 0.5, -cy - d[1] + 0.5, top + 0.1, top + 1.1, FDARK)
    make(bm, name, [wall_mat] + BLOCK_MATS, angle=40)


def blocks():
    E = BX1 + 0.2
    building("Block_East", E, LINE, E + 20, YB, 5, "Brick", "S")
    building("Block_North", BX0, YB + 0.2, BX1, YB + 20, 6, "Plaster", "W", frame=FDARK)
    building("Block_NW", -31, LINE, -LINE, 31, 6, "BrickDark", "SE", frame=FDARK)
    building("Block_SW", -29, -29, -LINE, -LINE, 4, "Plaster", "NE")
    building("Block_SE", LINE, -31, 35, -LINE, 5, "Brick", "NW")
    building("Block_SE2", 35.2, -27, 58, -LINE, 4, "BrickDark", "N", frame=FDARK)
    building("Block_NW2", -58, LINE, -31.2, 27, 4, "Plaster", "S", frame=FDARK)
    building("Block_SW2", -58, -30, -29.2, -LINE, 6, "Brick", "N")
    building("Block_NW3", -31, 31.2, -LINE, 56, 4, "Plaster", "E")
    building("Block_SW3", -29, -56, -LINE, -29.2, 5, "BrickDark", "E", frame=FDARK)
    building("Block_SE3", LINE, -56, 31, -31.2, 4, "Plaster", "W", frame=FDARK)
    building("Block_EndE", FAR, -32, FAR + 16, 32, 7, "Brick", "W")                             # the streets end on a face, not on sky
    building("Block_EndW", -FAR - 16, -32, -FAR, 32, 6, "Plaster", "E", frame=FDARK)
    building("Block_EndN", -32, FAR, 32, FAR + 16, 6, "BrickDark", "S", frame=FDARK)
    building("Block_EndS", -32, -FAR - 16, 32, -FAR, 7, "Plaster", "N")
    make(GLASS, "Blocks_Glass", ["Glass"], angle=40)
    make(ROOMS, "Blocks_Interior", ROOM_MATS, angle=40)


# ------------------------------------------------------------------------------------------------ paint and stains on the road

def flat(bm, uv, cx, cy, length, width, along_x, mat, z=0.004, repeat=1.0):
    """A flat patch lying on the road with its own mapping: U along its length, V across it."""
    hx, hy = (length / 2, width / 2) if along_x else (width / 2, length / 2)
    vs = [bm.verts.new((cx + sx * hx, cy + sy * hy, z)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    face = bm.faces.new(vs)
    face.material_index = mat
    uvs = ((0, 0), (repeat, 0), (repeat, 1), (0, 1)) if along_x else ((0, 0), (0, 1), (repeat, 1), (repeat, 0))
    for loop, t in zip(face.loops, uvs):
        loop[uv].uv = t


def road_paint():
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    W, Y = 0, 1
    for k in range(10):                                           # the four crossings
        t = -4.5 + k
        for side in (-1, 1):
            flat(bm, uv, side * 7.0, t, 3.0, 0.5, True, W)
            flat(bm, uv, t, side * 7.0, 3.0, 0.5, False, W)
    flat(bm, uv, -9.3, -2.5, 5.0, 0.4, False, W)                  # stop lines, on the side the traffic arrives
    flat(bm, uv, 9.3, 2.5, 5.0, 0.4, False, W)
    flat(bm, uv, 2.5, -9.3, 5.0, 0.4, True, W)
    flat(bm, uv, -2.5, 9.3, 5.0, 0.4, True, W)
    x = 10.0
    while x < FAR - 4:                                            # the double centre line, in 4 m lengths
        for side in (-1, 1):
            for off in (-0.12, 0.12):
                flat(bm, uv, side * (x + 2.0), off, 4.0, 0.11, True, Y)
                flat(bm, uv, off, side * (x + 2.0), 4.0, 0.11, False, Y)
        x += 4.0
    o = finish(mesh_object("Street_Paint", bm), ["PaintWhite", "PaintYellow"], smooth=False)
    OBJS.append(o)

    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    for (x, y) in ((2.2, -1.8), (-14.0, 2.6), (24.0, -2.4), (-2.6, 21.0), (41.0, 2.2), (1.8, -26.0)):
        flat(bm, uv, x, y, 0.8, 0.8, True, 0, z=0.003)
    for (x, y, s) in ((16.0, -2.9, 1.6), (30.5, 3.1, 1.2), (-19.0, -2.4, 1.9), (2.8, 14.0, 1.3), (-3.0, -17.0, 1.5), (44.0, -3.3, 1.4),
                      (7.0, -3.0, 1.1), (-8.5, 2.8, 1.3)):
        flat(bm, uv, x, y, s, s * 0.8, True, 1, z=0.0025)
    o = finish(mesh_object("Street_Decals", bm), ["Manhole", "Oil"], smooth=False)
    OBJS.append(o)


# ------------------------------------------------------------------------------------------------ street furniture

PROPS = []


def pipe(bm, points, segments=10, mat=0):
    """A bent tube through [((x, y, z), radius)] that does not twist."""
    pts = [Vector(p) for p, _ in points]
    side = None
    loops = []
    for k, (p, r) in enumerate(points):
        axis = (pts[min(len(pts) - 1, k + 1)] - pts[max(0, k - 1)]).normalized()
        if side is None:
            side = axis.cross(Vector((1, 0, 0)) if abs(axis.x) < 0.9 else Vector((0, 1, 0)))
        side = (side - axis * side.dot(axis)).normalized()
        up = axis.cross(side)
        loops.append([bm.verts.new(pts[k] + (side * math.cos(2 * math.pi * i / segments) + up * math.sin(2 * math.pi * i / segments)) * r)
                      for i in range(segments)])
    faces = []
    for a, b in zip(loops, loops[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    faces.append(bm.faces.new(list(reversed(loops[0]))))
    faces.append(bm.faces.new(loops[-1]))
    for face in faces:
        face.material_index = mat


def ring(bm, a, b, r_out, r_in, segments=14, mat=0):
    """A short tube with a wall: a hood or a collar you can see into."""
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


def lamp_post():
    bm = bmesh.new()
    lathe(bm, (0, 0), [(0.20, 0.0), (0.20, 0.05), (0.15, 0.10), (0.13, 0.55), (0.15, 0.60), (0.11, 0.72), (0.085, 0.95)], 16, 0)
    tube(bm, (0, 0, 0.95), (0, 0, 7.4), 0.085, 0.055, segments=14, mat=0)
    lathe(bm, (0, 0), [(0.06, 7.30), (0.085, 7.36), (0.085, 7.44), (0.05, 7.52)], 14, 0)
    pipe(bm, [((0, 0, 7.2), 0.045), ((0, -0.25, 7.75), 0.042), ((0, -0.9, 8.05), 0.04), ((0, -1.9, 8.1), 0.036)], 10, 0)
    pipe(bm, [((0, 0, 6.6), 0.02), ((0, -0.7, 7.6), 0.02), ((0, -1.1, 8.04), 0.02)], 6, 0)
    blob(bm, (0, -2.25, 8.08), (0.34, 0.9, 0.17), 0, rings=6, segments=12)
    fbox(bm, WORLD, -0.11, 0.11, 2.0, 2.55, 7.975, 7.997, 1)
    make(bm, "LampPost", ["PaintedMetal", "LampLens"], into=PROPS)


def signal():
    BODY, RED, AMBER, GREEN = 1, 2, 3, 4
    bm = bmesh.new()
    lathe(bm, (0, 0), [(0.22, 0.0), (0.22, 0.05), (0.16, 0.10), (0.14, 0.5), (0.16, 0.55), (0.11, 0.68), (0.09, 0.9)], 16, 0)
    tube(bm, (0, 0, 0.9), (0, 0, 6.3), 0.09, 0.075, segments=14, mat=0)
    lathe(bm, (0, 0), [(0.075, 6.3), (0.085, 6.33), (0.05, 6.42)], 14, 0)
    pipe(bm, [((0, 0, 5.9), 0.06), ((0, 0.45, 6.3), 0.058), ((0, 1.2, 6.42), 0.055), ((0, 5.2, 6.45), 0.045)], 10, 0)

    def head(x, y, zc):
        f = Frame((x, y), (0, 1), (-1, 0))
        fbox(bm, f, -0.17, 0.17, -0.10, 0.10, zc - 0.52, zc + 0.52, BODY)
        fbox(bm, f, -0.30, 0.30, -0.115, -0.10, zc - 0.66, zc + 0.66, BODY)
        for i, slot in enumerate((RED, AMBER, GREEN)):
            z = zc + 0.33 - i * 0.33
            tube(bm, f.w(0, 0.10, z), f.w(0, 0.112, z), 0.105, 0.10, segments=14, mat=slot)
            ring(bm, f.w(0, 0.10, z + 0.012), f.w(0, 0.30, z + 0.012), 0.128, 0.118, 14, BODY)
    for y in (2.6, 4.9):
        head(0.0, y, 6.45 - 0.80)
        tube(bm, (0, y, 6.45 - 0.28), (0, y, 6.45), 0.025, 0.025, segments=8, mat=0)
    head(-0.22, 0.0, 3.1)
    fbox(bm, WORLD, -0.14, 0.0, -0.04, 0.04, 2.9, 3.3, 0)
    make(bm, "Signal", ["PaintedMetal", "SignalBody", "SignalRed", "SignalAmber", "SignalGreen"], into=PROPS)


def hydrant():
    bm = bmesh.new()
    lathe(bm, (0, 0), [(0.16, 0.0), (0.16, 0.04), (0.115, 0.06), (0.105, 0.10), (0.105, 0.46), (0.125, 0.48), (0.125, 0.52), (0.105, 0.54),
                       (0.10, 0.60), (0.075, 0.68), (0.04, 0.72), (0.035, 0.78)], 16, 0)
    tube(bm, (0, 0, 0.78), (0, 0, 0.82), 0.028, 0.028, segments=6, mat=0)
    tube(bm, (-0.19, 0, 0.40), (0.19, 0, 0.40), 0.05, 0.05, segments=12, mat=0)
    for s in (-1, 1):
        tube(bm, (s * 0.19, 0, 0.40), (s * 0.225, 0, 0.40), 0.062, 0.062, segments=8, mat=0)
    tube(bm, (0, 0, 0.40), (0, -0.20, 0.40), 0.065, 0.065, segments=12, mat=0)
    tube(bm, (0, -0.20, 0.40), (0, -0.24, 0.40), 0.078, 0.078, segments=8, mat=0)
    for i in range(8):                                             # bolts round the foot
        a = math.pi * 2 * (i + 0.5) / 8
        tube(bm, (math.cos(a) * 0.138, math.sin(a) * 0.138, 0.04), (math.cos(a) * 0.138, math.sin(a) * 0.138, 0.058), 0.012, 0.012, segments=6, mat=0)
    make(bm, "Hydrant", ["HydrantPaint"], into=PROPS)


def bench():
    bm = bmesh.new()
    for x in (-0.82, 0.82):
        fbox(bm, WORLD, x - 0.03, x + 0.03, 0.18, 0.24, 0, 0.62, 0)
        fbox(bm, WORLD, x - 0.03, x + 0.03, -0.26, -0.20, 0, 0.88, 0)
        fbox(bm, WORLD, x - 0.03, x + 0.03, -0.26, 0.24, 0.38, 0.43, 0)
        fbox(bm, WORLD, x - 0.04, x + 0.04, -0.27, 0.27, 0.62, 0.66, 0)
    for i in range(5):
        o = -0.17 + i * 0.095
        fbox(bm, WORLD, -0.9, 0.9, o, o + 0.08, 0.43, 0.46, 1)
    for i in range(3):
        z = 0.56 + i * 0.11
        fbox(bm, WORLD, -0.9, 0.9, -0.235, -0.205, z, z + 0.09, 1)
    make(bm, "Bench", ["PaintedMetal", "Wood"], soften=0.006, into=PROPS)


def bin_():
    bm = bmesh.new()
    tube(bm, (0, 0, 0), (0, 0, 0.06), 0.26, 0.26, segments=20, mat=0)
    tube(bm, (0, 0, 0.06), (0, 0, 0.82), 0.215, 0.215, segments=16, mat=1)
    for i in range(20):
        a = math.pi * 2 * i / 20
        f = Frame((math.cos(a) * 0.245, math.sin(a) * 0.245), (-math.sin(a), math.cos(a)), (math.cos(a), math.sin(a)))
        fbox(bm, f, -0.028, 0.028, -0.008, 0.008, 0.06, 0.84, 0)
    tube(bm, (0, 0, 0.84), (0, 0, 0.88), 0.27, 0.27, segments=20, mat=0)
    tube(bm, (0, 0, 0.875), (0, 0, 0.884), 0.20, 0.20, segments=16, mat=1)
    make(bm, "Bin", ["PaintedMetal", "PaintDark"], into=PROPS)


def bollard():
    bm = bmesh.new()
    lathe(bm, (0, 0), [(0.10, 0.0), (0.10, 0.04), (0.075, 0.07), (0.07, 0.80), (0.085, 0.82), (0.085, 0.86), (0.07, 0.88), (0.06, 0.95),
                       (0.03, 0.99)], 14, 0)
    make(bm, "Bollard", ["PaintedMetal"], into=PROPS)


def street_sign():
    bm = bmesh.new()
    tube(bm, (0, 0, 0), (0, 0, 3.46), 0.03, 0.03, segments=10, mat=0)
    for (u, n, z, name) in (((1, 0), (0, -1), 2.92, "HARBOR ST"), ((0, 1), (1, 0), 3.18, "4TH AVE")):
        f = Frame((0, 0), u, n)
        fbox(bm, f, -0.5, 0.5, -0.012, 0.012, z, z + 0.22, 1)
        text(bm, f, 0.0, z + 0.11, 0.012, name, 0.13, 0.004, 2, 1.05)
        text(bm, Frame((0, 0), (-u[0], -u[1]), (-n[0], -n[1])), 0.0, z + 0.11, 0.012, name, 0.13, 0.004, 2, 1.05)
    make(bm, "StreetSign", ["PaintedMetal", "SignGreen", "SignLetter"], into=PROPS)


def meter():
    bm = bmesh.new()
    tube(bm, (0, 0, 0), (0, 0, 1.05), 0.025, 0.025, segments=8, mat=0)
    lathe(bm, (0, 0), [(0.03, 1.05), (0.075, 1.09), (0.085, 1.20), (0.08, 1.30), (0.05, 1.36), (0.02, 1.38)], 12, 0)
    fbox(bm, WORLD, -0.045, 0.045, 0.07, 0.09, 1.17, 1.27, 1)
    make(bm, "Meter", ["PaintedMetal", "PaintDark"], into=PROPS)


def tree_grate():
    bm = bmesh.new()
    fbox(bm, WORLD, -0.72, 0.72, -0.72, 0.72, 0.0, 0.004, 1)
    for a, b, c, d in ((-0.75, 0.75, -0.75, -0.67), (-0.75, 0.75, 0.67, 0.75), (-0.75, -0.67, -0.67, 0.67), (0.67, 0.75, -0.67, 0.67)):
        fbox(bm, WORLD, a, b, c, d, 0.0, 0.022, 0)
    for i in range(13):
        x = -0.60 + i * 0.10
        gap = math.sqrt(max(0.0, 0.36 ** 2 - x * x))
        if gap > 0:
            fbox(bm, WORLD, x - 0.02, x + 0.02, -0.67, -gap, 0.0, 0.02, 0)
            fbox(bm, WORLD, x - 0.02, x + 0.02, gap, 0.67, 0.0, 0.02, 0)
        else:
            fbox(bm, WORLD, x - 0.02, x + 0.02, -0.67, 0.67, 0.0, 0.02, 0)
    ring(bm, (0, 0, 0.0), (0, 0, 0.022), 0.38, 0.33, 20, 0)
    make(bm, "TreeGrate", ["PaintedMetal", "Soil"], into=PROPS)


def tree():
    rnd = random.Random(5)
    bm = bmesh.new()
    lathe(bm, (0, 0), [(0.27, 0.0), (0.20, 0.12), (0.17, 0.30)], 12, 0)
    pipe(bm, [((0, 0, 0.25), 0.17), ((0.03, 0.02, 1.2), 0.135), ((-0.04, 0.05, 2.6), 0.115), ((0.02, -0.02, 3.6), 0.09), ((0.0, 0.05, 5.0), 0.05),
              ((0.05, 0.0, 6.2), 0.02)], 10, 0)
    for i in range(7):
        a = math.radians(i * 51 + rnd.uniform(-15, 15))
        z = 2.5 + 0.16 * i
        out = Vector((math.cos(a), math.sin(a), 0))
        reach = rnd.uniform(1.5, 2.2)
        p0 = Vector((0, 0, z))
        pipe(bm, [(p0, 0.065), (p0 + out * reach * 0.45 + Vector((0, 0, 0.8)), 0.045), (p0 + out * reach * 0.8 + Vector((0, 0, 1.6)), 0.028),
                  (p0 + out * reach + Vector((0, 0, 2.4)), 0.012)], 7, 0)
    make(bm, "Tree", ["Bark"], angle=60, into=PROPS)

    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    centre = Vector((0, 0, 5.2))
    clumps = [(Vector((0, 0, 6.3)), 1.5)]                         # one mass at the top, one round the end of every bough
    for i in range(7):
        a = math.radians(i * 51 + 8)
        clumps.append((Vector((math.cos(a) * 1.75, math.sin(a) * 1.75, 4.6 + 0.2 * (i % 3))), 1.25))
    for (c, radius) in clumps:
        for i in range(62):
            d = Vector((rnd.gauss(0, 1), rnd.gauss(0, 1), rnd.gauss(0, 1))).normalized()
            p = c + d * radius * rnd.random() ** 0.4 * Vector((1, 1, 0.8)).length / 1.62
            p = c + Vector((d.x, d.y, d.z * 0.8)) * radius * rnd.random() ** 0.4
            n = (d + Vector((rnd.uniform(-0.7, 0.7), rnd.uniform(-0.7, 0.7), rnd.uniform(-0.3, 0.7)))).normalized()
            t = n.cross(Vector((0, 0, 1)) if abs(n.z) < 0.9 else Vector((1, 0, 0))).normalized()
            b = n.cross(t)
            spin = rnd.uniform(0, math.pi * 2)
            t, b = t * math.cos(spin) + b * math.sin(spin), b * math.cos(spin) - t * math.sin(spin)
            size = rnd.uniform(0.38, 0.6)
            vs = [bm.verts.new(p + t * sx * size + b * sy * size) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
            face = bm.faces.new(vs)
            for loop, cuv in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
                loop[uv].uv = cuv
    o = finish(mesh_object("Tree_Leaves", bm), ["Leaves"], smooth=True)
    # The whole crown is lit as one rounded mass: every card's normal points out from the middle.
    o.data.normals_split_custom_set_from_vertices([((v.co - centre + Vector((0, 0, 1.0))).normalized()) for v in o.data.vertices])
    PROPS.append(o)


def furniture():
    lamp_post(); signal(); hydrant(); bench(); bin_(); bollard(); street_sign(); meter(); tree_grate(); tree()


# Where the furniture stands (Blender metres; yaw in degrees, anticlockwise from above). Unity reads this file.
def layout():
    items = []

    def put(mesh, x, y, yaw=0.0):
        items.append({"mesh": mesh, "x": round(x, 3), "y": round(y, 3), "yaw": yaw})
    K = ROAD + 0.6
    for x in (14, 38, -20, -44):
        put("LampPost", x, K, 0)
    for x in (26, 50, -32, -56):
        put("LampPost", x, -K, 180)
    for y in (20, 44, -32, -56):
        put("LampPost", K, y, -90)
    for y in (-20, -44, 32, 56):
        put("LampPost", -K, y, 90)
    put("Signal", 5.7, -5.7, 0); put("Signal", -5.7, 5.7, 180); put("Signal", 5.7, 5.7, 90); put("Signal", -5.7, -5.7, -90)
    put("Hydrant", 12.0, 5.9, 0); put("Hydrant", -11.0, -5.9, 180)
    put("Bench", 11.2, 10.6, 0); put("Bench", 30.8, 10.6, 0); put("Bench", 20.0, -8.3, 180); put("Bench", -16.0, 8.3, 0)
    put("Bin", 15.2, 5.9, 0); put("Bin", -6.6, -7.2, 0); put("Bin", 32.5, 10.4, 0); put("Bin", 18.0, -5.9, 0)
    for (x, y) in ((6.0, 8.4), (6.5, 6.5), (8.4, 6.0)):
        put("Bollard", x, y)
    put("StreetSign", -6.4, -6.6, 0); put("StreetSign", 6.6, 6.9, 0)
    for x in (12, 18, 24, 30, 36):
        put("Meter", x, -5.5, 180)
    for (x, y) in ((38, 6.4), (47, 6.4), (14, -6.4), (24, -6.4), (34, -6.4), (44, -6.4), (-14, 6.4), (-26, 6.4), (-38, 6.4), (-14, -6.4),
                   (-26, -6.4), (-38, -6.4), (6.4, 24), (6.4, 40), (-6.4, 16), (-6.4, 28), (-6.4, 42), (6.4, -16), (6.4, -28), (-6.4, -16),
                   (-6.4, -30)):
        yaw = random.uniform(0, 360)
        put("TreeGrate", x, y, 0)
        put("Tree", x, y, round(yaw, 1))
    import json
    path = os.path.join(ROOT, "Assets", "_Game", "Art", "Models", "CornerLayout.json")
    with open(path, "w") as fh:
        json.dump({"items": items}, fh, indent=1)
    print("LAYOUT", len(items), path)
    return items


# ------------------------------------------------------------------------------------------------ preview and export

TEX = {  # slot: (texture set, metres per tile)
    "Asphalt": ("Asphalt", 4.0), "Concrete": ("Concrete", 3.0), "Granite": ("Granite", 1.0), "Limestone": ("Limestone", 2.4),
    "LimestonePlain": ("LimestonePlain", 2.0), "Brick": ("Brick", 1.8), "BrickDark": ("Brick", 1.8), "Plaster": ("Plaster", 2.5),
    "Bronze": ("Bronze", 1.0), "PaintedMetal": ("PaintedMetal", 1.0), "Bark": ("Bark", 1.0),
}
CUT = {"Leaves": "Leaves", "PaintWhite": "PaintWhite", "PaintYellow": "PaintYellow", "Manhole": "Manhole", "Oil": "Oil"}
FLAT = {  # slot: colour, roughness, metallic, alpha, glow
    "PaintDark": ((0.02, 0.025, 0.025), 0.45, 0.0, 1, 0), "PaintLight": ((0.80, 0.78, 0.72), 0.5, 0.0, 1, 0),
    "Glass": ((0.05, 0.07, 0.09), 0.04, 0.0, 0.45, 0), "Interior": ((0.55, 0.50, 0.42), 0.8, 0.0, 1, 0),
    "InteriorFloor": ((0.30, 0.27, 0.24), 0.3, 0.0, 1, 0), "InteriorLight": ((1.0, 0.9, 0.7), 0.5, 0.0, 1, 6.0),
    "LampGlass": ((1.0, 0.93, 0.8), 0.3, 0.0, 1, 2.0), "Wood": ((0.20, 0.12, 0.07), 0.5, 0.0, 1, 0),
    "Shop1": ((0.07, 0.20, 0.16), 0.4, 0.0, 1, 0), "Shop2": ((0.32, 0.06, 0.05), 0.4, 0.0, 1, 0), "Shop3": ((0.06, 0.10, 0.24), 0.4, 0.0, 1, 0),
    "Awning1": ((0.55, 0.10, 0.08), 0.8, 0.0, 1, 0), "Awning2": ((0.10, 0.25, 0.20), 0.8, 0.0, 1, 0),
    "SignLetter": ((0.92, 0.88, 0.75), 0.4, 0.0, 1, 0), "Roof": ((0.12, 0.12, 0.13), 0.9, 0.0, 1, 0),
    "ShopFloor": ((0.35, 0.30, 0.25), 0.4, 0.0, 1, 0), "ShopInterior": ((0.70, 0.66, 0.58), 0.8, 0.0, 1, 0),
    "Blind": ((0.75, 0.72, 0.65), 0.8, 0.0, 1, 0), "RoomDark": ((0.03, 0.03, 0.035), 0.6, 0.0, 1, 0),
    "WindowLit": ((0.10, 0.08, 0.06), 0.6, 0.0, 1, 0), "LampLens": ((0.9, 0.9, 0.85), 0.3, 0.0, 1, 0),
    "SignalBody": ((0.03, 0.03, 0.03), 0.5, 0.0, 1, 0), "SignalRed": ((0.9, 0.05, 0.03), 0.3, 0.0, 1, 3.0),
    "SignalAmber": ((0.25, 0.15, 0.02), 0.3, 0.0, 1, 0), "SignalGreen": ((0.02, 0.22, 0.10), 0.3, 0.0, 1, 0),
    "HydrantPaint": ((0.60, 0.07, 0.05), 0.45, 0.0, 1, 0), "SignGreen": ((0.03, 0.22, 0.12), 0.4, 0.0, 1, 0),
    "Soil": ((0.07, 0.05, 0.04), 0.95, 0.0, 1, 0),
}


def textured_preview(path, shots, size=(1280, 720)):
    """Lit renders with the generated textures on, to judge the set before it goes to Unity."""
    tex_dir = os.path.join(ROOT, "Assets", "_Game", "Art", "Textures")
    for m in bpy.data.materials:
        name = m.name.split(".")[0]
        m.use_nodes = True
        nt = m.node_tree
        bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')

        def image(tex, suffix, data, vector=None):
            node = nt.nodes.new('ShaderNodeTexImage')
            node.image = bpy.data.images.load(os.path.join(tex_dir, f"{tex}_{suffix}.png"), check_existing=True)
            if data:
                node.image.colorspace_settings.name = 'Non-Color'
            if vector:
                nt.links.new(vector, node.inputs['Vector'])
            return node
        if name in TEX:
            tex, tile = TEX[name]
            coord = nt.nodes.new('ShaderNodeTexCoord')
            mapping = nt.nodes.new('ShaderNodeMapping')
            mapping.inputs['Scale'].default_value = (1 / tile, 1 / tile, 1)
            nt.links.new(coord.outputs['UV'], mapping.inputs['Vector'])
            vec = mapping.outputs['Vector']
            colour = image(tex, "Color", False, vec)
            if name == "BrickDark":
                mul = nt.nodes.new('ShaderNodeMix')
                mul.data_type = 'RGBA'
                mul.blend_type = 'MULTIPLY'
                mul.inputs[0].default_value = 1.0
                mul.inputs[7].default_value = (0.55, 0.50, 0.50, 1)
                nt.links.new(colour.outputs['Color'], mul.inputs[6])
                nt.links.new(mul.outputs[2], bsdf.inputs['Base Color'])
            else:
                nt.links.new(colour.outputs['Color'], bsdf.inputs['Base Color'])
            nm = nt.nodes.new('ShaderNodeNormalMap')
            nt.links.new(image(tex, "Normal", True, vec).outputs['Color'], nm.inputs['Color'])
            nt.links.new(nm.outputs['Normal'], bsdf.inputs['Normal'])
            mask = image(tex, "Mask", True, vec)
            inv = nt.nodes.new('ShaderNodeInvert')
            nt.links.new(mask.outputs['Alpha'], inv.inputs['Color'])
            nt.links.new(inv.outputs['Color'], bsdf.inputs['Roughness'])
            sep = nt.nodes.new('ShaderNodeSeparateColor')
            nt.links.new(mask.outputs['Color'], sep.inputs['Color'])
            nt.links.new(sep.outputs['Red'], bsdf.inputs['Metallic'])
        elif name in CUT:
            colour = image(CUT[name], "Color", False)
            nt.links.new(colour.outputs['Color'], bsdf.inputs['Base Color'])
            nt.links.new(colour.outputs['Alpha'], bsdf.inputs['Alpha'])
            bsdf.inputs['Roughness'].default_value = 0.6
        else:
            colour, rough, metal, alpha, glow = FLAT.get(name, ((0.5, 0.5, 0.5), 0.7, 0.0, 1, 0))
            bsdf.inputs['Base Color'].default_value = (*colour, 1)
            bsdf.inputs['Roughness'].default_value = rough
            bsdf.inputs['Metallic'].default_value = metal
            bsdf.inputs['Alpha'].default_value = alpha
            if glow:
                bsdf.inputs['Emission Color'].default_value = (*colour, 1)
                bsdf.inputs['Emission Strength'].default_value = glow
            if alpha < 1:
                m.surface_render_method = 'BLENDED'
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new("Sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.68, 0.90, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.55
    scene.world = world
    lamp = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    lamp.data.energy = 3.2
    lamp.data.color = (1.0, 0.95, 0.86)
    lamp.data.angle = math.radians(1.5)
    lamp.rotation_euler = (math.radians(52), 0, math.radians(-38))
    scene.collection.objects.link(lamp)
    scene.render.resolution_x, scene.render.resolution_y = size
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.clip_end = 400
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    files = []
    for k, (eye, target, lens) in enumerate(shots):
        cam_data.lens = lens
        cam.location = eye
        cam.rotation_euler = (Vector(target) - Vector(eye)).to_track_quat('-Z', 'Y').to_euler()
        f = path.replace(".png", f"_{k}.png")
        scene.render.filepath = f
        bpy.ops.render.render(write_still=True)
        files.append(f)
    print("PREVIEW", files)


street()
road_paint()
bank()
blocks()
furniture()
ITEMS = layout()
total = 0
for o in OBJS + PROPS:
    o.data.calc_loop_triangles()
    total += len(o.data.loop_triangles)
    print("OBJECT", o.name, len(o.data.loop_triangles), "tris")
print("TOTAL", total, "tris in", len(OBJS), "+", len(PROPS), "objects")
export("Corner", OBJS)
export("CornerProps", PROPS)
if "--preview" in sys.argv:
    originals = {o.name: o for o in PROPS}
    for it in ITEMS:                                             # stand the furniture where the scene will
        for name in ((it["mesh"], "Tree_Leaves") if it["mesh"] == "Tree" else (it["mesh"],)):
            c = originals[name].copy()
            c.location = (it["x"], it["y"], KERB)
            c.rotation_euler = (0, 0, math.radians(it["yaw"]))
            bpy.context.scene.collection.objects.link(c)
    for o in PROPS:
        o.location = (0, 0, -50)
    textured_preview(sys.argv[-1], [
        ((-9.0, -7.5, 1.7), (CX - 3, YW, 5.5), 28),          # the hero view, from the far corner
        ((CX, -7.5, 1.7), (CX, YW, 6.0), 22),                # square on, from the far pavement
        ((CX - 5.0, 8.6, 1.7), (CX + 1.5, YW, 4.6), 24),     # close, at the foot of the steps
        ((-22.0, -3.0, 1.7), (30.0, 1.0, 5.0), 35),          # along the main street
        ((9.0, 2.6, 1.5), (13.5, 6.4, 0.9), 35),             # furniture, close
        ((24.0, 7.0, 1.7), (-9.0, -12.0, 5.0), 28),          # the shops across the crossing
        ((-34.0, -38.0, 42.0), (8.0, 4.0, 4.0), 30),         # from above
    ])
