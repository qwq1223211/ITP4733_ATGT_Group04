"""Prepare the approved sedan shell for a front-facing service bay, in metres."""
from pathlib import Path
from mathutils import Vector
import math
import json
import struct
import bpy
import bmesh
import numpy as np

source = Path(__file__).resolve().parent
import sys
sys.path.insert(0, str(source))
from sedan_wheels import split_wheels, add_axles
from sedan_cabin import glaze, build_cabin
from sedan_panels import prepare_front_surface, apply_front_normals, add_hood_return
from sedan_exterior import refit_shell, add_door_mirrors

project = source.parents[2]
models = project / "Assets/CarRepair/Models"
textures = project / "Assets/CarRepair/Textures/Sedan"
textures.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.import_scene.gltf(filepath=str(source/"BodySource.glb"))
body=next(o for o in bpy.context.scene.objects if o.type=="MESH")
body.name="BodyShell"
coords=[(body.matrix_world@v.co).copy() for v in body.data.vertices]
low=[min(pt[i] for pt in coords) for i in range(3)]
high=[max(pt[i] for pt in coords) for i in range(3)]
for vert,pt in zip(body.data.vertices,coords):
    # The car nose points toward the negative source X axis.
    vert.co=(-(pt.y-(low[1]+high[1])/2)*1.8/(high[1]-low[1]),
             (pt.x-(low[0]+high[0])/2)*4.4/(high[0]-low[0]),
             (pt.z-low[2])*1.5/(high[2]-low[2]))
body.matrix_world.identity()
body.data.update()
front_surface = prepare_front_surface(body.data)
# Cut the top skin along a tapered bonnet perimeter; retain source UVs across the cut.
bm=bmesh.new()
bm.from_mesh(body.data)
front,back=-1.94,-.89
slope=(.64-.52)/(back-front)
def width(y):
    return .52+slope*(y-front)
planes=[((0,front,0),(0,1,0)),((0,back,0),(0,1,0)),
        ((width(0),0,0),(1,-slope,0)),((-width(0),0,0),(-1,-slope,0))]
for point,normal in planes:
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),
                           plane_co=point,plane_no=normal,dist=.00001)
bm.normal_update()
for face in bm.faces:
    q=face.calc_center_median()
    face.select_set(front-.00001<=q.y<=back+.00001 and abs(q.x)<=width(q.y)+.00001
                    and q.z>.77+.12*(q.y-front)/(back-front))
if sum(f.select for f in bm.faces)<50:
    raise ValueError("Insufficient top skin inside the hood cut")
bm.to_mesh(body.data)
bm.free()
bpy.context.view_layer.objects.active=body
body.select_set(True)
bpy.ops.object.mode_set(mode="EDIT")
bpy.ops.mesh.select_mode(type="FACE")
bpy.ops.mesh.separate(type="SELECTED")
bpy.ops.object.mode_set(mode="OBJECT")
hood=next(o for o in bpy.context.scene.objects if o.type=="MESH" and o!=body)
hood.name="HoodPanel"
bm=bmesh.new()
bm.from_mesh(hood.data)
bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.00008)
remaining=set(bm.verts)
groups=[]
while remaining:
    seed=remaining.pop()
    stack=[seed]
    component=[seed]
    while stack:
        v=stack.pop()
        for edge in v.link_edges:
            other=edge.other_vert(v)
            if other in remaining:
                remaining.remove(other)
                stack.append(other)
                component.append(other)
    groups.append(component)
if len(groups)>1:
    largest=max(groups,key=len)
    bmesh.ops.delete(bm,geom=[v for group in groups if group is not largest for v in group],context="VERTS")
bm.to_mesh(hood.data)
bm.free()
rear=[v.co.z for v in hood.data.vertices if v.co.y>back-.045]
pivot=Vector((0,back,max(rear)))
for vert in hood.data.vertices:
    # Leave a narrow, even shut line around the moving panel.
    vert.co.x *= .998
    vert.co.y = (vert.co.y - (front+back)/2) * .998 + (front+back)/2
    vert.co-=pivot
hood.location=pivot
add_hood_return(hood.data)

wheels = split_wheels(body)
glaze(body)
refit_shell(body)

for obj in [body,hood]:
    apply_front_normals(obj, obj.location, front_surface)
    obj.shape_key_add(name="Basis")
    damage=obj.shape_key_add(name="SalvageDamage")
    for vert in damage.data:
        q=vert.co+obj.location
        # A folded left front corner and a shallow diagonal buckle in the bonnet.
        dent=math.exp(-((q.x+.55)/.46)**2-((q.y+1.82)/.53)**2)
        vert.co.y+=.28*dent
        vert.co.x+=.14*dent
        vert.co.z-=.15*dent
        if obj==hood:
            vert.co.z+=.055*math.sin(8*q.x+4*q.y)*math.exp(-((q.y+1.57)/.63)**2)
# The original shell supplies the geometry and UVs used by both finishes.
# Resolve the retexture by glTF material slot because the image order differs.
def read_retexture(path):
    if not path.is_file():
        return {}
    glb = path.read_bytes()
    json_length = struct.unpack_from("<I", glb, 12)[0]
    document = json.loads(glb[20:20 + json_length])
    binary = memoryview(glb)[28 + json_length:]
    material = document["materials"][0]
    pbr = material["pbrMetallicRoughness"]
    slots = {"Sedan_Normal": material["normalTexture"],
             "Sedan_BaseColor": pbr["baseColorTexture"],
             "Sedan_MetallicRoughness": pbr["metallicRoughnessTexture"]}
    images = {}
    for name, slot in slots.items():
        image_index = document["textures"][slot["index"]]["source"]
        image = document["images"][image_index]
        view = document["bufferViews"][image["bufferView"]]
        start = view.get("byteOffset", 0)
        images[name] = bytes(binary[start:start + view["byteLength"]])
    return images

retexture = read_retexture(source / "Retextured4K.glb")
for mat in [body.data.materials[0]]:
    mat.name="SedanExterior"
    for node in mat.node_tree.nodes:
        if node.type!="TEX_IMAGE" or not node.image: continue
        img=node.image
        if not img.packed_file: continue
        if img.colorspace_settings.name=="sRGB": name="Sedan_BaseColor"
        elif any(l.to_node.type=="NORMAL_MAP" for l in node.outputs["Color"].links): name="Sedan_Normal"
        else: name="Sedan_MetallicRoughness"
        data=retexture.get(name) or img.packed_file.data
        suffix=".jpg" if data.startswith(bytes([255,216])) else ".png"
        dest=textures/(name+suffix)
        dest.write_bytes(data)
        if name in retexture:
            color_space = img.colorspace_settings.name
            img = bpy.data.images.load(str(dest), check_existing=False)
            img.colorspace_settings.name = color_space
            img.pack()
            node.image = img
        img.filepath=str(dest)
        if name=="Sedan_MetallicRoughness":
            pix=np.empty(len(img.pixels),dtype=np.float32)
            img.pixels.foreach_get(pix)
            pix=pix.reshape(-1,4)
            smoothness=1-pix[:,1].copy()
            metallic=pix[:,2].copy()
            pix[:,:3]=metallic[:,None]
            pix[:,3]=smoothness
            mask=bpy.data.images.new("Metallic Smoothness",width=img.size[0],height=img.size[1],alpha=True)
            mask.colorspace_settings.name="Non-Color"
            mask.alpha_mode="CHANNEL_PACKED"
            mask.pixels.foreach_set(pix.reshape(-1))
            mask.filepath_raw=str(textures/"Sedan_MetalSmooth.png")
            mask.file_format="PNG"
            mask.save()
root=bpy.data.objects.new("Sedan",None)
bpy.context.collection.objects.link(root)
hinge=bpy.data.objects.new("HoodHinge",None)
bpy.context.collection.objects.link(hinge)
hinge.parent=root
hinge.location=pivot
body.parent=root
hood.parent=hinge
hood.location=(0,0,0)
mount=bpy.data.objects.new("Mount_EngineBay",None)
bpy.context.collection.objects.link(mount)
mount.parent=root
mount.location=(0,(front+back)/2,.38)
build_cabin(root)
add_door_mirrors(root)
wheel_mounts = list(add_axles(root, wheels))
def export_selected(path, objects):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, axis_forward="-Z",
                             axis_up="Y", bake_anim=False, use_mesh_modifiers=False,
                             add_leaf_bones=False)
export_selected(models / "SedanShell.fbx", [root, *root.children_recursive])
for wheel, wheel_mount in wheel_mounts:
    # A low-sided convex tyre volume lets a loose wheel rest on the shop floor.
    extent = wheel.dimensions.copy()
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=extent.y / 2, depth=extent.x,
                                        rotation=(0, math.pi / 2, 0))
    collider = bpy.context.object
    collider.name = "WheelCollision_" + wheel.name[-2:]
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    collider.parent = wheel
    collider.display_type = "WIRE"
    collider.hide_render = True
    export_selected(models / (wheel.name + ".fbx"), [wheel, collider])
    wheel.parent = wheel_mount
    wheel.location = (0, 0, 0)
# Editable full assembly. EngineBay.fbx remains a separate nested asset in Unity.
with bpy.data.libraries.load(str(source.parent/"Powertrain/EngineBay.blend"),link=False) as (src,dst):
    dst.objects=list(src.objects)
for o in dst.objects:
    if o: bpy.context.collection.objects.link(o)
engine=bpy.data.objects["EngineBay"]
engine.parent=mount
engine.location=(0,0,0)
bpy.ops.wm.save_as_mainfile(filepath=str(source/"ServiceSedan.blend"))
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_as_mainfile(filepath=str(source/"ServiceSedan.blend"))
print("SHELL_READY",len(body.data.polygons),len(hood.data.polygons),"hood hinge",tuple(pivot))

