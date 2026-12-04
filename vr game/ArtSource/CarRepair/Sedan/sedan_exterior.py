"""Rebuild the sedan's cabin aperture, mirror shells, bumper ducts and pressed shut lines."""
import math

import bmesh
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree

from sedan_wheels import finish


def cut_plane(bm, faces, point, normal):
    edges = {e for f in faces for e in f.edges}
    verts = {v for e in edges for v in e.verts}
    bmesh.ops.bisect_plane(bm, geom=faces + list(edges) + list(verts),
                           plane_co=point, plane_no=normal, dist=.000002)


def clear_cabin(bm, glass):
    # The scan is one connected object, including a complete ghost dashboard,
    # seats, rear-view mirror and an inner roof. Keep the outer envelope.
    # Ray-test actual triangles. A scan n-gon's median may sit off its surface.
    bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>3
                                   and -.99<f.calc_center_median().y<1.82 and f.calc_center_median().z>.30])
    tree = BVHTree.FromBMesh(bm)
    remove = []
    for f in bm.faces:
        if f.material_index == glass:
            remove.append(f)
            continue
        p = f.calc_center_median()
        if not (-.98 < p.y < 1.81 and p.z > .31):
            continue
        if p.z < .95 and abs(p.x) > .675:
            continue
        side = 1 if p.x >= 0 else -1
        top = tree.ray_cast((p.x, p.y, 2), (0, 0, -1))[0]
        flank = tree.ray_cast((side*1.2, p.y, p.z), (-side, 0, 0))[0]
        if ((top is None or abs(top.z-p.z) > .001) and
                (flank is None or abs(flank.x-p.x) > .001)):
            remove.append(f)
    bmesh.ops.delete(bm, geom=remove, context="FACES")

    # Re-tessellate the six traced openings on orderly rings. The windshield
    # and backlight are sampled from above; doors from their exterior face.
    def pane(outline, project, outward):
        rim = []
        for a,b in zip(outline, outline[1:]+outline[:1]):
            n = math.ceil((b-a).length/.046)
            rim.extend(a.lerp(b, i/n) for i in range(n))
        centre = sum(outline, Vector((0,0))) / len(outline)
        def surface(p):
            source, direction = project(p)
            hit = tree.ray_cast(source,direction)[0]
            if hit is None or hit.z < .97:
                raise ValueError("Window lies outside the shell at " + str(tuple(p)))
            return bm.verts.new(hit)
        centre_vertex = surface(centre)
        previous = None
        for r in range(1,8):
            ring = [surface(centre.lerp(q,r/7)) for q in rim]
            for j,v in enumerate(ring):
                k = (j+1) % len(ring)
                points = [centre_vertex,v,ring[k]] if previous is None else [previous[j],v,ring[k],previous[k]]
                face = bm.faces.new(points)
                face.normal_update()
                if face.normal.dot(outward) < 0:
                    face.normal_flip()
                face.material_index = glass
                face.smooth = True
            previous = ring

    def top_view(p):
        return (p.x,p.y,2),(0,0,-1)
    for front,screen in [(True,[(112,720),(137,608),(341,608),(362,718),(347,727),
                               (299,735),(241,739),(180,735),(133,730)]),
                         (False,[(115,189),(145,165),(189,149),(239,140),(285,150),
                                 (322,163),(357,189),(340,269),(131,272)])]:
        outline=[Vector(((u-240)/220,(528-v)/220)) for u,v in screen]
        if front:
            # The hood cut removes the tip of the source mask. Terminate at
            # the cowl instead of sampling the floor through the open bay.
            cut_y = -.88995
            clipped = []
            for a,b in zip(outline,outline[1:]+outline[:1]):
                if a.y >= cut_y:
                    clipped.append(a)
                if (a.y < cut_y) != (b.y < cut_y):
                    clipped.append(a.lerp(b,(cut_y-a.y)/(b.y-a.y)))
            outline = clipped
        pane(outline,top_view,Vector((0,0,1)))
    windows = [[(350,153),(386,124),(438,91),(483,74),(529,68),(557,67),(536,145),(411,151)],
               [(586,67),(649,67),(698,74),(719,86),(750,108),(776,132),(777,138),(577,144)]]
    for sign in (-1,1):
        def side_view(p):
            return (sign*1.2,p.x,p.y),(-sign,0,0)
        for window in windows:
            outline=[Vector(((u-528)/220,.8+(200-v)/220)) for u,v in window]
            pane(outline,side_view,Vector((sign,0,0)))


def inside(xy, outline):
    # The traced openings are convex. Accept either winding.
    x,y = xy
    values = [(b.x-a.x)*(y-a.y)-(b.y-a.y)*(x-a.x)
              for a,b in zip(outline,outline[1:]+outline[:1])]
    return min(values) >= -.000001 or max(values) <= .000001


def remove_mirror_scan(bm, sign):
    # Split at the local tangent of the doorskin and remove the old nacelle
    # and stalk. The new mounting foot covers this cut.
    faces = [f for f in bm.faces if any(sign*v.co.x > .63 and -.85 < v.co.y < -.43
                                         and .93 < v.co.z < 1.15 for v in f.verts)]
    normal = Vector((sign,0,.51))
    point = Vector((sign*.706,0,1.0))
    cut_plane(bm,faces,point,normal)
    remove = []
    for f in bm.faces:
        p = f.calc_center_median()
        if -.83 < p.y < -.45 and .938 < p.z < 1.15 and (p-point).dot(normal) > -.000002:
            remove.append(f)
    bmesh.ops.delete(bm,geom=remove,context="FACES")


def press_shut_lines(bm, slot):
    # A narrow U-shaped press in the original side skin: independent crease
    # edges, a recessed floor and UV-interpolated painted shoulders.
    paths = [
        [(-.807,1.017),(-.838,.899),(-.834,.654),(-.818,.401),
         (-.786,.328),(-.742,.312),(.583,.312),(.638,.337),(.696,.432),
         (.752,.582),(.890,.743),(1.010,.851),(1.070,.965),(1.118,1.069)],
        [(.162,1.052),(.139,.909),(.119,.690),(.109,.460),(.094,.312)]]
    for sign in (-1,1):
        def side_face(f):
            p = f.calc_center_median()
            return sign*p.x > .64 and -.99 < p.y < 1.22 and .23 < p.z < 1.09 and f.material_index == 0
        # Every stroke is finite in the panel projection. Cut its end planes
        # first so offsets stop cleanly at each corner or beltline.
        for path in paths:
            for a,b in zip(path,path[1:]):
                a,b = Vector(a),Vector(b)
                d = b-a
                tangent = d.normalized()
                n = Vector((-tangent.y,tangent.x))
                def candidates():
                    result=[]
                    for f in bm.faces:
                        if not side_face(f): continue
                        yz = [Vector((v.co.y,v.co.z))-a for v in f.verts]
                        along=[v.dot(tangent) for v in yz]
                        across=[v.dot(n) for v in yz]
                        if min(along)<d.length+.007 and max(along)>-.007 and min(across)<.009 and max(across)>-.009:
                            result.append(f)
                    return result
                for pos,direction in [(a,tangent),(b,tangent)]+[(a+n*w,n) for w in [-.0045,-.0013,.0013,.0045]]:
                    cut_plane(bm,candidates(),(0,pos.x,pos.y),(0,direction.x,direction.y))
        segments=[(Vector(a),Vector(b)) for path in paths for a,b in zip(path,path[1:])]
        def distance(co):
            p=Vector((co.y,co.z))
            nearest=10.
            for a,b in segments:
                delta=b-a
                t=min(1,max(0,(p-a).dot(delta)/delta.length_squared))
                nearest=min(nearest,(p-(a+delta*t)).length)
            return nearest
        side_faces=[f for f in bm.faces if side_face(f)]
        for f in side_faces:
            if distance(f.calc_center_median()) < .00145:
                f.material_index=slot
        for v in {v for f in side_faces for v in f.verts}:
            dist=distance(v.co)
            if dist < .0045:
                v.co.x -= sign*.0055*min(1,(.0045-dist)/.0032)


def cut_bumper_duct(bm, sign, slot):
    # The outline follows the trapezoidal lower opening around the scanned
    # bumper. Measure each lip against the shell before cutting out the foil.
    outline=[Vector(p) for p in [(.412,.311),(.435,.292),(.735,.285),(.762,.306),
                                  (.760,.448),(.741,.468),(.475,.446),(.460,.433)]]
    tree=BVHTree.FromBMesh(bm)
    for a,b in zip(outline,outline[1:]+outline[:1]):
        faces=[f for f in bm.faces if any(.35<sign*v.co.x<.81 and v.co.y < -1.79
                                           and .255<v.co.z<.50 for v in f.verts)]
        cut_plane(bm,faces,(sign*a.x,0,a.y),(sign*(b.y-a.y),0,a.x-b.x))
    remove=[f for f in bm.faces if (p:=f.calc_center_median()).y < -1.79
            and inside((sign*p.x,p.z),outline)]
    bmesh.ops.delete(bm,geom=remove,context='FACES')
    center=sum(outline,Vector((0,0)))/len(outline)
    def lip_y(x,z):
        hit=tree.ray_cast((sign*x,-3,z),(0,1,0))[0]
        return hit.y if hit else -2.04
    def design_y(x):
        # Sweep of the bumper, independent of the old recess' ragged bottom.
        return -2.14+.31*(x-.41)+.87*(x-.41)**2
    boundary=[]
    for a,b in zip(outline,outline[1:]+outline[:1]):
        n=math.ceil((a-b).length/.018)
        boundary.extend(a.lerp(b,j/n) for j in range(n))
    def make_ring(inset,offset,source_lip=False):
        ring=[]
        for q in boundary:
            p=q.lerp(center,inset)
            y=lip_y(q.x,q.y)-.0003 if source_lip else design_y(p.x)+offset
            ring.append(bm.verts.new((sign*p.x,y,p.y)))
        return ring
    def wall(vertices,aim):
        f=bm.faces.new(vertices)
        f.normal_update()
        if f.normal.dot(aim)<0: f.normal_flip()
        f.material_index=slot
        return f
    rings=[make_ring(0,0,True), make_ring(.045,.024), make_ring(.14,.105)]
    for outer,inner in zip(rings,rings[1:]):
        for j in range(len(outer)):
            k=(j+1)%len(outer)
            aim=Vector((sign*(center.x-boundary[j].x),-.02,center.y-boundary[j].y))
            wall([outer[j],outer[k],inner[k],inner[j]],aim)
    wall(rings[-1],Vector((0,-1,0)))
    # Horizontal aerofoil sections have thickness and span into both returns.
    for z in (.325,.359,.393,.422):
        ends=[]
        for a,b in zip(outline,outline[1:]+outline[:1]):
            if min(a.y,b.y)<z<max(a.y,b.y):
                ends.append(a.x+(b.x-a.x)*(z-a.y)/(b.y-a.y))
        low,high=min(ends),max(ends)
        old=None
        for j in range(9):
            x=low+(high-low)*j/8
            y=design_y(x)+.038
            section=[bm.verts.new((sign*x,y+dy,z+dz)) for dy,dz in
                     [(0,.003),(.004,.006),(.030,.010),(.035,.006),(.005,-.003)]]
            if old:
                for k in range(5):
                    m=(k+1)%5
                    face=bm.faces.new((old[k],section[k],section[m],old[m]))
                    face.material_index=slot
                    face.normal_update()
                    if (face.calc_center_median()-Vector((face.calc_center_median().x,y+.015,z+.003))).dot(face.normal)<0:
                        face.normal_flip()
            old=section


def refit_shell(body):
    mesh=body.data
    glass=next(i for i,m in enumerate(mesh.materials) if m.name.startswith("Cabin glass"))
    panel=len(mesh.materials)
    mesh.materials.append(finish("Panel reveal",(.019,.022,.025),.08,.66))
    vent=len(mesh.materials)
    mesh.materials.append(finish("Intake graphite",(.040,.047,.053),.15,.49))
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.000008)
    for sign in (-1,1): remove_mirror_scan(bm,sign)
    clear_cabin(bm,glass)
    press_shut_lines(bm,panel)
    for sign in (-1,1): cut_bumper_duct(bm,sign,vent)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def add_door_mirrors(root):
    group=bpy.data.objects.new("Exterior fittings",None)
    bpy.context.collection.objects.link(group)
    group.parent=root
    materials=[finish("Exterior polymer",(.024,.029,.035),.04,.52),
               finish("Mirror cap",(.033,.048,.076),.46,.28),
               finish("Mirror silver",(.57,.66,.71),.96,.09)]
    for sign,side in [(1,"left"),(-1,"right")]:
        bm=bmesh.new()
        # Stalk: a wide rubber gasket, a moulded mounting foot and a tapered arm.
        def ring(points):
            return [bm.verts.new((sign*x,y,z)) for x,y,z in points]
        def bridge(a,b,material):
            for j in range(len(a)):
                k=(j+1)%len(a)
                f=bm.faces.new((a[j],a[k],b[k],b[j])); f.material_index=material; f.smooth=True
        old=None
        for x,y,z,ry,rz in [(.694,-.670,1.001,.070,.044),(.710,-.671,1.000,.068,.040),
                             (.729,-.657,.996,.037,.023),(.765,-.629,1.001,.025,.020),
                             (.800,-.612,1.019,.029,.023)]:
            current=ring([(x-.49*rz*math.sin(a),y+ry*math.cos(a),z+rz*math.sin(a))
                          for i in range(24) for a in [math.tau*i/24]])
            if old: bridge(old,current,0)
            else: bm.faces.new(tuple(reversed(current)))
            old=current
        bm.faces.new(old)
        # Pressed body-colour cover over an underslung polymer section, a rounded
        # rear lip, and a slightly convex lens recessed in the rear opening.
        old=None
        for y,w,h,zc,material in [(-.711,.004,.003,1.044,1),(-.709,.032,.020,1.045,1),(-.695,.072,.039,1.044,1),
                                    (-.666,.094,.052,1.046,1),(-.623,.100,.053,1.048,1),
                                    (-.592,.097,.050,1.048,1),(-.585,.094,.048,1.048,0),
                                    (-.585,.084,.039,1.048,0),(-.590,.082,.037,1.048,0),
                                    (-.588,.064,.029,1.048,2),(-.586,.036,.017,1.048,2)]:
            points=[]
            for i in range(40):
                a=math.tau*i/40
                u=math.copysign(abs(math.cos(a))**.77,math.cos(a))
                v=math.copysign(abs(math.sin(a))**.77,math.sin(a))
                points.append((.827+w*u,y+.028*u*w/.10,zc+h*v-.010*u*w/.10))
            current=ring(points)
            if old:
                for j in range(len(old)):
                    k=(j+1)%len(old)
                    face=bm.faces.new((old[j],old[k],current[k],current[j]))
                    face.material_index=0 if material==1 and math.sin(math.tau*(j+.5)/40)<-.66 else material
                    face.smooth=True
            else:
                bm.faces.new(current).material_index=1
            old=current
        bm.faces.new(old).material_index=2
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        mesh=bpy.data.meshes.new("Door mirror "+side)
        bm.to_mesh(mesh);bm.free()
        for material in materials: mesh.materials.append(material)
        obj=bpy.data.objects.new(mesh.name,mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent=group
