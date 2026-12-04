"""Two folding bonnet stays assembled in the vehicle's metre frame (+Z toward the grille)."""
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

def blender_point(p):
    return Vector((-p[0],-p[2],p[1]))

def elbow(base, top, length):
    line=top-base
    mid=(top+base)/2
    side=Vector((0,-line.z,line.y)).normalized()
    return mid+side*math.sqrt(max(0,length*length-line.length_squared/4))

def make_hinges(guide, pieces, dark, bright):
    links=[]
    fixed=[]
    moving=[]
    def shape(name, vertices, faces, material):
        mesh=bpy.data.meshes.new(name)
        mesh.from_pydata([blender_point(p) for p in vertices],[],faces)
        bm=bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.materials.append(material)
        mesh.update()
        obj=bpy.data.objects.new(name,mesh)
        bpy.context.collection.objects.link(obj)
        return obj

    def extrusion(name, outline, offset, material):
        n=len(outline)
        verts=outline+[Vector(p)+Vector(offset) for p in outline]
        faces=[tuple(range(n)),tuple(reversed(range(n,2*n)))]
        faces.extend((i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n))
        return shape(name,verts,faces,material)

    def axle(name,center,half_width,radius,material,sides=20):
        x,y,z=center
        ring=[(x-half_width,y+radius*math.cos(i*math.tau/sides),z+radius*math.sin(i*math.tau/sides)) for i in range(sides)]
        return extrusion(name,ring,(2*half_width,0,0),material)

    def lever(name,a,b,thickness,radius,bore,material,end_radius=None):
        axis=(b-a).normalized()
        cross=Vector((0,-axis.z,axis.y))
        outline=[]
        for end,begin,eye_radius in ((a,math.pi/2,radius),(b,-math.pi/2,end_radius or radius)):
            for i in range(13):
                t=begin+i*math.pi/12
                pt=end+eye_radius*(math.cos(t)*axis+math.sin(t)*cross)
                pt.x-=thickness/2
                outline.append(pt)
        bar=extrusion(name,outline,(thickness,0,0),material)
        for center in (a,b):
            cutter=axle("Bore cutter",center,thickness,bore,material)
            bpy.context.view_layer.objects.active=bar
            cut=bar.modifiers.new("Pin bore","BOOLEAN")
            cut.object=cutter
            cut.operation='DIFFERENCE'
            bpy.ops.object.modifier_apply(modifier=cut.name)
            bpy.data.objects.remove(cutter,do_unlink=True)
        return bar

    def join(target, objects):
        bpy.ops.object.select_all(action='DESELECT')
        for obj in [target]+objects:obj.select_set(True)
        bpy.context.view_layer.objects.active=target
        bpy.ops.object.join()

    for sign,label in ((-1,'L'),(1,'R')):
        x=.554*sign
        base=Vector((x,.833,1.158))
        top=Vector((x,.936,1.192))
        knuckle=elbow(base,top,.241)
        offset=Vector((sign*.016,0,0))
        lower=lever('Bonnet hinge lower '+label,base,knuckle,.011,.023,.0076,bright)
        upper=lever('Bonnet hinge upper '+label,knuckle+offset,top+offset,.012,.022,.0076,bright,end_radius=.0125)
        # Fixed pedestal forms a transverse folded box against the wheel tub.
        corners=[(x+sign*.018,.814,1.110),(x+sign*.018,.845,1.110),
                 (x+sign*.018,.849,1.177),(x+sign*.018,.837,1.194),
                 (x+sign*.018,.809,1.188)]
        fixed.append(extrusion("Wing hinge pedestal",corners,(sign*.080,0,0),dark))
        fixed.append(axle("Body shoulder pin",base+offset*.6,.019,.007,dark))
        fixed.append(axle("Body pivot head",base-offset*.65,.004,.013,bright,6))
        # The riveted middle joint spans the gap between the two stamped plates.
        join(lower,[axle("Elbow pivot",knuckle+offset*.5,.019,.007,dark),
                    axle("Elbow rivet head",knuckle-offset*.65,.0035,.012,dark)])
        moving.append(axle("Bonnet shoulder pin",top+offset*1.35,.016,.007,dark))
        moving.append(axle("Bonnet pivot head",top+offset*.39,.0035,.012,dark,6))
        # Vertical ear and its flange seat against the curved underside of the bonnet.
        outer=x+sign*.031
        footprint=[]
        for depth in (1.138,1.245):
            roof=guide.ray_cast((-outer,-depth,2),(0,0,-1))[0].z
            footprint.append((outer,roof-.010,depth))
        moving.append(extrusion("Bonnet mounting ear",[(outer,.922,1.177),(outer,.922,1.206),
                    footprint[1],footprint[0]],(sign*.007,0,0),dark))
        for depth in (1.150,1.228):
            cx=x+sign*.021
            height=guide.ray_cast((-cx,-depth,2),(0,0,-1))[0].z
            cap=[(cx+.024*math.cos(i*math.tau/12),height-.013,depth+.014*math.sin(i*math.tau/12)) for i in range(12)]
            moving.append(extrusion("Bonnet attachment flange",cap,(0,.006,0),dark))
            head=[(cx+.008*math.cos(i*math.tau/6),height-.018,depth+.008*math.sin(i*math.tau/6)) for i in range(6)]
            moving.append(extrusion("Bonnet flange bolt",head,(0,.0055,0),bright))
        pieces.extend([lower,upper])
        links.append((lower,upper,base,knuckle,top,offset))
    join(next(p for p in pieces if p.name=='Engine bay inner panels'),fixed)
    join(next(p for p in pieces if p.name=='Bonnet reinforcement'),moving)
    return links

def animate_preview(hood, links):
    # GLB viewers use the same physical hinge axis and rigid link lengths as the prefab.
    pivot=Vector((0,1.009,.845))
    animated=[hood]+[obj for pair in links for obj in pair[:2]]
    for obj in animated:
        obj.rotation_mode='XYZ'
    for frame,deg in ((i, min(i,124-i)) for i in range(125)):
        angle=math.radians(deg)
        rot=Matrix.Rotation(-angle,3,'X')
        def pose(obj,p,q,rotation):
            br=Matrix.Rotation(-rotation,3,'X')
            obj.location=blender_point(q)-br@blender_point(p)
            obj.rotation_euler.x=-rotation
            obj.keyframe_insert(data_path="location",frame=frame)
            obj.keyframe_insert(data_path="rotation_euler",frame=frame)
        pose(hood,pivot,pivot,angle)
        for lower,upper,base,k,top,offset in links:
            t=pivot+rot@(top-pivot)
            e=elbow(base,t,(k-base).length)
            def delta(a,b):
                return math.atan2(a.z*b.y-a.y*b.z,a.dot(b))
            pose(lower,base,base,delta(k-base,e-base))
            pose(upper,k,e,delta(top-k,t-e))
    # glTF groups equally named NLA tracks into one clip across objects.
    for obj in animated:
        data=obj.animation_data
        action=data.action
        data.action=None
        track=data.nla_tracks.new()
        track.name="Bonnet open and close"
        track.strips.new(track.name,0,action)
    bpy.context.scene.frame_start=0
    bpy.context.scene.frame_end=124
    bpy.context.scene.frame_set(0)
