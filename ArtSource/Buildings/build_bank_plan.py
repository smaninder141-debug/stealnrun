# Builds BLD_Bank_Plan in the open Blender file, from the canvas floor plan:
# ground floor 35 x 41 m (7 m lobby) and a basement vault 22 x 12 m below it.
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front edge y = 41).
# The basement plan (bx, by) sits at ground plan (bx + 13, by + 6), so its stairs land under the stair room.
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_Bank_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_Bank_Plan'
ROOT_AT = Vector((335.0, -40.0, 0.0))
W, D = 35.0, 41.0
H_WALL, PARAPET = 7.0, 0.8          # README: bank lobby 7.0 m
T_EXT, T_INT = 0.3, 0.12
SLAB = 0.3                          # ground floor slab, basement ceiling underneath
BZ = -4.0                           # basement floor level
BOX, BOY = 13.0, 6.0                # basement plan offset in ground plan
random.seed(31)

def P(x, y, z=0.0):
    return Vector((x - W / 2, D / 2 - y, z))

def B(bx, by):                       # basement plan -> ground plan
    return bx + BOX, by + BOY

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
        idx = self.mi(m)
        for f in {f for v in vs for f in v.link_faces}: f.material_index = idx
    def disc(self, x, y0, y1, z, r, m, seg=32):
        """Cylinder with its axis along plan y (a round door facing the corridor)."""
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=abs(y1 - y0))
        vs = res['verts']
        bmesh.ops.rotate(self.bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.radians(90), 3, 'X'), verts=vs)
        bmesh.ops.translate(self.bm, vec=P(x, (y0 + y1) / 2, z), verts=vs)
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

def wall_x(M, y, x0, x1, gaps, t, m, h, inner_side=None, z0=0.0):
    y0, y1 = (y - t / 2, y + t / 2) if inner_side is None else ((y, y + t) if inner_side > 0 else (y - t, y))
    cur = x0
    for a, b, top in sorted(gaps):
        if a > cur: M.box(cur, y0, z0, a, y1, z0 + h, m)
        if top < h: M.box(a, y0, z0 + top, b, y1, z0 + h, m)
        cur = b
    if cur < x1: M.box(cur, y0, z0, x1, y1, z0 + h, m)

def wall_y(M, x, y0, y1, gaps, t, m, h, inner_side=None, z0=0.0):
    x0, x1 = (x - t / 2, x + t / 2) if inner_side is None else ((x, x + t) if inner_side > 0 else (x - t, x))
    cur = y0
    for a, b, top in sorted(gaps):
        if a > cur: M.box(x0, cur, z0, x1, a, z0 + h, m)
        if top < h: M.box(x0, a, z0 + top, x1, b, z0 + h, m)
        cur = b
    if cur < y1: M.box(x0, cur, z0, x1, y1, z0 + h, m)

# stairs to the vault: 2.6 m wide, top landing at the back wall, down towards the street
ST_X0, ST_X1 = 24.0, 26.6
ST_Y0, ST_RUN, ST_N = 1.8, 5.7, 15
ST_Y1 = ST_Y0 + ST_RUN                   # 7.5: foot of the stairs, in the basement corridor
HOLE_Y1 = 5.4                            # slab open until there is 2.2 m headroom

# ---------- SHELL (ground floor)
S = Mesh()
for (x0, y0, x1, y1) in ((0, 0, W, ST_Y0), (0, ST_Y0, ST_X0, HOLE_Y1), (ST_X1, ST_Y0, W, HOLE_Y1), (0, HOLE_Y1, W, 17)):
    S.box(x0, y0, -SLAB, x1, y1, 0, 'GB_Floor')
S.box(0, 17, -SLAB, W, D, 0, 'GB_Tile')                         # lobby
S.box(-3, D, -0.3, W + 4, D + 7.4, 0.0, 'GB_Concrete')          # portico deck and pavement
S.box(-3, -3, -0.3, 0, D, -0.02, 'GB_Concrete')                 # pavement on the left
S.box(W, -3, -0.3, W + 4, D, -0.02, 'GB_Asphalt')               # alley on the right (staff door, security box)
S.box(0, -3, -0.3, W, 0, -0.02, 'GB_Asphalt')                   # back lane

EXT, INT = 'GB_WallA', 'GB_Interior'
HT = H_WALL + PARAPET
SIDE_WIN = [(21.0, 25.0), (28.0, 32.0), (35.0, 39.0)]
def side_wall(x, side, gaps):
    wall_y(S, x, 0, D, gaps, T_EXT, EXT, HT + SLAB, inner_side=side, z0=-SLAB)
    xa, xb = (x, x + T_EXT) if side > 0 else (x - T_EXT, x)
    for a, b in SIDE_WIN:                                    # tall lobby windows
        S.box(xa, a, -SLAB, xb, b, 1.5, EXT); S.box(xa, a, 5.5, xb, b, HT, EXT)
        S.box(xa + 0.1, a, 1.5, xb - 0.1, b, 5.5, 'GB_Glass')
        S.box(xa + 0.08, (a + b) / 2 - 0.05, 1.5, xb - 0.08, (a + b) / 2 + 0.05, 5.5, 'GB_Chrome')
wall_x(S, 0, 0, W, [], T_EXT, EXT, HT + SLAB, inner_side=+1, z0=-SLAB)                         # back
side_wall(0, +1, [(a, b, 99) for a, b in SIDE_WIN])                                             # left
side_wall(W, -1, [(10.5, 11.9, 2.2 + SLAB)] + [(a, b, 99) for a, b in SIDE_WIN])               # right, staff door
# front: 6 m glass entrance (14.5-20.5) and two tall windows
y0f, y1f = D - T_EXT, D
DOOR = (14.5, 20.5); DOOR_H = 3.2; TRANSOM = 5.2
WIN = [(1.5, 12.5), (22.5, 33.5)]
cur = 0.0
for a, b in sorted(WIN + [DOOR]):
    if a > cur: S.box(cur, y0f, -SLAB, a, y1f, HT, EXT)
    cur = b
S.box(cur, y0f, -SLAB, W, y1f, HT, EXT)
for a, b in WIN:
    S.box(a, y0f, -SLAB, b, y1f, 1.0, EXT); S.box(a, y0f, 6.0, b, y1f, HT, EXT)
    S.box(a, y1f - 0.17, 1.0, b, y1f - 0.13, 6.0, 'GB_Glass')
    for k in range(7):
        xm = a + (b - a) * k / 6
        S.box(xm - 0.05, y1f - 0.2, 1.0, xm + 0.05, y1f - 0.1, 6.0, 'GB_Chrome')
    S.box(a, y1f - 0.2, 3.45, b, y1f - 0.1, 3.55, 'GB_Chrome')
S.box(DOOR[0], y0f, TRANSOM, DOOR[1], y1f, HT, EXT)
S.box(DOOR[0], y1f - 0.17, DOOR_H + 0.1, DOOR[1], y1f - 0.13, TRANSOM, 'GB_Glass')            # transom glass
S.box(DOOR[0], y1f - 0.2, DOOR_H, DOOR[1], y1f - 0.1, DOOR_H + 0.1, 'GB_Chrome')
for a, b in ((14.5, 16.3), (18.7, 20.5)):                                                      # fixed side panels
    S.box(a, y1f - 0.17, 0, b, y1f - 0.13, DOOR_H, 'GB_Glass')
    S.box(a, y1f - 0.2, 0, b, y1f - 0.1, 0.12, 'GB_Chrome')
    S.box(b - 0.06 if a < 17 else a, y1f - 0.2, 0, b if a < 17 else a + 0.06, y1f - 0.1, TRANSOM, 'GB_Chrome')
# portico: six columns and an entablature carrying the name
PX0, PX1, PY1 = 7.6, 27.4, D + 3.4
for xc in (8.5, 11.5, 14.0, 21.0, 23.5, 26.5):
    S.box(xc - 0.45, PY1 - 0.9, 0, xc + 0.45, PY1, 0.3, 'GB_Paper')
    S.box(xc - 0.3, PY1 - 0.75, 0.3, xc + 0.3, PY1 - 0.15, 6.0, 'GB_Paper')
    S.box(xc - 0.42, PY1 - 0.87, 5.8, xc + 0.42, PY1 - 0.03, 6.2, 'GB_Paper')
S.box(PX0, D, 6.2, PX1, PY1, 7.0, 'GB_Paper')
S.box(PX0 - 0.2, D, 7.0, PX1 + 0.2, PY1 + 0.2, 7.25, 'GB_Paper')
S.box(PX0 - 0.6, D, -0.3, PX1 + 0.6, PY1 + 0.6, 0.05, 'GB_LightGrey')                          # portico deck
# ground floor interior walls (full height; doorways 1.2-1.4 m x 2.2 m)
wall_x(S, 8.0, T_EXT, W - T_EXT, [(5.0, 6.2, 2.2), (17.0, 18.2, 2.2), (26.5, 27.9, 2.2)], T_INT, INT, H_WALL)
wall_y(S, 12.0, T_EXT, 8.0, [], T_INT, INT, H_WALL)
wall_y(S, 23.0, T_EXT, 8.0, [], T_INT, INT, H_WALL)
# teller line: low partitions either side of the counter, glass and fascia over the counter
wall_x(S, 17.0, T_EXT, 2.0, [], T_INT, INT, 3.0)
wall_x(S, 17.0, 28.0, W - T_EXT, [(30.0, 31.4, 2.2)], T_INT, INT, 3.0)
# stair well under the slab
for x in (ST_X0 - 0.3, ST_X1):
    S.box(x, ST_Y0 - 0.3, BZ, x + 0.3, BOY + 0.3, 0, 'GB_Concrete')
S.box(ST_X0 - 0.3, ST_Y0 - 0.3, BZ, ST_X1 + 0.3, ST_Y0, 0, 'GB_Concrete')
# railing round the stair opening
for x in (ST_X0 - 0.06, ST_X1 + 0.01):
    S.box(x, ST_Y0, 0.95, x + 0.05, HOLE_Y1 + 0.05, 1.0, 'GB_Chrome')
    for k in range(5):
        y = ST_Y0 + 0.05 + k * (HOLE_Y1 - ST_Y0) / 4.0
        S.box(x, y - 0.03, 0, x + 0.05, y + 0.02, 0.95, 'GB_Chrome')
S.box(ST_X0 - 0.06, HOLE_Y1, 0.95, ST_X1 + 0.06, HOLE_Y1 + 0.05, 1.0, 'GB_Chrome')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'FIRST BRIGHTWATER BANK'; txt.size = 0.55; txt.extrude = 0.03; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(17.5, PY1 + 0.02, 6.6); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Trim')); to.parent = root; col.objects.link(to)

# ---------- BASEMENT (shell + stairs)
BS = Mesh()
BH = -SLAB - BZ                                                      # 3.7 m clear
gx0, gy0 = B(0, 0); gx1, gy1 = B(22, 12)
BS.box(gx0, gy0, BZ - 0.2, gx1, gy1, BZ, 'GB_Concrete')
BS.box(ST_X0, ST_Y0, BZ - 0.2, ST_X1, gy0, BZ, 'GB_Concrete')
wall_x(BS, gy0, gx0, gx1, [(ST_X0, ST_X1, BH)], 0.3, 'GB_Concrete', BH, inner_side=+1, z0=BZ)    # back, opening for the stairs
wall_x(BS, gy1, gx0, gx1, [], 0.3, 'GB_Concrete', BH, inner_side=-1, z0=BZ)
wall_y(BS, gx0, gy0, gy1, [], 0.3, 'GB_Concrete', BH, inner_side=+1, z0=BZ)
wall_y(BS, gx1, gy0, gy1, [], 0.3, 'GB_Concrete', BH, inner_side=-1, z0=BZ)
# vault front wall, 0.6 m, round door opening 2.0 x 2.4
vx0, _ = B(0.3, 0); vx1, vy = B(16, 3)
dx0, _ = B(7, 0); dx1, _ = B(9, 0)
wall_x(BS, vy, vx0, vx1, [(dx0, dx1, 2.4)], 0.6, 'GB_MidGrey', BH, z0=BZ)
# secret-room wall at the end of the corridor (hidden door gap filled by its own object)
sx, _ = B(16, 0); _, h0 = B(0, 0.7); _, h1 = B(0, 2.3)
wall_y(BS, sx + 0.15, gy0 + 0.3, gy1 - 0.3, [(h0, h1, BH)], 0.3, 'GB_Concrete', BH, z0=BZ)
# stairs: solid flight of 15 steps
rise = -BZ / ST_N; tread = ST_RUN / ST_N
for i in range(ST_N):
    BS.box(ST_X0, ST_Y0 + i * tread, BZ, ST_X1, ST_Y0 + (i + 1) * tread, -(i + 1) * rise + 0.0001 if i < ST_N - 1 else BZ + 0.01, 'GB_LightGrey')
L_RAIL = math.hypot(ST_RUN, -BZ); A_RAIL = math.atan2(-BZ, ST_RUN)
for x in (ST_X0 + 0.05, ST_X1 - 0.1):                                  # handrails: posts and a sloped rail
    for i in range(0, ST_N, 3):
        y = ST_Y0 + (i + 0.5) * tread; z = -(i + 1) * rise
        BS.box(x, y - 0.025, z, x + 0.05, y + 0.025, z + 0.9, 'GB_Chrome')
    c = P(x + 0.025, ST_Y0 + ST_RUN / 2, BZ / 2 + 0.9)
    BS.raw(c + Vector((-0.025, -L_RAIL / 2, -0.025)), c + Vector((0.025, L_RAIL / 2, 0.025)), 'GB_Chrome',
           Matrix.Rotation(A_RAIL, 3, 'X'), c)
basement = BS.done('_Basement')

# ---------- ROOF
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.25, 'GB_Roof')
for (x, y) in ((3, 2), (7, 2), (11, 2)):
    R.box(x, y, H_WALL + 0.25, x + 2.6, y + 2.0, H_WALL + 1.3, 'GB_MidGrey')
R.box(10.0, 22.0, H_WALL + 0.25, 25.0, 34.0, H_WALL + 0.6, 'GB_LightGrey')       # skylight curb over the lobby
R.box(10.3, 22.3, H_WALL + 0.6, 24.7, 33.7, H_WALL + 0.65, 'GB_Glass')
R.done('_Roof')

# ---------- FITTINGS (ground floor)
F = Mesh()
def chair(x, y, face, m='GB_Seat'):
    """Simple chair, 0.5 m square; face = +1 looks towards +y, -1 towards -y."""
    F.box(x, y, 0, x + 0.5, y + 0.5, 0.46, m)
    by0, by1 = (y, y + 0.08) if face > 0 else (y + 0.42, y + 0.5)
    F.box(x, by0, 0.46, x + 0.5, by1, 0.95, m)

# 1 teller counter with glass screen, 5 windows, fascia above
F.box(2.0, 16.2, 0, 28.0, 17.2, 1.05, 'GB_Wood'); F.box(1.95, 16.15, 1.05, 28.05, 17.25, 1.1, 'GB_Paper')
F.box(2.0, 16.66, 1.1, 28.0, 16.7, 2.4, 'GB_Glass')
F.box(2.0, 16.2, 2.4, 28.0, 17.2, 3.0, 'GB_Wood')
for k in range(6):
    x = 2.0 + k * 26.0 / 5
    F.box(x - 0.05, 16.6, 1.1, x + 0.05, 16.76, 2.4, 'GB_Chrome')
for k in range(5):
    xc = 2.0 + (k + 0.5) * 26.0 / 5
    F.box(xc - 0.4, 16.62, 1.1, xc + 0.4, 16.74, 1.22, 'GB_DarkGrey')        # deal tray slot
    F.box(xc + 0.6, 16.95, 1.1, xc + 0.75, 17.1, 1.16, 'GB_Chrome')          # bell
    F.box(xc - 0.9, 16.9, 1.1, xc - 0.7, 17.15, 1.13, 'GB_Paper')            # slips
# 2 teller desks with screen, coin counter, stamp; chairs facing the counter
for k in range(5):
    x = 3.2 + 5 * k
    F.box(x, 13.6, 0, x + 2.2, 14.6, 0.75, 'GB_Wood')
    F.box(x + 0.9, 13.7, 0.75, x + 1.5, 13.8, 1.15, 'GB_Screen')
    F.box(x + 0.2, 13.75, 0.75, x + 0.55, 14.1, 0.95, 'GB_DarkGrey')
    F.box(x + 1.8, 14.2, 0.75, x + 1.95, 14.35, 0.85, 'GB_Red')
    chair(x + 0.85, 15.0, +1)
# 3 waiting benches
for k in range(4):
    x = 4 + 8 * k
    F.box(x, 27.0, 0.4, x + 4.0, 27.8, 0.48, 'GB_Wood')
    for lx in (x + 0.2, x + 3.7):
        F.box(lx, 27.1, 0, lx + 0.1, 27.7, 0.4, 'GB_Chrome')
# 4 standing writing tables with slips and pens
for x in (6, 26):
    F.box(x, 33.0, 1.05, x + 3.0, 34.2, 1.12, 'GB_Paper')
    F.box(x + 1.3, 33.4, 0, x + 1.7, 33.8, 1.05, 'GB_Chrome')
    for k in range(4):
        F.box(x + 0.3 + k * 0.7, 33.3, 1.12, x + 0.6 + k * 0.7, 33.7, 1.13, 'GB_White')
# 5 office desks with PC, phone, papers; two visitor chairs and an office chair
for (x, y, w, d) in ((3, 3, 3, 1.4), (15, 3, 3.4, 1.6)):
    F.box(x, y, 0, x + w, y + d, 0.76, 'GB_Wood')
    F.box(x + 0.4, y + 0.1, 0.76, x + 1.1, y + 0.2, 1.2, 'GB_Screen')
    F.box(x + w - 0.6, y + 0.3, 0.76, x + w - 0.35, y + 0.55, 0.85, 'GB_DarkGrey')
    F.box(x + 1.4, y + 0.6, 0.76, x + 2.0, y + 1.0, 0.78, 'GB_Paper')
    F.box(x + w / 2 - 0.2, y + d - 0.12, 0.76, x + w / 2 + 0.2, y + d - 0.05, 0.85, 'GB_Yellow')     # name plate
    chair(x + w / 2 - 0.25, y - 0.7, +1, 'GB_DarkGrey')
    for cx in (x + 0.3, x + w - 0.8):
        chair(cx, y + d + 0.35, -1)
# 6 filing cupboards
for (x, y, w, d) in ((0.3, 0.4, 0.6, 2.5), (0.3, 4.4, 0.6, 2.5), (22.2, 0.4, 0.6, 2.5), (12.3, 4.8, 0.6, 2.5)):
    F.box(x, y, 0, x + w, y + d, 1.4, 'GB_MidGrey')
    for z in (0.35, 0.7, 1.05):
        F.box(x - 0.01, y + 0.05, z - 0.01, x + w + 0.01, y + d - 0.05, z + 0.01, 'GB_DarkGrey')
# 7 plants in the lobby corners
for (x, y) in ((0.6, 39.2), (33.2, 39.2), (0.6, 17.6), (33.2, 17.6)):
    F.box(x + 0.2, y + 0.2, 0, x + 1.0, y + 1.0, 0.6, 'GB_DarkGrey')
    F.box(x, y, 0.6, x + 1.2, y + 1.2, 1.8, 'GB_Plant')
# 9 key cupboard (vault-corridor keys, decor) on the teller side of the office wall
F.box(30.5, 8.06, 0.9, 34.5, 8.4, 2.0, 'GB_Wood')
for k in range(10):
    F.box(30.8 + k * 0.36, 8.4, 1.3, 30.85 + k * 0.36, 8.46, 1.45, 'GB_Yellow')
# queue posts in the lobby
for k in range(7):
    x = 9.0 + k * 2.8
    F.box(x - 0.08, 20.0, 0, x + 0.08, 20.16, 1.0, 'GB_Chrome')
    if k < 6: F.box(x, 20.05, 0.9, x + 2.8, 20.11, 0.96, 'GB_Red')
fit = F.done('_Fittings')

# ---------- BASEMENT FITTINGS
BF = Mesh()
def bbox(bx0, by0, z0, bx1, by1, z1, m):
    (x0, y0), (x1, y1) = B(bx0, by0), B(bx1, by1)
    BF.box(x0, y0, BZ + z0, x1, y1, BZ + z1, m)
# 11 cash trolleys with note bundles
for bx in (5.0, 9.6):
    bbox(bx, 7.3, 0.15, bx + 1.3, 8.1, 0.2, 'GB_Chrome'); bbox(bx, 7.3, 0.75, bx + 1.3, 8.1, 0.8, 'GB_Chrome')
    for (cx, cy) in ((0, 0), (1.25, 0), (0, 0.75), (1.25, 0.75)):
        bbox(bx + cx, 7.3 + cy, 0.05, bx + cx + 0.05, 7.35 + cy, 0.95, 'GB_Chrome')
    for k in range(6):
        bbox(bx + 0.1 + (k % 3) * 0.38, 7.4 + (k // 3) * 0.32, 0.8, bx + 0.42 + (k % 3) * 0.38, 7.66 + (k // 3) * 0.32, 0.95, 'GB_Cash')
# 12 corridor cupboard: money bags, seals, counting machine
bbox(0.3, 0.3, 0, 3.3, 0.9, 1.8, 'GB_MidGrey'); bbox(1.0, 0.92, 0.9, 1.6, 1.0, 1.1, 'GB_DarkGrey')
# 13 secret room: safe-deposit walls (box doors in a grid), 14 viewing table
def deposit_wall(bx0, by0, bx1, by1, face):
    bbox(bx0, by0, 0, bx1, by1, 2.4, 'GB_Chrome')
    along_x = (bx1 - bx0) > (by1 - by0)
    L = (bx1 - bx0) if along_x else (by1 - by0)
    n = int(L / 0.45)
    for i in range(n):
        for j in range(5):
            a = (bx0 if along_x else by0) + 0.05 + i * L / n; b = a + L / n - 0.06
            z0 = 0.1 + j * 0.46; z1 = z0 + 0.4
            if along_x:
                fy = by1 if face > 0 else by0 - 0.03
                bbox(a, fy, z0, b, fy + 0.03, z1, 'GB_MidGrey')
            else:
                fx = bx1 if face > 0 else bx0 - 0.03
                bbox(fx, a, z0, fx + 0.03, b, z1, 'GB_MidGrey')
deposit_wall(16.3, 0.3, 21.7, 1.0, +1)
deposit_wall(21.0, 1.2, 21.7, 10.8, -1)
deposit_wall(16.3, 11.0, 20.8, 11.7, -1)
bbox(17.6, 5.0, 0.8, 19.8, 6.2, 0.86, 'GB_Wood')
for (cx, cy) in ((17.7, 5.1), (19.6, 5.1), (17.7, 6.0), (19.6, 6.0)):
    bbox(cx, cy, 0, cx + 0.1, cy + 0.1, 0.8, 'GB_DarkGrey')
bbox(18.2, 5.3, 0.86, 18.9, 5.8, 1.0, 'GB_MidGrey'); bbox(18.25, 5.35, 1.0, 18.85, 5.75, 1.04, 'GB_Cash')   # open box of cash
basement_fit = BF.done('_BasementFittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (16.3, 17.5)), ('R', (17.5, 18.7))):
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.17, 0.0, b - 0.02, D - 0.13, DOOR_H - 0.02, 'GB_Glass'),
                                (a + 0.02, D - 0.2, 0.0, b - 0.02, D - 0.1, 0.12, 'GB_Chrome'),
                                (a + 0.02, D - 0.2, DOOR_H - 0.12, b - 0.02, D - 0.1, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.12) if side == 'L' else (a + 0.02), D - 0.2, 0.0, (b - 0.02) if side == 'L' else (a + 0.12), D - 0.1, DOOR_H - 0.02, 'GB_Chrome'),
                                ((b - 0.25) if side == 'L' else (a + 0.15), D - 0.28, 0.8, (b - 0.2) if side == 'L' else (a + 0.2), D - 0.02, 1.8, 'GB_Chrome')])
part('_DoorStaff', [(W - 0.2, 10.52, 0, W - 0.08, 11.88, 2.18, 'GB_MidGrey')])
part('_DoorStairs', [(26.52, 7.94, 0, 27.88, 8.06, 2.18, 'GB_Wood')])
_, hy0 = B(0, 0.7); _, hy1 = B(0, 2.3)
part('_SecretDoor', [(sx + 0.02, hy0 + 0.02, BZ, sx + 0.28, hy1 - 0.02, -SLAB, 'GB_Purple')])

# round vault door (drill 60 s), on the corridor face of the vault wall
vd = Mesh()
vcx = (dx0 + dx1) / 2; vcz = BZ + 1.25
fy = vy - 0.3                                                   # corridor face of the wall
vd.disc(vcx, fy - 0.06, fy, vcz, 1.45, 'GB_Chrome')            # frame ring on the wall
vd.disc(vcx, fy - 0.55, fy - 0.06, vcz, 1.25, 'GB_MidGrey')    # door
vd.disc(vcx, fy - 0.65, fy - 0.55, vcz, 0.18, 'GB_Chrome')     # hub
hub = P(vcx, fy - 0.6, vcz)
for ang in (0, 60, 120):
    vd.raw(hub + Vector((-0.75, -0.03, -0.035)), hub + Vector((0.75, 0.03, 0.035)), 'GB_Chrome', Matrix.Rotation(math.radians(ang), 3, 'Y'), hub)
vd.box(vcx + 1.2, fy - 0.5, BZ + 0.3, vcx + 1.5, fy - 0.06, BZ + 2.2, 'GB_DarkGrey')   # hinge
vd.done('_VaultDoor')

# 10 money cages: the loot (10 bags in the vault)
CAGES = [(0.3, 4.0, 0.8, 7.6), (14.9, 4.0, 0.8, 7.6), (3.5, 5.4, 9.0, 0.8), (3.5, 9.4, 9.0, 0.8)]
for i, (bx, by, bw, bd) in enumerate(CAGES, 1):
    m = Mesh()
    (x0, y0), (x1, y1) = B(bx, by), B(bx + bw, by + bd)
    along_x = bw > bd
    L = bw if along_x else bd
    n = int(L / 0.9) + 1
    for k in range(n + 1):                                     # posts
        p = (x0 if along_x else y0) + k * L / n
        for q in ((y0, y1) if along_x else (x0, x1)):
            if along_x: m.box(min(p, x1 - 0.04), q - (0.04 if q == y1 else 0), BZ, min(p, x1 - 0.04) + 0.04, q + (0.04 if q == y0 else 0), BZ + 2.2, 'GB_Chrome')
            else: m.box(q - (0.04 if q == x1 else 0), min(p, y1 - 0.04), BZ, q + (0.04 if q == x0 else 0), min(p, y1 - 0.04) + 0.04, BZ + 2.2, 'GB_Chrome')
    m.box(x0, y0, BZ + 2.17, x1, y1, BZ + 2.2, 'GB_Chrome')
    for z in (0.05, 0.75, 1.45):                               # shelves with cash bricks, gold bars, coin sacks
        m.box(x0, y0, BZ + z, x1, y1, BZ + z + 0.04, 'GB_DarkGrey')
        p = 0.1
        while p < L - 0.4:
            kind = random.random()
            s = 0.45 if kind < 0.6 else 0.3
            mt, hgt = ('GB_Cash', 0.4) if kind < 0.6 else (('GB_Loot', 0.12) if kind < 0.85 else ('GB_Paper', 0.45))
            if along_x: m.box(x0 + p, y0 + 0.1, BZ + z + 0.04, x0 + p + s, y1 - 0.1, BZ + z + 0.04 + hgt, mt)
            else: m.box(x0 + 0.1, y0 + p, BZ + z + 0.04, x1 - 0.1, y0 + p + s, BZ + z + 0.04 + hgt, mt)
            p += s + 0.08
    m.done(f'_MoneyCage_{i}')

for i, (bx, by) in enumerate(((18.0, 3.0), (19.8, 8.4), (17.6, 9.4)), 1):     # secret loot: cash bags
    x, y = B(bx, by)
    part(f'_SecretLoot_{i}', [(x - 0.3, y - 0.25, BZ, x + 0.3, y + 0.25, BZ + 0.45, 'GB_DarkGrey'),
                              (x - 0.12, y - 0.05, BZ + 0.45, x + 0.12, y + 0.05, BZ + 0.55, 'GB_DarkGrey')])
part('_SecurityBox', [(W, 14.1, 1.0, W + 0.25, 14.9, 1.8, 'GB_Orange'), (W + 0.25, 14.3, 1.3, W + 0.28, 14.7, 1.5, 'GB_DarkGrey'),
                      (W, 14.43, 1.8, W + 0.08, 14.57, H_WALL, 'GB_DarkGrey')])

# cameras on wall arms (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.4, 40.6, -45, 4.0), (34.6, 40.6, 225, 4.0), (0.4, 8.4, 30, 3.5), (34.6, 8.4, 150, 3.5), (22.6, 0.4, 135, 3.0), (23.4, 7.6, -45, 3.0)]
for (bx, by, ang) in ((0.4, 1.5, 0), (1.4, 3.4, 45), (15.6, 11.6, 225)):
    x, y = B(bx, by)
    CAMS.append((x, y, ang, -SLAB - 0.5))
for i, (x, y, ang, z) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, z)
    rz = Matrix.Rotation(math.radians(-ang), 3, 'Z')
    m.raw(pos + Vector((-0.45, -0.03, -0.03)), pos + Vector((0.0, 0.03, 0.03)), 'GB_DarkGrey', rz, pos)
    rot = rz @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
LOOT = [(0.7, 5.5), (0.7, 8.5), (15.3, 5.5), (15.3, 8.5), (5.5, 5.8), (10.5, 5.8), (5.5, 9.8), (10.5, 9.8), (5.65, 7.7), (10.25, 7.7)]
for i, (bx, by) in enumerate(LOOT, 1):
    x, y = B(bx, by); empty(f'_MRK_Loot_{i}', x, y, BZ + 1.0, 'SPHERE', 0.25)
x, y = B(8, 2.3); empty('_MRK_Drill', x, y, BZ + 1.0, 'SINGLE_ARROW', 0.8)
for i, (bx, by) in enumerate(((18.0, 3.0), (19.8, 8.4), (17.6, 9.4)), 1):
    x, y = B(bx, by); empty(f'_MRK_SecretLoot_{i}', x, y, BZ + 0.6, 'SPHERE', 0.25)
empty('_MRK_SilentAlarm', 15.0, 15.4, 0.9, 'CUBE', 0.1)
for k in range(5):
    empty(f'_MRK_Teller_{k + 1}', 4.3 + 5 * k, 15.25, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Customers', 17.5, 30.0, 0.0, 'CIRCLE', 3.0)
empty('_MRK_Key', 18.1, 3.8, 0.7, 'ARROWS', 0.2)                 # in the manager's desk

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'basement', len(basement.data.polygons),
      'fittings', len(fit.data.polygons), 'basement fittings', len(basement_fit.data.polygons))
