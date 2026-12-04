"""Validate the Stage 4 split geometry, independent of FBX batching and materials.

Run with Blender -b -P assembly_check.py. For cabin development, -- preview
loads Stage 3 and builds just the new pieces; output then goes only to TEMP.
"""
import hashlib
import json
import math
import struct
import sys
import tempfile
from pathlib import Path
import bpy
from mathutils import Matrix,Vector

HERE=Path(__file__).resolve().parent
THREE=HERE.parent/'AshfordStageThree'
TWO=HERE.parent/'AshfordStageTwo'
sys.dont_write_bytecode=True
sys.path[:0]=[str(HERE),str(THREE),str(TWO)]
from build import triangle_count,world_vertices
import body_finish,doors,lids
import lids_check as lc
from motion_check import Sweep,radial_bound


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def sweep(parts,cabin,degrees,transform,radius,step=.5,cap=.035):
    moving=lc.Triangles(parts)
    movement_bound=radius(moving,step)
    result=Sweep()
    for i in range(1+round(degrees/step)):
        a=i*step
        moving.update(transform(a))
        result.scan(moving,cabin,'cabin_including_steering',a,cap)
    record=result.result(movement_bound)
    record.update(range_degrees=[0,degrees],step_degrees=step,samples=round(degrees/step)+1,
                  moving_meshes=len(parts),cabin_obstacles=len(cabin),
                  nearest_sample_motion_bound_mm=round(1000*movement_bound,4))
    return record

def lane_exhaust():
    pipes={n:lc.Triangles([bpy.data.objects[n]]) for n in body_finish.PIPES}
    # The entire vehicle is checked; contacting metallic tubes and the engine
    # exhaust flange are the allowed joints. Inspect both rear panel and floor.
    excluded=set(pipes)
    excluded.update(('Exhaust_OutletElbow','Exhaust_DownpipeTwoBoltFlange','Exhaust_OutletFerrule'))
    parts=[o for o in bpy.context.scene.objects if o.type=='MESH' and o.name not in excluded]
    others=[lc.Triangles([o]) for o in parts]
    rear=[b for b in others if b.objects[0].startswith(('Body_Rear','Body_LuggageTub','BIW_Luggage','BootFixed_'))]
    checks={}
    for name,pipe in pipes.items():
        distances={}
        for key,obs,cap in [('vehicle_excluding_exhaust_joints',others,.05),
                            ('rear_valance_tub_and_panels',rear,.20)]:
            audit=Sweep()
            audit.scan(pipe,obs,key,0,cap)
            distances[key]=audit.result(0)
        checks[name]=distances
    joins=[]
    for a,b in zip(body_finish.PIPES,body_finish.PIPES[1:]):
        joins.append(dict(pair=[a,b],contacting_triangles=len(pipes[a].tree.overlap(pipes[b].tree))))
    return dict(clearances=checks,joints=joins)

def shape_hash(obj):
    h=hashlib.sha256()
    for v in obj.data.vertices:h.update(struct.pack('<3f',*(obj.matrix_world@v.co)))
    for poly in obj.data.polygons:
        h.update(struct.pack('<I',len(poly.vertices)))
        h.update(struct.pack('<'+'I'*len(poly.vertices),*poly.vertices))
    return h.digest()

def sightlines(parts):
    import service_check as previous
    static=[previous.Surface(o) for o in parts]
    assembled=[t for t in static if t.g not in ('BatteryClampsLoose','HarnessLoose')]
    off={'AirFilter','HeatShield','ShieldNut','ValveCover','Battery','BatteryRetainer','LampPlug','LampPlugLatch',
         'AirboxLid','HarnessConnected','BatteryClamps','ValveBolt1','ValveBolt2','ValveBolt3','ValveBolt4'}
    fields={'supported':previous.combined(assembled),'service_receivers_exposed':previous.combined([t for t in static if t.g not in off])}
    rows=[]
    for pose,tree in fields.items():
        for eye in [(-.98,1.49,1.88),(.98,1.49,1.88),(0,1.55,2.38)]:
            start=lids.xyz(eye)
            misses=[]
            for i in range(61):
                for j in range(57):
                    goal=lids.xyz((-.58+i*1.16/60,.45,.99+j*.86/56))
                    hit=tree.ray_cast(start,(goal-start).normalized())[0]
                    if hit is None or hit.z<.001:misses.append([i,j])
            rows.append(dict(pose=pose,eye_vehicle=eye,rays=61*57,ground_rays=len(misses),misses=misses))
    return rows

def main():
    preview='--' in sys.argv and 'preview' in sys.argv[sys.argv.index('--')+1:]
    source=HERE/'Ashford64-Stage4.blend'
    prior=THREE/'Ashford64-Stage3.blend'
    base=json.loads((TWO/'assembly.json').read_text(encoding='utf8'))
    bpy.ops.wm.open_mainfile(filepath=str(prior))
    datums={n:world_vertices(bpy.data.objects[n]) for n in base['lockedMeshes']}
    prior_shapes={o.name:shape_hash(o) for o in bpy.context.scene.objects if o.type=='MESH'}
    old_bowls={n:[v.co.copy() for v in bpy.data.objects[n].data.vertices] for n in body_finish.BOWLS}
    old_heights={n:min(p[2] for p in world_vertices(bpy.data.objects[n])) for n in body_finish.PIPES}
    if preview:
        import cabin
        body_finish.build()
        cabin.build()
    else:
        bpy.ops.wm.open_mainfile(filepath=str(source))
    bpy.context.view_layer.update()
    error=0
    for n,points in datums.items():
        latest=world_vertices(bpy.data.objects[n])
        if len(latest)!=len(points):raise ValueError(('Locked mesh vertex count',n))
        error=max(error,max((Vector(a)-Vector(b)).length for a,b in zip(points,latest)))
    shell=dict(locked_meshes=len(datums),locked_vertices=sum(map(len,datums.values())),max_delta_mm=1000*error)
    optics={}
    for n,points in old_bowls.items():
        mesh=bpy.data.objects[n].data
        old=points[:28]+points[-28:]
        new=[v.co for v in mesh.vertices[:28]]+[v.co for v in mesh.vertices[-28:]]
        optics[n]=dict(original_radial_sections=len(points)//28,final_radial_sections=len(mesh.vertices)//28,
                       aperture_and_bulb_collar_max_drift_mm=max(1000*(a-b).length for a,b in zip(old,new)),
                       smoothed_faces=sum(f.use_smooth for f in mesh.polygons))
    meshlist=[o for o in bpy.context.scene.objects if o.type=='MESH']
    cabin_parts=[o for o in meshlist if 'stage4_group' in o]
    if not cabin_parts:raise ValueError('Missing cabin')
    obstacles=[lc.Triangles([o]) for o in cabin_parts]
    result={}
    def rotation(p):
        return Matrix.Translation(p)
    for code,p in doors.PIVOTS.items():
        p=Vector(p)
        end=64 if code[0]=='F' else 61
        sign=1 if code[1]=='L' else -1
        parts=[o for o in meshlist if o.name.startswith('Door'+code+'_')]
        def travel(a):
            return rotation(p)@Matrix.Rotation(sign*math.radians(a),4,'Z')@rotation(-p)
        def bound(t,s):
            return max(math.hypot(q.x-p.x,q.y-p.y) for q in t.points)*math.radians(s/2)
        result[code]=sweep(parts,obstacles,end,travel,bound)
        print('Door',code,result[code],flush=True)
    hood_parts=[o for o in meshlist if lids.group(o.name)=='HoodMoving' or o.get('stage3_group')=='HoodMoving']
    result['hood']=sweep(hood_parts,obstacles,62,lambda a:lids.pose(True,a),
        lambda m,step:radial_bound(m,lids.HOOD_PIVOT,(1,0,0),step,lids.xyz(lids.HOOD_TRAVEL).length/math.radians(62)),
        .25,.10)
    print('Hood',result['hood'],flush=True)
    exhaust=lane_exhaust()
    exhaust['lowest_point_lift_mm']={n:round((min(p[2] for p in world_vertices(bpy.data.objects[n]))-h)*1000,3)
                                    for n,h in old_heights.items()}
    touched=sorted(n for n,sig in prior_shapes.items() if sig!=shape_hash(bpy.data.objects[n]))
    sight=sightlines(meshlist)
    report=dict(source='unsaved preview' if preview else source.name,
                source_sha256='' if preview else sha(source),stage3_sha256=sha(prior),
                exterior=shell,reflector_insert=optics,exhaust=exhaust,cabin_sweep=result,ground_sightlines=sight,
                inherited_geometry=dict(baseline_meshes=len(prior_shapes),same_positions_and_polygons=len(prior_shapes)-len(touched),changed=touched),
                cabin_sources=len(cabin_parts),cabin_triangles=sum(triangle_count(o) for o in cabin_parts),
                method='Evaluated triangles in vehicle metres. For each motion, exact vertex-face and inner edge-edge gap is searched to the stated cap. Subtract the maximum point travel between a measured pose and the nearest angular sample, plus 0.01 mm numerical margin. Only new cabin-to-door/hood pairs are in this sweep; previously documented door-jamb contacts remain outside that scope.')
    dest=Path(tempfile.gettempdir())/'s4-cabin-preview.json' if preview else HERE.parents[2]/'Screenshots/Workshop/AshfordStageFour/Assembly-checks.json'
    dest.write_text(json.dumps(report,indent=2),encoding='utf8')
    if any(row['ground_rays'] for row in sight):raise ValueError(('Open bay ground sightline',sight))
    if error or any(v['aperture_and_bulb_collar_max_drift_mm']>.001 for v in optics.values()):raise ValueError(shell)
    assert all(not value['triangle_collisions'] and min(item['continuous_lower_bound_mm'] for item in value['clearances'].values())>0 for value in result.values()),dest
    for n,v in exhaust['clearances'].items():
        if v['vehicle_excluding_exhaust_joints']['triangle_collisions']:
            raise ValueError((n,v))
    assert all(item['contacting_triangles'] for item in exhaust['joints'])
    print('Stage 4 geometry passed',dest,flush=True)

if __name__=='__main__':main()



