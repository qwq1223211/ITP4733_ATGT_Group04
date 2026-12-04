"""Run with blender -b Ashford64-Stage2.blend --python-exit-code 1 -P optics_check.py.

An alternative input is the approved Stage 0 blend. In that case only the optics
are built in memory. An optional path following -- overrides the JSON destination.
"""
import json
import hashlib
import math
import re
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parents[2]
sys.dont_write_bytecode = True
sys.path.insert(0,str(HERE))
import optics


def world(v):
    return Vector((v[0],-v[2],v[1]))


def mm(metres):
    return round(1000*metres,2)


def shoot(ob, origin, direction):
    inverse = ob.matrix_world.inverted()
    hit,p,n,_ = ob.ray_cast(inverse@origin, inverse.to_3x3()@direction)
    if hit:
        return ((ob.matrix_world@p-origin).dot(direction),
                (inverse.transposed().to_3x3()@n).normalized().dot(-direction))


def external_hit(scene, origin, direction):
    hits = [(hit[0],o.name) for o in scene if (hit:=shoot(o,origin,direction))]
    return min(hits)[1] if hits else None


def glass(ob, expected):
    assert ob.data.materials[0].name==expected,(ob.name,expected)
    mat=ob.data.materials[0]
    surface=mat.node_tree.nodes.get("Principled BSDF")
    normal=surface.inputs["Normal"].links[0].from_node
    texture=normal.inputs["Color"].links[0].from_node
    assert normal.type=="NORMAL_MAP" and normal.space=="TANGENT" and texture.image.colorspace_settings.name=="Non-Color"
    assert 0<surface.inputs["Alpha"].default_value<1 and texture.image.packed_file
    uv=ob.data.uv_layers.active
    coords=np.array([v.uv[:] for v in uv.data])
    assert np.allclose(coords.min(axis=0),[0,0]) and np.allclose(coords.max(axis=0),[1,1])
    # Inspect the optical skin after triangulation, including original n-gon end caps.
    # Edge returns face sideways and do not form part of the projected optical field.
    ob.data.calc_loop_triangles()
    direction=1 if "TailLens" in ob.name else -1
    for face in ob.data.loop_triangles:
        if face.area>1e-9 and face.normal.y*direction>.5:
            a,b,c=coords[list(face.loops)]
            determinant=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
            assert abs(determinant)>1.e-10,(ob.name,face.index)
    return expected


def headlamp_caps(ob, bowl):
    # Baseline signatures cover only the seven rolled face points per station.
    # Coordinates are rounded to one micrometre before hashing.
    expected={"Body_LHeadlightLens0":"2321bf07f7725b44","Body_LHeadlightLens1":"5e168f54831eafa8",
              "Body_RHeadlightLens0":"f2aad1191a8397f3","Body_RHeadlightLens1":"1cff57d788f0a44b"}
    vertices=ob.data.vertices
    encoded=b"".join(struct.pack("<3i",*(round(c*1.e6) for c in v.co))
                     for v in vertices if v.index%9 not in (0,8))
    digest=hashlib.sha256(encoded).hexdigest()[:16]
    assert digest==expected[ob.name],ob.name
    thickness=[vertices[first+a].co.y-vertices[first+b].co.y for first in range(0,len(vertices),9)
               for a,b in ((0,1),(8,7))]
    caps=[f for f in ob.data.polygons if len(f.vertices)==9]
    assert len(caps)==2 and min(thickness)>.00149,ob.name
    for cap in caps:
        yz=[vertices[i].co.yz.copy() for i in cap.vertices]
        # For a simple polygon its nonadjacent segments never cross or touch.
        # Expand the 2D AABBs by 10 nm to catch nearly coincident endpoints.
        edges=list(zip(yz,yz[1:]+yz[:1]))
        for i,(a,b) in enumerate(edges):
            for j,(c,d) in enumerate(edges[i+2:],i+2):
                if i==0 and j==len(edges)-1:
                    continue
                if any(max(min(a[k],b[k]),min(c[k],d[k])) > min(max(a[k],b[k]),max(c[k],d[k]))+1e-8
                       for k in range(2)):
                    continue
                assert ((b-a).cross(c-a)*(b-a).cross(d-a)>0 or
                        (d-c).cross(a-c)*(d-c).cross(b-c)>0),(ob.name,cap.index,i,j)
    # The outer retaining rim seats the lens. Inner reflector sections must stay clear.
    bowl.data.calc_loop_triangles()
    inner=[t.vertices[:] for t in bowl.data.loop_triangles if t.polygon_index>=28]
    optical=BVHTree.FromPolygons([v.co.copy() for v in bowl.data.vertices],inner,all_triangles=True)
    assert not optical.overlap(geometry(ob)[0]),ob.name
    return dict(simpleEndCaps=len(caps),minimumRolledLipThicknessMm=mm(min(thickness)),
                visibleSurfaceMatchesStage1=True,innerReflectorIntersections=0)


def removed_pose():
    """Read the Unity inspection pose so changing it requires repeating the audit."""
    script=(PROJECT/"Assets/AshfordStageTwo/StageTwoDisplay.cs").read_text(encoding="utf-8-sig")
    section=re.search(r'pose\s*==\s*Pose\.Removed\s*&&\s*n\.StartsWith\("LampFrontLInner"[^{}]+\)\s*\{([^{}]+)',script)
    assert section,"Expected Unity removed-pose branch for LampFrontLInner"
    body=section.group(1)
    def vector(name):
        values=re.search(name+r'\s*=\s*new\s+Vector3\(([^)]+)\)',body).group(1)
        return [float(v.strip().rstrip("f")) for v in values.split(",")]
    assert re.search(r'axis\s*=\s*Vector3\.up',body)
    pivot,shift=vector("pivot"),vector("shift")
    angle=float(re.search(r'angle\s*=\s*([-\d.]+)',body).group(1))
    p,d=world(pivot),world(shift)
    matrix=Matrix.Translation(p+d)@Matrix.Rotation(math.radians(angle),4,'Z')@Matrix.Translation(-p)
    return matrix,dict(pivotXYZ=pivot,shiftXYZ=shift,yawDegrees=angle)


def geometry(ob, pose=None, below=None):
    matrix=ob.matrix_world if pose is None else pose@ob.matrix_world
    points=[matrix@v.co for v in ob.data.vertices]
    ob.data.calc_loop_triangles()
    faces=[f.vertices[:] for f in ob.data.loop_triangles
           if below is None or all(points[i].z<=below for i in f.vertices)]
    tree=BVHTree.FromPolygons(points,faces,all_triangles=True)
    return tree,[points[i] for i in sorted({i for f in faces for i in f})]


def relation(a,b):
    ta,pa=a
    tb,pb=b
    pairs=len(ta.overlap(tb))
    gap=0 if pairs else min(min(tb.find_nearest(p)[3] for p in pa),min(ta.find_nearest(p)[3] for p in pb))
    return dict(intersectingTrianglePairs=pairs,vertexToSurfaceGapMm=mm(gap))


def socket(objects):
    name="LampFrontLReceiver_"
    base=world((-.457,.791,1.897))
    axis=world((.093,0,-.013)).normalized()
    across=world((0,1,0)).cross(axis)
    depth=shoot(objects[name+"SealRubber"],base+axis*.008,-axis)[0]-.008
    first=shoot(objects[name+"BlackHousing"],base+axis*.008,-axis)
    assert not first or first[0]-.008>=depth-.0001
    pins=[mm(shoot(objects[name+"ContactBrass"],base+axis*.008+across*u,-axis)[0]-.008)
          for u in (-.007,.007)]
    assert abs(depth-.019)<.0001 and pins==[5,5]
    case=geometry(objects[name+"BlackHousing"])
    # Separate the lower mounting foot and screw from the shroud's upper latch ridge.
    bracket=geometry(objects[name+"BrightBezel"],below=.786)
    lamp=objects["LampFrontLInner_BlackHousing"]
    transform,parameters=removed_pose()
    assembled=relation(case,geometry(lamp))
    removed=relation(case,geometry(lamp,transform))
    fixing=relation(bracket,geometry(objects["BIW_Radiator_tie"]))
    support=relation(bracket,case)
    assert assembled["intersectingTrianglePairs"] and fixing["intersectingTrianglePairs"] and support["intersectingTrianglePairs"]
    assert not removed["intersectingTrianglePairs"] and removed["vertexToSurfaceGapMm"]>300
    return dict(datum15VehicleXYZ=[-.457,.791,1.897],socketRecessMm=mm(depth),pinRecessMm=pins,
                fixedSupportToRadiatorTie=fixing,fixedSupportToReceiver=support,
                fixedCarrierToLampHousingAssembled=assembled,fixedCarrierToLampHousingRemoved=removed,
                removedPose=parameters,scope="Mesh contacts and inspection pose only. A loose harness plug, wiring, electrical continuity and XR removal are outside this measurement.")


def audit():
    objects={o.name:o for o in bpy.context.scene.objects if o.type=="MESH" and not o.name.startswith("Cut_")}
    forward=world((0,0,-1))
    front,rear=[],[]
    for side,s in (("L",-1),("R",1)):
        for j,(name,cx,cy,w,h) in enumerate((
                ("Inner",.457,.7305,.190,.131),("Outer",.662,.7305,.190,.131),
                ("Corner",.8005,.7138,.065,.172))):
            part="LampFront"+side+name
            corner=j==2
            ob=objects[f"Body_{side}CornerLens" if corner else f"Body_{side}HeadlightLens{j}"]
            material=glass(ob,"LampAmberFlutedGlass" if corner else "LampClearFlutedGlass")
            assert abs(ob.dimensions.x-w)<.0001 and abs(ob.dimensions.z-h)<.0006
            facing=[]
            for u in (-.35,0,.35):
                for v in (-.29,0,.29):
                    p=world((s*(cx+u*w),cy+v*h,2.65))
                    assert external_hit(objects.values(),p,forward)==ob.name,(ob.name,u,v)
                    facing.append(shoot(ob,p,forward)[1])
            assert min(facing)>.18
            p=world((s*cx,cy,2.65))
            cap=shoot(objects[part+"_BrightBezel"],p,forward)[0]-shoot(ob,p,forward)[0]
            capsule=shoot(objects[part+"_BulbCapsule"],p,forward)[0]-shoot(ob,p,forward)[0]
            bowl=objects[part+("_AmberBacking" if corner else "_ReflectorAlloy")]
            gaps=[]
            for v in (.43,.12):
                p=world((s*cx,cy+v*h,2.65))
                gaps.append(mm(shoot(bowl,p,forward)[0]-shoot(ob,p,forward)[0]))
            assert 0<cap<capsule and 0<gaps[0]<gaps[1],(part,gaps)
            front.append(dict(group=part,material=material,widthHeightMm=[mm(ob.dimensions.x),mm(ob.dimensions.z)],
                              passedExteriorRays=len(facing),minimumFaceNormalDot=round(min(facing),4),
                              rimToInnerReflectorDepthsBehindLensMm=gaps,tipBehindLensMm=mm(cap),
                              capsuleBehindLensMm=mm(capsule)))
            if not corner:
                front[-1]["lensGeometry"]=headlamp_caps(ob,bowl)
        for i,(cx,glass_name,backing) in enumerate(((.400,"Reverse","ReflectorAlloy"),(.5125,"Red","RedBacking"),
                                                  (.6515,"Red","RedBacking"),(.7775,"Amber","AmberBacking"))):
            depths,dots=[],[]
            for j,cy in enumerate((.717,.793)):
                ob=objects[f"Body_{side}TailLens{i}{j}"]
                glass(ob,"Lamp"+glass_name+"FlutedGlass")
                p=world((s*cx,cy,-3.1))
                hits=sorted((hit[0],o.name) for o in objects.values() if (hit:=shoot(o,p,-forward)))
                assert hits[0][1]==ob.name and hits[1][1]=="LampRear"+side+"_"+backing,(ob.name,hits[:3])
                depths.append(mm(hits[1][0]-hits[0][0]))
                dots.append(round(shoot(ob,p,-forward)[1],4))
            assert min(depths)>1 and min(dots)>.85
            rear.append(dict(side=side,columnFromCentre=i+1,colour=glass_name,lowerUpperBackingDepthMm=depths,
                             lowerUpperFaceNormalDot=dots))
    image=bpy.data.images.get(optics.TEXTURE.name)
    pixels=np.empty(len(image.pixels),dtype=np.float32)
    image.pixels.foreach_get(pixels)
    normals=2*pixels.reshape((-1,4))[:,:3]-1
    extrema=[[round(float(v),4) for v in f(normals,axis=0)] for f in (np.min,np.max)]
    error=float(np.max(np.abs(np.linalg.norm(normals,axis=1)-1)))
    assert max(extrema[0][0:2])<-.15 and min(extrema[1][0:2])>.15 and extrema[0][2]>.72 and error<.012
    return dict(front=front,rearByColumn=rear,receiver=socket(objects),
                tangentNormalMap=dict(image=image.name,size=list(image.size),xyzMinMax=extrema,
                                      maxUnitLengthError=round(error,5),verifiedLensUVLayers=len(front)+2*len(rear)))


if __name__=="__main__":
    if "LampFrontLReceiver_BlackHousing" not in bpy.data.objects:
        optics.build()
    report=audit()
    destination=Path(sys.argv[sys.argv.index("--")+1]) if "--" in sys.argv else (
        PROJECT/"Screenshots/Workshop/AshfordStageTwo/Optics-checks.json")
    destination.parent.mkdir(parents=True,exist_ok=True)
    destination.write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
    print("OPTICS AUDIT PASSED",destination)
