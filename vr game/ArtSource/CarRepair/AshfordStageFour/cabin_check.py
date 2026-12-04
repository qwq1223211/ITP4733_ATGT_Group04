"""Repeat the Unity open-door cabin camera sightlines on the editable Stage 4 meshes.

Run blender -b Ashford64-Stage4.blend --python-exit-code 1 -P cabin_check.py.
"""
from collections import Counter
from hashlib import sha256
import json
import math
from pathlib import Path
import sys
import bpy
import bmesh
from mathutils import Matrix,Vector

HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE.parent/'AshfordStageTwo'))
import lids,doors


def set_open_pose():
    for ob in bpy.context.scene.objects:
        if ob.type!='MESH':continue
        name=ob.name
        if name.startswith('Door') and name[4:6] in doors.PIVOTS and name[6:7]=='_':
            code=name[4:6];p=Vector(doors.PIVOTS[code])
            angle=(1 if code[1]=='L' else -1)*(64 if code[0]=='F' else 61)
            m=Matrix.Translation(p)@Matrix.Rotation(math.radians(angle),4,'Z')@Matrix.Translation(-p)
            ob.matrix_world=m@ob.matrix_world
        else:
            group=ob.get('stage3_group') or lids.group(name)
            if group in ('HoodMoving','BootMoving'):
                hood=group=='HoodMoving'
                ob.matrix_world=lids.pose(hood,62 if hood else 65)@ob.matrix_world
    bpy.context.view_layer.update()


def ray(start,d):
    scene=bpy.context.scene
    hit,point,_,_,obj,_=scene.ray_cast(bpy.context.evaluated_depsgraph_get(),start,d.normalized())
    return (obj.name,[round(v,4) for v in (point.x,point.z,-point.y)]) if hit else (None,None)


def footwell():
    # Pixel coordinates on the original 1440 x 900 open-cabin Unity perspective
    # plate. All eight previously exposed the bright stamped steel toe-board.
    target=Vector((-.02,.79,-.13));eye=target+Vector((-1.56,.26,-.40))
    f=(target-eye).normalized();right=Vector((0,1,0)).cross(f).normalized();up=f.cross(right)
    w,h=1440,900;fov=61
    rays=[]
    for u,v in [(72,698),(61,655),(176,583),(260,553),(315,539),(367,548),(387,552),(355,540)]:
        d=f+math.tan(math.radians(fov/2))*(right*((2*u/w-1)*w/h)+up*(1-2*v/h))
        name,p=ray(lids.xyz(eye),lids.xyz(d))
        rays.append(dict(pixel=[u,v],first=name,vehicle_m=p))
    return dict(unity_plate='open-cabin',resolution=[w,h],camera_vehicle_m=[round(float(x),4) for x in eye],target_vehicle_m=[round(float(x),4) for x in target],
                vertical_fov_deg=fov,rays=rays,
                passed=all(r['first']=='Floor_FittedFirewallInsulation' for r in rays))


def instruments():
    # Sample three distances from the centre toward alternate polygon perimeter
    # vertices. Needle/hub hits are part of the intended instrument, and are listed.
    names=['Dial_SpeedometerFace','Dial_TachometerFace','Dial_FuelTemperatureFace','Switch_IndicatorStrip']
    extra=['Radio_TuningScale','Radio_EngravedEscutcheon','Heater_ControlLegends']
    groups={}
    driver=Vector((-.17,.91,.55))+Vector((-.24,.33,-.83))
    for label,eye in [('driver_eye',driver),('close_to_cluster',(-.40,1.079,.286))]:
        readings={}
        for name in names+(extra if label=='driver_eye' else []):
            ob=bpy.data.objects[name]
            verts=[ob.matrix_world@v.co for v in ob.data.vertices]
            c=sum(verts,Vector())/len(verts)
            o=lids.xyz(eye);counts=Counter()
            for v in verts[::2]:
                for t in (.25,.60,.88):
                    hit,_=ray(o,c.lerp(v,t)-o)
                    counts[hit or 'background']+=1
            allowed={name}
            if name.startswith('Dial_'):
                stems={'Dial_FuelTemperatureFace':['Fuel','Temperature']}.get(name,[name[5:-4]])
                for stem in stems:allowed.update(['Dial_'+stem+'Needle','Dial_'+stem+'Hub'])
            if name=='Heater_ControlLegends':
                allowed.update(k for k in counts if k.startswith(('Heater_SliderTrack','Heater_SliderTab')))
            visible=sum(v for n,v in counts.items() if n in allowed)
            readings[name]=dict(visible_or_own_needle_control=visible,rays=sum(counts.values()),first_hit_counts=dict(counts))
            if name=='Switch_IndicatorStrip':
                # BRAKE/OIL/CHG/BEAM are four discrete word regions. The dark
                # lens margins extend beyond the glyphs and can meet the visor.
                words={}
                for i,word in enumerate(('BRAKE','OIL','CHG','BEAM')):
                    hits=[]
                    for u in (-.24,0,.24):
                        dx=(i-1.5+u)*.148/4
                        for dy in (-.0022,0,.0022):
                            p=c+lids.xyz((dx,dy,dy*.15))
                            hits.append(ray(o,p-o)[0])
                    words[word]=dict(visible=sum(hit==name for hit in hits),samples=len(hits))
                readings[name]['printed_word_regions']=words
        groups[label]=dict(camera_vehicle_m=[round(float(x),4) for x in eye],targets=readings)
    passed=True
    for label,row in groups.items():
        for name,r in row['targets'].items():
            minimum=.80 if label=='driver_eye' and name in names[:2] else .95
            if 'printed_word_regions' in r:
                passed=passed and all(w['visible']==w['samples'] for w in r['printed_word_regions'].values())
            else:
                passed=passed and r['visible_or_own_needle_control']>=minimum*r['rays']
    return dict(views=groups,passed=passed)


def shell_winding():
    closed=0
    reversed_shells=[]
    upholstery={}
    for ob in bpy.context.scene.objects:
        if ob.type!='MESH' or not ob.get('stage4_group'):continue
        bm=bmesh.new();bm.from_mesh(ob.data)
        if all(e.is_manifold for e in bm.edges):
            closed+=1
            volume=bm.calc_volume(signed=True)
            if volume<0:reversed_shells.append(ob.name)
            if ob.name in {p+s for p in ('SeatDriver_','SeatPassenger_','Bench_') for s in ('BackShell','Cushion')}:
                upholstery[ob.name]=round(volume,7)
        bm.free()
    return dict(closed_meshes=closed,reversed_closed_meshes=reversed_shells,
                upholstery_signed_volume_m3=upholstery,passed=not reversed_shells and len(upholstery)==6)


def main():
    source=Path(bpy.data.filepath)
    if source.name!='Ashford64-Stage4.blend':raise ValueError('Load the Stage 4 editable scene')
    set_open_pose()
    groups=Counter()
    for ob in bpy.context.scene.objects:
        if ob.type=='MESH' and ob.get('stage4_group'):
            groups[ob['stage4_group']]+=sum(len(f.vertices)-2 for f in ob.data.polygons)
    report=dict(source=source.name,source_sha256=sha256(source.read_bytes()).hexdigest(),
                cabin_triangles=dict(groups),footwell=footwell(),instruments=instruments(),shell_winding=shell_winding())
    report['passed']=report['footwell']['passed'] and report['instruments']['passed'] and report['shell_winding']['passed']
    dest=HERE.parents[2]/'Screenshots/Workshop/AshfordStageFour/Cabin-checks.json'
    dest.write_text(json.dumps(report,indent=1)+'\n',encoding='utf8')
    print('Cabin sightlines:',report['passed'],report['source_sha256'])
    if not report['passed']:raise ValueError(dest)


if __name__=='__main__':main()
