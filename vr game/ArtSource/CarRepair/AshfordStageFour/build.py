"""Build the final editable assembly and its grouped, atlas-mapped Unity model."""
from collections import defaultdict
import hashlib
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector, Matrix

HERE=Path(__file__).resolve().parent
STAGE3=HERE.parent/'AshfordStageThree'
STAGE2=HERE.parent/'AshfordStageTwo'
PROJECT=HERE.parents[2]
sys.dont_write_bytecode=True
sys.path[:0]=[str(HERE),str(STAGE3),str(STAGE2)]
import lids
import body_finish

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def world_vertices(obj):
    return [tuple(obj.matrix_world@v.co) for v in obj.data.vertices]

def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type=='MESH']

def triangle_count(o):
    return sum(len(f.vertices)-2 for f in o.data.polygons)

def sections(o):
    return len({p.material_index for p in o.data.polygons})

def centre(o):
    return sum((o.matrix_world@Vector(v) for v in o.bound_box),Vector())/8

def vehicle(p):
    return [round(float(x),7) for x in (p.x,p.z,-p.y)]

def evaluate(parts):
    dg=bpy.context.evaluated_depsgraph_get()
    for o in parts:
        if not o.modifiers:continue
        evaluated=bpy.data.meshes.new_from_object(o.evaluated_get(dg),depsgraph=dg,preserve_all_data_layers=True)
        o.modifiers.clear()
        o.data=evaluated

def export_group(name,parts,pivot):
    bpy.ops.object.select_all(action='DESELECT')
    for o in parts:
        o.hide_set(False)
        o.hide_render=False
        o.select_set(True)
    host=parts[0]
    bpy.context.view_layer.objects.active=host
    if len(parts)>1:bpy.ops.object.join()
    host.name=host.data.name=name
    if host.name!=name:raise ValueError(('Non-unique group',name,host.name))
    old=list(host.data.materials)
    face_mats=[old[p.material_index] for p in host.data.polygons]
    used=list(dict.fromkeys(face_mats))
    host.data.materials.clear()
    for m in used:host.data.materials.append(m)
    lookup={m:i for i,m in enumerate(used)}
    for polygon,mat in zip(host.data.polygons,face_mats):
        polygon.material_index=lookup[mat]
    point=lids.xyz(pivot) if pivot is not None else centre(host)
    host.data.transform(Matrix.Translation(-(host.matrix_world.inverted()@point)))
    mat=host.matrix_world.copy()
    mat.translation=point
    host.matrix_world=mat
    return dict(name=name,pivot=vehicle(point),sourceMeshes=len(parts),triangles=triangle_count(host),
                materials=[m.name for m in used])

def main():
    base=STAGE3/'Ashford64-Stage3.blend'
    bpy.ops.wm.open_mainfile(filepath=str(base))
    baseline=json.loads((STAGE3/'assembly.json').read_text(encoding='utf8'))
    group_by_name={s['name']:s['group'] for s in baseline['sources']}
    pivots={g['name']:g['pivot'] for g in baseline['groups']}
    locked=json.loads((STAGE2/'assembly.json').read_text(encoding='utf8'))['lockedMeshes']
    wanted={name:world_vertices(bpy.data.objects[name]) for name in locked}
    import cabin,finishes
    body_finish.build()
    cabin.build()
    bpy.context.view_layer.update()
    pieces=mesh_objects()
    evaluate(pieces)
    buckets=defaultdict(list)
    sources=[]
    cabin_triangles=0
    for o in pieces:
        if o.name not in group_by_name:
            group=o['stage4_group']
            group_by_name[o.name]=group
            cabin_triangles+=triangle_count(o)
            if 'pivot_vehicle' in o:pivots[group]=list(o['pivot_vehicle'])
            coll=bpy.data.collections.get(group)
            if not coll:
                coll=bpy.data.collections.new(group)
                bpy.context.scene.collection.children.link(coll)
            for c in list(o.users_collection):
                if c!=coll:c.objects.unlink(o)
            if o.name not in coll.objects:coll.objects.link(o)
        g=group_by_name[o.name]
        buckets[g].append(o)
        sources.append(dict(name=o.name,group=g,centre=vehicle(centre(o)),triangles=triangle_count(o)))
    if not 0<cabin_triangles<=30000:raise ValueError(('Cabin budget',cabin_triangles))
    source_sections=sum(sections(o) for o in pieces)
    finishes.prepare(pieces,group_by_name)
    if any(world_vertices(bpy.data.objects[n])!=points for n,points in wanted.items()):
        raise ValueError('Locked exterior geometry changed')
    triangles=sum(triangle_count(o) for o in pieces)
    after_atlas=sum(sections(o) for o in pieces)
    if triangles>260000:raise ValueError(('Vehicle budget',triangles))
    # Both the changeable variant looms/clamps and their installed counterparts
    # remain in the source; only the installed variants are visible by default.
    for o in pieces:
        if group_by_name[o.name] in ('BatteryClampsLoose','HarnessLoose'):
            o.hide_set(True);o.hide_render=True
    for bitmap in bpy.data.images:
        if bitmap.source=='FILE' and bitmap.users>0 and not bitmap.packed_file and bitmap.filepath:
            bitmap.pack()
    bpy.context.preferences.filepaths.save_version=0
    # The previous version remains in its own directory.
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'Ashford64-Stage4.blend'),compress=True)
    for i,o in enumerate(pieces):
        o.name='Stage4ExportPart_%04d'%i
    groups=[export_group(n,parts,pivots.get(n)) for n,parts in sorted(buckets.items())]
    count=sum(len(g['materials']) for g in groups)
    mats=sorted({name for g in groups for name in g['materials']})
    if len(groups)>105 or len(mats)>15 or count>130:
        raise ValueError(('Import budget',len(groups),len(mats),count,[(g['name'],g['materials']) for g in groups if len(g['materials'])>1]))
    assert sum(g['triangles'] for g in groups)==triangles
    recipes=[dict(name=n,rgba=list(bpy.data.materials[n].diffuse_color),
                  metallic=bpy.data.materials[n].metallic,roughness=bpy.data.materials[n].roughness) for n in mats]
    report=dict(baselineSHA256=digest(base),sourceSHA256=digest(HERE/'Ashford64-Stage4.blend'),
        lockedMeshes=len(wanted),lockedVertices=sum(map(len,wanted.values())),lockedMaxDeltaMm=0,
        authorMeshes=len(pieces),authorTriangles=triangles,authorMaterialSections=source_sections,
        atlasAuthorSections=after_atlas,cabinTriangles=cabin_triangles,exportMeshes=len(groups),
        exportTriangles=triangles,exportMaterialSections=count,exportMaterials=len(mats),
        sources=sources,groups=groups,recipes=recipes)
    out=PROJECT/'Assets/AshfordStageFour/Ashford64-Stage4.fbx'
    out.parent.mkdir(exist_ok=True,parents=True)
    bpy.ops.export_scene.fbx(filepath=str(out),axis_forward='-Z',axis_up='Y',add_leaf_bones=False,
        bake_anim=False,mesh_smooth_type='FACE',use_triangles=True,object_types={'MESH','EMPTY'},path_mode='STRIP')
    report['exportSHA256']=digest(out)
    (HERE/'assembly.json').write_text(json.dumps(report,indent=1),encoding='utf8')
    print('Stage 4 meshes / triangles / sections / materials:',len(groups),triangles,count,len(mats),flush=True)

if __name__=='__main__':
    main()

