"""Ashford 64 exterior pressings, removable panels and running gear, in metres.

The parent authoring script supplies mesh(). Coordinates are lateral, up and forward.
"""
from math import sin, cos, pi, sqrt, hypot


def smooth_interval(lo, hi, value):
    t = min(1, max(0, (value-lo)/(hi-lo)))
    return t*t*(3-2*t)


def refine_ashford_nose(x, y, z, fitted_z, longitudinal_panel=False):
    leading = smooth_interval(1.48, 2.01, z)
    if longitudinal_panel:
        # A shared longitudinal fall keeps the two sides of the bonnet shut
        # line parallel. The crown across the car is already in the pressing.
        drop = .054*smooth_interval(.855, 2.01, z)
    else:
        # Retain the approved face tooling and the positions of its fittings.
        along = smooth_interval(.855, 1.60, z)
        face = smooth_interval(.855, 1.38, z)*smooth_interval(.40, .81, abs(x))
        drop = (.024*along + .068*face)*(1-leading) + .054*leading
    # Leave the wheel, inner tub and complete rolled wheel lip on their axle datum.
    lower_limit=.705-.127*leading
    # Spread the shoulder displacement over enough sheet height to preserve
    # the order of the press lines from the wheel lip up to the bonnet.
    blend_height=.162-.056*leading
    height = y-drop*smooth_interval(lower_limit,lower_limit+blend_height,y)
    # Stand the face of the lamp bank upright under the bonnet's rolled hem.
    square = .057*smooth_interval(1.71, 2.04, z)*smooth_interval(.545, .653, y)
    square *= 1-smooth_interval(.60, .86, y)
    return x, height, fitted_z-square


def fascia_setback(x):
    # Plan-view sweep, shared by the fascia, lenses and the free ends of the wings.
    stations = [(0,0),(.65,.006),(.764,.024),(.813,.077),(.854,.157)]
    u = abs(x)
    for (a,za),(b,zb) in zip(stations, stations[1:]):
        if u <= b:
            return za+(zb-za)*(u-a)/(b-a)
    return stations[-1][1]


def front_sheet(point):
    x,y,z = point
    return x,y,z-fascia_setback(x)*smooth_interval(1.72,2.04,z)


def build_exterior():
    def loft(name, rows, material, closed=False, smooth=False, bevel=0):
        size = len(rows[0])
        verts = [point for row in rows for point in row]
        faces = []
        for i in range(len(rows) - 1):
            for j in range(size if closed else size - 1):
                k = (j + 1) % size
                faces.append((i*size+j, i*size+k, (i+1)*size+k, (i+1)*size+j))
        if closed:
            faces.extend([tuple(reversed(range(size))), tuple(range(len(verts)-size, len(verts)))])
        return mesh(name, verts, faces, material, smooth, bevel)

    def plate(name, rows, delta, material, smooth=False):
        n, m = len(rows), len(rows[0])
        top = [p for row in rows for p in row]
        lower = [tuple(a+b for a,b in zip(p,delta)) for p in top]
        faces = []
        for i in range(n-1):
            for j in range(m-1):
                a=i*m+j
                face=(a,a+1,a+m+1,a+m)
                faces.extend([face, tuple(len(top)+v for v in reversed(face))])
        border = list(range(m)) + [i*m+m-1 for i in range(1,n)] + list(range(n*m-2,(n-1)*m-1,-1)) + [i*m for i in range(n-2,0,-1)]
        for i,a in enumerate(border):
            b=border[(i+1)%len(border)]
            faces.append((b,a,a+len(top),b+len(top)))
        return mesh(name, top+lower, faces, material, smooth, 0)

    def rail(name, points, radius, material, count=8):
        # Parallel cross sections with a frame taken perpendicular to the path.
        from mathutils import Vector
        rows=[]
        for i,p in enumerate(points):
            v=Vector(p)
            tangent=(Vector(points[min(i+1,len(points)-1)])-Vector(points[max(0,i-1)])).normalized()
            axis=Vector((1,0,0)) if abs(tangent.x)<.85 else Vector((0,1,0))
            u=tangent.cross(axis).normalized()
            w=tangent.cross(u).normalized()
            rows.append([tuple(v+radius*(u*cos(2*pi*j/count)+w*sin(2*pi*j/count))) for j in range(count)])
        return loft(name,rows,material,True,True)

    def interp(t, curve):
        for (a, x), (b, y) in zip(curve,curve[1:]):
            if t <= b:
                return x+(y-x)*max(0,(t-a)/(b-a))
        return curve[-1][1]

    def belt(z):
        return interp(z,[(-2.258,.975),(-1.81,1.005),(-1.47,.982),(-1.36,.975),(.80,.975),(1.07,.963),(1.63,.921),(2.047,.867)])

    def bottom(z):
        d = abs(abs(z)-1.34)
        baseline=interp(z,[(-2.258,.425),(-1.77,.345),(-1.68,.321),(1.68,.321),(1.83,.359),(2.047,.420)])
        return max(baseline,.315+sqrt(max(0,.359**2-d*d)))

    def skin_x(y,z):
        # The belt facet, crown and inward roll below the rubbing strip.
        width=interp(y,[(.27,.773),(.34,.793),(.43,.827),(.57,.853),(.74,.862),(.85,.858),(.92,.850),(1.02,.823)])
        end=interp(z,[(-2.258,-.034),(-2.10,-.004),(-1.90,0),(1.82,0),(2.047,-.030)])
        return width+end

    def hood_width(z):
        return interp(z,[(.835,.697),(1.15,.715),(1.76,.727),(2.041,.717)])
    def deck_width(z):
        return interp(z,[(-2.251,.726),(-2.12,.737),(-1.805,.702)])

    def top_surface(z, edge, width):
        rows=[]
        for t in [-1,-.965,-.79,-.65,0,.65,.79,.965,1]:
            crown=interp(abs(t),[(0,.019),(.65,.018),(.79,.015),(.965,.007),(1,0)])
            rows.append(front_sheet((width*t,edge+crown,z)))
        return rows

    for side,sign in [('L',-1),('R',1)]:
        # Neighboring panels share the styled section and mounting seam.
        segments=[
             ('Body_RearQuarter'+side,(-2.258,-2.258),(-1.257,-1.409)),
             ('DoorR'+side+'_OuterSkin',(-1.248,-1.400),(-.326,-.326)),
             ('DoorF'+side+'_OuterSkin',(-.315,-.315),(.777,.787)),
             ('Body_FrontFender'+side,(.786,.796),(2.047,2.047))]
        for name, start, end in segments:
            rows=[]
            breaks=set(i/36 for i in range(37))
            # Insert exact arch stations on both long fenders, avoiding polygonal lips.
            for axle in [-1.34,1.34]:
                for j in range(41):
                    ztarget=axle+.359*cos(pi*j/40)
                    t=(ztarget-start[0])/(end[0]-start[0])
                    if 0<t<1 and all(abs(t-u)>1e-5 for u in breaks): breaks.add(t)
            for t in sorted(breaks):
                zlow=start[0]+t*(end[0]-start[0])
                zhigh=start[1]+t*(end[1]-start[1])
                yl=bottom(zlow)
                yh=belt(zhigh)
                row=[]
                for h in [0,.05,.24,.46,.66,.78,.925,1]:
                    y=yl+(yh-yl)*h
                    z=zlow+(zhigh-zlow)*h
                    row.append(front_sheet((sign*skin_x(y,z),y,z)))
                rows.append(row)
            plate(name,rows,(-sign*.021,0,0),'clay',True)

        # The fender top meets the side of its removable panel; the cowl flares to the A post.
        for name,zs,width_func in [
            ('Body_FrontFenderCrown'+side,[.797,.834,.93,1.07,1.34,1.64,1.86,2.047],hood_width),
            ('Body_RearQuarterCrown'+side,[-2.258,-2.12,-1.95,-1.805,-1.71,-1.49,-1.409],deck_width)]:
            rows=[]
            for z in zs:
                y=belt(z)
                outer=skin_x(y,z)
                inner=width_func(z)+.005
                if z<-.0 and z> -1.805:
                    inner=interp(z,[(-1.805,.707),(-1.7,.712),(-1.47,.803),(-1.409,.815)])
                rows.append([front_sheet(point) for point in ((sign*outer,y,z),
                            (sign*(outer-.014),y+.008,z),(sign*((inner+outer)/2),y+.014,z),(sign*inner,y+.014,z))])
            plate(name,rows,(0,-.021,0),'clay',True)

        for axle,station in [('F',1.34),('R',-1.34)]:
            rows=[]
            for i in range(49):
                angle=pi*i/48
                row=[]
                for radius,outward in [(.357,-.021),(.357,.003),(.361,.010),(.372,.009),(.385,0)]:
                    y=.315+radius*sin(angle)
                    z=station+radius*cos(angle)
                    row.append((sign*(skin_x(y,z)+outward),y,z))
                rows.append(row)
            # Split the rear wheel lip at the door shut line; its forward arc travels with the door.
            if axle=='R':
                # Solve the intersection between the rear door trailing hem and the wheel arch.
                cut=next(i for i,row in enumerate(rows) if row[1][2]<=-1.252)
                plate('DoorR'+side+'_ArchReturn',rows[:cut+1],(-sign*.008,-.001,0),'clay',True)
                plate('Body_RearArch'+side,rows[cut:],(-sign*.008,-.001,0),'clay',True)
            else:
                plate('Body_FrontArch'+side,rows,(-sign*.008,-.001,0),'clay',True)

            # The wheel house covers the tire from inside the skin and ends at its two feet.
            rows=[]
            for j in range(39):
                a=pi*j/38
                rows.append([(sign*x,.31+r*sin(a),station+r*cos(a)) for x,r in [(.605,.364),(.649,.381),(.752,.387),(.813,.376),(.843,.359)]])
            plate('Underbody_'+axle+side+'_Wheelhouse',rows,(0,.009,0),'inside',True)
            # Inner splash shield closes the line of sight above the tire.
            shield=[]
            for j in range(39):
                a=pi*j/38
                z=station+.363*cos(a)
                shield.append([(sign*.609,.303,z),(sign*.607,.312+.362*sin(a),z)])
            plate('Underbody_'+axle+side+'_SplashShield',shield,(-sign*.008,0,0),'inside')

        # Outer rocker folds inward from the door hem. Its lower lap is pressed
        # vertically against the floor flange; the terminal sections roll into the arch feet.
        rocker=[]
        for z,tip in [(-.992,1),(-.974,.64),(-.92,.20),(-.83,0),(-.45,0),
                      (0,0),(.45,0),(.83,0),(.92,.20),(.974,.64),(.992,1)]:
            seam=.205+.013*tip
            upper=.328+.043*tip
            section=[(.762,upper+.006),(.782,upper+.005),(.792,upper+.001),
                     (.796,.319+.034*tip),(.808,.302+.022*tip),
                     (.812,.278+.015*tip),(.805,.256+.012*tip),
                     (.790,.238+.011*tip),(.762,.228+.012*tip),
                     (.751,.224+.012*tip),(.751,seam),(.746,seam),
                     (.746,.225+.012*tip),(.756,.232+.012*tip),(.756,upper-.008)]
            rocker.append([(sign*(x-.007*tip),y,z) for x,y in section])
        loft('Body_OuterRocker'+side,rocker,'clay',True,True)

        # The bumper side returns themselves carry the moulding beyond each wheel.
        for label,za,zb in [('DoorR',-.998,-.332),('DoorF',-.307,.772),('Body_FrontFender',.807,1.011)]:
            rows=[]
            for z in [za,(za+zb)/2,zb]:
                y=.551
                rows.append([(sign*(skin_x(y+dy,z)+dx),y+dy,z) for dx,dy in [(0,-.015),(.009,-.014),(.013,-.009),(.013,.010),(.003,.014)]])
            plate(label+side+'_RubStrip',rows,(-sign*.008,0,0),'trim',True)
        for door, low_back, low_front, high_back, high_front in [('F',-.299,.753,-.299,.208),('R',-1.36,-.345,-1.153,-.345)]:
            nm='Door'+door+side+'_'
            def glass_corner(z,top):
                return (sign*(.682 if top else .805), 1.435 if top else .985,z)
            # Glass has a very shallow convex section; the corner radius comes from its seals.
            rows=[]
            for t in [0,.25,.55,.82,1]:
                y=.985+.450*t
                rear=low_back+(high_back-low_back)*t
                front=low_front+(high_front-low_front)*t
                rows.append([(sign*(.805-.123*t+.006*sin(pi*u)*sin(pi*t)),y,rear+(front-rear)*u) for u in [0,.25,.5,.75,1]])
            plate(nm+'SideGlass',rows,(-sign*.004,0,0),'glass',True)
            for edge,pts in [('GlassRunFront',[rows[0][-1],rows[-1][-1]]),('GlassRunRear',[rows[0][0],rows[-1][0]]),('GlassRunTop',[rows[-1][0],rows[-1][-1]]),('BeltSeal',[rows[0][0],rows[0][-1]])]:
                rail(nm+edge,pts,.009,'trim')
            rows=[]
            for z in [low_back,(low_back+low_front)/2,low_front]:
                rows.append([(sign*.806,.983,z),(sign*.817,.987,z),(sign*.833,.980,z),(sign*.837,.972,z)])
            plate(nm+'UpperHem',rows,(0,-.007,0),'clay',True)
            # Recessed finger pocket and the bar standing clear of it.
            handle_z=-.215 if door=='F' else -1.278
            for part,half,lo,hi,offset,material in [('FingerPocket',.075,.872,.907,.003,'trim'),('Pull',.064,.896,.911,.012,'rim')]:
                rows=[]
                for z,scale in [(handle_z-half,.58),(handle_z-half+.008,1),(handle_z+half-.008,1),(handle_z+half,.58)]:
                    mid=(lo+hi)/2
                    rows.append([(sign*(skin_x(y,z)+offset+d),y,z) for y,d in [(mid+(lo-mid)*scale,0),(mid+(lo-mid)*scale,.006),(mid+(hi-mid)*scale,.006),(mid+(hi-mid)*scale,0)]])
                loft(nm+part,rows,material,True)
            hinge_z=.752 if door=='F' else -.347
            for j,y in enumerate([.505,.795]):
                rail(nm+'HingePin'+str(j+1),[(sign*.798,y-.021,hinge_z),(sign*.798,y+.021,hinge_z)],.010,'structure',12)
            rail(nm+'LatchPin',[(sign*.780,.802,handle_z-.05),(sign*.804,.802,handle_z-.05)],.009,'structure',12)
        # Mirror feet and housings use tapered sections and a rear-facing glass insert.
        rail('DoorF'+side+'_MirrorStem',[(sign*.812,1.010,.685),(sign*.866,1.034,.677),(sign*.905,1.049,.665)],.019,'trim')
        rows=[]
        for x,h,forward in [(.862,.038,.685),(.880,.051,.687),(.979,.047,.675),(.996,.039,.667)]:
            rows.append([(sign*x,1.069+y,forward+z) for y,z in [(-h,-.046),(h*.76,-.046),(h,-.035),(h,.022),(h*.57,.046),(-h*.50,.047),(-h,.031)]])
        loft('DoorF'+side+'_MirrorHousing',rows,'trim',True,True)
        plate('DoorF'+side+'_MirrorGlass',[[(sign*x,y,.630+(x-.875)*-.08) for x in [.878,.943,.979]] for y in [1.035,1.099]],(0,0,.003),'rim')

    # Hood hems and deck return lips turn down in section at their free edges.
    hood_stations=[.841,.853,.88,1.05,1.37,1.63,1.85,2.01,2.037]
    hood_rows=[top_surface(z,belt(z)+.014,hood_width(z)) for z in hood_stations]
    HOOD_ANCHORS['HoodLift']=hood_rows[-1][len(hood_rows[-1])//2]
    plate('Hood_OuterPressing',hood_rows,(0,-.022,0),'clay',True)
    deck_stations=[-2.251,-2.235,-2.18,-2.05,-1.91,-1.813]
    deck_rows=[top_surface(z,belt(z)+.014,deck_width(z)) for z in deck_stations]
    plate('Deck_OuterPressing',deck_rows,(0,-.025,0),'clay',True)
    for side,sgn in [('L',-1),('R',1)]:
        for panel,z,r in [('Hood',.869,.566),('Deck',-1.84,.556)]:
            if panel=='Hood':
                HOOD_ANCHORS['HoodHinge']=(0,belt(z)-.032,z)
            rail(panel+'_HingeAxis'+side,[(sgn*(r-.028),belt(z)-.032,z),(sgn*(r+.028),belt(z)-.032,z)],.012,'structure',12)
        for label,zs in [('Hood',[(.565,.925),(.550,1.08),(.248,1.77),(.165,1.944)]),('Deck',[(.55,-1.86),(.434,-1.93),(.25,-2.117),(.175,-2.175)])]:
            rows=[]
            for x,z in zs:
                y=belt(z)+.011
                rows.append([(sgn*(x+dx),y+dy,z) for dx,dy in [(-.03,0),(-.022,-.02),(.022,-.02),(.03,0)]])
            plate(label+'_InnerRib'+side,rows,(0,-.005,0),'clay')
    rail('Hood_LatchStriker',[(-.031,.844,1.979),(-.027,.822,1.979),(.027,.822,1.979),(.031,.844,1.979)],.006,'structure')
    rail('Deck_LatchStriker',[(-.027,.963,-2.193),(-.024,.944,-2.193),(.024,.944,-2.193),(.027,.963,-2.193)],.006,'structure')

    for name,base_z,base_y,top_z,direction in [('Windscreen',.84,.985,.285,1),('Backlight',-1.79,1.035,-1.28,-1)]:
        rows=[]
        for t in [0,.20,.50,.80,1]:
            w=.690+(.625-.690)*t
            row=[]
            for u in [-1,-.875,-.60,-.30,0,.30,.60,.875,1]:
                row.append((w*u,base_y+(1.470-base_y)*t,base_z+(top_z-base_z)*t+direction*(.015-.002*t)*(1-u*u)))
            rows.append(row)
        plate('Glass_'+name,rows,(0,0,-direction*.004),'glass',True)
        for nm,pts in [('Lower',rows[0]),('Upper',rows[-1]),('Left',[r[0] for r in rows]),('Right',[r[-1] for r in rows])]:
            rail('Glass_'+name+'Seal'+nm,pts,.011,'trim')

    build_ashford_front_rear(plate,loft,rail,skin_x)
    build_ashford_wheels(mesh,loft)

# Datum at the midpoint of the paired hinge pins and the middle of the striker.
HOOD_ANCHORS = {
    'HoodHinge': (0, .94216, .869),
    'HoodLift': (0, .904, 2.037),
    'HoodLatch': (0, .822, 1.979),
}


def build_ashford_front_rear(plate,loft,rail,skin_x):
    def across(name,sections,material,wrap=1):
        """Sweep the fascia cross section around the angled corners of the car."""
        rows=[]
        for sx, setback, drop in [(-1,.128,-.014),(-.975,.077,-.005),(-.915,.024,0),(-.78,.006,0),(0,0,0),(.78,.006,0),(.915,.024,0),(.975,.077,-.005),(1,.128,-.014)]:
            rows.append([(sx*w,y+drop,z-wrap*setback*(1 if z>0 else -1)) for y,z,w in sections])
        if 'Bumper' in name:
            # Continue the face and bright strip round each corner in one mesh.
            # The sloping end cap parallels the actual pressed arch at every height.
            front=sections[0][1]>0
            direction=1 if front else -1
            for side in (1,-1):
                corner=rows[-1 if side>0 else 0]
                side_rows=[]
                for t,scale in ((.20,.98),(.55,.91),(.82,.80),(1,.65)):
                    row=[]
                    for (x,y,z),(raw_y,_,width) in zip(corner,sections):
                        target_y=.551+(raw_y-.538)*scale
                        yy=y+(target_y-y)*t
                        radius=.398
                        at_arch=1.34+sqrt(max(0,radius**2-(yy-.315)**2))
                        zz=z+(direction*at_arch-z)*t
                        target_x=skin_x(yy,zz)+.022-(.875-width)*.84
                        xx=(1-t)*abs(x)+t*target_x
                        row.append((side*xx,yy,zz))
                    side_rows.append(row)
                if side>0: rows.extend(side_rows)
                else: rows[:0]=reversed(side_rows)
        elif 'Valance' in name and 'Intake' not in name:
            # The lower skirt folds in behind the front and rear wing.
            front=sections[0][1]>0
            sign=1 if front else -1
            end=1.755 if front else -1.797
            for side in [1,-1]:
                corner=rows[-1 if side>0 else 0]
                folded=[]
                for t,inset in [(.26,.002),(.84,.004),(1,.021)]:
                    folded.append([(x-side*inset,y-.004*t,z+(end-z)*t+sign*.016*t*(abs(x)-.80))
                                   for x,y,z in corner])
                if side>0: rows.extend(folded)
                else: rows[:0]=list(reversed(folded))
        return loft(name,rows,material,True,True)

    across('Body_FrontHeader',[(.880,2.035,.825),(.879,2.047,.831),(.870,2.052,.835),(.862,2.049,.835),(.862,2.017,.823)],'clay')
    across('Body_FrontLowerTie',[(.680,2.050,.841),(.668,2.055,.843),(.603,2.053,.838),(.590,2.013,.822),(.675,2.016,.822)],'clay')
    across('Body_FrontBumper',[(.601,2.024,.836),(.618,2.078,.856),(.604,2.105,.868),(.570,2.115,.875),(.457,2.104,.868),(.435,2.083,.852),(.429,2.016,.823)],'trim')
    across('Body_FrontBumperBrightStrip',[(.601,2.097,.868),(.598,2.116,.875),(.585,2.122,.879),(.580,2.115,.875)],'rim')
    across('Body_FrontValance',[(.463,2.055,.841),(.439,2.080,.847),(.426,2.082,.845),(.417,2.072,.842),
           (.395,2.072,.838),(.337,2.044,.818),(.297,1.990,.780),(.298,1.953,.754),(.317,1.918,.721)],'trim')
    # A shallow air opening is sunk behind the folded edge of the lower valance.
    across('Body_FrontValanceIntake',[(.347,2.052,.485),(.344,2.056,.483),(.332,2.041,.459),(.330,2.036,.451)],'inside')
    across('Body_RearBumper',[(.595,-2.229,.834),(.618,-2.269,.856),(.602,-2.292,.871),(.551,-2.305,.875),(.456,-2.291,.865),(.433,-2.253,.843),(.430,-2.207,.819)],'trim')
    across('Body_RearBumperBrightStrip',[(.596,-2.293,.869),(.591,-2.301,.875),(.582,-2.304,.876),(.579,-2.294,.870)],'rim')
    across('Body_RearValance',[(.472,-2.255,.836),(.445,-2.257,.830),(.377,-2.232,.797),(.343,-2.166,.758),(.350,-2.128,.724)],'clay')

    def rect_points(x0,x1,y0,y1,r):
        return [(x0+r,y0),(x1-r,y0),(x1,y0+r),(x1,y1-r),(x1-r,y1),(x0+r,y1),(x0,y1-r),(x0,y0+r)]
    def lens(name,x0,x1,y0,y1,z,depth,material,crown=.002):
        # Cast lens with a rolled perimeter, a shallow curved optical face and
        # bevelled end caps. Map each cross section to the common fascia plan.
        radius=min(.012,(y1-y0)*.15,(x1-x0)*.12)
        midpoint=(x0+x1)/2
        samples={x0,x0+.3*radius,x0+radius,midpoint,x1-radius,x1-.3*radius,x1}
        samples.update(x for x in (-.813,-.764,-.65,0,.65,.764,.813) if x0<x<x1)
        rows=[]
        for x in sorted(samples):
            d=min(x-x0,x1-x)
            inset=radius-sqrt(max(0,radius**2-max(0,radius-d)**2))
            bottom=y0+inset
            top=y1-inset
            edge=.003*max(0,1-d/radius)
            bulge=crown*max(0,1-((x-midpoint)/((x1-x0)/2))**2)
            front=z-fascia_setback(x)
            rows.append([(x,bottom,front-depth),(x,bottom,front-.005-edge),
                         (x,bottom+.004,front-.001-edge),(x,bottom+.010,front+bulge*.5-edge),
                         (x,(bottom+top)*.5,front+bulge-edge),(x,top-.010,front+bulge*.5-edge),
                         (x,top-.004,front-.001-edge),(x,top,front-.005-edge),(x,top,front-depth)])
        return loft(name,rows,material,True,True)

    lens('Body_GrilleCavity',-.355,.355,.673,.865,2.045,.030,'trim',0)
    for j in range(6):
        yy=.685+j*.033
        pts=[(x,yy,2.051-fascia_setback(x)) for x in (-.350,-.175,0,.175,.350)]
        rail('Body_GrilleHorizontal%02d'%j,pts,.0045,'structure',6)
    for j in range(9):
        x=(j-4)*.077
        zz=2.048-fascia_setback(x)
        rail('Body_GrilleVertical%02d'%j,[(x,.676,zz),(x,.861,zz)],.003,'structure',6)
    for side,s in [('L',-1),('R',1)]:
        def ranged(a,b):
            return sorted((s*a,s*b))
        a,b=ranged(.352,.840)
        lens('Body_'+side+'LampPocket',a,b,.671,.865,2.049,.031,'trim',0)
        for j,(umin,umax) in enumerate([(.356,.558),(.561,.763)]):
            a,b=ranged(umin,umax)
            lens('Body_'+side+'HeadlightBezel'+str(j),a,b,.707,.864,2.054,.015,'rim')
            lens('Body_'+side+'HeadlightLens'+str(j),a+.006,b-.006,.719,.850,2.060,.007,'lamp',.005)
        a,b=ranged(.768,.833)
        lens('Body_'+side+'CornerLens',a,b,.682,.854,2.058,.016,'structure',.003)
        # Four pressed chassis longitudinal sections extend to the actual bumper carriers.
        for end,stations in [('Front',[(.53,.334,.746),(.568,.322,.981),(.56,.353,1.305),(.513,.404,1.610),(.521,.438,1.924),(.548,.504,2.037)]),('Rear',[(.53,.334,-.78),(.516,.358,-1.067),(.477,.424,-1.351),(.490,.414,-1.682),(.533,.422,-1.985),(.541,.481,-2.206)])]:
            rows=[]
            for x,y,z in stations:
                rows.append([(s*(x+dx),y+dy,z) for dx,dy in [(-.049,-.034),(.036,-.034),(.049,-.018),(.049,.028),(.032,.039),(-.037,.039),(-.049,.026)]])
            loft('Underbody_'+end+side+'Longitudinal',rows,'structure',True)
    # A drawn-steel tub flares outward toward its rim. Its open interior remains visible.
    rows=[]
    for factor,y in [(1,.958),(.992,.931),(.945,.857),(.833,.625),(.755,.585)]:
        shape=rect_points(-.658,.658,-2.17,-1.575,.096)
        rows.append([(x*factor,y,-1.8725+(z+1.8725)*factor) for x,z in shape])
    # Build the rolled lip, inside walls, bottom and outside walls around an open mouth.
    rim=rows[0]
    verts=[p for row in rows for p in row]
    faces=[]
    count=len(rim)
    for i in range(len(rows)-1):
        for j in range(count):
            k=(j+1)%count
            faces.append((i*count+j,i*count+k,(i+1)*count+k,(i+1)*count+j))
    last=(len(rows)-1)*count
    faces.append(tuple(range(last,last+count)))
    off=len(verts)
    verts+= [(x*1.012,y-.010,z) for x,y,z in verts]
    faces+= [tuple(off+n for n in reversed(f)) for f in faces]
    faces+= [(i,(i+1)%count,off+(i+1)%count,off+i) for i in range(count)]
    mesh('Body_LuggageTub',verts,faces,'inside',False,0)
    for x in [-.37,-.185,0,.185,.37]:
        rail('Body_TubFloorRib%+04d'%round(x*1000),[(x,.592,-2.065),(x,.596,-2.034),(x,.596,-1.706),(x,.592,-1.682)],.008,'structure')
    for end,z in [('Front',1.602),('Rear',-1.668)]:
        rows=[]
        for x,y in [(-.529,.408),(-.432,.368),(-.190,.324),(0,.316),(.190,.324),(.432,.368),(.529,.408)]:
            rows.append([(x,y+dy,z+dz) for dy,dz in [(-.021,-.039),(-.026,.029),(-.013,.048),(.024,.042),(.027,-.033),(.014,-.048)]])
        loft('Underbody_'+end+'CradleCrossmember',rows,'structure',True)


def build_ashford_wheels(mesh,loft):
    """Build lathed rubber, flanged steel and genuinely open cooling perforations."""
    for side,s in [('L',-1),('R',1)]:
        for axle,station in [('F',1.34),('R',-1.34)]:
            prefix='Wheel'+axle+side+'_'
            def polar(x,rad,a):
                return (s*x,.310+rad*sin(a),station+rad*cos(a))
            def lathe(name,profile,mat,n=72,smooth=True):
                verts=[polar(x,r,i*2*pi/n) for x,r in profile for i in range(n)]
                faces=[]
                for j in range(len(profile)):
                    for i in range(n):
                        nxt=(j+1)%len(profile)
                        faces.append((j*n+i,j*n+(i+1)%n,nxt*n+(i+1)%n,nxt*n+i))
                return mesh(prefix+name,verts,faces,mat,smooth,0)
            lathe('Tire',[(.688,.203),(.683,.235),(.683,.266),(.691,.290),(.704,.304),(.719,.310),(.840,.310),(.854,.304),(.868,.289),(.876,.266),(.875,.243),(.870,.220),(.862,.204),(.852,.197),(.708,.197)],'rubber')
            lathe('RimBarrel',[(.706,.194),(.708,.208),(.726,.213),(.741,.204),(.829,.204),(.849,.212),(.861,.215),(.870,.210),(.872,.200),(.864,.191),(.850,.188),(.839,.169),(.717,.169)],'rim')
            lathe('PressingOuterLip',[(.845,.177),(.855,.185),(.868,.192),(.874,.191),(.873,.185),(.864,.18),(.855,.171),(.847,.167)],'rim')
            # Each repeated polar sector contains an eight-sided open ventilation hole.
            verts=[]; faces=[]
            holes=12
            for i in range(holes):
                a=2*pi*i/holes; h=pi/holes
                outer=[(-h,.106),(0,.106),(h,.106),(h,.137),(h,.175),(0,.175),(-h,.175),(-h,.137)]
                inner=[(-.100,.125),(0,.119),(.100,.125),(.126,.139),(.100,.152),(0,.157),(-.100,.152),(-.126,.139)]
                start=len(verts)
                for ring,depth in [(outer,0),(inner,0),(inner,-.007),(outer,-.007)]:
                    for da,r in ring:
                        crown=.870+(r-.145)*-.28
                        verts.append(polar(crown+depth,r,a+da))
                for k in range(8):
                    l=(k+1)%8
                    for x,y in [(0,8),(8,16),(16,24)]:
                        faces.append((start+x+k,start+x+l,start+y+l,start+y+k))
                    if k in (0,1,4,5):
                        faces.append((start+24+k,start+24+l,start+l,start+k))
            # Adjacent sectors share radial boundaries as they do in a single stamping.
            welded=[]
            index={}
            remap=[]
            for point in verts:
                key=tuple(round(coord,7) for coord in point)
                if key not in index:
                    index[key]=len(welded)
                    welded.append(point)
                remap.append(index[key])
            mesh(prefix+'PiercedSteelDisc',welded,[tuple(remap[v] for v in face) for face in faces],'rim',True,0)
            lathe('HubDish',[(.853,.055),(.859,.110),(.880,.110),(.884,.105),(.872,.084),(.877,.068),(.881,.054)],'rim')
            lathe('HubCap',[(.877,.002),(.876,.050),(.879,.059),(.886,.058),(.893,.046),(.895,.002)],'structure',48)
            # Separate spindle geometry has a measurable true center for the assembly datum.
            rows=[[polar(.690+step,.027,i*2*pi/16) for i in range(16)] for step in [0,.180]]
            loft(prefix+'HubSpindle',rows,'structure',True)
            for j in range(5):
                a=2*pi*j/5
                rows=[]
                for x,rad in [(.873,.010),(.881,.012),(.889,.010)]:
                    rows.append([(s*x,.310+.076*sin(a)+rad*sin(i*pi/3),station+.076*cos(a)+rad*cos(i*pi/3)) for i in range(6)])
                loft(prefix+'Lug'+str(j),rows,'structure',True)
