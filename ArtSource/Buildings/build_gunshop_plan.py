# Builds BLD_GunShop_Plan in the open Blender file, from the canvas floor plan (18 x 14 m, one floor):
# shop floor with glass counters and wall racks, stock room with the alley door, office with the secret room.
# Barred windows (README). Plan coordinates: origin = back-left corner, x to the right, y towards the street (front y = 14).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_GunShop_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_GunShop_Plan'
ROOT_AT = Vector((605.0, -40.0, 0.0))
W, D = 18.0, 14.0
H_WALL, PARAPET = 4.0, 0.5
T_EXT, T_INT = 0.25, 0.12
random.seed(31)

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
    def cyl_z(self, x, y, z0, z1, r, m, seg=12):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=z1 - z0)
        bmesh.ops.translate(self.bm, vec=P(x, y, (z0 + z1) / 2), verts=res['verts'])
        self._mat(res['verts'], m)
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

def wall(M, axis, at, s0, s1, gaps, t, m, h=H_WALL, side=0, bars=True):
    """gaps: (a, b, bottom, top); a gap with bottom > 0 is a window: glass, frame and (outside walls) security bars."""
    c0, c1 = (at, at + t) if side > 0 else ((at - t, at) if side < 0 else (at - t / 2, at + t / 2))
    def seg(a, b, za, zb, mm=m):
        if b - a < 1e-4 or zb - za < 1e-4: return
        if axis == 'x': M.box(a, c0, za, b, c1, zb, mm)
        else: M.box(c0, a, za, c1, b, zb, mm)
    cur = s0
    for a, b, bot, top in sorted(gaps):
        seg(cur, a, 0, h); seg(a, b, 0, bot); seg(a, b, top, h)
        if bot > 0:
            mid0, mid1 = (c0 + c1) / 2 - 0.02, (c0 + c1) / 2 + 0.02
            if axis == 'x': M.box(a, mid0, bot, b, mid1, top, 'GB_Glass')
            else: M.box(mid0, a, bot, mid1, b, top, 'GB_Glass')
            if bars and side != 0:
                o0, o1 = (c0 - 0.06, c0 - 0.02) if side > 0 else (c1 + 0.02, c1 + 0.06)    # bars on the outside face
                p = a + 0.06
                while p < b - 0.03:
                    if axis == 'x': M.box(p, o0, bot, p + 0.03, o1, top, 'GB_DarkGrey')
                    else: M.box(o0, p, bot, o1, p + 0.03, top, 'GB_DarkGrey')
                    p += 0.14
                for z in (bot + 0.05, (bot + top) / 2, top - 0.05):
                    if axis == 'x': M.box(a, o0 - 0.01, z - 0.02, b, o1 + 0.01, z + 0.02, 'GB_DarkGrey')
                    else: M.box(o0 - 0.01, a, z - 0.02, o1 + 0.01, b, z + 0.02, 'GB_DarkGrey')
        cur = b
    seg(cur, s1, 0, h)

# ---------- SHELL
S = Mesh()
S.box(0, 4, -0.1, W, D, 0, 'GB_Tile')                          # shop floor
S.box(0, 0, -0.1, 12, 4, 0, 'GB_Concrete')                     # stock room
S.box(12, 0, -0.1, W, 4, 0, 'GB_Floor')                        # office
S.box(-3, D, -0.15, W + 3, D + 4, 0.05, 'GB_Concrete')         # pavement
S.box(-3, -3, -0.15, 0, D, -0.02, 'GB_Asphalt')                # alley (back door)
S.box(W, -3, -0.15, W + 3, D, 0.03, 'GB_Concrete')
S.box(0, -3, -0.15, W, 0, -0.02, 'GB_Concrete')
EXT = 'GB_WallB'
HT = H_WALL + PARAPET
wall(S, 'x', D, 0, W, [(2.6, 5.8, 0, 2.5), (7.0, 11.5, 0.9, 2.6), (12.5, 17.0, 0.9, 2.6)], T_EXT, EXT, HT, side=-1)   # front
wall(S, 'x', 0, 0, W, [(1.0, 3.0, 2.2, 3.0), (12.8, 15.2, 1.4, 2.4)], T_EXT, EXT, HT, side=+1)                        # back
wall(S, 'y', 0, 0, D, [(1.6, 2.8, 0, 2.2)], T_EXT, EXT, HT, side=+1)                                                  # left: alley door
wall(S, 'y', W, 0, D, [], T_EXT, EXT, HT, side=-1)                                                                     # right
S.box(2.4, D, 2.5, 6.0, D + 0.05, 2.6, 'GB_DarkGrey')
S.box(2.3, D, 2.95, 17.4, D + 1.2, 3.1, 'GB_DarkGrey')                       # awning
S.box(2.3, D + 1.1, 3.1, 17.4, D + 1.2, 3.25, 'GB_Red')
S.box(6.6, D, 3.3, 17.0, D + 0.1, 4.2, 'GB_DarkGrey')                        # sign board
# interior walls (doorways 1.2 m x 2.2 m)
INT = 'GB_Interior'
wall(S, 'x', 4.0, T_EXT, W - T_EXT, [(10.2, 11.4, 0, 2.2), (14.0, 15.2, 0, 2.2)], T_INT, INT)
wall(S, 'y', 12.0, T_EXT, 4.0, [], T_INT, INT)                                    # stock room | office
# secret room: false wall in the office (hidden door filled by its own object)
wall(S, 'y', 15.8, T_EXT, 4.0, [(2.4, 3.6, 0, H_WALL)], T_INT, INT)
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'BRISTLECONE ARMS'; txt.size = 0.55; txt.extrude = 0.02; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(11.8, D + 0.12, 3.75); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Orange')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.25, 'GB_Roof')
R.box(3.0, 1.0, H_WALL + 0.25, 5.0, 2.5, H_WALL + 1.1, 'GB_MidGrey')
R.box(14.0, 7.0, H_WALL + 0.25, 15.5, 8.2, H_WALL + 0.9, 'GB_MidGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
def gun_long(x, y, z, along, face, m='GB_DarkGrey'):
    """A rifle / shotgun hanging flat on a wall: along = 'x' or 'y' (wall direction), face = which side of the wall."""
    L = random.uniform(0.95, 1.2)
    if along == 'x':
        F.box(x, y, z, x + 0.06, y + 0.06 * face, z + L, m); F.box(x - 0.05, y, z, x + 0.11, y + 0.06 * face, z + 0.3, 'GB_Wood')
    else:
        F.box(x, y, z, x + 0.06 * face, y + 0.06, z + L, m); F.box(x, y - 0.05, z, x + 0.06 * face, y + 0.11, z + 0.3, 'GB_Wood')

# 1 glass counters: pistols and SMGs on display, ammo price list
for x in (5.5, 8.5, 11.5):
    F.box(x + 0.05, 8.0, 0, x + 2.95, 9.0, 0.6, 'GB_DarkGrey')
    F.box(x + 0.05, 8.0, 0.6, x + 2.95, 9.0, 0.63, 'GB_White')
    for k in range(6):
        F.box(x + 0.25 + k * 0.45, 8.3 + (k % 2) * 0.2, 0.63, x + 0.5 + k * 0.45, 8.45 + (k % 2) * 0.2, 0.67, random.choice(['GB_DarkGrey', 'GB_MidGrey', 'GB_Trim']))
    F.box(x + 0.05, 8.0, 0.6, x + 2.95, 8.04, 1.0, 'GB_Glass'); F.box(x + 0.05, 8.96, 0.6, x + 2.95, 9.0, 1.0, 'GB_Glass')
    F.box(x + 0.05, 8.0, 0.6, x + 0.09, 9.0, 1.0, 'GB_Glass'); F.box(x + 2.91, 8.0, 0.6, x + 2.95, 9.0, 1.0, 'GB_Glass')
    F.box(x + 0.05, 8.0, 0.98, x + 2.95, 9.0, 1.02, 'GB_Glass')
    F.box(x + 0.05, 7.98, 0.98, x + 2.95, 9.02, 1.0, 'GB_Chrome')
F.box(10.6, 8.3, 1.02, 11.0, 8.6, 1.2, 'GB_DarkGrey'); F.box(10.6, 8.28, 1.2, 11.0, 8.38, 1.32, 'GB_Screen')    # register
F.box(14.0, 8.4, 0.05, 14.25, 8.6, 0.12, 'GB_Loot')                                                          # key under the counter
F.box(9.0, 4.0 + T_INT / 2, 2.4, 10.0, 4.0 + T_INT / 2 + 0.03, 3.2, 'GB_White')                              # ammo price list
F.box(10.0 - 0.25, 6.55, 0, 10.0 + 0.25, 7.05, 0.7, 'GB_Seat')                                               # clerk's stool
# 2 wall racks: shotguns and rifles on hooks, locked with a cable
def wall_rack(axis, at, s0, s1, face):
    if axis == 'x':
        F.box(s0, at, 0.9, s1, at + 0.03 * face, 2.7, 'GB_Wood')
        p = s0 + 0.15
        while p < s1 - 0.15:
            gun_long(p, at + 0.03 * face, 1.2, 'x', face); p += 0.32
        F.box(s0, at + 0.09 * face, 1.75, s1, at + 0.11 * face, 1.77, 'GB_Chrome')
    else:
        F.box(at, s0, 0.9, at + 0.03 * face, s1, 2.7, 'GB_Wood')
        p = s0 + 0.15
        while p < s1 - 0.15:
            gun_long(at + 0.03 * face, p, 1.2, 'y', face); p += 0.32
        F.box(at + 0.09 * face, s0, 1.75, at + 0.11 * face, s1, 1.77, 'GB_Chrome')
wall_rack('y', T_EXT, 5.0, 9.0, +1)
wall_rack('x', 4.0 + T_INT / 2, 4.8, 10.0, +1)                 # split round the stock-room door
wall_rack('x', 4.0 + T_INT / 2, 11.6, 13.8, +1)
wall_rack('y', W - T_EXT, 5.0, 7.6, -1)
# 3 ammo shelves: boxes by calibre, cleaning kits
for (x0, x1) in ((T_EXT, 0.85), (W - 0.85, W - T_EXT)):
    for y in (10.0, 13.44):
        F.box(x0, y, 0, x1, y + 0.06, 2.2, 'GB_MidGrey')
    for z in (0.1, 0.6, 1.1, 1.6, 2.1):
        F.box(x0, 10.0, z, x1, 13.5, z + 0.03, 'GB_MidGrey')
        if z < 2.0:
            p = 10.1
            while p < 13.3:
                w = random.uniform(0.12, 0.25)
                F.box(x0 + 0.05, p, z + 0.03, x1 - 0.05, p + w, z + 0.03 + random.uniform(0.12, 0.3), random.choice(['GB_Orange', 'GB_Yellow', 'GB_Red', 'GB_PoliceBlue', 'GB_DarkGrey']))
                p += w + 0.04
# 4 armour stands: vests on mannequins
for x in (2.0, 3.5):
    F.box(x + 0.2, 11.2, 0, x + 0.8, 11.8, 0.08, 'GB_DarkGrey'); F.cyl_z(x + 0.5, 11.5, 0.08, 1.0, 0.04, 'GB_DarkGrey')
    F.box(x + 0.28, 11.35, 1.0, x + 0.72, 11.65, 1.6, 'GB_White')                     # torso
    F.box(x + 0.24, 11.3, 1.05, x + 0.76, 11.7, 1.55, 'GB_PoliceBlue' if x < 3 else 'GB_DarkGrey')   # vest
    F.cyl_z(x + 0.5, 11.5, 1.6, 1.68, 0.05, 'GB_White'); F.box(x + 0.4, 11.4, 1.68, x + 0.6, 11.6, 1.9, 'GB_White')
# 5 gun safes, 6 stock shelves (boxed guns, holsters, scopes)
for x in (0.3, 2.0):
    F.box(x, 0.3, 0, x + 1.4, 1.5, 1.9, 'GB_DarkGrey'); F.box(x + 0.9, 1.5, 0.8, x + 1.1, 1.55, 1.1, 'GB_Chrome')
    F.cyl_z(x + 0.5, 1.55, 1.05, 1.1, 0.1, 'GB_Chrome')
def stock_shelf(x0, y0, x1, y1):
    along_x = (x1 - x0) > (y1 - y0)
    L = (x1 - x0) if along_x else (y1 - y0)
    n = max(2, int(L / 2.0) + 1)
    for k in range(n):
        s = k * (L - 0.06) / (n - 1)
        for o in (0.0, (y1 - y0 if along_x else x1 - x0) - 0.06):
            if along_x: F.box(x0 + s, y0 + o, 0, x0 + s + 0.06, y0 + o + 0.06, 2.4, 'GB_MidGrey')
            else: F.box(x0 + o, y0 + s, 0, x0 + o + 0.06, y0 + s + 0.06, 2.4, 'GB_MidGrey')
    for z in (0.1, 0.85, 1.6, 2.35):
        F.box(x0, y0, z, x1, y1, z + 0.03, 'GB_MidGrey')
        if z < 2.3:
            p = 0.1
            while p < L - 0.3:
                w = random.uniform(0.3, 0.9)
                w = min(w, L - p - 0.1)
                h = random.uniform(0.15, 0.5)
                mm = random.choice(['GB_Paper', 'GB_Paper', 'GB_DarkGrey', 'GB_Wood'])
                if along_x: F.box(x0 + p, y0 + 0.06, z + 0.03, x0 + p + w, y1 - 0.06, z + 0.03 + h, mm)
                else: F.box(x0 + 0.06, y0 + p, z + 0.03, x1 - 0.06, y0 + p + w, z + 0.03 + h, mm)
                p += w + 0.06
stock_shelf(4.0, 0.3, 11.5, 0.8)
stock_shelf(0.3, 2.9, 9.3, 3.5)
# 7 office desk: licence papers, PC; chair
F.box(13.0, 0.5, 0.72, 15.5, 1.5, 0.76, 'GB_Wood')
for (lx, ly) in ((13.05, 0.55), (15.4, 0.55), (13.05, 1.4), (15.4, 1.4)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.72, 'GB_Wood')
F.box(13.9, 0.6, 0.76, 14.5, 0.7, 1.15, 'GB_Screen'); F.box(13.3, 0.9, 0.76, 13.7, 1.3, 0.82, 'GB_Paper')
F.box(14.0, 1.75, 0, 14.5, 2.25, 0.46, 'GB_DarkGrey'); F.box(14.0, 2.17, 0.46, 14.5, 2.25, 0.95, 'GB_DarkGrey')
F.box(12.0 + T_INT / 2, 2.0, 0, 12.6, 3.6, 1.3, 'GB_MidGrey')                        # filing cabinet
# 8 rack of unregistered guns and 9 crate in the secret room
F.box(17.2, 0.3, 0, W - T_EXT, 3.7, 0.05, 'GB_DarkGrey')
wall_rack('y', W - T_EXT, 0.3, 3.7, -1)
F.box(16.1, 0.3, 0, 17.0, 1.2, 0.8, 'GB_Wood')
for z in (0.1, 0.65): F.box(16.09, 0.29, z, 17.01, 1.21, z + 0.06, 'GB_DarkGrey')
# ceiling lights
for (x, y) in ((3, 7), (8, 6), (13, 6), (3, 11), (8, 11.5), (13, 11.5), (6, 2), (14, 2)):
    F.box(x, y, H_WALL - 0.12, x + 1.4, y + 0.2, H_WALL, 'GB_White')
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (2.6, 4.2)), ('R', (4.2, 5.8))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.15, 0.0, b - 0.02, D - 0.1, 2.48, 'GB_Glass'),
                                (a + 0.02, D - 0.18, 0.0, b - 0.02, D - 0.07, 0.12, 'GB_DarkGrey'),
                                (a + 0.02, D - 0.18, 2.38, b - 0.02, D - 0.07, 2.48, 'GB_DarkGrey'),
                                (a + 0.02, D - 0.18, 0.0, a + 0.1, D - 0.07, 2.48, 'GB_DarkGrey'),
                                (b - 0.1, D - 0.18, 0.0, b - 0.02, D - 0.07, 2.48, 'GB_DarkGrey'),
                                ((b - 0.25) if side == 'L' else (a + 0.2), D - 0.25, 0.9, (b - 0.2) if side == 'L' else (a + 0.25), D - 0.02, 1.6, 'GB_Chrome')])
part('_DoorBack', [(0.08, 1.62, 0, 0.18, 2.78, 2.18, 'GB_MidGrey'), (0.18, 2.55, 0.95, 0.26, 2.65, 1.05, 'GB_Chrome'),
                   (-0.02, 1.62, 0.95, 0.08, 1.72, 1.05, 'GB_Chrome')])
part('_SecretDoor', [(15.75, 2.42, 0, 15.85, 3.58, H_WALL, 'GB_Purple')])
part('_SecretLoot', [(16.3, 2.95, 0, 16.8, 3.45, 0.4, 'GB_DarkGrey'), (16.35, 3.0, 0.4, 16.75, 3.4, 0.43, 'GB_Cash')])
part('_SecurityBox', [(W, 10.1, 1.0, W + 0.25, 10.9, 1.8, 'GB_Orange'), (W + 0.25, 10.3, 1.3, W + 0.28, 10.7, 1.5, 'GB_DarkGrey'),
                      (W, 10.43, 1.8, W + 0.08, 10.57, H_WALL, 'GB_DarkGrey')])

# cameras on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 4.35, 45), (17.65, 4.35, 135), (0.35, 13.65, -45), (17.65, 13.65, 225), (11.65, 0.35, 150)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.45)
    m.raw(pos + Vector((-0.03, -0.03, 0.0)), pos + Vector((0.03, 0.03, 0.45)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.07, -0.07)), pos + Vector((0.25, 0.07, 0.07)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.25, -0.05, -0.05)), pos + Vector((0.28, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_ShopMenu', 10.0, 9.7, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Clerk', 10.0, 6.8, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Key', 14.1, 8.5, 0.1, 'ARROWS', 0.2)                   # under the glass counter
empty('_MRK_SecretLoot', 16.55, 3.2, 0.5, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
