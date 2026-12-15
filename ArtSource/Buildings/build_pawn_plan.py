# Builds BLD_PawnBroker_Plan in the open Blender file, from the canvas floor plan (12 x 16 m, one floor).
# A fence: sell loot at the counter, or park in the 4 x 7 m bay in the alley behind the back door.
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 16).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_PawnBroker_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_PawnBroker_Plan'
ROOT_AT = Vector((396.0, -40.0, 0.0))
W, D = 12.0, 16.0
H_WALL, PARAPET = 3.6, 0.6          # README: pawn broker 3.6 m
T_EXT, T_INT = 0.25, 0.12
random.seed(5)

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
S.box(0, 5, -0.1, W, D, 0, 'GB_Floor')                    # shop
S.box(0, 0, -0.1, W, 5, 0, 'GB_Concrete')                 # back room + secret room
S.box(-3, D, -0.15, W + 3, D + 3.5, 0.05, 'GB_Concrete')  # pavement in front
S.box(-3, -8, -0.15, W + 3, 0, -0.02, 'GB_Asphalt')       # back alley
S.box(W, 0, -0.15, W + 3, D, -0.02, 'GB_Asphalt')         # side passage on the right (security box)
S.box(-3, 0, -0.15, 0, D, -0.02, 'GB_Concrete')           # neighbour's side on the left
# fence bay in the alley, 4 x 7 m, centred on the back door
BAY = (6.8, -7.0, 10.8, 0.0)
for (x0, y0, x1, y1) in ((BAY[0], BAY[1], BAY[0] + 0.12, BAY[3]), (BAY[2] - 0.12, BAY[1], BAY[2], BAY[3]), (BAY[0], BAY[1], BAY[2], BAY[1] + 0.12)):
    S.box(x0, y0, -0.02, x1, y1, 0.0, 'GB_Line')
for k in range(6):                                            # hatching at the back of the bay
    S.box(BAY[0] + 0.3 + k * 0.6, -0.9, -0.02, BAY[0] + 0.5 + k * 0.6, -0.3, 0.0, 'GB_Yellow')
for x in (BAY[0] - 0.3, BAY[2] + 0.05):                       # bollards either side of the bay mouth
    S.box(x, -0.6, 0, x + 0.25, -0.35, 0.9, 'GB_Yellow')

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

EXT, INT = 'GB_Brick', 'GB_Interior'
HT = H_WALL + PARAPET
wall_x(0, 0, W, [(8.0, 9.6, 2.4)], T_EXT, EXT, HT, inner_side=+1)         # back: steel door to the fence bay
wall_y(0, 0, D, [], T_EXT, EXT, HT, inner_side=+1)                         # left
wall_y(W, 0, D, [], T_EXT, EXT, HT, inner_side=-1)                         # right
# front: glass double door 4.8-7.8, barred display windows either side
y0f, y1f = D - T_EXT, D
DOOR = (4.8, 7.8); DOOR_H = 2.5
WIN = [(0.6, 4.4), (8.2, 11.4)]
cur = 0.0
for a, b in sorted(WIN + [DOOR]):
    if a > cur: S.box(cur, y0f, 0, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, 0, W, y1f, HT, EXT)
for a, b in WIN:
    S.box(a, y0f, 0, b, y1f, 0.7, EXT); S.box(a, y0f, 2.5, b, y1f, HT, EXT)
    S.box(a, y1f - 0.14, 0.7, b, y1f - 0.1, 2.5, 'GB_Glass')
    S.box(a, y1f - 0.16, 0.7, b, y1f - 0.06, 0.78, 'GB_DarkGrey'); S.box(a, y1f - 0.16, 2.42, b, y1f - 0.06, 2.5, 'GB_DarkGrey')
    p = a + 0.1
    while p < b - 0.05:                                                     # security bars outside the glass
        S.box(p, y1f + 0.02, 0.7, p + 0.03, y1f + 0.06, 2.5, 'GB_DarkGrey'); p += 0.15
    for z in (1.0, 2.2):
        S.box(a, y1f + 0.02, z, b, y1f + 0.07, z + 0.04, 'GB_DarkGrey')
S.box(DOOR[0], y0f, DOOR_H, DOOR[1], y1f, HT, EXT)
# interior walls: doorway 1.2 x 2.2
wall_x(5.0, T_EXT, W - T_EXT, [(9.8, 11.0, 2.2)], T_INT, INT)                       # back room | shop
wall_y(2.6, T_EXT, 5.0, [(2.65, 3.85, H_WALL)], T_INT, INT)                          # secret room | back room (door object fills the gap)
# sign: red board, gold letters, over the door and windows
S.box(2.0, D + 0.02, 2.75, 10.0, D + 0.3, 3.55, 'GB_Red')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'SECOND CHANCE PAWN'; txt.size = 0.55; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(6.0, D + 0.32, 3.15); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Yellow')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.2, 'GB_Roof')
R.box(1.0, 1.0, H_WALL + 0.2, 2.8, 2.6, H_WALL + 1.0, 'GB_MidGrey')
R.box(5.0, 7.0, H_WALL + 0.2, 6.2, 8.2, H_WALL + 0.6, 'GB_MidGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
GOODS = ['GB_Red', 'GB_Yellow', 'GB_Teal', 'GB_Orange', 'GB_PoliceBlue', 'GB_White', 'GB_DarkGrey', 'GB_Wood', 'GB_MidGrey', 'GB_Purple']

def fill(x0, y0, x1, y1, z, hmax, along_x, mats=GOODS, wmin=0.12, wmax=0.35):
    L = (x1 - x0) if along_x else (y1 - y0); p = 0.04
    while p < L - wmin:
        w = min(random.uniform(wmin, wmax), L - p - 0.02); h = random.uniform(hmax * 0.35, hmax); m = random.choice(mats)
        if along_x: F.box(x0 + p, y0 + 0.06, z, x0 + p + w, y1 - 0.06, z + h, m)
        else: F.box(x0 + 0.06, y0 + p, z, x1 - 0.06, y0 + p + w, z + h, m)
        p += w + 0.05

def shelf(x0, y0, x1, y1, h=2.1, boards=4, mats=GOODS, wmin=0.12, wmax=0.35, frame='GB_Wood'):
    along_x = (x1 - x0) > (y1 - y0)
    F.box(x0, y0, 0, x1, y1, 0.1, frame)
    for (a0, b0, a1, b1) in (((x0, y0, x0 + 0.04, y1) if along_x else (x0, y0, x1, y0 + 0.04)),
                             ((x1 - 0.04, y0, x1, y1) if along_x else (x0, y1 - 0.04, x1, y1))):
        F.box(a0, b0, 0, a1, b1, h, frame)
    gap = (h - 0.15) / boards
    for k in range(boards):
        z = 0.1 + k * gap
        F.box(x0, y0, z, x1, y1, z + 0.03, frame)
        fill(x0, y0, x1, y1, z + 0.03, gap * 0.7, along_x, mats, wmin, wmax)
    F.box(x0, y0, h - 0.03, x1, y1, h, frame)

# 1 wall shelves: radios, cameras, tools, video games, vinyl
shelf(0.25, 6.0, 0.85, 14.4)
shelf(11.15, 6.0, 11.75, 10.8)
shelf(0.9, 5.06, 8.4, 5.66)
# 2 glass cases: watches, rings, gold chains with price tags
for (x, y) in ((3.0, 8.6), (6.4, 8.6), (3.0, 11.6)):
    F.box(x, y, 0, x + 2.5, y + 0.9, 0.85, 'GB_White')
    F.box(x + 0.05, y + 0.05, 0.85, x + 2.45, y + 0.85, 0.88, 'GB_DarkGrey')
    for c in range(8):
        for r in range(2):
            cx = x + 0.2 + c * 0.3; cy = y + 0.25 + r * 0.4
            F.box(cx - 0.05, cy - 0.05, 0.88, cx + 0.05, cy + 0.05, 0.92, 'GB_Yellow' if (c + r) % 3 else 'GB_Chrome')
            F.box(cx + 0.04, cy - 0.12, 0.88, cx + 0.1, cy - 0.08, 0.885, 'GB_White')               # price tag
    for (a0, b0, a1, b1) in ((x, y, x + 2.5, y + 0.03), (x, y + 0.87, x + 2.5, y + 0.9), (x, y, x + 0.03, y + 0.9), (x + 2.47, y, x + 2.5, y + 0.9)):
        F.box(a0, b0, 0.88, a1, b1, 1.15, 'GB_Glass')
        F.box(a0, b0, 1.15, a1, b1, 1.17, 'GB_Chrome')
# 3 guitar rack in the window: guitars, a trumpet, a keyboard
F.box(0.9, 15.25, 0, 4.5, 15.85, 0.12, 'GB_DarkGrey'); F.box(0.9, 15.7, 0.12, 4.5, 15.78, 1.1, 'GB_DarkGrey')
for k in range(6):
    gx = 1.05 + k * 0.45; m = ['GB_Red', 'GB_Wood', 'GB_DarkGrey', 'GB_Orange', 'GB_White', 'GB_Wood'][k]
    F.box(gx, 15.4, 0.12, gx + 0.35, 15.5, 0.62, m)
    F.box(gx + 0.15, 15.45, 0.62, gx + 0.2, 15.52, 1.2, 'GB_Wood')
F.box(3.85, 15.35, 0.12, 4.0, 15.5, 0.75, 'GB_DarkGrey'); F.box(3.75, 15.3, 0.75, 4.45, 15.6, 0.8, 'GB_Yellow')   # trumpet on a stand
F.box(1.0, 14.6, 0.75, 4.4, 14.95, 0.85, 'GB_DarkGrey'); F.box(1.05, 14.65, 0.85, 4.35, 14.8, 0.87, 'GB_White')  # keyboard
for x in (1.2, 4.1): F.box(x, 14.7, 0, x + 0.08, 14.85, 0.75, 'GB_DarkGrey')
# 4 counter with security grille: scales, loupe, register, receipt book
F.box(8.0, 11.6, 0, 11.8, 12.6, 1.0, 'GB_Wood'); F.box(7.95, 11.55, 1.0, 11.85, 12.65, 1.05, 'GB_LightGrey')
p = 8.0
while p < 11.8:
    if not (9.5 < p < 10.3):                                                         # pass-through slot in the middle
        F.box(p, 12.5, 1.05, p + 0.03, 12.53, 2.4, 'GB_DarkGrey')
    p += 0.12
F.box(8.0, 12.48, 2.4, 11.8, 12.55, 2.48, 'GB_DarkGrey'); F.box(8.0, 12.48, 1.6, 11.8, 12.55, 1.64, 'GB_DarkGrey')
F.box(9.5, 12.48, 1.4, 10.3, 12.55, 1.45, 'GB_DarkGrey')
F.box(8.3, 11.75, 1.05, 8.7, 12.05, 1.12, 'GB_Chrome'); F.box(8.42, 11.85, 1.12, 8.58, 11.95, 1.2, 'GB_Chrome')   # scales
F.box(10.9, 11.8, 1.05, 11.5, 12.3, 1.2, 'GB_DarkGrey'); F.box(11.0, 11.85, 1.2, 11.4, 11.95, 1.45, 'GB_Screen') # register
F.box(9.0, 11.8, 1.05, 9.3, 12.2, 1.08, 'GB_Paper'); F.box(9.6, 11.9, 1.05, 9.68, 11.98, 1.12, 'GB_DarkGrey')    # receipt book, loupe
F.box(10.0, 10.9, 0, 10.5, 11.4, 0.7, 'GB_Seat')                                                                  # broker's stool
# 5 back shelving: tagged items, boxes of jewelry
shelf(2.85, 0.25, 7.6, 0.8, 2.2, 4, ['GB_Paper', 'GB_Paper', 'GB_Wood', 'GB_MidGrey', 'GB_Red'], 0.25, 0.6, 'GB_MidGrey')
shelf(2.85, 1.9, 6.8, 2.5, 2.2, 4, ['GB_Paper', 'GB_Paper', 'GB_Wood', 'GB_MidGrey', 'GB_Red'], 0.25, 0.6, 'GB_MidGrey')
shelf(2.85, 3.9, 6.8, 4.5, 2.2, 4, ['GB_Paper', 'GB_Paper', 'GB_Wood', 'GB_MidGrey', 'GB_Red'], 0.25, 0.6, 'GB_MidGrey')
# 6 safe (the broker's cash, decor)
F.box(10.5, 2.5, 0, 11.7, 3.7, 1.3, 'GB_DarkGrey'); F.box(10.45, 2.9, 0.5, 10.5, 3.2, 0.8, 'GB_Chrome')
# 7 desk with ledger, phone, lamp, chair (moved left of the plan so the doorway is clear)
F.box(7.2, 3.9, 0.74, 9.4, 4.8, 0.78, 'GB_Wood')
for (lx, ly) in ((7.25, 3.95), (9.3, 3.95), (7.25, 4.7), (9.3, 4.7)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.74, 'GB_Wood')
F.box(7.5, 4.2, 0.78, 7.9, 4.5, 0.81, 'GB_PoliceBlue'); F.box(8.4, 4.4, 0.78, 8.6, 4.6, 0.85, 'GB_DarkGrey')
F.box(9.1, 4.5, 0.78, 9.2, 4.6, 1.15, 'GB_DarkGrey'); F.box(9.0, 4.4, 1.15, 9.3, 4.7, 1.25, 'GB_Yellow')
F.box(8.0, 3.2, 0, 8.5, 3.7, 0.46, 'GB_Seat'); F.box(8.0, 3.2, 0.46, 8.5, 3.28, 0.95, 'GB_Seat')
# 8-10 secret room: safe, crate of stolen goods, shelf of gold chains and rings
F.box(0.3, 0.3, 0, 1.3, 1.3, 1.1, 'GB_DarkGrey'); F.box(0.7, 1.3, 0.45, 0.9, 1.34, 0.65, 'GB_Chrome')
F.box(0.3, 3.7, 0, 1.3, 4.7, 0.8, 'GB_Wood'); F.box(0.35, 3.75, 0.8, 1.25, 4.65, 0.85, 'GB_Paper')
F.box(1.85, 0.3, 0, 2.45, 2.5, 1.9, 'GB_Wood')
for k in range(4):
    z = 0.3 + k * 0.4
    F.box(1.85, 0.3, z, 2.45, 2.5, z + 0.03, 'GB_Wood')
    fill(1.85, 0.3, 2.45, 2.5, z + 0.03, 0.12, False, ['GB_Yellow', 'GB_Yellow', 'GB_Loot'], 0.08, 0.2)
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (4.8, 6.3)), ('R', (6.3, 7.8))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.16, 0.0, b - 0.02, D - 0.1, DOOR_H - 0.02, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.08, 0.15, 'GB_DarkGrey'),
                                (a + 0.02, D - 0.18, DOOR_H - 0.12, b - 0.02, D - 0.08, DOOR_H - 0.02, 'GB_DarkGrey'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.18, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.08, DOOR_H - 0.02, 'GB_DarkGrey'),
                                ((a + 0.02) if side == 'L' else (b - 0.12), D - 0.18, 0.0, (a + 0.12) if side == 'L' else (b - 0.02), D - 0.08, DOOR_H - 0.02, 'GB_DarkGrey'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.24, 0.9, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.4, 'GB_Chrome')])
part('_DoorBack', [(8.02, 0.08, 0, 9.58, 0.2, 2.38, 'GB_MidGrey'), (9.3, 0.0, 0.95, 9.4, 0.08, 1.05, 'GB_Chrome')])
part('_SecretDoor', [(2.55, 2.67, 0, 2.65, 3.83, H_WALL, 'GB_Purple')])
part('_SecretLoot_1', [(0.8, 2.0, 0, 1.2, 2.5, 0.4, 'GB_DarkGrey'), (0.85, 2.05, 0.4, 1.15, 2.45, 0.43, 'GB_Loot')])
part('_SecretLoot_2', [(1.7, 3.9, 0, 2.1, 4.3, 0.4, 'GB_DarkGrey'), (1.75, 3.95, 0.4, 2.05, 4.25, 0.43, 'GB_Loot')])
part('_SecurityBox', [(W, 7.1, 1.0, W + 0.25, 7.9, 1.8, 'GB_Orange'), (W + 0.25, 7.3, 1.3, W + 0.28, 7.7, 1.5, 'GB_DarkGrey'),
                      (W, 7.43, 1.8, W + 0.08, 7.57, H_WALL, 'GB_DarkGrey')])

# cameras on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 5.35, 45), (11.65, 5.35, 135), (11.65, 15.65, 225), (0.35, 15.65, -45), (11.65, 0.35, 160)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.5)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.5)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_SellCounter', 9.9, 13.1, 0.0, 'SINGLE_ARROW', 0.8)      # customer side of the grille slot
empty('_MRK_Broker', 9.9, 10.2, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_FenceBay', (BAY[0] + BAY[2]) / 2, (BAY[1] + BAY[3]) / 2, 0.0, 'CIRCLE', 2.0)
empty('_MRK_Key', 8.9, 4.35, 0.7, 'ARROWS', 0.2)                    # in the back-room desk
empty('_MRK_SecretLoot_1', 1.0, 2.25, 0.5, 'SPHERE', 0.25)
empty('_MRK_SecretLoot_2', 1.9, 4.1, 0.5, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
