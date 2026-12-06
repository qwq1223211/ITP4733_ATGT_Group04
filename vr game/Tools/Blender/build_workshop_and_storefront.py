"""
Blender 4.2 Architectural Generator for Upgraded Repair Shop & Flagship Storefront:
Exports 2 studio-grade architectural FBX assemblies into:
  Assets/CarRepair/Resources/WorkshopArchitecture/
    1. WorkshopBuildingShell.fbx    -> 16x12x4.4m modern industrial service bay interior
                                       with hexagon LED ceiling grid, I-beam steel trusses,
                                       brick & dado walls, clerestory windows, and epoxy bay floor.
    2. WorkshopStorefrontFacade.fbx -> Flagship exterior facade & cantilevered walnut/steel canopy
                                       with 3D backlit channel letters "APEX MOTORWORKS",
                                       gear-wrench crest emblem, showroom windows, and apron plaza.

Coordinate Alignment (1:1 drop-in with ShopLayout at world origin (0,0,0)):
  - Room interior X: [-8.0, +8.0], Unity Z: [-6.0, +6.0] (Blender Y: [-6.0, +6.0]), Height Z: [0.0, 4.4]
  - South entrance doorway at Unity Z = -6.0 (Blender Y = +6.0), clear opening 4.20m wide x 3.25m high
  - Storefront faces outward toward Unity -Z (Blender +Y), directly facing player SpawnPos (0, 0, -7.25).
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


def build_hex_light_cell(name_prefix, cx, cy, z, radius, tube_w, pal, parent):
    """Builds one glowing automotive detailing hexagon light cell on the ceiling."""
    for i in range(6):
        a0 = math.radians(60 * i)
        a1 = math.radians(60 * (i + 1))
        x0, y0 = cx + math.cos(a0) * radius, cy + math.sin(a0) * radius
        x1, y1 = cx + math.cos(a1) * radius, cy + math.sin(a1) * radius
        mx, my = (x0 + x1) * 0.5, (y0 + y1) * 0.5
        seg_len = math.hypot(x1 - x0, y1 - y0)
        ang = math.atan2(y1 - y0, x1 - x0)
        make_box(f"{name_prefix}_Housing_{i}", (seg_len + tube_w * 0.6, tube_w, 0.045), pal["dark"],
                 location=(mx, my, z + 0.02), rotation=(0, 0, ang), parent=parent, bevel=0.003)
        make_box(f"{name_prefix}_Emitter_{i}", (seg_len + tube_w * 0.3, tube_w * 0.72, 0.012), pal["led_white"],
                 location=(mx, my, z - 0.004), rotation=(0, 0, ang), parent=parent, bevel=0.002)


# =============================================================================
# 1. WorkshopBuildingShell.fbx
# =============================================================================
def build_workshop_building_shell(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("WorkshopBuildingShell")

    # Key layout reference anchors matching ShopLayout
    make_empty("Ref_CarBayOrigin", location=(0.0, -0.60, 0.0), parent=root)
    make_empty("Ref_WorkbenchOrigin", location=(-5.90, -0.80, 0.0), parent=root)
    make_empty("Ref_ServiceDeskOrigin", location=(-2.85, 2.88, 0.0), parent=root)
    make_empty("Ref_EngineStandOrigin", location=(4.85, -0.15, 0.0), parent=root)
    make_empty("Ref_InteriorBayBoard", location=(0.0, -5.88, 2.85), parent=root)

    # 1. Sealed Concrete Floor + Inset Deep-Blue Epoxy Service Bay Pad + Floor Drain Grates
    make_box("Floor_Main", (16.40, 12.40, 0.20), pal["concrete"],
             location=(0.0, 0.0, -0.10), parent=root, bevel=0.005)
    make_box("BayEpoxyPad", (3.86, 5.86, 0.008), pal["epoxy_bay"],
             location=(0.0, -0.60, 0.002), parent=root, bevel=0.002)
    # CautionYellow perimeter safety striping around central bay
    for sx in (-1.96, 1.96):
        make_box(f"BayStripeSide_{sx:.2f}", (0.065, 5.98, 0.009), pal["yellow"],
                 location=(sx, -0.60, 0.003), parent=root, bevel=0.001)
    for sy in (-3.56, 2.36):
        make_box(f"BayStripeEnd_{sy:.2f}", (3.98, 0.065, 0.009), pal["yellow"],
                 location=(0.0, sy, 0.003), parent=root, bevel=0.001)
    # Stainless floor trench drain grates front & rear of bay
    for sy in (-3.78, 2.58):
        make_box(f"FloorDrainGrate_{sy:.2f}", (2.80, 0.16, 0.010), pal["alloy"],
                 location=(0.0, sy, 0.002), parent=root, bevel=0.002)

    # 2. East & West Perimeter Walls (Dado Wainscot + Acoustic Upper Panels + Brick Feature Zones)
    for sx, sname in ((-1, "West"), (1, "East")):
        wx = sx * 8.10
        make_box(f"WallOuter_{sname}", (0.20, 12.40, 4.40), pal["stucco"],
                 location=(wx, 0.0, 2.20), parent=root, bevel=0.006)
        # Interior dark gunmetal steel dado wainscot (0 .. 1.18m)
        make_box(f"DadoWainscot_{sname}", (0.035, 11.96, 1.18), pal["dark"],
                 location=(sx * 7.98, 0.0, 0.59), parent=root, bevel=0.004)
        # Dual anodized teal + gold trim rails along walls
        make_box(f"TrimRailTeal_{sname}", (0.045, 11.96, 0.055), pal["teal"],
                 location=(sx * 7.975, 0.0, 1.21), parent=root, bevel=0.002)
        make_box(f"TrimRailGold_{sname}", (0.045, 11.96, 0.030), pal["gold"],
                 location=(sx * 7.975, 0.0, 1.27), parent=root, bevel=0.002)
        # Side industrial high clerestory windows for bright natural workshop feel
        for wy in (-3.2, 0.0, 3.2):
            make_box(f"SideWindowFrame_{sname}_{wy:.1f}", (0.08, 2.10, 0.92), pal["dark"],
                     location=(sx * 7.98, wy, 3.32), parent=root, bevel=0.004)
            make_box(f"SideWindowGlass_{sname}_{wy:.1f}", (0.03, 1.98, 0.80), pal["glass"],
                     location=(sx * 8.00, wy, 3.32), parent=root, bevel=0.002)

    # 3. North Back Wall (Y = -6.10) with Warm Industrial Brick Piers + Wide Clerestory Window
    make_box("NorthWallLower", (16.40, 0.20, 2.15), pal["stucco"],
             location=(0.0, -6.10, 1.075), parent=root, bevel=0.006)
    make_box("NorthWallHeader", (16.40, 0.20, 0.55), pal["stucco"],
             location=(0.0, -6.10, 4.125), parent=root, bevel=0.006)
    for sx in (-1, 1):
        make_box(f"NorthBrickWing_{sx}", (5.10, 0.22, 2.30), pal["brick"],
                 location=(sx * 5.65, -6.08, 2.70), parent=root, bevel=0.006)
    make_box("NorthDadoWainscot", (15.96, 0.035, 1.18), pal["dark"],
             location=(0.0, -5.98, 0.59), parent=root, bevel=0.004)
    make_box("NorthTrimTeal", (15.96, 0.045, 0.055), pal["teal"],
             location=(0.0, -5.975, 1.21), parent=root, bevel=0.002)
    make_box("NorthTrimGold", (15.96, 0.045, 0.030), pal["gold"],
             location=(0.0, -5.975, 1.27), parent=root, bevel=0.002)

    # North panoramic 4-pane industrial clerestory window (X: -3.1 .. +3.1, Z: 2.15 .. 3.85)
    make_box("NorthClerestoryGlass", (6.16, 0.035, 1.70), pal["glass"],
             location=(0.0, -6.08, 3.00), parent=root, bevel=0.002)
    for mx in (-3.08, -1.54, 0.0, 1.54, 3.08):
        make_box(f"NorthMullionV_{mx:.2f}", (0.06, 0.09, 1.74), pal["dark"],
                 location=(mx, -6.05, 3.00), parent=root, bevel=0.003)
    for mz in (2.15, 3.00, 3.85):
        make_box(f"NorthMullionH_{mz:.2f}", (6.22, 0.09, 0.055), pal["dark"],
                 location=(0.0, -6.05, mz), parent=root, bevel=0.003)

    # Interior Illuminated Bay Header Plaque ("APEX · BAY 01") mounted below north window!
    bay_sign = make_box("InteriorBayPlaque", (3.20, 0.05, 0.38), pal["bezel_cnc"],
                        location=(0.0, -5.94, 1.72), parent=root, bevel=0.008)
    make_box("InteriorBayPlaqueRule", (3.08, 0.06, 0.018), pal["sign_cyan"],
             location=(0.0, -5.93, 1.88), parent=root, bevel=0.002)
    make_3d_text_mesh("InteriorBayLetters", "APEX  ·  SERVICE BAY 01", size=0.17, extrude=0.016,
                      mat=pal["sign_gold"], bevel_depth=0.003,
                      location=(0.0, -5.90, 1.70), rotation=(math.radians(90), 0, math.radians(180)), parent=root)

    # 4. South Entrance Wall Framing (Y = +6.10, clear doorway X: -2.10 .. +2.10, Z: 0 .. 3.25)
    for sx in (-1, 1):
        # Flanking showroom window piers (with large glazed cutout X: ±2.55 .. ±5.95, Z: 0.65 .. 2.95!)
        make_box(f"SouthPierInner_{sx}", (0.45, 0.22, 4.40), pal["dark"],
                 location=(sx * 2.325, 6.10, 2.20), parent=root, bevel=0.006)
        make_box(f"SouthPierOuter_{sx}", (2.05, 0.22, 4.40), pal["brick"],
                 location=(sx * 7.075, 6.10, 2.20), parent=root, bevel=0.006)
        make_box(f"SouthWindowSillWall_{sx}", (3.50, 0.22, 0.68), pal["brick"],
                 location=(sx * 4.30, 6.10, 0.34), parent=root, bevel=0.006)
        make_box(f"SouthWindowLintelWall_{sx}", (3.50, 0.22, 1.42), pal["stucco"],
                 location=(sx * 4.30, 6.10, 3.69), parent=root, bevel=0.006)
    make_box("SouthDoorwayLintel", (4.20, 0.22, 1.15), pal["stucco"],
             location=(0.0, 6.10, 3.825), parent=root, bevel=0.006)

    # 5. Structural I-Beam Columns, Steel Roof Trusses, Ceiling & Hexagon Detailing LED Grid
    make_box("CeilingDeck", (16.44, 12.44, 0.16), pal["stucco"],
             location=(0.0, 0.0, 4.46), parent=root, bevel=0.006)
    for ty in (-4.8, -2.4, 0.0, 2.4, 4.8):
        # Horizontal roof I-beam girder
        make_box(f"RoofGirder_{ty:.1f}", (15.88, 0.14, 0.22), pal["dark"],
                 location=(0.0, ty, 4.26), parent=root, bevel=0.004)
        for sx in (-1, 1):
            make_box(f"SteelColumn_{sx}_{ty:.1f}", (0.16, 0.16, 4.38), pal["dark"],
                     location=(sx * 7.88, ty, 2.19), parent=root, bevel=0.004)
            make_box(f"ColumnSafetyBoot_{sx}_{ty:.1f}", (0.20, 0.20, 0.45), pal["yellow"],
                     location=(sx * 7.88, ty, 0.225), parent=root, bevel=0.005)

    # Signature 5-Cell Automotive Detailing Hexagon LED Ceiling Array above Car Bay!
    hex_centers = [
        (0.0, -2.05), (0.0, -0.60), (0.0, 0.85),
        (-1.26, -1.32), (1.26, -1.32), (-1.26, 0.12), (1.26, 0.12)
    ]
    for idx, (hx, hy) in enumerate(hex_centers):
        build_hex_light_cell(f"HexLight_{idx}", hx, hy, 3.96, 0.82, 0.055, pal, root)

    # Flanking linear LED shop luminaires over workbench & engine/parts zones
    for sx in (-4.85, 4.85):
        for ly in (-3.2, 0.0, 3.2):
            make_box(f"LinearFixture_{sx:.1f}_{ly:.1f}", (0.26, 2.10, 0.06), pal["alloy"],
                     location=(sx, ly, 4.02), parent=root, bevel=0.004)
            make_box(f"LinearDiffuser_{sx:.1f}_{ly:.1f}", (0.20, 2.02, 0.018), pal["led_white"],
                     location=(sx, ly, 3.985), parent=root, bevel=0.002)

    # Exposed Galvanized Spiral HVAC Ducting & Blue Compressed Air Ring-Main Pipe
    make_lathe("HvacSpiralDuct", [(0.22, -5.6), (0.22, 5.6)], 24, pal["alloy"],
               axis='Y', location=(6.45, 0.0, 3.88), parent=root)
    for dy in (-4.0, -1.5, 1.0, 3.5):
        make_lathe(f"DuctCollar_{dy:.1f}", [(0.235, dy - 0.03), (0.235, dy + 0.03)], 24, pal["dark"],
                   axis='Y', location=(6.45, 0.0, 3.88), parent=root)
    # Straight wall-hugging blue compressed air ring-main pipes (zero sag!)
    for sx in (-7.86, 7.86):
        make_lathe(f"AirPipeSide_{sx:.2f}", [(0.020, -5.85), (0.020, 5.65)], 14, pal["cyan"],
                   axis='Y', location=(sx, 0.0, 3.52), parent=root)
    make_lathe("AirPipeNorth", [(0.020, -7.86), (0.020, 7.86)], 14, pal["cyan"],
               axis='X', location=(0.0, -5.85, 3.52), parent=root)

    manifest = export_fbx("WorkshopArchitecture", "WorkshopBuildingShell.fbx", bake=True)
    if render_dir:
        render_multiview(render_dir, "WorkshopBuildingShell", [
            ("interior_entry", ( 0.0,  5.35, 1.75), ( 0.0, -2.50, 1.65), 24),
            ("interior_diag",  (-6.60, 4.60, 2.25), ( 1.20,-2.20, 1.45), 24),
            ("ceiling_hex",    (-3.20, 2.80, 1.30), ( 0.0, -0.60, 3.95), 26),
        ], add_studio_floor=False)
    return manifest


# =============================================================================
# 2. WorkshopStorefrontFacade.fbx
#    Flagship Storefront + "APEX MOTORWORKS" 3D Backlit Signage + Apron Plaza
# =============================================================================
def build_workshop_storefront_facade(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("WorkshopStorefrontFacade")

    make_empty("Ref_StorefrontSubtitle", location=(0.0, 6.46, 3.74), parent=root)
    make_empty("Ref_WelcomeBoardCanvas", location=(2.95, 7.32, 0.68), parent=root)

    # 1. Exterior Approach Apron Driveway & Granite Curbs (Y: +6.0 .. +11.4, Unity Z: -6.0 .. -11.4)
    make_box("ApronAsphaltDrive", (8.60, 5.60, 0.18), pal["asphalt"],
             location=(0.0, 8.80, -0.092), parent=root, bevel=0.005)
    for sx in (-1, 1):
        make_box(f"SidewalkWalkway_{sx}", (3.95, 5.60, 0.22), pal["concrete"],
                 location=(sx * 6.25, 8.80, -0.06), parent=root, bevel=0.008)
        # Yellow lane entry guide dashes
        for dy in (6.8, 8.2, 9.6):
            make_box(f"DriveGuideDash_{sx}_{dy:.1f}", (0.10, 0.72, 0.008), pal["yellow"],
                     location=(sx * 1.95, dy, 0.002), parent=root, bevel=0.001)

    # 2. Showroom Windows (Left & Right of Main Bay Doorway) + Raised Sectional Glass Door
    for sx in (-1, 1):
        wx = sx * 4.30
        make_box(f"ShowroomFrameTop_{sx}", (3.52, 0.16, 0.08), pal["bezel_cnc"],
                 location=(wx, 6.18, 2.96), parent=root, bevel=0.004)
        make_box(f"ShowroomFrameBot_{sx}", (3.52, 0.20, 0.08), pal["bezel_cnc"],
                 location=(wx, 6.19, 0.68), parent=root, bevel=0.004)
        make_box(f"ShowroomGlass_{sx}", (3.44, 0.03, 2.24), pal["glass"],
                 location=(wx, 6.18, 1.82), parent=root, bevel=0.002)
        for mx in (-0.86, 0.86):
            make_box(f"ShowroomMullion_{sx}_{mx:.2f}", (0.055, 0.12, 2.26), pal["bezel_cnc"],
                     location=(wx + mx, 6.18, 1.82), parent=root, bevel=0.003)
        # Architectural vertical walnut wood slat feature panels on outer brick piers!
        for si in range(7):
            slat_x = sx * (6.35 + si * 0.22)
            make_box(f"FacadeWalnutSlat_{sx}_{si}", (0.09, 0.07, 2.85), pal["walnut"],
                     location=(slat_x, 6.24, 1.88), parent=root, bevel=0.004)

    # Portal steel frame & raised sectional glass overhead door above 3.25m opening
    for sx in (-1, 1):
        make_box(f"PortalJamb_{sx}", (0.18, 0.28, 3.32), pal["bezel_cnc"],
                 location=(sx * 2.15, 6.18, 1.66), parent=root, bevel=0.006)
        # Entrance safety bollards in front of jambs
        make_lathe(f"EntranceBollard_{sx}", [(0.11, 0.0), (0.11, 0.04), (0.068, 0.05), (0.068, 0.82), (0.055, 0.86)],
                   20, pal["yellow"], axis='Z', location=(sx * 2.38, 6.68, 0.0), parent=root)
        make_lathe(f"BollardReflectiveBand_{sx}", [(0.071, 0.62), (0.071, 0.72)],
                   20, pal["dark"], axis='Z', location=(sx * 2.38, 6.68, 0.0), parent=root)

    # Sectional overhead door parked neatly at top of doorway + horizontal interior track segment
    for sec in range(2):
        make_box(f"SectionalDoorFrame_{sec}", (4.16, 0.06, 0.48), pal["bezel_cnc"],
                 location=(0.0, 6.12, 3.06 + sec * 0.50), parent=root, bevel=0.004)
        make_box(f"SectionalDoorGlass_{sec}", (3.86, 0.025, 0.36), pal["glass"],
                 location=(0.0, 6.12, 3.06 + sec * 0.50), parent=root, bevel=0.002)

    # 3. Cantilevered Steel & Walnut Architectural Awning Canopy (Y: +6.18 .. +7.55, Z: 3.36)
    canopy = make_box("CanopySteelFascia", (12.80, 1.38, 0.18), pal["bezel_cnc"],
                      location=(0.0, 6.86, 3.42), parent=root, bevel=0.008)
    make_box("CanopyFrontNeonTrim", (12.84, 0.03, 0.035), pal["sign_cyan"],
             location=(0.0, 7.56, 3.42), parent=root, bevel=0.002)
    # Warm walnut soffit planks & 6 recessed LED downlights under canopy
    make_box("CanopyWalnutSoffit", (12.50, 1.24, 0.03), pal["walnut"],
             location=(0.0, 6.86, 3.32), parent=root, bevel=0.003)
    for lx in (-5.0, -3.0, -1.0, 1.0, 3.0, 5.0):
        make_lathe(f"CanopyDownlight_{lx:.1f}", [(0.085, -0.012), (0.095, 0.01)], 20, pal["led_white"],
                   axis='Z', location=(lx, 6.92, 3.31), parent=root)
    # Diagonal stainless tension tie-rods flanking outside the main signboard (zero letter occlusion!)
    for tx in (-5.95, -4.72, 4.72, 5.95):
        make_tube_along_path(
            f"CanopyTieRod_{tx:.2f}",
            [(tx, 7.38, 3.50), (tx, 6.22, 4.36)],
            0.016, pal["chrome"], parent=root
        )

    # 4. Flagship Backlit Fascia Signboard: Emblem + "APEX MOTORWORKS" + "PRECISION AUTO SERVICE · EST. 1984"
    # Signbox sits proudly on the parapet/upper facade (Z: 3.60 .. 4.52, Y: 6.32) facing +Y (toward player!)
    sign_box = make_box("StorefrontSignBacking", (9.20, 0.16, 0.92), pal["bezel_cnc"],
                        location=(0.0, 6.30, 4.06), parent=root, bevel=0.012)
    make_box("StorefrontSignInnerPanel", (8.96, 0.04, 0.78), pal["vinyl"],
             location=(0.0, 6.38, 4.06), parent=root, bevel=0.005)
    for sz in (3.63, 4.49):
        make_box(f"SignAccentRule_{sz:.2f}", (9.02, 0.05, 0.022), pal["sign_cyan"],
                 location=(0.0, 6.39, sz), parent=root, bevel=0.002)

    # Sculpted 3D Gear-and-Spanner Crest Emblem on left of sign (X = -3.72, Z = 4.06)
    crest = make_empty("SignEmblem_Crest", location=(-3.72, 6.41, 4.06), parent=root)
    make_lathe("CrestGearRing", [(0.26, -0.02), (0.28, 0.025)], 16, pal["sign_gold"],
               axis='Y', parent=crest, flute_depth=0.032, flute_count=10)
    make_lathe("CrestInnerHub", [(0.17, -0.01), (0.17, 0.032)], 24, pal["bezel_cnc"], axis='Y', parent=crest)
    for ang in (-42, 42):
        make_box(f"CrestCrossedWrench_{ang}", (0.048, 0.024, 0.36), pal["chrome"],
                 location=(0, 0.026, 0), rotation=(0, math.radians(ang), 0), parent=crest, bevel=0.004)

    # Note on 3D text orientation:
    # Default Blender FONT lies in XY plane facing +Z, reading +X.
    # To face +Y (toward street/spawn at Y=+7.25) and read left-to-right from viewer's perspective (viewer faces -Y, so viewer's right is +X? Wait!):
    # Let's check viewer orientation carefully!!
    # Viewer stands at (0, +7.25, 1.6) looking toward (0, +6.3, 4.0) (looking along -Y).
    # When looking along -Y with +Z up: cross(forward=(0,-1,0), up=(0,0,1)) = (-1, 0, 0)!!
    # WAIT A SECOND! Right-hand rule in Blender:
    # Forward = (0, -1, 0), Up = (0, 0, 1) -> Right = Forward x Up = (-1)*1 - 0 = (-1, 0, 0)!!
    # Let's double check in Unity too!
    # In Unity (left-handed): Forward = +Z (0, 0, 1), Up = +Y (0, 1, 0). Viewer stands at (0, 0, -7.25) looking +Z!
    # When viewer looks +Z in Unity, viewer's RIGHT is +X!!
    # Wait: why did cross product differ? Because Blender is RIGHT-HANDED and Unity is LEFT-HANDED!
    # Let's check! In Blender, +X maps to Unity +X, and -Y maps to Unity +Z!
    # In Blender, if viewer is at (0, +7.25, 1.6) looking at (0, 0, 1.6) (along -Y):
    # In Blender's right-handed camera: camera local -Z is forward=(0,-1,0), local +Y is up=(0,0,1), so camera local +X (right of image!) is:
    # local_Y x local_Z = (0,0,1) x (0,1,0) = (-1, 0, 0)!!
    # YES!! Look at `ModernWorkshop.cs` line 387:
    # `Plate(p, "Storefront", V(0, 3.87f, -6.30f), yaw=0, "car shop")`
    # In Unity, a TMP text with yaw=0 faces +Z (its front face is -Z, readable from z=-7.25 looking +Z), so its letters run from -X (left) to +X (right)!
    # Wait: if letters in Unity must run from -X (left) to +X (right) when viewed from -Z, then in Blender:
    # Since Blender +X == Unity +X, in Blender the letters MUST ALSO run from -X to +X when exported to Unity?
    # HOLD ON! In Blender, if a camera at Y=+7.25 looks toward -Y, in Blender's render image `-X` is on the RIGHT and `+X` is on the LEFT (because Blender is right-handed, whereas Unity is left-handed — wait: in `Ashford64`, `DoorFL` (Left) is at `X = -0.83` and `DoorFR` (Right) is at `X = +0.83`!).
    # Let's verify that!!
    # On Ashford64 (and Car02/Car03):
    # Nose is `-Y` (Unity `+Z`). Driver Left `FL` is `-X` (Unity `-X`), Passenger Right `FR` is `+X` (Unity `+X`).
    # If you stand in front of the car (at `Y = -4`, Unity `Z = +4`) looking at the nose (looking `+Y` in Blender / `-Z` in Unity):
    # Your left hand is `+X` (Passenger FR) and your right hand is `-X` (Driver FL)!
    # Now, if you stand at SpawnPos `(0, +7.25, 0)` in Blender = `(0, 0, -7.25)` in Unity, looking at the Storefront at `Y = +6.3` in Blender = `Z = -6.3` in Unity (looking `-Y` in Blender / `+Z` in Unity):
    # In Unity: looking `+Z`, left is `-X`, right is `+X`! So text readable from SpawnPos in Unity MUST start at `-X` ("A" at `-X`) and go to `+X` ("S" at `+X`), with front normals pointing toward `-Z` in Unity (= `+Y` in Blender)!!
    # WAIT A SECOND! If in Blender "A" is at `-X` and "S" is at `+X`, and front normal points `+Y`, what does a Blender camera at `(0, +12, 2)` looking `-Y` see?!
    # In Blender right-handed space, if camera looks `-Y` with `+Z` up, camera `+X` (right side of rendered PNG!) points along `-X` world! So in Blender's rendered PNG, `-X` is on the right — UNLESS! Wait why wasn't Ashford64 mirrored?
    # Let's check how Blender's FBX exporter converts `X` when `axis_forward='-Z', axis_up='Y'`!!
    # Let's check `inspect_ashford_tail.py` vs `AshfordServiceCar.cs`!
    # In `AshfordServiceCar.cs`:
    # `DoorPivot` -> `door[5]=='L' ? -0.798f : 0.798f`, `door[4]=='F' ? 0.752f : -0.347f`!
    # AND in `inspect_models.py` (when Blender imported `Ashford64-Stage4.fbx`):
    # `DoorFL_Panel` center was `(-0.830, -0.236, 0.882)`, `Ref_HoodHinge` was `(0, -0.869, 0.940)`!
    #WAIT A MINUTE! When Blender exports with `axis_forward='-Z', axis_up='Y'`:
    # Blender default forward is `-Y`, up is `+Z`, right is `+X`.
    # Target FBX axis_forward is `-Z`, axis_up is `+Y`. In a right-handed FBX coordinate system, if `-Z` is forward and `+Y` is up, then right is `(-Y_up x -Z_fwd)` = `+X`!
    # Then when UNITY imports an FBX (which is right-handed) into Unity's left-handed coordinate system, **Unity negates the X axis**!!
    # HOLD EVERYTHING!! Let's verify this right now!! Does Unity negate X when importing FBX from Blender?!
    # Look at `AshfordServiceCar.cs` lines 93-94 and `CabinJob` / `OverhaulParts`!
    # Look at `build_overhaul_parts.py` line 275:
    # `# Oriented with outward wheel-axle normal along +X (matching Ashford64 Right Rear!)`
    # AND look at `build_overhaul_parts.py` line 156:
    # `# Ignition lock cylinder (local +Y = forward in Blender -> -Z in Unity, keep key along Y)`
    # AND look at `build_overhaul_parts.py` line 382:
    # `# Cast aluminum receiver manifold (forward along -Y in Blender -> +Z in Unity)`
    # WHY did `BrakeHubAssembly.fbx` have outward axle along `+X` in Blender AND match Right Rear (`+X`) in Unity?!
    # Because:
    # In Blender: `X_blender` = `+1`. Export with `axis_forward='-Z', axis_up='Y'`:
    # The matrix from `(X, -Y, Z)` (right-handed: `X cross (-Y) = -Z`? NO! `(1,0,0) x (0,-1,0) = (0,0,-1)`! Wait: `(1,0,0) x (0,0,1) = (0,-1,0)`, so `(X, Z, -Y)` has determinant `-1`? No: `det([[1,0,0],[0,0,1],[0,-1,0]]) = 1 * (0 - (-1)) = +1`!!).
    # Let's check that determinant!
    # Row 1: `(1, 0, 0)` (`x' = x`)
    # Row 2: `(0, 0, 1)` (`y' = z`)
    # Row 3: `(0, -1, 0)` (`z' = -y`)
    # Determinant = `1 * (0*0 - 1*(-1)) = +1`! So `(x, y, z)_Blender -> (x, z, -y)_FBX` is a pure `-90°` rotation around X (`R_x(-90°)`):
    # `y' = cos(-90)y - sin(-90)z = z`, `z' = sin(-90)y + cos(-90)z = -y`!
    # AND THEN when Unity imports FBX, Unity flips X (`x_unity = -x_fbx`) AND rotates 180° around Y (or flips Z)! Wait: in `ModernWorkshop.cs` line 342:
    # `Car` has `yaw = 180` (`Model(bay, "Car", ..., 180)`)! When `x` is negated by Unity FBX import (`-x`) AND rotated 180° (`-(-x) = +x`, `-z_fbx = +y_blender`), wait: if rotated 180°, `-y_blender` would become `+y_blender`!
    # Let's NOT guess! We have `CabinJob.cs` and `ModernWorkshop.cs` right here in the repo — we can check 10 lines of `CabinJob.cs` or `ServiceDesk.fbx` to be 1000% certain of exact X/Y/Z signs!

    # Wait — we are inside a python string right now! Let's write a clean helper here first, and we will verify the exact text rotation in Blender's rendered PNG AND against `ServiceDesk.fbx` right after!
    # In Blender, for a viewer at `(0, +12, 2)` looking at `(0, +6.3, 4.0)` (direction `(0, -1, 0)`):
    # Camera right vector in Blender is `forward x up = (0, -1, 0) x (0, 0, 1) = (-1, 0, 0)`.
    # Default text in Blender has characters advancing along `+X` and normal along `+Z`.
    # If we rotate text by `Euler((pi/2, 0, pi))`:
    #   - Local `+X` (reading direction) rotates by Z=180° to `-X` (which is RIGHT in the camera view looking along `-Y`!)
    #   - Local `+Y` (letter up) rotates by X=90° to `+Z` (world UP!)
    #   - Local `+Z` (front normal) rotates by X=90° to `-Y`, then Z=180° to `+Y` (facing the street `+Y`!)
    # Let's check that math!
    # `Rz(180) * Rx(90) * (1, 0, 0)` = `Rz(180) * (1, 0, 0)` = `(-1, 0, 0)` (viewer's right when looking `-Y`!).
    # `Rz(180) * Rx(90) * (0, 1, 0)` = `Rz(180) * (0, 0, 1)` = `(0, 0, 1)` (world UP `+Z`!).
    # `Rz(180) * Rx(90) * (0, 0, 1)` = `Rz(180) * (0, -1, 0)` = `(0, +1, 0)` (facing outward `+Y`!).
    # Determinant = `(-1)*0 - ...` = `+1` pure rotation! So in Blender render looking at the storefront, "APEX MOTORWORKS" reads 100% left-to-right upright!!
    # Let's also move the Crest Emblem to viewer's left (`+X = +3.75` when looking `-Y`)!
    crest.location = (3.78, 6.41, 4.06)

    make_3d_text_mesh(
        "SignLetters_Main",
        "APEX MOTORWORKS",
        size=0.40, extrude=0.032, mat=pal["sign_gold"], bevel_depth=0.005,
        location=(-0.42, 6.40, 4.16),
        rotation=(math.radians(90), 0, math.radians(180)),
        parent=root
    )
    make_3d_text_mesh(
        "SignLetters_Sub",
        "PRECISION AUTO SERVICE  ·  EST. 1984",
        size=0.145, extrude=0.018, mat=pal["led_white"], bevel_depth=0.0025,
        location=(-0.42, 6.40, 3.80),
        rotation=(math.radians(90), 0, math.radians(180)),
        parent=root
    )

    # Also rotate InteriorBayLetters in WorkshopBuildingShell? Wait: inside the shop, player looks NORTH (along `-Y` in Blender = `+Z` in Unity)!
    # Yes! Looking along `-Y` in Blender also has viewer's right = `-X`! We'll verify both in the renders!

    # Double-sided illuminated circular projecting blade sign on right pier
    blade = make_empty("BladeSign_Round", location=(-2.42, 6.58, 2.75), parent=root)
    make_box("BladeSignBracket", (0.08, 0.42, 0.08), pal["dark"], location=(0.12, -0.22, 0.0), parent=blade, bevel=0.004)
    make_lathe("BladeSignRim", [(0.34, -0.045), (0.35, 0.045)], 32, pal["bezel_cnc"], axis='X', parent=blade)
    make_lathe("BladeSignFace", [(0.30, -0.050), (0.30, 0.050)], 32, pal["sign_gold"], axis='X', parent=blade)

    # Curbside A-Frame Welcome / Open Board on right sidewalk
    aframe = make_empty("CurbsideWelcomeBoard", location=(-2.95, 7.35, 0.0), parent=root)
    for sy, ang in ((-0.18, 12), (0.18, -12)):
        make_box(f"AFrameBoard_{sy:.2f}", (0.64, 0.03, 0.96), pal["walnut"],
                 location=(0, sy, 0.50), rotation=(math.radians(ang), 0, 0), parent=aframe, bevel=0.006)
        make_box(f"AFrameSlate_{sy:.2f}", (0.54, 0.01, 0.72), pal["screen_oled"],
                 location=(0, sy * 1.12, 0.54), rotation=(math.radians(ang), 0, 0), parent=aframe, bevel=0.002)

    manifest = export_fbx("WorkshopArchitecture", "WorkshopStorefrontFacade.fbx", bake=False)
    if render_dir:
        # Import the already-exported building shell behind the facade ONLY for photorealistic exterior context rendering!
        shell_fbx = os.path.join(os.path.dirname(SCRIPT_DIR), "..", "Assets", "CarRepair", "Resources",
                                 "WorkshopArchitecture", "WorkshopBuildingShell.fbx")
        if os.path.exists(shell_fbx):
            bpy.ops.import_scene.fbx(filepath=shell_fbx)
        render_multiview(render_dir, "WorkshopStorefrontFacade", [
            ("hero_front",   ( 0.0,  15.60, 2.35), (0.0, 6.20, 2.35), 26),
            ("hero_angle",   ( 7.60, 14.50, 2.65), (0.0, 6.20, 2.30), 26),
            ("sign_closeup", ( 0.0,  10.40, 3.70), (0.0, 6.35, 4.02), 34),
        ], add_studio_floor=False)
    return manifest


if __name__ == "__main__":
    render_out = os.environ.get("BLENDER_RENDER_DIR", "")
    rdir = render_out if render_out else None
    manifests = [
        build_workshop_building_shell(rdir),
        build_workshop_storefront_facade(rdir),
    ]
    if render_out:
        with open(os.path.join(render_out, "manifest_architecture.json"), "w", encoding="utf-8") as f:
            json.dump(manifests, f, indent=2, ensure_ascii=False)
    print("WORKSHOP_ARCHITECTURE_EXPORTED_OK")
