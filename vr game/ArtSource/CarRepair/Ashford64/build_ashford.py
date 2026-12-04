"""Build the Ashford 64 study in metres. Each collection is an independent assembly.
Source axes in the design functions are lateral, longitudinal (positive forward), height.
Run in Blender 4.2 with --python make.py -- OUTPUT_DIRECTORY.
"""
import bpy, bmesh, math, sys, json, struct
from pathlib import Path
from mathutils import Vector
from math import sin,cos,pi,sqrt
import numpy as np
out=Path(sys.argv[-1]); out.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
# Hex swatches are sRGB; Blender stores linear colour.
palette={
 'Oxide red enamel':('883d32',.24,.36),'Claret edge':('512d2a',.25,.43),
 'Polished aluminium':('c6c5b9',.83,.24),'Satin steel':('868884',.58,.35),
 'Charcoal':('27282a',.12,.57),'Tyre':('262627',.02,.78),
 'Steel wheel':('6f746e',.53,.37),'Cabin glass':('879fa2',.1,.14),
 'Headlamp glass':('dddcca',.31,.22),'Lamp reflector':('bfc1b8',.86,.18),
 'Amber':('df922b',.2,.31),'Ruby':('8e2920',.2,.29),
 'Bay steel':('514c45',.42,.48),'Upholstery':('5c5045',.01,.75),
 'Seat piping':('817364',.02,.63),'Block iron':('454a4a',.48,.50),'Cover green':('495e58',.40,.37)}
mats={}
for name,(hexcode,metal,rough) in palette.items():
    col=[int(hexcode[k:k+2],16)/255 for k in (0,2,4)]
    lin=[v/12.92 if v<=.04045 else ((v+.055)/1.055)**2.4 for v in col]
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    bs=mat.node_tree.nodes['Principled BSDF'];bs.inputs['Base Color'].default_value=(*lin,1)
    bs.inputs['Metallic'].default_value=metal;bs.inputs['Roughness'].default_value=rough
    if name=='Cabin glass':bs.inputs['Alpha'].default_value=.34
    mat.diffuse_color=(*lin,.34 if name=='Cabin glass' else 1);mats[name]=mat
groups={};group=None
def use(name):
    global group
    group=name
    if name not in groups:
        c=bpy.data.collections.new(name);bpy.context.scene.collection.children.link(c);groups[name]=c
def pt(p):return (p[0],-p[1],p[2])
def geo(name,v,faces,mat,smooth=True):
    mesh=bpy.data.meshes.new(name);mesh.from_pydata([pt(p) for p in v],[],faces)
    bm=bmesh.new();bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.000008)
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(mesh);bm.free()
    mesh.materials.append(mats[mat])
    for p in mesh.polygons:p.use_smooth=smooth
    mesh.update();mesh.set_sharp_from_angle(angle=math.radians(42))
    ob=bpy.data.objects.new(name,mesh);groups[group].objects.link(ob);return ob
def grid(name,rows,back,mat):
    nr,nc=len(rows),len(rows[0]);v=[p for row in rows for p in row];off=len(v)
    v+= [back(p) for p in v];faces=[]
    for i in range(nr-1):
        for j in range(nc-1):
            n=i*nc+j;face=(n,n+nc,n+nc+1,n+1);faces.extend([face,tuple(id+off for id in reversed(face))])
    boundary=list(range(nc))+[i*nc+nc-1 for i in range(1,nr)]+list(range(off-2,off-nc-1,-1))+[i*nc for i in range(nr-2,0,-1)]
    for j,n in enumerate(boundary):
        k=boundary[(j+1)%len(boundary)];faces.append((n,k,k+off,n+off))
    return geo(name,v,faces,mat)
def sweep(name,rings,mat):
    n=len(rings[0]);faces=[tuple(reversed(range(n)))]
    for k in range(len(rings)-1):
        for j in range(n):
            t=k*n+j;q=k*n+(j+1)%n;faces.append((t,q,q+n,t+n))
    faces.append(tuple(range((len(rings)-1)*n,len(rings)*n)))
    return geo(name,[p for ring in rings for p in ring],faces,mat)
def tube(name,points,r,mat,n=10):
    p=[Vector(a) for a in points];rings=[]
    for i,c in enumerate(p):
        axis=(p[min(i+1,len(p)-1)]-p[max(0,i-1)]).normalized()
        u=axis.cross(Vector((0,0,1)) if abs(axis.z)<.9 else Vector((0,1,0))).normalized();v=axis.cross(u)
        rings.append([c+r*(cos(j*2*pi/n)*u+sin(j*2*pi/n)*v) for j in range(n)])
    return sweep(name,rings,mat)
def box(name,center,size,mat,bevel=.009):
    bpy.ops.mesh.primitive_cube_add(size=1,location=pt(center));o=bpy.context.object;o.name=name
    o.dimensions=(size[0],size[1],size[2]);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    for c in list(o.users_collection):c.objects.unlink(o)
    groups[group].objects.link(o);o.data.materials.append(mats[mat])
    if bevel:
        mod=o.modifiers.new('Rounded edge','BEVEL');mod.width=bevel;mod.segments=3
        bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=mod.name)
        o.data.set_sharp_from_angle(angle=.70)
    return o
def seq(a,b,n):return [a+(b-a)*i/n for i in range(n+1)]
def interp(d,x,y):return float(np.interp(d,x,y))
def width(d):return interp(d,[-2.16,-1.80,-1.20,.6,1.48,2.09],[.765,.825,.842,.840,.837,.801])
def shoulder(d):return interp(d,[-2.16,-1.25,.68,1.35,2.09],[.824,.906,.944,.908,.850])
def ease(value):
    t=max(0.0,min(1.0,value))
    return t*t*(3-2*t)

# The last section of each wing follows the outside of the removable lamp bezel.
lamp_x,lamp_z,brow_radius=.666,.700,.169
brow_angle=math.radians(136)
wing_tip=2.109

def nose_blend(d):
    return ease((d-1.44)/(wing_tip-1.44))

def seam(d):
    outer=.626-.041*ease((d-.707)/1.15)
    return outer+(lamp_x+brow_radius*cos(brow_angle)-outer)*nose_blend(d)

def hood_edge(d):
    line=.966-.056*ease((d-.707)/1.18)
    return line+(lamp_z+brow_radius*sin(brow_angle)-line)*nose_blend(d)


def arch(d):
    nearest=min(abs(d-1.34),abs(d+1.34));r=.383
    if nearest<r:return .333+sqrt(max(0,r*r-nearest*nearest))
    return .302
def side(s,d,t):
    h=arch(d)+(shoulder(d)-arch(d))*t
    return (s*(width(d)+interp(t,[0,.11,.54,.61,.68,.91,1],[-.043,-.022,.006,.009,.001,-.003,-.018])),d,h)
def side_piece(s,a,b,name):
    ds=sorted(set(seq(a,b,max(9,int((b-a)*22)))+[d for axle in (-1.34,1.34) for ang in seq(0,pi,36) for d in [axle+.383*cos(ang)] if a<d<b]))
    rows=[[side(s,d,t) for t in (0,.11,.54,.61,.68,.91,1)] for d in ds]
    grid(name,rows,lambda p:(p[0]-s*.012,p[1],p[2]),'Oxide red enamel')
    strip=[(s*(width(d)+.007),d,.658+.018*cos((d+.4)*1.6)) for d in ds]
    strip=[p for p in strip if p[2]>arch(p[1])+.018]
    for i in range(len(strip)-1):
        if strip[i+1][1]-strip[i][1]<.11:tube('Belt moulding',strip[i:i+2],.004,'Polished aluminium',6)
    for axle in (-1.34,1.34):
        dp=[d for d in ds if abs(d-axle)<=.383 and arch(d)>.333]
        if len(dp)>2:
            ring=[side(s,d,0) for d in dp]
            grid('Rolled arch lip',[[(x,d,h),(x-s*.032,d,h-.001)] for x,d,h in ring],lambda p:(p[0],p[1],p[2]+.006),'Claret edge')
def wing_skin(s,d,v):
    """Transverse section from the bonnet shut line, over the crown, to the wheel lip."""
    blend=nose_blend(d)
    shoulder_x=width(d)+.011+.020*sin(pi*max(0,min(1,(d-.707)/(wing_tip-.707))))
    shoulder_z=shoulder(d)-.055
    if v<=.5:
        t=v*2
        theta=t*pi/2
        start=.626-.041*ease((d-.707)/1.15)
        x=start+(shoulder_x-start)*sin(theta)
        inner=.966-.056*ease((d-.707)/1.18)
        h=shoulder_z+(inner-shoulder_z)*cos(theta)+.044*sin(pi*t)**2
        angle=brow_angle+(0-brow_angle)*t
    else:
        t=(v-.5)*2
        x=shoulder_x-.061*t**2+.006*sin(pi*t)**2
        h=shoulder_z+(arch(d)-shoulder_z)*t
        angle=-math.radians(105)*t
    target_x=lamp_x+brow_radius*cos(angle)
    target_h=lamp_z+brow_radius*sin(angle)
    x=x+(target_x-x)*blend
    h=h+(target_h-h)*blend
    # At the A-pillar the skin must meet the existing front door and scuttle.
    join=ease((d-.707)/.24)
    if join<1:
        if v<=.5:
            t=v*2
            edge=side(s,d,1)
            ox=interp(t,[0,.19,.58,.83,1],[seam(d),seam(d)+.016,width(d)-.075,width(d)-.037,abs(edge[0])])
            oh=interp(t,[0,.19,.58,.83,1],[hood_edge(d),hood_edge(d)+.009,shoulder(d)+.029,shoulder(d)+.021,edge[2]])
        else:
            ox,_,oh=side(s,d,2*(1-v))
            ox=abs(ox)
        x=ox+(x-ox)*join
        h=oh+(h-oh)*join
    return s*x,d,h

def build_wing(s):
    axle=1.34
    samples=sorted(set(seq(.707,wing_tip,30)+[axle+.383*cos(a) for a in seq(0,pi,22)]))
    rows=[[wing_skin(s,d,v) for v in seq(0,1,22)] for d in samples]
    grid('Drawn wing skin',rows,lambda p:(p[0]-s*.005,p[1],p[2]-.005),'Oxide red enamel')
    # Continue the door moulding over the wheel opening and let it end behind the bezel.
    trim=[]
    for d in seq(.714,2.01,38):
        t=(d-.707)/(wing_tip-.707)
        target=.658+.018*cos((d+.4)*1.6)+.104*sin(pi*t)**1.5
        upper,lower=.5,1.0
        for _ in range(14):
            mid=(upper+lower)/2
            if wing_skin(s,d,mid)[2]>target:upper=mid
            else:lower=mid
        x,_,h=wing_skin(s,d,(upper+lower)/2)
        trim.append((x+s*.002,d,h))
    tube('Wing belt moulding',trim,.003,'Polished aluminium',8)
    wheel_lip=[wing_skin(s,d,1) for d in samples if abs(d-axle)<=.383]
    grid('Turned wheel rim',[[(x,d,h),(x-s*.025,d,h+.003)] for x,d,h in wheel_lip],
         lambda p:(p[0],p[1],p[2]+.004),'Claret edge')
    grid('Bonnet flange',[[(s*seam(d),d,hood_edge(d)-.008),
                           (s*(seam(d)-.018),d,hood_edge(d)-.031)] for d in seq(.725,2.035,42)],
         lambda p:(p[0],p[1],p[2]-.005),'Claret edge')
    for d in (.84,1.63,1.97):
        x=s*(seam(d)-.014)
        tube('Wing bolt',[(x,d,hood_edge(d)-.028),(x,d,hood_edge(d)-.023)],.005,'Satin steel',6)
    # Below the lamp the outer pressing turns back towards the bumper, closing
    # the side of the nose while leaving the removable lens carrier clear.
    skirt=[]
    for depth in seq(axle+.384,wing_tip,32):
        t=(depth-axle-.384)/(wing_tip-axle-.384)
        x,_,top=wing_skin(s,depth,1)
        drop=ease(t/.23)
        bottom=top+(.338+.035*t-top)*drop-.006
        skirt.append([(x,depth,top-.0004),
                      (s*(abs(x)+.043*t),depth-.012*t,top+(bottom-top)*.32),
                      (s*(abs(x)+.080*t),depth-.029*t,top+(bottom-top)*.72),
                      (s*(abs(x)+.104*t),depth-.039*t,bottom)])
    grid('Lower wing return',skirt,lambda p:(p[0]-s*.006,p[1],p[2]),'Oxide red enamel')
    # The painted return travels with the wing; the bright bezel and lens travel with the grille.
    profile=[(.169,wing_tip),(.167,2.122),(.161,2.129),(.153,2.131),
             (.150,2.127),(.150,2.097),(.155,2.097),(.155,2.119),(.161,2.117),(.164,wing_tip)]
    count=72
    verts=[(s*(lamp_x+r*cos(a)),depth,lamp_z+r*sin(a)) for r,depth in profile for a in seq(0,2*pi,count)[:-1]]
    faces=[]
    for i in range(len(profile)):
        for j in range(count):
            k=(j+1)%count;n=(i+1)%len(profile)
            faces.append((i*count+j,i*count+k,n*count+k,n*count+j))
    geo('Drawn lamp opening',verts,faces,'Oxide red enamel')

for s,g in [(-1,'Wing L'),(1,'Wing R')]:
    use(g)
    build_wing(s)


def hood(t,u,raised):
    # The leading edge bows forward in plan, then rolls down above the grille.
    # Both pressings take their four boundary curves from this same surface.
    d=.707+1.438*t-.067*t**3*u*u
    x=u*(seam(d)-.006)
    cross=1-u*u
    height=hood_edge(d)
    spine=.005*(1-ease(abs(u)/.105))*sin(pi*t)**2
    base=height+spine+(.032+.062*sin(pi*t*.90)**1.4)*cross+.011*sin(pi*t)*cross**2
    # A raised central pressing fades to zero before all four mating edges.
    crown=0
    if raised:
        lateral=max(0,min(1,(.65-.26*t-abs(u))/.14))
        end=min(1,t/.14,(1-t)/.12)
        crown=.086*(lateral*lateral*(3-2*lateral))*max(0,end*end*(3-2*end))
    return x,d,base+crown
for raised,g in [(False,'Bonnet A'),(True,'Bonnet B')]:
    use(g)
    grid('Pressed bonnet outer',[[hood(t,u,raised) for u in seq(-1,1,48)] for t in seq(0,1,32)],lambda p:(p[0],p[1],p[2]-.012),'Oxide red enamel')
    for s in (-1,1):
        pts=[hood(t,s*(.81-.58*t),False) for t in seq(.04,.93,21)]
        tube('Underside stiffener',[(x,d,h-.022) for x,d,h in pts],.010,'Bay steel')
        x,d,h=hood(.045,s*.83,raised);box('Hinge backing plate',(x,d,h-.031),(.072,.084,.016),'Satin steel')
    for t in (.085,.92):
        tube('Inner transverse rib',[(x,d,h-.023) for x,d,h in [hood(t,u,False) for u in seq(-.76,.76,22)]],.011,'Bay steel')
use('Grille and lamps')
# The header follows the shared rolled front edge and tucks between the lamp openings.
rows=[]
for u in seq(-1,1,80):
    x,d,h=hood(1,u,False)
    tip_x=x*(1-.095*u**6)
    edge_d=2.148+.025*(1-u*u)
    low=.807+.002*u*u
    rows.append([(x,d+.005,h-.003),(x*.998,d+.010,h-.005),
                 ((x+tip_x)*.5,(d+edge_d)*.5+.003,(h+low)*.5),
                 (tip_x,edge_d,low)])
grid('Rolled front header',rows,lambda p:(p[0],p[1]-.002,p[2]-.004),'Oxide red enamel')
def grille_span(h):
    return lamp_x-sqrt(max(0,(brow_radius+.006)**2-(h-lamp_z)**2))

grid('Grille backing', [[(u*grille_span(h),2.102,h) for u in (-1,1)] for h in seq(.552,.806,32)],
     lambda p:(p[0],p[1]-.031,p[2]),'Charcoal')
for z in (.551,.806):
    tube('Face surround',[(u*grille_span(z),2.154+.009*(1-u*u),z) for u in seq(-1,1,20)],.008,'Polished aluminium')
for z in seq(.577,.78,5):
    tube('Bright horizontal blade',[(u*grille_span(z),2.145+.016*(1-u*u),z) for u in seq(-1,1,20)],.0085,'Polished aluminium',8)
for x in (-.41,-.21,0,.21,.41):box('Grille stay',(x,2.135,.681),(.013,.013,.233),'Satin steel',.003)
def lamp_ring(x,depth,h,profile,mat,name,n=64):
    rings=[[(x+r*cos(a),depth+u,h+r*sin(a)) for a in seq(0,2*pi,n)[:-1]] for r,u in profile]
    # Close the annular profile without end caps crossing the lens.
    verts=sum(rings,[]);faces=[]
    for i in range(len(rings)):
        j=(i+1)%len(rings)
        for k in range(n):
            l=(k+1)%n;faces.append((i*n+k,i*n+l,j*n+l,j*n+k))
    geo(name,verts,faces,mat)
for s in (-1,1):
    x=s*.666;z=.70
    lamp_ring(x,2.102,z,[(.146,-.009),(.147,.012),(.142,.026),(.130,.031),(.124,.020),(.124,-.009)],'Polished aluminium','Stepped bezel')
    tube('Headlamp bowl',[(x,2.096,z),(x,2.12,z)],.128,'Lamp reflector',64)
    rings=[[(x+r*cos(a),y,z+r*sin(a)) for a in seq(0,2*pi,64)[:-1]] for r,y in [(.126,2.120),(.126,2.127),(.107,2.137),(.075,2.146),(.035,2.151),(.004,2.153)]]
    sweep('Convex lens',rings,'Headlamp glass')
    for j in range(-7,8):
        xx=j*.015;hh=sqrt(.120**2-xx**2)
        tube('Prismatic flute',[(x+xx,2.129+.025*(1-(xx*xx+yy*yy)/(.126**2)),z+yy) for yy in seq(-hh,hh,8)],.0014,'Lamp reflector',5)
    box('Headlamp mounting ear',(s*.554,2.082,.695),(.169,.016,.026),'Charcoal',.004)
    box('Marker foot',(s*.43,2.105,.539),(.018,.041,.074),'Charcoal',.003)
    box('Marker carrier',(s*.549,2.120,.507),(.248,.020,.015),'Charcoal',.003)
    box('Amber marker',(x,2.139,.507),(.132,.035,.033),'Amber',.012)

# Passenger cell. Each door fills its own opening; the pillars stay with the shell.
def belt(d):return shoulder(d)-.004
def canopy_x(h):return .807-(h-.92)*.30
def glass_point(s,d,h):return (s*canopy_x(h),d,h)
def frame(s,outline):
    points=[glass_point(s,d,h) for d,h in outline]
    grid('Side glazing',[points[:2],points[3:1:-1]],lambda p:(p[0]-s*.004,p[1],p[2]),'Cabin glass')
    for i in range(4):
        a=points[i];b=points[(i+1)%4];tube('Glazing seal',[a,b],.011,'Charcoal',8)
        tube('Window brightwork',[(a[0]+s*.005,a[1],a[2]),(b[0]+s*.005,b[1],b[2])],.006,'Polished aluminium',8)
for s,side_id in [(-1,'L'),(1,'R')]:
    for rear,a,b in [(True,-1.111,-.206),(False,-.198,.699)]:
        use(('Rear door ' if rear else 'Front door ')+side_id)
        side_piece(s,a,b,'Door pressing')
        grid('Window sill',[[(s*(width(d)-.018),d,shoulder(d)),(s*.787,d,belt(d)-.005)] for d in seq(a,b,18)],lambda p:(p[0],p[1],p[2]-.018),'Oxide red enamel')
        if rear: outline=[(a+.012,belt(a)+.018),(b-.016,belt(b)+.018),(b-.020,1.373),(-.858,1.352)]
        else:outline=[(a+.014,belt(a)+.018),(.616,belt(b)+.018),(.283,1.352),(a+.014,1.374)]
        frame(s,outline);hd=a+.17
        box('Door handle plinth',(s*(width(hd)+.007),hd,.829),(.015,.123,.028),'Charcoal')
        tube('Pull handle',[(s*(width(hd)+.015),hd-.055,.829),(s*(width(hd)+.034),hd-.042,.834),(s*(width(hd)+.034),hd+.043,.834),(s*(width(hd)+.013),hd+.055,.829)],.008,'Polished aluminium')
        if not rear:
            tube('Mirror foot',[(s*.827,.491,.919),(s*.880,.482,.974),(s*.922,.476,.978)],.012,'Polished aluminium')
            box('Mirror housing',(s*.928,.468,.986),(.106,.053,.071),'Oxide red enamel',.022)
            box('Mirror face',(s*.928,.438,.986),(.092,.006,.057),'Polished aluminium',.011)
        box('Door trim',(s*.748,(a+b)/2,.677),(.026,b-a-.043,.386),'Upholstery',.026)
    use('Passenger cell')
    side_piece(s,-2.126,-1.121,'Rear quarter')
    grid('Quarter shoulder',[[(s*.611,d,shoulder(d)+.021),(s*(width(d)-.088),d,shoulder(d)+.026),side(s,d,1)] for d in seq(-2.126,-1.121,24)],lambda p:(p[0],p[1],p[2]-.013),'Oxide red enamel')
    tube('A pillar',[glass_point(s,.634,.939),glass_point(s,.294,1.368)],.034,'Oxide red enamel',12)
    tube('Centre pillar',[glass_point(s,-.202,.903),glass_point(s,-.202,1.391)],.026,'Claret edge',10)
    grid('Sail panel',[[glass_point(s,-1.304,.908),glass_point(s,-1.115,.919)],[glass_point(s,-.944,1.368),glass_point(s,-.861,1.365)]],lambda p:(p[0]-s*.021,p[1],p[2]),'Oxide red enamel')
    box('Rocker sill',(s*.744,-.205,.303),(.100,1.797,.084),'Claret edge',.025)
def roof(t,u):
    return (u*(.674-.018*(2*t-1)**2),-.957+1.26*t+.035*(2*t-1)*(1-u*u),1.370+.067*(1-u*u)+.026*sin(pi*t))
grid('Roof crown',[[roof(t,u) for u in seq(-1,1,24)] for t in seq(0,1,24)],lambda p:(p[0],p[1],p[2]-.025),'Oxide red enamel')
for s in (-1,1):
    tube('Rain gutter',[roof(t,s) for t in seq(0,1,24)],.008,'Polished aluminium')
def screen(front,t,u):
    roofpoint=roof(1 if front else 0,u)
    lower=(u*.793,(.626+.021*(1-u*u)) if front else (-1.32-.049*(1-u*u)),(.938 if front else .910)+.009*(1-u*u))
    return tuple(lower[i]*(1-t)+roofpoint[i]*t for i in range(3))
for front in (True,False):
    use('Windscreen' if front else 'Rear window')
    grid('Curved glazing',[[screen(front,t,u) for u in seq(-1,1,28)] for t in seq(0,1,10)],lambda p:(p[0],p[1]+(-.005 if front else .005),p[2]),'Cabin glass')
    for t in (0,1):tube('Screen seal',[screen(front,t,u) for u in seq(-1,1,28)],.012,'Charcoal')
    for s in (-1,1):tube('Screen side seal',[screen(front,t,s) for t in seq(0,1,12)],.011,'Charcoal')
use('Passenger cell')
grid('Scuttle',[[screen(True,0,u) for u in seq(-1,1,28)],[(u*.79,.697,.954+.011*(1-u*u)) for u in seq(-1,1,28)]],lambda p:(p[0],p[1],p[2]-.02),'Oxide red enamel')
for side in (-.44,.44):
    def on_screen(t,u):
        x,d,h=screen(True,t,u)
        return x,d+.009,h+.009
    tube('Wiper arm',[on_screen(.04,side+.06),on_screen(.105,side-.01),on_screen(.12,side-.18)],.007,'Satin steel')
    tube('Wiper blade',[on_screen(.135,side-.34),on_screen(.12,side-.18),on_screen(.108,side+.02)],.010,'Charcoal')
use('Deck lid')
grid('Boot lid',[[((.604+.009*t)*u,-2.122+t*(.753+.043*u*u),.85+.079*t+.028*(1-u*u)) for u in seq(-1,1,24)] for t in seq(0,1,20)],lambda p:(p[0],p[1],p[2]-.018),'Oxide red enamel')
use('Passenger cell')
box('Back panel',(0,-2.097,.597),(1.542,.057,.474),'Oxide red enamel',.035)
for s in (-1,1):
    x=s*.615
    box('Rear lamp bezel',(x,-2.136,.714),(.221,.030,.088),'Polished aluminium',.022)
    box('Stop lamp',(x,-2.155,.714),(.198,.021,.068),'Ruby',.015)
    for dx in seq(-.075,.075,6):box('Lens flute',(x+dx,-2.168,.715),(.003,.003,.052),'Claret edge',.001)
for sign in (-1,1):
    use('Rear bumper' if sign<0 else 'Front bumper')
    rings=[]
    for x in seq(-.827,.827,40):
        end=min(1,max(0,(abs(x)-.72)/.107))
        depth=sign*((2.149 if sign<0 else 2.188)-(.165 if sign<0 else .058)*end**2-.029*(x/.827)**2)
        h=.445+.015*end
        rings.append([(x,depth+sign*offset,h+dz) for offset,dz in ((-.037,-.039),(.010,-.044),(.030,-.026),(.032,.022),(.014,.042),(-.039,.039))])
    sweep('Rolled bumper',rings,'Polished aluminium')
    for x in (-.52,.52):box('Overrider',(x,sign*2.18,.453),(.057,.052,.114),'Charcoal',.012)
use('Cabin furnishings')
box('Floor pan',(0,-.25,.34),(1.475,2.15,.072),'Bay steel',.019)
for d in (.1,-.75):
    for x in ((-.37,.37) if d>0 else (0,)):
        w=.58 if d>0 else 1.29
        box('Pleated cushion',(x,d,.539),(w,.49,.149),'Upholstery',.065)
        ob=box('Seat back',(x,d-.221,.746),(w,.137,.411),'Upholstery',.057)
        ob.rotation_euler.x=math.radians(-8)
        for dx in seq(-w*.38,w*.38,max(3,int(w*10))):
            tube('Seat piping',[(x+dx,d-.139,.598),(x+dx,d+.153,.600)],.003,'Seat piping',6)
box('Instrument panel',(0,.566,.868),(1.44,.233,.135),'Charcoal',.045)
wheelcenter=Vector((-.366,.375,.859))
loop=[wheelcenter+Vector((.152*cos(a),.061*sin(a),.131*sin(a))) for a in seq(0,2*pi,52)]
tube('Steering rim',loop,.014,'Charcoal')
for ang in (.1,3.04,4.73):
    tube('Wheel spoke',[wheelcenter,wheelcenter+Vector((.145*cos(ang),.058*sin(ang),.126*sin(ang)))],.009,'Satin steel')
use('Chassis')
box('Front valance',(0,2.063,.434),(1.492,.036,.182),'Claret edge',.030)
for x in (-.48,.48):
    box('Bumper iron',(x,2.044,.438),(.051,.305,.046),'Bay steel')
    box('Air inlet',(x*.64,2.087,.392),(.240,.013,.035),'Charcoal',.014)
for s in (-1,1):
    box('Longitudinal rail',(s*.49,.03,.258),(.090,3.62,.096),'Bay steel',.018)
for d in (-1.33,.66,1.45):box('Crossmember',(0,d,.285),(1.34,.098,.09),'Block iron')
box('Firewall',(0,.668,.620),(1.34,.05,.565),'Bay steel',.017)
for s in (-1,1):
    for hub in (1.34,-1.34):
        # The apron tracks the crown of each tyre, leaving space for suspension travel.
        rows=[]
        for ang in seq(.04,pi-.04,48):
            d=hub+.371*cos(ang);h=.333+.371*sin(ang)
            rows.append([(s*.589,d,h),(s*.627,d,h+.018),(s*.796,d,h+.018)])
        grid('Wheelhouse liner',rows,lambda p:(p[0],p[1],p[2]+.008),'Charcoal')
use('Powertrain')
box('Sump',(0,1.33,.374),(.378,.66,.117),'Charcoal',.038)
box('Engine block',(0,1.32,.549),(.412,.660,.287),'Block iron',.048)
box('Valve cover',(0,1.32,.726),(.316,.642,.106),'Cover green',.038)
for x in (-.096,-.049,0,.049,.096):box('Cover rib',(x,1.32,.780),(.008,.539,.009),'Satin steel',.003)
for d in seq(1.10,1.52,3):tube('Exhaust runner',[(.16,d,.657),(.236,d,.634),(.276,d,.521),(.235,d,.461)],.028,'Bay steel')
tube('Air cleaner',[(0,1.075,.741),(0,1.075,.835)],.151,'Charcoal',52)
tube('Filter top',[(0,1.075,.830),(0,1.075,.845)],.155,'Satin steel',52)
box('Radiator',(0,1.880,.615),(.906,.057,.350),'Charcoal',.015)
for d in seq(.471,.754,17):box('Cooling fin',(0,1.913,d),(.855,.005,.004),'Satin steel',.001)
tube('Top hose',[(-.118,1.522,.713),(-.321,1.592,.744),(-.367,1.772,.74),(-.361,1.866,.767)],.026,'Tyre')
box('Battery',(-.438,1.152,.580),(.226,.308,.229),'Charcoal',.016)
for x in (-.5,-.374):tube('Battery terminal',[(x,1.24,.695),(x,1.24,.721)],.014,'Satin steel')
use('Chassis')
for d in (-1.34,1.34):tube('Axle',[(-.715,d,.333),(.715,d,.333)],.042,'Block iron')
tube('Rear final drive',[(0,-1.446,.332),(0,-1.228,.332)],.095,'Block iron',20)
tube('Driveshaft',[(0,-1.24,.325),(0,.902,.326)],.026,'Satin steel')
tube('Exhaust',[(-.16,1.23,.302),(-.24,.25,.219),(-.32,-.95,.218),(-.43,-1.32,.377),(-.49,-1.74,.232),(-.52,-2.066,.234)],.024,'Bay steel')
box('Muffler',(-.28,-.395,.225),(.16,.442,.086),'Satin steel',.025)
for s in (-1,1):
    for front,axle in ((True,1.34),(False,-1.34)):
        use('Wheel '+('F' if front else 'R')+('L' if s<0 else 'R'))
        def lathe(name,cross,mat):
            n=64
            v=[(s*(.709+xx),axle+r*cos(a),.333+r*sin(a)) for xx,r in cross for a in seq(0,2*pi,n)[:-1]]
            faces=[]
            for i in range(len(cross)):
                for j in range(n):
                    a=i*n+j;b=i*n+(j+1)%n;c=((i+1)%len(cross))*n+(j+1)%n;e=((i+1)%len(cross))*n+j;faces.append((a,b,c,e))
            geo(name,v,faces,mat)
        lathe('Road tyre',[(-.087,.195),(-.103,.244),(-.097,.288),(-.080,.318),(-.056,.329),(.055,.329),(.080,.318),(.097,.287),(.102,.246),(.088,.195)],'Tyre')
        lathe('Steel rim',[(.082,.211),(.103,.207),(.105,.191),(.074,.174),(.072,.153),(.097,.116),(.104,.082),(.064,.064),(.057,.179),(-.071,.19),(-.073,.206)],'Steel wheel')
        lathe('Turned rim edge',[(.101,.205),(.107,.204),(.108,.197),(.102,.197)],'Polished aluminium')
        for k in range(10):
            a=2*pi*k/10;d=axle+.155*cos(a);h=.333+.155*sin(a)
            tube('Pressed vent',[(s*.783,d,h),(s*.785,d,h)],.022,'Charcoal',12)
        tube('Hubcap',[(s*.802,axle,.333),(s*.831,axle,.333)],.092,'Polished aluminium',40)
        for k in range(5):
            a=2*pi*k/5;d=axle+.114*cos(a);h=.333+.114*sin(a)
            tube('Wheel nut',[(s*.804,d,h),(s*.816,d,h)],.010,'Satin steel',6)

# The native exchange uses the same axes and winding as Unity Mesh.
parts=[]
for name,collection in groups.items():
    bpy.ops.object.select_all(action='DESELECT');objects=list(collection.objects)
    for ob in objects:ob.select_set(True)
    main=objects[0];bpy.context.view_layer.objects.active=main;bpy.ops.object.join()
    mesh=main.data;mesh.transform(main.matrix_world);main.matrix_world.identity()
    from mathutils import Matrix
    main.matrix_world=Matrix.Identity(4);main.name=name;mesh.name=name
    mesh.calc_loop_triangles()
    p=np.empty(len(mesh.vertices)*3,'f');mesh.vertices.foreach_get('co',p);p=p.reshape(-1,3)
    ids=np.empty(len(mesh.loops),'i');mesh.loops.foreach_get('vertex_index',ids)
    norms=np.empty(len(mesh.loops)*3,'f');mesh.corner_normals.foreach_get('vector',norms);norms=norms.reshape(-1,3)
    def unity(v):return np.column_stack((v[:,0],v[:,2],-v[:,1]))
    verts=unity(p)[ids];ns=unity(norms)
    lo=verts.min(0);hi=verts.max(0)
    pivot=(hi+lo)/2
    # Keep the original prefab mount frames even when the replacement skin has new bounds.
    if name in ('Wing L','Wing R'):
        pivot=np.array([-.69752133 if name=='Wing L' else .69752133,.63777459,1.39706588],dtype='f')
    elif name=='Grille and lamps':
        pivot=np.array([0,.70152432,2.11425018],dtype='f')
    if name.startswith('Bonnet'):pivot=np.array([0,.969,.707],dtype='f')
    data=np.column_stack((verts-pivot,ns)).astype('<f4')
    data,idx=np.unique(data,axis=0,return_inverse=True);idx=idx.ravel()
    inds=np.empty(len(mesh.loop_triangles)*3,'i');mesh.loop_triangles.foreach_get('loops',inds);tris=idx[inds.reshape(-1,3)]
    mid=np.empty(len(tris),'i');mesh.loop_triangles.foreach_get('material_index',mid)
    subs=[];slots=[]
    for i in np.unique(mid):
        tri=tris[mid==i];v=data[tri,:3]
        keep=np.linalg.norm(np.cross(v[:,1]-v[:,0],v[:,2]-v[:,0]),axis=1)>1e-10
        if keep.any():subs.append(tri[keep].astype('<i4'));slots.append(mesh.materials[i].name)
    assert np.isfinite(data).all() and subs
    with (out/(name+'.bin')).open('wb') as f:
        f.write(struct.pack('<ii',len(data),len(subs)));f.write(data.tobytes())
        for tri in subs:f.write(struct.pack('<i',tri.size));f.write(tri.tobytes())
    parts.append(dict(name=name,materials=slots,pivot=dict(zip('xyz',map(float,pivot))),triangles=sum(len(t) for t in subs)))
    if name=='Bonnet B':main.hide_set(True);main.hide_render=True
(out/'study.json').write_text(json.dumps(dict(parts=parts,finishes=[dict(name=n,hex=c,metal=m,smoothness=1-r) for n,(c,m,r) in palette.items()]),indent=2))
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        space=area.spaces.active;space.region_3d.view_distance=6.4;space.region_3d.view_location=(0,0,.7)
        from mathutils import Euler
        space.region_3d.view_rotation=Euler((math.radians(70),0,math.radians(-32))).to_quaternion();space.shading.color_type='MATERIAL'
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Ashford64.blend'))
print('Exported assemblies',len(parts))
