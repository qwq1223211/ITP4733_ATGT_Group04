"""Compare actual closed meshes at the bonnet seam, shoulder and inner wing datums."""
import bpy
import json
import sys
from pathlib import Path


def inspect(path):
    bpy.ops.wm.open_mainfile(filepath=path)
    objects = {}
    traces = {}
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        points = [tuple(obj.matrix_world @ v.co) for v in obj.data.vertices]
        objects[obj.name] = points
        def trace(key, indices):
            traces[key] = [(-points[i][1], points[i][2]) for i in indices]
        if obj.name == 'Hood_OuterPressing':
            rows = len(points)//18
            for side, index in [('L',0),('R',8)]:
                trace('Bonnet shut line '+side,[9*i+index for i in range(rows)])
        elif obj.name.startswith('Body_FrontFenderCrown'):
            rows = len(points)//8
            for tag,index in [('Wing ridge ',1),('Wing shut line ',3)]:
                trace(tag+obj.name[-1],[4*i+index for i in range(rows)])
        elif obj.name.startswith(('BIW_Inner_apron_', 'BIW_Upper_rail_')):
            apron = 'apron' in obj.name
            width = 6 if apron else 7
            col = 4 if apron else 1
            rows = len(points)//(2*width)
            trace(('Inner apron ' if apron else 'Upper rail ')+('L' if obj.name.endswith('-1') else 'R'),
                  [width*i+col for i in range(rows)])
    return objects,traces


def metrics(trace):
    x0,y0 = trace[0]
    x1,y1 = trace[-1]
    assert all(b[0]>a[0] for a,b in zip(trace,trace[1:]))
    offsets = [1000*(y-y0-(y1-y0)*(x-x0)/(x1-x0)) for x,y in trace]
    return dict(rises=sum(b[1]>a[1]+1e-6 for a,b in zip(trace,trace[1:])),
                maxSagBelowEndChordMm=round(max(0,-min(offsets)),2),
                stationsZYmm=[[round(x*1000,2),round(y*1000,2)] for x,y in trace])


before,after,out=sys.argv[-3:]
old,a=inspect(before)
new,b=inspect(after)
assert old.keys()==new.keys() and a.keys()==b.keys()
changed=[]
for name in old:
    assert len(old[name])==len(new[name])
    if old[name]!=new[name]:
        changed.append(name)
        assert name.startswith(('Body_FrontFender','Hood_OuterPressing','Hood_InnerRib','BIW_Inner_apron_','BIW_Upper_rail_')),name
report={'meshCount':len(new),'changedMeshes':sorted(changed),'traces':{}}
for key in sorted(a):
    result={'before':metrics(a[key]),'after':metrics(b[key])}
    assert result['after']['rises']==0,(key,result)
    report['traces'][key]=result
    print(key, result['before']['maxSagBelowEndChordMm'],result['after']['maxSagBelowEndChordMm'])
Path(out).write_text(json.dumps(report,indent=2))
