"""Measure selected neighbouring parts on the saved Blender models."""
import bpy,sys,json,math
from pathlib import Path
from mathutils import Vector,Matrix
from mathutils.bvhtree import BVHTree
root=Path(__file__).resolve().parent
results={}
def surface(obj,turn=None):
    meshes=[o for o in [obj,*obj.children_recursive] if o.type=='MESH']
    vs=[];fs=[]
    for o in meshes:
        off=len(vs);world=o.matrix_world
        if turn is not None:world=turn @ world
        vs.extend([world @ v.co for v in o.data.vertices])
        mesh=o.data;mesh.calc_loop_triangles()
        fs.extend([tuple(off+i for i in tri.vertices) for tri in mesh.loop_triangles])
    return BVHTree.FromPolygons(vs,fs,all_triangles=True)
for car in ('Ashford64','MarlinHatch','CourierVan'):
    bpy.ops.wm.open_mainfile(filepath=str(root/(car+'.blend')))
    nodes={o.name.replace(' - ','/'):o for o in bpy.context.scene.objects}
    pairs=[('Engine bay/Airbox/Cartridge','Engine bay/Airbox/Lower tray'),('Engine bay/Airbox/Cartridge','Engine bay/Airbox/Lid'),('Nose/Wing L','Running gear/Wheel FL/Tyre'),('Nose/Wing R','Running gear/Wheel FR/Tyre'),('Running gear/Wheel RR/Tyre','Underbody/Corner RR/Brake disc')]
    for corner in ('FL','FR','RL','RR'):
        pairs.append(('Running gear/Wheel '+corner+'/Rim','Underbody/Corner '+corner+'/Hub flange'))
    for k in ('L','R'):
        pairs.append(('Sides/Front door '+k+'/Glass','Sides/Front door '+k+'/Trim board'))
    if car=='MarlinHatch':pairs.append(('Cabin/Dashboard/Fan switch','Cabin/Dashboard/Loom plug'))
    data={}
    for a,b in pairs:data[a+' | '+b]=len(surface(nodes[a]).overlap(surface(nodes[b])))
    # Check the folded edges against the grille carrier as well as the main
    # panels. A trim piece showing through the skin may only intersect at zero degrees.
    neighbours = ('Nose/Lower air guide', 'Nose/Front carrier', 'Nose/Grille',
                  'Nose/Headlamp', 'Nose/Wing', 'Nose/Wiper', 'Structure/Inner wing',
                  'Engine bay/', 'Cabin/Windscreen')
    fixed = {path: surface(obj) for path,obj in nodes.items()
             if obj.type=='MESH' and path.startswith(neighbours) and 'Hinge mounts' not in path}
    for path in ('Nose/Bonnet','Nose/Replacement bonnet'):
        if path not in nodes:continue
        pivot=nodes[path].matrix_world.translation
        for angle in (0,3,10,25,45,58,60):
            turn=Matrix.Translation(pivot) @ Matrix.Rotation(-math.radians(angle),4,'X') @ Matrix.Translation(-pivot)
            for leaf in ('Skin','Reinforcements'):
                target=path+'/'+leaf
                moving=surface(nodes[target],turn)
                for neighbour,stationary in fixed.items():
                    data[f'{target} {angle} | {neighbour}']=len(moving.overlap(stationary))
    for side in ('L','R'):
        door=nodes['Sides/Front door '+side];pos=door.matrix_world.translation
        s=1 if pos.x>0 else -1
        for angle in (0,20,40,60):
            turn=Matrix.Translation(pos) @ Matrix.Rotation(-s*math.radians(angle),4,'Z') @ Matrix.Translation(-pos)
            for b in ('Nose/Wing '+side,'Cabin/Seat '+side):
                data['Door '+side+' %d | '%angle+b]=len(surface(door,turn).overlap(surface(nodes[b])))
    results[car]=data
Path(sys.argv[-1]).write_text(json.dumps(results,indent=2))
