# Builds BLD_DockContainer_Plan in the open Blender file, from the canvas plan: the dealer's 40 ft container
# (12.2 x 2.44 x 2.59 m) in a 26 x 24 m dock yard (README), stacks of containers making a cover lane,
# and the 4 x 7 m fence bay in front of the container doors.
# Yard plan coordinates: origin = back-left corner (quay side), x to the right, y towards the street (gate at y = 24).
# The canvas plan's container coordinates (cx, cy) sit at yard (CX0 + cx, CY0 + cy); its doors face +x, towards the bay.
# Blender: root empty at the yard centre on the ground, street facing -Y, 1 unit = 1 m.
# Safe to re-run: removes only objects named BLD_DockContainer_Plan*.
import bpy, bmesh, math, random
from mathutils import Matrix, Vector

NAME = 'BLD_DockContainer_Plan'
ROOT_AT = Vector((455.0, -40.0, 0.0))
W, D = 26.0, 24.0                    # yard
CX0, CY0 = 4.0, 10.0                 # dealer container, back-left corner in the yard
CL, CW, CH = 12.2, 2.44, 2.59        # 40 ft container
FL = 0.15                            # container floor level
T = 0.05                             # container wall
random.seed(13)

def P(x, y, z=0.0):
    return Vector((x - W / 2, D / 2 - y, z))

def C(cx, cy):                       # container plan -> yard plan
    return CX0 + cx, CY0 + cy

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
    def cbox(self, cx0, cy0, z0, cx1, cy1, z1, m):          # box in container coordinates
        (x0, y0), (x1, y1) = C(cx0, cy0), C(cx1, cy1)
        self.box(x0, y0, z0, x1, y1, z1, m)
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

def ribs_x(M, x0, x1, y_face, out, z0, z1, m):
    """Corrugation ribs on a long side at y = y_face; out = +1 / -1 (which way the side faces)."""
    p = x0 + 0.25
    while p < x1 - 0.25:
        y0, y1 = (y_face, y_face + 0.035) if out > 0 else (y_face - 0.035, y_face)
        M.box(p, y0, z0 + 0.12, p + 0.1, y1, z1 - 0.12, m); p += 0.3

def closed_container(M, x0, y0, z0, length, color, door_end='+x'):
    """A closed shipping container lying along x: body, ribs, corner castings, door bars on one end."""
    x1, y1, z1 = x0 + length, y0 + CW, z0 + CH
    M.box(x0, y0, z0, x1, y1, z1, color)
    ribs_x(M, x0, x1, y0, -1, z0, z1, color); ribs_x(M, x0, x1, y1, +1, z0, z1, color)
    for (cx, cy) in ((x0, y0), (x1 - 0.18, y0), (x0, y1 - 0.16), (x1 - 0.18, y1 - 0.16)):
        for cz in (z0, z1 - 0.12):
            M.box(cx - 0.01, cy - 0.01, cz, cx + 0.19, cy + 0.17, cz + 0.12, 'GB_DarkGrey')
    xe = x1 if door_end == '+x' else x0 - 0.04
    for k in range(4):
        y = y0 + 0.4 + k * 0.55
        M.box(xe, y, z0 + 0.1, xe + 0.04, y + 0.05, z1 - 0.1, 'GB_DarkGrey')
    M.box(xe, y0 + CW / 2 - 0.01, z0 + 0.1, xe + 0.03, y0 + CW / 2 + 0.01, z1 - 0.1, 'GB_DarkGrey')

# ---------- SHELL: the dealer's container (walls, floor, end frame)
S = Mesh()
CHUE = 'GB_Teal'
S.cbox(0, 0, 0, CL, CW, FL - 0.02, 'GB_DarkGrey')                              # base frame
S.cbox(T, T, FL - 0.02, CL - 0.1, CW - T, FL, 'GB_Wood')                       # plywood floor
S.cbox(0, 0, FL, CL - 0.1, T, CH - 0.15, CHUE)                                 # long side (yard y = 10)
S.cbox(0, CW - T, FL, CL - 0.1, CW, CH - 0.15, CHUE)                           # long side (yard y = 12.44)
S.cbox(0, T, FL, T, CW - T, CH - 0.15, CHUE)                                   # closed end
ribs_x(S, CX0, CX0 + CL - 0.1, CY0, -1, 0, CH, CHUE); ribs_x(S, CX0, CX0 + CL - 0.1, CY0 + CW, +1, 0, CH, CHUE)
# door end frame (opening 2.2 x 2.15)
S.cbox(CL - 0.12, 0, 0, CL, 0.12, CH, 'GB_DarkGrey'); S.cbox(CL - 0.12, CW - 0.12, 0, CL, CW, CH, 'GB_DarkGrey')
S.cbox(CL - 0.12, 0, 2.3, CL, CW, CH, 'GB_DarkGrey')
for (cx, cy) in ((0, 0), (CL - 0.18, 0), (0, CW - 0.16), (CL - 0.18, CW - 0.16)):     # corner castings
    for cz in (0, CH - 0.12):
        S.cbox(cx - 0.01, cy - 0.01, cz, cx + 0.19, cy + 0.17, cz + 0.12, 'GB_DarkGrey')
# glass end inside the door frame: fixed panel (the door is its own object)
S.cbox(CL - 0.16, 0.12, FL, CL - 0.12, 1.2, 2.3, 'GB_Glass')
S.cbox(CL - 0.18, 0.12, FL, CL - 0.1, 0.18, 2.3, 'GB_Chrome'); S.cbox(CL - 0.18, 1.17, FL, CL - 0.1, 1.23, 2.3, 'GB_Chrome')
S.cbox(CL - 0.18, 0.12, 2.24, CL - 0.1, CW - 0.12, 2.3, 'GB_Chrome')
# false wall at the closed end (hidden door filled by its own object)
S.cbox(1.38, T, FL, 1.43, 0.6, CH - 0.15, 'GB_Wood'); S.cbox(1.38, 1.8, FL, 1.43, CW - T, CH - 0.15, 'GB_Wood')
S.cbox(1.38, 0.6, 2.35, 1.43, 1.8, CH - 0.15, 'GB_Wood')
shell = S.done('_Shell')

txt = bpy.data.curves.new(NAME + '_SignText', 'FONT')
txt.body = 'KESTREL LINES'; txt.size = 0.55; txt.extrude = 0.02; txt.align_x = 'CENTER'; txt.align_y = 'CENTER'
to = bpy.data.objects.new(NAME + '_SignText', txt)
tx, ty = C(CL / 2, CW + 0.045)
to.location = P(tx, ty, 1.5); to.rotation_euler = (math.radians(90), 0, 0)
to.data.materials.append(mat('GB_White')); to.parent = root; col.objects.link(to)

# ---------- ROOF of the dealer's container
R = Mesh()
R.cbox(0, 0, CH - 0.15, CL, CW, CH, CHUE)
for k in range(int(CL / 0.6)):
    R.cbox(0.2 + k * 0.6, 0.1, CH, 0.45 + k * 0.6, CW - 0.1, CH + 0.02, CHUE)
R.done('_Roof')

# ---------- FITTINGS inside the container
F = Mesh()
def fill(cx0, cy0, cx1, cy1, z, hmax, mats, wmin=0.15, wmax=0.4):
    p = 0.04
    while p < (cx1 - cx0) - wmin:
        w = min(random.uniform(wmin, wmax), (cx1 - cx0) - p - 0.02)
        F.cbox(cx0 + p, cy0 + 0.04, z, cx0 + p + w, cy1 - 0.04, z + random.uniform(hmax * 0.5, hmax), random.choice(mats))
        p += w + 0.04
# 1 metal shelves: sealed boxes of electronics, phones in bubble wrap, watches
for (cy0, cy1) in ((0.15, 0.65), (1.75, 2.25)):
    for cx in (1.7, 3.5, 5.35):
        F.cbox(cx, cy0, FL, cx + 0.05, cy1, FL + 2.0, 'GB_MidGrey')
    for k in range(4):
        z = FL + 0.1 + k * 0.48
        F.cbox(1.7, cy0, z, 5.4, cy1, z + 0.03, 'GB_MidGrey')
        fill(1.75, cy0, 5.35, cy1, z + 0.03, 0.32, ['GB_Paper', 'GB_Paper', 'GB_White', 'GB_DarkGrey', 'GB_Screen'])
# 2 folding desk: lamp, cash box (the key is in it), notebook   3 folding chair
F.cbox(8.0, 0.2, FL + 0.72, 9.8, 1.0, FL + 0.75, 'GB_LightGrey')
for (lx, ly) in ((8.05, 0.25), (9.7, 0.25), (8.05, 0.9), (9.7, 0.9)):
    F.cbox(lx, ly, FL, lx + 0.04, ly + 0.04, FL + 0.72, 'GB_DarkGrey')
F.cbox(9.35, 0.45, FL + 0.75, 9.75, 0.75, FL + 0.87, 'GB_Red')                       # cash box
F.cbox(8.4, 0.4, FL + 0.75, 8.7, 0.6, FL + 0.77, 'GB_PoliceBlue')                    # notebook of buyers
F.cbox(8.15, 0.3, FL + 0.75, 8.22, 0.37, FL + 1.15, 'GB_DarkGrey'); F.cbox(8.1, 0.3, FL + 1.15, 8.35, 0.5, FL + 1.22, 'GB_Yellow')
F.cbox(8.6, 1.15, FL + 0.44, 9.1, 1.65, FL + 0.47, 'GB_DarkGrey'); F.cbox(8.6, 1.6, FL + 0.47, 9.1, 1.65, FL + 0.9, 'GB_DarkGrey')
for (lx, ly) in ((8.62, 1.17), (9.05, 1.17), (8.62, 1.6), (9.05, 1.6)):
    F.cbox(lx, ly, FL, lx + 0.03, ly + 0.03, FL + 0.44, 'GB_DarkGrey')
# 4 wooden crates of stolen goods packed for shipping
for (cx, cy) in ((5.6, 0.9), (6.5, 0.9), (10.6, 1.45)):
    F.cbox(cx, cy, FL, cx + 0.8, cy + 0.8, FL + 0.8, 'GB_Wood')
    for z in (FL + 0.1, FL + 0.65):
        F.cbox(cx - 0.01, cy - 0.01, z, cx + 0.81, cy + 0.81, z + 0.06, 'GB_DarkGrey')
F.cbox(6.55, 0.95, FL + 0.8, 7.25, 1.65, FL + 1.3, 'GB_Paper')
# ceiling strip lights
for cx in (3.0, 7.0, 10.5):
    F.cbox(cx, CW / 2 - 0.08, CH - 0.25, cx + 1.2, CW / 2 + 0.08, CH - 0.15, 'GB_White')
# 5 hidden safe in the secret room
F.cbox(0.2, 0.2, FL, 1.1, 1.0, FL + 0.9, 'GB_DarkGrey'); F.cbox(0.55, 1.0, FL + 0.35, 0.75, 1.04, FL + 0.55, 'GB_Chrome')
fit = F.done('_Fittings')

# ---------- STACKS: closed containers two high, making a cover lane along the dealer's container
ST = Mesh()
STACKS = [(2.0, 15.3, CL, ['GB_Red', 'GB_PoliceBlue']), (14.8, 15.3, 6.06, ['GB_Orange', 'GB_MidGrey']),
          (3.0, 5.2, CL, ['GB_Orange', 'GB_Yellow']), (16.0, 5.2, 6.06, ['GB_PoliceBlue', 'GB_Red']),
          (18.5, 1.2, 6.06, ['GB_Teal'])]
for (x, y, length, colours) in STACKS:
    for lvl, colour in enumerate(colours):
        closed_container(ST, x, y, lvl * CH, length, colour, '+x' if (x + lvl) % 2 else '-x')
stacks = ST.done('_Stacks')

# ---------- SITE: yard, quay, chain-link fence, gates, bay, floodlight
SI = Mesh()
SI.box(0, 0, -0.15, W, D, 0.0, 'GB_Concrete')
SI.box(-3, D, -0.15, W + 3, D + 3.0, 0.03, 'GB_Concrete')                  # pavement by the gate
SI.box(-3, -3, -1.5, W + 3, 0, 0.0, 'GB_Concrete')                        # quay apron
SI.box(-3, -3.2, 0.0, W + 3, -2.95, 0.2, 'GB_Yellow')                     # quay edge kerb
SI.box(-3, -12, -1.25, W + 3, -3, -1.2, 'GB_Water')
for x in (2.0, 10.0, 18.0, 26.0):
    SI.cyl_z(x, -2.4, 0.0, 0.6, 0.25, 'GB_DarkGrey'); SI.cyl_z(x, -2.4, 0.6, 0.7, 0.33, 'GB_DarkGrey')
for x in (-3.0, W):
    SI.box(x, 0, -0.15, x + 3.0, D, -0.02, 'GB_Asphalt')                  # roads either side
# fence bay, 7 m out from the doors x 4 m, centred on the container
BAY = (CX0 + CL + 0.4, CY0 + CW / 2 - 2.0, CX0 + CL + 7.4, CY0 + CW / 2 + 2.0)
for (x0, y0, x1, y1) in ((BAY[0], BAY[1], BAY[2], BAY[1] + 0.12), (BAY[0], BAY[3] - 0.12, BAY[2], BAY[3]), (BAY[2] - 0.12, BAY[1], BAY[2], BAY[3])):
    SI.box(x0, y0, 0.0, x1, y1, 0.02, 'GB_Line')
for k in range(5):
    SI.box(BAY[0], BAY[1] + 0.4 + k * 0.7, 0.0, BAY[0] + 0.6, BAY[1] + 0.6 + k * 0.7, 0.02, 'GB_Yellow')
# chain-link fence 2.5 m: posts, rails and wires
def chain_fence(axis, at, s0, s1, gaps=()):
    pieces, cur = [], s0
    for a, b in sorted(gaps):
        pieces.append((cur, a)); cur = b
    pieces.append((cur, s1))
    for a, b in pieces:
        if b - a < 0.1: continue
        for z in (0.05, 1.25, 2.45):
            if axis == 'x': SI.box(a, at - 0.025, z, b, at + 0.025, z + 0.05, 'GB_MidGrey')
            else: SI.box(at - 0.025, a, z, at + 0.025, b, z + 0.05, 'GB_MidGrey')
        p = a + 0.1
        while p < b - 0.05:
            if axis == 'x': SI.box(p, at - 0.008, 0.05, p + 0.016, at + 0.008, 2.45, 'GB_LightGrey')
            else: SI.box(at - 0.008, p, 0.05, at + 0.008, p + 0.016, 2.45, 'GB_LightGrey')
            p += 0.2
        q = a
        while q <= b + 0.01:
            qq = min(q, b - 0.08)
            if axis == 'x': SI.box(qq, at - 0.05, 0, qq + 0.08, at + 0.05, 2.6, 'GB_DarkGrey')
            else: SI.box(at - 0.05, qq, 0, at + 0.05, qq + 0.08, 2.6, 'GB_DarkGrey')
            q += 3.0
GATE = (10.0, 16.0); QUAY_GATE = (2.0, 3.2)
chain_fence('x', D, 0, W, [GATE])
chain_fence('x', 0.0, 0, W, [QUAY_GATE])
chain_fence('y', 0.0, 0, D)
chain_fence('y', W, 0, D)
# floodlight pole
SI.cyl_z(24.5, 22.5, 0, 7.0, 0.12, 'GB_DarkGrey')
SI.box(24.0, 22.2, 7.0, 25.0, 22.8, 7.35, 'GB_DarkGrey'); SI.box(24.05, 22.25, 6.95, 24.95, 22.75, 7.0, 'GB_White')
site = SI.done('_Site')

# ---------- separate objects
def part(suffix, boxes, container=True):
    m = Mesh()
    for b in boxes: (m.cbox if container else m.box)(*b)
    return m.done(suffix)

# steel doors swung right round against the long sides (open), with lock bars
for side, (cy0, cy1) in (('L', (-0.12, -0.06)), ('R', (CW + 0.06, CW + 0.12))):
    bx = [(CL - 1.22, cy0, 0.05, CL, cy1, CH - 0.05, CHUE)]
    for k in range(2):
        cx = CL - 0.35 - k * 0.5
        bx.append((cx, cy0 - 0.04 if side == 'L' else cy1, 0.1, cx + 0.05, cy0 if side == 'L' else cy1 + 0.04, CH - 0.1, 'GB_DarkGrey'))
    part(f'_DoorSteel_{side}', bx)
part('_DoorGlass', [(CL - 0.16, 1.23, FL, CL - 0.12, CW - 0.14, 2.24, 'GB_Glass'),
                    (CL - 0.18, CW - 0.2, FL, CL - 0.1, CW - 0.12, 2.24, 'GB_Chrome'),
                    (CL - 0.22, 1.35, FL + 0.9, CL - 0.06, 1.4, FL + 1.2, 'GB_Chrome')])
part('_SecretDoor', [(1.385, 0.62, FL, 1.425, 1.78, 2.35, 'GB_Purple')])
part('_SecretLoot', [(0.35, 1.4, FL, 0.75, 2.1, FL + 0.4, 'GB_DarkGrey'), (0.8, 1.4, FL, 1.2, 2.1, FL + 0.4, 'GB_DarkGrey'),
                     (0.4, 1.45, FL + 0.4, 0.7, 2.05, FL + 0.43, 'GB_Cash'), (0.85, 1.45, FL + 0.4, 1.15, 2.05, FL + 0.43, 'GB_Cash')])
part('_SecurityBox', [(6.1, -0.25, 1.0, 6.9, -0.03, 1.8, 'GB_Orange'), (6.3, -0.28, 1.3, 6.7, -0.25, 1.5, 'GB_DarkGrey'),
                      (6.43, -0.1, 1.8, 6.57, -0.03, CH - 0.1, 'GB_DarkGrey')])
part('_GateYard', [(4.0, D - 0.3, 0.05, 10.0, D - 0.25, 2.4, 'GB_MidGrey'), (4.0, D - 0.32, 0.05, 10.0, D - 0.23, 0.15, 'GB_DarkGrey'),
                   (4.0, D - 0.32, 2.3, 10.0, D - 0.23, 2.4, 'GB_DarkGrey')], container=False)    # sliding gate, open
part('_GateQuay', [(QUAY_GATE[0] + 0.05, -0.02, 0.05, QUAY_GATE[1] - 0.05, 0.02, 2.4, 'GB_MidGrey')], container=False)

# cameras inside on ceiling brackets (plan facing: 0 deg = +x, 90 deg = towards the street), tilted 30 deg down
for i, (cx, cy, ang) in enumerate(((11.95, 0.25, 170), (1.65, 2.15, -20)), 1):
    m = Mesh()
    x, y = C(cx, cy)
    pos = P(x, y, CH - 0.45)
    m.raw(pos + Vector((-0.03, -0.03, 0.0)), pos + Vector((0.03, 0.03, 0.3)), 'GB_DarkGrey')
    rot = Matrix.Rotation(math.radians(-ang), 3, 'Z') @ Matrix.Rotation(math.radians(30), 3, 'Y')
    m.raw(pos + Vector((-0.04, -0.06, -0.06)), pos + Vector((0.22, 0.06, 0.06)), 'GB_White', rot, pos)
    m.raw(pos + Vector((0.22, -0.04, -0.04)), pos + Vector((0.24, 0.04, 0.04)), 'GB_Screen', rot, pos)
    m.done(f'_CCTV_{i}')

# gameplay markers
def cmark(suffix, cx, cy, z, kind, size):
    x, y = C(cx, cy); empty(suffix, x, y, z, kind, size)
cmark('_MRK_Sell', 11.4, 1.0, FL, 'SINGLE_ARROW', 0.8)
cmark('_MRK_Dealer', 9.7, 1.6, FL, 'SINGLE_ARROW', 0.8)
cmark('_MRK_Key', 9.55, 0.6, FL + 0.9, 'ARROWS', 0.2)           # in the dealer's cash box
cmark('_MRK_SecretLoot', 0.7, 1.75, FL + 0.5, 'SPHERE', 0.25)
empty('_MRK_FenceBay', (BAY[0] + BAY[2]) / 2, (BAY[1] + BAY[3]) / 2, 0.0, 'CIRCLE', 2.0)

print('built', len([o for o in bpy.data.objects if o.name.startswith(NAME)]), 'objects;',
      'faces shell', len(shell.data.polygons), 'fittings', len(fit.data.polygons), 'stacks', len(stacks.data.polygons), 'site', len(site.data.polygons))
