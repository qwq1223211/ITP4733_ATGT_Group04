"""
Blender 4.2 High-Detail Shop Tools & Pro Upgrade Kit Generator:
Exports 12 studio-grade multi-material FBX models into:
  Assets/CarRepair/Resources/ShopTools/

Covers all 8 physical shelf tools in ShopToolCatalog:
  1. ShopTool_SocketSet.fbx       (socket-set)
  2. ShopTool_ScrewdriverSet.fbx  (screwdriver)
  3. ShopTool_BallPeenHammer.fbx  (hammer)
  4. ShopTool_LockingPliers.fbx   (pliers)
  5. ShopTool_OilCan.fbx          (oil-can)
  6. ShopTool_WorkLight.fbx       (work-light)
  7. ShopTool_ServiceGloves.fbx   (gloves)
  8. ShopTool_TrolleyJack.fbx     (trolley-jack, bake=False for LiftArmPivot & PumpHandlePivot)

Plus all 4 WorkshopShift ToolUpgrade showcase / handheld assemblies:
  9.  Upgrade_TurboWashGun.fbx    (TurboWash)
  10. Upgrade_SpeedRatchetPro.fbx (SpeedRatchet, bake=False)
  11. Upgrade_MagneticCobLamp.fbx (LedLamp, bake=False)
  12. Upgrade_ProDiagnosticKit.fbx(ProKit)
"""
import os
import sys
import json
import math
import bpy

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

from studio_core import (
    reset_scene, standard_palette, make_empty, make_box, make_lathe,
    make_extruded_profile, make_loft_surface, make_tube_along_path,
    export_fbx, render_multiview
)


# 1. Socket Set (socket-set)
def build_socket_set(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_SocketSet")
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.025), parent=root)

    # Molded anodized tool case base + foam tray
    make_box("CaseBase", (0.250, 0.155, 0.028), pal["teal"], location=(0, 0, 0.014), parent=root, bevel=0.006)
    make_box("FoamInsert", (0.234, 0.138, 0.012), pal["rubber"], location=(0, 0, 0.024), parent=root, bevel=0.003)
    for sx in (-0.075, 0.075):
        make_box(f"FrontLatch_{sx:.2f}", (0.028, 0.010, 0.016), pal["chrome"],
                 location=(sx, -0.080, 0.020), parent=root, bevel=0.002)

    # Open hinged lid (tilted 98 deg at rear +Y)
    lid_piv = make_empty("LidPivot", location=(0, 0.076, 0.028), parent=root)
    lid = make_box("CaseLid", (0.250, 0.152, 0.016), pal["teal"],
                   location=(0, 0.012, 0.076), rotation=(math.radians(82), 0, 0), parent=lid_piv, bevel=0.006)
    make_box("LidBrandPlate", (0.140, 0.042, 0.004), pal["gold"],
             location=(0, -0.008, 0.002), parent=lid, bevel=0.001)

    # Forged Chrome Ratchet nestled in front slot
    make_lathe("SetRatchetGrip", [(0.012, -0.092), (0.015, -0.055), (0.013, -0.015)],
               18, pal["rubber"], axis='X', location=(0, -0.032, 0.036), parent=root, flute_depth=0.001, flute_count=10)
    make_box("SetRatchetShank", (0.095, 0.014, 0.009), pal["chrome"],
             location=(0.032, -0.032, 0.036), parent=root, bevel=0.002)
    make_lathe("SetRatchetHead", [(0.020, -0.007), (0.021, 0.007)],
               22, pal["chrome"], axis='Z', location=(0.082, -0.032, 0.036), parent=root)
    make_lathe("SetExtensionBar", [(0.006, -0.045), (0.006, 0.045), (0.0085, 0.058)],
               16, pal["chrome"], axis='X', location=(-0.055, 0.008, 0.034), parent=root)

    # 6 metric knurled chrome sockets with TitaniumGold ID bands
    for i in range(6):
        r = 0.0085 + i * 0.0016
        sx = -0.092 + i * 0.037
        make_lathe(f"MetricSocket_{i}", [(r, 0.0), (r, 0.030), (r * 0.88, 0.033)],
                   20, pal["chrome"], axis='Z', location=(sx, 0.042, 0.026), parent=root,
                   flute_depth=0.0005, flute_count=18)
        make_lathe(f"SocketBand_{i}", [(r + 0.0006, 0.008), (r + 0.0006, 0.014)],
                   20, pal["gold"], axis='Z', location=(sx, 0.042, 0.026), parent=root)

    manifest = export_fbx("ShopTools", "ShopTool_SocketSet.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "ShopTool_SocketSet", [
            ("iso", (-0.28, -0.32, 0.24), (0.0, 0.01, 0.05), 45),
            ("top", ( 0.02, -0.12, 0.36), (0.0, 0.02, 0.03), 45),
        ])
    return manifest


# 2. Screwdriver Set (screwdriver)
def build_screwdriver_set(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_ScrewdriverSet")
    make_empty("Ref_GripAttach", location=(0.0, -0.045, 0.022), parent=root)

    # Molded organizer clip bar
    make_box("HolderClipBar", (0.115, 0.026, 0.016), pal["dark"], location=(0, 0.015, 0.008), parent=root, bevel=0.003)

    for idx, (sx, accent_mat, is_phillips) in enumerate(((-0.032, pal["orange"], True), (0.032, pal["teal"], False))):
        # Ergonomic fluted two-tone handle along Y (-Y = tip forward -> Unity +Z)
        make_lathe(
            f"DriverHandle_{idx}",
            [(0.012, 0.115), (0.0175, 0.102), (0.0165, 0.068), (0.0135, 0.042),
             (0.0180, 0.024), (0.0120, 0.014)],
            20, pal["rubber"], axis='Y', location=(sx, 0, 0.020), parent=root,
            flute_depth=0.0018, flute_count=6
        )
        make_lathe(
            f"DriverAccentCollar_{idx}",
            [(0.0168, 0.065), (0.0168, 0.095)],
            20, accent_mat, axis='Y', location=(sx, 0, 0.020), parent=root
        )
        make_lathe(
            f"DriverBolster_{idx}",
            [(0.009, 0.002), (0.009, 0.015)],
            6, pal["chrome"], axis='Y', location=(sx, 0, 0.020), parent=root
        )
        # Chrome-vanadium shaft
        shaft_len = 0.115 if is_phillips else 0.130
        make_lathe(
            f"DriverShaft_{idx}",
            [(0.0035, -shaft_len), (0.0035, 0.004)],
            16, pal["chrome"], axis='Y', location=(sx, 0, 0.020), parent=root
        )
        # Magnetic black-oxide precision tip
        if is_phillips:
            for rot_y in (0, 90):
                make_box(f"PhillipsCross_{rot_y}", (0.0068, 0.018, 0.0016), pal["dark"],
                         location=(sx, -shaft_len - 0.006, 0.020),
                         rotation=(0, math.radians(rot_y), 0), parent=root, bevel=0.0003)
        else:
            make_box("SlottedFlatTip", (0.0082, 0.018, 0.0016), pal["dark"],
                     location=(sx, -shaft_len - 0.006, 0.020), parent=root, bevel=0.0003)

    manifest = export_fbx("ShopTools", "ShopTool_ScrewdriverSet.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_ScrewdriverSet", [
            ("iso", (-0.22, -0.26, 0.18), (0.0, -0.01, 0.02), 45),
            ("top", ( 0.00, -0.04, 0.34), (0.0, -0.01, 0.02), 45),
        ])
    return manifest


# 3. Ball-Peen Hammer (hammer)
def build_ball_peen_hammer(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_BallPeenHammer")
    make_empty("Ref_GripAttach", location=(0.0, 0.065, 0.022), parent=root)

    # Sculpted hickory/walnut oval ergonomic shaft with vulcanized rubber grip sleeve
    make_lathe(
        "HickoryHandle",
        [(0.013, 0.155), (0.017, 0.145), (0.014, 0.065), (0.0115, -0.045),
         (0.0155, -0.115), (0.0135, -0.148)],
        22, pal["walnut"], axis='Y', location=(0, 0, 0.024), parent=root, oval_u=0.76, oval_v=1.18
    )
    make_lathe(
        "RubberGripSleeve",
        [(0.0152, 0.030), (0.0176, 0.142)],
        22, pal["rubber"], axis='Y', location=(0, 0, 0.024), parent=root,
        oval_u=0.78, oval_v=1.18, flute_depth=0.0008, flute_count=12
    )

    # Drop-forged gunmetal central head + polished striking face (-X) + hemispherical ball peen (+X)
    head_y = -0.122
    make_box("ForgedEyeCheeks", (0.048, 0.036, 0.034), pal["dark"],
             location=(0, head_y, 0.024), parent=root, bevel=0.006)
    # Flat chamfered striking poll (-X)
    make_lathe(
        "PolishedStrikePoll",
        [(0.015, -0.022), (0.013, -0.038), (0.0185, -0.056), (0.0185, -0.066), (0.016, -0.069)],
        24, pal["chrome"], axis='X', location=(0, head_y, 0.024), parent=root
    )
    # Hemispherical ball peen (+X)
    ball_prof = [(0.015, 0.022), (0.0125, 0.036), (0.0165, 0.048)]
    for k in range(7):
        ang = (k / 6.0) * (math.pi * 0.5)
        ball_prof.append((max(0.0008, math.cos(ang) * 0.0165), 0.048 + math.sin(ang) * 0.0165))
    make_lathe("BallPeenFace", ball_prof, 24, pal["chrome"], axis='X', location=(0, head_y, 0.024), parent=root)

    manifest = export_fbx("ShopTools", "ShopTool_BallPeenHammer.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_BallPeenHammer", [
            ("iso", (-0.24, -0.28, 0.20), (0.0, -0.02, 0.025), 45),
            ("top", ( 0.00, -0.02, 0.36), (0.0, -0.02, 0.025), 45),
        ])
    return manifest


# 4. Locking Pliers / Vise-Grip (pliers)
def build_locking_pliers(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_LockingPliers")
    make_empty("Ref_GripAttach", location=(0.0, 0.035, 0.018), parent=root)

    # Upper & Lower curved serrated forged steel jaws (pointing -Y)
    upper_jaw_pts = [(-0.105, 0.003), (-0.102, 0.018), (-0.055, 0.028), (-0.020, 0.022), (-0.020, 0.004)]
    lower_jaw_pts = [(-0.102, -0.002), (-0.020, -0.003), (-0.020, -0.020), (-0.058, -0.024), (-0.100, -0.014)]
    # Extrude along Z so pliers lie flat on shelf!
    make_extruded_profile("UpperForgedJaw", [(-0.018, -0.105), (0.002, -0.105), (0.004, -0.025), (-0.026, -0.035)],
                          0.013, pal["chrome"], axis='Z', location=(-0.006, 0, 0.016), parent=root, bevel=0.002)
    make_extruded_profile("LowerForgedJaw", [(-0.002, -0.102), (0.018, -0.102), (0.024, -0.035), (-0.002, -0.025)],
                          0.013, pal["chrome"], axis='Z', location=(0.006, 0, 0.016), parent=root, bevel=0.002)

    # Serrated jaw teeth & main pivot rivet
    for i in range(5):
        make_box(f"JawTooth_{i}", (0.003, 0.004, 0.012), pal["dark"],
                 location=(0.0, -0.095 + i * 0.011, 0.016), parent=root, bevel=0.0005)
    make_lathe("MainPivotRivet", [(0.007, -0.009), (0.007, 0.009)], 16, pal["brass"],
               axis='Z', location=(-0.010, -0.032, 0.016), parent=root)

    # Stamped steel handles + MechanicRed vinyl comfort grips + knurled thumbscrew
    make_box("HandleUpperBody", (0.018, 0.125, 0.016), pal["red"],
             location=(-0.018, 0.032, 0.016), rotation=(0, 0, math.radians(-5)), parent=root, bevel=0.004)
    make_box("HandleLowerBody", (0.016, 0.115, 0.015), pal["red"],
             location=(0.019, 0.030, 0.016), rotation=(0, 0, math.radians(7)), parent=root, bevel=0.004)
    make_box("ToggleLinkBar", (0.010, 0.068, 0.010), pal["alloy"],
             location=(0.002, 0.028, 0.016), rotation=(0, 0, math.radians(-16)), parent=root, bevel=0.002)
    make_box("QuickReleaseTrigger", (0.008, 0.048, 0.009), pal["chrome"],
             location=(0.012, 0.055, 0.016), rotation=(0, 0, math.radians(4)), parent=root, bevel=0.0015)
    # Knurled adjustment screw at end of upper handle
    make_lathe("KnurledAdjustScrew", [(0.005, 0.0), (0.005, 0.018), (0.0105, 0.020), (0.0105, 0.038)],
               20, pal["chrome"], axis='Y', location=(-0.023, 0.088, 0.016), parent=root,
               flute_depth=0.001, flute_count=16)

    manifest = export_fbx("ShopTools", "ShopTool_LockingPliers.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_LockingPliers", [
            ("iso", (-0.20, -0.24, 0.18), (0.0, -0.01, 0.02), 45),
            ("top", ( 0.00, -0.01, 0.32), (0.0, -0.01, 0.02), 45),
        ])
    return manifest


# 5. Pressurized Metal Oil Can (oil-can)
def build_oil_can(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_OilCan")
    make_empty("Ref_GripAttach", location=(0.0, 0.045, 0.065), parent=root)

    # Tapered spun-metal reservoir body
    make_lathe(
        "OilReservoirBody",
        [(0.054, 0.0), (0.056, 0.006), (0.054, 0.014), (0.046, 0.105), (0.028, 0.118), (0.022, 0.122)],
        32, pal["teal"], axis='Z', location=(0, 0, 0), parent=root
    )
    # Knurled brass filler cap collar
    make_lathe(
        "BrassFillerCollar",
        [(0.024, 0.118), (0.025, 0.134), (0.014, 0.138)],
        24, pal["brass"], axis='Z', location=(0, 0, 0), parent=root, flute_depth=0.0008, flute_count=20
    )
    # Rear loop handle + thumb pump trigger
    make_tube_along_path(
        "RearCarryHandle",
        [(0.0, 0.042, 0.098), (0.0, 0.082, 0.092), (0.0, 0.084, 0.042), (0.0, 0.050, 0.032)],
        0.0055, pal["dark"], parent=root
    )
    make_box("ThumbPumpTrigger", (0.014, 0.052, 0.008), pal["orange"],
             location=(0.0, 0.048, 0.126), rotation=(math.radians(-18), 0, 0), parent=root, bevel=0.002)

    # Graceful curved brass precision spout extending forward (-Y) and upward (+Z)
    make_tube_along_path(
        "CurvedBrassSpout",
        [(0.0, 0.0, 0.135), (0.0, -0.022, 0.168), (0.0, -0.068, 0.192), (0.0, -0.115, 0.205)],
        0.0042, pal["brass"], parent=root
    )
    make_lathe("SpoutNozzleTip", [(0.0055, 0.0), (0.0028, -0.016)], 14, pal["chrome"],
               axis='Y', location=(0.0, -0.115, 0.205), parent=root)

    manifest = export_fbx("ShopTools", "ShopTool_OilCan.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_OilCan", [
            ("iso", (-0.24, -0.28, 0.24), (0.0, -0.02, 0.09), 45),
            ("side", (-0.32, -0.02, 0.12), (0.0, -0.02, 0.09), 45),
        ])
    return manifest


# 6. Portable COB LED Flood Work Light (work-light)
def build_work_light(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_WorkLight")
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.215), parent=root)

    # Tubular H-frame floor stand in CautionYellow + foam carry grip
    make_tube_along_path(
        "StandBaseHFrame",
        [(-0.085, -0.068, 0.012), (-0.085, 0.068, 0.012), (0.085, 0.068, 0.012), (0.085, -0.068, 0.012)],
        0.0085, pal["yellow"], parent=root
    )
    make_tube_along_path(
        "UprightCarryUFrame",
        [(-0.092, 0.0, 0.015), (-0.098, 0.0, 0.125), (-0.065, 0.0, 0.215),
         (0.065, 0.0, 0.215), (0.098, 0.0, 0.125), (0.092, 0.0, 0.015)],
        0.008, pal["yellow"], parent=root
    )
    make_lathe("FoamTopGrip", [(0.013, -0.048), (0.013, 0.048)], 18, pal["rubber"],
               axis='X', location=(0, 0, 0.215), parent=root)

    # Die-cast finned floodlight head with hollow yellow bezel framing bright COB emitter!
    head = make_box("FloodHousing", (0.172, 0.046, 0.128), pal["dark"],
                    location=(0, -0.006, 0.118), rotation=(math.radians(-10), 0, 0), parent=root, bevel=0.008)
    for sz in (-0.060, 0.060):
        make_box(f"SafetyBezelH_{sz:.3f}", (0.180, 0.018, 0.016), pal["yellow"],
                 location=(0, -0.022, sz), parent=head, bevel=0.004)
    for sx in (-0.082, 0.082):
        make_box(f"SafetyBezelV_{sx:.3f}", (0.016, 0.018, 0.136), pal["yellow"],
                 location=(sx, -0.022, 0), parent=head, bevel=0.004)
    make_box("CobEmitterArray", (0.146, 0.006, 0.102), pal["led_white"],
             location=(0, -0.026, 0), parent=head, bevel=0.002)
    for i in range(7):
        make_box(f"CoolingFin_{i}", (0.005, 0.018, 0.112), pal["alloy"],
                 location=(-0.066 + i * 0.022, 0.028, 0), parent=head, bevel=0.001)
    for sx in (-1, 1):
        make_lathe(f"TiltLockKnob_{sx}", [(0.015, 0.0), (0.015, 0.014)], 12, pal["orange"],
                   axis='X', location=(sx * 0.098, 0, 0.118), rotation=(0, 0, 0 if sx > 0 else math.pi),
                   parent=root, flute_depth=0.002, flute_count=6)

    manifest = export_fbx("ShopTools", "ShopTool_WorkLight.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_WorkLight", [
            ("iso", (-0.28, -0.32, 0.24), (0.0, 0.0, 0.11), 45),
            ("rear", (0.24,  0.30, 0.22), (0.0, 0.0, 0.11), 45),
        ])
    return manifest


# 7. Mechanic Service Gloves Pair (gloves)
def build_service_gloves(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_ServiceGloves")
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.022), parent=root)

    for side_idx, (sx, yaw_deg) in enumerate(((-0.056, 8.0), (0.056, -10.0))):
        hand_sign = -1 if side_idx == 0 else 1
        g_root = make_empty(f"Glove_{'L' if side_idx == 0 else 'R'}",
                            location=(sx, 0, 0.016), rotation=(0, 0, math.radians(yaw_deg)), parent=root)
        # Neoprene velcro wrist cuff + safety hi-vis strip
        make_box(f"WristCuff_{side_idx}", (0.072, 0.052, 0.026), pal["rubber"],
                 location=(0, 0.058, 0.002), parent=g_root, bevel=0.008)
        make_box(f"VelcroStrap_{side_idx}", (0.075, 0.022, 0.029), pal["orange"],
                 location=(0, 0.056, 0.003), parent=g_root, bevel=0.004)
        # Contoured suede palm & backhand + black TPR knuckle armor
        make_box(f"GlovePalm_{side_idx}", (0.082, 0.082, 0.028), pal["leather_tan"],
                 location=(0, -0.002, 0.003), parent=g_root, bevel=0.011)
        make_box(f"TprKnuckleGuard_{side_idx}", (0.074, 0.024, 0.008), pal["dark"],
                 location=(0, -0.024, 0.017), parent=g_root, bevel=0.003)

        # 4 sculpted slightly-curled fingers along -Y
        finger_lens = (0.054, 0.064, 0.060, 0.048)
        for fi in range(4):
            fx = (-0.0285 + fi * 0.019) * (-hand_sign)
            flen = finger_lens[fi]
            make_tube_along_path(
                f"Finger_{side_idx}_{fi}",
                [(fx, -0.038, 0.005), (fx, -0.038 - flen * 0.55, 0.007), (fx, -0.038 - flen, 0.001)],
                0.0085, pal["leather_tan"], parent=g_root
            )
        # Angled thumb
        tx = 0.040 * (-hand_sign)
        make_tube_along_path(
            f"Thumb_{side_idx}",
            [(tx * 0.75, 0.018, 0.002), (tx * 1.18, -0.015, 0.004), (tx * 1.25, -0.042, 0.001)],
            0.0095, pal["leather_tan"], parent=g_root
        )

    manifest = export_fbx("ShopTools", "ShopTool_ServiceGloves.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "ShopTool_ServiceGloves", [
            ("iso", (-0.22, -0.26, 0.20), (0.0, 0.0, 0.02), 45),
            ("top", ( 0.00, -0.02, 0.34), (0.0, 0.0, 0.02), 45),
        ])
    return manifest


# 8. 2.5-Ton Low-Profile Hydraulic Trolley Jack (trolley-jack, bake=False!)
def build_trolley_jack(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("ShopTool_TrolleyJack")
    make_empty("Ref_GripAttach", location=(0.0, 0.240, 0.145), parent=root)

    # Heavy sculpted side chassis plates
    for sx in (-0.062, 0.062):
        pts = [(-0.175, 0.018), (0.165, 0.018), (0.165, 0.088), (0.035, 0.095), (-0.115, 0.056), (-0.175, 0.044)]
        make_extruded_profile(f"JackSidePlate_{sx:.3f}", pts, 0.010, pal["red"],
                              axis='X', location=(sx, 0, 0), parent=root, bevel=0.002)

    # Cross tie-rods, hydraulic cylinder & front/rear steel rollers + swivel casters
    make_box("HydraulicCylinder", (0.072, 0.155, 0.052), pal["dark"],
             location=(0, 0.045, 0.046), parent=root, bevel=0.008)
    for sx in (-0.076, 0.076):
        make_lathe(f"FrontRoller_{sx:.3f}", [(0.024, -0.012), (0.024, 0.012)], 20, pal["chrome"],
                   axis='X', location=(sx, -0.145, 0.024), parent=root)
        make_lathe(f"RearCaster_{sx:.3f}", [(0.018, -0.008), (0.018, 0.008)], 18, pal["dark"],
                   axis='X', location=(sx * 1.05, 0.135, 0.018), parent=root)

    # Articulated Lift Arm Pivot + Rubber Slotted Saddle
    arm_piv = make_empty("LiftArmPivot", location=(0, 0.085, 0.068), parent=root)
    arm = make_box("LiftBoomArm", (0.086, 0.215, 0.028), pal["alloy"],
                   location=(0, -0.095, 0.028), rotation=(math.radians(-14), 0, 0), parent=arm_piv, bevel=0.005)
    saddle = make_lathe("RubberJackSaddle", [(0.046, 0.0), (0.048, 0.016)], 24, pal["rubber"],
                        axis='Z', location=(0, -0.195, 0.062), parent=arm_piv, flute_depth=0.003, flute_count=4)

    # Articulated Pump Handle Socket & Knurled Two-Piece Lever
    h_piv = make_empty("PumpHandlePivot", location=(0, 0.148, 0.068), parent=root)
    make_box("HandleYoke", (0.046, 0.048, 0.042), pal["dark"], location=(0, 0.015, 0.010), parent=h_piv, bevel=0.004)
    make_tube_along_path(
        "PumpLeverPole",
        [(0, 0.02, 0.015), (0, 0.16, 0.115), (0, 0.30, 0.215)],
        0.011, pal["chrome"], parent=h_piv
    )
    make_tube_along_path(
        "PumpFoamGrip",
        [(0, 0.20, 0.144), (0, 0.31, 0.222)],
        0.014, pal["rubber"], parent=h_piv
    )

    manifest = export_fbx("ShopTools", "ShopTool_TrolleyJack.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "ShopTool_TrolleyJack", [
            ("iso", (-0.36, -0.38, 0.28), (0.0, 0.04, 0.08), 42),
            ("side", (-0.48,  0.05, 0.16), (0.0, 0.05, 0.08), 42),
        ])
    return manifest


# 9. Upgrade #0: Turbo Wash Gun (Upgrade_TurboWashGun.fbx)
def build_upgrade_turbo_wash(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Upgrade_TurboWashGun")
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.0), parent=root)
    make_empty("Ref_SprayNozzle", location=(0.0, -0.385, 0.036), parent=root)

    # Pistol handle & trigger guard
    make_lathe("WashPistolGrip", [(0.015, -0.098), (0.019, -0.055), (0.018, 0.015)],
               20, pal["rubber"], axis='Z', rotation=(math.radians(-15), 0, 0), parent=root,
               flute_depth=0.001, flute_count=10)
    make_box("WashReceiverBody", (0.038, 0.155, 0.048), pal["teal"],
             location=(0, -0.045, 0.034), parent=root, bevel=0.008)
    make_box("SafetyTrigger", (0.012, 0.018, 0.068), pal["orange"],
             location=(0, -0.058, -0.018), rotation=(math.radians(14), 0, 0), parent=root, bevel=0.002)
    make_tube_along_path(
        "TriggerGuardLoop",
        [(0, -0.022, -0.068), (0, -0.088, -0.058), (0, -0.095, 0.012)],
        0.005, pal["dark"], parent=root
    )
    # Stainless high-pressure lance + AnodizedCyan rotary turbo nozzle + brass coupler
    make_lathe("StainlessLance", [(0.007, -0.320), (0.009, -0.120)], 18, pal["chrome"],
               axis='Y', location=(0, 0, 0.036), parent=root)
    make_lathe("RotaryTurboNozzle", [(0.012, -0.385), (0.022, -0.355), (0.022, -0.322), (0.013, -0.315)],
               24, pal["cyan"], axis='Y', location=(0, 0, 0.036), parent=root, flute_depth=0.0014, flute_count=12)
    make_lathe("BrassHoseFitting", [(0.011, -0.122), (0.013, -0.098)], 6, pal["brass"],
               axis='Z', location=(0, 0.026, 0), parent=root)

    manifest = export_fbx("ShopTools", "Upgrade_TurboWashGun.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "Upgrade_TurboWashGun", [
            ("iso", (-0.34, -0.36, 0.22), (0.0, -0.16, 0.01), 45),
        ])
    return manifest


# 10. Upgrade #1: 72-Tooth Titanium Speed Ratchet Pro (Upgrade_SpeedRatchetPro.fbx)
#     Exact physical envelope match for WorkshopBelt / WorkshopToolContact!
def build_upgrade_speed_ratchet(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Upgrade_SpeedRatchetPro")
    # Blender -Y = Unity +Z (shank forward), Blender -Z = Unity -Y (socket tip down at y=0.133, z=-0.043 in Unity -> y=-0.133, z=-0.043 in Blender)
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.0), parent=root)
    make_empty("Ref_SocketTip", location=(0.0, -0.133, -0.043), parent=root)

    # Ergonomic contoured grip with TitaniumGold inlay
    make_lathe(
        "ProRatchetGrip",
        [(0.012, 0.054), (0.0165, 0.046), (0.015, 0.012), (0.017, -0.015), (0.018, -0.046), (0.013, -0.052)],
        22, pal["rubber"], axis='Y', parent=root, oval_u=1.08, oval_v=0.92, flute_depth=0.0008, flute_count=14
    )
    for sx in (-0.016, 0.016):
        make_box(f"TitaniumGripInlay_{sx:.3f}", (0.005, 0.076, 0.011), pal["gold"],
                 location=(sx, 0.004, 0.0), parent=root, bevel=0.0015)

    # Forged Chrome I-Beam Shank + Teardrop 72T Head + Reverse Pawl + Deep Socket
    make_box("ForgedShank", (0.017, 0.072, 0.010), pal["chrome"],
             location=(0, -0.084, 0.0), parent=root, bevel=0.0025)
    make_lathe("TeardropHead", [(0.021, -0.008), (0.022, 0.008)], 28, pal["chrome"],
               axis='Z', location=(0, -0.133, 0.0), parent=root)
    pawl = make_empty("ReversePawl", location=(0, -0.133, 0.009), parent=root)
    make_box("ReverseSelectorLever", (0.012, 0.022, 0.005), pal["gold"],
             location=(0, 0.006, 0.002), parent=pawl, bevel=0.001)
    # Deep socket extending along -Z (Unity -Y)
    make_lathe(
        "DeepImpactSocket",
        [(0.0135, -0.043), (0.0145, -0.040), (0.0145, -0.012), (0.011, -0.008)],
        24, pal["dark"], axis='Z', location=(0, -0.133, 0.0), parent=root, flute_depth=0.0005, flute_count=18
    )
    make_lathe("SocketTitaniumRing", [(0.0150, -0.032), (0.0150, -0.024)], 24, pal["gold"],
               axis='Z', location=(0, -0.133, 0.0), parent=root)

    manifest = export_fbx("ShopTools", "Upgrade_SpeedRatchetPro.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "Upgrade_SpeedRatchetPro", [
            ("iso", (-0.18, -0.22, 0.14), (0.0, -0.05, -0.01), 45),
        ])
    return manifest


# 11. Upgrade #2: Magnetic Folding COB Inspection Lamp (Upgrade_MagneticCobLamp.fbx)
def build_upgrade_cob_lamp(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Upgrade_MagneticCobLamp")
    make_empty("Ref_GripAttach", location=(0.0, 0.0, 0.065), parent=root)

    # Anodized magnetic base & body
    make_lathe("MagneticBase", [(0.022, 0.0), (0.022, 0.014), (0.018, 0.018)], 24, pal["rubber"], axis='Z', parent=root)
    make_box("GripBody", (0.036, 0.028, 0.115), pal["teal"], location=(0, 0, 0.074), parent=root, bevel=0.006)
    make_lathe("PowerButton", [(0.007, 0.0), (0.007, 0.004)], 16, pal["orange"],
               axis='Y', location=(0, -0.015, 0.095), parent=root)

    # 180-deg folding ultra-slim COB light wand
    piv = make_empty("LampHeadPivot", location=(0, 0, 0.132), parent=root)
    wand = make_box("CobLightWand", (0.026, 0.012, 0.148), pal["alloy"],
                    location=(0, -0.012, 0.072), rotation=(math.radians(-16), 0, 0), parent=piv, bevel=0.003)
    make_box("CobStripEmitter", (0.018, 0.003, 0.122), pal["led_white"],
             location=(0, -0.006, 0.004), parent=wand, bevel=0.001)

    manifest = export_fbx("ShopTools", "Upgrade_MagneticCobLamp.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "Upgrade_MagneticCobLamp", [
            ("iso", (-0.22, -0.26, 0.22), (0.0, 0.0, 0.13), 45),
        ])
    return manifest


# 12. Upgrade #3: Master Diagnostic & Fast-Inflate Kit (Upgrade_ProDiagnosticKit.fbx)
def build_upgrade_pro_kit(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Upgrade_ProDiagnosticKit")
    make_empty("Ref_GripAttach", location=(0.0, -0.105, 0.045), parent=root)

    # Rugged Pelican-style hard case with reinforcement ribs
    case = make_box("PelicanCaseBody", (0.285, 0.210, 0.088), pal["orange"],
                    location=(0, 0, 0.044), parent=root, bevel=0.010)
    for sx in (-0.09, -0.03, 0.03, 0.09):
        make_box(f"CaseRib_{sx:.2f}", (0.012, 0.214, 0.091), pal["dark"],
                 location=(sx, 0, 0), parent=case, bevel=0.002)
    make_tube_along_path(
        "CaseCarryHandle",
        [(-0.055, -0.105, 0.044), (-0.048, -0.138, 0.044), (0.048, -0.138, 0.044), (0.055, -0.105, 0.044)],
        0.009, pal["rubber"], parent=root
    )
    # Digital manifold gauge & coiled hose resting on top showcase pad
    make_box("DigitalManifoldUnit", (0.115, 0.085, 0.032), pal["dark"],
             location=(-0.055, 0.01, 0.104), parent=root, bevel=0.006)
    make_box("ManifoldOledScreen", (0.082, 0.048, 0.004), pal["cyan"],
             location=(-0.055, 0.018, 0.121), parent=root, bevel=0.001)
    # Coiled air hose loop + brass quick-valve tool
    pts = [(0.065 + math.cos(a) * 0.045, 0.01 + math.sin(a) * 0.045, 0.096 + 0.003 * (k / 16))
           for k, a in enumerate([4 * math.pi * i / 32 for i in range(33)])]
    make_tube_along_path("CoiledAirWhip", pts, 0.0055, pal["teal"], parent=root)
    make_lathe("QuickCoreDriverPen", [(0.007, -0.055), (0.007, 0.055)], 14, pal["gold"],
               axis='Y', location=(0.065, 0.01, 0.102), parent=root)

    manifest = export_fbx("ShopTools", "Upgrade_ProDiagnosticKit.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "Upgrade_ProDiagnosticKit", [
            ("iso", (-0.28, -0.32, 0.24), (0.0, 0.0, 0.06), 45),
        ])
    return manifest


if __name__ == "__main__":
    render_out = os.environ.get("BLENDER_RENDER_DIR", "")
    rdir = render_out if render_out else None
    manifests = [
        build_socket_set(rdir),
        build_screwdriver_set(rdir),
        build_ball_peen_hammer(rdir),
        build_locking_pliers(rdir),
        build_oil_can(rdir),
        build_work_light(rdir),
        build_service_gloves(rdir),
        build_trolley_jack(rdir),
        build_upgrade_turbo_wash(rdir),
        build_upgrade_speed_ratchet(rdir),
        build_upgrade_cob_lamp(rdir),
        build_upgrade_pro_kit(rdir),
    ]
    if render_out:
        with open(os.path.join(render_out, "manifest_shop_tools.json"), "w", encoding="utf-8") as f:
            json.dump(manifests, f, indent=2, ensure_ascii=False)
    print("SHOP_TOOLS_V2_EXPORTED_OK")
