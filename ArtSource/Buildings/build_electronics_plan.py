# Builds BLD_ElectronicsShop_Plan in the open Blender file, from the canvas floor plan (20 x 16 m).
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 16).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_ElectronicsShop_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_ElectronicsShop_Plan'
ROOT_AT = Vector((262.0, -40.0, 0.0))
W, D = 20.0, 16.0
H_WALL, PARAPET = 4.0, 0.6          # README: electronics shop 4.0 m
T_EXT, T_INT = 0.25, 0.12
random.seed(11)

def P(x, y, z=0.0):
    return Vector((x - W / 2, D / 2 - y, z))

# ---------- clean previous build
for o in [o for o in bpy.data.objects if o.name.startswith(NAME)]:
    bpy.data.objects.remove(o, do_unlink=True)
for m in [m for m in bpy.data.meshes if m.name.startswith(NAME) and m.users == 0]:
    bpy.data.meshes.remove(m)
for c in [c for c in bpy.data.curves if c.name.startswith(NAME) and c.users == 0]:
    bpy.data.curves.remove(c)
parent_col = bpy.data.collections.get('Buildings') or bpy.context.scene.collection
col = bpy.data.collections.get(NAME)
if col is None:
    col = bpy.data.collections.new(NAME)
    parent_col.children.link(col)

def mat(name):
    m = bpy.data.materials.get(name)
    assert m is not None, name
    return m

root = bpy.data.objects.new(NAME, None)
root.empty_display_type = 'PLAIN_AXES'; root.empty_display_size = 2
root.location = ROOT_AT
col.objects.link(root)

class Mesh:
    def __init__(self):
        self.bm = bmesh.new(); self.mats = []
    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def box(self, x0, y0, z0, x1, y1, z1, m, rot=None, pivot=None):
        a, b = P(min(x0, x1), max(y0, y1), z0), P(max(x0, x1), min(y0, y1), z1)
        self.raw(a, b, m, rot, pivot)
    def raw(self, a, b, m, rot=None, pivot=None):
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = res['verts']
        size = b - a; c = (a + b) / 2
        bmesh.ops.scale(self.bm, vec=size, verts=vs)
        bmesh.ops.translate(self.bm, vec=c, verts=vs)
        if rot is not None:
            bmesh.ops.rotate(self.bm, cent=pivot if pivot is not None else c, matrix=rot, verts=vs)
        idx = self.mi(m)
        for f in {f for v in vs for f in v.link_faces}: f.material_index = idx
    def done(self, suffix, parent=root):
        me = bpy.data.meshes.new(NAME + suffix)
        self.bm.to_mesh(me); self.bm.free()
        for m in self.mats: me.materials.append(mat(m))
        ob = bpy.data.objects.new(NAME + suffix, me)
        col.objects.link(ob); ob.parent = parent
        return ob

def empty(suffix, x, y, z, kind='PLAIN_AXES', size=0.3):
    e = bpy.data.objects.new(NAME + suffix, None)
    e.empty_display_type = kind; e.empty_display_size = size
    e.location = P(x, y, z); e.parent = root; col.objects.link(e)
    return e

# ---------- SHELL
S = Mesh()
S.box(0, 4.5, -0.1, W, D, 0, 'GB_Floor')                   # shop floor
S.box(0, 0, -0.1, W, 4.5, 0, 'GB_Concrete')                # stock room, office, secret room
S.box(-3, D, -0.15, W + 3, D + 3.5, 0.05, 'GB_Concrete')   # pavement in front
S.box(-3, -3, -0.15, 0, D, -0.02, 'GB_Asphalt')            # side alley (back door is on the left wall)
S.box(0, -3, -0.15, W + 3, 0, -0.02, 'GB_Asphalt')         # back lane (security box)

def wall_x(y, x0, x1, gaps, t, m, h=H_WALL, inner_side=None):
    y0, y1 = (y - t / 2, y + t / 2) if inner_side is None else ((y, y + t) if inner_side > 0 else (y - t, y))
    cur = x0
    for a, b, top in sorted(gaps):
        if a > cur: S.box(cur, y0, 0, a, y1, h, m)
        if top < h: S.box(a, y0, top, b, y1, h, m)
        cur = b
    if cur < x1: S.box(cur, y0, 0, x1, y1, h, m)

def wall_y(x, y0, y1, gaps, t, m, h=H_WALL, inner_side=None):
    x0, x1 = (x - t / 2, x + t / 2) if inner_side is None else ((x, x + t) if inner_side > 0 else (x - t, x))
    cur = y0
    for a, b, top in sorted(gaps):
        if a > cur: S.box(x0, cur, 0, x1, a, h, m)
        if top < h: S.box(x0, a, top, x1, b, h, m)
        cur = b
    if cur < y1: S.box(x0, cur, 0, x1, y1, h, m)

EXT, INT = 'GB_WallC', 'GB_Interior'
HT = H_WALL + PARAPET
wall_x(0, 0, W, [], T_EXT, EXT, HT, inner_side=+1)                         # back
wall_y(0, 0, D, [(1.4, 2.8, 2.2)], T_EXT, EXT, HT, inner_side=+1)          # left, back door to the alley
wall_y(W, 0, D, [], T_EXT, EXT, HT, inner_side=-1)                         # right
# front: 6 m glass entrance (7-13) behind a roller shutter, display windows either side
y0f, y1f = D - T_EXT, D
DOOR = (7.0, 13.0); DOOR_H = 3.0
WIN = [(1.0, 6.5), (13.5, 19.0)]
cur = 0.0
for a, b in sorted(WIN + [DOOR]):
    if a > cur: S.box(cur, y0f, 0, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, 0, W, y1f, HT, EXT)
for a, b in WIN:
    S.box(a, y0f, 0, b, y1f, 0.6, EXT)
    S.box(a, y0f, 3.0, b, y1f, HT, EXT)
    S.box(a, y1f - 0.14, 0.6, b, y1f - 0.1, 3.0, 'GB_Glass')
    for xm in [a + (b - a) * k / 4 for k in range(5)]:
        S.box(xm - 0.04, y1f - 0.16, 0.6, xm + 0.04, y1f - 0.06, 3.0, 'GB_Chrome')
S.box(DOOR[0], y0f, DOOR_H, DOOR[1], y1f, HT, EXT)                      # lintel
# fixed glass side panels of the entrance (the two middle leaves are the doors)
for a, b in ((7.0, 8.8), (11.2, 13.0)):
    S.box(a, y1f - 0.16, 0, b, y1f - 0.1, DOOR_H, 'GB_Glass')
    S.box(a, y1f - 0.18, 0, b, y1f - 0.08, 0.12, 'GB_Chrome')
    S.box(a, y1f - 0.18, DOOR_H - 0.1, b, y1f - 0.08, DOOR_H, 'GB_Chrome')
    S.box(b - 0.06, y1f - 0.18, 0, b, y1f - 0.08, DOOR_H, 'GB_Chrome')
# shutter rails and roll box (the shutter itself is its own object)
for x in (DOOR[0] - 0.12, DOOR[1]):
    S.box(x, D, 0, x + 0.12, D + 0.12, DOOR_H + 0.1, 'GB_DarkGrey')
S.box(DOOR[0] - 0.15, D, DOOR_H, DOOR[1] + 0.15, D + 0.45, DOOR_H + 0.5, 'GB_DarkGrey')
# interior walls: doorways >= 1.2 m, 2.2 m high
wall_x(4.5, T_EXT, W - T_EXT, [(10.5, 12.1, 2.4), (15.1, 16.3, 2.2)], T_INT, INT)   # stock / office / secret | shop
wall_y(13.0, T_EXT, 4.5, [], T_INT, INT)                                            # stock | office
wall_y(17.5, T_EXT, 4.5, [(2.6, 3.8, H_WALL)], T_INT, INT)                          # office | secret (door object fills the gap)
# sign board
S.box(5.5, D + 0.02, 3.65, 14.5, D + 0.3, 4.45, 'GB_PoliceBlue')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'VOLTBOX'; txt.size = 0.7; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(10.0, D + 0.32, 4.05); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Yellow')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.2, 'GB_Roof')
R.box(2.0, 0.8, H_WALL + 0.2, 4.0, 2.6, H_WALL + 1.1, 'GB_MidGrey')
R.box(5.0, 0.8, H_WALL + 0.2, 7.0, 2.6, H_WALL + 1.1, 'GB_MidGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
PRODUCT = ['GB_Red', 'GB_Yellow', 'GB_Teal', 'GB_Orange', 'GB_PoliceBlue', 'GB_White', 'GB_DarkGrey', 'GB_Purple']

def fill_products(x0, y0, x1, y1, z, h_max, along_x, mats=PRODUCT, wmin=0.1, wmax=0.24):
    L = (x1 - x0) if along_x else (y1 - y0)
    p = 0.03
    while p < L - wmin:
        wdt = min(random.uniform(wmin, wmax), L - p - 0.02); hgt = random.uniform(h_max * 0.4, h_max)
        m = random.choice(mats)
        if along_x: F.box(x0 + p, y0 + 0.04, z, x0 + p + wdt, y1 - 0.04, z + hgt, m)
        else: F.box(x0 + 0.04, y0 + p, z, x1 - 0.04, y0 + p + wdt, z + hgt, m)
        p += wdt + 0.03

def aisle(x0, y0, w, d, h=1.6, boards=4):
    xm = x0 + w / 2
    F.box(xm - 0.03, y0, 0, xm + 0.03, y0 + d, h, 'GB_LightGrey')
    F.box(x0, y0, 0, x0 + w, y0 + d, 0.12, 'GB_DarkGrey')
    F.box(x0, y0, 0, x0 + w, y0 + 0.04, h, 'GB_LightGrey'); F.box(x0, y0 + d - 0.04, 0, x0 + w, y0 + d, h, 'GB_LightGrey')
    gap = (h - 0.2) / boards
    for k in range(boards):
        z = 0.12 + k * gap
        F.box(x0, y0, z, x0 + w, y0 + d, z + 0.025, 'GB_LightGrey')
        fill_products(x0, y0, xm - 0.03, y0 + d, z + 0.025, gap * 0.75, False)
        fill_products(xm + 0.03, y0, x0 + w, y0 + d, z + 0.025, gap * 0.75, False)
    F.box(x0 - 0.02, y0 + d, h - 0.35, x0 + w + 0.02, y0 + d + 0.03, h, 'GB_PoliceBlue')

def tv_wall(x_wall, y0, y1, facing):
    """Media cabinet + two rows of wall-mounted TVs along a side wall. facing=+1 if the wall is on the left (x small)."""
    dpt = 0.45
    xa, xb = (x_wall, x_wall + dpt) if facing > 0 else (x_wall - dpt, x_wall)
    F.box(xa, y0, 0, xb, y1, 0.5, 'GB_DarkGrey')                                     # media cabinet
    xs0, xs1 = (x_wall + 0.02, x_wall + 0.1) if facing > 0 else (x_wall - 0.1, x_wall - 0.02)
    xbar0, xbar1 = (x_wall + 0.05, x_wall + 0.2) if facing > 0 else (x_wall - 0.2, x_wall - 0.05)
    for z0, hmax in ((1.0, 0.9), (2.1, 0.8)):
        p = y0 + 0.1
        while True:
            wdt = random.choice([1.25, 1.45, 1.65]); hgt = min(wdt * 0.57, hmax)
            if p + wdt > y1 - 0.05: break
            F.box(xs0, p, z0, xs1, p + wdt, z0 + hgt, 'GB_Screen')
            p += wdt + 0.25
    p = y0 + 0.2
    while p + 0.9 < y1:                                                             # soundbars on the cabinet
        F.box(xbar0, p, 0.5, xbar1, p + 0.9, 0.6, 'GB_DarkGrey'); p += 1.4

# 1 TV walls
tv_wall(T_EXT, 5.3, 13.8, +1)
tv_wall(W - T_EXT, 5.3, 11.8, -1)
# 2 display tables with laptops, tablets and phones
for (x, y) in ((3.0, 7.0), (3.0, 10.6), (7.4, 7.0), (7.4, 10.6)):
    F.box(x, y, 0.85, x + 2.6, y + 1.4, 0.9, 'GB_Wood')
    for (lx, ly) in ((0.1, 0.1), (0.1, 1.3)):
        F.box(x + lx, y + ly - 0.1 if ly > 1 else y + ly, 0, x + lx + 0.1, y + ly + (0 if ly > 1 else 0.1), 0.85, 'GB_DarkGrey')
    for (lx, ly) in ((2.4, 0.1), (2.4, 1.3)):
        F.box(x + lx, y + ly - 0.1 if ly > 1 else y + ly, 0, x + lx + 0.1, y + ly + (0 if ly > 1 else 0.1), 0.85, 'GB_DarkGrey')
    for k in range(3):                                         # open laptops, screens facing the aisle (+y)
        lx = x + 0.2 + k * 0.82
        F.box(lx, y + 0.15, 0.9, lx + 0.36, y + 0.4, 0.92, 'GB_MidGrey')
        F.box(lx, y + 0.13, 0.92, lx + 0.36, y + 0.15, 1.15, 'GB_Screen')
    for k in range(5):                                         # tablets and phones near the front edge
        tx = x + 0.2 + k * 0.5
        if k % 2: F.box(tx, y + 0.85, 0.9, tx + 0.09, y + 0.92, 1.08, 'GB_Screen')
        else: F.box(tx, y + 0.8, 0.9, tx + 0.26, y + 0.98, 1.06, 'GB_Screen')
# 3 glass cabinets (headphones, smartwatches, cameras, drones)
for y in (6.5, 10.4):
    F.box(11.6, y, 0, 12.6, y + 3.0, 0.8, 'GB_White')
    F.box(11.6, y, 0.8, 12.6, y + 3.0, 0.82, 'GB_LightGrey')
    for k in range(6):
        F.box(11.75 + (k % 2) * 0.4, y + 0.2 + (k // 2) * 0.95, 0.82, 11.95 + (k % 2) * 0.4, y + 0.45 + (k // 2) * 0.95, 0.95, random.choice(['GB_DarkGrey', 'GB_White', 'GB_Red', 'GB_Teal']))
    F.box(11.62, y + 0.02, 0.82, 12.58, y + 2.98, 1.2, 'GB_Glass')
# 4 two-sided shelves (cables, chargers, games, controllers, speakers)
for x in (14.6, 16.6): aisle(x, 6.2, 0.9, 4.5)
# 5 checkout counter with the till
F.box(14.6, 13.0, 0, 18.8, 14.0, 0.95, 'GB_PoliceBlue'); F.box(14.55, 12.95, 0.95, 18.85, 14.05, 1.0, 'GB_LightGrey')
F.box(16.4, 13.3, 1.0, 17.0, 13.8, 1.12, 'GB_DarkGrey'); F.box(16.5, 13.4, 1.12, 16.9, 13.5, 1.45, 'GB_Screen')   # till
F.box(15.0, 13.3, 1.0, 15.3, 13.55, 1.2, 'GB_DarkGrey')                                                         # card reader
F.box(17.6, 13.2, 1.0, 18.5, 13.8, 1.35, 'GB_Teal')                                                             # gift-card stand
# 6 pallet racking in the stock room: boxed TVs, consoles, laptops
def rack(x0, y0, x1, y1, h=2.4):
    for xp in [x0] + [x0 + k * 2.5 for k in range(1, int((x1 - x0) / 2.5) + 1) if x0 + k * 2.5 < x1 - 0.1] + [x1 - 0.08]:
        F.box(xp, y0, 0, xp + 0.08, y1, h, 'GB_Orange')
    for z in (0.1, 0.9, 1.7):
        F.box(x0, y0, z, x1, y1, z + 0.08, 'GB_Orange')
        fill_products(x0, y0, x1, y1, z + 0.08, 0.7, True, ['GB_Paper', 'GB_Paper', 'GB_White'], 0.35, 0.9)
rack(0.3, 0.3, 12.7, 1.05)
rack(1.6, 3.55, 10.2, 4.3)
# 8 office desk, chair, PC   9 filing cupboard
F.box(14.0, 0.5, 0, 16.2, 1.4, 0.75, 'GB_Wood')
F.box(14.8, 0.6, 0.75, 15.4, 0.75, 1.15, 'GB_Screen'); F.box(15.6, 0.7, 0, 15.85, 1.2, 0.45, 'GB_DarkGrey')
F.box(14.85, 1.6, 0, 15.4, 2.15, 0.48, 'GB_Seat'); F.box(14.85, 2.05, 0.48, 15.4, 2.15, 1.0, 'GB_Seat')
F.box(16.75, 0.3, 0, 17.35, 2.3, 1.3, 'GB_MidGrey')
# 10 + 11 secret room: rack of unboxed prototypes, small safe
F.box(19.3, 0.3, 0, 19.75, 4.2, 2.0, 'GB_MidGrey')
for z in (0.4, 0.9, 1.4):
    F.box(19.3, 0.3, z, 19.75, 4.2, z + 0.03, 'GB_LightGrey')
    fill_products(19.3, 0.3, 19.75, 4.2, z + 0.03, 0.25, False, ['GB_Screen', 'GB_DarkGrey', 'GB_White'])
F.box(17.8, 0.3, 0, 18.7, 1.2, 1.0, 'GB_DarkGrey'); F.box(18.1, 1.18, 0.4, 18.3, 1.23, 0.6, 'GB_Chrome')
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

# glass double door in the middle of the entrance (8.8-11.2), closed
for side, (a, b) in (('L', (8.8, 10.0)), ('R', (10.0, 11.2))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.16, 0.0, b - 0.02, D - 0.1, DOOR_H - 0.02, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.08, 0.12, 'GB_Chrome'),
                                (a + 0.02, D - 0.18, DOOR_H - 0.12, b - 0.02, D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.18, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.24, 0.9, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.4, 'GB_Chrome')])
# roller shutter, closed (smash 6 s): slats in front of the whole entrance
sh = [(DOOR[0], D + 0.02, 0, DOOR[1], D + 0.06, DOOR_H, 'GB_MidGrey')]
for k in range(1, 20):
    z = k * DOOR_H / 20
    sh.append((DOOR[0], D + 0.06, z - 0.02, DOOR[1], D + 0.08, z + 0.02, 'GB_DarkGrey'))
part('_Shutter', sh)
part('_DoorBack', [(0.08, 1.42, 0, 0.2, 2.78, 2.18, 'GB_MidGrey')])
part('_SecretDoor', [(17.45, 2.62, 0, 17.55, 3.78, H_WALL, 'GB_Purple')])
for i, x in enumerate((2.8, 5.0, 7.2), 1):        # the loot: pallets of boxed stock, 3 layers of cartons, strapped
    bx = [(x, 1.5, 0, x + 1.5, 2.9, 0.15, 'GB_Wood')]
    for layer in range(3):
        z0 = 0.15 + layer * 0.4
        for cx in range(2):
            for cy in range(2):
                bx.append((x + 0.06 + cx * 0.7, 1.56 + cy * 0.66, z0 + 0.01, x + 0.72 + cx * 0.7, 2.18 + cy * 0.66, z0 + 0.39,
                           'GB_Paper' if (cx + cy + layer) % 2 else 'GB_White'))
    for sx in (x + 0.45, x + 1.05):
        bx.append((sx, 1.54, 1.34, sx + 0.04, 2.86, 1.37, 'GB_DarkGrey'))
    part(f'_LootPallet_{i}', bx)
part('_SecretLoot', [(18.2, 3.0, 0, 18.9, 3.6, 0.45, 'GB_DarkGrey'), (18.25, 3.05, 0.45, 18.85, 3.55, 0.55, 'GB_Cash')])
part('_SecurityBox', [(7.6, -0.25, 1.0, 8.4, 0.0, 1.8, 'GB_Orange'), (7.8, -0.28, 1.3, 8.2, -0.25, 1.5, 'GB_DarkGrey'),
                      (7.93, -0.08, 1.8, 8.07, 0.0, H_WALL, 'GB_DarkGrey')])

# cameras (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 4.85, 45), (19.65, 4.85, 135), (0.35, 15.65, -45), (19.65, 15.65, 225), (12.65, 0.35, 155), (13.35, 4.15, -45)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.55)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.55)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
for i, x in enumerate((3.55, 5.75, 7.95), 1):
    empty(f'_MRK_Loot_Pallet_{i}', x, 2.2, 1.4, 'SPHERE', 0.3)
empty('_MRK_Key', 16.7, 13.55, 0.9, 'ARROWS', 0.2)          # taped under the till
empty('_MRK_Till', 16.7, 13.55, 1.0, 'CUBE', 0.1)
empty('_MRK_Shutter_Smash', 10.0, D + 0.6, 1.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_SecretLoot', 18.55, 3.3, 0.5, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
