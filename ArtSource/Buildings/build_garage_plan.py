# Builds BLD_Garage_Plan in the open Blender file, from the canvas floor plan (24 x 18 m, one floor):
# "Flip & Paint" chop-and-spray garage: workshop with car lift, spray booth, office. Sawtooth roof to 6.0 m (README).
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front y = 18).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_Garage_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_Garage_Plan'
ROOT_AT = Vector((575.0, -40.0, 0.0))
W, D = 24.0, 18.0
H_WALL, H_TOP = 4.5, 6.0           # eaves and sawtooth peaks
T_EXT, T_INT = 0.25, 0.12
ROLL = (4.0, 11.0, 3.8)            # roll-up door x0, x1, height
random.seed(29)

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
    def cyl(self, x, y, z, r, depth, axis, m, seg=16):
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=depth)
        if axis == 'x':
            bmesh.ops.rotate(self.bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.radians(90), 3, 'Y'), verts=res['verts'])
        elif axis == 'y':
            bmesh.ops.rotate(self.bm, cent=Vector((0, 0, 0)), matrix=Matrix.Rotation(math.radians(90), 3, 'X'), verts=res['verts'])
        bmesh.ops.translate(self.bm, vec=P(x, y, z), verts=res['verts'])
        self._mat(res['verts'], m)
    def prism_x(self, pts, x0, x1, m):
        """Extrude a polygon given in plan (y, z) points along x from x0 to x1."""
        a = [self.bm.verts.new(P(x0, y, z)) for (y, z) in pts]
        b = [self.bm.verts.new(P(x1, y, z)) for (y, z) in pts]
        faces = [self.bm.faces.new(a), self.bm.faces.new(list(reversed(b)))]
        n = len(pts)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new([a[i], a[j], b[j], b[i]]))
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        idx = self.mi(m)
        for f in faces: f.material_index = idx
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

def wall(M, axis, at, s0, s1, gaps, t, m, h=H_WALL, side=0):
    """gaps: (a, b, bottom, top); a gap with bottom > 0 is a window and gets glass and mullions."""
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
            n = max(1, int((b - a) / 1.2))
            for k in range(n + 1):
                p = a + k * (b - a) / n
                if axis == 'x': M.box(p - 0.03, mid0 - 0.02, bot, p + 0.03, mid1 + 0.02, top, 'GB_DarkGrey')
                else: M.box(mid0 - 0.02, p - 0.03, bot, mid1 + 0.02, p + 0.03, top, 'GB_DarkGrey')
        cur = b
    seg(cur, s1, 0, h)

def car(M, x0, y0, body, glass, wheels=True, length=4.5, width=2.0):
    """A greybox car lying along y (nose towards -y) with its back-left corner at (x0, y0)."""
    x1, y1 = x0 + width, y0 + length
    M.box(x0, y0, 0.3, x1, y1, 0.85, body)
    M.box(x0 + 0.1, y0 + 1.3, 0.85, x1 - 0.1, y1 - 0.9, 1.4, glass)
    M.box(x0 + 0.12, y0 + 1.4, 1.4, x1 - 0.12, y1 - 1.0, 1.45, body)
    if wheels:
        for y in (y0 + 0.85, y1 - 0.85):
            M.cyl(x0 + 0.1, y, 0.33, 0.33, 0.24, 'x', 'GB_DarkGrey'); M.cyl(x1 - 0.1, y, 0.33, 0.33, 0.24, 'x', 'GB_DarkGrey')
    M.box(x0 + 0.2, y0 - 0.02, 0.55, x0 + 0.55, y0, 0.7, 'GB_White'); M.box(x1 - 0.55, y0 - 0.02, 0.55, x1 - 0.2, y0, 0.7, 'GB_White')
    M.box(x0 + 0.2, y1, 0.6, x0 + 0.5, y1 + 0.02, 0.72, 'GB_Red'); M.box(x1 - 0.5, y1, 0.6, x1 - 0.2, y1 + 0.02, 0.72, 'GB_Red')

# ---------- SHELL
S = Mesh()
S.box(0, 0, -0.1, 15, D, 0, 'GB_Concrete')                     # workshop
S.box(15, 0, -0.1, W, 10, 0, 'GB_LightGrey')                   # spray booth
S.box(15, 10, -0.1, W, D, 0, 'GB_Tile')                        # office
S.box(-3, D, -0.15, W + 3, D + 5, 0.0, 'GB_Asphalt')           # forecourt
S.box(-3, -3, -0.15, 0, D, 0.03, 'GB_Concrete')                # side alley (security box)
S.box(W, -3, -0.15, W + 3, D, 0.03, 'GB_Concrete')
S.box(0, -3, -0.15, W, 0, -0.02, 'GB_Concrete')
for (x, y, r) in ((6.2, 6.5, 0.6), (9.6, 13.2, 0.4), (3.1, 11.0, 0.3)):   # oil stains
    S.box(x - r, y - r * 0.7, 0.0, x + r, y + r * 0.7, 0.006, 'GB_DarkGrey')
EXT = 'GB_WallD'
wall(S, 'x', D, 0, W, [(ROLL[0], ROLL[1], 0, ROLL[2]), (0.8, 3.2, 2.9, 3.9), (12.0, 14.4, 2.9, 3.9), (16.0, 21.0, 1.2, 2.6), (21.4, 23.6, 0, 2.4)], T_EXT, EXT, side=-1)   # front
wall(S, 'x', 0, 0, W, [(4.0, 8.4, 3.0, 4.1)], T_EXT, EXT, side=+1)                                   # back
wall(S, 'y', 0, 0, D, [(1.0, 3.6, 3.0, 4.1), (9.0, 12.0, 3.0, 4.1)], T_EXT, EXT, side=+1)           # left
wall(S, 'y', W, 0, D, [(12.3, 16.3, 1.0, 2.4)], T_EXT, EXT, side=-1)                                 # right (office window)
# sawtooth gable ends on the side walls: 4 teeth, high edge at the back of each tooth
TEETH = [(k * 4.5, k * 4.5 + 4.5) for k in range(4)]
for (y0, y1) in TEETH:
    for x0 in (0.0, W - T_EXT):
        S.prism_x([(y0, H_WALL), (y0, H_TOP), (y1, H_WALL)], x0, x0 + T_EXT, EXT)
S.box(ROLL[0] - 0.25, D - T_EXT - 0.05, 0, ROLL[0], D + 0.05, ROLL[2] + 0.25, 'GB_Yellow')
S.box(ROLL[1], D - T_EXT - 0.05, 0, ROLL[1] + 0.25, D + 0.05, ROLL[2] + 0.25, 'GB_Yellow')
S.box(ROLL[0], D - T_EXT - 0.5, ROLL[2], ROLL[1], D - T_EXT, ROLL[2] + 0.45, 'GB_DarkGrey')   # roller drum housing inside
S.box(ROLL[0], D, 3.95, ROLL[1], D + 0.1, 4.45, 'GB_White')                                  # sign board
# interior walls
INT = 'GB_Interior'
wall(S, 'y', 15.0, T_EXT, D - T_EXT, [(2.0, 8.0, 0, 3.8), (13.0, 14.2, 0, 2.2)], T_INT, INT)       # workshop | booth + office
wall(S, 'x', 10.0, 15.0, W - T_EXT, [], T_INT, INT)                                               # booth | office
S.box(14.9, 2.0, 3.8, 15.1, 8.0, 4.25, 'GB_DarkGrey')                                            # booth opening header / curtain rail
# secret room behind the paint cupboards (hidden door filled by its own object)
wall(S, 'y', 21.6, 7.0, 10.0, [(7.3, 8.5, 0, H_WALL)], T_INT, INT)
wall(S, 'x', 7.0, 21.6, W - T_EXT, [], T_INT, INT)
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'FLIP & PAINT'; txt.size = 0.42; txt.extrude = 0.02; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P((ROLL[0] + ROLL[1]) / 2, D + 0.12, 4.2); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_Red')); to.parent = root; col.objects.link(to)

# ---------- ROOF: sawtooth slabs with north-light glazing, booth ceiling with extractor
R = Mesh()
for (y0, y1) in TEETH:
    R.prism_x([(y0 - 0.1, H_TOP), (y1, H_WALL), (y1, H_WALL + 0.15), (y0 - 0.1, H_TOP + 0.15)], -0.15, W + 0.15, 'GB_Roof')
    R.box(0.0, y0 - 0.03, H_WALL, W, y0 + 0.03, H_TOP, 'GB_Glass')
    for k in range(13):
        x = k * W / 12
        R.box(max(0, x - 0.04), y0 - 0.05, H_WALL, min(W, x + 0.04), y0 + 0.05, H_TOP, 'GB_DarkGrey')
R.box(15.0, T_EXT, 3.9, W - T_EXT, 10.0, 4.0, 'GB_White')                                         # booth ceiling
for (x, y) in ((17.0, 2.0), (20.5, 2.0), (17.0, 6.5), (20.5, 6.5)):
    R.box(x, y, 3.8, x + 1.8, y + 0.6, 3.9, 'GB_White')                                          # filter panels
R.box(18.5, 4.0, 4.0, 19.5, 5.0, H_TOP + 0.9, 'GB_MidGrey')                                       # booth exhaust stack
R.cyl(19.0, 4.5, H_TOP + 1.0, 0.45, 0.2, 'z', 'GB_DarkGrey')
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
def clutter(x0, y0, x1, y1, z, hmax, mats, n):
    for _ in range(n):
        w, d = random.uniform(0.15, 0.45), random.uniform(0.15, 0.4)
        x = random.uniform(x0, x1 - w); y = random.uniform(y0, y1 - d)
        F.box(x, y, z, x + w, y + d, z + random.uniform(0.05, hmax), random.choice(mats))

# 1 four-post car lift with a half-chopped car on it (doors, bonnet, front wheels gone)
LZ = 1.4
for (px, py) in ((5.0, 3.0), (7.75, 3.0), (5.0, 8.75), (7.75, 8.75)):
    F.box(px, py, 0, px + 0.25, py + 0.25, 3.0, 'GB_Yellow')
for y in (3.0, 8.75):
    F.box(5.0, y, LZ - 0.15, 8.0, y + 0.25, LZ, 'GB_Yellow')
for x in (5.3, 7.1):
    F.box(x, 3.25, LZ - 0.1, x + 0.6, 8.75, LZ, 'GB_DarkGrey')
F.box(5.0, 3.0, 2.95, 8.0, 3.25, 3.05, 'GB_Yellow'); F.box(5.0, 8.75, 2.95, 8.0, 9.0, 3.05, 'GB_Yellow')
cm = 'GB_PoliceBlue'
F.box(5.5, 4.0, LZ + 0.25, 7.5, 8.2, LZ + 0.5, cm)                           # floor pan
F.box(5.5, 6.3, LZ + 0.5, 7.5, 8.2, LZ + 0.85, cm)                           # rear body
F.box(5.6, 5.3, LZ + 0.85, 7.4, 7.4, LZ + 0.9, cm)                           # roof gone, just the rails
for x in (5.6, 7.3):
    F.box(x, 5.3, LZ + 0.5, x + 0.1, 5.4, LZ + 0.9, cm); F.box(x, 7.3, LZ + 0.85, x + 0.1, 7.4, LZ + 0.9, cm)
for y in (7.35,):
    F.cyl(5.6, y, LZ + 0.33, 0.33, 0.24, 'x', 'GB_DarkGrey'); F.cyl(7.4, y, LZ + 0.33, 0.33, 0.24, 'x', 'GB_DarkGrey')
F.box(6.0, 4.1, LZ + 0.5, 7.0, 4.9, LZ + 0.9, 'GB_DarkGrey')                 # engine block
# stripped parts on the floor next to the lift
F.box(3.4, 3.5, 0, 4.4, 4.9, 0.1, cm); F.box(3.45, 5.1, 0, 4.45, 6.5, 0.1, cm)    # doors
F.box(8.6, 4.0, 0, 10.0, 5.6, 0.06, cm)                                          # bonnet
for k in range(2): F.cyl(9.3, 6.4 + k * 0.75, 0.12 + k * 0.0, 0.33, 0.24, 'z', 'GB_DarkGrey')
# 2 car in the spray booth: masked windows, fresh paint
car(F, 18.5, 2.5, 'GB_WallG', 'GB_Paper')
# booth light bars and floor grate
for (y0, y1) in ((T_EXT, T_EXT + 0.06), (10.0 - T_INT / 2 - 0.06, 10.0 - T_INT / 2)):
    for k in range(3):
        F.box(16.2 + k * 2.2, y0, 0.8, 17.8 + k * 2.2, y1, 3.0, 'GB_White')
F.box(15.3, 1.0, 0.6, 15.4, 9.0, 0.7, 'GB_White'); F.box(23.75, 0.5, 3.4, 23.8, 9.5, 3.6, 'GB_White')
F.box(16.5, 1.5, 0.0, 22.5, 8.5, 0.01, 'GB_DarkGrey')
# 3 tool chests (red roller cabinets): spanners, sockets, angle grinder, torch
for (x0, y0, x1, y1) in ((0.3, 0.3, 1.7, 0.9), (1.9, 0.3, 3.4, 0.9), (0.3, 4.0, 0.9, 5.5)):
    F.box(x0, y0, 0.1, x1, y1, 1.05, 'GB_Red'); F.box(x0, y0, 1.05, x1, y1, 1.1, 'GB_DarkGrey')
    for k in range(5):
        z = 0.2 + k * 0.17
        if y1 - y0 < 1.0 and x1 - x0 > 1.0: F.box(x0 + 0.1, y1, z + 0.1, x1 - 0.1, y1 + 0.02, z + 0.13, 'GB_Chrome')
        else: F.box(x1, y0 + 0.1, z + 0.1, x1 + 0.02, y1 - 0.1, z + 0.13, 'GB_Chrome')
clutter(0.4, 0.35, 3.3, 0.85, 1.1, 0.12, ['GB_DarkGrey', 'GB_Yellow', 'GB_Chrome'], 6)
# 4 parts shelves (open frames): wheels, bumpers, headlights, number plates, batteries
def parts_shelf(x0, y0, x1, y1):
    along_y = (y1 - y0) > (x1 - x0)
    L = (y1 - y0) if along_y else (x1 - x0)
    for k in range(3):
        s = k * (L - 0.06) / 2
        for o in (0.0, (x1 - x0 if along_y else y1 - y0) - 0.06):
            if along_y: F.box(x0 + o, y0 + s, 0, x0 + o + 0.06, y0 + s + 0.06, 2.4, 'GB_MidGrey')
            else: F.box(x0 + s, y0 + o, 0, x0 + s + 0.06, y0 + o + 0.06, 2.4, 'GB_MidGrey')
    for z in (0.1, 0.9, 1.7, 2.37):
        F.box(x0, y0, z, x1, y1, z + 0.03, 'GB_MidGrey')
    for z in (0.13, 0.93, 1.73):
        p = 0.1
        while p < L - 0.5:
            kind = random.choice(['wheel', 'bumper', 'light', 'plate', 'battery'])
            if kind == 'wheel':
                c = p + 0.33
                if along_y: F.cyl((x0 + x1) / 2, y0 + c, z + 0.33, 0.32, 0.22, 'x', 'GB_DarkGrey')
                else: F.cyl(x0 + c, (y0 + y1) / 2, z + 0.33, 0.32, 0.22, 'y', 'GB_DarkGrey')
                p += 0.75; continue
            w, h, mm = {'bumper': (1.4, 0.3, random.choice(['GB_Red', 'GB_PoliceBlue', 'GB_White'])), 'light': (0.4, 0.2, 'GB_Chrome'),
                        'plate': (0.5, 0.12, 'GB_Yellow'), 'battery': (0.3, 0.22, 'GB_DarkGrey')}[kind]
            w = min(w, L - p - 0.1)
            if along_y: F.box(x0 + 0.08, y0 + p, z, x1 - 0.08, y0 + p + w, z + h, mm)
            else: F.box(x0 + p, y0 + 0.08, z, x0 + p + w, y1 - 0.08, z + h, mm)
            p += w + 0.1
parts_shelf(0.3, 8.0, 0.8, 12.0)
parts_shelf(0.3, 13.0, 0.8, 17.0)
parts_shelf(9.0, 0.3, 14.0, 0.8)
# 5 tyre rack with stacked tyres
for y in (4.0, 7.95):
    F.box(12.6, y, 0, 13.4, y + 0.05, 2.2, 'GB_MidGrey')
for z in (0.3, 1.3):
    F.box(12.6, 4.0, z - 0.05, 13.4, 8.0, z, 'GB_MidGrey')
    for k in range(6):
        F.cyl(13.0, 4.35 + k * 0.65, z + 0.33, 0.33, 0.22, 'y', 'GB_DarkGrey')
# 6 compressor with air hose and paint gun
F.cyl(14.0, 16.0, 0.45, 0.35, 0.9, 'x', 'GB_Red')
F.box(13.6, 15.6, 0, 14.4, 16.4, 0.12, 'GB_DarkGrey'); F.box(13.8, 15.8, 0.8, 14.2, 16.2, 1.1, 'GB_DarkGrey')
F.cyl(13.4, 16.0, 0.6, 0.18, 0.06, 'x', 'GB_Yellow')
# 7 paint cupboards: tins in every colour, masks, tape (open shelving)
for (y0, y1) in ((0.3, 3.3), (4.0, 7.0)):
    F.box(23.2, y0, 0, W - T_EXT, y0 + 0.05, 2.1, 'GB_MidGrey'); F.box(23.2, y1 - 0.05, 0, W - T_EXT, y1, 2.1, 'GB_MidGrey')
    for z in (0.05, 0.55, 1.05, 1.55, 2.05):
        F.box(23.2, y0, z, W - T_EXT, y1, z + 0.03, 'GB_MidGrey')
        if z < 2.0:
            for k in range(int((y1 - y0 - 0.2) / 0.25)):
                F.cyl(23.5, y0 + 0.2 + k * 0.25, z + 0.15, 0.1, 0.24, 'z', random.choice(['GB_Red', 'GB_PoliceBlue', 'GB_Yellow', 'GB_Teal', 'GB_White', 'GB_Orange', 'GB_Purple', 'GB_DarkGrey']), 10)
# 8 office counter: price board, keys on hooks, cash register
F.box(16.0, 15.0, 0, 21.0, 15.8, 1.0, 'GB_Wood'); F.box(15.95, 14.95, 1.0, 21.05, 15.85, 1.05, 'GB_LightGrey')
F.box(17.0, 15.3, 1.05, 17.4, 15.7, 1.3, 'GB_DarkGrey'); F.box(17.0, 15.25, 1.3, 17.4, 15.35, 1.45, 'GB_Screen')
F.box(20.0, 15.72, 1.05, 20.8, 15.8, 1.9, 'GB_Wood')                                   # key hook board
for k in range(4): F.box(20.08 + k * 0.18, 15.68, 1.5, 20.14 + k * 0.18, 15.72, 1.65, 'GB_Chrome')
F.box(15.0 + T_INT / 2, 11.5, 1.2, 15.0 + T_INT / 2 + 0.04, 14.5, 2.4, 'GB_White')      # price board (wall facing the office)
for k in range(5): F.box(15.0 + T_INT / 2 + 0.04, 11.7 + k * 0.55, 1.4, 15.0 + T_INT / 2 + 0.05, 12.1 + k * 0.55, 2.2, 'GB_Red' if k % 2 else 'GB_DarkGrey')
F.box(16.3, 16.2, 0, 16.8, 16.7, 0.5, 'GB_Seat')                                          # stool behind the counter
# 9 desk with logbook, phone, calendar
F.box(21.0, 11.0, 0.72, 23.5, 12.0, 0.76, 'GB_Wood')
for (lx, ly) in ((21.05, 11.05), (23.4, 11.05), (21.05, 11.9), (23.4, 11.9)):
    F.box(lx, ly, 0, lx + 0.05, ly + 0.05, 0.72, 'GB_Wood')
F.box(21.3, 11.3, 0.76, 21.8, 11.7, 0.8, 'GB_PoliceBlue'); F.box(22.8, 11.3, 0.76, 23.1, 11.6, 0.85, 'GB_DarkGrey')
F.box(21.5, 10.0 + T_INT / 2, 1.3, 22.3, 10.0 + T_INT / 2 + 0.03, 2.0, 'GB_Paper')     # calendar
F.box(22.0, 12.2, 0, 22.5, 12.7, 0.46, 'GB_DarkGrey'); F.box(22.0, 12.62, 0.46, 22.5, 12.7, 0.95, 'GB_DarkGrey')
# 10 waiting chairs
for x in (16.05, 16.85):
    F.box(x, 11.05, 0, x + 0.5, 11.55, 0.46, 'GB_Seat'); F.box(x, 11.05, 0.46, x + 0.5, 11.13, 0.95, 'GB_Seat')
F.box(17.7, 11.1, 0, 18.3, 11.6, 0.45, 'GB_Wood'); F.box(17.8, 11.2, 0.45, 18.2, 11.5, 0.5, 'GB_Paper')
# ceiling lights
for (x, y) in ((3, 6), (10, 6), (3, 14), (10, 14), (19, 13)):
    F.box(x, y, H_WALL - 0.7, x + 1.5, y + 0.2, H_WALL - 0.6, 'GB_White'); F.box(x + 0.7, y + 0.08, H_WALL - 0.6, x + 0.74, y + 0.12, H_WALL, 'GB_DarkGrey')
# 11 safe and 12 crate (rare rims, spare plates) in the secret room
F.box(23.0, 7.2, 0, 23.75, 8.0, 0.9, 'GB_DarkGrey'); F.box(22.95, 7.45, 0.35, 23.0, 7.75, 0.6, 'GB_Chrome')
F.box(22.0, 9.0, 0, 22.9, 9.8, 0.6, 'GB_Wood')
for k in range(2): F.cyl(22.45, 9.4, 0.62 + k * 0.08, 0.3, 0.07, 'z', 'GB_Chrome')
F.box(22.1, 9.05, 0.76, 22.6, 9.2, 0.78, 'GB_Yellow')
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

slats = []
z = 0.0
while z < ROLL[2] - 0.01:
    slats.append((ROLL[0], D - 0.2, z, ROLL[1], D - 0.12, min(z + 0.14, ROLL[2]), 'GB_LightGrey'))
    slats.append((ROLL[0], D - 0.22, z + 0.135, ROLL[1], D - 0.1, min(z + 0.15, ROLL[2]), 'GB_MidGrey'))
    z += 0.15
part('_DoorRollUp', slats)
part('_DoorOffice', [(21.42, D - 0.15, 0, 23.58, D - 0.1, 2.38, 'GB_Glass'),
                     (21.42, D - 0.18, 0, 21.52, D - 0.07, 2.38, 'GB_DarkGrey'), (23.48, D - 0.18, 0, 23.58, D - 0.07, 2.38, 'GB_DarkGrey'),
                     (21.42, D - 0.18, 2.28, 23.58, D - 0.07, 2.38, 'GB_DarkGrey'), (21.42, D - 0.18, 0, 23.58, D - 0.07, 0.12, 'GB_DarkGrey'),
                     (22.45, D - 0.25, 0.9, 22.55, D - 0.02, 1.5, 'GB_Chrome')])
strips = []                                                            # clear strip curtain over the booth opening
y = 2.02
while y < 7.98:
    strips.append((14.97, y, 0.02, 15.03, min(y + 0.28, 7.98), 3.8, 'GB_Glass')); y += 0.25
part('_BoothCurtain', strips)
part('_SecretDoor', [(21.55, 7.32, 0, 21.65, 8.48, H_WALL, 'GB_Purple')])
part('_SecretLoot', [(23.15, 9.05, 0, 23.65, 9.55, 0.4, 'GB_DarkGrey'), (23.2, 9.1, 0.4, 23.6, 9.5, 0.43, 'GB_Cash')])
part('_SecurityBox', [(-0.25, 8.6, 1.0, 0, 9.4, 1.8, 'GB_Orange'), (-0.28, 8.8, 1.3, -0.25, 9.2, 1.5, 'GB_DarkGrey'),
                      (-0.08, 8.93, 1.8, 0, 9.07, H_WALL, 'GB_DarkGrey')])

# cameras on brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(3.75, 0.35, 60), (0.35, 17.65, -45), (14.65, 17.65, 225), (15.35, 0.35, 45), (23.65, 17.65, 225)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, 3.4)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, H_WALL - 3.4)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_ChopStore', 6.5, 12.5, 0.0, 'CUBE', 1.0)
empty('_MRK_Respray', 19.5, 7.6, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_GarageMenu', 18.5, 14.4, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Mechanic', 18.5, 16.4, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Key', 20.4, 15.7, 1.55, 'ARROWS', 0.2)                 # on the key hooks behind the counter
empty('_MRK_SecretLoot', 23.4, 9.3, 0.5, 'SPHERE', 0.25)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
