"""Build the v2 editable assembly and the shell-only FBX. Run with Blender 4.2 in background."""
from pathlib import Path
import sys

import bpy
from mathutils import Vector

source = Path(__file__).resolve().parent
project = source.parents[2]
sys.path.insert(0, str(source))
from sedan_v2_body import build_body
from sedan_v2_canopy import build_canopy
from sedan_v2_liner import build_liner
from sedan_v2_closeouts import build_closeouts
from sedan_v2_hinges import build_hinges


def coated_uvs(parts):
    """Unwrap the new painted panels without disturbing dashboard or rim artwork."""
    for part in parts:
        if part.type != "MESH" or part.data.uv_layers:
            continue
        if not any(m and m.name.split(".")[0] == "SedanExterior" for m in part.data.materials):
            continue
        bpy.ops.object.select_all(action="DESELECT")
        part.select_set(True)
        bpy.context.view_layer.objects.active = part
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(island_margin=.012)
        bpy.ops.object.mode_set(mode="OBJECT")


def main():
    bpy.ops.wm.open_mainfile(filepath=str(source/"ServiceSedan.blend"))
    root = bpy.data.objects["Sedan"]
    cabin = bpy.data.objects["Cabin"]
    old_exterior = bpy.data.materials.get("SedanExterior")
    if old_exterior:
        old_exterior.name = "Wheel alloy atlas"
    keep = {root, cabin, *cabin.children_recursive}
    engine_mount = bpy.data.objects["Mount_EngineBay"]
    keep.update([engine_mount, *engine_mount.children_recursive])
    engine_mount.location.z -= .035
    wheels = []
    for tag in ("FL","FR","RL","RR"):
        wheel_mount = bpy.data.objects["Mount_Wheel_"+tag]
        wheel = bpy.data.objects["Wheel_"+tag]
        brake = bpy.data.objects["Brake_"+tag]
        jack = bpy.data.objects["JackingPoint_"+tag]
        axle = Vector((.785 if tag.endswith("L") else -.785,
                       -1.419 if tag.startswith("F") else 1.401, .372))
        translation = axle - wheel_mount.location
        wheel_mount.location = axle
        brake.location += translation
        # The fixed four lift saddle locations are independent of the widened track.
        jack.location -= translation
        wheels.append(wheel)
        keep.update([wheel_mount, *wheel_mount.children_recursive, brake, *brake.children_recursive])
    for obj in list(bpy.data.objects):
        if obj not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    build_body(root)
    build_canopy(root)
    bpy.context.view_layer.update()
    build_liner(root)
    build_closeouts(root)
    build_hinges(root)
    bpy.context.view_layer.update()
    # Unity nests the existing interactive wheel/engine prefabs at these exported mounts.
    excluded = set(engine_mount.children_recursive)
    for wheel in wheels:
        excluded.update([wheel,*wheel.children_recursive])
    export = [o for o in [root,*root.children_recursive] if o not in excluded]
    coated_uvs(export)
    # Match the Unity finish in the editable Blender file. Keep the 4K normal on disk,
    # shared by the two applications, and avoid embedding it again in the FBX.
    paint = bpy.data.materials["SedanExterior"]
    rgb = tuple(((c+.055)/1.055)**2.4 for c in (.09,.13,.26))
    paint.diffuse_color = (*rgb,1)
    paint.use_nodes = True
    bsdf = paint.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb,1)
    bsdf.inputs["Metallic"].default_value = .30
    bsdf.inputs["Roughness"].default_value = .30
    bpy.ops.object.select_all(action="DESELECT")
    for obj in export:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=str(project/"Assets/CarRepair/Models/SedanShell_v2.fbx"),
                             use_selection=True,axis_forward="-Z",axis_up="Y",bake_anim=False,
                             use_mesh_modifiers=False,add_leaf_bones=False)
    texture = paint.node_tree.nodes.new("ShaderNodeTexImage")
    texture.image = bpy.data.images.load(str(project/"Assets/CarRepair/Textures/Sedan/SedanV2_Clearcoat.png"))
    texture.image.colorspace_settings.name = "Non-Color"
    micro = paint.node_tree.nodes.new("ShaderNodeNormalMap")
    micro.inputs["Strength"].default_value = .10
    paint.node_tree.links.new(texture.outputs["Color"],micro.inputs["Color"])
    paint.node_tree.links.new(micro.outputs["Normal"],bsdf.inputs["Normal"])
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.file.make_paths_relative()
    bpy.ops.wm.save_as_mainfile(filepath=str(source/"ServiceSedan_v2.blend"),compress=True)
    print("V2 exported", len(export), "shell objects")


if __name__ == "__main__":
    main()
