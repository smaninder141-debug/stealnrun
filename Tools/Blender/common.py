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
