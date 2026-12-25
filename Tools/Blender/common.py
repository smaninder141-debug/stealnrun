"""Shared helpers for the Steal and Run model scripts (run headless: blender --background --factory-startup --python <script>).
Every model is made from code, so it is original and can be rebuilt; outputs go to Assets/_Game/Art/Models as FBX.
Blender axes: Z up, the model faces -Y. Units are metres."""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "_Game", "Art", "Models")


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name):
    """A named slot; Unity assigns its own URP material to each slot by name and order."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    return m


def finish(obj, mats, smooth=True):
    for m in mats:
        obj.data.materials.append(material(m))
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    return obj


def mesh_object(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def tube(bm, a, b, ra, rb, segments=10, mat=0, cap=True, squash=(1.0, 1.0)):
    """A tapered tube from point a (radius ra) to point b (radius rb). squash scales the cross-section (x, y)."""
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    side = axis.cross(Vector((0, 0, 1)) if abs(axis.z) < 0.9 else Vector((1, 0, 0))).normalized()
    up = axis.cross(side).normalized()
    rings = []
    for centre, r in ((a, ra), (b, rb)):
        ring = []
        for i in range(segments):
            t = 2 * math.pi * i / segments
            v = centre + side * math.cos(t) * r * squash[0] + up * math.sin(t) * r * squash[1]
            ring.append(bm.verts.new(v))
        rings.append(ring)
    faces = []
    for i in range(segments):
        j = (i + 1) % segments
        faces.append(bm.faces.new((rings[0][i], rings[0][j], rings[1][j], rings[1][i])))
    if cap:
        faces.append(bm.faces.new(list(reversed(rings[0]))))
        faces.append(bm.faces.new(rings[1]))
    for f in faces:
        f.material_index = mat
    return faces


def loft(bm, rings, segments=12, mat=0, cap_bottom=True, cap_top=True):
    """A smooth body through cross-sections: rings is a list of (z, half_width_x, half_depth_y, x_offset, y_offset),
    each an ellipse at height z. Gives torsos and limbs one continuous skin instead of stacked tubes."""
    loops = []
    for (z, rx, ry, ox, oy) in rings:
        loop = []
        for i in range(segments):
            t = 2 * math.pi * i / segments
            loop.append(bm.verts.new((ox + math.cos(t) * rx, oy + math.sin(t) * ry, z)))
        loops.append(loop)
    faces = []
    for a, b in zip(loops, loops[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    if cap_bottom:
        faces.append(bm.faces.new(list(reversed(loops[0]))))
    if cap_top:
        faces.append(bm.faces.new(loops[-1]))
    for f in faces:
        f.material_index = mat
    return faces


def limb(bm, points, segments=10, mat=0):
    """A smooth limb along a path: points is a list of ((x, y, z), radius); each ring is perpendicular to the path."""
    loops = []
    for k, (p, r) in enumerate(points):
        p = Vector(p)
        a = Vector(points[max(0, k - 1)][0]); b = Vector(points[min(len(points) - 1, k + 1)][0])
        axis = (b - a).normalized()
        side = axis.cross(Vector((0, 1, 0)) if abs(axis.y) < 0.9 else Vector((1, 0, 0))).normalized()
        up = axis.cross(side).normalized()
        loops.append([bm.verts.new(p + (side * math.cos(2 * math.pi * i / segments) + up * math.sin(2 * math.pi * i / segments)) * r)
                      for i in range(segments)])
    faces = []
    for a, b in zip(loops, loops[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            faces.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    faces.append(bm.faces.new(list(reversed(loops[0]))))
    faces.append(bm.faces.new(loops[-1]))
    for f in faces:
        f.material_index = mat
    return faces


def blob(bm, centre, size, mat=0, rings=8, segments=12, flatten_bottom=0.0):
    """A squashed sphere (ellipsoid) of full size (x, y, z) at centre."""
    cx, cy, cz = centre
    sx, sy, sz = (s * 0.5 for s in size)
    verts = []
    for r in range(rings + 1):
        phi = math.pi * r / rings
        row = []
        for s in range(segments):
            th = 2 * math.pi * s / segments
            z = math.cos(phi)
            if z < -1 + flatten_bottom * 2:
                z = -1 + flatten_bottom * 2
            row.append(bm.verts.new((cx + sx * math.sin(phi) * math.cos(th), cy + sy * math.sin(phi) * math.sin(th), cz + sz * z)))
        verts.append(row)
    faces = []
    for r in range(rings):
        for s in range(segments):
            t = (s + 1) % segments
            quad = [verts[r][s], verts[r][t], verts[r + 1][t], verts[r + 1][s]]
            try:
                f = bm.faces.new(quad)
                f.material_index = mat
                faces.append(f)
            except ValueError:
                pass
    bmesh.ops.remove_doubles(bm, verts=[v for row in verts for v in row], dist=1e-5)
    return faces


def box(bm, centre, size, mat=0, bevel=0.0):
    """An axis-aligned box of full size at centre, optionally with bevelled edges."""
    res = bmesh.ops.create_cube(bm, size=1.0)
    vs = res["verts"]
    for v in vs:
        v.co = Vector((v.co.x * size[0] + centre[0], v.co.y * size[1] + centre[1], v.co.z * size[2] + centre[2]))
    faces = list({f for v in vs for f in v.link_faces})
    for f in faces:
        f.material_index = mat          # before bevelling: the new faces inherit it
    if bevel > 0:
        edges = list({e for v in vs for e in v.link_edges})
        res = bmesh.ops.bevel(bm, geom=edges, offset=bevel, segments=2, affect='EDGES', profile=0.5)
        for f in res.get("faces", []):
            f.material_index = mat
    return faces


def set_origin(obj, point):
    """Moves the object's origin (its pivot in Unity) to point, keeping the mesh where it is."""
    p = Vector(point)
    obj.data.transform(Matrix.Translation(-p))
    obj.location = obj.location + p


def recalc_normals(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()


def export(name, objects):
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        mesh_smooth_type='FACE', add_leaf_bones=False, use_mesh_modifiers=True)
    print("EXPORTED", path, sum(len(o.data.polygons) for o in objects if o.type == 'MESH'), "faces")


PREVIEW_COLOURS = {"Cloth": (0.25, 0.4, 0.75, 1), "Shoe": (0.08, 0.08, 0.09, 1), "Skin": (0.85, 0.66, 0.52, 1),
                   "Hair": (0.18, 0.12, 0.08, 1), "Eye": (0.05, 0.05, 0.06, 1), "Paint": (0.75, 0.15, 0.12, 1),
                   "Glass": (0.12, 0.16, 0.2, 1), "Trim": (0.07, 0.07, 0.08, 1), "Light": (1, 0.95, 0.75, 1),
                   "Tail": (0.8, 0.08, 0.06, 1), "Tyre": (0.05, 0.05, 0.05, 1), "Rim": (0.6, 0.62, 0.65, 1),
                   "Metal": (0.22, 0.23, 0.25, 1), "Grip": (0.1, 0.09, 0.08, 1), "Canvas": (0.2, 0.22, 0.18, 1),
                   "Strap": (0.1, 0.1, 0.1, 1)}


def preview(path, distance=4.0, height=1.0, target=(0, 0, 0.9), angles=(-35, 0, 200), size=(900, 600)):
    """A quick Workbench render from several angles side by side, to look at a model without Unity."""
    import bpy
    for m in bpy.data.materials:
        m.diffuse_color = PREVIEW_COLOURS.get(m.name.split(".")[0], (0.6, 0.6, 0.6, 1))
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_shadows = True
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.film_transparent = False
    cam_data = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    files = []
    for k, a in enumerate(angles):
        r = math.radians(a)
        t = Vector(target)
        cam.location = t + Vector((math.sin(r) * distance, -math.cos(r) * distance, height))
        cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
        f = path.replace(".png", f"_{k}.png")
        scene.render.filepath = f
        bpy.ops.render.render(write_still=True)
        files.append(f)
    print("PREVIEW", files)


def apply_boolean(obj, cutter, operation='DIFFERENCE'):
    import bpy
    mod = obj.modifiers.new("Cut", 'BOOLEAN')
    mod.operation = operation
    mod.object = cutter
    mod.solver = 'EXACT'
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(cutter, do_unlink=True)


def cutter_cylinder(name, centre, radius, length, axis='X', segments=24):
    import bpy
    bm = bmesh.new()
    c = Vector(centre)
    d = {'X': Vector((1, 0, 0)), 'Y': Vector((0, 1, 0)), 'Z': Vector((0, 0, 1))}[axis] * length * 0.5
    tube(bm, c - d, c + d, radius, radius, segments=segments)
    return mesh_object(name, bm)


def cutter_box(name, centre, size):
    bm = bmesh.new()
    box(bm, centre, size)
    return mesh_object(name, bm)


# ---------------------------------------------------------------------------------------------------------------------
# Helpers for the v3 models (ROADMAP M25, GDD §14.14): real-size texture mapping, soft edges, a lit preview.

def apply_modifiers(obj):
    """Bakes the object's modifiers into its mesh (so mapping and export see the final shape)."""
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), preserve_all_data_layers=True, depsgraph=deps)
    old = obj.data
    obj.modifiers.clear()
    obj.data = me
    me.name = old.name
    if old.users == 0:
        bpy.data.meshes.remove(old)
    return obj


def sharpen(obj, angle=35.0):
    """Smooth shading with a hard edge wherever two faces meet at more than `angle` degrees."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    lim = math.radians(angle)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0.0) <= lim
    bm.to_mesh(obj.data)
    bm.free()
    return obj


def soften_edges(obj, width=0.012, segments=2, angle=40.0, apply=True):
    """A small bevel on every hard edge and face-weighted normals: edges catch a highlight instead of a jagged line.
    Call after the shape is final and before uv_box."""
    b = obj.modifiers.new("Bevel", 'BEVEL')
    b.width = width
    b.segments = segments
    b.limit_method = 'ANGLE'
    b.angle_limit = math.radians(angle)
    b.use_clamp_overlap = True
    w = obj.modifiers.new("Normals", 'WEIGHTED_NORMAL')
    w.keep_sharp = False
    w.weight = 60
    for p in obj.data.polygons:
        p.use_smooth = True
    return apply_modifiers(obj) if apply else obj


def uv_box(obj, scale=1.0, scales=None):
    """Real-size box mapping: every face is laid flat along its dominant axis and 1 UV unit is `scale` metres, so a
    tiling texture has the same grain on every model. `scales` overrides it per material slot name."""
    bpy.context.view_layer.update()
    me = obj.data
    names = [(m.name.split(".")[0] if m else "") for m in me.materials]
    mw = obj.matrix_world
    rot = mw.to_3x3()
    bm = bmesh.new()
    bm.from_mesh(me)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        s = scale
        if scales and f.material_index < len(names):
            s = scales.get(names[f.material_index], scale)
        n = rot @ f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for l in f.loops:
            p = mw @ l.vert.co
            if az >= ax and az >= ay:
                u, v = p.x, p.y
            elif ax >= ay:
                u, v = p.y, p.z
            else:
                u, v = p.x, p.z
            l[uv].uv = (u / s, v / s)
    bm.to_mesh(me)
    bm.free()
    return obj


def uv_cylinder(obj, centre=(0, 0), axis='Z', scale=1.0, radius=None, material=None):
    """Wraps the faces around an axis: U runs round it (in metres of arc at `radius`, or at each vertex's own
    radius), V runs along it. For columns, poles, tyres. `material`: only the faces of that slot name."""
    bpy.context.view_layer.update()
    me = obj.data
    names = [(m.name.split(".")[0] if m else "") for m in me.materials]
    mw = obj.matrix_world
    bm = bmesh.new()
    bm.from_mesh(me)
    uv = bm.loops.layers.uv.verify()
    for f in bm.faces:
        if material is not None and names[f.material_index] != material:
            continue
        first = None
        for l in f.loops:
            p = mw @ l.vert.co
            if axis == 'Z':
                a, b, h = p.x - centre[0], p.y - centre[1], p.z
            elif axis == 'X':
                a, b, h = p.y - centre[0], p.z - centre[1], p.x
            else:
                a, b, h = p.x - centre[0], p.z - centre[1], p.y
            ang = math.atan2(b, a)
            if first is None:
                first = ang
            while ang - first > math.pi:
                ang -= 2 * math.pi
            while ang - first < -math.pi:
                ang += 2 * math.pi
            r = radius if radius is not None else math.hypot(a, b)
            l[uv].uv = (ang * r / scale, h / scale)
    bm.to_mesh(me)
    bm.free()
    return obj


def export_to(path, objects):
    """Like export(), to any path under the project."""
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        mesh_smooth_type='FACE', add_leaf_bones=False, use_mesh_modifiers=True)
    print("EXPORTED", path, sum(len(o.data.polygons) for o in objects if o.type == 'MESH'), "faces")


# name: (colour, roughness, metallic, alpha) for the lit preview; anything else is mid grey.
PREVIEW_LOOK = {
    "Paint": ((0.55, 0.06, 0.05), 0.25, 0.3, 1), "Glass": ((0.10, 0.14, 0.18), 0.05, 0.0, 0.35),
    "Trim": ((0.03, 0.03, 0.035), 0.45, 0.0, 1), "Chrome": ((0.8, 0.8, 0.82), 0.12, 1.0, 1),
    "Light": ((1.0, 0.97, 0.9), 0.1, 0.0, 1), "Tail": ((0.6, 0.03, 0.02), 0.15, 0.0, 1),
    "Tyre": ((0.03, 0.03, 0.03), 0.8, 0.0, 1), "Rim": ((0.6, 0.62, 0.65), 0.25, 1.0, 1),
    "Cloth": ((0.16, 0.24, 0.42), 0.85, 0.0, 1), "Shoe": ((0.06, 0.06, 0.07), 0.6, 0.0, 1),
    "Skin": ((0.78, 0.56, 0.44), 0.55, 0.0, 1), "Hair": ((0.10, 0.07, 0.05), 0.6, 0.0, 1),
    "Eye": ((0.9, 0.9, 0.88), 0.2, 0.0, 1), "Metal": ((0.25, 0.26, 0.28), 0.4, 1.0, 1),
}


def preview_lit(path, target=(0, 0, 0.9), distance=5.0, height=1.2, angles=(-35, 20, 160), size=(960, 640),
                look=None, sun=(52, 0, -40), ground=True, lens=50):
    """A lit render (sun, sky, soft shadows, real-time engine) from several angles, to judge a model as it will read
    in the game. look: {material name: (colour, roughness, metallic, alpha)} added to PREVIEW_LOOK. Writes path with
    _0, _1 … before the extension and prints PREVIEW and the file list."""
    table = dict(PREVIEW_LOOK)
    table.update(look or {})
    for m in bpy.data.materials:
        colour, rough, metal, alpha = table.get(m.name.split(".")[0], ((0.55, 0.55, 0.55), 0.7, 0.0, 1))
        m.use_nodes = True
        bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
        if bsdf is None:
            continue
        bsdf.inputs["Base Color"].default_value = (*colour, 1)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Alpha"].default_value = alpha
        if alpha < 1:
            try:
                m.surface_render_method = 'BLENDED'
            except Exception:
                pass
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    world = bpy.data.worlds.new("Sky")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.68, 0.9, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    scene.world = world
    lamp = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    lamp.data.energy = 4.0
    lamp.data.angle = math.radians(2.0)
    lamp.rotation_euler = tuple(math.radians(a) for a in sun)
    scene.collection.objects.link(lamp)
    if ground:
        bm = bmesh.new()
        box(bm, (target[0], target[1], -0.025), (60, 60, 0.05))
        g = mesh_object("PreviewGround", bm)
        gm = bpy.data.materials.new("PreviewGround")
        gm.use_nodes = True
        gb = next(n for n in gm.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        gb.inputs["Base Color"].default_value = (0.32, 0.32, 0.33, 1)
        gb.inputs["Roughness"].default_value = 0.9
        g.data.materials.append(gm)
    scene.render.resolution_x, scene.render.resolution_y = size
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = lens
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    files = []
    for k, a in enumerate(angles):
        r = math.radians(a)
        t = Vector(target)
        cam.location = t + Vector((math.sin(r) * distance, -math.cos(r) * distance, height))
        cam.rotation_euler = (t - cam.location).to_track_quat('-Z', 'Y').to_euler()
        f = path.replace(".png", f"_{k}.png")
        scene.render.filepath = f
        bpy.ops.render.render(write_still=True)
        files.append(f)
    print("PREVIEW", files)
    return files
