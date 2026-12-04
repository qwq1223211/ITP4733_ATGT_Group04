"""Create the editable service assembly in an empty Blender background session."""
import bpy
from math import radians
from mathutils import Vector
from pathlib import Path

source = Path(__file__).resolve().parent
models = source.parents[2] / "Assets" / "CarRepair" / "Models"
models.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0

def material(name, rgb, metallic, roughness):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    shader = m.node_tree.nodes.get("Principled BSDF")
    shader.inputs["Base Color"].default_value = (*rgb, 1)
    shader.inputs["Metallic"].default_value = metallic
    shader.inputs["Roughness"].default_value = roughness
    return m

alloy = material("Cast aluminium", (.30,.32,.34), .78, .42)
graphite = material("Graphite polymer", (.035,.042,.048), .12, .42)
steel = material("Zinc plated steel", (.55,.58,.61), .87, .26)
rubber = material("EPDM rubber", (.018,.021,.023), .0, .74)
yellow = material("Service yellow", (.84,.49,.022), .0, .36)
blue = material("Navy enamel", (.036,.065,.095), .55, .34)
oxide = material("Oxidized casting", (.22,.098,.052), .48, .73)
red = material("Positive terminal cap", (.49,.045,.025), .05, .42)

def mount(name, loc, parent=None):
    o=bpy.data.objects.new(name,None)
    bpy.context.collection.objects.link(o)
    o.parent=parent
    o.location=loc
    o.empty_display_size=.04
    return o

def finish(o, name, loc, mat, parent, bevel):
    o.name=name
    o.parent=parent
    o.location=loc
    o.data.materials.append(mat)
    if bevel:
        mod=o.modifiers.new("Machined edges","BEVEL")
        mod.width=bevel
        mod.segments=3
        mod=o.modifiers.new("Face normals","WEIGHTED_NORMAL")
    return o

def box(name, loc, size, mat, parent, bevel=.008):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o=bpy.context.object
    o.dimensions=size
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    return finish(o,name,loc,mat,parent,bevel)

def cylinder(name, loc, radius, depth, mat, parent, vertices=32):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices,radius=radius,depth=depth)
    return finish(bpy.context.object,name,loc,mat,parent,.002)

def hose(name, points, radius, mat, parent):
    curve=bpy.data.curves.new(name,"CURVE")
    curve.dimensions="3D"
    curve.bevel_depth=radius
    curve.bevel_resolution=3
    path=curve.splines.new("BEZIER")
    path.bezier_points.add(len(points)-1)
    for knot,co in zip(path.bezier_points,points):
        knot.co=co
        knot.handle_left_type=knot.handle_right_type="AUTO"
    obj=bpy.data.objects.new(name,curve)
    bpy.context.collection.objects.link(obj)
    obj.parent=parent
    curve.materials.append(mat)
    return obj

bay=mount("EngineBay",(0,0,0))
engine=mount("EngineAssembly",(0,0,0),bay)
box("CylinderBlock",(0,0,.16),(.48,.63,.32),alloy,engine,.035)
for side in [-1,1]:
    for i in range(5):
        box("Cast reinforcing web",(side*.242,(i-2)*.115,.16),(.026,.025,.22),alloy,engine,.009)
box("CylinderHead",(0,0,.34),(.49,.64,.09),alloy,engine,.016)
cover_mount=mount("Mount_ValveCover",(0,0,.385),engine)
bolt_mounts=[]
for i,(x,y) in enumerate([(-.194,-.254),(.194,-.254),(-.194,.254),(.194,.254)],1):
    bolt_mounts.append(mount(f"Mount_Bolt_{i:02}",(x,y,.095),cover_mount))

def cover(name, mat, damaged):
    root=mount(name,(0,0,0),cover_mount)
    box("Sealing flange",(0,0,.012),(.48,.64,.024),mat,root)
    box("Cover casting",(0,0,.055),(.45,.60,.089),mat,root,.032)
    for i in range(4):
        box("Cast rib",((i-1.5)*.052,0,.102),(.016,.42,.016),mat,root,.007)
    cylinder("Filler neck",(.124,-.13,.105),.048,.036,graphite,root)
    cylinder("Oil filler cap",(.124,-.13,.13),.054,.022,yellow,root,12)
    for point in bolt_mounts:
        cylinder("Bolt seat",point.location,.028,.012,alloy,root)
    ignition=mount("Coil cassette",(0,0,0),root)
    for i in range(4):
        y=-.208+i*.138
        box("Coil housing",(-.052,y,.118),(.094,.073,.037),graphite,ignition,.011)
        box("Coil connector",(-.112,y,.118),(.041,.039,.028),rubber,ignition,.005)
        box("Connector lock",(-.116,y,.134),(.016,.023,.005),steel,ignition,.002)
        hose("Coil lead",[(-.127,y,.119),(-.147,y+.009,.117),(-.161,y+.020,.112)],.005,rubber,ignition)
    hose("Ignition harness",[(-.164,-.222,.112),(-.159,-.08,.117),(-.162,.094,.114),(-.163,.23,.11)],.010,rubber,ignition)
    if damaged:
        hose("Visible split",[(-.18,-.14,.100),(-.125,-.085,.101),(-.143,-.04,.101),(-.08,.008,.102)],.004,rubber,root)
    return root

good=cover("ValveCover_Serviceable",graphite,False)
bad=cover("ValveCover_Damaged",oxide,True)
for idx,anchor in enumerate(bolt_mounts,1):
    root=mount(f"Bolt_{idx:02}",(0,0,.005),anchor)
    cylinder("Threaded shank",(0,0,-.012),.009,.028,steel,root)
    cylinder("Washer",(0,0,.004),.024,.006,steel,root)
    cylinder("Hex head",(0,0,.016),.017,.018,steel,root,6)

battery=mount("Battery",(-.48,.07,0),bay)
box("Battery case",(0,0,.16),(.285,.37,.31),graphite,battery,.018)
box("Battery lid",(0,0,.326),(.29,.38,.022),rubber,battery)
for sign,mat in [(-1,graphite),(1,red)]:
    cylinder("Battery post",(sign*.085,-.12,.35),.018,.033,steel,battery)
    box("Terminal boot",(sign*.085,-.138,.372),(.058,.065,.026),mat,battery)

radiator=mount("Radiator",(0,-.46,0),bay)
box("Radiator core",(0,0,.18),(1.015,.056,.35),graphite,radiator,.009)
for z in range(14):
    box("Cooling fin",(0,-.031,.035+z*.022),(.96,.009,.006),alloy,radiator,.001)
for sign in [-1,1]:
    box("End tank",(sign*.515,0,.18),(.055,.085,.36),rubber,radiator)
hose("Upper radiator hose",[(.48,-.46,.30),(.46,-.29,.38),(.36,-.19,.39),(.23,-.10,.33)],.024,rubber,bay)
box("Air cleaner housing",(.42,.12,.20),(.265,.32,.225),graphite,bay,.019)
for i in range(5):
    box("Filter lid rib",(.42,.015+i*.048,.317),(.19,.012,.012),graphite,bay,.004)
hose("Air intake",[(.42,.25,.24),(.39,.35,.30),(.27,.35,.34),(.19,.26,.35)],.037,rubber,bay)
box("Bay crossmember",(0,.43,.055),(1.22,.075,.10),blue,bay)
cowl=mount("Cowl enclosure",(0,.40,.08),bay)
box("Firewall shield",(0,.012,.23),(1.22,.042,.43),graphite,cowl,.019)
box("Cowl cover",(0,-.015,.454),(1.24,.14,.032),rubber,cowl,.014)
for side in (-1,1):
    for i in range(6):
        box("Wiper vent",(side*(.21+i*.052),-.035,.472),(.027,.063,.005),graphite,cowl,.002)
reservoir_mat=material("Coolant reservoir",(.66,.69,.58),.03,.48)
reservoir=mount("Coolant expansion tank",(-.47,-.26,.10),bay)
box("Tank moulding",(0,0,.105),(.23,.18,.192),reservoir_mat,reservoir,.036)
box("Weld seam",(0,0,.105),(.233,.183,.012),graphite,reservoir,.006)
cylinder("Pressure cap",(-.037,-.021,.212),.048,.025,graphite,reservoir)
box("Pressure cap marker",(-.038,-.022,.226),(.041,.009,.003),yellow,reservoir,.001)
hose("Expansion return",[(-.38,-.22,.247),(-.34,-.27,.28),(-.31,-.43,.31)],.011,rubber,bay)
for side in (-1,1):
    x=-.48+side*.085
    hose("Battery lead",[(x,-.065,.355),(x+side*.025,-.09,.363),(x+side*.04,-.13,.26),
                         (x+side*.046,-.15,.17)],.009,red if side>0 else rubber,bay)
rail=mount("Fuel rail",(0,0,0),engine)
hose("Fuel rail tube",[(.239,-.24,.34),(.247,-.04,.35),(.24,.225,.34)],.014,alloy,rail)
for i in range(4):
    y=-.205+i*.138
    hose("Intake runner",[(.225,y,.305),(.28,y,.338),(.31,y,.29),(.308,y,.222)],.023,graphite,engine)
    box("Injector socket",(.243,y,.361),(.037,.028,.031),graphite,rail,.006)
    box("Injector retainer",(.243,y,.381),(.021,.012,.008),steel,rail,.002)
cylinder("Oil service tube",(-.267,-.17,.298),.010,.14,alloy,engine)
hose("Dipstick loop",[(-.267,-.17,.366),(-.284,-.17,.383),(-.277,-.17,.406),
                      (-.253,-.17,.404),(-.251,-.17,.380),(-.267,-.17,.366)],.005,yellow,engine)
mount("Mount_HoodHinge",(0,.45,.51),bay)
mount("Mount_EngineStand",(0,0,0),bay)

def select_tree(obj):
    bpy.ops.object.select_all(action="DESELECT")
    for item in [obj,*obj.children_recursive]:
        item.select_set(True)
    bpy.context.view_layer.objects.active=obj

def export(name):
    bpy.ops.export_scene.fbx(filepath=str(models/name),use_selection=True,axis_forward="-Z",axis_up="Y",add_leaf_bones=False,bake_anim=False)

select_tree(bay)
for o in [bad,*bad.children_recursive]:
    o.select_set(False)
export("EngineBay.fbx")
# Export the replacement with its pivot at the origin, for swapping on the same mount.
bad.parent=None
bad.location=(0,0,0)
select_tree(bad)
export("ValveCover_Damaged.fbx")
bad.parent=cover_mount
for o in [bad,*bad.children_recursive]:
    o.hide_set(True)
    o.hide_render=True
select_tree(engine)
scene=bpy.context.scene
scene.unit_settings.system="METRIC"
scene.display.shading.color_type="MATERIAL"
scene.display.shading.light="STUDIO"
scene.display.shading.show_cavity=True
scene.display.shading.cavity_type="WORLD"
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=="VIEW_3D":
            area.spaces.active.shading.color_type="MATERIAL"
            area.spaces.active.region_3d.view_distance=2.1
            area.spaces.active.region_3d.view_location=(0,0,.21)
bpy.ops.wm.save_as_mainfile(filepath=str(source/"EngineBay.blend"))
print("SERVICE_ASSEMBLY_READY",len(bolt_mounts),"bolt mounts")

