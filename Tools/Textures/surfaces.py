"""The game's surfaces, made from code (ROADMAP M25.2 / M25.3, GDD §14.14): every surface is a set of three maps that
tile without a seam, written to Assets/_Game/Art/Textures:
  <Name>_Color.png   colour (sRGB)
  <Name>_Normal.png  tangent-space normal, green up (Unity)
  <Name>_Mask.png    R metallic, G occlusion, B height (0..1), A smoothness (the URP Lit packing)
Decals and cut-outs (road paint, manhole, oil, leaves) carry their coverage in the colour map's alpha.
Run headless: blender --background --factory-startup --python Tools/Textures/surfaces.py [-- Name Name ...]
(Blender only supplies numpy and the PNG writer.) Each surface notes the size in metres of one tile: models are mapped
at real size (common.uv_box), so the material's tiling is 1 / that size. Original: nothing here is a photo or a scan."""
import bpy, os, sys, math
import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "_Game", "Art", "Textures")
os.makedirs(OUT, exist_ok=True)


# ------------------------------------------------------------------------------------------------ noise, all tileable

def rng(seed):
    return np.random.default_rng(seed)


def norm01(a, lo=1.0, hi=99.0):
    p0, p1 = np.percentile(a, [lo, hi])
    return np.clip((a - p0) / (p1 - p0 + 1e-9), 0.0, 1.0)


def _freq(n, sx=1.0, sy=1.0):
    f = np.fft.fftfreq(n) * n
    return np.sqrt((f[None, :] * sx) ** 2 + (f[:, None] * sy) ** 2)


def fbm(n, seed, slope=1.7, lo=1.0, hi=None, sx=1.0, sy=1.0):
    """Fractal noise, 0..1. slope: how fast fine detail fades (0 = white). lo / hi: the scales kept, in cycles per
    tile. sx / sy > 1 stretch the pattern along x / y (streaks)."""
    F = np.fft.fft2(rng(seed).standard_normal((n, n)))
    f = _freq(n, sx, sy)
    f[0, 0] = 1.0
    A = f ** (-slope)
    A[f < lo] = 0.0
    if hi is not None:
        A[f > hi] = 0.0
    A[0, 0] = 0.0
    return norm01(np.real(np.fft.ifft2(F * A)))


def blur(a, sigma, sx=1.0, sy=1.0):
    """Gaussian blur that wraps; sigma in pixels, sx / sy scale it per axis."""
    n = a.shape[0]
    f = np.fft.fftfreq(n)
    g = np.exp(-2.0 * (np.pi * sigma) ** 2 * ((f[None, :] * sx) ** 2 + (f[:, None] * sy) ** 2))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * g))


def cells(n, k, seed, jitter=1.0):
    """Voronoi with k x k cells: distance to the nearest point and to the second (in cell units) and the cell's id."""
    r = rng(seed)
    ox = 0.5 + (r.random((k, k)) - 0.5) * jitter
    oy = 0.5 + (r.random((k, k)) - 0.5) * jitter
    y, x = np.mgrid[0:n, 0:n]
    u = (x + 0.5) / n * k
    v = (y + 0.5) / n * k
    ci = np.floor(u).astype(np.int64)
    cj = np.floor(v).astype(np.int64)
    f1 = np.full((n, n), 9.0)
    f2 = np.full((n, n), 9.0)
    ident = np.zeros((n, n), np.int64)
    for dj in (-1, 0, 1):
        for di in (-1, 0, 1):
            jj = (cj + dj) % k
            ii = (ci + di) % k
            d = np.hypot((ci + di + ox[jj, ii]) - u, (cj + dj + oy[jj, ii]) - v)
            closer = d < f1
            f2 = np.where(closer, f1, np.minimum(f2, d))
            ident = np.where(closer, jj * k + ii, ident)
            f1 = np.where(closer, d, f1)
    return f1, f2, ident


def hash01(ident, seed):
    """A fixed random 0..1 per id."""
    table = rng(seed).random(int(ident.max()) + 1)
    return table[ident]


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-12), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def grid(n):
    y, x = np.mgrid[0:n, 0:n]
    return (x + 0.5) / n, (y + 0.5) / n


def rgb(c):
    return np.array(c, np.float64)[None, None, :]


def mix(a, b, t):
    t = t[..., None] if np.ndim(t) == 2 else t
    return a * (1.0 - t) + b * t


def tint(n, colour):
    return np.ones((n, n, 3)) * rgb(colour)


# ------------------------------------------------------------------------------------------------ maps and files

def normal_map(height_m, tile_m, strength=1.0):
    """Normals from a height field in metres over a tile `tile_m` metres wide."""
    n = height_m.shape[0]
    k = strength * n / tile_m
    dx = (np.roll(height_m, -1, 1) - np.roll(height_m, 1, 1)) * 0.5 * k
    dy = (np.roll(height_m, -1, 0) - np.roll(height_m, 1, 0)) * 0.5 * k
    l = np.sqrt(dx * dx + dy * dy + 1.0)
    return np.dstack([-dx / l * 0.5 + 0.5, -dy / l * 0.5 + 0.5, 1.0 / l * 0.5 + 0.5])


def cavity(height_m, depth_m, radius=6.0):
    """Occlusion from the height field: 1 in the open, darker in pits and joints."""
    return np.clip(1.0 - (blur(height_m, radius) - height_m) / depth_m, 0.0, 1.0)


def save(name, suffix, a, data):
    a = np.clip(np.asarray(a, np.float32), 0.0, 1.0)
    if a.ndim == 2:
        a = np.dstack([a, a, a])
    if a.shape[2] == 3:
        a = np.dstack([a, np.ones(a.shape[:2], np.float32)])
    h, w = a.shape[:2]
    img = bpy.data.images.new(name + suffix, w, h, alpha=True, is_data=data)
    img.alpha_mode = 'CHANNEL_PACKED'
    img.pixels.foreach_set(np.ascontiguousarray(a, np.float32).ravel())
    img.filepath_raw = os.path.join(OUT, f"{name}_{suffix}.png")
    img.file_format = 'PNG'
    img.save()
    bpy.data.images.remove(img)


def write(name, colour, height_m, tile_m, smoothness, metallic=0.0, occlusion=None, alpha=None, normal_strength=1.0,
          height_range=None):
    n = height_m.shape[0]
    if alpha is not None:
        colour = np.dstack([colour, alpha])
    save(name, "Color", colour, False)
    save(name, "Normal", normal_map(height_m, tile_m, normal_strength), True)
    lo, hi = height_range if height_range else (float(height_m.min()), float(height_m.max()))
    h01 = (height_m - lo) / (hi - lo + 1e-9)
    occ = occlusion if occlusion is not None else np.ones((n, n))
    met = metallic if np.ndim(metallic) == 2 else np.full((n, n), float(metallic))
    save(name, "Mask", np.dstack([met, occ, h01, smoothness]), True)
    print("SURFACE", name, f"{n}px", f"{tile_m} m")


# ------------------------------------------------------------------------------------------------ the surfaces

def asphalt():
    """Road. One tile is 4 m."""
    n, tile = 1024, 4.0
    macro = fbm(n, 11, 2.0, 1, 6)
    f1, f2, ident = cells(n, 150, 12)
    stone = smooth(0.50, 0.22, f1)
    shade = hash01(ident, 13)
    grain = fbm(n, 14, 0.6, 40, 400)
    c1, c2, _ = cells(n, 5, 15)
    crack = smooth(0.012, 0.003, c2 - c1 + (fbm(n, 16, 1.2, 8, 80) - 0.5) * 0.03) * smooth(0.60, 0.72, fbm(n, 17, 2.0, 1, 4))
    stain = smooth(0.66, 0.86, fbm(n, 18, 2.2, 1, 5))
    wear = fbm(n, 19, 2.0, 1, 3, sx=1.0, sy=6.0)   # tyre lanes run along v

    col = tint(n, (0.335, 0.335, 0.345))
    col = col * (0.95 + 0.10 * macro[..., None])
    col = mix(col, col * 0.55, (1 - stone) * 0.55)                                 # the binder between the stones
    col = col * (1.0 + ((shade - 0.5) * 0.50 * stone)[..., None])                    # each stone its own grey
    col = mix(col, col * rgb((1.10, 1.04, 0.94)), ((shade > 0.86) * stone * 0.8))   # a few warm ones
    col = col * (0.93 + 0.14 * grain[..., None])
    col = mix(col, col * 0.82, stain * 0.35)
    col = mix(col, col * 1.10, smooth(0.6, 0.9, wear) * 0.35)
    col = mix(col, tint(n, (0.07, 0.07, 0.075)), crack * 0.9)

    height = stone * 0.0016 + grain * 0.0006 - crack * 0.005
    smoothness = np.clip(0.22 + stain * 0.12 + (1 - stone) * 0.05 - grain * 0.06, 0, 1)
    occ = np.clip(1.0 - crack * 0.7 - (1 - stone) * 0.12, 0, 1)
    write("Asphalt", col, height, tile, smoothness, 0.0, occ, height_range=(-0.005, 0.0025))


def concrete():
    """Pavement slabs. One tile is 3 m: 2 x 2 slabs of 1.5 m with tooled joints."""
    n, tile = 1024, 3.0
    u, v = grid(n)
    su, sv = (u * 2.0) % 1.0, (v * 2.0) % 1.0
    edge = np.minimum(np.minimum(su, 1 - su), np.minimum(sv, 1 - sv)) * 1.5      # metres to the nearest joint
    wob = (fbm(n, 21, 1.0, 6, 60) - 0.5) * 0.004
    joint = smooth(0.0065, 0.0025, edge + wob)
    lip = smooth(0.035, 0.008, edge)                                           # the tooled, rounded border
    slab = (np.floor(u * 2) + np.floor(v * 2) * 2).astype(np.int64)
    tone = hash01(slab, 22)
    macro = fbm(n, 23, 2.1, 1, 6)
    grain = fbm(n, 24, 0.5, 50, 500)
    broom = fbm(n, 25, 0.4, 30, 400, sx=0.06, sy=1.0)                           # brushed across the slab
    p1, _, pid = cells(n, 120, 26)
    pit = smooth(0.30, 0.10, p1) * (hash01(pid, 27) > 0.90)
    c1, c2, _ = cells(n, 3, 28)
    crack = smooth(0.006, 0.002, c2 - c1 + (fbm(n, 29, 1.2, 8, 80) - 0.5) * 0.015) * smooth(0.70, 0.80, fbm(n, 30, 2.0, 1, 3))
    stain = smooth(0.60, 0.85, fbm(n, 31, 2.3, 1, 5))
    gum = smooth(0.15, 0.09, cells(n, 14, 32)[0]) * (hash01(cells(n, 14, 32)[2], 33) > 0.93)

    col = tint(n, (0.615, 0.605, 0.575))
    col = col * (0.93 + 0.10 * tone[..., None]) * (0.92 + 0.16 * macro[..., None])
    col = col * (0.95 + 0.10 * grain[..., None]) * (0.97 + 0.06 * broom[..., None])
    col = mix(col, col * rgb((0.80, 0.78, 0.74)), stain * 0.55)
    col = mix(col, col * 0.80, smooth(0.10, 0.0, edge) * 0.55)                  # dirt gathers along the joints
    col = mix(col, col * 0.62, pit * 0.8)
    col = mix(col, tint(n, (0.20, 0.20, 0.20)), gum * 0.45)                       # old gum
    col = mix(col, tint(n, (0.17, 0.165, 0.155)), np.maximum(joint, crack * 0.9))

    height = -joint * 0.007 - lip * 0.0025 - pit * 0.0015 - crack * 0.003 + broom * 0.0004 + grain * 0.0003
    smoothness = np.clip(0.24 + stain * 0.10 - grain * 0.08 - joint * 0.15 + gum * 0.2, 0, 1)
    occ = np.clip(1.0 - joint * 0.75 - crack * 0.5 - pit * 0.3, 0, 1)
    write("Concrete", col, height, tile, smoothness, 0.0, occ, height_range=(-0.010, 0.001))


def granite():
    """Kerb stone. One tile is 1 m."""
    n, tile = 512, 1.0
    f1, f2, ident = cells(n, 110, 41)
    kind = hash01(ident, 42)
    col = tint(n, (0.60, 0.60, 0.60))
    col = mix(col, tint(n, (0.80, 0.79, 0.77)), (kind > 0.45).astype(float))
    col = mix(col, tint(n, (0.24, 0.24, 0.25)), (kind > 0.80).astype(float))
    col = mix(col, tint(n, (0.66, 0.56, 0.52)), (kind < 0.12).astype(float))
    col = np.dstack([blur(col[..., i], 0.8) for i in range(3)])
    macro = fbm(n, 43, 2.0, 1, 5)
    col = col * (0.88 + 0.20 * macro[..., None])
    dirt = smooth(0.55, 0.85, fbm(n, 44, 2.2, 1, 4))
    col = mix(col, col * 0.7, dirt * 0.5)
    height = (1 - smooth(0.0, 0.12, f2 - f1)) * -0.0004 + fbm(n, 45, 0.8, 20, 200) * 0.0005
    smoothness = np.clip(0.34 + (kind > 0.80) * 0.15 - dirt * 0.12, 0, 1)
    write("Granite", col, height, tile, smoothness, 0.0, None, height_range=(-0.001, 0.001))


def _stone(n, seed, base):
    macro = fbm(n, seed, 2.1, 1, 6)
    cloud = fbm(n, seed + 1, 1.6, 4, 40)
    grain = fbm(n, seed + 2, 0.5, 60, 500)
    p1, _, pid = cells(n, 160, seed + 3)
    pore = smooth(0.34, 0.12, p1) * (hash01(pid, seed + 4) > 0.80)
    streak = smooth(0.45, 0.95, fbm(n, seed + 5, 1.9, 1, 60, sx=0.35, sy=7.0))     # rain runs down the face
    col = tint(n, base)
    col = col * (0.96 + 0.07 * macro[..., None]) * (0.95 + 0.10 * cloud[..., None]) * (0.97 + 0.06 * grain[..., None])
    col = mix(col, col * rgb((1.03, 0.99, 0.90)), smooth(0.5, 0.9, cloud) * 0.5)   # warmer veins
    col = mix(col, col * rgb((0.80, 0.79, 0.76)), streak * 0.14)      # faint: the big runs come from the Grime detail map
    col = mix(col, col * 0.66, pore * 0.8)
    height = -pore * 0.0012 + grain * 0.0003 + cloud * 0.0004
    smoothness = np.clip(0.26 + cloud * 0.08 - grain * 0.06 - streak * 0.06, 0, 1)
    return col, height, smoothness, pore


def limestone():
    """Dressed stone blocks. One tile is 2.4 m: six courses of 0.4 m, blocks 1.2 m long, half-lapped."""
    n, tile = 1024, 2.4
    u, v = grid(n)
    row = np.floor(v * 6).astype(np.int64)
    bu = (u * 2.0 + (row % 2) * 0.5) % 2.0
    block = (np.floor(bu) + row * 2).astype(np.int64)
    fu, fv = bu % 1.0, (v * 6.0) % 1.0
    edge = np.minimum(np.minimum(fu, 1 - fu) * 1.2, np.minimum(fv, 1 - fv) * 0.4)   # metres to the block's edge
    wob = (fbm(n, 51, 1.0, 8, 80) - 0.5) * 0.003
    joint = smooth(0.0050, 0.0018, edge + wob)
    round_ = smooth(0.022, 0.004, edge)
    col, height, smoothness, pore = _stone(n, 52, (0.795, 0.755, 0.675))
    tone = hash01(block, 58)
    col = col * (0.91 + 0.14 * tone[..., None])
    col = mix(col, col * rgb((0.98, 1.0, 1.04)), (tone > 0.7).astype(float) * 0.5)
    col = mix(col, col * 0.78, smooth(0.05, 0.0, edge) * 0.5)
    col = mix(col, tint(n, (0.36, 0.34, 0.31)), joint)
    height = height - joint * 0.006 - round_ * 0.003
    smoothness = np.clip(smoothness - joint * 0.15, 0, 1)
    occ = np.clip(1.0 - joint * 0.7 - pore * 0.2, 0, 1)
    write("Limestone", col, height, tile, smoothness, 0.0, occ, height_range=(-0.010, 0.001))


def limestone_plain():
    """The same stone with no joints, for columns, steps and mouldings. One tile is 2 m."""
    n, tile = 1024, 2.0
    col, height, smoothness, pore = _stone(n, 62, (0.800, 0.762, 0.685))
    write("LimestonePlain", col, height, tile, smoothness, 0.0, np.clip(1.0 - pore * 0.2, 0, 1), height_range=(-0.002, 0.001))


def brick():
    """Brick wall. One tile is 1.8 m: 8 bricks by 24 courses, half-lapped."""
    n, tile = 1024, 1.8
    u, v = grid(n)
    row = np.floor(v * 24).astype(np.int64)
    bu = (u * 8.0 + (row % 2) * 0.5) % 8.0
    brick_id = (np.floor(bu) + row * 8).astype(np.int64)
    fu, fv = bu % 1.0, (v * 24.0) % 1.0
    edge = np.minimum(np.minimum(fu, 1 - fu) * 0.225, np.minimum(fv, 1 - fv) * 0.075)
    wob = (fbm(n, 71, 0.9, 10, 120) - 0.5) * 0.005
    mortar = smooth(0.0065, 0.0030, edge + wob)
    round_ = smooth(0.012, 0.004, edge + wob)
    tone = hash01(brick_id, 72)
    hue = hash01(brick_id, 73)
    face = fbm(n, 74, 1.2, 12, 300)
    grain = fbm(n, 75, 0.4, 80, 500)
    p1, _, pid = cells(n, 170, 76)
    pit = smooth(0.30, 0.10, p1) * (hash01(pid, 77) > 0.86)
    macro = fbm(n, 78, 2.2, 1, 5)
    streak = smooth(0.5, 0.95, fbm(n, 79, 1.9, 1, 60, sx=0.4, sy=6.0))

    b = tint(n, (0.560, 0.270, 0.200))
    b = mix(b, tint(n, (0.640, 0.340, 0.230)), smooth(0.55, 0.95, hue))          # orange
    b = mix(b, tint(n, (0.450, 0.215, 0.185)), smooth(0.45, 0.05, hue))          # plum
    b = mix(b, tint(n, (0.270, 0.170, 0.155)), (tone > 0.93).astype(float))      # over-burnt
    b = b * (0.80 + 0.36 * tone[..., None]) * (0.90 + 0.20 * face[..., None]) * (0.96 + 0.08 * grain[..., None])
    b = mix(b, b * 0.62, pit * 0.8)
    m = tint(n, (0.640, 0.620, 0.580)) * (0.90 + 0.20 * fbm(n, 80, 0.6, 40, 400)[..., None])
    col = mix(b, m, mortar)
    col = col * (0.90 + 0.18 * macro[..., None])
    col = mix(col, col * rgb((0.72, 0.72, 0.72)), streak * 0.15)                 # soot runs

    height = -mortar * 0.0045 - round_ * 0.0015 + (face - 0.5) * 0.0012 * (1 - mortar) - pit * 0.001
    smoothness = np.clip(0.17 + (tone > 0.93) * 0.15 - mortar * 0.09 - grain * 0.05, 0, 1)
    occ = np.clip(1.0 - mortar * 0.45 - pit * 0.2, 0, 1)
    write("Brick", col, height, tile, smoothness, 0.0, occ, height_range=(-0.0075, 0.001))


def plaster():
    """Painted render for upper walls. One tile is 2.5 m."""
    n, tile = 512, 2.5
    macro = fbm(n, 91, 2.2, 1, 5)
    trowel = fbm(n, 92, 1.5, 6, 80, sx=0.5, sy=1.0)
    grain = fbm(n, 93, 0.5, 40, 250)
    streak = smooth(0.5, 0.95, fbm(n, 94, 1.9, 1, 40, sx=0.35, sy=7.0))
    col = tint(n, (0.800, 0.770, 0.700)) * (0.92 + 0.14 * macro[..., None]) * (0.97 + 0.06 * trowel[..., None])
    col = mix(col, col * rgb((0.76, 0.75, 0.72)), streak * 0.15)
    height = trowel * 0.0012 + grain * 0.0004
    smoothness = np.clip(0.20 + trowel * 0.06 - grain * 0.05, 0, 1)
    write("Plaster", col, height, tile, smoothness, 0.0, None, height_range=(0.0, 0.0018))


def bronze():
    """Aged bronze for doors, lamps, letters and rails. One tile is 1 m."""
    n, tile = 512, 1.0
    macro = fbm(n, 101, 2.0, 1, 6)
    brushed = fbm(n, 102, 0.3, 30, 250, sx=0.04, sy=1.0)
    patina = smooth(0.70, 0.96, fbm(n, 103, 1.8, 2, 30, sx=0.8, sy=1.6))
    col = tint(n, (0.330, 0.215, 0.115)) * (0.85 + 0.30 * macro[..., None]) * (0.95 + 0.10 * brushed[..., None])
    col = mix(col, tint(n, (0.200, 0.300, 0.250)), patina * 0.30)
    height = brushed * 0.00015 - patina * 0.0002
    smoothness = np.clip(0.62 + (macro - 0.5) * 0.16 - patina * 0.30 - brushed * 0.06, 0, 1)
    metallic = np.clip(1.0 - patina * 0.45, 0, 1)
    write("Bronze", col, height, tile, smoothness, metallic, None, height_range=(-0.0002, 0.0002))


def painted_metal():
    """Dark painted steel for lamp posts, signals, railings, bins. One tile is 1 m."""
    n, tile = 512, 1.0
    peel = fbm(n, 111, 1.0, 20, 120)
    macro = fbm(n, 112, 2.0, 1, 5)
    f1, _, ident = cells(n, 40, 113)
    chip = smooth(0.30, 0.14, f1 + (fbm(n, 114, 1.0, 20, 200) - 0.5) * 0.25) * (hash01(ident, 115) > 0.93)
    dust = smooth(0.5, 0.9, fbm(n, 116, 2.0, 1, 8, sx=0.5, sy=4.0))
    col = tint(n, (0.085, 0.105, 0.100)) * (0.85 + 0.30 * macro[..., None])
    col = mix(col, tint(n, (0.30, 0.28, 0.25)), dust * 0.30)
    col = mix(col, tint(n, (0.40, 0.33, 0.27)), chip)
    height = peel * 0.00025 - chip * 0.0004
    smoothness = np.clip(0.52 - dust * 0.28 - chip * 0.2 + (macro - 0.5) * 0.1, 0, 1)
    write("PaintedMetal", col, height, tile, smoothness, chip * 0.9, None, height_range=(-0.0004, 0.00025))


def tread():
    """Tyre tread: U runs round the tyre (one tile is 0.22 m of it), V across its width."""
    n, tile = 512, 0.22
    u, v = grid(n)
    groove = np.zeros((n, n))
    for c in (0.30, 0.50, 0.70):                                                # three channels round the tyre
        groove = np.maximum(groove, smooth(0.030, 0.018, np.abs(v - c)))
    zig = (u * 4.0 + np.abs(v - 0.5) * 3.0) % 1.0                                # angled sipes on the blocks
    sipe = smooth(0.10, 0.05, np.abs(zig - 0.5)) * (np.abs(v - 0.5) > 0.21)
    cut = smooth(0.06, 0.03, np.abs(((u * 8.0) % 1.0) - 0.5)) * (np.abs(v - 0.5) < 0.19) * (np.abs(v - 0.5) > 0.02)
    low = np.clip(np.maximum(groove, np.maximum(sipe, cut * 0.7)), 0, 1)
    grain = fbm(n, 121, 0.5, 40, 250)
    col = tint(n, (0.075, 0.075, 0.078)) * (0.85 + 0.30 * grain[..., None])
    col = mix(col, col * 0.55, low)
    col = mix(col, tint(n, (0.20, 0.18, 0.15)), smooth(0.55, 0.9, fbm(n, 122, 2.0, 1, 8)) * 0.25)   # road dust
    height = -low * 0.006 + grain * 0.0002
    write("Tread", col, height, tile, np.clip(0.30 - low * 0.1 - grain * 0.08, 0, 1), 0.0, np.clip(1 - low * 0.6, 0, 1),
          height_range=(-0.006, 0.0002))


def weave():
    """Woven cloth, white so the material's colour tints it. One tile is 2 cm."""
    n, tile = 256, 0.02
    u, v = grid(n)
    k = 16.0
    warp = np.sin(u * k * 2 * np.pi) * 0.5 + 0.5
    weft = np.sin(v * k * 2 * np.pi) * 0.5 + 0.5
    over = (np.floor(u * k) + np.floor(v * k)) % 2
    thread = np.where(over > 0, warp, weft)
    fuzz = fbm(n, 131, 0.4, 20, 120)
    col = tint(n, (0.90, 0.90, 0.90)) * (0.80 + 0.20 * thread[..., None]) * (0.93 + 0.14 * fuzz[..., None])
    height = thread * 0.00025 + fuzz * 0.00005
    write("Weave", col, height, tile, np.clip(0.18 + thread * 0.08, 0, 1), 0.0, 0.75 + 0.25 * thread, height_range=(0, 0.0003))


def bark():
    """Tree bark. One tile is 1 m; the furrows run up the trunk."""
    n, tile = 512, 1.0
    ridge = fbm(n, 201, 1.1, 5, 90, sx=1.0, sy=0.16)
    fine = fbm(n, 202, 0.6, 30, 250)
    furrow = smooth(0.55, 0.30, ridge)
    moss = smooth(0.62, 0.9, fbm(n, 203, 2.0, 1, 6))
    col = mix(tint(n, (0.36, 0.30, 0.24)), tint(n, (0.13, 0.10, 0.08)), furrow) * (0.85 + 0.30 * fine[..., None])
    col = mix(col, tint(n, (0.24, 0.30, 0.16)), moss * 0.25)
    height = ridge * 0.008 + fine * 0.001
    write("Bark", col, height, tile, np.clip(0.10 + fine * 0.06, 0, 1), 0.0, np.clip(1.0 - furrow * 0.5, 0, 1), height_range=(0.0, 0.009))


def grime():
    """Large, soft variation laid over a surface as a detail map (grey 0.5 changes nothing). One tile is 12 m."""
    n = 512
    a = fbm(n, 141, 2.0, 1, 10)
    b = fbm(n, 142, 1.6, 3, 40)
    s = smooth(0.5, 1.0, fbm(n, 143, 1.9, 1, 40, sx=0.4, sy=6.0))
    val = 0.5 + (a - 0.5) * 0.22 + (b - 0.5) * 0.10 - s * 0.14
    col = np.dstack([val * 1.01, val, val * 0.985])
    save("Grime", "Color", col, False)
    print("SURFACE Grime 512px 12 m")


# ------------------------------------------------------------------------------------------------ decals and cut-outs

def _paint(name, colour, seed):
    """Road paint: coverage in alpha, worn thin by tyres and cracked."""
    n = 512
    wear = fbm(n, seed, 1.5, 2, 60)
    fine = fbm(n, seed + 1, 0.6, 40, 250)
    c1, c2, _ = cells(n, 7, seed + 2)
    crack = smooth(0.05, 0.015, c2 - c1)
    cover = smooth(0.18, 0.42, wear * 0.75 + fine * 0.35) * (1 - crack * 0.9)
    u, v = grid(n)
    side = np.minimum(np.minimum(u, 1 - u), np.minimum(v, 1 - v))
    cover = cover * smooth(0.0, 0.035, side + (fine - 0.5) * 0.03)
    col = tint(n, colour) * (0.82 + 0.22 * wear[..., None])
    save(name, "Color", np.dstack([col, cover * 0.94]), False)
    print("DECAL", name)


def manhole():
    """A cast-iron cover, 0.8 m across, with its own pattern (no maker's mark)."""
    n, tile = 512, 0.8
    u, v = grid(n)
    x, y = (u - 0.5) * 2, (v - 0.5) * 2
    r = np.hypot(x, y)
    a = np.arctan2(y, x)
    disc = smooth(0.985, 0.965, r)
    frame = smooth(0.80, 0.82, r) * disc
    gap = smooth(0.012, 0.004, np.abs(r - 0.80))
    studs = smooth(0.34, 0.20, np.hypot(((x * 9) % 1.0) - 0.5, ((y * 9) % 1.0) - 0.5)) * (r < 0.76) * (r > 0.30)
    rays = smooth(0.25, 0.10, np.abs(((a / (2 * np.pi) * 16) % 1.0) - 0.5)) * (r < 0.27) * (r > 0.07)
    hub = smooth(0.07, 0.05, r)
    ring = smooth(0.012, 0.004, np.abs(r - 0.285))
    raised = np.clip(studs + rays + hub + ring + frame * 0.5, 0, 1)
    rust = fbm(n, 151, 1.8, 2, 40)
    grain = fbm(n, 152, 0.5, 40, 250)
    col = tint(n, (0.165, 0.160, 0.158)) * (0.80 + 0.40 * grain[..., None])
    col = mix(col, tint(n, (0.30, 0.20, 0.14)), smooth(0.55, 0.9, rust) * 0.45)
    col = mix(col, col * 1.5, raised * 0.5)                                       # polished by tyres where it stands proud
    col = mix(col, tint(n, (0.04, 0.04, 0.04)), gap)
    height = raised * 0.004 - gap * 0.008 + grain * 0.0003
    save("Manhole", "Color", np.dstack([col, disc]), False)
    save("Manhole", "Normal", normal_map(height, tile, 1.0), True)
    smoothness = np.clip(0.30 + raised * 0.30 - smooth(0.55, 0.9, rust) * 0.2, 0, 1)
    save("Manhole", "Mask", np.dstack([np.full((n, n), 0.9), 1 - gap * 0.7, raised, smoothness]), True)
    print("DECAL Manhole")


def oil():
    """A dark stain with soft edges."""
    n = 256
    u, v = grid(n)
    r = np.hypot(u - 0.5, v - 0.5) * 2
    blot = smooth(0.95, 0.25, r + (fbm(n, 161, 1.6, 2, 30) - 0.5) * 0.7)
    col = tint(n, (0.05, 0.05, 0.055))
    save("Oil", "Color", np.dstack([col, blot * 0.62]), False)
    print("DECAL Oil")


def leaves():
    """A cluster of leaves for tree cards: colour with a cut-out in alpha."""
    n = 512
    r = rng(171)
    col = np.zeros((n, n, 3))
    alpha = np.zeros((n, n))
    depth = np.zeros((n, n))
    y, x = np.mgrid[0:n, 0:n]
    x = (x + 0.5) / n
    y = (y + 0.5) / n
    for i in range(150):
        cx, cy = 0.5 + (r.random() - 0.5) * 0.80, 0.5 + (r.random() - 0.5) * 0.80
        if math.hypot(cx - 0.5, cy - 0.5) > 0.43:
            continue
        ang = r.random() * math.pi * 2
        ln, wd = 0.085 + r.random() * 0.05, 0.030 + r.random() * 0.018
        ca, sa = math.cos(ang), math.sin(ang)
        lx = ((x - cx) * ca + (y - cy) * sa) / ln
        ly = (-(x - cx) * sa + (y - cy) * ca) / wd
        shape = (np.abs(lx) < 1) * (np.abs(ly) < np.clip(1 - lx * lx, 0, 1) ** 0.75 * (0.75 + 0.25 * (1 - lx)))
        z = r.random()
        put = shape * (z >= depth)
        g = 0.55 + r.random() * 0.45
        base = np.array([0.13 + 0.10 * r.random(), 0.30 + 0.16 * r.random(), 0.07 + 0.06 * r.random()]) * g
        vein = 1.0 - 0.25 * np.exp(-(ly * 6) ** 2)                              # the midrib
        shade = (0.80 + 0.20 * (lx * 0.5 + 0.5)) * vein
        col = np.where(put[..., None] > 0, base[None, None, :] * shade[..., None], col)
        alpha = np.maximum(alpha, shape.astype(float))
        depth = np.where(put > 0, z, depth)
    col = col * (0.55 + 0.45 * depth[..., None])                                # the ones underneath are in shade
    fill = np.array([0.14, 0.28, 0.08])
    col = np.where(alpha[..., None] > 0, col, fill[None, None, :])               # no dark fringe when filtered
    save("Leaves", "Color", np.dstack([col, alpha]), False)
    print("CUTOUT Leaves")


SURFACES = {
    "Asphalt": asphalt, "Concrete": concrete, "Granite": granite, "Limestone": limestone, "LimestonePlain": limestone_plain,
    "Brick": brick, "Plaster": plaster, "Bark": bark, "Bronze": bronze, "PaintedMetal": painted_metal, "Tread": tread, "Weave": weave,
    "Grime": grime, "PaintWhite": lambda: _paint("PaintWhite", (0.86, 0.86, 0.83), 181),
    "PaintYellow": lambda: _paint("PaintYellow", (0.86, 0.66, 0.14), 191), "Manhole": manhole, "Oil": oil, "Leaves": leaves,
}

if __name__ == "__main__":
    wanted = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for name, make in SURFACES.items():
        if not wanted or name in wanted:
            make()
    print("DONE")
