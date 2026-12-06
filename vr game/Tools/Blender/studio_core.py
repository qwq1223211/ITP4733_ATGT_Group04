"""
Shared Blender 4.2 CAD / SubD / Loft procedural modeling & Cycles studio multi-view
renderer for CarRepair VR Overhaul (Ashford64 coordinate & material convention).

Coordinate Convention (Ashford64 / Blender -> Unity FBX axis_forward='-Z', axis_up='Y'):
  - Blender +X  ==>  Unity +X  (Right / Passenger side FR, RR)
  - Blender -Y  ==>  Unity +Z  (Forward / Vehicle Nose / Screen Front)
  - Blender +Y  ==>  Unity -Z  (Backward / Vehicle Tail)
  - Blender +Z  ==>  Unity +Y  (Up / Ground contact at Z = 0.000)
"""
import os
import json
import math
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
RESOURCES_DIR = os.path.join(PROJECT_ROOT, "Assets", "CarRepair", "Resources")


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    return scene


def get_mat(name, color, metallic=0.2, roughness=0.45, alpha=1.0,
            coat=0.0, coat_rough=0.06, emission=None, emission_strength=0.0, transmission=0.0):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color[:3], 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Alpha"].default_value = alpha
        if "Coat Weight" in bsdf.inputs and coat > 0.0:
            bsdf.inputs["Coat Weight"].default_value = coat
            bsdf.inputs["Coat Roughness"].default_value = coat_rough
        if "Transmission Weight" in bsdf.inputs and transmission > 0.0:
            bsdf.inputs["Transmission Weight"].default_value = transmission
        if emission is not None and emission_strength > 0.0:
            bsdf.inputs["Emission Color"].default_value = (*emission[:3], 1.0)
            bsdf.inputs["Emission Strength"].default_value = emission_strength
    if alpha < 0.99:
        mat.blend_method = 'BLEND' if hasattr(mat, "blend_method") else 'HASHED'
    return mat


def standard_palette():
    """Returns dictionary of studio-calibrated PBR materials matching OverhaulPartLibrary + extensions."""
    return {
        # Core OverhaulPartLibrary materials
        "chrome": get_mat("Mat_ChromeSteel", (0.86, 0.89, 0.92), 0.72, 0.16),
        "alloy": get_mat("Mat_BrushedAlloy", (0.78, 0.82, 0.86), 0.55, 0.28),
        "dark": get_mat("Mat_DarkGunmetal", (0.16, 0.19, 0.22), 0.42, 0.46),
        "rubber": get_mat("Mat_MatteRubber", (0.09, 0.10, 0.12), 0.04, 0.78),
        "tyre": get_mat("Mat_TyreTread", (0.07, 0.08, 0.09), 0.03, 0.84),
        "brass": get_mat("Mat_MachinedBrass", (0.88, 0.68, 0.26), 0.68, 0.22),
        "gold": get_mat("Mat_TitaniumGold", (0.96, 0.78, 0.28), 0.76, 0.18),
        "teal": get_mat("Mat_AnodizedTeal", (0.14, 0.58, 0.55), 0.36, 0.32),
        "cyan": get_mat("Mat_AnodizedCyan", (0.22, 0.78, 0.88), 0.42, 0.24),
        "orange": get_mat("Mat_SafetyOrange", (0.92, 0.46, 0.12), 0.14, 0.38),
        "red": get_mat("Mat_CaliperRed", (0.78, 0.13, 0.11), 0.28, 0.30, coat=0.6),
        "yellow": get_mat("Mat_CautionYellow", (0.92, 0.72, 0.14), 0.12, 0.36),
        "dial": get_mat("Mat_DialFace", (0.94, 0.96, 0.95), 0.02, 0.30),
        "needle": get_mat("Mat_DialNeedle", (0.86, 0.16, 0.14), 0.08, 0.38),
        "vinyl": get_mat("Mat_TrimVinyl", (0.14, 0.16, 0.18), 0.04, 0.68),
        "cloth": get_mat("Mat_MicrofiberCloth", (0.84, 0.60, 0.22), 0.0, 0.90),
        "green_zone": get_mat("Mat_GreenZone", (0.18, 0.76, 0.42), 0.08, 0.36),
        # Automotive clearcoat & glazing extensions
        "paint_emerald": get_mat("Mat_BodyPaint_Emerald", (0.04, 0.26, 0.17), 0.62, 0.20, coat=1.0, coat_rough=0.03),
        "paint_glacier": get_mat("Mat_BodyPaint_GlacierBlue", (0.14, 0.34, 0.48), 0.48, 0.24, coat=1.0, coat_rough=0.04),
        "paint_cream": get_mat("Mat_BodyAccent_Cream", (0.88, 0.85, 0.78), 0.15, 0.26, coat=0.85, coat_rough=0.05),
        "leather_tan": get_mat("Mat_CabinLeather_Tan", (0.46, 0.27, 0.15), 0.04, 0.54),
        "seat_slate": get_mat("Mat_CabinCloth_Slate", (0.22, 0.26, 0.30), 0.02, 0.78),
        "glass": get_mat("Mat_ClearGlass", (0.62, 0.76, 0.82), 0.10, 0.06, alpha=0.38, coat=1.0, transmission=0.65),
        "headlamp": get_mat("Mat_HeadlampLens", (0.92, 0.96, 1.00), 0.08, 0.08, coat=1.0, emission=(0.95, 0.96, 1.0), emission_strength=1.4),
        "taillamp": get_mat("Mat_TaillampRed", (0.76, 0.06, 0.06), 0.08, 0.12, coat=1.0, emission=(0.90, 0.08, 0.06), emission_strength=1.2),
        "amber_lamp": get_mat("Mat_TurnAmber", (0.94, 0.48, 0.06), 0.08, 0.14, coat=0.9, emission=(0.95, 0.48, 0.05), emission_strength=0.9),
        # Workshop & Storefront architecture materials
        "concrete": get_mat("Mat_ArchConcrete", (0.56, 0.58, 0.59), 0.04, 0.62),
        "epoxy_bay": get_mat("Mat_ArchEpoxyBay", (0.19, 0.26, 0.31), 0.08, 0.32, coat=0.45, coat_rough=0.12),
        "asphalt": get_mat("Mat_ArchAsphalt", (0.16, 0.17, 0.19), 0.02, 0.86),
        "brick": get_mat("Mat_ArchBrickWarm", (0.48, 0.22, 0.16), 0.02, 0.82),
        "stucco": get_mat("Mat_ArchStuccoLight", (0.82, 0.83, 0.81), 0.03, 0.68),
        "walnut": get_mat("Mat_ArchWalnutWood", (0.38, 0.23, 0.13), 0.04, 0.44, coat=0.25),
        "beech": get_mat("Mat_ArchBeechWood", (0.68, 0.51, 0.34), 0.03, 0.42),
        "sign_gold": get_mat("Mat_SignBacklitGold", (0.98, 0.78, 0.32), 0.55, 0.22, emission=(1.0, 0.76, 0.28), emission_strength=3.2),
        "sign_cyan": get_mat("Mat_SignNeonCyan", (0.20, 0.88, 0.95), 0.15, 0.20, emission=(0.18, 0.86, 0.96), emission_strength=3.6),
        "led_white": get_mat("Mat_LedPanelWhite", (0.96, 0.98, 1.00), 0.05, 0.18, emission=(0.94, 0.97, 1.0), emission_strength=4.2),
        # UI Hardware materials
        "screen_oled": get_mat("Mat_ScreenGlass_Dark", (0.04, 0.06, 0.08), 0.12, 0.14, coat=0.85, coat_rough=0.06),
        "bezel_cnc": get_mat("Mat_BezelAnodized", (0.13, 0.15, 0.18), 0.68, 0.28),
    }


def make_empty(name, location=(0, 0, 0), rotation=(0, 0, 0), parent=None):
    emp = bpy.data.objects.new(name, None)
    emp.empty_display_size = 0.08
    bpy.context.collection.objects.link(emp)
    emp.location = location
    emp.rotation_euler = rotation
    if parent:
        emp.parent = parent
    return emp


def finalize_mesh(obj, smooth=True, bevel_width=0.0, bevel_segs=2, weighted_normals=False):
    bpy.context.view_layer.objects.active = obj
    if bevel_width > 0.0:
        mod = obj.modifiers.new(name="Bevel", type='BEVEL')
        mod.width = bevel_width
        mod.segments = bevel_segs
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(30.0)
        mod.harden_normals = False
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    if smooth:
        for poly in mesh.polygons:
            poly.use_smooth = True
    if weighted_normals:
        try:
            wn = obj.modifiers.new(name="WeightedNormal", type='WEIGHTED_NORMAL')
            wn.keep_sharp = True
            bpy.ops.object.modifier_apply(modifier=wn.name)
        except Exception:
            pass
    mesh.update()
    return obj


def add_bm_obj(name, bm, mat, location=(0, 0, 0), rotation=(0, 0, 0), parent=None,
               smooth=True, bevel=0.0, bevel_segs=2):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = rotation
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent
    return finalize_mesh(obj, smooth=smooth, bevel_width=bevel, bevel_segs=bevel_segs)


def make_box(name, size, mat, location=(0, 0, 0), rotation=(0, 0, 0), parent=None,
             bevel=0.003, bevel_segs=2, smooth=True):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    return add_bm_obj(name, bm, mat, location=location, rotation=rotation, parent=parent,
                      smooth=smooth, bevel=bevel, bevel_segs=bevel_segs)


def make_lathe(name, profile_rz, segments, mat, axis='Z', location=(0, 0, 0), rotation=(0, 0, 0),
               parent=None, cap_start=True, cap_end=True, flute_depth=0.0, flute_count=0,
               oval_u=1.0, oval_v=1.0):
    """Profile is list of (radius, axial_pos)."""
    bm = bmesh.new()
    rings = []
    for r, a in profile_rz:
        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            rr = max(1e-5, r)
            if flute_depth > 0.0 and flute_count > 0:
                rr = max(1e-5, rr - flute_depth * (0.5 + 0.5 * math.cos(ang * flute_count)))
            u = math.cos(ang) * rr * oval_u
            v = math.sin(ang) * rr * oval_v
            if axis == 'Z':
                co = (u, v, a)
            elif axis == 'Y':
                co = (u, a, v)
            else:
                co = (a, u, v)
            ring.append(bm.verts.new(co))
        rings.append(ring)
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(segments):
            sn = (s + 1) % segments
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    if cap_start and profile_rz[0][0] > 1e-4:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end and profile_rz[-1][0] > 1e-4:
        bm.faces.new(rings[-1])
    return add_bm_obj(name, bm, mat, location=location, rotation=rotation, parent=parent, smooth=True)


def make_extruded_profile(name, pts_2d, depth, mat, axis='X', location=(0, 0, 0), rotation=(0, 0, 0),
                          parent=None, bevel=0.004, bevel_segs=2, smooth=True):
    """
    Extrudes a 2D polygon cleanly along axis ('X', 'Y', or 'Z') centered at 0 (-depth/2 .. +depth/2).
    """
    bm = bmesh.new()
    half = depth * 0.5

    def to3d(u, v, w):
        if axis == 'X':
            return (w, u, v)  # u -> Y, v -> Z, extrude along X
        elif axis == 'Y':
            return (u, w, v)  # u -> X, v -> Z, extrude along Y
        else:
            return (u, v, w)  # u -> X, v -> Y, extrude along Z

    v_neg = [bm.verts.new(to3d(u, v, -half)) for (u, v) in pts_2d]
    v_pos = [bm.verts.new(to3d(u, v, +half)) for (u, v) in pts_2d]
    n = len(pts_2d)
    bm.faces.new(list(reversed(v_neg)))
    bm.faces.new(v_pos)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((v_neg[i], v_neg[j], v_pos[j], v_pos[i]))
    return add_bm_obj(name, bm, mat, location=location, rotation=rotation, parent=parent,
                      smooth=smooth, bevel=bevel, bevel_segs=bevel_segs)


def make_loft_surface(name, sections, mat, closed_loop=False, cap_ends=True, solidify_thick=0.0,
                      subsurf_levels=0, location=(0, 0, 0), rotation=(0, 0, 0), parent=None, bevel=0.0):
    """
    Lofts a quad surface across a list of cross-section point lists (each section has M 3D points).
    Optional solidify thickness & Catmull-Clark subdivision for automotive sheetmetal panels!
    """
    bm = bmesh.new()
    v_rings = []
    for sec in sections:
        v_rings.append([bm.verts.new(co) for co in sec])
    m = len(v_rings[0])
    for r in range(len(v_rings) - 1):
        r0, r1 = v_rings[r], v_rings[r + 1]
        limit = m if closed_loop else (m - 1)
        for j in range(limit):
            jn = (j + 1) % m
            bm.faces.new((r0[j], r0[jn], r1[jn], r1[j]))
    if closed_loop and cap_ends:
        bm.faces.new(list(reversed(v_rings[0])))
        bm.faces.new(v_rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if solidify_thick != 0.0:
        bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=solidify_thick)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = rotation
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent

    bpy.context.view_layer.objects.active = obj
    if subsurf_levels > 0:
        sub = obj.modifiers.new(name="Subsurf", type='SUBSURF')
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels
        bpy.ops.object.modifier_apply(modifier=sub.name)
    return finalize_mesh(obj, smooth=True, bevel_width=bevel)


def make_tube_along_path(name, points, radius, mat, bevel_res=6, curve_res=12,
                         location=(0, 0, 0), rotation=(0, 0, 0), parent=None, cap_ends=True):
    """Creates a smooth round tube along 3D control points and converts to clean mesh."""
    curve_data = bpy.data.curves.new(name + "_curve", type='CURVE')
    curve_data.dimensions = '3D'
    curve_data.resolution_u = curve_res
    curve_data.bevel_depth = radius
    curve_data.bevel_resolution = bevel_res
    curve_data.use_fill_caps = cap_ends

    spline = curve_data.splines.new('NURBS' if len(points) >= 4 else 'POLY')
    spline.points.add(len(points) - 1)
    for i, pt in enumerate(points):
        spline.points[i].co = (pt[0], pt[1], pt[2], 1.0)
    if spline.type == 'NURBS':
        spline.use_endpoint_u = True

    curve_obj = bpy.data.objects.new(name + "_tmp", curve_data)
    bpy.context.collection.objects.link(curve_obj)
    bpy.context.view_layer.objects.active = curve_obj
    curve_obj.select_set(True)
    bpy.ops.object.convert(target='MESH')
    obj = bpy.context.active_object
    obj.name = name
    obj.select_set(False)
    obj.location = location
    obj.rotation_euler = rotation
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent
    for p in obj.data.polygons:
        p.use_smooth = True
    bpy.data.curves.remove(curve_data, do_unlink=True) if curve_data.name in bpy.data.curves else None
    return obj


def make_3d_text_mesh(name, text_str, size, extrude, mat, bevel_depth=0.004, align_x='CENTER', align_y='CENTER',
                      space_character=1.08, location=(0, 0, 0), rotation=(0, 0, 0), parent=None):
    """Generates crisp extruded 3D beveled channel letters converted to pure Mesh."""
    font_curve = bpy.data.curves.new(type="FONT", name=name + "_font")
    font_curve.body = text_str
    font_curve.size = size
    font_curve.extrude = extrude
    font_curve.bevel_depth = bevel_depth
    font_curve.bevel_resolution = 2
    font_curve.align_x = align_x
    font_curve.align_y = align_y
    font_curve.space_character = space_character

    txt_obj = bpy.data.objects.new(name + "_tmp", font_curve)
    bpy.context.collection.objects.link(txt_obj)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = txt_obj
    txt_obj.select_set(True)
    bpy.ops.object.convert(target='MESH')
    obj = bpy.context.active_object
    obj.name = name
    obj.select_set(False)
    obj.location = location
    obj.rotation_euler = rotation
    if mat:
        obj.data.materials.append(mat)
    if parent:
        obj.parent = parent
    for p in obj.data.polygons:
        p.use_smooth = True
    return obj


def blender_to_unity_pos(b_co):
    """Converts Blender world (x, y, z) to Unity vehicle/local coordinates (x, z, -y)."""
    return [round(float(b_co[0]), 4), round(float(b_co[2]), 4), round(float(-b_co[1]), 4)]


def collect_scene_manifest(rel_fbx_path, bake):
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    empties = [o for o in bpy.data.objects if o.type == 'EMPTY']
    total_polys = sum(len(o.data.polygons) for o in meshes)
    mats = sorted({m.name for o in meshes for m in o.data.materials if m})

    mins = [1e9, 1e9, 1e9]
    maxs = [-1e9, -1e9, -1e9]
    for o in meshes:
        for c in o.bound_box:
            wc = o.matrix_world @ Vector(c)
            for k in range(3):
                mins[k] = min(mins[k], wc[k])
                maxs[k] = max(maxs[k], wc[k])

    anchors = {}
    for e in sorted(empties, key=lambda x: x.name):
        wc = e.matrix_world.translation
        anchors[e.name] = {
            "blender_xyz": [round(wc.x, 4), round(wc.y, 4), round(wc.z, 4)],
            "unity_xyz": blender_to_unity_pos(wc),
            "parent": e.parent.name if e.parent else None,
        }

    mesh_nodes = []
    for m in sorted(meshes, key=lambda x: x.name):
        bmin = [min((m.matrix_world @ Vector(c))[k] for c in m.bound_box) for k in range(3)]
        bmax = [max((m.matrix_world @ Vector(c))[k] for c in m.bound_box) for k in range(3)]
        center_b = [(bmin[k] + bmax[k]) * 0.5 for k in range(3)]
        mesh_nodes.append({
            "name": m.name,
            "parent": m.parent.name if m.parent else None,
            "polys": len(m.data.polygons),
            "materials": [mt.name for mt in m.data.materials if mt],
            "unity_center": blender_to_unity_pos(center_b),
        })

    return {
        "fbx_path": rel_fbx_path.replace("\\", "/"),
        "bake_space_transform": bake,
        "mesh_count": len(meshes),
        "empty_count": len(empties),
        "total_polys": total_polys,
        "bounds_blender": {"min": [round(v, 4) for v in mins], "max": [round(v, 4) for v in maxs]},
        "materials": mats,
        "anchors": anchors,
        "meshes": mesh_nodes,
    }


def export_fbx(sub_dir, filename, bake=False):
    out_folder = os.path.join(RESOURCES_DIR, sub_dir)
    os.makedirs(out_folder, exist_ok=True)
    full_path = os.path.join(out_folder, filename)

    bpy.ops.export_scene.fbx(
        filepath=full_path,
        use_selection=False,
        apply_unit_scale=True,
        apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=bake,
        axis_forward='-Z',
        axis_up='Y',
        mesh_smooth_type='FACE',
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
    )
    rel_path = os.path.join("Assets", "CarRepair", "Resources", sub_dir, filename)
    manifest = collect_scene_manifest(rel_path, bake)
    print(f"[EXPORTED] {rel_path} | meshes={manifest['mesh_count']} empties={manifest['empty_count']} "
          f"polys={manifest['total_polys']} bake={bake}")
    return manifest


def look_at(cam_obj, target_pt):
    direction = Vector(target_pt) - cam_obj.location
    rot_quat = direction.to_track_quat('-Z', 'Y')
    cam_obj.rotation_euler = rot_quat.to_euler()


def render_multiview(out_dir, prefix, views, res_x=960, res_y=540, samples=36, add_studio_floor=True, floor_z=0.0):
    """
    Renders multiple studio views of the current scene using Cycles and cleans up temporary studio lights/cameras
    so it can be called safely right after export_fbx (or before reset_scene).
    views: list of (suffix, cam_pos, target_pos, lens_mm)
    """
    os.makedirs(out_dir, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    try:
        scene.cycles.use_denoising = True
    except Exception:
        scene.cycles.use_denoising = False

    # Studio world sky lighting
    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.20, 0.23, 0.27, 1.0)
        bg.inputs[1].default_value = 1.15

    temp_objs = []
    if add_studio_floor:
        mat_floor = get_mat("_StudioBackdropFloor", (0.14, 0.16, 0.18), 0.08, 0.42)
        bm = bmesh.new()
        bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=24.0)
        mesh = bpy.data.meshes.new("_StudioFloorMesh")
        bm.to_mesh(mesh)
        bm.free()
        floor_obj = bpy.data.objects.new("_StudioFloor", mesh)
        floor_obj.location = (0, 0, floor_z - 0.001)
        floor_obj.data.materials.append(mat_floor)
        scene.collection.objects.link(floor_obj)
        temp_objs.append(floor_obj)

    # Calculate scene scale for automatic studio softbox placement
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.startswith("_Studio")]
    span = 2.0
    center = Vector((0, 0, 0.5))
    if meshes:
        mins = Vector((1e9, 1e9, 1e9))
        maxs = Vector((-1e9, -1e9, -1e9))
        for o in meshes:
            for c in o.bound_box:
                wc = o.matrix_world @ Vector(c)
                for k in range(3):
                    mins[k] = min(mins[k], wc[k])
                    maxs[k] = max(maxs[k], wc[k])
        center = (mins + maxs) * 0.5
        span = max(0.35, (maxs - mins).length * 0.65)

    light_specs = [
        ("KeyLight", center + Vector((-span * 1.1, -span * 1.3, span * 1.35)), 45.0 * (span ** 2), (1.0, 0.96, 0.90), span * 0.8),
        ("FillLight", center + Vector((span * 1.3, -span * 0.9, span * 0.85)), 24.0 * (span ** 2), (0.85, 0.92, 1.0), span * 0.9),
        ("RimLight", center + Vector((0.15 * span, span * 1.4, span * 1.25)), 34.0 * (span ** 2), (0.94, 0.97, 1.0), span * 0.7),
    ]
    for lname, lpos, energy, col, sz in light_specs:
        ldata = bpy.data.lights.new(name=lname, type='AREA')
        ldata.energy = energy
        ldata.color = col
        ldata.size = sz
        lobj = bpy.data.objects.new(name=lname, object_data=ldata)
        scene.collection.objects.link(lobj)
        lobj.location = lpos
        look_at(lobj, center)
        temp_objs.append(lobj)

    cam_data = bpy.data.cameras.new("_StudioCam")
    cam_obj = bpy.data.objects.new("_StudioCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj
    temp_objs.append(cam_obj)

    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.image_settings.file_format = 'PNG'

    rendered_paths = []
    for suffix, cpos, tpos, lens in views:
        cam_data.lens = lens
        cam_data.clip_start = 0.005
        cam_data.clip_end = 200.0
        cam_obj.location = Vector(cpos)
        look_at(cam_obj, Vector(tpos))
        out_file = os.path.join(out_dir, f"{prefix}_{suffix}.png")
        scene.render.filepath = out_file
        bpy.ops.render.render(write_still=True)
        rendered_paths.append(out_file)
        print(f"  [RENDER] {out_file}")

    for o in temp_objs:
        bpy.data.objects.remove(o, do_unlink=True)
    return rendered_paths
