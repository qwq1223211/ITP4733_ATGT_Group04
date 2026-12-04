"""Electrical, hydraulic and visible chassis hardware. Dimensions use vehicle metres."""
import math
from pathlib import Path
import bpy
from mathutils import Vector
import lids
import doors


CASE = 'LampBlackHousing'
IRON = 'Door Case black'
RUBBER = 'LampSealRubber'
ZINC = 'Door Zinc hardware'
BRASS = 'LampContactBrass'
RED = 'Bay Oxide Red'
MILK = 'Bay Coolant Polymer'
TEAL = 'Bay Glycol'
LABEL = 'Bay Service Decals'

def rounded(cx, cy, w, h, r):
    """A single midpoint per corner keeps straight edge runs free of subdivisions."""
    for sx,sy,start in ((1,-1,-90),(1,1,0),(-1,1,90),(-1,-1,180)):
        for delta in (0,45,90):
            a=math.radians(start+delta)
            yield (cx+sx*(w/2-r)+r*math.cos(a),cy+sy*(h/2-r)+r*math.sin(a))

def finish(name, rgba, roughness, metal=0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.diffuse_color = rgba
    m.roughness, m.metallic = roughness, metal
    m.use_nodes = True
    bs = m.node_tree.nodes['Principled BSDF']
    for prop, val in [('Base Color', rgba), ('Roughness',roughness), ('Metallic',metal), ('Alpha',rgba[3])]:
        bs.inputs[prop].default_value = val
    return m

def tag(obj, group):
    obj['stage3_group'] = group
    return obj

def stack(group, name, loops, mat, cyclic=False, smooth=True):
    return tag(lids.rings(name, loops, mat, cyclic, smooth), group)

def shell(group,name,cx,cz,levels,mat,cyclic=False):
    loops = [[(cx+x, y, cz+z) for x,z in rounded(0,0,w,d,r)] for y,w,d,r in levels]
    return stack(group,name,loops,mat,cyclic)

def rect(group,name,p,size,mat,r=.003):
    x,y,z=p
    w,h,d=size
    r=min(r,w*.21,d*.21,h*.39)
    if min(size)<.035:
        # Small stamped feet, ribs and cast ears need eight outline corners.
        corners=[(-w/2+r,-d/2),(w/2-r,-d/2),(w/2,-d/2+r),(w/2,d/2-r),
                 (w/2-r,d/2),(-w/2+r,d/2),(-w/2,d/2-r),(-w/2,-d/2+r)]
        return stack(group,name,[[(x+a,y+dy,z+b) for a,b in corners] for dy in (-h/2,h/2)],mat)
    return shell(group,name,x,z,[(y-h/2,w-r,d-r,r),(y-h/2+r*.5,w,d,r),
                                  (y+h/2-r*.5,w,d,r),(y+h/2,w-r,d-r,r)],mat)

def turn(group,name,base,direction,levels,mat,n=20,cyclic=False):
    axis=Vector(direction).normalized()
    ref=Vector((0,0,1)) if abs(axis.z)<.9 else Vector((1,0,0))
    u=axis.cross(ref).normalized()
    v=axis.cross(u)
    loops=[[Vector(base)+axis*s+rad*(u*math.cos(i*math.tau/n)+v*math.sin(i*math.tau/n)) for i in range(n)] for s,rad in levels]
    return stack(group,name,loops,mat,cyclic,n>8)

def line(group,name,points,r,mat,n=10,rounding=.015):
    pts=list(map(Vector,points))
    path=[pts[0]]
    for a,b,c in zip(pts,pts[1:],pts[2:]):
        t=min(rounding,(a-b).length*.32,(c-b).length*.32)
        q=b+(a-b).normalized()*t
        h=b+(c-b).normalized()*t
        for i in range(3):
            s=i/2
            path.append((1-s)**2*q+2*s*(1-s)*b+s*s*h)
    path.append(pts[-1])
    return tag(doors._tube(name,[lids.xyz(p) for p in path],r,mat,count=n),group)

def surface(name,origin,direction):
    o=bpy.data.objects[name]
    inv=o.matrix_world.inverted()
    hit,p,_,_=o.ray_cast(inv@lids.xyz(origin),inv.to_3x3()@lids.xyz(direction))
    if not hit: raise ValueError((name,origin,direction))
    w=o.matrix_world@p
    return Vector((w.x,w.z,-w.y))

def decal(group,name,centre,right,up,uv):
    c,u,v=map(Vector,(centre,right,up))
    obj=tag(lids.mesh(name,[c-u-v,c+u-v,c+u+v,c-u+v],[(0,1,2,3)],LABEL),group)
    normal=Vector((0,-1,0)) if name.startswith('RecoveryTank') else Vector((0,0,1))
    if obj.data.polygons[0].normal.dot(normal)<0:
        obj.data.polygons[0].flip()
    layer=obj.data.uv_layers.new(name='UVMap')
    x0,y0,x1,y1=uv
    # Atlas uses top-left pixel coordinates.
    coords=[(x0,1-y1),(x1,1-y1),(x1,1-y0),(x0,1-y0)]
    for loop in obj.data.loops:
        layer.data[loop.index].uv=coords[loop.vertex_index]
    return obj

def battery():
    cx,cz=.425,1.505
    fixed='BayFixed'
    shell(fixed,'BatteryTray_Stamping',cx,cz,[(.581,.271,.234,.013),(.590,.273,.236,.014),
        (.606,.280,.242,.015),(.606,.274,.236,.013),(.591,.265,.227,.011)],IRON)
    for z in (1.420,1.585):
        land=surface('Underbody_FrontRLongitudinal',(.521,.7,z),(0,-1,0))
        rect(fixed,'BatteryTray_Outrigger',(.485,(land.y+.583)/2,z),(.097,.583-land.y,.025),IRON)
    shell('Battery','Battery_Case',cx,cz,[(.590,.246,.205,.013),(.594,.253,.213,.012),
        (.608,.253,.213,.012),(.611,.243,.206,.009),(.747,.249,.213,.012),(.753,.248,.212,.012)],CASE)
    shell('Battery','Battery_SealedCover',cx,cz,[(.750,.253,.218,.012),(.757,.256,.220,.013),
        (.775,.255,.219,.013),(.779,.249,.213,.011)],IRON)
    # Case ribs stop below the cover joint. Ribs along both long case walls.
    for x in (-.091,-.055,-.018,.018,.055,.091):
        for side in (-1,1):
            rect('Battery','Battery_CastRib',(cx+x,.676,cz+side*.105),(.006,.143,.007),CASE)
    for x in (-.087,-.052,-.017,.017,.052,.087):
        turn('Battery','Battery_CellClosure',(cx+x,.777,cz-.018),(0,1,0),[(0,.012),(.004,.013),(.006,.011)],CASE,n=12)
        rect('Battery','Battery_CellSlot',(cx+x,.7832,cz-.018),(.012,.001,.002),RUBBER,r=.0002)
    decal('Battery','Battery_RatingPlate',(cx,.7794,cz+.046),(-.087,0,0),(0,0,-.026),(0,0,1,.5))
    for pol,x in enumerate((.339,.511)):
        z=1.427
        mat=RED if pol==0 else RUBBER
        turn('Battery','Battery_PostInsulator',(x,.777,z),(0,1,0),[(0,.018),(.004,.019),(.006,.015)],mat)
        turn('Battery','Battery_LeadPost',(x,.781,z),(0,1,0),[(0,.010),(.022,.0087),(.024,.0082)],ZINC)
        rect('Battery','Battery_PolarityBar',(x,.7796,z+.029),(.014,.0015,.003),mat,r=.0004)
        if pol==0:rect('Battery','Battery_PlusCross',(x,.7797,z+.029),(.003,.0015,.014),mat,r=.0004)
        joint=Vector((x + (-.032 if pol==0 else .041),.717,1.352))
        anchor=(.244,.497,1.297) if pol==0 else (.213,.584,1.375)
        # Distinct high-current paths, ending on the starter stud and block earth.
        waypoint=(.273,.590,1.315) if pol==0 else (.561,.596,1.362)
        tail=(.263,.505,1.297) if pol==0 else (.234,.584,1.375)
        route=[joint,waypoint]
        if pol==1: route.extend([(.490,.558,1.375),(.275,.558,1.375)])
        line(fixed,'Battery_StarterCable' if pol==0 else 'Battery_EngineEarth',route+[tail,anchor],.0053,mat)
        turn(fixed,'Battery_RingTerminal',anchor,(1,0,0),[(0,.009),(.003,.009),(.003,.0037),(0,.0037)],BRASS,16,True)
        for loose,group in ((False,'BatteryClamps'),(True,'BatteryClampsLoose')):
            px=x+(-.056 if pol==0 else .055) if loose else x
            py=.766 if loose else .784
            pz=1.348 if loose else z
            turn(group,'Battery_SplitTerminal',(px,py,pz),(0,1,0),[(0,.016),(.012,.015),(.012,.0095),(0,.010)],ZINC,20,True)
            rect(group,'Battery_PinchEars',(px,py+.007,pz-.015),(.020,.011,.014),ZINC)
            turn(group,'Battery_PinchScrew',(px-.012,py+.007,pz-.018),(1,0,0),[(0,.005),(.003,.005),(.003,.0024),(.024,.0024)],ZINC,6)
            line(group,'Battery_FlexibleTail',[(px,py+.006,pz-.018),(px,py,pz-.036),joint],.0054,mat)
    # Tray lip hooks the battery toe. The retaining wedge releases toward the nose.
    rect('BatteryRetainer','Battery_ClampWedge',(cx,.606,1.619),(.068,.023,.025),IRON)
    turn('BatteryRetainer','Battery_ClampBolt',(cx,.615,1.625),(0,1,0),[(0,.008),(.006,.008)],ZINC,6)

def plug():
    base=Vector((-.457,.791,1.897))
    axis=Vector((.093,0,-.013)).normalized()
    up=Vector((0,1,0))
    across=up.cross(axis)
    def point(s,x,y):
        return base+s*axis+x*across+y*up
    def ring(s,w,h,r):
        return [point(s,x,y) for x,y in rounded(0,0,w,h,r)]
    # Circumferential male skirt covers both blades. A recessed terminal carrier
    # exposes two separate rolled brass receptacles to the open socket face.
    stack('LampPlug','LampPlug_KeyedSkirt',[ring(-.015,.027,.018,.002),ring(.001,.0285,.019,.002),
        ring(.003,.0285,.019,.002),ring(.003,.023,.014,.001),ring(-.015,.023,.014,.001)],IRON,True)
    for x in (-.007,.007):
        def port(s,w,h):
            return [point(s,x+u,v) for u,v in rounded(0,0,w,h,.0005)]
        stack('LampPlug','LampPlug_FemaleTerminal',[port(-.013,.0066,.0041),port(.001,.0066,.0041),
              port(.001,.0048,.0026),port(-.013,.0048,.0026)],BRASS,True)
    stack('LampPlug','LampPlug_Overmold',[ring(.001,.035,.025,.004),ring(.005,.037,.026,.004),
          ring(.026,.035,.025,.004),ring(.030,.030,.020,.004)],CASE)
    for s in (.012,.016,.020):
        stack('LampPlug','LampPlug_GripRidge',[ring(s,.036,.026,.004),ring(s+.0015,.036,.026,.004)],IRON)
    # Cantilever over the socket's stainless ridge, with raised ochre thumb pad.
    loops=[[point(s,x,y+dy) for x,dy in ((-.004,0),(.004,0),(.004,.0022),(-.004,.0022))]
           for s,y in ((-.015,.0163),(-.014,.0193),(-.004,.0193),(.005,.015),(.020,.014),(.022,.012))]
    stack('LampPlugLatch','LampPlug_SpringTongue',loops,ZINC)
    stack('LampPlugLatch','LampPlug_ThumbPad',[[point(s,x,dy) for x,dy in ((-.006,.015),(.006,.015),(.006,.018),(-.006,.018))]
          for s in (.003,.013)],'Bay Safety Ochre')
    # The fixed loom clips to the tie and runs continuously to the cable branch.
    end=Vector((-.357,.751,1.817))
    fixed='BayFixed'
    line(fixed,'LampHarness_MainConduit',[end,(-.316,.696,1.797),(-.326,.670,1.717),(-.415,.652,1.682),
          (-.559,.620,1.667),(-.561,.611,1.562),(-.561,.596,1.22),(-.552,.612,1.012),(-.527,.632,.906)],.0055,RUBBER)
    for x,y,z in ((-.559,.620,1.667),(-.561,.596,1.22)):
        wall=surface('BIW_Inner_apron_-1',(0,y,z),(-1,0,0))
        turn(fixed,'LampHarness_ApronClipLand',wall,(1,0,0),[(-.001,.010),(.003,.010),(.004,.005),(x-wall.x,.005)],IRON,12)
        turn(fixed,'LampHarness_ClipSleeve',(x,y,z-.005),(0,0,1),[(0,.008),(.010,.008)],RUBBER,12)
    firewall=surface('BIW_Cowl_toe_board',(-.527,.632,1.14),(0,0,-1))
    turn(fixed,'LampHarness_BulkheadGrommet',firewall,(0,0,1),[(-.002,.014),(.001,.014),(.005,.011),(.008,.007)],RUBBER,16)
    for loose,group in ((False,'HarnessConnected'),(True,'HarnessLoose')):
        delta=Vector((.093,0,-.013)) if loose else Vector()
        for j,mat in ((-1,'Bay Safety Ochre'),(1,RUBBER)):
            start=point(.028,j*.005,0)+delta
            sleeve_end=start+axis*.010
            turn(group,'LampHarness_WeatherBoot',start,axis,[(0,.0045),(.004,.0045),(.006,.0036),(.009,.0036)],RUBBER,12)
            branch=end+across*(j*.0018)
            mid=sleeve_end+axis*(.012 if loose else .020)
            line(group,'LampHarness_Tracer' if j<0 else 'LampHarness_Return',
                 [sleeve_end,mid,mid+Vector((.011,-.011,-.026)),branch],.0018,mat,8)
        turn(group,'LampHarness_StrappedY',end,(0,-.3,-1),[(0,.004),(.012,.006)],RUBBER,12)


def hydraulics():
    fixed='BayFixed'
    wall=surface('BIW_Cowl_toe_board',(.402,.726,1.16),(0,0,-1))
    # Rolled steel booster shells crimp together at the perimeter. Mounting
    # plate rests directly on the firewall at the measured ray contact.
    axis=(0,0,1)
    p=Vector((wall.x,wall.y,wall.z-.002))
    def station(s,x=0,y=0):
        return p+Vector((x,y,s))
    turn(fixed,'BrakeServo_RearShell',p,axis,[(0,.062),(.014,.074),(.024,.105),(.043,.113),
         (.054,.115),(.061,.114)],IRON,32)
    turn(fixed,'BrakeServo_RolledSeam',p,axis,[(.052,.113),(.054,.117),(.059,.117),(.062,.113)],ZINC,32)
    turn(fixed,'BrakeServo_FrontShell',p,axis,[(.060,.113),(.069,.111),(.080,.096),
         (.090,.074),(.094,.048),(.095,.038)],IRON,32)
    turn(fixed,'BrakeMaster_Casting',station(.094),axis,[(0,.033),(.008,.035),(.011,.024),
         (.035,.020),(.041,.023),(.093,.022),(.099,.025),(.129,.025),(.136,.018)],ZINC,20)
    for side in (-1,1):
        turn(fixed,'BrakeMaster_FlangeNut',station(.094,side*.029),axis,[(0,.0065),(.008,.0065)],ZINC,6)
    for s in (.047,.107):
        turn(fixed,'BrakeMaster_ReservoirSeal',station(.094+s,0,.012),(0,1,0),
             [(0,.012),(.014,.013),(.024,.010)],RUBBER)
    cx,cz=p.x,p.z+.168
    shell(fixed,'BrakeMaster_FluidReservoir',cx,cz,[(p.y+.031,.066,.099,.008),
         (p.y+.039,.077,.104,.009),(p.y+.079,.080,.108,.013),(p.y+.085,.074,.094,.012)],'Bay Ivory Nylon')
    turn(fixed,'BrakeMaster_FillerCap',(cx,p.y+.084,cz-.022),(0,1,0),[(0,.022),(.008,.024),(.013,.021)],CASE,24)
    decal(fixed,'BrakeMaster_FluidLegend',(cx,p.y+.0854,cz+.022),(-.030,0,0),(0,0,-.014),(0,.5,.5,1))
    for j,s in enumerate((.142,.198)):
        src=station(s,-.019,-.006)
        turn(fixed,'BrakeMaster_FlareNut',src,(-1,0,0),[(0,.007),(.009,.007)],BRASS,6)
        line(fixed,'BrakeMaster_SteelPipe',[src,src+Vector((-.029,0,0)),src+Vector((-.048,-.022,.010)),
            (.330-j*.011,.619,.989+j*.013),(.316-j*.012,.528,.939+j*.010),
            (.318-j*.012,.456,.893)],.0026,ZINC,8)
    turn(fixed,'BrakeServo_ManifoldVacuumBarb',(-.217,.651,1.252),(-1,0,0),[(0,.008),(.017,.009),(.021,.006),(.027,.006)],BRASS,12)
    fitting=station(.075,.074,.047)
    turn(fixed,'BrakeServo_CheckValve',fitting,axis,[(0,.009),(.016,.011),(.023,.008)],CASE)
    line(fixed,'BrakeServo_VacuumLine',[fitting+Vector((0,0,.021)),(.515,.801,1.036),(.510,.816,1.010),
        (.478,.830,.997),(.180,.814,1.019),(-.221,.803,1.036),(-.269,.767,1.071),(-.263,.720,1.239),(-.261,.651,1.252),(-.242,.651,1.252)],.0057,RUBBER)
    # Header tank sits on two tabs bolted to the right longitudinal.
    x,z=.470,1.763
    foot=surface('Underbody_FrontRLongitudinal',(.52,.72,z),(0,-1,0))
    rect(fixed,'RecoveryTank_Saddle',(.49,.582,z),(.142,.009,.138),IRON)
    rect(fixed,'RecoveryTank_Stay',(.523,(foot.y+.578)/2,z),(.028,.578-foot.y,.108),IRON)
    shell('CoolantBottleGlass','RecoveryTank_BlowMoulding',x,z,[(.585,.105,.105,.022),
        (.597,.125,.119,.023),(.706,.132,.123,.024),(.733,.120,.111,.022),
        (.748,.091,.092,.021),(.754,.056,.059,.014)],MILK)
    # Internal fluid volume with a distinct level line, visible through HDPE.
    shell(fixed,'RecoveryTank_Fill',x,z,[(.598,.112,.107,.019),(.610,.120,.112,.020),
        (.669,.125,.115,.020)],TEAL)
    turn(fixed,'RecoveryTank_Neck',(x,.747,z),(0,1,0),[(0,.023),(.013,.020)],'Bay Ivory Nylon')
    turn(fixed,'RecoveryTank_PressCap',(x,.758,z),(0,1,0),[(0,.024),(.005,.026),(.016,.026),(.019,.022)],CASE,20)
    # Recovery hose mates to a 7 mm-ID barb on the radiator filler neck.
    turn(fixed,'RecoveryTank_BarbedInlet',(x-.049,.721,z+.013),(-1,0,0),[(0,.007),(.016,.006),(.019,.0067),(.023,.004)],'Bay Ivory Nylon')
    line('RadiatorOverflowHose','RecoveryTank_OverflowHose',[(.315,.750,1.850),(.349,.750,1.850),(.381,.724,1.836),
          (.383,.718,1.788),(.395,.721,z+.013),(x-.068,.721,z+.013)],.0053,RUBBER,10)
    # Small molded levels sit on the player-facing face.
    for y,length in ((.630,.023),(.684,.036)):
        rect(fixed,'RecoveryTank_LevelMark',(x+.026,y,z+.061),(length,.0025,.0025),IRON,r=.0004)
    decal(fixed,'RecoveryTank_ServiceLegend',(x-.019,.665,z+.0624),(-.030,0,0),(0,.017,0),(.5,.5,1,1))

def visible_chassis():
    group='ChassisRails'
    # Folded return closes the sightline between the splash tray's rear edge
    # and the toe board. Sample both existing stampings for a continuous seam.
    profile=[]
    for i in range(25):
        x=-.59+i*1.18/24
        tray=surface('Underbody_Formed_engine_splash_tray',(x,.62,.825),(0,-1,0))
        toe=surface('BIW_Cowl_toe_board',(x,.330,.96),(0,0,-1))
        profile.append([(x,tray.y,.829),(x,tray.y-.003,.829),
                        (x,.320,toe.z-.004),(x,.332,toe.z-.003),(x,.331,toe.z+.001)])
    stack('EngineUndertray','SplashTray_ToeBoardReturn',profile,IRON)
    for end,z in (('Front',1.34),('Rear',-1.34)):
        for sign in (-1,1):
            x=sign*.810
            p=(x,.310,z)
            rad=.137 if end=='Front' else .123
            direction=(sign,0,0)
            turn(group,'BrakeDisc_FrictionRing',p,direction,[(-.011,rad-.002),(-.010,rad),
                (.008,rad),(.009,rad-.001),(.009,.077),(-.011,.077)],'Bay Rotor Iron',32,True)
            turn(group,'BrakeDisc_Hat',p,direction,[(.004,.078),(.009,.083),(.022,.062),(.040,.060),
                (.040,.028),(.004,.028)],IRON,24,True)
            # Cast caliper wraps across both faces of the friction ring.
            for s in (-1,1):
                rect(group,'BrakeCaliper_Jaw',(x+s*.016,.338,z-.111),(.014,.074,.034),IRON,.006)
            rect(group,'BrakeCaliper_Bridge',(x,.340,z-.138),(.054,.060,.031),ZINC,.007)
            for h in (.315,.360):
                turn(group,'BrakeCaliper_GuideHead',(x-sign*.030,h,z-.131),direction,[(0,.005),(.007,.005)],IRON,6)
    # Stage 2 retains the two cradles and paired longitudinals. Only the exposed
    # exhaust silhouette is added along the tunnel and beyond the rear apron.
    # Form a service opening where the downpipe passes through the splash tray.
    # Keep the opening local to the derived tray and roll the edge to shed water.
    outline=tuple(rounded(.204,1.654,.080,.128,.029))
    cutter=lids.extrusion('DownpipePassageTool',outline,(0,2,1),.201,.326,IRON)
    tray=bpy.data.objects['Underbody_Formed_engine_splash_tray']
    heights=[surface(tray.name,(x,.50,z),(0,-1,0)).y for x,z in outline]
    lids.subtract(tray,cutter)
    lip=[]
    for width,depth,offset in ((.080,.128,-.002),(.080,.128,.003),(.087,.135,.005),(.090,.138,.001)):
        lip.append([(x,y+offset,z) for (x,z),y in zip(rounded(.204,1.654,width,depth,.029),heights)])
    stack('EngineUndertray','SplashTray_ExhaustPassageHem',lip,IRON,True)
    # Deep-drawn raised collar protects the gap from angled views yet leaves a
    # running air gap at the hot pipe. The exit follows its local centreline.
    edge=lip[-2]
    def crown(radius,height):
        points=[]
        for index in range(len(edge)):
            angle=math.radians(-75+index*30)
            direction=Vector((math.cos(angle),math.sin(angle)))
            points.append((.209+direction.x*radius,height,1.672+direction.y*radius))
        return points
    stack('EngineUndertray','SplashTray_PipeHeatCollar',
          [edge,crown(.031,.292),crown(.029,.307),crown(.028,.306),crown(.030,.290),lip[-1]],'Bay Rotor Iron',True)
    line(group,'Exhaust_Downpipe',[(.209,.343,1.680),(.209,.326,1.674),(.209,.255,1.668),
          (.196,.211,1.612),(.137,.209,1.470),(.119,.218,.85),(.112,.219,.35),
          (.111,.224,.07)],.022,'Bay Rotor Iron',14,.025)
    turn(group,'Exhaust_CentreResonator',(.111,.224,.08),(0,0,-1),[(0,.024),(.035,.053),
          (.295,.053),(.331,.025)],'Bay Rotor Iron',16)
    line(group,'Exhaust_TailTube',[(.111,.224,-.245),(.110,.222,-.71),(.161,.246,-1.04),
        (.347,.241,-1.34),(.421,.226,-1.51),(.432,.223,-1.73)],.022,'Bay Rotor Iron',14)
    shell(group,'Exhaust_Muffler',.429,-1.874,[(.176,.103,.205,.035),(.185,.131,.253,.041),
        (.246,.131,.253,.041),(.256,.106,.208,.035)],'Bay Rotor Iron')
    turn(group,'Exhaust_RolledTailpipe',(.428,.222,-1.972),(0,-.07,-1),[(0,.023),(.235,.023),
        (.241,.025),(.244,.022),(.244,.019),(0,.019)],'Bay Rotor Iron',20,True)

def build():
    for name,color,roughness,metal in [
        (RED,(.29,.036,.018,1),.62,.03),('Bay Safety Ochre',(.42,.226,.036,1),.54,.10),
        (MILK,(.72,.76,.60,.53),.46,0),('Bay Ivory Nylon',(.56,.51,.36,1),.56,0),
        (TEAL,(.083,.29,.235,1),.46,0),('Bay Rotor Iron',(.21,.20,.176,1),.57,.72),
        (LABEL,(1,1,1,1),.60,.02)]:
        finish(name,color,roughness,metal)
    atlas=Path(__file__).resolve().parents[3]/'Assets/AshfordStageThree/Textures/ServiceDecals.png'
    img=bpy.data.images.load(str(atlas),check_existing=True)
    img.pack()
    nodes=bpy.data.materials[LABEL].node_tree
    tex=nodes.nodes.new('ShaderNodeTexImage')
    tex.image=img
    nodes.links.new(tex.outputs['Color'], nodes.nodes['Principled BSDF'].inputs['Base Color'])
    battery()
    plug()
    hydraulics()
    visible_chassis()
    pivots={'Battery':(.425,.590,1.505),'LampPlug':(-.457,.791,1.897),'LampPlugLatch':tuple(Vector((-.457,.803,1.897))+Vector((.093,0,-.013)).normalized()*.022),'BatteryRetainer':(.425,.606,1.619)}
    for o in bpy.context.scene.objects:
        if o.get('stage3_group') in pivots:
            o['pivot_vehicle']=pivots[o['stage3_group']]







