# Builds BLD_Safehouse_Plan in the open Blender file, from the canvas floor plan (30 x 20 m, one floor):
# the robbers' safehouse in an old boat-repair shed at the Docks (robber spawn).
# Plan coordinates: origin = back-left corner, x to the right, y towards the street (front y = 20).
# Blender: root empty at the footprint centre on the ground, front facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_Safehouse_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_Safehouse_Plan'
ROOT_AT = Vector((535.0, -40.0, 0.0))
W, D = 30.0, 20.0
H_WALL, PARAPET = 5.0, 0.5
T_EXT, T_INT = 0.25, 0.12
ROLL = (5.0, 13.0, 4.2)            # roll-up door x0, x1, height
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
        bmesh.ops.translate(self.bm, vec=P(x, y, z), verts=res['verts'])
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

# ---------- SHELL
S = Mesh()
S.box(0, 0, -0.1, 18, D, 0, 'GB_Concrete')                     # workshop slab
S.box(18, 0, -0.1, W, D, 0, 'GB_Floor')                        # living side
S.box(18, 11, 0, 24, D, 0.01, 'GB_Tile')                       # kitchen tiles
S.box(-3, D, -0.15, W + 3, D + 4, 0.0, 'GB_Asphalt')           # forecourt in front of the roll-up door
S.box(-3, -3, -0.15, 0, D, -0.02, 'GB_Concrete')               # yard on the left
S.box(W, -3, -0.15, W + 3, D, 0.03, 'GB_Concrete')             # pavement by the side door
S.box(0, -3, -0.15, W, 0, -0.02, 'GB_Concrete')                # back strip
for (x, y, r) in ((4.2, 8.5, 0.5), (10.1, 7.4, 0.4), (9.4, 9.6, 0.3)):   # oil stains in the car bay
    S.box(x - r, y - r * 0.7, 0.0, x + r, y + r * 0.7, 0.006, 'GB_DarkGrey')
EXT = 'GB_Brick'
HT = H_WALL + PARAPET
wall(S, 'x', D, 0, W, [(ROLL[0], ROLL[1], 0, ROLL[2]), (14.5, 16.8, 2.8, 4.0), (19.0, 23.0, 1.2, 2.2), (24.6, 27.0, 1.2, 2.2)], T_EXT, EXT, HT, side=-1)   # front
wall(S, 'x', 0, 0, W, [(2.0, 5.0, 2.8, 4.0), (6.5, 11.0, 2.8, 4.0), (25.3, 28.3, 1.2, 2.3)], T_EXT, EXT, HT, side=+1)   # back
wall(S, 'y', 0, 0, D, [(7.0, 10.5, 2.8, 4.0), (15.0, 18.5, 2.8, 4.0)], T_EXT, EXT, HT, side=+1)                      # left
wall(S, 'y', W, 0, D, [(3.6, 5.4, 0, 2.4), (12.0, 15.0, 1.4, 2.3)], T_EXT, EXT, HT, side=-1)                         # right: side door
S.box(ROLL[0] - 0.3, D - T_EXT - 0.05, 0, ROLL[0], D + 0.05, ROLL[2] + 0.3, 'GB_Yellow')    # hazard-striped jambs
S.box(ROLL[1], D - T_EXT - 0.05, 0, ROLL[1] + 0.3, D + 0.05, ROLL[2] + 0.3, 'GB_Yellow')
S.box(ROLL[0] - 0.3, D - T_EXT - 0.05, ROLL[2], ROLL[1] + 0.3, D + 0.05, ROLL[2] + 0.3, 'GB_DarkGrey')
S.box(ROLL[0], D - T_EXT - 0.5, ROLL[2] + 0.05, ROLL[1], D - T_EXT, ROLL[2] + 0.55, 'GB_DarkGrey')   # roller drum housing inside
# interior walls (doorways 1.2-1.4 m x 2.2 m)
INT = 'GB_Interior'
wall(S, 'y', 18.0, T_EXT, D - T_EXT, [(6.0, 7.4, 0, 2.2)], T_INT, INT)                 # workshop | living side
wall(S, 'x', 11.0, 18.0, W - T_EXT, [(20.0, 21.2, 0, 2.2), (26.4, 27.6, 0, 2.2)], T_INT, INT)
wall(S, 'y', 24.0, 11.0, D - T_EXT, [], T_INT, INT)                                    # kitchen | bunks
# secret room behind the bunks (hidden door filled by its own object)
wall(S, 'y', 27.4, 16.6, D - T_EXT, [(17.3, 18.5, 0, H_WALL)], T_INT, INT)
wall(S, 'x', 16.6, 27.4, W - T_EXT, [], T_INT, INT)
shell = S.done('_Shell')

# faded old sign from the boat-repair days
S2 = Mesh()
S2.box(14.3, D, 4.25, 29.0, D + 0.08, 5.15, 'GB_WallG')
S2.done('_SignBoard')
txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'GULLWING BOAT REPAIR'; txt.size = 0.6; txt.extrude = 0.02; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
to.location = P(21.65, D + 0.1, 4.7); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_MidGrey')); to.parent = root; col.objects.link(to)

# ---------- ROOF (flat, parapet in the shell) with roof hatch and skylights over the workshop
R = Mesh()
R.box(0, 0, H_WALL, W, D, H_WALL + 0.25, 'GB_Roof')
for x in (3.0, 9.0):
    R.box(x, 4.0, H_WALL + 0.25, x + 3.0, 15.0, H_WALL + 0.45, 'GB_Glass')
R.box(19.5, 2.0, H_WALL + 0.25, 20.5, 3.0, H_WALL + 0.6, 'GB_DarkGrey')       # roof hatch over the crew room
R.box(25.0, 7.0, H_WALL + 0.25, 27.5, 9.0, H_WALL + 1.2, 'GB_MidGrey')        # extractor
R.done('_Roof')

# ---------- FITTINGS
F = Mesh()
def clutter(x0, y0, x1, y1, z, hmax, mats, n):
    for _ in range(n):
        w, d = random.uniform(0.15, 0.45), random.uniform(0.15, 0.4)
        x = random.uniform(x0, x1 - w); y = random.uniform(y0, y1 - d)
        F.box(x, y, z, x + w, y + d, z + random.uniform(0.05, hmax), random.choice(mats))

# 1 car bay: two painted bays, jack stands
for x in (3.5, 9.0):
    for (a, b) in ((x - 0.4, x - 0.3), (x + 2.3, x + 2.4)):
        F.box(a, 5.5, 0, b, 11.0, 0.01, 'GB_Yellow')
for (x, y) in ((7.3, 5.6), (7.3, 6.4)):
    F.box(x, y, 0, x + 0.35, y + 0.35, 0.05, 'GB_Red'); F.box(x + 0.13, y + 0.13, 0.05, x + 0.22, y + 0.22, 0.45, 'GB_Red')
F.box(6.2, 11.4, 0, 7.6, 11.9, 0.2, 'GB_Red'); F.box(7.5, 11.55, 0.2, 7.55, 11.75, 1.0, 'GB_Red')    # trolley jack
# 2 workbenches: vice, drill, ropes, duct tape, radio
for x in (0.3, 11.8):
    F.box(x, 0.3, 0.85, x + 5.0, 1.1, 0.92, 'GB_Wood')
    for lx in (x + 0.05, x + 4.9):
        for ly in (0.35, 1.0):
            F.box(lx, ly, 0, lx + 0.06, ly + 0.06, 0.85, 'GB_DarkGrey')
    F.box(x, 0.3, 0.2, x + 5.0, 1.1, 0.24, 'GB_Wood')
    F.box(x, T_EXT, 0.92, x + 5.0, T_EXT + 0.04, 2.3, 'GB_Paper')                 # pegboard
    for k in range(10):
        F.box(x + 0.2 + k * 0.48, T_EXT + 0.04, 1.3 + (k % 3) * 0.3, x + 0.3 + k * 0.48, T_EXT + 0.1, 1.6 + (k % 3) * 0.3, 'GB_DarkGrey')
    F.box(x + 0.3, 0.5, 0.92, x + 0.6, 0.8, 1.15, 'GB_PoliceBlue')               # vice
    clutter(x + 1.0, 0.4, x + 4.8, 1.0, 0.92, 0.25, ['GB_DarkGrey', 'GB_Yellow', 'GB_Red', 'GB_MidGrey'], 7)
F.cyl(13.5, 0.7, 0.92 + 0.12, 0.12, 0.15, 'z', 'GB_Orange')                     # coil of rope
F.box(16.0, 0.4, 0.92, 16.4, 0.6, 1.15, 'GB_DarkGrey')                           # radio
# 3 tool cupboards: spanners, crowbars, bolt cutters, spray paint (doors shut, handles)
for y in (3.0, 11.0):
    F.box(0.3, y, 0, 0.9, y + 3.0, 2.0, 'GB_Red')
    F.box(0.9, y + 1.48, 0.05, 0.92, y + 1.52, 1.95, 'GB_DarkGrey')
    for dy in (1.3, 1.6): F.box(0.9, y + dy, 1.0, 0.95, y + dy + 0.05, 1.2, 'GB_Chrome')
# 4 old boat on a trailer, half under a tarp
BX0, BX1, BY0, BY1 = 13.5, 15.9, 9.5, 16.5
for x in (BX0 + 0.3, BX1 - 0.4):
    F.box(x, BY0 - 1.0, 0.35, x + 0.1, BY1, 0.45, 'GB_DarkGrey')                  # trailer rails
F.box(BX0 + 0.3, BY0 - 1.0, 0.35, BX1 - 0.3, BY0 - 0.9, 0.45, 'GB_DarkGrey')
F.box((BX0 + BX1) / 2 - 0.05, BY0 - 1.8, 0.35, (BX0 + BX1) / 2 + 0.05, BY0 - 1.0, 0.45, 'GB_DarkGrey')   # tow bar
for y in (BY0 + 1.2, BY1 - 1.4):
    F.cyl(BX0 + 0.15, y, 0.3, 0.3, 0.2, 'x', 'GB_DarkGrey'); F.cyl(BX1 - 0.15, y, 0.3, 0.3, 0.2, 'x', 'GB_DarkGrey')
cx = (BX0 + BX1) / 2
for k, (hw, z0, z1) in enumerate(((0.4, 0.45, 0.7), (0.8, 0.7, 1.0), (1.1, 1.0, 1.45))):      # hull, wider towards the gunwale
    F.box(cx - hw, BY0 + 0.6 - k * 0.15, z0, cx + hw, BY1 - 0.2, z1, 'GB_White')
F.box(cx - 0.5, BY0 + 0.1, 0.9, cx + 0.5, BY0 + 0.7, 1.45, 'GB_White')                         # bow
F.box(cx - 1.1, BY1 - 0.2, 1.45, cx + 1.1, BY1 - 0.1, 1.55, 'GB_PoliceBlue')                   # transom trim
F.box(cx - 1.15, BY0 + 2.5, 1.45, cx + 1.15, BY1 - 0.1, 1.6, 'GB_Teal')                        # tarp
F.box(cx - 1.17, BY0 + 2.5, 1.0, cx - 1.1, BY1 - 0.1, 1.6, 'GB_Teal'); F.box(cx + 1.1, BY0 + 2.5, 1.0, cx + 1.17, BY1 - 0.1, 1.6, 'GB_Teal')
F.box(16.3, 17.5, 0, 17.6, 18.8, 0.35, 'GB_Hedge')                                             # heap of fishing nets
# 5 wardrobes: civilian outfits, caps, sunglasses (open, rails of clothes)
for x in (18.3, 20.5, 22.7):
    F.box(x, 0.2, 0, x + 2.0, 0.25, 2.2, 'GB_Wood'); F.box(x, 0.2, 2.15, x + 2.0, 0.8, 2.2, 'GB_Wood')
    F.box(x, 0.2, 0, x + 0.05, 0.8, 2.2, 'GB_Wood'); F.box(x + 1.95, 0.2, 0, x + 2.0, 0.8, 2.2, 'GB_Wood')
    F.box(x, 0.2, 0, x + 2.0, 0.8, 0.1, 'GB_Wood')
    F.box(x + 0.05, 0.48, 1.85, x + 1.95, 0.52, 1.88, 'GB_Chrome')
    for k in range(7):
        F.box(x + 0.15 + k * 0.25, 0.3, 0.9, x + 0.3 + k * 0.25, 0.7, 1.85, random.choice(['GB_Fabric', 'GB_PoliceBlue', 'GB_Red', 'GB_DarkGrey', 'GB_WallG']))
    F.box(x + 0.1, 0.25, 2.2, x + 1.9, 0.75, 2.4, 'GB_Fabric')                                  # caps and boxes on top
F.box(24.9, 0.3, 0, 25.0, 1.0, 1.8, 'GB_Chrome'); F.box(24.85, 0.3, 0.3, 24.9, 1.0, 1.7, 'GB_Glass')   # mirror
# 6 gun locker: free pistol and crowbar for every robber (open steel cabinet)
F.box(29.2, 0.5, 0, 29.75, 0.55, 2.0, 'GB_DarkGrey'); F.box(29.2, 2.95, 0, 29.75, 3.0, 2.0, 'GB_DarkGrey')
F.box(29.7, 0.5, 0, 29.75, 3.0, 2.0, 'GB_DarkGrey'); F.box(29.2, 0.5, 1.95, 29.75, 3.0, 2.0, 'GB_DarkGrey')
F.box(29.2, 0.5, 0, 29.75, 3.0, 0.1, 'GB_DarkGrey')
for z in (0.9, 1.4):
    F.box(29.25, 0.55, z, 29.7, 2.95, z + 0.03, 'GB_MidGrey')
    for k in range(5): F.box(29.35, 0.75 + k * 0.42, z + 0.03, 29.6, 0.95 + k * 0.42, z + 0.12, 'GB_DarkGrey')   # pistols
for k in range(6): F.box(29.4 + (k % 2) * 0.1, 0.7 + k * 0.38, 0.1, 29.45 + (k % 2) * 0.1, 0.74 + k * 0.38, 0.85, 'GB_Red')   # crowbars
# 7 planning table: city map with pins, photos, walkie-talkies; chairs round it
F.box(21.0, 4.4, 0.75, 25.2, 6.6, 0.8, 'GB_Wood')
for (lx, ly) in ((21.1, 4.5), (25.0, 4.5), (21.1, 6.4), (25.0, 6.4)):
    F.box(lx, ly, 0, lx + 0.1, ly + 0.1, 0.75, 'GB_Wood')
F.box(21.5, 4.7, 0.8, 24.7, 6.3, 0.81, 'GB_Paper')
for k in range(8): F.box(21.7 + k * 0.38, 5.0 + (k % 3) * 0.4, 0.81, 21.75 + k * 0.38, 5.05 + (k % 3) * 0.4, 0.88, 'GB_Red')
for k in range(4): F.box(22.0 + k * 0.7, 6.0, 0.81, 22.3 + k * 0.7, 6.2, 0.815, 'GB_White')        # photos of targets
for k in range(3): F.box(24.2 + k * 0.15, 4.6, 0.8, 24.27 + k * 0.15, 4.66, 0.98, 'GB_DarkGrey')  # walkie-talkies
def chair(x, y, face, m='GB_Seat'):            # face +1: sitter looks towards +y
    F.box(x, y, 0, x + 0.5, y + 0.5, 0.46, m)
    by0, by1 = (y, y + 0.08) if face > 0 else (y + 0.42, y + 0.5)
    F.box(x, by0, 0.46, x + 0.5, by1, 0.95, m)
for k in range(3):
    chair(21.4 + k * 1.3, 3.7, +1, 'GB_DarkGrey'); chair(21.4 + k * 1.3, 6.8, -1, 'GB_DarkGrey')
F.box(18.15, 3.5, 1.0, 18.2, 6.0, 2.3, 'GB_Paper')                                                # corkboard of the targets
for k in range(6): F.box(18.2, 3.7 + k * 0.38, 1.3 + (k % 2) * 0.45, 18.22, 4.0 + k * 0.38, 1.7 + (k % 2) * 0.45, 'GB_White')
# 8 sofas facing the TV, 9 TV with the police scanner and news on
for x in (19.0, 24.5):
    F.box(x, 9.0, 0, x + 3.0, 10.0, 0.42, 'GB_Fabric'); F.box(x, 9.75, 0.42, x + 3.0, 10.0, 0.85, 'GB_Fabric')
    F.box(x, 9.0, 0.42, x + 0.2, 10.0, 0.62, 'GB_Fabric'); F.box(x + 2.8, 9.0, 0.42, x + 3.0, 10.0, 0.62, 'GB_Fabric')
F.box(22.4, 8.6, 0, 24.1, 9.6, 0.4, 'GB_Wood'); clutter(22.5, 8.7, 24.0, 9.5, 0.4, 0.12, ['GB_Red', 'GB_White', 'GB_Paper'], 5)
F.box(29.35, 6.6, 0, 29.75, 8.6, 0.6, 'GB_Wood')
F.box(29.55, 6.7, 0.95, 29.7, 8.5, 2.05, 'GB_DarkGrey'); F.box(29.53, 6.78, 1.03, 29.55, 8.42, 1.97, 'GB_Screen')
F.box(29.4, 6.8, 0.6, 29.7, 7.2, 0.7, 'GB_DarkGrey')                                              # police scanner
# 10 kitchen counter and cupboards along the front wall: kettle, coffee, pizza boxes, cans
F.box(18.2, 19.1, 0, 23.8, D - T_EXT, 0.88, 'GB_White'); F.box(18.2, 19.05, 0.88, 23.8, D - T_EXT, 0.92, 'GB_DarkGrey')
F.box(18.2, 19.4, 2.3, 18.9, D - T_EXT, 3.0, 'GB_White'); F.box(23.1, 19.4, 2.3, 23.8, D - T_EXT, 3.0, 'GB_White')
F.box(20.6, 19.3, 0.86, 21.4, 19.6, 0.92, 'GB_Chrome')                                            # sink
F.box(19.0, 19.3, 0.92, 19.2, 19.5, 1.15, 'GB_Chrome')                                            # kettle
for k in range(3): F.box(21.9, 19.2, 0.92 + k * 0.05, 22.4, 19.7, 0.96 + k * 0.05, 'GB_Paper')    # pizza boxes
for k in range(5): F.cyl(22.8 + k * 0.1, 19.5, 0.98, 0.03, 0.12, 'z', random.choice(['GB_Red', 'GB_Teal', 'GB_Yellow']), 8)
# 11 fridge
F.box(18.2, 12.3, 0, 19.0, 13.1, 1.85, 'GB_White'); F.box(19.0, 12.35, 0.9, 19.03, 12.4, 1.5, 'GB_Chrome')
# 12 kitchen table with cards, ashtray, cash-counting mess
F.box(19.6, 15.0, 0.73, 22.2, 16.4, 0.77, 'GB_Wood')
for (lx, ly) in ((19.7, 15.1), (22.0, 15.1), (19.7, 16.2), (22.0, 16.2)):
    F.box(lx, ly, 0, lx + 0.1, ly + 0.1, 0.73, 'GB_Wood')
clutter(19.8, 15.2, 22.0, 16.2, 0.77, 0.06, ['GB_Cash', 'GB_Cash', 'GB_White', 'GB_Paper'], 9)
F.cyl(21.2, 15.4, 0.79, 0.08, 0.04, 'z', 'GB_DarkGrey', 10)
for k in range(2):
    chair(20.0 + k * 1.3, 14.3, +1); chair(20.0 + k * 1.3, 16.6, -1)
# 13 bunk beds with sleeping bags and duffel bags
for (x, y) in ((24.3, 11.4), (27.6, 11.4), (24.3, 14.2), (27.6, 14.2)):
    for (px, py) in ((x, y), (x + 2.05, y), (x, y + 0.95), (x + 2.05, y + 0.95)):
        F.box(px, py, 0, px + 0.05, py + 0.05, 1.9, 'GB_DarkGrey')
    for z in (0.35, 1.45):
        F.box(x, y, z, x + 2.1, y + 1.0, z + 0.08, 'GB_DarkGrey'); F.box(x + 0.05, y + 0.05, z + 0.08, x + 2.05, y + 0.95, z + 0.22, 'GB_White')
        F.box(x + 0.5, y + 0.1, z + 0.22, x + 1.95, y + 0.9, z + 0.32, random.choice(['GB_Orange', 'GB_PoliceBlue', 'GB_Teal']))
    F.box(x + 2.06, y + 0.2, 0.5, x + 2.1, y + 0.8, 0.55, 'GB_DarkGrey')
F.box(25.0, 16.0, 0, 25.9, 16.45, 0.4, 'GB_DarkGrey'); F.box(26.0, 15.9, 0, 26.8, 16.45, 0.35, 'GB_Seat')   # duffel bags
# ceiling lights
for (x, y) in ((4, 4), (10, 4), (4, 14), (10, 14), (15, 4)):
    F.box(x, y, H_WALL - 0.6, x + 1.5, y + 0.2, H_WALL - 0.5, 'GB_White'); F.box(x + 0.7, y + 0.08, H_WALL - 0.5, x + 0.74, y + 0.12, H_WALL, 'GB_DarkGrey')
# 14 old smuggler's safe and 15 crate in the secret room
F.box(28.9, 16.9, 0, 29.8, 17.8, 1.0, 'GB_DarkGrey'); F.box(28.85, 17.2, 0.4, 28.9, 17.5, 0.7, 'GB_Chrome')
F.box(27.7, 18.7, 0, 28.7, 19.7, 0.8, 'GB_Wood')
for z in (0.1, 0.65): F.box(27.69, 18.69, z, 28.71, 19.71, z + 0.06, 'GB_DarkGrey')
F.box(27.8, 18.8, 0.8, 28.3, 19.3, 0.81, 'GB_Paper')                                              # the old tunnel map
for k in range(6): F.cyl(28.4 + (k % 3) * 0.08, 19.4 + (k // 3) * 0.08, 0.82, 0.035, 0.02, 'z', 'GB_Loot', 8)
fit = F.done('_Fittings')

# ---------- separate objects
def part(suffix, boxes):
    m = Mesh()
    for b in boxes: m.box(*b)
    return m.done(suffix)

# roll-up door, closed: slats
slats = []
z = 0.0
while z < ROLL[2] - 0.01:
    slats.append((ROLL[0], D - 0.2, z, ROLL[1], D - 0.12, min(z + 0.14, ROLL[2]), 'GB_MidGrey'))
    slats.append((ROLL[0], D - 0.22, z + 0.135, ROLL[1], D - 0.1, min(z + 0.15, ROLL[2]), 'GB_DarkGrey'))
    z += 0.15
slats.append(((ROLL[0] + ROLL[1]) / 2 - 0.3, D - 0.08, 0.1, (ROLL[0] + ROLL[1]) / 2 + 0.3, D - 0.02, 0.18, 'GB_Chrome'))
part('_DoorRollUp', slats)
part('_DoorSide', [(W - 0.15, 3.62, 0, W - 0.1, 5.38, 2.38, 'GB_Glass'),
                   (W - 0.18, 3.62, 0, W - 0.07, 3.72, 2.38, 'GB_DarkGrey'), (W - 0.18, 5.28, 0, W - 0.07, 5.38, 2.38, 'GB_DarkGrey'),
                   (W - 0.18, 3.62, 2.28, W - 0.07, 5.38, 2.38, 'GB_DarkGrey'), (W - 0.18, 3.62, 0, W - 0.07, 5.38, 0.12, 'GB_DarkGrey'),
                   (W + 0.0, 4.95, 0.9, W + 0.05, 5.1, 1.5, 'GB_Chrome')])
part('_SecretDoor', [(27.35, 17.32, 0, 27.45, 18.48, H_WALL, 'GB_Purple')])
part('_SecretLoot', [(29.05, 18.75, 0, 29.55, 19.25, 0.4, 'GB_DarkGrey'), (29.1, 18.8, 0.4, 29.5, 19.2, 0.43, 'GB_Cash')])
part('_SecurityBox', [(W, 8.6, 1.0, W + 0.25, 9.4, 1.8, 'GB_Orange'), (W + 0.25, 8.8, 1.3, W + 0.28, 9.2, 1.5, 'GB_DarkGrey'),
                      (W, 8.93, 1.8, W + 0.08, 9.07, H_WALL, 'GB_DarkGrey')])

# cameras on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
CAMS = [(0.35, 19.65, -45), (17.65, 0.35, 135), (18.35, 10.65, -45), (29.65, 10.65, 225)]
for i, (x, y, ang) in enumerate(CAMS, 1):
    m = Mesh()
    pos = P(x, y, H_WALL - 1.6)
    m.raw(pos + Vector((-0.04, -0.04, 0.0)), pos + Vector((0.04, 0.04, 1.6)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.05, -0.08, -0.08)), pos + Vector((0.28, 0.08, 0.08)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.28, -0.05, -0.05)), pos + Vector((0.31, 0.05, 0.05)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
empty('_MRK_ChangeClothes', 21.6, 1.4, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_FreeKit', 28.4, 1.7, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Plan', 23.1, 5.5, 0.0, 'SINGLE_ARROW', 0.8)
empty('_MRK_Key', 21.7, 6.1, 0.85, 'ARROWS', 0.2)                  # on the planning table
empty('_MRK_SecretLoot', 29.3, 19.0, 0.5, 'SPHERE', 0.25)
for k in range(2):
    empty(f'_MRK_CarSpot_{k + 1}', (3.5, 9.0)[k] + 1.0, 8.25, 0.0, 'CUBE', 0.5)
for k in range(6):                                                  # robber spawn pads in the workshop
    empty(f'_MRK_Spawn_Robber_{k + 1}', 1.6 + (k % 3) * 2.0, 15.0 + (k // 3) * 2.0, 0.0, 'SINGLE_ARROW', 0.8)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons))
