"""Audit the installed fan supports and radiator service path on the split Stage 3 blend."""
import hashlib
import json
import math
from pathlib import Path
import sys
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE=Path(__file__).resolve().parent
sys.path[:0]=[str(HERE),str(HERE.parent/'AshfordStageTwo')]
import lids
import lids_check as lc
import motion
from motion_check import Sweep
from service_check import group, open_state

PREREQUISITES={'RadiatorUpperStays','RadiatorUpperHose','RadiatorLowerHose',
               'RadiatorOverflowHose','RadiatorCap','HeatShield','ShieldNut'}
HIDDEN={'HarnessLoose','BatteryClampsLoose'}


def separation(a,b,limit):
    return 0. if a.tree.overlap(b.tree) else lc.separation(a,b,limit)


def check_path(moving,obstacles,start,end,step=.002):
    """Nearest-sample rigid translation bound, optionally including surface contact at start."""
    begin,finish=Vector(start),Vector(end)
    count=math.ceil((finish-begin).length/step)
    per=(finish-begin).length/count
    b0=np.asarray(lids.xyz(begin)); b1=np.asarray(lids.xyz(finish))
    moving.update(lc.IDENTITY)
    candidates=[f for f in obstacles if lc.near_bounds(moving.lo+np.minimum(b0,b1),moving.hi+np.maximum(b0,b1),f.lo,f.hi,.025)]
    check=Sweep()
    for j in range(count+1):
        moving.update(Matrix.Translation(lids.xyz(begin.lerp(finish,j/count))))
        check.scan(moving,candidates,'clearance',per*j*1000,.025)
    result=check.result(per/2)
    result['clearances']['clearance']['travel_mm']=result['clearances']['clearance'].pop('angle')
    result.update(start_shift_m=list(start),end_shift_m=list(end),samples=count+1,
                  step_mm=round(per*1000,6),candidate_meshes_after_spatial_rejection=len(candidates))
    return result


def main():
    path=Path(bpy.data.filepath)
    source_hash=hashlib.sha256(path.read_bytes()).hexdigest()
    obs=[o for o in bpy.context.scene.objects if o.type=='MESH']
    fixed={}
    for o in obs:
        r=lc.Triangles([o]);r.update(open_state(o));fixed[o.name]=r
    def combined(group_name):return lc.Triangles([o for o in obs if group(o)==group_name])
    def bodies(excluded):return [fixed[o.name] for o in obs if group(o) not in excluded]
    carrier=combined('RadiatorFanCarrier')
    frame=bodies(HIDDEN|{'RadiatorFanCarrier'})
    contacts={o.objects[0]:len(hits) for o in frame if lc.near_bounds(o.lo,o.hi,carrier.lo,carrier.hi,0)
              for hits in [carrier.tree.overlap(o.tree)] if hits}
    assert set(contacts)=={'Radiator_LowerSaddle','Radiator_LowerSaddle.001'},contacts
    anchors={}
    for suff in ('','.001'):
        for a,b in [('FanCarrier_SaddleStrap'+suff,'Radiator_FormedFanShroud'),
                    ('FanCarrier_SaddleStrap'+suff,'Radiator_LowerSaddle'+suff),
                    ('Radiator_UpperTieStay'+suff,'BIW_Radiator_tie'),
                    ('Radiator_UpperTieStay'+suff,'Radiator_TopHeader'),
                    ('Radiator_CradleCushion'+suff,'Radiator_LowerSaddle'+suff),
                    ('Radiator_CradleCushion'+suff,'Radiator_LowerHeader')]:
            aa,bb=fixed[a],fixed[b]
            anchors[a+' / '+b]=dict(intersecting_triangles=len(aa.tree.overlap(bb.tree)),surface_gap_mm=round(1000*separation(aa,bb,.005),4))
    assert all(v['surface_gap_mm']<.08 for v in anchors.values()),anchors
    # Ray-cast on both the union and tank surfaces inside the open coolant port.
    # Central plus four eccentric parallel rays ensure the mouth has a usable bore.
    rad=combined('Radiator')
    ports={}
    for tag,c,r,d in [('Upper',(-.290,.713,1.829),.018,(0,.001,-.037)),
                      ('Lower',(.286,.354,1.830),.016,(0,.002,-.036))]:
        c=Vector(c); d=Vector(d).normalized()
        u=Vector((1,0,0)); v=d.cross(u).normalized()
        rows=[]
        for x,y in ((0,0),(.6,0),(-.6,0),(0,.6),(0,-.6)):
            start=c+d*.011+(x*u+y*v)*(r-.005)
            hit=rad.tree.ray_cast(lids.xyz(start),lids.xyz(-d),.10)[3]
            assert hit is not None
            rows.append(round(hit*1000,3))
        ports[tag]={'hose_end_centre_m':list(c),'minimum_sampled_depth_from_entrance_mm':min(rows),
                    'five_parallel_depths_mm':rows,'manufactured_union_inner_radius_mm':(r-.005)*1000}
        assert min(rows)>27,ports
    obstacles=bodies(HIDDEN|PREREQUISITES|{'Radiator'})
    only_mating_seats=[o for o in obstacles if o.objects[0].startswith('Radiator_CradleCushion')]
    remaining=[o for o in obstacles if o not in only_mating_seats]
    seat={}
    # These two horizontal rubber seats are the only intentional contact at zero.
    # The bottom plane moves away monotonically for every positive lift.
    rad.update(lc.IDENTITY)
    for o in only_mating_seats:
        over_seat=[fixed[part.name] for part in obs if group(part)=='Radiator' and lc.near_bounds(fixed[part.name].lo[:2],fixed[part.name].hi[:2],o.lo[:2],o.hi[:2],0)]
        vertical=(min(part.lo[2] for part in over_seat)-o.hi[2])*1000
        seat[o.objects[0]]={'initial_vertical_plane_gap_mm':round(vertical,5),'initial_contact_pairs':len(rad.tree.overlap(o.tree)),
                             'analytic_vertical_plane_gap_after_0_01_mm_lift':round(vertical+.01,5)}
        assert abs(vertical)<.001,seat
    path_a=check_path(rad,remaining,(0,0,0),(0,.6,0),.001)
    path_b=check_path(rad,obstacles,(0,.6,0),(1.22,.6,.03),.010)
    assert not path_a['triangle_collisions'] and not path_b['triangle_collisions'],(path_a,path_b)
    assert min(r['clearances']['clearance']['continuous_lower_bound_mm'] for r in (path_a,path_b))>0,(path_a,path_b)
    # A clamp is first unbolted, then raised clear of the header; t=0 seats are intentional.
    clamps=combined('RadiatorUpperStays')
    clobs=bodies(HIDDEN|{'RadiatorUpperStays'})
    fits=check_path(clamps,clobs,(0,0,0),(0,.045,0),.001)
    assert set(fits['triangle_collisions'])=={'Radiator_TopHeader','BIW_Radiator_tie'} and all(rows==[0.,0.] for rows in fits['triangle_collisions'].values()),fits
    report=dict(source=path.name,source_sha256=source_hash,
          procedure=['Prop the hood at 62 degrees and leave the lamp harness connected.',
          'Drain coolant. Release the upper/lower moulded hoses and recovery hose. Remove the pressure cap.',
          'Unbolt the pair of upper retainer straps. Remove the shield and its service nut to clear the top tank.',
          'Lift the radiator core and both tanks 600 mm, leaving the fan carrier on its two saddle supports.',
          'Move the free radiator to the side inspection position.'],
          prerequisites=sorted(PREREQUISITES),all_seated_fan_intersections=contacts,mounts=anchors,
          open_hose_ports=ports,installed_radiator_cradle_contacts=seat,core_lift=path_a,side_transfer=path_b,
          upper_strap_initial_lift=fits,method='Evaluated production triangles. Distances include vertex/triangle and interior edge/edge features. Each rigid translation subtracts half the sample step and 0.01 mm numerical allowance. The rubber cradle plane provides an independent monotonic separation bound at the starting contact.')
    assert hashlib.sha256(path.read_bytes()).hexdigest()==source_hash
    out=Path(sys.argv[sys.argv.index('--')+1]);out.parent.mkdir(parents=True,exist_ok=True)
    out.write_text(json.dumps(report,indent=2),encoding='utf-8')
    print('Radiator audit',path_a,path_b,'clamps',fits,'core seats',seat,'ports',ports,flush=True)


if __name__=='__main__':main()



