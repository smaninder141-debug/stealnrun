# Builds BLD_Laundromat_Plan in the open Blender file, from the canvas floor plan (16 x 12 m, one floor).
# A fence: pass bags through the office hatch, or park in the 4 x 7 m bay in the side alley by the back door.
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 12).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_Laundromat_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_Laundromat_Plan'
ROOT_AT = Vector((420.0, -40.0, 0.0))
W, D = 16.0, 12.0
H_WALL, PARAPET = 3.8, 0.6          # README: laundromat 3.8 m
T_EXT, T_INT = 0.25, 0.12
random.seed(9)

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
        self._mat(vs, m)
    def cyl(self, x, y, z, r, depth, axis, m, seg=20):
        """Cylinder centred at plan (x, y, z); axis 'x' (porthole on a side-wall machine) or 'z' (a drum)."""
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=depth)
        vs = res['verts']
        if axis == 'x':
            bmesh.ops.rotate(self.bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.radians(90), 3, 'Y'), verts=vs)
        bmesh.ops.translate(self.bm, vec=P(x, y, z), verts=vs)
        self._mat(vs, m)
    def _mat(self, vs, m):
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
S.box(0, 3.5, -0.1, W, D, 0, 'GB_Tile')                   # laundry
S.box(0, 0, -0.1, W, 3.5, 0, 'GB_Concrete')               # office, secret room, storage
S.box(-3, D, -0.15, W + 9, D + 3.5, 0.05, 'GB_Concrete')  # pavement in front
S.box(-3, -3, -0.15, 0, D, -0.02, 'GB_Concrete')          # passage on the left (security box)
S.box(0, -3, -0.15, W, 0, -0.02, 'GB_Asphalt')            # back lane
S.box(W, -3, -0.15, W + 9, D, -0.02, 'GB_Asphalt')        # side alley on the right (back door, fence bay)
# fence bay in the side alley, 7 m along the wall x 4 m, centred on the back door
BAY = (W + 0.3, -0.3, W + 7.3, 3.7)
for (x0, y0, x1, y1) in ((BAY[0], BAY[1], BAY[2], BAY[1] + 0.12), (BAY[0], BAY[3] - 0.12, BAY[2], BAY[3]), (BAY[2] - 0.12, BAY[1], BAY[2], BAY[3])):
    S.box(x0, y0, -0.02, x1, y1, 0.0, 'GB_Line')
for k in range(5):
    S.box(W + 0.3, BAY[1] + 0.4 + k * 0.7, -0.02, W + 0.9, BAY[1] + 0.6 + k * 0.7, 0.0, 'GB_Yellow')
for y in (BAY[1] - 0.3, BAY[3] + 0.05):
    S.box(W + 0.3, y, 0, W + 0.55, y + 0.25, 0.9, 'GB_Yellow')

def wall_x(y, x0, x1, gaps, t, m, h=H_WALL, inner_side=None):
    y0, y1 = (y - t / 2, y + t / 2) if inner_side is None else ((y, y + t) if inner_side > 0 else (y - t, y))
    cur = x0
    for a, b, bot, top in sorted(gaps):
        if a > cur: S.box(cur, y0, 0, a, y1, h, m)
        if bot > 0: S.box(a, y0, 0, b, y1, bot, m)
        if top < h: S.box(a, y0, top, b, y1, h, m)
        cur = b
    if cur < x1: S.box(cur, y0, 0, x1, y1, h, m)

def wall_y(x, y0, y1, gaps, t, m, h=H_WALL, inner_side=None):
    x0, x1 = (x - t / 2, x + t / 2) if inner_side is None else ((x, x + t) if inner_side > 0 else (x - t, x))
    cur = y0
    for a, b, bot, top in sorted(gaps):
        if a > cur: S.box(x0, cur, 0, x1, a, h, m)
        if bot > 0: S.box(x0, a, 0, x1, b, bot, m)
        if top < h: S.box(x0, a, top, x1, b, h, m)
        cur = b
    if cur < y1: S.box(x0, cur, 0, x1, y1, h, m)

EXT, INT = 'GB_WallF', 'GB_Interior'
HT = H_WALL + PARAPET
wall_x(0, 0, W, [], T_EXT, EXT, HT, inner_side=+1)                              # back
wall_y(0, 0, D, [], T_EXT, EXT, HT, inner_side=+1)                              # left
wall_y(W, 0, D, [(1.0, 2.4, 0, 2.4)], T_EXT, EXT, HT, inner_side=-1)            # right: steel door to the fence bay
# front: glass double door 6.2-9.6, big windows either side
y0f, y1f = D - T_EXT, D
DOOR = (6.2, 9.6); DOOR_H = 2.5
WIN = [(0.6, 5.8), (10.0, 15.4)]
cur = 0.0
for a, b in sorted(WIN + [DOOR]):
    if a > cur: S.box(cur, y0f, 0, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, 0, W, y1f, HT, EXT)
for a, b in WIN:
    S.box(a, y0f, 0, b, y1f, 0.6, EXT); S.box(a, y0f, 2.8, b, y1f, HT, EXT)
    S.box(a, y1f - 0.14, 0.6, b, y1f - 0.1, 2.8, 'GB_Glass')
    for k in range(5):
        xm = a + (b - a) * k / 4
        S.box(xm - 0.04, y1f - 0.16, 0.6, xm + 0.04, y1f - 0.06, 2.8, 'GB_Chrome')
S.box(DOOR[0], y0f, DOOR_H, DOOR[1], y1f, HT, EXT)
# interior wall y = 3.5: selling hatch (sill 1.0, top 2.0), office staff door, storage door
wall_x(3.5, T_EXT, W - T_EXT, [(1.0, 3.4, 1.0, 2.0), (4.6, 5.8, 0, 2.2), (12.2, 13.4, 0, 2.2)], T_INT, INT)
wall_y(7.0, T_EXT, 3.5, [(1.2, 2.4, 0, H_WALL)], T_INT, INT)                     # office | secret room (door object fills the gap)
wall_y(9.4, T_EXT, 3.5, [], T_INT, INT)                                          # secret room | storage
# sign: teal board, white letters
S.box(3.5, D + 0.02, 2.95, 12.5, D + 0.3, 3.75, 'GB_Teal')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'SUDS CITY'; txt.size = 0.65; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(8.0, D + 0.32, 3.35); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_White')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.2, 'GB_Roof')
for x in (1.0, 4.0, 7.0):                                     # dryer vent stacks
    R.cyl(14.5, x + 3.5, H_WALL + 0.6, 0.2, 0.8, 'z', 'GB_Chrome')
R.box(2.0, 0.8, H_WALL + 0.2, 4.0, 2.4, H_WALL + 1.0, 'GB_MidGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
LAUNDRY = ['GB_White', 'GB_PoliceBlue', 'GB_Red', 'GB_Teal', 'GB_Yellow', 'GB_Purple', 'GB_Fabric']
# 1 washing machines along the left wall, portholes facing the room
for k in range(7):
    y = 4.2 + 0.95 * k
    F.box(0.25, y, 0, 1.05, y + 0.85, 0.9, 'GB_White'); F.box(0.25, y, 0.9, 1.05, y + 0.85, 0.93, 'GB_LightGrey')
    F.cyl(1.07, y + 0.425, 0.45, 0.28, 0.04, 'x', 'GB_Chrome'); F.cyl(1.09, y + 0.425, 0.45, 0.23, 0.04, 'x', 'GB_Glass')
    F.box(1.05, y + 0.6, 0.78, 1.08, y + 0.8, 0.86, 'GB_DarkGrey')                          # coin slot panel
# 2 stacked dryers along the right wall
for k in range(6):
    y = 4.2 + 0.95 * k
    for z0 in (0.0, 0.9):
        F.box(15.0, y, z0, 15.75, y + 0.85, z0 + 0.88, 'GB_LightGrey')
        F.cyl(14.98, y + 0.425, z0 + 0.45, 0.28, 0.04, 'x', 'GB_Chrome'); F.cyl(14.96, y + 0.425, z0 + 0.45, 0.23, 0.04, 'x', 'GB_Glass')
    F.box(14.97, y + 0.1, 1.82, 15.0, y + 0.75, 1.9, 'GB_DarkGrey')
# 3 folding tables with folded clothes and baskets
for x in (4.6, 9.0):
    F.box(x, 5.8, 0.85, x + 3.0, 7.0, 0.9, 'GB_White')
    for (lx, ly) in ((x + 0.05, 5.85), (x + 2.9, 5.85), (x + 0.05, 6.9), (x + 2.9, 6.9)):
        F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.85, 'GB_Chrome')
    for k in range(4):
        F.box(x + 0.2 + k * 0.5, 6.0, 0.9, x + 0.6 + k * 0.5, 6.35, 0.9 + random.uniform(0.08, 0.22), random.choice(LAUNDRY))
    F.box(x + 2.2, 6.3, 0.9, x + 2.85, 6.85, 1.2, 'GB_PoliceBlue')                         # basket
# 4 plastic chairs by the window, facing the machines
for k in range(4):
    x = 5.2 + 0.8 * k
    F.box(x, 10.6, 0, x + 0.5, 11.1, 0.44, 'GB_Orange'); F.box(x, 11.03, 0.44, x + 0.5, 11.1, 0.85, 'GB_Orange')
# 5 laundry carts with bags of dirty laundry
for x in (4.8, 8.4, 11.6):
    F.box(x, 8.2, 0.2, x + 0.8, 9.0, 0.25, 'GB_Chrome')
    for (cx, cy) in ((0, 0), (0.75, 0), (0, 0.75), (0.75, 0.75)):
        F.box(x + cx, 8.2 + cy, 0, x + cx + 0.05, 8.25 + cy, 0.85, 'GB_Chrome')
    F.box(x + 0.08, 8.28, 0.25, x + 0.72, 8.92, 0.75, random.choice(['GB_Fabric', 'GB_PoliceBlue', 'GB_White']))
# 6 change machine
F.box(13.2, 10.9, 0, 14.1, 11.6, 1.7, 'GB_Yellow'); F.box(13.4, 10.88, 0.9, 13.9, 10.9, 1.4, 'GB_DarkGrey')
# 7 office counter at the hatch: money-counting machine, rubber bands, ledger
F.box(0.5, 2.64, 0, 3.7, 3.44, 0.98, 'GB_Wood'); F.box(0.45, 2.6, 0.98, 3.75, 3.44, 1.02, 'GB_LightGrey')
F.box(1.3, 2.75, 1.02, 1.75, 3.15, 1.25, 'GB_DarkGrey'); F.box(2.2, 2.8, 1.02, 2.6, 3.1, 1.05, 'GB_PoliceBlue')
F.box(2.9, 2.8, 1.02, 3.1, 3.0, 1.06, 'GB_Yellow')
F.box(1.0, 3.56, 0.95, 3.4, 3.85, 1.0, 'GB_LightGrey')                                        # ledge on the laundry side
F.box(2.0, 1.5, 0, 2.5, 2.0, 0.46, 'GB_Seat'); F.box(2.0, 1.5, 0.46, 2.5, 1.58, 0.95, 'GB_Seat')   # owner's chair
# 8 storage shelf: detergent drums, softener, hangers, spare parts
F.box(9.6, 0.25, 0, 15.7, 0.85, 0.08, 'GB_MidGrey')
for z in (1.0, 1.8):
    F.box(9.6, 0.25, z, 15.7, 0.85, z + 0.04, 'GB_MidGrey')
for x in (9.6, 12.6, 15.62):
    F.box(x, 0.25, 0, x + 0.08, 0.85, 2.4, 'GB_MidGrey')
for k in range(9):
    F.cyl(9.95 + k * 0.62, 0.55, 0.08 + 0.4, 0.26, 0.8, 'z', random.choice(['GB_PoliceBlue', 'GB_Teal', 'GB_White']))
for k in range(14):
    F.box(9.8 + k * 0.42, 0.35, 1.04, 10.1 + k * 0.42, 0.75, 1.04 + random.uniform(0.25, 0.55), random.choice(['GB_Purple', 'GB_Teal', 'GB_Paper']))
for k in range(10):
    F.box(9.8 + k * 0.6, 0.35, 1.84, 10.3 + k * 0.6, 0.75, 2.1, 'GB_Paper')
F.box(13.0, 2.4, 0, 14.0, 3.2, 0.9, 'GB_Paper'); F.box(14.2, 2.5, 0, 15.0, 3.2, 0.7, 'GB_Paper')     # boxed spare parts
# 9 desk with phone and accounts book, chair
F.box(4.3, 0.4, 0.74, 6.5, 1.2, 0.78, 'GB_Wood')
for (lx, ly) in ((4.35, 0.45), (6.4, 0.45), (4.35, 1.1), (6.4, 1.1)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.74, 'GB_Wood')
F.box(4.6, 0.55, 0.78, 4.8, 0.75, 0.85, 'GB_DarkGrey'); F.box(5.3, 0.6, 0.78, 5.7, 0.9, 0.81, 'GB_Red')
F.box(5.15, 1.35, 0, 5.65, 1.85, 0.46, 'GB_Seat'); F.box(5.15, 1.77, 0.46, 5.65, 1.85, 0.95, 'GB_Seat')
# 10 safe (the laundered cash, decor)
F.box(6.0, 2.4, 0, 6.8, 3.2, 1.0, 'GB_DarkGrey'); F.box(5.96, 2.7, 0.4, 6.0, 2.9, 0.6, 'GB_Chrome')
# 11 cash cage and 12 counting table in the secret room
F.box(7.25, 0.25, 0, 9.15, 0.95, 0.05, 'GB_DarkGrey')
p = 7.25
while p < 9.15:
    F.box(p, 0.92, 0, p + 0.03, 0.95, 2.0, 'GB_Chrome'); p += 0.15
F.box(7.25, 0.25, 1.97, 9.15, 0.95, 2.0, 'GB_Chrome')
for z in (0.05, 0.75, 1.35):
    F.box(7.25, 0.25, z, 9.15, 0.9, z + 0.03, 'GB_MidGrey')
    for k in range(5):
        F.box(7.35 + k * 0.36, 0.35, z + 0.03, 7.65 + k * 0.36, 0.8, z + 0.33, 'GB_Cash')
F.box(7.6, 2.0, 0.78, 8.9, 3.0, 0.82, 'GB_Wood')
for (lx, ly) in ((7.65, 2.05), (8.8, 2.05), (7.65, 2.9), (8.8, 2.9)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.78, 'GB_Wood')
F.box(7.8, 2.3, 0.82, 8.25, 2.7, 1.05, 'GB_DarkGrey')
for k in range(3): F.box(8.4, 2.15 + k * 0.25, 0.82, 8.75, 2.35 + k * 0.25, 0.9, 'GB_Cash')
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (6.2, 7.9)), ('R', (7.9, 9.6))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.16, 0.0, b - 0.02, D - 0.1, DOOR_H - 0.02, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.08, 0.12, 'GB_Chrome'),
                                (a + 0.02, D - 0.18, DOOR_H - 0.12, b - 0.02, D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.18, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.24, 0.9, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.4, 'GB_Chrome')])
part('_DoorBack', [(W - 0.2, 1.02, 0, W - 0.08, 2.38, 2.38, 'GB_MidGrey'), (W - 0.08, 2.1, 0.95, W, 2.2, 1.05, 'GB_Chrome')])
part('_DoorOffice', [(4.62, 3.44, 0, 5.78, 3.56, 2.18, 'GB_Wood')])
part('_SecretDoor', [(6.95, 1.22, 0, 7.05, 2.38, H_WALL, 'GB_Purple')])
part('_SecretLoot_1', [(7.45, 1.25, 0, 7.95, 1.65, 0.4, 'GB_DarkGrey'), (7.5, 1.3, 0.4, 7.9, 1.6, 0.43, 'GB_Cash')])
part('_SecretLoot_2', [(8.55, 1.25, 0, 9.05, 1.65, 0.4, 'GB_DarkGrey'), (8.6, 1.3, 0.4, 9.0, 1.6, 0.43, 'GB_Cash')])
part('_SecurityBox', [(-0.25, 7.6, 1.0, 0, 8.4, 1.8, 'GB_Orange'), (-0.28, 7.8, 1.3, -0.25, 8.2, 1.5, 'GB_DarkGrey'),
                      (-0.08, 7.93, 1.8, 0, 8.07, H_WALL, 'GB_DarkGrey')])

# cameras on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 3.85, 45), (15.65, 3.85, 135), (0.35, 11.65, -45), (15.65, 11.65, 225), (0.35, 0.35, 30), (15.65, 0.35, 160)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.5)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.5)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_SellHatch', 2.2, 4.2, 0.0, 'SINGLE_ARROW', 0.8)        # laundry side of the hatch
empty('_MRK_Owner', 2.0, 1.6, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_FenceBay', (BAY[0] + BAY[2]) / 2, (BAY[1] + BAY[3]) / 2, 0.0, 'CIRCLE', 2.0)
empty('_MRK_Key', 8.8, 8.6, 0.6, 'ARROWS', 0.2)                    # jacket pocket in the middle laundry cart
empty('_MRK_SecretLoot_1', 7.7, 1.45, 0.5, 'SPHERE', 0.25)
empty('_MRK_SecretLoot_2', 8.8, 1.45, 0.5, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
