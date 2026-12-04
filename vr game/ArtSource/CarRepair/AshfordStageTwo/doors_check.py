"""Audit individual door parts before export grouping. Run on the unmerged scene.

blender -b Ashford64-Stage0.blend -P doors_check.py -- <report.json>
The Stage Two build can call audit() after doors.build() and before joining objects.
"""
import json
import math
import sys
from pathlib import Path

import bpy
import bmesh
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.dont_write_bytecode=True
sys.path.insert(0, str(Path(__file__).resolve().parent))
import doors


class Geometry:
    def __init__(self, objects, transform=None):
        self.points, faces = [], []
        for ob in objects:
            start=len(self.points)
            matrix=ob.matrix_world if transform is None else transform @ ob.matrix_world
            self.points.extend(matrix @ vertex.co for vertex in ob.data.vertices)
            ob.data.calc_loop_triangles()
            faces.extend(tuple(start+i for i in face.vertices) for face in ob.data.loop_triangles)
        self.tree=BVHTree.FromPolygons(self.points,faces)

    def intersections(self, other):
        return len(self.tree.overlap(other.tree))

    def sampled_gap_mm(self, other):
        if self.intersections(other): return 0
        distance=min(min(other.tree.find_nearest(p)[3] for p in self.points),
                     min(self.tree.find_nearest(p)[3] for p in other.points))
        return round(1000*distance,3)


def _vertices(ob):
    return [ob.matrix_world @ v.co for v in ob.data.vertices]


def _hinge_error(ob, pivot):
    points=_vertices(ob)
    # Round barrels/shafts are symmetric about their true axis even after the
    # mesh origin is moved for export. Use their bounding centres.
    return 1000*math.hypot(*[(min(p[i] for p in points)+max(p[i] for p in points))*.5-pivot[i]
                             for i in range(2)])


def _seal_topology(ob):
    bm=bmesh.new()
    bm.from_mesh(ob.data)
    bm.verts.ensure_lookup_table()
    todo=[bm.verts[0]] if len(bm.verts) else []
    seen=set(todo)
    while todo:
        v=todo.pop()
        for edge in v.link_edges:
            other=edge.other_vert(v)
            if other not in seen:
                todo.append(other)
                seen.add(other)
    manifold=all(e.is_manifold for e in bm.edges)
    # One connected closed torus has Euler characteristic 0. A capped sweep
    # ending on itself instead of wrapping would have characteristic 2.
    answer={"connected":len(seen)==len(bm.verts),"closed_manifold":manifold,
            "euler_characteristic":len(bm.verts)-len(bm.edges)+len(bm.faces)}
    bm.free()
    return answer


def _shut_line(scene, side):
    prefix="Body_DoorR"+side+"_Hinge__Shut"
    objects=[o for o in scene if o.name.startswith(prefix)]
    added=Geometry(objects)
    lip=Geometry([next(o for o in objects if o.name.endswith("ShutLip"))])
    post=Geometry([bpy.data.objects["BIW_"+side+"_B_Outer"]])
    mounts={}
    for ob in objects:
        if "ShutFlange" in ob.name:
            geo=Geometry([ob])
            mounts[ob.name]={"post_gap_mm":geo.sampled_gap_mm(post),"lip_gap_mm":geo.sampled_gap_mm(lip)}
    # Exact 1152 x 768 projection of the 30 cm inspection camera. Mirror the
    # finished optical rays through the vehicle midplane for the opposite door.
    cam=Vector((-1.156147242,.274385214,.852307379))
    aim=Vector((-.858004868,.304199457,.837400258))
    forward=(aim-cam).normalized()
    right=-forward.cross(Vector((0,0,1))).normalized()
    up=forward.cross(right).normalized()
    focal=math.tan(math.radians(51/2))
    rays={}
    scene_eval=bpy.context.evaluated_depsgraph_get()
    def cast(px,py):
        origin=cam.copy()
        ray=(forward+right*((px/1152-.5)*3*focal)+up*((.5-py/768)*2*focal)).normalized()
        if side=="R":
            origin.x=-origin.x
            ray.x=-ray.x
        return bpy.context.scene.ray_cast(scene_eval,origin,ray)
    for px,py in ((615,440),(615,502)):
        hit,point,_,_,ob,_=cast(px,py)
        rays[f"{px},{py}"]={"first_hit":ob.name if hit else None,
                            "point_blender_m":[round(float(v),6) for v in point] if hit else None}
    crop_hits={}
    for px in range(580,651):
        for py in range(360,560):
            hit,_,_,_,ob,_=cast(px,py)
            face=ob.name if hit else "background"
            crop_hits[face]=crop_hits.get(face,0)+1
    allowed={"DoorF"+side+"_OuterSkin","DoorR"+side+"_OuterSkin",prefix+"Lip"}
    moving={}
    for which in ("F","R"):
        key=which+side
        pivot=Vector(doors.PIVOTS[key])
        parts=[o for o in scene if o.name.startswith("Door"+key+"_")]
        sign=1 if side=="L" else -1
        samples={}
        stop=64 if which=="F" else 61
        for angle in sorted({0,1,3,stop,*range(5,stop,5)}):
            rotate=(Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(sign*angle),4,"Z")
                    @ Matrix.Translation(-pivot))
            samples[str(angle)]=Geometry(parts,rotate).intersections(added)
        moving[key]=samples
    passed=(len(mounts)==3 and all(max(m.values())<.20 for m in mounts.values())
            and set(crop_hits)==allowed and all(r["first_hit"]==prefix+"Lip" for r in rays.values())
            and all(n==0 for v in moving.values() for n in v.values()))
    return {"passed":passed,"camera_pixels":rays,"camera_pixel_crop_580_650_by_360_559":crop_hits,
            "folded_clip_mount_sampled_gaps_mm":mounts,
            "all_moving_door_meshes_to_return_sweep_triangle_pairs":moving}


def audit():
    scene=[ob for ob in bpy.context.scene.objects if ob.type=="MESH"]
    objects={ob.name:ob for ob in scene}
    checks={}
    failures=[]
    for key in doors.DOORS:
        name="Door"+key
        body="Body_"+name
        side=key[1]
        s=-1 if side=="L" else 1
        pick=lambda prefix:[o for o in scene if o.name.startswith(prefix)]
        trim=pick((name+"_Card__",name+"_Armrest__",name+"_InsideRelease__",name+"_WindowCrank__"))
        moving=pick(name+"_")
        added=[o for o in moving if "__" in o.name]
        rigid=[o for o in scene if o.name.startswith(("BIW_"+side+"_","Body_OuterRocker"+side,
                    "Underbody_R"+side+"_Wheelhouse","BIW_Floor_tunnel","BIW_Cowl_toe_board",
                    "BIW_Rear_seat_bulkhead","BIW_Parcel_shelf"))]
        rigid.extend(objects["BIW_"+end+"_opening_flange_"+str(s)] for end in ("Front","Rear"))
        seal=pick(body+"_Seal__")
        striker=pick(body+"_Striker__")
        if not trim:
            raise ValueError("Door audit requires the individual unmerged door parts")
        card_geom=Geometry(trim)
        shell_geom=Geometry(rigid+seal)
        neighbor="Door"+("R" if key[0]=="F" else "F")+side+"_"
        near_geom=Geometry(pick(neighbor))
        added_geom=Geometry(added)
        closed={"added_parts_to_jamb_seal_triangle_pairs":added_geom.intersections(shell_geom),
                "card_to_adjacent_closed_door_triangle_pairs":card_geom.intersections(near_geom)}
        gaps={}
        for label,host in (("b_post",pick("BIW_"+side+"_B_")),("sill",pick("BIW_"+side+"_Sill_")),
                           ("aperture_seal",seal)):
            gaps[label]=card_geom.sampled_gap_mm(Geometry(host))

        pivot=Vector(doors.PIVOTS[key])
        swing={}
        for deg in (0,10,25,45,64 if key[0]=="F" else 61):
            rot=Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(-s*deg),4,"Z") @ Matrix.Translation(-pivot)
            geom=Geometry(trim,rot)
            swing[str(deg)]={"jamb_and_seal":geom.intersections(shell_geom),
                             "adjacent_closed_door":geom.intersections(near_geom)}

        seal_metrics={o.name:_seal_topology(o) for o in seal}
        pins=[objects[name+"_HingePin1"],objects[name+"_HingePin2"]]
        knuckles=pick((name+"_Panel__Knuckle",body+"_Hinge__Knuckle"))
        axis=max(_hinge_error(o,pivot) for o in pins+knuckles)
        moving_knuckles=Geometry(pick(name+"_Panel__Knuckle"))
        fixed_knuckles=Geometry(pick(body+"_Hinge__Knuckle"))
        shaft=Geometry(pins)
        hinges={"max_pin_or_knuckle_axis_error_mm":round(axis,5),
                "moving_knuckles_to_fixed_knuckles_triangle_pairs":moving_knuckles.intersections(fixed_knuckles),
                "knuckles_to_pin_triangle_pairs":Geometry(knuckles).intersections(shaft)}
        post=Geometry([objects["BIW_"+side+("_A_Outer" if key[0]=="F" else "_B_Outer")]])
        hinge_seats={o.name:Geometry([o]).sampled_gap_mm(post) for o in pick(body+"_Hinge__Leaf")}
        mount=Geometry([objects[body+"_Striker__Anchor"]])
        strike_host=Geometry(pick("BIW_"+side+("_B_" if key[0]=="F" else "_Dogleg_")))
        jaw=Geometry(pick(name+"_Latch__"))
        ret=Geometry([objects[name+"_Panel__HemmedInnerReturn"]])
        jaw_plate=Geometry([objects[name+"_Latch__MouthHousing"]])
        striker_metrics={"jaw_to_body_striker_triangle_pairs":jaw.intersections(Geometry(striker)),
                 "jaw_to_striker_bow_sampled_gap_mm":jaw.sampled_gap_mm(Geometry([objects[body+"_Striker__Bow"]])),
                 "jamb_mount_to_post_sampled_gap_mm":mount.sampled_gap_mm(strike_host),
                 "latch_housing_to_door_return_sampled_gap_mm":jaw_plate.sampled_gap_mm(ret)}

        if (any(closed.values()) or any(v for a in swing.values() for v in a.values())
            or any(v<=0 for v in gaps.values()) or axis>.01
            or any(hinges[k] for k in hinges if k.endswith("pairs"))
            or any(v>.2 for v in hinge_seats.values()) or striker_metrics["jaw_to_body_striker_triangle_pairs"]
            or striker_metrics["jamb_mount_to_post_sampled_gap_mm"]>.2
            or striker_metrics["latch_housing_to_door_return_sampled_gap_mm"]>.2
            or any(not m["connected"] or not m["closed_manifold"] or m["euler_characteristic"]!=0
                   for m in seal_metrics.values())):
            failures.append(key)
        original=[o for o in moving if "__" not in o.name]
        # These are pre-existing, approved skin/arch/sash-to-structure contacts.
        # Identifying them separately prevents a false all-clear on the full car.
        inherited={}
        fixed_meshes={o.name:Geometry([o]) for o in rigid}
        for ob in original:
            old_geom=Geometry([ob])
            hits={n:count for n,g in fixed_meshes.items() if (count:=old_geom.intersections(g))}
            if hits: inherited[ob.name]=hits
        checks[key]={"pivot_blender_m":list(doors.PIVOTS[key]),"group_names":sorted({doors.group(o.name) for o in moving}),
                 "trim_mesh_count":len(trim),"closed":closed,"closed_trim_sampled_clearance_mm":gaps,
                 "trim_opening_sweep_triangle_pairs":swing,"hinges":hinges,"fixed_hinge_leaf_mount_gaps_mm":hinge_seats,
                 "striker":striker_metrics,"aperture_weatherstrip_topology":seal_metrics,
                 "inherited_stage0_shell_jamb_triangle_pairs":inherited}
    shut_lines={side:_shut_line(scene,side) for side in ("L","R")}
    failures.extend("B-post "+side for side,test in shut_lines.items() if not test["passed"])
    return {"passed":not failures,"failed_doors":failures,"doors":checks,"b_post_shut_line":shut_lines}


def run(path):
    result=audit()
    target=Path(path)
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(json.dumps(result,indent=2),encoding="utf-8")
    if not result["passed"]:
        raise AssertionError("Door fitting audit failed: "+", ".join(result["failed_doors"]))
    return result


if __name__=="__main__":
    if "DoorFL_Card__Backing" not in bpy.data.objects: doors.build()
    run(sys.argv[sys.argv.index("--")+1])
