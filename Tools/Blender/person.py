"""The person every player, pedestrian and officer is (GDD §9.2): a stylised low-poly figure, 1.8 m tall, facing -Y.
Parts pivot at real joints (hips, knees, shoulders, elbows, neck) so the game can animate them: a rigid-part figure. Material slots by name:
  Cloth (slot 0: the top on Torso and the arms, the trousers on Hips and the legs; tinted per outfit at run time), Shoe, Skin, Hair, Eye.
Original design, made from code."""
import sys, os, bmesh, math
sys.path.insert(0, os.path.dirname(__file__))
from common import *

reset()
HIP_Z, SHOULDER_Z, NECK_Z = 0.95, 1.43, 1.47
HIP_X, SHOULDER_X = 0.098, 0.2
parts = []

# Hips (trousers colour): the seat and waistband; the legs swing from inside it.
bm = bmesh.new()
loft(bm, [(0.84, 0.110, 0.085, 0, 0.0), (0.89, 0.165, 0.105, 0, 0.0), (0.96, 0.172, 0.108, 0, 0.0),
          (1.04, 0.160, 0.100, 0, 0.0), (1.07, 0.150, 0.095, 0, 0.0)], segments=14, mat=0)
hips = finish(mesh_object("Hips", bm), ["Cloth"])
set_origin(hips, (0, 0, HIP_Z))
parts.append(hips)

# Torso (the top): a shirt whose hem sits over the waistband; slim waist, broad chest, rounded shoulders.
bm = bmesh.new()
loft(bm, [
    (0.99, 0.176, 0.112, 0, 0.000),   # hem
    (1.04, 0.168, 0.106, 0, 0.000),
    (1.12, 0.156, 0.100, 0, 0.000),   # waist
    (1.22, 0.172, 0.112, 0, -0.008),  # ribs
    (1.32, 0.190, 0.116, 0, -0.010),  # chest
    (1.40, 0.198, 0.106, 0, 0.000),   # shoulders
    (1.45, 0.150, 0.086, 0, 0.005),
    (1.48, 0.065, 0.060, 0, 0.005),   # collar
], segments=14, mat=0)
torso = finish(mesh_object("Torso", bm), ["Cloth"])
set_origin(torso, (0, 0, HIP_Z))
parts.append(torso)

# Legs in two parts that pivot at the hip and the knee: thigh, and shin with the shoe. A knee cap fills the joint
# when it bends.
KNEE_Z, ELBOW_Z = 0.52, 1.15
for side, sx in (("L", 1), ("R", -1)):
    x = HIP_X * sx
    bm = bmesh.new()
    limb(bm, [((x, 0.0, 0.97), 0.088), ((x * 1.02, -0.005, 0.80), 0.082), ((x * 1.04, -0.012, KNEE_Z), 0.062)], mat=0)
    o = finish(mesh_object("Thigh_" + side, bm), ["Cloth"])
    set_origin(o, (x, 0, HIP_Z))
    parts.append(o)
    bm = bmesh.new()
    blob(bm, (x * 1.04, -0.012, KNEE_Z), (0.124, 0.124, 0.124), mat=0, rings=6, segments=10)
    limb(bm, [((x * 1.04, -0.012, KNEE_Z - 0.02), 0.061), ((x * 1.04, -0.008, 0.40), 0.058), ((x * 1.05, 0.0, 0.16), 0.044),
              ((x * 1.05, 0.0, 0.10), 0.046)], mat=0)
    loft(bm, [(0.0, 0.055, 0.135, x * 1.05, -0.045), (0.035, 0.058, 0.14, x * 1.05, -0.045),
              (0.085, 0.052, 0.12, x * 1.05, -0.03), (0.125, 0.048, 0.07, x * 1.05, 0.0)], segments=10, mat=1)
    o = finish(mesh_object("Shin_" + side, bm), ["Cloth", "Shoe"])
    set_origin(o, (x * 1.04, -0.012, KNEE_Z))
    parts.append(o)

# Arms in two parts that pivot at the shoulder and the elbow: upper arm, and forearm with a mitten hand and thumb.
for side, sx in (("L", 1), ("R", -1)):
    s = SHOULDER_X * sx
    elbow = (s * 1.12, 0.005, ELBOW_Z)
    bm = bmesh.new()
    limb(bm, [((s * 0.86, 0.0, 1.405), 0.058), ((s * 1.04, 0.0, 1.35), 0.056), (elbow, 0.048)], segments=9, mat=0)
    o = finish(mesh_object("UpperArm_" + side, bm), ["Cloth"])
    set_origin(o, (s, 0, SHOULDER_Z))
    parts.append(o)
    bm = bmesh.new()
    blob(bm, elbow, (0.094, 0.094, 0.094), mat=0, rings=6, segments=9)
    limb(bm, [((s * 1.12, 0.005, ELBOW_Z - 0.01), 0.047), ((s * 1.15, -0.015, 0.97), 0.038), ((s * 1.16, -0.02, 0.88), 0.036)],
         segments=9, mat=0)
    loft(bm, [(0.80, 0.022, 0.040, s * 1.17, -0.02), (0.84, 0.030, 0.050, s * 1.17, -0.02),
              (0.89, 0.026, 0.042, s * 1.16, -0.02)], segments=8, mat=1)
    blob(bm, (s * 1.12, -0.055, 0.85), (0.025, 0.035, 0.05), mat=1, rings=4, segments=6)
    o = finish(mesh_object("Forearm_" + side, bm), ["Cloth", "Skin"])
    set_origin(o, elbow)
    parts.append(o)

# Head: neck, a head with a jaw, nose, ears, eyes and a hair cap.
bm = bmesh.new()
loft(bm, [(1.45, 0.052, 0.050, 0, 0.01), (1.56, 0.050, 0.048, 0, 0.01)], segments=8, mat=0)
loft(bm, [(1.53, 0.045, 0.050, 0, -0.025), (1.56, 0.075, 0.085, 0, -0.02), (1.60, 0.088, 0.100, 0, -0.008),
          (1.66, 0.093, 0.108, 0, 0.0), (1.72, 0.092, 0.106, 0, 0.005), (1.77, 0.078, 0.092, 0, 0.008),
          (1.80, 0.050, 0.060, 0, 0.008), (1.815, 0.015, 0.018, 0, 0.008)], segments=14, mat=0)
blob(bm, (0, -0.108, 1.655), (0.032, 0.04, 0.05), mat=0, rings=4, segments=6)           # nose
for ex in (-0.09, 0.09):
    blob(bm, (ex, 0.008, 1.66), (0.022, 0.045, 0.06), mat=0, rings=4, segments=6)       # ears
for ex in (-0.038, 0.038):
    blob(bm, (ex, -0.094, 1.69), (0.024, 0.012, 0.02), mat=2, rings=4, segments=6)      # eyes
loft(bm, [(1.665, 0.097, 0.110, 0, 0.012), (1.72, 0.099, 0.112, 0, 0.008), (1.775, 0.086, 0.100, 0, 0.008),
          (1.81, 0.058, 0.068, 0, 0.008), (1.83, 0.02, 0.025, 0, 0.008)], segments=14, mat=1, cap_bottom=False)  # hair
blob(bm, (0, 0.06, 1.70), (0.19, 0.12, 0.16), mat=1, rings=6, segments=12)               # back of the hair
head = finish(mesh_object("Head", bm), ["Skin", "Hair", "Eye"])
set_origin(head, (0, 0, NECK_Z))
parts.append(head)

for o in parts:
    recalc_normals(o)
export("Person", parts)
if "--preview" in sys.argv:
    preview(sys.argv[-1], distance=5.0, height=0.2, target=(0, 0, 0.92), angles=(-35, 0, 160), size=(500, 760))
