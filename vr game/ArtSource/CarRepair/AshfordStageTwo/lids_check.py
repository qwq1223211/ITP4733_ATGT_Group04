"""Run with blender -b <Stage1 or detailed Stage2.blend> -P lids_check.py -- output.json.

Checks evaluated world-space triangles. The #16 spindle is a reserved finite
mounting cylinder; Stage 3 will replace it with the actual shaft and wiper.
"""
import sys
import json
import math
from pathlib import Path
from collections import defaultdict

import bpy
import bmesh
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

sys.path.insert(0,str(Path(__file__).resolve().parent))
import lids

IDENTITY=Matrix.Identity(4)
STEP=.25


def vehicle(p):
    return [round(p.x,7),round(p.z,7),round(-p.y,7)]


class Triangles:
    def __init__(self, objects):
        self.points=[]
        self.faces=[]
        self.objects=[o.name for o in objects]
        deps=bpy.context.evaluated_depsgraph_get()
        for original in objects:
            o=original.evaluated_get(deps)
            m=o.to_mesh()
            m.calc_loop_triangles()
            start=len(self.points)
            self.points.extend(o.matrix_world@v.co for v in m.vertices)
            self.faces.extend(tuple(start+j for j in f.vertices) for f in m.loop_triangles)
            o.to_mesh_clear()
        self.edges=np.array(sorted({tuple(sorted((a,b))) for f in self.faces for a,b in zip(f,f[1:]+f[:1])}),dtype=int)
        self.update(IDENTITY)

    def update(self, mat):
        self.world=[mat@v for v in self.points]
        self.tree=BVHTree.FromPolygons(self.world,self.faces,all_triangles=True)
        self.v=np.asarray(self.world,dtype=float)
        self.lo=self.v.min(0)
        self.hi=self.v.max(0)
        self.a=self.v[self.edges[:,0]]
        self.b=self.v[self.edges[:,1]]
        self.emin=np.minimum(self.a,self.b)
        self.emax=np.maximum(self.a,self.b)


def near_bounds(lo,hi,a,b,pad):
    return np.all((hi>=a-pad)&(lo<=b+pad),axis=-1)


def separation(m,f,best):
    """Distance between disjoint triangle surfaces, capped at best (metres).

    Edge/edge interior and vertex/triangle distances cover all disjoint triangle
    nearest-feature pairs, including parallel and coplanar edges via an endpoint.
    Axis-aligned bounds only reject pairs already farther apart than best.
    """
    if not near_bounds(m.lo,m.hi,f.lo,f.hi,best):
        return best
    for a,b in ((m,f),(f,m)):
        valid=np.flatnonzero(near_bounds(a.v,a.v,b.lo,b.hi,best))
        for k in valid:
            point,normal,face,distance=b.tree.find_nearest(a.world[k],best)
            if point is not None:
                best=min(best,distance)
    left=np.flatnonzero(near_bounds(m.emin,m.emax,f.lo,f.hi,best))
    right=np.flatnonzero(near_bounds(f.emin,f.emax,m.lo,m.hi,best))
    if not len(left) or not len(right):
        return best
    # Restrict the vectorized line-line solve to edges sharing an expanded AABB.
    for batch in np.array_split(left,max(1,math.ceil(len(left)/96))):
        li,ri=np.nonzero(near_bounds(m.emin[batch,None],m.emax[batch,None],
                                     f.emin[right],f.emax[right],best))
        if not len(li):continue
        li,ri=batch[li],right[ri]
        u=m.b[li]-m.a[li]
        v=f.b[ri]-f.a[ri]
        w=m.a[li]-f.a[ri]
        def dot(a,b):return np.einsum('ij,ij->i',a,b)
        aa,bb,cc,dd,ee=dot(u,u),dot(u,v),dot(v,v),dot(u,w),dot(v,w)
        denom=aa*cc-bb*bb
        valid=denom>aa*cc*1.e-12
        denom=np.where(valid,denom,1)
        s=(bb*ee-cc*dd)/denom
        t=(aa*ee-bb*dd)/denom
        valid &= (s>0)&(s<1)&(t>0)&(t<1)
        if valid.any():
            r=w[valid]+u[valid]*s[valid,None]-v[valid]*t[valid,None]
            best=min(best,math.sqrt(max(0.,float(dot(r,r).min()))))
    return best


def selected(prefixes):
    return [o for o in bpy.context.scene.objects if o.type=='MESH' and o.name.startswith(prefixes)]


def sweep(hood, proxy):
    prefix='Hood_' if hood else 'Deck_'
    end=62 if hood else 65
    moving=Triangles(selected(prefix))
    p=lids.xyz(lids.HOOD_PIVOT if hood else lids.BOOT_PIVOT)
    d=lids.xyz(lids.HOOD_TRAVEL if hood else lids.BOOT_TRAVEL)
    radius=max(math.hypot(v.y-p.y,v.z-p.z) for v in moving.points)
    between=(radius+d.length/math.radians(end))*math.radians(STEP/2)
    if hood:
        sets={'windscreen_glass_and_seals':selected('Glass_Windscreen'),
              'left_fender':selected(('Body_FrontFenderL','Body_FrontFenderCrownL','Body_FrontArchL')),
              'right_fender':selected(('Body_FrontFenderR','Body_FrontFenderCrownR','Body_FrontArchR')),
              'reserved_wiper_spindle_16':[proxy]}
        other=selected(('BIW_Cowl_toe_board','BIW_Inner_apron','BIW_Upper_rail','BIW_Radiator_tie',
                        'Body_FrontHeader','Body_Grille','BonnetFixed_','BonnetRelease_'))
    else:
        sets={'backlight_glass_and_seals':selected('Glass_Backlight'),
              'left_quarter':selected(('Body_RearQuarterL','Body_RearQuarterCrownL','Body_LRearCornerReturn')),
              'right_quarter':selected(('Body_RearQuarterR','Body_RearQuarterCrownR','Body_RRearCornerReturn')),
              'luggage_tub_and_gutters':selected(('Body_LuggageTub','BIW_Luggage_gutter'))}
        other=selected(('BootFixed_','Body_RearLightPanel'))
    metrics={key:{'minimum':.200,'angle':None,'part':None} for key in sets}
    fixed={key:[Triangles([o]) for o in items] for key,items in sets.items()}
    otherdata=[]
    for o in other:
        item=Triangles([o])
        if o.name.startswith('BonnetRelease_'):
            item.update(Matrix.Translation(lids.xyz((0,0,lids.RELEASE))))
        otherdata.append(item)
    collisions=defaultdict(list)
    for s in range(round(end/STEP)+1):
        angle=s*STEP
        moving.update(lids.pose(hood,angle))
        for key,items in fixed.items():
            record=metrics[key]
            for item in items:
                if not near_bounds(item.lo,item.hi,moving.lo,moving.hi,record['minimum']):continue
                if moving.tree.overlap(item.tree):
                    collisions[item.objects[0]].append(angle)
                    distance=0.
                else:
                    distance=separation(moving,item,record['minimum'])
                if distance < record['minimum']:
                    record.update(minimum=distance,angle=angle,part=item.objects[0])
        for item in otherdata:
            if near_bounds(item.lo,item.hi,moving.lo,moving.hi,0) and moving.tree.overlap(item.tree):
                collisions[item.objects[0]].append(angle)
    for record in metrics.values():
        assert record['angle'] is not None,record
        value=record.pop('minimum')
        record['sampled_minimum_mm']=round(value*1000,3)
        # Reserve 0.01 mm numerical tolerance and round guarantees downward.
        record['continuous_lower_bound_mm']=math.floor(((value-between)*1000-.010)*1000)/1000
    datum=lids.FRONT_BAR if hood else lids.REAR_BAR
    return dict(start_angle=0,end_angle=end,interval_degrees=STEP,samples=round(end/STEP)+1,
                source_mesh_count=len(moving.objects),triangles=len(moving.faces),
                rotation_axis_vehicle=[1,0,0],pivot_vehicle=vehicle(p),
                full_open_pin_translation_vehicle=vehicle(d),
                closed_striker_vehicle=datum,open_striker_vehicle=vehicle(lids.pose(hood,end)@lids.xyz(datum)),
                conservative_nearest_sample_motion_bound_mm=round(between*1000,3),
                clearances=metrics,collisions=dict(collisions),
                additional_obstacles=[m.objects[0] for m in otherdata])


def crossbar(name):
    src=bpy.data.objects[name]
    rings=[]
    for i in (8,16):
        points=[src.matrix_world@v.co for v in src.data.vertices[i:i+8]]
        rings.append(sum(points,Vector())/8)
    return vehicle(sum(rings,Vector())/2)


def release_and_lock():
    group=Triangles(selected('BonnetRelease_'))
    fixed=[Triangles([o]) for o in selected(('Hood_','BonnetFixed_','Body_Grille','Body_FrontHeader','BIW_Radiator_tie'))]
    hits=defaultdict(list)
    for mm in range(26):
        group.update(Matrix.Translation(lids.xyz((0,0,mm/1000))))
        for item in fixed:
            if near_bounds(group.lo,group.hi,item.lo,item.hi,0) and group.tree.overlap(item.tree):
                hits[item.objects[0]].append(mm)
    pairs=[]
    for typ,label,tag in [('Hood','BonnetFixed',True),('Deck','BootFixed',False)]:
        g=Triangles(selected(typ+'_LatchStriker'))
        bar=crossbar(typ+'_LatchStriker')
        jaws=selected(label+'_ReceiverJaw')
        # Cast from the actual crossbar centre at each fixed cheek plane to its
        # throat floor and both walls. Positive metal-to-wire running clearance.
        checks=[]
        for o in jaws:
            jaw=Triangles([o])
            xx=(jaw.lo[0]+jaw.hi[0])/2
            origin=lids.xyz((xx,bar[1],bar[2]))
            checks.append({axis:round(jaw.tree.ray_cast(origin,lids.xyz(direction))[3]*1000,3)
                           for axis,direction in [('floor',(0,-1,0)),('front_wall',(0,0,1)),('rear_wall',(0,0,-1))]})
        clearance=min(separation(g,Triangles([j]),.05) for j in jaws)
        pairs.append(dict(lid=typ,actual_crossbar_centre_vehicle=bar,
                          centreline_to_throat_wall_mm=checks,
                          minimum_wire_to_receiver_running_clearance_mm=round(clearance*1000,3)))
    keeper=Triangles([bpy.data.objects['BonnetRelease_Keeper']])
    origin=lids.xyz(lids.FRONT_BAR)
    held=keeper.tree.ray_cast(origin,lids.xyz((0,1,0)),.05)[3]
    keeper.update(Matrix.Translation(lids.xyz((0,0,lids.RELEASE))))
    free=keeper.tree.ray_cast(origin,lids.xyz((0,1,0)),.05)[0] is None
    assert held is not None and free
    return dict(fixed_boss_vehicle=lids.BOSS,safety_tab_vehicle=lids.TAB,
                travel_mm=25,travel_step_mm=1,release_collisions=dict(hits),
                keeper_above_closed_wire_centre_mm=round(held*1000,3),
                keeper_clears_bar_after_release=free,receiver_pairs=pairs)


def topology():
    rows={}
    for name in ('Hood_DrawnInnerPanel','Deck_DrawnInnerPanel','Body_RearLightPanel','BonnetFixed_ScuttleBridge',
                 'Body_GrilleCavity','Deck_KeyCylinder'):
        o=bpy.data.objects[name]
        bm=bmesh.new()
        bm.from_mesh(o.data)
        non=sum(not e.is_manifold for e in bm.edges)
        free=sum(e.is_boundary for e in bm.edges)
        chi=len(bm.verts)-len(bm.edges)+len(bm.faces)
        rows[name]=dict(vertices=len(bm.verts),edges=len(bm.edges),faces=len(bm.faces),
                        boundary_edges=free,nonmanifold_edges=non,
                        through_holes=(2-chi)//2,signed_volume_m3=round(bm.calc_volume(signed=True),9))
        bm.free()
    assert rows['Hood_DrawnInnerPanel']['through_holes']==6
    assert rows['Deck_DrawnInnerPanel']['through_holes']==4
    assert all(row['nonmanifold_edges']==0 for row in rows.values())
    return rows


def attachments():
    pairs=[('BonnetFixed_TieStrap','BIW_Radiator_tie'),('BootFixed_LatchFoot','Body_RearLightPanel')]
    for side,sign in [('L',-1),('R',1)]:
        pairs.extend([(f'BonnetFixed_ChassisLeg{side}','BIW_Cowl_toe_board'),
                      (f'BootFixed_ChassisLeg{side}',f'BIW_Luggage_gutter_{sign}')])
    result=[]
    for a,b in pairs:
        count=len(Triangles([bpy.data.objects[a]]).tree.overlap(Triangles([bpy.data.objects[b]]).tree))
        assert count>0,(a,b)
        result.append(dict(bracket=a,host=b,contacting_triangle_pairs=count))
    return result


def plate_registration():
    ref=Path(__file__).resolve().parent.parent/'AshfordStageZero/Ashford64-Stage0.blend'
    rows=[('mouth',10,10),('lower_wall',11,15),('floor',13,17)]
    def ring(obj,i):
        return np.array([vehicle(obj.matrix_world@v.co) for v in obj.data.vertices[i*72:(i+1)*72]])
    new=bpy.data.objects['Body_RearLightPanel']
    final={label:ring(new,new_row) for label,old_row,new_row in rows}
    # This final, read-only comparison reopens the baseline after all motion
    # checks; nothing from either file is saved by this audit.
    bpy.ops.wm.open_mainfile(filepath=str(ref))
    old=bpy.data.objects['Body_RearLightPanel']
    result={}
    for label,old_row,new_row in rows:
        base,now=ring(old,old_row),final[label]
        error=np.linalg.norm(base-now,axis=1).max()
        assert error<2.e-6,(label,error)
        result[label]=dict(width_mm=round(float(np.ptp(now[:,0]))*1000,3),
                           height_mm=round(float(np.ptp(now[:,1]))*1000,3),
                           max_registered_vertex_delta_mm=round(float(error)*1000,6))
    return result


def main():
    if 'Hood_DrawnInnerPanel' not in bpy.data.objects:
        lids.build()
    x,y,z=lids.SPINDLE
    proxy=lids.extrusion('_audit_spindle',lids.circle((x,z),lids.SPINDLE_RADIUS/math.cos(math.pi/48),48),(0,2,1),
                          y-lids.SPINDLE_HEIGHT/2,y+lids.SPINDLE_HEIGHT/2)
    bpy.context.view_layer.update()
    report=dict(coordinates='vehicle metres +X right +Y up +Z toward grille',
                source=Path(bpy.data.filepath).name,
                spindle_reservation_16=dict(centre=lids.SPINDLE,radius_mm=11,height_mm=28,axis='+Y',
                    proxy='Circumscribed 48-sided prism conservatively enclosing the round shaft.',
                    status='Finite mounting envelope only. Production spindle, blade and swept arm are Stage 3.'),
                method='Exact vertex/triangle and interior edge/edge closest features on tessellated world geometry. Nearest-sample motion bound is (maximum radial distance plus pin travel divided by terminal angle in radians) times half a step. Remove another 0.01 mm and round down. Additional obstacles are tested for triangle contact at every sample.',
                hood=sweep(True,proxy),boot=sweep(False,proxy),latch=release_and_lock(),topology=topology(),
                fixed_attachment_intersections=attachments(),plate_recess_registration=plate_registration())
    out=Path(sys.argv[sys.argv.index('--')+1])
    out.parent.mkdir(parents=True,exist_ok=True)
    out.write_text(json.dumps(report,indent=2),encoding='utf-8')
    assert not report['hood']['collisions'] and not report['boot']['collisions'],report
    assert not report['latch']['release_collisions'],report['latch']
    print('Lid geometry audit PASS',str(out))

if __name__=='__main__':
    main()
