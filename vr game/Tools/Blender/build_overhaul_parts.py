"""
Blender 4.2 procedural CAD/SubD automotive part generator for CarRepair VR Overhaul.
Exports 6 studio-grade multi-material FBX assemblies directly into:
  Assets/CarRepair/Resources/OverhaulParts/

Run headless:
  blender -b --python "vr game/Tools/Blender/build_overhaul_parts.py"
"""
import os
import math
import bpy
import bmesh
from mathutils import Vector, Matrix, Euler

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "CarRepair", "Resources", "OverhaulParts")
os.makedirs(OUT_DIR, exist_ok=True)


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0


def get_mat(name, color, metallic=0.2, roughness=0.45):
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*color, 1.0)
        bsdf.inputs["Metallic"].default_value = metallic
        bsdf.inputs["Roughness"].default_value = roughness
    return mat


def finalize_mesh(obj, smooth=True, bevel_width=0.0, bevel_segs=2):
    bpy.context.view_layer.objects.active = obj
    if bevel_width > 0.0:
        mod = obj.modifiers.new(name="Bevel", type='BEVEL')
        mod.width = bevel_width
        mod.segments = bevel_segs
        mod.limit_method = 'ANGLE'
        mod.angle_limit = math.radians(32.0)
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    if smooth:
        for poly in mesh.polygons:
            poly.use_smooth = True
    mesh.update()
    return obj


def add_bm_obj(name, bm, mat, location=(0, 0, 0), rotation=(0, 0, 0), parent=None, smooth=True, bevel=0.0):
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
    return finalize_mesh(obj, smooth=smooth, bevel_width=bevel)


def make_empty(name, location=(0, 0, 0), parent=None):
    emp = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(emp)
    emp.location = location
    if parent:
        emp.parent = parent
    return emp


def make_lathe(name, profile_rz, segments, mat, axis='Z', location=(0, 0, 0), rotation=(0, 0, 0),
               parent=None, cap_start=True, cap_end=True, flute_depth=0.0, flute_count=0):
    """Profile is list of (radius, axial_pos)."""
    bm = bmesh.new()
    rings = []
    for r, a in profile_rz:
        ring = []
        for s in range(segments):
            ang = 2.0 * math.pi * s / segments
            rr = r
            if flute_depth > 0.0 and flute_count > 0:
                rr -= flute_depth * (0.5 + 0.5 * math.cos(ang * flute_count))
            u = math.cos(ang) * rr
            v = math.sin(ang) * rr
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
    if cap_start and profile_rz[0][0] > 1e-5:
        bm.faces.new(list(reversed(rings[0])))
    if cap_end and profile_rz[-1][0] > 1e-5:
        bm.faces.new(rings[-1])
    return add_bm_obj(name, bm, mat, location=location, rotation=rotation, parent=parent, smooth=True)


def make_box(name, size, mat, location=(0, 0, 0), rotation=(0, 0, 0), parent=None, bevel=0.002):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    return add_bm_obj(name, bm, mat, location=location, rotation=rotation, parent=parent, smooth=True, bevel=bevel)


def export_fbx(filename, bake=True):
    path = os.path.join(OUT_DIR, filename)
    bpy.ops.export_scene.fbx(
        filepath=path,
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
    total_polys = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH')
    mesh_count = sum(1 for o in bpy.data.objects if o.type == 'MESH')
    print(f"[EXPORTED] {filename}: {mesh_count} meshes, {total_polys} polys (bake={bake}) -> {path}")


# =============================================================================
# 1. CabinIgnitionAndHvac.fbx
#    Steering-column ignition barrel + metal key + sculpted rotary HVAC dial
# =============================================================================
def build_ignition_and_hvac():
    reset_scene()
    m_chrome = get_mat("Mat_ChromeSteel", (0.86, 0.89, 0.92), 0.45, 0.20)
    m_dark = get_mat("Mat_DarkGunmetal", (0.18, 0.21, 0.24), 0.35, 0.48)
    m_rubber = get_mat("Mat_MatteRubber", (0.11, 0.13, 0.15), 0.04, 0.78)
    m_brass = get_mat("Mat_MachinedBrass", (0.88, 0.68, 0.28), 0.48, 0.25)
    m_ivory = get_mat("Mat_DialFace", (0.93, 0.95, 0.94), 0.02, 0.35)

    # Ignition lock cylinder (local +Y = forward in Blender -> -Z in Unity, keep key along Y)
    ign_root = make_empty("IgnitionAssembly")
    make_lathe("IgnitionBarrel", [
        (0.014, -0.028), (0.017, -0.024), (0.017, 0.002),
        (0.021, 0.005), (0.021, 0.011), (0.0185, 0.014), (0.014, 0.014)
    ], 24, m_chrome, axis='Y', parent=ign_root)
    make_lathe("IgnitionInnerCollar", [
        (0.0135, 0.013), (0.0135, 0.0165), (0.011, 0.0175)
    ], 20, m_dark, axis='Y', parent=ign_root)

    key_pivot = make_empty("KeyPivot", location=(0, 0.016, 0), parent=ign_root)
    # Key blade
    make_box("KeyBlade", (0.0028, 0.028, 0.0085), m_brass, location=(0, 0.004, 0), parent=key_pivot, bevel=0.0005)
    # Sculpted molded key fob head
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(0.0085, 0.036, 0.030), verts=bm.verts)
    add_bm_obj("KeyFobHead", bm, m_rubber, location=(0, 0.034, 0), parent=key_pivot, smooth=True, bevel=0.0038)
    make_box("KeyEmblemRing", (0.0095, 0.012, 0.012), m_chrome, location=(0, 0.036, 0), parent=key_pivot, bevel=0.0015)

    # HVAC Rotary Dial + Bezel (separate root for clean placement on center dash)
    hvac_root = make_empty("HvacDialAssembly", location=(0.25, 0, 0))
    make_box("HvacFaceplate", (0.165, 0.016, 0.078), m_dark, location=(0, 0, 0), parent=hvac_root, bevel=0.004)
    make_lathe("HvacChromeBezel", [
        (0.025, 0.007), (0.0275, 0.009), (0.0275, 0.014), (0.0245, 0.016)
    ], 28, m_chrome, axis='Y', location=(0, 0, 0), parent=hvac_root)
    dial_pivot = make_empty("HvacDialPivot", location=(0, 0.014, 0), parent=hvac_root)
    make_lathe("HvacKnurledKnob", [
        (0.020, 0.0), (0.0225, 0.003), (0.022, 0.020), (0.019, 0.024)
    ], 28, m_rubber, axis='Y', parent=dial_pivot, flute_depth=0.0014, flute_count=20)
    make_box("HvacPointerBar", (0.0055, 0.012, 0.026), m_ivory, location=(0, 0.020, 0.008), parent=dial_pivot, bevel=0.001)
    # Side vent slats integrated into HVAC cluster
    for i in range(4):
        make_box(f"VentLouvre_{i}", (0.052, 0.010, 0.0035), m_chrome,
                 location=(-0.048, 0.009, -0.015 + i * 0.010), parent=hvac_root, bevel=0.0008)

    export_fbx("CabinIgnitionAndHvac.fbx")


# =============================================================================
# 2. BlowerResistorModule.fbx
#    Real automotive aluminum-finned HVAC blower speed resistor & waterproof plug
# =============================================================================
def build_blower_resistor():
    reset_scene()
    m_alloy = get_mat("Mat_BrushedAlloy", (0.78, 0.82, 0.85), 0.36, 0.32)
    m_dark = get_mat("Mat_DarkGunmetal", (0.16, 0.19, 0.22), 0.32, 0.50)
    m_rubber = get_mat("Mat_MatteRubber", (0.12, 0.14, 0.15), 0.04, 0.78)
    m_brass = get_mat("Mat_MachinedBrass", (0.88, 0.68, 0.28), 0.48, 0.25)
    m_teal = get_mat("Mat_AnodizedTeal", (0.17, 0.64, 0.60), 0.28, 0.36)

    root = make_empty("BlowerResistorRoot")
    # Molded mounting flange with twin bolt ears
    make_box("MountingFlange", (0.096, 0.056, 0.010), m_dark, location=(0, 0, 0), parent=root, bevel=0.0025)
    for sx in (-1, 1):
        make_lathe(f"MountBoss_{sx}", [
            (0.009, -0.005), (0.009, 0.006), (0.005, 0.006)
        ], 16, m_alloy, axis='Z', location=(sx * 0.039, 0, 0), parent=root)
    # Perimeter EPDM sealing gasket
    make_box("SealGasket", (0.082, 0.046, 0.004), m_rubber, location=(0, 0, 0.007), parent=root, bevel=0.001)
    # Cast aluminum heatsink base + 9 cooling fins (protrudes into air duct +Z)
    make_box("HeatsinkBase", (0.068, 0.038, 0.008), m_alloy, location=(0, 0, 0.012), parent=root, bevel=0.0015)
    for i in range(9):
        x = -0.028 + i * 0.007
        make_box(f"CoolingFin_{i}", (0.0026, 0.034, 0.032), m_alloy, location=(x, 0, 0.031), parent=root, bevel=0.0005)
    # 4-pin waterproof harness receptacle on bottom (-Z)
    make_box("ConnectorShroud", (0.042, 0.024, 0.022), m_teal, location=(0, 0, -0.015), parent=root, bevel=0.002)
    for i in range(4):
        make_box(f"SpadePin_{i}", (0.0024, 0.0055, 0.014), m_brass,
                 location=(-0.0105 + i * 0.007, 0, -0.014), parent=root, bevel=0.0003)

    export_fbx("BlowerResistorModule.fbx")


# =============================================================================
# 3. ValveCoverGasket.fbx
#    1:1 moulded rubber valve cover gasket matching Ashford64 ValveCover (0.418 x 0.570 m)
#    plus folded microfiber oil wipe cloth
# =============================================================================
def build_valve_gasket():
    reset_scene()
    m_rubber = get_mat("Mat_MatteRubber", (0.11, 0.13, 0.14), 0.05, 0.72)
    m_teal = get_mat("Mat_AnodizedTeal", (0.18, 0.62, 0.58), 0.08, 0.65)
    m_cloth = get_mat("Mat_MicrofiberCloth", (0.86, 0.62, 0.24), 0.0, 0.92)

    gasket_root = make_empty("ValveGasketRoot")
    # Perimeter rubber seal rail matching ValveCover footprint (width X=0.39, length Y=0.54)
    w, l, thick, h = 0.392, 0.538, 0.018, 0.014
    make_box("SealRail_L", (thick, l, h), m_rubber, location=(-w * 0.5, 0, 0), parent=gasket_root, bevel=0.003)
    make_box("SealRail_R", (thick, l, h), m_rubber, location=(w * 0.5, 0, 0), parent=gasket_root, bevel=0.003)
    make_box("SealRail_F", (w + thick, thick, h), m_rubber, location=(0, l * 0.5, 0), parent=gasket_root, bevel=0.003)
    make_box("SealRail_B", (w + thick, thick, h), m_rubber, location=(0, -l * 0.5, 0), parent=gasket_root, bevel=0.003)
    # Inner spark-plug-well O-rings & centre baffle rib
    for idx, y in enumerate((-0.16, -0.053, 0.053, 0.16)):
        make_lathe(f"PlugWellSeal_{idx}", [
            (0.032, -0.006), (0.038, -0.006), (0.038, 0.006), (0.032, 0.006)
        ], 20, m_teal, axis='Z', location=(0, y, 0), parent=gasket_root, cap_start=False, cap_end=False)
    # Bolt corner grommets matching ValveBolt1..4 (±0.194, ±0.254)
    for sx in (-1, 1):
        for sy in (-1, 1):
            make_lathe(f"BoltGrommet_{sx}_{sy}", [
                (0.016, -0.007), (0.018, 0.0), (0.016, 0.007)
            ], 16, m_teal, axis='Z', location=(sx * 0.194, sy * 0.254, 0), parent=gasket_root)

    # Folded shop wipe rag (separate root)
    rag_root = make_empty("OilWipeRagRoot", location=(0.50, 0, 0))
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=10, y_segments=10, size=0.085)
    for v in bm.verts:
        v.co.z = 0.006 * math.sin(v.co.x * 28.0) * math.cos(v.co.y * 22.0) + 0.008 * (1.0 - min(1.0, v.co.length / 0.10))
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.012)
    add_bm_obj("ShopMicrofiberRag", bm, m_cloth, parent=rag_root, smooth=True)

    export_fbx("ValveCoverGasket.fbx")


# =============================================================================
# 4. BrakeHubAssembly.fbx
#    Ventilated slotted brake rotor + 4 hub studs + hinged floating red caliper
#    + separate removable worn/new ceramic brake pads!
#    Oriented with outward wheel-axle normal along +X (matching Ashford64 Right Rear!)
# =============================================================================
def build_brake_hub_assembly():
    reset_scene()
    m_rotor = get_mat("Mat_ChromeSteel", (0.78, 0.81, 0.84), 0.48, 0.24)
    m_hat = get_mat("Mat_DarkGunmetal", (0.20, 0.23, 0.26), 0.42, 0.48)
    m_caliper = get_mat("Mat_CaliperRed", (0.76, 0.14, 0.11), 0.26, 0.34)
    m_pad_old = get_mat("Mat_WornPad", (0.22, 0.18, 0.16), 0.12, 0.85)
    m_pad_new = get_mat("Mat_NewCeramicPad", (0.18, 0.56, 0.54), 0.22, 0.42)
    m_friction = get_mat("Mat_FrictionMat", (0.18, 0.19, 0.20), 0.05, 0.82)
    m_brass = get_mat("Mat_MachinedBrass", (0.86, 0.66, 0.26), 0.48, 0.26)

    root = make_empty("BrakeHubRoot")

    # 1. Ventilated brake rotor disc (radius 0.162m, thickness 0.024m, axle = +X)
    make_lathe("BrakeRotorDisc", [
        (0.088, -0.022), (0.162, -0.022), (0.164, -0.018), (0.164, -0.002),
        (0.162, 0.002), (0.092, 0.002), (0.088, 0.006),
        (0.086, 0.032), (0.078, 0.036), (0.034, 0.036), (0.032, 0.044), (0.028, 0.046)
    ], 36, m_rotor, axis='X', parent=root)
    # Dark cast-iron hub hat & cooling slots
    make_lathe("BrakeRotorHat", [
        (0.086, 0.002), (0.088, 0.006), (0.086, 0.033), (0.076, 0.0365), (0.036, 0.0365)
    ], 28, m_hat, axis='X', parent=root)
    for i in range(8):
        ang = i * math.pi / 4.0
        y = math.cos(ang) * 0.126
        z = math.sin(ang) * 0.126
        make_box(f"RotorSlot_{i}", (0.003, 0.048, 0.004), m_hat,
                 location=(0.0025, y, z), rotation=(ang + 0.35, 0, 0), parent=root, bevel=0.0005)
    # 4 threaded wheel hub studs at radius 0.062m (45 deg diagonals)
    for i in range(4):
        ang = (i * 90 + 45) * math.pi / 180.0
        make_lathe(f"HubStud_{i}", [
            (0.0085, 0.034), (0.0075, 0.038), (0.0075, 0.064), (0.0055, 0.068)
        ], 14, m_brass, axis='X', location=(0, 0.062 * math.cos(ang), 0.062 * math.sin(ang)), parent=root)

    # 2. Stationary caliper carrier bracket (mounted at rear/top sector around Z = +0.13)
    make_box("CaliperBracket", (0.054, 0.042, 0.145), m_hat, location=(-0.018, -0.118, 0.042),
             rotation=(0.35, 0, 0), parent=root, bevel=0.004)

    # 3. Hinged floating caliper pivot (swings up around lower pin so player can swap brake pads!)
    caliper_pivot = make_empty("CaliperHingePivot", location=(-0.012, -0.142, -0.020), parent=root)
    # Sculpted red floating caliper housing bridging across rotor outer edge
    make_box("CaliperBodyOuter", (0.034, 0.076, 0.132), m_caliper, location=(0.030, 0.016, 0.068), parent=caliper_pivot, bevel=0.008)
    make_box("CaliperBridge", (0.078, 0.066, 0.056), m_caliper, location=(-0.006, 0.004, 0.068), parent=caliper_pivot, bevel=0.008)
    make_box("CaliperBodyInner", (0.038, 0.074, 0.128), m_caliper, location=(-0.034, 0.016, 0.068), parent=caliper_pivot, bevel=0.008)
    # Hydraulic piston cylinder & brass bleed nipple
    make_lathe("CaliperPistonBoss", [
        (0.024, -0.056), (0.028, -0.052), (0.028, -0.028)
    ], 20, m_caliper, axis='X', location=(0, 0.022, 0.068), parent=caliper_pivot)
    make_lathe("BleedNipple", [
        (0.006, 0.0), (0.005, 0.012), (0.0035, 0.018)
    ], 10, m_brass, axis='Z', location=(-0.036, 0.004, 0.132), parent=caliper_pivot)
    # Upper & lower guide pin hex bolt heads (2-bolt mechanical caliper disassembly!)
    make_lathe("CaliperGuideBolt", [
        (0.011, -0.010), (0.011, 0.002), (0.0085, 0.002), (0.0085, 0.016), (0.0065, 0.019)
    ], 6, m_rotor, axis='X', location=(-0.044, -0.008, 0.128), parent=caliper_pivot)
    make_lathe("CaliperGuideBoltLower", [
        (0.011, -0.010), (0.011, 0.002), (0.0085, 0.002), (0.0085, 0.016), (0.0065, 0.019)
    ], 6, m_rotor, axis='X', location=(-0.044, -0.008, 0.006), parent=caliper_pivot)
    # Stainless pad abutment clips on carrier bracket
    for sz in (0.002, 0.104):
        make_box(f"AbutmentClip_{sz:.3f}", (0.042, 0.012, 0.010), m_rotor,
                 location=(0.004, -0.118, sz), parent=root, bevel=0.001)

    # 4. Brake Pad Pair — Worn pad (thin friction) & New Ceramic pad (thick friction)
    def make_pad(pad_name, backing_mat, friction_thick, loc):
        p_root = make_empty(pad_name, location=loc, parent=root)
        make_box(pad_name + "_Backplate", (0.006, 0.052, 0.108), backing_mat, location=(0.005, 0, 0), parent=p_root, bevel=0.0015)
        make_box(pad_name + "_Friction", (friction_thick, 0.044, 0.092), m_friction,
                 location=(-friction_thick * 0.5, 0, 0), parent=p_root, bevel=0.0015)
        # Anti-rattle spring clip ears
        for sz in (-1, 1):
            make_box(f"{pad_name}_Ear_{sz}", (0.005, 0.016, 0.012), m_rotor,
                     location=(0.005, -0.020, sz * 0.056), parent=p_root, bevel=0.001)
        return p_root

    make_pad("WornBrakePad", m_pad_old, 0.0045, (0.011, -0.122, 0.048))
    make_pad("NewBrakePad", m_pad_new, 0.0135, (0.014, -0.122, 0.240))

    export_fbx("BrakeHubAssembly.fbx", bake=False)


# =============================================================================
# 5. PneumaticInflatorGun.fbx
#    Handheld tyre inflator with ergonomic cast-alloy pistol body, rubber bumper,
#    65mm analog pressure gauge with independent GaugeNeedle, brass chuck & lever!
# =============================================================================
def build_inflator_gun():
    reset_scene()
    m_alloy = get_mat("Mat_BrushedAlloy", (0.80, 0.84, 0.88), 0.42, 0.28)
    m_rubber = get_mat("Mat_MatteRubber", (0.11, 0.13, 0.15), 0.04, 0.78)
    m_orange = get_mat("Mat_SafetyOrange", (0.93, 0.50, 0.14), 0.14, 0.44)
    m_brass = get_mat("Mat_MachinedBrass", (0.88, 0.68, 0.28), 0.48, 0.24)
    m_dial = get_mat("Mat_DialFace", (0.94, 0.96, 0.95), 0.02, 0.32)
    m_needle = get_mat("Mat_DialNeedle", (0.84, 0.18, 0.15), 0.08, 0.42)
    m_green = get_mat("Mat_GreenZone", (0.20, 0.76, 0.44), 0.05, 0.40)

    root = make_empty("InflatorGunRoot")
    # Ergonomic pistol handle (along -Z in Blender -> -Y in Unity)
    make_lathe("InflatorGrip", [
        (0.014, -0.095), (0.0185, -0.088), (0.0175, -0.045),
        (0.0195, -0.015), (0.017, 0.008)
    ], 18, m_rubber, axis='Z', location=(0, -0.010, 0), rotation=(math.radians(-14), 0, 0),
        parent=root, flute_depth=0.001, flute_count=10)
    # Cast aluminum receiver manifold (forward along -Y in Blender -> +Z in Unity)
    make_box("InflatorBody", (0.036, 0.118, 0.034), m_alloy, location=(0, -0.026, 0.024), parent=root, bevel=0.006)
    # Side brass bleed/deflate thumb button
    make_lathe("DeflateThumbValve", [
        (0.006, 0.0), (0.0085, 0.005), (0.0085, 0.012), (0.007, 0.014)
    ], 14, m_brass, axis='X', location=(0.017, -0.012, 0.024), parent=root)
    # Chrome squeeze inflation trigger lever
    make_box("InflatorTrigger", (0.014, 0.018, 0.062), m_orange, location=(0, -0.046, -0.022),
             rotation=(math.radians(14), 0, 0), parent=root, bevel=0.0025)
    # Bottom brass air-line quick coupler
    make_lathe("AirLineCoupler", [
        (0.009, -0.118), (0.012, -0.114), (0.012, -0.098), (0.010, -0.092)
    ], 6, m_brass, axis='Z', location=(0, 0.012, 0), parent=root)

    # Top 68mm analog dial pressure gauge tilted toward mechanic's eyes!
    gauge_root = make_empty("AnalogGaugeRoot", location=(0, -0.008, 0.074), parent=root)
    gauge_root.rotation_euler = (math.radians(-28), 0, 0)
    # Protective orange-black rubber gauge boot
    make_lathe("GaugeRubberBoot", [
        (0.032, -0.018), (0.0375, -0.012), (0.0385, 0.008), (0.035, 0.016), (0.030, 0.016)
    ], 28, m_rubber, axis='Y', parent=gauge_root)
    make_lathe("GaugeAccentRing", [
        (0.0370, 0.005), (0.0390, 0.008), (0.0390, 0.012), (0.0365, 0.014)
    ], 28, m_orange, axis='Y', parent=gauge_root)
    # Crisp white dial face
    make_lathe("GaugeDialFace", [
        (0.0305, 0.008), (0.0305, 0.012)
    ], 28, m_dial, axis='Y', parent=gauge_root)
    # Green 240 kPa target arc marker on face
    make_box("TargetArc240", (0.012, 0.002, 0.005), m_green, location=(0.016, 0.0128, 0.012),
             rotation=(0, math.radians(-35), 0), parent=gauge_root, bevel=0.0004)
    # Independent rotating GaugeNeedle pivot
    needle_pivot = make_empty("GaugeNeedle", location=(0, 0.014, 0), parent=gauge_root)
    make_lathe("NeedleHub", [(0.0045, -0.001), (0.0045, 0.0025)], 14, m_rubber, axis='Y', parent=needle_pivot)
    make_box("NeedleBlade", (0.0026, 0.0016, 0.025), m_needle, location=(0, 0.001, 0.010), parent=needle_pivot, bevel=0.0003)

    # Front flexible inflation whip & brass clip-on air chuck (forward along -Y)
    make_lathe("InflatorNozzleNeck", [
        (0.011, -0.084), (0.009, -0.095), (0.007, -0.155), (0.009, -0.165)
    ], 16, m_rubber, axis='Y', location=(0, 0, 0.024), parent=root)
    make_lathe("BrassAirChuck", [
        (0.009, -0.164), (0.0125, -0.170), (0.0125, -0.194), (0.0085, -0.204)
    ], 6, m_brass, axis='Y', location=(0, 0, 0.024), parent=root)

    export_fbx("PneumaticInflatorGun.fbx", bake=False)


# =============================================================================
# 6. FloorWheelCradle.fbx
#    Heavy-duty tubular steel shop floor tyre inspection cradle with dual rollers
# =============================================================================
def build_floor_wheel_cradle():
    reset_scene()
    m_frame = get_mat("Mat_AnodizedTeal", (0.16, 0.52, 0.50), 0.30, 0.42)
    m_dark = get_mat("Mat_DarkGunmetal", (0.18, 0.21, 0.24), 0.36, 0.48)
    m_chrome = get_mat("Mat_ChromeSteel", (0.84, 0.88, 0.90), 0.44, 0.22)
    m_rubber = get_mat("Mat_MatteRubber", (0.11, 0.13, 0.15), 0.04, 0.80)

    root = make_empty("FloorWheelCradleRoot")
    # Heavy welded base skids with rubber feet
    for sy in (-1, 1):
        make_box(f"BaseSkid_{sy}", (0.64, 0.052, 0.042), m_dark, location=(0, sy * 0.16, 0.028), parent=root, bevel=0.005)
        for sx in (-1, 1):
            make_lathe(f"RubberFoot_{sx}_{sy}", [(0.026, 0.0), (0.026, 0.010)], 14, m_rubber,
                       axis='Z', location=(sx * 0.28, sy * 0.16, 0), parent=root)
    # Cross beams
    for sx in (-1, 1):
        make_box(f"CrossBeam_{sx}", (0.048, 0.36, 0.038), m_dark, location=(sx * 0.27, 0, 0.032), parent=root, bevel=0.004)
    # Angled teal tubular cradle uprights
    for sx in (-1, 1):
        make_box(f"SideUpright_{sx}", (0.042, 0.28, 0.28), m_frame, location=(sx * 0.25, 0, 0.16), parent=root, bevel=0.006)
    # Dual machined chrome free-spin tyre rollers so the wheel rotates smoothly on the floor cradle!
    for sx in (-1, 1):
        make_lathe(f"TyreRoller_{sx}", [
            (0.034, -0.145), (0.038, -0.140), (0.038, 0.140), (0.034, 0.145)
        ], 20, m_chrome, axis='Y', location=(sx * 0.185, 0, 0.145), parent=root)
    # Rear upright backstop cradle bar keeping the wheel safely vertical
    make_box("BackstopPost", (0.044, 0.044, 0.56), m_frame, location=(0, 0.165, 0.31), parent=root, bevel=0.005)
    make_box("BackstopPad", (0.34, 0.028, 0.14), m_rubber, location=(0, 0.132, 0.44), parent=root, bevel=0.006)

    export_fbx("FloorWheelCradle.fbx")


# =============================================================================
# 7. PassengerUnderdashTrim.fbx
#    Flush factory dark-vinyl passenger lower glovebox kick-panel (2 bolt tabs +
#    acoustic foam backing) + recessed HVAC blower snail plenum cavity behind it!
# =============================================================================
def build_passenger_underdash_trim():
    reset_scene()
    m_vinyl = get_mat("Mat_TrimVinyl", (0.20, 0.22, 0.23), 0.04, 0.72)
    m_dark = get_mat("Mat_DarkGunmetal", (0.14, 0.16, 0.18), 0.28, 0.55)
    m_foam = get_mat("Mat_MicrofiberCloth", (0.72, 0.64, 0.42), 0.0, 0.94)
    m_alloy = get_mat("Mat_BrushedAlloy", (0.76, 0.80, 0.84), 0.40, 0.30)
    m_rubber = get_mat("Mat_MatteRubber", (0.10, 0.12, 0.13), 0.04, 0.82)

    # 1. Removable flush outer trim cover (faces mechanic in -Z in Unity -> +Y in Blender)
    cover = make_empty("UnderdashTrimCoverRoot")
    # Gently curved contoured lower dash panel (width 0.38m, height 0.155m)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=12, y_segments=8, size=0.5)
    for v in bm.verts:
        vx = v.co.x * 0.38
        vz = v.co.y * 0.155
        vy = -0.012 * (1.0 - (v.co.x * 2.0) ** 2 * 0.35) + 0.010 * (v.co.y * 2.0) ** 2
        v.co = Vector((vx, vy, vz))
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.009)
    add_bm_obj("UnderdashVinylPanel", bm, m_vinyl, parent=cover, smooth=True, bevel=0.0015)

    # Subtle moulded horizontal styling ribs & finger pull recess so it looks 100% OEM Ashford64
    for i in range(3):
        make_box(f"TrimRib_{i}", (0.32, 0.004, 0.004), m_dark,
                 location=(0, 0.002, 0.028 - i * 0.022), parent=cover, bevel=0.0008)
    # Rear yellow-tan acoustic insulation pad (recessed cleanly on the back so front vinyl is 100% solid charcoal!)
    make_box("AcousticFoamBacking", (0.28, 0.008, 0.095), m_foam, location=(0, -0.026, 0.005), parent=cover, bevel=0.002)
    # 2 stamped steel lower mounting ears with bolt collars at X = ±0.148, Z = -0.068
    for sx in (-1, 1):
        make_box(f"TrimMountTab_{sx}", (0.036, 0.008, 0.032), m_dark,
                 location=(sx * 0.148, -0.004, -0.068), parent=cover, bevel=0.002)
        make_lathe(f"TrimBoltWasher_{sx}", [(0.006, -0.004), (0.011, -0.004), (0.011, 0.005), (0.006, 0.005)],
                   16, m_alloy, axis='Y', location=(sx * 0.148, 0.001, -0.068), parent=cover)

    # 2. Recessed deep HVAC blower plenum cavity (stays strictly INSIDE the outer 0.38 x 0.155m trim silhouette!)
    plenum = make_empty("HvacPlenumCavityRoot", location=(0.55, 0, 0))
    # Outer recessed box shroud strictly smaller (0.33 x 0.118m) & recessed behind y = -0.015 so zero edge pokes past the cover!
    make_box("PlenumRecessWall_Top", (0.33, 0.095, 0.010), m_dark, location=(0, -0.062, 0.056), parent=plenum, bevel=0.002)
    make_box("PlenumRecessWall_Bot", (0.33, 0.095, 0.010), m_dark, location=(0, -0.062, -0.056), parent=plenum, bevel=0.002)
    make_box("PlenumRecessWall_L", (0.012, 0.095, 0.120), m_dark, location=(-0.160, -0.062, 0), parent=plenum, bevel=0.002)
    make_box("PlenumRecessWall_R", (0.012, 0.095, 0.120), m_dark, location=(0.160, -0.062, 0), parent=plenum, bevel=0.002)
    make_box("PlenumBackBulkhead", (0.33, 0.012, 0.120), m_rubber, location=(0, -0.108, 0), parent=plenum, bevel=0.002)
    # Cylindrical blower motor snail housing tucked inside right side of cavity
    make_lathe("BlowerMotorScroll", [
        (0.048, -0.102), (0.052, -0.090), (0.052, -0.044), (0.046, -0.038), (0.022, -0.038)
    ], 24, m_rubber, axis='Y', location=(0.082, 0, 0.002), parent=plenum)
    make_lathe("BlowerMotorEndcap", [
        (0.020, -0.038), (0.020, -0.024), (0.015, -0.020)
    ], 18, m_alloy, axis='Y', location=(0.082, 0, 0.002), parent=plenum)
    # Recessed resistor mounting bezel on left-center of duct
    make_box("ResistorSocketBezel", (0.106, 0.020, 0.064), m_dark, location=(-0.042, -0.048, 0.002), parent=plenum, bevel=0.002)

    export_fbx("PassengerUnderdashTrim.fbx", bake=True)


# =============================================================================
# 8. CamshaftHeadInterior.fbx
#    3D OHC valvetrain interior revealed under Ashford64 ValveCover: machined
#    gasket deck, 8-lobe steel camshaft, timing sprocket, bearing caps & plug wells!
# =============================================================================
def build_camshaft_head_interior():
    reset_scene()
    m_alloy = get_mat("Mat_BrushedAlloy", (0.76, 0.80, 0.83), 0.44, 0.30)
    m_chrome = get_mat("Mat_ChromeSteel", (0.86, 0.89, 0.92), 0.55, 0.18)
    m_dark = get_mat("Mat_DarkGunmetal", (0.15, 0.17, 0.19), 0.35, 0.48)
    m_oil = get_mat("Mat_WornPad", (0.16, 0.12, 0.09), 0.15, 0.22)
    m_brass = get_mat("Mat_MachinedBrass", (0.84, 0.65, 0.26), 0.48, 0.26)

    root = make_empty("CamshaftHeadRoot")
    w, l = 0.376, 0.522
    # Machined perimeter gasket flange matching ValveCover
    make_box("HeadDeckRail_L", (0.022, l, 0.016), m_alloy, location=(-w * 0.5, 0, 0), parent=root, bevel=0.002)
    make_box("HeadDeckRail_R", (0.022, l, 0.016), m_alloy, location=(w * 0.5, 0, 0), parent=root, bevel=0.002)
    make_box("HeadDeckRail_F", (w + 0.022, 0.022, 0.016), m_alloy, location=(0, -l * 0.5, 0), parent=root, bevel=0.002)
    make_box("HeadDeckRail_B", (w + 0.022, 0.022, 0.016), m_alloy, location=(0, l * 0.5, 0), parent=root, bevel=0.002)
    # Dark oil-gallery floor pan
    make_box("HeadOilFloor", (w - 0.016, l - 0.016, 0.008), m_oil, location=(0, 0, -0.006), parent=root, bevel=0.001)

    # Central steel OHC camshaft shaft + 8 cam lobes along Y (vehicle Z)
    make_lathe("CamshaftMainBar", [(0.015, -0.225), (0.015, 0.225)], 20, m_chrome, axis='Y', location=(-0.032, 0, 0.024), parent=root)
    lobe_angles = (0, 90, 180, 270, 45, 135, 225, 315)
    for i in range(8):
        ly = -0.185 + i * 0.053
        ang = math.radians(lobe_angles[i])
        make_box(f"CamLobe_{i}", (0.036, 0.014, 0.048), m_chrome,
                 location=(-0.032, ly, 0.024), rotation=(0, ang, 0), parent=root, bevel=0.005)

    # Rocker shaft + 4 cast bearing caps & spark plug tubes
    make_lathe("RockerShaftBar", [(0.011, -0.215), (0.011, 0.215)], 16, m_alloy, axis='Y', location=(0.048, 0, 0.022), parent=root)
    for idx, cy in enumerate((-0.16, -0.053, 0.053, 0.16)):
        make_box(f"CamBearingBridge_{idx}", (0.145, 0.026, 0.028), m_alloy,
                 location=(0.006, cy, 0.032), parent=root, bevel=0.003)
        for bx in (-0.052, 0.062):
            make_lathe(f"BridgeBolt_{idx}_{bx:.2f}", [(0.0065, 0), (0.0065, 0.008)],
                       6, m_brass, axis='Z', location=(bx, cy, 0.046), parent=root)
        make_lathe(f"SparkPlugTube_{idx}", [
            (0.022, -0.004), (0.022, 0.038), (0.017, 0.038)
        ], 18, m_dark, axis='Z', location=(0.112, cy, 0.0), parent=root)

    # Front timing chain sprocket wheel (at -Y in Blender -> +Z front of engine in Unity!)
    make_lathe("TimingSprocket", [
        (0.018, -0.242), (0.056, -0.242), (0.058, -0.232), (0.056, -0.224), (0.018, -0.224)
    ], 28, m_dark, axis='Y', location=(-0.032, 0, 0.024), parent=root, flute_depth=0.0025, flute_count=24)
    make_lathe("TimingSprocketHub", [(0.020, -0.247), (0.020, -0.240)], 6, m_chrome, axis='Y', location=(-0.032, 0, 0.024), parent=root)

    export_fbx("CamshaftHeadInterior.fbx", bake=True)


# =============================================================================
# 9. TrunkTailLampAssembly.fbx
#    Car #3 open-boot right tail-lamp service unit: removable felt access cover,
#    recessed reflector backshell, corroded burnt bulb socket & fresh brass socket!
# =============================================================================
def build_trunk_taillamp_assembly():
    reset_scene()
    m_felt = get_mat("Mat_TrimVinyl", (0.19, 0.21, 0.22), 0.02, 0.88)
    m_dark = get_mat("Mat_DarkGunmetal", (0.15, 0.18, 0.20), 0.30, 0.50)
    m_alloy = get_mat("Mat_BrushedAlloy", (0.78, 0.82, 0.85), 0.42, 0.28)
    m_brass = get_mat("Mat_MachinedBrass", (0.88, 0.68, 0.28), 0.50, 0.24)
    m_teal = get_mat("Mat_AnodizedTeal", (0.17, 0.64, 0.60), 0.28, 0.36)
    m_burnt = get_mat("Mat_WornPad", (0.20, 0.16, 0.14), 0.12, 0.75)
    m_glass = get_mat("Mat_DialFace", (0.94, 0.96, 0.98), 0.05, 0.12)

    # 1. Removable carpeted trunk inner access panel (0.24 x 0.15m)
    cover = make_empty("TrunkAccessCoverRoot")
    make_box("FeltCoverPlate", (0.24, 0.012, 0.15), m_felt, location=(0, 0, 0), parent=cover, bevel=0.003)
    make_box("CoverFingerTab", (0.065, 0.018, 0.022), m_dark, location=(-0.065, 0.008, 0.042), parent=cover, bevel=0.002)
    make_lathe("CoverBoltCollar", [(0.006, -0.007), (0.013, -0.007), (0.013, 0.008), (0.006, 0.008)],
               16, m_alloy, axis='Y', location=(0.078, 0, 0), parent=cover)

    # 2. Stationary recessed tail-lamp backshell inside trunk wall
    housing = make_empty("TailLampBackshellRoot", location=(0.38, 0, 0))
    make_box("LampInnerReflectorBox", (0.22, 0.055, 0.135), m_dark, location=(0, -0.036, 0), parent=housing, bevel=0.004)
    make_lathe("SocketPortRing", [(0.026, -0.018), (0.032, -0.012), (0.032, -0.004), (0.024, -0.004)],
               22, m_alloy, axis='Y', location=(-0.025, 0, 0), parent=housing)

    # 3. Corroded/burnt bulb carrier & 4. Fresh dual-filament bulb carrier
    def make_bulb_holder(rname, base_mat, globe_mat, x_off):
        b_root = make_empty(rname, location=(x_off, 0, 0))
        make_lathe(rname + "_Grip", [
            (0.018, 0.012), (0.024, 0.006), (0.024, -0.006), (0.016, -0.010)
        ], 18, base_mat, axis='Y', parent=b_root, flute_depth=0.0015, flute_count=8)
        make_lathe(rname + "_BrassBayonet", [
            (0.011, -0.010), (0.011, -0.030), (0.009, -0.033)
        ], 16, m_brass, axis='Y', parent=b_root)
        make_lathe(rname + "_GlassBulb", [
            (0.008, -0.030), (0.0155, -0.042), (0.0155, -0.056), (0.006, -0.064), (0.001, -0.066)
        ], 18, globe_mat, axis='Y', parent=b_root)
        return b_root

    make_bulb_holder("CorrodedBulbHolderRoot", m_burnt, m_burnt, 0.72)
    make_bulb_holder("FreshBulbHolderRoot", m_teal, m_glass, 0.92)

    export_fbx("TrunkTailLampAssembly.fbx", bake=True)


if __name__ == "__main__":
    build_ignition_and_hvac()
    build_blower_resistor()
    build_valve_gasket()
    build_brake_hub_assembly()
    build_inflator_gun()
    build_floor_wheel_cradle()
    build_passenger_underdash_trim()
    build_camshaft_head_interior()
    build_trunk_taillamp_assembly()
    print("ALL_OVERHAUL_FBX_EXPORTED_OK")
