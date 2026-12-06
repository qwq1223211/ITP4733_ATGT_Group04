"""
Blender 4.2 Studio-Grade Multi-Material Vehicle Generator (Refined V2 — Hollow Cabin & True Cutout Wheel Arches):
  1. Car02_MarlinTouring.fbx  -> 1986 Marlin 240GT Fastback (British Racing Emerald Sport Coupé-Hatch)
  2. Car03_CourierUtility.fbx -> 1986 Nomad Trailwagen 4x4 (Glacier Blue & Ivory Cream Utility Wagon)

100% aligned to Ashford64 coordinate convention:
  - Nose along -Y (Unity +Z), Tail along +Y (Unity -Z)
  - Passenger Right along +X (Unity +X), Driver Left along -X (Unity -X)
  - Up along +Z (Unity +Y), Tyre ground plane strictly at Z = 0.000
  - Exported with bake_space_transform=False to preserve articulated door/hood/boot/wheel pivots & Ref_* anchors.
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


def add_axis_markers(root):
    make_empty("Axis_Origin", (0.0, 0.0, 0.0), parent=root)
    make_empty("Axis_Nose", (0.0, -1.0, 0.0), parent=root)
    make_empty("Axis_X", (1.0, 0.0, 0.0), parent=root)
    make_empty("Axis_Up", (0.0, 0.0, 1.0), parent=root)


def arc_pts_yz(cy, cz, r, deg_start, deg_end, steps):
    """Generates (y, z) arc points from deg_start to deg_end inclusive."""
    pts = []
    for i in range(steps + 1):
        ang = math.radians(deg_start + (deg_end - deg_start) * (i / steps))
        pts.append((cy + math.cos(ang) * r, cz + math.sin(ang) * r))
    return pts


def build_sport_wheel(name, loc, side_sign, radius, width, pal, parent, style="gt10", with_valve=False):
    """Builds a sculpted radial tyre + machined alloy/offroad rim + inner brake rotor & red caliper."""
    w_root = make_empty(f"Ref_{name}", location=loc, parent=parent)
    out_x = side_sign
    hw = width * 0.5
    rim_r = radius * 0.58
    shoulder_r = radius * 0.95

    wheel_obj = make_lathe(
        name,
        [
            (rim_r, -hw * 0.86),
            (rim_r + 0.022, -hw * 0.98),
            (shoulder_r, -hw * 0.90),
            (radius, -hw * 0.58),
            (radius + 0.003, 0.0),
            (radius, hw * 0.58),
            (shoulder_r, hw * 0.90),
            (rim_r + 0.022, hw * 0.98),
            (rim_r, hw * 0.86),
        ],
        40, pal["tyre"], axis='X', location=loc, parent=parent, cap_start=False, cap_end=False
    )

    # Recessed deep-dish dark wheel barrel strictly BEHIND spokes (so spokes, center cap & lugs gleam outside!)
    make_lathe(
        f"{name}_InnerBarrel",
        [(rim_r - 0.006, -hw * 0.78 * out_x), (rim_r - 0.006, hw * 0.42 * out_x)],
        32, pal["dark"], axis='X', parent=wheel_obj, cap_start=True, cap_end=True
    )
    make_lathe(
        f"{name}_OuterLip",
        [
            (rim_r + 0.008, hw * 0.52 * out_x),
            (rim_r + 0.008, hw * 0.84 * out_x),
            (rim_r - 0.018, hw * 0.86 * out_x),
            (rim_r - 0.024, hw * 0.54 * out_x),
        ],
        36, pal["chrome"] if style == "gt10" else pal["alloy"],
        axis='X', parent=wheel_obj, cap_start=False, cap_end=False
    )

    # Inner ventilated brake rotor & red performance caliper glimpsed behind spokes
    make_lathe(f"{name}_InnerBrakeDisc", [(radius * 0.44, -0.012), (radius * 0.44, 0.012)],
               28, pal["alloy"], axis='X', location=(out_x * 0.01, 0, 0), parent=wheel_obj)

    spoke_count = 10 if style == "gt10" else 6
    spoke_thick = 0.019 if style == "gt10" else 0.036
    spoke_mat = pal["alloy"] if style == "gt10" else pal["dark"]
    for i in range(spoke_count):
        ang = 2.0 * math.pi * i / spoke_count
        cy = math.cos(ang) * (rim_r * 0.52)
        cz = math.sin(ang) * (rim_r * 0.52)
        make_box(
            f"{name}_Spoke_{i}",
            (0.016, spoke_thick, rim_r * 0.82),
            spoke_mat,
            location=(out_x * hw * 0.64, cy, cz),
            rotation=(ang + math.pi * 0.5, 0, 0),
            parent=wheel_obj, bevel=0.003
        )

    # Center hub cap & 5 chrome lug nuts
    make_lathe(
        f"{name}_CenterCap",
        [(0.042, hw * 0.56 * out_x), (0.034, hw * 0.78 * out_x)],
        24, pal["gold"] if style == "gt10" else pal["orange"], axis='X', parent=wheel_obj
    )
    for i in range(5):
        ang = 2.0 * math.pi * i / 5.0
        make_lathe(
            f"{name}_Lug_{i}",
            [(0.0085, hw * 0.54 * out_x), (0.0085, hw * 0.74 * out_x)],
            6, pal["chrome"], axis='X',
            location=(0, math.cos(ang) * 0.056, math.sin(ang) * 0.056),
            parent=wheel_obj
        )

    if with_valve:
        vang = math.radians(-38.0)
        vy = math.cos(vang) * (rim_r - 0.024)
        vz = math.sin(vang) * (rim_r - 0.024)
        make_lathe(
            f"{name}_ValveStem",
            [(0.006, 0.0), (0.005, 0.024), (0.0065, 0.032)],
            12, pal["brass"], axis='X',
            location=(out_x * hw * 0.70, vy, vz),
            rotation=(0, math.radians(-20 * out_x), 0),
            parent=wheel_obj
        )
        make_empty(f"Ref_{name}_Valve", location=(loc[0] + out_x * hw * 0.76, loc[1] + vy, loc[2] + vz), parent=parent)

    return wheel_obj, w_root


def build_shared_engine_bay_internals(root, pal, bay_y=-1.415, deck_z=0.705):
    """
    Builds detailed 4-cylinder engine bay internals strictly parented to `root` in world space
    (zero double-offset!) and tucked cleanly beneath the closed hood line.
    """
    make_box("BayFixed", (1.26, 0.96, 0.36), pal["dark"],
             location=(0.0, bay_y + 0.04, deck_z - 0.22), parent=root, bevel=0.010)
    for sx in (-1, 1):
        make_lathe(f"StrutTower_{sx}", [(0.105, -0.16), (0.095, 0.05), (0.070, 0.07)],
                   20, pal["dark"], axis='Z', location=(sx * 0.53, bay_y + 0.06, deck_z - 0.04), parent=root)
    make_tube_along_path(
        "StrutBraceBar",
        [(-0.53, bay_y + 0.06, deck_z + 0.04), (-0.25, bay_y + 0.18, deck_z + 0.07),
         (0.25, bay_y + 0.18, deck_z + 0.07), (0.53, bay_y + 0.06, deck_z + 0.04)],
        0.013, pal["teal"], parent=root
    )

    eng = make_box("EngineFixed", (0.36, 0.54, 0.30), pal["alloy"],
                   location=(0.0, bay_y, deck_z - 0.16), parent=root, bevel=0.010)
    make_lathe("IntakePlenum", [(0.048, -0.22), (0.052, 0.22)], 20, pal["alloy"],
               axis='Y', location=(-0.23, 0.0, 0.06), parent=eng)
    for i in range(4):
        ry = -0.165 + i * 0.11
        make_tube_along_path(
            f"IntakeRunner_{i}",
            [(-0.23, bay_y + ry, deck_z - 0.10), (-0.17, bay_y + ry, deck_z - 0.01), (-0.10, bay_y + ry, deck_z - 0.02)],
            0.019, pal["alloy"], parent=root
        )
        make_tube_along_path(
            f"ExhaustHeader_{i}",
            [(0.15, bay_y + ry, deck_z - 0.08), (0.25, bay_y + ry, deck_z - 0.12), (0.21, bay_y + 0.05, deck_z - 0.26)],
            0.018, pal["brass"], parent=root
        )

    # Removable ribbed ValveCover matching ValveCoverGasket.fbx (0.418 x 0.570m)
    vc = make_box("ValveCover", (0.406, 0.554, 0.078), pal["red"],
                  location=(0.0, bay_y, deck_z + 0.036), parent=root, bevel=0.012)
    for rx in (-0.11, -0.04, 0.04, 0.11):
        make_box(f"ValveCoverRib_{rx:.2f}", (0.012, 0.48, 0.010), pal["alloy"],
                 location=(rx, 0.0, 0.040), parent=vc, bevel=0.002)
    make_lathe("OilFillerCap", [(0.028, 0.036), (0.032, 0.052)],
               18, pal["gold"], axis='Z', location=(0.0, -0.16, 0.0), parent=vc)

    bolt_coords = [
        ("ValveBolt1", ( 0.194, bay_y - 0.254, deck_z + 0.015)),
        ("ValveBolt2", (-0.194, bay_y - 0.254, deck_z + 0.015)),
        ("ValveBolt3", ( 0.194, bay_y + 0.254, deck_z + 0.015)),
        ("ValveBolt4", (-0.194, bay_y + 0.254, deck_z + 0.015)),
    ]
    for bname, bloc in bolt_coords:
        make_lathe(bname, [(0.012, -0.03), (0.012, 0.014), (0.0085, 0.020)],
                   6, pal["chrome"], axis='Z', location=bloc, parent=root)

    bat_loc = (0.425, bay_y - 0.085, deck_z - 0.085)
    bat = make_box("Battery", (0.248, 0.212, 0.195), pal["dark"], location=bat_loc, parent=root, bevel=0.008)
    make_box("BatteryTopCap", (0.252, 0.216, 0.022), pal["teal"], location=(0, 0, 0.092), parent=bat, bevel=0.004)
    for sx in (-0.072, 0.072):
        make_lathe(f"BatteryPost_{sx:.3f}", [(0.010, 0.102), (0.009, 0.122)], 14, pal["brass"],
                   axis='Z', location=(sx, 0.052, 0.0), parent=bat)
    make_box("BatteryClamps", (0.240, 0.080, 0.038), pal["brass"],
             location=(bat_loc[0], bat_loc[1] + 0.052, bat_loc[2] + 0.110), parent=root, bevel=0.004)
    make_box("BatteryRetainer", (0.066, 0.026, 0.024), pal["chrome"],
             location=(bat_loc[0], bat_loc[1] - 0.110, bat_loc[2] - 0.082), parent=root, bevel=0.003)
    make_empty("Ref_BatterySeat", location=bat_loc, parent=root)

    make_box("AirboxLower", (0.260, 0.230, 0.118), pal["dark"],
             location=(-0.420, bay_y + 0.115, deck_z - 0.110), parent=root, bevel=0.008)
    make_box("AirFilter", (0.232, 0.160, 0.036), pal["orange"],
             location=(-0.420, bay_y + 0.115, deck_z - 0.090), parent=root, bevel=0.003)
    make_box("AirboxLid", (0.268, 0.218, 0.054), pal["vinyl"],
             location=(-0.420, bay_y + 0.115, deck_z - 0.046), parent=root, bevel=0.008)

    rad_y = bay_y - 0.420
    make_box("Radiator", (0.665, 0.050, 0.395), pal["alloy"],
             location=(0.0, rad_y, deck_z - 0.215), parent=root, bevel=0.006)
    make_lathe("RadiatorCap", [(0.030, 0.0), (0.032, 0.020)], 16, pal["chrome"],
               axis='Z', location=(0.250, rad_y, deck_z - 0.015), parent=root)
    make_tube_along_path(
        "RadiatorUpperHose",
        [(-0.240, rad_y + 0.02, deck_z - 0.04), (-0.20, rad_y + 0.14, deck_z - 0.02), (-0.11, bay_y - 0.22, deck_z - 0.03)],
        0.022, pal["rubber"], parent=root
    )
    make_lathe("CoolantBottleGlass", [(0.058, -0.075), (0.062, 0.055), (0.026, 0.080)],
               18, pal["dial"], axis='Z', location=(0.465, rad_y + 0.085, deck_z - 0.095), parent=root)


# =============================================================================
# VEHICLE #2: Car02_MarlinTouring.fbx
# 1986 Marlin 240GT Fastback — British Racing Emerald Sport Coupé-Hatch
# =============================================================================
def build_car02_marlin_touring(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Car02_MarlinTouring")
    add_axis_markers(root)

    # 1. Hollow Coupé Side Quarters with True Circular Wheel Arch Cutouts & Door Aperture!
    # Profile in (Y, Z): front nose -> front arch -> rocker sill -> rear arch -> rear valance -> beltline -> door notch -> front fender crest
    front_arch = arc_pts_yz(-1.320, 0.310, 0.365, 195, -15, 16)
    rear_arch  = arc_pts_yz( 1.320, 0.310, 0.365, 195, -15, 16)

    side_pts = (
        [(-1.98, 0.34), (-1.70, 0.25)]
        + front_arch
        + [(-0.94, 0.21), (0.94, 0.21)]
        + rear_arch
        + [(1.70, 0.27), (2.16, 0.34), (2.18, 0.93), (1.92, 0.94),
           (0.42, 0.86), (0.42, 0.30), (-0.75, 0.30), (-0.75, 0.85),
           (-1.32, 0.84), (-1.96, 0.74)]
    )
    for sx, sname in ((-1, "FrontWingLeft"), (1, "FrontWingRight")):
        make_extruded_profile(sname, side_pts, 0.115, pal["paint_emerald"],
                              axis='X', location=(sx * 0.825, 0.0, 0.0), parent=root, bevel=0.022, bevel_segs=3)
        # Sculpted sport wheel-arch flare lips & dark inner wheelhouse splash liners
        for wy in (-1.320, 1.320):
            flare_pts = arc_pts_yz(wy, 0.310, 0.392, 190, -10, 16) + list(reversed(arc_pts_yz(wy, 0.310, 0.352, 190, -10, 16)))
            make_extruded_profile(f"ArchFlare_{sx}_{wy:.2f}", flare_pts, 0.065, pal["paint_emerald"],
                                  axis='X', location=(sx * 0.875, 0.0, 0.0), parent=root, bevel=0.012)
            liner_pts = arc_pts_yz(wy, 0.310, 0.358, 192, -12, 14) + [(wy + 0.30, 0.31), (wy - 0.30, 0.31)]
            make_extruded_profile(f"WheelLiner_{sx}_{wy:.2f}", liner_pts, 0.16, pal["dark"],
                                  axis='X', location=(sx * 0.65, 0.0, 0.0), parent=root, bevel=0.004)
        # Side aerodynamic black rocker skirt
        make_box(f"SideRockerSkirt_{sx}", (0.08, 1.82, 0.09), pal["vinyl"],
                 location=(sx * 0.855, 0.0, 0.20), parent=root, bevel=0.010)

    # 2. Sleek Hollow Greenhouse: Slim Roof Panel + A/B/Fastback C-Pillars + Quarter Windows!
    roof_secs = [
        [(-0.63, -0.38, 1.335), (0.0, -0.40, 1.355), (0.63, -0.38, 1.335)],
        [(-0.64,  0.22, 1.350), (0.0,  0.22, 1.372), (0.64,  0.22, 1.350)],
        [(-0.62,  0.82, 1.325), (0.0,  0.82, 1.345), (0.62,  0.82, 1.325)],
    ]
    make_loft_surface("BodyInWhite", roof_secs, pal["paint_emerald"],
                      solidify_thick=-0.028, subsurf_levels=1, parent=root)

    for sx in (-1, 1):
        # Raked A-pillar from fender cowl (-0.75, 0.85) cleanly up to roof corner (-0.38, 1.335)
        make_tube_along_path(
            f"APillar_{sx}",
            [(sx * 0.785, -0.78, 0.85), (sx * 0.705, -0.58, 1.11), (sx * 0.625, -0.38, 1.335)],
            0.032, pal["paint_emerald"], parent=root
        )
        # Slim blacked-out B-pillar at rear edge of front door (Y = +0.42)
        make_tube_along_path(
            f"BPillar_{sx}",
            [(sx * 0.785, 0.42, 0.86), (sx * 0.705, 0.43, 1.11), (sx * 0.630, 0.44, 1.345)],
            0.026, pal["vinyl"], parent=root
        )
        # Wide Fastback C-pillar sail panel lofted cleanly from beltline (x=±0.80) to roof rail (x=±0.625)!
        c_secs = [
            [(sx * 0.805, 1.56, 0.90), (sx * 0.805, 1.98, 0.93)],
            [(sx * 0.625, 0.80, 1.33), (sx * 0.625, 1.08, 1.315)],
        ]
        make_loft_surface(f"FastbackCPillar_{sx}", c_secs, pal["paint_emerald"],
                          solidify_thick=-0.035 * sx, parent=root)
        # Flush GT Rear Quarter Glass lofted cleanly between B-pillar (y=0.43) & C-pillar!
        q_secs = [
            [(sx * 0.795, 0.43, 0.855), (sx * 0.795, 1.56, 0.90)],
            [(sx * 0.628, 0.44, 1.340), (sx * 0.628, 0.81, 1.33)],
        ]
        make_loft_surface(f"QuarterGlass_{sx}", q_secs, pal["glass"],
                          solidify_thick=-0.008 * sx, parent=root)

    # Underbody floorpan, cowl bulkhead & rear trunk bulkhead (BodyFixedPanels + ChassisRails)
    make_box("BodyFixedPanels", (1.58, 3.65, 0.08), pal["dark"], location=(0.0, 0.12, 0.22), parent=root, bevel=0.010)
    make_box("ChassisRails", (1.36, 3.96, 0.10), pal["dark"], location=(0.0, 0.06, 0.16), parent=root, bevel=0.008)
    make_box("BodyWheelhouses", (1.52, 0.55, 0.48), pal["dark"], location=(0.0, -0.80, 0.54), parent=root, bevel=0.008)

    # 3. Flush Raked Windscreen & Wipers (clipped strictly inside A-pillars!)
    ws_secs = [
        [(-0.75, -0.78, 0.855), (0.0, -0.80, 0.870), (0.75, -0.78, 0.855)],
        [(-0.61, -0.39, 1.330), (0.0, -0.41, 1.348), (0.61, -0.39, 1.330)],
    ]
    make_loft_surface("Glass_Windscreen", ws_secs, pal["glass"], solidify_thick=0.006, parent=root)
    for sx, wname in ((-0.32, "WiperCompanionArm"), (0.26, "Wiper16Arm")):
        make_box(wname, (0.40, 0.020, 0.016), pal["dark"],
                 location=(sx, -0.79, 0.88), rotation=(0, 0, math.radians(-7)), parent=root, bevel=0.002)

    # 4. Sculpted Wedge Bonnet (HoodMoving) — sits flush over engine bay with zero poke-through!
    make_empty("Ref_HoodHinge", location=(0.0, -0.820, 0.865), parent=root)
    make_empty("Ref_HoodLift", location=(0.0, -1.955, 0.745), parent=root)
    make_empty("Ref_HoodLatch", location=(0.0, -1.910, 0.725), parent=root)

    hood_secs = [
        [(-0.75, y, z_edge), (-0.30, y, z_dome), (0.0, y, z_dome + 0.020), (0.30, y, z_dome), (0.75, y, z_edge)]
        for (y, z_edge, z_dome) in [
            (-0.80, 0.855, 0.880),
            (-1.20, 0.835, 0.865),
            (-1.60, 0.795, 0.825),
            (-1.95, 0.738, 0.752),
        ]
    ]
    hood = make_loft_surface("HoodMoving", hood_secs, pal["paint_emerald"],
                             solidify_thick=-0.016, subsurf_levels=1, parent=root)
    for sx in (-1, 1):
        make_box(f"HoodVent_{sx}", (0.14, 0.22, 0.010), pal["dark"],
                 location=(sx * 0.24, -1.30, 0.868), rotation=(math.radians(5.5), 0, 0), parent=hood, bevel=0.002)
    make_tube_along_path("HoodPropRod", [(0.60, -1.04, 0.81), (0.60, -1.76, 0.76)], 0.008, pal["chrome"], parent=root)

    # 5. Quad-Optic GT Front Fascia, Fog Lamps & Twin-Exhaust Rear Bumper
    fb = make_box("FrontBumper", (1.78, 0.28, 0.28), pal["paint_emerald"],
                  location=(0.0, -1.99, 0.41), parent=root, bevel=0.032)
    make_box("FrontChinSpoiler", (1.76, 0.18, 0.065), pal["rubber"],
             location=(0.0, -2.05, 0.24), parent=root, bevel=0.012)
    for sx in (-0.54, 0.54):
        make_box(f"FrontFogLamp_{sx:.2f}", (0.16, 0.05, 0.065), pal["amber_lamp"],
                 location=(sx, -2.12, 0.36), parent=root, bevel=0.005)

    make_box("Grille", (0.74, 0.08, 0.155), pal["dark"], location=(0.0, -1.98, 0.64), parent=root, bevel=0.008)
    for i in range(3):
        make_box(f"GrilleBar_{i}", (0.70, 0.09, 0.011), pal["chrome"],
                 location=(0.0, -1.99, 0.60 + i * 0.038), parent=root, bevel=0.002)
    for sx, side in ((-1, "L"), (1, "R")):
        make_box(f"LampFront{side}Frame", (0.44, 0.09, 0.155), pal["dark"],
                 location=(sx * 0.59, -1.97, 0.64), parent=root, bevel=0.008)
        make_box(f"LampFront{side}Outer", (0.175, 0.06, 0.115), pal["headlamp"],
                 location=(sx * 0.67, -1.995, 0.64), parent=root, bevel=0.006)
        make_box(f"LampFront{side}Inner", (0.165, 0.06, 0.115), pal["headlamp"],
                 location=(sx * 0.48, -1.995, 0.64), parent=root, bevel=0.006)
        make_box(f"LampFront{side}Corner", (0.065, 0.11, 0.145), pal["amber_lamp"],
                 location=(sx * 0.835, -1.94, 0.64), parent=root, bevel=0.006)

    make_box("RearBumper", (1.76, 0.28, 0.28), pal["paint_emerald"],
             location=(0.0, 2.15, 0.43), parent=root, bevel=0.030)
    make_box("RearDiffuserValance", (1.62, 0.14, 0.11), pal["rubber"],
             location=(0.0, 2.22, 0.29), parent=root, bevel=0.010)
    for sx in (-0.48, -0.38, 0.38, 0.48):
        make_lathe(f"QuadExhaustTip_{sx:.2f}", [(0.028, 0.0), (0.030, 0.12)], 20, pal["chrome"],
                   axis='Y', location=(sx, 2.23, 0.27), parent=root, cap_end=False)

    # Rear Tailgate Panel & Smoked Ruby Tail-Lamps
    make_box("BootFixed", (1.58, 0.12, 0.36), pal["paint_emerald"],
             location=(0.0, 2.13, 0.74), parent=root, bevel=0.012)
    for sx, side in ((-1, "L"), (1, "R")):
        make_box(f"LampRear{side}", (0.50, 0.08, 0.145), pal["dark"],
                 location=(sx * 0.55, 2.17, 0.76), parent=root, bevel=0.008)
        make_box(f"LampRear{side}Glass", (0.48, 0.05, 0.130), pal["taillamp"],
                 location=(sx * 0.55, 2.20, 0.76), parent=root, bevel=0.006)
    make_box("RearCenterGarnish", (0.58, 0.05, 0.130), pal["vinyl"],
             location=(0.0, 2.195, 0.76), parent=root, bevel=0.005)

    # Framed Glass Fastback Hatch Tailgate (BootMoving) + Ducktail Spoiler!
    make_empty("Ref_BootHinge", location=(0.0, 0.82, 1.335), parent=root)
    make_empty("Ref_BootGrip", location=(0.0, 2.14, 0.95), parent=root)
    boot = make_empty("BootMovingGroup", location=(0.0, 1.44, 1.135),
                      rotation=(math.radians(-18.2), 0, 0), parent=root)
    # Outer painted hatch frame surrounding clear rear glass!
    make_box("BootMoving", (1.28, 0.12, 0.045), pal["paint_emerald"],
             location=(0.0, 0.58, 0.0), parent=boot, bevel=0.010)
    make_box("BootTopHeader", (1.24, 0.10, 0.040), pal["paint_emerald"],
             location=(0.0, -0.58, 0.0), parent=boot, bevel=0.008)
    for sx in (-0.59, 0.59):
        make_box(f"BootSideRail_{sx:.2f}", (0.09, 1.18, 0.042), pal["paint_emerald"],
                 location=(sx, 0.0, 0.0), parent=boot, bevel=0.008)
    make_box("Glass_Backlight", (1.10, 1.06, 0.012), pal["glass"],
             location=(0.0, 0.0, 0.010), parent=boot, bevel=0.002)
    make_box("DucktailSpoiler", (1.42, 0.15, 0.085), pal["rubber"],
             location=(0.0, 0.64, 0.045), rotation=(math.radians(24), 0, 0), parent=boot, bevel=0.012)
    make_box("LuggageTub", (1.28, 0.95, 0.32), pal["vinyl"], location=(0.0, 1.52, 0.62), parent=root, bevel=0.010)

    # 6. Articulated Frameless Doors (fitted flush inside door aperture Y: -0.75 .. +0.42!)
    for sx, dname in ((-1, "DoorFL"), (1, "DoorFR")):
        make_empty(f"Ref_{dname}", location=(sx * 0.825, -0.740, 0.600), parent=root)
        dpanel = make_box(f"{dname}_Panel", (0.095, 1.155, 0.575), pal["paint_emerald"],
                          location=(sx * 0.830, -0.165, 0.565), parent=root, bevel=0.016)
        make_box(f"{dname}_InnerTrim", (0.028, 1.06, 0.48), pal["leather_tan"],
                 location=(-sx * 0.050, 0.0, 0.01), parent=dpanel, bevel=0.006)
        # Trapezoidal side door glass lofted flush from door sill (x=±0.795) into roof rail (x=±0.628)!
        dg_secs = [
            [(sx * 0.795, -0.74, 0.850), (sx * 0.795, 0.42, 0.855)],
            [(sx * 0.628, -0.38, 1.335), (sx * 0.628, 0.43, 1.340)],
        ]
        make_loft_surface(f"{dname}_Glass", dg_secs, pal["glass"],
                          solidify_thick=-0.008 * sx, parent=root)
        make_box(f"{dname}_OuterHandle", (0.026, 0.135, 0.030), pal["chrome"],
                 location=(sx * 0.888, 0.24, 0.77), parent=root, bevel=0.005)
        make_box(f"{dname}_InsideRelease", (0.030, 0.085, 0.026), pal["chrome"],
                 location=(sx * 0.755, -0.44, 0.74), parent=root, bevel=0.004)
        make_box(f"{dname}_Mirror", (0.145, 0.085, 0.080), pal["paint_emerald"],
                 location=(sx * 0.925, -0.58, 0.87), parent=root, bevel=0.012)

    # 7. Saddle-Tan Executive Sport Cabin Interior (100% CabinJob compatible!)
    carpet = make_box("CabinCarpet", (1.44, 1.95, 0.05), pal["vinyl"], location=(0.0, 0.12, 0.28), parent=root, bevel=0.008)
    make_box("CenterConsoleTunnel", (0.22, 1.32, 0.20), pal["leather_tan"], location=(0.0, -0.06, 0.12), parent=carpet, bevel=0.012)
    make_tube_along_path("GearShifterStick", [(0.0, -0.22, 0.48), (0.0, -0.19, 0.65)], 0.010, pal["chrome"], parent=root)
    make_lathe("GearShiftKnob", [(0.023, -0.02), (0.025, 0.02)], 18, pal["walnut"], axis='Z', location=(0.0, -0.19, 0.67), parent=root)

    seats_root = make_box("CabinSeats", (1.26, 0.52, 0.13), pal["leather_tan"],
                          location=(0.0, 0.12, 0.40), parent=root, bevel=0.022)
    for sx in (-0.39, 0.39):
        make_box(f"BucketBackrest_{sx:.2f}", (0.46, 0.12, 0.56), pal["leather_tan"],
                 location=(sx, 0.21, 0.31), rotation=(math.radians(-14), 0, 0), parent=seats_root, bevel=0.022)
        make_box(f"Headrest_{sx:.2f}", (0.23, 0.085, 0.16), pal["leather_tan"],
                 location=(sx, 0.30, 0.65), rotation=(math.radians(-10), 0, 0), parent=seats_root, bevel=0.016)
    make_box("RearSportBench", (1.22, 0.48, 0.38), pal["leather_tan"],
             location=(0.0, 0.78, 0.15), parent=seats_root, bevel=0.022)
    make_empty("Ref_DriverSeat", location=(-0.390, 0.140, 0.505), parent=root)
    make_empty("Ref_PassengerSeat", location=(0.390, 0.140, 0.505), parent=root)

    dash = make_box("CabinDashboard", (1.42, 0.44, 0.28), pal["vinyl"],
                    location=(0.0, -0.56, 0.73), parent=root, bevel=0.020)
    make_box("DashBinnacleHood", (0.46, 0.24, 0.13), pal["leather_tan"],
             location=(-0.39, 0.06, 0.17), parent=dash, bevel=0.015)
    for gx in (-0.50, -0.39, -0.28):
        make_lathe(f"GaugeDial_{gx:.2f}", [(0.044, -0.01), (0.044, 0.01)], 22, pal["dial"],
                   axis='Y', location=(gx, 0.17, 0.16), parent=dash)
    make_box("DashWalnutTrimStrip", (1.34, 0.02, 0.05), pal["walnut"],
             location=(0.0, 0.215, 0.05), parent=dash, bevel=0.004)

    sw_loc = (-0.390, -0.275, 0.835)
    sw = make_lathe("SteeringWheel", [(0.046, -0.03), (0.050, 0.02)], 20, pal["dark"],
                    axis='Y', location=sw_loc, rotation=(math.radians(22), 0, 0), parent=root)
    pts = [(math.cos(a) * 0.170, 0.0, math.sin(a) * 0.170) for a in [2 * math.pi * k / 28 for k in range(29)]]
    make_tube_along_path("SteeringWheelRim", pts, 0.015, pal["rubber"], location=sw_loc,
                         rotation=(math.radians(22), 0, 0), parent=root)
    for sang in (-150, -30, 90):
        rad = math.radians(sang)
        make_box(f"WheelSpoke_{sang}", (0.026, 0.010, 0.150), pal["alloy"],
                 location=(math.cos(rad) * 0.075, 0.0, math.sin(rad) * 0.075),
                 rotation=(0, rad - math.pi * 0.5, 0), parent=sw, bevel=0.002)

    make_empty("Ref_DashTelltales", location=(-0.390, -0.385, 0.915), parent=root)
    make_empty("Ref_IgnitionKey", location=(-0.265, -0.340, 0.785), parent=root)
    make_empty("Ref_HvacDial", location=(0.000, -0.330, 0.785), parent=root)
    make_empty("Ref_UnderdashTrim", location=(0.390, -0.355, 0.595), parent=root)
    make_empty("Ref_BlowerResistor", location=(0.350, -0.415, 0.598), parent=root)

    # 8. Engine Bay Internals (tucked cleanly at deck_z = 0.705) & 4 GT 10-Spoke Wheels
    build_shared_engine_bay_internals(root, pal, bay_y=-1.415, deck_z=0.705)

    build_sport_wheel("WheelFL", (-0.795, -1.320, 0.310), -1, 0.310, 0.225, pal, root, style="gt10")
    build_sport_wheel("WheelFR", ( 0.795, -1.320, 0.310),  1, 0.310, 0.225, pal, root, style="gt10")
    build_sport_wheel("WheelRL", (-0.795,  1.320, 0.310), -1, 0.310, 0.225, pal, root, style="gt10")
    build_sport_wheel("WheelRR", ( 0.795,  1.320, 0.310),  1, 0.310, 0.225, pal, root, style="gt10", with_valve=True)

    manifest = export_fbx("OverhaulVehicles", "Car02_MarlinTouring.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "Car02_MarlinTouring", [
            ("front34", (-3.15, -3.55, 1.58), (0.0, -0.05, 0.65), 38),
            ("rear34",  ( 3.15,  3.65, 1.65), (0.0,  0.12, 0.65), 38),
            ("side",    (-4.50,  0.05, 0.88), (0.0,  0.05, 0.65), 42),
            ("cabin",   (-1.95, -0.95, 1.52), (-0.15,-0.25, 0.75), 35),
        ])
    return manifest


# =============================================================================
# VEHICLE #3: Car03_CourierUtility.fbx
# 1986 Nomad Trailwagen 4x4 — Glacier-Blue & Ivory Dual-Tone Utility Wagon
# =============================================================================
def build_car03_courier_utility(render_dir=None):
    reset_scene()
    pal = standard_palette()
    root = make_empty("Car03_CourierUtility")
    add_axis_markers(root)

    # 1. Hollow Rugged 4x4 Side Bodywork with True Open Wheel Arch Cutouts & Door Notch!
    front_arch = arc_pts_yz(-1.380, 0.335, 0.405, 192, -12, 16)
    rear_arch  = arc_pts_yz( 1.380, 0.335, 0.405, 192, -12, 16)

    wagon_side_pts = (
        [(-2.12, 0.38), (-1.82, 0.32)]
        + front_arch
        + [(-0.95, 0.28), (0.95, 0.28)]
        + rear_arch
        + [(1.82, 0.32), (2.20, 0.38), (2.20, 0.96),
           (0.08, 0.96), (0.08, 0.34), (-0.82, 0.34), (-0.82, 0.96), (-2.10, 0.95)]
    )
    for sx, sname in ((-1, "FrontWingLeft"), (1, "FrontWingRight")):
        make_extruded_profile(sname, wagon_side_pts, 0.11, pal["paint_glacier"],
                              axis='X', location=(sx * 0.865, 0.0, 0.0), parent=root, bevel=0.018)
        # Ivory Cream two-tone belt stripes cleanly flanking front fender & rear quarter above wheel arches!
        make_box(f"BeltStripeFront_{sx}", (0.022, 1.24, 0.19), pal["paint_cream"],
                 location=(sx * 0.922, -1.45, 0.83), parent=root, bevel=0.006)
        make_box(f"BeltStripeRear_{sx}", (0.022, 2.06, 0.19), pal["paint_cream"],
                 location=(sx * 0.922,  1.12, 0.83), parent=root, bevel=0.006)

        # Heavy bolted black offroad wheel arch flares + deep splash liners!
        for wy in (-1.380, 1.380):
            flare_pts = arc_pts_yz(wy, 0.335, 0.440, 190, -10, 16) + list(reversed(arc_pts_yz(wy, 0.335, 0.392, 190, -10, 16)))
            make_extruded_profile(f"OffroadFlare_{sx}_{wy:.2f}", flare_pts, 0.075, pal["rubber"],
                                  axis='X', location=(sx * 0.915, 0.0, 0.0), parent=root, bevel=0.012)
            liner_pts = arc_pts_yz(wy, 0.335, 0.398, 192, -12, 14) + [(wy + 0.34, 0.34), (wy - 0.34, 0.34)]
            make_extruded_profile(f"WheelLiner_{sx}_{wy:.2f}", liner_pts, 0.16, pal["dark"],
                                  axis='X', location=(sx * 0.66, 0.0, 0.0), parent=root, bevel=0.004)
        # Diamond-plate side step bar between front & rear arches
        make_box(f"SideStepBar_{sx}", (0.14, 1.82, 0.042), pal["alloy"],
                 location=(sx * 0.935, 0.0, 0.25), parent=root, bevel=0.006)

    # Underbody floorpan, ladder-frame ChassisRails & 4 hydraulic lift jacking points
    make_box("BodyFixedPanels", (1.66, 3.88, 0.09), pal["dark"], location=(0.0, 0.06, 0.29), parent=root, bevel=0.010)
    make_box("ChassisRails", (1.44, 4.18, 0.14), pal["dark"], location=(0.0, 0.05, 0.21), parent=root, bevel=0.008)
    make_box("BodyWheelhouses", (1.62, 0.56, 0.52), pal["dark"], location=(0.0, -0.88, 0.60), parent=root, bevel=0.008)
    for sx, sxl in ((-0.68, "L"), (0.68, "R")):
        for sy, syl in ((-0.88, "F"), (0.88, "R")):
            make_empty(f"Ref_LiftPad_{syl}{sxl}", location=(sx, sy, 0.145), parent=root)

    # 2. Tall Panoramic Greenhouse Roof + Expedition Tubular Rack & 4 Rally Spotlights
    make_box("BodyInWhite", (1.72, 3.12, 0.085), pal["paint_cream"],
             location=(0.0, 0.50, 1.775), parent=root, bevel=0.022)
    for sx in (-1, 1):
        make_box(f"PillarA_{sx}", (0.072, 0.105, 0.84), pal["paint_glacier"],
                 location=(sx * 0.825, -0.86, 1.36), rotation=(math.radians(-16), 0, 0), parent=root, bevel=0.010)
        make_box(f"PillarB_{sx}", (0.072, 0.115, 0.80), pal["paint_glacier"],
                 location=(sx * 0.835, 0.08, 1.36), parent=root, bevel=0.008)
        make_box(f"PillarC_{sx}", (0.072, 0.130, 0.80), pal["paint_glacier"],
                 location=(sx * 0.835, 1.06, 1.36), parent=root, bevel=0.008)
        make_box(f"PillarD_{sx}", (0.092, 0.210, 0.82), pal["paint_glacier"],
                 location=(sx * 0.825, 2.02, 1.36), rotation=(math.radians(4), 0, 0), parent=root, bevel=0.012)
        make_box(f"CargoSideGlass_{sx}", (0.014, 1.84, 0.72), pal["glass"],
                 location=(sx * 0.830, 1.04, 1.35), parent=root, bevel=0.003)

    rack = make_empty("RoofRackAssembly", location=(0.0, 0.52, 1.84), parent=root)
    rack_loop = [(-0.75, -1.26, 0.04), (0.75, -1.26, 0.04), (0.75, 1.34, 0.04),
                 (-0.75, 1.34, 0.04), (-0.75, -1.26, 0.04)]
    make_tube_along_path("RoofRackRail", rack_loop, 0.018, pal["dark"], location=(0.0, 0.52, 1.84), parent=root)
    for cy in (-1.0, -0.5, 0.0, 0.5, 1.0):
        make_box(f"RoofCrossbar_{cy:.1f}", (1.48, 0.04, 0.020), pal["alloy"],
                 location=(0.0, cy, 0.02), parent=rack, bevel=0.003)
    for lx in (-0.48, -0.16, 0.16, 0.48):
        make_lathe(f"RoofRallyLamp_{lx:.2f}", [(0.068, -0.04), (0.072, 0.03)], 20, pal["dark"],
                   axis='Y', location=(lx, -1.28, 0.085), parent=rack)
        make_lathe(f"RoofRallyLens_{lx:.2f}", [(0.062, -0.046), (0.062, -0.038)], 20, pal["headlamp"],
                   axis='Y', location=(lx, -1.28, 0.085), parent=rack)

    # 3. Round-Headlamp Heritage Front Nose, Bull-Bar Bumper & Hinged Bonnet
    make_empty("Ref_HoodHinge", location=(0.0, -0.960, 0.985), parent=root)
    make_empty("Ref_HoodLift", location=(0.0, -2.090, 0.940), parent=root)
    make_empty("Ref_HoodLatch", location=(0.0, -2.050, 0.910), parent=root)

    hood = make_box("HoodMoving", (1.62, 1.14, 0.060), pal["paint_glacier"],
                    location=(0.0, -1.53, 0.975), rotation=(math.radians(2.8), 0, 0), parent=root, bevel=0.018)
    make_box("HoodCenterRidge", (0.56, 1.04, 0.028), pal["paint_glacier"],
             location=(0.0, 0.0, 0.032), parent=hood, bevel=0.010)
    make_tube_along_path("HoodPropRod", [(0.64, -1.12, 0.91), (0.64, -1.92, 0.89)], 0.009, pal["chrome"], parent=root)

    make_box("Grille", (1.68, 0.08, 0.34), pal["paint_cream"], location=(0.0, -2.11, 0.74), parent=root, bevel=0.014)
    for i in range(4):
        make_box(f"GrilleSlot_{i}", (0.88, 0.09, 0.036), pal["dark"],
                 location=(0.0, -2.12, 0.635 + i * 0.066), parent=root, bevel=0.004)
    for sx, side in ((-1, "L"), (1, "R")):
        make_lathe(f"LampFront{side}Frame", [(0.115, -0.02), (0.122, 0.04)], 28, pal["chrome"],
                   axis='Y', location=(sx * 0.63, -2.14, 0.76), parent=root)
        make_lathe(f"LampFront{side}Outer", [(0.102, -0.036), (0.102, -0.016)], 28, pal["headlamp"],
                   axis='Y', location=(sx * 0.63, -2.14, 0.76), parent=root)
        make_box(f"LampFront{side}Corner", (0.11, 0.06, 0.062), pal["amber_lamp"],
                 location=(sx * 0.63, -2.14, 0.60), parent=root, bevel=0.006)

    make_box("FrontBumper", (1.90, 0.24, 0.20), pal["dark"], location=(0.0, -2.20, 0.38), parent=root, bevel=0.016)
    make_tube_along_path(
        "FrontBullBar",
        [(-0.52, -2.22, 0.44), (-0.46, -2.30, 0.85), (0.46, -2.30, 0.85), (0.52, -2.22, 0.44)],
        0.026, pal["chrome"], parent=root
    )
    for sx in (-0.46, 0.46):
        make_box(f"TowHook_{sx:.2f}", (0.045, 0.09, 0.085), pal["orange"],
                 location=(sx, -2.30, 0.36), parent=root, bevel=0.008)

    # 4. Articulated Front Doors (flush inside Y: -0.82 .. +0.08), Windscreen & Upright Utility Cabin
    make_box("Glass_Windscreen", (1.58, 0.016, 0.76), pal["glass"],
             location=(0.0, -0.86, 1.36), rotation=(math.radians(-16), 0, 0), parent=root, bevel=0.004)
    for sx, dname in ((-1, "DoorFL"), (1, "DoorFR")):
        make_empty(f"Ref_{dname}", location=(sx * 0.870, -0.800, 0.680), parent=root)
        dpanel = make_box(f"{dname}_Panel", (0.095, 0.885, 0.63), pal["paint_glacier"],
                          location=(sx * 0.870, -0.37, 0.645), parent=root, bevel=0.014)
        make_box(f"{dname}_BeltStripe", (0.022, 0.880, 0.19), pal["paint_cream"],
                 location=(sx * 0.052, 0.0, 0.185), parent=dpanel, bevel=0.005)
        make_box(f"{dname}_Glass", (0.014, 0.84, 0.68), pal["glass"],
                 location=(sx * 0.835, -0.35, 1.35), parent=root, bevel=0.003)
        make_box(f"{dname}_OuterHandle", (0.030, 0.14, 0.034), pal["chrome"],
                 location=(sx * 0.935, -0.02, 0.86), parent=root, bevel=0.005)
        make_box(f"{dname}_InsideRelease", (0.030, 0.09, 0.028), pal["chrome"],
                 location=(sx * 0.805, -0.58, 0.84), parent=root, bevel=0.004)
        make_box(f"{dname}_Mirror", (0.15, 0.08, 0.18), pal["dark"],
                 location=(sx * 0.96, -0.68, 1.08), parent=root, bevel=0.010)

    make_box("CabinCarpet", (1.58, 1.95, 0.05), pal["rubber"], location=(0.0, 0.02, 0.35), parent=root, bevel=0.008)
    seats = make_box("CabinSeats", (1.38, 0.54, 0.15), pal["seat_slate"], location=(0.0, -0.22, 0.52), parent=root, bevel=0.020)
    for sx in (-0.42, 0.42):
        make_box(f"UtilitySeatBack_{sx:.2f}", (0.50, 0.13, 0.60), pal["seat_slate"],
                 location=(sx, 0.22, 0.33), rotation=(math.radians(-10), 0, 0), parent=seats, bevel=0.020)
    make_box("CabinDashboard", (1.54, 0.40, 0.30), pal["vinyl"], location=(0.0, -0.68, 0.86), parent=root, bevel=0.018)
    sw_loc = (-0.42, -0.42, 0.96)
    make_tube_along_path(
        "SteeringWheel",
        [(math.cos(a) * 0.18, 0.0, math.sin(a) * 0.18) for a in [2 * math.pi * k / 28 for k in range(29)]],
        0.016, pal["rubber"], location=sw_loc, rotation=(math.radians(28), 0, 0), parent=root
    )

    # 5. Framed Glazed Rear Liftgate (BootMoving), Cargo Bay & WheelJob Tail-Lamp Cavity!
    make_empty("Ref_BootHinge", location=(0.0, 2.040, 1.745), parent=root)
    make_empty("Ref_BootGrip", location=(0.0, 2.225, 0.920), parent=root)

    boot_grp = make_empty("BootMovingGroup", location=(0.0, 2.15, 1.08),
                          rotation=(math.radians(3.5), 0, 0), parent=root)
    # Lower painted tailgate panel + upper open window frame + genuine clear rear window!
    make_box("BootMoving", (1.54, 0.075, 0.62), pal["paint_glacier"],
             location=(0.0, 0.0, -0.34), parent=boot_grp, bevel=0.014)
    make_box("BootCreamBand", (1.55, 0.080, 0.19), pal["paint_cream"],
             location=(0.0, 0.002, -0.25), parent=boot_grp, bevel=0.006)
    make_box("BootTopHeader", (1.52, 0.070, 0.09), pal["paint_glacier"],
             location=(0.0, 0.0, 0.62), parent=boot_grp, bevel=0.010)
    for sx in (-0.715, 0.715):
        make_box(f"BootWindowPillar_{sx:.3f}", (0.11, 0.070, 0.66), pal["paint_glacier"],
                 location=(sx, 0.0, 0.28), parent=boot_grp, bevel=0.008)
    make_box("Glass_Backlight", (1.32, 0.016, 0.60), pal["glass"],
             location=(0.0, 0.0, 0.28), parent=boot_grp, bevel=0.003)
    make_box("BootRearWiper", (0.46, 0.025, 0.018), pal["dark"],
             location=(0.12, 0.042, 0.04), rotation=(0, math.radians(-12), 0), parent=boot_grp, bevel=0.002)
    make_box("BootLicensePlinth", (0.56, 0.035, 0.14), pal["chrome"],
             location=(0.0, 0.046, -0.25), parent=boot_grp, bevel=0.006)

    make_box("RearBumper", (1.90, 0.24, 0.20), pal["dark"], location=(0.0, 2.24, 0.38), parent=root, bevel=0.016)
    make_box("LuggageTub", (1.48, 1.50, 0.08), pal["vinyl"], location=(0.0, 1.32, 0.38), parent=root, bevel=0.008)

    for sx, side in ((-1, "L"), (1, "R")):
        make_box(f"LampRear{side}", (0.145, 0.09, 0.38), pal["dark"],
                 location=(sx * 0.840, 2.18, 0.82), parent=root, bevel=0.008)
        make_box(f"LampRear{side}Glass", (0.130, 0.055, 0.35), pal["taillamp"],
                 location=(sx * 0.840, 2.215, 0.82), parent=root, bevel=0.006)

    make_empty("Ref_TrunkAccessCover", location=(0.740, 1.980, 0.820), parent=root)
    make_empty("Ref_TailLampSocket", location=(0.810, 2.120, 0.820), parent=root)
    make_empty("Ref_BrakeHubRR", location=(0.805, 1.380, 0.335), parent=root)

    # 6. Engine Bay Internals (tucked cleanly at deck_z = 0.820) & 4 All-Terrain 6-Spoke Wheels
    build_shared_engine_bay_internals(root, pal, bay_y=-1.520, deck_z=0.820)

    build_sport_wheel("WheelFL", (-0.805, -1.380, 0.335), -1, 0.335, 0.245, pal, root, style="offroad6")
    build_sport_wheel("WheelFR", ( 0.805, -1.380, 0.335),  1, 0.335, 0.245, pal, root, style="offroad6")
    build_sport_wheel("WheelRL", (-0.805,  1.380, 0.335), -1, 0.335, 0.245, pal, root, style="offroad6")
    build_sport_wheel("WheelRR", ( 0.805,  1.380, 0.335),  1, 0.335, 0.245, pal, root, style="offroad6", with_valve=True)

    manifest = export_fbx("OverhaulVehicles", "Car03_CourierUtility.fbx", bake=False)
    if render_dir:
        render_multiview(render_dir, "Car03_CourierUtility", [
            ("front34", (-3.35, -3.75, 1.92), (0.0, -0.05, 0.90), 38),
            ("rear34",  ( 3.35,  3.85, 1.95), (0.0,  0.15, 0.90), 38),
            ("side",    (-4.80,  0.05, 1.08), (0.0,  0.05, 0.90), 42),
            ("tail_rr", ( 2.35,  2.95, 1.15), (0.65, 1.65, 0.65), 38),
        ])
    return manifest


if __name__ == "__main__":
    render_out = os.environ.get("BLENDER_RENDER_DIR", "")
    manifests = [
        build_car02_marlin_touring(render_out if render_out else None),
        build_car03_courier_utility(render_out if render_out else None),
    ]
    if render_out:
        with open(os.path.join(render_out, "manifest_vehicles.json"), "w", encoding="utf-8") as f:
            json.dump(manifests, f, indent=2, ensure_ascii=False)
    print("VEHICLES_V2_REFINED_OK")
