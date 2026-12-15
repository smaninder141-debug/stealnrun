# Builds BLD_PoliceStation_Plan in the open Blender file, from the canvas floor plan (26 x 31 m, one floor),
# with the motor pool behind it (README: 30 x 26 m, 8 marked bays, 7 m gate with booth, 2.5 m fence).
# Plan coordinates: origin = back-left corner of the building, x to the right, y towards the street (front y = 31).
# Blender: root empty at the building footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_PoliceStation_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_PoliceStation_Plan'
ROOT_AT = Vector((492.0, -40.0, 0.0))
W, D = 26.0, 31.0
H_WALL, PARAPET = 4.0, 0.6
T_EXT, T_INT = 0.3, 0.15
random.seed(17)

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
root.empty_display_type = 'PLAIN_AXES'; root.empty_display_size = 3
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
    def cyl_z(self, x, y, z0, z1, r, m, seg=16):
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

def wall(M, axis, at, s0, s1, gaps, t, m, h=H_WALL, side=0, window_glass=True):
    """gaps: (a, b, bottom, top); a gap with bottom > 0 is a window and gets glass."""
    c0, c1 = (at, at + t) if side > 0 else ((at - t, at) if side < 0 else (at - t / 2, at + t / 2))
    def seg(a, b, za, zb, mm=m):
        if b - a < 1e-4 or zb - za < 1e-4: return
        if axis == 'x': M.box(a, c0, za, b, c1, zb, mm)
        else: M.box(c0, a, za, c1, b, zb, mm)
    cur = s0
    for a, b, bot, top in sorted(gaps):
        seg(cur, a, 0, h); seg(a, b, 0, bot); seg(a, b, top, h)
        if bot > 0 and window_glass:
            mid0, mid1 = (c0 + c1) / 2 - 0.02, (c0 + c1) / 2 + 0.02
            if axis == 'x': M.box(a, mid0, bot, b, mid1, top, 'GB_Glass')
            else: M.box(mid0, a, bot, mid1, b, top, 'GB_Glass')
            n = max(1, int((b - a) / 1.5))
            for k in range(n + 1):
                p = a + k * (b - a) / n
                if axis == 'x': M.box(p - 0.04, mid0 - 0.02, bot, p + 0.04, mid1 + 0.02, top, 'GB_DarkGrey')
                else: M.box(mid0 - 0.02, p - 0.04, bot, mid1 + 0.02, p + 0.04, top, 'GB_DarkGrey')
        cur = b
    seg(cur, s1, 0, h)

# ---------- SHELL
S = Mesh()
S.box(0, 23, -0.1, W, D, 0, 'GB_Tile')                     # lobby + records
S.box(0, 11, -0.1, W, 23, 0, 'GB_Floor')                   # bullpen + briefing
S.box(0, 0, -0.1, W, 11, 0, 'GB_Concrete')                 # armory, lockers, cells
S.box(-3, D, -0.15, W + 3, D + 4.5, 0.05, 'GB_Concrete')   # pavement and entrance apron
S.box(-3, -1, -0.15, 0, D, -0.02, 'GB_Asphalt')            # alley on the left (security box)
S.box(W, -1, -0.15, W + 3, D, 0.03, 'GB_Concrete')         # pavement on the right
EXT, INT = 'GB_Concrete', 'GB_Interior'
HT = H_WALL + PARAPET
wall(S, 'x', 0, 0, W, [(10.2, 13.2, 0, 2.8)], T_EXT, EXT, HT, side=+1)                                   # back: double door to the motor pool
wall(S, 'y', 0, 0, D, [(12.5, 16.0, 1.0, 2.6), (17.5, 21.5, 1.0, 2.6), (25.0, 29.5, 1.0, 2.6)], T_EXT, EXT, HT, side=+1)   # left
wall(S, 'y', W, 0, D, [(2.0, 3.5, 2.4, 3.0), (7.0, 8.5, 2.4, 3.0), (19.0, 22.0, 1.0, 2.6), (24.5, 29.5, 1.2, 2.6)], T_EXT, EXT, HT, side=-1)   # right
wall(S, 'x', D, 0, W, [(0.8, 4.0, 0.9, 2.7), (4.5, 8.5, 0, 2.7), (9.0, 13.4, 0.9, 2.7), (14.6, 25.2, 1.2, 2.6)], T_EXT, EXT, HT, side=-1)   # front
S.box(4.5, D - T_EXT, 2.7, 8.5, D, 2.75, 'GB_DarkGrey')
# blue band round the building and the entrance canopy
for (x0, y0, x1, y1) in ((-0.02, D, W + 0.02, D + 0.03), (-0.03, -0.02, 0.0, D), (W, -0.02, W + 0.03, D), (-0.02, -0.03, W + 0.02, 0.0)):
    S.box(x0, y0, 3.0, x1, y1, 3.35, 'GB_PoliceBlue')
S.box(3.5, D, 2.95, 9.5, D + 2.5, 3.1, 'GB_PoliceBlue')
for x in (3.6, 9.3):
    S.box(x, D + 2.25, 0, x + 0.12, D + 2.4, 2.95, 'GB_DarkGrey')
# interior walls (doorways 1.4 m x 2.2 m)
wall(S, 'x', 11.0, T_EXT, W - T_EXT, [(3.0, 4.4, 0, 2.2), (11.0, 12.4, 0, 2.2), (20.0, 21.4, 0, 2.2)], T_INT, INT)
wall(S, 'x', 23.0, T_EXT, W - T_EXT, [(10.0, 11.4, 0, 2.2)], T_INT, INT)
wall(S, 'y', 8.0, T_EXT, 11.0, [], T_INT, INT)                                    # armory | lockers
wall(S, 'y', 16.0, T_EXT, 11.0, [], T_INT, INT)                                   # lockers | cells
wall(S, 'y', 18.0, 11.0, 23.0, [(16.4, 17.8, 0, 2.2)], T_INT, INT)                # bullpen | briefing
wall(S, 'y', 14.0, 23.0, D - T_EXT, [(26.5, 27.7, 0, 2.2)], T_INT, INT)           # lobby | records
# secret room at the end of the locker room (hidden door filled by its own object)
wall(S, 'y', 13.4, T_EXT, 5.5, [(1.9, 3.1, 0, H_WALL)], T_INT, INT)
wall(S, 'x', 5.5, 13.4, 16.0, [], T_INT, INT)
# lobby: low partitions either side of the front desk so the staff side is closed
wall(S, 'y', 8.9, 23.0, 24.6, [], T_INT, INT, 1.1)
wall(S, 'y', 8.9, 29.0, D - T_EXT, [], T_INT, INT, 1.1)
# holding cells: dividing wall, bars along the front (cell doors are their own objects)
wall(S, 'y', 21.0, T_EXT, 5.0, [], 0.2, INT)
p = 16.1
while p < W - T_EXT - 0.05:
    if not (18.0 <= p <= 19.1 or 23.0 <= p <= 24.1):
        S.box(p, 4.97, 0, p + 0.04, 5.03, 2.6, 'GB_DarkGrey')
    p += 0.15
S.box(16.0, 4.94, 2.6, W - T_EXT, 5.06, 2.7, 'GB_DarkGrey'); S.box(16.0, 4.94, 0, W - T_EXT, 5.06, 0.08, 'GB_DarkGrey')
S.box(16.0, 4.97, 2.7, W - T_EXT, 5.03, H_WALL, INT)
S.box(3.6, D + 2.4, 3.1, 9.4, D + 2.5, 4.0, 'GB_White')                      # sign plate over the canopy
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'POLICE'; txt.size = 0.75; txt.extrude = 0.04; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(6.5, D + 2.52, 3.55); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_PoliceBlue')); to.parent = root; col.objects.link(to)

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.25, 'GB_Roof')
for (x, y) in ((4, 4), (9, 4), (20, 15)):
    R.box(x, y, H_WALL + 0.25, x + 2.6, y + 2.0, H_WALL + 1.3, 'GB_MidGrey')
R.cyl_z(22.0, 26.0, H_WALL + 0.25, H_WALL + 9.0, 0.08, 'GB_DarkGrey')        # radio mast
for z in (H_WALL + 4.0, H_WALL + 7.0):
    R.box(21.5, 25.96, z, 22.5, 26.04, z + 0.05, 'GB_DarkGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
def chair(x, y, face, m='GB_Seat'):
    F.box(x, y, 0, x + 0.5, y + 0.5, 0.46, m)
    by0, by1 = (y, y + 0.08) if face > 0 else (y + 0.42, y + 0.5)
    F.box(x, by0, 0.46, x + 0.5, by1, 0.95, m)
def chair_x(x, y, face, m='GB_Seat'):            # face = +1 looks towards +x
    F.box(x, y, 0, x + 0.5, y + 0.5, 0.46, m)
    bx0, bx1 = (x, x + 0.08) if face > 0 else (x + 0.42, x + 0.5)
    F.box(bx0, y, 0.46, bx1, y + 0.5, 0.95, m)

# 1 front desk with phone, visitor book, lost-property box; 2 waiting chairs
F.box(8.4, 24.6, 0, 9.4, 29.0, 1.1, 'GB_Wood'); F.box(8.35, 24.55, 1.1, 9.45, 29.05, 1.15, 'GB_LightGrey')
F.box(8.6, 26.0, 1.15, 8.9, 26.3, 1.25, 'GB_DarkGrey'); F.box(8.5, 26.8, 1.15, 8.9, 27.2, 1.18, 'GB_PoliceBlue')
F.box(8.55, 28.0, 1.15, 9.25, 28.7, 1.5, 'GB_Paper'); F.box(9.7, 26.5, 0, 10.2, 27.0, 0.6, 'GB_Seat')
for k in range(6):
    chair(3.2 + 0.8 * k, 23.15, +1)
F.box(0.6, 30.0, 0, 1.4, 30.6, 0.6, 'GB_DarkGrey'); F.box(0.5, 29.9, 0.6, 1.5, 30.7, 1.6, 'GB_Plant')
# 3 bullpen desks: PC, case files, radio charger, mug; a chair each
for r in range(2):
    for c in range(3):
        x, y = 2 + 5 * c, 13 + 5 * r
        F.box(x, y, 0.72, x + 2.4, y + 1.2, 0.76, 'GB_LightGrey')
        F.box(x + 0.05, y + 0.05, 0, x + 0.6, y + 1.15, 0.72, 'GB_MidGrey')                # drawer pedestal
        F.box(x + 2.3, y + 0.05, 0, x + 2.35, y + 1.15, 0.72, 'GB_MidGrey')
        F.box(x + 1.0, y + 0.1, 0.76, x + 1.6, y + 0.2, 1.15, 'GB_Screen')
        F.box(x + 0.2, y + 0.3, 0.76, x + 0.6, y + 0.7, 0.86, 'GB_Paper')
        F.box(x + 1.9, y + 0.2, 0.76, x + 2.2, y + 0.45, 0.9, 'GB_DarkGrey')
        F.box(x + 2.0, y + 0.8, 0.76, x + 2.1, y + 0.9, 0.86, 'GB_White')
        chair(x + 1.05, y + 1.4, -1, 'GB_DarkGrey')
# 4 briefing table with city map, radios, notepads; chairs round it; 5 whiteboard of wanted photos
F.box(19.6, 14.0, 0.72, 24.2, 16.2, 0.76, 'GB_Wood')
for (lx, ly) in ((19.7, 14.1), (24.0, 14.1), (19.7, 16.0), (24.0, 16.0)):
    F.box(lx, ly, 0, lx + 0.1, ly + 0.1, 0.72, 'GB_Wood')
F.box(20.4, 14.5, 0.76, 23.4, 15.7, 0.77, 'GB_Paper')
for k in range(4): F.box(20.6 + k * 0.8, 14.3, 0.77, 20.75 + k * 0.8, 14.4, 0.95, 'GB_DarkGrey')
for k in range(4):
    chair(19.9 + k * 1.1, 13.3, +1); chair(19.9 + k * 1.1, 16.4, -1)
F.box(25.62, 12.0, 0.9, 25.7, 18.0, 2.3, 'GB_White')
for k in range(10):
    F.box(25.6, 12.3 + (k % 5) * 1.1, 1.3 + (k // 5) * 0.55, 25.62, 12.75 + (k % 5) * 1.1, 1.7 + (k // 5) * 0.55, random.choice(['GB_Paper', 'GB_Red', 'GB_Orange']))
for k in range(6): chair_x(21.0 + (k % 3) * 1.2, 18.5 + (k // 3) * 1.4, +1)        # rows facing the board
# 6 weapon racks (pegboards with long guns and pistols), 7 ammo cupboards, 8 armory counter
def rack(x0, y0, x1, y1, face_axis, face_dir):
    F.box(x0, y0, 0, x1, y1, 2.2, 'GB_MidGrey')
    L = (y1 - y0) if face_axis == 'x' else (x1 - x0)
    n = int(L / 0.25)
    for k in range(n):
        p = (y0 if face_axis == 'x' else x0) + 0.15 + k * L / n
        h = 1.05 if k % 3 else 0.45
        z0 = 0.6 if k % 3 else 1.5
        if face_axis == 'x':
            fx = x1 if face_dir > 0 else x0 - 0.06
            F.box(fx, p, z0, fx + 0.06, p + 0.07, z0 + h, 'GB_DarkGrey')
        else:
            fy = y1 if face_dir > 0 else y0 - 0.06
            F.box(p, fy, z0, p + 0.07, fy + 0.06, z0 + h, 'GB_DarkGrey')
rack(0.3, 0.5, 0.8, 4.5, 'x', +1)
rack(0.3, 5.0, 0.8, 8.6, 'x', +1)
rack(7.2, 0.5, 7.7, 4.5, 'x', -1)
rack(2.0, 0.3, 6.0, 0.8, 'y', +1)
for x in (2.0, 4.2):
    F.box(x, 5.0, 0, x + 1.6, 5.8, 1.8, 'GB_DarkGrey')
    for k in range(3): F.box(x + 0.05, 5.8, 0.2 + k * 0.55, x + 1.55, 5.82, 0.65 + k * 0.55, 'GB_MidGrey')
F.box(1.5, 9.0, 0, 6.5, 9.9, 1.05, 'GB_MidGrey'); F.box(1.45, 8.95, 1.05, 6.55, 9.95, 1.1, 'GB_LightGrey')
F.box(2.0, 9.2, 1.1, 2.4, 9.6, 1.13, 'GB_Paper')
for k in range(4): F.box(3.0 + k * 0.7, 9.1, 1.1, 3.55 + k * 0.7, 9.75, 1.22, 'GB_PoliceBlue')   # body armour vests
# 9 lockers, 10 bench
for k in range(8):
    y = 0.4 + 1.2 * k
    F.box(8.2, y, 0, 8.8, y + 1.0, 2.0, 'GB_PoliceBlue')
    F.box(8.8, y + 0.48, 0.1, 8.82, y + 0.52, 1.9, 'GB_DarkGrey'); F.box(8.8, y + 0.4, 1.0, 8.83, y + 0.45, 1.15, 'GB_Chrome')
F.box(12.0, 4.0, 0.42, 12.6, 7.0, 0.48, 'GB_Wood')
for y in (4.1, 6.8): F.box(12.1, y, 0, 12.5, y + 0.1, 0.42, 'GB_Chrome')
# 11 holding cells: bunk and toilet each
for x in (16.5, 21.5):
    F.box(x, 0.5, 0.4, x + 0.8, 2.6, 0.5, 'GB_MidGrey'); F.box(x + 0.05, 0.55, 0.5, x + 0.75, 2.55, 0.6, 'GB_White')
    F.box(x + 3.0, 0.5, 0, x + 3.5, 1.1, 0.45, 'GB_Chrome')
# 12 evidence shelves: seized loot bags, tagged weapons
for x in (16.5, 21.0):
    for ux in (x, x + 1.97, x + 3.94):
        for uy in (8.0, 8.64):
            F.box(ux, uy, 0, ux + 0.06, uy + 0.06, 2.0, 'GB_MidGrey')
    F.box(x, 8.0, 1.97, x + 4.0, 8.7, 2.0, 'GB_MidGrey')
    for z in (0.1, 0.75, 1.4):
        F.box(x, 8.0, z, x + 4.0, 8.7, z + 0.03, 'GB_LightGrey')
        for k in range(5):
            F.box(x + 0.15 + k * 0.78, 8.1, z + 0.03, x + 0.75 + k * 0.78, 8.6, z + 0.03 + random.uniform(0.3, 0.5), random.choice(['GB_Loot', 'GB_Paper', 'GB_DarkGrey']))
# 13 filing cupboards, 14 records desk with printer and fingerprint kit
for (x, y, w, d) in ((25.3, 24.0, 0.45, 2.2), (25.3, 26.6, 0.45, 2.2), (15.0, 30.2, 2.2, 0.5)):
    F.box(x, y, 0, x + w, y + d, 1.4, 'GB_MidGrey')
F.box(17.0, 26.0, 0.72, 20.0, 27.2, 0.76, 'GB_Wood')
for (lx, ly) in ((17.05, 26.05), (19.9, 26.05), (17.05, 27.1), (19.9, 27.1)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.72, 'GB_Wood')
F.box(17.2, 26.2, 0.76, 17.8, 26.7, 1.0, 'GB_White'); F.box(19.0, 26.3, 0.76, 19.5, 26.7, 0.85, 'GB_DarkGrey')
chair(18.25, 27.4, -1, 'GB_DarkGrey')
# 15 old evidence cage and 16 crate in the secret room
F.box(15.2, 0.4, 0, 15.8, 5.2, 0.05, 'GB_DarkGrey')
p = 0.4
while p < 5.2:
    F.box(15.2, p, 0, 15.23, p + 0.03, 2.2, 'GB_Chrome'); p += 0.15
F.box(15.2, 0.4, 2.17, 15.8, 5.2, 2.2, 'GB_Chrome')
for z in (0.05, 0.8, 1.5):
    F.box(15.25, 0.45, z, 15.8, 5.15, z + 0.03, 'GB_MidGrey')
    for k in range(9): F.box(15.35, 0.55 + k * 0.5, z + 0.03, 15.7, 0.9 + k * 0.5, z + 0.3, 'GB_Cash')
F.box(13.7, 4.2, 0, 14.7, 5.2, 0.8, 'GB_Wood'); F.box(13.75, 4.25, 0.8, 14.65, 5.15, 0.85, 'GB_DarkGrey')
fit = F.done('_Fittings')

# ---------- MOTOR POOL behind the station (30 x 26 m)
MP = Mesh()
MX0, MX1, MY0, MY1 = -2.0, 28.0, -26.0, 0.0
MP.box(MX0, MY0, -0.15, MX1, MY1, 0.0, 'GB_Asphalt')
MP.box(MX0, MY0 - 4, -0.15, MX1, MY0, -0.02, 'GB_Asphalt')                  # back street
for k in range(8):                                                          # 8 marked bays along the left fence, 2.7 x 5.5 m
    y = -1.2 - k * 2.8
    MP.box(MX0 + 0.3, y - 0.06, 0.0, MX0 + 5.8, y, 0.02, 'GB_Line')
    if k == 7: MP.box(MX0 + 0.3, y - 2.86, 0.0, MX0 + 5.8, y - 2.8, 0.02, 'GB_Line')
    MP.box(MX0 + 0.6, y - 1.7, 0.0, MX0 + 1.4, y - 1.1, 0.02, 'GB_PoliceBlue')
MP.box(MX0 + 5.8, -23.66, 0.0, MX0 + 5.86, -1.2, 0.02, 'GB_Line')
for y in (-4.0, -10.0, -16.0, -22.0):                                       # lane arrows
    MP.box(14.0, y, 0.0, 14.3, y + 1.6, 0.02, 'GB_White')
# 2.5 m fence (not climbable): posts, rails, wire
def fence(axis, at, s0, s1, gaps=()):
    pieces, cur = [], s0
    for a, b in sorted(gaps):
        pieces.append((cur, a)); cur = b
    pieces.append((cur, s1))
    for a, b in pieces:
        if b - a < 0.1: continue
        for z in (0.05, 1.25, 2.45):
            if axis == 'x': MP.box(a, at - 0.025, z, b, at + 0.025, z + 0.05, 'GB_MidGrey')
            else: MP.box(at - 0.025, a, z, at + 0.025, b, z + 0.05, 'GB_MidGrey')
        p = a + 0.1
        while p < b - 0.05:
            if axis == 'x': MP.box(p, at - 0.008, 0.05, p + 0.016, at + 0.008, 2.45, 'GB_LightGrey')
            else: MP.box(at - 0.008, p, 0.05, at + 0.008, p + 0.016, 2.45, 'GB_LightGrey')
            p += 0.2
        q = a
        while q <= b + 0.01:
            qq = min(q, b - 0.08)
            if axis == 'x': MP.box(qq, at - 0.05, 0, qq + 0.08, at + 0.05, 2.7, 'GB_DarkGrey')
            else: MP.box(at - 0.05, qq, 0, at + 0.05, qq + 0.08, 2.7, 'GB_DarkGrey')
            q += 3.0
GATE = (10.0, 17.0)
fence('x', MY0, MX0, MX1, [GATE])
fence('y', MX0, MY0, MY1)
fence('y', MX1, MY0, MY1)
fence('x', MY1 - 0.05, MX0, 0.0); fence('x', MY1 - 0.05, W, MX1)            # short runs either side of the building
# gate booth with a barrier arm (raised)
MP.box(17.6, -25.4, 0, 19.8, -23.4, 2.6, 'GB_White'); MP.box(17.5, -25.5, 2.6, 19.9, -23.3, 2.8, 'GB_PoliceBlue')
MP.box(17.55, -24.9, 1.0, 17.6, -23.9, 2.0, 'GB_Glass'); MP.box(18.0, -25.45, 1.0, 19.4, -25.4, 2.0, 'GB_Glass')
MP.box(17.2, -25.9, 0, 17.5, -25.6, 1.1, 'GB_DarkGrey')
MP.box(17.3, -25.8, 1.1, 17.4, -25.7, 7.0, 'GB_White')                   # barrier arm, raised
# floodlights
for (x, y) in ((MX0 + 0.5, -25.5), (MX1 - 0.5, -25.5), (MX1 - 0.5, -0.8)):
    MP.cyl_z(x, y, 0, 7.0, 0.12, 'GB_DarkGrey'); MP.box(x - 0.5, y - 0.3, 7.0, x + 0.5, y + 0.3, 7.3, 'GB_DarkGrey')
pool = MP.done('_MotorPool')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (4.5, 6.5)), ('R', (6.5, 8.5))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.17, 0.0, b - 0.02, D - 0.13, 2.68, 'GB_Glass'),
                                (a + 0.02, D - 0.2, 0.0, b - 0.02, D - 0.1, 0.12, 'GB_DarkGrey'),
                                (a + 0.02, D - 0.2, 2.56, b - 0.02, D - 0.1, 2.68, 'GB_DarkGrey'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.2, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.1, 2.68, 'GB_DarkGrey'),
                                ((a + 0.02) if side == 'L' else (b - 0.12), D - 0.2, 0.0, (a + 0.12) if side == 'L' else (b - 0.02), D - 0.1, 2.68, 'GB_DarkGrey'),
                                ((b - 0.3) if side == 'L' else (a + 0.2), D - 0.28, 0.9, (b - 0.25) if side == 'L' else (a + 0.25), D - 0.02, 1.6, 'GB_Chrome')])
for side, (a, b) in (('L', (10.2, 11.7)), ('R', (11.7, 13.2))):
    part(f'_DoorBack_{side}', [(a + 0.02, 0.1, 0, b - 0.02, 0.22, 2.78, 'GB_MidGrey'),
                               ((b - 0.2) if side == 'L' else (a + 0.1), 0.0, 0.95, (b - 0.1) if side == 'L' else (a + 0.2), 0.1, 1.05, 'GB_Chrome')])
for i, x in enumerate((18.0, 23.0), 1):                                     # barred cell doors, closed
    bars = [(x + 0.05, 4.94, 0, x + 1.05, 5.06, 0.08, 'GB_DarkGrey'), (x + 0.05, 4.94, 2.5, x + 1.05, 5.06, 2.6, 'GB_DarkGrey'),
            (x + 0.05, 4.94, 1.1, x + 1.05, 5.06, 1.18, 'GB_DarkGrey'), (x + 0.85, 4.9, 1.0, x + 1.0, 5.1, 1.3, 'GB_Chrome')]
    for k in range(7):
        bars.append((x + 0.12 + k * 0.14, 4.97, 0, x + 0.16 + k * 0.14, 5.03, 2.6, 'GB_DarkGrey'))
    part(f'_CellDoor_{i}', bars)
part('_SecretDoor', [(13.35, 1.92, 0, 13.45, 3.08, H_WALL, 'GB_Purple')])
part('_SecretLoot_1', [(14.05, 0.85, 0, 14.55, 1.35, 0.4, 'GB_DarkGrey'), (14.1, 0.9, 0.4, 14.5, 1.3, 0.43, 'GB_Cash')])
part('_SecretLoot_2', [(14.05, 3.15, 0, 14.55, 3.65, 0.4, 'GB_DarkGrey'), (14.1, 3.2, 0.4, 14.5, 3.6, 0.43, 'GB_Cash')])
part('_SecurityBox', [(-0.25, 15.6, 1.0, 0, 16.4, 1.8, 'GB_Orange'), (-0.28, 15.8, 1.3, -0.25, 16.2, 1.5, 'GB_DarkGrey'),
                      (-0.08, 15.93, 1.8, 0, 16.07, H_WALL, 'GB_DarkGrey')])
part('_Flagpole', [(1.0, D + 2.8, 0, 1.12, D + 2.92, 8.0, 'GB_Chrome'), (1.12, D + 2.84, 6.6, 2.6, D + 2.88, 7.6, 'GB_PoliceBlue')])

# cameras on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 30.65, -45), (13.65, 23.35, 135), (0.35, 11.35, 45), (17.65, 11.35, 135), (7.65, 10.65, 225),
        (16.35, 10.65, -45), (25.65, 30.65, 225), (25.65, 11.35, 135)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 0.55)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 0.55)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_ArmoryMenu', 4.0, 10.4, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_DeskSergeant', 9.8, 26.8, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Key', 14.05, 18.6, 0.6, 'ARROWS', 0.2)                 # in a bullpen desk drawer
empty('_MRK_SecretLoot_1', 14.3, 1.1, 0.5, 'SPHERE', 0.25)
empty('_MRK_SecretLoot_2', 14.3, 3.4, 0.5, 'SPHERE', 0.25)
for k in range(6):                                                  # cop spawn points in the bullpen
    empty(f'_MRK_Spawn_Cop_{k + 1}', 3.0 + k * 2.4, 21.6, 0.0, 'SINGLE_ARROW', 0.8)
for k in range(8):
    empty(f'_MRK_CarBay_{k + 1}', MX0 + 3.05, -2.6 - k * 2.8, 0.0, 'CUBE', 0.4)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons), 'motor pool', len(pool.data.polygons))
