"""Dress the four exterior paddle pulls within their approved longitudinal envelope."""
import bpy
import math
from mathutils import Vector
from doors import _mesh, _rounded

def build():
    for side in ('FL','FR','RL','RR'):
        tag='Door'+side
        sign=-1 if side[1]=='L' else 1
        skin=bpy.data.objects[tag+'_OuterSkin']
        back=bpy.data.objects[tag+'_FingerPocket']
        pull=bpy.data.objects[tag+'_Pull']
        zc=(min(-v.co.y for v in back.data.vertices)+max(-v.co.y for v in back.data.vertices))/2
        yc=(min(v.co.z for v in back.data.vertices)+max(v.co.z for v in back.data.vertices))/2
        bpy.data.objects.remove(back,do_unlink=True)
        bpy.data.objects.remove(pull,do_unlink=True)
        def point(u,v,offset):
            z,y=zc+u,yc+v
            hit,p,_,_=skin.ray_cast(Vector((sign*1.05,-z,y)),Vector((-sign,0,0)))
            if not hit:raise ValueError('Pull outside door '+tag)
            return (p.x+sign*offset,-z,y)
        def rim(w,h,rad,offset,up=0):
            path=_rounded([(-w/2,-h/2),(-w/2,h/2),(w/2,h/2),(w/2,-h/2)],rad,6)
            return [point(u,v+up,offset) for u,v in path]
        # Return, rolled edge, throat and bottom of the recessed finger well.
        _mesh(tag+'_Panel__PaddleEscutcheon',[rim(.147,.041,.012,.001),rim(.150,.041,.012,.005),
            rim(.147,.038,.011,.0076),rim(.126,.026,.009,.0074),rim(.116,.019,.007,.0026)],'trim')
        # Curved underside and a small turning lip below the top-hinged paddle.
        rows=[]
        for u,scale in [(-.063,.55),(-.062,.79),(-.059,.96),(-.054,1),(0,1),(.054,1),(.059,.96),(.062,.79),(.063,.55)]:
            rows.append([point(u,.009+v*scale,h) for v,h in ((.006,.006),(.008,.009),(.006,.0118),(.001,.0142),
                        (-.005,.0148),(-.007,.0134),(-.006,.0114),(-.001,.0102),(.003,.0073))])
        _mesh(tag+'_OuterHandle__Paddle',rows,'Door Satin nickel')
        for i,u in enumerate((-.051,.051)):
            _mesh(tag+'_OuterHandle__Heel'+str(i),[rim(.009,.008,.002,.003),rim(.009,.008,.002,.008)],'Door Satin nickel')
            ob=bpy.data.objects[tag+'_OuterHandle__Heel'+str(i)]
            ob.location.y=-u
            ob.location.z=.013
