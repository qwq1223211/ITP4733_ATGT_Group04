"""Ashford Stage 3 engine compartment, authored in the vehicle frame (metres)."""
from math import atan2, cos, pi, sin, tau
import bpy
from mathutils import Vector
import lids

FIX = 'EngineFixed'
PIVOTS = {
    'Radiator': (0,.530,1.850), 'RadiatorCap': (.255,.755,1.850),
    'RadiatorUpperHose': (-.290,.713,1.829), 'RadiatorLowerHose': (.286,.354,1.830),
    'AirboxLower': (-.420,.640,1.295),
    'HeatShield': (.065, .804, 1.786),
    'ShieldNut': (-.022, .853, 1.758),
    'AirFilter': (-.420, .670, 1.295),
    'AirboxLid': (-.420, .716, 1.189),
    'AirboxClipLeft': (-.324, .700, 1.398),
    'AirboxClipRight': (-.516, .700, 1.398),
    'ValveCover': (0, .730, 1.415),
}
for i, (x, z) in enumerate(((.194, 1.669), (-.194, 1.669), (.194, 1.161), (-.194, 1.161)), 1):
    PIVOTS['ValveBolt' + str(i)] = (x, .825, z)

# Base colours are scene-linear. Metallic surfaces keep their own medium-tone values.
FINISH = {
    'BlockIron': ((.070,.084,.080), .58,.69),
    'CastAluminium': ((.30,.34,.33), .70,.55),
    'MachinedAlloy': ((.49,.54,.52), .82,.32),
    'ValveEnamel': ((.044,.122,.112), .50,.31),
    'ShieldAluminized': ((.52,.49,.40), .78,.47),
    'ZincFastener': ((.45,.43,.34), .85,.31),
    'FerrousOxide': ((.165,.092,.053), .52,.78),
    'MouldedPhenolic': ((.032,.040,.043), .12,.53),
    'Graphite': ((.017,.022,.022), .03,.70),
    'Rubber': ((.026,.030,.031), .02,.77),
    'FilterPaper': ((.637,.471,.257), .0,.91),
    'FilterSeal': ((.281,.079,.037), .0,.66),
    'CoreFins': ((.114,.148,.149), .71,.64),
    'WindingCopper': ((.42,.18,.055), .76,.48),
    'HoseMark': ((.47,.415,.25), .12,.62),
    'Ceramic': ((.67,.63,.51), .05,.27),
}


def materials():
    for key,(rgb,metal,rough) in FINISH.items():
        name='Powertrain_'+key
        m=bpy.data.materials.get(name) or bpy.data.materials.new(name)
        m.diffuse_color=(*rgb,1)
        m.metallic=metal
        m.roughness=rough
        m.use_nodes=True
        bs=m.node_tree.nodes.get("Principled BSDF")
        bs.inputs['Base Color'].default_value=(*rgb,1)
        bs.inputs['Metallic'].default_value=metal
        bs.inputs['Roughness'].default_value=rough


def tag(obj,group):
    obj['stage3_group']=group
    if group in PIVOTS:
        obj['pivot_vehicle']=PIVOTS[group]
    return obj


def rows(name,loops,mat,group=FIX,closed=False,smooth=True):
    return tag(lids.rings(name,loops,'Powertrain_'+mat,closed,smooth),group)


def mesh(name,vs,fs,mat,group=FIX,smooth=False):
    return tag(lids.mesh(name,vs,fs,'Powertrain_'+mat,smooth),group)


def rounded(x,z,w,d,r,n=3):
    r=min(r,w*.499,d*.499)
    return [(x+sx*(w/2-r)+r*cos(a+i*pi/(2*n)),z+sz*(d/2-r)+r*sin(a+i*pi/(2*n)))
            for sx,sz,a in ((1,1,0),(-1,1,pi/2),(-1,-1,pi),(1,-1,3*pi/2))
            for i in range(n+1)]


def rectrow(x,y,z,w,d,r,n=3):
    return [(a,y,b) for a,b in rounded(x,z,w,d,r,n)]


def cast(name,x,z,levels,mat,group=FIX,closed=False):
    n=2 if max(row[1] for row in levels)<.32 else 3
    return rows(name,[rectrow(x,y,z,w,d,r,n) for y,w,d,r in levels],mat,group,closed)


def foot(name,x,y,z,w,h,d,r,mat,group=FIX):
    lip=min(h*.23,.003,w*.09,d*.09,r*.5)
    n=2 if r>=.012 else 1
    return rows(name,[rectrow(x,y-h/2,z,w,d,r,n),rectrow(x,y+h/2-lip,z,w,d,r,n),
                      rectrow(x,y+h/2,z,w-2*lip,d-2*lip,max(r-lip,.0001),n)],mat,group)


def ring(c,axis,r,n,phase=0):
    d=Vector(axis).normalized()
    u=d.cross(Vector((0,1,0)) if abs(d.y)<.90 else Vector((0,0,1))).normalized()
    v=d.cross(u)
    return [Vector(c)+r*(u*cos(phase+i*tau/n)+v*sin(phase+i*tau/n)) for i in range(n)]


def turned(name,c,axis,profile,mat,n=16,group=FIX,bore=False,flat=False):
    d=Vector(axis).normalized()
    r=max(v for _,v in profile)
    # Around sub-centimetre hardware the silhouette budget is six to ten sides.
    max_sides=8 if r<.013 else 10 if r<=.025 else 12 if r<.041 else 18
    n=min(n,max_sides)
    return rows(name,[ring(Vector(c)+d*t,d,r,n) for t,r in profile],mat,group,bore,not flat)


def tube(name,points,r,mat,n=10,group=FIX,bend=.25):
    ps=[Vector(p) for p in points]
    path=ps[:1]
    for i in range(1,len(ps)-1):
        p=ps[i]
        a=p.lerp(ps[i-1],bend)
        b=p.lerp(ps[i+1],bend)
        angle=(p-ps[i-1]).angle(ps[i+1]-p)
        if angle<.24:
            path.append(p)
        else:
            samples=(0,.5,1) if r>=.011 and angle>.85 else (0,1)
            path.extend([(1-u)**2*a+2*u*(1-u)*p+u*u*b for u in samples])
    path+=ps[-1:]
    return path_tube(name,path,r,mat,min(n,6 if r<.006 else 8 if r<.011 else 12),group)


def path_tube(name,path,r,mat,n=10,group=FIX):
    path=[Vector(p) for p in path]
    directions=[(path[min(i+1,len(path)-1)]-path[max(i-1,0)]).normalized() for i in range(len(path))]
    d=directions[0]
    basis=d.cross(Vector((0,1,0)) if abs(d.y)<.90 else Vector((0,0,1))).normalized()
    loops=[]
    for i,(p,t) in enumerate(zip(path,directions)):
        if i: basis=d.rotation_difference(t)@basis
        tangent=t.cross(basis)
        radius=r[i] if isinstance(r,list) else r
        loops.append([p+radius*(basis*cos(j*tau/n)+tangent*sin(j*tau/n)) for j in range(n)])
        d=t
    return rows(name,loops,mat,group)


UP=(0,1,0)
FRONT=(0,0,1)
RIGHT=(1,0,0)


def hexhead(name,c,d,r=.009,group=FIX):
    return turned(name,c,d,[(0,r*.85),(.001,r),(.006,r),(.007,r*.84)],'ZincFastener',6,group,flat=True)


def washer(name,c,d,r=.011,ri=.005,group=FIX,mat='ZincFastener'):
    return turned(name,c,d,[(0,r),(.0028,r),(.0028,ri),(0,ri)],mat,16,group,True)


def pierced(name,c,d,rad,outer,length,mat,group=FIX,n=20):
    return turned(name,c,d,[(0,outer),(length,outer),
                              (length,rad),(0,rad)],mat,n,group,True)


def punch(obj,c,d,r,depth,n=16):
    tool=turned('Powertrain die',c,d,[(0,r),(depth,r)],'Graphite',n)
    lids.subtract(obj,tool)


def engine():
    rows('Sump_DrawnOilPan',[rectrow(0,y,z,w,d,r) for y,z,w,d,r in
         ((.303,1.362,.190,.349,.027),(.309,1.365,.205,.356,.034),
          (.332,1.352,.222,.354,.038),(.365,1.373,.237,.402,.030),
          (.393,1.393,.278,.466,.022))],'MouldedPhenolic')
    for i in range(4):
        foot('Sump_DrawnBead',0,.315,1.259+i*.055,.193,.017,.012,.005,'MouldedPhenolic')
    cast('Engine_CrankcaseCasting',0,1.406,[(.389,.276,.460,.025),(.404,.304,.489,.025),
          (.422,.308,.488,.027),(.479,.343,.481,.034),(.511,.318,.508,.027),
          (.60,.330,.529,.020),(.651,.339,.550,.023)],'BlockIron')
    foot('Engine_SumpFlange',0,.393,1.406,.312,.010,.485,.018,'BlockIron')
    # Sand-cast core plugs and stiffening webs along both water jackets.
    for s in (-1,1):
        for i in range(4):
            z=1.219+i*.123
            turned('Engine_CorePlugLip',(s*.161,.565,z),(s,0,0),[(0,.024),(.005,.024),(.007,.018)],'FerrousOxide',8)
            tube('Engine_BlockGusset',[(s*.149,.421,z-.034),(s*.164,.485,z-.014),(s*.162,.601,z+.041)],
                 .010,'BlockIron',5)
        # Paired bonded engine mounts tie the block to the cross-member shoulders.
        tube('Engine_CradleBracket',[(s*.141,.486,1.579),(s*.176,.468,1.577),(s*.216,.444,1.578)],.028,'BlockIron',6)
        turned('Engine_MountPedestal',(s*.216,.352,1.577),UP,[(0,.037),(.007,.037),(.053,.026),(.058,.031)],'BlockIron',10)
        turned('Engine_CradleIsolator',(s*.216,.409,1.577),UP,[(0,.030),(.006,.033),(.028,.027),(.036,.030)],'Rubber',12)
    foot('Engine_HeadGasket',0,.650,1.415,.359,.006,.561,.020,'Graphite')
    cast('Engine_CylinderHead',0,1.415,[(.653,.354,.555,.018),(.661,.360,.562,.020),
          (.677,.351,.558,.021),(.720,.355,.562,.020),(.733,.368,.577,.020)],'CastAluminium')
    # Closed wall around a recessed rocker chamber; cover removal exposes the rockers.
    cast('Engine_RockerGasketSeat',0,1.415,[(.731,.365,.574,.023),(.744,.367,.575,.024),
         (.744,.308,.519,.025),(.732,.307,.518,.025)],'MachinedAlloy',closed=True)
    turned('Engine_RockerShaft',(0,.759,1.162),FRONT,[(0,.012),(.504,.012)],'MachinedAlloy',14)
    for i in range(4):
        z=1.216+i*.129
        foot('Engine_ShaftPedestal',0,.744,z,.041,.030,.028,.006,'CastAluminium')
        for s in (-1,1):
            zz=z+s*.025
            tube('Engine_RockerLever',[(s*-.046,.751,zz),(0,.768,zz),(s*.046,.756,zz)],.0085,'CastAluminium',6)
            turned('Engine_ValveSpring',(s*.057,.738,zz),UP,[(0,.009),(.005,.010),(.008,.008),(.013,.010),(.016,.008),(.021,.010)],'BlockIron',5)
    # Cylinder head side-mounted spark plugs leave the removable rocker cover independent.
    for i in range(4):
        z=1.223+i*.116
        d=Vector((-.78,.63,0)).normalized()
        c=Vector((-.169,.705,z))
        turned('Ignition_PlugHex',c,d,[(0,.011),(.012,.011)],'MachinedAlloy',6,flat=True)
        turned('Ignition_CeramicInsulator',c+.010*d,d,[(0,.007),(.010,.008),(.013,.006),(.016,.0075),(.023,.006)],'Ceramic',8)
        ep=c+.035*d
        turned('Ignition_SiliconeBoot',c+.022*d,d,[(0,.008),(.006,.010),(.017,.009),(.024,.006)],'Rubber',12)
        tube('Ignition_HighTensionLead',[ep,(-.223,.742,z),(-.244,.696,z-.018),(-.242,.680,1.19),(-.217+i*.008,.686,1.135)],.0034,'Graphite',8)
    turned('Ignition_Distributor',(-.207,.63,1.136),UP,[(0,.030),(.024,.033),(.030,.042),(.048,.042),(.055,.034)],'MouldedPhenolic',18)
    # Ground pad face (+X), and starter B+ insulator/stud at the agreed cable targets.
    turned('Engine_EarthLugSeat',(.157,.584,1.375),RIGHT,[(0,.020),(.047,.018),(.056,.015)],'MachinedAlloy',14)
    turned('Engine_EarthStud',(.211,.584,1.375),RIGHT,[(0,.004),(.012,.004)],'ZincFastener',10)
    turned('Starter_Motor',(.181,.454,1.201),FRONT,[(0,.032),(.010,.040),(.124,.040),(.140,.034),(.149,.026)],'BlockIron',18)
    turned('Starter_Solenoid',(.206,.492,1.255),FRONT,[(0,.020),(.007,.023),(.070,.023),(.078,.019)],'MouldedPhenolic',16)
    turned('Starter_InsulatedFeedthrough',(.207,.497,1.297),RIGHT,[(0,.011),(.025,.011),(.029,.009)],'MouldedPhenolic',12)
    turned('Starter_PositiveStud',(.234,.497,1.297),RIGHT,[(0,.004),(.010,.004)],'WindingCopper',10)


def valve_cover():
    g='ValveCover'
    # Rounded crown, draw shoulder and turned-under flange with a hollow reverse face.
    cast('RockerCover_DeepDrawnShell',0,1.415,[(.849,.218,.462,.056),(.848,.253,.483,.054),
         (.841,.282,.506,.055),(.826,.304,.528,.046),(.768,.329,.545,.036),
         (.750,.348,.559,.031),(.750,.361,.569,.022),(.744,.361,.569,.022),
         (.744,.330,.542,.023),(.754,.325,.537,.026),(.824,.298,.520,.039),
         (.840,.256,.483,.044),(.845,.216,.455,.048)],'ValveEnamel',g)
    cast('RockerCover_CompressionGasket',0,1.415,[(.740,.356,.568,.023),(.745,.358,.570,.024),
         (.745,.332,.544,.025),(.740,.332,.544,.025)],'Graphite',g,True)
    # Five parallel pressed ribs stop short of the breather/filler recess and roll into the crown.
    for i in range(5):
        x=(i-2)*.034
        foot('RockerCover_RaisedFlute',x,.849,1.448,.014,.007,.335-abs(i-2)*.013,.006,'ValveEnamel',g)
    c=(.052,.843,1.212)
    turned('RockerCover_OilFillerNeck',c,UP,[(0,.035),(.010,.039),(.017,.038)],'MachinedAlloy',24,g)
    turned('RockerCover_BayonetOilCap',(.052,.857,1.212),UP,[(0,.033),(.004,.040),(.012,.040),(.017,.035),
           (.020,.025)],'MouldedPhenolic',24,g)
    foot('RockerCover_FillerFingerBar',.052,.879,1.212,.055,.014,.015,.006,'MouldedPhenolic',g)
    for key,(x,y,z) in PIVOTS.items():
        if not key.startswith('ValveBolt'): continue
        s=1 if x>0 else -1
        for name,lo,hi,mat,grp in [('Engine_CoverBoss',.708,.742,'CastAluminium',FIX),('RockerCover_FastenerEar',.744,.811,'ValveEnamel',g)]:
            # Cast outrigger has its own clearance hole, outside the side wall of the cover.
            prof=lids.stadium((s*.161,z),(x,z),.016,5)
            boss=tag(lids.extrusion(name,prof,(0,2,1),lo,hi,'Powertrain_'+mat),grp)
            punch(boss,(x,lo-.002,z),UP,.0055,hi-lo+.004,12)
        washer('RockerCover_BoltCup',(x,.811,z),UP,.015,.0055,g,'MachinedAlloy')
        turned(key+'_ShoulderedShank',(x,.715,z),UP,[(0,.0042),(.030,.0042),(.033,.0048),(.100,.0048)],'ZincFastener',12,key)
        washer(key+'_CaptiveWasher',(x,.814,z),UP,.013,.0048,key)
        hexhead(key+'_DriveHead',(x,.817,z),UP,.010,key)

def exhaust():
    # Four side ports collect along the right of the longitudinal head. The elbow
    # and its exhaust shield stand forward of the belt, above the front crossmember.
    for i in range(4):
        z=1.223+i*.127
        turned('Exhaust_PortFlange',(.170,.696,z),RIGHT,[(0,.031),(.014,.031)],'FerrousOxide',14)
        tube('Exhaust_CastRunner',[(.180,.696,z),(.216,.693,z+.006),(.244,.652,z+.039),
                                   (.246,.634,z+.094)],.021,'FerrousOxide',10)
    tube('Exhaust_CollectorLog',[(.246,.635,1.310),(.246,.635,1.595),(.233,.656,1.704),
                                (.175,.693,1.754),(.101,.730,1.763),(.045,.737,1.775)],.032,'FerrousOxide',16)
    tube('Exhaust_OutletElbow',[(.045,.737,1.775),(.048,.721,1.790),(.090,.649,1.779),
                                (.167,.555,1.765),(.210,.481,1.759),(.209,.380,1.751),
                                (.209,.343,1.722),(.209,.343,1.680)],.022,'FerrousOxide',14)
    flange=tag(lids.extrusion('Exhaust_DownpipeTwoBoltFlange',lids.stadium((.179,.343),(.239,.343),.010,6),
                           (0,1,2),1.680,1.687,'Powertrain_FerrousOxide'),FIX)
    # Offset paired ears on a thicker central sealing ferrule.
    turned('Exhaust_OutletFerrule',(.209,.343,1.680),FRONT,[(0,.028),(.008,.028),(.012,.023)],'FerrousOxide',18)
    for x in (.179,.239):
        punch(flange,(x,.343,1.679),FRONT,.004, .010,10)
    # Drawn heat shield has a curved crown, rolled skirt, a real reverse face and bolt holes.
    xs=[-.104,-.094,-.080,-.060,-.026,.008,.044,.080,.116,.150,.176,.185]
    cross=[(-.045,-.012),(-.039,.000),(-.032,.008),(-.019,.010),(.004,.005),
           (.020,-.010),(.034,-.039),(.046,-.059),(.050,-.061),(.0505,-.063)]
    def crown(x): return .837-.017*((x-.035)/.15)**2-.010*min(1,max(0,(x+.018)/.070))
    outer=[]
    for i,x in enumerate(xs):
        t=abs((x-.0405)/.1455)
        trim=max(0,(t-.65))* .050
        outer.append([(x,crown(x)+dy-.002*trim,1.786+dz*(1-2.6*trim)) for dz,dy in cross])
    vs=[p for row in outer for p in row]
    k=len(cross); m=len(xs)
    faces=[(i*k+j,(i+1)*k+j,(i+1)*k+j+1,i*k+j+1) for i in range(m-1) for j in range(k-1)]
    count=len(vs)
    vs.extend([(x,y-.0018,z-.0006) for x,y,z in vs[:]])
    faces+= [tuple(i+count for i in reversed(f)) for f in faces[:]]
    border=list(range(k))+[i*k+k-1 for i in range(1,m)]+list(range(m*k-2,(m-1)*k-1,-1))+[i*k for i in range(m-2,0,-1)]
    faces.extend((a,b,b+count,a+count) for a,b in zip(border,border[1:]+border[:1]))
    shield=mesh('Shield_DishedThermalPressing',vs,faces,'ShieldAluminized','HeatShield',True)
    for i,x in enumerate((-.022,.128)):
        z=1.758
        h=crown(x)+.008
        punch(shield,(x,h-.02,z),UP,.0065,.04)
        # Welded collar below the shield holds the M8 stud when the shield is off.
        tube('Exhaust_ShieldStand',[(.07 if i==0 else .14,.726,1.752),(x,.768,z),(x,h-.008,z)],.010,'BlockIron',12)
        turned('Exhaust_ShieldStud',(x,h-.010,z),UP,[(0,.004),(.025,.004),(.026,.0032)],'BlockIron',12)
        washer('Shield_DimpledSeat',(x,h-.0005,z),UP,.016,.0065,'HeatShield','ShieldAluminized')
        grp='HeatShield' if i else 'ShieldNut'
        pierced('Shield_NutFlange',(x,h+.0022,z),UP,.006,.012,.0027,'ZincFastener',grp,18)
        turned('Shield_SixPointNut',(x,h+.0048,z),UP,[(0,.0082),(.001,.0092),(.0075,.0092),(.009,.0078),(.009,.0062),(0,.0062)],
               'ZincFastener',6,grp,True,True)
    for x in (-.073,-.045,.002,.035,.071,.103,.157):
        top=crown(x)
        path_tube('Shield_StampedStiffener',[(x,top+.008,1.773),(x,top+.007,1.785),
             (x,top-.003,1.801),(x,top-.025,1.813),(x,top-.041,1.823)],.003,'ShieldAluminized',6,'HeatShield')
    tube('Oil_DipstickGuide',[(.170,.501,1.451),(.236,.567,1.468),(.264,.694,1.487),(.267,.747,1.493)],.0055,'MachinedAlloy',10)
    turned('Oil_DipstickCollar',(.267,.746,1.493),UP,[(0,.008),(.010,.008)],'FilterSeal',12)
    tor=[(.267+.016*cos(i*tau/18),.771+.017*sin(i*tau/18),1.493) for i in range(19)]
    path_tube('Oil_DipstickPullLoop',tor,.004,'FilterSeal',8)


def airbox():
    x,z=-.420,1.295
    before=set(bpy.context.scene.objects)
    # Lower clean-air plenum and a deep, hollow panel-filter seat.
    tray=cast('AirCleaner_LowerPlenum',x,z,[(.593,.181,.135,.023),(.597,.198,.145,.024),
             (.619,.231,.165,.018),(.671,.257,.192,.016),(.682,.267,.203,.015),
             (.687,.267,.203,.015),(.687,.248,.185,.012),(.679,.247,.185,.012),
             (.644,.235,.175,.012),(.624,.214,.153,.014),(.603,.178,.126,.018)],'MouldedPhenolic')

    # Outlet penetrates the lower plenum aft. Its horizontal collar stays fixed as the lid opens.
    punch(tray,(x+.030,.618,1.168),FRONT,.020,.091)
    pierced('AirCleaner_OutletFerrule',(x+.030,.618,1.165),FRONT,.019,.025,.063,'MouldedPhenolic')
    for s in (-1,1):
        foot('AirCleaner_SideSupport',x+s*.116,.603,z,.037,.026,.125,.008,'BlockIron')
        tube('AirCleaner_CradleStrap',[(x+s*.116,.600,z+.041),(x+s*.115,.541,z+.048),
                                      (x+s*.126,.475,z+.061),(-.545,.456,z+.061)],.010,'BlockIron',6)
    foot('AirCleaner_InnerApronFoot',-.556,.454,z+.061,.079,.017,.070,.010,'BlockIron')
    for i in range(4):
        foot('AirCleaner_TraySupportRib',x,.626,z+(i-1.5)*.035,.212,.036,.008,.004,'MouldedPhenolic')
    for sx in (-1,1):
        for sz in (-1,1):
            foot('AirCleaner_FilterSeatingPad',x+sx*.106,.6425,z+.006+sz*.068,.017,.008,.014,.004,'MouldedPhenolic')
    g='AirFilter'
    fz=z+.006
    cast('AirCleaner_ContinuousFilterSeat',x,fz,[(.679,.251,.182,.012),(.683,.251,.182,.012),
         (.683,.229,.155,.009),(.679,.229,.155,.009)],'MouldedPhenolic',closed=True)
    cast('Filter_MouldedUrethaneRim',x,fz,[(.647,.219,.142,.010),(.650,.224,.145,.010),
          (.680,.224,.145,.010),(.683,.226,.148,.011),(.683,.240,.164,.012),(.687,.239,.164,.012),
          (.687,.214,.133,.007),(.681,.211,.132,.007),(.650,.209,.131,.007),
          (.647,.209,.131,.007)],'FilterSeal',g,True)
    # Accordion sheet spans the framed aperture, including its folded undersides.
    vs=[]; fs=[]
    for i in range(49):
        px=x-.109+i*.218/48
        h=.680 if i%2 else .652
        for dz in (-.067,.067):
            vs.extend([(px,h,fz+dz),(px,h-.0011,fz+dz)])
        if i:
            a=(i-1)*4
            fs.extend([(a,a+2,a+6,a+4),(a+1,a+5,a+7,a+3),(a,a+4,a+5,a+1),(a+2,a+3,a+7,a+6)])
    fs += [(0,1,3,2),(192,194,195,193)]
    mesh('Filter_FoldedCelluloseMedia',vs,fs,'FilterPaper',g)
    g='AirboxLid'
    lid=cast('AirCleaner_DomedServiceLid',x,z,[(.745,.183,.116,.032),(.742,.208,.139,.029),
             (.729,.239,.169,.024),(.709,.256,.190,.020),(.692,.264,.199,.015),
             (.692,.273,.207,.016),(.687,.273,.207,.016),(.687,.247,.182,.013),
             (.695,.248,.183,.013),(.708,.247,.180,.015),(.726,.230,.163,.019),
             (.737,.199,.132,.026),(.740,.179,.112,.029)],'MouldedPhenolic',g)
    for i in range(6):
        foot('AirCleaner_LidReinforcement',x+(i-2.5)*.024,.745,z-.012,.008,.007,.104-abs(i-2.5)*.009,.004,'MouldedPhenolic',g)
    # Short forward-facing induction scoop is carried by the lid and opens through its side.
    punch(lid,(x,.714,1.346),FRONT,.017,.055)
    scoops=[]
    for zz,hh,ww,cy in ((1.346,.028,.068,.714),(1.367,.030,.076,.715),(1.389,.031,.087,.719),
                          (1.405,.036,.092,.722),(1.405,.029,.085,.722),(1.383,.024,.078,.719),(1.346,.021,.061,.714)):
        scoops.append([(u,v,zz) for u,v in rounded(x,cy,ww,hh,.006)])
    rows('AirCleaner_RamAirMouth',scoops,'MouldedPhenolic',g,True)
    for side,xx in (('Left',-.324),('Right',-.516)):
        # Tool clearance scallops let both lips pass the fixed pin brackets.
        for near,far in ((1.174,1.204),(1.383,1.418)):
            cutter=lids.box('Lid pocket punch',xx-.026,xx+.026,.680,.733,near,far)
            lids.subtract(lid,cutter)
        for off in (-.016,.016):
            foot('AirCleaner_ClipBracketToe',xx+off,.685,1.397,.007,.022,.015,.003,'MouldedPhenolic')
            pierced('AirCleaner_ClipAxleLug',(xx+off-.004,.700,1.398),RIGHT,.00235,.0065,.008,'MouldedPhenolic',n=12)
        turned('AirCleaner_ClipPivotPin',(xx-.022,.700,1.398),RIGHT,[(0,.0021),(.044,.0021)],'MachinedAlloy',10)
        foot('AirCleaner_LidCatch',xx,.725,1.383,.037,.006,.030,.003,'MouldedPhenolic',g)
        cg='AirboxClip'+side
        # Continuous stainless over-centre wire with two hooked ends on the stationary pin.
        wire=[(xx-.009,.700,1.4028),(xx-.009,.702,1.407),(xx-.013,.720,1.406),
              (xx-.010,.7305,1.398),(xx+.010,.7305,1.398),(xx+.013,.720,1.406),
              (xx+.009,.702,1.407),(xx+.009,.700,1.4028)]
        tube('AirCleaner_SpringBail'+side,wire,.0018,'MachinedAlloy',6,cg,.19)
        for dx in (-.009,.009):
            pierced('AirCleaner_SpringEye', (xx+dx-.0015,.700,1.398),RIGHT,.00255,.0048,.003,'MachinedAlloy',cg,8)
        foot('AirCleaner_ClipThumbPad'+side,xx,.718,1.407,.029,.011,.005,.002,'MouldedPhenolic',cg)
        for dx in (-.016,.016):
            tube('AirCleaner_HingeStay',[(xx+dx,.682,1.196),(xx+dx,.698,1.191),(xx+dx,.711,1.189)],.0033,'MouldedPhenolic',6)
            pierced('AirCleaner_FixedHingeEar',(xx+dx-.002,.716,1.189),RIGHT,.0025,.006,.004,'MouldedPhenolic',n=8)
        pierced('AirCleaner_LidHingeKnuckle',(xx-.007,.716,1.189),RIGHT,.0026,.007,.014,'MouldedPhenolic',g,10)
        tube('AirCleaner_HingeWeb',[(xx,.716,1.194),(xx,.719,1.205),(xx,.721,1.212)],.0025,'MouldedPhenolic',6,g)
        turned('AirCleaner_HingePin',(xx-.020,.716,1.189),RIGHT,[(0,.002),(.040,.002)],'ZincFastener',10)
    for ob in set(bpy.context.scene.objects)-before:
        if ob.get('stage3_group')==FIX and not any(k in ob.name for k in ('SideSupport','CradleStrap','InnerApronFoot')):
            tag(ob,'AirboxLower')
    intake()

def hose_band(name,c,d,r):
    d=Vector(d).normalized()
    pierced(name+'_Band',Vector(c)-d*.004,d,r-.0004,r+.0016,.008,'MachinedAlloy',n=16)
    axis=Vector((1,0,0)) if abs(d.x)<.65 else Vector((0,0,1))
    tangent=d.cross(axis).normalized()
    pad=Vector(c)+axis*r
    turned(name+'_WormScrew',pad-tangent*.006,tangent,[(0,.0028),(.011,.0028),(.012,.0036),(.015,.0036)],'ZincFastener',8)


def intake():
    # Capped end couplings and a bellows changing direction continuously between actual host sockets.
    ps=[Vector(p) for p in ((-.390,.618,1.165),(-.390,.618,1.070),(-.305,.651,1.073),(-.237,.651,1.098))]
    path=[]; radii=[]
    for i in range(31):
        t=i/30
        path.append((1-t)**3*ps[0]+3*(1-t)**2*t*ps[1]+3*(1-t)*t*t*ps[2]+t**3*ps[3])
        radii.append(.025+(.0033 if 3<=i<=27 and i%3!=0 else 0))
    path_tube('Intake_FlexibleBellows',path,radii,'Rubber',10)
    for i,d in ((0,path[1]-path[0]),(-1,path[-1]-path[-2])):
        hose_band('Intake_EndClamp',path[i],d,.025)
    tube('Intake_ThrottleBody',[ps[-1],(-.219,.651,1.105),(-.203,.651,1.119)],.023,'CastAluminium',14)
    tube('Intake_ManifoldPlenum',[(-.206,.651,1.115),(-.218,.651,1.168),(-.218,.642,1.560),(-.215,.644,1.611)],.027,'CastAluminium',16)
    for i in range(4):
        z=1.201+i*.125
        tube('Intake_PortRunner',[(-.214,.647,z),(-.193,.668,z+.009),(-.168,.679,z+.022)],.018,'CastAluminium',8)


def drive():
    # Axes face the grille. The common tangency envelope wraps all three pulleys.
    spec=[(0,.454,.077),(-.196,.566,.045),(.035,.648,.051)]
    for i,(x,y,r) in enumerate(spec):
        if i==1: continue
        turned('Timing_DriveNose',(x,y,1.639),FRONT,[(0,r*.85),(.015,r*.93),(.045,r*.83),(.058,r*.58),(.066,r*.49)],
               'CastAluminium',18)
    for x,y,r in spec:
        turned('Drive_TwoGroovePulley',(x,y,1.695),FRONT,[(0,r),(.008,r-.004),
               (.012,r),(.016,r-.004),(.020,r),(.023,r*.78),(.014,r*.69),(.014,r*.32),(.024,r*.26)],'BlockIron',14)
        washer('Drive_HubWasher',(x,y,1.719),FRONT,r*.23,.004)
        hexhead('Drive_CentreBolt',(x,y,1.722),FRONT,r*.145)
    # Two closed loops in front-profile space, with 3.8 mm of compressed belt rubber.
    points=sorted((x+r*cos(i*tau/36),y+r*sin(i*tau/36)) for x,y,r in spec for i in range(36))
    def half(seq):
        hull=[]
        for p in seq:
            while len(hull)>1:
                a,b=hull[-2:]
                if (b[0]-a[0])*(p[1]-a[1])-(b[1]-a[1])*(p[0]-a[0])>1e-10: break
                hull.pop()
            hull.append(p)
        return hull[:-1]
    hull=half(points)+half(reversed(points))
    sections=[]
    for i,(x,y) in enumerate(hull):
        prev=Vector(hull[i-1])
        nxt=Vector(hull[(i+1)%len(hull)])
        d=(nxt-prev).normalized()
        ex,ey=x+.0038*d.y,y-.0038*d.x
        sections.append([(x,y,1.700),(ex,ey,1.699),(ex,ey,1.714),(x,y,1.713)])
    rows('Drive_ContinuousVBelt',sections,'Rubber',closed=True)
    # Axial ventilation slots are open around the exposed copper stator.
    x,y=-.196,.566
    turned('Alternator_CopperStator',(x,y,1.594),FRONT,[(0,.049),(.009,.055),(.078,.055),(.085,.044)],'WindingCopper',22)
    for z in (1.591,1.658):
        turned('Alternator_EndCasting',(x,y,z),FRONT,[(0,.039),(.006,.060),(.013,.064),(.019,.064),
               (.021,.060),(.015,.048),(.009,.034)],'CastAluminium',24)
    for i in range(10):
        a=i*tau/10
        pts=[(x+r*cos(a+tw),y+r*sin(a+tw),z) for r,tw,z in ((.039,-.15,1.683),(.062,0,1.669),(.063,.16,1.605),(.059,.22,1.597))]
        path_tube('Alternator_VentBridge',pts,.005,'CastAluminium',5)
    turned('Alternator_NoseBearing',(x,y,1.671),FRONT,[(0,.028),(.012,.025),(.020,.016),(.031,.014)],'MachinedAlloy',16)
    tube('Alternator_AdjusterArm',[(-.183,.579,1.602),(-.157,.629,1.612),(-.123,.650,1.649)],.011,'BlockIron',6)
    tube('Alternator_PivotBracket',[(-.197,.516,1.612),(-.185,.501,1.613),(-.144,.493,1.605)],.017,'CastAluminium',6)
    turned('Alternator_PivotBolt',(-.194,.516,1.597),FRONT,[(0,.007),(.037,.007),(.038,.011),(.044,.011)],'ZincFastener',6)


def radiator():
    before=set(bpy.context.scene.objects)
    z=1.850
    # Punched core face with actual stacked louvres and flat vertical water tubes.
    # A dark core behind the louvres supplies the visible optical depth.
    foot('Radiator_CoreMatrix',0,.529,z,.650,.331,.036,.003,'CoreFins')
    for face in (1,-1):
        vs=[]; fs=[]
        for i in range(29):
            y=.369+i*.0114
            start=len(vs)
            for x in (-.325,.325):
                for dy,dz in ((-.001,0),(.0003,.0028),(.0013,0)):
                    vs.append((x,y+dy,z+face*(.018+dz)))
            for j in range(3):
                fs.append((start+j,start+(j+1)%3,start+3+(j+1)%3,start+3+j))
            fs.extend([(start+2,start+1,start),(start+3,start+4,start+5)])
        mesh('Radiator_LouvredFinStack',vs,fs,'CoreFins')
        for i in range(13):
            x=-.306+i*.051
            tag(lids.box('Radiator_VerticalWaterTube',x-.0015,x+.0015,.367,.694,z+face*.021-.0006,z+face*.021+.0006,'Powertrain_CastAluminium'),FIX)
    for s in (-1,1):
        foot('Radiator_EndChannel',s*.330,.530,z,.016,.341,.047,.003,'BlockIron')
        # Removable stamped upper strap bears on the top tank and tie bar.
        levels=[(.307,.7297,1.859),(.309,.7297,1.867),(.328,.766,1.878),
                (.342,.7618,1.890),(.344,.7622,1.904)]
        rows('Radiator_UpperTieStay',[[(s*x+dx,y+dy,depth) for dx,dy in
             ((-.007,0),(.007,0),(.007,.003),(-.007,.003))] for x,y,depth in levels],
             'BlockIron','RadiatorUpperStays',smooth=False)
        turned('Radiator_UpperStayBolt',(s*.343,.7647,1.897),UP,[(0,.006),(.004,.006)],
               'ZincFastener',6,'RadiatorUpperStays',flat=True)
        foot('Radiator_CradleCushion',s*.220,.3315,z,.052,.021,.036,.006,'Rubber')
        tube('Radiator_LowerSaddle',[(s*.220,.318,1.846),(s*.330,.322,1.838),(s*.425,.386,1.831),(s*.470,.449,1.836)],.010,'BlockIron',6)
    lower_tank=cast('Radiator_LowerHeader',0,z,[(.342,.633,.033,.011),(.347,.653,.046,.011),
         (.362,.666,.050,.009),(.369,.664,.047,.008)],'MouldedPhenolic')
    tank=cast('Radiator_TopHeader',0,z,[(.693,.665,.049,.011),(.699,.677,.052,.011),(.710,.670,.047,.012),
         (.726,.647,.042,.015),(.730,.616,.033,.015)],'MouldedPhenolic')
    for i in range(8):
        x=-.310+i*.08857
        for s in (-1,1):
            tab=[(x,.692,z+s*.021),(x,.694,z+s*.026),(x,.704,z+s*.027),(x,.707,z+s*.020)]
            sections=[[(u+dx,v+dy,w) for dx,dy in ((-.003,-.0005),(.003,-.0005),(.003,.0005),(-.003,.0005))] for u,v,w in tab]
            rows('Radiator_CrimpTang',sections,'MachinedAlloy',smooth=False)
    c=(.255,.729,z)
    punch(tank,(.255,.710,z),UP,.016,.041)
    neck=turned('Radiator_BayonetFillerNeck',c,UP,[(0,.022),(.008,.023),(.012,.021),(.022,.021),
           (.023,.026),(.026,.026),(.026,.017),(.004,.017),(0,.016)],'MachinedAlloy',18,bore=True)
    turned('Radiator_PressureCap',(.255,.755,z),UP,[(.013,.019),(.011,.027),(.007,.031),
           (.001,.029),(0,.0275),(0,.0265),(.004,.0265),(.007,.021)],'ZincFastener',18)
    turned('Radiator_CapPressureValve',(.255,.755,z),UP,[(-.013,.013),(-.012,.015),(-.010,.015),
           (-.009,.009),(-.006,.008),(-.004,.010),(-.002,.008),(.001,.01),(.008,.009)],'BlockIron',12)
    foot('Radiator_CapWingGrip',.255,.761,z,.073,.008,.022,.010,'ZincFastener')
    turned('Radiator_CapStamp',(.255,.767,z),UP,[(0,.015),(.0015,.015)],'HoseMark',18)
    punch(neck,(.270,.750,z),RIGHT,.00275,.020,8)
    turned('Radiator_OverflowBarb',(.273,.750,z),RIGHT,[(0,.005),(.027,.004),(.032,.005),(.038,.0035),(.042,.0035),(.042,.0025),(0,.0025)],'MachinedAlloy',10,bore=True)
    for ob in set(bpy.context.scene.objects)-before:
        if any(key in ob.name for key in ('PressureCap','CapWingGrip','CapStamp','CapPressureValve')):
            tag(ob,'RadiatorCap')
    # Formed shroud necks down to the circular fan duct. Blade tips stay inside
    # the cylindrical throat; mounting struts terminate on its flange.
    center=.527; fan_x=-.160; rr=.148; N=26
    loops=[]
    for depth,mode,rad in ((1.824,'rect',0),(1.816,'rect',0),(1.8045,'round',rr+.017),
                           (1.774,'round',rr+.011),(1.774,'round',rr+.005),(1.8035,'round',rr+.010),
                           (1.812,'rect',0),(1.824,'rectInner',0)):
        row=[]
        for i in range(N):
            a=i*tau/N
            vx,vy=cos(a),sin(a)
            if mode.startswith('rect'):
                w,h=(.321,.161) if mode=='rect' else (.317,.157)
                t=1/max(abs(vx)/w,abs(vy)/h)
                x,y=vx*t,center+vy*t
                # Form a relief above the moulded lower hose and its clamp.
                y+=.034*max(0,min(1,(x-.18)/.08))*max(0,min(1,(.425-y)/.054))
                row.append((x,y,depth-.006*max(0,min(1,(abs(x)-.215)/.045))))
            else: row.append((fan_x+vx*rad,center+vy*rad,depth))
        loops.append(row)
    carrier='RadiatorFanCarrier'
    rows('Radiator_FormedFanShroud',loops,'MouldedPhenolic',carrier,closed=True)
    # The carrier attaches to the lower saddle on both sides so the radiator
    # can slide out independently while the fan remains mounted to the chassis.
    for side in (-1,1):
        points=[(.304,.402,1.814),(.349,.395,1.817),(.416,.379,1.833)]
        rows('FanCarrier_SaddleStrap',[[(side*x,y+dy,zz+dz) for dy,dz in
             ((-.005,-.002),(.005,-.002),(.005,.002),(-.005,.002))] for x,y,zz in points],
             'BlockIron',carrier,smooth=False)
    turned('Fan_CentreMotor',(fan_x,center,1.769),FRONT,[(0,.037),(.004,.045),(.032,.045),(.039,.037)],'BlockIron',20)
    for i in range(7):
        a=tau*i/7
        sections=[]
        for r,b,span,depth in ((.040,-.04,.39,1.796),(.076,.03,.39,1.795),(.121,.20,.33,1.795),(.145,.39,.23,1.796)):
            sections.append([(fan_x+r*cos(a+b+u*span),center+r*sin(a+b+u*span),depth+delta)
                             for u,delta in ((-.5,-.005),(.05,.0015),(.5,.006),(.5,.003),(.03,-.0015),(-.5,-.008))])
        rows('Fan_TwistedBlade',sections,'Graphite')
    for i in range(3):
        a=i*tau/3+.3
        tube('Fan_MotorSupport',[(fan_x+r*cos(a+t),center+r*sin(a+t),depth) for r,t,depth in
             ((.035,0,1.774),(.090,.12,1.770),(.158,.24,1.778))],.006,'MouldedPhenolic',8)
    for ob in set(bpy.context.scene.objects)-before:
        if ob.name.startswith('Fan_'):
            tag(ob,carrier)
        elif ob.get('stage3_group')==FIX and not any(key in ob.name for key in ('TieStay','CradleCushion','LowerSaddle')):
            tag(ob,'Radiator')
    upper=[(-.290,.713,1.829),(-.290,.714,1.792),(-.271,.734,1.745),(-.254,.740,1.685),
           (-.234,.727,1.621),(-.195,.713,1.595)]
    lower=[(.286,.354,1.830),(.286,.356,1.794),(.275,.382,1.749),(.264,.410,1.681),(.205,.443,1.646),(.173,.462,1.636)]
    for tagname,points,r in [('Upper',upper,.018),('Lower',lower,.016)]:
        for end,neighbour in ((points[0],points[1]),(points[-1],points[-2])):
            p=Vector(end)
            d=(Vector(neighbour)-p).normalized()
            at_radiator=end==points[0]
            if at_radiator:
                # The inner sleeve continues into a bored tank socket so the
                # recovery, upper and lower connections all remain open in inspection.
                header=tank if tagname=='Upper' else lower_tank
                punch(header,p+d*.016,-d,r-.005,.039,8)
                union=turned('Coolant_'+tagname+'HoseUnion',p-d*.023,d,
                    [(0,r+.005),(.009,r+.006),(.012,r+.002),(.021,r+.002),
                     (.029,r-.001),(.029,r-.005),(0,r-.005)],'CastAluminium',8,'Radiator',bore=True)
            else:
                union=turned('Coolant_'+tagname+'HoseUnion',p-d*.023,d,[(0,r+.005),(.009,r+.006),(.012,r+.002),
                             (.021,r+.002),(.024,r-.001)],'CastAluminium',10)
            previous=set(bpy.context.scene.objects)
            hose_band('Coolant_'+tagname+'Clip',p+d*.009,d,r)
            for ob in set(bpy.context.scene.objects)-previous: tag(ob,'Radiator'+tagname+'Hose')
        tube('Coolant_'+tagname+'MouldedHose',points,r,'Rubber',10,'Radiator'+tagname+'Hose')
    tube('Coolant_ThermostatHousing',[(-.156,.703,1.569),(-.181,.707,1.583),upper[-1]],.024,'CastAluminium',14)
    tube('Coolant_PumpInlet',[(.132,.456,1.606),(.153,.453,1.628),lower[-1]],.022,'CastAluminium',14)


def build():
    materials()
    engine()
    valve_cover()
    exhaust()
    airbox()
    drive()
    radiator()
    bpy.context.view_layer.update()

