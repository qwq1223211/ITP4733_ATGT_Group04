"""Editable period passenger compartment for Ashford. Coordinates are vehicle XYZ metres."""
import math
from pathlib import Path
import sys
import bpy
import bmesh
from mathutils import Vector
HERE=Path(__file__).resolve().parent
TWO=HERE.parent/'AshfordStageTwo'
if str(TWO) not in sys.path:sys.path.insert(0,str(TWO))
import lids

DASH='CabinDashboard'
SEAT='CabinSeats'
FLOOR='CabinCarpet'
WHEEL='SteeringWheel'
WHEEL_HUB=(-.393,.872,.257)
MATS={
    'DashVinyl':((.065,.067,.061),0,.60),
    'HardTrim':((.088,.086,.075),.04,.52),
    'Recess':((.024,.026,.024),.03,.68),
    'BrushedMetal':((.36,.37,.34),.70,.35),
    'Walnut':((.16,.084,.046),.07,.42),
    'SeatVelour':((.285,.267,.225),0,.94),
    'SeatBolster':((.242,.232,.205),0,.83),
    'Piping':((.128,.126,.109),0,.65),
    'Carpet':((.099,.098,.088),0,.97),
    'Stitch':((.38,.348,.287),0,.86),
    'Needle':((.70,.21,.080),.05,.40),
    'SafetyRed':((.45,.089,.050),.04,.53),
}


def materials():
    for key,(rgb,metal,rough) in MATS.items():
        name='Cabin_'+key
        m=bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.diffuse_color=(*rgb,1);m.metallic=metal;m.roughness=rough;m.use_nodes=True
        b=m.node_tree.nodes.get('Principled BSDF')
        b.inputs['Base Color'].default_value=(*rgb,1);b.inputs['Roughness'].default_value=rough
        b.inputs['Metallic'].default_value=metal
    m=bpy.data.materials.get('S4_GaugeArtworkSource') or bpy.data.materials.new('S4_GaugeArtworkSource')
    m.use_nodes=True
    node=m.node_tree.nodes.new('ShaderNodeTexImage')
    node.image=bpy.data.images.load(str(HERE/'CabinInstruments.png'),check_existing=True)
    m.node_tree.links.new(node.outputs['Color'],m.node_tree.nodes.get('Principled BSDF').inputs['Base Color'])
    m.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value=.62


def tag(ob,group):
    ob['stage4_group']=group
    if group==WHEEL:ob['pivot_vehicle']=WHEEL_HUB
    return ob


def mesh(name,verts,faces,mat,group,smooth=False):
    return tag(lids.mesh(name,verts,faces,'Cabin_'+mat,smooth),group)


def rows(name,loops,mat,group=DASH,closed=False,smooth=True):
    return tag(lids.rings(name,loops,'Cabin_'+mat,closed,smooth),group)


def roundrect(w,h,r,k=4):
    r=min(w*.49,h*.49,r)
    return [(sx*(w/2-r)+r*math.cos(a+j*math.pi/(2*k)),sy*(h/2-r)+r*math.sin(a+j*math.pi/(2*k)))
            for sx,sy,a in ((1,1,0),(-1,1,math.pi/2),(-1,-1,math.pi), (1,-1,3*math.pi/2)) for j in range(k+1)]


def panel(name,c,wh,heights,mat,g=DASH,tilt=.0,k=3,up=False,closed=False):
    # Size factors permit stepped flanges, rolled edges and open annular bezels.
    x,y,z=c;w,h=wh
    def station(d,sw,sh,r):
        points=roundrect(w*sw,h*sh,r,k)
        if up:return [(x+u,y+d,z+v) for u,v in points]
        return [(x+u,y+v,z+v*tilt+d) for u,v in points]
    return rows(name,[station(*p) for p in heights],mat,g,closed)


def pad(name,c,w,h,depth,r,mat,g=DASH,tilt=0,up=False):
    b=min(.004,depth*.22,r*.50)
    tiny=min(w,h)<.009 or depth<.004
    levels=[(0,1,1,r),(depth,1-b/w,1-b/h,r)] if tiny else [
        (0,.985,.975,r),(depth-b,1,1,r),(depth,1-b/w,1-b/h,r)]
    return panel(name,c,(w,h),levels,mat,g,tilt,k=1 if r<=.006 else 2,up=up)


def circle(x,y,r,n=40):
    return [(x+r*math.cos(i*math.tau/n),y+r*math.sin(i*math.tau/n)) for i in range(n)]


def cyl(name,c,axis,profile,mat,g=DASH,n=18,closed=False):
    c=Vector(c);d=Vector(axis).normalized()
    u=d.cross(Vector((0,1,0)) if abs(d.y)<.9 else Vector((0,0,1))).normalized();v=d.cross(u)
    loops=[[c+t*d+r*(u*math.cos(i*math.tau/n)+v*math.sin(i*math.tau/n)) for i in range(n)] for t,r in profile]
    return rows(name,loops,mat,g,closed)


def pipe(name,path,r,mat,g=DASH,n=7,closed=False):
    ps=[Vector(p) for p in path];k=len(ps)
    tangents=[]
    for i in range(k):
        a=ps[(i-1)%k] if closed else ps[max(0,i-1)]
        b=ps[(i+1)%k] if closed else ps[min(k-1,i+1)]
        tangents.append((b-a).normalized())
    d=tangents[0]
    basis=d.cross(Vector((0,1,0)) if abs(d.y)<.9 else Vector((0,0,1))).normalized()
    loops=[]
    for i,(p,d) in enumerate(zip(ps,tangents)):
        if i:basis=tangents[i-1].rotation_difference(d)@basis
        v=d.cross(basis)
        loops.append([p+r*(basis*math.cos(j*math.tau/n)+v*math.sin(j*math.tau/n)) for j in range(n)])
    return rows(name,loops,mat,g,closed)


def print_face(name,c,points,physical_bounds,uvbox,g=DASH,tilt=.15):
    # UV0 uses the full 1024 source. Registered atlas remap preserves these coordinates.
    cx,cy,cz=c
    ob=mesh(name,[(cx+x,cy+y,cz+y*tilt) for x,y in points],[tuple(range(len(points)))],'Recess',g)
    ob.data.materials.clear();ob.data.materials.append(bpy.data.materials['S4_GaugeArtworkSource'])
    # The driver's side of the panel is the vehicle -Z face (Blender +Y).
    if ob.data.polygons[0].normal.y<0:
        ob.data.flip_normals()
    uv=ob.data.uv_layers.new(name='UVMap')
    w,h=physical_bounds;l,t,r,b=uvbox
    for loop in ob.data.loops:
        x,y=points[loop.vertex_index]
        uv.data[loop.index].uv=((l+(r-l)*(x/w+.5))/1024,1-(b-(b-t)*(y/h+.5))/1024)
    return ob


def dash():
    # Cross-car sections follow the windshield toe and taper away from the door cards.
    shape=[(.690,.622),(.690,.558),(.707,.533),(.804,.522),(.854,.510),(.893,.478),
           (.913,.469),(.935,.482),(.949,.520),(.960,.674),(.968,.775),(.954,.823),(.897,.823),(.745,.767)]
    loops=[]
    for x in (-.724,-.717,-.683,-.58,-.40,-.21,0,.21,.40,.58,.683,.717,.724):
        edge=(abs(x)/.724)**3
        loops.append([(x,y-.024*edge,z+.048*edge-.046*edge*max(0,(z-.69)/.14)) for y,z in shape])
    rows('Dash_UpperPad',loops,'DashVinyl')
    glass=bpy.data.objects['Glass_Windscreen']
    toe={}
    for v in glass.data.vertices:
        p=glass.matrix_world@v.co
        if p.z<.988:
            x=round(p.x,4);toe[x]=min(toe.get(x,99),-p.y)
    lip=[]
    for x,z in sorted(toe.items()):
        e=(abs(x)/.724)**3
        lip.append([(x,.961-.024*e,.744+.028*e),(x,.969-.017*e,.775+.020*e),
                    (x,.979-.006*e,z-.022),(x,.984,z-.008),
                    (x,.982,z-.002),(x,.974,z-.002),(x,.954-.024*e,.747+.028*e)])
    rows('Dash_ScuttleDemisterShelf',lip,'DashVinyl')
    for s in (-1,1):
        # Tapered end caps and kick panels hide the white body cavity through an open door.
        panel('Dash_EndCap', (s*.702,.793,.556),(.050,.183),
              [(.003,.84,.92,.009),(.011,1,1,.011),(.064,1.0,.98,.011)],'HardTrim',tilt=.17)
        pts=[(s*x,y,z) for x,y,z in ((.707,.344,.372),(.707,.346,.742),(.704,.677,.777),
             (.714,.729,.622),(.719,.601,.515),(.717,.425,.398))]
        rows('Dash_KickPanel', [pts,[(x+s*.006,y,z) for x,y,z in pts]],'Carpet')
    # Driver binnacle is a hollow hood with projecting upper visor and bevelled reveals.
    cx=-.359
    outer=[(-.241,-.054),(-.245,.017),(-.237,.055),(-.219,.079),(-.181,.091),
           (-.096,.102),(.060,.101),(.168,.087),(.217,.075),(.236,.052),(.239,.012),(.235,-.054)]
    outer+= [(.202,-.064),(-.205,-.064)]
    loops=[]
    for zz,sx,sy in ((.558,.92,.85),(.514,1.01,1.02),(.478,1,1),(.470,.975,.96),
                      (.477,.926,.806),(.534,.926,.806)):
        loops.append([(cx+x*sx,1.001+y*sy,zz+y*.10) for x,y in outer])
    rows('Dash_InstrumentHood',loops,'DashVinyl',closed=True)
    panel('Dash_ClusterCarrier',(cx,1.004,.521),(.464,.141),[(-.002,.98,.94,.022),
          (.001,1,1,.023),(.013,1,1,.023)],'Recess',tilt=.16)
    for name,x,r,box,angle in [('Speedometer',-.455,.057,(4,4,380,380),-133),('Tachometer',-.321,.057,(388,4,764,380),-132)]:
        c=(x,1.007,.515)
        gauge_bezel(name,c,r)
        print_face('Dial_'+name+'Face',c,circle(0,0,r-.002,52),(2*(r-.002),2*(r-.002)),box)
        needle(name,c,.044,angle)
    c=(-.207,1.006,.515)
    panel('Dial_AuxiliaryBezel',c,(.084,.114),[(.004,1.04,1.04,.012),(-.002,1,1,.011),
          (-.004,.95,.96,.010),(.001,.935,.945,.009)],'HardTrim',tilt=.15,closed=True)
    print_face('Dial_FuelTemperatureFace',c,roundrect(.078,.107,.009),(.078,.107),(766,0,1023,334))
    needle('Fuel',(-.207,1.023,.513),.019,-17)
    needle('Temperature',(-.207,.977,.5055),.019,13)
    c=(-.392,1.073,.501)
    panel('Switch_TelltaleHousing',(-.392,1.073,.5025),(.154,.019),
          [(0,.985,.96,.002),(.002,1,1,.002),(.028,1,1,.002)],'Recess',tilt=.15,k=2)
    print_face('Switch_IndicatorStrip',c,roundrect(.148,.015,.002),(.148,.015),(0,701,508,756))
    # Cutouts have real setback and fins, backed with a dark slotted cavity.
    for name,x,y,z,w,h in [('Driver',-.647,.854,.530,.103,.063),('Passenger',.628,.857,.527,.119,.063),
                            ('CenterLeft',-.057,.887,.477,.101,.052),('CenterRight',.058,.887,.477,.101,.052)]:
        vent(name,x,y,z,w,h)
    # Full-width passenger veneer is interrupted by vents and the glove-box shut line.
    panel('Dash_PassengerVeneer',(.341,.845,.509),(.424,.074),[(-.001,1,1,.014),(.004,1,1,.014),
          (.006,.996,.97,.013)],'Walnut',tilt=.15)
    pipe('Dash_PassengerBrightFillet',[(.137,.879,.514),(.334,.880,.514),(.535,.876,.517)],.0020,'BrushedMetal')
    panel('Dash_GloveBoxReveal',(.357,.757,.520),(.416,.120),[(0,1,1,.010),(.007,1,1,.010)],'Recess',tilt=.16)
    panel('Dash_GloveBoxDoor',(.357,.757,.515),(.406,.109),[(0,.987,.98,.008),
          (.003,1,1,.009),(.011,1,1,.009)],'HardTrim',tilt=.16)
    panel('Dash_GloveBoxPull',(.356,.794,.505),(.078,.018),[(0,.92,.91,.005),(.004,1,1,.006),(.012,1,1,.006)],'Recess',tilt=.16)
    for x in (-.40,.36):
        # Demister slot coves lie on top of the dash and follow the windscreen base.
        pad('Dash_DemisterGrille',(x,.966,.725),.258,.028,.003,.009,'Recess',up=True)
        for i in range(7):
            pad('Dash_DemisterBridge',(x+(i-3)*.034,.968,.725),.004,.025,.002,.001,'HardTrim',up=True)
    center_stack()


def gauge_bezel(name,c,r):
    x,y,z=c
    loops=[[(x+u,y+v,z+v*.15+d) for u,v in circle(0,0,r*k,36)] for d,k in
           ((.008,1.07),(.001,1.07),(-.001,1.04),(-.002,1.005),(.002,.975))]
    rows('Dial_'+name+'Bezel',loops,'HardTrim',closed=True)
    loops=[[(x+u,y+v,z+v*.15+d) for u,v in circle(0,0,r*k,36)] for d,k in
           ((-.0026,1.014),(-.0026,1.003),(-.0017,1.003),(-.0017,1.014))]
    rows('Dial_'+name+'BrightLip',loops,'BrushedMetal',closed=True)


def needle(name,c,length,angle):
    x,y,z=c;a=math.radians(angle);dx,dy=math.sin(a),math.cos(a)
    w=.0017 if length>.030 else .0011
    tip=[(-.010,w),(.003,w*1.15),(length,0),(.003,-w*1.15),(-.010,-w)]
    loops=[]
    for dz in (-.0039,-.0027):
        loops.append([(x+t*dx+b*dy,y+t*dy-b*dx,z+(t*dy-b*dx)*.15+dz) for t,b in tip])
    rows('Dial_'+name+'Needle',loops,'Needle',smooth=False)
    cyl('Dial_'+name+'Hub',(x,y,z-.003),(0,.15,-1),[(0,w*3.2),(.002,w*3.2),(.003,w*2.65)],'HardTrim',n=14)


def vent(name,x,y,z,w,h):
    c=(x,y,z)
    panel('Vent_'+name+'Moulding',c,(w,h),[(.014,1,1,.009),(.001,1,1,.009),
          (-.001,.97,.95,.008),(-.001,.87,.78,.004),(.011,.87,.78,.004)],'HardTrim',tilt=.12,closed=True)
    panel('Vent_'+name+'Duct',c,(w*.86,h*.77),[(.011,1,1,.003),(.013,1,1,.003)],'Recess',tilt=.12)
    for i in range(4):
        yy=y+(i-1.5)*h*.175
        yz=[(yy-.0017,z+.001),(yy+.0008,z+.001),(yy+.0035,z+.010),(yy+.0017,z+.010)]
        rows('Vent_'+name+'Airfoil', [[(x+s*w*.435,a,b+(yy-y)*.12) for a,b in yz] for s in (-1,1)],'HardTrim',smooth=False)
    pad('Vent_'+name+'Adjuster',(x+w*.17,y-.005,z-.003),.015,.012,.005,.003,'Recess',tilt=.12)


def center_stack():
    # Centre stack is proud of the underlying crash pad and slopes toward the tunnel.
    panel('Console_CenterStack',(.001,.787,.489),(.249,.236),
          [(-.006,.983,.98,.015),(-.001,1,1,.017),(.046,.98,.96,.018)],'HardTrim',tilt=.20)
    c=(0,.829,.478)
    panel('Radio_DinBezel',c,(.224,.062),[(.012,1,1,.007),(-.0005,1,1,.007),
          (-.002,.97,.89,.006),(.003,.949,.84,.004)],'Recess',tilt=.20,closed=True)
    print_face('Radio_TuningScale',(0,.837,.476),roundrect(.146,.029,.003),(.146,.029),(0,384,512,493),tilt=.20)
    print_face('Radio_EngravedEscutcheon',(0,.815,.473),roundrect(.186,.010,.001),(.186,.010),(0,781,512,809),tilt=.20)
    for xx in (-.093,.093):
        cyl('Radio_KnurledTuner',(xx,.838,.478),(0,.18,-1),[(0,.013),(.004,.014),(.013,.0135),(.014,.011)],'Recess',n=24)
        cyl('Radio_ControlCap',(xx,.838,.478),(0,.18,-1),[(.014,.009),(.015,.009)],'BrushedMetal',n=18)
    for i in range(5):pad('Radio_PresetKey',((i-2)*.026,.803,.469),.022,.008,.008,.002,'Recess',tilt=.20)
    print_face('Heater_ControlLegends',(0,.757,.467),roundrect(.176,.060,.003),(.176,.060),(0,514,512,685),tilt=.20)
    for i,xx in enumerate((.022,-.019,-.038)):
        yy=.770-i*.0176
        panel('Heater_SliderTrack',(0,yy,.462-(i*.0176)*.2),(.124,.003),[(0,1,1,.0008),(.001,1,1,.0008)],'Recess')
        pad('Heater_SliderTab',(xx,yy,.456-(i*.0176)*.2),.018,.007,.006,.002,'HardTrim',tilt=.20)
    panel('Console_AshtrayGap',(0,.700,.462),(.173,.025),[(0,1,1,.005),(.006,1,1,.005)],'Recess',tilt=.20)
    pad('Console_AshtrayHandle',(0,.701,.458),.144,.016,.005,.004,'HardTrim',tilt=.20)

def steering():
    x,y,z=WHEEL_HUB
    # The upper rim leans into the dashboard. Its 355 mm OD and 29 mm
    # elliptical hand grip leave the period cluster visible through the spokes.
    normal=Vector((0,.355,-.935)).normalized()
    up=Vector((0,-normal.z,normal.y))
    right=Vector((1,0,0));hub=Vector(WHEEL_HUB)
    def pos(u,v,t):return hub+u*right+v*up+t*normal
    rings=[]
    for i in range(64):
        a=i*math.tau/64;ca,sa=math.cos(a),math.sin(a)
        radial=right*ca+up*sa
        centre=pos(.166*ca,.166*sa,0)
        rings.append([centre+radial*(.014*math.cos(j*math.tau/10))+normal*(.016*math.sin(j*math.tau/10)) for j in range(10)])
    rows('Steering_Rim',rings,'DashVinyl',WHEEL,True)
    # The stitched join is on the inner rear quadrant of the moulded rim.
    path=[pos(.1555*math.cos(i*math.tau/56),.1555*math.sin(i*math.tau/56),.0101) for i in range(56)]
    pipe('Steering_GripSeam',path,.0010,'Piping',WHEEL,4,True)
    for s in (-1,1):
        stations=[(s*.052,-.022,-.010,.033),(s*.091,-.032,-.005,.028),
                  (s*.127,-.047,-.003,.019),(s*.152,-.057,-.001,.014)]
        rows('Steering_SweptSpoke',[[pos(u,v+b,t+d) for b,d in
             ((-h,.002),(-h*.78,.008),(h*.67,.010),(h,.003),(h*.76,-.009),(-h*.65,-.010))]
             for u,v,t,h in stations],'DashVinyl',WHEEL)
    for n,prof,mat in [('Boss',[(-.075,.041),(-.057,.044),(-.032,.048),(-.012,.047)],'Recess'),
                       ('ContactRing',[(-.055,.046),(-.052,.046)],'HardTrim')]:
        cyl('Steering_'+n,hub,normal,prof,mat,WHEEL,32)
    for name,dim,depth,mat in [('HornBase',(.206,.086),-.011,'Recess'),('HornPad',(.196,.075),-.001,'DashVinyl')]:
        w,h=dim
        rows('Steering_'+name,[[pos(u,v-.014,depth+d) for u,v in roundrect(w*sf,h*sf,.023,5)]
             for d,sf in ((-.010,.91),(0,1),(.009,.98),(.014,.90))],mat,WHEEL)
    rows('Steering_HornMedallion',[[pos(u,v-.010,t) for u,v in roundrect(.043*sf,.012*sf,.004,4)]
         for t,sf in ((.013,1),(.014,.95))],'BrushedMetal',WHEEL)
    # Static column shrouds and stalks remain indexed while the wheel turns.
    cyl('Column_UpperTube',hub,normal,[(-.279,.031),(-.248,.035),(-.080,.037),(-.072,.035)],'Recess',n=24)
    rows('Column_SplitShroud',[[pos(u,v,depth) for u,v in roundrect(w,h,.024,5)]
         for depth,w,h in ((-.213,.127,.092),(-.188,.135,.101),(-.092,.128,.095),(-.073,.110,.086))],'HardTrim')
    for s in (-1,1):
        p=[pos(s*.050,-.002,-.114),pos(s*.093,.004,-.105),pos(s*.136,.017,-.094),pos(s*.159,.023,-.089)]
        pipe('Column_StalkShaft',p,.005,'Recess',n=10)
        direction=(p[-1]-p[-2]).normalized()
        cyl('Column_StalkPaddle',p[-2],direction,[(0,.008),(.005,.011),(.033,.010),(.039,.007)],'HardTrim',n=14)
        cyl('Column_StalkIndexBand',p[-2],direction,[(.018,.0105),(.020,.0105)],'BrushedMetal',n=14)
    for i,(x0,x1,ww) in enumerate(((-.461,-.450,.096),(-.312,-.304,.045))):
        pipe('Footwell_PedalArm',[(x0,.600,.735),(x0,.520,.700),(x1,.445,.655)],.008,'HardTrim',n=6)
        pad('Footwell_PedalPad',(x1,.438,.643),ww,.058 if i==0 else .077,.009,.010,'Recess',tilt=.40)
        for j in range(3):
            pad('Footwell_PedalTread',(x1,.424+j*.013,.641+j*.0052),ww*.84,.003,.002,.001,'HardTrim',tilt=.40)


def floor():
    # Project the moulded carpet over the actual body-in-white floor tunnel.
    host=bpy.data.objects['BIW_Floor_tunnel']
    from mathutils.bvhtree import BVHTree
    surf=BVHTree.FromPolygons([host.matrix_world@v.co for v in host.data.vertices],[p.vertices[:] for p in host.data.polygons])
    xs=sorted({round(v.co.x,5) for v in host.data.vertices if abs(v.co.x)<.710}|{-.715,.715})
    zs=[-1.245,-1.126,-.790,-.447,-.235,.0,.380,.605,.751]
    vs=[];fs=[]
    for z in zs:
        for x in xs:
            hit=surf.ray_cast((x,-z,.550),(0,0,-1))[0]
            height=hit.z+.006 if hit else .335
            vs.append((x,height,z))
    n=len(xs)
    fs=[(a,a+1,a+n+1,a+n) for a in range((len(zs)-1)*n) if a%n<n-1]
    ob=mesh('Floor_MouldedTunnelCarpet',vs,fs,'Carpet',FLOOR,True)
    if ob.data.polygons[0].normal.z<0:ob.data.flip_normals()
    # This moulded insulation covers the cabin-facing surface of the stamped
    # firewall, including both returns behind the pedals and fixed hinge posts.
    cowl=bpy.data.objects['BIW_Cowl_toe_board']
    shell=BVHTree.FromPolygons([cowl.matrix_world@v.co for v in cowl.data.vertices],
                               [p.vertices[:] for p in cowl.data.polygons])
    xs=(-.748,-.729,-.701,-.604,-.460,-.290,-.150,0,.150,.290,.460,.604,.701,.729,.748)
    heights=(.324,.352,.392,.448,.523,.619,.735,.838,.918)
    wall=[];faces=[]
    for y in heights:
        for x in xs:
            surface=shell.ray_cast((x,-.690,y),(0,-1,0))[0]
            if surface is None:
                # Outer return is tucked under the side kick trim.
                surface=shell.ray_cast((max(-.760,min(.760,x)),-.690,y),(0,-1,0))[0]
            wall.append((x,y,-surface.y-.005))
    for j in range(len(heights)-1):
        for i in range(len(xs)-1):
            k=j*len(xs)+i;faces.append((k,k+1,k+len(xs)+1,k+len(xs)))
    firewall=mesh('Floor_FittedFirewallInsulation',wall,faces,'Carpet',FLOOR,True)
    if firewall.data.polygons[0].normal.y<0:firewall.data.flip_normals()
    for s in (-1,1):
        yz=[(.330,.549),(.338,.649),(.359,.705),(.399,.751),(.461,.778),(.548,.789)]
        rows('Floor_ToeBoardCarpet', [[(s*u,h,z) for h,z in yz] for u in (.105,.698)],'Carpet',FLOOR)
        x=s*.418
        panel('Floor_BoundFootMat',(x,.334,.239),(.403,.567),[(0,.984,.988,.040),(.002,1,1,.044),(.005,.99,.99,.042)],'Carpet',FLOOR,up=True)
        if s<0:
            panel('Floor_HeelPad',(x,.339,.459),(.260,.132),[(0,.98,.98,.018),(.001,1,1,.018),(.003,.982,.98,.018)],'Recess',FLOOR,up=True)
            for i in range(9):
                pad('Floor_HeelTread',(x+(i-4)*.026,.342,.457),.003,.100,.0017,.0013,'HardTrim',FLOOR,up=True)
    # Centre tunnel furniture changes in section between the dash and the seats.
    panel('Console_TunnelPlinth',(0,.429,.057),(.207,.699),
          [(0,.91,1,.039),(.021,1,.982,.042),(.073,.97,.95,.042),(.101,.86,.91,.037)],'HardTrim',tilt=0,up=True)
    panel('Console_SelectorPlate',(0,.526,.174),(.151,.219),[(0,.91,.95,.020),(.003,1,1,.019),(.008,.96,.98,.018)],'Walnut',up=True)
    panel('Console_SelectorGate',(.021,.535,.181),(.023,.161),[(0,1,1,.011),(.002,.83,.96,.010)],'Recess',up=True)
    pipe('Console_GearLever',[(.021,.536,.221),(.021,.573,.220),(.021,.616,.203),(.021,.636,.196)],.006,'BrushedMetal',n=12)
    panel('Console_ShiftHandle',(.021,.629,.195),(.087,.037),[(0,.77,.87,.010),(.008,.96,1,.013),
          (.019,1,.97,.014),(.025,.79,.78,.011)],'DashVinyl',up=True)
    # Discrete neutral and low gear indicators beside the gate.
    for i in range(6):
        pad('Console_SelectorIndex',(-.026,.535,.236-i*.022),.010,.0025,.002,.001,'Needle' if i==0 else 'BrushedMetal',up=True)
    panel('Console_ArmrestBin',(0,.483,-.206),(.188,.292),[(0,.88,.88,.038),(.031,1,1,.040),
          (.125,.972,.944,.034)],'HardTrim',up=True)
    panel('Console_CentreArmrest',(0,.606,-.206),(.197,.294),[(0,.929,.933,.030),(.009,1,1,.040),
          (.031,.992,.987,.038),(.041,.889,.920,.032)],'DashVinyl',up=True)
    outline=roundrect(.190,.282,.035,7)
    pipe('Console_ArmrestWelt',[(u,.627,v-.206) for u,v in outline],.0014,'Piping',n=6,closed=True)
    pad('Console_ArmrestCatch',(0,.596,-.052),.065,.012,.007,.004,'Recess')


# Surface coordinates within each sewn cover. Shallow transverse trenches compress
# the centre cloth while smooth convex side rolls support the thighs and shoulders.
U=[-1,-.965,-.889,-.80,-.727,-.662,-.594,-.38,0,.38,.594,.662,.727,.80,.889,.965,1]
def ipo(points,t):
    if t<=points[0][0]:return points[0][1]
    for (a,x),(b,y) in zip(points,points[1:]):
        if t<=b:return x+(y-x)*(t-a)/(b-a)
    return points[-1][1]


def upholstery(name,centre,width,kind,bench=False):
    x0,z0=centre
    cushion=kind=='Cushion'
    grooves=(.21,.39,.57,.75) if cushion else (.22,.39,.56,.735)
    tv=sorted({0,.033,.078,.135,.866,.930,.975,1.0}|
              {round(t+a,4) for t in grooves for a in (-.028,0,.028)})
    us=U if not bench else sorted(set(U+[s*k for k in (.23,.52,.566) for s in (-1,1)]))
    def point(u,t,under=False):
        wscale=ipo([(0,.874),(.025,.927),(.070,.983),(.16,1),(.72,.990),(.90,.951),(1,.858)],t)
        if not cushion:wscale=ipo([(0,.855),(.07,.94),(.24,1),(.54,.985),(.74,.946),(.91,.884),(1,.75)],t)
        if bench:wscale=ipo([(0,.911),(.05,.963),(.15,1),(.83,1),(.95,.966),(1,.920)],t)
        x=x0+width*.5*u*wscale
        a=abs(u)
        local=(a-.52)/.47 if bench else a
        # The rear bench has two subtle seating depressions cut into a continuous cushion.
        if bench:local=abs(local)
        edge_drop=ipo([(0,0),(.91,0),(.966,.007),(.989,.017),(1,.032)],a)
        roll=ipo([(0,.001),(.34,0),(.53,.003),(.608,.003),(.65,-.004),(.73,.012),
            (.825,.036),(.89,.040),(.94,.032),(1,.016)],local)
        if bench:roll*=.55
        fades=ipo([(0,.1),(.10,.72),(.25,1),(.81,1),(.96,.45),(1,.1)],t)
        trench=max((.007*max(0,1-abs(t-q)/.027) for q in grooves),default=0)
        center=max(0,min(1,(.70-local)*18))
        if cushion:
            depth=.486 if not bench else .476
            z=z0+(t-.5)*depth
            y=ipo([(0,.493),(.025,.509),(.075,.523),(.19,.526),(.55,.516),(.82,.514),
                   (.92,.521),(.97,.524),(1,.510)],t)
            if bench:y+=.032
            y+=roll*fades-edge_drop-center*trench
            if under:y=.421+(.012 if bench else 0)+.010*(1-a)
        else:
            bottom=.522 if not bench else .541
            height=.517 if not bench else .442
            y=bottom+t*height
            z=z0+ipo([(0,.005),(.07,.024),(.22,.023),(.35,-.008),(.55,-.055),
                     (.80,-.100),(.92,-.126),(1,-.151)],t)
            z+=roll*fades-edge_drop-center*trench
            if under:z=z0-.098-t*.116+.035*a**3+.005*(2*t-1)**2
            if t==1:y-=.028*a*a
        return (x,y,z)
    vs=[point(u,t) for t in tv for u in us];n=len(us);m=len(tv);idx=len(vs)
    # Back and bottom are shaped, continuous surfaces with reduced section counts.
    rim=list(range(n))+[j*n+n-1 for j in range(1,m)]+list(range(m*n-2,(m-1)*n-1,-1))+[j*n for j in range(m-2,0,-1)]
    fs=[];inner=[]
    for j in range(m-1):
        for i in range(n-1):
            k=j*n+i;fs.append((k,k+1,k+n+1,k+n))
            mid=(us[i]+us[i+1])*.5
            inner.append((abs(mid)<.655 if not bench else abs(mid)<.880) and tv[j]>.055 and tv[j+1]<.94)
    for k in rim:vs.append(point(us[k%n],tv[k//n],True))
    for i,k in enumerate(rim):
        j=(i+1)%len(rim);fs.append((k,rim[j],idx+j,idx+i))
    if cushion:
        center=sum((Vector(p) for p in vs[idx:]),Vector())/len(rim)
        vs.append(center);ci=len(vs)-1
        fs.extend((idx+i,idx+(i+1)%len(rim),ci) for i in range(len(rim)))
    else:
        border={k:idx+i for i,k in enumerate(rim)}
        rear=[]
        for j,t in enumerate(tv):
            if j in (0,m-1):
                rear.append([(u,border[j*n+i]) for i,u in enumerate(us)])
            else:
                row=[(-1,border[j*n])]
                for u in (-.62,0,.62):
                    row.append((u,len(vs)));vs.append(point(u,t,True))
                rear.append(row+[(1,border[j*n+n-1])])
        for lo,hi in zip(rear,rear[1:]):
            a=b=0
            while a<len(lo)-1 or b<len(hi)-1:
                ua=lo[a+1][0] if a<len(lo)-1 else 2
                ub=hi[b+1][0] if b<len(hi)-1 else 2
                if ua==ub:
                    fs.append((lo[a][1],lo[a+1][1],hi[b+1][1],hi[b][1]));a+=1;b+=1
                elif ua<ub:
                    fs.append((lo[a][1],lo[a+1][1],hi[b][1]));a+=1
                else:
                    fs.append((lo[a][1],hi[b+1][1],hi[b][1]));b+=1
    ob=mesh(name,vs,fs,'SeatBolster',SEAT,True)
    # BMesh's outward heuristic can choose the opposite side of this concave
    # sewn solid after translating it across the car. Signed volume gives the
    # required absolute winding for Unity back-face culling.
    shell=bmesh.new()
    shell.from_mesh(ob.data)
    volume=shell.calc_volume(signed=True)
    shell.free()
    if volume<0:
        ob.data.flip_normals()
    ob.data.materials.append(bpy.data.materials['Cabin_SeatVelour'])
    for poly,insert in zip(ob.data.polygons,inner):poly.material_index=1 if insert else 0
    # Visible seam piping follows the actual dished surface, with fine double rows
    # beside the centreline stitch where the woven panel meets its side bolster.
    for sign in (-1,1):
        uf=.878 if bench else .663
        zs=[.071,.11,.19,.27,.36,.46,.56,.66,.77,.86,.925]
        pts=[point(sign*uf,t) for t in zs]
        pipe(name+'_InsertWelt',pts,.0018,'Piping',SEAT,6)
        pts=[point(sign*(uf-.014),t) for t in zs]
        pipe(name+'_TwinNeedleSeam',pts,.00065,'Stitch',SEAT,5)
    return point

def headrest(name,x,base_y,z,wide=.249):
    # Rounded trapezoid section, thinner at the crown, centred over two steel posts.
    for side in (-1,1):
        xx=x+side*.065
        cyl(name+'_GuideEscutcheon',(xx,base_y-.050,z+.010),(0,1,-.12),
            [(0,.011),(.004,.012),(.009,.008)],'Recess',SEAT,14)
        cyl(name+'_TwinPost',(xx,base_y-.070,z+.012),(0,1,-.12),
            [(0,.005),(.088,.005)],'BrushedMetal',SEAT,12)
    loops=[]
    for y,w,d,r,dz in [(0,.82,.072,.024,0),(.010,.948,.096,.033,-.003),(.029,1,.108,.038,-.007),
            (.086,.996,.106,.037,-.018),(.126,.945,.096,.032,-.024),(.139,.875,.085,.029,-.027),
            (.146,.764,.067,.024,-.028)]:
        loops.append([(x+u,base_y+y,z+v+dz) for u,v in roundrect(wide*w,d,r,5)])
    rows(name,loops,'SeatBolster',SEAT)
    # Sewn rear panel welt passes over the sides and disappears into the post return.
    yz=[(.012,-.021),(.031,-.041),(.079,-.047),(.118,-.046),(.136,-.038)]
    for s in (-1,1):
        pipe(name+'_SideWelt',[(x+s*wide*k,base_y+h,z+dep) for (h,dep),k in zip(yz,(.40,.44,.44,.42,.36))],
             .0015,'Piping',SEAT,6)


def seats():
    for name,x in [('SeatDriver',-.399),('SeatPassenger',.399)]:
        sign=-1 if x<0 else 1
        for side in (-1,1):
            xx=x+side*.151
            panel(name+'_SlideRail',(xx,.337,-.055),(.031,.464),
                [(0,.96,.99,.006),(.010,1,1,.007),(.022,.81,.97,.006),(.029,.70,.96,.006)],'Recess',SEAT,up=True)
            for z in (-.246,.130):
                panel(name+'_TrackFoot',(xx,.365,z),(.068,.076),
                    [(0,.77,.81,.006),(.010,.86,.94,.008),(.062,1,1,.009)],'HardTrim',SEAT,up=True)
        upholstery(name+'_Cushion',(x,-.044),.481,'Cushion')
        upholstery(name+'_BackShell',(x,-.279),.479,'BackShell')
        headrest(name+'_HeadRest',x,1.081,-.435)
        # Back shell and cushion side reveal shaped around the adjuster pivot.
        for side in (-1,1):
            xx=x+side*.220
            yz=[(.427,-.272),(.471,-.303),(.543,-.278),(.571,-.261),(.559,-.228),
                (.510,-.205),(.493,-.062),(.487,.153),(.461,.166),(.436,.136)]
            rows(name+'_BaseValance',[[(xx+side*t,y,z) for y,z in yz] for t in (0,.008)],'HardTrim',SEAT)
        axis=(sign,0,0)
        cyl(name+'_ReclineHandwheel',(x+sign*.225,.501,-.255),axis,[(0,.033),(.003,.038),(.015,.037),(.019,.032),
                (.019,.024),(.016,.021)],'Recess',SEAT,20)
        pipe(name+'_AdjustmentBail',[(x-.101,.407,.146),(x-.095,.398,.190),(x+.094,.398,.190),
                                    (x+.101,.407,.146)],.004,'BrushedMetal',SEAT,8)
        pipe(name+'_BuckleStalk',[(x-sign*.187,.412,-.221),(x-sign*.213,.513,-.192),(x-sign*.222,.550,-.176)],.011,'Recess',SEAT,7)
        panel(name+'_BuckleShell',(x-sign*.220,.542,-.168),(.045,.060),[(0,.86,.90,.007),(.003,1,1,.009),(.030,.96,.96,.008)],'Recess',SEAT,tilt=.22)
        pad(name+'_BuckleRelease',(x-sign*.220,.571,-.153),.032,.018,.005,.004,'SafetyRed',SEAT,up=True)
    upholstery('Bench_Cushion',(0,-1.004),1.255,'Cushion',True)
    upholstery('Bench_BackShell',(0,-1.174),1.255,'BackShell',True)
    # The rear head restraints in the reference sit just above the parcel shelf.
    for x in (-.381,.381):
        headrest('Bench_HeadRest',x,1.015,-1.333,.210)
    panel('Bench_LowerSkirt',(0,.329,-1.016),(1.218,.467),
          [(0,.95,.94,.052),(.040,.98,.98,.052),(.111,1,1,.049)],'Carpet',SEAT,up=True)
    for x in (-.166,.166):
        pipe('Bench_BuckleStalk',[(x,.499,-1.178),(x,.532,-1.141),(x,.552,-1.123)],.009,'Recess',SEAT,7)
        panel('Bench_BuckleReceiver',(x,.553,-1.125),(.041,.034),[(0,.9,.9,.004),(.003,1,1,.004),
              (.029,.95,.92,.004)],'HardTrim',SEAT,tilt=.20)
        pad('Bench_BuckleRelease',(x,.569,-1.109),.031,.013,.004,.002,'SafetyRed',SEAT,up=True)


def build():
    materials()
    dash()
    steering()
    floor()
    seats()
    bpy.context.view_layer.update()
