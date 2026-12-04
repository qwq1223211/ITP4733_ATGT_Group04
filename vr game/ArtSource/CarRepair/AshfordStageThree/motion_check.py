"""Blender audit of the saved Stage 3 meshes; python motion_check.py -- <report.json>."""
import hashlib
import json
import math
from collections import defaultdict
from pathlib import Path
import sys
import bpy
from mathutils import Matrix, Vector
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path[:0]=[str(HERE),str(HERE.parent/'AshfordStageTwo')]
import lids
import lids_check as lc
import motion

STEP=.25


def xyz(p): return [round(float(q),7) for q in p]
def coords(p): return xyz(motion.vehicle(p))
def gap(a,b,cap): return lc.separation(a,b,cap)
def objects(group): return [o for o in bpy.context.scene.objects if o.type=='MESH' and o.get('stage3_group')==group]


class Sweep:
    """All eligible surfaces are tested, independent of their assembly name."""
    def __init__(self):
        self.hits=defaultdict(list)
        self.minima={}

    def scan(self,moving,fixed,category,angle,cap=.05):
        record=self.minima.setdefault(category,dict(metres=cap,angle=None,obstacle=None))
        cap=record['metres']
        for part in fixed:
            if not lc.near_bounds(moving.lo,moving.hi,part.lo,part.hi,cap):continue
            hits=moving.tree.overlap(part.tree)
            if hits:
                self.hits[part.objects[0]].append(round(angle,5))
                dist=0.
            else:
                dist=gap(moving,part,cap)
            if dist<cap:
                cap=dist
                record.update(metres=dist,angle=round(angle,6),obstacle=part.objects[0])

    def result(self,bound):
        return dict(clearances={key:dict(sample_minimum_or_cap_mm=round(row['metres']*1000,4),
             capped=row['angle'] is None,angle=row['angle'],part=row['obstacle'],
             continuous_lower_bound_mm=math.floor((row['metres']-bound-.00001)*1e6)/1000)
             for key,row in self.minima.items()},triangle_collisions={k:[min(v),max(v)] for k,v in self.hits.items()})


def radial_bound(data,pivot,axis,step,translation=0):
    p=lids.xyz(pivot)
    a=lids.xyz(axis).normalized()
    r=max((v-p).cross(a).length for v in data.points)
    return (r+translation)*math.radians(step/2)


def certify_orbit(moving,pivot,axis,degrees,parts):
    """Bound every point between poses, refining only pairs whose gap is small."""
    p=lids.xyz(pivot)
    a=lids.xyz(axis).normalized()
    def radius(item):return max((v-p).cross(a).length for v in item.world)
    moving.update(lc.IDENTITY)
    radius_m=radius(moving)
    # Either participant can be regarded as stationary in its own frame. Taking
    # the smaller of the two maximum radii keeps the tiny spindle fits tractable.
    obstacles=[(part,min(radius_m,radius(part))) for part in parts]
    count=math.ceil(degrees/STEP)
    visited=0
    tightest=1.
    min_width=degrees/count
    worst=None
    def visit(lo,hi,items):
        nonlocal visited,tightest,min_width,worst
        visited+=1
        mid=(lo+hi)/2
        moving.update(motion.orbit(pivot,axis,mid))
        half=math.radians((hi-lo)/2)
        uncertain=[]
        for part,r in items:
            bound=r*half+.000010
            limit=bound+.00010
            if not lc.near_bounds(moving.lo,moving.hi,part.lo,part.hi,limit): continue
            if moving.tree.overlap(part.tree): raise AssertionError(('triangles overlap',mid,part.objects))
            clearance=gap(moving,part,limit)
            if clearance>bound+.000001:
                lower=clearance-bound
                if lower<tightest:
                    tightest=lower
                    worst=(lo,hi,part.objects[0])
            else: uncertain.append((part,r))
        if uncertain:
            if hi-lo < .00002: raise AssertionError(('interval unresolved',lo,hi,uncertain[0][0].objects))
            min_width=min(min_width,(hi-lo)/2)
            visit(lo,mid,uncertain);visit(mid,hi,uncertain)
    for j in range(count):
        visit(j*degrees/count,(j+1)*degrees/count,obstacles)
    return dict(intervals_tested=visited,smallest_interval_degrees=round(min_width,7),
                continuous_lower_bound_mm=math.floor(min(.00010,tightest)*1e6)/1000,
                distance_search_margin_mm=.100,worst_interval_and_part=worst)

def swept_wiper_hull(moving,pivot,axis,degrees):
    """Arc/chord sagitta encloses all intermediate curved vertex trajectories."""
    import bmesh
    count=math.ceil(degrees/4)
    bm=bmesh.new()
    for j in range(count+1):
        transform=motion.orbit(pivot,axis,j*degrees/count)
        for v in moving.points:bm.verts.new(transform@v)
    samples=[v.co.copy() for v in bm.verts]
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.0000003)
    bmesh.ops.convex_hull(bm,input=bm.verts[:],use_existing_faces=False)
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
    assert all(e.is_manifold for e in bm.edges) and bm.calc_volume(signed=True)>0
    mesh=bpy.data.meshes.new('_Temporary swept convex enclosure')
    bm.to_mesh(mesh);bm.free()
    ob=bpy.data.objects.new(mesh.name,mesh)
    bpy.context.collection.objects.link(ob)
    result=lc.Triangles([ob])
    bpy.data.objects.remove(ob,do_unlink=True);bpy.data.meshes.remove(mesh)
    radius=radial_bound(moving,pivot,axis,2*180/math.pi)
    # Measure construction error in Blender's numeric hull against the actual
    # samples; an exterior nearest-point distance must also expand the hull.
    error=0.
    for sample in samples:
        q,n,_,d=result.tree.find_nearest(sample)
        if (sample-q).dot(n)>=-.0000001:
            error=max(error,d)
    margin=radius*(1-math.cos(math.radians(degrees/count/2)))+error+.000001
    return result,margin

def main():
    source=Path(bpy.data.filepath)
    source_hash=hashlib.sha256(source.read_bytes()).hexdigest()
    all_objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
    hood_parts=[o for o in all_objects if lids.group(o.name)=='HoodMoving' or o.get('stage3_group')=='HoodMoving']
    new=[o for o in all_objects if 'stage3_group' in o]
    additions=[o for o in new if o not in hood_parts]
    assert new and objects('HoodPropRod')
    print('Loading evaluated split meshes',len(all_objects),flush=True)
    data={o.name:lc.Triangles([o]) for o in all_objects}
    def subset(obs):return [data[o.name] for o in obs]
    hood=lc.Triangles(hood_parts)
    receiver=lc.Triangles(objects('HoodMoving'))
    hood_audit=Sweep()
    # Keep baseline in its actual running configuration: the front catch is
    # released before lid travel. The rest of the moving bonnet is signed off
    # in Stage 2; the new receiver is checked against every inherited part.
    for o in all_objects:
        if lids.group(o.name)=='HoodRelease':
            data[o.name].update(Matrix.Translation(lids.xyz((0,0,lids.RELEASE))))
    stage_two_fixed=subset([o for o in all_objects if o not in hood_parts and o not in additions])
    categories=defaultdict(list)
    for o in additions:
        group=o['stage3_group']
        key='wipers' if group.startswith('Wiper') else 'stored_stay_and_mounts' if group.startswith('HoodProp') else 'other_new_assemblies'
        categories[key].append(data[o.name])
    for a in np.arange(0,62.001,STEP):
        pose=lids.pose(True,float(a))
        hood.update(pose); receiver.update(pose)
        for name,obs in categories.items():hood_audit.scan(hood,obs,name,a,.065)
        hood_audit.scan(receiver,stage_two_fixed,'new_receiver_vs_inherited_body',a,.025)
    hood_bound=radial_bound(hood,lids.HOOD_PIVOT,(1,0,0),STEP,lids.xyz(lids.HOOD_TRAVEL).length/math.radians(62))
    report=dict(hood=hood_audit.result(hood_bound))
    report['hood'].update(degrees=[0,62],step_degrees=STEP,samples=249,
                           moving_objects=len(hood_parts),new_obstacles=len(additions),
                           closed_prop='stowed',translation_at_62=list(lids.HOOD_TRAVEL))
    print('Hood sweep',report['hood'],flush=True)
    rod=lc.Triangles(objects('HoodPropRod'))
    tip=lc.Triangles([bpy.data.objects['Stay_TipCrossPin']])
    stowed,deployed,end=motion.stay_setup()
    prop_audit=Sweep()
    for o in hood_parts:data[o.name].update(lids.pose(True,62))
    prop_fixed=subset([o for o in all_objects if o not in objects('HoodPropRod')])
    n=math.ceil(end/STEP)
    by_type=defaultdict(list)
    for f in prop_fixed:
        name=f.objects[0]
        category='receiver_hooks' if name.startswith('Stay_ReceiverHook') else 'pivot_or_storage_clip' if name in ('Stay_PivotPin','Stay_RubberStorageClip') else 'surrounding_assemblies'
        by_type[category].append(f)
    for a in np.linspace(0,end,n+1):
        rod.update(motion.orbit(motion.BASE,motion.PROP_AXIS,a))
        for cat,obs in by_type.items():prop_audit.scan(rod,obs,cat,a,.025)
    tip.update(motion.orbit(motion.BASE,motion.PROP_AXIS,end))
    report['prop']=prop_audit.result(radial_bound(rod,motion.BASE,motion.PROP_AXIS,end/n))
    report['prop'].update(hood_degrees=62,degrees=[0,end],samples=n+1,effective_step_degrees=end/n,
      chassis_pivot=xyz(motion.BASE),stowed_pin=xyz(stowed),deployed_pin=xyz(deployed),
      receiver_closed=xyz(motion.RECEIVER),rotation_axis=xyz(motion.PROP_AXIS),
      terminal_pin_to_hooks_mm=[round(1000*gap(tip,h,.01),4) for h in by_type['receiver_hooks']])
    report['prop']['refined_clearances']={}
    for cat,items in by_type.items():
        if report['prop']['clearances'][cat]['continuous_lower_bound_mm']<=0:
            report['prop']['refined_clearances'][cat]=certify_orbit(rod,motion.BASE,motion.PROP_AXIS,end,items)
    print('Stay sweep',report['prop'],flush=True)
    for o in hood_parts:data[o.name].update(lc.IDENTITY)
    wiper_groups={key+kind for key in motion.PIVOTS for kind in ('Arm','Blade')}
    wip=[o for o in all_objects if o.get('stage3_group') in wiper_groups]
    static=subset([o for o in all_objects if o not in wip])
    audits={k:Sweep() for k in motion.PIVOTS}
    moving={k:lc.Triangles(objects(k+'Arm')+objects(k+'Blade')) for k in motion.PIVOTS}
    edges={k:[bpy.data.objects[k+'_RubberSqueegee'].data.vertices[i].co.copy() for i in range(0,45,5)] for k in motion.PIVOTS}
    glass=data['Glass_Windscreen'].tree
    wiper_cats=defaultdict(list)
    for f in static:
        name=f.objects[0]
        cat='glass' if name=='Glass_Windscreen' else 'scuttle_bearings' if any(name.startswith(k+'_') for k in motion.PIVOTS) else 'hood_closed' if name.startswith(('Hood_','Stay_Receiver')) else 'body_and_new_parts'
        wiper_cats[cat].append(f)
    edge_gap={k:[1.,0.] for k in motion.PIVOTS}
    fast_obstacles={}
    # Bounds of each complete wiper are contained in this pivot sphere.
    # Reject irrelevant objects once, e.g., rear brake hardware.
    for key,m in moving.items():
        p=lids.xyz(motion.PIVOTS[key]); rr=max((v-p).length for v in m.points)+.065
        fast_obstacles[key]={k:[f for f in items if lc.near_bounds(np.array(p)-rr,np.array(p)+rr,f.lo,f.hi,0)]
                             for k,items in wiper_cats.items()}
    for a in np.arange(0,motion.WIPER_SWEEP+.001,STEP):
        for key,m in moving.items():
            t=motion.orbit(motion.PIVOTS[key],motion.WIPER_AXES[key],a);m.update(t)
            for v in edges[key]:
                d=glass.find_nearest(t@v)[3]
                edge_gap[key]=[min(edge_gap[key][0],d),max(edge_gap[key][1],d)]
            for cat,obs in fast_obstacles[key].items():audits[key].scan(m,obs,cat,a,.065)
        ks=list(moving)
        audits[ks[0]].scan(moving[ks[0]],[moving[ks[1]]],'companion_in_sync',a,.065)
    for k,m in moving.items():
        result=audits[k].result(radial_bound(m,motion.PIVOTS[k],motion.WIPER_AXES[k],STEP))
        if 'companion_in_sync' in result['clearances']:
            b= sum(radial_bound(mm,motion.PIVOTS[kk],motion.WIPER_AXES[kk],STEP) for kk,mm in moving.items())
            result['clearances']['companion_in_sync']['continuous_lower_bound_mm']=math.floor((audits[k].minima['companion_in_sync']['metres']-b-.00001)*1e6)/1000
        result.update(degrees=[0,motion.WIPER_SWEEP],samples=293,step_degrees=STEP,spindle=xyz(motion.PIVOTS[k]),
                      rotation_axis=xyz(motion.WIPER_AXES[k]),squeegee_edge_vertex_gap_mm=[round(d*1000,4) for d in edge_gap[k]])
        result['refined_clearances']={}
        for category in ('glass','scuttle_bearings'):
            if result['clearances'][category]['continuous_lower_bound_mm']<=0:
                result['refined_clearances'][category]=certify_orbit(m,motion.PIVOTS[k],motion.WIPER_AXES[k],
                    motion.WIPER_SWEEP,fast_obstacles[k][category])
        report[k]=result
    combination=Sweep()
    hulls={}
    for key,item in moving.items():
        hulls[key]=swept_wiper_hull(item,motion.PIVOTS[key],motion.WIPER_AXES[key],motion.WIPER_SWEEP)
    for a in np.arange(0,62.001,STEP):
        hood.update(lids.pose(True,float(a)))
        for key,(enclosure,error) in hulls.items():
            combination.scan(hood,[enclosure],key,float(a),.035)
    envelope_info=combination.result(hood_bound)
    for key,(enclosure,error) in hulls.items():
        r=envelope_info['clearances'][key]
        r['convex_enclosure_sagitta_margin_mm']=round(error*1000,6)
        r['continuous_lower_bound_mm']=math.floor((r['continuous_lower_bound_mm']-error*1000)*1000)/1000
    assert all(r['continuous_lower_bound_mm']>0 for r in envelope_info['clearances'].values()),envelope_info
    envelope_info['method']='Each wiper is independently enclosed by the convex hull of its complete production vertices at <=4-degree intervals, plus the exact maximum chord sagitta and 0.001 mm hull tolerance. The 249-position translated lid sweep subtracts its own maximum motion to the nearest sample as well.'
    report['independent_hood_and_wiper_angles']=envelope_info
    print('Combined independent angles',envelope_info,flush=True)
    lock=data['Wiper16_BladeLockPin']
    pin=motion.vehicle(sum(lock.points,Vector())/len(lock.points))
    datum=Vector((.410,1.046,.788))
    radius=gap(lock,data['Wiper16_ArmHook1'],.010)
    blade=lc.Triangles(objects('Wiper16Blade'))
    arm=lc.Triangles(objects('Wiper16Arm'))
    release=Sweep()
    for j in range(1201):
        blade.update(Matrix.Translation(lids.xyz((j*.00002,0,0))))
        release.scan(blade,[arm],'blade_vs_arm',j/50,.004)
    report['blade16_attachment_and_release']={
        'registered_clip':xyz(datum),'measured_pin_axis_centre':xyz(pin),
        'registration_error_mm':round((pin-datum).length*1000,6),
        'seated_pin_to_hook_mm':round(radius*1000,4),'housing_centreline_xz':list(lids.SPINDLE[::2]),
        'initial_extraction':'+X, with the arm parked','samples':1201,'travel_mm':24,'step_mm':.02,
        'triangle_collisions':dict(release.hits),
        'continuous_initial_extraction_lower_bound_mm':math.floor((release.minima['blade_vs_arm']['metres']-.00001-.00001)*1e6)/1000}
    assert report['blade16_attachment_and_release']['continuous_initial_extraction_lower_bound_mm']>0
    assert (pin-datum).length<.00001 and not release.hits,report['blade16_attachment_and_release']
    print('Wiper sweeps',[(k,report[k]['triangle_collisions']) for k in motion.PIVOTS],flush=True)
    attachments=[('Stay_ClevisApronLeg','BIW_Inner_apron_1'),('Stay_StorageClipApronLeg','BIW_Inner_apron_1')]
    attachments += [(f'Stay_ReceiverLeg{s}','Hood_DrawnInnerPanel') for s in (-1,1)]
    attachments += [(f'{k}_ScuttleFlange','BonnetFixed_ScuttleBridge') for k in motion.PIVOTS]
    report['fixed_attachment_intersections']={a+' / '+b:len(data[a].tree.overlap(data[b].tree)) for a,b in attachments}
    report['method']='World-space evaluated triangles; all stationary mesh surfaces, simultaneous wipers. Closest disjoint features use vertex/face and interior edge/edge distances. Distance caps are lower bounds. Continuity bound subtracts the half-step maximum rigid point speed and 0.01 mm numerical allowance. Working fits with a nonpositive coarse bound are refined until the measured gap exceeds the interval motion plus 0.01 mm allowance. Refined interval clearances supersede the coarse bounds.'
    source=Path(bpy.data.filepath)
    assert hashlib.sha256(source.read_bytes()).hexdigest()==source_hash, 'Source was rebuilt during audit. Run again.'
    report.update(source=source.name,source_sha256=source_hash,vehicle_frame='metres; +X right, +Y up, +Z nose')
    target=Path(sys.argv[sys.argv.index('--')+1])
    target.parent.mkdir(parents=True,exist_ok=True);target.write_text(json.dumps(report,indent=2),encoding='utf-8')
    assert all(r['continuous_lower_bound_mm']>0 for r in report['hood']['clearances'].values()),report['hood']
    assert all(r['continuous_lower_bound_mm']>0 for k in ('prop',*motion.PIVOTS) for r in report[k]['refined_clearances'].values())
    assert all(report['fixed_attachment_intersections'].values()),report['fixed_attachment_intersections']
    assert not any(report[k]['triangle_collisions'] for k in ('hood','prop',*motion.PIVOTS)),target
    print('Motion audit passed',target,flush=True)


if __name__=='__main__': main()
