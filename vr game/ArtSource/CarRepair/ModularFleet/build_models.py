"""Build the three serviceable bodies. Run with Blender -b -P build_models.py -- <Unity asset folder>."""
from pathlib import Path
import bpy, bmesh, json, sys, re, runpy, math
from collections import defaultdict
from mathutils import Vector, Matrix
from math import pi, sin, cos
HERE = Path(__file__).resolve().parent
OUTPUT = Path(sys.argv[-1]).resolve()
OUTPUT.mkdir(parents=True, exist_ok=True)
groups = defaultdict(list)
pivots = {}
finishes = {}
specs = {'Ashford64':(.84,1.34,.333,2.13,-2.13,.94), 'MarlinHatch':(.79,1.08,.305,1.82,-1.83,.90), 'CourierVan':(.87,1.25,.36,2.13,-2.31,1.13)}
def xyz(p):
    return Vector((p[0],-p[1],p[2]))
def center(o):
    v=o.matrix_world @ (sum((Vector(v) for v in o.bound_box),Vector())/8)
    return v.x,-v.y,v.z
def surface(name, rgb, metallic=0, rough=.48):
    if name in finishes:return finishes[name]
    m=bpy.data.materials.get(name) or bpy.data.materials.new(name)
    linear=[((int(rgb[i:i+2],16)/255+.055)/1.055)**2.4 for i in (0,2,4)]
    m.diffuse_color=(*linear,1);m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*linear,1)
    bs.inputs['Metallic'].default_value=metallic;bs.inputs['Roughness'].default_value=rough
    finishes[name]=m
    return m
def mesh(path, name, verts, faces, mat, bevel=0):
    me=bpy.data.meshes.new(name);me.from_pydata([xyz(p) for p in verts],[],faces);me.update()
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(me);bm.free()
    ob=bpy.data.objects.new(name,me);bpy.context.scene.collection.objects.link(ob);me.materials.append(mat)
    if bevel:
        mod=ob.modifiers.new('Pressed radius','BEVEL');mod.width=bevel;mod.segments=3
        ob.modifiers.new('Face normals','WEIGHTED_NORMAL')
    groups[path].append(ob);return ob
def loft(path,name,rings,mat,bevel=0):
    n=len(rings[0]);faces=[tuple(reversed(range(n))),tuple(range(n*(len(rings)-1),n*len(rings)))]
    for j in range(len(rings)-1):
        for i in range(n):faces.append((j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i))
    return mesh(path,name,sum(rings,[]),faces,mat,bevel)
def box(path,name,p,size,mat,bevel=.008):
    x,d,h=p;w,l,z=[v/2 for v in size]
    return loft(path,name,[[(x-w,d-l,H),(x+w,d-l,H),(x+w,d+l,H),(x-w,d+l,H)] for H in [h-z,h+z]],mat,bevel)
def tube(path,name,a,b,r,mat,n=24):
    a,b=Vector(a),Vector(b);axis=(b-a).normalized()
    u=axis.cross(Vector((1,0,0)) if abs(axis.x)<.8 else Vector((0,1,0))).normalized();v=axis.cross(u)
    return loft(path,name,[[tuple(p+r*(u*cos(t*2*pi/n)+v*sin(t*2*pi/n))) for t in range(n)] for p in (a,b)],mat)
def wall(path,name,quad,offset,mat):
    return loft(path,name,[quad,[tuple(a+b for a,b in zip(v,offset)) for v in quad]],mat,.005)
def classify_sedan(o,parent):
    n=o.name;x,d,h=center(o);s='L' if x<0 else 'R'
    if parent in ('Bonnet A','Bonnet B'):return None
    if 'door ' in parent:
        leaf='Glass' if n.startswith('Side glazing') else 'Trim board' if n.startswith('Door trim') else 'Mirror' if 'Mirror' in n else 'Skin and frame'
        return 'Sides/'+parent+'/'+leaf
    if parent.startswith('Wing'):return 'Nose/'+parent
    if parent.startswith('Wheel'):
        leaf='Tyre' if n.startswith('Road tyre') else 'Centre cap' if n.startswith('Hubcap') else 'Fasteners' if n.startswith('Wheel nut') else 'Rim'
        return 'Running gear/'+parent+'/'+leaf
    if parent=='Cabin furnishings':
        if n.startswith('Floor pan'):return None
        leaf='Dashboard' if n.startswith('Instrument') else 'Steering wheel' if n.startswith(('Steering','Wheel spoke')) else 'Floor' if n.startswith('Floor') else 'Rear bench' if d<-.40 else 'Seat '+s
        return 'Cabin/'+leaf
    if parent=='Powertrain':
        if n.startswith(('Air cleaner','Filter top')):return None
        leaf='Radiator' if n.startswith(('Radiator','Cooling fin')) else 'Battery' if n.startswith('Battery') else 'Cooling hose' if n.startswith('Top hose') else 'Valve cover' if n.startswith(('Valve cover','Cover rib')) else 'Exhaust manifold' if n.startswith('Exhaust runner') else 'Engine'
        return 'Engine bay/'+leaf
    if parent=='Passenger cell':
        if n.startswith(('Rear lamp','Stop lamp','Lens flute')):return 'Tail/Lamp '+s
        if n.startswith(('Roof crown','Rain gutter')):return 'Structure/Roof'
        if n.startswith('Wiper'):return 'Nose/Wiper '+s+'/'+('Blade' if 'blade' in n else 'Arm')
        return 'Structure/Body frame'
    if parent=='Chassis':
        if n.startswith(('Firewall','Driveshaft')):return None
        if n.startswith(('Muffler','Exhaust')):return 'Underbody/Exhaust'
        if n.startswith(('Axle','Driveshaft','Rear final')):return 'Underbody/Driveline'
        if n.startswith('Wheelhouse'):return 'Structure/Wheel tubs'
        return 'Underbody/Frame'
    return {'Grille and lamps':'Nose/Grille and lamps','Front bumper':'Nose/Bumper','Rear bumper':'Tail/Bumper','Windscreen':'Cabin/Windscreen','Rear window':'Cabin/Backlight','Deck lid':'Tail/Boot lid'}.get(parent)
def classify_fleet(o,van):
    n=re.sub(r'\.\d+$','',o.name);x,d,h=center(o);s='L' if x<0 else 'R'
    wheel='Wheel '+('F' if d>0 else 'R')+s
    door='Sides/Front door '+s+'/'
    if n in ('Underbody','Bonnet and nose','Luggage sill','Barn door','Rear door glass','Utility stripe','Fleet orange line','Dashboard lower','Brake rotor'):return None
    if n in ('Radial casing','Rain channel','Shoulder siping','Pressed spoke','Centre cap'):return None
    if n=='Rolled alloy lip':return 'Running gear/'+wheel+'/Rim'
    if n=='Formed fender and belt':
        if van and -.28<d<.795:return None
        return ('Nose/Wing '+s) if d>.68 else 'Structure/Body frame'
    if n=='Black arch moulding':return 'Nose/Wing '+s if d>0 else 'Structure/Body frame'
    if n in ('Driver window','Side cab glazing'):return door+'Glass'
    if n.startswith('Mirror'):return door+'Mirror'
    if n in ('Front door pressing','Flush handle','Cab handle','Door upper frame','Vent frame','Door top frame','Door waist brightwork'):return door+'Skin and frame'
    if n.startswith(('Hatch backlight','Rear hatch spoiler')):return 'Tail/Liftgate/'+('Glass' if n=='Hatch backlight' else 'Frame')
    if n in ('Tail lamp','Reverse band'):return 'Tail/Lamp '+s
    if n.startswith(('Rear rub','Rear number')):return 'Tail/Bumper'
    if n.startswith(('Front rub','Front number')):return 'Nose/Bumper'
    if n.startswith(('Headlamp','Fluted headlamp','Corner indicator')):return 'Nose/Headlamp '+s
    if n.startswith('Grille'):return 'Nose/Grille'
    if n in ('Rolled roof panel','Roof drip rail','Ladder carrier','Roof rack saddle'):return 'Structure/Roof'
    if n in ('Dash crash pad','Cluster binnacle'):return 'Cabin/Dashboard'
    if n.startswith(('Steering','Horn pad')):return 'Cabin/Steering wheel'
    if n.startswith(('Gear lever','Gear knob')):return 'Cabin/Shifter'
    if n.startswith(('Seat','Side bolster','Head restraint','Stitched')):return 'Cabin/Seat '+s
    if n=='Cabin floor':return None
    if n=='Windscreen':return 'Cabin/Windscreen'
    if n=='Wiper':return 'Nose/Wiper '+s
    return 'Structure/Body frame'
def donor(car):
    if car=='Ashford64':
        file=HERE.parent/'Ashford64/build_ashford.py'
        src=file.read_text().partition('# The native exchange')[0]
        ns={'__file__':str(file)};exec(compile(src,str(file),'exec'),ns)
        bpy.context.view_layer.update()
        for key,col in ns['groups'].items():
            for o in list(col.objects):
                group=classify_sedan(o,key)
                if group:groups[group].append(o)
                else:bpy.data.objects.remove(o,do_unlink=True)
        return bpy.data.materials['Oxide red enamel'], ns['hood']
    van=car=='CourierVan'
    api=runpy.run_path(str(HERE.parent/'ShiftVehicles/build_fleet.py'));api['start']();api['body'](van,assembled_doors=True)
    if van:api['wheel'](.88,.36,-1.25,.36,1)
    bpy.context.view_layer.update()
    for ob in list(bpy.context.scene.objects):
        # Convert the fleet source from nose +Y to the sedan nose -Y.
        ob.data.transform(Matrix.Diagonal((1,-1,1,1)));ob.data.flip_normals();ob.data.update()
    bpy.context.view_layer.update()
    for ob in list(bpy.context.scene.objects):
        key=classify_fleet(ob,van)
        if key:groups[key].append(ob)
        else:bpy.data.objects.remove(ob,do_unlink=True)
    for key,rgb in api['palette'].items():
        m=surface(key+'_'+rgb,rgb,.55 if key=='steel' else .20 if key in ('cream','lagoon') else .05,.24 if key in ('glass','steel') else .40)
        if key=='glass':
            bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Alpha'].default_value=.44;m.diffuse_color=(*m.diffuse_color[:3],.44)
    return bpy.data.materials['cream_D9C9AB' if van else 'lagoon_3C8688'], None

for filename in ('bonnet_geometry.py','service_geometry.py','export_layers.py'):
    source=HERE/filename
    exec(compile(source.read_text(),str(source),'exec'))
for car in specs:
    groups.clear();pivots.clear();finishes.clear()
    paint,sedan_profile=donor(car)
    details(car,paint,sedan_profile)
    assemble(car,paint)
