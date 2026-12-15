# Builds BLD_ConvenienceStore_Plan in the open Blender file, from the canvas floor plan (14 x 12 m).
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 12).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_ConvenienceStore_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_ConvenienceStore_Plan'
ROOT_AT = Vector((230.0, -40.0, 0.0))
W, D = 14.0, 12.0
H_WALL, PARAPET = 3.5, 0.6
T_EXT, T_INT = 0.25, 0.12
random.seed(7)

def P(x, y, z=0.0):            # plan -> local Blender coords (relative to root)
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
    """Collects axis-aligned (or rotated) boxes with materials, then becomes one object."""
    def __init__(self):
        self.bm = bmesh.new(); self.mats = []
    def mi(self, m):
        if m not in self.mats: self.mats.append(m)
        return self.mats.index(m)
    def box(self, x0, y0, z0, x1, y1, z1, m, rot=None, pivot=None):
        # plan rectangle x0..x1, y0..y1 (plan coords), heights z0..z1
        a, b = P(min(x0, x1), max(y0, y1), z0), P(max(x0, x1), min(y0, y1), z1)
        self.raw(a, b, m, rot, pivot)
    def raw(self, a, b, m, rot=None, pivot=None):
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        vs = res['verts']
        size = b - a; c = (a + b) / 2
        bmesh.ops.scale(self.bm, vec=size, verts=vs)
        bmesh.ops.translate(self.bm, vec=c, verts=vs)
        if rot is not None:
            pv = pivot if pivot is not None else c
            bmesh.ops.rotate(self.bm, cent=pv, matrix=rot, verts=vs)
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

# ---------- SHELL: floors, walls, windows, sign, lot
S = Mesh()
# floors
S.box(0, 3.4, -0.1, W, D, 0, 'GB_Tile')                    # shop floor
S.box(0, 0, -0.1, W, 3.4, 0, 'GB_Concrete')                # back rooms + secret room
S.box(-3, D, -0.15, W + 3, D + 3.5, 0.05, 'GB_Concrete')   # pavement in front
S.box(W, -3, -0.15, W + 3, D, -0.02, 'GB_Asphalt')         # side alley (back door)
S.box(-3, -3, -0.15, W, 0, -0.02, 'GB_Asphalt')            # back lane

def wall_x(y, x0, x1, gaps, t, m, h=H_WALL, inner_side=None):
    """Wall along a horizontal plan line y, from x0 to x1, with door gaps [(a, b, top)]."""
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

EXT, INT = 'GB_WallB', 'GB_Interior'
HT = H_WALL + PARAPET
# exterior walls sit inside the 14 x 12 footprint
wall_x(0, 0, W, [], T_EXT, EXT, HT, inner_side=+1)                          # back
wall_y(0, 0, D, [], T_EXT, EXT, HT, inner_side=+1)                          # left
wall_y(W, 0, D, [(0.8, 2.0, 2.2)], T_EXT, EXT, HT, inner_side=-1)           # right, back door to the alley
# front: glass double door 5.0-8.4 and two big shop windows
FRONT_GAPS = [(5.0, 8.4, 2.6)]
WIN = [(0.6, 4.6), (8.8, 13.4)]
y0f, y1f = D - T_EXT, D
cur = 0.0
for a, b in [(0.6, 4.6), (5.0, 8.4), (8.8, 13.4)]:
    if a > cur: S.box(cur, y0f, 0, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, 0, W, y1f, HT, EXT)
for a, b in WIN:                               # sill below, wall above each window
    S.box(a, y0f, 0, b, y1f, 0.9, EXT)
    S.box(a, y0f, 2.7, b, y1f, HT, EXT)
    S.box(a, y1f - 0.14, 0.9, b, y1f - 0.1, 2.7, 'GB_Glass')            # glass pane
    for xm in [a + (b - a) * k / 3 for k in range(4)]:                   # mullions
        S.box(xm - 0.04, y1f - 0.16, 0.9, xm + 0.04, y1f - 0.06, 2.7, 'GB_Chrome')
S.box(5.0, y0f, 2.6, 8.4, y1f, HT, EXT)       # lintel over the entrance
# interior walls (doorways 1.2 m wide, 2.2 m high: ArtSource/Buildings/README rule)
wall_x(3.4, T_EXT, W - T_EXT, [(6.5, 7.7, 2.2), (12.4, 13.6, 2.2)], T_INT, INT)
wall_y(2.4, T_EXT, 3.4, [(1.15, 2.35, H_WALL)], T_INT, INT)    # secret room wall: the gap is filled by the secret door object
wall_y(8.0, T_EXT, 3.4, [], T_INT, INT)
wall_y(11.0, T_EXT, 3.4, [(1.4, 2.6, 2.2)], T_INT, INT)
# sign board + letters
S.box(3.5, D + 0.02, 2.85, 10.5, D + 0.3, 3.85, 'GB_Red')
S.box(4.6, D + 0.02, 2.66, 8.8, D + 1.4, 2.76, 'GB_Red')    # canopy over the entrance, below the sign
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'CORNER COMET'; txt.size = 0.62; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(7.0, D + 0.32, 3.35); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_White')); to.parent = root; col.objects.link(to)

# ---------- ROOF (hide when a player is inside)
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.2, 'GB_Roof')
R.box(11.5, 0.6, H_WALL + 0.2, 13.2, 2.2, H_WALL + 1.1, 'GB_MidGrey')   # AC unit
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
PRODUCT = ['GB_Red', 'GB_Yellow', 'GB_Teal', 'GB_Orange', 'GB_PoliceBlue', 'GB_Plant', 'GB_White', 'GB_Purple']

def fill_products(x0, y0, x1, y1, z, h_max, along_x, mats=PRODUCT):
    """Rows of product packs on one shelf board."""
    L = (x1 - x0) if along_x else (y1 - y0)
    p = 0.03
    while p < L - 0.12:
        wdt = random.uniform(0.1, 0.24); hgt = random.uniform(0.12, h_max)
        m = random.choice(mats)
        if along_x: F.box(x0 + p, y0 + 0.04, z, x0 + p + wdt, y1 - 0.04, z + hgt, m)
        else: F.box(x0 + 0.04, y0 + p, z, x1 - 0.04, y0 + p + wdt, z + hgt, m)
        p += wdt + 0.02

def wall_shelf(x0, y0, w, d, h, back_side, boards=5, m='GB_LightGrey'):
    """Gondola against a wall. back_side: which plan side the back panel is on ('x0','x1','y0','y1')."""
    x1, y1 = x0 + w, y0 + d
    along_x = w >= d
    bt = 0.04
    if back_side == 'y0': F.box(x0, y0, 0, x1, y0 + bt, h, m)
    if back_side == 'y1': F.box(x0, y1 - bt, 0, x1, y1, h, m)
    if back_side == 'x0': F.box(x0, y0, 0, x0 + bt, y1, h, m)
    if back_side == 'x1': F.box(x1 - bt, y0, 0, x1, y1, h, m)
    if along_x:
        F.box(x0, y0, 0, x0 + 0.04, y1, h, m); F.box(x1 - 0.04, y0, 0, x1, y1, h, m)
    else:
        F.box(x0, y0, 0, x1, y0 + 0.04, h, m); F.box(x0, y1 - 0.04, 0, x1, y1, h, m)
    F.box(x0, y0, 0, x1, y1, 0.12, 'GB_DarkGrey')     # kick plate
    gap = (h - 0.2) / boards
    for k in range(boards):
        z = 0.12 + k * gap
        F.box(x0, y0, z, x1, y1, z + 0.025, m)
        fill_products(x0, y0, x1, y1, z + 0.025, gap * 0.8, along_x)

def aisle(x0, y0, w, d, h=1.6, boards=4):
    """Two-sided aisle gondola, long along plan y."""
    xm = x0 + w / 2
    F.box(xm - 0.03, y0, 0, xm + 0.03, y0 + d, h, 'GB_LightGrey')
    F.box(x0, y0, 0, x0 + w, y0 + d, 0.12, 'GB_DarkGrey')
    F.box(x0, y0, 0, x0 + w, y0 + 0.04, h, 'GB_LightGrey'); F.box(x0, y0 + d - 0.04, 0, x0 + w, y0 + d, h, 'GB_LightGrey')
    gap = (h - 0.2) / boards
    for k in range(boards):
        z = 0.12 + k * gap
        F.box(x0, y0, z, x0 + w, y0 + d, z + 0.025, 'GB_LightGrey')
        fill_products(x0, y0, xm - 0.03, y0 + d, z + 0.025, gap * 0.8, False)
        fill_products(xm + 0.03, y0, x0 + w, y0 + d, z + 0.025, gap * 0.8, False)
    F.box(x0 - 0.02, y0 + d, h - 0.35, x0 + w + 0.02, y0 + d + 0.03, h, 'GB_Orange')    # end-cap price sign

# 1 wall shelves (crisps, biscuits, bread, sweets, noodles)
wall_shelf(0.25, 4.3, 0.5, 6.6, 1.8, 'x0')
wall_shelf(0.9, 3.46, 5.4, 0.6, 1.8, 'y0')
# 2 aisle shelves
for x in (2.4, 4.5, 6.6): aisle(x, 5.6, 0.9, 4.4)
# 3 drinks fridges, glass doors face the shop (+plan y)
for x in (8.3, 9.6, 10.9):
    F.box(x, 3.46, 0, x + 1.25, 3.52, 2.0, 'GB_White')                 # back
    F.box(x, 3.46, 0, x + 0.05, 4.35, 2.0, 'GB_White'); F.box(x + 1.2, 3.46, 0, x + 1.25, 4.35, 2.0, 'GB_White')   # sides
    F.box(x, 3.46, 1.92, x + 1.25, 4.35, 2.0, 'GB_White'); F.box(x, 3.46, 0, x + 1.25, 4.35, 0.12, 'GB_DarkGrey')  # top, base
    F.box(x + 0.05, 4.33, 0.12, x + 1.2, 4.35, 1.92, 'GB_Glass')
    F.box(x + 1.05, 4.35, 0.8, x + 1.1, 4.42, 1.4, 'GB_Chrome')          # handle
    for k in range(5):
        z = 0.2 + k * 0.36
        F.box(x + 0.08, 3.6, z, x + 1.17, 4.3, z + 0.02, 'GB_LightGrey')
        fill_products(x + 0.08, 3.6, x + 1.17, 4.3, z + 0.02, 0.28, True, ['GB_Teal', 'GB_Red', 'GB_White', 'GB_Yellow', 'GB_Plant'])
# 4 L-shaped counter, 1.0 m high
F.box(9.4, 9.0, 0, 13.0, 10.0, 0.95, 'GB_Wood'); F.box(9.35, 8.95, 0.95, 13.05, 10.05, 1.0, 'GB_LightGrey')
F.box(12.0, 7.2, 0, 13.0, 9.0, 0.95, 'GB_Wood'); F.box(11.95, 7.15, 0.95, 13.05, 9.0, 1.0, 'GB_LightGrey')
F.box(11.2, 9.2, 1.0, 11.6, 9.5, 1.25, 'GB_DarkGrey')          # card reader
F.box(12.2, 9.3, 1.0, 12.8, 9.8, 1.15, 'GB_Yellow')            # gum and lottery tickets
# 5 cigarette cupboard behind the counter (locked)
F.box(13.3, 6.9, 0, 13.75, 9.5, 2.0, 'GB_Wood'); F.box(13.27, 6.95, 0.9, 13.3, 9.45, 1.95, 'GB_Glass')
# 6 snack stand
F.box(1.2, 10.9, 0, 3.0, 11.6, 1.0, 'GB_Wood'); fill_products(1.2, 10.9, 3.0, 11.6, 1.0, 0.25, True)
# 7 stock room racks (metal)
for y in (0.3, 2.6):
    x0, x1, y1 = 2.6, 7.8, y + 0.55
    for xp in (x0, (x0 + x1) / 2, x1 - 0.05): F.box(xp, y, 0, xp + 0.05, y1, 2.2, 'GB_MidGrey')
    for z in (0.15, 0.85, 1.55, 2.15):
        F.box(x0, y, z, x1, y1, z + 0.04, 'GB_MidGrey')
        if z < 2.1: fill_products(x0, y, x1, y1, z + 0.04, 0.5, True, ['GB_Paper', 'GB_Wood'])
# 8 stacked delivery boxes
for x in (3.0, 4.5):
    F.box(x, 1.1, 0, x + 1.2, 2.1, 0.6, 'GB_Paper'); F.box(x + 0.1, 1.2, 0.6, x + 1.0, 2.0, 1.1, 'GB_Paper')
# 9 office desk, chair, monitor
F.box(8.2, 0.35, 0, 10.0, 1.15, 0.75, 'GB_Wood')
F.box(8.9, 0.45, 0.75, 9.5, 0.6, 1.15, 'GB_Screen')
F.box(8.85, 1.35, 0, 9.4, 1.9, 0.48, 'GB_Seat'); F.box(8.85, 1.8, 0.48, 9.4, 1.9, 1.0, 'GB_Seat')
# 10 small office safe (decor)
F.box(9.9, 2.2, 0, 10.8, 3.1, 1.0, 'GB_DarkGrey')
# 11 cleaning cupboard
F.box(13.2, 0.3, 0, 13.75, 2.3, 2.0, 'GB_Wood')
# 12 + 13: secret room: floor safe and shelf
F.box(0.3, 0.3, 0, 1.3, 1.3, 0.9, 'GB_DarkGrey'); F.box(0.55, 1.28, 0.35, 0.75, 1.33, 0.55, 'GB_Chrome')
wall_shelf(0.3, 1.6, 0.5, 1.6, 1.8, 'x0', boards=4, m='GB_Wood')
F.box(1.4, 2.6, 0, 2.2, 3.2, 0.5, 'GB_Paper')                     # cigarette cartons
fit = F.done('_Fittings')

# ---------- separate objects (doors, loot, security)
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

# glass double door, closed: two leaves
for side, (a, b) in (('L', (5.0, 6.7)), ('R', (6.7, 8.4))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.16, 0.0, b - 0.02, D - 0.1, 2.58, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.08, 0.12, 'GB_Chrome'),
                                (a + 0.02, D - 0.18, 2.48, b - 0.02, D - 0.08, 2.58, 'GB_Chrome'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.18, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.08, 2.58, 'GB_Chrome'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.24, 0.9, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.3, 'GB_Chrome')])
part('_DoorBack', [(W - 0.2, 0.82, 0, W - 0.08, 1.98, 2.18, 'GB_MidGrey')])
part('_SecretDoor', [(2.35, 1.17, 0, 2.45, 2.33, H_WALL, 'GB_Purple')])
part('_Register', [(9.9, 9.2, 1.0, 10.5, 9.75, 1.12, 'GB_DarkGrey'), (10.0, 9.3, 1.12, 10.4, 9.4, 1.45, 'GB_Screen')])
part('_SecretLoot', [(0.45, 0.45, 0.9, 1.15, 1.15, 1.1, 'GB_Cash')])
part('_SecurityBox', [(W, 5.0, 1.0, W + 0.25, 5.8, 1.8, 'GB_Orange'), (W + 0.25, 5.2, 1.3, W + 0.28, 5.6, 1.5, 'GB_DarkGrey'),
                      (W, 5.33, 1.8, W + 0.08, 5.47, H_WALL, 'GB_DarkGrey')])         # conduit up the wall

# cameras: body on a bracket, yaw from the plan facing, tilted 30 deg down
CAMS = [(0.35, 3.75, 45), (13.65, 3.75, 135), (0.35, 11.65, -45), (7.65, 0.35, 160), (11.3, 0.35, 45)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, 2.95)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.35)), 'GB_DarkGrey')     # bracket to the ceiling
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers (empties export as transforms)
empty('_MRK_Loot_Register', 10.2, 9.5, 1.0, 'SPHERE', 0.25)
empty('_MRK_Key', 10.2, 9.5, 1.0, 'ARROWS', 0.2)          # the key for another building is in the register drawer
empty('_MRK_SecretLoot', 0.8, 0.8, 0.9, 'SPHERE', 0.25)
empty('_MRK_Clerk', 10.8, 8.2, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Alarm', 12.5, 8.6, 0.8, 'CUBE', 0.08)
empty('_MRK_Spawn_Clerk', 10.8, 8.2, 0.0, 'CIRCLE', 0.4)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
