"""Formed cabin, luggage compartment and engine-bay linings for the metric sedan."""
import math

import bmesh
import bpy
from mathutils import Vector

from sedan_v2_body import BELT, FRONT_AXLE, HEIGHT, REAR_AXLE, face_y, sample_loop, seam, side_xyz, smooth_profile
from sedan_wheels import finish


def build_closeouts(root):
    cabin = next(obj for obj in root.children if obj.name == "Cabin")
    carrier = bpy.data.objects.new("Shell closeouts", None)
    bpy.context.collection.objects.link(carrier)
    carrier.parent = cabin
    name = "Shell liner graphite"
    material = bpy.data.materials.get(name) or finish(name, (.038, .044, .047), .055, .77)

    def panel(name, rows, thickness=.005, wrap=False):
        # Give both sides a real surface and close its perimeter for backface-culling renderers.
        width = len(rows[0])
        count = len(rows) if wrap else len(rows)-1
        faces = []
        for i in range(count):
            a, b = i*width, ((i+1) % len(rows))*width
            faces.extend((a+j, a+j+1, b+j+1, b+j) for j in range(width-1))
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([co for row in rows for co in row], [], faces)
        mesh.materials.append(material)
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = carrier
        bpy.context.view_layer.objects.active = obj
        solid = obj.modifiers.new("Formed sheet", "SOLIDIFY")
        solid.thickness, solid.offset = thickness, 0
        bpy.ops.object.modifier_apply(modifier=solid.name)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        return obj

    def wheel_housing(tag, sign, axle):
        # The vertical wall has a circular drive-stub passage. Its rolled lip
        # meets the existing hub, leaving the rotor and removable wheel outside.
        rows = []
        for i in range(128):
            angle = math.tau*i/128
            c, s = math.cos(angle), math.sin(angle)
            # Intersect this ray from the hub with the elliptical crown or lower sill.
            dy, dz = .381, .534
            lift = .372-.213
            a = (c/dy)**2+(s/dz)**2
            b = 2*lift*s/dz**2
            d = lift**2/dz**2-1
            r = (-b+math.sqrt(b*b-4*a*d))/(2*a)
            if s < 0:
                r = min(r,-lift/s)
            y,z = axle+c*r,.372+s*r
            outer_x = abs(side_xyz(y,z,sign,.014)[0])
            # At the two arch feet the flange meets the sill. Between the feet
            # the outboard bottom is open so the tyre can pass down to the road.
            skirt = min(1,max(0,(abs(y-axle)-.327)/.044)) if z<.214 else 1
            ridge = .003*max(0,s)
            rows.append([(sign*.632, axle+c*.093, .372+s*.093),
                         (sign*.637, axle+c*.101, .372+s*.101),
                         (sign*.638, axle+c*.118, .372+s*.118),
                         (sign*(.635+ridge),axle+c*(r-.012),.372+s*(r-.012)),
                         (sign*.643,y,z),
                         (sign*(.644+.050*skirt), y+.001*c,z+.001*s),
                         (sign*(.646+(outer_x-.646)*skirt),y,z)])
        panel("Wheelhouse "+tag,rows,.004,True)

    # The lower cabin joins the footwell toe boards, door sills and the raised
    # rear seat pan. Its outboard edge steps in ahead of the rear tyre.
    for sign,side in ((1,"left"),(-1,"right")):
        stations = ((-.970,.417,.794),(-.920,.368,.800),(-.800,.312,.814),
                    (-.580,.302,.820),(-.460,.303,.820),(-.435,.311,.820),
                    (-.409,.303,.820),(.040,.307,.818),(.385,.312,.818),
                    (.412,.323,.818),(.441,.314,.818),(.665,.321,.816),
                    (.826,.339,.812),(.980,.357,.773),(1.064,.372,.630),(1.128,.400,.628))
        rows = []
        for y,z,w in stations:
            rows.append([(sign*x,y,z+h) for x,h in ((-.003,.013),(.105,.013),(.144,0),
                         (w-.112,0),(w-.050,.011),(w,.045))])
        panel("Floor stamping "+side,rows,.006)

        # Outboard waterproof membranes follow both door cuts, behind the
        # retained padded cards, handles, belts and armrests.
        for index,tag in ((1,"front"),(2,"rear")):
            rows = []
            for ti in range(22):
                t = ti/21
                y0,y1 = seam(index,t)-.008,seam(index+1,t)+.008
                row = []
                for ui in range(27):
                    u = ui/26
                    y = y0+(y1-y0)*u
                    z = .304+(smooth_profile(y,HEIGHT)-.008-.304)*t
                    w = abs(side_xyz(y,z,sign)[0])
                    recess = smooth_profile(t,[(0,.080),(.15,.095),(.52,.109),(.84,.095),(1,.024)])
                    row.append((sign*(w-recess),y,z))
                rows.append(row)
            panel("Door inner backing "+tag+" "+side,rows,.005)

        for axle,tag in ((FRONT_AXLE,"F"),(REAR_AXLE,"R")):
            wheel_housing(tag+("L" if sign>0 else "R"),sign,axle)

    # The bulkhead is separate from the removable engine assembly. Its bowed
    # corners follow the A-feet and the upper lip sits under the demister shelf.
    rows = []
    for ui in range(39):
        u = ui/19-1
        edge = abs(u)
        ybase = -.960+.066*edge**2
        ytop = -.946+.141*edge**2
        # Pocket the upper stamping behind the two under-scuttle hinge arms.
        ytop += .070*math.exp(-((edge*.775-.650)/.070)**4)
        ztop = 1.001+.009*edge**2
        rows.append([(u*w,y,z) for w,y,z in (
            (.803,ybase+.036,.272),(.810,ybase+.021,.335),(.809,ybase,.405),
            (.804,ybase-.007,.483),(.795,ybase-.008,.765),(.785,ytop+.006,.875),
            (.776,ytop+.006,ztop-.018),(.773,ytop+.016,ztop-.006))])
    panel("Passenger compartment firewall",rows,.006)

    # A debossed bulkhead backs the bench and reaches around its bolsters up
    # to the parcel shelf. The outboard corners step forward to meet the tubs.
    rows = []
    for ui in range(39):
        u = ui/19-1
        edge = abs(u)
        at_edge = min(1,max(0,(edge-.68)/.22))
        row = []
        for t in (0,.10,.20,.33,.45,.62,.76,.88,.97,1):
            z = .301+.687*t
            w = .798-.035*t
            y = 1.086+.196*t-.069*at_edge*(1-t)
            # Two shallow pressed recesses behind the split backrest.
            y += .014*math.sin(math.pi*t)**2*(1-math.cos(2*math.pi*u))*.5
            row.append((w*u,y,z))
        rows.append(row)
    panel("Rear seat bulkhead",rows,.006)

    for sign,side in ((1,"left"),(-1,"right")):
        # Side aprons leave the battery, air cleaner and engine cover accessible.
        # Their raised outer flanges return under the fixed fender rails.
        stations = ((-1.936,.550,.742),(-1.874,.550,.766),(-1.802,.603,.792),
                    (-1.714,.634,.824),(-1.570,.636,.844),(-1.420,.637,.864),
                    (-1.250,.637,.886),(-1.094,.643,.903),(-.987,.650,.912),(-.855,.677,.931))
        rows = []
        for y,x,top in stations:
            outer = .759 if y> -1.79 else .700
            rows.append([(sign*(x-.004),y,.273),(sign*x,y,.333),
                         (sign*x,y,.692),(sign*(x+.014),y,top-.050),
                         (sign*(x+.034),y,top-.019),(sign*outer,y,top)])
        panel("Engine bay side apron "+side,rows,.005)

        # The luggage compartment side climbs over the wheel at its widest
        # point, then flares back into the rear quarter and tail lamp pocket.
        rows = []
        for y,w,top in ((1.051,.624,.972),(1.170,.624,.990),(1.320,.624,1.002),
                        (1.475,.624,1.014),(1.610,.625,1.012),(1.740,.644,.994),
                        (1.826,.739,.980),(1.965,.772,.959),(2.104,.770,.930),
                        (2.191,.733,.910)):
            crown = .754 if y<1.740 else .662
            outer = min(smooth_profile(y,BELT)-.021,.769)
            rows.append([(sign*w,y,.312),(sign*w,y,.416),(sign*(w+.004),y,crown-.046),
                         (sign*(w+.020),y,crown),(sign*outer,y,crown+.035),
                         (sign*outer,y,top)])
        panel("Luggage compartment side "+side,rows,.005)

    # A stamped splash tray closes the bottom of the engine bay below its
    # crossmembers. The centre stays below the engine block and the service mounts.
    rows = []
    for y,w in ((-1.939,.555),(-1.880,.555),(-1.795,.613),(-1.705,.641),
                (-1.441,.645),(-1.415,.645),(-1.390,.645),(-1.145,.648),
                (-1.017,.658),(-.906,.762)):
        rib = .009 if abs(y+1.415)<.005 else 0
        rows.append([(u*w,y,.270+rib+.031*abs(u)**4+.003*math.cos(u*math.pi*3))
                     for u in (-1,-.93,-.76,-.48,-.30,0,.30,.48,.76,.93,1)])
    panel("Engine lower splash tray",rows,.005)

    # Shroud the space around the radiator. The core and its front/rear faces
    # remain exposed through the central duct for cooling and visual inspection.
    for sign,side in ((1,"left"),(-1,"right")):
        rows = []
        for z in (.281,.346,.441,.548,.665,.705,.744):
            rows.append([(sign*.539,-1.925,z),(sign*.555,-1.923,z),
                         (sign*.620,-1.965,z+.008),(sign*.703,-1.982,z+.013)])
        panel("Radiator side seal "+side,rows,.004)
    for upper,tag in ((False,"lower"),(True,"upper")):
        rows = []
        for i in range(31):
            u = i/15-1
            x = .704*u
            z = .705 if upper else .345
            front_y = face_y(x,.781 if upper else .321,True)+.028
            lip = .774-.013*u*u if upper else .279
            rows.append([(x,-1.891,z),(x,-1.925,z),
                         (x,-1.954,z+(.024 if upper else -.022)),
                         (x,front_y,lip)])
        panel("Radiator duct "+tag,rows,.005)

    # The front fascia wraps sharply around each headlamp. Follow its actual
    # face in plan rather than capping the light with a flat transverse plate.
    lamp_perimeter = ((.407,.748),(.526,.770),(.686,.799),(.790,.824),
                      (.831,.821),(.852,.782),(.850,.735),(.800,.695),
                      (.646,.646),(.535,.632),(.478,.661))
    for sign,side in ((1,"left"),(-1,"right")):
        rows = []
        for x,z in sample_loop(list(lamp_perimeter),.016):
            row = []
            for scale,setback in ((1,.043),(.985,.058),(.957,.080),(.849,.105),
                                  (.58,.125),(.28,.127),(.001,.122)):
                px = .655+(x-.655)*scale
                pz = .738+(z-.738)*scale
                row.append((sign*px,face_y(px,pz,True)+setback,pz))
            rows.append(row)
        panel("Headlamp rear housing "+side,rows,.004,True)
        # The flanged upper support bridges the rear lamp casing, radiator
        # duct and the ledge beneath the fixed fender. Outer deck paint stays clear.
        rows = []
        for i in range(37):
            u = i/36
            x = .396+.453*u
            z = .756+.063*u
            # The leading edge of the deck rises and turns rearward across
            # the headlamp. Follow that edge vertically as well as in plan.
            top = (.793+.065*(x/.811)**2 if x<=.811
                   else .858-.027*((x-.811)/.038)**1.4)-.015
            top += .009*math.exp(-((x-.578)/.077)**4)
            nose_y = face_y(x,top,True)
            rear_y = max(nose_y+.091,-1.900+.054*u*u)
            row = [(sign*x,face_y(x,h,True)+.055,h)
                   for h in (z-.022,z-.010,z,(z+top)/2,top)]
            row.extend([(sign*x,nose_y+.066,top+.002),
                        (sign*x,(nose_y+.066+rear_y)*.5,top-.012),
                        (sign*x,rear_y,z-.004)])
            rows.append(row)
        panel("Headlamp upper tie panel "+side,rows,.005)

    # Spare-wheel recess in the trunk floor, with a return around the tail.
    rows = []
    for i in range(33):
        u = i/16-1
        edge = abs(u)
        row = []
        for j in range(26):
            t = j/25
            y = (1-t)*1.056+t*(2.335-.155*edge**2)
            w = smooth_profile(y,[(1.056,.627),(1.73,.628),(1.835,.750),
                                  (2.02,.771),(2.34,.748)])
            x = u*w
            radius = math.hypot(x/.424,(y-1.842)/.346)
            well = max(0,min(1,(1-radius)/.21))
            z = .336+.022*edge**5-.060*well
            row.append((x,y,z))
        rows.append(row)
    panel("Luggage floor stamping",rows,.006)
    rows = []
    for i in range(33):
        u = i/16-1
        x = u*.755
        row = []
        for z in (.318,.360,.434,.615,.739,.855,.906):
            shell_y = face_y(x,z,False)
            y = min(shell_y-.038,2.317-.147*abs(u)**2)+.010*(z-.4)
            row.append((x,y,z))
        rows.append(row)
    panel("Rear luggage closing panel",rows,.005)
    return carrier
