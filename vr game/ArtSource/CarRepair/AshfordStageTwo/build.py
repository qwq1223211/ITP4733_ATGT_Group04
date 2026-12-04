"""Open the locked Stage 1 source, detail its closures, save authoring layers and export the review FBX."""
from pathlib import Path
from collections import defaultdict
import sys
import json
import bpy
from mathutils import Matrix, Vector

here=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(here))
project=here.parents[2]
base=here.parent/'AshfordStageZero/Ashford64-Stage0.blend'
fbx=Path(sys.argv[sys.argv.index('--')+1]).resolve()
fbx.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(base))
def meshes():
    return [o for o in bpy.context.scene.objects if o.type=='MESH']
def triangles(o):
    return sum(len(f.vertices)-2 for f in o.data.polygons)
def datum(point):
    return [round(point.x,6),round(point.z,6),round(-point.y,6)]
def centre(o):
    return sum((o.matrix_world @ Vector(c) for c in o.bound_box),Vector())/8

for o in meshes():
    if o.name.startswith('Cut_'):
        bpy.data.objects.remove(o,do_unlink=True)
baseline=len(meshes())
baseline_tri=sum(triangles(o.evaluated_get(bpy.context.evaluated_depsgraph_get())) for o in meshes())
assert baseline==277
def locked_datums():
    groups={}
    for o in meshes():
        n=o.name
        if (n.startswith(('Body_FrontFender','Body_FrontArch','BIW_Roof_skin','Body_FrontBumper','Body_RearBumper','Body_FrontValance','Body_RearValance','Wheel'))
                or ('_C_' in n and n.startswith('BIW_')) or '_Rail_' in n or n.endswith(('_OuterSkin','FixedQuarterGlass','MovingSideGlass','DivisionChannel'))):
            groups[n]=[tuple(o.matrix_world @ v.co) for v in o.data.vertices]
    return groups
original_datums=locked_datums()
import optics, lids, doors, handle_finish
for module in (optics,lids,doors,handle_finish):
    module.build()
import trim_finish
trim_finish.prepare(project/'Assets/AshfordStageTwo/Textures')
zinc=bpy.data.materials['Door Zinc hardware']
for o in meshes():
    if o.name.startswith(('Body_GrilleHorizontal','Body_GrilleVertical')):
        o.data.materials[0]=bpy.data.materials['LampBlackHousing']
    if o.name.startswith('Wheel') and o.data.materials[0].name=='structure':
        o.data.materials[0]=zinc
    if o.name.startswith(('Hood_','Deck_','BootFixed_','BonnetFixed_','BonnetRelease_')):
        if any(word in o.name for word in ('ReceiverJaw','HousingBolt','PinGuide','LeafBolt','BoltedLeaf','LatchStriker','HingeAxis','Keeper','Release_Link')):
            o.data.materials[0]=zinc
bpy.context.view_layer.update()
new_datums=locked_datums()
if new_datums!=original_datums:raise ValueError('Locked exterior changed')

def fixed_group(n):
    if n.startswith('Wheel'):return n[:7].rstrip('_')
    if n.startswith('BIW_'):return 'BodyInWhite'
    if n.startswith('Underbody_'):
        if 'splash_tray' in n:return 'EngineUndertray'
        if 'Wheelhouse' in n or 'SplashShield' in n:return 'BodyWheelhouses'
        return 'ChassisRails'
    if n.startswith('Glass_'):
        if 'Seal' in n:return 'WindscreenGaskets'
        return n
    if 'FrontFender' in n or 'FrontArch' in n:
        return 'FrontWing'+('Left' if n.split('_')[1].endswith('L') else 'Right')
    if 'Bumper' in n or 'Valance' in n:return 'FrontBumper' if 'Front' in n else 'RearBumper'
    if 'Grille' in n:return 'Grille'
    if 'Tub' in n:return 'LuggageTub'
    if n.startswith('Body_'):return 'BodyFixedPanels'
    raise ValueError('No assembly mapping for '+n)

buckets=defaultdict(list)
sources=[]
for o in meshes():
    names=[g for m in (optics,lids,doors) if (g:=m.group(o.name))]
    if len(set(names))>1:raise ValueError((o.name,names))
    key=names[0] if names else fixed_group(o.name)
    buckets[key].append(o)
    sources.append(dict(name=o.name,group=key,centre=datum(centre(o))))
# Keep individual components editable in assembly-specific collections.
for name,items in sorted(buckets.items()):
    coll=bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(coll)
    for o in items:
        for old in list(o.users_collection):old.objects.unlink(o)
        coll.objects.link(o)
bpy.context.view_layer.update()
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(here/'Ashford64-Stage2.blend'),compress=True)

# Apply evaluated modifiers once, with no decimation. Joining retains UVs, normals and material slots.
dg=bpy.context.evaluated_depsgraph_get()
for idx,o in enumerate(meshes()):
    evaluated=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
    o.modifiers.clear()
    o.data=evaluated
    o.name='Detail_%04d'%idx
before_tri=sum(map(triangles,meshes()))
before_slots=sum(len({face.material_index for face in o.data.polygons}) for o in meshes())
after=[]
for group,parts in sorted(buckets.items()):
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts:o.hide_set(False);o.select_set(True)
    mesh=parts[0]
    bpy.context.view_layer.objects.active=mesh
    if len(parts)>1:bpy.ops.object.join()
    mesh.name=group
    if mesh.name!=group:raise ValueError((group,mesh.name))
    mesh.data.name=group
    old_materials=list(mesh.data.materials)
    face_mats=[old_materials[f.material_index] for f in mesh.data.polygons]
    materials=list(dict.fromkeys(face_mats))
    if None in materials:raise ValueError('Missing finish on '+group)
    mesh.data.materials.clear()
    for m in materials:mesh.data.materials.append(m)
    index={m:i for i,m in enumerate(materials)}
    for f,m in zip(mesh.data.polygons,face_mats):f.material_index=index[m]
    pivot=centre(mesh)
    if group in ('HoodMoving','BootMoving','HoodRelease'):
        pivot=lids.xyz({'HoodMoving':lids.HOOD_PIVOT,'BootMoving':lids.BOOT_PIVOT,'HoodRelease':lids.TAB}[group])
    elif group.startswith('Door') and group[4:6] in doors.PIVOTS:
        key,role=group[4:6],group[7:]
        if role=='Panel':pivot=Vector(doors.PIVOTS[key])
        elif role in ('WindowCrank','InsideRelease'):pivot=Vector(doors.control_datums(key)[role])
    elif group.startswith('Wheel'):
        pivot=bpy.data.objects['Ref_'+group].matrix_world.translation.copy()
    elif group=='LampFrontLReceiver':pivot=lids.xyz((-.457,.791,1.897))
    local=mesh.matrix_world.inverted() @ pivot
    mesh.data.transform(Matrix.Translation(-local))
    matrix=mesh.matrix_world.copy()
    matrix.translation=pivot
    mesh.matrix_world=matrix
    after.append(dict(name=group,pivot=datum(pivot),sourceMeshes=len(parts),triangles=triangles(mesh),materials=[m.name for m in materials]))
assert sum(item['triangles'] for item in after)==before_tri
recipes=[dict(name=m.name,rgba=list(m.diffuse_color),roughness=m.roughness,metallic=m.metallic) for m in bpy.data.materials if m.users]
report=dict(lockedMeshes=sorted(original_datums),lockedVertices=sum(len(p) for p in original_datums.values()),recipes=recipes,baselineMeshes=baseline,baselineTriangles=baseline_tri,authorMeshes=len(sources),authorTriangles=before_tri,
            authorMaterialSections=before_slots,exportMeshes=len(after),exportTriangles=before_tri,
            exportMaterialSections=sum(len(item['materials']) for item in after),groups=after,sources=sources)
(here/'assembly.json').write_text(json.dumps(report,indent=1),encoding='utf8')
bpy.ops.export_scene.fbx(filepath=str(fbx),axis_forward='-Z',axis_up='Y',add_leaf_bones=False,
    bake_anim=False,mesh_smooth_type='FACE',use_triangles=True,object_types={'MESH','EMPTY'},path_mode='STRIP')
print('STAGE TWO EXPORTED',len(sources),len(after),before_tri)
