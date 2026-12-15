# Builds BLD_JewelryStore_Plan in the open Blender file, from the canvas floor plan (15 x 15 m).
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 15).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_JewelryStore_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_JewelryStore_Plan'
ROOT_AT = Vector((295.0, -40.0, 0.0))
W, D = 15.0, 15.0
H_WALL, PARAPET = 4.2, 0.6          # README: jewelry store 4.2 m
T_EXT, T_INT = 0.25, 0.12
random.seed(23)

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
S.box(0, 4, -0.1, W, D, 0, 'GB_Tile')                      # showroom
S.box(0, 0, -0.1, 9, 4, 0, 'GB_Floor')                     # workshop
S.box(9, 0, -0.1, W, 4, 0, 'GB_Concrete')                  # safe room + secret room
S.box(-3, D, -0.15, W + 3, D + 3.5, 0.05, 'GB_Concrete')   # pavement in front
S.box(-3, -3, -0.15, 0, D, -0.02, 'GB_Asphalt')            # alley on the left (back door)
S.box(0, -3, -0.15, W + 3, 0, -0.02, 'GB_Asphalt')         # back lane
S.box(W, 0, -0.15, W + 3, D, -0.02, 'GB_Asphalt')          # side passage on the right (security box)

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

EXT, INT, VAULT = 'GB_WallD', 'GB_Interior', 'GB_Concrete'
HT = H_WALL + PARAPET
wall_x(0, 0, W, [], T_EXT, EXT, HT, inner_side=+1)                         # back
wall_y(0, 0, D, [(1.0, 2.2, 2.2)], T_EXT, EXT, HT, inner_side=+1)          # left, back door to the alley
wall_y(W, 0, D, [], T_EXT, EXT, HT, inner_side=-1)                         # right
# front: glass double door 5.6-9.4, a display window either side
y0f, y1f = D - T_EXT, D
DOOR = (5.6, 9.4); DOOR_H = 2.8
WIN = [(0.8, 5.0), (10.0, 14.2)]
cur = 0.0
for a, b in sorted(WIN + [DOOR]):
    if a > cur: S.box(cur, y0f, 0, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, 0, W, y1f, HT, EXT)
for a, b in WIN:
    S.box(a, y0f, 0, b, y1f, 0.7, EXT)
    S.box(a, y0f, 2.8, b, y1f, HT, EXT)
    S.box(a, y1f - 0.14, 0.7, b, y1f - 0.1, 2.8, 'GB_Glass')
    for xm in [a + (b - a) * k / 3 for k in range(4)]:
        S.box(xm - 0.04, y1f - 0.16, 0.7, xm + 0.04, y1f - 0.06, 2.8, 'GB_Chrome')
S.box(DOOR[0], y0f, DOOR_H, DOOR[1], y1f, HT, EXT)
# interior walls: doorways 1.2 m x 2.2 m; the safe room has 0.25 m walls
wall_x(4.0, T_EXT, W - T_EXT, [(7.4, 8.6, 2.2)], T_INT, INT)            # back rooms | showroom
wall_y(9.0, T_EXT, 4.0, [(1.4, 2.6, 2.2)], 0.25, VAULT)                 # workshop | safe room
wall_y(12.6, T_EXT, 4.0, [(1.5, 2.7, H_WALL)], 0.25, VAULT)             # safe room | secret room (door object fills the gap)
# sign board with a gold name, small canopy
S.box(4.2, D + 0.02, 3.2, 10.8, D + 0.3, 4.0, 'GB_DarkGrey')
S.box(5.4, D + 0.02, 2.86, 9.6, D + 1.0, 2.94, 'GB_DarkGrey')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'HALCYON JEWELERS'; txt.size = 0.5; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(7.5, D + 0.32, 3.6); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Yellow')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.2, 'GB_Roof')
R.box(1.5, 0.8, H_WALL + 0.2, 3.3, 2.4, H_WALL + 1.0, 'GB_MidGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
JEWEL = ['GB_Yellow', 'GB_Yellow', 'GB_Chrome', 'GB_Teal', 'GB_Red', 'GB_White']

def jewels(x0, y0, x1, y1, z, n):
    """Small pieces laid out in a grid on a velvet tray."""
    cols = max(1, int((x1 - x0) / 0.25)); rows = max(1, int((y1 - y0) / 0.25))
    k = 0
    for r in range(rows):
        for c in range(cols):
            if k >= n: return
            cx = x0 + (c + 0.5) * (x1 - x0) / cols; cy = y0 + (r + 0.5) * (y1 - y0) / rows
            s = random.uniform(0.04, 0.08)
            F.box(cx - s, cy - s, z, cx + s, cy + s, z + random.uniform(0.02, 0.06), random.choice(JEWEL))
            k += 1

# 2 tall glass wall cabinets (clocks, silver cutlery, crystal)
for x0 in (0.25, 14.25):
    x1 = x0 + 0.5
    F.box(x0, 4.8, 0, x1, 8.4, 0.9, 'GB_Wood'); F.box(x0, 4.8, 2.1, x1, 8.4, 2.25, 'GB_Wood')
    for z in (1.3, 1.7):
        F.box(x0, 4.85, z, x1, 8.35, z + 0.02, 'GB_Glass')
    for z in (0.9, 1.32, 1.72):
        for k in range(6):
            yy = 5.0 + k * 0.55
            F.box(x0 + 0.12, yy, z + 0.02, x0 + 0.38, yy + 0.25, z + 0.02 + random.uniform(0.12, 0.3), random.choice(['GB_Chrome', 'GB_Wood', 'GB_White', 'GB_Yellow']))
    fx = x1 - 0.03 if x0 < 1 else x0 + 0.0
    F.box(fx, 4.8, 0.9, fx + 0.03, 8.4, 2.1, 'GB_Glass')
# 3 counter with register, ring sizer, gift boxes
F.box(10.4, 12.6, 0, 14.0, 13.5, 0.95, 'GB_Wood'); F.box(10.35, 12.55, 0.95, 14.05, 13.55, 1.0, 'GB_White')
F.box(12.0, 12.75, 1.0, 12.5, 13.2, 1.12, 'GB_DarkGrey'); F.box(12.1, 12.85, 1.12, 12.4, 12.95, 1.4, 'GB_Screen')
F.box(10.6, 12.8, 1.0, 10.75, 12.95, 1.25, 'GB_Chrome')                     # ring sizer
for k in range(3): F.box(13.0 + k * 0.28, 12.8, 1.0, 13.2 + k * 0.28, 13.0, 1.08, 'GB_Red')   # gift boxes
# 4 customer chairs and 5 side table
for x in (1.2, 3.4):
    F.box(x, 12.6, 0, x + 0.7, 13.3, 0.45, 'GB_Seat'); F.box(x, 13.2, 0.45, x + 0.7, 13.3, 0.95, 'GB_Seat')
F.box(2.0, 12.4, 0, 3.3, 13.5, 0.55, 'GB_Wood'); F.box(2.3, 12.7, 0.55, 2.9, 13.1, 0.6, 'GB_Paper')
F.box(1.4, 14.15, 0, 4.6, 14.65, 0.7, 'GB_White')                           # window display plinth
jewels(1.5, 14.2, 4.5, 14.6, 0.7, 10)
# 6 workbench: magnifier lamp, trays, tools   7 packaging cupboard
F.box(2.8, 0.3, 0, 7.0, 1.1, 0.9, 'GB_Wood')
F.box(3.3, 0.35, 0.9, 3.4, 0.45, 1.5, 'GB_MidGrey'); F.box(3.2, 0.4, 1.45, 3.7, 0.8, 1.52, 'GB_White')   # magnifier lamp
for k in range(4): F.box(4.0 + k * 0.6, 0.45, 0.9, 4.45 + k * 0.6, 0.85, 0.94, 'GB_Red')                # repair trays
F.box(4.6, 1.3, 0, 5.1, 1.8, 0.5, 'GB_Seat')                                                           # stool
F.box(0.3, 2.9, 0, 2.5, 3.6, 2.0, 'GB_Wood')
# 8 big safe (decor)   9 shelf of ledgers and files
F.box(11.0, 0.3, 0, 12.3, 1.6, 1.4, 'GB_DarkGrey'); F.box(11.5, 1.58, 0.6, 11.8, 1.64, 0.9, 'GB_Chrome')
F.box(9.3, 3.1, 0, 12.3, 3.7, 2.0, 'GB_MidGrey')
for z in (0.4, 0.8, 1.2, 1.6):
    F.box(9.3, 3.1, z, 12.3, 3.7, z + 0.02, 'GB_LightGrey')
    p = 9.35
    while p < 12.15:
        wdt = random.uniform(0.06, 0.12)
        F.box(p, 3.15, z + 0.02, p + wdt, 3.6, z + 0.02 + random.uniform(0.25, 0.33), random.choice(['GB_PoliceBlue', 'GB_Red', 'GB_Wood', 'GB_DarkGrey']))
        p += wdt + 0.01
# 10 plant
F.box(13.75, 13.75, 0, 14.35, 14.35, 0.5, 'GB_DarkGrey'); F.box(13.6, 13.6, 0.5, 14.5, 14.5, 1.3, 'GB_Plant')
# 11 gold cage + 12 safe in the secret room
F.box(14.7, 0.3, 0, 14.75, 3.7, 2.0, 'GB_Chrome')                      # back mesh panel
for yy in (0.3, 1.43, 2.56, 3.65):
    F.box(14.2, yy, 0, 14.25, yy + 0.05, 2.0, 'GB_Chrome')                # front posts
F.box(14.2, 0.3, 1.97, 14.75, 3.7, 2.0, 'GB_Chrome')                    # top
for z in (0.5, 1.0, 1.5):
    F.box(14.2, 0.3, z, 14.75, 3.7, z + 0.03, 'GB_MidGrey')
    for k in range(10):
        yy = 0.4 + k * 0.32
        F.box(14.3, yy, z + 0.03, 14.65, yy + 0.22, z + 0.11, 'GB_Yellow')     # gold bars
F.box(12.9, 0.3, 0, 13.9, 1.3, 1.1, 'GB_DarkGrey'); F.box(13.3, 1.28, 0.45, 13.5, 1.33, 0.65, 'GB_Chrome')
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

# 1 six display cases (the loot, smash 2 s each): each its own object
CASES = [(1.6, 6.4, 'rings'), (6.0, 6.4, 'necklaces'), (10.4, 6.4, 'watches'), (1.6, 9.6, 'earrings'), (6.0, 9.6, 'bracelets'), (10.4, 9.6, 'gems')]
for i, (x, y, kind) in enumerate(CASES, 1):
    m = Mesh()
    m.box(x, y, 0, x + 3.0, y + 1.0, 0.85, 'GB_White')                 # cabinet
    m.box(x + 0.05, y + 0.05, 0.85, x + 2.95, y + 0.95, 0.9, 'GB_Purple')   # velvet tray
    # glass hood as panes so the tray stays visible from above
    m.box(x, y, 0.9, x + 3.0, y + 0.03, 1.2, 'GB_Glass'); m.box(x, y + 0.97, 0.9, x + 3.0, y + 1.0, 1.2, 'GB_Glass')
    m.box(x, y, 0.9, x + 0.03, y + 1.0, 1.2, 'GB_Glass'); m.box(x + 2.97, y, 0.9, x + 3.0, y + 1.0, 1.2, 'GB_Glass')
    for c in range(10):
        for r in range(3):
            cx = x + 0.2 + c * 0.29; cy = y + 0.2 + r * 0.3
            s = 0.05 if kind != 'watches' else 0.07
            m.box(cx - s, cy - s, 0.9, cx + s, cy + s, 0.94, 'GB_Yellow' if (c + r) % 3 else ('GB_Teal' if kind == 'gems' else 'GB_Chrome'))
    # chrome rim on top edges only (open top reads as glass from above)
    for (a, b, c_, d) in ((x, y, x + 3.0, y + 0.03), (x, y + 0.97, x + 3.0, y + 1.0), (x, y, x + 0.03, y + 1.0), (x + 2.97, y, x + 3.0, y + 1.0)):
        m.box(a, b, 1.2, c_, d, 1.23, 'GB_Chrome')
    m.done(f'_Case_{i}')

for side, (a, b) in (('L', (5.6, 7.5)), ('R', (7.5, 9.4))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.16, 0.0, b - 0.02, D - 0.1, DOOR_H - 0.02, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.08, 0.12, 'GB_Chrome'),
                                (a + 0.02, D - 0.18, DOOR_H - 0.12, b - 0.02, D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.18, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.08, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.24, 0.9, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.4, 'GB_Yellow')])
part('_DoorBack', [(0.08, 1.02, 0, 0.2, 2.18, 2.18, 'GB_MidGrey')])
part('_SecretDoor', [(12.5, 1.52, 0, 12.7, 2.68, H_WALL, 'GB_Purple')])
part('_SecretLoot_1', [(12.95, 1.9, 0, 13.75, 2.5, 0.35, 'GB_DarkGrey'), (13.0, 1.95, 0.35, 13.7, 2.45, 0.45, 'GB_Yellow')])
part('_SecretLoot_2', [(12.95, 3.0, 0, 13.75, 3.6, 0.35, 'GB_DarkGrey'), (13.0, 3.05, 0.35, 13.7, 3.55, 0.45, 'GB_Teal')])
part('_SecurityBox', [(W, 7.6, 1.0, W + 0.25, 8.4, 1.8, 'GB_Orange'), (W + 0.25, 7.8, 1.3, W + 0.28, 8.2, 1.5, 'GB_DarkGrey'),
                      (W, 7.93, 1.8, W + 0.08, 8.07, H_WALL, 'GB_DarkGrey')])

# cameras (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 4.35, 45), (14.65, 4.35, 135), (0.35, 14.65, -45), (14.65, 14.65, 225), (8.65, 0.35, 150), (9.35, 3.65, -45)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.6)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.6)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
for i, (x, y, kind) in enumerate(CASES, 1):
    empty(f'_MRK_Case_{i}_{kind}', x + 1.5, y + 0.5, 1.0, 'SPHERE', 0.3)
empty('_MRK_Clerk', 12.2, 12.0, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Key', 6.5, 0.65, 0.8, 'ARROWS', 0.2)            # in the workbench drawer
empty('_MRK_SecretLoot_1', 13.35, 2.2, 0.45, 'SPHERE', 0.25)
empty('_MRK_SecretLoot_2', 13.35, 3.3, 0.45, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
