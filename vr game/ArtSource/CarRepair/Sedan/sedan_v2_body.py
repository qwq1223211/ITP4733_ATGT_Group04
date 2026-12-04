"""Metric four-door sedan body, authored around the service vehicle's wheel and cabin interfaces."""
import math

import bpy
from mathutils import Vector, geometry


NOSE, TAIL = -1.845, 2.170
FRONT_AXLE, REAR_AXLE = -1.419, 1.401
GAP = .0035
UP = (0, 0, 1)


def mix(a, b, t):
    return a + (b-a)*t


def seq(a, b, count):
    return [mix(a,b,i/count) for i in range(count+1)]


def smooth_profile(x, keys):
    """Cubic Hermite interpolation through the design stations, with flat extrema."""
    if x <= keys[0][0]: return keys[0][1]
    if x >= keys[-1][0]: return keys[-1][1]
    def slope(i):
        if i==0: return (keys[1][1]-keys[0][1])/(keys[1][0]-keys[0][0])
        if i==len(keys)-1: return (keys[i][1]-keys[i-1][1])/(keys[i][0]-keys[i-1][0])
        a,b,c=keys[i-1:i+2]
        l=(b[1]-a[1])/(b[0]-a[0]); r=(c[1]-b[1])/(c[0]-b[0])
        return 0 if l*r<=0 else 2*l*r/(l+r)
    for i,((a,h),(b,k)) in enumerate(zip(keys,keys[1:])):
        if x<=b:
            t=(x-a)/(b-a)
            return (1+2*t)*(1-t)**2*h + t*(1-t)**2*(b-a)*slope(i) + t*t*(3-2*t)*k + t*t*(t-1)*(b-a)*slope(i+1)


def materials():
    def make(name,rgb,metal,rough,emission=0):
        mat=bpy.data.materials.get(name)
        if mat: return mat
        mat=bpy.data.materials.new(name)
        mat.diffuse_color=(*rgb,1)
        mat.use_nodes=True
        p=mat.node_tree.nodes.get("Principled BSDF")
        p.inputs["Base Color"].default_value=(*rgb,1)
        p.inputs["Metallic"].default_value=metal
        p.inputs["Roughness"].default_value=rough
        if emission:
            p.inputs["Emission Color"].default_value=(*rgb,1)
            p.inputs["Emission Strength"].default_value=emission
        if name=="SedanExterior":
            p.inputs["Coat Weight"].default_value=.75
            p.inputs["Coat Roughness"].default_value=.16
            tex=mat.node_tree.nodes.new("ShaderNodeTexNoise")
            tex.inputs["Scale"].default_value=170
            bump=mat.node_tree.nodes.new("ShaderNodeBump")
            bump.inputs["Distance"].default_value=.000028
            bump.inputs["Strength"].default_value=.12
            mat.node_tree.links.new(tex.outputs["Fac"],bump.inputs["Height"])
            mat.node_tree.links.new(bump.outputs["Normal"],p.inputs["Coat Normal"])
        return mat
    return {"paint":make("SedanExterior",(.025,.058,.105),.66,.25),
            "gap":make("Panel reveal",(.009,.012,.015),.05,.58),
            "intake":make("Intake graphite",(.035,.044,.052),.31,.40),
            "metal":make("Satin aluminium",(.34,.41,.45),.87,.24),
            "lamp":make("Headlamp graphite",(.026,.041,.057),.64,.18),
            "optic":make("Projector crystal",(.19,.30,.39),.65,.12),
            "led":make("Daylight LED",(.83,.94,1.0),.25,.19,.8),
            "red":make("Tail lamp ruby",(.31,.008,.012),.40,.19),
            "tail":make("Tail light guide",(.83,.019,.018),.24,.17,.42),
            "amber":make("Amber reflector",(.69,.145,.014),.31,.23),
            "under":make("Underbody graphite",(.027,.031,.034),.12,.69)}


class Skin:
    def __init__(self,name):
        self.name=name
        self.verts=[]
        self.index={}
        self.faces=[]
        self.slots=[]
        self.smooth=[]
        self.normals={}

    def face(self,coords,material,aim,smooth=True,normal_at=None):
        pts=[Vector(p) for p in coords]
        loop=[]
        for p in pts:
            key=tuple(round(v,6) for v in p)
            if key not in self.index:
                self.index[key]=len(self.verts); self.verts.append(tuple(p))
            i=self.index[key]
            if i not in loop: loop.append(i)
        if len(loop)<3: return
        points=[Vector(self.verts[i]) for i in loop]
        n=geometry.normal(points)
        if n.length_squared<.01: return
        if n.dot(Vector(aim))<0: loop.reverse()
        if normal_at:
            self.normals[len(self.faces)]=[normal_at(*self.verts[i]) for i in loop]
        self.faces.append(loop);self.slots.append(material);self.smooth.append(smooth)

    def grid(self,us,vs,point,material,aim,smooth=True):
        rows=[[point(u,v) for u in us] for v in vs]
        for a,b in zip(rows,rows[1:]):
            for j in range(len(us)-1):
                self.face((a[j],a[j+1],b[j+1],b[j]),material,aim,smooth)

    def build(self,parent,mats,pivot=(0,0,0)):
        m=bpy.data.meshes.new(self.name)
        pivot=Vector(pivot)
        m.from_pydata([Vector(v)-pivot for v in self.verts],[],self.faces)
        names=list(dict.fromkeys(self.slots))
        if "paint" in names: names.remove("paint");names.insert(0,"paint")
        for name in names: m.materials.append(mats[name])
        m.polygons.foreach_set("material_index",[names.index(i) for i in self.slots])
        m.polygons.foreach_set("use_smooth",self.smooth)
        m.update()
        if self.normals:
            normals=[(0,0,0)]*len(m.loops)
            for i,custom in self.normals.items():
                for l,n in zip(m.polygons[i].loop_indices,custom): normals[l]=n
            m.normals_split_custom_set(normals)
        o=bpy.data.objects.new(self.name,m)
        bpy.context.collection.objects.link(o);o.parent=parent
        o.shape_key_add(name="Basis")
        damage=o.shape_key_add(name="SalvageDamage")
        for vert in damage.data:
            x,y,z=vert.co+pivot
            dent=math.exp(-((x+.56)/.47)**2-((y+1.92)/.50)**2)
            vert.co.x+=.145*dent
            vert.co.y+=.255*dent
            vert.co.z-=.143*dent
            if self.name=="HoodPanel":
                vert.co.z+=.056*math.sin(9*x+4*y)*math.exp(-((y+1.64)/.50)**2)*(max(0,1-(x/.8)**2))
        return o


HEIGHT=[(NOSE,.858),(-1.72,.886),(-1.49,.930),(-1.18,.967),(-.795,1.018),
        (.235,1.035),(1.239,1.047),(1.62,1.038),(1.92,1.008),(TAIL,.953)]
WIDTH=[(NOSE,.884),(-1.72,.897),(-1.419,.915),(-.91,.894),(-.13,.893),
       (.67,.899),(1.401,.915),(1.82,.905),(TAIL,.858)]
BELT=[(NOSE,.811),(-1.419,.794),(-.795,.779),(.235,.791),(1.239,.780),(1.70,.789),(TAIL,.77)]
ROWS=[0,.028,.058,.084,.112,.16,.22,.32,.46,.61,.68,.72,.75,.77,.79,.80,.82,.835,.857,.871,.90,.94,.974,1]


def arch_floor(y):
    d=min(abs(y-FRONT_AXLE),abs(y-REAR_AXLE))
    return .215+.521*math.sqrt(max(0,1-(d/.374)**2))


def side_width(y,t):
    w=smooth_profile(y,WIDTH)
    belt=smooth_profile(y,BELT)
    profile=[(0,w-.052),(.028,w-.040),(.058,w-.023),(.084,w-.014),(.112,w-.015),
             (.16,w-.038),(.22,w-.044),(.32,w-.045),(.46,w-.039),(.61,w-.028),
             (.72,w-.012),(.80,w-.005),(.835,w-.009),(.857,w-.003),(.871,w),
             (.90,w-.008),(.94,w-.032),(.974,mix(w,belt,.67)),(1,belt)]
    return smooth_profile(t,profile)


def side_xyz(y,z,sign,depth=0):
    t=max(0,min(1,(z-.215)/(smooth_profile(y,HEIGHT)-.215)))
    for handle_y,handle_z in ((.055,.851),(1.045,.869)):
        depth+=.025*math.exp(-((y-handle_y)/.128)**2-((z-handle_z)/.052)**2)
    w=side_width(y,t)
    # Press the arch crown outboard of the tyre sidewall. The shoulder remains
    # the widest part of the car and the roll fades into the quarter panel.
    for axle in (FRONT_AXLE,REAR_AXLE):
        dy=(y-axle)/.378
        if abs(dy)<=1:
            crest=.215+.521*math.sqrt(max(0,1-dy*dy))
            w+=(.907-w)*math.exp(-((z-crest)/.065)**2)*max(0,1-dy*dy)**.65
    return (sign*(w-depth),y,z)


def side_edge(y,t,sign,depth=0,door=False):
    z=mix(.215,smooth_profile(y,HEIGHT),t)
    return side_xyz(y,max(arch_floor(y),z,.295 if door else .215),sign,depth)


def seam(number,t):
    if number==0: return NOSE
    if number==1: return smooth_profile(t,[(0,-.875),(.23,-.902),(.58,-.898),(1,-.795)])
    if number==2: return mix(.130,.235,t)
    if number==3: return smooth_profile(t,[(0,.844),(.18,.883),(.35,.967),(.54,1.083),(.72,1.221),(1,1.239)])
    return TAIL


def door_gap_station(edge, level, direction):
    y = seam(edge, level)
    if edge in (0,4):
        return y
    # Offset normal to the sloping shut line in the side elevation.
    low, high = max(0,level-.001), min(1,level+.001)
    ya, yb = seam(edge,low), seam(edge,high)
    za = mix(.215,smooth_profile(ya,HEIGHT),low)
    zb = mix(.215,smooth_profile(yb,HEIGHT),high)
    return y + direction*.5*GAP*math.hypot(1,(yb-ya)/(zb-za))


def add_handles(skin,sign,y,z):
    # A shallow dark bowl and two wedge-shaped mounts sit behind a rounded pull.
    def ellipsoid(cy,cz,ry,rz,base,thick,mat):
        previous=None
        for t in seq(0,math.pi,9):
            r=max(.0003,math.sin(t))
            ring=[]
            for a in seq(0,math.tau,24)[:-1]:
                yy=cy+ry*r*math.cos(a); zz=cz+rz*r*math.sin(a)
                p=side_xyz(yy,zz,sign,-base-thick*math.cos(t))
                ring.append(p)
            if previous:
                for j in range(len(ring)):
                    k=(j+1)%len(ring)
                    mid=(Vector(previous[j])+Vector(ring[k]))/2
                    centre=Vector(side_xyz(cy,cz,sign,-base))
                    skin.face([previous[j],previous[k],ring[k],ring[j]],mat,mid-centre)
            previous=ring
    ellipsoid(y,z,.094,.029,.001,.0016,"gap")
    for d in (-.065,.067): ellipsoid(y+d,z+.004,.017,.012,.010,.013,"paint")
    ellipsoid(y,z+.009,.090,.012,.016,.008,"paint")


def sides(body,doors):
    for sign,tag in ((1,"L"),(-1,"R")):
        for i in range(4):
            door=i in (1,2)
            owner=doors[("F" if i==1 else "R")+tag] if door else body
            def panel(u,t):
                a=door_gap_station(i,t,1)
                b=door_gap_station(i+1,t,-1)
                return side_edge(mix(a,b,u),t,sign,door=door)
            def yz(u,t):
                a=door_gap_station(i,t,1)
                b=door_gap_station(i+1,t,-1)
                y=mix(a,b,u)
                return Vector((y,mix(.215,smooth_profile(y,HEIGHT),t)))
            def height(p):
                return p.y-max(arch_floor(p.x),.295 if door else .215)
            def surface_normal(x,y,z):
                e=.0003
                dy=(side_xyz(y+e,z,sign)[0]-side_xyz(y-e,z,sign)[0])/(2*e)
                dz=(side_xyz(y,z+e,sign)[0]-side_xyz(y,z-e,sign)[0])/(2*e)
                return Vector((sign,-sign*dy,-sign*dz)).normalized()
            # Clip each sheet cell to the true arch and sill instead of folding
            # all rows beneath them onto the same edge.
            us=seq(0,1,56)
            grid=[[yz(u,t) for u in us] for t in ROWS]
            for low,high in zip(grid,grid[1:]):
                for j in range(len(us)-1):
                    quad=[low[j],low[j+1],high[j+1],high[j]]
                    points=[]
                    for a,b in zip(quad,quad[1:]+quad[:1]):
                        ha,hb=height(a),height(b)
                        if ha>=0: points.append(a)
                        if (ha<0)!=(hb<0):
                            left,right=a,b
                            for _ in range(17):
                                mid=(left+right)*.5
                                if (height(mid)<0)==(ha<0):left=mid
                                else:right=mid
                            points.append((left+right)*.5)
                    owner.face([side_xyz(p.x,p.y,sign) for p in points],"paint",(sign,0,0),normal_at=surface_normal)
            for end in (0,1):
                if (i==0 and end==0) or (i==3 and end==1):continue
                def returned(depth,t):
                    x,y,z=panel(end,t)
                    return (x-sign*depth,y,z)
                owner.grid([0,.008,.017],ROWS,returned,"paint",(0,1 if end else -1,0),False)
            if door:
                def bottom(u,d):
                    x,y,z=panel(u,0)
                    return (x-sign*d,y,z-.0006*d/.015)
                owner.grid(seq(0,1,40),[0,.015],bottom,"gap",(0,0,-1))
                add_handles(owner,sign,.055 if i==1 else 1.045,.851 if i==1 else .869)
        # Door jamb/backing remains visible through the 3.5 mm shut gaps.
        body.grid(seq(-.951,1.281,85),ROWS,lambda y,t:side_edge(y,t,sign,.021),"gap",(sign,0,0))
        body.grid(seq(0,1,67),seq(.215,.2915,8),
                  lambda u,z:side_xyz(mix(seam(1,(z-.215)/.8),seam(3,(z-.215)/.8),u),z,sign),"paint",(sign,0,0))
        # Rolled arch hems and deep return onto the arch liner. Follow the
        # same ellipse as the sheet metal, including the lower arch ends.
        for axle in (FRONT_AXLE,REAR_AXLE):
            def rolled(a,d):
                y=axle-.374*math.cos(a)
                z=.215+.521*math.sin(a)
                return side_xyz(y,z,sign,d)
            for j in range(52):
                a,b=math.pi*j/52,math.pi*(j+1)/52
                radial=(0,math.cos((a+b)/2),-math.sin((a+b)/2))
                for u,v,mat in [(0,.009,"paint"),(.009,.053,"under"),(.053,.238,"under")]:
                    body.face([rolled(a,u),rolled(b,u),rolled(b,v),rolled(a,v)],mat,radial)
                # The rear wall of the tub sits inboard of both the tyre and
                # service brake, closing the sightline between the arch ends.
                pa,pb=rolled(a,.238),rolled(b,.238)
                back_a=(sign*.625,pa[1],pa[2])
                back_b=(sign*.625,pb[1],pb[2])
                body.face([pa,pb,back_b,back_a],"under",radial)
                body.face([back_a,back_b,(sign*.625,axle,.215)],"under",(sign,0,0),False)
        # Painted inner shoulder overlaps the A/B/C pillars and side glass.
        def shoulder(y,t):
            w=smooth_profile(y,BELT);z=smooth_profile(y,HEIGHT)
            return (sign*(w-.046*t),y,z-.013*t)
        body.grid(seq(-.795,1.239,48),[0,.25,1],shoulder,"paint",UP)


def face_y(x,z,front):
    station=NOSE if front else TAIL
    t=max(0,min(1,(z-.215)/(smooth_profile(station,HEIGHT)-.215)))
    w=side_width(station,t)
    r=min(1,abs(x)/w)
    if front:
        nose=-2.309+.014*max(0,(z-.215)/.65)**1.35
        return mix(nose,NOSE,(max(0,r-.34)/.66)**2.35)
    lip=2.421-.035*((z-.53)/.43)**2
    return mix(lip,TAIL,r**3.1)


def add_decks(body,hood,trunk):
    def fore(s,t):
        a=abs(s); station=mix(NOSE,-.795,t)
        nose_z=.793+.065*a*a
        y=mix(face_y(s*smooth_profile(NOSE,BELT),nose_z,True),-.955+.160*a**2.5,t)
        x=s*smooth_profile(station,BELT)
        z=smooth_profile(station,HEIGHT)-(.010*t*t+.065*(1-t)**2)*(1-a*a)
        z+=math.sin(math.pi*t)*(.016*(1-a*a)+.010*math.exp(-((a-.73)/.073)**2))
        return Vector((x,y,z))
    def aft(s,t):
        a=abs(s);station=mix(1.239,TAIL,t)
        x=s*smooth_profile(station,BELT)
        # Leave continuous metal under the entire lower backlight seal.
        if a<.887: ystart=1.685-.12*(a/.887)**2
        else: ystart=mix(1.565,1.239,(a-.887)/.113)
        y=mix(ystart,face_y(s*smooth_profile(TAIL,BELT),.953,False),t)
        z=smooth_profile(station,HEIGHT)-.003*(1-t)*(1-a*a)
        z+=.018*math.sin(math.pi*t)*(1-a*a)
        z+=.026*math.exp(-((t-.906)/.075)**2)*(1-a**4)*min(1,(1-t)/.04)
        return Vector((x,y,z))
    for base_surface,part,limit,lo,hi in [(fore,hood,.869,.035,.990),(aft,trunk,.863,.024,.963)]:
        dt=.00145 if part is hood else .0022
        ds=.00225
        # Parametric metres vary over the curved deck, especially near the tail.
        # Scale each cut edge by its perpendicular surface metric.
        def surface(s,t):
            es = abs(s)-limit
            t_edge = lo if abs(t-lo)<abs(t-hi) else hi
            et = t-t_edge
            cut_side = abs(abs(es)-ds)<1e-6
            cut_end = abs(abs(et)-dt)<1e-6
            if cut_side or cut_end:
                u = math.copysign(limit,s) if cut_side else s
                v = t_edge if cut_end else t
                eps = .0001
                tangent_s = (base_surface(u+eps,v)-base_surface(u-eps,v))/(2*eps)
                tangent_t = (base_surface(u,v+eps)-base_surface(u,v-eps))/(2*eps)
                area = tangent_s.cross(tangent_t).length
                if cut_side:
                    s = math.copysign(limit+math.copysign(.5*GAP*tangent_t.length/area,es),s)
                if cut_end:
                    t = t_edge+math.copysign(.5*GAP*tangent_s.length/area,et)
            return base_surface(s,t)

        def plate(xs,ts,owner): owner.grid(xs,ts,surface,"paint",UP)
        segments=seq(-limit+ds,limit-ds,38)
        rows=seq(lo+dt,hi-dt,27)
        plate(segments,rows,part)
        # Independent edge returns, a dark inner skin and the continuous
        # reveal behind the panel leave the hinge free to open.
        perimeter=[(s,rows[0]) for s in segments]+[(segments[-1],t) for t in rows[1:]]
        perimeter += [(s,rows[-1]) for s in segments[-2::-1]]+[(segments[0],t) for t in rows[-2:0:-1]]
        inner=Vector((0,0,-.014))
        for (s,t),(u,v) in zip(perimeter,perimeter[1:]+perimeter[:1]):
            p,q=surface(s,t),surface(u,v)
            aim=(q-p).cross(inner)
            part.face([p,q,q+inner,p+inner],"paint",aim,False)
        part.grid(segments,rows,lambda s,t:surface(s,t)+inner,"under",(0,0,-1))
        for sign in [-1,1]:
            plate([sign*s for s in seq(limit+ds,1,10)],seq(0,1,35),body)
            body.grid([sign*(limit-.013),sign*(limit+.004)],seq(lo,hi,33),
                      lambda s,t:surface(s,t)+Vector((0,0,-.018)),"gap",UP)
        for a,b in [(0,lo-dt),(hi+dt,1)]:
            plate(seq(-limit-ds,limit+ds,42),seq(a,b,3),body)
        for t in (lo,hi):
            body.grid(seq(-limit,limit,41),[t-.006,t+.006],lambda s,q:surface(s,q)+Vector((0,0,-.018)),"gap",UP)
    # Underfloor and sill hems stop short of wheel and engine service openings.
    body.grid(seq(-.66,.66,3),seq(-.905,1.89,24),
              lambda x,y:(x,y,.215-.017*(1-(x/.66)**2)),"under",(0,0,-1))
    for sign in (-1,1):
        for lo,hi in [(NOSE,FRONT_AXLE-.374),(FRONT_AXLE+.374,REAR_AXLE-.374),(REAR_AXLE+.374,TAIL)]:
            body.grid(seq(lo,hi,26),[0,1],lambda y,t:(sign*mix(side_width(y,0),.66,t),y,
                      mix(.215,.208,t)),"under",(0,0,-1))

def in_polygon(p,poly):
    x,z=p; contained=False
    for a,b in zip(poly,poly[1:]+poly[:1]):
        if (a[1]>z)!=(b[1]>z) and x<(b[0]-a[0])*(z-a[1])/(b[1]-a[1])+a[0]:
            contained=not contained
    return contained


def sample_loop(poly,step):
    out=[]
    for a,b in zip(poly,poly[1:]+poly[:1]):
        a,b=Vector(a),Vector(b)
        count=max(1,math.ceil((b-a).length/step))
        out.extend([tuple(a.lerp(b,j/count)) for j in range(count)])
    return out


def fascia(skin,front):
    station=NOSE if front else TAIL
    ztop=smooth_profile(station,HEIGHT)
    side=-1 if front else 1
    aim=Vector((0,side,0))
    def surf(x,z,d=0):
        return Vector((x,face_y(x,z,front)-side*d,z))
    def mirror(poly,sign):return [(x*sign,z) for x,z in poly]
    sidewall=[(side_width(station,t),mix(.215,ztop,t)) for t in ROWS]
    crown=[(s*side_width(station,1),.793+.065*s*s) for s in seq(1,-1,42)[1:-1]] if front else []
    outline=sidewall+crown+[(-x,z) for x,z in reversed(sidewall)]
    features=[]
    if front:
        features.append(("grille",[(-.388,.738),(.388,.738),(.476,.666),(.510,.609),
                                   (.450,.340),(.398,.302),(-.398,.302),(-.450,.340),(-.510,.609),(-.476,.666)]))
        for sign in [-1,1]:
            features.append(("intake",mirror([(.498,.331),(.548,.462),(.769,.494),(.797,.466),
                                              (.775,.309),(.739,.296),(.526,.302)],sign)))
            features.append(("head",mirror([(.409,.747),(.527,.768),(.686,.795),(.790,.820),
                                            (.830,.817),(.849,.781),(.847,.737),(.799,.699),
                                            (.646,.650),(.536,.636),(.480,.664)],sign)))
    else:
        features.append(("plate",[(-.288,.714),(.288,.714),(.321,.689),(.300,.554),(.273,.540),
                                  (-.273,.540),(-.300,.554),(-.321,.689)]))
        for sign in [-1,1]:
            features.append(("tail",mirror([(.335,.873),(.395,.908),(.604,.922),(.763,.934),(.803,.899),
                                            (.811,.842),(.724,.803),(.560,.794),(.437,.811)],sign)))
    # Tessellate a continuous painted fascia round explicitly constrained
    # openings. Intermediate vertices retain the curvature across wide spans.
    verts=[]; edges=[]
    for path in [outline]+[p for _,p in features]:
        ring=sample_loop(path,.031)
        n=len(verts)
        edges.extend((n+j,n+(j+1)%len(ring)) for j in range(len(ring)))
        verts.extend(ring)
    for x in seq(-.84,.84,43):
        for z in seq(.216,ztop-.001,19):
            if in_polygon((x,z),outline) and not any(in_polygon((x,z),p) for _,p in features):
                verts.append((x,z))
    co,_,faces,*_=geometry.delaunay_2d_cdt([Vector(v) for v in verts],edges,[],0,.000001)
    def exterior_normal(x,y,z):
        e=.0004
        dx=(face_y(x+e,z,front)-face_y(x-e,z,front))/(2*e)
        dz=(face_y(x,z+e,front)-face_y(x,z-e,front))/(2*e)
        return Vector((-side*dx,side,-side*dz)).normalized()
    for f in faces:
        tri=[co[i] for i in f];mid=sum(tri,Vector((0,0)))/len(tri)
        if in_polygon(mid,outline) and not any(in_polygon(mid,p) for _,p in features):
            skin.face([surf(p.x,p.y) for p in tri],"paint",aim,normal_at=exterior_normal)
    def face_ring(original,settings):
        # The first ring is exactly the cut boundary in the painted skin.
        pts=[Vector(p) for p in sample_loop(original,.024)]
        centre=sum(pts,Vector((0,0)))/len(pts)
        old=None
        for scale,depth,mat in settings:
            ring=[surf(*(centre+(p-centre)*scale),depth) for p in pts]
            if old:
                for j in range(len(ring)):
                    k=(j+1)%len(ring)
                    inward=surf(*centre,depth)-(old[j]+old[k])*.5
                    skin.face([old[j],old[k],ring[k],ring[j]],mat,aim+inward.normalized()*.76)
            old=ring
        # A gridded back conforms to the same fascia arc as the lip and optics.
        backdepth=settings[-1][1]; scale=settings[-1][0]
        last=None
        for r in (1,.75,.45,.20,.0005):
            ring=[surf(*(centre+(p-centre)*scale*r),backdepth) for p in pts]
            if last:
                for j in range(len(ring)):
                    k=(j+1)%len(ring)
                    skin.face([last[j],last[k],ring[k],ring[j]],settings[-1][2],aim)
            last=ring
        skin.face(last,settings[-1][2],aim)
    def cross_at(z,poly):
        xx=[]
        for a,b in zip(poly,poly[1:]+poly[:1]):
            if min(a[1],b[1])<=z<max(a[1],b[1]):
                xx.append(mix(a[0],b[0],(z-a[1])/(b[1]-a[1])))
        return min(xx),max(xx)
    def blade(xa,xb,z,depth,section,mat):
        old=None
        for x in seq(xa,xb,max(3,math.ceil(abs(xb-xa)/.035))):
            seat=depth+(.016*max(0,1-(x/.51)**2) if front and xa<0<xb else 0)
            ring=[surf(x,z+h,seat+d) for d,h in section]
            if old:
                for j in range(len(ring)):
                    k=(j+1)%len(ring);mid=(ring[k]+old[j])/2
                    normal=mid-surf(mid.x,z,depth+sum(a[0] for a in section)/len(section))
                    skin.face([old[j],old[k],ring[k],ring[j]],mat,normal,False)
            else: skin.face(ring,mat,(-1,0,0),False)
            old=ring
        skin.face(old,mat,(1,0,0),False)
    def light_path(path,width,depth,mat):
        # Raised rectangular light guide with a bright face and satin return.
        points=[]
        for a,b in zip(path,path[1:]):
            n=max(1,math.ceil(math.dist(a,b)/.025))
            points.extend([Vector(a).lerp(Vector(b),j/n) for j in range(n)])
        points.append(Vector(path[-1]))
        old=None
        for j,p in enumerate(points):
            direction=(points[min(len(points)-1,j+1)]-points[max(0,j-1)]).normalized()
            n=Vector((-direction.y,direction.x))*width*.5
            ring=[surf(*(p+n),depth),surf(*(p-n),depth),surf(*(p-n),depth+.006),surf(*(p+n),depth+.006)]
            if old:
                skin.face([old[0],old[1],ring[1],ring[0]],mat,aim)
                skin.face([old[1],old[2],ring[2],ring[1]],mat,aim*.2-Vector((n.x,0,n.y)),False)
                skin.face([old[0],ring[0],ring[3],old[3]],mat,aim*.2+Vector((n.x,0,n.y)),False)
            old=ring
    def projector(x,z,rx,rz):
        previous=None
        for factor,d,mat in [(1,.022,"lamp"),(.94,.016,"metal"),(.80,.017,"metal"),
                              (.76,.024,"lamp"),(.62,.025,"optic"),(.39,.016,"optic"),(.04,.012,"optic")]:
            ring=[surf(x+rx*factor*math.cos(a),z+rz*factor*math.sin(a),d) for a in seq(0,math.tau,28)[:-1]]
            if previous:
                for j in range(len(ring)):
                    k=(j+1)%len(ring)
                    skin.face([previous[j],previous[k],ring[k],ring[j]],mat,aim)
            previous=ring
        skin.face(previous,"optic",aim)
    for kind,poly in features:
        sign=1 if sum(x for x,z in poly)>=0 else -1
        if kind=="grille":
            face_ring(poly,[(1,0,"metal"),(.987,-.0006,"metal"),(.965,.005,"metal"),
                            (.956,.012,"intake"),(.927,.095,"gap")])
            for z in (.352,.408,.466,.524,.582,.640,.697):
                lo,hi=cross_at(z,poly)
                blade(lo+.024,hi-.024,z,.025,[(0,.002),(.002,.006),(.011,.004),(.016,-.005),(.002,-.004)],"intake")
                if z in (.408,.524,.640,.697):
                    blade(lo+.028,hi-.028,z+.0037,.0245,[(0,0),(.002,.0018),(.004,0),(.002,-.001)],"metal")
            for x in (-.33,-.20,-.069,.069,.20,.33):
                light_path([(x,.327),(x,.708)],.011,.044,"intake")
            # A European-size plate plinth bridges the centre two grille rails.
            # Its mounting bosses and rolled rim project to the front datum.
            holder=[(-.252,.533),(.252,.533),(.260,.525),(.260,.445),(.252,.437),
                    (-.252,.437),(-.260,.445),(-.260,.525)]
            face_ring(holder,[(1,.039,"gap"),(1,.019,"gap"),(.978,.016,"intake"),(.954,.0165,"intake")])
            for x in (-.211,.211):
                projector_ring=[surf(x+.005*math.cos(a),.487+.005*math.sin(a),.0162)
                                for a in seq(0,math.tau,14)[:-1]]
                skin.face(projector_ring,"metal",aim,False)
        elif kind=="intake":
            face_ring(poly,[(1,0,"paint"),(.970,.002,"intake"),(.926,.016,"intake"),(.869,.069,"gap")])
            for z in (.331,.365,.400,.435):
                lo,hi=cross_at(z,poly)
                blade(lo+.014,hi-.014,z,.022,[(0,0),(.005,.006),(.027,.004),(.032,-.005),(.005,-.003)],"intake")
        elif kind=="head":
            face_ring(poly,[(1,0,"gap"),(.963,.003,"metal"),(.940,.009,"lamp"),(.866,.038,"lamp")])
            projector(sign*.566,.705,.065,.045)
            projector(sign*.706,.738,.069,.045)
            light_path(mirror([(.446,.741),(.546,.751),(.647,.773),(.730,.792),(.810,.802),
                               (.824,.780)],sign),.013,.008,"led")
            light_path(mirror([(.480,.679),(.535,.655),(.610,.661)],sign),.006,.010,"led")
            light_path(mirror([(.766,.709),(.813,.731),(.822,.762)],sign),.009,.011,"amber")
            for j in range(3):
                x=.779+j*.013
                light_path(mirror([(x,.748),(x+.005,.778)],sign),.004,.020,"metal")
        elif kind=="tail":
            face_ring(poly,[(1,0,"gap"),(.972,.003,"gap"),(.943,.006,"red"),(.863,.018,"red")])
            light_path(mirror([(.376,.865),(.450,.875),(.612,.884),(.755,.903),(.778,.887)],sign),.014,.002,"tail")
            light_path(mirror([(.431,.838),(.565,.826),(.705,.839),(.771,.861)],sign),.010,.004,"tail")
            for j in range(5):
                x=.545+j*.038
                light_path(mirror([(x,.841),(x+.014,.870)],sign),.006,.010,"red")
        else:
            face_ring(poly,[(1,0,"paint"),(.944,.010,"paint"),(.901,.033,"under")])
            # Plain dark plate carrier, with a small actual rim.
            rect=[(-.228,.663),(.228,.663),(.231,.655),(.228,.578),(-.228,.578),(-.231,.584)]
            face_ring(rect,[(1,.021,"intake"),(.978,.018,"intake"),(.955,.021,"gap")])
    if not front:
        for sign in (-1,1):
            light_path(mirror([(.526,.392),(.645,.398),(.755,.422)],sign),.015,-.002,"red")
    # Lower lip returns under the bumper rather than presenting an open mesh.
    width=side_width(station,0)
    skin.grid(seq(-width,width,68),[0,1],
              lambda x,t: (x,face_y(x,.215,front)-side*.110*t,.215-.008*t),"under",(0,0,-1))


def build_body(root):
    mats=materials()
    shell=Skin("BodyShell")
    doors={key:Skin("Door_"+key) for key in ("FL","FR","RL","RR")}
    hood=Skin("HoodPanel")
    trunk=Skin("TrunkPanel")
    sides(shell,doors)
    add_decks(shell,hood,trunk)
    fascia(shell,True);fascia(shell,False)
    shell.build(root,mats)
    for panel in doors.values(): panel.build(root,mats)
    trunk.build(root,mats)
    hinge=bpy.data.objects.new("HoodHinge",None)
    bpy.context.collection.objects.link(hinge);hinge.parent=root
    hinge.location=(0,-.948,1.004)
    hood.build(hinge,mats,hinge.location)
