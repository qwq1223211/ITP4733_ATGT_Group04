"""Bake near-field render geometry with Blender 4.2. Colliders and outer damage sheets stay original."""
from pathlib import Path

import bpy


PROJECT = Path(__file__).resolve().parents[3]
MODELS = PROJECT / "Assets/CarRepair/Models"
DEST = PROJECT / "Assets/CarRepair/Optimization/Geometry"
SOURCES = ["SedanShell_v2", "EngineBay", "ValveCover_Damaged",
           "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR", "VehicleLift"]


def ratio(asset, obj):
    name = obj.name
    parent = obj.parent.name if obj.parent else ""
    if name.startswith("WheelCollision") or name in {"BodyShell", "HoodPanel", "TrunkPanel",
            "Door_FL", "Door_FR", "Door_RL", "Door_RR"} or name.startswith("Tachometer"):
        return 1
    if asset.startswith("Wheel_"):
        return .41
    if asset in ("EngineBay", "ValveCover_Damaged", "VehicleLift"):
        return .40
    if name == "Shell_Liner" or name.startswith("Liner_"):
        return .32
    if parent == "Shell closeouts":
        return .23
    if name.startswith("Bonnet hinge"):
        return .22
    if parent == "Cabin":
        # The screens, needles, lettering and seat silhouettes are viewable up close.
        if name in ("Instruments", "Centre stack", "Driver seat", "Passenger seat"):
            return .52
        return .32
    if parent == "Exterior fittings":
        return .47
    return .47


def bake(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(MODELS/(name+".fbx")))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    before = after = 0
    for obj in meshes:
        count = sum(len(f.vertices)-2 for f in obj.data.polygons)
        factor = ratio(name, obj)
        before += count
        if factor >= 1 or count < 80:
            # Leave a transform node when a child's coordinate system needs it.
            # Unity keeps the unchanged render geometry from the original FBX.
            obj.data = bpy.data.meshes.new("Original geometry")
            after += count
            continue
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        if obj.data.shape_keys:
            # Edit mode propagates each collapse to every key layer; a modifier
            # would discard the salvage position at that vertex.
            bpy.ops.object.mode_set(mode="EDIT")
            bpy.ops.mesh.select_all(action="SELECT")
            bpy.ops.mesh.decimate(ratio=factor)
            bpy.ops.object.mode_set(mode="OBJECT")
        else:
            mod = obj.modifiers.new("Near surface reduction", "DECIMATE")
            mod.ratio = factor
            mod.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=mod.name)
        after += sum(len(f.vertices)-2 for f in obj.data.polygons)
    bpy.ops.export_scene.fbx(filepath=str(DEST/("Near_"+name+".fbx")), axis_forward="-Z", axis_up="Y",
                             bake_anim=False, use_mesh_modifiers=False, add_leaf_bones=False,
                             path_mode="STRIP", embed_textures=False)
    print("NEAR", name, before, after)


if __name__ == "__main__":
    DEST.mkdir(parents=True, exist_ok=True)
    for source in SOURCES:
        bake(source)
