"""Measure the Stage 3 service parts and sweep an actual-size socket/ratchet envelope.

Run with Blender in background mode, with Ashford64-Stage3.blend as the input.
The audit only reads evaluated geometry. The wrench is an ephemeral set of BVHs.
"""
from collections import defaultdict
from hashlib import sha256
import json
import math
from pathlib import Path
import sys

import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE=Path(__file__).resolve().parent
sys.dont_write_bytecode=True
sys.path.insert(0,str(HERE))
import service_check as sc

UNINSTALLED_ALTERNATIVES={'HarnessLoose','BatteryClampsLoose'}
IDENTITY=sc.I


def mm(x):
    return round(1000*x,3)


def bounds_vehicle(parts):
    verts=[v for s in parts for v in s.verts]
    axes=([p.x for p in verts],[p.z for p in verts],[-p.y for p in verts])
    return [mm(max(a)-min(a)) for a in axes]


def ray(tree,start,unit):
    p=tree.ray_cast(start,unit)[0]
    return p


def part(group,name=None):
    return [s for s in sc.assets.values() if s.g==group and (not name or s.name.startswith(name))]


def test_airbox():
    parked={}
    for g,angle in (('AirboxClipLeft',65),('AirboxClipRight',65),('AirboxLid',-105)):
        movers=part(g)
        targets=[s for s in sc.assets.values() if s.g!=g and s.g not in UNINSTALLED_ALTERNATIVES]
        pivot=tuple(bpy.data.objects[movers[0].name]['pivot_vehicle'])
        contacts=defaultdict(list)
        count=abs(angle)+1
        for index in range(count):
            deg=math.copysign(index,angle)
            pose=sc.turn(pivot,deg)
            for m in movers:
                m.pose(pose)
                for fixed in targets:
                    if sc.overlap(m.bounds,fixed.bounds) and m.tree.overlap(fixed.tree):
                        contacts[f'{m.name} / {fixed.name}'].append(deg)
        parked[g]=dict(pivot_vehicle_m=pivot,angle_degrees=angle,sampled_poses=count,
                       contacts_degrees={k:[min(v),max(v)] for k,v in contacts.items()},
                       unobstructed_after_departure=all(all(a==0 for a in v) for v in contacts.values()))
    extraction=sc.check_lane('AirFilter',(0,.19,.014),set())
    for g in parked:
        for s in part(g): s.pose(IDENTITY)
    return dict(release_sequence=parked,filter_extraction=extraction)


class Tool:
    def __init__(self):
        self.vertices=[]
        self.faces=[]

    def profile(self,rings,closed=False):
        n=len(rings[0])
        idx=len(self.vertices)
        self.vertices.extend(v for row in rings for v in row)
        for i in range(len(rings) if closed else len(rings)-1):
            a=idx+i*n
            b=idx+(i+1)%len(rings)*n
            for j in range(n):
                k=(j+1)%n
                self.faces.append((a+j,a+k,b+k,b+j))
        if not closed:
            self.faces.append(tuple(idx+j for j in range(n)))
            self.faces.append(tuple(idx+(len(rings)-1)*n+j for j in range(n)))

    def vertical(self,base,profile):
        rings=[]
        sides=24
        for y,r,hexagon in profile:
            ring=[]
            for j in range(sides):
                a=j*math.tau/sides
                # A six-point drive is specified across its flats. The vertices
                # are clocked to the measured corners of the installed nut.
                radius=r/math.cos(a%(math.pi/3)-math.pi/6) if hexagon else r
                ring.append((radius*math.cos(a),base+y,radius*math.sin(a)))
            rings.append(ring)
        self.profile(rings)

    def handle(self,height,profile):
        self.profile([[(x*math.cos(i*math.tau/12),height+y*math.sin(i*math.tau/12),z)
                       for i in range(12)] for z,x,y in profile])

    def pose(self,nx,nz,yoffset,theta):
        c,s=math.cos(theta),math.sin(theta)
        vs=[sc.lids.xyz((nx+x*c+z*s,y+yoffset,nz+z*c-x*s)) for x,y,z in self.vertices]
        return vs,sc.aabb(vs),BVHTree.FromPolygons(vs,self.faces)


def wrench():
    nut=part('ShieldNut','Shield_SixPointNut')[0]
    flange=part('ShieldNut','Shield_NutFlange')[0]
    cx,_,cz=bpy.data.objects[nut.name]['pivot_vehicle']
    # Ring maxima are the bezel's six outer corners. The minimum-flat diameter
    # follows from the regular as-built hexagonal profile.
    points=[(v.x-cx,-v.y-cz,v.z) for v in nut.verts]
    radius=max(math.hypot(x,z) for x,z,_ in points)
    nut_af=2*radius*math.cos(math.pi/6)
    outer=[(x,z,y) for x,z,y in points if abs(math.hypot(x,z)-radius)<.00001]
    clock=math.atan2(outer[0][1],outer[0][0])%(math.pi/3)
    if abs(clock-math.pi/3)<.0001: clock=0
    if abs(clock)>.0001: raise ValueError(f'Unexpected six-point nut clocking: {clock}')
    base=max(v.z for v in flange.verts)+.0003
    tool=Tool()
    # Profile travels from the hex-pocket roof to the bottom opening, up the
    # outside and across the solid end. The blind pocket has 17 mm usable depth.
    tool.vertical(base,[(.017,.0081,True),(.0009,.0081,True),(0,.00855,True),
                        (0,.0112,False),(.0015,.012,False),(.024,.012,False),
                        (.026,.0105,False),(.030,.0105,False)])
    tool.vertical(base,[(.029,.0065,False),(.031,.0075,False),(.038,.0075,False),
                        (.040,.0060,False),(.099,.0060,False),(.102,.0080,False)])
    tool.vertical(base,[(.095,.0110,False),(.098,.0145,False),(.110,.0145,False),(.112,.0125,False)])
    tool.handle(base+.104,[(.007,.006,.006),(.022,.009,.006),(.103,.007,.005),(.111,.010,.0065),
                            (.120,.013,.008),(.172,.013,.008),(.181,.010,.006),(.184,.006,.004)])
    all_installed=[s for s in sc.assets.values() if s.g not in UNINSTALLED_ALTERNATIVES]
    # Active tool position bounds reduce the scene to the nearby stationary surfaces.
    workbox=sc.aabb([sc.lids.xyz((cx+x,base+y,cz+z)) for x in (-.190,.190)
                     for y in (-.006,.250) for z in (-.190,.190)])
    near=[s for s in all_installed if sc.overlap(workbox,s.bounds)]
    clear_obstacles=[s for s in near if s.g!='ShieldNut' and not s.name.startswith('Exhaust_ShieldStud')]
    obstacles=sc.combined(clear_obstacles)
    approach=defaultdict(list)
    swing=defaultdict(list)
    closest=(math.inf,'')
    for mode,steps in (('approach',61),('swing',61)):
        for i in range(steps):
            offset=.120*(1-i/(steps-1)) if mode=='approach' else 0
            angle=-30+i if mode=='swing' else 0
            vs,box,tree=tool.pose(cx,cz,offset,math.radians(angle))
            for other in near:
                # The engaged six-point driver and nut rotate together. The
                # insertion sequence tests the aligned, stationary nut directly.
                if mode=='swing' and other.g=='ShieldNut':continue
                if sc.overlap(box,other.bounds) and tree.overlap(other.tree):
                    record=approach if mode=='approach' else swing
                    record[other.name].append(mm(offset) if mode=='approach' else angle)
            if i%5==0:
                d=min(obstacles.find_nearest(v)[3] for v in vs)
                if d<closest[0]:closest=(d,mode)
    return dict(
        nut_across_flats_mm=mm(nut_af),nominal_six_point_socket_mm=16,female_across_flats_mm=16.2,
        diametral_fit_clearance_mm=round(16.2-mm(nut_af),3),socket_od_mm=24,
        socket_bore_depth_mm=17,socket_inserted_depth_over_nut_mm=mm(max(y for _,_,y in points)-base),
        extension_stem_od_mm=12,ratchet_head_diameter_mm=29,handle_reach_from_axis_mm=184,grip_section_mm=[26,16],
        approach_upward_start_mm=120,approach_samples=61,swing_degrees=[-30,30],swing_samples=61,
        swing_axis='vehicle +Y; zero handle direction points to the grille (+Z); engaged nut turns with socket',
        approach_intersections_offset_mm=dict(approach),swing_intersections_degrees=dict(swing),
        nearest_sampled_tool_vertex_to_surroundings_mm=mm(closest[0]),
        clearance_method='Every fifth pose, excluding the target nut and studs. Nearest tool vertex to installed triangles, not a continuous bound.',
        passed=not approach and not swing and 15.8<mm(nut_af)<16.2)


def filler():
    neck=part('Radiator','Radiator_BayonetFillerNeck')[0]
    tank=part('Radiator','Radiator_TopHeader')[0]
    cx,_,cz=bpy.data.objects[part('RadiatorCap')[0].name]['pivot_vehicle']
    top=max(v.z for v in neck.verts)
    inner=sc.combined([neck,tank])
    depths=[]
    for a in range(0,360,30):
        rad=math.radians(a)
        start=sc.lids.xyz((cx+.012*math.cos(rad),top+.002,cz+.012*math.sin(rad)))
        hit=ray(inner,start,Vector((0,0,-1)))
        depths.append(mm(top-hit.z) if hit is not None else None)
    wall=[]
    origin=sc.lids.xyz((cx,top-.013,cz))
    for a in range(0,360,5):
        d=sc.lids.xyz((math.cos(math.radians(a)),0,math.sin(math.radians(a))))
        hit=ray(neck.tree,origin,d)
        if hit is not None:wall.append(mm((hit-origin).length))
    lane=sc.check_lane('RadiatorCap',(0,.050,0),set())
    return dict(radial_wall_samples_mm=wall,minimum_sampled_clear_diameter_at_13mm_depth_mm=round(2*min(wall),3),
                probe_ring_diameter_mm=24,ray_depths_below_neck_rim_mm=depths,cap_lift=lane,
                genuine_opening=all(d is None or d>=20 for d in depths) and len(wall)==72)


def belt():
    belt=part('EngineFixed','Drive_ContinuousVBelt')[0]
    result=[]
    for pulley in part('EngineFixed','Drive_TwoGroovePulley'):
        pts=pulley.verts
        # As the 14-sided rotating blank can have a one-sided Y bound, use the
        # centroid of the outermost ring. This recovers the actual crank axes.
        lo=max(v.y for v in pts)
        verts=[v for v in pts if abs(v.y-lo)<1e-5]
        x=sum(v.x for v in verts)/len(verts);y=sum(v.z for v in verts)/len(verts)
        center=sc.lids.xyz((x,y,1.707))
        r=max(math.hypot(v.x-x,v.z-y) for v in pts)
        gaps=[]
        for i in range(360):
            a=i*math.pi/180
            d=Vector((math.cos(a),0,math.sin(a)))
            b=ray(belt.tree,center,d)
            p=ray(pulley.tree,center+d*(r+.010),-d)
            if b is not None and p is not None:
                gaps.append((b-p).dot(d))
        contact=[h for h in gaps if -.0025<=h<=.0025]
        result.append(dict(pulley=pulley.name,outer_diameter_mm=mm(2*r),
                           rays_within_2_5mm_at_1_degree_intervals=len(contact),
                           minimum_signed_radial_gap_mm=mm(min(gaps)),geometric_wrap_detected=len(contact)>=12))
    return result


def hose_ends():
    results=[]
    for n,points in (('Upper',[(-.290,.713,1.829),(-.195,.713,1.595)]),
                     ('Lower',[(.286,.354,1.830),(.173,.462,1.636)])):
        hose=part('Radiator'+n+'Hose','Coolant_'+n+'MouldedHose')[0]
        unions=[s for s in sc.assets.values() if s.name.startswith('Coolant_'+n+'HoseUnion')]
        for index,pos in enumerate(points):
            p=sc.lids.xyz(pos)
            mate=min(unions,key=lambda u:u.tree.find_nearest(p)[3])
            centre_distance=mate.tree.find_nearest(p)[3]
            # A point on the centreline of a pierced radiator union lies in air.
            # Measure all around that bore. A solid engine-side spigot instead
            # has an end face immediately adjacent to the hose section.
            if index==0:
                adjacent=(-.290,.714,1.792) if n=='Upper' else (.286,.356,1.794)
                axis=(sc.lids.xyz(adjacent)-p).normalized()
                u=Vector((1,0,0));u=(u-axis*u.dot(axis)).normalized()
                v=axis.cross(u)
                walls=[]
                for i in range(32):
                    a=i*math.tau/32
                    hit=ray(mate.tree,p,u*math.cos(a)+v*math.sin(a))
                    if hit is not None: walls.append((hit-p).length)
                bore_radius=.013 if n=='Upper' else .011
                geometry=dict(kind='open radiator-side union',clocked_radial_samples=len(walls),
                              measured_bore_radius_mm=[mm(min(walls)),mm(max(walls))],
                              geometry_passed=len(walls)==32 and min(walls)>=.92*bore_radius and max(walls)<=1.01*bore_radius)
            else:
                geometry=dict(kind='engine-side spigot end face',geometry_passed=centre_distance<=.0025)
            results.append(dict(name=hose.name,vehicle_m=pos,mate=mate.name,union=geometry,
                        centre_to_hose_surface_mm=mm(hose.tree.find_nearest(p)[3]),
                        centre_to_mate_surface_mm=mm(mate.tree.find_nearest(p)[3]),
                        hose_union_surfaces_intersect=bool(hose.tree.overlap(mate.tree))))
    return results


def main():
    src=Path(bpy.data.filepath)
    if src.name!='Ashford64-Stage3.blend': raise ValueError('Load the assembled Ashford64-Stage3.blend')
    for ob in bpy.context.scene.objects:
        if ob.type=='MESH':
            surface=sc.Surface(ob)
            sc.assets[surface.name]=surface
    report=dict(blend=src.name,sha256=sha256(src.read_bytes()).hexdigest(),
        poses='Supported propped 62-degree bonnet and installed harness. Metric dimensions from evaluated author meshes.',
        sizes_vehicle_xyz_mm={g:bounds_vehicle(part(g)) for g in ('ValveCover','AirFilter','AirboxLid','HeatShield')},
        airbox=test_airbox(),tool=wrench(),radiator_filler=filler(),belt_radial_check=belt(),coolant_hose_joints=hose_ends(),
        hardware_validation='No tracked hand, controller, applied torque, socket drive backlash, mechanism deflection or Quest frame timing was measured.')
    report['passed']=(
        all(g['unobstructed_after_departure'] for g in report['airbox']['release_sequence'].values())
        and not report['airbox']['filter_extraction']['last_contact_after_departure_mm']
        and report['tool']['passed'] and report['radiator_filler']['genuine_opening']
        and not report['radiator_filler']['cap_lift']['last_contact_after_departure_mm']
        and all(p['geometric_wrap_detected'] for p in report['belt_radial_check'])
        and all(h['centre_to_hose_surface_mm']<1.0 and h['union']['geometry_passed'] and h['hose_union_surfaces_intersect'] for h in report['coolant_hose_joints']))
    dest=HERE.parents[2]/'Screenshots/Workshop/AshfordStageThree/Powertrain-checks.json'
    dest.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('Powertrain audit',report['passed'],dest)
    if not report['passed']:raise ValueError('See the measurements and contacts in Powertrain-checks.json')


if __name__=='__main__':
    main()
