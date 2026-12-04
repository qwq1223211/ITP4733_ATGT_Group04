"""Cut real window glazing from the approved shell and build an editable passenger cabin."""
import math
import bmesh
import bpy
from mathutils import Vector, geometry
from sedan_wheels import finish


def glaze(body):
    glass = finish("Cabin glass", (.24, .35, .40), .08, .13)
    glass.diffuse_color = (.20, .30, .32, .16)
    glass.node_tree.nodes.get("Principled BSDF").inputs["Alpha"].default_value = .16
    body.data.materials.append(glass)
    glass_index = len(body.data.materials) - 1
    # Boundaries traced on the supplied shell in orthographic side and top views.
    side_windows = [[(350,153),(386,124),(438,91),(483,74),(529,68),(557,67),(536,145),(411,151)],
                    [(586,67),(649,67),(698,74),(719,86),(750,108),(776,132),(777,138),(577,144)]]
    screens = [[(112,720),(137,608),(341,608),(362,718),(347,727),(299,735),(241,739),(180,735),(133,730)],
               [(115,189),(145,165),(189,149),(239,140),(285,150),(322,163),(357,189),(340,269),(131,272)]]
    bm = bmesh.new()
    bm.from_mesh(body.data)
    def cut(polygon, axis1, axis2, eligible):
        midpoint = sum(polygon, Vector((0,0,0))) / len(polygon)
        bounds = [(min(p[i] for p in polygon), max(p[i] for p in polygon)) for i in (axis1,axis2)]
        def candidates():
            for face in bm.faces:
                if not eligible(face.calc_center_median()):
                    continue
                if all(max(v.co[i] for v in face.verts) >= lo and min(v.co[i] for v in face.verts) <= hi
                       for i,(lo,hi) in zip((axis1,axis2),bounds)):
                    yield face
        planes = []
        for a,b in zip(polygon,polygon[1:] + polygon[:1]):
            n = Vector((0,0,0))
            n[axis1], n[axis2] = b[axis2]-a[axis2], a[axis1]-b[axis1]
            n.normalize()
            if (midpoint-a).dot(n) < 0:
                n.negate()
            planes.append((a,n))
            faces=list(candidates())
            edges={edge for face in faces for edge in face.edges}
            verts={v for edge in edges for v in edge.verts}
            bmesh.ops.bisect_plane(bm, geom=faces+list(edges)+list(verts), dist=.00001,
                                   plane_co=a, plane_no=n)
        count=0
        for face in candidates():
            if all((face.calc_center_median()-a).dot(n) >= -.000015 for a,n in planes):
                face.material_index=glass_index
                count+=1
        if count < 4:
            raise ValueError("Window mask missed the car shell")
    for sign in (-1,1):
        for outline in side_windows:
            cut([Vector((0,(u-528)/220,.8+(200-v)/220)) for u,v in outline],1,2,
                lambda p: .44 < sign*p.x < .837 and p.z > .93)
    for outline in screens:
        cut([Vector(((u-240)/220,(528-v)/220,0)) for u,v in outline],0,1,
            lambda p: p.z > 1.0)
    bm.to_mesh(body.data)
    bm.free()


def build_cabin(root):
    cabin=bpy.data.objects.new("Cabin",None)
    bpy.context.collection.objects.link(cabin)
    cabin.parent=root
    cloth=finish("Seat weave",(.095,.105,.113),0,.83)
    leather=finish("Charcoal upholstery",(.045,.052,.061),0,.63)
    trim=finish("Dash grain",(.065,.079,.087),.02,.60)
    satin=finish("Satin aluminium",(.44,.47,.49),.77,.33)
    dark=finish("Instrument black",(.015,.020,.024),.06,.52)
    pale=finish("Dial markings",(.78,.83,.80),.08,.36)
    red=finish("Seatbelt release",(.44,.055,.038),.07,.43)
    groups={}
    def part(group,o,mat):
        o.data.materials.append(mat)
        groups.setdefault(group,[]).append(o)
        return o
    def box(group,name,xyz,size,mat,bevel=.012,tilt=0):
        bpy.ops.mesh.primitive_cube_add(size=1,location=xyz)
        o=bpy.context.object;o.name=name;o.dimensions=size
        bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
        if bevel:
            b=o.modifiers.new("Moulded edges","BEVEL");b.width=bevel;b.segments=4
            bpy.ops.object.modifier_apply(modifier=b.name)
            b=o.modifiers.new("Face normals","WEIGHTED_NORMAL")
            bpy.ops.object.modifier_apply(modifier=b.name)
        o.rotation_euler.x=tilt
        return part(group,o,mat)
    def pipe(group,coords,radius,mat,cycle=False):
        curve=bpy.data.curves.new(group,"CURVE");curve.dimensions="3D"
        curve.resolution_u=6;curve.bevel_depth=radius;curve.bevel_resolution=2
        path=curve.splines.new("BEZIER");path.bezier_points.add(len(coords)-1)
        for knot,co in zip(path.bezier_points,coords):
            knot.co=co;knot.handle_left_type="AUTO";knot.handle_right_type="AUTO"
        path.use_cyclic_u=cycle
        o=bpy.data.objects.new(group,curve);bpy.context.collection.objects.link(o)
        bpy.context.view_layer.objects.active=o;o.select_set(True)
        bpy.ops.object.select_all(action="DESELECT");o.select_set(True);bpy.ops.object.convert(target="MESH")
        return part(group,o,mat)
    def disk(group,name,x,y,z,r,d,mat):
        bpy.ops.mesh.primitive_cylinder_add(vertices=48,radius=r,depth=d,location=(x,y,z),
                                            rotation=(math.pi/2,0,0))
        o=bpy.context.object;o.name=name
        return part(group,o,mat)
    def section_solid(group, name, sections, mat, rounding=0):
        # Each ordered ring has the same number of vertices. Cap both ends.
        count = len(sections[0])
        vertices = [point for ring in sections for point in ring]
        last = len(vertices) - count
        faces = [tuple(reversed(range(count))), tuple(range(last, last + count))]
        for start in range(0, last, count):
            for i in range(count):
                a, b = start + i, start + (i + 1) % count
                faces.append((a, b, b + count, a + count))
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(vertices, [], faces)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        if rounding:
            bevel = obj.modifiers.new("Radiused trim edges", "BEVEL")
            bevel.width, bevel.segments = rounding, 3
            bpy.ops.object.modifier_apply(modifier=bevel.name)
            normals = obj.modifiers.new("Face normals", "WEIGHTED_NORMAL")
            bpy.ops.object.modifier_apply(modifier=normals.name)
        return part(group, obj, mat)
    def lettering(group,caption,x,y,z,height,mat):
        data=bpy.data.curves.new("Cluster legend","FONT")
        data.body=caption; data.size=height; data.align_x="CENTER"
        o=bpy.data.objects.new("Cluster legend",data);bpy.context.collection.objects.link(o)
        o.location=(x,y,z);o.rotation_euler=(math.pi/2,0,math.pi)
        bpy.ops.object.select_all(action="DESELECT");o.select_set(True)
        bpy.context.view_layer.objects.active=o;bpy.ops.object.convert(target="MESH")
        return part(group,o,mat)
    def seat(group,x,y):
        box(group,"Cushion",(x,y,.487),(.46,.46,.12),leather,.056)
        box(group,"Cloth insert",(x,y-.015,.548),(.31,.38,.033),cloth,.017)
        box(group,"Backrest",(x,y+.212,.795),(.46,.15,.52),leather,.07,-.13)
        box(group,"Back insert",(x,y+.130,.81),(.30,.048,.40),cloth,.023,-.13)
        for lane in (-.09,-.045,0,.045,.09):
            pipe(group,[(x+lane,y-.158,.566),(x+lane,y,.566),(x+lane,y+.13,.566)],.0019,leather)
        for side in (-1,1):
            box(group,"Cushion bolster",(x+side*.196,y,.554),(.089,.41,.068),leather,.033)
            pipe(group,[(x+side*.16,y-.17,.565),(x+side*.165,y,.57),(x+side*.165,y+.17,.57)],.0024,pale)
            pipe(group,[(x+side*.157,y+.10,.642),(x+side*.152,y+.116,.82),(x+side*.142,y+.149,.973)],.0026,cloth)
            pipe(group,[(x+side*.058,y+.238,1.016),(x+side*.058,y+.248,1.096)],.008,satin)
        box(group,"Head restraint",(x,y+.245,1.15),(.258,.133,.16),leather,.054,-.10)
        box(group,"Buckle",(x-(.25 if x>0 else -.25),y+.05,.539),(.035,.052,.078),red,.012)
    for x,tag in [(.343,"Driver seat"),(-.343,"Passenger seat")]:
        seat(tag,x,.035)
    box("Rear bench","Rear cushion",(0,.82,.505),(1.16,.41,.13),cloth,.058)
    box("Rear bench","Rear backrest",(0,1.03,.77),(1.13,.14,.46),leather,.063,-.18)
    for x in (-.39,0,.39):
        box("Rear bench","Rear head restraint",(x,1.048,1.065),(.218,.105,.135),leather,.045)
    box("Cabin lining","Carpet pan",(0,.20,.37),(1.41,1.96,.065),dark,.032)
    box("Cabin lining","Rear parcel shelf",(0,1.16,.985),(1.22,.34,.045),trim,.021)
    # Trim the back of the stamped A/B/C pillars and upper door shoulders.
    # The source paint is single-sided, so without an inside face it vanishes from the seat.
    shell = bpy.data.objects["BodyShell"].data
    inside_vertices, inside_faces, inside_index = [], [], {}
    cabin_centre = Vector((0,.20,.92))
    for face in shell.polygons:
        p = face.center
        if not (-.892 < p.y < 1.74 and .87 < p.z and
                (abs(p.x) > .43 or p.z > 1.28)):
            continue
        if shell.materials[face.material_index].name.startswith("Cabin glass"):
            continue
        if (p-cabin_centre).dot(face.normal) <= 0:
            continue
        indices = []
        for vi in reversed(face.vertices[:]):
            if vi not in inside_index:
                co = shell.vertices[vi].co.copy()
                co.x *= .984
                co.y += (.20 - co.y)*.007
                co.z -= .008
                inside_index[vi] = len(inside_vertices)
                inside_vertices.append(co)
            indices.append(inside_index[vi])
        inside_faces.append(indices)
    lining = bpy.data.meshes.new("Inner window frame")
    lining.from_pydata(inside_vertices,[],inside_faces)
    lining.update()
    frame = bpy.data.objects.new(lining.name,lining)
    bpy.context.collection.objects.link(frame)
    part("Cabin lining",frame,trim)
    # The pillar covers span the gap between the windscreen and the door seals.
    shell_object = bpy.data.objects["BodyShell"]
    for sign in (-1,1):
        pillar = []
        for y,inner,outer in ((-.864,.566,.648),(-.774,.547,.640),(-.65,.522,.622),
                              (-.52,.497,.594),(-.39,.465,.561),(-.31,.445,.543)):
            crown = []
            for x in (inner,(inner+outer)/2,outer):
                hit, point, _, _ = shell_object.ray_cast((sign*x,y,2),(0,0,-1))
                if not hit: raise ValueError("Missing windscreen pillar")
                crown.append((sign*(x-.009),y,point.z-.018))
            pillar.append(crown+[(x,y,z-.018) for x,y,z in reversed(crown)])
        section_solid("Cabin lining","Windscreen pillar cover",pillar,trim,.003)
        sill = []
        for y in (-.802,-.70,-.53,-.26,.12,.46,.83,1.03):
            hit, point, _, _ = shell_object.ray_cast((sign*1.1,y,.948),(-sign,0,0))
            if not hit: raise ValueError("Missing door shoulder")
            outer = abs(point.x)-.001
            sill.append([(sign*.681,y,.902),(sign*.684,y,.937),(sign*(outer-.009),y,.952),
                         (sign*outer,y,.948),(sign*(outer+.004),y,.908)])
        section_solid("Door cards","Upper door capping",sill,trim,.004)
    # Close the gap between the forward dash edge and the bowed lower windscreen seal.
    cowl_sections = []
    for x in (-.685,-.61,-.54,-.40,-.20,0,.20,.40,.54,.61,.685):
        edge = abs(x)/.685
        base_z = 1.086-.106*edge**2
        cowl_sections.append([(x,-.729,.996),(x,-.801,1.010-.027*edge**2),
                              (x,-.879,base_z),(x,-.878,base_z-.019),(x,-.728,.976)])
    section_solid("Cabin lining","Demister shelf",cowl_sections,trim,.003)
    # Follow the measured inner crown. The upper face sits against the roof skin.
    roof_sections = []
    for y, crown in ((-.32,1.426),(-.15,1.466),(.12,1.495),(.40,1.499),(.72,1.489)):
        top = [(x, y, crown - drop - .003) for x, drop in
               ((-.445,.029),(-.24,.009),(0,0),(.24,.009),(.445,.029))]
        roof_sections.append(top + [(x,y,z-.013) for x,y,z in reversed(top)])
    section_solid("Cabin lining", "Contoured headliner", roof_sections, trim)
    for side in (-1,1):
        x=side*.711
        box("Door cards","Door inner panel",(x,.18,.705),(.062,1.64,.40),trim,.029)
        for y in (-.18,.63):
            box("Door cards","Arm rest",(side*.66,y,.734),(.095,.32,.062),leather,.03)
            box("Door cards","Interior release",(side*.663,y-.125,.843),(.019,.095,.019),satin,.008)
    for side in (-1,1):
        belt_x=side*.591
        pipe("Door cards",[(belt_x,.33,1.219),(side*.655,.35,1.06),(side*.689,.37,.889)],.0095,leather)
    # Cockpit working face points toward positive Y, facing the seated occupants.
    box("Dashboard","Dash moulding",(0,-.580,.919),(1.410,.375,.185),trim,.042)
    knee_profile = [(-.73,.905),(-.40,.905),(-.394,.827),(-.436,.750),
                   (-.506,.705),(-.633,.695),(-.73,.729)]
    section_solid("Dashboard", "Lower instrument panel",
                  [[(x,y,z) for y,z in knee_profile] for x in (-.713,.713)], trim, .018)
    box("Dashboard","Passenger inlay",(-.39,-.393,.955),(.48,.011,.012),satin,.004)
    box("Dashboard","Glovebox door",(-.401,-.404,.823),(.464,.026,.098),leather,.015,.40)
    box("Dashboard","Glovebox latch",(-.40,-.380,.842),(.075,.012,.012),satin,.004)
    for side in (-1,1):
        box("Dashboard","Footwell kick trim",(side*.699,-.52,.597),(.047,.39,.40),leather,.018)
    box("Dashboard","Carpeted toe board",(0,-.714,.567),(1.366,.055,.355),leather,.012,-.15)

    dial_z = .924
    box("Instruments","Binnacle",(.341,-.416,dial_z),(.388,.125,.157),leather,.037)
    # An open-bottom eyebrow wraps around the dials and overlaps the upper dash.
    hood_sections = []
    for x, top in ((.145,.940),(.155,.975),(.185,.999),(.218,1.007),
                   (.464,1.007),(.497,.999),(.527,.975),(.537,.940)):
        hood_sections.append([(x,-.491,top-.018),(x,-.385,top),(x,-.319,top-.002),
                              (x,-.319,top-.011),(x,-.387,top-.011),(x,-.491,top-.031)])
    section_solid("Instruments","Instrument cowl",hood_sections,trim,.003)
    tach_mat = finish("Tachometer face", (.015,.020,.024), .06, .52)
    for x, tach in ((.425,True),(.257,False)):
        disk("Instruments","Instrument bezel",x,-.350,dial_z,.068,.012,satin)
        if tach:
            # U grows toward the driver's right (-X), V toward the roof (+Z).
            radius = .061
            rim = [(-radius*math.cos(i*math.tau/64),0,radius*math.sin(i*math.tau/64))
                   for i in range(64)]
            mesh = bpy.data.meshes.new("Tachometer artwork disc")
            mesh.from_pydata([(0,0,0)] + rim, [], [(0,i+1,(i+1)%64+1) for i in range(64)])
            uv = mesh.uv_layers.new(name="Dial artwork")
            for loop in mesh.loops:
                co = mesh.vertices[loop.vertex_index].co
                uv.data[loop.index].uv = (.5 - co.x/(2*radius), .5 + co.z/(2*radius))
            face = bpy.data.objects.new("Tachometer artwork disc",mesh)
            bpy.context.collection.objects.link(face)
            face.location = (x,-.342,dial_z)
            part("Tachometer face",face,tach_mat)
        else:
            disk("Instruments","Speedometer face",x,-.344,dial_z,.061,.004,dark)
        legends = "Tachometer legends" if tach else "Instruments"
        divisions = 32
        for i in range(divisions+1):
            a = math.radians(-126 + i*252/divisions)
            major = i%4 == 0
            tick = box(legends,"Dial graduation",
                       (x-.054*math.sin(a),-.340,dial_z+.054*math.cos(a)),
                       (.0022 if major else .0012,.001,.007 if major else .004),
                       red if tach and i >= 26 else pale,0)
            tick.rotation_euler.y = -a
        for i in range(9):
            a = math.radians(-126 + i*31.5)
            lettering(legends,str(i if tach else i*20),x-.042*math.sin(a),-.339,
                      dial_z+.042*math.cos(a)-.004,.011,pale)
        lettering(legends,"x1000" if tach else "km/h",x,-.339,dial_z-.021,.010,pale)
        if tach:
            lettering(legends,"RPM",x,-.339,dial_z-.031,.008,pale)
        needle = "Tachometer needle" if tach else "Instruments"
        disk(needle,"Needle boss",x,-.333,dial_z,.006,.006,dark)
        a = math.radians(-103 if tach else -126)
        pipe(needle,[(x,-.334,dial_z),
                     (x-.047*math.sin(a),-.334,dial_z+.047*math.cos(a))],.0018,red)

    for x, y, z, width in ((-.55,-.392,.903,.128),(.612,-.392,.903,.108),
                           (-.064,-.363,.832,.113),(.064,-.363,.832,.113)):
        box("Vents","Vent housing",(x,y,z),(width,.018,.043),satin,.007)
        box("Vents","Vent interior",(x,y+.009,z),(width-.010,.007,.036),dark,.004)
        for i in (-1,0,1):
            box("Vents","Vent slat",(x,y+.012,z+i*.010),(width-.016,.005,.004),trim,.0015)
    # The stack rises continuously from the tunnel. Four moulded sides surround
    # the recessed display and overlap its edges, leaving a real lip in profile.
    stack_sections = []
    for z, half_width, rear in ((.511,.097,-.309),(.586,.106,-.295),
                               (.716,.131,-.326),(.810,.148,-.369),(.991,.148,-.399)):
        stack_sections.append([(-half_width,-.514,z),(half_width,-.514,z),
                               (half_width,rear,z),(-half_width,rear,z)])
    section_solid("Centre stack","Centre stack moulding",stack_sections,trim,.008)
    screen_z = .922
    for side in (-1,1):
        box("Centre stack","Display bezel side",(side*.121,-.389,screen_z),
            (.018,.043,.114),leather,.004)
        box("Centre stack","Display bezel edge",(0,-.389,screen_z+side*.052),
            (.230,.043,.012),leather,.003)
    box("Centre stack","Display glass",(0,-.383,screen_z),(.230,.016,.098),dark,.004)
    lettering("Centre stack","P    0 km/h",0,-.374,screen_z+.003,.016,pale)
    lettering("Centre stack","BAY 01",0,-.374,screen_z-.022,.010,pale)
    box("Centre stack","Climate control panel",(0,-.353,.766),(.266,.035,.075),leather,.009)
    for x in (-.076,0,.076):
        disk("Centre stack","Dial collar",x,-.335,.766,.025,.009,dark)
        disk("Centre stack","Climate dial",x,-.327,.766,.021,.014,satin)
        disk("Centre stack","Knob face",x,-.319,.766,.017,.004,dark)
        box("Centre stack","Knob index",(x,-.316,.778),(.0025,.002,.006),pale,.0005)
    box("Centre console","Transmission tunnel",(0,-.024,.518),(.205,.73,.145),leather,.052)
    box("Centre console","Shift surround",(0,-.19,.596),(.14,.19,.018),satin,.009)
    box("Centre console","Shift boot",(0,-.19,.618),(.084,.122,.055),dark,.026)
    box("Centre console","Selector grip",(0,-.176,.674),(.050,.092,.068),leather,.024,-.18)
    box("Centre console","Armrest",(0,.195,.637),(.183,.22,.073),leather,.036)
    steering="Steering wheel"
    centre=Vector((.342,-.184,.935))
    ring=[(centre.x+.158*math.sin(i*math.tau/32),centre.y-.034*math.cos(i*math.tau/32),
           centre.z+.150*math.cos(i*math.tau/32)) for i in range(32)]
    pipe(steering,ring,.017,leather,True)
    box(steering,"Airbag cover",centre,(.159,.066,.103),leather,.037,-.18)
    for side in (-1,1):
        pipe(steering,[(centre.x+side*.058,centre.y,centre.z),(centre.x+side*.112,centre.y-.008,centre.z+.010),
                       (centre.x+side*.145,centre.y-.010,centre.z+.038)],.012,satin)
    pipe(steering,[(centre.x,centre.y,centre.z-.035),(centre.x,centre.y+.019,centre.z-.135)],.015,satin)
    pipe("Steering wheel",[(.342,-.400,.864),(.342,-.278,.897),(.342,-.197,.928)],
         .027,leather)
    # The separate arms hinge under the lower dash. The narrow accelerator sits
    # lower and farther forward than the two wider rubber-faced pedals.
    box("Pedals","Pedal bracket",(.352,-.631,.704),(.319,.051,.042),dark,.008)
    for name,x,y,z,width,height in (("Clutch",.475,-.531,.526,.062,.077),
                                     ("Brake",.355,-.520,.528,.081,.070),
                                     ("Accelerator",.234,-.566,.495,.042,.109)):
        pipe("Pedals",[(x,-.631,.701),(x,-.629,.641),(x,-.598,.589),(x,y-.008,z+.014)],
             .009,satin)
        tilt = -.27
        box("Pedals",name+" backing",(x,y-.004,z),(width+.004,.018,height+.004),satin,.008,tilt)
        box("Pedals",name+" pad",(x,y+.006,z),(width,.015,height),dark,.007,tilt)
        for i in (-1,0,1):
            rise = i*height*.233
            box("Pedals",name+" tread",(x,y+.014-rise*math.sin(tilt),z+rise*math.cos(tilt)),
                (width-.012,.004,.004),trim,.001,tilt)
    box("Rearview mirror","Mirror body",(0,-.388,1.307),(.197,.036,.061),dark,.014)
    box("Rearview mirror","Mirror glass",(0,-.369,1.307),(.180,.005,.046),satin,.002)
    # Windshield height at this point is 1.357 m; the bond pad follows its slope.
    box("Rearview mirror","Windshield bond pad",(0,-.458,1.353),(.036,.053,.008),dark,.003,.515)
    pipe("Rearview mirror",[(0,-.400,1.316),(0,-.427,1.323),(0,-.456,1.352)],.0065,dark)
    # Keep functional assemblies independently editable without a renderer per stitch or dial tick.
    for name,objects in groups.items():
        bpy.ops.object.select_all(action="DESELECT")
        for obj in objects: obj.select_set(True)
        bpy.context.view_layer.objects.active=objects[0]
        if len(objects) > 1:
            bpy.ops.object.join()
        obj=bpy.context.object;obj.name=name;obj.parent=cabin
    return cabin
