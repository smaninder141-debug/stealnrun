# Greybox characters for Steal and Run. Run inside ArtSource/Buildings/Buildings_Greybox.blend
# (needs SR_Prop and SR_coll from bpy.app.driver_namespace).
#
# One skeleton for everyone: 1.80 m, T-pose, facing -Y, origin between the feet, bones named with
# Unity's HumanBodyBones names so the Humanoid avatar maps by itself. Each body part is rigidly
# skinned to one bone (greybox: no bending skin).
#
# GDD 9.2: robbers wear the same outfits as AI civilians, so every civilian outfit is the same
# height and there is no robber look. Reserved colours (GDD 12) stay off clothing: no orange
# (robbers), no cop blue on civilians, no gold (loot).
import bpy, math

ns = bpy.app.driver_namespace
Prop, get_coll = ns["SR_Prop"], ns["SR_coll"]
TAU = math.tau


# ---------------------------------------------------------------- materials
def mat(name, rgb, rough=0.7):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Roughness"].default_value = rough
    m.diffuse_color = (*rgb, 1)
    return name


SKIN = [mat(f"CH_Skin{i + 1}", c, 0.6) for i, c in enumerate(
    [(0.96, 0.80, 0.69), (0.87, 0.67, 0.52), (0.72, 0.53, 0.38), (0.55, 0.38, 0.26), (0.40, 0.27, 0.18)])]
HAIR = {k: mat("CH_Hair_" + k, c, 0.8) for k, c in {
    "Black": (0.05, 0.05, 0.05), "Brown": (0.25, 0.15, 0.08), "Auburn": (0.42, 0.18, 0.10),
    "Blonde": (0.75, 0.62, 0.40), "Grey": (0.62, 0.62, 0.62)}.items()}
EYE = mat("CH_Eye", (0.04, 0.04, 0.05), 0.3)
MOUTH = mat("CH_Mouth", (0.35, 0.15, 0.14), 0.6)


def C(rgb, rough=0.75):
    """cloth material by colour"""
    return mat("CH_Cloth_%02x%02x%02x" % tuple(int(v * 255) for v in rgb), rgb, rough)


WHITE, BLACK = C((0.92, 0.92, 0.90)), C((0.08, 0.08, 0.09))
SILVER = mat("CH_Silver", (0.78, 0.80, 0.83), 0.25)
COP_NAVY, COP_DARK = C((0.12, 0.16, 0.35)), C((0.08, 0.10, 0.20))   # same navy as the police cars

# ---------------------------------------------------------------- skeleton (Unity bone names)
BONES = {  # name: (head, tail, parent)
    "Hips": ((0, 0, 0.95), (0, 0, 1.05), None),
    "Spine": ((0, 0, 1.05), (0, 0, 1.22), "Hips"),
    "Chest": ((0, 0, 1.22), (0, 0, 1.44), "Spine"),
    "Neck": ((0, 0, 1.44), (0, 0, 1.56), "Chest"),
    "Head": ((0, 0, 1.56), (0, 0, 1.80), "Neck"),
}
for side, s in (("Left", 1), ("Right", -1)):              # character's left is +X (it faces -Y)
    BONES.update({
        f"{side}Shoulder": ((s * 0.03, 0, 1.41), (s * 0.17, 0, 1.43), "Chest"),
        f"{side}UpperArm": ((s * 0.17, 0, 1.43), (s * 0.46, 0, 1.43), f"{side}Shoulder"),
        f"{side}LowerArm": ((s * 0.46, 0, 1.43), (s * 0.72, 0, 1.43), f"{side}UpperArm"),
        f"{side}Hand": ((s * 0.72, 0, 1.43), (s * 0.88, 0, 1.43), f"{side}LowerArm"),
        f"{side}UpperLeg": ((s * 0.09, 0, 0.93), (s * 0.09, 0, 0.50), "Hips"),
        f"{side}LowerLeg": ((s * 0.09, 0, 0.50), (s * 0.09, 0, 0.08), f"{side}UpperLeg"),
        f"{side}Foot": ((s * 0.09, 0, 0.08), (s * 0.09, -0.13, 0.02), f"{side}LowerLeg"),
        f"{side}Toes": ((s * 0.09, -0.13, 0.02), (s * 0.09, -0.20, 0.02), f"{side}Foot"),
    })


# ---------------------------------------------------------------- body parts
class Body:
    def __init__(self, key):
        self.key, self.parts = key, {}

    def __call__(self, bone):
        if bone not in self.parts:
            self.parts[bone] = Prop(f"_p_{self.key}_{bone}")
        return self.parts[bone]


def arm_cyl(p, s, x0, x1, r_in, r_out, m, seg=8):
    """cylinder along X from |x0| to |x1| on side s, r_in at the body end"""
    a, b = sorted((s * x0, s * x1))
    ra, rb = (r_in, r_out) if s > 0 else (r_out, r_in)
    p.cyl((a + b) / 2, 0, 1.43, ra, b - a, m, seg=seg, axis="X", r2=rb)


def build_body(B, sp):
    b = sp.get("build", 1.0)
    skin, top, legs, shoes = sp["skin"], sp["top"], sp["legs"], sp["shoes"]
    inner = sp.get("inner", top)               # shirt under an open jacket / coat / cardigan
    sleeve = sp.get("sleeve", "long")          # long, short, rolled, none
    arm_col = sp.get("sleeve_col", top)
    lower = sp.get("lower", "trousers")        # trousers, shorts, skirt
    # torso
    B("Hips").box(0, 0, 0.86, 0.34 * b, 0.21 * b, 0.19, legs if lower != "skirt" else skin)
    B("Spine").box(0, 0, 1.05, 0.31 * b, 0.20 * b, 0.18, top)
    B("Chest").box(0, 0, 1.23, 0.38 * b, 0.23 * b, 0.21, top)
    B("Chest").box(0, 0, 1.38, 0.33 * b, 0.20 * b, 0.07, top)                  # shoulder slope
    for side, s in (("Left", 1), ("Right", -1)):
        B(f"{side}Shoulder").box(s * 0.12, 0, 1.38, 0.10, 0.16 * b, 0.09, top if sleeve != "none" else skin)
        up = B(f"{side}UpperArm")
        if sleeve == "short":
            arm_cyl(up, s, 0.17, 0.31, 0.062 * b, 0.058 * b, arm_col)
            arm_cyl(up, s, 0.31, 0.46, 0.05 * b, 0.046 * b, skin)
        elif sleeve == "none":
            arm_cyl(up, s, 0.17, 0.46, 0.054 * b, 0.046 * b, skin)
        else:
            arm_cyl(up, s, 0.17, 0.46, 0.058 * b, 0.05 * b, arm_col)
        lo = B(f"{side}LowerArm")
        if sleeve == "long":
            arm_cyl(lo, s, 0.46, 0.70, 0.05 * b, 0.043 * b, arm_col)
            arm_cyl(lo, s, 0.69, 0.725, 0.045 * b, 0.045 * b, sp.get("cuff", arm_col))
        elif sleeve == "rolled":
            arm_cyl(lo, s, 0.46, 0.52, 0.056 * b, 0.054 * b, arm_col)
            arm_cyl(lo, s, 0.52, 0.72, 0.045 * b, 0.037 * b, skin)
        else:
            arm_cyl(lo, s, 0.46, 0.72, 0.045 * b, 0.037 * b, skin)
        h = B(f"{side}Hand")
        h.box(s * 0.795, 0, 1.405, 0.15, 0.09, 0.045, sp.get("gloves", skin))
        h.box(s * 0.75, -0.055, 1.41, 0.06, 0.03, 0.035, sp.get("gloves", skin))   # thumb
        # legs
        ul, ll = B(f"{side}UpperLeg"), B(f"{side}LowerLeg")
        x = s * 0.09
        if lower == "shorts":
            ul.cyl(x, 0, 0.66, 0.082 * b, 0.27, legs, seg=8, r2=0.088 * b)
            ul.cyl(x, 0, 0.50, 0.062 * b, 0.17, skin, seg=8, r2=0.072 * b)
        elif lower == "skirt":
            ul.cyl(x, 0, 0.50, 0.062 * b, 0.42, skin, seg=8, r2=0.078 * b)
        else:
            ul.cyl(x, 0, 0.50, 0.07 * b, 0.42, legs, seg=8, r2=0.085 * b)
        ll.cyl(x, 0, 0.09, 0.05 * b, 0.42, legs if lower == "trousers" else skin, seg=8, r2=0.066 * b)
        if sp.get("leg_stripe"):
            ul.box(x + s * 0.083 * b, 0, 0.52, 0.006, 0.02, 0.38, sp["leg_stripe"])
            ll.box(x + s * 0.06 * b, 0, 0.11, 0.006, 0.02, 0.38, sp["leg_stripe"])
        if sp.get("arm_stripe"):
            up.box(s * 0.315, 0, 1.43 + 0.05 * b, 0.29, 0.02, 0.006, sp["arm_stripe"])
        f = B(f"{side}Foot")
        f.box(x, -0.03, 0.015, 0.10, 0.22, 0.075, shoes)
        f.box(x, -0.03, 0.0, 0.105, 0.225, 0.017, sp.get("sole", BLACK))
        t = B(f"{side}Toes")
        t.box(x, -0.17, 0.015, 0.10, 0.06, 0.055, shoes)
        t.box(x, -0.17, 0.0, 0.105, 0.065, 0.017, sp.get("sole", BLACK))
    if lower == "skirt":                                                         # dress skirt
        B("Hips").cyl(0, 0, 0.56, 0.25 * b, 0.47, top, seg=10, r2=0.17 * b)
    if sp.get("belt"):
        B("Hips").box(0, 0, 1.0, 0.345 * b, 0.215 * b, 0.04, sp["belt"])
        B("Hips").box(0, -0.108 * b, 1.003, 0.05, 0.006, 0.034, SILVER)
    # neck + head
    B("Neck").cyl(0, 0, 1.44, 0.055, 0.14, skin, seg=8)
    H = B("Head")
    H.box(0, -0.005, 1.555, 0.15, 0.17, 0.09, skin)                              # jaw
    H.box(0, 0.0, 1.60, 0.185, 0.215, 0.175, skin)                               # skull
    for s in (1, -1):
        H.box(s * 0.045, -0.1095, 1.668, 0.032, 0.006, 0.022, EYE)
        H.box(s * 0.045, -0.1095, 1.70, 0.046, 0.008, 0.012, sp.get("brows", HAIR["Black"]))
        H.box(s * 0.0975, 0.005, 1.63, 0.015, 0.05, 0.06, skin)                  # ears
    H.box(0, -0.115, 1.62, 0.03, 0.026, 0.05, skin)                              # nose
    H.box(0, -0.0905, 1.585, 0.05, 0.006, 0.01, MOUTH)


# ---------------------------------------------------------------- hair, hats, accessories (Head bone unless noted)
def hair(B, style, c):
    H = B("Head")
    if style in ("short", "slick", "bun", "ponytail", "long"):
        H.box(0, 0.005, 1.74, 0.195, 0.225, 0.05, c)
        H.box(0, 0.075, 1.60, 0.19, 0.075, 0.16, c)
        for s in (1, -1):
            H.box(s * 0.093, 0.04, 1.64, 0.012, 0.13, 0.12, c)
    if style == "slick":
        H.box(0, -0.06, 1.76, 0.19, 0.1, 0.03, c)
    if style == "bun":
        H.cyl(0, 0.105, 1.74, 0.045, 0.06, c, seg=8, axis="Y")
    if style == "ponytail":
        H.box(0, 0.125, 1.52, 0.05, 0.05, 0.22, c)
    if style == "long":
        H.box(0, 0.085, 1.42, 0.2, 0.07, 0.24, c)
        for s in (1, -1):
            H.box(s * 0.1, 0.02, 1.52, 0.03, 0.15, 0.24, c)
    if style == "buzz":
        H.box(0, 0.005, 1.755, 0.19, 0.22, 0.025, c)
        H.box(0, 0.08, 1.62, 0.188, 0.06, 0.14, c)
    if style == "curly":
        H.box(0, 0.01, 1.70, 0.23, 0.25, 0.12, c)
        H.box(0, 0.07, 1.60, 0.22, 0.12, 0.12, c)
    if style == "fringe":                                    # bald on top
        for s in (1, -1):
            H.box(s * 0.095, 0.04, 1.62, 0.02, 0.12, 0.06, c)
        H.box(0, 0.105, 1.6, 0.17, 0.02, 0.07, c)


def hat(B, kind, c, c2=None):
    H = B("Head")
    if kind in ("cap", "backcap", "copcap", "guardcap", "visor"):
        flip = -1 if kind != "backcap" else 1
        if kind != "visor":
            H.box(0, 0.0, 1.73, 0.2, 0.23, 0.08, c)
            H.box(0, 0.0, 1.81, 0.16, 0.18, 0.02, c)
        else:
            H.box(0, 0.0, 1.72, 0.2, 0.23, 0.035, c)
        H.box(0, flip * 0.15, 1.725, 0.17, 0.1, 0.015, c2 or c)                   # peak
        if kind in ("copcap", "guardcap"):
            H.box(0, 0.0, 1.73, 0.205, 0.235, 0.03, BLACK)                         # band
            H.box(0, -0.118, 1.765, 0.04, 0.006, 0.045, SILVER)                    # cap badge
    if kind == "beanie":
        H.box(0, 0.005, 1.70, 0.2, 0.23, 0.11, c)
        H.box(0, 0.005, 1.69, 0.205, 0.235, 0.035, c2 or c)
    if kind == "flatcap":
        H.box(0, 0.01, 1.73, 0.205, 0.235, 0.05, c)
        H.box(0, -0.12, 1.735, 0.18, 0.06, 0.02, c)
    if kind == "hardhat":
        H.box(0, 0.0, 1.73, 0.22, 0.25, 0.08, c)
        H.box(0, 0.0, 1.81, 0.17, 0.2, 0.03, c)
        H.box(0, -0.02, 1.725, 0.24, 0.3, 0.012, c)
    if kind == "headband":
        H.box(0, 0.0, 1.70, 0.2, 0.23, 0.03, c)


def glasses(B, c=BLACK):
    H = B("Head")
    for s in (1, -1):
        H.box(s * 0.045, -0.113, 1.655, 0.05, 0.006, 0.006, c)
        H.box(s * 0.045, -0.113, 1.685, 0.05, 0.006, 0.006, c)
        H.box(s * 0.071, -0.113, 1.655, 0.006, 0.006, 0.036, c)
        H.box(s * 0.096, -0.05, 1.68, 0.006, 0.12, 0.006, c)
    H.box(0, -0.113, 1.676, 0.04, 0.006, 0.006, c)


def beard(B, c):
    H = B("Head")
    H.box(0, -0.012, 1.548, 0.158, 0.17, 0.06, c)
    H.box(0, -0.095, 1.598, 0.09, 0.008, 0.016, c)                                 # moustache


def collar(B, c, b):
    B("Chest").box(0, -0.06 * b, 1.43, 0.2, 0.08, 0.035, c)


def open_front(B, inner, outer, b, to_hips=False, hem=None):
    """jacket / coat / cardigan: outer colour with the inner shirt showing down the front"""
    B("Chest").box(0, -0.117 * b, 1.23, 0.1, 0.006, 0.21, inner)
    B("Spine").box(0, -0.102 * b, 1.05, 0.1, 0.006, 0.18, inner)
    for s in (1, -1):                                                              # lapels
        B("Chest").rbox(s * 0.075, -0.119 * b, 1.36, 0.035, 0.006, 0.14, outer, s * 0.35, 'Y')
    if to_hips:
        B("Hips").box(0, 0, 0.90 if hem is None else hem, 0.36 * b, 0.225 * b, 1.06 - (0.90 if hem is None else hem), outer)
        B("Hips").box(0, -0.114 * b, 0.94, 0.08, 0.006, 0.06, inner)


def tie(B, c, b):
    B("Chest").box(0, -0.118 * b, 1.22, 0.05, 0.008, 0.2, c)
    B("Spine").box(0, -0.103 * b, 1.07, 0.06, 0.008, 0.16, c)


def name_tag(B, b, side=1):
    B("Chest").box(side * 0.09, -0.118 * b, 1.32, 0.06, 0.006, 0.025, WHITE)


# ---------------------------------------------------------------- the cast
def spec_add(sp, **kw):
    d = dict(sp)
    d.update(kw)
    return d


CAST = []


def char(key, group, desc, sp, extras):
    CAST.append((key, group, desc, sp, extras))


# --- civilian outfits: AI pedestrians, residents, and what player robbers pick from (GDD 9.2)
char("CIV_Hoodie", "civ", "charcoal hoodie, black jeans, white trainers",
     dict(skin=SKIN[2], top=C((0.25, 0.25, 0.27)), legs=C((0.12, 0.12, 0.13)), shoes=WHITE, build=1.04),
     lambda B, b: (hair(B, "short", HAIR["Black"]),
                   B("Chest").box(0, 0.115 * b, 1.37, 0.22, 0.09, 0.12, C((0.25, 0.25, 0.27))),        # hood down
                   B("Spine").box(0, -0.104 * b, 1.07, 0.2, 0.012, 0.1, C((0.2, 0.2, 0.22))),          # pocket
                   [B("Chest").box(s * 0.04, -0.117 * b, 1.30, 0.008, 0.006, 0.12, WHITE) for s in (1, -1)]))
char("CIV_Leather", "civ", "brown leather jacket over a white tee, dark trousers, boots, beard",
     dict(skin=SKIN[0], top=C((0.30, 0.18, 0.12), 0.45), inner=WHITE, legs=C((0.18, 0.18, 0.20)), shoes=C((0.15, 0.10, 0.07)),
          brows=HAIR["Brown"], build=1.06),
     lambda B, b: (hair(B, "slick", HAIR["Brown"]), beard(B, HAIR["Brown"]),
                   open_front(B, WHITE, C((0.30, 0.18, 0.12), 0.45), b, to_hips=True)))
char("CIV_Tracksuit", "civ", "dark green tracksuit with white stripes, black beanie",
     dict(skin=SKIN[4], top=C((0.12, 0.35, 0.22)), legs=C((0.12, 0.35, 0.22)), shoes=WHITE, leg_stripe=WHITE, arm_stripe=WHITE),
     lambda B, b: (hair(B, "buzz", HAIR["Black"]), hat(B, "beanie", BLACK, C((0.2, 0.2, 0.2))),
                   B("Chest").box(0, -0.117 * b, 1.23, 0.012, 0.006, 0.21, WHITE)))
char("CIV_Office", "civ", "white shirt, burgundy tie, grey trousers, glasses",
     dict(skin=SKIN[1], top=WHITE, legs=C((0.35, 0.35, 0.37)), shoes=BLACK, belt=BLACK, brows=HAIR["Brown"], build=0.96),
     lambda B, b: (hair(B, "short", HAIR["Brown"]), glasses(B), tie(B, C((0.45, 0.10, 0.15)), b), collar(B, WHITE, b)))
char("CIV_Casual", "civ", "maroon tee, khaki shorts, green cap on backwards",
     dict(skin=SKIN[3], top=C((0.50, 0.15, 0.20)), legs=C((0.60, 0.55, 0.40)), shoes=C((0.3, 0.3, 0.32)),
          sleeve="short", lower="shorts", build=1.1),
     lambda B, b: (hair(B, "buzz", HAIR["Black"]), hat(B, "backcap", C((0.15, 0.32, 0.20)), WHITE)))
char("CIV_Jogger", "civ", "purple running top, black leggings, auburn ponytail, headband",
     dict(skin=SKIN[0], top=C((0.45, 0.25, 0.55)), legs=BLACK, shoes=C((0.85, 0.85, 0.85)), brows=HAIR["Auburn"], build=0.9),
     lambda B, b: (hair(B, "ponytail", HAIR["Auburn"]), hat(B, "headband", WHITE),
                   B("Chest").box(0, -0.117 * b, 1.30, 0.012, 0.006, 0.15, WHITE)))
char("CIV_Overcoat", "civ", "olive overcoat to the knee, maroon scarf, long black hair",
     dict(skin=SKIN[2], top=C((0.40, 0.36, 0.26)), inner=C((0.85, 0.82, 0.75)), legs=C((0.25, 0.25, 0.27)), shoes=BLACK, build=0.94),
     lambda B, b: (hair(B, "long", HAIR["Black"]),
                   open_front(B, C((0.85, 0.82, 0.75)), C((0.40, 0.36, 0.26)), b, to_hips=True, hem=0.6),
                   B("Neck").cyl(0, 0, 1.43, 0.075, 0.08, C((0.5, 0.12, 0.18)), seg=8),
                   B("Chest").box(0.05, -0.12 * b, 1.18, 0.07, 0.015, 0.25, C((0.5, 0.12, 0.18)))))
char("CIV_Worker", "civ", "dock worker: work shirt, lime hi-vis vest, white hard hat, beard",
     dict(skin=SKIN[3], top=C((0.35, 0.38, 0.30)), legs=C((0.20, 0.20, 0.18)), shoes=C((0.30, 0.20, 0.10)),
          sleeve="rolled", belt=C((0.2, 0.15, 0.1)), build=1.12),
     lambda B, b: (hair(B, "short", HAIR["Black"]), beard(B, HAIR["Black"]), hat(B, "hardhat", WHITE),
                   B("Chest").box(0, 0, 1.22, 0.39 * b, 0.24 * b, 0.2, C((0.65, 0.85, 0.10), 0.5)),
                   B("Spine").box(0, 0, 1.08, 0.32 * b, 0.21 * b, 0.15, C((0.65, 0.85, 0.10), 0.5)),
                   [B("Spine").box(0, 0, z, 0.325 * b, 0.215 * b, 0.025, SILVER) for z in (1.12,)],
                   [B("Chest").box(0, 0, z, 0.395 * b, 0.245 * b, 0.025, SILVER) for z in (1.30,)]))
char("CIV_Elder", "civ", "pink cardigan over a white shirt, flat cap, glasses, grey hair",
     dict(skin=SKIN[1], top=C((0.55, 0.40, 0.42)), inner=WHITE, legs=C((0.38, 0.36, 0.34)), shoes=C((0.2, 0.14, 0.1)),
          brows=HAIR["Grey"], build=1.0),
     lambda B, b: (hair(B, "fringe", HAIR["Grey"]), hat(B, "flatcap", C((0.32, 0.25, 0.2))), glasses(B, SILVER),
                   open_front(B, WHITE, C((0.55, 0.40, 0.42)), b), collar(B, WHITE, b),
                   [B("Spine").box(0, -0.106 * b, z, 0.015, 0.008, 0.015, WHITE) for z in (1.08, 1.15)]))
char("CIV_Dress", "civ", "rose sundress, long brown hair, flats",
     dict(skin=SKIN[4], top=C((0.60, 0.25, 0.35)), legs=C((0.60, 0.25, 0.35)), shoes=C((0.18, 0.12, 0.1)),
          sleeve="short", lower="skirt", brows=HAIR["Brown"], build=0.92),
     lambda B, b: (hair(B, "long", HAIR["Brown"]),))

# --- special civilians tied to buildings (GDD 4.1, 4.4, 9.1)
char("NPC_Clerk", "npc", "store clerk: green polo, apron, name tag, visor",
     dict(skin=SKIN[1], top=C((0.15, 0.45, 0.25)), legs=C((0.55, 0.50, 0.38)), shoes=BLACK, sleeve="short", build=1.0),
     lambda B, b: (hair(B, "curly", HAIR["Brown"]), hat(B, "visor", C((0.15, 0.45, 0.25)), WHITE), collar(B, C((0.15, 0.45, 0.25)), b),
                   B("Chest").box(0, -0.12 * b, 1.23, 0.26, 0.008, 0.12, C((0.85, 0.82, 0.72))),
                   B("Spine").box(0, -0.105 * b, 1.05, 0.28, 0.008, 0.18, C((0.85, 0.82, 0.72))),
                   B("Hips").box(0, -0.11 * b, 0.84, 0.3, 0.008, 0.21, C((0.85, 0.82, 0.72))), name_tag(B, b)))
char("NPC_Teller", "npc", "bank teller: burgundy blazer, white blouse, hair in a bun, name tag",
     dict(skin=SKIN[3], top=C((0.40, 0.10, 0.15)), inner=WHITE, legs=C((0.18, 0.18, 0.20)), shoes=BLACK, build=0.92),
     lambda B, b: (hair(B, "bun", HAIR["Black"]), open_front(B, WHITE, C((0.40, 0.10, 0.15)), b, to_hips=True), name_tag(B, b)))
char("NPC_Fence", "npc", "fence: brown waistcoat, rolled sleeves, flat cap, beard",
     dict(skin=SKIN[2], top=C((0.80, 0.74, 0.62)), legs=C((0.30, 0.30, 0.32)), shoes=C((0.2, 0.13, 0.08)),
          sleeve="rolled", brows=HAIR["Grey"], build=1.15),
     lambda B, b: (hair(B, "short", HAIR["Grey"]), beard(B, HAIR["Grey"]), hat(B, "flatcap", C((0.22, 0.20, 0.18))),
                   B("Chest").box(0, 0, 1.22, 0.39 * b, 0.24 * b, 0.19, C((0.35, 0.22, 0.12))),
                   B("Spine").box(0, 0, 1.03, 0.32 * b, 0.21 * b, 0.19, C((0.35, 0.22, 0.12))),
                   B("Chest").box(0, -0.122 * b, 1.22, 0.06, 0.006, 0.19, C((0.80, 0.74, 0.62))),
                   B("Spine").box(0, -0.107 * b, 1.03, 0.06, 0.006, 0.19, C((0.80, 0.74, 0.62)))))
char("NPC_Guard", "npc", "armored-truck guard: grey uniform, peaked cap, duty belt (not police blue)",
     dict(skin=SKIN[4], top=C((0.42, 0.43, 0.44)), legs=C((0.18, 0.18, 0.19)), shoes=BLACK, belt=BLACK, build=1.1),
     lambda B, b: (hair(B, "buzz", HAIR["Black"]), hat(B, "guardcap", C((0.30, 0.31, 0.32)), BLACK), collar(B, C((0.42, 0.43, 0.44)), b),
                   [B(f"{sd}UpperArm").box(s * 0.25, 0, 1.43 - 0.03, 0.08, 0.012 + 0.12 * b, 0.08, C((0.25, 0.26, 0.27))) for sd, s in (("Left", 1), ("Right", -1))],
                   B("Hips").box(-0.19 * b, 0, 0.88, 0.05, 0.1, 0.14, BLACK)))

# --- police: human cops and AI patrols share the uniform (GDD 5, 9.3)
def cop_kit(B, b):
    vest = C((0.10, 0.11, 0.13), 0.6)
    B("Chest").box(0, 0, 1.22, 0.39 * b, 0.245 * b, 0.21, vest)
    B("Spine").box(0, 0, 1.06, 0.32 * b, 0.215 * b, 0.16, vest)
    B("Chest").box(0.09, -0.124 * b, 1.33, 0.05, 0.006, 0.06, SILVER)          # badge (silver: gold is loot)
    B("Chest").box(-0.1, -0.124 * b, 1.30, 0.07, 0.006, 0.025, COP_NAVY)       # name strip
    B("Chest").box(-0.13, -0.11 * b, 1.38, 0.05, 0.04, 0.09, BLACK)            # shoulder radio
    B("Hips").box(-0.19 * b, 0, 0.87, 0.05, 0.1, 0.15, BLACK)                  # holster (right hip)
    B("Hips").box(0.19 * b, -0.04, 0.95, 0.04, 0.06, 0.06, BLACK)              # cuff pouch
    B("Hips").box(0.17 * b, 0.07, 0.93, 0.05, 0.05, 0.08, C((0.75, 0.75, 0.1)))   # taser (yellow grip)
    collar(B, COP_NAVY, b)
    for sd, s in (("Left", 1), ("Right", -1)):                                  # shoulder patches
        B(f"{sd}UpperArm").box(s * 0.24, 0, 1.40, 0.07, 0.125 * b, 0.07, COP_DARK)


COP = dict(top=COP_NAVY, legs=COP_DARK, shoes=BLACK, belt=BLACK, sleeve="short")
char("COP_Patrol", "cop", "patrol officer: navy shirt, black vest, silver badge, duty belt, peaked cap",
     spec_add(COP, skin=SKIN[1], build=1.08),
     lambda B, b: (hair(B, "short", HAIR["Brown"]), hat(B, "copcap", COP_NAVY, BLACK), cop_kit(B, b)))
char("COP_PatrolB", "cop", "patrol officer, no cap, hair in a bun",
     spec_add(COP, skin=SKIN[3], build=0.95),
     lambda B, b: (hair(B, "bun", HAIR["Black"]), cop_kit(B, b)))
char("COP_PatrolC", "cop", "patrol officer, cap, long sleeves, gloves",
     spec_add(COP, skin=SKIN[4], build=1.12, sleeve="long", gloves=BLACK),
     lambda B, b: (hair(B, "buzz", HAIR["Black"]), hat(B, "copcap", COP_NAVY, BLACK), cop_kit(B, b)))


# ---------------------------------------------------------------- assembly
def make_armature(name, coll, loc):
    arm = bpy.data.armatures.get(name) or bpy.data.armatures.new(name)
    ao = bpy.data.objects.new(name, arm)
    coll.objects.link(ao)
    ao.location = loc
    vl = bpy.context.view_layer
    for o in vl.objects:
        o.select_set(False)
    ao.select_set(True)
    vl.objects.active = ao
    bpy.ops.object.mode_set(mode='EDIT')
    for e in list(arm.edit_bones):
        arm.edit_bones.remove(e)
    for bn, (h, t, par) in BONES.items():
        e = arm.edit_bones.new(bn)
        e.head, e.tail = h, t
        if par:
            e.parent = arm.edit_bones[par]
            e.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')
    arm.display_type = 'STICK'
    ao.show_in_front = True
    return ao


def make_char(key, loc, sp, extras, coll):
    for o in list(coll.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    B = Body(key)
    build_body(B, sp)
    extras(B, sp.get("build", 1.0))
    objs = []
    for bone, p in B.parts.items():
        o = p.build(coll, (0, 0, 0))
        vg = o.vertex_groups.new(name=bone)
        vg.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
        objs.append(o)
    main = objs[0]
    with bpy.context.temp_override(active_object=main, selected_objects=objs, selected_editable_objects=objs):
        bpy.ops.object.join()
    main.name = main.data.name = f"CHR_{key}_Mesh"
    ao = make_armature(f"CHR_{key}", coll, loc)
    main.parent = ao
    main.location = (0, 0, 0)
    mod = main.modifiers.new("Armature", 'ARMATURE')
    mod.object = ao
    return ao, main


def build_all(y_row=-235.0, gap=2.2):
    root = get_coll("Characters")
    x = 0.0
    for key, group, desc, sp, extras in CAST:
        make_char(key, (x, y_row, 0), sp, extras, get_coll(key, root))
        x += gap


def report():
    out = []
    for key, group, desc, sp, extras in CAST:
        m = bpy.data.objects[f"CHR_{key}_Mesh"]
        vs = [v.co for v in m.data.vertices]
        out.append((key, round(max(v.z for v in vs), 3), round(max(v.x for v in vs) - min(v.x for v in vs), 2),
                    sum(len(p.vertices) - 2 for p in m.data.polygons), len(m.vertex_groups)))
    return out


build_all()
for r in report():
    print("%-14s top %.3f  span %.2f  tris %d  groups %d" % r)
