"""Check open-bonnet extraction lanes, service stand sight lines and pipe terminations on production geometry."""
from pathlib import Path
import math,json,sys,hashlib
from collections import defaultdict, Counter
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
here=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path[:0]=[str(here),str(here.parent/'AshfordStageTwo')]
import lids, motion
I=Matrix.Identity(4)
base=json.loads((here.parent/'AshfordStageTwo/assembly.json').read_text())
legacy={x['name']:x['group'] for x in base['sources']}
assets={}
def group(o):
    return o.get('stage3_group',legacy.get(o.name,''))
def part(o):
    return o.name
def turn(pivot,deg):
    p=lids.xyz(pivot)
    return Matrix.Translation(p)@Matrix.Rotation(math.radians(deg),4,'X')@Matrix.Translation(-p)
def open_state(o):
    g=group(o)
    if g=='HoodMoving':return lids.pose(True,62)
    if g=='HoodRelease':return Matrix.Translation(lids.xyz((0,0,.025)))
    if g=='HoodPropRod':return turn(motion.BASE,-69.3771433)
    return I
def aabb(points):
    return tuple(tuple(fn(p[i] for p in points) for i in range(3)) for fn in (min,max))
def overlap(a,b):
    return all(a[1][i]>=b[0][i] and b[1][i]>=a[0][i] for i in range(3))
class Surface:
    def __init__(self,o):
        self.name=o.name
        self.g=group(o)
        ob=o.evaluated_get(bpy.context.evaluated_depsgraph_get())
        mesh=ob.to_mesh()
        self.verts=[ob.matrix_world@v.co for v in mesh.vertices]
        mesh.calc_loop_triangles()
        self.faces=[tuple(t.vertices) for t in mesh.loop_triangles]
        ob.to_mesh_clear()
        self.pose(open_state(o))
    def pose(self,m):
        self.current=[m@p for p in self.verts]
        self.bounds=aabb(self.current)
        self.tree=BVHTree.FromPolygons(self.current,self.faces,all_triangles=True)
def combined(coll):
    vs=[]; faces=[]
    for item in coll:
        start=len(vs)
        vs.extend(item.current)
        faces.extend([tuple(start+i for i in f) for f in item.faces])
    return BVHTree.FromPolygons(vs,faces,all_triangles=True)

def check_lane(g,delta,skip,steps=48):
    groups={g,'LampPlugLatch'} if g=='LampPlug' else {g}
    candidates=[s for s in assets.values() if s.g not in skip|groups|{'HarnessConnected','BatteryClamps'}]
    movers=[s for s in assets.values() if s.g in groups]
    if not movers: raise ValueError(g)
    first={};last={};start_contacts={}
    v=lids.xyz(delta)
    for step in range(steps+1):
        t=step/steps
        mat=Matrix.Translation(t*v)
        for m in movers:
            released=I
            if m.g=='LampPlugLatch':
                axis=Vector((.093,0,-.013)).normalized()
                pivot=Vector((-.457,.803,1.897))+axis*.022
                released=motion.orbit(pivot,Vector((0,1,0)).cross(axis),8)
            m.pose(mat@released)
            for s in candidates:
                if overlap(m.bounds,s.bounds) and m.tree.overlap(s.tree):
                    key=m.name+' / '+s.name
                    if step==0:start_contacts[key]=True
                    else:
                        first.setdefault(key,round(t*v.length*1000,1))
                        last[key]=round(t*v.length*1000,1)
    for m in movers:m.pose(I)
    return dict(group=g,travel_vehicle_m=delta,steps=steps,initial_contacts=sorted(start_contacts),
                first_contact_after_departure_mm=first,last_contact_after_departure_mm=last)

def build():
    for o in bpy.context.scene.objects:
        if o.type=='MESH':
            s=Surface(o);assets[s.name]=s
    seated=[s for s in assets.values() if s.g not in ('HarnessLoose','BatteryClampsLoose')]
    removed_groups={'AirFilter','HeatShield','ShieldNut','ValveCover','Battery','BatteryRetainer','LampPlug','LampPlugLatch','AirboxLid','HarnessConnected','BatteryClamps','ValveBolt1','ValveBolt2','ValveBolt3','ValveBolt4'}
    fields={'supported':combined(seated),'core_parts_off':combined([s for s in assets.values() if s.g not in removed_groups])}
    stations=[(-.98,1.49,1.88),(.98,1.49,1.88),(0,1.55,2.38)]
    sightings=[]
    for pose,field in fields.items():
      for station in stations:
        c=lids.xyz(station)
        # Aim below the components across the visible engine aperture.
        misses=[]
        for col in range(61):
            for row in range(57):
                x=-.58+col*1.16/60
                z=.99+row*.86/56
                target=lids.xyz((x,.45,z))
                point,normal,face,dist=field.ray_cast(c,(target-c).normalized())
                if point is None or point.z<.001:misses.append([col,row])
        sightings.append(dict(pose=pose,eye_vehicle=station,rays=61*57,ground_rays=len(misses),misses=misses))
    # Nominal coordinates are compared with the actual evaluated hose and its mate.
    endpoints=[]
    pairs=[
        ('Upper radiator end',(-.290,.713,1.829),'Coolant_UpperMouldedHose','Coolant_UpperHoseUnion'),
        ('Upper thermostat end',(-.195,.713,1.595),'Coolant_UpperMouldedHose','Coolant_ThermostatHousing'),
        ('Lower radiator end',(.286,.354,1.830),'Coolant_LowerMouldedHose','Coolant_LowerHoseUnion'),
        ('Lower water pump end',(.173,.462,1.636),'Coolant_LowerMouldedHose','Coolant_PumpInlet'),
        ('Expansion tank radiator barb',(.315,.750,1.850),'RecoveryTank_OverflowHose','Radiator_Overflow'),
        ('Expansion tank inlet',(.402,.721,1.776),'RecoveryTank_OverflowHose','RecoveryTank_BarbedInlet'),
        ('Battery to starter',(.244,.497,1.297),'Battery_StarterCable','Starter_PositiveStud'),
        ('Battery to engine earth',(.213,.584,1.375),'Battery_EngineEarth','Engine_EarthLugSeat'),
    ]
    for label,pos,an,bn in pairs:
        a=[s for s in assets.values() if s.name.startswith(an)]
        b=[s for s in assets.values() if s.name.startswith(bn)]
        point=lids.xyz(pos)
        def closest(items):
            if not items:return None
            return min((round(s.tree.find_nearest(point)[3]*1000,3),s.name) for s in items)
        endpoints.append(dict(label=label,centre_vehicle_m=pos,hose_distance_mm_and_mesh=closest(a),mate_distance_mm_and_mesh=closest(b)))
    mating=[
        ('Apron-mounted headlamp conduit','LampHarness_MainConduit','LampHarness_ClipSleeve'),
        ('Headlamp conduit through firewall','LampHarness_MainConduit','LampHarness_BulkheadGrommet'),
        ('Headlamp loom/Y, connected','LampHarness_StrappedY','LampHarness_MainConduit'),
        ('Headlamp loom/Y, detached','LampHarness_StrappedY.001','LampHarness_MainConduit'),
        ('Battery tray supports','BatteryTray_Outrigger','Underbody_FrontRLongitudinal'),
        ('Brake servo flange to firewall','BrakeServo_RearShell','BIW_Cowl_toe_board'),
        ('Booster vacuum hose to manifold','BrakeServo_VacuumLine','BrakeServo_ManifoldVacuumBarb'),
        ('Booster vacuum hose to valve','BrakeServo_VacuumLine','BrakeServo_CheckValve'),
        ('Exhaust continuation','Exhaust_Downpipe','Exhaust_OutletFerrule'),
        ('Radiator return to tank','RecoveryTank_OverflowHose','RecoveryTank_BarbedInlet'),
        ('Radiator return to filler','RecoveryTank_OverflowHose','Radiator_OverflowBarb'),
        ('Starter positive lead','Battery_StarterCable','Starter_PositiveStud'),
        ('Engine earth lead','Battery_EngineEarth','Engine_EarthLugSeat'),
    ]
    connections=[]
    for label,one,two in mating:
        a,b=assets[one],assets[two]
        distances=[b.tree.find_nearest(p)[3] for p in a.current]+[a.tree.find_nearest(p)[3] for p in b.current]
        intersections=len(a.tree.overlap(b.tree))
        connections.append(dict(connection=label,source=[one,two],triangle_contacts=intersections,
            vertex_surface_sample_mm=round(min(distances)*1000,3)))
    exclusions=[]
    for one,two in [('Battery_EngineEarth','Battery_StarterCable'),('Exhaust_Downpipe','Underbody_Formed_engine_splash_tray'),
                    ('Exhaust_Downpipe','SplashTray_PipeHeatCollar'),('LampHarness_MainConduit','BIW_Inner_apron_-1'),
                    ('BrakeServo_VacuumLine','Ignition_Distributor'),('BrakeServo_VacuumLine','BrakeMaster_SteelPipe')]:
        exclusions.append(dict(pair=[one,two],triangle_contacts=len(assets[one].tree.overlap(assets[two].tree))))
    # The lock housing, fixed hinge guides and 25 mm sliding catch must remain
    # clear at every stage, including both alternate harness shapes. Mounts
    # belonging to the moving hood are audited in motion_check instead.
    added=[t for t in assets.values() if t.name not in legacy and t.g!='HoodMoving']
    latch_checks={}
    for label,selected,offsets in [
          ('fixed lock 14 and fixed hinge guides',[t for t in assets.values() if t.g=='HoodFixed'],[0]),
          ('sliding safety release',[t for t in assets.values() if t.g=='HoodRelease'],range(26))]:
        contacts=[]
        for offset in offsets:
            for member in selected:
                member.pose(Matrix.Translation(lids.xyz((0,0,offset/1000))))
                for other in added:
                    if overlap(member.bounds,other.bounds) and member.tree.overlap(other.tree):
                        contacts.append([offset,member.name,other.name])
        latch_checks[label]=dict(poses=len(offsets),static_inherited_components=len(selected),
            new_meshes=len(added),contacts=contacts)
    # Components start seated. The opened lid and parks are prerequisites for lifting an element.
    opened={'AirboxLid':((-.420,.716,1.189),-105),'AirboxClipLeft':((-.324,.700,1.398),65),'AirboxClipRight':((-.516,.700,1.398),65)}
    for s in assets.values():
        if s.g in opened:s.pose(turn(*opened[s.g]))
    boltgroups={f'ValveBolt{i}' for i in range(1,5)}
    results=[]
    for g,d,skip in [
        ('Battery',(0,.34,0),{'BatteryRetainer'}),('HeatShield',(0,.17,0),{'ShieldNut'}),
        ('AirFilter',(0,.19,.014),set()),('ValveCover',(0,.23,.035),boltgroups),
        ('RadiatorCap',(0,.05,0),set()),
        ('LampPlug',(.093,0,-.013),{'HarnessLoose','HarnessConnected'})]:
        results.append(check_lane(g,d,skip))
    # Rigid plug tip must not collide with the existing brass blades while withdrawing.
    data=dict(source=Path(bpy.data.filepath).name,source_sha256=hashlib.sha256(Path(bpy.data.filepath).read_bytes()).hexdigest(),method='Evaluated triangles, hood propped and catches released. Removal travels use 48 equal steps; intended seat, pins and contacts are listed. Ground sightlines are ray samples in the defined service aperture.',
          fixed_latch_checks=latch_checks,sightlines=sightings,endpoints=endpoints,mating_surfaces=connections,unrelated_route_pairs=exclusions,extraction=results)
    # Compare actual evaluated positions to the signed-off editable source.
    # Loading the baseline into this batch process does not save or change it.
    source_count=len(assets)
    bpy.ops.wm.open_mainfile(filepath=str(here.parent/'AshfordStageTwo/Ashford64-Stage2.blend'))
    same=0;changed=[];checked_vertices=0;locked_vertices=0;max_locked=0.0
    for obj in bpy.context.scene.objects:
        if obj.type!='MESH':continue
        previous=Surface(obj)
        now=assets[obj.name]
        if len(previous.verts)!=len(now.verts) or previous.faces!=now.faces:
            changed.append(obj.name)
            continue
        largest=max((a-b).length for a,b in zip(previous.verts,now.verts))
        if obj.name in base['lockedMeshes']:
            locked_vertices+=len(now.verts)
            max_locked=max(max_locked,largest)
        if largest>1e-7:changed.append(obj.name)
        else:
            same+=1;checked_vertices+=len(now.verts)
    data['stage2_source_comparison']=dict(baseline_meshes=len(legacy),same_meshes=same,
        unchanged_vertex_count=checked_vertices,changed_meshes=sorted(changed),
        locked_mesh_count=len(base['lockedMeshes']),locked_vertices=locked_vertices,locked_max_error_mm=max_locked*1000,
        stage3_source_meshes=source_count)
    dest=here.parents[2]/'Screenshots/Workshop/AshfordStageThree/Service-checks.json'
    dest.write_text(json.dumps(data,indent=1),encoding='utf8')
    for r in results:
        print(r['group'],len(r['initial_contacts']),r['last_contact_after_departure_mm'])
    print(sightings)
if __name__=='__main__':build()


