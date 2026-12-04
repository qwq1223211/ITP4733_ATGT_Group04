"""Original workshop fleet, drawn in metres. Run with Blender 4.2 in background."""
from pathlib import Path
from math import cos, sin, pi, sqrt, radians
import bmesh
import bpy
from mathutils import Vector, Matrix

dest = Path(__file__).resolve().parents[3] / "Assets/CarRepair/Resources/ShiftVehicles"
dest.mkdir(parents=True, exist_ok=True)
palette = {
    "lagoon":"3C8688", "cream":"D9C9AB", "stripe":"CA6336", "rubber":"252827",
    "tread":"343735", "trim":"394447", "glass":"546F77", "gleam":"A0B9BA",
    "steel":"BBC3BC", "lamp":"E7DCC1", "signal":"DB9138", "red":"AB473F",
    "vinyl":"535954", "cloth":"71796D", "shadow":"262D2E", "blue":"315965"
}

def start():
    global mats, parts, pivot
    bpy.ops.wm.read_factory_settings(use_empty=True)
    pivot = None
    parts, mats = [], {}
    for name, rgb in palette.items():
        m = bpy.data.materials.new(name + "_" + rgb)
        c = tuple(int(rgb[i:i+2],16)/255 for i in (0,2,4))
        m.diffuse_color = (*c,1)
        mats[name] = m

def coord(p):
    x,h,z = p
    if pivot:
        px,pz,a = pivot
        x,z = px+(x-px)*cos(a)+(z-pz)*sin(a), pz-(x-px)*sin(a)+(z-pz)*cos(a)
    return Vector((x,z,h))

def geo(name, verts, faces, mat, bevel=0):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([coord(v) for v in verts], [], faces)
    mesh.materials.append(mats[mat])
    obj = bpy.data.objects.new(name,mesh)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    if bevel:
        m = obj.modifiers.new("Stamped edges","BEVEL")
        m.width, m.segments = bevel, 2
        obj.modifiers.new("Panel normals","WEIGHTED_NORMAL")
    parts.append(obj)
    return obj

def loft(name,rings,mat,bevel=0):
    n = len(rings[0])
    faces = [tuple(reversed(range(n))), tuple(range(n*(len(rings)-1),n*len(rings)))]
    for j in range(len(rings)-1):
        for i in range(n):
            k = j*n+i
            l = j*n+(i+1)%n
            faces.append((k,l,l+n,k+n))
    return geo(name,[p for ring in rings for p in ring],faces,mat,bevel)

def box(name, p, size, mat, bevel=.008):
    x,h,z=p; w,d,l=[s/2 for s in size]
    return loft(name,[[(x-w,h-d,a),(x+w,h-d,a),(x+w,h+d,a),(x-w,h+d,a)] for a in [z-l,z+l]],mat,bevel)

def panel(name, outline, thickness, mat, bevel=.005):
    return loft(name,[outline,[tuple(p[i]+thickness[i] for i in range(3)) for p in outline]],mat,bevel)

def tube(name,a,b,radius,mat,segments=10):
    a,b=Vector(a),Vector(b)
    axis=(b-a).normalized()
    u=axis.cross(Vector((0,1,0)) if abs(axis.y)<.9 else Vector((1,0,0))).normalized()
    v=axis.cross(u).normalized()
    return loft(name,[[tuple(p+radius*(u*cos(i*2*pi/segments)+v*sin(i*2*pi/segments))) for i in range(segments)] for p in [a,b]],mat)

def circle(name,x,h,z,profile,mat,n=48):
    # Cross-section swept about the axle. The outer and inner sidewalls are crowned.
    rings=[[(x+a,h+r*cos(2*pi*i/n),z+r*sin(2*pi*i/n)) for (a,r) in profile] for i in range(n)]
    sides=len(profile)
    faces=[(i*sides+j,i*sides+(j+1)%sides,((i+1)%n)*sides+(j+1)%sides,((i+1)%n)*sides+j) for j in range(sides) for i in range(n)]
    return geo(name,[p for ring in rings for p in ring],faces,mat)

def wheel(x,h,z,R,sgn):
    a = .11
    circle("Radial casing",x,h,z,[(-a*.75,R),(.75*a,R),(a,R-.026),(a*1.03,R*.77),(a*.72,R*.62),(-a*.72,R*.62),(-a*1.03,R*.77),(-a,R-.026)],"rubber")
    for f in [-.40,0,.40]:
        circle("Rain channel",x+f*a,h,z,[(-.005,R+.0005),(.005,R+.0005),(.005,R-.002),(-.005,R-.002)],"tread")
    for j in range(26):
        t=2*pi*j/26
        for side in [-1,1]:
            r=R+.0015
            a1=(x+side*.046,h+r*cos(t),z+r*sin(t))
            a2=(x+side*.083,h+r*cos(t+.06*side),z+r*sin(t+.06*side))
            tube("Shoulder siping",a1,a2,.0032,"tread",4)
    circle("Rolled alloy lip",x,h,z,[(sgn*.108,.65*R),(sgn*.115,.62*R),(sgn*.103,.57*R),(sgn*.060,.57*R),(sgn*.06,.64*R)],"steel")
    tube("Brake rotor",(x-.06,h,z),(x+.06,h,z),R*.56,"trim",36)
    for j in range(8):
        t=j*pi/4
        def pt(r,angle,dx): return (x+sgn*dx,h+r*cos(angle),z+r*sin(angle))
        panel("Pressed spoke",[pt(.055,t-.20,.110),pt(.055,t+.20,.110),pt(R*.61,t+.20,.097),pt(R*.61,t-.05,.097)],(-sgn*.016,0,0),"steel")
    tube("Centre cap",(x+sgn*.103,h,z),(x+sgn*.125,h,z),R*.215,"steel",24)

def rimline(side,zs,rs,hs,mat):
    return [(side*r,h,z) for z,r,h in zip(zs,rs,hs)]

def body(van, assembled_doors=False):
    global pivot
    paint="cream" if van else "lagoon"
    rear,front=(-2.31,2.13) if van else (-1.83,1.82)
    wb=1.25 if van else 1.08
    radius=.36 if van else .305
    W=.87 if van else .79
    belt=1.13 if van else .90
    waist=.42 if van else .34
    xwheel=.88 if van else .79
    roof=1.96 if van else 1.46
    fw=.97 if van else .90
    rw=-2.13 if van else -1.64
    roof_front=.52 if van else .32
    roof_back=-2.15 if van else -1.33
    shoulder=roof-.085
    inner=W-.13
    box("Underbody", (0, .34 if van else .28, (rear+front)/2), (W*1.86,.14,front-rear-.15),"shadow",.055)
    # Separate formed outer sills follow real semicircular wheel openings.
    points={rear,rear+.13,front-.14,front,-.51,.66,fw,rw}
    if assembled_doors: points.update((-.28,.795) if van else (.735,))
    for axle in [-wb,wb]:
        for j in range(21): points.add(axle+(radius+.054)*cos(pi*j/20))
    zs=sorted(points)
    for side in [-1,1]:
        for begin,end in zip(zs,zs[1:]):
            mid=(begin+end)/2
            if not van and (side>0 or assembled_doors) and -.51<mid<(.735 if assembled_doors else .66): continue
            def ring(z):
                u=min(1,max(0,(z-rear)/.18),max(0,(front-z)/.23))
                width=W-(1-u)*.10
                cut=waist
                for cz in [-wb,wb]:
                    if abs(z-cz)<radius+.054:
                        cut=max(cut,radius+sqrt(max(0,(radius+.054)**2-(z-cz)**2)))
                top=belt-.08*max(0,(z-fw)/(front-fw))
                return [(side*(width-.075),cut,z),(side*width,cut+.005,z),(side*(width+.016),top-.11,z),(side*(width-.018),top,z),(side*(width-.084),top-.008,z)]
            loft("Formed fender and belt", [ring(begin),ring(end)],paint)
        for cz in [-wb,wb]:
            rings=[]
            for j in range(25):
                th=pi*j/24
                rings.append([(side*(W+xx),radius+r*sin(th),cz+r*cos(th)) for xx,r in [(-.012,radius+.081),(.022,radius+.075),(.029,radius+.049),(-.085,radius+.052)]])
            loft("Black arch moulding",rings,"trim",.002)
        for cz in [-wb,wb]:
            if not(van and side==1 and cz<0): wheel(xwheel*side,radius,cz,radius,side)
        box("Rocker step",(side*(W-.035),waist-.012,0),(.10,.095,1.38 if van else 1.20),"trim",.024)
    def cross(z,w,h):
        return [(-w,.40,z),(w,.40,z),(w+.015,h-.12,z),(w-.065,h,z),(0,h+.035,z),(-w+.065,h,z),(-w-.015,h-.12,z)]
    loft("Bonnet and nose",[cross(fw-.04,W-.025,belt),cross(front-.24,W-.017,belt-.07),cross(front,W-.11,belt-.17)],paint,.017)
    loft("Luggage sill",[cross(rear,W-.12,belt-.08),cross(rear+.18,W-.015,belt),cross(rw+.04,W-.018,belt)],paint,.018)
    box("Front rub strip",(0,.46,front+.013),(W*1.97,.19,.14),"trim",.052)
    box("Rear rub strip",(0,.47,rear-.024),(W*1.97,.18,.15),"trim",.048)
    box("Grille back",(0,belt-.23,front+.029),(W*.93,.155,.032),"shadow",.02)
    for j in range(3): box("Grille blade",(0,belt-.29+j*.046,front+.050),(W*.85,.012,.014),"steel",.003)
    for s in [-1,1]:
        box("Headlamp seal",(s*W*.72,belt-.215,front+.001),(.34,.16,.07),"trim",.027)
        box("Fluted headlamp",(s*W*.70,belt-.208,front+.035),(.26,.113,.038),"lamp",.018)
        box("Corner indicator",(s*W*.90,belt-.208,front+.021),(.075,.117,.052),"signal",.014)
        box("Tail lamp",(s*(W-.13),belt-.13,rear-.017),(.135,.285,.065),"red",.023)
        box("Reverse band",(s*(W-.13),belt-.18,rear-.057),(.110,.042,.014),"lamp",.004)
    box("Rear number plate",(0,.625,rear-.062),(.40,.105,.014),"lamp")
    box("Front number plate",(0,.44,front+.09),(.40,.11,.014),"lamp")
    # Shoulder-to-roof silhouette; front/rear glazing, cant rails, A and C pillars.
    roof_sections=[]
    for z,w,height in [(roof_back-.04,inner-.06,roof-.035),(roof_back+.13,inner,roof),(roof_front-.13,inner,roof),(roof_front+.045,inner-.048,roof-.045)]:
        roof_sections.append([(-w,height-.055,z),(w,height-.055,z),(w-.028,height-.004,z),(0,height+.028,z),(-w+.028,height-.004,z)])
    loft("Rolled roof panel",roof_sections,paint,.012)
    panel("Windscreen",[(-W+.066,belt,fw),(W-.066,belt,fw),(inner-.041,shoulder,roof_front),(-inner+.041,shoulder,roof_front)],(0,0,-.017),"glass",.008)
    for s in [-1,1]:
        tube("Windshield A pillar",(s*(W-.04),belt-.015,fw),(s*(inner-.018),roof-.030,roof_front),.039,paint,12)
        tube("Roof drip rail",(s*inner,roof-.042,roof_front),(s*inner,roof-.042,roof_back),.021,"steel")
        tube("Wiper",(s*.43,belt+.036,fw-.054),(s*.09,belt+.085,fw-.112),.010,"trim",8)
    if van:
        for s in [-1,1]:
            outline=[(s*(W-.019),belt-.019,rw),(s*(W-.019),belt-.019,-.28),(s*inner,shoulder,-.28),(s*inner,shoulder,roof_back)]
            panel("Cargo quarter",outline,(-s*.045,0,0),paint,.017)
            for h in [1.28,1.59,1.68]:
                box("Cargo pressing",(s*(W-.048-(h-1.28)*.15),h,-1.18),(.037,.035,1.42),paint,.014)
            box("Utility stripe",(s*(W+.018),.86,-.11),(.014,.083,3.02),"blue",.003)
            box("Fleet orange line",(s*(W+.019),.918,-.11),(.014,.021,3.02),"stripe",.002)
            panel("Side cab glazing",[(s*(W-.047),belt,-.20),(s*(W-.047),belt,fw-.088),(s*(inner-.01),shoulder,roof_front-.026),(s*(inner-.01),shoulder,-.20)],(-s*.019,0,0),"glass")
            tube("Cab door jamb",(s*W,belt-.01,-.24),(s*inner,shoulder+.035,-.24),.032,paint)
            box("Cab handle",(s*(W+.022),.99,-.09),(.038,.037,.142),"trim")
            panel("Barn door",[(s*.012,.58,rear-.014),(s*(W-.108),.58,rear-.014),(s*(inner-.012),roof-.078,roof_back-.014),(s*.012,roof-.078,roof_back-.014)],(0,0,.034),paint,.012)
            panel("Rear door glass",[(s*.066,1.20,rear+.021),(s*(W-.179),1.20,rear+.021),(s*(inner-.062),1.79,roof_back-.009),(s*.066,1.79,roof_back-.009)],(0,0,-.020),"glass")
            for zz in [-1.65,-.67]:
                box("Roof rack saddle",(s*(inner-.066),roof+.045,zz),(.115,.105,.12),"trim")
        for zz in [-1.65,-.67]: box("Ladder carrier",(0,roof+.108,zz),(1.69,.055,.089),"steel",.016)
    else:
        panel("Hatch backlight",[(-W+.10,belt,rw),(W-.10,belt,rw),(inner-.04,shoulder,roof_back),(-inner+.04,shoulder,roof_back)],(0,0,.02),"glass")
        for s in [-1,1]:
            tube("Hatch C pillar",(s*(W-.055),belt,rw),(s*inner,roof-.03,roof_back),.063,paint)
            panel("Rear quarter light",[(s*(W-.06),belt,-1.50),(s*(W-.06),belt,-.52),(s*inner,shoulder,-.52),(s*inner,shoulder,-1.31)],(-s*.018,0,0),"glass")
            tube("Door B pillar",(s*(W-.044),belt,-.50),(s*inner,shoulder+.012,-.50),.039,"trim")
            if s==1 and not assembled_doors: pivot=(W,.69,radians(-96))
            panel("Front door pressing",[(s*(W-.025),waist+.038,-.50),(s*(W-.025),waist+.038,.62),(s*(W-.018),belt,.71),(s*(W-.018),belt,-.48)],(-s*.047,0,0),paint,.018)
            if s==-1 or assembled_doors: panel("Driver window",[(s*(W-.055),belt,-.47),(s*(W-.055),belt,.84),(s*(inner+.004),shoulder,roof_front),(s*(inner+.004),shoulder,-.47)],(-s*.014,0,0),"glass")
            else:
                box("Door inner trim",(s*(W-.078),.65,.05),(.045,.36,.92),"vinyl",.035)
                box("Arm rest pull",(s*(W-.117),.75,-.05),(.07,.055,.26),"trim",.017)
            tube("Door upper frame",(s*(W-.025),belt,-.47),(s*inner,shoulder,-.47),.022,paint)
            tube("Door top frame",(s*inner,shoulder,-.47),(s*inner,shoulder,roof_front),.021,paint)
            tube("Vent frame",(s*inner,shoulder,roof_front),(s*(W-.025),belt,.70),.022,paint)
            box("Door waist brightwork",(s*(W+.003),belt-.035,.085),(.026,.017,1.10),"steel")
            box("Flush handle",(s*(W+.013),.79,-.33),(.04,.043,.152),"trim")
            pivot=None
        box("Rear hatch spoiler",(0,roof-.02,roof_back-.06),(1.30,.045,.18),paint,.018)
    for s in [-1,1]:
        box("Mirror stem",(s*(W+.065),belt+.031,fw-.21),(.18,.035,.047),"trim")
        box("Mirror housing",(s*(W+.135),belt+.08,fw-.20),(.13,.112,.183),paint,.038)
        box("Mirror insert",(s*(W+.14),belt+.08,fw-.295),(.103,.076,.016),"gleam",.009)
    # Passenger compartment is physically open and includes upholstered bolsters, a gear lever and instrument hood.
    box("Cabin floor",(0,waist-.015,-.02),(W*1.91,.055,1.98),"vinyl")
    for s in [-1,1]:
        x=s*.37
        box("Seat cushion",(x,.52,-.15),(.52,.13,.50),"cloth",.05)
        box("Seat squab",(x,.76,-.37),(.51,.49,.11),"cloth",.045)
        box("Head restraint",(x,1.054,-.392),(.29,.15,.092),"vinyl",.04)
        for dx in [-.214,.214]:
            box("Side bolster",(x+dx,.57,-.12),(.068,.095,.414),"vinyl",.022)
        for dx in [-.09,0,.09]: box("Stitched channel",(x+dx,.77,-.309),(.008,.32,.012),"vinyl",.003)
    box("Dashboard lower",(0,.82,.67),(W*1.79,.21,.31),"trim",.044)
    box("Dash crash pad",(0,1.025 if van else .94,.72),(W*1.86,.099,.39),"vinyl",.042)
    box("Cluster binnacle",(-.37,.995,.52),(.43,.136,.18),"shadow",.035)
    centre=(-.37,.894,.38)
    for i in range(32):
        def steering(j):
            angle=j*2*pi/32
            return (centre[0]+.167*cos(angle),centre[1]+.15*sin(angle),centre[2]+.054*sin(angle))
        tube("Steering hoop",steering(i),steering(i+1),.014,"shadow",8)
    for i in [0,16,24]: tube("Steering spoke",centre,steering(i),.018,"trim")
    box("Horn pad",centre,(.17,.09,.058),"vinyl",.022)
    tube("Gear lever",(0,.48,.22),(0,.65,.17),.012,"steel")
    box("Gear knob",(0,.65,.17),(.052,.061,.052),"shadow",.018)

def export(name):
    # Apply details, join static geometry once; runtime retains one renderer per asset.
    bpy.ops.object.select_all(action='DESELECT')
    for obj in parts: obj.select_set(True)
    bpy.context.view_layer.objects.active=parts[0]
    bpy.ops.object.convert(target='MESH')
    bpy.ops.object.join()
    bpy.context.object.name=name+" bodywork"
    # Import coordinate references tolerate handedness and root-conversion differences.
    for label,pos in [("DatumNose",(0,0,1)),("DatumSide",(1,0,0)),("DatumUp",(0,1,0))]:
        datum=bpy.data.objects.new(label,None)
        bpy.context.collection.objects.link(datum)
        datum.location=coord(pos)
    bpy.ops.export_scene.fbx(filepath=str(dest/(name+".fbx")),axis_forward="-Z",axis_up="Y",add_leaf_bones=False,bake_anim=False,apply_unit_scale=True)

if __name__=="__main__":
    for van,name in [(False,"MarlinHatch"),(True,"CourierVan")]:
        start(); body(van); export(name)
    start(); wheel(0,0,0,.36,1); export("CourierServiceWheel")
