"""Paired, coaxial bonnet hinges. Coordinates below are in the sedan's metre frame."""
import math

import bmesh
import bpy
from mathutils import Vector, kdtree
from mathutils.bvhtree import BVHTree


def _part(name, parent, material, points, faces, bevel=0):
    # Store the vertices in their parent's frame. Moving leaves are rigid
    # children of the existing gameplay hinge, fixed leaves belong to the car.
    local = parent.matrix_world.inverted()
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([local @ Vector(p) for p in points], [], faces)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES")
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    mesh.materials.append(bpy.data.materials[material])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    return obj


def _sections(name, parent, mat, rings, bevel=0, cap_first=True, cap_last=True):
    n = len(rings[0])
    faces = []
    if cap_first:
        faces.append(tuple(reversed(range(n))))
    for row in range(len(rings)-1):
        for i in range(n):
            j = (i+1) % n
            faces.append((row*n+i, row*n+j, (row+1)*n+j, (row+1)*n+i))
    if cap_last:
        faces.append(tuple(range((len(rings)-1)*n, len(rings)*n)))
    return _part(name, parent, mat, [v for ring in rings for v in ring], faces, bevel)


def _strap(name, parent, mat, x, gauge, stations):
    # Constant-gauge punched strip with a varying width in its bending plane.
    rings = []
    for i, (y,z,r) in enumerate(stations):
        last = stations[max(0, i-1)]
        nxt = stations[min(len(stations)-1, i+1)]
        tangent = Vector((nxt[0]-last[0], nxt[1]-last[1])).normalized()
        dy, dz = -tangent.y*r, tangent.x*r
        rings.append([(x-gauge/2,y-dy,z-dz), (x+gauge/2,y-dy,z-dz),
                      (x+gauge/2,y+dy,z+dz), (x-gauge/2,y+dy,z+dz)])
    return _sections(name,parent,mat,rings,.0006)


def _bearing(name,parent,mat,x,y,z,depth,outer,bore=0):
    def circle(ax,r):
        return [(ax,y+r*math.cos(i*math.tau/32),z+r*math.sin(i*math.tau/32)) for i in range(32)]
    a,b=x-depth/2,x+depth/2
    if not bore:
        return _sections(name,parent,mat,[circle(a,outer),circle(b,outer)],.00025)
    rings = [circle(a,outer),circle(b,outer),circle(b,bore),circle(a,bore)]
    faces = [(j*32+i,j*32+(i+1)%32,((j+1)%4)*32+(i+1)%32,((j+1)%4)*32+i)
             for j in range(4) for i in range(32)]
    return _part(name,parent,mat,[p for ring in rings for p in ring],faces,.00018)


def _underside(obj):
    tree = BVHTree.FromPolygons([obj.matrix_world @ v.co for v in obj.data.vertices],
                                [f.vertices[:] for f in obj.data.polygons])
    def hit(x,y):
        point = tree.ray_cast((x,y,.86),(0,0,1),.24)[0]
        if point is None:
            raise ValueError(f"{obj.name} has no hinge attachment surface at {(x,y)}")
        return point.z
    return hit


def _hex_bolt(name,parent,x,y,contact_z):
    rings = []
    for z,r in [(contact_z+.0005,.0063),(contact_z-.002,.0063),
                (contact_z-.002,.0053),(contact_z-.0055,.0053)]:
        rings.append([(x+r*math.cos(i*math.tau/6),y+r*math.sin(i*math.tau/6),z) for i in range(6)])
    return _sections(name,parent,"Zinc plated steel",rings,.00022)


def _hold_hardpoints(obj):
    # A salvage dent can buckle the unsupported skin between attachments. The
    # mounting flanges stay clamped to their original hardpoints in both states.
    keys = obj.data.shape_keys.key_blocks
    for base,damaged in zip(keys["Basis"].data,keys["SalvageDamage"].data):
        x,y,z = obj.matrix_world @ base.co
        distance = max((abs(abs(x)-.650)-.135)/.085,
                       (abs(y+1.054)-.260)/.25, (.90-z)/.09)
        if distance < 1:
            t = max(0.,distance)
            damaged.co = base.co.lerp(damaged.co, t*t*(3.-2.*t))


def _salvage_clearance(root,hood,shell,liner):
    # These three sheet-metal pieces follow the damaged front apron. The
    # upper duct still seats against the stationary radiator at its throat.
    supports = ("Headlamp upper tie panel", "Radiator duct upper")
    for part in root.children_recursive:
        if not part.name.startswith(supports):
            continue
        part.shape_key_add(name="Basis")
        damage = part.shape_key_add(name="SalvageDamage")
        for v in damage.data:
            x,y,z = part.matrix_world @ v.co
            dent = math.exp(-((x+.56)/.47)**2-((y+1.92)/.50)**2)
            if part.name == "Radiator duct upper":
                t = max(0.,min(1.,(-y-1.925)/.17))
                dent *= t*t*(3.-2.*t)
            v.co += Vector((.145,.255,-.143))*dent

    # Fade the independent diagonal buckle into the bonnet's folded seam.
    # Its rim follows the same crush displacement as the adjacent fixed panel.
    basis,damage = (hood.data.shape_keys.key_blocks[k] for k in ("Basis","SalvageDamage"))
    rim = {i for p in hood.data.polygons if abs(p.normal.z)<.1 for i in p.vertices}
    edge = kdtree.KDTree(len(rim))
    for i in rim:
        p = basis.data[i].co
        edge.insert((p.x,p.y,0),i)
    edge.balance()
    for b,d in zip(basis.data,damage.data):
        distance = edge.find((b.co.x,b.co.y,0))[2]
        t = max(0.,min(1.,(distance-.018)/.120))
        rim_dz = (d.co.y-b.co.y)*(-.143/.255)
        buckle = d.co.z-b.co.z-rim_dz
        d.co.z = b.co.z+rim_dz+buckle*t*t*(3.-2.*t)

    # Surveyed rigid contact patches at the coil bank and left radiator tank.
    # Match the adjacent fender and its liner wherever the second patch meets
    # the hem. The original crushed silhouette is retained outside the patches.
    stops = [(-.109,-1.610,.235,.230,.067), (-.461,-1.926,.197,.154,.025)]
    for part in [hood,shell,liner]:
        if part is None:
            continue
        for v in part.data.shape_keys.key_blocks["SalvageDamage"].data:
            x,y,z = part.matrix_world @ v.co
            rise = 0.
            for cx,cy,width,length,height in stops:
                radius = math.hypot((x-cx)/width,(y-cy)/length)
                t = max(0.,min(1.,(radius-.40)/.60))
                rise = max(rise,height*(1.-3.*t*t+2.*t*t*t))
            v.co.z += rise*max(0.,min(1.,(z-.54)/.12))
            if part != hood and z>.72:
                # Leave running clearance for the folded lip at the bent fender.
                clearance = .005 if part == liner else .002
                v.co.x -= clearance*math.exp(-((x+.632)/.076)**2-((y+1.407)/.120)**2)


def build_hinges(root):
    hinge = next(o for o in root.children if o.name == "HoodHinge")
    hood = next(o for o in hinge.children if o.name == "HoodPanel")
    shell = next(o for o in root.children if o.name == "BodyShell")
    # The rear cut is a curve, not a transverse straight line. Its outer
    # corners extend to y=-.857. Put the pivot behind these corners so the
    # folded edge clears the fender return as well as the parked wipers.
    pin_y, pin_z = -.845, 1.009
    axis = Vector((0,pin_y,pin_z))
    for obj in hinge.children:
        obj.location += hinge.location-axis
    hinge.location = axis
    bpy.context.view_layer.update()
    _hold_hardpoints(hood)
    _hold_hardpoints(shell)
    liner = next((o for o in root.children if o.name == "Shell_Liner"), None)
    if liner is not None:
        _hold_hardpoints(liner)
    _salvage_clearance(root,hood,shell,liner)
    hood_z = _underside(hood)
    fender_z = _underside(shell)

    for sign,side in [(1,"L"),(-1,"R")]:
        def label(name):
            return "Bonnet hinge "+side+" "+name
        x = sign*.650

        # A folded saddle contacts the actual underside of the fixed fender.
        # The open upper face avoids a coplanar metal face on the painted skin.
        outline = [(.707,-.977),(.731,-.977),(.738,-.970),(.738,-.913),
                   (.731,-.906),(.707,-.906),(.703,-.913),(.703,-.970)]
        flange = [[(sign*u,y,fender_z(sign*u,y)-drop) for u,y in outline] for drop in [0,.007]]
        _sections(label("fender flange"),root,"Hub casting",flange,cap_first=False)
        sections = []
        for u,y,z,half_len in [(.639,-.840,.947,.014),(.665,-.840,.949,.014),
                               (.688,-.864,.954,.016),(.703,-.907,.973,.016),
                               (.719,-.942,fender_z(sign*.719,-.942)-.008,.019)]:
            sections.append([(sign*u,y-half_len,z-.007),(sign*u,y+half_len,z-.007),
                             (sign*u,y+half_len,z+.006),(sign*u,y-half_len,z+.006)])
        _sections(label("fender pedestal"),root,"Hub casting",sections,.0015)
        for y in [-.965,-.918]:
            _hex_bolt(label("fender fastener"),root,sign*.723,y,fender_z(sign*.723,y)-.007)

        # Two fixed cheeks straddle the moving eye. The same steel pin passes
        # through all three genuine bores on the X axis.
        for dx in [-.0084,.0084]:
            cheek_x = x+dx
            _strap(label("clevis cheek"),root,"Hub casting",cheek_x,.004,
                   [(-.839,.947,.010),(-.838,.973,.008),
                    (-.840,.990,.0055),(-.844,1.004,.0043)])
            _bearing(label("clevis eye"),root,"Hub casting",cheek_x,pin_y,pin_z,
                     .004,.0065,.00345)
        _bearing(label("pivot pin"),root,"Zinc plated steel",x,pin_y,pin_z,.022,.00345)
        for dx in [-.0115,.0115]:
            _bearing(label("rivet head"),root,"Zinc plated steel",x+dx,pin_y,pin_z,
                     .0020,.0054)

        _bearing(label("moving eye"),hinge,"Satin aluminium",x,pin_y,pin_z,
                 .008,.0066,.00345)
        _strap(label("gooseneck"),hinge,"Zinc plated steel",x,.0072,
               [(-.842,1.004,.0038),(-.834,.994,.0042),(-.830,.984,.0045),
                (-.834,.975,.0050),(-.849,.965,.0055),(-.879,.957,.0074),
                (-.918,.957,.0080),(-.974,.956,.0081),(-1.022,.958,.0078),
                (-1.055,.963,.0071),(-1.082,.974,.0062),(-1.098,.978,.0053)])

        # Drawn reinforcement spreads the two bonnet bolts into the underside.
        # Each row follows the curved skin, so the hem stays attached throughout
        # the swing without flattening or altering the painted hood surface.
        cx,cy=sign*.627,-1.127
        contour=[(-.88,-.81),(-.48,-1.),(.57,-1.),(.94,-.72),(1.,.42),
                 (.68,.92),(.23,1.),(-.59,.91),(-1.,.45),(-1.,-.49)]
        stamp=[]
        for scale,drop in [(1.,0.),(.93,.002),(.80,.0025),(.66,.0105),(.30,.0105)]:
            ring=[]
            for u,v in contour:
                px,py=cx+sign*u*.047*scale,cy+v*.137*scale
                ring.append((px,py,hood_z(px,py)-drop))
            stamp.append(ring)
        _sections(label("hood reinforcement"),hinge,"Underbody graphite",stamp,cap_first=False)
        shoe=[(-.016,-.057),(.010,-.057),(.017,-.047),(.017,.046),
              (.010,.057),(-.010,.057),(-.017,.048),(-.017,-.047)]
        rings=[]
        for drop in [.007,.014]:
            rings.append([(x+sign*u,cy+v,hood_z(x+sign*u,cy+v)-drop) for u,v in shoe])
        _sections(label("bonnet shoe"),hinge,"Satin aluminium",rings,.0007)
        for y in [cy-.039,cy+.039]:
            _hex_bolt(label("bonnet bolt"),hinge,x,y,hood_z(x,y)-.014)
