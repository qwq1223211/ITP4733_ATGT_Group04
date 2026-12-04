"""Four-door sedan glasshouse in body coordinates (metres, nose toward -Y)."""
import math

import bmesh
import bpy
from mathutils import Vector
from sedan_wheels import finish


def _material(name, color, metallic, roughness):
    return bpy.data.materials.get(name) or finish(name, color, metallic, roughness)


def _sample(rail, y):
    """Cubic Hermite interpolation of lateral position and height along a rail."""
    i = next((j for j in range(len(rail)-1) if y <= rail[j+1][0]), len(rail)-2)
    a, b = rail[i:i+2]
    lo, hi = rail[max(i-1,0)], rail[min(i+2,len(rail)-1)]
    span = b[0]-a[0]
    t = (y-a[0])/span
    return tuple((2*t**3-3*t*t+1)*a[k]+(t**3-2*t*t+t)*span*(b[k]-lo[k])/(b[0]-lo[0])
                 +(-2*t**3+3*t*t)*b[k]+(t**3-t*t)*span*(hi[k]-a[k])/(hi[0]-a[0])
                 for k in (1,2))


# Each row describes longitudinal position, half width and height. The side
# aperture terminates at the deck seam, inside the two body shoulders.
BELT = ((-.795,.779,1.018),(-.30,.789,1.025),(.235,.791,1.035),
        (.84,.789,1.043),(1.239,.780,1.047),(1.43,.744,1.047),(1.565,.692,1.046))
GUTTER = ((-.275,.570,1.389),(-.15,.582,1.418),(.10,.590,1.440),(.34,.592,1.447),
          (.53,.589,1.442),(.69,.582,1.428),(.835,.565,1.400))
CROWN = ((-.275,0,1.420),(-.15,0,1.447),(.10,0,1.469),(.34,0,1.477),
         (.53,0,1.472),(.69,0,1.460),(.835,0,1.429))


def _roof(u, t):
    y = GUTTER[0][0] + (GUTTER[-1][0]-GUTTER[0][0])*t
    width, edge_z = _sample(GUTTER,y)
    _, crown = _sample(CROWN,y)
    cross = 1-abs(u)**2.3
    # Bowed roof headers define the upper edges of both windscreens.
    offset_y = cross*(-.096*(1-t)**2+.107*t*t)
    return Vector((width*u, y+offset_y, edge_z+cross*(crown-edge_z)))


def _side(sign, u, v):
    y = BELT[0][0]+(BELT[-1][0]-BELT[0][0])*u
    width,z = _sample(BELT,y)
    low = Vector((sign*width,y,z))
    high = _roof(sign,u)
    p = low.lerp(high,v)
    front, rear = (1-u)**6, u**6
    bend = 4*v*(1-v)
    p.x += sign*.013*bend*(1-front-rear)
    p.z += bend*(.008*front+.013*rear)+v**3*(1-v)*(.20*front+.13*rear)
    return p


def _screen(rear, u, v):
    if rear:
        low = Vector((.692*u,1.685-.120*u*u,1.044+.002*u*u))
    else:
        low = Vector((.742*u,-.955+.150*u*u,1.008+.010*u*u))
    high = _roof(u,1 if rear else 0)
    p = low.lerp(high,v)
    bend = 4*v*(1-v)
    p.z += (.013 if rear else .008)*bend+v**3*(1-v)*(.13 if rear else .20)
    p.y += (.011 if rear else -.008)*(1-u*u)*bend
    return p


class _Parts:
    """Accumulate neighbouring surfaces into meaningful named FBX assemblies."""

    def __init__(self, parent):
        self.parent = parent
        self.groups = {}

    def patch(self, name, mat, point, nu, nv, normal):
        vertices, faces, indices, materials = self.groups.setdefault(name, ([],[],[],[]))
        if mat not in materials:
            materials.append(mat)
        slot = materials.index(mat)
        start = len(vertices)
        for j in range(nv+1):
            vertices.extend(point(i/nu,j/nv) for i in range(nu+1))
        for j in range(nv):
            for i in range(nu):
                a = start+j*(nu+1)+i
                f = (a,a+1,a+nu+2,a+nu+1)
                cross = (vertices[f[1]]-vertices[a]).cross(vertices[f[3]]-vertices[a])
                if cross.dot(normal) < 0:
                    f = tuple(reversed(f))
                faces.append(f)
                indices.append(slot)

    def emit(self):
        for name,(verts,faces,indices,mats) in self.groups.items():
            mesh = bpy.data.meshes.new(name)
            mesh.from_pydata(verts,[],faces)
            for m in mats:
                mesh.materials.append(m)
            for p,slot in zip(mesh.polygons,indices):
                p.material_index = slot
                p.use_smooth = True
            # Adjacent strip boundaries are sampled independently. Weld shared
            # knots and collapse the tip of the triangular front pillar cleanly.
            bm = bmesh.new()
            bm.from_mesh(mesh)
            bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.000002)
            bm.to_mesh(mesh)
            bm.free()
            mesh.update()
            o = bpy.data.objects.new(name,mesh)
            bpy.context.collection.objects.link(o)
            o.parent = self.parent


def _skin(name, rings, materials, slot, parent, smooth=True):
    """Make a closed solid from successive rings, with controllable side finishes."""
    bm = bmesh.new()
    old = None
    for i,ring in enumerate(rings):
        current = [bm.verts.new(v) for v in ring]
        if old is None:
            bm.faces.new(current)
        else:
            for j in range(len(current)):
                k = (j+1)%len(current)
                f = bm.faces.new((old[j],old[k],current[k],current[j]))
                f.material_index = slot(i,j)
                f.smooth = smooth
        old = current
    bm.faces.new(old).material_index = slot(len(rings)-1,0)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in materials:
        mesh.materials.append(m)
    mesh.update()
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    obj.parent = parent
    return obj


def _tube(name, points, width, depth, mat, parent, reference=(0,0,1)):
    rings = []
    for i,p in enumerate(points):
        tangent = (points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
        across = tangent.cross(Vector(reference)).normalized()
        up = across.cross(tangent).normalized()
        rings.append([p+across*width*math.cos(j*math.tau/8)+up*depth*math.sin(j*math.tau/8)
                      for j in range(8)])
    return _skin(name,rings,[mat],lambda i,j:0,parent)


def _door_mirror(parent, sign, side, mats):
    paint,rubber,reflector,indicator = mats
    base = _side(sign,.066,.088)
    # The gasket follows the rake of the door and holds the cantilevered stalk.
    rings = []
    for dx,dy,dz,ry,rz in ((-.006,0,0,.061,.029),(.004,0,0,.062,.029),
                           (.020,.002,-.002,.041,.020),(.052,.016,.000,.026,.014),
                           (.109,.023,.023,.030,.019),(.139,.020,.025,.036,.020)):
        rings.append([(base.x+sign*(dx-.40*rz*math.sin(a)),base.y+dy+ry*math.cos(a),
                       base.z+dz+rz*math.sin(a)) for a in (i*math.tau/28 for i in range(28))])
    _skin("Mirror stalk "+side,rings,[rubber],lambda i,j:0,parent)
    # A convex body-coloured cap flows into a slim indicator and a recessed lens.
    rings = []
    centre = Vector((sign*.955,base.y+.024,base.z+.048))
    profile = ((-.107,.013,.008),(-.102,.040,.022),(-.089,.072,.038),(-.064,.092,.049),
               (-.029,.103,.054),(.005,.105,.054),(.027,.101,.051),(.035,.097,.049),
               (.036,.090,.042),(.030,.087,.040),(.032,.067,.031),(.034,.040,.019),(.0345,.008,.004))
    for y,w,h in profile:
        ring = []
        for j in range(48):
            a = j*math.tau/48
            u = math.copysign(abs(math.cos(a))**.82,math.cos(a))
            v = math.copysign(abs(math.sin(a))**.82,math.sin(a))
            ring.append(centre+Vector((sign*w*u,y+.024*w*u/.105,h*v-.008*w*u/.105)))
        rings.append(ring)
    def mirror_slot(i,j):
        if i >= 10:
            return 2
        if i >= 7 or math.sin((j+.5)*math.tau/48)<-.61:
            return 1
        return 0
    _skin("Door mirror "+side,rings,[paint,rubber,reflector],mirror_slot,parent)
    lamp = [centre+Vector((sign*x,y,z)) for x,y,z in
            ((.015,-.100,-.008),(.048,-.095,-.010),(.075,-.082,-.012),
             (.094,-.058,-.014),(.104,-.027,-.015),(.105,-.014,-.014))]
    _tube("Mirror repeater "+side,lamp,.0025,.003,indicator,parent)


def _box(name, at, size, mat, parent, radius=0, tilt=0):
    bpy.ops.mesh.primitive_cube_add(size=1,location=at)
    obj = bpy.context.object
    obj.name, obj.dimensions = name,size
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if radius:
        bevel = obj.modifiers.new("Moulded edge","BEVEL")
        bevel.width,bevel.segments = radius,4
        bpy.ops.object.modifier_apply(modifier=bevel.name)
        normals = obj.modifiers.new("Moulded normals","WEIGHTED_NORMAL")
        bpy.ops.object.modifier_apply(modifier=normals.name)
    obj.rotation_euler.x = tilt
    obj.data.materials.append(mat)
    obj.parent = parent
    return obj


def _refit_cabin(cabin,inner,lining,upholstery,rubber,mirror):
    # The retained dashboard, cluster, seats, steering and pedals reference the
    # original mounting points. New sills and shelves join those to this shell.
    _box("Cabin lining",(0,.28,.369),(1.432,2.31,.072),upholstery,cabin,.032)
    trim = _material("Satin aluminium",(.44,.47,.49),.77,.33)
    def dash_top(a,b):
        u = 2*a-1
        at_dash = Vector((.700*u,-.735,.995-.022*abs(u)**3))
        at_glass = _screen(False,u,.016)+Vector((0,.011,-.013))
        return at_dash.lerp(at_glass,b)
    inner.patch("Demister shelf",lining,dash_top,30,5,Vector((0,0,1)))
    rear = []
    for i in range(25):
        u = i/12-1
        edge = _screen(True,u,0)
        rear.append([(.675*u,1.187,.991),(.700*u,1.310,1.003),(edge.x,edge.y-.002,edge.z-.012),
                     (edge.x,edge.y-.004,edge.z-.036),(.680*u,1.194,.965)])
    _skin("Rear parcel shelf",rear,[lining],lambda i,j:0,cabin,False)
    for sign,label in ((1,"left"),(-1,"right")):
        # A-foot closeout connects the outboard end of the dashboard to the
        # shoulder. All three borders overlap their adjacent interior trim.
        def dash_end(a,b):
            inboard = Vector((sign*.660,-.785+b*.374,.980+.010*b))
            edge_y = -.806+b*.399
            edge_width,edge_z = _sample(BELT,max(edge_y,BELT[0][0]))
            outer = Vector((sign*(edge_width-.006),edge_y,edge_z-.010))
            return inboard.lerp(outer,a)
        inner.patch("Dash end cap "+label,lining,dash_end,4,12,Vector((0,0,1)))
        for tag,y0,y1 in (("front",-.744,.208),("rear",.220,1.215)):
            sections = []
            for i in range(17):
                y = y0+(y1-y0)*i/16
                x,top = _sample(BELT,y)
                sections.append([(sign*(x+.001),y,top-.002),(sign*(x-.019),y,top-.015),
                                 (sign*.701,y,.950),(sign*.686,y,.902),(sign*.687,y,.693),
                                 (sign*.705,y,.480),(sign*(x-.004),y,.482)])
            _skin("Door cards" if sign==1 and tag=="front" else "Door card "+tag+" "+label,
                  sections,[lining,upholstery],lambda i,j:1 if j in (3,4) else 0,cabin,False)
            y = (y0+y1)/2
            _box("Door armrest "+tag+" "+label,(sign*.665,y+.02,.736),
                 (.087,.343,.057),upholstery,cabin,.025)
            _box("Interior handle "+tag+" "+label,(sign*.679,y-.109,.861),
                 (.023,.096,.017),trim,cabin,.007)
        # Attach upper end of belt to the trimmed B pillar, below the outer skin.
        p = _side(sign,.448,.612)+Vector((-sign*.026,0,-.002))
        _box("Seat belt guide "+label,p,(.026,.061,.043),upholstery,cabin,.009)
        _tube("Front seat belt "+label,[p,Vector((sign*.685,.286,1.01)),
              Vector((sign*.692,.325,.857))],.012,.003,upholstery,cabin,reference=(1,0,0))
    # Mirror boss lies flat against the glass; the stalk is entirely inside.
    v = .845
    p = _screen(False,0,v)
    tangent = (_screen(False,0,v+.01)-_screen(False,0,v-.01)).normalized()
    inward = Vector((0,tangent.z,-tangent.y))
    pad = p+.005*inward
    tilt = math.atan2(tangent.z,tangent.y)
    _box("Mirror bond pad",pad,(.038,.050,.008),rubber,cabin,.003,tilt)
    center = pad+Vector((0,.085,-.054))
    _box("Rearview mirror",center,(.208,.033,.059),rubber,cabin,.013)
    _box("Rearview mirror lens",center+Vector((0,.017,0)),(.191,.005,.044),mirror,cabin,.002)
    _tube("Rearview mirror stalk",[pad,pad+inward*.029,center+Vector((0,-.013,.010))],
          .0065,.0065,rubber,cabin,reference=(1,0,0))


def build_canopy(root):
    """Fit the new exterior to the deck landmarks and the retained cockpit."""
    cabin = next(o for o in root.children if o.name=="Cabin")
    fittings = next((o for o in root.children if o.name=="Exterior fittings"),None)
    if fittings is None:
        fittings = bpy.data.objects.new("Exterior fittings",None)
        bpy.context.collection.objects.link(fittings)
        fittings.parent = root
    paint = _material("SedanExterior",(.075,.105,.142),.63,.23)
    rubber = _material("Exterior polymer",(.022,.027,.033),.05,.43)
    gloss = _material("Window pillar black",(.013,.017,.021),.20,.20)
    chrome = _material("Window brightwork",(.55,.61,.65),.89,.23)
    lining = _material("Dash grain",(.065,.079,.087),.02,.60)
    cabin_dark = _material("Charcoal upholstery",(.045,.052,.061),0,.63)
    mirror = _material("Mirror silver",(.57,.66,.71),.96,.09)
    indicator = _material("Mirror indicator",(.71,.75,.74),.23,.17)
    glass = _material("Cabin glass",(.24,.35,.4),.08,.13)
    glass.diffuse_color = (.20,.30,.32,.16)
    glass.node_tree.nodes.get("Principled BSDF").inputs["Alpha"].default_value = .16

    # Old lining is a joined copy of the donor scan's pillars, roof and cowl.
    # Its two low furnishing islands are remade to fit the new wheelbase.
    for obj in list(cabin.children):
        if obj.name in ("Cabin lining","Door cards","Rearview mirror"):
            bpy.data.objects.remove(obj,do_unlink=True)
        elif obj.name=="Rear bench":
            obj.location.y += .13
    outer,inner = _Parts(fittings),_Parts(cabin)
    up,down = Vector((0,0,1)),Vector((0,0,-1))
    outer.patch("Roof panel",paint,lambda a,t:_roof(2*a-1,t),36,26,up)
    inner.patch("Headliner",lining,lambda a,t:_roof((2*a-1)*.995,t)+Vector((0,0,-.018)),30,24,down)

    for rear, label in ((False,"Windscreen"),(True,"Backlight")):
        outward = Vector((0,1 if rear else -1,1))
        for j,(vl,vh) in enumerate(((0,.035),(.035,.055),(.055,.954),(.954,.976),(.976,1))):
            for i,(ul,uh) in enumerate(((-1,-.944),(-.944,-.924),(-.924,.924),(.924,.944),(.944,1))):
                aperture = i==2 and j==2
                seal = (i in (1,3) and j in (1,2,3)) or (j in (1,3) and i==2)
                mat = glass if aperture else rubber if seal or j==0 else paint
                name = label+" glass" if aperture else label+" surround"
                def surface(a,b):
                    v = vl+(vh-vl)*b
                    u = ul+(uh-ul)*a
                    # Pull the lateral seal gently inward at the four corners.
                    radius = max(0,1-abs(v-.055)/.105,1-abs(v-.954)/.11)**3
                    inset = .040*radius
                    weight = min(abs(u)/.924,(1-abs(u))/.076)
                    u -= math.copysign(inset*weight,u)
                    return _screen(rear,u,v)
                outer.patch(name,mat,surface,28 if i==2 else 2,30 if j==2 else 4,outward)
                if not aperture:
                    inward = Vector((0,-.008 if rear else .008,-.010))
                    inner.patch(label+" reveal",lining,lambda a,b:surface(a,b)+inward,
                                28 if i==2 else 2,30 if j==2 else 4,-outward)

    for sign, side in ((1,"left"),(-1,"right")):
        outward = Vector((sign,0,.25))
        # Domains meet edge to edge. The rear door drop glass and fixed
        # quarterlight have distinct seals and a slim divider between them.
        domains = ((0,.017,.017,paint,"A pillar"),(.017,.023,.023,chrome,"A pillar brightwork"),
                   (.023,.032,.032,rubber,"Door seals"),
                   (.032,.420,.420,glass,"Front door glass"),(.420,.431,.431,rubber,"Door seals"),
                   (.431,.468,.473,gloss,"B pillar"),(.468,.478,.483,rubber,"Door seals"),
                   (.478,.735,.710,glass,"Rear door glass"),(.735,.750,.728,gloss,"Quarter divider"),
                   (.750,.890,.824,glass,"Quarterlight"),(.890,.895,.830,rubber,"Door seals"),
                   (.895,.901,.837,chrome,"Quarter brightwork"),(.901,1,1,paint,"Sail panel"))
        prev_top = 0
        for left,right,top,material,label in domains:
            top_left = prev_top
            prev_top = top
            for low_v,high_v,frame in ((0,.023,chrome),(.023,.049,rubber),(.049,.944,None),
                                       (.944,.966,rubber),(.966,.984,chrome),(.984,1,paint)):
                is_frame = frame is not None
                # The chrome surround turns down the sail to meet the waistline.
                mat = (paint if left>=.901 or left<.017 else frame) if is_frame else material
                stem = ("Window surround" if is_frame else label)+" "+side
                u_steps = max(2,round(38*(right-left)))
                v_steps = 28 if not is_frame else 4
                def surface(a,b):
                    v = low_v+(high_v-low_v)*b
                    l = left+(top_left-left)*v
                    r = right+(top-right)*v
                    u = l+(r-l)*a
                    r_corner = max(0,1-abs(v-.049)/.14,1-abs(v-.944)/.15)**3
                    # The forward and rear window corners turn into the beltline.
                    front_bias = min(u/.032,max(0,(.15-u)/.118))
                    boundary = .890-.066*v
                    rear_bias = max(0,min((u-boundary+.10)/.10,(1-u)/(1-boundary)))
                    u += r_corner*(.014*front_bias-.021*rear_bias)
                    return _side(sign,u,v)
                outer.patch(stem,mat,surface,u_steps,v_steps,outward)
                if mat != glass:
                    inner.patch("Interior pillars "+side,lining,
                                lambda a,b:surface(a,b)+Vector((-sign*.013,0,-.004)),
                                u_steps,v_steps,-outward)
        # Close the small transverse flare between the windshield surround and the A-foot.
        outer.patch("A pillar "+side,paint,
                    lambda a,v:_screen(False,sign,v).lerp(_side(sign,0,v),a),
                    3,14,outward)
        inner.patch("Interior pillars "+side,lining,
                    lambda a,v:_screen(False,sign,v).lerp(_side(sign,0,v),a)
                               +Vector((-sign*.012,.004,-.007)),3,14,-outward)
        _door_mirror(fittings,sign,side,(paint,rubber,mirror,indicator))

    # One scuttle insert spans the curved seam. The wipers rest against the
    # lower windscreen in a staggered tandem park position.
    def scuttle(a,b):
        u = (2*a-1)*.942
        # Seat the insert over the lower windscreen seal, behind the envelope
        # swept by the hood's folded rear edge as the central hinge opens.
        return _screen(False,u,.011+.024*b)+Vector((0,-.001,.0018))
    outer.patch("Scuttle insert",rubber,scuttle,42,3,up)
    for suffix,pivot,knee,blade_a,blade_b in (
        ("left",(.65,.018),(.39,.101),(-.19,.117),(.52,.108)),
        ("right",(-.21,.015),(-.43,.081),(-.83,.101),(-.30,.084))):
        def on_glass(uv, rise):
            return _screen(False,*uv)+Vector((0,-rise*.60,rise))
        _tube("Wiper arm "+suffix,[on_glass(pivot,.004),on_glass(knee,.009),
              on_glass(((blade_a[0]+blade_b[0])/2,(blade_a[1]+blade_b[1])/2),.010)],
              .005,.003,rubber,fittings)
        points = [on_glass(tuple(a+(b-a)*i/16 for a,b in zip(blade_a,blade_b)),.006) for i in range(17)]
        _tube("Wiper blade "+suffix,points,.004,.003,rubber,fittings)
    _refit_cabin(cabin,inner,lining,cabin_dark,rubber,mirror)
    outer.emit()
    inner.emit()
    return fittings
