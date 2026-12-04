"""Build the workshop equipment in metres. The working face points towards Blender -Y."""
from pathlib import Path
from math import cos, pi, radians, sin
import sys
import struct
import zlib
import bpy
from mathutils import Vector

src=Path(__file__).resolve().parent
out=src.parents[2]/"Assets/CarRepair/Models"
out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
palette={
    "Powder coat":(.10,.13,.15), "Drawer face":(.18,.21,.23), "Steel":(.49,.53,.55),
    "Machined black":(.038,.044,.050), "Rubber":(.024,.027,.03), "Safety yellow":(.98,.59,.027),
    "Beech":(.53,.36,.21), "Signal red":(.58,.045,.022), "Tool blue":(.035,.17,.27),
    "LCD":(.028,.045,.055), "Porcelain":(.76,.79,.78), "Perforated enamel":(.085,.145,.165)
}
mats={}
for name,rgb in palette.items():
    m=bpy.data.materials.new(name); m.diffuse_color=(*rgb,1); mats[name]=m

def group(name):
    obj=bpy.data.objects.new(name,None)
    bpy.context.collection.objects.link(obj)
    return obj

def mesh(obj,name,mat,pos,bevel):
    obj.name=name
    obj.parent=current
    obj.location=pos
    obj.data.materials.append(mats[mat])
    if bevel:
        edge=obj.modifiers.new("Formed edges","BEVEL"); edge.width=bevel; edge.segments=3
        obj.modifiers.new("Weighted face normals","WEIGHTED_NORMAL")
    return obj

def box(name,pos,size,mat,bevel=.004):
    bpy.ops.mesh.primitive_cube_add(size=1)
    obj=bpy.context.object; obj.dimensions=size
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    return mesh(obj,name,mat,pos,bevel)

def cyl(name,pos,radius,depth,mat,axis="Z",sides=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=sides,radius=radius,depth=depth)
    obj=mesh(bpy.context.object,name,mat,pos,.002)
    if axis=="Y": obj.rotation_euler.x=radians(90)
    if axis=="X": obj.rotation_euler.y=radians(90)
    return obj

def bar(name,a,b,width,mat):
    a,b=Vector(a),Vector(b)
    obj=box(name,(a+b)/2,(width,width,(b-a).length),mat)
    obj.rotation_euler=(b-a).to_track_quat("Z","Y").to_euler()
    return obj

def tube(name, points, radius, mat):
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    curve.resolution_u = 1
    curve.bevel_depth = radius
    curve.bevel_resolution = 2
    curve.use_fill_caps = True
    path = curve.splines.new("POLY")
    path.points.add(len(points)-1)
    for point, xyz in zip(path.points, points):
        point.co = (*xyz, 1)
    obj = bpy.data.objects.new(name, curve)
    bpy.context.collection.objects.link(obj)
    obj.parent = current
    curve.materials.append(mats[mat])
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    return obj

def ring(name, pos, outer, inner, depth, mat, bore_sides=24, axis="Z"):
    # A recessed bore with a machined rim, including the six flat socket faces.
    verts, faces = [], []
    for height, radius, sides in [(0,outer,24),(depth,outer,24),(depth,inner,bore_sides),(0,inner,bore_sides)]:
        for j in range(24):
            angle = j*2*pi/24
            sector = 2*pi/sides
            r = radius*cos(sector/2)/cos(angle % sector-sector/2) if sides < 24 else radius
            verts.append((r*cos(angle),r*sin(angle),height))
    for band in range(4):
        for j in range(24):
            k = (j+1)%24
            a, b = band*24, ((band+1)%4)*24
            faces.append((a+j,a+k,b+k,b+j))
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    obj = bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(obj)
    mesh(obj,name,mat,pos,0)
    if axis == "Y": obj.rotation_euler.x = radians(90)
    return obj

def caster(x,y,r,brake):
    cyl("Caster tread",(x,y,r),r,.034,"Rubber","X")
    cyl("Caster hub",(x,y,r),r*.47,.041,"Steel","X")
    for side in [-1,1]:
        bar("Pressed wheel fork",(x+side*.025,y,r),(x+side*.025,y+.018,r*2.16),.014,"Steel")
    box("Swivel plate",(x,y+.018,r*2.16),(.078,.078,.015),"Powder coat")
    if brake:
        box("Wheel brake pedal",(x,y-.035,r*1.80),(.052,.065,.014),"Machined black")

def tray(name,x,y,z,w,d,h,mat):
    box(name+" bed",(x,y,z+.003),(w,d,.006),mat)
    for side in [-1,1]:
        box(name+" rail",(x+side*(w-.006)/2,y,z+h/2),(.006,d,h),mat)
        box(name+" lip",(x,y+side*(d-.006)/2,z+h/2),(w,.006,h),mat)

def desk_grain(obj):
    # Project the main grain along the slab length, with metre-based UV density.
    uv = obj.data.uv_layers.active.data
    for poly in obj.data.polygons:
        for loop in poly.loop_indices:
            v = obj.data.vertices[obj.data.loops[loop].vertex_index].co
            u = v.y if abs(poly.normal.x)>.9 else v.x
            t = v.y if abs(poly.normal.z)>.9 else v.z
            uv[loop].uv = (u/1.2+.5,t/.72+.5)

def finish(name):
    children=list(current.children)
    changed={"Workbench","ServiceDesk","EngineStand","VehicleLift","SupplyReturn","AirService","CartHardware"}
    if "--station-refit" in sys.argv and name not in changed: return
    # Keep an editable assembly in the blend, export its visible parts at a common origin.
    bpy.ops.object.select_all(action="DESELECT")
    combined=None
    if name in {"AirService","SupplyReturn","CartHardware"}:
        # These attachments have no moving or individually referenced parts in Unity.
        deps=bpy.context.evaluated_depsgraph_get()
        copies=[]
        for obj in children:
            data=bpy.data.meshes.new_from_object(obj.evaluated_get(deps))
            part=bpy.data.objects.new("Export detail",data)
            bpy.context.collection.objects.link(part)
            part.matrix_world=obj.matrix_world.copy()
            part.select_set(True)
            copies.append(part)
        bpy.context.view_layer.objects.active=copies[0]
        bpy.ops.object.join()
        combined=bpy.context.object
        combined.name=name+" assembly"
        bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    else:
        for obj in [current,*children]: obj.select_set(True)
        bpy.context.view_layer.objects.active=current
    bpy.ops.export_scene.fbx(filepath=str(out/(name+".fbx")),use_selection=True,axis_forward="-Z",axis_up="Y",bake_anim=False,add_leaf_bones=False)
    if combined: bpy.data.objects.remove(combined,do_unlink=True)

def cabinet(x,y,w,d,top,rows):
    box("Carcass",(x,y,top/2+.022),(w,d,top-.044),"Powder coat",.015)
    h=(top-.14)/rows
    for i in range(rows):
        z=.09+(i+.5)*h
        box("Drawer",(x,y-d/2-.006,z),(w-.042,.024,h-.012),"Drawer face",.006)
        box("Drawer pull",(x,y-d/2-.035,z+h*.28),(w*.77,.047,.018),"Steel")
    for side in [-1,1]:
        for end in [-1,1]:
            cyl("Adjustable foot",(x+side*(w*.5-.06),y+end*(d*.5-.06),.035),.024,.07,"Machined black")

current=group("Workbench")
for x in [-.91,0,.91]: cabinet(x,0,.87,.74,.85,4 if x else 6)
desk_grain(box("Bench top",(0,0,.89),(2.83,.85,.075),"Beech",.015))
box("Splash rail",(0,.38,.98),(2.8,.04,.14),"Steel")
panel=box("Wall panel",(0,.40,1.54),(2.8,.046,1.03),"Perforated enamel",.014)
for face in panel.data.polygons:
    for loop in face.loop_indices:
        point=panel.data.vertices[panel.data.loops[loop].vertex_index].co
        panel.data.uv_layers.active.data[loop].uv=(point.x/.032,point.z/.032)
for layer in [1.22,1.57,1.93]:
    box("Mount rail",(0,.355,layer),(2.7,.025,.022),"Steel")
    for x in [-1.30,1.30]:
        box("Rail saddle",(x,.365,layer),(.065,.046,.052),"Machined black")
        cyl("Rail fixing",(x,.337,layer),.009,.009,"Steel","Y",6)
for x in [-1.39,1.39]:
    box("Panel return",(x,.37,1.54),(.016,.068,1.02),"Drawer face")
box("Socket carrier",(-.58,.314,1.58),(1.21,.068,.067),"Machined black")
for i in range(9):
    x=-1.10+i*.13
    z=1.58
    ring("Socket",(x,.286,z),.022+i*.002,.013+i*.0015,.073,"Steel",6,"Y")
    cyl("Socket locating pin",(x,.282,z),.008,.022,"Machined black","Y")
box("Driver support rail",(.58,.347,1.67),(.90,.029,.045),"Steel")
for i in range(6):
    x=.23+i*.14
    tip=1.42+.017*(i%3)
    cyl("Driver shaft",(x,.294,(tip+1.70)/2),.006,1.70-tip,"Steel")
    ring("Driver socket",(x,.294,1.655),.031,.018,.021,"Machined black")
    box("Socket tang",(x,.324,1.666),(.028,.046,.018),"Machined black")
    cyl("Driver handle",(x,.294,1.755),.024,.149,"Tool blue",sides=12)
    cyl("Driver collar",(x,.294,1.696),.029,.026,"Rubber")
    cyl("Driver cap",(x,.294,1.828),.023,.014,"Rubber")
tray("Parts dish",-1.19,.18,.928,.30,.20,.025,"Steel")
finish("Workbench"); current.location.x=-4

current=group("Wrench")
box("Forged shank",(0,0,.009),(.026,.225,.016),"Steel",.006)
cyl("Ratchet head",(0,-.105,.012),.035,.02,"Steel")
cyl("Square drive",(0,-.105,-.007),.012,.024,"Machined black",sides=4)
box("Grip",(0,.10,.012),(.038,.10,.027),"Rubber",.012)
finish("Wrench"); current.location.x=-6

current=group("ServiceDesk")
cabinet(-.48,0,.42,.66,.95,3)
desk_grain(box("Desk slab",(0,0,.99),(1.5,.80,.065),"Beech",.013))
for y in [-.28,.28]: box("Desk leg",(.62,y,.48),(.045,.045,.96),"Powder coat")
box("Display foot",(0,.13,1.045),(.35,.23,.025),"Machined black")
box("Display arm",(0,.20,1.24),(.065,.055,.38),"Powder coat")
box("Display bezel",(0,.15,1.43),(.71,.052,.425),"Machined black",.014)
box("Screen",(0,.12,1.43),(.676,.012,.39),"LCD")
box("Keyboard",(0,-.18,1.04),(.48,.14,.02),"Machined black")
for j in range(4):
    for i in range(14):
        box("Key",(-.206+i*.031,-.224+j*.028,1.055),(.025,.021,.009),"Drawer face",.001)
bpy.ops.mesh.primitive_uv_sphere_add(segments=24,ring_count=12,radius=1)
mouse=mesh(bpy.context.object,"Mouse shell","Machined black",(.36,-.18,1.039),0)
mouse.scale=(.033,.056,.020)
for face in mouse.data.polygons: face.use_smooth=True
box("Mouse footing",(.36,-.18,1.028),(.044,.076,.010),"Rubber",.004)
box("Scroll wheel",(.36,-.159,1.057),(.008,.016,.006),"Rubber",.002)
box("Job clipboard",(-.49,.12,1.032),(.216,.29,.012),"Powder coat")
box("Blank ticket stock",(-.49,.115,1.041),(.196,.266,.005),"Porcelain")
box("Spring clip",(-.49,.244,1.048),(.068,.018,.011),"Steel")
ring("Cable grommet",(.33,.30,1.022),.028,.017,.006,"Rubber")
tube("Display loom",[(0,.184,1.35),(.028,.220,1.29),(.04,.24,1.12),(.09,.25,1.07),(.25,.27,1.056),(.33,.30,1.04),(.33,.30,.98)],.008,"Rubber")
box("Undertop cable raceway",(.17,.31,.935),(.82,.072,.058),"Powder coat")
finish("ServiceDesk"); current.location.x=-8

current=group("EngineStand")
for x in [-.35,.35]:
    box("Base rail",(x,0,.12),(.075,1.02,.075),"Powder coat")
    for y in [-.40,.40]:
        cyl("Caster",(x,y,.065),.065,.042,"Rubber","X")
        cyl("Axle",(x,y,.065),.018,.054,"Steel","X")
box("Bridge",(0,.36,.14),(.78,.085,.085),"Powder coat")
box("Upright",(0,.36,.58),(.100,.1,.91),"Signal red")
for x in [-.32,.32]: bar("Diagonal brace",(x,.30,.16),(0,.36,.62),.042,"Signal red")
cyl("Rotary mount",(0,.26,.98),.09,.22,"Steel","Y")
box("Mount plate",(0,.12,.99),(.43,.06,.28),"Powder coat")
for side in [-1,1]:
    for row in [-1,1]:
        a=(side*.15,.105,.99+row*.085)
        b=(side*.22,-.075,1.13+row*.075)
        bar("Engine adaptor arm",a,b,.040,"Steel")
        cyl("Adaptor sleeve",b,.034,.085,"Machined black","Y")
        cyl("Adaptor fastener",(b[0],b[1]+.048,b[2]),.022,.016,"Steel","Y",6)
    for y in [-.40,.40]:
        for face in [-1,1]:
            bar("Stand wheel fork",(side*.35+face*.031,y,.065),(side*.35+face*.031,y+.026,.122),.014,"Steel")
cyl("Rotary index pin",(.084,.248,1.015),.013,.09,"Steel","X")
ring("Index pin pull",(.133,.248,1.015),.028,.021,.005,"Steel",axis="Y")
finish("EngineStand"); current.location.x=-10

current=group("ScrapBin")
box("Bin base",(0,0,.11),(.78,.63,.08),"Powder coat")
for sign in [-1,1]:
    box("Bin side",(sign*.375,0,.46),(.038,.64,.68),"Drawer face")
    box("Bin end",(0,sign*.302,.46),(.76,.038,.68),"Powder coat")
    box("Top side rail",(sign*.375,0,.81),(.052,.67,.038),"Steel")
    box("Top end rail",(0,sign*.304,.81),(.78,.052,.038),"Steel")
    for end in [-1,1]: cyl("Caster",(sign*.29,end*.23,.061),.06,.036,"Rubber","X")
finish("ScrapBin"); current.location.x=-12

current=group("VehicleLift")
for sign in [-1,1]:
    x=sign*1.32
    box("Bolted foot",(x,0,.037),(.47,.58,.074),"Machined black")
    box("Lift column",(x,0,1.60),(.20,.31,3.12),"Powder coat",.012)
    box("Mast guide",(x-sign*.104,0,1.64),(.025,.14,2.65),"Steel")
    box("Carriage",(x-sign*.08,0,.40),(.22,.34,.37),"Safety yellow")
    for end in [-1,1]:
        # Saddle centers match the four reinforced rocker stations on the sedan.
        root = Vector((x-sign*.078, end*.082, .335))
        tip = Vector((sign*.695, end*.72, .335))
        bar("Arm sleeve", root, root.lerp(tip,.63), .112, "Safety yellow")
        bar("Telescoping arm", root.lerp(tip,.53), tip, .084, "Safety yellow")
        cyl("Swing pivot", root, .068, .148, "Machined black")
        cyl("Adjuster", (tip.x,tip.y,.383), .044,.080, "Steel")
        cyl("Pad carrier", (tip.x,tip.y,.416), .084,.028, "Safety yellow")
        cyl("Lift pad", (tip.x,tip.y,.447), .073,.036, "Rubber", sides=48)
        for side in [-1,1]:
            cyl("Anchor bolt",(x+side*.167,end*.206,.090),.022,.022,"Steel",sides=6)
            cyl("Anchor washer",(x+side*.167,end*.206,.077),.032,.007,"Steel")
    box("Column base weld",(x,0,.085),(.216,.326,.022),"Powder coat",.008)
    box("Wheel track",(sign*.72,0,.11),(.42,4.75,.22),"Machined black")
box("Control housing",(-1.47,0,1.28),(.13,.26,.37),"Powder coat")
cyl("Emergency stop",(-1.55,0,1.35),.035,.032,"Signal red","X")
cyl("Cable gland",(-1.49,.06,1.084),.019,.03,"Machined black")
tube("Mast control cable",[(-1.49,.06,1.085),(-1.49,.06,1.02),(-1.48,.07,.99),(-1.44,.11,.97),(-1.42,.14,.96)],.009,"Rubber")
finish("VehicleLift"); current.location.x=-15

current=group("PartsCabinet")
box("Cabinet shell",(0,0,1.06),(1.18,.64,2.06),"Powder coat",.023)
for sign in [-1,1]:
    box("Pressed door",(sign*.287,-.327,1.07),(.56,.029,1.97),"Drawer face",.012)
    box("Door grip",(sign*.065,-.364,1.13),(.025,.054,.23),"Steel")
    for row in range(3):
        box("Vent",(sign*.287,-.347,.30+.042*row),(.35,.012,.015),"Machined black")
finish("PartsCabinet"); current.location.x=-17

current=group("PartsRack")
for x in [-.57,.57]:
    for y in [-.22,.22]:
        box("Shelf post",(x,y,.80),(.042,.042,1.58),"Steel")
for level in range(3):
    z=.22+.47*level
    box("Shelf",(0,0,z),(1.19,.51,.036),"Powder coat")
    for col in range(3):
        x=(col-1)*.36
        box("Bin base",(x,0,z+.046),(.32,.41,.045),"Tool blue")
        for s in [-1,1]:
            box("Bin wall",(x+s*.148,0,z+.135),(.022,.41,.19),"Tool blue")
        box("Bin back",(x,.192,z+.14),(.31,.023,.20),"Tool blue")
        box("Bin lip",(x,-.192,z+.086),(.31,.023,.085),"Tool blue")
        box("Stock label",(x,-.207,z+.090),(.13,.008,.034),"Porcelain")
finish("PartsRack"); current.location.x=-19

current=group("SupplyReturn")
cabinet(0,0,1.20,.55,.86,3)
desk_grain(box("Supply worktop",(0,0,.88),(1.20,.55,.04),"Beech",.009))
for i,x in enumerate([-.37,0,.37]):
    tray("Stock box",x,.038,.90,.31,.34,.066,"Tool blue")
    box("Bin tag holder",(x,-.136,.934),(.17,.013,.045),"Machined black")
    for j in range(5):
        px=x+(j%3-1)*.067
        py=-.016+.077*(j//3)
        if i==0: ring("Stock washer",(px,py,.908),.022,.010,.006,"Steel")
        elif i==1:
            tube("Stock spring clip",[(px-.014,py+.015,.913),(px-.019,py-.012,.913),
                  (px-.012,py-.022,.913),(px+.012,py-.022,.913),(px+.020,py-.012,.913),
                  (px+.014,py+.015,.913)],.003,"Steel")
        else:
            cyl("Stock screw",(px,py,.916),.008,.045,"Steel","Y")
            cyl("Screw head",(px,py-.026,.916),.014,.012,"Steel","Y",6)
finish("SupplyReturn"); current.location.x=-21

current=group("AirService")
# Wall mount: the backplate is at local Y=0. The reel projects into the room.
box("Wall saddle",(0,-.012,0),(.38,.024,.37),"Powder coat")
for x in [-.15,.15]:
    for z in [-.145,.145]: cyl("Wall fixing",(x,-.028,z),.014,.012,"Steel","Y",6)
for x in [-.14,.14]:
    bar("Reel bracket",(x,-.03,-.12),(x,-.25,.02),.036,"Steel")
cyl("Drum core",(0,-.26,.022),.133,.238,"Machined black","X")
for side in [-1,1]:
    cyl("Reel cheek",(side*.139,-.26,.022),.194,.022,"Tool blue","X",48)
    cyl("Axle cap",(side*.157,-.26,.022),.045,.022,"Steel","X")
turns=6
tube("Wound rubber hose",[(-.111+.222*j/216,-.26+.150*cos(j*2*pi*turns/216),
      .022+.150*sin(j*2*pi*turns/216)) for j in range(217)],.015,"Rubber")
tube("Parked hose",[(.111,-.110,.022),(.108,-.106,-.070),(.099,-.117,-.203),(.084,-.137,-.293)],.015,"Rubber")
cyl("Stop ball",(.084,-.137,-.292),.032,.033,"Tool blue")
cyl("Quick coupling",(.084,-.137,-.337),.019,.060,"Steel",sides=12)
tube("Air supply",[(-.16,-.08,.047),(-.30,-.068,.047),(-.34,-.060,.086),(-.34,-.060,.43),(-.39,-.06,.48),(-1.32,-.06,.48)],.016,"Steel")
box("Supply junction",(-1.36,-.046,.48),(.12,.085,.115),"Drawer face")
for x in [-.98,-.56]: box("Pipe saddle",(x,-.052,.48),(.025,.073,.052),"Powder coat")
finish("AirService"); current.location.x=-23

current=group("CartHardware")
for x in [-.29,.29]:
    for y in [-.49,.49]: caster(x,y,.054,y<0)
tray("Lower shelf",0,0,.207,.64,1.04,.029,"Powder coat")
for x in [-.245,.245]:
    bar("Handle lug",(x,.544,.755),(x,.578,.742),.025,"Steel")
tube("Push rail",[(-.245,.549,.752),(-.245,.570,.747),(-.222,.579,.742),
     (.222,.579,.742),(.245,.570,.747),(.245,.549,.752)],.014,"Steel")
finish("CartHardware"); current.location.x=-25

# A small periodic grain tile shared by both wood slabs; colours modulate the beech finish.
def write_grain():
    width,height=512,256
    rows=bytearray()
    for y in range(height):
        rows.append(0)
        t=2*pi*y/height
        for x in range(width):
            u=2*pi*x/width
            drift=.18*sin(u+2*sin(3*t))+.12*sin(2*u-3*t)
            grain=sin(63*t+drift*4)+.57*sin(93*t+drift*7)+.32*sin(119*t+2*u)
            board=(y*6)//height
            shade=226+[2,-4,4,-2,0,3][board]+int(4.7*grain+2.1*sin(9*t+drift))
            if (y*6)%height < 6: shade-=12
            rows.extend((shade,min(255,shade+1),min(255,shade+2)))
    write_tile("BeechGrain",width,height,rows)

def write_tile(name,width,height,rows):
    def chunk(kind,data):
        return struct.pack(">I",len(data))+kind+data+struct.pack(">I",zlib.crc32(kind+data))
    png=b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",width,height,8,2,0,0,0))
    (out.parent/"Textures"/(name+".png")).write_bytes(png+chunk(b"IDAT",zlib.compress(rows,9))+chunk(b"IEND",b""))

def write_panel():
    side=64
    rows=bytearray()
    for y in range(side):
        rows.append(0)
        for x in range(side):
            dx,dy=x-31.5,y-31.5
            r=(dx*dx+dy*dy)**.5
            shade=244
            if r<6.2: shade=96+int(35*r/6.2)
            elif r<8.4: shade=213+int(34*dy/r)
            rows.extend((shade,shade,shade))
    write_tile("ToolPanelPerforation",side,side,rows)

write_grain()
write_panel()
bpy.ops.wm.save_as_mainfile(filepath=str(src/"Equipment.blend"))

