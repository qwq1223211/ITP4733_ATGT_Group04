"""Audit every separately selectable mesh, plus dimensional checks on each road tyre."""
import bpy,json,sys
from pathlib import Path
from math import atan2,hypot,pi,cos,sin
from mathutils import Vector
root=Path(__file__).resolve().parent
report={}
for car in ('Ashford64','MarlinHatch','CourierVan'):
    bpy.ops.wm.open_mainfile(filepath=str(root/(car+'.blend')))
    inventory={};tyres={};nodes={o.name.replace(' - ','/'):o for o in bpy.context.scene.objects}
    for path,ob in sorted(nodes.items()):
        if ob.type!='MESH':continue
        mesh=ob.data;mesh.calc_loop_triangles()
        pts=[ob.matrix_world @ v.co for v in mesh.vertices]
        lo=Vector([min(v[i] for v in pts) for i in range(3)]);hi=Vector([max(v[i] for v in pts) for i in range(3)])
        degenerate=0
        for tri in mesh.loop_triangles:
            a,b,c=[pts[v] for v in tri.vertices]
            if (b-a).cross(c-a).length_squared<1e-20:degenerate+=1
        inventory[path]=dict(triangles=len(mesh.loop_triangles),degenerate=degenerate,zeroNormals=sum(v.normal.length_squared<.25 for v in mesh.vertices),dimensions=[round(v,5) for v in hi-lo],materials=[m.name for m in mesh.materials])
        if path.endswith('/Tyre'):
            centroid=(lo+hi)/2
            samples=[]
            for j in range(72):
                phi=2*pi*j/72
                samples.append(max((v.y-centroid.y)*cos(phi)+(v.z-centroid.z)*sin(phi) for v in pts))
            tyres[path]=dict(width=round(hi.x-lo.x,4),horizontalDiameter=round(hi.y-lo.y,4),verticalDiameter=round(hi.z-lo.z,4),contactHeight=round(lo.z,4),radialSupportVariation=round(max(samples)-min(samples),5))
    assert len(tyres)==4
    report[car]=dict(parts=inventory,standardTyres=tyres)
Path(sys.argv[-1]).write_text(json.dumps(report,indent=1))
