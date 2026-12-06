"""
Blender 4.2 Spatial UI 3D Hardware Carrier Generator for VR UI Overhaul:
Exports 4 zero-Z-fight, CNC-styled 3D hardware frames into:
  Assets/CarRepair/Resources/WorkshopUI/
    1. UiHardware_DeskTerminal.fbx     -> ServiceDesk 21:9 widescreen touch terminal + NFC reader
    2. UiHardware_BayKioskStand.fbx    -> Rolling bayside diagnostic kiosk stand with tray & handle
    3. UiHardware_DiagnosticTablet.fbx -> Handheld / floating ruggedized service clipboard tablet
    4. UiHardware_MainMenuStage.fbx    -> Dual-panel Main Menu architectural welcome frame + video bezel

Convention for C# UI Refactor Integration:
  - Every screen exposes an empty anchor `Ref_*Canvas` positioned 4 mm (+0.004m) in front of the
    purely flat matte-OLED `ScreenSurface` mesh, with local +Y in Blender (-> -Z in Unity) or
    explicitly documented surface normal so World-Space Canvas / TextMeshPro / Quad overlays
    render with ZERO Z-fighting flicker in VR!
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
    make_tube_along_path, make_3d_text_mesh, export_fbx, render_multiview
)


# 1. Service Desk Widescreen Touch Terminal (UiHardware_DeskTerminal.fbx)
def build_desk_terminal(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("UiHardware_DeskTerminal")

    # Heavy CNC anodized aluminum weighted desk foot + rear-mounted dual-strut neck (+Y behind screen!)
    make_box("DeskStandBase", (0.34, 0.24, 0.018), pal["alloy"],
             location=(0, 0.08, 0.009), parent=root, bevel=0.006)
    make_box("DeskStandRubberPad", (0.32, 0.22, 0.004), pal["rubber"],
             location=(0, 0.08, 0.002), parent=root, bevel=0.002)
    make_box("DeskStandNeck", (0.095, 0.042, 0.26), pal["bezel_cnc"],
             location=(0, 0.105, 0.135), rotation=(math.radians(-12), 0, 0), parent=root, bevel=0.006)

    # Articulated Screen Pivot tilted -16 deg around X so front (-Y) tilts UPWARD toward player's eyes!
    scr_piv = make_empty("ScreenPivot", location=(0.0, 0.020, 0.285),
                         rotation=(math.radians(-16), 0, 0), parent=root)

    # Outer CNC chamfered widescreen housing (0.76m wide x 0.46m tall)
    w, h = 0.760, 0.460
    make_box("MonitorChassis", (w, 0.032, h), pal["bezel_cnc"],
             location=(0, 0.018, 0), parent=scr_piv, bevel=0.010)
    # Recessed brushed alloy rear heat-dissipation backplate
    make_box("MonitorRearPlate", (w * 0.72, 0.012, h * 0.65), pal["alloy"],
             location=(0, 0.036, 0), parent=scr_piv, bevel=0.005)
    # Top & bottom glowing status lightbars
    make_box("TopStatusLightbar", (w - 0.06, 0.008, 0.008), pal["sign_cyan"],
             location=(0, -0.001, h * 0.5 - 0.014), parent=scr_piv, bevel=0.002)
    make_box("BottomAccentRule", (w - 0.06, 0.008, 0.006), pal["sign_gold"],
             location=(0, -0.001, -h * 0.5 + 0.014), parent=scr_piv, bevel=0.002)

    # Purely flat anti-glare OLED display surface (0.710m x 0.405m) at local y = 0.000 of ScreenPivot!
    make_box("ScreenSurface", (0.710, 0.004, 0.405), pal["screen_oled"],
             location=(0, 0.002, 0), parent=scr_piv, bevel=0.0005, smooth=False)

    # Side NFC Work-Order Badge Reader module attached to right bezel
    nfc = make_box("SideNfcModule", (0.068, 0.026, 0.145), pal["bezel_cnc"],
                   location=(w * 0.5 + 0.030, 0.016, -0.04), parent=scr_piv, bevel=0.006)
    make_lathe("NfcTargetRing", [(0.018, -0.015), (0.020, -0.012)], 24, pal["sign_cyan"],
               axis='Y', location=(0.004, 0, 0.015), parent=nfc)

    # Zero-Z-fight Canvas Anchor 4mm in front of ScreenSurface (-Y direction)
    make_empty("Ref_ScreenCanvas", location=(0.0, -0.004, 0.0), parent=scr_piv)
    make_empty("Ref_ScreenSize_710x405mm", location=(0.355, -0.004, 0.2025), parent=scr_piv)

    manifest = export_fbx("WorkshopUI", "UiHardware_DeskTerminal.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "UiHardware_DeskTerminal", [
            ("front34", (-0.58, -0.72, 0.48), (0.0, 0.02, 0.26), 40),
            ("rear34",  ( 0.55,  0.68, 0.46), (0.0, 0.02, 0.26), 40),
        ])
    return manifest


# 2. Rolling Bayside Diagnostic Kiosk Stand (UiHardware_BayKioskStand.fbx)
def build_bay_kiosk_stand(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("UiHardware_BayKioskStand")

    # Low-CG H-frame steel rolling base + 4 swivel rubber casters (Z = 0.000 floor contact)
    for sx in (-0.24, 0.24):
        make_box(f"BaseLeg_{sx:.2f}", (0.055, 0.52, 0.042), pal["dark"],
                 location=(sx, 0.0, 0.062), parent=root, bevel=0.005)
        for sy in (-0.22, 0.22):
            make_lathe(f"CasterWheel_{sx:.2f}_{sy:.2f}", [(0.028, -0.012), (0.028, 0.012)],
                       18, pal["rubber"], axis='X', location=(sx, sy, 0.028), parent=root)
    make_box("BaseCrossBridge", (0.48, 0.08, 0.045), pal["teal"],
             location=(0, 0.04, 0.065), parent=root, bevel=0.005)

    # Telescopic twin-column pedestal strictly behind screen (+Y = +0.10) + front utility tray + push handle
    for sx in (-0.085, 0.085):
        make_box(f"MastColumn_{sx:.3f}", (0.042, 0.052, 1.12), pal["dark"],
                 location=(sx, 0.11, 0.62), parent=root, bevel=0.005)
    make_box("PartsUtilityShelf", (0.44, 0.24, 0.028), pal["bezel_cnc"],
             location=(0, -0.02, 0.76), parent=root, bevel=0.005)
    make_box("ShelfRubberMat", (0.40, 0.20, 0.006), pal["rubber"],
             location=(0, -0.02, 0.776), parent=root, bevel=0.002)
    make_tube_along_path(
        "ErgonomicPushBar",
        [(-0.24, 0.08, 0.94), (-0.28, -0.14, 0.94), (0.28, -0.14, 0.94), (0.24, 0.08, 0.94)],
        0.014, pal["orange"], parent=root
    )

    # Tilted 16:10 Diagnostic Touchscreen Head tilted -22 deg UPWARD toward standing mechanic!
    head_piv = make_empty("KioskHeadPivot", location=(0.0, 0.01, 1.25),
                          rotation=(math.radians(-22), 0, 0), parent=root)
    kw, kh = 0.720, 0.480
    make_box("KioskHeadBezel", (kw, 0.038, kh), pal["bezel_cnc"],
             location=(0, 0.020, 0), parent=head_piv, bevel=0.012)
    make_box("KioskBumperFrame", (kw + 0.018, 0.022, kh + 0.018), pal["teal"],
             location=(0, 0.026, 0), parent=head_piv, bevel=0.010)
    make_box("KioskTopLedStrip", (kw - 0.08, 0.008, 0.010), pal["sign_cyan"],
             location=(0, -0.001, kh * 0.5 - 0.016), parent=head_piv, bevel=0.002)
    make_box("ScreenSurface", (0.680, 0.004, 0.440), pal["screen_oled"],
             location=(0, 0.002, 0), parent=head_piv, bevel=0.0005, smooth=False)

    make_empty("Ref_KioskCanvas", location=(0.0, -0.004, 0.0), parent=head_piv)

    manifest = export_fbx("WorkshopUI", "UiHardware_BayKioskStand.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "UiHardware_BayKioskStand", [
            ("front34", (-1.15, -1.65, 1.25), (0.0, 0.0, 0.72), 30),
            ("head",    (-0.52, -0.82, 1.52), (0.0, 0.0, 1.24), 38),
        ])
    return manifest


# 3. Handheld / Floating Ruggedized Service Tablet (UiHardware_DiagnosticTablet.fbx)
def build_diagnostic_tablet(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("UiHardware_DiagnosticTablet")

    tw, th = 0.620, 0.430
    make_box("TabletAluminumChassis", (tw, 0.022, th), pal["bezel_cnc"],
             location=(0, 0.013, 0), parent=root, bevel=0.008)
    # 4 shock-absorbing SafetyOrange corner bumpers
    for sx in (-1, 1):
        for sz in (-1, 1):
            make_box(f"CornerBumper_{sx}_{sz}", (0.068, 0.030, 0.068), pal["orange"],
                     location=(sx * (tw * 0.5 - 0.024), 0.013, sz * (th * 0.5 - 0.024)),
                     parent=root, bevel=0.008)
    # Top spring-loaded metal clipboard arch & carry grip + side stylus pen
    make_tube_along_path(
        "TopCarryHandle",
        [(-0.11, 0.013, th * 0.5), (-0.09, 0.013, th * 0.5 + 0.045),
         (0.09, 0.013, th * 0.5 + 0.045), (0.11, 0.013, th * 0.5)],
        0.008, pal["alloy"], parent=root
    )
    make_lathe("MagneticStylus", [(0.0055, -0.085), (0.0055, 0.075), (0.001, 0.092)],
               14, pal["teal"], axis='Z', location=(tw * 0.5 + 0.008, 0.013, 0.0), parent=root)

    # Purely flat OLED screen (0.580 x 0.390m) + 3 top job status LEDs
    make_box("ScreenSurface", (0.580, 0.004, 0.390), pal["screen_oled"],
             location=(0, 0.002, 0), parent=root, bevel=0.0005, smooth=False)
    for i in range(3):
        make_box(f"StatusPill_{i}", (0.028, 0.005, 0.007),
                 pal["sign_cyan"] if i == 0 else pal["alloy"],
                 location=(0.18 + i * 0.038, -0.001, th * 0.5 - 0.012), parent=root, bevel=0.001)

    make_empty("Ref_TabletCanvas", location=(0.0, -0.004, 0.0), parent=root)
    make_empty("Ref_LeftGrip", location=(-tw * 0.5 - 0.01, 0.013, 0.0), parent=root)
    make_empty("Ref_RightGrip", location=(tw * 0.5 + 0.01, 0.013, 0.0), parent=root)

    manifest = export_fbx("WorkshopUI", "UiHardware_DiagnosticTablet.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "UiHardware_DiagnosticTablet", [
            ("front34", (-0.58, -0.82, 0.26), (0.0, 0.0, 0.02), 36),
        ], floor_z=-0.26)
    return manifest


# 4. Main Menu Dual-Panel Architectural Welcome Frame (UiHardware_MainMenuStage.fbx)
def build_main_menu_stage(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("UiHardware_MainMenuStage")

    # Matches WorkshopMainMenu layout proportions while upgrading cube borders into a sleek curved CNC rig!
    # Top spanning header beam with 3D backlit "APEX MOTORWORKS" brand crest
    make_box("HeaderArchBeam", (2.06, 0.045, 0.11), pal["bezel_cnc"],
             location=(-0.14, 0.028, 0.44), parent=root, bevel=0.008)
    make_box("HeaderCyanLine", (2.02, 0.050, 0.010), pal["sign_cyan"],
             location=(-0.14, 0.028, 0.382), parent=root, bevel=0.002)
    make_3d_text_mesh(
        "HeaderBrandTitle",
        "APEX MOTORWORKS  ·  PRECISION VR GARAGE",
        size=0.052, extrude=0.008, mat=pal["sign_gold"], bevel_depth=0.0015,
        location=(-0.14, 0.002, 0.435),
        rotation=(math.radians(90), 0, 0),
        parent=root
    )

    # Left Control Panel Frame (centered at X = -0.74, Z = 0.02, size 0.86 x 0.72m)
    make_box("LeftMenuBezel", (0.88, 0.034, 0.74), pal["bezel_cnc"],
             location=(-0.74, 0.024, 0.0), parent=root, bevel=0.010)
    make_box("LeftMenuAccentTrim", (0.85, 0.010, 0.71), pal["teal"],
             location=(-0.74, 0.008, 0.0), parent=root, bevel=0.006)
    make_box("LeftMenuScreenSurface", (0.83, 0.004, 0.69), pal["screen_oled"],
             location=(-0.74, 0.002, 0.0), parent=root, bevel=0.0005, smooth=False)
    make_empty("Ref_MenuCanvas", location=(-0.74, -0.004, 0.0), parent=root)

    # Right 16:9 Opening Film Monitor Frame (centered at X = +0.42, Z = 0.0, clear 1.00 x 0.5625m screen!)
    make_box("RightVideoBezel", (1.06, 0.036, 0.625), pal["bezel_cnc"],
             location=(0.42, 0.026, 0.0), parent=root, bevel=0.010)
    make_box("RightVideoGoldRule", (1.03, 0.008, 0.595), pal["gold"],
             location=(0.42, 0.009, 0.0), parent=root, bevel=0.005)
    make_box("RightVideoScreenSurface", (1.00, 0.004, 0.5625), pal["screen_oled"],
             location=(0.42, 0.002, 0.0), parent=root, bevel=0.0005, smooth=False)
    make_empty("Ref_VideoQuad", location=(0.42, -0.004, 0.0), parent=root)

    # Connecting brushed alloy dual cross-struts between header & panels
    for sx in (-0.74, 0.42):
        make_box(f"SupportStrut_{sx:.2f}", (0.06, 0.028, 0.16), pal["alloy"],
                 location=(sx, 0.032, 0.36), parent=root, bevel=0.004)

    manifest = export_fbx("WorkshopUI", "UiHardware_MainMenuStage.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "UiHardware_MainMenuStage", [
            ("front",   (-0.14, -1.95, 0.08), (-0.14, 0.0, 0.06), 34),
            ("angle34", (-1.35, -1.85, 0.35), (-0.14, 0.0, 0.06), 34),
        ], floor_z=-0.42)
    return manifest


if __name__ == "__main__":
    render_out = os.environ.get("BLENDER_RENDER_DIR", "")
    rdir = render_out if render_out else None
    manifests = [
        build_desk_terminal(rdir),
        build_bay_kiosk_stand(rdir),
        build_diagnostic_tablet(rdir),
        build_main_menu_stage(rdir),
    ]
    if render_out:
        with open(os.path.join(render_out, "manifest_ui_hardware.json"), "w", encoding="utf-8") as f:
            json.dump(manifests, f, indent=2, ensure_ascii=False)
    print("UI_HARDWARE_EXPORTED_OK")
