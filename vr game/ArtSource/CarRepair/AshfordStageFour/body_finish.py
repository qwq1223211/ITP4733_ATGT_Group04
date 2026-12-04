"""Refine only the lamp inserts and raise the exhaust beneath the signed-off body."""
import math
import bpy
from mathutils import Vector

PIPES=('Exhaust_Downpipe','Exhaust_CentreResonator','Exhaust_TailTube',
       'Exhaust_Muffler','Exhaust_RolledTailpipe')
TRAY=('Underbody_Formed_engine_splash_tray','SplashTray_ExhaustPassageHem','SplashTray_PipeHeatCollar')
BOWLS=tuple('LampFront'+side+lamp+'_ReflectorAlloy' for side in 'LR' for lamp in ('Inner','Outer'))

def ramp(a,b,x):
    t=max(0.,min(1.,(x-a)/(b-a)))
    return t*t*(3.-2.*t)

def exhaust():
    # Lift the visible pipework as a connected run. At the front union retain
    # the flange and the top of its riser while bringing the lower bend up.
    import ancillaries
    route=[(.209,.343,1.680),(.209,.326,1.680),(.209,.274,1.671),
           (.196,.236,1.613),(.137,.239,1.470),(.119,.248,.85),
           (.112,.249,.35),(.111,.254,.07)]
    old=bpy.data.objects['Exhaust_Downpipe']
    formed=ancillaries.line('ChassisRails','NewForwardBend',route,.022,'Bay Rotor Iron',14,.025)
    old.data=formed.data
    bpy.data.objects.remove(formed,do_unlink=True)
    for name in PIPES[1:]:
        obj=bpy.data.objects[name]
        for v in obj.data.vertices:
            v.co.z+=.030
            if name=='Exhaust_TailTube':
                # Carry the inlet tube through the rolled front wall of the silencer.
                v.co.y+=.027*ramp(1.540,1.729,v.co.y)
        obj.data.update()
    # Re-form the local stamping for the raised hot pipe. The pressed perimeter,
    # front mounts and bore in the heat collar stay registered to their hosts.
    for name in TRAY:
        obj=bpy.data.objects[name]
        for v in obj.data.vertices:
            x,h,z=v.co.x,v.co.z,-v.co.y
            width=1.-ramp(.085,.22,abs(x-.154))
            foreaft=ramp(.83,1.16,z)*(1.-ramp(1.687,1.79,z))
            upper=1.-ramp(.27,.303,h)
            v.co.z+=.022*width*foreaft*upper
            if name=="SplashTray_PipeHeatCollar":
                v.co.y-=.0045*ramp(.267,.302,h)
        obj.data.update()

def bowls():
    # Interpolate the original stamped parabola in radius. Keep both the front
    # aperture and the inner bulb collar at the original XYZ coordinates.
    stations=(1,.92,.77,.58,.37,.17,0)
    def depth(t):return t*(.26+.74*t)
    for name in BOWLS:
        ob=bpy.data.objects[name]
        source=ob.data
        count=len(source.vertices)//len(stations)
        assert count==28
        nose=[v.co.copy() for v in source.vertices[:count]]
        bulb=[v.co.copy() for v in source.vertices[-count:]]
        rings=[]
        for index,t in enumerate(stations):
            for f in ((t,(t+stations[index+1])/2) if index+1<len(stations) else (t,)):
                rings.append([Vector((b.x+(n.x-b.x)*f,b.y+(n.y-b.y)*depth(f),b.z+(n.z-b.z)*f))
                              for n,b in zip(nose,bulb)])
        faces=[(j*count+i,j*count+(i+1)%count,(j+1)*count+(i+1)%count,(j+1)*count+i)
               for j in range(len(rings)-1) for i in range(count)]
        mesh=bpy.data.meshes.new(name+'_BlendedPressing')
        mesh.from_pydata([p for row in rings for p in row],[],faces)
        mesh.materials.append(source.materials[0])
        # Preserve the original front-facing winding and smooth the optical
        # face across the new stations without smoothing into the chrome bezel.
        mesh.update()
        if mesh.polygons[0].normal.dot(source.polygons[0].normal)<0:
            mesh.flip_normals()
        for face in mesh.polygons:face.use_smooth=True
        ob.data=mesh

def build():
    exhaust()
    bowls()
    bpy.context.view_layer.update()


