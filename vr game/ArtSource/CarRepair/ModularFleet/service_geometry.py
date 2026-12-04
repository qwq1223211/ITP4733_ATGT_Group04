"""Service-layer geometry in vehicle coordinates (lateral, forward, height), metres."""
def wheel_ring(path,name,x,d,h,side,profile,mat,segments=72):
    vs=[(side*(x+a),d+r*cos(j*2*pi/segments),h+r*sin(j*2*pi/segments)) for a,r in profile for j in range(segments)]
    fs=[]
    for i in range(len(profile)):
        for j in range(segments):
            nextrow=((i+1)%len(profile))*segments
            fs.append((i*segments+j,i*segments+(j+1)%segments,nextrow+(j+1)%segments,nextrow+j))
    ob=mesh(path,name,vs,fs,mat)
    for p in ob.data.polygons:p.use_smooth=True
    ob.data.set_sharp_from_angle(angle=.64)
    return ob

def pressed_sheet(path,name,rows,offset,material):
    """A connected grid with a return around its entire perimeter."""
    height,width=len(rows),len(rows[0])
    points=[p for row in rows for p in row]
    count=len(points)
    faces=[]
    for j in range(height-1):
        for i in range(width-1):
            k=j*width+i
            quad=(k,k+1,k+width+1,k+width)
            faces.extend((quad,tuple(count+n for n in reversed(quad))))
    rim=(list(range(width))+list(range(2*width-1,count,width))+
         list(range(count-2,count-width-1,-1))+list(range(count-2*width,0,-width)))
    for a,b in zip(rim,rim[1:]+rim[:1]):faces.append((a,b,b+count,a+count))
    return mesh(path,name,points+[tuple(v+t for v,t in zip(p,offset)) for p in points],faces,material)

def compartment(car,W,front,belt,metal,dark):
    sedan=car=='Ashford64';van=car=='CourierVan'
    firewall=.668 if sedan else .950 if van else .880
    floor=.376 if sedan else .433 if van else .353
    tunnel=surface('Footwell carpet','413e3b',0,.81)
    rear,deckheight=deck_joint(car)
    sections=[(rear,.083,max(deckheight+.012,.401)),(rear+.11,.083,max(floor+.012,.401)),(-.55,.09,max(floor+.02,.406)),
              (.08,.108,max(floor+.027,.425)),(.29,.136,max(floor+.03,.460)),
              (firewall-.17,.178,.499),(firewall,.195,.551)]
    def profile(half,crest,d,level):
        outer=W-.098
        if car=='MarlinHatch':outer-=.056*max(0,min(1,(d-.52)/.22))
        if van:outer-=.037*max(0,min(1,(d-.54)/.22))
        shoulder,inner,arch=rear_floor_edges(car,d,level,outer)
        return [(-outer,arch),(-shoulder,arch),(-inner,level),(-half-.036,level),(-half,level+.013),
                (-half*.68,crest-.012),(-half*.44,crest),(half*.44,crest),
                (half*.68,crest-.012),(half,level+.013),(half+.036,level),(inner,level),(shoulder,arch),(outer,arch)]
    # Additional transverse sections follow the tyre crown through the load area.
    import numpy as np
    ds=sorted(set([v[0] for v in sections]+[rear+(rear+.11-rear)*i/5 for i in range(1,5)]+[d for d in [rear+.11+i*.035 for i in range(1,22)] if d<-.55]))
    rows=[]
    for d in ds:
        half,crest=[float(np.interp(d,[v[0] for v in sections],[v[j] for v in sections])) for j in (1,2)]
        level=floor+(deckheight-floor)*max(0,1-(d-rear)/.11)
        rows.append([(x,d,level if d==rear and abs(x)<half+.04 else h) for x,h in profile(half,crest,d,level)])
    pressed_sheet('Cabin/Floor','Pressed floor and transmission tunnel',rows,(0,0,-.010),tunnel)
    back=rows[-1]
    crown=belt+.007 if not sedan else .931
    pressed_sheet('Engine bay/Bulkhead','Toe board and firewall',
                  [back,[(x,firewall+.022,.62+(h-floor)*.32) for x,d,h in back],
                   [(x,firewall+.028,crown-.022*abs(x)) for x,d,h in back]],
                  (0,.010,0),metal)
    # Each pocket bridges the engine side of the wheel tub to the bonnet rail.
    throat=.585 if sedan else .590 if not van else .641
    end=front-.057
    stations=[firewall+.026,firewall+.15,(firewall+front)*.5,front-.25,end]
    lower=.164
    for side in (-1,1):
        rows=[]
        for d in stations:
            t=(d-stations[0])/(end-stations[0])
            shoulder=(belt-.058-.055*t if sedan else belt-.034-.12*t)
            edge=(W-.065)-.050*t**4
            height=min(shoulder-.052,.70 if sedan else .75 if van else .65)
            rows.append([(side*x,d,h) for x,h in [(throat,lower),(throat,height-.051),
                        (throat+.014,height),(edge-.041,shoulder-.009),(edge,shoulder)]])
        pressed_sheet('Structure/Inner wing '+('L' if side<0 else 'R'),'Inner apron and upper return',rows,(side*.006,0,0),dark)
        pressed_sheet('Structure/Inner wing '+('L' if side<0 else 'R'),'Lower toe-board side return',
                      [[(side*throat,d,h) for d in (firewall-.073,stations[0])] for h in (lower,floor-.005)],(side*.006,0,0),dark)
        # The battery and filter sit on cantilevered carriers riveted to the apron.
        if side<0:
            x,d,bottom=(.438,1.152,.4655) if sedan else (.46,(.97 if van else .90)+.25,.47)
            reach,length=.116,.29
        else:
            x,d,bottom=(.397,1.37,.656) if sedan else (.40,1.28,.591)
            reach,length=.108,.285
        tray='Structure/Inner wing '+('L' if side<0 else 'R')
        inset=x-reach
        box(tray,'Accessory carrier',(side*(throat+inset)/2,d,bottom-.007),((throat-inset),length,.012),metal,.004)
        for D in (d-length*.35,d+length*.35):
            wall(tray,'Folded support gusset',[(side*inset,D,bottom-.014),(side*throat,D,bottom-.014),
                 (side*throat,D,bottom-.115)],(0,.006,0),metal)
    # Form shallow beads in the guard itself, underneath the driveline and exhaust.
    xs=[-throat]+[x for c in (-.40,-.22,0,.22,.40) for x in (c-.022,c-.012,c+.012,c+.022)]+[throat]
    rows=[]
    for d,depth in [(firewall-.073,0),(firewall+.04,.008),(end-.12,.008),(end,0)]:
        rows.append([(x,d,lower+(depth if i%4 in (2,3) and i<len(xs)-1 else 0)) for i,x in enumerate(xs)])
    pressed_sheet('Underbody/Engine splash shield','Pressed removable splash shield',rows,(0,0,-.008),dark)
    for s in (-1,1):
        for d in (firewall+.10,end-.11):
            tube('Underbody/Engine splash shield','Captive fastener',(s*(throat-.044),d,lower+.001),(s*(throat-.044),d,lower+.006),.010,metal,8)
    # Close the low sightline below the radiator and the return beneath the toe board.
    guide='Nose/Lower air guide'
    lip=belt-(.152 if sedan else .145)
    pressed_sheet(guide,'Radiator support and upper tie bar',
                  [[(x,d,h) for x in (-throat,0,throat)] for d,h in
                   ((end,lower),(end,lip-.020),(end-.015,lip),(end-.106,lip+.006))],(0,.004,-.004),dark)
    # Side baffles close the outboard ends of the radiator support above the wheel pockets.
    for side in (-1,1):
        wall(guide,'Corner baffle',[(side*throat,end-.105,lip),(side*(W-.11),end-.105,lip),
             (side*(W-.11),end,lip-.011),(side*throat,end,lip-.011)],(0,0,-.005),dark)
    # The tunnel opens towards the bell housing. Its under-cover overlaps the front
    # guard in projection and stops a steep view following the shaft to the ground.
    tunnel_pan='Underbody/Tunnel guard'
    pressed_sheet(tunnel_pan,'Under-tunnel closeout',
                  [[(x,d,h) for x,h in ((-.245,.259),(-.21,.152),(0,.146),(.21,.152),(.245,.259))]
                   for d in (-.12,.15,firewall-.12,firewall-.063)],(0,0,-.006),dark)
    for side in (-1,1):
        pressed_sheet('Structure/Lower bulkhead','Toe board return',
                      [[(side*x,firewall-.073,h) for x in (.214,throat)] for h in (lower,floor-.009)],(0,.007,0),dark)
        # Close the footwell ahead of the door opening, where the tyre turns.
        kickrear=firewall-(.165 if sedan else .20)
        outer=W-.098-(.056 if car=='MarlinHatch' else .037 if van else 0)
        kick=[[(side*outer,d,h) for d in (kickrear,firewall+.018)] for h in (floor-.005,.59,.72)]
        pressed_sheet('Cabin/Floor','Footwell kick panel',kick,(side*.005,0,0),tunnel)
        pressed_sheet(tunnel_pan,'Under-tunnel return',
                      [[(side*.245,d,h) for d in (-.12,firewall-.063)] for h in (.259,floor-.012)],(side*.006,0,0),dark)

    def passage(paths,name,a,b,radius):
        tool=tube('_passage',name,a,b,radius,dark,48)
        bpy.context.view_layer.update()
        for path in paths:
            for ob in groups[path]:
                if ob.name.startswith(('Accessory carrier','Folded support','Captive fastener')):continue
                mod=ob.modifiers.new(name,'BOOLEAN')
                mod.operation='DIFFERENCE';mod.solver='EXACT';mod.object=tool
                bpy.context.view_layer.objects.active=ob
                bpy.ops.object.modifier_apply(modifier=mod.name)
        bpy.data.objects.remove(tool,do_unlink=True);groups.pop('_passage')
    axle=specs[car][1];hub=specs[car][2]
    passage(['Structure/Inner wing L','Structure/Inner wing R'],'Axle clearance',
            (-W-.03,axle,hub),(W+.03,axle,hub),.050 if sedan else .045)
    exhaust_paths=['Underbody/Tunnel guard','Structure/Lower bulkhead']
    if sedan:
        passage(exhaust_paths,'Front exhaust relief',(-.242,.228,.217),(-.158,1.25,.304),.034)
        passage(exhaust_paths,'Rear exhaust relief',(-.271,-.20,.219),(-.239,.272,.219),.034)
    else:
        passage(exhaust_paths,'Exhaust relief',(-.30,-.23,.205),(-.30,firewall+.20,.205),.031)
        pressed_sheet('Underbody/Engine splash shield','Rear lip under exhaust passage',
                      [[(x,d,h) for x in (-.364,-.238)] for d,h in
                       ((firewall-.30,.154),(firewall-.094,.154),(firewall-.073,lower))],(0,0,-.006),dark)
    if not sedan:
        for size,h in ((.103,.452),(.083,.462),(.064,.471),(.043,.480)):
            box('Cabin/Shifter','Shift lever gaiter',(0,.221,h),(size,size*.85,.011),dark,.004)

def deck_joint(car):
    return {'Ashford64':(-1.21,.473),'MarlinHatch':(-1.17,.422),'CourierVan':(-.69,.458)}[car]

def rear_floor_edges(car,d,level,outer):
    width,axle,radius,*_=specs[car]
    wheelx=.709 if car=='Ashford64' else width+(.01 if car=='CourierVan' else 0)
    inner=min(outer-.040,wheelx-.132)
    arch=radius+max(0,(radius+.047)**2-(d+axle)**2)**.5+.013
    return inner+.016,inner,max(level,arch)

def details(car,paint,sedan_profile):
    sedan=car=='Ashford64';van=car=='CourierVan'
    W,wb,R,front,rear,belt=specs[car]
    metal=surface('Pressed steel','686e70',.58,.41);alloy=surface('Machined alloy','b0ada1',.68,.30)
    dark=surface('Graphite polymer','303337',.08,.58);rubber=surface('Seal rubber','23262a',.02,.68)
    paper=surface('Filter paper','d5ae6f',.02,.68);copper=surface('Contact brass','c19858',.6,.35)
    cloth=surface('Cabin cloth','615c51',0,.78);red=surface('Plug retainer','b7523e',.03,.44)
    glass=bpy.data.materials.get('glass_546F77') or bpy.data.materials.get('Cabin glass')
    compartment(car,W,front,belt,metal,dark)
    cargo='Tail/Load floor'
    joint,deck=deck_joint(car);tail=rear+.038
    rows=[]
    for i in range(45):
        D=tail+(joint-tail)*i/44
        outer=W-.098
        shoulder,inner,arch=rear_floor_edges(car,D,deck,outer)
        rows.append([(x,D,h) for x,h in ((-outer,arch),(-shoulder,arch),(-inner,deck),(inner,deck),(shoulder,arch),(outer,arch))])
    pressed_sheet(cargo,'Formed luggage floor and wheel covers',rows,(0,0,-.013),dark)
    for i in range(-5,6):
        box(cargo,'Stamped floor rib',(i*.10,(tail+joint)/2,deck+.005),(.032,joint-tail-.10,.012),metal if van else dark)
    for side in [-1,1]:
        S='L' if side<0 else 'R'
        for ahead in [True,False]:
            d=wb if ahead else -wb
            root='Running gear/Wheel '+('F' if ahead else 'R')+S
            x=.709 if sedan else W+(.01 if van else 0)
            pivots[root]=(side*x,d,R)
            if not sedan:
                # Closed sidewalls meet both rim beads. Shallow grooves are cut into the profile.
                tyre=surface('Road tyre rubber','272928',.01,.83)
                prof=[(-.066,.628*R),(-.092,.655*R),(-.105,.752*R),(-.109,.818*R),(-.103,.886*R),(-.092,.949*R),(-.077,.982*R),(-.061,.997*R)]
                for a in (-.040,-.014,.014,.040):
                    prof.extend([(a-.0025,R),(a-.0015,R-.0025),(a+.0015,R-.0025),(a+.0025,R)])
                prof +=[(.061,.997*R),(.077,.982*R),(.092,.949*R),(.103,.886*R),(.109,.818*R),(.105,.752*R),(.092,.655*R),(.066,.628*R)]
                wheel_ring(root+'/Tyre','Moulded radial tyre',x,d,R,side,prof,tyre,96)
                steel=bpy.data.materials['steel_BBC3BC']
                wheel_ring(root+'/Rim','Rim barrel',x,d,R,side,[(-.084,R*.645),(-.072,R*.648),(-.064,R*.618),(-.025,R*.593),(.053,R*.594),(.093,R*.619),(.093,R*.603),(.054,R*.575),(-.035,R*.575),(-.075,R*.607)],steel)
                wheel_ring(root+'/Rim','Spoke mounting bell',x,d,R,side,[(.066,.032),(.078,.031),(.108,.038),(.108,.072),(.101,.089),(.091,.097),(.084,.087),(.067,.066)],steel)
                wheel_ring(root+'/Centre cap','Domed centre cap',x,d,R,side,[(.106,.032),(.109,.040),(.114,.041),(.121,.035),(.126,.022),(.129,.003),(.121,.003),(.117,.024),(.109,.029)],steel)
                for j in range(8):
                    a=j*2*pi/8
                    def spoke_section(r,dx,angle,half):
                        return [(side*(x+dx+t),d+r*cos(a+angle+u),R+r*sin(a+angle+u)) for t,u in [(0,-half),(0,half),(-.014,half),(-.014,-half)]]
                    loft(root+'/Rim','Forged spoke',[spoke_section(.090,.097,0,.135),spoke_section(.124,.097,.025,.11),spoke_section(R*.61,.097,.058,.097)],steel,.003)
                for j in range(5):
                    ang=j*2*pi/5
                    D=d+.064*cos(ang);H=R+.064*sin(ang)
                    tube(root+'/Fasteners','Lug nut',(side*(x+.106),D,H),(side*(x+.124),D,H),.010,alloy,6)
            mount='Underbody/Corner '+('F' if ahead else 'R')+S
            pitch=.114 if sedan else .064
            disc=.165 if van else .143
            wheel_ring(mount+'/Bearing','Bearing races',x,d,R,side,[(-.112,.045),(-.112,.071),(-.106,.077),(-.073,.077),(-.071,.071),(-.064,.071),(-.064,.045)],metal,48)
            wheel_ring(mount+'/Brake disc','Rotor and bell',x,d,R,side,[(-.061,.047),(-.061,.085),(-.069,.092),(-.069,disc-.002),(-.067,disc),(-.055,disc),(-.053,disc-.002),(-.053,.090),(-.046,.081),(-.046,.047)],alloy)
            wheel_ring(mount+'/Hub flange','Hub and wheel mounting face',x,d,R,side,[(-.047,.032),(-.047,.050),(.036,.050),(.043,pitch+.012),(.054,pitch+.014),(.058,pitch+.010),(.058,.047),(.063,.041),(.063,.032)],metal,48)
            jaw=mount+'/Caliper'
            for a in (-.088,-.034):
                box(jaw,'Pad carrier',(side*(x+a),d+disc-.029,R+.031),(.019,.046,.099),dark,.008)
            box(jaw,'Caliper bridge',(side*(x-.06),d+disc+.003,R+.034),(.083,.031,.099),metal,.012)
            for dz in (-.014,.065):
                tube(jaw,'Slider pin',(side*(x-.103),d+disc-.019,R+dz),(side*(x-.025),d+disc-.019,R+dz),.009,metal,12)
            for j in range(5):
                a=j*2*pi/5
                tube(mount+'/Hub flange','Lug stud',(side*(x+.054),d+pitch*cos(a),R+pitch*sin(a)),(side*(x+.104),d+pitch*cos(a),R+pitch*sin(a)),.0065,alloy,10)
            # Bore the same bolt circle through the wheel's mounting face and spokes.
            cutters=[]
            for j in range(5):
                a=j*2*pi/5;D=d+pitch*cos(a);H=R+pitch*sin(a)
                cutters.append(tube('_tool','Bolt hole',(side*(x-.09),D,H),(side*(x+.122),D,H),.008,metal,16))
            bpy.ops.object.select_all(action='DESELECT')
            for c in cutters:c.select_set(True)
            bpy.context.view_layer.objects.active=cutters[0];bpy.ops.object.join();c=bpy.context.object
            for part in groups[root+'/Rim']:
                if part.name.startswith(('Pressed spoke','Steel rim','Spoke mounting bell')):
                    cut=part.modifiers.new('Mounting bores','BOOLEAN');cut.operation='DIFFERENCE';cut.solver='EXACT';cut.object=c
                    bpy.context.view_layer.objects.active=part;bpy.ops.object.modifier_apply(modifier=cut.name)
            bpy.data.objects.remove(c,do_unlink=True);groups.pop('_tool')
            tube(mount+'/Suspension','Lower control arm',(side*.36,d+.13,R-.09),(side*(x-.12),d,R-.047),.024,dark)
            tube(mount+'/Suspension','Damper',(side*(x-.17),d,R+.06),(side*(x-.23),d+.025,R+.26),.024,metal)
            if not sedan:
                arc=[(d+(R+.047)*cos(a*pi/24),R+(R+.047)*sin(a*pi/24)) for a in range(25)]
                rings=[[(side*(W-.21),D,H),(side*(W-.057),D,H),(side*(W-.057),D,H+.014),(side*(W-.21),D,H+.014)] for D,H in arc]
                loft('Structure/Wheel tubs','Inner arch',rings,dark)
                # The rear wall of the tub separates the tyre cavity from the load floor.
                shape=[(side*(W-.213),D,H) for D,H in arc]
                wall('Structure/Wheel tubs','Arch back',shape,(-side*.010,0,0),dark)
        for name,a,b in ([('Front door ', -.198,.699),('Rear door ',-1.111,-.206)] if sedan else [('Front door ',-.28 if van else -.50,.790 if van else .69)]):
            door='Sides/'+name+S
            pivots[door]=(side*(W+.014),b-.012,belt-.12)
            lo=.43 if van else .37
            if van:
                q=[(side*(W-.013),a+.007,lo),(side*(W-.013),b-.008,lo),(side*(W-.018),b-.016,belt-.009),(side*(W-.018),a+.007,belt-.009)]
                wall(door+'/Skin and frame','Cab outer panel',q,(-side*.026,0,0),paint)
            if not sedan:
                box(door+'/Trim board','Interior door card',(side*(W-.096),(a+b)/2,(belt+lo)/2),(.028,b-a-.07,belt-lo-.06),cloth,.025)
                box(door+'/Trim board','Interior pull',(side*(W-.122),(a+b)/2+.06,belt-.14),(.052,.23,.032),dark)
            for D in (a+.10,b-.15):
                tube(door+'/Window guides','Guide channel',(side*(W-.057),D,lo+.043),(side*(W-.052),D+.018,belt-.025),.011,metal,8)
            # A stamped perimeter leaves a service opening behind the removable trim card.
            mid=(a+b)/2;px=side*(W-.070)
            for D in (a+.060,b-.073):
                box(door+'/Skin and frame','Inner return',(px,D,(lo+belt)/2),(.013,.065,belt-lo-.056),metal,.005)
            for H in (lo+.060,belt-.057):
                box(door+'/Skin and frame','Service opening flange',(px,mid,H),(.013,b-a-.19,.056),metal,.006)
            box(door+'/Trim board','Padded armrest',(side*(W-.126),mid+.046,lo+(belt-lo)*.57),(.059,(b-a)*.40,.056),cloth,.015)
            box(door+'/Trim board','Latch bezel',(side*(W-.119),mid+.19,belt-.121),(.026,.112,.047),dark,.012)
            box(door+'/Trim board','Latch lever',(side*(W-.136),mid+.19,belt-.116),(.011,.074,.014),alloy,.004)
            for H in (lo+.10,belt-.13):
                box(door+'/Skin and frame','Folded hinge leaf',(side*(W-.04),b-.035,H),(.039,.056,.044),metal,.003)
            tube('Structure/Door frames','Sill flange',(side*(W-.09),a,lo-.022),(side*(W-.09),b,lo-.022),.017,metal)
        if not sedan:
            tube('Underbody/Frame','Box rail',(side*.47,rear+.18,.245),(side*.47,front-.21,.245),.054,dark,4)
    deck='Tail/Boot lid' if sedan else 'Tail/Liftgate'
    if sedan:
        pivots[deck]=(0,-1.38,.927)
        pivots['Nose/Bonnet']=(0,.707,.969)
        pivots['Nose/Replacement bonnet']=pivots['Nose/Bonnet']
    else:
        vanroof=1.96 if van else 1.46;fw=.97 if van else .90
        rearhood=fw+.052;tip=front-.029
        pivots['Nose/Bonnet']=(0,rearhood,belt+.004)
        box('Nose/Front carrier','Headlamp carrier',(0,front-.058,belt-.235),(2*W-.145,.082,.178),paint,.034)
        # Frame a recessed air intake with separately formed side cheeks and lower lip.
        upper=belt-.303;lower=.503;opening=.43 if van else .38
        if upper>lower+.015:
            for side in (-1,1):
                a=side*opening;b=side*(W-.09)
                wall('Nose/Front carrier','Valance cheek',[(a,front-.044,lower),(b,front-.073,lower),(b,front-.060,upper),(a,front-.036,upper)],(0,-.025,0),paint)
            box('Nose/Front carrier','Lower intake rim',(0,front-.053,lower+.009),(opening*2,.043,.021),paint)
            for j in range(3):
                z=lower+.026+(upper-lower-.044)*j/2
                box('Nose/Front carrier','Intake louvre',(0,front-.066,z),(opening*2-.024,.030,.010),dark,.003)
        wall('Structure/Body frame','Scuttle lip',[(-W+.10,fw-.015,belt-.006),(W-.10,fw-.015,belt-.006),(W-.108,rearhood-.009,belt-.007),(-W+.108,rearhood-.009,belt-.007)],(0,0,-.017),paint)
        box('Engine bay/Engine','Engine block',(.02,fw+.37,.516),(.43,.45,.24),metal,.034)
        box('Engine bay/Valve cover','Rocker cover',(.02,fw+.37,.668),(.32,.41,.068),dark,.024)
        for i in range(5):box('Engine bay/Valve cover','Raised rib',(-.094+i*.056,fw+.37,.708),(.010,.32,.015),alloy,.003)
        box('Engine bay/Battery','Battery',(-.46,fw+.25,.57),(.215,.28,.20),dark)
        box('Engine bay/Radiator','Radiator',(0,front-.17,.55),(1.06,.050,.255),dark)
        for j in range(14):box('Engine bay/Radiator','Core fin',(0,front-.137,.439+j*.017),(.99,.008,.005),metal,.001)
        tube('Underbody/Exhaust','Exhaust pipe',(-.30,rear+.09,.205),(-.30,fw+.29,.205),.024,metal)
        box('Underbody/Exhaust','Silencer',(-.30,-.78,.21),(.16,.43,.09),alloy,.027)
        for d in (-wb,wb):tube('Underbody/Driveline','Axle',(-W+.16,d,R),(W-.16,d,R),.037,dark)
        if van:
            for s in [-1,1]:
                root='Tail/Barn door '+('L' if s<0 else 'R')
                pivots[root]=(s*.752,rear+.017,1.03)
                def pt(u,h):
                    t=(h-.55)/(1.89-.55)
                    return (s*(.012+u*(.743-.095*t)),rear-.010+.16*t,h)
                def patch(path,u,v,h,k,mat):
                    wall(root+'/'+path,'Pressed panel',[pt(u,h),pt(v,h),pt(v,k),pt(u,k)],(0,.018,0),mat)
                patch('Frame',0,1,.55,1.20,paint);patch('Frame',0,1,1.78,1.89,paint)
                patch('Frame',0,.085,1.20,1.78,paint);patch('Frame',.91,1,1.20,1.78,paint)
                patch('Glass',.087,.908,1.202,1.778,glass)
                wall(root+'/Trim board','Inside lining',[(x,d+.032,h) for x,d,h in (pt(.08,.62),pt(.92,.62),pt(.92,1.09),pt(.08,1.09))],(0,.012,0),cloth)
                tube('Structure/Door frames','Rear jamb',(s*.755,rear+.017,.548),(s*.663,-2.15,1.89),.027,paint)
                box(root+'/Frame','Rear door handle',(s*.09,rear+.019,1.025),(.105,.028,.026),dark)
                stripe=bpy.data.materials['blue_315965'];line=bpy.data.materials['stripe_CA6336']
                for path,a,b in [('Structure/Body frame',rear+.19,-.287),('Sides/Front door '+('L' if s<0 else 'R')+'/Skin and frame',-.264,.778),('Nose/Wing '+('L' if s<0 else 'R'),.801,front-.29)]:
                    for H,width,mat in [(.839,.053,stripe),(.879,.011,line)]:
                        skin=W-.012 if path.startswith('Sides') else W+.014
                        box(path,'Coach stripe',(s*(skin+.003),(a+b)/2,H),(.006,b-a,width),mat,.002)
            box('Tail/Rear sill','Loading threshold',(0,rear+.042,.489),(1.52,.13,.095),paint,.025)
        else:
            pivots[deck]=(0,-1.33,1.41)
            q=[(-.68,rear-.005,.53),(.68,rear-.005,.53),(.685,-1.644,.895),(-.685,-1.644,.895)]
            wall(deck+'/Frame','Liftgate outer',q,(0,.031,0),paint)
            box(deck+'/Trim board','Gate liner',(0,-1.70,.75),(1.23,.030,.18),dark,.020)
            for s in [-1,1]:
                tube(deck+'/Frame','Window reveal',(s*.684,-1.64,.90),(s*.633,-1.33,1.383),.022,paint)
            box('Cabin/Rear bench','Rear cushion',(0,-.94,.498),(1.17,.40,.13),cloth,.05)
            box('Cabin/Rear bench','Folding back',(0,-1.12,.68),(1.17,.11,.33),cloth,.04)
            box('Tail/Rear sill','Latch sill',(0,rear+.045,.492),(1.41,.10,.081),paint,.023)
        if not van:
            # Instrument panel built around the socket. The fixed loom is outside the switch assembly.
            panel='Cabin/Dashboard';z=.816;d=.519;x=.137
            for name,px,pz,w,h in [('Left dash',-.325,z,.78,.17),('Glove box',.454,z,.48,.17),('Socket brow',x,z+.064,.145,.043),('Socket sill',x,z-.064,.145,.043)]:
                box(panel,name,(px,d+.069,pz),(w,.135,h),dark,.011)
            box(panel+'/Fan switch/Housing','Switch body',(x,d+.040,z),(.129,.082,.077),dark)
            tube(panel+'/Fan switch/Knob','Speed selector',(x,d-.034,z),(x,d+.002,z),.035,metal)
            box(panel+'/Loom plug','Keyed plug',(x,d+.104,z),(.073,.037,.053),red)
            for i in range(3):
                tube(panel+'/Loom plug','Terminal',(x-.02+i*.02,d+.082,z),(x-.02+i*.02,d+.093,z),.003,copper,8)
                tube(panel+'/Harness','Wire',(x-.02+i*.02,d+.122,z),(x+.02+i*.02,d+.215,z-.026),.004,rubber,8)
        else:box('Cabin/Dashboard','Lower dashboard',(0,.67,.82),(1.55,.31,.21),dark,.04)
    # Open-topped filter tray with a separate pleated media cartridge and lid.
    ax,ad,ah=(.397,1.37,.665) if sedan else (.40,1.28,.60)
    root='Engine bay/Airbox';w,l=.234,.306
    box(root+'/Lower tray','Base',(ax,ad,ah),(w,l,.018),dark)
    for s in (-1,1):
        box(root+'/Lower tray','Side wall',(ax+s*(w/2-.006),ad,ah+.040),(.012,l,.080),dark,.003)
        box(root+'/Lower tray','End wall',(ax,ad+s*(l/2-.006),ah+.040),(w-.024,.012,.080),dark,.003)
    box(root+'/Cartridge','Gasket',(ax,ad,ah+.036),(w-.030,l-.032,.014),rubber)
    for s in (-1,1):
        box(root+'/Cartridge','Filter seal rail',(ax+s*(w/2-.021),ad,ah+.060),(.008,l-.036,.033),rubber,.003)
    for i in range(20):
        y=ad-l/2+.021+i*(l-.041)/19
        loft(root+'/Cartridge','Folded media', [[(X,y-.006,ah+.044),(X,y,ah+.071),(X,y+.006,ah+.044)] for X in (ax-w/2+.020,ax+w/2-.020)],paper)
    box(root+'/Lid','Cover',(ax,ad,ah+.090),(w+.006,l+.006,.018),dark,.008)
    for i in range(4):box(root+'/Lid','Pressing rib',(ax-.073+i*.048,ad,ah+.104),(.009,l-.055,.012),metal,.003)
    for s in [-1,1]:
        box(root+'/Clips','Clip',(ax+s*(w/2+.008),ad,ah+.074),(.012,.034,.036),alloy,.003)
    # A removable transmission below the firewall and pin-supported bonnet.
    engine_face=.990 if sedan else fw+.145
    shift=engine_face-.779
    box('Underbody/Gearbox','Gear case',(0,.56+shift,.357),(.249,.36,.132),metal,.045)
    tube('Underbody/Gearbox','Bell housing',(0,.738+shift,.357),(0,engine_face,.357),.135,metal,40)
    tube('Underbody/Gearbox','Tail housing',(0,.29+shift,.357),(0,.389+shift,.357),.061,metal,28)
    if sedan:
        tube('Underbody/Driveline','Propeller shaft',(0,-1.228,.326),(0,.29+shift,.357),.026,metal)
    for i in range(4):
        box('Underbody/Gearbox','Cast stiffening rib',(0,.438+i*.067+shift,.358),(.256,.013,.125),alloy,.007)
    if not sedan:
        for s in (-1,1):
            tube('Engine bay/Battery','Battery post',(-.46+s*.060,fw+.32,.666),(-.46+s*.060,fw+.32,.691),.012,alloy,16)
        box('Engine bay/Battery','Terminal shield',(-.52,fw+.32,.695),(.055,.059,.021),red)
    if car=='MarlinHatch':
        dash='Cabin/Dashboard/Fan switch'
        box(dash+'/Knob','Index mark',(.137,.519-.036,.835),(.006,.008,.018),paper,.002)
        for s in (-1,1):
            box(dash+'/Housing','Release latch',(.137+s*.067,.553,.815),(.009,.047,.021),copper,.003)
    P=pivots['Nose/Bonnet']
    for s in [-1,1]:
        tube('Engine bay/Hinge mounts','Hinge pin',(s*.45-.030,P[1],P[2]),(s*.45+.030,P[1],P[2]),.013,alloy)
        box('Engine bay/Hinge mounts','Hinge saddle',(s*.45,P[1]-.014,P[2]-.027),(.065,.042,.044),metal)
    build_bonnet(car,sedan_profile,False,'Nose/Bonnet',paint,metal,alloy)
    if sedan:
        build_bonnet(car,sedan_profile,True,'Nose/Replacement bonnet',paint,metal,alloy)
