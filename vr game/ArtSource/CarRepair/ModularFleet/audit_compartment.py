"""Check open-bonnet sightlines and cabin separation on the saved Blender geometry."""
import bpy,sys,json
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
root,out=map(Path,sys.argv[-2:])
result={}
def tree(objects):
    points=[];faces=[]
    for ob in objects:
        if ob.type!='MESH':continue
        base=len(points);me=ob.data;me.calc_loop_triangles()
        points.extend(ob.matrix_world @ v.co for v in me.vertices)
        faces.extend(tuple(base+k for k in tri.vertices) for tri in me.loop_triangles)
    return BVHTree.FromPolygons(points,faces,all_triangles=True)
for car,wall,nose,w in [('Ashford64',.708,2.00,.49),('MarlinHatch',.952,1.72,.54),('CourierVan',1.022,2.03,.61)]:
    bpy.ops.wm.open_mainfile(filepath=str(root/(car+'.blend')))
    obs={o.name.replace(' - ','/'):o for o in bpy.context.scene.objects if o.type=='MESH'}
    opened=tree(o for p,o in obs.items() if not p.startswith('Nose/Bonnet') and 'Replacement' not in p and 'Loaded tyre' not in p)
    lid=tree([obs['Nose/Bonnet/Skin']])
    invisible={}
    focus=1.38 if car=='Ashford64' else 1.37 if car=='MarlinHatch' else 1.49
    views=[('Top',None),('Front',(0,-nose-.60,1.72)),('Left',(-1.02,-(wall+nose)/2,1.62)),('Right',(1.02,-(wall+nose)/2,1.62)),
           ('Elevated front',(-.27,-focus-.94,1.96)),('Oblique left',(-.98,-focus-.29,1.50)),('Oblique right',(.98,-focus-.29,1.50))]
    for view,eye in views:
        misses=0
        for i in range(35):
            for j in range(31):
                xy=(w*2*((i+.5)/35-.5),-(wall+(nose-wall)*(j+.5)/31))
                entry=lid.ray_cast(Vector((*xy,2)),Vector((0,0,-1)))[0]
                assert entry is not None,(car,xy)
                pt=entry-Vector((0,0,.016))
                direction=(pt-Vector(eye)).normalized() if eye else Vector((0,0,-1))
                if opened.ray_cast(pt,direction)[0] is None:misses+=1
        invisible[view]=misses
    overlaps={}
    for path in ('Cabin/Floor','Cabin/Rear bench','Tail/Load floor','Engine bay/Bulkhead','Structure/Lower bulkhead','Structure/Inner wing L','Structure/Inner wing R','Underbody/Engine splash shield','Underbody/Tunnel guard'):
        if path not in obs:continue
        bvh=tree([obs[path]])
        for other in ('Underbody/Gearbox','Underbody/Driveline','Underbody/Exhaust','Engine bay/Engine','Engine bay/Airbox/Cartridge','Engine bay/Battery','Engine bay/Radiator','Cabin/Seat L','Cabin/Seat R','Running gear/Wheel FL/Tyre','Running gear/Wheel FR/Tyre','Running gear/Wheel RL/Tyre','Running gear/Wheel RR/Tyre'):
            if other in obs:overlaps[path+' | '+other]=len(bvh.overlap(tree([obs[other]])))
    result[car]=dict(raysPerView=1085,groundSightlines=invisible,intersections=overlaps)
out.write_text(json.dumps(result,indent=2))
