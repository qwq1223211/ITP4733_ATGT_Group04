"""
Master Headless Pipeline for All V2 CarRepair 3D Assets (Blender 4.2 LTS):
  - Module 1: Car #2 (Car02_MarlinTouring.fbx) & Car #3 (Car03_CourierUtility.fbx)
  - Module 2: 12 Upgraded Shop Tools & Pro Upgrade Kits (ShopTools/*.fbx)
  - Module 3: Modern Workshop Building Shell & "APEX MOTORWORKS" Storefront (WorkshopArchitecture/*.fbx)
  - Module 4: 4 Zero-Z-Fight Spatial UI Hardware Frames (WorkshopUI/*.fbx)

Run headless:
  blender -b --python "vr game/Tools/Blender/build_all_v2_assets.py"
"""
import os
import sys
import json

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
if SCRIPT_DIR not in sys.path:
    sys.path.insert(0, SCRIPT_DIR)

import build_vehicles_v2
import build_shop_tools_v2
import build_workshop_and_storefront
import build_ui_hardware


def run_all():
    render_out = os.environ.get("BLENDER_RENDER_DIR", "")
    rdir = render_out if render_out else None

    all_manifests = {
        "vehicles": [
            build_vehicles_v2.build_car02_marlin_touring(rdir),
            build_vehicles_v2.build_car03_courier_utility(rdir),
        ],
        "shop_tools": [
            build_shop_tools_v2.build_socket_set(rdir),
            build_shop_tools_v2.build_screwdriver_set(rdir),
            build_shop_tools_v2.build_ball_peen_hammer(rdir),
            build_shop_tools_v2.build_locking_pliers(rdir),
            build_shop_tools_v2.build_oil_can(rdir),
            build_shop_tools_v2.build_work_light(rdir),
            build_shop_tools_v2.build_service_gloves(rdir),
            build_shop_tools_v2.build_trolley_jack(rdir),
            build_shop_tools_v2.build_upgrade_turbo_wash(rdir),
            build_shop_tools_v2.build_upgrade_speed_ratchet(rdir),
            build_shop_tools_v2.build_upgrade_cob_lamp(rdir),
            build_shop_tools_v2.build_upgrade_pro_kit(rdir),
        ],
        "architecture": [
            build_workshop_and_storefront.build_workshop_building_shell(rdir),
            build_workshop_and_storefront.build_workshop_storefront_facade(rdir),
        ],
        "ui_hardware": [
            build_ui_hardware.build_desk_terminal(rdir),
            build_ui_hardware.build_bay_kiosk_stand(rdir),
            build_ui_hardware.build_diagnostic_tablet(rdir),
            build_ui_hardware.build_main_menu_stage(rdir),
        ],
    }

    if render_out:
        out_json = os.path.join(render_out, "master_v2_manifest.json")
        with open(out_json, "w", encoding="utf-8") as f:
            json.dump(all_manifests, f, indent=2, ensure_ascii=False)
        print(f"[MANIFEST] Saved complete 20-FBX integration manifest -> {out_json}")


if __name__ == "__main__":
    run_all()
    print("ALL_20_V2_ASSETS_EXPORTED_OK")
