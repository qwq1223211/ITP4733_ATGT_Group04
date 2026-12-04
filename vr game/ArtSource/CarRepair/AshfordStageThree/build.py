"""Derive the Stage 3 split authoring scene and batched Unity FBX from the signed-off Stage 2."""
from collections import defaultdict
from pathlib import Path
import json
import sys
import bpy
from mathutils import Vector, Matrix

HERE=Path(__file__).resolve().parent
TWO=HERE.parent/'AshfordStageTwo'
PROJECT=HERE.parents[2]
sys.dont_write_bytecode=True
sys.path[:0]=[str(HERE),str(TWO)]
import lids, doors

def reduce_seals():
    # Retain every station on the registered flange, including the rear dogleg.
    # Change only the sides per tubular section, from 14/10 to 7/5.
    for door in doors.DOORS:
        side=-1 if door.endswith('L') else 1
        opening='Front' if door.startswith('F') else 'Rear'
        flange=bpy.data.objects[f'BIW_{opening}_opening_flange_{side}']
        pts=[flange.matrix_world@v.co for v in flange.data.vertices]
        for part,r,steps,offset in [('CompressionBulb',.0075,7,-.004),('PinchweldFoot',.0049,5,.002)]:
            name=f'Body_Door{door}_Seal__{part}'
            original=bpy.data.objects[name]
            new=doors._tube('NewReducedSeal',[p+Vector((side*offset,0,0)) for p in pts[4::8]],r,doors.RUBBER,True,steps)
            original.data=new.data
            bpy.data.objects.remove(new,do_unlink=True)

def group_for(original):
    if original.startswith('Body_Door'):
        return 'BodyInWhite'
    if original.startswith('Door') and original[7:] in ('Armrest','Card','Latch','Mirror'):
        return original[:6]+'_Panel'
    return original

def triang(obj):
    return sum(len(p.vertices)-2 for p in obj.data.polygons)

def used_sections(obj):
    return len({p.material_index for p in obj.data.polygons})

def vehicle(p):
    return [round(float(x),7) for x in (p.x,p.z,-p.y)]

def centre(obj):
    return sum((obj.matrix_world@Vector(p) for p in obj.bound_box),Vector())/8

def main():
    bpy.ops.wm.open_mainfile(filepath=str(TWO/'Ashford64-Stage2.blend'))
    base=json.loads((TWO/'assembly.json').read_text(encoding='utf8'))
    original={s['name']:s['group'] for s in base['sources']}
    original_pivots={s['name']:s['pivot'] for s in base['groups']}
    reduce_seals()
    import ancillaries, powertrain, motion
    for module in (ancillaries,powertrain,motion):
        module.build()
    bpy.context.view_layer.update()
    groups=defaultdict(list)
    src=[]
    pivots={}
    all_meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
    for o in all_meshes:
        if o.name in original:
            g=group_for(original[o.name])
        else:
            g=o['stage3_group']
            if g in ('HoodPropFixed','Wiper16Fixed','WiperCompanionFixed'):g='BayFixed'
        groups[g].append(o)
        src.append(dict(name=o.name,group=g,centre=vehicle(centre(o))))
        if 'pivot_vehicle' in o and g!='BayFixed':
            pv=list(o['pivot_vehicle'])
            if g in pivots and max(abs(a-b) for a,b in zip(pv,pivots[g]))>.00001: raise ValueError((g,pv,pivots[g]))
            pivots[g]=pv
    # A rebuilt .blend opens on the assembled car. Preserve alternatives as
    # their own editable collections, with the same persistent names as in Unity.
    for group,parts in groups.items():
        coll=bpy.data.collections.get(group) or bpy.data.collections.new(group)
        if not coll.users: bpy.context.scene.collection.children.link(coll)
        for o in parts:
            for old in list(o.users_collection):
                if old!=coll:old.objects.unlink(o)
            if o.name not in coll.objects:coll.objects.link(o)
    for coll in list(bpy.data.collections):
        if not coll.objects and not coll.children: bpy.data.collections.remove(coll)
    bpy.context.view_layer.update()
    bpy.context.preferences.filepaths.save_version=0
    alts=[o for o in all_meshes if o.get('stage3_group') in ('HarnessLoose','BatteryClampsLoose')]
    for o in alts:o.hide_set(True);o.hide_render=True
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Ashford64-Stage3.blend'),compress=True)
    for o in alts:o.hide_set(False);o.hide_render=False
    dg=bpy.context.evaluated_depsgraph_get()
    tray_delta=0
    original_tray_triangles=528
    added=0
    seals=0
    for i,o in enumerate(all_meshes):
        mesh=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
        o.modifiers.clear()
        o.data=mesh
        if o.name=='Underbody_Formed_engine_splash_tray':tray_delta=triang(o)-original_tray_triangles
        if o.name not in original: added+=triang(o)
        elif '_Seal__' in o.name: seals+=triang(o)
        o.name='Stage3_Detail_%04d'%i
    before=sum(triang(o) for o in all_meshes)
    sections=sum(used_sections(o) for o in all_meshes)
    if added>50000 or seals!=5280:raise ValueError(('Budget or seal topology',added,seals))
    if before!=base['exportTriangles']-5280+tray_delta+added:raise ValueError(('Stage 2 drift',before,added))
    after=[]
    for group,parts in sorted(groups.items()):
        bpy.ops.object.select_all(action='DESELECT')
        obj=parts[0]
        for o in parts:o.hide_set(False);o.select_set(True)
        bpy.context.view_layer.objects.active=obj
        if len(parts)>1:bpy.ops.object.join()
        obj.name=obj.data.name=group
        slots=list(obj.data.materials)
        assignments=[slots[p.material_index] for p in obj.data.polygons]
        mats=list(dict.fromkeys(assignments))
        obj.data.materials.clear()
        for m in mats:obj.data.materials.append(m)
        indices={m:i for i,m in enumerate(mats)}
        for poly,mat in zip(obj.data.polygons,assignments):poly.material_index=indices[mat]
        pv=pivots.get(group,original_pivots.get(group))
        pivot=lids.xyz(pv) if pv is not None else centre(obj)
        local=obj.matrix_world.inverted()@pivot
        obj.data.transform(Matrix.Translation(-local))
        world=obj.matrix_world.copy()
        world.translation=pivot
        obj.matrix_world=world
        after.append(dict(name=group,pivot=vehicle(pivot),sourceMeshes=len(parts),triangles=triang(obj),materials=[m.name for m in mats]))
    assert sum(item['triangles'] for item in after)==before
    recipes=[dict(name=m.name,rgba=list(m.diffuse_color),roughness=m.roughness,metallic=m.metallic) for m in bpy.data.materials if m.users]
    report=dict(authorMeshes=len(src),authorTriangles=before,authorMaterialSections=sections,
        exportMeshes=len(after),exportTriangles=before,exportMaterialSections=sum(len(it['materials']) for it in after),
        newTrianglesIncludingAlternatePoses=added,doorSealTriangles=seals,splashTrayTriangleChange=tray_delta,groups=after,sources=src,recipes=recipes)
    (HERE/'assembly.json').write_text(json.dumps(report,indent=1),encoding='utf8')
    path=PROJECT/'Assets/AshfordStageThree/Ashford64-Stage3.fbx'
    path.parent.mkdir(parents=True,exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=str(path),axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,
                             mesh_smooth_type='FACE',use_triangles=True,object_types={'MESH','EMPTY'},path_mode='STRIP')
    print('Stage 3 author / FBX / new triangles:',len(src),len(after),added)
if __name__=='__main__':
    main()


