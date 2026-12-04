"""Ashford Stage 2 lid fabrication. Authoring functions take vehicle XYZ in metres."""
import math
import bpy
import bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

HOOD_PIVOT = (0, .9398296, .869)
BOOT_PIVOT = (0, .9709911, -1.7166890)
HOOD_TRAVEL = (0, .008, .100)
BOOT_TRAVEL = (0, .012, -.100)
SPINDLE = (.169, .999, .858)
SPINDLE_RADIUS = .011
SPINDLE_HEIGHT = .028
FRONT_BAR = (0, .76830, 1.92714)
REAR_BAR = (0, .944, -2.19055)
BOSS = (0, .756, 1.957)
TAB = (.036, .744, 2.013)
RELEASE = .025


def xyz(p):
    return Vector((p[0], -p[2], p[1]))


def group(name):
    if name.startswith('Hood_'):
        return 'HoodMoving'
    if name.startswith('Deck_'):
        return 'BootMoving'
    if name.startswith('BonnetRelease_'):
        return 'HoodRelease'
    if name.startswith('BonnetFixed_'):
        return 'HoodFixed'
    if name.startswith('BootFixed_') or name == 'Body_RearLightPanel':
        return 'BootFixed'
    return None


def pose(hood, degrees):
    p = xyz(HOOD_PIVOT if hood else BOOT_PIVOT)
    d = xyz(HOOD_TRAVEL if hood else BOOT_TRAVEL)
    t = degrees / (62 if hood else 65)
    rot = Matrix.Rotation(math.radians(-degrees if hood else degrees), 4, 'X')
    return Matrix.Translation(p + t*d) @ rot @ Matrix.Translation(-p)


def mesh(name, verts, faces, mat='structure', smooth=False):
    data = bpy.data.meshes.new(name)
    data.from_pydata([xyz(v) for v in verts], [], faces)
    data.update()
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(data)
    bm.free()
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    data.materials.append(bpy.data.materials[mat])
    if smooth:
        for f in data.polygons:
            f.use_smooth = True
        data.set_sharp_from_angle(angle=math.radians(39))
    return obj


def rings(name, loops, mat='structure', close=False, smooth=False):
    k = len(loops[0])
    faces = []
    for i in range(len(loops) if close else len(loops)-1):
        a = i*k
        b = ((i+1)%len(loops))*k
        faces.extend((a+j, a+(j+1)%k, b+(j+1)%k, b+j) for j in range(k))
    if not close:
        faces.extend((tuple(range(k)), tuple(range(len(loops)*k-k,len(loops)*k))))
    return mesh(name, [v for row in loops for v in row], faces, mat, smooth)


def extrusion(name, outline, axes, lo, hi, mat='structure'):
    def point(u,v,w):
        values = [0]*3
        for index,value in zip(axes,(u,v,w)):
            values[index] = value
        return tuple(values)
    return rings(name, [[point(a,b,h) for a,b in outline] for h in (lo,hi)], mat)


def box(name, x0,x1, y0,y1, z0,z1, mat='structure'):
    return extrusion(name, [(x0,z0),(x1,z0),(x1,z1),(x0,z1)], (0,2,1),y0,y1,mat)


def circle(c, r, n=32):
    return [(c[0]+r*math.cos(i*math.tau/n),c[1]+r*math.sin(i*math.tau/n)) for i in range(n)]


def stadium(a,b,r,steps=14):
    theta=math.atan2(b[1]-a[1],b[0]-a[0])
    return [(p[0]+r*math.cos(theta+v+i*math.pi/steps),
             p[1]+r*math.sin(theta+v+i*math.pi/steps))
            for p,v in ((b,-math.pi/2),(a,math.pi/2)) for i in range(steps+1)]


def bore_plate(name, outer, inner, axes, lo, hi, material='structure'):
    def loop(curve,height):
        result=[]
        for a,b in curve:
            p=[0]*3
            for i,val in zip(axes,(a,b,height)):
                p[i]=val
            result.append(tuple(p))
        return result
    return rings(name,[loop(outer,lo),loop(outer,hi),loop(inner,hi),loop(inner,lo)],material,True,True)


def subtract(obj, tool):
    mod=obj.modifiers.new('Pressed clearance','BOOLEAN')
    mod.operation='DIFFERENCE'
    mod.object=tool
    bpy.context.view_layer.objects.active=obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.data.objects.remove(tool,do_unlink=True)


def skin_toe(hood):
    prefix = 'Hood' if hood else 'Deck'
    fixed = 'BonnetFixed_ScuttleBridge' if hood else 'BootFixed_BacklightBridge'
    ob = bpy.data.objects[prefix+'_OuterPressing']
    # Station cross-sections interpolate the exact existing top surface. A small
    # shut joint allows the formerly continuous overlapping scuttle to stay fixed.
    stock = [Vector((v.co.x,v.co.z,-v.co.y)) for v in ob.data.vertices]
    half = len(stock)//2
    top = [stock[i:i+9] for i in range(0,half,9)]
    under = [stock[i:i+9] for i in range(half,len(stock),9)]
    if not hood:
        top.reverse()
        under.reverse()
    # The approved blockout encoded a solid 22 mm bonnet throughout. Retain
    # that hem envelope at the sides and a 1.6 mm actual gauge over the header.
    if hood:
        for row,back in zip(top,under):
            for upper,lower in zip(row,back):
                fade = min(1,max(0,(upper.z-1.75)/.14))
                lower.y += (upper.y-.0016-lower.y)*fade
    # Unroll the reverse of the generic solid over the hinge pockets. The
    # original exterior vertices and the full side-hem depth stay registered.
    for row,back in zip(top,under):
        for upper,lower in zip(row,back):
            if hood:
                pocket=max(0,min(1,(1.13-upper.z)/.085))
            else:
                pocket=1
            edge=max(0,min(1,(.704-abs(upper.x))/.052))
            lower.y+=(upper.y-.0016-lower.y)*pocket*edge
    seam = .882 if hood else -1.725
    outward = 1 if hood else -1
    cut = next(i for i,r in enumerate(top) if (r[4].z-seam)*outward>0)
    def section(rows,z):
        row = []
        # Use the same interpolation coefficient on the reverse face to maintain gauge.
        for i,(a,b) in enumerate(zip(rows[cut-1],rows[cut])):
            u=(z-top[cut-1][i].z)/(top[cut][i].z-top[cut-1][i].z)
            row.append(a.lerp(b,u))
        return row
    def sheet(name,rows,backs):
        n = 9*len(rows)
        faces = [(j,j+1,j+10,j+9) for j in range(n-9) if j%9!=8]
        faces += [tuple(n+i for i in reversed(f)) for f in faces[:]]
        idx = list(range(9))+list(range(17,n,9))+list(range(n-2,n-10,-1))+list(range(n-18,0,-9))
        faces += [(a,b,b+n,a+n) for a,b in zip(idx,idx[1:]+idx[:1])]
        return mesh(name,[v for row in rows+backs for v in row],faces,'clay',True)
    name = ob.name
    bpy.data.objects.remove(ob,do_unlink=True)
    fixed_skin = sheet(fixed,top[:cut]+[section(top,seam-.0015*outward)],
                        under[:cut]+[section(under,seam-.0015*outward)])
    moving = sheet(name,[section(top,seam+.0015*outward)]+top[cut:],
                  [section(under,seam+.0015*outward)]+under[cut:])
    if hood:
        # The fitted axle was reserved within the old solid skin. Punch its
        # fixed scuttle boss opening, preserving both glass and the axle datum.
        tool = extrusion('_spindle_punch',circle((SPINDLE[0],SPINDLE[2]),.0145),(0,2,1),.93,1.06)
        subtract(fixed_skin,tool)
    return moving


def pressing(hood, skin):
    name = 'Hood' if hood else 'Deck'
    for side in 'LR':
        bpy.data.objects.remove(bpy.data.objects[name+'_InnerRib'+side],do_unlink=True)
    surf = BVHTree.FromPolygons([v.co for v in skin.data.vertices],[p.vertices[:] for p in skin.data.polygons])
    def ceiling(x,z):
        hit=surf.ray_cast((x,-z,.50),(0,0,1))[0]
        if hit is None:
            raise ValueError((name,x,z))
        return hit.z
    # Bilaterally flared ribs between six bonnet windows and four luggage-lid
    # windows. Each opening is drawn and flanged through the continuous sheet.
    if hood:
        stations=[(.913,[-.635,-.187,.187,.635]),(1.322,[-.652,-.125,.125,.652]),
                  (1.890,[-.628,-.075,.075,.628])]
    else:
        stations=[(-1.736,[-.636,-.045,.636]),(-1.931,[-.653,.020,.653]),
                  (-2.208,[-.646,-.050,.646])]
    pts=[]
    faces=[]
    lookup={}
    def index(x,y,z):
        key=(round(x,7),round(y,7),round(z,7))
        if key not in lookup:
            lookup[key]=len(pts)
            pts.append((x,y,z))
        return lookup[key]
    def bridge(a,b):
        faces.extend((a[j],a[(j+1)%len(a)],b[(j+1)%len(b)],b[j]) for j in range(len(a)))
    count=24
    for i,((z0,w0),(z1,w1)) in enumerate(zip(stations,stations[1:])):
        for j in range(len(w0)-1):
            def row(outer, radius, du,dv, depth):
                loop=[]
                for q in range(count):
                    a=math.tau*(q+.5)/count
                    u,v=math.cos(a),math.sin(a)
                    if outer:
                        # Explicit corner samples on a square cell permit exact
                        # welding across both axes without overlapping cell faces.
                        a=math.tau*q/count+math.pi/4
                        u,v=math.cos(a),math.sin(a)
                        u,v=u/max(abs(u),abs(v)),v/max(abs(u),abs(v))
                    else:
                        a=math.tau*q/count+math.pi/4
                        u,v=math.cos(a),math.sin(a)
                        u=math.copysign(abs(u)**radius,u)
                        v=math.copysign(abs(v)**radius,v)
                    u=.5+u*du
                    v=.5+v*dv
                    z=z0+(z1-z0)*v
                    left=w0[j]+v*(w1[j]-w0[j])
                    right=w0[j+1]+v*(w1[j+1]-w0[j+1])
                    x=left+u*(right-left)
                    # Shallow press over the hinge track, then ramp into the deeper draw.
                    cross=max(0,min(1,(.075-abs(abs(x)-(.566 if hood else .556)))/.022))
                    end=1.04 if hood else 1.868
                    fore=max(0,min(1,(end-abs(z))/.045))
                    panel_depth=depth*(1-.55*cross*fore)
                    loop.append(index(x,ceiling(x,z)-panel_depth,z))
                return loop
            top=[row(True,1,.5,.5,.006),row(False,.36,.443,.433,.010),
                 row(False,.36,.410,.383,.023),row(False,.36,.397,.367,.0245)]
            for a,b in zip(top,top[1:]):bridge(a,b)
    # Extrude only free edges. The weld at internal seams leaves a single closed stamping.
    edges={}
    for face in faces:
        for a,b in zip(face,face[1:]+face[:1]):
            key=tuple(sorted((a,b)))
            edges[key]=edges.get(key,0)+1
    n=len(pts)
    pts += [(x,y-.0014,z) for x,y,z in pts[:]]
    faces += [tuple(n+j for j in reversed(f)) for f in faces[:]]
    for (a,b),count in edges.items():
        if count==1:faces.append((a,b,n+b,n+a))
    obj=mesh(name+'_DrawnInnerPanel',pts,faces,'clay',True)
    obj['sheet_gauge_mm']=1.4
    obj['pierced_windows']=6 if hood else 4
    # Hem standoff lands tie the inner framework to the reverse of the outer sheet.
    for side in (-1,1):
        for i,(z,w) in enumerate(stations):
            x=side*(abs(w[0])-.014)
            if i==0:z+=(.011 if hood else -.011)
            if i==len(stations)-1:z-=(.011 if hood else -.011)
            y=ceiling(x,z)
            extrusion(name+'_HemLand'+('L' if side<0 else 'R')+str(i),
                      stadium((x-.006,z),(x+.006,z),.007), (0,2,1),y-.008,y+.001,'clay')
    return ceiling


def grounded_strap(name, start, target):
    """Fold a channel from the mount pad along the shortest path to its steel host."""
    obj=bpy.data.objects[target]
    verts=[obj.matrix_world@v.co for v in obj.data.vertices]
    tree=BVHTree.FromPolygons(verts,[f.vertices[:] for f in obj.data.polygons])
    hit=tree.find_nearest(xyz(start))[0]
    root=Vector(start)
    tip=Vector((hit.x,hit.z,-hit.y))
    axis=(tip-root).normalized()
    reference=Vector((1,0,0)) if abs(axis.x)<.65 else Vector((0,0,1))
    across=(reference-axis*reference.dot(axis)).normalized()
    up=axis.cross(across).normalized()
    outline=[(-.014,-.003),(.014,-.003),(.014,.003),(.011,.003),(.011,0),
             (-.011,0),(-.011,.003),(-.014,.003)]
    near=root-axis*.002
    far=tip+axis*.0015
    return rings(name,[[c+across*u+up*v for u,v in outline] for c in (near,far)])


def hinge(hood, ceiling):
    prefix='Hood' if hood else 'Deck'
    fixed='BonnetFixed' if hood else 'BootFixed'
    _,y,z=HOOD_PIVOT if hood else BOOT_PIVOT
    _,dy,dz=HOOD_TRAVEL if hood else BOOT_TRAVEL
    r=.566 if hood else .556
    s=1 if hood else -1
    for side,tag in ((-1,'L'),(1,'R')):
        x=side*r
        # Pin is rigid to the leaf. Two fixed cheeks guide the original pin ends.
        for j,dx in enumerate((-.026,.026)):
            outer=stadium((z,y),(z+dz,y+dy),.0210)
            inner=stadium((z,y),(z+dz,y+dy),.0175)
            bore_plate(f'{fixed}_PinGuide{tag}{j}',outer,inner,(2,1,0),x+dx-.002,x+dx+.002)
        z1=z+s*(.110 if hood else .087)
        yt=ceiling(x,z1)-.007
        leaf=[(z-.006*s,y-.006),(z+.006*s,y-.008),(z1+.017*s,yt-.009),
              (z1+.017*s,yt+.004),(z1-.017*s,yt+.005),(z1-.017*s,yt-.005),
              (z+.009*s,y+.009),(z-.006*s,y+.008)]
        extrusion(f'{prefix}_BoltedLeaf{tag}',leaf,(2,1,0),x-.011,x+.011)
        extrusion(f'{prefix}_HingeEar{tag}',stadium((x,z1-.011),(x,z1+.011),.019),
                  (0,2,1),yt-.002,yt+.005,'clay')
        for k,off in enumerate((-.014,.014)):
            extrusion(f'{prefix}_LeafBolt{tag}{k}',circle((x,z1+off),.0055,6),
                      (0,2,1),yt-.006,yt-.0005)
        # A bottom flange joins both parallel slot plates below the running pin.
        za,zb=sorted((z+s*.020,z+s*.036))
        box(f'{fixed}_GuideSaddle{tag}',x-.033,x+.033,y-.021,y-.017,za,zb)
        # Outboard support for guide cheeks. Feet reach cowl / tub rim.
        footx=x+side*.031
        bracket=[(z-.017*s,y-.018),(z+.014*s,y-.020),(z+.065*s,y-.036),
                 (z+.059*s,y-.046),(z-.024*s,y-.024)]
        extrusion(f'{fixed}_GuideBrace{tag}',bracket,(2,1,0),footx-.008,footx+.008)
        extrusion(f'{fixed}_MountFoot{tag}',stadium((footx,z+.041*s),(footx,z+.071*s),.014),
                  (0,2,1),y-.047,y-.040)
        host='BIW_Cowl_toe_board' if hood else 'BIW_Luggage_gutter_'+str(side)
        grounded_strap(f'{fixed}_ChassisLeg{tag}',(footx,y-.044,z+.056*s),host)


def latch(hood, ceiling):
    x,y,z=FRONT_BAR if hood else REAR_BAR
    moving='Hood' if hood else 'Deck'
    fixed='BonnetFixed' if hood else 'BootFixed'
    side=1 if hood else -1
    mount_z = BOSS[2] if hood else z-.034
    mount_y = BOSS[1] if hood else y-.013
    # Cheeks have an open, flared U throat and an integral extension to the boss.
    shape=[(-.014,-.013),(.043,-.013),(.043,-.006),(.016,-.006),
           (.015,.014),(.013,.014),(.008,.006),(.008,-.006),
           (.005,-.008),(-.005,-.008),(-.008,-.006),(-.008,.006),
           (-.013,.014),(-.018,.014)]
    if not hood:
        # The rear hoop leaves at a steeper angle during its first degree.
        # Widen just the upper flare and retain the original bar-floor seat.
        shape=[(a+math.copysign(.0035*max(0,min(1,(b+.006)/.012)),a),b)
               if abs(a)<.025 else (a,b) for a,b in shape]
    for j,off in enumerate((-.016,.016)):
        extrusion(f'{fixed}_ReceiverJaw{j}',[(z+side*a,y+b) for a,b in shape],
                  (2,1,0),off-.0025,off+.0025)
    box(f'{fixed}_LatchMountBoss',-.038,.038,mount_y-.005,mount_y+.0015,
        mount_z-.011,mount_z+.011)
    for j,off in enumerate((-.028,.028)):
        extrusion(f'{fixed}_HousingBolt{j}',circle((off,mount_z),.0048,6),
                  (0,2,1),mount_y+.001,mount_y+.0045)
    # A formed mounting bridge and studs attach each original loop to its lid.
    root_height=y+(.022 if hood else .019)
    xx=.031 if hood else .027
    for j,off in enumerate((-xx,xx)):
        yy=ceiling(off,z)
        extrusion(f'{moving}_StrikerStud{j}',circle((off,z),.005,12),
                  (0,2,1),root_height-.004,yy)
    yy=ceiling(0,z)
    extrusion(f'{moving}_StrikerDoubler',stadium((-.035,z),(.035,z),.012),
              (0,2,1),yy-.004,yy+.001,'clay')
    if hood:
        # Sliding keeper passes over the bar with a running gap. Pull forward
        # 25 mm; the return ramp then clears the full width of the striker wire.
        extrusion('BonnetRelease_Keeper',[(z-.002,y+.007),(z+.006,y+.009),
                  (z+.031,y+.010),(z+.035,y+.007),(z+.035,y+.003),
                  (z+.018,y+.003),(z+.010,y+.007)],(2,1,0),-.005,.005)
        extrusion('BonnetRelease_Link',[(0,z+.026),(.004,z+.023),(.039,2.001),
                  (.039,2.014),(.033,2.014),(.033,2.002)],(0,2,1),.742,.746)
        box('BonnetRelease_KeeperStem',-.003,.003,.744,y+.005,z+.026,z+.031)
        extrusion('BonnetRelease_FingerTab',stadium((.029,2.013),(.043,2.013),.005),
                  (0,2,1),.741,.747,'trim')
        # Rear mounting flange of the header crossmember supports the boss.
        extrusion('BonnetFixed_TieStrap',[(1.898,.749),(1.958,.749),(1.958,.754),
                  (1.914,.754),(1.906,.764),(1.898,.764)],(2,1,0),-.039,.039)
        # The Stage 1 grille insert was solid through the release. Punch its
        # hidden local access port; all visible grille blades keep their vertices.
        subtract(bpy.data.objects['Body_GrilleCavity'],
                 box('_grille_punch',-.041,.041,.738,.781,1.951,1.993))
        for name in ('BonnetFixed_LatchMountBoss','BonnetFixed_TieStrap'):
            subtract(bpy.data.objects[name],box('_stem_slot',-.0045,.0045,.736,.782,1.950,1.986))
    else:
        # Cantilever bracket from the fixed rear panel inner return.
        extrusion('BootFixed_LatchStand',[(z-.031,y-.018),(-2.248,.850),(-2.258,.850),
                  (-2.249,.873),(z-.037,y-.011)],(2,1,0),-.025,.025)
        grounded_strap('BootFixed_LatchFoot',(0,.856,-2.249),'Body_RearLightPanel')


def keyway():
    # Bright annular collar, recessed barrel with an actual blade-shaped keyway.
    x,y,z=0,.905,-2.2665
    outer=circle((x,y),.0125)
    core=circle((x,y),.0090)
    bore_plate('Deck_KeyEscutcheon',outer,core,(0,1,2),z-.004,z+.001,'rim')
    hole=[]
    for i in range(32):
        a=math.tau*i/32
        c,s=math.cos(a),math.sin(a)
        scale=min(.0014/max(abs(c),1.e-8),.0050/max(abs(s),1.e-8))
        hole.append((x+c*scale,y+s*scale))
    bore_plate('Deck_KeyCylinder',core,hole,(0,1,2),z-.0028,z+.0006,'structure')
    extrusion('Deck_KeywayBlind',hole,(0,1,2),z+.0002,z+.0015,'trim')


def draw_plate():
    # Original outer stations, mouth/floor extrema and pressed depth are held.
    # Ease the long diagonal sidewall into its existing top and floor fillets.
    ob=bpy.data.objects['Body_RearLightPanel']
    stock=[Vector((v.co.x,v.co.z,-v.co.y)) for v in ob.data.vertices]
    k=72
    n=len(stock)//2
    assert n==14*k+1
    def rows(layer):
        source=[stock[layer+i*k:layer+(i+1)*k] for i in range(14)]
        result=source[:11]
        for t,depth in ((.09,.035),(.20,.143),(.80,.857),(.91,.965)):
            row=[]
            for a,b in zip(source[10],source[11]):
                point=a.lerp(b,t)
                point.z=a.z+(b.z-a.z)*depth
                row.append(point)
            result.append(row)
        return result+source[11:]
    top,bottom=rows(0),rows(n)
    faces=[]
    for i in range(len(top)-1):
        for j in range(k):
            a=i*k+j
            b=i*k+(j+1)%k
            faces.append((a,b,b+k,a+k))
    pts=[p for row in top for p in row]+[stock[n-1]]
    count=len(pts)
    faces.extend((count-1,count-1-k+i,count-1-k+(i+1)%k) for i in range(k))
    faces += [tuple(count+j for j in reversed(f)) for f in faces[:]]
    faces += [(i,(i+1)%k,(i+1)%k+count,i+count) for i in range(k)]
    pts += [p for row in bottom for p in row]+[stock[-1]]
    bpy.data.objects.remove(ob,do_unlink=True)
    mesh('Body_RearLightPanel',pts,faces,'clay',True)


def build():
    for hood in (True,False):
        skin=skin_toe(hood)
        ceiling=pressing(hood,skin)
        hinge(hood,ceiling)
        latch(hood,ceiling)
    keyway()
    draw_plate()
    bpy.context.view_layer.update()
