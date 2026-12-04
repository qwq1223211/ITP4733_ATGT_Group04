"""Bake closed-body wash contact meshes from the sealed Ashford Stage 4 authoring file."""
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import struct
import sys
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE=Path(__file__).resolve().parent
PROJECT=HERE.parents[2]
STAGE=HERE.parent/'AshfordStageFour'
TARGET=PROJECT/'Assets/CarRepair/Resources/AshfordWash.ashfordwash'
EVIDENCE=PROJECT/'Screenshots/Workshop/AshfordService/Wash-bake.json'
ZONE_NAMES=('Left flank','Right flank','Nose','Tail','Bonnet','Roof','Boot')

def vehicle(v):return Vector((v.x,v.z,-v.y))

def is_exterior(name,group):
    return (group.startswith(('Door','Wheel','FrontWing','Wiper','LampFront','LampRear','Glass_')) or
            group in ('BodyFixedPanels','BodyInWhite','BootFixed','BootMoving','HoodMoving','HoodFixed','FrontBumper',
                      'RearBumper','WindscreenGaskets','Grille','BodyWheelhouses'))

def is_paint_object(name):
    return (name.startswith(('Body_FrontFender','Body_FrontArch','Body_RearArch','Body_RearQuarter','Body_OuterRocker',
          'Door','Body_FrontHeader','Body_FrontLowerTie','Body_FrontValance','Body_RearValance','Body_RearLightPanel',
          'Body_LRearCornerReturn','Body_RRearCornerReturn','Body_FrontBumper','Body_RearBumper',
          'Deck_TrailingReturn','BIW_')) or
          name in ('Hood_OuterPressing','Deck_OuterPressing','BonnetFixed_ScuttleBridge','BootFixed_BacklightBridge'))

def atlas_paint(o,tri):
    mesh=o.data; poly=mesh.polygons[tri.polygon_index]
    if mesh.materials[poly.material_index].name!='S4_Coachwork' or not is_paint_object(o.name):return False
    # The five registered exterior paint projections own these UV rectangles.
    # All non-paint Coachwork swatches, including under-hood primer, live in the lower right.
    uv=mesh.uv_layers.active.data[tri.loops[0]].uv
    return uv.y>348/2048 or uv.x<1040/2048

def prepare_scene(groups):
    points=[]; faces=[]; face_data=[]; ranges=[]
    for o in sorted(bpy.context.scene.objects,key=lambda s:s.name):
        if o.type!='MESH' or o.hide_render:continue
        mesh=o.data;mesh.calc_loop_triangles()
        offset=len(points); first=len(faces); normal=o.matrix_world.to_3x3().inverted().transposed()
        points.extend(vehicle(o.matrix_world@v.co) for v in mesh.vertices)
        external=is_exterior(o.name,groups[o.name])
        for t in mesh.loop_triangles:
            faces.append(tuple(offset+i for i in t.vertices))
            face_data.append((o,t.index,external,external and atlas_paint(o,t)))
        ranges.append((o,first,len(faces),normal))
    return points,faces,face_data,ranges,BVHTree.FromPolygons(points,faces,all_triangles=True)

def owner(o,groups):
    group=groups[o.name]
    if group.startswith('Door'):
        return group if group.endswith(('_Glass','_QuarterGlass')) else group[:6]+'_Panel'
    if group.startswith('Wiper') and group.endswith(('Arm','Blade')):return group
    if group in ('HoodMoving','BootMoving'):return group
    return ''

def exposed_faces(tree):
    # Detect narrow uncovered slivers (between brightwork, paint lips and the
    # grille) even when the original production triangle's centre is hidden.
    up=Vector((0,1,0)); seen=set(); step=.014
    corners=[Vector((x,y,z)) for x in (-1,1) for y in (-.03,1.55) for z in (-2.35,2.15)]
    directions=[up]+[Vector((math.cos(k*math.tau/12),slope,math.sin(k*math.tau/12))).normalized()
                      for slope in (0,.45) for k in range(12)]
    for d in directions:
        u=Vector((1,0,0)) if d==up else d.cross(up).normalized()
        v=u.cross(d).normalized()
        ta=[p.dot(u) for p in corners];tb=[p.dot(v) for p in corners]
        cols=math.ceil((max(ta)-min(ta))/step);rows=math.ceil((max(tb)-min(tb))/step)
        origin=d*(max(p.dot(d) for p in corners)+.15)+u*(min(ta)+step*.41)+v*(min(tb)+step*.39)
        for col in range(cols):
            start=origin+u*(col*step)
            for row in range(rows):
                face=tree.ray_cast(start+v*(row*step),-d,8)[2]
                if face is not None:seen.add(face)
    return seen

def validate_rays(meshes,full,meta):
    vertices=[]; triangles=[]; flags=[]
    for key,items in meshes.items():
        for tri in items:
            at=len(vertices);vertices.extend(v[:3] for v in tri)
            triangles.append((at,at+1,at+2));flags.append(not key.startswith(('#','!')))
    baked=BVHTree.FromPolygons(vertices,triangles,all_triangles=True)
    counts=defaultdict(int);issues=defaultdict(int);max_error=0.
    def cast(origin,direction):
        nonlocal max_error
        axis=Vector(direction).normalized()
        p,_,src,_=full.ray_cast(Vector(origin),axis,8)
        q,_,actual,_=baked.ray_cast(Vector(origin),axis,8)
        expected=src is not None and meta[src][3]
        painted=actual is not None and flags[actual]
        counts['rays']+=1
        if expected:counts['visible_paint_hits']+=1
        elif src is None:counts['clear_background']+=1
        else:counts['nonpaint_first_hits']+=1
        if painted!=expected:
            issues[('wrong_paint_' if painted else 'missing_paint_')+(meta[src][0].name if src is not None else 'sky')]+=1
        elif painted:
            error=(p-q).length
            if error>.0005:issues['position_'+meta[src][0].name]+=1
            max_error=max(max_error,error)
    for ix in range(39):
        x=-.96+1.92*(ix+.317)/39
        for iz in range(81):
            z=-2.39+4.57*(iz+.271)/81
            cast((x,2.5,z),(0,-1,0))
        for iy in range(35):
            y=.11+1.52*(iy+.791)/35
            for sign in (-1,1):cast((x,y,sign*3.1),(0,0,-sign))
    for iz in range(81):
        z=-2.39+4.57*(iz+.39)/81
        for iy in range(35):
            y=.11+1.52*(iy+.57)/35
            for sign in (-1,1):
                cast((sign*1.63,y,z),(-sign,0,0))
                cast((sign*1.63,y+.23,z+.21),(-sign,-.24,-.18))
    return dict(counts=counts,max_matching_paint_position_error_mm=round(max_error*1000,5),mismatches=issues)

def build():
    path=Path(bpy.data.filepath);assembly=json.loads((STAGE/'assembly.json').read_text())
    digest=hashlib.sha256(path.read_bytes()).hexdigest()
    assert digest==assembly['sourceSHA256']
    groups={r['name']:r['group'] for r in assembly['sources']}
    points,faces,meta,ranges,tree=prepare_scene(groups)
    meshes=defaultdict(list); source_counts=defaultdict(int); kept=set()
    exposed=exposed_faces(tree)
    for o,first,end,normal_transform in ranges:
        if first==end:continue
        external=meta[first][2]
        if not external and not any(i in exposed for i in range(first,end)):continue
        # Keep neighboring coplanar patches of partially masked production triangles.
        # The actual trim still blocks the gun, and the original depth buffer hides the film underneath.
        near_vertices={j for i in range(first,end) if i in exposed for j in faces[i]} 
        for i in range(first,end):
            _,tri_id,_,painted=meta[i]
            a,b,c=(points[k] for k in faces[i])
            n=(b-a).cross(c-a)
            if n.length_squared<1.e-18:continue
            n.normalize()
            center=(a+b+c)/3
            # Primary outside viewpoints also reject the reverse face of thin
            # closed stampings, even if it has inherited the paint material.
            directions=[Vector((0,1,0)),Vector((1 if center.x>0 else -1,0,0)),
                        Vector((0,0,1 if center.z>0 else -1)),n]
            visible=i in exposed or (any(j in near_vertices for j in faces[i]) and (n.dot(center-Vector((0,.61,-.06)))>-.006 or not painted))
            for axis in (() if visible or not external else directions):
                if n.dot(axis)<.13:continue
                if axis.dot(center-Vector((0,.61,-.06)))<-.005:continue
                if tree.ray_cast(center+axis*.0001,axis,6)[0] is None:
                    visible=True;break
            # The underside becomes available to tool casts when the hood is open.
            underside=o.name in ('Hood_OuterPressing','Hood_DrawnInnerPanel') and not painted
            # The thickness face of a pressed door and the mating shut lip
            # can be seen through the thin panel gap at an oblique angle.
            shut_face=o.name.startswith('Door') and o.name.endswith('_OuterSkin') and abs(n.z)>.88
            if not visible and not underside and not shut_face and 'Hinge__ShutLip' not in o.name:continue
            # Service hardware seen through a grille slot blocks spray while
            # the bonnet is closed. Its service interaction owns later motion.
            wash_only=not external or groups[o.name].startswith('Wiper')
            tag=('' if painted else '!' if wash_only else '#')+owner(o,groups)
            if painted:kept.add(i);source_counts[o.name]+=1
            tri=o.data.loop_triangles[tri_id]
            # Preserve split shading normals for the road film and its 1.2mm shader lift.
            vals=[]
            for li,vi in zip(tri.loops,faces[i]):
                norm=vehicle(normal_transform@o.data.corner_normals[li].vector).normalized()
                vals.append(tuple(points[vi])+tuple(norm))
            meshes[tag].append(vals)
    assert len(kept)>1000 and any('Roof_skin' in n for n in source_counts)
    def hit(origin,direction):
        p,n,i,d=tree.ray_cast(Vector(origin),Vector(direction).normalized(),9.)
        if i is None or i not in kept:return None
        return p,n,meta[i][0].name
    # Generate repeatable outside-in samples on actual visible paint, avoiding
    # wheels, headlight glass, bumper rubber, the grille, glazing and wheel gaps.
    zone_points=[];first_surface={}
    for zone in range(7):
        candidates=[]
        if zone<4:
            side=zone<2
            sign=(-1,1,1,-1)[zone]
            axis=Vector((sign,0,0) if side else (0,0,sign))
            for col in range(37):
                along=(-2.13+4.12*col/36 if side else -.80+1.60*col/36)
                for row in range(30):
                    y=.35+row*.023
                    origin=(axis*3.3)+(Vector((0,y,along)) if side else Vector((along,y,0)))
                    res=hit(origin,-axis)
                    if not res:continue
                    p,n,name=res
                    if side and abs(p.x)<.65 or not side and abs(p.z)<1.64 or n.dot(axis)<.25:continue
                    candidates.append((p,axis,name))
        else:
            meshname=('Hood_OuterPressing','BIW_Roof_skin','Deck_OuterPressing')[zone-4]
            coords=[vehicle(bpy.data.objects[meshname].matrix_world@v.co) for v in bpy.data.objects[meshname].data.vertices]
            for row in range(13):
                z=min(v.z for v in coords)+(max(v.z for v in coords)-min(v.z for v in coords))*(.12+.76*row/12)
                for col in range(17):
                    x=min(v.x for v in coords)+(max(v.x for v in coords)-min(v.x for v in coords))*(.12+.76*col/16)
                    res=hit((x,2.8,z),(0,-1,0))
                    if res and res[2]==meshname:candidates.append((res[0],Vector((0,1,0)),meshname))
        assert candidates,(ZONE_NAMES[zone],source_counts)
        # Spread targets over the reachable surface instead of accumulating on one edge.
        mean=sum((p for p,_,_ in candidates),Vector())/len(candidates)
        selected=[min(candidates,key=lambda pt:(pt[0]-mean).length_squared)]
        while len(selected)<(10 if zone<4 else 15):
            next_point=max(candidates,key=lambda v:min((v[0]-q[0]).length_squared for q in selected))
            if min((next_point[0]-q[0]).length for q in selected)<.060:break
            selected.append(next_point)
        assert len(selected)>=5,(zone,len(selected))
        first_surface[ZONE_NAMES[zone]]=sorted({n for _,_,n in selected})
        zone_points.append(selected)
    # The baked file contains Unity vehicle coordinates, independent of imported
    # FBX transforms and the orientation of the spawned workshop instance.
    validation=validate_rays(meshes,tree,meta)
    print('INDEPENDENT RAYS',validation,flush=True)
    assert not validation['mismatches'] and validation['max_matching_paint_position_error_mm']<.01,validation
    out=bytearray(b'AW01')+bytes.fromhex(digest)
    def number(n):out.extend(struct.pack('<i',n))
    def vec(v):out.extend(struct.pack('<fff',*v))
    def string(s):b=s.encode('utf8');number(len(b));out.extend(b)
    number(len(meshes))
    counts={}
    for tag,triangles in sorted(meshes.items()):
        keyed={};index=[]
        for tri in triangles:
            for vertex in tri:
                if vertex not in keyed:keyed[vertex]=len(keyed)
                index.append(keyed[vertex])
        string(tag);number(len(keyed))
        for v in keyed:out.extend(struct.pack('<ffffff',*v))
        number(len(index))
        for i in index:number(i)
        kind='Wash-only occluder' if tag.startswith('!') else 'Tool shell' if tag.startswith('#') else 'Paint'
        label=kind+' / '+(tag.lstrip('!#') or 'Fixed')
        counts[label]=dict(vertices=len(keyed),triangles=len(index)//3)
    for selected in zone_points:
        number(len(selected))
        for pt,axis,name in selected:vec(pt);vec(axis)
    if not TARGET.exists() or TARGET.read_bytes()!=out:TARGET.write_bytes(out)
    EVIDENCE.parent.mkdir(parents=True,exist_ok=True)
    EVIDENCE.write_text(json.dumps(dict(source=path.name,source_sha256=digest,file_sha256=hashlib.sha256(out).hexdigest(),
        method='Final exterior coachwork UV regions, outward visibility from a 14 mm raster in 25 directions, plus the original adjoining seam triangles. Closed-car nonpaint surfaces block the spray. Render and contact meshes copy source coordinates directly; the mud shader applies its 1.2 mm visual depth bias.',
        sections=counts,painted_sources=source_counts,zone_samples={ZONE_NAMES[i]:len(s) for i,s in enumerate(zone_points)},
        verified_first_surface=first_surface,independent_rays=validation),indent=2),encoding='utf8')
    print('BAKED',TARGET,counts,[(ZONE_NAMES[i],len(s)) for i,s in enumerate(zone_points)],flush=True)
if __name__=='__main__':build()
