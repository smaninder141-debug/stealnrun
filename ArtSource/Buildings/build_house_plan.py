# Builds BLD_House_Plan in the open Blender file, from the canvas floor plan: a two-storey 10 x 9 m house.
# Follows the Maple Heights house rules (README): lot 16 x 26 m, root at the lot centre, house front at y = -3,
# floor 0.45 m up with steps, storeys 3.0 m, front door + back door to the kitchen, back gate to the alley.
# Plan coordinates: origin = back-left corner of the house, x to the right, y towards the street (front wall y = 9).
# Safe to re-run: removes only objects named BLD_House_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_House_Plan'
ROOT_AT = Vector((372.0, -40.0, 0.0))
W, D = 10.0, 9.0
G, U = 0.45, 3.45                    # ground floor and upstairs floor levels
TOP = U + 3.0                        # wall plate, 6.45
T_EXT, T_INT = 0.25, 0.12
random.seed(7)

def P(x, y, z=0.0):
    return Vector((x - 5.0, 6.0 - y, z))     # house front (y = 9) lands at local y = -3

# ---------- clean previous build
for o in [o for o in bpy.data.objects if o.name.startswith(NAME)]:
    bpy.data.objects.remove(o, do_unlink=True)
for m in [m for m in bpy.data.meshes if m.name.startswith(NAME) and m.users == 0]:
    bpy.data.meshes.remove(m)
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
    def cyl_z(self, x, y, z0, z1, r, m, seg=24):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=z1 - z0)
        bmesh.ops.translate(self.bm, vec=P(x, y, (z0 + z1) / 2), verts=res['verts'])
        self._mat(res['verts'], m)
    def prism_x(self, x0, x1, y0, y1, z0, ym, zr, m):
        """Triangular gable: base from y0 to y1 at z0, apex at (ym, zr), extruded from x0 to x1."""
        vs = [self.bm.verts.new(P(x, y, z)) for x in (x0, x1) for (y, z) in ((y0, z0), (y1, z0), (ym, zr))]
        f = self.bm.faces.new
        faces = [f((vs[0], vs[1], vs[2])), f((vs[5], vs[4], vs[3])),
                 f((vs[0], vs[3], vs[4], vs[1])), f((vs[1], vs[4], vs[5], vs[2])), f((vs[2], vs[5], vs[3], vs[0]))]
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        idx = self.mi(m)
        for fc in faces: fc.material_index = idx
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

# walls with openings: opening = (a, b, z_bottom, z_top); window=True adds glass, frame and sill
def wall(M, axis, at, s0, s1, z0, z1, t, side, m, openings=()):
    """axis 'x': wall runs along x at y = at; axis 'y': runs along y at x = at. side +1/-1/0 = thickness inside/outside/centred."""
    c0, c1 = (at, at + t) if side > 0 else ((at - t, at) if side < 0 else (at - t / 2, at + t / 2))
    def seg(a, b, za, zb, mm=m):
        if b - a < 1e-4 or zb - za < 1e-4: return
        if axis == 'x': M.box(a, c0, za, b, c1, zb, mm)
        else: M.box(c0, a, za, c1, b, zb, mm)
    cur = s0
    for (a, b, zb, zt, *kind) in sorted(openings):
        seg(cur, a, z0, z1); seg(a, b, z0, zb); seg(a, b, zt, z1)
        if kind and kind[0] == 'window':
            m0, m1 = (c0 + c1) / 2 - 0.02, (c0 + c1) / 2 + 0.02
            for (pa, pb, pza, pzb, mm) in ((a, b, zb, zt, 'GB_Glass'), (a, b, zb, zb + 0.06, 'GB_White'), (a, b, zt - 0.06, zt, 'GB_White'),
                                            (a, a + 0.06, zb, zt, 'GB_White'), (b - 0.06, b, zb, zt, 'GB_White'), ((a + b) / 2 - 0.03, (a + b) / 2 + 0.03, zb, zt, 'GB_White')):
                if axis == 'x': M.box(pa, m0 - (0.02 if mm == 'GB_White' else 0), pza, pb, m1 + (0.02 if mm == 'GB_White' else 0), pzb, mm)
                else: M.box(m0 - (0.02 if mm == 'GB_White' else 0), pa, pza, m1 + (0.02 if mm == 'GB_White' else 0), pb, pzb, mm)
        cur = b
    seg(cur, s1, z0, z1)

def win(a, b, level, h0=0.9, h1=2.2):
    return (a, b, level + h0, level + h1, 'window')

# stairs: right side of the hall, rising towards the street, 12 risers of 0.25 m
ST_X0, ST_X1, ST_Y0, ST_N = 8.65, 9.75, 4.3, 12
ST_T = 0.25
ST_Y1 = ST_Y0 + ST_N * ST_T          # 7.3
HOLE_Y0 = 5.1                        # upstairs slab open from here to the top of the flight

EXT, INT = 'GB_WallG', 'GB_Interior'

# ---------- SHELL: foundation, ground floor, exterior walls, porch
S = Mesh()
S.box(0, 0, 0, W, D, G - 0.02, 'GB_Concrete')
for (x0, y0, x1, y1, m) in ((T_EXT, T_EXT, 5, 4, 'GB_Tile'), (5, T_EXT, W - T_EXT, 4, 'GB_Floor'), (T_EXT, 4, W - T_EXT, D - T_EXT, 'GB_Floor')):
    S.box(x0, y0, G - 0.02, x1, y1, G, m)
# exterior walls, one storey at a time so windows can differ
wall(S, 'x', D, 0, W, 0, U, T_EXT, -1, EXT, [win(1.0, 2.6, G), win(4.2, 5.8, G), (7.6, 9.6, G, G + 2.3)])     # front, ground
wall(S, 'x', D, 0, W, U, TOP, T_EXT, -1, EXT, [win(1.2, 2.4, U, 1.2, 2.2), win(5.5, 7.0, U)])                 # front, upstairs
wall(S, 'x', 0, 0, W, 0, U, T_EXT, +1, EXT, [win(1.7, 3.1, G, 1.0, 1.9), win(6.6, 8.6, G)])                  # back, ground
wall(S, 'x', 0, 0, W, U, TOP, T_EXT, +1, EXT, [win(2.0, 3.4, U, 1.2, 2.3), win(8.0, 9.2, U)])                 # back, upstairs
wall(S, 'y', 0, T_EXT, D - T_EXT, 0, U, T_EXT, +1, EXT, [(1.4, 2.6, G, G + 2.2), win(7.1, 8.3, G)])          # left, ground: back door
wall(S, 'y', 0, T_EXT, D - T_EXT, U, TOP, T_EXT, +1, EXT, [win(1.2, 2.4, U)])                                 # left, upstairs
wall(S, 'y', W, T_EXT, D - T_EXT, 0, U, T_EXT, -1, EXT, [win(1.0, 2.6, G)])                                   # right, ground
wall(S, 'y', W, T_EXT, D - T_EXT, U, TOP, T_EXT, -1, EXT, [win(0.6, 1.8, U)])                                 # right, upstairs
# ground floor interior walls (doorways 1.2 x 2.2)
GH = U - 0.2
wall(S, 'y', 5.0, T_EXT, 4.0, G, GH, T_INT, 0, INT, [(1.4, 2.6, G, G + 2.2)])                    # kitchen | dining
wall(S, 'x', 4.0, T_EXT, W - T_EXT, G, GH, T_INT, 0, INT, [(5.2, 6.4, G, G + 2.2)])             # back rooms | living, hall
wall(S, 'y', 7.0, 4.0, D - T_EXT, G, GH, T_INT, 0, INT, [(7.4, 8.6, G, G + 2.2)])               # living | hall
# porch: full width deck, four columns, railing, steps to the path, flat roof
S.box(-0.2, D, 0, W + 0.2, D + 2.0, G, 'GB_Wood')
for k in range(9):
    S.box(-0.2 + k * 1.3, D + 1.98, 0, -0.2 + k * 1.3 + 0.05, D + 2.0, G - 0.02, 'GB_White')
for xc in (0.0, 3.5, 7.0, 9.95):
    S.box(xc - 0.1, D + 1.75, G, xc + 0.1, D + 1.95, 3.05, 'GB_White')
for (a, b) in ((0.1, 3.4), (3.6, 6.9)):
    S.box(a, D + 1.82, G + 0.85, b, D + 1.88, G + 0.92, 'GB_White'); S.box(a, D + 1.82, G + 0.1, b, D + 1.88, G + 0.16, 'GB_White')
    p = a + 0.15
    while p < b - 0.05:
        S.box(p, D + 1.83, G + 0.16, p + 0.04, D + 1.87, G + 0.85, 'GB_White'); p += 0.15
for x in (-0.1, W + 0.05):
    S.box(x, D, G + 0.85, x + 0.06, D + 1.85, G + 0.92, 'GB_White')
for (y0, y1, z) in ((D + 2.0, D + 2.35, 0.30), (D + 2.35, D + 2.7, 0.15)):
    S.box(7.5, y0, 0, 9.7, y1, z, 'GB_Wood')
S.box(-0.4, D - 0.1, 3.05, W + 0.4, D + 2.25, 3.2, 'GB_RoofTile')
# back door step to the garden
S.box(-0.35, 1.3, 0, 0, 2.7, 0.30, 'GB_Concrete'); S.box(-0.7, 1.3, 0, -0.35, 2.7, 0.15, 'GB_Concrete')
# chimney on the left gable
S.box(-0.7, 3.3, 0, 0, 4.3, TOP, 'GB_Brick')
shell = S.done('_Shell')

# ---------- UPSTAIRS: floor slab with the stair opening, interior walls, secret room walls
UP = Mesh()
for (x0, y0, x1, y1) in ((T_EXT, T_EXT, W - T_EXT, HOLE_Y0), (T_EXT, HOLE_Y0, ST_X0, D - T_EXT), (ST_X0, ST_Y1, W - T_EXT, D - T_EXT)):
    UP.box(x0, y0, U - 0.2, x1, y1, U - 0.02, 'GB_Concrete')
    UP.box(x0, y0, U - 0.02, x1, y1, U, 'GB_Floor')
UP.box(T_EXT, 5.06, U, 3.94, D - T_EXT, U + 0.005, 'GB_Tile')            # bathroom tiles
wall(UP, 'x', 5.0, T_EXT, W - T_EXT, U, TOP, T_INT, 0, INT, [(4.5, 5.7, U, U + 2.2), (6.9, 8.1, U, U + 2.2)])
wall(UP, 'y', 6.0, T_EXT, 5.0, U, TOP, T_INT, 0, INT)
wall(UP, 'y', 4.0, 5.0, D - T_EXT, U, TOP, T_INT, 0, INT, [(6.5, 7.7, U, U + 2.2)])
# secret room behind the main bedroom (hidden door filled by its own object)
wall(UP, 'y', 4.6, T_EXT, 2.6, U, TOP, T_INT, 0, INT)
wall(UP, 'x', 2.6, 4.6, 6.0, U, TOP, T_INT, 0, INT, [(4.7, 5.9, U, TOP)])
# stair flight (open treads with a stringer) and the railing round the opening
for i in range(ST_N):
    y = ST_Y0 + i * ST_T; z = G + (i + 1) * 0.25
    UP.box(ST_X0, y, z - 0.25, ST_X1, y + ST_T, z, 'GB_Wood')
L = math.hypot(ST_N * ST_T, U - G); A = math.atan2(U - G, ST_N * ST_T)
c = P(ST_X0 + 0.03, ST_Y0 + ST_N * ST_T / 2, (G + U) / 2 - 0.1)
UP.raw(c + Vector((-0.03, -L / 2, -0.15)), c + Vector((0.03, L / 2, 0.15)), 'GB_White', Matrix.Rotation(-A, 3, 'X'), c)
c2 = P(ST_X0 + 0.03, ST_Y0 + ST_N * ST_T / 2, (G + U) / 2 + 0.95)
UP.raw(c2 + Vector((-0.025, -L / 2, -0.025)), c2 + Vector((0.025, L / 2, 0.025)), 'GB_Wood', Matrix.Rotation(-A, 3, 'X'), c2)
for i in range(0, ST_N, 3):
    y = ST_Y0 + (i + 0.5) * ST_T; z = G + (i + 1) * 0.25
    UP.box(ST_X0 + 0.01, y - 0.02, z, ST_X0 + 0.05, y + 0.02, z + 0.95, 'GB_White')
UP.box(ST_X0 - 0.06, HOLE_Y0, U + 0.9, ST_X0 - 0.01, ST_Y1, U + 0.95, 'GB_Wood')
UP.box(ST_X0 - 0.06, HOLE_Y0 - 0.06, U + 0.9, ST_X1, HOLE_Y0 - 0.01, U + 0.95, 'GB_Wood')
for k in range(9):
    y = HOLE_Y0 + k * (ST_Y1 - HOLE_Y0) / 8
    UP.box(ST_X0 - 0.05, y, U, ST_X0 - 0.02, y + 0.03, U + 0.9, 'GB_White')
upstairs = UP.done('_Upstairs')

# ---------- ROOF: upstairs ceiling, gable roof, gable ends
R = Mesh()
R.box(T_EXT, T_EXT, TOP - 0.1, W - T_EXT, D - T_EXT, TOP, 'GB_White')     # upstairs ceiling
RIDGE_Y, RIDGE_Z, OV = D / 2, TOP + 2.8, 0.45
R.prism_x(0.0, T_EXT, 0, D, TOP, RIDGE_Y, RIDGE_Z, EXT)
R.prism_x(W - T_EXT, W, 0, D, TOP, RIDGE_Y, RIDGE_Z, EXT)
slope = (RIDGE_Z - TOP) / (D / 2)
for (ye, sign) in ((-OV, +1), (D + OV, -1)):                # back eave, front eave
    ze = TOP - OV * slope + 0.12                          # slab sits on the wall plate
    a = P(-0.4, ye, ze); b = P(W + 0.4, RIDGE_Y, RIDGE_Z + 0.12)
    cc = (a + b) / 2; ln = math.hypot(b.y - a.y, b.z - a.z)
    ang = math.atan2(b.z - a.z, b.y - a.y)
    R.raw(cc + Vector((-(W + 0.8) / 2, -ln / 2, -0.08)), cc + Vector(((W + 0.8) / 2, ln / 2, 0.08)), 'GB_RoofTile', Matrix.Rotation(ang, 3, 'X'), cc)
R.box(-0.4, RIDGE_Y - 0.1, RIDGE_Z - 0.05, W + 0.4, RIDGE_Y + 0.1, RIDGE_Z + 0.12, 'GB_DarkGrey')
R.box(-0.7, 3.3, TOP, 0, 4.3, RIDGE_Z + 0.4, 'GB_Brick')     # chimney stack above the roof
R.box(-0.75, 3.25, RIDGE_Z + 0.4, 0.05, 4.35, RIDGE_Z + 0.55, 'GB_Concrete')
R.done('_Roof')

# ---------- FITTINGS: ground floor
F = Mesh()
def chair(x, y, face, z=G, m='GB_Wood'):
    F.box(x, y, z, x + 0.5, y + 0.5, z + 0.46, m)
    by0, by1 = (y, y + 0.07) if face > 0 else (y + 0.43, y + 0.5)
    F.box(x, by0, z + 0.46, x + 0.5, by1, z + 0.95, m)
def fill(x0, y0, x1, y1, z, hmax, along_x, mats, wmin=0.04, wmax=0.09):
    L = (x1 - x0) if along_x else (y1 - y0); p = 0.03
    while p < L - wmin:
        w = min(random.uniform(wmin, wmax), L - p - 0.02); h = random.uniform(hmax * 0.65, hmax); m = random.choice(mats)
        if along_x: F.box(x0 + p, y0, z, x0 + p + w, y1, z + h, m)
        else: F.box(x0, y0 + p, z, x1, y0 + p + w, z + h, m)
        p += w + 0.01
BOOKS = ['GB_Red', 'GB_PoliceBlue', 'GB_Teal', 'GB_Orange', 'GB_Paper', 'GB_Wood', 'GB_Purple']
# 1 kitchen: base units, worktop, sink, hob, wall cupboards either side of the window
F.box(0.25, 0.25, G, 4.6, 0.85, G + 0.88, 'GB_LightGrey'); F.box(0.25, 0.25, G + 0.88, 4.65, 0.9, G + 0.92, 'GB_Wood')
F.box(2.0, 0.35, G + 0.8, 2.8, 0.75, G + 0.92, 'GB_Chrome'); F.box(3.5, 0.35, G + 0.92, 4.2, 0.8, G + 0.94, 'GB_DarkGrey')
for (a, b) in ((0.25, 1.6), (3.2, 4.6)):
    F.box(a, 0.25, G + 1.5, b, 0.6, G + 2.2, 'GB_LightGrey')
for k in range(4):
    F.box(0.3 + k * 1.08, 0.84, G + 0.1, 1.3 + k * 1.08, 0.86, G + 0.8, 'GB_MidGrey')
# 2 fridge
F.box(0.25, 2.65, G, 0.95, 3.35, G + 1.9, 'GB_White'); F.box(0.95, 2.75, G + 1.0, 0.98, 2.8, G + 1.5, 'GB_Chrome')
# 3 dining table with fruit bowl, 4 chairs
F.box(6.0, 1.3, G + 0.72, 8.6, 2.6, G + 0.77, 'GB_Wood')
for (lx, ly) in ((6.05, 1.35), (8.45, 1.35), (6.05, 2.45), (8.45, 2.45)):
    F.box(lx, ly, G, lx + 0.1, ly + 0.1, G + 0.72, 'GB_Wood')
F.box(7.1, 1.8, G + 0.77, 7.5, 2.1, G + 0.87, 'GB_White'); F.box(7.15, 1.85, G + 0.87, 7.45, 2.05, G + 0.93, 'GB_Orange')
for (x, y, face) in ((6.3, 0.6, +1), (7.7, 0.6, +1), (6.3, 2.8, -1), (7.7, 2.8, -1)):
    chair(x + 0.05, y, face)
# 5 sofa facing the TV, 7 coffee table, rug, lamp
F.box(0.5, 7.7, G, 3.7, 8.7, G + 0.42, 'GB_Fabric'); F.box(0.5, 8.4, G + 0.42, 3.7, 8.7, G + 0.85, 'GB_Fabric')
for x in (0.5, 3.45): F.box(x, 7.7, G + 0.42, x + 0.25, 8.7, G + 0.62, 'GB_Fabric')
for x in (0.8, 1.9, 3.0): F.box(x, 7.75, G + 0.42, x + 0.55, 8.35, G + 0.55, 'GB_Red')
F.box(1.3, 5.9, G + 0.4, 2.9, 6.7, G + 0.45, 'GB_Wood')
for (lx, ly) in ((1.35, 5.95), (2.8, 5.95), (1.35, 6.6), (2.8, 6.6)):
    F.box(lx, ly, G, lx + 0.05, ly + 0.05, G + 0.4, 'GB_Wood')
F.box(1.5, 6.1, G + 0.45, 1.9, 6.4, G + 0.47, 'GB_PoliceBlue'); F.box(2.4, 6.2, G + 0.45, 2.5, 6.3, G + 0.55, 'GB_White')
F.box(0.9, 5.4, G, 3.4, 7.4, G + 0.01, 'GB_Teal')
F.box(4.2, 8.2, G, 4.5, 8.5, G + 1.5, 'GB_DarkGrey'); F.box(4.05, 8.05, G + 1.5, 4.65, 8.65, G + 1.8, 'GB_Paper')
# 6 TV cabinet (the TV on top is loot; console and DVDs inside; the key is in its drawer)
F.box(0.5, 4.3, G, 3.1, 4.9, G + 0.5, 'GB_Wood')
F.box(0.6, 4.88, G + 0.1, 1.7, 4.9, G + 0.4, 'GB_DarkGrey'); F.box(1.9, 4.88, G + 0.1, 3.0, 4.9, G + 0.4, 'GB_MidGrey')
# 8 bookshelf
F.box(6.2, 4.3, G, 6.8, 6.5, G + 2.0, 'GB_Wood')
for k in range(4):
    z = G + 0.1 + k * 0.48
    F.box(6.2, 4.32, z, 6.8, 6.48, z + 0.03, 'GB_Wood')
    fill(6.25, 4.35, 6.6, 6.45, z + 0.03, 0.32, False, BOOKS)
# hall: coat rack and shoe bench by the door
F.box(9.3, 7.5, G, 9.7, 8.6, G + 0.45, 'GB_Wood'); F.box(9.7, 7.6, G + 1.6, 9.75, 8.5, G + 1.7, 'GB_Wood')
fit = F.done('_Fittings')

# ---------- FITTINGS: upstairs
F = Mesh()
# 10 double bed, two bedside tables
F.box(1.6, 0.3, U, 3.8, 2.5, U + 0.45, 'GB_Wood'); F.box(1.65, 0.35, U + 0.45, 3.75, 2.45, U + 0.6, 'GB_White')
F.box(1.65, 0.9, U + 0.6, 3.75, 2.45, U + 0.66, 'GB_PoliceBlue'); F.box(1.6, 0.25, U, 3.8, 0.35, U + 1.1, 'GB_Wood')
for x in (1.85, 2.75): F.box(x, 0.4, U + 0.6, x + 0.75, 0.8, U + 0.72, 'GB_White')
for x in (1.0, 3.9): F.box(x, 0.3, U, x + 0.5, 0.75, U + 0.55, 'GB_Wood')
# 11 wardrobes (the cash tin is hidden on top of the main one)
F.box(0.25, 3.6, U, 2.4, 4.2, U + 2.0, 'GB_Wood'); F.box(1.31, 4.2, U + 0.1, 1.34, 4.22, U + 1.9, 'GB_DarkGrey')
F.box(9.2, 2.3, U, 9.75, 4.1, U + 2.0, 'GB_Wood'); F.box(9.18, 3.18, U + 0.1, 9.2, 3.22, U + 1.9, 'GB_DarkGrey')
# 12 dresser against the landing wall, mirror and perfume (jewelry box is loot); moved left of the plan so the door is clear
F.box(2.8, 4.3, U, 4.1, 4.9, U + 0.85, 'GB_Wood'); F.box(3.0, 4.86, U + 0.85, 3.9, 4.9, U + 1.75, 'GB_Glass')
F.box(3.9, 4.45, U + 0.85, 4.0, 4.55, U + 1.0, 'GB_Purple')
# 13 single bed, 14 desk with lamp and school books, chair
F.box(6.4, 0.3, U, 7.5, 2.4, U + 0.45, 'GB_Wood'); F.box(6.45, 0.35, U + 0.45, 7.45, 2.35, U + 0.6, 'GB_White')
F.box(6.45, 0.9, U + 0.6, 7.45, 2.35, U + 0.66, 'GB_Teal'); F.box(6.6, 0.4, U + 0.6, 7.3, 0.8, U + 0.72, 'GB_White')
# desk moved under the back window: on the plan it blocked the bedroom doorway
F.box(7.7, 0.3, U + 0.72, 9.1, 1.1, U + 0.76, 'GB_Wood')
for (lx, ly) in ((7.75, 0.35), (9.0, 0.35), (7.75, 1.0), (9.0, 1.0)):
    F.box(lx, ly, U, lx + 0.05, ly + 0.05, U + 0.72, 'GB_Wood')
F.box(8.9, 0.4, U + 0.76, 9.0, 0.5, U + 1.2, 'GB_DarkGrey'); F.box(8.8, 0.35, U + 1.2, 9.05, 0.6, U + 1.3, 'GB_Yellow')
F.box(7.8, 0.5, U + 0.76, 8.1, 0.8, U + 0.86, 'GB_Red')
chair(8.15, 1.25, -1, U, 'GB_Seat')
# 15 bath, 16 sink and mirror cabinet, toilet
F.box(0.25, 7.9, U, 2.25, 8.75, U + 0.6, 'GB_White'); F.box(0.35, 8.0, U + 0.45, 2.15, 8.65, U + 0.58, 'GB_Teal')
F.box(2.8, 5.12, U, 3.7, 5.6, U + 0.85, 'GB_White'); F.box(2.95, 5.12, U + 1.2, 3.55, 5.25, U + 1.9, 'GB_Glass')
F.box(0.35, 5.15, U, 0.8, 5.8, U + 0.42, 'GB_White'); F.box(0.35, 5.12, U + 0.42, 0.8, 5.3, U + 0.85, 'GB_White')
# landing: a small table with a plant
F.box(5.0, 8.3, U, 5.8, 8.7, U + 0.8, 'GB_Wood'); F.box(5.2, 8.4, U + 0.8, 5.5, 8.6, U + 1.3, 'GB_Plant')
# 17 wall safe and 18 shelf of photo albums in the secret room
F.box(4.75, 0.25, U, 5.85, 1.1, U + 1.1, 'GB_DarkGrey'); F.box(5.2, 1.1, U + 0.45, 5.4, 1.14, U + 0.65, 'GB_Chrome')
F.box(5.4, 1.25, U, 5.9, 2.25, U + 1.8, 'GB_Wood')
for k in range(3):
    z = U + 0.3 + k * 0.5
    F.box(5.4, 1.27, z, 5.9, 2.23, z + 0.03, 'GB_Wood')
    fill(5.45, 1.3, 5.85, 2.2, z + 0.03, 0.35, False, ['GB_Red', 'GB_PoliceBlue', 'GB_Paper'], 0.05, 0.1)
fit_up = F.done('_FittingsUp')

# ---------- SITE: lot 16 x 26 m with lawn, path, picket fence, shed, trampoline
SI = Mesh()
LX0, LX1, LY_BACK, LY_FRONT = -3.0, 13.0, -7.0, 19.0           # lot edges in plan coordinates
SI.box(LX0, LY_BACK, -0.05, LX1, 17.4, 0.0, 'GB_Grass')
SI.box(LX0, 17.4, -0.05, LX1, LY_FRONT, 0.03, 'GB_Concrete')       # pavement
SI.box(7.9, D + 2.7, 0.0, 9.3, 17.4, 0.02, 'GB_Concrete')         # front path to the porch steps
for x0 in (-0.2, 10.2):
    SI.box(x0 - 0.4 if x0 < 0 else x0, D + 2.15, 0, x0 if x0 < 0 else x0 + 0.4, D + 2.75, 0.7, 'GB_Hedge')
SI.box(0.2, D + 2.15, 0, 6.8, D + 2.6, 0.6, 'GB_Hedge')
def picket_run(axis, at, s0, s1, gaps=()):
    pieces, cur = [], s0
    for a, b in sorted(gaps):
        pieces.append((cur, a)); cur = b
    pieces.append((cur, s1))
    for a, b in pieces:
        if b - a < 0.05: continue
        for z in (0.3, 0.8):
            if axis == 'x': SI.box(a, at - 0.02, z, b, at + 0.02, z + 0.08, 'GB_White')
            else: SI.box(at - 0.02, a, z, at + 0.02, b, z + 0.08, 'GB_White')
        p = a + 0.03
        while p < b - 0.05:
            if axis == 'x': SI.box(p, at + 0.02, 0, p + 0.08, at + 0.05, 1.1, 'GB_White')
            else: SI.box(at + 0.02, p, 0, at + 0.05, p + 0.08, 1.1, 'GB_White')
            p += 0.18
        for q in [a] + [a + k * 2.4 for k in range(1, int((b - a) / 2.4) + 1)] + [b - 0.1]:
            q = min(q, b - 0.1)
            if axis == 'x': SI.box(q, at - 0.05, 0, q + 0.1, at + 0.05, 1.2, 'GB_White')
            else: SI.box(at - 0.05, q, 0, at + 0.05, q + 0.1, 1.2, 'GB_White')
FRONT_GATE = (8.0, 9.2); BACK_GATE = (-2.6, -1.4)
picket_run('x', 17.3, LX0, LX1, [FRONT_GATE])
picket_run('x', LY_BACK + 0.05, LX0, LX1, [BACK_GATE])
picket_run('y', LX0 + 0.05, LY_BACK, 17.3)
picket_run('y', LX1 - 0.05, LY_BACK, 17.3)
# garden shed (back right)
SX0, SY0, SX1, SY1 = 9.6, -6.6, 12.4, -4.4
SI.box(SX0, SY0, 0, SX1, SY1, 0.1, 'GB_Concrete')
SI.box(SX0, SY0, 0.1, SX0 + 0.1, SY1, 2.2, 'GB_Wood'); SI.box(SX1 - 0.1, SY0, 0.1, SX1, SY1, 2.2, 'GB_Wood')
SI.box(SX0, SY0, 0.1, SX1, SY0 + 0.1, 2.4, 'GB_Wood')
SI.box(SX0, SY1 - 0.1, 0.1, 10.4, SY1, 2.2, 'GB_Wood'); SI.box(11.4, SY1 - 0.1, 0.1, SX1, SY1, 2.2, 'GB_Wood')
SI.box(10.4, SY1 - 0.1, 1.9, 11.4, SY1, 2.2, 'GB_Wood')
SI.box(10.42, SY1 - 0.06, 0.1, 11.38, SY1 - 0.02, 1.9, 'GB_DarkGrey')     # shed door (closed)
SI.box(SX0 - 0.2, SY0 - 0.2, 2.3, SX1 + 0.2, SY1 + 0.25, 2.42, 'GB_RoofSlate')
# trampoline
TX, TY = 3.0, -3.6
for k in range(6):
    a = k * math.pi / 3
    lx, ly = TX + 1.6 * math.cos(a), TY + 1.6 * math.sin(a)
    SI.box(lx - 0.04, ly - 0.04, 0, lx + 0.04, ly + 0.04, 0.85, 'GB_DarkGrey')
SI.cyl_z(TX, TY, 0.82, 0.88, 1.75, 'GB_PoliceBlue', 32)
SI.cyl_z(TX, TY, 0.88, 0.9, 1.5, 'GB_DarkGrey', 32)
# mailbox by the front gate
SI.box(9.6, 17.0, 0, 9.68, 17.08, 1.0, 'GB_Wood'); SI.box(9.45, 16.85, 1.0, 9.85, 17.3, 1.25, 'GB_Red')
site = SI.done('_Site')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

for side, (a, b) in (('L', (7.6, 8.6)), ('R', (8.6, 9.6))):        # front glass door (pick lock 5 s)
    hx = (b - 0.2, b - 0.15) if side == 'L' else (a + 0.15, a + 0.2)
    part(f'_DoorFront_{side}', [(a + 0.02, D - 0.14, G, b - 0.02, D - 0.11, G + 2.28, 'GB_Glass'),
                                (a + 0.02, D - 0.16, G, b - 0.02, D - 0.09, G + 0.12, 'GB_White'),
                                (a + 0.02, D - 0.16, G + 2.16, b - 0.02, D - 0.09, G + 2.28, 'GB_White'),
                                (a + 0.02, D - 0.16, G, a + 0.1, D - 0.09, G + 2.28, 'GB_White'),
                                (b - 0.1, D - 0.16, G, b - 0.02, D - 0.09, G + 2.28, 'GB_White'),
                                (hx[0], D - 0.2, G + 0.95, hx[1], D - 0.05, G + 1.05, 'GB_Chrome')])
part('_DoorBack', [(0.08, 1.42, G, 0.18, 2.58, G + 2.18, 'GB_Wood'), (0.02, 2.35, G + 0.95, 0.08, 2.45, G + 1.05, 'GB_Chrome')])
part('_SecretDoor', [(4.72, 2.55, U, 5.88, 2.65, TOP, 'GB_Purple')])
part('_GateFront', [(FRONT_GATE[0] + 0.03, 17.31, 0.05, FRONT_GATE[1] - 0.03, 17.35, 1.05, 'GB_White')])
part('_GateBack', [(BACK_GATE[0] + 0.03, LY_BACK + 0.06, 0.05, BACK_GATE[1] - 0.03, LY_BACK + 0.1, 1.05, 'GB_White')])
# loot (2 bags in all): TV, jewelry box, laptop, cash tin
part('_Loot_TV', [(1.15, 4.45, G + 0.5, 2.45, 4.6, G + 0.55, 'GB_DarkGrey'), (1.72, 4.5, G + 0.55, 1.88, 4.56, G + 0.7, 'GB_DarkGrey'),
                  (1.0, 4.5, G + 0.7, 2.6, 4.58, G + 1.6, 'GB_Screen'), (1.0, 4.48, G + 0.7, 2.6, 4.5, G + 0.74, 'GB_Loot')])
part('_Loot_JewelryBox', [(3.28, 4.45, U + 0.85, 3.62, 4.7, U + 0.98, 'GB_Red'), (3.3, 4.47, U + 0.98, 3.6, 4.68, U + 1.0, 'GB_Loot')])
part('_Loot_Laptop', [(8.25, 0.45, U + 0.76, 8.65, 0.73, U + 0.78, 'GB_MidGrey'), (8.25, 0.45, U + 0.78, 8.65, 0.47, U + 1.02, 'GB_Screen')])
part('_Loot_CashTin', [(1.1, 3.75, U + 2.0, 1.5, 4.05, U + 2.15, 'GB_Loot')])
part('_SecretLoot', [(4.8, 1.65, U, 5.1, 1.95, U + 0.35, 'GB_DarkGrey'), (4.85, 1.7, U + 0.35, 5.05, 1.9, U + 0.37, 'GB_Loot')])
part('_SecurityBox', [(-0.25, 6.1, 1.2, 0, 6.9, 2.0, 'GB_Orange'), (-0.28, 6.3, 1.5, -0.25, 6.7, 1.7, 'GB_DarkGrey'),
                      (-0.08, 6.43, 2.0, 0, 6.57, TOP, 'GB_DarkGrey')])

# cameras on wall arms (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 4.35, 45, G + 2.4), (9.65, 8.65, 225, G + 2.4), (4.65, 0.35, 135, G + 2.4), (9.65, 8.65, 225, U + 2.4)]
for i, (x, y, ang, z) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, z)
    rz = Matrix.Rotation(math.radians(-ang), 3, 'Z')
    m.raw(pos + Vector((-0.4, -0.025, -0.025)), pos + Vector((0.0, 0.025, 0.025)), 'GB_DarkGrey', rz, pos)
    rot = rz @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.04, -0.06, -0.06)), pos + Vector((0.22, 0.06, 0.06)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.22, -0.04, -0.04)), pos + Vector((0.24, 0.04, 0.04)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_Loot_TV', 1.8, 4.6, G + 1.2, 'SPHERE', 0.25)
empty('_MRK_Loot_JewelryBox', 3.45, 4.58, U + 1.0, 'SPHERE', 0.2)
empty('_MRK_Loot_Laptop', 8.45, 0.6, U + 0.9, 'SPHERE', 0.2)
empty('_MRK_Loot_CashTin', 1.3, 3.9, U + 2.1, 'SPHERE', 0.2)
empty('_MRK_SecretLoot', 4.95, 1.8, U + 0.4, 'SPHERE', 0.2)
empty('_MRK_Key', 2.9, 4.6, G + 0.3, 'ARROWS', 0.2)               # in the TV cabinet drawer
empty('_MRK_PickLock', 8.6, D + 0.6, G + 1.0, 'SINGLE_ARROW', 0.6)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'upstairs', len(upstairs.data.polygons),
      'fittings', len(fit.data.polygons), 'fittings up', len(fit_up.data.polygons), 'site', len(site.data.polygons))
